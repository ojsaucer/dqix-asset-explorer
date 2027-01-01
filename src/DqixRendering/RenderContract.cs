// Platform-independent rendering contract for DQIX Asset Explorer (Agent 2, 2026-12-29).
//
// This assembly has no Windows, WinForms, WPF, System.Drawing or OpenGL dependency. It is the
// data contract that the GPU renderer, the software fallback and any future viewport share.
// The companion doc is docs/workbench/rendering-contract-2026-12-29.md.
// Coordinates: right-handed, +Y up, model space from the existing decoded DqixModelMesh.
// Matrices: System.Numerics.Matrix4x4 row-vector convention (v * M). GPU backends transpose on upload.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Dqix.Rendering
{
    public enum RenderAlphaMode
    {
        Opaque = 0,
        Mask = 1,
        Blend = 2,
        Hidden = 3
    }

    public enum RenderBackendKind
    {
        Auto = 0,
        OpenGL = 1,
        Software = 2
    }

    public enum RenderProjectionMode
    {
        Perspective = 0,
        Orthographic = 1
    }

    // One triangle-list vertex. Position, normal and colour are model space; Uv is native texture
    // space (0..1, V down like the DS and the existing software rasterizer).
    public struct RenderVertex
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 Uv;
        public Vector4 Color;
    }

    // One drawable surface with a single material. Geometry is static; animation changes a pose
    // (skeleton) or material state instead of rebuilding these arrays.
    public sealed class RenderPart
    {
        public string Name = "";
        public int Material = -1;
        public bool DoubleSided;
        public bool Visible = true;
        // Native polygon alpha (0..1, 1 = opaque).
        public float NativeOpacity = 1f;
        // Triangle list indices into Vertices.
        public int[] Indices = Array.Empty<int>();
        public RenderVertex[] Vertices = Array.Empty<RenderVertex>();
        // Optional 4-influence skin: per-vertex joint indices and weights. Empty when static.
        public int[] SkinJointIndices = Array.Empty<int>();
        public float[] SkinWeights = Array.Empty<float>();
        public string ModelName = "";
        // Slice 3 optional native identity (Agent 1 contract gaps). A render part can group
        // several native SBC draws; the arrays keep every draw's ordinal and shape/node index in
        // native render-script order. The scalar fields hold the value when exactly one draw maps
        // to this part, otherwise -1. Defaults mean "not provided".
        public int NativeDrawOrdinal = -1;
        public int NativeShapeIndex = -1;
        public int NativeNodeIndex = -1;
        public int NativeMaterialIndex = -1;
        public int[] NativeDrawOrdinals = Array.Empty<int>();
        public int[] NativeShapeIndices = Array.Empty<int>();
        public int[] NativeNodeIndices = Array.Empty<int>();
    }

    public sealed class RenderMaterial
    {
        public string Name = "";
        public string SourceMaterialName = "";
        // Index into RenderScene.Textures, or -1 for a flat colour or missing-texture material.
        public int Texture = -1;
        // Linear RGBA colour. For flat colour materials this is the diffuse colour. Alpha is opacity.
        public Vector4 DiffuseColor = new Vector4(1f, 1f, 1f, 1f);
        public Vector3 Emissive = Vector3.Zero;
        public bool DoubleSided;
        public RenderAlphaMode AlphaMode = RenderAlphaMode.Opaque;
        public float AlphaCutoff = 0.5f;
        // Texture coordinate transform (BTA0 UV SRT plus the static transform), applied in the shader.
        public float UvScaleX = 1f, UvScaleY = 1f;
        public float UvRotation;
        public float UvTranslateX, UvTranslateY;
        public string Disposition = "textured";
        // Slice 3: evaluated native material state (BMA0 colour/alpha tracks plus static material
        // properties). The software rasterizer applies these with integer math; GPU backends match it.
        public bool ApplyMaterial;
        public int MaterialR = 255, MaterialG = 255, MaterialB = 255;
        public bool ApplyAmbient;
        public int AmbientR = 255, AmbientG = 255, AmbientB = 255;
        public int EmissionR, EmissionG, EmissionB;
        public int SpecularR, SpecularG, SpecularB;
        // Native 5-bit polygon alpha and the intrinsic alpha class (without NativeAlpha scaling),
        // used to disable native opacity in the blank-model fallback. ApplyNativeOpacity is true
        // when NativeAlpha 1..30 scales texel alpha with real alpha evidence.
        public int NativeAlpha = 31;
        public bool ApplyNativeOpacity;
        public RenderAlphaMode IntrinsicAlphaMode = RenderAlphaMode.Opaque;
        // Slice 3 optional native raw material words (Agent 1 contract gaps): full lighting and
        // polygon-mode state plus palette binding. Zero/empty means not provided. The bits are
        // carried unchanged; interpreting them is left to fidelity checks and future shaders.
        public uint DiffuseAmbient;
        public uint SpecularEmission;
        public uint PolygonAttr;
        public uint TextureParameters;
        public uint TextureMask;
        public string PaletteName = "";
        public int PaletteBase;
    }

    // Straight-alpha RGBA8888 texels, top row first. Pixels is read-only after upload.
    public sealed class RenderTexture
    {
        public string Name = "";
        public int Width;
        public int Height;
        public byte[] PixelsRgba = Array.Empty<byte>();
        public bool RepeatS, RepeatT, MirrorS, MirrorT;
        public string Sha256 = "";
        // Slice 3 optional native texture data (Agent 1 contract gaps): source format, raw
        // TEXIMAGE_PARAMS, native dimensions before sampling, palette binding and provenance.
        // Defaults (Format -1, PaletteIndex -1, empty strings) mean "not provided".
        public int Format = -1;
        public uint Parameters;
        public int OriginalWidth;
        public int OriginalHeight;
        public int PaletteIndex = -1;
        public int PaletteCount;
        public string Bank = "";
        public string Provenance = "";
    }

    // One decoded animation clip. Pose data is supplied separately as a RenderPose so playback
    // never re-decodes the clip. Frames is the clip's native frame count (0 if unknown).
    public sealed class RenderAnimationClip
    {
        public string Name = "";
        public double DurationSeconds;
        public int Frames;
        public string Kind = "skeletal";
    }

    // Joint names and hierarchy are fixed scene data. LocalPose is the per-frame animated state.
    public sealed class RenderSkeleton
    {
        public string[] JointNames = Array.Empty<string>();
        public int[] Parent = Array.Empty<int>();
        public Matrix4x4[] InverseBind = Array.Empty<Matrix4x4>();
        public Matrix4x4[] RestLocal = Array.Empty<Matrix4x4>();
    }

    public sealed class RenderPose
    {
        public string ClipName = "";
        public double TimeSeconds;
        public int Frame;
        public Matrix4x4[] SkinMatrices = Array.Empty<Matrix4x4>();
    }

    // Camera in world space. Right-handed, Y up. FieldOfViewYDegrees is vertical FOV.
    public sealed class RenderCamera
    {
        public Vector3 Position;
        public Vector3 Target;
        public Vector3 Up = Vector3.UnitY;
        public float FieldOfViewYDegrees = 45f;
        public float Near = 0.01f;
        public float Far = 100f;
        public float Aspect = 4f / 3f;
        public RenderProjectionMode ProjectionMode = RenderProjectionMode.Perspective;
        // Vertical world-space span for orthographic projection. Ignored in perspective mode.
        public float OrthographicSize = 4f;

        // Same orbit parameterisation as the existing DqixModelCamera.
        public static RenderCamera FromOrbit(Vector3 center, float radius, float distance, float yaw, float pitch,
            float fieldOfViewDegrees, float near, float far, int width, int height)
        {
            Vector3 offset = new Vector3(
                (float)(Math.Sin(yaw) * Math.Cos(pitch)),
                (float)Math.Sin(pitch),
                (float)(Math.Cos(yaw) * Math.Cos(pitch)));
            offset *= distance;
            return new RenderCamera
            {
                Position = center + offset,
                Target = center,
                Up = Vector3.UnitY,
                FieldOfViewYDegrees = fieldOfViewDegrees,
                Near = near,
                Far = far,
                Aspect = height > 0 ? width / (float)height : 4f / 3f
            };
        }
    }

    // Shared by the desktop orbit camera and the platform-neutral preview session. Keeping this
    // expression here preserves the established DqixModelCamera framing calculation exactly.
    public static class PreviewCameraMath
    {
        public static double FitDistance(double radius, double aspect)
        {
            double a = Math.Max(0.1, aspect);
            return radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, a))) * 1.1;
        }
    }

    public interface IModelPreviewSession
    {
        event EventHandler Changed;
        bool SetBackgroundColor(int red, int green, int blue);
        bool SetProjection(RenderProjectionMode mode, float orthographicSize);
        bool SetModelBounds(Vector3 center, float radius);
        bool SetCameraState(float yaw, float pitch, float distance);
        bool Fit(float viewportAspect);
        bool Reset(float viewportAspect);
        bool FrameVisiblePart(Vector3 center, float radius, float viewportAspect);
        RenderCamera GetCamera(float viewportAspect);
        RenderFrameOptions RenderOptions { get; }
        Vector3 ModelCenter { get; }
        float ModelRadius { get; }
        float Yaw { get; }
        float Pitch { get; }
        float Distance { get; }
        RenderProjectionMode ProjectionMode { get; }
        float OrthographicSize { get; }
    }

    // Reusable, UI-neutral settings and camera session. Views call this interface, then pass its
    // camera/options snapshot to their existing renderer adapter; Changed is the redraw signal.
    public sealed class DqixPreviewSession : IModelPreviewSession
    {
        byte backgroundR = 28, backgroundG = 32, backgroundB = 42;
        Vector3 center, homeCenter;
        float radius = 1f, homeRadius = 1f, distance = 2f, yaw = 0.5f, pitch = 0.15f;
        RenderProjectionMode projectionMode = RenderProjectionMode.Perspective;
        float orthographicSize = 4f;

        public event EventHandler Changed;
        public RenderFrameOptions RenderOptions
        {
            get { return new RenderFrameOptions { BackgroundR = backgroundR, BackgroundG = backgroundG, BackgroundB = backgroundB }; }
        }
        public Vector3 ModelCenter { get { return center; } }
        public float ModelRadius { get { return radius; } }
        public float Yaw { get { return yaw; } }
        public float Pitch { get { return pitch; } }
        public float Distance { get { return distance; } }
        public RenderProjectionMode ProjectionMode { get { return projectionMode; } }
        public float OrthographicSize { get { return orthographicSize; } }

        void RaiseChanged()
        {
            EventHandler changed = Changed;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        public bool SetBackgroundColor(int red, int green, int blue)
        {
            if (red < 0 || red > 255 || green < 0 || green > 255 || blue < 0 || blue > 255) return false;
            if (backgroundR == red && backgroundG == green && backgroundB == blue) return true;
            backgroundR = (byte)red; backgroundG = (byte)green; backgroundB = (byte)blue;
            RaiseChanged(); return true;
        }

        public bool SetProjection(RenderProjectionMode mode, float orthographicSize)
        {
            if (mode != RenderProjectionMode.Perspective && mode != RenderProjectionMode.Orthographic) return false;
            if (float.IsNaN(orthographicSize) || float.IsInfinity(orthographicSize) || orthographicSize <= 0f) return false;
            // Validate size even when perspective is selected so an invalid dormant value cannot
            // become an invalid orthographic camera later.
            projectionMode = mode; this.orthographicSize = orthographicSize;
            RaiseChanged(); return true;
        }

        public bool SetModelBounds(Vector3 modelCenter, float modelRadius)
        {
            if (!Finite(modelCenter) || float.IsNaN(modelRadius) || float.IsInfinity(modelRadius) || modelRadius <= 0f)
                return false;
            center = homeCenter = modelCenter; radius = homeRadius = modelRadius;
            return true;
        }

        public bool SetCameraState(float cameraYaw, float cameraPitch, float cameraDistance)
        {
            if (float.IsNaN(cameraYaw) || float.IsInfinity(cameraYaw) || float.IsNaN(cameraPitch) || float.IsInfinity(cameraPitch)
                || float.IsNaN(cameraDistance) || float.IsInfinity(cameraDistance) || cameraDistance <= 0f)
                return false;
            SetCameraStateCore(cameraYaw, cameraPitch, cameraDistance);
            RaiseChanged();
            return true;
        }

        internal bool SynchronizeCameraState(float cameraYaw, float cameraPitch, float cameraDistance)
        {
            if (float.IsNaN(cameraYaw) || float.IsInfinity(cameraYaw) || float.IsNaN(cameraPitch) || float.IsInfinity(cameraPitch)
                || float.IsNaN(cameraDistance) || float.IsInfinity(cameraDistance) || cameraDistance <= 0f)
                return false;
            SetCameraStateCore(cameraYaw, cameraPitch, cameraDistance);
            return true;
        }

        void SetCameraStateCore(float cameraYaw, float cameraPitch, float cameraDistance)
        {
            yaw = cameraYaw; pitch = Math.Max(-1.4f, Math.Min(1.4f, cameraPitch)); distance = cameraDistance;
        }

        public bool Fit(float viewportAspect)
        {
            if (!ValidAspect(viewportAspect) || !(radius > 0f)) return false;
            distance = (float)PreviewCameraMath.FitDistance(radius, viewportAspect);
            RaiseChanged(); return true;
        }

        public bool Reset(float viewportAspect)
        {
            if (!ValidAspect(viewportAspect) || !(homeRadius > 0f)) return false;
            center = homeCenter; radius = homeRadius;
            yaw = 0.5f; pitch = 0.15f;
            return Fit(viewportAspect);
        }

        public bool FrameVisiblePart(Vector3 partCenter, float partRadius, float viewportAspect)
        {
            if (!ValidAspect(viewportAspect) || !Finite(partCenter) || float.IsNaN(partRadius) || float.IsInfinity(partRadius) || partRadius <= 0f)
                return false;
            center = partCenter; radius = partRadius;
            return Fit(viewportAspect);
        }

        public RenderCamera GetCamera(float viewportAspect)
        {
            if (!ValidAspect(viewportAspect)) throw new ArgumentOutOfRangeException("viewportAspect");
            Vector3 offset = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch),
                (float)(Math.Cos(yaw) * Math.Cos(pitch))) * distance;
            float near = Math.Max(radius * 0.01f, 1e-9f);
            if (distance < radius) near = Math.Max(Math.Max(radius * 1e-9f, 1e-12f), Math.Min(near, distance * 0.01f));
            return new RenderCamera
            {
                Position = center + offset, Target = center, Up = Vector3.UnitY,
                FieldOfViewYDegrees = 45f, Near = near, Far = Math.Max(near * 2f, radius * 100f), Aspect = viewportAspect,
                ProjectionMode = projectionMode, OrthographicSize = orthographicSize
            };
        }

        static bool ValidAspect(float value) { return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value); }
        static bool Finite(Vector3 value) { return !float.IsNaN(value.X) && !float.IsInfinity(value.X) && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y) && !float.IsNaN(value.Z) && !float.IsInfinity(value.Z); }
    }

    public static class RenderProjectionBuilder
    {
        public static Matrix4x4 Build(RenderCamera camera, int width, int height)
        {
            if (camera == null) throw new ArgumentNullException("camera");
            if (camera.ProjectionMode != RenderProjectionMode.Perspective && camera.ProjectionMode != RenderProjectionMode.Orthographic)
                throw new ArgumentOutOfRangeException("camera.ProjectionMode");
            float aspect = height > 0 ? width / (float)height : camera.Aspect;
            float near = Math.Max(1e-5f, camera.Near);
            float far = Math.Max(camera.Near + 1e-4f, camera.Far);
            if (camera.ProjectionMode == RenderProjectionMode.Orthographic)
            {
                float vertical = camera.OrthographicSize;
                if (!(vertical > 0f) || float.IsNaN(vertical) || float.IsInfinity(vertical))
                    throw new ArgumentOutOfRangeException("camera.OrthographicSize");
                return Matrix4x4.CreateOrthographic(vertical * aspect, vertical, near, far);
            }
            // Keep this expression byte-for-byte equivalent to the previous perspective path.
            return Matrix4x4.CreatePerspectiveFieldOfView(
                Math.Max(1f, Math.Min(170f, camera.FieldOfViewYDegrees)) * (float)Math.PI / 180f, aspect,
                Math.Max(1e-5f, camera.Near), Math.Max(camera.Near + 1e-4f, camera.Far));
        }
    }

    public sealed class RenderFrameOptions
    {
        public int Width = 512;
        public int Height = 384;
        // Background as bytes 0..255, matching the software rasterizer default (28, 32, 42).
        public byte BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;
        public bool DrawTextured = true;
        // Optional viewport lighting. Disabled by default to preserve the existing unlit frame.
        public bool Lighting;
        public Vector3 LightDirection = new Vector3(-1f, -2f, -3f);
        public float Ambient = 150f / 255f;
        public Vector3 FillDirection = new Vector3(1f, 2f, 3f);
        public float Fill = 0.25f;
        public int HighlightPart = -1;
        public Vector3 HighlightColor = new Vector3(1f, 230f / 255f, 90f / 255f);
        public bool Wireframe;
        // Optional world-space model preview floor. Disabled by default so existing frames stay unchanged.
        public bool GridFloorEnabled;
        public Vector3 GridFloorPoint;
        public Vector3 GridFloorUp = Vector3.UnitY;
        public float GridLineScale = 1f;
        public bool HonorDoubleSided = true;
        // When true, straight-alpha parts (partial alpha, animated opacity, cut-out masks) blend.
        public bool AlphaBlending = true;
        // Slice 3 blank-model fallback opt-ins, matching DqixModelRasterOptions. A backend retries
        // only when the previous attempt produced no pixel different from the background.
        public bool FallbackTwoSidedWhenBlank;
        public bool FallbackIgnoreAlphaWhenBlank;
        public bool FallbackTurnedYawWhenBlank;
        // Optional reusable BGRA destination supplied by a UI presenter.
        public byte[] ReadbackTargetBgra;
        // Fallback camera yaw in radians (same parameterisation as RenderCamera.FromOrbit).
        public double TurnedYaw = 0.0;
    }

    public sealed class RenderFrameResult
    {
        public int Width;
        public int Height;
        // RGBA8888, top row first, straight alpha. Opaque unless the frame requested transparency.
        public byte[] PixelsRgba = Array.Empty<byte>();
        // Set when the caller supplied RenderFrameOptions.ReadbackTargetBgra. Valid until the next frame.
        public byte[] PixelsBgra;
        public int DrawCalls;
        public int Triangles;
        public int Vertices;
        public int PartsDrawn;
        public int PartsCulled;
        public int PartsHidden;
        public double CpuMilliseconds;
        // Optional backend timing detail for first-frame profiling; values are milliseconds.
        public double FrameSetupMilliseconds;
        public double DrawMilliseconds;
        public double ReadbackMilliseconds;
        public double ReadbackCopyMilliseconds;
        // Slice 3: true when at least one output pixel differs from the background colour.
        public bool HasVisibleGeometry;
        // Slice 3: which blank-model fallback produced the returned frame.
        public bool UsedIgnoreAlphaFallback;
        public bool UsedNativeOpacityDisabledFallback;
        public bool UsedTwoSidedFallback;
        public bool UsedTurnedYawFallback;
        public int RenderAttempts;
    }

    public sealed class RenderScene
    {
        public string Id = "";
        public string Name = "";
        // Resource identity: workspace-relative source path or asset id, plus content hash.
        public string Source = "";
        public string SourceSha256 = "";
        public string SourceCommit = "";
        public Vector3 BoundsCenter;
        public float BoundsRadius;
        public List<RenderPart> Parts = new List<RenderPart>();
        public List<RenderMaterial> Materials = new List<RenderMaterial>();
        public List<RenderTexture> Textures = new List<RenderTexture>();
        public List<RenderAnimationClip> Animations = new List<RenderAnimationClip>();
        public RenderSkeleton Skeleton;
        // Slice 3 optional native scene data (Agent 1 contract gaps): declared bounds (x/y/z min
        // and size, six floats), model scale, native counts, palette tables and provenance.
        // Defaults mean "not provided"; nothing existing changes.
        public float[] DeclaredBounds = Array.Empty<float>();
        public float UpScale = 1f;
        public int NativeVersion;
        public int NativeVertexCount;
        public int NativePolygonCount;
        public int NativeQuadCount;
        public bool HasEmbeddedTextures;
        public string SiblingTexture = "";
        public string[] PaletteNames = Array.Empty<string>();
        public int[][] Palettes = Array.Empty<int[]>();
        public int TexelBlock;
        public int PaletteBound;
        public int PaletteConflict;
        public string Provenance = "";
        public int Triangles
        {
            get { int n = 0; foreach (RenderPart p in Parts) if (p != null && p.Indices != null) n += p.Indices.Length / 3; return n; }
        }
    }

    // Backend contract. A backend owns device resources; a scene uploaded once is reused across
    // frames. Camera moves and pose changes must not re-upload geometry or textures.
    public interface IRenderBackend : IDisposable
    {
        string Name { get; }
        RenderBackendKind Kind { get; }
        bool IsInitialized { get; }
        bool HasScene { get; }
        void Initialize();
        // Returns a description of the device (GL vendor/renderer/version) for reports.
        string DescribeDevice();
        // Uploads static geometry, materials and textures once. Returns upload stats.
        RenderUploadStats UploadScene(RenderScene scene);
        // Draws one frame from the uploaded scene. Thread-affine: call on the initializing thread.
        RenderFrameResult RenderFrame(RenderCamera camera, RenderFrameOptions options, RenderPose pose = null);
        void ReleaseScene();
    }

    // Optional incremental update capability (slice 3). A backend that implements it can apply
    // per-frame material, texture and UV changes to the currently uploaded scene without
    // recreating unchanged vertex/index buffers or textures. Callers fall back to UploadScene when
    // the backend does not implement it. Part count, vertex count and index count must match the
    // uploaded scene; otherwise the backend rebuilds the scene.
    public interface IRenderSceneUpdateBackend
    {
        RenderUploadStats UpdateScene(RenderScene scene);
    }

    public sealed class RenderUploadStats
    {
        public int Parts;
        public int Materials;
        public int Textures;
        public int Vertices;
        public int Triangles;
        public long VertexBufferBytes;
        public long IndexBufferBytes;
        public long TextureBytes;
        public double UploadMilliseconds;
        public double TextureUploadMilliseconds;
        public double GeometryUploadMilliseconds;
        public double TextureDecodeMilliseconds;
    }

    // Backend selection shared by hosts. The existing software rasterizer (DqixModelRasterizer) is
    // the always-available fallback; the GPU backend is used only when the host selects it.
    public static class RenderBackendSelector
    {
        public const string EnvironmentVariable = "DQIX_RENDER_BACKEND";

        public static bool TryParse(string text, out RenderBackendKind kind)
        {
            kind = RenderBackendKind.Auto;
            if (String.IsNullOrWhiteSpace(text)) return false;
            switch (text.Trim().ToLowerInvariant())
            {
                case "opengl": case "gl": case "gpu": kind = RenderBackendKind.OpenGL; return true;
                case "software": case "sw": case "fallback": kind = RenderBackendKind.Software; return true;
                case "auto": kind = RenderBackendKind.Auto; return true;
                default: return false;
            }
        }

        // Explicit argument wins, then DQIX_RENDER_BACKEND, then Auto. The host still chooses the
        // fallback when a GPU device cannot be created; this only resolves the request.
        public static RenderBackendKind Resolve(string explicitText, out string source)
        {
            RenderBackendKind kind;
            if (!String.IsNullOrWhiteSpace(explicitText) && TryParse(explicitText, out kind))
            {
                source = "argument";
                return kind;
            }
            string environment = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(environment) && TryParse(environment, out kind))
            {
                source = "env:" + EnvironmentVariable;
                return kind;
            }
            source = "default";
            return RenderBackendKind.Auto;
        }
    }
}
