# Resource accounting contract

Status: shared contract for V1.0 universal access. Date: 2026-12-15. Owners:
Agent 2 (inventory producer and reconciliation), Agent 3 (All Files consumer),
Agent 1 (integration, receipts and release evidence). Canonical baseline:
`release/v1.0-integration`. Count examples use the canonical USA-ROM inventory
measured on 2026-12-15: 104,031 entries, 8,193 opened containers, 0 refused
containers, inventory SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.

This contract fixes the accounting terms used by the Universal Inventory
(`universal-inventory.json`, `universal-inventory-summary.json`, SchemaVersion 1,
`DqixUniversalInventory.cs`) and the All Files browser (`DqixResourceAccess.cs`).
It extends, and does not replace, `universal-resource-inventory.md` and
`all-files-resource-access-contract.md`. If this contract and the schema
description disagree, this contract wins for counts and the code wins for
field names until both agree.

## 1. Accounting unit and rules

- **Occurrence row** (or **entry**): one object in `Entries` in
  `universal-inventory.json`. An occurrence is one place bytes appear: a FAT
  file, a named non-FAT ROM region, an unreferenced ROM gap, or one member of a
  container occurrence. A row can also describe a container.
- **Resource**: the logical content, named by its lowercase `SHA256`. One
  resource can have many occurrence rows. `ResourceId` identifies an occurrence,
  not a resource.
- All counts are integers over one inventory document and one ROM identity
  (`Rom.SHA256`, `Rom.Bytes`). Do not mix counts from different ROM hashes,
  schemas, builds or runs.
- Every count below is reproducible by a query over `Entries` and `Summary`
  with no filesystem enumeration and no culture-dependent sort.
- Counts are not "physical files", "game assets", "supported formats" or
  "unique resources" unless the specific term below says so.

## 2. Required count definitions

