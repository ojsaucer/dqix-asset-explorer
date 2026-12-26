using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Dqix.Data;
using Dqix.Preparation;

namespace Dqix.Working
{
    /// <summary>
    /// Finds the prepared checkpoint the same way the launcher script does, and refuses a build that did
    /// not finish: every candidate is screened by <see cref="BuildActivation"/> before it is accepted, so
    /// an interrupted or corrupted stage can never be opened or activated. The activation pointer is
    /// followed only when it stays inside its own ROM scope and names the checkpoint it is paired with.
    /// </summary>
    public static class CheckpointLocator
    {
        public const string CheckpointName = "viewer-checkpoint.json";
        public const string PointerName = "prepared-workspace.json";

        public sealed class Located
        {
            public string Checkpoint;
            public string Pointer;
            public string RomScope;
            /// <summary>complete or unrecorded: the state the build was accepted in.</summary>
            public string Activation;
        }

        /// <summary>What discovery found, and why it refused what it refused.</summary>
        public sealed class Scan
        {
            public Located Located;
            public List<string> Rejected = new List<string>();

            public string Reason
            {
                get
                {
                    if (Rejected.Count == 0) return "No prepared checkpoint was found under this data workspace.";
                    return "No prepared checkpoint was found under this data workspace. " + String.Join(" ", Rejected.ToArray());
                }
            }
        }

        public static Located Find(string workspace)
        {
            return ScanWorkspace(workspace).Located;
        }

        public static Scan ScanWorkspace(string workspace)
        {
            Scan scan = new Scan();
            string root = Path.GetFullPath(workspace);
            string[] direct = new string[]
            {
                Path.Combine(root, CheckpointName),
                Path.Combine(root, "checkpoint", CheckpointName),
                Path.Combine(root, "cohort", "checkpoint", CheckpointName)
            };
            List<Located> found = new List<Located>();
            foreach (string candidate in direct)
            {
                if (!File.Exists(candidate)) continue;
                Located accepted = Accept(candidate, null, root, scan);
                if (accepted != null) found.Add(accepted);
            }
            if (found.Count > 1) throw new InvalidOperationException("Multiple checkpoints found; select an explicit -CheckpointPath.");
            if (found.Count == 1) { scan.Located = found[0]; return scan; }

            Located pointed = FromPointer(root, root, scan);
            if (pointed != null) { scan.Located = pointed; return scan; }
            if (!Directory.Exists(root)) return scan;

            List<string> scopes = new List<string>();
            foreach (string scope in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(scope);
                if (!Regex.IsMatch(name, "^(?:[a-f0-9]{16}|[a-f0-9]{64})$")) continue;
                if (File.Exists(Path.Combine(scope, PointerName)) || File.Exists(Path.Combine(scope, "repair.recovery.json"))) scopes.Add(scope);
            }
            if (scopes.Count > 1) throw new InvalidOperationException("Multiple prepared ROMs found; select a ROM or an explicit checkpoint.");
            if (scopes.Count == 1)
            {
                Located scopePointed = FromPointer(scopes[0], root, scan);
                if (scopePointed != null) { scan.Located = scopePointed; return scan; }
            }

            // Development workspaces may keep the checkpoint inside a build folder without a pointer.
            // Only the hash-shaped two-level layout is searched; nothing is inferred from archive order.
            foreach (string scope in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(scope);
                if (!Regex.IsMatch(name, "^[a-f0-9]{16,64}$")) continue;
                foreach (string build in Directory.GetDirectories(scope))
                {
                    string nested = Path.Combine(build, "checkpoint", CheckpointName);
                    if (!File.Exists(nested)) nested = Path.Combine(build, CheckpointName);
                    if (!File.Exists(nested)) continue;
                    Located accepted = Accept(nested, null, scope, scan);
                    if (accepted == null) continue;
                    scan.Located = accepted;
                    return scan;
                }
            }
            return scan;
        }

        /// <summary>
        /// Accepts a checkpoint only when its build may be used. Nothing is written or deleted here:
        /// discovery reports a refusal and moves on.
        /// </summary>
        static Located Accept(string checkpoint, string pointer, string scope, Scan scan)
        {
            // Every candidate passes this screen, whichever route found it: a checkpoint reached through
            // a junction or a link is not read, because the build it names may not be the one here.
            if (!Screened(checkpoint, scan)) return null;
            string build = BuildActivation.BuildOf(checkpoint);
            BuildActivation activation = BuildActivation.Evaluate(build);
            if (!activation.Usable)
            {
                scan.Rejected.Add("Build " + (build == null ? "?" : Path.GetFileName(build)) + " is " + activation.State + ": " + activation.Reason);
                return null;
            }
            return new Located { Checkpoint = Path.GetFullPath(checkpoint), Pointer = pointer, RomScope = scope, Activation = activation.State };
        }

