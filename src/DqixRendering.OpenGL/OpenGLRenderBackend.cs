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
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dqix.Rendering;

namespace Dqix.Rendering.OpenGL
{
    public sealed class OpenGLRenderBackend : IRenderBackend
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
out vec2 vUv;
out vec4 vColor;
void main() {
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
        position = skinned;
    }
    vUv = vec2(aUv.x * uUvTransform.x + uUvTransform.z, aUv.y * uUvTransform.y + uUvTransform.w);
    vColor = aColor;
    gl_Position = uMvp * (uModel * position);
}";

        const string FragmentShaderSource = @"#version 330 core
in vec2 vUv;
in vec4 vColor;
uniform sampler2D uTexture;
uniform int uUseTexture;
uniform vec4 uColor;
uniform int uAlphaMode;
uniform float uAlphaCutoff;
out vec4 fragColor;
void main() {
    vec4 texel = uUseTexture != 0 ? texture(uTexture, vUv) : vec4(1.0, 1.0, 1.0, 1.0);
    vec4 color = texel * uColor * vColor;
    if (uAlphaMode == 1 && color.a < uAlphaCutoff) discard;
    if (uAlphaMode == 3) discard;
    fragColor = color;
}";

        const int VertexStrideFloats = 20;

        sealed class GpuPart
        {
            public int VertexBuffer, IndexBuffer, IndexCount;
            public int Material;
            public bool DoubleSided;
            public bool Visible = true;
            public bool Skinned;
            public string Name;
            public int VertexCount;
            public Vector3 BoundsCenter;
            public float BoundsRadius;
            public Vector3 Centroid;
            public float SortDepth;
        }

        sealed class GpuMaterial
        {
            public int Texture;
            public Vector4 Color;
            public RenderAlphaMode AlphaMode;
            public float AlphaCutoff;
            public float UvScaleX = 1f, UvScaleY = 1f, UvTranslateX, UvTranslateY;
            public bool DoubleSided;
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
        int uMvp, uModel, uUvTransform, uTexture, uUseTexture, uColor, uAlphaMode, uAlphaCutoff;
        int uBones, uSkinned, uBoneCount;
        RenderScene loadedScene;
        long uploadedVertexBytes, uploadedIndexBytes, uploadedTextureBytes;
        int uploadedTriangles, uploadedVertices;

        // Skeletal skinning state: bone matrices live in a 4 x jointCount RGBA32F texture.
        int boneTexture;
        int boneJointCount;
        float[] restBoneFloats = new float[0];
        float[] poseBoneFloats = new float[0];
        bool poseBonesCurrent;
        int maxTextureSize = 1024;

        // Reusable per-frame scratch (the backend is thread-affine). No frame allocates pixel or
        // scratch buffers after the first frame of a given size.
        RenderFrameResult reusableResult = new RenderFrameResult();
        byte[] bottomUp = new byte[0];
        byte[] topDown = new byte[0];
        IntPtr readBuffer = IntPtr.Zero;
        int readCapacity;
        readonly List<GpuPart> opaqueScratch = new List<GpuPart>();
        readonly List<GpuPart> blendedScratch = new List<GpuPart>();
        readonly float[][] frustum = new float[6][];
        readonly float[] mvpArray = new float[16];
        static readonly float[] Identity = { 1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1 };
        static readonly Comparison<GpuPart> CompareByMaterial = CompareMaterial;
        static readonly Comparison<GpuPart> CompareByDepth = CompareDepth;

        Gl.ActiveTexture glActiveTexture;
        Gl.GenBuffers glGenBuffers;
        Gl.BindBuffer glBindBuffer;
        Gl.BufferData glBufferData;
        Gl.DeleteBuffers glDeleteBuffers;
        Gl.EnableVertexAttribArray glEnableVertexAttribArray;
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

        public OpenGLRenderBackend()
        {
            for (int i = 0; i < frustum.Length; i++) frustum[i] = new float[4];
        }

        public string Name { get { return "OpenGL 3.3 (offscreen WGL)"; } }
        public RenderBackendKind Kind { get { return RenderBackendKind.OpenGL; } }
        public bool IsInitialized { get { return initialized; } }
        public bool HasScene { get { return loadedScene != null; } }
        // Joints actually uploaded for the current scene (0 when the scene has no skeleton).
        public int BoneCount { get { return boneJointCount; } }

        // Context seam: Windows uses the hidden-window WGL context. The Linux design target is an
        // EGL implementation of IGlContext (see docs/workbench/rendering-egl-design-2026-12-29.md);
        // it is not built or executed yet.
        static IGlContext CreateContext()
        {
            return new WglContext();
        }

        static T Load<T>(IGlContext ctx, string name) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(ctx.GetProc(name), typeof(T));
        }

        public void Initialize()
        {
            if (initialized) return;
            context = CreateContext();
            context.Create();
            try
            {
                glActiveTexture = Load<Gl.ActiveTexture>(context, "glActiveTexture");
                glGenBuffers = Load<Gl.GenBuffers>(context, "glGenBuffers");
                glBindBuffer = Load<Gl.BindBuffer>(context, "glBindBuffer");
                glBufferData = Load<Gl.BufferData>(context, "glBufferData");
                glDeleteBuffers = Load<Gl.DeleteBuffers>(context, "glDeleteBuffers");
                glEnableVertexAttribArray = Load<Gl.EnableVertexAttribArray>(context, "glEnableVertexAttribArray");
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

                BuildProgram();
                Gl.glGetIntegerv(Gl.GL_MAX_TEXTURE_SIZE, out maxTextureSize);
                if (maxTextureSize <= 0) maxTextureSize = 1024;
                initialized = true;
                deviceDescription = "OpenGL " + Gl.String(Gl.GL_VERSION) + " | GLSL " + Gl.String(Gl.GL_SHADING_LANGUAGE_VERSION)
                    + " | vendor " + Gl.String(Gl.GL_VENDOR) + " | renderer " + Gl.String(Gl.GL_RENDERER);
            }
            catch
            {
                Dispose();
                throw;
            }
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
            foreach (RenderTexture texture in scene.Textures)
            {
                int id;
                Gl.glGenTextures(1, out id);
                Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)id);
                Gl.glPixelStorei(Gl.GL_UNPACK_ALIGNMENT, 1);
                int length = (texture.PixelsRgba == null ? 0 : texture.PixelsRgba.Length);
                IntPtr pixels = length > 0 ? Marshal.AllocHGlobal(length) : IntPtr.Zero;
                try
                {
                    if (length > 0) Marshal.Copy(texture.PixelsRgba, 0, pixels, length);
                    Gl.glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA8, texture.Width, texture.Height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, pixels);
                }
                finally { if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels); }
                Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
                Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
                int wrapS = texture.RepeatS ? (texture.MirrorS ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
                int wrapT = texture.RepeatT ? (texture.MirrorT ? Gl.GL_MIRRORED_REPEAT : Gl.GL_REPEAT) : Gl.GL_CLAMP_TO_EDGE;
                Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, wrapS);
                Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, wrapT);
                Gl.glBindTexture(Gl.GL_TEXTURE_2D, 0);
                textureIds.Add(id);
                uploadedTextureBytes += (long)texture.Width * texture.Height * 4;
            }
            stats.TextureBytes = uploadedTextureBytes;

            foreach (RenderMaterial material in scene.Materials)
            {
                var gpu = new GpuMaterial();
                gpu.Texture = material.Texture;
                gpu.Color = material.DiffuseColor;
                gpu.AlphaMode = material.AlphaMode;
                gpu.AlphaCutoff = material.AlphaCutoff;
                gpu.UvScaleX = material.UvScaleX; gpu.UvScaleY = material.UvScaleY;
                gpu.UvTranslateX = material.UvTranslateX; gpu.UvTranslateY = material.UvTranslateY;
                gpu.DoubleSided = material.DoubleSided;
                materials.Add(gpu);
            }

            UploadSkeleton(scene.Skeleton, stats);

            // Persistent vertex and index buffers: uploaded once, reused for every camera frame.
            bool skinningAvailable = boneJointCount > 0;
            foreach (RenderPart part in scene.Parts)
            {
                if (part == null || part.Vertices == null || part.Indices == null || part.Indices.Length < 3) continue;
                int vertexCount = part.Vertices.Length;
                bool skinned = skinningAvailable && vertexCount > 0
                    && part.SkinJointIndices != null && part.SkinWeights != null
                    && part.SkinJointIndices.Length == vertexCount * 4 && part.SkinWeights.Length == vertexCount * 4;
                float[] vertices = new float[vertexCount * VertexStrideFloats];
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                double sx = 0, sy = 0, sz = 0;
                for (int i = 0; i < vertexCount; i++)
                {
                    RenderVertex v = part.Vertices[i];
                    int o = i * VertexStrideFloats;
                    vertices[o] = v.Position.X; vertices[o + 1] = v.Position.Y; vertices[o + 2] = v.Position.Z;
                    vertices[o + 3] = v.Normal.X; vertices[o + 4] = v.Normal.Y; vertices[o + 5] = v.Normal.Z;
                    vertices[o + 6] = v.Uv.X; vertices[o + 7] = v.Uv.Y;
                    vertices[o + 8] = v.Color.X; vertices[o + 9] = v.Color.Y; vertices[o + 10] = v.Color.Z; vertices[o + 11] = v.Color.W;
                    if (skinned)
                    {
                        vertices[o + 12] = part.SkinJointIndices[i * 4];
                        vertices[o + 13] = part.SkinJointIndices[i * 4 + 1];
                        vertices[o + 14] = part.SkinJointIndices[i * 4 + 2];
                        vertices[o + 15] = part.SkinJointIndices[i * 4 + 3];
                        vertices[o + 16] = part.SkinWeights[i * 4];
                        vertices[o + 17] = part.SkinWeights[i * 4 + 1];
                        vertices[o + 18] = part.SkinWeights[i * 4 + 2];
                        vertices[o + 19] = part.SkinWeights[i * 4 + 3];
                    }
                    if (v.Position.X < minX) minX = v.Position.X; if (v.Position.X > maxX) maxX = v.Position.X;
                    if (v.Position.Y < minY) minY = v.Position.Y; if (v.Position.Y > maxY) maxY = v.Position.Y;
                    if (v.Position.Z < minZ) minZ = v.Position.Z; if (v.Position.Z > maxZ) maxZ = v.Position.Z;
                    sx += v.Position.X; sy += v.Position.Y; sz += v.Position.Z;
                }
                int vertexBuffer;
                glGenBuffers(1, out vertexBuffer);
                glBindBuffer(Gl.GL_ARRAY_BUFFER, (uint)vertexBuffer);
                Upload(vertices, Gl.GL_ARRAY_BUFFER, Gl.GL_STATIC_DRAW);
                int indexBuffer;
                glGenBuffers(1, out indexBuffer);
                glBindBuffer(Gl.GL_ELEMENT_ARRAY_BUFFER, (uint)indexBuffer);
                Upload(part.Indices, Gl.GL_ELEMENT_ARRAY_BUFFER, Gl.GL_STATIC_DRAW);
                glBindBuffer(Gl.GL_ARRAY_BUFFER, 0);
                glBindBuffer(Gl.GL_ELEMENT_ARRAY_BUFFER, 0);
                // Bounding sphere for per-part frustum culling (static, computed once at upload).
                Vector3 boundsCenter = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
                float boundsRadius = 0f;
                for (int i = 0; i < vertexCount; i++)
                {
                    float d = Vector3.Distance(boundsCenter, part.Vertices[i].Position);
                    if (d > boundsRadius) boundsRadius = d;
                }
                var gpuPart = new GpuPart();
                gpuPart.VertexBuffer = vertexBuffer; gpuPart.IndexBuffer = indexBuffer; gpuPart.IndexCount = part.Indices.Length;
                gpuPart.Material = part.Material; gpuPart.DoubleSided = part.DoubleSided; gpuPart.Visible = part.Visible;
                gpuPart.Skinned = skinned; gpuPart.Name = part.Name ?? "";
                gpuPart.VertexCount = vertexCount; gpuPart.BoundsCenter = boundsCenter; gpuPart.BoundsRadius = boundsRadius;
                gpuPart.Centroid = vertexCount > 0 ? new Vector3((float)(sx / vertexCount), (float)(sy / vertexCount), (float)(sz / vertexCount)) : boundsCenter;
                parts.Add(gpuPart);
                uploadedVertexBytes += (long)vertices.Length * 4;
                uploadedIndexBytes += (long)part.Indices.Length * 4;
                stats.Vertices += vertexCount;
                stats.Triangles += part.Indices.Length / 3;
            }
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

        void UploadSkeleton(RenderSkeleton skeleton, RenderUploadStats stats)
        {
            boneJointCount = 0;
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
            Gl.glGenTextures(1, out texture);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)texture);
            Gl.glPixelStorei(Gl.GL_UNPACK_ALIGNMENT, 1);
            UploadFloatTexture(restBoneFloats, joints);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, Gl.GL_CLAMP_TO_EDGE);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, Gl.GL_CLAMP_TO_EDGE);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, 0);
            boneTexture = texture;
            boneJointCount = joints;
        }

        void UploadFloatTexture(float[] floats, int joints)
        {
            GCHandle handle = GCHandle.Alloc(floats, GCHandleType.Pinned);
            try
            {
                Gl.glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA32F, 4, joints, 0, Gl.GL_RGBA, Gl.GL_FLOAT, handle.AddrOfPinnedObject());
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

        void UploadPose(RenderPose pose)
        {
            if (boneTexture == 0 || boneJointCount <= 0) return;
            bool valid = pose != null && pose.SkinMatrices != null && pose.SkinMatrices.Length == boneJointCount;
            if (valid)
            {
                for (int j = 0; j < boneJointCount; j++) WriteGlMatrix(pose.SkinMatrices[j], poseBoneFloats, j * 16);
            }
            else
            {
                if (poseBonesCurrent) return; // rest pose already uploaded
                Array.Copy(restBoneFloats, poseBoneFloats, restBoneFloats.Length);
            }
            // Keep the bone texture bound on unit 1: the vertex shader samples uBones (unit 1)
            // during DrawPart. Unbinding here would leave the unit empty and collapse every
            // skinned vertex to the origin.
            glActiveTexture(Gl.GL_TEXTURE1);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)boneTexture);
            UploadFloatTexture(poseBoneFloats, boneJointCount);
            glActiveTexture(Gl.GL_TEXTURE0);
            poseBonesCurrent = true;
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
        static int CompareDepth(GpuPart a, GpuPart b) { return b.SortDepth.CompareTo(a.SortDepth); }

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
            FrameBufferTarget fbo = EnsureTarget(width, height);

            glBindFramebuffer(Gl.GL_FRAMEBUFFER, (uint)fbo.Framebuffer);
            Gl.glViewport(0, 0, width, height);
            Gl.glDisable(Gl.GL_CULL_FACE);
            Gl.glDisable(Gl.GL_BLEND);
            Gl.glEnable(Gl.GL_DEPTH_TEST);
            Gl.glDepthFunc(Gl.GL_LESS);
            Gl.glDepthMask(true);
            Gl.glClearColor(options.BackgroundR / 255f, options.BackgroundG / 255f, options.BackgroundB / 255f, 1f);
            Gl.glClear(Gl.GL_COLOR_BUFFER_BIT | Gl.GL_DEPTH_BUFFER_BIT);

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
            glActiveTexture(Gl.GL_TEXTURE0);

            UploadPose(pose);

            RenderFrameResult result = reusableResult;
            result.Width = width; result.Height = height;
            result.DrawCalls = 0; result.Triangles = 0; result.Vertices = 0;
            result.PartsDrawn = 0; result.PartsCulled = 0; result.PartsHidden = 0;
            FillFrustum(mvpArray);
            opaqueScratch.Clear();
            blendedScratch.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                GpuPart part = parts[i];
                GpuMaterial material = (part.Material >= 0 && part.Material < materials.Count) ? materials[part.Material] : null;
                if (material == null || !part.Visible) { result.PartsHidden++; continue; }
                if (material.AlphaMode == RenderAlphaMode.Hidden) { result.PartsHidden++; continue; }
                // Skinned parts move with the pose, so rest-pose bounds are not used for culling.
                if (!part.Skinned && !SphereInFrustum(part.BoundsCenter, part.BoundsRadius)) { result.PartsCulled++; continue; }
                bool blend = material.AlphaMode == RenderAlphaMode.Blend && options.AlphaBlending;
                if (blend)
                {
                    part.SortDepth = Vector3.Distance(camera.Position, part.Centroid);
                    blendedScratch.Add(part);
                }
                else opaqueScratch.Add(part);
            }
            // Static geometry batching: opaque parts grouped by material so state changes are minimal.
            if (opaqueScratch.Count > 1) opaqueScratch.Sort(CompareByMaterial);
            // Blend parts sorted back-to-front by part centroid distance from the camera.
            if (blendedScratch.Count > 1) blendedScratch.Sort(CompareByDepth);

            for (int i = 0; i < opaqueScratch.Count; i++) DrawPart(opaqueScratch[i], options, false, result);
            if (blendedScratch.Count > 0)
            {
                Gl.glEnable(Gl.GL_BLEND);
                Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
                Gl.glDepthMask(false);
                for (int i = 0; i < blendedScratch.Count; i++) DrawPart(blendedScratch[i], options, true, result);
                Gl.glDepthMask(true);
                Gl.glDisable(Gl.GL_BLEND);
            }
            Gl.glDisable(Gl.GL_CULL_FACE);
            Gl.glFinish();

            // Read the offscreen framebuffer while it is still bound (GL returns bottom row first),
            // then flip to a top-down RGBA buffer. Buffers are reused across frames.
            int bytes = width * height * 4;
            if (topDown.Length != bytes)
            {
                topDown = new byte[bytes];
                bottomUp = new byte[bytes];
            }
            if (readCapacity < bytes)
            {
                if (readBuffer != IntPtr.Zero) Marshal.FreeHGlobal(readBuffer);
                readBuffer = Marshal.AllocHGlobal(bytes);
                readCapacity = bytes;
            }
            Gl.glPixelStorei(Gl.GL_PACK_ALIGNMENT, 1);
            Gl.glReadPixels(0, 0, width, height, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, readBuffer);
            Marshal.Copy(readBuffer, bottomUp, 0, bytes);
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
            int stride = width * 4;
            for (int y = 0; y < height; y++) Buffer.BlockCopy(bottomUp, (height - 1 - y) * stride, topDown, y * stride, stride);
            result.PixelsRgba = topDown;
            result.CpuMilliseconds = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
            return result;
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

        void DrawPart(GpuPart part, RenderFrameOptions options, bool blended, RenderFrameResult result)
        {
            GpuMaterial material = materials[part.Material];
            if (options.HonorDoubleSided && !part.DoubleSided)
            {
                Gl.glEnable(Gl.GL_CULL_FACE);
                Gl.glCullFace(Gl.GL_BACK);
                Gl.glFrontFace(Gl.GL_CCW);
            }
            else Gl.glDisable(Gl.GL_CULL_FACE);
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
                Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)textureIds[material.Texture]);
                glUniform1i(uUseTexture, 1);
            }
            else glUniform1i(uUseTexture, 0);
            glUniform4f(uColor, material.Color.X, material.Color.Y, material.Color.Z, material.Color.W);
            glUniform4f(uUvTransform, material.UvScaleX, material.UvScaleY, material.UvTranslateX, material.UvTranslateY);
            glUniform1i(uSkinned, part.Skinned ? 1 : 0);
            int mode = blended ? 2 : (material.AlphaMode == RenderAlphaMode.Mask ? 1 : 0);
            glUniform1i(uAlphaMode, mode);
            glUniform1f(uAlphaCutoff, material.AlphaCutoff);
            Gl.glDrawElements(Gl.GL_TRIANGLES, part.IndexCount, Gl.GL_UNSIGNED_INT, IntPtr.Zero);
            result.DrawCalls++;
            result.PartsDrawn++;
            result.Triangles += part.IndexCount / 3;
            result.Vertices += part.VertexCount;
        }

        FrameBufferTarget EnsureTarget(int width, int height)
        {
            if (target != null && target.Width == width && target.Height == height) return target;
            ReleaseTarget();
            var fbo = new FrameBufferTarget { Width = width, Height = height };
            int color;
            Gl.glGenTextures(1, out color);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)color);
            Gl.glTexImage2D(Gl.GL_TEXTURE_2D, 0, Gl.GL_RGBA8, width, height, 0, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, IntPtr.Zero);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST);
            Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST);
            Gl.glBindTexture(Gl.GL_TEXTURE_2D, 0);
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
            Gl.glDrawBuffer(Gl.GL_COLOR_ATTACHMENT0);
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
            if (color != 0) Gl.glDeleteTextures(1, ref color);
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
            for (int i = 0; i < parts.Count; i++)
            {
                GpuPart part = parts[i];
                int vertex = part.VertexBuffer, index = part.IndexBuffer;
                if (vertex != 0) glDeleteBuffers(1, ref vertex);
                if (index != 0) glDeleteBuffers(1, ref index);
            }
            parts.Clear();
            materials.Clear();
            for (int i = 0; i < textureIds.Count; i++)
            {
                int texture = textureIds[i];
                Gl.glDeleteTextures(1, ref texture);
            }
            textureIds.Clear();
            if (boneTexture != 0)
            {
                int bone = boneTexture;
                Gl.glDeleteTextures(1, ref bone);
                boneTexture = 0;
            }
            boneJointCount = 0;
            restBoneFloats = new float[0];
            poseBoneFloats = new float[0];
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
            if (context != null) { context.Dispose(); context = null; }
            if (readBuffer != IntPtr.Zero) { try { Marshal.FreeHGlobal(readBuffer); } catch (Exception) { } readBuffer = IntPtr.Zero; readCapacity = 0; }
            bottomUp = new byte[0]; topDown = new byte[0];
            initialized = false;
        }
    }
}
