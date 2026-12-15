# Universal inventory actual schema and All Files access contract

Status: handoff note for Agent 3. Canonical head checked: `release/v1.0-integration` at
`118ef1eb1ee0b31127d5acd16962266b9f2ec982`. Producer: `tests/census/DqixUniversalInventory.cs`,
driver: `tests/census/Invoke-DqixUniversalInventory.ps1`. Access helper: `DqixResourceAccess.cs`.
This note records what the code and the generated real-ROM data actually do. It supersedes the
older "Bounded reads" and "On-demand extraction" sections of `universal-resource-inventory.md`.

## 1. Actual inventory document

`universal-inventory.json` is UTF-8 without BOM, CRLF, deterministic key order. Top-level keys:
`SchemaVersion` (1), `Kind` (`dqix-universal-resource-inventory`), `Rom` (`Bytes`, `GameCode`,
`MakerCode`, `SHA256`, `Title`), `Method`, `Summary`, `Entries`.

`universal-inventory-summary.json` has top-level keys `SchemaVersion`, `Kind`
(`dqix-universal-resource-inventory-summary`), `Rom`, `Method`, `Summary`. `Summary` has
`TotalEntries`; `Layers` (`RomFiles`, `ArchiveMembers`, `NonFatRegions`, `Gaps`); `UniqueContents`,
`DuplicateOccurrences`, `DuplicateGroups`, `DuplicateGroupsTop`; `IdentifiedEntries`,
`ProbableEntries`, `UnknownEntries`, `RefusedEntries`; `Categories` (`Category`, `Occurrences`,
`UniqueContents`, `Bytes`); `Extraction` (`Workspace`, `OnDemand`, `Mismatch`, `Unavailable`);
`Containers` (`Discovered`, `Opened`, `Refused`, `Kinds`, `MaxDepth`, `DepthHistogram`,
`DepthGuard`, `ContentRepeatPolicy`); `BytePartition` (`RomBytes`, `FatEntryBytes`, `RegionBytes`,
`GapBytes`, `OverlapBytes`, `CoveredBytes`, `Matches`); `WorkspaceCheck`; `Invariants`.

Each object in `Entries` has these 24 fields, in this write order:

| Field | Type | Actual meaning |
| --- | --- | --- |
| `OriginalFilename` | string | Leaf name: container member name, FNT/file name, region name file, or gap file name. Unnamed members fall back to `memberN` / `NNNN.bin`. |
| `ResourceId` | string | Stable primary key for this occurrence. See section 2. |
| `SourceContainer` | string | `ROM` for a FAT file, region or gap; otherwise the parent's `OriginalPath`. |
| `OriginalPath` | string | Display path (`data/...`, `overlay/...`, `region/...`, `unreferenced/A..B`, or `parentPath!memberName` recursively). Never a workspace path. |
| `Offset` | number | ROM offset for `Layer=rom`/`region`/`gap`; offset of the member's bytes inside the parent container's decoded byte image for `Layer=member`; `-1` when not applicable. |
| `CompressedSize` | number | Stored bytes: FAT range length, container record stored length, or region/gap length. |
| `DecompressedSize` | number | Decoded length where a wrapper or container reports one; `-1` otherwise. |
| `DetectedFormat` | string | Content magic first, then name rule (`NARC`, `GPC1`, `GPC2`, `PAC`, `BMD0`, `BTX0`, `COL2`, `SPR`, `LZ10`, `unknown`, ...). |
| `DetectionConfidence` | string | `confirmed`, `probable`, `wrapper-only`, or `none`. |
| `ResourceCategory` | string | Family vocabulary plus `code`, `rom-region`, `unreferenced`, `unknown`. |
| `ParentResourceId` | string | `""` for top-level; otherwise the parent row's `ResourceId`. |
| `ChildCount` | number | Direct members enumerated below this row; `0` for a leaf or refused container. |
| `ExtractionAvailability` | string | `workspace` (matching workspace file), `on-demand` (bytes located, no verified workspace file), `mismatch`, `unavailable`. |
| `ParsingStatus` | string | `parsed`, `validated`, `refused`, `not-attempted`. |
| `IdentificationStatus` | string | `identified`, `probable`, `unknown`. |
| `WorkspacePath` | string | `/`-separated path under the workspace root when mapped; `""` otherwise. |
| `Size` | number | Byte length of the row's bytes (decoded bytes for compressed members/wrappers). |
| `SHA256` | string | Lowercase SHA-256 of those bytes. |
| `Signature` | string | Census signature token: printable characters or `0x` plus hex bytes. |
| `ParseMessage` | string | Reader refusal/validation detail or member count. |
| `DuplicateOf` | string | `""` for the first occurrence of a SHA-256; otherwise the first occurrence's `ResourceId`. |
| `Depth` | number | `0` top-level; member nesting depth (guard 16; real ROM max 3). |
| `Layer` | string | `rom`, `member`, `region`, `gap`. |
| `Note` | string | Extra note, such as version-control leftover or an unreferenced-gap reason. |

