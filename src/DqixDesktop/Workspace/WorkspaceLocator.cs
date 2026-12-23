using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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

        /// <summary>
        /// The Kind of the one file a start with no argument reads. It has the name of the workspace
        /// contract and a different Kind, so a contract beside the code is never taken for a record and
        /// a record is never taken for a contract.
        /// </summary>
        public const string LastWorkspaceKind = "dqix-last-workspace";

        /// <summary>The folder that holds the program file. An older record of the last workspace may live here.</summary>
        public static string ProcessFolder()
        {
            string path = null;
#if NET5_0_OR_GREATER
            try { path = Environment.ProcessPath; }
            catch (Exception) { }
#endif
            if (String.IsNullOrEmpty(path))
            {
                try
                {
                    System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                    if (entry != null) path = entry.Location;
                }
                catch (Exception) { }
            }
            try
            {
                if (!String.IsNullOrEmpty(path)) return Path.GetDirectoryName(Path.GetFullPath(path));
                return Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
            }
            catch (Exception) { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        /// <summary>The app's user-data folder for small state that must not sit beside the exe.</summary>
        public const string UserDataFolderName = "DQIXAssetExplorer";

        /// <summary>The app user-data folder under LocalAppData, or null when the folder is not known.</summary>
        public static string UserDataFolder()
        {
            string root = null;
            try { root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
            catch (Exception) { }
            if (String.IsNullOrWhiteSpace(root))
            {
                try { root = Environment.GetEnvironmentVariable("LOCALAPPDATA"); }
                catch (Exception) { }
            }
            if (String.IsNullOrWhiteSpace(root)) return null;
            try { return Path.Combine(Path.GetFullPath(root), UserDataFolderName); }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// The workspace remembered by the app: the record in the app user-data folder first, then an
        /// older record beside the program if one is still there. This never writes a file.
        /// </summary>
        public static string ReadSavedWorkspace(string codeDirectory)
        {
            return ReadSavedWorkspace(codeDirectory, UserDataFolder());
        }

        /// <summary>The same read with an explicit user-data folder, so a test never reads a real user's record.</summary>
        public static string ReadSavedWorkspace(string codeDirectory, string userDataFolder)
        {
            string recorded = ReadRecord(userDataFolder);
            if (!String.IsNullOrEmpty(recorded)) return recorded;
            return ReadRecord(codeDirectory);
        }

        /// <summary>
        /// The workspace named by the record in a folder, or null when there is no record, the file is
        /// not a record, or the workspace it names is gone. Every failure means the same thing to the
        /// caller: no workspace is known, so a person is asked.
        /// </summary>
        public static string ReadRecord(string folder)
        {
            if (String.IsNullOrWhiteSpace(folder)) return null;
            string file = Path.Combine(folder, DqixWorkspaceContract.FileName);
            if (!File.Exists(file)) return null;
            try
            {
                Dictionary<string, object> record = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                if (record == null) return null;
                object kind, workspace;
                if (!record.TryGetValue("Kind", out kind)) return null;
                if (!String.Equals(Convert.ToString(kind, CultureInfo.InvariantCulture), LastWorkspaceKind, StringComparison.Ordinal)) return null;
                if (!record.TryGetValue("Workspace", out workspace)) return null;
                string named = Convert.ToString(workspace, CultureInfo.InvariantCulture);
                if (String.IsNullOrWhiteSpace(named) || !Directory.Exists(named)) return null;
                return Path.GetFullPath(named);
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Writes the record of a workspace a person chose into the app user-data folder, never beside
        /// the program. One small file, written whole or not at all. Returns false with a reason when
        /// the folder cannot take it, so the caller can say so in one sentence and keep working.
        /// </summary>
        public static bool WriteRecord(string folder, string workspace, out string error)
        {
            error = null;
            if (String.IsNullOrWhiteSpace(folder)) { error = "The user-data folder is not known."; return false; }
            if (String.IsNullOrWhiteSpace(workspace)) { error = "No workspace was named."; return false; }
            string file = Path.Combine(folder, DqixWorkspaceContract.FileName);
            string named = workspace.Replace("\\", "\\\\").Replace("\"", "\\\"");
            StringBuilder text = new StringBuilder();
            text.AppendLine("{");
            text.AppendLine("  \"SchemaVersion\": 1,");
            text.AppendLine("  \"Kind\": \"" + LastWorkspaceKind + "\",");
            text.AppendLine("  \"Workspace\": \"" + named + "\",");
            text.AppendLine("  \"Created\": \"" + DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) + "\"");
            text.AppendLine("}");
            try
            {
                Dqix.Preparation.AtomicFile.Write(file, text.ToString());
                return true;
            }
            catch (IOException problem) { error = problem.Message; return false; }
            catch (UnauthorizedAccessException problem) { error = problem.Message; return false; }
            catch (NotSupportedException problem) { error = problem.Message; return false; }
        }

        public static WorkspaceResolution Resolve(string workspace, string codeDirectory)
        {
            return Resolve(workspace, codeDirectory, UserDataFolder());
        }

        /// <summary>The same resolve with an explicit user-data folder, so a test never reads a real user's record.</summary>
        public static WorkspaceResolution Resolve(string workspace, string codeDirectory, string userDataFolder)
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
            // variables a shortcut may carry, the record of the folder a person chose last time, a
            // DQIX_DATA folder that is already prepared, a marked portable layout, and a folder that
            // already holds the contract file. With none of these there is no workspace, and the caller
            // must ask. Nothing is read from AppData or TEMP, and nothing is created here.
            string source = "none";
            string chosen = null;
            if (!String.IsNullOrEmpty(workspace)) { chosen = workspace; source = "parameter"; }
            else if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_WORKSPACE"))) { chosen = Environment.GetEnvironmentVariable("DQIX_WORKSPACE"); source = "DQIX_WORKSPACE"; }
            else if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE"))) { chosen = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE"); source = "DQIX_VIEWER_WORKSPACE"; }
            else
            {
                // The workspace a person chose last time, from the app user-data folder or an older
                // record beside the program.
                string recorded = ReadSavedWorkspace(code, userDataFolder);
                if (!String.IsNullOrEmpty(recorded)) { chosen = recorded; source = "record"; }
            }
            if (String.IsNullOrEmpty(chosen) && Directory.Exists(fallback)) { chosen = fallback; source = "DQIX_DATA"; }
            if (String.IsNullOrEmpty(chosen) && !String.Equals(portable, code, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(portable, "data"))) { chosen = Path.Combine(portable, "data"); source = "portable"; }
            // A contract file beside the code says this folder is the workspace. A record says which
            // folder is; it was read above and is never taken for a contract.
            if (String.IsNullOrEmpty(chosen) && File.Exists(Path.Combine(code, DqixWorkspaceContract.FileName)) && String.IsNullOrEmpty(ReadRecord(code))) { chosen = code; source = "contract"; }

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
                throw new InvalidOperationException("The data folder must not be the program folder, and must not contain it. Program folder: "
                    + code + ". Data folder: " + data + ". Choose a separate folder for the prepared data, for example D:\\DQIX_DATA.");
            if (!String.IsNullOrEmpty(romPath) && IsInside(Path.GetFullPath(romPath), data))
                throw new InvalidOperationException("The ROM input must be outside the managed data workspace.");

            string specPath = Path.Combine(code, "data", "dqix-release-files.json"); if (!File.Exists(specPath)) specPath = Path.Combine(code, "dqix-release-files.json");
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
