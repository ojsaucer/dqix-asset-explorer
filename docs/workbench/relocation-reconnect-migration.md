# Prepared-workspace relocation and reconnect (STORAGE-A items 4-5)

Date: 2026-10-19. Status: implemented and synthetically verified; **not** a release
certification. No real ROM, preparation run, clean-room run, or manual acceptance was
performed. Research/project schema migration, a reconnect UI, and changing the
preparation writer to v2 are deferred (see Limits).

## Problem

A prepared workspace lives at `<workspace>/<romid16>/prepared-workspace.json`. The v1
pointer and its `viewer-checkpoint.json` store absolute `DataWorkspace`,
`ManifestDirectory`, `BaselineManifestDirectory` and absolute `Inputs` keys. Moving the
portable root therefore breaks path resolution even when every byte moved together.
The previous relocation test copied a project and reopened it; it never revalidated
hash-bound prepared data.

## Implemented contract

### Pointer v2

`prepared-workspace.json` v2 keeps the v1 fields and replaces both absolute paths with
portable-relative fields:

```json
{
  "SchemaVersion": 2,
  "Kind": "dqix-prepared-workspace",
  "RomSHA256": "<64 lowercase hex>",
  "Fingerprint": "<string>",
  "DataWorkspaceRelative": "b-<fingerprint12>",          // relative to the scope dir
  "CheckpointRelative": "checkpoint/viewer-checkpoint.json", // relative to the data dir
  "CheckpointSHA256": "<64 hex of the checkpoint>"
}
```

`Read-DqixPreparedWorkspace` resolves a v2 pointer from the pointer's own directory
(never CWD or a stored drive letter) and rejects rooted paths, traversal (`..`), empty
segments, device/stream syntax (`:`, reserved names, trailing dot/space) and reparse
escapes (junction/symlink ancestors) in either relative field. v1 pointers keep their
previous behavior for in-place workspaces. A v1 pointer whose absolute data path is
outside the current scope, or whose data directory is missing, now fails with an
explicit relocation/reconnect-required message instead of silently using the old path.
`Find-DqixCheckpoint` resolves relocated v2 pointers through the same reader.

### Plan/apply service (`Repair-DqixPreparedWorkspace.ps1`)

```powershell
Get-DqixPreparedWorkspaceStatus -Workspace <root> [-Scope <scope>] [-RomSHA256 <hash>]
                                [-SourceDataWorkspace <path>]
Repair-DqixPreparedWorkspace     -Workspace <root> [-Scope <scope>] [-RomSHA256 <hash>]
                                [-SourceDataWorkspace <path>] [-Apply]
```

CLI (same parameters; plan by default):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Repair-DqixPreparedWorkspace.ps1 `
    -Workspace "X:\portable" -RomSHA256 <hash>            # plan only, exit 0
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Repair-DqixPreparedWorkspace.ps1 `
    -Workspace "X:\portable" -RomSHA256 <hash> -Apply     # execute, exit 0
