using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// Reads and writes stage-&lt;name&gt;.json with the same fields the preparation script writes, so a
    /// build produced here can be resumed by the script and the other way round.
    /// </summary>
    public static class StageReceipt
    {
        public const int SchemaVersion = 1;
        public const int CacheSchemaVersion = 1;
        // A stage record lists every file the stage wrote, so the textures record passes 14 MB.
        public const int MaxRecordLength = 256 * 1024 * 1024;

        public sealed class InventoryFields
        {
            public string SHA256;
            public int SchemaVersion;
            public int EntryCount;
            public double GenerationMilliseconds;
            public string SummaryPath;
            public string SummarySHA256;
        }

        public sealed class Receipt
        {
            public string Stage;
            public string Directory;
            public string RomSHA256;
            public string PreparationVersion;
            public string Fingerprint;
            public string ApplicationFingerprint;
            public string StageKey;
            public string Mode;
            public string ReusedFrom;
            public string Metric;
            public double ActionMilliseconds;
            public double TotalMilliseconds;
            public string InventorySHA256;
            public int InventorySchemaVersion;
            public int InventoryEntryCount;
            public double InventoryGenerationMilliseconds;
            public string InventorySummaryPath;
            public string InventorySummarySHA256;
            public Dictionary<string, string> UpstreamKeys = new Dictionary<string, string>(StringComparer.Ordinal);
            public List<KeyValuePair<string, string>> Dependencies = new List<KeyValuePair<string, string>>();
            public List<DqixPreparationFiles.ReceiptFile> Files = new List<DqixPreparationFiles.ReceiptFile>();
        }

        /// <summary>The version this build carries, which names the source commit it was built from.</summary>
        public static string ResolvePreparationVersion()
        {
            try
            {
                System.Reflection.Assembly assembly = System.Reflection.Assembly.GetEntryAssembly();
                if (assembly != null)
                {
                    object[] found = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
                    if (found != null && found.Length > 0)
                        return ((System.Reflection.AssemblyInformationalVersionAttribute)found[0]).InformationalVersion;
                }
                assembly = typeof(StageReceipt).Assembly;
                object[] own = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
                if (own != null && own.Length > 0)
                    return ((System.Reflection.AssemblyInformationalVersionAttribute)own[0]).InformationalVersion;
                Version version = assembly.GetName().Version;
                if (version != null) return version.ToString();
            }
            catch (Exception) { }
            return "unknown";
        }

        public static string PathFor(string buildDirectory, string stage)
        {
            return Path.Combine(buildDirectory, "stage-" + stage + ".json");
        }

        /// <summary>The one fixed performance metric name for a preparation stage.</summary>
        public static string MetricName(string stage)
        {
            return "load.prep_stage." + stage;
        }

        public static Receipt Read(string path)
        {
            Dictionary<string, object> root = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path), MaxRecordLength) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("Stage receipt is not a JSON object: " + path);
            Receipt receipt = new Receipt
            {
                Stage = Text(root, "Stage"),
                Directory = Text(root, "Directory"),
                RomSHA256 = Text(root, "RomSHA256"),
                PreparationVersion = Text(root, "PreparationVersion"),
                Fingerprint = Text(root, "Fingerprint"),
                ApplicationFingerprint = Text(root, "ApplicationFingerprint"),
                StageKey = Text(root, "StageKey"),
                Mode = Text(root, "Mode"),
                ReusedFrom = Text(root, "ReusedFrom"),
                Metric = Text(root, "Metric"),
                ActionMilliseconds = Number(root, "ActionMilliseconds"),
                TotalMilliseconds = Number(root, "TotalMilliseconds"),
                InventorySHA256 = Text(root, "InventorySHA256"),
                InventorySchemaVersion = (int)Number(root, "InventorySchemaVersion"),
                InventoryEntryCount = (int)Number(root, "InventoryEntryCount"),
                InventoryGenerationMilliseconds = Number(root, "InventoryGenerationMilliseconds"),
                InventorySummaryPath = Text(root, "InventorySummaryPath"),
                InventorySummarySHA256 = Text(root, "InventorySummarySHA256")
            };
            object upstream;
            if (root.TryGetValue("UpstreamKeys", out upstream))
            {
                Dictionary<string, object> map = upstream as Dictionary<string, object>;
                if (map != null) foreach (KeyValuePair<string, object> pair in map) receipt.UpstreamKeys[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
            }
            object dependencies;
            if (root.TryGetValue("Dependencies", out dependencies))
            {
                foreach (object item in AsList(dependencies))
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry == null) continue;
                    receipt.Dependencies.Add(new KeyValuePair<string, string>(Text(entry, "Path"), Text(entry, "SHA256")));
                }
            }
            object files;
            if (root.TryGetValue("Files", out files))
            {
                foreach (object item in AsList(files))
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry == null) continue;
                    receipt.Files.Add(new DqixPreparationFiles.ReceiptFile
                    {
                        Path = Text(entry, "Path"),
                        SHA256 = Text(entry, "SHA256"),
                        Bytes = (long)Number(entry, "Bytes")
                    });
                }
            }
            return receipt;
        }

        /// <summary>Writes the receipt for a stage that just ran, hashing every file it produced.</summary>
        public static Receipt Write(string buildDirectory, PreparationIdentity identity, StageDefinition stage, string mode, double actionMilliseconds, double totalMilliseconds, string reusedFrom, CancellationToken token, InventoryFields inventory = null)
        {
            string directory = Path.Combine(buildDirectory, stage.Directory);
            DqixPreparationFiles.ReceiptFile[] files = DqixPreparationFiles.Capture(directory, buildDirectory, token);
            if (files == null || files.Length == 0) throw new InvalidDataException("Stage produced no files: " + stage.Name);

            Receipt receipt = new Receipt
            {
                Stage = stage.Name,
                Directory = stage.Directory,
                RomSHA256 = identity.RomSHA256,
                PreparationVersion = ResolvePreparationVersion(),
                Fingerprint = identity.DataFingerprint,
                ApplicationFingerprint = identity.ApplicationFingerprint,
                StageKey = identity.StageKeys[stage.Name],
                Mode = mode,
                ReusedFrom = reusedFrom,
                Metric = MetricName(stage.Name),
                ActionMilliseconds = actionMilliseconds,
                TotalMilliseconds = totalMilliseconds
            };
            if (inventory != null)
            {
                receipt.InventorySHA256 = inventory.SHA256;
                receipt.InventorySchemaVersion = inventory.SchemaVersion;
                receipt.InventoryEntryCount = inventory.EntryCount;
                receipt.InventoryGenerationMilliseconds = inventory.GenerationMilliseconds;
                receipt.InventorySummaryPath = inventory.SummaryPath;
                receipt.InventorySummarySHA256 = inventory.SummarySHA256;
            }
            foreach (string upstream in stage.Upstream) receipt.UpstreamKeys[upstream] = identity.StageKeys[upstream];
            List<string> declared = new List<string>(stage.Files);
            declared.AddRange(stage.Bodies);
            foreach (string name in declared)
            {
                string hash;
                identity.DependencyHashes.TryGetValue(name, out hash);
                receipt.Dependencies.Add(new KeyValuePair<string, string>(name, hash));
            }
            receipt.Files.AddRange(files);
            Save(buildDirectory, receipt);
            return receipt;
        }

        /// <summary>
        /// Re-hashes every file the receipt records and compares it with the recorded hash and size.
        /// Returns null when the record and the files on disk agree, otherwise a short reason. A record
        /// that no longer matches its own output is never trusted: the caller redoes the stage.
        /// </summary>
        public static string Verify(string buildDirectory, Receipt receipt, CancellationToken token)
        {
            if (receipt == null) return "no record";
            if (receipt.Files.Count == 0) return "record lists no files";
            string root = Path.GetFullPath(buildDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (DqixPreparationFiles.ReceiptFile file in receipt.Files)
            {
                token.ThrowIfCancellationRequested();
                if (String.IsNullOrEmpty(file.Path) || String.IsNullOrEmpty(file.SHA256)) return "record entry has no path or hash";
                // A recorded path starts at the build folder, as the script writes it.
                string full = Path.GetFullPath(root + file.Path.TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return "record entry leaves the build: " + file.Path;
                if (!File.Exists(full)) return "missing " + file.Path;
                if (file.Bytes > 0 && new FileInfo(full).Length != file.Bytes) return "size changed " + file.Path;
                string hash = DqixPreparationFiles.Hash(full, token);
                if (!String.Equals(hash, file.SHA256, StringComparison.OrdinalIgnoreCase)) return "hash changed " + file.Path;
            }
            return null;
        }

        public static void Save(string buildDirectory, Receipt receipt)
        {
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["SchemaVersion"] = SchemaVersion;
            root["Stage"] = receipt.Stage;
            root["Directory"] = receipt.Directory;
            root["RomSHA256"] = receipt.RomSHA256;
            root["PreparationVersion"] = receipt.PreparationVersion ?? "";
            root["Fingerprint"] = receipt.Fingerprint;
            root["ApplicationFingerprint"] = receipt.ApplicationFingerprint;
            root["CacheSchemaVersion"] = CacheSchemaVersion;
            root["StageKey"] = receipt.StageKey;
            Dictionary<string, object> upstream = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in receipt.UpstreamKeys) upstream[pair.Key] = pair.Value;
            root["UpstreamKeys"] = upstream;
            List<object> dependencies = new List<object>();
            foreach (KeyValuePair<string, string> pair in receipt.Dependencies)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>(StringComparer.Ordinal);
                entry["Path"] = pair.Key;
                entry["SHA256"] = pair.Value;
                dependencies.Add(entry);
            }
            root["Dependencies"] = dependencies;
            root["Mode"] = receipt.Mode;
            root["ReusedFrom"] = receipt.ReusedFrom;
            root["Metric"] = String.IsNullOrEmpty(receipt.Metric) ? MetricName(receipt.Stage) : receipt.Metric;
            root["ActionMilliseconds"] = receipt.ActionMilliseconds;
            root["TotalMilliseconds"] = receipt.TotalMilliseconds;
            if (!String.IsNullOrEmpty(receipt.InventorySHA256))
            {
                root["InventorySHA256"] = receipt.InventorySHA256;
                root["InventorySchemaVersion"] = receipt.InventorySchemaVersion;
                root["InventoryEntryCount"] = receipt.InventoryEntryCount;
                root["InventoryGenerationMilliseconds"] = receipt.InventoryGenerationMilliseconds;
                root["InventorySummaryPath"] = receipt.InventorySummaryPath ?? "";
                root["InventorySummarySHA256"] = receipt.InventorySummarySHA256 ?? "";
            }
            List<object> files = new List<object>();
            foreach (DqixPreparationFiles.ReceiptFile file in receipt.Files)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>(StringComparer.Ordinal);
                entry["Path"] = file.Path;
                entry["SHA256"] = file.SHA256;
                entry["Bytes"] = file.Bytes;
                files.Add(entry);
            }
            root["Files"] = files;
            string json = JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 8 });
            // One step: a reader sees the previous record or this one, never a half-written file. The
            // record is written after the stage's output is complete, so it is the commit point.
            AtomicFile.Write(PathFor(buildDirectory, receipt.Stage), json);
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static double Number(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null) return 0;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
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
