# Thumbnail shutdown lifecycle fix — 2026-10-21

**Integration update:** current stable-source registered gate is **39/39 PASS**;
release safety **108 PASS**, public readiness **17/17 PASS**. The integrator replayed
the original independent P2 scenarios against a fresh current-source assembly:
**4/4 PASS**. See `thumbnail-shutdown-integration-closeout.md` for identities,
evidence, usage-limit disclosure and remaining non-native/non-release scope limits.
The correction-submission status below is retained as the author's historical handoff.

## Current disposition — P2 correction submitted for independent rereview

The independent review **REQUEST CHANGES** was valid. The initial 43 passing checks
did not establish safe painting of retained controls after a failed final shutdown.
Its deterministic probe (`%LOCALAPPDATA%\Temp\opencode\ir43\bitmap-probe.ps1`,
`bitmap-probe-final.log`) showed an idle model grid retaining a disposed bitmap and
an active shutdown store returning a new borrowed image that was freed later.
Those archived observations remain failures on the previously reviewed bytes; the
probe loads its old compiled DLL and has not been relabelled as current verification.

The narrow correction is implemented and the expanded regression now passes **63
checks**, with all six other targeted suites also exiting 0. This is a request for
independent rereview, **not acceptance** of the complete shutdown contract. The
39-script master already running on the previous bytes is old-source evidence; no
additional full master was launched for this correction.

### Exact correction files and lifetime contract

Only these four files changed in this correction:

- `DqixTextureViewer.cs`: `Get` now returns null once shutdown is requested, even
  while an active factory keeps the ready dictionary physically alive. Added a
  UI-thread-only `DqixTileGallery.DetachImages(Control)` traversal. The viewer calls
  it over its complete control tree **before** `ModelBrowser.BeginShutdown()` or
  any viewer-owned shared store can release images. This includes hidden galleries
  and galleries fed by a sibling list owner's store, not just gallery-owned stores.
- `DqixModelPreview.cs`: final `BeginShutdown()` detaches the model gallery's image
  references on the UI thread before `CancelPending()` and store shutdown. This
  covers standalone browser disposal/waits as well as the main-form path.
- `Test-DqixThumbnailShutdown.ps1`: added the independent model-grid reproduction,
  blocked-active-store acquisition check, retained message-pumping/completion
  cases, and shared hidden list/gallery topology cases. It calls the actual private
  gallery `Draw`, actual `OnPaint`/`TilePainted`, and shared list row painter without
  catching/suppressing painting exceptions.
- This report. The measurement harness, adapter, acceptance list, other tests,
  `DebugCleanRoom.ps1`, and all existing unrelated work were not edited in this
  correction. No dependencies, schemas, preparation, cache cleanup or commit.

The traversal only removes **borrowed references**; it does not dispose the tiles,
controls, or images. Stores retain their existing ownership/cleanup ordering: active
factories and cancellation callbacks must stop before ready images are released,
and the shared model bitmap cache/control resources remain retained on timeout.
Shutdown rejects subsequent `Get` acquisitions as well as new work. Repeated waits
are safe, and the existing reversible `BeginCloseDrain` / user Cancel path is not
made irreversible or changed to destroy drafts/leases.

Inspection covered the production shared paths: map `CreateTile` / `RefreshGrid` /
`DrawChoice` in `DqixTextureViewer.cs`, font `CreateTile` / `RefreshGrid` / `DrawEntry`
in `DqixFonts.cs`, and symbol `CreateTile` / `RefreshGrid` / `DrawEntry` in
`DqixSymbols.cs`. Their retained thumbnail references are gallery `item.Image`;
their list painters borrow only within the synchronous UI draw. All galleries are
descendants of the viewer, including those whose stores are owned by a different
list control. `Get == null` prevents refresh/paint callbacks from reattaching an
image after detachment. UI shutdown and UI drawing are serialized, not protected
by a dictionary lookup lock alone. The new traversal rejects a handle-associated
off-UI-thread call rather than synchronously invoking the UI.

`Get` remains a borrowed-while-open API, not a general-purpose cross-thread image
lease. Direct callers must coordinate references acquired **before** shutdown;
the production model/viewer boundaries now do that on their UI thread. No general
off-thread safety of the viewer/model APIs is claimed.

### Correction verification (current bytes)

Evidence root:
`C:\Users\johnn\AppData\Local\Temp\opencode\p2-9a92bf`