| Term | Definition and test rule | Schema mapping |
| --- | --- | --- |
| Total entries (`TE`) | Number of rows in `Entries`. Test: `TE == Count(Entries) == Layers.RomFiles + Layers.ArchiveMembers + Layers.NonFatRegions + Layers.Gaps`. A container row is one entry. | `Summary.TotalEntries`, `Summary.Layers` |
| Physical filesystem entries (`PFE`) | Number of distinct real files on a filesystem that are named by rows, counted once per normalised path, excluding directories, reparse points and archive-internal members. For a prepared workspace report `WorkspaceFiles` = distinct non-empty `WorkspacePath` values that exist as regular files; reconcile with `WorkspaceCheck.FilesInWorkspaceUnpacked` and name any unmapped file. For the ROM report `RomFileEntries` = distinct top-level physical byte ranges with `Layer=rom` or `Layer=region`, merging identical `(Offset,Size)` ranges; do not include `Layer=gap`. `PFE = WorkspaceFiles + RomFileEntries` only when both surfaces are reported; otherwise report the two parts separately and never call one total `PFE`. Test: no path is counted twice; every counted path exists; no `Layer=member` row is counted. | Not serialised in SchemaVersion 1 summary. Derive from `Entries.WorkspacePath`, `Layer`, `Offset`, `Size`; the next summary revision must add `PhysicalFilesystemEntries` with both parts. |
| Nested archive occurrences (`NAO`) | Number of rows with `Layer=member` (`Depth >= 1`). Every occurrence inside any container at any depth is counted once, including members of nested containers and container rows that are themselves members. Test: `NAO == Layers.ArchiveMembers == Count(Layer == "member")`; every such row has a non-empty `ParentResourceId` and `Depth == parent.Depth + 1`. | `Summary.Layers.ArchiveMembers` |
| Container occurrences (`CO`) | Number of rows that describe a recognised container occurrence, independent of whether it opened. Test: `CO == Containers.Discovered == Containers.Opened + Containers.Refused`; every discovered container is either opened (`ParsingStatus=parsed`) or refused (`ParsingStatus=refused`), and no refused row is counted as opened. A container occurrence is one row and is also counted once in `TE` (and in `NAO` if `Layer=member`). | `Summary.Containers.Discovered`, `Opened`, `Refused`, `Kinds` |
| Unique content hashes (`UCH`) | Number of distinct lowercase `SHA256` values across all rows. The hash of empty bytes is one value. Test: `UCH == Count(Distinct Entries.SHA256)`. This counts distinct byte content, not distinct game resources or formats. | `Summary.UniqueContents` |
| Duplicate occurrences (`DO`) | Number of rows after the first occurrence for their `SHA256`. Test: `DO == TE - UCH`; each row with non-empty `DuplicateOf` names the first row with the same `SHA256` and that first row has `DuplicateOf == ""`; duplicate rows are never removed or merged. Duplicate groups = number of hashes with two or more rows; test: `DuplicateGroups == Count(groups with Occurrences >= 2)`. | `Summary.DuplicateOccurrences`, `DuplicateGroups`, `DuplicateGroupsTop`, entry `DuplicateOf` |
| Unknown resources (`UR`) | Number of rows with `IdentificationStatus=unknown`. Includes unidentified game bytes, wrapper-only payloads and unreferenced gaps. Test: `UR == UnknownEntries == Count(IdentificationStatus == "unknown")`; split by `Layer` and `ResourceCategory` in every report so gaps are not reported as unknown game resources. An unknown row still has `ResourceId`, location, `Size`, `SHA256` and `Signature`. | `Summary.UnknownEntries` |
| Refused resources (`RR`) | Number of rows with `ParsingStatus=refused`. A refusal means an existing reader or structure check refused the row; the row keeps its raw bytes and reason in `ParseMessage`. Refused is not a pass, not skipped and not the same as unknown; count overlaps explicitly (`unknown and refused`) when reporting both. Test: `RR == RefusedEntries == Count(ParsingStatus == "refused")`. | `Summary.RefusedEntries`, entry `ParsingStatus`, `ParseMessage` |
| Partially discovered resources (`PDR`) | Number of rows whose outer bytes are recorded but whose child occurrences or byte coverage are not complete. A row is partially discovered when any of these holds: (a) a container reader stopped after enumerating some children, (b) the row is a recognised container format with `ParsingStatus=refused` and `ChildCount=0`, (c) a depth guard, cycle guard or size/entry cap stopped expansion, or (d) the producer cannot prove that all bytes of a declared container are enumerated. Test: each `PDR` row names a reason; `PDR` is disjoint from proven-complete opened containers; normal leaves and gaps are not `PDR`. For the canonical producer on the USA ROM, `PDR = 0`: all 8,193 discovered containers are opened (`Containers.Refused = 0`), no depth, cycle or cap stop occurs, and the five `tdata` PAC containers `fat:7514!0..4` are parsed `CountOffset` containers with 17 children each (85 child rows present, browsable and extractable). | Not serialised in SchemaVersion 1 summary. `Summary.PartiallyDiscoveredEntries` (and a per-row reason or note) would be a schema v2 field; do not add it now. Until then derive `PDR` from refused container rows and stop reasons; it is 0 when none exist. |
| Valid source location (`VSL`) | A row has a valid source location only when all checks pass: (1) `Layer=rom`, `region` or `gap` has `ParentResourceId=""`; `Layer=member` names an earlier parent row with `ChildCount>0` and `ParsingStatus=parsed`. (2) `Offset>=0`, `CompressedSize>=0`, `Size>=0`, and the stored range lies inside its source: `Offset+CompressedSize <= Rom.Bytes` for top-level ROM rows, or inside the parent's decoded byte length for member rows. (3) The parent chain has no cycle, starts at a top-level row, and has `Depth <= 16` with `Depth == chain length`. (4) Reslicing the source ROM/container from the recorded parent, offset and size and applying only the recorded wrapper/container transform gives `Size` bytes with lowercase SHA-256 equal to `SHA256`. `VSL` = count of rows passing all four checks. Test: slice every row (or a registered fixture plus a real-ROM audit) and compare `SHA256` and length; any failure names the `ResourceId` and fails the check. | Source fields: `Layer`, `ParentResourceId`, `SourceContainer`, `OriginalPath`, `Offset`, `CompressedSize`, `DecompressedSize`, `Size`, `SHA256`, `Depth`. No `VSL` summary field in SchemaVersion 1; add `ValidSourceLocations` in the next summary revision. |
| Unexplored ROM regions (`UUR`) | Count and byte total of ROM spans that no row covers after the inventory partition is applied. For one ROM, `UnexploredBytes = Rom.Bytes - CoveredBytes - GapBytes`; valid partition requires `OverlapBytes == 0`, `CoveredBytes + GapBytes == Rom.Bytes`, hence `UnexploredBytes == 0` and `UUR == 0`. If not zero, list every unexplored span as offset and length and mark coverage incomplete. This is not the same as unreferenced ROM gap rows: a gap is located, sized and hashed (`Layer=gap`, `ResourceCategory=unreferenced`), while an unexplored region is bytes with no row at all. Test: assert `BytePartition.Matches == true`, `OverlapBytes == 0`, and `UnexploredBytes == 0`; if a producer skips a region, the test fails instead of hiding it. | `Summary.BytePartition` (`RomBytes`, `FatEntryBytes`, `RegionBytes`, `GapBytes`, `OverlapBytes`, `CoveredBytes`, `Matches`) and `Summary.Layers.Gaps`; add `UnexploredBytes` and `UnexploredRegions` in the next summary revision. |

