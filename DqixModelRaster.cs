using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Media3D;
using DrawingRectangle = System.Drawing.Rectangle;
using WpfPoint = System.Windows.Point;

// Renderer-neutral software rasterizer for the embedded static model preview.
// It renders the already-verified DqixModelPart data (positions, triangle indices, UVs) and the
// already-verified native-addressing atlas PNGs. Its only sampler is point (nearest) sampling by
// default, which matches the DS 3D hardware (TEXIMAGE_PARAM has no filtering mode; textures are
// point-sampled). An explicit bilinear mode is available for display comparison only.
//
// This type intentionally depends on nothing but the BCL, System.Drawing and WPF geometry value
// types (Point3D/Vector3D/Point). It never samples, invents, upscales or rewrites native pixels;
// the caller supplies the exact atlas image it has already hash-verified.
public enum DqixModelSampling
{
    Nearest,
    Bilinear
}

public sealed class DqixModelRasterOptions
{
    public DqixModelSampling Sampling = DqixModelSampling.Nearest;
    public bool TwoSided = true;
    // Matches the retained WPF scene: AmbientLight(150,150,150) + white DirectionalLight(-1,-2,-3).
    public double Ambient = 150.0 / 255.0;
    public Vector3D LightDirection = new Vector3D(-1, -2, -3);
    public int BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;
    public bool DrawTextured = true;
    // Edge anti-aliasing by supersampling: the scene is rasterised at Supersample x in each axis and
    // box-downsampled. 1 disables it. The DS anti-aliases opaque polygon edges only (never texture
    // interiors), so this is a display refinement, not texture filtering. Clamped to 1..4 at render.
    public int Supersample = 1;
}

// Orbit camera with the exact parameterisation used by the retained WPF presenter, so camera
// position, orbit, zoom, fit and reset stay deterministic and comparable.
public sealed class DqixModelCamera
{
    public Point3D Center;
    public double Radius = 1, Distance = 2, Yaw = 0.5, Pitch = 0.15;
    public double FieldOfView = 45;
    public double NearFactor = 0.01, FarFactor = 100;
    const double PitchLimit = 1.4;

    Vector3D Offset()
    {
        return new Vector3D(Math.Sin(Yaw) * Math.Cos(Pitch), Math.Sin(Pitch), Math.Cos(Yaw) * Math.Cos(Pitch)) * Distance;
    }
    public Point3D Position
    {
        get { var offset = Offset(); return new Point3D(Center.X + offset.X, Center.Y + offset.Y, Center.Z + offset.Z); }
    }
    public void Orbit(double horizontal, double vertical)
    {
        Yaw += horizontal; Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + vertical));
    }
    public void Zoom(double factor)
    {
        if (Radius <= 0) return;
        Distance = Math.Max(Radius * 1.1, Math.Min(Radius * 20, Distance * factor));
    }
    public void Fit(double aspect)
    {
        if (Radius <= 0) return;
        double a = Math.Max(0.1, aspect);
        Distance = Radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, a))) * 1.1;
    }
    public void Reset(double aspect)
    {
        Yaw = 0.5; Pitch = 0.15; Fit(aspect);
    }
    public double Near { get { return Math.Max(1e-6, Radius * NearFactor); } }
    public double Far { get { return Math.Max(Near * 2, Radius * FarFactor); } }
}

// An exact BGRA copy of one verified atlas PNG. Loading never resamples: it is a byte-for-byte
// format normalisation only.
public sealed class DqixModelTexture
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Pixels { get; private set; }
    DqixModelTexture() { }
    public static DqixModelTexture FromFile(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var source = new Bitmap(stream))
        using (var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
        {
            using (var graphics = Graphics.FromImage(copy)) graphics.DrawImageUnscaled(source, 0, 0);
            var area = new DrawingRectangle(0, 0, copy.Width, copy.Height);
            var data = copy.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[copy.Width * copy.Height * 4];
                for (int y = 0; y < copy.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * copy.Width * 4, copy.Width * 4);
                return new DqixModelTexture { Width = copy.Width, Height = copy.Height, Pixels = pixels };
            }
            finally { copy.UnlockBits(data); }
        }
    }
}

