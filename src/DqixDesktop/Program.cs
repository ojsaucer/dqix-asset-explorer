using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Dqix.Data;

namespace Dqix
{
    /// <summary>
    /// Entry point for the ported application. It does the same sequence the launcher script does:
    /// resolve the data root, find a prepared checkpoint, verify the catalog inputs by hash, load the
    /// catalog, then show the existing window. Preparation itself still belongs to the scripts; when
    /// no prepared workspace exists this window says so instead of guessing.
    /// </summary>
    static class Program
    {
        const string CatalogSchema = "dqix-startup-v2-exact-rfc4180";
        const string CheckpointName = "viewer-checkpoint.json";

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool validateOnly = HasSwitch(args, "-ValidateOnly");
            string workspace = Value(args, "-Workspace");
            if (String.IsNullOrEmpty(workspace)) workspace = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
            if (String.IsNullOrEmpty(workspace)) workspace = DefaultDataRoot();
            string checkpoint = Value(args, "-CheckpointPath");
            try
            {
                return Run(workspace, checkpoint, validateOnly);
            }
            catch (Exception failure)
            {
                string text = "DQIX Asset Explorer could not start." + Environment.NewLine + Environment.NewLine +
                              failure.Message + Environment.NewLine + Environment.NewLine +
                              "Data workspace: " + workspace;
                if (validateOnly) Console.Error.WriteLine(text);
                else MessageBox.Show(text, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Run(string workspace, string checkpoint, bool validateOnly)
        {
            if (String.IsNullOrEmpty(checkpoint)) checkpoint = FindCheckpoint(workspace);
            if (checkpoint == null)
            {
                string message = "No prepared workspace was found." + Environment.NewLine + Environment.NewLine +
                                 "Data workspace: " + workspace + Environment.NewLine + Environment.NewLine +
                                 "Preparation is not part of this build yet. Run Prepare-DqixWorkspace.ps1 with the ROM once, then start this program again.";
                if (validateOnly) Console.Error.WriteLine(message);
                else MessageBox.Show(message, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 2;
            }

            DqixJsonSerializer json = new DqixJsonSerializer();
            Dictionary<string, object> record = json.DeserializeObject(File.ReadAllText(checkpoint)) as Dictionary<string, object>;
            if (record == null) throw new InvalidDataException("The prepared checkpoint is not a JSON object.");
            string manifests = Text(record, "ManifestDirectory");
            if (String.IsNullOrEmpty(manifests) || !Directory.Exists(manifests))
                throw new InvalidDataException("The prepared checkpoint does not name a readable manifest directory.");

            List<DqixStartupInput> inputs = new List<DqixStartupInput>();
            object manifestsValue;
            if (record.TryGetValue("Manifests", out manifestsValue))
            {
                foreach (object item in AsList(manifestsValue))
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry == null) continue;
                    string name = Text(entry, "Name"), hash = Text(entry, "SHA256");
                    if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(hash)) continue;
                    DqixStartupInput input = new DqixStartupInput();
                    input.Path = Path.Combine(manifests, name);
                    input.SHA256 = hash;
                    input.Csv = name == "assets.csv" || name == "occurrences.csv" || name == "obg-sources.csv";
                    inputs.Add(input);
                }
            }
            if (inputs.Count == 0) throw new InvalidDataException("The prepared checkpoint lists no catalog inputs.");
            inputs.Add(Identity(checkpoint));

            string cache = Path.Combine(workspace, "startup-cache");
            string progress = "";
            Action<string> report = delegate(string message) { progress = message; };
            DqixStartupCatalog catalog = DqixViewerStartup.Load(manifests, cache, CatalogSchema, inputs.ToArray(), CancellationToken.None, report);
            DqixViewerLibrary library = new DqixViewerLibrary(catalog, manifests, ApprovalKeys());
            DqixTextureViewer viewer = new DqixTextureViewer(library, Path.Combine(workspace, "VIEWER_USER_DATA"));
            if (validateOnly)
            {
                viewer.Dispose();
                catalog.Dispose();
                Console.Out.WriteLine("startup ok: " + manifests + " (" + progress + ")");
                return 0;
            }
            Application.Run(viewer);
            catalog.Dispose();
            return 0;
        }

