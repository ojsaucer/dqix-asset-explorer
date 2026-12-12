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
            // A single file started without its launcher has no extraction base, so the host unpacks
            // into the system TEMP folder. It starts itself once with the base inside the workspace;
            // every piece of real work then happens in the child, and the parent only waits.
            int? restarted = RestartInsideWorkspace(args);
            if (restarted.HasValue) return restarted.Value;
            // From one file, with no base and no workspace to redirect the next start, a mode that must
            // run without a person would work from the host's system TEMP extraction. It stops instead.
            if (IsBundle() && DqixRuntimeLayout.ExtractionBase() == null && !WorkspaceNamed(args) && HeadlessMode(args))
            {
                Console.Error.WriteLine("No workspace was chosen. Pass -Workspace <folder>. This build runs from one file and has no extraction base yet: start it through the launcher (DQIXAssetExplorer.exe) or set DOTNET_BUNDLE_EXTRACT_BASE_DIR into the workspace.");
                return 1;
            }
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
            // Where the verified converter was found on this machine, and how it was found. A published
            // single file has none beside itself, so this prints the folder the rule chose.
            if (HasSwitch(args, "-ConverterProbe")) return ConverterProbe(args);
            // Headless archive probe: one file through the same reader the package panel uses, so a
            // suite can prove the container cases without a window.
            string archiveProbe = Value(args, "-ArchiveProbe");
            if (!String.IsNullOrEmpty(archiveProbe)) return ArchiveProbe(archiveProbe);
            // Headless member write: one member of one archive, for a reader test that must read a
            // nested container with the same code the package panel uses. Refuses an existing file.
            string archiveMember = Value(args, "-ArchiveMember");
            if (!String.IsNullOrEmpty(archiveMember)) return ArchiveMember(archiveMember, args);
            // Headless corpus mode: every candidate archive under one folder through the same reader.
            string archiveCensus = Value(args, "-ArchiveCensus");
            if (!String.IsNullOrEmpty(archiveCensus)) return ArchiveCensus(archiveCensus);
            // Headless activation proof: a failed attempt must leave the previous pointer in place.
            string activationScope = Value(args, "-ActivationProbe");
            if (!String.IsNullOrEmpty(activationScope)) return ActivationProbe(activationScope, args);
            // Headless Apicula proof: a real model through the converter, with every intermediate inside
            // the workspace Staging folder and no window.
            string apiculaModel = Value(args, "-ApiculaProbe");
            if (!String.IsNullOrEmpty(apiculaModel)) return ApiculaProbe(apiculaModel, args);
            // Every long operation is asked to stop, and the measured time from the request to its own
            // stop is printed with the files it left behind.
            if (HasSwitch(args, "-CancelSweep")) return CancelSweep(args);
            // The texture writers on a real library PNG: a thumbnail, a derivative and the selection
            // export. With -Junction the writer must refuse a linked destination.
            string textureWrite = Value(args, "-TextureWriteProbe");
            if (!String.IsNullOrEmpty(textureWrite)) return TextureWriteProbe(args, textureWrite);
            // A five-second check for a user: open the workspace, walk the panels, write a report.
            // With -Prepare the same call prepares first, so a fresh workspace can be tested end to end
            // without a second window and without a person clicking Prepare.
            if (HasSwitch(args, "-SelfTest"))
            {
                string testRom = Value(args, "-Prepare");
                if (!String.IsNullOrEmpty(testRom))
                {
                    WorkspaceResolution testRoot = Open(args, true);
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
            bool headless = validateOnly || selfCheck || HeadlessMode(args) || HasSwitch(args, "-MapGeometry") || HasSwitch(args, "-Prepare") || HasSwitch(args, "-Identity") || HasSwitch(args, "-Gltf") || HasSwitch(args, "-Repair") || HasSwitch(args, "-RepairShot") || HasSwitch(args, "-WritePreparationManifest") || HasSwitch(args, "-Stage2d") || HasSwitch(args, "-StageMaps") || HasSwitch(args, "-StageCandidates") || HasSwitch(args, "-Stage") || HasSwitch(args, "-StageCheckpoint") || HasSwitch(args, "-StageLibrary") || HasSwitch(args, "-StageMetadata") || HasSwitch(args, "-Context") || HasSwitch(args, "-ShellProbe") || HasSwitch(args, "-MovieProbe") || HasSwitch(args, "-ConverterProbe") || HasSwitch(args, "-ArchiveProbe") || HasSwitch(args, "-ArchiveMember") || HasSwitch(args, "-ArchiveCensus") || HasSwitch(args, "-ActivationProbe") || HasSwitch(args, "-ApiculaProbe") || HasSwitch(args, "-CancelSweep") || HasSwitch(args, "-TextureWriteProbe");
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

        /// <summary>The modes that are started from a shell or a build, where no person can answer a dialog.</summary>
        static bool HeadlessMode(string[] args)
        {
            return HasSwitch(args, "-MapGeometry") || HasSwitch(args, "-Prepare") || HasSwitch(args, "-Identity") || HasSwitch(args, "-Gltf") || HasSwitch(args, "-Repair") || HasSwitch(args, "-RepairShot") || HasSwitch(args, "-WritePreparationManifest") || HasSwitch(args, "-Stage2d") || HasSwitch(args, "-StageMaps") || HasSwitch(args, "-StageCandidates") || HasSwitch(args, "-Stage") || HasSwitch(args, "-StageCheckpoint") || HasSwitch(args, "-StageLibrary") || HasSwitch(args, "-StageMetadata") || HasSwitch(args, "-Context") || HasSwitch(args, "-ShellProbe") || HasSwitch(args, "-MovieProbe") || HasSwitch(args, "-ConverterProbe") || HasSwitch(args, "-AdoptWorkspace") || HasSwitch(args, "-CoverageProbe") || HasSwitch(args, "-FamilyProbe") || HasSwitch(args, "-CancelSweep") || HasSwitch(args, "-TextureWriteProbe") || HasSwitch(args, "-ArchiveProbe") || HasSwitch(args, "-ArchiveMember") || HasSwitch(args, "-ArchiveCensus") || HasSwitch(args, "-ActivationProbe") || HasSwitch(args, "-ApiculaProbe");
        }

        /// <summary>True when the command line or the environment names a workspace folder.</summary>
        static bool WorkspaceNamed(string[] args)
        {
            if (!String.IsNullOrEmpty(Value(args, "-Workspace"))) return true;
            if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_WORKSPACE"))) return true;
            return !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE"));
        }

        /// <summary>
        /// True when this process runs from a single file bundle. The test is whether the entry
        /// assembly's own file exists beside the process: a folder build has it, a bundle loads the
        /// assembly from its image and does not. Assembly.Location would answer the same, but the
        /// compiler warns that it is always empty in a bundle; this test asks the disk instead, so no
        /// warning is suppressed and no pragma is needed.
        /// </summary>
        static bool IsBundle()
        {
            try
            {
                System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                if (entry == null) return false;
                string name = entry.ManifestModule.Name;
                return !File.Exists(Path.Combine(AppContext.BaseDirectory, name));
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Starts this same build again with DOTNET_BUNDLE_EXTRACT_BASE_DIR inside the workspace and
        /// returns the child's exit code. Returns null when no restart is needed or possible: a normal
        /// folder build, an extraction base that is already set, a run the child already made, or no
        /// workspace to put the base in.
        /// </summary>
        static int? RestartInsideWorkspace(string[] args)
        {
            if (!IsBundle()) return null;
            if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable(DqixRuntimeLayout.BundleBaseVariable))) return null;
            if (Environment.GetEnvironmentVariable("DQIX_BOOTSTRAPPED") == "1") return null;
            string root = Value(args, "-Workspace");
            if (String.IsNullOrEmpty(root)) root = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
            if (String.IsNullOrEmpty(root)) root = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE");
            if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            root = Path.GetFullPath(root);
            string bundle = Path.Combine(Path.Combine(root, "Runtime"), "bundle");
            Directory.CreateDirectory(bundle);
            StringBuilder line = new StringBuilder();
            foreach (string arg in args)
            {
                if (line.Length > 0) line.Append(' ');
                line.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
            }
            System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, line.ToString());
            start.UseShellExecute = false;
            start.Environment[DqixRuntimeLayout.BundleBaseVariable] = bundle;
            start.Environment["DQIX_BOOTSTRAPPED"] = "1";
            start.Environment["DQIX_WORKSPACE"] = root;
            using (System.Diagnostics.Process child = System.Diagnostics.Process.Start(start))
            {
                child.WaitForExit();
                return child.ExitCode;
            }
        }

        // One fact per line, so a log alone shows which binary ran, what it wrote, and how many
        // frames the player painted.
        static int MovieProbe(string[] args, string moviePath)
        {
            // The probe takes the same export guard as the window: the workspace is protected, except
            // its Exports folder. A probe that skipped this would not test the rule the user gets.
            string workspace = Value(args, "-Workspace");
            if (String.IsNullOrEmpty(workspace)) workspace = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
            if (String.IsNullOrEmpty(workspace)) workspace = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE");
            if (!String.IsNullOrEmpty(workspace) && Directory.Exists(workspace))
                ProtectExports(Path.GetFullPath(workspace), AppDomain.CurrentDomain.BaseDirectory, Value(args, "-RomPath"), null);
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
            // A paint that throws must not turn into the thread-exception dialog: in a headless run that
            // dialog is invisible and waits for a person for ever. The exception is reported instead.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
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
                try
                {
                    using (Bitmap shot = new Bitmap(Math.Max(1, player.Width), Math.Max(1, player.Height)))
                    {
                        player.DrawToBitmap(shot, new Rectangle(0, 0, player.Width, player.Height));
                        shot.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Console.Out.WriteLine("player picture: " + png + " (" + new FileInfo(png).Length.ToString(CultureInfo.InvariantCulture) + " bytes)");
                }
                catch (Exception picture)
                {
                    // A picture is a convenience; a failure is named and the run still reports the data.
                    Console.Out.WriteLine("player picture: failed, " + picture.GetType().Name + ": " + picture.Message);
                }
                string status = player.StatusText;
                player.Stop();
                Console.Out.WriteLine("status: " + status);
                if (shown < 12) return 4;
            }
            return 0;
        }

        // The converter rule, measured: the workspace Runtime folder first, then the application folder,
        // then the folder a single-file bundle extracted itself into. Nothing here reads the system TEMP
        // folder by itself; the extraction base is read from DOTNET_BUNDLE_EXTRACT_BASE_DIR only.
        static int ConverterProbe(string[] args)
        {
            WorkspaceResolution resolved = Open(args, true);
            string converter = DqixRuntimeLayout.FindConverter(resolved.Workspace, AppDomain.CurrentDomain.BaseDirectory);
            Console.Out.WriteLine("workspace: " + resolved.Workspace);
            Console.Out.WriteLine("workspace.json: " + (File.Exists(Paths.Config) ? Paths.Config : "not written"));
            Console.Out.WriteLine("extraction base: " + (DqixRuntimeLayout.ExtractionBase() ?? "not set"));
            Console.Out.WriteLine("converter: " + (converter ?? "not found"));
            if (converter != null) Console.Out.WriteLine("converter sha256: " + HashFile(converter));
            Console.Out.WriteLine("movie converter: " + (DqixMovieTools.Locate() ?? "not found"));
            Console.Out.WriteLine("staging: " + DqixRuntimeLayout.StagingFolder);
            return converter == null ? 3 : 0;
        }

        static int ArchiveMember(string path, string[] args)
        {
            string output = Value(args, "-Out");
            int index = 0;
            if (String.IsNullOrEmpty(output) || !Int32.TryParse(Value(args, "-Index"), NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
                { Console.Error.WriteLine("-Out <file> and -Index <number> are required."); return 2; }
            DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(path), path);
            if (index < 0 || index >= view.MemberList.Count) { Console.Error.WriteLine("Member index out of range."); return 2; }
            string full = DqixExportRules.RequireNewFile(output, "archive member file name");
            File.WriteAllBytes(full, view.MemberList[index].Data);
            Console.Out.WriteLine("wrote: " + full + " (" + view.MemberList[index].Data.Length + " bytes)");
            return 0;
        }

        // One walk of a prepared tree: every file whose bytes name an archive, plus a `.dat` that has
        // the PAC record shape, through DqixArchiveView. No writes. A refusal is printed with its cause.
        static int ArchiveCensus(string root)
        {
            if (!Directory.Exists(root)) { Console.Error.WriteLine("No folder at " + root); return 2; }
            int files = 0, containers = 0, members = 0, named = 0, decoded = 0, animations = 0, refusals = 0, nonAscii = 0;
            Dictionary<string, int> kinds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                FileInfo info = new FileInfo(path);
                if (info.Length < 16 || info.Length > DqixArchiveView.MaxArchiveBytes) continue;
                string extension = Path.GetExtension(path).ToLowerInvariant();
                byte[] head = new byte[80];
                int read;
                using (FileStream stream = File.OpenRead(path)) read = stream.Read(head, 0, head.Length);
                string stamp = read >= 4 ? Encoding.ASCII.GetString(head, 0, 4) : "";
                bool candidate = stamp == "NARC" || stamp == "GPC1" || stamp == "GPC2" || extension == ".pac" ||
                    (extension == ".dat" && read >= 80 && LooksLikePac(head));
                if (!candidate) continue;
                files++;
                try
                {
                    DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(path), path);
                    containers++;
                    members += view.Members;
                    named += view.NamedMembers;
                    if (!kinds.ContainsKey(view.Kind)) kinds[view.Kind] = 0;
                    kinds[view.Kind]++;
                    foreach (DqixArchiveMember member in view.MemberList)
                    {
                        if (member.Decoded) decoded++;
                        if (member.Named)
                            foreach (char character in member.Name) if (character > 127) { nonAscii++; break; }
                        if (member.Data != null && member.Data.Length >= 4)
                        {
                            string inner = Encoding.ASCII.GetString(member.Data, 0, 4);
                            if (inner == "BCA0" || inner == "BTA0" || inner == "BTP0" || inner == "BMA0") animations++;
                        }
                    }
                }
                catch (Exception error)
                {
                    refusals++;
                    Console.Out.WriteLine("REFUSED " + path.Substring(root.Length).TrimStart('\\', '/') + ": " + error.Message);
                }
            }
            Console.Out.WriteLine("candidate files: " + files);
            Console.Out.WriteLine("containers read: " + containers);
            Console.Out.WriteLine("members: " + members + "; named: " + named + "; decoded: " + decoded + "; animation members: " + animations);
            Console.Out.WriteLine("non-ASCII member names: " + nonAscii);
            Console.Out.WriteLine("refused: " + refusals);
            foreach (KeyValuePair<string, int> kind in kinds) Console.Out.WriteLine("kind " + kind.Key + ": " + kind.Value);
            return refusals == 0 ? 0 : 4;
        }

        // A real model through the pinned Apicula binary. The source is copied into a Staging folder,
        // the output is a fresh folder beside it, and the converter's own logs land in that Staging
        // folder. No part of this path reads or writes the system TEMP folder.
        static int ApiculaProbe(string model, string[] args)
        {
            if (!File.Exists(model)) { Console.Error.WriteLine("No model at " + model); return 2; }
            WorkspaceResolution resolved = Open(args, true);
            string converter = DqixRuntimeLayout.FindConverter(resolved.Workspace, AppDomain.CurrentDomain.BaseDirectory);
            if (String.IsNullOrEmpty(converter)) { Console.Error.WriteLine("No Apicula converter in the workspace or beside the app."); return 3; }
            string stage = DqixRuntimeLayout.NewStage("apicula");
            string source = Path.Combine(stage, Path.GetFileName(model));
            File.Copy(model, source);
            string output = Path.Combine(stage, "converted");
            Console.Out.WriteLine("converter: " + converter);
            Console.Out.WriteLine("stage: " + stage);
            DqixModelResources.ConvertBounded(converter, source, null, output, CancellationToken.None, delegate(string message) { Console.Out.WriteLine("apicula: " + message); });
            string[] files = Directory.Exists(output) ? Directory.GetFiles(output) : new string[0];
            long bytes = 0;
            foreach (string file in files) bytes += new FileInfo(file).Length;
            Console.Out.WriteLine("converted: " + files.Length + " file(s), " + bytes + " byte(s)");
            return files.Length > 0 ? 0 : 4;
        }

        // The activation pointer is the whole-generation switch. It is written only for a build that
        // has a checkpoint, and a failed attempt for another build leaves the earlier pointer byte for
        // byte. This mode proves that rule on two small mock builds without a ROM.
        static int ActivationProbe(string scope, string[] args)
        {
            string a = Value(args, "-BuildA"), b = Value(args, "-BuildB");
            if (String.IsNullOrEmpty(a) || String.IsNullOrEmpty(b)) { Console.Error.WriteLine("-BuildA and -BuildB are required."); return 2; }
            string pointer = Path.Combine(scope, PreparationTransaction.PointerName);
            string rom = new string('a', 64);
            Func<string, string> checkpoint = delegate(string build) { return Path.Combine(build, StageTable.CheckpointDirectory, PreparationTransaction.CheckpointName); };
            Func<string, string> hash = delegate(string file) { using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create()) using (FileStream stream = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); };
            string first = PreparationTransaction.Activate(scope, a, rom, hash(checkpoint(a)));
            string afterFirst = File.ReadAllText(pointer);
            Console.Out.WriteLine("activated A: " + Path.GetFileName(first));
            Console.Out.WriteLine("pointer names A: " + afterFirst.Contains(Path.GetFileName(a)));
            string bCheckpoint = checkpoint(b);
            string bHash = File.Exists(bCheckpoint) ? hash(bCheckpoint) : new string('0', 64);
            try
            {
                PreparationTransaction.Activate(scope, b, rom, bHash);
                Console.Out.WriteLine("failed attempt did not fail");
                return 1;
            }
            catch (Exception error)
            {
                Console.Out.WriteLine("failed activation: " + error.GetType().Name + ": " + error.Message);
            }
            string afterFailed = File.ReadAllText(pointer);
            Console.Out.WriteLine("pointer still names A: " + afterFailed.Contains(Path.GetFileName(a)));
            Console.Out.WriteLine("pointer unchanged: " + String.Equals(afterFirst, afterFailed, StringComparison.Ordinal));
            Directory.CreateDirectory(Path.GetDirectoryName(checkpoint(b)));
            File.WriteAllText(checkpoint(b), "{\"SchemaVersion\":1,\"Status\":\"validated\"}");
            string second = PreparationTransaction.Activate(scope, b, rom, hash(checkpoint(b)));
            Console.Out.WriteLine("activated B: " + Path.GetFileName(b) + " -> " + Path.GetFileName(second));
            Console.Out.WriteLine("pointer names B: " + File.ReadAllText(pointer).Contains(Path.GetFileName(b)));
            Console.Out.WriteLine("A still exists: " + File.Exists(checkpoint(a)));
            return 0;
        }

        // The PAC record shape, used only to decide whether a `.dat` should be tried as a PAC.
        static bool LooksLikePac(byte[] head)
        {
            uint size = BitConverter.ToUInt32(head, 68);
            uint step = BitConverter.ToUInt32(head, 72);
            return BitConverter.ToUInt32(head, 64) == 80 && size <= Int32.MaxValue && step == ((80u + size + 15u) & ~15u);
        }

        static int ArchiveProbe(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            DqixArchiveView view = DqixArchiveView.Read(bytes, path);
            Console.Out.WriteLine("kind: " + view.Kind);
            Console.Out.WriteLine("members: " + view.Members);
            Console.Out.WriteLine("named: " + view.NamedMembers);
            foreach (DqixArchiveMember member in view.MemberList)
                Console.Out.WriteLine("member " + member.Index.ToString(CultureInfo.InvariantCulture) + " " +
                    (member.Named ? member.Name : "-") + " " + member.Length.ToString(CultureInfo.InvariantCulture) +
                    " " + (member.Signature ?? "") + " " + (member.Decoded ? "decoded" : "stored"));
            return 0;
        }

        // One workspace for the whole process. Every mode that needs one comes through here, so the
        // folder is chosen once, its contract is read once, and the runtime layout is configured once.
        static WorkspacePaths Paths;

        static WorkspaceResolution Open(string[] args, bool headless)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            string root = resolved.Workspace;
            if (String.IsNullOrEmpty(root))
            {
                if (headless)
                {
                    // A single file cannot be sure where its host unpacked itself without a workspace to
                    // redirect the next start, so this mode stops instead of working from system TEMP.
                    string extra = IsBundle() && DqixRuntimeLayout.ExtractionBase() == null
                        ? " This build runs from one file and has no extraction base yet: start it through the launcher (DQIXAssetExplorer.exe) or set DOTNET_BUNDLE_EXTRACT_BASE_DIR into the workspace."
                        : String.Empty;
                    throw new InvalidOperationException("No workspace was chosen. Pass -Workspace <folder>. The application never writes to AppData or to the system TEMP folder." + extra);
                }
                using (FolderBrowserDialog pick = new FolderBrowserDialog())
                {
                    pick.Description = "Choose the folder DQIX Asset Explorer keeps its data in.";
                    pick.UseDescriptionForTitle = true;
                    if (pick.ShowDialog() != DialogResult.OK || String.IsNullOrEmpty(pick.SelectedPath))
                        throw new InvalidOperationException("No workspace was chosen, so there is nowhere to keep application data.");
                    root = pick.SelectedPath;
                    resolved.Source = "folder-picker";
                }
            }
            WorkspacePaths paths = DqixWorkspaceContract.Inspect(root);
            DqixRuntimeLayout.Configure(paths.Root);
            DqixMovieTools.UseWorkspace(paths.Root);
            DqixMovieTools.ExtraRoots.Clear();
            DqixMovieTools.ExtraRoots.AddRange(DqixRuntimeLayout.ExtractionFolders());
            // Temporary work left by a crashed run goes now, before anything new is staged.
            DqixRuntimeLayout.SweepStaging();
            Paths = paths;
            resolved.Workspace = paths.Root;
            return resolved;
        }

        // A report or a picture of a diagnostic run belongs to the workspace, never beside the exe and
        // never in the system TEMP folder.
        static string DiagnosticFile(string name)
        {
            if (Paths == null) throw new InvalidOperationException("No workspace is configured.");
            Directory.CreateDirectory(Paths.Diagnostics);
            return Path.Combine(Paths.Diagnostics, name);
        }

        static string DiagnosticFolder(string name)
        {
            if (Paths == null) throw new InvalidOperationException("No workspace is configured.");
            string folder = Path.Combine(Paths.Diagnostics, name);
            Directory.CreateDirectory(folder);
            return folder;
        }

        static int Run(string[] args, bool validateOnly, bool selfCheck)
        {
            // The build writes its own preparation manifest into the build folder. It needs no workspace,
            // and a build must never open a folder dialog or wait on a window, so it is answered first.
            string manifestOut = Value(args, "-WritePreparationManifest");
            if (!String.IsNullOrEmpty(manifestOut))
            {
                string prep = Path.Combine(SourceRoot(args), "src", "DqixDesktop", "Preparation");
                if (!Directory.Exists(prep)) prep = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Preparation");
                StageManifest manifest = StageManifest.Write(manifestOut, SourceRoot(args), prep);
                Console.Out.WriteLine("Manifest: " + StageManifest.PathIn(manifestOut) + " (" + manifest.Stages.Count.ToString(CultureInfo.InvariantCulture) + " stages)");
                return 0;
            }
            // Adoption writes one file, workspace.json, into a workspace that is already prepared. It
            // moves nothing, and it is the only way the contract file appears.
            if (HasSwitch(args, "-AdoptWorkspace"))
            {
                string adoptRoot = Value(args, "-Workspace");
                if (String.IsNullOrEmpty(adoptRoot)) adoptRoot = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
                if (String.IsNullOrEmpty(adoptRoot))
                {
                    Console.Error.WriteLine("adopt: -Workspace <folder> is required.");
                    return 2;
                }
                if (!Directory.Exists(adoptRoot))
                {
                    Console.Error.WriteLine("adopt: the folder is not there: " + adoptRoot);
                    return 2;
                }
                bool existed = File.Exists(Path.Combine(Path.GetFullPath(adoptRoot), DqixWorkspaceContract.FileName));
                WorkspacePaths adopted = DqixWorkspaceContract.Adopt(adoptRoot);
                Console.Out.WriteLine("workspace: " + adopted);
                Console.Out.WriteLine("workspace.json: " + (existed ? "already there, left as it is" : "written"));
                foreach (KeyValuePair<string, string> pair in adopted.Mapped)
                    Console.Out.WriteLine("  " + pair.Key + ": " + pair.Value);
                return 0;
            }
            WorkspaceResolution resolved = Open(args, validateOnly || selfCheck);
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
                    ? DiagnosticFile("repair-dialog.png")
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
                using (RomPicker picker = new RomPicker(SourceRoot(args), resolved.Workspace))
                {
                    picker.ShowDialog();
                    if (String.IsNullOrEmpty(picker.PreparedBuildDirectory)) return 2;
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
            WorkspaceResolution resolved = Open(args, true);
            CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
            string reportPath = Value(args, "-Report");
            if (String.IsNullOrEmpty(reportPath)) reportPath = DiagnosticFile("SELFTEST.txt");
            string pictures = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(pictures)) pictures = DiagnosticFolder("selftest-pictures");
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
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = DiagnosticFolder("catalog-probe");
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
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string family = (Value(args, "-FamilyProbe") ?? String.Empty).ToLowerInvariant();
            string folder = Value(args, "-Out");
            if (String.IsNullOrEmpty(folder)) folder = Path.Combine(Paths.Diagnostics, "family-" + family);
            // The same destination guard every exporter uses: a new folder, no link, no protected root.
            DqixExportRules.RequireNewFolder(folder);
            // The glTF exporter makes its own fresh folder, so it is called before this one is made.
            if (family == "model") return ModelFamilyProof(Value(args, "-Input"), folder);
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

        // Model: the real glTF exporter (the one the Model tab uses) on a model file named by -Input.
        // The folder must be new and link-free; DqixGltfExport enforces that again for itself.
        static int ModelFamilyProof(string input, string folder)
        {
            if (String.IsNullOrEmpty(input) || !File.Exists(input)) { Console.Error.WriteLine("No model at " + input); return 3; }
            DqixGltfExport.Result result = DqixGltfExport.Export(input, null, folder);
            Console.Out.WriteLine("model " + input + ": " + result.Summary);
            Console.Out.WriteLine("wrote " + result.GltfPath + " (" + result.GltfBytes + " B) and " + result.BinPath + " (" + result.BinBytes + " B), images " + result.Images);
            return File.Exists(result.GltfPath) ? 0 : 1;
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
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string csvPath = Value(args, "-Out");
            if (String.IsNullOrEmpty(csvPath)) csvPath = DiagnosticFile("whole-rom-coverage.csv");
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
            byte[] buffer = new byte[4];
            int scanned = 0;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                foreach (DqixAllFileEntry entry in entries)
                {
                    if (++scanned % 20000 == 0) { Console.Out.WriteLine("scanned " + scanned); Console.Out.Flush(); }
                    string family = CoverageFamily(entry.RelativePath);
                    string hash;
                    string signature;
                    try
                    {
                        // Streamed, never whole: one huge file must not stop the pass or spike memory.
                        using (FileStream stream = new FileStream(entry.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            int read = stream.Read(buffer, 0, 4);
                            byte[] head = new byte[read];
                            Array.Copy(buffer, head, read);
                            signature = SignatureOf(head);
                            stream.Position = 0;
                            hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", String.Empty).ToLowerInvariant();
                        }
                    }
                    catch (IOException) { hash = "unreadable"; signature = "unreadable"; }
                    catch (UnauthorizedAccessException) { hash = "unreadable"; signature = "unreadable"; }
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
                string family = CoverageFamily(entry.RelativePath);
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

        // One long operation on its own thread. The measured acknowledgement is the time from the
        // cancel request to the operation's own stop: the token observed, the child killed, the loop
        // left. Files are counted after the stop, so a partial write is named, not assumed absent.
        static string SweepRun(string name, int afterMilliseconds, Action<CancellationToken> work, Func<int> left)
        {
            CancellationTokenSource source = new CancellationTokenSource();
            Exception error = null;
            long stopped = 0;
            bool finished = false;
            Thread thread = new Thread(delegate()
            {
                try { work(source.Token); }
                catch (OperationCanceledException) { }
                catch (Exception failure) { error = failure; }
                finally { System.Threading.Interlocked.Exchange(ref stopped, DateTime.UtcNow.Ticks); finished = true; }
            });
            thread.IsBackground = true;
            // The listing before the work and the listing after it are both printed, so "no partial
            // file" is a comparison of two counts, not an assumption.
            int before = left();
            DateTime started = DateTime.UtcNow;
            thread.Start();
            Thread.Sleep(afterMilliseconds);
            bool running = !finished;
            DateTime asked = DateTime.UtcNow;
            if (running) source.Cancel();
            if (!thread.Join(30000)) return name + "|ack=timeout|state=hung|before=" + before + "|after=" + left() + "|left=" + left() + "|total=-1";
            long endTicks = System.Threading.Interlocked.Read(ref stopped);
            long ack = running ? (long)(new DateTime(endTicks, DateTimeKind.Utc) - asked).TotalMilliseconds : -1;
            string state = error != null ? "failed:" + error.GetType().Name : running ? "cancelled" : "completed";
            int after = left();
            string line = name + "|ack=" + ack + "|state=" + state + "|before=" + before + "|after=" + after + "|left=" + after +
                "|total=" + (long)(new DateTime(endTicks, DateTimeKind.Utc) - started).TotalMilliseconds;
            if (error != null) line += "|error=" + error.Message.Replace("\r", " ").Replace("\n", " ");
            return line;
        }

        // An operation with no token. It is run whole, and its own duration is the acknowledgement a
        // caller would get: a stop cannot arrive before the work ends.
        static string SweepWhole(string name, Action work)
        {
            DateTime started = DateTime.UtcNow;
            string state = "completed";
            try { work(); }
            catch (Exception failure) { state = "failed:" + failure.GetType().Name; }
            long total = (long)(DateTime.UtcNow - started).TotalMilliseconds;
            string line = name + "|ack=" + total + "|state=" + state + "|before=0|after=0|left=0|total=" + total;
            return line;
        }

        static int CountFiles(string folder)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            return Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length;
        }

        // Data files only: the report a stopped export leaves is a record, not partial output.
        static int CountDataFiles(string folder)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            int count = 0;
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                if (!String.Equals(Path.GetFileName(file), "export-report.json", StringComparison.OrdinalIgnoreCase)) count++;
            return count;
        }

        static DqixRow[] ReadCsvRows(string path)
        {
            using (StreamReader reader = new StreamReader(path))
            {
                List<string[]> lines = new List<string[]>(DqixViewerStartup.Csv(reader, CancellationToken.None));
                if (lines.Count < 2) return new DqixRow[0];
                string[] header = lines[0];
                List<DqixRow> rows = new List<DqixRow>();
                for (int i = 1; i < lines.Count; i++)
                {
                    DqixRow row = new DqixRow();
                    for (int c = 0; c < header.Length; c++) row[header[c]] = c < lines[i].Length ? lines[i][c] : "";
                    rows.Add(row);
                }
                return rows.ToArray();
            }
        }

        static string FindTexturePng(string workspace)
        {
            foreach (string path in Directory.EnumerateFiles(workspace, "*.png", SearchOption.AllDirectories))
            {
                string lower = path.ToLowerInvariant();
                if (lower.Contains("thumbnail")) continue;
                if (lower.Contains("texture_library")) return path;
            }
            return null;
        }

        // The largest file of a kind, so a stop can land inside a copy or a render that is not
        // already finished before the request.
        static string FindLargeFile(string workspace, string pattern, long minimumBytes)
        {
            string found = null; long size = minimumBytes;
            foreach (string path in Directory.EnumerateFiles(workspace, pattern, SearchOption.AllDirectories))
            {
                long length;
                try { length = new FileInfo(path).Length; } catch (IOException) { continue; }
                if (length < size) continue;
                found = path; size = length;
            }
            return found;
        }

        static string FindTextureLibrary(string workspace)
        {
            foreach (string path in Directory.GetFiles(workspace, "assets.csv", SearchOption.AllDirectories))
            {
                if (!path.ToLowerInvariant().Contains("texture_library")) continue;
                string folder = Path.GetDirectoryName(path);
                if (File.Exists(Path.Combine(folder, "occurrences.csv"))) return folder;
            }
            return null;
        }

        static bool Within(string root, string path)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\', '/');
            string top = Path.GetFullPath(root).TrimEnd('\\', '/');
            return String.Equals(full, top, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        // Every writer the texture paths use, with the path it wrote printed. A destination that passes
        // through a junction is refused, so derived texture data cannot leave the workspace unseen.
        static int TextureWriteProbe(string[] args, string folder)
        {
            WorkspaceResolution resolved = Open(args, true);
            string workspace = Path.GetFullPath(resolved.Workspace);
            string source = FindTexturePng(workspace);
            if (source == null) { Console.Error.WriteLine("No library PNG under the workspace: " + workspace); return 3; }
            folder = Path.GetFullPath(folder);
            Console.Out.WriteLine("source: " + source);
            if (HasSwitch(args, "-Junction"))
            {
                try { DqixTextureCatalog.Thumbnail(source, folder, 160); }
                catch (IOException error) { Console.Out.WriteLine("refused: " + error.Message); return 0; }
                catch (UnauthorizedAccessException error) { Console.Out.WriteLine("refused: " + error.Message); return 0; }
                Console.Out.WriteLine("wrote-through: " + folder);
                return 4;
            }
            if (!Within(workspace, folder)) { Console.Error.WriteLine("The probe writes only inside the workspace: " + folder); return 2; }
            Directory.CreateDirectory(folder);
            string thumbnail = Path.Combine(folder, "thumb.png");
            DqixTextureCatalog.Thumbnail(source, thumbnail, 160);
            Console.Out.WriteLine("wrote: " + thumbnail);
            string derived = Path.Combine(folder, "derived.png");
            File.Copy(source, derived, false);
            Console.Out.WriteLine("wrote: " + derived);
            string derivedThumbnail = Path.Combine(folder, "derived-thumb.png");
            DqixTextureCatalog.Thumbnail(derived, derivedThumbnail, 64);
            Console.Out.WriteLine("wrote: " + derivedThumbnail);
            string library = FindTextureLibrary(workspace);
            if (library != null)
            {
                DqixRow[] assets = ReadCsvRows(Path.Combine(library, "assets.csv"));
                DqixRow[] occurrences = ReadCsvRows(Path.Combine(library, "occurrences.csv"));
                List<string> ids = new List<string>();
                foreach (DqixRow row in assets) { string id = row.Get("AssetId"); if (!String.IsNullOrEmpty(id) && ids.Count < 5) ids.Add(id); }
                string parent = Path.Combine(workspace, "Exports", "texture-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(parent);
                DqixTextureExportResult result = DqixTextureExport.Export(assets, occurrences, library, ids.ToArray(), parent, null, null);
                Console.Out.WriteLine("exported: " + result.AssetCount + " asset(s) to " + result.OutputDirectory);
            }
            else Console.Out.WriteLine("export skipped: no texture library manifest under the workspace");
            return 0;
        }

        // Starts each long operation, asks it to stop, and prints the measured acknowledgement and the
        // files it left. An operation with no token is named as a gap, not counted as a pass.
        static int CancelSweep(string[] args)
        {
            WorkspaceResolution resolved = Open(args, true);
            string workspace = Path.GetFullPath(resolved.Workspace);
            int after = 400;
            if (!Int32.TryParse(Value(args, "-CancelAfter"), out after) || after < 50) after = 400;
            string root = Path.Combine(workspace, "Staging", "cancel-sweep-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            List<string> cleanup = new List<string>();
            cleanup.Add(root);
            // The worst stop of each operation in this run. A stop above 250 ms is a known limit
            // only when the operating system blocks the call; it is printed, never hidden.
            Dictionary<string, long> worst = new Dictionary<string, long>();
            Action<string> emit = delegate(string line)
            {
                Console.Out.WriteLine("RESULT|" + line);
                string[] parts = line.Split('|');
                long ack;
                if (parts.Length < 2 || !parts[1].StartsWith("ack=") || !Int64.TryParse(parts[1].Substring(4), out ack)) return;
                long old;
                if (ack < 0) return;
                if (!worst.TryGetValue(parts[0], out old) || ack > old) worst[parts[0]] = ack;
                if (ack > 250) Console.Out.WriteLine("OVER|" + parts[0] + "|" + ack + "|above 250 ms");
            };
            Console.Out.WriteLine("root: " + root);
            try
            {

            emit(SweepRun("catalog", after, delegate(CancellationToken token) {
                DqixCatalogLoad.Build(workspace, delegate { return token.IsCancellationRequested; });
            }, delegate { return 0; }));

            string rom = Value(args, "-RomPath");
            if (!String.IsNullOrEmpty(rom) && File.Exists(rom))
            {
                string prepare = Path.Combine(root, "prepare");
                Directory.CreateDirectory(prepare);
                emit(SweepRun("preparation", after, delegate(CancellationToken token) {
                    PrepareService.Run(SourceRoot(args), rom, prepare, token, delegate(string message) { });
                }, delegate { return 0; }));
            }
            else Console.Out.WriteLine("SKIP|preparation|no -RomPath");

            string model = Value(args, "-Model");
            string converter = DqixRuntimeLayout.FindConverter(workspace, AppDomain.CurrentDomain.BaseDirectory);
            if (!String.IsNullOrEmpty(model) && File.Exists(model) && converter != null)
            {
                string stage = DqixRuntimeLayout.NewStage("cancel-sweep");
                cleanup.Add(stage);
                string source = Path.Combine(stage, Path.GetFileName(model));
                File.Copy(model, source);
                string output = Path.Combine(stage, "converted");
                emit(SweepRun("extraction", Math.Max(50, after / 8), delegate(CancellationToken token) {
                    DqixModelResources.ConvertBounded(converter, source, null, output, token, delegate(string message) { });
                }, delegate { return CountFiles(output); }));
            }
            else Console.Out.WriteLine("SKIP|extraction|no -Model or no converter");

            string dae = Value(args, "-Dae");
            if (!String.IsNullOrEmpty(dae) && File.Exists(dae))
            {
                emit(SweepRun("model-decode", after, delegate(CancellationToken token) {
                    DqixModelGeometry.Read(dae, token);
                }, delegate { return 0; }));
            }
            else Console.Out.WriteLine("GAP|model-decode|no -Dae to decode in process");

            string movie = Value(args, "-Movie");
            if (!String.IsNullOrEmpty(movie) && File.Exists(movie))
            {
                string movieFolder = Path.Combine(root, "movie");
                Directory.CreateDirectory(movieFolder);
                emit(SweepRun("video", after, delegate(CancellationToken token) {
                    DqixMovieTools.ExportMp4(movie, Path.Combine(movieFolder, "sweep.mp4"), token);
                }, delegate { return CountFiles(movieFolder); }));
            }
            else Console.Out.WriteLine("SKIP|video|no -Movie");

            string library = FindTextureLibrary(workspace);
            if (library != null)
            {
                DqixRow[] assets = ReadCsvRows(Path.Combine(library, "assets.csv"));
                DqixRow[] occurrences = ReadCsvRows(Path.Combine(library, "occurrences.csv"));
                List<string> allIds = new List<string>();
                foreach (DqixRow row in assets) { string id = row.Get("AssetId"); if (!String.IsNullOrEmpty(id)) allIds.Add(id); }
                string parent = Path.Combine(workspace, "Exports", "cancel-sweep-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(parent);
                cleanup.Add(parent);
                emit(SweepRun("texture-export", after, delegate(CancellationToken token) {
                    DqixTextureExport.Export(assets, occurrences, library, allIds.ToArray(), parent, null, delegate { return token.IsCancellationRequested; });
                }, delegate { return CountDataFiles(parent); }));
                // The one file a stop may leave is the record, not asset data. Empty folders are gone.
                string state = "no-folder";
                foreach (string child in Directory.GetDirectories(parent))
                {
                    bool onlyReport = Directory.GetDirectories(child).Length == 0
                        && Directory.GetFiles(child).Length == 1
                        && File.Exists(Path.Combine(child, "export-report.json"));
                    state = onlyReport ? "report-only" : "other-files";
                }
                Console.Out.WriteLine("NOTE|texture-export|a stop leaves no asset files; the report stays");
                Console.Out.WriteLine("CHECK|texture-export|" + state);
            }
            else Console.Out.WriteLine("SKIP|texture-export|no texture library manifest");

            List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
            foreach (string path in Directory.EnumerateFiles(workspace, "str_*.bin", SearchOption.AllDirectories))
            {
                if (rows.Count >= 20000) break;
                try { rows.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (Exception) { }
            }
            if (rows.Count > 0)
            {
                // Enough rows that the export cannot finish before the stop arrives.
                List<DqixGameplayRow> many = new List<DqixGameplayRow>();
                for (int i = 0; i < 20000; i++) many.Add(rows[i % rows.Count]);
                rows = many;
                string gameplay = Path.Combine(root, "gameplay");
                emit(SweepRun("gameplay-export", Math.Max(50, after / 4), delegate(CancellationToken token) {
                    DqixGameplayData.Export(rows, gameplay, "gameplay", delegate { return token.IsCancellationRequested; });
                }, delegate { return CountFiles(gameplay); }));
            }
            else Console.Out.WriteLine("SKIP|gameplay-export|no text tables");

            string png = FindTexturePng(workspace);
            if (png != null)
            {
                emit(SweepWhole("texture-decode", delegate { DqixTextureCatalog.Read(png); }));
                string thumbnail = Path.Combine(root, "thumb.png");
                emit(SweepWhole("thumbnail", delegate { DqixTextureCatalog.Thumbnail(png, thumbnail, 160); }));
            }
            else Console.Out.WriteLine("SKIP|texture-decode|no texture PNG");

            // Audio WAV render: a stop leaves no file, because the WAV is written after the render.
            // Prefer the prepared sound folder: staging copies of other archives are not SDAT files.
            string sdat = FindLargeFile(Path.Combine(workspace, "UNPACKED", "data", "data", "sound"), "*.sdat", 4L * 1024 * 1024);
            if (sdat == null) sdat = FindLargeFile(workspace, "*.sdat", 4L * 1024 * 1024);
            DqixSseq audioSequence = null; byte[] audioBytes = null; DqixSdatArchive audioArchive = null; int audioBank = -1;
            if (sdat != null)
            {
                // The archive is read before the sweep, so the measured stop lands in the render loop
                // and not in the one-time file read.
                try
                {
                    audioBytes = File.ReadAllBytes(sdat);
                    audioArchive = DqixSdat.Read(audioBytes, sdat);
                    // Retail files keep a leading unused row (offset 0) in every list, so the first
                    // used sequence is not always index 0.
                    int index = -1;
                    int count = DqixSdatIndex.ListFileIds(audioBytes, 0).Length;
                    for (int i = 0; i < count; i++)
                    {
                        try { int found = DqixSdatIndex.SequenceBank(audioBytes, i); if (found >= 0) { index = i; audioBank = found; break; } }
                        catch (InvalidDataException) { }
                    }
                    if (index >= 0) audioSequence = DqixSseq.ReadSdatSequence(audioBytes, index, sdat);
                }
                catch (InvalidDataException) { }
            }
            if (audioSequence != null)
            {
                string audioFolder = Path.Combine(root, "audio");
                Directory.CreateDirectory(audioFolder);
                emit(SweepRun("audio-render", after, delegate(CancellationToken token) {
                    DqixSequenceAudio.RenderFullWav(audioBytes, audioArchive, audioSequence, audioBank, token);
                }, delegate { return CountFiles(audioFolder); }));
            }
            else Console.Out.WriteLine("SKIP|audio-render|no -Sdat and no large SDAT");

            // glTF export: a stop deletes the fresh folder it made.
            string gltfModel = Value(args, "-GltfModel");
            if (String.IsNullOrEmpty(gltfModel)) gltfModel = model;
            if (!String.IsNullOrEmpty(gltfModel) && File.Exists(gltfModel))
            {
                string gltfFolder = Path.Combine(root, "gltf");
                emit(SweepRun("gltf-export", Math.Max(20, after / 20), delegate(CancellationToken token) {
                    DqixGltfExport.Export(gltfModel, null, gltfFolder, token);
                }, delegate { return CountFiles(gltfFolder); }));
            }
            else Console.Out.WriteLine("SKIP|gltf-export|no -GltfModel and no -Model");

            // Font mask package: the extract runs first, so the stop lands in the PNG write.
            string unpacked = Path.Combine(workspace, "UNPACKED");
            if (Directory.Exists(Path.Combine(unpacked, "data", "data", "pack_lv5")))
            {
                DqixFontMaskExtractor.FontMaskLibrary fontLibrary = null;
                try { fontLibrary = DqixFontMaskExtractor.Extract(unpacked, Path.Combine(root, "font-extract")); }
                catch (InvalidDataException) { }
                if (fontLibrary != null)
                {
                    string fontFolder = Path.Combine(root, "font-package");
                    emit(SweepRun("font-export", Math.Max(100, after / 2), delegate(CancellationToken token) {
                        DqixFontMaskExtractor.WritePackage(fontLibrary, fontFolder, token);
                    }, delegate { return CountFiles(fontFolder); }));
                }
                else Console.Out.WriteLine("SKIP|font-export|font sources did not parse");
            }
            else Console.Out.WriteLine("SKIP|font-export|no UNPACKED font sources");

            // Package member: a stop deletes the copied part file.
            string member = FindLargeFile(workspace, "*.narc", 8L * 1024 * 1024);
            if (member == null) member = FindLargeFile(workspace, "*.sdat", 8L * 1024 * 1024);
            if (member != null)
            {
                string packageFolder = Path.Combine(root, "package");
                Directory.CreateDirectory(packageFolder);
                emit(SweepRun("package-export", Math.Max(20, after / 10), delegate(CancellationToken token) {
                    DqixAllFiles.CopyVerified(member, Path.Combine(packageFolder, Path.GetFileName(member)), token);
                }, delegate { return CountFiles(packageFolder); }));
            }
            else Console.Out.WriteLine("SKIP|package-export|no large member to copy");

            // Map writer: the same checkpoint build and options the -MapGeometry command uses.
            string mapId = Value(args, "-MapId");
            if (!String.IsNullOrEmpty(mapId))
            {
                DqixModelOptions mapOptions = MapOptionsFor(workspace, args);
                if (mapOptions == null) Console.Out.WriteLine("SKIP|map-export|no prepared checkpoint");
                else
                {
                    // The build itself is protected; Exports is the one folder the contract allows.
                    string mapParent = Path.Combine(workspace, "Exports", "cancel-sweep-map-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(mapParent);
                    cleanup.Add(mapParent);
                    string mapFolder = Path.Combine(mapParent, "map");
                    emit(SweepRun("map-export", Math.Max(100, after), delegate(CancellationToken token) {
                        DqixMapGeometryExport.Export(mapOptions, mapId, mapFolder, token);
                    }, delegate { return CountFiles(mapFolder); }));
                }
            }
            else Console.Out.WriteLine("SKIP|map-export|no -MapId");

            foreach (KeyValuePair<string, long> pair in worst)
                Console.Out.WriteLine("WORST|" + pair.Key + "|" + pair.Value);
            }
            finally
            {
                // The sweep is a test tool: it removes its own staging and export folders, so a run
                // leaves the workspace as it found it.
                foreach (string folder in cleanup)
                {
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return 0;
        }

        // Starts each expensive operation on its worker, is asked to cancel after a short wait, and
        // reports the timer ticks that the window answered while the work ran.
        static int CancelProbe(string[] args)
        {
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = DiagnosticFolder("cancel-probe");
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
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = DiagnosticFolder("worker-probe");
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
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            string folder = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(folder)) folder = DiagnosticFolder("gameplay-probe");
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
            options.ConverterPath = DqixRuntimeLayout.FindConverter(options.Workspace, options.CodeDirectory);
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

        // The checkpoint build that holds the map files, with the same protection the command applies.
        static DqixModelOptions MapOptionsFor(string workspace, string[] args)
        {
            string build = null;
            Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(workspace);
            if (located != null)
            {
                Dictionary<string, object> checkpoint = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(located.Checkpoint)) as Dictionary<string, object>;
                object recorded;
                build = checkpoint != null && checkpoint.TryGetValue("DataWorkspace", out recorded) && recorded != null ? Convert.ToString(recorded, CultureInfo.InvariantCulture) : null;
                if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) build = Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint));
            }
            // The sweep may run on a prepared build whose checkpoint was not activated (this machine's
            // build has none). Its own UNPACKED tree is then the data workspace.
            if (String.IsNullOrEmpty(build) && Directory.Exists(Path.Combine(workspace, "UNPACKED"))) build = workspace;
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) return null;
            try { ProtectExports(workspace, AppDomain.CurrentDomain.BaseDirectory, Value(args, "-RomPath"), build); }
            catch (InvalidOperationException) { }
            return ModelOptionsFor(build, AppDomain.CurrentDomain.BaseDirectory);
        }

        static int MapGeometry(string[] args, string mapId)
        {
            WorkspaceResolution resolved = Open(args, true);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            Console.Out.WriteLine("STAGE " + stageName + " " + status);
            return 0;
        }

        static int StageCandidates(string buildDirectory, string[] args)
        {
            string sourceRoot = Value(args, "-SourceRoot");
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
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
            // The workspace is protected as managed source data, except the one folder the contract
            // sets aside for the user's exports. Without this exception the Exports folder could not
            // be used at all, because it is inside the protected workspace.
            DqixExportRules.AllowFolder(Path.Combine(workspace, "Exports"));
            DqixExportRules.ProtectFolder(workspace);
            DqixExportRules.ProtectFolder(Path.Combine(workspace, "VIEWER_USER_DATA"));
            DqixExportRules.ProtectFolder(codeDirectory);
            if (!String.IsNullOrEmpty(buildDirectory)) DqixExportRules.ProtectFolder(buildDirectory);
            if (!String.IsNullOrEmpty(romPath)) DqixExportRules.ProtectFile(romPath);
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
