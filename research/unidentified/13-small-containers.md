# Group 13 — Small containers, text defines, and what stays unexplained

**Count:** 23 files, 814,592 bytes. Divided into three parts: two explained, one not.

## Explained: containers under an extension the family map does not list (11 files, 550,274 bytes)

| Extension | Files | First four bytes | What it is |
| --- | ---: | --- | --- |
| `.nsarc` | 7 | `NARC` | Nitro archive: `treasure.nsarc`, `actdef.nsarc`, `btarc.nsarc`, `icon.nsarc`, `actetc.nsarc`, `actskl.nsarc` |
| `.gp1` | 4 | `GPC1` | The first version of the game's own package container: `ev99_liner.gp1`, `ev99_ship.gp1` |

`DqixGpcVerifier.Read` already accepts `GPC1` and `GPC2`; `DqixAssetContainers` already opens
`NARC`. The family map lists `.gp2` but not `.gp1`, and does not list `.nsarc` at all. That is the
entire reason these 11 files are unidentified. `treasure.nsarc` is the parent of 268 scenario
dialogue members (group 1), so naming this container also names a parent that matters.

**Unlock:** 11 files, and one parent relationship (dialogue inside `treasure.nsarc`).
**Experiment:** add the two extensions and open the 11 files; every one already has a reader.

## Explained: sound definitions in plain text (4 files, 115,511 bytes)

`UNPACKED/data/data/sound/{se_btl,se_norm,bgm,sound_data}.sadl` begin `#define`. They are plain
ASCII `#define NAME<tab>number` lists — `#define WAVE_bt 100`, `#define SY_002`, `#define SP_t2520N`.
These are the sound driver's symbol list: the names the waves and sequences have inside `SDAT`.

**What it is:** a readable name map for the audio family. **What it is not:** audio data, and not a
`SDAT` (the three `SDAT` files in this workspace are separate).
**Unlock:** it gives the audio viewer names to show instead of indices, for 4 files.
**Experiment:** none needed for identification; the first byte is `#` and the lines are readable.

## Unexplained: three minimap attachments and five placement files (8 files, 148,807 bytes)

| Extension | Files | Bytes | First four bytes | Parent |
| --- | ---: | ---: | --- | --- |
| `.map` | 1 | 81,643 | `0xA3013EE7` | `minimap.gp2` (`C01M0000.MAP`) |
| `.MBK` | 2 | 65,602 | `0xA500C7D2`, `0xA5003868` | `minimap.gp2` (`C01M0000.MBK`, `C01M0001.MBK`) |
| `.bpos` | 5 | 1,562 | `0x10200400` (LZ10) | `data/map/*.ambl` (`Z01M0100.bpos` …) |

**Evidence gathered**

- `.map` and `.MBK` carry a four-byte word that is *different in each file* (`0xA3013EE7`,
  `0xA500C7D2`, `0xA5003868`) — so it is not a magic. What follows is mostly non-printable bytes in
  which long ASCII runs appear: `.bmdj`, `.bmbl`, `TEX02.nsbtx`, `A0010.col`, and the build-machine
  path fragments `p\src\` and `\data\`. The runs `)*+,-./0123P` and `@ABC` in the same body are the
  mark of a *length- or distance-coded* stream, not a plain table.
- `.bpos` is LZ10 (`0x10` + 24-bit size), so its payload can be decompressed, but nothing in the
  decompressed head identifies it. The repository's own table calls BPOS "placement-feature data"
  (`DQIX-SCENE-AREA-RESEARCH.md` §1) and says the probe parsed `.bpos` files "in scope" — but this
  group's payload does not match the script container's first opcode range, so the parse claim
  does not cover it.

**What they are not:** not `.obg` tiles (different first word, different size class), not packages,
not text.

**Unlock:** small in file count, but `.MBK` is 64 KB and sits beside `C01M0000.obg` — it may be the
minimap's compressed source or a second representation, which would matter for minimap accuracy.

**The one experiment that settles each:**

1. `.MBK`: take `C01M0001.MBK` (14,444 bytes) and `C01M0001.obg` from the same archive, decode the
   `.obg` tile grid to a raster, and check whether the `.MBK` body is a compressed form of the same
   raster. If the sizes line up, `.MBK` is a packed minimap graphic.
2. `.map`: `C01M0000.MAP` (81,643 bytes) names `.bmbl` and a `.nsbtx` in its body; open it as a
   length-coded stream and see whether the decoded body is the area's resource list.
3. `.bpos`: decompress one file and print the first 64 bytes; if the first word is a small count
   and the rest are offsets, it is the same table shape as `.beff` (group 10) and the experiment
   there applies here.
