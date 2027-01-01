using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Dqix.Preparation
{
    /// <summary>
    /// The preparation identity a shipped build carries. The manifest names, for every stage, the real C#
    /// files that implement it, and records each file's hash and the stage's implementation hash: the
    /// build writes it from its own sources, and a copy of the build folder alone can compute the same
    /// stage keys without a source tree. Only a stage whose own files changed gets a new key, so a GUI
    /// change never invalidates prepared data.
    /// </summary>
    public sealed class StageManifest
    {
        public const string FileName = "dqix-preparation-manifest.json";
        public const int SchemaVersion = 1;

        public sealed class Entry
        {
            public string Name;
            public string Directory;
            public List<string> Upstream = new List<string>();
            public List<string> Files = new List<string>();
            public List<string> FileHashes = new List<string>();
            public string ImplementationSHA256;
        }

        public string GeneratedFrom;
        public string ApplicationSHA256;
        public List<Entry> Stages = new List<Entry>();

        public static string PathIn(string folder) { return Path.Combine(folder, FileName); }

        public static bool Exists(string folder) { return File.Exists(PathIn(folder)); }

        public static StageManifest Load(string folder)
        {
            string path = PathIn(folder);
            if (!File.Exists(path)) throw new FileNotFoundException("The preparation manifest is missing; a shipped build carries one beside its executable.", path);
            return Parse(File.ReadAllText(path), path);
        }

        /// <summary>
        /// The manifest this build carries inside itself. A published single file has nothing beside it,
        /// so the manifest its stage keys are computed from travels in the exe. A build that carries no
        /// copy is refused by name rather than left to compute a key from less than the whole stage.
        /// </summary>
        public static StageManifest LoadEmbedded()
        {
            string text = Dqix.Working.DqixBundledSources.ReadText(Dqix.Working.DqixBundledSources.ContractResourcePrefix + FileName);
            string beside = PathIn(AppDomain.CurrentDomain.BaseDirectory);
            if (text == null) throw new FileNotFoundException("The preparation manifest is missing; this build carries none beside its executable and none inside it.", beside);
            return Parse(text, "the preparation manifest inside this build");
        }

        /// <summary>Reads one manifest text. Both places read through here, so the checks are one set.</summary>
        static StageManifest Parse(string text, string path)
        {
            Dictionary<string, object> root = new Dqix.Data.DqixJsonSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("The preparation manifest is not a JSON object: " + path);
            object version;
            if (!root.TryGetValue("SchemaVersion", out version) || Convert.ToInt32(version, CultureInfo.InvariantCulture) != SchemaVersion)
                throw new InvalidDataException("Unsupported preparation manifest schema in " + path);
            StageManifest manifest = new StageManifest { GeneratedFrom = Text(root, "GeneratedFrom"), ApplicationSHA256 = Text(root, "ApplicationSHA256") };
            object stages;
            if (root.TryGetValue("Stages", out stages))
            {
                System.Collections.IEnumerable items = stages as System.Collections.IEnumerable;
                if (items != null && !(stages is string))
                    foreach (object item in items)
                    {
                        Dictionary<string, object> row = item as Dictionary<string, object>;
                        if (row == null) continue;
                        Entry entry = new Entry
                        {
                            Name = Text(row, "Name"),
                            Directory = Text(row, "Directory"),
                            ImplementationSHA256 = Text(row, "ImplementationSHA256")
                        };
                        foreach (string value in List(row, "Upstream")) entry.Upstream.Add(value);
                        foreach (string value in List(row, "Files")) entry.Files.Add(value);
                        foreach (string value in List(row, "FileHashes")) entry.FileHashes.Add(value);
                        if (!String.IsNullOrEmpty(entry.Name)) manifest.Stages.Add(entry);
                    }
            }
            if (manifest.Stages.Count == 0) throw new InvalidDataException("The preparation manifest names no stage: " + path);
            return manifest;
        }

        /// <summary>
        /// Writes the manifest from the sources beside this application. Stage files are the helpers the
        /// stage table names, read from the code folder; the preparation sources under src\DqixDesktop are
        /// read too, so a change to a stage body in C# is part of that stage's identity.
        /// </summary>
        public static StageManifest Write(string outputFolder, string codeFolder, string preparationFolder)
        {
            if (String.IsNullOrEmpty(codeFolder)) throw new ArgumentException("A source root is required to write the preparation manifest.");
            StageManifest manifest = new StageManifest { GeneratedFrom = "DqixDesktop build" };
            byte[] application = new byte[0];
            foreach (string name in new string[] { "DQIXAssetExplorer.dll", "DQIXAssetExplorer.exe" })
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
                if (File.Exists(file)) application = File.ReadAllBytes(file);
            }
            manifest.ApplicationSHA256 = PreparationIdentityCalculator.CanonicalHash(Convert.ToBase64String(application));
            foreach (StageDefinition stage in StageTable.All())
            {
                Entry entry = new Entry { Name = stage.Name, Directory = stage.Directory };
                entry.Upstream.AddRange(stage.Upstream);
                // The declared files, C# body, stage scripts and pinned tools, under the same names
                // the source-tree identity uses, so both places compute one key from one file list.
                List<string> declared = new List<string>(stage.Files);
                declared.AddRange(stage.Bodies);
                declared.AddRange(stage.Scripts);
                declared.AddRange(stage.Tools);
                List<string> parts = new List<string>();
                foreach (string name in declared)
                {
                    string file = Locate(codeFolder, preparationFolder, name);
                    // A manifest that skipped a missing file would give this stage a key that ignores it,
                    // so a shipped build could reuse output that file changes.
                    if (file == null)
                        throw new FileNotFoundException("The preparation manifest cannot be written: stage " + stage.Name + " depends on a file that is missing.", Path.GetFileName(name));
                    string hash = PreparationIdentityCalculator.HashFile(file);
                    // The manifest records the true path under the source root, so a helper that moved
                    // to src\DqixDesktop is named where it now lives. Stage keys still use the stage
                    // table's declared names (see PreparationIdentity), so a prepared build keeps its keys.
                    string recorded = RecordedName(codeFolder, file, name);
                    entry.Files.Add(recorded);
                    entry.FileHashes.Add(hash);
                    parts.Add(name + ":" + hash);
                }
                parts.Sort(StringComparer.Ordinal);
                entry.ImplementationSHA256 = PreparationIdentityCalculator.CanonicalHash(stage.Name + "\n" + String.Join("\n", parts));
                manifest.Stages.Add(entry);
            }
            Directory.CreateDirectory(outputFolder);
            AtomicFile.Write(PathIn(outputFolder), JsonSerializer.Serialize(ToJson(manifest), new JsonSerializerOptions { WriteIndented = true }));
            return manifest;
        }

        /// <summary>
        /// Finds a declared file: at its recorded path under the source root, else under src\DqixDesktop
        /// for a ported helper that has one source there, else beside the build.
        /// </summary>
        static string Locate(string codeFolder, string preparationFolder, string name)
        {
            string recorded = name.Replace('/', '\\');
            string file = Path.Combine(codeFolder, recorded);
            if (File.Exists(file)) return file;
            if (name.IndexOf('/') < 0 && name.IndexOf('\\') < 0)
            {
                string data = Path.Combine(codeFolder, "data", name);
                if (File.Exists(data)) return data;
                string source = Path.Combine(Path.Combine(codeFolder, "src"), "DqixDesktop");
                string core = Path.Combine(Path.Combine(codeFolder, "src"), "DqixCore");
                foreach (string folder in new[] { source, core })
                {
                    if (!Directory.Exists(folder)) continue;
                    string[] found = Directory.GetFiles(folder, name, SearchOption.AllDirectories);
                    foreach (string candidate in found)
                    {
                        string relative = candidate.Substring(folder.Length + 1).Replace('\\', '/');
                        if (relative.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                            || relative.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)) continue;
                        return candidate;
                    }
                }
            }
            if (!String.IsNullOrEmpty(preparationFolder))
            {
                string beside = Path.Combine(preparationFolder, Path.GetFileName(name));
                if (File.Exists(beside)) return beside;
            }
            return null;
        }

        /// <summary>The path the manifest records for a found file: its true source-root-relative path.</summary>
        static string RecordedName(string codeFolder, string file, string declared)
        {
            string root = Path.GetFullPath(codeFolder).TrimEnd('\\', '/') + "\\";
            string full = Path.GetFullPath(file);
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return full.Substring(root.Length).Replace('\\', '/');
            return declared;
        }

        /// <summary>
        /// The per-stage keys from this manifest's own file hashes, through the same builder the source
        /// tree uses. Two places, one algorithm.
        /// </summary>
        public Dictionary<string, string> StageKeys(string romSha256)
        {
            Dictionary<string, StageDefinition> table = new Dictionary<string, StageDefinition>(StringComparer.Ordinal);
            foreach (StageDefinition stage in StageTable.All()) table[stage.Name] = stage;
            Dictionary<string, List<KeyValuePair<string, string>>> dependencies = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
            List<StageDefinition> ordered = new List<StageDefinition>();
            foreach (Entry entry in Stages)
            {
                StageDefinition stage;
                if (!table.TryGetValue(entry.Name, out stage)) throw new InvalidDataException("The preparation manifest names an unknown stage: " + entry.Name);
                if (entry.Files.Count != entry.FileHashes.Count) throw new InvalidDataException("The preparation manifest has an unpaired file hash for stage " + entry.Name);
                List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
                for (int index = 0; index < entry.Files.Count; index++)
                    pairs.Add(new KeyValuePair<string, string>(entry.Files[index], entry.FileHashes[index]));
                dependencies[entry.Name] = pairs;
                ordered.Add(stage);
            }
            return StageKeyBuilder.Compute(ordered.ToArray(), dependencies, romSha256);
        }

        static Dictionary<string, object> ToJson(StageManifest manifest)
        {
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["SchemaVersion"] = SchemaVersion;
            root["GeneratedFrom"] = manifest.GeneratedFrom;
            root["ApplicationSHA256"] = manifest.ApplicationSHA256;
            List<object> stages = new List<object>();
            foreach (Entry entry in manifest.Stages)
            {
                Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.Ordinal);
                row["Name"] = entry.Name;
                row["Directory"] = entry.Directory;
                row["Upstream"] = entry.Upstream;
                row["Files"] = entry.Files;
                row["FileHashes"] = entry.FileHashes;
                row["ImplementationSHA256"] = entry.ImplementationSHA256;
                stages.Add(row);
            }
            root["Stages"] = stages;
            return root;
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static IEnumerable<string> List(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null || value is string) yield break;
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null) yield break;
            foreach (object item in items) yield return Convert.ToString(item, CultureInfo.InvariantCulture);
        }
    }
}