// A BGRA colour buffer plus an inverse-depth (1/z) buffer. Larger inverse depth is closer.
public sealed class DqixModelFrame
{
    public readonly int Width, Height;
    public readonly byte[] Pixels;
    readonly float[] depth;
    public DqixModelFrame(int width, int height, int r, int g, int b)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width", "Frame dimensions outside bounded support.");
        Width = width; Height = height;
        Pixels = new byte[width * height * 4];
        depth = new float[width * height];
        for (int i = 0; i < Pixels.Length; i += 4)
        {
            Pixels[i] = (byte)b; Pixels[i + 1] = (byte)g; Pixels[i + 2] = (byte)r; Pixels[i + 3] = 255;
        }
    }
    public float[] Depth { get { return depth; } }
    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        var area = new DrawingRectangle(0, 0, Width, Height);
        var data = bitmap.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < Height; y++) Marshal.Copy(Pixels, y * Width * 4, IntPtr.Add(data.Scan0, y * data.Stride), Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
}

public static class DqixModelRasterizer
{
    struct ViewVertex { public double X, Y, Z, U, V; }
    struct ScreenVertex { public double X, Y, InvZ, U, V; }

    // Returns the number of source triangles submitted (equal to mesh.Triangles), so callers can
    // assert the renderer received the whole parsed mesh exactly like the WPF scene check did.
    public static int Render(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options, CancellationToken token)
    {
        if (frame == null || camera == null || parts == null) throw new ArgumentNullException("frame");
        if (options == null) options = new DqixModelRasterOptions();
        int supersample = options.Supersample < 1 ? 1 : (options.Supersample > 4 ? 4 : options.Supersample);
        if (supersample == 1) return RenderCore(frame, camera, parts, textures, options, token);
        // Supersample: rasterise into a larger frame with identical aspect, then box-downsample.
        var high = new DqixModelFrame(frame.Width * supersample, frame.Height * supersample,
            options.BackgroundR, options.BackgroundG, options.BackgroundB);
        int submitted = RenderCore(high, camera, parts, textures, options, token);
        Downsample(high, frame, supersample);
        return submitted;
    }

    static int RenderCore(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options, CancellationToken token)
    {
        if (textures == null) textures = delegate { return null; };

        Point3D eye = camera.Position;
        Vector3D forward = camera.Center - eye;
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, 1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();

        double tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 180.0 / 2.0);
        double aspect = frame.Width / (double)frame.Height;
        double near = camera.Near;
        Vector3D light = options.LightDirection; if (light.LengthSquared > 0) light.Normalize();

