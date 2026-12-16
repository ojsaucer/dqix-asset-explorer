# Universal inventory coverage, 2026-12-15

Status: **Real-data Verified** for the inventory counts, byte partition and source locations.
Not Certified. Owner: Agent 2 (Universal Inventory & Real-ROM Coverage Reconciliation).

## Measurement basis

| Item | Value |
| --- | --- |
| ROM | Dragon Quest IX: Sentinels of the Starry Skies (USA), game code `YDQE` |
| ROM SHA-256 | `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| ROM bytes | 268,435,456 |
| Inventory | `universal-inventory.json`, SchemaVersion 1, kind `dqix-universal-resource-inventory` |
| Inventory SHA-256 | `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` |
| Inventory bytes | 71,842,743 |
| Summary SHA-256 | `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45` |
| Producer commit | `915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Branch head at measurement | `875b9f9c349aa1c476afa60535892ee0877b69d2` (docs-only contract commit) |
| Branch | `a2/inventory-reconciliation-2026-12-15` |
| Workspace | accepted `ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`; 7,521 files, 7,521 matched, 0 mismatch, 0 missing, 0 unmapped |
| Hardware | Intel Core i7-9750H, 6 cores / 12 logical processors, 17,009,004,544 bytes RAM, Windows 11 Home 10.0.26300 |
| Method | Read-only inventory driver on the real ROM; independent FAT/region/gap reslice; full SHA-256 through `DqixResourceAccess`; fresh historical census on the same ROM |

Two fresh inventory runs gave the same inventory SHA-256 and summary SHA-256. Run times were
93.95 s and 59.49 s. The difference is host load, not output.

## 1. Top line

| Term | Count | Note |
| --- | ---: | --- |
| Total entries (`TE`) | 104,031 | 7,516 FAT + 89,044 members + 8 regions + 7,463 gaps |
| Physical FAT filesystem entries | 7,516 | 7,481 named by the FNT, 35 named by overlay tables, 0 unnamed |
| Named non-FAT ROM regions | 8 | 7 non-zero regions plus the zero-byte `arm7-overlay-table` |
| `RomFileEntries` (contract PFE ROM part) | 7,524 | distinct top-level `(Offset,Size)` ranges with `Layer=rom` or `region` |
| `WorkspaceFiles` | 7,521 | distinct existing `WorkspacePath` files |
| PFE both surfaces | 15,045 | reported only because both surfaces are reported |
| Nested archive occurrences (`NAO`) | 89,044 | `Layer=member`; depth 1: 78,824, depth 2: 4,192, depth 3: 6,028 |
| Container occurrences (`CO`) | 8,193 | NARC 6,049, GPC2 1,671, PAC 466, GPC1 2, CountOffset 5 |
| Containers opened / refused | 8,193 / 0 | 8,191 have children; 2 have zero members |
| Unique content hashes (`UCH`) | 55,471 | distinct lowercase SHA-256 values |
| Duplicate occurrences (`DO`) | 48,560 | `TE - UCH`; no row removed |
| Unknown resources (`UR`) | 8,574 | gaps 7,463 plus non-gap 1,111 |
| Refused resources (`RR`) | 309 | non-container structure refusals; bytes still readable |
| Partially discovered resources (`PDR`) | 0 | no refused container, depth stop, cycle stop or cap stop |
| Valid source locations (`VSL`) | 104,031 | 100.000000% of 104,031 entries |
| Resources without verified source location | 0 | none |
| Unexplored ROM bytes (`UUR`) | 0 | 0.000000% of 268,435,456 ROM bytes |
| Unreferenced gap rows | 7,463 | 12,197,582 bytes, 4.543953% of 268,435,456 ROM bytes; located and hashed |

## 2. Breakdown

| Population | Count | Bytes | Note |
| --- | ---: | ---: | --- |
| FAT filesystem entries | 7,516 | 255,277,289 | every FAT entry named |
| Non-FAT ROM regions | 8 | 960,585 | header, FNT, FAT, ARM9, ARM7, y9, y7 (0 bytes), banner |
| Unreferenced gap rows | 7,463 | 12,197,582 | no FAT entry and no named region covers these bytes |
| Nested archive occurrences | 89,044 | 279,213,002 | every member occurrence, including repeated container content |
| Container occurrences | 8,193 | — | one row each; also counted in `TE` and, if nested, in `NAO` |
| Unique content hashes | 55,471 | 457,297,404 | distinct byte content, not distinct game assets |
| Duplicate occurrences | 48,560 | 90,351,054 redundant occurrence bytes | first occurrence keeps `DuplicateOf=""` |
| Unknown resources | 8,574 | 12,493,493 | 7,463 gaps + 1,111 non-gap |
| Refused resources | 309 | 85,410 | BMMP 283, DAT 13, BMED 12, SADL 1 |
| Partially discovered resources | 0 | 0 | all opened containers enumerated; no guard stopped expansion |

