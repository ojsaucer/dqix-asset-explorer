# Synthetic thumbnail shutdown reproduction — 2026-10-21

## Outcome

**FAIL: expected shutdown lifecycle is not satisfied in the current helpers.**
Dynamic, no-ROM evidence confirms that `DqixThumbnailStore.Dispose()` returns
while an active factory is still running. Disposing a real, empty
`DqixModelBrowser` leaves its actual list/current grid stores undisposed and its
thumbnail bitmap memory retained. No repair is implemented.

This strengthens the lifecycle mechanism inferred in
`cache-performance-closeout-review.md:68-81`; it does **not** prove that a
particular historical `pending-*` directory came from a particular worker.
No actual resource conversion, model-cache staging, forced process termination,
model measurements, preparation, or existing user/cache access was performed.

## Reproduction

From repository root, in a fresh Windows PowerShell process:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixThumbnailShutdownProbe.ps1
```

The standalone diagnostic compiles current production helpers using the synthetic
list/references in `Test-DqixModelAutoLoad.ps1:8-10,19-20`; it does not invoke that
test or its native-smoke branch. It compiles a C# gated factory so thread-pool
execution does not depend on a PowerShell runspace. It creates an empty library,
uses the browser's real grid-creation path, and submits synthetic factories
directly to its real stores. No production thumbnail factory is invoked.

Completed run's task-owned directory:

`C:\Users\johnn\AppData\Local\Temp\opencode\thumbnail-shutdown-probe-bc15c877043a44458c2a46a2d24d853d`

Observed JSON fields (command deliberately exited **1**):

| Observation | Result |
| --- | --- |
| `ClearQueuedLeavesFactoryRunning` | true |
| `DisposeReturnedBeforeRelease` | true |
| `FactoryRunningAfterDisposeReturned` | true |
| `PendingFalseDespiteActiveFactory` | true |
| `SyntheticWriteAfterDispose` | true |
| `ClearedQueuedFactoryRan` | 0 |
| `BrowserActiveWorkersWithTwoThumbnailFactories` | 0 |
| `BrowserIsDisposed` | true |
| `ListStoreDisposedByBrowser` | false |
| `GridStoreDisposedByBrowser` | false |
| `BrowserFactoriesStillRunning` | 2 |
| `ThumbnailMemoryRetainedAfterBrowserDispose` | true |
| `BrowserFactoriesWroteAfterBrowserDispose` | true |
| `CleanupDrainedAllPumpsWithoutFactoryTimeout` | true |

Factories signal entry and block on task-owned events. Standalone disposal runs
on a dedicated thread with a 1-second join bound. Only **after** observing disposal
return while the factory is running does the probe release that factory, which
writes a tiny marker and returns a synthetic bitmap. Browser factories likewise
remain gated until after browser disposal observations. Thus post-disposal writes
are ordered by events, not inferred from timestamps or elapsed-time races.

Factory entry waits are bounded at 3 seconds, factory gates self-release by timeout
at 8 seconds, and pump drain polling is bounded at 10 seconds per store. Cleanup
always releases gates, explicitly disposes stores, waits for their private pump
state to become idle, and clears browser thumbnail memory. Reflection accesses
private state under the store gate for drain polling; this is diagnostic-only,
not an application drain API. All pumps reached idle; no factory timed out or
lingering worker was observed. Generated DLL/markers remain only in fresh task-owned
directories; nothing was deleted.

Two earlier fixture-setup attempts failed (PowerShell method-to-delegate conversion,
then missing startup-bound helper hashes). Both reported successful cleanup; they
are not lifecycle test passes. The script now constructs delegates in C# and binds
current helper hashes as the existing synthetic test does.

## Concrete source evidence

- `DqixTextureViewer.cs:719,753-765`: factory signature is `Func<Bitmap>`, with
  one thread-pool pump and no cancellation-token argument.
- `DqixTextureViewer.cs:769-778`: `ClearQueued` drops only unstarted work.
- `DqixTextureViewer.cs:780-804`: factory invocation occurs outside the gate;
  cancellation exceptions can be caught, but the store supplies no cancellation.
  `active` becomes zero only on pump exit at line 787.
- `DqixTextureViewer.cs:822-829`: disposal clears queues/ready/pending and sets
  `disposed`; it neither cancels the running factory nor waits for pump exit.
  Consequently neither `QueuedCount == 0` nor `IsPending == false` proves idle.
  Reflection over declared public methods also found no cancel/drain endpoint.
- `DqixModelPreview.cs:311-312,674-678`: list/grid store ownership and subscriptions.
  Replacing a grid disposes the old store, but that still has the shared store's
  non-draining semantics.
- `DqixModelPreview.cs:424-430,1865-1879`: browser disposal cancels interactive
  preview/index work and disposes controls/timers, not `listThumbs`, current
  `gridThumbs`, or `thumbCache` memory. Control disposal does not dispose these
  separately owned cache objects, as reproduced.
- `DqixModelPreview.cs:144,461-471,901-939`: `ActiveWorkers` tracks index/preview
  workers, not store factories; reproduced as zero with two gated factories.
- `DqixModelPreview.cs:788-789,802-804`: thumbnail validation/load uses
  `CancellationToken.None`; generation/disposed checks surround the load but
  cannot interrupt it midway.
- `DqixBrowserAdapter.cs:207,239-245`: model thumbnail cache is not `IDisposable`;
  it has explicit `ClearMemory()`, not called by browser disposal.
- `DqixModelResources.cs:1540-1556,2041-2044`: thumbnail loads enter the shared
  resource path with GUID pending staging and finally-based pending cleanup.
  The probe deliberately does not enter this path. A process exit before the
  factory finally remains a supported risk, not a newly reproduced orphan.

## Minimum safe lifecycle fix design (not implemented)

1. Add a store-owned shutdown cancellation source and a token-aware factory path;
   thread that token through model hashes, `LoadThumbnail`, staging/conversion,
   and rendering checks. Existing unrelated callers can retain a compatibility
   overload. Catching `OperationCanceledException` alone is not cancellation.
2. Expose reliable pump completion/drain, including exceptional exit. Reject new
   work once shutdown starts, clear queued work, cancel active work, and signal
   completion only after factory cleanup and result disposal. Never hold the
   store gate while waiting or invoking cancellation callbacks.
3. Browser shutdown must stop scheduling, detach store events, cancel **both**
   stores, and await both pumps before clearing shared thumbnail bitmap memory.
   Also account for previously replaced grid stores until they have drained.
   Do not clear shared resources while their factories can still use them.
4. Use an explicit asynchronous close/quiescence boundary rather than an
   unbounded UI-thread `Dispose` wait. Pump completion must not require a UI
   callback. A bounded close timeout must be reported as incomplete shutdown,
   not successful quiescence. Only then dispose controls/resources and permit
   the worker's final cache snapshot/process exit.
5. Include thumbnails in the quiescence contract (or report their count
   separately). `ActiveWorkers == 0` is demonstrably insufficient today.
   Follow-up regression should gate actual synthetic staging and verify its
   finally cleanup on cancellation; crash/forced-exit orphan policy remains a
   separate live-writer-safe concern, not permission to delete existing caches.

Only `Test-DqixThumbnailShutdownProbe.ps1` and this report were added. Existing
modified/untracked work was left untouched. This is lifecycle evidence, not
performance, cache boundedness, candidate, or repair certification.
