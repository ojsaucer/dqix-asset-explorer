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
using Dqix.Working;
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
var plan = JsonSerializer.Deserialize<GapsPlan>(File.ReadAllText(planPath, Encoding.UTF8),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
    ?? throw new InvalidDataException("The gaps plan could not be read: " + planPath);
plan.Mode = (plan.Mode ?? "").Trim().ToLowerInvariant();
if (plan.Targets.Count == 0) throw new InvalidDataException("The gaps plan has no target models.");
if (string.IsNullOrWhiteSpace(plan.PollIntervalMs.ToString(CultureInfo.InvariantCulture))) plan.PollIntervalMs = 2;
if (plan.PollIntervalMs <= 0) plan.PollIntervalMs = 2;
if (plan.OpenTimeoutSeconds <= 0) plan.OpenTimeoutSeconds = 240;
if (plan.SelectionTimeoutSeconds <= 0) plan.SelectionTimeoutSeconds = 180;
if (plan.LeakCycles <= 0) plan.LeakCycles = 30;
if (plan.RaceObservationMs <= 0) plan.RaceObservationMs = 4000;

Environment.SetEnvironmentVariable("DQIX_WORKSPACE", null);
Environment.SetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS", Path.Combine(outputFolder, "mainwindow-flow.log"));
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var report = new GapsReport
{
    SchemaVersion = 1,
    Kind = "dqix-model-gaps-report",
    Mode = plan.Mode,
    Workspace = workspace,
    PlanPath = planPath,
    StartedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
    Environment = BuildEnvironment(plan),
    CacheBefore = ReadCacheState(workspace),
    MemoryBefore = TakeSnapshot()
};
var exitCode = 0;

if (plan.Mode == "thumbnail")
{
    try
    {
        RunThumbnail(workspace, plan, report);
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
        report.CacheAfter = ReadCacheState(workspace);
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, ReportJsonOptions.Instance), new UTF8Encoding(false));
    }
    return exitCode;
}

if (plan.Mode != "coldopen" && plan.Mode != "leak" && plan.Mode != "race")
    throw new ArgumentException("Unknown gaps plan mode: " + plan.Mode);

var openClock = Stopwatch.StartNew();
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
report.Environment.AppSetupMs = Math.Round(openClock.Elapsed.TotalMilliseconds, 3);

Dispatcher.UIThread.Post(async () =>
{
    try
    {
        await RunUiAsync();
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
        report.CacheAfter = ReadCacheState(workspace);
        try
        {
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, ReportJsonOptions.Instance), new UTF8Encoding(false));
        }
        catch (Exception writeError)
        {
            Console.Error.WriteLine("Could not write gaps report: " + writeError);
            exitCode = 1;
        }
        Dispatcher.UIThread.ExitAllFrames();
    }
});
Dispatcher.UIThread.MainLoop(CancellationToken.None);
return exitCode;

async Task RunUiAsync()
{
    if (plan.Mode == "coldopen") await RunColdOpenAsync();
    else if (plan.Mode == "leak") await RunLeakAsync();
    else await RunRaceAsync();
}

void RunThumbnail(string ws, GapsPlan p, GapsReport r)
{
    var located = CheckpointLocator.Find(ws) ?? throw new InvalidDataException("Workspace has no accepted checkpoint.");
    using var startup = StartupService.Open(ws, located.Checkpoint, Path.Combine(ws, "startup-cache"), CancellationToken.None, _ => { });
    var library = startup.Library;
    var options = library.ModelOptions ?? throw new InvalidDataException("Workspace provided no model options.");
    var resources = new DqixModelResources(library, options);
    var indexClock = Stopwatch.StartNew();
    var index = DqixModelIndexCache.Open(resources, library, options, CancellationToken.None, _ => { }, out var note);
    indexClock.Stop();
    r.ThumbnailIndex = new ThumbnailIndexInfo
    {
        FromCache = note.FromCache,
        Seconds = Math.Round(note.Seconds, 4),
        ProbeWallMs = Math.Round(indexClock.Elapsed.TotalMilliseconds, 3),
        Contexts = note.Contexts,
        CachePath = note.CachePath ?? "",
        Detail = note.Detail ?? ""
    };
    var cache = new DqixThumbnailCache(ws);
    using var generator = new DqixThumbnailGenerator(resources);
    var scheduler = new DqixThumbnailScheduler(generator, cache, 1);
    var started = Stopwatch.StartNew();
    try
    {
        foreach (var target in p.Targets)
        {
            var item = new ThumbnailMeasurement
            {
                TargetId = target.Id,
                ModelClass = target.ModelClass,
                ExpectedModelCode = target.ModelCode,
                Reason = target.Reason
            };
            r.Thumbnails.Add(item);
            try
            {
                var matches = index.Contexts.Where(context => ContextMatchesCode(context, target.ModelCode)).ToArray();
                item.ContextMatches = matches.Length;
                if (matches.Length != 1)
                {
                    item.Error = "Expected one renderer context for model code " + target.ModelCode + "; matched " + matches.Length;
                    continue;
                }
                var context = matches[0];
                item.ContextId = context.Id;
                item.NativePath = context.NativePath;
                var identity = DqixThumbnailIdentity.Display(context, new DqixThumbnailPoseChoice(),
                    DqixThumbnailRenderOptions.CanonicalMaster(), 256, 256);
                item.MasterKey = identity.MasterKey;
                var done = new ManualResetEventSlim(false);
                DqixThumbnailResult? result = null;
                var request = new DqixThumbnailRequest
                {
                    RequestId = "gap-" + target.Id,
                    Context = context,
                    Identity = identity,
                    Priority = DqixThumbnailPriority.Visible,
                    Completed = value =>
                    {
                        result = value;
                        done.Set();
                    }
                };
                var clock = Stopwatch.StartNew();
                scheduler.Request(request);
                if (!done.Wait(180000))
                {
                    item.Error = "Thumbnail generation timed out after 180000 ms";
                    item.WallMs = Math.Round(clock.Elapsed.TotalMilliseconds, 3);
                    continue;
                }
                clock.Stop();
                item.WallMs = Math.Round(clock.Elapsed.TotalMilliseconds, 3);
                if (result is null)
                {
                    item.Error = "Thumbnail callback returned no result";
                    continue;
                }
                item.Status = result.Status.ToString();
                item.Generator = result.Generator.ToString();
                item.FallbackReason = result.FallbackReason.ToString();
                item.CacheHitAfterGenerate = result.CacheHit.ToString();
                item.GeneratorElapsedMs = Math.Round(result.ElapsedMs, 3);
                item.UnavailableReason = result.UnavailableReason ?? "";
                item.MasterVisible = result.Master?.Visible ?? false;
                item.MasterBytes = result.Master?.Bytes ?? 0;
                item.MasterPath = result.Master?.FilePath ?? "";
                item.ImageWidth = result.Image?.Width ?? 0;
                item.ImageHeight = result.Image?.Height ?? 0;
                item.MasterPngExists = !string.IsNullOrEmpty(item.MasterPath) && File.Exists(item.MasterPath);
                result.Image?.Dispose();
            }
            catch (Exception error)
            {
                item.Error = error.GetType().Name + ": " + error.Message;
            }
            Console.WriteLine("GAPS_THUMB|id=" + item.TargetId + "|class=" + item.ModelClass + "|code=" + item.ExpectedModelCode
                + "|status=" + item.Status + "|gen=" + item.Generator + "|wallMs=" + item.WallMs.ToString("F1", CultureInfo.InvariantCulture)
                + "|genMs=" + item.GeneratorElapsedMs.ToString("F1", CultureInfo.InvariantCulture) + "|error=" + item.Error);
        }
    }
    finally
    {
        try { scheduler.WaitForShutdown(5000); } catch (Exception) { }
        try { scheduler.Dispose(); } catch (Exception) { }
    }
    started.Stop();
    var ready = r.Thumbnails.Where(t => t.Status == "Ready" && string.IsNullOrEmpty(t.Error)).ToList();
    var times = ready.Select(t => t.WallMs).OrderBy(v => v).ToList();
    var summary = new ThumbnailSummary
    {
        N = r.Thumbnails.Count,
        Ready = ready.Count,
        Failed = r.Thumbnails.Count(t => t.Status != "Ready" || !string.IsNullOrEmpty(t.Error)),
        TargetMs = 500.0,
        TotalElapsedMs = Math.Round(started.Elapsed.TotalMilliseconds, 3),
        OverTargetCount = ready.Count(t => t.WallMs > 500.0),
        OverTargetIds = ready.Where(t => t.WallMs > 500.0).Select(t => t.TargetId).ToList(),
        MissedOrFailedCount = r.Thumbnails.Count(t => t.Status != "Ready" || !string.IsNullOrEmpty(t.Error)),
        MissedOrFailedIds = r.Thumbnails.Where(t => t.Status != "Ready" || !string.IsNullOrEmpty(t.Error)).Select(t => t.TargetId).ToList()
    };
    if (times.Count > 0)
    {
        summary.MinMs = times[0];
        summary.MaxMs = times[^1];
        summary.MedianMs = times.Count % 2 == 1 ? times[times.Count / 2] : (times[times.Count / 2 - 1] + times[times.Count / 2]) / 2.0;
        var rank = (int)Math.Ceiling(0.95 * times.Count);
        if (rank < 1) rank = 1;
        if (rank > times.Count) rank = times.Count;
        summary.P95Ms = times[rank - 1];
        summary.P95Method = "nearest-rank ceil(0.95*n) over successful thumbnails";
        summary.MeanMs = Math.Round(times.Average(), 3);
    }
    r.ThumbnailSummary = summary;
    Console.WriteLine("GAPS_THUMB_SUMMARY|n=" + summary.N + "|ready=" + summary.Ready + "|failed=" + summary.Failed
        + "|medianMs=" + summary.MedianMs.ToString("F1", CultureInfo.InvariantCulture)
        + "|p95Ms=" + summary.P95Ms.ToString("F1", CultureInfo.InvariantCulture)
        + "|maxMs=" + summary.MaxMs.ToString("F1", CultureInfo.InvariantCulture)
        + "|over500=" + summary.OverTargetCount);
}

