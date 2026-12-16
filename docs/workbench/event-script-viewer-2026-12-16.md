# Event-script viewer and real-data proof, 2026-12-16

Branch `v1/16-event-script-viewer`, base `55b4a59` (our `v1/15-battle-action-viewer` commit). Real
workspace: `C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`, read-only
reference workspace. Inventory: `universal-inventory.json`, 104,031 rows. No exe was built or
packaged. No GUI window was opened; panel and image proof are headless.

## 1. Family and rows

The `event-script` family has **736 rows**, all `SB2` / `.stb`. All 736 rows resolve from the
workspace (690 member rows inside `.gp2`/`.pac` containers with 0 name fallbacks, plus 46 ROM loose
files). Every row carries `SB2\0` and parses.

| Prefix | Files | Instructions | Sections |
| --- | ---: | ---: | ---: |
| `data/data/event` | 523 | 270,042 | 1,572 |
| `data/data/evspt_lv5` | 165 | 344,343 | 495 |
| `data/data/event_lv5` | 2 | 488 | 6 |
| ROM loose (`scenario` 33 + `menu` 13) | 46 | 31,669 | 416 |
| **Total** | **736** | **646,542** | **2,489** |

The old `DqixEventScriptPreview` reader used the variable-length instruction shape from
`tests/readers/event/DqixEventScript.cs`. That shape stopped on one file,
`data/data/scenario/title_gyalel.stb`, where opcode 0x4b40 claimed 76 arguments at 0xe22c, and
reached `data/data/event_lv5/inevent.pac!inevent.stb` only if the outer container could be read.
The later pass in `tests/readers/opcodes/DqixOpcodeNames.cs` and
`docs/workbench/opcode-names-2026-12-11.md` proved the three-word shape on all 736 files. This
preview uses that proved shape, so both old refusal rows now parse; there are no refused rows in
the census.

## 2. Reader and preview panel added

Changed in existing `DqixGameplayData.cs` (already in `CompileAll2.ps1` and
`dqix-release-files.json`; no new runtime file):

- `DqixEventScriptInstructionView`: index, section index/id, absolute offset, code offset, opcode,
  raw Arg1/Arg2, mnemonic, operands text, extra value words, resolved string offset/value.
- `DqixEventScriptPreview` (extended):
  - Checks the SB2 header (`SB2\0`, 0x40 header, table count 1..1024,
    `data_offset = 0x40 + 8 * count`, unique ids, 4-aligned section offsets inside the file).
  - Sorts section entries by offset; each section routine starts at `section_offset + 0x38`.
  - Walks **three-word instructions**: opcode word (low 16 bits, high 16 must be zero), Arg1,
    Arg2. `0x15` with Arg2 in 1..31 would consume that many extra words after the instruction;
    in this census all 77,825 `0x15` instructions have Arg2 = 0, so none are consumed. The walk
    stops at `0x0F` return; every one of the 2,489 sections reaches a return.
  - Validates every instruction with the checks from `DqixOpcodeNames.cs` (0x03 type 1..3, 0x0E
    compare 40..45, jump targets in section, call targets in file, 0x14 offset in file, 0x15
    Arg2 <= 32, other opcodes 0x01..0x1E). A failed check refuses with the exact boundary reason.
  - Uses only the 23 opcode names validated in `opcode-names-2026-12-11.md`; `0x12` stays raw as
    `op_0x0012`. No operand meaning is invented for raw words.
  - Resolves `0x03` type-3 string constants at `data_offset + Arg2` when the bytes are
    NUL-terminated inside the file. ASCII-printable bytes are shown directly; other bytes are
    shown as `\xNN` so the stored bytes stay unambiguous (most event text is Shift-JIS).
  - Refusal text from malformed input is kept verbatim; `Refuse(name, reason)` supports host-level
    refusal.
- `DqixEventScriptPreview.RenderTableBitmap(width, height, maxRows)`: renders the decoded
  instruction rows (index, section, offset, opcode hex, mnemonic, operands) to a real PNG-able
  bitmap. Refused input draws the refusal text instead of a table.
- `DqixEventScriptPreviewPanel : UserControl`: controls `EventScriptGrid`,
  `EventScriptSummary`, `EventScriptStatus`; `ShowScript(bytes, name)`,
  `ShowMember(archivePath, memberName)`, `ControlReport()`, `MissingControls()`. Main-window
  routing is a v1/06 handoff.

Controls report:
`EventScriptGrid,EventScriptStatus,EventScriptSummary; Renderer=DqixEventScriptPreview.RenderTableBitmap; Reader=DqixEventScriptPreview.Read`.
`MissingControls` is empty.

## 3. Real-data result (all 736 rows)

- **736 parsed, 0 refused, 0 resolve failures.**
- **2,489 sections, 646,542 instructions** (1,939,626 code words = 3 x 646,542).
- **24 distinct opcodes**: 23 named and `0x12` raw with 21 instructions.
- **17,382 string constants, 17,382 resolved, 0 unresolved.**
- **736 table bitmaps rendered, 0 render failures, 735 distinct PNG SHA-256.**
- One duplicate image: `data/data/event_lv5/inevent.gp2!inevent.stb` and
  `data/data/event_lv5/inevent.pac!inevent.stb`.
