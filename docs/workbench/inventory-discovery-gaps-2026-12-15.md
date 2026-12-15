# Unresolved discovery gaps, 2026-12-15

Status: **Real-data Verified** for the counts. The items below remain unresolved for
identification or interpretation. Owner: Agent 2.

## Measurement basis

- ROM: USA `YDQE`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
  268,435,456 bytes.
- Inventory: `universal-inventory.json`, SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 entries,
  SchemaVersion 1, producer commit `915b7ac8`.
- Branch head at measurement: `875b9f9c` (docs-only contract commit).
- Hardware: Intel Core i7-9750H, 6 cores / 12 logical processors, 17,009,004,544 bytes RAM,
  Windows 11 Home 10.0.26300.
- Method: query `Entries` and `Summary`; direct ROM reslice; full SHA-256 through
  `DqixResourceAccess`; fresh census comparison.

## 1. Definitions

- **Unexplored ROM region**: a ROM span with no inventory row at all. Contract `UUR`.
- **Gap row**: a located, sized and hashed ROM span that no FAT entry and no named region
  covers. A gap is discovered, not unexplored.
- **Unknown resource**: a row with `IdentificationStatus=unknown`. It has a location, size and
  SHA-256, but no reliable format identity.
- **Refused resource**: a row with `ParsingStatus=refused`. An existing reader or structure
  check refused it. The bytes remain readable.
- **Partially discovered resource**: a container row whose children or byte coverage are not
  complete. Contract `PDR`.

## 2. Gap summary

| Item | Count | Bytes | Percent of ROM |
| --- | ---: | ---: | ---: |
| Unexplored ROM regions | 0 | 0 | 0.000000% |
| Gap rows | 7,463 | 12,197,582 | 4.543953% |
| Gaps that are all `0xFF` | 7,462 | 12,181,710 | 4.538% |
| Gaps with mixed bytes | 1 | 15,872 | 0.0059% |

The partition leaves no unexplored byte:

`268,435,456 - 256,237,874 - 12,197,582 = 0`

The gap rows are not a coverage hole. They are located and hashed. Most are erased-flash
`0xFF` fill.

### The one mixed gap

`gap:0x00000200` starts at offset 512 and is 15,872 bytes long. It has:

- 15,686 zero bytes
- 1 `0xFF` byte
- 185 other bytes

The 185 other bytes are the only gap bytes that are not simple fill. They lie in six runs
inside the gap:

| Run start (gap-relative) | Length |
| ---: | ---: |
| 316 | 20 |
| 376 | 40 |
| 3,456 | 13 |
| 3,470 | 20 |
| 3,491 | 29 |
| 3,521 | 63 |

No known container magic is present. The bytes are not decoded. This is the only unresolved
non-padding content inside the gap population.

### Largest gaps

| ID | Offset | Size | SHA-256 | Fill |
| --- | ---: | ---: | --- | --- |
| `gap:0x0F5F7C3C` | 257,915,964 | 10,519,492 | `0c6235d9aa3e26ca830eafba5a33581830784a91478b8ebc10237f7fa449705e` | all `0xFF` |
| `gap:0x00000200` | 512 | 15,872 | `34b5967471aa480e7634bb7cbd5efc8a7b2c234306ed836cd789eb5448b1cfbf` | mixed |
| `gap:0x0012BE04` | 1,228,292 | 508 | `c5298fa426e927387dafeee13f558f4a0a517c7f3fafaf4c7e1df7f95662a42c` | all `0xFF` |
| `gap:0x04B3D004` | 78,893,060 | 508 | `c5298fa426e927387dafeee13f558f4a0a517c7f3fafaf4c7e1df7f95662a42c` | all `0xFF` |
| `gap:0x04E7DA04` | 82,303,492 | 508 | `c5298fa426e927387dafeee13f558f4a0a517c7f3fafaf4c7e1df7f95662a42c` | all `0xFF` |

## 3. Unknown non-gap resources

