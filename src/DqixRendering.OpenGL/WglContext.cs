// GL context seam and the Windows WGL implementation for offscreen OpenGL rendering.
//
// The backend talks only to IGlContext. Windows uses this hidden-window WGL context; Linux uses
// the EGL implementation in EglContext.cs (surfaceless or pbuffer, no X11 display server).
//
// The WGL window is created with WS_POPUP and never shown, so no visible window appears on the
// desktop.
using System;
using System.Runtime.InteropServices;

namespace Dqix.Rendering.OpenGL
{
    public enum OpenGlContextKind { Wgl, Egl }

    /// <summary>The platform selection rule used by the production offscreen renderer.</summary>
    public static class OpenGlContextSelector
    {
        public static OpenGlContextKind Select(bool isWindows, bool isLinux)
        {
            if (isWindows) return OpenGlContextKind.Wgl;
            if (isLinux) return OpenGlContextKind.Egl;
            throw new PlatformNotSupportedException("OpenGL offscreen rendering supports Windows WGL and Linux EGL.");
        }
    }

    internal interface IGlContext : IDisposable
    {
        void Create();
        void MakeCurrent();
        void ReleaseCurrent();
        IntPtr GetProc(string name);
        bool IsCurrent { get; }
    }

    internal static class GlContextFactory
    {
        internal static IGlContext Create(bool isWindows, bool isLinux)
        {
            return OpenGlContextSelector.Select(isWindows, isLinux) == OpenGlContextKind.Wgl
                ? (IGlContext)new WglContext() : new EglContext();
        }
    }

    internal static class GlProcLoader
    {
        internal static T Load<T>(IGlContext context, string name) where T : class
        {
            if (context == null) throw new ArgumentNullException("context");
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("OpenGL symbol name is required.", "name");
            IntPtr address;
            try { address = context.GetProc(name); }
            catch (EntryPointNotFoundException ex) { throw new EntryPointNotFoundException("Required OpenGL symbol missing: " + name, ex); }
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException("Required OpenGL symbol missing: " + name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }
    }

    internal static class GlVertexArrayLifecycle
    {
        internal static int Create(Gl.GenVertexArrays generate, Gl.BindVertexArray bind)
        {
            int array;
            generate(1, out array);
            if (array == 0) throw new InvalidOperationException("OpenGL glGenVertexArrays returned VAO 0.");
            bind((uint)array);
            return array;
        }

        internal static void Bind(int array, Gl.BindVertexArray bind)
        {
            if (array <= 0) throw new InvalidOperationException("A nonzero VAO must be bound before vertex state is changed.");
            bind((uint)array);
        }

        internal static void Delete(int array, Gl.DeleteVertexArrays delete)
        {
            if (array == 0) return;
            delete(1, ref array);
        }
    }

    internal sealed class WglContext : IGlContext
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize;
            public ushort nVersion;
            public uint dwFlags;
            public byte iPixelType;
            public byte cColorBits;
            public byte cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift;
            public byte cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits;
            public byte cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] static extern IntPtr wglGetProcAddress(string name);

        IntPtr window, hdc, context;
        public bool IsCurrent { get { return hdc != IntPtr.Zero && context != IntPtr.Zero && wglMakeCurrent(hdc, context); } }

        public void Create()
        {
            const uint WS_POPUP = 0x80000000u, WS_CLIPSIBLINGS = 0x04000000u, WS_CLIPCHILDREN = 0x02000000u;
            // Built-in STATIC class; the window is 1x1 and never shown.
            window = CreateWindowExW(0, "STATIC", "dqix-gl-offscreen", WS_POPUP | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
                0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
            if (window == IntPtr.Zero) throw new InvalidOperationException("CreateWindowExW failed: " + Marshal.GetLastWin32Error());
            hdc = GetDC(window);
            if (hdc == IntPtr.Zero) { Destroy(); throw new InvalidOperationException("GetDC failed."); }
            var pfd = new PIXELFORMATDESCRIPTOR();
            pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
            pfd.nVersion = 1;
            pfd.dwFlags = 0x00000004u /*PFD_DRAW_TO_WINDOW*/ | 0x00000020u /*PFD_SUPPORT_OPENGL*/;
            pfd.iPixelType = 0; // RGBA
            pfd.cColorBits = 32;
            pfd.cDepthBits = 24;
            int format = ChoosePixelFormat(hdc, ref pfd);
            if (format == 0) { Destroy(); throw new InvalidOperationException("ChoosePixelFormat failed: " + Marshal.GetLastWin32Error()); }
            if (!SetPixelFormat(hdc, format, ref pfd)) { Destroy(); throw new InvalidOperationException("SetPixelFormat failed: " + Marshal.GetLastWin32Error()); }
            context = wglCreateContext(hdc);
            if (context == IntPtr.Zero) { Destroy(); throw new InvalidOperationException("wglCreateContext failed: " + Marshal.GetLastWin32Error()); }
            if (!wglMakeCurrent(hdc, context)) { Destroy(); throw new InvalidOperationException("wglMakeCurrent failed: " + Marshal.GetLastWin32Error()); }
        }

        public void MakeCurrent()
        {
            if (window == IntPtr.Zero) throw new ObjectDisposedException("WglContext");
            if (!wglMakeCurrent(hdc, context)) throw new InvalidOperationException("wglMakeCurrent failed.");
        }

        public void ReleaseCurrent()
        {
            if (context != IntPtr.Zero && !wglMakeCurrent(IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException("wglMakeCurrent release failed: " + Marshal.GetLastWin32Error());
        }

        public IntPtr GetProc(string name)
        {
            IntPtr pointer = wglGetProcAddress(name);
            if (pointer == IntPtr.Zero || pointer == new IntPtr(1) || pointer == new IntPtr(2) || pointer == new IntPtr(3) || pointer == new IntPtr(-1))
            {
                IntPtr library = GetModuleHandleW("opengl32.dll");
                if (library != IntPtr.Zero) pointer = GetProcAddress(library, name);
            }
            if (pointer == IntPtr.Zero || pointer == new IntPtr(1) || pointer == new IntPtr(2) || pointer == new IntPtr(3) || pointer == new IntPtr(-1))
                throw new EntryPointNotFoundException("OpenGL entry point not available: " + name);
            return pointer;
        }

        void Destroy()
        {
            try { if (context != IntPtr.Zero) { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(context); } } catch (Exception) { }
            context = IntPtr.Zero;
            try { if (hdc != IntPtr.Zero && window != IntPtr.Zero) ReleaseDC(window, hdc); } catch (Exception) { }
            hdc = IntPtr.Zero;
            try { if (window != IntPtr.Zero) DestroyWindow(window); } catch (Exception) { }
            window = IntPtr.Zero;
        }

        public void Dispose() { Destroy(); }
    }
}
