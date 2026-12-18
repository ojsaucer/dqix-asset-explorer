# Prepared database persistence and versioning (Agent 3)

Date: 2026-12-18
Scope: reuse of prepared databases across application updates, explicit schema versions, compatible
migrations, startup compatibility checks, safe recovery, and deterministic invalidation.

## Versioning strategy

Application version and prepared database schema version are separate values.

- **Application version** is recorded for diagnosis only (`ApplicationVersion` in the database
  manifest and `preparation-identity.json` / stage receipts). No startup or cache decision compares
  it. A GUI, navigation, movie, or other application-only update therefore does not invalidate a
  prepared database, its stage keys, or its data fingerprint.
- **Database schema version** is recorded per build in `<build>/prepared-database.json`:
  - `Kind`: `dqix-prepared-database`
  - `SchemaVersion`: current `2`
  - `DatabaseVersion`: same value, explicit field for readers
  - `MinimumReaderVersion`: minimum schema version that can read this database (`1` for schema 2)
  - `RomSHA256`, `DataFingerprint`, `Build`: identity references
  - `ApplicationVersion`: informational
  - `CreatedUtc`, optional `MigratedFrom`
- **Legacy schema 1** is a build with no `prepared-database.json`. It remains readable without an
  implicit write. Existing workspaces such as `ws-a2` are schema 1 until explicitly migrated.
- **Schema 2** is a build with the manifest above plus a portable pointer schema 2:
  `DataWorkspaceRelative` and `CheckpointRelative` instead of absolute paths. New preparations write
  both from `Invoke-DqixRomPreparation.ps1` and `PreparationTransaction.Activate` (desktop).
- A future schema bump raises `CurrentSchemaVersion`; compatible changes supply a migration. A
  changed reader requirement raises `MinimumReaderVersion` above this application's supported schema,
  which makes the database fail safely with its reason.

How prepared data is versioned for resource processing (expected interface with Agent 2):

- The build-level schema version and compatibility decision live only in
  `prepared-database.json`; resource-level records do not redefine or bypass them.
- A resource record stays versioned by its existing stable identity, content hash, stage key, and
  `preparation-identity.json` data fingerprint. A schema migration may add the build manifest and
  normalize the pointer, but must not rewrite resource records, stage receipts, stage keys, or
  content hashes.
- Resource processing may read `DqixDatabaseSchema.Check(build).Usable` (or the equivalent fields
  from `BuildActivation`) before reusing a record. It must not compare `ApplicationVersion`.
- New resource record fields belong inside the existing resource record schema and must keep
  deterministic keys (stable identity + content hash + producer/decoder version); the database
  schema version is not a substitute for resource-level invalidation.

## Compatibility checks at startup

- Desktop `BuildActivation.Evaluate` runs `DqixDatabaseSchema.Check(build)` before reading identity
  or stage receipts. Builds with a migration journal in progress, a damaged manifest, a newer
  schema, or a higher `MinimumReaderVersion` are refused and named.
- Desktop `StartupService.Open` runs `DqixDatabaseSchema.Check(build, romSha256)` before any catalog
  input is read and exposes `DatabaseSchemaVersion` / `DatabaseCompatibility` on `StartupResult`.
- Desktop `CheckpointLocator.FromPointer` reads both pointer schema 1 (absolute `Checkpoint`) and
  pointer schema 2 (`DataWorkspaceRelative` + `CheckpointRelative`), refuses unknown pointer schemas,
  and rejects paths that escape the ROM scope.
- PowerShell `Read-DqixPreparedWorkspace` and `Initialize-DqixViewerStartup.ps1` run the same
  `DqixDatabaseSchema.Check` and refuse incompatible builds with the reason.
- Incompatible databases are never rewritten or deleted by startup; the refusal text explains the
  schema mismatch and how to recover or migrate explicitly.

## Migration 1 -> 2

Command (desktop build):

```
DQIXAssetExplorer.exe -MigrateDatabase -Scope <scope folder>
DQIXAssetExplorer.exe -MigrateDatabase -Scope <scope folder> -Plan   # report only
```

The migration:

1. Runs `Recover` if a journal exists, then checks compatibility. Incompatible or damaged builds are
   refused with no writes.
2. Validates the pointer (`Kind`, schema 1 or 2), resolves its build and checkpoint inside the scope,
   verifies `CheckpointSHA256`, and checks that ROM identity agrees with the manifest.
