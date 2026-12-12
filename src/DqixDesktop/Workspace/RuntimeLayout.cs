using System;
using System.Collections.Generic;
using System.IO;

namespace Dqix.Working
{
    /// <summary>
    /// Where the application keeps its tools and its temporary work. Both are inside the workspace the
    /// user chose: tools under <c>Runtime\tools</c>, temporary work under <c>Staging</c>. Nothing is
    /// taken from the system TEMP folder, the current directory or the PATH variable.
    ///
    /// A published single file cannot hold its converter beside itself: the bundler extracts the
    /// converter into its extraction folder before managed code runs. That folder is read only when the
    /// host was told where it is, through DOTNET_BUNDLE_EXTRACT_BASE_DIR, which the launcher sets to
    /// <c>&lt;workspace&gt;\Runtime\bundle</c>. With no base there is no search of the system TEMP folder.
    /// </summary>
    public static class DqixRuntimeLayout
    {
        public const string RuntimeFolderName = "Runtime";
        public const string ToolsFolderName = "tools";
        public const string StagingFolderName = "Staging";
        public const string DiagnosticsFolderName = "Diagnostics";
        public const string MembersFolderName = "members";
        public const string MoviesFolderName = "movies";
        public const string ConverterFolderName = "apicula-latest-windows";
        public const string ConverterLeafName = "apicula.exe";
        public const string MovieConverterLeafName = "ffmpeg.exe";
        public const string BundleBaseVariable = "DOTNET_BUNDLE_EXTRACT_BASE_DIR";
        // The tools ride inside the published exe. A single file has nothing beside it, so the first run
        // writes each one into the workspace tool folder and checks its hash before it is used.
        public const string ApiculaResourceName = "DQIXAssetExplorer.Tools.apicula.exe";
        public const string FfmpegResourceName = "DQIXAssetExplorer.Tools.ffmpeg.exe";
        public const string ApiculaSHA256 = "b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8";
        public const string FfmpegSHA256 = "6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d";

        /// <summary>
        /// Writes the embedded converter and movie decoder into <c>&lt;workspace&gt;\Runtime\tools</c> when
        /// they are not there, or when the file present is not the shipped bytes. A source-tree build
        /// carries no embedded copy: it keeps the files beside the exe and this does nothing.
        /// </summary>
        public static void EnsureBundledTools(string workspaceRoot)
        {
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return;
            string tools = Path.Combine(Path.Combine(Path.GetFullPath(workspaceRoot), RuntimeFolderName), ToolsFolderName);
            EnsureOne(tools, ApiculaResourceName, Path.Combine(ConverterFolderName, ConverterLeafName), ApiculaSHA256);
            EnsureOne(tools, FfmpegResourceName, MovieConverterLeafName, FfmpegSHA256);
        }

