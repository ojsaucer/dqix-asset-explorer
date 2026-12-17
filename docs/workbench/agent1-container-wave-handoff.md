# Agent 1 container handoff: Wave 1 and Wave 2

Branch: `work/agent1`, pushed to `gitlab-dqix`.

- Wave 1 (NARC and PAC container reader, Packages panel, All Files routes) was committed
  as `0384a3f` and accepted for review.
- Wave 2 (CountOffset and GPC1 container reading/listing/routing, named tdata section
  refusal, and this reference record) is in the Wave 2 commit on `work/agent1`.

## Reference repository record (Jay's campaign rule)

Every format was checked against these six repositories before the reader changes.
The clones were shallow, read-only, outside the project (`%TEMP%\dqix-refs`).

| Repository | Exact commit checked |
|---|---|
| https://github.com/recompsmith/Dragon-Quest-IX-Modern | `052943b8ee519cea23e8d48d0baac214b489c8f3` |
| https://github.com/birabittoh/DQ9Recompiled | `51dc7350d74e75c1ff252ae351fd226a90908842` |
| https://github.com/ZevyaDev/dqix-decomp/tree/decomp-matching | `a106274e8358f70e2f37ddad5edafc97205ac1cf` |
| https://github.com/DQIX/dqix-decomp | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` |
| https://github.com/ojsaucer/DQIX-3DS | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` |
| https://github.com/sackchief/dqix-enhanced | `49060dd7f1f44797264d44a157acfa60bfc13ab4` |

`ZevyaDev/dqix-decomp` branch `decomp-matching` has byte-identical copies of
`include/Resource/PAC.h`, `src/Resource/PAC.cpp`, `include/Filesystem/GPC.h` and
`src/Filesystem/GPC.cpp` to the `DQIX/dqix-decomp` files cited below (`cmp` reported
identical). Other files were checked in the repository cited.

### NARC

Reference implementations checked:

- `DQIX/dqix-decomp`: `include/NitroSDK/Filesystem/NarcHandle.h` and
  `src/NitroSDK/Filesystem/NarcHandle.cpp`: `IsFileValidNarc` (line 15),
  `NarcHandle::Initialize` (line 30), `NarcHandle::GetFileByIndex` (line 113).
- `recompsmith/Dragon-Quest-IX-Modern`: `tools/npc3d/nds.py`, `narc` (line 26).
- `birabittoh/DQ9Recompiled`: `scripts/l5_archive.py`, `is_narc` (line 139) and
  `read_narc` (line 143); `src/hooks/l5_archive.h`, `ReadNarc` (line 203).
- `ojsaucer/DQIX-3DS`: `tools/dqixnarc.py`, `parse` (line 70).

What was used: the existing `DqixAssetContainers.ReadNarc` and
`DqixArchiveView.FromNarc` code path (NARC stamp, BTAF/FATB file table, BTNF name
table), exposed through `DqixContainerReader`/`DqixContainerView` and the Packages
panel. No reference guess was copied into a new parser.

What was verified on our ROM: 6,049 inventory NARC rows route to Packages (Wave 1
and Wave 2 checks). Real `s224a.chr` opens, lists its 4 named members including
`stand.nsbtp`, extracts that member with the decoded SHA-256, and exports the
original bytes byte-identically. The nested `bgii20_de.pac` member of
`bgii20.gp2` reads as NARC with its 3 members.

What stays unknown: only the observed NARC blocks and CP932 names were exercised;
unusual BTNF directory layouts or non-CP932 names were not found in the samples
and were not invented.

### PAC

Reference implementations checked:

- `DQIX/dqix-decomp`: `include/Resource/PAC.h` and `src/Resource/PAC.cpp`:
  `PACInnerFileHeader` (line 3), `GetPACInnerFileHeader` (line 23),
  `GetFileInPAC` (line 50), `GetFileInPACByIndex` (line 61),
  `GetNumFilesInPAC` (line 122).
- `ZevyaDev/dqix-decomp` `decomp-matching`: byte-identical `PAC.h` and `PAC.cpp`.
- `birabittoh/DQ9Recompiled`: `scripts/ja-convert.py`, `pac_members` (line 750):
  0x50-byte record header, name at 0, data start/size/next at offsets
  0x40/0x44/0x48.

What was used: the existing `DqixGraphics.ReadPac` path (80-byte record, header
value 80 at +64, size at +68, padded step at +72), exposed through
`DqixArchiveView.FromPac` and `DqixContainerReader`/`DqixContainerView`. This
matches the decomp record shape and the measured ROM headers.

What was verified on our ROM: all 466 PAC inventory rows route to Packages. Real
`bg_btl3.pac` opens with 13 named members, extracts members with matching SHA-256,
and exports its original bytes byte-identically. `battleaction.dat` opens as a PAC
by header, not extension, with 53 members including `sp009.bact`. Nested
`bg_cm_ec.pac` in `bg_cm_ec.gp2` reads with its 9 members. 2,086 PAC descendants
route to their own viewers; the one BEFF has its named effect-table refusal.

