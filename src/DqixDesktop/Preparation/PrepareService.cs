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
    /// </summary>
    public static class PrepareService
    {
        public const string IncompleteMarker = "INCOMPLETE.txt";
        public const string IncompleteText = "Preparation is incomplete until all stages and launcher validation succeed.";

        public static PreparationRun Run(string sourceRoot, string romPath, string workspaceRoot, CancellationToken token, Action<string> progress)
        {
            if (progress == null) progress = delegate(string message) { };
            DqixRomIdentity rom = DqixRomImport.Read(romPath);
            if (!rom.Supported) throw new InvalidDataException(rom.Reason);

            progress("Reading preparation identity");
            PreparationIdentity identity = PreparationIdentityCalculator.Compute(sourceRoot, rom.SHA256);

            string scope = DqixRomImport.ResolveWorkspace(rom, workspaceRoot);
            Directory.CreateDirectory(scope);
            WriteScopeIdentity(scope, rom.SHA256);

            string data = Path.Combine(scope, identity.Build);
            Directory.CreateDirectory(data);
            string marker = Path.Combine(data, IncompleteMarker);
            if (!File.Exists(marker)) File.WriteAllText(marker, IncompleteText);

            PreparationRun run = new PreparationRun
            {
                RomPath = Path.GetFullPath(romPath),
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
                outcome.Status = RunStage(data, identity, stage, rom, sourceRoot, token, progress, outcome);
            }

            run.Complete = AllStagesDone(run);
            run.RunPath = WriteRunRecord(data, run);
            // The marker means "not ready yet". A complete run drops it, as the preparation script does.
            if (run.Complete && File.Exists(marker)) File.Delete(marker);
            return run;
        }

        static string Short(string key)
        {
            return String.IsNullOrEmpty(key) ? "none" : key.Substring(0, Math.Min(16, key.Length));
        }

        // Stages whose body can write into a temporary folder. The others still write in place until
        // their port gives them the same option.
        static bool Staged(string stage)
        {
            return stage == "2d" || stage == "maps" || stage == "candidates" || stage == "context" ||
                stage == "metadata" || stage == "library" || stage == "checkpoint";
        }

        /// <summary>
        /// Runs one stage on an existing build through the same record, verification and staging path
        /// the full preparation uses. A test can reach reuse, redo and the temporary folder without a ROM.
        /// </summary>
        public static string RunSingleStage(string buildDirectory, string sourceRoot, string romSha256, string stageName, Action<string> progress, CancellationToken token)
        {
            if (progress == null) progress = delegate(string message) { };
            PreparationIdentity identity = PreparationIdentityCalculator.Compute(sourceRoot, romSha256);
            StageDefinition stage;
            if (!identity.Stages.TryGetValue(stageName, out stage)) throw new ArgumentException("Unknown preparation stage: " + stageName);
            if (!StageTable.IsImplemented(stageName)) throw new NotSupportedException("No C# body for stage: " + stageName);
            StageOutcome outcome = new StageOutcome { Name = stageName };
            outcome.Status = RunStage(Path.GetFullPath(buildDirectory), identity, stage, null, sourceRoot, token, progress, outcome);
            progress("STAGE " + stageName + " " + outcome.Status + ": " + outcome.Detail);
            return outcome.Status;
        }

        static string RunStage(string data, PreparationIdentity identity, StageDefinition stage, DqixRomIdentity rom, string sourceRoot, CancellationToken token, Action<string> progress, StageOutcome outcome)
        {
            string receiptPath = StageReceipt.PathFor(data, stage.Name);
            string target = Path.Combine(data, stage.Directory);
            if (File.Exists(receiptPath))
            {
                StageReceipt.Receipt existing = StageReceipt.Read(receiptPath);
                if (existing.Stage != stage.Name || existing.RomSHA256 != identity.RomSHA256)
                    throw new InvalidDataException("Stale stage receipt: " + stage.Name + " (recorded for another stage or ROM)");
                if (existing.Files.Count == 0) throw new InvalidDataException("Empty stage receipt: " + stage.Name);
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
            else if (Directory.Exists(target)) throw new InvalidDataException("Incomplete stage " + stage.Name + " retained at " + target + ". Use a fresh build; no data is deleted.");

            // A marker means the previous attempt at this stage died before it wrote a record. Its
            // half-written output is dropped here, so a retry starts from the state before that
            // attempt instead of inheriting it.
            string partialMarker = Path.Combine(data, "." + stage.Name + ".partial");
            bool stagedBody = Staged(stage.Name);
            if (File.Exists(partialMarker))
            {
                foreach (string leftover in Directory.GetDirectories(data, "." + stage.Name + ".staging-*")) Directory.Delete(leftover, true);
                if (Directory.Exists(target)) Directory.Delete(target, true);
                File.Delete(partialMarker);
                progress("Dropped the unfinished " + stage.Name + " attempt");
            }

            progress("Preparing: " + stage.Name);
            Stopwatch clock = Stopwatch.StartNew();
            List<string> stageLog = new List<string>();
            Action<string> logger = delegate(string message) { stageLog.Add(message); progress(message); };
            // A staged body builds into a temporary folder beside the build. Only a complete stage is
            // moved into place, so a failure leaves the current build exactly as it was.
            string staging = Staged(stage.Name) ? Path.Combine(data, "." + stage.Name + ".staging-" + Guid.NewGuid().ToString("N")) : null;
            // From here until the record is written, this stage's output is an unfinished attempt.
            File.WriteAllText(partialMarker, stagedBody ? "staged" : "direct");
            string summary;
            bool receiptDone = false;
            try
            {
                if (stage.Name == "extraction")
                {
                    int files = DqixRomImport.ExtractRom(rom, rom.Path, data, token, progress);
                    summary = files.ToString(CultureInfo.InvariantCulture) + " files written.";
                }
                else if (stage.Name == "fonts") summary = ResourceStages.RunFonts(data, logger, token) + ".";
                else if (stage.Name == "symbols") summary = ResourceStages.RunSymbols(data, logger, token) + ".";
                else if (stage.Name == "textures") summary = TextureStage.Run(data, logger, token) + ".";
                else if (stage.Name == "2d") summary = TwoDStage.Run(data, staging, target, logger, token) + ".";
                else if (stage.Name == "maps") summary = MapStage.Run(data, staging, logger, token);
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
                    // Keep a redo's previous output until the new one is in place and recorded. The record
                    // is written first, so a failure after the move puts the previous output back.
                    string stale = null;
                    if (Directory.Exists(target))
                    {
                        stale = target + ".stale-" + Guid.NewGuid().ToString("N");
                        Directory.Move(target, stale);
                    }
                    try
                    {
                        Directory.Move(staging, target);
                        token.ThrowIfCancellationRequested();
                        progress("Hashing completed stage: " + stage.Name);
                        StageReceipt.Write(data, identity, stage, "executed", clock.ElapsedMilliseconds, clock.Elapsed.TotalMilliseconds, "", token);
                        if (stale != null) Directory.Delete(stale, true);
                    }
                    catch
                    {
                        // Roll the move-in back completely, then let the caller see the failure.
                        if (Directory.Exists(target)) Directory.Delete(target, true);
                        if (stale != null && Directory.Exists(stale)) Directory.Move(stale, target);
                        throw;
                    }
                    receiptDone = true;
                }
            }
            catch
            {
                // Leave no partial tree and no temporary folder behind: the workspace goes back to the
                // state it had before this attempt.
                if (staging != null && Directory.Exists(staging)) Directory.Delete(staging, true);
                else if (!stagedBody && Directory.Exists(target)) Directory.Delete(target, true);
                if (File.Exists(partialMarker)) File.Delete(partialMarker);
                throw;
            }
            // The script keeps a child-console log for these two stages; keep the same file names.
            if (stageLog.Count > 0) File.WriteAllText(Path.Combine(data, stage.Name + "-generation.log"), String.Join("\r\n", stageLog) + "\r\n");
            if (!receiptDone)
            {
                // A stage that writes straight into the build has no previous output to keep: a stop
                // here drops what this attempt wrote.
                try
                {
                    token.ThrowIfCancellationRequested();
                    progress("Hashing completed stage: " + stage.Name);
                    StageReceipt.Write(data, identity, stage, "executed", clock.ElapsedMilliseconds, clock.Elapsed.TotalMilliseconds, "", token);
                }
                catch
                {
                    if (!stagedBody && Directory.Exists(target)) Directory.Delete(target, true);
                    if (File.Exists(partialMarker)) File.Delete(partialMarker);
                    throw;
                }
            }
            if (File.Exists(partialMarker)) File.Delete(partialMarker);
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
            File.WriteAllText(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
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
                foreach (string name in stage.Files)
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
            record["DataFingerprint"] = identity.DataFingerprint;
            record["ApplicationFingerprint"] = identity.ApplicationFingerprint;
            record["Build"] = identity.Build;
            record["Stages"] = stages;
            string path = Path.Combine(data, "preparation-identity.json");
            File.WriteAllText(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 8 }));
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
            record["Build"] = Path.GetFileName(run.BuildDirectory);
            record["DataFingerprint"] = run.DataFingerprint;
            record["Complete"] = run.Complete;
            record["IncompleteMarker"] = Path.Combine(run.BuildDirectory, IncompleteMarker);
            record["Stages"] = stages;
            string path = Path.Combine(data, "preparation-run.json");
            File.WriteAllText(path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 8 }));
            return path;
        }
    }
}
