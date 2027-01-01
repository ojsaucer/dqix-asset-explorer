using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media.Media3D;

public sealed class DqixPlayerPreviewRenderPart
{
    public string PartId = "";
    public DqixModelMesh Mesh;
    public DqixPlayerPreviewPartBinding Binding;
}

// Rest-pose adapter over the existing software rasterizer. It composes only
// caller-supplied, already-validated model results. It does not decode files,
// infer skeletons, or attach ambiguous equipment automatically.
public static class DqixPlayerPreviewRenderAdapter
{
    public static Bitmap RenderRestPose(IList<DqixPlayerPreviewRenderPart> inputs, DqixPlayerPreviewCamera sessionCamera, int width, int height, CancellationToken token)
    {
        return RenderRestPose(inputs, sessionCamera, width, height, 28, 32, 42, token);
    }

    // Same rest-pose render with an explicit solid background colour. Stage 0 uses a plain
    // blank background; the default overload keeps the existing diagnostic background.
    public static Bitmap RenderRestPose(IList<DqixPlayerPreviewRenderPart> inputs, DqixPlayerPreviewCamera sessionCamera, int width, int height, int backgroundR, int backgroundG, int backgroundB, CancellationToken token)
    {
        if (inputs == null) throw new ArgumentNullException("inputs");
        if (backgroundR < 0 || backgroundR > 255 || backgroundG < 0 || backgroundG > 255 || backgroundB < 0 || backgroundB > 255)
            throw new ArgumentOutOfRangeException("background", "Background colour channels must be in 0..255.");
        if (inputs.Count == 0) throw new InvalidOperationException("No accepted player parts are available.");
        List<DqixModelPart> parts = new List<DqixModelPart>();
        Rect3D bounds = Rect3D.Empty;
        foreach (DqixPlayerPreviewRenderPart input in inputs)
        {
            token.ThrowIfCancellationRequested();
            if (input == null || input.Mesh == null) throw new InvalidOperationException("Player part has no parsed model mesh.");
            DqixPlayerPreviewPartBinding binding = input.Binding ?? new DqixPlayerPreviewPartBinding();
            foreach (DqixModelPart source in input.Mesh.Parts)
            {
                DqixModelPart copy = CloneTransformed(source, binding);
                parts.Add(copy);
                foreach (System.Numerics.Vector3 point in copy.Positions) bounds.Union(DqixModelWindowsGeometry.ToPoint3D(point));
            }
        }
        if (parts.Count == 0 || bounds.IsEmpty) throw new InvalidOperationException("Accepted player parts contain no geometry.");
        DqixModelCamera camera = new DqixModelCamera();
        System.Numerics.Vector3 fittedCenter;
        DqixModelCameraBounds.Fit(parts, out fittedCenter, out camera.Radius);
        camera.Center = fittedCenter;
        // Player-preview camera distance is a normalized viewer factor, matching
        // the model preview's multiplicative zoom controls. Convert it to the
        // current model radius before applying the bounded world-space clamp.
        if (sessionCamera != null) { camera.Yaw = sessionCamera.Yaw; camera.Pitch = sessionCamera.Pitch; }
        camera.Fit(width / (double)Math.Max(1, height));
        double distanceFactor = sessionCamera == null ? 1.0 : Math.Max(0.02, Math.Min(20.0, sessionCamera.Distance));
        camera.Distance = DqixModelCamera.ClampDistance(camera.Distance * distanceFactor, camera.Radius);
        if (sessionCamera != null && (sessionCamera.PanX != 0 || sessionCamera.PanY != 0))
        {
            Vector3D forward = DqixModelWindowsGeometry.ToPoint3D(camera.Center) - DqixModelWindowsGeometry.ToPoint3D(camera.Position);
            if (forward.LengthSquared > 1e-18)
            {
                forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
                if (right.LengthSquared > 1e-18)
                {
                    right.Normalize();
                    Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
                    double panScale = camera.Radius * distanceFactor;
                    Point3D center = DqixModelWindowsGeometry.ToPoint3D(camera.Center);
                    camera.Center = DqixModelWindowsGeometry.ToVector3(new Point3D(
                        center.X + right.X * sessionCamera.PanX * panScale + up.X * sessionCamera.PanY * panScale,
                        center.Y + right.Y * sessionCamera.PanX * panScale + up.Y * sessionCamera.PanY * panScale,
                        center.Z + right.Z * sessionCamera.PanX * panScale + up.Z * sessionCamera.PanY * panScale));
                }
            }
        }
        DqixModelFrame frame = new DqixModelFrame(width, height, backgroundR, backgroundG, backgroundB);
        // Same face rule as the model preview: single-sided parts cull back faces, double-sided
        // parts draw both faces.
        DqixModelRasterOptions options = new DqixModelRasterOptions
        {
            Sampling = DqixModelSampling.Nearest,
            Supersample = 1,
            TwoSided = false,
            HonorDoubleSided = true,
            FallbackTwoSidedWhenBlank = true,
            BackgroundR = backgroundR,
            BackgroundG = backgroundG,
            BackgroundB = backgroundB
        };
        DqixModelRasterizer.Render(frame, camera, parts, delegate(DqixModelPart part)
        {
            if (String.IsNullOrEmpty(part.TexturePath)) return null;
            try { DqixModelTexture texture = DqixModelWindowsGeometry.LoadTexture(part.TexturePath); DqixModelWindowsGeometry.ApplyAddressing(texture, part); return texture; } catch (Exception) { return null; }
        }, options, token);
        return DqixModelWindowsGeometry.ToBitmap(frame);
    }

    private static DqixModelPart CloneTransformed(DqixModelPart source, DqixPlayerPreviewPartBinding binding)
    {
        DqixModelPart copy = new DqixModelPart
        {
            MaterialIndex = source.MaterialIndex,
            ModelIndex = source.ModelIndex,
            ModelName = source.ModelName,
            MaterialName = source.MaterialName,
            TexturePath = source.TexturePath,
            TextureSHA256 = source.TextureSHA256,
            AssetId = source.AssetId,
            Disposition = source.Disposition,
            Reason = source.Reason,
            HasAlpha = source.HasAlpha,
            HasFlatColor = source.HasFlatColor,
            FlatR = source.FlatR,
            FlatG = source.FlatG,
            FlatB = source.FlatB,
            DoubleSided = source.DoubleSided,
            NativeAlpha = source.NativeAlpha,
            TextureRepeatS = source.TextureRepeatS,
            TextureRepeatT = source.TextureRepeatT,
            TextureMirrorS = source.TextureMirrorS,
            TextureMirrorT = source.TextureMirrorT
        };
        double sx = binding.ScaleX == 0 ? 1 : binding.ScaleX;
        double sy = binding.ScaleY == 0 ? 1 : binding.ScaleY;
        double sz = binding.ScaleZ == 0 ? 1 : binding.ScaleZ;
        foreach (System.Numerics.Vector3 p in source.Positions) copy.Positions.Add(new System.Numerics.Vector3((float)(p.X * sx + binding.OffsetX), (float)(p.Y * sy + binding.OffsetY), (float)(p.Z * sz + binding.OffsetZ)));
        copy.UV.AddRange(source.UV);
        copy.Indices.AddRange(source.Indices);
        copy.Normals.AddRange(source.Normals);
        copy.SourceUV.AddRange(source.SourceUV);
        return copy;
    }
}
