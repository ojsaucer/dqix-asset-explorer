# UI performance analytics and baseline (2026-12-30)

Status: analyser, schema and first baseline are in place. The baseline measures the Avalonia
shell headlessly (view model and catalog, no window). Actions that need the window (first frame
of the model and map viewports, export, realized-row thumbnail paint) are listed with the exact
hook points the shell must call. This work changes no production app code.

## 1. Event schema

One row per user action. The same fields appear in the JSON report and in the CSV report.

| Field | Type | Meaning |
| --- | --- | --- |
| `timestampUtc` | ISO-8601 string | Time the action finished (UTC). |
| `runId` | string | Identifier of this measurement run. |
| `page` | string | Page or tab label: `Monsters`, `Characters`, `Equipment`, `Items`, `Maps`, `Skills`, `Effects`, `Models`, `Animations`, `Textures`, `Sprites`, `Audio`, `Movies`, `Fonts`, `Text`, `Scripts`, `Data tables`, `All files`, `Search`, `App`, `Workspace`, or a tab label (`Preview`, `Animations`, `Textures`, `Statistics`, `Files`, `Variants`, `Palette`, `References`, `Recipes`, `Availability`). |
| `pageId` | string | Stable id: `monsters` ... `all`, `search`, `app`, `workspace`, or `tab:<kind>` for a tab. |
| `surface` | string | `page`, `tab`, `item`, `preview`, `viewport`, `component`. |
| `fileType` | string | File or resource family: `monster`, `character`, `equipment`, `item`, `map`, `skill`, `effect`, `model`, `animation`, `texture`, `sprite`, `audio`, `movie`, `font`, `text`, `script`, `datatable`, `text table`, `file`, `mixed`, `all`. |
| `fileExtension` | string or null | Extension of the selected file when one exists (for example `.amdj`). |
| `action` | string | One of `open`, `list`, `select`, `first frame`, `preview`, `export`. |
| `elapsedMs` | number | Wall-clock milliseconds, 3 decimal places (`Stopwatch`). |
| `temperature` | string | `cold` or `warm`. |
| `itemCount` | integer | Rows or items involved: browser list rows, tab rows plus related rows, 1 for preview, or 0. |
| `appVersion` | string | Avalonia assembly informational version (`0.8.0+<harness commit>`). |
| `commit` | string | Release commit measured (`754ec933891503c7f1b7c1beb8301561b3429df5`). |
| `outcome` | string | Result: `ready`, `empty`, `no-op`, `loaded`, `selected`, `Ready`, `Unavailable`, `Failed`, `sections=N`. |
| `detail` | string | Human-readable note (query, row name, hook name, error message). |
| `recordId` | string or null | Asset id of the selected record when one exists. |

Action meanings in this baseline:

- `open`: app open (`page=App`) or opening a tab (`surface=tab`) or a catalog component row.
- `list`: switching to a page or running a search until the browser list is ready.
- `select`: selecting a browser row (tabs appear) or a second row for the warm row.
- `preview`: from selection start until the preview state is final (`Ready`, `Unavailable`, `Failed`).
- `first frame`: reserved for the model and map viewport frame; not measured headless.
- `export`: reserved for export actions; not measured headless.

Temperature:

- `cold`: first time that page, tab or item is acted on in this process (after startup).
- `warm`: second time in the same process, app view-model and bitmap caches populated.
- App open `cold` is the first view model in a fresh process; App open `warm` is a second view
  model in the same process (OS file cache warm, app caches fresh).
- The first page (Monsters) is already open after startup; its `list` row measures the first
  user navigation back to Monsters, not the initial load. App open covers the initial load.

## 2. Harness

- Probe: `tests/agent4/DqixUiPerfProbe/` (`DqixUiPerfProbe.csproj`, `Program.cs`). It references
  `src/DqixAvalonia` and drives the real `MainWindowViewModel`,
  `PreparedWorkspaceCatalogService`, `WorkspaceThumbnailService` and `PreferencesService` with
  no window. It registers Avalonia's Skia render interface with
  `Avalonia.Skia.SkiaPlatform.Initialize()` so the real preview decode path (`new Bitmap`) runs.
  It never starts an Avalonia desktop lifetime or creates a window.
