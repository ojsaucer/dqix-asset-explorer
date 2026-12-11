# Event-script family: 736 `.stb` files read

Run 2026-12-11 on the retail USA ROM, read-only, against the v3 census
(`%TEMP%\a03-census-v3\census.csv`, family column `event-script`). Tool:
`tests/readers/event/DqixEventScript.cs`, driver `tests/readers/event/Invoke-DqixEventScript.ps1`,
exit 0. Outputs: `%TEMP%\a03-event\event-scripts.csv`, `event-scripts-summary.json`.

## What the family is

All 736 occurrences carry the magic `SB2\0` and are `.stb` files: 523 under `data/data/event`,
165 under `evspt_lv5`, 33 under `scenario`, 13 under `menu`, 2 under `event_lv5`. So the family is
one container used by three menus and the event system, not an event-only format. The census label
is close enough to keep, but the family is better called the SB2 script bank.

## Result

| | |
|---|---:|
| Occurrences | 736 |
| Parsed | 734 |
| Refused, named | 2 |
| Shape A: code then entries | 702 |
| Shape B: open-ended code | 32 |
| Instructions, shape A | 880,471 |
| Instructions per shape-A file | 390 to 2,252 |
| Distinct opcodes per shape-A file | 35 to 111 |
| Instructions, shape B (bounded) | 245,257 |
| Table count | 1 to 107 |
| Entries per file | 1 to 107 |

Proof of the code region: on shape A the instruction walk from `data_offset` lands exactly on
`entry_offset` (702 of 702 files), which is the same invariant the decomp records for its decoded
scripts and which no guess produced: it was measured on the bytes.

## References

- `ojsaucer/DQIX-3DS` `tools/dqixsb2.py` (main): container structure; it states plainly that no
  public bytecode specification for this container exists.
- `DQIX/dqix-decomp` `src/Resource/Script.cpp` at `6bc290369117830e839bd363ca1536858c89d98b`:
  header fields, instruction prefix, parameter types.
- `DQIX/dqix-script-disasm` `src/Script.cpp` (MIT): the same encoding and its padding rule.
- `DQIX/dqix-decomp` `src/Resource/Script.cpp` was read at that commit, not copied.

## Refusals

- `data/data/scenario/title_gyalel.stb`: opcode 0x4b40 claims 76 arguments at 0xe22c, so the walk
  crosses `entry_offset` rather than landing on it. The file is a different shape; no layout is
  claimed.
- `data/data/event_lv5/inevent.pac!inevent.stb`: the outer file is not a GPC2 container, so the
  member cannot be reached by this path. Named, not guessed.

## Not proved

- The entry data has bounds but no layout.
- String arguments are not resolved, because the string pool is not located.
- Shape B's stop point is a measurement.
- The reserved header byte at 0x18 is 1 in every parsed file and is left raw.
- The GPC2 name binding by CRC failed on the `data/data/event` members, so those members were
  reached by the census member index instead; the name-table rule needs a follow-up.
