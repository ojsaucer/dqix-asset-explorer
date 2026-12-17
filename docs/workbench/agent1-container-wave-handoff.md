# Agent 1 container handoff: Wave 1 and Wave 2

Branch: `work/agent1`, pushed to `gitlab-dqix`.

- Wave 1 (NARC and PAC container reader, Packages panel, All Files routes) was committed
  as `0384a3f` and accepted for review.
- Wave 2 (CountOffset and GPC1 container reading/listing/routing, named tdata section
  refusal, and the six-repository reference record) is in commit `614617c` on
  `work/agent1`.
- This follow-up commit fixes the Wave 2 review defects: completes the six-repository
  NARC and PAC reference rows, makes the Packages panel scan name-indexed/cached instead
  of opening every workspace file, and exports the original form of a bytes-opened
  nested container under its known display name instead of `container.bin`.
- A third follow-up fixes three minor review items: `SniffKind` accepts only GPC1
  wrapper methods 0-1; `scanCache` refreshes when the root's candidate files change;
  and every candidate file, including extension-hinted `.chr`/`.gp2`/`.ambl`/`.amdj`/
  `.mse`/`.npc`/`.nsarc` files, is header-checked in parallel so a wrong-extension file
  is not misrouted.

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
`include/NitroSDK/Filesystem/NarcHandle.h`, `src/NitroSDK/Filesystem/NarcHandle.cpp`,
`src/Filesystem/FileIO.cpp`, `include/Resource/PAC.h`, `src/Resource/PAC.cpp`,
`include/Filesystem/GPC.h` and `src/Filesystem/GPC.cpp` to the `DQIX/dqix-decomp`
files cited below (`cmp` reported identical). The other files were checked in the
repository cited. The reader code carries a comment pointing to this record above
`DqixContainerView`.

### NARC

All six repositories checked for NARC:

| Repository and exact commit | File and function | Finding / use |
|---|---|---|
| `recompsmith/Dragon-Quest-IX-Modern` `052943b8ee519cea23e8d48d0baac214b489c8f3` | `tools/npc3d/nds.py`, `narc` (line 26); `runtime/mapmarks.c`, `narc_file` (line 153) | Independent NARC BTAF/BTNF reader (Python tool and C runtime). Checked; no code copied. |
| `birabittoh/DQ9Recompiled` `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/l5_archive.py`, `is_narc` (line 139), `read_narc` (line 143); `src/hooks/l5_archive.h`, `ReadNarc` (line 203) | Independent NARC reader. Checked; no code copied. |
| `ZevyaDev/dqix-decomp` `decomp-matching` `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `include/NitroSDK/Filesystem/NarcHandle.h`; `src/NitroSDK/Filesystem/NarcHandle.cpp`, `IsFileValidNarc` (line 15), `NarcHandle::Initialize` (line 30), `NarcHandle::GetFileByIndex` (line 113); `src/Filesystem/FileIO.cpp`, `GetFileInNarc` (line 136), `GetFileInNarcPermissive` (line 173) | Byte-identical to the DQIX files cited below. Checked; confirms the NARC layout. |
| `DQIX/dqix-decomp` `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | `include/NitroSDK/Filesystem/NarcHandle.h`; `src/NitroSDK/Filesystem/NarcHandle.cpp`, `IsFileValidNarc` (line 15), `NarcHandle::Initialize` (line 30), `NarcHandle::GetFileByIndex` (line 113); `src/Filesystem/FileIO.cpp`, `GetFileInNarc` (line 136), `GetFileInNarcPermissive` (line 173) | Decomp NARC validation, FAT and name lookup reference. Checked; layout matches our reader. |
| `ojsaucer/DQIX-3DS` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `tools/dqixnarc.py`, `parse` (line 70); `tools/tests/fixtures/gen_fixtures.py`, `build_narc` (line 168, fixture only) | Independent Python NARC reader. Checked; fixture generator is test-only. |
| `sackchief/dqix-enhanced` `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No generic NARC decoder found in `tools/` C/Python sources; `tools/cheats/catalog.py`, `legacy_bosses` (line 176) manually walks `BTAF`/`BTNF` of `data/tmap/param.pac` (a NARC) at lines 189-199; `tools/cheats/rom_text.py` has no NARC parser | Checked; independent confirmation of the NARC `BTAF`/`BTNF` access pattern, not a general parser. No code copied. |

What was used: the existing `DqixAssetContainers.ReadNarc` and
`DqixArchiveView.FromNarc` code path (NARC stamp, BTAF/FATB file table, BTNF name
table), exposed through `DqixContainerReader`/`DqixContainerView` and the Packages
panel. No reference guess was copied into a new parser.

What was verified on our ROM: 6,049 inventory NARC rows route to Packages (Wave 1
and Wave 2 checks). Real `s224a.chr` opens, lists its 4 named members including
`stand.nsbtp`, extracts that member with the decoded SHA-256, and exports the
original bytes byte-identically. The nested `bgii20_de.pac` member of
`bgii20.gp2` reads as NARC with its 3 members; opened from bytes it now exports
its original form as `bgii20_de.pac` (not `container.bin`).

What stays unknown: only the observed NARC blocks and CP932 names were exercised;
unusual BTNF directory layouts or non-CP932 names were not found in the samples
and were not invented. `ScanContainerFiles` reads the header of every candidate
file (including `.chr`, `.ambl`, `.amdj`, `.mse`, `.npc`, `.nsarc` and `.narc`)
and classifies it by its own bytes, so an extension hint cannot misroute a
wrong-extension file.

### PAC

All six repositories checked for PAC:

| Repository and exact commit | File and function | Finding / use |
|---|---|---|
| `recompsmith/Dragon-Quest-IX-Modern` `052943b8ee519cea23e8d48d0baac214b489c8f3` | No PAC named-record parser found in the tools/runtime Python/C sources checked; `runtime/mapmarks.c` (line 51) names `data/scenario/flditem.pac` as a NARC | Checked; no PAC record decoder found, no code used. |
| `birabittoh/DQ9Recompiled` `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/ja-convert.py`, `pac_members` (line 750): 0x50-byte record header, name at 0, data start/size/next at offsets 0x40/0x44/0x48; `scripts/l5_archive.py`, `is_named_table_pac` (line 162), `read_named_table_pac` (line 175); `src/hooks/l5_archive.h`, `ReadNamedTablePac` (line 182) | Independent animation-PAC record reader plus a separate named-table `.pac` reader. Checked; record layout matches our reader. |
| `ZevyaDev/dqix-decomp` `decomp-matching` `a106274e8358f70e2f37ddad5edafc97205ac1cf` | Byte-identical `include/Resource/PAC.h` and `src/Resource/PAC.cpp` to DQIX: `PACInnerFileHeader` (header line 3), `GetPACInnerFileHeader` (line 23), `GetFileInPAC` (line 50), `GetFileInPACByIndex` (line 61), `GetNumFilesInPAC` (line 122) | Checked; confirms the named PAC record layout. |
| `DQIX/dqix-decomp` `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | `include/Resource/PAC.h`, `PACInnerFileHeader` (line 3); `src/Resource/PAC.cpp`, `GetPACInnerFileHeader` (line 23), `GetFileInPAC` (line 50), `GetFileInPACByIndex` (line 61), `GetNumFilesInPAC` (line 122) | Decomp named PAC record reference. Checked; header/name/size/next layout matches our reader. |
| `ojsaucer/DQIX-3DS` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | No PAC named-record parser found in `tools/` (`dqixnarc.py`, `dqixgpc.py`, `dqixnat.py` etc.); docs inventory `.pac` assets but do not decode PAC records | Checked; no PAC decoder found, no code used. |
| `sackchief/dqix-enhanced` `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No PAC named-record parser found; `tools/cheats/catalog.py`, `legacy_bosses` (line 176) treats `data/tmap/param.pac` as a NARC and walks `BTAF`/`BTNF`; `runtime/mod_cheats.c` (line 280) comments on the tdata section 16 row | Checked; no 0x50/named PAC record decoder found, no code used. |

What was used: the existing `DqixGraphics.ReadPac` path (80-byte record, header
value 80 at +64, size at +68, padded step at +72), exposed through
`DqixArchiveView.FromPac` and `DqixContainerReader`/`DqixContainerView`. This
matches the decomp record shape and the measured ROM headers.

What was verified on our ROM: all 466 PAC inventory rows route to Packages. Real
`bg_btl3.pac` opens with 13 named members, extracts members with matching SHA-256,
and exports its original bytes byte-identically. `battleaction.dat` opens as a PAC
by header, not extension, with 53 members including `sp009.bact`. Nested
`bg_cm_ec.pac` in `bg_cm_ec.gp2` reads with its 9 members; opened from bytes it
now exports its original form as `bg_cm_ec.pac` (not `container.bin`). 2,086 PAC
descendants route to their own viewers; the one BEFF has its named effect-table
refusal.

What stays unknown: zero-length or non-80-byte PAC records were not present in
the samples; the reader keeps its existing record validation. A separate named
table `.pac` variant (birabittoh's `ReadNamedTablePac`) was not found in the ROM
samples and is not claimed. `ScanContainerFiles` reads the header of every
candidate file (`.pac`, `.dat`, `.narc`, `.gp1`, `.gpc`, `.gp2`, `.chr`, `.ambl`,
`.amdj`, `.mse`, `.npc`, `.nsarc`) to distinguish NARC/PAC/CountOffset/GPC exactly.

### CountOffset

All six repositories checked for CountOffset:

| Repository and exact commit | File and function | Finding / use |
|---|---|---|
| `recompsmith/Dragon-Quest-IX-Modern` `052943b8ee519cea23e8d48d0baac214b489c8f3` | No CountOffset parser found in `runtime/mapmarks.c` or `tools/npc3d/nds.py` | Checked; no implementation found, no code used. |
| `birabittoh/DQ9Recompiled` `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/ja-convert.py`, `tdata_ops` (line 914): `u32` section count, `count` little-endian `u32` offsets, sections back to back; text sections 4, 11, 13 and 16; text entry `u16 8`, `u16` length, CP932 bytes; section 16 boss rows | Closest direct layout implementation. Checked; confirms count/offset shape and section 16 rows. |
| `ZevyaDev/dqix-decomp` `decomp-matching` `a106274e8358f70e2f37ddad5edafc97205ac1cf` | No generic CountOffset parser found; PAC/NARC/GPC tree checked (byte-identical to DQIX) | Checked; no CountOffset implementation found. |
| `DQIX/dqix-decomp` `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | No generic CountOffset parser found; `src/Resource/PAC.cpp` handles named PAC records only | Checked; no CountOffset implementation found. |
| `ojsaucer/DQIX-3DS` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | No generic CountOffset parser found in `tools/` | Checked; no CountOffset implementation found. |
| `sackchief/dqix-enhanced` `49060dd7f1f44797264d44a157acfa60bfc13ab4` | `tools/cheats/catalog.py`, `legacy_bosses` (line 176): reads `tdata.gp2` member `tdata_en.pac`, takes section 16 offset at `4 + 4 * 16`, then a `u16` count and fixed/typed rows; `runtime/forcebtl.c` (line 19) documents the 24-byte section 16 row and byte `0x0E` | Closest section-16 row reference. Checked; confirms offsets and row shape. |

