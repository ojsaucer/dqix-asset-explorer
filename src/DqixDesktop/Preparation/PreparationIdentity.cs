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
        public const string StagePrefix = "dqix-stage-key-1";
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

        public static PreparationIdentity Compute(string sourceRoot, string romSha256)
        {
            if (romSha256 == null || romSha256.Length != 64) throw new ArgumentException("A full ROM SHA256 is required for the preparation identity.");
            string root = Path.GetFullPath(sourceRoot);
            string specPath = Path.Combine(root, "dqix-release-files.json");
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
                    if (!String.IsNullOrEmpty(name)) allowlisted.Add(name);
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
                if (!File.Exists(Path.Combine(root, name))) throw new FileNotFoundException("Application-only entry is not a shippable file.", Path.Combine(root, name));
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
                string path = Path.Combine(root, name);
                if (!File.Exists(path)) throw new FileNotFoundException("Release allowlisted file is missing.", path);
                hashes[name] = HashFile(path);
            }
            if (!String.IsNullOrEmpty(toolPath))
            {
                string path = Path.Combine(root, toolPath);
                if (!File.Exists(path)) throw new FileNotFoundException("The pinned converter is missing.", path);
                hashes[toolPath] = HashFile(path);
            }

            PreparationIdentity identity = new PreparationIdentity { RomSHA256 = romSha256, ToolSHA256 = String.IsNullOrEmpty(toolPath) ? null : hashes[toolPath] };
            foreach (StageDefinition stage in stages) identity.Stages[stage.Name] = stage;

            List<string> dataNames = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, List<string>> dependencies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (StageDefinition stage in stages)
            {
                List<string> own = new List<string>();
                foreach (string name in stage.Files)
                {
                    if (!allow.Contains(name)) throw new InvalidDataException("Stage " + stage.Name + " depends on a file that is not release-allowlisted: " + name);
                    if (application.Contains(name)) throw new InvalidDataException("Stage " + stage.Name + " depends on an application-only file: " + name);
                    if (!hashes.ContainsKey(name)) throw new InvalidDataException("Stage " + stage.Name + " dependency has no verified hash: " + name);
                    own.Add(name);
                    if (seen.Add(name)) dataNames.Add(name);
                }
                foreach (string name in LegacySources.ForStage(stage.Name))
                {
                    if (!hashes.ContainsKey(name)) throw new InvalidDataException("Stage " + stage.Name + " declares an unknown retired source: " + name);
                    own.Add(name);
                    if (seen.Add(name)) dataNames.Add(name);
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

            // Stage keys follow the declared order, after all upstream keys exist.
            List<StageDefinition> pending = new List<StageDefinition>(stages);
            int guard = 0;
            while (pending.Count > 0)
            {
                if (guard++ > 64) throw new InvalidDataException("Preparation stage dependency graph does not converge.");
                foreach (StageDefinition stage in pending.ToArray())
                {
                    bool ready = true;
                    foreach (string upstream in stage.Upstream) if (!identity.StageKeys.ContainsKey(upstream)) ready = false;
                    if (!ready) continue;
                    List<string> lines = new List<string>();
                    lines.Add(StagePrefix);
                    lines.Add(stage.Name);
                    lines.Add(romSha256);
                    List<KeyValuePair<string, string>> dependencyPairs = new List<KeyValuePair<string, string>>();
                    foreach (string name in dependencies[stage.Name]) dependencyPairs.Add(new KeyValuePair<string, string>(name, hashes[name]));
                    foreach (KeyValuePair<string, string> pair in SortByPath(dependencyPairs)) lines.Add(pair.Key + ":" + pair.Value);
                    List<string> upstreamSorted = new List<string>(stage.Upstream);
                    upstreamSorted.Sort(SortOrder);
                    foreach (string upstream in upstreamSorted) lines.Add("upstream:" + upstream + ":" + identity.StageKeys[upstream]);
                    identity.StageKeys[stage.Name] = CanonicalHash(String.Join("\n", lines));
                    pending.Remove(stage);
                }
            }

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

        static PreparationIdentity FromShippedManifest(string romSha256)
        {
            StageManifest manifest = StageManifest.Load(AppDomain.CurrentDomain.BaseDirectory);
            PreparationIdentity identity = new PreparationIdentity { RomSHA256 = romSha256, ApplicationFingerprint = manifest.ApplicationSHA256, Build = BuildFor(romSha256) };
            foreach (StageDefinition stage in StageTable.All()) identity.Stages[stage.Name] = stage;
            List<string> lines = new List<string>();
            List<string> names = new List<string>();
            foreach (StageManifest.Entry entry in manifest.Stages)
            {
                names.Add(entry.Name + ":" + entry.ImplementationSHA256);
                foreach (string file in entry.Files) identity.DependencyHashes[file] = entry.ImplementationSHA256;
            }
            names.Sort(SortOrder);
            lines.AddRange(names);
            identity.DataLines = lines;
            identity.DataFiles = new List<string>();
            foreach (StageManifest.Entry entry in manifest.Stages)
                foreach (string file in entry.Files)
                    if (!identity.DataFiles.Contains(file)) identity.DataFiles.Add(file);
            identity.DataFiles.Sort(SortOrder);
            identity.DataFingerprint = CanonicalHash(DataPrefix + "\n" + romSha256 + "\n" + String.Join("\n", lines));
            foreach (KeyValuePair<string, string> pair in manifest.StageKeys(romSha256)) identity.StageKeys[pair.Key] = pair.Value;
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
}
