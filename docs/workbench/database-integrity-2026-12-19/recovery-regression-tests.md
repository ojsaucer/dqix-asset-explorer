# Recovery regression tests (2026-12-19)

## Base and new test

- Original base commit: `ae68e88419366ae45f12beba0aedfd0b84049fa0`. Rebase base: `fe7589dc053b8e5af7705a96be97c463a84ae4`, which contains Master's `03359b9` merge of `work/repro-defect-fixes`.
- Rebased commits: `a3a72ce` (suite, registry entry, report files) and `c4294d2` (approved D1/D2 fixes, updated regression checks, refreshed logs, at the rebased head).
- New suite: `tests/v1-01/Test-DqixDatabaseRecovery.ps1` (synthetic, ROM-free, no full preparation, temp folder under `%TEMP%`).
- Registered in `tests/registry.json` as `tests/v1-01/Test-DqixDatabaseRecovery.ps1`, `Area: workspace`, `Classification: rom-free`, `Gate: false`. Registry check at the rebased head passes (3167 / 3167 checks, 278 scripts, 145 gate suites).
- Result after fixes: PASS, exit 0, 87 / 87 checks (`logs/Test-DqixDatabaseRecovery.log`).
- Default `-App` looks for the win-x64 Release DLL first, then the non-RID Release DLL; `-Dotnet` defaults to `%LOCALAPPDATA%\dotnet10\dotnet.exe`. The suite prints SKIP only if no built DLL exists.

## Approved fixes and regression checks

### D1 — corrupt or incomplete stage receipt

- Fix: `PrepareService.RunStage` catches receipt read/parse errors and incomplete receipts, logs the redo, and reruns the stage through the normal transaction. A clean receipt is written after the new output is complete. A stale receipt for another stage or ROM still refuses.
- Fix: `BuildActivation` treats a run, identity, or stage record that cannot be parsed as a JSON object as `damaged`, so discovery never accepts it as usable or as repairable `stale`.
- Regression checks that failed before the fix (pre-fix exit 11 probe in `logs/probe-corrupt-receipt.log`) and pass after: corrupt JSON receipt, truncated receipt, and `{}` receipt are each detected and redone to clean output with an executed receipt and no transaction residue.
- Fail-closed checks kept and passing: a build with a missing or corrupt stage receipt, corrupt checkpoint, missing manifest, or `INCOMPLETE.txt` is not accepted and is not rewritten. A corrupt stage receipt is now refused as `damaged`, not `stale`.

### D2 — schema-2 pointer hash after move and repair

- Fix: `WorkspaceRepair.Repair` updates `CheckpointSHA256` in the schema-2 `prepared-workspace.json` when that pointer names the repaired checkpoint. It uses an atomic write, preserves other fields, and does not create or redirect a pointer or touch a pointer for another build.
- Regression check that failed before the fix and passes after: after migration, move to a path with spaces, and `-Repair`, the pointer hash matches the repaired checkpoint hash, the checkpoint names the new build, and a second repair reports `Repair state: current` with `Repair action: none` and no further writes.
- Fail-closed checks kept and passing: incomplete fresh builds and builds with missing or damaged records are refused without writes.

## Task mapping

