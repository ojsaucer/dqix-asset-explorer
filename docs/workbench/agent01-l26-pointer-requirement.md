# Agent 01: the activation pointer must be written on every completion path

From Agent 04, 2026-12-11. Owner decision: fix the write, never relax `CheckpointLocator`.

## The defect

`src/DqixDesktop/Preparation/PrepareService.cs:113`

```csharp
if (run.Complete) Activate(scope, data, identity, progress);
```

`Activate` (line 117) calls `PreparationTransaction.Activate` (line 125), which writes
`prepared-workspace.json` — the only record `CheckpointLocator` follows. So a build gets a pointer
only when the run that finished it reported `Complete` in that same process.

A build whose data is usable but whose pointer is absent is refused by the app with
`No prepared workspace was found`, exit 2. That is what happened on `v1-acceptance/ws4` and
`dqix-ws-nops2`: both hold a checkpoint and a `Complete: True` receipt, and neither holds a pointer.

## What Agent 01 must do

Write the pointer whenever the build's own receipt says complete, on all four paths:

1. **Normal finish** — the run completes in this process (the path that works today).
2. **Resumed run** — a run that continues an earlier build and finishes it in this process.
3. **Build was already complete** — a prepare that finds a finished build and does no stage work.
4. **Last stage skipped because its artifacts were verified** — a run whose final stage is skipped
   by the incremental rules but whose receipt is complete.

Also: **after an activation attempt fails and is retried**, the pointer must still be written when
the retry succeeds. A failed write must not leave the workspace without a pointer.

## Requirements on the write

- The pointer content stays exactly what `PreparationTransaction.Activate` writes today: schema 1,
  `Kind`, `RomSHA256`, `Build`, `DataWorkspace`, `Checkpoint`, `CheckpointSHA256`, `WrittenUtc`.
- Write it atomically, after the last stage record, as `Activate` already does.
- Do not write a pointer for a build whose receipt is not complete.
- Do not change `CheckpointLocator`. The check is right; the missing write is the defect.

## How to prove it

For each of the four paths: prepare into a new folder, confirm `prepared-workspace.json` exists in
the ROM scope, then run
`DQIXAssetExplorer.exe -SelfCheck -Workspace <folder>` and require exit 0 with every section
opening. A path that produces no pointer is not fixed.
