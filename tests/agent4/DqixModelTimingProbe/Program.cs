using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DqixAvalonia;
using DqixAvalonia.Controls;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;
using Image = Avalonia.Controls.Image;

if (args.Length != 4)
    throw new ArgumentException("Usage: <workspace> <output-folder> <report.json> <plan.json>");
var workspace = Path.GetFullPath(args[0]);
var outputFolder = Path.GetFullPath(args[1]);
var reportPath = Path.GetFullPath(args[2]);
var planPath = Path.GetFullPath(args[3]);
Directory.CreateDirectory(outputFolder);
var plan = JsonSerializer.Deserialize<TimingPlan>(File.ReadAllText(planPath, Encoding.UTF8),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
    ?? throw new InvalidDataException("The timing plan could not be read: " + planPath);
if (plan.Targets.Count == 0) throw new InvalidDataException("The timing plan has no target models.");
if (string.IsNullOrWhiteSpace(plan.InitialModel)) throw new InvalidDataException("The timing plan has no initial model.");

Environment.SetEnvironmentVariable("DQIX_WORKSPACE", null);
Directory.CreateDirectory(outputFolder);
Environment.SetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS", Path.Combine(outputFolder, "mainwindow-flow.log"));
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var report = new TimingReport
{
    SchemaVersion = 1,
    Kind = "dqix-model-timing-report",
    Mode = plan.Mode,
    Workspace = workspace,
    PlanPath = planPath,
    StartedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
    Environment = BuildEnvironment(plan),
    CacheBefore = ReadCacheState(workspace),
    MemoryBefore = TakeSnapshot()
};
var exitCode = 0;
var openClock = Stopwatch.StartNew();
var threadId = Environment.CurrentManagedThreadId;
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
report.Environment.AppSetupMs = Math.Round(openClock.Elapsed.TotalMilliseconds, 3);

Dispatcher.UIThread.Post(async () =>
{
    try
    {
        await RunAsync();
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        report.Error = error.ToString();
        exitCode = 1;
    }
    finally
    {
        report.FinishedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        report.ProcessExitCode = exitCode;
        try
        {
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, ReportJsonOptions.Instance), new UTF8Encoding(false));
        }
        catch (Exception writeError)
        {
            Console.Error.WriteLine("Could not write timing report: " + writeError);
            exitCode = 1;
        }
        Dispatcher.UIThread.ExitAllFrames();
    }
});
Dispatcher.UIThread.MainLoop(CancellationToken.None);
return exitCode;

