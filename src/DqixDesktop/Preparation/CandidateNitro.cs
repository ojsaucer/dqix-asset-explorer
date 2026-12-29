using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// The Nitro half of Get-DqixTextureCandidates.ps1: it groups the exported NSBMD/NSBTX/NSBTP
    /// records by source context, reads native common-material texture/palette bindings, pairs
    /// textures with palettes only where the reference is unambiguous, and renders the pairs.
    /// </summary>
    internal static class CandidateNitro
    {
        sealed class Entry
        {
            public object Data;
            public CandidateStage.TwoFile Record;
            public string Identity;
            public bool Used;
        }

        sealed class Reference
        {
            public string SourcePath, Texture, Palette, Binding, Kind;
        }

        sealed class Pair
        {
            public Entry Texture, Palette;
            public string Evidence;
            public List<string> Bindings = new List<string>();
        }

        static readonly Regex SvmAnywhere = new Regex(@"[\\/]\.svn[\\/]", RegexOptions.CultureInvariant);
        static readonly Regex MapRegion = new Regex(@"^data\\map\\([^\\ >.]+)\.(ambl|amdj) > ", RegexOptions.CultureInvariant);

        internal static int Run(string data, string sourceRoot, string output, List<CandidateStage.TwoFile> allRecords,
            Dictionary<string, CandidateStage.TwoFile> sources, Dictionary<string, CandidateStage.TwoFile> byPath,
            List<CandidateStage.Candidate> candidates, List<CandidateStage.ReviewRow> review, ref int sequence,
            Action<string> log, CancellationToken token)
        {
            // Only exported Nitro resources take part; unresolved rows read their decoded copy.
            foreach (CandidateStage.TwoFile record in allRecords)
            {
                token.ThrowIfCancellationRequested();
                string extension = record.Extension ?? "";
                if (extension != ".nsbmd" && extension != ".nsbtx" && extension != ".nsbtp") continue;
                if (SvmAnywhere.IsMatch(record.Source)) continue;
                if (record.Status == "unresolved" && record.Key.StartsWith("TEXTURE_EXPORT:", StringComparison.Ordinal))
                    record.Decoded = Path.Combine(Path.Combine(Path.Combine(data, "TEXTURE_COMPRESSED"), record.Parent ?? ""), Path.Combine("input", (record.Id ?? "") + extension));
                if (!File.Exists(record.Decoded)) { review.Add(CandidateStage.ReviewOf(record, "Decoded source unavailable.")); continue; }
                Match region = MapRegion.Match(record.Source);
                if (region.Success) record.Context = "TEXTURE_EXPORT:map-region:" + region.Groups[1].Value;
                record.IsNitro = true;
            }

            List<ContextGroup> contexts = new List<ContextGroup>();
            Dictionary<string, ContextGroup> byContext = new Dictionary<string, ContextGroup>(StringComparer.Ordinal);
            foreach (CandidateStage.TwoFile record in allRecords)
            {
                if (!record.IsNitro) continue;
                ContextGroup group;
                if (!byContext.TryGetValue(record.Context ?? "", out group))
                {
                    group = new ContextGroup { Name = record.Context ?? "" };
                    byContext[record.Context ?? ""] = group;
                    contexts.Add(group);
                }
                group.Records.Add(record);
            }
            contexts.Sort(delegate(ContextGroup left, ContextGroup right) { return StringComparer.CurrentCulture.Compare(left.Name, right.Name); });

            // Decode every context and ask the converter for its references in parallel. The
            // ordering, candidate sequence, review rows and log names are then built sequentially
            // in the original context order.
            int contextCount = 0;
            PreparedContext[] prepared = new PreparedContext[contexts.Count];
            System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
            parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            parallelOptions.CancellationToken = token;
            System.Threading.Tasks.Parallel.For(0, contexts.Count, parallelOptions, delegate(int c)
            {
                token.ThrowIfCancellationRequested();
                ContextGroup context = contexts[c];
                PreparedContext item = new PreparedContext { Group = context, Textures = new List<Entry>(), Palettes = new List<Entry>(), Paths = new List<string>() };
                prepared[c] = item;
                foreach (CandidateStage.TwoFile record in context.Records)
                    if (!item.Paths.Contains(record.Decoded)) item.Paths.Add(record.Decoded);
                item.Paths.Sort(StringComparer.CurrentCulture);
                try
                {
                    foreach (CandidateStage.TwoFile record in context.Records)
                    {
                        byte[] head = File.ReadAllBytes(record.Decoded);
                        if (head.Length >= 4 && Encoding.ASCII.GetString(head, 0, 4) == "BTP0") continue;
                        DqixTextureEvidence.Resource resource;
                        try { resource = DqixTextureEvidence.Read(record.Decoded); }
                        catch (Exception failure) { throw new InvalidDataException(CandidateStage.PowerShellCall("Read", 1, failure)); }
                        foreach (DqixTextureEvidence.Texture texture in resource.Textures)
                            item.Textures.Add(new Entry { Data = texture, Record = record, Identity = DqixTextureEvidence.ContentIdentity(texture) });
                        foreach (DqixTextureEvidence.Palette palette in resource.Palettes)
                        {
                            byte[] tail = new byte[palette.Data.Length - palette.Offset];
                            Buffer.BlockCopy(palette.Data, palette.Offset, tail, 0, tail.Length);
                            item.Palettes.Add(new Entry { Data = palette, Record = record, Identity = Fingerprint(tail) });
                        }
                    }
                }
                catch (Exception failure) { item.DecodeFailure = failure; }
            });
            System.Threading.Tasks.Parallel.For(0, contexts.Count, parallelOptions, delegate(int c)
            {
                token.ThrowIfCancellationRequested();
                PreparedContext item = prepared[c];
                if (item.DecodeFailure != null || item.Textures.Count == 0) return;
                string id = "context" + (c + 1).ToString("D5", CultureInfo.InvariantCulture);
                try
                {
                    if (ApiculaFallbackEnabled())
                        item.InfoText = ReadInfo(data, sourceRoot, output, item.Paths, id, token);
                    else
                        item.NativeReferences = ReadNativeReferences(item.Group.Records, token);
                }
                catch (Exception failure)
                {
                    if (token.IsCancellationRequested) throw;
                    item.InfoFailure = failure;
                }
            });

            foreach (ContextGroup context in contexts)
            {
                token.ThrowIfCancellationRequested();
                contextCount++;
                PreparedContext item = prepared[contextCount - 1];
                List<Entry> textures = item.Textures;
                List<Entry> palettes = item.Palettes;
                List<string> paths = item.Paths;
                try
                {
                    if (item.DecodeFailure != null) throw item.DecodeFailure;
                    if (textures.Count == 0) continue;
                    if (item.InfoFailure != null) throw item.InfoFailure;
                    List<Reference> references = item.NativeReferences ?? References(item.InfoText);
                    Dictionary<string, List<Entry>> textureIndex = NamedIndex(textures);
                    Dictionary<string, List<Entry>> paletteIndex = NamedIndex(palettes);
                    Dictionary<string, Pair> pairs = new Dictionary<string, Pair>(StringComparer.Ordinal);
                    foreach (Reference reference in references)
                    {
                        // Outputs store workspace-relative paths: the converter echoes the absolute path it was handed.
                        string storedSource = PreparationPaths.Relative(data, reference.SourcePath);
                        List<Entry> matched = ResolveNamed(textures, reference.Texture, reference.SourcePath, textureIndex);
                        if (matched.Count == 0)
                        {
                            review.Add(CandidateStage.ReviewOf(context.Records[0], "Missing or ambiguous referenced texture '" + reference.Texture + "' in " + storedSource + "."));
                            continue;
                        }
                        List<Entry> paletteMatches = new List<Entry>();
                        if (TextureFormat(matched[0]) != 7)
                        {
                            if (String.IsNullOrEmpty(reference.Palette))
                            {
                                review.Add(CandidateStage.ReviewOf(matched[0].Record, "Referenced indexed texture '" + reference.Texture + "' has no palette."));
                                continue;
                            }
                            paletteMatches = ResolveNamed(palettes, reference.Palette, reference.SourcePath, paletteIndex);
                            if (paletteMatches.Count == 0)
                            {
                                review.Add(CandidateStage.ReviewOf(matched[0].Record, "Missing or ambiguous referenced palette '" + reference.Palette + "'."));
                                continue;
                            }
                        }
                        foreach (Entry texture in matched)
                        {
                            Entry palette = null;
                            if (paletteMatches.Count > 0)
                            {
                                List<Entry> sorted = new List<Entry>(paletteMatches);
                                sorted.Sort(delegate(Entry left, Entry right) { return StringComparer.CurrentCulture.Compare(left.Record.Key, right.Record.Key); });
                                palette = sorted[0];
                            }
                            string pairKey = texture.Record.Key + ":" + TextureName(texture) + ":" + reference.Palette;
                            Pair pair;
                            if (!pairs.TryGetValue(pairKey, out pair))
                            {
                                pair = new Pair { Texture = texture, Palette = palette, Evidence = reference.Kind + "-named-reference" };
                                pairs[pairKey] = pair;
                            }
                            pair.Bindings.Add(storedSource + " #" + reference.Binding);
                            texture.Used = true;
                        }
                    }
                    foreach (Entry texture in textures)
                    {
                        if (!texture.Used && TextureFormat(texture) == 7)
                        {
                            pairs[texture.Record.Key + ":" + TextureName(texture) + ":direct"] = new Pair { Texture = texture, Palette = null, Evidence = "direct-color-no-palette" };
                            texture.Used = true;
                        }
                        else if (!texture.Used)
                        {
                            review.Add(CandidateStage.ReviewOf(texture.Record, "Texture '" + TextureName(texture) + "' has no unambiguous material/pattern palette reference in its source context."));
                        }
                    }
                    List<string> keys = new List<string>(pairs.Keys);
                    keys.Sort(StringComparer.CurrentCulture);
                    foreach (string key in keys)
                    {
                        Pair pair = pairs[key];
                        Entry texture = pair.Texture;
                        Entry palette = pair.Palette;
                        try
                        {
                            Bitmap bitmap;
                            try
                            {
                                bitmap = DqixTextureEvidence.Decode((DqixTextureEvidence.Texture)texture.Data,
                                    palette == null ? null : (DqixTextureEvidence.Palette)palette.Data);
                            }
                            catch (Exception failure) { throw new InvalidDataException(CandidateStage.PowerShellCall("Decode", 2, failure)); }
                            List<string> bindings = new List<string>(new HashSet<string>(pair.Bindings, StringComparer.Ordinal));
                            bindings.Sort(StringComparer.CurrentCulture);
                            CandidateStage.AddImage(candidates, output, texture.Record, bitmap, TextureName(texture),
                                palette == null ? "" : PaletteName(palette), pair.Evidence, "nitro-texture",
                                "native " + CandidateStage.Text(TextureWidth(texture)) + "x" + CandidateStage.Text(TextureHeight(texture)) +
                                "; DS format " + CandidateStage.Text(TextureFormat(texture)),
                                palette == null ? null : palette.Record, String.Join(" | ", bindings), ref sequence);
                        }
                        catch (Exception failure)
                        {
                            review.Add(CandidateStage.ReviewOf(texture.Record, "Texture decode rejected: " + failure.Message));
                        }
                    }
                }
                catch (NitroTimeoutException)
                {
                    // A timeout is not a property of the context: stop the stage instead of dropping it.
                    throw;
                }
                catch (Exception failure)
                {
                    foreach (CandidateStage.TwoFile record in context.Records)
                        review.Add(CandidateStage.ReviewOf(record, "Context inspection failed: " + failure.Message));
                }
                if (contextCount % 100 == 0) log("Inspected " + CandidateStage.Text(contextCount) + "/" + CandidateStage.Text(contexts.Count) + " Nitro contexts; " + CandidateStage.Text(candidates.Count) + " candidates.");
            }
            return contexts.Count;
        }

        sealed class ContextGroup
        {
            public string Name;
            public List<CandidateStage.TwoFile> Records = new List<CandidateStage.TwoFile>();
        }

        sealed class PreparedContext
        {
            public ContextGroup Group;
            public List<Entry> Textures, Palettes;
            public List<string> Paths;
            public string InfoText;
            public List<Reference> NativeReferences;
            public Exception DecodeFailure, InfoFailure;
        }

        // The native path is the default. Set this only when investigating a native-parser
        // discrepancy; it restores the previous Apicula info path for the entire candidate stage.
        internal static bool ApiculaFallbackEnabled()
        {
            return String.Equals(Environment.GetEnvironmentVariable("DQIX_CANDIDATE_APICULA_FALLBACK"),
                "1", StringComparison.Ordinal);
        }

        static List<Reference> ReadNativeReferences(List<CandidateStage.TwoFile> records, CancellationToken token)
        {
            List<Reference> references = new List<Reference>();
            foreach (CandidateStage.TwoFile record in records)
            {
                token.ThrowIfCancellationRequested();
                string extension = Path.GetExtension(record.Decoded);
                if (String.Equals(extension, ".nsbmd", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (DqixTextureEvidence.StaticMaterialBinding binding in
                        DqixTextureEvidence.ReadStaticMaterialBindings(record.Decoded))
                    {
                        if (!String.IsNullOrEmpty(binding.Reason)) continue;
                        string texture = DqixTextureEvidence.ReadTrimmedName(binding.TextureNameBytes);
                        string palette = DqixTextureEvidence.ReadTrimmedName(binding.PaletteNameBytes);
                        if (String.IsNullOrEmpty(texture)) continue;
                        references.Add(new Reference {
                            SourcePath = record.Decoded,
                            Texture = texture,
                            Palette = palette,
                            Binding = "MDL0:" + CandidateStage.Text(binding.BlockOffset) + ":model:" +
                                CandidateStage.Text(binding.ModelIndex) + ":material:" + CandidateStage.Text(binding.MaterialIndex),
                            Kind = "native-static-common-material-index"
                        });
                    }
                }
                else if (String.Equals(extension, ".nsbtp", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (DqixNativeNitroPatternReader.PatternReference pattern in
                        DqixNativeNitroPatternReader.Read(File.ReadAllBytes(record.Decoded)))
                    {
                        if (String.IsNullOrEmpty(pattern.Texture)) continue;
                        references.Add(new Reference {
                            SourcePath = record.Decoded,
                            Texture = pattern.Texture,
                            Palette = pattern.Palette,
                            Binding = "BTP0:" + pattern.Pattern + ":material:" + pattern.Material +
                                ":frame:" + CandidateStage.Text(pattern.Frame),
                            Kind = "native-pattern-frame"
                        });
                    }
                }
            }
            return references;
        }

        static string TextureName(Entry entry) { return ((DqixTextureEvidence.Texture)entry.Data).Name; }
        static string PaletteName(Entry entry) { return ((DqixTextureEvidence.Palette)entry.Data).Name; }
        static int TextureFormat(Entry entry) { return ((DqixTextureEvidence.Texture)entry.Data).Format; }
        static int TextureWidth(Entry entry) { return ((DqixTextureEvidence.Texture)entry.Data).Width; }
        static int TextureHeight(Entry entry) { return ((DqixTextureEvidence.Texture)entry.Data).Height; }

        static string Fingerprint(byte[] bytes)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        static Dictionary<string, List<Entry>> NamedIndex(List<Entry> entries)
        {
            Dictionary<string, List<Entry>> index = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
            foreach (Entry entry in entries)
            {
                string name = entry.Data is DqixTextureEvidence.Texture ? TextureName(entry) : PaletteName(entry);
                List<Entry> list;
                if (!index.TryGetValue(name, out list)) { list = new List<Entry>(); index[name] = list; }
                list.Add(entry);
            }
            return index;
        }

        /// <summary>Same rule as Resolve-Named: the local record wins, and mixed content identities never pair.</summary>
        static List<Entry> ResolveNamed(List<Entry> entries, string name, string referencePath, Dictionary<string, List<Entry>> index)
        {
            List<Entry> matches = new List<Entry>();
            List<Entry> local = new List<Entry>();
            List<Entry> named;
            if (!index.TryGetValue(name ?? "", out named)) return matches;
            foreach (Entry entry in named)
            {
                string entryName = entry.Data is DqixTextureEvidence.Texture ? TextureName(entry) : PaletteName(entry);
                if (!String.Equals(entryName, name, StringComparison.Ordinal)) continue;
                matches.Add(entry);
                if (String.Equals(entry.Record.Decoded, referencePath, StringComparison.Ordinal)) local.Add(entry);
            }
            if (local.Count > 0) matches = local;
            if (matches.Count == 0) return matches;
            string identity = matches[0].Identity;
            foreach (Entry entry in matches) if (!String.Equals(entry.Identity, identity, StringComparison.Ordinal)) return new List<Entry>();
            return matches;
        }

        // A fixed number of paths per converter call keeps the log part boundaries the same in
        // every workspace. ReadInfoBatch keeps the absolute 29,000-character command-line guard.
        const int InfoPathsPerBatch = 64;

        static List<List<string>> SplitInfoPaths(List<string> paths)
        {
            List<List<string>> batches = new List<List<string>>();
            foreach (string path in paths)
                if (path.Length + 3 + 5 > 29000) throw new InvalidDataException("One Nitro source path exceeds the safe command-line length.");
            for (int start = 0; start < paths.Count; start += InfoPathsPerBatch)
                batches.Add(paths.GetRange(start, Math.Min(InfoPathsPerBatch, paths.Count - start)));
            return batches;
        }

        static string ReadInfo(string data, string sourceRoot, string output, List<string> paths, string id, CancellationToken token)
        {
            StringBuilder text = new StringBuilder();
            int number = 0;
            foreach (List<string> batch in SplitInfoPaths(paths))
            {
                number++;
                text.AppendLine(ReadInfoBatch(data, sourceRoot, output, batch, id + "_part" + CandidateStage.Text(number), token));
            }
            return text.ToString();
        }

        /// <summary>
        /// Canonical text for a converter that will not start. Get-DqixTextureCandidates.ps1 writes the
        /// same sentence, so a missing tool reads the same in review.csv whichever runtime reports it.
        /// </summary>
        public const string MissingToolMessage = "The Nitro metadata tool could not be started: apicula-latest-windows\\apicula.exe";

        /// <summary>
        /// Finds the pinned Nitro metadata tool the same way the rest of the application does: the
        /// workspace Runtime\tools copy first, then beside the source root, then the single-file bundle
        /// extraction folder. A caller must not assume the tool sits beside the source tree: a portable
        /// exe has nothing beside it, and the first run writes the embedded tool into the workspace.
        /// The selected file must match the pinned Apicula checksum; a different binary is refused.
        /// </summary>
        static string ResolveConverter(string data, string sourceRoot)
        {
            string tool = Dqix.Working.DqixRuntimeLayout.FindConverter(Dqix.Working.DqixRuntimeLayout.Workspace, sourceRoot);
            if (String.IsNullOrEmpty(tool) && !String.IsNullOrEmpty(data))
                tool = Dqix.Working.DqixRuntimeLayout.FindConverter(data, sourceRoot);
            if (String.IsNullOrEmpty(tool) || !File.Exists(tool)) throw new InvalidDataException(MissingToolMessage);
            string actual;
            using (FileStream stream = new FileStream(tool, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            if (!String.Equals(actual, Dqix.Working.DqixRuntimeLayout.ApiculaSHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Nitro metadata tool is not the verified build: " + tool);
            return tool;
        }

        /// <summary>Wall-clock bound for one converter run. A test may lower it.</summary>
        internal static int InfoTimeoutSeconds = 180;
        /// <summary>How many times a converter batch may run before a timeout stops the stage.</summary>
        internal static int InfoAttempts = 2;

        /// <summary>
        /// A converter run did not finish inside the bound. The stage must stop on this: a slow
        /// context is finished or the run fails, and it is never dropped into a review row.
        /// </summary>
        public sealed class NitroTimeoutException : Exception
        {
            public NitroTimeoutException(string message) : base(message) { }
        }

        static string ReadInfoBatch(string data, string sourceRoot, string output, List<string> paths, string id, CancellationToken token)
        {
            int attempts = InfoAttempts < 1 ? 1 : InfoAttempts;
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                token.ThrowIfCancellationRequested();
                ProcessStartInfo start = new ProcessStartInfo();
                start.FileName = ResolveConverter(data, sourceRoot);
                StringBuilder arguments = new StringBuilder("info ");
                for (int i = 0; i < paths.Count; i++)
                {
                    if (i > 0) arguments.Append(' ');
                    arguments.Append('"').Append(paths[i]).Append('"');
                }
                start.Arguments = arguments.ToString();
                if (start.Arguments.Length > 29000) throw new InvalidDataException("Nitro context exceeds safe command-line length; needs smaller reference scope.");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                using (Process process = new Process())
                {
                    process.StartInfo = start;
                    bool started;
                    try { started = process.Start(); }
                    catch (Exception) { throw new InvalidDataException(MissingToolMessage); }
                    if (!started) throw new InvalidDataException(MissingToolMessage);
                    System.Threading.Tasks.Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> stderr = process.StandardError.ReadToEndAsync();
                    Stopwatch clock = Stopwatch.StartNew();
                    bool timedOut = false;
                    while (!process.WaitForExit(100))
                    {
                        if (token.IsCancellationRequested) { process.Kill(); process.WaitForExit(); token.ThrowIfCancellationRequested(); }
                        if (clock.Elapsed.TotalSeconds > InfoTimeoutSeconds) { timedOut = true; process.Kill(); process.WaitForExit(); break; }
                    }
                    if (timedOut)
                    {
                        if (attempt < attempts) continue;
                        throw new NitroTimeoutException("Nitro metadata inspection timed out after " + CandidateStage.Text(InfoTimeoutSeconds) +
                            " seconds for " + id + " (apicula info), attempt " + CandidateStage.Text(attempt) + " of " + CandidateStage.Text(attempts) +
                            ". The candidates stage stopped so no Nitro context is dropped.");
                    }
                    string text = stdout.Result;
                    string errors = stderr.Result;
                    File.WriteAllText(Path.Combine(Path.Combine(output, "logs"), id + ".txt"),
                        PreparationPaths.SanitizeText(data, text + "\r\n" + errors));
                    if (process.ExitCode != 0 || errors.Contains("[ERROR]")) throw new InvalidDataException("Nitro metadata errors; see logs\\" + id + ".txt");
                    return text;
                }
            }
            throw new NitroTimeoutException("Nitro metadata inspection timed out for " + id + ". The candidates stage stopped so no Nitro context is dropped.");
        }

        /// <summary>Port of Get-References: the tool's text report becomes texture/palette references.</summary>
        static List<Reference> References(string text)
        {
            List<Reference> items = new List<Reference>();
            string source = "", material = "", texture = "", palette = "", section = "";
            foreach (string line in Regex.Split(text + "\nModel END:", "\r?\n"))
            {
                if (Regex.IsMatch(line, "^(Model |Texture |Palette |Pattern Animation |Material Animation |Animation )") ||
                    Regex.IsMatch(line, "^    Material \\d+:"))
                {
                    if (texture.Length > 0)
                    {
                        items.Add(new Reference { SourcePath = source, Texture = texture, Palette = palette, Binding = material, Kind = "material" });
                        texture = "";
                        palette = "";
                    }
                }
                Match match;
                if (Regex.IsMatch(line, "^Model ")) { section = "model"; source = ""; material = ""; }
                else if (Regex.IsMatch(line, "^Pattern Animation ")) { section = "pattern"; source = ""; }
                else if (Regex.IsMatch(line, "^(Texture |Palette |Material Animation |Animation )")) { section = "other"; }
                else if ((match = Regex.Match(line, "^  Found In: (.+)$")).Success) { source = match.Groups[1].Value.Trim(); }
                else if (section == "model" && (match = Regex.Match(line, "^    Material (\\d+):")).Success) { material = "material:" + match.Groups[1].Value; }
                else if (section == "model" && (match = Regex.Match(line, "^      Texture: (.+?) \\(")).Success) { texture = match.Groups[1].Value; }
                else if (section == "model" && (match = Regex.Match(line, "^      Palette: (.+?) \\(")).Success) { palette = match.Groups[1].Value; }
                else if (section == "pattern" && (match = Regex.Match(line, "^      (\\d+): (.+?) / (.+)$")).Success)
                {
                    items.Add(new Reference { SourcePath = source, Texture = match.Groups[2].Value, Palette = match.Groups[3].Value, Binding = "pattern-frame:" + match.Groups[1].Value, Kind = "pattern" });
                }
            }
            return items;
        }
    }
}
