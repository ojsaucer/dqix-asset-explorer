using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>Where the data lives and what may not happen to it. Ported from DqixWorkspace.ps1.</summary>
    public sealed class WorkspaceResolution
    {
        public string PortableRoot;
        public string CodeDirectory;
        public string Workspace;
        public string Source;

        public override string ToString()
        {
            return Workspace + " (" + Source + ")";
        }
    }

    public static class WorkspaceLocator
    {
        public const string ReservedDataFolder = "DQIX_DATA";

        public static WorkspaceResolution Resolve(string workspace, string codeDirectory)
        {
            string code = Path.GetFullPath(codeDirectory ?? AppDomain.CurrentDomain.BaseDirectory);
            string portable = code;
            string fallback = Path.Combine(code, ReservedDataFolder);
            string parent = Path.GetDirectoryName(code.TrimEnd('\\', '/'));
            if (parent != null && String.Equals(Path.GetFileName(code.TrimEnd('\\', '/')), "app", StringComparison.OrdinalIgnoreCase))
            {
                string marker = Path.Combine(parent, "dqix-portable.json");
                if (File.Exists(marker))
                {
                    Dictionary<string, object> config = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(marker)) as Dictionary<string, object>;
                    object version, application;
                    if (config == null || !config.TryGetValue("schemaVersion", out version) || !config.TryGetValue("applicationDirectory", out application) ||
                        Convert.ToInt32(version, CultureInfo.InvariantCulture) != 1 || Convert.ToString(application, CultureInfo.InvariantCulture) != "app")
                        throw new InvalidDataException("Unsupported portable layout marker; expected schemaVersion 1 and applicationDirectory app.");
                    portable = parent;
                    fallback = Path.Combine(portable, "data");
                }
            }

            // A workspace is chosen, never guessed. The order is explicit: the argument, the two
            // variables a shortcut may carry, a DQIX_DATA folder that is already prepared, a marked
            // portable layout, and a folder that already holds the contract file. With none of these
            // there is no workspace, and the caller must ask. Nothing is read from AppData or TEMP, and
            // nothing is created here.
            string source = "none";
            string chosen = null;
            if (!String.IsNullOrEmpty(workspace)) { chosen = workspace; source = "parameter"; }
            else if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_WORKSPACE"))) { chosen = Environment.GetEnvironmentVariable("DQIX_WORKSPACE"); source = "DQIX_WORKSPACE"; }
            else if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE"))) { chosen = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE"); source = "DQIX_VIEWER_WORKSPACE"; }
            else if (Directory.Exists(fallback)) { chosen = fallback; source = "DQIX_DATA"; }
            else if (!String.Equals(portable, code, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(portable, "data"))) { chosen = Path.Combine(portable, "data"); source = "portable"; }
            else if (File.Exists(Path.Combine(code, DqixWorkspaceContract.FileName))) { chosen = code; source = "contract"; }

            return new WorkspaceResolution
            {
                PortableRoot = portable,
                CodeDirectory = code,
                Workspace = String.IsNullOrEmpty(chosen) ? null : Path.GetFullPath(chosen),
                Source = source
            };
        }

        /// <summary>
        /// True when the path is the root or below it. Both paths are compared as the operating system
        /// will really use them, so a junction, a symbolic link or a mount point cannot make a path look
        /// as if it were inside a folder it does not belong to.
        /// </summary>
        public static bool IsInside(string path, string root)
        {
            if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(root)) return false;
            string inner = Dqix.Preparation.AtomicFile.Canonical(path).TrimEnd('\\', '/') + "\\";
            string outer = Dqix.Preparation.AtomicFile.Canonical(root).TrimEnd('\\', '/') + "\\";
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Refuses a data root that holds code, the ROM, or any shipped application input.</summary>
        public static void AssertPreparationWorkspace(string workspace, string codeDirectory, string romPath)
        {
            string data = Path.GetFullPath(workspace);
            string code = Path.GetFullPath(codeDirectory);
            string reserved = Path.Combine(code, ReservedDataFolder);
            // A published single file unpacks itself into <workspace>\Runtime\app\<hash>, so the code directory
            // lies inside the chosen workspace. That is app-managed data, not the user's program folder, and
            // it is accepted. The workspace still may not be the program folder itself.
            string runtimeFolder = Path.Combine(data, DqixRuntimeLayout.RuntimeFolderName);
            bool codeInsideData = IsInside(code, data);
            bool codeIsAppManaged = codeInsideData && IsInside(code, runtimeFolder);
            if ((codeInsideData && !codeIsAppManaged) || (IsInside(data, code) && !String.Equals(data.TrimEnd('\\', '/'), reserved.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.");
            if (!String.IsNullOrEmpty(romPath) && IsInside(Path.GetFullPath(romPath), data))
                throw new InvalidOperationException("The ROM input must be outside the managed data workspace.");

            string specPath = Path.Combine(code, "dqix-release-files.json");
            if (File.Exists(specPath))
            {
                Dictionary<string, object> spec = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(specPath)) as Dictionary<string, object>;
                object filesValue, toolValue;
                if (spec != null && spec.TryGetValue("Files", out filesValue))
                {
                    foreach (object item in AsList(filesValue))
                    {
                        string relative = Convert.ToString(item, CultureInfo.InvariantCulture);
                        if (String.IsNullOrEmpty(relative)) continue;
                        if (IsInside(Path.Combine(code, relative), data)) throw new InvalidOperationException("Data workspace contains an application input: " + relative);
                    }
                }
                if (spec != null && spec.TryGetValue("Tool", out toolValue))
                {
                    Dictionary<string, object> tool = toolValue as Dictionary<string, object>;
                    object toolPath;
                    if (tool != null && tool.TryGetValue("Path", out toolPath))
                    {
                        string relative = Convert.ToString(toolPath, CultureInfo.InvariantCulture);
                        if (!String.IsNullOrEmpty(relative) && IsInside(Path.Combine(code, relative), data))
                            throw new InvalidOperationException("Data workspace contains an application input: " + relative);
                    }
                }
            }
        }

        public static string RomScope(string workspace, string romSha256)
        {
            if (romSha256 == null || !Regex.IsMatch(romSha256, "^[a-f0-9]{64}$")) throw new InvalidOperationException("A full ROM SHA256 is required.");
            return Path.Combine(Path.GetFullPath(workspace), romSha256.Substring(0, 16));
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }
    }
}
