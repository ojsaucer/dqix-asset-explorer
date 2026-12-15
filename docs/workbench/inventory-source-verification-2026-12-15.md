# Universal inventory source-location verification, 2026-12-15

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
- Method: three independent checks over the same inventory and ROM.

## 1. Direct ROM reslice

The verifier parsed the NDS header and FAT table directly from the ROM. It did not use the
inventory's own offsets as input. It then compared each top-level row with the ROM bytes.

| Layer | Checked | Offset and size matched | SHA-256 matched | Failures |
| --- | ---: | ---: | ---: | ---: |
| FAT entries (`fat:<index>`) | 7,516 | 7,516 | 7,516 | 0 |
| Named regions (`region:<name>`) | 8 | 8 | 8 | 0 |
| Gaps (`gap:0x<start>`) | 7,463 | 7,463 | 7,463 | 0 |
| **Total** | **14,987** | **14,987** | **14,987** | **0** |

The gap list was derived independently as the complement of all FAT ranges and named regions.
It matched the inventory gap list exactly: 7,463 ranges, no overlap, no missing span.

## 2. Full content hash through `DqixResourceAccess`

The audit opened one `DqixResourceSession` on the real ROM. For every row it called
`session.Size(id)`, read the full row in chunks of at most 1,048,576 bytes with
`session.ReadRange`, and compared the SHA-256 with the inventory row.

| Measure | Value |
| --- | ---: |
| Rows checked | 104,031 |
| Size matched | 104,031 |
| Full SHA-256 matched | 104,031 |
| Failures | 0 |
| Bytes hashed | 547,648,458 |

This covers FAT rows, regions, gaps and all 89,044 member occurrences, including nested
containers, compressed GPC2 members, PAC members and CountOffset members.

## 3. Parent and source relationship

The verifier checked every row:

- A top-level row has `ParentResourceId=""`, `SourceContainer="ROM"` and `Depth=0`.
- A member row names an earlier parent row with `ChildCount>0` and `ParsingStatus=parsed`.
- The member ID is `<parentId>!<index>` and the index is in `0..ChildCount-1`.
- `Depth == parent.Depth + 1`; the parent chain has no cycle and ends at a top-level row.
- `SourceContainer == parent.OriginalPath`.
- `OriginalPath == parent.OriginalPath + "!" + member name`; `OriginalFilename` is the leaf
  name. 296 member names contain a `/` (for example `.svn/entries`), so the leaf name is shorter
  than the full member name. This is valid.
- `Offset >= 0`, `CompressedSize >= 0`, `Size >= 0`, and
  `Offset + CompressedSize <= parent decoded byte length`.
- Every parent `ChildCount` equals the number of child rows.

| Measure | Value |
| --- | ---: |
| Rows with valid parent/source relationship | 104,031 |
| Percent | 100.000000% |
| Errors | 0 |
| Member names with `/` | 296 |
| Rows without a parent (top-level) | 14,987 |
| Rows with a parent (members) | 89,044 |

## 4. Byte partition

| Part | Bytes |
| --- | ---: |
| ROM | 268,435,456 |
| FAT entries | 255,277,289 |
| Named regions | 960,585 |
| Gaps | 12,197,582 |
| Overlap | 0 |
| Covered | 256,237,874 |
| Covered + gaps | 268,435,456 |
| Unexplored | 0 |
| `Matches` | true |

## 5. Result

| Contract term | Count | Percent |
| --- | ---: | ---: |
| Valid source locations (`VSL`) | 104,031 | 100.000000% |
| Resources without a verified source location | 0 | 0.000000% |

Every row has a verified source location. No row failed the offset, size, parent, depth or
SHA-256 check.

## 6. Limits

- The direct reslice is independent for top-level FAT rows, regions and gaps.
- Member rows are resolved through the production `DqixResourceAccess` helper. This is the
  supported access path, not a second decoder. The helper applies the recorded wrapper and
  container transforms.
- This report verifies reading and hashing. It does not claim export success. The inventory
  workspace check separately verified 7,521 existing files by SHA-256; 96,510 rows are
  on-demand.
- No synthetic fixture is used as real-ROM evidence. The synthetic suite is reported
  separately.
