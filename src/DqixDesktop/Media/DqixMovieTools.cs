using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Movies are decoded by an external FFmpeg binary. FFmpeg 4.4 added both the `mods` demuxer and the
// `mobiclip` video decoder, so a newer FFmpeg opens a .mods file directly; this repo carries no
// FFmpeg code. The binary is located once and its own decoder list is checked before any work starts,
// so a converter that cannot open a .mods file is refused by name instead of failing halfway.
// How the preview fits the movie into its panel. Fit keeps the movie's own aspect and centres it;
// Fill stretches to the panel; OneToOne draws the native pixels and crops when the panel is smaller.
public enum DqixMoviePreviewScale
{
    Fit,
    Fill,
    OneToOne
}

// The MP4 export size. Native is the movie's own 256x192. Large is 3x (768x576 for 256x192),
// a smooth Lanczos upscale that keeps the same 4:3 aspect.
public enum DqixMovieExportSize
{
    Native,
    Large
}

public static class DqixMovieTools
{
    // The Mobiclip decoder emits 8-bit 4:2:0 YCgCo planes (12 bits per pixel). The preview paints
    // BT.709, which is the matrix the player converts. The MP4 export uses BT.601 because standard-
    // definition MPEG-4 is commonly decoded with BT.601 even when the file carries a colour tag.
    // The conversion is explicit and fast=true keeps the YCgCo-to-YCbCr matrix only, without a
    // second transfer/gamut conversion that shifted cyan. The stream is tagged smpte170m so players
    // that honour tags and players that assume BT.601 agree.
    public const string YcgcoToBt709 = "colorspace=space=bt709:range=tv:primaries=bt709:trc=bt709:ispace=ycgco:irange=pc:iprimaries=bt709:itrc=bt709";
    public const string YcgcoToBt601 = "colorspace=space=smpte170m:range=tv:primaries=smpte170m:trc=smpte170m:ispace=ycgco:irange=pc:iprimaries=bt709:itrc=bt709:fast=true";
    public const int LargeExportScale = 3;

    // The workspace Runtime folder first, because a single-file build materialises its tools there.
    // Then the application's own folder, where the source tree and the release bundle keep it, then the
    // folders a bundle extracted itself into. There is no current-directory search and no PATH search:
    // the converter ships with the product.
    static readonly string[] RelativeCandidates = new string[]
    {
        @"ffmpeg.exe",
        @"tools\ffmpeg\ffmpeg.exe",
        @"tools\ffmpeg\bin\ffmpeg.exe",
    };

    /// <summary>The workspace's Runtime\tools folder, set by startup before any panel runs.</summary>
    public static string RuntimeToolsFolder;
    /// <summary>Extra read-only tool roots, such as a single-file bundle's extraction folder.</summary>
    public static readonly List<string> ExtraRoots = new List<string>();

    /// <summary>The workspace's Staging\movies folder, where a part file is written before it is moved.</summary>
    public static string StagingFolder;

    /// <summary>Takes the workspace the application runs in. Called once, from the entry point.</summary>
    public static void UseWorkspace(string workspaceRoot)
    {
        if (String.IsNullOrEmpty(workspaceRoot)) { RuntimeToolsFolder = null; StagingFolder = null; }
        else
        {
            string root = Path.GetFullPath(workspaceRoot);
            RuntimeToolsFolder = Path.Combine(Path.Combine(root, "Runtime"), "tools");
            StagingFolder = Path.Combine(Path.Combine(root, "Staging"), "movies");
        }
        Forget();
    }

    public const string Requirement = "FFmpeg 4.4 or newer is required: it carries the MODS demuxer and the MobiClip decoder. "
        + "The application ships it in the workspace Runtime folder or beside the application exe; DQIX_FFMPEG may name another copy.";

    // Found once and reused. Null means the binary was not found; MissingReason says why.
    static string located;
    static bool shipped;
    static bool searched;
    static DqixFfmpegProbe probe;

    public static string Locate()
    {
        if (searched) return located;
        searched = true;
        List<string> roots = new List<string>();
        if (!String.IsNullOrEmpty(RuntimeToolsFolder)) roots.Add(RuntimeToolsFolder);
        try { roots.Add(AppDomain.CurrentDomain.BaseDirectory); } catch (Exception) { }
        foreach (string extra in ExtraRoots) if (!String.IsNullOrEmpty(extra)) roots.Add(extra);
        foreach (string root in roots)
        {
            if (String.IsNullOrEmpty(root)) continue;
            foreach (string relative in RelativeCandidates)
            {
                string candidate = Path.Combine(root, relative);
                if (File.Exists(candidate)) { located = Path.GetFullPath(candidate); shipped = true; probe = null; return located; }
            }
        }
        // The copy the application already carries. A source-tree build keeps it in tools\ffmpeg of the
        // tree it runs from; a published build carries it inside its own assembly. Both are checked
        // against the recorded hash, so a file of the right name is never taken for the tool.
        string tree = PinnedInTree();
        if (tree != null) { located = tree; shipped = true; probe = null; return located; }
        string carried = PinnedFromAssembly();
        if (carried != null) { located = carried; shipped = true; probe = null; return located; }
        // One explicit override, for a build that carries no copy. It is a path a user or a test names,
        // not a search of whatever happens to be on the machine.
        string chosen = Environment.GetEnvironmentVariable("DQIX_FFMPEG");
        if (!String.IsNullOrEmpty(chosen) && File.Exists(chosen))
        { located = Path.GetFullPath(chosen); shipped = false; return located; }
        return null;
    }