        int submitted = 0;
        foreach (var part in parts.OrderBy(delegate(DqixModelPart p) { return p.HasAlpha; }))
        {
            if (part == null || part.Indices == null || part.Positions == null) continue;
            DqixModelTexture texture = null;
            bool textured = options.DrawTextured && part.HasTextureCoordinates && part.TexturePath != null;
            if (textured) texture = textures(part);
            bool opaque = !part.HasAlpha;
            for (int t = 0; t + 2 < part.Indices.Count; t += 3)
            {
                token.ThrowIfCancellationRequested();
                int i0 = part.Indices[t], i1 = part.Indices[t + 1], i2 = part.Indices[t + 2];
                submitted++;
                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.Positions.Count || i1 >= part.Positions.Count || i2 >= part.Positions.Count) continue;

                var a = View(part.Positions[i0], textured ? part.UV[i0] : default(WpfPoint), eye, right, up, forward);
                var b = View(part.Positions[i1], textured ? part.UV[i1] : default(WpfPoint), eye, right, up, forward);
                var c = View(part.Positions[i2], textured ? part.UV[i2] : default(WpfPoint), eye, right, up, forward);

                double shade = Shade(part.Positions[i0], part.Positions[i1], part.Positions[i2], light, options);

                var clipped = ClipNear(new[] { a, b, c }, near);
                for (int k = 2; k < clipped.Count; k++)
                    Raster(frame, Project(clipped[0], tanHalf, aspect, frame.Width, frame.Height),
                        Project(clipped[k - 1], tanHalf, aspect, frame.Width, frame.Height),
                        Project(clipped[k], tanHalf, aspect, frame.Width, frame.Height),
                        texture, shade, opaque, options.Sampling == DqixModelSampling.Bilinear, token);
            }
        }
        return submitted;
    }

    // Box-downsamples a supersampled BGRA frame into the target BGRA frame. Both are opaque.
    static void Downsample(DqixModelFrame source, DqixModelFrame target, int factor)
    {
        var s = source.Pixels; var t = target.Pixels;
        int sourceStride = source.Width * 4, targetStride = target.Width * 4;
        int samples = factor * factor;
        for (int y = 0; y < target.Height; y++)
        {
            int sourceRow = y * factor * sourceStride;
            int targetRow = y * targetStride;
            for (int x = 0; x < target.Width; x++)
            {
                int b = 0, g = 0, r = 0;
                for (int dy = 0; dy < factor; dy++)
                {
                    int row = sourceRow + dy * sourceStride + x * factor * 4;
                    for (int dx = 0; dx < factor; dx++)
                    {
                        int i = row + dx * 4;
                        b += s[i]; g += s[i + 1]; r += s[i + 2];
                    }
                }
                int o = targetRow + x * 4;
                t[o] = (byte)(b / samples); t[o + 1] = (byte)(g / samples); t[o + 2] = (byte)(r / samples); t[o + 3] = 255;
            }
        }
    }

    static ViewVertex View(Point3D p, WpfPoint uv, Point3D eye, Vector3D right, Vector3D up, Vector3D forward)
    {
        Vector3D d = p - eye;
        return new ViewVertex { X = Vector3D.DotProduct(d, right), Y = Vector3D.DotProduct(d, up), Z = Vector3D.DotProduct(d, forward), U = uv.X, V = uv.Y };
    }

    static ScreenVertex Project(ViewVertex v, double tanHalf, double aspect, int width, int height)
    {
        double denom = v.Z * tanHalf;
        double ndcX = denom == 0 ? 0 : (v.X / aspect) / denom;
        double ndcY = denom == 0 ? 0 : v.Y / denom;
        return new ScreenVertex { X = (ndcX * 0.5 + 0.5) * width, Y = (0.5 - ndcY * 0.5) * height, InvZ = 1.0 / v.Z, U = v.U, V = v.V };
    }

    static double Shade(Point3D p0, Point3D p1, Point3D p2, Vector3D light, DqixModelRasterOptions options)
    {
        Vector3D n = Vector3D.CrossProduct(p1 - p0, p2 - p0);
        if (n.LengthSquared < 1e-18) return options.Ambient;
        n.Normalize();
        double nd = Vector3D.DotProduct(n, light);
        if (options.TwoSided && nd < 0) nd = -nd;
        if (nd < 0) nd = 0;
        return Math.Min(1.0, options.Ambient + nd);
    }

    static List<ViewVertex> ClipNear(ViewVertex[] polygon, double near)
    {
        var output = new List<ViewVertex>(4);
        for (int i = 0; i < polygon.Length; i++)
        {
            ViewVertex current = polygon[i], next = polygon[(i + 1) % polygon.Length];
            bool currentIn = current.Z >= near, nextIn = next.Z >= near;
            if (currentIn) output.Add(current);
            if (currentIn != nextIn)
            {
                double t = (near - current.Z) / (next.Z - current.Z);
                output.Add(new ViewVertex { X = current.X + (next.X - current.X) * t, Y = current.Y + (next.Y - current.Y) * t, Z = near,
                    U = current.U + (next.U - current.U) * t, V = current.V + (next.V - current.V) * t });
            }
        }
        return output;
    }

    static void Raster(DqixModelFrame frame, ScreenVertex v0, ScreenVertex v1, ScreenVertex v2,
        DqixModelTexture texture, double shade, bool writeDepth, bool bilinear, CancellationToken token)
    {
        double area = (v1.X - v0.X) * (v2.Y - v0.Y) - (v1.Y - v0.Y) * (v2.X - v0.X);
        if (Math.Abs(area) < 1e-12) return;
        int minX = (int)Math.Floor(Math.Min(v0.X, Math.Min(v1.X, v2.X)));
        int maxX = (int)Math.Ceiling(Math.Max(v0.X, Math.Max(v1.X, v2.X)));
        int minY = (int)Math.Floor(Math.Min(v0.Y, Math.Min(v1.Y, v2.Y)));
        int maxY = (int)Math.Ceiling(Math.Max(v0.Y, Math.Max(v1.Y, v2.Y)));
        if (minX < 0) minX = 0; if (minY < 0) minY = 0;
        if (maxX >= frame.Width) maxX = frame.Width - 1; if (maxY >= frame.Height) maxY = frame.Height - 1;
        if (minX > maxX || minY > maxY) return;
        double invArea = 1.0 / area;
        var pixels = frame.Pixels; var depth = frame.Depth;
        int stride = frame.Width * 4;
        for (int y = minY; y <= maxY; y++)
        {
            if ((y & 15) == 0) token.ThrowIfCancellationRequested();
            double py = y + 0.5;
            for (int x = minX; x <= maxX; x++)
            {
                double px = x + 0.5;
                double w0 = ((v1.X - px) * (v2.Y - py) - (v1.Y - py) * (v2.X - px)) * invArea;
                if (w0 < 0) continue;
                double w1 = ((v2.X - px) * (v0.Y - py) - (v2.Y - py) * (v0.X - px)) * invArea;
                if (w1 < 0) continue;
                double w2 = 1.0 - w0 - w1;
                if (w2 < 0) continue;
                double invZ = w0 * v0.InvZ + w1 * v1.InvZ + w2 * v2.InvZ;
                if (invZ <= 0) continue;
                int index = y * frame.Width + x;
                if (invZ <= depth[index]) continue;

                int r, g, b, a;
                if (texture != null)
                {
                    // Always perspective-correct: interpolate UV in homogeneous space.
                    double u = (w0 * v0.U * v0.InvZ + w1 * v1.U * v1.InvZ + w2 * v2.U * v2.InvZ) / invZ;
                    double v = (w0 * v0.V * v0.InvZ + w1 * v1.V * v1.InvZ + w2 * v2.V * v2.InvZ) / invZ;
                    Sample(texture, u, v, bilinear, out r, out g, out b, out a);
                }
                else { r = 230; g = 65; b = 175; a = 255; }

                if (a <= 0) continue;
                r = (int)(r * shade); g = (int)(g * shade); b = (int)(b * shade);
                int offset = index * 4;
                if (a >= 255)
                {
                    pixels[offset] = (byte)b; pixels[offset + 1] = (byte)g; pixels[offset + 2] = (byte)r; pixels[offset + 3] = 255;
                    if (writeDepth) depth[index] = (float)invZ;
                }
                else if (writeDepth)
                {
                    // Opaque part with a colour-keyed translucent texel: blend, but do not let a partial
                    // texel block nearer geometry behind it. Holes (a==0) already discard above.
                    Blend(pixels, offset, r, g, b, a);
                }
                else Blend(pixels, offset, r, g, b, a);
            }
        }
    }

    static void Blend(byte[] pixels, int offset, int r, int g, int b, int a)
    {
        int inverse = 255 - a;
        pixels[offset] = (byte)((b * a + pixels[offset] * inverse + 127) / 255);
        pixels[offset + 1] = (byte)((g * a + pixels[offset + 1] * inverse + 127) / 255);
        pixels[offset + 2] = (byte)((r * a + pixels[offset + 2] * inverse + 127) / 255);
        pixels[offset + 3] = 255;
    }

    static void Sample(DqixModelTexture texture, double u, double v, bool bilinear, out int r, out int g, out int b, out int a)
    {
        int w = texture.Width, h = texture.Height;
        if (!bilinear)
        {
            int tx = (int)Math.Floor(u * w), ty = (int)Math.Floor(v * h);
            if (tx < 0) tx = 0; else if (tx >= w) tx = w - 1;
            if (ty < 0) ty = 0; else if (ty >= h) ty = h - 1;
            int i = (ty * w + tx) * 4;
            b = texture.Pixels[i]; g = texture.Pixels[i + 1]; r = texture.Pixels[i + 2]; a = texture.Pixels[i + 3];
            return;
        }
        double fx = u * w - 0.5, fy = v * h - 0.5;
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        double ax = fx - x0, ay = fy - y0;
        int x1 = x0 + 1, y1 = y0 + 1;
        x0 = Clamp(x0, w); x1 = Clamp(x1, w); y0 = Clamp(y0, h); y1 = Clamp(y1, h);
        int i00 = (y0 * w + x0) * 4, i10 = (y0 * w + x1) * 4, i01 = (y1 * w + x0) * 4, i11 = (y1 * w + x1) * 4;
        b = Mix(texture.Pixels[i00], texture.Pixels[i10], texture.Pixels[i01], texture.Pixels[i11], ax, ay, 0);
        g = Mix(texture.Pixels[i00 + 1], texture.Pixels[i10 + 1], texture.Pixels[i01 + 1], texture.Pixels[i11 + 1], ax, ay, 1);
        r = Mix(texture.Pixels[i00 + 2], texture.Pixels[i10 + 2], texture.Pixels[i01 + 2], texture.Pixels[i11 + 2], ax, ay, 2);
        a = Mix(texture.Pixels[i00 + 3], texture.Pixels[i10 + 3], texture.Pixels[i01 + 3], texture.Pixels[i11 + 3], ax, ay, 3);
    }

    static int Mix(int p00, int p10, int p01, int p11, double ax, double ay, int channel)
    {
        double top = p00 + (p10 - p00) * ax, bottom = p01 + (p11 - p01) * ax;
        return (int)Math.Round(top + (bottom - top) * ay);
    }

    static int Clamp(int value, int dimension)
    {
        if (value < 0) return 0;
        return value >= dimension ? dimension - 1 : value;
    }
}
