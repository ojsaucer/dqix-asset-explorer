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

// Kept with the desktop raster camera so legacy source-only helpers can compile this file
// without also compiling or referencing the shared Dqix.Rendering contract assembly.
public enum DqixModelProjectionMode
{
    Perspective = 0,
    Orthographic = 1
}

public static class DqixModelProjectionMath
{
    public static double FitDistance(double radius, double aspect)
    {
        double a = Math.Max(0.1, aspect);
        return radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, a))) * 1.1;
    }
}

public sealed class DqixModelRasterOptions
{
    public DqixModelSampling Sampling = DqixModelSampling.Nearest;
    // True forces both faces for every part (legacy behaviour). When false and HonorDoubleSided is
    // true, each part's native DoubleSided flag decides: single-sided parts are then back-face
    // culled like the DS hardware and double-sided parts render both faces. The main preview, map
    // scenes and thumbnails set TwoSided = false and HonorDoubleSided = true explicitly.
    public bool TwoSided = true;
    public bool HonorDoubleSided;
    // Model rest views set this so a single-sided model that culls to zero pixels is drawn two-sided
    // instead of vanishing. Map scenes and thumbnails keep single-sided culling.
    // Matches the retained WPF scene: AmbientLight(150,150,150) + white DirectionalLight(-1,-2,-3).
    public double Ambient = 150.0 / 255.0;
    public Vector3D LightDirection = new Vector3D(-1, -2, -3);
    public int BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;
    public DqixModelProjectionMode ProjectionMode = DqixModelProjectionMode.Perspective;
    public float OrthographicSize = 4f;
    public bool DrawTextured = true;
    // Edge anti-aliasing by supersampling: the scene is rasterised at Supersample x in each axis and
    // box-downsampled. 1 disables it. The DS anti-aliases opaque polygon edges only (never texture
    // interiors), so this is a display refinement, not texture filtering. Clamped to 1..8 at render
    // (and reduced further if the enlarged frame would exceed the bounded frame size).
    public int Supersample = 1;
    // Off keeps the unlit look the preview shipped with; on shades every triangle with the retained
    // ambient and directional light, using the model's own normals.
    public bool Lighting;
    // Draws triangle edges instead of filled triangles. Texture work is skipped, so the result is
    // geometry only, as the control says.
    public bool Wireframe;
    public bool FallbackTwoSidedWhenBlank;
    // Model views and their thumbnails set this so a model that renders no pixels because alpha
    // transparency hides every texel is retried with all alpha ignored (opaque RGB). Real alpha
    // stays in use for any model that already has visible pixels.
    public bool FallbackIgnoreAlphaWhenBlank;
    // Blank-model fallback (Jay 2026-12-23): an edge-on shape (model 4790: a door plane exactly
    // edge-on at the canonical yaw 0.5) renders no pixels because its whole outline collapses to a
    // line on screen. Only then the render is repeated with the camera turned to TurnedYaw (0 by
    // default), and only for a view that shows pixels with real alpha: the ignore-alpha fallback
    // keeps its order on the canonical view and never drives the turn, so alpha-0 data stays as it
    // is. A model that already shows pixels never turns.
    public bool FallbackTurnedYawWhenBlank;
    public double TurnedYaw = 0.0;
    // Index into the parts list passed to Render (before the alpha sort) to highlight, or -1.
    public int HighlightPart = -1;
    public int HighlightR = 255, HighlightG = 230, HighlightB = 90;
    // Second fill light for the Lighting mode. Default 0 keeps the original unlit look unchanged.
    public Vector3D FillDirection = new Vector3D(1, 2, 3);
    public double Fill = 0.25;
    // Line pairs drawn over the finished frame in view space. The browser supplies the rest-pose
    // skeleton; nothing here invents a joint position.
    public List<Point3D[]> OverlayLines = new List<Point3D[]>();
    public int OverlayR = 255, OverlayG = 220, OverlayB = 90;
    // Bounding-box edges, drawn after the skeleton overlay in their own colour.
    public List<Point3D[]> BoundsLines = new List<Point3D[]>();
    public int BoundsR = 90, BoundsG = 200, BoundsB = 255;
    // Selected skeleton-node marker drawn after the other overlays, in its own colour.
    public List<Point3D[]> MarkerLines = new List<Point3D[]>();
    public int MarkerR = 255, MarkerG = 230, MarkerB = 90;
}

// Orbit camera with the exact parameterisation used by the retained WPF presenter, so camera
// position, orbit, zoom, fit and reset stay deterministic and comparable.
public sealed class DqixModelCamera
{
    public Point3D Center;
    public double Radius = 1, Distance = 2, Yaw = 0.5, Pitch = 0.15;
    public double FieldOfView = 45;
    public DqixModelProjectionMode ProjectionMode = DqixModelProjectionMode.Perspective;
    public float OrthographicSize = 4f;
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
    /// <summary>Projects a world-space point with the preview camera used by model and rig overlays.</summary>
    public bool TryProjectPoint(Point3D point, double width, double height, out double screenX, out double screenY, out double depth)
    {
        screenX = screenY = depth = 0;
        if (width <= 0 || height <= 0) return false;
        Point3D eye = Position;
        Vector3D forward = Center - eye;
        if (forward.LengthSquared < 1e-18) return false;
        forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward);
        if (up.LengthSquared < 1e-18) return false;
        up.Normalize();
        Vector3D delta = point - eye;
        depth = Vector3D.DotProduct(delta, forward);
        if (!(depth > Near)) return false;
        double tanHalf = Math.Tan(FieldOfView * Math.PI / 360.0);
        double aspect = width / (double)height;
        double ndcX = Vector3D.DotProduct(delta, right) / (depth * tanHalf * aspect);
        double ndcY = Vector3D.DotProduct(delta, up) / (depth * tanHalf);
        screenX = (ndcX + 1.0) * 0.5 * width;
        screenY = (1.0 - ndcY) * 0.5 * height;
        return !Double.IsNaN(screenX) && !Double.IsInfinity(screenX) && !Double.IsNaN(screenY) && !Double.IsInfinity(screenY);
    }
    public void Orbit(double horizontal, double vertical)
    {
        Yaw += horizontal; Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + vertical));
    }
    // Wide zoom-in range for the model viewer (Jay 2026-12-24): ZoomAround and ClampDistance
    // reach 0.02x the model radius, 55x closer than the old 1.1x limit, so a face, a hand or a
    // weapon can fill the view. The far limit stays 20x the radius so the whole model fits.
    // Zoom keeps the map view's existing 1.1x..20x radius bounds so the map is unchanged.
    public const double MinDistanceFactor = 0.02;
    public const double MaxDistanceFactor = 20.0;
    // When zoomed inside the model radius the near plane is 1% of the camera distance
    // instead of the fixed 1% of the radius, so parts close to the camera stay visible.
    // At normal distance the near plane is unchanged.
    public const double CloseNearFraction = 0.01;
    public void Zoom(double factor)
    {
        if (Radius <= 0) return;
        Distance = Math.Max(Radius * 1.1, Math.Min(Radius * MaxDistanceFactor, Distance * factor));
    }
    // Zooms about a point: the eye moves along the line from the anchor to the eye, so the
    // anchor keeps its place on screen. Used for the cursor and the selected part.
    public void ZoomAround(Point3D anchor, double factor)
    {
        if (!(Radius > 0) || !(Distance > 0)) return;
        double target = ClampDistance(Distance * factor, Radius);
        if (Double.IsNaN(target) || Double.IsInfinity(target) || target <= 0) return;
        double ratio = target / Distance;
        if (ratio != 1.0)
            Center = new Point3D(
                anchor.X + (Center.X - anchor.X) * ratio,
                anchor.Y + (Center.Y - anchor.Y) * ratio,
                anchor.Z + (Center.Z - anchor.Z) * ratio);
        Distance = target;
    }
    public static double ClampDistance(double distance, double radius)
    {
        if (!(radius > 0) || Double.IsNaN(distance) || Double.IsInfinity(distance)) return distance;
        return Math.Max(radius * MinDistanceFactor, Math.Min(radius * MaxDistanceFactor, distance));
    }
    public void Fit(double aspect)
    {
        if (Radius <= 0) return;
        Distance = DqixModelProjectionMath.FitDistance(Radius, aspect);
    }
    public void Reset(double aspect)
    {
        Yaw = 0.5; Pitch = 0.15; Fit(aspect);
    }
    public double Near
    {
        get
        {
            double floor = Math.Max(Radius * 1e-9, 1e-12);
            double baseNear = Math.Max(floor, Radius * NearFactor);
            if (!(Distance > 0) || Distance >= Radius) return baseNear;
            return Math.Max(floor, Math.Min(baseNear, Distance * CloseNearFraction));
        }
    }
    public double Far { get { return Math.Max(Near * 2, Radius * FarFactor); } }
}