async Task RunAsync()
{
    var location = WorkspaceDiscovery.Locate(workspace, null);
    if (!location.IsAvailable)
        throw new InvalidDataException("The workspace did not resolve: " + (location.Error ?? "unknown"));
    var preferencesPath = Path.Combine(outputFolder, "timing-preferences.json");
    if (File.Exists(preferencesPath)) File.Delete(preferencesPath);
    var preferencesService = new PreferencesService(preferencesPath);
    var preferences = preferencesService.Load();
    using var thumbnails = new WorkspaceThumbnailService(location.Root);
    var options = AppLaunchOptions.Parse(new[]
    {
        "--workspace", workspace,
        "--category", "monsters",
        "--select", plan.InitialModel,
        "--tab", "Preview",
        "--preferences", preferencesPath
    });
    var viewModel = new MainWindowViewModel(
        new PreparedWorkspaceCatalogService(location.Root), thumbnails, preferencesService, preferences, location, options,
        newLocation => (new PreparedWorkspaceCatalogService(newLocation.Root), new WorkspaceThumbnailService(newLocation.Root)));
    var window = new MainWindow(viewModel)
    {
        Width = 900,
        Height = 850.0 / 1.5,
        Position = new PixelPoint(-6000, -6000),
        SystemDecorations = SystemDecorations.None
    };
    try
    {
        window.Show();

        // Open-to-first-frame uses the real MainWindow.OnOpened path: view model initialize,
        // StartupService.Open, model index open/build, initial selection, model load and GPU frame.
        var openDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(plan.OpenTimeoutSeconds);
        var viewModelReady = false;
        var initialFrameSeen = false;
        var indexReadyFirstSeenMs = 0.0;
        var recoveryUsed = false;
        var lastOpenDiagnostic = "";
        while (DateTime.UtcNow < openDeadline)
        {
            if (!viewModelReady && viewModel.HasWorkspace && viewModel.BrowserItems.Count > 0 && viewModel.SelectedAsset is not null)
            {
                viewModelReady = true;
                report.OpenToFirstFrame.ViewModelReadyMs = Round(openClock.Elapsed.TotalMilliseconds);
                if (!string.IsNullOrEmpty(viewModel.LoadError))
                    throw new InvalidDataException("Workspace load error: " + viewModel.LoadError);
            }
            var host = GetHost(window);
            if (host is not null)
            {
                var viewport = GetViewport(host);
                var selectedId = viewModel.SelectedAsset?.Record.Id ?? "";
                var frameOk = viewport is not null
                    && string.Equals(selectedId, plan.InitialModel, StringComparison.OrdinalIgnoreCase)
                    && FrameIsValid(host, viewport!, plan.InitialModelCode);
                if (frameOk)
                {
                    var openedViewport = viewport!;
                    report.OpenToFirstFrame.SelectedId = selectedId;
                    report.OpenToFirstFrame.SelectedName = viewModel.SelectedAsset?.Record.Name ?? "";
                    report.OpenToFirstFrame.SelectedModelCode = host.SelectedModelCode;
                    report.OpenToFirstFrame.ViewportBackend = openedViewport.Backend;
                    report.OpenToFirstFrame.ViewportReason = openedViewport.Reason;
                    report.OpenToFirstFrame.ViewportWidth = Round(openedViewport.Bounds.Width);
                    report.OpenToFirstFrame.ViewportHeight = Round(openedViewport.Bounds.Height);
                    report.OpenToFirstFrame.ViewportVisible = openedViewport.IsVisible && openedViewport.Bounds.Width >= 80 && openedViewport.Bounds.Height >= 80;
                    var details = ReadModelDetails(host);
                    report.OpenToFirstFrame.Joints = details.Joints;
                    report.OpenToFirstFrame.Triangles = details.Triangles;
                    report.OpenToFirstFrame.Parts = details.Parts;
                    report.OpenToFirstFrame.Textures = details.Textures;
                    report.OpenToFirstFrame.AttachedAnimations = details.AttachedAnimations;
                    report.OpenToFirstFrame.ClipCount = details.ClipCount;
                    report.OpenToFirstFrame.ContextId = details.ContextId;
                    report.OpenToFirstFrame.CacheHit = details.CacheHit;
                    report.OpenToFirstFrame.FirstFrameMs = Round(openClock.Elapsed.TotalMilliseconds);
                    Console.WriteLine($"MODEL_TIMING_OPEN|ms={report.OpenToFirstFrame.FirstFrameMs:F1}|viewModelReadyMs={report.OpenToFirstFrame.ViewModelReadyMs:F1}|model={plan.InitialModel}|code={host.SelectedModelCode}|backend={viewport.Backend}|reason={viewport.Reason}");
                    initialFrameSeen = true;
                    break;
                }
                var diagBrowser = GetPrivateField<object>(host, "_modelBrowser");
                var diagDetails = ReadModelDetails(host);
                var diagIndexReadyValue = diagBrowser is not null && ReadBoolMember(diagBrowser, "IndexReady");
                var diagIndexReady = diagBrowser is null ? "none" : Convert.ToString(diagBrowser.GetType().GetProperty("IndexReady")?.GetValue(diagBrowser));
                var diagIndexFailed = diagBrowser is null ? "none" : Convert.ToString(diagBrowser.GetType().GetProperty("IndexFailed")?.GetValue(diagBrowser));
                var diagBusy = diagBrowser is null ? "none" : Convert.ToString(diagBrowser.GetType().GetProperty("IsBusy")?.GetValue(diagBrowser));
                if (diagIndexReadyValue && indexReadyFirstSeenMs <= 0)
                    indexReadyFirstSeenMs = openClock.Elapsed.TotalMilliseconds;
                if (diagIndexReadyValue && !recoveryUsed
                    && string.Equals(selectedId, plan.InitialModel, StringComparison.OrdinalIgnoreCase)
                    && host.RenderedPartCount == 0
                    && indexReadyFirstSeenMs > 0
                    && openClock.Elapsed.TotalMilliseconds - indexReadyFirstSeenMs >= 500)
                {
                    var hostSelectedContextId = ReadStringMember(host, "_selectedContextId");
                    if (hostSelectedContextId.Length == 0)
                    {
                        recoveryUsed = true;
                        report.OpenToFirstFrame.IndexReadyRaceRecoveryUsed = true;
                        report.OpenToFirstFrame.IndexReadyRaceRecoveryMs = Round(openClock.Elapsed.TotalMilliseconds);
                        report.OpenToFirstFrame.IndexReadyRaceRecoveryReason = "Model index was ready from the saved cache, but MonsterWorkflowNativeHost.SelectMonsterEntity ran before index ready and IndexReadyChanged did not reach the host; re-sent SelectMonsterEntity to recover the offscreen open.";
                        Console.WriteLine("MODEL_TIMING_OPEN_RECOVERY|ms=" + report.OpenToFirstFrame.IndexReadyRaceRecoveryMs.ToString("F1", CultureInfo.InvariantCulture) + "|model=" + plan.InitialModel);
                        host.SelectMonsterEntity(plan.InitialModel);
                    }
                }
                lastOpenDiagnostic = "selected=" + selectedId + ";code=" + host.SelectedModelCode + ";parts=" + host.RenderedPartCount + ";backend=" + viewport?.Backend + ";reason=" + viewport?.Reason + ";viewport=" + viewport?.Bounds + ";indexReady=" + diagIndexReady + ";indexFailed=" + diagIndexFailed + ";busy=" + diagBusy + ";browserError=" + diagDetails.LastError;
            }
            await Task.Delay(plan.PollIntervalMs);
            System.Windows.Forms.Application.DoEvents();
        }
        if (!viewModelReady || !initialFrameSeen)
            throw new TimeoutException("No valid initial live 3D frame appeared during app open. " + lastOpenDiagnostic);
        report.MemoryAfterOpen = TakeSnapshot();

        // Switch to Textures once. All measured selections happen on this tab, so the texture
        // inspector and the native model host are both driven by the same selection event.
        var texturesTab = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Textures)
            ?? throw new InvalidDataException("The monster detail tabs did not include Textures.");
        viewModel.SelectTabCommand.Execute(texturesTab);
        var initialPanelReady = await WaitWithPumpAsync(() =>
        {
            var host = GetHost(window);
            if (host is null || viewModel.ActiveTab?.Kind != TabKind.Textures) return false;
            var panel = GetPanel(host);
            if (panel is null || !panel.IsVisible || panel.Bounds.Width <= 0
                || !string.Equals(host.SelectedModelCode, plan.InitialModelCode, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!PanelSettled(panel)) return false;
            if (!plan.RequireTexturePanelTexture) return true;
            var initialTexture = panel.SelectedTexture;
            return initialTexture is not null
                && ReadStringMember(initialTexture, "Name").Length > 0
                && ReadStringMember(initialTexture, "Identity").Length > 0;
        }, plan.SelectionTimeoutSeconds);
        if (!initialPanelReady)
            throw new TimeoutException("The initial texture panel did not show a texture on the Textures tab.");

        report.Targets = plan.Targets.Select(target => new TargetSummary
        {
            Id = target.Id,
            Name = target.Name,
            ModelClass = target.ModelClass,
            ExpectedModelCode = target.ModelCode,
            SharedWith = target.SharedWith,
            Reason = target.Reason
        }).ToList();

        var measurements = new List<SelectionMeasurement>();
        var targets = plan.Targets;
        foreach (var pass in new[] { "cold", "warm" })
        {
            for (var index = 0; index < targets.Count; index++)
            {
                var target = targets[index];
                if (pass == "warm" && targets.Count == 1 && index == 0)
                {
                    // A second selection of the same item is a view-model no-op, so move away
                    // to the initial model first; then the warm selection is a real reselect.
                    var spacerItem = FindItem(viewModel, plan.InitialModel);
                    var spacer = new TargetPlan
                    {
                        Id = plan.InitialModel,
                        ModelClass = "spacer",
                        ModelCode = plan.InitialModelCode,
                        Reason = "Spacer selection before the warm pass of a single-target plan."
                    };
                    var spacerMeasurement = await MeasureSelectionAsync(window, viewModel, spacerItem, spacer, "spacer", 0);
                    Console.WriteLine($"MODEL_TIMING_SPACER|id={spacerMeasurement.TargetId}|firstFrameMs={spacerMeasurement.FirstFrameMs:F1}|texturePanelMs={spacerMeasurement.TexturePanelMs:F1}|ok={string.IsNullOrEmpty(spacerMeasurement.Error)}");
                }
                var item = FindItem(viewModel, target.Id);
                var measurement = await MeasureSelectionAsync(window, viewModel, item, target, pass, pass == "cold" ? 0 : 1);
                measurements.Add(measurement);
                Console.WriteLine($"MODEL_TIMING_SELECTION|class={measurement.ModelClass}|temp={measurement.Temperature}|id={measurement.TargetId}|name={measurement.Name}|code={measurement.SelectedModelCode}|joints={measurement.Joints}|thumbMs={measurement.ThumbnailVisibleMs:F1}|frameMs={measurement.FirstFrameMs:F1}|textureMs={measurement.TexturePanelMs:F1}|cacheHit={measurement.CacheHit}|backend={measurement.ViewportBackend}|texture={measurement.SelectedTextureName}|error={measurement.Error}");
            }
        }
        report.Measurements = measurements;
        report.MemoryAfterSelections = TakeSnapshot();
        report.SelectionFailures = measurements.Count(item => !string.IsNullOrEmpty(item.Error));
        report.Summary = BuildSummary(measurements);
    }
    finally
    {
        try { window.Close(); } catch { }
        await Task.Delay(250);
        report.MemoryAfterClose = TakeSnapshot();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        report.MemoryAfterCloseGc = TakeSnapshot();
        report.CacheAfter = ReadCacheState(workspace);
    }
    if (report.SelectionFailures > 0)
    {
        report.Error = report.SelectionFailures + " selection measurement(s) failed; see measurements[].error.";
        exitCode = 1;
    }
}

