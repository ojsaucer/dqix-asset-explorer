# Linux OpenGL context: EGL design (Agent 2, 2026-12-29)

Status: **design only, not implemented and not executed.** There is no Linux machine or runner in
this piece. Nothing in this document or in the repository claims that Linux rendering works.
The EGL path is the agreed design target for the Linux context seam; the only executed context
today is Windows WGL (hidden window, offscreen framebuffer), verified on this PC.

Master decision (2026-12-29): EGL is the design target for Linux because it works offscreen
without a display server, which fits the headless render path and the portability goal. GLX is
kept out of the critical path. It is added only as a documented fallback if EGL is proved
unworkable, and that proof plus a fallback proposal must come back to the master before any GLX
code is written.

## 1. What already exists (executed on Windows)

- `src/DqixRendering.OpenGL/WglContext.cs` defines the small seam
  `internal interface IGlContext : IDisposable { void Create(); void MakeCurrent(); IntPtr GetProc(string name); bool IsCurrent { get; } }`
  and the Windows implementation `WglContext` (hidden `WS_POPUP` window, `wglCreateContext`,
  `wglMakeCurrent`, `wglGetProcAddress`; the window is never shown).
- `OpenGLRenderBackend.CreateContext()` returns `new WglContext()`. Every GL entry point above
  OpenGL 1.1 is loaded dynamically through `IGlContext.GetProc` and called through typed
  delegates (`Gl.*`). The renderer itself (shaders, VAO-free 3.3 core attribute setup, FBO
  targets, bone texture, readback, `GLSL 330 core`) has no Win32 dependency.
- The backend renders to its own offscreen framebuffer; the native window/pbuffer of the context
  is never presented and may be 1x1. This is why a windowless Linux context is sufficient.
- The model viewport (`DqixGpuViewport` in `src/DqixDesktop/Models/DqixModelPreview.cs`) and the
  bench (`tools/DqixRenderBench`) both treat any context creation failure as a clean fallback:
  the backend constructor/`Initialize` throws, the probe exits non-zero, the viewport renders
  that frame with the software path and reports the failure in `GpuStatus`. A missing or broken
  EGL driver on Linux must take exactly that path, never crash or show a window.

## 2. EGL implementation plan (not started)

New file `src/DqixRendering.OpenGL/EglContext.cs` (net10.0, no Windows API; compiled only into
the OpenGL project, not into the PowerShell host on Windows). `IGlContext` stays unchanged;
`CreateContext()` selects `OperatingSystem.IsLinux() ? new EglContext() : new WglContext()`
(the Windows host compiles the same selection code, `OperatingSystem.IsLinux()` is always false
there).

### 2.1 EGL entry points

Use `NativeLibrary.Load("libEGL.so.1")` + `NativeLibrary.GetExport` (or `DllImport("libEGL.so.1")`
for the fixed EGL 1.4/1.5 functions) so the Linux build has no compile-time dependency on EGL
headers or a native shim. Required EGL calls:

| Call | Use |
| --- | --- |
| `eglGetProcAddress` | resolve client extensions (`eglGetPlatformDisplayEXT`, `eglCreatePlatformWindowSurfaceEXT` if needed) and GL entry points |
| `eglGetDisplay(EGL_DEFAULT_DISPLAY)` / `eglGetPlatformDisplayEXT` | open the display; try `EGL_PLATFORM_SURFACELESS_MESA` first when advertised, then the default display |
| `eglInitialize`, `eglTerminate` | display lifetime |
| `eglQueryString(display, EGL_EXTENSIONS/EGL_VERSION/EGL_CLIENT_APIS)` | extension gate |
| `eglBindAPI(EGL_OPENGL_API)` | request desktop OpenGL, not GLES |
| `eglChooseConfig` | choose an `EGL_PBUFFER_BIT` / `EGL_OPENGL_BIT` config with RGBA8888 and depth 24 when a pbuffer is needed |
| `eglCreateContext` | desktop OpenGL 3.3 core context (attribs below) |
| `eglCreatePbufferSurface` | 1x1 pbuffer fallback when surfaceless current is unavailable |
| `eglMakeCurrent` | make current (`EGL_NO_SURFACE` for surfaceless, or the 1x1 pbuffer) |
| `eglSwapBuffers` | not used; the backend reads its own FBO, nothing is presented |
| `eglDestroyContext`, `eglDestroySurface`, `eglReleaseThread`, `eglGetError` | teardown and error text |

