using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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
        /// <summary>Started at process entry, so a cold-start measure includes argument parsing and workspace resolution.</summary>
        static System.Diagnostics.Stopwatch processClock;

        /// <summary>
        /// Every refusal a user can cause is one plain sentence that names the path, with no stack trace.
        /// A read-only export folder, a folder already in use, a missing contract file and an unreadable
        /// checkpoint are ordinary situations, not defects, so they print a sentence and stop.
        /// </summary>
        static int Refuse(Exception error, string[] args)
        {
            return SayRefusal(RefusalSentence(error, args), error);
        }

        /// <summary>The plain sentence a refusal shows: the path, what is wrong and the next step.</summary>
        static string RefusalSentence(Exception error, string[] args)
        {
            DqixViewerStartup.PrivateRuleUnavailableException privacy = error as DqixViewerStartup.PrivateRuleUnavailableException;
            if (privacy != null) return privacy.Message;
            string path = RefusalPath(error, args);
            string sentence;
            if (error is UnauthorizedAccessException)
            {
                // A denied read names an existing file; a denied write names a folder.
                sentence = File.Exists(path)
                    ? "Cannot read " + path + ". Access is denied. Choose a file or folder you can read, then run again."
                    : "Cannot write to " + path + ". That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again.";
            }
            else if (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                // A refusal raised by this program already says which preparation input is missing and
                // why it matters; keep its words instead of replacing them with the generic sentence.
                // A framework file read says "Could not find ..." and keeps the generic refusal.
                string detail = error.Message ?? String.Empty;
                bool explained = detail.Length > 0
                    && !detail.StartsWith("Could not find ", StringComparison.OrdinalIgnoreCase)
                    && !detail.StartsWith("The system cannot find ", StringComparison.OrdinalIgnoreCase);
                if (explained)
                {
                    sentence = detail;
                    FileNotFoundException missing = error as FileNotFoundException;
                    string missingPath = missing == null ? null : missing.FileName;
                    if (!String.IsNullOrEmpty(missingPath) && detail.IndexOf(missingPath, StringComparison.OrdinalIgnoreCase) < 0)
                        sentence += " Missing file: " + missingPath + ".";
                }
                else
                    sentence = "Cannot read " + path + ". The file or folder is missing. Choose a prepared workspace that still holds it, then run again.";
            }
            else if ((error.Message ?? "").IndexOf("already holds files", StringComparison.OrdinalIgnoreCase) >= 0)
                sentence = "Cannot write to " + path + ". It already holds files. Choose an empty folder, then run again.";
            else if ((error.Message ?? "").IndexOf("Reparse-point path rejected", StringComparison.Ordinal) >= 0)
                sentence = "Cannot use " + path + ". The path goes through a link (a junction or a symbolic link), and a link is not allowed here. Choose the real folder it points to, then run again.";
            else if (error is InvalidDataException)
            {
                // A preparation or catalog check raised this program's own reason. Keep that reason
                // when it is a real explanation; a framework-style message keeps the generic sentence.
                string detail = error.Message ?? String.Empty;
                bool explained = detail.Length > 0
                    && !detail.StartsWith("Could not find ", StringComparison.OrdinalIgnoreCase)
                    && !detail.StartsWith("The system cannot find ", StringComparison.OrdinalIgnoreCase);
                sentence = explained
                    ? detail
                    : "Cannot read " + path + ". Its contents are not readable as a prepared workspace or checkpoint. Prepare the workspace again, or choose a different one.";
            }
            else
                sentence = "Cannot read " + path + ". Its contents are not readable as a prepared workspace or checkpoint. Prepare the workspace again, or choose a different one.";
            return sentence;
        }

        /// <summary>
        /// A refusal is one sentence and exit code 2. The sentence names the path, says in plain words
        /// what is wrong and says what the person can do next; the full error goes to the file so a
        /// report can still show the cause.
        /// </summary>
        static int SayRefusal(string sentence, Exception error)
        {
            Console.Error.WriteLine(sentence);
            WriteRefusalFile(sentence, error);
            return 2;
        }

        /// <summary>Writes the full refusal detail to the workspace Diagnostics folder when one is open.</summary>
        static void WriteRefusalFile(string sentence, Exception error)
        {
            try
            {
                File.WriteAllText(DiagnosticFile("refusal.txt"),
                    sentence + Environment.NewLine + (error == null ? String.Empty : Environment.NewLine + error.ToString()));
            }
            catch (Exception) { }
        }

        /// <summary>
        /// A windowed startup refusal uses the same plain sentence and exit code 2 as a headless run.
        /// The main window has not opened yet, so one plain dialog shows the sentence. No stack trace
        /// appears in the dialog; the full detail goes to refusal.txt in the workspace Diagnostics folder.
        /// </summary>
        static int ShowWindowedRefusal(string sentence, Exception error)
        {
            WriteRefusalFile(sentence, error);
            MessageBox.Show(Wrapped(sentence), "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 2;
        }

        /// <summary>The path a refusal is about: the file the error named, then the path in its words, then the one on the command line.</summary>
        static string RefusalPath(Exception error, string[] args)
        {
            FileNotFoundException missing = error as FileNotFoundException;
            if (missing != null && !String.IsNullOrEmpty(missing.FileName)) return missing.FileName;
            Match quoted = Regex.Match(error.Message ?? "", "'([^']{3,})'|\"([^\"]{3,})\"");
            if (quoted.Success) return quoted.Groups[1].Success ? quoted.Groups[1].Value : quoted.Groups[2].Value;
            foreach (string name in new string[] { "-Out", "-Gltf", "-Workspace", "-CheckpointPath" })
            {
                string value = Value(args, name);
                if (!String.IsNullOrEmpty(value)) return value;
            }
            return "the file or folder named on the command line";
        }

        /// <summary>
        /// Breaks a sentence into lines at spaces, so a dialog that sizes itself to its text never cuts
        /// a long folder path off (F-22). A paragraph break in the text is kept.
        /// </summary>
        static string Wrapped(string text, int width = 72)
        {
            if (String.IsNullOrEmpty(text)) return String.Empty;
            StringBuilder built = new StringBuilder();
            foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
            {
                int used = 0;
                foreach (string word in paragraph.Split(' '))
                {
                    if (word.Length == 0) continue;
                    if (used > 0 && used + 1 + word.Length > width) { built.Append(Environment.NewLine); used = 0; }
                    else if (used > 0) { built.Append(' '); used++; }
                    built.Append(word); used += word.Length;
                }
                built.Append(Environment.NewLine);
            }
            return built.ToString().TrimEnd();
        }

        /// <summary>A refusal raised where no exception type fits: the sentence is already complete.</summary>
        sealed class Refusal : Exception
        {
            public Refusal(string sentence) : base(sentence) { }
        }

        /// <summary>
        /// A crash in a windowed build has no console to print to, so the stack is written to a file in the
        /// user's workspace before the process ends. The file names the version, the arguments, the moment
        /// and the full stack, and the exit code is 11 so a caller can tell a crash from a refusal.
        /// </summary>
        static int Fatal(Exception error, string[] args)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("DQIX Asset Explorer startup error");
            text.AppendLine("version: " + VersionLine());
            text.AppendLine("arguments: " + String.Join(" ", args));
            text.AppendLine("when: " + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            text.AppendLine(error.ToString());
            string folder = null;
            try
            {
                string root = Value(args, "-Workspace");
                if (String.IsNullOrEmpty(root)) root = Environment.GetEnvironmentVariable("DQIX_WORKSPACE");
                if (String.IsNullOrEmpty(root)) root = Environment.GetEnvironmentVariable("DQIX_VIEWER_WORKSPACE");
                if (!String.IsNullOrEmpty(root) && Directory.Exists(root)) folder = Path.Combine(Path.GetFullPath(root), "Diagnostics");
                if (folder == null && !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOCALAPPDATA")))
                    folder = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "DQIXAssetExplorer", "Diagnostics");
            }
            catch (Exception) { }
            if (folder != null)
            {
                try { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "startup-error.txt"), text.ToString()); }
                catch (Exception) { }
            }
            try { Console.Error.WriteLine(text.ToString()); } catch (Exception) { }
            return 11;
        }

        /// <summary>The version this build carries, which names the source commit it was built from.</summary>
        static string VersionLine()
        {
            try
            {
                object[] found = System.Reflection.Assembly.GetEntryAssembly()
                    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
                if (found != null && found.Length > 0)
                    return ((System.Reflection.AssemblyInformationalVersionAttribute)found[0]).InformationalVersion;
            }
            catch (Exception) { }
            return "unknown";
        }

        static string ownHash;
        /// <summary>The SHA-256 of the file that is running, so a report names the bytes it came from.</summary>
        static string OwnHash()
        {
            if (ownHash != null) return ownHash;
            try
            {
                using (FileStream stream = File.OpenRead(Application.ExecutablePath))
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                    ownHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception) { ownHash = "unreadable"; }
            return ownHash;
        }

        [STAThread]
        static int Main(string[] args)
        {
            processClock = System.Diagnostics.Stopwatch.StartNew();
            // F-09: the process exception mode cannot change once a control exists on this thread, and
            // the windowed path creates its first control before it used to set the mode. Set it here,
            // before any window code can run.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try { return MainCore(args); }
            catch (Refusal refusal) { return SayRefusal(refusal.Message, null); }
            catch (DqixViewerStartup.PrivateRuleUnavailableException privacy) { return SayRefusal(privacy.Message, privacy); }
            catch (IOException error) { return Refuse(error, args); }
            catch (UnauthorizedAccessException error) { return Refuse(error, args); }
            catch (InvalidDataException error) { return Refuse(error, args); }
            catch (InvalidOperationException error)
            {
                // A sentence that already names a path is the intended refusal and needs no trace.
                if ((error.Message ?? "").IndexOf("\\\\", StringComparison.Ordinal) >= 0) { Console.Error.WriteLine(error.Message); return 2; }
                // Anything else is a defect. It used to leave Main as an unhandled exception, which in a
                // windowed build killed the process with no message and no file. Now it is written down.
                return Fatal(error, args);
            }
            catch (Exception fatal) { return Fatal(fatal, args); }
        }

        static int MainCore(string[] args)
        {
            // A single file started without its launcher has no extraction base, so the host unpacks
            // into the system TEMP folder. It starts itself once with the base inside the workspace;
            // every piece of real work then happens in the child, and the parent only waits.
            // The build names the commit it came from and the bytes it is, so a report can be matched
            // without a hash hunt. This needs no workspace.
            if (HasSwitch(args, "-Version"))
            {
                Console.Out.WriteLine("DQIX Asset Explorer " + VersionLine());
                Console.Out.WriteLine("path: " + Application.ExecutablePath);
                Console.Out.WriteLine("sha256: " + OwnHash());
                return 0;
            }
            // A deliberate crash, so the startup-error file can be proved to appear with its stack.
            if (HasSwitch(args, "-DiagnosticProbe"))
                throw new InvalidOperationException("Forced startup crash: the diagnostics probe asked for it.");
            // The hidden helper the movie exporter starts (DqixMovieTools.WatchStage): it waits for the
            // application that owns one staged export folder to end, then removes that folder. It runs
            // this same executable, so the product needs no PowerShell. Checked first, before any
            // restart, workspace check or window.
            string sweepStage = Value(args, "-SweepStagedFolder");
            if (!String.IsNullOrEmpty(sweepStage)) return SweepStagedFolder(sweepStage, args);
            // A folder the user names must be there. This is checked before any window is built and before
            // the run restarts itself, so a missing folder is one sentence and exit 2: no dialog, no stack
            // trace and no wait for a person.
            string namedWorkspace = Value(args, "-Workspace");
            if (!String.IsNullOrEmpty(namedWorkspace) && !Directory.Exists(namedWorkspace))
            {
                Console.Error.WriteLine("The workspace folder is not there: " + Path.GetFullPath(namedWorkspace) +
                    ". Choose a folder that exists, then run again.");
                return 2;
            }
            int? restarted = RestartInsideWorkspace(args);
            if (restarted.HasValue) return restarted.Value;
            // From one file, with no base and no workspace to redirect the next start, a mode that must
            // run without a person would work from the host's system TEMP extraction. It stops instead.
            // The glTF export reads the file it is given and needs no workspace when that file carries
            // its own textures, so it is not stopped here (F-23).
            if (IsBundle() && DqixRuntimeLayout.ExtractionBase() == null && !WorkspaceNamed(args) && HeadlessMode(args) && !HasSwitch(args, "-Gltf"))
            {
                Console.Error.WriteLine("No workspace was chosen. Pass -Workspace <folder>. This build runs from one file and has no extraction base yet: start it through the launcher (DQIXAssetExplorer.exe) or set DOTNET_BUNDLE_EXTRACT_BASE_DIR into the workspace.");
                return 1;
            }
            // Shift-JIS names appear in GPC archives; register the provider before any decode.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Headless in-exe semantic index build or refresh: uses the compiled generator on one
            // prepared workspace, with no repository script or window. Prints the generator summary.
            string semanticWorkspace = Value(args, "-SemanticIndex");
            if (String.IsNullOrEmpty(semanticWorkspace) && HasSwitch(args, "-SemanticIndex")) semanticWorkspace = Value(args, "-Workspace");
            if (!String.IsNullOrEmpty(semanticWorkspace))
            {
                try
                {
                    string semanticSummary = Dqix.Working.DqixSemanticIndexService.Ensure(semanticWorkspace, HasSwitch(args, "-Force"));
                    DqixSemanticIndex semanticLoaded = DqixSemanticIndex.Load(semanticWorkspace, "");
                    Console.Out.WriteLine("Semantic index: " + semanticSummary);
                    Console.Out.WriteLine("Status: " + semanticLoaded.Status + " Entities: " + semanticLoaded.EntityCount.ToString(CultureInfo.InvariantCulture));
                    return semanticLoaded.IsLoaded ? 0 : 4;
                }
                catch (Exception semanticError)
                {
                    Console.Error.WriteLine("Semantic index not generated: " + semanticError.Message);
                    return 3;
                }
            }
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
            string mapScene = Value(args, "-MapScene");
            if (!String.IsNullOrEmpty(mapScene)) return MapScene(args, mapScene);
            // A layout probe with no window on screen: size the real window, print the measurements and
            // write one picture per size. It exists so a shell change is checked in seconds and by the
            // same code the user runs, not by a separate layout model.
            string probeSizes = Value(args, "-ShellProbe");
            if (!String.IsNullOrEmpty(probeSizes)) return ShellProbe(args, probeSizes);
            // The catalog, on a real prepared workspace, with a real click: it prints the page, the row
            // the click chose and the hex length, and writes a picture of the panel.
            if (HasSwitch(args, "-PerformanceProbe")) return PerformanceProbe(args);
            if (HasSwitch(args, "-StartupProbe")) return StartupProbe(args);
            if (HasSwitch(args, "-CatalogProbe")) return CatalogProbe(args);
            if (HasSwitch(args, "-ResolveProbe")) return ResolveProbe(args);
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
            // argument: -FamilyProbe animation|package|map|font|movie|audio|cell.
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
            // A five-second check for a user: open the workspace, walk the panels, write a report.
            // With -Prepare the same call prepares first, so a fresh workspace can be tested end to end
            // without a second window and without a person clicking Prepare.
            if (HasSwitch(args, "-SelfTest"))
            {
                string testRom = PrepareRom(args);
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
            bool headless = validateOnly || selfCheck || HeadlessMode(args) || HasSwitch(args, "-StartupProbe") || HasSwitch(args, "-MapGeometry") || HasSwitch(args, "-MapScene") || HasSwitch(args, "-Prepare") || HasSwitch(args, "-Identity") || HasSwitch(args, "-Gltf") || HasSwitch(args, "-Repair") || HasSwitch(args, "-RepairShot") || HasSwitch(args, "-WritePreparationManifest") || HasSwitch(args, "-Stage2d") || HasSwitch(args, "-StageMaps") || HasSwitch(args, "-StageCandidates") || HasSwitch(args, "-Stage") || HasSwitch(args, "-StageCheckpoint") || HasSwitch(args, "-StageLibrary") || HasSwitch(args, "-StageMetadata") || HasSwitch(args, "-Context") || HasSwitch(args, "-ShellProbe") || HasSwitch(args, "-MovieProbe") || HasSwitch(args, "-ConverterProbe") || HasSwitch(args, "-ArchiveProbe") || HasSwitch(args, "-ArchiveMember") || HasSwitch(args, "-ArchiveCensus") || HasSwitch(args, "-ActivationProbe") || HasSwitch(args, "-ApiculaProbe") || HasSwitch(args, "-MigrateDatabase");
            try
            {
                return Run(args, validateOnly, selfCheck);
            }
            catch (Exception failure)
            {
                // Missing or unreadable startup inputs are ordinary refusals: one plain sentence and exit
                // code 2, never a stack trace. Shell modes print the sentence; a windowed start shows it
                // in a plain dialog because the main window has not opened yet. The stack still goes to
                // the workspace refusal.txt when a workspace is configured.
                if (failure is Refusal)
                    return headless ? SayRefusal(failure.Message, null) : ShowWindowedRefusal(failure.Message, null);
                if (failure is DqixViewerStartup.PrivateRuleUnavailableException)
                {
                    string privacy = RefusalSentence(failure, args);
                    return headless ? SayRefusal(privacy, failure) : ShowWindowedRefusal(privacy, failure);
                }
                if (failure is InvalidOperationException)
                    return headless ? SayRefusal(failure.Message, failure) : ShowWindowedRefusal(failure.Message, failure);
                if (failure is IOException || failure is UnauthorizedAccessException || failure is InvalidDataException || failure is System.Text.Json.JsonException)
                {
                    string refusal = RefusalSentence(failure, args);
                    return headless ? SayRefusal(refusal, failure) : ShowWindowedRefusal(refusal, failure);
                }
                string text = Wrapped("DQIX Asset Explorer could not start." + Environment.NewLine + Environment.NewLine + failure.Message);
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
            return HasSwitch(args, "-StartupProbe") || HasSwitch(args, "-MapGeometry") || HasSwitch(args, "-MapScene") || HasSwitch(args, "-Prepare") || HasSwitch(args, "-Identity") || HasSwitch(args, "-Gltf") || HasSwitch(args, "-Repair") || HasSwitch(args, "-RepairShot") || HasSwitch(args, "-WritePreparationManifest") || HasSwitch(args, "-Stage2d") || HasSwitch(args, "-StageMaps") || HasSwitch(args, "-StageCandidates") || HasSwitch(args, "-Stage") || HasSwitch(args, "-StageCheckpoint") || HasSwitch(args, "-StageLibrary") || HasSwitch(args, "-StageMetadata") || HasSwitch(args, "-Context") || HasSwitch(args, "-ShellProbe") || HasSwitch(args, "-MovieProbe") || HasSwitch(args, "-MoviePlay") || HasSwitch(args, "-MovieBatch") || HasSwitch(args, "-ConverterProbe") || HasSwitch(args, "-AdoptWorkspace") || HasSwitch(args, "-CoverageProbe") || HasSwitch(args, "-FamilyProbe") || HasSwitch(args, "-ArchiveProbe") || HasSwitch(args, "-ArchiveMember") || HasSwitch(args, "-ArchiveCensus") || HasSwitch(args, "-ActivationProbe") || HasSwitch(args, "-ApiculaProbe") || HasSwitch(args, "-MigrateDatabase");
        }

        /// <summary>True when the command line or the environment names a workspace folder.</summary>
        static bool WorkspaceNamed(string[] args)
        {
            if (!String.IsNullOrEmpty(Value(args, "-Workspace"))) return true;
            if (!String.IsNullOrEmpty(Value(args, "-Scope"))) return true;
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
            // The record of the folder a person chose last time, from the app user-data folder or an
            // older record beside the exe, so a second start needs no argument and no chooser.
            if (String.IsNullOrEmpty(root)) root = WorkspaceLocator.ReadSavedWorkspace(WorkspaceLocator.ProcessFolder());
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

        // Plays one movie with the page's own player and waits for the whole file. It reads no prepared
        // workspace: the only workspace use is a scratch staging folder for the exporter's part file, so
        // a headless play proof cannot start preparation or touch a build.
        static int MoviePlayProbe(string[] args, string moviePath)
        {
            string outDir = Value(args, "-Out");
            if (String.IsNullOrEmpty(outDir)) throw new ArgumentException("-Out <folder> is required with -MoviePlay.");
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            string staging = Value(args, "-Staging");
            if (String.IsNullOrEmpty(staging)) staging = outDir;
            DqixMovieTools.UseWorkspace(staging);
            string source = DqixMovieTools.Source;
            if (source == null) { Console.Error.WriteLine(DqixMovieTools.Requirement); return 2; }
            Console.Out.WriteLine("binary: " + source);
            moviePath = Path.GetFullPath(moviePath);
            DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
            Console.Out.WriteLine("declared frames: " + movie.FrameCount.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("declared rate: " + movie.Fps.ToString("0.###", CultureInfo.InvariantCulture) + " fps");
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
                DateTime started = DateTime.UtcNow;
                Console.Out.WriteLine(player.Play(moviePath));
                int waited = 0, last = 0, stable = 0;
                while (waited < 900000)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(20);
                    waited += 20;
                    if (player.FramesShown != last) { last = player.FramesShown; stable = 0; }
                    else if (player.Finished) stable += 20;
                    if (player.Finished && stable >= 1000) break;
                }
                double seconds = (DateTime.UtcNow - started).TotalSeconds;
                player.Invalidate();
                Application.DoEvents();
                host.Refresh();
                Application.DoEvents();
                int shown = player.FramesShown;
                Console.Out.WriteLine("frames shown: " + shown.ToString(CultureInfo.InvariantCulture));
                Console.Out.WriteLine("player rate: " + player.Rate.ToString("0.###", CultureInfo.InvariantCulture) + " fps");
                Console.Out.WriteLine("play seconds: " + seconds.ToString("0.###", CultureInfo.InvariantCulture));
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
                    Console.Out.WriteLine("player picture: failed, " + picture.GetType().Name + ": " + picture.Message);
                }
                Console.Out.WriteLine("status: " + player.StatusText);
                player.Stop();
                return shown == movie.FrameCount ? 0 : 5;
            }
        }

        // The whole family through the exporter in one pass, with progress and an optional cancel. It
        // reads the build catalog directly, so it never starts preparation or opens a prepared workspace.
        static int MovieBatchProbe(string[] args)
        {
            string build = Value(args, "-Build");
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) { Console.Error.WriteLine("-Build <prepared build folder> is required with -MovieBatch."); return 2; }
            string folder = Value(args, "-Out");
            if (String.IsNullOrEmpty(folder)) throw new ArgumentException("-Out <folder> is required with -MovieBatch.");
            folder = Path.GetFullPath(folder);
            DqixExportRules.RequireNewFolder(folder);
            Directory.CreateDirectory(folder);
            string staging = Value(args, "-Staging");
            if (String.IsNullOrEmpty(staging)) staging = folder;
            DqixMovieTools.UseWorkspace(staging);
            int cancelAfter = 0;
            string cancelText = Value(args, "-CancelAfter");
            if (!String.IsNullOrEmpty(cancelText)) int.TryParse(cancelText, out cancelAfter);
            return MovieFamilyProof(build, folder, Int32.MaxValue, Value(args, "-RomPath"), cancelAfter);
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
                ProtectExports(Path.GetFullPath(workspace), AppDomain.CurrentDomain.BaseDirectory, args, null);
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
                // Two waits: the short one the probe always had, and -PlayAll, which waits for the whole
                // movie. The long wait ends only when the decoder child has exited and the frame count has
                // stopped moving, so a movie that stops after a few frames fails by its own count.
                bool playAll = HasSwitch(args, "-PlayAll");
                DateTime playStart = DateTime.UtcNow;
                int declared = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath).FrameCount;
                int wanted = playAll ? declared : 12;
                int waited = 0;
                while (player.FramesShown < wanted && waited < 30000 && !(playAll && player.Finished))
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(20);
                    waited += 20;
                }
                if (playAll)
                {
                    int last = player.FramesShown, stable = 0;
                    while (stable < 1500 && waited < 600000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(20);
                        waited += 20;
                        if (player.FramesShown != last) { last = player.FramesShown; stable = 0; }
                        else stable = player.Finished ? stable + 20 : 0;
                    }
                }
                double playSeconds = (DateTime.UtcNow - playStart).TotalSeconds;
                player.Invalidate();
                Application.DoEvents();
                host.Refresh();
                Application.DoEvents();
                int shown = player.FramesShown;
                Console.Out.WriteLine("frames shown: " + shown.ToString(CultureInfo.InvariantCulture));
                Console.Out.WriteLine("declared frames: " + declared.ToString(CultureInfo.InvariantCulture));
                Console.Out.WriteLine("player rate: " + player.Rate.ToString("0.###", CultureInfo.InvariantCulture) + " fps");
                Console.Out.WriteLine("play seconds: " + playSeconds.ToString("0.###", CultureInfo.InvariantCulture));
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
                if (playAll && shown != declared) return 5;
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
            // The same sentence the movie page prints, so a build without its decoder is proved to say
            // so in plain words without a window.
            Console.Out.WriteLine("movie page: " + (DqixMovieTools.PlainReason ?? "a movie can play and export"));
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
            if (String.IsNullOrEmpty(resolved.Workspace))
            {
                if (headless)
                {
                    // A single file cannot be sure where its host unpacked itself without a workspace to
                    // redirect the next start, so this mode stops instead of working from system TEMP.
                    string extra = IsBundle() && DqixRuntimeLayout.ExtractionBase() == null
                        ? " This build runs from one file and has no extraction base yet: start it through the launcher (DQIXAssetExplorer.exe) or set DOTNET_BUNDLE_EXTRACT_BASE_DIR into the workspace."
                        : String.Empty;
                    throw new InvalidOperationException("No workspace was chosen. Pass -Workspace <folder>. The application keeps its data in that workspace; its workspace-choice record and a no-workspace startup crash log stay in %LOCALAPPDATA%\\DQIXAssetExplorer." + extra);
                }
                // A windowed first start asks for the workspace on the start screen. No folder browser
                // opens by itself; the workspace field has its own Browse action.
                return resolved;
            }
            return ConfigureWorkspace(resolved, resolved.Workspace, false);
        }

        static WorkspaceResolution ConfigureWorkspace(WorkspaceResolution resolved, string root, bool record)
        {
            WorkspacePaths paths = DqixWorkspaceContract.Inspect(root);
            DqixRuntimeLayout.Configure(paths.Root);
            // The files a published single file carries inside itself go into the workspace before any
            // mode reads them, so preparation and the window work with no source tree anywhere near.
            DqixBundledSources.Materialize(paths.Root);
            DqixMovieTools.UseWorkspace(paths.Root);
            DqixMovieTools.ExtraRoots.Clear();
            DqixMovieTools.ExtraRoots.AddRange(DqixRuntimeLayout.ExtractionFolders());
            // Temporary work left by a crashed run goes now, before anything new is staged.
            DqixRuntimeLayout.SweepStaging();
            Paths = paths;
            resolved.Workspace = paths.Root;
            if (record)
            {
                resolved.Source = "start-screen";
                RecordWorkspace(paths.Root);
            }
            return resolved;
        }

        /// <summary>
        /// Keeps the folder a person chose in the app's user-data folder, never beside the program, so
        /// the next start opens it and asks nothing. A folder that cannot take the file is named in one
        /// sentence and the workspace stays open: the record is a convenience, never a condition.
        /// </summary>
        static void RecordWorkspace(string workspace)
        {
            string folder = WorkspaceLocator.UserDataFolder();
            if (String.IsNullOrEmpty(folder))
            {
                Console.Error.WriteLine("The workspace is open, but the user-data folder is not known, so the next start will ask again.");
                return;
            }
            string error;
            if (!WorkspaceLocator.WriteRecord(folder, workspace, out error))
                Console.Error.WriteLine("The workspace is open, but its folder cannot keep the record of that choice under " + folder + ", so the next start will ask again. " + error);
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

        static int MigrateDatabase(string[] args)
        {
            string scopeArg = Value(args, "-Scope");
            string workspaceArg = Value(args, "-Workspace");
            string root = !String.IsNullOrEmpty(scopeArg) ? scopeArg : workspaceArg;
            if (String.IsNullOrEmpty(root))
            {
                Console.Error.WriteLine("-MigrateDatabase needs -Scope <folder> or -Workspace <folder>.");
                return 2;
            }
            try
            {
                string scope = Path.GetFullPath(root);
                if (!File.Exists(Path.Combine(scope, DqixDatabaseSchema.PointerName)))
                    scope = DqixDatabaseSchema.FindScopeWithPointer(scope);
                if (String.IsNullOrEmpty(scope) || !File.Exists(Path.Combine(scope, DqixDatabaseSchema.PointerName)))
                {
                    Console.Error.WriteLine("No prepared-workspace pointer was found in " + Path.GetFullPath(root) + "; nothing was changed.");
                    return 2;
                }
                string build = null;
                try { build = DqixDatabaseSchema.FindBuildForScope(scope); }
                catch (Exception) { build = null; }
                if (HasSwitch(args, "-Recover"))
                {
                    DqixDatabaseMigrationResult recovered = DqixDatabaseSchema.Recover(scope, build);
                    Console.Out.WriteLine("Database migration: " + recovered.Action + " (" + recovered.Reason + ")");
                    return 0;
                }
                if (String.IsNullOrEmpty(build))
                {
                    if (File.Exists(Path.Combine(scope, DqixDatabaseSchema.MigrationJournalName)))
                    {
                        Console.Error.WriteLine(DqixDatabaseSchema.MigrationInterruptedReason(scope));
                        return 2;
                    }
                    Console.Error.WriteLine("The prepared-workspace pointer in " + scope + " names no database build; nothing was changed.");
                    return 2;
                }
                DqixDatabaseCompatibility before = DqixDatabaseSchema.Check(build);
                Console.Out.WriteLine("Database schema: " + before.SchemaVersion.ToString(CultureInfo.InvariantCulture) + " (" + before.State + ")");
                Console.Out.WriteLine("Compatibility: " + (before.Usable ? "usable" : "refused") + " - " + before.Reason);
                if (!before.Usable)
                {
                    Console.Error.WriteLine(before.Reason);
                    return 2;
                }
                if (HasSwitch(args, "-Plan"))
                {
                    Console.Out.WriteLine("Database migration plan: " + (before.State == "current" ? "none" : "migrate to schema " + DqixDatabaseSchema.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture)));
                    return 0;
                }
                DqixDatabaseMigrationResult result = DqixDatabaseSchema.Migrate(scope, build, DqixDatabaseSchema.CurrentApplicationVersion());
                Console.Out.WriteLine("Database migration: " + result.Action + " (schema " + result.FromSchema.ToString(CultureInfo.InvariantCulture) + " -> " + result.ToSchema.ToString(CultureInfo.InvariantCulture) + ")");
                Console.Out.WriteLine("Manifest: " + result.ManifestPath);
                Console.Out.WriteLine("Pointer schema: " + result.PointerSchema.ToString(CultureInfo.InvariantCulture));
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Database migration refused: " + error.Message);
                return 2;
            }
        }

        static int Run(string[] args, bool validateOnly, bool selfCheck)
        {
            // Two movie proofs that read no prepared workspace at all. They use the same DqixMoviePlayer
            // and DqixMovieTools the Movies page uses, and nothing else.
            string playMovie = Value(args, "-MoviePlay");
            if (!String.IsNullOrEmpty(playMovie)) return MoviePlayProbe(args, playMovie);
            if (HasSwitch(args, "-MovieBatch")) return MovieBatchProbe(args);
            // Explicit schema migration or recovery for a prepared database. This is the only path
            // that writes a manifest or upgrades a pointer; startup never migrates automatically.
            if (HasSwitch(args, "-MigrateDatabase")) return MigrateDatabase(args);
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
            WorkspaceResolution resolved = Open(args, validateOnly || selfCheck || HeadlessMode(args));
            string explicitRom = Value(args, "-RomPath");
            if (String.IsNullOrEmpty(explicitRom) && HasSwitch(args, "-Prepare")) explicitRom = PrepareRom(args);
            if (String.IsNullOrEmpty(resolved.Workspace))
            {
                // First windowed start with no workspace: the start screen asks for the workspace and
                // ROM. It either opens a prepared workspace or prepares the chosen one.
                using (RomPicker picker = new RomPicker(SourceRoot(args), ""))
                {
                    picker.ShowDialog();
                    string chosen = !String.IsNullOrEmpty(picker.PreparedWorkspace) ? picker.PreparedWorkspace : picker.WorkspacePath;
                    if (String.IsNullOrEmpty(chosen)) return 2;
                    if (!String.IsNullOrEmpty(picker.RomPath)) explicitRom = picker.RomPath;
                    resolved = ConfigureWorkspace(resolved, chosen, true);
                    if (String.IsNullOrEmpty(picker.PreparedBuildDirectory) && !picker.StartExisting) return 2;
                }
            }
            string prepareRom = PrepareRom(args);
            if (!String.IsNullOrEmpty(prepareRom)) explicitRom = prepareRom;
            CheckpointLocator.Located located = null;
            string checkpoint = Value(args, "-CheckpointPath");
            if (HasSwitch(args, "-Prepare") && String.IsNullOrEmpty(prepareRom))
            {
                Console.Error.WriteLine("No ROM was named. Pass -Prepare <rom file> or -Prepare -RomPath <rom file>, then run again. Nothing was prepared.");
                return 2;
            }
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
            CheckpointLocator.Scan scan = null;
            if (String.IsNullOrEmpty(checkpoint))
            {
                scan = CheckpointLocator.ScanWorkspace(resolved.Workspace);
                located = scan.Located;
                if (located != null) checkpoint = located.Checkpoint;
            }
            if (String.IsNullOrEmpty(checkpoint))
            {
                // A refusal the user cannot read is a dead end, so the locator's own words are printed.
                string why = scan != null && scan.Rejected.Count > 0
                    ? "Why: " + String.Join(" ", scan.Rejected.ToArray()) + Environment.NewLine + Environment.NewLine
                    : "";
                string message = "No prepared workspace was found." + Environment.NewLine + Environment.NewLine +
                                 why +
                                 "Data workspace: " + resolved.Workspace + " (" + resolved.Source + ")" + Environment.NewLine + Environment.NewLine +
                                 "Prepare the ROM once, then start this program again:" + Environment.NewLine + Environment.NewLine +
                                 "  DQIXAssetExplorer.exe -Prepare \"<rom>\" -Workspace \"" + resolved.Workspace + "\"";
                if (validateOnly || selfCheck) { Console.Error.WriteLine(message); return 2; }
                using (RomPicker picker = new RomPicker(SourceRoot(args), resolved.Workspace))
                {
                    picker.ShowDialog();
                    string chosen = !String.IsNullOrEmpty(picker.PreparedWorkspace) ? picker.PreparedWorkspace : picker.WorkspacePath;
                    if (String.IsNullOrEmpty(chosen)) return 2;
                    if (!String.IsNullOrEmpty(picker.RomPath)) explicitRom = picker.RomPath;
                    if (!String.Equals(Path.GetFullPath(chosen), Path.GetFullPath(resolved.Workspace), StringComparison.OrdinalIgnoreCase))
                        resolved = ConfigureWorkspace(resolved, chosen, true);
                    if (String.IsNullOrEmpty(picker.PreparedBuildDirectory) && !picker.StartExisting) return 2;
                }
                // The picker prepared a complete workspace or opened a prepared one. Find the checkpoint
                // and carry on down the normal start path, so a first launch ends in the viewer.
                located = CheckpointLocator.Find(resolved.Workspace);
                if (located == null || String.IsNullOrEmpty(located.Checkpoint))
                {
                    MessageBox.Show(Wrapped("Preparation finished but the workspace has no checkpoint." + Environment.NewLine + Environment.NewLine +
                                    resolved.Workspace), "DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 3;
                }
                checkpoint = located.Checkpoint;
            }

            WorkspaceLocator.AssertPreparationWorkspace(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath"));
            ProtectExports(resolved.Workspace, resolved.CodeDirectory, args, checkpoint == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(checkpoint)));
            string cache = Value(args, "-CacheDirectory");
            string phase = "";
            Action<string> progress = delegate(string message) { phase = message; };
            bool headlessRun = validateOnly || selfCheck || HeadlessMode(args);
            StartupResult startup = null;
            while (startup == null)
            {
                try { startup = StartupService.Open(resolved.Workspace, checkpoint, cache, CancellationToken.None, progress); }
                catch (DqixViewerStartup.PrivateRuleUnavailableException privacy)
                {
                    if (headlessRun) throw;
                    // One plain sentence and a plain choice: keep this folder, or pick another one. The
                    // rule is never dropped without the person saying so (F-22).
                    string question = Wrapped(privacy.Message) + Environment.NewLine + Environment.NewLine +
                        Wrapped("Choose Yes to keep using this folder for the cache, or No to choose another folder.");
                    if (MessageBox.Show(question, "DQIX Asset Explorer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        DqixViewerStartup.AllowSharedCache = true;
                        continue;
                    }
                    using (FolderBrowserDialog pick = new FolderBrowserDialog())
                    {
                        pick.Description = "Choose a folder for the cache that this drive can make private.";
                        pick.UseDescriptionForTitle = true;
                        if (pick.ShowDialog() != DialogResult.OK || String.IsNullOrEmpty(pick.SelectedPath)) return 2;
                        cache = pick.SelectedPath;
                    }
                }
            }
            try
            {
                DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SetSessionRom(explicitRom);
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                // The unpacked ROM lives inside the prepared build, not at the workspace root. A root-only
                // lookup found nothing and the page showed 0 packages (Phase 0 item 4).
                string unpacked = UnpackedOf(resolved.Workspace);
                if (unpacked != null) { viewer.AttachPackages(unpacked); Console.Out.WriteLine("Packages root: " + unpacked); }
                viewer.AttachGameFonts(resolved.Workspace);
                AttachFontPackage(viewer, startup, resolved.Workspace);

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
                // An automated or off-screen run must never wait on a dialog: a modal message box on a
                // window nobody can see is an unkillable hang. The exception is written to the log and
                // the process exits non-zero.
                // The mode is set once, in Main, before any control exists (F-09).
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs failure)
                {
                    Console.Error.WriteLine("UNHANDLED UI: " + failure.Exception);
                    Environment.Exit(10);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs failure)
                {
                    Console.Error.WriteLine("UNHANDLED: " + failure.ExceptionObject);
                    Environment.Exit(11);
                };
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
            // This path is started from a shell. A modal exception box on a window parked off-screen is
            // an unkillable hang, and the exception text is the only useful result, so throw instead:
            // Main prints it and the process exits non-zero.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            WorkspaceResolution resolved = Open(args, true);
            CheckpointLocator.Located located = null;
            string locatedRefusal = null;
            try { located = CheckpointLocator.Find(resolved.Workspace); }
            catch (InvalidOperationException refusal) { locatedRefusal = refusal.Message; }
            string reportPath = Value(args, "-Report");
            if (String.IsNullOrEmpty(reportPath)) reportPath = DiagnosticFile("SELFTEST.txt");
            string pictures = Value(args, "-Screenshots");
            if (String.IsNullOrEmpty(pictures)) pictures = DiagnosticFolder("selftest-pictures");
            StringBuilder report = new StringBuilder();
            report.AppendLine("DQIX Asset Explorer self-test");
            report.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            report.AppendLine("Workspace: " + resolved.Workspace);
            // A crash must still leave a report and a non-zero exit code. This path once died with
            // exit 0 and no report, and that silence was read as a pass for three turns.
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs failure)
            {
                try
                {
                    report.AppendLine("Result: FAIL - " + failure.ExceptionObject);
                    File.WriteAllText(reportPath, report.ToString());
                }
                catch (Exception) { }
                Console.Error.WriteLine("SELFTEST FAIL: " + failure.ExceptionObject);
                Environment.Exit(1);
            };
            if (locatedRefusal != null)
            {
                // F-03: an unreadable pointer keeps its own plain sentence, path included.
                report.AppendLine("Result: FAIL - " + locatedRefusal);
                File.WriteAllText(reportPath, report.ToString());
                Console.Error.WriteLine(locatedRefusal);
                return 2;
            }
            if (located == null)
            {
                report.AppendLine("Result: FAIL - no prepared workspace was found.");
                File.WriteAllText(reportPath, report.ToString());
                Console.Out.WriteLine("SELFTEST FAIL: no prepared workspace");
                return 2;
            }
            // The self-test must pass the same workspace guard the normal start passes. It used to skip
            // it, so a packaged build reported a passing self-test and then refused the same workspace at
            // the first real start.
            try { WorkspaceLocator.AssertPreparationWorkspace(resolved.Workspace, resolved.CodeDirectory, Value(args, "-RomPath")); }
            catch (InvalidOperationException refusal)
            {
                report.AppendLine("Result: FAIL - workspace guard refused: " + refusal.Message);
                File.WriteAllText(reportPath, report.ToString());
                Console.Error.WriteLine("SELFTEST FAIL: workspace guard refused: " + refusal.Message);
                return 2;
            }
            report.AppendLine("Checkpoint: " + located.Checkpoint);
            StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            DqixTextureViewer viewer = null;
            ProtectExports(resolved.Workspace, resolved.CodeDirectory, args, Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint)));
            try
            {
                viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                // The unpacked ROM lives inside the prepared build, not at the workspace root. A root-only
                // lookup found nothing and the page showed 0 packages (Phase 0 item 4).
                string unpacked = UnpackedOf(resolved.Workspace);
                if (unpacked != null) { viewer.AttachPackages(unpacked); Console.Out.WriteLine("Packages root: " + unpacked); }
                viewer.AttachGameFonts(resolved.Workspace);
                AttachFontPackage(viewer, startup, resolved.Workspace);
                // -WindowLayoutOnly is a partial run: the window and layout rows alone. Its report says so
                // and names every step it did not run, so nobody can read it as a whole self-test.
                bool partial = HasSwitch(args, "-WindowLayoutOnly");
                List<DqixTextureViewer.SelfTestStep> steps = partial
                    ? viewer.RunWindowLayoutSelfTest(pictures)
                    : viewer.RunSelfTest(pictures, Value(args, "-Model"));
                // A skipped step is counted on its own. It is never a pass and never a failure, and the
                // report names it so nobody has to read a zero as a proven path.
                int passed = 0, failed = 0, skipped = 0;
                List<string> skippedNames = new List<string>();
                report.AppendLine();
                if (partial)
                {
                    // The label sits above the table, so the rows cannot be quoted as a whole self-test.
                    report.AppendLine("PARTIAL RUN - window and layout steps only");
                    report.AppendLine("Steps not run: " + String.Join(", ", PartialRunStepsNotRun()));
                    report.AppendLine();
                }
                report.AppendLine("Panel                    Result  Detail");
                foreach (DqixTextureViewer.SelfTestStep step in steps)
                {
                    if (step.Skipped) { skipped++; skippedNames.Add(step.Panel); }
                    else if (step.Passed) passed++;
                    else failed++;
                    report.AppendLine(step.Panel.PadRight(24) +
                        (step.Skipped ? "SKIP    " : step.Passed ? "PASS    " : "FAIL    ") + step.Detail);
                }
                // A partial run tests the window and layout rows only, so the library, repair and first
                // launch rows are not run at all: they are named as not run instead of counted as passes.
                if (!partial)
                {
                    report.AppendLine();
                    report.AppendLine("Library sections");
                    foreach (Dqix.Working.SectionCheck.Result section in Dqix.Working.SectionCheck.Run(viewer))
                    {
                        if (section.Opened) passed++; else failed++;
                        report.AppendLine(section.Section.PadRight(24) + (section.Opened ? "PASS" : "FAIL    " + section.Error));
                    }
                    report.AppendLine();
                    report.AppendLine("Workspace repair");
                    DqixTextureViewer.SelfTestStep repairStep = WorkspaceStep(pictures, resolved.Workspace);
                    if (repairStep.Passed) passed++; else failed++;
                    report.AppendLine(repairStep.Panel.PadRight(24) + (repairStep.Passed ? "PASS    " : "FAIL    ") + repairStep.Detail);
                    report.AppendLine();
                    report.AppendLine("First launch");
                    DqixTextureViewer.SelfTestStep first = FirstLaunchStep(pictures);
                    if (first.Passed) passed++; else failed++;
                    report.AppendLine(first.Panel.PadRight(24) + (first.Passed ? "PASS    " : "FAIL    ") + first.Detail);
                }
                report.AppendLine();
                report.AppendLine("Skipped steps");
                report.AppendLine(skipped == 0 ? "(none)" : String.Join(", ", skippedNames.ToArray()));
                report.AppendLine();
                report.AppendLine("Pictures: " + Path.GetFullPath(pictures));
                report.AppendLine("Rows: " + startup.AssetRows.ToString(CultureInfo.InvariantCulture) + ", map rows: " + startup.Maps.Length.ToString(CultureInfo.InvariantCulture));
                // A partial run never prints the full self-test result line: its own line names the rows
                // it tested and says which ones it did not.
                report.AppendLine(partial
                    ? "Result: PARTIAL - " + passed.ToString(CultureInfo.InvariantCulture) + " passed, " +
                        failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                        skipped.ToString(CultureInfo.InvariantCulture) + " skipped; window and layout steps only; not run: " +
                        String.Join(", ", PartialRunStepsNotRun())
                    : "Result: " + (failed == 0 ? "PASS" : "FAIL (" + failed.ToString(CultureInfo.InvariantCulture) + ")") +
                        " - " + passed.ToString(CultureInfo.InvariantCulture) + " passed, " +
                        failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                        skipped.ToString(CultureInfo.InvariantCulture) + " skipped");
                File.WriteAllText(reportPath, report.ToString());
                // A result without its report is not a result: a run that writes no report is a failure.
                if (!File.Exists(reportPath))
                {
                    Console.Error.WriteLine("SELFTEST FAIL: no report was written to " + reportPath);
                    return 1;
                }
                // The console says it too, so a partial run cannot be quoted as a whole self-test from
                // its output alone, and the rows it did not run are named there as well.
                if (partial)
                    Console.Out.WriteLine("PARTIAL RUN - window and layout steps only. Steps not run: " +
                        String.Join(", ", PartialRunStepsNotRun()));
                Console.Out.WriteLine(partial
                    ? "SELFTEST PARTIAL (window and layout steps only, " + (failed == 0 ? "PASS" : "FAIL") + "): " + reportPath
                    : "SELFTEST " + (failed == 0 ? "PASS" : "FAIL") + ": " + reportPath);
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

        // The rows a partial run does not touch. Named in its report so the label above the table and the
        // result line both say what was left out, not only what was run.
        static string[] PartialRunStepsNotRun()
        {
            return new string[]
            {
                "Texture list", "Texture preview", "Texture zoom", "Selection change", "Cell view",
                "Maps (derived preview)", "Audio", "All Files", "Models (texture binding)",
                "Map geometry export", "Workspace Textures", "Workspace Sprites", "Workspace Maps",
                "Workspace Models", "Workspace Fonts", "Workspace Symbols", "Workspace Audio",
                "Workspace Player Preview", "Workspace All Files", "Workspace Text", "Workspace Research",
                "Library sections", "Workspace repair", "First launch"
            };
        }

        // The catalog on a real workspace, off screen: load it, page forward twice, click a row the way
        // a mouse does, then jump by identity. It prints what the panel shows and writes pictures.
        // The eight numbers this project measures, each printed as PERF|<name>|<ms> so a script reads
        // them and never invents one. An item that needs a window says so in its own line only.
        static void Perf(string name, System.Diagnostics.Stopwatch watch)
        {
            Console.Out.WriteLine("PERF|" + name + "|" + watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
        }

        static void PerfPoint(string name, string value)
        {
            Console.Out.WriteLine("POINT|" + name + "|" + value);
        }

        // An item that could not be measured still prints its PERF line, so the list is never shortened.
        static void PerfNotMeasured(string name, string reason)
        {
            Console.Out.WriteLine("PERF|" + name + "|not measured: " + reason);
        }

        // Bind the Fonts tab to the workspace and the verified font package pin. StartupService already
        // checked the checkpoint pin and receipt; the browser re-verifies the package with that pin.
        // When binding failed, FontWorkspace still points at the package so the panel reports the
        // verification failure instead of claiming no package is installed.
        static void AttachFontPackage(DqixTextureViewer viewer, StartupResult startup, string workspace)
        {
            viewer.FontWorkspace = startup.Library != null && startup.Library.ModelOptions != null && !String.IsNullOrEmpty(startup.Library.ModelOptions.Workspace)
                ? startup.Library.ModelOptions.Workspace : workspace;
            viewer.FontManifestSHA256 = startup.Fonts == null ? null : startup.Fonts.PackageManifestSHA256;
        }

        // The unpacked ROM folder: the workspace root when a build put it there, otherwise the prepared
        // build's own folder. Null when neither holds one, so a caller can say so instead of showing zero.
        static string UnpackedOf(string workspace)
        {
            if (String.IsNullOrEmpty(workspace)) return null;
            string root = Path.Combine(workspace, "UNPACKED");
            if (Directory.Exists(root)) return root;
            // The build of record is the one the checkpoint names, not the first folder that holds an
            // UNPACKED tree: a second build from a -Force run must never win.
            try
            {
                Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(workspace);
                if (located != null && File.Exists(located.Checkpoint))
                {
                    Dictionary<string, object> checkpoint = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(located.Checkpoint)) as Dictionary<string, object>;
                    object recorded = null;
                    string data = checkpoint != null && checkpoint.TryGetValue("DataWorkspace", out recorded) && recorded != null ? Convert.ToString(recorded, CultureInfo.InvariantCulture) : null;
                    if (!String.IsNullOrEmpty(data))
                    {
                        string checkpointBuild = Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint));
                        data = Dqix.Preparation.PreparationPaths.Resolve(checkpointBuild, data);
                        string named = Path.Combine(data, "UNPACKED");
                        if (Directory.Exists(named)) return named;
                    }
                }
            }
            catch (Exception) { }
            string build = PreparedBuildOf(workspace);
            if (!String.IsNullOrEmpty(build))
            {
                string inside = Path.Combine(build, "UNPACKED");
                if (Directory.Exists(inside)) return inside;
            }
            return null;
        }

        // The prepared build that holds the unpacked ROM, found from the workspace rather than guessed.
        static string PreparedBuildOf(string workspace)
        {
            if (String.IsNullOrEmpty(workspace)) return null;
            System.Collections.Generic.List<string> found = new System.Collections.Generic.List<string>();
            foreach (string folder in Directory.GetDirectories(workspace, "UNPACKED", SearchOption.AllDirectories)) found.Add(folder);
            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found.Count == 0 ? null : Path.GetDirectoryName(found[0]);
        }

        static void PerfNeedsWindow(string name)
        {
            Console.Out.WriteLine("PERF|" + name + "|not measured: needs window");
        }

        static void PerfMetric(string name, long milliseconds)
        {
            Console.Out.WriteLine("PERF|" + name + "|" + milliseconds.ToString(CultureInfo.InvariantCulture));
        }

        // Read back the exported glTF, every file it names, and confirm the buffer lengths match.
        static int VerifyGltfExport(DqixGltfExport.Result result)
        {
            if (result == null) throw new InvalidDataException("No export result.");
            if (String.IsNullOrEmpty(result.GltfPath) || !File.Exists(result.GltfPath)) throw new InvalidDataException("glTF file is missing.");
            string folder = Path.GetDirectoryName(Path.GetFullPath(result.GltfPath));
            int verified = 0;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                using (FileStream gltf = File.OpenRead(result.GltfPath)) { sha.ComputeHash(gltf); }
                verified++;
                if (!String.IsNullOrEmpty(result.BinPath) && File.Exists(result.BinPath))
                {
                    using (FileStream bin = File.OpenRead(result.BinPath)) { sha.ComputeHash(bin); }
                    verified++;
                }
            }
            using (System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(result.GltfPath)))
            {
                System.Text.Json.JsonElement root = document.RootElement;
                System.Text.Json.JsonElement element;
                if (!root.TryGetProperty("asset", out element)) throw new InvalidDataException("glTF has no asset header.");
                if (root.TryGetProperty("buffers", out element) && element.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (System.Text.Json.JsonElement buffer in element.EnumerateArray())
                    {
                        string uri = null;
                        long declared = -1;
                        System.Text.Json.JsonElement value;
                        if (buffer.TryGetProperty("uri", out value) && value.ValueKind == System.Text.Json.JsonValueKind.String) uri = value.GetString();
                        if (buffer.TryGetProperty("byteLength", out value) && value.ValueKind == System.Text.Json.JsonValueKind.Number) declared = value.GetInt64();
                        if (String.IsNullOrEmpty(uri) || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                        string path = Path.Combine(folder, Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(path)) throw new InvalidDataException("glTF buffer file is missing: " + uri);
                        if (declared >= 0 && new FileInfo(path).Length != declared) throw new InvalidDataException("glTF buffer length differs: " + uri);
                        verified++;
                    }
                }
                if (root.TryGetProperty("images", out element) && element.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (System.Text.Json.JsonElement image in element.EnumerateArray())
                    {
                        System.Text.Json.JsonElement value;
                        if (!image.TryGetProperty("uri", out value) || value.ValueKind != System.Text.Json.JsonValueKind.String) continue;
                        string uri = value.GetString();
                        if (String.IsNullOrEmpty(uri) || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                        string path = Path.Combine(folder, Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(path)) throw new InvalidDataException("glTF image file is missing: " + uri);
                        verified++;
                    }
                }
            }
            return verified;
        }

        // The first file under a folder that matches a pattern, so the probe never guesses a name.
        static string FirstFile(string root, string pattern)
        {
            if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            string[] found = Directory.GetFiles(root, pattern, SearchOption.AllDirectories);
            Array.Sort(found, StringComparer.OrdinalIgnoreCase);
            return found.Length == 0 ? null : found[0];
        }

        // All Files operation names measured after the first page and page change, in the same
        // fixed-name PERF protocol. Memory samples use POINT lines in megabytes.
        static readonly string[] AllFilesOperationNames = new string[]
        {
            "load.all_files_search", "load.all_files_filter", "load.all_files_selection",
            "load.all_files_open_in_viewer", "load.all_files_nested_navigation",
            "load.all_files_hex", "load.all_files_export_single", "load.all_files_export_batch",
            "load.all_files_hash_verify"
        };

        static string WorkingSetMb(long bytes)
        {
            return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
        }

        static string AllFilesFileHash(string path)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        sealed class PerfMemorySampler : IDisposable
        {
            readonly Thread thread;
            volatile bool stopped;
            long peak;

            public PerfMemorySampler()
            {
                peak = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
                thread = new Thread(delegate()
                {
                    while (!stopped)
                    {
                        long now = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
                        long previous;
                        do
                        {
                            previous = Interlocked.Read(ref peak);
                            if (now <= previous) break;
                        } while (Interlocked.CompareExchange(ref peak, now, previous) != previous);
                        Thread.Sleep(20);
                    }
                });
                thread.IsBackground = true;
                thread.Start();
            }

            public long PeakBytes { get { return Interlocked.Read(ref peak); } }

            public void Dispose()
            {
                stopped = true;
                try { thread.Join(1000); } catch (Exception) { }
            }
        }

        // All Files operations on the loaded page: search, filter, nested drill-down, hex read,
        // single and batch raw export, and a disk read-back hash check of every exported file.
        // The temporary export folder is outside the workspace and is removed at the end.
        static void MeasureAllFilesOperations(Working.AllFilesPage page, string romPath)
        {
            HashSet<string> done = new HashSet<string>(StringComparer.Ordinal);
            try { page.GoToPage(0); page.ResetFilters(); } catch (Exception) { }
            DqixInventoryRow flatRow = null, containerRow = null, nestedContainerRow = null;
            if (page.Inventory != null && page.Inventory.Entries != null)
            {
                foreach (DqixInventoryRow candidate in page.Inventory.Entries)
                {
                    if (candidate == null) continue;
                    if (flatRow == null && String.Equals(candidate.Layer, "rom", StringComparison.OrdinalIgnoreCase)
                        && candidate.ChildCount == 0 && candidate.Size > 0 && candidate.Size <= DqixResourceAccess.MaxRangeBytes) flatRow = candidate;
                    if (containerRow == null && candidate.ChildCount > 0
                        && String.Equals(candidate.ParsingStatus, "parsed", StringComparison.OrdinalIgnoreCase)) containerRow = candidate;
                    if (nestedContainerRow == null && candidate.ChildCount > 0 && !String.IsNullOrEmpty(candidate.ParentResourceId)
                        && String.Equals(candidate.ParsingStatus, "parsed", StringComparison.OrdinalIgnoreCase)) nestedContainerRow = candidate;
                }
            }
            bool hasRom = !String.IsNullOrEmpty(romPath) && File.Exists(romPath);
            page.SetRomPath(hasRom ? romPath : "");

            PerfMemorySampler browseMemory = new PerfMemorySampler();
            try
            {
                try
                {
                    page.ResetFilters();
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    page.SearchText = "nsbmd";
                    Perf("load.all_files_search", watch); done.Add("load.all_files_search");
                    PerfPoint("all files search matches", page.VisibleCount.ToString(CultureInfo.InvariantCulture));
                    page.SearchText = "";
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_search", error.Message); done.Add("load.all_files_search"); }
                try
                {
                    page.ResetFilters();
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    page.SetFormat("NARC");
                    Perf("load.all_files_filter", watch); done.Add("load.all_files_filter");
                    PerfPoint("all files filter matches", page.VisibleCount.ToString(CultureInfo.InvariantCulture));
                    page.ResetFilters();
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_filter", error.Message); done.Add("load.all_files_filter"); }
                try
                {
                    page.ResetFilters();
                    DqixInventoryRow target = page.Inventory == null || page.Inventory.Entries.Count == 0 ? null : page.Inventory.Entries[0];
                    if (target == null) throw new InvalidDataException("no row for selection");
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    if (!page.SelectRowById(target.ResourceId)) throw new InvalidDataException("selection failed for " + target.ResourceId);
                    Perf("load.all_files_selection", watch); done.Add("load.all_files_selection");
                    PerfPoint("all files selection row", target.ResourceId);
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_selection", error.Message); done.Add("load.all_files_selection"); }
                try
                {
                    page.ResetFilters();
                    DqixInventoryRow target = null;
                    if (page.Inventory != null)
                        foreach (DqixInventoryRow candidate in page.Inventory.Entries)
                            if (candidate != null && Dqix.Working.DqixAllFilesRoute.Route(candidate).HasViewer) { target = candidate; break; }
                    if (target == null) throw new InvalidDataException("no routable row in the inventory");
                    page.OpenHandler = delegate(DqixInventoryRow row)
                    {
                        Dqix.Working.DqixAllFilesRouteResult route = Dqix.Working.DqixAllFilesRoute.Route(row);
                        return route.HasViewer ? route.Viewer + ": " + row.OriginalFilename : route.Reason;
                    };
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    string opened = page.OpenRow(target);
                    Perf("load.all_files_open_in_viewer", watch); done.Add("load.all_files_open_in_viewer");
                    PerfPoint("all files open route", opened);
                    page.OpenHandler = null;
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_open_in_viewer", error.Message); done.Add("load.all_files_open_in_viewer"); }
                try
                {
                    page.ResetFilters();
                    DqixInventoryRow target = nestedContainerRow ?? containerRow;
                    if (target == null) throw new InvalidDataException("no container row in the inventory");
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    page.DrillInto(target);
                    int children = page.VisibleCount;
                    page.ShowAllEntries();
                    Perf("load.all_files_nested_navigation", watch); done.Add("load.all_files_nested_navigation");
                    PerfPoint("all files nested row", target.ResourceId);
                    PerfPoint("all files nested children", children.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_nested_navigation", error.Message); done.Add("load.all_files_nested_navigation"); }
                try
                {
                    if (!hasRom) throw new InvalidDataException("pass -Rom <file>");
                    if (flatRow == null) throw new InvalidDataException("no flat ROM row in the inventory");
                    int length = flatRow.Size < 256 ? (int)flatRow.Size : 256;
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    page.ShowBytes(flatRow, 0, length);
                    if ((page.HexText ?? "").StartsWith("Hex unavailable", StringComparison.Ordinal))
                        throw new InvalidDataException(page.HexText);
                    Perf("load.all_files_hex", watch); done.Add("load.all_files_hex");
                    PerfPoint("all files hex row", flatRow.ResourceId);
                }
                catch (Exception error) { PerfNotMeasured("load.all_files_hex", error.Message); done.Add("load.all_files_hex"); }
                PerfPoint("all_files_browse_working_set_mb", WorkingSetMb(System.Diagnostics.Process.GetCurrentProcess().WorkingSet64));
                PerfPoint("all_files_browse_peak_working_set_mb", WorkingSetMb(browseMemory.PeakBytes));
            }
            finally { browseMemory.Dispose(); }

            if (!hasRom)
            {
                foreach (string name in new string[] { "load.all_files_export_single", "load.all_files_export_batch", "load.all_files_hash_verify" })
                {
                    PerfNotMeasured(name, "pass -Rom <file>"); done.Add(name);
                }
            }
            else
            {
                string tempExport = Path.Combine(Path.GetTempPath(), "dqix-all-files-perf-" + Guid.NewGuid().ToString("N"));
                List<DqixInventoryRow> batchRows = new List<DqixInventoryRow>();
                if (page.Inventory != null && page.Inventory.Entries != null)
                {
                    foreach (DqixInventoryRow candidate in page.Inventory.Entries)
                    {
                        if (batchRows.Count >= 100) break;
                        if (candidate == null || candidate.Size <= 0 || candidate.Size > 65536) continue;
                        batchRows.Add(candidate);
                    }
                }
                try
                {
                    Directory.CreateDirectory(tempExport);
                    string singlePath = null;
                    PerfMemorySampler exportMemory = new PerfMemorySampler();
                    try
                    {
                        try
                        {
                            if (flatRow == null) throw new InvalidDataException("no flat ROM row in the inventory");
                            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                            DqixExtractionResult single = page.ExtractSingle(flatRow, Path.Combine(tempExport, "single"));
                            Perf("load.all_files_export_single", watch); done.Add("load.all_files_export_single");
                            if (single.Written != 1 || single.Failures.Count != 0)
                                throw new InvalidDataException("single export failed: " + (single.Failures.Count > 0 ? single.Failures[0] : "no file written"));
                            singlePath = Path.Combine(tempExport, "single", DqixAllFilesStore.SafeFileName(flatRow));
                            if (!File.Exists(singlePath)) throw new InvalidDataException("single export file is missing: " + singlePath);
                            PerfPoint("all files single export row", flatRow.ResourceId);
                        }
                        catch (Exception error) { PerfNotMeasured("load.all_files_export_single", error.Message); done.Add("load.all_files_export_single"); }
                        string batchDir = Path.Combine(tempExport, "batch");
                        try
                        {
                            if (batchRows.Count == 0) throw new InvalidDataException("no small rows for a batch export");
                            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                            DqixExtractionResult batch = page.ExtractBatch(batchRows, batchDir, 100);
                            Perf("load.all_files_export_batch", watch); done.Add("load.all_files_export_batch");
                            if (batch.Written != batchRows.Count || batch.Failures.Count != 0)
                                throw new InvalidDataException("batch export wrote " + batch.Written.ToString(CultureInfo.InvariantCulture) + " of " + batchRows.Count.ToString(CultureInfo.InvariantCulture) + (batch.Failures.Count > 0 ? ": " + batch.Failures[0] : ""));
                            PerfPoint("all files batch export files", batch.Written.ToString(CultureInfo.InvariantCulture));
                        }
                        catch (Exception error) { PerfNotMeasured("load.all_files_export_batch", error.Message); done.Add("load.all_files_export_batch"); }
                        try
                        {
                            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                            int verified = 0;
                            if (singlePath != null && File.Exists(singlePath) && flatRow != null)
                            {
                                if (!String.Equals(AllFilesFileHash(singlePath), flatRow.SHA256, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("single export hash differs from the inventory: " + flatRow.ResourceId);
                                verified++;
                            }
                            if (batchRows.Count > 0 && Directory.Exists(batchDir))
                            {
                                foreach (DqixInventoryRow row in batchRows)
                                {
                                    string target = Path.Combine(batchDir, DqixAllFilesStore.SafeRelativePath(row));
                                    if (!File.Exists(target)) throw new InvalidDataException("batch export file is missing: " + target);
                                    if (!String.Equals(AllFilesFileHash(target), row.SHA256, StringComparison.OrdinalIgnoreCase))
                                        throw new InvalidDataException("batch export hash differs from the inventory: " + row.ResourceId);
                                    verified++;
                                }
                            }
                            if (verified == 0) throw new InvalidDataException("no exported file was available to hash");
                            Perf("load.all_files_hash_verify", watch); done.Add("load.all_files_hash_verify");
                            PerfPoint("all files hash verified files", verified.ToString(CultureInfo.InvariantCulture));
                        }
                        catch (Exception error) { PerfNotMeasured("load.all_files_hash_verify", error.Message); done.Add("load.all_files_hash_verify"); }
                        PerfPoint("all_files_export_working_set_mb", WorkingSetMb(System.Diagnostics.Process.GetCurrentProcess().WorkingSet64));
                        PerfPoint("all_files_export_peak_working_set_mb", WorkingSetMb(exportMemory.PeakBytes));
                    }
                    finally { exportMemory.Dispose(); }
                }
                catch (Exception error)
                {
                    foreach (string name in new string[] { "load.all_files_export_single", "load.all_files_export_batch", "load.all_files_hash_verify" })
                        if (!done.Contains(name)) { PerfNotMeasured(name, error.Message); done.Add(name); }
                }
                finally
                {
                    try { if (Directory.Exists(tempExport)) Directory.Delete(tempExport, true); } catch (Exception) { }
                }
            }
            foreach (string name in AllFilesOperationNames)
                if (!done.Contains(name)) { PerfNotMeasured(name, "measurement did not run"); done.Add(name); }
        }

        // Prints the named phase timings of StartupService.Open and of the catalog cache load.
        static void PrintStartupTimings(StartupResult startup)
        {
            if (startup != null && startup.Timings != null)
                foreach (KeyValuePair<string, double> pair in startup.Timings)
                    PerfMetric("load." + pair.Key, (long)Math.Round(pair.Value));
            foreach (KeyValuePair<string, double> pair in DqixViewerStartup.LastLoadTimings)
                PerfMetric("load.startup.catalog_" + pair.Key, (long)Math.Round(pair.Value));
        }

        // One fresh-process startup on the real prepared workspace: process start to usable window, the
        // same startup broken into named phases, and the first-run start screen. The window and the start
        // screen are shown off screen and closed at once, so no dialog waits for a person.
        static int StartupProbe(string[] args)
        {
            string workspace = Value(args, "-Workspace");
            if (String.IsNullOrEmpty(workspace)) { Console.Error.WriteLine("-Workspace <folder> is required."); return 2; }
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
            if (located == null) { Console.Error.WriteLine("No checkpoint under " + resolved.Workspace); return 3; }

            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            DqixViewerTrace.Reset();
            StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            Perf("load.workspace_open", watch);
            PrintStartupTimings(startup);
            try
            {
                watch.Restart();
                DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                Perf("load.startup.viewer_construct", watch);
                watch.Restart();
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                Perf("load.startup.attach_maps", watch);
                watch.Restart();
                string unpacked = UnpackedOf(resolved.Workspace);
                if (unpacked != null) viewer.AttachPackages(unpacked);
                Perf("load.startup.attach_packages", watch);
                watch.Restart();
                viewer.AttachGameFonts(resolved.Workspace);
                AttachFontPackage(viewer, startup, resolved.Workspace);
                Perf("load.startup.attach_fonts", watch);
                watch.Restart();
                viewer.StartPosition = FormStartPosition.Manual;
                viewer.Location = new Point(-20000, -20000);
                viewer.ShowInTaskbar = false;
                viewer.Show();
                long windowCreateMs = watch.ElapsedMilliseconds;
                PerfMetric("load.startup.window_create", windowCreateMs);
                watch.Restart();
                Application.DoEvents();
                Application.DoEvents();
                Perf("load.startup.window_paint", watch);
                PerfMetric("load.startup.window_show", windowCreateMs + watch.ElapsedMilliseconds);
                PerfMetric("load.window_cold_start", processClock.ElapsedMilliseconds);
                if (DqixViewerTrace.Enabled)
                {
                    List<DqixViewerTrace.Sample> samples = new List<DqixViewerTrace.Sample>(DqixViewerTrace.Snapshot());
                    samples.Sort(delegate(DqixViewerTrace.Sample left, DqixViewerTrace.Sample right) { return right.Milliseconds.CompareTo(left.Milliseconds); });
                    foreach (DqixViewerTrace.Sample sample in samples)
                        if (sample.Kind == "work" || sample.Kind == "counter")
                            Console.Out.WriteLine("TRACE|" + sample.Phase + "|" + sample.Kind + "|" + sample.Milliseconds.ToString("0.0", CultureInfo.InvariantCulture) + "|" + sample.Operations.ToString(CultureInfo.InvariantCulture) + "|" + sample.Bytes.ToString(CultureInfo.InvariantCulture));
                }
                viewer.Close();
                viewer.Dispose();
            }
            finally { startup.Dispose(); }

            watch.Restart();
            using (RomPicker picker = new RomPicker(SourceRoot(args), ""))
            {
                picker.StartPosition = FormStartPosition.Manual;
                picker.Location = new Point(-20000, -20000);
                picker.ShowInTaskbar = false;
                picker.Show();
                Application.DoEvents();
                Application.DoEvents();
                Perf("load.start_screen", watch);
                picker.Close();
            }
            Console.Out.WriteLine("PERF-END");
            return 0;
        }

        static int PerformanceProbe(string[] args)
        {
            string workspace = Value(args, "-Workspace");
            if (String.IsNullOrEmpty(workspace)) { Console.Error.WriteLine("-Workspace <folder> is required."); return 2; }
            WorkspaceResolution resolved = Open(args, true);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            CheckpointLocator.Located located = CheckpointLocator.Find(resolved.Workspace);
            if (located == null) { Console.Error.WriteLine("No checkpoint under " + resolved.Workspace); return 3; }

            PerfNeedsWindow("load.window_cold_start");

            // 2. Warm open: the saved catalog and the asset rows the tree shows.
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            StartupResult warm = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            int rows = warm.Library == null ? 0 : warm.Library.Assets.Length;
            Perf("load.workspace_open", watch);
            PrintStartupTimings(warm);
            PerfPoint("asset rows", rows.ToString(CultureInfo.InvariantCulture));
            string build = PreparedBuildOf(resolved.Workspace) ?? warm.ManifestDirectory;

            // 3. Cold catalog build: the same open with an empty cache folder.
            string coldCache = Value(args, "-ColdCache");
            if (String.IsNullOrEmpty(coldCache)) PerfNotMeasured("load.catalog_build", "pass -ColdCache <new folder>");
            else
            {
                try
                {
                    watch.Restart();
                    StartupResult cold = StartupService.Open(resolved.Workspace, located.Checkpoint, coldCache, CancellationToken.None, delegate(string message) { });
                    int coldRows = cold.Library == null ? 0 : cold.Library.Assets.Length;
                    Perf("load.catalog_build", watch);
                    PerfPoint("cold catalog rows", coldRows.ToString(CultureInfo.InvariantCulture));
                    cold.Dispose();
                }
                catch (Exception error) { PerfNotMeasured("load.catalog_build", error.Message); }
            }

            // 3b. Preparation stage receipts, universal inventory and All Files first page.
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) PerfNotMeasured("load.prep_stage", "no prepared build");
            else
            {
                string[] receiptPaths = Directory.GetFiles(build, "stage-*.json", SearchOption.TopDirectoryOnly);
                Array.Sort(receiptPaths, StringComparer.OrdinalIgnoreCase);
                int stageReceipts = 0;
                foreach (string receiptPath in receiptPaths)
                {
                    try
                    {
                        StageReceipt.Receipt receipt = StageReceipt.Read(receiptPath);
                        if (receipt == null || String.IsNullOrEmpty(receipt.Stage)) continue;
                        PerfMetric(StageReceipt.MetricName(receipt.Stage), (long)Math.Round(receipt.TotalMilliseconds));
                        PerfPoint(StageReceipt.MetricName(receipt.Stage) + " mode", receipt.Mode ?? "");
                        stageReceipts++;
                    }
                    catch (Exception error) { PerfNotMeasured("load.prep_stage." + Path.GetFileNameWithoutExtension(receiptPath), error.Message); }
                }
                if (stageReceipts == 0) PerfNotMeasured("load.prep_stage", "no stage receipts in the build");
            }
            string romPath = Value(args, "-Rom");
            string inventoryOut = Value(args, "-InventoryOut");
            string inventoryPath = Value(args, "-Inventory");
            string writtenInventory = null;
            if (String.IsNullOrEmpty(romPath)) PerfNotMeasured("load.inventory_build", "pass -Rom <file>");
            else
            {
                try
                {
                    watch.Restart();
                    global::DqixUniversalInventoryResult built = global::DqixUniversalInventory.Build(romPath, build ?? resolved.Workspace);
                    Perf("load.inventory_build", watch);
                    PerfPoint("inventory entries", built.Entries.Count.ToString(CultureInfo.InvariantCulture));
                    if (!String.IsNullOrEmpty(inventoryOut)) writtenInventory = global::DqixUniversalInventory.Write(built, inventoryOut);
                }
                catch (Exception error) { PerfNotMeasured("load.inventory_build", error.Message); }
            }
            if (String.IsNullOrEmpty(inventoryPath))
            {
                if (!String.IsNullOrEmpty(writtenInventory)) inventoryPath = writtenInventory;
                else
                {
                    string candidate = Path.Combine(build ?? resolved.Workspace, "UNIVERSAL_INVENTORY", "universal-inventory.json");
                    if (File.Exists(candidate)) inventoryPath = candidate;
                }
            }
            if (String.IsNullOrEmpty(inventoryPath) || !File.Exists(inventoryPath))
            {
                PerfNotMeasured("load.inventory_load", "pass -Inventory <file> or -Rom with -InventoryOut");
                PerfNotMeasured("load.all_files_first_page", "no inventory JSON");
                PerfNotMeasured("load.all_files_page_change", "no inventory JSON");
                foreach (string name in AllFilesOperationNames) PerfNotMeasured(name, "no inventory JSON");
            }
            else
            {
                try
                {
                    watch.Restart();
                    Dqix.Working.DqixUniversalInventory loadedInventory = DqixUniversalInventoryJson.Load(inventoryPath);
                    Perf("load.inventory_load", watch);
                    PerfPoint("inventory loaded entries", loadedInventory.Entries.Count.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.inventory_load", error.Message); }
                Working.AllFilesPage page = null;
                bool pageLoaded = false;
                try
                {
                    page = new Working.AllFilesPage();
                    page.SetWorkspace(build ?? resolved.Workspace);
                    page.SetInventoryPath(inventoryPath);
                    watch.Restart();
                    pageLoaded = page.LoadInventory(inventoryPath);
                    if (!pageLoaded) throw new InvalidDataException(page.StatusText ?? "All Files load failed.");
                    Perf("load.all_files_first_page", watch);
                    PerfPoint("all files first page rows", page.CurrentPageRows().Length.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error)
                {
                    pageLoaded = false;
                    PerfNotMeasured("load.all_files_first_page", error.Message);
                }
                if (page != null && pageLoaded)
                {
                    try
                    {
                        if (page.PageCount <= 1) PerfNotMeasured("load.all_files_page_change", "inventory has one page");
                        else
                        {
                            watch.Restart();
                            page.GoToPage(1);
                            Perf("load.all_files_page_change", watch);
                            PerfPoint("all files page change rows", page.CurrentPageRows().Length.ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    catch (Exception error) { PerfNotMeasured("load.all_files_page_change", error.Message); }
                    MeasureAllFilesOperations(page, romPath);
                }
                else
                {
                    PerfNotMeasured("load.all_files_page_change", "first page did not load");
                    foreach (string name in AllFilesOperationNames) PerfNotMeasured(name, "first page did not load");
                }
                if (page != null) { try { page.Dispose(); } catch (Exception) { } }
            }

            // 3c. One 2D map OBG, one 3D area scene and one movie.
            string mapFile = null;
            string mapCsv = Path.Combine(build ?? String.Empty, "TEXTURE_MAPS", "obg-sources.csv");
            try
            {
                if (File.Exists(mapCsv))
                {
                    string[] mapLines = File.ReadAllLines(mapCsv);
                    if (mapLines.Length > 1)
                    {
                        int sourceColumn = 1;
                        string[] mapHeaders = mapLines[0].TrimStart('\uFEFF').Split(',');
                        for (int c = 0; c < mapHeaders.Length; c++)
                            if (String.Equals(mapHeaders[c].Trim().Trim('"'), "SourcePath", StringComparison.OrdinalIgnoreCase)) { sourceColumn = c; break; }
                        for (int r = 1; r < mapLines.Length; r++)
                        {
                            string[] mapFields = mapLines[r].Split(',');
                            if (sourceColumn >= mapFields.Length) continue;
                            string relative = mapFields[sourceColumn].Trim().Trim('"');
                            if (relative.Length == 0) continue;
                            string candidate = Path.IsPathRooted(relative) ? relative
                                : Path.Combine(build ?? String.Empty, relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
                            if (File.Exists(candidate)) { mapFile = candidate; break; }
                        }
                    }
                }
                if (String.IsNullOrEmpty(mapFile)) PerfNotMeasured("load.map_2d", "no OBG source listed in TEXTURE_MAPS/obg-sources.csv");
                else
                {
                    watch.Restart();
                    DqixObg.Resource obg = DqixObg.Read(File.ReadAllBytes(mapFile));
                    Perf("load.map_2d", watch);
                    PerfPoint("map 2d tiles", obg.TileCount.ToString(CultureInfo.InvariantCulture));
                }
            }
            catch (Exception error) { PerfNotMeasured("load.map_2d", error.Message); }
            if (warm.Library == null || warm.Library.ModelOptions == null) PerfNotMeasured("load.area_3d", "no bound model options");
            else
            {
                try
                {
                    watch.Restart();
                    using (DqixAreaScenes.Scene scene = DqixAreaScenes.Load(warm.Library.ModelOptions, "B01M05", CancellationToken.None, delegate(string message) { }))
                    {
                        Perf("load.area_3d", watch);
                        PerfPoint("area 3d states", scene.States.Count.ToString(CultureInfo.InvariantCulture));
                    }
                }
                catch (Exception error) { PerfNotMeasured("load.area_3d", error.Message); }
            }
            string movieFile = FirstFile(Path.Combine(build ?? String.Empty, "UNPACKED", "data", "data", "movie"), "*.mods");
            if (String.IsNullOrEmpty(movieFile)) PerfNotMeasured("load.movie", "no .mods movie under UNPACKED/data/data/movie");
            else
            {
                try
                {
                    watch.Restart();
                    DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(movieFile), movieFile);
                    Perf("load.movie", watch);
                    PerfPoint("movie frames", movie.FrameCount.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.movie", error.Message); }
            }

            // 4. One archive, read to its members.
            string archive = Value(args, "-Archive");
            if (String.IsNullOrEmpty(archive)) archive = FirstFile(Path.Combine(build ?? String.Empty, "UNPACKED"), "*.amdj");
            if (String.IsNullOrEmpty(archive)) archive = FirstFile(build, "*.amdj");
            if (String.IsNullOrEmpty(archive)) PerfNotMeasured("load.archive_expand", "no archive under the build");
            else
            {
                try
                {
                    watch.Restart();
                    DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archive), archive);
                    Perf("load.archive_expand", watch);
                    PerfPoint("archive members", view.Members.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.archive_expand", error.Message); }
            }

            PerfNeedsWindow("load.model_preview_first_frame");
            PerfNeedsWindow("load.texture_page");

            // 7. The audio list: the archive the sound browser list is built from.
            string sound = Value(args, "-Sound");
            if (String.IsNullOrEmpty(sound))
            {
                string soundRoot = Path.Combine(build ?? resolved.Workspace, "UNPACKED/data/data/sound");
                foreach (string name in new string[] { "se_norm.sdat", "se_btl.sdat" })
                {
                    string candidate = Path.Combine(soundRoot, name);
                    if (File.Exists(candidate)) { sound = candidate; break; }
                }
                if (String.IsNullOrEmpty(sound)) sound = FirstFile(soundRoot, "*.sdat");
            }
            if (String.IsNullOrEmpty(sound)) PerfNotMeasured("load.audio", "no sequence archive found");
            else
            {
                try
                {
                    watch.Restart();
                    byte[] bytes = File.ReadAllBytes(sound);
                    // A bank may open its list with an unused archive entry; the browser lists every used
                    // one, so the probe takes the first that reads.
                    int[] ids = DqixSdatIndex.ListFileIds(bytes, 1);
                    int archiveIndex = -1;
                    for (int candidate = 0; candidate < ids.Length; candidate++) if (ids[candidate] >= 0) { archiveIndex = candidate; break; }
                    if (archiveIndex < 0) throw new InvalidDataException("no used sequence archive entry in " + Path.GetFileName(sound));
                    DqixSseqArchive list = DqixSseqArchive.Read(bytes, archiveIndex, sound);
                    Perf("load.audio", watch);
                    PerfPoint("sound entries", list.EntryList.Count.ToString(CultureInfo.InvariantCulture));
                    PerfPoint("sound archive index", archiveIndex.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.audio", error.Message); }
            }

            // 8. One model read, then exported to glTF and verified.
            string model = Value(args, "-Model");
            if (String.IsNullOrEmpty(model)) model = FirstFile(Path.Combine(build ?? String.Empty, "TEXTURE_2D"), "*.nsbmd");
            if (String.IsNullOrEmpty(model)) model = FirstFile(build, "*.nsbmd");
            if (String.IsNullOrEmpty(model))
            {
                PerfNotMeasured("load.model", "no model under the build");
                PerfNotMeasured("load.export", "no model under the build");
                PerfNotMeasured("load.export_verify", "no model under the build");
            }
            else
            {
                try
                {
                    watch.Restart();
                    DqixNsbmdModel loadedModel = DqixNsbmd.ReadWithTextures(model, build ?? resolved.Workspace);
                    Perf("load.model", watch);
                    PerfPoint("model shapes", loadedModel.Shapes.Count.ToString(CultureInfo.InvariantCulture));
                    PerfPoint("model textures", loadedModel.Textures.Count.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error) { PerfNotMeasured("load.model", error.Message); }
                DqixGltfExport.Result result = null;
                try
                {
                    string outFolder = Value(args, "-Out");
                    if (String.IsNullOrEmpty(outFolder)) outFolder = DiagnosticFolder("performance-gltf");
                    if (Directory.Exists(outFolder)) Directory.Delete(outFolder, true);
                    Directory.CreateDirectory(outFolder);
                    watch.Restart();
                    result = DqixGltfExport.Export(model, null, outFolder);
                    Perf("load.export", watch);
                    PerfPoint("gltf files", Directory.GetFiles(outFolder).Length.ToString(CultureInfo.InvariantCulture));
                    PerfPoint("gltf meshes", result.Meshes.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception error)
                {
                    result = null;
                    PerfNotMeasured("load.export", error.Message);
                }
                if (result == null) PerfNotMeasured("load.export_verify", "export did not finish");
                else
                {
                    try
                    {
                        watch.Restart();
                        int verified = VerifyGltfExport(result);
                        Perf("load.export_verify", watch);
                        PerfPoint("gltf verified files", verified.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception error) { PerfNotMeasured("load.export_verify", error.Message); }
                }
            }
            warm.Dispose();
            Console.Out.WriteLine("PERF-END");
            return 0;
        }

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
                System.Diagnostics.Stopwatch probeWatch = System.Diagnostics.Stopwatch.StartNew();
                frame.Show();
                Application.DoEvents();
                Console.Out.WriteLine("stage first paint " + probeWatch.ElapsedMilliseconds + " ms");
                probeWatch.Restart();
                browser.LoadFromRoot(resolved.Workspace);
                Application.DoEvents();
                Console.Out.WriteLine("stage load with first page " + probeWatch.ElapsedMilliseconds + " ms");
                Console.Out.WriteLine("stages " + browser.StageTable);
                Console.Out.WriteLine("asset opens during load " + DqixResourceCatalog.HeadReads);
                // The same 129,369 paths through the name rule alone, with no entry objects made. This
                // separates the cost of deciding a family from the cost of building the rows.
                string[] identities = browser.Identities;
                System.Diagnostics.Stopwatch nameWatch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < identities.Length; i++) DqixResourceCatalog.FamilyOf(identities[i]);
                Console.Out.WriteLine("classify name rule alone " + nameWatch.ElapsedMilliseconds + " ms over " + identities.Length + " path(s)");
                Console.Out.WriteLine("load: this probe only; " + System.Diagnostics.Process.GetProcesses().Length + " process(es) on this machine, workspace " + resolved.Workspace);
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

        // Proves the two-part classification: the load opens no asset file, every row is still there,
        // and thirty selections show a proved family with its evidence and their latency.
        static int ResolveProbe(string[] args)
        {
            WorkspaceResolution resolved = WorkspaceLocator.Resolve(Value(args, "-Workspace"), AppDomain.CurrentDomain.BaseDirectory);
            if (!Directory.Exists(resolved.Workspace)) { Console.Error.WriteLine("No prepared workspace at " + resolved.Workspace); return 2; }
            using (Form frame = new Form())
            {
                frame.StartPosition = FormStartPosition.Manual; frame.Location = new Point(-20000, -20000);
                frame.ShowInTaskbar = false; frame.Size = new Size(1500, 900);
                DqixAllFilesBrowser browser = new DqixAllFilesBrowser();
                browser.Dock = DockStyle.Fill; frame.Controls.Add(browser); frame.Show(); Application.DoEvents();
                browser.LoadFromRoot(resolved.Workspace);
                Console.Out.WriteLine("rows " + browser.VisibleCount + "; asset opens during load " + DqixResourceCatalog.HeadReads);
                Console.Out.WriteLine("load: this probe only; " + System.Diagnostics.Process.GetProcesses().Length + " process(es) on this machine, workspace " + resolved.Workspace);
                int picked = 0;
                long worstUncached = 0, worstCached = 0;
                // Real head cases first: a .bin, .mes or .dat is where the head test decides something.
                List<DqixAllFileEntry> unresolved = browser.FirstUnresolvedTables(30);
                if (unresolved.Count < 30) unresolved.AddRange(browser.FirstUnresolved(30));
                List<DqixAllFileEntry> sample = new List<DqixAllFileEntry>();
                foreach (DqixAllFileEntry candidate in unresolved)
                {
                    string lower = candidate.RelativePath.ToLowerInvariant();
                    if (!lower.EndsWith(".bin") && !lower.EndsWith(".mes") && !lower.EndsWith(".dat")) continue;
                    sample.Add(candidate);
                    if (sample.Count >= 30) break;
                }
                foreach (DqixAllFileEntry candidate in unresolved)
                {
                    if (sample.Count >= 30) break;
                    if (!sample.Contains(candidate)) sample.Add(candidate);
                }
                for (int i = 0; i < sample.Count; i++)
                {
                    DqixAllFileEntry entry = sample[i];
                    if (entry == null) continue;
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    DqixResourceCatalog.Resolve(entry);
                    long uncached = (long)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                    start = System.Diagnostics.Stopwatch.GetTimestamp();
                    string cached = DqixResourceCatalog.Resolve(entry);
                    long cachedMs = (long)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                    if (uncached > worstUncached) worstUncached = uncached;
                    if (cachedMs > worstCached) worstCached = cachedMs;
                    picked++;
                    Console.Out.WriteLine("pick " + i + " " + entry.RelativePath + " | family " + entry.Family + " | " + entry.FamilyEvidence + " | uncached " + uncached + " ms, cached " + cachedMs + " ms");
                }
                if (DqixHeadCache.Shared != null) DqixHeadCache.Shared.Flush();
                Console.Out.WriteLine("cache file " + (DqixHeadCache.Shared == null ? "none" : DqixHeadCache.Shared.CachePath));
                Console.Out.WriteLine("picked " + picked + " selection(s); worst uncached " + worstUncached + " ms, worst cached " + worstCached + " ms; cache records " + (DqixHeadCache.Shared == null ? 0 : DqixHeadCache.Shared.RecordCount));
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
            // A movie proof covers the whole family unless a caller asks for fewer: the six retail
            // movies are the unit of the category, not a sample of three.
            int limit = family == "movie" ? Int32.MaxValue : 3;
            string requested = Value(args, "-Limit");
            if (!String.IsNullOrEmpty(requested)) int.TryParse(requested, out limit);
            if (family == "animation") return AnimationFamilyProof(resolved.Workspace, folder, limit);
            if (family == "package") return PackageFamilyProof(resolved.Workspace, folder, limit);
            if (family == "map") return MapFamilyProof(resolved.Workspace, folder, limit);
            int cancelAfter = 0;
            string cancelText = Value(args, "-CancelAfter");
            if (!String.IsNullOrEmpty(cancelText)) int.TryParse(cancelText, out cancelAfter);
            if (family == "movie") return MovieFamilyProof(resolved.Workspace, folder, limit, Value(args, "-RomPath"), cancelAfter);
            if (family == "font") return FontFamilyProof(resolved.Workspace, folder);
            if (family == "audio") return AudioFamilyProof(resolved.Workspace, folder);
            if (family == "cell") return CellFamilyProof(resolved.Workspace, folder, limit, Value(args, "-CellPackage"));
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

        // Cell animation: a cell bank, its character graphic, its palette and its animation bank, bound
        // only when the package holds exactly one of each. Every frame the animation record names is
        // composed through the same reader the product uses and written as a PNG, with the record facts
        // beside it. The link is the NANR frame property: it names the cell index.
        static int CellFamilyProof(string workspace, string folder, int limit, string packageFilter)
        {
            List<string> banks = new List<string>(Directory.GetFiles(workspace, "*.NCER", SearchOption.AllDirectories));
            banks.Sort(StringComparer.OrdinalIgnoreCase);
            if (!String.IsNullOrEmpty(packageFilter))
                banks = banks.FindAll(delegate(string path) { return path.IndexOf(packageFilter, StringComparison.OrdinalIgnoreCase) >= 0; });
            Console.Out.WriteLine("cell banks in the workspace " + banks.Count
                + (String.IsNullOrEmpty(packageFilter) ? String.Empty : " (filtered by " + packageFilter + ")"));
            int proved = 0, refused = 0;
            foreach (string ncerPath in banks)
            {
                if (proved >= limit) break;
                string name = Path.GetFileName(ncerPath);
                string package = Path.GetDirectoryName(Path.GetDirectoryName(ncerPath));
                try
                {
                    string[] ncgr = Directory.GetFiles(package, "*.NCGR", SearchOption.AllDirectories);
                    string[] nclr = Directory.GetFiles(package, "*.NCLR", SearchOption.AllDirectories);
                    string[] nanr = Directory.GetFiles(package, "*.NANR", SearchOption.AllDirectories);
                    if (ncgr.Length != 1 || nclr.Length != 1 || nanr.Length != 1)
                    {
                        refused++;
                        Console.Out.WriteLine("refused " + name + ": the package holds " + ncgr.Length + " NCGR, "
                            + nclr.Length + " NCLR and " + nanr.Length + " NANR, so no single pairing is bound");
                        continue;
                    }
                    DqixNitroResource cells = DqixNitroResource.Read(File.ReadAllBytes(ncerPath), ncerPath);
                    DqixNitroResource anim = DqixNitroResource.Read(File.ReadAllBytes(nanr[0]), nanr[0]);
                    DqixGraphics.Tiles tiles = DqixGraphics.ReadNcgr(File.ReadAllBytes(ncgr[0]));
                    DqixGraphics.NitroPalette palette = DqixGraphics.ReadNclr(File.ReadAllBytes(nclr[0]));
                    if (!cells.CellsDecoded) throw new InvalidDataException("the cell objects are not decoded: " + cells.LayoutNote);
                    if (!anim.AnimationDecoded) throw new InvalidDataException("the animation frames are not decoded: " + anim.LayoutNote);
                    string stem = Path.GetFileNameWithoutExtension(ncerPath) + "-" + HashFile(ncerPath).Substring(0, 8);
                    Console.Out.WriteLine(name + ": " + cells.Summary());
                    Console.Out.WriteLine(Path.GetFileName(nanr[0]) + ": " + anim.Summary());
                    int frames = 0;
                    List<Bitmap> strip = new List<Bitmap>();
                    for (int s = 0; s < anim.Sequences.Count; s++)
                    {
                        DqixNitroSequence sequence = anim.Sequences[s];
                        if (!sequence.Valid) { Console.Out.WriteLine("sequence " + s + " refused: " + sequence.Reason); continue; }
                        if (sequence.CellType != 1)
                        {
                            Console.Out.WriteLine("sequence " + s + " names multi cells (cell type 2), so it is not drawn from this cell bank");
                            continue;
                        }
                        Console.Out.WriteLine("sequence " + s + ": " + sequence.FrameCount + " frame(s), " + sequence.AnimationName
                            + ", cell type " + sequence.CellType + ", " + sequence.LoopName + ", " + sequence.Ticks + " tick(s) at 60 Hz");
                        for (int f = 0; f < sequence.Frames.Count; f++)
                        {
                            DqixNitroFrame frame = sequence.Frames[f];
                            if (frame.CellIndex < 0 || frame.CellIndex >= cells.Cells.Count)
                                throw new InvalidDataException("frame " + f + " names cell " + frame.CellIndex + ", which the bank does not hold");
                            using (Bitmap image = DqixNitroCellRaster.Compose(cells.Cells[frame.CellIndex], tiles, palette))
                            {
                                // The sequence index keeps two sequences' frames apart.
                                string path = Path.Combine(folder, stem + "-s" + s + "-frame" + f.ToString("D2") + "-cell" + frame.CellIndex.ToString("D2") + ".png");
                                image.Save(path, ImageFormat.Png);
                                Console.Out.WriteLine("  frame " + f + " duration " + frame.Duration + " shows cell " + frame.CellIndex
                                    + " at" + (frame.TranslateX == 0 && frame.TranslateY == 0 ? " the cell origin" : " (" + frame.TranslateX + "," + frame.TranslateY + ")")
                                    + " -> " + Path.GetFileName(path) + " " + image.Width + "x" + image.Height + " sha256 " + HashFile(path));
                                strip.Add(new Bitmap(image));
                                frames++;
                            }
                        }
                    }
                    if (strip.Count > 1)
                    {
                        int width = 0, height = 0;
                        foreach (Bitmap image in strip) { width += image.Width + 4; if (image.Height > height) height = image.Height; }
                        using (Bitmap sheet = new Bitmap(width, height))
                        using (Graphics graphics = Graphics.FromImage(sheet))
                        {
                            graphics.Clear(Color.FromArgb(255, 40, 40, 40));
                            int x = 0;
                            foreach (Bitmap image in strip) { graphics.DrawImageUnscaled(image, x, 0); x += image.Width + 4; }
                            string path = Path.Combine(folder, stem + "-strip.png");
                            sheet.Save(path, ImageFormat.Png);
                            Console.Out.WriteLine("  strip of " + strip.Count + " frame(s) -> " + Path.GetFileName(path) + " " + width + "x" + height);
                        }
                    }
                    foreach (Bitmap image in strip) image.Dispose();
                    string q = ((char)34).ToString();
                    string record = "{" + q + "ncer" + q + ":" + q + Path.GetFileName(ncerPath) + q + "," + q + "ncgr" + q + ":" + q + Path.GetFileName(ncgr[0]) + q
                        + "," + q + "nclr" + q + ":" + q + Path.GetFileName(nclr[0]) + q + "," + q + "nanr" + q + ":" + q + Path.GetFileName(nanr[0]) + q
                        + "," + q + "cells" + q + ":" + cells.CellCount + "," + q + "frames" + q + ":" + frames
                        + "," + q + "sequencesDecoded" + q + ":" + (anim.AnimationDecoded ? "true" : "false")
                        + "," + q + "frameDurationsAre60HzTicks" + q + ":true}";
                    File.WriteAllText(Path.Combine(folder, stem + ".cell-animation.json"), record, new UTF8Encoding(false));
                    Console.Out.WriteLine("frames written " + frames + " for " + name);
                    proved++;
                }
                catch (Exception e) { refused++; Console.Out.WriteLine("refused " + name + ": " + e.Message); }
            }
            Console.Out.WriteLine("cell banks proved " + proved + "; refused " + refused);
            return proved > 0 ? 0 : 1;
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

        // Movie: every .mods row of the build catalog is exported through the application's own
        // DqixMovieTools.ExportMp4, then the written MP4 is decoded again by the shipped FFmpeg. The
        // record names each file's size, hash, frame count and duration, and the application build that
        // wrote it. A row whose bytes are not the bytes on disk, an export that fails, or a decode that
        // disagrees with the container is a failure, never a warning.
        static int MovieFamilyProof(string workspace, string folder, int limit, string romPath, int cancelAfterSeconds)
        {
            string tool = DqixMovieTools.Locate();
            if (String.IsNullOrEmpty(tool))
            {
                Console.Out.WriteLine("movie export needs the pinned MP4 tool: " + DqixMovieTools.MissingReason);
                return 1;
            }
            Console.Out.WriteLine("movie tool " + DqixMovieTools.Source);
            DqixFfmpegProbe probe = DqixMovieTools.Probe();
            Console.Out.WriteLine("movie tool capability: " + (probe == null ? "unreadable" : probe.Describe()));
            string tried;
            string catalog = DqixMovieCensus.FindCatalog(workspace, out tried);
            List<DqixMovieResource> movies;
            try
            {
                if (String.IsNullOrEmpty(catalog))
                {
                    // The rows come from the build catalog. A folder walk here reported six movies six
                    // times, once per build folder, so it is gone: a workspace without a catalog is
                    // refused by name instead of being described from whatever .mods files it holds.
                    Console.Error.WriteLine("no build catalog (TEXTURE_EXPORT\\files.csv) under " + workspace
                        + "; the movie rows come from the catalog, so no .mods file was read from a folder scan. Looked in: " + tried);
                    return 2;
                }
                Console.Out.WriteLine("build catalog " + catalog);
                movies = DqixMovieCensus.Read(catalog);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("the movie rows were refused: " + error.Message);
                return 2;
            }
            Console.Out.WriteLine("movie rows " + movies.Count);
            for (int i = 0; i < movies.Count; i++) Console.Out.WriteLine("  row " + (i + 1) + " " + movies[i].Describe());
            // The ROM is optional, and only a proof when it is named: each whole file must appear in it.
            byte[] rom = null;
            if (!String.IsNullOrEmpty(romPath))
            {
                if (!File.Exists(romPath)) { Console.Error.WriteLine("No ROM at " + romPath); return 2; }
                rom = File.ReadAllBytes(romPath);
                string romHash = DqixMovieCensus.HashBytes(rom);
                int found = DqixMovieCensus.LocateInRom(rom, movies);
                Console.Out.WriteLine("rom " + romPath + " " + rom.Length + " byte(s), sha256 " + romHash + ", movie files found " + found + " of " + movies.Count);
                foreach (DqixMovieResource movie in movies)
                    Console.Out.WriteLine("  " + (movie.Id ?? Path.GetFileName(movie.Path)) + " at rom offset " + (movie.RomOffset < 0 ? "not found" : movie.RomOffset.ToString(CultureInfo.InvariantCulture) + " (0x" + movie.RomOffset.ToString("X", CultureInfo.InvariantCulture) + ")"));
            }
            // A cancel is armed by seconds, so the mid-batch case is measured the same way a person
            // presses Cancel: the export in flight kills its decoder, and the destination receives nothing.
            CancellationTokenSource cancelSource = null;
            System.Threading.Timer cancelTimer = null;
            if (cancelAfterSeconds > 0)
            {
                cancelSource = new CancellationTokenSource();
                cancelTimer = new System.Threading.Timer(delegate(object state) { try { cancelSource.Cancel(); } catch (Exception) { } }, null, cancelAfterSeconds * 1000, Timeout.Infinite);
                Console.Out.WriteLine("cancel armed for " + cancelAfterSeconds.ToString(CultureInfo.InvariantCulture) + " s");
            }
            Console.Out.WriteLine("batch export: " + movies.Count + " movie(s) into " + folder);
            int proved = 0, failed = 0, exported = 0;
            bool cancelled = false;
            foreach (DqixMovieResource movie in movies)
            {
                if (exported >= limit) break;
                exported++;
                string destination = Path.Combine(folder, Path.GetFileNameWithoutExtension(movie.Path) + ".mp4");
                Console.Out.WriteLine("progress " + exported.ToString(CultureInfo.InvariantCulture) + " of " + movies.Count.ToString(CultureInfo.InvariantCulture) + ": " + (movie.Id ?? "row") + " " + Path.GetFileName(movie.Path));
                DateTime started = DateTime.UtcNow;
                try
                {
                    // The product export path, unchanged: the movie page calls this same method.
                    CancellationToken token = cancelSource == null ? CancellationToken.None : cancelSource.Token;
                    string written = DqixMovieTools.ExportMp4(movie.Path, destination, token);
                    movie.Export = DqixMovieCensus.Verify(movie, destination);
                    Console.Out.WriteLine("exported " + (movie.Id ?? "row") + " " + Path.GetFileName(movie.Path) + " -> " + Path.GetFileName(destination) + ": " + movie.Export.Sentence());
                    if (movie.Export.Verified) proved++; else failed++;
                    Console.Out.WriteLine("progress " + exported.ToString(CultureInfo.InvariantCulture) + " of " + movies.Count.ToString(CultureInfo.InvariantCulture) + ": done in " + (DateTime.UtcNow - started).TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s");
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    Console.Out.WriteLine("cancelled: " + (movie.Id ?? "row") + " stopped after " + (DateTime.UtcNow - started).TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s; the export did not move a file to " + destination);
                    break;
                }
                catch (Exception error)
                {
                    failed++;
                    movie.Export = new DqixMovieExport();
                    movie.Export.File = destination;
                    movie.Export.Detail = error.Message;
                    Console.Out.WriteLine("refused " + (movie.Id ?? "row") + " " + Path.GetFileName(movie.Path) + ": " + error.Message);
                }
            }
            if (cancelTimer != null) { try { cancelTimer.Dispose(); } catch (Exception) { } }
            if (cancelSource != null) { try { cancelSource.Dispose(); } catch (Exception) { } }
            string census = Path.Combine(folder, "movies-census.json");
            try { File.WriteAllText(census, MovieCensusJson(movies, catalog, romPath, rom)); Console.Out.WriteLine("census " + census); }
            catch (Exception error) { Console.Out.WriteLine("census not written: " + error.Message); }
            // The leftovers are counted, not assumed: a cancelled export must leave no part file behind.
            string staging = DqixMovieTools.StagingFolder;
            int leftover = 0;
            if (!String.IsNullOrEmpty(staging) && Directory.Exists(staging))
            {
                try { leftover = Directory.GetFileSystemEntries(staging, "*", SearchOption.AllDirectories).Length; }
                catch (Exception) { }
            }
            int finished = 0;
            try { finished = Directory.GetFiles(folder, "*.mp4").Length; } catch (Exception) { }
            Console.Out.WriteLine("staging leftovers: " + leftover.ToString(CultureInfo.InvariantCulture) + " item(s) under " + (String.IsNullOrEmpty(staging) ? "no staging folder" : staging));
            Console.Out.WriteLine("mp4 files written: " + finished.ToString(CultureInfo.InvariantCulture) + " of " + movies.Count.ToString(CultureInfo.InvariantCulture));
            if (cancelled) Console.Out.WriteLine("batch cancelled after " + exported.ToString(CultureInfo.InvariantCulture) + " of " + movies.Count.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("movies proved " + proved + "; refused or unverified " + failed + "; rows " + movies.Count);
            if (cancelled) return 3;
            return proved > 0 && failed == 0 ? 0 : 1;
        }

        // The machine-readable record: each movie's contract fields, its ROM offset when a ROM was
        // named, and what the export wrote and the decode said. The build that did the work is named
        // by path, size, version and hash, so the record cannot refer to an unnamed binary.
        static string MovieCensusJson(List<DqixMovieResource> movies, string catalog, string romPath, byte[] rom)
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\n  \"family\": \"movie\",\n");
            json.Append("  \"generated\": \"").Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append("\",\n");
            string app = null;
            try { app = Environment.ProcessPath; } catch (Exception) { }
            if (String.IsNullOrEmpty(app)) { try { app = Application.ExecutablePath; } catch (Exception) { } }
            json.Append("  \"app\": {");
            if (!String.IsNullOrEmpty(app) && File.Exists(app))
            {
                json.Append("\"exe\": \"").Append(DqixMovieCensus.Escape(app)).Append("\", \"bytes\": ").Append(new FileInfo(app).Length.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"sha256\": \"").Append(DqixMovieCensus.HashFile(app)).Append("\"");
                try { json.Append(", \"version\": \"").Append(DqixMovieCensus.Escape(System.Diagnostics.FileVersionInfo.GetVersionInfo(app).FileVersion ?? "" )).Append("\""); } catch (Exception) { }
            }
            else json.Append("\"exe\": \"\", \"note\": \"the process path was not readable\"");
            json.Append("},\n");
            DqixFfmpegProbe tool = DqixMovieTools.Probe();
            json.Append("  \"ffmpeg\": {");
            if (tool != null)
            {
                json.Append("\"path\": \"").Append(DqixMovieCensus.Escape(tool.BinaryPath)).Append("\", \"version\": \"").Append(DqixMovieCensus.Escape(tool.Version)).Append("\"");
                json.Append(", \"mods\": ").Append(tool.Mods ? "true" : "false").Append(", \"mobiclip\": ").Append(tool.Mobiclip ? "true" : "false");
                try { json.Append(", \"sha256\": \"").Append(DqixMovieCensus.HashFile(tool.BinaryPath)).Append("\""); } catch (Exception) { }
            }
            else json.Append("\"note\": \"the converter was not found\"");
            json.Append("},\n");
            json.Append("  \"rom\": {");
            if (rom != null)
            {
                json.Append("\"path\": \"").Append(DqixMovieCensus.Escape(romPath)).Append("\", \"bytes\": ").Append(rom.Length.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"sha256\": \"").Append(DqixMovieCensus.HashBytes(rom)).Append("\", \"checked\": true");
            }
            else json.Append("\"checked\": false, \"note\": \"no -RomPath was given, so no row was compared with the ROM\"");
            json.Append("},\n");
            json.Append("  \"catalog\": \"").Append(DqixMovieCensus.Escape(catalog ?? "none")).Append("\",\n");
            json.Append("  \"movies\": [");
            long frames = 0;
            double seconds = 0.0;
            int audio = 0, exported = 0, verified = 0;
            for (int i = 0; i < movies.Count; i++)
            {
                DqixMovieResource movie = movies[i];
                frames += movie.FrameCount;
                seconds += movie.DurationSeconds;
                if (movie.HasAudio) audio++;
                if (movie.Export != null && movie.Export.Produced) exported++;
                if (movie.Export != null && movie.Export.Verified) verified++;
                if (i > 0) json.Append(',');
                json.Append("\n    {\"id\": \"").Append(DqixMovieCensus.Escape(movie.Id)).Append("\"");
                json.Append(", \"source\": \"").Append(DqixMovieCensus.Escape(movie.Source)).Append("\"");
                json.Append(", \"path\": \"").Append(DqixMovieCensus.Escape(movie.Path)).Append("\"");
                json.Append(", \"bytes\": ").Append(movie.Bytes.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"sha256\": \"").Append(movie.Sha256).Append("\"");
                json.Append(", \"container\": \"").Append(DqixMovieCensus.Escape(movie.Container)).Append("\"");
                json.Append(", \"videoCodec\": ").Append(movie.VideoCodec.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"codec\": \"").Append(DqixMovieCensus.Escape(movie.CodecName)).Append("\"");
                json.Append(", \"width\": ").Append(movie.Width.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"height\": ").Append(movie.Height.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"frameRate\": ").Append(movie.FrameRate.ToString("0.###", CultureInfo.InvariantCulture));
                json.Append(", \"frameCount\": ").Append(movie.FrameCount.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"durationSeconds\": ").Append(movie.DurationSeconds.ToString("0.######", CultureInfo.InvariantCulture));
                json.Append(", \"duration\": \"").Append(movie.DurationText).Append("\"");
                json.Append(", \"hasAudio\": ").Append(movie.HasAudio ? "true" : "false");
                json.Append(", \"audioCodec\": ").Append(movie.AudioCodec.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"channels\": ").Append(movie.Channels.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"sampleRate\": ").Append(movie.SampleRate.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"keyFrames\": ").Append(movie.KeyFrameCount.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"romOffset\": ").Append(movie.RomOffset.ToString(CultureInfo.InvariantCulture));
                json.Append(", \"exportCapability\": \"MP4 (MPEG-4 Part 2), one video track, no audio track\"");
                json.Append(", \"export\": ");
                if (movie.Export == null) json.Append("null");
                else
                {
                    json.Append("{\"produced\": ").Append(movie.Export.Produced ? "true" : "false");
                    json.Append(", \"file\": \"").Append(DqixMovieCensus.Escape(movie.Export.File)).Append("\"");
                    if (movie.Export.Produced)
                    {
                        json.Append(", \"bytes\": ").Append(movie.Export.Bytes.ToString(CultureInfo.InvariantCulture));
                        json.Append(", \"sha256\": \"").Append(movie.Export.Sha256).Append("\"");
                        json.Append(", \"decodedFrames\": ").Append(movie.Export.DecodedFrames.ToString(CultureInfo.InvariantCulture));
                        json.Append(", \"decodedSeconds\": ").Append(movie.Export.DecodedSeconds.ToString("0.######", CultureInfo.InvariantCulture));
                        json.Append(", \"width\": ").Append(movie.Export.DecodedWidth.ToString(CultureInfo.InvariantCulture));
                        json.Append(", \"height\": ").Append(movie.Export.DecodedHeight.ToString(CultureInfo.InvariantCulture));
                        json.Append(", \"frameRate\": ").Append(movie.Export.DecodedRate.ToString("0.###", CultureInfo.InvariantCulture));
                        json.Append(", \"videoCodec\": \"").Append(DqixMovieCensus.Escape(movie.Export.VideoCodec)).Append("\"");
                    }
                    json.Append(", \"verified\": ").Append(movie.Export.Verified ? "true" : "false");
                    json.Append(", \"detail\": \"").Append(DqixMovieCensus.Escape(movie.Export.Detail)).Append("\"}");
                }
                // The export object is closed above; this closes the movie object itself.
                json.Append("}");
            }
            json.Append("\n  ],\n");
            json.Append("  \"totals\": {\"movies\": ").Append(movies.Count.ToString(CultureInfo.InvariantCulture));
            json.Append(", \"frames\": ").Append(frames.ToString(CultureInfo.InvariantCulture));
            json.Append(", \"durationSeconds\": ").Append(seconds.ToString("0.######", CultureInfo.InvariantCulture));
            json.Append(", \"withAudio\": ").Append(audio.ToString(CultureInfo.InvariantCulture));
            json.Append(", \"exported\": ").Append(exported.ToString(CultureInfo.InvariantCulture));
            json.Append(", \"verified\": ").Append(verified.ToString(CultureInfo.InvariantCulture)).Append("}\n}\n");
            return json.ToString();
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
            CheckpointLocator.Scan probeScan = CheckpointLocator.ScanWorkspace(resolved.Workspace);
            CheckpointLocator.Located located = probeScan.Located;
            if (located == null)
            {
                Console.Error.WriteLine("No prepared workspace was found under " + resolved.Workspace);
                foreach (string rejected in probeScan.Rejected) Console.Error.WriteLine("Why: " + rejected);
                if (probeScan.Rejected.Count == 0) Console.Error.WriteLine("Why: no checkpoint was found under a build folder.");
                return 2;
            }
            Console.Out.WriteLine("Build state: " + probeScan.Located.Activation);
            string pictures = Value(args, "-Screenshots");
            if (!String.IsNullOrEmpty(pictures)) Directory.CreateDirectory(pictures);
            StartupResult startup = StartupService.Open(resolved.Workspace, located.Checkpoint, Value(args, "-CacheDirectory"), CancellationToken.None, delegate(string message) { });
            try
            {
                DqixTextureViewer viewer = new DqixTextureViewer(startup.Library, Path.Combine(resolved.Workspace, "VIEWER_USER_DATA"));
                viewer.SuppressErrorDialogs = true;
                if (startup.Maps != null && startup.Maps.Length > 0) viewer.AttachMaps(startup.Maps);
                string unpacked = UnpackedOf(resolved.Workspace);
                if (unpacked != null) viewer.AttachPackages(unpacked);
                viewer.AttachGameFonts(resolved.Workspace);
                AttachFontPackage(viewer, startup, resolved.Workspace);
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
                string exampleWorkspace = Path.Combine(Path.GetDirectoryName(picture), "example-workspace");
                using (RomPicker picker = new RomPicker(AppDomain.CurrentDomain.BaseDirectory, exampleWorkspace))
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
                    Button start = FindButton(picker, "Start");
                    TextBox rom = FindBox(picker, "ROM path");
                    TextBox workspace = FindBox(picker, "Workspace path");
                    bool hasWorkspaceBrowse = picker.Controls.Find("WorkspaceBrowse", true).Length == 1;
                    bool hasList = picker.Controls.Find("StageResults", true).Length == 1;
                    bool workspaceShown = workspace != null && workspace.Text == exampleWorkspace;
                    step.Passed = prepare != null && !prepare.Enabled && start != null && !start.Enabled &&
                        rom != null && workspaceShown && hasWorkspaceBrowse && hasList;
                    step.Detail = "workspace path box with the chosen path, workspace Browse, ROM path box, Prepare and Start (disabled until a supported ROM or prepared workspace is found) and stage list present" +
                        (workspace == null ? " - workspace path box missing" : workspaceShown ? "" : " - workspace path box does not show the chosen path") +
                        (hasWorkspaceBrowse ? "" : " - workspace Browse button missing") +
                        (prepare == null ? " - Prepare button missing" : "") +
                        (start == null ? " - Start button missing" : "") + "; picture: " + picture;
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
            DqixRuntimeLayout.EnsureBundledTools(options.Workspace);
            DqixBundledSources.Materialize(options.Workspace);
            options.CodeFolder = DqixBundledSources.CodeFolder;
            options.ConverterPath = DqixRuntimeLayout.FindConverter(options.Workspace, options.CodeDirectory);
            foreach (string name in new string[] { "DQIXAssetExplorer.exe", "DQIXAssetExplorer.dll", "DQIXAssetExplorer.deps.json", "DQIXAssetExplorer.runtimeconfig.json" })
            {
                string file = Path.Combine(options.CodeDirectory, name);
                if (File.Exists(file)) options.HelperHashes[name] = Dqix.Working.StartupService.Identity(file).SHA256;
            }
            foreach (string name in DqixBundledSources.CodeFiles)
            {
                string file = DqixBundledSources.TryCodeFile(options.CodeDirectory, name);
                if (file != null) options.HelperHashes[name] = Dqix.Working.StartupService.Identity(file).SHA256;
            }
            Dqix.Working.StartupService.BindCompiledIdentity(options);
            if (options.HelperHashes.Count + options.CompiledIdentity.Count < 4) throw new InvalidDataException("The application build output is incomplete: the model code identity needs four bound parts.");
            return options;
        }

        static int MapScene(string[] args, string mapId)
        {
            WorkspaceResolution resolved = Open(args, true);
            string output = Value(args, "-Out");
            if (String.IsNullOrEmpty(output)) { Console.Error.WriteLine("-MapScene needs -Out <folder>."); return 2; }
            Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(resolved.Workspace);
            if (located == null) { Console.Error.WriteLine("-MapScene needs a prepared workspace."); return 2; }
            Dictionary<string, object> checkpoint = new Dqix.Data.DqixJsonSerializer().DeserializeObject(File.ReadAllText(located.Checkpoint)) as Dictionary<string, object>;
            object recorded;
            string build = checkpoint != null && checkpoint.TryGetValue("DataWorkspace", out recorded) && recorded != null ? Convert.ToString(recorded, CultureInfo.InvariantCulture) : null;
            string checkpointBuild = Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint));
            if (!String.IsNullOrEmpty(build)) build = Dqix.Preparation.PreparationPaths.Resolve(checkpointBuild, build);
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) build = checkpointBuild;
            ProtectExports(resolved.Workspace, AppDomain.CurrentDomain.BaseDirectory, args, build);
            DqixModelOptions options = ModelOptionsFor(build, AppDomain.CurrentDomain.BaseDirectory);
            bool includeCollision = !HasSwitch(args, "-NoCollision");
            DqixMapGeometryExport.Result result;
            try { result = DqixMapGeometryExport.ExportScene(options, mapId, output, CancellationToken.None, includeCollision); }
            catch (Exception failure) { Console.Error.WriteLine("Map scene export failed: " + failure.Message); return 1; }
            Console.Out.WriteLine("MapId = " + result.MapId);
            Console.Out.WriteLine("Scene = " + result.GltfPath);
            Console.Out.WriteLine("Buffer = " + result.BinPath);
            Console.Out.WriteLine("Scene nodes = " + result.SceneNodes.ToString(CultureInfo.InvariantCulture) + ", meshes = " + result.SceneMeshes.ToString(CultureInfo.InvariantCulture) +
                ", materials = " + result.SceneMaterials.ToString(CultureInfo.InvariantCulture) + ", images = " + result.SceneImages.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Model parts = " + result.ModelParts.ToString(CultureInfo.InvariantCulture) + ", vertices = " + result.ModelVertices.ToString(CultureInfo.InvariantCulture) + ", triangles = " + result.ModelTriangles.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Model bounds = " + result.MinX.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MinY.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MinZ.ToString("0.####", CultureInfo.InvariantCulture) + " / " +
                result.MaxX.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MaxY.ToString("0.####", CultureInfo.InvariantCulture) + " " + result.MaxZ.ToString("0.####", CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Collision nodes = " + result.SceneCollisionNodes.ToString(CultureInfo.InvariantCulture) + ", parts = " + result.CollisionParts.ToString(CultureInfo.InvariantCulture) + ", vertices = " + result.CollisionVertices.ToString(CultureInfo.InvariantCulture) + ", triangles = " + result.CollisionTriangles.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Missing components = " + result.SceneMissingComponents.ToString(CultureInfo.InvariantCulture) + ", missing markers = " + result.SceneMissingMarkers.ToString(CultureInfo.InvariantCulture) + ", omitted rotations = " + result.OmittedPlacements.ToString(CultureInfo.InvariantCulture));
            Console.Out.WriteLine("Report = " + result.SceneReportPath);
            Console.Out.WriteLine("Archives = " + result.AmblPath + " " + result.AmblSHA256 + ", " + result.AmdjPath + " " + result.AmdjSHA256);
            return 0;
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
            string checkpointBuild = Path.GetDirectoryName(Path.GetDirectoryName(located.Checkpoint));
            if (!String.IsNullOrEmpty(build)) build = Dqix.Preparation.PreparationPaths.Resolve(checkpointBuild, build);
            if (String.IsNullOrEmpty(build) || !Directory.Exists(build)) build = checkpointBuild;
            ProtectExports(resolved.Workspace, AppDomain.CurrentDomain.BaseDirectory, args, build);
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
            PerfMetric("load.prep_rom", (long)Math.Round(run.TotalMilliseconds));
            foreach (StageOutcome outcome in run.Stages)
            {
                if (outcome.Milliseconds > 0) PerfMetric("load.prep_stage." + outcome.Name, (long)Math.Round(outcome.Milliseconds));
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
            // The verified semantic index is produced by the generator compiled into this
            // executable, so a prepared workspace opens with Monsters and Equipment populated
            // without a repository script. A failure here does not hide the prepared build: the
            // viewer can retry the same step from its rebuild action.
            try
            {
                string semanticSummary = Dqix.Working.DqixSemanticIndexService.Ensure(run.BuildDirectory, false);
                Console.Out.WriteLine("Semantic index: " + semanticSummary);
            }
            catch (Exception semanticError)
            {
                Console.Out.WriteLine("Semantic index not generated: " + semanticError.Message);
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
            DqixGltfExport.Result result;
            try { result = DqixGltfExport.Export(modelPath, String.IsNullOrEmpty(clipPath) ? null : clipPath, output); }
            catch (InvalidDataException error)
            {
                // A damaged model is a refusal a person can cause, so it becomes one sentence that names
                // the file, says what is wrong and says what to do next (F-07).
                throw new Refusal("Cannot read " + modelPath + ". The model file is damaged or cannot be read as a model: " + error.Message + " Choose a model file that is intact, then run again.");
            }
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
            string romPath = Value(args, "-RomPath");
            string romSha256 = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(romSha256))
            {
                if (!String.IsNullOrEmpty(romPath) && File.Exists(romPath)) romSha256 = DqixRomImport.Read(romPath).SHA256;
                else romSha256 = new string('0', 64);
            }
            string status;
            try
            {
                status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, romSha256, stageName,
                    delegate(string message) { Console.Out.WriteLine(message); }, TokenWhenStaging(args, buildDirectory, stageName), romPath);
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
            // The source tree is the application folder, never whatever folder the shell happened to use.
            if (String.IsNullOrEmpty(sourceRoot)) sourceRoot = SourceRoot(args);
            string romSha256 = Value(args, "-RomSHA256");
            if (String.IsNullOrEmpty(romSha256)) romSha256 = new string('0', 64);
            string status = Dqix.Preparation.PrepareService.RunSingleStage(buildDirectory, sourceRoot, romSha256, "candidates",
                delegate(string message) { Console.Out.WriteLine(message); }, CancellationToken.None);
            Console.Out.WriteLine("STAGECANDIDATES " + status);
            return 0;
        }

        // One place registers what no export may write into: the ROM and its containing folder, the data
        // workspace (with its viewer folder) and the application folder. Every exporter goes through
        // DqixExportRules, so this single call covers all of them. The ROM may be named by either
        // spelling the command line accepts, and both are registered when both are present.
        static void ProtectExports(string workspace, string codeDirectory, string[] args, string buildDirectory)
        {
            // The workspace is protected as managed source data, except the one folder the contract
            // sets aside for the user's exports. Without this exception the Exports folder could not
            // be used at all, because it is inside the protected workspace.
            DqixExportRules.AllowFolder(Path.Combine(workspace, "Exports"));
            DqixExportRules.ProtectFolder(workspace);
            DqixExportRules.ProtectFolder(Path.Combine(workspace, "VIEWER_USER_DATA"));
            DqixExportRules.ProtectFolder(codeDirectory);
            if (!String.IsNullOrEmpty(buildDirectory)) DqixExportRules.ProtectFolder(buildDirectory);
            foreach (string option in new string[] { "-RomPath", "-Prepare" })
            {
                string romPath = Value(args, option);
                if (!String.IsNullOrEmpty(romPath)) DqixExportRules.ProtectRom(romPath);
            }
            // The shell can also be started with the ROM named in the environment and no ROM
            // argument. That is the ROM the All Files page and the session open, so its folder and
            // the folders above it must be protected too.
            foreach (string variable in new string[] { "DQIX_ROM", "DQIX_ROM_PATH" })
            {
                string romPath = Environment.GetEnvironmentVariable(variable);
                if (!String.IsNullOrEmpty(romPath) && File.Exists(romPath)) DqixExportRules.ProtectRom(romPath);
            }
        }

        // Removes one staged movie export folder after its owning process has ended. The folder must be
        // a staged folder of the form <...>\Staging\movies\<32 hex digits> and must not be a link, so
        // this helper can never delete anything else even if it is started with other arguments.
        static int SweepStagedFolder(string folder, string[] args)
        {
            try
            {
                string full;
                try { full = Dqix.Preparation.AtomicFile.Resolve(folder).TrimEnd('\\', '/'); }
                catch (Exception) { return 2; }
                string name = Path.GetFileName(full);
                if (name == null || name.Length != 32) return 2;
                foreach (char digit in name) if (!Uri.IsHexDigit(digit)) return 2;
                string movies = Path.GetDirectoryName(full);
                string staging = String.IsNullOrEmpty(movies) ? null : Path.GetDirectoryName(movies);
                if (String.IsNullOrEmpty(staging) || String.IsNullOrEmpty(movies)) return 2;
                if (!String.Equals(Path.GetFileName(movies), DqixRuntimeLayout.MoviesFolderName, StringComparison.OrdinalIgnoreCase)) return 2;
                if (!String.Equals(Path.GetFileName(staging), DqixRuntimeLayout.StagingFolderName, StringComparison.OrdinalIgnoreCase)) return 2;
                if (!Directory.Exists(full)) return 0;
                if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return 2;
                int owner = 0;
                string ownerText = Value(args, "-Owner");
                if (!String.IsNullOrEmpty(ownerText)) Int32.TryParse(ownerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out owner);
                while (owner > 0 && Directory.Exists(full) && OwnerAlive(owner)) Thread.Sleep(400);
                for (int attempt = 0; attempt < 40 && Directory.Exists(full); attempt++)
                {
                    // Refuse a path that became a link or gained a linked ancestor while waiting.
                    try { Dqix.Preparation.AtomicFile.Resolve(full); }
                    catch (Exception) { return 2; }
                    try
                    {
                        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return 2;
                        Directory.Delete(full, true);
                    }
                    catch (Exception) { }
                    if (Directory.Exists(full)) Thread.Sleep(250);
                }
                return Directory.Exists(full) ? 1 : 0;
            }
            catch (Exception) { return 1; }
        }

        static bool OwnerAlive(int processId)
        {
            try
            {
                using (System.Diagnostics.Process owner = System.Diagnostics.Process.GetProcessById(processId))
                    return !owner.HasExited;
            }
            catch (Exception) { return false; }
        }

        static bool HasSwitch(string[] args, string name)
        {
            foreach (string arg in args) if (String.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// The token after a switch, or null. A token that starts with a dash is another switch, not a
        /// value: "-Prepare -RomPath x" names no ROM to -Prepare, and reading "-RomPath" as a file path
        /// produced the refusal "ROM not found: -RomPath" instead of saying that no ROM was named.
        /// </summary>
        static string Value(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (String.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1] != null && args[i + 1].StartsWith("-", StringComparison.Ordinal) ? null : args[i + 1];
            return null;
        }

        /// <summary>
        /// The ROM a preparation reads: the value after -Prepare, else the value after -RomPath, so the
        /// two spellings a caller may use name one ROM.
        /// </summary>
        static string PrepareRom(string[] args)
        {
            string rom = Value(args, "-Prepare");
            if (String.IsNullOrEmpty(rom)) rom = Value(args, "-RomPath");
            return rom;
        }
    }
}