// Camera framing bounds that ignore extreme outlier vertices. Normal meshes keep the same
// center and radius as before. A small set of vertices far outside the axis median band (the
// z017b case: 4 vertices about 65,000 units away from a 10-unit monster) must not shrink the
// visible mesh below one pixel. The check only changes the camera, never vertex or asset data.
public static class DqixModelCameraBounds
{
    public const double OutlierMads = 64.0;
    const double MinRadius = 0.0;
    static double Axis(Point3D p, int axis) { return axis == 0 ? p.X : axis == 1 ? p.Y : p.Z; }
    public static List<Point3D> WithoutOutliers(List<Point3D> points)
    {
        if (points == null || points.Count < 5) return points;
        double[] low = new double[3], high = new double[3];
        for (int axis = 0; axis < 3; axis++)
        {
            var vals = new double[points.Count];
            for (int i = 0; i < points.Count; i++) vals[i] = Axis(points[i], axis);
            Array.Sort(vals);
            double med = vals[(vals.Length - 1) / 2];
            var dev = new double[vals.Length];
            for (int i = 0; i < vals.Length; i++) dev[i] = Math.Abs(vals[i] - med);
            Array.Sort(dev);
            double mad = dev[(dev.Length - 1) / 2];
            if (mad > 0) { low[axis] = med - OutlierMads * mad; high[axis] = med + OutlierMads * mad; }
            else { low[axis] = vals[0]; high[axis] = vals[vals.Length - 1]; }
        }
        var kept = new List<Point3D>(points.Count);
        foreach (Point3D p in points)
        {
            bool ok = true;
            for (int axis = 0; axis < 3; axis++) { double v = Axis(p, axis); if (v < low[axis] || v > high[axis]) { ok = false; break; } }
            if (ok) kept.Add(p);
        }
        // Only a small tail may be treated as outliers (at most 10% of the points); otherwise
        // keep the real bounds so a normal sparse mesh is never cropped.
        int minimumKept = (9 * points.Count + 9) / 10;
        return kept.Count < minimumKept || kept.Count == points.Count ? points : kept;
    }
    static void FitPoints(List<Point3D> points, out Point3D center, out double radius)
    {
        List<Point3D> kept = WithoutOutliers(points);
        if (kept == null || kept.Count == 0) { center = new Point3D(0, 0, 0); radius = 0; return; }
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (Point3D p in kept)
        {
            if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
            if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
        }
        center = new Point3D((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
        double dx = maxX - minX, dy = maxY - minY, dz = maxZ - minZ;
        radius = Math.Sqrt(dx * dx + dy * dy + dz * dz) * 0.5;
        if (Double.IsNaN(radius) || Double.IsInfinity(radius)) radius = 0;
    }
    static void FitMeshVertices(DqixModelMesh mesh, out Point3D center, out double radius)
    {
        var points = new List<Point3D>();
        if (mesh != null && mesh.Parts != null) foreach (DqixModelPart part in mesh.Parts)
            if (part != null && part.Positions != null) foreach (Point3D p in part.Positions) points.Add(p);
        FitPoints(points, out center, out radius);
    }
    public static void Fit(IList<DqixModelPart> parts, out Point3D center, out double radius)
    {
        var points = new List<Point3D>();
        if (parts != null) foreach (DqixModelPart part in parts)
            if (part != null && part.Positions != null) foreach (Point3D p in part.Positions) points.Add(p);
        if (points.Count == 0) { center = new Point3D(0, 0, 0); radius = 0; return; }
        FitPoints(points, out center, out radius);
    }
    public static void Fit(DqixModelMesh mesh, out Point3D center, out double radius)
    {
        var points = new List<Point3D>();
        if (mesh != null && mesh.Parts != null) foreach (DqixModelPart part in mesh.Parts)
            if (part != null && part.Positions != null) foreach (Point3D p in part.Positions) points.Add(p);
        if (points.Count == 0 && mesh != null && !mesh.Bounds.IsEmpty)
        {
            Rect3D b = mesh.Bounds;
            center = new Point3D(b.X + b.SizeX * 0.5, b.Y + b.SizeY * 0.5, b.Z + b.SizeZ * 0.5);
            radius = Math.Sqrt(b.SizeX * b.SizeX + b.SizeY * b.SizeY + b.SizeZ * b.SizeZ) * 0.5;
            if (Double.IsNaN(radius) || Double.IsInfinity(radius)) radius = 0;
            return;
        }
        FitMeshVertices(mesh, out center, out radius);
    }
}

// Frames a thumbnail camera from the mesh's bind-pose outline as projected on screen. The
// canonical view angle is kept; only the distance and look-at point move so the projected
// outline is centered and fills the frame with a small margin (about 5% on each side).
public static class DqixModelThumbnailFraming
{
    public const double MarginFraction = 0.05;

    public static DqixModelCamera Frame(DqixModelMesh mesh, double yaw, double pitch, int width, int height)
    {
        int frameWidth = Math.Max(1, width), frameHeight = Math.Max(1, height);
        DqixModelCamera camera = new DqixModelCamera { Yaw = yaw, Pitch = pitch };
        double aspect = frameWidth / (double)frameHeight;
        double tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 180.0 / 2.0);
        double margin = Math.Max(0.0, Math.Min(0.45, MarginFraction));
        double target = 1.0 - 2.0 * margin;
        List<Point3D> points = BindPosePoints(mesh);
        if (points.Count == 0)
        {
            camera.Center = new Point3D(0, 0, 0);
            camera.Radius = 1.0;
            camera.Fit(aspect);
            return camera;
        }
        points = DqixModelCameraBounds.WithoutOutliers(points);
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (Point3D point in points)
        {
            if (point.X < minX) minX = point.X; if (point.X > maxX) maxX = point.X;
            if (point.Y < minY) minY = point.Y; if (point.Y > maxY) maxY = point.Y;
            if (point.Z < minZ) minZ = point.Z; if (point.Z > maxZ) maxZ = point.Z;
        }
        Point3D center = new Point3D((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
        double radius = 0;
        foreach (Point3D point in points)
        {
            double dx = point.X - center.X, dy = point.Y - center.Y, dz = point.Z - center.Z;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d > radius) radius = d;
        }
        if (!(radius >= 1e-6)) radius = 1e-6;
        Vector3D forward = new Vector3D(-Math.Sin(yaw) * Math.Cos(pitch), -Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, -1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        camera.Center = center; camera.Radius = radius;
        camera.Fit(aspect);
        double minDistance = radius * 1.05;
        double distance = Math.Max(camera.Distance, minDistance);
        double bestDistance = distance;
        double bestError = double.MaxValue;
        bool converged = false;
        for (int iteration = 0; iteration < 20; iteration++)
        {
            Recenter(points, ref center, distance, right, up, forward, aspect, tanHalf);
            double extentX = 0, extentY = 0;
            foreach (Point3D point in points)
            {
                double ndcX, ndcY;
                ProjectNdc(point, center, right, up, forward, distance, aspect, tanHalf, out ndcX, out ndcY);
                if (Math.Abs(ndcX) > extentX) extentX = Math.Abs(ndcX);
                if (Math.Abs(ndcY) > extentY) extentY = Math.Abs(ndcY);
            }
            double extent = Math.Max(extentX, extentY) / target;
            if (!(extent > 0) || Double.IsNaN(extent) || Double.IsInfinity(extent)) break;
            double error = Math.Abs(extent - 1.0);
            if (error < bestError) { bestError = error; bestDistance = distance; }
            if (error <= 0.0005) { converged = true; break; }
            double nextDistance = distance * extent;
            // Never clamp the distance down to minDistance: that throws the projected outline to
            // a huge extent and starts a two-cycle. A mesh that needs the camera inside or at its
            // bounding sphere is not converging, so the bounds fit below keeps it visible.
            if (!(nextDistance >= minDistance) || Double.IsNaN(nextDistance) || Double.IsInfinity(nextDistance)) break;
            if (Math.Abs(nextDistance - distance) <= distance * 0.00005) { converged = true; break; }
            distance = nextDistance;
        }
        if (!converged)
        {
            // Thin and wide outlines can make the distance iteration oscillate. A plain bounding
            // sphere fit always frames the whole mesh, so the thumbnail cannot go blank here.
            Point3D boundsCenter;
            double boundsRadius;
            DqixModelCameraBounds.Fit(mesh, out boundsCenter, out boundsRadius);
            camera.Center = boundsCenter;
            camera.Radius = boundsRadius;
            camera.Fit(aspect);
            return camera;
        }
        distance = bestDistance;
        Recenter(points, ref center, distance, right, up, forward, aspect, tanHalf);
        double finalRadius = 1e-6;
        foreach (Point3D point in points)
        {
            double dx = point.X - center.X, dy = point.Y - center.Y, dz = point.Z - center.Z;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d > finalRadius) finalRadius = d;
        }
        camera.Center = center;
        camera.Distance = distance;
        camera.Radius = finalRadius;
        return camera;
    }

    static List<Point3D> BindPosePoints(DqixModelMesh mesh)
    {
        List<Point3D> points = new List<Point3D>();
        if (mesh == null || mesh.Parts == null) return points;
        foreach (DqixModelPart part in mesh.Parts)
        {
            if (part == null || part.Positions == null || part.Positions.Count == 0) continue;
            if (part.Indices != null && part.Indices.Count > 0)
            {
                bool[] used = new bool[part.Positions.Count];
                foreach (int index in part.Indices)
                    if (index >= 0 && index < used.Length) used[index] = true;
                for (int i = 0; i < used.Length; i++)
                    if (used[i]) points.Add(part.Positions[i]);
            }
            else
            {
                foreach (Point3D point in part.Positions) points.Add(point);
            }
        }
        return points;
    }

    static void Recenter(List<Point3D> points, ref Point3D center, double distance, Vector3D right, Vector3D up,
        Vector3D forward, double aspect, double tanHalf)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            foreach (Point3D point in points)
            {
                double ndcX, ndcY;
                ProjectNdc(point, center, right, up, forward, distance, aspect, tanHalf, out ndcX, out ndcY);
                if (ndcX < minX) minX = ndcX; if (ndcX > maxX) maxX = ndcX;
                if (ndcY < minY) minY = ndcY; if (ndcY > maxY) maxY = ndcY;
            }
            double shiftRight = (minX + maxX) * 0.5 * aspect * tanHalf * distance;
            double shiftUp = (minY + maxY) * 0.5 * tanHalf * distance;
            if (Math.Abs(shiftRight) < 1e-12 && Math.Abs(shiftUp) < 1e-12) return;
            center = new Point3D(
                center.X + right.X * shiftRight + up.X * shiftUp,
                center.Y + right.Y * shiftRight + up.Y * shiftUp,
                center.Z + right.Z * shiftRight + up.Z * shiftUp);
        }
    }

    static void ProjectNdc(Point3D point, Point3D center, Vector3D right, Vector3D up, Vector3D forward,
        double distance, double aspect, double tanHalf, out double ndcX, out double ndcY)
    {
        double qx = point.X - center.X, qy = point.Y - center.Y, qz = point.Z - center.Z;
        double depth = qx * forward.X + qy * forward.Y + qz * forward.Z + distance;
        if (depth < 1e-9) depth = 1e-9;
        ndcX = (qx * right.X + qy * right.Y + qz * right.Z) / (aspect * tanHalf * depth);
        ndcY = (qx * up.X + qy * up.Y + qz * up.Z) / (tanHalf * depth);
    }
}

// An exact BGRA copy of one verified atlas PNG. Loading never resamples: it is a byte-for-byte
// format normalisation only.
public sealed class DqixModelTexture
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Pixels { get; private set; }
    bool? alphaEvidence;
    // True when at least one texel has alpha below 255 (the same evidence the loader records in
    // DqixModelPart.HasAlpha). NativeAlpha is used as preview opacity only with this evidence.
    public bool HasAlphaEvidence
    {
        get
        {
            if (!alphaEvidence.HasValue)
            {
                bool found = false;
                byte[] pixels = Pixels;
                if (pixels != null) for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] < 255) { found = true; break; }
                alphaEvidence = found;
            }
            return alphaEvidence.Value;
        }
    }
    // Area materials retain native addressing instead of expanding potentially huge
    // repeated terrain atlases. Existing model atlases keep the clamp defaults.
    public bool RepeatS, RepeatT, MirrorS, MirrorT;
    // Apply the part's native sampling addressing when the part uses the original texture with
    // native UVs instead of an expanded clamp atlas.
    public void ApplyAddressing(DqixModelPart part)
    {
        if (part == null) return;
        RepeatS = part.TextureRepeatS; RepeatT = part.TextureRepeatT;
        MirrorS = part.TextureMirrorS; MirrorT = part.TextureMirrorT;
    }
    DqixModelTexture() { }
    public static DqixModelTexture FromFile(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var source = new Bitmap(stream))
            return FromBitmap(source);
    }
    // Byte-exact in-memory copy of an already verified bitmap (native generator atlas or texture).
    public static DqixModelTexture FromBitmap(Bitmap source)
    {
        if (source == null) throw new ArgumentNullException("source");
        // Lock the decoded 32-bit pixels directly so straight RGB under alpha 0 survives. A
        // DrawImageUnscaled copy zeroes RGB wherever alpha is 0, which would make the
        // blank-only ignore-alpha fallback draw black instead of the stored colours.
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
            var area = new DrawingRectangle(0, 0, read.Width, read.Height);
            var data = read.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[read.Width * read.Height * 4];
                for (int y = 0; y < read.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, y * read.Width * 4, read.Width * 4);
                return new DqixModelTexture { Width = read.Width, Height = read.Height, Pixels = pixels };
            }
            finally { read.UnlockBits(data); }
        }
        finally { if (copy != null) copy.Dispose(); }
    }
}

// A BGRA colour buffer plus an inverse-depth (1/z) buffer. Larger inverse depth is closer.
public sealed class DqixModelFrame
{
    public readonly int Width, Height;
    public readonly byte[] Pixels;
    public readonly int BackgroundR, BackgroundG, BackgroundB;
    public bool TransparentOutput;
    // True when rasterized geometry changed at least one pixel from the background (overlay lines do not set it).
    public bool HasVisibleGeometry;
    // True when the final visible pixels came from the turned-yaw edge-on fallback.
    public bool UsedTurnedYawFallback;
    readonly float[] depth;
    public DqixModelFrame(int width, int height, int r, int g, int b)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width", "Frame dimensions outside bounded support.");
        Width = width; Height = height; BackgroundR = r; BackgroundG = g; BackgroundB = b;
        Pixels = new byte[width * height * 4];
        depth = new float[width * height];
        for (int i = 0; i < Pixels.Length; i += 4)
        {
            Pixels[i] = (byte)b; Pixels[i + 1] = (byte)g; Pixels[i + 2] = (byte)r; Pixels[i + 3] = 255;
        }
    }
    // Transparent background (alpha 0) for preview-content export.
    public DqixModelFrame(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width", "Frame dimensions outside bounded support.");
        Width = width; Height = height;
        Pixels = new byte[width * height * 4];
        depth = new float[width * height];
        TransparentOutput = true;
        // all zeros => transparent black background
    }
    public float[] Depth { get { return depth; } }
    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        CopyTo(bitmap);
        return bitmap;
    }
    // Copies this frame into an existing BGRA bitmap so playback can reuse its display buffer.
    public void CopyTo(Bitmap bitmap)
    {
        if (bitmap == null) throw new ArgumentNullException("bitmap");
        if (bitmap.Width != Width || bitmap.Height != Height) throw new ArgumentException("Bitmap size must match the frame size.", "bitmap");
        var area = new DrawingRectangle(0, 0, Width, Height);
        var data = bitmap.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride == Width * 4) Marshal.Copy(Pixels, 0, data.Scan0, Pixels.Length);
            else for (int y = 0; y < Height; y++) Marshal.Copy(Pixels, y * Width * 4, IntPtr.Add(data.Scan0, y * data.Stride), Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
    }
}

public static class DqixModelRasterizer
{
    struct ViewVertex { public double X, Y, Z, U, V; }
    struct ScreenVertex { public double X, Y, InvZ, U, V; }

    [ThreadStatic] static byte[] clearPixelTemplate;
    [ThreadStatic] static int clearPixelKey = -1;
    static void ResetFrame(DqixModelFrame frame, DqixModelRasterOptions options)
    {
        byte[] pixels = frame.Pixels;
        if (frame.TransparentOutput) Array.Clear(pixels, 0, pixels.Length);
        else
        {
            int key = (options.BackgroundR << 16) | (options.BackgroundG << 8) | options.BackgroundB;
            if (clearPixelTemplate == null || clearPixelTemplate.Length != pixels.Length || clearPixelKey != key)
            {
                clearPixelTemplate = new byte[pixels.Length];
                byte bgB = (byte)options.BackgroundB, bgG = (byte)options.BackgroundG, bgR = (byte)options.BackgroundR;
                for (int i = 0; i < clearPixelTemplate.Length; i += 4)
                {
                    clearPixelTemplate[i] = bgB; clearPixelTemplate[i + 1] = bgG;
                    clearPixelTemplate[i + 2] = bgR; clearPixelTemplate[i + 3] = 255;
                }
                clearPixelKey = key;
            }
            Buffer.BlockCopy(clearPixelTemplate, 0, pixels, 0, pixels.Length);
        }
        Array.Clear(frame.Depth, 0, frame.Depth.Length);
        frame.HasVisibleGeometry = false;
    }

