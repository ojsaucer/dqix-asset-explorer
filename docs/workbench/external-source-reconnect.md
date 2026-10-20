# project.json ROM source validation, status and hash-validated reconnect (STORAGE-A item 5)

Date: 2026-10-19. Status: implemented and synthetically verified; **not** a release
certification. No real ROM, preparation run, clean-room run, UI, or manual acceptance
was performed. `project.json` schemaVersion stays 1; `romSource` was already an
optional v1 field.

## Problem

`project.json` carries `romSource` and `decompReference`, but they were only checked as
null/dictionary. A malformed or unsafe `romSource` could be stored, a persisted
`connected` flag was never re-evaluated, and there was no way to ask whether the stored
source still matches its recorded identity or to reconnect an external copy. The
prepared-workspace relocation service covers prepared workspaces only, not projects.

## Implemented contract

### 1. Strict shape validation (`OpenProject` / `ParseProject`)

When `romSource` is present and non-null, both entry points now reject (no writes, no
sidecars) unless all of the following hold:

- exactly the fields `kind`, `relativePath`, `fullHash`, `sizeBytes`, `connected` —
  unknown fields inside `romSource` are rejected (unknown **root-level** fields are
  still retained, as before);
- `kind` is exactly `external-link` or `owned-copy`;
- `relativePath` is a non-empty project-relative path. Static rules (shared helper
  `ValidateRelativePathShape`) reject rooted/UNC/device paths, `.`/`..`/empty
  segments, `:` drive/stream segments, trailing dot/space aliases and reserved device
  names (`CON`/`PRN`/`AUX`/`NUL`/`COM1-9`/`LPT1-9`). Wherever the project directory is
  known (`OpenProject`, status, set/reconnect), `ResolveProjectRelativePath` additionally
  resolves through the existing `DqixDurableJson.Relative`/`SafePath` rules, so a
  reparse/junction escape or containment failure is rejected too;
- `fullHash` is lowercase 64-hex SHA256 (`DqixDurableJson.IsHash`); uppercase is
  rejected;
- `sizeBytes` is a non-negative integer (int/long);
- `connected` is a boolean.

`romSource:null` stays valid, and an **absent** `romSource` field is treated as null
(v1 compatibility; this intentionally relaxes the previous "field must exist" check for
`romSource` only). `decompReference` keeps its existing nullable behavior; no new
semantics were added there.

### 2. Source status service (read-only, no writes)

```csharp
DqixPortableProject.ProjectSourceStatus GetProjectSourceStatus(string projectDirectory)
```

Resolves `relativePath` under the project directory, requires the file, and computes
the full SHA256 plus length from the same file handle, then compares with the stored
identity. `Reason` is one of:

| Reason | Meaning |
| --- | --- |
| `connected` | file exists and full SHA256 + length equal the stored identity |
| `missing` | no file at the stored path, or the file disappeared |
| `hash-mismatch` | length equal, full SHA256 differs (same-size wrong file) |
| `size-mismatch` | length differs from `sizeBytes` |
| `unreadable` | the file exists but cannot be read (locked/denied/unavailable) |
| `unsafe-path` | stored path fails reparse/containment resolution |
| `no-source` | `romSource` is null/absent |

`ExpectedHash`/`ActualHash`, `ExpectedBytes`/`ActualBytes` (actual `-1` when not read),
`ResolvedPath`, `Kind` and `RelativePath` are reported. `Connected` is computed on
every call; the persisted `connected` flag is never trusted. Name, extension, size or
the `romid16`-style shortened folder never establish identity — only the full hash.

`OpenProject` performs no writes; it rejects a shape-invalid or reparse-escaping
`romSource` and otherwise opens normally even when the source file is missing.

### 3. Mutation API (existing lease + transactional save path)

```csharp
void DqixPortableProject.SetProjectRomSource(ProjectLease lease, string kind,
                                             string relativePath, string fullHash, long sizeBytes)
void DqixPortableProject.ClearProjectRomSource(ProjectLease lease)
```

- `SetProjectRomSource` validates the shape, resolves the path inside the project
  directory (reparse-safe), requires the file, and verifies its full SHA256 and length
  against the caller-supplied identity **before** persisting through the existing
  `SaveProject` transaction. On any mismatch it throws and writes nothing.
