using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dqix.Working;

namespace Dqix.Working
{
    public sealed class DqixRawExportFamilySummary
    {
        public string Family = "";
        public int InventoryRows;
        public int GapRows;
        public int Rows;
        public int Passed;
        public int Failed;
        public int Refused;
        public long Bytes;
        public long InventoryBytes;
    }

    public sealed class DqixRawExportPair
    {
        public string ResourceId = "";
        public string MemberName = "";
        public string Result = "";
        public string Error = "";
    }

    public sealed class DqixUniversalRawExportVerificationResult
    {
        public int InventoryRows;
        public int GapRows;
        public int NonGapRows;
        public int Attempted;
        public int Passed;
        public int Failed;
        public int Refused;
        public int Skipped;
        public int NestedRows;
        public int NestedPassed;
        public int DuplicateRows;
        public int DuplicatePassed;
        public int UnknownNonGapRows;
        public int UnknownNonGapPassed;
        public int RefusedNonGapRows;
        public int RefusedNonGapPassed;
        public int WrapperOnlyNonGapRows;
        public int WrapperOnlyNonGapPassed;
        public int SpecializedViewerRows;
        public int GenericInspectorRows;
        public int GenericInspectorPassed;
        public int GenericInspectorHexOk;
        public int GenericInspectorHexFailed;
        public int NamedNoPanelRows;
        public int NonGapNamedNoPanelRows;
        public int EmptyOutcomeRows;
        public int NonGapEmptyOutcomeRows;
        public long TotalBytesExported;
        public long TotalBytesReadBack;
        public long SweepMs;
        public long PathStyleCheckMs;
        public long EmptyGpc2CheckMs;
        public int PathStyleContainerCount;
        public int PathStyleContainerPassed;
        public int EmptyGpc2Count;
        public int EmptyGpc2RawPassed;
        public int EmptyGpc2VerifierAccepted;
        public int EmptyGpc2PackageRefused;
        public readonly List<DqixRawExportFamilySummary> Families = new List<DqixRawExportFamilySummary>();
        public readonly List<string> FirstFailures = new List<string>();
        public readonly List<string> PathStyleContainers = new List<string>();
        public readonly List<DqixRawExportPair> PathStyleExports = new List<DqixRawExportPair>();
        public readonly List<string> EmptyGpc2Rows = new List<string>();
        public readonly List<DqixRawExportPair> EmptyGpc2Checks = new List<DqixRawExportPair>();
    }

    /// <summary>
    /// Full raw-export verification over the canonical universal inventory and one real ROM.
    /// Every non-gap row is exported to disk through DqixAllFilesStore.ExtractSingle (the same
    /// path as All Files single export and the generic inspector), re-read from disk with a fresh
    /// SHA-256, and compared with the inventory Size and SHA-256. The exported file is removed
    /// after hashing so no game bytes stay behind; the manifest records every row's outcome.
    /// Also checks every path-style container member export, both empty GPC2 rows, generic
    /// inspector hex reads, and that every inventory row has a visible route outcome.
    /// </summary>
    public static class DqixUniversalRawExportVerifier
    {
        static string HexHash(byte[] hash)
        {
            StringBuilder text = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        static string HashBytes(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create()) return HexHash(sha.ComputeHash(bytes));
        }

        static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                return HexHash(sha.ComputeHash(input));
        }