    // Returns the number of source triangles submitted (equal to mesh.Triangles), so callers can
    // assert the renderer received the whole parsed mesh exactly like the WPF scene check did.
    // Model-level fallbacks stop a model from vanishing. Every retry runs only when the previous
    // attempt left the frame with no visible geometry, so a model that already shows pixels keeps
    // its normal faces and alpha: first disable NativeAlpha when it leaves no geometry, then (for
    // views that opt in) ignore all alpha and draw opaque RGB, then (for views that opt in) draw
    // both faces when single-sided culling leaves no geometry. Culling and real alpha stay the rule
    // otherwise.
    public static int Render(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options, CancellationToken token)
    {
        if (frame == null || camera == null || parts == null) throw new ArgumentNullException("frame");
        if (options == null) options = new DqixModelRasterOptions();
        frame.UsedTurnedYawFallback = false;
        int supersample = options.Supersample < 1 ? 1 : (options.Supersample > 8 ? 8 : options.Supersample);
        while (supersample > 1 && (frame.Width * supersample > 4096 || frame.Height * supersample > 4096)) supersample--;
        int submitted = RenderChain(frame, camera, parts, textures, options, supersample, token, true);
        if (frame.HasVisibleGeometry) return submitted;
        if (options.FallbackTurnedYawWhenBlank && Math.Abs(camera.Yaw - options.TurnedYaw) > 1e-9 && EdgeOnView(frame, camera, parts))
        {
            // Blank-model fallback (Jay 2026-12-23): the canonical view is edge-on. Turn the camera
            // to the fallback yaw and repeat the chain there without the ignore-alpha retry, so a
            // model whose only pixels need alpha ignored (alpha-0 data, invisible by design) stays
            // blank and never turns.
            DqixModelCamera turned = new DqixModelCamera
            {
                Center = camera.Center, Radius = camera.Radius, Distance = camera.Distance,
                Yaw = options.TurnedYaw, Pitch = camera.Pitch,
                FieldOfView = camera.FieldOfView, NearFactor = camera.NearFactor, FarFactor = camera.FarFactor
            };
            int turnedSubmitted = RenderChain(frame, turned, parts, textures, options, supersample, token, false);
            if (frame.HasVisibleGeometry) { frame.UsedTurnedYawFallback = true; return turnedSubmitted; }
        }
        return submitted;
    }