- On success it updates only `romSource` (with `connected:true` as a just-verified
  snapshot) and `updatedAt`; `projectId`, timestamps, unknown root fields and every
  other field are retained.
- `ClearProjectRomSource` writes `romSource:null` plus `updatedAt` and nothing else.
- Both require a live lease (`EnsureOwnership`) and respect pending-recovery blocking.
  No direct file writes are performed anywhere.

### 4. Hash-validated reconnect (session-only)

```csharp
ProjectReconnectResult ReconnectProjectRomSource(string projectDirectory, string explicitPath)
ProjectReconnectResult ReconnectProjectRomSource(ProjectLease lease, string explicitPath)
```

Resolves the caller-supplied absolute path reparse-safely, computes its full SHA256 +
length, and accepts **only** on exact match with the stored `fullHash`/`sizeBytes`
(`Reason`: `connected`, else `missing` / `hash-mismatch` / `size-mismatch` /
`unsafe-path` / `no-source`; `Accepted=false` is fail-closed and writes nothing). A
non-absolute explicit path is rejected (`unsafe-path`) so no CWD-dependent path is
ever used. On acceptance the resolved path is returned as `SessionPath` **in memory
only**; nothing is persisted, because `relativePath` must stay project-relative.
If the explicit file lives inside the project directory (`InsideProject=true`), the
caller may persist it afterwards via `SetProjectRomSource` with the same verified
identity. The stored hash is never rewritten to fit a new file.

Within the open research session the accepted external path is retained **in memory**
(`DqixResearchSession.HasSessionSource` / `SessionSourcePath`) and used by the panel:

```csharp
void DqixResearchSession.SetSessionSource(ProjectReconnectResult acceptedExternalResult)
void DqixResearchSession.ClearSessionSource()
ProjectSourceStatus DqixResearchSession.GetProjectSourceStatus()  // re-verifies per read
```

`SetSessionSource` accepts only an accepted, outside-project result for the same
project and writes nothing. The session status method returns the stored status when it
is connected (dropping a stale session source), otherwise re-runs
`ReconnectProjectRomSource(ProjectDirectory, SessionSourcePath)` on every call. On
acceptance it returns `Connected=true`, `Reason=connected`, `SessionOnly=true`, the
stored `Kind`/`RelativePath`, and the rechecked `ResolvedPath`/`ActualHash`/
`ActualBytes`; `ProjectSourceStatus.SessionOnly` is an additive in-memory flag and is
never serialized. On expiry/failure the session source is cleared and the stored status
is returned with the session-source failure reason appended. The session source is also
cleared by `Reload()`/`Dispose()`, by persisting a verified in-project source through the
panel, and by an accepted project-source clear. It is never written to `project.json`,
`research.json` or any sidecar. The panel displays it as
`connected (external, session-only) <absolute path>`.

PowerShell wrappers (`DqixPortableProject.ps1`; `-ProjectDir`-only mutations acquire a
transient lease when the scope does not already hold one):

```powershell
Get-DqixProjectSourceStatus   -ProjectDir <dir>
Set-DqixProjectRomSource      -ProjectDir <dir> -Kind external-link|owned-copy `
                              -RelativePath <rel> -FullHash <64hex> -SizeBytes <n>
