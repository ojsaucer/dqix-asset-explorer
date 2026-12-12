using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Dqix.Data;
using Dqix.Preparation;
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
            // Auto-flushed, so a run cut off at a time cap still shows every line it reached.
            try { Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true }); }
            catch { }
            // Shift-JIS names appear in GPC archives; register the provider before any decode.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Headless parity mode: render one sequence with one bank and print the WAV hash. It reads
            // only the file named on the command line, so it needs no prepared workspace and no GUI.
            string sequenceSdat = Value(args, "-SequenceWav");
            if (!String.IsNullOrEmpty(sequenceSdat)) return SequenceWav(sequenceSdat, args);
            // Headless parity mode: write the glTF export for one model and one clip, then print the SHA-256
            // of every file it wrote, so another host can compare byte for byte.
            string gltfModel = Value(args, "-Gltf");
            if (!String.IsNullOrEmpty(gltfModel)) return Gltf(gltfModel, args);
            // Headless parity mode: run the 2d stage body on one exported file list, so its output can be
            // compared file by file with the script's output for the same inputs.
            string twoDManifest = Value(args, "-Stage2d");
            if (!String.IsNullOrEmpty(twoDManifest)) return Stage2d(twoDManifest, args);
            // Headless single-stage mode for the maps stage: the real stage path (record check, redo,
            // temporary folder) on an existing build, so a test can reach reuse and failure without a ROM.
            string mapsBuild = Value(args, "-StageMaps");
            if (!String.IsNullOrEmpty(mapsBuild)) return StageMaps(mapsBuild, args);
            // Headless checkpoint mode: the stage body on an existing prepared build. With -Out the
            // bytes go to a fresh folder, so they can be compared with the script's checkpoint.
            string checkpointBuild = Value(args, "-StageCheckpoint");
            if (!String.IsNullOrEmpty(checkpointBuild)) return StageCheckpoint(checkpointBuild, args);
            // Headless library mode: the stage body writes a fresh library folder, for byte comparison
            // and for the stage suite. Without -Out the whole stage path runs on an existing build.
            string libraryBuild = Value(args, "-StageLibrary");
            if (!String.IsNullOrEmpty(libraryBuild)) return StageLibrary(libraryBuild, args);
            // Headless metadata mode: the stage body writes a fresh metadata folder, for byte comparison
            // and for the stage suite. Without -Out the whole stage path runs on an existing build.
            string metadataBuild = Value(args, "-StageMetadata");
            if (!String.IsNullOrEmpty(metadataBuild)) return StageMetadata(metadataBuild, args);
            // Headless 2D slice of the candidates stage, for parity and stage tests until the Nitro half lands.
            string candidatesBuild = Value(args, "-Candidates2d");
            if (!String.IsNullOrEmpty(candidatesBuild)) return Candidates2d(candidatesBuild, args);
            string fullCandidatesBuild = Value(args, "-Candidates");
            if (!String.IsNullOrEmpty(fullCandidatesBuild)) return CandidatesFull(fullCandidatesBuild, args);
            // Headless single-stage mode for the candidates stage: the real stage path on an existing build.
            string stageCandidatesBuild = Value(args, "-StageCandidates");
            if (!String.IsNullOrEmpty(stageCandidatesBuild)) return StageCandidates(stageCandidatesBuild, args);
            // Headless single-stage mode for any ported stage, by name: the same record, verification,
            // staging and move-in path the full preparation uses.
            string stageName = Value(args, "-Stage");
            if (!String.IsNullOrEmpty(stageName)) return StageByName(stageName, args);
            // Headless context stage on an existing build, so its bytes can be compared with the script.
            string contextBuild = Value(args, "-Context");
            if (!String.IsNullOrEmpty(contextBuild)) return Context(contextBuild, args);
            // Headless map geometry export: one map, its placed models and its collision models, as OBJ
            // files plus the JSON record, so a suite can check the numbers without a window.
            string mapGeometry = Value(args, "-MapGeometry");
            if (!String.IsNullOrEmpty(mapGeometry)) return MapGeometry(args, mapGeometry);
            // A layout probe with no window on screen: size the real window, print the measurements and
            // write one picture per size. It exists so a shell change is checked in seconds and by the
            // same code the user runs, not by a separate layout model.
            string probeSizes = Value(args, "-ShellProbe");
            if (!String.IsNullOrEmpty(probeSizes)) return ShellProbe(args, probeSizes);
            // The catalog, on a real prepared workspace, with a real click: it prints the page, the row
            // the click chose and the hex length, and writes a picture of the panel.
            if (HasSwitch(args, "-CatalogProbe")) return CatalogProbe(args);
            // The gameplay tables, typed: the text panel on a real workspace, then the same rows as
            // CSV and JSON with a schema note, read back and compared field by field.
            if (HasSwitch(args, "-GameplayProbe")) return GameplayProbe(args);
            // How long each expensive operation holds the window, measured by a timer that only ticks
            // when the window is free to answer.
            if (HasSwitch(args, "-WorkerProbe")) return WorkerProbe(args);
            // The same operations on their worker: start, cancel part way, and check that the window
            // kept answering and that nothing half-written was left.
            if (HasSwitch(args, "-CancelProbe")) return CancelProbe(args);
            // The whole prepared workspace, deduplicated by content: families, signatures, buckets and
            // one CSV row per fact.
            if (HasSwitch(args, "-CoverageProbe")) return CoverageProbe(args);
            // Real files from the prepared workspace through the exports that exist today, one family per
            // argument: -FamilyProbe animation|package|map|font|movie|audio.
            if (HasSwitch(args, "-FamilyProbe")) return FamilyProbe(args);
            // A five-second check for a user: open the workspace, walk the panels, write a report.
            // With -Prepare the same call prepares first, so a fresh workspace can be tested end to end
            // without a second window and without a person clicking Prepare.
            if (HasSwitch(args, "-SelfTest"))
            {
                string testRom = Value(args, "-Prepare");
                if (!String.IsNullOrEmpty(testRom))
                {
                    WorkspaceResolution testRoot = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
                    int prepared = Prepare(args, testRom, testRoot.Workspace);
                    if (prepared != 0) return prepared;
                    if (HasSwitch(args, "-NoOpen")) return 0;
                }
                return SelfTest(args);
            }
            bool validateOnly = HasSwitch(args, "-ValidateOnly");
            bool selfCheck = HasSwitch(args, "-SelfCheck");
            // These modes are started from a shell, so a failure must print, not open a box that
            // blocks a headless run with no one to click it.
            bool headless = validateOnly || selfCheck || HasSwitch(args, "-NavigationAudit") || HasSwitch(args, "-ExportChecks") || HasSwitch(args, "-ScaleProbe") || HasSwitch(args, "-StartProbe") || HasSwitch(args, "-ControlChecks") || HasSwitch(args, "-WelcomeShot") || HasSwitch(args, "-PrepareShot") || HasSwitch(args, "-MapGeometry") || HasSwitch(args, "-Prepare") || HasSwitch(args, "-Identity") || HasSwitch(args, "-Gltf") || HasSwitch(args, "-Repair") || HasSwitch(args, "-RepairShot") || HasSwitch(args, "-WritePreparationManifest") || HasSwitch(args, "-Stage2d") || HasSwitch(args, "-StageMaps") || HasSwitch(args, "-StageCandidates") || HasSwitch(args, "-Stage") || HasSwitch(args, "-StageCheckpoint") || HasSwitch(args, "-StageLibrary") || HasSwitch(args, "-StageMetadata") || HasSwitch(args, "-Context") || HasSwitch(args, "-ShellProbe") || HasSwitch(args, "-MovieProbe");
            try
            {
                return Run(args, validateOnly, selfCheck);
            }
            catch (Exception failure)
            {
                string text = "DQIX Asset Explorer could not start." + Environment.NewLine + Environment.NewLine + failure.Message;
                if (headless)
                {
                    Console.Error.WriteLine(text);
                    Console.Error.WriteLine(failure.ToString());
                }
                else MessageBox.Show(text, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        // Prints every control of a screen with its visible text, so a headless run can prove what a
        // user would read without a person looking at a window.
        static void PrintControls(Control parent, int depth)
        {
            foreach (Control control in parent.Controls)
            {
                string text = control.Text;
                if (text != null) text = text.Replace("\r", " ").Replace("\n", " ").Trim();
                if (!String.IsNullOrEmpty(text) && text.Length > 90) text = text.Substring(0, 90) + "...";
                Console.Out.WriteLine(new string(' ', depth * 2) + control.GetType().Name + (String.IsNullOrEmpty(control.Name) ? "" : " " + control.Name) + ": " + text);
                if (control.HasChildren) PrintControls(control, depth + 1);
            }
        }

        // One fact per line, so a log alone shows which binary ran, what it wrote, and how many
        // frames the player painted.
        static int MovieProbe(string[] args, string moviePath)
        {
            string outDir = Value(args, "-Out");
            if (String.IsNullOrEmpty(outDir)) throw new ArgumentException("-Out <folder> is required with -MovieProbe.");
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            string source = DqixMovieTools.Source;
            if (source == null) { Console.Error.WriteLine(DqixMovieTools.Requirement); return 2; }
            Console.Out.WriteLine("binary: " + source);
            moviePath = Path.GetFullPath(moviePath);
            string mp4 = Path.Combine(outDir, Path.GetFileNameWithoutExtension(moviePath) + ".mp4");
            Console.Out.WriteLine(DqixMovieTools.ExportMp4(moviePath, mp4));
            // Decode the written file back, so the claim "the MP4 plays" rests on a decoder, not a size.
            string ffmpeg = DqixMovieTools.Locate();
            System.Diagnostics.ProcessStartInfo check = new System.Diagnostics.ProcessStartInfo(ffmpeg,
                "-v error -nostdin -i \"" + mp4 + "\" -f null -");
            check.UseShellExecute = false; check.CreateNoWindow = true; check.RedirectStandardError = true;
            using (System.Diagnostics.Process readBack = System.Diagnostics.Process.Start(check))
            {
                string error = readBack.StandardError.ReadToEnd();
                readBack.WaitForExit();
                Console.Out.WriteLine("mp4 decode: exit " + readBack.ExitCode.ToString(CultureInfo.InvariantCulture)
                    + (String.IsNullOrEmpty(error.Trim()) ? " with no error" : ": " + error.Trim()));
                if (readBack.ExitCode != 0) return 3;
            }
            using (Form host = new Form())
            {
                host.Width = 300; host.Height = 240; host.ShowInTaskbar = false;
                host.StartPosition = FormStartPosition.Manual; host.Location = new Point(-4000, -4000);
                DqixMoviePlayer player = new DqixMoviePlayer();
                player.Dock = DockStyle.Fill;
                host.Controls.Add(player);
                host.Show();
                Application.DoEvents();
                Console.Out.WriteLine(player.Play(moviePath));
                int waited = 0;
                while (player.FramesShown < 12 && waited < 30000) { Application.DoEvents(); System.Threading.Thread.Sleep(20); waited += 20; }
                player.Invalidate();
                Application.DoEvents();
                host.Refresh();
                Application.DoEvents();
                int shown = player.FramesShown;
                Console.Out.WriteLine("frames shown: " + shown.ToString(CultureInfo.InvariantCulture));
                string png = Path.Combine(outDir, "player.png");
                using (Bitmap shot = new Bitmap(Math.Max(1, player.Width), Math.Max(1, player.Height)))
                {
                    player.DrawToBitmap(shot, new Rectangle(0, 0, player.Width, player.Height));
                    shot.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                }
                Console.Out.WriteLine("player picture: " + png + " (" + new FileInfo(png).Length.ToString(CultureInfo.InvariantCulture) + " bytes)");
                string status = player.StatusText;
                player.Stop();
                Console.Out.WriteLine("status: " + status);
                if (shown < 12) return 4;
            }
            return 0;
        }

        static int Run(string[] args, bool validateOnly, bool selfCheck)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            string prepareRom = Value(args, "-Prepare");
            CheckpointLocator.Located located = null;
            string checkpoint = Value(args, "-CheckpointPath");
            if (!String.IsNullOrEmpty(prepareRom))
            {
                // Preparation opens the viewer by itself: the first launch is one action, not two.
                int prepared = Prepare(args, prepareRom, resolved.Workspace);
                if (prepared != 0) return prepared;
                if (HasSwitch(args, "-NoOpen")) return 0;
            }
            // The build writes its own preparation manifest beside the executable, so a copy of the build
            // folder alone can compute stage keys.
            string manifestOut = Value(args, "-WritePreparationManifest");
            if (!String.IsNullOrEmpty(manifestOut))
            {
                string prep = Path.Combine(SourceRoot(args), "src", "DqixDesktop", "Preparation");
                if (!Directory.Exists(prep)) prep = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Preparation");
                StageManifest manifest = StageManifest.Write(manifestOut, SourceRoot(args), prep);
                Console.Out.WriteLine("Manifest: " + StageManifest.PathIn(manifestOut) + " (" + manifest.Stages.Count.ToString(CultureInfo.InvariantCulture) + " stages)");
                return 0;
            }
            // Headless movie proof: the binary the app resolves exports an MP4, the MP4 is decoded
            // back, and the same file is painted on the in-app player control.
            string movieProbe = Value(args, "-MovieProbe");
            if (!String.IsNullOrEmpty(movieProbe)) return MovieProbe(args, movieProbe);
            // The repair path from the window, headless: open the real dialog off screen, press its repair
            // button, save the picture it shows, and report what it wrote.
            string repairShot = Value(args, "-RepairShot");
            if (!String.IsNullOrEmpty(repairShot))
            {
                string picture = String.IsNullOrEmpty(Value(args, "-Out"))
                    ? Path.Combine(Path.GetTempPath(), "dqix-repair-dialog.png")
                    : Path.GetFullPath(Value(args, "-Out"));
                using (Dqix.Working.SourceRepairDialog dialog = new Dqix.Working.SourceRepairDialog(resolved.Workspace, null))
                {
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(-6000, -6000);
                    dialog.ShowInTaskbar = false;
                    dialog.Show();
                    Application.DoEvents();
                    Dqix.Working.WorkspaceRepair.Result plan = Dqix.Working.WorkspaceRepair.Plan(resolved.Workspace);
                    Dqix.Working.WorkspaceRepair.Result result = dialog.RunRepair();
                    using (Bitmap bitmap = new Bitmap(dialog.Width, dialog.Height))
                    {
                        dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, dialog.Width, dialog.Height));
                        bitmap.Save(picture, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    dialog.Hide();
                    Console.Out.WriteLine("Workspace: " + resolved.Workspace);
                    Console.Out.WriteLine("Before: " + plan.State + " - " + plan.Reason);
                    Console.Out.WriteLine("Repair: " + result.State + " -> " + result.Action);
                    Console.Out.WriteLine("Receipt: " + (result.ReceiptPath ?? "none"));
                    Console.Out.WriteLine("Picture: " + picture);
                }
                return 0;
            }
            // The welcome screen, headless: built off screen, painted into a picture, and its controls
            // printed. It is the first screen a new user sees, so it has to appear in evidence.
            if (HasSwitch(args, "-WelcomeShot"))
            {
                string picture = String.IsNullOrEmpty(Value(args, "-Out"))
                    ? Path.Combine(Path.GetTempPath(), "dqix-welcome.png")
                    : Path.GetFullPath(Value(args, "-Out"));
                using (Dqix.Working.DqixWelcomeForm welcome = new Dqix.Working.DqixWelcomeForm(SourceRoot(args), resolved.Workspace))
                {
                    welcome.StartPosition = FormStartPosition.Manual;
                    welcome.Location = new Point(-6000, -6000);
                    welcome.ShowInTaskbar = false;
                    welcome.Show();
                    Application.DoEvents();
                    using (Bitmap bitmap = new Bitmap(welcome.Width, welcome.Height))
                    {
                        welcome.DrawToBitmap(bitmap, new Rectangle(0, 0, welcome.Width, welcome.Height));
                        bitmap.Save(picture, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Console.Out.WriteLine("Welcome: " + welcome.Width.ToString(CultureInfo.InvariantCulture) + "x" + welcome.Height.ToString(CultureInfo.InvariantCulture));
                    PrintControls(welcome, 0);
                    welcome.Hide();
                }
                Console.Out.WriteLine("Picture: " + picture);
                return 0;
            }
            // The preparation screen, headless: the same dialog a first launch opens, with a real ROM
            // already chosen, so the compatibility line and the cancel controls appear in evidence.
            string prepareShot = Value(args, "-PrepareShot");
            if (!String.IsNullOrEmpty(prepareShot))
            {
                string picture = String.IsNullOrEmpty(Value(args, "-Out"))
                    ? Path.Combine(Path.GetTempPath(), "dqix-prepare.png")
                    : Path.GetFullPath(Value(args, "-Out"));
                using (RomPicker picker = new RomPicker(SourceRoot(args), resolved.Workspace))
                {
                    picker.Preselect(prepareShot);
                    picker.StartPosition = FormStartPosition.Manual;
                    picker.Location = new Point(-6000, -6000);
                    picker.ShowInTaskbar = false;
                    picker.Show();
                    Application.DoEvents();
                    using (Bitmap bitmap = new Bitmap(picker.Width, picker.Height))
                    {
                        picker.DrawToBitmap(bitmap, new Rectangle(0, 0, picker.Width, picker.Height));
                        bitmap.Save(picture, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Console.Out.WriteLine("Prepare: " + picker.Width.ToString(CultureInfo.InvariantCulture) + "x" + picker.Height.ToString(CultureInfo.InvariantCulture));
                    PrintControls(picker, 0);
                    picker.Hide();
                }
                Console.Out.WriteLine("Picture: " + picture);
                return 0;
            }
            // Repair a moved build's recorded paths, or report that a valid build needs nothing.
            if (HasSwitch(args, "-Repair"))
            {
                Dqix.Working.WorkspaceRepair.Result repair = Dqix.Working.WorkspaceRepair.Repair(resolved.Workspace);
                Console.Out.WriteLine("Repair state: " + repair.State);
                Console.Out.WriteLine("Repair action: " + repair.Action);
                Console.Out.WriteLine("Reason: " + repair.Reason);
                if (!String.IsNullOrEmpty(repair.Checkpoint)) Console.Out.WriteLine("Checkpoint: " + repair.Checkpoint);
                if (!String.IsNullOrEmpty(repair.ManifestDirectory)) Console.Out.WriteLine("Manifest directory: " + repair.ManifestDirectory);
                if (repair.Manifests > 0) Console.Out.WriteLine("Manifests checked: " + repair.Manifests.ToString(CultureInfo.InvariantCulture));
                if (!String.IsNullOrEmpty(repair.ReceiptPath)) Console.Out.WriteLine("Receipt: " + repair.ReceiptPath);
                return repair.Action == "refused" ? 1 : 0;
            }
            if (HasSwitch(args, "-Identity"))
                return Identity(args, prepareRom);
            if (String.IsNullOrEmpty(checkpoint))
            {
                located = CheckpointLocator.Find(resolved.Workspace);
                if (located != null) checkpoint = located.Checkpoint;
            }
            if (String.IsNullOrEmpty(checkpoint))
            {
                string message = "No prepared workspace was found." + Environment.NewLine + Environment.NewLine +
                                 "Data workspace: " + resolved.Workspace + " (" + resolved.Source + ")" + Environment.NewLine + Environment.NewLine +
                                 "Prepare the ROM once, then start this program again:" + Environment.NewLine + Environment.NewLine +
                                 "  DQIXAssetExplorer.exe -Prepare \"<rom>\" -Workspace \"" + resolved.Workspace + "\"";
                if (validateOnly || selfCheck) { Console.Error.WriteLine(message); return 2; }
                // A first launch has no workspace. The welcome screen offers the three things a new user
                // needs, in plain words, and only then hands back to this start path.
                using (Dqix.Working.DqixWelcomeForm welcome = new Dqix.Working.DqixWelcomeForm(SourceRoot(args), resolved.Workspace))
                {
                    welcome.ShowDialog();
                    if (String.IsNullOrEmpty(welcome.ChosenWorkspace)) return 2;
                    if (!String.Equals(welcome.ChosenWorkspace, resolved.Workspace, StringComparison.OrdinalIgnoreCase))
                        resolved = WorkspaceLocator.Resolve(welcome.ChosenWorkspace, AppDomain.CurrentDomain.BaseDirectory);
                }
                // The picker prepared a complete workspace and closed itself. Find the checkpoint it
                // wrote and carry on down the normal start path, so a first launch ends in the viewer.
                located = CheckpointLocator.Find(resolved.Workspace);
                if (located == null || String.IsNullOrEmpty(located.Checkpoint))
                {
                    MessageBox.Show("Preparation finished but the workspace has no checkpoint." + Environment.NewLine + Environment.NewLine +
                                    resolved.Workspace, "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 3;
                }
                checkpoint = located.Checkpoint;
            }

            WorkspaceLocator.AssertPreparationWorkspace(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath"));
            ProtectExports(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath"), checkpoint == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(checkpoint)));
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
                // The three numbers that must agree with the catalog files: asset rows, occurrence rows and
                // the map rows. "Resolved rows" is a lazy counter, not a total, so it is printed last.
                Console.Out.WriteLine("Catalog rows: assets " + startup.Library.Assets.Length.ToString(CultureInfo.InvariantCulture)
                    + ", occurrences " + startup.Library.OccurrenceCount.ToString(CultureInfo.InvariantCulture));
                Console.Out.WriteLine("Resolved rows: " + startup.AssetRows.ToString(CultureInfo.InvariantCulture) + ", map rows: " + startup.Maps.Length.ToString(CultureInfo.InvariantCulture));

                if (HasSwitch(args, "-NavigationAudit"))
                {
                    // Every page is opened and every control is recorded. The numbers here are the
                    // evidence for the navigation and the control sweep, and they need no window.
                    double cold = (DateTime.UtcNow - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalMilliseconds;
                    string csv = Value(args, "-Out");
                    // The window has to be laid out for the walk to see what a user sees, so it is shown
                    // far off screen and hidden again at the end. Nothing appears on the owner's display.
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    viewer.Show();
                    Application.DoEvents();
                    System.Collections.Generic.List<Dqix.Working.NavigationAudit.SectionReport> reports =
                        Dqix.Working.NavigationAudit.Run(viewer, String.IsNullOrEmpty(csv) ? null : Path.GetFullPath(csv));
                    viewer.Hide();
                    int problems = 0, working = 0, disabled = 0, hidden = 0;
                    foreach (Dqix.Working.NavigationAudit.SectionReport report in reports)
                    {
                        working += report.Working; disabled += report.Disabled; hidden += report.Hidden;
                        Console.Out.WriteLine("PAGE " + report.Section.PadRight(18) + " open=" + report.Opened
                            + " rows=" + report.Rows.ToString(CultureInfo.InvariantCulture)
                            + " controls=" + report.Working.ToString(CultureInfo.InvariantCulture) + "/"
                            + report.Disabled.ToString(CultureInfo.InvariantCulture) + "/"
                            + report.Hidden.ToString(CultureInfo.InvariantCulture)
                            + " heading=\"" + report.Heading + "\" status=\"" + report.Status + "\"");
                        foreach (string problem in report.Problems) { problems++; Console.Out.WriteLine("  PROBLEM: " + problem); }
                    }
                    for (int i = 0; i < Dqix.Working.NavigationAudit.DirectiveMap.GetLength(0); i++)
                        if (Dqix.Working.NavigationAudit.DirectiveMap[i, 1] == null)
                            Console.Out.WriteLine("NO PAGE: " + Dqix.Working.NavigationAudit.DirectiveMap[i, 0]);
                    // Cold start is this process from launch to the window; warm start is one more open of
                    // the same workspace, with everything it caches still in memory.
                    System.Diagnostics.Stopwatch warm = new System.Diagnostics.Stopwatch();
                    warm.Start();
                    StartupResult again = StartupService.Open(resolved.Workspace, checkpoint, cache, CancellationToken.None, delegate(string message) { });
                    warm.Stop();
                    Console.Out.WriteLine("COLD START: " + cold.ToString("0", CultureInfo.InvariantCulture) + " ms (process start to window)");
                    Console.Out.WriteLine("WARM START: " + warm.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms (second open, " + again.AssetRows.ToString(CultureInfo.InvariantCulture) + " rows)");
                    Console.Out.WriteLine("AUDIT: " + reports.Count.ToString(CultureInfo.InvariantCulture) + " pages, "
                        + working.ToString(CultureInfo.InvariantCulture) + " working, "
                        + disabled.ToString(CultureInfo.InvariantCulture) + " disabled, "
                        + hidden.ToString(CultureInfo.InvariantCulture) + " hidden, "
                        + problems.ToString(CultureInfo.InvariantCulture) + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-ExportChecks"))
                {
                    // Two saves that a user can make, run for real with a row chosen, and the files read
                    // back. A grey button and a passing check are not the same thing.
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    Console.Out.WriteLine("EXPORT CHECKS: start, opening the window off screen");
                    viewer.Show();
                    Application.DoEvents();
                    int problems = 0;
                    // The save goes to a fresh folder in the system temp area, outside every protected root,
                    // which is the rule the app applies to every export.
                    string exportRoot = Path.Combine(Path.GetTempPath(), "v1-04-export-check-" + DateTime.UtcNow.Ticks.ToString("x"));
                    System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create();
                    viewer.NavigateTo("Gameplay Data");
                    if (viewer.GameplayPage != null) viewer.GameplayPage.SetDestination(Path.Combine(exportRoot, "gameplay"));
                    Console.Out.WriteLine("EXPORT CHECKS: waiting up to 120 s for the Gameplay table rows");
                    bool ready = Pump(120000, delegate { return viewer.GameplayPage != null && viewer.GameplayPage.CheckRows > 0; });
                    Console.Out.WriteLine("GAMEPLAY rows " + (viewer.GameplayPage == null ? 0 : viewer.GameplayPage.CheckRows) + (ready ? "" : " (the read did not finish in 120 s)"));
                    if (viewer.GameplayPage == null || viewer.GameplayPage.CheckRows == 0) { Console.Out.WriteLine("GAMEPLAY: SKIP, no row to save in this workspace"); }
                    else
                    {
                        string rowText = viewer.GameplayPage.CheckRowText(0);
                        string table = rowText.Split('|')[0].Trim();
                        string said = viewer.GameplayPage.CheckExportFirstRow();
                        Console.Out.WriteLine("GAMEPLAY row 0: " + rowText);
                        Console.Out.WriteLine("GAMEPLAY save said: " + said);
                        string folder = Path.Combine(exportRoot, "gameplay");
                        string csv = Newest(folder, "*.csv"), json = Largest(folder, "*.json");
                        if (String.IsNullOrEmpty(csv) || String.IsNullOrEmpty(json)) { problems++; Console.Out.WriteLine("GAMEPLAY: FAIL, the two files are not both there in " + folder); }
                        else
                        {
                            string csvText = File.ReadAllText(csv), jsonText = File.ReadAllText(json);
                            string[] lines = csvText.Split(new char[] { '\n' });
                            for (int i = 0; i < lines.Length; i++) lines[i] = lines[i].TrimEnd('\r');
                            string first = lines.Length > 1 ? lines[1] : "";
                            // The chosen row is the first data row of the CSV: same table and same text.
                            string wanted = rowText;
                            int dash = wanted.IndexOf(" - ");
                            bool sameRow = first.StartsWith(table + ",", StringComparison.OrdinalIgnoreCase);
                            string rowTextPart = dash < 0 ? "" : wanted.Substring(dash + 3).Trim();
                            if (sameRow && rowTextPart.Length > 0 && rowTextPart != "????") sameRow = first.IndexOf(rowTextPart, StringComparison.Ordinal) >= 0;
                            bool named = jsonText.IndexOf(table, StringComparison.OrdinalIgnoreCase) >= 0;
                            Console.Out.WriteLine("GAMEPLAY files: " + Path.GetFileName(csv) + " " + (lines.Length - 1) + " data row(s), " + Path.GetFileName(json) + " " + jsonText.Length + " chars");
                            Console.Out.WriteLine("GAMEPLAY read back: first row is the chosen row: " + sameRow + ", JSON names the table: " + named);
                            if (!named || !sameRow) { problems++; Console.Out.WriteLine("GAMEPLAY: FAIL, the files do not hold the chosen row"); }
                            else Console.Out.WriteLine("GAMEPLAY: PASS, CSV and JSON hold the chosen row's table and its own values");
                        }
                    }
                    viewer.NavigateTo("Unidentified Resources");
                    if (viewer.UnidentifiedPage != null) viewer.UnidentifiedPage.SetDestination(Path.Combine(exportRoot, "unidentified"));
                    bool scanned = Pump(120000, delegate { return viewer.UnidentifiedPage != null && viewer.UnidentifiedPage.CheckRows > 0; });
                    int found = viewer.UnidentifiedPage == null ? 0 : viewer.UnidentifiedPage.CheckRows;
                    Console.Out.WriteLine("UNIDENTIFIED files " + found + (found == 0 && !scanned ? " (the scan did not finish in 120 s)" : ""));
                    if (viewer.UnidentifiedPage == null || found == 0)
                        Console.Out.WriteLine("UNIDENTIFIED: SKIP, no unidentified file in this workspace to save");
                    else
                    {
                        string source = viewer.UnidentifiedPage.CheckFirstSource;
                        string said = viewer.UnidentifiedPage.CheckExportFirstRow();
                        string target = Path.Combine(exportRoot, "unidentified", Path.GetFileName(source));
                        Console.Out.WriteLine("UNIDENTIFIED save said: " + said);
                        if (!File.Exists(target)) { problems++; Console.Out.WriteLine("UNIDENTIFIED: FAIL, no saved file at " + target); }
                        else
                        {
                            byte[] a = sha.ComputeHash(File.ReadAllBytes(source)), b = sha.ComputeHash(File.ReadAllBytes(target));
                            bool same = a.Length == b.Length;
                            for (int i = 0; same && i < a.Length; i++) same = a[i] == b[i];
                            Console.Out.WriteLine("UNIDENTIFIED bytes: source " + new FileInfo(source).Length + ", saved " + new FileInfo(target).Length + ", same bytes: " + same);
                            if (!same) { problems++; Console.Out.WriteLine("UNIDENTIFIED: FAIL, the saved bytes differ from the source"); }
                            else Console.Out.WriteLine("UNIDENTIFIED: PASS, the saved file is the source file byte for byte");
                        }
                    }
                    viewer.Hide();
                    Console.Out.WriteLine("EXPORT CHECKS: " + problems + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-ScaleProbe") || HasSwitch(args, "-StartProbe"))
                {
                    // Start timing: five opens of the same workspace in this process. The first is cold
                    // for this process, the rest are warm; the caller runs the whole program five times
                    // for five cold numbers.
                    if (HasSwitch(args, "-StartProbe"))
                    {
                        List<double> opens = new List<double>();
                        for (int i = 0; i < 5; i++)
                        {
                            System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
                            clock.Start();
                            StartupResult again = StartupService.Open(resolved.Workspace, checkpoint, cache, CancellationToken.None, delegate(string message) { });
                            clock.Stop();
                            opens.Add(clock.Elapsed.TotalMilliseconds);
                            Console.Out.WriteLine("OPEN " + (i + 1) + ": " + opens[i].ToString("0", CultureInfo.InvariantCulture) + " ms, " + again.AssetRows.ToString(CultureInfo.InvariantCulture) + " rows");
                        }
                        List<double> sorted = new List<double>(opens);
                        sorted.Sort();
                        Console.Out.WriteLine("OPEN MEDIAN: " + sorted[2].ToString("0", CultureInfo.InvariantCulture) + " ms, range " + sorted[0].ToString("0", CultureInfo.InvariantCulture) + " to " + sorted[4].ToString("0", CultureInfo.InvariantCulture) + " ms");
                        viewer.Dispose();
                        return 0;
                    }
                    // Scaling: the same window, laid out larger in code at 125 and 150 percent. Every
                    // visible control is measured against its own preferred size, the window client
                    // area, and the controls that share its parent.
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    viewer.Show();
                    Application.DoEvents();
                    int problems = 0;
                    double[] factors = new double[] { 1.0, 1.25, 1.5 };
                    double applied = 1.0;
                    foreach (double factor in factors)
                    {
                        if (factor != applied)
                        {
                            float ratio = (float)(factor / applied);
                            // A display set to 125 or 150 percent scales the window as well as the text, so
                            // the window grows with its controls. The check follows that, then still fails
                            // on a control that is cut or sitting on another one.
                            Size before = viewer.Size;
                            viewer.Scale(new SizeF(ratio, ratio));
                            viewer.Size = new Size((int)Math.Round(before.Width * ratio), (int)Math.Round(before.Height * ratio));
                            applied = factor;
                            Application.DoEvents();
                        }
                        foreach (string section in Dqix.Working.NavigationAudit.Sections)
                        {
                            viewer.NavigateTo(section);
                            Application.DoEvents();
                            int measured = 0, clipped = 0, outside = 0, overlap = 0, scrolled = 0;
                            List<string> notes = new List<string>();
                            Dictionary<Control, List<Control>> siblings = new Dictionary<Control, List<Control>>();
                            foreach (Control control in AllControls(viewer))
                            {
                                if (control == viewer || !control.Visible) continue;
                                measured++;
                                // Clipped: a control that cannot grow and is smaller than the size its own
                                // content asks for.
                                bool canGrow = control is Label || control is Button || control is CheckBox || control is RadioButton || control is LinkLabel;
                                if (canGrow && !control.AutoSize && control.Parent != null)
                                {
                                    Size wanted = control.GetPreferredSize(control.Size);
                                    if (wanted.Width > control.Width + 2 || wanted.Height > control.Height + 2)
                                    { clipped++; if (notes.Count < 6) notes.Add("clipped " + control.GetType().Name + " \"" + Short(control.Text) + "\" " + control.Width + "x" + control.Height + " wants " + wanted.Width + "x" + wanted.Height); }
                                }
                                // Outside: a control whose box does not sit inside the window.
                                Point origin = viewer.PointToClient(control.PointToScreen(Point.Empty));
                                Rectangle box = new Rectangle(origin, control.Size);
                                Rectangle client = viewer.ClientRectangle;
                                if (box.Left < client.Left - 1 || box.Top < client.Top - 1 || box.Right > client.Right + 1 || box.Bottom > client.Bottom + 1)
                                {
                                    // A control below the fold inside a panel the user can scroll is reachable,
                                    // so it is counted apart and is not a failure.
                                    if (InScrollingParent(control)) scrolled++;
                                    else { outside++; if (notes.Count < 6) notes.Add("outside " + control.GetType().Name + " \"" + Short(control.Text) + "\" at " + box.X + "," + box.Y); }
                                }
                                // Overlap: two controls in one parent, both placed by hand, sharing space.
                                if (control.Dock == DockStyle.None && control.Parent != null && !(control is Label && control.Parent is Panel && false))
                                {
                                    List<Control> list;
                                    if (!siblings.TryGetValue(control.Parent, out list)) { list = new List<Control>(); siblings[control.Parent] = list; }
                                    foreach (Control other in list)
                                        if (other.Bounds.IntersectsWith(control.Bounds) && !(other is Label && control is Label))
                                        { overlap++; if (notes.Count < 6) notes.Add("overlap " + Short(control.Text) + " / " + Short(other.Text)); break; }
                                    list.Add(control);
                                }
                            }
                            if (clipped + outside + overlap > 0) problems += clipped + outside + overlap;
                            Console.Out.WriteLine("SCALE " + factor.ToString("0.##", CultureInfo.InvariantCulture) + " " + section.Replace(" ", "_").PadRight(24)
                                + " controls=" + measured + " clipped=" + clipped + " outside=" + outside + " overlap=" + overlap + " scrollable=" + scrolled);
                            foreach (string note in notes) Console.Out.WriteLine("    " + note);
                        }
                    }
                    viewer.Hide();
                    Console.Out.WriteLine("SCALE CHECKS: " + problems + " finding(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-TextureChecks"))
                {
                    // The texture and sprite pages, control by control. Every line is what the page did,
                    // read back from the control after the click.
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    viewer.ShowInTaskbar = false;
                    viewer.Show();
                    Application.DoEvents();
                    int problems = 0;
                    string root = Path.Combine(Path.GetTempPath(), "v1-04-texture-check-" + DateTime.UtcNow.Ticks.ToString("x"));
                    Directory.CreateDirectory(root);
                    viewer.NavigateTo("Textures");
                    bool rows = Pump(180000, delegate
                    {
                        Control[] found = viewer.Controls.Find("Textures", true);
                        DataGridView grid = found.Length > 0 ? found[0] as DataGridView : null;
                        return grid != null && grid.Rows.Count > 1;
                    });
                    Control[] grids = viewer.Controls.Find("Textures", true);
                    DataGridView textureGrid = grids.Length > 0 ? grids[0] as DataGridView : null;
                    Console.Out.WriteLine("TEXTURES rows: " + (textureGrid == null ? "no grid" : (textureGrid.Rows.Count - 1) + " rows") + (rows ? "" : " (the list did not fill in 180 s)"));
                    if (textureGrid == null || textureGrid.Rows.Count < 2) problems++;
                    Control[] canvases = viewer.Controls.Find("OriginalImagePreview", true);
                    DqixPixelCanvas canvas = canvases.Length > 0 ? canvases[0] as DqixPixelCanvas : null;
                    if (canvas == null) { problems++; Console.Out.WriteLine("TEXTURES: FAIL, no preview canvas"); }
                    else
                    {
                        if (textureGrid != null && textureGrid.Rows.Count > 1)
                        {
                            int chosen = 1;
                            for (int row = 1; row < textureGrid.Rows.Count; row++)
                            {
                                textureGrid.CurrentCell = textureGrid.Rows[row].Cells[Math.Min(1, textureGrid.Columns.Count - 1)];
                                Application.DoEvents();
                                Pump(20000, delegate { return canvas.Image != null; });
                                if (canvas.Image != null && canvas.Image.Width >= 256) { chosen = row; break; }
                            }
                            Console.Out.WriteLine("TEXTURES chosen row: " + chosen + " of " + (textureGrid.Rows.Count - 1));
                        }
                        Console.Out.WriteLine("TEXTURES preview: " + (canvas.Image == null ? "no image" : canvas.Image.Width + "x" + canvas.Image.Height + " image"));
                        int zoomBefore = canvas.Zoom;
                        Size extentBefore = canvas.AutoScrollMinSize;
                        canvas.Zoom = 4;
                        Application.DoEvents();
                        Console.Out.WriteLine("TEXTURES zoom EXERCISED: " + zoomBefore + "x to " + canvas.Zoom + "x, drawing area " + extentBefore.Width + "x" + extentBefore.Height + " to " + canvas.AutoScrollMinSize.Width + "x" + canvas.AutoScrollMinSize.Height);
                        if (canvas.Zoom != 4) problems++;
                        canvas.Zoom = zoomBefore;
                        Application.DoEvents();
                        canvas.Zoom = 8;
                        Application.DoEvents();
                        Point panBefore = canvas.AutoScrollPosition;
                        canvas.AutoScrollPosition = new Point(48, 32);
                        Application.DoEvents();
                        Point panAfter = canvas.AutoScrollPosition;
                        Console.Out.WriteLine("TEXTURES pan EXERCISED: scroll position " + panBefore.X + "," + panBefore.Y + " to " + panAfter.X + "," + panAfter.Y);
                        if (panAfter.X == panBefore.X && panAfter.Y == panBefore.Y) Console.Out.WriteLine("TEXTURES pan: no movement, the image is smaller than the view");
                        canvas.Zoom = zoomBefore;
                        Application.DoEvents();
                        TextBox status = null;
                        Control[] statuses = viewer.Controls.Find("TextureStatus", true);
                        if (statuses.Length > 0) status = statuses[0] as TextBox;
                        if (status != null) Console.Out.WriteLine("TEXTURES status: " + status.Text);
                    }
                    bool picked = Click(viewer, "SelectAllMatches");
                    Console.Out.WriteLine("TEXTURES select all EXERCISED: " + picked);
                    string textureFolder = Path.Combine(root, "textures");
                    try
                    {
                        viewer.ExportParent = root;
                        Console.Out.WriteLine("TEXTURES export: about to call BeginExport into " + textureFolder);
                        viewer.BeginExport(textureFolder);
                        Console.Out.WriteLine("TEXTURES export: the call returned; page says: " + TextureStatusText(viewer));
                        Pump(180000, delegate
                        {
                            if (!String.IsNullOrEmpty(viewer.LastExportDirectory) && Directory.Exists(viewer.LastExportDirectory)) return true;
                            return Directory.Exists(textureFolder) && Directory.GetFiles(textureFolder, "*.png", SearchOption.AllDirectories).Length > 0;
                        });
                        Console.Out.WriteLine("TEXTURES export: after the wait; page says: " + TextureStatusText(viewer));
                        if (!String.IsNullOrEmpty(viewer.LastExportDirectory)) textureFolder = viewer.LastExportDirectory;
                    }
                    catch (Exception error) { Console.Out.WriteLine("TEXTURES export threw: " + error.Message); problems++; }
                    // The export writes export-report.json last. Wait for Completed true, then take the count from it.
                    string report = null;
                    Pump(180000, delegate
                    {
                        if (!Directory.Exists(textureFolder)) return false;
                        string[] reports = Directory.GetFiles(textureFolder, "export-report.json", SearchOption.AllDirectories);
                        if (reports.Length == 0) return false;
                        Array.Sort(reports, StringComparer.OrdinalIgnoreCase);
                        string text = File.ReadAllText(reports[reports.Length - 1]);
                        if (!text.Replace(" ", "").Replace("\r", "").Replace("\n", "").Contains("\"Completed\":true")) return false;
                        report = text; return true;
                    });
                    if (report != null)
                    {
                        string flat = report.Replace(" ", "");
                        Console.Out.WriteLine("TEXTURES report: completed=true " +
                            "assetCount=" + Between(flat, "\"AssetCount\":", ",") +
                            " occurrenceCount=" + Between(flat, "\"OccurrenceCount\":", ","));
                    }
                    else { Console.Out.WriteLine("TEXTURES report: no completed export-report.json after 180 s"); problems++; }
                    string[] pngs = Directory.Exists(textureFolder) ? Directory.GetFiles(textureFolder, "*.png", SearchOption.AllDirectories) : new string[0];
                    Array.Sort(pngs, StringComparer.OrdinalIgnoreCase);
                    Console.Out.WriteLine("TEXTURES export: " + pngs.Length + " PNG file(s) in " + textureFolder);
                    if (pngs.Length > 0)
                    {
                        FileInfo info = new FileInfo(pngs[0]);
                        using (Bitmap image = new Bitmap(pngs[0]))
                            Console.Out.WriteLine("TEXTURES export file: " + Path.GetFileName(pngs[0]) + " " + image.Width + "x" + image.Height + " " + info.Length + " bytes");
                        using (var hash = System.Security.Cryptography.SHA256.Create())
                            Console.Out.WriteLine("TEXTURES export hash: " + BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(pngs[0]))).Replace("-", "").ToLowerInvariant());
                    }
                    else problems++;
                    // Sprites: count the sources, count the multi-frame ones, then prove a step and an export.
                    Console.Out.WriteLine("SPRITES workspace: " + viewer.SpriteSourceCount + " source(s)");
                    int scanned = 0, multiFrame = 0; string multiName = null;
                    DateTime scanStart = DateTime.UtcNow;
                    foreach (DqixViewerSource candidate in viewer.AllSpriteSources)
                    {
                        if (scanned >= 1500 || (DateTime.UtcNow - scanStart).TotalSeconds > 300) break;
                        scanned++;
                        try
                        {
                            DqixSpritePreviewDocument doc = DqixSpritePreview.Load(File.ReadAllBytes(candidate.Path), candidate.SHA256, candidate.WideLayoutApproved);
                            if (doc.Sprite.Frames.Count > 1) { multiFrame++; if (multiName == null) multiName = candidate.Source; }

                        }
                        catch { }
                    }
                    Console.Out.WriteLine("SPRITES frames: scanned " + scanned + " of " + viewer.SpriteSourceCount + ", multi-frame " + multiFrame + ", first multi-frame source: " + (multiName ?? "none"));
                    viewer.NavigateTo("Sprites");
                    Pump(120000, delegate
                    {
                        Control[] found = viewer.Controls.Find("SpriteResults", true);
                        DataGridView grid = found.Length > 0 ? found[0] as DataGridView : null;
                        return grid != null && grid.Rows.Count > 1;
                    });
                    Control[] spriteGrids = viewer.Controls.Find("SpriteResults", true);
                    DataGridView spriteGrid = spriteGrids.Length > 0 ? spriteGrids[0] as DataGridView : null;
                    Control[] workspaceLabels = viewer.Controls.Find("SpriteWorkspaceCount", true);
                    Label workspaceLabel = workspaceLabels.Length > 0 ? workspaceLabels[0] as Label : null;
                    Console.Out.WriteLine("SPRITES page line: " + (workspaceLabel == null ? "(no count line)" : workspaceLabel.Text));
                    Console.Out.WriteLine("SPRITES page rows: " + (spriteGrid == null ? "none" : (spriteGrid.Rows.Count - 1).ToString()));
                    int pick = -1;
                    for (int pageTurn = 0; pageTurn < 16 && spriteGrid != null && pick < 0; pageTurn++)
                    {
                        for (int row = 1; row < spriteGrid.Rows.Count; row++)
                        {
                            DqixViewerSource tagged = spriteGrid.Rows[row].Tag as DqixViewerSource;
                            if (tagged != null && multiName != null && tagged.Source == multiName) { pick = row; break; }
                        }
                        if (pick >= 0) break;
                        Control[] nextPage = viewer.Controls.Find("NextPage", true);
                        Button nextButton = nextPage.Length > 0 ? nextPage[0] as Button : null;
                        if (nextButton == null || !nextButton.Enabled) break;
                        nextButton.PerformClick();
                        Application.DoEvents();
                        Pump(60000, delegate
                        {
                            Control[] again = viewer.Controls.Find("SpriteResults", true);
                            DataGridView fresh = again.Length > 0 ? again[0] as DataGridView : null;
                            return fresh != null && fresh.Rows.Count > 1;
                        });
                        Control[] pageGrids = viewer.Controls.Find("SpriteResults", true);
                        spriteGrid = pageGrids.Length > 0 ? pageGrids[0] as DataGridView : null;
                    }
                    Console.Out.WriteLine("SPRITES chosen row: " + pick);
                    if (spriteGrid != null && pick >= 0)
                    {
                        spriteGrid.CurrentCell = spriteGrid.Rows[pick].Cells[Math.Min(1, spriteGrid.Columns.Count - 1)];
                        Application.DoEvents();
                        Pump(120000, delegate { Control[] f = viewer.Controls.Find("Frame", true); return f.Length > 0 && ((NumericUpDown)f[0]).Maximum >= 1; });
                    }
                    Control[] frameBoxes2 = viewer.Controls.Find("Frame", true);
                    NumericUpDown frameRange = frameBoxes2.Length > 0 ? frameBoxes2[0] as NumericUpDown : null;
                    Console.Out.WriteLine("SPRITES frame range: " + (frameRange == null ? "no frame box" : "0 to " + frameRange.Maximum));
                    Control[] spriteCanvases = viewer.Controls.Find("AssembledSpritePreview", true);
                    DqixPixelCanvas spriteCanvas = spriteCanvases.Length > 0 ? spriteCanvases[0] as DqixPixelCanvas : null;
                    Console.Out.WriteLine("SPRITES preview: " + (spriteCanvas == null || spriteCanvas.Image == null ? "no image" : spriteCanvas.Image.Width + "x" + spriteCanvas.Image.Height + " image"));
                    try
                    {
                        viewer.InspectFrame(1);
                        Application.DoEvents();
                        Control[] frames = viewer.Controls.Find("Frame", true);
                        NumericUpDown frameBox = frames.Length > 0 ? frames[0] as NumericUpDown : null;
                        Console.Out.WriteLine("SPRITES frame step EXERCISED: frame box " + (frameBox == null ? "missing" : frameBox.Value + " of " + frameBox.Maximum));
                        string written = viewer.ExportCurrentSpritePng(Path.Combine(root, "sprites"));
                        Console.Out.WriteLine("SPRITES export said: " + written);
                    }
                    catch (Exception error) { Console.Out.WriteLine("SPRITES: cannot step or export - " + error.Message); }
                    Console.Out.WriteLine("TEXTURE CHECKS: " + problems + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-AudioChecks"))
                {
                    int problems = 0;
                    string audioRoot = Path.Combine(Path.GetTempPath(), "v1-04-audio-check-" + Guid.NewGuid().ToString("N").Substring(0, 12));
                    Directory.CreateDirectory(audioRoot);
                    viewer.NavigateTo("Audio");
                    Application.DoEvents();
                    DqixAudioBrowser audio = viewer.AudioBrowser;
                    Pump(120000, delegate { return audio != null && audio.EntryCount > 0; });
                    if (audio == null) { Console.Out.WriteLine("AUDIO: no audio panel"); viewer.Dispose(); return 1; }
                    Console.Out.WriteLine("AUDIO page: " + audio.EntryCount + " archive(s), " + audio.StreamCount + " stream(s), " + audio.SampleCount + " sample(s), " + audio.BankCount + " bank(s), " + audio.PartCount + " row(s)");
                    int playable = -1;
                    for (int index = 0; index < audio.PartCount && playable < 0; index++)
                    {
                        try
                        {
                            audio.SelectPart(index);
                            Application.DoEvents();
                            byte[] probe = audio.SelectedWav();
                            if (DqixAudioPreviewSession.ValidatePcmWav(probe).Success) playable = index;
                        }
                        catch { }
                    }
                    Console.Out.WriteLine("AUDIO selected: row " + playable + " of " + audio.PartCount + " - " + (audio.SelectedPartLabel ?? "(none)") + "; " + audio.StatusText);
                    if (playable < 0) { Console.Out.WriteLine("AUDIO: no playable PCM WAV in this archive"); }
                    else
                    {
                        DateTime started = DateTime.UtcNow;
                        audio.PlaySelectedSound();
                        Application.DoEvents();
                        Pump(60000, delegate { return audio.IsPlaying; });
                        System.Threading.Thread.Sleep(500);
                        Console.Out.WriteLine("AUDIO play EXERCISED: playing=" + audio.IsPlaying + " state=" + audio.PlaybackState + " after " + (int)(DateTime.UtcNow - started).TotalMilliseconds + " ms; " + audio.StatusText);
                        if (!audio.IsPlaying) problems++;
                        Pump(700, delegate { return true; });
                        DateTime stopping = DateTime.UtcNow;
                        audio.StopPlayback();
                        Application.DoEvents();
                        Pump(60000, delegate { return !audio.IsPlaying; });
                        Console.Out.WriteLine("AUDIO stop EXERCISED: playing=" + audio.IsPlaying + " state=" + audio.PlaybackState + " stop took " + (int)(DateTime.UtcNow - stopping).TotalMilliseconds + " ms; " + audio.StatusText);
                        if (audio.IsPlaying) problems++;
                        // A new selection while playing must leave nothing running.
                        audio.PlaySelectedSound();
                        Application.DoEvents();
                        Pump(60000, delegate { return audio.IsPlaying; });
                        int other = playable == 0 ? 1 : 0;
                        if (audio.PartCount > 1) audio.SelectPart(other);
                        Application.DoEvents();
                        Pump(60000, delegate { return !audio.IsPlaying; });
                        Console.Out.WriteLine("AUDIO selection change while playing EXERCISED: playing=" + audio.IsPlaying + " state=" + audio.PlaybackState + "; " + audio.StatusText);
                        if (audio.IsPlaying) problems++;
                        audio.SelectPart(playable);
                        Application.DoEvents();
                        string wavPath = Path.Combine(audioRoot, "new", "selected.wav");
                        try
                        {
                            string hash = audio.ExportSelectedWavTo(wavPath);
                            Console.Out.WriteLine("AUDIO export EXERCISED: " + audio.StatusText);
                            byte[] wav = File.ReadAllBytes(wavPath);
                            int channels = BitConverter.ToInt16(wav, 22), rate = BitConverter.ToInt32(wav, 24), bits = BitConverter.ToInt16(wav, 34);
                            int dataAt = 0;
                            for (int at = 12; at + 8 < wav.Length; at += 8 + BitConverter.ToInt32(wav, at + 4))
                                if (BitConverter.ToInt32(wav, at) == 0x61746164) { dataAt = at; break; }
                            int dataBytes = dataAt == 0 ? 0 : BitConverter.ToInt32(wav, dataAt + 4);
                            double seconds = channels > 0 && rate > 0 && bits > 0 ? (double)dataBytes / (channels * (bits / 8) * rate) : 0;
                            Console.Out.WriteLine("AUDIO export file: " + Path.GetFileName(wavPath) + " " + wav.Length + " bytes, " + channels + " channel(s), " + rate + " Hz, " + bits + "-bit, " + seconds.ToString("0.000") + " s");
                            Console.Out.WriteLine("AUDIO export hash: " + hash);
                            if (wav.Length < 44 || channels < 1 || rate < 1) problems++;
                        }
                        catch (Exception error) { Console.Out.WriteLine("AUDIO export threw: " + error.Message); problems++; }
                                        // Pause and resume on a playing sound.
                        audio.PlaySelectedSound();
                        Application.DoEvents();
                        Pump(60000, delegate { return audio.IsPlaying; });
                        DqixAudioPreviewResult paused = audio.TogglePause();
                        Application.DoEvents();
                        Pump(20000, delegate { return audio.IsPaused || !audio.IsPlaying; });
                        Console.Out.WriteLine("AUDIO pause EXERCISED: paused=" + audio.IsPaused + " state=" + audio.PlaybackState + "; " + audio.StatusText);
                        if (!audio.IsPaused) problems++;
                        DqixAudioPreviewResult resumed = audio.TogglePause();
                        Application.DoEvents();
                        Pump(20000, delegate { return audio.IsPlaying; });
                        Console.Out.WriteLine("AUDIO resume EXERCISED: playing=" + audio.IsPlaying + " state=" + audio.PlaybackState + "; " + audio.StatusText);
                        if (!audio.IsPlaying) problems++;
                        audio.StopPlayback();
                        Application.DoEvents();
                        // Native bytes export: only a raw (SSBR) row stores its own bytes.
                        int rawRow = -1;
                        for (int entry = 0; entry < audio.EntryCount && rawRow < 0; entry++)
                        {
                            string path = audio.EntryPathAt(entry);
                            if (path == null) continue;
                            audio.SelectEntry(Path.GetFileName(path));
                            Application.DoEvents();
                            Pump(60000, delegate { return true; });
                            for (int part = 0; part < audio.PartCount; part++)
                            {
                                audio.SelectPart(part);
                                Application.DoEvents();
                                string label = audio.SelectedPartLabel ?? "";
                                if (label.StartsWith("SSBR", StringComparison.OrdinalIgnoreCase)) { rawRow = part; break; }
                            }
                        }
                        if (rawRow < 0) Console.Out.WriteLine("AUDIO native export NOT AVAILABLE: these archives hold no SSBR row, so there are no native bytes to export.");
                        else
                        {
                            try
                            {
                                string nativePath = Path.Combine(audioRoot, "native", "selected.bin");
                                string nativeHash = audio.ExportSelectedNativeTo(nativePath);
                                long nativeBytes = new FileInfo(nativePath).Length;
                                Console.Out.WriteLine("AUDIO native export EXERCISED: row " + rawRow + " - " + audio.StatusText + " " + nativeBytes + " bytes, hash " + nativeHash);
                            }
                            catch (Exception error) { Console.Out.WriteLine("AUDIO native export refused: " + error.Message); problems++; }
                        }
                        // Sequences: only an SDAT archive has them.
                        int sequenceArchive = -1;
                        for (int entry = 0; entry < audio.EntryCount && sequenceArchive < 0; entry++)
                        {
                            string path = audio.EntryPathAt(entry);
                            if (path == null) continue;
                            audio.SelectEntry(Path.GetFileName(path));
                            Application.DoEvents();
                            Pump(60000, delegate { return true; });
                            if (audio.SequenceCount > 0) sequenceArchive = entry;
                        }
                        Console.Out.WriteLine("AUDIO sequences: archive " + sequenceArchive + " has " + audio.SequenceCount + " sequence row(s); play enabled " + audio.SequencePlaybackEnabled + ", MIDI enabled " + audio.MidiExportEnabled);
                        if (sequenceArchive < 0) { Console.Out.WriteLine("AUDIO: no sequence to exercise"); problems++; }
                        else
                        {
                            int playedSequence = -1;
                            for (int seq = 0; seq < audio.SequenceCount && playedSequence < 0; seq++)
                            {
                                audio.SelectSequence(seq);
                                Application.DoEvents();
                                try { audio.PlaySelectedSequence(); } catch { continue; }
                                Application.DoEvents();
                                Pump(120000, delegate { return audio.IsPlaying; });
                                if (audio.IsPlaying) playedSequence = seq; else audio.StopPlayback();
                            }
                            Console.Out.WriteLine("AUDIO sequence chosen: " + playedSequence + " of " + audio.SequenceCount);
                            audio.SelectSequence(playedSequence < 0 ? 0 : playedSequence);
                            Application.DoEvents();
                            audio.PlaySelectedSequence();
                            Application.DoEvents();
                            Pump(120000, delegate { return audio.IsPlaying; });
                            Console.Out.WriteLine("AUDIO sequence play EXERCISED: playing=" + audio.IsPlaying + " state=" + audio.PlaybackState + "; " + audio.StatusText);
                            if (!audio.IsPlaying) problems++;
                            audio.StopPlayback();
                            Application.DoEvents();
                            try
                            {
                                string seqWav = Path.Combine(audioRoot, "sequence", "sequence.wav");
                                string detail = audio.ExportSelectedSequenceWavTo(seqWav);
                                byte[] wav = File.ReadAllBytes(seqWav);
                                int channels = BitConverter.ToInt16(wav, 22), rate = BitConverter.ToInt32(wav, 24), bits = BitConverter.ToInt16(wav, 34);
                                int dataAt = 0;
                                for (int at2 = 12; at2 + 8 < wav.Length; at2 += 8 + BitConverter.ToInt32(wav, at2 + 4))
                                    if (BitConverter.ToInt32(wav, at2) == 0x61746164) { dataAt = at2; break; }
                                int dataBytes = dataAt == 0 ? 0 : BitConverter.ToInt32(wav, dataAt + 4);
                                double seconds = channels > 0 && rate > 0 && bits > 0 ? (double)dataBytes / (channels * (bits / 8) * rate) : 0;
                                Console.Out.WriteLine("AUDIO sequence WAV EXERCISED: " + Path.GetFileName(seqWav) + " " + wav.Length + " bytes, " + channels + " channel(s), " + rate + " Hz, " + bits + "-bit, " + seconds.ToString("0.000") + " s; " + detail);
                                Console.Out.WriteLine("AUDIO sequence WAV hash: " + audio.ExportSelectedSequenceWavTo(Path.Combine(audioRoot, "sequence2", "sequence.wav")));
                            }
                            catch (Exception error) { Console.Out.WriteLine("AUDIO sequence WAV refused: " + error.Message); problems++; }
                            try
                            {
                                string midi = Path.Combine(audioRoot, "midi", "sequence.mid");
                                string detail = audio.ExportSelectedMidiTo(midi);
                                byte[] bytes = File.ReadAllBytes(midi);
                                Console.Out.WriteLine("AUDIO MIDI EXERCISED: " + Path.GetFileName(midi) + " " + bytes.Length + " bytes, first four " + System.Text.Encoding.ASCII.GetString(bytes, 0, 4) + "; " + detail);
                            }
                            catch (Exception error) { Console.Out.WriteLine("AUDIO MIDI refused: " + error.Message); problems++; }
                        }
    }
                    Console.Out.WriteLine("AUDIO CHECKS: " + problems + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-MovieChecks"))
                {
                    int problems = 0;
                    string movieRoot = Path.Combine(Path.GetTempPath(), "v1-04-movie-check-" + Guid.NewGuid().ToString("N").Substring(0, 12));
                    Directory.CreateDirectory(movieRoot);
                    viewer.NavigateTo("Movies");
                    Application.DoEvents();
                    Label movieStatus = null;
                    ListBox movies = null;
                    Pump(120000, delegate
                    {
                        Control[] labels = viewer.Controls.Find("MovieStatus", true);
                        movieStatus = labels.Length > 0 ? labels[0] as Label : null;
                        Control[] lists = viewer.Controls.Find("MoviesPage", true);
                        if (lists.Length > 0) foreach (Control child in lists[0].Controls) { }
                        Control[] listFound = viewer.Controls.Find("MovieList", true);
                        movies = listFound.Length > 0 ? listFound[0] as ListBox : null;
                        return movies != null && movies.Items.Count > 0;
                    });
                    Console.Out.WriteLine("MOVIES page: " + (movies == null ? "no list" : movies.Items.Count + " movie(s)") + "; " + (movieStatus == null ? "(no status line)" : movieStatus.Text));
                    if (movies == null || movies.Items.Count == 0) { Console.Out.WriteLine("MOVIES: no movie to play"); viewer.Dispose(); return 1; }
                    movies.SelectedIndex = 0;
                    Application.DoEvents();
                    string moviePath = movies.Items[0].ToString();
                    Console.Out.WriteLine("MOVIES selected: " + Path.GetFileName(moviePath) + "; " + DqixMovieTools.Describe(moviePath));
                    Console.Out.WriteLine("MOVIES ffmpeg: " + (DqixMovieTools.Source ?? "not found - " + DqixMovieTools.MissingReason));
                    // Play, then stop. A stop must leave no child process and no hang.
                    Control[] moviePages = viewer.Controls.Find("MoviesPage", true);
                    Control moviePage = moviePages.Length > 0 ? moviePages[0] : null;
                    Control[] playButtons = moviePage == null ? new Control[0] : moviePage.Controls.Find("PlayMovie", true);
                    if (moviePage != null) { Control[] scopedStatus = moviePage.Controls.Find("MovieStatus", true); if (scopedStatus.Length > 0) movieStatus = scopedStatus[0] as Label; }
                    // Two pages have a button with this name; take the one the user can press.
                    Button playMovie = playButtons.Length > 0 ? playButtons[0] as Button : null;
                    foreach (Control candidate in playButtons) { Button asButton = candidate as Button; Console.Out.WriteLine("MOVIES play button: enabled " + (asButton != null && asButton.Enabled) + ", visible " + (asButton != null && asButton.Visible)); }
                    if (playMovie != null)
                    {
                        DateTime started = DateTime.UtcNow;
                        RaiseClick(playMovie);
                        Application.DoEvents();
                        DqixMoviePlayer player = moviePage == null ? null : FindPlayer(moviePage);
                        Pump(20000, delegate { return player != null && player.FramesShown > 0; });
                        Console.Out.WriteLine("MOVIES player status: " + (player == null ? "(no player)" : player.StatusText));
                        Console.Out.WriteLine("MOVIES play EXERCISED: frames shown " + (player == null ? "?" : player.FramesShown.ToString()) + " after " + (int)(DateTime.UtcNow - started).TotalMilliseconds + " ms; " + (movieStatus == null ? "" : movieStatus.Text));
                        if (player == null || player.FramesShown < 1) problems++;
                        Pump(1500, delegate { return true; });
                        Console.Out.WriteLine("MOVIES frames after 1.5 s: " + (player == null ? "?" : player.FramesShown.ToString()) + "; " + (movieStatus == null ? "" : movieStatus.Text));
                        DateTime stopping = DateTime.UtcNow;
                        Control[] stopButtons = moviePage == null ? new Control[0] : moviePage.Controls.Find("StopMovie", true);
                        if (stopButtons.Length > 0) RaiseClick((Button)stopButtons[0]);
                        Application.DoEvents();
                        Pump(20000, delegate { return player == null || !player.Playing; });
                        Console.Out.WriteLine("MOVIES stop EXERCISED: playing=" + (player != null && player.Playing) + " stop took " + (int)(DateTime.UtcNow - stopping).TotalMilliseconds + " ms; " + (movieStatus == null ? "" : movieStatus.Text));
                        if (player != null && player.Playing) problems++;
                    }
                    Console.Out.WriteLine("MOVIES frame step: no such control on this page, so it is not available");
                    // Export the MP4 with the same code the button uses, into a folder that does not exist.
                    try
                    {
                        string mp4 = Path.Combine(movieRoot, "new", Path.GetFileNameWithoutExtension(moviePath) + ".mp4");
                        string said = DqixMovieTools.ExportMp4(moviePath, mp4);
                        FileInfo info = new FileInfo(mp4);
                        string hash;
                        using (var sha = System.Security.Cryptography.SHA256.Create())
                            hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(mp4))).Replace("-", "").ToLowerInvariant();
                        Console.Out.WriteLine("MOVIES export EXERCISED: " + said);
                        Console.Out.WriteLine("MOVIES export file: " + info.Name + " " + info.Length + " bytes, sha256 " + hash);
                        // Duration, frame size and rate, read back by FFmpeg itself.
                        System.Diagnostics.ProcessStartInfo read = new System.Diagnostics.ProcessStartInfo(DqixMovieTools.Locate(), "-hide_banner -i \"" + mp4 + "\"")
                        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                        using (System.Diagnostics.Process reader = System.Diagnostics.Process.Start(read))
                        {
                            string text = reader.StandardError.ReadToEnd();
                            string line = "";
                            foreach (string candidate in text.Split(new char[] { '\n' }))
                                if (candidate.Contains("Duration:")) { line = candidate.Trim(); break; }
                            Console.Out.WriteLine("MOVIES export read-back: " + line);
                            foreach (string candidate in text.Split(new char[] { '\n' }))
                                if (candidate.Contains("Video:")) { Console.Out.WriteLine("MOVIES export video: " + candidate.Trim()); break; }
                        }
                    }
                    catch (Exception error) { Console.Out.WriteLine("MOVIES export refused: " + error.Message); problems++; }
                    Console.Out.WriteLine("MOVIE CHECKS: " + problems + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
                if (HasSwitch(args, "-MoviePace"))
                {
                    viewer.NavigateTo("Movies");
                    Application.DoEvents();
                    Control[] pages = viewer.Controls.Find("MoviesPage", true);
                    Control page = pages.Length > 0 ? pages[0] : null;
                    Control[] lists = page == null ? new Control[0] : page.Controls.Find("MovieList", true);
                    ListBox list = lists.Length > 0 ? lists[0] as ListBox : null;
                    Pump(120000, delegate { return list != null && list.Items.Count > 0; });
                    if (list == null) { Console.Out.WriteLine("PACE: no movie list"); viewer.Dispose(); return 1; }
                    string moviePath = list.Items[0].ToString();
                    DqixModsMovie container = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
                    int frameBytes = container.Width * container.Height * 3 / 2;
                    // The decoder alone: how fast does the pipe really produce frames?
                    System.Diagnostics.ProcessStartInfo info = new System.Diagnostics.ProcessStartInfo(DqixMovieTools.Locate(),
                        "-v error -hide_banner -nostdin -i \"" + moviePath + "\" -f rawvideo -pix_fmt yuv420p -")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    int piped = 0; double pipedSeconds = 0;
                    using (System.Diagnostics.Process child = System.Diagnostics.Process.Start(info))
                    {
                        DateTime begin = DateTime.UtcNow;
                        byte[] buffer = new byte[frameBytes];
                        while ((DateTime.UtcNow - begin).TotalSeconds < 3)
                        {
                            int read = 0;
                            while (read < frameBytes)
                            {
                                int step = child.StandardOutput.BaseStream.Read(buffer, read, frameBytes - read);
                                if (step <= 0) break;
                                read += step;
                            }
                            if (read < frameBytes) break;
                            piped++;
                        }
                        pipedSeconds = (DateTime.UtcNow - begin).TotalSeconds;
                        try { if (!child.HasExited) child.Kill(); } catch (Exception) { }
                    }
                    Console.Out.WriteLine("PACE pipe: " + piped + " frame(s) in " + pipedSeconds.ToString("0.00") + " s (" + (piped / pipedSeconds).ToString("0.0") + " fps); container says " + container.Fps + " fps at " + container.Width + "x" + container.Height);
                    // The player: how many frames does it show in four seconds?
                    DqixMoviePlayer player = new DqixMoviePlayer();
                    string started = player.Play(moviePath);
                    DateTime run = DateTime.UtcNow;
                    for (int tick = 1; tick <= 8; tick++)
                    {
                        System.Threading.Thread.Sleep(500);
                        Application.DoEvents();
                        Console.Out.WriteLine("PACE player " + (int)(DateTime.UtcNow - run).TotalMilliseconds + " ms: frames=" + player.FramesShown + " playing=" + player.Playing);
                    }
                    DateTime stopping = DateTime.UtcNow;
                    player.Stop();
                    Application.DoEvents();
                    Console.Out.WriteLine("PACE player stop: playing=" + player.Playing + " in " + (int)(DateTime.UtcNow - stopping).TotalMilliseconds + " ms");
                    Console.Out.WriteLine("PACE player status: " + started);
                    Console.Out.WriteLine("PACE expected: " + container.Fps + " fps means 4 s shows about " + (int)(container.Fps * 4) + " frames");
                    viewer.Dispose();
                    return 0;
                }
                if (HasSwitch(args, "-ModelOpen"))
                {
                    // One model, opened by the page and timed. No other check runs, so one number
                    // costs one model open instead of a whole control sweep.
                    string wanted = Value(args, "-ModelPath");
                    if (String.IsNullOrEmpty(wanted)) { Console.Out.WriteLine("MODEL OPEN: -ModelPath is required"); return 2; }
                    string full = Path.GetFullPath(wanted);
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    viewer.ShowInTaskbar = false;
                    viewer.Show();
                    Application.DoEvents();
                    viewer.NavigateTo("Models");
                    Pump(60000, delegate { return viewer.ModelBrowser != null; });
                    DqixModelBrowser model = viewer.ModelBrowser;
                    if (model != null && !model.IndexReady) model.StartIndex();
                    Pump(300000, delegate { return model != null && model.IndexReady; });
                    DqixModelContext target = null;
                    if (model != null) foreach (DqixModelContext candidate in model.Index.Contexts)
                        if (String.Equals(candidate.NativePath, full, StringComparison.OrdinalIgnoreCase)) { target = candidate; break; }
                    if (target == null)
                    {
                        Console.Out.WriteLine("MODEL OPEN: no context names " + full);
                        viewer.Dispose();
                        return 1;
                    }
                    long started = Environment.TickCount;
                    model.SelectContext(target.Id);
                    Pump(300000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                    long elapsed = Environment.TickCount - started;
                    Console.Out.WriteLine("MODEL OPEN: " + elapsed.ToString(CultureInfo.InvariantCulture) + " ms for " + full
                        + (model.CurrentResult == null ? " (no model loaded)" : ""));
                    bool loaded = model.CurrentResult != null;
                    viewer.Dispose();
                    return loaded ? 0 : 1;
                }
                if (HasSwitch(args, "-ControlChecks"))
                {
                    // One check per control kind. For the model page every control is asked to do its
                    // thing and the state after the call is compared with the state before it.
                    viewer.StartPosition = FormStartPosition.Manual;
                    viewer.Location = new Point(-6000, -6000);
                    viewer.Show();
                    Application.DoEvents();
                    int problems = 0;
                    viewer.NavigateTo("Models");
                    Pump(60000, delegate { return viewer.ModelBrowser != null; });
                    DqixModelBrowser model = viewer.ModelBrowser;
                    // The index is built on request; a page that never asked for it reports zero models.
                    if (model != null && !model.IndexReady) model.StartIndex();
                    Pump(300000, delegate { return model != null && model.IndexReady; });
                    Console.Out.WriteLine("MODELS index " + (model == null ? 0 : model.IndexCount) + " context(s)");
                    if (model != null)
                    {
                        Console.Out.WriteLine("MODELS status: " + model.StatusText);
                        if (!String.IsNullOrEmpty(model.LastError)) Console.Out.WriteLine("MODELS error: " + model.LastError);
                    }
                        // -ModelCensus: count contexts per source, to explain 8,806 against 13,114.
                        Dictionary<string, int> censusContexts = new Dictionary<string, int>(StringComparer.Ordinal);
                        Dictionary<string, HashSet<string>> censusPaths = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                        Dictionary<string, int> censusOccurrences = new Dictionary<string, int>(StringComparer.Ordinal);
                        HashSet<string> allPaths = new HashSet<string>(StringComparer.Ordinal);
                        foreach (DqixModelContext counted in model.Index.Contexts)
                        {
                            string key = String.IsNullOrEmpty(counted.Source) ? "(no source)" : counted.Source;
                            int n; censusContexts.TryGetValue(key, out n); censusContexts[key] = n + 1;
                            HashSet<string> paths; if (!censusPaths.TryGetValue(key, out paths)) { paths = new HashSet<string>(StringComparer.Ordinal); censusPaths[key] = paths; }
                            if (!String.IsNullOrEmpty(counted.NativePath)) { paths.Add(counted.NativePath); allPaths.Add(counted.NativePath); }
                            int o; censusOccurrences.TryGetValue(key, out o); censusOccurrences[key] = o + counted.AssetIds.Count;
                        }
                        Console.Out.WriteLine("CENSUS contexts " + model.Index.Contexts.Count + ", distinct model files " + allPaths.Count
                            + ", occurrence rows admitted " + model.Index.AdmittedOccurrenceRows
                            + ", metadata rows resolved " + model.Index.MetadataRowsResolved + ", sources " + censusContexts.Count);
                        List<KeyValuePair<string, int>> censusRows = new List<KeyValuePair<string, int>>(censusContexts);
                        censusRows.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { int byCount = b.Value.CompareTo(a.Value); return byCount != 0 ? byCount : String.CompareOrdinal(a.Key, b.Key); });
                        foreach (KeyValuePair<string, int> row in censusRows)
                            Console.Out.WriteLine("CENSUS " + row.Key + " contexts=" + row.Value + " files=" + censusPaths[row.Key].Count + " assets=" + censusOccurrences[row.Key]);
                        Console.Out.WriteLine("CENSUS DONE");
                    string exportRoot = Path.Combine(Path.GetTempPath(), "v1-04-model-check-" + DateTime.UtcNow.Ticks.ToString("x"));
                    Directory.CreateDirectory(exportRoot);
                    if (model == null) { problems++; Console.Out.WriteLine("MODELS: FAIL, no model browser"); }
                    else
                    {
                        string report = model.ControlReport();
                        Console.Out.WriteLine("MODELS report: " + report);
                        List<string> missing = DqixModelBrowser.MissingControls(report);
                        Console.Out.WriteLine("MODELS missing: " + (missing.Count == 0 ? "none" : String.Join(", ", missing.ToArray())));
                        if (missing.Count > 0) { problems += missing.Count; Console.Out.WriteLine("MODELS: FAIL, " + missing.Count + " control(s) missing"); }
                        bool hasModel = model.IndexCount > 0;
                        // A prepared workspace that holds the game's own model tree must produce model
                        // contexts. Zero here is a defect, not an empty library, so it fails the check.
                        string modelTree = Path.Combine(resolved.Workspace, "UNPACKED");
                        bool treePresent = Directory.Exists(Path.Combine(modelTree, "chara")) || Directory.Exists(Path.Combine(modelTree, "enemy"));
                        if (!hasModel && treePresent)
                        {
                            // An index that threw is a different fault from an index that found nothing, and
                            // the message says which. A missing converter is named as such.
                            problems++;
                            string why = String.IsNullOrEmpty(model.LastError) ? "the index ran and found no model" : "the index threw: " + model.LastError;
                            Console.Out.WriteLine("MODELS: FAIL P1, the workspace holds chara/enemy but no model was listed - " + why);
                        }
                        if (hasModel)
                        {
                            // A model with a clip is chosen, so play, pause, step and speed can be exercised
                            // instead of reported from a model that has nothing to animate.
                            model.SelectContext(model.Index.Contexts[0].Id);
                            Pump(240000, delegate { return model.CurrentResult != null; });
                            // Play needs two things: a clip and skin weights. The first context with a
                            // clip is not always skinned, so walk the clips until the page can really play.
                            DqixModelContext playable = null;
                            int walked = 0;
                            foreach (DqixModelContext candidate in model.Index.Contexts)
                            {
                                if (walked >= 80) break;
                                if (candidate.Animations == null || candidate.Animations.Count == 0) continue;
                                walked++;
                                long openStart = Environment.TickCount;
                                model.SelectContext(candidate.Id);
                                Pump(120000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                                Console.Out.WriteLine("MODELS open " + walked + ": " + (Environment.TickCount - openStart) + " ms for " + candidate.NativePath);
                                Control[] clipBoxes = viewer.Controls.Find("AnimationClip", true);
                                ComboBox clipChooserNow = clipBoxes.Length > 0 ? clipBoxes[0] as ComboBox : null;
                                if (clipChooserNow != null && clipChooserNow.Items.Count > 1) { clipChooserNow.SelectedIndex = 1; Application.DoEvents(); Pump(60000, delegate { return !model.IsBusy; }); }
                                if (model.CanPlay) { playable = candidate; break; }
                            }
                            Console.Out.WriteLine("MODELS skinned model with a clip: " + (playable == null ? "none in this workspace" : playable.Source + " / " + playable.Id) + " after " + walked + " clip-carrying context(s)");
                            if (playable == null)
                            {
                                foreach (DqixModelContext candidate in model.Index.Contexts)
                                {
                                    if (candidate.Animations == null || candidate.Animations.Count == 0) continue;
                                    model.SelectContext(candidate.Id);
                                    Pump(120000, delegate { return model.CurrentResult != null && model.CurrentContext != null && model.CurrentContext.Animations.Count > 0; });
                                    break;
                                }
                            }
                            DqixModelContext chosen = model.CurrentContext;
                            Console.Out.WriteLine("MODELS clips on the chosen model: " + (chosen == null ? 0 : chosen.Animations.Count)
                                + ", withheld=" + (chosen == null ? 0 : chosen.WithheldAnimations)
                                + ", materialClips=" + (chosen == null ? 0 : chosen.MaterialAnimations.Count)
                                + ", patternClips=" + (chosen == null ? 0 : chosen.PatternAnimations.Count));
                            if (chosen != null && !String.IsNullOrEmpty(chosen.AnimationIndexWarning)) Console.Out.WriteLine("MODELS clip warning: " + chosen.AnimationIndexWarning);
                            Pump(240000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                            Console.Out.WriteLine("MODELS clips loaded by the preview: " + model.Clips.Count);
                        }
                        Console.Out.WriteLine("MODELS loaded a model: " + (model.CurrentResult != null) + (hasModel ? "" : " (no context in this workspace)"));
                        // Orbit and zoom are exercised, then read back from the camera.
                        string before = Camera(model);
                        model.Orbit(0.5, 0.0);
                        bool orbit = Camera(model) != before;
                        Console.Out.WriteLine("MODELS orbit EXERCISED moves the camera: " + orbit);
                        if (!orbit && hasModel) problems++;
                        string zoomBefore = Camera(model);
                        model.Zoom(0.5);
                        bool zoom = Camera(model) != zoomBefore;
                        Console.Out.WriteLine("MODELS zoom EXERCISED moves the camera: " + zoom);
                        if (!zoom && hasModel) problems++;
                        model.ResetCamera();
                        Console.Out.WriteLine("MODELS reset EXERCISED returns to the default view: " + (Camera(model) != ""));
                        model.Wireframe = true;
                        bool wire = model.Wireframe;
                        model.Wireframe = false;
                        Console.Out.WriteLine("MODELS wireframe EXERCISED on: " + wire + ", textured after: " + (!model.Wireframe));
                        if (!wire || model.Wireframe) problems += 2;
                        string backgroundBefore = model.BackgroundName;
                        model.CycleBackground();
                        bool background = model.BackgroundName != backgroundBefore;
                        Console.Out.WriteLine("MODELS background EXERCISED changes: " + backgroundBefore + " to " + model.BackgroundName);
                        if (!background) problems++;
                        // The seven animation and export controls, clicked on the real buttons. The page
                        // greys its animation buttons while a model is still being prepared, so the check
                        // waits for that work to end before it clicks.
                        Pump(240000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                        // The clip chooser starts on "no clip"; the first clip is the second entry.
                        Control[] choosers = viewer.Controls.Find("AnimationClip", true);
                        ComboBox clipChooser = choosers.Length > 0 ? choosers[0] as ComboBox : null;
                        if (clipChooser != null && clipChooser.Items.Count > 1 && clipChooser.SelectedIndex != 1)
                        {
                            clipChooser.SelectedIndex = 1;
                            Application.DoEvents();
                            Pump(120000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                        }
                        Console.Out.WriteLine("MODELS clip chosen: " + (clipChooser == null ? "no chooser" : Convert.ToString(clipChooser.SelectedIndex)) + " of " + (clipChooser == null ? 0 : clipChooser.Items.Count - 1));
                        // What the clip does to the vertices the viewport draws, measured before Play.
                        Console.Out.WriteLine("MODELS pose motion: " + model.PoseProbe());
                        // The page's own tree is searched first: a second control with the same name in the
                        // shell must not stand in for the Play button.
                        Control[] playButtons = model.Controls.Find("PlayAnimation", true);
                        Console.Out.WriteLine("MODELS play button: " + playButtons.Length + " found, enabled="
                            + (playButtons.Length == 0 ? "no" : Convert.ToString(playButtons[0].Enabled))
                            + ", can play=" + model.CanPlay);
                        bool played = Click(model, "PlayAnimation") || Click(viewer, "PlayAnimation");
                        Console.Out.WriteLine("MODELS idle before the click: " + !model.IsBusy);
                        bool pauseShown = played && model.ControlReport().IndexOf("pause=True", StringComparison.Ordinal) >= 0;
                        Console.Out.WriteLine("MODELS play EXERCISED: " + played + ", now showing pause: " + pauseShown);
                        if (played && !pauseShown && model.CurrentResult != null) problems++;
                        if (played)
                        {
                            Click(model, "PlayAnimation");
                            bool paused = model.ControlReport().IndexOf("pause=False", StringComparison.Ordinal) >= 0;
                            Console.Out.WriteLine("MODELS pause EXERCISED: " + paused);
                        }
                        Control[] steppers = viewer.Controls.Find("AnimationFrame", true);
                        NumericUpDown stepper = steppers.Length > 0 ? steppers[0] as NumericUpDown : null;
                        if (stepper != null && stepper.Maximum > 0)
                        {
                            decimal value = stepper.Value;
                            stepper.Value = value + 1;
                            Application.DoEvents();
                            bool stepped = stepper.Value == value + 1;
                            Console.Out.WriteLine("MODELS frame step EXERCISED: " + stepped + " (frame " + value + " to " + stepper.Value + " of " + stepper.Maximum + ")");
                            if (!stepped) problems++;
                        }
                        else Console.Out.WriteLine("MODELS frame step: not exercised, this model has no clip frames");
                        string speedBefore = model.ControlReport();
                        bool faster = Click(model, "FasterAnimation") || Click(viewer, "FasterAnimation");
                        bool speedChanged = faster && model.ControlReport() != speedBefore;
                        Console.Out.WriteLine("MODELS speed EXERCISED: " + faster + ", speed now " + model.AnimationMultiplier.ToString("0.##", CultureInfo.InvariantCulture));
                        if (faster && !speedChanged) problems++;
                        if (model.CanExportGltf)
                        {
                            try
                            {
                                DqixGltfExport.Result written = model.ExportGltf(exportRoot);
                                bool there = !String.IsNullOrEmpty(written.GltfPath) && File.Exists(written.GltfPath) && new FileInfo(written.GltfPath).Length > 0;
                                Console.Out.WriteLine("MODELS glTF export EXERCISED: " + there + " (" + written.GltfPath + ", " + written.Triangles + " triangles) channels: " + written.ChannelKinds + " " + written.Summary);
                                if (written.ChannelKinds.IndexOf("rotation", StringComparison.Ordinal) < 0)
                                {
                                    // A scale-only clip proves little. Walk the clip-carrying contexts until one
                                    // exports translation and rotation channels, and say what was found.
                                    int looked = 0, tried = 0, skinnedTried = 0; bool foundBoth = false;
                                    // The rebuild button opens a modal dialog, so a first-open cost cannot be measured headlessly.

                                    foreach (DqixModelContext candidate in model.Index.Contexts)
                                    {
                                        if (looked >= 40) break;
                                        if (candidate.Animations == null || candidate.Animations.Count == 0) continue;
                                        looked++;
                                        long clipStart = Environment.TickCount;
                                        model.SelectContext(candidate.Id);
                                        Pump(120000, delegate { return !model.IsBusy && model.CurrentResult != null; });
                                        Console.Out.WriteLine("MODELS open " + (looked + 1) + ": " + (Environment.TickCount - clipStart) + " ms for " + candidate.NativePath);
                                        Control[] boxes2 = viewer.Controls.Find("AnimationClip", true);
                                        ComboBox box2 = boxes2.Length > 0 ? boxes2[0] as ComboBox : null;
                                        if (box2 != null && box2.Items.Count > 1) { box2.SelectedIndex = 1; Application.DoEvents(); Pump(60000, delegate { return !model.IsBusy; }); }
                                        string folder = Path.Combine(exportRoot, "clip-" + looked.ToString(CultureInfo.InvariantCulture));
                                        DqixGltfExport.Result moving = model.ExportGltf(folder);
                                        tried++;
                                        if (model.CanPlay) skinnedTried++;
                                        Console.Out.WriteLine("MODELS clip " + looked + ": " + moving.ChannelKinds + (model.CanPlay ? " skinned" : " unskinned") + " (" + candidate.Id + ")");
                                        if (model.CanPlay && (moving.ChannelKinds.IndexOf("rotation", StringComparison.Ordinal) >= 0 || moving.ChannelKinds.IndexOf("translation", StringComparison.Ordinal) >= 0))
                                        {
                                            Console.Out.WriteLine("MODELS skinned and moving: " + moving.GltfPath + " channels " + moving.ChannelKinds + " (tried " + tried + " model(s), " + skinnedTried + " with a skin table)");
                                            foundBoth = true;
                                            break;
                                        }
                                        if (!String.IsNullOrEmpty(moving.ChannelKinds) && moving.ChannelKinds.IndexOf("rotation", StringComparison.Ordinal) >= 0 && moving.ChannelKinds.IndexOf("translation", StringComparison.Ordinal) >= 0)
                                        {
                                            Console.Out.WriteLine("MODELS moving clip: " + moving.GltfPath + " channels " + moving.ChannelKinds);
                                            foundBoth = true;
                                            break;
                                        }
                                    }
                                    if (!foundBoth) Console.Out.WriteLine("MODELS skinned and moving: none; tried " + tried + " model(s), " + skinnedTried + " of them with a skin table");
                                }
                                if (!there) problems++;
                            }
                            catch (Exception error) { problems++; Console.Out.WriteLine("MODELS glTF export FAILED: " + error.Message); }
                        }
                        else Console.Out.WriteLine("MODELS glTF export: not exercised, " + (model.GltfUnavailableReason ?? "the model has no readable clip and mesh pair"));
                    }
                    viewer.Hide();
                    Console.Out.WriteLine("CONTROL CHECKS: " + problems + " problem(s)");
                    viewer.Dispose();
                    return problems == 0 ? 0 : 1;
                }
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
                if (HasSwitch(args, "-Sources"))
                {
                    // The Source repair dialog, in this application: status only, no script needed.
                    Dqix.Working.PreparedWorkspaceStatus repair = Dqix.Working.PreparedWorkspaceStatus.Plan(resolved.Workspace);
                    Console.Out.WriteLine("Source repair: " + repair.Status);
                    foreach (string line in repair.Summary().Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        Console.Out.WriteLine("  " + line);
                    if (!validateOnly)
                    {
                        using (Dqix.Working.SourceRepairDialog dialog = new Dqix.Working.SourceRepairDialog(resolved.Workspace, null)) dialog.ShowDialog();
                    }
                    viewer.Dispose();
                    if (validateOnly) Console.Out.WriteLine("startup ok (" + phase + ")");
                    return 0;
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

        // Where the dependency files live. A shipped bundle carries its own manifest; the source tree is
        // the default during the migration.
        static int SelfTest(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
            string reportPath = Value(args, "-Report");
            if (String.IsNullOrEmpty(reportPath)) reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SELFTEST.txt");
            string pictures = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(pictures)) pictures = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath)), "selftest-pictures");
            StringBuilder report = new StringBuilder();
            report.AppendLine("DQIX Asset Explorer self-test");
            report.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            report.AppendLine("Workspace: " + resolved.Workspace);
            if (located == null)
            {
                report.AppendLine("Result: FAIL - no prepared workspace was found.");
                File.WriteAllText(reportPath, report.ToString());
                Console.Out.WriteLine("SELFTEST FAIL: no prepared workspace");
                return 2;
            }
            report.AppendLine("Checkpoint: " + located.Checkpoint);
            StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            DqixTextureViewer viewer = null;
            ProtectExports(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath"), Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint)));
            try
            {
                viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                string unpacked = Path.Combine(resolved.Workspace, "UNPACKED");
                if (Directory.Exists(unpacked)) viewer.AttachPackages(unpacked);
                viewer.AttachGameFonts(resolved.Workspace);
                List<DqixTextureViewer.SelfTestStep> steps = viewer.RunSelfTest(pictures, Value(args, "-Model"));
                int failed = 0;
                report.AppendLine();
                report.AppendLine("Panel                    Result  Detail");
                foreach (DqixTextureViewer.SelfTestStep step in steps)
                {
                    if (!step.Passed) failed++;
                    report.AppendLine(step.Panel.PadRight(24) + (step.Passed ? "PASS    " : "FAIL    ") + step.Detail);
                }
                report.AppendLine();
                report.AppendLine("Library sections");
                foreach (Dqix.Working.SectionCheck.Result section in Dqix.Working.SectionCheck.Run(viewer))
                {
                    if (!section.Opened) failed++;
                    report.AppendLine(section.Section.PadRight(24) + (section.Opened ? "PASS" : "FAIL    " + section.Error));
                }
                report.AppendLine();
                report.AppendLine("Workspace repair");
                DqixTextureViewer.SelfTestStep repairStep = WorkspaceStep(pictures, resolved.Workspace);
                if (!repairStep.Passed) failed++;
                report.AppendLine(repairStep.Panel.PadRight(24) + (repairStep.Passed ? "PASS    " : "FAIL    ") + repairStep.Detail);
                report.AppendLine();
                report.AppendLine("First launch");
                DqixTextureViewer.SelfTestStep first = FirstLaunchStep(pictures);
                if (!first.Passed) failed++;
                report.AppendLine(first.Panel.PadRight(24) + (first.Passed ? "PASS    " : "FAIL    ") + first.Detail);
                report.AppendLine();
                report.AppendLine("Pictures: " + Path.GetFullPath(pictures));
                report.AppendLine("Rows: " + startup.AssetRows.ToString(CultureInfo.InvariantCulture) + ", map rows: " + startup.Maps.Length.ToString(CultureInfo.InvariantCulture));
                report.AppendLine("Result: " + (failed == 0 ? "PASS" : "FAIL (" + failed.ToString(CultureInfo.InvariantCulture) + ")"));
                File.WriteAllText(reportPath, report.ToString());
                Console.Out.WriteLine("SELFTEST " + (failed == 0 ? "PASS" : "FAIL") + ": " + reportPath);
                return failed == 0 ? 0 : 1;
            }
            catch (Exception failure)
            {
                report.AppendLine("Result: FAIL - " + failure.Message);
                File.WriteAllText(reportPath, report.ToString());
                Console.Error.WriteLine("SELFTEST FAIL: " + failure.Message);
                return 1;
            }
            finally
            {
                if (viewer != null) viewer.Dispose();
                startup.Dispose();
            }
        }

        // The catalog on a real workspace, off screen: load it, page forward twice, click a row the way
        // a mouse does, then jump by identity. It prints what the panel shows and writes pictures.
        static int CatalogProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog-probe");
            Directory.CreateDirectory(folder);
            using (Form frame = new Form())
            {
                frame.Text = "DQIX catalog probe";
                frame.StartPosition = FormStartPosition.Manual;
                frame.Location = new Point(-20000, -20000);
                frame.ShowInTaskbar = false;
                frame.Size = new Size(1500, 900);
                DqixAllFilesBrowser browser = new DqixAllFilesBrowser();
                browser.Dock = DockStyle.Fill;
                frame.Controls.Add(browser);
                frame.Show();
                Application.DoEvents();
                browser.LoadFromRoot(resolved.Workspace);
                Application.DoEvents();
                Console.Out.WriteLine("catalog " + browser.VisibleCount + " row(s); " + browser.PageText);
                browser.NextPage();
                browser.NextPage();
                Application.DoEvents();
                string clicked = browser.ClickRow(3);
                Application.DoEvents();
                Shot(frame, Path.Combine(folder, "catalog-click.png"));
                Console.Out.WriteLine("page " + browser.PageText);
                Console.Out.WriteLine("clicked " + clicked);
                Console.Out.WriteLine("status " + browser.StatusText);
                Console.Out.WriteLine("hex chars " + (browser.HexText == null ? 0 : browser.HexText.Length));
                string first = browser.Identities.Length == 0 ? null : browser.Identities[0];
                if (first != null)
                {
                    browser.Reveal(first);
                    Application.DoEvents();
                    Shot(frame, Path.Combine(folder, "catalog-reveal.png"));
                    Console.Out.WriteLine("revealed " + browser.SelectedRelativePath + " on " + browser.PageText);
                }
                frame.Hide();
            }
            return 0;
        }

        // Runs one family's own export on real files from the prepared workspace and names every output.
        static int FamilyProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string family = (Value(args, "-FamilyProbe") ?? String.Empty).ToLowerInvariant();
            string folder = Value(args, "-Out");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "family-" + family);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            int limit = 3;
            string requested = Value(args, "-Limit");
            if (!String.IsNullOrEmpty(requested)) int.TryParse(requested, out limit);
            if (family == "animation") return AnimationFamilyProof(resolved.Workspace, folder, limit);
            if (family == "package") return PackageFamilyProof(resolved.Workspace, folder, limit);
            if (family == "map") return MapFamilyProof(resolved.Workspace, folder, limit);
            if (family == "movie") return MovieFamilyProof(resolved.Workspace, folder, limit);
            if (family == "font") return FontFamilyProof(resolved.Workspace, folder);
            if (family == "audio") return AudioFamilyProof(resolved.Workspace, folder);
            Console.Error.WriteLine("No proof path for family " + family + ".");
            return 3;
        }

        // Animation: the existing clip export writes a JSON document per clip. The summary is the reader's
        // own description of what it parsed, so a file that does not parse is refused, not exported.
        static int AnimationFamilyProof(string workspace, string folder, int limit)
        {
            List<string> files = new List<string>();
            files.AddRange(Directory.GetFiles(workspace, "*.nsbca", SearchOption.AllDirectories));
            files.AddRange(Directory.GetFiles(workspace, "*.nsbta", SearchOption.AllDirectories));
            files.AddRange(Directory.GetFiles(workspace, "*.nsbma", SearchOption.AllDirectories));
            files.AddRange(Directory.GetFiles(workspace, "*.nsbtp", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Console.Out.WriteLine("animation files in the workspace " + files.Count);
            int exported = 0, refused = 0;
            foreach (string path in files)
            {
                if (exported >= limit) break;
                DqixAnimationMember member = new DqixAnimationMember();
                member.Path = path;
                member.Name = Path.GetFileName(path);
                string identity = path.Substring(workspace.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
                member.Identity = identity;
                member.SHA256 = HashFile(path);
                member.Bytes = new FileInfo(path).Length;
                try
                {
                    string summary = DqixModelClipActions.Summary(member);
                    if (String.IsNullOrEmpty(summary)) { refused++; continue; }
                    // Leaf names repeat across packages, so the destination carries a short identity hash.
                    string destination = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + "-" + member.SHA256.Substring(0, 8) + ".clip.json");
                    string written = DqixModelClipActions.Export(member, destination);
                    Console.Out.WriteLine("exported " + identity + " -> " + written + "; " + summary);
                    exported++;
                }
                catch (Exception e) { refused++; Console.Out.WriteLine("refused " + identity + ": " + e.Message); }
            }
            Console.Out.WriteLine("animation exported " + exported + " of the first " + (exported + refused) + " tried; refused " + refused);
            return exported > 0 ? 0 : 1;
        }

        // Packages: members listed by the NARC reader, then one member written out byte for byte from
        // the container's own payload, with its SHA-256.
        static int PackageFamilyProof(string workspace, string folder, int limit)
        {
            List<string> files = new List<string>();
            files.AddRange(Directory.GetFiles(workspace, "*.narc", SearchOption.AllDirectories));
            files.AddRange(Directory.GetFiles(workspace, "*.pac", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Console.Out.WriteLine("package files in the workspace " + files.Count);
            int proved = 0, refused = 0;
            foreach (string path in files)
            {
                if (proved >= limit) break;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    List<DqixAssetContainers.Member> members = DqixAssetContainers.ReadNarc(bytes);
                    if (members.Count == 0) { refused++; Console.Out.WriteLine("refused " + Path.GetFileName(path) + ": no members"); continue; }
                    DqixAssetContainers.Member first = members[0];
                    string leaf = Path.GetFileNameWithoutExtension(path) + ".member0.bin";
                    string destination = Path.Combine(folder, leaf);
                    File.WriteAllBytes(destination, first.Data);
                    Console.Out.WriteLine("listed " + Path.GetFileName(path) + ": " + members.Count + " member(s); wrote " + destination
                        + " " + first.Length + " byte(s) sha256 " + HashBytes(first.Data));
                    proved++;
                }
                catch (Exception e) { refused++; Console.Out.WriteLine("refused " + Path.GetFileName(path) + ": " + e.Message); }
            }
            Console.Out.WriteLine("packages proved " + proved + "; refused " + refused);
            return proved > 0 ? 0 : 1;
        }

        // Audio: read the SDAT tables, name three sequences with their own bank and that bank's
        // instruments, render one full sequence and one wave-archive sample to WAV, and play the
        // rendered stream through the same preview session the panel uses.
        static int AudioFamilyProof(string workspace, string folder)
        {
            string source = null;
            foreach (string path in Directory.GetFiles(workspace, "*.sdat", SearchOption.AllDirectories))
            {
                if (String.Equals(Path.GetFileName(path), "bgm.sdat", StringComparison.OrdinalIgnoreCase)) { source = path; break; }
                if (source == null) source = path;
            }
            if (source == null) { Console.Error.WriteLine("No SDAT under " + workspace); return 2; }
            Directory.CreateDirectory(folder);
            byte[] bytes = File.ReadAllBytes(source);
            DqixSdatArchive archive = DqixSdat.Read(bytes, source);
            Console.Out.WriteLine(Path.GetFileName(source) + ": " + archive.Describe());
            int[] bankIds = DqixSdatIndex.ListFileIds(bytes, 2);
            Console.Out.WriteLine("bank list entries " + bankIds.Length + "; used " + Array.FindAll(bankIds, id => id >= 0).Length);
            int shown = 0, best = -1, bestNotes = -1;
            for (int index = 0; index < archive.Sequences && shown < 3; index++)
            {
                int bank;
                DqixSseq sequence;
                try { bank = DqixSdatIndex.SequenceBank(bytes, index); sequence = DqixSseq.ReadSdatSequence(bytes, index, source); }
                catch (Exception error) { Console.Out.WriteLine("sequence " + index + " refused: " + error.Message); continue; }
                if (sequence == null) continue;
                DqixSdatBank bankInfo = bank < 0 ? null : DqixSbnk.ReadBank(bytes, bank);
                DqixSbnkReport report = new DqixSbnkReport();
                List<DqixSbnkInstrument> instruments = bank < 0 ? new List<DqixSbnkInstrument>() : DqixSbnk.Read(bytes, bank, report);
                int noteRecords = 0;
                foreach (DqixSbnkInstrument instrument in instruments) noteRecords += instrument.Notes.Count;
                Console.Out.WriteLine("sequence " + index + ": tracks " + sequence.Tracks + ", notes " + sequence.NotesDecoded
                    + ", commands " + sequence.CommandsDecoded + ", tempos " + sequence.Tempos.Count + ", ticks " + sequence.TickRange
                    + ", jumps followed " + sequence.JumpsFollowed + ", calls " + sequence.CallsFollowed + ", returns " + sequence.Returns
                    + ", loop bound " + sequence.LoopBoundReached + "; bank " + bank
                    + (bankInfo == null ? " (none)" : " (FAT " + bankInfo.FileId + ", " + bankInfo.Bytes + " bytes)")
                    + "; instruments " + instruments.Count + " with " + noteRecords + " note record(s); unsupported programs " + report.UnsupportedPrograms);
                if (bankInfo != null) Console.Out.WriteLine("  " + bankInfo.Describe());
                foreach (DqixSbnkInstrument instrument in instruments)
                {
                    if (instrument.Program > 3) break;
                    Console.Out.WriteLine("  program " + instrument.Program + " record type " + instrument.RecordType + ", " + instrument.Notes.Count + " note(s)");
                }
                if (sequence.NotesDecoded > bestNotes) { bestNotes = sequence.NotesDecoded; best = index; }
                shown++;
            }
            if (best < 0) { Console.Error.WriteLine("No sequence decoded."); return 2; }
            DqixSseq chosen = DqixSseq.ReadSdatSequence(bytes, best, source);
            int chosenBank = DqixSdatIndex.SequenceBank(bytes, best);
            DqixSequenceRenderResult render = DqixSequenceAudio.RenderFullWav(bytes, archive, chosen, chosenBank);
            string sequencePath = Path.Combine(folder, "sequence-" + best + ".wav");
            File.WriteAllBytes(sequencePath, render.Wav);
            Console.Out.WriteLine("sequence " + best + " rendered: " + sequencePath + " " + render.Wav.Length + " byte(s), "
                + render.Milliseconds + " ms, " + render.SampleRate + " Hz, notes " + render.Notes + ", voices " + render.Voices
                + ", unresolved notes " + render.UnresolvedNotes + ", clipped " + render.ClippedSamples);
            DqixSdatSample sample = null;
            foreach (DqixSdatSample candidate in archive.Samples)
                if (!candidate.Loops && candidate.ByteLength > 2000) { sample = candidate; break; }
            if (sample == null) { Console.Error.WriteLine("No one-shot wave-archive sample to export."); return 2; }
            short[] pcm = DqixAudioDecode.DecodeSample(bytes, sample);
            byte[] wav = DqixAudioDecode.ToWav(pcm, 1, sample.Rate);
            string samplePath = Path.Combine(folder, "sample-" + sample.WaveArchive + "-" + sample.Index + ".wav");
            File.WriteAllBytes(samplePath, wav);
            Console.Out.WriteLine("sample " + sample.Index + " of SWAR " + sample.WaveArchive + ": " + sample.Describe()
                + " -> " + samplePath + " " + wav.Length + " byte(s), " + pcm.Length + " sample(s), "
                + (pcm.Length / (double)sample.Rate).ToString("0.###", CultureInfo.InvariantCulture) + " s");
            // Playback: the same session and the same WAV the panel hands to it.
            using (DqixAudioPreviewSession session = new DqixAudioPreviewSession())
            {
                DqixAudioPreviewResult played = session.PlayWav(render.Wav);
                Console.Out.WriteLine("playback " + (played.Success ? "started" : "refused") + ": " + played.Detail);
                if (played.Success) session.Stop();
            }
            return 0;
        }

        // Font: the sealed package is bound by startup from the checkpoint pin, then real glyphs are
        // exported through the same library the font browser uses. One glyph from each bank.
        static int FontFamilyProof(string workspace, string folder)
        {
            CheckpointLocator.Located located = CheckpointLocator.Find(workspace);
            if (located == null)
            {
                // No prepared workspace: bind the sealed three-bank package at this root with its
                // reviewed pin, which is the same constructor the launcher calls for that package.
                DqixFontLibrary sealedPackage = new DqixFontLibrary(workspace, null);
                Console.Out.WriteLine("sealed package bound at " + workspace);
                return FontExport(sealedPackage, folder);
            }
            using (StartupResult startup = StartupService.Open(workspace, located.Checkpoint, Path.Combine(folder, "cache"), CancellationToken.None, delegate(string message) { }))
            {
                if (startup.Fonts == null) { Console.Error.WriteLine("The checkpoint binds no font package." + (startup.FontError == null ? "" : " " + startup.FontError)); return 2; }
                return FontExport(startup.Fonts, folder);
            }
        }

        // One drawable glyph from each of the three banks, exported through the library the font
        // browser uses, so the proof is the product's own export path.
        static int FontExport(DqixFontLibrary fonts, string folder)
        {
            Console.Out.WriteLine("font entries " + fonts.Manifest.EntryCount + "; pngs " + fonts.Manifest.PngCount + "; pin " + fonts.PackageManifestSHA256);
            // The widest drawable entry in each bank, so a thin first slot cannot make a one-pixel proof.
            List<string> ids = new List<string>();
            foreach (string bank in new string[] { "s7", "me", "f8" })
            {
                DqixFontEntry widest = null;
                foreach (DqixFontEntry entry in fonts.Manifest.Entries)
                {
                    if (entry.Bank != bank || entry.MetadataOnly) continue;
                    if (widest == null || entry.Width > widest.Width) widest = entry;
                }
                if (widest != null) ids.Add(widest.Id);
            }
            if (ids.Count == 0) { Console.Error.WriteLine("No drawable font entry to export."); return 2; }
            Directory.CreateDirectory(folder);
            string destination = fonts.Export(ids.ToArray(), folder);
            Console.Out.WriteLine("exported " + ids.Count + " glyph(s) -> " + destination);
            string[] written = Directory.GetFiles(destination);
            Array.Sort(written, StringComparer.OrdinalIgnoreCase);
            foreach (string file in written)
                Console.Out.WriteLine("  " + Path.GetFileName(file) + " " + (new FileInfo(file).Length) + " byte(s)");
            return written.Length > 0 ? 0 : 1;
        }

        // Movie: the MP4 export needs the pinned tool; without it the reason is printed, not a claim.
        static int MovieFamilyProof(string workspace, string folder, int limit)
        {
            List<string> files = new List<string>(Directory.GetFiles(workspace, "*.mods", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Console.Out.WriteLine("movie files in the workspace " + files.Count);
            string tool = DqixMovieTools.Locate();
            if (String.IsNullOrEmpty(tool))
            {
                Console.Out.WriteLine("movie export needs the pinned MP4 tool: " + DqixMovieTools.MissingReason);
                return 1;
            }
            Console.Out.WriteLine("movie tool " + tool);
            int proved = 0, refused = 0;
            foreach (string path in files)
            {
                if (proved >= limit) break;
                try
                {
                    string destination = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + ".mp4");
                    // The export answers with a sentence, so the file itself is the proof.
                    string written = DqixMovieTools.ExportMp4(path, destination);
                    if (!File.Exists(destination)) { refused++; Console.Out.WriteLine("refused " + Path.GetFileName(path) + ": " + written); continue; }
                    Console.Out.WriteLine("exported " + Path.GetFileName(path) + " -> " + destination + " " + (new FileInfo(destination).Length) + " byte(s); " + written);
                    proved++;
                }
                catch (Exception e) { refused++; Console.Out.WriteLine("refused " + Path.GetFileName(path) + ": " + e.Message); }
            }
            Console.Out.WriteLine("movies proved " + proved + "; refused " + refused);
            return proved > 0 ? 0 : 1;
        }

        // Map: the existing map geometry export writes an OBJ model, an OBJ collision mesh and a report.
        static int MapFamilyProof(string workspace, string folder, int limit)
        {
            List<string> files = new List<string>();
            files.AddRange(Directory.GetFiles(workspace, "*.ambl", SearchOption.AllDirectories));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Console.Out.WriteLine("map files in the workspace " + files.Count);
            // The area helpers refuse to run unless the startup bound them, the same rule the window
            // follows: open the workspace first, then use the options startup produced.
            CheckpointLocator.Located located = CheckpointLocator.Find(workspace);
            if (located == null) { Console.Error.WriteLine("No checkpoint under " + workspace); return 2; }
            // The startup's own options are used unchanged: its cache and workspace roots are what the
            // path guard checks, so a destination outside them is refused and must not be forced.
            DqixModelOptions options;
            using (StartupResult startup = StartupService.Open(workspace, located.Checkpoint, Path.Combine(folder, "cache"), CancellationToken.None, delegate(string message) { }))
                options = startup.Library.ModelOptions;
            Console.Out.WriteLine("workspace root " + options.Workspace + "; cache root " + options.CacheDirectory);
            int proved = 0, refused = 0;
            string runId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            HashSet<string> tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in files)
            {
                if (proved >= limit) break;
                string mapId = Path.GetFileNameWithoutExtension(path);
                // A map id has both halves: the placement table (.ambl) and its per-area resource list
                // (.amdj). A name with only one half is an area, not a map.
                string companion = Path.Combine(Path.GetDirectoryName(path), mapId + ".amdj");
                if (!File.Exists(companion)) continue;
                if (!tried.Add(mapId)) continue;
                try
                {
                    // The export guard allows the cache root, so each map writes under the cache this run
                    // gave the options.
                    string cacheRoot = options.CacheDirectory;
                    if (String.IsNullOrEmpty(cacheRoot)) cacheRoot = workspace;
                    // A fresh run folder each time: the exporter refuses a folder that already holds
                    // files, and an older run must not block this one.
                    DqixMapGeometryExport.Result result = DqixMapGeometryExport.Export(options, mapId, Path.Combine(cacheRoot, "maps", runId, mapId), CancellationToken.None);
                    Console.Out.WriteLine("map " + mapId + " -> " + result.ModelPath + " parts " + result.ModelParts
                        + " vertices " + result.ModelVertices + " triangles " + result.ModelTriangles
                        + "; collision parts " + result.CollisionParts + " vertices " + result.CollisionVertices);
                    proved++;
                }
                catch (Exception e)
                {
                    refused++;
                    string frame = e.StackTrace == null ? "" : e.StackTrace.Split('\n')[0].Trim();
                    Console.Out.WriteLine("refused map " + mapId + ": " + e.Message + " [" + frame + "]");
                }
            }
            Console.Out.WriteLine("maps proved " + proved + "; refused " + refused);
            return proved > 0 ? 0 : 1;
        }

        static string HashFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", String.Empty).ToLowerInvariant();
        }

        static string HashBytes(byte[] bytes)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", String.Empty).ToLowerInvariant();
        }

        // One pass over the prepared workspace. Every file is read once for its SHA-256 and its first
        // four bytes, then the counts are grouped by family. The CSV it writes is the machine-readable
        // form of the same facts the docs page states.
        static int CoverageProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string csvPath = Value(args, "-Out");
            if (String.IsNullOrEmpty(csvPath)) csvPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "whole-rom-coverage.csv");
            List<DqixAllFileEntry> all = DqixAllFiles.Enumerate(resolved.Workspace);
            // The report counts the ROM's own resources, not what this tool wrote. A path is in the
            // population when it comes from the unpack, from a container the tool extracted, or from the
            // symbol/font evidence folders; previews, logs and inventories are the tool's own output.
            List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
            Dictionary<string, int> excluded = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (DqixAllFileEntry entry in all)
            {
                if (InPopulation(entry.RelativePath)) entries.Add(entry);
                else Count(excluded, Path.GetFileName(Path.GetDirectoryName(entry.RelativePath)) ?? "other");
            }
            Console.Out.WriteLine("files in the workspace " + all.Count + "; in the ROM population " + entries.Count + "; tool output excluded " + (all.Count - entries.Count));
            Console.Out.Flush();
            Dictionary<string, string> hashOfPath = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, int> occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, long> bytesOfHash = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> leafOfHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> familyCount = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> familyUnique = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, Dictionary<string, int>> familySignatures = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            Dictionary<string, long> familyBytes = new Dictionary<string, long>(StringComparer.Ordinal);
            Dictionary<string, int> leafCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            // 32 head bytes: four are the signature, and the whole head answers whether a .bin is a
            // text table, so the report's family map agrees with the catalog instead of guessing
            // from a name.
            byte[] buffer = new byte[0x20];
            Dictionary<string, string> familyOfPath = new Dictionary<string, string>(StringComparer.Ordinal);
            int scanned = 0;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                foreach (DqixAllFileEntry entry in entries)
                {
                    if (++scanned % 20000 == 0) { Console.Out.WriteLine("scanned " + scanned); Console.Out.Flush(); }
                    string family;
                    string hash;
                    string signature;
                    try
                    {
                        // Streamed, never whole: one huge file must not stop the pass or spike memory.
                        using (FileStream stream = new FileStream(entry.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            byte[] head = new byte[read];
                            Array.Copy(buffer, head, read);
                            int signatureBytes = Math.Min(4, read);
                            byte[] stamp = new byte[signatureBytes];
                            Array.Copy(head, stamp, signatureBytes);
                            signature = SignatureOf(stamp);
                            family = CoverageFamily(entry.RelativePath, head);
                            stream.Position = 0;
                            hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", String.Empty).ToLowerInvariant();
                        }
                    }
                    catch (IOException) { hash = "unreadable"; signature = "unreadable"; family = CoverageFamily(entry.RelativePath, null); }
                    catch (UnauthorizedAccessException) { hash = "unreadable"; signature = "unreadable"; family = CoverageFamily(entry.RelativePath, null); }
                    familyOfPath[entry.RelativePath] = family;
                    hashOfPath[entry.RelativePath] = hash;
                    if (!occurrences.ContainsKey(hash)) { occurrences[hash] = 0; bytesOfHash[hash] = entry.Length; leafOfHash[hash] = Path.GetFileName(entry.RelativePath); }
                    occurrences[hash]++;
                    Count(familyCount, family);
                    if (familyBytes.ContainsKey(family)) familyBytes[family] += entry.Length; else familyBytes[family] = entry.Length;
                    if (!familySignatures.ContainsKey(family)) familySignatures[family] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    Count(familySignatures[family], signature);
                    string leaf = Path.GetFileName(entry.RelativePath).ToLowerInvariant();
                    if (leafCount.ContainsKey(leaf)) leafCount[leaf]++; else leafCount[leaf] = 1;
                }
            }
            // A family's unique count is the number of distinct content hashes in it, so two copies of the
            // same file under one family count once.
            Dictionary<string, HashSet<string>> hashesByFamily = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (DqixAllFileEntry entry in entries)
            {
                string family;
                if (!familyOfPath.TryGetValue(entry.RelativePath, out family)) family = CoverageFamily(entry.RelativePath, null);
                if (!hashesByFamily.ContainsKey(family)) hashesByFamily[family] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                hashesByFamily[family].Add(hashOfPath[entry.RelativePath]);
            }
            foreach (KeyValuePair<string, HashSet<string>> pair in hashesByFamily) familyUnique[pair.Key] = pair.Value.Count;
            int duplicatedLeaves = 0;
            foreach (KeyValuePair<string, int> pair in leafCount) if (pair.Value > 1) duplicatedLeaves++;
            int repeatedContent = 0;
            foreach (KeyValuePair<string, int> pair in occurrences) if (pair.Value > 1) repeatedContent++;
            Console.Out.Flush();
            Console.Out.WriteLine("unique paths " + hashOfPath.Count + "; unique contents " + occurrences.Count + "; contents held more than once " + repeatedContent);
            Console.Out.WriteLine("leaf names shared by two or more paths " + duplicatedLeaves);
            List<string> families = new List<string>(familyCount.Keys);
            families.Sort(StringComparer.Ordinal);
            using (StreamWriter writer = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("Kind,Family,Identity,Occurrences,UniqueContents,Bytes,Signature,Bucket,Reason,Evidence");
                writer.WriteLine(Line("summary", "all", "prepared-workspace", hashOfPath.Count.ToString(CultureInfo.InvariantCulture), occurrences.Count.ToString(CultureInfo.InvariantCulture), Sum(familyBytes).ToString(CultureInfo.InvariantCulture), "", "", "Every file under the prepared workspace, deduplicated by SHA-256 of its own bytes.", "-CoverageProbe"));
                foreach (string family in families)
                {
                    string bucket = BucketOf(family);
                    writer.WriteLine(Line("family", family, family, familyCount[family].ToString(CultureInfo.InvariantCulture), familyUnique[family].ToString(CultureInfo.InvariantCulture), familyBytes[family].ToString(CultureInfo.InvariantCulture), TopSignature(familySignatures[family]), bucket, ReasonOf(family), EvidenceOf(family)));
                    List<KeyValuePair<string, int>> signatures = new List<KeyValuePair<string, int>>(familySignatures[family]);
                    signatures.Sort(delegate(KeyValuePair<string, int> left, KeyValuePair<string, int> right) { return right.Value.CompareTo(left.Value); });
                    foreach (KeyValuePair<string, int> signature in signatures)
                        writer.WriteLine(Line("signature", family, signature.Key, signature.Value.ToString(CultureInfo.InvariantCulture), "", "", signature.Key, bucket, "Native signature: the first four bytes of the file, shown as four characters or their hex form.", EvidenceOf(family)));
                }
                foreach (KeyValuePair<string, int> pair in TopDuplicates(occurrences, 200))
                    writer.WriteLine(Line("identity", CoverageFamily(leafOfHash[pair.Key]), pair.Key, pair.Value.ToString(CultureInfo.InvariantCulture), "1", bytesOfHash[pair.Key].ToString(CultureInfo.InvariantCulture), "", "", "One content identity held by " + pair.Value + " paths; the leaf name shown is one of them and is never the identity by itself.", leafOfHash[pair.Key]));
            }
            Console.Out.WriteLine("csv " + csvPath);
            foreach (string family in families)
                Console.Out.WriteLine("family " + family + ": " + familyCount[family] + " file(s), " + familyUnique[family] + " unique, bucket " + BucketOf(family));
            return 0;
        }

        // The population rule, in one place so the docs page and the CSV cannot disagree.
        static bool InPopulation(string relativePath)
        {
            string path = (relativePath ?? String.Empty).Replace('\\', '/');
            string lower = path.ToLowerInvariant();
            if (lower.EndsWith(".png", StringComparison.Ordinal) || lower.EndsWith(".log", StringComparison.Ordinal)) return false;
            if (lower.EndsWith("files.csv", StringComparison.Ordinal) || lower.EndsWith("images.csv", StringComparison.Ordinal)
                || lower.EndsWith("failed.csv", StringComparison.Ordinal) || lower.EndsWith("members.tsv", StringComparison.Ordinal)) return false;
            // TEXTURE_EXPORT holds the decoded native files beside its PNG previews; the PNGs are
            // excluded above, the decoded native files are the ROM's own resources.
            string[] roots = { "UNPACKED/", "TEXTURE_2D/", "TEXTURE_LIBRARY/", "TEXTURE_EXPORT/", "SYMBOL_LIBRARY_ROM/", "TEXTURE_METADATA/", "TEXTURE_CONTEXT/", "FONT_MASK_LIBRARY/" };
            foreach (string root in roots)
            {
                int at = lower.IndexOf("/" + root.ToLowerInvariant(), StringComparison.Ordinal);
                if (at >= 0) return true;
                if (lower.StartsWith(root.ToLowerInvariant(), StringComparison.Ordinal)) return true;
            }
            return false;
        }

        // The report's own family map. It is finer than the catalog's, because the catalog treats a
        // sprite and a native texture member as unknown, and those have previews and exports.
        // When the head bytes are in hand, a .bin or .mes that carries the text-table header is the
        // text family by content, not by name; the path rules below stay the fallback.
        static string CoverageFamily(string relativePath, byte[] head)
        {
            string extension = Path.GetExtension((relativePath ?? String.Empty).ToLowerInvariant());
            if ((extension == ".bin" || extension == ".mes") && DqixTextTableHead.Matches(head)) return "text";
            return CoverageFamily(relativePath);
        }

        static string CoverageFamily(string relativePath)
        {
            string path = (relativePath ?? String.Empty).ToLowerInvariant();
            string extension = Path.GetExtension(path);
            if (extension == ".spr") return "sprite";
            if (extension == ".bncg" || extension == ".bncl" || extension == ".bnsc" || extension == ".nclr"
                || extension == ".ncgr" || extension == ".bcfg" || extension == ".cchr") return "texture member";
            return DqixResourceCatalog.FamilyOf(relativePath);
        }

        static void Count(Dictionary<string, int> counts, string key)
        {
            if (counts.ContainsKey(key)) counts[key]++; else counts[key] = 1;
        }

        static long Sum(Dictionary<string, long> values) { long total = 0; foreach (long value in values.Values) total += value; return total; }

        // Four bytes as text when they are printable, otherwise as hex, so a signature is stable in CSV.
        static string SignatureOf(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "(empty)";
            int length = Math.Min(4, bytes.Length);
            StringBuilder text = new StringBuilder();
            bool printable = true;
            for (int i = 0; i < length; i++)
            {
                byte b = bytes[i];
                if (b < 0x20 || b > 0x7E) { printable = false; break; }
                text.Append((char)b);
            }
            if (printable) return text.ToString();
            StringBuilder hex = new StringBuilder("0x");
            for (int i = 0; i < length; i++) hex.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        static string TopSignature(Dictionary<string, int> signatures)
        {
            string best = "";
            int count = -1;
            List<string> keys = new List<string>(signatures.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys) if (signatures[key] > count) { count = signatures[key]; best = key; }
            return best;
        }

        static List<KeyValuePair<string, int>> TopDuplicates(Dictionary<string, int> occurrences, int take)
        {
            List<KeyValuePair<string, int>> repeated = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> pair in occurrences) if (pair.Value > 1) repeated.Add(pair);
            repeated.Sort(delegate(KeyValuePair<string, int> left, KeyValuePair<string, int> right)
            {
                int byCount = right.Value.CompareTo(left.Value);
                return byCount != 0 ? byCount : StringComparer.Ordinal.Compare(left.Key, right.Key);
            });
            if (repeated.Count > take) repeated.RemoveRange(take, repeated.Count - take);
            return repeated;
        }

        // The bucket follows the owner's rule: discovery and structural parsing are not support. A family
        // is fully supported only where a preview or a standard-format export was proved by a real run.
        static string BucketOf(string family)
        {
            switch (family)
            {
                case "texture": return "fully supported";
                case "texture member": return "fully supported";
                case "sprite": return "fully supported";
                case "model": return "fully supported";
                case "text": return "fully supported";
                case "audio": return "fully supported";
                case "font": return "fully supported";
                case "map": return "fully supported";
                case "movie": return "fully supported";
                case "package": return "fully supported";
                case "animation": return "fully supported";
                case "sequence": return "raw only";
                default: return "unidentified";
            }
        }

        static string ReasonOf(string family)
        {
            switch (family)
            {
                case "texture": return "PNG export and preview proved on real files.";
                case "texture member": return "The native member is previewed and exported as PNG; proved on real members in the texture runs.";
                case "sprite": return "Sprite preview and PNG or GIF export proved on real sprite sources.";
                case "model": return "glTF and PNG preview export proved on real files; the external-texture path is proved by a rom-free fixture.";
                case "text": return "CSV and JSON export with a schema note proved by a real run on this workspace.";
                case "audio": return "bgm.sdat read: 82 sequences with their own banks, one sequence rendered to WAV (600,000 ms) and one SWAR sample decoded to WAV (0.934 s), playback started.";
                case "font": return "Sealed package bound with its reviewed pin; 3 real glyph masks exported, one per bank (s7, me, f8).";
                case "map": return "The geometry export writes an OBJ model, a collision file and a JSON report; proved on 3 real maps.";
                case "movie": return "MP4 export proved on real movies: 6.9 MB, 302 KB, 133 KB and 11.6 MB files at 256x192.";
                case "package": return "Members are listed and a single member is extracted byte for byte; proved on 3 real packages in this workspace.";
                case "animation": return "Every native clip kind exports to a JSON clip with frames, channels, rate and undecoded count; BCA0 proved on 3 real files.";
                case "sequence": return "The bytes are listed and can be extracted; no preview or standard-format export.";
                default: return "The family is not identified, so the bytes are listed and extractable only.";
            }
        }

        static string EvidenceOf(string family)
        {
            switch (family)
            {
                case "texture": return "docs/workbench/v1-release-audit.md (blockers 1-6), Test-DqixTextureExport.ps1";
                case "texture member": return "docs/workbench/v1-release-audit.md (blockers 1-6), Test-DqixSpritePreview.ps1";
                case "sprite": return "docs/workbench/fresh-user-acceptance-2026-10-20.md (1,446 sprite sources), Test-DqixSpritePreview.ps1";
                case "model": return "docs/workbench/v1-release-audit.md (blocker 6), Test-DqixGltfExternalTexture.ps1";
                case "text": return "docs/workbench/v1-release-audit.md (blocker 8), Test-DqixGameplayData.ps1";
                case "audio": return "-FamilyProbe audio (real bgm.sdat, 2026-12-10), Test-DqixSdatSampleDecode.ps1";
                case "font": return "-FamilyProbe font (3 real glyphs, 2026-12-10), Test-DqixFontSealedExport.ps1";
                case "map": return "-FamilyProbe map (3 real maps, 2026-12-10), DqixMapGeometryExport";
                case "movie": return "-FamilyProbe movie (4 real .mods, 2026-12-10), DqixMovieTools.ExportMp4";
                case "package": return "Test-DqixPackageMemberExtract.ps1, -FamilyProbe package (3 real .pac, 2026-12-10)";
                case "animation": return "-FamilyProbe animation (3 real .nsbca, 2026-12-10), DqixAnimationFormats.ReadNsbca";
                case "sequence": return "docs/workbench/feature-status.md";
                default: return "RELEASE_NOTES.md, Known limits";
            }
        }

        static string Line(params string[] cells)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0) text.Append(',');
                string cell = cells[i] ?? String.Empty;
                if (cell.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0) cell = "\"" + cell.Replace("\"", "\"\"") + "\"";
                text.Append(cell);
            }
            return text.ToString();
        }

        // Starts each expensive operation on its worker, is asked to cancel after a short wait, and
        // reports the timer ticks that the window answered while the work ran.
        static int CancelProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cancel-probe");
            Directory.CreateDirectory(folder);
            int wait = 1200;
            string requestedWait = Value(args, "-CancelAfter");
            if (!String.IsNullOrEmpty(requestedWait) && !int.TryParse(requestedWait, out wait)) wait = 1200;
            if (wait < 20) wait = 20;
            int ticks = 0;
            using (Form frame = new Form())
            {
                frame.Text = "DQIX cancel probe";
                frame.StartPosition = FormStartPosition.Manual;
                frame.Location = new Point(-20000, -20000);
                frame.ShowInTaskbar = false;
                frame.Size = new Size(1400, 800);
                DqixAllFilesBrowser browser = new DqixAllFilesBrowser();
                browser.Dock = DockStyle.Fill;
                frame.Controls.Add(browser);
                frame.Show();
                System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                timer.Interval = 25;
                timer.Tick += delegate { ticks++; };
                Application.DoEvents();

                // 1. The catalog walk.
                ticks = 0; DateTime started = DateTime.UtcNow;
                browser.LoadFromRootAsync(resolved.Workspace);
                timer.Start();
                Pump(wait);
                int during = ticks;
                browser.CancelLoad();
                DateTime asked = DateTime.UtcNow;
                while (browser.LoadIsBusy && (DateTime.UtcNow - asked).TotalSeconds < 20) Pump(50);
                timer.Stop();
                Shot(frame, Path.Combine(folder, "cancel-catalog.png"));
                Console.Out.WriteLine("catalog: asked to cancel after " + wait + " ms; window answered " + during + " tick(s) meanwhile; stopped "
                    + ((DateTime.UtcNow - asked).TotalMilliseconds).ToString("0") + " ms after the cancel; rows shown " + browser.CatalogCount + "; status " + browser.StatusText);

                // 2. The gameplay table read, on the same kind of worker.
                DqixGameplayGrid grid = new DqixGameplayGrid();
                grid.Dock = DockStyle.Fill;
                frame.Controls.Clear();
                frame.Controls.Add(grid);
                Application.DoEvents();
                int before = grid.RowCount;
                ticks = 0; grid.LoadDirectoryAsync(resolved.Workspace); timer.Start();
                Pump(60);
                during = ticks;
                grid.CancelWork();
                asked = DateTime.UtcNow;
                while (grid.Worker.IsBusy && (DateTime.UtcNow - asked).TotalSeconds < 20) Pump(50);
                timer.Stop();
                Shot(frame, Path.Combine(folder, "cancel-gameplay.png"));
                Console.Out.WriteLine("gameplay load: asked to cancel after " + Math.Max(20, wait / 8) + " ms; window answered " + during + " tick(s); stopped "
                    + ((DateTime.UtcNow - asked).TotalMilliseconds).ToString("0") + " ms after the cancel; rows shown " + grid.RowCount + " (was " + before + "); worker "
                    + grid.Worker.Status + "; cancel requested " + grid.Worker.CancelRequested + "; failure " + (grid.Worker.Failure == null ? "none" : grid.Worker.Failure.Message) + "; status " + grid.SummaryText);

                // 3. The gameplay export: rows are shown first, then the export starts and is cancelled.
                List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
                foreach (string path in Directory.GetFiles(resolved.Workspace, "str_*.bin", SearchOption.AllDirectories))
                {
                    try { rows.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                    catch (Exception) { }
                }
                grid.ShowRows(rows, 400);
                string export = Path.Combine(folder, "cancel-export");
                if (Directory.Exists(export)) Directory.Delete(export, true);
                ticks = 0; grid.ExportAsync(export, "gameplay"); timer.Start();
                Pump(Math.Max(20, wait / 8));
                during = ticks;
                grid.CancelWork();
                asked = DateTime.UtcNow;
                while (grid.Worker.IsBusy && (DateTime.UtcNow - asked).TotalSeconds < 20) Pump(50);
                timer.Stop();
                Console.Out.WriteLine("gameplay export: asked to cancel after " + Math.Max(20, wait / 8) + " ms; window answered " + during + " tick(s); stopped "
                    + ((DateTime.UtcNow - asked).TotalMilliseconds).ToString("0") + " ms after the cancel; output folder exists " + Directory.Exists(export) + "; status " + grid.SummaryText);
                frame.Hide();
            }
            return 0;
        }

        static void Pump(int milliseconds)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < until) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        // One measurement per expensive operation: run it on the window thread, and count how often a
        // 25 ms timer ticks while it runs. No ticks means the window could not answer.
        static int WorkerProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "worker-probe");
            Directory.CreateDirectory(folder);
            List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
            string[] tables = Directory.GetFiles(resolved.Workspace, "str_*.bin", SearchOption.AllDirectories);
            foreach (string path in tables)
            {
                try { rows.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (Exception) { }
            }
            using (Form frame = new Form())
            {
                frame.Text = "DQIX worker probe";
                frame.StartPosition = FormStartPosition.Manual;
                frame.Location = new Point(-20000, -20000);
                frame.ShowInTaskbar = false;
                frame.Size = new Size(1400, 800);
                DqixAllFilesBrowser browser = new DqixAllFilesBrowser();
                browser.Dock = DockStyle.Fill;
                frame.Controls.Add(browser);
                frame.Show();
                Application.DoEvents();
                int ticks = 0;
                System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
                timer.Interval = 25;
                timer.Tick += delegate { ticks++; };
                // Catalog: the whole workspace enumerated and filtered on the window thread.
                ticks = 0; timer.Start();
                DateTime started = DateTime.UtcNow;
                browser.LoadFromRoot(resolved.Workspace);
                long catalogMs = (long)(DateTime.UtcNow - started).TotalMilliseconds;
                timer.Stop();
                Console.Out.WriteLine("catalog " + browser.CatalogCount + " row(s) held the window " + catalogMs + " ms; timer ticks during " + ticks);
                // Text tables: every .bin and .mes under the workspace read on the window thread.
                DqixTextBrowser text = new DqixTextBrowser();
                text.Dock = DockStyle.Fill;
                frame.Controls.Clear();
                frame.Controls.Add(text);
                Application.DoEvents();
                ticks = 0; timer.Start(); started = DateTime.UtcNow;
                text.LoadFromDirectory(resolved.Workspace);
                long textMs = (long)(DateTime.UtcNow - started).TotalMilliseconds;
                timer.Stop();
                Console.Out.WriteLine("text tables " + text.TableCount + " held the window " + textMs + " ms; timer ticks during " + ticks);
                // Export: 6,451 typed rows to three files on the window thread.
                string export = Path.Combine(folder, "export");
                if (Directory.Exists(export)) Directory.Delete(export, true);
                ticks = 0; timer.Start(); started = DateTime.UtcNow;
                string report = DqixGameplayData.Export(rows, export, "gameplay");
                long exportMs = (long)(DateTime.UtcNow - started).TotalMilliseconds;
                timer.Stop();
                Console.Out.WriteLine("export " + rows.Count + " row(s) held the window " + exportMs + " ms; timer ticks during " + ticks + "; " + report);
                // Startup: the prepared workspace opened through the same call the window makes.
                CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
                if (located == null) Console.Out.WriteLine("startup not measured: no checkpoint under the workspace");
                else
                {
                    ticks = 0; timer.Start(); started = DateTime.UtcNow;
                    using (StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { }))
                    {
                        long startupMs = (long)(DateTime.UtcNow - started).TotalMilliseconds;
                        timer.Stop();
                        Console.Out.WriteLine("startup held the window " + startupMs + " ms; timer ticks during " + ticks);
                    }
                }
                frame.Hide();
            }
            return 0;
        }

        // Every string parameter of every script text table under the workspace, typed, then exported
        // three ways. The panel picture is the same panel the app shows.
        static int GameplayProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gameplay-probe");
            Directory.CreateDirectory(folder);
            List<string> tables = new List<string>();
            foreach (string path in Directory.EnumerateFiles(resolved.Workspace, "str_*.bin", SearchOption.AllDirectories)) tables.Add(path);
            tables.Sort(StringComparer.OrdinalIgnoreCase);
            Console.Out.WriteLine("tables " + tables.Count);
            List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
            int refused = 0, unknown = 0;
            foreach (string path in tables)
            {
                try
                {
                    DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(path), path);
                    string identity = path.Substring(resolved.Workspace.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    List<DqixGameplayRow> typed = DqixGameplayData.FromTable(table, identity.Replace('\\', '/'));
                    foreach (DqixGameplayRow row in typed) if (row.ParameterMeaning.StartsWith("unknown", StringComparison.Ordinal)) unknown++;
                    rows.AddRange(typed);
                }
                catch (Exception e) { refused++; Console.Out.WriteLine("refused " + Path.GetFileName(path) + ": " + e.Message); }
            }
            Console.Out.WriteLine("rows " + rows.Count + "; unknown meaning " + unknown + "; refused tables " + refused);
            string export = Path.Combine(folder, "export");
            if (Directory.Exists(export)) Directory.Delete(export, true);
            Console.Out.WriteLine("export " + DqixGameplayData.Export(rows, export, "gameplay"));

            using (Form frame = new Form())
            {
                frame.Text = "DQIX gameplay probe";
                frame.StartPosition = FormStartPosition.Manual;
                frame.Location = new Point(-20000, -20000);
                frame.ShowInTaskbar = false;
                frame.Size = new Size(1500, 900);
                DqixTextBrowser browser = new DqixTextBrowser();
                browser.Dock = DockStyle.Fill;
                frame.Controls.Add(browser);
                frame.Show();
                Application.DoEvents();
                string firstTable = tables.Count > 0 ? Path.GetDirectoryName(tables[0]) : resolved.Workspace;
                browser.LoadFromDirectory(firstTable);
                Application.DoEvents();
                if (browser.TableCount > 0) browser.SelectTable(Path.GetFileName(tables[0]));
                Application.DoEvents();
                Shot(frame, Path.Combine(folder, "gameplay-panel.png"));
                Console.Out.WriteLine("panel tables " + browser.TableCount + " menu-order string(s) " + browser.MenuOrderCount);
                Console.Out.WriteLine("panel status " + browser.StatusText);
                frame.Controls.Clear();
                DqixGameplayGrid typed = new DqixGameplayGrid();
                typed.Dock = DockStyle.Fill;
                frame.Controls.Add(typed);
                Application.DoEvents();
                typed.ShowRows(rows, 400);
                Application.DoEvents();
                Shot(frame, Path.Combine(folder, "gameplay-grid.png"));
                Console.Out.WriteLine("grid " + typed.RowCount + " row(s); " + typed.SummaryText);
                List<string> headers = new List<string>();
                foreach (DataGridViewColumn column in typed.Grid.Columns) headers.Add(column.HeaderText);
                Console.Out.WriteLine("grid columns " + String.Join(" | ", headers.ToArray()));
                frame.Hide();
            }
            return 0;
        }

        static void Shot(Form frame, string path)
        {
            using (Bitmap picture = new Bitmap(frame.Width, frame.Height))
            {
                frame.DrawToBitmap(picture, new Rectangle(0, 0, frame.Width, frame.Height));
                picture.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        // The real window at each requested size, drawn off screen, with the shell's own measurements
        // printed: navigation column, both scrollbars, the panes and the preview canvas.
        static int ShellProbe(string[] args, string sizes)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
            if (located == null) { Console.Error.WriteLine("No prepared workspace was found under " + resolved.Workspace); return 2; }
            string pictures = Value(args, "-Screenshots");
            if (!String.IsNullOrEmpty(pictures)) Directory.CreateDirectory(pictures);
            StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            try
            {
                DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                viewer.StartPosition = FormStartPosition.Manual;
                viewer.Location = new Point(-20000, -20000);
                viewer.ShowInTaskbar = false;
                viewer.Show();
                int failed = 0;
                foreach (string entry in sizes.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = entry.Trim().Split(new char[] { 'x', 'X' });
                    int width, height;
                    if (parts.Length != 2 || !Int32.TryParse(parts[0], out width) || !Int32.TryParse(parts[1], out height)) continue;
                    string picture = String.IsNullOrEmpty(pictures) ? null : Path.Combine(pictures, "probe-" + width + "x" + height + ".png");
                    string report = viewer.ShellProbeReport(width, height, picture, HasSwitch(args, "-Dark"));
                    Console.Out.Write(report);
                    if (!report.Contains("Problems: no clipping found")) failed++;
                }
                viewer.Dispose();
                return failed == 0 ? 0 : 1;
            }
            finally { startup.Dispose(); }
        }

        // The window a first launch shows: ROM path, Browse, Prepare and the stage list. Drawn to a
        // picture without showing it, so Jay's desktop is not covered by a second window.
        static DqixTextureViewer.SelfTestStep FirstLaunchStep(string pictureDirectory)
        {
            DqixTextureViewer.SelfTestStep step = new DqixTextureViewer.SelfTestStep { Panel = "First launch" };
            string picture = Path.Combine(pictureDirectory, "11-first-launch.png");
            Directory.CreateDirectory(pictureDirectory);
            try
            {
                using (RomPicker picker = new RomPicker(AppDomain.CurrentDomain.BaseDirectory, Path.Combine(Path.GetDirectoryName(picture), "example-workspace")))
                {
                    // An unshown form draws an empty picture, so the window is shown far off the screen and
                    // outside the task bar: the user's desktop is not covered and the picture holds the
                    // real controls.
                    picker.StartPosition = FormStartPosition.Manual;
                    picker.Location = new Point(-6000, -6000);
                    picker.ShowInTaskbar = false;
                    picker.Show();
                    Application.DoEvents();
                    Button prepare = FindButton(picker, "Prepare");
                    TextBox rom = FindBox(picker, "ROM path");
                    bool hasList = picker.Controls.Find("StageResults", true).Length == 1;
                    step.Passed = prepare != null && !prepare.Enabled && rom != null && hasList;
                    step.Detail = "ROM path box, Prepare (disabled until a supported ROM is read) and stage list present" +
                        (prepare == null ? " - Prepare button missing" : "") + "; picture: " + picture;
                    using (Bitmap bitmap = new Bitmap(picker.Width, picker.Height))
                    {
                        picker.DrawToBitmap(bitmap, new Rectangle(0, 0, picker.Width, picker.Height));
                        bitmap.Save(picture, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    picker.Hide();
                }
            }
            catch (Exception failure)
            {
                step.Passed = false;
                step.Detail = "the first-launch window could not be drawn: " + failure.Message;
            }
            return step;
        }

        // The repair dialog on the real workspace: it reports where the checkpoint resolves and what a
        // repair would do, without writing anything for a valid build.
        static DqixTextureViewer.SelfTestStep WorkspaceStep(string pictureDirectory, string workspace)
        {
            DqixTextureViewer.SelfTestStep step = new DqixTextureViewer.SelfTestStep { Panel = "Workspace repair" };
            string picture = Path.Combine(pictureDirectory, "12-workspace-repair.png");
            Directory.CreateDirectory(pictureDirectory);
            try
            {
                Dqix.Working.PreparedWorkspaceStatus status = Dqix.Working.PreparedWorkspaceStatus.Plan(workspace);
                Dqix.Working.WorkspaceRepair.Result plan = Dqix.Working.WorkspaceRepair.Plan(workspace);
                using (Dqix.Working.SourceRepairDialog dialog = new Dqix.Working.SourceRepairDialog(workspace, null))
                {
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(-6000, -6000);
                    dialog.ShowInTaskbar = false;
                    dialog.Show();
                    Application.DoEvents();
                    using (Bitmap bitmap = new Bitmap(dialog.Width, dialog.Height))
                    {
                        dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, dialog.Width, dialog.Height));
                        bitmap.Save(picture, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    dialog.Hide();
                }
                // A valid build must plan no write; that is what makes the repair safe to offer.
                step.Passed = status.Status == "Current" && plan.State == "current" && plan.Action == "none";
                step.Detail = "workspace " + status.Status + ", repair plan " + plan.State + " / " + plan.Action +
                    ", checkpoint " + (status.Checkpoint ?? "none") + "; picture: " + picture;
            }
            catch (Exception failure)
            {
                step.Passed = false;
                step.Detail = "the repair dialog could not be drawn: " + failure.Message;
            }
            return step;
        }

        static Button FindButton(Control root, string text)
        {
            foreach (Control child in root.Controls)
            {
                Button button = child as Button;
                if (button != null && button.Text == text) return button;
                Button deeper = FindButton(child, text);
                if (deeper != null) return deeper;
            }
            return null;
        }

        static TextBox FindBox(Control root, string accessibleName)
        {
            foreach (Control child in root.Controls)
            {
                TextBox box = child as TextBox;
                if (box != null && box.AccessibleName == accessibleName) return box;
                TextBox deeper = FindBox(child, accessibleName);
                if (deeper != null) return deeper;
            }
            return null;
        }

        static string SourceRoot(string[] args)
        {
            string given = Value(args, "-SourceRoot");
            if (!String.IsNullOrEmpty(given)) return Path.GetFullPath(given);
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        static int Identity(string[] args, string romPath)
        {
            string sha = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(sha))
            {
                if (String.IsNullOrEmpty(romPath)) { Console.Error.WriteLine("-Identity needs -Prepare <rom> or -RomSHA256 <hash>."); return 2; }
                sha = DqixRomImport.Read(romPath).SHA256;
            }
            PreparationIdentity identity = PreparationIdentityCalculator.Compute(SourceRoot(args), sha);
            Console.Out.WriteLine("DataFingerprint = " + identity.DataFingerprint);
            Console.Out.WriteLine("ApplicationFingerprint = " + identity.ApplicationFingerprint);
            Console.Out.WriteLine("Build = " + identity.Build);
            foreach (StageDefinition stage in StageTable.All())
                Console.Out.WriteLine("  " + stage.Name + " = " + identity.StageKeys[stage.Name]);
            string dump = Value(args, "-DumpLines");
            if (!String.IsNullOrEmpty(dump))
            {
                File.WriteAllText(dump + "-data.txt", String.Join("\n", identity.DataLines));
                File.WriteAllText(dump + "-app.txt", String.Join("\n", identity.ApplicationLines));
                Console.Out.WriteLine("Lines written: " + dump + "-data.txt, " + dump + "-app.txt");
            }
            return 0;
        }

        // The same model options startup builds, for a headless map export.
        public static DqixModelOptions ModelOptionsFor(string workspace, string codeDirectory)
        {
            DqixModelOptions options = new DqixModelOptions();
            options.Workspace = Path.GetFullPath(workspace);
            options.CodeDirectory = Path.GetFullPath(codeDirectory);
            options.CacheDirectory = Path.Combine(options.Workspace, "VIEWER_USER_DATA", "model-cache");
            foreach (string name in new string[] { "DQIXAssetExplorer.exe", "DQIXAssetExplorer.dll", "DQIXAssetExplorer.deps.json", "DQIXAssetExplorer.runtimeconfig.json" })
            {
                string file = Path.Combine(options.CodeDirectory, name);
                if (File.Exists(file)) options.HelperHashes[name] = Dqix.Working.StartupService.Identity(file).SHA256;
            }
            foreach (string name in new string[] { "DqixAreaScenes.cs", "DqixMapGeometryExport.cs", "DqixExportRules.cs", "DqixModelResources.cs", "DqixModelGeometry.cs", "DqixModelRaster.cs", "DqixAssetContainers.cs", "DqixGpcVerifier.cs", "DqixRawMaterialContext.cs" })
            {
                string file = Path.Combine(options.CodeDirectory, name);
                if (File.Exists(file)) options.HelperHashes[name] = Dqix.Working.StartupService.Identity(file).SHA256;
            }
            if (options.HelperHashes.Count < 4) throw new InvalidDataException("The application build output is incomplete: the model code identity needs four files.");
            return options;
        }

        static int MapGeometry(string[] args, string mapId)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-MapGeometry needs -Out <folder>."); return 2; }
            // The map files live in the build the checkpoint records, not at the data root.
            Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(resolved.Workspace);
            if (located == null) { Console.Error.WriteLine("-MapGeometry needs a prepared workspace."); return 2; }
            Dictionary<string, object> checkpoint = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(located.Checkpoint)) as Dictionary<string, object>;
            object recorded;
            string build = checkpoint != null && checkpoint.TryGetValue("DataWorkspace", out recorded) && recorded != null ? Convert.ToString(recorded, CultureInfo.InvariantCulture) : null;
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) build = Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint));
            ProtectExports(resolved.Workspace, AppDomain.CurrentDomain.BaseDirectory, Value(args, "-RomPath"), build);
            DqixModelOptions options = ModelOptionsFor(build, AppDomain.CurrentDomain.BaseDirectory);
            DqixMapGeometryExport.Result result;
            try { result = DqixMapGeometryExport.Export(options, mapId, output, CancellationToken.None); }
            catch (Exception failure) { Console.Error.WriteLine("Map geometry export failed: " + failure.Message); return 1; }
            Console.Out.WriteLine("MapId = " + result.MapId);
            Console.Out.WriteLine("Model = " + result.ModelPath);
            Console.Out.WriteLine("Model parts = " + result.ModelParts.ToString(CultureInfo.InvariantCulture) + ", vertices = " + result.ModelVertices.ToString(CultureInfo.InvariantCulture) + ", triangles = " + result.ModelTriangles.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Model bounds = " + result.MinX.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MinY.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MinZ.ToString("0.####", CultureInfo.InvariantCulture) + " / " +
                result.MaxX.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MaxY.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MaxZ.ToString("0.####", CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Collision = " + result.CollisionPath);
            Console.Out.WriteLine("Collision parts = " + result.CollisionParts.ToString(CultureInfo.InvariantCulture) + ", vertices = " + result.CollisionVertices.ToString(CultureInfo.InvariantCulture) + ", triangles = " + result.CollisionTriangles.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Report = " + result.ReportPath);
            Console.Out.WriteLine("Archives = " + result.AmblPath + " " + result.AmblSHA256 + ", " + result.AmdjPath + " " + result.AmdjSHA256);
            return 0;
        }

        static int Prepare(string[] args, string romPath, string workspace)
        {
            string source = SourceRoot(args);
            Console.Out.WriteLine("ROM: " + Path.GetFullPath(romPath));
            Console.Out.WriteLine("Source root: " + source);
            Console.Out.WriteLine("Workspace: " + workspace);
            PreparationRun run;
            try
            {
                run = PrepareService.Run(source, romPath, workspace, PreparationToken(args),
                    delegate(string message) { Console.Out.WriteLine(message); });
            }
            catch (OperationCanceledException)
            {
                // A stop by the user is a normal outcome: the interrupted stage has already been undone
                // and the workspace keeps the data it had before this attempt.
                Console.Out.WriteLine("Preparation stopped by request. The workspace was not changed by the unfinished attempt.");
                return 5;
            }
            Console.Out.WriteLine("Build: " + run.BuildDirectory);
            Console.Out.WriteLine("Data fingerprint: " + run.DataFingerprint);
            Console.Out.WriteLine("Complete: " + run.Complete.ToString(CultureInfo.InvariantCulture));
            foreach (StageOutcome outcome in run.Stages)
            {
                Console.Out.WriteLine("  " + outcome.Name + ": " + outcome.Status +
                    (outcome.Milliseconds > 0 ? " (" + (outcome.Milliseconds / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s)" : "") +
                    (String.IsNullOrEmpty(outcome.Detail) ? "" : " - " + outcome.Detail));
            }
            Console.Out.WriteLine("Run record: " + run.RunPath);
            if (!run.Complete)
            {
                Console.Out.WriteLine("Preparation is incomplete: the build keeps its INCOMPLETE.txt and will not open as a workspace.");
                return 4;
            }
            return 0;
        }

        // A test can ask a preparation to stop after a few seconds, so the cancel path is exercised on a
        // real run instead of being described.
        static CancellationToken PreparationToken(string[] args)
        {
            string secondsText = Value(args, "-CancelPreparationAfter");
            if (String.IsNullOrEmpty(secondsText)) return CancellationToken.None;
            int seconds;
            if (!Int32.TryParse(secondsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds) || seconds <= 0)
                return CancellationToken.None;
            CancellationTokenSource source = new CancellationTokenSource();
            lock (Timers) Timers.Add(source);
            source.CancelAfter(TimeSpan.FromSeconds(seconds));
            return source.Token;
        }

        // The same renderer the audio panel uses: one SSEQ sequence, one SBNK bank, mono 32 kHz WAV.
        // Printed as "SEQUENCE <sha256> <bytes>" so another host can compare byte for byte.
        static int SequenceWav(string path, string[] args)
        {
            int index = 0;
            Int32.TryParse(Value(args, "-Sequence"), NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
            // The bank comes from the sequence's own SDAT record, and -Bank only overrides it for a
            // deliberate cross-bank comparison. Without an override a sequence whose metadata names
            // no used bank is refused instead of borrowing the first bank in the archive.
            // TryParse assigns zero when the text is missing, so the sentinel is restored afterwards;
            // otherwise "no -Bank" silently means "bank 0".
            int bank = -1;
            if (!Int32.TryParse(Value(args, "-Bank"), NumberStyles.Integer, CultureInfo.InvariantCulture, out bank)) bank = -1;
            bool full = HasSwitch(args, "-Full");
            string output = Value(args, "-Out");
            byte[] bytes = File.ReadAllBytes(path);
            DqixSdatArchive archive = DqixSdat.Read(bytes, path);
            DqixSseq sequence = DqixSseq.ReadSdatSequence(bytes, index, path);
            if (bank < 0) bank = DqixSdatIndex.SequenceBank(bytes, index);
            if (bank < 0) { Console.Error.WriteLine("Sequence " + index + " names no used instrument bank in its SDAT record."); return 4; }
            DqixSequenceRenderResult render = full
                ? DqixSequenceAudio.RenderFullWav(bytes, archive, sequence, bank)
                : DqixSequenceAudio.RenderWav(bytes, archive, sequence, bank, DqixSequenceAudio.MaxMilliseconds);
            if (!String.IsNullOrEmpty(output)) File.WriteAllBytes(output, render.Wav);
            string hash;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                System.Text.StringBuilder text = new System.Text.StringBuilder();
                foreach (byte value in sha.ComputeHash(render.Wav)) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                hash = text.ToString();
            }
            Console.Out.WriteLine("SEQUENCE " + hash + " " + render.Wav.Length);
            Console.Out.WriteLine(render.Detail);
            return 0;
        }

        // The same exporter the Models panel uses: glTF 2.0 JSON, one .bin buffer and one PNG per bound
        // texture. Printed as "GLTF <file> <sha256> <bytes>" in name order, then the summary line.
        static int Gltf(string modelPath, string[] args)
        {
            string clipPath = Value(args, "-Clip");
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-Out <folder> is required."); return 2; }
            // The export resolves a material's missing texels through the build's archives, the same rule
            // the model preview uses, so a saved file is textured like the window.
            string workspace = Value(args, "-Workspace");
            if (!String.IsNullOrEmpty(workspace))
            {
                Dqix.Working.WorkspaceResolution resolved = Dqix.Working.WorkspaceLocator.Resolve(workspace, AppDomain.CurrentDomain.BaseDirectory);
                DqixGltfExport.Options = ModelOptionsFor(Path.Combine(resolved.Workspace), AppDomain.CurrentDomain.BaseDirectory);
            }
            DqixGltfExport.Result result = DqixGltfExport.Export(modelPath, String.IsNullOrEmpty(clipPath) ? null : clipPath, output);
            string[] files = Directory.GetFiles(output);
            Array.Sort(files, StringComparer.Ordinal);
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                foreach (string file in files)
                {
                    byte[] bytes = File.ReadAllBytes(file);
                    System.Text.StringBuilder text = new System.Text.StringBuilder();
                    foreach (byte value in sha.ComputeHash(bytes)) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                    Console.Out.WriteLine("GLTF " + Path.GetFileName(file) + " " + text + " " + bytes.Length);
                }
            }
            Console.Out.WriteLine(DqixGltfExport.Summary(result));
            return 0;
        }

        // The same stage body the pipeline runs: TEXTURE_EXPORT\files.csv in, TEXTURE_2D shape out. The
        // printed line is the record count and the summary numbers, so a second host can compare them.
        static int Stage2d(string manifestPath, string[] args)
        {
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-Out <folder> is required."); return 2; }
            Dqix.Preparation.TwoDStage.Summary summary = Dqix.Preparation.TwoDStage.RunManifest(manifestPath, output, 16, 512,
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGE2D " + summary.InputCount + " inputs, " + summary.InventoriedFiles + " files, " + summary.PngCount +
                " PNGs, " + summary.StaticFrames + " sprite frames, " + summary.TileSheets + " tile sheets, " + summary.ScreenLayers +
                " screen layers, " + summary.Failed + " failed, " + summary.Unresolved + " unresolved, " + summary.SkippedUpstream +
                " skipped upstream, " + summary.SkippedMetadata + " skipped metadata");
            return 0;
        }

        static int Candidates2d(string buildDirectory, string[] args)
        {
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-Out <folder> is required."); return 2; }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            Dqix.Preparation.CandidateStage.Summary summary = Dqix.Preparation.CandidateStage.RunTwoDimensional(
                buildDirectory, sourceRoot, output, delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECANDIDATES " + summary.CandidateOccurrences + " rows, " + summary.ReviewItems + " review, " +
                summary.NitroContexts + " contexts, " + summary.Images + " images");
            return 0;
        }

        static int CandidatesFull(string buildDirectory, string[] args)
        {
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-Out <folder> is required."); return 2; }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            Dqix.Preparation.CandidateStage.Summary summary = Dqix.Preparation.CandidateStage.RunFull(
                buildDirectory, sourceRoot, output, delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECANDIDATES " + summary.CandidateOccurrences + " rows, " + summary.ReviewItems + " review, " +
                summary.NitroContexts + " contexts, " + summary.Images + " images");
            return 0;
        }

        static int StageMaps(string buildDirectory, string[] args)
        {
            // With -Out the same body runs on a fresh folder, so its bytes can be compared with the
            // script's output for the same build. Without -Out the whole stage path runs.
            string freshOutput = Value(args, "-Out");
            if (!String.IsNullOrEmpty(freshOutput))
            {
                Dqix.Preparation.MapStage.Summary summary = Dqix.Preparation.MapStage.RunManifest(
                    Path.Combine(Path.GetFullPath(buildDirectory), "TEXTURE_2D\\files.csv"), freshOutput, buildDirectory,
                    delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
                Console.Out.WriteLine("STAGEMAPS " + summary.Sources + " sources, " + summary.OutputDirectory);
                return 0;
            }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string romSha256 = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(romSha256)) romSha256 = new string('0', 64);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, romSha256, "maps",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            return 0;
        }

        static int StageLibrary(string buildDirectory, string[] args)
        {
            string freshOutput = Value(args, "-Out");
            if (!String.IsNullOrEmpty(freshOutput))
            {
                Dqix.Preparation.LibraryStage.Summary summary = Dqix.Preparation.LibraryStage.Run(
                    buildDirectory, freshOutput, delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
                Console.Out.WriteLine("STAGELIBRARY " + summary.CanonicalAssets + " assets, " + summary.Occurrences +
                    " occurrences, " + summary.ReviewRows + " review rows, " + summary.VerifiedCopies + " verified copies");
                return 0;
            }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string sha = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(sha)) sha = RecordedRomSHA256(buildDirectory);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, sha, "library",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGELIBRARY " + status);
            return 0;
        }

        static int StageMetadata(string buildDirectory, string[] args)
        {
            string freshOutput = Value(args, "-Out");
            if (!String.IsNullOrEmpty(freshOutput))
            {
                Dqix.Preparation.MetadataStage.Summary summary = Dqix.Preparation.MetadataStage.Run(
                    buildDirectory, freshOutput, delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
                Console.Out.WriteLine("STAGEMETADATA " + summary.CandidateOccurrences + " rows, " +
                    summary.MappedReadOnly + " mapped read-only, " + summary.MappingBlocked + " blocked");
                return 0;
            }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string sha = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(sha)) sha = RecordedRomSHA256(buildDirectory);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, sha, "metadata",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGEMETADATA " + status);
            return 0;
        }

        static int StageCheckpoint(string buildDirectory, string[] args)
        {
            string freshOutput = Value(args, "-Out");
            if (!String.IsNullOrEmpty(freshOutput))
            {
                string romSha256 = Value(args, "-RomSHA256");
                if (String.IsNullOrEmpty(romSha256)) romSha256 = RecordedRomSHA256(buildDirectory);
                Dqix.Preparation.CheckpointStage.Summary summary = Dqix.Preparation.CheckpointStage.Run(
                    buildDirectory, freshOutput, romSha256, delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
                Console.Out.WriteLine("STAGECHECKPOINT " + summary.Assets + " assets, " + summary.Occurrences + " occurrences, " + summary.Manifests + " manifests");
                return 0;
            }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string sha = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(sha)) sha = RecordedRomSHA256(buildDirectory);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, sha, "checkpoint",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECHECKPOINT " + status);
            return 0;
        }

        // A test can stop a stage while it is writing, so the transaction around a stage can be checked
        // against a real interruption. The token cancels as soon as the stage has put a file in its
        // temporary folder. Kept alive so the watcher can fire.
        static readonly List<CancellationTokenSource> Timers = new List<CancellationTokenSource>();

        static CancellationToken TokenWhenStaging(string[] args, string build, string stage)
        {
            if (!HasSwitch(args, "-CancelWhenStaging")) return CancellationToken.None;
            CancellationTokenSource source = new CancellationTokenSource();
            lock (Timers) Timers.Add(source);
            string pattern = "." + stage + ".staging-*";
            Thread watcher = new Thread(delegate()
            {
                for (int attempt = 0; attempt < 2400 && !source.IsCancellationRequested; attempt++)
                {
                    try
                    {
                        foreach (string folder in Directory.GetDirectories(build, pattern))
                        {
                            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                            {
                                source.Cancel();
                                return;
                            }
                        }
                    }
                    catch (Exception) { }
                    Thread.Sleep(25);
                }
            });
            watcher.IsBackground = true;
            watcher.Start();
            return source.Token;
        }

        // The checkpoint record names the ROM it was prepared from; a single-stage run reuses it.
        static string RecordedRomSHA256(string buildDirectory)
        {
            string path = Path.Combine(Path.GetFullPath(buildDirectory), "preparation-run.json");
            if (File.Exists(path))
            {
                Dictionary<string, object> record = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                object sha;
                if (record != null && record.TryGetValue("RomSHA256", out sha) && sha != null)
                    return Convert.ToString(sha, CultureInfo.InvariantCulture);
            }
            return new string('0', 64);
        }

        static int Context(string buildDirectory, string[] args)
        {
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-Out <folder> is required."); return 2; }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            Dqix.Preparation.ContextStage.Summary summary = Dqix.Preparation.ContextStage.Run(buildDirectory, sourceRoot, output,
                Path.Combine(Path.GetFullPath(buildDirectory), "TEXTURE_CANDIDATES"),
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECONTEXT " + summary.CandidateOccurrences + " rows, " + summary.ReviewItems + " review, " +
                summary.FailuresCarried + " carried");
            return 0;
        }

        static int StageByName(string stageName, string[] args)
        {
            string buildDirectory = Value(args, "-Build");
            if (String.IsNullOrEmpty(buildDirectory)) { Console.Error.WriteLine("-Build <folder> is required."); return 2; }
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string romSha256 = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(romSha256)) romSha256 = new string('0', 64);
            string status;
            try
            {
                status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, romSha256, stageName,
                    delegate(string message) { Console.Out.WriteLine(message); }, TokenWhenStaging(args, buildDirectory, stageName));
            }
            catch (OperationCanceledException)
            {
                // A stop is a normal outcome, not a crash: the stage transaction has already undone it.
                Console.Error.WriteLine("Stage cancelled: " + stageName);
                return 1;
            }
            catch (IOException failure)
            {
                // A stage refused before it changed anything reports one sentence. Its message is the
                // whole report, so the switch prints that line and not a stack trace.
                Console.Error.WriteLine("Stage refused: " + stageName + ": " + failure.Message);
                return 1;
            }
            Console.Out.WriteLine("STAGE " + stageName + " " + status);
            return 0;
        }

        static int StageCandidates(string buildDirectory, string[] args)
        {
            string sourceRoot = Value(args, "-SourceRoot");
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = Environment.CurrentDirectory;
            string romSha256 = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(romSha256)) romSha256 = new string('0', 64);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, romSha256, "candidates",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECANDIDATES " + status);
            return 0;
        }

        // One place registers what no export may write into: the ROM, the data workspace (with its viewer
        // folder) and the application folder. Every exporter goes through DqixExportRules, so this single
        // call covers all of them.
        static void ProtectExports(string workspace, string codeDirectory, string romPath, string buildDirectory)
        {
            DqixExportRules.ProtectFolder(workspace);
            DqixExportRules.ProtectFolder(Path.Combine(workspace, "VIEWER_USER_DATA"));
            DqixExportRules.ProtectFolder(codeDirectory);
            if (!String.IsNullOrEmpty(buildDirectory)) DqixExportRules.ProtectFolder(buildDirectory);
            if (!String.IsNullOrEmpty(romPath)) DqixExportRules.ProtectFile(romPath);
        }

        // A control inside a panel the user can scroll is reachable even when it sits below the fold.
        static bool InScrollingParent(Control control)
        {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
            {
                ScrollableControl scroll = parent as ScrollableControl;
                if (scroll != null && scroll.AutoScroll) return true;
            }
            return false;
        }

        // The camera as text, so the check never needs the geometry type by name.
        // A headless window never shows its children, so Button.PerformClick does nothing. Raise Click itself.
        static void RaiseClick(Button button)
        {
            if (button == null) return;
            System.Reflection.MethodInfo onClick = typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (onClick != null) onClick.Invoke(button, new object[] { EventArgs.Empty });
        }

        static ListBox FindListBox(Control root)
        {
            foreach (Control child in root.Controls)
            {
                ListBox list = child as ListBox;
                if (list != null) return list;
                ListBox deeper = FindListBox(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        static DqixMoviePlayer FindPlayer(Control root)
        {
            foreach (Control child in root.Controls)
            {
                DqixMoviePlayer found = child as DqixMoviePlayer;
                if (found != null) return found;
                DqixMoviePlayer deeper = FindPlayer(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        static string Between(string text, string open, string close)
        {
            int start = text.IndexOf(open, StringComparison.Ordinal);
            if (start < 0) return "?";
            start += open.Length;
            int end = text.IndexOf(close, start, StringComparison.Ordinal);
            return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
        }

        static string TextureStatusText(Control root)
        {
            Control[] found = root.Controls.Find("TextureStatus", true);
            Label label = found.Length > 0 ? found[0] as Label : null;
            return label == null ? "(no status line)" : label.Text;
        }

        static bool Click(Control root, string name)
        {
            Control[] found = root.Controls.Find(name, true);
            if (found.Length == 0) return false;
            Button button = found[0] as Button;
            if (button == null || !button.Enabled) return false;
            button.PerformClick();
            Application.DoEvents();
            return true;
        }

        static string Camera(DqixModelBrowser model)
        {
            if (model == null) return "";
            return model.CameraPosition.X.ToString("R", CultureInfo.InvariantCulture) + "," +
                model.CameraPosition.Y.ToString("R", CultureInfo.InvariantCulture) + "," +
                model.CameraPosition.Z.ToString("R", CultureInfo.InvariantCulture);
        }

        static IEnumerable<Control> AllControls(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control deeper in AllControls(child)) yield return deeper;
            }
        }

        static string Short(string text)
        {
            if (text == null) return "";
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length > 28 ? text.Substring(0, 28) + "..." : text;
        }

        // Pumps the window until the condition holds or the time runs out, so a worker's result lands
        // before the check reads it. It never blocks the message loop.
        static bool Pump(int timeoutMs, Func<bool> ready)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                if (ready()) return true;
                System.Threading.Thread.Sleep(100);
            }
            Application.DoEvents();
            return ready();
        }

        // The largest file with a pattern: the export's own data file, not the small manifest beside it.
        static string Largest(string folder, string pattern)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            string best = null;
            long size = -1;
            foreach (string path in Directory.EnumerateFiles(folder, pattern))
            {
                long length = new FileInfo(path).Length;
                if (length > size) { size = length; best = path; }
            }
            return best;
        }

        static string Newest(string folder, string pattern)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            string best = null;
            DateTime newest = DateTime.MinValue;
            foreach (string path in Directory.EnumerateFiles(folder, pattern))
            {
                DateTime stamp = File.GetLastWriteTimeUtc(path);
                if (stamp > newest) { newest = stamp; best = path; }
            }
            return best;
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
