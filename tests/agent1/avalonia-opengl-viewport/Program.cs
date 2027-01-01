using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Dqix.Rendering;
using Dqix.Rendering.OpenGL;
using DqixAvalonia.Controls;
using DqixAvalonia;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;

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

        var previousWorkspace = Environment.GetEnvironmentVariable(WorkspaceDiscovery.EnvironmentVariable);
        var root = Path.Combine(Path.GetTempPath(), "dqix-linux-startup-" + Guid.NewGuid().ToString("N"));
        var oldPrefs = Path.Combine(root, "prefs.json");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "SEMANTIC_INDEX"));
            File.WriteAllText(Path.Combine(root, "SEMANTIC_INDEX", "semantic-index.json"), "{}");
            Environment.SetEnvironmentVariable(WorkspaceDiscovery.EnvironmentVariable, root);
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            var startup = PortableAppStartup.Create(new[] { "--prefs", oldPrefs });
            Check(startup.Location.IsAvailable && Path.GetFullPath(startup.Location.Root) == Path.GetFullPath(root),
                "portable startup resolves DQIX_WORKSPACE as a prepared workspace");
            Check(startup.Window is MainWindow && startup.Window.DataContext is MainWindowViewModel,
                "portable startup constructs the Avalonia main window");
            Check(!AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "DQIXAssetExplorer"),
                "portable startup does not load the Windows Desktop services assembly");
            startup.Thumbnails.Dispose();
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkspaceDiscovery.EnvironmentVariable, previousWorkspace);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
        Console.WriteLine("Avalonia OpenGL viewport and portable startup checks: " + checks);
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
