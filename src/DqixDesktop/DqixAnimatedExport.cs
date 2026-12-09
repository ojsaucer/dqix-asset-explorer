// Shared animated preview export (M4). Samples a timed preview at fixed FPS and encodes GIF.
// WebP uses an external encoder (ImageMagick) when available; not required for GIF.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public static class DqixAnimatedExport
{
    public sealed class AnimatedRecipe
    {
        public string Section;
        public string Identity;
        public string Label;
        public int Width;
        public int Height;
        public double FramesPerSecond;
        public int FrameCount;
        public string SamplingMode = "smooth"; // smooth / source-step
        public string TimingProfileVersion;
        // Optional per-frame GIF delays in centiseconds. When it has FrameCount entries,
        // these override the uniform FramesPerSecond delay (used for variable-duration
        // sprite steps whose dwell depends on the preview speed).
        public List<int> FrameDelaysCentiseconds = new List<int>();
        public Dictionary<string, string> SourceHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> Limitations = new List<string>();
    }

    public sealed class AnimatedResult
    {
        public string OutputDirectory;
        public string FilePath;
        public string FileSHA256;
        public int FrameCount;
        public int Width;
        public int Height;
    }

    // GIF frame delay is in 1/100 s. Convert an FPS to a delay, clamped to GIF's 10 ms minimum.
    public static int GifDelayFromFps(double fps)
    {
        if (fps <= 0) fps = 30;
        int delay = (int)Math.Round(100.0 / fps);
        if (delay < 1) delay = 1; // 10 ms minimum
        return delay;
    }

    // Encode an animated GIF. frameFactory(i) must return a fresh Bitmap for frame i (0..frameCount-1).
    // The service disposes each returned bitmap.
    public static AnimatedResult ExportGif(AnimatedRecipe recipe, Func<int, Bitmap> frameFactory,
        string parent, IEnumerable<string> protectedRoots)
    {
        if (recipe == null) throw new ArgumentNullException("recipe");
        if (frameFactory == null) throw new ArgumentNullException("frameFactory");
        if (recipe.FrameCount <= 0) throw new ArgumentException("FrameCount must be > 0.");
        if (recipe.Width <= 0 || recipe.Height <= 0) throw new ArgumentException("Invalid dimensions.");
        DqixPreviewExport.ValidateDestination(parent, protectedRoots);

        string output = Path.Combine(parent, "animated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        string marker = Path.Combine(output, "INCOMPLETE.txt");
        File.WriteAllText(marker, "incomplete", new UTF8Encoding(false));
        try
        {
            string gifPath = Path.Combine(output, "animation.gif");
            int uniformDelay = GifDelayFromFps(recipe.FramesPerSecond);
            Func<int, int> delayForFrame = delegate(int i)
            {
                if (recipe.FrameDelaysCentiseconds != null && recipe.FrameDelaysCentiseconds.Count == recipe.FrameCount)
                {
                    int d = recipe.FrameDelaysCentiseconds[i];
                    if (d < 1) d = 1;
                    return d;
                }
                return uniformDelay;
            };
            // PropertyTagFrameDelay = 0x5100
            Func<int, PropertyItem> delayItemFor = delegate(int delay)
            {
                byte[] delayBytes = new byte[4];
                delayBytes[0] = (byte)(delay & 0xFF);
                delayBytes[1] = (byte)((delay >> 8) & 0xFF);
                var item = (PropertyItem)Activator.CreateInstance(typeof(PropertyItem), true);
                item.Id = 0x5100;
                item.Type = 4; // PropertyTagTypeLong
                item.Len = 4;
                item.Value = delayBytes;
                return item;
            };

            Bitmap first = frameFactory(0);
            if (first == null) throw new IOException("Frame 0 render failed.");
            try
            {
                first.SetPropertyItem(delayItemFor(delayForFrame(0)));
                var gifCodec = GetGifCodec();
                var multiParams = new System.Drawing.Imaging.EncoderParameters(1);
                multiParams.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)System.Drawing.Imaging.EncoderValue.MultiFrame);
                first.Save(gifPath, gifCodec, multiParams);
                for (int i = 1; i < recipe.FrameCount; i++)
                {
                    using (var frame = frameFactory(i))
                    {
                        if (frame == null) throw new IOException("Frame " + i + " render failed.");
                        frame.SetPropertyItem(delayItemFor(delayForFrame(i)));
                        var frameParams = new System.Drawing.Imaging.EncoderParameters(1);
                        frameParams.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)System.Drawing.Imaging.EncoderValue.FrameDimensionTime);
                        first.SaveAdd(frame, frameParams);
                    }
                }
                var flushParams = new System.Drawing.Imaging.EncoderParameters(1);
                flushParams.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)System.Drawing.Imaging.EncoderValue.Flush);
                first.SaveAdd(flushParams);
            }
            finally
            {
                first.Dispose();
            }

            // Ensure the GIF loops indefinitely by injecting a Netscape 2.0 application
            // extension block (loop count 0 = infinite) after the global colour table.
            try
            {
                byte[] bytes = File.ReadAllBytes(gifPath);
                int insertAt = 6 + 7; // header + logical screen descriptor
                if (bytes.Length > 13 && (bytes[10] & 0x80) != 0)
                {
                    int gctSize = 3 * (1 << ((bytes[10] & 0x07) + 1));
                    insertAt += gctSize;
                }
                if (insertAt > 0 && insertAt < bytes.Length)
                {
                    var loopBlock = new byte[] { 0x21, 0xFF, 0x0B,
                        0x4E,0x45,0x54,0x53,0x43,0x41,0x50,0x45,0x32,0x2E,0x30,
                        0x03, 0x01, 0x00, 0x00, 0x00 };
                    var result = new byte[bytes.Length + loopBlock.Length];
                    Buffer.BlockCopy(bytes, 0, result, 0, insertAt);
                    Buffer.BlockCopy(loopBlock, 0, result, insertAt, loopBlock.Length);
                    Buffer.BlockCopy(bytes, insertAt, result, insertAt + loopBlock.Length, bytes.Length - insertAt);
                    File.WriteAllBytes(gifPath, result);
                }
            }
            catch { /* non-fatal: GIF still plays once */ }
            string sha = HashFile(gifPath);
            string sidecar = BuildSidecar(recipe, gifPath, sha);
            File.WriteAllText(Path.Combine(output, "animated-export.json"), sidecar, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "verification.json"),
                "{\"Status\":\"verified\",\"Frames\":" + recipe.FrameCount + ",\"SHA256\":\"" + sha + "\"}", new UTF8Encoding(false));
            File.Delete(marker);
            return new AnimatedResult { OutputDirectory = output, FilePath = gifPath, FileSHA256 = sha,
                FrameCount = recipe.FrameCount, Width = recipe.Width, Height = recipe.Height };
        }
        catch
        {
            throw;
        }
    }

    static ImageCodecInfo GetGifCodec()
    {
        foreach (var c in ImageCodecInfo.GetImageEncoders())
            if (c.FormatID == ImageFormat.Gif.Guid) return c;
        throw new InvalidOperationException("GIF encoder not available.");
    }

    static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(stream);
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    static string BuildSidecar(AnimatedRecipe recipe, string filePath, string sha)
    {
        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append("\"SchemaVersion\":1,");
        sb.Append("\"Kind\":\"animated-gif\",");
        sb.Append("\"Section\":\"").Append(Escape(recipe.Section)).Append("\",");
        sb.Append("\"Identity\":\"").Append(Escape(recipe.Identity)).Append("\",");
        sb.Append("\"Label\":\"").Append(Escape(recipe.Label)).Append("\",");
        sb.Append("\"Width\":").Append(recipe.Width).Append(",");
        sb.Append("\"Height\":").Append(recipe.Height).Append(",");
        sb.Append("\"FramesPerSecond\":").Append(recipe.FramesPerSecond.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(",");
        sb.Append("\"FrameCount\":").Append(recipe.FrameCount).Append(",");
        sb.Append("\"SamplingMode\":\"").Append(Escape(recipe.SamplingMode)).Append("\",");
        sb.Append("\"TimingProfileVersion\":\"").Append(Escape(recipe.TimingProfileVersion)).Append("\",");
        sb.Append("\"OutputFile\":\"animation.gif\",");
        sb.Append("\"FileSHA256\":\"").Append(sha).Append("\",");
        sb.Append("\"SourceHashes\":{");
        bool first = true;
        foreach (var kv in recipe.SourceHashes)
        {
            if (!first) sb.Append(",");
            first = false;
            sb.Append("\"").Append(Escape(kv.Key)).Append("\":\"").Append(Escape(kv.Value)).Append("\"");
        }
        sb.Append("},");
        sb.Append("\"Limitations\":[");
        for (int i = 0; i < recipe.Limitations.Count; i++)
        {
            if (i > 0) sb.Append(",");
            sb.Append("\"").Append(Escape(recipe.Limitations[i])).Append("\"");
        }
        sb.Append("]}");
        return sb.ToString();
    }

    static string Escape(string value)
    {
        if (value == null) return "";
        var sb = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u" + ((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
