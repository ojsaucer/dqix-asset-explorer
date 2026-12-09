using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Dqix.Data;
using Dqix.Working;

namespace Dqix
{
    /// <summary>
    /// Entry point for the ported application. Same sequence as the launcher script: resolve the data
    /// root, find a prepared checkpoint, verify the catalog inputs, then show the existing window.
    /// Preparation is not ported yet, so a missing workspace is refused with a clear message.
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool validateOnly = HasSwitch(args, "-ValidateOnly");
            bool selfCheck = HasSwitch(args, "-SelfCheck");
            try
            {
                return Run(args, validateOnly, selfCheck);
            }
            catch (Exception failure)
            {
                string text = "DQIX Asset Explorer could not start." + Environment.NewLine + Environment.NewLine + failure.Message;
                if (validateOnly || selfCheck) Console.Error.WriteLine(text);
                else MessageBox.Show(text, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Run(string[] args, bool validateOnly, bool selfCheck)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            CheckpointLocator.Located located = null;
            string checkpoint = Value(args, "-CheckpointPath");
            if (String.IsNullOrEmpty(checkpoint))
            {
                located = CheckpointLocator.Find(resolved.Workspace);
                if (located != null) checkpoint = located.Checkpoint;
            }
            if (String.IsNullOrEmpty(checkpoint))
            {
                string message = "No prepared workspace was found." + Environment.NewLine + Environment.NewLine +
                                 "Data workspace: " + resolved.Workspace + " (" + resolved.Source + ")" + Environment.NewLine + Environment.NewLine +
                                 "Preparation is not part of this build yet. Run Prepare-DqixWorkspace.ps1 with the ROM once, then start this program again.";
                if (validateOnly || selfCheck) Console.Error.WriteLine(message);
                else MessageBox.Show(message, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 2;
            }

            WorkspaceLocator.AssertPreparationWorkspace(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath"));
            string cache = Value(args, "-CacheDirectory");
            string phase = "";
            Action<string> progress = delegate(string message) { phase = message; };
            StartupResult startup = StartupService.Open(resolved.Workspace, checkpoint, cache, CancellationToken.None, progress);
            try
            {
                DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                string unpacked = Path.Combine(resolved.Workspace, "UNPACKED");
                if (Directory.Exists(unpacked)) viewer.AttachPackages(unpacked);
                viewer.AttachGameFonts(resolved.Workspace);

                Console.Out.WriteLine("Data workspace: " + resolved.Workspace + " (" + resolved.Source + ")");
                Console.Out.WriteLine("Checkpoint: " + checkpoint);
                Console.Out.WriteLine("Manifests: " + startup.ManifestDirectory);
                Console.Out.WriteLine("Cache: " + startup.CacheDirectory + " state=" + startup.CacheState);
                Console.Out.WriteLine("Resolved rows: " + startup.AssetRows.ToString(CultureInfo.InvariantCulture) + ", map rows: " + startup.Maps.Length.ToString(CultureInfo.InvariantCulture));

                if (selfCheck)
                {
                    int failed = 0;
                    foreach (SectionCheck.Result result in SectionCheck.Run(viewer))
                    {
                        Console.Out.WriteLine((result.Opened ? "PASS: section opens: " : "FAIL: section opens: ") + result.Section + (result.Opened ? "" : " (" + result.Error + ")"));
                        if (!result.Opened) failed++;
                    }
                    viewer.Dispose();
                    Console.Out.WriteLine(failed == 0 ? "SELF-CHECK: all sections opened" : "SELF-CHECK: " + failed.ToString(CultureInfo.InvariantCulture) + " section(s) failed");
                    return failed == 0 ? 0 : 1;
                }
                if (validateOnly)
                {
                    viewer.Dispose();
                    Console.Out.WriteLine("startup ok (" + phase + ")");
                    return 0;
                }
                Application.Run(viewer);
                return 0;
            }
            finally
            {
                startup.Dispose();
            }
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