    // Edge-on test for the turned-camera fallback: at the canonical view the projected outline of
    // the whole mesh collapses to a line or a point (less than one pixel across in one screen
    // direction). Model 4790 is a door plane exactly edge-on at yaw 0.5, 0.2 px wide. A sparse
    // sub-pixel model (model 3598) still has a two-dimensional outline and is not edge-on, so the
    // camera never turns for it. Collapsed rest triangles (model 1237) carry no area and do not
    // count as an outline.
    const double EdgeOnPixels = 1.0;
    public static bool EdgeOnView(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts)
    {
        Point3D eye = camera.Position;
        Vector3D forward = camera.Center - eye;
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, 1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        double tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 180.0 / 2.0);
        double aspect = frame.Width / (double)frame.Height;
        double near = camera.Near;
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        int seen = 0;
        foreach (DqixModelPart part in parts)
        {
            if (part == null || part.HiddenByNodeVisibility || part.Indices == null || part.Positions == null) continue;
            for (int t = 0; t + 2 < part.Indices.Count; t += 3)
            {
                int i0 = part.Indices[t], i1 = part.Indices[t + 1], i2 = part.Indices[t + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.Positions.Count || i1 >= part.Positions.Count || i2 >= part.Positions.Count) continue;
                Vector3D edge1 = part.Positions[i1] - part.Positions[i0], edge2 = part.Positions[i2] - part.Positions[i0];
                if (Vector3D.CrossProduct(edge1, edge2).LengthSquared < 1e-18) continue;
                ViewVertex a = View(part.Positions[i0], default(WpfPoint), eye, right, up, forward);
                ViewVertex b = View(part.Positions[i1], default(WpfPoint), eye, right, up, forward);
                ViewVertex c = View(part.Positions[i2], default(WpfPoint), eye, right, up, forward);
                if (a.Z < near || b.Z < near || c.Z < near) continue;
                foreach (ScreenVertex s in new ScreenVertex[] { Project(a, tanHalf, aspect, frame.Width, frame.Height), Project(b, tanHalf, aspect, frame.Width, frame.Height), Project(c, tanHalf, aspect, frame.Width, frame.Height) })
                {
                    if (s.X < minX) minX = s.X; if (s.X > maxX) maxX = s.X;
                    if (s.Y < minY) minY = s.Y; if (s.Y > maxY) maxY = s.Y;
                }
                seen++;
            }
        }
        if (seen == 0) return false;
        double width = maxX - minX, height = maxY - minY;
        return (width <= EdgeOnPixels || height <= EdgeOnPixels) && Math.Max(width, height) > EdgeOnPixels;
    }

    // The attempts for one camera: normal faces and alpha, then NativeAlpha off, then the opt-in
    // ignore-alpha and two-sided retries. Each retry runs only when the previous one left no pixels.
    // The turned-camera pass runs this chain with ignoreAlphaFallback false.
    static int RenderChain(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options, int supersample, CancellationToken token, bool ignoreAlphaFallback)
    {
        bool usedNative;
        bool allowIgnoreAlpha = ignoreAlphaFallback && options.FallbackIgnoreAlphaWhenBlank;
        int submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, false, false, false, out usedNative, token);
        if (frame.HasVisibleGeometry) return submitted;
        if (usedNative)
        {
            submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, false, true, false, out usedNative, token);
            if (frame.HasVisibleGeometry) return submitted;
        }
        if (allowIgnoreAlpha)
        {
            submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, false, false, true, out usedNative, token);
            if (frame.HasVisibleGeometry) return submitted;
        }
        if (options.FallbackTwoSidedWhenBlank && !options.TwoSided)
        {
            submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, true, false, false, out usedNative, token);
            if (frame.HasVisibleGeometry) return submitted;
            if (usedNative)
            {
                submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, true, true, false, out usedNative, token);
                if (frame.HasVisibleGeometry) return submitted;
            }
            if (allowIgnoreAlpha)
                submitted = RenderAttempt(frame, camera, parts, textures, options, supersample, true, false, true, out usedNative, token);
        }
        return submitted;
    }

    static int RenderAttempt(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options, int supersample,
        bool forceTwoSided, bool disableNativeOpacity, bool ignoreAlpha, out bool usedNativeOpacity, CancellationToken token)
    {
        if (supersample <= 1)
        {
            ResetFrame(frame, options);
            return RenderCore(frame, camera, parts, textures, options, forceTwoSided, disableNativeOpacity, ignoreAlpha, out usedNativeOpacity, token);
        }
        // Supersample: rasterise into a larger frame with identical aspect, then box-downsample.
        var high = new DqixModelFrame(frame.Width * supersample, frame.Height * supersample,
            options.BackgroundR, options.BackgroundG, options.BackgroundB);
        int submitted = RenderCore(high, camera, parts, textures, options, forceTwoSided, disableNativeOpacity, ignoreAlpha, out usedNativeOpacity, token);
        Downsample(high, frame, supersample);
        frame.HasVisibleGeometry = high.HasVisibleGeometry;
        return submitted;
    }

    sealed class AlphaTriangle
    {
        public int PartIndex, T;
        public DqixModelPart Part;
        public DqixModelTexture Texture;
        public bool Highlight, TwoSided, NativeOpacity;
        public double Depth;
    }
    static readonly System.Comparison<AlphaTriangle> AlphaDepthOrder = delegate(AlphaTriangle x, AlphaTriangle y)
    {
        int byDepth = y.Depth.CompareTo(x.Depth);
        if (byDepth != 0) return byDepth;
        int byPart = x.PartIndex.CompareTo(y.PartIndex);
        return byPart != 0 ? byPart : x.T.CompareTo(y.T);
    };
    // Per-thread clipping scratch: every triangle is clipped against the near plane before rasterising,
    // so reusing this buffer keeps playback passes free of per-triangle array and list allocations.
    [ThreadStatic] static ViewVertex[] nearClipScratch;

    static bool FrontFacing(ViewVertex a, ViewVertex b, ViewVertex c)
    {
        // View space: camera sits at the origin looking along +Z, so a counter-clockwise front face has
        // a positive cross-product Z component. This matches the parsed COLLADA winding and the DS front face.
        double bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y;
        return bx * cy - by * cx > 1e-12;
    }

    // NativeAlpha is the native 5-bit polygon alpha attribute (0..31, 31 = opaque) recorded from the
    // material's polygon attributes. NativeAlpha alone is not evidence of transparency:
    //  - NativeAlpha 0 hides the part when it would draw a resolved texture or its flat colour.
    //    This is the main DQIX effect show/hide control (base polygon alpha and BMA0 alpha); the
    //    missing-texture pink marker and the textures-off pink view stay opaque;
    //  - values 1..30 scale pixel alpha (a * NativeAlpha / 31) only when the material has real alpha
    //    evidence: its bound texture has alpha with at least one texel below 255, or the loader
    //    recorded another proven alpha flag (HasAlpha). Without that evidence the part stays opaque;
    //  - out-of-range values are skipped and the part stays opaque, like 31;
    //  - the rule applies only when the part draws a resolved texture or its flat colour, so the
    //    missing-texture pink marker and the textures-off pink view keep full opacity;
    //  - a part whose NativeAlpha applies blends in the alpha pass, back-to-front;
    //  - if all parts would still render fully transparent, Render retries the model with NativeAlpha
    //    disabled so the model renders instead of coming out blank. Views that already need a blank
    //    fallback (thumbnails, rest view) also opt into the ignore-alpha retry; an active clip view
    //    turns that ignore-alpha retry off so an all-hidden animated frame stays hidden.
    static bool NativeOpacityEvidence(DqixModelPart part, DqixModelTexture texture)
    {
        if (part == null || part.NativeAlpha <= 0 || part.NativeAlpha >= 31) return false;
        return part.HasAlpha || (texture != null && texture.HasAlphaEvidence);
    }

    static int RenderCore(DqixModelFrame frame, DqixModelCamera camera, IList<DqixModelPart> parts,
        Func<DqixModelPart, DqixModelTexture> textures, DqixModelRasterOptions options,
        bool forceTwoSided, bool disableNativeOpacity, bool ignoreAlpha, out bool usedNativeOpacity, CancellationToken token)
    {
        if (textures == null) textures = delegate { return null; };
        usedNativeOpacity = false;

        Point3D eye = camera.Position;
        Vector3D forward = camera.Center - eye;
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, 1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        Vector3D light = options.LightDirection;
        if (light.LengthSquared > 1e-18) light.Normalize();

        double tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 180.0 / 2.0);
        double aspect = frame.Width / (double)frame.Height;
        double near = camera.Near;

        int submitted = 0;
        var alpha = new List<AlphaTriangle>();
        // Pass 0 draws every opaque part. Pass 1 collects alpha triangles from all parts so they can
        // be drawn globally back-to-front without writing depth; this keeps transparent surfaces
        // layered correctly over each other and over opaque geometry.
        for (int pass = 0; pass < 2; pass++)
        {
            bool collectAlpha = pass == 1;
            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                DqixModelPart part = parts[partIndex];
                if (part == null) continue;
                if (part.HiddenByNodeVisibility) continue;
                if (part.Indices == null || part.Positions == null) continue;
                bool highlight = options.HighlightPart >= 0 && partIndex == options.HighlightPart;
                bool textured = options.DrawTextured && part.HasTextureCoordinates && part.TexturePath != null;
                DqixModelTexture texture = null;
                if (textured) texture = textures(part);
                // Preview opacity from NativeAlpha (see NativeOpacityEvidence) applies only when the
                // part draws its resolved texture or its flat colour. The missing-texture pink marker
                // stays opaque. NativeAlpha 0 hides the part; it is not counted as usedNativeOpacity,
                // so only a real 1..30 fade triggers the disable-native-opacity retry. A part with
                // 1..30 and real alpha evidence blends in the alpha pass.
                bool drawable = texture != null || part.HasFlatColor;
                if (!ignoreAlpha && !disableNativeOpacity && drawable && part.NativeAlpha == 0) continue;
                bool nativeOpacity = !ignoreAlpha && !disableNativeOpacity && NativeOpacityEvidence(part, texture) && drawable;
                if (nativeOpacity) usedNativeOpacity = true;
                bool alphaPart = !ignoreAlpha && (part.HasAlpha || nativeOpacity);
                if (alphaPart != collectAlpha) continue;
                bool twoSided = forceTwoSided || options.TwoSided || (options.HonorDoubleSided && part.DoubleSided);
                bool opaque = ignoreAlpha || !part.HasAlpha;
                for (int t = 0; t + 2 < part.Indices.Count; t += 3)
                {
                    token.ThrowIfCancellationRequested();
                    int i0 = part.Indices[t], i1 = part.Indices[t + 1], i2 = part.Indices[t + 2];
                    submitted++;
                    if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.Positions.Count || i1 >= part.Positions.Count || i2 >= part.Positions.Count) continue;

                    var a = View(part.Positions[i0], textured ? part.UV[i0] : default(WpfPoint), eye, right, up, forward);
                    var b = View(part.Positions[i1], textured ? part.UV[i1] : default(WpfPoint), eye, right, up, forward);
                    var c = View(part.Positions[i2], textured ? part.UV[i2] : default(WpfPoint), eye, right, up, forward);
                    if (!options.Wireframe && !twoSided && !FrontFacing(a, b, c)) continue;
                    if (collectAlpha)
                    {
                        alpha.Add(new AlphaTriangle { PartIndex = partIndex, Part = part, T = t, Texture = texture,
                            Highlight = highlight, TwoSided = twoSided, NativeOpacity = nativeOpacity, Depth = (a.Z + b.Z + c.Z) / 3.0 });
                        continue;
                    }
                    DrawTriangle(frame, part, i0, i1, i2, a, b, c, texture, opaque, highlight, twoSided, nativeOpacity, ignoreAlpha,
                        light, options, near, tanHalf, aspect, token);
                }
            }
        }
        alpha.Sort(AlphaDepthOrder);
        foreach (var entry in alpha)
        {
            token.ThrowIfCancellationRequested();
            DqixModelPart part = entry.Part;
            int t = entry.T;
            int i0 = part.Indices[t], i1 = part.Indices[t + 1], i2 = part.Indices[t + 2];
            bool textured = entry.Texture != null;
            var a = View(part.Positions[i0], textured ? part.UV[i0] : default(WpfPoint), eye, right, up, forward);
            var b = View(part.Positions[i1], textured ? part.UV[i1] : default(WpfPoint), eye, right, up, forward);
            var c = View(part.Positions[i2], textured ? part.UV[i2] : default(WpfPoint), eye, right, up, forward);
            DrawTriangle(frame, part, i0, i1, i2, a, b, c, entry.Texture, false, entry.Highlight, entry.TwoSided, entry.NativeOpacity, ignoreAlpha,
                light, options, near, tanHalf, aspect, token);
        }
        // Overlay lines last, so a skeleton is never hidden by a triangle it belongs to. The depth test
        // is skipped on purpose: a bone inside the body must still be visible.
        DrawLinePairs(frame, options.OverlayLines, options.OverlayR, options.OverlayG, options.OverlayB, camera);
        DrawLinePairs(frame, options.BoundsLines, options.BoundsR, options.BoundsG, options.BoundsB, camera);
        DrawLinePairs(frame, options.MarkerLines, options.MarkerR, options.MarkerG, options.MarkerB, camera);
        return submitted;
    }

    // Draw the same view-space diagnostics over a GPU frame. Triangle rendering remains on the GPU;
    // this reuses the established software line rasterizer so overlay projection and colors match.
    public static void DrawOverlays(DqixModelFrame frame, DqixModelCamera camera, DqixModelRasterOptions options)
    {
        if (frame == null || camera == null || options == null) return;
        DrawLinePairs(frame, options.OverlayLines, options.OverlayR, options.OverlayG, options.OverlayB, camera);
        DrawLinePairs(frame, options.BoundsLines, options.BoundsR, options.BoundsG, options.BoundsB, camera);
        DrawLinePairs(frame, options.MarkerLines, options.MarkerR, options.MarkerG, options.MarkerB, camera);
    }
    static void DrawLinePairs(DqixModelFrame frame, List<Point3D[]> lines, int r, int g, int b,
        DqixModelCamera camera)
    {
        if (lines == null || lines.Count == 0) return;
        foreach (Point3D[] pair in lines)
        {
            if (pair == null || pair.Length < 2 || pair[0] == null || pair[1] == null) continue;
            double sx, sy, sd, ex, ey, ed;
            if (!camera.TryProjectPoint(pair[0], frame.Width, frame.Height, out sx, out sy, out sd)
                || !camera.TryProjectPoint(pair[1], frame.Width, frame.Height, out ex, out ey, out ed)) continue;
            Segment(frame, new ScreenVertex { X = sx, Y = sy, InvZ = 1.0 / sd },
                new ScreenVertex { X = ex, Y = ey, InvZ = 1.0 / ed }, r, g, b);
        }
    }

    static void DrawTriangle(DqixModelFrame frame, DqixModelPart part, int i0, int i1, int i2,
        ViewVertex a, ViewVertex b, ViewVertex c, DqixModelTexture texture, bool opaque,
        bool highlight, bool twoSided, bool nativeOpacity, bool ignoreAlpha, Vector3D light, DqixModelRasterOptions options,
        double near, double tanHalf, double aspect, CancellationToken token)
    {
        // Unlit by default, to keep the in-game appearance; Lighting shades with the normals.
        double shade = options.Lighting ? Shade(part, i0, i1, i2, light, twoSided, options) : 1.0;
        int clippedCount = ClipNearTriangle(a, b, c, near);
        var clipped = nearClipScratch;
        if (options.Wireframe)
        {
            int wr = highlight ? options.HighlightR : (part.HasFlatColor ? ClampByte(part.FlatR) : 200);
            int wg = highlight ? options.HighlightG : (part.HasFlatColor ? ClampByte(part.FlatG) : 200);
            int wb = highlight ? options.HighlightB : (part.HasFlatColor ? ClampByte(part.FlatB) : 200);
            for (int k = 0; k < clippedCount; k++)
                Segment(frame, Project(clipped[k], tanHalf, aspect, frame.Width, frame.Height),
                    Project(clipped[(k + 1) % clippedCount], tanHalf, aspect, frame.Width, frame.Height), wr, wg, wb);
            return;
        }
        for (int k = 2; k < clippedCount; k++)
            Raster(frame, Project(clipped[0], tanHalf, aspect, frame.Width, frame.Height),
                Project(clipped[k - 1], tanHalf, aspect, frame.Width, frame.Height),
                Project(clipped[k], tanHalf, aspect, frame.Width, frame.Height),
                texture, shade, opaque, nativeOpacity, ignoreAlpha, options.Sampling == DqixModelSampling.Bilinear, token,
                 part.HasFlatColor, part.FlatR, part.FlatG, part.FlatB, part,
                 highlight, options.HighlightR, options.HighlightG, options.HighlightB);
        if (highlight)
            for (int k = 0; k < clippedCount; k++)
                Segment(frame, Project(clipped[k], tanHalf, aspect, frame.Width, frame.Height),
                    Project(clipped[(k + 1) % clippedCount], tanHalf, aspect, frame.Width, frame.Height),
                    options.HighlightR, options.HighlightG, options.HighlightB);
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
        // A visible pixel in the high-resolution render can average back to the background
        // colour when a model covers less than one target pixel (the 44x44 thumbnails of sparse
        // map and effect meshes). Keep one real high-resolution pixel in that case so a valid
        // visible mesh never produces a blank thumbnail.
        if (source.HasVisibleGeometry)
        {
            bool any = false;
            for (int i = 0; i < t.Length; i += 4)
                if (t[i] != target.BackgroundB || t[i + 1] != target.BackgroundG || t[i + 2] != target.BackgroundR) { any = true; break; }
            if (!any)
            {
                int best = -1, bestScore = 0;
                for (int i = 0; i < s.Length; i += 4)
                {
                    int score = Math.Abs(s[i] - source.BackgroundB) + Math.Abs(s[i + 1] - source.BackgroundG) + Math.Abs(s[i + 2] - source.BackgroundR);
                    if (score > bestScore) { bestScore = score; best = i; }
                }
                if (best >= 0)
                {
                    int sy = (best / (source.Width * 4)) / factor;
                    int sx = ((best % (source.Width * 4)) / 4) / factor;
                    int o = sy * targetStride + sx * 4;
                    t[o] = s[best]; t[o + 1] = s[best + 1]; t[o + 2] = s[best + 2]; t[o + 3] = 255;
                }
            }
        }
    }

    static int ClampByte(double value)
    {
        if (value < 0) return 0;
        if (value > 255) return 255;
        return (int)value;
    }

    // One-pixel line without a depth test, clamped to the frame. Triangle edges and overlay lines only.
    static void Segment(DqixModelFrame frame, ScreenVertex a, ScreenVertex b, int r, int g, int blue)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)));
        if (steps <= 0) { Plot(frame, (int)Math.Round(a.X), (int)Math.Round(a.Y), r, g, blue); return; }
        if (steps > 8192) steps = 8192;
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            Plot(frame, (int)Math.Round(a.X + dx * t), (int)Math.Round(a.Y + dy * t), r, g, blue);
        }
    }

    static void Plot(DqixModelFrame frame, int x, int y, int r, int g, int b)
    {
        if (x < 0 || y < 0 || x >= frame.Width || y >= frame.Height) return;
        int i = (y * frame.Width + x) * 4;
        frame.Pixels[i] = (byte)b; frame.Pixels[i + 1] = (byte)g; frame.Pixels[i + 2] = (byte)r; frame.Pixels[i + 3] = 255;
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

    static double Shade(DqixModelPart part, int i0, int i1, int i2, Vector3D light, bool twoSided, DqixModelRasterOptions options)
    {
        Vector3D n = new Vector3D();
        bool haveNormals = part != null && part.Normals != null && part.Normals.Count == part.Positions.Count
            && i0 < part.Normals.Count && i1 < part.Normals.Count && i2 < part.Normals.Count;
        if (haveNormals)
        {
            n = part.Normals[i0] + part.Normals[i1] + part.Normals[i2];
        }
        if (n.LengthSquared < 1e-18 && part != null && part.Positions != null
            && i0 < part.Positions.Count && i1 < part.Positions.Count && i2 < part.Positions.Count)
        {
            n = Vector3D.CrossProduct(part.Positions[i1] - part.Positions[i0], part.Positions[i2] - part.Positions[i0]);
        }
        if (n.LengthSquared < 1e-18) return options.Ambient;
        n.Normalize();
        double nd = Vector3D.DotProduct(n, light);
        if (twoSided && nd < 0) nd = -nd;
        if (nd < 0) nd = 0;
        double fill = 0;
        if (options.Fill > 0 && options.FillDirection.LengthSquared > 1e-18)
        {
            Vector3D fillLight = options.FillDirection;
            fillLight.Normalize();
            double fd = Vector3D.DotProduct(n, fillLight);
            if (options.TwoSided && fd < 0) fd = -fd;
            if (fd > 0) fill = fd * options.Fill;
        }
        return Math.Min(1.0, options.Ambient + nd + fill);
    }

    static int ClipNearTriangle(ViewVertex a, ViewVertex b, ViewVertex c, double near)
    {
        if (nearClipScratch == null || nearClipScratch.Length < 8) nearClipScratch = new ViewVertex[8];
        ViewVertex[] polygon = nearClipScratch;
        int count = 0;
        for (int i = 0; i < 3; i++)
        {
            ViewVertex current, next;
            if (i == 0) { current = a; next = b; }
            else if (i == 1) { current = b; next = c; }
            else { current = c; next = a; }
            bool currentIn = current.Z >= near, nextIn = next.Z >= near;
            if (currentIn) polygon[count++] = current;
            if (currentIn != nextIn)
            {
                double t = (near - current.Z) / (next.Z - current.Z);
                polygon[count++] = new ViewVertex { X = current.X + (next.X - current.X) * t, Y = current.Y + (next.Y - current.Y) * t, Z = near,
                    U = current.U + (next.U - current.U) * t, V = current.V + (next.V - current.V) * t };
            }
        }
        return count;
    }

    static void Raster(DqixModelFrame frame, ScreenVertex v0, ScreenVertex v1, ScreenVertex v2,
        DqixModelTexture texture, double shade, bool writeDepth, bool nativeOpacity, bool ignoreAlpha, bool bilinear, CancellationToken token,
        bool flatColor, int flatR, int flatG, int flatB, DqixModelPart material,
        bool highlight, int highlightR, int highlightG, int highlightB)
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
                else if (flatColor) { r = flatR; g = flatG; b = flatB; a = 255; }
                else { r = 230; g = 65; b = 175; a = 255; }

                if (material.ApplyMaterial)
                {
                    if (nativeOpacity) a = a * Math.Max(0, Math.Min(31, material.NativeAlpha)) / 31;
                    r = r * material.MaterialR / 255; g = g * material.MaterialG / 255; b = b * material.MaterialB / 255;
                    // Ambient tints the diffuse; specular is added like emission (view-independent approximation).
                    if (material.ApplyAmbient)
                    {
                        r = r * material.AmbientR / 255; g = g * material.AmbientG / 255; b = b * material.AmbientB / 255;
                    }
                }
                else if (nativeOpacity)
                {
                    // Preview opacity from the material's native 5-bit polygon alpha (1..30), used only
                    // with real alpha evidence. NativeAlpha 0 is skipped before this point; parts
                    // without evidence stay opaque.
                    a = a * material.NativeAlpha / 31;
                }
                // The per-model ignore-alpha retry draws the model's true RGB opaque because the
                // normal attempts produced zero visible pixels.
                if (ignoreAlpha) a = 255;

                if (a <= 0) continue;
                r = (int)(r * shade); g = (int)(g * shade); b = (int)(b * shade);
                if (highlight)
                {
                    r = (r * 2 + highlightR) / 3; g = (g * 2 + highlightG) / 3; b = (b * 2 + highlightB) / 3;
                }
                if (material.ApplyMaterial) {
                    int specR = material.ApplyAmbient ? material.SpecularR : 0;
                    int specG = material.ApplyAmbient ? material.SpecularG : 0;
                    int specB = material.ApplyAmbient ? material.SpecularB : 0;
                    r = Math.Min(255, r + material.EmissionR + specR); g = Math.Min(255, g + material.EmissionG + specG); b = Math.Min(255, b + material.EmissionB + specB);
                }
                int offset = index * 4;
                if (!frame.HasVisibleGeometry)
                {
                    if (frame.TransparentOutput) frame.HasVisibleGeometry = true;
                    else if (a >= 255) frame.HasVisibleGeometry = r != frame.BackgroundR || g != frame.BackgroundG || b != frame.BackgroundB;
                    else
                    {
                        int inverseAlpha = 255 - a;
                        int outB = (b * a + pixels[offset] * inverseAlpha + 127) / 255;
                        int outG = (g * a + pixels[offset + 1] * inverseAlpha + 127) / 255;
                        int outR = (r * a + pixels[offset + 2] * inverseAlpha + 127) / 255;
                        frame.HasVisibleGeometry = outB != frame.BackgroundB || outG != frame.BackgroundG || outR != frame.BackgroundR;
                    }
                }
                if (a >= 255)
                {
                    pixels[offset] = (byte)b; pixels[offset + 1] = (byte)g; pixels[offset + 2] = (byte)r; pixels[offset + 3] = 255;
                    // Every fully opaque texel occludes geometry behind it, even on materials that also carry
                    // transparent (hole) texels. Depth must not be skipped for the whole material.
                    depth[index] = (float)invZ;
                }
                else if (writeDepth)
                {
                    // Opaque part with a colour-keyed translucent texel: blend, but do not let a partial
                    // texel block nearer geometry behind it. Holes (a==0) already discard above.
                    Blend(pixels, offset, r, g, b, a, frame.TransparentOutput);
                }
                else Blend(pixels, offset, r, g, b, a, frame.TransparentOutput);
            }
        }
    }

    static void Blend(byte[] pixels, int offset, int r, int g, int b, int a, bool transparent)
    {
        int inverse = 255 - a;
        pixels[offset] = (byte)((b * a + pixels[offset] * inverse + 127) / 255);
        pixels[offset + 1] = (byte)((g * a + pixels[offset + 1] * inverse + 127) / 255);
        pixels[offset + 2] = (byte)((r * a + pixels[offset + 2] * inverse + 127) / 255);
        if (transparent) pixels[offset + 3] = (byte)Math.Max(pixels[offset + 3], a);
        else pixels[offset + 3] = 255;
    }

    static void Sample(DqixModelTexture texture, double u, double v, bool bilinear, out int r, out int g, out int b, out int a)
    {
        int w = texture.Width, h = texture.Height;
        if (!bilinear)
        {
            int tx = (int)Math.Floor(u * w), ty = (int)Math.Floor(v * h);
            tx = Address(tx, w, texture.RepeatS, texture.MirrorS);
            ty = Address(ty, h, texture.RepeatT, texture.MirrorT);
            int i = (ty * w + tx) * 4;
            b = texture.Pixels[i]; g = texture.Pixels[i + 1]; r = texture.Pixels[i + 2]; a = texture.Pixels[i + 3];
            return;
        }
        double fx = u * w - 0.5, fy = v * h - 0.5;
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        double ax = fx - x0, ay = fy - y0;
        int x1 = x0 + 1, y1 = y0 + 1;
        x0 = Address(x0, w, texture.RepeatS, texture.MirrorS); x1 = Address(x1, w, texture.RepeatS, texture.MirrorS);
        y0 = Address(y0, h, texture.RepeatT, texture.MirrorT); y1 = Address(y1, h, texture.RepeatT, texture.MirrorT);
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

    // One wrap-mode mapping for preview and glTF export. Repeat is the master switch: when repeat
    // is off the sampler clamps even if the native mirror bit is set, which matches Address().
    public static int WrapMode(bool repeat, bool mirror)
    {
        return !repeat ? 33071 : mirror ? 33648 : 10497;
    }

    public static int Address(int value, int dimension, bool repeat, bool mirror)
    {
        if (dimension <= 0) throw new ArgumentOutOfRangeException("dimension");
        if (repeat)
        {
            int period = mirror ? checked(dimension * 2) : dimension;
            int n = value % period; if (n < 0) n += period;
            return n < dimension ? n : period - 1 - n;
        }
        if (value < 0) return 0;
        return value >= dimension ? dimension - 1 : value;
    }
}

