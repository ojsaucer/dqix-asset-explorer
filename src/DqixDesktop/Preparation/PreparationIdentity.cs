using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>What the build folder name and every stage key are made of.</summary>
    public sealed class PreparationIdentity
    {
        public string RomSHA256;
        public string DataFingerprint;
        public string ApplicationFingerprint;
        public string Build;
        public string ToolSHA256;
        public List<string> DataFiles = new List<string>();
        public Dictionary<string, string> StageKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, string> DependencyHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, StageDefinition> Stages = new Dictionary<string, StageDefinition>(StringComparer.Ordinal);
        // Exactly the lines that are hashed, in order, so a mismatch with the script can be read.
        public List<string> DataLines = new List<string>();
        public List<string> ApplicationLines = new List<string>();
    }

    /// <summary>
    /// Ported from DqixPreparationStages.ps1: the ROM hash plus the declared dependency hashes make the
    /// data fingerprint; the build folder is "b-" and the first 12 hex of it. Stage keys add the stage
    /// name, its own dependencies and its upstream keys.
    /// </summary>
    public static class PreparationIdentityCalculator
    {
        public const string DataPrefix = "dqix-data-fingerprint-2";
        public const string StagePrefix = StageKeyBuilder.StagePrefix;
        // Must reproduce the script's Sort-Object order exactly or the build name changes. Windows
        // PowerShell sorts with the NLS tables, which give the hyphen no weight: "dqix-asset-links.json"
        // sorts after "DqixArchiveExtraction.cs". A culture comparer from .NET 5 (ICU) sorts them the
        // other way, so the order is reproduced here with hyphens removed and a case-insensitive
        // compare, then the original name as the tie-break.
        public static readonly StringComparer SortOrder = new ScriptSortOrder();

        sealed class ScriptSortOrder : StringComparer
        {
            public override int Compare(string left, string right)
            {
                if (Object.ReferenceEquals(left, right)) return 0;
                if (left == null) return -1;
                if (right == null) return 1;
                int weight = StringComparer.OrdinalIgnoreCase.Compare(left.Replace("-", ""), right.Replace("-", ""));
                return weight != 0 ? weight : StringComparer.Ordinal.Compare(left, right);
            }

            public override bool Equals(string left, string right) { return Compare(left, right) == 0; }

            public override int GetHashCode(string value) { return value == null ? 0 : value.Replace("-", "").ToLowerInvariant().GetHashCode(); }
        }

        // Ported helpers have one source under src/DqixDesktop. A release bundle keeps the loose
        // flat copy and takes the first path; a source tree falls through to the ported file.
        static string SourceFile(string root, string name)
        {
            string clean = name.Replace('/', '\\');
            string direct = Path.Combine(root, clean);
            if (File.Exists(direct)) return direct;
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return direct;
            string ported = Path.Combine(root, "src", "DqixDesktop", name);
            if (File.Exists(ported)) return ported;
            string core = Path.Combine(root, "src", "DqixCore");
            if (Directory.Exists(core))
            {
                string[] foundCore = Directory.GetFiles(core, name, SearchOption.AllDirectories);
                foreach (string candidate in foundCore)
                {
                    if (candidate.IndexOf("\\bin\\", StringComparison.OrdinalIgnoreCase) >= 0 || candidate.IndexOf("\\obj\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    return candidate;
                }
            }
            string data = Path.Combine(root, "data", name);
            if (File.Exists(data)) return data;
            string desktop = Path.Combine(root, "src", "DqixDesktop");
            if (Directory.Exists(desktop))
            {
                string[] found = Directory.GetFiles(desktop, name, SearchOption.AllDirectories);
                foreach (string candidate in found)
                {
                    string relative = candidate.Substring(desktop.Length + 1).Replace('\\', '/');
                    if (relative.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                        || relative.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)) continue;
                    return candidate;
                }
            }
            return direct;
        }

        /// <summary>Maps a real source path back to the flat declared name. Stage keys keep that name.</summary>
        public static string DeclaredName(string path)
        {
            string normalized = (path ?? "").Replace('\\', '/');
            if (normalized.StartsWith("src/DqixDesktop/", StringComparison.Ordinal))
            {
                string leaf = normalized.Substring("src/DqixDesktop/".Length);
                int slash = leaf.LastIndexOf('/');
                if (leaf.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || normalized.IndexOf("/Launchers/", StringComparison.Ordinal) >= 0)
                    return slash >= 0 ? leaf.Substring(slash + 1) : leaf;
            }
            if (normalized.StartsWith("data/", StringComparison.Ordinal) && normalized.IndexOf('/', 5) < 0)
                return normalized.Substring(5);
            return path;
        }

        public static PreparationIdentity Compute(string sourceRoot, string romSha256)
        {
            if (romSha256 == null || romSha256.Length != 64) throw new ArgumentException("A full ROM SHA256 is required for the preparation identity.");
            string root = Path.GetFullPath(sourceRoot);
            string specPath = Path.Combine(root, "data", "dqix-release-files.json"); if (!File.Exists(specPath)) specPath = Path.Combine(root, "dqix-release-files.json");
            // A shipped build has no source tree beside it. Its own preparation manifest names the real C#
            // stage files and their hashes, so the build folder alone can compute the stage keys.
            if (!File.Exists(specPath)) return FromShippedManifest(romSha256);

            Dictionary<string, object> spec = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(specPath)) as Dictionary<string, object>;
            if (spec == null) throw new InvalidDataException("The application manifest is not a JSON object.");
            List<string> allowlisted = new List<string>();
            object filesValue;
            if (spec.TryGetValue("Files", out filesValue))
                foreach (object item in AsList(filesValue))
                {
                    string name = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!String.IsNullOrEmpty(name)) allowlisted.Add(DeclaredName(name));
                }
            string toolPath = null;
            object toolValue;
            if (spec.TryGetValue("Tool", out toolValue))
            {
                Dictionary<string, object> tool = toolValue as Dictionary<string, object>;
                object pathValue;
                if (tool != null && tool.TryGetValue("Path", out pathValue)) toolPath = Convert.ToString(pathValue, CultureInfo.InvariantCulture);
            }

            HashSet<string> application = new HashSet<string>(ApplicationFiles.Names, StringComparer.Ordinal);
            HashSet<string> allow = new HashSet<string>(allowlisted, StringComparer.Ordinal);
            foreach (string name in application)
            {
                if (!allow.Contains(name)) throw new InvalidDataException("Application-only entry is not release-allowlisted: " + name);
                string applicationPath = SourceFile(root, name);
                if (!File.Exists(applicationPath)) throw new FileNotFoundException("Application-only entry is not a shippable file.", applicationPath);
            }

            StageDefinition[] stages = StageTable.All();
            HashSet<string> owned = new HashSet<string>(StringComparer.Ordinal);
            foreach (StageDefinition stage in stages) foreach (string file in stage.Files) owned.Add(file);
            foreach (string name in allowlisted)
            {
                if (application.Contains(name)) continue;
                if (!owned.Contains(name)) throw new InvalidDataException("Release-allowlisted file is not classified for preparation invalidation: " + name);
            }

            Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            // The retired scripts are recorded with one fixed value and are never read, so a build keeps
            // the identity it had when the release still shipped them.
            foreach (string name in LegacySources.All)
            {
                if (allow.Contains(name)) throw new InvalidDataException("A retired source is still release-allowlisted: " + name);
                hashes[name] = LegacySources.RecordedValue;
            }
            foreach (string name in allowlisted)
            {
                string path = SourceFile(root, name);
                if (!File.Exists(path)) throw new FileNotFoundException("Release allowlisted file is missing.", path);
                hashes[name] = HashFile(path);
            }
            if (!String.IsNullOrEmpty(toolPath))
            {
                string path = Path.Combine(root, toolPath);
                if (!File.Exists(path)) throw new FileNotFoundException("The pinned converter is missing.", path);
                hashes[toolPath] = HashFile(path);
            }
            // The C# body that produces each stage's bytes is a declared dependency of that stage, so a
            // change to a body moves its stage's key and nothing upstream of it. A body that is missing
            // fails here, before a build folder is created, instead of leaving a stage unbound.
            foreach (StageDefinition stage in stages)
            {
                foreach (string body in stage.Bodies)
                {
                    string path = Path.Combine(root, body.Replace('/', '\\'));
                    if (!File.Exists(path))
                        throw new FileNotFoundException("Stage " + stage.Name + " declares a body that is missing; the identity cannot be computed.", path);
                    if (!hashes.ContainsKey(body)) hashes[body] = HashFile(path);
                }
                foreach (string script in stage.Scripts)
                {
                    string path = Path.Combine(root, script);
                    if (!File.Exists(path))
                        throw new FileNotFoundException("Stage " + stage.Name + " declares a script that is missing; the identity cannot be computed.", path);
                    if (!hashes.ContainsKey(script)) hashes[script] = HashFile(path);
                }
                foreach (string tool in stage.Tools)
                {
                    string path = Path.Combine(root, tool.Replace('/', '\\'));
                    if (!File.Exists(path))
                        throw new FileNotFoundException("Stage " + stage.Name + " declares a tool that is missing; the identity cannot be computed.", path);
                    if (!hashes.ContainsKey(tool)) hashes[tool] = HashFile(path);
                }
            }

            PreparationIdentity identity = new PreparationIdentity { RomSHA256 = romSha256, ToolSHA256 = String.IsNullOrEmpty(toolPath) ? null : hashes[toolPath] };
            foreach (StageDefinition stage in stages) identity.Stages[stage.Name] = stage;

            List<string> dataNames = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, List<KeyValuePair<string, string>>> dependencies = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
            foreach (StageDefinition stage in stages)
            {
                List<KeyValuePair<string, string>> own = new List<KeyValuePair<string, string>>();
                foreach (string name in stage.Files)
                {
                    if (!allow.Contains(name)) throw new InvalidDataException("Stage " + stage.Name + " depends on a file that is not release-allowlisted: " + name);
                    if (application.Contains(name)) throw new InvalidDataException("Stage " + stage.Name + " depends on an application-only file: " + name);
                    if (!hashes.ContainsKey(name)) throw new InvalidDataException("Stage " + stage.Name + " dependency has no verified hash: " + name);
                    own.Add(new KeyValuePair<string, string>(name, hashes[name]));
                    if (seen.Add(name)) dataNames.Add(name);
                }
                foreach (string body in stage.Bodies)
                {
                    if (!hashes.ContainsKey(body)) throw new InvalidDataException("Stage " + stage.Name + " body has no verified hash: " + body);
                    own.Add(new KeyValuePair<string, string>(body, hashes[body]));
                    if (seen.Add(body)) dataNames.Add(body);
                }
                foreach (string script in stage.Scripts)
                {
                    if (!hashes.ContainsKey(script)) throw new InvalidDataException("Stage " + stage.Name + " script has no verified hash: " + script);
                    own.Add(new KeyValuePair<string, string>(script, hashes[script]));
                    if (seen.Add(script)) dataNames.Add(script);
                }
                foreach (string tool in stage.Tools)
                {
                    if (!hashes.ContainsKey(tool)) throw new InvalidDataException("Stage " + stage.Name + " tool has no verified hash: " + tool);
                    own.Add(new KeyValuePair<string, string>(tool, hashes[tool]));
                    if (seen.Add(tool)) dataNames.Add(tool);
                }
                dependencies[stage.Name] = own;
            }
            List<string> dataSorted = new List<string>(dataNames);
            dataSorted.Sort(SortOrder);
            identity.DataFiles = dataSorted;
            List<string> dataLines = new List<string>();
            foreach (string name in dataSorted)
            {
                dataLines.Add(name + ":" + hashes[name]);
                identity.DependencyHashes[name] = hashes[name];
            }
            identity.DataLines = dataLines;
            identity.DataFingerprint = CanonicalHash(DataPrefix + "\n" + romSha256 + "\n" + String.Join("\n", dataLines));

            List<string> applicationSorted = new List<string>(allowlisted);
            // The retired names stay on the application lines with their recorded value, so the
            // application fingerprint of an existing build does not change.
            applicationSorted.AddRange(LegacySources.All);
            applicationSorted.Sort(SortOrder);
            List<string> applicationLines = new List<string>();
            foreach (string name in applicationSorted) applicationLines.Add(name + ":" + hashes[name]);
            if (!String.IsNullOrEmpty(toolPath)) applicationLines.Add("tool:" + hashes[toolPath]);
            identity.ApplicationLines = applicationLines;
            identity.ApplicationFingerprint = CanonicalHash(String.Join("\n", applicationLines));

            identity.StageKeys = StageKeyBuilder.Compute(stages, dependencies, romSha256);

            identity.Build = BuildFor(romSha256);
            return identity;
        }

        /// <summary>
        /// The build folder is named after the ROM only. A change to stage code or to application code
        /// then reuses the same folder and redoes just the stages whose own key moved; before this a C#
        /// change made a new folder and every prepared byte in the old one was stranded.
        /// </summary>
        public static string BuildFor(string romSha256)
        {
            return "b-" + CanonicalHash("dqix-build-1\n" + romSha256).Substring(0, 12);
        }

        /// <summary>
        /// The same identity from a shipped build's own manifest instead of a source tree. The manifest
        /// records, per stage, the same declared files and the same body files with their hashes, so this
        /// path builds the same lines as <see cref="Compute"/> and yields the same stage keys. A manifest
        /// that omits a declared dependency is refused: a key that ignores a file would reuse output that
        /// file can change.
        /// </summary>
        static PreparationIdentity FromShippedManifest(string romSha256)
        {
            // A published single file has nothing beside it, so the manifest it was built with travels
            // inside it. A folder build reads the copy the build wrote beside its executable.
            StageManifest manifest = StageManifest.Exists(AppDomain.CurrentDomain.BaseDirectory)
                ? StageManifest.Load(AppDomain.CurrentDomain.BaseDirectory)
                : StageManifest.LoadEmbedded();
            PreparationIdentity identity = new PreparationIdentity { RomSHA256 = romSha256, ApplicationFingerprint = manifest.ApplicationSHA256, Build = BuildFor(romSha256) };
            StageDefinition[] stages = StageTable.All();
            foreach (StageDefinition stage in stages) identity.Stages[stage.Name] = stage;

            Dictionary<string, StageManifest.Entry> entries = new Dictionary<string, StageManifest.Entry>(StringComparer.Ordinal);
            foreach (StageManifest.Entry entry in manifest.Stages) entries[entry.Name] = entry;

            Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, List<KeyValuePair<string, string>>> dependencies = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
            foreach (StageDefinition stage in stages)
            {
                StageManifest.Entry entry;
                if (!entries.TryGetValue(stage.Name, out entry)) throw new InvalidDataException("The preparation manifest names no stage: " + stage.Name);
                if (entry.Files.Count != entry.FileHashes.Count) throw new InvalidDataException("The preparation manifest has an unpaired file hash for stage " + stage.Name);
                List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
                HashSet<string> stageDependencyNames = new HashSet<string>(StringComparer.Ordinal);
                for (int index = 0; index < entry.Files.Count; index++)
                {
                    string name = entry.Files[index];
                    string hash = entry.FileHashes[index];
                    if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(hash)) throw new InvalidDataException("The preparation manifest has an empty file entry for stage " + stage.Name);
                    // The manifest records the true source-root path of a moved helper
                    // (src/DqixDesktop/...); the stage table and the source-tree identity keep the
                    // declared flat name, so both sides use one key and prepared builds keep their keys.
                    string normalizedName = name.Replace('\\', '/');
                    string key = name;
                    string leaf = normalizedName;
                    int slash = leaf.LastIndexOf('/');
                    if (slash >= 0) leaf = leaf.Substring(slash + 1);
                    bool flatFile = Array.IndexOf(stage.Files, leaf) >= 0;
                    bool bodyPath = Array.IndexOf(stage.Bodies, normalizedName) >= 0;
                    bool stageScript = Array.IndexOf(stage.Scripts, normalizedName) >= 0;
                    bool stageTool = Array.IndexOf(stage.Tools, normalizedName) >= 0;
                    List<string> keys = new List<string>();
                    if (flatFile)
                    {
                        keys.Add(leaf);
                        if ((bodyPath || stageScript || stageTool) && !String.Equals(leaf, normalizedName, StringComparison.Ordinal))
                        {
                            // One shipped-manifest path can back a flat Files declaration and a
                            // source-path body/script/tool declaration. Preserve both stage inputs.
                            keys.Add(normalizedName);
                        }
                    }
                    else keys.Add(name);
                    foreach (string dependencyKey in keys)
                    {
                        string existing;
                        if (hashes.TryGetValue(dependencyKey, out existing) && !String.Equals(existing, hash, StringComparison.Ordinal))
                            throw new InvalidDataException("The preparation manifest gives two hashes for " + name + ".");
                        hashes[dependencyKey] = hash;
                        identity.DependencyHashes[dependencyKey] = hash;
                        // A flat Files declaration can point at the same moved helper as a
                        // source-path Bodies declaration. The manifest then contains the same
                        // source-root path twice; expansion may recover both dependency names
                        // from each row. Keep each reconstructed stage input once, as the
                        // source-tree identity does.
                        if (stageDependencyNames.Add(dependencyKey))
                            pairs.Add(new KeyValuePair<string, string>(dependencyKey, hash));
                    }
                }
                // Every file the stage table declares must be in the manifest, or the stage key would be
                // computed from less than the files that produce this stage's bytes.
                List<string> declared = new List<string>(stage.Files);
                declared.AddRange(stage.Bodies);
                declared.AddRange(stage.Scripts);
                declared.AddRange(stage.Tools);
                foreach (string name in declared)
                    if (!hashes.ContainsKey(name)) throw new InvalidDataException("The preparation manifest omits stage " + stage.Name + " dependency: " + name);
                dependencies[stage.Name] = pairs;
            }

            List<string> dataNames = new List<string>(hashes.Keys);
            dataNames.Sort(SortOrder);
            identity.DataFiles = dataNames;
            List<string> lines = new List<string>();
            foreach (string name in dataNames) lines.Add(name + ":" + hashes[name]);
            identity.DataLines = lines;
            identity.DataFingerprint = CanonicalHash(DataPrefix + "\n" + romSha256 + "\n" + String.Join("\n", lines));
            identity.StageKeys = StageKeyBuilder.Compute(stages, dependencies, romSha256);
            return identity;
        }

        static List<KeyValuePair<string, string>> SortByPath(List<KeyValuePair<string, string>> pairs)
        {
            pairs.Sort(delegate(KeyValuePair<string, string> left, KeyValuePair<string, string> right)
            {
                return SortOrder.Compare(left.Key, right.Key);
            });
            return pairs;
        }

        public static string CanonicalHash(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }

        public static string HashFile(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }
    }

    /// <summary>
    /// The one stage-key algorithm. The source tree and a shipped build's manifest both call it with the
    /// same stage table, the same dependency names and the same hashes, so a build computes the same keys
    /// from either place and a stage is reused exactly when the files that produce it are unchanged.
    /// </summary>
    public static class StageKeyBuilder
    {
        public const string StagePrefix = "dqix-stage-key-1";

        public static Dictionary<string, string> Compute(StageDefinition[] stages, Dictionary<string, List<KeyValuePair<string, string>>> dependencies, string romSha256)
        {
            if (String.IsNullOrEmpty(romSha256) || romSha256.Length != 64) throw new ArgumentException("A full ROM SHA256 is required for a stage key.");
            Dictionary<string, string> keys = new Dictionary<string, string>(StringComparer.Ordinal);
            List<StageDefinition> pending = new List<StageDefinition>(stages);
            int guard = 0;
            while (pending.Count > 0)
            {
                if (guard++ > 64) throw new InvalidDataException("Preparation stage dependency graph does not converge.");
                bool progressed = false;
                foreach (StageDefinition stage in pending.ToArray())
                {
                    bool ready = true;
                    foreach (string upstream in stage.Upstream) if (!keys.ContainsKey(upstream)) ready = false;
                    if (!ready) continue;
                    List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>(dependencies[stage.Name]);
                    pairs.Sort(delegate(KeyValuePair<string, string> left, KeyValuePair<string, string> right)
                    {
                        return PreparationIdentityCalculator.SortOrder.Compare(left.Key, right.Key);
                    });
                    List<string> lines = new List<string>();
                    lines.Add(StagePrefix);
                    lines.Add(stage.Name);
                    lines.Add(romSha256);
                    foreach (KeyValuePair<string, string> pair in pairs) lines.Add(pair.Key + ":" + pair.Value);
                    List<string> upstreamSorted = new List<string>(stage.Upstream);
                    upstreamSorted.Sort(PreparationIdentityCalculator.SortOrder);
                    foreach (string upstream in upstreamSorted) lines.Add("upstream:" + upstream + ":" + keys[upstream]);
                    keys[stage.Name] = PreparationIdentityCalculator.CanonicalHash(String.Join("\n", lines));
                    pending.Remove(stage);
                    progressed = true;
                }
                if (!progressed) throw new InvalidDataException("Preparation stage dependency graph names an upstream stage that is not in the table.");
            }
            return keys;
        }
    }
}