AssetItemViewModel FindItem(MainWindowViewModel viewModel, string id)
{
    var item = viewModel.BrowserItems.FirstOrDefault(candidate =>
        string.Equals(candidate.Record.Id, id, StringComparison.OrdinalIgnoreCase));
    if (item is null) throw new InvalidDataException("Target monster is absent from the catalog: " + id);
    return item;
}

async Task<SelectionMeasurement> MeasureSelectionAsync(MainWindow window, MainWindowViewModel viewModel, AssetItemViewModel item, TargetPlan target, string temperature, int passIndex)
{
    var hostBefore = GetHost(window);
    var panelBefore = hostBefore is null ? null : GetPanel(hostBefore);
    var previousTexture = panelBefore?.SelectedTexture;
    var measurement = new SelectionMeasurement
    {
        TargetId = item.Record.Id,
        Name = item.Record.Name,
        ModelClass = target.ModelClass,
        ExpectedModelCode = target.ModelCode,
        SharedWith = target.SharedWith,
        Temperature = temperature,
        PassIndex = passIndex,
        ThumbnailHadBitmapBeforeSelection = item.HasThumbnail,
        ThumbnailVisibleBeforeSelection = ThumbnailVisible(window, item)
    };
    var clock = Stopwatch.StartNew();
    await viewModel.UpdateSelectionAsync(item, new[] { item });
    double? thumbnailMs = null;
    double? firstFrameMs = null;
    double? texturePanelMs = null;
    double? texturePanelSettledMs = null;
    var texturePanelOutcome = "";
    var textureSnapshotName = "";
    var textureSnapshotIdentity = "";
    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(plan.SelectionTimeoutSeconds);
    while (true)
    {
        var elapsed = clock.Elapsed.TotalMilliseconds;
        if (thumbnailMs is null && ThumbnailVisible(window, item))
            thumbnailMs = elapsed;
        var host = GetHost(window);
        var viewport = host is null ? null : GetViewport(host);
        var panel = host is null ? null : GetPanel(host);
        var selectedId = viewModel.SelectedAsset?.Record.Id ?? "";
        var codeMatches = host is not null
            && string.Equals(selectedId, target.Id, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(target.ModelCode) || string.Equals(host.SelectedModelCode, target.ModelCode, StringComparison.OrdinalIgnoreCase));
        if (firstFrameMs is null && host is not null && viewport is not null && codeMatches && FrameIsValid(host, viewport!, target.ModelCode))
            firstFrameMs = elapsed;
        if (texturePanelMs is null && host is not null && panel is not null && codeMatches
            && viewModel.ActiveTab?.Kind == TabKind.Textures
            && panel.IsVisible
            && panel.Bounds.Width > 0)
        {
            var selectedTextureNow = panel.SelectedTexture;
            var selectedNameNow = ReadStringMember(selectedTextureNow, "Name");
            var selectedIdentityNow = ReadStringMember(selectedTextureNow, "Identity");
            if (PanelSettled(panel)
                && selectedTextureNow is not null
                && !ReferenceEquals(selectedTextureNow, previousTexture)
                && selectedNameNow.Length > 0
                && selectedIdentityNow.Length > 0)
            {
                texturePanelMs = elapsed;
                texturePanelSettledMs ??= elapsed;
                texturePanelOutcome = "texture";
                textureSnapshotName = selectedNameNow;
                textureSnapshotIdentity = selectedIdentityNow;
            }
            else if (texturePanelSettledMs is null && PanelSettled(panel))
            {
                texturePanelSettledMs = elapsed;
                if (texturePanelOutcome.Length == 0)
                    texturePanelOutcome = panel.SelectedTexture is not null ? "texture-reused" : "unavailable";
            }
        }
        var textureDone = texturePanelMs is not null || (!plan.RequireTexturePanelTexture && texturePanelSettledMs is not null);
        if (thumbnailMs is not null && firstFrameMs is not null && textureDone) break;
        if (DateTime.UtcNow >= deadline) break;
        await Task.Delay(plan.PollIntervalMs);
        System.Windows.Forms.Application.DoEvents();
    }
    var hostFinal = GetHost(window);
    var viewportFinal = hostFinal is null ? null : GetViewport(hostFinal);
    var panelFinal = hostFinal is null ? null : GetPanel(hostFinal);
    measurement.ThumbnailVisibleMs = thumbnailMs is null ? -1 : Round(thumbnailMs.Value);
    measurement.FirstFrameMs = firstFrameMs is null ? -1 : Round(firstFrameMs.Value);
    measurement.TexturePanelMs = texturePanelMs is null ? -1 : Round(texturePanelMs.Value);
    measurement.TexturePanelSettledMs = texturePanelSettledMs is null ? -1 : Round(texturePanelSettledMs.Value);
    measurement.TexturePanelOutcome = texturePanelOutcome;
    measurement.ThumbnailVisible = thumbnailMs is not null;
    measurement.FirstFrameValid = firstFrameMs is not null;
    measurement.TexturePanelShown = texturePanelMs is not null;
    measurement.SelectedId = viewModel.SelectedAsset?.Record.Id ?? "";
    measurement.SelectedModelCode = hostFinal?.SelectedModelCode ?? "";
    measurement.ViewportBackend = viewportFinal?.Backend ?? "";
    measurement.ViewportReason = viewportFinal?.Reason ?? "";
    measurement.ViewportVisible = viewportFinal is not null && viewportFinal.IsVisible && viewportFinal.Bounds.Width > 0 && viewportFinal.Bounds.Height > 0;
    measurement.ViewportWidth = viewportFinal is null ? 0 : Round(viewportFinal.Bounds.Width);
    measurement.ViewportHeight = viewportFinal is null ? 0 : Round(viewportFinal.Bounds.Height);
    measurement.TexturePanelVisible = panelFinal is not null && panelFinal.IsVisible && panelFinal.Bounds.Width > 0;
    measurement.TexturePanelWidth = panelFinal is null ? 0 : Round(panelFinal.Bounds.Width);
    measurement.TexturePanelHeight = panelFinal is null ? 0 : Round(panelFinal.Bounds.Height);
    if (panelFinal is not null)
    {
        measurement.TexturePanelStatus = ReadPanelText(panelFinal, "_status");
        measurement.TexturePanelCounts = ReadPanelText(panelFinal, "_counts");
    }
    var selectedTexture = panelFinal?.SelectedTexture;
    measurement.SelectedTextureName = ReadStringMember(selectedTexture, "Name");
    measurement.SelectedTextureIdentity = ReadStringMember(selectedTexture, "Identity");
    if (measurement.SelectedTextureName.Length == 0 && textureSnapshotName.Length > 0)
        measurement.SelectedTextureName = textureSnapshotName;
    if (measurement.SelectedTextureIdentity.Length == 0 && textureSnapshotIdentity.Length > 0)
        measurement.SelectedTextureIdentity = textureSnapshotIdentity;
    if (panelFinal is not null)
    {
        var inspectorResult = GetPrivateField<object>(panelFinal, "_result");
        if (inspectorResult is not null)
        {
            measurement.TextureCount = ReadIntMember(inspectorResult, "UniqueTextureMemberCount");
            measurement.MaterialBindingCount = ReadIntMember(inspectorResult, "MaterialBindingCount");
            measurement.PaletteCount = ReadIntMember(inspectorResult, "UniquePaletteCount");
        }
    }
    if (hostFinal is not null)
    {
        var details = ReadModelDetails(hostFinal);
        measurement.Joints = details.Joints;
        measurement.Triangles = details.Triangles;
        measurement.Parts = details.Parts;
        measurement.Textures = details.Textures;
        measurement.RenderedPartCount = hostFinal.RenderedPartCount;
        measurement.RenderedTextureCount = hostFinal.RenderedTextureCount;
        measurement.AttachedAnimations = details.AttachedAnimations;
        measurement.ClipCount = details.ClipCount;
        measurement.ContextId = details.ContextId;
        measurement.CacheKey = details.CacheKey;
        measurement.CacheHit = details.CacheHit;
        measurement.SourcePath = details.SourcePath;
        measurement.NativePath = details.NativePath;
        measurement.BrowserLastError = details.LastError;
    }
    measurement.PollIntervalMs = plan.PollIntervalMs;
    var missing = new List<string>();
    if (!measurement.ThumbnailVisible) missing.Add("thumbnailVisible");
    if (!measurement.FirstFrameValid) missing.Add("firstValidLive3DFrame");
    if (plan.RequireTexturePanelTexture) { if (!measurement.TexturePanelShown) missing.Add("texturePanelShowingTexture"); }
    else if (measurement.TexturePanelSettledMs < 0) missing.Add("texturePanelSettled");
    if (missing.Count > 0)
        measurement.Error = "Timed out waiting for: " + string.Join(", ", missing)
            + $"; selected={measurement.SelectedId}; code={measurement.SelectedModelCode}; parts={measurement.RenderedPartCount}; backend={measurement.ViewportBackend}; reason={measurement.ViewportReason}; texture={measurement.SelectedTextureName}; browserError={measurement.BrowserLastError}";
    return measurement;
}

