# Universal resource inventory contract

Schema version 1. Producer: `tests/census/DqixUniversalInventory.cs`, driver: `tests/census/Invoke-DqixUniversalInventory.ps1`.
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
| `Note` | string | Extra note: version-control leftover (`.svn`), unreferenced range reason, workspace mismatch reason. |

## Identity

* Top-level FAT file: `fat:<index>` where `<index>` is the 0-based FAT entry index.
* Container member: `<parentId>!<memberIndex>` where `<memberIndex>` is the member index in that
  container (NARC/PAC record index, GPC index). IDs are independent of names and of other runs.
* Non-FAT ROM region: `region:<name>` with names `header`, `fnt-table`, `fat-table`, `arm9-image`,
  `arm7-image`, `arm9-overlay-table`, `arm7-overlay-table`, `banner`.
* Unreferenced ROM range: `gap:0x<start 8-hex>`.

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