- Runner: `scripts/Measure-DqixUiPerformance.ps1`. It takes the shared `benchmark` lock through
  `ci/Invoke-DqixExclusive.ps1` (waits up to 900 s), builds the probe in Release, runs it, checks
  every row against the schema, and writes one JSON report and one CSV report.

Run:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Measure-DqixUiPerformance.ps1 -Label baseline
```

Defaults: workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`,
output folder `J:\dqix-agent4-ui-performance-2026-12-30`, release commit `754ec933891503c7f1b7c1beb8301561b3429df5`.
Use `-NoBuild` to reuse the built probe, or `-OutputDirectory` and `-Label` for another run.

Outputs for this baseline (on `J:`):

| File | Bytes / SHA-256 |
| --- | --- |
| `J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.json` | 267,356 B, `b0d6b8bd35b36ff9f152316a56ea81991fa174a64d19c7d91a1352a867fa9478` |
| `J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.csv` | 90,808 B, `3594dc3bcc7b8096a6c1a4d24c45b44df238fcd4bc766213fd3d72504cd47c5e` |
| `J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.rows.json` | Probe rows (181,846 B) |
| `J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.diag.json` | Existing diagnostics hook output (`TimingsMs`) |
| `J:\dqix-agent4-ui-performance-2026-12-30\ui-performance-baseline.probe.log` | Probe stdout |

The JSON report has `schemaVersion`, `kind` (`dqix-ui-performance-report`), `runId`, `meta`,
`summary` (count/min/median/max/sum per action and temperature), `slowestFive`, and `rows`.
The CSV report has the 16 schema columns and one line per row.

## 3. Baseline result (2026-12-30, release 754ec933, machine JAY)

Run: 276 rows, probe wall time 7,777.8 ms, harness wall time 8,657.2 ms (build skipped, no lock
wait). Measured Avalonia DLL was built in the Agent 4 worktree at `06f99af`; the only change
between `754ec933` and `06f99af` is a report document, so the Avalonia sources are the same.
`appVersion` is `0.8.0+06f99afd3ba5d5ef008e5c329d335303ae66eec2`.

Coverage: all 18 pages plus Search, cold and warm (19 list rows each); all 10 tab kinds
(`Preview`, `Animations`, `Textures`, `Statistics`, `Files`, `Variants`, `Palette`,
`References`, `Recipes`, `Availability`) opened cold and warm on the first row of each
non-empty page; 32 item selections per temperature; 64 preview rows (28 `Ready`, 36
`Unavailable` because those records have no cached preview image in this workspace); Skills and
Scripts have 0 rows in this catalog, so their lists are `empty`.

### App open and catalog load (existing `TimingsMs` hook)

| Row | ms |
| --- | ---: |
| App open, cold (catalog load + initial page + first preview) | 3,996.2 |
| App open, warm (second view model, same process) | 1,668.5 |
| Catalog total (`TimingsMs.total`) | 3,774.1 |
| Catalog semantic (`TimingsMs.semantic`) | 3,339.5 |
| Catalog inventory (`TimingsMs.inventory`) | 2,825.5 |
| Catalog textures (`TimingsMs.textures`) | 2,530.3 |
| Catalog links (`TimingsMs.links`) | 178.0 |
| Catalog fonts (`TimingsMs.fonts`) | 68.9 |

Textures, semantic, inventory and fonts load in parallel; `total` is wall time, not the sum.

### Page list ready (`action=list`, cold / warm)

| Page | Rows | Cold ms | Warm ms |
| --- | ---: | ---: | ---: |
| Monsters | 438 | 69.4 | 0.8 |
| Characters | 974 | 1.4 | 13.4 |
| Equipment | 944 | 15.1 | 15.3 |
| Items | 1,178 | 1.5 | 1.4 |
| Maps | 669 | 1.0 | 0.9 |
| Skills | 0 | 11.0 | 14.4 |
| Effects | 2,620 | 15.4 | 15.5 |
| Models | 13,105 | 29.4 | 13.5 |
| Animations | 16,551 | 47.2 | 32.5 |
| Textures | 16,026 | 63.2 | 16.8 |
| Sprites | 1,459 | 15.0 | 1.9 |
| Audio | 7 | 15.4 | 13.5 |
| Movies | 6 | 15.4 | 15.7 |
| Fonts | 539 | 1.1 | 0.7 |
| Text | 593 | 15.9 | 15.2 |
| Scripts | 0 | 15.0 | 15.2 |
| Data tables | 670 | 1.1 | 14.7 |
| All files | 77,359 | 200.9 | 158.3 |
| Search (`slime`, 45 matches) | 45 | 251.9 | 280.4 |

