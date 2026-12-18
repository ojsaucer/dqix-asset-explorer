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
    ///
    /// Each top-level file under UNPACKED/data is one resource of the stage's resource store. Its
    /// processor walks and extracts that file's whole subtree (archives, nested members, packed GP1,
    /// LZ10/LZ11) and records the extracted bytes and the subtree rows. Assembly rebuilds the exact
    /// original breadth-first order, ids, paths, reports and summary from the cached or fresh subtree
    /// rows. An unchanged root file, a GUI or viewer edit, or a different decoder kind reuses the
    /// cached subtree; a changed root file processes only that file and its descendants.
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

        sealed class Node
        {
            public int Index, ParentIndex = -1, Depth;
            public string Source = "", InputSuffix = "", Signature = "", Extension = "", Status = "", Detail = "";
            public long Bytes;
            public string SHA256 = "";
            // 0: literal group (root), 1: parent's global id (archive children), 2: inherit parent's group.
            public int GroupMode;
            public string GroupLiteral = "";
            public int CanonicalRef = -1;
            public List<int> Children = new List<int>();
            public bool WorkCreated;
            public string WorkLayout = "";
        }

        sealed class RootFile
        {
            public string Path, Source, Kind, ContentSHA256;
            public long Bytes;
        }

        sealed class ResourceData
        {
            public DqixResourceDescriptor Descriptor;
            public List<Node> Nodes;
            public Dictionary<int, List<string>> ArtifactsByNode = new Dictionary<int, List<string>>();
            public Dictionary<string, byte[]> Bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public bool Reused;
            public DqixResourceRecord Record;
            public DqixStageResourceSession Session;
            public byte[] GetArtifact(string relative)
            {
                byte[] data;
                if (Bytes.TryGetValue(relative, out data)) return data;
                if (Reused)
                {
                    data = Session.ReadReusedArtifact(Record, relative);
                    Bytes[relative] = data;
                    return data;
                }
                throw new InvalidDataException("Processed resource artifact is missing: " + relative);
            }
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

            List<string> rootFiles = new List<string>(Directory.GetFiles(inputRoot, "*", SearchOption.AllDirectories));
            rootFiles.Sort(WalkSort);
            log("Inspecting " + rootFiles.Count.ToString(CultureInfo.InvariantCulture) + " source files. Originals will not be changed.");

            DqixStageResourceSession session = DqixStageResourceSession.Open("textures", data);
            List<RootFile> roots = new List<RootFile>();
            foreach (string path in rootFiles)
            {
                RootFile root = new RootFile();
                root.Path = path;
                root.Source = path.Substring(inputRoot.Length + 1);
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    root.Bytes = bytes.Length;
                    root.ContentSHA256 = Hex(SHA256.Create().ComputeHash(bytes));
                    root.Kind = ArchiveKind(bytes, Path.GetExtension(path).ToLowerInvariant()) ? "archive" : "texture";
                }
                catch (Exception)
                {
                    root.Bytes = 0;
                    root.ContentSHA256 = Hex(SHA256.Create().ComputeHash(new byte[0]));
                    root.Kind = Path.GetExtension(path).ToLowerInvariant() == ".gp1" ? "archive" : "texture";
                }
                roots.Add(root);
            }

            List<DqixResourceDescriptor> descriptors = new List<DqixResourceDescriptor>();
            foreach (RootFile root in roots)
                descriptors.Add(session.Describe(root.Kind, session.RelativePath(root.Path), "", root.ContentSHA256, root.Bytes));
            session.Plan(descriptors.ToArray());

            List<ResourceData> resources = new List<ResourceData>();
            for (int i = 0; i < roots.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                DqixResourceDescriptor descriptor = descriptors[i];
                DqixResourceRecord reused;
                ResourceData resource = new ResourceData();
                resource.Descriptor = descriptor;
                resource.Session = session;
                if (session.TryReuse(descriptor.Identity, out reused))
                {
                    resource.Reused = true;
                    resource.Record = reused;
                    string nodesText;
                    if (!reused.Fields.TryGetValue("Nodes", out nodesText))
                        throw new InvalidDataException("Cached textures resource record has no node rows: " + descriptor.Identity);
                    resource.Nodes = ParseNodes(nodesText);
                    foreach (DqixResourceArtifact artifact in reused.Artifacts)
                    {
                        int nodeIndex;
                        if (!TryNodeIndex(artifact.Path, out nodeIndex)) continue;
                        List<string> list;
                        if (!resource.ArtifactsByNode.TryGetValue(nodeIndex, out list)) { list = new List<string>(); resource.ArtifactsByNode[nodeIndex] = list; }
                        list.Add(artifact.Path);
                    }
                }
                else
                {
                    List<Node> nodes;
                    Dictionary<string, byte[]> artifacts;
                    ProcessResource(session, data, inputRoot, roots[i], descriptor, token, out nodes, out artifacts);
                    resource.Nodes = nodes;
                    DqixResourceOutput output = new DqixResourceOutput();
                    output.Fields["Nodes"] = SerializeNodes(nodes);
                    session.RecordOutput(descriptor, output, artifacts);
                    foreach (string relative in artifacts.Keys)
                    {
                        int nodeIndex;
                        if (!TryNodeIndex(relative, out nodeIndex)) continue;
                        List<string> list;
                        if (!resource.ArtifactsByNode.TryGetValue(nodeIndex, out list)) { list = new List<string>(); resource.ArtifactsByNode[nodeIndex] = list; }
                        list.Add(relative);
                    }
                    resource.Bytes = artifacts;
                }
                resources.Add(resource);
            }

            session.Commit(token);

            Dictionary<string, string> seen = new Dictionary<string, string>(StringComparer.Ordinal);
            HashSet<string> nitroGroups = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<int, string>[] globalIds = new Dictionary<int, string>[resources.Count];
            Dictionary<int, string>[] groups = new Dictionary<int, string>[resources.Count];
            Dictionary<int, string>[] canonicalIds = new Dictionary<int, string>[resources.Count];
            for (int i = 0; i < resources.Count; i++)
            {
                globalIds[i] = new Dictionary<int, string>();
                groups[i] = new Dictionary<int, string>();
                canonicalIds[i] = new Dictionary<int, string>();
            }
            Queue<KeyValuePair<int, int>> queue = new Queue<KeyValuePair<int, int>>();
            for (int i = 0; i < resources.Count; i++)
                queue.Enqueue(new KeyValuePair<int, int>(i, 0));
            int inspected = 0, extracted = 0, duplicates = 0, unresolved = 0, failed = 0;
            string manifest = Path.Combine(outputRoot, "files.csv");
            string issues = Path.Combine(outputRoot, "unresolved.csv");
            using (CsvReport writeManifest = new CsvReport(manifest))
            using (CsvReport writeIssues = new CsvReport(issues))
            using (new FileStream(Path.Combine(outputRoot, "export.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                while (queue.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    KeyValuePair<int, int> item = queue.Dequeue();
                    ResourceData resource = resources[item.Key];
                    Node node = resource.Nodes[item.Value];
                    inspected++;
                    string id = "a" + inspected.ToString("D6", CultureInfo.InvariantCulture);
                    globalIds[item.Key][item.Value] = id;
                    string parentId = node.ParentIndex >= 0 ? globalIds[item.Key][node.ParentIndex] : "";
                    string group;
                    if (node.GroupMode == 0) group = node.GroupLiteral;
                    else if (node.GroupMode == 1) group = globalIds[item.Key][node.ParentIndex];
                    else group = groups[item.Key][node.ParentIndex];
                    groups[item.Key][item.Value] = group;

                    Record record = new Record
                    {
                        Id = id,
                        Parent = parentId,
                        Source = node.Source,
                        Path = node.ParentIndex < 0 ? resource.Descriptor.SourcePath.Replace('/', '\\') :
                            PreparationPaths.Relative(data, Path.Combine(outputRoot, "assets", parentId, node.InputSuffix.Replace('/', '\\'))),
                        Signature = node.Signature,
                        Extension = node.Extension,
                        Bytes = node.Bytes,
                        SHA256 = node.SHA256,
                        Status = node.Status,
                        CanonicalId = "",
                        Detail = node.Detail
                    };
                    if (record.Status == "nitro-input")
                    {
                        record.Detail = group;
                        nitroGroups.Add(group);
                    }
                    bool writeArtifacts = true;
                    bool enqueueChildren = true;
                    if (node.Status == "archive-extracted" || node.Status == "duplicate-archive")
                    {
                        string canonical;
                        if (seen.TryGetValue(node.SHA256, out canonical))
                        {
                            record.Status = "duplicate-archive";
                            record.CanonicalId = canonical;
                            record.Detail = "";
                            duplicates++;
                            writeArtifacts = false;
                            enqueueChildren = false;
                            canonicalIds[item.Key][item.Value] = canonical;
                        }
                        else if (node.Status == "duplicate-archive")
                        {
                            string target;
                            if (canonicalIds[item.Key].TryGetValue(node.CanonicalRef, out target))
                            {
                                record.CanonicalId = target;
                                canonicalIds[item.Key][item.Value] = target;
                            }
                            else
                            {
                                record.CanonicalId = globalIds[item.Key][node.CanonicalRef];
                                canonicalIds[item.Key][item.Value] = record.CanonicalId;
                            }
                            duplicates++;
                            writeArtifacts = false;
                            enqueueChildren = false;
                        }
                        else
                        {
                            extracted++;
                            seen[node.SHA256] = id;
                            canonicalIds[item.Key][item.Value] = id;
                        }
                    }
                    if (record.Status == "unresolved") unresolved++;
                    if (record.Status == "failed")
                    {
                        failed++;
                        log(node.Source + ": " + record.Detail);
                    }
                    if (writeArtifacts)
                    {
                        if (node.WorkCreated)
                            Directory.CreateDirectory(Path.Combine(outputRoot, "assets", id));
                        List<string> artifactPaths;
                        if (resource.ArtifactsByNode.TryGetValue(node.Index, out artifactPaths))
                        {
                            foreach (string relative in artifactPaths)
                            {
                                string rest = ArtifactRest(relative);
                                if (rest.Length == 0) continue;
                                string target = rest == "log" ? Path.Combine(outputRoot, "logs", id + ".log") :
                                    Path.Combine(outputRoot, "assets", id, rest.Replace('/', '\\'));
                                string directory = Path.GetDirectoryName(target);
                                if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                                File.WriteAllBytes(target, resource.GetArtifact(relative));
                            }
                        }
                        if (node.WorkCreated && !String.IsNullOrEmpty(node.WorkLayout) && node.WorkLayout != "gp1" && node.WorkLayout != "lz")
                            Directory.CreateDirectory(Path.Combine(outputRoot, "assets", id, node.WorkLayout));
                    }
                    if (enqueueChildren)
                        foreach (int child in node.Children)
                            queue.Enqueue(new KeyValuePair<int, int>(item.Key, child));
                    writeManifest.Write(record);
                    if (record.Status == "unresolved" || record.Status == "failed") writeIssues.Write(record);
                    if ((inspected % 500) == 0)
                        log("Inspected " + inspected.ToString(CultureInfo.InvariantCulture) + " files; " + queue.Count.ToString(CultureInfo.InvariantCulture) +
                            " queued; " + nitroGroups.Count.ToString(CultureInfo.InvariantCulture) + " Nitro groups.");
                }
            }

            WriteSummary(data, outputRoot, inputRoot, rootFiles.Count, inspected, extracted, duplicates, unresolved, failed, 0, 0, 0);
            log("TEXTURE_EXPORT: " + inspected.ToString(CultureInfo.InvariantCulture) + " inspected, " + extracted.ToString(CultureInfo.InvariantCulture) +
                " archives extracted, " + duplicates.ToString(CultureInfo.InvariantCulture) + " duplicate archives, " +
                unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved, " + failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                nitroGroups.Count.ToString(CultureInfo.InvariantCulture) + " Nitro groups held for the texture stages");
            if (session.Result != null)
                log("Textures resource store: " + session.Result.Processed.Count.ToString(CultureInfo.InvariantCulture) + " processed, " +
                    session.Result.Reused.Count.ToString(CultureInfo.InvariantCulture) + " reused");
            return inspected.ToString(CultureInfo.InvariantCulture) + " files inspected, " + extracted.ToString(CultureInfo.InvariantCulture) +
                " archives extracted, " + unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved";
        }

        static void ProcessResource(DqixStageResourceSession session, string data, string inputRoot, RootFile root,
            DqixResourceDescriptor descriptor, CancellationToken token, out List<Node> nodes, out Dictionary<string, byte[]> artifacts)
        {
            nodes = new List<Node>();
            List<string> readPaths = new List<string>();
            Node rootNode = new Node
            {
                Index = 0,
                ParentIndex = -1,
                Depth = 0,
                Source = root.Source,
                Extension = Path.GetExtension(root.Path).ToLowerInvariant(),
                GroupMode = 0,
                GroupLiteral = "root:" + Path.GetDirectoryName(root.Path).Substring(inputRoot.Length)
            };
            nodes.Add(rootNode);
            readPaths.Add(root.Path);
            Dictionary<string, int> localSeen = new Dictionary<string, int>(StringComparer.Ordinal);
            string staging = Path.Combine(Path.GetTempPath(), "dqix-texture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
            for (int idx = 0; idx < nodes.Count; idx++)
            {
                token.ThrowIfCancellationRequested();
                Node node = nodes[idx];
                string readPath = readPaths[idx];
                try
                {
                    byte[] bytes = File.ReadAllBytes(readPath);
                    node.Bytes = bytes.Length;
                    node.SHA256 = Hex(SHA256.Create().ComputeHash(bytes));
                    string signature = bytes.Length >= 4 ? Signature(bytes) : "";
                    node.Signature = signature;
                    if (Array.IndexOf(NitroSignatures, signature) >= 0)
                    {
                        node.Status = "nitro-input";
                        node.Detail = "";
                    }
                    else if (signature == "NARC" || signature == "GPC2" || signature == "GPC1")
                    {
                        int existing;
                        if (localSeen.TryGetValue(node.SHA256, out existing))
                        {
                            node.Status = "duplicate-archive";
                            node.CanonicalRef = existing;
                        }
                        else
                        {
                            if (node.Depth >= NestingLimit)
                                throw new InvalidDataException("Archive nesting limit reached (" + NestingLimit.ToString(CultureInfo.InvariantCulture) + ").");
                            string nodeDir = Path.Combine(staging, "n" + idx.ToString(CultureInfo.InvariantCulture));
                            Directory.CreateDirectory(nodeDir);
                            node.WorkCreated = true;
                            int expected;
                            string childRoot;
                            string layout;
                            if (signature == "NARC")
                            {
                                if (bytes.Length < 28) throw new InvalidDataException("Truncated NARC header.");
                                expected = U16(bytes, 24);
                                layout = "files";
                                childRoot = Path.Combine(nodeDir, layout);
                                bool nativeNames = DqixArchiveExtraction.ExtractNarc(bytes, childRoot);
                                File.WriteAllText(Path.Combine(nodeDir, "log"),
                                    "Extracted with bounded managed NARC reader. Native filenames preserved=" + (nativeNames ? "True" : "False") +
                                    ". Numbered fallback identities retain exact FAT indexes; original names remain in the unchanged archive.");
                                node.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                                if (!nativeNames) node.Detail += "; numbered-fallback: absent or unsafe native names; no filename semantics claimed";
                            }
                            else if (signature == "GPC2")
                            {
                                if (bytes.Length < 20) throw new InvalidDataException("Truncated GPC2 header.");
                                expected = U16(bytes, 4) & 0xFFF;
                                layout = "export";
                                childRoot = Path.Combine(nodeDir, layout);
                                DqixArchiveExtraction.ExtractGpc(bytes, childRoot);
                                File.WriteAllText(Path.Combine(nodeDir, "log"), "Extracted with verified managed GPC reader.");
                                node.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                            }
                            else
                            {
                                if (bytes.Length < 20) throw new InvalidDataException("Truncated GPC1 header.");
                                expected = U16(bytes, 4) & 0xFFF;
                                layout = "files";
                                childRoot = Path.Combine(nodeDir, layout);
                                DqixArchiveExtraction.ExtractGpc(bytes, childRoot);
                                File.WriteAllText(Path.Combine(nodeDir, "log"), "Extracted GPC1 members with verified bounds, CRCs and CP932 names.");
                                node.Detail = expected.ToString(CultureInfo.InvariantCulture) + " entries";
                            }
                            node.WorkLayout = layout;
                            List<string> children = new List<string>();
                            if (Directory.Exists(childRoot)) children.AddRange(Directory.GetFiles(childRoot, "*", SearchOption.AllDirectories));
                            children.Sort(WalkSort);
                            if (children.Count != expected)
                                throw new InvalidDataException("Archive entry count mismatch: expected " + expected.ToString(CultureInfo.InvariantCulture) +
                                    ", extracted " + children.Count.ToString(CultureInfo.InvariantCulture) + ".");
                            localSeen[node.SHA256] = idx;
                            node.Status = "archive-extracted";
                            foreach (string child in children)
                            {
                                string rel = child.Substring(childRoot.Length + 1);
                                AddNode(nodes, node, node.Source + " > " + rel, node.Depth + 1, layout + "/" + rel.Replace('\\', '/'), 1);
                                readPaths.Add(child);
                            }
                        }
                    }
                    else if (node.Extension == ".gp1")
                    {
                        if (bytes.Length < 4) throw new InvalidDataException("Truncated packed GP1 header.");
                        uint header = BitConverter.ToUInt32(bytes, 0);
                        int method = (int)(header & 7);
                        long length = (long)(header >> 3);
                        if (method < 1 || method > 4 || length == 0 || length > Gp1LengthLimit)
                            throw new InvalidDataException("Unsupported packed GP1 compression header.");
                        if (node.Depth >= NestingLimit)
                            throw new InvalidDataException("Archive nesting limit reached (" + NestingLimit.ToString(CultureInfo.InvariantCulture) + ").");
                        string nodeDir = Path.Combine(staging, "n" + idx.ToString(CultureInfo.InvariantCulture));
                        Directory.CreateDirectory(nodeDir);
                        node.WorkCreated = true;
                        node.WorkLayout = "gp1";
                        string copy = Path.Combine(nodeDir, "source.gp1");
                        File.Copy(readPath, copy, false);
                        byte[] decoded = DqixGpcVerifier.Decode(bytes).Data;
                        File.WriteAllBytes(copy + ".dcmp", decoded);
                        if (decoded.Length != length || decoded.Length < 4 || Encoding.ASCII.GetString(decoded, 0, 4) != "GPC1")
                            throw new InvalidDataException("Packed GP1 decompression did not produce the expected GPC1 and length.");
                        AddNode(nodes, node, node.Source + " > decompressed.gpc1", node.Depth + 1, "source.gp1.dcmp", 2);
                        readPaths.Add(copy + ".dcmp");
                        node.Status = "compressed-expanded";
                        node.Detail = "Decompressed GPC1 on a copy; queued for structural extraction.";
                    }
                    else if (bytes.Length >= 4 && (bytes[0] == 0x10 || bytes[0] == 0x11) && Array.IndexOf(CompressedExtensions, node.Extension) >= 0)
                    {
                        if (node.Depth >= NestingLimit)
                            throw new InvalidDataException("Compression nesting limit reached (" + NestingLimit.ToString(CultureInfo.InvariantCulture) + ").");
                        byte[] decoded = DqixLzDecompressor.Decompress(bytes);
                        string nodeDir = Path.Combine(staging, "n" + idx.ToString(CultureInfo.InvariantCulture));
                        Directory.CreateDirectory(nodeDir);
                        node.WorkCreated = true;
                        node.WorkLayout = "lz";
                        string suffix = "decoded" + node.Extension;
                        string path = Path.Combine(nodeDir, suffix);
                        File.WriteAllBytes(path, decoded);
                        AddNode(nodes, node, node.Source + " > decoded" + node.Extension, node.Depth + 1, suffix, 2);
                        readPaths.Add(path);
                        node.Status = "compressed-expanded";
                        node.Detail = "Managed Nitro LZ10/LZ11 decode; original retained.";
                    }
                    else if (Array.IndexOf(AnimationSignatures, signature) >= 0)
                    {
                        node.Status = "animation-data";
                        node.Detail = "Not a pixel texture; retained for reference.";
                    }
                    else if (Array.IndexOf(AudioExtensions, node.Extension) >= 0)
                    {
                        node.Status = "audio-video";
                        node.Detail = "Audio/video is outside static texture export.";
                    }
                    else
                    {
                        node.Status = "unresolved";
                        node.Detail = "Not decoded; may be graphics, compressed data, or non-image game data.";
                    }
                }
                catch (Exception failure)
                {
                    token.ThrowIfCancellationRequested();
                    node.Status = "failed";
                    node.Detail = failure.Message;
                }
            }
            artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            if (Directory.Exists(staging))
            {
                foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Substring(staging.Length + 1).Replace('\\', '/');
                    artifacts[relative] = File.ReadAllBytes(file);
                }
            }
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            }
        }

        static Node AddNode(List<Node> nodes, Node parent, string source, int depth, string inputSuffix, int groupMode)
        {
            Node child = new Node
            {
                Index = nodes.Count,
                ParentIndex = parent.Index,
                Depth = depth,
                Source = source,
                InputSuffix = inputSuffix,
                Extension = Path.GetExtension(inputSuffix).ToLowerInvariant(),
                GroupMode = groupMode
            };
            parent.Children.Add(child.Index);
            nodes.Add(child);
            return child;
        }

        static bool ArchiveKind(byte[] bytes, string extension)
        {
            if (extension == ".gp1") return true;
            if (bytes.Length >= 4)
            {
                string signature = Signature(bytes);
                if (signature == "NARC" || signature == "GPC2" || signature == "GPC1") return true;
                if ((bytes[0] == 0x10 || bytes[0] == 0x11) && Array.IndexOf(CompressedExtensions, extension) >= 0) return true;
            }
            return false;
        }

        static bool TryNodeIndex(string relative, out int nodeIndex)
        {
            nodeIndex = -1;
            if (String.IsNullOrEmpty(relative) || relative[0] != 'n') return false;
            int slash = relative.IndexOf('/');
            if (slash <= 1) return false;
            string number = relative.Substring(1, slash - 1);
            return Int32.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeIndex) && nodeIndex >= 0;
        }

        static string ArtifactRest(string relative)
        {
            int slash = relative.IndexOf('/');
            return slash < 0 ? "" : relative.Substring(slash + 1);
        }

        static string SerializeNodes(List<Node> nodes)
        {
            StringBuilder text = new StringBuilder();
            text.Append("[");
            for (int i = 0; i < nodes.Count; i++)
            {
                if (i > 0) text.Append(",");
                Node n = nodes[i];
                text.Append("{");
                text.Append("\"I\":").Append(n.Index.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"P\":").Append(n.ParentIndex.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"D\":").Append(n.Depth.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"S\":").Append(DqixResourceJson.Quote(n.Source));
                text.Append(",\"U\":").Append(DqixResourceJson.Quote(n.InputSuffix));
                text.Append(",\"G\":").Append(DqixResourceJson.Quote(n.Signature));
                text.Append(",\"E\":").Append(DqixResourceJson.Quote(n.Extension));
                text.Append(",\"Z\":").Append(n.Bytes.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"H\":").Append(DqixResourceJson.Quote(n.SHA256));
                text.Append(",\"T\":").Append(DqixResourceJson.Quote(n.Status));
                text.Append(",\"X\":").Append(DqixResourceJson.Quote(n.Detail));
                text.Append(",\"M\":").Append(n.GroupMode.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"L\":").Append(DqixResourceJson.Quote(n.GroupLiteral));
                text.Append(",\"R\":").Append(n.CanonicalRef.ToString(CultureInfo.InvariantCulture));
                text.Append(",\"W\":").Append(n.WorkCreated ? "1" : "0");
                text.Append(",\"Y\":").Append(DqixResourceJson.Quote(n.WorkLayout));
                text.Append(",\"C\":[");
                for (int c = 0; c < n.Children.Count; c++)
                {
                    if (c > 0) text.Append(",");
                    text.Append(n.Children[c].ToString(CultureInfo.InvariantCulture));
                }
                text.Append("]}");
            }
            text.Append("]");
            return text.ToString();
        }

        static List<Node> ParseNodes(string text)
        {
            List<Node> result = new List<Node>();
            List<object> rows = DqixResourceJson.Parse(text) as List<object>;
            if (rows == null) throw new InvalidDataException("Cached textures node rows are not an array.");
            foreach (object item in rows)
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null) throw new InvalidDataException("Cached textures node row is not an object.");
                Node n = new Node();
                n.Index = (int)DqixResourceJson.Long(row, "I");
                n.ParentIndex = (int)DqixResourceJson.Long(row, "P");
                n.Depth = (int)DqixResourceJson.Long(row, "D");
                n.Source = DqixResourceJson.Text(row, "S");
                n.InputSuffix = DqixResourceJson.Text(row, "U");
                n.Signature = DqixResourceJson.Text(row, "G");
                n.Extension = DqixResourceJson.Text(row, "E");
                n.Bytes = DqixResourceJson.Long(row, "Z");
                n.SHA256 = DqixResourceJson.Text(row, "H");
                n.Status = DqixResourceJson.Text(row, "T");
                n.Detail = DqixResourceJson.Text(row, "X");
                n.GroupMode = (int)DqixResourceJson.Long(row, "M");
                n.GroupLiteral = DqixResourceJson.Text(row, "L");
                n.CanonicalRef = (int)DqixResourceJson.Long(row, "R");
                n.WorkCreated = DqixResourceJson.Long(row, "W") != 0;
                n.WorkLayout = DqixResourceJson.Text(row, "Y");
                List<object> children = DqixResourceJson.Array(row, "C");
                foreach (object child in children) n.Children.Add((int)DqixResourceJson.ToLong(child));
                result.Add(n);
            }
            return result;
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
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash) builder.Append(value.ToString("X2", CultureInfo.InvariantCulture));
            return builder.ToString();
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