async Task RunColdOpenAsync()
{
    var session = CreateSession("coldopen", plan.InitialModel, "coldopen");
    try
    {
        session.Window.Show();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(plan.OpenTimeoutSeconds);
        var viewModelReady = false;
        var initialFrameSeen = false;
        var recoveryUsed = false;
        var viewModelReadyMs = 0.0;
        var browserSeenMs = 0.0;
        var indexReadySeenMs = 0.0;
        var lastDiagnostic = "";
        var open = report.OpenToFirstFrame;
        while (DateTime.UtcNow < deadline)
        {
            if (!viewModelReady && session.ViewModel.HasWorkspace && session.ViewModel.BrowserItems.Count > 0 && session.ViewModel.SelectedAsset is not null)
            {
                viewModelReady = true;
                viewModelReadyMs = Round(openClock.Elapsed.TotalMilliseconds);
                if (!string.IsNullOrEmpty(session.ViewModel.LoadError))
                    throw new InvalidDataException("Workspace load error: " + session.ViewModel.LoadError);
            }
            var host = GetHost(session.Window);
            var browser = GetPrivateField<object>(host, "_modelBrowser") ?? GetPrivateField<object>(session.Window, "_modelBrowser");
            if (host is not null && browser is not null && browserSeenMs <= 0)
                browserSeenMs = Round(openClock.Elapsed.TotalMilliseconds);
            var indexReady = browser is not null && ReadBoolMember(browser, "IndexReady");
            if (indexReady && indexReadySeenMs <= 0)
                indexReadySeenMs = Round(openClock.Elapsed.TotalMilliseconds);
            var viewport = host is null ? null : GetViewport(host);
            var selectedId = session.ViewModel.SelectedAsset?.Record.Id ?? "";
            var frameOk = host is not null && viewport is not null
                && string.Equals(selectedId, plan.InitialModel, StringComparison.OrdinalIgnoreCase)
                && FrameIsValid(host, viewport, plan.InitialModelCode);
            if (frameOk)
            {
                open.ViewModelReadyMs = viewModelReadyMs;
                open.FirstFrameMs = Round(openClock.Elapsed.TotalMilliseconds);
                open.SelectedId = selectedId;
                open.SelectedName = session.ViewModel.SelectedAsset?.Record.Name ?? "";
                open.SelectedModelCode = host!.SelectedModelCode;
                open.ViewportBackend = viewport!.Backend;
                open.ViewportReason = viewport.Reason;
                open.ViewportWidth = Round(viewport.Bounds.Width);
                open.ViewportHeight = Round(viewport.Bounds.Height);
                open.ViewportVisible = viewport.IsVisible && viewport.Bounds.Width >= 80 && viewport.Bounds.Height >= 80;
                var details = ReadModelDetails(host);
                open.Joints = details.Joints;
                open.Triangles = details.Triangles;
                open.Parts = details.Parts;
                open.Textures = details.Textures;
                open.AttachedAnimations = details.AttachedAnimations;
                open.ClipCount = details.ClipCount;
                open.ContextId = details.ContextId;
                open.CacheHit = details.CacheHit;
                open.IndexReadyRaceRecoveryUsed = recoveryUsed;
                open.IndexReadyRaceRecoveryMs = recoveryUsed ? Round(openClock.Elapsed.TotalMilliseconds) : 0;
                Console.WriteLine("GAPS_COLDOPEN|ms=" + open.FirstFrameMs.ToString("F1", CultureInfo.InvariantCulture)
                    + "|viewModelReadyMs=" + open.ViewModelReadyMs.ToString("F1", CultureInfo.InvariantCulture)
                    + "|model=" + plan.InitialModel + "|code=" + host.SelectedModelCode + "|backend=" + viewport.Backend
                    + "|recovery=" + recoveryUsed);
                initialFrameSeen = true;
                break;
            }
            if (!recoveryUsed && indexReady && indexReadySeenMs > 0
                && string.Equals(selectedId, plan.InitialModel, StringComparison.OrdinalIgnoreCase)
                && host is not null && host.RenderedPartCount == 0
                && openClock.Elapsed.TotalMilliseconds - indexReadySeenMs >= 500)
            {
                var hostContextId = ReadStringMember(host, "_selectedContextId");
                if (hostContextId.Length == 0)
                {
                    recoveryUsed = true;
                    open.IndexReadyRaceRecoveryUsed = true;
                    open.IndexReadyRaceRecoveryMs = Round(openClock.Elapsed.TotalMilliseconds);
                    open.IndexReadyRaceRecoveryReason = "Warm saved index was ready, but IndexReadyChanged did not reach MonsterWorkflowNativeHost; probe re-sent SelectMonsterEntity after 500 ms.";
                    Console.WriteLine("GAPS_COLDOPEN_RECOVERY|ms=" + open.IndexReadyRaceRecoveryMs.ToString("F1", CultureInfo.InvariantCulture));
                    host!.SelectMonsterEntity(plan.InitialModel);
                }
            }
            var diagDetails = host is null ? new ModelDetails() : ReadModelDetails(host);
            lastDiagnostic = "selected=" + selectedId + ";code=" + host?.SelectedModelCode + ";parts=" + host?.RenderedPartCount
                + ";backend=" + viewport?.Backend + ";reason=" + viewport?.Reason + ";indexReady=" + indexReady
                + ";indexFailed=" + (browser is null ? "none" : Convert.ToString(browser.GetType().GetProperty("IndexFailed")?.GetValue(browser)))
                + ";busy=" + (browser is null ? "none" : Convert.ToString(browser.GetType().GetProperty("IsBusy")?.GetValue(browser)))
                + ";browserError=" + diagDetails.LastError;
            await Task.Delay(plan.PollIntervalMs);
            System.Windows.Forms.Application.DoEvents();
        }
        if (!viewModelReady || !initialFrameSeen)
            throw new TimeoutException("No valid initial live 3D frame appeared during cold open. " + lastDiagnostic);
        var finalHost = GetHost(session.Window);
        var finalBrowser = finalHost is null ? null : GetPrivateField<object>(finalHost, "_modelBrowser");
        if (finalHost is null || finalBrowser is null) throw new InvalidOperationException("Model browser unavailable after cold open.");
        var startupTimings = ReadStartupTimings(session.Window);
        var startupTotalMs = 0.0;
        foreach (var pair in startupTimings) startupTotalMs += pair.Value;
        var browserSummary = ReadBrowserSummary(finalBrowser);
        var cold = report.ColdOpen = new ColdOpenBreakdown
        {
            AppSetupMs = report.Environment.AppSetupMs,
            ViewModelReadyMs = open.ViewModelReadyMs,
            ViewModelInitializeMs = Round(open.ViewModelReadyMs - report.Environment.AppSetupMs),
            BrowserCreatedFirstSeenMs = browserSeenMs,
            IndexReadyFirstSeenMs = indexReadySeenMs,
            FirstFrameMs = open.FirstFrameMs,
            StartupOpenMs = Math.Round(startupTotalMs, 3),
            StartupTimings = startupTimings,
            StartupOpenToBrowserFirstSeenMs = Round(browserSeenMs - open.ViewModelReadyMs),
            IndexSecondsFromBrowser = browserSummary.IndexSeconds,
            IndexSource = browserSummary.IndexSource,
            IndexNote = browserSummary.IndexNote,
            IndexCount = browserSummary.IndexCount,
            IndexFromCache = string.Equals(browserSummary.IndexSource, "cache", StringComparison.OrdinalIgnoreCase),
            BrowserFirstSeenToIndexReadyMs = Round(indexReadySeenMs - browserSeenMs),
            IndexReadyToFirstFrameMs = Round(open.FirstFrameMs - indexReadySeenMs),
            ModelLoadWorkMs = browserSummary.LastModelLoadWorkMilliseconds,
            ModelLoadUiDispatchMs = browserSummary.LastModelLoadUiDispatchMilliseconds,
            SurfaceConversionMs = browserSummary.LastSurfaceConversionMilliseconds,
            GpuContextCreateMs = browserSummary.LastGpuContextCreateMilliseconds,
            GpuPipelineMs = browserSummary.LastGpuPipelineMilliseconds,
            GpuStatus = browserSummary.GpuStatus,
            IndexReadyRaceRecoveryUsed = recoveryUsed,
            ThisRunIsSingleSample = true
        };
        report.MemoryAfterOpen = TakeSnapshot();
        Console.WriteLine("GAPS_COLDOPEN_BREAKDOWN|appSetupMs=" + cold.AppSetupMs.ToString("F1", CultureInfo.InvariantCulture)
            + "|vmReadyMs=" + cold.ViewModelReadyMs.ToString("F1", CultureInfo.InvariantCulture)
            + "|startupOpenMs=" + cold.StartupOpenMs.ToString("F1", CultureInfo.InvariantCulture)
            + "|indexMs=" + cold.IndexSecondsFromBrowser.ToString("F1", CultureInfo.InvariantCulture)
            + "|indexSource=" + cold.IndexSource
            + "|indexReadyToFrameMs=" + cold.IndexReadyToFirstFrameMs.ToString("F1", CultureInfo.InvariantCulture)
            + "|modelLoadWorkMs=" + cold.ModelLoadWorkMs.ToString("F1", CultureInfo.InvariantCulture)
            + "|gpuCreateMs=" + cold.GpuContextCreateMs.ToString("F1", CultureInfo.InvariantCulture));
    }
    finally
    {
        session.Dispose();
        await Task.Delay(250);
        report.MemoryAfterClose = TakeSnapshot();
    }
}

