# Checkpoint correction review

Date: 2026-10-20  
Reviewer: independent technical review (not author)  
Scope: `Export-DqixMapSources.ps1`, `New-DqixViewerCheckpoint.ps1`,
`New-DqixRomCheckpoint.ps1`, the three corresponding tests, and the
`DqixWorkspace.ps1` safe-relative path helper. Repair transaction/recovery and
UX/performance are out of scope and belong to the other reviewers.

## 1. Method and tree

Reviewed the uncommitted working tree as-is. No source, test, or data file was
modified; this report is the only repository change. The three requested suites
were run in fresh Windows PowerShell 5.1 processes. Targeted temp-only probes
were added for the path and fail-closed questions. No GUI, full
workbench acceptance, ROM extraction/preparation, release, or fresh-user run
was performed.

Environment: Windows PowerShell `5.1.26100.9711`, repository root
`C:\Users\johnn\Desktop\dqix modding`.

## 2. Requested suites: commands and results

Run from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixViewerCheckpoint.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixRomCheckpoint.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixMapSources.ps1
```

Results:

| Suite | Exit | Result | Log |
|---|---:|---|---|
| `Test-DqixViewerCheckpoint.ps1` | 0 | `Status=passed`, `Assertions=51` | `%TEMP%\opencode\review-viewer-checkpoint.log` |
| `Test-DqixRomCheckpoint.ps1` | 0 | `PASS: 48 checkpoint integrity checks` | `%TEMP%\opencode\review-rom-checkpoint.log` |
| `Test-DqixMapSources.ps1` | 0 | `Map source tests passed: 65 checks` | `%TEMP%\opencode\review-map-sources.log` |

The 65 map checks include the read-only map planner/receipt assertions; the
repair implementation itself was not reviewed here. The checkpoint/export
assertions within the suite passed.

## 3. Ranked findings

### B1 (must fix): ROM checkpoint fails open when a captured manifest disappears

`New-DqixRomCheckpoint.ps1:36-39` captures hashes for existing manifests, but
the final re-hash loop at `New-DqixRomCheckpoint.ps1:93-99` only processes a
name when `Test-Path` is still true:

```powershell
foreach ($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json','obg-sources.csv')) {
    $p = Join-Path $manifests $name
    if (Test-Path -LiteralPath $p) {
        if ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -cne $inputs[$name]) { throw 'Manifest changed during validation.' }
        $manifestList += [ordered]@{ Name = $name; SHA256 = $inputs[$name] }
    }
}
```

If a manifest is deleted after its initial capture and after its validation but
before this loop, it is silently skipped. The checkpoint is still written with
`Status='validated'`, `ArtifactValidated=$true`, and `Inputs` still containing
the old hash, while `Manifests` omits the file. This is an internally
inconsistent, fail-open checkpoint. The same path applies to `assets.csv`,
`occurrences.csv`, `candidates.csv`, `review.csv`, and `summary.json`, not only
maps. The non-additive viewer checkpoint does not have this specific hole: its
final loop hashes every captured path and would throw on a missing file.

Impact: the startup path enumerates `checkpoint.Manifests`; a checkpoint
written this way can start without the map index (or another required catalog
manifest) while claiming validation. `Inputs` is a repair receipt and is not a
substitute for `Manifests`.

Probe (temp fixture only): I used the retained synthetic fixture from the ROM
test at
`%TEMP%\opencode\dqix-checkpoint-tests-597859d6210847c1879ed14e85b1cd0f`,
replaced the map index with 268 valid 255x255/1024-tile OBGs to widen the
validation window, launched `New-DqixRomCheckpoint.ps1` in a separate process,
deleted `library\obg-sources.csv` after a delay, and inspected the output.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-rom-normal.ps1"
# NORMAL_MS=2865
# HAS_INPUT=<hash>
# HAS_MANIFEST=1

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-rom-race.ps1"
# RACE-HIT delay=1800 checkpoint input=True manifest=0
# delay=1800 exit= checkpoint input=True manifest=0
# RACE-HIT delay=2200 checkpoint input=True manifest=0
# delay=2200 exit= checkpoint input=True manifest=0
# RACE-HIT delay=2600 checkpoint input=True manifest=0
# delay=2600 exit= checkpoint input=True manifest=0
# delay=3000 exit= checkpoint input=True manifest=1
# delay=3400 exit= checkpoint input=True manifest=1
# RACE_HIT=True
```

The `exit=` field was not captured by that probe; the evidence is the written
`viewer-checkpoint.json` with `Inputs['obg-sources.csv']` present and no
`obg-sources.csv` entry in `Manifests`. The retained fixture's original index
was restored after the probe.

Minimal correction: freeze the manifest set. For every name captured in
`$inputs`, require the file still exists and re-hash it; throw if it vanished.
Also reject newly added manifest files or require `$manifestList.Count` to equal
the captured set. Add a deterministic regression for a captured manifest
missing at final re-hash (for example by factoring the final re-hash into a
helper that can be given a missing path, rather than relying on a timing race).

