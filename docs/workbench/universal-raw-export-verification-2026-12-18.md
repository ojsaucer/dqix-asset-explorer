# Universal raw-export verification, 2026-12-18

Agent 1 (Universal Raw Export), branch `work/agent1`, starting from canonical
`release/v1.0-integration` `8d0a2886` (which contains `9b3d60b`).

This evidence proves byte-identical raw export for **96,568 / 96,568** non-gap resource
occurrences in the canonical 104,031-row universal inventory. No sampling was used.

## Canonical inputs

- Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  (71,842,366 bytes, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`,
  104,031 rows, 27 families, 96,568 non-gap rows, 7,463 unreferenced gap rows).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
  (268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`).
- Workspace (read only): `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.
- Probe: `tests/agent1/Verify-DqixUniversalRawExport.ps1` with helper
  `tests/agent1/DqixUniversalRawExportVerifier.cs`.

The script validates the inventory SHA-256 and ROM SHA-256 against the canonical values
above before it exports anything.

## Result

| Measure | Rows | Result |
| --- | ---: | --- |
| Inventory rows | 104,031 | loaded and indexed; no duplicate ResourceId |
| Non-gap denominator | 96,568 | 100% attempted |
| Raw export attempted | 96,568 | through `DqixAllFilesStore.ExtractSingle` to disk |
| Passed (size + fresh saved-file SHA-256 equal inventory) | 96,568 | **96,568 / 96,568 (100%)** |
| Failed | 0 | none |
| Refused | 0 | none |
| Skipped | 0 | no item was skipped or counted as passed |
| Bytes exported / read back from disk | 535,450,876 | equal to the sum of inventory `Size` for non-gap rows |
| Gap rows (excluded from denominator, not gap-exported here) | 7,463 | remain visible with named reason |

Every non-gap row was exported as its own occurrence to a temporary staging folder outside
the workspace, re-opened from disk with a fresh SHA-256, compared with the inventory `Size`
and `SHA256`, and removed after hashing. The manifest records the saved-file SHA-256 for
each occurrence; all 96,568 match the inventory SHA-256.

## Deliverables and file hashes

Committed under `docs/workbench/agent1-raw-export-2026-12-18/` (Agent 1 paths; the shared
canonical coverage ledger was not edited):

| File | Rows | Bytes | SHA-256 |
| --- | ---: | ---: | --- |
| `universal-raw-export-manifest-2026-12-18.csv` | 96,568 + header | 25,223,860 | `5a8cd6251967de7a7269d6b6aa1b6e307def60694465ac782526c594680b5534` |
| `universal-raw-export-summary-2026-12-18.json` | machine summary | 26,097 | `e5268c5ca9e29e7abf95ab20ffa0b6ba892a4c1711190c7550b36048ce034462` |
| `universal-raw-export-failures-2026-12-18.csv` | header only (0 failed/refused) | 172 | `f539ef8729c26843ebc4073b0c1209741d440973d347922941a29d82a401d4f4` |
| `universal-raw-export-families-2026-12-18.csv` | 27 families | 1,266 | `903fce5846d91abb5871ec5c59d7a0d93b96694dbde92ce1accad02f1b579e6f` |

Manifest columns: `occurrence_id, source_path, family, format, layer, depth,
parent_occurrence_id, duplicate_of, byte_size, inventory_sha256, exported_file_name,
exported_bytes, exported_sha256, export_result, failure_reason, route_viewer`.
Duplicate occurrences stay separate manifest rows with their own `occurrence_id` and
`duplicate_of`; nested package descendants keep their own `occurrence_id`, `parent_occurrence_id`,
`layer=member` and `depth`.

Reproduce:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent1/Verify-DqixUniversalRawExport.ps1 `
  -Inventory C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json `
  -Rom C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds `
  -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f `
  -OutManifest docs\workbench\agent1-raw-export-2026-12-18\universal-raw-export-manifest-2026-12-18.csv `
  -OutSummary docs\workbench\agent1-raw-export-2026-12-18\universal-raw-export-summary-2026-12-18.json `
  -OutFailures docs\workbench\agent1-raw-export-2026-12-18\universal-raw-export-failures-2026-12-18.csv `
  -OutFamilies docs\workbench\agent1-raw-export-2026-12-18\universal-raw-export-families-2026-12-18.csv
