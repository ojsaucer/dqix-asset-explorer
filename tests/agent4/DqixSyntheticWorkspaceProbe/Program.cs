using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
using SkiaSharp;

if (args.Length != 3)
    throw new ArgumentException("Usage: <synthetic-workspace> <capture-and-report-folder> <report.json>");
var workspace = Path.GetFullPath(args[0]);
var outputFolder = Path.GetFullPath(args[1]);
var reportPath = Path.GetFullPath(args[2]);
Directory.CreateDirectory(outputFolder);
if (Directory.Exists(outputFolder))
{
    var prefsPath = Path.Combine(outputFolder, "preferences.json");
    if (File.Exists(prefsPath)) File.Delete(prefsPath);
}
Environment.SetEnvironmentVariable("DQIX_WORKSPACE", null);
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var exitCode = 0;
var threadId = Environment.CurrentManagedThreadId;
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        await RunAsync();
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        exitCode = 1;
    }
    finally
    {
        Dispatcher.UIThread.ExitAllFrames();
    }
});
Dispatcher.UIThread.MainLoop(CancellationToken.None);
return exitCode;

async Task RunAsync()
{
    var openClock = Stopwatch.StartNew();
    var location = WorkspaceDiscovery.Locate(workspace, null);
    if (!location.IsAvailable)
        throw new InvalidDataException("The synthetic workspace did not resolve: " + (location.Error ?? "unknown"));
    var preferencesPath = Path.Combine(outputFolder, "preferences.json");
    var preferencesService = new PreferencesService(preferencesPath);
    var preferences = preferencesService.Load();
    using var thumbnails = new WorkspaceThumbnailService(location.Root);
    var options = AppLaunchOptions.Parse(new[]
    {
        "--workspace", workspace,
        "--category", "monsters",
        "--select", "monster:9001",
        "--tab", "Statistics",
        "--preferences", preferencesPath
    });
    var viewModel = new MainWindowViewModel(
        new PreparedWorkspaceCatalogService(location.Root), thumbnails, preferencesService, preferences, location, options,
        newLocation => (new PreparedWorkspaceCatalogService(newLocation.Root), new WorkspaceThumbnailService(newLocation.Root)));
    await viewModel.InitializeAsync();
    var listReadyMs = openClock.Elapsed.TotalMilliseconds;

    if (!viewModel.HasWorkspace) throw new InvalidDataException("No workspace became active. LoadError: " + (viewModel.LoadError ?? "none"));
    if (!string.IsNullOrEmpty(viewModel.LoadError)) throw new InvalidDataException("LoadError: " + viewModel.LoadError);
    if (viewModel.BrowserItems.Count == 0) throw new InvalidDataException("The monster list is empty.");
    var selected = viewModel.SelectedAsset ?? throw new InvalidDataException("No asset is selected after startup.");
    if (!string.Equals(selected.Record.Id, "monster:9001", StringComparison.Ordinal))
        throw new InvalidDataException("Expected monster:9001 to be selected, got " + selected.Record.Id);
    if (!string.Equals(selected.Record.Name, "Synthetic Quad", StringComparison.Ordinal))
        throw new InvalidDataException("Unexpected synthetic monster name: " + selected.Record.Name);
    var initialTab = viewModel.ActiveTab?.Kind.ToString();
    if (!string.Equals(initialTab, "Statistics", StringComparison.Ordinal))
        throw new InvalidDataException("Expected the Statistics tab from --tab=Statistics, got " + (initialTab ?? "none"));

    var window = new MainWindow(viewModel)
    {
        Width = 900,
        Height = 850.0 / 1.5,
        Position = new PixelPoint(-6000, -6000),
        SystemDecorations = SystemDecorations.None
    };
    window.Show();
    await WaitUntilAsync(() =>
        viewModel.PreviewState == PreviewLoadState.Ready
        && window.GetVisualDescendants().OfType<Image>().Any(image => image.Source is not null && image.IsVisible),
        TimeSpan.FromSeconds(20), "selected monster preview and thumbnail images to load");
    await Task.Delay(400);

    var logicalWidth = 900.0;
    var logicalHeight = 850.0 / 1.5;
    window.Measure(new Size(logicalWidth, logicalHeight));
    window.Arrange(new Rect(0, 0, logicalWidth, logicalHeight));
    var capturePath = Path.Combine(outputFolder, "synthetic-workspace-statistics.png");
    var renderClock = Stopwatch.StartNew();
    using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
    {
        target.Render(window);
        target.Save(capturePath);
    }
    renderClock.Stop();
    var pixel = CheckPixels(capturePath);
    if (!pixel.NotBlank)
        throw new InvalidDataException($"The captured interface is blank: uniqueColors={pixel.DistinctColors}, nonBackgroundPercent={pixel.NonBackgroundPercent:F2}, colorfulPixels={pixel.ColorfulPixels}.");
    var firstFrameMs = openClock.Elapsed.TotalMilliseconds;
    var initialReportedTab = initialTab;

    // Switch to Preview to record what the native model host does with this synthetic workspace.
    var previewTab = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Preview);
    var previewCapturePath = Path.Combine(outputFolder, "synthetic-workspace-preview-tab.png");
    PixelSummary? previewPixel = null;
    var modelPreviewMessage = "";
    var modelHostPresent = false;
    var modelHostRenderedParts = 0;
    if (previewTab is not null)
    {
        viewModel.SelectTabCommand.Execute(previewTab);
        await Task.Delay(1200);
        var host = window.GetVisualDescendants().OfType<MonsterWorkflowNativeHost>().FirstOrDefault();
        modelHostPresent = host is not null;
        modelHostRenderedParts = host?.RenderedPartCount ?? 0;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
            var unavailable = texts.FirstOrDefault(text => text!.Contains("Model preview unavailable", StringComparison.OrdinalIgnoreCase));
            if (unavailable is not null) { modelPreviewMessage = unavailable; break; }
            if (host is not null && host.RenderedPartCount > 0) { modelPreviewMessage = "MODEL_RENDERED"; break; }
            await Task.Delay(100);
        }
        window.Measure(new Size(logicalWidth, logicalHeight));
        window.Arrange(new Rect(0, 0, logicalWidth, logicalHeight));
        using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
        {
            target.Render(window);
            target.Save(previewCapturePath);
        }
        previewPixel = CheckPixels(previewCapturePath);
        if (string.IsNullOrEmpty(modelPreviewMessage))
        {
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
            modelPreviewMessage = string.Join(" | ", texts.Where(text => text!.Contains("preview", StringComparison.OrdinalIgnoreCase) || text.Contains("renderer", StringComparison.OrdinalIgnoreCase) || text.Contains("checkpoint", StringComparison.OrdinalIgnoreCase)).Take(6));
            if (string.IsNullOrEmpty(modelPreviewMessage)) modelPreviewMessage = "No model preview message was found in the visual tree.";
        }
    }

    // Separate read-only catalog pass for warnings and counts.
    var snapshot = await new PreparedWorkspaceCatalogService(workspace).LoadAsync(CancellationToken.None);
    var categoryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    foreach (var pair in snapshot.Categories) categoryCounts[pair.Key] = pair.Value.Records.Count;
    window.Close();
    thumbnails.Dispose();
    openClock.Stop();

    var report = new Dictionary<string, object?>
    {
        ["schemaVersion"] = 1,
        ["kind"] = "dqix-synthetic-workspace-probe",
        ["workspace"] = workspace,
        ["capturePath"] = capturePath,
        ["previewCapturePath"] = previewCapturePath,
        ["romEnvironmentUnset"] = Environment.GetEnvironmentVariable("DQIX_WORKSPACE") is null,
        ["hasWorkspace"] = viewModel.HasWorkspace,
        ["loadError"] = viewModel.LoadError,
        ["workspaceName"] = viewModel.WorkspaceName,
        ["browserItems"] = viewModel.BrowserItems.Count,
        ["selectedId"] = selected.Record.Id,
        ["selectedName"] = selected.Record.Name,
        ["selectedSubtitle"] = selected.Record.Subtitle,
        ["selectedPreviewState"] = viewModel.PreviewState.ToString(),
        ["activeTab"] = initialReportedTab,
        ["afterSwitchActiveTab"] = viewModel.ActiveTab?.Kind.ToString(),
        ["tabCount"] = viewModel.Tabs.Count,
        ["categoryCounts"] = categoryCounts,
        ["catalogTextureCount"] = snapshot.TextureCount,
        ["catalogSemanticEntityCount"] = snapshot.SemanticEntityCount,
        ["catalogInventoryCount"] = snapshot.InventoryCount,
        ["catalogFontCount"] = snapshot.FontCount,
        ["catalogWarnings"] = snapshot.Warnings,
        ["timings"] = new Dictionary<string, object?>
        {
            ["openToListMs"] = Math.Round(listReadyMs, 1),
            ["firstRenderedFrameMs"] = Math.Round(firstFrameMs, 1),
            ["renderCallMs"] = Math.Round(renderClock.Elapsed.TotalMilliseconds, 1)
        },
        ["pixelCheck"] = new Dictionary<string, object?>
        {
            ["width"] = pixel.Width,
            ["height"] = pixel.Height,
            ["distinctColors"] = pixel.DistinctColors,
            ["nonBackgroundPercent"] = Math.Round(pixel.NonBackgroundPercent, 2),
            ["colorfulPixels"] = pixel.ColorfulPixels,
            ["notBlank"] = pixel.NotBlank,
            ["captureSha256"] = pixel.Sha256
        },
        ["previewPixelCheck"] = previewPixel is null ? null : new Dictionary<string, object?>
        {
            ["width"] = previewPixel.Width,
            ["height"] = previewPixel.Height,
            ["distinctColors"] = previewPixel.DistinctColors,
            ["nonBackgroundPercent"] = Math.Round(previewPixel.NonBackgroundPercent, 2),
            ["colorfulPixels"] = previewPixel.ColorfulPixels,
            ["notBlank"] = previewPixel.NotBlank,
            ["captureSha256"] = previewPixel.Sha256
        },
        ["modelPreview"] = new Dictionary<string, object?>
        {
            ["attempted"] = previewTab is not null,
            ["hostPresent"] = modelHostPresent,
            ["renderedParts"] = modelHostRenderedParts,
            ["message"] = modelPreviewMessage,
            ["note"] = modelHostRenderedParts > 0 ? "The native model host reported rendered parts." : "No native GPU model frame was rendered by the synthetic workspace; see message and README."
        },
        ["process"] = new Dictionary<string, object?>
        {
            ["isWindows"] = OperatingSystem.IsWindows(),
            ["dotnet"] = Environment.Version.ToString(),
            ["uiThreadId"] = threadId
        }
    };
    File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    Console.WriteLine($"SYNTHETIC_PROBE|workspace={workspace}|items={viewModel.BrowserItems.Count}|selected={selected.Record.Id}|openToListMs={listReadyMs:F1}|firstFrameMs={firstFrameMs:F1}|capture={capturePath}|notBlank={pixel.NotBlank}|uniqueColors={pixel.DistinctColors}");
    Console.WriteLine("SYNTHETIC_PROBE_MODEL|message=" + modelPreviewMessage);
}

