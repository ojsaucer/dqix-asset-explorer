using System;
using System.Numerics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Media3D;

// Thin value converters at the Windows/WPF adapter edge. Shared model/session contracts use
// System.Numerics; WPF presenter calls are converted only at their call boundary.
internal static class DqixModelWindowsGeometry
{
    internal static Vector3 ToVector3(Point3D value) { return new Vector3((float)value.X, (float)value.Y, (float)value.Z); }
    internal static Point3D ToPoint3D(Vector3 value) { return new Point3D(value.X, value.Y, value.Z); }
    internal static Vector3 ToVector3(Vector3D value) { return new Vector3((float)value.X, (float)value.Y, (float)value.Z); }
    internal static Vector3D ToVector3D(Vector3 value) { return new Vector3D(value.X, value.Y, value.Z); }
    internal static Vector2 ToVector2(System.Windows.Point value) { return new Vector2((float)value.X, (float)value.Y); }
    internal static System.Windows.Point ToPoint(Vector2 value) { return new System.Windows.Point(value.X, value.Y); }
    internal static Matrix4x4 ToMatrix4x4(Matrix3D m)
    {
        return new Matrix4x4((float)m.M11,(float)m.M12,(float)m.M13,(float)m.M14,(float)m.M21,(float)m.M22,(float)m.M23,(float)m.M24,
            (float)m.M31,(float)m.M32,(float)m.M33,(float)m.M34,(float)m.OffsetX,(float)m.OffsetY,(float)m.OffsetZ,(float)m.M44);
    }
    internal static Matrix3D ToMatrix3D(Matrix4x4 m)
    {
        return new Matrix3D(m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44);
    }
    internal static Rect3D ToRect3D(DqixModelBounds3 b) { return b.IsEmpty ? Rect3D.Empty : new Rect3D(b.X,b.Y,b.Z,b.SizeX,b.SizeY,b.SizeZ); }
    internal static DqixModelTexture LoadTexture(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var bitmap = new Bitmap(stream)) return LoadTextureFromBitmap(bitmap);
    }
    internal static DqixModelTexture LoadTextureFromBitmap(Bitmap source)
    {
        if (source == null) throw new ArgumentNullException("source");
        Bitmap copy = null;
        try
        {
            Bitmap read = source;
            if (source.PixelFormat != PixelFormat.Format32bppArgb)
            {
                copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(copy)) graphics.DrawImageUnscaled(source, 0, 0);
                read = copy;
            }
            var rect = new Rectangle(0, 0, read.Width, read.Height);
            var data = read.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[read.Width * read.Height * 4];
                for (int y = 0; y < read.Height; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * read.Width * 4, read.Width * 4);
                return DqixModelTexture.FromBgra(read.Width, read.Height, pixels);
            }
            finally { read.UnlockBits(data); }
        }
        finally { if (copy != null) copy.Dispose(); }
    }
    internal static void ApplyAddressing(DqixModelTexture texture, DqixModelPart part)
    {
        if (texture == null || part == null) return;
        texture.RepeatS = part.TextureRepeatS; texture.RepeatT = part.TextureRepeatT;
        texture.MirrorS = part.TextureMirrorS; texture.MirrorT = part.TextureMirrorT;
    }
    internal static Bitmap ToBitmap(DqixModelFrame frame)
    {
        if (frame == null) throw new ArgumentNullException("frame");
        var bitmap = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, frame.Width, frame.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride == frame.Width * 4) Marshal.Copy(frame.Pixels, 0, data.Scan0, frame.Pixels.Length);
            else for (int y = 0; y < frame.Height; y++) Marshal.Copy(frame.Pixels, y * frame.Width * 4, IntPtr.Add(data.Scan0, y * data.Stride), frame.Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
}
