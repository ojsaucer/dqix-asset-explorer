# Checkpoint correction re-review

Date: 2026-10-20  
Reviewer: independent read-only re-review (not author of the changes)  
Scope: the B1/B1b/B2/B3 corrections in `New-DqixRomCheckpoint.ps1`,
`New-DqixViewerCheckpoint.ps1`, `New-DqixAdditiveCheckpoint.ps1`,
`Export-DqixMapSources.ps1`, `New-DqixObgCohort.ps1`, and the three targeted
tests. Repair transaction/recovery and acceptance/performance are out of scope
and were not re-reviewed.

## 1. Method and tree

Reviewed the uncommitted working tree as-is. No production script, test, or
retained fixture was edited. The only repository write is this report. Probes
were written under `%TEMP%\opencode\rereview-probes` and wrote only fresh temp
trees. The retained ROM fixture from the suite run was copied before use; the
retained copy was not modified. No GUI, full workbench acceptance, ROM
extraction/preparation, release, or clean-room run was performed.

Environment: Windows PowerShell `5.1.26100.9711`, repository root
`C:\Users\johnn\Desktop\dqix modding`. Long temp paths in quoted probe output are
abbreviated with `...`; full probe output is in
`%TEMP%\opencode\rereview-probes\p1.log` through `p7.log`.

## 2. Suites: commands and results

