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

    public sealed class RenderFrameOptions
    {
        public int Width = 512;
        public int Height = 384;
        // Background as bytes 0..255, matching the software rasterizer default (28, 32, 42).
        public byte BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;
        public bool DrawTextured = true;
        public bool HonorDoubleSided = true;
        // When true, straight-alpha parts (partial alpha, animated opacity, cut-out masks) blend.
        public bool AlphaBlending = true;
    }

    public sealed class RenderFrameResult
    {
        public int Width;
        public int Height;
        // RGBA8888, top row first, straight alpha. Opaque unless the frame requested transparency.
        public byte[] PixelsRgba = Array.Empty<byte>();
        public int DrawCalls;
        public int Triangles;
        public int Vertices;
        public int PartsDrawn;
        public int PartsCulled;
        public int PartsHidden;
        public double CpuMilliseconds;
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
