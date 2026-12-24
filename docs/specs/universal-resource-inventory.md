# Universal resource inventory contract

Schema version 1. Producer: `src/DqixDesktop/Data/DqixUniversalInventory.cs`, driver: `tests/census/Invoke-DqixUniversalInventory.ps1` (which compiles that producer).
The inventory is read-only for the ROM and for the prepared workspace. It writes `universal-inventory.json`
(all entries) and `universal-inventory-summary.json` (counts only) to `-Out`. Repeated runs on the same
ROM and workspace state give byte-identical files.

## Separation of jobs

* **Discovery** locates bytes and assigns a stable ID. It never drops an entry. A resource stays in the
  inventory when identification or interpretation fails.
* **Identification** records a format and category with a confidence. When bytes and name give no reliable
  identity, the entry stays with `IdentificationStatus = unknown`; the inventory does not guess.
* **Interpretation** is the verdict of the existing readers (`NarcReader`, `DqixGpcVerifier`,
  `DqixGraphics.ReadPac`, `DqixLzDecompressor`) and the existing `DqixCensusRules` structure check.
  The inventory adds no decoder.

## Entry fields (every entry)

| Field | Type | Meaning |
| --- | --- | --- |
| `OriginalFilename` | string | Leaf name. NARC/GPC/PAC member name, or the FNT/file name, or the region/gap name. Readers fall back to `memberN` / numeric names when a container has no name table. |
| `ResourceId` | string | Stable identity. See "Identity". |
| `SourceContainer` | string | `ROM` for a FAT file, region or gap. For a member: the original path of its parent resource (`a.gp2`, `a.gp2!b.narc`). |
| `OriginalPath` | string | Human path. `data/<fnt path>`, `overlay/overlay_NNNN.bin`, `overlay7/overlay_NNNN.bin`, `<parent>!<member name>` recursively, `region/<name>`, `unreferenced/0xA..0xB`. Never a workspace path. |
| `Offset` | number | ROM offset for a FAT file/region/gap. Offset of the member bytes inside the parent container's decoded byte image for a member. `-1` when not applicable. |
| `CompressedSize` | number | Bytes stored in the source: FAT range length, container record stored length, region/gap length. |
| `DecompressedSize` | number | Decoded byte length where a wrapper or container reports one (LZ10/LZ11 wrapper, GPC2 compact member, packed `.gp1`, decoded GPC1); `-1` when not applicable. |
| `DetectedFormat` | string | Format token from content magic first, then the name rule (`NARC`, `GPC1`, `GPC2`, `PAC`, `BMD0`, `BTX0`, `COL2`, `SPR`, `LZ10` wrapper-only, `unknown`, ...). |
| `DetectionConfidence` | string | `confirmed` (content magic or table/table structure), `probable` (name/extension rule only), `wrapper-only` (wrapper decoded, payload unknown), `none`. |
| `ResourceCategory` | string | Category. Uses the existing family vocabulary (`package`, `texture`, `model`, `animation`, `audio`, `movie`, `sprite`, `text`, `font`, `map`, `script`, `collision`, `cell`, `cell-animation`, `minimap`, `minimap-manifest`, `sequence`, `screen-layer`, `event-script`, `battle-action`, `data-table`, `effect-table`, `sound-defines`, `texture-member`) plus `code` (ROM code/header/overlay), `rom-region` (banner), `unreferenced` (gap with no FAT entry), `unknown`. |
| `ParentResourceId` | string | `""` for a top-level entry; otherwise the parent entry `ResourceId`. |
| `ChildCount` | number | Direct members enumerated below this entry. `0` for a leaf or a refused container. |
| `ExtractionAvailability` | string | `workspace` (extracted file in prepared workspace matches SHA-256; `WorkspacePath` set), `on-demand` (bytes located and readable from ROM/container; no verified workspace file), `mismatch` (workspace file exists but differs), `unavailable`. |
| `ParsingStatus` | string | `parsed` (container opened and members enumerated), `validated` (wrapper or structure check passed), `refused` (existing reader/check refused; `ParseMessage` says why), `not-attempted`. |
| `IdentificationStatus` | string | `identified` (content-confirmed), `probable` (name/extension or wrapper only), `unknown`. |
| `WorkspacePath` | string | Path under the workspace root, `/` separated, only when a workspace file maps to the entry; `""` otherwise. |
| `Size` | number | Byte length of the entry's bytes as discovered (decoded member bytes when a container decoded it). |
| `SHA256` | string | Lowercase SHA-256 of those bytes. Used for duplicates and extraction integrity. |
| `Signature` | string | Existing census signature token: 4 printable characters or `0x` plus up to 4 hex bytes, `(empty)`. |
| `ParseMessage` | string | Reader refusal/validation detail, or enumerations count. |
| `DuplicateOf` | string | `""` for the first occurrence of a SHA-256; otherwise the `ResourceId` of the first occurrence. |
| `Depth` | number | `0` for FAT files/regions/gaps; member nesting depth (`1` for a direct member, up to 16). |
| `Layer` | string | `rom` (FAT file), `member`, `region` (non-FAT ROM region), `gap` (unreferenced ROM range). |
| `Note` | string | Extra note: version-control leftover (`.svn`), unreferenced range reason, workspace mismatch reason. Unreferenced gap rows get the proven reason from `docs/workbench/v1-unreferenced-research-2026-12-23.md` when the ROM bytes prove it: `erased-0xFF inter-file alignment padding to 512-byte file boundary`, `erased-0xFF ROM tail` or `DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset`. Other gaps keep `no FAT entry and no named region covers this range`. |

