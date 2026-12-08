# Q1 independent re-review: Q1-1 and Q1-2 corrections

Date: 2026-10-20. Reviewer: independent read-only subagent; did not author the
changes under review. Base HEAD: `76c109e98c7fe47ae46df4c545591d127fe2e6a3`
plus the uncommitted working tree. No commit, preparation, clean-room, release,
publication, GUI run, ROM data, or production/test/fixture edit was performed by
this review. All synthetic fixtures were created under
`%TEMP%\opencode\q1-rereview-6dcc5f1b266a` (plus the author-test subdirectory
noted below).

Disposition: **No blocker in Q1-1. No blocker in Q1-2 for the reported
detached-checkpoint scenario.** The two prior findings are materially fixed:
custom-path map planning now uses the selected checkpoint and refuses both
missing or partially missing map copies without mutation, a custom-path repair
interrupted after journal publication recovers byte-exactly, and the launcher
now checks the selected workspace for pending repair before diagnostics or
explicit checkpoint use. Two residual fail-open edges in the same Q1-2 guard (hidden
child scope; parent/portable-root layout) and two low-severity status/portability
gaps remain; none reproduces the prior false-success or the reported visible
workspace bypass. This is limited technical review, not human/visual acceptance,
exFAT/external-media approval, or candidate sign-off.

## Source identity reviewed

Current working-tree SHA256 (all synthetic review; no ROM/game data):

| File | SHA256 |
| --- | --- |
| `Repair-DqixPreparedWorkspace.ps1` | `0F3457C4873E026B27FEDA7D91E45D2FABB5F1B15652DC9A614F8A42D787E5CB` |
| `DqixWorkspace.ps1` | `1779E42BD21C57487C84172E9EBEE8B38F91F78C217DF096EC8AC908A64C8AB1` |
| `Start-DqixTextureViewer.ps1` | `77706D47BC7BC188DCA99C2EBFABA3018FDACC473CFD05AEEB374A008DC527FE` |
| `Initialize-DqixViewerStartup.ps1` | `4DFD927846E7C848CE337AEFF9F5F66A855FF8F8FB24376FD36710C25FC7E282` |
| `Test-DqixRepairReviewCorrections.ps1` | `07C3453C4C3F8FA0C90A6BD4F4A2C6F1A77BEE7C04E5BA6DC22D2C0A30497F14` |
| `Test-DqixPortableMapRelocation.ps1` | `9588C6365447105130518E7C3B6834EE0D344570182BA02B0974BD2F6EDF8B05` |
| `Open-DqixSourceRepair.ps1` (supporting) | `3F0D80336F9D0B3AED43862497C6C3234C3DFB290A2716BDC1837FF7D7D7F938` |
| `DqixViewerStartup.cs` (supporting) | `3E8D89861A66B3215450C69631BF034C8B8CBE0A13D2849DACD91F1C46CEDF88` |

The first three files differ from the bytes recorded in `Q1.md`; the
`Initialize-DqixViewerStartup.ps1` bytes are unchanged from `Q1.md`. This review
covers the current bytes above, not the `Q1.md` byte identities.

## Commands and results

### 1. Independent synthetic probe suite (36 PASS, exit 0)