async Task<bool> WaitWithPumpAsync(Func<bool> condition, double timeoutSeconds)
{
    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(timeoutSeconds);
    while (DateTime.UtcNow < deadline)
    {
        if (condition()) return true;
        await Task.Delay(plan.PollIntervalMs);
        System.Windows.Forms.Application.DoEvents();
    }
    return condition();
}

static MonsterWorkflowNativeHost? GetHost(MainWindow window)
{
    var field = typeof(MainWindow).GetField("_monsterWorkflowHost", BindingFlags.Instance | BindingFlags.NonPublic);
    return field?.GetValue(window) as MonsterWorkflowNativeHost;
}

static ModelViewport? GetViewport(MonsterWorkflowNativeHost host)
{
    var field = typeof(MonsterWorkflowNativeHost).GetField("_viewport", BindingFlags.Instance | BindingFlags.NonPublic);
    return field?.GetValue(host) as ModelViewport;
}

static TextureInspectorPanel? GetPanel(MonsterWorkflowNativeHost host)
{
    var field = typeof(MonsterWorkflowNativeHost).GetField("_textureInspectorPanel", BindingFlags.Instance | BindingFlags.NonPublic);
    return field?.GetValue(host) as TextureInspectorPanel;
}

static T? GetPrivateField<T>(object instance, string name) where T : class
{
    var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    return field?.GetValue(instance) as T;
}