| Item | Count | Bytes |
| --- | ---: | ---: |
| Unknown non-gap rows | 1,111 | 295,911 |
| LZ10 wrapper-only `.bats` | 504 | 132,069 |
| Raw unknown | 607 | 163,842 |

The 607 raw unknown rows are:

| Extension | Rows |
| --- | ---: |
| `.bin` | 342 |
| `.svn-base` | 259 |
| no extension | 6 |

265 of the 1,111 rows carry the note `version-control leftover; not a game resource`. The
remaining 846 have no note. The 85 CountOffset children are part of the raw unknown `.bin`
group.

`DetectedFormat=unknown` has 8,070 rows: 7,463 gaps plus 607 non-gap raw unknown rows. The
other 504 unknown rows have `DetectedFormat=LZ10` and `DetectionConfidence=wrapper-only`.

## 4. Refused resources

| Format | Rows | Bytes | Reason |
| --- | ---: | ---: | --- |
| BMMP | 283 | 52,176 | `refused: type byte is not LZ10.` |
| DAT | 13 | 31,421 | `refused: type byte is not LZ10.` |
| BMED | 12 | 1,568 | `refused: type byte is not LZ10.` |
| SADL | 1 | 245 | `refused: no #def header.` |
| **Total** | **309** | **85,410** | |

All 309 rows have `IdentificationStatus=probable`. None is unknown. The unknown and refused
sets do not overlap. The bytes are discovered and hash-verified; only the structure check
refuses them. These are interpretation gaps, not discovery gaps.

## 5. Containers refused or partially parsed

| Item | Count |
| --- | ---: |
| Container occurrences discovered | 8,193 |
| Container occurrences opened | 8,193 |
| Container occurrences refused | 0 |
| Containers with children | 8,191 |
| Containers with zero members | 2 |
| Depth-guard stops | 0 |
| Cycle-guard stops | 0 |
| Size or entry-cap stops | 0 |
| Partially discovered resources (`PDR`) | 0 |

The two zero-member containers are `fat:6638` (`data/data/scenario/D06G0.gp2`) and `fat:7487`
(`data/data/scenario/X04P0.gp2`). Both are 28-byte GPC2 containers with the same SHA-256
`178144beb120492c9f47f4dbf955f3b0ca325c2f096463a23deef9d26560aaf5`. Both are opened and
report 0 members. They are complete, not partial.

## 6. Filesystem coverage

| Item | Count |
| --- | ---: |
| FAT entries | 7,516 |
| Named by the FNT | 7,481 |
| Named by overlay tables | 35 |
| Unnamed fallback | 0 |
| Zero-size FAT entries | 0 |
| Named non-FAT regions | 8 |
| Zero-size regions | 1 (`arm7-overlay-table`) |

No FAT entry is unnamed. No filesystem entry is missing a source location.

## 7. The stale contract case

The shared contract at `875b9f9` says `fat:7514!0` through `fat:7514!4` are refused PAC rows
with 85 unlisted children. This is not true for the current producer:

- All five rows are `DetectedFormat=CountOffset`, `ParsingStatus=parsed`, `ChildCount=17`.
- All 85 child rows exist.
- All 85 child hashes pass the full `DqixResourceAccess` audit.
- `Containers.Refused=0`; `PDR=0`.

I did not edit the contract. Proposed change: remove the stale case, set `PDR=0` for this
producer, update contract sections 2, 4 and 6, and add `Summary.PartiallyDiscoveredEntries` in
the next schema revision.

## 8. Next action

- No inventory producer change is needed for the current counts. The 104,031-entry inventory
  is complete for the current readers.
- Jay should decide whether to update the shared contract to remove the stale five-PAC case.
- The 185 non-fill bytes in `gap:0x00000200` are the only unresolved non-padding gap content.
  Identifying them needs a separate research task. Do not add a new decoder in this milestone.
- The 1,111 unknown non-gap rows and 309 refused rows stay visible in the inventory. They are
  not discovery holes.
