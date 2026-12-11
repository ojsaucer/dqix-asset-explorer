using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Dqix.Bootstrap
{
    /// <summary>
    /// The one file a user downloads. It holds the published application as a zip, takes the workspace
    /// the user chose, and starts the application with every temporary folder inside that workspace:
    /// the bundle extraction base, TEMP and TMP. It is compiled to native code, so it starts without a
    /// .NET runtime and extracts nothing of its own into the system TEMP folder.
    /// </summary>
    static class Program
    {
        const string Payload = "DqixPayload.zip";
        const string AppExe = "DQIXAssetExplorer.exe";

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AttachConsole(int processId);

        [StructLayout(LayoutKind.Sequential)]
        struct BrowseInfo
        {
            public IntPtr Owner, Root, DisplayName, Title;
            public uint Flags;
            public IntPtr Callback, Parameter;
            public int Image;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHBrowseForFolderW(ref BrowseInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHGetPathFromIDListW(IntPtr item, StringBuilder path);

        [DllImport("ole32.dll")]
        static extern void CoTaskMemFree(IntPtr memory);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);

        static bool attached;

        static int Main(string[] args)
        {
            // A console run keeps its output: the launcher passes straight through to the application.
            try { attached = AttachConsole(-1); } catch (Exception) { }

            try
            {
                string workspace = Workspace(args);
                if (String.IsNullOrEmpty(workspace))
                {
                    Say("No workspace was chosen, so nothing was started.", true);
                    return 2;
                }
                workspace = Path.GetFullPath(workspace);
                Directory.CreateDirectory(workspace);

                string app = Materialise(workspace);
                string temp = Path.Combine(Path.Combine(workspace, "Staging"), "tmp");
                string bundle = Path.Combine(Path.Combine(workspace, "Runtime"), "bundle");
                Directory.CreateDirectory(temp);
                Directory.CreateDirectory(bundle);

                ProcessStartInfo start = new ProcessStartInfo(app, CommandLine(args));
                start.UseShellExecute = false;
                start.WorkingDirectory = Path.Combine(workspace, "Runtime");
                // The three folders the child may use for temporary work all live in the workspace.
                start.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = bundle;
                start.Environment["TEMP"] = temp;
                start.Environment["TMP"] = temp;
                start.Environment["TMPDIR"] = temp;
                start.Environment["DQIX_WORKSPACE"] = workspace;
                using (Process child = Process.Start(start))
                {
                    child.WaitForExit();
                    return child.ExitCode;
                }
            }
            catch (Exception error)
            {
                Say("The application could not start: " + error.Message, true);
                return 1;
            }
        }

        // The arguments, with -Workspace and its folder removed when the launcher already resolved it,
        // so the application never sees two answers. The workspace reaches it as DQIX_WORKSPACE.
        static string CommandLine(string[] args)
        {
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (String.Equals(arg, "-Workspace", StringComparison.OrdinalIgnoreCase))
                {
                    i++;
                    continue;
                }
                if (arg.StartsWith("-Workspace=", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.Length > 0) line.Append(' ');
                line.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
            }
            return line.ToString();
        }

        static string Workspace(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (String.Equals(args[i], "-Workspace", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return args[i + 1];
                if (args[i].StartsWith("-Workspace=", StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring("-Workspace=".Length);
            }
            string named = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
            if (String.IsNullOrEmpty(named)) named = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE");
            if (!String.IsNullOrEmpty(named)) return named;
            return Pick();
        }

        // A Win32 folder dialog, so the launcher needs no window toolkit and no runtime.
        static string Pick()
        {
            IntPtr title = Marshal.StringToHGlobalUni("Choose a folder for the Dragon Quest IX data (the workspace)");
            IntPtr name = Marshal.AllocHGlobal(520 * 2);
            try
            {
                BrowseInfo info = new BrowseInfo();
                info.Title = title;
                info.DisplayName = name;
                // Only file-system folders, an edit box, and the modern resizable dialog.
                info.Flags = 0x1 | 0x10 | 0x40;
                IntPtr item = SHBrowseForFolderW(ref info);
                if (item == IntPtr.Zero) return null;
                try
                {
                    StringBuilder path = new StringBuilder(520);
                    return SHGetPathFromIDListW(item, path) ? path.ToString() : null;
                }
                finally { CoTaskMemFree(item); }
            }
            finally
            {
                Marshal.FreeHGlobal(title);
                Marshal.FreeHGlobal(name);
            }
        }

        // The application folder under the workspace Runtime folder, named by the payload's own hash.
        // A crash in the middle leaves a half folder, never a folder that looks complete: the hash file
        // is written before the folder moves into place.
        static string Materialise(string workspace)
        {
            string runtime = Path.Combine(workspace, "Runtime");
            string apps = Path.Combine(runtime, "app");
            Directory.CreateDirectory(apps);
            Sweep(workspace);

            Assembly assembly = typeof(Program).Assembly;
            using (Stream payload = assembly.GetManifestResourceStream(Payload))
            {
                if (payload == null) throw new InvalidOperationException("This launcher carries no application payload.");
                string zip = Path.Combine(Path.Combine(Path.Combine(workspace, "Staging"), "bootstrap"), "payload.zip");
                Directory.CreateDirectory(Path.GetDirectoryName(zip));
                string hash;
                using (FileStream copy = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] buffer = new byte[1 << 20];
                        int read;
                        while ((read = payload.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            sha.TransformBlock(buffer, 0, read, null, 0);
                            copy.Write(buffer, 0, read);
                        }
                        sha.TransformFinalBlock(buffer, 0, 0);
                        hash = BitConverter.ToString(sha.Hash).Replace("-", String.Empty).ToLowerInvariant();
                    }
                }
                string target = Path.Combine(apps, hash.Substring(0, 16));
                string exe = Path.Combine(target, AppExe);
                string stamp = Path.Combine(target, "payload.sha256");
                if (File.Exists(exe) && File.Exists(stamp) && File.ReadAllText(stamp).Trim() == hash)
                {
                    File.Delete(zip);
                    return exe;
                }
                string incoming = Path.Combine(apps, ".incoming-" + Guid.NewGuid().ToString("N"));
                try
                {
                    ZipFile.ExtractToDirectory(zip, incoming);
                    File.WriteAllText(Path.Combine(incoming, "payload.sha256"), hash);
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Directory.Move(incoming, target);
                }
                finally
                {
                    if (Directory.Exists(incoming)) { try { Directory.Delete(incoming, true); } catch (Exception) { } }
                    if (File.Exists(zip)) { try { File.Delete(zip); } catch (Exception) { } }
                }
                return exe;
            }
        }

        // Work a crashed launcher left behind goes now, before anything new is written.
        static void Sweep(string workspace)
        {
            foreach (string folder in new string[] { Path.Combine(Path.Combine(workspace, "Staging"), "bootstrap"), Path.Combine(Path.Combine(workspace, "Runtime"), "app") })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string partial in Directory.GetDirectories(folder, ".incoming-*"))
                {
                    try { Directory.Delete(partial, true); } catch (Exception) { }
                }
            }
        }

        // A console run prints; a double-click shows a dialog. A run with neither (a test, a scheduled
        // start) must never wait on a dialog that nobody can see.
        static void Say(string message, bool failure)
        {
            if (attached) { try { Console.Error.WriteLine("launcher: " + message); } catch (Exception) { } return; }
            if (failure) MessageBoxW(IntPtr.Zero, message, "DQIX Asset Explorer", 0x10);
        }
    }
}
