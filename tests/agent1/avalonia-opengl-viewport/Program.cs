using System;
using Dqix.Rendering;
using Dqix.Rendering.OpenGL;
using DqixAvalonia.Controls;

static class Program
{
    static int checks;
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception("FAIL " + message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    static int Main()
    {
        Check(OpenGlContextSelector.Select(true, false) == OpenGlContextKind.Wgl, "Windows selects WGL for the shared OpenGL backend");
        Check(OpenGlContextSelector.Select(false, true) == OpenGlContextKind.Egl, "Linux selects EGL for the shared OpenGL backend");
        var unsupported = false;
        try { OpenGlContextSelector.Select(false, false); }
        catch (PlatformNotSupportedException) { unsupported = true; }
        Check(unsupported, "unsupported platform is rejected clearly");

        using var renderer = new DqixOpenGlViewportRenderer(() => new MissingContextBackend());
        var rendered = renderer.TryRender(new RenderScene(), new RenderCamera(), new RenderFrameOptions(), out var frame);
        Check(!rendered, "missing GL context returns unavailable instead of throwing");
        Check(frame is null && renderer.Status.Contains("GPU unavailable: GL context unavailable", StringComparison.Ordinal),
            "missing GL context exposes a clear unavailable status");
        Console.WriteLine("Avalonia OpenGL viewport checks: " + checks);
        return 0;
    }

    sealed class MissingContextBackend : IRenderBackend
    {
        public string Name => "test OpenGL";
        public RenderBackendKind Kind => RenderBackendKind.OpenGL;
        public bool IsInitialized => false;
        public bool HasScene => false;
        public void Initialize() => throw new InvalidOperationException("GL context unavailable");
        public string DescribeDevice() => "unavailable";
        public RenderUploadStats UploadScene(RenderScene scene) => throw new InvalidOperationException("not initialized");
        public RenderFrameResult RenderFrame(RenderCamera camera, RenderFrameOptions options, RenderPose pose = null) => throw new InvalidOperationException("not initialized");
        public void ReleaseScene() { }
        public void Dispose() { }
    }
}