// CPU geometry picker shared by the model preview: casts a ray from the current orbit camera
// through a normalised device coordinate and returns the nearest hit part index (or -1).
public static class DqixModelPicker
{
    public static int Pick(IList<DqixModelPart> parts, DqixModelCamera camera, double ndcX, double ndcY, double aspect, bool forceTwoSided)
    {
        Point3D point;
        return PickPoint(parts, camera, ndcX, ndcY, aspect, forceTwoSided, out point);
    }

    // Same ray cast as Pick, and also returns the world point hit, so a zoom can keep the
    // point under the cursor fixed on screen.
    public static int PickPoint(IList<DqixModelPart> parts, DqixModelCamera camera, double ndcX, double ndcY, double aspect, bool forceTwoSided, out Point3D point)
    {
        point = default(Point3D);
        if (parts == null || camera == null) return -1;
        if (aspect <= 0 || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) aspect = 1;
        Point3D eye = camera.Position;
        Vector3D forward = camera.Center - eye;
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, 1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        double tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 180.0 / 2.0);
        Vector3D direction = forward + right * (ndcX * aspect * tanHalf) + up * (ndcY * tanHalf);
        if (direction.LengthSquared < 1e-18) return -1;
        direction.Normalize();
        double near = camera.Near, best = Double.MaxValue;
        int bestPart = -1;
        for (int index = 0; index < parts.Count; index++)
        {
            DqixModelPart part = parts[index];
            if (part == null || part.HiddenByNodeVisibility || part.Indices == null || part.Positions == null) continue;
            bool twoSided = forceTwoSided || part.DoubleSided;
            for (int t = 0; t + 2 < part.Indices.Count; t += 3)
            {
                int i0 = part.Indices[t], i1 = part.Indices[t + 1], i2 = part.Indices[t + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.Positions.Count || i1 >= part.Positions.Count || i2 >= part.Positions.Count) continue;
                Point3D p0 = part.Positions[i0], p1 = part.Positions[i1], p2 = part.Positions[i2];
                Vector3D edge1 = p1 - p0, edge2 = p2 - p0;
                Vector3D normal = Vector3D.CrossProduct(edge1, edge2);
                if (!twoSided && Vector3D.DotProduct(normal, direction) >= 0) continue;
                Vector3D pvec = Vector3D.CrossProduct(direction, edge2);
                double det = Vector3D.DotProduct(edge1, pvec);
                if (Math.Abs(det) < 1e-12) continue;
                double inv = 1.0 / det;
                Vector3D tvec = eye - p0;
                double u = Vector3D.DotProduct(tvec, pvec) * inv;
                if (u < 0 || u > 1) continue;
                Vector3D qvec = Vector3D.CrossProduct(tvec, edge1);
                double v = Vector3D.DotProduct(direction, qvec) * inv;
                if (v < 0 || u + v > 1) continue;
                double distance = Vector3D.DotProduct(edge2, qvec) * inv;
                if (distance > near && distance < best) { best = distance; bestPart = index; }
            }
        }
        if (bestPart >= 0)
            point = new Point3D(eye.X + direction.X * best, eye.Y + direction.Y * best, eye.Z + direction.Z * best);
        return bestPart;
    }
}

// Applies one verified joint clip (or the rest pose) to a skinned DqixModelMesh and writes the posed
// points back into every part, in place. Matrix3D is row-vector (p' = p . M) and Append(n) mutates
// to m . n, so a joint chain is composed local-first exactly like the parser's World() helper.
// Sampling is smooth (per-joint SRT slerp) by default; the step path holds the last sample at or
// before the query time and never interpolates. Authored samples are used verbatim in both modes,
// so smooth and step agree bit-for-bit on every key.
public static class DqixModelSkin
{
    // Per-thread pose scratch buffers: playback poses every display frame, so reusing them keeps
    // posing free of per-frame array and list allocations (and their garbage-collection pauses).
    [ThreadStatic] static Matrix3D[] poseLocalBuffer, poseWorldBuffer, poseSkinBuffer;
    [ThreadStatic] static bool[] poseDoneBuffer;
    [ThreadStatic] static int[] poseChainBuffer;
    [ThreadStatic] static Point3D[] posePointBuffer;
    [ThreadStatic] static Vector3D[] poseNormalBuffer;
    static T[] PoseBuffer<T>(T[] buffer, int size)
    {
        return buffer != null && buffer.Length >= size ? buffer : new T[size];
    }

    // The only "is this mesh poseable" gate callers need. The influence table's null-ness is the
    // single signal the parser guarantees (section 2.4); the remaining skin arrays are non-null
    // whenever it is.
    public static bool Supported(DqixModelMesh mesh)
    {
        return mesh != null && mesh.InfluenceCount != null && mesh.BindPositions != null
            && mesh.JointParent != null;
    }

    static int Expand5To8(int n) { return (n << 3) | (n >> 2); }

    // Phase 3: apply material (BTA0/nsbta) UV SRT and colour animation to every part that has a matching
    // native material track, using the given frame index. Pattern (BTP0) frame keys are sampled and recorded on
    // each part (PatternTexture/PatternPalette); the frame texture is swapped in from the natively extracted
    // per-frame PNG (patKey.Path) when it exists on disk, otherwise the part keeps its base texture path.
    // Rest UV is snapshotted into SourceUV on first use so the transform is recomputed from the rest each frame.
    public static void ApplyMaterialAnimation(DqixModelMesh mesh, int frame)
    {
        ApplyMaterialAnimation(mesh, null, frame, null);
    }

    // Optional pattern texture resolver: maps a native pattern-frame texture name (from BTP0) to a converted
    // PNG path. Used only as a fallback when native extraction did not produce a per-frame PNG (patKey.Path is
    // null or missing on disk); the natively extracted PNG (patKey.Path) takes precedence when present.
    public static void ApplyMaterialAnimation(DqixModelMesh mesh, int frame, Dictionary<string, string> patternTextures)
    {
        ApplyMaterialAnimation(mesh, null, frame, patternTextures);
    }

    public static void ApplyMaterialAnimation(DqixModelMesh mesh, string clipName, int frame)
    {
        ApplyMaterialAnimation(mesh, clipName, frame, null);
    }

