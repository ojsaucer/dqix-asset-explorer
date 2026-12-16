# Battle-action viewer and real-data proof, 2026-12-16

Branch `v1/15-battle-action-viewer`, base `92c0c60` (our `v1/14-script-viewer` commit). Real
workspace: `C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`, read-only
reference workspace. Inventory: `universal-inventory.json`, 104,031 rows. No exe was built or
packaged. No GUI window was opened; panel and image proof are headless.

## 1. Family and rows

The `battle-action` family has **1,011 rows**, all `BACT` / `.bact`. All 1,011 rows resolve from
the workspace archives and parse with the tagged-table walk already proved in
`tests/readers/battleaction/DqixBattleActionTable.cs` and `docs/specs/battle-action-table.md`
(2026-12-11, 930-row census). The inventory adds 81 rows from three PAC containers that the old
census did not count:

| Top container | Rows | Parsed | Refused | Records | Sections |
| --- | ---: | ---: | ---: | ---: | ---: |
| `data/data/pack_lv5/enemy.gp2` | 602 | 602 | 0 | 95,996 | 1,495 |
| `data/data/skill/actskl.nsarc` | 160 | 160 | 0 | 11,384 | 160 |
| `data/data/skill/actspl.nsarc` | 84 | 84 | 0 | 3,365 | 84 |
| `data/data/skill/actetc.nsarc` | 67 | 67 | 0 | 2,091 | 67 |
| `data/data/bin/battleaction.dat` | 53 | 53 | 0 | 1,345 | 53 |
| `data/data/bin/spell.dat` | 14 | 14 | 0 | 392 | 14 |
| `data/data/bin/spell2.dat` | 14 | 14 | 0 | 392 | 14 |
| `data/data/pack_lv5/chara_mp.gp2` | 13 | 13 | 0 | 1,540 | 13 |
| `data/data/chara_sub/s017b.chr` | 1 | 1 | 0 | 24 | 1 |
| `data/data/chara_sub/s019f.chr` | 1 | 1 | 0 | 26 | 1 |
| `data/data/bin/actdef.nsarc!default.bact` | 1 | 1 | 0 | 596 | 38 |
| ROM-level `data/data/bin/defaultaction.bact` | 1 | 1 | 0 | 85 | 9 |
| **Total** | **1,011** | **1,011** | **0** | **117,236** | **1,949** |

`battleaction.dat`, `spell.dat` and `spell2.dat` are PAC archives that contain `.bact` records;
`docs/workbench/battleaction-index-test.md` already proved `battleaction.dat` is a PAC of 53
records, not an index into `actspl.nsarc`. All nested chains (`enemy.gp2!<mon>.mon!<file>.bact`
and `chara_mp.gp2!<char>.chr!<file>.bact`) resolve through `DqixArchiveView`.

## 2. Reader and preview panel added

Added to existing `DqixGameplayData.cs` (already in `CompileAll2.ps1` and
`dqix-release-files.json`; no new runtime file):

- `DqixBattleActionPreview.Read(byte[] storedBytes, string name)`: ports the header and record walk
  of `DqixBattleActionTable.cs` (`u32` count, string offset, string size, string count; `u16` tag,
  `u8` value count, `u8` 2-bit types; extra word on value counts over four; values; alignment;
  `0xFFFFFFFF` filler to the string block). It resolves string offsets against the string block,
  formats numbers and floats, and keeps every record as index, offset, section, tag, value count,
  type bits and arguments. A non-conforming file is refused with the exact boundary reason.
- `DqixBattleActionPreview.RenderTableBitmap(width, height, maxRows)`: renders the decoded record
  rows with tag as decimal, section, value count, type bits and arguments. Refused input draws its
  refusal sentence instead of an invented table.
- `DqixBattleActionPreviewPanel : UserControl`: `BactPreviewGrid` (ListView),
  `BactPreviewSummary`, `BactPreviewStatus`, `ShowBact(bytes, name)`,
  `ShowMember(archivePath, memberName)`, `ControlReport()` and `MissingControls()`. Main-window
  routing is a v1/06 handoff.

Controls report:
`BactPreviewGrid,BactPreviewStatus,BactPreviewSummary; Renderer=DqixBattleActionPreview.RenderTableBitmap; Reader=DqixBattleActionPreview.Read`.
`MissingControls` is empty.

## 3. Real-data result (all 1,011 rows)

- **1,011 parsed, 0 refused, 0 resolve failures.**
- **117,236 records, 1,949 sections.**
- **967 records with more than four values; all 967 extra words marked `0xFFFFFF` in the high
  three bytes.**
- **0 unresolved string offsets.**
- **1,011 table bitmaps rendered, 0 render failures, 997 distinct PNG SHA-256.**
- 14 duplicate render images:
  - 13 pairs where `spell.dat!spNNNN.bact` and `spell2.dat!spNNNN.bact` render the same image
    (`sp0103`, `sp0111`, `sp0112`, `sp0113`, `sp0114`, `sp0116`, `sp0120`, `sp0128`, `sp0129`,
    `sp0130`, `sp0131`, `sp0132`, `sp0133`).
  - 1 pair `enemy.gp2!b018b_f.mon!b018a_f.bact` and `enemy.gp2!b018a_f.mon!b018a_f.bact`.
