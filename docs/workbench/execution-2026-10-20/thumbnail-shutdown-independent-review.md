# Independent thumbnail shutdown review — 2026-10-21

**Historical review of the initial implementation.** The P2 finding below was valid
on those bytes. Its correction and independent integrator replay are recorded in
`thumbnail-shutdown-integration-closeout.md`. A requested second-agent rereview was
blocked by a usage limit; it must not be attributed to this review as a new sign-off.

## Recommendation

**Request changes before accepting the complete shutdown contract.** One confirmed **P2 / medium** bitmap-lifetime defect remains in final shutdown/failure retention. The fresh targeted regression passes **43/43**, but does not cover retained controls painting disposed thumbnails. This is not a claim that the drain/cancellation fix generally fails.

## Confirmed finding

### P2 — final shutdown frees borrowed images while their controls remain live

Locations:

- `DqixTextureViewer.cs:812–815`: `Get` returns a borrowed bitmap, including after shutdown was requested while a worker remains active.
- `DqixTextureViewer.cs:779,791,796–801,884–897`: shutdown releases ready images immediately for idle stores, or from the completing pump/cancellation work item for active stores.
- `DqixModelPreview.cs:114–121`: `BeginShutdown` detaches notifications but does not clear `modelGrid.Items[*].Image`. Compare `BeginCloseDrain` at lines 104–105, which does clear these references.
- `DqixTextureViewer.cs:1116–1123`: gallery painting reads bitmap dimensions and draws without lifetime protection.
- `Measure-DqixCandidatePerformance.ps1:149–163`: a failed deadline deliberately pumps messages with the viewer still alive; `Dispose` failure similarly retains live controls.

An idle grid store can release its ready images as soon as final shutdown begins, even while a different list/interactive worker prevents browser disposal. Its tile objects still reference those images. Repainting the retained grid then throws `System.ArgumentException: Parameter is not valid` from `System.Drawing.Image.get_Width`. For an active store, even a new `Get` after request-only `Dispose` can return an image that the worker subsequently disposes. The store gate protects dictionary lookup, not the borrowed image's subsequent use. Thus retaining the form/cache on timeout does not by itself retain safe paint resources.

**Deterministic ROM-free probe:** use a real `DqixModelBrowser`, enable grid layout, seed its grid store with a 2×2 bitmap, attach the borrowed image to a gallery tile (the same reference assignment used by production refresh), and hold a legacy factory in its list store. Call `WaitForShutdown(30)`, then invoke the gallery's actual private `Draw` method with an ordinary bitmap graphics target. Observed:

```text
WaitForShutdown=False; IsDisposed=False; tile.Image retained=True
System.ArgumentException: Parameter is not valid.
   at System.Drawing.Image.get_Width()
   at DqixTileGallery.Draw(...)
```

A second probe seeds a store, holds an active legacy factory, calls `Dispose`, obtains `Get("seed")`, releases the factory, and waits successfully for drain. A direct C# bitmap-width read on the borrowed image then fails with the same exception. This establishes the worker-cleanup lifetime change without relying on paint timing.

**Required correction direction:** detach all borrowed control image references on the owning UI thread before final shutdown can release their stores, and prevent subsequent paints from obtaining shutdown-store borrowed images; alternatively provide a properly owned snapshot/lease whose lifetime covers painting. Cover both immediate idle-store release and active-store completion after a failed deadline. Merely locking `Get`, or retaining only the separate model memory cache, does not close this gap. No production fix was made during this review.

## Verification and other reviewed boundaries

- Fresh command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixThumbnailShutdown.ps1`; **exit 0, 43 PASS**. Parent process set both `TEMP` and `TMP` to `C:\Users\johnn\AppData\Local\Temp\opencode\ir43`.
- Regression log: `C:\Users\johnn\AppData\Local\Temp\opencode\ir43\regression.log`.
- Fresh compiled synthetic assembly and source hashes: `C:\Users\johnn\AppData\Local\Temp\opencode\ts-d4287e27\`.
- Independent probe: `C:\Users\johnn\AppData\Local\Temp\opencode\ir43\bitmap-probe.ps1`; final output `bitmap-probe-final.log`; **exit 0** with both expected failures observed. Initialization iterations required supplying normal workspace/cache/helper-hash options; these were fixture corrections, not production changes.
- Reviewed file hashes for the five implementation/regression files match the implementation report's source-identity table.

No additional concrete defect found in these reviewed boundaries:

- Store enqueue/exit handoff remains under `gate`; the pump's finally either transfers its active slot to a replacement pump or completes cleanup before signaling drain. Queued work is removed on shutdown. Outstanding cancellation callback execution remains counted, including when the factory exits first. Cancellation callbacks execute outside `gate`.
- Model worker accounting includes list/current/retired stores and cancellation work. Retired running stores are not pruned; the existing regression exercises real grid replacement. Interactive worker decrements follow source cleanup; final shutdown invalidates queued UI results through `CancelPending`'s generation change. Completion does not require synchronous UI dispatch.
- Actual production store owners are the retained list/gallery controls under their browsers. Replaced grid stores retain the same gallery owner; changing list/grid visibility does not detach that control. The weak registration traversal includes `root == owner` and does not cancel another form's tree. No actual retired-control detachment path defeating registration was identified in the reviewed code.
- Viewer/model wait APIs touch controls and are used from the STA/UI thread by the reviewed closing/disposal and measurement paths. Store-level waits do not require UI pumping. This does not establish general off-thread safety of the viewer/model APIs.
- Reversible form close pauses legacy stores rather than disposing their images, replaces model stores after clearing tile references, and defers `TryCloseSession` until quiescence. The fresh regression verifies user Cancel/timeout retain the draft and `project.lock`, resumed requests work, and accepted close releases the lease. The confirmed finding concerns **final** shutdown, not that reversible path.
- `CopyMemory` clones under the eviction/clear gate; duplicate `PutMemory` disposes the incoming duplicate rather than replacing an image another worker might be copying. Disk-hit code clones before transferring ownership. No remaining production thumbnail use of borrowed `GetMemory` was found in the reviewed path.
- Successful measurement cache sampling follows shutdown and viewer disposal. Deadline failure is persisted and remains a failure after eventual drain. The retention/message-loop design itself is explicit; the finding above makes its retained grid unsafe to repaint, not falsely quiescent.

## Limits

Only this report was written in the repository; probes/evidence are task-owned TEMP files. No production/test edits, full gate, subagents, commit, preparation, ROM/cache-data access, or package operation was performed. The master acceptance run was not duplicated or treated as completed here. No ROM-backed/native cancellation timing, human visual/DPI review, crash/forced-exit behavior, or indefinite noncooperative factory was tested. The synthetic probe establishes a real paint exception, not an observed application crash or research-data loss.
