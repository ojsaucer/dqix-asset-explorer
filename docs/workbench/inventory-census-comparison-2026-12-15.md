# Historical census comparison, 2026-12-15

Status: **Real-data Verified**. Owner: Agent 2.

## Measurement basis

- ROM: USA `YDQE`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
  268,435,456 bytes.
- Census: fresh run of `tests/census/Invoke-DqixRomCensus.ps1 -Members` on the same ROM.
  Output `census.csv` and `census-summary.json`. Run time 22.7 s.
- Inventory: `universal-inventory.json`, SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 entries,
  SchemaVersion 1, producer commit `915b7ac8`.
- Branch head at measurement: `875b9f9c` (docs-only contract commit).
- Hardware: Intel Core i7-9750H, 6 cores / 12 logical processors, 17,009,004,544 bytes RAM,
  Windows 11 Home 10.0.26300.
- Method: compare rows by `occurrence_id`; compare `Size` and SHA-256; classify every
  inventory-only member by the first container cause that the census did not expand. No
  assumption that the two populations are the same.

## 1. What each run counted

### Census

| Measure | Value |
| --- | ---: |
| Rows | 70,211 |
| FAT rows | 7,516 |
| Member rows | 62,695 |
| Unique contents (both layers) | 54,463 |
| FAT unique contents | 6,980 |
| Member unique contents | 47,526 |
| Total occurrence bytes | 487,482,319 |
| FAT bytes | 255,277,289 |
| Member bytes | 232,205,030 |
| Root containers recognised | 5,924 |
| Containers expanded with children | 7,259 |
| Containers expanded with zero children | 1 |
| Containers expanded, total | 7,260 |
| Containers refused | 10 |
| Content-repeat stops | 570 |
| Archive refusal records | 189 (179 LZ10 wrapper refused + 10 PAC NUL) |

The census reads the ROM only. It counts FAT entries and members of NARC, GPC1/GPC2 and PAC
containers. It does not include non-FAT regions or gaps. It opens a container only on its first
content hash, so it is a first-occurrence sample. It recurses only into nested NARC/GPC
containers, not nested PAC. It does not know CountOffset containers. Its `ArchivesOpened=5,924`
counter counts recognised root package files, not all expanded containers.

### Inventory

| Measure | Value |
| --- | ---: |
| Entries | 104,031 |
| FAT entries | 7,516 |
| Member occurrences | 89,044 |
| Non-FAT regions | 8 |
| Gaps | 7,463 |
| Unique contents | 55,471 |
| Total occurrence bytes | 547,648,458 |
| Containers discovered / opened / refused | 8,193 / 8,193 / 0 |

The inventory expands every container occurrence, including repeated content, nested PAC and
CountOffset. It adds the 8 named regions and the 7,463 gap rows.

## 2. Exact reconciliation

`70,211 census rows + 26,349 member occurrences + 8 regions + 7,463 gaps = 104,031 entries`

Every one of the 70,211 census rows matches an inventory row by `ResourceId`, `Size` and
SHA-256. There are 0 census rows missing from the inventory and 0 SHA-256 or size mismatches.

## 3. The 26,349 member occurrences the census does not list

| Cause | Containers | Children | Unique contents added |
| --- | ---: | ---: | ---: |
| Census content-hash repeat skip | 570 (516 root + 54 member) | 24,657 | 0 |
| Nested PAC not recursed by census | 340 | 1,465 | 705 |
| Census PAC NUL refusal | 10 | 112 | 60 |
| Census root/nested recognition limit | 8 (4 root + 4 nested) | 30 | 26 |
| Count+offset unsupported by census | 5 | 85 | 33 |
| **Total** | **933** | **26,349** | **824** |

The 933 containers not expanded by the census are exactly the 8,193 inventory containers minus
the 7,260 containers the census expanded. The 26,349 children are exactly the inventory-only
member rows.

### Content-hash repeat skip

The census stops on the first occurrence of a container content hash. The inventory expands
every occurrence. This hides 24,657 member occurrences in 570 containers: 516 root containers
and 54 nested containers. The census reports 570 content-repeat stops, which matches this count.

