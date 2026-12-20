# Database integrity, migrations, and recovery tests (2026-12-19)

## Scope and base

- Original base commit: `ae68e88419366ae45f12beba0aedfd0b84049fa0` (`release/v1.0-integration` local, `origin`, and `gitlab-dqix` at first fetch).
- Rebase base: `fe7589dc053b8e5af7705a96be97c463a84ae4` (`release/v1.0-integration`, both remotes), which contains Master's `03359b9` merge of `work/repro-defect-fixes`. The branch was rebased onto it; Master's area manifest and generation-log changes stay as canonical wrote them. This branch carries only the D1/D2 source fixes, tests, and evidence.
- Work branch: `work/a3-database-integrity` in worktree `.worktrees/a3-db-integrity`.
- Rebased commits: `a3a72ce` (tests and report only) and `c4294d2` (approved fixes for D1 and D2 plus regression checks).
- Build: `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` and `-c Release` (non-RID) completed with 0 errors and 12 warnings each (`logs/build-win-x64.log`, `logs/build-nonrid.log`).
- No ROM, no full ROM preparation, and no write to the real prepared workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2` were used. The real workspace was only read and copied to scratch via the schema-versioning suite.
- All logs are in `docs/workbench/database-integrity-2026-12-19/logs/`.

## Fixes approved by Jay and applied

### D1 fix — corrupt or incomplete stage receipt is a cache miss, not a crash

- `PrepareService.RunStage` now reads `stage-<name>.json` inside a guard. An unreadable, malformed, truncated, oversized, or incomplete receipt is logged as `Stage record cannot be read` or `Stage record is incomplete`, and the stage is redone. A clean receipt replaces it only after the new output is complete, in the existing stage transaction.
- A readable receipt for another stage or ROM still throws `Stale stage receipt`; that guard was not weakened.
- `BuildActivation` now returns `damaged` (not `stale`) when a run record, identity record, or stage receipt cannot be parsed as a JSON object. A corrupt receipt can no longer let discovery accept a finished build as usable. Repairable `stale` remains only for a readable record whose stage key moved under older code.
- No schema change was needed.
- Regression checks in `Test-DqixDatabaseRecovery.ps1`: corrupt JSON, truncated JSON, and `{}` receipts on a stage are detected and redone to clean output with an executed receipt and no transaction residue. The fail-closed checks stay: a build with a missing or corrupt stage receipt, corrupt checkpoint, missing manifest, or `INCOMPLETE.txt` is not accepted and is not rewritten. Before the fix, the corrupt and truncated cases exited 11; the pre-fix probe is retained at `logs/probe-corrupt-receipt.log`.

### D2 fix — repair updates the schema-2 `CheckpointSHA256` pointer

- `WorkspaceRepair.Repair` now calls `UpdatePointer` after rewriting the checkpoint. If a schema-2 `prepared-workspace.json` in the build's ROM scope names the repaired checkpoint, its `CheckpointSHA256` is rewritten atomically with the new checkpoint hash. Other pointer fields are preserved.
- A pointer that is absent, malformed, of another schema, outside its scope, or names a different checkpoint is left untouched. No pointer is created or redirected, and no schema change was needed.
- Regression check in `Test-DqixDatabaseRecovery.ps1`: after migration to schema 2, move to a path with spaces, and `-Repair`, the pointer hash matches the repaired checkpoint, the checkpoint names the new build, and a second repair reports `Repair state: current` with `Repair action: none` and no further writes. Before the fix, the pointer hash stayed stale (`logs/probe-move-pointer.log`).

## ROM-free suites run (counts are passed checks / checks in that run)

| Suite | Result | Checks | Log |
| --- | --- | --- | --- |
| `Test-DqixSchemaMigration.ps1` | PASS, exit 0 | 151 / 151 | `Test-DqixSchemaMigration.log` |
| `Test-DqixDatabaseSchemaVersioning.ps1` (default, ws-a2 skipped) | PASS, exit 0 | 51 / 51 (1 SKIP: ws-a2 root absent) | `Test-DqixDatabaseSchemaVersioning.log` |
| `Test-DqixDatabaseSchemaVersioning.ps1 -WsA2Root <real ws-a2>` | PASS, exit 0 | 60 / 60 | `Test-DqixDatabaseSchemaVersioning-wsa2.log` |
| `Test-DqixPreparationIncremental.ps1` | PASS, exit 0 | 631 / 631 | `Test-DqixPreparationIncremental.log` |
| `Test-DqixPreparationCache.ps1` | PASS, exit 0 | 29 / 29 | `Test-DqixPreparationCache.log` |
| `Test-DqixPreparationCleanup.ps1` | PASS, exit 0 | 71 / 71 | `Test-DqixPreparationCleanup.log` |
| `Test-DqixPreparationContracts.ps1` | PASS, exit 0 | 35 / 35 | `Test-DqixPreparationContracts.log` |
| `Test-DqixPreparationRecovery.ps1` | PASS, exit 0 | 22 / 22 | `Test-DqixPreparationRecovery.log` |
| `Test-DqixDurableJson.ps1` | PASS, exit 0 | 177 / 177 | `Test-DqixDurableJson.log` |
| `Test-DqixTransactionPathBudget.ps1` | PASS, exit 0 | 5 / 5 | `Test-DqixTransactionPathBudget.log` |
| `Test-DqixLockConcurrency.ps1` | PASS, exit 0 | 25 / 25 | `Test-DqixLockConcurrency.log` |
| `Test-DqixRelocationSimulation.ps1` | PASS, exit 0 | 26 / 26 | `Test-DqixRelocationSimulation.log` |
| `Test-DqixResourcePackages.ps1` | PASS, exit 0 | 17 / 17 | `Test-DqixResourcePackages.log` |
| `Test-DqixResourceIncremental.ps1` | PASS, exit 0 | 161 / 161 | `Test-DqixResourceIncremental.log` |
| `Test-DqixResourceAccess.ps1` | PASS, exit 0 | 127 / 127 | `Test-DqixResourceAccess.log` |
| `Test-DqixPortableProject.ps1` | PASS, exit 0 | 209 / 209 | `Test-DqixPortableProject.log` |
| `tests/v1-01/Test-DqixPreparationRepair.ps1` | PASS, exit 0 | 28 / 28 | `Test-DqixPreparationRepair.log` |
| `tests/v1-01/Test-DqixPreparationGeneration.ps1` | PASS, exit 0 | 10 / 10 | `Test-DqixPreparationGeneration.log` |
| `tests/v1-01/Test-DqixPreparationTransaction.ps1` | PASS, exit 0 | 24 / 24 | `Test-DqixPreparationTransaction.log` |
| `tests/v1-01/Test-DqixPreparationPathGuard.ps1` | PASS, exit 0 | 18 / 18 | `Test-DqixPreparationPathGuard.log` |
| `tests/v1-01/Test-DqixPreparationLock.ps1` | PASS, exit 0 | 9 / 9 | `Test-DqixPreparationLock.log` |
| `tests/Test-DqixStageTransaction.ps1` (temp junction to ws-a2, removed) | PASS, exit 0 | 18 assertions / 18 (120 inputs) | `Test-DqixStageTransaction.log` |
| `tests/v1-01/Test-DqixDatabaseRecovery.ps1` (new, after fixes) | PASS, exit 0 | 87 / 87 | `Test-DqixDatabaseRecovery.log` |
| `Test-DqixPublicReadiness.ps1` (ROM-free gate at rebased `c4294d2`) | PASS, exit 0 | 145 / 145 suites: 136 ran, 9 skipped with exit 0; 12 suites report 14 skipped checks; 0 failures; 499644 ms | `Test-DqixPublicReadiness.log` |
| `Test-DqixTestRegistry.ps1` (after new entry + suite, at rebased `c4294d2`) | PASS, exit 0 | 3167 / 3167 (278 scripts, 145 gate suites) | `Test-DqixTestRegistry.log` |

## Tests not run, failed runs, and retired suites

| Item | Status | Reason |
| --- | --- | --- |
| `Test-DqixCheckpointStage.ps1` | FAILED, not a product failure | It hardcodes `DQIX_DATA`; a temporary junction was refused by the product path guard (`The path goes through a link`). It needs a real prepared build copy (~640 MB `TEXTURE_LIBRARY` and more), not a junction. No full copy was made while Master uses the PC. Log: `Test-DqixCheckpointStage.log`. |
| `Test-DqixPreparedResourceIntegration.ps1` | Not run | Needs `-RomRoot`, real resources, and UI; not ROM-free. |
| `Test-DqixWorkspaceRelocation.ps1` | Retired | SKIP by design; replaced by the repair/portable checks above. |
| `Test-DqixPortableMapRelocation.ps1` | Retired | SKIP by design; replaced by the repair/portable checks above. |
| Real-ROM interrupted full preparation | Not run (held) | Only one full ROM preparation may run on Jay's PC; Master is using it. |
| Real-ROM recovery cooking on the real workspace | Not run (held) | Same hold rule. |

## Acceptance criteria mapping

| Criterion | Result | Evidence |
| --- | --- | --- |
| Existing prepared databases migrate safely | PASS for schema 1 -> 2 on synthetic fixtures, the research store, and a scratch copy of real ws-a2 metadata. Real-ROM full verification is held. | `Test-DqixSchemaMigration.log`, `Test-DqixDatabaseSchemaVersioning*.log`, `Test-DqixDatabaseRecovery.log` |
| Interrupted preparation can recover or cleanly restart | PASS for synthetic transactions at staged (`2d`) and direct (`recovery`) boundaries: `kept-committed`, `kept-previous-in-place`, `restored-previous`, `dropped-unfinished`, refusal without writes on ambiguity/escape/wrong kind, orphan marker cleanup. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationTransaction.log`, `Test-DqixPreparationRecovery.log` |
| Corrupt cache entries are detected and regenerated | PASS after the D1 fix: tampered output with a valid receipt, missing receipt, corrupt JSON receipt, truncated receipt, and `{}` receipt are detected and redone with clean output and a valid receipt. | `Test-DqixDatabaseRecovery.log`, `probe-corrupt-receipt.log` |
| Incomplete databases are never presented as successfully prepared | PASS for missing/corrupt stage receipt, corrupt checkpoint, missing manifest, `INCOMPLETE.txt`, and an incomplete fresh build pointed to by the activation pointer. `-Repair` and discovery refuse and write nothing; a corrupt receipt is `damaged`, never `stale` and never current. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationRepair.log` |
| Full rebuild remains available as a reliable fallback | PASS on synthetic fixtures: a fresh generation can be activated after its checkpoint exists, a failed activation leaves the pointer byte-identical, the older generation is kept, and an incomplete fresh build is refused. Real-ROM full rebuild is held. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationGeneration.log` |

