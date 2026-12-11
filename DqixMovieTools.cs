using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Movies are decoded by an external FFmpeg binary. FFmpeg 4.4 added both the `mods` demuxer and the
// `mobiclip` video decoder, so a newer FFmpeg opens a .mods file directly; this repo carries no
// FFmpeg code. The binary is located once and its own decoder list is checked before any work starts,
// so a converter that cannot open a .mods file is refused by name instead of failing halfway.
public static class DqixMovieTools
{
    // The application's own folder first: the published build ships ffmpeg.exe beside the
    // executable with its licence. tools\ffmpeg is the source-tree place, and PATH is the last
    // fallback. The binary that ran is reported, so a failure names the build it came from.
    static readonly string[] RelativeCandidates = new string[]
    {
        @"ffmpeg.exe",
        @"tools\ffmpeg\ffmpeg.exe",
        @"tools\ffmpeg\bin\ffmpeg.exe",
    };

    public const string Requirement = "FFmpeg 4.4 or newer is required: it carries the MODS demuxer and the MobiClip decoder. "
        + "Place ffmpeg.exe beside the application exe or in tools\\ffmpeg inside the application folder, or put it on PATH.";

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
        try { roots.Add(AppDomain.CurrentDomain.BaseDirectory); } catch (Exception) { }
        try { roots.Add(Directory.GetCurrentDirectory()); } catch (Exception) { }
        foreach (string root in roots)
        {
            if (String.IsNullOrEmpty(root)) continue;
            foreach (string relative in RelativeCandidates)
            {
                string candidate = Path.Combine(root, relative);
                if (File.Exists(candidate)) { located = Path.GetFullPath(candidate); shipped = true; probe = null; return located; }
            }
        }
        string path = Environment.GetEnvironmentVariable("PATH");
        if (!String.IsNullOrEmpty(path))
            foreach (string folder in path.Split(Path.PathSeparator))
            {
                if (String.IsNullOrEmpty(folder)) continue;
                string candidate = Path.Combine(folder.Trim(), "ffmpeg.exe");
                if (File.Exists(candidate)) { located = Path.GetFullPath(candidate); shipped = false; probe = null; return located; }
            }
        return null;
    }

    // The binary that will run, and where it came from, in one sentence a failure can quote.
    public static string Source
    {
        get
        {
            string found = Locate();
            if (found == null) return null;
            return found + (shipped ? " (shipped with the app)" : " (found on PATH, not shipped with the app)");
        }
    }

    public static void Forget() { located = null; shipped = false; searched = false; probe = null; }

    public static string MissingReason
    {
        get { return Locate() != null ? null : Requirement; }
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
            + " fps, " + movie.FrameCount + " frame(s), " + movie.KeyFrameCount + " keyframe(s).";
    }

    // Writes an MP4 at the file's own size and rate. The destination is refused before any work starts
    // and the finished file is moved in at the end, so a cancel or a decoder refusal leaves no file
    // that could be mistaken for a finished export.
    public static string ExportMp4(string moviePath, string destination)
    {
        return ExportMp4(moviePath, destination, CancellationToken.None);
    }

    public static string ExportMp4(string moviePath, string destination, CancellationToken cancel)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (String.IsNullOrEmpty(moviePath) || !File.Exists(moviePath)) throw new FileNotFoundException("Movie file not found.", moviePath);
        string full = DqixExportRules.RequireNewFile(destination, "MP4 file name");
        string binary = Locate();
        if (binary == null) throw new InvalidOperationException(Requirement);
        DqixFfmpegProbe found = Probe();
        if (found == null || !found.Usable)
            throw new InvalidOperationException("FFmpeg at " + binary + " cannot convert a .mods movie: " + (found == null ? "its capability list could not be read." : found.Reason) + "." + " " + Requirement);
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        string rate = movie.Fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        string folder = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        // The LGPL build has no libx264, so the MP4 carries MPEG-4 Part 2 video, which every player opens.
        string part = Path.Combine(Path.GetTempPath(), "dqix-mp4-" + Guid.NewGuid().ToString("N") + ".part.mp4");
        string arguments = "-v error -hide_banner -y -nostdin -i \"" + moviePath + "\" -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -r " + rate + " -an \"" + part + "\"";
        try
        {
            DqixProcessResult result = Run(binary, arguments, cancel);
            if (result.ExitCode != 0 || !File.Exists(part) || new FileInfo(part).Length == 0)
                throw new InvalidDataException("FFmpeg refused the export: " + found.BinaryPath + " exited " + result.ExitCode
                    + " and wrote no usable file. " + Trim(result.Error));
            File.Move(part, full);
        }
        finally
        {
            try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { }
        }
        return "Exported " + Path.GetFileName(full) + " (" + new FileInfo(full).Length + " bytes, " + movie.Width + "x" + movie.Height
            + " at " + rate + " fps) with " + found.BinaryPath + ".";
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

