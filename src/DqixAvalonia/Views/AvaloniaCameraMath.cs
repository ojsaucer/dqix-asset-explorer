using System.Numerics;

namespace DqixAvalonia.Views;

/// <summary>Cross-platform vector and matrix helpers used by the Avalonia camera views.</summary>
public static class AvaloniaCameraMath
{
    public static Vector3 Vector(double x, double y, double z) => new((float)x, (float)y, (float)z);

    public static Vector3 Normalize(Vector3 value)
    {
        var lengthSquared = value.LengthSquared();
        return lengthSquared > 0 && float.IsFinite(lengthSquared)
            ? value / MathF.Sqrt(lengthSquared)
            : Vector3.Zero;
    }

    public static Vector3 Cross(Vector3 left, Vector3 right) => Vector3.Cross(left, right);

    public static double Dot(Vector3 left, Vector3 right) => Vector3.Dot(left, right);

    public static Matrix4x4 CreateViewMatrix(Vector3 eye, Vector3 target, Vector3 up) =>
        Matrix4x4.CreateLookAt(eye, target, up);

    public static Matrix4x4 CreateProjectionMatrix(double fieldOfViewDegrees, double aspect, double nearPlane, double farPlane) =>
        Matrix4x4.CreatePerspectiveFieldOfView(
            (float)(fieldOfViewDegrees * Math.PI / 180.0), (float)aspect, (float)nearPlane, (float)farPlane);
}
