# Priority 1 package and container coverage evidence (2026-12-17)

Agent 2, branch `work/agent2`, task: package and container coverage (NARC, PAC,
CountOffset, GPC1, GPC2 and nested containers) on real ROM data with the existing
readers. No replacement, rebuild, re-encoding, archive reconstruction or inventory
schema change was done. Every count below is from a real-data headless run; no GUI
window was opened or viewed.

Reference inputs:

- Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`,
  71,842,366 bytes, 104,031 rows. Earlier inventory SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` (71,842,743 bytes) is
  history; container and routing counts are unchanged.
- Prepared workspace: `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
  (`UNPACKED` present).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`.

## 1. Six-repository reference record for the container-wrapper change

The decoder change uses the existing project `DqixLzDecompressor.Decompress`
(Nitro LZ10/LZ11, standard method 1) and the existing container readers. The six
repositories were checked at the same exact commits as the Agent 1 container
handoff record, using raw files from GitHub in `%TEMP%\a2-lz-check` (no clone
kept in the project).

| Repository and exact commit | File and function | Finding / use |
|---|---|---|
| `recompsmith/Dragon-Quest-IX-Modern` `052943b8ee519cea23e8d48d0baac214b489c8f3` | `runtime/mapmarks.c`, `ds_unpack` (line 203), `l5_unpack` (line 213); `tools/npc3d/nds.py`, `narc` (line 26) | `ds_unpack` reads `0x10`, 24-bit decoded size, then LZ77; `l5_unpack` supports method 0 stored and method 1 LZ. NARC helper has no outer wrapper handling. **Verified** the measured LZ10 header shape; no code copied. |
| `birabittoh/DQ9Recompiled` `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/l5_archive.py`, `_lz10` (line 28), `decompress` (line 97, methods 0-4), `read_narc` (line 143) | Generic LZ10 decompressor and GPC2 member decompression; `read_narc` delegates to ndspy and does not unwrap an LZ10-wrapped NARC. **Verified** method 1 shape; no code copied. |
| `ZevyaDev/dqix-decomp` `decomp-matching` `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `src/Filesystem/FileIO.cpp`, `DecompressLZ77FileIntoScratchSpace` (line 297), `DecompressLZ77FileIntoAllocatedSpace` (line 311), `GetFileInNarc` (line 136); `src/Filesystem/GPC.cpp` | Byte-identical to the DQIX `FileIO.cpp`/`GPC.cpp`; LZ77 helpers document the upper-24-bit decoded size; `GetFileInNarc` expects a raw NARC. **Verified** the LZ77 header; no code copied. |
| `DQIX/dqix-decomp` `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | `src/Filesystem/FileIO.cpp`, `DecompressLZ77FileIntoScratchSpace` (line 297), `DecompressLZ77FileIntoAllocatedSpace` (line 311), `GetFileInNarc` (line 136); `src/Filesystem/GPC.cpp`, `DecompressFileFromGPC` (line 243) | Confirms standard LZ77 header (`*(uint*)fileData >> 8`) and that NARC lookup does not unwrap a compressed outer file. **Verified** header shape; no code copied. |
| `ojsaucer/DQIX-3DS` `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `tools/dqixnarc.py`, `parse` (line 70) | `parse` requires the `NARC` magic at offset 0; no LZ10 wrapper handling. **Checked; unknown** for any wrapper; no code used. |
| `sackchief/dqix-enhanced` `49060dd7f1f44797264d44a157acfa60bfc13ab4` | `tools/cheats/catalog.py`, `legacy_bosses` (line 176) | Walks `BTAF`/`BTNF` of a raw NARC; no LZ10 wrapper handling. **Checked; unknown** for any wrapper; no code used. |

What was used: existing `DqixLzDecompressor.Decompress` in
`DqixContainerReader.SniffKindWithPath` and `Read`. The wrapper is accepted only
when the first byte is `0x10` (LZ10) or `0x11` (LZ11), the bounded decode succeeds,
and the decoded bytes match a known NARC/PAC/GPC1/CountOffset/prefixed-GPC1 header.
The original compressed bytes stay in `DqixContainerView` for original export.
No new decoder algorithm was written and no reference parser was copied.

What was verified on our ROM: all 913 nested LZ10-wrapped NARC rows (for example
`fat:6451!0!1`, `data/data/pack_lv5/enemy.gp2!z065a_f.mon!z065a_f.cchr`, stored
10,104 B, decoded 15,848 B) now open as NARC with their member lists; a real test
opened `fat:6451!0!1`, matched all six members against inventory sizes and
SHA-256, exported the original compressed bytes hash-identically and exported one
decoded member. `Test-DqixContainerNavigation.ps1` passes 44 assertions.

What stays unknown: the two real GPC1 rows use the separate prefixed-GPC1 path;
no other LZ11-wrapped package rows were found, so the LZ11 branch is code-path
only, not real-ROM verified. No reference documents an outer LZ10 wrapper on NARC;
it is a measured fact of this ROM and is handled without changing the NARC layout.

## 2. Per-row package outcomes on all inventory rows

Probe `%TEMP%\PackageAuditProbe2.cs` iterated all 8,193 package rows in the
104,031-row inventory. The baseline (`a2-pkg-audit-summary2-before.txt`, 41,982 ms)
and post-fix (`a2-pkg-audit-summary2.txt`, 71,426 ms) both processed 8,193 package
rows and all 89,044 descendants.

| Format | Rows | GUI decode before fix | GUI decode after fix | Reader decode after fix | Child rows (inventory sum) | Actual members (sum) | Count match rows |
|---|---:|---:|---:|---:|---:|---:|---:|
| PAC | 466 | 466 ok / 0 fail | 466 ok / 0 fail | 466 ok | 2,087 | 2,087 | 466 |
| GPC2 | 1,671 | 1,669 ok / 2 fail | **1,669 ok / 2 fail** | 1,669 ok + 2 valid empty via `DqixGpcVerifier` | 53,639 | 53,639 | 1,671 |
| NARC | 6,049 | 5,136 ok / 913 fail | **6,049 ok / 0 fail** | 6,049 ok | 33,229 | 33,229 | 6,049 |
| GPC1 | 2 | 2 ok / 0 fail | 2 ok / 0 fail | 2 ok | 4 | 4 | 2 |
| CountOffset | 5 | 5 ok / 0 fail | 5 ok / 0 fail | 5 ok | 85 | 85 | 5 |
| **Total** | **8,193** | **7,278 ok / 915 fail** | **8,191 ok / 2 fail** | **8,191 + 2 valid empty = 8,193** | **89,044** | **89,044** | **8,193** |

- Package rows by layer: NARC ROM 4,129 + NARC member 1,920; PAC ROM 126 + PAC
  member 340; GPC2 ROM 1,671; GPC1 ROM 2; CountOffset member 5. Nested package
  rows total 2,265 (all NARC/PAC/CountOffset); 915 wrapper rows total = 2
  prefixed-GPC1 top-level rows + 913 LZ10-wrapped nested NARC rows.
- Member enumeration: **all 8,193 rows count-match** the inventory child count;
  0 missing child rows, 0 offset mismatches, 0 size mismatches and 0 hash
  mismatches after accounting for LZ10-decoded members. 1,951 NARC rows have
  LZ10-decoded members verified by stored size and `DecompressedSize`; 0 wrapper
  mismatches.
- Exact decode/refusal reasons after fix:
  - `fat:6638` (`data/data/scenario/D06G0.gp2`, GPC2, 0 children) and
    `fat:7487` (`data/data/scenario/X04P0.gp2`, GPC2, 0 children):
    `InvalidDataException: A package with no members is not a package.` Both are
    28-byte valid GPC2 headers with zero members; both are raw-exportable through
    the inventory path (verified for `fat:6638`: 28 bytes, SHA-256 matches).
  - Before fix, all 913 nested LZ10 NARC rows failed with
    `InvalidDataException: Expected a NARC, PAC, CountOffset or GPC1 container; the bytes do not match a known container header.` That exact refusal is now gone
    for all 913 rows.
  - A real non-container LZ10 row (`fat:4974!0`, `B00M0000.bats`, 144 stored B)
    is still refused by name with
    `Expected a NARC, PAC, CountOffset or GPC1 container; the bytes do not match a known container header.` and is not misdetected as a container.

## 3. Member identity and export path

- Inventory child names match the reader for 8,191 of 8,193 package rows.
- 2 rows have a leaf-name difference between inventory and reader:
  `fat:1623` (`ms04_??anatos.bcfg` in inventory vs `ms04_ｔanatos.bcfg` from the
  reader) and `fat:1965` (`s043??01.nsbmd` vs `s043ｆ01.nsbmd`). The inventory
  replaces fullwidth CP932 characters with `??`; the reader keeps the fullwidth
  character. Both rows still decode and export; this is an inventory/name
  identity difference, not a missing member.
- 15 package rows carry path-style member names: three top-level NARCs with
  `.svn/...` names (`fat:1475` 102 names, `fat:1483` 97, `fat:6950` 85) and 12
  nested one-member NARCs with full Windows build paths (`fat:5473!1`,
  `fat:5669!1`, `fat:5672!1`, `fat:5675!1`, `fat:5678!1`, `fat:5711!1`,
  `fat:5730!1`, `fat:5791!1`, `fat:5957!1`, `fat:6013!1`, `fat:6262!1`,
  `fat:6339!1`; member names start `G:/XENLON/...`).
- Container member export (`DqixContainerView.ExportMemberTo(0, ...)` over the
  6,522 container rows in the earlier per-row probe): **12 failures**, all the
  nested full-path NARC rows, with exact reason
  `ArgumentException: The container member name is not a plain file name: "G:".`
  The `.svn/...` names export as subfolders and are allowed. The 12 rows stay
  visible in the Packages panel with their member name; their raw bytes and
  inventory child rows stay raw-exportable through Agent 1's path. This export
  defect is not fixed in this commit.

Post-fix panel/member export over all rows (`%TEMP%\a2-panel-export-summary.txt`,
284,820 ms; GPC2 uses `DqixPackagePanel.SelectPackagePath` + `ExportMemberTo(0)`, containers use
`DqixContainerReader.Read/Wrapper` + `ExportMemberTo(0)` or the view):

| Format | Rows | Open ok for export | Export rows | Export ok | Export fail | Failure reason |
|---|---:|---:|---:|---:|---:|---|
| PAC | 466 | 466 | 466 | 466 | 0 | - |
| GPC2 | 1,671 | 1,669 | 1,669 | 1,669 | 0 | 2 empty rows fail open with `A package with no members is not a package.` |
| NARC | 6,049 | 6,049 | 6,049 | 6,037 | 12 | 12 nested full-path rows: `ArgumentException: The container member name is not a plain file name: "G:".` |
| GPC1 | 2 | 2 | 2 | 2 | 0 | - |
| CountOffset | 5 | 5 | 5 | 5 | 0 | - |
| **Total** | **8,193** | **8,191** | **8,191** | **8,179** | **12** | plus 2 empty GPC2 open refusals |

The 913 newly unwrapped LZ10 nested NARC rows now open and export member 0
successfully (the 12 export failures are the separate full-path-name rows; they
were also open before the wrapper fix). Export member 0 was hash-checked against
the decoded member data in every row; the 284,820 ms includes all 8,193 row
opens and 8,191 file writes/hash checks.

## 4. Member preview / route path

All 89,044 descendants under packages were routed per row with the existing
Agent 1 route (not changed here):

- **88,441** have a specialized viewer target; **603** are non-viewer rows measured before
  the generic-inspector fallback as named no-panel outcomes. On current canonical routing
  those 603 go to `Generic inspector` with named reasons:
  - 515 `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` (250 event-localization
    placeholder `.bin` + 265 `.svn` metadata occurrences under packages);
  - 3 `No viewer for minimap-manifest entries yet.` (2 MBK + 1 MAP);
  - 85 `No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.`
    (the 5 CountOffset containers x 17 `.bin` sections).
- Viewer target breakdown inside packages: Packages 2,265; Text 48,885 (48,595
  DQIX text-table + 290 NAT); Animations 15,065; Models 8,822; Textures 7,096;
  Maps 2,113; Scripts 1,559; Sprites 226; Battle actions 1,010; Event scripts
  690; Data tables 293; Cell 241; Effect tables 107; Screen layers 30; Fonts 25;
  Script DAT 13; Loose BIN 1. These sum to 88,441.
- Source identity gap measured before the fix: opening a package without its
  inventory row id made `OpenPackageMember` fall back to the small family
  dispatch; 13,409 viewer descendants failed that fallback across all packages
  (5,783 under top-level GPC2), and 340 nested PAC + 1,920 nested NARC rows
  opened the container but lost their source id. After the fix:
  - `DqixPackagePanel.SourceIdResolver` maps a folder-list path to the top-level
    inventory row; the resolver map is built from all 5,928 top-level package
    inventory rows (the workspace scan lists 5,928 container files), and
    `OpenPackageRow` assigns `row.ResourceId` for the GPC2 path as well;
  - every nested container open passes the child row id; all 8,193 package rows
    have count-matching child rows, so the `inventory.Find(sourceId + "!" + index)`
    lookup resolves every descendant through its container chain;
  - `OpenPackageMember` fallback now uses `SniffKindWithPath` and opens NARC, PAC,
    CountOffset, prefixed-GPC1 and GPC1 members; a nested GPC2 gets a named
    refusal instead of a generic family message;
  - a CountOffset opened from bytes with its `.pac` name opens 17 members and
    keeps `fat:7514!0` as source id; its `.bin` children still get Agent 1's named
    tdata reason (routed to Generic inspector).

## 5. Fix in this commit

Files changed by the product/test work (Agent 1 routing, Agent 3 ledger and Agent
4 tests were not edited):

- `DqixTextureViewer.cs` and `src/DqixDesktop/DqixTextureViewer.cs`:
  - `DqixContainerReader.SniffKindWithPath` is public and detects an LZ10/LZ11
    wrapped container only after a bounded decode to a known container header;
    `DqixContainerReader.Read` unwraps the same way, records `Wrapper` on
    `DqixContainerView`, keeps the original compressed bytes for
    `ExportOriginalTo`, and describes the wrapper in the status text.
  - `DqixPackagePanel.SourceIdResolver` and `AssignSourceId`; `ShowSelected` calls
    the resolver after resetting `currentSourceId`, and the root panel clears a
    stale selected package/container when a new selection fails so the named
    refusal is still shown with no stale member list.
- `src/DqixDesktop/DqixTextureViewer.cs`:
  - `AttachPackages` sets `SourceIdResolver = ResolvePackageSourceId`; the
    resolver lazily maps top-level inventory package paths under `UNPACKED` (and
    the workspace) to `ResourceId`; `OpenPackageRow` binds `row.ResourceId` for
    the GPC2 branch; `OpenPackageMember` fallback opens all container kinds and
    names a nested GPC2 refusal.
- `tests/workbench/helper-port-drift.json`: refreshed reviewed helper diff
  (`DqixTextureViewer.cs` now 6,234 differing lines in 271 hunks,
  `b1a74882c7cef8c0...`); `Test-DqixHelperDrift.ps1` passes 18 checks.
- `Test-DqixContainerNavigation.ps1`: new real-data test (44 assertions) registered
  once in `tests/registry.json`.
- This evidence file and the matrix note below.

Not changed: no replacement/rebuild/re-encoding, no inventory schema change, no
Agent 1 routing file, no Agent 3 ledger/report, no Agent 4 test.

## 6. Remaining defects and gaps

1. **2 empty GPC2 GUI decode refusals** (`fat:6638`, `fat:7487`):
   `DqixPackage.Read` rejects zero members with
   `A package with no members is not a package.` They remain visible with that
   named reason and are raw-exportable; `DqixGpcVerifier.Read` already accepts
   them. Fixing this would touch the shared GPC package verifier, so it was not
   bundled into this small container-navigation commit.
2. **12 full-path member names cannot be exported by `ExportMemberTo`**
   (`ArgumentException: The container member name is not a plain file name: "G:".`).
   They are visible in the panel and raw-exportable through the Agent 1 inventory
   path; exporting needs a sanitized/leaf policy or a named refusal, not done here.
3. **2 member-name identity differences** (`fat:1623`, `fat:1965`, inventory
   `??` vs reader fullwidth `ｔ`/`ｆ`). Raw-exportable and decodable; this is a
   naming-rule difference to coordinate with inventory ownership, not changed
   here.
4. **603 descendant rows inside packages route to Generic inspector with named reasons**
   (recorded before the fallback as 603 no-panel rows), not container-reader failures:
   515 unknown placeholder/`.svn` metadata, 3 minimap-manifest, 85 tdata CountOffset
   sections. They remain visible and raw-exportable.
5. **LZ11 container wrapper** is implemented by the same bounded path but no real
   package row with an LZ11 wrapper was found; only LZ10 is real-ROM verified.
6. **GUI layout/view** was not opened or viewed; all evidence is headless control
   and real-file export/hash evidence. A user-facing click-through remains to be
   viewed in the desktop app.

## 7. Verification and measurements

- `Test-DqixContainerNavigation.ps1` (real inventory/workspace/ROM): **PASS, 44
  assertions**; evidence `%TEMP%\a2-container-nav-test7`.
- `Test-DqixPackageView.ps1` (temporary copied `DQIX_DATA` subset, removed after):
  **PASS, 33 package view assertions**; `path.gp2` 151 members / 82,940 stored /
  224,696 decoded; `font_lv5.gp2` 1 member / 460 stored / 536 decoded.
- `Test-DqixPackageMemberExtract.ps1`: **PASS, 15 package checks**.
- `Test-DqixPackageFontViews.ps1` (temporary copied `DQIX_DATA` subset, removed
  after): **PASS, 28 package and font view assertions**.
- `Test-DqixAllFilesPage.ps1`: **PASS, 353 checks**, synthetic gate fixture.
- `tests/agent1/Verify-DqixContainerWave1.ps1`: exit 0 (real data; evidence
  `%TEMP%\dqix-agent1-wave1-e64040e3`).
- `tests/agent1/Verify-DqixContainerWave2.ps1`: exit 0; 104,031 inventory
  entries; CountOffset 5 containers / 85 members; GPC1 2 rows / 4 child NARCs;
  panel scan 5,928 containers; evidence `%TEMP%\dqix-agent1-wave2-67fe8c64`.
- `Test-DqixHelperDrift.ps1`: **PASS, 18 checks** after baseline refresh.
- `Test-DqixTestRegistry.ps1`: **PASS, 2,977 checks** (258 scripts, 11 drivers,
  139 gate suites, 5 unverified).
- Pinned desktop Release build (`$LOCALAPPDATA\dotnet10\dotnet.exe build
  src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`): **Build succeeded,
  0 errors, 11 warnings** (no exe bundle built).
- Real package probe: 8,193 package rows; post-fix 71,426 ms; 0 missing child
  rows; 89,044 descendants; 0 size/hash/offset mismatches after wrapper handling.

## 8. Stale pre-round-3 documents (historical records)

These documents stay in the tree as historical records and are not current
evidence for this turn; they are listed as historical in
`docs/workbench/next-cycle-capability-matrix-2026-12-17.md`:

- `docs/workbench/per-family-implementation-status-2026-12-16.md`
- `docs/workbench/viewer-coverage-audit-2026-12-16.md`
- `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`
- `docs/workbench/viewer-export-closeout-2026-12-16.md`
- `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md`

They predate Agent 1's round-3 container routes and the new report panels; use
this evidence file and the 2026-12-17 matrix for current container/packaging
claims, and keep Agent 3's ledger as Agent 3's record.

## 9. Resolved in `1ea3543`: `param.pac` DAT inventory marking

Canonical `1ea3543` (merged into `993fc4d`) applied the Script DAT rule to the inventory
probe. The canonical inventory (71,842,366 bytes, SHA-256
`8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 104,031 rows) now marks
the 13 `fat:7513!0` through `fat:7513!12` `param.pac` DAT rows `ParsingStatus: validated`
with an empty `ParseMessage`; the inventory summary `RefusedEntries` is 296 (was 309).
Routing counts are unchanged. The earlier `refused: type byte is not LZ10.` message is
history. `DqixScriptDatPreview` parses 13/13 with 0 refusals (1,364 rows) and the Script
DAT panel exported 13/13 PNGs with 0 refusals (492,982 B, 13 distinct SHA-256)
(`script-dat-2026-12-17.md`). The committed v1/19
`export-full-row-manifest-2026-12-16.tsv` keeps 13 historical script DAT refusals from the
legacy raw reader; that is history, not current state. **No inventory schema or inventory
file was changed in this turn.**