    public static void ApplyMaterialAnimation(DqixModelMesh mesh, string clipName, int frame, Dictionary<string, string> patternTextures)
    {
        if (mesh == null || (mesh.MaterialTracks.Count == 0 && mesh.PatternClips.Count == 0)) return;
        // Hot path (playback runs this every displayed frame): no LINQ closures, no per-frame list
        // allocations, and pattern texture hashes are cached per resolved path because extracted
        // pattern frames are immutable cache files.
        DqixModelPatternClip pclip = mesh.PatternClips.Count > 0 ? mesh.PatternClips[0] : null;
        for (int partIndex = 0; partIndex < mesh.Parts.Count; partIndex++)
        {
            DqixModelPart part = mesh.Parts[partIndex];
            if (part == null) continue;
            if (part.SourceUV.Count != part.UV.Count) { part.SourceUV.Clear(); for (int i = 0; i < part.UV.Count; i++) part.SourceUV.Add(part.UV[i]); }
            // Restore base (rest) texture/UV identity before applying this frame, so a frame without a
            // resolved pattern key (or with material animation disabled between calls) does not stay
            // stuck on a previous frame's swapped texture.
            // Restore base texture only when it is resolvable; never propagate a pending/deleted path.
            if (part.BaseTexturePath != null)
            {
                bool pending = part.BaseTexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pending || !File.Exists(part.BaseTexturePath)) part.BaseTexturePath = null;
                if (part.BaseTexturePath != null)
                {
                    part.TexturePath = part.BaseTexturePath;
                    part.TextureSHA256 = part.BaseTextureSHA256;
                }
            }
            if (part.SourceUV.Count == part.UV.Count && part.SourceUV.Count > 0) { part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]); }
            part.PatternTexture = null;
            part.PatternPalette = null;
            // Restore the loaded colour and alpha state before this frame is applied, so a colour
            // track that ends on a faded frame, or a part with no track, never keeps a stale value.
            ResetMaterialFields(part);
            // BTA0 (UV) and BMA0 (colour/alpha) have separate tracks per material and clip.
            string materialName = part.MaterialName;
            DqixModelMaterialTrack uvTrack = SelectMaterialTrack(mesh, materialName, clipName, true);
            DqixModelMaterialTrack colourTrack = SelectMaterialTrack(mesh, materialName, clipName, false);
            if (uvTrack != null) ApplyMaterialUvTrack(part, uvTrack, frame);
            if (colourTrack != null)
            {
                int f = colourTrack.Frames > 0 ? (int)(frame % colourTrack.Frames) : 0;
                // colour track: channels 0 (diffuse RGB555-ish), 3 (emission), 4 (alpha)
                int diffuse = colourTrack.Channels[0][f];
                int ambient = colourTrack.Channels[1][f];
                int specular = colourTrack.Channels[2][f];
                int emission = colourTrack.Channels[3][f];
                int alpha = colourTrack.Channels[4][f];
                part.MaterialR = Expand5To8(diffuse & 31); part.MaterialG = Expand5To8((diffuse >> 5) & 31); part.MaterialB = Expand5To8((diffuse >> 10) & 31);
                part.AmbientR = Expand5To8(ambient & 31); part.AmbientG = Expand5To8((ambient >> 5) & 31); part.AmbientB = Expand5To8((ambient >> 10) & 31);
                part.SpecularR = Expand5To8(specular & 31); part.SpecularG = Expand5To8((specular >> 5) & 31); part.SpecularB = Expand5To8((specular >> 10) & 31);
                part.EmissionR = Expand5To8(emission & 31); part.EmissionG = Expand5To8((emission >> 5) & 31); part.EmissionB = Expand5To8((emission >> 10) & 31);
                part.NativeAlpha = Math.Min(31, alpha);
                part.ApplyMaterial = true;
            }
            if (uvTrack == null && colourTrack == null)
            {
                if (part.SourceUV.Count == part.UV.Count) { part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]); }
            }

            // Pattern (BTP0) frame swap: sample the frame index, record the resolved key, and swap the part's
            // texture path when a resolver supplies a converted PNG for that native texture name.
            if (pclip != null && pclip.Frames > 0)
            {
                DqixModelPatternTrack ptrack = null;
                for (int t = 0; t < pclip.Tracks.Count; t++)
                {
                    DqixModelPatternTrack candidate = pclip.Tracks[t];
                    if (candidate != null && String.Equals(candidate.Material, materialName, StringComparison.Ordinal)) { ptrack = candidate; break; }
                }
                if (ptrack != null)
                {
                    int pf = frame % pclip.Frames; if (pf < 0) pf += pclip.Frames;
                    DqixModelPatternKey key = ptrack.Sample(pf);
                    if (key != null)
                    {
                        part.PatternTexture = key.Texture;
                        part.PatternPalette = key.Palette;
                        // Phase 3: swap to the resolved frame texture + UV when native extraction produced a PNG.
                        // Fall back to the optional resolver mapping when no natively extracted PNG is available.
                        string resolvedPath = null;
                        if (!String.IsNullOrEmpty(key.Path) && key.Path.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(key.Path)) resolvedPath = key.Path;
                        else if (patternTextures != null && !String.IsNullOrEmpty(key.Texture) && patternTextures.TryGetValue(key.Texture, out resolvedPath)
                            && !String.IsNullOrEmpty(resolvedPath) && File.Exists(resolvedPath)) { }
                        else resolvedPath = null;
                        if (resolvedPath != null)
                        {
                            part.TexturePath = resolvedPath;
                            part.TextureSHA256 = CachedMaterialTextureHash(resolvedPath);
                            if (key.UV != null && key.UV.Count == part.UV.Count) { part.UV.Clear(); for (int i = 0; i < key.UV.Count; i++) part.UV.Add(new WpfPoint(key.UV[i].X, key.UV[i].Y)); }
                        }
                    }
                }
            }
        }
    }

    public static DqixModelMaterialTrack SelectMaterialTrack(DqixModelMesh mesh, string materialName, string clipName, bool uv)
    {
        if (mesh == null || mesh.MaterialTracks == null) return null;
        for (int i = 0; i < mesh.MaterialTracks.Count; i++)
        {
            DqixModelMaterialTrack candidate = mesh.MaterialTracks[i];
            if (candidate == null || candidate.UV != uv || !String.Equals(candidate.Material, materialName, StringComparison.Ordinal)) continue;
            // Existing callers without clip identity retain their previous first-match behavior.
            if (String.IsNullOrEmpty(clipName)) return candidate;
            if (String.Equals(candidate.ClipName, clipName, StringComparison.OrdinalIgnoreCase)) return candidate;
        }
        // Keep legacy, single-animation meshes working. Once any candidate has identity, an absent
        // clip match is a real absence and must not silently borrow another clip's material values.
        return null;
    }

    [ThreadStatic] static List<System.Windows.Point> materialBaseUvBuffer;
    [ThreadStatic] static DqixTextureEvidence.Texture materialTransformScratch;
    static readonly object materialHashLock = new object();
    static readonly Dictionary<string, string> materialHashCache = new Dictionary<string, string>(StringComparer.Ordinal);

    static string CachedMaterialTextureHash(string path)
    {
        lock (materialHashLock)
        {
            string cached;
            if (materialHashCache.TryGetValue(path, out cached)) return cached;
        }
        string hash = null;
        try { hash = DqixModelResources.Hash(path, CancellationToken.None); } catch { hash = null; }
        if (hash != null)
        {
            lock (materialHashLock)
            {
                if (materialHashCache.Count > 8192) materialHashCache.Clear();
                materialHashCache[path] = hash;
            }
        }
        return hash;
    }

    static void SetTransformScratch(DqixTextureEvidence.Texture scratch, DqixModelResources.Addressing addr)
    {
        scratch.Width = addr.Width; scratch.Height = addr.Height;
        scratch.OriginalWidth = addr.Width; scratch.OriginalHeight = addr.Height;
        scratch.Params = 0;
    }

    // BTA0 texture SRT track: computes baseUv from the rest UV with the same fixed-point formulas
    // as before. The baseUv and texture scratch lists are reused per thread.
    static void ApplyMaterialUvTrack(DqixModelPart part, DqixModelMaterialTrack track, int frame)
    {
        int f = track.Frames > 0 ? (int)(frame % track.Frames) : 0;
        var addr = part.Address as DqixModelResources.Addressing;
        DqixTextureEvidence.Texture scratch = materialTransformScratch;
        if (scratch == null) scratch = materialTransformScratch = new DqixTextureEvidence.Texture();
        if (addr != null && addr.TransformResolved == false)
        {
            // Resolve lazily using the part's native dimensions as the texture dimensions (approximation).
            SetTransformScratch(scratch, addr);
            try { DqixModelResources.ResolveTextureTransform(addr, scratch); } catch { /* leave unresolved; skip transform */ }
        }
        int rot = track.Channels[2][f];
        if (addr == null || !addr.TransformResolved)
        {
            // unresolved: restore rest UV
            part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]);
            return;
        }
        addr.ScaleX = track.Channels[0][f]; addr.ScaleY = track.Channels[1][f];
        addr.TranslateX = track.Channels[3][f]; addr.TranslateY = track.Channels[4][f];
        List<System.Windows.Point> baseUv = materialBaseUvBuffer;
        if (baseUv == null) baseUv = materialBaseUvBuffer = new List<System.Windows.Point>(64);
        baseUv.Clear();
        bool resolved = addr.TransformResolved;
        if ((addr.Flags & 1) != 0)
        {
            bool baked = (addr.Flags & 14) == 12;
            try { SetTransformScratch(scratch, addr); DqixModelResources.ResolveTextureTransform(addr, scratch); resolved = addr.TransformResolved; }
            catch { resolved = false; }
            if (resolved)
            {
                // Base transform (scale/translate), ignoring rotation.
                double divisorU = baked && addr.ScaleX != 0 ? addr.ScaleX / 4096.0 : 1.0;
                double divisorV = baked && addr.ScaleY != 0 ? addr.ScaleY / 4096.0 : 1.0;
                for (int i = 0; i < part.SourceUV.Count; i++)
                {
                    System.Windows.Point p = part.SourceUV[i];
                    baseUv.Add(new System.Windows.Point(
                        p.X / divisorU * addr.UMultiplier + addr.UOffset,
                        p.Y / divisorV * addr.VMultiplier + addr.VOffset));
                }
            }
        }
        else
        {
            // Native Nitro rule: material flag bit 0 (NNS_G3D_MATFLAG_TEXMTX_USE) clear
            // skips only the static texture matrix. A BTA0 animation on that material
            // still writes its per-frame scale/translation and sets TEXMTX_SET
            // (sbc.c/nsbta.c, recorded in effect-visibility-material-animation-2026-12-24.md).
            // Same transform signs as ResolveTextureTransform, with the BTA channels as
            // fx16 values (4096 = 1.0) and no static material matrix.
            double scaleU = track.Channels[0][f] / 4096.0;
            double scaleV = track.Channels[1][f] / 4096.0;
            double translateU = track.Channels[3][f] / 4096.0;
            double translateV = track.Channels[4][f] / 4096.0;
            bool finite = !double.IsNaN(scaleU) && !double.IsInfinity(scaleU) &&
                !double.IsNaN(scaleV) && !double.IsInfinity(scaleV) &&
                !double.IsNaN(translateU) && !double.IsInfinity(translateU) &&
                !double.IsNaN(translateV) && !double.IsInfinity(translateV);
            if (finite)
            {
                addr.UMultiplier = scaleU; addr.VMultiplier = scaleV;
                addr.UOffset = -translateU * scaleU;
                addr.VOffset = 1.0 - scaleV + translateV * scaleV;
                for (int i = 0; i < part.SourceUV.Count; i++)
                {
                    System.Windows.Point p = part.SourceUV[i];
                    double u = p.X * addr.UMultiplier + addr.UOffset;
                    double v = p.Y * addr.VMultiplier + addr.VOffset;
                    if (double.IsNaN(u) || double.IsInfinity(u) || double.IsNaN(v) || double.IsInfinity(v)) { finite = false; break; }
                    baseUv.Add(new System.Windows.Point(u, v));
                }
            }
            if (!finite) baseUv.Clear();
        }
        if (!resolved || baseUv.Count != part.SourceUV.Count)
        {
            // unresolved: restore rest UV
            part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]);
            return;
        }
        if (rot == 0x10000000)
        {
            part.UV.Clear(); for (int i = 0; i < baseUv.Count; i++) part.UV.Add(baseUv[i]);
            return;
        }
        // Apply approximate 2D rotation around the texture centre.
        int sinRaw = rot & 0xFFFF; if (sinRaw >= 0x8000) sinRaw -= 0x10000;
        int cosRaw = (rot >> 16) & 0xFFFF; if (cosRaw >= 0x8000) cosRaw -= 0x10000;
        double sinV = sinRaw / 4096.0; double cosV = cosRaw / 4096.0;
        if ((double.IsNaN(sinV) || double.IsInfinity(sinV)) || (double.IsNaN(cosV) || double.IsInfinity(cosV)))
        {
            part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]);
            return;
        }
        part.UV.Clear();
        bool bad = false;
        for (int i = 0; i < baseUv.Count; i++)
        {
            System.Windows.Point pt = baseUv[i];
            double x = pt.X - 0.5; double y = pt.Y - 0.5;
            double rx = x * cosV - y * sinV;
            double ry = x * sinV + y * cosV;
            double ru = rx + 0.5; double rv = ry + 0.5;
            if (double.IsNaN(ru) || double.IsInfinity(ru) || double.IsNaN(rv) || double.IsInfinity(rv)) { bad = true; break; }
            part.UV.Add(new System.Windows.Point(ru, rv));
        }
        if (bad || part.UV.Count != part.SourceUV.Count)
        {
            part.UV.Clear(); for (int i = 0; i < part.SourceUV.Count; i++) part.UV.Add(part.SourceUV[i]);
        }
    }

    // Puts the colour, emission, specular and alpha fields back to the loaded material values.
    static void ResetMaterialFields(DqixModelPart part)
    {
        part.ApplyMaterial = false;
        part.MaterialR = part.MaterialG = part.MaterialB = 255;
        part.AmbientR = part.AmbientG = part.AmbientB = 255;
        part.EmissionR = part.EmissionG = part.EmissionB = 0;
        part.SpecularR = part.SpecularG = part.SpecularB = 0;
        if (part.BaseNativeAlpha >= 0) part.NativeAlpha = part.BaseNativeAlpha;
    }

    // Rest pose and material-animation-off call this: restores the loaded base texture identity,
    // rest UVs, pattern identity and colour/alpha state, so a pattern (BTP0) frame swap, a material
    // (BTA0) UV transform or a colour (BMA0) fade from the last played frame never stays on screen.
    public static void RestoreMaterialBase(DqixModelMesh mesh)
    {
        if (mesh == null) return;
        foreach (var part in mesh.Parts)
        {
            if (part == null) continue;
            if (part.BaseTexturePath != null)
            {
                bool pending = part.BaseTexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0;
                if (pending || !File.Exists(part.BaseTexturePath)) part.BaseTexturePath = null;
                if (part.BaseTexturePath != null)
                {
                    part.TexturePath = part.BaseTexturePath;
                    part.TextureSHA256 = part.BaseTextureSHA256;
                }
            }
            if (part.SourceUV.Count == part.UV.Count && part.SourceUV.Count > 0) { part.UV.Clear(); foreach (var p in part.SourceUV) part.UV.Add(p); }
            part.PatternTexture = null;
            part.PatternPalette = null;
            ResetMaterialFields(part);
        }
    }

    // Maximum sample count over the clip's tracks, or 0 when the clip has none.
    public static int Frames(DqixModelClip clip)
    {
        if (clip == null || clip.Tracks == null) return 0;
        int frames = 0;
        foreach (var track in clip.Tracks)
            if (track.Times.Length > frames) frames = track.Times.Length;
        return frames;
    }

    // The dialect writes one uniform source rate shared by every track, so the first track with a
    // real interval defines it. 0 means there is no measurable rate (a still pose).
    public static double SampleRate(DqixModelClip clip)
    {
        if (clip == null || clip.Tracks == null) return 0;
        foreach (var track in clip.Tracks)
            if (track.Times.Length >= 2) return 1.0 / (track.Times[1] - track.Times[0]);
        return 0;
    }

    // Smooth (interpolated) sampling is the default: the three-argument form is exactly the
    // four-argument form with smooth: true.
    // Blank-model fallback (Jay 2026-12-23): when a model's rest shape renders no pixels and the
    // model has a playable clip, the first clip's mid pose is shown instead (model 1237 has a
    // collapsed rest shape: its first frame is still collapsed, its mid pose shows pixels).
    // Returns -1 when the mesh has no clip; the rest result then stays as it is.
    public static double FirstClipFallbackTime(DqixModelMesh mesh)
    {
        if (mesh == null || mesh.Clips == null || mesh.Clips.Count == 0) return -1;
        DqixModelClip clip = mesh.Clips[0];
        int frames = Frames(clip);
        double rate = SampleRate(clip);
        double last = frames > 1 && rate > 0 ? (frames - 1) / rate : Math.Max(0, clip.Duration);
        return Math.Max(0, last * 0.5);
    }

    // Default clip contract (Jay 2026-12-27): the viewer and thumbnails select the first animation
    // clip in the list. Rest is the default only when the model has no playable clip. Returns -1
    // when there is no clip; callers then keep the rest pose.
    public static int DefaultClipIndex(DqixModelMesh mesh)
    {
        return mesh != null && mesh.Clips != null && mesh.Clips.Count > 0 ? 0 : -1;
    }

    // Thumbnail clip contract (Jay 2026-12-27): a clip whose name is exactly "stand" is the
    // thumbnail pose. The name comes from the NSBCA animation name through apicula (for example
    // data\chara_sub\s000.chr member stand.nsbca has NSBCA name "stand" and DAE clip name "stand").
    // No substring or case folding is guessed; without an exact clip the first clip stays default.
    public static int ThumbnailClipIndex(DqixModelMesh mesh)
    {
        if (mesh == null || mesh.Clips == null || mesh.Clips.Count == 0) return -1;
        for (int i = 0; i < mesh.Clips.Count; i++)
            if (mesh.Clips[i] != null && String.Equals(mesh.Clips[i].Name, "stand", StringComparison.Ordinal)) return i;
        return DefaultClipIndex(mesh);
    }

    // Clip time at a fixed fraction of its last sample time (0, 0.5, 0.8 for thumbnails).
    public static double ClipFractionTime(DqixModelMesh mesh, int clipIndex, double fraction)
    {
        if (mesh == null || mesh.Clips == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count || mesh.Clips[clipIndex] == null) return 0;
        DqixModelClip clip = mesh.Clips[clipIndex];
        int frames = Frames(clip);
        double rate = SampleRate(clip);
        double last = frames > 1 && rate > 0 ? (frames - 1) / rate : Math.Max(0, clip.Duration);
        if (double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction <= 0) return 0;
        if (fraction > 1) fraction = 1;
        return Math.Max(0, last * fraction);
    }

    // Native material/pattern frame at a fixed fraction of the track frame range.
    public static int MaterialFrameAtFraction(DqixModelMesh mesh, double fraction)
    {
        int frames = MaterialFrameCount(mesh);
        if (frames <= 1) return 0;
        if (double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction <= 0) return 0;
        if (fraction >= 1) return frames - 1;
        return Math.Max(0, Math.Min(frames - 1, (int)((frames - 1) * fraction)));
    }

    // Material/pattern frame index for a clip time: the clip's uniform source rate drives the
    // native BTA0/BMA0/BTP0 frame, clamped to the clip frame count (0 for a still or unknown rate).
    public static int ClipMaterialFrame(DqixModelClip clip, double seconds)
    {
        int frames = Frames(clip);
        double rate = SampleRate(clip);
        int frame = 0;
        if (rate > 0 && !double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds > 0)
            frame = (int)(seconds * rate);
        if (frames > 0) frame = Math.Max(0, Math.Min(frames - 1, frame));
        return frame;
    }

    // Highest frame count across native material (BTA0/BMA0) tracks and pattern (BTP0) clips;
    // 0 when the model has no material animation.
    public static int MaterialFrameCount(DqixModelMesh mesh)
    {
        if (mesh == null) return 0;
        int frames = 0;
        if (mesh.MaterialTracks != null)
            foreach (var track in mesh.MaterialTracks)
                if (track != null && track.Frames > frames) frames = track.Frames;
        if (mesh.PatternClips != null)
            foreach (var clip in mesh.PatternClips)
                if (clip != null && clip.Frames > frames) frames = clip.Frames;
        return frames;
    }

    public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds)
    {
        Pose(mesh, clipIndex, seconds, true);
    }

    public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth)
    {
        Check(Supported(mesh), "Skeletal pose is unavailable for this scene.");
        Check(!double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds >= 0, "Animation time bound.");

        Matrix3D[] skin;
        ComputeSkinMatrices(mesh, clipIndex, seconds, smooth, out skin);

        int count = mesh.BindPositions.Length;
        var posed = PoseBuffer(posePointBuffer, count); posePointBuffer = posed;
        bool hasBindNormals = mesh.SourceNormals != null && mesh.SourceNormals.Count == count;
        var posedNormals = hasBindNormals ? PoseBuffer(poseNormalBuffer, count) : null; poseNormalBuffer = posedNormals;
        for (int v = 0; v < count; v++)
        {
            Point3D bind = mesh.BindPositions[v];
            int influences = mesh.InfluenceCount[v];
            int offset = v * 5;
            double x = 0, y = 0, z = 0;
            Vector3D normalAccum = new Vector3D();
            for (int i = 0; i < influences; i++)
            {
                double weight = mesh.InfluenceWeight[offset + i];
                int joint = mesh.InfluenceJoint[offset + i];
                Point3D p = skin[joint].Transform(bind);
                x += weight * p.X;
                y += weight * p.Y;
                z += weight * p.Z;
                if (hasBindNormals)
                {
                    Vector3D n = skin[joint].Transform(mesh.SourceNormals[v]);
                    normalAccum.X += weight * n.X; normalAccum.Y += weight * n.Y; normalAccum.Z += weight * n.Z;
                }
            }
            var point = new Point3D(x, y, z);
            if (!mesh.InstanceWorld.IsIdentity) point = mesh.InstanceWorld.Transform(point);
            Check(IsFinite(point.X) && IsFinite(point.Y) && IsFinite(point.Z), "Posed geometry exceeds finite coordinate bounds.");
            posed[v] = point;
            if (hasBindNormals)
            {
                var normal = new Vector3D(normalAccum.X, normalAccum.Y, normalAccum.Z);
                if (!mesh.InstanceWorld.IsIdentity) normal = mesh.InstanceWorld.Transform(normal);
                posedNormals[v] = normal;
            }
        }

        // Every part shares vertex count and ordering; write the posed points into all of them.
        foreach (var part in mesh.Parts)
        {
            if (part == null) continue;
            Check(part.Positions != null && part.Positions.Count == count, "Posed mesh vertex count mismatch.");
            for (int v = 0; v < count; v++) part.Positions[v] = posed[v];
            if (posedNormals != null && part.Normals != null && part.Normals.Count == count)
                for (int v = 0; v < count; v++) part.Normals[v] = posedNormals[v];
        }
    }

    // World and skin matrices for a clip time, shared by CPU posing and the GPU pose upload.
    static void ComputeJointWorldMatrices(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth, out Matrix3D[] world)
    {
        Check(Supported(mesh), "Skeletal pose is unavailable for this scene.");
        Check(!double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds >= 0, "Animation time bound.");
        int joints = mesh.JointParent.Length;
        var local = PoseBuffer(poseLocalBuffer, joints); poseLocalBuffer = local;
        // Rest is the base pose; a sampled track overrides its joint. Bodies without a track
        // stay at rest, which is the only verified value available for them.
        for (int j = 0; j < joints; j++) local[j] = mesh.JointRestLocal[j];
        if (clipIndex != -1)
        {
            Check(clipIndex >= 0 && clipIndex < mesh.Clips.Count, "Animation clip ordinal bound.");
            var tracks = mesh.Clips[clipIndex].Tracks;
            for (int t = 0; t < tracks.Count; t++)
            {
                var track = tracks[t];
                local[track.Joint] = smooth ? SampleSmooth(track, seconds) : SampleStep(track, seconds);
            }
        }
        // World matrices, parent before child (iterative, no recursion): each joint's parent is a
        // strict tree ancestor, so ordinal order is not safe.
        world = PoseBuffer(poseWorldBuffer, joints); poseWorldBuffer = world;
        var done = PoseBuffer(poseDoneBuffer, joints); poseDoneBuffer = done;
        Array.Clear(done, 0, joints);
        var chain = PoseBuffer(poseChainBuffer, joints); poseChainBuffer = chain;
        for (int j = 0; j < joints; j++)
        {
            if (done[j]) continue;
            int chainCount = 0;
            int n = j;
            while (!done[n])
            {
                chain[chainCount++] = n;
                int parent = mesh.JointParent[n];
                if (parent < 0) break;
                n = parent;
            }
            for (int c = chainCount - 1; c >= 0; c--)
            {
                int index = chain[c];
                var w = local[index];
                w.Append(mesh.JointParent[index] >= 0 ? world[mesh.JointParent[index]] : mesh.JointStaticAbove[index]);
                world[index] = w;
                done[index] = true;
            }
        }
    }

    /// <summary>Returns the stored local joint matrix sampled at the same time as the renderer pose.</summary>
    public static Matrix3D JointLocalMatrix(DqixModelMesh mesh, int joint, int clipIndex, double seconds, bool smooth)
    {
        Check(Supported(mesh), "Skeletal pose is unavailable for this scene.");
        Check(joint >= 0 && joint < mesh.JointParent.Length, "Joint ordinal bound.");
        Check(mesh.JointRestLocal != null && joint < mesh.JointRestLocal.Length, "Joint rest-local matrix unavailable.");
        Check(!double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds >= 0, "Animation time bound.");
        Matrix3D local = mesh.JointRestLocal[joint];
        if (clipIndex < 0) return local;
        Check(clipIndex < mesh.Clips.Count, "Animation clip ordinal bound.");
        var tracks = mesh.Clips[clipIndex].Tracks;
        for (int i = 0; i < tracks.Count; i++)
            if (tracks[i].Joint == joint)
                return smooth ? SampleSmooth(tracks[i], seconds) : SampleStep(tracks[i], seconds);
        return local;
    }

    static void ComputeSkinMatrices(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth, out Matrix3D[] skin)
    {
        Matrix3D[] world;
        ComputeJointWorldMatrices(mesh, clipIndex, seconds, smooth, out world);
        int joints = mesh.JointParent.Length;
        skin = PoseBuffer(poseSkinBuffer, joints); poseSkinBuffer = skin;
        for (int j = 0; j < joints; j++)
        {
            skin[j] = mesh.JointInverseBind[j];
            skin[j].Append(world[j]);
        }
    }

    /// <summary>Returns exact joint origins in model-instance world space for the requested pose.</summary>
    public static Point3D[] JointWorldPositions(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth)
    {
        Check(Supported(mesh), "Skeletal pose is unavailable for this scene.");
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        if (clipIndex >= 0 && (mesh.Clips == null || clipIndex >= mesh.Clips.Count)) clipIndex = -1;
        Matrix3D[] world;
        ComputeJointWorldMatrices(mesh, clipIndex, seconds, smooth, out world);
        // Pose buffers are thread-static and intentionally retain their capacity across models.
        // Their length can therefore exceed this mesh's joint count after a larger model was
        // visited on the same thread. Expose only this mesh's joints; the spare buffer tail is stale.
        int jointCount = mesh.JointParent.Length;
        var points = new Point3D[jointCount];
        for (int joint = 0; joint < jointCount; joint++)
        {
            Point3D point = world[joint].Transform(new Point3D(0, 0, 0));
            if (!mesh.InstanceWorld.IsIdentity) point = mesh.InstanceWorld.Transform(point);
            Check(IsFinite(point.X) && IsFinite(point.Y) && IsFinite(point.Z), "Joint world position exceeds finite coordinate bounds.");
            points[joint] = point;
        }
        return points;
    }
    // Writes the per-joint skin matrices as row-major floats (16 per joint, row-vector convention
    // with the translation in the fourth row). Returns false when the mesh has no usable skin.
    // Used by the GPU viewport upload and by the benchmark pose export.
    public static bool SkinMatricesToFloats(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth, float[] destination)
    {
        if (!Supported(mesh)) return false;
        int joints = mesh.JointParent.Length;
        if (joints <= 0 || destination == null || destination.Length < joints * 16) return false;
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        if (clipIndex >= 0 && (mesh.Clips == null || clipIndex >= mesh.Clips.Count)) clipIndex = -1;
        Matrix3D[] skin;
        ComputeSkinMatrices(mesh, clipIndex, seconds, smooth, out skin);
        for (int j = 0; j < joints; j++)
        {
            Matrix3D m = skin[j];
            // Same order as Pose: skin first, then the mesh instance world.
            if (!mesh.InstanceWorld.IsIdentity) m.Append(mesh.InstanceWorld);
            int o = j * 16;
            destination[o] = (float)m.M11; destination[o + 1] = (float)m.M12; destination[o + 2] = (float)m.M13; destination[o + 3] = 0f;
            destination[o + 4] = (float)m.M21; destination[o + 5] = (float)m.M22; destination[o + 6] = (float)m.M23; destination[o + 7] = 0f;
            destination[o + 8] = (float)m.M31; destination[o + 9] = (float)m.M32; destination[o + 10] = (float)m.M33; destination[o + 11] = 0f;
            destination[o + 12] = (float)m.OffsetX; destination[o + 13] = (float)m.OffsetY; destination[o + 14] = (float)m.OffsetZ; destination[o + 15] = 1f;
        }
        return true;
    }
    // True when every frame of this track can be decomposed, i.e. the track is safe to interpolate.
    public static bool Smooth(DqixModelJointTrack track)
    {
        if (track == null || track.Frames == null) return false;
        foreach (var frame in track.Frames)
        {
            double sx, sy, sz; Vector3D translation; Matrix3D rotation;
            if (!Decompose(frame, out sx, out sy, out sz, out translation, out rotation)) return false;
        }
        return true;
    }

    // Step sampling: the last index with Times[k] <= seconds, clamped to the final sample.
    static Matrix3D SampleStep(DqixModelJointTrack track, double seconds)
    {
        int k = 0;
        var times = track.Times;
        for (int i = 0; i < times.Length; i++)
        {
            if (times[i] > seconds) break;
            k = i;
        }
        return track.Frames[k];
    }

    // Smooth sampling: interpolate the two neighbouring frames per joint. At an authored sample the
    // stored frame is returned verbatim (no reconstruct round-trip), and a joint whose neighbours
    // cannot be decomposed falls back to step for that joint only.
    static Matrix3D SampleSmooth(DqixModelJointTrack track, double seconds)
    {
        var times = track.Times;
        int k = 0;
        for (int i = 0; i < times.Length; i++)
        {
            if (times[i] > seconds) break;
            k = i;
        }
        if (k >= times.Length - 1 || seconds == times[k]) return track.Frames[k];
        double sx0, sy0, sz0, sx1, sy1, sz1;
        Vector3D t0, t1;
        Matrix3D r0, r1;
        if (!Decompose(track.Frames[k], out sx0, out sy0, out sz0, out t0, out r0) ||
            !Decompose(track.Frames[k + 1], out sx1, out sy1, out sz1, out t1, out r1))
            return track.Frames[k];
        double u = (seconds - times[k]) / (times[k + 1] - times[k]);
        double sx = sx0 + (sx1 - sx0) * u, sy = sy0 + (sy1 - sy0) * u, sz = sz0 + (sz1 - sz0) * u;
        double tx = t0.X + (t1.X - t0.X) * u, ty = t0.Y + (t1.Y - t0.Y) * u, tz = t0.Z + (t1.Z - t0.Z) * u;
        Matrix3D rotation = Slerp(r0, r1, u);
        // Rebuild the row-scaled local A' = diag(s') . R' and restore the interpolated offsets.
        var lower = track.Frames[k];
        return new Matrix3D(
            sx * rotation.M11, sx * rotation.M12, sx * rotation.M13, lower.M14,
            sy * rotation.M21, sy * rotation.M22, sy * rotation.M23, lower.M24,
            sz * rotation.M31, sz * rotation.M32, sz * rotation.M33, lower.M34,
            tx, ty, tz, lower.M44);
    }

    // Public single-pair form of the smooth sampler for callers that already hold two local
    // matrices (the player viewer's rigid head/weapon attachment bones). It uses the same
    // row-scaled decomposition and shortest-arc rotation slerp as SampleSmooth above.
    public static Matrix3D InterpolateSmooth(Matrix3D first, Matrix3D second, double amount)
    {
        double sx0, sy0, sz0, sx1, sy1, sz1;
        Vector3D t0, t1;
        Matrix3D r0, r1;
        if (!Decompose(first, out sx0, out sy0, out sz0, out t0, out r0) ||
            !Decompose(second, out sx1, out sy1, out sz1, out t1, out r1)) return first;
        double u = amount;
        if (u < 0) u = 0;
        if (u > 1) u = 1;
        double sx = sx0 + (sx1 - sx0) * u, sy = sy0 + (sy1 - sy0) * u, sz = sz0 + (sz1 - sz0) * u;
        double tx = t0.X + (t1.X - t0.X) * u, ty = t0.Y + (t1.Y - t0.Y) * u, tz = t0.Z + (t1.Z - t0.Z) * u;
        Matrix3D rotation = Slerp(r0, r1, u);
        return new Matrix3D(
            sx * rotation.M11, sx * rotation.M12, sx * rotation.M13, first.M14,
            sy * rotation.M21, sy * rotation.M22, sy * rotation.M23, first.M24,
            sz * rotation.M31, sz * rotation.M32, sz * rotation.M33, first.M34,
            tx, ty, tz, first.M44);
    }

    // The reference dialect's local is row-scaled: the upper-left 3x3 is diag(s) . R, so each row is
    // one per-axis scale times a rotation row. Measured over all 1926 joint frames of the reference
    // DAE: row-scaled orthogonality residual 2.6e-4 (det in [0.99999997, 1.0]) versus 1.3e-1 for the
    // column reading. Non-decomposable means a row norm <= 1e-12, a non-positive determinant (mirror),
    // or a non-finite component.
    static bool Decompose(Matrix3D frame, out double sx, out double sy, out double sz,
        out Vector3D translation, out Matrix3D rotation)
    {
        sx = 0; sy = 0; sz = 0;
        translation = new Vector3D();
        rotation = Matrix3D.Identity;
        double[] components = { frame.M11, frame.M12, frame.M13, frame.M21, frame.M22, frame.M23,
            frame.M31, frame.M32, frame.M33, frame.OffsetX, frame.OffsetY, frame.OffsetZ };
        for (int i = 0; i < components.Length; i++) if (!IsFinite(components[i])) return false;
        sx = Math.Sqrt(frame.M11 * frame.M11 + frame.M12 * frame.M12 + frame.M13 * frame.M13);
        sy = Math.Sqrt(frame.M21 * frame.M21 + frame.M22 * frame.M22 + frame.M23 * frame.M23);
        sz = Math.Sqrt(frame.M31 * frame.M31 + frame.M32 * frame.M32 + frame.M33 * frame.M33);
        if (!(sx > 1e-12) || !(sy > 1e-12) || !(sz > 1e-12)) return false;
        double determinant = frame.M11 * (frame.M22 * frame.M33 - frame.M23 * frame.M32)
            - frame.M12 * (frame.M21 * frame.M33 - frame.M23 * frame.M31)
            + frame.M13 * (frame.M21 * frame.M32 - frame.M22 * frame.M31);
        if (!IsFinite(determinant) || determinant < 0) return false;
        translation = new Vector3D(frame.OffsetX, frame.OffsetY, frame.OffsetZ);
        rotation = new Matrix3D(
            frame.M11 / sx, frame.M12 / sx, frame.M13 / sx, 0,
            frame.M21 / sy, frame.M22 / sy, frame.M23 / sy, 0,
            frame.M31 / sz, frame.M32 / sz, frame.M33 / sz, 0,
            0, 0, 0, 1);
        return true;
    }

    // Shortest-arc slerp of two rotations, via the standard matrix <-> quaternion trace branch.
    static Matrix3D Slerp(Matrix3D a, Matrix3D b, double u)
    {
        double ax, ay, az, aw, bx, by, bz, bw;
        ToQuaternion(a, out ax, out ay, out az, out aw);
        ToQuaternion(b, out bx, out by, out bz, out bw);
        double dot = ax * bx + ay * by + az * bz + aw * bw;
        if (dot < 0) { bx = -bx; by = -by; bz = -bz; bw = -bw; dot = -dot; }
        if (dot > 1) dot = 1;
        double cx, cy, cz, cw;
        if (dot > 0.9995)
        {
            // Nearly identical: a normalized lerp is numerically safer than dividing by sin(theta0).
            cx = ax + (bx - ax) * u; cy = ay + (by - ay) * u;
            cz = az + (bz - az) * u; cw = aw + (bw - aw) * u;
            double length = Math.Sqrt(cx * cx + cy * cy + cz * cz + cw * cw);
            if (!(length > 0)) return a;
            cx /= length; cy /= length; cz /= length; cw /= length;
        }
        else
        {
            double theta0 = Math.Acos(dot);
            double theta = theta0 * u;
            double sinTheta = Math.Sin(theta), sinTheta0 = Math.Sin(theta0);
            double scale0 = Math.Cos(theta) - dot * sinTheta / sinTheta0;
            double scale1 = sinTheta / sinTheta0;
            cx = ax * scale0 + bx * scale1; cy = ay * scale0 + by * scale1;
            cz = az * scale0 + bz * scale1; cw = aw * scale0 + bw * scale1;
        }
        return FromQuaternion(cx, cy, cz, cw);
    }

    // Exact inverse of FromQuaternion for this file's matrix layout. The parser transposes the DAE
    // matrix (DqixModelGeometry), so a joint's stored 3x3 is the transpose of the textbook
    // column-vector rotation form. The vector part must therefore be read with the opposite sign to
    // the column-vector formula: reading it with those signs returns the conjugate, which makes
    // FromQuaternion(ToQuaternion(R)) == R^T and Slerp transpose its own inputs (measured endpoint
    // error 0.5176 before this sign correction; 0 after).
    static void ToQuaternion(Matrix3D m, out double x, out double y, out double z, out double w)
    {
        double trace = m.M11 + m.M22 + m.M33;
        if (trace > 0)
        {
            double s = Math.Sqrt(trace + 1.0) * 2.0;
            w = 0.25 * s; x = (m.M32 - m.M23) / s; y = (m.M13 - m.M31) / s; z = (m.M21 - m.M12) / s;
        }
        else if (m.M11 > m.M22 && m.M11 > m.M33)
        {
            double s = Math.Sqrt(1.0 + m.M11 - m.M22 - m.M33) * 2.0;
            w = (m.M32 - m.M23) / s; x = 0.25 * s; y = (m.M12 + m.M21) / s; z = (m.M13 + m.M31) / s;
        }
        else if (m.M22 > m.M33)
        {
            double s = Math.Sqrt(1.0 + m.M22 - m.M11 - m.M33) * 2.0;
            w = (m.M13 - m.M31) / s; x = (m.M12 + m.M21) / s; y = 0.25 * s; z = (m.M23 + m.M32) / s;
        }
        else
        {
            double s = Math.Sqrt(1.0 + m.M33 - m.M11 - m.M22) * 2.0;
            w = (m.M21 - m.M12) / s; x = (m.M13 + m.M31) / s; y = (m.M23 + m.M32) / s; z = 0.25 * s;
        }
    }

    static Matrix3D FromQuaternion(double x, double y, double z, double w)
    {
        double xx = x * x, yy = y * y, zz = z * z;
        double xy = x * y, xz = x * z, yz = y * z;
        double wx = w * x, wy = w * y, wz = w * z;
        return new Matrix3D(
            1 - 2 * (yy + zz), 2 * (xy - wz), 2 * (xz + wy), 0,
            2 * (xy + wz), 1 - 2 * (xx + zz), 2 * (yz - wx), 0,
            2 * (xz - wy), 2 * (yz + wx), 1 - 2 * (xx + yy), 0,
            0, 0, 0, 1);
    }

    static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static void Check(bool condition, string error) { if (!condition) throw new InvalidDataException(error); }
}

