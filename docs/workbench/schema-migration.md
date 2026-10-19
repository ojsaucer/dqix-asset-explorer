# Research schema migration (v1 to v2, research packages only)

Date: 2026-10-19. Status: implemented and synthetically verified; **not** a release
certification. No real research package was migrated. No ROM, preparation run,
clean-room run, UI, or manual acceptance was performed. Prepared-workspace relocation
(`relocation-reconnect-migration.md`) and project source reconnect
(`external-source-reconnect.md`) are separate services and were not redone here.

## Problem

Research packages are `schemaVersion` 1 (legacy, retained read-only forever) or
`schemaVersion` 2 (writable). The persistence contract says older schemas migrate with
a backup first, but there was no migration path, and no rule for deciding whether a
legacy package can be promoted without inventing data. Schema 2 requires every record
to contain its full field set plus semantic validity (entity references, claim states,
timestamps, review history, pin validity, metadata-only flags, empty change sets).

## No-invention rule

A v1 package may be promoted **only** when the package with root `schemaVersion`
changed to 2 already passes the existing v2 boundary completely, including the
writable semantic checks. The promoter changes the version value and nothing else.

- Missing entityId, author, timestamps, provenance, states, source pins, history,
  review events or flags are **never** filled with defaults.
- If any record misses v2 fields, or is semantically invalid as v2, the plan is
  `Blocked` with the v2 validation error plus an exact missing-field inventory, and
  `Apply` writes nothing.
- Unknown root/record fields stay rejected at plan time (they are malformed, not
  flattened into a migrated package).
- Opening/importing a v1 package stays read-only; there is no implicit migration
  anywhere (`FromJson`, `PreviewImport`, `ApplyImport` are unchanged).

## API

C# (`DqixResearchStore`, model version stays `dqix-research-2`):

```csharp
DqixResearchStore.MigrationPlan  PlanMigration(string json)      // never writes
DqixResearchStore.MigrationPlan  PlanMigrationFile(string path)  // + local-path/size guards
DqixResearchStore.MigrationResult ApplyMigrationFile(string path) // the only writer
```

PowerShell wrappers (`DqixResearchStore.ps1`):

```powershell
Get-DqixResearchMigrationPlan -Path <json> [-MaxSizeBytes <n>]          # plan only
Invoke-DqixResearchMigration   -Path <json> [-Apply] [-MaxSizeBytes <n>] # plan by default
```

- Both wrappers resolve the path through the shared `Get-DqixLocalPath` guard (normal
  local drive path; UNC/device syntax and reparse ancestors rejected) and enforce the
  bounded package size (default `MaxPackageBytes`, 1 MiB).
- `Invoke-DqixResearchMigration` without `-Apply` returns the same plan object as
  `Get-DqixResearchMigrationPlan`; with `-Apply` it returns the `MigrationResult`.
- The loader version guard is retained; start a fresh PowerShell process after
  updating the research models.

`MigrationPlan` reports `Status`, `Error`, `CurrentVersion`, `TargetVersion`,
`MissingFields`, `MissingRootFields`. `MigrationResult` reports `Status`, `Error`,
`Applied`, `Restored`, `TargetPath`, `BackupPath`, `Backups`, `Writes` and `Plan`.

## Planner statuses

| Status | Condition | Writes |
| --- | --- | --- |
| `Current` | `schemaVersion` 2 and full v2 validation passes | none |
| `Unsupported` | version newer than 2, or older than 1/zero/negative, or missing/non-int; `Error` names the version | none |
| `Invalid` | malformed JSON, unknown root/record fields, wrong shapes/types, duplicate IDs, depth/size bound violation; for schema 2 also any validation failure | none |
| `Migratable` | `schemaVersion` 1 and the same package with root `schemaVersion` 2 passes full v2 validation (`CurrentVersion` 1, `TargetVersion` 2) | none |
| `Blocked` | `schemaVersion` 1 but promotion fails; `Error` is the first v2 validation error; missing keys are inventoried | none |

### Blocker inventory format

`MissingFields` entries are `{ Collection, RecordId, Index, Field }`:

- `Collection` is `entities`, `relationships`, `claims`, `proposals` or `reviews`;
- `RecordId` is the record `id` when present (else `null`), `Index` is the 0-based
  record position, so records without a usable id are still identifiable;
- `Field` is a key absent from that record.

Only **absent keys** are inventoried. Present-but-null values and semantic
violations (dangling references, bad states, invalid timestamps, verified
user-claims, reviewed-state mismatches) appear in `Error` from the v2 validation
run. `MissingRootFields` lists absent required root keys (`metadataOnly`,
`noGameBytes`, `changeSetSchemaVersion`, `changeSets`, the five collections).
A collection that is absent entirely is reported through `MissingRootFields` (there
are no records to inventory).

## Apply invariants

1. `Apply` runs only from `Migratable`, and the wrapper writes only with explicit
   `-Apply`. No other status ever writes.
2. Backup before any write: same directory as the package,
   `<name>.bak-<utcyyyyMMddTHHmmssfffZ>-<id8>`, created with `CreateNew` (an existing
   backup is never overwritten), flushed, then byte-compared with the read original.