static bool FrameIsValid(MonsterWorkflowNativeHost host, ModelViewport viewport, string expectedModelCode)
{
    var backend = viewport.Backend ?? "";
    if (backend.Length == 0
        || string.Equals(backend, "unavailable", StringComparison.OrdinalIgnoreCase)
        || string.Equals(backend, "pending", StringComparison.OrdinalIgnoreCase))
        return false;
    var reason = viewport.Reason ?? "";
    if (reason.Length == 0
        || reason.StartsWith("No renderer frame has been presented", StringComparison.Ordinal)
        || reason.StartsWith("Waiting for the selected verified model frame", StringComparison.Ordinal))
        return false;
    if (host.RenderedPartCount <= 0) return false;
    var code = host.SelectedModelCode ?? "";
    if (code.Length == 0) return false;
    if (!string.IsNullOrEmpty(expectedModelCode)
        && !string.Equals(code, expectedModelCode, StringComparison.OrdinalIgnoreCase))
        return false;
    return true;
}

static bool PanelSettled(TextureInspectorPanel panel)
{
    var counts = ReadPanelText(panel, "_counts");
    return counts.Length > 0 && !counts.StartsWith("Inspecting verified model texture bindings", StringComparison.Ordinal);
}

static string ReadPanelText(TextureInspectorPanel panel, string fieldName)
{
    var field = typeof(TextureInspectorPanel).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
    return (field?.GetValue(panel) as TextBlock)?.Text ?? "";
}

static bool ThumbnailVisible(MainWindow window, AssetItemViewModel item)
{
    if (!item.HasThumbnail || item.Thumbnail is null) return false;
    foreach (var image in window.GetVisualDescendants().OfType<Image>())
    {
        if (!ReferenceEquals(image.DataContext, item)) continue;
        if (image.Source is null) continue;
        if (!image.IsVisible) continue;
        if (image.Bounds.Width <= 0 || image.Bounds.Height <= 0) continue;
        if (!IsEffectivelyVisible(image)) continue;
        return true;
    }
    return false;
}

static bool IsEffectivelyVisible(Visual visual)
{
    Visual? current = visual;
    while (current is not null)
    {
        if (current is Avalonia.Controls.Control control && !control.IsVisible) return false;
        current = current.GetVisualParent();
    }
    return true;
}