Search times include the app's 150 ms search debounce. Many small pages sit near 15 ms because
the list build runs on a worker task and the measurement includes task dispatch and polling.

### Item select, preview and tabs

- Select (`action=select`, 64 rows): cold max 1.86 ms, median 0.10 ms; warm max 0.71 ms,
  median 0.09 ms. Slowest: Monsters first row 1.86 ms, Monsters second row 1.16 ms, Effects
  texture 0.63 ms, Equipment equipment 0.60 ms.
- Preview (`action=preview`, 64 rows, 28 `Ready` and 36 `Unavailable`): slowest `Ready` rows
  are Fonts font 14.7 ms cold and 14.6 ms warm, Effects texture 14.7 ms cold, Textures texture
  14.2 ms warm, Items item 12.7 ms warm. Unavailable rows are immediate (no cached preview).
- Tabs (`action=open`, `surface=tab`, 102 rows: 51 cold and 51 warm): slowest cold rows are
  Availability on equipment 11.5 ms (1 row), Animations on monster 7.1 ms (11 rows), Recipes on
  equipment 4.9 ms (4 rows), Files on monster 3.2 ms (31 rows), Variants on equipment 1.6 ms.
  All other cold tabs are below 1.3 ms. Every warm tab row is 0.11 ms or less.

### Slowest five rows in the baseline (all rows)

| Rank | Row | Condition | ms |
| ---: | --- | --- | ---: |
| 1 | App / `all` / `open` (app open) | cold | 3,996.2 |
| 2 | Workspace / catalog total (`TimingsMs.total`) | cold | 3,774.1 |
| 3 | Workspace / semantic index load | cold | 3,339.5 |
| 4 | Workspace / inventory load | cold | 2,825.5 |
| 5 | Workspace / texture library load | cold | 2,530.3 |

### Slowest five browsing actions (page, tab, select, preview)

| Rank | Page | Action | Condition | Items | ms |
| ---: | --- | --- | --- | ---: | ---: |
| 1 | Search | list | warm | 45 | 280.4 |
| 2 | Search | list | cold | 45 | 251.9 |
| 3 | All files | list | cold | 77,359 | 200.9 |
| 4 | All files | list | warm | 77,359 | 158.3 |
| 5 | Monsters | list | cold | 438 | 69.4 |

The warm search row is slower than the cold row; both include the 150 ms debounce and worker
task scheduling, so a single pair cannot separate debounce from search cost.

## 4. What the baseline does not cover, and the hook points still needed

No window was opened or left on Jay's desktop. The probe runs the real view model only. These
actions need the window or view layer and have no timing hook in the app today. For each one,
the shell (Agent 3) must call a recorder at the named point.

Recorder to add (one shared sink):

- File `src/DqixAvalonia/Services/UiPerformance.cs` (new):
  `public static class UiPerformance` with
  `public static void Record(string page, string pageId, string surface, string? fileType, string? fileExtension, string action, double elapsedMs, bool cold, int itemCount, string? outcome, string? detail)`.
  It writes one schema row as JSON lines to the path in `DQIX_AVALONIA_PERF_DIAGNOSTICS` (or a
  new `--perf <path>` option parsed in
  `src/DqixAvalonia/Models/AppLaunchOptions.cs` `public static AppLaunchOptions Parse(IReadOnlyList<string> args)`).
  It fills `timestampUtc`, `runId`, `appVersion` (entry assembly informational version) and
  `commit`.

Existing hook already used by this baseline:

- `src/DqixAvalonia/Services/PreparedWorkspaceCatalogService.cs`:
  `public async Task<CatalogSnapshot> LoadAsync(CancellationToken cancellationToken)` fills
  `CatalogSnapshot.TimingsMs` (`textures`, `semantic`, `inventory`, `fonts`, `links`, `total`).
  `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs` `private void WriteDiagnostics()` writes
  them to the `--diag` JSON as `TimingsMs`.

Hook points needed for the actions this baseline cannot see:

