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
            Dictionary<string, object> root = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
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
                List<string> parts = new List<string>();
                foreach (string name in stage.Files)
                {
                    string file = Path.Combine(codeFolder, name);
                    if (!File.Exists(file)) file = Path.Combine(preparationFolder, name);
                    if (!File.Exists(file)) continue;
                    string hash = PreparationIdentityCalculator.HashFile(file);
                    entry.Files.Add(name);
                    entry.FileHashes.Add(hash);
                    parts.Add(name + ":" + hash);
                }
                // The C# body of the stage, in the preparation folder, is part of the same identity.
                string body = Path.Combine(preparationFolder, BodyFile(stage.Name));
                if (File.Exists(body))
                {
                    string hash = PreparationIdentityCalculator.HashFile(body);
                    entry.Files.Add(BodyFile(stage.Name));
                    entry.FileHashes.Add(hash);
                    parts.Add(BodyFile(stage.Name) + ":" + hash);
                }
                parts.Sort(StringComparer.Ordinal);
                entry.ImplementationSHA256 = PreparationIdentityCalculator.CanonicalHash(stage.Name + "\n" + String.Join("\n", parts));
                manifest.Stages.Add(entry);
            }
            Directory.CreateDirectory(outputFolder);
            File.WriteAllText(PathIn(outputFolder), JsonSerializer.Serialize(ToJson(manifest), new JsonSerializerOptions { WriteIndented = true }));
            return manifest;
        }

        static string BodyFile(string stage)
        {
            switch (stage)
            {
                case "extraction": return "PrepareService.cs";
                case "fonts": return "ResourceStages.cs";
                case "symbols": return "ResourceStages.cs";
                case "textures": return "TextureStage.cs";
                case "2d": return "TwoDStage.cs";
                case "maps": return "MapStage.cs";
                case "candidates": return "CandidateStage.cs";
                case "context": return "ContextStage.cs";
                case "metadata": return "MetadataStage.cs";
                case "library": return "LibraryStage.cs";
                case "checkpoint": return "CheckpointStage.cs";
                default: return stage + ".cs";
            }
        }

        /// <summary>The per-stage keys, made the same way the source-tree identity makes them.</summary>
        public Dictionary<string, string> StageKeys(string romSha256)
        {
            Dictionary<string, string> keys = new Dictionary<string, string>(StringComparer.Ordinal);
            List<Entry> pending = new List<Entry>(Stages);
            int guard = 0;
            while (pending.Count > 0)
            {
                if (guard++ > 64) throw new InvalidDataException("Preparation stage dependency graph does not converge.");
                foreach (Entry entry in pending.ToArray())
                {
                    bool ready = true;
                    foreach (string upstream in entry.Upstream) if (!keys.ContainsKey(upstream)) ready = false;
                    if (!ready) continue;
                    StringBuilder text = new StringBuilder();
                    text.Append("dqix-stage-key-2\n");
                    text.Append(entry.Name + "\n");
                    text.Append(romSha256 + "\n");
                    text.Append("implementation:" + entry.ImplementationSHA256 + "\n");
                    List<string> upstreamSorted = new List<string>(entry.Upstream);
                    upstreamSorted.Sort(StringComparer.Ordinal);
                    foreach (string upstream in upstreamSorted) text.Append("upstream:" + upstream + ":" + keys[upstream] + "\n");
                    keys[entry.Name] = PreparationIdentityCalculator.CanonicalHash(text.ToString());
                    pending.Remove(entry);
                }
            }
            return keys;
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
