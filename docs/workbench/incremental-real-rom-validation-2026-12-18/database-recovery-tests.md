# Database recovery tests — 2026-12-18

Agent 3 validation for Jay's "Master Directive: Real-ROM Incremental Database Validation".
This piece proves persistence, migration and crash recovery for the prepared database. No cache
redesign and no stage-wiring change was made.

- Branch: `work/agent3-real-rom-validation`, based on `release/v1.0-integration` at
  `27c9bd64d52cb5c924234b7e9061e70a4073e489` (includes Master's merge of the previous prep-pipeline fixes).
- Read-only real source: `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
  (`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`). The original workspace,
  ROM and BIOS were not modified. Temp-copy validation compared the source files before and after.
- Built for tests only: `src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll`
  with `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe` (10.0.405), plain
  `dotnet build -c Release -r win-x64`. No release exe was produced or packaged. `v0.8` was not touched.

## Case table (expected versus actual)

| # | Case | Expected | Actual | Result | Evidence |
|---|---|---|---|---|---|
| 1 | Existing database upgrades | Legacy schema 1 workspace is readable; plan names schema 2; migration upgrades pointer to portable schema 2 and manifest with legacy origin; existing records/files are preserved byte for byte | Synthetic fixture and real ws-a2 temp copy both migrate `schema 1 -> 2`; pointer gets `DataWorkspaceRelative`/`CheckpointRelative`; manifest gets `SchemaVersion=2, MigratedFrom=1`; checkpoint, identity, `rom-identity.json` and all copied stage receipts hash unchanged; no backup/journal/temp residue | PASS | `Test-DqixDatabaseSchemaVersioning.ps1` cases E/G (60 checks); `logs/case1-plan.txt`, `logs/case1-migrate.txt` |
| 2 | Older schema migration and recovery | `-Plan` reports migration without writing; normal migration succeeds; interrupted migration is refused; `-Recover` restores previous pointer byte for byte and removes uncommitted manifest; retry migration succeeds | Plan reports `migrate to schema 2` and writes nothing; migrate gives `migrated (schema 1 -> 2)` and `Pointer schema: 2`; interrupted state returns `migration-interrupted`; `-Recover` reports `recovered`, restores pointer byte-for-byte, removes manifest/journal/backup; retry migrates `1 -> 2`; current plan reports `none` | PASS | Schema test cases E/F; `logs/case2-plan-current.txt`, `logs/case2-recover.txt`, `logs/case2-migrate-after-recovery.txt` |
| 3 | Interrupted preparation, including during a database write | Kill preparation partway; previous committed output is unchanged; database is never partially committed; next run cleans or restores and redoes work | Real stage process killed after writing ≥3 files into `.2d.staging-*`: previous `TEXTURE_2D` output byte-for-byte unchanged, stage receipt unchanged, journal and `.2d.partial` present; next run recovers and redoes. Interrupted DB migration state (journal, backup, uncommitted manifest, partial pointer) leaves previous pointer recoverable byte-for-byte; interrupted resource run leaves previous manifest/index bytes unchanged and removes staging | PASS | `tests/v1-01/Test-DqixPreparationTransaction.ps1` (24 checks, evidence `C:\Users\johnn\AppData\Local\Temp\v1-01\tx-f98d0bd0`); schema test F; resource test §10/§15 (154 checks) |
| 4 | Restart after interrupted preparation | Startup refuses unfinished/interrupted state with an explanation; next preparation recovers safely and reports what it did | Stage retry prints `Recovered the interrupted 2d attempt: kept-previous-in-place`, writes a `recovery-*.json` record, and restores recorded output. Recovery test (`restored-previous`) keeps restored receipt and next stage run reuses it. Interrupted migration: `-Repair -Workspace` refuses with `A prepared database migration was interrupted ... Run ... -MigrateDatabase -Recover -Workspace ...`; `-MigrateDatabase -Scope` gives the same explanation, changes no bytes; `-Recover` restores, then migration succeeds | PASS | Transaction test; `Test-DqixPreparationRecovery.ps1` (22 checks); schema test F; `logs/case4-repair-interrupted.txt`, `logs/case4-migrate-interrupted.txt` |
| 5 | Missing or corrupted cached files | Delete/corrupt `objects/<sha256>`, `resource-manifest.json`, `resource-index.json`; corrupted data is never silently accepted; engine recovers or schedules a full rebuild | Tampered object and deleted object both schedule only that resource and dependents with reason `artifact-missing`; object file is recreated at its recorded hash. Corrupt manifest sets `ManifestInvalid` and rebuilds every resource. Missing manifest rebuilds every resource; rebuilt manifest/index are byte-identical to a clean full build. Corrupt index is rejected and rebuilt byte-identically without reprocessing unchanged resources; missing index is rebuilt from the manifest. Stale/early/legacy index rejected and rebuilt | PASS | `Test-DqixResourceIncremental.ps1` §9/§9b/§14/§15 (154 checks) |
| 6 | Missing/outdated stage manifests and wrong stage key | Missing stage record, stale stage record or wrong stage key is refused or named, never silently accepted | Real ws-a2 temp copy with `stage-checkpoint.json` removed: `Repair state: invalid`, `Repair action: refused`, reason names `Stage checkpoint has no record, so the build did not finish it`. Copy with `stage-maps.json` `StageKey` changed: `Repair state: stale`, `Repair action: refused`, reason `stage key differs: maps`. Existing fixture test also proves stale refusal and unrecorded folder/foreign key refusal (`Test-DqixBuildIdentity.ps1`) | PASS | Schema test; `tests/v1-01/Test-DqixPreparationRepair.ps1` (28 checks, evidence `C:\Users\johnn\AppData\Local\Temp\v1-01\rp-b035ffd2`); `Test-DqixBuildIdentity.ps1` (4 checks); `logs/case6-missing-stage-record.txt`, `logs/case6-wrong-stage-key.txt` |
| 7 | Repeated preparation and recovery attempts | Repeat recovery, migration and preparation; behaviour is repeatable and stable with no byte changes | Recovery run twice after recovery returns `Database migration: none (No interrupted database migration was found.)` both times with identical output and unchanged snapshot. Repeated migration returns `none (schema 2 -> 2)` with unchanged snapshot. Stage repeat runs reuse `2d`, leave output byte-for-byte identical, receipt unchanged and write no new recovery record. Resource no-change runs produce byte-identical manifest/index | PASS | Schema test E/F; schema test recovery copy; transaction test step 5; resource test §2; `logs/case7-recover-repeat-1.txt`, `logs/case7-recover-repeat-2.txt`, `logs/case7-migrate-repeat.txt` |

## Defect found and fixed

One concrete defect was found during interrupted-migration validation.

- Symptom: when an interrupted migration left a partial/corrupted `prepared-workspace.json`,
  `-Repair -Workspace <root>` reported the raw JSON parser error (for example
  `'i' is an invalid start of a property name`) and `-MigrateDatabase -Scope <scope>` reported
  `The prepared-workspace pointer ... names no database build; nothing was changed.`
  Both refused safely without changing bytes, but neither explained the interrupted migration or
  named `-MigrateDatabase -Recover`. The build-level `DqixDatabaseSchema.Check` already had the
  correct explanation, but startup discovery and the migration CLI failed before reaching it.
- Fix (application-only files, no cache or stage wiring change):
  - `DqixDatabaseSchema.cs`: added `MigrationInterruptedReason(scope)` and reused it in `Check`.
  - `src/DqixDesktop/Workspace/CheckpointLocator.cs`: pointer parse failure (or non-object pointer)
    now checks for `database-migration-journal.json` and adds the migration-recovery explanation
    instead of aborting with a raw parser error.
  - `src/DqixDesktop/Program.cs`: `-MigrateDatabase` without `-Recover` reports the interrupted
    migration and recovery command when a build cannot be resolved because the pointer is partial.
- Focused tests added in `Test-DqixDatabaseSchemaVersioning.ps1` case F: startup `-Repair` and
  plain `-MigrateDatabase` both refuse the interrupted state, name `-MigrateDatabase -Recover`,
  and change no bytes; explicit `-Recover` still restores byte-for-byte and retry migration succeeds.
- Verification after fix: schema test 60/60, real-copy validation 23/23.

## Tests added or extended

No new test suite was added, so `tests/registry.json` and the 140-gate-suite pin did not change.

| File | Change | Checks after change |
|---|---|---|
| `Test-DqixDatabaseSchemaVersioning.ps1` | Added repeated current plan/migration no-ops, interrupted-migration startup/next-migrate explanations, repeated recovery stability, repeated migration after recovery, and scratch ws-a2 preservation of copied records/receipts | 60 (was 52) |
| `Test-DqixResourceIncremental.ps1` | Added deleted artifact object recovery, corrupt index rejection/rebuild, missing index rebuild, missing manifest full rebuild equal to clean build, corrupt manifest with existing index full rebuild | 154 (was 135) |
| `tests/v1-01/Test-DqixPreparationRepair.ps1` | Added explicit stale/refused assertions for wrong stage key and a missing stage-record refusal case | 28 (was 25) |
| `tests/v1-01/Test-DqixPreparationTransaction.ps1` | Added second repeated preparation run asserting reuse, identical output, unchanged receipt, no new recovery record | 24 |
| `Test-DqixPreparationRecovery.ps1` | No change (already covers interrupted restore recovery and receipt reuse) | 22 |
| `Test-DqixBuildIdentity.ps1` | No change (covers unrecorded stage folder and foreign stage key) | 4 |

## Commands and paths used

Run from the worktree `.worktrees/agent3-validation` on Windows with PowerShell:

```powershell
# Build the test DLL only (win-x64)
cd .worktrees\agent3-validation\src\DqixDesktop
& "$env:LOCALAPPDATA\dotnet10\dotnet.exe" build -c Release -r win-x64

# Final required checks (run from the worktree root)
cd ..\..
$DLL = "$PWD\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixDatabaseSchemaVersioning.ps1 -App "$DLL"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResourceIncremental.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPreparationRecovery.ps1 -App "$DLL"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixTestRegistry.ps1

# Additional focused preparation/repair checks
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Test-DqixPreparationRepair.ps1 -App "$DLL"
$PREPARED = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\v1-01\Test-DqixPreparationTransaction.ps1 -App "$DLL" -PreparedBuild "$PREPARED"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixBuildIdentity.ps1
```

Real ws-a2 temp-copy validation used `%TEMP%\dqix-agent3-validation-2026-12-18`:

- Copied read-only metadata from `ws-a2\a5bbe96f69256d97`: `prepared-workspace.json`,
  `rom-identity.json`, `b-0cf8eb52468f\checkpoint\viewer-checkpoint.json`,
  `preparation-identity.json`, and all `stage-*.json` receipts into three scratch workspaces:
  - `ws-a2-migrate\a5bbe96f69256d97\b-0cf8eb52468f`
  - `ws-a2-recovery\a5bbe96f69256d97\b-0cf8eb52468f`
  - `ws-a2-stage-records\a5bbe96f69256d97\b-0cf8eb52468f`
- Each copy's pointer and checkpoint `DataWorkspace`/`ManifestDirectory` fields were rewritten to the
  copy paths, `CheckpointSHA256` recomputed, and `TEXTURE_LIBRARY` created empty. The copied
  checkpoint, identity, `rom-identity.json` and stage receipts were never pointed back at the source.
- CLI invocations against the copies (logs per command under `logs\` and combined in `validation.log`):

```powershell
$dotnet = "$env:LOCALAPPDATA\dotnet10\dotnet.exe"
$app = '<worktree>\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'
$base = Join-Path $env:TEMP 'dqix-agent3-validation-2026-12-18'
$scope = Join-Path $base 'ws-a2-migrate\a5bbe96f69256d97'
& $dotnet $app -MigrateDatabase -Scope $scope -Plan
& $dotnet $app -MigrateDatabase -Scope $scope
& $dotnet $app -MigrateDatabase -Scope $scope -Plan
& $dotnet $app -MigrateDatabase -Scope $scope

# Recovery copy: journal + pointer backup + uncommitted manifest + partial pointer were written
# using the product's own migration journal fields before these calls.
$scope = Join-Path $base 'ws-a2-recovery\a5bbe96f69256d97'
$root  = Join-Path $base 'ws-a2-recovery'
& $dotnet $app -Repair -Workspace $root
& $dotnet $app -MigrateDatabase -Scope $scope
& $dotnet $app -MigrateDatabase -Recover -Scope $scope
& $dotnet $app -MigrateDatabase -Recover -Scope $scope
& $dotnet $app -MigrateDatabase -Recover -Scope $scope
& $dotnet $app -MigrateDatabase -Scope $scope
& $dotnet $app -MigrateDatabase -Scope $scope

# Stage record copy: remove stage-checkpoint.json, then restore it and alter stage-maps.json StageKey.
$scope = Join-Path $base 'ws-a2-stage-records\a5bbe96f69256d97'
$root  = Join-Path $base 'ws-a2-stage-records'
& $dotnet $app -Repair -Workspace $root
& $dotnet $app -Repair -Workspace $root
```

Interrupted migration state format used for the recovery copy:

- `database-migration-journal.json` in the scope with `Kind=dqix-database-migration`,
  `SchemaVersion=1`, `TargetSchemaVersion=2`, `TransactionId=validation`,
  `PointerName=prepared-workspace.json`, `PointerChanged=true`,
  `PointerBackup=prepared-workspace.json.database-backup-test`,
  `ManifestName=prepared-database.json`, `ManifestExisted=false`, `ManifestBackup=""`,
  `Build=b-0cf8eb52468f`.
- `prepared-workspace.json.database-backup-test` = exact original pointer bytes.
- `<build>\prepared-database.json` = uncommitted schema 2 manifest.
- `prepared-workspace.json` = `{ incomplete pointer after crash`.

## Evidence

Final run on the branch build (all exit 0):

| Check | Result | Evidence |
|---|---|---|
| `Test-DqixDatabaseSchemaVersioning.ps1 -App <win-x64 DLL>` | `PASS: 60 database schema/versioning checks` | `C:\Users\johnn\AppData\Local\Temp\dqix-db-versioning\7ed27cbf` |
| Real ws-a2 temp-copy validation (`ws-a2-migrate`, `ws-a2-recovery`, `ws-a2-stage-records`) | `PASS: real ws-a2 temp-copy validation complete` (23 PASS checks; source files unchanged) | `C:\Users\johnn\AppData\Local\Temp\dqix-agent3-validation-2026-12-18\validation.log`, `...\logs\*.txt` |
| `Test-DqixResourceIncremental.ps1` | `PASS: 154 resource-level incremental processing checks` | temp fixture cleaned by suite after run |
| `Test-DqixPreparationRecovery.ps1 -App <win-x64 DLL>` | `PASS: 22 preparation recovery and receipt checks` | temp fixture cleaned by suite after run |
| `Test-DqixTestRegistry.ps1` | `PASS: 3086 test registry checks (272 scripts, 13 drivers, 140 gate suites, 5 unverified)` | console output |
| `tests/v1-01/Test-DqixPreparationRepair.ps1 -App <win-x64 DLL>` | `PASS: 28 relocation and repair checks` | `C:\Users\johnn\AppData\Local\Temp\v1-01\rp-b035ffd2` |
| `tests/v1-01/Test-DqixPreparationTransaction.ps1 -App <win-x64 DLL> -PreparedBuild <ws-a2 build>` | `PASS: 24 transaction checks` | `C:\Users\johnn\AppData\Local\Temp\v1-01\tx-f98d0bd0` |
| `Test-DqixBuildIdentity.ps1` | `PASS: 4 build identity checks` | synthetic temp folders cleaned by suite |

Key observed messages:

- Migration: `Database migration: migrated (schema 1 -> 2)`, `Pointer schema: 2`;
  repeated run: `Database migration: none (schema 2 -> 2)`.
- Interrupted startup/next migrate: `A prepared database migration was interrupted in <scope>. Run the database migration recovery before opening this database: DQIXAssetExplorer.exe -MigrateDatabase -Recover -Workspace "<root>".`
- Recovery: `Database migration: recovered (The interrupted database migration was rolled back to its previous bytes.)`; repeat: `Database migration: none (No interrupted database migration was found.)`.
- Stage kill/retry: `Recovered the interrupted 2d attempt: kept-previous-in-place`; recovery test: `Recovered the interrupted 2d attempt: restored-previous`, `Reused completed stage: 2d`.
- Stage record refusal: `Stage checkpoint has no record, so the build did not finish it`; wrong key: `Repair state: stale`, `Repair action: refused`, `stage key differs: maps`.
- Resource recovery: tampered/deleted `objects/<sha256>` → reason `artifact-missing`; corrupt manifest → `ManifestInvalid` and full rebuild; corrupt/stale/missing index → rejected and rebuilt.

## Limitations

1. **Resource store is not yet wired into the ROM stages.** Agent 2 owns that wiring on its branch.
   Case 5 and resource-cache recovery were validated with the deterministic synthetic fixtures in
   `Test-DqixResourceIncremental.ps1` (real `DqixResourceStore` code, synthetic resources/processor),
   not with a real-ROM stage run. The accepted ws-a2 workspace is schema 1 and has no
   `resource-manifest.json`, `resource-index.json` or `objects/` folder, so those files were not
   present in the real workspace copy. Once Agent 2 merges stage wiring, cases 4–7 should be repeated
   through a real preparation run.
2. **Database-write interruption is state-injected, not an OS kill inside the millisecond write window.**
   Migration of ws-a2 metadata is too fast to kill deterministically at the pointer/manifest write.
   The test writes the exact journal, backup, uncommitted manifest and partial pointer the product
   uses, then proves byte-for-byte rollback and recovery. Real process-kill recovery is proven for
   the stage preparation transaction (`Test-DqixPreparationTransaction.ps1` kills a real stage process
   after it writes staged files, using real ws-a2 input rows).
3. **Real ws-a2 copies contain metadata and stage receipts, not full stage output/manifest files.**
   This preserves the read-only workspace and keeps runs fast. Migration preservation and stage-record
   refusals are independent of large manifest hashing (activation/stage-record refusal happens before
   manifest hashing), and every copied pre-existing file was hashed before/after migration. Full UI
   startup/opening of a repaired real copy was not run in this validation.
4. **Stale stage records are allowed to open, by design.** `BuildActivation` names a build with an old
   stage key as `stale` and startup re-hashes files it reads; `-Repair` refuses to rewrite paths on a
   stale build. This is existing intended behaviour and is now asserted in the focused repair test.
5. **`Test-DqixPreparationRecovery.ps1` uses a synthetic stage-2d restore**, while the real-kill
   transaction test uses real ws-a2 input rows. Both are reported above.

## Integration notes

- Branch base: `27c9bd64d52cb5c924234b7e9061e70a4073e489`; no changes to Agent 2's branch or stage
  wiring code (`Invoke-DqixRomPreparation.ps1`, `src/DqixDesktop/Preparation/*`, stage registry)
  and no change to `tests/registry.json` gate suite count (140).
- Files changed: `DqixDatabaseSchema.cs`, `src/DqixDesktop/Program.cs`,
  `src/DqixDesktop/Workspace/CheckpointLocator.cs`, two root test suites, two `tests/v1-01` suites,
  and this document.
