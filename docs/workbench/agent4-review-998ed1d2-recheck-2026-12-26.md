# Agent 4 review of the six defects and coverage measurements

Reviewed release `1c295125ba4a74df20cab0e7c441fc2042285218` on 2026-12-26.
The original review covered `998ed1d2`. Between those revisions there was no change
under [src/DqixDesktop](../../src/DqixDesktop). The coverage files did change.
All line references below use 1c29512 except where the older revision is named.

## Test results

Windows PowerShell 5.1, STA, temporary synthetic files and off-screen controls.
Run from the repository root in a new process.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1
```

[The harness](../../tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1) exited 1.
All 12 existing tests passed, including corrected test 1.3. Nine new tests failed
against the reviewed product. Each requires the corrected behavior. There were no skips
in these 21 cases. The separate clean portable test was syntax checked only.

| Finding | Verdict | Red tests | Evidence |
| --- | --- | --- | --- |
| A | Confirmed | A | Real staging, extraction and guarded export with separate roots |
| B | Confirmed | B.single, B.batch | Successful controls followed by false provenance on unchanged ROM |
| C | Confirmed | C | Missing-index control, desktop compile list and host call sites |
| D | Confirmed | D | Forced startup ordering with one readable synthetic NARC |
| E | Confirmed by source | E.map, E.prepare | UI thread waits and child arguments |
| F | Confirmed | F.single, F.batch | Windows rename fault and zero-write batch on pre-existing empty folders |

## A. Equipment selected-set export

[Program.cs 925-929](../../src/DqixDesktop/Program.cs#L925-L929) configures the runtime root.
[PrepareService.cs 65-82](../../src/DqixDesktop/Preparation/PrepareService.cs#L65-L82)
creates a ROM-scoped build. [StartupService.cs 134-147](../../src/DqixDesktop/Workspace/StartupService.cs#L134-L147)
gives that build to ModelOptions. [StageExternalMember 4687-4690](../../src/DqixDesktop/DqixTextureViewer.cs#L4687-L4690)
delegates to [StageMember 3278-3288](../../src/DqixDesktop/DqixTextureViewer.cs#L3278-L3288),
which prefers runtime Staging. [MaterializeRow 1003-1020](../../src/DqixDesktop/Shell/AllFilesPage.cs#L1003-L1020)
can write there. [ExportEquipmentSet 9585-9619](../../src/DqixDesktop/DqixTextureViewer.cs#L9585-L9619)
then passes the build as the source root to [ExportRaw 321-332](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L321-L332).

Test A bypassed the folder picker, read the root argument from the handler and used the
real helpers. The staged member hash matched. The export threw
`Raw export refused: the source is outside the workspace root.`
The [existing test 588-603](../../scripts/Test-DqixMonsterSemanticViews.ps1#L588-L603)
substitutes a delegate that records the list. It never calls the production exporter.
The raw guard is enforcing its contract. The caller supplied the wrong root.

## B. Member identity and converted exports

I ran the original fixture helper and separately read the resulting NDS file in Python.
The FAT offset at 0x48 was 512. The first FAT pair was [1024,1088). I checked that the
slice was exactly bytes 0 through 63 before hashing it with hashlib.

| Bytes | SHA-256 |
| --- | --- |
| Whole ROM, 1,088 | `9227717f043410f49da0a97bf95dd80851ff2bbd406ae5e19d2c5504009789f4` |
| Member, 64 | `fdeab9acf3710362bd2658cdc9a29e8f9c757fcf9811603a8c447cd1d9151108` |

The review was right. The original [helper 48-77](../../tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1#L48-L77)
returns the whole-file digest. The original 1.3 used that value in both fields.
I corrected the same error in 1.1, 1.4 and 3.3. [Test 1.3](../../tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1#L291-L344)
now checks the actual SourceSHA256 field on the result and in parsed provenance.

[Both negative cases](../../tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1#L346-L388)
use a positive control, then reload the same ROM and inventory with only the expected
member digest changed to the whole-ROM hash. The matching controls wrote the correct
member hash. Both mismatches returned pass and wrote member.c and provenance.json
with the wrong SourceSHA256. The batch recorded Written=1, Refused=0, Failed=0.
The new tests require refusal, a hash diagnostic and no output files.

[AllFilesPage.cs 2778-2818](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2778-L2818)
checks ROM identity and member length. [Single 2838-2841](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2838-L2841)
and [batch 2926-2928](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2926-L2928)
pass the inventory digest through. [DqixCovGapExports.cs 1379](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1379)
trusts a nonempty supplied value and [line 1416](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1416)
writes it into provenance.

## C. Clean portable name index

[DqixDesktop.csproj 18](../../src/DqixDesktop/DqixDesktop.csproj#L18) disables automatic
source inclusion. [Lines 127-155](../../src/DqixDesktop/DqixDesktop.csproj#L127-L155)
include Data and Shell but omit both Semantic generator files. The [release list 16](../../data/dqix-release-files.json#L16)
includes consumers. The [standalone builder 22-34](../../scripts/Build-DqixSemanticIndex.ps1#L22-L34)
compiles the generator and calls Run. I found zero such calls in the desktop host.
The clean-folder control returned missing from [DqixSemanticIndex.cs 235-249](../../src/DqixDesktop/Data/DqixSemanticIndex.cs#L235-L249).
[Equipment page 529-561](../../src/DqixDesktop/Shell/DqixEquipmentItemPage.cs#L529-L561)
clears the rows on load failure. The viewer loads both pages at
[9485](../../src/DqixDesktop/DqixTextureViewer.cs#L9485) and [9543](../../src/DqixDesktop/DqixTextureViewer.cs#L9543).

[Verify-Agent4PortableSemanticIndex.ps1](../../tests/agent4/Verify-Agent4PortableSemanticIndex.ps1)
is a separate acceptance test for an approved real-ROM preparation. Supply -PortableExe,
-RomPath and a new -TestRoot outside the checkout. It copies only the existing executable,
uses an empty workspace, runs -Prepare with -NoOpen and then -StartupProbe, and checks the
checkpoint's own index, manifest, ROM identity, file hash, counts and English names.
It calls no repository builder. I did not launch the executable or start a fresh preparation.

## D. Member index race

[Viewer 7733-7735](../../src/DqixDesktop/DqixTextureViewer.cs#L7733-L7735) starts an
asynchronous scan and immediately requests the index. [Browser 1296-1342](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L1296-L1342)
applies the entries later. [Lines 1480-1508](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L1480-L1508)
compute the package count, fingerprint and snapshot first, and
[1540-1543](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L1540-L1543) save the result.

With the browser handle created, I delayed pumping UI messages until after both startup
calls. The real archive reader confirmed one member. Startup indexed zero and saved a
header with zero packages, members and failures. It loaded successfully against its own
empty snapshot. It was refused against the completed catalog's one-package fingerprint.
A second explicit request after the scan indexed one member. The count check works for
the snapshot it gets. The first snapshot is premature.

## E. Blocking window paths

The map click handlers at [DqixAreaScenes.cs 4027-4045](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L4027-L4045)
call [ExportSceneTo 3994-4000](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L3994-L4000)
and [ExportGeometryTo 3956-3962](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L3956-L3962)
synchronously. [Both viewer delegates 6715-6740](../../src/DqixDesktop/DqixTextureViewer.cs#L6715-L6740)
use CancellationToken.None and immediately wait on Task.Run via GetAwaiter().GetResult().

[OpenPreparationDialog 9049-9073](../../src/DqixDesktop/DqixTextureViewer.cs#L9049-L9073)
passes -Prepare without -NoOpen and waits for child exit. On success
[Program.cs 1118-1124](../../src/DqixDesktop/Program.cs#L1118-L1124) can fall through to
[Application.Run 1313](../../src/DqixDesktop/Program.cs#L1313). This can extend the wait
through the second viewer's lifetime. Both checks are source contracts. I did not time a
live window or run Blender.

## F. Destination ownership

[Single export 1428-1452](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1428-L1452)
deletes an existing empty target before the move. I held the temporary directory open
without delete sharing. The move failed with a sharing violation, the result was refused
and the pre-existing target was gone. [Synchronous batch 2881-2889](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2881-L2889)
calls [cleanup 2975-2983](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2975-L2983)
without tracking ownership. One unsupported row gave 0 written, 1 refused, 0 failed
and removed the selected folder. [Async 3024-3053](../../src/DqixDesktop/Shell/AllFilesPage.cs#L3024-L3053)
does not call that cleanup. I make no equivalent deletion claim for async export.

## Measurement 1. Confirmed

I joined the [scoped manifest](manifests/preview-completion-scoped-2026-12-26.csv) to the
[checked-in ledger](coverage-ledger.csv) by resource ID and checked the content hashes.
Across 104,031 ledger rows I counted 94,690 preview=yes and 27,042 proof_visible_geometry=yes.
All 126 partial BCFG tables have reader_partial, proof_visible_geometry=yes and
geometry_rendering=yes. Excluding only those tables leaves 26,916 geometry flags.
This subtraction does not establish that every remaining flag is a mesh. The
[summary 128](coverage-ledger-summary.md#L128) also includes bitmap renders.

[Probe 702-705](../../tests/coverage/DqixPreviewCompletionProbe.cs#L702-L705) renders a
table bitmap. [Builder 1501](../../ci/Build-DqixCoverageLedger.ps1#L1501) maps that kind to
geometry=no, but [1510](../../ci/Build-DqixCoverageLedger.ps1#L1510) maps partial scope
to yes and [1774-1776](../../ci/Build-DqixCoverageLedger.ps1#L1774-L1776) checks scope first.
The [mesh path 70-83](../../tests/coverage/DqixPreviewCompletionProbe.cs#L70-L83)
requires the renderer flag and visible pixels.

| Output field | BCFG [manifest 4963](manifests/preview-completion-scoped-2026-12-26.csv#L4963), [ledger 26952](coverage-ledger.csv#L26952) | Mesh [manifest 836](manifests/preview-completion-scoped-2026-12-26.csv#L836), [ledger 2119](coverage-ledger.csv#L2119) |
| --- | --- | --- |
| resource_id | fat:5340!7 | fat:1132!13 |
| status / scope | pass / partial | pass / visible_geometry |
| preview_kind | bcfg-clip-name-table-partial | native-nsbmd-geometry-visible-flat-render |
| output_count | 4 | 10 |
| output_sha256 | `4addae98d62a6728d462e14e860f4453db7ac4f76ac1698ad2b3f783376f1d4b` | `8cab13ff14770e71cef6ee871f433920c56c3ce7c2de74d049d104b113c68721` |
| preview_state / pixel_state | reader_partial / rendered | geometry_only_flat_shaded / rendered |
| width x height / non_background_pixels | 960 x 540 / 518400 | 96 x 96 / 3006 |
| proof_reader_evidence | partial | no |
| proof_visible_geometry / geometry_rendering | yes / yes | yes / yes |
| proof_material_binding / proof_animation_playback | not_verified / not_verified | no / no |
| proof_gui_opening | not_verified | not_verified |

## Measurement 2. Not confirmed on 1c29512

At 998ed1d2 the builder defined 48 fields while the verifier and CSV had 38.
At 1c29512, the [builder header 1547-1560](../../ci/Build-DqixCoverageLedger.ps1#L1547-L1560),
[verifier expectation 156-169](../../tests/coverage/Verify-DqixCoverageLedger.ps1#L156-L169)
and [CSV header](coverage-ledger.csv#L1) match by name and order, all 48 columns.
I checked every data row for width. A fresh header would pass the
[verifier's count and order checks 356-359](../../tests/coverage/Verify-DqixCoverageLedger.ps1#L356-L359).
I did not regenerate the ledger or assert that an ungenerated file passes all content checks.
