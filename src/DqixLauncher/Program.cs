using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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
        const string AppExe = "DQIXAssetExplorer.Avalonia.exe";
        // Tools that live in the workspace Runtime\tools folder rather than beside the application.
        static readonly string[] RuntimeTools = new string[]
        {
            "ffmpeg.exe", "LICENSE.txt", "README.txt",
            "apicula-latest-windows\\apicula.exe",
            "apicula-latest-windows\\LICENSE.txt",
            "apicula-latest-windows\\SOURCE.txt",
            "dotnet\\LICENSE.txt",
            "dotnet\\ThirdPartyNotices.txt"
        };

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

        // A small window with one line of text, so the first start is not five seconds of nothing.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WindowClass
        {
            public uint Size, Style;
            public IntPtr Procedure;
            public int Extra, ExtraWindow;
            public IntPtr Instance, Icon, Cursor, Background;
            public string Menu, Name;
            public IntPtr SmallIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Message
        {
            public IntPtr Window;
            public uint Id;
            public IntPtr W, L;
            public uint Time;
            public int X, Y;
        }

        delegate IntPtr Procedure(IntPtr window, uint id, IntPtr w, IntPtr l);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandleW(string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern ushort RegisterClassW(ref WindowClass type);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowExW(uint exStyle, string type, string title, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SetWindowTextW(IntPtr window, string text);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        static extern bool UpdateWindow(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool PeekMessageW(out Message message, IntPtr window, uint first, uint last, uint remove);

        [DllImport("user32.dll")]
        static extern bool TranslateMessage(ref Message message);

        [DllImport("user32.dll")]
        static extern IntPtr DispatchMessageW(ref Message message);

        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);

        static bool attached;
        static bool verifyPayload;
        static IntPtr frame, label;
        static Procedure procedure;
        static readonly IntPtr Text = new IntPtr(0xFFFFFFFA); // -6, the default GUI font.

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && (String.Equals(args[0], "-Version", StringComparison.OrdinalIgnoreCase)
                || String.Equals(args[0], "--version", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("0.8.0");
                return 0;
            }

            foreach (string arg in args)
                if (String.Equals(arg, "--verify-portable-payload", StringComparison.OrdinalIgnoreCase)) verifyPayload = true;

            // A console run keeps its output: the launcher passes straight through to the application.
            try { attached = AttachConsole(-1); } catch (Exception) { }

            string workspace = null;
            try
            {
                workspace = Workspace(args);
                if (String.IsNullOrEmpty(workspace))
                {
                    Say("No workspace was chosen, so nothing was started.", true);
                    return 2;
                }
                workspace = Path.GetFullPath(workspace);
                Directory.CreateDirectory(workspace);

                string runtimeRoot;
                string app = Materialise(workspace, out runtimeRoot);
                string temp = Path.GetFullPath(runtimeRoot).Equals(Path.GetFullPath(Path.Combine(workspace, "Runtime")), StringComparison.OrdinalIgnoreCase)
                    ? Path.Combine(Path.Combine(workspace, "Staging"), "tmp")
                    : Path.Combine(runtimeRoot, "temp");
                string bundle = Path.Combine(runtimeRoot, "bundle");
                Directory.CreateDirectory(temp);
                Directory.CreateDirectory(bundle);

                ProcessStartInfo start = new ProcessStartInfo(app, verifyPayload ? "--verify-portable-payload" : CommandLine(args, workspace));
                start.UseShellExecute = false;
                start.WorkingDirectory = runtimeRoot;
                // The child work folders use the selected workspace when it is writable, or the fallback cache otherwise.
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
                CloseProgress();
                Say("The application could not start: " + error.Message, true);
                return 1;
            }
        }

        // The arguments, with -Workspace and its folder removed when the launcher already resolved it,
        // so the application never sees two answers. The workspace reaches it as DQIX_WORKSPACE.
        static string CommandLine(string[] args, string workspace)
        {
            StringBuilder line = new StringBuilder("--workspace=\"");
            line.Append(workspace.Replace("\"", "\\\"")).Append('"');
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (String.Equals(arg, "-Workspace", StringComparison.OrdinalIgnoreCase)
                    || String.Equals(arg, "--workspace", StringComparison.OrdinalIgnoreCase))
                {
                    i++;
                    continue;
                }
                if (arg.StartsWith("-Workspace=", StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith("--workspace=", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.Length > 0) line.Append(' ');
                line.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
            }
            return line.ToString();
        }

        static string Workspace(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if ((String.Equals(args[i], "-Workspace", StringComparison.OrdinalIgnoreCase)
                    || String.Equals(args[i], "--workspace", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                    return args[i + 1];
                if (args[i].StartsWith("-Workspace=", StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring("-Workspace=".Length);
                if (args[i].StartsWith("--workspace=", StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring("--workspace=".Length);
            }
            string named = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
            if (String.IsNullOrEmpty(named)) named = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE");
            if (!String.IsNullOrEmpty(named)) return named;
            string remembered = RememberedWorkspace();
            if (!String.IsNullOrEmpty(remembered)) return remembered;
            return Pick();
        }

        // Avalonia owns this existing preference. Reuse it before showing the workspace chooser so a
        // returning user with a prepared workspace can launch the portable file with one double-click.
        static string RememberedWorkspace()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (String.IsNullOrEmpty(local)) return null;
                string file = Path.Combine(local, "DQIXAssetExplorerAvalonia", "preferences.json");
                if (!File.Exists(file)) return null;
                using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(file)))
                {
                    JsonElement path;
                    if (document.RootElement.ValueKind != JsonValueKind.Object
                        || !document.RootElement.TryGetProperty("LastWorkspace", out path)
                        || path.ValueKind != JsonValueKind.String) return null;
                    string value = path.GetString();
                    return !String.IsNullOrWhiteSpace(value) && Directory.Exists(value) ? value : null;
                }
            }
            catch (Exception) { return null; }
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

        // The application folder under the workspace Runtime folder, named by the payload's own hash, so
        // a moved or updated file never reuses another build's folder. A crash in the middle leaves a
        // half folder, never a folder that looks complete: the hash file is written before the folder
        // moves into place.
        static string Materialise(string workspace, out string runtimeRoot)
        {
            runtimeRoot = Path.Combine(workspace, "Runtime");
            string workspaceApps = Path.Combine(runtimeRoot, "app");
            if (!CanMoveInto(workspaceApps))
            {
                string fallback = Path.Combine(Path.GetTempPath(), "DQIXAssetExplorer");
                runtimeRoot = Path.Combine(fallback, "Runtime");
                return MaterialiseAt(fallback);
            }

            try
            {
                return MaterialiseAt(workspace);
            }
            catch (Exception error)
            {
                if (!IsAccessDenied(error)) throw;
                // A prepared build may be intentionally read-only. Keep the same hash-scoped,
                // atomic cache behavior in this per-user temp root, while the child still reads
                // catalogs and textures from the selected workspace.
                string fallback = Path.Combine(Path.GetTempPath(), "DQIXAssetExplorer");
                runtimeRoot = Path.Combine(fallback, "Runtime");
                return MaterialiseAt(fallback);
            }
        }

        // A prepared workspace can permit file creation but deny the directory rename used by the
        // atomic install below. Probe that exact operation before writing the much larger payload.
        static bool CanMoveInto(string apps)
        {
            string source = Path.Combine(apps, ".incoming-probe-" + Guid.NewGuid().ToString("N"));
            string target = source + "-moved";
            try
            {
                Directory.CreateDirectory(apps);
                Directory.CreateDirectory(source);
                Directory.Move(source, target);
                Directory.Delete(target);
                return true;
            }
            catch (Exception error)
            {
                if (!IsAccessDenied(error)) throw;
                return false;
            }
            finally
            {
                try { if (Directory.Exists(source)) Directory.Delete(source, true); } catch (Exception) { }
                try { if (Directory.Exists(target)) Directory.Delete(target, true); } catch (Exception) { }
            }
        }

        static bool IsAccessDenied(Exception error)
        {
            return error is UnauthorizedAccessException || (error is IOException && (error.HResult & 0xFFFF) == 5);
        }

        static string MaterialiseAt(string storageRoot)
        {
            string runtime = Path.Combine(storageRoot, "Runtime");
            string apps = Path.Combine(runtime, "app");
            Directory.CreateDirectory(apps);
            Sweep(storageRoot);

            Assembly assembly = typeof(Program).Assembly;
            using (Stream payload = assembly.GetManifestResourceStream(Payload))
            {
                if (payload == null) throw new InvalidOperationException("This launcher carries no application payload.");
                string zip = Path.Combine(Path.Combine(Path.Combine(storageRoot, "Staging"), "bootstrap"), "payload.zip");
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
                    InstallTools(target, storageRoot);
                    return exe;
                }
                string incoming = Path.Combine(apps, ".incoming-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Unpack(zip, incoming);
                    File.WriteAllText(Path.Combine(incoming, "payload.sha256"), hash);
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Directory.Move(incoming, target);
                }
                finally
                {
                    if (Directory.Exists(incoming)) { try { Directory.Delete(incoming, true); } catch (Exception) { } }
                    if (File.Exists(zip)) { try { File.Delete(zip); } catch (Exception) { } }
                }
                InstallTools(target, storageRoot);
                return exe;
            }
        }

        // The movie decoder and its licence belong to the workspace, next to apicula, because the
        // converter rule reads Runtime\tools first.
        static void InstallTools(string appFolder, string workspace)
        {
            string tools = Path.Combine(Path.Combine(workspace, "Runtime"), "tools");
            Directory.CreateDirectory(tools);
            foreach (string name in RuntimeTools)
            {
                string source = Path.Combine(appFolder, name);
                if (!File.Exists(source)) continue;
                string destination = Path.Combine(tools, name);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                // The copy is verified, not assumed: a file of the same length is not the same tool.
                if (File.Exists(destination) && SameFile(source, destination)) continue;
                // A kill in the middle leaves a .incoming file, never a half-written tool at the
                // name the converter rule reads. The next start overwrites the incoming copy.
                string incoming = destination + ".incoming";
                if (File.Exists(incoming)) File.Delete(incoming);
                File.Copy(source, incoming, true);
                if (File.Exists(destination)) File.Delete(destination);
                File.Move(incoming, destination);
            }
        }

        static bool SameFile(string left, string right)
        {
            try
            {
                FileInfo a = new FileInfo(left), b = new FileInfo(right);
                if (a.Length != b.Length) return false;
                using (SHA256 sha = SHA256.Create())
                using (FileStream first = File.OpenRead(left))
                using (FileStream second = File.OpenRead(right))
                    return BitConverter.ToString(sha.ComputeHash(first)) == BitConverter.ToString(sha.ComputeHash(second));
            }
            catch (Exception) { return false; }
        }

        // The zip is read entry by entry so the window can say how far it has got.
        static void Unpack(string zip, string folder)
        {
            Directory.CreateDirectory(folder);
            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                long total = 0;
                foreach (ZipArchiveEntry entry in archive.Entries) total += entry.Length;
                long done = 0;
                long reported = -1;
                OpenProgress();
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string path = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                    if (!path.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The payload holds a path outside its folder: " + entry.FullName);
                    if (entry.Name.Length == 0) { Directory.CreateDirectory(path); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    entry.ExtractToFile(path, false);
                    done += entry.Length;
                    long percent = total == 0 ? 100 : done * 100 / total;
                    if (percent != reported) { reported = percent; Report(percent); }
                }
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

        // ---- progress window -------------------------------------------------------------

        static void OpenProgress()
        {
            if (attached || verifyPayload) return; // validation runs silently and never opens a window
            try
            {
                procedure = delegate (IntPtr window, uint id, IntPtr w, IntPtr l) { return IntPtr.Zero; };
                WindowClass type = new WindowClass();
                type.Size = (uint)Marshal.SizeOf<WindowClass>();
                type.Name = "DqixBootstrapProgress";
                type.Procedure = Marshal.GetFunctionPointerForDelegate(procedure);
                type.Instance = GetModuleHandleW(null);
                RegisterClassW(ref type);
                frame = CreateWindowExW(0x00000008, "DqixBootstrapProgress", "DQIX Asset Explorer",
                    0x00C00000 | 0x80000000 | 0x10000000, 0, 0, 460, 120, IntPtr.Zero, IntPtr.Zero, type.Instance, IntPtr.Zero);
                if (frame == IntPtr.Zero) return;
                label = CreateWindowExW(0, "STATIC", "Preparing the application for the first start...", 0x50000000, 22, 30, 410, 40, frame, IntPtr.Zero, type.Instance, IntPtr.Zero);
                ShowWindow(frame, 4); // SW_SHOWNOACTIVATE: the window shows and does not take focus
                UpdateWindow(frame);
                Pump();
            }
            catch (Exception) { }
        }

        static void Report(long percent)
        {
            if (attached) { try { Console.Error.WriteLine("launcher: preparing " + percent + "%"); } catch (Exception) { } return; }
            if (frame == IntPtr.Zero) return;
            SetWindowTextW(label, "Preparing the application for the first start... " + percent + "%");
            UpdateWindow(frame);
            Pump();
        }

        static void CloseProgress()
        {
            if (frame != IntPtr.Zero) { try { DestroyWindow(frame); } catch (Exception) { } }
            frame = IntPtr.Zero; label = IntPtr.Zero;
        }

        static void Pump()
        {
            Message message;
            while (PeekMessageW(out message, IntPtr.Zero, 0, 0, 1))
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
        }

        // A console run prints; a double-click shows a dialog. A run with neither (a test, a scheduled
        // start) must never wait on a dialog that nobody can see.
        static void Say(string message, bool failure)
        {
            if (attached || verifyPayload) { try { Console.Error.WriteLine("launcher: " + message); } catch (Exception) { } return; }
            if (failure) MessageBoxW(IntPtr.Zero, message, "DQIX Asset Explorer", 0x10);
        }
    }
}
