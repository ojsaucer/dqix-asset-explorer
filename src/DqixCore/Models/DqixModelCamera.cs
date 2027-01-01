using System;
using System.Numerics;

// Platform-neutral orbit camera state shared by the Windows adapter and Avalonia renderer.
public sealed class DqixModelCamera
{
    public Vector3 Center;
    public double Radius = 1, Distance = 2, Yaw = 0.5, Pitch = 0.15;
    public double FieldOfView = 45;
    public Dqix.Rendering.RenderProjectionMode ProjectionMode = Dqix.Rendering.RenderProjectionMode.Perspective;
    public float OrthographicSize = 4f;
    public double NearFactor = 0.01, FarFactor = 100;
    const double PitchLimit = 1.4;
    Vector3 Offset() => new Vector3((float)(Math.Sin(Yaw) * Math.Cos(Pitch) * Distance),
        (float)(Math.Sin(Pitch) * Distance), (float)(Math.Cos(Yaw) * Math.Cos(Pitch) * Distance));
    public Vector3 Position => Center + Offset();
    public void Orbit(double horizontal, double vertical) { Yaw += horizontal; Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + vertical)); }
    public const double MinDistanceFactor = 0.02;
    public const double MaxDistanceFactor = 20.0;
    public const double CloseNearFraction = 0.01;
    public void Zoom(double factor) { if (Radius > 0) Distance = Math.Max(Radius * 1.1, Math.Min(Radius * MaxDistanceFactor, Distance * factor)); }
    public void ZoomAround(Vector3 anchor, double factor)
    {
        if (!(Radius > 0) || !(Distance > 0)) return;
        double target = ClampDistance(Distance * factor, Radius);
        if (double.IsNaN(target) || double.IsInfinity(target) || target <= 0) return;
        float ratio = (float)(target / Distance);
        if (ratio != 1) Center = anchor + (Center - anchor) * ratio;
        Distance = target;
    }
    public static double ClampDistance(double distance, double radius)
    {
        if (!(radius > 0) || double.IsNaN(distance) || double.IsInfinity(distance)) return distance;
        return Math.Max(radius * MinDistanceFactor, Math.Min(radius * MaxDistanceFactor, distance));
    }
    public void Fit(double aspect)
    {
        if (Radius <= 0) return;
        double a = Math.Max(0.1, aspect);
        Distance = Radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, a))) * 1.1;
    }
    public void Reset(double aspect) { Yaw = 0.5; Pitch = 0.15; Fit(aspect); }
    public double Near
    {
        get { double floor = Math.Max(Radius * 1e-9, 1e-12); double baseNear = Math.Max(floor, Radius * NearFactor);
            if (!(Distance > 0) || Distance >= Radius) return baseNear;
            return Math.Max(floor, Math.Min(baseNear, Distance * CloseNearFraction)); }
    }
    public double Far => Math.Max(Near * 2, Radius * FarFactor);
}