```

The script exits non-zero if any canonical count/hash check or coverage assertion fails.

## Breakdowns (all passed)

| Group | Rows | Passed |
| --- | ---: | ---: |
| Nested package descendants (`depth > 0`) | 89,044 | 89,044 |
| Duplicate occurrences (`duplicate_of` non-empty), exported separately | 41,273 | 41,273 |
| Unknown non-gap rows (`IdentificationStatus=unknown`) | 1,111 | 1,111 |
| Refused non-gap rows (`ParsingStatus=refused`) | 296 | 296 |
| Wrapper-only non-gap rows (`DetectionConfidence=wrapper-only`) | 504 | 504 |
| Generic inspector rows | 646 | 646 extracted; 646/646 bounded hex reads |
| Specialized viewer routes | 95,922 | included in the 96,568 exports |
| Named no-panel routes | 7,463 | all gap rows; non-gap named no-panel = 0 |
| Empty or unexplained route outcomes | 0 | all 104,031 rows have a viewer or a named reason |

Per-family results are in `universal-raw-export-families-2026-12-18.csv`:

| Family | Inventory rows | Gap rows | Manifest rows | Passed | Failed | Refused | Bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| animation | 15,065 | 0 | 15,065 | 15,065 | 0 | 0 | 32,641,847 |
| audio | 3 | 0 | 3 | 3 | 0 | 0 | 69,182,400 |
| battle-action | 1,011 | 0 | 1,011 | 1,011 | 0 | 0 | 1,158,336 |
| cell | 138 | 0 | 138 | 138 | 0 | 0 | 58,204 |
| cell-animation | 108 | 0 | 108 | 108 | 0 | 0 | 17,238 |
| code | 42 | 0 | 42 | 42 | 0 | 0 | 2,268,081 |
| collision | 1,178 | 0 | 1,178 | 1,178 | 0 | 0 | 2,749,192 |
| data-table | 303 | 0 | 303 | 303 | 0 | 0 | 3,943,149 |
| effect-table | 107 | 0 | 107 | 107 | 0 | 0 | 49,248 |
| event-script | 736 | 0 | 736 | 736 | 0 | 0 | 13,148,024 |
| font | 25 | 0 | 25 | 25 | 0 | 0 | 104,700 |
| map | 667 | 0 | 667 | 667 | 0 | 0 | 195,691 |
| minimap | 268 | 0 | 268 | 268 | 0 | 0 | 3,414,816 |
| minimap-manifest | 3 | 0 | 3 | 3 | 0 | 0 | 147,245 |
| model | 8,822 | 0 | 8,822 | 8,822 | 0 | 0 | 54,721,179 |
| movie | 6 | 0 | 6 | 6 | 0 | 0 | 10,960,996 |
| package | 8,193 | 0 | 8,193 | 8,193 | 0 | 0 | 207,163,024 |
| rom-region | 1 | 0 | 1 | 1 | 0 | 0 | 2,112 |
| screen-layer | 38 | 0 | 38 | 38 | 0 | 0 | 80,844 |
| script | 1,068 | 0 | 1,068 | 1,068 | 0 | 0 | 299,601 |
| sound-defines | 4 | 0 | 4 | 4 | 0 | 0 | 115,511 |
| sprite | 1,526 | 0 | 1,526 | 1,526 | 0 | 0 | 5,992,160 |
| text | 49,041 | 0 | 49,041 | 49,041 | 0 | 0 | 88,028,692 |
| texture | 1,495 | 0 | 1,495 | 1,495 | 0 | 0 | 28,376,209 |
| texture-member | 5,609 | 0 | 5,609 | 5,609 | 0 | 0 | 10,336,466 |
| unknown | 1,111 | 0 | 1,111 | 1,111 | 0 | 0 | 295,911 |
| unreferenced | 7,463 | 7,463 | 0 | 0 | 0 | 0 | 0 |

## Path-style member export fix (12 nested members)

Before this change, `DqixContainerView.WriteMemberTo` validated every path segment with
`DqixExportRules.Name`. Twelve nested one-member NARC containers store their member name as
a Windows build path (`G:/XENLON/...`), so export failed with
`ArgumentException: The container member name is not a plain file name: "G:".`

Fix in both `DqixTextureViewer.cs` (root PowerShell helper) and
`src/DqixDesktop/DqixTextureViewer.cs` (desktop port):

- Added `DqixContainerView.SafeMemberSegment(segment, what)`: replaces invalid Windows
  filename characters in the export path segment with `_` (matching the All Files export
  naming rule, so `G:` becomes `G_`), keeps the leaf file name, trims trailing dots/spaces,
  handles reserved device names and bounds segment length to 110 characters.
- Traversal segments (`.`, `..`), empty segments and path escape are still refused; the
  root-containment check and duplicate-target check are unchanged.
- Used by `DqixContainerView.WriteMemberTo` (`ExportMemberTo` and `ExportAllTo`) and
  `DqixPackagePanel.ExportGpcMember` (`ExportMemberTo` for GPC packages).
- Original member names stay visible in the Packages panel; only the export path is
  sanitized. This is the behavior change Jay asked for in the directive.

Verification: all 12 path-style containers passed both `ExportMemberTo(0)` and
`ExportAllTo`; each exported file's size and SHA-256 equal its inventory child row, and no
exported relative path contains a colon. The 12 containers are:

| Container occurrence | Stored member name |
| --- | --- |
| `fat:5473!1` | `G:/XENLON/build/map/src/d/d04/d04m02/effect/2mse/D04M02E1.chr` |
| `fat:5669!1` | `G:/XENLON/build/map/src/f/f17/f17m00/effect/2mse/F17E1.chr` |
| `fat:5672!1` | `G:/XENLON/build/map/src/f/f18/f18m00/effect/2mse/F18E1.chr` |
| `fat:5675!1` | `G:/XENLON/build/map/src/f/f19/f19m00/effect/2mse/F19E1.chr` |
| `fat:5678!1` | `G:/XENLON/build/map/src/f/f20/f20m00/effect/2mse/F20M00E1.chr` |
| `fat:5711!1` | `G:/XENLON/build/map/src/f/f39/f39m00/effect/2mse/F39E1.chr` |
| `fat:5730!1` | `G:/XENLON/build/map/src/f/f48/f48m00/effect/2mse/F48E1.chr` |
| `fat:5791!1` | `G:/XENLON/build/map/src/h/h12/h12m01/effect/2mse/H12E1.chr` |
| `fat:5957!1` | `G:/XENLON/build/map/src/m/m09/m09m15/effect/2mse/M09M15E1.chr` |
| `fat:6013!1` | `G:/XENLON/build/map/src/m/m12/m12m10/effect/2mse/M12M10E1.chr` |
| `fat:6262!1` | `G:/XENLON/build/map/src/x/x03/x03m09/effect/2mse/X03M09E1.chr` |
| `fat:6339!1` | `G:/XENLON/build/map/src/x/x05/x05m13/effect/2mse/X05M13E1.chr` |

## Empty GPC2 packages (2)

Both `fat:6638` (`data/data/scenario/D06G0.gp2`) and `fat:7487`
(`data/data/scenario/X04P0.gp2`) are valid 28-byte GPC2 headers with 0 members
(`ChildCount=0`, `ParsingStatus=parsed`, `ParseMessage="0 member(s) enumerated"`,
SHA-256 `178144beb120492c9f47f4dbf955f3b0ca325c2f096463a23deef9d26560aaf5`; both rows have
the same content and `fat:7487` sets `DuplicateOf=fat:6638`).

- Raw export in the full sweep: both **PASS** (28 bytes, exported SHA-256 equals inventory
  SHA-256); they are also separate manifest occurrences.
- `DqixGpcVerifier.Read` accepts both zero-member GPC2 headers.
- `DqixPackage.Read` keeps its existing named refusal
  `A package with no members is not a package.` for the package panel; no reader behavior
  was changed, so these rows stay visible with their reason and remain raw-exportable.

## Generic inspector and All Files visibility

- All 104,031 rows load through `DqixUniversalInventoryJson.Load` and are indexed by
  `ResourceId` (no duplicate IDs). No row is dropped.
- All 96,568 non-gap rows are in the export manifest; the 646 generic-inspector rows all
  extracted with matching SHA-256 and all 646 bounded hex reads succeeded. No non-gap row
  has a named no-panel route; all 7,463 named no-panel outcomes are the gap rows.
- Unknown (1,111 non-gap), refused (296), wrapper-only (504), duplicate (41,273) and nested
  (89,044) rows remain in the manifest as separate occurrences and all exported with
  matching hashes. Unsupported formats therefore stay visible in All Files and keep their
  raw-export path.
- `Test-DqixAllFilesPage.ps1` includes the Generic inspector panel extract check against
  the shared raw-byte path; it passes with these sources.

## Files changed

- `DqixTextureViewer.cs` and `src/DqixDesktop/DqixTextureViewer.cs`: `SafeMemberSegment`
  and its use in container/package member export paths.
- `tests/agent1/DqixUniversalRawExportVerifier.cs`: full export verifier helper.
- `tests/agent1/Verify-DqixUniversalRawExport.ps1`: reproducible verification script.
- `Test-DqixContainerNavigation.ps1`: real-data regression checks for the sanitized
  full-path member export and zero-member GPC2 verifier acceptance.
- `tests/registry.json`: updated the container navigation test note to 47 assertions and
  the 2026-12-18 measurement.
- `docs/workbench/agent1-raw-export-2026-12-18/` (manifest, summary, failures, families).
- `docs/workbench/universal-raw-export-verification-2026-12-18.md` (this document).

No inventory schema, route code, shared coverage ledger, reader, ROM, or workspace file was
changed. No workspace format change. No ROM-derived bytes were committed.

## Verification run

Measured on this PC (Windows PowerShell 5.1, compiled sources):

| Check | Result |
| --- | --- |
| Desktop Release build (`dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release`) | 0 errors, 11 pre-existing warnings |
| `Test-DqixHelperDrift.ps1` | PASS, 18 checks, 5 helper pairs |
| `Test-DqixContainerNavigation.ps1` (real inventory/ROM/workspace) | PASS, 47 assertions |
| `Test-DqixAllFilesPage.ps1` (synthetic gate fixture) | PASS, 360 checks |
| `Test-DqixAllFilesBrowser.ps1` | PASS, 213 assertions |
| `tests/agent1/Verify-DqixUniversalRawExport.ps1` | PASS, 26 checks, exit 0 |

Full verification timing from `universal-raw-export-summary-2026-12-18.json`:

| Phase | Time |
| --- | ---: |
| Inventory load (after hash check) | 4,534 ms |
| Raw export sweep (96,568 disk exports, re-read SHA-256, deletes) | 2,029,541 ms |
| Path-style container checks (12 containers, single + all exports) | 2,465 ms |
| Empty GPC2 checks (2 packages) | 145 ms |
| **Total (hash checks + load + sweep + checks)** | **2,040,555 ms (~34 min 0.6 s)** |

The full sweep wrote each exported file to a temporary staging folder under the system temp
folder, hashed the saved file from disk, and deleted it after the check; the staging folder
was removed at the end. No GUI window was opened or screenshotted; this is compiled-source
headless verification against the real ROM, workspace and canonical inventory.

## Limits

- This run covers the 96,568 non-gap denominator. The 7,463 gap rows are excluded from the
  non-gap raw-export denominator; they were read and hash-verified in the earlier
  2026-12-17 all-row audit and none were removed from the inventory.
- The manifest is the evidence record for each disk export; exported game bytes themselves
  are not kept in the repository or staging folder.
- Shell/UI click-through acceptance of the fixed Packages-panel export path is not part of
  this headless run; `Test-DqixContainerNavigation.ps1` exercises the same
  `DqixContainerView.ExportMemberTo` code path on real data.
