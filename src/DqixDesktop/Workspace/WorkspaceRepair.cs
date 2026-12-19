using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>
    /// Repairs the one damage a move causes: the checkpoint's absolute paths point at the old folder. The
    /// repair rewrites exactly those two fields, only after every manifest has been found and hashed, and
    /// writes a receipt. A valid build is reported and not touched. A build with a missing or changed
    /// manifest is refused: rewriting a path cannot put data back.
    /// </summary>
    public static class WorkspaceRepair
    {
        public const string ReceiptName = "repair.receipt.json";

        public sealed class Result
        {
            public string State;
            public string Action = "none";
            public string Reason;
            public string Checkpoint;
            public string Build;
            public string ManifestDirectory;
            public string DataWorkspace;
            public string ReceiptPath;
            public int Manifests;
            public string CheckpointSHA256;
        }

        public static Result Plan(string workspace)
        {
            PreparedLocation found = PreparedLocation.Locate(workspace);
            Result result = new Result { State = found.State, Reason = found.Reason, Checkpoint = found.Checkpoint, Build = found.Build, ManifestDirectory = found.Manifests, DataWorkspace = found.Data };
            if (RefuseStale(found, result)) return result;
            if (found.State == "damaged" && found.Problems.Count > 0) result.Reason += " (" + String.Join("; ", found.Problems) + ")";
            return result;
        }

        public static Result Repair(string workspace)
        {
            PreparedLocation found = PreparedLocation.Locate(workspace);
            Result result = new Result { State = found.State, Reason = found.Reason, Checkpoint = found.Checkpoint, Build = found.Build, ManifestDirectory = found.Manifests, DataWorkspace = found.Data };
            if (RefuseStale(found, result)) { result.Action = "refused"; return result; }
            if (found.State == "current") { result.Action = "none"; result.Reason = "The build is valid; nothing was written."; return result; }
            if (found.State == "damaged" || String.IsNullOrEmpty(found.Manifests))
            {
                result.Action = "refused";
                if (found.Problems.Count > 0) result.Reason += " (" + String.Join("; ", found.Problems) + ")";
                return result;
            }

            string before = StartupService.Identity(found.Checkpoint).SHA256;
            // Rewrite only the two recorded paths. Every other field keeps its value, so counts, ROM hash
            // and manifest hashes stay exactly as the preparation wrote them.
            string text = File.ReadAllText(found.Checkpoint).TrimStart('\uFEFF');
            Dictionary<string, object> checkpoint = new DqixJsonSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (checkpoint == null) { result.Action = "refused"; result.Reason = "The checkpoint is not a JSON object."; return result; }
            checkpoint["ManifestDirectory"] = found.Manifests;
            checkpoint["DataWorkspace"] = found.Data;
            string json = JsonSerializer.Serialize(checkpoint, new JsonSerializerOptions { WriteIndented = true });
            // One step: a reader sees the old checkpoint or the repaired one, never a half-written file.
            Dqix.Preparation.AtomicFile.Write(found.Checkpoint, json);

            result.Action = "rewritten";
            result.Manifests = CountManifests(checkpoint);
            result.CheckpointSHA256 = StartupService.Identity(found.Checkpoint).SHA256;
            UpdatePointer(found, result.CheckpointSHA256);
            result.Reason = "Two recorded paths now point at this build. Manifests were hashed first; no stage output was touched.";
            result.ReceiptPath = WriteReceipt(found, before, result);
            return result;
        }

        /// <summary>
        /// A schema-2 activation pointer pins the checkpoint hash. The repair rewrite changes that hash,
        /// so a pointer that names this checkpoint is written again with the new hash. A pointer that is
        /// absent, malformed, of another schema or names another build is left alone for discovery or the
        /// migration command to handle; this method never creates or redirects a pointer.
        /// </summary>
        static void UpdatePointer(PreparedLocation found, string checkpointSha256)
        {
            if (String.IsNullOrEmpty(found.Build) || String.IsNullOrEmpty(found.Checkpoint)) return;
            string build = Path.GetFullPath(found.Build).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string scope = Path.GetDirectoryName(build);
            if (String.IsNullOrEmpty(scope)) return;
            string pointerPath = Path.Combine(scope, CheckpointLocator.PointerName);
            if (!File.Exists(pointerPath)) return;
            Dictionary<string, object> pointer;
            try { pointer = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(pointerPath)) as Dictionary<string, object>; }
            catch (Exception) { return; }
            if (pointer == null) return;
            object schemaValue;
            int schema;
            if (!pointer.TryGetValue("SchemaVersion", out schemaValue) || schemaValue == null ||
                !Int32.TryParse(Convert.ToString(schemaValue, CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Integer, CultureInfo.InvariantCulture, out schema) || schema != 2) return;
            string dataRelative = PointerText(pointer, "DataWorkspaceRelative");
            string checkpointRelative = PointerText(pointer, "CheckpointRelative");
            if (String.IsNullOrEmpty(dataRelative) || String.IsNullOrEmpty(checkpointRelative) || Path.IsPathRooted(dataRelative) || Path.IsPathRooted(checkpointRelative)) return;
            string dataRoot = Path.GetFullPath(Path.Combine(scope, dataRelative.Replace('/', '\\')));
            if (!WorkspaceLocator.IsInside(dataRoot, scope)) return;
            string resolved = Path.GetFullPath(Path.Combine(dataRoot, checkpointRelative.Replace('/', '\\')));
            if (!String.Equals(resolved, Path.GetFullPath(found.Checkpoint), StringComparison.OrdinalIgnoreCase)) return;
            string recorded = PointerText(pointer, "CheckpointSHA256");
            if (String.Equals(recorded, checkpointSha256, StringComparison.OrdinalIgnoreCase)) return;
            pointer["CheckpointSHA256"] = checkpointSha256;
            Dqix.Preparation.AtomicFile.Write(pointerPath, JsonSerializer.Serialize(pointer, new JsonSerializerOptions { WriteIndented = true }));
        }

        static string PointerText(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        /// <summary>
        /// A stage record whose key does not match the preparation identity was written for other code.
        /// Startup reads such a build and names it stale, because every file it reads is checked again;
        /// repair only rewrites paths, so it must not touch a build whose stage identity is no longer
        /// the one this build recorded. The activation rules stay the one place that decides this.
        /// </summary>
        static bool RefuseStale(PreparedLocation found, Result result)
        {
            if (String.IsNullOrEmpty(found.Build)) return false;
            BuildActivation activation = BuildActivation.Evaluate(found.Build);
            if (activation.State != "stale") return false;
            result.State = activation.State;
            result.Reason = "The build's stage record does not match its preparation identity: " + activation.Reason;
            return true;
        }

        static int CountManifests(Dictionary<string, object> checkpoint)
        {
            object value;
            if (!checkpoint.TryGetValue("Manifests", out value)) return 0;
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return 0;
            int count = 0;
            foreach (object item in items) if (item is Dictionary<string, object>) count++;
            return count;
        }

        static string WriteReceipt(PreparedLocation found, string before, Result result)
        {
            string path = Path.Combine(Path.GetDirectoryName(found.Checkpoint), ReceiptName);
            Dictionary<string, object> receipt = new Dictionary<string, object>();
            receipt["SchemaVersion"] = 1;
            receipt["RepairedAt"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            receipt["Build"] = found.Build;
            receipt["Checkpoint"] = found.Checkpoint;
            receipt["CheckpointSHA256Before"] = before;
            receipt["CheckpointSHA256After"] = result.CheckpointSHA256;
            receipt["RecordedManifestsBefore"] = found.RecordedManifests;
            receipt["RecordedDataBefore"] = found.RecordedData;
            receipt["ManifestsNow"] = found.Manifests;
            receipt["DataNow"] = found.Data;
            receipt["ManifestsChecked"] = result.Manifests;
            receipt["StageOutputsTouched"] = 0;
            Dqix.Preparation.AtomicFile.Write(path, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }
    }
}