        static void EnsureOne(string toolsFolder, string resourceName, string relativeTarget, string expected)
        {
            System.Reflection.Assembly assembly = System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly();
            using (Stream embedded = assembly.GetManifestResourceStream(resourceName))
            {
                if (embedded == null) return;
                string target = Path.Combine(toolsFolder, relativeTarget);
                try
                {
                    if (File.Exists(target) && String.Equals(Hash(target), expected, StringComparison.OrdinalIgnoreCase)) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    string part = target + ".part";
                    using (FileStream output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                        embedded.CopyTo(output);
                    if (!String.Equals(Hash(part), expected, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(part);
                        throw new InvalidDataException("The embedded tool does not match its recorded hash: " + relativeTarget);
                    }
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(part, target);
                }
                catch (Exception error)
                {
                    if (error is InvalidDataException) throw;
                    throw new IOException("The workspace tools folder cannot be written: " + toolsFolder + ". Choose a workspace you can write to. Detail: " + error.Message);
                }
            }
        }

        static string Hash(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static string workspace;

        /// <summary>The workspace root. Empty until <see cref="Configure"/> ran.</summary>
        public static string Workspace { get { return workspace; } }

        /// <summary>Takes the one workspace root every path is built from. Called once, at start.</summary>
        public static void Configure(string workspaceRoot)
        {
            if (String.IsNullOrWhiteSpace(workspaceRoot)) throw new ArgumentException("A workspace folder is required.");
            string full = Dqix.Preparation.AtomicFile.Canonical(workspaceRoot);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The workspace folder is not there: " + full);
            workspace = full;
        }

        public static string RuntimeFolder { get { return Folder(RuntimeFolderName); } }
        public static string ToolsFolder { get { return Path.Combine(RuntimeFolder, ToolsFolderName); } }
        public static string StagingFolder { get { return Folder(StagingFolderName); } }
        public static string DiagnosticsFolder { get { return Folder(DiagnosticsFolderName); } }

        /// <summary>The base the host extracts a single-file bundle into, or null when it was not set.</summary>
        public static string ExtractionBase()
        {
            string given = Environment.GetEnvironmentVariable(BundleBaseVariable);
            if (String.IsNullOrWhiteSpace(given)) return null;
            try { return Path.GetFullPath(given); }
            catch (Exception) { return null; }
        }

        /// <summary>The extraction folders of this application, newest first. Empty without a base.</summary>
        public static List<string> ExtractionFolders()
        {
            List<string> found = new List<string>();
            string baseFolder = ExtractionBase();
            if (baseFolder == null || !Directory.Exists(baseFolder)) return found;
            // The host lays one file bundles out as <base>\<application>\<bundle id>\, so every such
            // folder is a candidate. The application name is not assumed, because the same rule must
            // work for a renamed executable.
            foreach (string app in Directory.GetDirectories(baseFolder))
            {
                found.Add(app);
                foreach (string bundle in Directory.GetDirectories(app)) found.Add(bundle);
            }
            // The newest extraction is the one this process uses; the others are from older builds.
            found.Sort(StringComparer.OrdinalIgnoreCase);
            found.Reverse();
            return found;
        }

        /// <summary>The verified Apicula converter, or null. Workspace first, then the application folder, then the extraction folder.</summary>
        public static string FindConverter(string workspaceRoot, string codeDirectory)
        {
            return FindTool(workspaceRoot, codeDirectory, ConverterFolderName, ConverterLeafName);
        }

        /// <summary>The movie converter, or null.</summary>
        public static string FindMovieConverter(string workspaceRoot, string codeDirectory)
        {
            return FindTool(workspaceRoot, codeDirectory, null, MovieConverterLeafName);
        }

        static string FindTool(string workspaceRoot, string codeDirectory, string subfolder, string leaf)
        {
            List<string> roots = new List<string>();
            if (!String.IsNullOrWhiteSpace(workspaceRoot)) roots.Add(Path.Combine(Path.Combine(workspaceRoot, RuntimeFolderName), ToolsFolderName));
            if (!String.IsNullOrWhiteSpace(codeDirectory)) roots.Add(codeDirectory);
            roots.AddRange(ExtractionFolders());
            foreach (string root in roots)
            {
                List<string> candidates = new List<string>();
                if (!String.IsNullOrEmpty(subfolder)) candidates.Add(Path.Combine(Path.Combine(root, subfolder), leaf));
                candidates.Add(Path.Combine(root, leaf));
                foreach (string candidate in candidates)
                {
                    try
                    {
                        if (!File.Exists(candidate)) continue;
                        string full = Path.GetFullPath(candidate);
                        if (full.StartsWith("\\\\", StringComparison.Ordinal)) continue;
                        return full;
                    }
                    catch (Exception) { }
                }
            }
            return null;
        }

        /// <summary>A new empty folder under Staging, for one unit of temporary work.</summary>
        public static string NewStage(string kind)
        {
            if (String.IsNullOrEmpty(kind)) throw new ArgumentException("A staging kind is required.");
            if (workspace == null) throw new InvalidOperationException("No workspace is configured, so there is no place for temporary work.");
            string folder = Path.Combine(Path.Combine(StagingFolder, kind), Guid.NewGuid().ToString("N"));
            string full = Dqix.Preparation.AtomicFile.Resolve(folder);
            if (!Inside(full, StagingFolder)) throw new IOException("The staging folder leaves the workspace: " + full);
            Directory.CreateDirectory(full);
            return full;
        }

        /// <summary>Removes one staged folder. A folder still held open is left for the next sweep.</summary>
        public static bool Discard(string folder)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return true;
            try
            {
                // Never follow a link out of Staging, and never delete Staging itself.
                string full = Dqix.Preparation.AtomicFile.Resolve(folder);
                if (!Inside(full, StagingFolder) || String.Equals(full.TrimEnd('\\', '/'), StagingFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return false;
                Directory.Delete(full, true);
                return !Directory.Exists(full);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Removes every staged folder left by an earlier run. Called once at start, so a crash cannot
        /// leave temporary members in the workspace for ever. Returns the number of folders removed.
        /// </summary>
        public static int SweepStaging()
        {
            if (workspace == null || !Directory.Exists(StagingFolder)) return 0;
            int removed = 0;
            foreach (string kind in Directory.GetDirectories(StagingFolder))
            {
                foreach (string folder in Directory.GetDirectories(kind))
                    if (Discard(folder)) removed++;
                // A file written straight into a kind folder is temporary work too; the folder itself
                // stays, so the next run still finds it.
                foreach (string file in Directory.GetFiles(kind))
                {
                    try { File.Delete(file); removed++; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return removed;
        }

        static string Folder(string name)
        {
            if (workspace == null) throw new InvalidOperationException("No workspace is configured. Call " + "Configure first.");
            return Path.Combine(workspace, name);
        }

        static bool Inside(string path, string root)
        {
            string inner = Dqix.Preparation.AtomicFile.Canonical(path).TrimEnd('\\', '/') + "\\";
            string outer = Dqix.Preparation.AtomicFile.Canonical(root).TrimEnd('\\', '/') + "\\";
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }

    }
}
