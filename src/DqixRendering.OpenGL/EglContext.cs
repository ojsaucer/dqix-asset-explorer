// Linux headless EGL context for the shared OpenGL backend. Uses a surfaceless EGL display when
// available and a 1x1 pbuffer as the current draw/read surface.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Dqix.Rendering.OpenGL
{
    internal sealed class EglContext : IGlContext
    {
        const uint EGL_OPENGL_API = 0x30A2;
        const int EGL_NONE = 0x3038;
        const int EGL_SURFACE_TYPE = 0x3033;
        const int EGL_PBUFFER_BIT = 0x0001;
        const int EGL_RENDERABLE_TYPE = 0x3040;
        const int EGL_OPENGL_BIT = 0x0008;
        const int EGL_RED_SIZE = 0x3024, EGL_GREEN_SIZE = 0x3023, EGL_BLUE_SIZE = 0x3022, EGL_ALPHA_SIZE = 0x3021;
        const int EGL_DEPTH_SIZE = 0x3025;
        const int EGL_WIDTH = 0x3057, EGL_HEIGHT = 0x3056;
        const int EGL_CONTEXT_MAJOR_VERSION_KHR = 0x3098, EGL_CONTEXT_MINOR_VERSION_KHR = 0x30FB;
        const int EGL_CONTEXT_OPENGL_PROFILE_MASK_KHR = 0x30FD, EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT_KHR = 0x0001;
        const int EGL_PLATFORM_SURFACELESS_MESA = 0x31DD;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate IntPtr GetPlatformDisplayExt(uint platform, IntPtr nativeDisplay, IntPtr attributes);

        [DllImport("libEGL.so.1")] static extern IntPtr eglGetDisplay(IntPtr nativeDisplay);
        [DllImport("libEGL.so.1")] static extern IntPtr eglGetProcAddress(string name);
        [DllImport("libEGL.so.1")] static extern uint eglInitialize(IntPtr display, out int major, out int minor);
        [DllImport("libEGL.so.1")] static extern uint eglBindAPI(uint api);
        [DllImport("libEGL.so.1")] static extern uint eglChooseConfig(IntPtr display, int[] attributes, out IntPtr config, int configSize, out int count);
        [DllImport("libEGL.so.1")] static extern IntPtr eglCreatePbufferSurface(IntPtr display, IntPtr config, int[] attributes);
        [DllImport("libEGL.so.1")] static extern IntPtr eglCreateContext(IntPtr display, IntPtr config, IntPtr shareContext, int[] attributes);
        [DllImport("libEGL.so.1")] static extern uint eglMakeCurrent(IntPtr display, IntPtr drawSurface, IntPtr readSurface, IntPtr context);
        [DllImport("libEGL.so.1")] static extern IntPtr eglGetCurrentContext();
        [DllImport("libEGL.so.1")] static extern uint eglDestroyContext(IntPtr display, IntPtr context);
        [DllImport("libEGL.so.1")] static extern uint eglDestroySurface(IntPtr display, IntPtr surface);
        [DllImport("libEGL.so.1")] static extern uint eglTerminate(IntPtr display);
        [DllImport("libEGL.so.1")] static extern int eglGetError();

        IntPtr display, config, surface, context;
        bool initialized;

        public bool IsCurrent { get { return context != IntPtr.Zero && eglGetCurrentContext() == context; } }

        public void Create()
        {
            if (context != IntPtr.Zero) throw new InvalidOperationException("EGL context already exists.");
            try
            {
                display = TryGetSurfacelessDisplay();
                int major, minor;
                if (display == IntPtr.Zero || eglInitialize(display, out major, out minor) == 0)
                {
                    display = eglGetDisplay(IntPtr.Zero);
                    if (display == IntPtr.Zero || eglInitialize(display, out major, out minor) == 0)
                        throw EglFailure("eglInitialize");
                }
                initialized = true;
                if (eglBindAPI(EGL_OPENGL_API) == 0) throw EglFailure("eglBindAPI(EGL_OPENGL_API)");

                int[] configAttributes = { EGL_SURFACE_TYPE, EGL_PBUFFER_BIT, EGL_RENDERABLE_TYPE, EGL_OPENGL_BIT,
                    EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8, EGL_DEPTH_SIZE, 24, EGL_NONE };
                int count;
                if (eglChooseConfig(display, configAttributes, out config, 1, out count) == 0 || count < 1 || config == IntPtr.Zero)
                    throw EglFailure("eglChooseConfig(pbuffer/OpenGL)");

                surface = eglCreatePbufferSurface(display, config, new[] { EGL_WIDTH, 1, EGL_HEIGHT, 1, EGL_NONE });
                if (surface == IntPtr.Zero) throw EglFailure("eglCreatePbufferSurface");

                int[] contextAttributes = { EGL_CONTEXT_MAJOR_VERSION_KHR, 3, EGL_CONTEXT_MINOR_VERSION_KHR, 3,
                    EGL_CONTEXT_OPENGL_PROFILE_MASK_KHR, EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT_KHR, EGL_NONE };
                context = eglCreateContext(display, config, IntPtr.Zero, contextAttributes);
                if (context == IntPtr.Zero) throw EglFailure("eglCreateContext(OpenGL 3.3 core)");
                MakeCurrent();
            }
            catch
            {
                Destroy();
                throw;
            }
        }

        static IntPtr TryGetSurfacelessDisplay()
        {
            IntPtr address = eglGetProcAddress("eglGetPlatformDisplayEXT");
            if (address == IntPtr.Zero) return IntPtr.Zero;
            var getPlatformDisplay = (GetPlatformDisplayExt)Marshal.GetDelegateForFunctionPointer(address, typeof(GetPlatformDisplayExt));
            return getPlatformDisplay(EGL_PLATFORM_SURFACELESS_MESA, IntPtr.Zero, IntPtr.Zero);
        }

        internal static bool IsLinuxPlatform()
        {
            try { return File.Exists("/proc/sys/kernel/ostype") && String.Equals(File.ReadAllText("/proc/sys/kernel/ostype").Trim(), "Linux", StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        public void MakeCurrent()
        {
            if (context == IntPtr.Zero || surface == IntPtr.Zero) throw new ObjectDisposedException("EglContext");
            if (eglMakeCurrent(display, surface, surface, context) == 0) throw EglFailure("eglMakeCurrent");
        }

        public void ReleaseCurrent()
        {
            if (display != IntPtr.Zero && eglMakeCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0)
                throw EglFailure("eglMakeCurrent(release)");
        }

        public IntPtr GetProc(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("OpenGL symbol name is required.", "name");
            IntPtr address = eglGetProcAddress(name);
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException("EGL could not resolve OpenGL symbol: " + name);
            return address;
        }

        void Destroy()
        {
            try { if (display != IntPtr.Zero) eglMakeCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
            try { if (display != IntPtr.Zero && context != IntPtr.Zero) eglDestroyContext(display, context); } catch (Exception) { }
            context = IntPtr.Zero;
            try { if (display != IntPtr.Zero && surface != IntPtr.Zero) eglDestroySurface(display, surface); } catch (Exception) { }
            surface = IntPtr.Zero;
            try { if (initialized && display != IntPtr.Zero) eglTerminate(display); } catch (Exception) { }
            initialized = false; display = config = IntPtr.Zero;
        }

        static InvalidOperationException EglFailure(string operation)
        {
            int error;
            try { error = eglGetError(); } catch (Exception) { error = 0; }
            return new InvalidOperationException(operation + " failed (EGL error 0x" + error.ToString("X4") + ").");
        }

        public void Dispose() { Destroy(); }
    }
}