### B2 (must fix or explicitly reclassify): drive-relative/root-relative spellings are accepted as “legacy absolute”

The legacy branch in all three producers treats any `[IO.Path]::IsPathRooted`
path as a fully qualified path, strips `GetPathRoot`, and then calls
`Get-DqixLocalPath`:

- `Export-DqixMapSources.ps1:57-60`
- `New-DqixViewerCheckpoint.ps1:70-75`
- `New-DqixRomCheckpoint.ps1:66-71`

On Windows, `C:map0.obg` is “rooted” per `IsPathRooted` but is drive-relative;
`GetPathRoot` returns `C:`, the remaining `map0.obg` passes
`Test-DqixSafeRelativePath`, and `Path.GetFullPath` resolves it against the
process current directory. `\maps\map0.obg` behaves similarly against the
current drive. Containment is still checked, so this is not a demonstrated
escape outside the supplied data root, but acceptance depends on the process
current directory and is not the intended “fully qualified legacy absolute”
contract.

Probe (Export, temp fixture only): 268 valid 1x1 OBGs, row 0 inventory
`Path=C:map0000.obg`, with `[Environment]::CurrentDirectory` set to
`...\data\assets`:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-drive-relative.ps1"
# ACCEPTED drive-relative Path; row0 SourcePath=assets\map0000.obg
```

Without forcing the process current directory, the same input was rejected as
an escape; that is why the existing test passes. `Test-DqixViewerCheckpoint.ps1:127`
and `Test-DqixRomCheckpoint.ps1:96` include `C:map0.obg` in the bad-path list,
but they do not set the process current directory inside the source root, so
the assertion is a false positive for the intended spelling rejection.
`Test-DqixMapSources.ps1:127` does not include a drive-relative case at all.

Minimal correction: before stripping a root, require a fully qualified local
path such as `^[A-Za-z]:[\\/]` (and reject UNC/device syntax explicitly). Add
tests with `[Environment]::CurrentDirectory` set to the data root for
`C:map0.obg` and `\maps\map0.obg`; expect rejection in all three producers.

### B3 (bounded compatibility regression): `New-DqixObgCohort.ps1` still calls the viewer checkpoint without `SourceRoot`

`New-DqixObgCohort.ps1:88` writes an `obg-sources.csv` into the manifests
directory and line 96 calls:

```powershell
RunStage 'New-DqixViewerCheckpoint.ps1' @('-ManifestDirectory',$manifests,'-BaselineManifestDirectory',$BaseManifestDirectory,'-OutputDirectory',"$output\checkpoint")
```

No `-SourceRoot` is supplied. With the new gate at
`New-DqixViewerCheckpoint.ps1:50-52`, this now throws
`Map rows require an explicit prepared data SourceRoot.` In addition, the
index is produced by `Get-DqixObgCandidates.ps1:45-50`, which passes through
`$record.Path` and emits only the admitted OBG subset, so it is unlikely to
meet the new 268-row minimap contract. This script is not in
`dqix-release-files.json` and is not referenced by the three tests, so it is
not on the release path, but it is a checked-in caller that is now broken.

Correction: either update the caller with the prepared data root and a
conforming 268-row index, or give the OBG-subset workflow a distinct checkpoint
schema/producer. If the script is obsolete, remove or document it rather than
leaving a latent break.

### B1b (fix with B1): viewer additive branch can omit a deleted map index

The additive dispatch at `New-DqixViewerCheckpoint.ps1:99-106` checks the map
index hash once before invoking `New-DqixAdditiveCheckpoint.ps1`. The delegated
producer builds its `Manifests` list with a `Test-Path` guard, so a map index
deleted after the line 101 check but before that producer hashes it can be
omitted. The viewer then writes the additive checkpoint without a map manifest
entry. This is the same fail-open shape as B1 and was not separately probed.
After the additive producer returns, re-hash the map index and require it still
matches `$inputs[$mapIndex]`, and require `obg-sources.csv` to be present in
`Manifests` whenever it was present in `Inputs`.

## 4. Verified positives

These are implemented and exercised by the passing suites:

- Explicit prepared-data `SourceRoot` is required when `obg-sources.csv` is
  present: `New-DqixViewerCheckpoint.ps1:50-52`,
  `New-DqixRomCheckpoint.ps1:46-48`; tests at
  `Test-DqixViewerCheckpoint.ps1:102` and `Test-DqixRomCheckpoint.ps1:71`.
- Exactly 268 rows are required: `New-DqixViewerCheckpoint.ps1:54-55`,
  `New-DqixRomCheckpoint.ps1:49-50`; tests with 267 rows.
- `Source`, and `Id`/`OriginalId` when present, are non-empty and distinct:
  `New-DqixViewerCheckpoint.ps1:60-67`,
  `New-DqixRomCheckpoint.ps1:55-63`.
- Resolved source paths are distinct under `OrdinalIgnoreCase`:
  `New-DqixViewerCheckpoint.ps1:79`,
  `New-DqixRomCheckpoint.ps1:75`. The tests cover identical paths and
  case/separator variants.
- Source bytes are read once, hashed, and parsed from that same byte array:
  `New-DqixViewerCheckpoint.ps1:83-88`,
  `New-DqixRomCheckpoint.ps1:77-82`. The local export parser
  (`Export-DqixMapSources.ps1:32-48`) matches `DqixObg.Read` semantics for
  mode, dimensions, count, exact length, palette bank 0, and tile-index bounds.
- Native layout fields and offsets are compared to the parsed OBG:
  `New-DqixViewerCheckpoint.ps1:88-96`,
  `New-DqixRomCheckpoint.ps1:82-90`. Malformed length/mode/dimensions/count/
  palette-bank/tile-index cases are rejected in all three suites.
- Contained legacy absolute paths are accepted; outside/traversal spellings are
  rejected (`Test-DqixViewerCheckpoint.ps1:131`,
  `Test-DqixRomCheckpoint.ps1:100`). Device names and ADS are rejected by the
  `DqixWorkspace.ps1:57-66` helper; reparse-point ancestors are rejected by
  `Get-DqixLocalPath`/`DqixPreparationFiles`. The suites exercise
  NUL/COM/CONIN$/ADS/junction cases.
- Export writes workspace-relative `SourcePath` and a fresh-output-only index;
  `Test-DqixMapSources.ps1:85` verifies the relative, hash-bound row and
  `:88` verifies the two-file output set.
- 8.3 short-name aliases are canonicalized by `Path.GetFullPath` and rejected
  as duplicate resolved paths. Probe:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-short-alias.ps1"
# LONGDIR=...\prepared-assets-long-directory
# SHORTDIR=...\PREPAR~1
# SAME_FILE=True
# REJECTED: Map inventory contains duplicate resolved source paths.
```