static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, string description)
{
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        if (predicate()) return;
        await Task.Delay(50);
    }
    throw new TimeoutException("Timed out while waiting for " + description + ".");
}

static PixelSummary CheckPixels(string path)
{
    using var bitmap = SKBitmap.Decode(path) ?? throw new InvalidDataException("Capture could not be decoded: " + path);
    var background = bitmap.GetPixel(5, 5);
    var colours = new HashSet<uint>();
    var sampled = 0;
    var nonBackground = 0;
    var colorful = 0;
    for (var y = 0; y < bitmap.Height; y += 2)
    {
        for (var x = 0; x < bitmap.Width; x += 2)
        {
            var colour = bitmap.GetPixel(x, y);
            sampled++;
            colours.Add((uint)((colour.Red << 16) | (colour.Green << 8) | colour.Blue));
            if (Math.Abs(colour.Red - background.Red) + Math.Abs(colour.Green - background.Green) + Math.Abs(colour.Blue - background.Blue) > 48)
                nonBackground++;
            var max = Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));
            var min = Math.Min(colour.Red, Math.Min(colour.Green, colour.Blue));
            if (max - min > 48 && max > 110) colorful++;
        }
    }
    var nonBackgroundPercent = sampled == 0 ? 0 : nonBackground * 100.0 / sampled;
    var notBlank = bitmap.Width == 1350 && bitmap.Height == 850 && colours.Count > 32 && nonBackgroundPercent > 2 && colorful > 100;
    using var stream = File.OpenRead(path);
    var sha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    return new PixelSummary(bitmap.Width, bitmap.Height, colours.Count, nonBackgroundPercent, colorful, notBlank, sha);
}

sealed record PixelSummary(int Width, int Height, int DistinctColors, double NonBackgroundPercent, int ColorfulPixels, bool NotBlank, string Sha256);
