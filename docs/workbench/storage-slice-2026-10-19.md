# STORAGE-A bounded implementation — 2026-10-19

Implemented and synthetically verified; **parent compilation/release wiring required**.
No user project, viewer window, preparation process, or immutable run was modified.

### Parent integration verification

The parent subsequently added `DqixDurableJson.cs` and required framework references
to the release allowlist, main initializer/fingerprints, research launcher/window
test, and development compile list. The durable JSON test is registered in acceptance.
The wiring instructions below describe that now-completed integration hand-off.

- `Test-DqixWorkbenchAcceptance.ps1`: all **19** scripts passed after integration,
  including storage, durable JSON, concurrency, research window, and workflow tests.
- `Test-DqixPortableStartup.ps1 -CheckpointPath <existing-checkpoint>`: **23** checks
  passed, including actual scratch packaged initialization, missing-helper diagnostics,
  and validation of the existing 113340-asset checkpoint. No preparation was started.
- This integration rerun did not open or close the user's already-running viewer.
  Prior first-slice GUI visibility evidence remains separate from storage integration.
- Full durable research UI wiring and release/relocation acceptance remain deferred.

## Reproduced before fixing

Actual old RestoreProject accepted both a missing project.json and malformed
`{"schemaVersion":1, NOT JSON}`. Each replaced a recognized synthetic target and
removed its research sentinel. The prior rename/rollback improvement did not prevent
this. Its unconditional finally deletion of the retained target is now removed.

## Implemented contract

- Project schema remains **1**. Existing generated fields remain required:
  schemaVersion (integer 1), projectId (GUID N), displayName (string), createdAt and
  updatedAt (round-trip UTC/offset timestamps), portableRootRelative (true), romSource
  and decompReference (null/object). UTC `Z` timestamps remain readable. Unknown
  compatible fields survive dictionary serialization. No automatic migration occurs.
- Framework JSON reader enforces actual JSON, bounded size/depth, and duplicate-member
  rejection; JavaScriptSerializer materializes/serializes the existing schema.
  Unknown-newer/invalid projects fail before writes. Missing required directories
  research/generated/outputs means incomplete project, not permission to replace it.
- Backup creates a unique snapshot with versioned kind/project ID, exact file and
  directory inventory, sizes, and SHA256 hashes. Root runtime project.lock and the
  reserved root snapshot manifest are excluded from the payload. Copy, inventory and
  validation reject reparse ancestors/entries, overlaps, nesting and tampering.
- Old unmanifested directory copies are **not silently accepted as verified backups**.
  Keep them unchanged for explicit review/import or the old release. This slice does
  not migrate them. New snapshots preserve all project payload bytes, including outputs.
- Restore validates before touching the target; an existing target must be the same
  project ID and supported version. A sibling journal records immutable old/new tree
  hashes. The old directory is retained under `.previous-<id>`, including after success.
  Failed replacement/rollback never recursively deletes either good copy. Partial
  stages, journals and retained directories remain available for explicit recovery.
- Generic JSON saves stage in the same directory, request Flush(true), keep an
  immutable versioned journal, verify hashes, and retain exact previous-save bytes.
  Default replacement uses File.Replace; IO/access/disk errors do not silently select
  another algorithm. The bool journaledRename option explicitly selects the tested
  old-retain/new-install fallback. Resolved journals are renamed, not erased.
- Recovery is explicit and hash-determined. Known original/new data is retained;
  a missing target with a valid previous save is restored using a fresh flushed copy
  and rename. Unknown target hashes/corrupt journals refuse writes and retain evidence.
  Uncommitted first creates are aborted without inventing a previous save. Resolved
  partial candidates remain evidence, not automatically trusted data or cache garbage.
- Open detects pending save/restore records and disables writes. If project.json is
  absent during an interrupted manifest save, open fails with its pending journal
  location; the dedicated manifest-recovery API works without first opening it.
- Locks use an external stable exclusive kernel gate plus a token-bound record held
  open with DeleteOnClose. Normal/abrupt process exit releases owned handles; file
  existence alone is never ownership. Stale recovery is explicit, validates machine,
  PID and process birth time (PID reuse), and quarantines known stale records. Corrupt,
  legacy/unverifiable or inaccessible live ownership is not blindly removed.
- Windows 8.3 ancestors are expanded before deriving gate/journal identities;
  trailing-dot/space, device, stream, traversal and reparse aliases are rejected.
  Loaded old storage classes fail the PowerShell loader's implementation-version check.

## Parent wiring (not edited in this slice)

1. Add `DqixDurableJson.cs` to `dqix-release-files.json` Files.
2. Add it to Initialize-DqixViewerStartup.ps1 `$helpers`. This must participate in
   compilation **and** the existing bound helper fingerprints. Add assembly reference
   `System.Runtime.Serialization` (System.Xml is already referenced there).
3. Add it to Open-DqixResearchWindow.ps1 and Test-DqixResearchWindow.ps1 compile lists;
   add assembly references System.Runtime.Serialization and System.Xml to both.
4. Update CompileAll2.ps1 similarly if retaining that development compile entry point.
5. Register Test-DqixDurableJson.ps1 in the acceptance runner. Re-run packaged actual
   initialization after wiring. Do not interpret the old file-enumeration test as proof.