        static DqixStartupInput Identity(string path)
        {
            DqixStartupInput input = new DqixStartupInput();
            input.Path = path;
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
                input.SHA256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            return input;
        }

        // The launcher reads the sprite-layout approvals from the file beside the application.
        static string[] ApprovalKeys()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dqix-sprite-layout-evidence.json");
            if (!File.Exists(path)) return new string[0];
            Dictionary<string, object> evidence = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (evidence == null) return new string[0];
            object approvalsValue;
            object scope = evidence.TryGetValue("Approvals", out approvalsValue) ? approvalsValue : evidence;
            Dictionary<string, object> approvals = scope as Dictionary<string, object>;
            if (approvals == null) return new string[0];
            List<string> keys = new List<string>();
            foreach (KeyValuePair<string, object> pair in approvals)
            {
                Dictionary<string, object> approval = pair.Value as Dictionary<string, object>;
                if (approval == null) continue;
                string source = Text(approval, "Source"), hash = Text(approval, "SourceSHA256");
                if (String.IsNullOrEmpty(source) || String.IsNullOrEmpty(hash)) continue;
                keys.Add(source + '\0' + hash.ToLowerInvariant());
            }
            return keys.ToArray();
        }

        static string DefaultDataRoot()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!String.IsNullOrEmpty(local)) return Path.Combine(local, "DQIXAssetExplorer");
            return Path.Combine(Path.GetTempPath(), "DQIXAssetExplorer");
        }

        // Same order as the launcher: the reserved DQIX_DATA beside the application, then a prepared
        // pointer, then one ROM scope, then the two-level build layout.
        static string FindCheckpoint(string workspace)
        {
            string code = AppDomain.CurrentDomain.BaseDirectory;
            string[] direct = new string[]
            {
                Path.Combine(code, "DQIX_DATA", CheckpointName),
                Path.Combine(workspace, CheckpointName),
                Path.Combine(workspace, "checkpoint", CheckpointName),
                Path.Combine(workspace, "cohort", "checkpoint", CheckpointName)
            };
            foreach (string candidate in direct) if (File.Exists(candidate)) return candidate;
            string pointer = Path.Combine(workspace, "prepared-workspace.json");
            string pointed = PointedCheckpoint(pointer);
            if (pointed != null) return pointed;
            if (!Directory.Exists(workspace)) return null;
            foreach (string scope in Directory.GetDirectories(workspace))
            {
                string name = Path.GetFileName(scope);
                if (name.Length != 16 && name.Length != 64) continue;
                pointed = PointedCheckpoint(Path.Combine(scope, "prepared-workspace.json"));
                if (pointed != null) return pointed;
                foreach (string build in Directory.GetDirectories(scope))
                {
                    string nested = Path.Combine(build, "checkpoint", CheckpointName);
                    if (File.Exists(nested)) return nested;
                    nested = Path.Combine(build, CheckpointName);
                    if (File.Exists(nested)) return nested;
                }
            }
            return null;
        }

        static string PointedCheckpoint(string pointerPath)
        {
            if (!File.Exists(pointerPath)) return null;
            try
            {
                Dictionary<string, object> pointer = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(pointerPath)) as Dictionary<string, object>;
                if (pointer == null) return null;
                string root = Path.GetDirectoryName(pointerPath);
                string relative = Text(pointer, "Checkpoint");
                if (String.IsNullOrEmpty(relative)) return null;
                string resolved = Path.IsPathRooted(relative) ? relative : Path.GetFullPath(Path.Combine(root, relative));
                return File.Exists(resolved) ? resolved : null;
            }
            catch (Exception) { return null; }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }

        static bool HasSwitch(string[] args, string name)
        {
            foreach (string arg in args) if (String.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string Value(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (String.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
