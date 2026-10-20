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
DqixResearchStore.MigrationPlan  PlanMigrationFile(string path)  // + local-path/size/project guards
DqixResearchStore.MigrationResult ApplyMigrationFile(string path) // the only writer
DqixResearchStore.MigrationResult ApplyMigrationFile(string path, Action<string> fault) // test seam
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

### Package path scope

`PackagePath` keeps the existing checks (non-empty local path, no UNC/device
syntax, no reparse-point ancestor) and then walks the ancestors. If an ancestor
contains `project.json` or `project.json.dqix-journal.json`, the package is
accepted only when its full path is inside that ancestor's `outputs\` subtree,
using the same containment rule as `ValidateExportPath`. Anything else throws
`InvalidDataException` naming a **recognized project** and the **lease-bound
project writer**; both planning and apply surface that as `Invalid` and write
nothing. This prevents research migration from bypassing a managed project's
lease-bound writer. A package under `outputs\` remains migratable intentionally:
that subtree is the project's exchange area, not durable research.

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
2. One snapshot read: apply reads the package bytes once (`ReadPackageBytes`, which
   checks existence and `MaxPackageBytes`), decodes the plan input from that snapshot
   and uses the same snapshot for the backup and the change guard. There is no second
   read of the original for planning or backup.
3. After the plan is `Migratable` and the promoted JSON passes v2 validation, apply
   acquires `<full>.dqix-write-lock` with `FileMode.OpenOrCreate`,
   `FileAccess.ReadWrite`, `FileShare.None`, and holds it across backup, replace,
   verification and rollback. The gate is never deleted: its existence is not
   evidence of a live writer, and deleting/recreating it would split the lock domain.
   The name coordinates with `DqixDurableJson`'s per-target gate, but this migration
   covers only standalone packages and the project `outputs\` exchange subtree;
   durable project research is not migratable. If the gate cannot be held, apply returns
   `ApplyFailed` before any backup or write, with an error identifying a package
   **locked by another writer or unavailable for writing**; `Backups` and `Writes`
   stay empty.
4. Backup before any write: same directory as the package,
   `<name>.bak-<utcyyyyMMddTHHmmssfffZ>-<id8>`, created with `CreateNew` (an existing
   backup is never overwritten), flushed, then byte-compared with the snapshot.
5. Promotion changes only the root `schemaVersion` value on the parsed dictionary and
   re-serializes it; the promoted JSON is re-validated as v2 before the gate and write.
6. The promoted bytes are written to a same-directory temp file
   (`<name>.<guid>.tmp`), `Flush(true)`, then replaced with
   `File.Replace(temp, target, backup)`, passing the already-created, byte-verified
   retained backup. Windows' `ReplaceFile` renames the old target to the backup rather
   than deleting it, avoiding intermittent `ERROR_UNABLE_TO_REMOVE_REPLACED` failures
   under antivirus/file scanners. The retained backup remains the pre-replace
   original.
7. Change guard: before the replace, apply re-reads the target and requires exact
   byte-equality with the snapshot; a mismatch is `ApplyFailed` with the target
   untouched, the temp removed, the backup retained and `Restored=false`. The guard
   runs once before the fault seam and again immediately after it, before
   `File.Replace`, so a change introduced at the seam is still detected. A
   non-cooperative writer can still change the target between that final read and
   `File.Replace`; that window is not closable without cooperative writers.
8. Optional test seam: `ApplyMigrationFile(path, Action<string> fault)` invokes the
   delegate at exactly `before-backup` (after the gate is held, immediately before
   `CreateMigrationBackup`), `before-replace` (after the change guard, before
   `File.Replace`) and `after-replace` (immediately after `File.Replace`, before
   verification). The single-argument overload passes `null`. No mutable global state
   is used.
9. Post-write verification re-reads the target file, requires the exact promoted
   bytes, re-parses to a writable schema 2 store and requires a fresh plan of
   `Current`.
10. On any write-phase failure the temp file is deleted and the backup is always
    retained. After the target was touched, rollback re-reads the target:
    - target byte-equals the snapshot: `Restored=true`, no copy (the read-only /
      no-mutation failure case);
    - target byte-equals the promoted bytes, or is absent: restore from the retained
      backup, verify byte-equality, `Restored=true`;
    - anything else: do **not** overwrite; `Restored=false`; the error says a
      concurrent writer was detected, names the retained backup path and states that
      the target was left untouched.
11. A second apply on a migrated file is a `Current` no-op: no writes, no new backup.
12. Existing behavior is unchanged: v1 packages stay read-only for open/import and
    no migration is implicit anywhere.

## Tests and evidence

`Test-DqixSchemaMigration.ps1` (synthetic only, unique temp directories, no game
data; **PASS: 151 checks**, 2026-10-19):

- The synthetic v1 packages are documented downgrades: a valid schema-2 store export
  with root `schemaVersion` set to 1. The test states this is not a claim about
  historical files. Covered: plan `Migratable` with source/target versions; plan and
  plan-by-default `Invoke` write nothing (directory snapshot compare); apply creates
  one byte-identical retained backup and promotes; re-import is writable schema 2
  with records identical to the source store; second apply is a `Current` no-op;
  package, backup and persistent gate only and no temp/journal residue.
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
- Persistent gate: successful and failed applies leave the documented
  `<package>.dqix-write-lock` sidecar beside the package. Exact file counts include
  it; `Assert-NoResidue` keeps its original temp/journal/recovery meaning, and a
  separate assertion checks the gate is that persistent sidecar rather than residue.
  Holding the gate with `FileShare.None` makes apply `ApplyFailed` with
  `locked by another writer`, no backup/write and unchanged original bytes; releasing
  it and retrying -> `Migrated`.
- Managed-project scope: a v1 research package under a directory containing
  `project.json`, or only `project.json.dqix-journal.json`, is `Invalid` for both plan
  and apply with an error naming the recognized project and lease-bound writer; the
  directory snapshot is unchanged and no backup or gate appears. The same project
  with the package under `outputs\` is `Migratable` and `Migrated`, proving the
  intentional exception.
- Fault seam: a `before-backup` fault that writes foreign bytes -> `ApplyFailed`,
  target keeps the foreign bytes, the retained backup is byte-identical to the
  original v1 snapshot (proving plan and backup come from the single snapshot even
  though the disk changed before backup), `Restored=false`, no temp residue. A
  `before-replace` fault that writes foreign bytes -> `ApplyFailed`,
  target keeps the foreign bytes, backup is the original, `Restored=false`, no temp
  residue. An `after-replace` foreign write -> `ApplyFailed`, `Restored=false`, error
  names the concurrent writer and retained backup, target keeps foreign bytes, backup
  is the original. An `after-replace` fault that throws without changing bytes ->
  `Restored=true`, target is byte-identical to the original and the backup is
  retained.
- Non-local (UNC) paths and missing packages are rejected by the wrappers before any
  read/write.

Run evidence in the working tree (2026-10-19):

| Command | Result |
| --- | --- |
| `Test-DqixSchemaMigration.ps1` | PASS 151 checks |
| `Test-DqixResearchStore.ps1` | PASS 136 checks |
| `Test-DqixResearchWorkflow.ps1` | PASS 18 checks |
| `Test-DqixWorkbenchAcceptance.ps1` | 30/30 scripts PASS (current gate, including navigation and dark mode; 28/28 at the time of this slice) |
| `Test-DqixReleaseSafety.ps1` | PASS 104 checks |
| `Test-DqixProjectReconnect.ps1` | PASS 87 checks (regression) |
| `Verify-DqixDependencies.ps1 -SourceOnly` | verified 88 required files (run with an explicit `-Workspace`) |

The migration row is the targeted rerun after the safety changes. The other rows are
earlier recorded results from the full-suite run and were not re-run for this change.

No ROM preparation or extraction was run. All fixtures are authored metadata under
temp directories.

## Limits

- **Project schemas are not covered.** `project.json` has no older project version to
  migrate: only `schemaVersion` 1 exists, and a newer/malformed version already fails
  clearly elsewhere; no project migration path is claimed by this change. Research
  packages inside a recognized project are refused for this migration unless they sit
  under `outputs\`, so the project's lease-bound writer remains the only writer of
  durable project research.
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
  filesystems/controllers; no directory fsync is provided. The replace passes the
  retained backup path so Windows renames the old target to it instead of deleting
  it, avoiding `ERROR_UNABLE_TO_REMOVE_REPLACED` under scanners; the retained backup
  stays the pre-replace original.
- The `<package>.dqix-write-lock` gate is a kernel-exclusive, cooperative lock shared
  in name with `DqixDurableJson`'s per-target gate. This migration covers only
  standalone packages and project `outputs\` exchange packages; durable project
  research is not migratable. The gate does not stop a writer that ignores it, and the
  final change guard still leaves a check-to-replace window for non-cooperative
  writers. A gate file left on disk is normal and must not be deleted to "clear" a
  lock; it is not evidence of a live writer.
- Unknown-field handling is intentionally strict; a legacy package with extra fields
  must be reviewed and rewritten by hand before it can become `Migratable`.