async Task RunRaceAsync()
{
    var race = report.Race = new RaceReport { Mode = plan.Mode };
    var session = CreateSession("race", plan.InitialModel, "race");
    try
    {
        session.Window.Show();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(plan.OpenTimeoutSeconds);
        var viewModelReady = false;
        var viewModelReadyMs = 0.0;
        var indexReadySeenMs = 0.0;
        var indexReadySeen = false;
        var frameSeenMs = 0.0;
        var selectionObservedMs = 0.0;
        while (DateTime.UtcNow < deadline)
        {
            if (!viewModelReady && session.ViewModel.HasWorkspace && session.ViewModel.BrowserItems.Count > 0 && session.ViewModel.SelectedAsset is not null)
            {
                viewModelReady = true;
                viewModelReadyMs = Round(openClock.Elapsed.TotalMilliseconds);
            }
            var host = GetHost(session.Window);
            var browser = GetPrivateField<object>(host, "_modelBrowser") ?? GetPrivateField<object>(session.Window, "_modelBrowser");
            var viewport = host is null ? null : GetViewport(host);
            var selectedId = session.ViewModel.SelectedAsset?.Record.Id ?? "";
            var indexReady = browser is not null && ReadBoolMember(browser, "IndexReady");
            if (indexReady && !indexReadySeen)
            {
                indexReadySeen = true;
                indexReadySeenMs = Round(openClock.Elapsed.TotalMilliseconds);
            }
            if (host is not null && viewport is not null && browser is not null
                && string.Equals(selectedId, plan.InitialModel, StringComparison.OrdinalIgnoreCase))
            {
                var codeOk = string.IsNullOrEmpty(plan.InitialModelCode)
                    || string.Equals(host.SelectedModelCode, plan.InitialModelCode, StringComparison.OrdinalIgnoreCase);
                if (codeOk && FrameIsValid(host, viewport, plan.InitialModelCode))
                {
                    frameSeenMs = Round(openClock.Elapsed.TotalMilliseconds);
                    race.FirstFrameSeen = true;
                    race.FirstFrameMs = frameSeenMs;
                    break;
                }
            }
            if (indexReadySeen && viewModelReady && indexReadySeenMs > 0
                && openClock.Elapsed.TotalMilliseconds - indexReadySeenMs >= plan.RaceObservationMs)
            {
                // No recovery in this mode: observe whether the normal open path selected a model.
                race.Reproduced = true;
                race.DetectedAtMs = Round(openClock.Elapsed.TotalMilliseconds);
                break;
            }
            if (selectionObservedMs <= 0 && host is not null)
            {
                var hostContext = ReadStringMember(host, "_selectedContextId");
                if (hostContext.Length > 0) selectionObservedMs = Round(openClock.Elapsed.TotalMilliseconds);
            }
            await Task.Delay(plan.PollIntervalMs);
            System.Windows.Forms.Application.DoEvents();
        }
        var endHost = GetHost(session.Window);
        var endBrowser = GetPrivateField<object>(endHost, "_modelBrowser") ?? GetPrivateField<object>(session.Window, "_modelBrowser");
        var endViewport = endHost is null ? null : GetViewport(endHost);
        race.ViewModelReady = viewModelReady;
        race.ViewModelReadyMs = viewModelReadyMs;
        race.IndexReadySeen = indexReadySeen;
        race.IndexReadyFirstSeenMs = indexReadySeenMs;
        race.ObservationWindowMs = plan.RaceObservationMs;
        race.FirstFrameSeen = race.FirstFrameSeen || frameSeenMs > 0;
        race.FirstFrameMs = frameSeenMs;
        race.SelectedId = session.ViewModel.SelectedAsset?.Record.Id ?? "";
        race.ExpectedModelCode = plan.InitialModelCode;
        if (endHost is not null)
        {
            race.HostSelectedModelCode = endHost.SelectedModelCode;
            race.RenderedPartCount = endHost.RenderedPartCount;
            race.SelectedContextId = ReadStringMember(endHost, "_selectedContextId");
            race.PendingEntityId = ReadStringMember(endHost, "_pendingEntityId");
            race.PendingModelCode = ReadStringMember(endHost, "_pendingModelCode");
            race.HeadingText = ReadTextBlock(endHost, "_heading");
            race.SelectionNoteText = ReadTextBlock(endHost, "_selectionNote");
            race.RendererStatusText = ReadTextBlock(endHost, "_rendererStatus");
            race.BrowserIndexReady = endBrowser is not null && ReadBoolMember(endBrowser, "IndexReady");
        }
        if (endBrowser is not null)
        {
            var browser = ReadBrowserSummary(endBrowser);
            race.IndexReady = browser.IndexReady;
            race.IndexFailed = browser.IndexFailed;
            race.IsBusy = browser.IsBusy;
            race.IndexSource = browser.IndexSource;
            race.IndexSeconds = browser.IndexSeconds;
            race.IndexNote = browser.IndexNote;
            race.IndexCount = browser.IndexCount;
            race.BrowserLastError = browser.LastError;
            race.GpuStatus = browser.GpuStatus;
        }
        if (endViewport is not null)
        {
            race.ViewportBackend = endViewport.Backend;
            race.ViewportReason = endViewport.Reason;
            race.ViewportWidth = Round(endViewport.Bounds.Width);
            race.ViewportHeight = Round(endViewport.Bounds.Height);
        }
        race.FrameValid = endHost is not null && endViewport is not null
            && FrameIsValid(endHost, endViewport, plan.InitialModelCode);
        race.RecoveryUsed = false;
        race.ElapsedMs = Round(openClock.Elapsed.TotalMilliseconds);
        Console.WriteLine("GAPS_RACE|reproduced=" + race.Reproduced + "|firstFrameSeen=" + race.FirstFrameSeen
            + "|indexReady=" + race.IndexReady + "|indexSource=" + race.IndexSource
            + "|indexMs=" + race.IndexSeconds.ToString("F1", CultureInfo.InvariantCulture)
            + "|selectedContext=" + race.SelectedContextId + "|parts=" + race.RenderedPartCount
            + "|backend=" + race.ViewportBackend + "|reason=" + race.ViewportReason
            + "|note=" + race.SelectionNoteText);
    }
    finally
    {
        session.Dispose();
        await Task.Delay(250);
        race.Flow = ReadFlowSummary(outputFolder);
        Console.WriteLine("GAPS_RACE_FLOW|selectionRendererIndexReady=" + race.Flow.SelectionRendererIndexReady
            + "|hasContextResolution=" + race.Flow.HasContextResolution
            + "|hasContextResolutionStop=" + race.Flow.HasContextResolutionStop);
    }
}

