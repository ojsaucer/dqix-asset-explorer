# Per-file pass: the 1,141-row v3 export (superseded; current census: 661 refused structures)

> **Correction measured 2026-12-15.** Fresh census run on
> `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds` (SHA-256
> `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, 268,435,456 bytes), output
> `C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/census.csv` and
> `census-summary.json`, refuses **661** structure rows (633 unique): package 349, script 311,
> sound-defines 1, animation 0. The accepted workspace
> `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` was checked by the
> universal inventory (7,521 UNPACKED files matched) and was not used by this per-file pass;
> the census reads the ROM only. This 2026-12-11 v3 pass below covered the older 1,141-row
> export and is kept as history; its counts are superseded.

Run on 2026-12-11 against the retail ROM and the v3 census
(`%TEMP%\a03-census-v3\census.csv`, 70,211 rows). Tool:
`tests/perfile/DqixPerFilePass.cs`, driver `tests/perfile/Invoke-DqixPerFilePass.ps1`.
Exit code 0. Results: `%TEMP%\a03-perfile\per-file.csv` and `per-file-summary.json`.

Every one of the 1,141 refusals is re-read from the ROM bytes:

- the occurrence's own bytes are reproduced (a member is found through its container, unpacked
  when the container is LZ10, and looked up by name);
- **1,141 of 1,141 SHA-256 values match the census row**, so each cause below is about the same
  bytes the census refused;
- the census structure rule is run again on those bytes to capture its exact message;
- the bytes are then probed further (LZ10 decode, NNS section table, container readers, layout
  arithmetic) to decide whether a preview and an export are possible.

**Result: every refusal now has a named cause, and 1,024 of 1,141 (89.7%) have a
structure-level preview and an export path. 117 have none, each with a named cause.**
The preview claim is structural (the decoded structure parses and its elements can be listed).
The application's own per-file preview was not run per occurrence; that is the next step.

## Causes, by group

| Count | Family | Cause |
|---:|---|---|
| 478 | animation | LZ10-packed G3D member whose packed stream is not smaller than its decoded size; the wrapper rule refuses any packed file that does not shrink |
| 344 | package | PAC chain whose 64-byte name field is not ASCII, so the `IsPac` header rule refuses it; the chain reads with 3–18 members |
| 184 | script | `.bmmp` minimap member: first byte is a record count and the length is exactly count x 16; no magic, so the script rule refuses it (the family label is wrong, not the bytes) |
| 111 | script | flat payload whose first byte is not an LZ10 type byte (16 `.dat` tables and 95 `.bmmp` members whose length is not count x 16); no reader for the layout, so no preview is claimed |
| 12 | script | `.bmed` flat table that the script rule refuses because it is neither NARC nor LZ10; table framing passes |
| 5 | package | nameless count+offset container (17 entries, payload from byte 72; `tdata_*.pac`); no NARC, GPC or PAC framing |
| 4 | script | `.bmmp` starting with 0x10 whose three-byte decoded size is zero, so the LZ10 rule refuses it |
| 2 | package | `ev99_liner.gp1`, `ev99_ship.gp1`: a GPC1 container behind a 4-byte member prefix (bytes `61 31 01 00 00` then `GPC1` at +5) |
| 1 | sound-defines | `sound_data.sadl` starts `#pragma once`; the rule wants `#def`, so a readable text file is refused |

Total 1,141. No occurrence is left without a cause.

## Animation: 478 members

| | |
|---|---:|
| Refused animation members | 478 |
| Reproduced with a matching SHA-256 | 478 |
| `.nsbta` | 467 |
| `.nsbca` | 10 |
| `.nsbma` | 1 |
| Containers (`.amdj` PAC files) | 247 |
| LZ10 decode succeeds, decodes to BTA0/BCA0/BMA0 with one section in range | 478 |
| Packed stream larger than decoded | 469 |
| Packed stream equal to decoded | 9 |

The cause is the rule, not the files. All 478 members are LZ10 streams whose declared decoded size
is **not larger** than the packed file (for example 1,612 B decoded from 1,751 B packed). The
census wrapper rule treats `decoded <= packed` as a refusal
("declared decoded size does not exceed the packed length"), which assumes LZ10 always shrinks.
These 478 are plain stored-byte streams with a small negative gain: they decode, and the decoded
bytes carry a valid G3D header (BTA0 with one SRT0 section, BCA0, BMA0) whose section offsets are
inside the file. A preview is possible as soon as the rule accepts them.

## Packages: 351

| Cause | Count | Preview |
|---|---:|---|
| PAC chain, name field not ASCII | 344 | yes: member list (3–18 members; 210 have 3, 85 have 4, 20 have 8) |
| Nameless count+offset container | 5 | yes: 17 indexed entries from byte 72 |
| GPC1 behind a 4-byte prefix | 2 | no |

The 344 PAC files were already known at ROM level in the census (121 files are marked
`ok (PAC)`); these 344 are members of GPC2 containers, and their name field carries Shift-JIS
bytes, so `IsPac` refuses them although the 80-byte chain reads cleanly.

## Script: 311

| Cause | Count | Preview |
|---|---:|---|
| `.bmmp` count x 16 layout | 184 | yes: fixed 16-byte records |
| Flat payload, first byte not LZ10 | 111 | no |
| `.bmed` flat table | 12 | yes: table rows |
| `.bmmp` with a zero decoded size | 4 | no |

The 111 without a preview are 16 `.dat` tables (`battleaction.dat`, `spell.dat`, `spell2.dat`,
and 13 `param.pac` members `p_50x.dat`, `p_51x.dat`) and 95 `.bmmp` minimap members. Their
refusal is named (the script rule's LZ10 test fails), but no layout has been proved, so no preview
is claimed.

## Sound defines: 1

`sound_data.sadl` is plain text starting `#pragma once` and including `bgm.sadl`. The rule checks
for `#def`; the file is readable and exportable as text, so a preview is trivially possible.

## Rule gaps this pass proves

1. `Nns` refuses an LZ10 member whose decoded size does not exceed the packed length (478 cases).
   A packed file can be larger than its content; the test should be that the declared size is a
   positive size that fits a G3D member, not that it grew.
2. `IsPac` requires printable ASCII in the 64-byte name field (344 cases). Retail PAC names are
   Shift-JIS; the chain itself validates (header 80, step aligned, terminator).
3. The census family rule labels `.bmmp` as `script` (283 cases). It is minimap data.
4. The structure check has no PAC case and no count+offset case; both are containers the
   application can already read (`DqixGraphics.ReadPac` for PAC).

## What is not proved

- The previews are structural: decoded G3D sections, member lists, table rows, indexed entries.
  No frame was rendered and no pixel was drawn in this pass.
- The 99 `.bmmp` members that do not satisfy `length == count x 16` have no proved layout; their
  refusal is named, their content is not.
- The two `.gp1` prefixes decode by the GPC2 member rule on paper, but the prefix was not
  decoded in this pass, so they keep no preview.
