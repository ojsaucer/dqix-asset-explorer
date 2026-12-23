using System;
using System.Collections.Generic;
using System.Drawing;
using System.Security.Cryptography;
using System.Text;

// Deterministic, viewer-side animation sampling. The caller owns the verified model
// and renderer; this type only maps normalized time to clip seconds and records hashes.
public static class DqixPlayerAnimationSampler
{
    public sealed class SampleResult
    {
        public int FrameCount;
        public List<double> NormalizedTimes = new List<double>();
        public List<string> FrameSHA256 = new List<string>();
    }

    public static double NormalizedTime(double start, double end, int index, int frameCount)
    {
        if (Double.IsNaN(start) || Double.IsInfinity(start) || start < 0 || start > 1) throw new ArgumentOutOfRangeException("start");
        if (Double.IsNaN(end) || Double.IsInfinity(end) || end < 0 || end > 1 || start > end) throw new ArgumentOutOfRangeException("end");
        if (frameCount <= 0) throw new ArgumentOutOfRangeException("frameCount");
        if (index < 0 || index >= frameCount) throw new ArgumentOutOfRangeException("index");
        if (frameCount == 1) return start;
        return start + (end - start) * index / (frameCount - 1.0);
    }

    public static double ClipSeconds(DqixModelClip clip, double normalized)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        if (Double.IsNaN(normalized) || Double.IsInfinity(normalized) || normalized < 0 || normalized > 1)
            throw new ArgumentOutOfRangeException("normalized");
        if (clip.Duration <= 0) return 0;
        return clip.Duration * normalized;
    }

    public static SampleResult Capture(DqixModelClip clip, double start, double end, int frameCount,
        Func<double, Bitmap> render)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        if (render == null) throw new ArgumentNullException("render");
        var result = new SampleResult { FrameCount = frameCount };
        for (int i = 0; i < frameCount; i++)
        {
            double normalized = NormalizedTime(start, end, i, frameCount);
            using (Bitmap frame = render(ClipSeconds(clip, normalized)))
            {
                if (frame == null) throw new InvalidOperationException("Animation renderer returned no frame.");
                result.NormalizedTimes.Add(normalized);
                result.FrameSHA256.Add(Hash(frame));
            }
        }
        return result;
    }

    public static string Hash(Bitmap bitmap)
    {
        if (bitmap == null) throw new ArgumentNullException("bitmap");
        using (var sha = SHA256.Create())
        {
            var bytes = new List<byte>(bitmap.Width * bitmap.Height * 4);
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++)
                    bytes.AddRange(BitConverter.GetBytes(bitmap.GetPixel(x, y).ToArgb()));
            var hash = sha.ComputeHash(bytes.ToArray());
            var text = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) text.Append(b.ToString("x2"));
            return text.ToString();
        }
    }
}