async Task RunLeakAsync()
{
    var leak = report.Leak = new LeakReport { PlannedCycles = plan.LeakCycles, Targets = plan.Targets };
    var baseline = TakeGcSnapshot(0, false, "baseline", "");
    leak.Snapshots.Add(baseline);
    var liveGpuAfterCloseCycles = 0;
    for (var cycle = 1; cycle <= plan.LeakCycles; cycle++)
    {
        var target = plan.Targets[(cycle - 1) % plan.Targets.Count];
        var entry = new LeakCycle
        {
            Cycle = cycle,
            TargetId = target.Id,
            ModelClass = target.ModelClass,
            ExpectedModelCode = target.ModelCode,
            SelectionViaOpen = true
        };
        leak.Cycles.Add(entry);
        object? heldBrowser = null;
        object? heldGpuViewport = null;
        var cycleClock = Stopwatch.StartNew();
        WindowSession? session = null;
        try
        {
            session = CreateSession("leak-" + cycle, target.Id, "leak-" + cycle);
            session.Window.Show();
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(plan.OpenTimeoutSeconds);
            var viewModelReady = false;
            var frameSeen = false;
            var recoveryUsed = false;
            var browserSeenMs = 0.0;
            var indexReadySeenMs = 0.0;
            var lastDiagnostic = "";
            while (DateTime.UtcNow < deadline)
            {
                if (!viewModelReady && session.ViewModel.HasWorkspace && session.ViewModel.BrowserItems.Count > 0 && session.ViewModel.SelectedAsset is not null)
                {
                    viewModelReady = true;
                    if (!string.IsNullOrEmpty(session.ViewModel.LoadError))
                        throw new InvalidDataException("Workspace load error: " + session.ViewModel.LoadError);
                }
                var host = GetHost(session.Window);
                var browser = GetPrivateField<object>(host, "_modelBrowser") ?? GetPrivateField<object>(session.Window, "_modelBrowser");
                if (host is not null && browser is not null && browserSeenMs <= 0)
                    browserSeenMs = Round(cycleClock.Elapsed.TotalMilliseconds);
                var indexReady = browser is not null && ReadBoolMember(browser, "IndexReady");
                if (indexReady && indexReadySeenMs <= 0)
                    indexReadySeenMs = Round(cycleClock.Elapsed.TotalMilliseconds);
                var viewport = host is null ? null : GetViewport(host);
                var selectedId = session.ViewModel.SelectedAsset?.Record.Id ?? "";
                var frameOk = host is not null && viewport is not null
                    && string.Equals(selectedId, target.Id, StringComparison.OrdinalIgnoreCase)
                    && FrameIsValid(host, viewport, target.ModelCode);
                if (frameOk)
                {
                    entry.OpenAndSelectMs = Round(cycleClock.Elapsed.TotalMilliseconds);
                    entry.SelectedId = selectedId;
                    entry.SelectedModelCode = host!.SelectedModelCode;
                    entry.ViewportBackend = viewport!.Backend;
                    entry.ViewportReason = viewport.Reason;
                    entry.IndexReadySeenMs = indexReadySeenMs;
                    entry.ViewportVisible = viewport.IsVisible && viewport.Bounds.Width >= 80 && viewport.Bounds.Height >= 80;
                    var details = ReadModelDetails(host);
                    entry.Joints = details.Joints;
                    entry.Triangles = details.Triangles;
                    entry.Parts = details.Parts;
                    entry.Textures = details.Textures;
                    entry.ContextId = details.ContextId;
                    entry.CacheHit = details.CacheHit;
                    entry.RecoveryUsed = recoveryUsed;
                    var browserSummary = browser is null ? new BrowserSummary() : ReadBrowserSummary(browser);
                    entry.IndexSource = browserSummary.IndexSource;
                    entry.IndexSeconds = browserSummary.IndexSeconds;
                    entry.IndexNote = browserSummary.IndexNote;
                    entry.IndexFailed = browserSummary.IndexFailed;
                    entry.IsBusy = browserSummary.IsBusy;
                    entry.BrowserLastError = browserSummary.LastError;
                    entry.ModelLoadWorkMs = browserSummary.LastModelLoadWorkMilliseconds;
                    entry.ModelLoadUiDispatchMs = browserSummary.LastModelLoadUiDispatchMilliseconds;
                    entry.SurfaceConversionMs = browserSummary.LastSurfaceConversionMilliseconds;
                    entry.GpuContextCreateMs = browserSummary.LastGpuContextCreateMilliseconds;
                    entry.GpuPipelineMs = browserSummary.LastGpuPipelineMilliseconds;
                    entry.GpuStatusBeforeClose = browserSummary.GpuStatus;
                    heldBrowser = browser;
                    heldGpuViewport = browser is null ? null : GetGpuViewport(browser);
                    entry.GpuViewportObjectPresent = heldGpuViewport is not null;
                    entry.GpuContextAliveBeforeClose = IsGpuContextAlive(heldGpuViewport);
                    frameSeen = true;
                    break;
                }
                if (!recoveryUsed && indexReady && indexReadySeenMs > 0
                    && string.Equals(selectedId, target.Id, StringComparison.OrdinalIgnoreCase)
                    && host is not null && host.RenderedPartCount == 0
                    && cycleClock.Elapsed.TotalMilliseconds - indexReadySeenMs >= 400)
                {
                    var hostContextId = ReadStringMember(host, "_selectedContextId");
                    if (hostContextId.Length == 0)
                    {
                        recoveryUsed = true;
                        entry.RecoveryUsed = true;
                        entry.RecoveryMs = Round(cycleClock.Elapsed.TotalMilliseconds);
                        Console.WriteLine("GAPS_LEAK_RECOVERY|cycle=" + cycle + "|ms=" + entry.RecoveryMs.ToString("F1", CultureInfo.InvariantCulture));
                        host.SelectMonsterEntity(target.Id);
                    }
                }
                var diagDetails = host is null ? new ModelDetails() : ReadModelDetails(host);
                lastDiagnostic = "selected=" + selectedId + ";code=" + host?.SelectedModelCode + ";parts=" + host?.RenderedPartCount
                    + ";backend=" + viewport?.Backend + ";reason=" + viewport?.Reason + ";indexReady=" + indexReady
                    + ";browserError=" + diagDetails.LastError;
                await Task.Delay(plan.PollIntervalMs);
                System.Windows.Forms.Application.DoEvents();
            }
            if (!viewModelReady || !frameSeen)
                throw new TimeoutException("Leak cycle " + cycle + " did not reach a valid frame. " + lastDiagnostic);
            Console.WriteLine("GAPS_LEAK_CYCLE|cycle=" + cycle + "|class=" + entry.ModelClass + "|id=" + entry.TargetId
                + "|code=" + entry.SelectedModelCode + "|ms=" + entry.OpenAndSelectMs.ToString("F1", CultureInfo.InvariantCulture)
                + "|backend=" + entry.ViewportBackend + "|recovery=" + entry.RecoveryUsed
                + "|gpuBefore=" + entry.GpuContextAliveBeforeClose + "|modelLoadMs=" + entry.ModelLoadWorkMs.ToString("F1", CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            entry.Error = error.GetType().Name + ": " + error.Message;
            leak.CycleFailures++;
            Console.WriteLine("GAPS_LEAK_CYCLE_ERROR|cycle=" + cycle + "|error=" + entry.Error);
        }
        finally
        {
            if (session is not null)
            {
                session.Dispose();
                session = null;
            }
            await Task.Delay(250);
            System.Windows.Forms.Application.DoEvents();
        }
        entry.ElapsedMs = Round(cycleClock.Elapsed.TotalMilliseconds);
        entry.BrowserDisposedAfterClose = heldBrowser is not null && ReadFieldBool(heldBrowser, "disposed");
        entry.BrowserGpuViewportFieldNullAfterClose = heldBrowser is null || GetGpuViewport(heldBrowser) is null;
        entry.GpuContextAliveAfterClose = IsGpuContextAlive(heldGpuViewport);
        entry.GpuDisposedAfterClose = heldGpuViewport is null || ReadFieldBool(heldGpuViewport, "disposed");
        entry.GpuBackendFieldNullAfterClose = heldGpuViewport is null || GetGpuBackend(heldGpuViewport) is null;
        if (entry.GpuContextAliveAfterClose) liveGpuAfterCloseCycles++;
        if (cycle % 5 == 0)
        {
            var snapshot = TakeGcSnapshot(cycle, entry.GpuContextAliveAfterClose, entry.ViewportBackend, entry.GpuStatusBeforeClose);
            snapshot.CyclesWithLiveGpuContextAfterClose = liveGpuAfterCloseCycles;
            leak.Snapshots.Add(snapshot);
            Console.WriteLine("GAPS_LEAK_SNAPSHOT|cycle=" + snapshot.Cycle
                + "|workingSetBytes=" + snapshot.WorkingSetBytes
                + "|managedHeapAfterGcBytes=" + snapshot.ManagedHeapAfterGcBytes
                + "|handleCount=" + snapshot.HandleCount
                + "|gpuContextAlive=" + snapshot.GpuContextAlive);
        }
    }
    leak.ExecutedCycles = leak.Cycles.Count;
    leak.CompletedCycles = leak.Cycles.Count(c => string.IsNullOrEmpty(c.Error));
    leak.LiveGpuContextAfterCloseCycles = liveGpuAfterCloseCycles;
    if (leak.CycleFailures > 0)
    {
        report.Error = leak.CycleFailures + " leak cycle(s) failed; see leak.cycles[].error.";
        exitCode = 1;
    }
}

WindowSession CreateSession(string modeSuffix, string? initialModel, string suffix)
{
    var location = WorkspaceDiscovery.Locate(workspace, null);
    if (!location.IsAvailable)
        throw new InvalidDataException("The workspace did not resolve: " + (location.Error ?? "unknown"));
    var preferencesPath = Path.Combine(outputFolder, "timing-preferences-" + suffix + ".json");
    if (File.Exists(preferencesPath)) File.Delete(preferencesPath);
    var preferencesService = new PreferencesService(preferencesPath);
    var preferences = preferencesService.Load();
    var thumbnails = new WorkspaceThumbnailService(location.Root);
    var options = AppLaunchOptions.Parse(new[]
    {
        "--workspace", workspace,
        "--category", "monsters",
        "--select", initialModel ?? "",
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
    return new WindowSession(window, viewModel, thumbnails, preferencesPath);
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

static T? GetPrivateField<T>(object? instance, string name) where T : class
{
    if (instance is null) return null;
    var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    return field?.GetValue(instance) as T;
}

static object? GetGpuViewport(object browser)
{
    return browser.GetType().GetField("gpuViewport", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(browser);
}

static object? GetGpuBackend(object gpuViewport)
{
    return gpuViewport.GetType().GetField("backend", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(gpuViewport);
}

static bool IsGpuContextAlive(object? gpuViewport)
{
    if (gpuViewport is null) return false;
    var backend = GetGpuBackend(gpuViewport);
    var disposed = ReadFieldBool(gpuViewport, "disposed");
    return backend is not null && !disposed;
}

static bool ReadFieldBool(object instance, string name)
{
    var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    var value = field?.GetValue(instance);
    return value is bool boolean && boolean;
}

static string ReadTextBlock(object host, string fieldName)
{
    var field = host.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
    return (field?.GetValue(host) as TextBlock)?.Text ?? "";
}

static Dictionary<string, double> ReadStartupTimings(MainWindow window)
{
    var result = new Dictionary<string, double>(StringComparer.Ordinal);
    var startup = typeof(MainWindow).GetField("_modelStartup", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window);
    if (startup is null) return result;
    var timings = startup.GetType().GetField("Timings")?.GetValue(startup) as Dictionary<string, double>;
    if (timings is null) return result;
    foreach (var pair in timings) result[pair.Key] = Math.Round(pair.Value, 3);
    return result;
}

static BrowserSummary ReadBrowserSummary(object browser)
{
    var summary = new BrowserSummary();
    summary.IndexReady = ReadBoolMember(browser, "IndexReady");
    summary.IndexFailed = ReadBoolMember(browser, "IndexFailed");
    summary.IsBusy = ReadBoolMember(browser, "IsBusy");
    summary.IndexSource = ReadStringMember(browser, "IndexSource");
    summary.IndexSeconds = ReadDoubleMember(browser, "IndexSeconds");
    summary.IndexNote = ReadStringMember(browser, "IndexNote");
    summary.IndexCount = ReadIntMember(browser, "IndexCount");
    summary.LastError = ReadStringMember(browser, "LastError");
    summary.GpuStatus = ReadStringMember(browser, "GpuStatus");
    summary.LastModelLoadWorkMilliseconds = ReadDoubleMember(browser, "LastModelLoadWorkMilliseconds");
    summary.LastModelLoadUiDispatchMilliseconds = ReadDoubleMember(browser, "LastModelLoadUiDispatchMilliseconds");
    summary.LastModelSelectionMilliseconds = ReadDoubleMember(browser, "LastModelSelectionMilliseconds");
    summary.LastSurfaceConversionMilliseconds = ReadDoubleMember(browser, "LastSurfaceConversionMilliseconds");
    summary.LastGpuContextCreateMilliseconds = ReadDoubleMember(browser, "LastGpuContextCreateMilliseconds");
    summary.LastGpuPipelineMilliseconds = ReadDoubleMember(browser, "LastGpuPipelineMilliseconds");
    return summary;
}

static bool ContextMatchesCode(DqixModelContext context, string modelCode)
{
    if (string.IsNullOrEmpty(modelCode)) return false;
    return string.Equals(Path.GetFileNameWithoutExtension(context.NativePath ?? ""), modelCode, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFileNameWithoutExtension(context.SourcePath ?? ""), modelCode, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFileNameWithoutExtension(context.Source ?? ""), modelCode, StringComparison.OrdinalIgnoreCase);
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

static double ReadDoubleMember(object instance, string name)
{
    var type = instance.GetType();
    object? value = null;
    var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    if (property is not null) value = property.GetValue(instance);
    else value = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance);
    return value is null ? 0.0 : Convert.ToDouble(value, CultureInfo.InvariantCulture);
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

static FlowSummary ReadFlowSummary(string folder)
{
    var summary = new FlowSummary();
    var path = Path.Combine(folder, "mainwindow-flow.log");
    if (!File.Exists(path)) return summary;
    var lines = File.ReadAllLines(path, Encoding.UTF8);
    summary.LineCount = lines.Length;
    foreach (var line in lines)
    {
        if (line.Contains("\tmonster-selection\t", StringComparison.Ordinal))
        {
            summary.SelectionLine = line;
            summary.SelectionRendererIndexReady = line.Contains("rendererIndexReady=True", StringComparison.Ordinal);
        }
        if (line.Contains("\tmonster-context-resolution\t", StringComparison.Ordinal))
        {
            summary.HasContextResolution = true;
            if (line.Contains("stopped", StringComparison.Ordinal)) summary.HasContextResolutionStop = true;
            summary.ContextResolutionLine = line;
        }
    }
    return summary;
}

static GcSnapshot TakeGcSnapshot(int cycle, bool gpuAlive, string backend, string gpuStatus)
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    using var process = Process.GetCurrentProcess();
    process.Refresh();
    return new GcSnapshot
    {
        Cycle = cycle,
        WorkingSetBytes = process.WorkingSet64,
        PrivateMemoryBytes = process.PrivateMemorySize64,
        ManagedHeapAfterGcBytes = GC.GetTotalMemory(true),
        HandleCount = process.HandleCount,
        ThreadCount = process.Threads.Count,
        GpuContextAlive = gpuAlive,
        ViewportBackend = backend,
        GpuStatus = gpuStatus
    };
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

static double Round(double value) => Math.Round(value, 3);

static GapsEnvironment BuildEnvironment(GapsPlan plan)
{
    var environment = plan.Environment ?? new GapsEnvironment();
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
    return environment;
}

sealed class WindowSession : IDisposable
{
    public WindowSession(MainWindow window, MainWindowViewModel viewModel, WorkspaceThumbnailService thumbnails, string preferencesPath)
    {
        Window = window;
        ViewModel = viewModel;
        Thumbnails = thumbnails;
        PreferencesPath = preferencesPath;
    }
    public MainWindow Window { get; }
    public MainWindowViewModel ViewModel { get; }
    public WorkspaceThumbnailService Thumbnails { get; }
    public string PreferencesPath { get; }
    public void Dispose()
    {
        try { Window.Close(); } catch { }
        try { Thumbnails.Dispose(); } catch { }
    }
}

sealed class GapsPlan
{
    public string Mode { get; set; } = "";
    public string InitialModel { get; set; } = "";
    public string InitialModelCode { get; set; } = "";
    public double OpenTimeoutSeconds { get; set; }
    public double SelectionTimeoutSeconds { get; set; }
    public double RaceObservationMs { get; set; }
    public int LeakCycles { get; set; }
    public int PollIntervalMs { get; set; } = 2;
    public GapsEnvironment? Environment { get; set; }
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

sealed class GapsReport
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
    public GapsEnvironment Environment { get; set; } = new();
    public CacheState CacheBefore { get; set; } = new();
    public CacheState CacheAfter { get; set; } = new();
    public MemorySnapshot MemoryBefore { get; set; } = new();
    public MemorySnapshot MemoryAfterOpen { get; set; } = new();
    public MemorySnapshot MemoryAfterClose { get; set; } = new();
    public ThumbnailIndexInfo? ThumbnailIndex { get; set; }
    public List<ThumbnailMeasurement> Thumbnails { get; set; } = new();
    public ThumbnailSummary? ThumbnailSummary { get; set; }
    public OpenToFirstFrame OpenToFirstFrame { get; set; } = new();
    public ColdOpenBreakdown? ColdOpen { get; set; }
    public RaceReport? Race { get; set; }
    public LeakReport? Leak { get; set; }
}

sealed class GapsEnvironment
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
    public string BuildConfiguration { get; set; } = "Release";
    public string GitCommit { get; set; } = "";
    public string GitBranch { get; set; } = "";
    public string ProbeProject { get; set; } = "tests/agent4/DqixModelGapsProbe";
    public bool DqixWorkspaceEnvUnset { get; set; }
    public double AppSetupMs { get; set; }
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

sealed class ThumbnailIndexInfo
{
    public bool FromCache { get; set; }
    public double Seconds { get; set; }
    public double ProbeWallMs { get; set; }
    public int Contexts { get; set; }
    public string CachePath { get; set; } = "";
    public string Detail { get; set; } = "";
}

sealed class ThumbnailMeasurement
{
    public string TargetId { get; set; } = "";
    public string ModelClass { get; set; } = "";
    public string ExpectedModelCode { get; set; } = "";
    public string Reason { get; set; } = "";
    public int ContextMatches { get; set; }
    public string ContextId { get; set; } = "";
    public string NativePath { get; set; } = "";
    public string MasterKey { get; set; } = "";
    public string Status { get; set; } = "";
    public string Generator { get; set; } = "";
    public string FallbackReason { get; set; } = "";
    public string CacheHitAfterGenerate { get; set; } = "";
    public string UnavailableReason { get; set; } = "";
    public double WallMs { get; set; }
    public double GeneratorElapsedMs { get; set; }
    public bool MasterVisible { get; set; }
    public long MasterBytes { get; set; }
    public string MasterPath { get; set; } = "";
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public bool MasterPngExists { get; set; }
    public string Error { get; set; } = "";
}

sealed class ThumbnailSummary
{
    public int N { get; set; }
    public int Ready { get; set; }
    public int Failed { get; set; }
    public double TargetMs { get; set; }
    public double MedianMs { get; set; }
    public double P95Ms { get; set; }
    public string P95Method { get; set; } = "";
    public double MinMs { get; set; }
    public double MaxMs { get; set; }
    public double MeanMs { get; set; }
    public double TotalElapsedMs { get; set; }
    public int OverTargetCount { get; set; }
    public List<string> OverTargetIds { get; set; } = new();
    public int MissedOrFailedCount { get; set; }
    public List<string> MissedOrFailedIds { get; set; } = new();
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

sealed class ColdOpenBreakdown
{
    public double AppSetupMs { get; set; }
    public double ViewModelReadyMs { get; set; }
    public double ViewModelInitializeMs { get; set; }
    public double BrowserCreatedFirstSeenMs { get; set; }
    public double IndexReadyFirstSeenMs { get; set; }
    public double FirstFrameMs { get; set; }
    public double StartupOpenMs { get; set; }
    public Dictionary<string, double> StartupTimings { get; set; } = new();
    public double StartupOpenToBrowserFirstSeenMs { get; set; }
    public double IndexSecondsFromBrowser { get; set; }
    public string IndexSource { get; set; } = "";
    public string IndexNote { get; set; } = "";
    public int IndexCount { get; set; }
    public bool IndexFromCache { get; set; }
    public double BrowserFirstSeenToIndexReadyMs { get; set; }
    public double IndexReadyToFirstFrameMs { get; set; }
    public double ModelLoadWorkMs { get; set; }
    public double ModelLoadUiDispatchMs { get; set; }
    public double SurfaceConversionMs { get; set; }
    public double GpuContextCreateMs { get; set; }
    public double GpuPipelineMs { get; set; }
    public string GpuStatus { get; set; } = "";
    public bool IndexReadyRaceRecoveryUsed { get; set; }
    public bool ThisRunIsSingleSample { get; set; }
}

sealed class RaceReport
{
    public string Mode { get; set; } = "";
    public bool Reproduced { get; set; }
    public bool FirstFrameSeen { get; set; }
    public double FirstFrameMs { get; set; }
    public double ElapsedMs { get; set; }
    public double DetectedAtMs { get; set; }
    public bool ViewModelReady { get; set; }
    public double ViewModelReadyMs { get; set; }
    public bool IndexReadySeen { get; set; }
    public double IndexReadyFirstSeenMs { get; set; }
    public double ObservationWindowMs { get; set; }
    public string SelectedId { get; set; } = "";
    public string ExpectedModelCode { get; set; } = "";
    public string HostSelectedModelCode { get; set; } = "";
    public int RenderedPartCount { get; set; }
    public string SelectedContextId { get; set; } = "";
    public string PendingEntityId { get; set; } = "";
    public string PendingModelCode { get; set; } = "";
    public string HeadingText { get; set; } = "";
    public string SelectionNoteText { get; set; } = "";
    public string RendererStatusText { get; set; } = "";
    public bool BrowserIndexReady { get; set; }
    public bool IndexReady { get; set; }
    public bool IndexFailed { get; set; }
    public bool IsBusy { get; set; }
    public string IndexSource { get; set; } = "";
    public double IndexSeconds { get; set; }
    public string IndexNote { get; set; } = "";
    public int IndexCount { get; set; }
    public string BrowserLastError { get; set; } = "";
    public string GpuStatus { get; set; } = "";
    public string ViewportBackend { get; set; } = "";
    public string ViewportReason { get; set; } = "";
    public double ViewportWidth { get; set; }
    public double ViewportHeight { get; set; }
    public bool FrameValid { get; set; }
    public bool RecoveryUsed { get; set; }
    public FlowSummary Flow { get; set; } = new();
}

sealed class FlowSummary
{
    public int LineCount { get; set; }
    public string SelectionLine { get; set; } = "";
    public bool SelectionRendererIndexReady { get; set; }
    public bool HasContextResolution { get; set; }
    public bool HasContextResolutionStop { get; set; }
    public string ContextResolutionLine { get; set; } = "";
}

sealed class LeakReport
{
    public int PlannedCycles { get; set; }
    public int ExecutedCycles { get; set; }
    public int CompletedCycles { get; set; }
    public int CycleFailures { get; set; }
    public int LiveGpuContextAfterCloseCycles { get; set; }
    public List<TargetPlan> Targets { get; set; } = new();
    public List<LeakCycle> Cycles { get; set; } = new();
    public List<GcSnapshot> Snapshots { get; set; } = new();
}

sealed class LeakCycle
{
    public int Cycle { get; set; }
    public string TargetId { get; set; } = "";
    public string ModelClass { get; set; } = "";
    public string ExpectedModelCode { get; set; } = "";
    public bool SelectionViaOpen { get; set; }
    public double OpenAndSelectMs { get; set; }
    public string SelectedId { get; set; } = "";
    public string SelectedModelCode { get; set; } = "";
    public string ViewportBackend { get; set; } = "";
    public string ViewportReason { get; set; } = "";
    public double IndexReadySeenMs { get; set; }
    public bool ViewportVisible { get; set; }
    public int Joints { get; set; }
    public int Triangles { get; set; }
    public int Parts { get; set; }
    public int Textures { get; set; }
    public string ContextId { get; set; } = "";
    public bool CacheHit { get; set; }
    public bool RecoveryUsed { get; set; }
    public double RecoveryMs { get; set; }
    public string IndexSource { get; set; } = "";
    public double IndexSeconds { get; set; }
    public string IndexNote { get; set; } = "";
    public bool IndexFailed { get; set; }
    public bool IsBusy { get; set; }
    public string BrowserLastError { get; set; } = "";
    public double ModelLoadWorkMs { get; set; }
    public double ModelLoadUiDispatchMs { get; set; }
    public double SurfaceConversionMs { get; set; }
    public double GpuContextCreateMs { get; set; }
    public double GpuPipelineMs { get; set; }
    public string GpuStatusBeforeClose { get; set; } = "";
    public bool GpuViewportObjectPresent { get; set; }
    public bool GpuContextAliveBeforeClose { get; set; }
    public double ElapsedMs { get; set; }
    public bool BrowserDisposedAfterClose { get; set; }
    public bool BrowserGpuViewportFieldNullAfterClose { get; set; }
    public bool GpuContextAliveAfterClose { get; set; }
    public bool GpuDisposedAfterClose { get; set; }
    public bool GpuBackendFieldNullAfterClose { get; set; }
    public string Error { get; set; } = "";
}

sealed class GcSnapshot
{
    public int Cycle { get; set; }
    public long WorkingSetBytes { get; set; }
    public long PrivateMemoryBytes { get; set; }
    public long ManagedHeapAfterGcBytes { get; set; }
    public int HandleCount { get; set; }
    public int ThreadCount { get; set; }
    public bool GpuContextAlive { get; set; }
    public string ViewportBackend { get; set; } = "";
    public string GpuStatus { get; set; } = "";
    public int CyclesWithLiveGpuContextAfterClose { get; set; }
}

sealed class BrowserSummary
{
    public bool IndexReady { get; set; }
    public bool IndexFailed { get; set; }
    public bool IsBusy { get; set; }
    public string IndexSource { get; set; } = "";
    public double IndexSeconds { get; set; }
    public string IndexNote { get; set; } = "";
    public int IndexCount { get; set; }
    public string LastError { get; set; } = "";
    public string GpuStatus { get; set; } = "";
    public double LastModelLoadWorkMilliseconds { get; set; }
    public double LastModelLoadUiDispatchMilliseconds { get; set; }
    public double LastModelSelectionMilliseconds { get; set; }
    public double LastSurfaceConversionMilliseconds { get; set; }
    public double LastGpuContextCreateMilliseconds { get; set; }
    public double LastGpuPipelineMilliseconds { get; set; }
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

static class ReportJsonOptions
{
    public static readonly JsonSerializerOptions Instance = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}