// Small preview surface. FFmpeg writes raw YUV420p frames to its standard output; the reader converts
// each frame with the documented YCgCo formula (Cg in the U plane, Co in the V plane, as the DS
// variant stores them) and the surface paints the newest one at the file's own rate. Stop kills the
// child, waits for it and joins both readers, so closing the app leaves no converter running.
public sealed class DqixMoviePlayer : Control
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Process process;
    Thread reader, errorReader;
    volatile bool stopped;
    volatile Bitmap frame;
    int frames;
    public int FramesShown { get { return frames; } }
    public Bitmap CurrentFrame { get { return frame; } }
    int width, height;
    float fps;
    public string StatusText { get; private set; }

    public DqixMoviePlayer()
    {
        Name = "MoviePlayer"; BackColor = Color.Black; Height = 160;
        DoubleBuffered = true;
        timer.Tick += delegate { Invalidate(); };
    }

    public bool Playing { get { Process active = process; return active != null && !stopped; } }

    public string Play(string moviePath)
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
        ProcessStartInfo info = new ProcessStartInfo(ffmpeg, "-v error -hide_banner -nostdin -i \"" + moviePath + "\" -f rawvideo -pix_fmt yuv420p -");
        info.UseShellExecute = false; info.CreateNoWindow = true; info.RedirectStandardOutput = true; info.RedirectStandardError = true;
        process = Process.Start(info);
        // The readers hold the child they were started for, not the field Stop() clears, so a Stop
        // during a read cannot turn into a null reference inside a background thread.
        Process child = process;
        string source = probe.Source;
        stopped = false; frames = 0;
        int frameBytes = width * height * 3 / 2;
        Thread thread = new Thread(delegate()
        {
            byte[] buffer = new byte[frameBytes];
            Stream output = child.StandardOutput.BaseStream;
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
                    Bitmap next = Convert(buffer, width, height);
                    Bitmap previous = frame;
                    frame = next;
                    frames++;
                    if (previous != null) previous.Dispose();
                }
            }
            catch (Exception) { }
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
        timer.Interval = Math.Max(10, (int)(1000 / fps));
        timer.Start();
        StatusText = "Playing " + Path.GetFileName(moviePath) + " at " + fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps with " + source + ".";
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
                    int cg = yuv[chromaOffset + chromaRow + (x / 2)] - 128;
                    int co = yuv[chromaOffset + width * height / 4 + chromaRow + (x / 2)] - 128;
                    int t = value - cg;
                    line[x * 4 + 2] = Clip(t + co); line[x * 4 + 1] = Clip(value + cg); line[x * 4] = Clip(t - co);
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
        Bitmap current = frame;
        if (current == null)
        {
            e.Graphics.Clear(Color.Black);
            return;
        }
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        e.Graphics.DrawImage(current, new Rectangle(0, 0, Width, Height));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); timer.Dispose(); Bitmap current = frame; if (current != null) current.Dispose(); }
        base.Dispose(disposing);
    }
}
