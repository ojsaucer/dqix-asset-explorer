using System;
using System.Numerics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Media3D;

// Thin value converters at the Windows/WPF adapter edge. Shared model/session contracts use
// System.Numerics; WPF presenter calls are converted only at their call boundary.
internal static class DqixModelWindowsGeometry
{
    internal static Vector3 ToVector3(Point3D value) => new Vector3((float)value.X, (float)value.Y, (float)value.Z);
    internal static Point3D ToPoint3D(Vector3 value) => new Point3D(value.X, value.Y, value.Z);
    internal static Bitmap ToBitmap(DqixModelFrame frame)
    {
        if (frame == null) throw new ArgumentNullException(nameof(frame));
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