### Nested PAC not recursed

The census recurses only into nested NARC/GPC containers. It lists a nested PAC member row but
does not open it. The inventory opens 340 nested PAC containers and lists their 1,465 children.

### PAC NUL refusal

The census refuses 10 PAC containers with `PAC filename lacks a NUL terminator.` The production
`DqixGraphics.ReadPac` reader opens them. The inventory lists their 112 children. The 10 rows
are `battleaction.dat`, `spell.dat`, `spell2.dat` and seven `ev*.pac` files.

### Root/nested recognition limit

The census recognises 5,924 of the 5,928 root containers. Four root containers are not
recognised:

| ID | Path | Kind | Reason |
| --- | --- | --- | --- |
| `fat:73` | `data/data/ani/bg_qm.pac` | PAC | census `IsPac` requires a printable ASCII name; the name bytes are non-ASCII |
| `fat:6365` | `data/data/menu/bg_lv5.pac` | PAC | same non-ASCII name rule |
| `fat:3239` | `data/data/effect/ev99_liner.gp1` | GPC1 | packed `.gp1`; census `Unpack` handles only LZ10 |
| `fat:3240` | `data/data/effect/ev99_ship.gp1` | GPC1 | packed `.gp1`; census `Unpack` handles only LZ10 |

The four nested NARC containers inside the two packed `.gp1` roots are also not opened. The
8 containers hold 30 member occurrences.

### Count+offset

The census does not know the count+offset container shape. The inventory opens the five
`tdata` PAC containers (`fat:7514!0..4`) and lists their 85 children. This is the case that the
shared contract still describes as refused; see section 6.

## 4. Unique contents

| Measure | Census | Inventory |
| --- | ---: | ---: |
| Unique contents | 54,463 | 55,471 |
| Overlap | 54,463 | 54,463 |
| Census-only | 0 | — |
| Inventory-only | — | 1,008 |

The 1,008 inventory-only unique contents are:

| Source | Unique contents |
| --- | ---: |
| Members under census-unopened containers | 824 |
| Gaps | 176 |
| Regions | 8 |
| **Total** | **1,008** |

The 824 member contents split by cause: 705 nested PAC, 60 PAC NUL refusal, 26 recognition
limit, 33 CountOffset. Every census unique content is present in the inventory.

## 5. Bytes

| Measure | Bytes |
| --- | ---: |
| Census total occurrence bytes | 487,482,319 |
| Inventory total occurrence bytes | 547,648,458 |
| Difference | 60,166,139 |
| Difference: member occurrences | 47,007,972 |
| Difference: regions | 960,585 |
| Difference: gaps | 12,197,582 |

The byte difference is not a ROM size difference. Both runs cover the same 268,435,456-byte
ROM. The difference is the sum of the additional occurrence rows.

## 6. The older 26,264 figure

The older census note says 26,264 member occurrences are hidden. That figure equals
`26,349 - 85`: it excludes the 85 CountOffset children, which were not in the inventory when
the note was written. It is consistent with this run.

The older note also says 514 duplicate ROM package rows and 558 member container rows. Those
figures are not the same measure as the exact content-repeat count here. The exact count is 570
content-repeat containers: 516 root and 54 member. The 26,264 hidden-member figure reconciles
exactly when the 85 CountOffset children are added.

## 7. Contract note

The shared contract at `875b9f9` still names `fat:7514!0..4` as refused PAC rows with 85
unlisted children. The current producer parses them as CountOffset containers and lists all 85
children. I did not edit the contract. Proposed change: remove the stale case and set `PDR=0`
for this producer.

## 8. Conclusion

The 70,211 census and the 104,031 inventory do not measure the same population. The census is a
first-occurrence sample of FAT entries and NARC/GPC/PAC members. The inventory is every
occurrence, including repeated container content, nested PAC, CountOffset, non-FAT regions and
gaps. The difference is fully accounted for by the table in section 3 and the identities in
section 2.