Clear-DqixProjectRomSource    -ProjectDir <dir>
Connect-DqixProjectRomSource  -ProjectDir <dir> -ExplicitPath <absolute path>
```

Storage helper version is now `dqix-project-storage-3` (guarded by the loader in
`DqixPortableProject.ps1`); start a fresh PowerShell process after updating.

## Invariants

1. Identity is the full lowercase SHA256 of the source file; names, extensions, sizes
   and shortened hash-prefix folders never establish identity.
2. `relativePath` is always non-empty, project-relative, traversal-free and
   reparse-safe; no rooted path is ever persisted, and reconnect persists nothing.
3. No write happens on any rejection: shape rejection, missing file, size/hash
   mismatch, unsafe path, or reconnect mismatch all leave every byte unchanged and
   create no sidecar/journal residue (retained transaction backups and `.resolved-`
   journals are the existing durable-save evidence, not residue).
4. `OpenProject` never writes and never trusts a persisted `connected:true`; status is
   re-evaluated per call.
5. No schema-version change: projects remain `schemaVersion:1`; absent/null
   `romSource` stays valid; unknown root-level fields are retained.
6. `decompReference` behavior is unchanged.

## Tests and evidence

`Test-DqixProjectReconnect.ps1` (synthetic only, 1 KB authored fixtures in temp dirs,
no game data): owned-copy set/status/reopen; unknown root field retained; project root
moved to a path with spaces with the relative source still connected and linked
proposal/review records readable; deleted file -> `missing` while `OpenProject`
succeeds and writes nothing (snapshot compare); same-size wrong content ->
`hash-mismatch`; shortened-hash folder with same-size wrong bytes rejected by reconnect
and by set (unchanged bytes); shortened file name never satisfies the stored path;
rooted/UNC/traversal/`.`/empty-segment/reserved-name/trailing-dot/colon relative paths
rejected by open and set; unknown `romSource` field, missing `fullHash`/`sizeBytes`/
`connected`, unknown `kind`, uppercase hash, negative/fractional size and non-boolean
`connected` rejected; junction escape rejected by open, reported `unsafe-path` by
status and rejected by set; external explicit reconnect accepted for the session with
nothing persisted (no rooted path in the manifest) and reopen still disconnected until
reconnected; wrong-hash, missing, reparse-escaped and CWD-relative explicit paths
rejected; in-project explicit reconnect accepted and persistable via set;
`ClearProjectRomSource` nulls only the field and keeps identity/timestamps/research
and the file; a file locked with `FileShare.None` reports `unreadable` for both status
and explicit reconnect instead of throwing; lease-bound set/reconnect; v1 project
without a `romSource` field opens; no temp/journal residue. Result: **PASS: 87
checks** (2026-10-19, working tree, no ROM).

`Test-DqixViewerResearchSelection.ps1` (actual main form, same process) additionally
covers the session-retention contract: an accepted external reconnect sets
`HasSessionSource`/`SessionSourcePath` to the exact verified path and
`GetProjectSourceStatus()` reports `connected`/`SessionOnly` with the stored
kind/relative path and rechecked hash/bytes while `project.json` bytes stay unchanged;
a later wrong-hash attempt leaves the session source and the
`connected (external, session-only) <path>` display intact; deleting the external file
makes the next session status read re-verify, clear the session source, and return the
stored `missing` reason with the expiry note and no writes; a recreated external file is
accepted again, then persisting the verified in-project source clears the session source
and the status names the project-relative path. Result: **PASS: 53 checks**
(2026-10-20, working tree, no ROM).

An independent review probe (20 checks, not part of the suite) repeated the
full-hash connect/move/disconnect flow, checked that no absolute path appears in
`project.json`, that external session reconnect persists nothing, that rooted/traversal
relative paths and uppercase hashes are rejected without writes, and that a
junction-escaped source path is refused.

Supporting reruns in the same session (synthetic/temp only):
`Test-DqixPortableProject.ps1` PASS 209 checks; `Test-DqixWorkbenchAcceptance.ps1`
23/23 scripts PASS (including the new test); `Test-DqixReleaseSafety.ps1` PASS 104
checks; `Test-DqixWorkspaceRelocation.ps1` PASS 87 checks (regression);
`Verify-DqixDependencies.ps1 -SourceOnly` verified 88 required files (run with an
explicit `-Workspace`; the plain `-File` invocation hits a pre-existing PowerShell 5.1
`[CmdletBinding()]` + `$PSScriptRoot` parameter-default quirk unrelated to this task).
No ROM preparation or extraction was run.

## Limits / deferred

- The Research tab panel drives status/reconnect in-process; there is no automatic
  reconnection on open and no separate reconnect dialog.
- External reconnect is retained in memory for the open session only, re-verified per
  status read, and forgotten on close/reload/in-project persistence/clear. A later
  process must reconnect again. Persistent external reconnect (an on-disk external
  location contract) remains deferred.
- No schema migration and no new schema fields; `connected` remains a verified
  snapshot, re-evaluated by status.
- A project whose stored `relativePath` resolves through a junction/reparse escape
  fails closed in `OpenProject` (and therefore in lease acquisition) until the
  environment or the manifest is repaired outside the app; status still reports
  `unsafe-path` for diagnosis. There is no repair command for this state yet.
- Tests are synthetic; real-ROM, external-drive/exFAT, power-loss and manual
  acceptance remain untested and are not claimed.