- No refused rows to name. There are no missing rows in the inventory set.
- Probe wall time: 52.7 s total (parse 3.5 s with cached container views, bitmap render 47.2 s).

### Measured extra-word refinement

The existing spec records the extra word on records with more than four values as `0xFFFFFF0X` and
leaves its meaning unnamed. This run measured all 967 such records across the 1,011 rows:

| Value count | Extra-word low byte values (count of records) |
| ---: | --- |
| 5 | `0x01` (5), `0x02` (200) |
| 6 | `0x05` (23), `0x09` (15), `0x06` (36), `0x0a` (261) |
| 7 | `0x1a` (1), `0x2a` (425) |
| 8 | `0xa6` (1) |

For every one of the 967 records: the top three bytes of the extra word are `0xFFFFFF`; the low
byte has 2 bits per value after the first four, no bits set above the required count, and no
post-four type is 0 (string). The next value after a 4-value record therefore reads as the type
in the extra low byte: for example tag 12 in `actdef.nsarc!default.bact` has 5 values and
`0xFFFFFF02`, so its fifth value is float `1.1`, and tag 86 in `enemy.gp2!z000a.mon!z000a.bact`
has 7 values and `0xFFFFFF2a`, so value 4 is float `4.72` and values 5-7 are floats `5.9375`,
`15.0`, `2.0` (the old reader's type lookup treated post-four values as type 0 and printed their
raw bits as unresolved string offsets). The preview keeps the raw `ExtraWord` field and uses this measured low byte only for
display; it does not assign meaning to the word or to tag numbers. With this rule the whole
1,011-row run has 0 unresolved string offsets.

Tag meanings are not proved and are never named in the preview. The reader does not interpret
gameplay effects.

### Panel samples (headless, real bytes)

- `actspl.nsarc!sp009.bact`: parsed, 25 rows, 25 records, 1 section.
- `actskl.nsarc!sp063.bact`: parsed, 117 rows, 117 records.
- `battleaction.dat!sp009.bact`: parsed, 20 rows, 20 records, 1 section.
- `enemy.gp2!z000a.mon!z000a.bact`: parsed, 135 rows, 135 records, 2 sections, 1 extra word, 0
  unresolved strings.
- Hero `chara_mp.gp2!mp0200b.chr!mp0200.bact`: parsed, 111 rows, 111 records; first records match
  the proved script: tag 16, tag 18 `chara/mp0200be.chr`, tag 19, tag 33 `7
  chara/mp0200be.chr`, tag 69 `101 101`, tag 9 `3 2 2.0`, tag 77 `0.75`, tag 10 `3`, tag 9
  `2 2 2.0`, tag 3 `7 attack1b`, tag 26 `7 0.5`, tag 9 `1`.
- Refusal paths: missing archive returns `archive is missing: ...` with 0 rows; a 4-byte input
  returns `shorter than the 16-byte table header` with 0 rows.

Honesty: table bitmaps are images rendered from decoded rows, not screenshots of the WinForms
panel. The panel was constructed headless and its row/control counts checked; GUI layout was not
viewed. Main-window routing is still a v1/06 handoff.

## 4. Coverage matrix and audit update

Updated `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` and
`docs/workbench/viewer-coverage-audit-2026-12-16.md`:

- Proven: **2 families / 1,763 rows = 1.69% of 104,031 / 1.83% of 96,568 non-gap rows**.
- Partial: **16 families / 93,571 rows = 89.95% all / 96.90% non-gap**.
- No-viewer: **9 families / 8,697 rows = 8.36% all / 1.28% non-gap**, including `unreferenced`
  7,463 gap rows that are not game assets.
- `battle-action` moved no-viewer -> partial: 1,011 of 1,011 rows parsed and rendered, 0 refused.
  It still needs the v1/06 main-window host and has no GUI view checked; it is partial, not proven.

## 5. Checks, limits, and v1/06 handoff

- Checks: `CompileAll2.ps1` exit 0 (`compile ok`); `Test-DqixGameplayData.ps1` exit 0 PASS 38;
  `Test-DqixWorkers.ps1` exit 0 PASS 32; `Test-DqixModelAutoLoad.ps1` exit 0 PASS 258.
- Not run: full ROM-free gate, exe build/package, GUI window clicks/screenshots.
- v1/06 handoff: host `DqixBattleActionPreviewPanel` from `DqixGameplayData.cs` for `battle-action`
  rows. Call `ShowBact(bytes, name)` with the decoded `.bact` member bytes, or
  `ShowMember(archivePath, memberName)` for a single-level archive. For nested chains
  (`enemy.gp2!<mon>.mon!<file>.bact`, `chara_mp.gp2!<char>.chr!<file>.bact`), resolve each
  `!` member with `DqixArchiveView` and pass the final member bytes to `ShowBact`. Keep the refusal
  text for malformed inputs. Do not name tag meanings.
- No shared test suite was edited. No v1/06-owned file was edited.