## Identity

* Top-level FAT file: `fat:<index>` where `<index>` is the 0-based FAT entry index.
* Container member: `<parentId>!<memberIndex>` where `<memberIndex>` is the member index in that
  container (NARC/PAC record index, GPC index). IDs are independent of names and of other runs.
* Non-FAT ROM region: `region:<name>` with names `header`, `fnt-table`, `fat-table`, `arm9-image`,
  `arm7-image`, `arm9-overlay-table`, `arm7-overlay-table`, `banner`.
* Unreferenced ROM range: `gap:0x<start 8-hex>`.

### Proven gap reasons in `Note` (schema 1, no field or count change)

On the accepted ROM the producer records one of three proven reasons in `Note` for
all 7,463 gap rows: 7,461 `erased-0xFF inter-file alignment padding to 512-byte file
boundary` rows (all-`0xFF`, 4..508 bytes, end on a 512-byte boundary), 1 `erased-0xFF ROM
tail` row (all-`0xFF`, ends at the ROM image end) and 1 `DSi extended-header hash slots +
RSA-1024 signature; platform metadata, not a game asset` row (the mixed `0x200..0x4000`
gap). IDs, layers, family, rows, bytes and all other fields are unchanged. An existing
inventory with the older neutral note still loads; rerun the `inventory` stage to refresh
the note in a prepared workspace.

Duplicate content never changes identity: two equal FAT files or two equal container occurrences have
different IDs, each gets its own entries, and `DuplicateOf` links to the first occurrence by SHA-256.
Every container occurrence is expanded; a repeated content hash is not skipped. Recursion stops only on
a container hash already in its own ancestor chain or at depth 16. A container that a reader refuses is
still an entry with `ParsingStatus = refused`, `DetectionConfidence = confirmed`, and its reason in
`ParseMessage`; its members are not invented.

## Summary (`universal-inventory-summary.json`)

Top-level keys: `SchemaVersion`, `Kind` (`dqix-universal-resource-inventory-summary`), `Rom`
(`SHA256`, `Bytes`, `GameCode`, `Title`, `MakerCode`), `Method`, `Summary`.
`Summary` keys: `TotalEntries`; `Layers` (`RomFiles`, `ArchiveMembers`, `NonFatRegions`, `Gaps`);
`UniqueContents`, `DuplicateOccurrences`, `DuplicateGroups`, `DuplicateGroupsTop` (top 20 by count);
`IdentifiedEntries`, `ProbableEntries`, `UnknownEntries`, `RefusedEntries`;
`Categories` (`Category`, `Occurrences`, `UniqueContents`, `Bytes`); `Extraction` (`Workspace`,
`OnDemand`, `Mismatch`, `Unavailable`); `Containers` (`Discovered`, `Opened`, `Refused`, `Kinds`,
`MaxDepth`, `DepthHistogram`, `DepthGuard`, `ContentRepeatPolicy`); `BytePartition` (`RomBytes`,
`FatEntryBytes`, `RegionBytes`, `GapBytes`, `OverlapBytes`, `CoveredBytes`, `Matches`);
`WorkspaceCheck` (`Checked`, `Workspace`, `FilesInWorkspaceUnpacked`, `MappedFiles`, `Matched`,
`MismatchedCount`, `MissingCount`, `UnmappedCount`, `MismatchPaths`, `MissingPaths`, `UnmappedPaths`);
`Invariants` (`UniqueIds`, `ParentsValid`, `ChildCountsValid`, `DuplicateLinksValid`,
`ByteCoverageComplete`, `CountsReconcile`).

`UnknownEntries` counts entries whose `IdentificationStatus` is `unknown`; this includes
`unreferenced` gaps (which are located bytes, not identified game resources) and `unknown` category
entries such as `.svn-base` leftovers and placeholder bytes. Use `ResourceCategory` and `Layer` to
separate them in a view.

