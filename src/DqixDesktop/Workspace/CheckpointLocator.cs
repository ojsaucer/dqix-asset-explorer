using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>Finds the prepared checkpoint the same way the launcher script does.</summary>
    public static class CheckpointLocator
    {
        public const string CheckpointName = "viewer-checkpoint.json";
        public const string PointerName = "prepared-workspace.json";

        public sealed class Located
        {
            public string Checkpoint;
            public string Pointer;
            public string RomScope;
        }

        public static Located Find(string workspace)
        {
            string root = Path.GetFullPath(workspace);
            string[] direct = new string[]
            {
                Path.Combine(root, CheckpointName),
                Path.Combine(root, "checkpoint", CheckpointName),
                Path.Combine(root, "cohort", "checkpoint", CheckpointName)
            };
            List<string> found = new List<string>();
            foreach (string candidate in direct) if (File.Exists(candidate)) found.Add(candidate);
            if (found.Count > 1) throw new InvalidOperationException("Multiple checkpoints found; select an explicit -CheckpointPath.");
            if (found.Count == 1) return new Located { Checkpoint = found[0] };

            Located pointed = FromPointer(root);
            if (pointed != null) return pointed;
            if (!Directory.Exists(root)) return null;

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
                Located scopePointed = FromPointer(scopes[0]);
                if (scopePointed != null) return scopePointed;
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
                    if (File.Exists(nested)) return new Located { Checkpoint = nested, RomScope = scope };
                    nested = Path.Combine(build, CheckpointName);
                    if (File.Exists(nested)) return new Located { Checkpoint = nested, RomScope = scope };
                }
            }
            return null;
        }

        static Located FromPointer(string root)
        {
            string path = Path.Combine(root, PointerName);
            if (!File.Exists(path)) return null;
            Dictionary<string, object> pointer = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (pointer == null) return null;
            string relative = Text(pointer, "Checkpoint");
            if (String.IsNullOrEmpty(relative)) return null;
            string resolved = Path.IsPathRooted(relative) ? relative : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), relative));
            if (!File.Exists(resolved)) return null;
            return new Located { Checkpoint = resolved, Pointer = path, RomScope = root };
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
    }
}
