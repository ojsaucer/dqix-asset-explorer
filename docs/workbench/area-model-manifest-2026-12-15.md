# Automatic AREA_MODEL_MANIFEST (2026-12-15)

Status: implemented in `4da485b` and merged at `bd7d3d8`, 2026-12-15. Preparation
and startup build `AREA_MODEL_MANIFEST` in C#. The manual
`Get-DqixAreaModelManifest.ps1` script is no longer required; it remains an
optional wrapper around the same C# analyzer.

## Where it runs

`DqixAreaModelManifestBuilder.Ensure` in `DqixAreaModelManifest.cs` reads the
prepared map tree at `UNPACKED\data\data\map` and writes the manifest at the
workspace path `<workspace>\AREA_MODEL_MANIFEST` by default:

- called from `PrepareService.cs` when preparation completes;
- called from `StartupService.cs` when a prepared workspace opens;
- skipped when no `UNPACKED\data\data\map` folder exists;
- refuses an output path inside the unpacked original inputs;
- honors `DQIX_AREA_MODEL_MANIFEST` when it names another output folder.

The output holds `dqix-area-model-manifest.json`,
`dqix-area-model-manifest-summary.json`,
`dqix-area-model-manifest-source.json`, and hash-receipted `areas/<area>.json`
slices. An existing manifest is reused only when its source stamp and slice
receipts match the current map source snapshot; otherwise it is rebuilt into a
temporary folder and the previous output is kept until the new one is complete.
A complete output has no `INCOMPLETE.txt`.

## Current full-survey counts

Source: workspace manifest at
`C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\AREA_MODEL_MANIFEST`,
built `2026-12-15T11:10:33.9950297Z`, from the code at `bd7d3d8` (`4da485b`).
Values are from `dqix-area-model-manifest-source.json` and
`dqix-area-model-manifest-summary.json`.

| Field | Value |
| --- | ---: |
| `.amdj` archives | 669 |
| `.ambl` archives | 681 |
| Areas surveyed | 669 |
| Supported areas | 661 |
| Blocked areas | 8 |
| Declarations | 5,341 |
| Declared models | 4,096 |
| Declared packages | 112 |
| Declared collisions | 1,133 |
| Stored models | 4,328 |
| Declared stored models | 4,206 |
| Unattached models | 122 |
| Unique model hashes | 4,272 |
| Shared model hashes | 47 |
| Placement records `0x6f` | 5,651 |
| Placement pairs `0x73` | 2,301 |
| Placement total | 7,952 |

The eight blocked areas are `B01M73`, `B01M75`, `B02M02`, `B04M03`, `B08M03`,
`D17M04`, `F21` and `H07`.

## F20 bank alias and map links

F20's BMBL declares the bank `F020M00T1`; its AMBL stores the bank as
`F20M00T1.nsbtx`. The unique leading-zero alias is resolved and recorded in the
manifest. In `areas/F20.json` the bank record has:

- `Name`: `F020M00T1`
- `StoredName`: `F20M00T1`
- `Aliased`: `true`
- `Stored`: `true`
- `Signature`: `BTX0`

Exact stored names win over aliases. Zero or multiple alias matches stay blocked
with the missing or ambiguous bank named; no other alias is guessed. This changes
the blocked-area count from 9 to 8 and moves F20 to a supported 3D map link.

`Test-DqixMapAreaNavigation.ps1` asserts the resulting map coverage over all 268
OBG sources: 24 `ui-only`, 240 `3d-preview`, 2 `choose-variant` and 2
`blocked-3d` (`D17M04`, `F21`). F20 is a supported 3D link through the recorded
alias.

## Checks

- `Test-DqixAreaModelManifest.ps1` covers the analyzer, the F20 alias, unique
  alias selection, ambiguity refusal, the automatic builder, reuse and source
  integrity. The full survey log `manifest-full-final2.log` reports 220 checks
  and the 669-archive survey with 8 blocked areas.
- `Test-DqixMapAreaAutoSelectReal.ps1` includes automatic builder build/reuse
  checks and F20 alias loading.
- `Test-DqixAreaModelManifest.ps1` is a ROM-free gate suite; the real-workspace
  `Test-DqixMapAreaAutoSelectReal.ps1` is a separate `real-checkpoint` suite.

The build and reuse times printed by the builder are not recorded in the
repository or in pipeline output, so no timing is published here. The
`EnsureResult.Milliseconds` value is available in the preparation or startup
log when a run writes it.
