using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DqixAvalonia;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;
using Dqix.Working;
using SkiaSharp;
using System.Reflection;
using System.Text;

if (args.Length != 3) throw new ArgumentException("Usage: <prepared-workspace> <source-build-root> <capture-folder>");
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var workspace = Path.GetFullPath(args[0]);
var sourceWorkspace = Path.GetFullPath(args[1]);
var captureFolder = Path.GetFullPath(args[2]);
Directory.CreateDirectory(captureFolder);
Environment.SetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS", Path.Combine(captureFolder, "mainwindow-flow.log"));
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
Console.WriteLine("OFFSCREEN_PHASE|setup");

var preferencesPath = Path.Combine(captureFolder, "offscreen-preferences.json");
var preferencesService = new PreferencesService(preferencesPath);
var preferences = preferencesService.Load();
using var thumbnails = new WorkspaceThumbnailService(workspace);
var location = new WorkspaceLocation { Root = workspace, AttemptedPath = workspace, Source = "offscreen prepared workspace" };
var semantic = DqixSemanticIndex.Load(workspace, "");
if (!semantic.IsLoaded) throw new InvalidDataException("Semantic index unavailable: " + semantic.StatusMessage);
var selectedEntities = new[] { "monster:0007", "monster:0127", "monster:0263" }
    .Select(id => semantic.Get(id) ?? throw new InvalidDataException("Semantic monster is absent: " + id))
    .ToArray();
var localUnpacked = Path.Combine(workspace, "UNPACKED");
Directory.CreateDirectory(localUnpacked);
var inventoryPackages = semantic.Entities
    .Select(entity => (Entity: entity, Resource: entity.FindResourceByRole("model")))
    .Where(item => item.Resource is not null && StringComparer.OrdinalIgnoreCase.Equals(item.Resource.Confidence, "verified"))
    .Select(item => DqixTextureInspectorModelRef.FromMemberPath(item.Entity.EntityId, item.Resource!.RelativePath).ArchiveRelativePath)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
