// GPU OpenGL 3.3 backend for the platform-independent rendering contract.
//
// Slice 1 (2026-12-29): static textured/flat geometry with persistent vertex/index buffers,
// a GPU texture cache, depth testing, per-part backface culling with double-sided override,
// alpha cut-out masks, back-to-front blended parts, material batching and bounding-sphere culling.
// Slice 2 (2026-12-29): GPU skeletal skinning (4 influences per vertex, bone matrices in a
// floating-point texture), map scenes as ordinary static multi-part scenes, and zero-allocation
// frame readback (the backend reuses one RenderFrameResult and its pixel buffer; copy the pixels
// before the next RenderFrame call). Rendering goes to an offscreen framebuffer so no visible
// window is needed.
// Slice 3 (2026-12-29): material property parity (integer diffuse/ambient/emission/specular and
// native opacity math matching DqixModelRaster), software-equivalent global per-triangle alpha
// sorting, blank-model fallbacks (native-opacity disable, ignore-alpha, two-sided, turned-yaw
// edge-on camera) inside the backend, and incremental scene updates (materials, textures, UVs)
// without recreating unchanged GPU buffers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dqix.Rendering;

namespace Dqix.Rendering.OpenGL
{
    public sealed class OpenGLRenderBackend : IRenderBackend, IRenderSceneUpdateBackend
    {
        const string VertexShaderSource = @"#version 330 core
layout(location=0) in vec3 aPos;
layout(location=1) in vec3 aNormal;
layout(location=2) in vec2 aUv;
layout(location=3) in vec4 aColor;
layout(location=4) in vec4 aJoints;
layout(location=5) in vec4 aWeights;
uniform mat4 uMvp;
uniform mat4 uModel;
uniform vec4 uUvTransform;
uniform sampler2D uBones;
uniform int uSkinned;
uniform int uBoneCount;
uniform int uGridPlane;
uniform vec4 uFloorPoint;
uniform vec4 uFloorUp;
uniform float uGridScale;
out vec2 vUv;
out vec4 vColor;
out vec3 vNormal;
out vec3 vPosition;
void main() {
    if (uGridPlane != 0) {
        vec3 up = normalize(uFloorUp.xyz);
        vec3 reference = abs(up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
        vec3 axisX = normalize(cross(up, reference));
        vec3 axisZ = normalize(cross(up, axisX));
        int id = gl_VertexID % 6;
        vec2 corner = id == 0 ? vec2(-1.0, -1.0) : id == 1 ? vec2(1.0, -1.0) :
                      id == 2 ? vec2(1.0, 1.0) : id == 3 ? vec2(-1.0, -1.0) :
                      id == 4 ? vec2(1.0, 1.0) : vec2(-1.0, 1.0);
        float halfSize = max(uGridScale, 0.001) * 14.0;
        vec3 world = uFloorPoint.xyz + axisX * corner.x * halfSize + axisZ * corner.y * halfSize;
        vPosition = world;
        vUv = corner;
        vColor = vec4(1.0);
        vNormal = up;
        gl_Position = uMvp * vec4(world, 1.0);
        return;
    }
    vec4 position = vec4(aPos, 1.0);
    if (uSkinned != 0) {
        ivec4 joints = ivec4(aJoints + 0.5);
        vec4 skinned = vec4(0.0);
        for (int i = 0; i < 4; i++) {
            int joint = joints[i];
            float weight = aWeights[i];
            if (weight > 0.0 && joint >= 0 && joint < uBoneCount) {
                mat4 bone = mat4(
                    texelFetch(uBones, ivec2(0, joint), 0),
                    texelFetch(uBones, ivec2(1, joint), 0),
                    texelFetch(uBones, ivec2(2, joint), 0),
                    texelFetch(uBones, ivec2(3, joint), 0));
                skinned += weight * (bone * position);
            }
        }
        // Fifth native influence (DS allows up to 5); stored in the otherwise unused vertex colour.
        int joint5 = int(aColor.x + 0.5);
        float weight5 = aColor.y;
        if (weight5 > 0.0 && joint5 >= 0 && joint5 < uBoneCount) {
            mat4 bone5 = mat4(
                texelFetch(uBones, ivec2(0, joint5), 0),
                texelFetch(uBones, ivec2(1, joint5), 0),
                texelFetch(uBones, ivec2(2, joint5), 0),
                texelFetch(uBones, ivec2(3, joint5), 0));
            skinned += weight5 * (bone5 * position);
        }
        position = skinned;
    }
    vUv = vec2(aUv.x * uUvTransform.x + uUvTransform.z, aUv.y * uUvTransform.y + uUvTransform.w);
    vColor = aColor;
    vNormal = aNormal;
    vec4 modelPosition = uModel * position;
    vPosition = modelPosition.xyz;
    gl_Position = uMvp * modelPosition;
}";

        const string FragmentShaderSource = @"#version 330 core
in vec2 vUv;
in vec4 vColor;
in vec3 vNormal;
in vec3 vPosition;
uniform sampler2D uTexture;
uniform int uUseTexture;
uniform vec4 uColor;
uniform int uAlphaMode;
uniform float uAlphaCutoff;
uniform int uApplyMaterial;
uniform vec4 uMaterialTint;
uniform int uApplyAmbient;
uniform vec4 uAmbientTint;
uniform vec4 uEmission;
uniform vec4 uSpecular;
uniform int uApplyNativeOpacity;
uniform int uNativeAlpha;
uniform int uIgnoreAlpha;
uniform vec4 uLighting; // enabled, ambient, fill strength, reserved
uniform vec4 uLightDirection;
uniform vec4 uFillDirection;
uniform vec4 uHighlight;
uniform int uFloorEnabled;
uniform int uGridPlane;
uniform vec4 uFloorPoint;
uniform vec4 uFloorUp;
uniform float uGridScale;
uniform vec4 uCameraPosition;
out vec4 fragColor;
int byteOf(float value) { return int(clamp(value, 0.0, 1.0) * 255.0 + 0.5); }
void main() {
    if (uGridPlane != 0) {
        vec3 up = normalize(uFloorUp.xyz);
        vec3 reference = abs(up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
        vec3 axisX = normalize(cross(up, reference));
        vec3 axisZ = normalize(cross(up, axisX));
        vec2 plane = vec2(dot(vPosition - uFloorPoint.xyz, axisX), dot(vPosition - uFloorPoint.xyz, axisZ));
        float gridScale = max(uGridScale, 0.001);
        float radius = gridScale * 14.0;
        float radial = length(plane);
        float edgeWidth = max(fwidth(radial), 0.0001);
        float edgeCoverage = 1.0 - smoothstep(radius - edgeWidth, radius + edgeWidth, radial);
        if (edgeCoverage <= 0.001) discard;

        // Concentric one-unit rings, with a stronger ten-unit ring, and sixteen sparse spokes.
        // Distance-to-line AA keeps each mark close to one screen pixel at this perspective.
        float ringGrid = radial / gridScale;
        float ringCell = abs(fract(ringGrid + 0.5) - 0.5);
        float ringWidth = max(fwidth(ringGrid), 0.0001);
        float minorRing = 1.0 - smoothstep(ringWidth * 0.45, ringWidth * 1.05, ringCell);
        float majorGrid = ringGrid * 0.1;
        float majorCell = abs(fract(majorGrid + 0.5) - 0.5);
        float majorWidth = max(fwidth(majorGrid), 0.0001);
        float majorRing = 1.0 - smoothstep(majorWidth * 0.45, majorWidth * 1.05, majorCell);
        float spokeGrid = atan(plane.y, plane.x) * (8.0 / 3.14159265);
        float spokeCell = abs(fract(spokeGrid + 0.5) - 0.5);
        float spokeWidth = max(fwidth(spokeGrid), 0.0001);
        float spokes = 1.0 - smoothstep(spokeWidth * 0.45, spokeWidth * 1.05, spokeCell);
        spokes *= smoothstep(gridScale * 0.75, gridScale * 2.0, radial);
        // Fade cells before they collapse below roughly one screen pixel at grazing angles.
        float pixelFootprint = max(ringWidth, spokeWidth);
        float aliasFade = 1.0 - smoothstep(0.55, 1.15, pixelFootprint);
        float distanceInCells = length(vPosition - uCameraPosition.xyz) / max(uGridScale, 0.001);
        float distanceFade = 1.0 - smoothstep(18.0, 60.0, distanceInCells);
        float fade = aliasFade * distanceFade;
        float lineAlpha = max(max(minorRing * 0.12, majorRing * 0.24), spokes * 0.10) * fade * edgeCoverage;
        float radialFillFade = 1.0 - smoothstep(radius * 0.25, radius, radial);
        float planeAlpha = 0.12 * distanceFade * radialFillFade * edgeCoverage;
        float alpha = max(lineAlpha, planeAlpha);
        if (alpha <= 0.002) discard;
        vec3 darkPlane = vec3(0.014, 0.020, 0.026);
        vec3 mintLine = vec3(0.26, 0.68, 0.52);
        float lineMix = max(majorRing * 0.7, max(minorRing * 0.3, spokes * 0.45));
        fragColor = vec4(mix(darkPlane, mintLine, clamp(lineMix, 0.0, 1.0)), alpha);
        return;
    }
    if (uFloorEnabled != 0 && dot(vPosition - uFloorPoint.xyz, normalize(uFloorUp.xyz)) < 0.0) discard;
    vec4 texel = uUseTexture != 0 ? texture(uTexture, vUv) : vec4(1.0, 1.0, 1.0, 1.0);
    int r = uUseTexture != 0 ? byteOf(texel.r) : 255;
    int g = uUseTexture != 0 ? byteOf(texel.g) : 255;
    int b = uUseTexture != 0 ? byteOf(texel.b) : 255;
    int a = uUseTexture != 0 ? byteOf(texel.a) : 255;
    // Flat/missing colours live in uColor.rgb; textured materials carry white there.
    r = (r * byteOf(uColor.r)) / 255;
    g = (g * byteOf(uColor.g)) / 255;
    b = (b * byteOf(uColor.b)) / 255;
    if (uApplyMaterial != 0) {
        r = (r * byteOf(uMaterialTint.r)) / 255;
        g = (g * byteOf(uMaterialTint.g)) / 255;
        b = (b * byteOf(uMaterialTint.b)) / 255;
        if (uApplyAmbient != 0) {
            r = (r * byteOf(uAmbientTint.r)) / 255;
            g = (g * byteOf(uAmbientTint.g)) / 255;
            b = (b * byteOf(uAmbientTint.b)) / 255;
        }
    }
    if (uIgnoreAlpha != 0) a = 255;
    else if (uApplyNativeOpacity != 0) a = (a * uNativeAlpha) / 31;
    else a = (a * byteOf(uColor.a)) / 255;
    if (a <= 0) discard;
    if (uAlphaMode == 1 && a < int(uAlphaCutoff * 255.0 + 0.5)) discard;
    if (uAlphaMode == 3) discard;
    if (uApplyMaterial != 0) {
        int specR = uApplyAmbient != 0 ? byteOf(uSpecular.r) : 0;
        int specG = uApplyAmbient != 0 ? byteOf(uSpecular.g) : 0;
        int specB = uApplyAmbient != 0 ? byteOf(uSpecular.b) : 0;
        r = min(255, r + byteOf(uEmission.r) + specR);
        g = min(255, g + byteOf(uEmission.g) + specG);
        b = min(255, b + byteOf(uEmission.b) + specB);
    }
    if (uLighting.x > 0.5) {
        vec3 n = length(vNormal) > 0.000001 ? normalize(vNormal) : normalize(cross(dFdx(vPosition), dFdy(vPosition)));
        float direct = max(dot(n, normalize(uLightDirection.xyz)), 0.0);
        float fill = max(dot(n, normalize(uFillDirection.xyz)), 0.0) * uLighting.z;
        float shade = min(1.0, uLighting.y + direct + fill);
        r = int(float(r) * shade + 0.5);
        g = int(float(g) * shade + 0.5);
        b = int(float(b) * shade + 0.5);
    }
    if (uHighlight.w > 0.5) {
        r = (r + byteOf(uHighlight.x)) / 2;
        g = (g + byteOf(uHighlight.y)) / 2;
        b = (b + byteOf(uHighlight.z)) / 2;
    }
    fragColor = vec4(float(r) / 255.0, float(g) / 255.0, float(b) / 255.0, float(a) / 255.0);
}";

        const int VertexStrideFloats = 20;

        sealed class GpuPart
        {
            public int Index;
            public int VertexArray, VertexBuffer, IndexBuffer, IndexCount;
            public int[] Indices;
            public int Material;
            public bool DoubleSided;
            public bool Visible = true;
            public bool Skinned;
            public string Name;
            public int VertexCount;
            public Vector3 BoundsCenter;
            public float BoundsRadius;
            public Vector3 Centroid;
            // Per-part data kept for incremental UV updates and CPU-side alpha triangle sorting.
            public float[] RestPositions; // 3 floats per vertex
            public int[] SkinJoints;       // 5 per vertex when skinned (padded)
            public float[] SkinWeights;    // 5 per vertex when skinned (padded)
            public float[] LastUvs;        // 2 floats per vertex
            public int[] SortedIndices;    // per-frame global-alpha order for this part
            public int SortedCursor;
            public bool CountedInAlpha;
        }

        sealed class GpuMaterial
        {
            public int Texture;
            public Vector4 Color;
            public RenderAlphaMode AlphaMode;
            public float AlphaCutoff;
            public float UvScaleX = 1f, UvScaleY = 1f, UvTranslateX, UvTranslateY;
            public bool DoubleSided;
            public bool ApplyMaterial;
            public Vector4 MaterialTint = new Vector4(255f, 255f, 255f, 0f);
            public bool ApplyAmbient;
            public Vector4 AmbientTint = new Vector4(255f, 255f, 255f, 0f);
            public Vector4 Emission = new Vector4(0f, 0f, 0f, 0f);
            public Vector4 Specular = new Vector4(0f, 0f, 0f, 0f);
            public int NativeAlpha = 31;
            public bool ApplyNativeOpacity;
            public RenderAlphaMode IntrinsicAlphaMode = RenderAlphaMode.Opaque;
        }

        sealed class AlphaTriangle
        {
            public int PartIndex;
            public int TriIndex;
            public double Depth;
        }

        sealed class RenderAttemptResult
        {
            public int DrawCalls, Triangles, Vertices, PartsDrawn, PartsCulled, PartsHidden;
            public double ReadbackMilliseconds, ReadbackCopyMilliseconds;
            public bool HasVisibleGeometry;
            public bool IgnoredAlpha;
            public bool DisabledNativeOpacity;
            public bool ForcedTwoSided;
        }

        sealed class AlphaTriangleComparer : IComparer<AlphaTriangle>
        {
            public int Compare(AlphaTriangle x, AlphaTriangle y)
            {
                int byDepth = y.Depth.CompareTo(x.Depth);
                if (byDepth != 0) return byDepth;
                int byPart = x.PartIndex.CompareTo(y.PartIndex);
                return byPart != 0 ? byPart : x.TriIndex.CompareTo(y.TriIndex);
            }
        }

        sealed class FrameBufferTarget
        {
            public int Width, Height;
            public int Framebuffer, ColorTexture, DepthRenderbuffer;
        }

        IGlContext context;
        bool initialized;
        string deviceDescription = "";
        readonly List<GpuPart> parts = new List<GpuPart>();
        readonly List<GpuMaterial> materials = new List<GpuMaterial>();
        readonly List<int> textureIds = new List<int>();
        FrameBufferTarget target;
        int program;
        int gridVertexArray;
        int uMvp, uModel, uUvTransform, uTexture, uUseTexture, uColor, uAlphaMode, uAlphaCutoff;
        int uBones, uSkinned, uBoneCount;
        int uApplyMaterial, uMaterialTint, uApplyAmbient, uAmbientTint, uEmission, uSpecular;
        int uApplyNativeOpacity, uNativeAlpha, uIgnoreAlpha;
        int uLighting, uLightDirection, uFillDirection, uHighlight;
        int uFloorEnabled, uGridPlane, uFloorPoint, uFloorUp, uGridScale, uCameraPosition;
        RenderScene loadedScene;
        long uploadedVertexBytes, uploadedIndexBytes, uploadedTextureBytes;
        int uploadedTriangles, uploadedVertices;
        readonly List<RenderTexture> uploadedTextures = new List<RenderTexture>();
        RenderSkeleton uploadedSkeleton;

        // Skeletal skinning state: bone matrices live in a 4 x jointCount RGBA32F texture.
        int boneTexture;
        int boneJointCount;
        float[] restBoneFloats = new float[0];
        float[] poseBoneFloats = new float[0];
        float[] activeBoneFloats = new float[0];
        bool poseBonesCurrent;
        int maxTextureSize = 1024;
        public double LastContextCreateMilliseconds { get; private set; }
        public double LastShaderCompileLinkMilliseconds { get; private set; }

        // Reusable per-frame scratch (the backend is thread-affine). No frame allocates pixel or
        // scratch buffers after the first frame of a given size.
        RenderFrameResult reusableResult = new RenderFrameResult();
        byte[] bottomUp = new byte[0];
        byte[] topDown = new byte[0];
        byte[] rowSwap = new byte[0];
        IntPtr readBuffer = IntPtr.Zero;
        int readCapacity;
        readonly List<GpuPart> opaqueScratch = new List<GpuPart>();
        readonly List<GpuPart> blendedScratch = new List<GpuPart>();
        readonly List<AlphaTriangle> alphaScratch = new List<AlphaTriangle>();
        float[] updateScratch;
        double[] sortViewZ = new double[0];
        readonly float[][] frustum = new float[6][];
        readonly float[] mvpArray = new float[16];
        static readonly float[] Identity = { 1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1 };
        static readonly Comparison<GpuPart> CompareByMaterial = CompareMaterial;
        static readonly IComparer<AlphaTriangle> CompareAlphaTriangles = new AlphaTriangleComparer();

        Gl.ActiveTexture glActiveTexture;
        Gl.GenBuffers glGenBuffers;
        Gl.BindBuffer glBindBuffer;
        Gl.BufferData glBufferData;
        Gl.DeleteBuffers glDeleteBuffers;
        Gl.EnableVertexAttribArray glEnableVertexAttribArray;
        Gl.DisableVertexAttribArray glDisableVertexAttribArray;
        Gl.VertexAttribPointer glVertexAttribPointer;
        Gl.CreateShader glCreateShader;
        Gl.ShaderSource glShaderSource;
        Gl.CompileShader glCompileShader;
        Gl.GetShaderiv glGetShaderiv;
        Gl.GetShaderInfoLog glGetShaderInfoLog;
        Gl.CreateProgram glCreateProgram;
        Gl.AttachShader glAttachShader;
        Gl.LinkProgram glLinkProgram;
        Gl.GetProgramiv glGetProgramiv;
        Gl.GetProgramInfoLog glGetProgramInfoLog;
        Gl.UseProgram glUseProgram;
        Gl.DeleteShader glDeleteShader;
        Gl.DeleteProgram glDeleteProgram;
        Gl.GetUniformLocation glGetUniformLocation;
        Gl.UniformMatrix4fv glUniformMatrix4fv;
        Gl.Uniform1i glUniform1i;
        Gl.Uniform1f glUniform1f;
        Gl.Uniform4f glUniform4f;
        Gl.GenFramebuffers glGenFramebuffers;
        Gl.BindFramebuffer glBindFramebuffer;
        Gl.DeleteFramebuffers glDeleteFramebuffers;
        Gl.FramebufferTexture2D glFramebufferTexture2D;
        Gl.FramebufferRenderbuffer glFramebufferRenderbuffer;
        Gl.CheckFramebufferStatus glCheckFramebufferStatus;
        Gl.GenRenderbuffers glGenRenderbuffers;
        Gl.BindRenderbuffer glBindRenderbuffer;
        Gl.RenderbufferStorage glRenderbufferStorage;
        Gl.DeleteRenderbuffers glDeleteRenderbuffers;
        Gl.GetString glGetString;
        Gl.GetIntegerv glGetIntegerv;
        Gl.Enable glEnable;
        Gl.Disable glDisable;
        Gl.ClearColor glClearColor;
        Gl.Clear glClear;
        Gl.Viewport glViewport;
        Gl.DrawElements glDrawElements;
        Gl.DrawArrays glDrawArrays;
        Gl.ReadPixels glReadPixels;
        Gl.CullFace glCullFace;
        Gl.FrontFace glFrontFace;
        Gl.PolygonMode glPolygonMode;
        Gl.DepthFunc glDepthFunc;
        Gl.DepthMask glDepthMask;
        Gl.BlendFunc glBlendFunc;
        Gl.PixelStorei glPixelStorei;
        Gl.GenTextures glGenTextures;
        Gl.BindTexture glBindTexture;
        Gl.TexImage2D glTexImage2D;
        Gl.TexParameteri glTexParameteri;
        Gl.DeleteTextures glDeleteTextures;
        Gl.DrawBuffer glDrawBuffer;
        Gl.GenVertexArrays glGenVertexArrays;
        Gl.BindVertexArray glBindVertexArray;
        Gl.DeleteVertexArrays glDeleteVertexArrays;

        public OpenGLRenderBackend()
        {
            for (int i = 0; i < frustum.Length; i++) frustum[i] = new float[4];
        }

        public string Name { get { return "OpenGL 3.3 (offscreen)"; } }
        public RenderBackendKind Kind { get { return RenderBackendKind.OpenGL; } }
        public bool IsInitialized { get { return initialized; } }
        public bool HasScene { get { return loadedScene != null; } }
        // Joints actually uploaded for the current scene (0 when the scene has no skeleton).
        public int BoneCount { get { return boneJointCount; } }

        // Hosts that dispatch rendering across worker threads release the current WGL binding
        // after each frame so the same hidden context can be made current by the next worker.
        public void ReleaseCurrent()
        {
            if (context != null) context.ReleaseCurrent();
        }

        static IGlContext CreateContext()
        {
            PlatformID platform = Environment.OSVersion.Platform;
            return GlContextFactory.Create(platform == PlatformID.Win32NT, EglContext.IsLinuxPlatform());
        }

        static T Load<T>(IGlContext ctx, string name) where T : class
        {
            return GlProcLoader.Load<T>(ctx, name);
        }

        public void Initialize()
        {
            if (initialized) return;
            context = CreateContext();
            Stopwatch contextWatch = Stopwatch.StartNew();
            context.Create();
            contextWatch.Stop();
            LastContextCreateMilliseconds = contextWatch.Elapsed.TotalMilliseconds;
            try
            {
                // Resolve the complete required set before compiling shaders or accepting a render.
                glGetString = Load<Gl.GetString>(context, "glGetString");
                glGetIntegerv = Load<Gl.GetIntegerv>(context, "glGetIntegerv");
                glEnable = Load<Gl.Enable>(context, "glEnable");
                glDisable = Load<Gl.Disable>(context, "glDisable");
                glClearColor = Load<Gl.ClearColor>(context, "glClearColor");
                glClear = Load<Gl.Clear>(context, "glClear");
                glViewport = Load<Gl.Viewport>(context, "glViewport");
                glDrawElements = Load<Gl.DrawElements>(context, "glDrawElements");
                glDrawArrays = Load<Gl.DrawArrays>(context, "glDrawArrays");
                glReadPixels = Load<Gl.ReadPixels>(context, "glReadPixels");
                glCullFace = Load<Gl.CullFace>(context, "glCullFace");
                glFrontFace = Load<Gl.FrontFace>(context, "glFrontFace");
                glPolygonMode = Load<Gl.PolygonMode>(context, "glPolygonMode");
                glDepthFunc = Load<Gl.DepthFunc>(context, "glDepthFunc");
                glDepthMask = Load<Gl.DepthMask>(context, "glDepthMask");
                glBlendFunc = Load<Gl.BlendFunc>(context, "glBlendFunc");
                glPixelStorei = Load<Gl.PixelStorei>(context, "glPixelStorei");
                glGenTextures = Load<Gl.GenTextures>(context, "glGenTextures");
                glBindTexture = Load<Gl.BindTexture>(context, "glBindTexture");
                glTexImage2D = Load<Gl.TexImage2D>(context, "glTexImage2D");
                glTexParameteri = Load<Gl.TexParameteri>(context, "glTexParameteri");
                glDeleteTextures = Load<Gl.DeleteTextures>(context, "glDeleteTextures");
                glDrawBuffer = Load<Gl.DrawBuffer>(context, "glDrawBuffer");
                glGenVertexArrays = Load<Gl.GenVertexArrays>(context, "glGenVertexArrays");
                glBindVertexArray = Load<Gl.BindVertexArray>(context, "glBindVertexArray");
                glDeleteVertexArrays = Load<Gl.DeleteVertexArrays>(context, "glDeleteVertexArrays");
                glActiveTexture = Load<Gl.ActiveTexture>(context, "glActiveTexture");
                glGenBuffers = Load<Gl.GenBuffers>(context, "glGenBuffers");
                glBindBuffer = Load<Gl.BindBuffer>(context, "glBindBuffer");
                glBufferData = Load<Gl.BufferData>(context, "glBufferData");
                glDeleteBuffers = Load<Gl.DeleteBuffers>(context, "glDeleteBuffers");
                glEnableVertexAttribArray = Load<Gl.EnableVertexAttribArray>(context, "glEnableVertexAttribArray");
                glDisableVertexAttribArray = Load<Gl.DisableVertexAttribArray>(context, "glDisableVertexAttribArray");
                glVertexAttribPointer = Load<Gl.VertexAttribPointer>(context, "glVertexAttribPointer");
                glCreateShader = Load<Gl.CreateShader>(context, "glCreateShader");
                glShaderSource = Load<Gl.ShaderSource>(context, "glShaderSource");
                glCompileShader = Load<Gl.CompileShader>(context, "glCompileShader");
                glGetShaderiv = Load<Gl.GetShaderiv>(context, "glGetShaderiv");
                glGetShaderInfoLog = Load<Gl.GetShaderInfoLog>(context, "glGetShaderInfoLog");
                glCreateProgram = Load<Gl.CreateProgram>(context, "glCreateProgram");
                glAttachShader = Load<Gl.AttachShader>(context, "glAttachShader");
                glLinkProgram = Load<Gl.LinkProgram>(context, "glLinkProgram");
                glGetProgramiv = Load<Gl.GetProgramiv>(context, "glGetProgramiv");
                glGetProgramInfoLog = Load<Gl.GetProgramInfoLog>(context, "glGetProgramInfoLog");
                glUseProgram = Load<Gl.UseProgram>(context, "glUseProgram");
                glDeleteShader = Load<Gl.DeleteShader>(context, "glDeleteShader");
                glDeleteProgram = Load<Gl.DeleteProgram>(context, "glDeleteProgram");
                glGetUniformLocation = Load<Gl.GetUniformLocation>(context, "glGetUniformLocation");
                glUniformMatrix4fv = Load<Gl.UniformMatrix4fv>(context, "glUniformMatrix4fv");
                glUniform1i = Load<Gl.Uniform1i>(context, "glUniform1i");
                glUniform1f = Load<Gl.Uniform1f>(context, "glUniform1f");
                glUniform4f = Load<Gl.Uniform4f>(context, "glUniform4f");
                glGenFramebuffers = Load<Gl.GenFramebuffers>(context, "glGenFramebuffers");
                glBindFramebuffer = Load<Gl.BindFramebuffer>(context, "glBindFramebuffer");
                glDeleteFramebuffers = Load<Gl.DeleteFramebuffers>(context, "glDeleteFramebuffers");
                glFramebufferTexture2D = Load<Gl.FramebufferTexture2D>(context, "glFramebufferTexture2D");
                glFramebufferRenderbuffer = Load<Gl.FramebufferRenderbuffer>(context, "glFramebufferRenderbuffer");
                glCheckFramebufferStatus = Load<Gl.CheckFramebufferStatus>(context, "glCheckFramebufferStatus");
                glGenRenderbuffers = Load<Gl.GenRenderbuffers>(context, "glGenRenderbuffers");
                glBindRenderbuffer = Load<Gl.BindRenderbuffer>(context, "glBindRenderbuffer");
                glRenderbufferStorage = Load<Gl.RenderbufferStorage>(context, "glRenderbufferStorage");
                glDeleteRenderbuffers = Load<Gl.DeleteRenderbuffers>(context, "glDeleteRenderbuffers");

                Stopwatch shaderWatch = Stopwatch.StartNew();
                BuildProgram();
                gridVertexArray = GlVertexArrayLifecycle.Create(glGenVertexArrays, glBindVertexArray);
                glBindVertexArray((uint)gridVertexArray);
                shaderWatch.Stop();
                LastShaderCompileLinkMilliseconds = shaderWatch.Elapsed.TotalMilliseconds;
                glGetIntegerv(Gl.GL_MAX_TEXTURE_SIZE, out maxTextureSize);
                if (maxTextureSize <= 0) maxTextureSize = 1024;
                initialized = true;
                deviceDescription = "OpenGL " + ReadString(Gl.GL_VERSION) + " | GLSL " + ReadString(Gl.GL_SHADING_LANGUAGE_VERSION)
                    + " | vendor " + ReadString(Gl.GL_VENDOR) + " | renderer " + ReadString(Gl.GL_RENDERER);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        string ReadString(uint name)
        {
            IntPtr value = glGetString(name);
            return value == IntPtr.Zero ? "unknown" : Marshal.PtrToStringAnsi(value);
        }

        void BuildProgram()
        {
            int vertex = Compile(Gl.GL_VERTEX_SHADER, VertexShaderSource);
            int fragment = Compile(Gl.GL_FRAGMENT_SHADER, FragmentShaderSource);
            program = (int)glCreateProgram();
            glAttachShader((uint)program, (uint)vertex);
            glAttachShader((uint)program, (uint)fragment);
            glLinkProgram((uint)program);
            int linked;
            glGetProgramiv((uint)program, Gl.GL_LINK_STATUS, out linked);
            if (linked == 0)
            {
                var log = new StringBuilder(2048);
                int length;
                glGetProgramInfoLog((uint)program, log.Capacity, out length, log);
                throw new InvalidOperationException("OpenGL program link failed: " + log);
            }
            glDeleteShader((uint)vertex);
            glDeleteShader((uint)fragment);
            uMvp = glGetUniformLocation((uint)program, "uMvp");
            uModel = glGetUniformLocation((uint)program, "uModel");
            uUvTransform = glGetUniformLocation((uint)program, "uUvTransform");
            uTexture = glGetUniformLocation((uint)program, "uTexture");
            uUseTexture = glGetUniformLocation((uint)program, "uUseTexture");
            uColor = glGetUniformLocation((uint)program, "uColor");
            uAlphaMode = glGetUniformLocation((uint)program, "uAlphaMode");
            uAlphaCutoff = glGetUniformLocation((uint)program, "uAlphaCutoff");
            uBones = glGetUniformLocation((uint)program, "uBones");
            uSkinned = glGetUniformLocation((uint)program, "uSkinned");
            uBoneCount = glGetUniformLocation((uint)program, "uBoneCount");
            uApplyMaterial = glGetUniformLocation((uint)program, "uApplyMaterial");
            uMaterialTint = glGetUniformLocation((uint)program, "uMaterialTint");
            uApplyAmbient = glGetUniformLocation((uint)program, "uApplyAmbient");
            uAmbientTint = glGetUniformLocation((uint)program, "uAmbientTint");
            uEmission = glGetUniformLocation((uint)program, "uEmission");
            uSpecular = glGetUniformLocation((uint)program, "uSpecular");
            uApplyNativeOpacity = glGetUniformLocation((uint)program, "uApplyNativeOpacity");
            uNativeAlpha = glGetUniformLocation((uint)program, "uNativeAlpha");
            uIgnoreAlpha = glGetUniformLocation((uint)program, "uIgnoreAlpha");
            uLighting = glGetUniformLocation((uint)program, "uLighting");
            uLightDirection = glGetUniformLocation((uint)program, "uLightDirection");
            uFillDirection = glGetUniformLocation((uint)program, "uFillDirection");
            uHighlight = glGetUniformLocation((uint)program, "uHighlight");
            uFloorEnabled = glGetUniformLocation((uint)program, "uFloorEnabled");
            uGridPlane = glGetUniformLocation((uint)program, "uGridPlane");
            uFloorPoint = glGetUniformLocation((uint)program, "uFloorPoint");
            uFloorUp = glGetUniformLocation((uint)program, "uFloorUp");
            uGridScale = glGetUniformLocation((uint)program, "uGridScale");
            uCameraPosition = glGetUniformLocation((uint)program, "uCameraPosition");
        }

        int Compile(uint type, string source)
        {
            int shader = (int)glCreateShader(type);
            IntPtr text = Marshal.StringToHGlobalAnsi(source);
            try
            {
                IntPtr array = Marshal.AllocHGlobal(IntPtr.Size);
                try
                {
                    Marshal.WriteIntPtr(array, text);
                    glShaderSource((uint)shader, 1, array, IntPtr.Zero);
                }
                finally { Marshal.FreeHGlobal(array); }
            }
            finally { Marshal.FreeHGlobal(text); }
            glCompileShader((uint)shader);
            int compiled;
            glGetShaderiv((uint)shader, Gl.GL_COMPILE_STATUS, out compiled);
            if (compiled == 0)
            {
                var log = new StringBuilder(2048);
                int length;
                glGetShaderInfoLog((uint)shader, log.Capacity, out length, log);
                throw new InvalidOperationException("OpenGL shader compile failed: " + log);
            }
            return shader;
        }

        public string DescribeDevice()
        {
            if (!initialized) return "not initialized";
            return deviceDescription;
        }

        public RenderUploadStats UploadScene(RenderScene scene)
        {
            if (scene == null) throw new ArgumentNullException("scene");
            if (!initialized) Initialize();
            context.MakeCurrent();
            ReleaseScene();
            var watch = Stopwatch.StartNew();
            var stats = new RenderUploadStats();
            stats.Textures = scene.Textures.Count;
            stats.Materials = scene.Materials.Count;

            // GPU texture cache: one upload per texture, reused by every part and every frame.
            Stopwatch textureWatch = Stopwatch.StartNew();
            foreach (RenderTexture texture in scene.Textures)
            {
                int id;
                glGenTextures(1, out id);
                glBindTexture(Gl.GL_TEXTURE_2D, (uint)id);
                glPixelStorei(Gl.GL_UNPACK_ALIGNMENT, 1);
                int length = (texture.PixelsRgba == null ? 0 : texture.PixelsRgba.Length);
                IntPtr pixels = length > 0 ? Marshal.AllocHGlobal(length) : IntPtr.Zero;
                try
                {
                    if (length > 0) Marshal.Copy(texture.PixelsRgba, 0, pixels, length);
                    glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA8, texture.Width, texture.Height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, pixels);
                }
                finally { if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels); }
                glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
                glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
                int wrapS = texture.RepeatS ? (texture.MirrorS ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
                int wrapT = texture.RepeatT ? (texture.MirrorT ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
                glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, wrapS);
                glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, wrapT);
                glBindTexture(Gl.GL_TEXTURE_2D, 0);
                textureIds.Add(id);
                uploadedTextures.Add(texture);
                uploadedTextureBytes += (long)texture.Width * texture.Height * 4;
            }
            textureWatch.Stop();
            stats.TextureUploadMilliseconds = textureWatch.Elapsed.TotalMilliseconds;
            stats.TextureBytes = uploadedTextureBytes;

            foreach (RenderMaterial material in scene.Materials) materials.Add(ToGpuMaterial(material));

            Stopwatch geometryWatch = Stopwatch.StartNew();
            UploadSkeleton(scene.Skeleton, stats);

            // Persistent vertex and index buffers: uploaded once, reused for every camera frame.
            bool skinningAvailable = boneJointCount > 0;
            foreach (RenderPart part in scene.Parts)
            {
                if (part == null || part.Vertices == null || part.Indices == null || part.Indices.Length < 3) continue;
                int vertexCount = part.Vertices.Length;
                int influenceCount = 0;
                if (part.SkinJointIndices != null && part.SkinWeights != null && vertexCount > 0)
                {
                    if (part.SkinJointIndices.Length == vertexCount * 5 && part.SkinWeights.Length == vertexCount * 5) influenceCount = 5;
                    else if (part.SkinJointIndices.Length == vertexCount * 4 && part.SkinWeights.Length == vertexCount * 4) influenceCount = 4;
                }
                bool skinned = skinningAvailable && influenceCount >= 4;
                int[] allJoints = skinned ? new int[vertexCount * 5] : null;
                float[] allWeights = skinned ? new float[vertexCount * 5] : null;
                float[] vertices = new float[vertexCount * VertexStrideFloats];
                float[] restPositions = new float[vertexCount * 3];
                float[] lastUvs = new float[vertexCount * 2];
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                double sx = 0, sy = 0, sz = 0;
                for (int i = 0; i < vertexCount; i++)
                {
                    RenderVertex v = part.Vertices[i];
                    int o = i * VertexStrideFloats;
                    restPositions[i * 3] = v.Position.X; restPositions[i * 3 + 1] = v.Position.Y; restPositions[i * 3 + 2] = v.Position.Z;
                    lastUvs[i * 2] = v.Uv.X; lastUvs[i * 2 + 1] = v.Uv.Y;
                    vertices[o] = v.Position.X; vertices[o + 1] = v.Position.Y; vertices[o + 2] = v.Position.Z;
                    vertices[o + 3] = v.Normal.X; vertices[o + 4] = v.Normal.Y; vertices[o + 5] = v.Normal.Z;
                    vertices[o + 6] = v.Uv.X; vertices[o + 7] = v.Uv.Y;
                    vertices[o + 8] = v.Color.X; vertices[o + 9] = v.Color.Y; vertices[o + 10] = v.Color.Z; vertices[o + 11] = v.Color.W;
                    if (skinned)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            int j = part.SkinJointIndices[i * influenceCount + k];
                            float w = part.SkinWeights[i * influenceCount + k];
                            allJoints[i * 5 + k] = j; allWeights[i * 5 + k] = w;
                            vertices[o + 12 + k] = j;
                            vertices[o + 16 + k] = w;
                        }
                        int j5 = influenceCount > 4 ? part.SkinJointIndices[i * influenceCount + 4] : 0;
                        float w5 = influenceCount > 4 ? part.SkinWeights[i * influenceCount + 4] : 0f;
                        allJoints[i * 5 + 4] = j5; allWeights[i * 5 + 4] = w5;
                        vertices[o + 8] = j5; vertices[o + 9] = w5; vertices[o + 10] = 0f; vertices[o + 11] = 0f;
                    }
                    if (v.Position.X < minX) minX = v.Position.X; if (v.Position.X > maxX) maxX = v.Position.X;
                    if (v.Position.Y < minY) minY = v.Position.Y; if (v.Position.Y > maxY) maxY = v.Position.Y;
                    if (v.Position.Z < minZ) minZ = v.Position.Z; if (v.Position.Z > maxZ) maxZ = v.Position.Z;
                    sx += v.Position.X; sy += v.Position.Y; sz += v.Position.Z;
                }
                int vao = GlVertexArrayLifecycle.Create(glGenVertexArrays, glBindVertexArray);
                int vertexBuffer;
                glGenBuffers(1, out vertexBuffer);
                glBindBuffer(Gl.GL_ARRAY_BUFFER, (uint)vertexBuffer);
                Upload(vertices, Gl.GL_ARRAY_BUFFER, Gl.GL_STATIC_DRAW);
                int indexBuffer;
                glGenBuffers(1, out indexBuffer);
                glBindBuffer(Gl.GL_ELEMENT_ARRAY_BUFFER, (uint)indexBuffer);
                Upload(part.Indices, Gl.GL_ELEMENT_ARRAY_BUFFER, Gl.GL_STATIC_DRAW);
                glBindBuffer(Gl.GL_ARRAY_BUFFER, 0);
                // Element-array binding belongs to the VAO and remains attached here.
                glBindVertexArray((uint)gridVertexArray);
                // Bounding sphere for per-part frustum culling (static, computed once at upload).
                Vector3 boundsCenter = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
                float boundsRadius = 0f;
                for (int i = 0; i < vertexCount; i++)
                {
                    float d = Vector3.Distance(boundsCenter, part.Vertices[i].Position);
                    if (d > boundsRadius) boundsRadius = d;
                }
                var gpuPart = new GpuPart();
                gpuPart.VertexArray = vao; gpuPart.VertexBuffer = vertexBuffer; gpuPart.IndexBuffer = indexBuffer; gpuPart.IndexCount = part.Indices.Length;
                gpuPart.Material = part.Material; gpuPart.DoubleSided = part.DoubleSided; gpuPart.Visible = part.Visible;
                gpuPart.Skinned = skinned; gpuPart.Name = part.Name ?? "";
                gpuPart.VertexCount = vertexCount; gpuPart.BoundsCenter = boundsCenter; gpuPart.BoundsRadius = boundsRadius;
                gpuPart.Centroid = vertexCount > 0 ? new Vector3((float)(sx / vertexCount), (float)(sy / vertexCount), (float)(sz / vertexCount)) : boundsCenter;
                gpuPart.RestPositions = restPositions; gpuPart.LastUvs = lastUvs;
                if (skinned) { gpuPart.SkinJoints = allJoints; gpuPart.SkinWeights = allWeights; }
                gpuPart.Index = parts.Count; gpuPart.Indices = part.Indices;
                parts.Add(gpuPart);
                uploadedVertexBytes += (long)vertices.Length * 4;
                uploadedIndexBytes += (long)part.Indices.Length * 4;
                stats.Vertices += vertexCount;
                stats.Triangles += part.Indices.Length / 3;
            }
            geometryWatch.Stop();
            stats.GeometryUploadMilliseconds = geometryWatch.Elapsed.TotalMilliseconds;
            uploadedVertices = stats.Vertices;
            uploadedTriangles = stats.Triangles;
            stats.Parts = parts.Count;
            stats.VertexBufferBytes = uploadedVertexBytes;
            stats.IndexBufferBytes = uploadedIndexBytes;
            watch.Stop();
            stats.UploadMilliseconds = watch.Elapsed.TotalMilliseconds;
            loadedScene = scene;
            poseBonesCurrent = false;
            return stats;
        }