The member byte total is the sum of member `Size` values. It is not a ROM byte total because
members are decoded bytes inside containers.

## 3. Contract identities

| Identity | Test | Result |
| --- | --- | --- |
| `TE` | 7,516 + 89,044 + 8 + 7,463 = 104,031 | pass |
| `NAO` | `Layers.ArchiveMembers` = 89,044 | pass |
| `CO` | 8,193 opened + 0 refused = 8,193 | pass |
| `DO` | 104,031 - 55,471 = 48,560 | pass |
| `UR` | 7,463 gaps + 1,111 non-gap = 8,574 | pass |
| `RR` | 309 <= 104,031; unknown and refused overlap = 0 | pass |
| `PDR` | 0 <= 309; no refused container rows | pass |
| `VSL` | 104,031 = 104,031 | pass |
| `UUR` | 256,237,874 + 12,197,582 = 268,435,456; overlap 0; unexplored 0; `Matches=true` | pass |

## 4. Source verification

| Check | Checked | Matched | Failures |
| --- | ---: | ---: | ---: |
| Direct ROM reslice: FAT entries | 7,516 | 7,516 | 0 |
| Direct ROM reslice: regions | 8 | 8 | 0 |
| Direct ROM reslice: gaps | 7,463 | 7,463 | 0 |
| Full SHA-256 through `DqixResourceAccess` | 104,031 | 104,031 | 0 |
| Parent/source relationship | 104,031 | 104,031 | 0 |

The full hash audit read 547,648,458 bytes. It checked `Size` and full SHA-256 for every row.
The parent audit checked every parent link, child index, depth, source path, child count and
member range. 296 member names contain a `/` (for example `.svn/entries`); their
`OriginalFilename` is the leaf name and their `OriginalPath` keeps the full member name. This is
valid, not an error.

## 5. Unknown, refused and partial

| State | Count | Bytes | Detail |
| --- | ---: | ---: | --- |
| Unknown, all layers | 8,574 | 12,493,493 | 7,463 gaps + 1,105 members + 6 ROM files |
| Unknown, non-gap | 1,111 | 295,911 | 504 LZ10 wrapper-only `.bats` + 607 raw unknown |
| Unknown, non-gap raw | 607 | 163,842 | 342 `.bin`, 259 `.svn-base`, 6 no extension; 265 version-control leftovers |
| Refused | 309 | 85,410 | BMMP 283, DAT 13, BMED 12, SADL 1 |
| Unknown and refused together | 0 | 0 | disjoint |
| Partially discovered | 0 | 0 | no refused container, no depth/cycle/cap stop |

`DetectedFormat=unknown` has 8,070 rows: 7,463 gaps plus 607 non-gap raw unknown rows. The other
504 unknown rows have `DetectedFormat=LZ10` and `DetectionConfidence=wrapper-only`.

The two zero-member containers are `fat:6638` (`data/data/scenario/D06G0.gp2`) and `fat:7487`
(`data/data/scenario/X04P0.gp2`). Both are 28-byte GPC2 containers with the same SHA-256
`178144beb120492c9f47f4dbf955f3b0ca325c2f096463a23deef9d26560aaf5` and 0 members. They are
opened and complete; they are not partial discoveries.

## 6. Unexplored regions and gaps

Under the shared contract, an **unexplored** region is a ROM span with no row at all. The
partition leaves no such span:

- `UnexploredBytes = 268,435,456 - 256,237,874 - 12,197,582 = 0`
- `UnexploredRegions = 0`
- `UnexploredPercent = 0.000000%` (0 / 268,435,456 ROM bytes)

The 7,463 **gap rows** are located, sized and hashed. They are not unexplored under the contract.
They cover 12,197,582 bytes (4.543953% of 268,435,456 ROM bytes):

- 7,462 gaps are entirely `0xFF` (12,181,710 bytes).
- 1 gap is mixed: `gap:0x00000200`, offset 512, size 15,872. It has 15,686 zero bytes, 1 `0xFF`
  byte and 185 other bytes.