foreach (var archivePath in inventoryPackages)
{
    var sourcePackage = Path.GetFullPath(Path.Combine(sourceWorkspace, "UNPACKED", archivePath));
    var localPackage = Path.GetFullPath(Path.Combine(localUnpacked, archivePath));
    if (!localPackage.StartsWith(localUnpacked + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The selected model package escapes the J: evidence workspace.");
    Directory.CreateDirectory(Path.GetDirectoryName(localPackage)!);
    if (!File.Exists(localPackage)) File.Copy(sourcePackage, localPackage);
    Console.WriteLine($"OFFSCREEN_PACKAGE|member={archivePath}|bytes={new FileInfo(localPackage).Length}");
}
Console.WriteLine($"OFFSCREEN_INVENTORY|verifiedModelPackages={inventoryPackages.Length}");
var firstResource = selectedEntities[0].FindResourceByRole("model")!;
var firstReference = DqixTextureInspectorModelRef.FromMemberPath(selectedEntities[0].EntityId, firstResource.RelativePath);
var directInspectorResult = new DqixTextureInspector(workspace).Inspect(firstReference, new[] { firstReference });
Console.WriteLine($"OFFSCREEN_DIRECT_INSPECTOR|model={selectedEntities[0].ModelCode}|bindings={directInspectorResult.MaterialBindingCount}|textures={directInspectorResult.Textures.Count}|palettes={directInspectorResult.Palettes.Count}");
var options = AppLaunchOptions.Parse(new[]
{
    "--workspace", workspace, "--category", "monsters", "--select", selectedEntities[0].EntityId, "--tab", "textures",
    "--preferences", preferencesPath
});
var viewModel = new MainWindowViewModel(
    new PreparedWorkspaceCatalogService(workspace), thumbnails, preferencesService, preferences, location, options,
    newLocation => (new PreparedWorkspaceCatalogService(newLocation.Root), new WorkspaceThumbnailService(newLocation.Root)));
Console.WriteLine("OFFSCREEN_PHASE|viewmodel");
var sourceCheckpoint = CheckpointLocator.Find(sourceWorkspace)
    ?? throw new InvalidDataException("The offscreen workspace has no accepted checkpoint.");
using var startup = StartupService.Open(sourceWorkspace, sourceCheckpoint.Checkpoint, Path.Combine(captureFolder, "startup-cache"), CancellationToken.None, _ => { });
var window = new MainWindow(viewModel)
{
    Width = 900,
    Height = 850.0 / 1.5,
    Position = new PixelPoint(-6000, -6000),
    SystemDecorations = SystemDecorations.None
};
typeof(MainWindow).GetField("_modelStartup", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, startup);
Console.WriteLine("OFFSCREEN_PHASE|window");
window.Show();
Console.WriteLine("OFFSCREEN_PHASE|shown");

static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, string description, Func<string>? status = null)
{
    var deadline = DateTime.UtcNow + timeout;
    var nextStatus = DateTime.UtcNow;
    while (DateTime.UtcNow < deadline)
    {
        if (predicate()) return;
        if (status is not null && DateTime.UtcNow >= nextStatus)
        {
            Console.WriteLine("OFFSCREEN_WAIT|" + description + "|" + status());
            nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        }
        await Task.Delay(20);
    }
    throw new TimeoutException("Timed out while waiting for " + description);
}

async Task CaptureAllAsync()
{
    try
    {
        var ids = new[] { "monster:0007", "monster:0127", "monster:0263" };
        var labels = new[] { "z011a-alpha", "z045b", "z084b" };
        for (var i = 0; i < ids.Length; i++)
        {
            Console.WriteLine("OFFSCREEN_PHASE|select|" + ids[i]);
            if (i > 0)
            {
                var item = viewModel.BrowserItems.SingleOrDefault(candidate => StringComparer.Ordinal.Equals(candidate.Record.Id, ids[i]));
                if (item is null) throw new InvalidDataException("Selected monster is not present in the prepared catalog: " + ids[i]);
                await viewModel.UpdateSelectionAsync(item, new[] { item });
            }

            TextureInspectorPanel? panel = null;
            await WaitUntilAsync(() =>
            {
                panel = window.GetVisualDescendants().OfType<TextureInspectorPanel>().FirstOrDefault();
                return viewModel.SelectedAsset?.Record.Id == ids[i]
                    && viewModel.ActiveTab?.Kind == TabKind.Textures
                    && viewModel.ShowModelWorkspace
                    && !viewModel.ShowDetailSections
                    && panel is { IsVisible: true }
                    && panel.Bounds.Width > 0
                    && panel.SelectedTexture is not null;
            }, TimeSpan.FromMinutes(5), "loaded inspector content for " + ids[i], () =>
                $"selected={viewModel.SelectedAsset?.Record.Id ?? "null"};tab={viewModel.ActiveTab?.Kind};loading={viewModel.IsLoading};error={viewModel.LoadError ?? "none"};host={window.GetVisualDescendants().OfType<MonsterWorkflowNativeHost>().FirstOrDefault()?.SelectedModelCode ?? "none"};panel={panel?.IsVisible};bounds={panel?.Bounds};texture={panel?.SelectedTexture?.Name ?? "null"};panelText={string.Join(" / ", panel?.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(text => !string.IsNullOrWhiteSpace(text)) ?? Array.Empty<string>())}");
            if (panel is null || viewModel.SelectedAsset?.Record.Id != ids[i] || !panel.IsVisible || panel.Bounds.Width <= 0 || panel.SelectedTexture is null)
                throw new TimeoutException($"MainWindow did not show loaded texture inspector content for {ids[i]}; selected={viewModel.SelectedAsset?.Record.Id}; panel={panel?.IsVisible}; bounds={panel?.Bounds}; texture={panel?.SelectedTexture?.Name}");

            window.Measure(new Size(900, 850.0 / 1.5));
            window.Arrange(new Rect(0, 0, 900, 850.0 / 1.5));
            var path = Path.Combine(captureFolder, labels[i] + "-mainwindow-textures.png");
            using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
            {
                target.Render(window);
                target.Save(path);
            }
            using var bitmap = SKBitmap.Decode(path) ?? throw new InvalidDataException("Capture could not be decoded: " + path);
            var background = bitmap.GetPixel(5, 5);
            var detailPixels = 0;
            for (var y = 210; y < bitmap.Height; y += 2)
                for (var x = 660; x < bitmap.Width; x += 2)
                {
                    var color = bitmap.GetPixel(x, y);
                    if (Math.Abs(color.Red - background.Red) + Math.Abs(color.Green - background.Green) + Math.Abs(color.Blue - background.Blue) > 48) detailPixels++;
                }
            var detailPercent = detailPixels * 4.0 / (690 * 640) * 100.0;
            if (bitmap.Width != 1350 || bitmap.Height != 850 || detailPercent < 1)
                throw new InvalidDataException($"Inspector detail area appears blank for {ids[i]}: {bitmap.Width}x{bitmap.Height}, detail={detailPercent:F2}%.");
            Console.WriteLine($"MAINWINDOW_TEXTURE|asset={ids[i]}|texture={panel.SelectedTexture.Name}|panelBounds={panel.Bounds.Width:F1}x{panel.Bounds.Height:F1}|detailPixels={detailPercent:F2}%|{path}");
        }
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        Environment.ExitCode = 1;
    }
    finally
    {
        window.Close();
        Dispatcher.UIThread.ExitAllFrames();
    }
}

Dispatcher.UIThread.Post(() =>
{
    window.Show();
    _ = CaptureAllAsync();
});
Dispatcher.UIThread.MainLoop(CancellationToken.None);
