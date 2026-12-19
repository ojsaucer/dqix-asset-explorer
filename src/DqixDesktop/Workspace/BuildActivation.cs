using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>
    /// Whether a build folder may be used as a prepared workspace. Checkpoint discovery asks this before
    /// it accepts a checkpoint, so a build whose preparation stopped part way, or whose stage record no
    /// longer matches, is never opened and never activated.
    ///
    /// The check is cheap on purpose: it reads the build's own small records (the marker, the run record,
    /// the identity record and one record per stage). It does not re-hash stage output; startup does that
    /// for the files it reads.
    /// </summary>
    public sealed class BuildActivation
    {
        public const string IncompleteMarker = "INCOMPLETE.txt";
        public const string RunRecordName = "preparation-run.json";
        public const string IdentityName = "preparation-identity.json";
        public const string ReceiptPrefix = "stage-";
        /// <summary>Size bound for one build record, in characters. Above this a record is refused and named.</summary>
        public const int RecordMaxLength = 64 * 1024 * 1024;

        /// <summary>complete, stale, incomplete, damaged, unrecorded or invalid.</summary>
        public string State;
        public string Reason;
        public string Build;
        public List<string> Problems = new List<string>();

        /// <summary>
        /// A build may be opened when nothing says it is unfinished. A build with no preparation records
        /// at all (a fixture, or a workspace made by another tool) is allowed and named as unrecorded: its
        /// checkpoint is the only evidence there is, so calling it complete would be a claim.
        ///
        /// A stage record from older code (state stale) is allowed too, and named. Every stage finished and
        /// the file is on disk; what moved is the code that wrote it, which happens on any update. Startup
        /// re-hashes every file it reads, so a stale record is a sentence for the user, not a lock-out.
        /// A missing record, an unfinished marker and a failed run stay refusals.
        /// </summary>
        public bool Usable { get { return State == "complete" || State == "unrecorded" || State == "stale"; } }

        public static BuildActivation Evaluate(string buildDirectory)
        {
            BuildActivation result = new BuildActivation { Build = buildDirectory, State = "invalid", Reason = "" };
            if (String.IsNullOrEmpty(buildDirectory) || !Directory.Exists(buildDirectory))
            {
                result.Reason = "The build folder is not there.";
                return result;
            }
            if (File.Exists(Path.Combine(buildDirectory, IncompleteMarker)))
            {
                result.State = "incomplete";
                result.Reason = "The build keeps its " + IncompleteMarker + " marker: its preparation did not finish.";
                return result;
            }
            // The database schema is independent of the application version. A legacy database
            // without a manifest stays usable; a newer or damaged schema is refused with its reason
            // before any checkpoint or stage output is read.
            DqixDatabaseCompatibility database = DqixDatabaseSchema.Check(buildDirectory);
            if (!database.Usable)
            {
                result.State = database.State;
                result.Reason = database.Reason;
                result.Problems.Add(database.Reason);
                return result;
            }

            bool unreadable;
            Dictionary<string, object> run = Read(Path.Combine(buildDirectory, RunRecordName), result, out unreadable);
            if (unreadable) return result;
            if (run != null)
            {
                object complete;
                if (run.TryGetValue("Complete", out complete) && complete != null && !Convert.ToBoolean(complete, CultureInfo.InvariantCulture))
                {
                    result.State = "incomplete";
                    result.Reason = "The build's run record says its preparation is not complete.";
                    return result;
                }
            }

            Dictionary<string, object> identity = Read(Path.Combine(buildDirectory, IdentityName), result, out unreadable);
            if (unreadable) return result;
            if (identity == null)
            {
                // Nothing recorded either way. An unfinished attempt would have left a marker or a record.
                result.State = "unrecorded";
                result.Reason = "The build carries no preparation records; its checkpoint is the only evidence.";
                return result;
            }

            int checkedStages = 0;
            foreach (Dictionary<string, object> stage in Entries(identity, "Stages"))
            {
                string name = Text(stage, "Stage");
                if (String.IsNullOrEmpty(name)) continue;
                checkedStages++;
                string receiptPath = Path.Combine(buildDirectory, ReceiptPrefix + name + ".json");
                if (!File.Exists(receiptPath))
                {
                    result.State = "incomplete";
                    result.Reason = "Stage " + name + " has no record, so the build did not finish it.";
                    result.Problems.Add("missing stage record: " + name);
                    return result;
                }
                // A record that cannot be parsed is damage, not an older-code stage key: returning here
                // keeps the build unusable, so no discovery path can present it as complete.
                Dictionary<string, object> receipt = Read(receiptPath, result, out unreadable);
                if (unreadable) return result;
                if (receipt == null) continue;
                string recorded = Text(stage, "StageKey"), found = Text(receipt, "StageKey");
                if (!String.IsNullOrEmpty(recorded) && !String.IsNullOrEmpty(found) && !String.Equals(recorded, found, StringComparison.Ordinal))
                {
                    // The stage finished, its output is on disk, and only its recorded code version moved.
                    result.Problems.Add("stage key differs: " + name);
                }
            }
            if (checkedStages == 0)
            {
                result.State = "unrecorded";
                result.Reason = "The build's identity record names no stage.";
                return result;
            }
            result.State = result.Problems.Count == 0 ? "complete" : "damaged";
            result.Reason = result.State == "complete" ? "Every stage has a record that matches the build's identity." : result.Problems[0];
            if (result.Problems.Count > 0)
            {
                // Refuse only what makes the build unreadable. A stage record from older code is named,
                // and the build still opens: the preparation finished, so the data is whole.
                bool unfinished = false;
                foreach (string problem in result.Problems) if (problem.StartsWith("missing stage record", StringComparison.Ordinal)) unfinished = true;
                if (!unfinished)
                {
                    result.State = "stale";
                    result.Reason = "This build finished under older code: " + String.Join("; ", result.Problems.ToArray())
                        + ". Its files are read as they are on disk, and every file the library reads is checked again.";
                }
            }
            return result;
        }

        /// <summary>The build that holds a checkpoint: &lt;build&gt;\checkpoint\x.json or &lt;build&gt;\x.json.</summary>
        public static string BuildOf(string checkpointPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(checkpointPath));
            if (folder == null) return null;
            if (String.Equals(Path.GetFileName(folder), "checkpoint", StringComparison.OrdinalIgnoreCase)) return Path.GetDirectoryName(folder);
            return folder;
        }

        static Dictionary<string, object> Read(string path, BuildActivation result, out bool unreadable)
        {
            unreadable = false;
            if (!File.Exists(path)) return null;
            try
            {
                // A stage record is a record this build wrote itself, and the texture stage's is more
                // than ten megabytes: the default two megabyte bound refused a build that was complete.
                // The bound still exists, at 64 MB, so a runaway record is refused and named.
                Dictionary<string, object> parsed = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path), RecordMaxLength) as Dictionary<string, object>;
                if (parsed == null) throw new InvalidDataException(Path.GetFileName(path) + " is not a JSON object.");
                return parsed;
            }
            catch (Exception error)
            {
                unreadable = true;
                result.State = "damaged";
                result.Reason = Path.GetFileName(path) + " cannot be read: " + error.Message;
                result.Problems.Add(result.Reason);
                return null;
            }
        }

        static IEnumerable<Dictionary<string, object>> Entries(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value)) yield break;
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) yield break;
            foreach (object item in items)
            {
                Dictionary<string, object> entry = item as Dictionary<string, object>;
                if (entry != null) yield return entry;
            }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
    }
}