## Defects found and status

### D1 — Corrupt or truncated stage receipt (FIXED in follow-up commit)

- Before fix: exit 11, unhandled `JsonReaderException` at `StageReceipt.Read` (`StageReceipt.cs:99`) from `PrepareService.RunStage` (`PrepareService.cs:230`); receipt left corrupt and stage not regenerated (`logs/probe-corrupt-receipt.log`).
- After fix: detected as a cache miss, stage redone, clean receipt written last, corrupt receipt never accepted by discovery. Regression checks: 87 / 87 in `Test-DqixDatabaseRecovery.ps1`.

### D2 — Stale schema-2 pointer hash after repair (FIXED in follow-up commit)

- Before fix: checkpoint repair rewrote the checkpoint but left `prepared-workspace.json` `CheckpointSHA256` stale; discovery rejected the pointer and fell back to the build scan (`logs/probe-move-pointer.log`).
- After fix: the pointer hash is updated atomically with the repaired checkpoint; the moved workspace reopens as current without scan fallback. Regression checks: 87 / 87 in `Test-DqixDatabaseRecovery.ps1`.

## Real-ROM work held until Jay says the PC is free

1. Interrupt a real full preparation at several stages and prove recovery or clean restart.
2. Recovery on the real prepared workspace (cooking a recovery).
3. Real full-ROM rebuild fallback and real-ROM checkpoint-stage test (`Test-DqixCheckpointStage.ps1` on a real build copy).
4. Real prepared-resource integration test (`Test-DqixPreparedResourceIntegration.ps1 -RomRoot ...`).
