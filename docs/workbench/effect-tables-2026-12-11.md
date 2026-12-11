# Effect tables (BEFF): evidence pass, 2026-12-11

Run on the retail USA ROM, read-only. Tool: `tests/readers/effects/DqixEffectTables.cs`, driver
`tests/readers/effects/Invoke-DqixEffectTables.ps1`. Exit code 0. Outputs:
`%TEMP%\a03-effects\effect-tables.csv`, `effect-tables-summary.json`, `raw\` (102 members).

## Result

| | |
|---|---:|
| Census effect-table occurrences | 102 |
| Resolved from the ROM | 102 |
| Census SHA-256 matched | 102 |
| With a proved record layout | 0 |
| With a named reason instead | 102 |

Every member is a `.beff` in a `.chr` NARC under `data/data/effect/` or `data/data/bin/btarc.nsarc`.
Sizes run 416 to 580 B; 79 are 456 B; all are multiples of 4.

## What holds on all 102

- The first 32 bytes are byte-identical in every member: eight u32 values 36, 52, 100, 108, 132,
  136, 144, 156. Words 8 to 11 have three variants.
- From +0x20 the body contains 2,667 positions that hold the value 1, and every one is followed by
  a finite float (25 to 29 per file). That is a one-key value block, but no parameter is named.
- No count-plus-fixed-record framing fits: 4 of 102 satisfy a (header, record, count) triple and
  the triples conflict.

## Why nothing is proved

There is no public description of BEFF. `DQIX-3DS/docs/re/ASSET_FORMATS.md` has no BEFF section;
`dqix-decomp/src/Graphics/AtmosphericEffect.cpp` loads map `.mse` archives with `.cmed` and
`.bmed` members instead; `dqix-script-disasm` covers tagged scripts. The constant 32-byte prefix
cannot be a table of offsets because it does not change when the file size does. Any field name
now would be invented, so the layout stays unproved and every member keeps the same named reason:
no published layout, and the bytes do not select one.

## What Agent 01 gets

- The 102 members dumped byte-exactly, with their census paths and hashes, so its BEFF reader can
  be A/B tested member by member.
- Four concrete questions in `docs/specs/beff-effect-table.md`.
- The invariants a correct reader must not violate: the eight prefix words, the 2,667 one-key
  blocks with finite floats, and the 4-byte alignment of every length.

## Limits

- The preview is not claimed: no effect was rendered and the app's own preview was not run.
- Nothing here says what the effect does in game; only what the bytes are.
- I did not write a second BEFF decoder, per the assignment.