### Reconciliation identities (all must hold in a gate test)

1. `TE == Layers.RomFiles + Layers.ArchiveMembers + Layers.NonFatRegions + Layers.Gaps`
2. `NAO == Layers.ArchiveMembers`
3. `CO == Containers.Opened + Containers.Refused`
4. `DO == TE - UniqueContents`
5. `UR + (TE - UR) == TE`, and `UR` splits by `Layer` into gaps plus non-gap unknown rows
6. `RR <= TE`; a row may be both unknown and refused, so do not add `UR + RR` as a partition
7. `PDR <= RR` only for refused container rows; opened containers with all children enumerated are not `PDR`. For the canonical producer, `PDR = 0` and `RR = 309`; the 309 refused rows are non-container formats (BMED 12, BMMP 283, DAT 13, SADL 1), so no refused container row has `ChildCount = 0`
8. `VSL == TE` in a complete inventory; every failed row is listed by `ResourceId`
9. `CoveredBytes + GapBytes == Rom.Bytes`, `OverlapBytes == 0`, `UnexploredBytes == 0`, `BytePartition.Matches == true`

## 3. What the Universal Inventory guarantees

- Every row in `Entries` has a stable `ResourceId`, a source layer, a parent
  link, an offset and size, a lowercase `SHA256`, a detected format with
  confidence, a category, identification status, parsing status and extraction
  availability. Unknown, wrapper-only and refused rows stay in the document.
- Every container occurrence that the existing readers recognise and open is
  expanded at every occurrence, up to the depth guard 16; cycles stop only on
  the ancestor chain; duplicate content rows stay separate with `DuplicateOf`.
- Output is deterministic for the same ROM, schema and producer code: UTF-8
  without BOM, CRLF, fixed key order, fixed line endings and no timestamps or
  host paths in `Entries`.
- The ROM is read only. The workspace is read only. The inventory never writes
  into either.
- The byte partition reconciles the ROM when the producer completes: no
  overlap, no unassigned bytes, and every gap is a recorded row with offset,
  size and hash.
- When the reslice audit passes, every row's bytes can be read through the
  production access helper and match the recorded length and `SHA256`.