3. Writes a journal (`database-migration-journal.json`) and byte backups of the pointer and any
   existing manifest.
4. Writes the schema 2 manifest atomically, then (for pointer schema 1) writes the portable schema 2
   pointer atomically with relative paths.
5. Removes the journal and backups, and reports the resulting schema and pointer schema.

Checkpoint bytes, stage outputs, stage receipts, and content hashes are not rewritten. Running the
migration twice is a no-op (`action = none`).

## Recovery procedure

If preparation or migration is interrupted:

- A pending migration journal makes `DqixDatabaseSchema.Check` report `migration-interrupted`;
  startup, discovery, and repair refuse to open the build.
- Run `DQIXAssetExplorer.exe -MigrateDatabase -Recover -Scope <scope folder>` (or `-Workspace
  <workspace>` when the scope is unambiguous). Recovery restores the pointer from its byte backup,
  restores or removes the manifest according to the journal, and removes the journal and backups.
- If `-Recover` is run when no journal exists, it reports `none` and changes nothing.
- The full-rebuild mechanism remains the diagnostic/recovery fallback: prepare a fresh build from
  the ROM (and `-Force` when a new generation is needed). Existing old generations are not deleted
  by migration or recovery.

## Invalidation determinism

- `DqixDatabaseSchema.cs` is an application-only file (release allowlist, `DqixPreparationStages.ps1`
  application list, `ApplicationFiles.cs`, test closure and compile helper lists). It is not a
  dependency of any preparation stage, so editing it cannot change a stage key or data fingerprint.
- A pointer v2 and manifest are written only at activation or explicit migration. The manifest
  records `ApplicationVersion` without comparing it, so an application update reuses the same build
  folder and stage receipts when the data dependencies are unchanged.
- Migration refuses a pointer whose checkpoint hash or ROM identity differs, rather than silently
  switching builds.

## Evidence

- Focused test: `Test-DqixDatabaseSchemaVersioning.ps1` (40 checks PASS, ROM-free; CLI checks use the
  local desktop build DLL). Evidence run: `C:\Users\johnn\AppData\Local\Temp\dqix-db-versioning\dbc28e44`.
  It proves:
  - application-only classification and no stage dependency;
  - legacy schema 1 is readable and checking writes nothing;
  - manifest schema 2 and application-version independence;
  - schema 3 refusal in PowerShell reader, C# discovery, and migration, with no byte changes;
  - migration plan and migration 1 -> 2 with relative pointer, `MigratedFrom = 1`, preserved
    checkpoint and stage output bytes, no journal/backup/temp residue, and C# v2 locator success;
  - interrupted migration is refused, recovery restores the exact previous pointer bytes and removes
    the uncommitted manifest, and a later migration succeeds;
  - real `ws-a2` read-only check is compatible and unchanged; a scratch copy of its metadata migrates
    to schema 2 with `b-0cf8eb52468f`, and the original `ws-a2` remains unchanged.
- Existing focused suites also checked after the change: `Test-DqixPreparationCache.ps1` (18 PASS),
  `Test-DqixPreparationCleanup.ps1` (71 PASS), `Test-DqixPreparationContracts.ps1` (24 PASS),
  `Test-DqixPreparationIncremental.ps1` (451 PASS), `Test-DqixFileOwnership.ps1` (304 PASS),
  `Test-DqixTestRegistry.ps1` (3071 PASS), `Test-DqixRepairReviewCorrections.ps1` (14 PASS),
  `Test-DqixSourceRepairUi.ps1` (95 PASS), `Test-DqixValidationSnapshot.ps1` (10 PASS),
  `Test-DqixReleaseSafety.ps1` (126 PASS), and `tests/v1-01/Test-DqixPreparationGeneration.ps1`
  (10 PASS).
- Desktop build: `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64` succeeded
  with 0 errors and 12 pre-existing warnings.

## Known limitations

- `tests/v1-01/Test-DqixPreparationRepair.ps1` step 3 expects a stale stage-key build to be refused,
  while canonical `BuildActivation` intentionally opens stale builds (Usable includes `stale`). This
  mismatch is pre-existing on `release/v1.0-integration` and was not changed by this piece.
- The scratch `ws-a2` copy uses copied metadata with paths adjusted to the scratch build; the
  original `ws-a2` pointer and checkpoint were only read and their hashes verified unchanged.
