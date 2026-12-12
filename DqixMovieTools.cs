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
// FFmpeg code. The binary is located once and reported, and every surface says plainly when it is
// missing instead of failing later.
public static class DqixMovieTools
{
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
                if (File.Exists(candidate)) { located = Path.GetFullPath(candidate); shipped = true; return located; }
            }
        }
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

    public static void Forget() { located = null; shipped = false; searched = false; }

    public static string MissingReason
    {
        get { return Locate() != null ? null : Requirement; }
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

    // Writes an MP4 at the file's own size and rate. The destination is refused when it exists.
    public static string ExportMp4(string moviePath, string destination) { return ExportMp4(moviePath, destination, CancellationToken.None); }

    // The MP4 is written to a part file in the workspace Staging folder and moved to the destination
    // only when FFmpeg has finished with exit 0. A cancel, a crash or an FFmpeg failure therefore
    // leaves no partial MP4 at the destination; the part file is deleted on the way out, and a restart
    // sweeps anything a crash left behind.
    public static string ExportMp4(string moviePath, string destination, CancellationToken cancel)
    {
        string ffmpeg = Locate();
        if (ffmpeg == null) throw new InvalidOperationException(Requirement);
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (String.IsNullOrEmpty(StagingFolder)) throw new InvalidOperationException("No workspace is configured, so there is no Staging folder for the MP4 part file.");
        if (!File.Exists(moviePath)) throw new FileNotFoundException("Movie file not found.", moviePath);
        string full = DqixExportRules.RequireNewFile(destination, "MP4 file name");
        string folder = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        string rate = movie.Fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        // One staged folder per export, so the start sweep removes a crashed export as a folder and the
        // destination never receives a file that FFmpeg did not finish.
        string stage = Path.Combine(StagingFolder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        string part = Path.Combine(stage, "movie.part.mp4");
        try
        {
            // The LGPL build has no libx264, so the MP4 carries MPEG-4 Part 2 video, which every player opens.
            string arguments = "-v error -nostdin -n -i \"" + moviePath + "\" -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -r " + rate + " -an \"" + part + "\"";
            ProcessStartInfo info = new ProcessStartInfo(ffmpeg, arguments);
            info.UseShellExecute = false; info.CreateNoWindow = true; info.RedirectStandardError = true;
            using (Process process = Process.Start(info))
            {
                // Read the log on the process's own async reader, so the wait loop below can stop
                // without waiting for a blocked ReadToEnd. A stop kills FFmpeg and throws at once;
                // it does not wait for the child to end.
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
                process.WaitForExit();
                if (process.ExitCode != 0 || !File.Exists(part))
                    throw new InvalidDataException("FFmpeg refused the export: " + ffmpeg + " exited " + process.ExitCode
                        + " and wrote no usable file. " + Trim(errorLog.ToString()));
            }
            // The move is the only step that makes the destination appear, and it is one step.
            File.Move(part, full);
            long bytes = new FileInfo(full).Length;
            return "Exported " + Path.GetFileName(full) + " (" + bytes + " bytes, " + movie.Width + "x" + movie.Height + " at " + rate + " fps).";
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
}

// Small preview surface. FFmpeg writes raw YUV420p frames to its standard output; the reader converts
// each frame with the documented YCgCo formula (Cg in the U plane, Co in the V plane, as the DS
// variant stores them) and the surface paints the newest one at the file's own rate.
public sealed class DqixMoviePlayer : Control
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Process process;
    Thread reader;
    volatile bool stopped;
    volatile Bitmap frame;
    int frames;
    public int FramesShown { get { return frames; } }
    public Bitmap CurrentFrame { get { return frame; } }
    int width, height;
    float fps;
    public string StatusText { get; private set; }

    // Held for the swap of the newest picture and for the paint that draws it, so a picture is never
    // disposed under the pen.
    readonly object paintLock = new object();

    public DqixMoviePlayer()
    {
        Name = "MoviePlayer"; BackColor = Color.Black; Height = 160;
        DoubleBuffered = true;
        timer.Tick += delegate { Invalidate(); };
    }

    public bool Playing { get { return process != null && !process.HasExited; } }

    public string Play(string moviePath)
    {
        Stop();
        string ffmpeg = DqixMovieTools.Locate();
        if (ffmpeg == null) { StatusText = DqixMovieTools.Requirement; return StatusText; }
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(moviePath), moviePath);
        width = movie.Width; height = movie.Height; fps = movie.Fps <= 0 ? 12f : movie.Fps;
        ProcessStartInfo info = new ProcessStartInfo(ffmpeg, "-v error -nostdin -i \"" + moviePath + "\" -f rawvideo -pix_fmt yuv420p -");
        info.UseShellExecute = false; info.CreateNoWindow = true; info.RedirectStandardOutput = true; info.RedirectStandardError = true;
        process = Process.Start(info);
        string source = DqixMovieTools.Source;
        stopped = false; frames = 0;
        int frameBytes = width * height * 3 / 2;
        Thread thread = new Thread(delegate ()
        {
            byte[] buffer = new byte[frameBytes];
            Stream output = process.StandardOutput.BaseStream;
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
                    // The picture the window is drawing stays alive until the window has finished with
                    // it: the swap and the dispose take the same short lock as the paint. Without this,
                    // a dispose could land inside GDI+ drawing and the paint would throw.
                    Bitmap previous;
                    lock (paintLock) { previous = frame; frame = next; }
                    frames++;
                    if (previous != null) previous.Dispose();
                }
            }
            catch (Exception) { }
        });
        thread.IsBackground = true; reader = thread;
        thread.Start();
        timer.Interval = Math.Max(10, (int)(1000 / fps));
        timer.Start();
        StatusText = "Playing " + Path.GetFileName(moviePath) + " at " + fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps with " + source + ".";
        // A binary that starts but writes no frames must say so, and name itself.
        thread = new Thread(delegate ()
        {
            try
            {
                Thread.Sleep(100);
                while (!stopped && frames == 0 && !process.HasExited) Thread.Sleep(50);
                if (frames == 0)
                {
                    string error = "";
                    try { error = process.StandardError.ReadToEnd(); } catch (Exception) { }
                    if (!stopped) StatusText = "FFmpeg wrote no frames: " + source + ". " + DqixMovieTools.Trim(error);
                }
            }
            catch (Exception) { }
        });
        thread.IsBackground = true;
        thread.Start();
        return StatusText;
    }

    public void Stop()
    {
        stopped = true;
        timer.Stop();
        try { if (process != null && !process.HasExited) process.Kill(); } catch (Exception) { }
        process = null; reader = null;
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
        lock (paintLock)
        {
            Bitmap current = frame;
            if (current == null)
            {
                e.Graphics.Clear(Color.Black);
                return;
            }
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            e.Graphics.DrawImage(current, new Rectangle(0, 0, Width, Height));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); timer.Dispose(); Bitmap current = frame; if (current != null) current.Dispose(); }
        base.Dispose(disposing);
    }
}
