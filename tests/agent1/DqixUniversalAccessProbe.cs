using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dqix.Working;

namespace Dqix.Working
{
    public sealed class DqixRawFamilyAudit
    {
        public string Family = "";
        public int Rows;
        public int ReadHashVerified;
        public int Failures;
        public int SampleRows;
        public int SamplePass;
        public int SampleFail;
        public long SampleBytes;
    }

    public sealed class DqixRawSampleAudit
    {
        public string Family = "";
        public string Format = "";
        public string Layer = "";
        public int Depth;
        public string IdentificationStatus = "";
        public string ParsingStatus = "";
        public bool Duplicate;
        public string DetectionConfidence = "";
        public string ResourceId = "";
        public string OriginalPath = "";
        public long Size;
        public string Status = "";
        public string SavedSHA256 = "";
        public string InventorySHA256 = "";
        public string Error = "";
    }

    public sealed class DqixRawAccessAuditResult
    {
        public int TotalRows;
        public int SizeVerified;
        public int ReadHashVerified;
        public int ReadFailures;
        public long TotalBytesHashed;
        public int Strata;
        public int SampleRows;
        public int SamplePass;
        public int SampleFail;
        public long SampleBytes;
        public long ReadElapsedMs;
        public long ExtractElapsedMs;
        public int NoPanelNonGapRows;
        public int NoPanelMetadataOk;
        public int NoPanelHexOk;
        public int NoPanelExtractPass;
        public int NoPanelExtractFail;
        public long NoPanelBytes;
        public readonly List<string> NoPanelReasons = new List<string>();
        public readonly List<DqixRawFamilyAudit> Families = new List<DqixRawFamilyAudit>();
        public readonly List<DqixRawSampleAudit> Samples = new List<DqixRawSampleAudit>();
        public readonly List<string> FirstFailures = new List<string>();
    }

    /// <summary>
    /// Read-only access audit over one universal inventory and one real ROM. Every row is resolved
    /// and streamed through DqixResourceSession.ReadRange and hashed against the inventory SHA-256.
    /// One smallest row per stratum (family, format, layer, depth, identification, parsing,
    /// duplicate flag, confidence) is then extracted through DqixAllFilesStore.ExtractSingle and the
    /// saved file is re-read from disk and hashed. Sample files are written only under tempDir and
    /// deleted after hashing.
    /// </summary>
    public static class DqixUniversalAccessProbe
    {
        static string HexHash(byte[] hash)
        {
            StringBuilder text = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                return HexHash(sha.ComputeHash(input));
        }

        static string StrataKey(DqixInventoryRow row, out string family, out string format, out string layer,
            out int depth, out string ident, out string parse, out bool duplicate, out string confidence)
        {
            family = String.IsNullOrEmpty(row.ResourceCategory) ? "unknown" : row.ResourceCategory.Trim().ToLowerInvariant();
            format = String.IsNullOrEmpty(row.DetectedFormat) ? "unknown" : row.DetectedFormat.Trim().ToUpperInvariant();
            layer = String.IsNullOrEmpty(row.Layer) ? "" : row.Layer;
            depth = row.Depth;
            ident = String.IsNullOrEmpty(row.IdentificationStatus) ? "" : row.IdentificationStatus;
            parse = String.IsNullOrEmpty(row.ParsingStatus) ? "" : row.ParsingStatus;
            duplicate = !String.IsNullOrEmpty(row.DuplicateOf);
            confidence = String.IsNullOrEmpty(row.DetectionConfidence) ? "" : row.DetectionConfidence;
            return family + "|" + format + "|" + layer + "|" + depth.ToString(CultureInfo.InvariantCulture) + "|"
                + ident + "|" + parse + "|" + (duplicate ? "dup" : "unique") + "|" + confidence;
        }

