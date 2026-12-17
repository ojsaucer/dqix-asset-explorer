# Minimap manifest MBK/MAP: reference check and named refusal (2026-12-17)

Agent 2, branch `work/agent2` at `0f43e87`. Read-only check of the 3 census `minimap-manifest`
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
  with LZ10 `0x10` or LZ11 `0x11`. Printable fragments include `.bmdj`, `.bmbl`, `.col` and
  `.nsbtx`, but they are split by control bytes and do not form whole names.
- **Unknown:** the `.MBK`/`.MAP` coding, record layout, field meanings, and whether the first
  four bytes are a header or a coding stamp. No reference in the six repositories describes it.

## Result

No layout is provable from the six references. No reader or panel is added. The 3 rows keep
their existing named no-panel refusal:

- `DqixAllFilesRoute` (`src/DqixDesktop/Shell/AllFilesPage.cs`, Agent 1 file):
  `No viewer for minimap-manifest entries yet.`
- `DqixCensusRules` ledger: `refuted as a raster; the coded manifest's names are split by control bytes.`
- Existing notes: `docs/specs/mbk.md` (unmeasured) and `research/unidentified/08-minimap.md`
  (names split by control bytes).

No route tag or public methods are added for this family. Agent 1 leaves the `minimap-manifest`
route unchanged until a reference or a proved layout exists.

## Checks run

- Six-repository search for `.MBK`, `.MAP`, `MBK`, `minimap.gp2`, `C01M0000`, `A5 00 C7 D2`
  and `A3 01 3E E7`: only the `Dragon-Quest-IX-Modern` `.bmmp` container reader described above.
- Read-only extraction of the 3 members from `data/data/pack_lv5/minimap.gp2`: sizes and heads
  match the census; all 3 are raw GPC2 members.
- No new test, no exe build and no GUI screen test were run. The existing routing audit records
  the same 3 no-panel rows.
