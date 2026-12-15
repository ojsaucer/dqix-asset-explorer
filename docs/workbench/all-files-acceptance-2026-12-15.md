# All Files acceptance — 2026-12-15

Status: **Real-data Verified** (headless page and latest-exe probes). **Not Manually
Accepted**, **not Certified**. The visual GUI review is in
[gui-acceptance-2026-12-15.md](gui-acceptance-2026-12-15.md).

Owner: Agent 3 (All Files, extraction and manual application acceptance).
Branch: `a3/all-files-acceptance-2026-12-15`, base `875b9f9` (shared accounting
contract), code commit `13e6191`.

## Identity

| Item | Value |
| --- | --- |
| Machine | JAY, Windows 11 Home 10.0.26300, Intel i7-9750H 2.60 GHz, 15.8 GB RAM, PowerShell 5.1.26100.10248, dotnet 10.0.405 |
| ROM | Dragon Quest IX (USA) YDQE, `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, read-only |
| Latest integrated executable | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`, 299,823,958 bytes, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`; `-Version` reports `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Canonical inventory | `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`, 71,842,743 bytes, SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`; summary SHA-256 `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45` |
| Accepted workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` — kept untouched; 7,521 `UNPACKED` files still present after the checks |
| Evidence workspace | `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws` — temp copy with read-only folders linked and writable metadata copied; canonical inventory installed at `UNIVERSAL_INVENTORY\universal-inventory.json` |
| Source commit | `13e6191` — All Files page, resource access and export guard sources are unchanged from `915b7ac8`; the commit adds only the QA driver and fixed-name All Files probe metrics |
| Baseline | canonical `release/v1.0-integration` at `915b7ac8` (pipeline #105, id 3201808107) |

Evidence is kept outside the repository at
`C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15`; no ROM-derived
assets are committed.

## Runs and results

| Run | Command / method | Result | Evidence |
| --- | --- | --- | --- |
| Latest exe identity | `DQIXAssetExplorer-915b7ac8ee0d.exe -Version` | File SHA-256 equals the provided hash; version names `915b7ac8ee0d` | `logs`, driver receipt |
| Inventory reproduction | latest exe `-Stage inventory -Build <temp ws> -RomPath <rom> -RomSHA256 <rom sha>` | Exit 0; 104,031 entries, 8,191 parsed containers, 168.9 s; output identical to canonical inventory after normalising the temp workspace path in `Summary.WorkspaceCheck.Workspace` (stage file is 11 bytes shorter because the temp path is shorter); entries SHA-256 `a08796ca84caec2e7496964108de51c840be9f1d61919dcaf03d22c6d91f2d54` | `logs/stage-inventory-exe.log`, `stage-produced/` |
| Existing real-ROM suite | `Test-DqixAllFilesPage.ps1 -Workspace <temp ws> -Rom <rom>` | `PASS: 146 checks. Mode: real data.`; independent scan 104,031 / 8,574 unknown / 504 wrapper-only / 309 refused; 5 count+offset containers with 85 children; `load=16135 ms`, 209 pages, 500 rows/page, total 297,017 ms (the suite recursively counts files through every linked folder and the machine was shared); exit 0 | `logs/allfiles-real-suite.log` |
| Latest exe All Files probe | latest exe `-PerformanceProbe -Workspace <temp ws> -Inventory <canonical copy>` | Exit 0; `load.inventory_load` 4,600 ms; `load.all_files_first_page` 3,573 ms (500 rows); `load.all_files_page_change` 6 ms; 104,031 entries | `logs/probe-exe-915b7ac.out` |
| Acceptance driver | `tests/qa/Invoke-DqixAllFilesAcceptance.ps1 -Inventory <canonical> -Workspace <temp ws> -Rom <rom> -Exe <latest exe> -Out <acceptance-run1>` | `PASS: 670 All Files acceptance checks on the real ROM and inventory; 11 hash comparisons; 22 error cases.` Exit 0; off-screen host, real compiled page controls | `acceptance-run1/allfiles-acceptance-receipt.json`, `logs/allfiles-acceptance-run1.log` |
| Fixed-name probe | built app from `13e6191`, `-PerformanceProbe -Workspace <temp ws> -Inventory <canonical> -Rom <rom>` | Exit 0; all 7 new All Files metrics and working-set points measured | `logs/probe-built.out`, [performance-all-files-2026-12-15.md](performance-all-files-2026-12-15.md) |
| Touched performance suite | `Test-DqixPerformance.ps1 -WorkspacePath <temp ws> -Out <perf-suite> -Inventory <canonical> -Rom <rom>` | `PASS: 37 measures written ... Probe exit 0.` The 7 All Files names are present and measured | `logs/perf-suite.log`, `perf-suite/performance.md` |

## Counts and contract reconciliation

All counts come from the canonical inventory and equal the summary, the
independent driver scan and the page's own counters.

| Count | Value |
| --- | ---: |
| Total entries (`TE`) | 104,031 |
| Layer rows: `RomFiles` / `ArchiveMembers` / `NonFatRegions` / `Gaps` | 7,516 / 89,044 / 8 / 7,463 |
| Unknown (`IdentificationStatus=unknown`) | 8,574 |
| Refused (`ParsingStatus=refused`) | 309 |
| Wrapper-only | 504 |
| Duplicate occurrences / unique contents / duplicate groups | 48,560 / 55,471 / 7,499 |
| Containers discovered / opened / refused | 8,193 / 8,193 / 0 |
| Pages of 500 rows / last page rows | 209 / 31 |
| Count+offset containers / child rows | 5 (`fat:7514!0..4`) / 85 (`17` each) |

The driver's independent scan asserted: `TE` equals the layer sum and entry count;
duplicates equal `TE - UniqueContents`; layer counts and distinct SHA-256 values match
the summary; byte partition matches with overlap 0 and covered + gap = ROM bytes;
counts for every filter equal a full scan. Real searches/filters measured by the driver:
search `nsbmd` 8,827; category `model` 8,822; format `NARC` 6,049; extension `.nsbmd`
8,817; container `ROM` 14,987; status `unknown` 8,574; extraction `workspace` 7,521;
combined `model` + `.nsbmd` 8,817; format `CountOffset` 5 rows; unknowns-only 8,574.

## Task results

| Task | Result |
| --- | --- |
| 1–2. Verify All Files with latest exe; reproduce inventory test | Verified: latest exe hash/version checked; `-Stage inventory` reproduced the canonical inventory exactly after path normalisation; `-PerformanceProbe` exercised the latest exe All Files page headless on the canonical inventory; `Test-DqixAllFilesPage.ps1` passed 146 real-data checks. |
| 3. Browsing, paging, search, filters, nested navigation | Verified: 209 pages browsed, all 104,031 rows reached once; page 2 and last page (31 rows) correct; all filters and combined filter match independent counts; case-insensitive search, no-match state; drill-down into GPC2 `fat:42` (1 child), nested PAC `fat:42!0` (9 children, all parent ids correct), NARC `fat:1475` (154 children), NARC `fat:1475!34` (4 children), CountOffset `fat:7514!0` (17 children named `NNNN.bin`); breadcrumbs contain every ancestor; leaf drill-down refused with explicit message; `ShowAllEntries` restores all rows. |
| 4–7. Individual, batch, unknown-format, nested-container extraction | Verified against saved files: 11 individual extractions (flat SPR, nested BMD0, GPC2, nested PAC, CountOffset container, CountOffset child, unknown member, wrapper-only, refused row, gap, zero-byte region); 100-row batch; every saved file re-read from disk and hashed; see [extraction-verification-2026-12-15.md](extraction-verification-2026-12-15.md). |
| 8. Duplicate filenames and output collisions | Verified: duplicate filename rows `fat:42!0!6` and `fat:47!0!6` share `cm_win_clear_chara.bncg`; single extraction of the second into a folder holding the first was refused and the first file's hash and write time were unchanged; batch writes both under distinct safe relative paths with matching hashes; duplicate-content pair `fat:7` / `fat:18` both written; same row twice in one batch is refused for duplicate relative path while the first is written; pre-existing target and pre-existing manifest are refused without overwrite; `MaterializeRow` writes a new GUID-prefixed name on collision. |
| 9. Source-to-export SHA-256 | Verified: for every individual extraction the inventory hash, the hash of source bytes re-read through `DqixResourceAccess.ReadRange`, and the hash of the saved file re-read from disk are equal; 100 batch files re-read and matched the inventory and manifest; see [hash-comparison-2026-12-15.md](hash-comparison-2026-12-15.md). |
| 10. Extraction failures and causes | No unexpected extraction failure in the 11 individual samples, 100-row batch or collision tests. Inventory-level refused/unknown rows and the 22 intentional refusal/error cases are recorded in [failed-resources-2026-12-15.md](failed-resources-2026-12-15.md). |
| 11. Error messages for malformed, refused, inaccessible resources | Verified: 22 cases produced explicit messages and no crash; malformed/refused/unknown resource ids, size mismatch, out-of-range indices, bad inventory JSON, missing inventory, missing ROM, protected/empty/file destinations, and batch limits are listed in [failed-resources-2026-12-15.md](failed-resources-2026-12-15.md). |
| 12. Responsiveness during large inventory operations | Verified headless: page load runs on a worker; a 25 ms UI timer ticked 146 times during the 6,451 ms load (5,912 ms page load), with a maximum UI gap of 505.3 ms at the apply step; page changes took 6–12 ms, search 115 ms in the probe (138 ms repeat), filters 24–26 ms in the probe (41–139 ms in the PowerShell driver), nested drill 47–53 ms. The 100-row batch export is synchronous and took 2,238–3,012 ms; see the measurement note in [performance-all-files-2026-12-15.md](performance-all-files-2026-12-15.md). |
| 13. Export never overwrites unexpectedly | Verified: single overwrite refused with existing bytes and write time unchanged; duplicate filename second extraction refused; batch pre-existing file failure left the sentinel bytes `AA BB CC`; batch refused a folder holding `extraction-manifest.txt` and left the sentinel `KEEP`; batch limit and empty batch refused before writing; second batch into a folder with a manifest refused; workspace, repository and ROM destination refusals created no files; ROM and inventory hashes unchanged after all runs. |

## Defects and observations

- **O-1 (contract wording drift, not a code defect):**
  `docs/specs/resource-accounting-contract.md` §4 and the PDR row still say the
  five `tdata` PAC containers (`fat:7514!0..4`) are refused with 85 unlisted
  children. The canonical inventory — and the inventory regenerated by the
  latest exe — has them as `DetectedFormat=CountOffset`, `ParsingStatus=parsed`,
  `ChildCount=17`, with 85 child rows present, browsable and extractable
  (`fat:7514!0!0..16`, etc.). The driver verified all 17 extracted children of
  `fat:7514!0` against their inventory hashes. Recommend Agent 1 reconcile the
  contract wording with the canonical inventory and Agent 2's producer.
- **O-2 (unverified visual items):** the agent session cannot see the app
  window; the live page was exercised off-screen and the latest exe headless,
  but no GUI screenshot or click-through was done. Manual checklist:
  [gui-acceptance-2026-12-15.md](gui-acceptance-2026-12-15.md). Status stays
  Real-data Verified, not Manually Accepted or Certified.
- **O-3 (responsive risk, for QA/performance review):** the 100-row batch
  extraction is a synchronous call and took 2.2–3.0 s on the shared machine;
  invoked from the UI button it would hold the UI thread for that time.
  Inventory loading is on a worker and interaction latencies are 6–138 ms.
- **O-4 (fixture note, not an app defect):** the temp evidence workspace uses
  junctions to the read-only large folders. The probe's `load.area_3d` (outside
  this lane) refused the `UNPACKED` junction by design; All Files metrics do not
  use that path. For `StartupService` the temp `TEXTURE_LIBRARY` was made a real
  folder containing a copy of the top-level manifest files so the moved-build
  rule accepted the temp checkpoint; the accepted workspace was not modified.

## Limits

- Tested samples are the 11 individual rows and 100 batch rows listed in the
  extraction report plus the duplicate and error cases; this is not a sweep of
  all 104,031 rows.
- The driver and probes read the real ROM and canonical inventory; synthetic
  fixtures were not used for any claim here.
- Latest-exe extraction and GUI clicks are left to the manual checklist; the
  latest exe was verified for version, inventory stage and All Files probe.