Note on portability: the code stores the supplied absolute workspace path in
`Summary.WorkspaceCheck.Workspace`; do not copy that path into portable output claims.

## 2. Stable resource identity rules (as implemented)

Identity is one `ResourceId` per occurrence; content identity is `SHA256`. Duplicate content does
not merge rows: every occurrence keeps its own `ResourceId`, and later occurrences set `DuplicateOf` to
the first occurrence's `ResourceId`. There is no separate occurrence-ID field.

- **FAT entry:** `fat:<0-based FAT index>` in decimal, no padding. `Layer=rom`, `Depth=0`,
  `SourceContainer=ROM`. Example: `fat:41`, `data/data/ani/bg_btl3.pac`, offset `71600640`, size
  `14720`, SHA-256 `ce900f68...`.
- **Region:** `region:<name>` with `header`, `fnt-table`, `fat-table`, `arm9-image`, `arm7-image`,
  `arm9-overlay-table`, `arm7-overlay-table`, plus `banner` only when the header banner offset is
  positive and inside the ROM. `Layer=region`, `Depth=0`, `SourceContainer=ROM`. Real ROM has 8:
  `region:header`, `region:fnt-table`, `region:fat-table`, `region:arm9-image`,
  `region:arm7-image`, `region:arm9-overlay-table`, `region:arm7-overlay-table` (zero bytes in this
  ROM), `region:banner`.
- **Gap:** `gap:0x<8 uppercase hex digits start>`. `Layer=gap`, `Depth=0`, `SourceContainer=ROM`,
  `DetectedFormat=unknown`, `DetectionConfidence=none`, `ResourceCategory=unreferenced`,
  `IdentificationStatus=unknown`, `OriginalPath=unreferenced/0xA..0xB`. Example: `gap:0x00000200`
  offset `512`, size `15872`.
- **Nested archive (container row):** the container is itself an ordinary row with its own
  `ResourceId` and `ParentResourceId`; it has `ChildCount > 0` and `ParsingStatus=parsed` when opened.
  Example: `fat:42` (`data/data/ani/bg_cm_ec.gp2`, GPC2, `ChildCount=1`) contains `fat:42!0`
  (`data/data/ani/bg_cm_ec.gp2!bg_cm_ec.pac`, PAC, `ChildCount=9`, `Depth=1`).
- **Member occurrence:** `<parent ResourceId>!<0-based member index>` with decimal index, one `!`
  per nesting level. `Layer=member`, `ParentResourceId=parent`, `Depth=parent.Depth+1`,
  `SourceContainer=parent.OriginalPath`, `OriginalPath=parent.OriginalPath + "!" + memberName`,
  `WorkspacePath=""`, `ExtractionAvailability=on-demand`. Example: `fat:42!0!0` and
  `fat:1475!34!1` (`Depth=2`). Every container occurrence is expanded; recursion stops only on an
  ancestor-chain content-hash cycle or at depth 16. IDs depend only on ROM bytes, container order and
  member index: not on names, workspace path, absolute host path, timestamp or enumeration order.

## 3. Unknown resources and refused rows

Discovery never drops a row. An unidentified resource stays in `Entries` with
`IdentificationStatus=unknown`; bytes, `ResourceId`, location, `Size`, `SHA256` and `Signature` are
still recorded. `ResourceCategory=unknown` (or `unreferenced` for gaps); `DetectedFormat` may be
`unknown` or a wrapper (`LZ10`/`LZ11` with `DetectionConfidence=wrapper-only`). Real ROM counts:
- `UnknownEntries=8489`: gaps `7463`; member `LZ10` wrapper-only `504`; member unknown `516`;
  ROM unknown `6` (total non-gap unknown `1026`).
- `ParsingStatus=refused` counts `314`: member `BMED=12`, member `BMMP=283`, member `DAT=13`,
  member `PAC=5`, ROM `SADL=1`. These rows still carry raw bytes and remain readable/extractable as
  opaque bytes; their `ParseMessage` records the reason.
- Examples: `fat:1475!52` (`data/data/bin/btarc.nsarc!.svn/entries`, unknown, version-control note);
  `fat:4974!0` (`B00M0000.bats`, LZ10 wrapper-only); `fat:5473!0` (`BMED`, refused structure check).