`GetProc(name)` for the seam: try `eglGetProcAddress(name)` first; if null, try
`NativeLibrary.GetExport(glLibrary, name)` from `libGL.so.1` / the loaded Mesa library, because
some EGL implementations return null from `eglGetProcAddress` for core GL 1.1 functions
(`glActiveTexture`/`glBindTexture` style functions vary by driver; the loader must cover both).
`WglContext` already does the equivalent fallback through `wglGetProcAddress` plus
`opengl32.dll`.

### 2.2 Context attributes

```
EGL_CONTEXT_MAJOR_VERSION, 3
EGL_CONTEXT_MINOR_VERSION, 3
EGL_CONTEXT_OPENGL_PROFILE_MASK, EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT
EGL_CONTEXT_OPENGL_RESET_NOTIFICATION_STRATEGY, EGL_LOSE_CONTEXT_ON_RESET   (optional, if KHR_create_context)
EGL_NONE
```

The backend's shaders are `#version 330 core`; an EGL config that only offers GLES or GL < 3.3
must fail `Create()` with a clear error so the caller falls back. `EGL_CONTEXT_OPENGL_PROFILE_MASK`
requires `EGL_KHR_create_context` (EGL 1.5 core has it); check the extension string before use.

### 2.3 Surface strategy (priority order)

1. **Surfaceless** (`EGL_KHR_surfaceless_context` + `EGL_MESA_platform_surfaceless` or EGL 1.5
   `eglGetPlatformDisplay(EGL_PLATFORM_SURFACELESS_MESA, ...)`): no window system connection at
   all; `eglMakeCurrent(display, EGL_NO_SURFACE, EGL_NO_SURFACE, context)`. This is the preferred
   headless path and the reason EGL was chosen.
2. **Pbuffer fallback on the default display**: `eglChooseConfig` with `EGL_SURFACE_TYPE =
   EGL_PBUFFER_BIT`, create a 1x1 pbuffer surface, `eglMakeCurrent(display, surface, surface,
   context)`. Still no window and no display server required on Mesa's surfaceless/swrast EGL
   platform, but works with older EGL implementations. The surface is never presented.
3. **Fail cleanly**: if neither works, `Create()` throws with the `eglGetError` value and the
   extension strings; the viewport falls back to software and the bench reports the failure.

No X11/Wayland window or display connection is created. `eglGetDisplay(EGL_DEFAULT_DISPLAY)` on a
system with no `DISPLAY`/`WAYLAND_DISPLAY` may fail or return a software display depending on the
EGL platform; that is why step 1 tries the explicit surfaceless platform first, and why an
environment without a display server is part of the test plan below.

### 2.4 Context lifetime and thread rule

- `Create()` = load libraries, open display, initialise, choose config, create context (and
  pbuffer if used), make current once to validate. `IsCurrent` = `eglGetCurrentContext() == context`.
- `MakeCurrent()` is called at the start of `UploadScene`, `RenderFrame`, `ReleaseScene` and
  `Dispose` paths, exactly like WGL today. EGL contexts are current per thread; the viewport calls
  the backend on the UI thread, the benchmark on the main thread.
- `Dispose()` destroys the surface/context and calls `eglTerminate` only after all GL objects are
  deleted by the backend (the backend already deletes its FBO/buffers/textures before disposing
  the context). `eglReleaseThread` is called last.
- Context loss (`EGL_CONTEXT_LOST` / reset notification): `MakeCurrent` detects loss and throws;
  the viewport falls back to software for the frame; a later redesign may recreate the context
  once and re-upload the scene. Not needed for the first Linux slice.

### 2.5 Build and repository wiring

- `src/DqixRendering.OpenGL/DqixRendering.OpenGL.csproj` adds `<Compile Include="EglContext.cs" />`
  (EnableDefaultCompileItems is false). The project stays net10.0; the file uses only
  `System.Runtime.InteropServices.NativeLibrary`, no Win32 APIs.