static ModelDetails ReadModelDetails(MonsterWorkflowNativeHost host)
{
    var details = new ModelDetails { Textures = host.RenderedTextureCount };
    try
    {
        var browser = GetPrivateField<object>(host, "_modelBrowser")
            ?? throw new InvalidOperationException("_modelBrowser is unavailable.");
        details.LastError = Convert.ToString(browser.GetType().GetProperty("LastError")?.GetValue(browser)) ?? "";
        var result = browser.GetType().GetProperty("CurrentResult")?.GetValue(browser);
        var context = browser.GetType().GetProperty("CurrentContext")?.GetValue(browser);
        if (context is not null)
        {
            details.ContextId = ReadStringMember(context, "Id");
            details.SourcePath = ReadStringMember(context, "SourcePath");
            details.NativePath = ReadStringMember(context, "NativePath");
        }
        if (result is null) return details;
        details.CacheHit = ReadBoolMember(result, "CacheHit");
        details.CacheKey = ReadStringMember(result, "CacheKey");
        details.AttachedAnimations = ReadIntMember(result, "AttachedAnimations");
        var mesh = result.GetType().GetField("Mesh")?.GetValue(result);
        if (mesh is null) return details;
        details.Joints = ReadIntMember(mesh, "Joints");
        details.Triangles = ReadIntMember(mesh, "Triangles");
        details.Parts = (mesh.GetType().GetField("Parts")?.GetValue(mesh) as System.Collections.ICollection)?.Count ?? 0;
        details.ClipCount = (mesh.GetType().GetField("Clips")?.GetValue(mesh) as System.Collections.ICollection)?.Count ?? 0;
        return details;
    }
    catch (Exception error)
    {
        details.LastError = details.LastError + " probe reflection: " + error.Message;
        return details;
    }
}

static string ReadStringMember(object? instance, string name)
{
    if (instance is null) return "";
    var type = instance.GetType();
    var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    if (property is not null) return Convert.ToString(property.GetValue(instance), CultureInfo.InvariantCulture) ?? "";
    var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    return field is null ? "" : Convert.ToString(field.GetValue(instance), CultureInfo.InvariantCulture) ?? "";
}

static int ReadIntMember(object instance, string name)
{
    var type = instance.GetType();
    object? value = null;
    var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    if (property is not null) value = property.GetValue(instance);
    else value = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance);
    return value is null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
}

static bool ReadBoolMember(object instance, string name)
{
    var type = instance.GetType();
    object? value = null;
    var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    if (property is not null) value = property.GetValue(instance);
    else value = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance);
    return value is bool boolean && boolean;
}

static MemorySnapshot TakeSnapshot()
{
    using var process = Process.GetCurrentProcess();
    process.Refresh();
    return new MemorySnapshot
    {
        WorkingSetBytes = process.WorkingSet64,
        PrivateMemoryBytes = process.PrivateMemorySize64,
        ManagedHeapBytes = GC.GetTotalMemory(false),
        HandleCount = process.HandleCount,
        ThreadCount = process.Threads.Count
    };
}

static CacheState ReadCacheState(string workspace)
{
    var modelIndex = Path.Combine(workspace, "Cache", "ModelIndex");
    var modelCache = Path.Combine(workspace, "VIEWER_USER_DATA", "model-cache");
    var thumbnailCache = Path.Combine(workspace, "VIEWER_USER_DATA", "thumbnail-master-v1");
    return new CacheState
    {
        ModelIndexCacheDirectory = modelIndex,
        ModelIndexCachePresent = Directory.Exists(modelIndex),
        ModelIndexCacheFiles = CountFiles(modelIndex),
        ModelCacheDirectory = modelCache,
        ModelCachePresent = Directory.Exists(modelCache),
        ModelCacheFiles = CountFiles(modelCache),
        ThumbnailCacheDirectory = thumbnailCache,
        ThumbnailCachePresent = Directory.Exists(thumbnailCache),
        ThumbnailCacheFiles = CountFiles(thumbnailCache)
    };
}

static int CountFiles(string directory)
{
    try
    {
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Count()
            : 0;
    }
    catch
    {
        return 0;
    }
}

static TimingEnvironment BuildEnvironment(TimingPlan plan)
{
    var environment = plan.Environment ?? new TimingEnvironment();
    environment.MachineName = string.IsNullOrWhiteSpace(environment.MachineName) ? Environment.MachineName : environment.MachineName;
    environment.OsDescription = RuntimeInformation.OSDescription;
    environment.OsArchitecture = RuntimeInformation.OSArchitecture.ToString();
    environment.ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString();
    environment.Is64BitOperatingSystem = Environment.Is64BitOperatingSystem;
    environment.LogicalProcessors = Environment.ProcessorCount;
    environment.FrameworkDescription = RuntimeInformation.FrameworkDescription;
    environment.DotnetVersion = string.IsNullOrWhiteSpace(environment.DotnetVersion) ? Environment.Version.ToString() : environment.DotnetVersion;
    environment.DqixWorkspaceEnvUnset = Environment.GetEnvironmentVariable("DQIX_WORKSPACE") is null;
    environment.PollIntervalMs = plan.PollIntervalMs;
#if DEBUG
    environment.BuildConfiguration = "Debug";
#else
    if (string.IsNullOrWhiteSpace(environment.BuildConfiguration)) environment.BuildConfiguration = "Release";
#endif
    return environment;
}

static double Round(double value) => Math.Round(value, 3);