The owned DqixPortableProject.ps1 loader already compiles both files with System.Core,
System.Web.Extensions, System.Runtime.Serialization and System.Xml. Do not launch a
fresh main viewer from the changed checkout until shared wiring is complete. Already
running viewers retain their compiled classes; none were closed or controlled here.

## API integration

```csharp
DqixPortableProject.ProjectInfo OpenProject(string directory);
// Info: Directory, ProjectId, SchemaVersion, DisplayName, Json,
//       PendingRecovery[], WriteAllowed. Reading never performs recovery.

DqixPortableProject.ProjectLease AcquireLock(string directory, bool recoverStale);
// IDisposable; ProjectDirectory, ProjectId, LockPath, Token.
// EnsureOwnership(); Release(string token). Keep lease across read/edit/save.

string SaveProject(string directory, string json); // acquires/releases own lease
string SaveProject(ProjectLease lease, string json,
                   Action<string> fault, bool journaledRename);
string WriteResearchJson(ProjectLease lease, string relativePath, string json,
                         Action<string> validate, Action<string> fault,
                         bool journaledRename);
DqixDurableJson.RecoveryInfo RecoverResearchJson(ProjectLease lease,
                         string relativePath, Action<string> validate);
ProjectInfo RecoverProjectManifest(string directory);

string BackupProject(string directory, string backupRoot);
void RestoreProject(string snapshot, string target);
RestoreInfo RestoreProject(string snapshot, string target, Action<string> fault);
string[] FindRestoreRecovery(string target); // works even if target is absent
RestoreInfo InspectRestore(string journal);
RestoreInfo RecoverRestore(string journal); // plus fault-injection overload

string DqixDurableJson.Write(string path, string json, Action<string> validate);
string DqixDurableJson.Write(string path, string json, Action<string> validate,
                            Action<string> fault, bool journaledRename);
RecoveryInfo DqixDurableJson.Inspect(string path);
RecoveryInfo DqixDurableJson.Recover(string path, Action<string> validate);
```

Save returns the retained previous-file path (null for a first create). Validator
must be side-effect-free, reject unsupported versions and enforce the **whole** domain schema; use the
same boundary for research load/save/import. The research adapter requires a lease
and contains paths under research/. Do not continue direct final-file exports as
project persistence. Generic transactions outside this adapter are per-file only,
not a multi-file research transaction or a substitute for project ownership.

Inspect reports the pre-recovery state. Restore keeps previous directory paths in
RestoreInfo and exception Data; save exceptions can carry RecoveryJournal. After an
error, inspect/reload before retrying: replacement may have committed before a later
failure. Resolve journals only through recovery; do not delete them to unlock saving.

PS New-DqixProjectLock still returns a path and Remove-DqixProjectLock still accepts
ProjectDir, but only the acquiring scope's retained lease can release it. Nonowner
release now throws instead of guessing from a PID/file. Open-DqixProject and
Save-DqixProject are added. Direct schema reading now validates the whole project.

## Verification / evidence

All data is synthetic, under uniquely named Windows temp opencode folders. No GUI,
ROM preparation, clean-room pipeline, user restore, or user-process termination.

- Test-DqixPortableProject.ps1: **209** checks; `sp-125a39ec2f91`.
- Test-DqixDurableJson.ps1: **177** checks; `sj-45304cb5ea1c`.
- Test-DqixLockConcurrency.ps1: **25** checks; `sl-53eeed656559`.
- Related bounded fresh-process tests: ResearchStore **42**, ResearchWorkflow **23**,
  WorkbenchIntegration **10**, EndToEndWorkflow **39** passed. These remain model/
  synthetic tests, not integrated durable UI workflow evidence. Final related logs:
  `storage-related-49d52d5ffa80`.
- ResearchWindow test failed compilation because its parent-owned list omits the
  new helper. This is a required integration step, not an unrelated pre-existing bug.
- A supplemental corrected-list compilation with the documented helper/references
  instantiated/attached/disposed the research window successfully without showing
  it. This verifies the proposed wiring, not the unchanged launcher/test entry point.
- An old-type stub in a separate process confirmed stale loaded storage code is
  refused by the updated PowerShell loader before any project operation.
- Tests include barrier-simultaneous processes (no sleep ordering), wrong-token/
  nonowner release, stale/PID reuse/corrupt records, owned-child abrupt exits, actual
  Windows replacement sharing denial, every save/restore/recovery transition, partial
  staged writes, failed rollback, unchanged old/new hashes, malformed/future/missing
  project/manifests, reparse/nesting and hash tampering. Disk-full faults are simulated;
  no claim of physical media-full/power-cut testing is made.

## Deferred / limits

No prepared-receipt relocation, migration, UI/research-store wiring, multi-file commit,
old-release downgrade conversion, automatic evidence cleanup, ACL/metadata preservation,
or external-drive/exFAT acceptance. Flush(true) plus rename is **not** a promise of
power-loss durability across all filesystems/controllers; directory fsync is not
provided. The trusted writer protocol is required; this is not a security boundary
against privileged processes racing filesystem topology or intentionally rewriting
journals. Snapshots are integrity checksums, not authenticated signatures.

Next bounded milestone: parent compilation wiring, then route one real research
save/reopen/review path through this validated storage service and its lease, before
claiming durable workflow completion or broader portability gates.