## Notes for a GUI consumer

* Build the view from `Entries` only; do not rescan files. Use `ResourceId` as the stable key and
  `ParentResourceId`/`ChildCount` for trees. `OriginalPath` is for display; `WorkspacePath` and
  `ExtractionAvailability` say whether a verified file exists on disk now.
* Show `IdentificationStatus` and `DetectionConfidence` beside `DetectedFormat`; show `ParsingStatus`
  and `ParseMessage` when `refused`. Keep `unknown`, `wrapper-only` and `refused` rows visible.
* `Layer = gap` / `ResourceCategory = unreferenced` are ROM ranges with no file owner; list them
  separately from game resources if desired, but keep them in the inventory.
* Output files are UTF-8 without BOM, CRLF, deterministic key order.

## Bounded reads: what the GUI should use for hex inspection (measured 2026-12-15)

Measurement basis: USA ROM `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`; accepted workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`; inventory run
`C:/Users/johnn/Desktop/v1-acceptance/a2-universal/inventory-run2/`.

* **On-disk file (workspace file or an extracted member):** call
  `DqixAllFiles.ReadHexRange(path, offset, length)` for hex, or
  `DqixAllFiles.ReadRange(path, offset, length)` for bytes. `ReadRange` opens a `FileStream`,
  seeks to `offset`, and reads only `length` bytes (a length of 0 or less reads from `offset` to
  EOF, capped at `Int32.MaxValue`). This is the supported bounded read for hex inspection.
* **Byte range of one member inside a package:** **no bounded call exists today.** The archive
  readers (`DqixArchiveView`, `DqixArchiveTree`, `DqixArchiveMemberActions`) read the whole
  package into memory (`File.ReadAllBytes`/`byte[]`) and materialise every member's `byte[]`
  (`DqixArchiveMember.Data`, `DqixArchiveEntry.Data`, `DqixArchiveMemberView.Data`). There is
  no offset/length API for bytes inside an archive. `DqixAllFiles.ReadRange` takes a file path and
  cannot address bytes inside a package. For member hex, the GUI should extract one member (the
  call below) to a file outside the protected workspace, then call
  `DqixAllFiles.ReadHexRange` on that extracted file; or show the already-materialised bytes with
  `DqixAllFiles.RenderHex(member.Data, limit)` as the current All Files panel does. `ShowByteRange`
  uses `ReadHexRange` only for on-disk `entry.FullPath`.
* **Archive limits:** `DqixArchiveView.MaxArchiveBytes = 67,108,864` (64 MiB) refuses a package
  larger than 64 MiB with `InvalidDataException`: `Archive size <n> exceeds 67108864 bytes.`
  `DqixArchiveView.MaxMembers = 8,192` per container; `DqixArchiveTree.MaxDepth = 3`;
  `DqixArchiveTree.MaxEntries = 20,000`. Nested expansion (`DqixArchiveTree.IsArchive`) covers
  only `NARC`, `GPC1`, `GPC2`, not `PAC`, prefixed or count+offset containers.
* **Real limit for a member inside a large package:** 64 MiB is the archive-view **package** cap,
  not a per-member cap. The backing readers cap GPC input and aggregate decoded output at
  `DqixGpcVerifier.Limit = 134,217,728` bytes (128 MiB); `DqixAssetContainers.DecodeLz10` caps a
  member LZ10 decode at 128 MiB; `DqixLzDecompressor` caps an LZ10/LZ11 wrapper output at 16 MiB.
  NARC and PAC readers have no fixed size cap beyond 32-bit bounds and one in-memory `byte[]`.
  On the measured ROM no package reaches 64 MiB: largest root container **15,843,860 B**
  (`data/data/pack_lv5/enemy.gp2`), largest member **161,696 B**
  (`data/data/scenario/questmsg.gp2!questmsg_fr.bin`), largest ROM file **38,382,624 B**
  (`data/data/sound/bgm.sdat`); no member is >64 MiB (88,959 members measured). The 64 MiB cap
  therefore refuses no real member in this ROM. If a future package exceeds 64 MiB, the existing
  archive panel refuses it before listing; a GUI needs a bounded member reader that does not
  exist yet (or must use the 128 MiB GPC reader) to read one member without materialising all.

## On-demand extraction (measured 2026-12-15)

Same ROM, workspace and inventory run as above. `ExtractionAvailability` counts: `workspace`
7,521, `on-demand` **96,425**, `mismatch` 0, `unavailable` 0. The 96,425 on-demand entries are:

| Layer / kind | Entries |
|---|---:|
| `Layer = member` | 88,959 (depth 1: 78,824; depth 2: 4,107; depth 3: 6,028) |
| `Layer = gap` (`unreferenced`) | 7,463 |
| `Layer = region` (`region:fnt-table`, `region:fat-table`, `region:banner`) | 3 |

All 7,516 FAT root files are `workspace`; no on-demand entry is a root FAT file. There is **no
single universal production call that takes an inventory `ResourceId` or `OriginalPath` and
extracts it**. The GUI must use the existing entry points below.

### Root region or gap (3 regions + 7,463 gaps)

* Call `DqixAllFiles.ReadRange(romPath, entry.Offset, (int)entry.Size)` with the read-only ROM
  path and the entry's `Offset` and `Size`. This seeks the ROM file and reads only that range.
  There is no dedicated single-call exporter for a ROM range: the GUI must write the bytes to a
  new destination through `DqixExportRules.RequireNewFile(destination, "export file name")`
  (which refuses protected locations, existing files and invalid names).

### Member inside a root package (path accepted by `DqixArchiveTree`)

* The root package file is `workspace/UNPACKED/<root OriginalPath>` (all 7,516 root files exist
  in the accepted workspace). Build a `DqixArchiveMemberView` with `Path` set to the member's
  path inside that root as `DqixArchiveTree` names it: join the `!`-separated segments after the
  root with `/`; use `#<memberIndex>` for unnamed members. Then call:
  `DqixArchiveMemberActions.Export(rootArchivePath, view, destination)`.
