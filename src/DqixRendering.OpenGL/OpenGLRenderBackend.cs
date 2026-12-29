// GPU OpenGL 3.3 backend for the platform-independent rendering contract.
//
// First slice (2026-12-29): static textured/flat geometry with persistent vertex/index buffers,
// a GPU texture cache, depth testing, per-part backface culling with double-sided override,
// alpha cut-out masks, back-to-front blended parts, and material batching. Rendering goes to an
// offscreen framebuffer so no visible window is needed; the same IRenderBackend methods are the
// viewport path. Skeletal skinning, per-pixel lighting, frustum culling and map scene streaming
// are the next slices listed in the contract doc.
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
uniform mat4 uMvp;
uniform vec4 uUvTransform;
uniform mat4 uModel;
out vec2 vUv;
out vec4 vColor;
void main() {
    vUv = vec2(aUv.x * uUvTransform.x + uUvTransform.z, aUv.y * uUvTransform.y + uUvTransform.w);
    vColor = aColor;
    gl_Position = uMvp * (uModel * vec4(aPos, 1.0));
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

        sealed class GpuPart
        {
            public int VertexBuffer, IndexBuffer, IndexCount;
            public int Material;
            public bool DoubleSided;
            public bool Visible = true;
            public string Name;
            public float[] Vertices;
            public int[] Indices;
            public Vector3 BoundsCenter;
            public float BoundsRadius;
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

        WglContext context;
        bool initialized;
        string deviceDescription = "";
        readonly List<GpuPart> parts = new List<GpuPart>();
        readonly List<GpuMaterial> materials = new List<GpuMaterial>();
        readonly List<int> textureIds = new List<int>();
        FrameBufferTarget target;
        int program;
        int uMvp, uModel, uUvTransform, uTexture, uUseTexture, uColor, uAlphaMode, uAlphaCutoff;
        RenderScene loadedScene;
        long uploadedVertexBytes, uploadedIndexBytes, uploadedTextureBytes;
        int uploadedTriangles, uploadedVertices;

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

        public string Name { get { return "OpenGL 3.3 (offscreen WGL)"; } }
        public RenderBackendKind Kind { get { return RenderBackendKind.OpenGL; } }
        public bool IsInitialized { get { return initialized; } }
        public bool HasScene { get { return loadedScene != null; } }

        static T Load<T>(WglContext ctx, string name) where T : Delegate
        {
            return Marshal.GetDelegateForFunctionPointer<T>(ctx.GetProc(name));
        }

        public void Initialize()
        {
            if (initialized) return;
            context = new WglContext();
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
            var textureClock = Stopwatch.StartNew();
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
            textureClock.Stop();
            stats.TextureDecodeMilliseconds = 0;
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

            // Persistent vertex and index buffers: uploaded once, reused for every camera frame.
            foreach (RenderPart part in scene.Parts)
            {
                if (part == null || part.Vertices == null || part.Indices == null || part.Indices.Length < 3) continue;
                float[] vertices = new float[part.Vertices.Length * 12];
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    RenderVertex v = part.Vertices[i];
                    int o = i * 12;
                    vertices[o] = v.Position.X; vertices[o + 1] = v.Position.Y; vertices[o + 2] = v.Position.Z;
                    vertices[o + 3] = v.Normal.X; vertices[o + 4] = v.Normal.Y; vertices[o + 5] = v.Normal.Z;
                    vertices[o + 6] = v.Uv.X; vertices[o + 7] = v.Uv.Y;
                    vertices[o + 8] = v.Color.X; vertices[o + 9] = v.Color.Y; vertices[o + 10] = v.Color.Z; vertices[o + 11] = v.Color.W;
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
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    RenderVertex rv = part.Vertices[i];
                    if (rv.Position.X < minX) minX = rv.Position.X; if (rv.Position.X > maxX) maxX = rv.Position.X;
                    if (rv.Position.Y < minY) minY = rv.Position.Y; if (rv.Position.Y > maxY) maxY = rv.Position.Y;
                    if (rv.Position.Z < minZ) minZ = rv.Position.Z; if (rv.Position.Z > maxZ) maxZ = rv.Position.Z;
                }
                Vector3 boundsCenter = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
                float boundsRadius = 0f;
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    float d = Vector3.Distance(boundsCenter, part.Vertices[i].Position);
                    if (d > boundsRadius) boundsRadius = d;
                }
                var gpuPart = new GpuPart
                {
                    VertexBuffer = vertexBuffer, IndexBuffer = indexBuffer, IndexCount = part.Indices.Length,
                    Material = part.Material, DoubleSided = part.DoubleSided, Visible = part.Visible, Name = part.Name ?? "",
                    Vertices = vertices, Indices = part.Indices, BoundsCenter = boundsCenter, BoundsRadius = boundsRadius
                };
                parts.Add(gpuPart);
                uploadedVertexBytes += (long)vertices.Length * 4;
                uploadedIndexBytes += (long)part.Indices.Length * 4;
                stats.Vertices += part.Vertices.Length;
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
            return stats;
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

        public RenderFrameResult RenderFrame(RenderCamera camera, RenderFrameOptions options, RenderPose pose = null)
        {
            if (camera == null) throw new ArgumentNullException("camera");
            if (options == null) options = new RenderFrameOptions();
            if (!initialized) Initialize();
            if (loadedScene == null) throw new InvalidOperationException("UploadScene must be called before RenderFrame.");
            context.MakeCurrent();
            var watch = Stopwatch.StartNew();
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
            float[] mvpArray = ToGlMatrix(mvp);
            float[] identity = { 1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1 };

            glUseProgram((uint)program);
            glUniformMatrix4fv(uMvp, 1, false, mvpArray);
            glUniformMatrix4fv(uModel, 1, false, identity);
            glUniform1i(uTexture, 0);
            glActiveTexture(Gl.GL_TEXTURE0);

            var result = new RenderFrameResult { Width = width, Height = height };
            float[][] planes = FrustumPlanes(mvpArray);
            var opaque = new List<GpuPart>();
            var blended = new List<GpuPart>();
            foreach (GpuPart part in parts)
            {
                GpuMaterial material = (part.Material >= 0 && part.Material < materials.Count) ? materials[part.Material] : null;
                if (material == null || !part.Visible) { result.PartsHidden++; continue; }
                if (material.AlphaMode == RenderAlphaMode.Hidden) { result.PartsHidden++; continue; }
                if (!SphereInFrustum(part.BoundsCenter, part.BoundsRadius, planes)) { result.PartsCulled++; continue; }
                bool blend = material.AlphaMode == RenderAlphaMode.Blend && options.AlphaBlending;
                if (blend) blended.Add(part); else opaque.Add(part);
            }
            // Static geometry batching: opaque parts grouped by material so state changes are minimal.
            opaque.Sort(delegate(GpuPart a, GpuPart b) { return a.Material.CompareTo(b.Material); });
            // Blend parts sorted back-to-front by part centroid distance from the camera.
            var depth = new Dictionary<GpuPart, float>();
            foreach (GpuPart part in blended) depth[part] = CentroidDistance(part, camera.Position);
            blended.Sort(delegate(GpuPart a, GpuPart b) { return depth[b].CompareTo(depth[a]); });

            foreach (GpuPart part in opaque) DrawPart(part, options, false, ref result);
            if (blended.Count > 0)
            {
                Gl.glEnable(Gl.GL_BLEND);
                Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
                Gl.glDepthMask(false);
                foreach (GpuPart part in blended) DrawPart(part, options, true, ref result);
                Gl.glDepthMask(true);
                Gl.glDisable(Gl.GL_BLEND);
            }
            Gl.glDisable(Gl.GL_CULL_FACE);
            Gl.glFinish();

            // Read the offscreen framebuffer while it is still bound (GL returns bottom row first),
            // then flip to a top-down RGBA buffer.
            byte[] bottomUp = new byte[width * height * 4];
            IntPtr buffer = Marshal.AllocHGlobal(bottomUp.Length);
            try
            {
                Gl.glPixelStorei(Gl.GL_PACK_ALIGNMENT, 1);
                Gl.glReadPixels(0, 0, width, height, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, buffer);
                Marshal.Copy(buffer, bottomUp, 0, bottomUp.Length);
            }
            finally { Marshal.FreeHGlobal(buffer); }
            glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
            byte[] topDown = new byte[bottomUp.Length];
            int stride = width * 4;
            for (int y = 0; y < height; y++) Buffer.BlockCopy(bottomUp, (height - 1 - y) * stride, topDown, y * stride, stride);
            result.PixelsRgba = topDown;
            watch.Stop();
            result.CpuMilliseconds = watch.Elapsed.TotalMilliseconds;
            return result;
        }

        // Six clip-space planes from the row-vector view-projection matrix (column i = (M1i, M2i, M3i, M4i)).
        static float[][] FrustumPlanes(float[] m)
        {
            float[] c1 = { m[0], m[4], m[8], m[12] };
            float[] c2 = { m[1], m[5], m[9], m[13] };
            float[] c3 = { m[2], m[6], m[10], m[14] };
            float[] c4 = { m[3], m[7], m[11], m[15] };
            return new float[][]
            {
                AddPlanes(c4, c1), AddPlanes(c4, Negate(c1)),
                AddPlanes(c4, c2), AddPlanes(c4, Negate(c2)),
                c3, AddPlanes(c4, Negate(c3))
            };
        }

        static float[] Negate(float[] p)
        {
            return new float[] { -p[0], -p[1], -p[2], -p[3] };
        }

        static float[] AddPlanes(float[] a, float[] b)
        {
            return new float[] { a[0] + b[0], a[1] + b[1], a[2] + b[2], a[3] + b[3] };
        }

        static bool SphereInFrustum(Vector3 center, float radius, float[][] planes)
        {
            for (int i = 0; i < planes.Length; i++)
            {
                float[] p = planes[i];
                float length = (float)Math.Sqrt(p[0] * p[0] + p[1] * p[1] + p[2] * p[2]);
                if (length < 1e-12f) continue;
                float distance = p[0] * center.X + p[1] * center.Y + p[2] * center.Z + p[3];
                if (distance < -radius * length) return false;
            }
            return true;
        }

        static float[] ToGlMatrix(Matrix4x4 m)
        {
            // System.Numerics row-vector matrix; GLSL expects column-major columns equal to these rows.
            return new float[]
            {
                m.M11, m.M12, m.M13, m.M14,
                m.M21, m.M22, m.M23, m.M24,
                m.M31, m.M32, m.M33, m.M34,
                m.M41, m.M42, m.M43, m.M44
            };
        }

        static float CentroidDistance(GpuPart part, Vector3 eye)
        {
            float[] v = part.Vertices;
            if (v == null || v.Length < 12) return 0f;
            int vertices = v.Length / 12;
            double sx = 0, sy = 0, sz = 0;
            for (int i = 0; i < vertices; i++)
            {
                sx += v[i * 12]; sy += v[i * 12 + 1]; sz += v[i * 12 + 2];
            }
            Vector3 center = new Vector3((float)(sx / vertices), (float)(sy / vertices), (float)(sz / vertices));
            return Vector3.Distance(eye, center);
        }

        void DrawPart(GpuPart part, RenderFrameOptions options, bool blended, ref RenderFrameResult result)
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
            const int stride = 12 * 4;
            glEnableVertexAttribArray(0);
            glVertexAttribPointer(0, 3, Gl.GL_FLOAT, false, stride, OffsetPtr(0));
            glEnableVertexAttribArray(1);
            glVertexAttribPointer(1, 3, Gl.GL_FLOAT, false, stride, OffsetPtr(12));
            glEnableVertexAttribArray(2);
            glVertexAttribPointer(2, 2, Gl.GL_FLOAT, false, stride, OffsetPtr(24));
            glEnableVertexAttribArray(3);
            glVertexAttribPointer(3, 4, Gl.GL_FLOAT, false, stride, OffsetPtr(32));

            bool useTexture = options.DrawTextured && material.Texture >= 0 && material.Texture < textureIds.Count;
            if (useTexture)
            {
                Gl.glBindTexture(Gl.GL_TEXTURE_2D, (uint)textureIds[material.Texture]);
                glUniform1i(uUseTexture, 1);
            }
            else glUniform1i(uUseTexture, 0);
            glUniform4f(uColor, material.Color.X, material.Color.Y, material.Color.Z, material.Color.W);
            glUniform4f(uUvTransform, material.UvScaleX, material.UvScaleY, material.UvTranslateX, material.UvTranslateY);
            int mode = blended ? 2 : (material.AlphaMode == RenderAlphaMode.Mask ? 1 : 0);
            glUniform1i(uAlphaMode, mode);
            glUniform1f(uAlphaCutoff, material.AlphaCutoff);
            Gl.glDrawElements(Gl.GL_TRIANGLES, part.IndexCount, Gl.GL_UNSIGNED_INT, IntPtr.Zero);
            result.DrawCalls++;
            result.PartsDrawn++;
            result.Triangles += part.IndexCount / 3;
            result.Vertices += part.Vertices.Length / 12;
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
            foreach (GpuPart part in parts)
            {
                int vertex = part.VertexBuffer, index = part.IndexBuffer;
                if (vertex != 0) glDeleteBuffers(1, ref vertex);
                if (index != 0) glDeleteBuffers(1, ref index);
            }
            parts.Clear();
            materials.Clear();
            foreach (int id in textureIds)
            {
                int texture = id;
                Gl.glDeleteTextures(1, ref texture);
            }
            textureIds.Clear();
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
            initialized = false;
        }
    }
}
