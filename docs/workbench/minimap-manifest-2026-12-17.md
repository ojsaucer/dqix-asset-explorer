# Minimap manifest MBK/MAP: reference check and named refusal (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 3 census `minimap-manifest`
rows. No ROM-derived asset is committed.

## Reference repository check

The six campaign reference repositories were checked at these exact commits on 2026-12-17.
Searches covered `.mbk`, `.MAP`, `MBK`, `minimap.gp2`, `C01M0000`, `C01M`, `A5 00 C7 D2` and
`A3 01 3E E7`.

| Repository | Exact commit | Result |
|---|---|---|
| `ZevyaDev/dqix-decomp` (branch `decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | No `.MBK`/`.MAP` reader and no `minimap.gp2` reader. Minimap-named functions are game UI code (`RunMinimapScript_02020c18`, `SetMinimapName_02023b0c`, `AddMinimapImage_020277f4`), not a file decoder. |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | No `.MBK`/`.MAP` reader and no `minimap.gp2` reader. |
| `DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | No `.MBK`/`.MAP` or `minimap.gp2` reader. `docs/re/ROM_INVENTORY.md` lists `data/tmap` only; no minimap manifest layout. |
| `DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | No `.MBK`/`.MAP` or `minimap.gp2` reader. |
| `Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `runtime/mapmarks.c` `load_pics` reads `data/pack_lv5/minimap.gp2` through `gpc_open`, `gpc_names`, `gpc_get` and `l5_unpack`; it skips every member whose name does not end `.bmmp`. It does not parse `.MBK` or `.MAP`. The GPC helpers only open the container and decode its members; they do not decode the `.MBK`/`.MAP` payload. |
| `dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No `.MBK`/`.MAP` or `minimap.gp2` reader. |

### What was used, verified, and left unknown

- **Used:** only `Dragon-Quest-IX-Modern` `mapmarks.c` `load_pics` as confirmation that
  `minimap.gp2` is a GPC2 archive and that the one payload it reads is `.bmmp`, not `.MBK`/`.MAP`.
- **Verified on our ROM:** `minimap.gp2` has 3 census manifest rows: `C01M0000.MBK` (51,158 B,
  head `A5 00 C7 D2`), `C01M0001.MBK` (14,444 B, head `A5 00 38 68`) and `C01M0000.MAP`
  (81,643 B, head `A3 01 3E E7`). All three are stored raw after GPC2 member decode; none starts
  with LZ10 `0x10` or LZ11 `0x11`. The printable bytes contain both whole contiguous names and
  split fragments. Whole names include `C01M0001.bmdj` at `0x08` of `C01M0001.MBK`,
  `A0010.col` at `0x31` of `C01M0000.MBK`, and `TEX02.nsbtx` at `0x31` of `C01M0000.MAP`.
  Other occurrences are split by control bytes: `C01M0000.MBK` at `0x08` has `C01M0` + `00 01` +
  `.bmdj`, and `C01M0000.MAP` at `0x08` has `C01M0` + `00 01` + `.bmbl`. Thus some names are
  whole and some are split; the bytes are not a list of whole names.
- **Unknown:** the `.MBK`/`.MAP` coding, record layout, field meanings, and whether the first
  four bytes are a header or a coding stamp. No reference in the six repositories describes it.

## Result

No layout is provable from the six references. No specialized reader or panel is added. The 3 rows
route to the merged generic inspector (`c16acd5`) with their existing named reason:

- `DqixAllFilesRoute` (`src/DqixDesktop/Shell/AllFilesPage.cs`, Agent 1 file):
  `Viewer="Generic inspector"` (`HasViewer=true`, `IsGenericInspector=true`) with reason
  `No viewer for minimap-manifest entries yet.`
- `DqixCensusRules` ledger: `refuted as a raster; the coded manifest's names are split by control bytes.`
  (existing shared wording; the bytes contain both whole and split names).
- Existing notes: `docs/specs/mbk.md` (unmeasured) and `research/unidentified/08-minimap.md`
  (both whole and split name occurrences).

No specialized route tag or public methods are added for this family. The 3 rows use the generic
inspector (metadata, bounded hex and raw original-byte export) until a reference or a proved
layout exists.

## Checks run

- Six-repository search for `.MBK`, `.MAP`, `MBK`, `minimap.gp2`, `C01M0000`, `A5 00 C7 D2`
  and `A3 01 3E E7`: only the `Dragon-Quest-IX-Modern` `.bmmp` container reader described above.
- Read-only extraction of the 3 members from `data/data/pack_lv5/minimap.gp2`: sizes and heads
  match the census; all 3 are raw GPC2 members. Whole-name and split-name byte checks match the
  spans above.
- Minimap route result: after the merged generic inspector (`c16acd5`), the 3 rows
  (`C01M0000.MBK`, `C01M0001.MBK`, `C01M0000.MAP`) route to `Generic inspector` with
  `No viewer for minimap-manifest entries yet.`; no specialized reader or viewer was added.
- No new committed test, no exe build and no GUI screen test were run. The existing routing audit
  records the same 3 rows as generic inspector.