        static string HashRowStream(DqixResourceSession session, DqixInventoryRow row, out long hashed)
        {
            hashed = 0;
            using (SHA256 sha = SHA256.Create())
            {
                if (row.Size == 0)
                {
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    return HexHash(sha.Hash);
                }
                long offset = 0;
                while (offset < row.Size)
                {
                    int chunk = (int)Math.Min((long)DqixResourceAccess.MaxRangeBytes, row.Size - offset);
                    byte[] bytes = session.ReadRange(row.ResourceId, offset, chunk);
                    if (bytes.Length == 0) throw new EndOfStreamException("No bytes returned at offset " + offset.ToString(CultureInfo.InvariantCulture) + ".");
                    sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
                    offset += bytes.Length;
                    hashed += bytes.Length;
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return HexHash(sha.Hash);
            }
        }

        public static DqixRawAccessAuditResult Run(DqixUniversalInventory inventory, string romPath, string workspace, string tempDir)
        {
            if (inventory == null) throw new ArgumentNullException("inventory");
            DqixRawAccessAuditResult result = new DqixRawAccessAuditResult();
            Dictionary<string, DqixRawFamilyAudit> families = new Dictionary<string, DqixRawFamilyAudit>(StringComparer.Ordinal);
            Dictionary<string, DqixInventoryRow> smallest = new Dictionary<string, DqixInventoryRow>(StringComparer.Ordinal);
            Dictionary<string, DqixRawFamilyAudit> sampleFamilies = new Dictionary<string, DqixRawFamilyAudit>(StringComparer.Ordinal);

            System.Diagnostics.Stopwatch readWatch = System.Diagnostics.Stopwatch.StartNew();
            using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
            {
                foreach (DqixInventoryRow row in inventory.Entries)
                {
                    result.TotalRows++;
                    string family, format, layer, ident, parse, confidence;
                    int depth;
                    bool duplicate;
                    string key = StrataKey(row, out family, out format, out layer, out depth, out ident, out parse, out duplicate, out confidence);
                    DqixRawFamilyAudit stat;
                    if (!families.TryGetValue(family, out stat))
                    {
                        stat = new DqixRawFamilyAudit();
                        stat.Family = family;
                        families[family] = stat;
                    }
                    stat.Rows++;
                    DqixInventoryRow currentSmallest;
                    if (!smallest.TryGetValue(key, out currentSmallest) || row.Size < currentSmallest.Size) smallest[key] = row;
                    try
                    {
                        long size = session.Size(row.ResourceId);
                        if (size != row.Size)
                            throw new InvalidDataException("Size " + size.ToString(CultureInfo.InvariantCulture) + " differs from inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + ".");
                        result.SizeVerified++;
                        long hashed;
                        string hash = HashRowStream(session, row, out hashed);
                        result.TotalBytesHashed += hashed;
                        if (!String.Equals(hash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Streamed SHA-256 " + hash + " differs from inventory SHA-256 " + row.SHA256 + ".");
                        result.ReadHashVerified++;
                        stat.ReadHashVerified++;
                    }
                    catch (Exception error)
                    {
                        result.ReadFailures++;
                        stat.Failures++;
                        if (result.FirstFailures.Count < 50)
                            result.FirstFailures.Add(row.ResourceId + ": " + error.Message);
                    }
                }
                result.ReadElapsedMs = readWatch.ElapsedMilliseconds;

                System.Diagnostics.Stopwatch extractWatch = System.Diagnostics.Stopwatch.StartNew();
                string samplesRoot = Path.Combine(Path.GetFullPath(tempDir), "raw-samples-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(samplesRoot);
                List<string> keys = new List<string>(smallest.Keys);
                keys.Sort(StringComparer.Ordinal);
                result.Strata = keys.Count;
                int index = 0;
                try
                {
                    foreach (string key in keys)
                    {
                        DqixInventoryRow row = smallest[key];
                        string family, format, layer, ident, parse, confidence;
                        int depth;
                        bool duplicate;
                        StrataKey(row, out family, out format, out layer, out depth, out ident, out parse, out duplicate, out confidence);
                        DqixRawSampleAudit sample = new DqixRawSampleAudit();
                        sample.Family = family;
                        sample.Format = format;
                        sample.Layer = layer;
                        sample.Depth = depth;
                        sample.IdentificationStatus = ident;
                        sample.ParsingStatus = parse;
                        sample.Duplicate = duplicate;
                        sample.DetectionConfidence = confidence;
                        sample.ResourceId = row.ResourceId;
                        sample.OriginalPath = row.OriginalPath;
                        sample.Size = row.Size;
                        sample.InventorySHA256 = row.SHA256;
                        result.SampleRows++;
                        DqixRawFamilyAudit famStat;
                        if (!sampleFamilies.TryGetValue(family, out famStat))
                        {
                            families.TryGetValue(family, out famStat);
                            if (famStat == null)
                            {
                                famStat = new DqixRawFamilyAudit();
                                famStat.Family = family;
                            }
                            sampleFamilies[family] = famStat;
                        }
                        famStat.SampleRows++;
                        string folder = Path.Combine(samplesRoot, "s" + index.ToString("D3", CultureInfo.InvariantCulture));
                        Directory.CreateDirectory(folder);
                        index++;
                        try
                        {
                            DqixExtractionResult extraction = DqixAllFilesStore.ExtractSingle(session, row, workspace, folder);
                            if (extraction.Written != 1 || extraction.Failures.Count > 0 || extraction.Manifest.Count != 1)
                                throw new InvalidDataException(extraction.Failures.Count > 0 ? extraction.Failures[0] : "Extraction wrote " + extraction.Written.ToString(CultureInfo.InvariantCulture) + " file(s).");
                            string saved = Path.Combine(folder, DqixAllFilesStore.SafeFileName(row));
                            if (!File.Exists(saved)) throw new FileNotFoundException("Saved file not found after extraction: " + saved);
                            long savedLength = new FileInfo(saved).Length;
                            if (savedLength != row.Size)
                                throw new InvalidDataException("Saved length " + savedLength.ToString(CultureInfo.InvariantCulture) + " differs from inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + ".");
                            string diskHash = HashFile(saved);
                            sample.SavedSHA256 = diskHash;
                            if (!String.Equals(diskHash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Saved disk SHA-256 " + diskHash + " differs from inventory SHA-256 " + row.SHA256 + ".");
                            sample.Status = "PASS";
                            result.SamplePass++;
                            famStat.SamplePass++;
                            famStat.SampleBytes += row.Size;
                            result.SampleBytes += row.Size;
                            try { File.Delete(saved); } catch (IOException) { }
                        }
                        catch (Exception error)
                        {
                            sample.Status = "FAIL";
                            sample.Error = error.Message;
                            result.SampleFail++;
                            famStat.SampleFail++;
                            if (result.FirstFailures.Count < 50)
                                result.FirstFailures.Add(row.ResourceId + " (extract): " + error.Message);
                        }
                        result.Samples.Add(sample);
                    }
                }
                finally
                {
                    try { if (Directory.Exists(samplesRoot)) Directory.Delete(samplesRoot, true); } catch (IOException) { }
                }
                result.ExtractElapsedMs = extractWatch.ElapsedMilliseconds;
            }

            List<string> familyNames = new List<string>(families.Keys);
            familyNames.Sort(StringComparer.Ordinal);
            foreach (string name in familyNames) result.Families.Add(families[name]);

            RunNoPanelNonGap(inventory, romPath, workspace, tempDir, result);
            return result;
        }

        static void RunNoPanelNonGap(DqixUniversalInventory inventory, string romPath, string workspace, string tempDir, DqixRawAccessAuditResult result)
        {
            string root = Path.Combine(Path.GetFullPath(tempDir), "nopanel-samples-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Dictionary<string, int> reasons = new Dictionary<string, int>(StringComparer.Ordinal);
            int index = 0;
            try
            {
                using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
                {
                    foreach (DqixInventoryRow row in inventory.Entries)
                    {
                        if (row == null) continue;
                        bool isGap = String.Equals(row.ResourceCategory, "unreferenced", StringComparison.OrdinalIgnoreCase)
                            || String.Equals(row.Layer, "gap", StringComparison.OrdinalIgnoreCase);
                        if (isGap) continue;
                        DqixAllFilesRouteResult route = DqixAllFilesRoute.Route(row);
                        if (route.HasViewer && !route.IsGenericInspector) continue;
                        result.NoPanelNonGapRows++;
                        string reason = String.IsNullOrEmpty(route.Reason) ? "(empty reason)" : route.Reason;
                        int seen;
                        reasons.TryGetValue(reason, out seen);
                        reasons[reason] = seen + 1;
                        try
                        {
                            string hex = session.ReadHexRange(row.ResourceId, 0, 256);
                            if (String.IsNullOrEmpty(hex)) throw new InvalidDataException("Hex read returned no text.");
                            if (!String.IsNullOrEmpty(row.ResourceId) && row.OriginalFilename != null && row.Size == session.Size(row.ResourceId))
                                result.NoPanelMetadataOk++;
                            else
                                throw new InvalidDataException("Metadata or size check failed for " + row.ResourceId + ".");
                            result.NoPanelHexOk++;
                            string folder = Path.Combine(root, "n" + index.ToString("D4", CultureInfo.InvariantCulture));
                            index++;
                            Directory.CreateDirectory(folder);
                            DqixExtractionResult extraction = DqixAllFilesStore.ExtractSingle(session, row, workspace, folder);
                            if (extraction.Written != 1 || extraction.Failures.Count > 0 || extraction.Manifest.Count != 1)
                                throw new InvalidDataException(extraction.Failures.Count > 0 ? extraction.Failures[0] : "Extraction wrote " + extraction.Written.ToString(CultureInfo.InvariantCulture) + " file(s).");
                            string saved = Path.Combine(folder, DqixAllFilesStore.SafeFileName(row));
                            if (!File.Exists(saved)) throw new FileNotFoundException("Saved file not found after extraction: " + saved);
                            long savedLength = new FileInfo(saved).Length;
                            if (savedLength != row.Size) throw new InvalidDataException("Saved length differs from inventory Size.");
                            string diskHash = HashFile(saved);
                            if (!String.Equals(diskHash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Saved disk SHA-256 differs from inventory SHA-256.");
                            result.NoPanelExtractPass++;
                            result.NoPanelBytes += row.Size;
                            try { File.Delete(saved); } catch (IOException) { }
                        }
                        catch (Exception error)
                        {
                            result.NoPanelExtractFail++;
                            if (result.FirstFailures.Count < 50)
                                result.FirstFailures.Add(row.ResourceId + " (no-panel): " + error.Message);
                        }
                    }
                }
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { }
            }
            List<KeyValuePair<string, int>> ordered = new List<KeyValuePair<string, int>>(reasons);
            ordered.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            foreach (KeyValuePair<string, int> pair in ordered)
                result.NoPanelReasons.Add(pair.Value.ToString(CultureInfo.InvariantCulture) + "|" + pair.Key);
        }
    }
}