Each test ran in a fresh process, with both `TEMP` and `TMP` set to that compact
root, from repository root:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\<script>
```

| Script | Result | Exit | Log in evidence root |
| --- | --- | --- | --- |
| `Test-DqixThumbnailShutdown.ps1` | 63 PASS | 0 | `Test-DqixThumbnailShutdown.ps1.log` |
| `Test-DqixModelThumbnails.ps1` | 107 PASS | 0 | `Test-DqixModelThumbnails.ps1.log` |
| `Test-DqixModelAutoLoad.ps1` (no native smoke) | 55 PASS | 0 | `Test-DqixModelAutoLoad.ps1.log` |
| `Test-DqixViewerResearchSelection.ps1` | 60 PASS | 0 | `Test-DqixViewerResearchSelection.ps1.log` |
| `Test-DqixViewerShellBinding.ps1` | 65 PASS | 0 | `Test-DqixViewerShellBinding.ps1.log` |
| `Test-DqixResearchWindow.ps1` | New / dirty-editor Cancel / Discard close PASS | 0 | `Test-DqixResearchWindow.ps1.log` |
| `Test-DqixCandidatePerformanceContract.ps1` | 50 ROM-free checks PASS | 0 | `Test-DqixCandidatePerformanceContract.ps1.log` |

`results.json` retains every exact command/exit. `source-before.json` and
`source-after.json` have **zero differences** across execution. The current
synthetic assembly and helper hashes are under
`%LOCALAPPDATA%\Temp\opencode\ts-e80f409e`; the initial correction iteration also
passed 62 checks / exit 0 in `%LOCALAPPDATA%\Temp\opencode\p2-first.log` before
adding the explicit all-gallery `OnPaint` callback assertion. No fixture timeout
was masked; all synthetic gates were released/drained before their deadlines.

The original 43 lifecycle scenarios remain. The earlier retention assertion now
checks the **pre-shutdown** borrowed bitmap's C# `Width` and the private ready-map
count while the legacy factory is blocked, rather than using the now-forbidden
post-shutdown `Get`. Cleanup checks the ready-map count reaches zero, independently
of `Get` hiding shutdown images. This preserves the retention/cleanup assertion
instead of weakening it to accommodate the new API behavior.

New P2 cases establish:

- A real seeded model grid plus an unrelated blocked list factory returns false
  from a 30 ms final wait, remains undisposed, and has no retained tile image.
  The exact gallery `Draw` invoked by the independent probe succeeds. The retained
  form continues drawing safely while its worker completes and messages are pumped.
- An active store cannot return a new borrowed seed bitmap after request-only
  disposal, while its existing seed is physically retained until factory exit.
- Three hidden sibling list/gallery pairs exercise the shared map/font/symbol
  topology under a real viewer shutdown. Both immediate idle-store release and
  delayed active-store cleanup are covered. Actual gallery/list painting and
  `OnPaint`/`TilePainted` reacquisition attempts remain safe before and after drain.
  These topology fixtures use synthetic images, not pinned font/symbol packages or
  ROM data; they are not claims of real asset/native preview validation.
- The prior cancellation/drain, explicit deadline failure, repeated disposal,
  current/retired store accounting, research draft/lease retention, resumed work
  after Cancel, and measurement failure-retention cases continue passing.

Current changed-source SHA256 (also in the evidence JSON):

| File | SHA256 |
| --- | --- |
| `DqixTextureViewer.cs` | `6B756F68C02315018EC3FAB13359F02705F8E73C2EAAEB43EF8FD6E78FC099BA` |
| `DqixModelPreview.cs` | `6E1DC9DF476EF01C0F0F0D1C2C0990040EBBEDBA4F192685AA84FB4AD1356428` |
| `Test-DqixThumbnailShutdown.ps1` | `D8820422C0B0D7012514756F00618E1088DDFD833D1C0E3C9537A4B8E7DF4B40` |

Next step is independent rereview of these lifetime hooks and new probe cases.
Do not attribute an in-flight/finished master39 result on old bytes to this
correction. A new full gate, if desired after rereview, belongs to the integrator;
none was run here. No candidate/performance/human acceptance, total disk-cache
boundedness or crash/forced-exit orphan cleanup is claimed.

## Outcome and scope

Initial implementation, before the P2 review correction above: the ROM-free regression passed **43 checks**.
All seven targeted suites below passed in fresh Windows PowerShell 5.1 STA processes
with the existing .NET Framework references. No ROM/model-backed measurement,
preparation, clean-room operation, package/publication, existing-cache deletion,
dependency/schema change, commit, reset or discard was performed.

Initial `git status --short` / `git diff --stat` showed extensive existing work,
including research/path/recovery edits in `DqixTextureViewer.cs`, an already modified
acceptance runner, and untracked `DebugCleanRoom.ps1`. Those were preserved. Other
research/storage/source files were read-only; existing source-path and research
close logic was retained rather than replaced.

Exactly these assignment-owned files were changed:

1. `DqixTextureViewer.cs` — shared store lifecycle and viewer close/drain hooks only.
2. `DqixModelPreview.cs` — model thumbnail token propagation, store tracking,
   scheduling, quiescence and disposal.
3. `DqixBrowserAdapter.cs` — clone-under-cache-lock and duplicate bitmap ownership
   handling, necessary because list/current/retired grid workers share this cache.
4. `Measure-DqixCandidatePerformance.ps1` — final shutdown boundary, failed-deadline
   safety hold, final post-quiescence cache sampling; no budget/search changes.
5. `Test-DqixThumbnailShutdownProbe.ps1` — comments label it an archival pre-fix
   diagnostic, not post-fix acceptance. Its historical evidence is not relabelled.
6. `Test-DqixThumbnailShutdown.ps1` — new passing synthetic regression.
7. `Test-DqixModelThumbnails.ps1` — only two reflection argument lists updated for
   the required token parameter. These calls use rejected/stale synthetic contexts,
   not long-running production operations.
8. `Test-DqixWorkbenchAcceptance.ps1` — register the new regression only.
9. This report.

## API and shutdown contract

### Shared thumbnail store

- `RequestCancellable(string, Func<CancellationToken, Bitmap>)` supplies the store's
  shutdown token. Existing `Request(string, Func<Bitmap>)` remains compatible. A
  distinct method name avoids ambiguous existing parameterless anonymous delegates.
- `BeginShutdown()` rejects new requests, removes unstarted work, and requests
  cancellation on a separate pool work item, outside every store lock. Cancellation
  callback execution is itself counted until complete; a blocked callback cannot
  defeat a caller's bounded wait by running synchronously inside that wait.
- `WaitForShutdown(int millisecondsTimeout)` returns a truthful bounded result;
  `IsQuiescent` / `ActiveWorkers` cover the pump and outstanding cancellation.
  Completion follows factory cleanup, source/result disposal and shutdown bitmap
  release, including factory cancellation/exception paths. No UI callback needs to
  execute to complete drain; repaint notification remains `BeginInvoke` only.
- `Dispose()` is an idempotent shutdown **request**, not a certificate of drain.
  A legacy noncancellable factory can legitimately produce `false` from the bounded
  wait and remain observable until its own finally exits. Cached bitmaps are retained
  until that exit; the cancellation source is then disposed. The reusable drain
  signal remains associated with the store for repeated bounded waits.
- `PauseRequests()` / `ResumeRequests()` support reversible close preflight for
  legacy shared stores. Weak, control-tree-scoped `OwnedBy(Control)` registration
  lets a viewer include its shared list/grid stores without cancelling another form.

### Model browser and main form

- The model factory passes its token to source/native/texture hashing,
  `resources.LoadThumbnail`, and raster rendering, with checks around conversion,
  texture processing and render completion. The long model-thumbnail method no
  longer uses `CancellationToken.None`. Native interactive preview/export code and
  timing/bytes were not rewritten.
- Browser tracking includes list, current grid and retired grid pumps. An actual
  tile-size/layout replacement is tested while its old noncancellable grid factory
  is still running. Drained retired stores can be removed from tracking; running
  retired stores cannot disappear from `ActiveWorkers` / `IsQuiescent`.
- `BeginShutdown()` first prevents scheduling, detaches thumbnail events, and
  cancels stores and interactive work. `WaitForShutdown(int)` includes all tracked
  workers. Browser `Dispose()` allows a **250 ms** drain attempt; on timeout it
  throws an explicit incomplete-shutdown error without calling base disposal or
  clearing the shared bitmap cache. Retry after drain is supported.
- The main form uses a **25 ms WinForms timer / 5-second preflight deadline**, not
  an unbounded UI-thread close wait. Model thumbnail pumps are cancelled/retired;
  fresh idle stores preserve a usable browser if close is cancelled. Other shared
  legacy stores pause/drop queued requests and drain naturally. The viewer is
  temporarily disabled while preflight runs.
- Importantly, existing `researchPanel.TryCloseSession()` both asks Save/Discard/
  Cancel **and releases the project lease**. It is therefore called only after
  quiescence. Before that, no draft is cleared or lease released. On user Cancel,
  scheduling resumes and the still-open browser accepts new thumbnail work. On
  preflight timeout, the viewer is re-enabled with explicit `Shutdown incomplete`
  status, the same research session/draft/lock survives, and close can be retried.
- `ThumbnailWorkIsQuiescent` / `WaitForThumbnailShutdown(int)` include model
  workers plus viewer-owned shared stores. Viewer `Dispose()` drains before
  disposing section/control/bitmap resources, with the same honest bounded failure.

### Measurement worker

The success path captures the existing measured working-set interval unchanged,
then invokes `Wait-WorkerThumbnailShutdown`, disposes the viewer, and only then
reads final startup/application/model cache bytes and writes the successful sample.
There is no model-cache clear, performance-budget relaxation, search-semantic
change, new schema, or relabelling of prior observations.

The synchronous shutdown deadline is **10 seconds**. If exceeded, the helper
immediately persists **Fail / Shutdown incomplete**, retains resources, and enters
a responsive timer-driven safety message loop until actual quiescence. It then
throws the failure: eventual cleanup does not turn that sample into a pass. Cleanup
also runs this boundary on measurement exceptions. Thus an ordinary worker cannot
successfully sample or return/exit with live staging factories. The synthetic test
executes this actual helper against a real viewer-owned legacy factory, verifies
persisted failure, and proves the helper returns only after factory finally.

An indefinitely uncooperative factory may retain this failed worker asynchronously
until the existing parent process timeout forcibly terminates it. This is deliberate
safety retention, not an unbounded synchronous UI close wait or claimed graceful
shutdown. Forced exit/crash orphan handling remains separate and is not fixed here.

## Initial implementation verification and retained evidence (previous bytes)

Final targeted run directory:

`C:\Users\johnn\AppData\Local\Temp\opencode\tg-7adbb2`

Each command was, from repository root:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\<script>
```