* `DqixArchiveMemberActions.Export` returns the lowercase SHA-256 hex of the written member.
  It reads the whole root archive (`File.ReadAllBytes`), calls `DqixArchiveTree.Read` (which
  calls `DqixArchiveView.Read` and expands every member into memory) and writes exactly one
  matching entry with `DqixArchiveTree.ExportMember`.
* **Limits:** root package ≤64 MiB (`MaxArchiveBytes`), ≤8,192 members per opened container
  (`MaxMembers`), ≤20,000 expanded entries (`DqixArchiveTree.MaxEntries`), nested expansion only
  for `NARC`/`GPC1`/`GPC2` and at most `MaxDepth = 3` (root + 2 nested levels; inventory max depth
  is 3). Every nested view is also subject to the 64 MiB/8,192-member limits. GPC input and
  aggregate decoded output are capped at 128 MiB; a member LZ10 decode is capped at 128 MiB.
  The root archive is re-read and all members are materialised on each export. `Members()`
  refuses to list root `PAC`, prefixed, count+offset or non-NARC/GPC1/GPC2 packages (returns
  null), although `Export()` itself can resolve a direct member path in a root PAC/prefixed view
  when the caller supplies the path. Nested containers inside a PAC, prefixed or count+offset
  ancestor are not expanded by `DqixArchiveTree` and cannot be exported with this call.
  Measured inventory entries with a PAC/prefixed ancestor: 2,227 member occurrences with `.pac`
  in `OriginalPath`, 24 with `.gp1` (includes root-direct members, which `Export()` can resolve
  when given the path; nested PAC/prefixed members are the unsupported part). `DqixArchiveExtraction`
  (`ExtractNarc`, `ExtractGpc`) and `DqixArchiveActions.Export` extract **all** members of one
  container into a folder and are not a single-member on-demand call; they also do not add
  bounded reads or nested PAC/prefixed support.
* **Refusal error the GUI gets:** `Export` throws before writing; the existing browser method
  `ExportSelectedArchiveMember` catches it and returns null with status text
  `"<member path> - member export refused: <error.Message>"`. Exact messages include:
  `ArgumentException("A member is required.")`; `FileNotFoundException("Archive source is
  missing.")`; `InvalidDataException("Archive size <n> exceeds 67108864 bytes.")`;
  `InvalidDataException("NARC member count <n> exceeds 8192.")` or
  `"GPC member count <n> exceeds 8192."`; `InvalidDataException("Archive \"<source>\" expands
  past 20000 entries.")`; `InvalidDataException("Archive \"<source>\" has no member
  \"<memberPath>\".")`; `InvalidDataException("Member \"<memberPath>\" has no bytes.")`;
  `InvalidDataException` from `DqixArchiveTree.CheckName` for an invalid member file name; and
  `IOException` from `DqixExportRules.RequireNewFile` such as `Export refused: "<full>" already
  holds <name>; choose a new name.` or a protected-location message. Deeper reader refusals
  propagate as `InvalidDataException` with that reader's message (for example GPC bounded-limit
  or framing errors, PAC/NARC parse errors). For a root `PAC`/prefixed package when the GUI calls
  `DqixArchiveMemberActions.Members` to get the list, it gets **null** and no member list, not an
  exception message.
