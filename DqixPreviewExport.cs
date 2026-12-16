// Shared preview export service (M3). Renders a still preview to a user destination with the same
// traversal/reparse/protected-input guards as the native exporters. Animated (GIF/WebP) encoding is M4.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class DqixPreviewExport
{
    public sealed class StillRecipe
    {
        public string Section;          // Textures / Sprites / Maps / Models / Fonts / Symbols
        public string Identity;
        public string Label;
        public string CaptureMode = "content"; // content / visible-view
        public int Width;
        public int Height;
        public string SizeMode = "current-preview"; // source-native / current-preview / custom
        public int BackgroundArgb = unchecked((int)0xFFFFFFFF);
        public bool PreserveAlpha = true;
        public string TimingProfileVersion;
        public string SamplingMode = "static";
        public Dictionary<string, string> SourceHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> Limitations = new List<string>();
    }

    public sealed class StillResult
    {
        public string OutputDirectory;
        public string PngPath;
        public string PngSHA256;
        public int Width;
        public int Height;
    }

    // Validate a destination parent against protected roots and reparse points.
    public static void ValidateDestination(string parent, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrWhiteSpace(parent)) throw new ArgumentException("Export destination is required.");
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Export destination does not exist: " + parent);
        string full = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Length <= 3) throw new IOException("Preview export requires a dedicated destination, not a drive root.");
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || full.Substring(2).Contains(":"))
            throw new IOException("Preview exports require a normal local destination.");
        DqixViewerStartup.NoLinks(full);
        if (File.Exists(Path.Combine(full, "INCOMPLETE.txt"))) throw new IOException("Export destination already contains an incomplete marker.");
        foreach (string marker in new[] { "preview-export.json", "verification.json" })
            if (File.Exists(Path.Combine(full, marker))) throw new IOException("Export destination already contains " + marker + ".");
        foreach (string root in protectedRoots ?? new string[0])
        {
            if (String.IsNullOrWhiteSpace(root)) continue;
            string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            DqixViewerStartup.NoLinks(r + Path.DirectorySeparatorChar);
            if (String.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), r, StringComparison.OrdinalIgnoreCase)) throw new IOException("Export destination must not be a protected root.");
            if (full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(r + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Export destination must not be inside a protected root: " + root);
            if (r.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                r.StartsWith(full + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Export destination must not contain a protected root: " + root);
        }
        // Reject reparse points on the parent.
        var info = new DirectoryInfo(full);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Export destination must not be a reparse point.");
    }

    // Export a still preview. `capture` runs on the caller thread and must return a fresh Bitmap (or null on failure).
    public static StillResult ExportStill(StillRecipe recipe, Func<Bitmap> capture, string parent, IEnumerable<string> protectedRoots)
    {
        if (recipe == null) throw new ArgumentNullException("recipe");
        if (capture == null) throw new ArgumentNullException("capture");
        ValidateDestination(parent, protectedRoots);
        string output = Path.Combine(parent, "preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        string marker = Path.Combine(output, "INCOMPLETE.txt");
        File.WriteAllText(marker, "incomplete", new UTF8Encoding(false));
        try
        {
            Bitmap bitmap = capture();
            if (bitmap == null) throw new IOException("Preview render failed (no bitmap produced).");
            using (bitmap)
            {
                int width = recipe.Width > 0 ? recipe.Width : bitmap.Width;
                int height = recipe.Height > 0 ? recipe.Height : bitmap.Height;
                if (width <= 0 || height <= 0) throw new IOException("Invalid preview dimensions.");
                Bitmap toSave = bitmap;
                bool disposeScaled = false;
                if (width != bitmap.Width || height != bitmap.Height)
                {
                    toSave = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                    disposeScaled = true;
                    using (var g = Graphics.FromImage(toSave))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                        g.DrawImage(bitmap, 0, 0, width, height);
                    }
                }
                try
                {
                    string pngName = "preview.png";
                    string pngPath = Path.Combine(output, pngName);
                    toSave.Save(pngPath, ImageFormat.Png);
                    // Reload to verify dimensions and every pixel against the bitmap that was saved.
                    using (var reloaded = new Bitmap(pngPath))
                    {
                        if (reloaded.Width != width || reloaded.Height != height)
                            throw new IOException("Preview PNG reload dimension mismatch.");
                        if (!PixelsEqual(reloaded, toSave))
                            throw new IOException("Preview PNG reload pixel mismatch.");
                    }
                    string pngHash = HashFile(pngPath);
                    string sidecar = BuildSidecar(recipe, width, height, pngName, pngHash);
                    File.WriteAllText(Path.Combine(output, "preview-export.json"), sidecar, new UTF8Encoding(false));
                    string verification = "{\"Status\":\"verified\",\"PngSHA256\":\"" + pngHash + "\",\"Width\":" + width + ",\"Height\":" + height + "}";
                    File.WriteAllText(Path.Combine(output, "verification.json"), verification, new UTF8Encoding(false));
                    File.Delete(marker);
                    return new StillResult { OutputDirectory = output, PngPath = pngPath, PngSHA256 = pngHash, Width = width, Height = height };
                }
                finally
                {
                    if (disposeScaled && toSave != null) toSave.Dispose();
                }
            }
        }
        catch
        {
            try { if (File.Exists(marker)) { } } catch { }
            throw;
        }
    }

    // Compare two bitmaps pixel by pixel through 32bpp ARGB scan lines. This is the same check as
    // GetPixel per pixel, but it avoids one GDI+ call per pixel on full-size preview exports.
    static bool PixelsEqual(Bitmap left, Bitmap right)
    {
        if (left == null || right == null) return false;
        if (left.Width != right.Width || left.Height != right.Height) return false;
        int width = left.Width, height = left.Height;
        Rectangle area = new Rectangle(0, 0, width, height);
        using (Bitmap a = left.Clone(area, PixelFormat.Format32bppArgb))
        using (Bitmap b = right.Clone(area, PixelFormat.Format32bppArgb))
        {
            BitmapData da = a.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData db = b.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int[] rowA = new int[width];
                int[] rowB = new int[width];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(da.Scan0, y * da.Stride), rowA, 0, width);
                    Marshal.Copy(IntPtr.Add(db.Scan0, y * db.Stride), rowB, 0, width);
                    for (int x = 0; x < width; x++)
                        if (rowA[x] != rowB[x]) return false;
                }
                return true;
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }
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

    static string BuildSidecar(StillRecipe recipe, int width, int height, string pngName, string pngHash)
    {
        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append("\"SchemaVersion\":1,");
        sb.Append("\"Kind\":\"still\",");
        sb.Append("\"Section\":\"").Append(Escape(recipe.Section)).Append("\",");
        sb.Append("\"Identity\":\"").Append(Escape(recipe.Identity)).Append("\",");
        sb.Append("\"Label\":\"").Append(Escape(recipe.Label)).Append("\",");
        sb.Append("\"CaptureMode\":\"").Append(Escape(recipe.CaptureMode)).Append("\",");
        sb.Append("\"Width\":").Append(width).Append(",");
        sb.Append("\"Height\":").Append(height).Append(",");
        sb.Append("\"SizeMode\":\"").Append(Escape(recipe.SizeMode)).Append("\",");
        sb.Append("\"BackgroundArgb\":").Append(recipe.BackgroundArgb).Append(",");
        sb.Append("\"PreserveAlpha\":").Append(recipe.PreserveAlpha ? "true" : "false").Append(",");
        sb.Append("\"TimingProfileVersion\":\"").Append(Escape(recipe.TimingProfileVersion)).Append("\",");
        sb.Append("\"SamplingMode\":\"").Append(Escape(recipe.SamplingMode)).Append("\",");
        sb.Append("\"OutputPng\":\"").Append(Escape(pngName)).Append("\",");
        sb.Append("\"PngSHA256\":\"").Append(pngHash).Append("\",");
        // Source hashes
        sb.Append("\"SourceHashes\":{");
        bool first = true;
        foreach (var kv in recipe.SourceHashes)
        {
            if (!first) sb.Append(",");
            first = false;
            sb.Append("\"").Append(Escape(kv.Key)).Append("\":\"").Append(Escape(kv.Value)).Append("\"");
        }
        sb.Append("},");
        // Limitations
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