## 4. What the Universal Inventory cannot guarantee

- It cannot identify bytes that no reader or rule identifies. `unknown`,
  `probable` and `wrapper-only` are real states, not temporary errors.
- It cannot guarantee child rows for members of a container that a reader
  refuses or does not support. This is a general limit only: the canonical
  USA-ROM inventory has 0 refused containers, and all 85 children of the five
  `tdata` PAC containers (`fat:7514!0..4`, parsed as `CountOffset`) are present
  as inventory rows. Any future refused or unsupported container can still
  have unlisted children and must be reported as a refusal.
- It cannot prove complete coverage inside a refused or partially discovered
  container from the outer byte partition alone.
- It cannot turn `UniqueContents` into a count of distinct game assets, formats
  or playable resources. Two occurrences with the same bytes can have different
  roles, names or locations.
- It cannot guarantee a workspace file for every row: `on-demand` rows have
  located bytes but no verified workspace file, and `WorkspacePath` is empty.
- It cannot guarantee that an unreferenced gap is unused or meaningless; it
  only records that no FAT entry or named region covers those bytes.
- It cannot guarantee correct decode, preview, export or in-game appearance for
  any family; those are separate family contracts and tests.
- It cannot guarantee counts across schema versions or producer commits without
  regenerating the inventory and recording the new hash.

## 5. What All Files guarantees

- It lists exactly the rows loaded from one validated inventory document
  (`SchemaVersion == 1`, `Kind == "dqix-universal-resource-inventory"`), keyed by
  `ResourceId`. It does not rescan the ROM or workspace, build a second index,
  or synthesise rows that the inventory did not supply.
- Every row stays visible, including `IdentificationStatus=unknown`,
  `DetectionConfidence=wrapper-only`, `ParsingStatus=refused`, `Layer=gap` and
  duplicate occurrences. Counts, labels and status shown in All Files come from
  the inventory row and must equal this contract's counts for the same document.
- It reads and exports bytes only through `DqixResourceAccess` /
  `DqixResourceSession` (one session per ROM) and supports bounded ranges
  (`ReadRange`, `ReadHexRange`, maximum 1,048,576 bytes per call) and raw export
  to a new destination path outside the ROM, prepared workspace and protected
  locations.
- It shows the refusal reason and source location for refused/unknown rows, and
  never replaces missing identification with a guess.

## 6. What All Files cannot guarantee

- It cannot show child rows for members that the inventory does not contain.
  It must not invent those `ResourceId`s. In the canonical USA-ROM inventory
  the five `tdata` PAC containers `fat:7514!0..4` are parsed `CountOffset` rows
  with all 17 children each (85 rows) present, browsable and extractable; the
  general limitation applies only to rows the producer refuses or misses.
- It cannot show a resource that the producer missed or a member inside a
  refused/partially discovered container; adding those rows needs a reviewed
  producer/schema change, not a parallel scanner in the browser.
- It cannot guarantee preview or decoded export for every listed row; it
  guarantees listing, bounded raw read and raw export where the access helper
  supports the container.
- It cannot write into the ROM, the prepared workspace or a protected location,
  and it cannot bypass those guards.
- It cannot guarantee a workspace file for every row; `on-demand` rows are read
  from the ROM/container bytes through the access helper.
- It cannot guarantee in-game correctness, complete game coverage or that a
  row is a distinct logical game resource; it presents occurrence rows and
  their content hashes.

## 7. Required evidence for this contract

A registered ROM-free suite must validate the reconciliation identities and
refusal/unknown/partial/determinism rules on a synthetic fixture, and a
real-checkpoint audit must validate `VSL`, `UUR`, byte partition and counts on
the accepted USA ROM (`SHA-256
a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`) with its
SHA-256, commit, method and workspace recorded. A skip is not a pass. Do not
report a synthetic fixture result as real-ROM verification.