        static string Csv(string value)
        {
            string text = value ?? "";
            if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 && text.IndexOf('\r') < 0 && text.IndexOf('\n') < 0) return text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        static string CsvLine(string[] cells)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(Csv(cells[i]));
            }
            return text.ToString();
        }

        static bool IsGap(DqixInventoryRow row)
        {
            string category = (row.ResourceCategory ?? "").Trim();
            string layer = (row.Layer ?? "").Trim();
            return String.Equals(category, "unreferenced", StringComparison.OrdinalIgnoreCase)
                || String.Equals(layer, "gap", StringComparison.OrdinalIgnoreCase);
        }

        static string FamilyName(DqixInventoryRow row)
        {
            string family = (row.ResourceCategory ?? "").Trim().ToLowerInvariant();
            return family.Length == 0 ? "unknown" : family;
        }

        static string ClassifyFailure(string message)
        {
            string text = message ?? "";
            if (text.IndexOf("refused", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("not a plain file name", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("Unsafe", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("escapes", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0)
                return "REFUSED";
            return "FAIL";
        }

        static void DeleteTree(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void WriteManifestRow(StreamWriter writer, DqixInventoryRow row, string family, string viewer,
            string savedName, long savedBytes, string diskHash, string result, string failureReason, bool failuresFile)
        {
            string[] cells = failuresFile
                ? new string[] {
                    row.ResourceId ?? "", row.OriginalPath ?? "", family, (row.DetectedFormat ?? "").Trim(),
                    row.Layer ?? "", row.Depth.ToString(CultureInfo.InvariantCulture),
                    row.ParentResourceId ?? "", row.DuplicateOf ?? "",
                    row.Size.ToString(CultureInfo.InvariantCulture), row.SHA256 ?? "",
                    diskHash ?? "", result, failureReason ?? "", viewer ?? ""
                }
                : new string[] {
                    row.ResourceId ?? "", row.OriginalPath ?? "", family, (row.DetectedFormat ?? "").Trim(),
                    row.Layer ?? "", row.Depth.ToString(CultureInfo.InvariantCulture),
                    row.ParentResourceId ?? "", row.DuplicateOf ?? "",
                    row.Size.ToString(CultureInfo.InvariantCulture), row.SHA256 ?? "",
                    savedName ?? "", savedBytes.ToString(CultureInfo.InvariantCulture), diskHash ?? "",
                    result, failureReason ?? "", viewer ?? ""
                };
            writer.WriteLine(CsvLine(cells));
        }

        static string[] TreeFiles(string root)
        {
            if (!Directory.Exists(root)) return new string[0];
            string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }

        static bool CheckPathStyleExport(DqixContainerView view, DqixInventoryRow childRow, string parentDir,
            bool allMembers, out string error)
        {
            error = "";
            string output = null;
            try
            {
                output = allMembers ? view.ExportAllTo(parentDir) : view.ExportMemberTo(0, parentDir);
                string[] files = TreeFiles(output);
                if (files.Length != 1)
                {
                    error = "Export wrote " + files.Length.ToString(CultureInfo.InvariantCulture) + " file(s), expected 1.";
                    return false;
                }
                string file = files[0];
                long length = new FileInfo(file).Length;
                if (length != childRow.Size)
                {
                    error = "Exported length " + length.ToString(CultureInfo.InvariantCulture) + " differs from inventory Size " + childRow.Size.ToString(CultureInfo.InvariantCulture) + ".";
                    return false;
                }
                string hash = HashFile(file);
                if (!String.Equals(hash, childRow.SHA256, StringComparison.OrdinalIgnoreCase))
                {
                    error = "Exported SHA-256 " + hash + " differs from inventory SHA-256 " + childRow.SHA256 + ".";
                    return false;
                }
                string relative = file.Substring(output.TrimEnd(Path.DirectorySeparatorChar).Length).TrimStart(Path.DirectorySeparatorChar);
                if (relative.IndexOf(':') >= 0)
                {
                    error = "Exported relative path still contains a colon: " + relative;
                    return false;
                }
                return true;
            }
            catch (Exception errorThrown)
            {
                error = errorThrown.Message;
                return false;
            }
            finally
            {
                DeleteTree(output);
            }
        }

        public static DqixUniversalRawExportVerificationResult Run(
            DqixUniversalInventory inventory, string romPath, string workspace,
            string stagingRoot, string manifestCsv, string failuresCsv, int expectedNonGapRows)
        {
            if (inventory == null) throw new ArgumentNullException("inventory");
            if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.", "romPath");
            if (String.IsNullOrWhiteSpace(workspace)) throw new ArgumentException("Workspace is required.", "workspace");
            if (String.IsNullOrWhiteSpace(stagingRoot)) throw new ArgumentException("Staging root is required.", "stagingRoot");
            if (String.IsNullOrWhiteSpace(manifestCsv)) throw new ArgumentException("Manifest CSV path is required.", "manifestCsv");
            if (String.IsNullOrWhiteSpace(failuresCsv)) throw new ArgumentException("Failures CSV path is required.", "failuresCsv");

            stagingRoot = Path.GetFullPath(stagingRoot);
            workspace = Path.GetFullPath(workspace);
            manifestCsv = Path.GetFullPath(manifestCsv);
            failuresCsv = Path.GetFullPath(failuresCsv);
            if (Directory.Exists(stagingRoot))
            {
                string[] existing = Directory.GetFileSystemEntries(stagingRoot);
                if (existing.Length > 0) throw new InvalidDataException("Staging directory is not empty: " + stagingRoot);
            }
            else
            {
                Directory.CreateDirectory(stagingRoot);
            }
            string manifestDir = Path.GetDirectoryName(manifestCsv);
            if (!String.IsNullOrEmpty(manifestDir)) Directory.CreateDirectory(manifestDir);
            string failuresDir = Path.GetDirectoryName(failuresCsv);
            if (!String.IsNullOrEmpty(failuresDir)) Directory.CreateDirectory(failuresDir);

            DqixUniversalRawExportVerificationResult result = new DqixUniversalRawExportVerificationResult();
            Dictionary<string, DqixRawExportFamilySummary> families =
                new Dictionary<string, DqixRawExportFamilySummary>(StringComparer.Ordinal);
            Dictionary<string, int> idSeen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (DqixInventoryRow check in inventory.Entries)
            {
                if (check == null) throw new InvalidDataException("Inventory contains a null row.");
                if (String.IsNullOrEmpty(check.ResourceId)) throw new InvalidDataException("Inventory contains a row with an empty ResourceId.");
                if (idSeen.ContainsKey(check.ResourceId)) throw new InvalidDataException("Inventory contains a duplicate ResourceId: " + check.ResourceId);
                idSeen[check.ResourceId] = 1;
            }

            UTF8Encoding utf8 = new UTF8Encoding(false);
            StreamWriter manifestWriter = new StreamWriter(new FileStream(manifestCsv, FileMode.Create, FileAccess.Write, FileShare.None, 1048576), utf8);
            StreamWriter failureWriter = new StreamWriter(new FileStream(failuresCsv, FileMode.Create, FileAccess.Write, FileShare.None, 65536), utf8);
            try
            {
                manifestWriter.WriteLine("occurrence_id,source_path,family,format,layer,depth,parent_occurrence_id,duplicate_of,byte_size,inventory_sha256,exported_file_name,exported_bytes,exported_sha256,export_result,failure_reason,route_viewer");
                failureWriter.WriteLine("occurrence_id,source_path,family,format,layer,depth,parent_occurrence_id,duplicate_of,byte_size,inventory_sha256,exported_sha256,export_result,failure_reason,route_viewer");

                Stopwatch sweep = Stopwatch.StartNew();
                using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
                {
                    foreach (DqixInventoryRow row in inventory.Entries)
                    {
                        result.InventoryRows++;
                        string family = FamilyName(row);
                        DqixRawExportFamilySummary stat;
                        if (!families.TryGetValue(family, out stat))
                        {
                            stat = new DqixRawExportFamilySummary();
                            stat.Family = family;
                            families[family] = stat;
                        }
                        stat.InventoryRows++;
                        bool gap = IsGap(row);

                        DqixAllFilesRouteResult route = DqixAllFilesRoute.Route(row);
                        string viewer = route == null ? "" : (route.HasViewer ? (route.Viewer ?? "") : "(no viewer)");
                        if (route == null || (!route.HasViewer && String.IsNullOrEmpty(route.Reason)))
                        {
                            result.EmptyOutcomeRows++;
                            if (!gap) result.NonGapEmptyOutcomeRows++;
                            if (result.FirstFailures.Count < 100)
                                result.FirstFailures.Add((row.ResourceId ?? "") + ": All Files route has no viewer and no named reason.");
                        }
                        else if (route.HasViewer)
                        {
                            if (route.IsGenericInspector) result.GenericInspectorRows++;
                            else result.SpecializedViewerRows++;
                        }
                        else
                        {
                            result.NamedNoPanelRows++;
                            if (!gap) result.NonGapNamedNoPanelRows++;
                        }

                        if (gap)
                        {
                            stat.GapRows++;
                            result.GapRows++;
                            continue;
                        }

                        result.NonGapRows++;
                        result.Attempted++;
                        stat.Rows++;
                        stat.InventoryBytes += row.Size;
                        bool nested = row.Depth > 0;
                        bool duplicate = !String.IsNullOrEmpty(row.DuplicateOf);
                        if (nested) result.NestedRows++;
                        if (duplicate) result.DuplicateRows++;
                        if (row.IsUnknown) result.UnknownNonGapRows++;
                        if (row.IsRefused) result.RefusedNonGapRows++;
                        if (row.IsWrapperOnly) result.WrapperOnlyNonGapRows++;

                        string savedName = DqixAllFilesStore.SafeFileName(row);
                        string savedPath = Path.Combine(stagingRoot, savedName);
                        try { if (File.Exists(savedPath)) File.Delete(savedPath); }
                        catch (Exception stale)
                        {
                            throw new IOException("Cannot clear staging file before export: " + savedPath + " (" + stale.Message + ")", stale);
                        }

                        string exportResult = "PASS";
                        string failureReason = "";
                        string writtenName = "";
                        string diskHash = "";
                        long savedBytes = 0;
                        DqixExtractionResult extraction = null;
                        try
                        {
                            extraction = DqixAllFilesStore.ExtractSingle(session, row, workspace, stagingRoot);
                            if (extraction.Written != 1 || extraction.Failures.Count != 0 || extraction.Manifest.Count != 1)
                            {
                                failureReason = extraction.Failures.Count > 0
                                    ? extraction.Failures[0]
                                    : "Extraction wrote " + extraction.Written.ToString(CultureInfo.InvariantCulture) + " file(s) for " + row.ResourceId + ".";
                                exportResult = ClassifyFailure(failureReason);
                            }
                            else if (!File.Exists(savedPath))
                            {
                                exportResult = "FAIL";
                                failureReason = "Saved file not found after extraction: " + savedName;
                            }
                            else
                            {
                                writtenName = savedName;
                                savedBytes = new FileInfo(savedPath).Length;
                                diskHash = HashFile(savedPath);
                                if (savedBytes != row.Size)
                                {
                                    exportResult = "FAIL";
                                    failureReason = "Saved length " + savedBytes.ToString(CultureInfo.InvariantCulture)
                                        + " differs from inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + ".";
                                }
                                else if (!String.Equals(diskHash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                                {
                                    exportResult = "FAIL";
                                    failureReason = "Saved disk SHA-256 " + diskHash + " differs from inventory SHA-256 " + row.SHA256 + ".";
                                }
                            }
                        }
                        catch (Exception error)
                        {
                            exportResult = ClassifyFailure(error.Message);
                            failureReason = error.Message;
                        }
                        try
                        {
                            if (File.Exists(savedPath)) File.Delete(savedPath);
                        }
                        catch (Exception cleanup)
                        {
                            if (exportResult == "PASS")
                            {
                                exportResult = "FAIL";
                                failureReason = "Could not remove staging file after hash check: " + cleanup.Message;
                            }
                        }

                        if (exportResult == "PASS")
                        {
                            result.Passed++;
                            stat.Passed++;
                            result.TotalBytesExported += row.Size;
                            result.TotalBytesReadBack += savedBytes;
                            stat.Bytes += savedBytes;
                            if (nested) result.NestedPassed++;
                            if (duplicate) result.DuplicatePassed++;
                            if (row.IsUnknown) result.UnknownNonGapPassed++;
                            if (row.IsRefused) result.RefusedNonGapPassed++;
                            if (row.IsWrapperOnly) result.WrapperOnlyNonGapPassed++;
                            if (route != null && route.IsGenericInspector)
                            {
                                result.GenericInspectorPassed++;
                                try
                                {
                                    string hex = session.ReadHexRange(row.ResourceId, 0, 256);
                                    if (String.IsNullOrEmpty(hex)) throw new InvalidDataException("Hex read returned no text.");
                                    result.GenericInspectorHexOk++;
                                }
                                catch (Exception hexError)
                                {
                                    result.GenericInspectorHexFailed++;
                                    if (result.FirstFailures.Count < 100)
                                        result.FirstFailures.Add(row.ResourceId + " (generic inspector hex): " + hexError.Message);
                                }
                            }
                        }
                        else
                        {
                            if (exportResult == "REFUSED") { result.Refused++; stat.Refused++; }
                            else { result.Failed++; stat.Failed++; }
                            if (result.FirstFailures.Count < 100)
                                result.FirstFailures.Add(row.ResourceId + ": " + failureReason);
                            WriteManifestRow(failureWriter, row, family, viewer, writtenName, savedBytes, diskHash, exportResult, failureReason, true);
                        }

                        WriteManifestRow(manifestWriter, row, family, viewer, writtenName, savedBytes, diskHash, exportResult, failureReason, false);

                        if (result.Attempted % 5000 == 0)
                            Console.Error.WriteLine("raw-export progress: attempted=" + result.Attempted.ToString(CultureInfo.InvariantCulture)
                                + " passed=" + result.Passed.ToString(CultureInfo.InvariantCulture)
                                + " failed=" + result.Failed.ToString(CultureInfo.InvariantCulture)
                                + " refused=" + result.Refused.ToString(CultureInfo.InvariantCulture)
                                + " elapsed_ms=" + sweep.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
                    }
                }
                sweep.Stop();
                result.SweepMs = sweep.ElapsedMilliseconds;
            }
            finally
            {
                manifestWriter.Dispose();
                failureWriter.Dispose();
            }

            List<string> familyNames = new List<string>(families.Keys);
            familyNames.Sort(StringComparer.Ordinal);
            foreach (string name in familyNames) result.Families.Add(families[name]);

            if (expectedNonGapRows > 0 && result.NonGapRows != expectedNonGapRows)
                throw new InvalidDataException("Non-gap rows " + result.NonGapRows.ToString(CultureInfo.InvariantCulture)
                    + " differ from expected " + expectedNonGapRows.ToString(CultureInfo.InvariantCulture) + ".");
            result.Skipped = 0;

            // Path-style member exports: the 12 nested NARCs whose member names are stored Windows
            // build paths ("G:/XENLON/..."). They must export through the container and package paths.
            Stopwatch pathWatch = Stopwatch.StartNew();
            Dictionary<string, string> pathParents = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                if (String.IsNullOrEmpty(row.ParentResourceId)) continue;
                DqixInventoryRow parent = inventory.Find(row.ParentResourceId);
                if (parent == null) continue;
                string parentPath = (parent.OriginalPath ?? "") + "!";
                string rowPath = row.OriginalPath ?? "";
                if (!rowPath.StartsWith(parentPath, StringComparison.Ordinal)) continue;
                string memberName = rowPath.Substring(parentPath.Length);
                if (memberName.IndexOf(':') >= 0) pathParents[row.ParentResourceId] = "1";
            }
            List<string> parentIds = new List<string>(pathParents.Keys);
            parentIds.Sort(StringComparer.Ordinal);
            result.PathStyleContainerCount = parentIds.Count;
            using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
            {
                foreach (string parentId in parentIds)
                {
                    DqixRawExportPair pair = new DqixRawExportPair();
                    pair.ResourceId = parentId;
                    try
                    {
                        DqixInventoryRow containerRow = inventory.Find(parentId);
                        if (containerRow == null) throw new InvalidDataException("Container row not found: " + parentId);
                        if (containerRow.Size > DqixResourceAccess.MaxRangeBytes)
                            throw new InvalidDataException("Container row is larger than the bounded range read: " + parentId);
                        byte[] bytes = session.ReadRange(parentId, 0, (int)containerRow.Size);
                        if (bytes.Length != containerRow.Size)
                            throw new InvalidDataException("Container byte count differs from inventory Size.");
                        string rowHash = HashBytes(bytes);
                        if (!String.Equals(rowHash, containerRow.SHA256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Container bytes differ from inventory SHA-256.");
                        DqixContainerView view = DqixContainerReader.Read(bytes, containerRow.OriginalFilename, null);
                        if (view.MemberCount < 1) throw new InvalidDataException("Container has no members.");
                        DqixArchiveMember member = view.MemberAt(0);
                        pair.MemberName = member.Named ? member.Name : "";
                        if (String.IsNullOrEmpty(pair.MemberName) || pair.MemberName.IndexOf(':') < 0)
                            throw new InvalidDataException("Container member name is not a Windows-style path: " + pair.MemberName);
                        DqixInventoryRow childRow = inventory.Find(parentId + "!0");
                        if (childRow == null) throw new InvalidDataException("Child row not found: " + parentId + "!0");
                        string error;
                        if (!CheckPathStyleExport(view, childRow, stagingRoot, false, out error))
                            throw new InvalidDataException("Single member export failed: " + error);
                        if (!CheckPathStyleExport(view, childRow, stagingRoot, true, out error))
                            throw new InvalidDataException("All-member export failed: " + error);
                        pair.Result = "PASS";
                        result.PathStyleContainerPassed++;
                    }
                    catch (Exception error)
                    {
                        pair.Result = "FAIL";
                        pair.Error = error.Message;
                        if (result.FirstFailures.Count < 100)
                            result.FirstFailures.Add("path-style " + parentId + ": " + error.Message);
                    }
                    result.PathStyleExports.Add(pair);
                    result.PathStyleContainers.Add(parentId + "|" + pair.MemberName + "|" + pair.Result + (pair.Error.Length > 0 ? "|" + pair.Error : ""));
                }
            }
            pathWatch.Stop();
            result.PathStyleCheckMs = pathWatch.ElapsedMilliseconds;

            // Empty GPC2 packages: raw bytes must export and hash-match; DqixGpcVerifier accepts the
            // header with 0 members; DqixPackage keeps its named refusal.
            Stopwatch emptyWatch = Stopwatch.StartNew();
            List<DqixInventoryRow> emptyRows = new List<DqixInventoryRow>();
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                if (IsGap(row)) continue;
                if (String.Equals((row.DetectedFormat ?? "").Trim(), "GPC2", StringComparison.OrdinalIgnoreCase) && row.ChildCount == 0)
                    emptyRows.Add(row);
            }
            result.EmptyGpc2Count = emptyRows.Count;
            using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
            {
                foreach (DqixInventoryRow row in emptyRows)
                {
                    DqixRawExportPair pair = new DqixRawExportPair();
                    pair.ResourceId = row.ResourceId;
                    string saved = Path.Combine(stagingRoot, DqixAllFilesStore.SafeFileName(row));
                    try
                    {
                        if (row.Size > DqixResourceAccess.MaxRangeBytes)
                            throw new InvalidDataException("Empty GPC2 row is larger than the bounded range read.");
                        byte[] bytes = session.ReadRange(row.ResourceId, 0, (int)row.Size);
                        if (bytes.Length != row.Size) throw new InvalidDataException("Stored byte count differs from inventory Size.");
                        string streamHash = HashBytes(bytes);
                        if (!String.Equals(streamHash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Stored bytes differ from inventory SHA-256.");
                        if (File.Exists(saved)) File.Delete(saved);
                        DqixExtractionResult extraction = DqixAllFilesStore.ExtractSingle(session, row, workspace, stagingRoot);
                        if (extraction.Written != 1 || extraction.Failures.Count != 0 || !File.Exists(saved))
                            throw new InvalidDataException("Raw export failed: " + (extraction.Failures.Count > 0 ? extraction.Failures[0] : "no file written."));
                        long length = new FileInfo(saved).Length;
                        string diskHash = HashFile(saved);
                        if (length != row.Size || !String.Equals(diskHash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Saved raw file size or SHA-256 differs from inventory.");
                        result.EmptyGpc2RawPassed++;

                        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
                        if (!String.Equals(archive.Signature, "GPC2", StringComparison.OrdinalIgnoreCase) || archive.Members.Count != 0)
                            throw new InvalidDataException("DqixGpcVerifier did not read a zero-member GPC2 package.");
                        result.EmptyGpc2VerifierAccepted++;

                        bool refused = false;
                        string refusal = "";
                        try { DqixPackage.Read(bytes, row.OriginalPath); }
                        catch (InvalidDataException packageRefusal) { refused = true; refusal = packageRefusal.Message; }
                        if (!refused || refusal != "A package with no members is not a package.")
                            throw new InvalidDataException("DqixPackage empty-package refusal changed: " + (refused ? refusal : "no refusal"));
                        result.EmptyGpc2PackageRefused++;
                        pair.Result = "PASS";
                    }
                    catch (Exception error)
                    {
                        pair.Result = "FAIL";
                        pair.Error = error.Message;
                        if (result.FirstFailures.Count < 100)
                            result.FirstFailures.Add("empty GPC2 " + row.ResourceId + ": " + error.Message);
                    }
                    finally
                    {
                        try { if (File.Exists(saved)) File.Delete(saved); } catch (IOException) { }
                    }
                    result.EmptyGpc2Checks.Add(pair);
                    result.EmptyGpc2Rows.Add(row.ResourceId + "|" + row.Size.ToString(CultureInfo.InvariantCulture) + "|" + row.SHA256 + "|" + pair.Result + (pair.Error.Length > 0 ? "|" + pair.Error : ""));
                }
            }
            emptyWatch.Stop();
            result.EmptyGpc2CheckMs = emptyWatch.ElapsedMilliseconds;

            return result;
        }
    }
}
