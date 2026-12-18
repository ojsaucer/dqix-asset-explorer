using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// The textures stage: walks the unpacked ROM, extracts every NARC/GPC1/GPC2 archive and every
    /// packed GP1 or LZ10/LZ11 file on copies, and writes the same three reports the script writes.
    /// The preparation stage runs the script with -SkipConversions, so no PNG conversion happens here;
    /// the picture export belongs to the later stages and to Apicula.
    /// </summary>
    public static class TextureStage
    {
        public const int NestingLimit = 16;
        public const long Gp1LengthLimit = 128L * 1024 * 1024;

        static readonly string[] NitroSignatures = { "BMD0", "BTX0", "BTP0", "BTA0" };
        static readonly string[] CompressedExtensions = { ".nsbmd", ".nsbtx", ".nsbtp", ".nsbta", ".nsbca", ".cchr", ".cmot" };
        static readonly string[] AnimationSignatures = { "BCA0", "BMA0", "BVA0" };
        static readonly string[] AudioExtensions = { ".sdat", ".sadl", ".mods" };
        // The script sorts with Sort-Object, which is case-insensitive and culture-aware. The build
        // runs with the NLS tables (System.Globalization.UseNls in the project file) so this order is
        // the same order the script produces.
        static readonly StringComparer WalkSort = StringComparer.CurrentCultureIgnoreCase;

        sealed class Record
        {
            public string Id, Parent, Source, Path, Signature, Extension, Status, CanonicalId, Detail;
            public long Bytes;
            public string SHA256;
        }

        sealed class Item
        {
            public string Path, Source, Parent, Group;
            public int Depth;
        }

        sealed class Group
        {
            public readonly List<Item> Inputs = new List<Item>();
        }

        sealed class CsvReport : IDisposable
        {
            readonly StreamWriter writer;
            public CsvReport(string path)
            {
                bool header = !File.Exists(path) || new FileInfo(path).Length == 0;
                // AutoFlush made every one of the 77,000 manifest rows a separate write and flush.
                // The stream flushes when the report closes; the bytes are unchanged.
                writer = new StreamWriter(path, true, new UTF8Encoding(true), 65536);
                writer.AutoFlush = false;
                if (header) writer.WriteLine("\"Id\",\"Parent\",\"Source\",\"Path\",\"Signature\",\"Extension\",\"Bytes\",\"SHA256\",\"Status\",\"CanonicalId\",\"Detail\"");
            }
            public void Write(Record record)
            {
                string[] fields = { record.Id, record.Parent, record.Source, record.Path, record.Signature, record.Extension,
                    record.Bytes.ToString(CultureInfo.InvariantCulture), record.SHA256, record.Status, record.CanonicalId, record.Detail };
                for (int i = 0; i < fields.Length; i++) fields[i] = "\"" + (fields[i] ?? "").Replace("\"", "\"\"") + "\"";
                writer.WriteLine(String.Join(",", fields));
            }
            public void Dispose() { writer.Dispose(); }
        }

        /// <summary>Runs the walk. Returns a short summary for the stage receipt detail.</summary>
        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            token.ThrowIfCancellationRequested();
            string data = Path.GetFullPath(dataDirectory);
            string inputRoot = Path.Combine(data, "UNPACKED", "data");
            string outputRoot = Path.Combine(data, "TEXTURE_EXPORT");
            if (!Directory.Exists(inputRoot)) throw new InvalidDataException("Input directory not found: " + inputRoot);
            if (Directory.Exists(outputRoot) || File.Exists(outputRoot)) throw new InvalidDataException("Output already exists. Choose a new build: " + outputRoot);
            if (IsInside(outputRoot, inputRoot) || IsInside(inputRoot, outputRoot)) throw new InvalidDataException("Output must not overlap the input directory.");
            foreach (string directory in new[] { outputRoot, Path.Combine(outputRoot, "assets"), Path.Combine(outputRoot, "textures"), Path.Combine(outputRoot, "logs") })
                Directory.CreateDirectory(directory);

            string manifest = Path.Combine(outputRoot, "files.csv");
            string issues = Path.Combine(outputRoot, "unresolved.csv");
            Dictionary<string, string> seen = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.Ordinal);
            Queue<Item> queue = new Queue<Item>();
            int inspected = 0, extracted = 0, duplicates = 0, unresolved = 0, failed = 0;

            List<string> rootFiles = new List<string>(Directory.GetFiles(inputRoot, "*", SearchOption.AllDirectories));
            rootFiles.Sort(WalkSort);
            foreach (string path in rootFiles)
            {
                queue.Enqueue(new Item
                {
                    Path = path,
                    Source = path.Substring(inputRoot.Length + 1),
                    Parent = "",
                    Depth = 0,
                    Group = "root:" + Path.GetDirectoryName(path).Substring(inputRoot.Length)
                });
            }
            log("Inspecting " + rootFiles.Count.ToString(CultureInfo.InvariantCulture) + " source files. Originals will not be changed.");

            System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
            parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            using (CsvReport writeManifest = new CsvReport(manifest))
            using (CsvReport writeIssues = new CsvReport(issues))
            using (new FileStream(Path.Combine(outputRoot, "export.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                const int BatchSize = 16;
                while (queue.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    // Read and hash a small batch in parallel, then classify the records in
                    // queue order. Order (ids, extraction, reports) stays exactly the same; only
                    // the file reads and SHA-256 work overlap across threads.
                    int take = Math.Min(BatchSize, queue.Count);
                    Item[] batchItems = new Item[take];
                    for (int i = 0; i < take; i++) batchItems[i] = queue.Dequeue();
                    byte[][] batchBytes = new byte[take][];
                    string[] batchHashes = new string[take];
                    Exception[] batchErrors = new Exception[take];
                    System.Threading.Tasks.Parallel.For(0, take, parallelOptions, delegate(int b)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            byte[] read = File.ReadAllBytes(batchItems[b].Path);
                            batchBytes[b] = read;
                            batchHashes[b] = Hex(SHA256.HashData(read));
                        }
                        catch (Exception failure) { batchErrors[b] = failure; }
                    });
                    for (int b = 0; b < take; b++)
                    {
                    token.ThrowIfCancellationRequested();
                    Item item = batchItems[b];
                    inspected++;
                    string id = "a" + inspected.ToString("D6", CultureInfo.InvariantCulture);
                    Record record = new Record
                    {
                        Id = id, Parent = item.Parent, Source = item.Source, Path = PreparationPaths.Relative(data, item.Path),
                        Signature = "", Extension = Path.GetExtension(item.Path).ToLowerInvariant(),
                        Bytes = 0, SHA256 = "", Status = "", CanonicalId = "", Detail = ""
                    };
                    try
                    {
                        if (batchErrors[b] != null) throw batchErrors[b];
                        byte[] bytes = batchBytes[b];
                        batchBytes[b] = null;
                        record.Bytes = bytes.Length;
                        record.SHA256 = batchHashes[b];
                        if (bytes.Length >= 4) record.Signature = Signature(bytes);
                        string signature = record.Signature;
                        if (Array.IndexOf(NitroSignatures, signature) >= 0)
                        {
                            AddNitroInput(groups, item);
                            record.Status = "nitro-input";
                            record.Detail = item.Group;
                        }
                        else if (signature == "NARC" || signature == "GPC2" || signature == "GPC1")
                        {
                            string canonical;
                            if (seen.TryGetValue(record.SHA256, out canonical))
                            {
                                record.Status = "duplicate-archive";
                                record.CanonicalId = canonical;
                                duplicates++;
                            }
                            else
                            {
                                if (item.Depth >= NestingLimit)
                                    throw new InvalidDataException("Archive nesting limit reached (" + NestingLimit.ToString(CultureInfo.InvariantCulture) + ").");
                                string work = Path.Combine(outputRoot, "assets", id);
                                if (Directory.Exists(work)) Directory.Move(work, work + ".interrupted-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
                                Directory.CreateDirectory(work);
                                int expected;
                                string childRoot;
                                if (signature == "NARC")
                                {
                                    if (bytes.Length < 28) throw new InvalidDataException("Truncated NARC header.");
                                    expected = U16(bytes, 24);
                                    bool nativeNames = DqixArchiveExtraction.ExtractNarc(bytes, Path.Combine(work, "files"));
                                    File.WriteAllText(Path.Combine(outputRoot, "logs", id + ".log"),
                                        "Extracted with bounded managed NARC reader. Native filenames preserved=" + (nativeNames ? "True" : "False") +
                                        ". Numbered fallback identities retain exact FAT indexes; original names remain in the unchanged archive.");
                                    childRoot = Path.Combine(work, "files");
                                    record.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                                    if (!nativeNames) record.Detail += "; numbered-fallback: absent or unsafe native names; no filename semantics claimed";
                                }
                                else if (signature == "GPC2")
                                {
                                    if (bytes.Length < 20) throw new InvalidDataException("Truncated GPC2 header.");
                                    expected = U16(bytes, 4) & 0xFFF;
                                    DqixArchiveExtraction.ExtractGpc(bytes, Path.Combine(work, "export"));
                                    File.WriteAllText(Path.Combine(outputRoot, "logs", id + ".log"), "Extracted with verified managed GPC reader.");
                                    childRoot = Path.Combine(work, "export");
                                    record.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                                }
                                else
                                {
                                    if (bytes.Length < 20) throw new InvalidDataException("Truncated GPC1 header.");
                                    expected = U16(bytes, 4) & 0xFFF;
                                    childRoot = Path.Combine(work, "files");
                                    DqixArchiveExtraction.ExtractGpc(bytes, childRoot);
                                    File.WriteAllText(Path.Combine(outputRoot, "logs", id + ".log"), "Extracted GPC1 members with verified bounds, CRCs and CP932 names.");
                                    record.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                                }
                                List<string> children = new List<string>();
                                if (Directory.Exists(childRoot)) children.AddRange(Directory.GetFiles(childRoot, "*", SearchOption.AllDirectories));
                                children.Sort(WalkSort);
                                if (children.Count != expected)
                                    throw new InvalidDataException("Archive entry count mismatch: expected " + expected.ToString(CultureInfo.InvariantCulture) +
                                        ", extracted " + children.Count.ToString(CultureInfo.InvariantCulture) + ".");
                                foreach (string child in children)
                                {
                                    queue.Enqueue(new Item
                                    {
                                        Path = child,
                                        Source = item.Source + " > " + child.Substring(childRoot.Length + 1),
                                        Parent = id,
                                        Depth = item.Depth + 1,
                                        Group = id
                                    });
                                }
                                seen[record.SHA256] = id;
                                record.Status = "archive-extracted";
                                extracted++;
                            }
                        }
                        else if (record.Extension == ".gp1")
                        {
                            if (bytes.Length < 4) throw new InvalidDataException("Truncated packed GP1 header.");
                            uint header = BitConverter.ToUInt32(bytes, 0);
                            int method = (int)(header & 7);
                            long length = (long)(header >> 3);
                            if (method < 1 || method > 4 || length == 0 || length > Gp1LengthLimit) throw new InvalidDataException("Unsupported packed GP1 compression header.");
                            if (item.Depth >= NestingLimit)
                                throw new InvalidDataException("Archive nesting limit reached (" + NestingLimit.ToString(CultureInfo.InvariantCulture) + ").");
                            string work = Path.Combine(outputRoot, "assets", id);
                            if (Directory.Exists(work)) Directory.Move(work, work + ".interrupted-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
                            Directory.CreateDirectory(work);
                            string copy = Path.Combine(work, "source.gp1");
                            File.Copy(item.Path, copy, false);
                            byte[] decoded = DqixGpcVerifier.Decode(bytes).Data;
                            File.WriteAllBytes(copy + ".dcmp", decoded);
                            if (decoded.Length != length || decoded.Length < 4 || Encoding.ASCII.GetString(decoded, 0, 4) != "GPC1")
                                throw new InvalidDataException("Packed GP1 decompression did not produce the expected GPC1 and length.");
                            queue.Enqueue(new Item { Path = copy + ".dcmp", Source = item.Source + " > decompressed.gpc1", Parent = id, Depth = item.Depth + 1, Group = id });
                            record.Status = "compressed-expanded";
                            record.Detail = "Decompressed GPC1 on a copy; queued for structural extraction.";
                        }
                        else if (bytes.Length >= 4 && (bytes[0] == 0x10 || bytes[0] == 0x11) && Array.IndexOf(CompressedExtensions, record.Extension) >= 0)
                        {
                            if (item.Depth >= NestingLimit) throw new InvalidDataException("Compression nesting limit reached.");
                            byte[] decoded = DqixLzDecompressor.Decompress(bytes);
                            string work = Path.Combine(outputRoot, "assets", id);
                            Directory.CreateDirectory(work);
                            string path = Path.Combine(work, "decoded" + record.Extension);
                            File.WriteAllBytes(path, decoded);
                            queue.Enqueue(new Item { Path = path, Source = item.Source + " > decoded" + record.Extension, Parent = id, Depth = item.Depth + 1, Group = item.Group });
                            record.Status = "compressed-expanded";
                            record.Detail = "Managed Nitro LZ10/LZ11 decode; original retained.";
                        }
                        else if (Array.IndexOf(AnimationSignatures, signature) >= 0)
                        {
                            record.Status = "animation-data";
                            record.Detail = "Not a pixel texture; retained for reference.";
                        }
                        else if (Array.IndexOf(AudioExtensions, record.Extension) >= 0)
                        {
                            record.Status = "audio-video";
                            record.Detail = "Audio/video is outside static texture export.";
                        }
                        else
                        {
                            record.Status = "unresolved";
                            record.Detail = "Not decoded; may be graphics, compressed data, or non-image game data.";
                            unresolved++;
                        }
                    }
                    catch (Exception failure)
                    {
                        token.ThrowIfCancellationRequested();
                        record.Status = "failed";
                        record.Detail = failure.Message;
                        failed++;
                        log(item.Source + ": " + record.Detail);
                    }
                    writeManifest.Write(record);
                    if (record.Status == "unresolved" || record.Status == "failed") writeIssues.Write(record);
                    if ((inspected % 500) == 0)
                        log("Inspected " + inspected.ToString(CultureInfo.InvariantCulture) + " files; " + queue.Count.ToString(CultureInfo.InvariantCulture) +
                            " queued; " + groups.Count.ToString(CultureInfo.InvariantCulture) + " Nitro groups.");
                    }
                }
            }

            WriteSummary(data, outputRoot, inputRoot, rootFiles.Count, inspected, extracted, duplicates, unresolved, failed, 0, 0, 0);
            log("TEXTURE_EXPORT: " + inspected.ToString(CultureInfo.InvariantCulture) + " inspected, " + extracted.ToString(CultureInfo.InvariantCulture) +
                " archives extracted, " + duplicates.ToString(CultureInfo.InvariantCulture) + " duplicate archives, " +
                unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved, " + failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                groups.Count.ToString(CultureInfo.InvariantCulture) + " Nitro groups held for the texture stages");
            return inspected.ToString(CultureInfo.InvariantCulture) + " files inspected, " + extracted.ToString(CultureInfo.InvariantCulture) +
                " archives extracted, " + unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved";
        }

        static void AddNitroInput(Dictionary<string, Group> groups, Item item)
        {
            Group group;
            if (!groups.TryGetValue(item.Group, out group))
            {
                group = new Group();
                groups[item.Group] = group;
            }
            group.Inputs.Add(item);
        }

        // Same spelling as the script: the four bytes decoded as ASCII (so a byte above 0x7F reads
        // as '?'), then any control character shown as '.'.
        static string Signature(byte[] bytes)
        {
            char[] text = Encoding.ASCII.GetString(bytes, 0, 4).ToCharArray();
            for (int i = 0; i < text.Length; i++) if (text[i] < 0x20 || text[i] > 0x7E) text[i] = '.';
            return new string(text);
        }

        static int U16(byte[] bytes, int at)
        {
            if (at < 0 || at > bytes.Length - 2) throw new InvalidDataException("Header field is out of range.");
            return bytes[at] | bytes[at + 1] << 8;
        }

        static string Hex(byte[] hash)
        {
            return Convert.ToHexString(hash);
        }

        static bool IsInside(string path, string root)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\');
            string tree = Path.GetFullPath(root).TrimEnd('\\');
            return String.Equals(full, tree, StringComparison.OrdinalIgnoreCase) || full.StartsWith(tree + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // PowerShell's ConvertTo-Json layout for this object: four-space indent, two spaces after the
        // colon, CRLF, and a closing newline because Set-Content adds one.
        static void WriteSummary(string data, string outputRoot, string inputRoot, int rootFiles, int inspected, int extracted, int duplicates,
            int unresolved, int failed, int conversionGroups, int pngs, int review)
        {
            string nl = "\r\n";
            StringBuilder text = new StringBuilder();
            text.Append("{" + nl);
            text.Append("    \"InputRoot\":  \"" + Escape(PreparationPaths.Relative(data, inputRoot)) + "\"," + nl);
            text.Append("    \"OutputRoot\":  \"" + Escape(PreparationPaths.Relative(data, outputRoot)) + "\"," + nl);
            text.Append("    \"RootFiles\":  " + rootFiles.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"InspectedFiles\":  " + inspected.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"ExtractedArchives\":  " + extracted.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"DuplicateArchives\":  " + duplicates.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"UnresolvedFiles\":  " + unresolved.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"FailedFiles\":  " + failed.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"ConversionGroups\":  " + conversionGroups.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"PNGs\":  " + pngs.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"GroupsNeedingReview\":  " + review.ToString(CultureInfo.InvariantCulture) + "," + nl);
            text.Append("    \"Complete\":  false," + nl);
            text.Append("    \"Note\":  \"Supported Nitro texture pass only. Consult unresolved.csv, conversions.csv and logs; no full-game completeness claim.\"" + nl);
            text.Append("}" + nl);
            File.WriteAllText(Path.Combine(outputRoot, "summary.json"), text.ToString(), new UTF8Encoding(true));
        }

        static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