```

Exit codes: `0` for `Current`/`Relocatable` plans and successful applies, `1` for
`Disconnected`/`Ambiguous`/`Invalid`, `2` for an apply error. The returned status
object reports `Status`, `Reason`, `Scope`, `PointerSchemaVersion`, `RomSHA256`,
`OldDataWorkspace`, `OldCheckpoint`, `ProposedDataWorkspace`, `ProposedCheckpoint`,
`RecordedCheckpointSHA256`, `ActualCheckpointSHA256`, `Candidates`,
`NeedsCheckpointRewrite`, `Applied`, `Writes`, `Backups` and `Error`.

| Status | Meaning | Apply behavior |
| --- | --- | --- |
| `Current` | Pointer resolves in this scope and all hashes match; no rewrite needed | no writes (idempotent no-op) |
| `Relocatable` | Exactly one candidate/source matches ROM identity and the recorded checkpoint hash | backup, rewrite known path fields, recompute `CheckpointSHA256`, write v2 pointer |
| `Disconnected` | Data/checkpoint missing, or data is outside the current scope | refuses to write |
| `Ambiguous` | Old path and candidate both exist, or more than one candidate matches | refuses to write |
| `Invalid` | Hash/ROM mismatch, unsafe pointer fields, unsupported schema, broken scope identity | refuses to write |

Acceptance rules:

- A moved v1 pointer's candidate is the same-named data directory under the current
  scope, discovered by matching the same relative checkpoint path, the recorded
  `CheckpointSHA256` and ROM identity. It is accepted only **before any write**.
- `-SourceDataWorkspace` reconnects only an under-scope data directory containing the
  same relative checkpoint with an exact ROM and checkpoint-hash match. No copying,
  rebuilding, traversal, or changed hashes. An out-of-scope source is reported
  `Disconnected` because a portable pointer cannot contain traversal.
- `-Apply` writes a `<name>.bak-<utc>-<id>` copy of the v1 pointer and the checkpoint
  first and verifies both hashes. Backups are never deleted, including on failure.
- The checkpoint rewrite touches only `DataWorkspace`, `ManifestDirectory`,
  `BaselineManifestDirectory` and `Inputs` keys that are absolute paths under the old
  data root. Every other field and all manifest hashes are preserved.
- Checkpoint and pointer replacement use a same-directory temp file, `Flush(true)`
  and `[IO.File]::Replace`. If the pointer replace fails after the checkpoint was
  rewritten, the checkpoint is restored byte-exactly from its retained backup; a
  second apply is idempotent and reports `Current`.
- Discovery without `-Scope`/`-RomSHA256` refuses multiple prepared scopes instead of
  picking the first.

### Workspace reader

`Read-DqixPreparedWorkspace` supports v1 and v2. It also validates `Kind`,
`RomSHA256`, `CheckpointSHA256`, reparse-safety and scope/data/checkpoint containment;
it verifies `Test-DqixInside` containment for both pointer generations. A pointer whose
checkpoint still records a stale absolute `DataWorkspace` or an out-of-tree
`ManifestDirectory` fails closed with
`... relocation is required. Run Repair-DqixPreparedWorkspace.ps1 ...`, so a later root
move cannot silently open the previously recorded location (the viewer startup reads
those checkpoint fields). Apply re-binds them and re-verifies `Current`.

## Related fix

`Invoke-DqixRomPreparation.ps1` replaced an existing pointer with
`[IO.File]::Replace($temp, $pointer, $null)`, which throws on PowerShell 5.1
(`$null` marshals as an empty path). It now passes `[NullString]::Value`. This was a
latent re-preparation failure, not part of the relocation service; no preparation run
was performed to verify it end to end.

## Invariants

1. No data is copied, rebuilt, or deleted; changed ROM identity or checkpoint hashes
   are never accepted.
2. No write happens during plan, without `-Apply`, or from any status other than
   `Relocatable`.
3. Backups exist before the first mutation and remain after any failure.
4. Only the four known checkpoint path fields are rewritten; all other fields and
   manifest hashes are preserved byte-semantically.
5. v2 path fields resolve from the pointer's own directory and contain no root,
   traversal, empty segment or reparse escape.
6. Existing v1 behavior is unchanged for a valid in-place workspace.
7. Containment/hash guards are shared with `DqixWorkspace.ps1`; no private bypass.

## Tests and evidence

`Test-DqixWorkspaceRelocation.ps1` (synthetic only, temp dirs, no game data): builds a
scope with `rom-identity.json`, a v1 pointer and a minimal checkpoint (1 asset,
0 occurrences, manifest hashes, absolute and external `Inputs` keys). It covers:
in-place `Current` and no-op apply; move to a path with spaces; plan writes nothing; a
stale v1 pointer and `Find-DqixCheckpoint` fail with the relocation message; apply
creates two retained backups, rewrites only known fields, writes v2 and preserves
unknown fields and manifest hashes; reader/discovery resolve; an actual fresh-process
`Start-DqixTextureViewer.ps1 -ValidateOnly` (scratch source-only bundle with the
synthetic evidence fixture substituted) validates the relocated checkpoint without
preparation; a second move is detected as `Relocatable` while the reader fails closed
(stale checkpoint fields) until apply re-binds it, after which the v2 pointer resolves
independently of CWD; a durable project with a linked proposal/review survives a root
move and reopen; negatives for checkpoint hash, ROM hash, traversal/rooted/empty/reparse
pointer fields, missing data, retained old path, multiple candidates, external and
wrong under-scope reconnect sources, apply without `-Apply`, a denied pointer replace
that retains originals + backups, and pointer/checkpoint recorded roots that disagree
(apply refuses, rolls back byte-exactly, retains both backups); no temp/journal
residue. Result: **PASS: 87 checks** (2026-10-19, working tree, no ROM).

Independent review additionally copied the real prepared pointer, ROM identity and
checkpoint plus its five real manifests, simulated a moved root, applied the repair, and
validated the relocated checkpoint with the actual `Start-DqixTextureViewer.ps1
-ValidateOnly` (15,961 canonical assets, exit 0). That review probe is not part of the
committed suite; the suite keeps its own synthetic fixture.

Supporting reruns in the same session (2026-10-19, synthetic/temp only): 
`Test-DqixRelocationSimulation.ps1` PASS 26 checks; `Test-DqixReleaseSafety.ps1` PASS
104 checks; `Test-DqixWorkbenchAcceptance.ps1` 23/23 scripts PASS (including the new
relocation test); `Test-DqixPortableStartup.ps1` without `-CheckpointPath` PASS 22
checks; `Verify-DqixDependencies.ps1 -SourceOnly` verified 88 required files.
Preparation was not rerun.

## Limits / deferred

- Checkpoint path fields remain absolute. Every further root move is detected from the
  v2 pointer as `Relocatable`, and the reader keeps failing closed until another
  `Repair -Apply` re-binds the checkpoint (the service supports and tests this);
  checkpoints themselves are not converted to relative paths.
- Out-of-scope reconnect (`-SourceDataWorkspace` outside the current scope) is
  reported `Disconnected`; reconnecting an arbitrary external location needs a future
  explicit external-source contract. No copying/moving is performed.
- Changing `Invoke-DqixRomPreparation.ps1` to write v2 pointers directly is deferred
  (owned by the preparation writer); repair upgrades v1 to v2.
- Research/project schema migration, a reconnect/repair UI, external-drive/exFAT
  acceptance, power-loss guarantees, and real-ROM/manual/release certification are
  deferred. Backups are integrity copies, not authenticated signatures.
- The fresh-process startup check uses a scratch source-only bundle with a synthetic
  evidence fixture, mirroring `Test-DqixPortableStartup`; it does not prove a real
  prepared workspace on real storage.
