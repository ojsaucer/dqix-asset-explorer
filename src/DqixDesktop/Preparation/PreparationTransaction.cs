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
    /// One preparation at a time per build folder. The kernel holds the file for as long as the stream
    /// is open, so a second process on the same build is refused instead of writing into the same
    /// folders. The lock is released by the operating system when the process ends, however it ends.
    /// </summary>
    public sealed class PreparationLock : IDisposable
    {
        public const string FileName = ".preparation.lock";
        FileStream stream;
        public string Build;

        public static PreparationLock Acquire(string buildDirectory)
        {
            string build = AtomicFile.Resolve(buildDirectory);
            Directory.CreateDirectory(build);
            string path = Path.Combine(build, FileName);
            try
            {
                return new PreparationLock { Build = build, stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None) };
            }
            catch (IOException error)
            {
                throw new PreparationRefusedException("Another preparation is using this build; wait for it to finish or start it on a separate workspace. Build: "
                    + build + " (" + error.Message + ")", error);
            }
        }

        public void Dispose()
        {
            if (stream == null) return;
            try { stream.Dispose(); } finally { stream = null; }
        }
    }

    /// <summary>
    /// What one recovery did. Written to recovery-&lt;transaction&gt;.json beside the build, so a repair
    /// is a record and not a silent delete.
    /// </summary>
    public sealed class RecoveryOutcome
    {
        public string Build;
        public string Journal;
        public string TransactionId;
        public string Stage;
        public string Action;
        public string Detail;
        public string RecordPath;
    }

    /// <summary>
    /// The transaction around one stage. Before a stage touches anything, a journal says which stage is
    /// running, where its output goes, which older output is kept aside and which record described the
    /// folder before the attempt. The journal is written first and removed last; the stage's own record
    /// is written in one atomic step after its output is complete. A crash therefore leaves at most one
    /// journal, and <see cref="Recover"/> puts the build back to the last valid state on the next run.
    /// </summary>
    public sealed class PreparationTransaction
    {
        public const string JournalName = "preparation-transaction.json";
        public const string Kind = "dqix-preparation-transaction";
        public const string PartialMarkerSuffix = ".partial";
        public const int SchemaVersion = 1;

        public string Build;
        public string TransactionId;
        public string Stage;
        public string StageDirectory;
        public bool Staged;
        public string TargetPath;
        public string PreviousPath;
        public string StagingPath;
        public string ReceiptBefore;
        public string ReceiptPath;

        public string PartialMarker { get { return Path.Combine(Build, "." + Stage + PartialMarkerSuffix); } }
        public string JournalPath { get { return Path.Combine(Build, JournalName); } }

        /// <summary>
        /// Writes the journal for this attempt, before any folder is touched. <paramref name="hadPrevious"/>
        /// is true when an output folder already exists; <paramref name="receiptBefore"/> is the hash of the
        /// record that described it, or null when it had none.
        /// </summary>
        public static PreparationTransaction Begin(string buildDirectory, string stage, string directory, bool staged, bool hadPrevious, string receiptBefore, string stagingName, Action<string> log)
        {
            PreparationTransaction transaction = new PreparationTransaction
            {
                Build = AtomicFile.Resolve(buildDirectory),
                TransactionId = Guid.NewGuid().ToString("N"),
                Stage = stage,
                StageDirectory = directory,
                Staged = staged,
                ReceiptBefore = receiptBefore
            };
            transaction.TargetPath = Path.Combine(transaction.Build, directory);
            // A junction, a symbolic link or a mount point under a stage's name is not stage output. It is
            // refused before the journal is written, so nothing is moved and nothing outside the build is
            // touched.
            if (Directory.Exists(transaction.TargetPath))
            {
                try { AtomicFile.Resolve(transaction.TargetPath); }
                catch (IOException error) { throw new PreparationRefusedException("Stage " + stage + " refused: " + error.Message, error); }
            }
            // The kept-aside name is fixed now, so the journal can name it before the folder is moved.
            transaction.PreviousPath = transaction.TargetPath + ".previous-" + transaction.TransactionId;
            transaction.StagingPath = stagingName;
            transaction.ReceiptPath = StageReceipt.PathFor(transaction.Build, stage);
            Dictionary<string, object> journal = new Dictionary<string, object>(StringComparer.Ordinal);
            journal["SchemaVersion"] = SchemaVersion;
            journal["Kind"] = Kind;
            journal["TransactionId"] = transaction.TransactionId;
            journal["Stage"] = stage;
            journal["Directory"] = directory;
            journal["Mode"] = staged ? "staged" : "direct";
            journal["HadPrevious"] = hadPrevious;
            journal["ReceiptBefore"] = receiptBefore;
            journal["Staging"] = stagingName == null ? null : Path.GetFileName(stagingName);
            journal["StartedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            AtomicFile.Write(transaction.JournalPath, JsonSerializer.Serialize(journal, new JsonSerializerOptions { WriteIndented = true }));
            if (log != null) log("Transaction " + transaction.TransactionId.Substring(0, 12) + " opened for stage " + stage + (staged ? " (staged)" : " (direct)"));
            return transaction;
        }

        /// <summary>Moves the existing output aside. It is put back if this attempt fails.</summary>
        public void KeepPrevious()
        {
            if (!Directory.Exists(TargetPath)) return;
            if (Directory.Exists(PreviousPath)) Directory.Delete(PreviousPath, true);
            Directory.Move(TargetPath, PreviousPath);
        }

        /// <summary>Promotes a complete staged directory, creating its destination parent when needed.</summary>
        public static void PromoteStagedDirectory(string stagingPath, string targetPath)
        {
            if (String.IsNullOrWhiteSpace(stagingPath)) throw new ArgumentException("A staging directory is required.", "stagingPath");
            if (String.IsNullOrWhiteSpace(targetPath)) throw new ArgumentException("A target directory is required.", "targetPath");

            string staging = Path.GetFullPath(stagingPath);
            string target = Path.GetFullPath(targetPath);
            string parent = Path.GetDirectoryName(target);
            if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            Directory.Move(staging, target);
        }

        /// <summary>The output is complete and recorded. The journal is removed; the kept output is not needed.</summary>
        public void Complete()
        {
            if (PreviousPath != null && Directory.Exists(PreviousPath)) Directory.Delete(PreviousPath, true);
            if (StagingPath != null && Directory.Exists(StagingPath)) Directory.Delete(StagingPath, true);
            if (File.Exists(PartialMarker)) File.Delete(PartialMarker);
            if (File.Exists(JournalPath)) File.Delete(JournalPath);
            DropStalePrevious(Build, StageDirectory);
        }

        /// <summary>
        /// This attempt is undone by the caller: the previous output is back in place and this attempt's
        /// folders are gone. Only the journal is left to close.
        /// </summary>
        public void Abort(bool rollbackSucceeded)
        {
            // The journal is the only record that a rollback is still owed. Close it only after
            // the previous output is confirmed back in place; a failed rollback keeps it.
            if (rollbackSucceeded && File.Exists(JournalPath)) File.Delete(JournalPath);
        }

        public static void DropStalePrevious(string build, string directory)
        {
            try
            {
                foreach (string leftover in System.IO.Directory.GetDirectories(build, directory + ".previous-*"))
                    System.IO.Directory.Delete(leftover, true);
            }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { }
        }

        /// <summary>
        /// Puts the build back to its last valid state after an interrupted attempt, and records what it
        /// did. Returns null when there is nothing to recover.
        ///
        /// The rules are chosen so that valid data is never deleted:
        /// <list type="bullet">
        /// <item>a record that matches its folder means the attempt finished: the output is kept;</item>
        /// <item>the kept-aside folder is gone but the folder and its old record are here means the move
        /// aside never happened: the folder is the old, valid output and is kept;</item>
        /// <item>otherwise this attempt is unfinished: its folders are dropped and the kept-aside folder is
        /// put back, and the older record is kept when it still matches the journal's record hash;</item>
        /// <item>when the kept-aside folder the journal names is gone and the folder is gone too, nothing
        /// can be put back: recovery stops and keeps every byte for inspection.</item>
        /// </list>
        /// </summary>
        public static RecoveryOutcome Recover(string buildDirectory, CancellationToken token)
        {
            string build = AtomicFile.Resolve(buildDirectory);
            string journalPath = Path.Combine(build, JournalName);
            if (!File.Exists(journalPath))
            {
                // No journal: an unfinished marker can only come from a build written before journals
                // existed. Its staging folder is unfinished by definition; nothing else is touched.
                DropOrphanStaging(build);
                return null;
            }

            Dictionary<string, object> journal = ReadJournal(journalPath);
            string id = Text(journal, "TransactionId");
            string stage = Text(journal, "Stage");
            string directory = Text(journal, "Directory");
            string receiptBefore = Text(journal, "ReceiptBefore");
            string stagingName = Text(journal, "Staging");
            foreach (string name in new string[] { stage, directory, stagingName })
            {
                if (String.IsNullOrEmpty(name)) continue;
                if (Path.GetFileName(name) != name || name == ".." || name == ".")
                    throw new InvalidDataException("Preparation journal names a path outside the build: " + name + " (" + journalPath + ")");
            }

            string target = Path.Combine(build, directory);
            string previous = Path.Combine(build, directory + ".previous-" + id);
            string staging = String.IsNullOrEmpty(stagingName) ? null : Path.Combine(build, stagingName);
            string receiptPath = StageReceipt.PathFor(build, stage);
            string marker = Path.Combine(build, "." + stage + PartialMarkerSuffix);

            token.ThrowIfCancellationRequested();
            string receiptProblem = ReceiptProblem(build, receiptPath, token);
            RecoveryOutcome outcome = new RecoveryOutcome { Build = build, Journal = journalPath, TransactionId = id, Stage = stage };

            if (receiptProblem == null && Directory.Exists(target))
            {
                outcome.Action = "kept-committed";
                outcome.Detail = "The stage's record matches its folder, so the finished output is kept.";
                DeleteFolder(staging);
                DeleteFolder(previous);
            }
            else if (!Directory.Exists(previous) && !String.IsNullOrEmpty(receiptBefore) && Directory.Exists(target))
            {
                outcome.Action = "kept-previous-in-place";
                outcome.Detail = "The older output was never moved aside, so it is still here and is kept; the unfinished attempt was dropped.";
                DeleteFolder(staging);
            }
            else if (!Directory.Exists(previous) && !String.IsNullOrEmpty(receiptBefore))
            {
                // The older output is neither kept aside nor in place: this cannot be repaired by deleting.
                throw new InvalidDataException("Preparation recovery is ambiguous for stage " + stage + ": its kept-aside output and its folder are both gone. "
                    + "Every byte and the journal are retained at " + build + "; use a fresh build, or inspect " + journalPath + ".");
            }
            else
            {
                bool restoredPrevious = Directory.Exists(previous);
                outcome.Action = restoredPrevious ? "restored-previous" : "dropped-unfinished";
                outcome.Detail = restoredPrevious
                    ? "The unfinished attempt was dropped and the output from before it is back in place."
                    : "The unfinished attempt was dropped; it had no earlier output, so the stage has none.";
                DeleteFolder(staging);
                DeleteFolder(target);
                if (restoredPrevious) Directory.Move(previous, target);
                // The older record still describes the restored output when it is the exact record
                // the journal saw before this attempt. Keep it so the stage stays verifiable and reusable;
                // drop it when it is absent or describes the unfinished output instead.
                bool keepReceipt = false;
                if (restoredPrevious && !String.IsNullOrEmpty(receiptBefore) && File.Exists(receiptPath))
                {
                    try
                    {
                        keepReceipt = String.Equals(PreparationIdentityCalculator.HashFile(receiptPath), receiptBefore, StringComparison.OrdinalIgnoreCase);
                    }
                    catch (IOException) { keepReceipt = false; }
                    catch (UnauthorizedAccessException) { keepReceipt = false; }
                }
                if (!keepReceipt && File.Exists(receiptPath)) File.Delete(receiptPath);
            }
            if (File.Exists(marker)) File.Delete(marker);

            outcome.RecordPath = WriteRecoveryRecord(build, outcome);
            if (File.Exists(journalPath)) File.Delete(journalPath);
            DropStalePrevious(build, directory);
            return outcome;
        }

        static string ReceiptProblem(string build, string receiptPath, CancellationToken token)
        {
            if (!File.Exists(receiptPath)) return "no record";
            try
            {
                StageReceipt.Receipt receipt = StageReceipt.Read(receiptPath);
                return StageReceipt.Verify(build, receipt, token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { return error.Message; }
        }

        static void DeleteFolder(string path)
        {
            if (path != null && Directory.Exists(path)) Directory.Delete(path, true);
        }

        static void DropOrphanStaging(string build)
        {
            try
            {
                foreach (string marker in Directory.GetFiles(build, ".*" + PartialMarkerSuffix))
                {
                    string name = Path.GetFileName(marker);
                    string stage = name.Substring(1, name.Length - 1 - PartialMarkerSuffix.Length);
                    foreach (string leftover in Directory.GetDirectories(build, "." + stage + ".staging-*")) Directory.Delete(leftover, true);
                    File.Delete(marker);
                }
            }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { }
        }

        static string WriteRecoveryRecord(string build, RecoveryOutcome outcome)
        {
            Dictionary<string, object> record = new Dictionary<string, object>(StringComparer.Ordinal);
            record["SchemaVersion"] = SchemaVersion;
            record["Kind"] = "dqix-preparation-recovery";
            record["TransactionId"] = outcome.TransactionId;
            record["Stage"] = outcome.Stage;
            record["Action"] = outcome.Action;
            record["Detail"] = outcome.Detail;
            record["RecoveredUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string path = Path.Combine(build, "recovery-" + outcome.TransactionId + ".json");
            AtomicFile.Write(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }

        static Dictionary<string, object> ReadJournal(string path)
        {
            Dictionary<string, object> journal = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (journal == null) throw new InvalidDataException("The preparation journal is not a JSON object: " + path);
            object schema, kind;
            if (!journal.TryGetValue("SchemaVersion", out schema) || Convert.ToInt32(schema, CultureInfo.InvariantCulture) != SchemaVersion
                || !journal.TryGetValue("Kind", out kind) || Convert.ToString(kind, CultureInfo.InvariantCulture) != Kind)
                throw new InvalidDataException("Unsupported preparation journal; nothing was changed: " + path);
            string id = Text(journal, "TransactionId");
            Guid parsed;
            if (String.IsNullOrEmpty(id) || !Guid.TryParseExact(id, "N", out parsed) || parsed.ToString("N") != id)
                throw new InvalidDataException("Preparation journal has no valid transaction id; nothing was changed: " + path);
            if (String.IsNullOrEmpty(Text(journal, "Stage")) || String.IsNullOrEmpty(Text(journal, "Directory")))
                throw new InvalidDataException("Preparation journal names no stage; nothing was changed: " + path);
            return journal;
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        // ---- activation pointer ----------------------------------------------------------------

        public const string PointerName = "prepared-workspace.json";
        public const string CheckpointName = "viewer-checkpoint.json";

        /// <summary>
        /// Writes the one record that says which build a workspace is using. It is written after the last
        /// stage record, in one step, so discovery never follows a half-written pointer.
        /// </summary>
        static string RelativePath(string rootDirectory, string targetPath)
        {
            string root = Path.GetFullPath(rootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string target = Path.GetFullPath(targetPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!AtomicFile.Inside(target, root)) throw new InvalidOperationException("A prepared path must stay inside its managed root: " + target);
            string relative = target.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (String.IsNullOrEmpty(relative)) throw new InvalidOperationException("A prepared relative path cannot be empty.");
            return relative;
        }

        public static string Activate(string scopeDirectory, string buildDirectory, string romSha256, string checkpointSha256)
        {
            string scope = AtomicFile.Resolve(scopeDirectory);
            string build = AtomicFile.Resolve(buildDirectory);
            if (!AtomicFile.Inside(build, scope)) throw new InvalidOperationException("A build must stay inside its ROM scope: " + build);
            string checkpoint = Path.Combine(build, StageTable.CheckpointDirectory, CheckpointName);
            if (!File.Exists(checkpoint)) throw new FileNotFoundException("A complete build must have a checkpoint before it is activated.", checkpoint);
            // Record the database schema version separately from the application version. A new
            // preparation writes schema 2 and a portable pointer; an application-only update does
            // not change either the manifest or the build's data/stage keys.
            string fingerprint = "";
            string identityPath = Path.Combine(build, "preparation-identity.json");
            if (File.Exists(identityPath))
            {
                try
                {
                    Dictionary<string, object> identity = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(identityPath), StageReceipt.MaxRecordLength) as Dictionary<string, object>;
                    if (identity != null)
                    {
                        object value;
                        if (identity.TryGetValue("DataFingerprint", out value) && value != null) fingerprint = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                    }
                }
                catch (Exception) { }
            }
            DqixDatabaseSchema.WriteManifest(build, romSha256, fingerprint, Path.GetFileName(build), StageReceipt.ResolvePreparationVersion(), 0);
            string dataRelative = RelativePath(scope, build);
            string checkpointRelative = RelativePath(build, checkpoint);
            Dictionary<string, object> pointer = new Dictionary<string, object>(StringComparer.Ordinal);
            pointer["SchemaVersion"] = 2;
            pointer["Kind"] = "dqix-prepared-workspace";
            pointer["RomSHA256"] = romSha256;
            pointer["Build"] = Path.GetFileName(build);
            if (!String.IsNullOrEmpty(fingerprint)) pointer["Fingerprint"] = fingerprint;
            pointer["DataWorkspaceRelative"] = dataRelative;
            pointer["CheckpointRelative"] = checkpointRelative;
            pointer["CheckpointSHA256"] = checkpointSha256;
            pointer["WrittenUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string path = Path.Combine(scope, PointerName);
            AtomicFile.Write(path, JsonSerializer.Serialize(pointer, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }
    }
}