## 5. Additional low-severity observations

- `Export-DqixMapSources.ps1:102` computes `InventorySHA256` after the rows
  were imported. A concurrent inventory rewrite can bind the new hash to rows
  read from the old bytes. The source bytes themselves are hashed/parsed from
  one array, so the source contract is not affected. Hashing the inventory
  bytes once and using that same snapshot for both import and summary would
  close the receipt gap.
- `Export-DqixMapSources.ps1:26-27` and
  `New-DqixViewerCheckpoint.ps1:32-33` use `GetFullPath`/`Test-Path` for the
  output directory, while `New-DqixRomCheckpoint.ps1:30` uses
  `Assert-DqixFreshOutput`. A non-existing output under a reparse-point parent
  is not rejected by the first two. This is an output-safety inconsistency, not
  a source-containment finding.
- Test gaps: no 269-row case; no drive-relative case with the process current
  directory inside the source root; no concurrent manifest deletion; no
  additive-branch deletion. These are the regressions that would have caught
  B1, B1b, and B2.
- Hardlink aliases are distinct path strings and are not detected as duplicate
  paths. That is consistent with the literal “distinct resolved source paths”
  requirement but means 268 distinct path strings can still refer to fewer
  underlying files. This is a residual path-identity limitation, not a
  demonstrated contract violation.

## 6. Explicit corpus/provenance limitation

The supplied inventory remains the label-to-file authority. The implementation
proves that 268 rows are internally consistent: distinct `Source` and
`Id`/`OriginalId` (when present), distinct resolved paths, source hashes equal
to the current bytes, and native OBG layout equal to the parsed bytes. It does
not prove that those rows are the complete authoritative minimap corpus, and it
does not detect a path+hash pair swapped under a label. That requires an
independent extraction authority or corpus-membership index that is not present
here. The passing synthetic suites are not corpus proof, and this review does
not certify verified corpus membership.

## 7. Bounded technical disposition

The checkpoint corrections are substantively implemented: the explicit map
`SourceRoot` gate, 268-row/identity/path checks, same-bytes hash and native
layout validation, contained legacy paths, and device/ADS/reparse rejection all
exist and the three requested suites pass 51/48/65. I would keep the work.

I do not accept the checkpoint correction as complete yet. B1 is a reproducible
fail-open integrity defect in the ROM checkpoint producer; B1b is the same
shape in the additive viewer path. B2 makes the “rooted path” test claim false
under a data-root process current directory, although it did not demonstrate a
containment escape. B3 is a bounded, non-release-path caller regression. These
should be corrected or explicitly dispositioned before the checkpoint
correction is treated as complete, then the three suites and the targeted
probes should be rerun. Integrated acceptance, fresh preparation, release, and
external human/DPI gates remain outside this review and are not claimed.