| Script | Observed result | Exit | Log within that directory |
| --- | --- | --- | --- |
| `Test-DqixThumbnailShutdown.ps1` | 43 PASS | 0 | `Test-DqixThumbnailShutdown-final.ps1.log` |
| `Test-DqixModelThumbnails.ps1` | 107 PASS, grid/list/cache included | 0 | `Test-DqixModelThumbnails.ps1.log` |
| `Test-DqixModelAutoLoad.ps1` (without `-NativeSmoke`) | 55 PASS | 0 | `Test-DqixModelAutoLoad.ps1.log` |
| `Test-DqixViewerResearchSelection.ps1` | 60 PASS | 0 | `Test-DqixViewerResearchSelection.ps1.log` |
| `Test-DqixViewerShellBinding.ps1` | 65 PASS | 0 | `Test-DqixViewerShellBinding.ps1.log` |
| `Test-DqixResearchWindow.ps1` | actual New / dirty-editor Cancel / Discard close PASS | 0 | `Test-DqixResearchWindow.ps1.log` |
| `Test-DqixCandidatePerformanceContract.ps1` | 50 ROM-free helper checks PASS | 0 | `Test-DqixCandidatePerformanceContract.ps1.log` |

`results.json` records all seven exact commands/exits. `source-before.json` and
`source-after.json` have zero differences during that seven-suite run. A final
test-only strengthening checks `project.lock` retention on Cancel/timeout and its
removal on accepted close; the new regression was rerun, still 43 PASS / exit 0.
Its result/command is `final-regression-result.json`; final source identity is
`source-final.json`. Its synthetic DLL/staging/worker-failure evidence is retained
under `%LOCALAPPDATA%\Temp\opencode\ts-33485d33`. No fixture gate timed out.