1. App open to first visible frame:
   `src/DqixAvalonia/Views/MainWindow.axaml.cs`
   `private async void OnOpened(object? sender, EventArgs e)` (line 79) and
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `public async Task InitializeAsync()` (line 637).
   Record `page="App", pageId="app", surface="page", fileType="all", action="open"` with
   `cold=true` on the first call of a process.
2. Page list (real app, when a user clicks a nav item):
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `private async Task NavigateToCategoryCoreAsync(string categoryId, string? targetId, string searchText, string filterText, bool favoritesOnly, string sortKey, bool pushHistory, bool initial)` (line 953).
   Record `action="list"` from method entry to after `BrowserItems` is assigned.
3. Search list:
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `private async Task ExecuteSearchCoreAsync(string query, string? targetId, string filter, bool favoritesOnly, string sortKey, bool pushHistory, bool setBusy, bool initial)` (line 1067).
   Record `page="Search", pageId="search", action="list"`; also time
   `private async void QueueGlobalSearch(string text)` (line 1189) to capture the debounce end to end.
4. Item select:
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `private async Task SelectAssetCoreAsync(AssetItemViewModel? asset, bool addRecent, bool awaitPreview, bool pushHistory)` (line 1410).
   Record `action="select"` from entry to after `UpdateTabs(record)`; take `fileType` and
   `fileExtension` from `record.Type` and `record.Extension`.
5. Preview:
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `private async Task LoadPreviewAsync(AssetItemViewModel? asset)` (line 1516).
   Record `action="preview"` from entry to the final `PreviewState`.
6. Tab open:
   `src/DqixAvalonia/ViewModels/MainWindowViewModel.cs`
   `private void SelectTab(TabViewModel tab)` (line 1677).
   Record `surface="tab", page=tab.Label, pageId="tab:" + tab.Kind.ToString().ToLowerInvariant(), action="open"`
   around `BuildTabSections()`; `itemCount` is `TabSections` rows plus related rows.
7. First frame, model viewport (Monsters and Models):
   `src/DqixAvalonia/Views/MonsterWorkflowNativeHost.cs`
   `private void SelectVerifiedBodyModel()` (line 350) and `private void SelectCatalogModel()` (line 326)
   start the request; `private void OnFrameRendered(DqixModelFrame frame, string backend, string reason)` (line 654)
   emits `FlowDiagnostic("monster-frame-result", ...)`. Record
   `surface="viewport", fileType="model", action="first frame"` there, `cold=true` for the first
   frame of a context. Clip changes: `private void PlaySelectedClip()` (line 553) and
   `private void PlayPickedClip()` (line 547) for `action="select"` on animations.
8. First frame, map viewport:
   `src/DqixAvalonia/Views/MapSceneAvaloniaView.cs`
   `public async Task SelectAreaAsync(string area)` (line 88) start;
   `private void RenderCurrentFrame(int width, int height)` (line 296) emits
   `FlowDiagnostic("map-frame-presented", ...)` (line 342). Record
   `page="Maps", pageId="maps", surface="viewport", fileType="map", action="first frame"`.
9. Export:
   `src/DqixAvalonia/Views/MainWindow.axaml.cs`
   `private void ExportSelectedModelGlb()` (line 722), around `_modelBrowser.ExportGlb(...)`, and
   `private void OnExportClick(object? sender, RoutedEventArgs e)` (line 692). Record
   `action="export"` with `fileType="model"` or the exported type.
10. Thumbnail paint of realized list rows:
    `src/DqixAvalonia/ViewModels/AssetItemViewModel.cs`
    `public async Task RequestThumbnailAsync(CancellationToken cancellationToken)`.
    Record `surface="item", action="preview"` for the rows the list actually realizes.

## 5. Regression use

Rerun the harness on a new head with a new `-Label` and `-ReleaseCommit`. Compare rows on the
same key `(pageId, surface, fileType, action, temperature)` and report the millisecond delta.
Do not compare rows with different `itemCount` or a different `workspace`. Small pages have
fixed dispatch noise near 15 ms, so treat differences below about 15 ms on single rows as noise
until repeated runs show the same change.

## 6. Verification and remaining work

- Probe builds and runs on the prepared workspace; harness wrote JSON and CSV to `J:`.
- No window was opened. First frame, export, and realized-row thumbnail paint are not measured.
- Needed from the shell owner: add the `UiPerformance` recorder and the hook calls in section 4.
  After that, rerun this harness plus a windowed run for first frame and export, and compare.