Run from the repository root, each in a fresh process:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixViewerCheckpoint.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixRomCheckpoint.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixMapSources.ps1
```

| Suite | Exit | Result | Log |
|---|---:|---|---|
| `Test-DqixViewerCheckpoint.ps1` | 0 | `Status=passed`, `Assertions=56` | `%TEMP%\opencode\rereview-viewer.log` |
| `Test-DqixRomCheckpoint.ps1` | 0 | `PASS: 53 checkpoint integrity checks` | `%TEMP%\opencode\rereview-rom.log` |
| `Test-DqixMapSources.ps1` | 0 | `Map source tests passed: 67 checks` | `%TEMP%\opencode\rereview-maps.log` |

These match the counts claimed in `correction-progress.md` (56/53/67). All eight
in-scope scripts parse with zero errors, and `New-DqixObgCohort.ps1` now has a
mandatory `SourceRoot` parameter.

## 3. Verification of the assigned corrections

### B1 — ROM frozen manifest set: fixed

`New-DqixRomCheckpoint.ps1:97-109` now iterates the captured set, requires each
captured file to still be a leaf, re-hashes it, throws on a new file among the
six manifest names, and requires the list count to equal the captured count. A
deterministic probe that deletes a different captured manifest (`review.csv`,
not the suite's `summary.json`) on its first hash produced:

```text
P1 review_hashes=1 review_exists=False output_exists=False
P1 message=Manifest disappeared during validation: review.csv
```

The checkpoint output directory was not created, so no partial validated
checkpoint was written. B1 is closed for the six-name manifest set.

### B1b — additive map binding: fixed for deletion

`New-DqixAdditiveCheckpoint.ps1:5-10` captures the manifest set, `:28-31`
requires the caller's expected map hash to be present and equal, and `:32-46`
re-hashes the frozen set. `New-DqixViewerCheckpoint.ps1:110-114` additionally
requires the delegated `Manifests` to contain `obg-sources.csv` and re-hashes the
index after delegation. A direct producer probe with a captured hash and a
missing index produced:

```text
P2 missing-index message=Expected map index disappeared during additive checkpoint validation.
P2 missing-index output_exists=False
P2 positive-control status=validated manifests=summary.json
```

The deletion window identified by B1b is closed. A different, still-open window
is finding R1 below.

### B2 — strict fully qualified legacy paths: fixed

All three producers now require `^[A-Za-z]:[\\/]` before stripping the root:
`Export-DqixMapSources.ps1:57-64`, `New-DqixViewerCheckpoint.ps1:70-76`,
`New-DqixRomCheckpoint.ps1:66-72`. An independent probe with
`[Environment]::CurrentDirectory` set to the data root produced:

```text
B2 drive-relative CWD=data-root ok=True message=Map source path must be a fully qualified local drive path.
B2 root-relative CWD=data-root ok=True message=Map source path must be a fully qualified local drive path.
B2 forward-slash absolute (positive) ok=True message=NO-ERROR
B2 UNC spelling ok=True message=Map source path must be a fully qualified local drive path.
B2 device spelling ok=True message=Map source path must be a fully qualified local drive path.
B2 269 rows ok=True message=Expected a 268-source minimap OBG inventory; found 269.
```

The forward-slash absolute spelling is still accepted, and drive-relative,
root-relative, UNC, and `\\?\` spellings are rejected. The data-root-CWD
assertions added to the viewer, ROM, and map-source tests are meaningful for the
legacy branch because those paths are resolved with .NET `GetFullPath`.

### B3 — cohort caller: only partially fixed

`New-DqixObgCohort.ps1:15` requires `SourceRoot`, `:31` resolves it, `:32`
enforces 268 index rows, and `:104` passes `-SourceRoot` to the viewer
checkpoint. However, the cohort's own source-identity check at `:43` still
hashes the index row's `SourcePath` as given:

```powershell
(Get-FileHash $source.SourcePath -Algorithm SHA256).Hash -ine $source.SourceSHA256
```

The current public exporter writes workspace-relative `SourcePath` values
(`Export-DqixMapSources.ps1:68,77`). `Get-FileHash` resolves a relative path
against the PowerShell current location, not `SourceRoot`, so the cohort fails
when launched from anywhere except the data root. Probe:

```text
P5 location=probe-root message=Cannot find path 'C:\Users\johnn\AppData\Local\Temp\opencode\rereview-cohort-b5eb175d4e2b46e6b4cfdad93fe7aaf6\assets\map0000.obg' because it does not exist.
P5 output_written=False
P5 same-relative-path under data-root location=F0274E285767481C16E6F7081DF0F252FEF3BF406CA721EC44A9F180EE93EFAC
P5 location=data-root message=OBG stage failed: Set-DqixCandidateContext.ps1 (1)
P5 language-evidence written=True
```

With the location set to the data root the same index passes `:43` and reaches
`:57` (`language-evidence.json` written); the later stage failure is a probe
artifact (the synthetic candidate directory has no `candidates.csv`). The
deterministic difference is the process location. The cohort also never checks
that the indexed sources are inside `SourceRoot`; that containment is only
enforced later by the checkpoint. B3 is therefore parse-checked and
root-passing, but not functionally correct for the relative index shape the
exporter produces.

## 4. Ranked remaining findings

### R1 (Medium-High, fail-open): additive early dispatch can admit an unvalidated map index

`New-DqixViewerCheckpoint.ps1:22-26` decides whether a checkpoint is
map-bearing with a single `Test-Path` before delegating. If `obg-sources.csv`
appears after that check, `New-DqixAdditiveCheckpoint.ps1:7-10` captures it and
writes it into `Manifests` with no 268-row check, no per-row hash/native-layout
check, no containment check, and no explicit `SourceRoot`. Probe with a
one-row index whose `SourcePath` is `..\..\outside.obg`:

```text
P6 status=validated artifact=True map_in_manifests=True manifests=summary.json,obg-sources.csv
P6 dataWorkspace_property=False
P6 result_type=OrderedDictionary mapRows_on_disk=1
```

The resulting checkpoint is `Status=validated` and carries the bogus map
manifest. Startup verifies the file hash but not the 268-row/containment
contract, so this is the same fail-open class as B1b in the opposite direction.
The early branch also returns before the output containment checks at
`New-DqixViewerCheckpoint.ps1:32-37`, so the delegated producer's only output
guard is its own freshness test (pre-existing behavior). Minimal correction:
make the map-bearing decision once and pass an explicit "maps were absent"
marker to the producer, or re-check the index immediately before delegation and
reject if it appeared; alternatively always run the map validation when the
producer captured `obg-sources.csv`.

### R2 (Medium, incomplete B3): cohort ignores `SourceRoot` for index hashing

See section 3, B3. `New-DqixObgCohort.ps1:43` should resolve `SourcePath`
against the resolved `SourceRoot` (or require fully qualified paths and reject
relative ones) before hashing, and should reject a source outside `SourceRoot`
at that point. This is deterministic, but the script is a development caller
outside `dqix-release-files.json`, so the blast radius is bounded.

### R3 (Medium, fail-open): viewer non-additive path does not reject a map index that appears

`New-DqixViewerCheckpoint.ps1:49-52` captures the map index only when
`Test-Path` is true at that moment. The final loop at `:200-207` re-hashes only
captured paths, so an index created after line 50 is omitted from a
`Status=validated` checkpoint. Probe (index present on disk, first `Test-Path`
for it hidden once):

```text
P4 status=validated artifact=True map_in_manifests=False map_on_disk=True manifests=assets.csv,occurrences.csv,candidates.csv,review.csv,summary.json
P4 written=True
```

The viewer then starts without maps and without an error, which is a silent
feature loss rather than a rejection. The ROM producer already has the
corresponding "appeared" check (`New-DqixRomCheckpoint.ps1:105-107`); the viewer
non-additive branch should have the same check for `obg-sources.csv`.

### R4 (Low, pre-existing): viewer occurrence `ImagePath` accepts a reparse-point ancestor

`New-DqixViewerCheckpoint.ps1:151-152` uses `[IO.Path]::GetFullPath` and a
prefix test for the approved native image, while the ROM producer's
`Assert-DqixCatalogIntegrity` resolves the same field through
`Get-DqixLocalPath` and rejects reparse ancestors. Probe with a junction under
the source root pointing at an outside copy of the same PNG:

```text
P7 viewer status=validated approvedImages=1 imagePath_through_junction=...\linked\native.png
P7 Get-DqixLocalPath message=... "Reparse-point path rejected: ...\linked"
```

The pixels must still match the canonical asset, so this is a read-containment
inconsistency, not a demonstrated integrity break. It predates the B1/B1b/B2/B3
corrections and is listed for completeness, not as a B-fix regression.

### R5 (Low, inspection only): failed additive post-check can leave a validated-looking file

`New-DqixAdditiveCheckpoint.ps1:64` writes `viewer-checkpoint.json` before the
viewer's post-delegation checks at `New-DqixViewerCheckpoint.ps1:110-114`. If one
of those checks throws (index changed/disappeared after the producer's capture),
the output directory still contains a `Status=validated` checkpoint. Startup
re-verifies the manifest hashes, so this is artifact litter rather than a
demonstrated fail-open; no probe was run for this case.

### Test-gap note

The suites do not cover: a 269-row index in the viewer/ROM producers, the
"appeared" direction in the viewer non-additive branch (R3), the early-dispatch
appearance window (R1), or a functional cohort run with the relative exporter
index (R2). The B1b regression covers the producer's expected-hash binding, but
not the viewer's post-delegation checks. These gaps are why the three passing
suites do not close R1-R3.

## 5. Explicit source-label provenance limitation

The supplied inventory remains the label-to-file authority. The corrected
producers prove internal consistency: 268 rows, distinct `Source` and
`Id`/`OriginalId` where present, distinct resolved paths, source bytes hashed and
parsed from the same array, native OBG layout equal to the parsed bytes, and
containment inside the supplied data root. They do not prove that the inventory
is the complete authoritative minimap corpus, and they cannot detect a
path+hash pair swapped under a label. No independent extraction authority or
corpus-membership index was consulted. The suites and probes are synthetic and
are not corpus proof; this re-review does not certify source-label provenance.

## 6. Disposition

The assigned corrections are substantively in place: B1 and B2 are closed, B1b
is closed for the deletion window, and B3 is parse-checked, root-passing, and
268-row-gated but still location-dependent at `New-DqixObgCohort.ps1:43`.

I would keep the work, but I would not treat the checkpoint correction as fully
complete while R1 (additive early-dispatch fail-open) and R2 (cohort ignores
`SourceRoot` for hashing) remain. R3 is the same fail-open class as B1 and
should be closed at the same time. R4 and R5 are low-severity residuals.
Integrated acceptance, fresh preparation, release, and human/DPI gates remain
outside this review and are not claimed.

## 7. Post-review correction (owner, final bytes)

R1 and R3 are closed by removing the viewer's early additive dispatch and by
failing closed if a map index appears during validation; the additive delegation
also binds the captured map hash. R2 is closed by resolving both relative and
fully qualified legacy `SourcePath` values against the explicit `SourceRoot` and
checking containment. `Test-DqixViewerCheckpoint.ps1` (56),
`Test-DqixRomCheckpoint.ps1` (53), `Test-DqixMapSources.ps1` (67) and
`Test-DqixObgIntegration.ps1` (`FailedTests = {}`) pass. R4/R5 remain documented
low-severity residuals; source-label provenance remains unverified by design.
