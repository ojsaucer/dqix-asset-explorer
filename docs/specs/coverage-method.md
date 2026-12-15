# Coverage method: eight populations, kept apart

Reader: `tests/readers/coverage/Invoke-DqixCoverageCensus.ps1` (read-only).
Status: the direct ROM census is measured. A prepared workspace was checked on 2026-12-15 with
the universal inventory; the coverage reader itself was not rerun with `-WorkspaceRoot`.
Measurement basis: USA ROM `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, 268,435,456 bytes; fresh
census output `C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/`; accepted
workspace `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`.

A single "coverage" number is meaningless, because one file, one container member and one
decompressed resource are different things. This method counts six measurable populations and
treats two of them (refusals, duplicates) as subsets of the occurrences.

## The eight populations

| # | population | what it counts | source |
|---|---|---|---|
| 1 | physical ROM files | files in the ROM file table | census rows with `layer = rom` |
| 2 | nested archive members | members inside a container, at any depth | census rows with `layer = member` |
| 3 | resource occurrences | every physical file and every nested member | every census row |
| 4 | unique contents | distinct content, by SHA-256 of the stored bytes | distinct `sha256` |
| 5 | workspace artifacts | files a prepared workspace holds | `DQIX_DATA/<rom>/b-<id>/` |
| 6 | code and metadata | shipped program and reviewed metadata files | `dqix-release-files.json` |
| 7 | refused structures | occurrences whose container or structure check was refused | `structure` contains `refused` |
| 8 | duplicate contents | occurrences whose content equals another occurrence | `sha256` seen more than once |

Populations 1, 2 and 3 are **never added together**. Population 3 is their sum by definition,
and population 4 is the honest count of distinct bytes. Population 5 counts *derived* files and
does not measure coverage of resources.

## Measured 2026-12-15, USA release, ROM SHA-256 `a5bbe96f…59b32`

Census output `C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/census.csv` and
`census-summary.json`; workspace checked with inventory on accepted workspace
`.../ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`.

| population | count |
|---|---|
| 1 physical ROM files | **7,516** |
| 2 nested archive members | **62,695** (census first-occurrence sample; inventory all occurrences **88,959**) |
| 3 resource occurrences | **70,211** (census rows; inventory 103,946 including 7,463 gaps and 8 regions) |
| 4 unique contents | **54,463** |
| 5 workspace artifacts | **7,521** files in `UNPACKED` on the checked workspace (7,516 FAT roots + 5 non-FAT regions; 7,521 mapped/matched, 0 mismatch/missing/unmapped) |
| 6 code and metadata | **91** files in the release allowlist on this branch, all present |
| 7 refused structures | **661** (633 unique); `ArchiveRefusals` has 189 records (179 LZ10 wrapper + 10 PAC NUL), `Members.ArchivesRefused` 10 |
| 8 duplicate contents | **15,748 rows** in 5,877 groups, 48,666,134 repeated bytes |

Structure states also sum to the occurrences: `ok` **29,309** (29,186 plain + 121 PAC + 2 prefixed
GPC), `wrapped` **7,257**, `refused` **661**, `unchecked` **32,984** — that is 70,211.

**Coverage limit measured 2026-12-15:** the census opens a container only on its first content
hash. It skips **514 duplicate ROM package rows** and **558 member container rows** without
children, hiding **26,264 member occurrences** (inventory 88,959 vs census 62,695). The census
member population is therefore a first-occurrence sample, not every game resource member.

### By family

| family | occurrences | unique contents | refused |
|---|---|---|---|
| text | 24,009 | 15,791 | 0 |
| animation | 14,846 | 11,335 | 0 |
| model | 8,787 | 8,716 | 0 |
| package | 8,089 | 7,428 | 349 |
| texture-member | 4,865 | 3,083 | 0 |
| script | 1,724 | 1,334 | 311 |
| sprite | 1,526 | 1,466 | 0 |
| texture | 1,492 | 1,340 | 0 |
| collision | 1,178 | 1,178 | 0 |
| battle-action | 930 | 620 | 0 |
| event-script | 736 | 731 | 0 |
| map | 664 | 664 | 0 |
| data-table | 303 | 289 | 0 |
| minimap | 268 | 263 | 0 |
| effect-table | 102 | 77 | 0 |
| screen-layer | 38 | 14 | 0 |
| cell | 33 | 32 | 0 |
| font | 25 | 25 | 0 |
| cell-animation | 23 | 13 | 0 |
| movie | 6 | 6 | 0 |
| sound-defines | 4 | 4 | 1 |
| minimap-manifest | 3 | 3 | 0 |
| audio | 3 | 3 | 0 |
| unknown | 557 | 162 | 0 |

That is 24 families. The `unknown` family is large in occurrences and small in unique contents
because the same unrecognised byte patterns repeat across archives.

### Refusals by reason

| occurrences | reason as the census states it |
|---|---|
| 347 | no NARC, GPC1/GPC2 (plain or prefixed) or PAC magic. |
| 307 | type byte is not LZ10. |
| 4 | declared decoded size is below the payload header. |
| 2 | shorter than a GPC header (32 bytes). |
| 1 | no `#def` header. |

