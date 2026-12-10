# Whole-ROM coverage report

Date: 2026-12-10. Machine-readable form: `whole-rom-coverage.csv` beside this page (summary, one row
per family, one row per file signature, and the 40 content identities held by the most paths).

## Top line

| | Count |
| --- | --- |
| Files in the prepared workspace | 154,177 |
| Files in the ROM population (what this report counts) | **79,695** |
| Tool output excluded from the population | 74,482 |
| Unique resource paths (= identities in this report) | 79,695 |
| Unique contents (SHA-256 of the file's own bytes) | **63,051** |
| Contents held by more than one path | 6,107 |
| Leaf names shared by two or more paths | 2,850 |
| Bytes in the population | 1,330,930,784 (1.33 GB) |
| **Fully supported** | **30,084 files / 26,356 unique contents** |
| **Partly supported** | **18,618 files / 15,053 unique contents** |
| Raw only | 0 files |
| Unidentified | 30,993 files / 21,734 unique contents |

## Method

1. The population is the ROM's own resources as the prepared workspace holds them: `UNPACKED/` (the
   ROM's files), `TEXTURE_2D/` and `TEXTURE_EXPORT/` (the members and decoded native files the tool
   extracted from the ROM's containers) and `TEXTURE_LIBRARY/`, `SYMBOL_LIBRARY_ROM/`,
   `TEXTURE_METADATA/`, `TEXTURE_CONTEXT/`, `FONT_MASK_LIBRARY/`.
2. Excluded as the tool's own output, not ROM resources: every `.png`, every `.log`, the inventory
   files (`files.csv`, `images.csv`, `failed.csv`, `members.tsv`), and `VIEWER_USER_DATA/`,
   `TEXTURE_CANDIDATES/`. That is 74,482 files out of 154,177.
3. Every file in the population is read once, streamed, for its SHA-256 and for its first four bytes.
   The first four bytes are the **native signature**, shown as four characters when they are printable
   and as hex otherwise. One content identity held by many paths is one resource with many
   occurrences; the report never uses a leaf name as an identity.
4. Families come from the file's extension and name. This report uses a finer map than the catalog:
   `.spr` is its own family, and `.bncg`, `.bncl`, `.bnsc`, `.nclr`, `.ncgr`, `.bcfg`, `.cchr` are
   "texture member" rather than unknown.
5. Buckets follow the owner's rule: discovery and structural parsing are **not** support. A family is
   **fully supported** only where a preview or a standard-format export was proved by a real run.
   **Partly supported** means the reader and the control exist but no real-file preview or standard
   export was run and recorded in this release work. **Raw only** means the bytes can be listed,
   hex-viewed and extracted. **Unidentified** means the file's family is not known.

## Families, signatures, previews and exports

| Family | Files | Unique | Native signature | Preview today | Export today | Bucket |
| --- | --- | --- | --- | --- | --- | --- |
| texture | 2,226 | 2,059 | `BTX0` | texture view with palette evidence | PNG, per texture and batch | fully supported |
| texture member | 6,758 | 4,337 | `0x04000000` | 2D tile view | PNG | fully supported |
| sprite | 1,526 | 1,466 | `0x01000300` | frame preview, animation playback | PNG, GIF | fully supported |
| model | 13,114 | 12,993 | `BMD0` | 3D preview, player-part assembly | glTF, PNG still | fully supported |
| text | 914 | 598 | `0x12000C0C` | typed rows, menu order | CSV, JSON, UTF-8 text | fully supported |
| animation | 16,567 | 13,006 | `BCA0` | sampling through the player preview | JSON clip for `BMA0`, `BTA0`, `BTP0`; none for `BCA0` | partly supported |
| package | 5,546 | 4,903 | `NARC` | member list, archive summary | single member, byte for byte | fully supported |
| map | 2,014 | 2,010 | `NARC` | map view (code path, not run here) | map view PNG (not run here) | partly supported |
| font | 28 | 28 | `0x12000C0C` | glyph sheet (code path, not run here) | PNG per glyph (not run here) | partly supported |
| movie | 6 | 6 | `MODS` | built-in player | MP4 (not run here) | partly supported |
| audio | 3 | 3 | `SDAT` | inventory only | WAV (code path, not run here) | partly supported |
| unknown | 30,993 | 21,734 | `0x01000000` | hex and text view only | raw bytes | unidentified |

Top signatures inside the unidentified family: `0x01000000` (6,586 files), `0x02000000` (3,762),
`0x04000000` (1,979), `0x03000000` (1,930), `NARC` (1,195), `0x06000000` (1,119).

Most-shared contents (identities with many occurrences): `a02c7a22…d2966` at 250 paths (leaf
`ev01350_de.bin`, family unidentified), `4860c793…38702` at 223 paths (`z000a_f.bact`, unidentified),
`6cd49741…0070c` at 150 paths (`mapt_001.bnsc`, texture member). The full list is in the run output; the
CSV keeps the top 40.

## Family proofs run on 2026-12-10

Animation (16,567 files). `-FamilyProbe animation` exported real clips through
`DqixModelClipActions.Export`: `ev001_kenhikari.nsbma` (37 frames, 65 channels, 0 undecoded) and
`ev004_claw.nsbma` (88 frames, 90 channels), plus one `nsbta`, each to its own `.clip.json` with its
sha256 in the log. It refused every `.nsbca` with `No native reader for animation kind nsbca`: the
clip export reads `BMA0`, `BTA0` and `BTP0` only. `BCA0` is skeletal, has no clip writer, and one will
not be invented here. That is why animation stays partly supported: 10,633 of its 16,567 files are
`BCA0`.

Packages (5,546 files). `-FamilyProbe package` listed real containers and extracted member 0 of each:
`bgii20_de.pac` 3 members, 14,352 bytes, sha256 `f473505…3483`; `bgii20_en.pac` 3 members, 14,352
bytes, sha256 `59aba687…c9888`; `bgii20_es.pac` 3 members, 20,496 bytes, sha256 `b83fd336…a6433`.
Output: `dqix-release-out\family-package\*.member0.bin`. A package whose bytes are not a NARC is
refused by name (60 of 63 `.pac` files tried in this walk were packed with another container).

Maps (2,014 files). Not proved today. `-FamilyProbe map` reaches the geometry export and is refused by
the export guard: `Path escapes the workspace/cache or uses a stream` for every map id, and without a
startup binding it says `Area helpers must be startup-bound: DqixAreaScenes.cs`. The existing guard is
not weakened to make the probe pass, so maps stay partly supported with that reason.

Font (28), movie (6) and audio (3) were not attempted in this pass. They stay partly supported with
their previous evidence, not promoted on a test I did not run.

New gate test: `Test-DqixPackageMemberExtract.ps1`, 15 rom-free checks (member table, exact member
bytes, extraction to one file per member, and three refusals), registered `rom-free` with `Gate: true`.

## Unresolved resource associations

- **Models whose textures no bank serves.** 4,510 models have no material record, so their external
  texture cannot be bound. Named as a release waiver in `RELEASE_NOTES.md`, proved by the rom-free
  fixture `Test-DqixGltfExternalTexture.ps1` (blocker 6).
- **Packages whose members the index has not opened.** The member index is built per package and
  cached; a package that fails to open is counted as a package and its members are absent from the
  member families, not counted as unsupported.
- **Map sources with absolute paths.** The map index records source paths that are absolute, so a
  relocated workspace cannot resolve them (see `ASSET-COVERAGE-…` and the R3 note in
  `fresh-user-acceptance-2026-10-20.md`).

## Known limits and unsupported formats, with evidence

| Limit | Evidence |
| --- | --- |
| 30,993 files (21,734 unique) have no family, so they are listed and extractable only | this report, `whole-rom-coverage.csv` |
| 4,510 models have no material record; their external texture cannot be bound | `RELEASE_NOTES.md`, `Test-DqixGltfExternalTexture.ps1` |
| Animation has no standard-format export of its own | `ASSET-COVERAGE-ANIMATION-SAMPLING-VERIFICATION.md` |
| Packages export members as raw bytes only | `ASSET-COVERAGE-CAPABILITY-TAXONOMY.md` |
| Research corpus check skipped in the gate (`Test-DqixObg.ps1`: corpus CSV not reachable) | gate log, 2026-12-10 |
| Full clean-room ROM gate not run in this release work (needs a ROM and approval) | `Test-DqixCleanRoom.ps1` |
| Help drop-down outline clipped (GUI entry, uncommitted) | `dcc8eea` note in the audit |

## Exact commands

```powershell
# Build the app the probe runs in
"C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe" build src/DqixDesktop/DqixDesktop.csproj -c Release -p:OutDir="C:\Users\johnn\AppData\Local\Temp\dqix-bin-cov\"

# One pass over the prepared workspace: 154,177 files, 79,695 in the population, 63,051 unique contents
DQIXAssetExplorer.exe -CoverageProbe -Workspace "C:/Users/johnn/Desktop/dqix-ws-nops2" -Out "C:/Users/johnn/Desktop/dqix-release-out/whole-rom-coverage.csv"

# The ROM-free gate
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1
```

Run output of the probe, 2026-12-10:

```
files in the workspace 154177; in the ROM population 79695; tool output excluded 74482
unique paths 79695; unique contents 63051; contents held by more than one path 6107
leaf names shared by two or more paths 2850
```

## What this report does not claim

It does not claim that a partly supported family is broken, and it does not claim that an unidentified
family is unusable: hex view and extraction work for both. It does claim that only the five families
in the "fully supported" bucket have a preview or a standard-format export proved by a real run.
