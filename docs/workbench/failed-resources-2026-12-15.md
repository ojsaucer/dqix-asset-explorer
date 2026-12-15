# Failed-resource and error-handling report — 2026-12-15

Status: **Real-data Verified** for the canonical inventory counts and the 22 tested
error/refusal cases. Identity: ROM SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, canonical
inventory SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` (104,031 entries),
commit `13e6191` (base `875b9f9`; page/access code unchanged from `915b7ac8`),
machine JAY (Windows 11 Home 10.0.26300, i7-9750H, 15.8 GB RAM).

## 1. Inventory-level failed/unknown rows (not extraction failures)

Canonical inventory (`Entries` scan, re-checked by the driver):

| Class | Count | Breakdown |
| --- | ---: | --- |
| Refused (`ParsingStatus=refused`) | 309 | `BMMP` 283, `DAT` 13, `BMED` 12, `SADL` 1 |
| Refused and unknown overlap | 0 | — |
| Unknown (`IdentificationStatus=unknown`) | 8,574 | by layer: member 1,105, rom 6, gap 7,463; by category: unknown 1,111, unreferenced 7,463 |
| Wrapper-only (`DetectionConfidence=wrapper-only`) | 504 | all layer `member`; payloads remain unknown |
| Duplicate groups | 7,499 | largest group 968 occurrences |

Refused rows keep their raw bytes and a reason in `ParseMessage`; they are listed,
browsable and raw-readable. Tested example: `fat:5473!0`
(`data/data/map/D04M02E1.mse!D04M02E1.bmed`, 160 bytes, SHA-256
`e0d455299a97fed0efc35c8839e49fb1490d02656f58056a1480bb2a27d0bd4f`,
`ParseMessage=refused: type byte is not LZ10.`). Its details show `[REFUSED]` and
the reason; hex reads and raw extraction match the inventory hash. Unknown,
wrapper-only and gap rows similarly show `[UNKNOWN]`/`[WRAPPER-ONLY]` or the
unreferenced category and have no invented identification.

Five `tdata` PAC containers (`fat:7514!0..4`) are **not** refused in the canonical
inventory: they are `DetectedFormat=CountOffset`, `ParsingStatus=parsed`,
`ChildCount=17` each, with 85 child rows. `docs/specs/resource-accounting-contract.md`
still describes them as refused with unlisted children; this wording drift is
recorded as O-1 in [all-files-acceptance-2026-12-15.md](all-files-acceptance-2026-12-15.md).

## 2. Extraction failures in this run

None in the tested samples: 11 individual extractions, 100-row batch, 2-row
duplicate-filename batch, duplicate-content pair, staging collision, and all
destination/collision refusal tests. Every written file matched its inventory
SHA-256 when re-read from disk (see
[hash-comparison-2026-12-15.md](hash-comparison-2026-12-15.md)). This is a sample,
not a claim that all 104,031 rows extract successfully.

## 3. Error and refusal cases tested (22 cases, no crash/hidden overwrite)

Receipt: `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json`
(`ErrorCases`); log `logs/allfiles-acceptance-run1.log` (`ERRORCASE|...`). Page
methods catch these and report them in the status line / failure list; direct
helper calls throw the message shown (PowerShell wraps a thrown .NET exception with
`Exception calling ...`; the core message is listed).

| # | Case | Message / observed behavior | Cause |
| ---: | --- | --- | --- |
| 1 | Invalid filter value | `Unknown filter value: NO_SUCH_FORMAT` | `SetFormat` validates against populated formats; invalid view unchanged |
| 2 | Negative hex offset | `Hex unavailable: Offset must not be negative.` | `ReadRange` range validation; current row/details stay selected |
| 3 | Hex offset past end | `Hex unavailable: Offset is past the end of the resource.` | Range validation |
| 4 | Hex read over cap | `Hex unavailable: Range read exceeds the per-call cap of 1048576 bytes.` | Per-call cap `MaxRangeBytes` |
| 5 | Unknown ResourceId | `Hex unavailable: Invalid resource id: bogus` | Resource id parser |
| 6 | Row size mismatch | `Hex unavailable: Resource size 494 differs from the inventory Size 495 for fat:35.` | Session size checked against inventory row before hex read |
| 7 | FAT index out of range | `Hex unavailable: FAT file index 999999 is outside the ROM file count 7516.` | ROM layout guard |
| 8 | Container member index out of range | `Member index 99 is outside container member count 1.` | `fat:42!99`; PAC member count guard |
| 9 | Count+offset member index out of range | `Member index 99 is outside container member count 17.` | `fat:7514!0!99`; CountOffset member count guard |
| 10 | Malformed resource id | `Invalid resource id: fat:notanumber` | Resource id parser |
| 11 | Destination beneath a regular file | `fat:35: Cannot create "…\destination-is-a-file.txt" because a file or directory with the same name already exists.` | Windows path conflict; no output written |
| 12 | Empty destination folder | `A destination folder is required.` | Argument validation |
| 13 | Extract directly inside workspace | `Export refused: the resource export file name "…\ws\direct-refusal.bin" is inside a protected location "…\ws". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.` | Workspace protection guard; no file created |
| 14 | Inventory wrong `Kind` | `The JSON is not a universal resource inventory (Kind: wrong).` | Loader schema check |
| 15 | Inventory missing `SchemaVersion` | `Inventory JSON lacks SchemaVersion.` | Loader schema check |
| 16 | Inventory unsupported `SchemaVersion` | `Unsupported universal inventory schema version 2; expected 1.` | Loader version check |
| 17 | Duplicate inventory `ResourceId` | `Inventory contains a duplicate ResourceId: fat:0` | Loader uniqueness check |
| 18 | Truncated inventory JSON | `Inventory JSON: malformed entry object.` | Streaming JSON parser |
| 19 | Empty inventory JSON | `Inventory JSON: expected '{' at end of file.` | Streaming JSON parser |
| 20 | Missing inventory JSON | `Universal inventory JSON not found: <path>` | File check; page status `All Files unavailable: ...` |
| 21 | Hex with missing/inaccessible ROM | `Hex unavailable: ROM not found: <temp missing path>` | Resource session open check; selected row/details stay usable |
| 22 | Extraction with missing/inaccessible ROM | failure `ROM not found: <temp missing path>` (no file written) | Resource session open check; restoring the ROM path recovered hex |

Additional page-state checks passed without throwing: `LoadInventory` with a wrong
`Kind` or truncated JSON returns false and sets status `All Files unavailable: ...`;
a page with no workspace reports `All Files unavailable: universal inventory JSON
not found at (no prepared workspace UNIVERSAL_INVENTORY set)`; a page with a
workspace but no inventory reports the expected path; restoring the ROM path made
hex reads equal the shared read path again.

## 4. Open risks

- Refused/unknown/wrapper/gap rows are raw-readable in samples, but the remaining
  ~104k rows were not each extracted; per-format readers may refuse individual
  rows (the 309 refused rows are the inventory-level record of that).
- O-1 contract drift and O-3 synchronous batch responsiveness are recorded in the
  All Files acceptance report; no other failure was observed in this lane.
