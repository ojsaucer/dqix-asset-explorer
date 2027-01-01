using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DqixAvalonia;
using DqixAvalonia.Controls;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;
using SkiaSharp;
using Image = Avalonia.Controls.Image;
using Size = Avalonia.Size;
using Point = Avalonia.Point;

if (args.Length != 3 && args.Length != 4)
    throw new ArgumentException("Usage: <synthetic-workspace> <capture-and-report-folder> <report.json> [full|minimal]");
var workspace = Path.GetFullPath(args[0]);
var outputFolder = Path.GetFullPath(args[1]);
var reportPath = Path.GetFullPath(args[2]);
var mode = args.Length == 4 ? args[3].Trim().ToLowerInvariant() : "full";
if (mode != "full" && mode != "minimal")
    throw new ArgumentException("Mode must be full or minimal.");
var expectModel = mode == "full";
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

    // Switch to Preview. In full mode the native model host must load the synthetic model and
    // present a rendered 3D frame; in minimal mode it must report the explicit unavailable reason.
    var previewTab = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Preview);
    var previewCapturePath = Path.Combine(outputFolder, "synthetic-workspace-preview-tab.png");
    var previewFramePath = Path.Combine(outputFolder, "synthetic-workspace-preview-frame.png");
    PixelSummary? previewPixel = null;
    PixelSummary? previewFramePixel = null;
    var modelPreviewMessage = "";
    var modelHostPresent = false;
    var modelHostRenderedParts = 0;
    var modelHostRenderedTextures = 0;
    var modelSelectedCode = "";
    var viewportBackend = "";
    var viewportReason = "";
    var meshTriangles = 0;
    var meshParts = 0;
    var attachedAnimations = 0;
    var clipCount = 0;
    var browserLastError = "";
    var modelFrameMs = 0.0;
    if (previewTab is not null)
    {
        viewModel.SelectTabCommand.Execute(previewTab);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(expectModel ? 60 : 8);
        var modelReady = false;
        while (DateTime.UtcNow < deadline)
        {
            var host = window.GetVisualDescendants().OfType<MonsterWorkflowNativeHost>().FirstOrDefault();
            var viewport = window.GetVisualDescendants().OfType<ModelViewport>().FirstOrDefault();
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
            var unavailable = texts.FirstOrDefault(text => text!.Contains("Model preview unavailable", StringComparison.OrdinalIgnoreCase));
            if (host is not null)
            {
                modelHostPresent = true;
                modelHostRenderedParts = host.RenderedPartCount;
                modelHostRenderedTextures = host.RenderedTextureCount;
                modelSelectedCode = host.SelectedModelCode;
                var details = ReadBrowserDetails(host);
                if (string.IsNullOrEmpty(browserLastError)) browserLastError = details.LastError;
                meshTriangles = details.Triangles;
                meshParts = details.MeshParts;
                attachedAnimations = details.AttachedAnimations;
                clipCount = details.ClipCount;
            }
            if (viewport is not null)
            {
                viewportBackend = viewport.Backend;
                viewportReason = viewport.Reason;
            }

            if (expectModel)
            {
                var framePresented = viewport is not null
                    && viewport.Bounds.Width >= 80 && viewport.Bounds.Height >= 80
                    && modelHostRenderedParts > 0
                    && !string.Equals(viewportBackend, "unavailable", StringComparison.OrdinalIgnoreCase)
                    && !viewportReason.StartsWith("No renderer frame has been presented", StringComparison.Ordinal);
                if (framePresented)
                {
                    modelFrameMs = openClock.Elapsed.TotalMilliseconds;
                    modelPreviewMessage = "MODEL_RENDERED";
                    modelReady = true;
                    break;
                }
                if (unavailable is not null)
                {
                    modelPreviewMessage = unavailable;
                    break;
                }
                if (modelHostPresent && !string.IsNullOrEmpty(browserLastError) && modelHostRenderedParts == 0 && DateTime.UtcNow > deadline.AddSeconds(-45))
                {
                    modelPreviewMessage = "Model preview failed: " + browserLastError;
                    break;
                }
            }
            else
            {
                if (unavailable is not null)
                {
                    modelPreviewMessage = unavailable;
                    modelReady = true;
                    break;
                }
            }
            await Task.Delay(100);
            // The native model host dispatches load completion through its WinForms handle.
            // Pump that queue while the Avalonia dispatcher waits for the frame.
            System.Windows.Forms.Application.DoEvents();
        }
        if (expectModel && modelReady)
        {
            await Task.Delay(350);
            _ = window.GetVisualDescendants().OfType<MonsterWorkflowNativeHost>().FirstOrDefault();
            var host = window.GetVisualDescendants().OfType<MonsterWorkflowNativeHost>().FirstOrDefault();
            if (host is not null)
            {
                modelHostRenderedParts = host.RenderedPartCount;
                modelHostRenderedTextures = host.RenderedTextureCount;
                var details = ReadBrowserDetails(host);
                meshTriangles = details.Triangles;
                meshParts = details.MeshParts;
                attachedAnimations = details.AttachedAnimations;
                clipCount = details.ClipCount;
                if (string.IsNullOrEmpty(browserLastError)) browserLastError = details.LastError;
            }
            var viewport = window.GetVisualDescendants().OfType<ModelViewport>().FirstOrDefault();
            if (viewport is not null)
            {
                viewportBackend = viewport.Backend;
                viewportReason = viewport.Reason;
            }
        }
        window.Measure(new Size(logicalWidth, logicalHeight));
        window.Arrange(new Rect(0, 0, logicalWidth, logicalHeight));
        using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
        {
            target.Render(window);
            target.Save(previewCapturePath);
        }
        previewPixel = CheckPixels(previewCapturePath);
        if (expectModel)
        {
            var viewport = window.GetVisualDescendants().OfType<ModelViewport>().FirstOrDefault();
            if (viewport is not null && viewport.Bounds.Width > 0 && viewport.Bounds.Height > 0)
            {
                var origin = viewport.TranslatePoint(new Point(0, 0), window) ?? new Point(0, 0);
                var scaleX = 1350.0 / logicalWidth;
                var scaleY = 850.0 / logicalHeight;
                var x = Math.Clamp((int)Math.Floor(origin.X * scaleX), 0, 1349);
                var y = Math.Clamp((int)Math.Floor(origin.Y * scaleY), 0, 849);
                var w = Math.Clamp((int)Math.Ceiling(viewport.Bounds.Width * scaleX), 1, 1350 - x);
                var h = Math.Clamp((int)Math.Ceiling(viewport.Bounds.Height * scaleY), 1, 850 - y);
                previewFramePixel = CheckCropPixels(previewCapturePath, previewFramePath, x, y, w, h);
            }
            // The gate test decides whether the viewport frame is acceptable; the probe records it.
        }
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
        ["mode"] = mode,
        ["workspace"] = workspace,
        ["capturePath"] = capturePath,
        ["previewCapturePath"] = previewCapturePath,
        ["previewFramePath"] = previewFramePixel is null ? null : previewFramePath,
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
            ["renderCallMs"] = Math.Round(renderClock.Elapsed.TotalMilliseconds, 1),
            ["firstModelFrameMs"] = Math.Round(modelFrameMs, 1)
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
        ["viewportPixelCheck"] = previewFramePixel is null ? null : new Dictionary<string, object?>
        {
            ["width"] = previewFramePixel.Width,
            ["height"] = previewFramePixel.Height,
            ["distinctColors"] = previewFramePixel.DistinctColors,
            ["nonBackgroundPercent"] = Math.Round(previewFramePixel.NonBackgroundPercent, 2),
            ["colorfulPixels"] = previewFramePixel.ColorfulPixels,
            ["notBlank"] = previewFramePixel.NotBlank,
            ["captureSha256"] = previewFramePixel.Sha256
        },
        ["modelPreview"] = new Dictionary<string, object?>
        {
            ["attempted"] = previewTab is not null,
            ["hostPresent"] = modelHostPresent,
            ["renderedParts"] = modelHostRenderedParts,
            ["renderedTextures"] = modelHostRenderedTextures,
            ["selectedModelCode"] = modelSelectedCode,
            ["meshTriangles"] = meshTriangles,
            ["meshParts"] = meshParts,
            ["attachedAnimations"] = attachedAnimations,
            ["clipCount"] = clipCount,
            ["viewportBackend"] = viewportBackend,
            ["viewportReason"] = viewportReason,
            ["browserLastError"] = browserLastError,
            ["frameMs"] = Math.Round(modelFrameMs, 1),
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
    Console.WriteLine($"SYNTHETIC_PROBE|mode={mode}|workspace={workspace}|items={viewModel.BrowserItems.Count}|selected={selected.Record.Id}|openToListMs={listReadyMs:F1}|firstFrameMs={firstFrameMs:F1}|capture={capturePath}|notBlank={pixel.NotBlank}|uniqueColors={pixel.DistinctColors}");
    Console.WriteLine("SYNTHETIC_PROBE_MODEL|message=" + modelPreviewMessage);
}

static (int Triangles, int MeshParts, int AttachedAnimations, int ClipCount, string LastError) ReadBrowserDetails(MonsterWorkflowNativeHost host)
{
    try
    {
        var field = typeof(MonsterWorkflowNativeHost).GetField("_modelBrowser", BindingFlags.NonPublic | BindingFlags.Instance);
        var browser = field?.GetValue(host);
        if (browser is null) return (0, 0, 0, 0, "");
        string lastError = Convert.ToString(browser.GetType().GetProperty("LastError")?.GetValue(browser)) ?? "";
        var result = browser.GetType().GetProperty("CurrentResult")?.GetValue(browser);
        if (result is null) return (0, 0, 0, 0, lastError);
        int attached = Convert.ToInt32(result.GetType().GetField("AttachedAnimations")?.GetValue(result) ?? 0);
        var mesh = result.GetType().GetField("Mesh")?.GetValue(result);
        if (mesh is null) return (0, 0, attached, 0, lastError);
        int triangles = Convert.ToInt32(mesh.GetType().GetProperty("Triangles")?.GetValue(mesh) ?? 0);
        var parts = mesh.GetType().GetField("Parts")?.GetValue(mesh) as System.Collections.ICollection;
        var clips = mesh.GetType().GetField("Clips")?.GetValue(mesh) as System.Collections.ICollection;
        return (triangles, parts?.Count ?? 0, attached, clips?.Count ?? 0, lastError);
    }
    catch (Exception error)
    {
        return (0, 0, 0, 0, "probe reflection: " + error.Message);
    }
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

static PixelSummary CheckCropPixels(string sourcePath, string cropPath, int x, int y, int width, int height)
{
    using var full = SKBitmap.Decode(sourcePath) ?? throw new InvalidDataException("Preview capture could not be decoded: " + sourcePath);
    using var crop = new SKBitmap();
    var rect = new SKRectI(x, y, x + width, y + height);
    if (!full.ExtractSubset(crop, rect))
        throw new InvalidDataException("The viewport rectangle is outside the preview capture: " + rect);
    using (var image = SKImage.FromBitmap(crop))
    using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
    using (var output = File.Create(cropPath))
        data.SaveTo(output);
    var background = crop.GetPixel(Math.Min(2, crop.Width - 1), Math.Min(2, crop.Height - 1));
    var colours = new HashSet<uint>();
    var sampled = 0;
    var nonBackground = 0;
    var colorful = 0;
    for (var py = 0; py < crop.Height; py += 2)
    {
        for (var px = 0; px < crop.Width; px += 2)
        {
            var colour = crop.GetPixel(px, py);
            sampled++;
            colours.Add((uint)((colour.Red << 16) | (colour.Green << 8) | colour.Blue));
            if (Math.Abs(colour.Red - background.Red) + Math.Abs(colour.Green - background.Green) + Math.Abs(colour.Blue - background.Blue) > 24)
                nonBackground++;
            var max = Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));
            var min = Math.Min(colour.Red, Math.Min(colour.Green, colour.Blue));
            if (max - min > 48 && max > 110) colorful++;
        }
    }
    var nonBackgroundPercent = sampled == 0 ? 0 : nonBackground * 100.0 / sampled;
    var notBlank = crop.Width >= 80 && crop.Height >= 80 && colours.Count > 4 && nonBackgroundPercent > 0.5;
    using var stream = File.OpenRead(cropPath);
    var sha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    return new PixelSummary(crop.Width, crop.Height, colours.Count, nonBackgroundPercent, colorful, notBlank, sha);
}

sealed record PixelSummary(int Width, int Height, int DistinctColors, double NonBackgroundPercent, int ColorfulPixels, bool NotBlank, string Sha256);