    // The binary that will run, and where it came from, in one sentence a failure can quote.
    public static string Source
    {
        get
        {
            string found = Locate();
            if (found == null) return null;
            return found + (shipped ? " (shipped with the app)" : " (named by DQIX_FFMPEG, not shipped with the app)");
        }
    }

    // The pinned movie decoder. The same value is recorded by the runtime layout that writes the
    // embedded copy into a workspace; this class checks the file it will run against it.
    public const string FfmpegSHA256 = "6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d";
    const string FfmpegResourceName = "DQIXAssetExplorer.Tools.ffmpeg.exe";

    // The full path, or null when the file is absent or is not the pinned bytes.
    static string Pinned(string path)
    {
        try
        {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                return String.Equals(hash, FfmpegSHA256, StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(path) : null;
            }
        }
        catch (Exception) { return null; }
    }

    // tools\ffmpeg\ffmpeg.exe above the application folder: the tree a built application runs from.
    static string PinnedInTree()
    {
        try
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            for (int step = 0; step < 6 && !String.IsNullOrEmpty(folder); step++)
            {
                string candidate = Pinned(Path.Combine(Path.Combine(Path.Combine(folder, "tools"), "ffmpeg"), "ffmpeg.exe"));
                if (candidate != null) return candidate;
                folder = Path.GetDirectoryName(folder.TrimEnd('\\', '/'));
            }
        }
        catch (Exception) { }
        return null;
    }

    // The copy inside this assembly, written into the workspace tool folder as startup does for the
    // model converter, then checked before it is used.
    static string PinnedFromAssembly()
    {
        if (String.IsNullOrEmpty(RuntimeToolsFolder)) return null;
        try
        {
            System.Reflection.Assembly assembly = System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly();
            using (Stream embedded = assembly.GetManifestResourceStream(FfmpegResourceName))
            {
                if (embedded == null) return null;
                string target = Path.Combine(RuntimeToolsFolder, "ffmpeg.exe");
                string present = Pinned(target);
                if (present != null) return present;
                Directory.CreateDirectory(RuntimeToolsFolder);
                string part = target + ".part";
                using (FileStream output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None)) embedded.CopyTo(output);
                if (Pinned(part) == null) { try { File.Delete(part); } catch (Exception) { } return null; }
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);
                return Pinned(target);
            }
        }
        catch (Exception) { return null; }
    }

    // Windows kills every process in a job object when the last handle of that job closes, and this
    // application's handle closes when the application ends, however it ends. Every converter started
    // here is put in that one job, so a killed application cannot leave a converter running.
    static IntPtr job;
    const int JobObjectExtendedLimitInformation = 9;
    const uint KillOnJobClose = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    struct JobBasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize, Affinity;
        public uint ActiveProcessLimit, PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JobIoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JobExtendedLimits
    {
        public JobBasicLimits BasicLimitInformation;
        public JobIoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr attributes, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr handle, int informationClass, IntPtr information, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr handle, IntPtr process);

    static IntPtr Job()
    {
        if (job != IntPtr.Zero) return job;
        IntPtr created = CreateJobObject(IntPtr.Zero, null);
        if (created == IntPtr.Zero) return IntPtr.Zero;
        JobExtendedLimits limits = new JobExtendedLimits();
        limits.BasicLimitInformation.LimitFlags = KillOnJobClose;
        int size = Marshal.SizeOf(typeof(JobExtendedLimits));
        IntPtr block = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limits, block, false);
            SetInformationJobObject(created, JobObjectExtendedLimitInformation, block, (uint)size);
        }
        finally { Marshal.FreeHGlobal(block); }
        job = created;
        return job;
    }

    /// <summary>Puts a converter this class started into the application's job, so it dies with the application.</summary>
    internal static void Own(Process process)
    {
        if (process == null) return;
        try
        {
            IntPtr handle = Job();
            if (handle == IntPtr.Zero) return;
            AssignProcessToJobObject(handle, process.Handle);
        }
        catch (Exception) { }
    }

    // A hard kill skips the finally that removes the staged folder, and a converter cannot clean up a
    // file it was writing when it died. One hidden watcher therefore owns that folder: it waits while the
    // folder exists and this application is alive, and removes the folder once the application is gone.
    // It is started only for an export, it names one folder, and it deletes nothing else. The watcher
    // is this same executable with the hidden -SweepStagedFolder mode (Program.SweepStagedFolder), so
    // the product needs no PowerShell and no other script host at run time.
    static void WatchStage(string stage)
    {
        try
        {
            string exe = Application.ExecutablePath;
            if (String.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            // Only the application's own executable can run the helper. A host that compiled this
            // helper into another program (Windows PowerShell, a test host) or a dll started directly
            // (dotnet app.dll) gives another executable path, which would start the wrong program.
            // A published artifact is renamed with its commit suffix by ci/Save-DqixArtifact.ps1
            // (DQIXAssetExplorer-<12 hex>.exe), so that exact artifact name is accepted too.
            System.Reflection.Assembly self = typeof(DqixMovieTools).Assembly;
            string selfName = self.GetName().Name;
            string fileName = Path.GetFileNameWithoutExtension(exe);
            bool ownName = String.Equals(fileName, selfName, StringComparison.OrdinalIgnoreCase);
            bool artifactName = fileName.Length == selfName.Length + 13
                && fileName.StartsWith(selfName + "-", StringComparison.OrdinalIgnoreCase);
            if (artifactName)
            {
                for (int digit = selfName.Length + 1; digit < fileName.Length; digit++)
                    if (!Uri.IsHexDigit(fileName[digit])) { artifactName = false; break; }
            }
            if (!ownName && !artifactName) return;
            string arguments = "-SweepStagedFolder \"" + stage.Replace("\"", "\\\"") + "\" -Owner "
                + Process.GetCurrentProcess().Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ProcessStartInfo info = new ProcessStartInfo(exe, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process watcher = Process.Start(info)) { }
        }
        catch (Exception) { }
    }

    public static void Forget() { located = null; shipped = false; searched = false; probe = null; }

    public static string MissingReason
    {
        get { return Locate() != null ? null : Requirement; }
    }

    /// <summary>
    /// One plain sentence for a person, or null when this build can play a movie. The movie page prints
    /// it at load and beside a refused Play or Export, so a build without its decoder says why instead
    /// of showing a dead panel. It names the three cases: no binary, a binary that did not answer, and a
    /// binary that answers but has no MODS demuxer or no MobiClip decoder.
    /// </summary>
    public static string PlainReason
    {
        get
        {
            string found = Locate();
            if (found == null)
                return "This build has no movie decoder, so movies cannot play or export. Put ffmpeg.exe in the workspace Runtime\\tools folder, or use a build that carries it.";
            DqixFfmpegProbe asked = Probe();
            if (asked == null)
                return "The movie decoder at " + found + " did not answer, so movies cannot play or export.";
            if (!asked.Usable)
                return "The movie decoder at " + found + " cannot open a .mods movie: " + asked.Reason + ". Movies cannot play or export with it.";
            return null;
        }
    }

    // What the binary can actually do, asked once and cached with the binary it describes. A .mods
    // file needs the `mods` demuxer for the container and the `mobiclip` decoder for the pictures;
    // a build with one and not the other is named as such instead of being called usable.
    public static DqixFfmpegProbe Probe()
    {
        if (probe != null) return probe;
        string binary = Locate();
        if (binary == null) return null;
        DqixFfmpegProbe found = new DqixFfmpegProbe();
        found.BinaryPath = binary;
        found.Source = Source;
        found.Version = FirstLine(Run(binary, "-hide_banner -version", CancellationToken.None).ErrorOrOutput);
        DqixProcessResult decoders = Run(binary, "-hide_banner -decoders", CancellationToken.None);
        found.Mobiclip = HasEntry(decoders.Text(), "mobiclip");
        DqixProcessResult formats = Run(binary, "-hide_banner -formats", CancellationToken.None);
        found.Mods = HasEntry(formats.Text(), "mods");
        List<string> missing = new List<string>();
        if (!found.Mods) missing.Add("no `mods` demuxer");
        if (!found.Mobiclip) missing.Add("no `mobiclip` decoder");
        found.Usable = missing.Count == 0;
        found.Reason = found.Usable ? null : String.Join(" and ", missing.ToArray()) + " in " + found.Version;
        probe = found;
        return probe;
    }

    // One entry of an ffmpeg capability list is a flag column and a name column, then a description.
    static bool HasEntry(string listing, string name)
    {
        if (String.IsNullOrEmpty(listing)) return false;
        foreach (string raw in listing.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            string[] parts = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && String.Equals(parts[1], name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    static string FirstLine(string text)
    {
        if (String.IsNullOrEmpty(text)) return "an unnamed FFmpeg build";
        string trimmed = text.Trim();
        int at = trimmed.IndexOf('\n');
        if (at > 0) trimmed = trimmed.Substring(0, at).Trim();
        int copyright = trimmed.IndexOf(" Copyright", StringComparison.OrdinalIgnoreCase);
        if (copyright > 0) trimmed = trimmed.Substring(0, copyright).Trim();
        return trimmed.Length <= 100 ? trimmed : trimmed.Substring(0, 100);
    }

    public static bool IsMovie(string path)
    {
        return !String.IsNullOrEmpty(path) && String.Equals(Path.GetExtension(path), ".mods", StringComparison.OrdinalIgnoreCase);
    }

    // The file's own size and rate come from the container reader, not from a guess.
    public static string Describe(string moviePath)
    {
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        return "Movie: " + movie.Width + "x" + movie.Height + " at " + movie.Fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
            + " fps, " + movie.FrameCount + " frame(s), duration " + DurationText(movie.FrameCount, movie.Fps)
            + ", " + movie.KeyFrameCount + " keyframe(s), audio " + DqixModsMovie.AudioCodecName(movie.AudioCodec) + ".";
    }

    // Frames over rate is the only duration these bytes describe: the container holds no timestamp.
    public static string DurationText(int frames, float rate)
    {
        if (rate <= 0f) return "no rate";
        return TimeSpan.FromSeconds(frames / (double)rate).ToString(@"hh\:mm\:ss\.fff", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Writes an MP4 at the file's own size and rate. The destination is refused when it exists.
    public static string ExportMp4(string moviePath, string destination) { return ExportMp4(moviePath, destination, DqixMovieExportSize.Native, CancellationToken.None); }
    public static string ExportMp4(string moviePath, string destination, DqixMovieExportSize size) { return ExportMp4(moviePath, destination, size, CancellationToken.None); }
    public static string ExportMp4(string moviePath, string destination, CancellationToken cancel) { return ExportMp4(moviePath, destination, DqixMovieExportSize.Native, cancel); }

    // The MP4 is written to a part file in the workspace Staging folder and moved to the destination
    // only when FFmpeg has finished with exit 0. A cancel, a crash or an FFmpeg failure therefore
    // leaves no partial MP4 at the destination; the part file is deleted on the way out, and a restart
    // sweeps anything a crash left behind.
    public static string ExportMp4(string moviePath, string destination, DqixMovieExportSize size, CancellationToken cancel)
    {
        if (size != DqixMovieExportSize.Native && size != DqixMovieExportSize.Large) throw new ArgumentException("Unknown MP4 export size.", "size");
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (String.IsNullOrEmpty(StagingFolder)) throw new InvalidOperationException("No workspace is configured, so there is no Staging folder for the MP4 part file.");
        if (!File.Exists(moviePath)) throw new FileNotFoundException("Movie file not found.", moviePath);
        string full = DqixExportRules.RequireNewFile(destination, "MP4 file name");
        string binary = Locate();
        if (binary == null) throw new InvalidOperationException(Requirement);
        DqixFfmpegProbe found = Probe();
        if (found == null || !found.Usable)
            throw new InvalidOperationException("FFmpeg at " + binary + " cannot convert a .mods movie: " + (found == null ? "its capability list could not be read." : found.Reason) + "." + " " + Requirement);
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        string rate = movie.Fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        int outWidth = movie.Width, outHeight = movie.Height;
        string filter = YcgcoToBt601;
        if (size == DqixMovieExportSize.Large)
        {
            outWidth = movie.Width * LargeExportScale;
            outHeight = movie.Height * LargeExportScale;
            filter += ",scale=" + outWidth + ":" + outHeight + ":flags=lanczos";
        }
        // One staged folder per export, so the start sweep removes a crashed export as a folder and the
        // destination never receives a file that FFmpeg did not finish.
        string stage = Path.Combine(StagingFolder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        WatchStage(stage);
        string part = Path.Combine(stage, "movie.part.mp4");
        try
        {
            // The LGPL build has no libx264, so the MP4 carries MPEG-4 Part 2 video, which every player opens.
            // The colour tags are written explicitly; the BT.601 matrix matches the fallback that SD
            // MPEG-4 players use, so the picture does not depend on whether the player reads the tag.
            string arguments = "-v error -nostdin -n -i \"" + moviePath + "\" -vf \"" + filter + "\" -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -r " + rate + " -an -color_primaries smpte170m -color_trc smpte170m -colorspace smpte170m -color_range tv \"" + part + "\"";
            ProcessStartInfo info = new ProcessStartInfo(binary, arguments);
            info.UseShellExecute = false; info.CreateNoWindow = true; info.RedirectStandardError = true;
            using (Process process = Process.Start(info))
            {
                // A3's Own ties the converter to the app, so it dies with the app. The async reader and
                // the wait loop are the cancel path: a stop kills FFmpeg and throws at once.
                Own(process);
                StringBuilder errorLog = new StringBuilder();
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs data)
                {
                    if (data.Data == null) return;
                    lock (errorLog) { if (errorLog.Length < 65536) errorLog.AppendLine(data.Data); }
                };
                process.BeginErrorReadLine();
                bool stopped = false;
                while (!process.WaitForExit(25))
                {
                    if (!cancel.IsCancellationRequested) continue;
                    stopped = true;
                    try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
                    break;
                }
                if (stopped || cancel.IsCancellationRequested) throw new OperationCanceledException(cancel);
                if (process.ExitCode != 0 || !File.Exists(part))
                    throw new InvalidDataException("FFmpeg refused the export: " + binary + " exited " + process.ExitCode
                        + " and wrote no usable file. " + Trim(errorLog.ToString()));
            }
            // The move is the only step that makes the destination appear, and it is one step.
            File.Move(part, full);
            long bytes = new FileInfo(full).Length;
            return "Exported " + Path.GetFileName(full) + " (" + bytes + " bytes, " + outWidth + "x" + outHeight + " at " + rate + " fps).";
        }
        finally
        {
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (Exception) { }
        }
    }

    public static string Trim(string text)
    {
        if (String.IsNullOrEmpty(text)) return "no message";
        text = text.Trim();
        return text.Length <= 300 ? text : text.Substring(0, 300) + "...";
    }

    // One child process with its error stream drained while it runs, so a chatty decoder cannot fill
    // the pipe and stall the wait. A cancel kills the child, waits for it, then joins the drain: no
    // process and no pipe is left behind when this returns.
    internal static DqixProcessResult Run(string binary, string arguments, CancellationToken cancel)
    {
        ProcessStartInfo info = new ProcessStartInfo(binary, arguments);
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardError = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardInput = true;
        Process process = new Process();
        process.StartInfo = info;
        StringBuilder error = new StringBuilder();
        StringBuilder output = new StringBuilder();
        process.Start();
        Own(process);
        Thread drainError = Drain(process.StandardError, error);
        Thread drainOutput = Drain(process.StandardOutput, output);
        bool cancelled = false;
        while (true)
        {
            if (process.WaitForExit(100)) break;
            if (!cancel.IsCancellationRequested) continue;
            cancelled = true;
            try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
            try { process.WaitForExit(5000); } catch (Exception) { }
            break;
        }
        if (!drainError.Join(5000)) { }
        if (!drainOutput.Join(5000)) { }
        int exit = -1;
        try { exit = process.ExitCode; } catch (Exception) { }
        DqixProcessResult result = new DqixProcessResult();
        result.ExitCode = exit;
        lock (error) result.Error = error.ToString();
        lock (output) result.Output = output.ToString();
        try { process.Dispose(); } catch (Exception) { }
        if (cancelled) throw new OperationCanceledException(cancel);
        return result;
    }

    static Thread Drain(StreamReader reader, StringBuilder target)
    {
        Thread thread = new Thread(new ThreadStart(delegate
        {
            try
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    lock (target) { if (target.Length < 16384) target.AppendLine(line); }
            }
            catch (Exception) { }
        }));
        thread.IsBackground = true;
        thread.Start();
        return thread;
    }
}

// What one FFmpeg binary reported about itself, kept with the path it came from.
public sealed class DqixFfmpegProbe
{
    public string BinaryPath, Source, Version, Reason;
    public bool Mobiclip, Mods, Usable;

    public string Describe()
    {
        string text = Version + " at " + BinaryPath + "; mods demuxer " + (Mods ? "present" : "missing")
            + ", mobiclip decoder " + (Mobiclip ? "present" : "missing");
        return Usable ? text + "." : text + " - this build cannot open a .mods movie.";
    }
}

public sealed class DqixProcessResult
{
    public int ExitCode;
    public string Output = String.Empty;
    public string Error = String.Empty;
    // Some ffmpeg builds split their banner between the two streams; capability lists are read from
    // whichever stream carried them.
    public string Text() { return Output + Error; }
    public string ErrorOrOutput { get { return String.IsNullOrEmpty(Output) ? Error : Output; } }
}

// Small preview surface. FFmpeg writes raw BT.709 YUV420p frames to its standard output after the
// same YCgCo-to-BT.709 filter the exporter uses; the reader converts each frame with the standard
// BT.709 matrix and the surface paints the newest one at the file's own rate. Stop kills the child,
// waits for it and joins both readers, so closing the app leaves no converter running.
public sealed class DqixMoviePlayer : Control
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Process process;
    Thread reader, errorReader;
    volatile bool stopped;
    // Set when the decoder's pipe closes, so Playing turns false at the last frame without a Stop.
    volatile bool ended;
    volatile Bitmap frame;
    volatile int frames;
    volatile bool paused;
    long shiftTicks;
    double startSeconds;
    string currentPath;
    int totalFrames;
    double durationSeconds;
    public int FramesShown { get { return frames; } }
    public bool Paused { get { return paused; } }
    public bool HasMovie { get { return !String.IsNullOrEmpty(currentPath); } }
    public int TotalFrames { get { return totalFrames; } }
    public double DurationSeconds { get { return durationSeconds; } }
    public double PositionSeconds { get { return fps > 0 ? startSeconds + frames / (double)fps : startSeconds; } }
    public Bitmap CurrentFrame { get { return frame; } }
    int width, height;
    float fps;
    DqixMoviePreviewScale previewScale = DqixMoviePreviewScale.Fit;
    public string StatusText { get; private set; }

    /// <summary>How the newest frame fills this control. Fit is the default.</summary>
    public DqixMoviePreviewScale PreviewScale
    {
        get { return previewScale; }
        set
        {
            if (previewScale == value) return;
            previewScale = value;
            Invalidate();
        }
    }

    /// <summary>
    /// The rectangle a frame occupies inside a panel. Fit is the largest box with the frame's own
    /// aspect, centred; Fill is the whole panel; OneToOne is the native frame size, centred and
    /// cropped by the panel when it is smaller. A zero panel or frame gives an empty rectangle.
    /// </summary>
    public static Rectangle FrameBox(Size panel, int frameWidth, int frameHeight, DqixMoviePreviewScale mode)
    {
        if (panel.Width <= 0 || panel.Height <= 0 || frameWidth <= 0 || frameHeight <= 0) return Rectangle.Empty;
        if (mode == DqixMoviePreviewScale.Fill) return new Rectangle(0, 0, panel.Width, panel.Height);
        if (mode == DqixMoviePreviewScale.OneToOne)
            return new Rectangle((panel.Width - frameWidth) / 2, (panel.Height - frameHeight) / 2, frameWidth, frameHeight);
        double scale = Math.Min((double)panel.Width / frameWidth, (double)panel.Height / frameHeight);
        int width = Math.Max(1, (int)Math.Round(frameWidth * scale));
        int height = Math.Max(1, (int)Math.Round(frameHeight * scale));
        return new Rectangle((panel.Width - width) / 2, (panel.Height - height) / 2, width, height);
    }

    // Held for the swap of the newest picture and for the paint that draws it, so a picture is never
    // disposed under the pen.
    readonly object paintLock = new object();

    public DqixMoviePlayer()
    {
        Name = "MoviePlayer"; BackColor = Color.Black; Height = 160;
        DoubleBuffered = true;
        timer.Tick += delegate { Invalidate(); };
    }

    public bool Playing { get { Process active = process; return active != null && !stopped && !ended; } }

    // The rate Play used, and whether the decoder child has finished. A probe that stops at a fixed
    // frame count cannot tell a whole movie from a broken one, so it waits on these instead.
    public float Rate { get { return fps; } }
    // The delay between frames in milliseconds, from the file's own rate. Zero before Play.
    public double FrameDelayMilliseconds { get { return FrameDelayFor(fps); } }

    // One frame's slot at a rate read from the movie header or a catalog row. Never a fixed rate.
    public static double FrameDelayFor(float rate)
    {
        return rate > 0f ? 1000.0 / rate : 0.0;
    }
    public bool Finished
    {
        get
        {
            Process active = process;
            if (active == null) return true;
            try { return active.HasExited; } catch (Exception) { return true; }
        }
    }

    public string Play(string moviePath)
    {
        return PlayFrom(moviePath, 0, false);
    }
    public string Seek(double seconds)
    {
        if (String.IsNullOrEmpty(currentPath)) return "No movie is loaded.";
        double total = durationSeconds;
        if (seconds < 0) seconds = 0;
        if (total > 0 && seconds > total) seconds = total;
        // Seeking while paused shows the target frame and stays paused; the Pause/Resume button and the
        // player state stay in step. Seeking while playing keeps playing.
        return PlayFrom(currentPath, seconds, paused);
    }
    public void Pause()
    {
        if (!Playing || paused) return;
        // The lock is the same one the reader takes around the frame swap, so once Pause returns no
        // further frame can be counted or painted as paused.
        lock (paintLock)
        {
            if (!Playing || paused) return;
            paused = true;
            StatusText = "Movie paused at " + PositionSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s.";
        }
    }
    public void Resume()
    {
        if (!paused) return;
        paused = false;
        StatusText = "Playing " + Path.GetFileName(currentPath ?? "") + " at " + fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps.";
    }
    string PlayFrom(string moviePath, double fromSeconds, bool keepPaused)
    {
        Stop();
        string ffmpeg = DqixMovieTools.Locate();
        if (ffmpeg == null) { StatusText = DqixMovieTools.Requirement; return StatusText; }
        DqixFfmpegProbe probe = DqixMovieTools.Probe();
        if (probe == null || !probe.Usable)
        {
            StatusText = "FFmpeg at " + ffmpeg + " cannot open a .mods movie: " + (probe == null ? "its capability list could not be read." : probe.Reason) + ".";
            return StatusText;
        }
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        width = movie.Width; height = movie.Height; fps = movie.Fps <= 0 ? 12f : movie.Fps;
        currentPath = moviePath; totalFrames = movie.FrameCount;
        durationSeconds = fps > 0 ? movie.FrameCount / (double)fps : 0;
        // FFmpeg's input seek lands on the frame that covers the requested time (floor(time * fps)).
        // Snap to that frame's own timestamp so the position label and the frame sequence stay on the
        // source timeline, and a seek to the very end shows the last frame instead of writing none.
        int startFrame = 0;
        if (fps > 0 && fromSeconds > 0)
        {
            startFrame = (int)Math.Floor(fromSeconds * fps + 0.000001);
            if (startFrame < 0) startFrame = 0;
            if (totalFrames > 0 && startFrame >= totalFrames) startFrame = totalFrames - 1;
        }
        double start = fps > 0 ? startFrame / (double)fps : 0;
        startSeconds = start;
        string seekArgs = start > 0 ? "-ss " + start.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " " : "";
        ProcessStartInfo info = new ProcessStartInfo(ffmpeg, "-v error -hide_banner -nostdin " + seekArgs + "-i \"" + moviePath + "\" -vf \"" + DqixMovieTools.YcgcoToBt709 + "\" -f rawvideo -pix_fmt yuv420p -");
        info.UseShellExecute = false; info.CreateNoWindow = true; info.RedirectStandardOutput = true; info.RedirectStandardError = true;
        process = Process.Start(info);
        DqixMovieTools.Own(process);
        // The readers hold the child they were started for, not the field Stop() clears, so a Stop
        // during a read cannot turn into a null reference inside a background thread.
        Process child = process;
        string source = probe.Source;
        stopped = false; ended = false; frames = 0; paused = keepPaused; shiftTicks = 0;
        int frameBytes = width * height * 3 / 2;
        Thread thread = new Thread(delegate()
        {
            byte[] buffer = new byte[frameBytes];
            Stream output = child.StandardOutput.BaseStream;
            // Paced from the first frame that is ready: frame n is presented at n / fps seconds.
            // The reader free-ran before, so a 99.67 s movie played through in about 2 s.
            System.Diagnostics.Stopwatch clock = null;
            try
            {
                while (!stopped)
                {
                    int read = 0;
                    while (read < frameBytes)
                    {
                        int step = output.Read(buffer, read, frameBytes - read);
                        if (step <= 0) return;
                        read += step;
                    }
                    if (clock == null) clock = System.Diagnostics.Stopwatch.StartNew();
                    // Hold this frame until its slot at the file's own rate. The wait stops when the
                    // pipe is behind, and the last few milliseconds spin because Sleep rounds up to
                    // the system timer. A pause shifts the clock so the frame after resume keeps its slot.
                    // The pause check runs inside the wait as well: a frame must not slip out after
                    // Pause returns, and the first frame of a paused seek is still shown.
                    long due = (long)(frames * (double)System.Diagnostics.Stopwatch.Frequency / fps);
                    long margin = System.Diagnostics.Stopwatch.Frequency / 64;
                    while (!stopped)
                    {
                        if (paused && frames > 0)
                        {
                            long pauseBegan = clock.ElapsedTicks;
                            while (!stopped && paused) Thread.Sleep(10);
                            if (stopped) return;
                            shiftTicks += clock.ElapsedTicks - pauseBegan;
                            continue;
                        }
                        long ahead = due - (clock.ElapsedTicks - shiftTicks);
                        if (ahead <= 0) break;
                        if (ahead > margin) Thread.Sleep(2); else Thread.SpinWait(50);
                    }
                    if (stopped) return;
                    Bitmap next = Convert(buffer, width, height);
                    // The picture the window is drawing stays alive until the window has finished with
                    // it: the swap and the dispose take the same short lock as the paint. Without this,
                    // a dispose could land inside GDI+ drawing and the paint would throw. The paused
                    // check under the lock closes the window between the due wait and the swap.
                    Bitmap previous = null;
                    bool shown = false;
                    lock (paintLock)
                    {
                        if (stopped) { next.Dispose(); return; }
                        if (!(paused && frames > 0)) { previous = frame; frame = next; frames++; shown = true; }
                    }
                    if (!shown)
                    {
                        long pauseBegan = clock.ElapsedTicks;
                        while (!stopped && paused) Thread.Sleep(10);
                        if (stopped) { next.Dispose(); return; }
                        shiftTicks += clock.ElapsedTicks - pauseBegan;
                        lock (paintLock)
                        {
                            if (stopped) { next.Dispose(); return; }
                            previous = frame; frame = next; frames++;
                        }
                    }
                    if (previous != null) previous.Dispose();
                }
            }
            catch (Exception) { }
            finally
            {
                // The pipe closed: the movie is over. A user Stop sets stopped first, so this only
                // speaks for a movie that ran to its last frame.
                if (!stopped)
                {
                    ended = true;
                    timer.Stop();
                    StatusText = "End of movie after " + frames + " frame(s).";
                }
            }
        });
        thread.IsBackground = true; reader = thread;
        thread.Start();
        // The error stream is drained from the first frame on, so the pipe never fills and a refusal
        // can be quoted without waiting for the child to exit.
        StringBuilder error = new StringBuilder();
        Thread drain = new Thread(delegate()
        {
            try
            {
                string line;
                while ((line = child.StandardError.ReadLine()) != null)
                    lock (error) { if (error.Length < 4096) error.AppendLine(line); }
            }
            catch (Exception) { }
        });
        drain.IsBackground = true; errorReader = drain;
        drain.Start();
        // Round up, so the repaint timer never fires faster than the movie frame rate.
        timer.Interval = Math.Max(10, (int)Math.Ceiling(FrameDelayFor(fps)));
        timer.Start();
        StatusText = keepPaused
            ? "Movie paused at " + start.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s after seeking at "
                + fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps with " + source + "."
            : "Playing " + Path.GetFileName(moviePath)
                + (start > 0 ? " from " + start.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s" : "")
                + " at " + fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps with " + source + ".";
        // A binary that starts but writes no frames must say so, and name itself.
        Thread watch = new Thread(delegate()
        {
            try
            {
                Thread.Sleep(200);
                while (!stopped && frames == 0 && !child.HasExited) Thread.Sleep(50);
                if (frames != 0 || stopped) return;
                string message;
                lock (error) message = error.ToString();
                if (!stopped) StatusText = "FFmpeg wrote no frames: " + source + ". " + DqixMovieTools.Trim(message);
            }
            catch (Exception) { }
        });
        watch.IsBackground = true;
        watch.Start();
        return StatusText;
    }

    // Cancel and close both come here: the child is killed and waited for, then both reader threads
    // are joined, so nothing of the converter is left running behind a closed window.
    public void Stop()
    {
        stopped = true;
        paused = false;
        timer.Stop();
        Process active = process;
        process = null;
        if (active != null)
        {
            try { if (!active.HasExited) active.Kill(); } catch (Exception) { }
            try { active.WaitForExit(5000); } catch (Exception) { }
        }
        Thread frames = reader, errors = errorReader;
        reader = null; errorReader = null;
        if (frames != null) { try { frames.Join(2000); } catch (Exception) { } }
        if (errors != null) { try { errors.Join(2000); } catch (Exception) { } }
        if (active != null) { try { active.Dispose(); } catch (Exception) { } }
        StatusText = "Movie stopped.";
    }

    static Bitmap Convert(byte[] yuv, int width, int height)
    {
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            int stride = data.Stride;
            byte[] line = new byte[stride];
            int chromaWidth = width / 2, chromaOffset = width * height;
            for (int y = 0; y < height; y++)
            {
                int row = y * width, chromaRow = (y / 2) * chromaWidth;
                for (int x = 0; x < width; x++)
                {
                    int value = yuv[row + x];
                    int u = yuv[chromaOffset + chromaRow + (x / 2)] - 128;
                    int v = yuv[chromaOffset + width * height / 4 + chromaRow + (x / 2)] - 128;
                    int c = value - 16;
                    // BT.709 limited-range YCbCr to RGB, the same matrix FFmpeg wrote into the pipe.
                    line[x * 4 + 2] = Clip((298 * c + 459 * v + 128) >> 8);
                    line[x * 4 + 1] = Clip((298 * c - 55 * u - 136 * v + 128) >> 8);
                    line[x * 4] = Clip((298 * c + 541 * u + 128) >> 8);
                }
                System.Runtime.InteropServices.Marshal.Copy(line, 0, data.Scan0 + y * stride, stride);
            }
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    static byte Clip(int value) { return (byte)(value < 0 ? 0 : value > 255 ? 255 : value); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        lock (paintLock)
        {
            Bitmap current = frame;
            if (current == null)
            {
                e.Graphics.Clear(Color.Black);
                return;
            }
            e.Graphics.Clear(BackColor);
            Rectangle box = FrameBox(ClientSize, current.Width, current.Height, previewScale);
            if (box.Width <= 0 || box.Height <= 0) return;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            e.Graphics.DrawImage(current, box);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); timer.Dispose(); Bitmap current = frame; if (current != null) current.Dispose(); }
        base.Dispose(disposing);
    }
}