Every refused row names its reason; the reader fails if any does not.

## The reconciliation rule

The reader enforces six rules and exits 0 only when they hold. R1 to R4 hold today; R5 and R6
are reported and are the two that need a prepared workspace.

| rule | statement | today |
|---|---|---|
| R1 | physical files + nested members = occurrences, and no row has another layer | holds: 7,516 + 62,695 = 70,211 |
| R2 | unique contents + duplicate rows = occurrences, and unique contents ≤ occurrences | holds |
| R3 | every refused row names a container, a member and a reason | holds |
| R4 | `ok` + `wrapped` + `refused` + `unchecked` = occurrences | holds |
| R5 | the release allowlist is readable and holds at least one file | holds (91, none missing here) |
| R6 | with a workspace named, the `UNPACKED` directory holds exactly one file per physical ROM file | coverage reader not run with workspace; inventory check on accepted workspace found 7,521 files (7,516 FAT roots + 5 non-FAT regions), all 7,521 mapped/matched |

**The rule for R6 in words.** The prepared `UNPACKED` tree is the ROM re-written file by file:
one file per ROM file table entry, same stored bytes. Therefore `UNPACKED` file count must equal
population 1, not population 3, and no member count enters the comparison. A workspace's other
directories (`TEXTURE_EXPORT`, `TEXTURE_2D`, `TEXTURE_MAPS`, `TEXTURE_CANDIDATES`,
`TEXTURE_CONTEXT`, `TEXTURE_METADATA`, `TEXTURE_LIBRARY`, `SYMBOL_LIBRARY_ROM`,
`FONT_MASK_LIBRARY`, `checkpoint`) are population 5 and are never compared to a resource count.

## Exclusions, each with its reason

1. **Refused structures (661; 633 unique)** are counted as occurrences and as refusals. They are
   not counted as decoded resources. Their members were never enumerated, so they do not enter
   population 2. Separately, `ArchiveRefusals` lists 189 refusal records (179 LZ10 wrapper + 10
   PAC NUL), and `Members.ArchivesRefused` is 10.
2. **Unchecked rows (32,984)** are counted as occurrences. The census did not try to interpret
   them, so they are not claimed as decoded. `unchecked` is not a pass.
3. **Wrapped rows (7,257)** are one occurrence each: the census decompressed the outer wrapper
   and the row names the result. The wrapper itself is not counted a second time.
4. **Duplicate rows (15,748)** count once each in population 3 and once in population 8. They
   are not removed from population 3, because two occurrences really exist on the cartridge.
5. **Population 5 is derived, not covered.** A texture may write four files, a model may write
   none. Workspace files are reported per stage and never compared to a resource count.
6. **Population 6 is code, not content.** The 91 allowlisted files on this branch ship with the
   program; they are not ROM content. The main repo's list holds 94 entries because it carries
   three files this branch does not, and that difference is a release-tree fact, not coverage.
7. **No fabricated entries.** A member that a container's own table does not list is not
   counted anywhere, even if bytes look like a resource.
8. **First-occurrence skip (census limitation).** The census does not open a repeated container
   content after its first SHA-256. On 2026-12-15 this skipped 514 duplicate ROM package rows and
   558 member container rows and hid 26,264 member occurrences (inventory 88,959 vs census
   62,695). The universal inventory expands every occurrence; the census figures in this document
   cover only the first occurrence of each container content.

## Reproduce

```bash
powershell -NoProfile -File tests/readers/coverage/Invoke-DqixCoverageCensus.ps1 \
    -Census <census.csv> -Out <coverage>
# with a prepared workspace:
powershell -NoProfile -File tests/readers/coverage/Invoke-DqixCoverageCensus.ps1 \
    -Census <census.csv> -WorkspaceRoot "DQIX_DATA/<romhash16>/b-<id>" -Out <coverage>
```

The reader writes `coverage-populations.csv`, `coverage-refusals.csv`, `coverage-summary.json`
and `coverage-report.txt`, and exits 0 only when R1 to R6 hold. It never prepares, extracts or
writes into a workspace.