The regression additionally proves queued factories never run after shutdown,
requests are rejected, repeated disposal is safe, cancellation callbacks can acquire
the store lock from another thread, no synchronous UI dispatch is needed, synthetic
pending metadata is removed in finally, successful shutdown has no later marker
write, bitmap memory is retained on timeout then cleared after exit, and both browser
and actual form deadlines are honest. The failed measurement-deadline warning is an
asserted failure-path test, not a timeout masked as a success.

### Failures and earlier runs are retained, not relabelled

All paths below are under `%LOCALAPPDATA%\Temp\opencode`:

- `ts-first.log`, exit 1: compile error, missing qualified `Stopwatch`; corrected.
- `ts-second.log`, exit 1: fixture library root overlapped its selection directory;
  corrected to sibling task-owned roots.
- `ts-third.log`, exit 1: fixture New button was on an inactive tab; corrected by
  selecting its real tab before clicking.
- `ts-fourth.log`, exit 1: fixture proposal lacked a selected synthetic asset;
  corrected with an explicit fixture selection/reference.
- `ts-fifth.log`, exit 0: initial 29-check regression.
- `tv-028e02\Test-DqixModelThumbnails.ps1.err.log`: existing reflection call had
  four arguments after the required token made five. This run failed; the parallel
  launcher did not retain reliable exit codes, so no exact exit is claimed there.
  Only the two argument lists were corrected. Other logs in that directory are
  preliminary evidence, not the authoritative exit-code record.
