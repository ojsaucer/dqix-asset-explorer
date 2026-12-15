# Universal inventory duplicate analysis, 2026-12-15

Status: **Real-data Verified**. Owner: Agent 2.

## Measurement basis

- ROM: USA `YDQE`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
  268,435,456 bytes.
- Inventory: `universal-inventory.json`, SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 entries,
  SchemaVersion 1, producer commit `915b7ac8`.
- Branch head at measurement: `875b9f9c` (docs-only contract commit).
- Hardware: Intel Core i7-9750H, 6 cores / 12 logical processors, 17,009,004,544 bytes RAM,
  Windows 11 Home 10.0.26300.
- Method: count distinct lowercase `SHA256` values over `Entries`; link every later occurrence
  to the first occurrence; verify every `DuplicateOf` link. No row is removed or merged.

## 1. Top line

| Measure | Value |
| --- | ---: |
| Total entries | 104,031 |
| Unique content hashes | 55,471 |
| Duplicate occurrences | 48,560 |
| Duplicate groups | 7,499 |
| Largest group | 968 occurrences |
| Duplicate links missing | 0 |
| Duplicate links invalid | 0 |
| Total occurrence bytes | 547,648,458 |
| Unique content bytes | 457,297,404 |
| Redundant occurrence bytes | 90,351,054 |

`DuplicateOccurrences = 104,031 - 55,471 = 48,560`. Every duplicate row keeps its own
`ResourceId`; `DuplicateOf` names the first row with the same SHA-256. The first row has
`DuplicateOf=""`.

## 2. Duplicates by layer

| Layer | Occurrences | Unique contents in layer | Duplicate occurrences | Note |
| --- | ---: | ---: | ---: | --- |
| ROM (FAT) | 7,516 | 6,980 | 560 | 536 duplicate another FAT row; 24 duplicate a member row |
| Member | 89,044 | 48,351 | 40,713 | most duplicates are repeated decoded member bytes |
| Gap | 7,463 | 176 | 7,287 | repeated fill content; 968 occurrences of one 18-byte gap |
| Region | 8 | 8 | 0 | no region duplicate |
| **All rows** | **104,031** | **55,471 global** | **48,560** | layer uniques sum to 55,515 because 44 groups cross layers |

The layer unique counts add to more than the global unique count because the same bytes can
appear in more than one layer. The global count is 55,471.

## 3. Duplicate groups by layer mix

| Group composition | Groups |
| --- | ---: |
| ROM only | 100 |
| ROM + member | 44 |
| Member only | 7,215 |
| Gap only | 140 |
| **Total** | **7,499** |

The 44 ROM+member groups explain why 560 ROM rows have `DuplicateOf` while only 536 are
duplicates inside the FAT layer.

## 4. Group size distribution

| Occurrences in group | Groups |
| ---: | ---: |
| 2 | 2,179 |
| 3 | 1,369 |
| 4 | 533 |
| 5 | 260 |
| 6 | 479 |
| 7 | 306 |
| 8 | 512 |
| 9 | 277 |
| 10 | 194 |
| 11–20 | 1,096 |
| 21–50 | 213 |
| 51–100 | 59 |
| 101–968 | 22 |

The largest group has 968 occurrences. It is an 18-byte gap content at
`gap:0x04447FEE` (`unreferenced/0x04447FEE..0x04448000`). This is fill content, not a game
asset.

## 5. Top duplicate groups

| Occurrences | Size (bytes) | Primary ID | Primary path | Layer mix | Category |
| ---: | ---: | --- | --- | --- | --- |
| 968 | 18 | `gap:0x04447FEE` | `unreferenced/0x04447FEE..0x04448000` | gap | unreferenced |
| 311 | 96 | `fat:7124!41` | `data/data/scenario/R01C0.gp2!207_en.bin` | member | text |
| 311 | 112 | `fat:7124!51` | `data/data/scenario/R01C0.gp2!207_fr.bin` | member | text |
| 311 | 96 | `fat:7124!1` | `data/data/scenario/R01C0.gp2!207_es.bin` | member | text |
| 311 | 96 | `fat:7124!10` | `data/data/scenario/R01C0.gp2!207_de.bin` | member | text |
| 311 | 112 | `fat:7124!57` | `data/data/scenario/R01C0.gp2!207_it.bin` | member | text |
| 250 | 16 | `fat:3722!1` | `data/data/event/ev01350.gp2!ev01350_de.bin` | member | unknown |
| 240 | 64 | `fat:7124!23` | `data/data/scenario/R01C0.gp2!212_es.bin` | member | text |
| 223 | 176 | `fat:6451!0!0` | `data/data/pack_lv5/enemy.gp2!z065a_f.mon!z065a_f.bact` | member | battle-action |
| 214 | 348 | `gap:0x046F48A4` | `unreferenced/0x046F48A4..0x046F4A00` | gap | unreferenced |

The largest non-gap group has 311 occurrences. It is a 96-byte or 112-byte text member in
`R01C0.gp2`. Repeated text and repeated placeholder bytes are expected in this ROM.

## 6. What the duplicates mean

- Duplicate occurrences are real occurrences. They are not errors and are not removed.
- The same bytes can have different names, parents or roles. A duplicate hash does not prove
  the same game asset.
- Gap duplicates are fill content. Do not count them as game resources.
- The 90,351,054 redundant occurrence bytes are the sum of duplicate row `Size` values. This is
  not ROM storage and not a saving from deduplication.
- The duplicate links are complete and valid: 0 missing, 0 invalid.

## 7. Limits

- This analysis counts byte content. It does not prove two rows have the same game role.
- It does not test preview, export or in-game use.
- It does not claim that a duplicate group is safe to merge. The inventory keeps every
  occurrence.
