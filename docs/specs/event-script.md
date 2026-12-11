# SB2 script bank (`.stb`)

The census labels 736 occurrences `event-script`. All 736 start with `SB2\0`: 523 under
`data/data/event`, 165 under `evspt_lv5`, 33 under `scenario`, 13 under `menu`, 2 under
`event_lv5`. They are one container, not one per folder.

## References used

| Source | Commit | What it gives |
|---|---|---|
| `ojsaucer/DQIX-3DS` `tools/dqixsb2.py` | main | the structural container (`0x40` header, id/offset table, payloads from `data_offset`), and the statement that no public bytecode spec exists |
| `DQIX/dqix-decomp` `src/Resource/Script.cpp` | `6bc290369117830e839bd363ca1536858c89d98b` | `FileHeader` with instruction count, data offset, data length, string count; `InstructionPrefix` with opcode, argument count, 2-bit types padded to 4 bytes, one u32 per argument |
| `DQIX/dqix-script-disasm` `src/Script.cpp` (MIT) | main | the same encoding, the 3-byte header plus type bytes padded to 4, and `0xFFFFFFFF` as the no-string sentinel |

The decompilation's header does **not** carry the `SB2` magic, so the magazine is a level-5 wrapper
around the same instruction encoding, not the same file type.

## Container layout (USA bytes)

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | `SB2\0` | proved, 736/736 |
| 0x04 | 4 | entry offset (end of the code region) | proved on shape A |
| 0x08 | 4 | data offset = `0x40 + 8 * table_count` | proved, 736/736 |
| 0x0C | 4 | header size = `0x40` | proved, 736/736 |
| 0x10 | 4 | table count, 1 to 107 | proved |
| 0x14 | 44 | reserved | **not** all zero: one byte is 1 in every parsed file; meaning raw |
| 0x40 | 8 x count | table: u32 id, u32 absolute offset | ids unique; offsets 4-aligned, inside the entry region |
| data_offset | n | instruction stream | proved on 702 files |
| entry_offset | n | entry data the table points into | offsets proved in range; layout raw |

## Two payload shapes

- **A, code then entries (702 files).** `entry_offset > data_offset`. An instruction walk from
  `data_offset` lands exactly on `entry_offset` in all 702 files, so the code region ends there.
  880,471 instructions, 390 to 2,252 per file, 35 to 111 distinct opcodes per file.
- **B, open-ended code (32 files).** `entry_offset <= data_offset` (often `0x48`). The walk runs
  from `data_offset` until an instruction no longer fits; that stop is a measurement, so these
  counts (245,257 instructions) are bounded, not exact.

## Instruction encoding (as used here)

`u16 opcode`, `u8 argument count` (0 to 32 accepted), then `(count + 3) / 4` type bytes, padded to a
4-byte boundary; then one u32 per argument. Two bits per argument: 0 string offset, 1 int, 2 float,
3 invalid. Type 3 counts as a defect; none is invented into a name.

Opcodes keep their numbers: `opcode_0xNN`. No source consulted names the opcodes of this container,
so no name is claimed.

## What is not proved

- The entry data (the region the table offsets point into) has no proved layout. Only its bounds.
- String arguments are not resolved: the pool is not located, so a type-0 value is left raw.
- Shape B's code end is a stop, not a boundary.
- Alignment of `entry_offset`: 4 in every file, 16 in none of the 13 tested, so the 16-byte
  alignment the decomp records for decoded scripts does not hold here.

## Tests

`tests/readers/event/Invoke-DqixEventScript.ps1 -Rom <rom>` walks all 736 census occurrences
read-only and writes `event-scripts.csv` and `event-scripts-summary.json` to the output folder.
The two refusals are named (`data/data/scenario/title_gyalel.stb`: opcode 0x4b40 claims 76
arguments at 0xe22c; `data/data/event_lv5/inevent.pac!inevent.stb`: not a GPC2 container). No
ROM-free suite yet.
## Correction, 2026-12-11: the instruction shape

A later pass (`tests/readers/opcodes/`, doc `docs/workbench/opcode-names-2026-12-11.md`) walked the
same 736 files with a different instruction shape and it fits better. Each instruction is **three
u32 words**: opcode, argument 1, argument 2, with opcode `0x15` followed by a count word and that
many value words after the instruction.

Measured on the retail ROM, exit 0:

| | Earlier walk (this spec above) | Three-word walk |
|---|---:|---:|
| Files walked | 734 of 736 | **736 of 736** |
| Instructions | 880,471 | **646,542** |
| Refusals | 2 | **0** |
| Opcodes | 35 to 111 distinct per file | **24, all 0x01 to 0x1E** |
| Instruction checks failing | not used | **0 of 646,542** |

The three-word walk lands exactly on the entry table in 736 of 736 files, and 1,939,626 argument
words account for the code area. 23 opcodes are named from game-code evidence, with checks:
`0x03` push_constant (384,516), `0x06` add (79,694), `0x15` invoke_engine_function (77,825),
`0x04` drop, `0x0B` negate, `0x13` call_routine (20,335 calls), and 17 more. `0x12` stays raw
because its reading is only inferred. Sections 2,489; string arguments 17,382; jumps 4,493;
compares 3,212.

The earlier walk above is kept as history. Its two refusals were an artefact of the wider shape,
not a property of the files. The container layout (0x40 header, id/offset table, code) is unchanged
and is confirmed by the new pass.
