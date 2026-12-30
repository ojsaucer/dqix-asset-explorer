// Headless UI performance probe for the Avalonia shell (DQIXAssetExplorer.Avalonia).
//
// It drives the real MainWindowViewModel and the real PreparedWorkspaceCatalogService that the
// app uses, with no window and no desktop application lifetime. Each measured action produces
// one event row in the UI performance schema (docs/release/ui-performance-analytics-2026-12-30.md).
//
// Usage:
//   DqixUiPerfProbe --workspace <prepared workspace> --out-rows <raw rows json>
//                   --prefs <prefs json> --diag <diag json> --run-id <id> --commit <commit>
//
// Actions covered headless: open (catalog load / app open), list (page or search list ready),
// select (item selected), open with surface=tab (tab sections built), preview (preview state final).
// Not covered headless: first frame (model/map viewport), export, and realized-row thumbnail paint.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;

namespace DqixUiPerfProbe;

internal static class Program
{
    private static readonly string[] PageOrder =
    {
        "monsters", "characters", "equipment", "items", "maps", "skills", "effects",
        "models", "animations", "textures", "sprites", "audio", "movies", "fonts",
        "text", "scripts", "datatables", "all"
    };

    private static readonly Dictionary<string, string> PageFileType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["monsters"] = "monster", ["characters"] = "character", ["equipment"] = "equipment",
        ["items"] = "item", ["maps"] = "map", ["skills"] = "skill", ["effects"] = "effect",
        ["models"] = "model", ["animations"] = "animation", ["textures"] = "texture",
        ["sprites"] = "sprite", ["audio"] = "audio", ["movies"] = "movie", ["fonts"] = "font",
        ["text"] = "text", ["scripts"] = "script", ["datatables"] = "datatable", ["all"] = "file"
    };

    private static readonly Dictionary<string, double> CatalogTimings = new();
    private static readonly List<Dictionary<string, object?>> Rows = new();
    private static string RunId = "";
    private static string Commit = "";
    private static string AppVersion = "";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            return RunAsync(args).GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("PROBE-FAILED|" + error.GetType().Name + "|" + error.Message);
            Console.Error.WriteLine(error.ToString());
            return 1;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        var workspace = Value(args, "--workspace") ?? throw new ArgumentException("--workspace is required");
        var outRows = Value(args, "--out-rows") ?? throw new ArgumentException("--out-rows is required");
        var prefsPath = Value(args, "--prefs") ?? Path.Combine(Path.GetTempPath(), "dqix-ui-perf-prefs.json");
        var diagPath = Value(args, "--diag") ?? "";
        RunId = Value(args, "--run-id") ?? DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        Commit = Value(args, "--commit") ?? "unknown";
        AppVersion = typeof(MainWindowViewModel).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .Select(a => a.InformationalVersion).FirstOrDefault()
            ?? typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString() ?? "unknown";

        if (!Directory.Exists(workspace)) throw new DirectoryNotFoundException("Workspace not found: " + workspace);
        foreach (var stale in new[] { prefsPath, diagPath })
        {
            if (!string.IsNullOrWhiteSpace(stale) && File.Exists(stale)) File.Delete(stale);
        }

        var clock = Stopwatch.StartNew();

        // Register Avalonia's Skia render interface without a windowing platform, so the real
        // preview bitmap decode path runs the same way the app calls it (new Bitmap(stream)).
        try
        {
            Avalonia.Skia.SkiaPlatform.Initialize();
        }
        catch (Exception error)
        {
            Console.WriteLine("avalonia-headless-init|" + error.GetType().Name + "|" + error.Message);
        }

        // ---- 1. Cold app open: a fresh view model over the real catalog service. ----
        var coldStart = Stopwatch.StartNew();
        var cold = BuildViewModel(workspace, prefsPath, diagPath);
        await cold.InitializeAsync();
        coldStart.Stop();
        if (!cold.HasWorkspace || cold.LoadError is not null)
        {
            throw new InvalidOperationException("Workspace load failed: " + cold.LoadError);
        }

        Row("App", "app", "page", "all", "open", "cold", coldStart.Elapsed.TotalMilliseconds, cold.BrowserItems.Count, "loaded",
            "cold app open: view model construction, catalog load, initial page and first preview", null, null);

        // Existing timing hook: the diagnostics JSON carries the catalog load split under TimingsMs.
        ReadCatalogTimings(diagPath);
        foreach (var pair in CatalogTimings)
        {
            Row("Workspace", "workspace", "component", "all", "open", "cold", pair.Value, 0, "loaded",
                "existing hook: PreparedWorkspaceCatalogService.TimingsMs." + pair.Key, null, null);
        }

        // ---- 2. Cold pass over every page (first user navigation in this process). ----
        await MeasureAllPagesAsync(cold, "cold", tabs: true);

        // ---- 3. Warm pass over every page (same process, view-model and bitmap caches warm). ----
        await MeasureAllPagesAsync(cold, "warm", tabs: true);

        // ---- 4. Search: first query (cold) and the same query again (warm). ----
        await MeasureSearchAsync(cold, "slime", "cold");
        cold.GlobalSearchText = "";
        await WaitUntilAsync(() => !cold.IsLoading && cold.Title != "Search results", "clear search", 30000);
        await WaitUntilAsync(() => !cold.IsBrowserBusy, "clear search list", 30000);
        await Task.Delay(200);
        await MeasureSearchAsync(cold, "slime", "warm");

        // ---- 5. Warm app open: a second view model in the same process (OS file cache warm). ----
        var warmStart = Stopwatch.StartNew();
        var warm = BuildViewModel(workspace, prefsPath, diagPath);
        await warm.InitializeAsync();
        warmStart.Stop();
        Row("App", "app", "page", "all", "open", "warm", warmStart.Elapsed.TotalMilliseconds, warm.BrowserItems.Count,
            warm.LoadError is null ? "loaded" : "error",
            "warm app open: second view model in the same process", null, null);
        warm.FlushPreferences();

        cold.FlushPreferences();

        var directory = Path.GetDirectoryName(Path.GetFullPath(outRows));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var payload = new
        {
            schemaVersion = 1,
            kind = "dqix-ui-performance-rows",
            generatedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            runId = RunId,
            probeWallMs = Math.Round(clock.Elapsed.TotalMilliseconds, 3),
            appVersion = AppVersion,
            commit = Commit,
            rows = Rows
        };
        File.WriteAllText(outRows, JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }), new System.Text.UTF8Encoding(false));
        Console.WriteLine("PROBE-ROWS|" + Rows.Count + "|" + outRows);
        return 0;
    }

    private static MainWindowViewModel BuildViewModel(string workspace, string prefsPath, string diagPath)
    {
        var parsed = new List<string> { "--workspace", workspace, "--prefs", prefsPath };
        if (!string.IsNullOrWhiteSpace(diagPath)) { parsed.Add("--diag"); parsed.Add(diagPath); }
        var options = AppLaunchOptions.Parse(parsed);
        var preferencesService = new PreferencesService(prefsPath);
        var preferences = preferencesService.Load();
        var location = WorkspaceDiscovery.Locate(options.WorkspacePath, preferences.LastWorkspace);
        var thumbnails = new WorkspaceThumbnailService(location.Root);
        var catalog = new PreparedWorkspaceCatalogService(location.Root);
        return new MainWindowViewModel(catalog, thumbnails, preferencesService, preferences, location, options, null);
    }

    private static void ReadCatalogTimings(string diagPath)
    {
        CatalogTimings.Clear();
        if (string.IsNullOrWhiteSpace(diagPath) || !File.Exists(diagPath)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(diagPath));
            if (document.RootElement.TryGetProperty("TimingsMs", out var timings) && timings.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in timings.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Number)
                    {
                        CatalogTimings[property.Name] = Math.Round(property.Value.GetDouble(), 3);
                    }
                }
            }
        }
        catch (Exception error)
        {
            Console.WriteLine("diag-timings-unreadable|" + error.Message);
        }
    }

    private static async Task MeasureAllPagesAsync(MainWindowViewModel vm, string temperature, bool tabs)
    {
        foreach (var pageId in PageOrder)
        {
            var node = vm.NavGroups.SelectMany(group => group.Items)
                .FirstOrDefault(item => string.Equals(item.Id, pageId, StringComparison.OrdinalIgnoreCase));
            var label = node?.Label ?? pageId;
            var fileType = PageFileType.TryGetValue(pageId, out var mapped) ? mapped : "file";

            var previousTitle = vm.Title;
            var before = vm.BrowserItems;
            var sw = Stopwatch.StartNew();
            vm.SelectNavCommand.Execute(pageId);
            var started = vm.IsBrowserBusy;
            if (!started)
            {
                // Either the navigation completed synchronously or the category is not in the
                // catalog (a true no-op). A no-op leaves the title and browser list unchanged.
                await Task.Delay(50);
                if (!vm.IsBrowserBusy && vm.Title == previousTitle && ReferenceEquals(vm.BrowserItems, before))
                {
                    sw.Stop();
                    Row(label, pageId, "page", fileType, "list", temperature, sw.Elapsed.TotalMilliseconds, 0,
                        "no-op", "category not present in this catalog", null, null);
                    continue;
                }
            }
            await WaitUntilAsync(() => !vm.IsBrowserBusy, "navigate " + pageId, 120000);
            sw.Stop();
            var items = vm.BrowserItems;
            var itemCount = items.Count;
            Row(label, pageId, "page", fileType, "list", temperature, sw.Elapsed.TotalMilliseconds, itemCount,
                itemCount == 0 ? "empty" : "ready",
                "page open and browser list ready", null, null);

            if (itemCount == 0) continue;

            var selectedItem = items[0];
            await MeasureSelectAndPreviewAsync(vm, label, pageId, selectedItem, temperature, "first row");

            if (tabs)
            {
                MeasureTabs(vm, label, pageId, selectedItem, temperature);
            }

            if (itemCount > 1)
            {
                await MeasureSelectAndPreviewAsync(vm, label, pageId, items[1], temperature, "second row");
            }
        }
    }

    private static async Task MeasureSelectAndPreviewAsync(
        MainWindowViewModel vm, string pageLabel, string pageId, AssetItemViewModel item, string temperature, string detail)
    {
        var record = item.Record;
        var fileType = FileTypeOf(record);
        var extension = FileExtensionOf(record);

        var sw = Stopwatch.StartNew();
        await vm.UpdateSelectionAsync(item, new[] { item });
        sw.Stop();
        Row(pageLabel, pageId, "item", fileType, "select", temperature, sw.Elapsed.TotalMilliseconds,
            vm.BrowserItems.Count, "selected", detail + ": " + item.Name, extension, item.Id);

        var previewClock = Stopwatch.StartNew();
        var state = vm.PreviewState;
        await WaitUntilAsync(() =>
        {
            state = vm.PreviewState;
            return state is PreviewLoadState.Ready or PreviewLoadState.Unavailable or PreviewLoadState.Failed;
        }, "preview " + item.Id, 30000);
        previewClock.Stop();
        var previewDetail = "from selection start to final preview state; " + (vm.PreviewNote ?? "");
        if (state is PreviewLoadState.Failed or PreviewLoadState.Unavailable)
        {
            previewDetail += "; message=" + (vm.PreviewUnavailableMessage ?? "");
        }
        Row(pageLabel, pageId, "preview", fileType, "preview", temperature, previewClock.Elapsed.TotalMilliseconds,
            1, state.ToString(), previewDetail, extension, item.Id);
    }

    private static void MeasureTabs(
        MainWindowViewModel vm, string pageLabel, string pageId, AssetItemViewModel item, string temperature)
    {
        var record = item.Record;
        var fileType = FileTypeOf(record);
        var extension = FileExtensionOf(record);
        var tabs = vm.Tabs.ToList();
        if (tabs.Count == 0) return;
        var previewTab = tabs.FirstOrDefault(tab => tab.Kind == TabKind.Preview);

        foreach (var tab in tabs)
        {
            if (previewTab is not null && tab.Kind != TabKind.Preview)
            {
                vm.SelectTabCommand.Execute(previewTab);
            }
            var sw = Stopwatch.StartNew();
            vm.SelectTabCommand.Execute(tab);
            sw.Stop();
            var rows = vm.TabSections.Sum(section => section.Rows.Count);
            var related = vm.TabSections.Sum(section => section.Related.Count);
            Row(tab.Label, "tab:" + tab.Kind.ToString().ToLowerInvariant(), "tab", fileType, "open", temperature,
                sw.Elapsed.TotalMilliseconds, rows + related, "sections=" + vm.TabSections.Count,
                "tab sections built for " + pageLabel + " / " + item.Name + "; rows=" + rows + "; related=" + related,
                extension, item.Id);
        }
    }

    private static async Task MeasureSearchAsync(MainWindowViewModel vm, string query, string temperature)
    {
        var before = vm.BrowserItems;
        var sw = Stopwatch.StartNew();
        vm.GlobalSearchText = query;
        await WaitUntilAsync(() => !vm.IsLoading && vm.Title == "Search results" &&
            !ReferenceEquals(vm.BrowserItems, before) && !vm.IsBrowserBusy, "search " + query, 60000);
        sw.Stop();
        Row("Search", "search", "page", "mixed", "list", temperature, sw.Elapsed.TotalMilliseconds,
            vm.BrowserItems.Count, "ready",
            "query=" + query + "; elapsed includes the 150 ms search debounce", null, vm.SelectedAsset?.Id);
    }

    private static string FileTypeOf(ResourceRecord record)
    {
        return record.Type switch
        {
            ResourceType.Monster => "monster",
            ResourceType.Equipment => "equipment",
            ResourceType.Item => "item",
            ResourceType.Map => "map",
            ResourceType.Texture => "texture",
            ResourceType.Font => "font",
            _ => (record.TypeLabel ?? "file").ToLowerInvariant()
        };
    }

    private static string? FileExtensionOf(ResourceRecord record)
    {
        var extension = record.Extension;
        if (string.IsNullOrWhiteSpace(extension))
        {
            var path = record.SourcePath ?? record.PreviewPath ?? record.Name;
            if (!string.IsNullOrWhiteSpace(path)) extension = Path.GetExtension(path);
        }
        return string.IsNullOrWhiteSpace(extension) ? null : extension!.ToLowerInvariant();
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string what, int timeoutMs)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException("Timed out after " + timeoutMs + " ms waiting for " + what);
            }
            await Task.Delay(1);
        }
    }

    private static void Row(
        string page, string pageId, string surface, string fileType, string action, string temperature,
        double elapsedMs, int itemCount, string outcome, string detail,
        string? fileExtension, string? recordId)
    {
        Rows.Add(new Dictionary<string, object?>
        {
            ["timestampUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["runId"] = RunId,
            ["page"] = page,
            ["pageId"] = pageId,
            ["surface"] = surface,
            ["fileType"] = fileType,
            ["fileExtension"] = fileExtension,
            ["action"] = action,
            ["elapsedMs"] = Math.Round(elapsedMs, 3),
            ["temperature"] = temperature,
            ["itemCount"] = itemCount,
            ["appVersion"] = AppVersion,
            ["commit"] = Commit,
            ["outcome"] = outcome,
            ["detail"] = detail,
            ["recordId"] = recordId
        });
    }

    private static string? Value(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }
}
