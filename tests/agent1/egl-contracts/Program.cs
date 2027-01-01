using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Dqix.Rendering.OpenGL;
using Dqix.Rendering;

static class Program
{
    static int checks;
    static readonly List<string> calls = new List<string>();
    static readonly Gl.GenVertexArrays Gen = Generate;
    static readonly Gl.BindVertexArray Bind = BindArray;
    static readonly Gl.DeleteVertexArrays Delete = DeleteArray;
    static readonly Gl.BindBuffer BufferBind = BindBuffer;
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; Console.WriteLine("PASS " + message); }
    static void Generate(int count, out int value) { calls.Add("gen:" + count); value = 17; }
    static void BindArray(uint value) { calls.Add("bind:" + value); }
    static void DeleteArray(int count, ref int value) { calls.Add("delete:" + value); }
    static void BindBuffer(uint target, uint value) { calls.Add("buffer:" + target + ":" + value); }
    sealed class FakeContext : IGlContext
    {
        readonly Dictionary<string, IntPtr> pointers = new Dictionary<string, IntPtr>();
        public void Add(string name, Delegate value) { pointers[name] = Marshal.GetFunctionPointerForDelegate(value); }
        public void Create() { } public void MakeCurrent() { } public void ReleaseCurrent() { }
        public bool IsCurrent { get { return true; } }
        public IntPtr GetProc(string name) { IntPtr value; return pointers.TryGetValue(name, out value) ? value : IntPtr.Zero; }
        public void Dispose() { }
    }
    static void Main()
    {
        Check(GlContextFactory.Create(true, false) is WglContext, "Windows selects WGL");
        Check(GlContextFactory.Create(false, true) is EglContext, "Linux selects EGL");
        bool unsupported = false; try { GlContextFactory.Create(false, false); } catch (PlatformNotSupportedException) { unsupported = true; }
        Check(unsupported, "unsupported platform fails clearly");
        var fake = new FakeContext(); fake.Add("glBindBuffer", BufferBind);
        Check(GlProcLoader.Load<Gl.BindBuffer>(fake, "glBindBuffer") != null, "proc loader resolves fake-context delegate");
        string missing = ""; try { GlProcLoader.Load<Gl.GenTextures>(fake, "glGenTextures"); } catch (EntryPointNotFoundException ex) { missing = ex.Message; }
        Check(missing.Contains("glGenTextures"), "missing-symbol message names requested symbol");
        calls.Clear(); int vao = GlVertexArrayLifecycle.Create(Gen, Bind);
        GlVertexArrayLifecycle.Bind(vao, Bind); BufferBind(Gl.GL_ELEMENT_ARRAY_BUFFER, 31); GlVertexArrayLifecycle.Delete(vao, Delete);
        Check(vao == 17 && calls.Count == 5 && calls[0] == "gen:1" && calls[1] == "bind:17" && calls[2] == "bind:17" && calls[3].StartsWith("buffer:") && calls[4] == "delete:17", "VAO generate/bind/EBO/use/delete ordering");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) RunLinuxRenderSmoke();
        Console.WriteLine("EGL contract checks: " + checks);
    }

    static void RunLinuxRenderSmoke()
    {
        for (int iteration = 0; iteration < 2; iteration++)
        {
            using (var backend = new OpenGLRenderBackend())
            {
                backend.Initialize();
                Check(backend.DescribeDevice().IndexOf("OpenGL", StringComparison.OrdinalIgnoreCase) >= 0, "EGL context reports an OpenGL device");
                var scene = new RenderScene { Id = "egl-smoke", Name = "EGL smoke triangle" };
                scene.Materials.Add(new RenderMaterial { Name = "flat", DiffuseColor = new Vector4(1f, 0.2f, 0.1f, 1f) });
                var part = new RenderPart { Name = "triangle", Material = 0, DoubleSided = true };
                part.Vertices = new[] {
                    new RenderVertex { Position = new Vector3(-0.8f, -0.8f, 0f), Normal = Vector3.UnitZ, Color = Vector4.One },
                    new RenderVertex { Position = new Vector3(0.8f, -0.8f, 0f), Normal = Vector3.UnitZ, Color = Vector4.One },
                    new RenderVertex { Position = new Vector3(0f, 0.8f, 0f), Normal = Vector3.UnitZ, Color = Vector4.One }
                };
                part.Indices = new[] { 0, 1, 2 };
                scene.Parts.Add(part);
                backend.UploadScene(scene);
                var camera = new RenderCamera { Position = new Vector3(0f, 0f, 3f), Target = Vector3.Zero, Aspect = 1f, Near = 0.1f, Far = 20f };
                var options = new RenderFrameOptions { Width = 64, Height = 64, DrawTextured = false };
                RenderFrameResult frame = backend.RenderFrame(camera, options);
                Check(frame.PixelsRgba != null && frame.PixelsRgba.Length == 64 * 64 * 4 && frame.HasVisibleGeometry, "EGL fixed triangle produces nonempty readback");
                backend.ReleaseCurrent();
                frame = backend.RenderFrame(camera, options);
                Check(frame.HasVisibleGeometry && ReadPendingGlError(backend) == 0, "EGL release/rebind render has no GL error");
            }
        }
    }

    static uint ReadPendingGlError(OpenGLRenderBackend backend)
    {
        FieldInfo contextField = typeof(OpenGLRenderBackend).GetField("context", BindingFlags.Instance | BindingFlags.NonPublic);
        object context = contextField.GetValue(backend);
        MethodInfo getProc = context.GetType().GetMethod("GetProc", BindingFlags.Instance | BindingFlags.Public);
        IntPtr address = (IntPtr)getProc.Invoke(context, new object[] { "glGetError" });
        var getError = (Gl.GetError)Marshal.GetDelegateForFunctionPointer(address, typeof(Gl.GetError));
        return getError();
    }
}