- No refused rows to name.
- 20,335 routine calls, 4,493 jumps, 3,212 compares, 4,456 labels, 522 wait_frames, 77,825
  invoke_engine_function. For all 77,825 invokes, Arg1 is in 1..13 and Arg2 is 0; no trailing
  value words were consumed.
- Max instructions in one file: **12,072** (below the panel cap of 20,000 rows); max resolved
  strings in one file: 260.
- Probe wall time: 46.2 s total (parse 3.9 s, bitmap render 27.5 s, remainder resolution).

### Opcode counts measured on the 736 rows

| Opcode | Mnemonic | Count |
| ---: | --- | ---: |
| 0x01 | push_variable | 6,830 |
| 0x02 | push_variable_reference | 5,805 |
| 0x03 | push_constant | 384,516 |
| 0x04 | drop | 22,069 |
| 0x05 | store | 2,036 |
| 0x06 | add | 79,694 |
| 0x07 | subtract | 589 |
| 0x08 | multiply | 5,020 |
| 0x09 | divide | 12 |
| 0x0B | negate | 21,930 |
| 0x0E | compare | 3,212 |
| 0x0F | return | 2,489 |
| 0x10 | jump | 901 |
| 0x11 | jump_if_truth | 3,571 |
| 0x12 | `op_0x0012` (raw, unnamed) | 21 |
| 0x13 | call_routine | 20,335 |
| 0x14 | drop_string | 3,178 |
| 0x15 | invoke_engine_function | 77,825 |
| 0x16 | label | 4,456 |
| 0x17 | wait_frame | 522 |
| 0x19 | or | 1,520 |
| 0x1A | not | 7 |
| 0x1D | sine | 2 |
| 0x1E | cosine | 2 |

These match the counts in `docs/workbench/opcode-names-2026-12-11.md`. Section headers (0x38 bytes
at each section start) and the header `entry_offset` field are kept raw; section bounds come from
the sorted table offsets, not from the old entry-offset split. The reserved header region is left
raw; it is not assumed to be all zero (the census has 122 nonzero reserved bytes).

### Panel samples (headless, real bytes)

- `data/data/event/ev01130.gp2!ev01130.stb`: parsed, 329 rows, 3 sections, 329 instructions, 14
  strings resolved, 39 invokes, 9 calls, 8 jumps. First rows: `0x0003 push_constant int 500`,
  `0x0003 push_constant int 60`, `0x0006 add`, `0x0002 push_variable_reference a1=0 a2=1`,
  `0x0015 invoke_engine_function a1=2 a2=0`, `0x0011 jump_if_truth target 0x17e0`,
  `0x0003 push_constant string ...` (Shift-JIS bytes shown as `\xNN`).
- `data/data/scenario/title_gyalel.stb`: old parser refusal; now parsed, 21 rows, 1 section, 21
  instructions.
- `data/data/event_lv5/inevent.pac!inevent.stb`: old container refusal; now parsed, 244 rows,
  3 sections, 244 instructions.
- `data/data/menu/auction.stb`: parsed, 5,527 rows, 107 sections, 5,527 instructions.
- Refusal paths: missing archive returns `archive is missing: ...` with 0 rows; a 4-byte input
  returns `file is smaller than the 0x40 header`; a 0x40 input with zero header size returns
  `header size is 0`.

Honesty: table bitmaps are images rendered from decoded rows, not screenshots of the WinForms
panel. The panel was constructed headless and its row/control counts checked; GUI layout was not
viewed. Main-window routing is still a v1/06 handoff.

## 4. Coverage matrix and audit update

Updated `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` and
`docs/workbench/viewer-coverage-audit-2026-12-16.md`:

- Proven: **2 families / 1,763 rows = 1.69% of 104,031 / 1.83% of 96,568 non-gap rows**.
- Partial: **17 families / 94,307 rows = 90.65% all / 97.66% non-gap**.
- No-viewer: **8 families / 7,961 rows = 7.65% all / 0.52% non-gap**, including `unreferenced`
  7,463 gap rows that are not game assets.
- `event-script` moved no-viewer -> partial: 736 of 736 rows parsed and rendered, 0 refused. It
  still needs the v1/06 main-window host and has no GUI view checked; it is partial, not proven.
- Note: top-line counts use whole-family status; the CSV keeps row-level status for the 13 refused
  script DAT rows and 607 unresolved unknown rows (620 rows). A direct CSV status sum gives partial
  93,687 and no-viewer 8,581; both still total 104,031.

## 5. Checks, limits, and v1/06 handoff

- Checks: `CompileAll2.ps1` exit 0 (`compile ok`); `Test-DqixGameplayData.ps1` exit 0 PASS 38;
  `Test-DqixTestRegistry.ps1` exit 0 PASS.
- Not run: full ROM-free gate, exe build/package, GUI window clicks/screenshots.
- v1/06 handoff: host `DqixEventScriptPreviewPanel` from `DqixGameplayData.cs` for `event-script`
  rows. Call `ShowMember(archivePath, memberName)` for single-level `.gp2`/`.pac` events, or
  `ShowScript(bytes, name)` for ROM loose `.stb` files. Keep the refusal text for malformed input;
  keep `0x12` numeric and do not name operands that are not proved.
- No shared test suite was edited. No v1/06-owned file was edited.