Unknown, wrapper-only and refused rows must stay visible in All Files. Raw bytes are available by
`ResourceId` through `DqixResourceAccess`; do not replace missing identification with a guess.

## 4. Real-ROM coverage and reproducible evidence

ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 bytes, SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`. Workspace read only:
`C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.

Counts from a fresh canonical re-run:
```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ./tests/census/Invoke-DqixUniversalInventory.ps1 `
  -Rom C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds `
  -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f `
  -Out C:\Users\johnn\Desktop\v1-acceptance\a2-universal\directive-2026-12-15\inv-run1
```
- `TotalEntries=103946`: `RomFiles=7516` (FAT), `ArchiveMembers=88959`, `NonFatRegions=8`,
  `Gaps=7463`.
- Containers discovered/opened/refused: `8188 / 8188 / 0`; kinds `NARC=6049`, `GPC2=1671`,
  `PAC=466`, `GPC1=2`; max depth `3`; depth histogram `0:14987, 1:78824, 2:4107, 3:6028`.
- Byte partition: 268,435,456 = 255,277,289 FAT + 960,585 regions + 12,197,582 gaps, with
  0 overlap; `CoveredBytes=256237874`; `Matches=true`. Invariants all true.
- Re-run output matched inventory-run2/run3 byte-for-byte: inventory SHA-256
  `df7bfbe1da34d5ae213de23a8aa16685d1cf5c7cdd399b464674b3b3c1d00816` (71,784,333 bytes);
  summary SHA-256 `29ff71fdc4337f6588bd7049c60645f943ed445e39aab8bcfe0e1d5b1926c12c`.
  Re-run elapsed `41.63 s`. Workspace check matched `7521/7521`, mismatch 0, missing 0, unmapped 0.
- Canonical access audit against all 103,946 rows: `SizeFailures=0`, `ReadFailures=0`; full stream
  hash through `session.ReadRange` over every row: `HashOk=103946`, `Failures=0`, total
  `547611788` bytes hashed; all `2251/2251` entries with `.pac!` or `.gp1!` paths extracted with matching SHA-256; all
  `70/70` distinct layer+format+parse+identification+bucket samples extracted with matching SHA-256;
  count+offset direct child `fat:7514!2!0` size 38 extracted and matched; deep nested range read
  `fat:1475!34!1` offset 128 matched ROM bytes at absolute offset 77582628 with true hex offset.
- Limits: `MaxRangeBytes=1048576` per call; GPC compressed/decoded input cap 128 MiB; LZ10/LZ11
  wrapper cap 16 MiB; PAC cap 100,000 entries; count+offset cap 1,000,000 entries; NARC count field
  65,535; GPC count field 4,095. Real ROM peaks: container 15,843,860 B, member 161,696 B,
  child count 1,385; no row hits a cap; no real package exceeds 64 MiB or 8,192 members.

No inventory row failed read or extraction: all 103,946 rows resolved, matched their size, and
matched their inventory SHA-256 from bytes read through `DqixResourceAccess`; extraction passed for
all 70 observed kind/state buckets and for all 2,251 PAC/packed-GP1 rows. The only remaining gap is
discoverability, not reading:
five `data/data/tmap/tdata.gp2!tdata_*.pac` rows (`fat:7514!0` through `fat:7514!4`) are
count+offset packages. The inventory producer marks them `DetectedFormat=PAC` (probable),
`ParsingStatus=refused`, `ChildCount=0` with `ParseMessage="refused: no NARC, GPC1/GPC2 (plain or
prefixed) or PAC magic."`; their 85 child members (17 each) have no inventory rows. The access
helper resolves those child IDs directly (`fat:7514!2!0` etc), but Agent 3 must not synthesize rows:
only rows supplied by the inventory are listed. Adding these rows requires a reviewed inventory
producer/schema change, not a parallel scanner in All Files.

## 5. Agent 3 contract: consume the inventory and one read/extract path

1. **Source of rows.** Load `universal-inventory.json` (the one inventory output). Do not rescan the
   ROM or workspace, do not build a second index, and do not use old archive views (`DqixArchiveView`,
   `DqixArchiveTree`) or the local `DqixUniversalResourceAccess` copy in `AllFilesPage.cs` for bytes.
   Validate `SchemaVersion==1` and `Kind=="dqix-universal-resource-inventory"`, reject duplicate
   `ResourceId`s, and build the view from `Entries` only.