static Summary BuildSummary(List<SelectionMeasurement> measurements)
{
    var summary = new Summary();
    foreach (var group in measurements
        .Where(item => string.IsNullOrEmpty(item.Error))
        .GroupBy(item => new { item.ModelClass, item.Temperature })
        .OrderBy(group => group.Key.ModelClass, StringComparer.OrdinalIgnoreCase)
        .ThenBy(group => group.Key.Temperature, StringComparer.OrdinalIgnoreCase))
    {
        var item = new ClassTemperatureSummary
        {
            ModelClass = group.Key.ModelClass,
            Temperature = group.Key.Temperature,
            Count = group.Count(),
            ThumbnailVisibleMs = MetricSummary.Create(group.Select(m => m.ThumbnailVisibleMs)),
            FirstFrameMs = MetricSummary.Create(group.Select(m => m.FirstFrameMs)),
            TexturePanelMs = MetricSummary.Create(group.Select(m => m.TexturePanelMs)),
            TexturePanelSettledMs = MetricSummary.Create(group.Select(m => m.TexturePanelSettledMs))
        };
        item.ModelIds = group.Select(m => m.TargetId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        item.Joints = MetricSummary.Create(group.Select(m => (double)m.Joints));
        summary.Classes.Add(item);
    }
    var failures = measurements.Where(item => !string.IsNullOrEmpty(item.Error)).Select(item => item.TargetId).Distinct().ToList();
    summary.FailureTargets = failures;
    return summary;
}

sealed class TimingPlan
{
    public string Mode { get; set; } = "";
    public string InitialModel { get; set; } = "";
    public string InitialModelCode { get; set; } = "";
    public double OpenTimeoutSeconds { get; set; } = 600;
    public double SelectionTimeoutSeconds { get; set; } = 180;
    public int PollIntervalMs { get; set; } = 2;
    public bool RequireTexturePanelTexture { get; set; } = true;
    public TimingEnvironment? Environment { get; set; }
    public List<TargetPlan> Targets { get; set; } = new();
}

sealed class TargetPlan
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ModelClass { get; set; } = "";
    public string ModelCode { get; set; } = "";
    public string SharedWith { get; set; } = "";
    public string Reason { get; set; } = "";
}

sealed class TimingReport
{
    public int SchemaVersion { get; set; }
    public string Kind { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Workspace { get; set; } = "";
    public string PlanPath { get; set; } = "";
    public string StartedUtc { get; set; } = "";
    public string FinishedUtc { get; set; } = "";
    public int ProcessExitCode { get; set; }
    public string Error { get; set; } = "";
    public TimingEnvironment Environment { get; set; } = new();
    public CacheState CacheBefore { get; set; } = new();
    public CacheState CacheAfter { get; set; } = new();
    public MemorySnapshot MemoryBefore { get; set; } = new();
    public MemorySnapshot MemoryAfterOpen { get; set; } = new();
    public MemorySnapshot MemoryAfterSelections { get; set; } = new();
    public MemorySnapshot MemoryAfterClose { get; set; } = new();
    public MemorySnapshot MemoryAfterCloseGc { get; set; } = new();
    public OpenToFirstFrame OpenToFirstFrame { get; set; } = new();
    public List<TargetSummary> Targets { get; set; } = new();
    public List<SelectionMeasurement> Measurements { get; set; } = new();
    public int SelectionFailures { get; set; }
    public Summary Summary { get; set; } = new();
}

sealed class TimingEnvironment
{
    public string MachineName { get; set; } = "";
    public string OsCaption { get; set; } = "";
    public string OsVersion { get; set; } = "";
    public string OsDescription { get; set; } = "";
    public string OsArchitecture { get; set; } = "";
    public string ProcessArchitecture { get; set; } = "";
    public bool Is64BitOperatingSystem { get; set; }
    public string CpuName { get; set; } = "";
    public int LogicalProcessors { get; set; }
    public long TotalPhysicalMemoryBytes { get; set; }
    public string GpuName { get; set; } = "";
    public string GpuDriverVersion { get; set; } = "";
    public List<GpuAdapter> GpuAdapters { get; set; } = new();
    public string DotnetVersion { get; set; } = "";
    public string FrameworkDescription { get; set; } = "";
    public string BuildConfiguration { get; set; } = "";
    public string GitCommit { get; set; } = "";
    public string GitBranch { get; set; } = "";
    public string ProbeProject { get; set; } = "";
    public double AppSetupMs { get; set; }
    public bool DqixWorkspaceEnvUnset { get; set; }
    public int PollIntervalMs { get; set; }
}

sealed class GpuAdapter
{
    public string Name { get; set; } = "";
    public string AdapterCompatibility { get; set; } = "";
    public string DriverVersion { get; set; } = "";
    public string VideoProcessor { get; set; } = "";
}

sealed class CacheState
{
    public string ModelIndexCacheDirectory { get; set; } = "";
    public bool ModelIndexCachePresent { get; set; }
    public int ModelIndexCacheFiles { get; set; }
    public string ModelCacheDirectory { get; set; } = "";
    public bool ModelCachePresent { get; set; }
    public int ModelCacheFiles { get; set; }
    public string ThumbnailCacheDirectory { get; set; } = "";
    public bool ThumbnailCachePresent { get; set; }
    public int ThumbnailCacheFiles { get; set; }
}

sealed class MemorySnapshot
{
    public long WorkingSetBytes { get; set; }
    public long PrivateMemoryBytes { get; set; }
    public long ManagedHeapBytes { get; set; }
    public int HandleCount { get; set; }
    public int ThreadCount { get; set; }
}

sealed class OpenToFirstFrame
{
    public double ViewModelReadyMs { get; set; }
    public double FirstFrameMs { get; set; }
    public string SelectedId { get; set; } = "";
    public string SelectedName { get; set; } = "";
    public string SelectedModelCode { get; set; } = "";
    public string ViewportBackend { get; set; } = "";
    public string ViewportReason { get; set; } = "";
    public double ViewportWidth { get; set; }
    public double ViewportHeight { get; set; }
    public bool ViewportVisible { get; set; }
    public int Joints { get; set; }
    public int Triangles { get; set; }
    public int Parts { get; set; }
    public int Textures { get; set; }
    public int AttachedAnimations { get; set; }
    public int ClipCount { get; set; }
    public string ContextId { get; set; } = "";
    public bool CacheHit { get; set; }
    public bool IndexReadyRaceRecoveryUsed { get; set; }
    public double IndexReadyRaceRecoveryMs { get; set; }
    public string IndexReadyRaceRecoveryReason { get; set; } = "";
}

sealed class TargetSummary
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ModelClass { get; set; } = "";
    public string ExpectedModelCode { get; set; } = "";
    public string SharedWith { get; set; } = "";
    public string Reason { get; set; } = "";
}

