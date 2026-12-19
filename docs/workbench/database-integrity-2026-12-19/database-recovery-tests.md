# Database integrity, migrations, and recovery tests (2026-12-19)

## Scope and base

- Base commit: `ae68e88419366ae45f12beba0aedfd0b84049fa0` (`release/v1.0-integration` local, `origin`, and `gitlab-dqix` at fetch time).
- Work branch: `work/a3-database-integrity` in worktree `.worktrees/a3-db-integrity`.
- Product source was not changed. Only one new regression suite (`tests/v1-01/Test-DqixDatabaseRecovery.ps1`) and its registry entry were added.
- Build: `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` and `-c Release` (non-RID) completed with 0 errors and 12 warnings each. CLI version text: `0.8.0+uncommitted.ae68e884...`.
- No ROM, no full ROM preparation, and no write to the real prepared workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2` were used. The real workspace was only read and copied to scratch via the schema-versioning suite.
- All logs are in `docs/workbench/database-integrity-2026-12-19/logs/`.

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
| `tests/v1-01/Test-DqixDatabaseRecovery.ps1` (new) | PASS, exit 0 | 74 / 74 | `Test-DqixDatabaseRecovery.log` |
| `Test-DqixTestRegistry.ps1` (after new entry + suite) | PASS, exit 0 | 3152 / 3152 (277 scripts, 144 gate suites) | `Test-DqixTestRegistry.log` |

## Tests not run, failed runs, and retired suites

| Item | Status | Reason |
| --- | --- | --- |
| `Test-DqixCheckpointStage.ps1` | FAILED, not a product failure | It hardcodes `DQIX_DATA`; a temporary junction was refused by the product path guard (`The path goes through a link`). It needs a real prepared build copy (~640 MB `TEXTURE_LIBRARY` and more), not a junction. No full copy was made while Master uses the PC. Log: `Test-DqixCheckpointStage.log`. |
| `Test-DqixPreparedResourceIntegration.ps1` | Not run | Needs `-RomRoot`, real resources, and UI; not ROM-free. |
| `Test-DqixWorkspaceRelocation.ps1` | Retired | SKIP by design; replaced by the repair/portable checks above. |
| `Test-DqixPortableMapRelocation.ps1` | Retired | SKIP by design; replaced by the repair/portable checks above. |
| Real-ROM interrupted full preparation | Not run (held) | Only one full ROM preparation may run on Jay's PC; Master is using it. See Remaining in the final report. |
| Real-ROM recovery cooking on the real workspace | Not run (held) | Same hold rule. |

## Acceptance criteria mapping

| Criterion | Result | Evidence |
| --- | --- | --- |
| Existing prepared databases migrate safely | PASS for schema 1 -> 2 on synthetic fixtures, the research store, and a scratch copy of real ws-a2 metadata. Real-ROM full verification is held. | `Test-DqixSchemaMigration.log`, `Test-DqixDatabaseSchemaVersioning*.log`, `Test-DqixDatabaseRecovery.log` |
| Interrupted preparation can recover or cleanly restart | PASS for synthetic transactions at staged (`2d`) and direct (`recovery`) boundaries: `kept-committed`, `kept-previous-in-place`, `restored-previous`, `dropped-unfinished`, refusal without writes on ambiguity/escape/wrong kind, orphan marker cleanup. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationTransaction.log`, `Test-DqixPreparationRecovery.log` |
| Corrupt cache entries are detected and regenerated | PASS for tampered stage output with a valid receipt and for missing receipts. **Defect D1:** a corrupt or truncated `stage-<name>.json` receipt crashes with exit 11 instead of regenerating. | `Test-DqixDatabaseRecovery.log`, `probe-corrupt-receipt.log` |
| Incomplete databases are never presented as successfully prepared | PASS for missing/corrupt stage receipt, corrupt checkpoint, missing manifest, `INCOMPLETE.txt`, and an incomplete fresh build pointed to by the activation pointer. `-Repair` refuses and writes nothing. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationRepair.log` |
| Full rebuild remains available as a reliable fallback | PASS on synthetic fixtures: a fresh generation can be activated after its checkpoint exists, a failed activation leaves the pointer byte-identical, the older generation is kept, and an incomplete fresh build is refused. Real-ROM full rebuild is held. | `Test-DqixDatabaseRecovery.log`, `Test-DqixPreparationGeneration.log` |

## Defects found (recorded; source not changed without Jay's approval)

### D1 — Corrupt or truncated stage receipt aborts the stage with an unhandled JSON error

- Repro: create a synthetic build, run `-Stage 2d`, then replace `stage-2d.json` with `{bad` (or truncate it) and run `-Stage 2d` again.
- Observed: exit 11, `System.Text.Json.JsonReaderException` at `StageReceipt.Read` (`StageReceipt.cs:99`) called from `PrepareService.RunStage` (`PrepareService.cs:230`). The corrupt receipt is left in place and the stage is not regenerated.
- Expected by acceptance criterion 3: the unreadable receipt is detected as a bad cache entry and the stage is regenerated with a clean receipt.
- Control cases that pass: missing receipt + existing output -> exit 0, stage redone with `Mode=executed`; valid receipt + tampered output -> exit 0, stage redone and output restored byte-for-byte.
- Log: `logs/probe-corrupt-receipt.log`.
- Fix needs approval; no schema change is needed.

### D2 — Checkpoint repair after a move leaves the schema-2 pointer hash stale

- Repro: migrate a synthetic prepared workspace to schema 2, move the workspace root to a path with spaces, run `-Repair -Workspace <new root>`.
- Observed: repair rewrites `viewer-checkpoint.json` (`CheckpointSHA256Before` -> `CheckpointSHA256After` in `checkpoint\repair.receipt.json`) but does not update `prepared-workspace.json` `CheckpointSHA256`. On the next discovery the pointer is rejected by `CheckpointLocator.FromPointer` (`The pointer ... does not match the checkpoint it names`, `CheckpointLocator.cs` around line 201), and the workspace reopens only through the fallback build scan. A second `-Repair` reports `Repair state: current`, so the repaired build opens, but the activation pointer stays stale.
- Log: `logs/probe-move-pointer.log` (pointer hash `db21d75e...` vs checkpoint hash `92a08d09...`), plus the `Test-DqixDatabaseRecovery.ps1` move scenario. The suite deliberately does not assert the stale hash as correct.
- Fix needs approval; no schema change is needed.

## Real-ROM work held until Jay says the PC is free

1. Interrupt a real full preparation at several stages and prove recovery or clean restart.
2. Recovery on the real prepared workspace (cooking a recovery).
3. Real full-ROM rebuild fallback and real-ROM checkpoint-stage test (`Test-DqixCheckpointStage.ps1` on a real build copy).
4. Real prepared-resource integration test (`Test-DqixPreparedResourceIntegration.ps1 -RomRoot ...`).
