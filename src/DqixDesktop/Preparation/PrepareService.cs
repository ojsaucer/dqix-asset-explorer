using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>What one preparation attempt did.</summary>
    public sealed class PreparationRun
    {
        public string RomPath;
        public string RomSHA256;
        public string ScopeDirectory;
        public string BuildDirectory;
        public string DataFingerprint;
        public string ApplicationFingerprint;
        public string IdentityPath;
        public string RunPath;
        public bool Complete;
        public double TotalMilliseconds;
        public List<StageOutcome> Stages = new List<StageOutcome>();
    }

    public sealed class StageOutcome
    {
        public string Name;
        public string Status;
        public double Milliseconds;
        public string Detail;
    }

    /// <summary>
    /// Prepares a workspace from a ROM in C#. Stages that have a C# body run here; every other stage is
    /// recorded as script-only and is not run, so the build keeps its INCOMPLETE marker and cannot be
    /// mistaken for a finished workspace.
    ///
    /// Every stage runs inside a transaction: a journal is written before anything is touched, the older
    /// output is kept aside, the new output is complete before it takes the older one's place, and the
    /// stage's record is written last in one atomic step. A cancelled run, a failed stage and a killed
    /// process all leave the build at its last valid state, and the next run puts back anything an
    /// interrupted process left behind.
    /// </summary>
    public static class PrepareService
    {
        public const string IncompleteMarker = "INCOMPLETE.txt";
        public const string IncompleteText = "Preparation is incomplete until all stages and launcher validation succeed.";

        public static PreparationRun Run(string sourceRoot, string romPath, string workspaceRoot, CancellationToken token, Action<string> progress)
        {
            if (progress == null) progress = delegate(string message) { };
            Stopwatch runClock = Stopwatch.StartNew();
            // The folder is refused here, before one byte is written, with the same rule startup applies:
            // a workspace inside the program folder is never prepared and then refused on the next start.
            Dqix.Working.WorkspaceLocator.AssertPreparationWorkspace(workspaceRoot, sourceRoot, romPath);
            DqixRomIdentity rom = DqixRomImport.Read(romPath);
            if (!rom.Supported) throw new InvalidDataException(rom.Reason);

            progress("Reading preparation identity");
            PreparationIdentity identity = PreparationIdentityCalculator.Compute(sourceRoot, rom.SHA256);

            string scope = DqixRomImport.ResolveWorkspace(rom, workspaceRoot);
            // The preparation owns this folder, so it makes it private before it writes anything under
            // it: every folder below inherits a rule that names only this user and SYSTEM, on any volume
            // that can hold one (F-22).
            if (!DqixViewerStartup.PrivateWorkspaceFolder(scope))
                progress("The folder cannot hold a current-user-only rule, so other accounts on this computer may read it: " + scope + ".");
            WriteScopeIdentity(scope, rom.SHA256);
            // A published single file carries its converter, its movie decoder, its preparation data and
            // its helper sources inside itself. Write them into the workspace before the first stage reads
            // or runs one, so a preparation needs nothing beside the exe.
            string runtime = Dqix.Working.DqixRuntimeLayout.Workspace ?? workspaceRoot;
            if (!String.IsNullOrEmpty(runtime))
            {
                Dqix.Working.DqixRuntimeLayout.EnsureBundledTools(runtime);
                Dqix.Working.DqixBundledSources.Materialize(runtime);
            }

            string data = Path.Combine(scope, identity.Build);
            if (!DqixViewerStartup.PrivateWorkspaceFolder(data))
                progress("The folder cannot hold a current-user-only rule, so other accounts on this computer may read it: " + data + ".");
            // One preparation at a time per build: a second process is refused, so two runs cannot write
            // into the same stage folders. Everything an interrupted process left is put back first.
            using (PreparationLock held = PreparationLock.Acquire(data))
            {
                ReportRecovery(PreparationTransaction.Recover(data, token), progress);
                PreparationRun finished = RunStages(data, scope, workspaceRoot, identity, rom, sourceRoot, token, progress, runClock);
                finished.TotalMilliseconds = runClock.Elapsed.TotalMilliseconds;
                return finished;
            }
        }

        static PreparationRun RunStages(string data, string scope, string workspaceRoot, PreparationIdentity identity, DqixRomIdentity rom, string sourceRoot, CancellationToken token, Action<string> progress, Stopwatch runClock)
        {
            // The resource stores of the resource-producing stages use the same declared dependency
            // hashes this build already computed; nothing is rehashed per stage.
            DqixStageResourceSession.UseDependencyHashes(identity.DependencyHashes, sourceRoot);
            string marker = Path.Combine(data, IncompleteMarker);
            if (!File.Exists(marker)) AtomicFile.Write(marker, IncompleteText);

            PreparationRun run = new PreparationRun
            {
                RomPath = Path.GetFullPath(rom.Path),
                RomSHA256 = rom.SHA256,
                ScopeDirectory = scope,
                BuildDirectory = data,
                DataFingerprint = identity.DataFingerprint,
                ApplicationFingerprint = identity.ApplicationFingerprint,
                Complete = false
            };
            run.IdentityPath = WriteIdentityRecord(data, identity);
            progress("Build folder: " + Path.GetFileName(data));

            foreach (StageDefinition stage in StageTable.All())
            {
                token.ThrowIfCancellationRequested();
                StageOutcome outcome = new StageOutcome { Name = stage.Name };
                run.Stages.Add(outcome);
                if (!StageTable.IsImplemented(stage.Name))
                {
                    outcome.Status = "script-only";
                    outcome.Detail = "Not run by this build; the script produces this stage.";
                    continue;
                }
                outcome.Status = RunStage(data, identity, stage, rom, rom.Path, sourceRoot, workspaceRoot, token, progress, outcome);
            }

            try
            {
                DqixAreaModelManifestBuilder.EnsureResult areaManifest = DqixAreaModelManifestBuilder.Ensure(data, progress, token);
                if (!String.IsNullOrEmpty(areaManifest.Message)) progress("Area model manifest: " + areaManifest.Message);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception areaError)
            {
                progress("Area model manifest unavailable: " + areaError.Message);
            }

            run.Complete = AllStagesDone(run);
            run.TotalMilliseconds = runClock.Elapsed.TotalMilliseconds;
            run.RunPath = WriteRunRecord(data, run);
            // The activation pointer is written last, in one step, and names this build's own checkpoint.
            // Discovery reads it, so a build is either pointed at or not, never half-pointed.
            bool activated = true;
            if (run.Complete) activated = Activate(scope, data, identity, progress);
            // The marker means "not ready yet". It is dropped only after activation succeeded: a build
            // that cannot be pointed at stays visibly incomplete, and the previous pointer is unchanged.
            if (run.Complete && activated && File.Exists(marker)) File.Delete(marker);
            return run;
        }

        static bool Activate(string scope, string data, PreparationIdentity identity, Action<string> progress)
        {
            string checkpoint = Path.Combine(data, StageTable.CheckpointDirectory, PreparationTransaction.CheckpointName);
            if (!File.Exists(checkpoint))
            {
                progress("The build finished but has no checkpoint; it is not activated and stays incomplete.");
                return false;
            }
            string pointer = PreparationTransaction.Activate(scope, data, identity.RomSHA256, PreparationIdentityCalculator.HashFile(checkpoint));
            progress("Activated build " + Path.GetFileName(data) + " at " + pointer);
            return true;
        }

        static void ReportRecovery(RecoveryOutcome recovered, Action<string> progress)
        {
            if (recovered == null) return;
            progress("Recovered the interrupted " + recovered.Stage + " attempt: " + recovered.Action + " - " + recovered.Detail);
            if (!String.IsNullOrEmpty(recovered.RecordPath)) progress("Recovery record: " + recovered.RecordPath);
        }

        static string Short(string key)
        {
            return String.IsNullOrEmpty(key) ? "none" : key.Substring(0, Math.Min(16, key.Length));
        }

        // Stages whose body can write into a temporary folder. The others write straight into the build;
        // for them the older output is moved aside for the length of the attempt and put back on failure.
        static bool Staged(string stage)
        {
            return stage == "2d" || stage == "maps" || stage == "candidates" || stage == "context" ||
                stage == "metadata" || stage == "library" || stage == "checkpoint" || stage == "inventory" || stage == "semantic-index" || stage == "equipment-index";
        }

        /// <summary>
        /// Runs one stage on an existing build through the same record, verification and staging path
        /// the full preparation uses. A test can reach reuse, redo and the temporary folder without a ROM.
        /// </summary>
        public static string RunSingleStage(string buildDirectory, string sourceRoot, string romSha256, string stageName, Action<string> progress, CancellationToken token, string romPath = null)
        {
            if (progress == null) progress = delegate(string message) { };
            PreparationIdentity identity = PreparationIdentityCalculator.Compute(sourceRoot, romSha256);
            StageDefinition stage;
            if (!identity.Stages.TryGetValue(stageName, out stage)) throw new ArgumentException("Unknown preparation stage: " + stageName);
            if (!StageTable.IsImplemented(stageName)) throw new NotSupportedException("No C# body for stage: " + stageName);
            string data = Path.GetFullPath(buildDirectory);
            // The same transaction path a full preparation takes: what an interrupted process left is put
            // back, then this build is held for this run.
            using (PreparationLock held = Refused(() => PreparationLock.Acquire(data), stageName))
            {
                RecoveryOutcome recovered = Refused(() => PreparationTransaction.Recover(data, token), stageName);
                ReportRecovery(recovered, progress);
                DqixStageResourceSession.UseDependencyHashes(identity.DependencyHashes, sourceRoot);
                StageOutcome outcome = new StageOutcome { Name = stageName };
                outcome.Status = RunStage(data, identity, stage, null, romPath, sourceRoot, null, token, progress, outcome);
                progress("STAGE " + stageName + " " + outcome.Status + ": " + outcome.Detail);
                return outcome.Status;
            }
        }

        /// <summary>
        /// A refusal before the stage changed anything is reported as one sentence, not as a crash: the
        /// single-stage switch runs outside the program's handler, so the message is the whole report.
        /// </summary>
        static T Refused<T>(Func<T> action, string stageName)
        {
            try { return action(); }
            catch (PreparationRefusedException) { throw; }
            catch (IOException error) { throw new PreparationRefusedException("Stage " + stageName + " refused: " + error.Message, error); }
        }

        static string RunStage(string data, PreparationIdentity identity, StageDefinition stage, DqixRomIdentity rom, string romPath, string sourceRoot, string workspaceRoot, CancellationToken token, Action<string> progress, StageOutcome outcome)
        {
            string receiptPath = StageReceipt.PathFor(data, stage.Name);
            string target = Path.Combine(data, stage.Directory);
            if (File.Exists(receiptPath))
            {
                StageReceipt.Receipt existing = null;
                try
                {
                    existing = StageReceipt.Read(receiptPath);
                }
                catch (Exception error)
                {
                    if (!(error is JsonException || error is InvalidDataException || error is IOException)) throw;
                    // A damaged cache record does not fail the stage: it is simply not reusable. The stage
                    // is redone below, and a clean record replaces this one only after the output is complete.
                    progress("Stage record cannot be read (" + error.Message + "); redoing " + stage.Name);
                }
                if (existing != null)
                {
                    if (String.IsNullOrEmpty(existing.Stage) || String.IsNullOrEmpty(existing.RomSHA256))
                    {
                        progress("Stage record is incomplete; redoing " + stage.Name);
                    }
                    else if (existing.Stage != stage.Name || existing.RomSHA256 != identity.RomSHA256)
                    {
                        throw new InvalidDataException("Stale stage receipt: " + stage.Name + " (recorded for another stage or ROM)");
                    }
                    else if (existing.Files.Count == 0)
                    {
                        progress("Stage record lists no files; redoing " + stage.Name);
                    }
                    else
                    {
                        // Per-stage identity, not one build-wide fingerprint: this stage is reused only when its
                        // own implementation and its own upstream keys are unchanged. A GUI-only change moves no
                        // stage key, so nothing is rebuilt. A changed stage names itself here, and every stage
                        // downstream of it moves too because its key includes the upstream key.
                        string recordedKey = existing.StageKey ?? "";
                        string wantedKey = identity.StageKeys[stage.Name];
                        if (!String.Equals(recordedKey, wantedKey, StringComparison.Ordinal))
                        {
                            progress("Stage " + stage.Name + " is stale: its stage key changed (" + Short(recordedKey) + " -> " + Short(wantedKey) + "); redoing it");
                        }
                        else
                        {
                            // The record is only a record: every file it names is hashed again. A record that
                            // does not match its own output is redone, never trusted.
                            string problem = StageReceipt.Verify(data, existing, token);
                            if (problem == null)
                            {
                                outcome.Detail = "Reused: stage key " + Short(wantedKey) + " matched, " +
                                    existing.Files.Count.ToString(CultureInfo.InvariantCulture) + " file(s) hashed again.";
                                progress("Reused completed stage: " + stage.Name + " (stage key " + Short(wantedKey) + ")");
                                return "verified";
                            }
                            progress("Stage record does not match its output (" + problem + "); redoing " + stage.Name);
                        }
                    }
                }
            }
            // An output folder with no record is the remains of an attempt that never finished. It is kept
            // aside for this attempt and dropped by the recovery below if this one fails.

            progress("Preparing: " + stage.Name);
            Stopwatch clock = Stopwatch.StartNew();
            List<string> stageLog = new List<string>();
            Action<string> logger = delegate(string message) { stageLog.Add(message); progress(message); };
            bool stagedBody = Staged(stage.Name);
            string staging = stagedBody ? Path.Combine(data, "." + stage.Name + ".staging-" + Guid.NewGuid().ToString("N")) : null;
            // The journal is written before any folder is touched, so a process that ends here leaves a
            // record of what it was doing. The next run reads that record and puts the build back.
            string receiptBefore = File.Exists(receiptPath) ? PreparationIdentityCalculator.HashFile(receiptPath) : null;
            PreparationTransaction transaction = PreparationTransaction.Begin(data, stage.Name, stage.Directory, stagedBody,
                Directory.Exists(target), receiptBefore, staging == null ? null : Path.GetFileName(staging), progress);
            string partialMarker = transaction.PartialMarker;
            bool targetIsOurs = false;
            string summary;
            StageReceipt.InventoryFields inventoryFields = null;
            try
            {
                // From here until the record is written, this stage's output is an unfinished attempt.
                AtomicFile.Write(partialMarker, stagedBody ? "staged" : "direct");
                // A body that writes straight into the build needs an empty folder. The folder that is
                // there now is the last valid output, so it is kept aside and put back on any failure.
                if (!stagedBody)
                {
                    transaction.KeepPrevious();
                    targetIsOurs = true;
                }
                if (stage.Name == "extraction") summary = ExtractionStage.Run(rom, data, logger, token);
                else if (stage.Name == "fonts") summary = FontsStage.Run(data, logger, token) + ".";
                else if (stage.Name == "symbols") summary = SymbolsStage.Run(data, logger, token) + ".";
                else if (stage.Name == "textures") summary = TextureStage.Run(data, logger, token) + ".";
                else if (stage.Name == "2d") summary = TwoDStage.Run(data, staging, target, logger, token) + ".";
                else if (stage.Name == "maps") summary = MapStage.Run(data, staging, logger, token);
                else if (stage.Name == "recovery") summary = RecoveryStage.Run(data, logger, token) + ".";
                else if (stage.Name == "context")
                {
                    ContextStage.Summary result = ContextStage.Run(data, sourceRoot, staging, Path.Combine(data, "TEXTURE_CANDIDATES"), logger, token);
                    summary = result.CandidateOccurrences.ToString(CultureInfo.InvariantCulture) + " rows, " +
                        result.ReviewItems.ToString(CultureInfo.InvariantCulture) + " review, " +
                        result.FailuresCarried.ToString(CultureInfo.InvariantCulture) + " carried failures.";
                }
                else if (stage.Name == "metadata")
                {
                    MetadataStage.Summary result = MetadataStage.Run(data, staging, logger, token);
                    summary = result.CandidateOccurrences.ToString(CultureInfo.InvariantCulture) + " rows, " +
                        result.MappedReadOnly.ToString(CultureInfo.InvariantCulture) + " mapped read-only, " +
                        result.MappingBlocked.ToString(CultureInfo.InvariantCulture) + " blocked.";
                }
                else if (stage.Name == "library")
                {
                    LibraryStage.Summary result = LibraryStage.Run(data, staging, logger, token);
                    summary = result.CanonicalAssets.ToString(CultureInfo.InvariantCulture) + " assets, " +
                        result.Occurrences.ToString(CultureInfo.InvariantCulture) + " occurrences, " +
                        result.ReviewRows.ToString(CultureInfo.InvariantCulture) + " review rows, " +
                        result.VerifiedCopies.ToString(CultureInfo.InvariantCulture) + " verified copies.";
                }
                else if (stage.Name == "checkpoint")
                {
                    CheckpointStage.Summary result = CheckpointStage.Run(data, staging, identity.RomSHA256, logger, token);
                    summary = result.Assets.ToString(CultureInfo.InvariantCulture) + " assets, " +
                        result.Occurrences.ToString(CultureInfo.InvariantCulture) + " occurrences, " +
                        result.Manifests.ToString(CultureInfo.InvariantCulture) + " manifests.";
                }
                else if (stage.Name == "inventory")
                {
                    if (String.IsNullOrWhiteSpace(romPath)) throw new InvalidDataException("The inventory stage needs the ROM path; run preparation with a ROM or pass -RomPath with -Stage inventory.");
                    InventoryStage.Summary result = InventoryStage.Run(data, staging, romPath, logger, token);
                    summary = result.Entries.ToString(CultureInfo.InvariantCulture) + " entries, " +
                        result.Containers.ToString(CultureInfo.InvariantCulture) + " parsed containers.";
                    inventoryFields = new StageReceipt.InventoryFields
                    {
                        SHA256 = result.InventorySHA256,
                        SchemaVersion = result.SchemaVersion,
                        EntryCount = result.Entries,
                        GenerationMilliseconds = result.GenerationMilliseconds,
                        SummaryPath = result.SummaryPath,
                        SummarySHA256 = result.SummarySHA256
                    };
                }
                else if (stage.Name == "equipment-index")
                {
                    PlayerPreviewInventoryIndexStage.Summary result = PlayerPreviewInventoryIndexStage.Run(data, staging, logger, token);
                    summary = result.Rows.ToString(CultureInfo.InvariantCulture) + " named equipment rows, sha256 " + result.IndexSHA256 + ".";
                }
                else if (stage.Name == "semantic-index")
                {
                    SemanticIndexStage.Summary result = SemanticIndexStage.Run(data, staging, identity.RomSHA256, logger, token);
                    summary = result.EntityCount.ToString(CultureInfo.InvariantCulture) + " verified semantic entities, " + result.GeneratorSummary + ".";
                }
                else if (stage.Name == "candidates")
                {
                    CandidateStage.Summary result = CandidateStage.RunFull(data, sourceRoot, staging, logger, token, target);
                    summary = result.CandidateOccurrences.ToString(CultureInfo.InvariantCulture) + " rows, " +
                        result.ReviewItems.ToString(CultureInfo.InvariantCulture) + " review, " +
                        result.Images.ToString(CultureInfo.InvariantCulture) + " images across " +
                        result.NitroContexts.ToString(CultureInfo.InvariantCulture) + " Nitro contexts.";
                }
                else throw new NotSupportedException("No C# body for stage: " + stage.Name);
                if (staging != null)
                {
                    if (!Directory.Exists(staging)) throw new InvalidDataException("Stage wrote no output: " + stage.Name);
                    // The finished new output takes the place of the older one only now, in one move. The
                    // older one is kept aside until the record below is written.
                    transaction.KeepPrevious();
                    token.ThrowIfCancellationRequested();
                    Directory.Move(staging, target);
                    targetIsOurs = true;
                }
                // The record is written last and in one step. It is the point where the output counts: a
                // reader sees either the older record or this one, never a half-written file.
                token.ThrowIfCancellationRequested();
                progress("Hashing completed stage: " + stage.Name);
                StageReceipt.Write(data, identity, stage, "executed", clock.ElapsedMilliseconds, clock.Elapsed.TotalMilliseconds, "", token, inventoryFields);
            }
            catch (Exception stageError)
            {
                // Leave no partial tree and no temporary folder behind: the workspace goes back to the
                // state it had before this attempt. If restoring the previous output fails, keep the
                // journal so the next run recovers, and report both errors together.
                Exception rollbackError = null;
                try
                {
                    if (staging != null && Directory.Exists(staging)) Directory.Delete(staging, true);
                    if (targetIsOurs && Directory.Exists(target)) Directory.Delete(target, true);
                    if (Directory.Exists(transaction.PreviousPath)) Directory.Move(transaction.PreviousPath, target);
                    if (File.Exists(partialMarker)) File.Delete(partialMarker);
                }
                catch (Exception cleanupError) { rollbackError = cleanupError; }
                if (rollbackError == null) transaction.Abort(true);
                else
                {
                    progress("Stage " + stage.Name + " failed and rollback also failed; the transaction journal is kept for recovery. Stage error: "
                        + stageError.Message + "; rollback error: " + rollbackError.Message);
                    throw new AggregateException("Stage " + stage.Name + " failed and rollback also failed; the transaction journal is kept for recovery.",
                        stageError, rollbackError);
                }
                throw;
            }
            try
            {
                // The output and its record are in place; only the bookkeeping is left.
                transaction.Complete();
            }
            catch (Exception error)
            {
                progress("Stage " + stage.Name + " completed, but its transaction record could not be closed: " + error.Message);
            }
            // The script keeps a child-console log for these two stages; keep the same file names.
            if (stageLog.Count > 0) AtomicFile.Write(Path.Combine(data, stage.Name + "-generation.log"),
                PreparationPaths.FormatGenerationLog(workspaceRoot, data, stage.Name, stageLog));
            outcome.Milliseconds = clock.Elapsed.TotalMilliseconds;
            outcome.Detail = summary;
            progress("Completed stage: " + stage.Name + " (" + clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s)");
            return "executed";
        }

        static bool AllStagesDone(PreparationRun run)
        {
            foreach (StageOutcome outcome in run.Stages)
                if (outcome.Status != "executed" && outcome.Status != "verified" && outcome.Status != "reused") return false;
            return true;
        }

        static void WriteScopeIdentity(string scope, string romSha256)
        {
            string path = Path.Combine(scope, "rom-identity.json");
            if (File.Exists(path))
            {
                Dictionary<string, object> existing = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                object kind, sha, schema;
                if (existing == null || !existing.TryGetValue("Kind", out kind) || !existing.TryGetValue("RomSHA256", out sha) ||
                    Convert.ToString(kind, CultureInfo.InvariantCulture) != "dqix-rom-scope" ||
                    Convert.ToString(sha, CultureInfo.InvariantCulture) != romSha256)
                    throw new InvalidDataException("ROM scope identity collision or changed identity record; select a separate workspace.");
                if (existing.TryGetValue("SchemaVersion", out schema) && Convert.ToInt32(schema, CultureInfo.InvariantCulture) != 1)
                    throw new InvalidDataException("Unsupported ROM scope identity record.");
                return;
            }
            Dictionary<string, object> record = new Dictionary<string, object>(StringComparer.Ordinal);
            record["SchemaVersion"] = 1;
            record["Kind"] = "dqix-rom-scope";
            record["RomSHA256"] = romSha256;
            AtomicFile.Write(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
        }

        static string WriteIdentityRecord(string data, PreparationIdentity identity)
        {
            List<object> stages = new List<object>();
            foreach (StageDefinition stage in StageTable.All())
            {
                Dictionary<string, object> entry = new Dictionary<string, object>(StringComparer.Ordinal);
                entry["Stage"] = stage.Name;
                entry["Directory"] = stage.Directory;
                entry["Upstream"] = stage.Upstream;
                entry["StageKey"] = identity.StageKeys[stage.Name];
                List<object> dependencies = new List<object>();
                List<string> declared = new List<string>(stage.Files);
                declared.AddRange(stage.Bodies);
                declared.AddRange(stage.Scripts);
                declared.AddRange(stage.Tools);
                foreach (string name in declared)
                {
                    Dictionary<string, object> dependency = new Dictionary<string, object>(StringComparer.Ordinal);
                    dependency["Path"] = name;
                    string hash;
                    identity.DependencyHashes.TryGetValue(name, out hash);
                    dependency["SHA256"] = hash;
                    dependencies.Add(dependency);
                }
                entry["Dependencies"] = dependencies;
                stages.Add(entry);
            }
            Dictionary<string, object> record = new Dictionary<string, object>(StringComparer.Ordinal);
            record["SchemaVersion"] = 1;
            record["Kind"] = "dqix-preparation-identity";
            record["RomSHA256"] = identity.RomSHA256;
            record["PreparationVersion"] = StageReceipt.ResolvePreparationVersion();
            record["DataFingerprint"] = identity.DataFingerprint;
            record["ApplicationFingerprint"] = identity.ApplicationFingerprint;
            record["Build"] = identity.Build;
            record["Stages"] = stages;
            string path = Path.Combine(data, "preparation-identity.json");
            AtomicFile.Write(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 8 }));
            return path;
        }

        static string WriteRunRecord(string data, PreparationRun run)
        {
            List<object> stages = new List<object>();
            foreach (StageOutcome outcome in run.Stages)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>(StringComparer.Ordinal);
                entry["Stage"] = outcome.Name;
                entry["Status"] = outcome.Status;
                entry["Milliseconds"] = Math.Round(outcome.Milliseconds, 0);
                entry["Detail"] = outcome.Detail;
                stages.Add(entry);
            }
            Dictionary<string, object> record = new Dictionary<string, object>(StringComparer.Ordinal);
            record["SchemaVersion"] = 1;
            record["Kind"] = "dqix-preparation-run";
            record["RomSHA256"] = run.RomSHA256;
            record["PreparationVersion"] = StageReceipt.ResolvePreparationVersion();
            record["Build"] = Path.GetFileName(run.BuildDirectory);
            record["DataFingerprint"] = run.DataFingerprint;
            record["Complete"] = run.Complete;
            record["Metric"] = "load.prep_rom";
            record["TotalMilliseconds"] = Math.Round(run.TotalMilliseconds, 0);
            record["IncompleteMarker"] = Path.Combine(run.BuildDirectory, IncompleteMarker);
            record["Stages"] = stages;
            string path = Path.Combine(data, "preparation-run.json");
            AtomicFile.Write(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 8 }));
            return path;
        }
    }
}