        // Incremental scene update (slice 3): applies changed materials, changed/added textures and
        // changed per-vertex UVs to the current GPU resources. Unchanged buffers and textures stay.
        // Falls back to a full UploadScene when the part structure differs from the uploaded scene.
        public RenderUploadStats UpdateScene(RenderScene scene)
        {
            if (scene == null) throw new ArgumentNullException("scene");
            if (!initialized) Initialize();
            context.MakeCurrent();
            bool structureOk = loadedScene != null && scene.Parts.Count == parts.Count;
            if (structureOk)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    RenderPart rp = scene.Parts[i];
                    GpuPart gp = parts[i];
                    if (rp == null || rp.Vertices == null || rp.Indices == null
                        || rp.Vertices.Length != gp.VertexCount || rp.Indices.Length != gp.IndexCount) { structureOk = false; break; }
                }
            }
            if (!structureOk) return UploadScene(scene);
            var watch = Stopwatch.StartNew();
            var stats = new RenderUploadStats();
            stats.Parts = parts.Count; stats.Materials = scene.Materials.Count; stats.Textures = scene.Textures.Count;
            int textureCount = scene.Textures.Count;
            for (int i = 0; i < textureCount; i++)
            {
                RenderTexture texture = scene.Textures[i];
                if (i >= textureIds.Count)
                {
                    int id = CreateTexture(texture);
                    textureIds.Add(id); uploadedTextures.Add(texture);
                    uploadedTextureBytes += (long)texture.Width * texture.Height * 4;
                    continue;
                }
                RenderTexture old = uploadedTextures[i];
                if (!ReferenceEquals(old, texture) || !ReferenceEquals(old.PixelsRgba, texture.PixelsRgba)
                    || old.Width != texture.Width || old.Height != texture.Height
                    || old.RepeatS != texture.RepeatS || old.RepeatT != texture.RepeatT
                    || old.MirrorS != texture.MirrorS || old.MirrorT != texture.MirrorT
                    || !String.Equals(old.Sha256 ?? "", texture.Sha256 ?? "", StringComparison.Ordinal))
                {
                    ApplyTextureData(textureIds[i], texture);
                    uploadedTextures[i] = texture;
                }
            }
            while (textureIds.Count > textureCount)
            {
                int last = textureIds.Count - 1;
                int id = textureIds[last];
                glDeleteTextures(1, ref id);
                textureIds.RemoveAt(last); uploadedTextures.RemoveAt(last);
            }
            for (int i = 0; i < scene.Materials.Count; i++)
            {
                if (i < materials.Count) CopyGpuMaterial(materials[i], scene.Materials[i]);
                else materials.Add(ToGpuMaterial(scene.Materials[i]));
            }
            while (materials.Count > scene.Materials.Count) materials.RemoveAt(materials.Count - 1);
            if (!ReferenceEquals(uploadedSkeleton, scene.Skeleton))
            {
                UploadSkeleton(scene.Skeleton, stats);
                poseBonesCurrent = false;
            }
            for (int i = 0; i < parts.Count; i++)
            {
                RenderPart rp = scene.Parts[i];
                GpuPart gp = parts[i];
                gp.Material = rp.Material; gp.Visible = rp.Visible; gp.DoubleSided = rp.DoubleSided; gp.Name = rp.Name ?? "";
                bool uvChanged = false;
                for (int k = 0; k < gp.VertexCount; k++)
                {
                    Vector2 uv = rp.Vertices[k].Uv;
                    if (gp.LastUvs[k * 2] != uv.X || gp.LastUvs[k * 2 + 1] != uv.Y)
                    {
                        gp.LastUvs[k * 2] = uv.X; gp.LastUvs[k * 2 + 1] = uv.Y;
                        uvChanged = true;
                    }
                }
                if (uvChanged)
                {
                    int needed = gp.VertexCount * VertexStrideFloats;
                    if (updateScratch == null || updateScratch.Length < needed) updateScratch = new float[needed];
                    float[] vertices = updateScratch;
                    for (int k = 0; k < gp.VertexCount; k++)
                    {
                        RenderVertex v = rp.Vertices[k];
                        int o = k * VertexStrideFloats;
                        vertices[o] = v.Position.X; vertices[o + 1] = v.Position.Y; vertices[o + 2] = v.Position.Z;
                        vertices[o + 3] = v.Normal.X; vertices[o + 4] = v.Normal.Y; vertices[o + 5] = v.Normal.Z;
                        vertices[o + 6] = v.Uv.X; vertices[o + 7] = v.Uv.Y;
                        vertices[o + 8] = v.Color.X; vertices[o + 9] = v.Color.Y; vertices[o + 10] = v.Color.Z; vertices[o + 11] = v.Color.W;
                        if (gp.Skinned && gp.SkinJoints != null && gp.SkinWeights != null)
                        {
                            for (int q = 0; q < 4; q++)
                            {
                                vertices[o + 12 + q] = gp.SkinJoints[k * 5 + q];
                                vertices[o + 16 + q] = gp.SkinWeights[k * 5 + q];
                            }
                            vertices[o + 8] = gp.SkinJoints[k * 5 + 4]; vertices[o + 9] = gp.SkinWeights[k * 5 + 4];
                            vertices[o + 10] = 0f; vertices[o + 11] = 0f;
                        }
                    }
                    glBindBuffer(Gl.GL_ARRAY_BUFFER, (uint)gp.VertexBuffer);
                    Upload(vertices, Gl.GL_ARRAY_BUFFER, Gl.GL_DYNAMIC_DRAW);
                    glBindBuffer(Gl.GL_ARRAY_BUFFER, 0);
                }
            }
            uploadedVertexBytes = 0; uploadedIndexBytes = 0;
            for (int i = 0; i < parts.Count; i++) { uploadedVertexBytes += (long)parts[i].VertexCount * VertexStrideFloats * 4; uploadedIndexBytes += (long)parts[i].IndexCount * 4; }
            stats.VertexBufferBytes = uploadedVertexBytes; stats.IndexBufferBytes = uploadedIndexBytes; stats.TextureBytes = uploadedTextureBytes;
            stats.Vertices = uploadedVertices; stats.Triangles = uploadedTriangles;
            loadedScene = scene;
            watch.Stop();
            stats.UploadMilliseconds = watch.Elapsed.TotalMilliseconds;
            return stats;
        }

        static GpuMaterial ToGpuMaterial(RenderMaterial material)
        {
            var gpu = new GpuMaterial();
            CopyGpuMaterial(gpu, material);
            return gpu;
        }

        static void CopyGpuMaterial(GpuMaterial gpu, RenderMaterial material)
        {
            gpu.Texture = material.Texture;
            gpu.Color = material.DiffuseColor;
            gpu.AlphaMode = material.AlphaMode;
            gpu.AlphaCutoff = material.AlphaCutoff;
            gpu.UvScaleX = material.UvScaleX; gpu.UvScaleY = material.UvScaleY;
            gpu.UvTranslateX = material.UvTranslateX; gpu.UvTranslateY = material.UvTranslateY;
            gpu.DoubleSided = material.DoubleSided;
            gpu.ApplyMaterial = material.ApplyMaterial;
            gpu.MaterialTint = new Vector4(material.MaterialR, material.MaterialG, material.MaterialB, 0f);
            gpu.ApplyAmbient = material.ApplyAmbient;
            gpu.AmbientTint = new Vector4(material.AmbientR, material.AmbientG, material.AmbientB, 0f);
            gpu.Emission = new Vector4(material.EmissionR, material.EmissionG, material.EmissionB, 0f);
            gpu.Specular = new Vector4(material.SpecularR, material.SpecularG, material.SpecularB, 0f);
            gpu.NativeAlpha = material.NativeAlpha;
            gpu.ApplyNativeOpacity = material.ApplyNativeOpacity;
            gpu.IntrinsicAlphaMode = material.IntrinsicAlphaMode;
        }

        int CreateTexture(RenderTexture texture)
        {
            int id;
            glGenTextures(1, out id);
            ApplyTextureData(id, texture);
            return id;
        }

        void ApplyTextureData(int id, RenderTexture texture)
        {
            glBindTexture(Gl.GL_TEXTURE_2D, (uint)id);
            glPixelStorei(Gl.GL_UNPACK_ALIGNMENT, 1);
            int length = (texture.PixelsRgba == null ? 0 : texture.PixelsRgba.Length);
            IntPtr pixels = length > 0 ? Marshal.AllocHGlobal(length) : IntPtr.Zero;
            try
            {
                if (length > 0) Marshal.Copy(texture.PixelsRgba, 0, pixels, length);
                glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA8, texture.Width, texture.Height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, pixels);
            }
            finally { if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels); }
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
            int wrapS = texture.RepeatS ? (texture.MirrorS ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
            int wrapT = texture.RepeatT ? (texture.MirrorT ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, wrapS);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, wrapT);
            glBindTexture(Gl.GL_TEXTURE_2D, 0);
        }

        void UploadedSkeletonCleanup()
        {
            if (boneTexture != 0)
            {
                int bone = boneTexture;
                glDeleteTextures(1, ref bone);
                boneTexture = 0;
            }
            boneJointCount = 0;
            activeBoneFloats = restBoneFloats;
        }

        void UploadSkeleton(RenderSkeleton skeleton, RenderUploadStats stats)
        {
            UploadedSkeletonCleanup();
            uploadedSkeleton = skeleton;
            boneJointCount = 0;
            activeBoneFloats = restBoneFloats;
            if (skeleton == null) return;
            Matrix4x4[] rest = skeleton.RestLocal;
            Matrix4x4[] inverse = skeleton.InverseBind;
            int[] parent = skeleton.Parent;
            if (rest == null || inverse == null || parent == null) return;
            int joints = rest.Length;
            if (joints <= 0 || inverse.Length < joints || parent.Length < joints || joints > maxTextureSize) return;
            // World matrices, parent before child (iterative chain, no recursion).
            Matrix4x4[] world = new Matrix4x4[joints];
            bool[] done = new bool[joints];
            int[] chain = new int[joints];
            for (int j = 0; j < joints; j++)
            {
                if (done[j]) continue;
                int chainCount = 0;
                int n = j;
                while (n >= 0 && n < joints && !done[n])
                {
                    chain[chainCount++] = n;
                    int p = parent[n];
                    if (p < 0 || p >= joints) break;
                    n = p;
                }
                for (int c = chainCount - 1; c >= 0; c--)
                {
                    int index = chain[c];
                    int p = parent[index];
                    Matrix4x4 local = rest[index];
                    world[index] = (p >= 0 && p < joints) ? Matrix4x4.Multiply(local, world[p]) : local;
                    done[index] = true;
                }
            }
            restBoneFloats = new float[joints * 16];
            poseBoneFloats = new float[joints * 16];
            for (int j = 0; j < joints; j++)
            {
                Matrix4x4 skin = Matrix4x4.Multiply(inverse[j], world[j]);
                WriteGlMatrix(skin, restBoneFloats, j * 16);
            }
            Array.Copy(restBoneFloats, poseBoneFloats, restBoneFloats.Length);
            int texture;
            glGenTextures(1, out texture);
            glBindTexture(Gl.GL_TEXTURE_2D, (uint)texture);
            glPixelStorei(Gl.GL_UNPACK_ALIGNMENT, 1);
            UploadFloatTexture(restBoneFloats, joints);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, Gl.GL_CLAMP_TO_EDGE);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, Gl.GL_CLAMP_TO_EDGE);
            glBindTexture(Gl.GL_TEXTURE_2D, 0);
            boneTexture = texture;
            boneJointCount = joints;
            activeBoneFloats = restBoneFloats;
            poseBonesCurrent = false;
        }

        void UploadFloatTexture(float[] floats, int joints)
        {
            GCHandle handle = GCHandle.Alloc(floats, GCHandleType.Pinned);
            try
            {
                glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA32F, 4, joints, 0, Gl.GL_RGBA, Gl.GL_FLOAT, handle.AddrOfPinnedObject());
            }
            finally { handle.Free(); }
        }

        // Writes one row-vector Matrix4x4 as 16 floats (rows in order). The shader reads one texel
        // per row and builds mat4(row0, row1, row2, row3), whose columns are the matrix rows, so
        // bone * vec4 acts as row-vector p * S.
        static void WriteGlMatrix(Matrix4x4 m, float[] target, int offset)
        {
            target[offset] = m.M11; target[offset + 1] = m.M12; target[offset + 2] = m.M13; target[offset + 3] = m.M14;
            target[offset + 4] = m.M21; target[offset + 5] = m.M22; target[offset + 6] = m.M23; target[offset + 7] = m.M24;
            target[offset + 8] = m.M31; target[offset + 9] = m.M32; target[offset + 10] = m.M33; target[offset + 11] = m.M34;
            target[offset + 12] = m.M41; target[offset + 13] = m.M42; target[offset + 14] = m.M43; target[offset + 15] = m.M44;
        }

        void BindBoneTextureUnit()
        {
            glActiveTexture(Gl.GL_TEXTURE1);
            glBindTexture(Gl.GL_TEXTURE_2D, (uint)boneTexture);
            glActiveTexture(Gl.GL_TEXTURE0);
        }

        void UploadPose(RenderPose pose)
        {
            if (boneTexture == 0 || boneJointCount <= 0) { activeBoneFloats = restBoneFloats; return; }
            bool valid = pose != null && pose.SkinMatrices != null && pose.SkinMatrices.Length == boneJointCount;
            if (valid)
            {
                for (int j = 0; j < boneJointCount; j++) WriteGlMatrix(pose.SkinMatrices[j], poseBoneFloats, j * 16);
                activeBoneFloats = poseBoneFloats;
            }
            else if (poseBonesCurrent)
            {
                Array.Copy(restBoneFloats, poseBoneFloats, restBoneFloats.Length);
                activeBoneFloats = restBoneFloats;
            }
            else
            {
                // Rest matrices are already in the bone texture from UploadSkeleton. Keep the bone
                // texture bound on unit 1: the vertex shader samples uBones (unit 1) during draw.
                activeBoneFloats = restBoneFloats;
                BindBoneTextureUnit();
                return;
            }
            // Upload on texture unit 1 while the bone texture is bound there; unit 0 may hold a
            // part texture and must not be overwritten by pose data.
            glActiveTexture(Gl.GL_TEXTURE1);
            glBindTexture(Gl.GL_TEXTURE_2D, (uint)boneTexture);
            UploadFloatTexture(poseBoneFloats, boneJointCount);
            glActiveTexture(Gl.GL_TEXTURE0);
            poseBonesCurrent = valid;
        }

        void Upload(Array data, uint target, uint usage)
        {
            GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                int bytes = Buffer.ByteLength(data);
                glBufferData(target, new IntPtr(bytes), handle.AddrOfPinnedObject(), usage);
            }
            finally { handle.Free(); }
        }

        static IntPtr OffsetPtr(int bytes) { return new IntPtr(bytes); }

        static int CompareMaterial(GpuPart a, GpuPart b) { return a.Material.CompareTo(b.Material); }

        // Returns one reusable RenderFrameResult per size. PixelsRgba is valid until the next
        // RenderFrame call; callers that keep a frame must copy it.
        public RenderFrameResult RenderFrame(RenderCamera camera, RenderFrameOptions options, RenderPose pose = null)
        {
            if (camera == null) throw new ArgumentNullException("camera");
            if (options == null) options = new RenderFrameOptions();
            if (!initialized) Initialize();
            if (loadedScene == null) throw new InvalidOperationException("UploadScene must be called before RenderFrame.");
            context.MakeCurrent();
            long startTicks = Stopwatch.GetTimestamp();
            int width = Math.Max(1, options.Width), height = Math.Max(1, options.Height);
            Stopwatch setupWatch = Stopwatch.StartNew();
            EnsureTarget(width, height);
            UploadPose(pose);
            setupWatch.Stop();

            RenderFrameResult result = reusableResult;
            result.FrameSetupMilliseconds = setupWatch.Elapsed.TotalMilliseconds;
            result.DrawMilliseconds = 0.0;
            result.ReadbackMilliseconds = 0.0;
            result.ReadbackCopyMilliseconds = 0.0;
            result.Width = width; result.Height = height;
            result.DrawCalls = 0; result.Triangles = 0; result.Vertices = 0;
            result.PartsDrawn = 0; result.PartsCulled = 0; result.PartsHidden = 0;
            result.HasVisibleGeometry = false;
            result.UsedIgnoreAlphaFallback = false; result.UsedNativeOpacityDisabledFallback = false;
            result.UsedTwoSidedFallback = false; result.UsedTurnedYawFallback = false;
            result.RenderAttempts = 0;
            RenderAttemptResult attempt = RenderChain(camera, options, pose, width, height, true, result);
            bool turned = false;
            if (!attempt.HasVisibleGeometry && options.FallbackTurnedYawWhenBlank)
            {
                double yaw, pitch, distance;
                if (CameraOrbit(camera, out yaw, out pitch, out distance) && Math.Abs(yaw - options.TurnedYaw) > 1e-9
                    && EdgeOnView(camera, width, height))
                {
                    RenderCamera turnedCamera = TurnCamera(camera, options.TurnedYaw, pitch, distance);
                    RenderAttemptResult turnedAttempt = RenderChain(turnedCamera, options, pose, width, height, false, result);
                    attempt = turnedAttempt;
                    if (turnedAttempt.HasVisibleGeometry) turned = true;
                }
            }
            result.DrawCalls = attempt.DrawCalls; result.Triangles = attempt.Triangles; result.Vertices = attempt.Vertices;
            result.PartsDrawn = attempt.PartsDrawn; result.PartsCulled = attempt.PartsCulled; result.PartsHidden = attempt.PartsHidden;
            result.HasVisibleGeometry = attempt.HasVisibleGeometry;
            result.UsedIgnoreAlphaFallback = attempt.IgnoredAlpha;
            result.UsedNativeOpacityDisabledFallback = attempt.DisabledNativeOpacity;
            result.UsedTwoSidedFallback = attempt.ForcedTwoSided;
            result.UsedTurnedYawFallback = turned;
            if (options.ReadbackTargetBgra == null) { result.PixelsRgba = topDown; result.PixelsBgra = null; }
            else { result.PixelsRgba = Array.Empty<byte>(); result.PixelsBgra = options.ReadbackTargetBgra; }
            result.CpuMilliseconds = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
            return result;
        }

        // Mirrors DqixModelRasterizer.RenderChain: normal, native-opacity off, ignore-alpha, then
        // the two-sided repeats. Each retry runs only when the previous frame stayed blank.
        RenderAttemptResult RenderChain(RenderCamera camera, RenderFrameOptions options, RenderPose pose,
            int width, int height, bool allowIgnoreAlphaFallback, RenderFrameResult finalResult)
        {
            bool ignoreAllowed = allowIgnoreAlphaFallback && options.FallbackIgnoreAlphaWhenBlank;
            bool usedNative;
            RenderAttemptResult attempt = RenderAttempt(camera, options, pose, width, height, false, false, false, out usedNative, finalResult);
            if (attempt.HasVisibleGeometry) return attempt;
            if (usedNative)
            {
                attempt = RenderAttempt(camera, options, pose, width, height, false, true, false, out usedNative, finalResult);
                if (attempt.HasVisibleGeometry) return attempt;
            }
            if (ignoreAllowed)
            {
                attempt = RenderAttempt(camera, options, pose, width, height, false, false, true, out usedNative, finalResult);
                if (attempt.HasVisibleGeometry) return attempt;
            }
            if (options.FallbackTwoSidedWhenBlank)
            {
                attempt = RenderAttempt(camera, options, pose, width, height, true, false, false, out usedNative, finalResult);
                if (attempt.HasVisibleGeometry) return attempt;
                if (usedNative)
                {
                    attempt = RenderAttempt(camera, options, pose, width, height, true, true, false, out usedNative, finalResult);
                    if (attempt.HasVisibleGeometry) return attempt;
                }
                if (ignoreAllowed)
                    attempt = RenderAttempt(camera, options, pose, width, height, true, false, true, out usedNative, finalResult);
            }
            return attempt;
        }

        static RenderAlphaMode EffectiveAlphaMode(GpuMaterial material, bool disableNativeOpacity, bool ignoreAlpha)
        {
            if (ignoreAlpha) return RenderAlphaMode.Opaque;
            if (disableNativeOpacity) return material.IntrinsicAlphaMode;
            return material.AlphaMode;
        }

        RenderAttemptResult RenderAttempt(RenderCamera camera, RenderFrameOptions options, RenderPose pose,
            int width, int height, bool forceTwoSided, bool disableNativeOpacity, bool ignoreAlpha,
            out bool usedNativeOpacity, RenderFrameResult finalResult)
        {
            long drawStartTicks = Stopwatch.GetTimestamp();
            usedNativeOpacity = false;
            finalResult.RenderAttempts++;
            var result = new RenderAttemptResult();
            result.IgnoredAlpha = ignoreAlpha; result.DisabledNativeOpacity = disableNativeOpacity; result.ForcedTwoSided = forceTwoSided;
            FrameBufferTarget fbo = target;
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, (uint)fbo.Framebuffer);
            glViewport(0, 0, width, height);
            glDisable(Gl.GL_CULL_FACE);
            glDisable(Gl.GL_BLEND);
            glEnable(Gl.GL_DEPTH_TEST);
            glDepthFunc(Gl.GL_LESS);
            glDepthMask(true);
            glPolygonMode(0x0408u, options.Wireframe ? 0x1B01u : 0x1B02u); // FRONT_AND_BACK: LINE or FILL
            glClearColor(options.BackgroundR / 255f, options.BackgroundG / 255f, options.BackgroundB / 255f, 1f);
            glClear(Gl.GL_COLOR_BUFFER_BIT | Gl.GL_DEPTH_BUFFER_BIT);

            Matrix4x4 view = Matrix4x4.CreateLookAt(camera.Position, camera.Target, camera.Up);
            float aspect = height > 0 ? width / (float)height : camera.Aspect;
            Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(
                Math.Max(1f, Math.Min(170f, camera.FieldOfViewYDegrees)) * (float)Math.PI / 180f, aspect,
                Math.Max(1e-5f, camera.Near), Math.Max(camera.Near + 1e-4f, camera.Far));
            Matrix4x4 mvp = view * projection;
            WriteGlMatrix(mvp, mvpArray, 0);

            glUseProgram((uint)program);
            glUniformMatrix4fv(uMvp, 1, false, mvpArray);
            glUniformMatrix4fv(uModel, 1, false, Identity);
            glUniform1i(uTexture, 0);
            glUniform1i(uBones, 1);
            glUniform1i(uBoneCount, boneJointCount);
            bool drawGridFloor = options.GridFloorEnabled && options.GridLineScale > 0f
                && !float.IsNaN(options.GridLineScale) && !float.IsInfinity(options.GridLineScale)
                && options.GridFloorUp.LengthSquared() > 1e-12f;
            glUniform1i(uFloorEnabled, drawGridFloor ? 1 : 0);
            glUniform4f(uFloorPoint, options.GridFloorPoint.X, options.GridFloorPoint.Y, options.GridFloorPoint.Z, 0f);
            glUniform4f(uFloorUp, options.GridFloorUp.X, options.GridFloorUp.Y, options.GridFloorUp.Z, 0f);
            glUniform1f(uGridScale, Math.Max(0.001f, options.GridLineScale));
            glUniform4f(uCameraPosition, camera.Position.X, camera.Position.Y, camera.Position.Z, 0f);
            glUniform4f(uLighting, options.Lighting ? 1f : 0f, options.Ambient, options.Fill, 0f);
            glUniform4f(uLightDirection, options.LightDirection.X, options.LightDirection.Y, options.LightDirection.Z, 0f);
            glUniform4f(uFillDirection, options.FillDirection.X, options.FillDirection.Y, options.FillDirection.Z, 0f);
            glActiveTexture(Gl.GL_TEXTURE0);
            BindBoneTextureUnit();

            if (drawGridFloor)
            {
                // Draw only the grid fragments; discard leaves the framebuffer transparent between lines.
                // It is behind model geometry, does not write depth, and is blended with the existing frame.
                glUniform1i(uGridPlane, 1);
                glUniform1i(uSkinned, 0);
                glPolygonMode(0x0408u, 0x1B02u);
                glEnable(Gl.GL_BLEND);
                glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
                glDepthMask(false);
                // The grid quad is synthesized from gl_VertexID and does not consume model
                // attributes. A model swap can have deleted the buffers still referenced by
                // enabled attribute arrays, so disable those arrays before this non-buffer draw.
                GlVertexArrayLifecycle.Bind(gridVertexArray, glBindVertexArray);
                glDrawArrays(Gl.GL_TRIANGLES, 0, 6);
                glDepthMask(true);
                glDisable(Gl.GL_BLEND);
                glUniform1i(uGridPlane, 0);
                glPolygonMode(0x0408u, options.Wireframe ? 0x1B01u : 0x1B02u);
                glBindVertexArray((uint)gridVertexArray);
            }

            FillFrustum(mvpArray);
            opaqueScratch.Clear();
            blendedScratch.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                GpuPart part = parts[i];
                GpuMaterial material = (part.Material >= 0 && part.Material < materials.Count) ? materials[part.Material] : null;
                if (material == null || !part.Visible) { result.PartsHidden++; continue; }
                RenderAlphaMode mode = EffectiveAlphaMode(material, disableNativeOpacity, ignoreAlpha);
                if (mode == RenderAlphaMode.Hidden) { result.PartsHidden++; continue; }
                if (!ignoreAlpha && !disableNativeOpacity && material.ApplyNativeOpacity) usedNativeOpacity = true;
                // Skinned parts move with the pose, so rest-pose bounds are not used for culling.
                if (!part.Skinned && !SphereInFrustum(part.BoundsCenter, part.BoundsRadius)) { result.PartsCulled++; continue; }
                bool blend = !ignoreAlpha && options.AlphaBlending && mode == RenderAlphaMode.Blend;
                if (blend) blendedScratch.Add(part);
                else opaqueScratch.Add(part);
            }
            if (opaqueScratch.Count > 1) opaqueScratch.Sort(CompareByMaterial);
            for (int i = 0; i < opaqueScratch.Count; i++)
                DrawPartOpaque(opaqueScratch[i], options, forceTwoSided, disableNativeOpacity, ignoreAlpha, result);
            if (blendedScratch.Count > 0)
            {
                glEnable(Gl.GL_BLEND);
                glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
                glDepthMask(false);
                DrawBlendedSorted(camera, options, forceTwoSided, disableNativeOpacity, ignoreAlpha, result, width, height);
                glDepthMask(true);
                glDisable(Gl.GL_BLEND);
            }
            glDisable(Gl.GL_CULL_FACE);
            glPolygonMode(0x0408u, 0x1B02u);
            finalResult.DrawMilliseconds += (Stopwatch.GetTimestamp() - drawStartTicks) * 1000.0 / Stopwatch.Frequency;
            // glReadPixels below is synchronous for this context and framebuffer. A separate
            // glFinish forces an extra full-pipeline drain and does not change the readback.
            Readback(width, height, options, result);
            finalResult.ReadbackMilliseconds += result.ReadbackMilliseconds;
            finalResult.ReadbackCopyMilliseconds += result.ReadbackCopyMilliseconds;
            return result;
        }

        void Readback(int width, int height, RenderFrameOptions options, RenderAttemptResult result)
        {
            int bytes = width * height * 4;
            byte[] targetBgra = options.ReadbackTargetBgra;
            if (targetBgra != null && targetBgra.Length != bytes)
                throw new ArgumentException("Readback target size does not match the frame.", "options");
            if (targetBgra == null && topDown.Length != bytes)
            {
                topDown = new byte[bytes];
                bottomUp = new byte[bytes];
            }
            if (targetBgra == null && readCapacity < bytes)
            {
                if (readBuffer != IntPtr.Zero) Marshal.FreeHGlobal(readBuffer);
                readBuffer = Marshal.AllocHGlobal(bytes);
                readCapacity = bytes;
            }
            glPixelStorei(Gl.GL_PACK_ALIGNMENT, 1);
            Stopwatch readbackWatch = Stopwatch.StartNew();
            if (targetBgra == null)
            {
                glReadPixels(0, 0, width, height, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, readBuffer);
            }
            else
            {
                GCHandle pinned = GCHandle.Alloc(targetBgra, GCHandleType.Pinned);
                try { glReadPixels(0, 0, width, height, Gl.GL_BGRA, Gl.GL_UNSIGNED_BYTE, pinned.AddrOfPinnedObject()); }
                finally { pinned.Free(); }
            }
            readbackWatch.Stop();
            result.ReadbackMilliseconds += readbackWatch.Elapsed.TotalMilliseconds;
            Stopwatch copyWatch = Stopwatch.StartNew();
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
            int stride = width * 4;
            byte[] pixels;
            if (targetBgra == null)
            {
                Marshal.Copy(readBuffer, bottomUp, 0, bytes);
                for (int y = 0; y < height; y++) Buffer.BlockCopy(bottomUp, (height - 1 - y) * stride, topDown, y * stride, stride);
                pixels = topDown;
            }
            else
            {
                if (rowSwap.Length != stride) rowSwap = new byte[stride];
                for (int y = 0; y < height / 2; y++)
                {
                    int top = y * stride, bottom = (height - 1 - y) * stride;
                    Buffer.BlockCopy(targetBgra, top, rowSwap, 0, stride);
                    Buffer.BlockCopy(targetBgra, bottom, targetBgra, top, stride);
                    Buffer.BlockCopy(rowSwap, 0, targetBgra, bottom, stride);
                }
                pixels = targetBgra;
            }
            // The frame output is opaque; blended draws must not lower alpha.
            for (int i = 3; i < bytes; i += 4) pixels[i] = 255;
            byte bgR = options.BackgroundR, bgG = options.BackgroundG, bgB = options.BackgroundB;
            bool visible = false;
            for (int i = 0; i < bytes; i += 4)
            {
                bool different = targetBgra == null
                    ? pixels[i] != bgR || pixels[i + 1] != bgG || pixels[i + 2] != bgB
                    : pixels[i] != bgB || pixels[i + 1] != bgG || pixels[i + 2] != bgR;
                if (different) { visible = true; break; }
            }
            result.HasVisibleGeometry = visible;
            copyWatch.Stop();
            result.ReadbackCopyMilliseconds += copyWatch.Elapsed.TotalMilliseconds;
        }
        // Software-equivalent blank-model checks and turned camera (radians, same orbit as
        // RenderCamera.FromOrbit / DqixModelCamera).
        static bool CameraOrbit(RenderCamera camera, out double yaw, out double pitch, out double distance)
        {
            double rx = camera.Position.X - camera.Target.X;
            double ry = camera.Position.Y - camera.Target.Y;
            double rz = camera.Position.Z - camera.Target.Z;
            distance = Math.Sqrt(rx * rx + ry * ry + rz * rz);
            yaw = 0; pitch = 0;
            if (distance <= 1e-12) return false;
            pitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, ry / distance)));
            yaw = Math.Atan2(rx, rz);
            return true;
        }

        static RenderCamera TurnCamera(RenderCamera camera, double turnedYaw, double pitch, double distance)
        {
            var turned = new RenderCamera();
            turned.Target = camera.Target; turned.Up = camera.Up;
            turned.FieldOfViewYDegrees = camera.FieldOfViewYDegrees;
            turned.Near = camera.Near; turned.Far = camera.Far; turned.Aspect = camera.Aspect;
            double cosPitch = Math.Cos(pitch);
            turned.Position = new Vector3(
                (float)(camera.Target.X + Math.Sin(turnedYaw) * cosPitch * distance),
                (float)(camera.Target.Y + Math.Sin(pitch) * distance),
                (float)(camera.Target.Z + Math.Cos(turnedYaw) * cosPitch * distance));
            return turned;
        }

        void WorldPoint(GpuPart part, int index, out double x, out double y, out double z)
        {
            float[] pos = part.RestPositions;
            x = pos[index * 3]; y = pos[index * 3 + 1]; z = pos[index * 3 + 2];
            if (!part.Skinned || part.SkinJoints == null || part.SkinWeights == null) return;
            if (boneJointCount <= 0 || activeBoneFloats == null || activeBoneFloats.Length < boneJointCount * 16) return;
            double wx = 0, wy = 0, wz = 0;
            for (int k = 0; k < 5; k++)
            {
                float w = part.SkinWeights[index * 5 + k];
                if (w <= 0) continue;
                int joint = part.SkinJoints[index * 5 + k];
                if (joint < 0 || joint >= boneJointCount) continue;
                int o = joint * 16;
                double px = pos[index * 3], py = pos[index * 3 + 1], pz = pos[index * 3 + 2];
                double bx = px * activeBoneFloats[o] + py * activeBoneFloats[o + 4] + pz * activeBoneFloats[o + 8] + activeBoneFloats[o + 12];
                double by = px * activeBoneFloats[o + 1] + py * activeBoneFloats[o + 5] + pz * activeBoneFloats[o + 9] + activeBoneFloats[o + 13];
                double bz = px * activeBoneFloats[o + 2] + py * activeBoneFloats[o + 6] + pz * activeBoneFloats[o + 10] + activeBoneFloats[o + 14];
                wx += w * bx; wy += w * by; wz += w * bz;
            }
            x = wx; y = wy; z = wz;
        }

        bool EdgeOnView(RenderCamera camera, int width, int height)
        {
            double ex = camera.Position.X, ey = camera.Position.Y, ez = camera.Position.Z;
            double fx = camera.Target.X - ex, fy = camera.Target.Y - ey, fz = camera.Target.Z - ez;
            double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (fl < 1e-18) { fx = 0; fy = 0; fz = 1; } else { fx /= fl; fy /= fl; fz /= fl; }
            double rx = fy * 0 - fz * 1, ry = fz * 0 - fx * 0, rz = fx * 1 - fy * 0;
            // right = cross(forward, (0,1,0)) = (-fz, 0, fx)
            rx = -fz; ry = 0; rz = fx;
            double rl = Math.Sqrt(rx * rx + rz * rz);
            if (rl < 1e-18) { rx = 1; ry = 0; rz = 0; } else { rx /= rl; rz /= rl; }
            double ux = ry * fz - rz * fy, uy = rz * fx - rx * fz, uz = rx * fy - ry * fx;
            double ul = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (ul > 1e-18) { ux /= ul; uy /= ul; uz /= ul; }
            double tanHalf = Math.Tan(Math.Max(1.0, Math.Min(170.0, camera.FieldOfViewYDegrees)) * Math.PI / 360.0);
            double aspect = height > 0 ? width / (double)height : 1.0;
            double near = Math.Max(1e-5, camera.Near);
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            int seen = 0;
            for (int pi = 0; pi < parts.Count; pi++)
            {
                GpuPart part = parts[pi];
                if (!part.Visible || part.Indices == null || part.VertexCount <= 0) continue;
                int[] indices = part.Indices;
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
                    if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.VertexCount || i1 >= part.VertexCount || i2 >= part.VertexCount) continue;
                    double x0, y0, z0, x1, y1, z1, x2, y2, z2;
                    WorldPoint(part, i0, out x0, out y0, out z0);
                    WorldPoint(part, i1, out x1, out y1, out z1);
                    WorldPoint(part, i2, out x2, out y2, out z2);
                    double e1x = x1 - x0, e1y = y1 - y0, e1z = z1 - z0;
                    double e2x = x2 - x0, e2y = y2 - y0, e2z = z2 - z0;
                    double nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
                    if (nx * nx + ny * ny + nz * nz < 1e-18) continue;
                    bool skip = false;
                    for (int k = 0; k < 3; k++)
                    {
                        double px = k == 0 ? x0 : (k == 1 ? x1 : x2);
                        double py = k == 0 ? y0 : (k == 1 ? y1 : y2);
                        double pz = k == 0 ? z0 : (k == 1 ? z1 : z2);
                        double dx = px - ex, dy = py - ey, dz = pz - ez;
                        double vz = dx * fx + dy * fy + dz * fz;
                        if (vz < near) { skip = true; break; }
                        double vx = dx * rx + dy * ry + dz * rz;
                        double vy = dx * ux + dy * uy + dz * uz;
                        double denom = vz * tanHalf;
                        double ndcX = (vx / aspect) / denom;
                        double ndcY = vy / denom;
                        double sx = (ndcX * 0.5 + 0.5) * width;
                        double sy = (0.5 - ndcY * 0.5) * height;
                        if (sx < minX) minX = sx; if (sx > maxX) maxX = sx;
                        if (sy < minY) minY = sy; if (sy > maxY) maxY = sy;
                    }
                    if (!skip) seen++;
                }
            }
            if (seen == 0) return false;
            double w = maxX - minX, h = maxY - minY;
            return (w <= 1.0 || h <= 1.0) && Math.Max(w, h) > 1.0;
        }

        // Six clip-space planes from the row-vector view-projection matrix (column i = (M1i, M2i, M3i, M4i)).
        void FillFrustum(float[] m)
        {
            // columns of the row-vector matrix
            float c1x = m[0], c1y = m[4], c1z = m[8], c1w = m[12];
            float c2x = m[1], c2y = m[5], c2z = m[9], c2w = m[13];
            float c3x = m[2], c3y = m[6], c3z = m[10], c3w = m[14];
            float c4x = m[3], c4y = m[7], c4z = m[11], c4w = m[15];
            SetPlane(0, c4x + c1x, c4y + c1y, c4z + c1z, c4w + c1w);
            SetPlane(1, c4x - c1x, c4y - c1y, c4z - c1z, c4w - c1w);
            SetPlane(2, c4x + c2x, c4y + c2y, c4z + c2z, c4w + c2w);
            SetPlane(3, c4x - c2x, c4y - c2y, c4z - c2z, c4w - c2w);
            SetPlane(4, c3x, c3y, c3z, c3w);
            SetPlane(5, c4x - c3x, c4y - c3y, c4z - c3z, c4w - c3w);
        }

        void SetPlane(int index, float x, float y, float z, float w)
        {
            float[] p = frustum[index];
            p[0] = x; p[1] = y; p[2] = z; p[3] = w;
        }

        bool SphereInFrustum(Vector3 center, float radius)
        {
            for (int i = 0; i < 6; i++)
            {
                float[] p = frustum[i];
                float length = (float)Math.Sqrt(p[0] * p[0] + p[1] * p[1] + p[2] * p[2]);
                if (length < 1e-12f) continue;
                float distance = p[0] * center.X + p[1] * center.Y + p[2] * center.Z + p[3];
                if (distance < -radius * length) return false;
            }
            return true;
        }

        void BindPartState(GpuPart part, GpuMaterial material, RenderFrameOptions options, bool blended,
            bool forceTwoSided, bool disableNativeOpacity, bool ignoreAlpha)
        {
            if (options.HonorDoubleSided && !forceTwoSided && !part.DoubleSided)
            {
                glEnable(Gl.GL_CULL_FACE);
                glCullFace(Gl.GL_BACK);
                glFrontFace(Gl.GL_CCW);
            }
            else glDisable(Gl.GL_CULL_FACE);
            GlVertexArrayLifecycle.Bind(part.VertexArray, glBindVertexArray);
            glBindBuffer(Gl.GL_ARRAY_BUFFER, (uint)part.VertexBuffer);
            glBindBuffer(Gl.GL_ELEMENT_ARRAY_BUFFER, (uint)part.IndexBuffer);
            const int stride = VertexStrideFloats * 4;
            glEnableVertexAttribArray(0);
            glVertexAttribPointer(0, 3, Gl.GL_FLOAT, false, stride, OffsetPtr(0));
            glEnableVertexAttribArray(1);
            glVertexAttribPointer(1, 3, Gl.GL_FLOAT, false, stride, OffsetPtr(12));
            glEnableVertexAttribArray(2);
            glVertexAttribPointer(2, 2, Gl.GL_FLOAT, false, stride, OffsetPtr(24));
            glEnableVertexAttribArray(3);
            glVertexAttribPointer(3, 4, Gl.GL_FLOAT, false, stride, OffsetPtr(32));
            glEnableVertexAttribArray(4);
            glVertexAttribPointer(4, 4, Gl.GL_FLOAT, false, stride, OffsetPtr(48));
            glEnableVertexAttribArray(5);
            glVertexAttribPointer(5, 4, Gl.GL_FLOAT, false, stride, OffsetPtr(64));

            bool useTexture = options.DrawTextured && material.Texture >= 0 && material.Texture < textureIds.Count;
            if (useTexture)
            {
                glBindTexture(Gl.GL_TEXTURE_2D, (uint)textureIds[material.Texture]);
                glUniform1i(uUseTexture, 1);
            }
            else glUniform1i(uUseTexture, 0);
            float colorAlpha = (ignoreAlpha || disableNativeOpacity) ? 1f : material.Color.W;
            glUniform4f(uColor, material.Color.X, material.Color.Y, material.Color.Z, colorAlpha);
            RenderAlphaMode mode = EffectiveAlphaMode(material, disableNativeOpacity, ignoreAlpha);
            int glMode = 0;
            if (!ignoreAlpha)
            {
                if (mode == RenderAlphaMode.Mask) glMode = 1;
                else if (mode == RenderAlphaMode.Blend && options.AlphaBlending) glMode = 2;
            }
            glUniform1i(uAlphaMode, glMode);
            glUniform1f(uAlphaCutoff, material.AlphaCutoff);
            glUniform1i(uApplyMaterial, material.ApplyMaterial ? 1 : 0);
            glUniform4f(uMaterialTint, material.MaterialTint.X, material.MaterialTint.Y, material.MaterialTint.Z, 0f);
            glUniform1i(uApplyAmbient, material.ApplyAmbient ? 1 : 0);
            glUniform4f(uAmbientTint, material.AmbientTint.X, material.AmbientTint.Y, material.AmbientTint.Z, 0f);
            glUniform4f(uEmission, material.Emission.X, material.Emission.Y, material.Emission.Z, 0f);
            glUniform4f(uSpecular, material.Specular.X, material.Specular.Y, material.Specular.Z, 0f);
            glUniform1i(uApplyNativeOpacity, (!ignoreAlpha && !disableNativeOpacity && material.ApplyNativeOpacity) ? 1 : 0);
            glUniform1i(uNativeAlpha, material.NativeAlpha);
            glUniform1i(uIgnoreAlpha, ignoreAlpha ? 1 : 0);
            // Texture transforms remain per-part, including for parts that share a material.
            glUniform4f(uUvTransform, material.UvScaleX, material.UvScaleY, material.UvTranslateX, material.UvTranslateY);
            glUniform1i(uSkinned, part.Skinned ? 1 : 0);
            bool highlight = options.HighlightPart == part.Index;
            glUniform4f(uHighlight, options.HighlightColor.X, options.HighlightColor.Y, options.HighlightColor.Z, highlight ? 1f : 0f);
        }

        void DrawPartOpaque(GpuPart part, RenderFrameOptions options, bool forceTwoSided, bool disableNativeOpacity,
            bool ignoreAlpha, RenderAttemptResult result)
        {
            GpuMaterial material = materials[part.Material];
            BindPartState(part, material, options, false, forceTwoSided, disableNativeOpacity, ignoreAlpha);
            glDrawElements(Gl.GL_TRIANGLES, part.IndexCount, Gl.GL_UNSIGNED_INT, IntPtr.Zero);
            result.DrawCalls++;
            result.PartsDrawn++;
            result.Triangles += part.IndexCount / 3;
            result.Vertices += part.VertexCount;
        }

        void ComputePartViewZ(GpuPart part, double ex, double ey, double ez, double fx, double fy, double fz)
        {
            int n = part.VertexCount;
            if (sortViewZ.Length < n) sortViewZ = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x, y, z;
                WorldPoint(part, i, out x, out y, out z);
                sortViewZ[i] = (x - ex) * fx + (y - ey) * fy + (z - ez) * fz;
            }
        }

        // Global per-triangle alpha ordering, matching DqixModelRasterizer.AlphaDepthOrder:
        // far-to-near by average view-space Z, tie-break part index then triangle index. Each
        // blended part's index buffer receives its triangles in that global order; runs of the
        // same part draw with one glDrawElements each, preserving the interleaving across parts.
        void DrawBlendedSorted(RenderCamera camera, RenderFrameOptions options, bool forceTwoSided,
            bool disableNativeOpacity, bool ignoreAlpha, RenderAttemptResult result, int width, int height)
        {
            double ex = camera.Position.X, ey = camera.Position.Y, ez = camera.Position.Z;
            double fx = camera.Target.X - ex, fy = camera.Target.Y - ey, fz = camera.Target.Z - ez;
            double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (fl < 1e-18) { fx = 0; fy = 0; fz = 1; } else { fx /= fl; fy /= fl; fz /= fl; }

            int used = 0;
            for (int i = 0; i < blendedScratch.Count; i++)
            {
                GpuPart part = blendedScratch[i];
                ComputePartViewZ(part, ex, ey, ez, fx, fy, fz);
                part.SortedCursor = 0;
                part.CountedInAlpha = false;
                if (part.SortedIndices == null || part.SortedIndices.Length != part.IndexCount) part.SortedIndices = new int[part.IndexCount];
                int[] indices = part.Indices;
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
                    if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.VertexCount || i1 >= part.VertexCount || i2 >= part.VertexCount) continue;
                    double depth = (sortViewZ[i0] + sortViewZ[i1] + sortViewZ[i2]) / 3.0;
                    int slot = used++;
                    AlphaTriangle tri;
                    if (slot < alphaScratch.Count) tri = alphaScratch[slot];
                    else { tri = new AlphaTriangle(); alphaScratch.Add(tri); }
                    tri.PartIndex = part.Index; tri.TriIndex = t; tri.Depth = depth;
                }
            }
            if (used == 0) return;
            alphaScratch.Sort(0, used, CompareAlphaTriangles);
            for (int k = 0; k < used; k++)
            {
                AlphaTriangle tri = alphaScratch[k];
                GpuPart part = parts[tri.PartIndex];
                int[] src = part.Indices;
                int t = tri.TriIndex;
                int w = part.SortedCursor;
                part.SortedIndices[w] = src[t]; part.SortedIndices[w + 1] = src[t + 1]; part.SortedIndices[w + 2] = src[t + 2];
                part.SortedCursor = w + 3;
            }
            for (int i = 0; i < blendedScratch.Count; i++)
            {
                GpuPart part = blendedScratch[i];
                GlVertexArrayLifecycle.Bind(part.VertexArray, glBindVertexArray);
                glBindBuffer(Gl.GL_ELEMENT_ARRAY_BUFFER, (uint)part.IndexBuffer);
                Upload(part.SortedIndices, Gl.GL_ELEMENT_ARRAY_BUFFER, Gl.GL_DYNAMIC_DRAW);
                part.SortedCursor = 0;
            }
            glBindVertexArray((uint)gridVertexArray);
            int cursor = 0;
            while (cursor < used)
            {
                int partIndex = alphaScratch[cursor].PartIndex;
                int run = 1;
                while (cursor + run < used && alphaScratch[cursor + run].PartIndex == partIndex) run++;
                GpuPart part = parts[partIndex];
                GpuMaterial material = materials[part.Material];
                if (!part.CountedInAlpha)
                {
                    part.CountedInAlpha = true;
                    result.PartsDrawn++;
                    result.Vertices += part.VertexCount;
                }
                BindPartState(part, material, options, true, forceTwoSided, disableNativeOpacity, ignoreAlpha);
                glDrawElements(Gl.GL_TRIANGLES, run * 3, Gl.GL_UNSIGNED_INT, OffsetPtr(part.SortedCursor * 4));
                part.SortedCursor += run * 3;
                result.DrawCalls++;
                result.Triangles += run;
                cursor += run;
            }
        }

        FrameBufferTarget EnsureTarget(int width, int height)
        {
            if (target != null && target.Width == width && target.Height == height) return target;
            ReleaseTarget();
            var fbo = new FrameBufferTarget { Width = width, Height = height };
            int color;
            glGenTextures(1, out color);
            glBindTexture(Gl.GL_TEXTURE_2D, (uint)color);
            glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA8, width, height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, IntPtr.Zero);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
            glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
            glBindTexture(Gl.GL_TEXTURE_2D, 0);
            int depth;
            glGenRenderbuffers(1, out depth);
            glBindRenderbuffer(Gl.GL_RENDERBUFFER, (uint)depth);
            glRenderbufferStorage(Gl.GL_RENDERBUFFER, Gl.GL_DEPTH_COMPONENT24, width, height);
            glBindRenderbuffer(Gl.GL_RENDERBUFFER, 0);
            int framebuffer;
            glGenFramebuffers(1, out framebuffer);
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, (uint)framebuffer);
            glFramebufferTexture2D(Gl.GL_FRAMEBUFFER, Gl.GL_COLOR_ATTACHMENT0, Gl.GL_TEXTURE_2D, (uint)color, 0);
            glFramebufferRenderbuffer(Gl.GL_FRAMEBUFFER, Gl.GL_DEPTH_ATTACHMENT, Gl.GL_RENDERBUFFER, (uint)depth);
            glDrawBuffer(Gl.GL_COLOR_ATTACHMENT0);
            uint status = glCheckFramebufferStatus(Gl.GL_FRAMEBUFFER);
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
            if (status != Gl.GL_FRAMEBUFFER_COMPLETE)
            {
                DeleteFrameBuffer(framebuffer, color, depth);
                throw new InvalidOperationException("Offscreen framebuffer is incomplete: 0x" + status.ToString("X"));
            }
            fbo.Framebuffer = framebuffer; fbo.ColorTexture = color; fbo.DepthRenderbuffer = depth;
            target = fbo;
            return target;
        }

        void DeleteFrameBuffer(int framebuffer, int color, int depth)
        {
            if (framebuffer != 0) glDeleteFramebuffers(1, ref framebuffer);
            if (color != 0) glDeleteTextures(1, ref color);
            if (depth != 0) glDeleteRenderbuffers(1, ref depth);
        }

        void ReleaseTarget()
        {
            if (target == null) return;
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
            DeleteFrameBuffer(target.Framebuffer, target.ColorTexture, target.DepthRenderbuffer);
            target = null;
        }

        public void ReleaseScene()
        {
            if (initialized && context != null)
            {
                try { context.MakeCurrent(); } catch (Exception) { }
            }
            if (gridVertexArray != 0) glBindVertexArray((uint)gridVertexArray);
            for (int i = 0; i < parts.Count; i++)
            {
                GpuPart part = parts[i];
                int vertex = part.VertexBuffer, index = part.IndexBuffer, vao = part.VertexArray;
                if (vertex != 0) glDeleteBuffers(1, ref vertex);
                if (index != 0) glDeleteBuffers(1, ref index);
                if (vao != 0) glDeleteVertexArrays(1, ref vao);
            }
            parts.Clear();
            materials.Clear();
            for (int i = 0; i < textureIds.Count; i++)
            {
                int texture = textureIds[i];
                glDeleteTextures(1, ref texture);
            }
            textureIds.Clear();
            uploadedTextures.Clear();
            if (boneTexture != 0)
            {
                int bone = boneTexture;
                glDeleteTextures(1, ref bone);
                boneTexture = 0;
            }
            boneJointCount = 0;
            uploadedSkeleton = null;
            restBoneFloats = new float[0];
            poseBoneFloats = new float[0];
            activeBoneFloats = restBoneFloats;
            poseBonesCurrent = false;
            loadedScene = null;
            uploadedVertexBytes = uploadedIndexBytes = uploadedTextureBytes = 0;
            uploadedVertices = uploadedTriangles = 0;
        }

        public void Dispose()
        {
            try { ReleaseScene(); } catch (Exception) { }
            try { ReleaseTarget(); } catch (Exception) { }
            if (program != 0 && glDeleteProgram != null) { try { glDeleteProgram((uint)program); } catch (Exception) { } }
            program = 0;
            if (gridVertexArray != 0 && glDeleteVertexArrays != null) { try { glDeleteVertexArrays(1, ref gridVertexArray); } catch (Exception) { } }
            gridVertexArray = 0;
            if (context != null) { context.Dispose(); context = null; }
            if (readBuffer != IntPtr.Zero) { try { Marshal.FreeHGlobal(readBuffer); } catch (Exception) { } readBuffer = IntPtr.Zero; readCapacity = 0; }
            bottomUp = new byte[0]; topDown = new byte[0];
            initialized = false;
        }
    }
}