- The largest gap is `gap:0x0F5F7C3C`, offset 257,915,964, size 10,519,492, all `0xFF`.
- The 185 non-`0x00`/non-`0xFF` bytes are the only gap bytes that are not simple fill. They lie in
  six runs inside `gap:0x00000200`. No known container magic is present. They are not decoded.

## 7. Duplicate summary

| Measure | Value |
| --- | ---: |
| Unique contents | 55,471 |
| Duplicate occurrences | 48,560 |
| Duplicate groups | 7,499 |
| Largest group | 968 occurrences (18-byte gap content) |
| Duplicate occurrences by layer | ROM 560, member 40,713, gap 7,287, region 0 |
| Duplicate groups by layer mix | ROM 100, ROM+member 44, member 7,215, gap 140 |
| Duplicate links missing / invalid | 0 / 0 |

See `inventory-duplicates-2026-12-15.md` for the full analysis.

## 8. Historical census summary

The fresh census on the same ROM has 70,211 rows: 7,516 FAT entries and 62,695 member
occurrences. It has 54,463 unique contents. It does not include the 8 non-FAT regions or the
7,463 gaps, and it is a first-occurrence sample for container content.

The reconciliation is exact:

`70,211 census rows + 26,349 member occurrences + 8 regions + 7,463 gaps = 104,031 entries`

The 26,349 member occurrences are:

| Cause | Containers | Children |
| --- | ---: | ---: |
| Census content-hash repeat skip | 570 (516 root + 54 member) | 24,657 |
| Nested PAC not recursed by census | 340 | 1,465 |
| Census PAC NUL refusal | 10 | 112 |
| Census root/nested recognition limit | 8 (4 root + 4 nested) | 30 |
| Count+offset unsupported by census | 5 | 85 |
| **Total** | **933** | **26,349** |

Every one of the 70,211 census rows matches an inventory row by `ResourceId`, `Size` and
SHA-256. Census-only unique contents: 0. Inventory-only unique contents: 1,008 (824 member,
176 gap, 8 region). See `inventory-census-comparison-2026-12-15.md`.

## 9. Contract discrepancy

The shared contract at `875b9f9` still names `fat:7514!0` through `fat:7514!4` as refused PAC
rows with 85 unlisted children. The current producer parses all five as CountOffset containers
and lists all 85 children. All 85 hashes pass the full audit. For this producer, `PDR = 0`.

I did not edit the contract. Proposed change: remove the stale case, set `PDR = 0` for this
producer, update sections 2, 4 and 6, and add `Summary.PartiallyDiscoveredEntries` in the next
schema revision. See `inventory-reconciliation-2026-12-15.json` for the machine-readable note.

## 10. Verification run

| Check | Result |
| --- | --- |
| Inventory producer, real ROM, run 1 | 104,031 entries; inventory SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`; 93.95 s |
| Inventory producer, real ROM, run 2 | same inventory SHA-256 and summary SHA-256; 59.49 s |
| `Test-DqixUniversalInventory.ps1` | PASS 1,000 checks on a synthetic fixture; this is synthetic evidence, not real-ROM proof |
| Contract identity check | PASS 10/10 identities |
| Full `DqixResourceAccess` hash audit | 104,031 of 104,031 rows; 0 failures; 547,648,458 bytes |
| Full gate on branch head `875b9f9c` | 139 suites: 138 pass, 0 fail, 1 skip, 0 no-code; exit 0; 11:14:07 to 11:42:34 |

The one skipped gate suite is `Test-DqixPreparationRecovery.ps1`. It is a skip, not a pass. The
full gate ran `Test-DqixUniversalInventory.ps1`, `Test-DqixResourceAccess.ps1`,
`Test-DqixAllFilesPage.ps1` and `Test-DqixTestRegistry.ps1`; all four returned exit 0 and were
not marked SKIP. Gate log: `C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/gate-full.log`.

## 11. Limits

- The inventory identifies bytes, not game roles. `UniqueContents` is not a count of distinct
  game assets.
- The 309 refused rows have readable, verified bytes but no native parser.
- The 1,111 non-gap unknown rows are discovered and hashed but not identified.
- The 7,463 gaps are located and hashed but not assigned to a FAT file or named region. Most are
  `0xFF` fill; 185 bytes are not simple fill.
- No extraction success is claimed here. The workspace check verified 7,521 existing files by
  SHA-256; 96,510 rows are on-demand.
- This report does not certify All Files, preview, export or in-game behavior. Those are separate
  owners and separate evidence.
