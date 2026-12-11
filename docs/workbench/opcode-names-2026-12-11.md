# Opcode and tag names, 2026-12-11

Run on the retail USA ROM, read-only. Tool: `tests/readers/opcodes/DqixOpcodeNames.cs`, driver
`tests/readers/opcodes/Invoke-DqixOpcodeNames.ps1` (exit 0). Outputs in `%TEMP%\a03-opcodes\`:
`opcode-names.csv`, `opcode-counts.csv`, `event-walk.csv`, `opcode-summary.json`.

Frequency first, then a name only where the evidence names it, then a check of every occurrence of
that number on our own bytes. A number whose check fails keeps its hex form.

## Event scripts

736 occurrences, **736 resolved and SHA-256 matched**, 2,489 sections, **646,542 instructions**.
Every instruction is three words: opcode, then two argument words; `0x15` carries a count and that
many words follow it.

| op | name | count | check that ran on every occurrence |
|---:|---|---:|---|
| 0x03 | push_constant | 384,516 | type word is 1, 2 or 3 |
| 0x06 | add | 79,694 | none needed |
| 0x15 | invoke_engine_function | 77,825 | count word at most 32 |
| 0x04 | drop | 22,069 | none needed |
| 0x0B | negate | 21,930 | none needed |
| 0x13 | call_routine | 20,335 | target aligned and inside the file |
| 0x01 | push_variable | 6,830 | none needed |
| 0x02 | push_variable_reference | 5,805 | none needed |
| 0x08 | multiply | 5,020 | none needed |
| 0x16 | label | 4,456 | none needed |
| 0x11 | jump_if_truth | 3,571 | target inside its own section |
| 0x0E | compare | 3,212 | first word is 40 to 45 |
| 0x14 | drop_string | 3,178 | offset inside the file |
| 0x0F | return | 2,489 | none needed |
| 0x05 | store | 2,036 | none needed |
| 0x19 | or | 1,520 | none needed |
| 0x10 | jump | 901 | target inside its own section |
| 0x07 | subtract | 589 | none needed |
| 0x17 | wait_frame | 522 | none needed |
| 0x09 | divide | 12 | none needed |

**The 23 named opcodes cover 646,521 instructions and all of them pass their check, 0 fail.** One
more opcode appears: `0x12` on 21 instructions. It stays raw because the short-circuit reading is
marked INFERRED in the source, so the 24 observed opcodes sum to the full 646,542.

Evidence: `DQIX/wiki` `Event-Scripts.md` (opcode table; USA interpreter overlay 17
`func_ov017_021d4e38`, comparison sub-table `0x021d55a4`, sine `0x021d5d6c`, cosine `0x021d5de4`)
and `DQIX/dqix-decomp` `6bc290369117830e839bd363ca1536858c89d98b` `src/Resource/Script.cpp`.

### A finding to carry back: the instruction shape

The published shape is three u32 words. Our existing event reader
(`tests/readers/event/DqixEventScript.cs`, `docs/specs/event-script.md`) uses a different shape:
a u16 opcode, a u8 argument count and 2-bit type bits, from `Script.cpp`'s `InstructionPrefix`. It
reported 880,471 instructions.

This pass walked the three-word shape and got **646,542 instructions in 736 of 736 files, with
every opcode in 0x01 to 0x1E and every check passing**. A wrong stride on 646,542 instructions does
not produce a valid opcode set by chance. The event spec and reader should be re-checked against
this before any script viewer is built; I did not edit them because they belong to the parent.

## Battle actions

930 occurrences; the tag histogram is counted from the 115,107 records the battle-action reader
exported (`%TEMP%\a03-battleaction\battle-action-records.csv`), because this tool's own walk only
completes 914 files. **115,107 records, 21 tags named of 119 seen, 98 raw.**

| tag | name | count |
|---:|---|---:|
| 9 | skip_if | 11,277 |
| 10 | skip_target | 10,743 |
| 8 | wait_ms | 7,513 |
| 67 | wait_reaction_queue | 5,981 |
| 62 | reaction_submit | 5,915 |
| 61 | reaction_open | 5,915 |
| 93 | results_flags | 5,483 |
| 3 | play_motion | 2,267 |
| 21 | play_effect | 2,183 |
| 70 | play_sound | 2,108 |
| 11 | end | 1,319 |
| 116 | hit_stop | 1,305 |
| 1 | open_section_by_action | 1,241 |
| 2 | no_builder | 1,240 |
| 5 | lunge | 857 |
| 79 | formation | 759 |
| 16 | open_blow_sections | 627 |
| 7 | target_reaction_defaults | 335 |
| 77 | step_in | 261 |
| 30 | name_loaded_effect | 168 |

Each named tag has a check drawn from the published shape: for example `3` needs an integer who
and a motion string, `8` needs a wait of at most 60,000 ms, `9` needs an integer condition,
`116` needs a float and two integers, `16` takes no values. **67,634 records pass, 31 fail**:
tag 8 fails on 26 records (a wait above 60,000 ms or a stale short record), tag 1 on 3, tag 79 on 2.
Those 31 are kept and counted, not hidden.

Evidence: `DQIX/wiki` `Battle-Action-Scripts.md` (per-tag builder addresses in overlay 0 and
overlay 25, and the section rules) and `DQIX/dqix-decomp` `src/Resource/Script.cpp` for the record
framing. The names of the 98 raw tags are unknown; they stay numeric.

## What this does not do

- It does not name engine functions (the 200s, 300s, 400s, 500s, 700s); those are numbers inside
  `0x15`, not opcodes.
- It does not name the 98 raw battle tags, the event `0x12`, or any operand field.
- The battle tag check uses the values the battle-action reader exported; the 31 failures are
  reported as shape exceptions, not as proof that those names are wrong.
- No UI was viewed.
## Correction, later on 2026-12-11: the 31 failures are a shape, and the check now allows it

I looked at the 31 records themselves (`tests/readers/opcodes/Invoke-DqixBattleTagProbe.ps1`, output
`%TEMP%\a03-battletag\battle-tag-failures.csv`). They are not damaged: the values are small, in
order, and the same record shape appears twice in two files.

| Tag | Records | Shape found | Where |
|---|---:|---|---|
| 1 | 3 | 3, 4 and 5 integer values (`503 221 220 366 502`; `221 222 916`; `936 938 900 901`) | `actdef.nsarc!default.bact` |
| 8 | 26 | two integer values: the wait and a second word (`7` with `1500`, `1800` with `1`) | `enemy.gp2` monster scripts |
| 79 | 2 | three integer values (`2 15 1`), identical in both files | `actspl.nsarc!sp578.bact` and `!sp779.bact` |

The check is extended to the observed shape and keeps every bound that carried meaning:

- tag 1: up to five values, and every typed value must still be an integer;
- tag 8: up to two values, and the wait must still be at most 60,000 ms (the second word is not
  named because its meaning is not proved);
- tag 79: up to three values, and the formation mode must still be at most 6.

New counts on the retail ROM: **67,665 records, 67,665 pass, 0 fail.** The 31 records are no longer
counted as failures; they are the evidence for the widened shape. Nothing else was relaxed.