- `src/DqixDesktop/DqixDesktop.csproj` links the OpenGL sources directly (same files the host
  compiles); the new EGL file is added to that link list when written so the exe can select it
  on Linux. The Windows PowerShell host (`DqixHostCompile.ps1`, `Initialize-DqixViewerStartup.ps1`,
  `Initialize-DqixSymbolsHelpers.ps1`, `CompileAll2.ps1`) keeps compiling only the WGL/OpenGL
  files it already lists, because it runs on Windows with C# 5 / .NET Framework where
  `OperatingSystem.IsLinux` and `NativeLibrary` do not exist. No new file under `src/DqixDesktop`
  is created, so the release/ownership lists are unchanged by this design.
- `DqixRendering` (the contract project) is not touched and stays net10.0 with no Windows-only
  APIs, per the contract sign-off condition.

## 3. Verification plan (none of it executed)

All steps require a Linux machine or runner, which does not exist in this piece.

1. Build on Linux with `dotnet build src/DqixRendering.OpenGL/DqixRendering.OpenGL.csproj -c Release`
   and `dotnet build tools/DqixRenderBench/DqixRenderBench.csproj -c Release`.
2. Headless run with no display server: unset `DISPLAY` and `WAYLAND_DISPLAY`, run
   `dotnet tools/DqixRenderBench/bin/Release/net10.0/DqixRenderBench.dll --scene <box.dqixscene> --out frame.png --report report.json --backend opengl --frames 120`.
   Check: exit 0; `report.json` says backend `OpenGL 3.3 (EGL)` (name to be set when implemented),
   `device` not empty, `pngSha256` written, the PNG has geometry pixels (not all background).
3. Software renderer under Mesa (llvmpipe) if no GPU: same command with `LIBGL_ALWAYS_SOFTWARE=1`
   or `EGL_PLATFORM=surfaceless`; confirm the surfaceless path is the one selected in the report.
4. Fidelity: compare the Linux GPU PNG against the Windows GPU reference PNG for the same scene
   and camera (allow a small per-channel tolerance for driver rounding), and against the software
   PNG per the existing `Compare-PngPair` metrics. Track exact-match fraction, differing pixels
   and mean absolute channel difference, reported with resolution.
5. Fallback: run with `libEGL.so.1` hidden/unavailable (or a bad config) and confirm the bench
   exits non-zero with a clear message and the viewport test falls back to software with
   `GpuStatus` naming the failure. No window may appear (check `DISPLAY` unset and no X/Wayland
   socket opened).
6. Record the result in a new slice report and in `dashboard/agent-2.json`; until then every
   report labels EGL "design only, unexecuted".

## 4. Risks and open questions

- Mesa version on a future runner must offer GL 3.3 core through EGL. Very old Mesa or GLES-only
  drivers may fail; that is a clean fallback, not a crash.
- `eglGetProcAddress` behaviour for core 1.1 functions differs between libEGL implementations; the
  `libGL.so.1` fallback is required and needs testing on at least Mesa and one other driver.
- Pixel format differences between llvmpipe and NVIDIA (rounding, alpha) will show in exact-match
  fidelity numbers; report them rather than hiding them.
- Surfaceless platform naming: EGL 1.5 `EGL_PLATFORM_SURFACELESS_MESA` (0x31DD) vs the
  `EGL_MESA_platform_surfaceless` extension query; both must be handled.
- GLX is **not** in the critical path. It would only be designed if EGL is proved unworkable on a
  real Linux runner, and that finding goes to the master first.

## 5. Status summary

| Item | State |
| --- | --- |
| Context seam `IGlContext` in `WglContext.cs` | Done, executed on Windows (WGL) |
| Windows WGL backend (hidden window, offscreen FBO) | Done, executed on Windows |
| EGL design (this document) | Done |
| `EglContext.cs` implementation | Not started |
| Linux build | Not run (no Linux machine or runner) |
| Linux headless run / fidelity compare | Not run; EGL is unexecuted and no Linux rendering is claimed |
| GLX | Not in the critical path; documented fallback only, needs proof and master approval first |