3. Promotion changes only the root `schemaVersion` value on the parsed dictionary and
   re-serializes it; the promoted JSON is re-validated as v2 before the write.
4. The promoted bytes are written to a same-directory temp file
   (`<name>.<guid>.tmp`), `Flush(true)`, then replaced with
   `File.Replace(temp, target, null)` (a real C# `null`).
5. Post-write verification re-reads the target file, requires the exact promoted
   bytes, re-parses to a writable schema 2 store and requires a fresh plan of
   `Current`.
6. On any write-phase failure the temp file is deleted; if the atomic replace was
   attempted, the original bytes are verified/restored from the retained backup
   (byte compare, copy only when different) and `Restored=true` is reported. Backups
   are retained on success and failure; the original file is never deleted.
7. A second apply on a migrated file is a `Current` no-op: no writes, no new backup.
8. A package whose bytes changed after planning is refused before the replace
   (no overwrite of a concurrent writer); no rollback copy is made because the
   failure path never touched the target.
9. Existing behavior is unchanged: v1 packages stay read-only for open/import and
   no migration is implicit anywhere.

## Tests and evidence

`Test-DqixSchemaMigration.ps1` (synthetic only, unique temp directories, no game
data; **PASS: 99 checks**, 2026-10-19):

- The synthetic v1 packages are documented downgrades: a valid schema-2 store export
  with root `schemaVersion` set to 1. The test states this is not a claim about
  historical files. Covered: plan `Migratable` with source/target versions; plan and
  plan-by-default `Invoke` write nothing (directory snapshot compare); apply creates
  one byte-identical retained backup and promotes; re-import is writable schema 2
  with records identical to the source store; second apply is a `Current` no-op;
  package plus backup only and no temp/journal residue.
- The committed real v1 fixture `tests/workbench/contracts/fixtures/research-minimal.json`
  (copied to temp; the repository file is asserted untouched): plan `Blocked` with the
  v2 error and a 19-entry `MissingFields` inventory naming (for example)
  `claims/claim:1/entityId`, `claims/claim:1/createdAt`, `proposals/proposal:1/author`,
  `relationships/*/stale`, plus `metadataOnly`, `noGameBytes`, `changeSetSchemaVersion`,
  `changeSets` and `reviews` in `MissingRootFields`; apply writes nothing and the
  fixture hash is unchanged.
- Semantic blockers with complete fields: dangling claim `entityId` -> `Blocked`
  (`Claim entity must exist`); `verified` user-claim relationship -> `Blocked`
  (`Verified proof adapter is not implemented`); no missing-field inventory to fill
  and no writes.
- `schemaVersion:3`, missing version, non-int version -> `Unsupported` with the
  version/reason; malformed JSON, depth-bound and over-size input -> `Invalid`/bounded
  rejection; unknown root/record fields -> `Invalid` (never flattened); a
  `schemaVersion` 2 package that fails v2 validation -> `Invalid` (never `Blocked`);
  a record without `id` -> `Blocked` inventoried by index; none of these write
  anything.
- Denied write (target file read-only): apply fails closed (`ApplyFailed`), the
  original bytes and a byte-identical backup are retained, `Restored=true`, no temp
  residue; after clearing the attribute a retry promotes and reports `Current`.
- Non-local (UNC) paths and missing packages are rejected by the wrappers before any
  read/write.

Run evidence in the working tree (2026-10-19):

| Command | Result |
| --- | --- |
| `Test-DqixSchemaMigration.ps1` | PASS 99 checks |
| `Test-DqixResearchStore.ps1` | PASS 136 checks |
| `Test-DqixResearchWorkflow.ps1` | PASS 18 checks |
| `Test-DqixWorkbenchAcceptance.ps1` | 24/24 scripts PASS (includes the new test) |
| `Test-DqixReleaseSafety.ps1` | PASS 104 checks |
| `Test-DqixProjectReconnect.ps1` | PASS 87 checks (regression) |
| `Verify-DqixDependencies.ps1 -SourceOnly` | verified 88 required files (run with an explicit `-Workspace`) |

No ROM preparation or extraction was run. All fixtures are authored metadata under
temp directories.

## Limits

- **Project schemas are not covered.** `project.json` has no older project version to
  migrate: only `schemaVersion` 1 exists, and a newer/malformed version already fails
  clearly elsewhere; no project migration path is claimed by this change.
- **A v1 package that lacks v2 fields stays read-only and `Blocked`** until a human
  completes or supersedes it as a v2 package. There is no field-filling, no defaults
  and no automatic completion; the inventory is diagnostic evidence only.
- **No UI** and no implicit behavior: migration is API/wrapper only, plan by default,
  explicit `-Apply` required.
- **No real packages were migrated**; tests are synthetic. A real v1 file may fail for
  reasons the inventory cannot fully enumerate: `Error` reports only the first v2
  validation failure, so additional semantic problems surface on later attempts.
- Backups are integrity copies, not authenticated signatures. `Flush(true)` plus
  atomic replace is not a promise of power-loss durability across all
  filesystems/controllers; no directory fsync and no file lock are provided.
- Unknown-field handling is intentionally strict; a legacy package with extra fields
  must be reviewed and rewritten by hand before it can become `Migratable`.