| Task | What was tested | Result | Evidence |
| --- | --- | --- | --- |
| 1. Re-run schema migration tests on current integration head | Research store migration 1 -> 2; prepared DB migration 1 -> 2; real ws-a2 read-only + scratch copy; incompatible schema, interrupted migration journal recovery, tamper refusal, repeat no-op. | PASS: 151 / 151, 51 / 51 (1 skip), 60 / 60. | `logs/Test-DqixSchemaMigration.log`, `logs/Test-DqixDatabaseSchemaVersioning.log`, `logs/Test-DqixDatabaseSchemaVersioning-wsa2.log`, `migration-results.csv` |
| 2. Interrupted preparation at multiple stages | New suite: staged stage `2d` recovery branches `kept-committed`, `kept-previous-in-place`, `dropped-unfinished`; direct stage `recovery` branch `restored-previous`; ambiguous recovery, escaping journal path, and unsupported journal kind refused with bytes and journal kept; orphan `.partial` and `.staging-*` cleanup with no journal. Existing transaction/recovery suites cover crash/cancel branches on fixtures. | PASS: 87 / 87 in new suite; 24 / 24 (`PreparationTransaction`), 22 / 22 (`PreparationRecovery`), 18 / 18 assertions (`StageTransaction`, 120 inputs). | `logs/Test-DqixDatabaseRecovery.log`, `logs/Test-DqixPreparationTransaction.log`, `logs/Test-DqixPreparationRecovery.log`, `logs/Test-DqixStageTransaction.log` |
| 3. Interrupted DB writes and transaction recovery | Durable JSON atomic writes; migration journal recovery; transaction path budget; stage transactions keep previous output and receipt. | PASS: 177 / 177 (`DurableJson`), 5 / 5 (`TransactionPathBudget`), migration checks in M2/M3. | `logs/Test-DqixDurableJson.log`, `logs/Test-DqixTransactionPathBudget.log`, `logs/Test-DqixDatabaseSchemaVersioning-wsa2.log` |
| 4. Corrupted or incomplete cache entries | New suite: tampered stage output with a valid receipt; missing receipt; corrupt JSON receipt; truncated receipt; `{}` receipt. Each is detected and redone to clean output with `Mode=executed` and no transaction residue (D1 fixed). | PASS: 87 / 87. | `logs/Test-DqixDatabaseRecovery.log`, `logs/probe-corrupt-receipt.log` |
| 5. Missing stage receipts and manifests | New suite: missing stage receipt, corrupt stage receipt (damaged, never stale), corrupt checkpoint, missing manifest, and `INCOMPLETE.txt` on a synthetic prepared build. `-Repair` refuses or reports not-current, changes no byte, and names the problem; restoring the files returns to current. | PASS: 87 / 87. | `logs/Test-DqixDatabaseRecovery.log`, `logs/Test-DqixPreparationRepair.log` |
| 6. Recovery after moving or reopening a workspace | New suite: migrate fixture to schema 2, move root to a path with spaces, `-Repair -Workspace`; checkpoint paths updated; pointer `CheckpointSHA256` updated (D2 fixed); second repair is current/no-op; migration still reports none. Existing relocation/resource suites pass. | PASS: 87 / 87, including pointer hash match after repair. | `logs/Test-DqixDatabaseRecovery.log`, `logs/probe-move-pointer.log`, `logs/Test-DqixRelocationSimulation.log`, `logs/Test-DqixResourcePackages.log` |
| 7. Recovery never silently accepts incomplete resource data | New suite: pointer to a build with `INCOMPLETE.txt` is never reported current and is not modified; incomplete/corrupt build records are refused as damaged or invalid and never become usable or stale. Existing generation/contracts/repair suites pass. | PASS: 87 / 87; 28 / 28 (`PreparationRepair`), 35 / 35 (`PreparationContracts`). | `logs/Test-DqixDatabaseRecovery.log`, `logs/Test-DqixPreparationRepair.log`, `logs/Test-DqixPreparationContracts.log` |
| 8. Full-rebuild fallback stays functional | New suite on synthetic fixtures: `-ActivationProbe` activates generation A, refuses B without a checkpoint while leaving the pointer byte-identical, activates B after its checkpoint appears, and keeps A's checkpoint and manifests unchanged. Existing generation suite passes. Real-ROM full rebuild held. | PASS: 87 / 87 (new suite), 10 / 10 (`PreparationGeneration`). | `logs/Test-DqixDatabaseRecovery.log`, `logs/Test-DqixPreparationGeneration.log` |

## Additional regression coverage run

- Incremental preparation identity/invalidation/reuse: 631 / 631 (`Test-DqixPreparationIncremental.log`).
- Preparation cache: 29 / 29 (`Test-DqixPreparationCache.log`).
- Preparation cleanup and path guard: 71 / 71 (`Test-DqixPreparationCleanup.log`), 18 / 18 (`Test-DqixPreparationPathGuard.log`).
- Preparation lock and concurrent lock checks: 9 / 9 (`Test-DqixPreparationLock.log`), 25 / 25 (`Test-DqixLockConcurrency.log`).
- Resource packages, incremental resources, access: 17 / 17, 161 / 161, 127 / 127 (`Test-DqixResourcePackages.log`, `Test-DqixResourceIncremental.log`, `Test-DqixResourceAccess.log`).
- Portable project storage: 209 / 209 (`Test-DqixPortableProject.log`).
- ROM-free gate at rebased `c4294d2`: PASS, exit 0, 145 / 145 suites (136 ran, 9 skipped with exit 0; 12 suites report 14 skipped checks; 0 failures; 499644 ms), `logs/Test-DqixPublicReadiness.log`.

## Gaps and not-run items

- `Test-DqixCheckpointStage.ps1`: FAILED because the needed `DQIX_DATA` junction was refused by the product path guard; requires a real prepared build copy, not run while Master uses the PC (`Test-DqixCheckpointStage.log`).
- `Test-DqixPreparedResourceIntegration.ps1`: not run; needs `-RomRoot` and real resources/UI.
- Retired: `Test-DqixWorkspaceRelocation.ps1`, `Test-DqixPortableMapRelocation.ps1`.
- Real-ROM interrupt/recovery/rebuild tasks are held until Jay says the PC is free.
