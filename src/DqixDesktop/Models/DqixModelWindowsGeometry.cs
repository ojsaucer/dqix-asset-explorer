using System.Numerics;
using System.Windows.Media.Media3D;

// Thin value converters at the Windows/WPF adapter edge. Shared model/session contracts use
// System.Numerics; WPF presenter calls are converted only at their call boundary.
internal static class DqixModelWindowsGeometry
{
    internal static Vector3 ToVector3(Point3D value) => new Vector3((float)value.X, (float)value.Y, (float)value.Z);
    internal static Point3D ToPoint3D(Vector3 value) => new Point3D(value.X, value.Y, value.Z);
}
