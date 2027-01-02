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

        var texture = new DqixTextureInspectorTexture { Width = 2, Height = 2, FormatCode = 2, NativeData = new byte[] { 0xe4 } };
        var palette = new DqixTextureInspectorPalette { Identity = "verified-pal", NativeData = new byte[] { 0, 0, 31, 0, 0xe0, 3, 0, 0x7c } };
        texture.Palettes.Add(palette);
        var rgbaPixels = DqixTextureInspectorPixels.DecodedRgbaPixels(texture, palette);
        Check(rgbaPixels.SequenceEqual(new uint[] { 0x000000ff, 0xff0000ff, 0x00ff00ff, 0x0000ffff }),
            "shared Core decoder emits the verified palette's RGBA pixels");
        Check(DqixTextureInspectorPixels.PaletteIndexAt(texture, 1, 1) == 3 && DqixTextureInspectorPixels.PaletteIndexAt(texture, 2, 1) is null,
            "shared Core palette lookup returns stored indices and refuses out-of-range texels");

        var model = new DqixNsbmdModel { ModelName = "synthetic", Source = "stored fixture" };
        model.Nodes.Add(new DqixNsbmdNode { Index = 0, Parent = -1, Name = "joint-0" });
        var shape = new DqixNsbmdShape { Index = 0, Name = "triangle", MaterialIndex = 0 };
        shape.Positions.Add(new[] { 0f, 0f, 0f });
        shape.Positions.Add(new[] { 1f, 0f, 0f });
        shape.Positions.Add(new[] { 0f, 1f, 0f });
        shape.Triangles.AddRange(new[] { 0, 1, 2 });
        model.Shapes.Add(shape);
        model.Materials.Add(new DqixNsbmdMaterial { Index = 0, Name = "material-0" });
        model.RenderDraws.Add(new DqixNsbmdDraw { Ordinal = 0, ShapeIndex = 0, MaterialIndex = 0, NodeIndex = 0, Visible = true });
        model.Skins.Add(new DqixNsbmdSkin { MeshIndex = 0, Expression = new DqixSkinBone { Bone = 0 } });
        var stand = new DqixPortableNsbcaAnimation { Name = "Stand", Frames = 2 };
        var track = new DqixPortableNsbcaTrack { Index = 0, Target = 0, HasTranslation = true,
            TranslationX = new[] { 0.0, 2.0 }, TranslationY = new[] { 0.0, 0.0 }, TranslationZ = new[] { 0.0, 0.0 } };
        stand.Tracks.Add(track);
        var stand0 = DqixNsbmdSceneBuilder.Build(model, stand, 0);
        var stand1 = DqixNsbmdSceneBuilder.Build(model, stand, 1);
        Check(stand0.Parts[0].Vertices[0].Position.X == 0f && stand1.Parts[0].Vertices[0].Position.X == 2f,
            "portable Stand clip applies the stored joint translation at the selected frame");
        Check(stand1.Parts[0].Vertices[1].Position.X == 3f && stand1.BoundsCenter.X > stand0.BoundsCenter.X,
            "portable animated scene rebuild moves all skinned vertices and bounds together");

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