Command:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\q1-rereview-6dcc5f1b266a\probe.ps1"
```

Key results (full log: `%TEMP%\opencode\q1-rereview-6dcc5f1b266a\probe.log`):

| Probe | Observed result |
| --- | --- |
| Q1-1A: v1 custom checkpoint (`cohort\checkpoint\custom.json`), moved root, maps present | `Relocatable` / `MapRewrite=Rewrite`, 268 changed rows; plan snapshot unchanged; apply `Current`, `Applied=True`, **7 writes**; all rows relative; checkpoint `Manifests`/`Inputs` bind the new map hash; v2 pointer keeps the custom relative path; `stage-checkpoint.json` binds the custom checkpoint bytes. |
| Q1-1B: same, both map indexes missing | Plan `MapRewrite=Invalid`, `Error=... both map index copies are missing ...`; plan and apply snapshots unchanged; apply `Applied=False`; no journal. |
| Q1-1C: v2 custom checkpoint, current layout, both map indexes missing | Plan `Status=Relocatable`, `MapRewrite=Invalid`, `Error=... both map index copies are missing ...`; apply refused, snapshot unchanged; checkpoint still records the map (refusal is non-vacuous). |
| Q1-1D: v2 custom checkpoint with stale recorded root and absolute rows | Plan `Relocatable` / `Rewrite`; apply `Current`; rows relative; checkpoint manifest binds relocated map bytes. |
| Q1-1E: v1 custom checkpoint in place, both maps missing | Status `Invalid`; apply `Applied=False`; snapshot unchanged. |
| Q1-1F: default checkpoint, moved root, both maps missing | `MapRewrite=Invalid`; apply refused; snapshot unchanged (no default-path regression). |
| Q1-1G: v1 custom checkpoint, moved root, already-relative rows | Plan `Relocatable` / `Current`; apply `Current`, **3 writes** (pointer, checkpoint, checkpoint receipt). |
| Q1-1H: v1 custom checkpoint, one map index missing | `MapRewrite=Invalid`, `Error=... Both TEXTURE_MAPS and TEXTURE_LIBRARY ...`; apply refused; snapshot unchanged. |
| Q1-2A: selected workspace root itself has a pending journal | `Assert-DqixWorkspaceNoPendingRepair` throws `RecoveryRequired`. |
| Q1-2B: detached checkpoint points at a still-present old root; selected workspace has a visible pending child scope | Actual `Start-DqixTextureViewer.ps1 -ValidateOnly` exits **1** with stderr matching `RecoveryRequired`; selected workspace has no `diagnostics` and its snapshot is unchanged. |
| Q1-2C: direct selected-workspace guard | Throws `RecoveryRequired` for the visible pending child scope. |

Final line: `RESULT: failures=0 evidence=C:\Users\johnn\AppData\Local\Temp\opencode\q1-rereview-6dcc5f1b266a`.

### 2. Author regression `Test-DqixRepairReviewCorrections.ps1` (10 PASS, exit 0)

Command (TEMP redirected into the fresh review tree):

```powershell
$env:TEMP = "$env:TEMP\opencode\q1-rereview-719cbfa88980\author-test-temp"
$env:TMP  = $env:TEMP
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "C:\Users\johnn\Desktop\dqix modding\Test-DqixRepairReviewCorrections.ps1"
```

Observed all 10 checks PASS, including the custom-path map relocation, both
missing custom-path maps refusal, the direct selected-workspace guard, the actual
launcher detached-checkpoint refusal, and the no-diagnostics/no-write assertion.
Log copied to `%TEMP%\opencode\q1-rereview-6dcc5f1b266a\author-test.log`; the
test's retained evidence directory was
`...\q1-rereview-719cbfa88980\author-test-temp\opencode\repair-review-2cdc256b4f22`.

### 3. Residual edge probes

Commands:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\q1-rereview-6dcc5f1b266a\probe-hidden.ps1"
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\q1-rereview-6dcc5f1b266a\probe-nested.ps1"
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\q1-rereview-6dcc5f1b266a\probe-inplace.ps1"
```

Observed:

```text
HIDDEN guard-error=
HIDDEN direct-child-listed=False
HIDDEN force-child-listed=True
HIDDEN launcher-exit=1
HIDDEN launcher-RecoveryRequired=False
HIDDEN diagnostics-created=True
HIDDEN snapshot-unchanged=False
HIDDEN stderr-first-line: ... DQIX viewer failed at catalog-initialization.

NESTED exit=1
NESTED stderr-match-RecoveryRequired=False
NESTED diagnostics-created=True
NESTED snapshot-unchanged=False
NESTED stderr-first-line: ... DQIX viewer failed at catalog-initialization.

PLAN Current map=(none) err=
APPLY Current applied=False map=(none) err=
ROOTED 268
```

