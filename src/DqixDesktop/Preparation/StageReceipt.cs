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

        public sealed class Receipt
        {
            public string Stage;
            public string Directory;
            public string RomSHA256;
            public string Fingerprint;
            public string ApplicationFingerprint;
            public string StageKey;
            public string Mode;
            public string ReusedFrom;
            public double ActionMilliseconds;
            public double TotalMilliseconds;
            public Dictionary<string, string> UpstreamKeys = new Dictionary<string, string>(StringComparer.Ordinal);
            public List<KeyValuePair<string, string>> Dependencies = new List<KeyValuePair<string, string>>();
            public List<DqixPreparationFiles.ReceiptFile> Files = new List<DqixPreparationFiles.ReceiptFile>();
        }

        public static string PathFor(string buildDirectory, string stage)
        {
            return Path.Combine(buildDirectory, "stage-" + stage + ".json");
        }

        public static Receipt Read(string path)
        {
            Dictionary<string, object> root = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("Stage receipt is not a JSON object: " + path);
            Receipt receipt = new Receipt
            {
                Stage = Text(root, "Stage"),
                Directory = Text(root, "Directory"),
                RomSHA256 = Text(root, "RomSHA256"),
                Fingerprint = Text(root, "Fingerprint"),
                ApplicationFingerprint = Text(root, "ApplicationFingerprint"),
                StageKey = Text(root, "StageKey"),
                Mode = Text(root, "Mode"),
                ReusedFrom = Text(root, "ReusedFrom"),
                ActionMilliseconds = Number(root, "ActionMilliseconds"),
                TotalMilliseconds = Number(root, "TotalMilliseconds")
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
        public static Receipt Write(string buildDirectory, PreparationIdentity identity, StageDefinition stage, string mode, double actionMilliseconds, double totalMilliseconds, string reusedFrom, CancellationToken token)
        {
            string directory = Path.Combine(buildDirectory, stage.Directory);
            DqixPreparationFiles.ReceiptFile[] files = DqixPreparationFiles.Capture(directory, buildDirectory, token);
            if (files == null || files.Length == 0) throw new InvalidDataException("Stage produced no files: " + stage.Name);

            Receipt receipt = new Receipt
            {
                Stage = stage.Name,
                Directory = stage.Directory,
                RomSHA256 = identity.RomSHA256,
                Fingerprint = identity.DataFingerprint,
                ApplicationFingerprint = identity.ApplicationFingerprint,
                StageKey = identity.StageKeys[stage.Name],
                Mode = mode,
                ReusedFrom = reusedFrom,
                ActionMilliseconds = actionMilliseconds,
                TotalMilliseconds = totalMilliseconds
            };
            foreach (string upstream in stage.Upstream) receipt.UpstreamKeys[upstream] = identity.StageKeys[upstream];
            foreach (string name in stage.Files)
            {
                string hash;
                identity.DependencyHashes.TryGetValue(name, out hash);
                receipt.Dependencies.Add(new KeyValuePair<string, string>(name, hash));
            }
            receipt.Files.AddRange(files);
            Save(buildDirectory, receipt);
            return receipt;
        }

        public static void Save(string buildDirectory, Receipt receipt)
        {
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["SchemaVersion"] = SchemaVersion;
            root["Stage"] = receipt.Stage;
            root["Directory"] = receipt.Directory;
            root["RomSHA256"] = receipt.RomSHA256;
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
            root["ActionMilliseconds"] = receipt.ActionMilliseconds;
            root["TotalMilliseconds"] = receipt.TotalMilliseconds;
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
            File.WriteAllText(PathFor(buildDirectory, receipt.Stage), json);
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