// One textured frame of a model with its material animation applied, through the same two calls the
// preview panel makes: DqixModelSkin.ApplyMaterialAnimation, then DqixModelRasterizer.Render. The
// texture for a part is the native one, or the pattern texture the frame names when the caller supplies
// it. Nothing writes texel bytes: a pattern frame swaps which verified image is sampled.
public static class DqixModelMaterialCapture
{
    public static DqixModelFrame Render(DqixModelMesh mesh, int frame, Func<string, DqixModelTexture> resolve,
        int width, int height, out int submitted)
    {
        submitted = 0;
        if (mesh == null || mesh.Parts.Count == 0) return null;
        DqixModelSkin.ApplyMaterialAnimation(mesh, Math.Max(0, frame));
        DqixModelCamera camera = new DqixModelCamera();
        DqixModelCameraBounds.Fit(mesh, out camera.Center, out camera.Radius);
        camera.Reset((double)width / Math.Max(1, height));
        Func<DqixModelPart, DqixModelTexture> textures = delegate (DqixModelPart part)
        {
            if (resolve == null) return null;
            DqixModelTexture texture = null;
            if (!String.IsNullOrEmpty(part.PatternTexture)) texture = resolve(part.PatternTexture);
            if (texture == null && !String.IsNullOrEmpty(part.TexturePath)) texture = resolve(part.TexturePath);
            return texture;
        };
        DqixModelFrame target = new DqixModelFrame(width, height);
        // Same face rule as the model preview and player preview: single-sided parts cull back
        // faces, double-sided parts draw both faces; a blank model falls back to two-sided.
        DqixModelRasterOptions options = new DqixModelRasterOptions { TwoSided = false, HonorDoubleSided = true, FallbackTwoSidedWhenBlank = true };
        submitted = DqixModelRasterizer.Render(target, camera, mesh.Parts, textures, options, CancellationToken.None);
        return target;
    }

    // The texture names a frame resolves, so a caller can report what each picture carries.
    public static List<string> FrameTextures(DqixModelMesh mesh, int frame)
    {
        var names = new List<string>();
        if (mesh == null) return names;
        DqixModelSkin.ApplyMaterialAnimation(mesh, Math.Max(0, frame));
        foreach (DqixModelPart part in mesh.Parts)
        {
            string name = String.IsNullOrEmpty(part.PatternTexture) ? null : part.PatternTexture;
            if (name != null && !names.Contains(name)) names.Add(name);
        }
        return names;
    }
}