What was used: the existing project layout rule in `DqixArchiveView.TryCountOffset`
and `FromCountOffset` plus the matching cap/layout in `DqixUniversalInventory`
and `DqixResourceAccess`: `u32 count`, ascending `u32 offsets` starting after the
table, each member running to the next offset or file end, unnamed members indexed
0..n-1. `DqixContainerReader` recognizes this shape only for `.pac` paths,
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
container bytes as `tdata_fr.pac` (its known display name; not `container.bin`).

What stays unknown: no single viewer format is named for all 17 sections. The
references only document the text sections 4, 11, 13 and 16 and the section 16
boss rows; the full schemas of the other sections and their semantics are not
established by the references or ROM samples. Therefore the 85 `.bin` descendant
rows are not routed to a guessed viewer. `DqixAllFilesRoute` gives them the named
refusal `No viewer for treasure-map tdata CountOffset section (.bin member of
tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer
format.` rather than `Unknown entry`.

### GPC1

All six repositories checked for GPC1:

| Repository and exact commit | File and function | Finding / use |
|---|---|---|
| `DQIX/dqix-decomp` `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | `include/Filesystem/GPC.h` (`GPCFile::Header`, `GPCFile::FileEntry`), `src/Filesystem/GPCSignatures.cpp` (`GPC1`/`GPC2` versions), `src/Filesystem/GPC.cpp`: `GetGPCInnerFileByCRC` (line 108), `LoadAndDecompressGPCHeaderAndInnerFileInfo` (line 145), `DecompressFileFromGPC` (line 243) | Decomp GPC1/GPC2 reference. Checked; matches our split. |
| `ZevyaDev/dqix-decomp` `decomp-matching` `a106274e8358f70e2f37ddad5edafc97205ac1cf` | Byte-identical `include/Filesystem/GPC.h` and `src/Filesystem/GPC.cpp` | Checked; confirms DQIX reference. |
| `birabittoh/DQ9Recompiled` `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/l5_archive.py`, `read_gpc2` (line 117), `read_gpc2_stored` (line 192); `src/hooks/l5_archive.h`, `ReadGpc2` (line 154) | Independent GPC2 reader. Checked; matches our GPC2 metadata/data rules. |
| `recompsmith/Dragon-Quest-IX-Modern` `052943b8ee519cea23e8d48d0baac214b489c8f3` | `tools/npc3d/level5.py`, `gpc` (line 52) | Independent GPC helper. Checked; no GPC1 outer prefix documented. |
| `ojsaucer/DQIX-3DS` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `tools/dqixgpc.py`, `parse` (line 83) | Independent GPC reader. Checked; no GPC1 outer prefix documented. |
| `sackchief/dqix-enhanced` `49060dd7f1f44797264d44a157acfa60bfc13ab4` | `tools/cheats/rom_text.py`, `gpc2` (line 135) | Independent GPC2 reader. Checked; no GPC1 outer prefix documented. |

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

What was used: `DqixContainerReader` detects the 4-byte prefixed GPC1 form and raw
GPC1, and delegates to existing `DqixArchiveView.Read` (which uses
`DqixGpcVerifier`) so the original prefixed bytes are retained for export while
members are listed from the decoded inner GPC1. `SniffKind` accepts only wrapper
methods 0 (stored length prefix) and 1 (LZ10, the two real `.gp1` rows); methods
2-4 are rejected even when bytes 5-8 read `GPC1`. The Packages panel treats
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
route to Packages. The nested NARC members opened from bytes export their
original form as `ev999993200.chr`/`ev999993210.chr`/`ev999993100.chr`/
`ev999993110.chr`, not `container.bin`.

What stays unknown: only these two prefixed GPC1 files exist in the inventory, so
raw/non-prefixed GPC1 rows and other GPC1 flag/metadata variations were not found
in the ROM samples. The outer 4-byte prefix is not documented in the references
and remains a measured implementation fact backed by the two real files.

## Packages panel scan fix

The old `DqixContainerReader.ScanContainerFiles` called `ReadHead` (one 160-byte
read/open) for every file enumerated under the workspace: 7,521 files in the real
`UNPACKED` workspace on every `DqixPackagePanel` construction. On a cold disk that
is 7,521 file opens; Master measured 98,923 ms on the real workspace, Agent 4
measured 2,947 ms, and warm runs here measured 2,196 ms (Wave 1) and 1,658 ms
(Wave 2).

The new scan:

- Enumerates file names with their size and last-write time and keeps only candidate
  container extensions: `.chr`, `.ambl`, `.amdj`, `.mse`, `.npc`, `.nsarc`, `.narc`,
  `.gp2`, `.gp1`, `.gpc`, `.pac`, `.dat`. In the real workspace that is 7,521 names
  filtered to 5,928 candidates.
- Reads the header of every candidate file (all 5,928 in the real workspace) and
  classifies it by its own bytes, so a wrong-extension file is not misrouted. A
  real PAC named `.chr` lists as PAC, a real NARC named `.pac` lists as NARC, and
  non-container bytes under `.chr` or `.narc` are not listed at all. The header
  pass runs in parallel (8 workers) because a cold serial pass over 5,928 files is
  slow; a serial pass in one benchmark on this workspace took 71,658 ms, while the
  parallel pass took 238 ms warm.
- Caches the scan result per full root path in memory (`scanCache`) with a
  fingerprint of each candidate's path, size and last-write time. A cache hit
  recomputes the fingerprint from the directory listing (no header opens) and
  rescans when a candidate file is added, removed, renamed, resized or written.
  The cache is a file-name index, not a saved manifest.

Timing on the real workspace in the same environment after the three review
fixes: Wave 2 panel construction 157-163 ms (5,928 containers, down from
1,658 ms), cached second panel construction 89-102 ms; Wave 1 panel construction
624 ms on the first run after recompiling (JIT/disk warm-up) and 157-259 ms on
later runs. The exact cold-disk 98,923 ms case could not be reproduced here
because the OS file cache cannot be flushed without administrator tools. The old
code path opened all 7,521 files serially; the current path opens the 5,928
candidate headers in parallel and cache hits open no files.

## Original export name fix

`DqixContainerView.ExportOriginalTo` now uses `Path.GetFileName(DisplayName)` when
`SourcePath` is empty, and keeps the `container.bin` fallback only when no usable
display name exists. A nested NARC/PAC read with `DqixContainerReader.Read(bytes,
displayName, '')` (or `DqixPackagePanel.OpenContainerBytes`) therefore exports its
original form under the known display name: `bg_cm_ec.pac`, `bgii20_de.pac`,
`tdata_fr.pac`, or `ev999993200.chr`, not `container.bin`.

## Verification summary

- `tests/agent1/Verify-DqixContainerWave1.ps1`: 37 real assertions pass (including
  the updated Wave 2 CountOffset route/refusal expectations and nested PAC/NARC
  display-name original exports).
- `tests/agent1/Verify-DqixContainerWave2.ps1`: 69 real assertions pass:
  inventory 104,031 entries; 5 CountOffset containers with all 85 members checked
  against inventory offsets/sizes/SHA-256; 85 tdata `.bin` descendants get the
  named refusal and 0 get a viewer; 2 GPC1 rows with 4 NARC children; both `.gp1`
  files listed/opened/extracted; nested NARC bytes export under their display
  names; tdata_fr.pac CountOffset original export uses `tdata_fr.pac`; SniffKind
  accepts GPC methods 0-1 and rejects 2-4; header scan still lists the 5,928 real
  containers; cache refreshes on add, content change and removal; wrong-extension
  fixtures classify by header and reject non-container bytes; panel scan 5,928
  containers.
- `Test-DqixAllFilesPage.ps1` synthetic route gate: 336 checks pass.
- `Test-DqixPackageFontViews.ps1`: 28 assertions pass with the temporary copied
  `DQIX_DATA` subset (removed after the run).
- `Test-DqixHelperDrift.ps1`: 18 checks pass.
- `Test-DqixTestRegistry.ps1`: 2,971 checks pass.

Measurements (real runs after the three review fixes): Wave 1 inventory load
2,638 ms; panel scan 624 ms first run, 157-259 ms warm (5,928 containers); PAC
open 46 ms; NARC open 23 ms. Wave 2 inventory load 3,079 ms; panel scan 157-163 ms;
cached second panel scan 89-102 ms; prefixed GPC1 open 17 ms; CountOffset open
5 ms. Before the scan fix: Wave 1 panel scan 2,196 ms; Wave 2 panel scan 1,658 ms;
Agent 4 2,947 ms; Master cold 98,923 ms. The 5,928 header opens in the fresh scan
stay bounded by the parallel pass (238 ms warm in a standalone benchmark; 71,658 ms
for a serial pass in the same benchmark run). The pinned desktop build
(`$LOCALAPPDATA\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`)
succeeded with 0 errors and 11 warnings; no release exe bundle and no on-screen
test were run.

## Files changed for Wave 2 and review fixes

- `DqixTextureViewer.cs` and `src/DqixDesktop/DqixTextureViewer.cs`: container
  reader/View descriptions, prefixed-GPC1 and CountOffset sniffing, Packages panel
  branches, `OpenPackageRow` container rows, src `OpenPackageMember` CountOffset
  refusal, name-indexed cached `ScanContainerFiles`, display-name original export,
  and the handoff-record comment pointer.
- `src/DqixDesktop/DqixTextureViewer.cs`: qualified `OpenPackageMember`'s
  inventory variable as `Dqix.Working.DqixUniversalInventory`, fixing the desktop
  build errors recorded in ledger subsection 19.6.
- `tests/workbench/helper-port-drift.json`: refreshed the reviewed diff hash for
  `DqixTextureViewer.cs` after the desktop namespace qualification
  (6,012 differing lines in 267 hunks, `8ee795d920949c16`), verified with
  `Test-DqixHelperDrift.ps1`.
- `src/DqixDesktop/Shell/AllFilesPage.cs`: CountOffset/GPC1 route to Packages and
  named tdata section refusal.
- `Test-DqixAllFilesPage.ps1`: route cases and named tdata refusal assertion.
- `tests/agent1/Verify-DqixContainerWave1.ps1`: updated CountOffset expectations
  and nested PAC/NARC display-name original export checks.
- `tests/agent1/Verify-DqixContainerWave2.ps1`: new real Wave 2 check, updated
  CountOffset original export name, nested NARC original export checks, scan cache
  refresh checks, header classification fixtures and GPC method 0-1 checks.
- `tests/workbench/helper-port-drift.json`: refreshed reviewed helper drift record
  after the shared insertion shifted the diff alignment (`DqixTextureViewer.cs`
  now 6,012 differing lines in 267 hunks; only a shared brace line moved),
  verified with `Test-DqixHelperDrift.ps1`.
- `docs/workbench/agent1-container-wave-handoff.md`: this record.

## Next category

Wave 1 and Wave 2 container work is complete for NARC, PAC, CountOffset and GPC1,
including the review fixes. Agent 2's NAT panel wiring is intentionally not done
in this turn; after Master merges `73223db` into canonical, the next wiring task is
the `Data tables` route.