What stays unknown: zero-length or non-80-byte PAC records were not present in
the samples; the reader keeps its existing record validation.

### CountOffset

Reference implementations checked: none of the six repositories implements a
generic parser named `CountOffset`. The closest direct layout implementations are:

- `birabittoh/DQ9Recompiled`: `scripts/ja-convert.py`, `tdata_ops` (line 914):
  `u32` section count, `count` little-endian `u32` offsets, sections back to back;
  sections 4, 11, 13 and 16 are text-bearing; a text entry is `u16 8`, `u16`
  length, then CP932 bytes; section 16 rows carry boss data and text.
- `sackchief/dqix-enhanced`: `tools/cheats/catalog.py`, `legacy_bosses` (line
  176): reads `tdata.gp2` member `tdata_en.pac`, takes the section 16 offset at
  `4 + 4 * 16`, then a `u16` count and fixed/typed rows.

What was used: the existing project layout rule in `DqixArchiveView.TryCountOffset`
and `FromCountOffset` plus the matching cap/layout in `DqixUniversalInventory`
and `DqixResourceAccess`: `u32 count`, ascending `u32 offsets` starting after the
table, each member running to the next offset or file end, unnamed members indexed
0..n-1. `DqixContainerReader` now recognizes this shape only for `.pac` paths,
matching `DqixUniversalInventory` and `DqixResourceAccess`; it lists members,
opens the container in Packages, and extracts unnamed members as `0000.bin`,
`0001.bin`, etc.

What was verified on our ROM: 5 real CountOffset rows (`fat:7514!0` through
`fat:7514!4` = `tdata_fr.pac`, `tdata_en.pac`, `tdata_it.pac`, `tdata_de.pac`,
`tdata_es.pac`, each child count 17) route to Packages. All five package members
decode from `tdata.gp2` with inventory-matching size and SHA-256. The real
`tdata_fr.pac` header is `u32 count = 17`, first offset 72, member 16 offset 6963.
All 85 members across the 5 containers match the inventory offsets, sizes and
SHA-256. The panel lists 17 unnamed members (`#0`..`#16`), extracts `0000.bin`
with the inventory SHA-256, exports all 17 files, and exports the original
container bytes byte-identically.

What stays unknown: no single viewer format is named for all 17 sections. The
references only document the text sections 4, 11, 13 and 16 and the section 16
boss rows; the full schemas of the other sections and their semantics are not
established by the references or ROM samples. Therefore the 85 `.bin` descendant
rows are not routed to a guessed viewer. `DqixAllFilesRoute` gives them the named
refusal `No viewer for treasure-map tdata CountOffset section (.bin member of
tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer
format.` rather than `Unknown entry`.

### GPC1

Reference implementations checked:

- `DQIX/dqix-decomp`: `include/Filesystem/GPC.h` (`GPCFile::Header`,
  `GPCFile::FileEntry`), `src/Filesystem/GPCSignatures.cpp` (`GPC1`/`GPC2`
  versions), and `src/Filesystem/GPC.cpp`: `GetGPCInnerFileByCRC` (line 108),
  `LoadAndDecompressGPCHeaderAndInnerFileInfo` (line 145),
  `DecompressFileFromGPC` (line 243).
- `ZevyaDev/dqix-decomp` `decomp-matching`: byte-identical `GPC.h` and `GPC.cpp`.
- `birabittoh/DQ9Recompiled`: `scripts/l5_archive.py`, `read_gpc2` (line 117) and
  `read_gpc2_stored` (line 192); `src/hooks/l5_archive.h`, `ReadGpc2` (line 154).
- `recompsmith/Dragon-Quest-IX-Modern`: `tools/npc3d/level5.py`, `gpc` (line 52).
- `ojsaucer/DQIX-3DS`: `tools/dqixgpc.py`, `parse` (line 83).
- `sackchief/dqix-enhanced`: `tools/cheats/rom_text.py`, `gpc2` (line 135).

How GPC1 differs from GPC2 (verified against the references and our reader):

- The decomp `GetGPCInnerFileByCRC` accepts only the `GPC1` signature and reads
  member bytes as stored (`GetGPCInnerFile` uses `firstFileOffset + offset`, size
  `compressedSizeBytes`); `DecompressFileFromGPC` returns those bytes directly when
  `isUncompressed` is set, which the GPC1 path has set.
- The decomp `LoadAndDecompressGPCHeaderAndInnerFileInfo` checks for the `GPC2`
  signature and decompresses the header and inner file-info table; GPC2 metadata
  is compressed in streams sized by prefix headers, and GPC2 member data is
  decompressed unless the GPC2 `isUncompressed` flag is set.
- `DqixGpcVerifier.Read` encodes the same split: GPC1 uses raw member table and
  names and marks all members uncompressed; GPC2 requires compressed metadata
  prefix lengths that match the header and decompresses members unless the flag
  bit is set.