        static Located FromPointer(string scope, string workspace, Scan scan)
        {
            string path = Path.Combine(scope, PointerName);
            if (!File.Exists(path)) return null;
            Dictionary<string, object> pointer;
            try
            {
                pointer = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            }
            catch (UnauthorizedAccessException)
            {
                // F-03: the pointer exists but this user may not read it. A denied read is a refusal
                // with its own plain sentence, not "no prepared workspace". The caller prints it as-is.
                throw new InvalidOperationException("Cannot read " + path + ". Access is denied. Choose a file or folder you can read, then run again.");
            }
            catch (Exception error)
            {
                // An interrupted migration can leave a partial pointer. Name the recovery command
                // instead of a raw JSON parser error when the migration journal is still present.
                if (File.Exists(Path.Combine(scope, DqixDatabaseSchema.MigrationJournalName)))
                    scan.Rejected.Add(DqixDatabaseSchema.MigrationInterruptedReason(scope));
                else
                    scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " cannot be read: " + error.Message);
                return null;
            }
            if (pointer == null)
            {
                if (File.Exists(Path.Combine(scope, DqixDatabaseSchema.MigrationJournalName)))
                    scan.Rejected.Add(DqixDatabaseSchema.MigrationInterruptedReason(scope));
                return null;
            }
            int schema = 1;
            object schemaValue;
            if (pointer.TryGetValue("SchemaVersion", out schemaValue) && schemaValue != null)
            {
                if (!Int32.TryParse(Convert.ToString(schemaValue, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out schema))
                {
                    scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " has no valid schema version.");
                    return null;
                }
            }
            if (schema != 1 && schema != 2)
            {
                scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " uses unsupported schema " + schema.ToString(CultureInfo.InvariantCulture) + ".");
                return null;
            }
            string resolved;
            if (schema == 2)
            {
                string dataRelative = Text(pointer, "DataWorkspaceRelative");
                string checkpointRelative = Text(pointer, "CheckpointRelative");
                if (String.IsNullOrEmpty(dataRelative) || String.IsNullOrEmpty(checkpointRelative) || Path.IsPathRooted(dataRelative) || Path.IsPathRooted(checkpointRelative))
                {
                    scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " does not carry safe relative paths.");
                    return null;
                }
                string dataRoot = Path.GetFullPath(Path.Combine(scope, dataRelative));
                if (!WorkspaceLocator.IsInside(dataRoot, scope))
                {
                    scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " names a database outside its own ROM scope.");
                    return null;
                }
                resolved = Path.GetFullPath(Path.Combine(dataRoot, checkpointRelative));
            }
            else
            {
                string relative = Text(pointer, "Checkpoint");
                if (String.IsNullOrEmpty(relative)) return null;
                resolved = Path.IsPathRooted(relative) ? Path.GetFullPath(relative) : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), relative));
            }
            // A pointer names a checkpoint inside its own ROM scope. A copied or edited pointer that
            // reaches outside it is not followed: the build here would otherwise open another build's data.
            if (!WorkspaceLocator.IsInside(resolved, scope))
            {
                scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " names a checkpoint outside its own ROM scope.");
                return null;
            }
            if (!File.Exists(resolved)) return null;
            string recorded = Text(pointer, "CheckpointSHA256");
            if (!String.IsNullOrEmpty(recorded) && !String.Equals(StartupService.Identity(resolved).SHA256, recorded.ToLowerInvariant(), StringComparison.Ordinal))
            {
                scan.Rejected.Add("The pointer in " + Path.GetFileName(scope) + " does not match the checkpoint it names.");
                return null;
            }
            Located accepted = Accept(resolved, path, scope, scan);
            return accepted;
        }

        /// <summary>True when the path has no junction, symbolic link or mount point in it.</summary>
        static bool Screened(string checkpoint, Scan scan)
        {
            try
            {
                AtomicFile.Resolve(checkpoint);
                return true;
            }
            catch (IOException error)
            {
                scan.Rejected.Add("Checkpoint " + checkpoint + " is refused: " + error.Message);
                return false;
            }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
    }
}
