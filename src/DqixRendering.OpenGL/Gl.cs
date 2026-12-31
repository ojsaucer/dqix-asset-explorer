// Minimal OpenGL 3.3 binding. GL 1.1 entry points come from opengl32.dll; newer entry points are
// resolved at runtime with the context's GetProc (wglGetProcAddress on Windows, eglGetProcAddress
// for the documented EGL design), so no third-party OpenGL package is needed.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Dqix.Rendering.OpenGL
{
    internal static class Gl
    {
        public const uint GL_COLOR_BUFFER_BIT = 0x4000;
        public const uint GL_DEPTH_BUFFER_BIT = 0x0100;
        public const uint GL_TRIANGLES = 0x0004;
        public const uint GL_UNSIGNED_INT = 0x1405;
        public const uint GL_UNSIGNED_BYTE = 0x1401;
        public const uint GL_FLOAT = 0x1406;
        public const uint GL_ARRAY_BUFFER = 0x8892;
        public const uint GL_ELEMENT_ARRAY_BUFFER = 0x8893;
        public const uint GL_STATIC_DRAW = 0x88E4;
        public const uint GL_DYNAMIC_DRAW = 0x88E8;
        public const uint GL_FRAGMENT_SHADER = 0x8B30;
        public const uint GL_VERTEX_SHADER = 0x8B31;
        public const uint GL_COMPILE_STATUS = 0x8B81;
        public const uint GL_LINK_STATUS = 0x8B82;
        public const uint GL_INFO_LOG_LENGTH = 0x8B84;
        public const uint GL_TEXTURE_2D = 0x0DE1;
        public const uint GL_TEXTURE0 = 0x84C0;
        public const uint GL_TEXTURE1 = 0x84C1;
        public const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        public const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        public const uint GL_TEXTURE_WRAP_S = 0x2802;
        public const uint GL_TEXTURE_WRAP_T = 0x2803;
        public const int GL_NEAREST = 0x2600;
        public const int GL_REPEAT = 0x2901;
        public const int GL_CLAMP_TO_EDGE = 0x812F;
        public const int GL_MIRRORED_REPEAT = 0x8370;
        public const uint GL_RGBA = 0x1908;
        public const uint GL_BGRA = 0x80E1;
        public const int GL_RGBA8 = 0x8058;
        public const int GL_RGBA32F = 0x8814;
        public const uint GL_FRAMEBUFFER = 0x8D40;
        public const uint GL_COLOR_ATTACHMENT0 = 0x8CE0;
        public const uint GL_DEPTH_ATTACHMENT = 0x8D00;
        public const int GL_DEPTH_COMPONENT24 = 0x81A6;
        public const uint GL_RENDERBUFFER = 0x8D41;
        public const uint GL_FRAMEBUFFER_COMPLETE = 0x8CD5;
        public const uint GL_DEPTH_TEST = 0x0B71;
        public const uint GL_CULL_FACE = 0x0B44;
        public const uint GL_BACK = 0x0405;
        public const uint GL_CCW = 0x0901;
        public const uint GL_LESS = 0x0201;
        public const uint GL_BLEND = 0x0BE2;
        public const uint GL_SRC_ALPHA = 0x0302;
        public const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        public const uint GL_UNPACK_ALIGNMENT = 0x0CF5;
        public const uint GL_PACK_ALIGNMENT = 0x0D05;
        public const uint GL_MAX_TEXTURE_SIZE = 0x0D33;
        public const uint GL_VENDOR = 0x1F00;
        public const uint GL_RENDERER = 0x1F01;
        public const uint GL_VERSION = 0x1F02;
        public const uint GL_SHADING_LANGUAGE_VERSION = 0x8B8C;

        [DllImport("opengl32.dll", EntryPoint = "glGetString")]
        public static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll", EntryPoint = "glGetError")]
        public static extern uint glGetError();
        [DllImport("opengl32.dll", EntryPoint = "glGetIntegerv")]
        public static extern void glGetIntegerv(uint pname, out int value);
        [DllImport("opengl32.dll", EntryPoint = "glEnable")]
        public static extern void glEnable(uint cap);
        [DllImport("opengl32.dll", EntryPoint = "glDisable")]
        public static extern void glDisable(uint cap);
        [DllImport("opengl32.dll", EntryPoint = "glClearColor")]
        public static extern void glClearColor(float r, float g, float b, float a);
        [DllImport("opengl32.dll", EntryPoint = "glClear")]
        public static extern void glClear(uint mask);
        [DllImport("opengl32.dll", EntryPoint = "glViewport")]
        public static extern void glViewport(int x, int y, int width, int height);
        [DllImport("opengl32.dll", EntryPoint = "glDrawElements")]
        public static extern void glDrawElements(uint mode, int count, uint type, IntPtr indices);
        [DllImport("opengl32.dll", EntryPoint = "glDrawArrays")]
        public static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport("opengl32.dll", EntryPoint = "glReadPixels")]
        public static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, IntPtr data);
        [DllImport("opengl32.dll", EntryPoint = "glCullFace")]
        public static extern void glCullFace(uint mode);
        [DllImport("opengl32.dll", EntryPoint = "glFrontFace")]
        public static extern void glFrontFace(uint mode);
        [DllImport("opengl32.dll", EntryPoint = "glPolygonMode")]
        public static extern void glPolygonMode(uint face, uint mode);
        [DllImport("opengl32.dll", EntryPoint = "glDepthFunc")]
        public static extern void glDepthFunc(uint func);
        [DllImport("opengl32.dll", EntryPoint = "glDepthMask")]
        public static extern void glDepthMask(bool flag);
        [DllImport("opengl32.dll", EntryPoint = "glBlendFunc")]
        public static extern void glBlendFunc(uint sfactor, uint dfactor);
        [DllImport("opengl32.dll", EntryPoint = "glPixelStorei")]
        public static extern void glPixelStorei(uint pname, int param);
        [DllImport("opengl32.dll", EntryPoint = "glFinish")]
        public static extern void glFinish();
        [DllImport("opengl32.dll", EntryPoint = "glGenTextures")]
        public static extern void glGenTextures(int count, out int texture);
        [DllImport("opengl32.dll", EntryPoint = "glBindTexture")]
        public static extern void glBindTexture(uint target, uint texture);
        [DllImport("opengl32.dll", EntryPoint = "glTexImage2D")]
        public static extern void glTexImage2D(uint target, int level, int internalFormat, int width, int height, int border, uint format, uint type, IntPtr pixels);
        [DllImport("opengl32.dll", EntryPoint = "glTexParameteri")]
        public static extern void glTexParameteri(uint target, uint pname, int param);
        [DllImport("opengl32.dll", EntryPoint = "glDeleteTextures")]
        public static extern void glDeleteTextures(int count, ref int texture);
        [DllImport("opengl32.dll", EntryPoint = "glDrawBuffer")]
        public static extern void glDrawBuffer(uint mode);

        public static string String(uint name)
        {
            IntPtr pointer = glGetString(name);
            return pointer == IntPtr.Zero ? "" : (Marshal.PtrToStringAnsi(pointer) ?? "");
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void ActiveTexture(uint texture);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GenBuffers(int count, out int buffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BindBuffer(uint target, uint buffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BufferData(uint target, IntPtr size, IntPtr data, uint usage);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteBuffers(int count, ref int buffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void EnableVertexAttribArray(uint index);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DisableVertexAttribArray(uint index);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void VertexAttribPointer(uint index, int size, uint type, bool normalized, int stride, IntPtr pointer);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate uint CreateShader(uint type);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void ShaderSource(uint shader, int count, IntPtr strings, IntPtr lengths);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void CompileShader(uint shader);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GetShaderiv(uint shader, uint pname, out int value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GetShaderInfoLog(uint shader, int bufferSize, out int length, StringBuilder log);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate uint CreateProgram();
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void AttachShader(uint program, uint shader);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void LinkProgram(uint program);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GetProgramiv(uint program, uint pname, out int value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GetProgramInfoLog(uint program, int bufferSize, out int length, StringBuilder log);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void UseProgram(uint program);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteShader(uint shader);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteProgram(uint program);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate int GetUniformLocation(uint program, string name);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void UniformMatrix4fv(int location, int count, bool transpose, float[] value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void Uniform1i(int location, int value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void Uniform1f(int location, float value);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void Uniform4f(int location, float x, float y, float z, float w);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void Uniform2f(int location, float x, float y);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GenFramebuffers(int count, out int framebuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BindFramebuffer(uint target, uint framebuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteFramebuffers(int count, ref int framebuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void FramebufferTexture2D(uint target, uint attachment, uint textarget, uint texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void FramebufferRenderbuffer(uint target, uint attachment, uint renderbuffertarget, uint renderbuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate uint CheckFramebufferStatus(uint target);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GenRenderbuffers(int count, out int renderbuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BindRenderbuffer(uint target, uint renderbuffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void RenderbufferStorage(uint target, uint internalformat, int width, int height);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteRenderbuffers(int count, ref int renderbuffer);
    }
}
