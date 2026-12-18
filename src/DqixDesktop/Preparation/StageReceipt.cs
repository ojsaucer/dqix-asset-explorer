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
            FileInfo info = new FileInfo(path);
            if (info.Length > MaxRecordLength) throw new InvalidDataException("Stage receipt exceeds bound: " + path);
            // Read the receipt through JsonDocument instead of materializing every Files row as a
            // dictionary: the textures receipt lists tens of thousands of rows and was rebuilt into
            // millions of temporary objects on each warm reuse check.
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (JsonDocument document = JsonDocument.Parse(stream))
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Stage receipt is not a JSON object: " + path);
                Receipt receipt = new Receipt
                {
                    Stage = JText(root, "Stage"),
                    Directory = JText(root, "Directory"),
                    RomSHA256 = JText(root, "RomSHA256"),
                    PreparationVersion = JText(root, "PreparationVersion"),
                    Fingerprint = JText(root, "Fingerprint"),
                    ApplicationFingerprint = JText(root, "ApplicationFingerprint"),
                    StageKey = JText(root, "StageKey"),
                    Mode = JText(root, "Mode"),
                    ReusedFrom = JText(root, "ReusedFrom"),
                    Metric = JText(root, "Metric"),
                    ActionMilliseconds = JNumber(root, "ActionMilliseconds"),
                    TotalMilliseconds = JNumber(root, "TotalMilliseconds"),
                    InventorySHA256 = JText(root, "InventorySHA256"),
                    InventorySchemaVersion = (int)JNumber(root, "InventorySchemaVersion"),
                    InventoryEntryCount = (int)JNumber(root, "InventoryEntryCount"),
                    InventoryGenerationMilliseconds = JNumber(root, "InventoryGenerationMilliseconds"),
                    InventorySummaryPath = JText(root, "InventorySummaryPath"),
                    InventorySummarySHA256 = JText(root, "InventorySummarySHA256")
                };
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    if (property.NameEquals("UpstreamKeys") && property.Value.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty pair in property.Value.EnumerateObject())
                            receipt.UpstreamKeys[pair.Name] = JTextValue(pair.Value);
                    }
                    else if (property.NameEquals("Dependencies") && property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement item in property.Value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Object) continue;
                            receipt.Dependencies.Add(new KeyValuePair<string, string>(JText(item, "Path"), JText(item, "SHA256")));
                        }
                    }
                    else if (property.NameEquals("Files") && property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement item in property.Value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Object) continue;
                            receipt.Files.Add(new DqixPreparationFiles.ReceiptFile
                            {
                                Path = JText(item, "Path"),
                                SHA256 = JText(item, "SHA256"),
                                Bytes = (long)JNumber(item, "Bytes")
                            });
                        }
                    }
                }
                return receipt;
            }
        }

        /// <summary>Writes the receipt for a stage that just ran, hashing every file it produced.</summary>
        public static Receipt Write(string buildDirectory, PreparationIdentity identity, StageDefinition stage, string mode, double actionMilliseconds, double totalMilliseconds, string reusedFrom, CancellationToken token, InventoryFields inventory = null)
        {
            string directory = Path.Combine(buildDirectory, stage.Directory);
            System.Diagnostics.Stopwatch captureClock = System.Diagnostics.Stopwatch.StartNew();
            DqixPreparationFiles.ReceiptFile[] files = DqixPreparationFiles.Capture(directory, buildDirectory, token);
            captureClock.Stop();
            if (files == null || files.Length == 0) throw new InvalidDataException("Stage produced no files: " + stage.Name);
            // The stage total includes writing and hashing every output file into this receipt.
            totalMilliseconds += captureClock.Elapsed.TotalMilliseconds;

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
            declared.AddRange(stage.Scripts);
            declared.AddRange(stage.Tools);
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
            string[] problems = new string[receipt.Files.Count];
            Action<int> checkOne = delegate(int i)
            {
                DqixPreparationFiles.ReceiptFile file = receipt.Files[i];
                token.ThrowIfCancellationRequested();
                if (String.IsNullOrEmpty(file.Path) || String.IsNullOrEmpty(file.SHA256)) { problems[i] = "record entry has no path or hash"; return; }
                // A recorded path starts at the build folder, as the script writes it.
                string full = Path.GetFullPath(root + file.Path.TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { problems[i] = "record entry leaves the build: " + file.Path; return; }
                if (!File.Exists(full)) { problems[i] = "missing " + file.Path; return; }
                if (file.Bytes > 0 && new FileInfo(full).Length != file.Bytes) { problems[i] = "size changed " + file.Path; return; }
                string hash = DqixPreparationFiles.Hash(full, token);
                if (!String.Equals(hash, file.SHA256, StringComparison.OrdinalIgnoreCase)) problems[i] = "hash changed " + file.Path;
            };
            if (receipt.Files.Count >= 2)
            {
                var options = new System.Threading.Tasks.ParallelOptions();
                options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
                try { System.Threading.Tasks.Parallel.For(0, receipt.Files.Count, options, checkOne); }
                catch (AggregateException error)
                {
                    OperationCanceledException cancelled = error.InnerException as OperationCanceledException;
                    if (cancelled != null) throw cancelled;
                    if (error.InnerException != null) throw error.InnerException;
                    throw;
                }
            }
            else if (receipt.Files.Count == 1) checkOne(0);
            for (int i = 0; i < problems.Length; i++) if (problems[i] != null) return problems[i];
            return null;
        }

        public static void Save(string buildDirectory, Receipt receipt)
        {
            // Stream the record with Utf8JsonWriter: a textures receipt lists 77,000 files and the
            // former List<object>/Dictionary tree cost hundreds of MB and seconds before writing.
            string json;
            using (MemoryStream stream = new MemoryStream())
            {
                using (Utf8JsonWriter writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("SchemaVersion", SchemaVersion);
                    WriteStringOrNull(writer, "Stage", receipt.Stage);
                    WriteStringOrNull(writer, "Directory", receipt.Directory);
                    WriteStringOrNull(writer, "RomSHA256", receipt.RomSHA256);
                    writer.WriteString("PreparationVersion", receipt.PreparationVersion ?? "");
                    WriteStringOrNull(writer, "Fingerprint", receipt.Fingerprint);
                    WriteStringOrNull(writer, "ApplicationFingerprint", receipt.ApplicationFingerprint);
                    writer.WriteNumber("CacheSchemaVersion", CacheSchemaVersion);
                    WriteStringOrNull(writer, "StageKey", receipt.StageKey);
                    writer.WriteStartObject("UpstreamKeys");
                    foreach (KeyValuePair<string, string> pair in receipt.UpstreamKeys) WriteStringOrNull(writer, pair.Key, pair.Value);
                    writer.WriteEndObject();
                    writer.WriteStartArray("Dependencies");
                    foreach (KeyValuePair<string, string> pair in receipt.Dependencies)
                    {
                        writer.WriteStartObject();
                        WriteStringOrNull(writer, "Path", pair.Key);
                        WriteStringOrNull(writer, "SHA256", pair.Value);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    WriteStringOrNull(writer, "Mode", receipt.Mode);
                    WriteStringOrNull(writer, "ReusedFrom", receipt.ReusedFrom);
                    writer.WriteString("Metric", String.IsNullOrEmpty(receipt.Metric) ? MetricName(receipt.Stage) : receipt.Metric);
                    writer.WriteNumber("ActionMilliseconds", receipt.ActionMilliseconds);
                    writer.WriteNumber("TotalMilliseconds", receipt.TotalMilliseconds);
                    if (!String.IsNullOrEmpty(receipt.InventorySHA256))
                    {
                        writer.WriteString("InventorySHA256", receipt.InventorySHA256);
                        writer.WriteNumber("InventorySchemaVersion", receipt.InventorySchemaVersion);
                        writer.WriteNumber("InventoryEntryCount", receipt.InventoryEntryCount);
                        writer.WriteNumber("InventoryGenerationMilliseconds", receipt.InventoryGenerationMilliseconds);
                        writer.WriteString("InventorySummaryPath", receipt.InventorySummaryPath ?? "");
                        writer.WriteString("InventorySummarySHA256", receipt.InventorySummarySHA256 ?? "");
                    }
                    writer.WriteStartArray("Files");
                    foreach (DqixPreparationFiles.ReceiptFile file in receipt.Files)
                    {
                        writer.WriteStartObject();
                        WriteStringOrNull(writer, "Path", file.Path);
                        WriteStringOrNull(writer, "SHA256", file.SHA256);
                        writer.WriteNumber("Bytes", file.Bytes);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                    writer.Flush();
                }
                json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            }
            // One step: a reader sees the previous record or this one, never a half-written file. The
            // record is written after the stage's output is complete, so it is the commit point.
            AtomicFile.Write(PathFor(buildDirectory, receipt.Stage), json);
        }

        static void WriteStringOrNull(Utf8JsonWriter writer, string name, string value)
        {
            if (value == null) writer.WriteNull(name); else writer.WriteString(name, value);
        }

        static string JText(JsonElement row, string name)
        {
            JsonElement value;
            return row.TryGetProperty(name, out value) ? JTextValue(value) : null;
        }

        static string JTextValue(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.String: return value.GetString();
                case JsonValueKind.Null: case JsonValueKind.Undefined: return null;
                case JsonValueKind.True: return "True";
                case JsonValueKind.False: return "False";
                default: return value.GetRawText();
            }
        }

        static double JNumber(JsonElement row, string name)
        {
            JsonElement value;
            if (!row.TryGetProperty(name, out value)) return 0;
            if (value.ValueKind == JsonValueKind.Number)
            {
                double number;
                return value.TryGetDouble(out number) ? number : 0;
            }
            if (value.ValueKind == JsonValueKind.String)
            {
                double number;
                return Double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : 0;
            }
            return 0;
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