sealed class SelectionMeasurement
{
    public string TargetId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ModelClass { get; set; } = "";
    public string ExpectedModelCode { get; set; } = "";
    public string SharedWith { get; set; } = "";
    public string Temperature { get; set; } = "";
    public int PassIndex { get; set; }
    public string SelectedId { get; set; } = "";
    public string SelectedModelCode { get; set; } = "";
    public double ThumbnailVisibleMs { get; set; } = -1;
    public double FirstFrameMs { get; set; } = -1;
    public double TexturePanelMs { get; set; } = -1;
    public bool ThumbnailVisible { get; set; }
    public bool FirstFrameValid { get; set; }
    public bool TexturePanelShown { get; set; }
    public double TexturePanelSettledMs { get; set; } = -1;
    public string TexturePanelOutcome { get; set; } = "";
    public string TexturePanelStatus { get; set; } = "";
    public string TexturePanelCounts { get; set; } = "";
    public bool ThumbnailHadBitmapBeforeSelection { get; set; }
    public bool ThumbnailVisibleBeforeSelection { get; set; }
    public string ViewportBackend { get; set; } = "";
    public string ViewportReason { get; set; } = "";
    public bool ViewportVisible { get; set; }
    public double ViewportWidth { get; set; }
    public double ViewportHeight { get; set; }
    public bool TexturePanelVisible { get; set; }
    public double TexturePanelWidth { get; set; }
    public double TexturePanelHeight { get; set; }
    public string SelectedTextureName { get; set; } = "";
    public string SelectedTextureIdentity { get; set; } = "";
    public int TextureCount { get; set; }
    public int MaterialBindingCount { get; set; }
    public int PaletteCount { get; set; }
    public int Joints { get; set; }
    public int Triangles { get; set; }
    public int Parts { get; set; }
    public int Textures { get; set; }
    public int RenderedPartCount { get; set; }
    public int RenderedTextureCount { get; set; }
    public int AttachedAnimations { get; set; }
    public int ClipCount { get; set; }
    public string ContextId { get; set; } = "";
    public string CacheKey { get; set; } = "";
    public bool CacheHit { get; set; }
    public string SourcePath { get; set; } = "";
    public string NativePath { get; set; } = "";
    public string BrowserLastError { get; set; } = "";
    public int PollIntervalMs { get; set; }
    public string Error { get; set; } = "";
}

sealed class ModelDetails
{
    public int Joints { get; set; }
    public int Triangles { get; set; }
    public int Parts { get; set; }
    public int Textures { get; set; }
    public int AttachedAnimations { get; set; }
    public int ClipCount { get; set; }
    public string ContextId { get; set; } = "";
    public string CacheKey { get; set; } = "";
    public bool CacheHit { get; set; }
    public string SourcePath { get; set; } = "";
    public string NativePath { get; set; } = "";
    public string LastError { get; set; } = "";
}

sealed class Summary
{
    public List<ClassTemperatureSummary> Classes { get; set; } = new();
    public List<string> FailureTargets { get; set; } = new();
}

sealed class ClassTemperatureSummary
{
    public string ModelClass { get; set; } = "";
    public string Temperature { get; set; } = "";
    public int Count { get; set; }
    public List<string> ModelIds { get; set; } = new();
    public MetricSummary? Joints { get; set; }
    public MetricSummary ThumbnailVisibleMs { get; set; } = new();
    public MetricSummary FirstFrameMs { get; set; } = new();
    public MetricSummary TexturePanelMs { get; set; } = new();
    public MetricSummary TexturePanelSettledMs { get; set; } = new();
}

sealed class MetricSummary
{
    public int N { get; set; }
    public double MedianMs { get; set; }
    public double MinMs { get; set; }
    public double MaxMs { get; set; }
    public double MeanMs { get; set; }

    public static MetricSummary Create(IEnumerable<double> values)
    {
        var list = values.Where(value => value >= 0).OrderBy(value => value).ToList();
        if (list.Count == 0) return new MetricSummary();
        var median = list.Count % 2 == 1
            ? list[list.Count / 2]
            : (list[list.Count / 2 - 1] + list[list.Count / 2]) / 2.0;
        return new MetricSummary
        {
            N = list.Count,
            MedianMs = Math.Round(median, 3),
            MinMs = Math.Round(list[0], 3),
            MaxMs = Math.Round(list[^1], 3),
            MeanMs = Math.Round(list.Average(), 3)
        };
    }
}

static class ReportJsonOptions
{
    public static readonly JsonSerializerOptions Instance = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}