2. **Entry to look up.** Key every row by `ResourceId`. Use `ParentResourceId` + `ChildCount` for the
   tree; `OriginalFilename` and `OriginalPath` are display labels only. Keep every row, including
   `IdentificationStatus=unknown`, `DetectionConfidence=wrapper-only`, `ParsingStatus=refused` and
   `Layer=gap`. Use `DuplicateOf` to show duplicate occurrences; never merge them. Show
   `DetectedFormat`, `DetectionConfidence`, `ResourceCategory`, `IdentificationStatus`,
   `ParsingStatus`/`ParseMessage` (reason when refused), `ExtractionAvailability`, `WorkspacePath`,
   `Layer`, `Depth`, `Offset`, `CompressedSize`, `DecompressedSize`, `Size`, `SHA256` and `Signature`
   from the row. `Offset`/`Layer` are provenance; `ReadRange` offsets below are offsets **inside the
   row's own bytes** (0..`Size`).
3. **Use the one production access helper.** Root `DqixResourceAccess.cs` is already compiled into
   `src/DqixDesktop/DqixDesktop.csproj` via `..\..\*.cs`; do not add another parser/extractor.
   Open one `DqixResourceSession` per ROM and dispose it when the page closes:
   ```csharp
   using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
   {
       long size = session.Size(row.ResourceId); // equals row.Size
       byte[] bytes = session.ReadRange(row.ResourceId, offset, length);
       string hex = session.ReadHexRange(row.ResourceId, offset, length);
       string sha256 = session.Extract(row.ResourceId, newDestinationPath, workspaceRoot);
   }
   ```
   Static convenience overloads exist on `DqixResourceAccess` for all four calls (one fresh session
   per call). Check `session.Size(id) == row.Size` when validating a row. `ReadRange`:
   `offset >= 0` and `offset <= Size`; `offset == Size` returns an empty array; `length >= 0`;
   `length == 0` returns up to `1048576` bytes; `length > 1048576` throws; EOF truncates to the exact
   remaining bytes; it never materialises the whole package. `ReadHexRange` uses the same range and
   limits, returns `"(empty file)"` for zero bytes, otherwise CRLF-separated lines starting with the
   true 8-hex-digit resource-relative offset, 16 hex columns, and `|ASCII|`. `Extract` takes a new
   destination path, refuses protected locations including `preparedWorkspaceRoot` (pass the
   workspace root), writes with `CreateNew`, deletes the partial output on a copy-loop exception,
   and returns the lowercase SHA-256; compare it with `row.SHA256`. Never write into the prepared workspace or ROM;
   `WorkspacePath` is display/verification metadata, not a second byte source.
4. **Error cases to surface, not hide.** Keep the row visible and show the exception message in the
   row/status; do not fall back to a legacy reader.
   - `ArgumentException("A ResourceId is required.", "resourceId")`;
     `ArgumentException("Invalid resource id: " + id, "resourceId")`;
     `ArgumentOutOfRangeException("resourceId", "FAT file index N is outside the ROM file count M.")`;
     `ArgumentException("Unknown ROM region id: region:" + name, "resourceId")`;
     `ArgumentException("Unknown ROM gap id: gap:0xXXXXXXXX", "resourceId")`.
   - `ArgumentOutOfRangeException` with messages `Offset must not be negative.`,
     `Offset is past the end of the resource.`, `Length must not be negative.`, or
     `Range read exceeds the per-call cap of 1048576 bytes.`; `ObjectDisposedException("DqixResourceSession")`.
   - Container/reader errors are `InvalidDataException`, for example
     `Member index N is outside container member count M.`,
     `Container reader did not recognise the bytes for member lookup.`,
     `Count+offset entry N has an invalid range.`, plus reader parse/cap messages such as
     `PAC entry limit exceeded.`, `GPC range is outside the source.`, `no NARC stamp`,
     `Unsupported PAC header (a tdata pack needs another decoder).`; truncated data can throw
     `EndOfStreamException("Unexpected end of resource bytes.")`.
   - Extraction destination errors: `ArgumentException("A destination file is required.", "destinationPath")`;
     `DqixExportRules.RequireNewFile` throws `ArgumentException` for a missing/invalid/too-long
     plain file name (for example `The resource export file name is not a plain file name: "<name>".`)
     and `IOException` such as
     `Export refused: "<full>" already holds <file>; choose a new name.` or
     `Export refused: the resource export file name "<full>" is inside a protected location "<guard>". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.`
     The session also rejects the ROM path and `preparedWorkspaceRoot` with its own protected-location
     `IOException` using the same wording. Opening failures include
     `ArgumentException("ROM path is required.", "romPath")` and
     `FileNotFoundException("ROM not found: " + romPath, "romPath")`.
5. **Count+offset note for Agent 3.** Only look up `ResourceId`s that exist in `Entries`. The five
   `fat:7514!0..4` containers currently have `ChildCount=0`; do not invent child IDs in the page.
   When the inventory owner adds those rows, the same lookup and `DqixResourceAccess` calls work
   unchanged.