Direct v2 status check for the Q1-1C fixture:

```text
STATUS Relocatable
REASON Checkpoint still contains paths from its previously recorded data root.
NEEDS-REWRITE True
```

### 4. Custom-path recovery at boundary 0 (14 PASS, exit 0)

Command:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\q1-rereview-6dcc5f1b266a\probe-recovery.ps1"
```

The child process was killed immediately after `repair.recovery.json` was
published for a custom-checkpoint, map-bearing v1 relocation. Observed:

```text
PASS: Child terminated abruptly after journal publication (exit=-1)
PASS: Custom-path repair retained the journal at boundary 0
PASS: Custom-path recovery plan validates all original/intended bytes (err=)
PASS: Custom-path recovery planning is read-only
PASS: Custom-path recovery apply restores the transaction (status=Relocatable err=)
PASS: Custom-path recovery removed the journal
PASS: Recovered original bytes: prepared-workspace.json
PASS: Recovered original bytes: b-review\cohort\checkpoint\custom.json
PASS: Recovered original bytes: b-review\TEXTURE_MAPS\obg-sources.csv
PASS: Recovered original bytes: b-review\TEXTURE_LIBRARY\obg-sources.csv
PASS: Recovered original bytes: b-review\stage-maps.json
PASS: Recovered original bytes: b-review\stage-library.json
PASS: Recovered original bytes: b-review\stage-checkpoint.json
PASS: Custom checkpoint bytes restored exactly
RESULT: failures=0 evidence=C:\Users\johnn\AppData\Local\Temp\opencode\q1-rereview-6dcc5f1b266a
```

Full log: `%TEMP%\opencode\q1-rereview-6dcc5f1b266a\probe-recovery.log`.

## Ranked findings

### Q1-1: fixed, no blocker

`Get-DqixMapRewritePlan` now receives the selected checkpoint
(`Repair-DqixPreparedWorkspace.ps1:170-413`; call sites `:597`, `:662`,
`:1016`, `:1183`). The both-missing branch reads that checkpoint's
`Manifests`/`Inputs` (`:191-208`); the stage-checkpoint receipt match uses the
actual relative path (`:274`); the dependency inventory lists the actual
checkpoint and pointer (`:395-400`). v2 status maps `Rewrite`/`Invalid` to a
relocation decision (`:596-605`); v1 in-place status refuses `Invalid`
(`:662-665`); the apply path refuses an invalid map plan before any backup or
journal (`:1024-1034`).

The independent probes reproduced the two prior Q1.md cases with a custom
`cohort\checkpoint\custom.json`:

- With maps present, relocation plans and applies correctly: the rewrite case
  writes the seven expected files and leaves relative, hash-bound rows (Q1-1A);
  the already-relative case writes the three dependency files (Q1-1G).
- With both maps missing, plan and apply refuse with no mutation and no journal;
  the same holds for a v2 current workspace, a v1 in-place workspace, and the
  default checkpoint (Q1-1B/C/E/F).
- A single missing map copy is also refused (Q1-1H).
- An abrupt termination immediately after journal publication for a custom-path,
  map-bearing relocation is recoverable: the `-Recover` plan is read-only and
  valid, and `-Recover -Apply` restores all seven managed files byte-exactly,
  including the custom checkpoint, and removes the journal (recovery probe).

No false `Current`/`Applied=True` result was produced in these probes.

Coverage note: the interruption/race wrapper in
`Test-DqixPortableMapRelocation.ps1:459` redeclares
`Get-DqixMapRewritePlan([string]$DataWorkspace,[string]$OldRoot)` and calls the
real planner with only those two arguments, so that crash/race matrix exercises
the default checkpoint path. The new 10-check regression covers custom-path
plan/apply but not crash/recovery; the boundary-0 custom-path recovery probe
above is the only custom-path recovery evidence in this review.

### Q1-2: reported scenario fixed, no blocker

`Start-DqixTextureViewer.ps1:100` now calls
`Assert-DqixWorkspaceNoPendingRepair $Workspace` after workspace resolution and
before `diagnostics` creation (`:101`) or checkpoint use (`:180-186`). The
failure trap routes `RecoveryRequired` diagnostics to task temp space
(`:39-40`). `Assert-DqixNoPendingRepair` walks physical ancestry
(`DqixWorkspace.ps1:110-117`); `Assert-DqixWorkspaceNoPendingRepair` checks the
root and immediate ROM scopes (`:118-126`); discovery uses the same guard
(`:176`).

The prior Q1.md detached-checkpoint fixture was reproduced with the actual
repository launcher: selected workspace `q12-pending-new` had
`cccccccccccccccc\repair.recovery.json`, the detached checkpoint still recorded
the still-present `q12-old` root, and `-ValidateOnly` exited 1 with
`RecoveryRequired` and no selected-workspace writes (Q1-2B). The direct guard
also refuses a pending root (Q1-2A). `Initialize-DqixViewerStartup.ps1:19,30,34`
remains checkpoint-derived, but the launcher now gates the only public path
before the worker is started; a direct worker call with a `-DataWorkspace`
different from the checkpoint's recorded root is rejected at
`Initialize-DqixViewerStartup.ps1:24`. I found no public-path bypass for the
reported visible, non-hidden child-scope scenario.

### Q1-R1 (Low, residual Q1-2 fail-open): hidden child scope is not enumerated

`Assert-DqixWorkspaceNoPendingRepair` enumerates immediate scopes with
`Get-ChildItem -LiteralPath $root -Directory` (`DqixWorkspace.ps1:122`) and
`Find-DqixCheckpoint` does the same (`:184`), both without `-Force`. A hidden or
system ROM scope containing `repair.recovery.json` is therefore skipped. The
probe created the normal shape (selected workspace root + immediate 16-hex scope
+ pending journal), set the scope directory to `Hidden`, and observed:

- `Assert-DqixWorkspaceNoPendingRepair` returned without error;
- `Get-ChildItem -Directory` did not list the scope; `-Force` did;
- the actual launcher passed the guard, created `diagnostics` in the selected
  workspace, and reached `catalog-initialization` against the stale detached
  checkpoint (`RecoveryRequired=False`, snapshot changed).

Impact is the same class as Q1-2 (read-only stale data selection plus diagnostic
writes), but requires a non-default hidden/system attribute. Not a blocker for
the visible-scope fixture; recommend adding `-Force` to both enumerations and a
hidden-scope regression before final sign-off. The new
`Test-DqixRepairReviewCorrections.ps1` covers only a visible pending child scope,
so it would not catch this edge.

### Q1-R2 (Low, residual Q1-2 fail-open): parent/portable-root selection is not checked

If `-Workspace` is a parent directory whose actual data root is a non-hex child
(for example the portable root containing `data\<rom16>` rather than `data`
itself), the selected-workspace guard checks only immediate hex children and
misses the nested pending scope. The probe observed the launcher passing the
guard, creating `diagnostics` in the selected parent, and reaching
`catalog-initialization` with `RecoveryRequired=False`. This is out-of-contract
`-Workspace` usage (the launcher expects the workspace root that directly
contains ROM scopes), so it is ranked Low; a workspace-shape check or recursive
scope discovery would close it.

### Q1-R3 (Low, status-only): v2 both-missing maps are reported as `Relocatable`

For a v2 current workspace whose checkpoint still records a map but both map
indexes are missing, `Get-DqixPreparedWorkspaceStatus` returns
`Relocatable` / `NeedsCheckpointRewrite=True` with the reason “Checkpoint still
contains paths from its previously recorded data root” (Q1-1C status probe).
The actual repair plan attaches `MapRewrite=Invalid` and an error, and apply
refuses without mutation, so this is not a false success. A status-only consumer
such as the source-repair dialog can nevertheless enable the repair action for
the wrong reason (`Open-DqixSourceRepair.ps1:217,489` treats any `Relocatable`
status as repairable) and then receive a refusal. Returning `Invalid` (or a
map-specific reason) when the map plan is invalid would make the status match
the refusal.

### Q1-R4 (Info/Low, portability): v1 in-place absolute map rows remain `Current`

A v1 custom-checkpoint workspace that is already in place, with maps present and
all 268 `SourcePath` values absolute under the data root, returns `Current`; the
repair plan has no `MapRewrite` property and `-Apply` is a no-op; `ROOTED 268`
remains. The rows are valid in place and the pointer is already absolute, so
this is not a safety breach and not the prior Q1-1 missing-map false success. It
does mean an in-place v1 workspace is not normalized by the repair service;
moving it produces the expected `Relocatable`/`Rewrite` path (Q1-1A/G).
Reconnect uses the same map-plan path in code but was not separately probed.

## What this review does and does not establish

Established by independent synthetic probes (code-review notes are marked):

- Q1-1 custom-path map planning uses the selected checkpoint, refuses both
  missing and single-missing map copies without mutation, and applies a valid
  relocation with seven writes and hash-bound relative rows (v1 and v2).
- The default-checkpoint behavior still refuses both missing maps.
- A custom-path map-bearing repair interrupted immediately after journal
  publication is recoverable at boundary 0: the recovery plan is read-only and
  the explicit apply restores all seven managed files and the custom checkpoint
  byte-exactly, then removes the journal.
- The Q1-2 reported detached-checkpoint/selected-visible-workspace scenario is
  refused by the actual launcher before diagnostics or checkpoint use, with no
  selected-workspace writes.
- The residual hidden-child and nested-parent guard edges reproduce as
  fail-open; the v2 status and v1 in-place gaps reproduce as described.

Not established:

- No full 36-script integrated run, no full 158-check portable-map/recovery
  rerun, and no current-workspace acceptance run. The author's targeted
  `Test-DqixRepairReviewCorrections.ps1` was run independently (10 PASS), but
  that is not the full suite.
- No human/visual/DPI acceptance, GUI acceptance, real ROM/game data,
  preparation, clean-room, release, candidate freeze, or package authenticity
  proof.
- No exFAT, external media, different drive letter, power-loss, or real NTFS
  relocation acceptance; all probes were local `%TEMP%` NTFS.
- No full recovery/tamper matrix rerun in this review. Recovery code was read;
  the targeted custom-path boundary-0 recovery probe passed, but the prior Q1
  traversal/malformed/omitted-dependency/tampered-original/third-state recovery
  probes were not duplicated.
- No cryptographic signature/transparency proof for any bundle; the Q1-3
  package-integrity limitation is unchanged.

## Stop state

Only `docs/workbench/execution-2026-10-20/Q1-rereview.md` and temporary probe
scripts/logs under `%TEMP%\opencode\q1-rereview-6dcc5f1b266a` (plus the
author-test subdirectory under
`%TEMP%\opencode\q1-rereview-719cbfa88980`) were created. No production file,
existing test, retained fixture, commit, branch, worktree, release, or
preparation state was changed.

## Post-review correction (owner, final bytes)

The residual hidden-child and parent/portable-root pending-state gaps were fixed
with `-Force` enumeration and `DQIX_DATA` layout scanning. The v2 both-map-copy
missing case now returns `Invalid`; the legacy v1 in-place absolute-row `Current`
status was retained intentionally for compatibility and remains a documented low
residual. `Test-DqixRepairReviewCorrections.ps1` now passes 14 checks, including
hidden, portable-root and parent-layout refusal and the v2 Invalid status.