- `tx-317682\results.json`: all six existing targeted suites exit 0 after that fix.
- `ts-sixth.log`, exit 0: expanded 39-check regression.
- `tf-be7160\results.json`: all seven targeted suites exit 0, including the
  expanded 43-check regression; retained before final cancellation-source cleanup.
- `tg-7adbb2\diff-check.log`: `git diff --check`, exit 2, reports pre-existing
  CRLF/trailing-whitespace findings in unrelated prior path/preparation changes,
  including untouched path code in `DqixTextureViewer.cs`. No broad formatting was
  performed to hide/remove that existing work.

## Initial source identity (SHA256; superseded for the three corrected files above)

The full absolute paths/hashes are also retained in `source-final.json`.

| File | SHA256 |
| --- | --- |
| `DqixTextureViewer.cs` | `FCB3E4857B14FC06B17E0C7D88FF0D3CD63B7D624A28C3ECCAE4F9DAA70E4A2D` |
| `DqixModelPreview.cs` | `661102BBCED591A608E3FB14A0F2B4A395BB984399974F5E15384C0211151C53` |
| `DqixBrowserAdapter.cs` | `B380AFC1F0AE641105ED1DCDF6B50A39BDA159CC1383CD201B4EDCAA9F7B3A65` |
| `Measure-DqixCandidatePerformance.ps1` | `309BCD9173D7C99427F506522BE3D4CC58F3B7BFBA8CBFA0ACA4D8B5834FAF7D` |
| `Test-DqixThumbnailShutdown.ps1` | `5910ED2C757D343E9D81EAE949BC97B26291E3C068E4B33327C83FF45155E938` |
| `Test-DqixThumbnailShutdownProbe.ps1` | `C6263A35C96E5917E7B4CAA2368DB358E08702391D4FBDDF58EB90923AE6178E` |
| `Test-DqixModelThumbnails.ps1` | `D3F189B06524C0B254ABA6F7F0A76C42594652F1968E1D7934C512FED1D3F929` |
| `Test-DqixWorkbenchAcceptance.ps1` | `CC06B7F2A1ECF1356C08099585D213432F84AFCCE2DBDDA5448E3B9E19EDAD30` |

## Integration steps and limits

1. Review only the assignment-owned lifecycle hunks, preserving prior research/path
   changes, all other uncommitted files, and `DebugCleanRoom.ps1`.
2. Reconcile the acceptance-list count before announcing the next gate: although the
   registered historical baseline is **37/37**, this task's entry file already held
   **38 entries**. Adding exactly this one regression yields **39**, not 38. No
   prior registration was removed. The integrator should run the actual registered
   runner once at a compact TEMP/TMP root and report its real count/results; no full
   acceptance run was performed during this task.
3. The command for that integrator milestone is
   `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixWorkbenchAcceptance.ps1`.
   Keep stdout/stderr, exit, compact-root environment and source hashes together.
4. Existing development bundles predate this source and must not be described as
   containing the fix. Rebuild/reidentify only under separate integration authority.
5. No native model/ROM-backed performance, `Test-DqixModelPreview.ps1`, native-smoke,
   full candidate acceptance, human/visual/DPI review, crash/power-loss, or external
   drive verification was run. Cooperative cancellation is checked at pipeline
   boundaries; a noncooperative operation can still time out, explicitly retaining
   safety state. Ordinary open-browser quiescence is an instantaneous observation;
   durable final sampling requires first preventing scheduling via shutdown.

This work does **not** establish total disk-cache boundedness, reclaim historical
pending/crash orphans, certify a candidate, or provide human review. No age-based
or live-writer-unsafe reclamation was introduced.