- Our two real `.gp1` rows add a 4-byte outer compression prefix before the inner
  `GPC1` stream. `ev99_liner.gp1` starts `61 31 01 00` (LZ10 method 1, decoded
  length 9772) and `ev99_ship.gp1` starts `21 50 01 00` (LZ10 method 1, decoded
  length 10756); the inner `GPC1` stamp starts at offset 5 in both. The decomp
  GPC functions describe the inner GPC format; the outer prefix is handled by the
  existing measured `DqixGpcVerifier.Decode`/`DqixArchiveView.TryPrefixed` path
  and verified on the ROM bytes. No reference was used to invent an outer format.

What was used: `DqixContainerReader` now detects the 4-byte prefixed GPC1 form
and raw GPC1, and delegates to existing `DqixArchiveView.Read` (which uses
`DqixGpcVerifier`) so the original prefixed bytes are retained for export while
members are listed from the decoded inner GPC1. The Packages panel treats
`prefixed-GPC1` as a container; All Files routes `package / GPC1` rows to
Packages. Raw GPC1 rows still use the existing Packages package path.

What was verified on our ROM: both GPC1 rows `fat:3239` (`ev99_liner.gp1`) and
`fat:3240` (`ev99_ship.gp1`) route to Packages. Both decode to inner GPC1 with
`Uncompressed = true`, 2 stored NARC members each, matching inventory child names,
sizes and SHA-256 (`ev999993200.chr`, `ev999993210.chr`; `ev999993100.chr`,
`ev999993110.chr`). The panel scans both `.gp1` files as `prefixed-GPC1`, opens
`ev99_liner.gp1` with 2 named members, member extraction keeps the GPC1 names,
original export keeps the prefixed source bytes byte-identically, and the decoded
inner GPC1 also reads directly as `GPC1` with 2 members. All 4 child NARC rows
route to Packages.

What stays unknown: only these two prefixed GPC1 files exist in the inventory, so
raw/non-prefixed GPC1 rows and other GPC1 flag/metadata variations were not found
in the ROM samples. The outer 4-byte prefix is not documented in the references
and remains a measured implementation fact backed by the two real files.

## Verification summary

- `tests/agent1/Verify-DqixContainerWave1.ps1`: 35 real assertions pass (including
  the updated Wave 2 CountOffset route/refusal expectations).
- `tests/agent1/Verify-DqixContainerWave2.ps1`: 55 real assertions pass:
  inventory 104,031 entries; 5 CountOffset containers with all 85 members checked
  against inventory offsets/sizes/SHA-256; 85 tdata `.bin` descendants get the
  named refusal and 0 get a viewer; 2 GPC1 rows with 4 NARC children; both `.gp1`
  files listed/opened/extracted; panel scan 5,928 containers.
- `Test-DqixAllFilesPage.ps1` synthetic route gate: 336 checks pass.
- `Test-DqixPackageFontViews.ps1`: 28 assertions pass with the temporary copied
  `DQIX_DATA` subset (removed after the run).
- `Test-DqixHelperDrift.ps1`: 18 checks pass; the reviewed drift record was
  refreshed for the two added src-only `OpenPackageMember` refusal lines.
- `Test-DqixTestRegistry.ps1`: 2,971 checks pass.

Measurements (real Wave 2 run): inventory load 3,829 ms; panel scan 1,658 ms
(5,928 containers); prefixed GPC1 open 29 ms; CountOffset open 6 ms.
Wave 1 rerun: inventory load 3,386 ms; panel scan 2,196 ms (5,928 containers);
PAC open 48 ms; NARC open 20 ms. No exe build and no on-screen test were run.

## Files changed for Wave 2

- `DqixTextureViewer.cs` and `src/DqixDesktop/DqixTextureViewer.cs`: container
  reader/View descriptions, prefixed-GPC1 and CountOffset sniffing, Packages panel
  branches, `OpenPackageRow` container rows, src `OpenPackageMember` CountOffset
  refusal.
- `src/DqixDesktop/Shell/AllFilesPage.cs`: CountOffset/GPC1 route to Packages and
  named tdata section refusal.
- `Test-DqixAllFilesPage.ps1`: route cases and named tdata refusal assertion.
- `tests/agent1/Verify-DqixContainerWave1.ps1`: updated CountOffset expectations
  after Wave 2.
- `tests/agent1/Verify-DqixContainerWave2.ps1`: new real Wave 2 check.
- `tests/workbench/helper-port-drift.json`: refreshed reviewed helper drift record.
- `docs/workbench/agent1-container-wave-handoff.md`: this record.

## Next category

Wave 1 and Wave 2 container work is complete for NARC, PAC, CountOffset and GPC1.
Agent 2's NAT panel wiring is intentionally not done in this turn; after Master
merges `73223db` into canonical, the next wiring task is the `Data tables` route.
