# Group 12 — Files that are not ROM resources (tool output and Subversion leftovers)

**Count:** 571 files, 733,070,500 bytes.
**This is 0.4% of the unidentified files and 87% of the unidentified bytes.**

| Kind | Files | Bytes | First four bytes | Where |
| --- | ---: | ---: | --- | --- |
| Tool output | 287 | 732,889,650 | `{"Sc`, `wind`, `[` + CRLF, `0xEFBBBF…` | `TEXTURE_LIBRARY/`, `SYMBOL_LIBRARY_ROM/` |
| Subversion leftovers | 284 | 180,850 | `K 25`, `0x…0A0A`, `NARC` | inside archives, under `.svn/` |

## Tool output

`TEXTURE_LIBRARY/details/assets-0000.js` … `assets-0193.js` (194 files, 173 MB) are the library's own
index pages. `TEXTURE_LIBRARY/assets.json` alone is 69 MB. The 53 JSON files under
`SYMBOL_LIBRARY_ROM/proofs` are proof records written by the symbol pipeline; `TEXTURE_LIBRARY/*.csv`
(11 files, 331 MB) are the library's inventories.

**Evidence:** every one of them names this workspace by absolute path inside the file, e.g.
`"ImagePath": "C:\\Users\\…\\TEXTURE_CANDIDATES\\images\\i0020328.png"`. A ROM resource cannot
contain the tool's own output path.

**Why they are counted:** the population rule excludes four *named* inventories
(`files.csv`, `images.csv`, `failed.csv`, `members.tsv`), `.png`, `.log` and the
`VIEWER_USER_DATA/` and `TEXTURE_CANDIDATES/` folders. The library's own inventories are named
`assets.csv`, `assets.json`, `assets-0000.js` and are not excluded, and `TEXTURE_LIBRARY/`,
`SYMBOL_LIBRARY_ROM/` are inside the population root list. So the tool's index of the ROM is
counted as ROM.

**Effect on the report:** the unidentified byte figure of 838,020,105 is 87% tool output. The
honest ROM byte figure for the unidentified family is about 105 MB, and the largest genuine group by
bytes is the dialogue group (48.7 MB), not the library index.

## Subversion leftovers

284 files under `<asset>/files/.svn/` — `text-base/*.svn-base`, `prop-base/*.svn-base`, `entries`,
`format`, `all-wcprops`. They come from inside the game's own archives: 100 from `btarc.nsarc`,
96 from `icon.nsarc`, 82 from `flditem.pac`, the rest from two more.

**Evidence**

1. `prop-base/F01flditem.bin.svn-base` is the plain-text property record `K 13` / `svn:mime-type` /
   `V 24` / `application/octet-stream` / `END` — the exact format Subversion writes.
2. `text-base/eb0100.chr.svn-base` is a complete `NARC` (member names `eb0100.bcfg`,
   `eb0100.nsbca`, `eb0100.nsbma`), i.e. a pristine copy of an archive the game ships elsewhere.
3. The `.svn/entries` and `.svn/format` files have no extension, which is why they also appear in
   the report's `(none)` bucket.

**What it is:** build-machine metadata that shipped in the retail ROM. It is not artwork, not data
tables, and not something a user would ever want to preview.

**Unlock:** nothing. It is pure noise in the count, and the fix is a population rule, not a decoder.

## What this page does not claim

It does not claim the tool output is wrong to exist — it is the library the viewer reads. It claims
only that counting it as a ROM resource misstates both the file count and, much more, the byte
total of the unidentified family.
