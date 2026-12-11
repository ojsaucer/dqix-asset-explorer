# `.bmbl` placement shapes: `0x73` and its `0x74` body

`0x73` heads a placement record and the next `0x74` is its body (`script-opcodes.md` §6: 2,301 of
2,301 are adjacent, and the counts are equal in 381 of 381 scripts). This spec counts the body shapes
and proves the type of each slot. **No field is named here unless its bytes show it.**

Measured 2026-12-11 with `tests\v1-01\Measure-DqixPlacementShapes.ps1` over all 667 `.bmbl` members of
the 681 `map\*.ambl` archives.

## 1. Measured member

| Measure | Value |
| --- | --- |
| member | `C01\C01M0000.bmbl` |
| decoded size | 2,464 bytes |
| SHA-256 (decoded) | `e462f5e1c40c394e56d772a8851c250364523557bf2476eeac4acc9c88d16dfa` |
| instructions | 42 |
| `0x73` / `0x74` records | 11 |

## 2. Records by argument count

Every `0x74` in the corpus falls into one of these shapes. There is a gap: no record has 2, 11, 12, 13,
16, 17, 18, 19 or 20 arguments.

| Arguments | Records | Arguments | Records |
| ---: | ---: | ---: | ---: |
| 0 | 360 | 10 | 204 |
| 1 | **812** | 14 | 2 |
| 3 | 113 | 15 | 58 |
| 4 | 45 | 21 | 2 |
| 5 | 3 | 22 | 5 |
| 6 | 22 | 23 | 18 |
| 7 | 239 | 24 | **415** |
| 8 | 2 | | |
| 9 | 1 | | |

Total: **2,301**. The largest shape is 1 argument (812, 35.3%); the largest rich shape is 24 (415).

## 3. Argument types, and how each is proved

The type is not a reading. Each instruction stores two tag bits per argument at offset +3 (four tags per
byte), and the reader accepts only three values:

| Tag | Type | Proof |
| --- | --- | --- |
| 0 | string offset into the pool (`-1` empty) | the reader resolves the offset and reads a NUL-terminated Shift-JIS string |
| 1 | 32-bit integer | the reader reads `ToInt32` |
| 2 | 32-bit float | the reader reads `ToSingle` |
| 3 | none | refused by the reader; no argument in this corpus has it |

So "flag" and "byte block" are **not** types in this format. An argument is 4 bytes with one tag. A
small integer may act as a flag, but that is not proved and is not named here.

Every shape has one fixed signature except five of them:

| Arguments | Records | Signature(s), one letter per slot |
| ---: | ---: | --- |
| 0 | 360 | *(no arguments)* |
| 1 | 812 | `i` |
| 3 | 113 | `iii` |
| 4 | 45 | `iiii` |
| 5 | 3 | `iiiii` ×2, `iiiff` ×1 |
| 6 | 22 | `iiiiii` ×21, `iiifff` ×1 |
| 7 | 239 | `iiiiiif` |
| 8 | 2 | `iiifffff` |
| 9 | 1 | `iiiffffff` |
| 10 | 204 | `ifffffffff` |
| 14 | 2 | `iiifffffffffff` |
| 15 | 58 | `iiiffffffffffff` |
| 21 | 2 | `iiiisiiffffifffffffff` |
| 22 | 5 | `iiiisiiffffifffffffffi` |
| 23 | 18 | `iiiisiiffffiffffffffffi` ×11, `iiiisiiffffifffffffffii` ×7 |
| 24 | 415 | `iiiisiiffffifffffffffiif` |

(`i` integer, `f` float, `s` string.)

## 4. The most common shape: one argument (812 records)

| Measure | Value |
| --- | --- |
| records | 812 (35.3% of 2,301) |
| distinct values | 94 |
| values that repeat | 19 |
| top values | `0` ×600, `1` ×47, `2` ×15, `3` ×11, `4` ×9, `5` ×8, `6`–`11` ×5 |
| first value is a `0x6c` resource key of the same map | **702 of 812** (86.5%) |
| first value equals the `0x73` id | 254 |
| first value equals the 0-based placement index | 129 |
| records with a string | 0 |
| distinct whole records | 94 |

The body is a single integer. In 86.5% of the records that integer is a resource key declared by a
`0x6c` in the same map's `.bmdj`, so this shape is **a resource reference with no transform**. It cannot
match an archive name, a sprite name or a coordinate, because it has no string and no float.

The 110 records that are not a key are the tail in §6. The value `0` alone accounts for 600 of the 812,
so this shape is mostly "resource key 0".

## 5. The 24-argument shape (415 records)

This is the rich body: 24 slots, 415 records, 399 of them distinct.

| Slot | Type | Distinct | Most common values |
| ---: | --- | ---: | --- |
| 0 | integer | 1 | `0` ×415 |
| 1 | integer | 38 | `2` ×51, `4` ×35, `3` ×30 |
| 2 | integer | 11 | `10` ×223, `8` ×156, `40` ×10 |
| 3 | integer | 5 | `0` ×144, `1` ×120, `2` ×102 |
| 4 | **string** | 190 | `S07M01` ×22, `X05M05` ×17, `X01M05` ×17 |
| 5 | integer | 4 | `-1` ×289, `0` ×122 |
| 6 | integer | 26 | `-1` ×275, `0` ×101 |
| 7–10 | float | 173 / 60 / 205 / 31 | `0` and values such as `-6.47`, `-13.32`, `-3.142`, `3.142` |
| 11 | integer | 3 | `0` ×223, `-1` ×184 |
| 12–20 | float | 118 / 39 / 136 / 118 / 39 / 138 / 116 / 39 / 137 | `0`, `0.03`, `0.15`, `0.1`, `-13.32` |
| 21 | integer | 2 | `0` ×414 |
| 22 | integer | 1 | `0` ×415 |
| 23 | float | 5 | `0` ×400, `-2` ×6, `-1.8` ×5 |

Proved from the bytes:

- **Slot 4 is a map archive base name in 415 of 415 records** (190 distinct names; every one is a
  `map\*.ambl` base name). This is the same result the earlier probe found for the string argument.
- **Slots 0 and 22 are always `0`.** `0` is a `0x6c` key in every map that carries the shape, so slot
  0 passes the key test in 415 of 415, but it is **not selective**: slot 0 does not select a resource in
  this shape.
- Slots 7–10 and 12–20 are floats; slot 11, 21 and 22 are integers.

Not proved, and not named: what slots 1–3, 5–6, 11 and 21 mean. The value `10` in slot 2 and the values
`1, 1, 1` in `0x73` are not linked by any test yet. The floats are not called a position or a rotation
here; only `0x73`'s three floats were read as a position.

### 5.1 The 16 repeated bodies

415 records have 399 distinct whole bodies: 16 repeat groups of two. In every one of the 16 groups all
24 slots are equal, **and** the paired `0x73` is equal in all nine arguments. The two copies are in two
different map archives:

| Body and `0x73` appear in | Groups |
| --- | ---: |
| `S07M0000.bmbl` in `S07.ambl` and in `S07M07.ambl` | 14 |
| `X05M0700.bmbl` in `X05M07.ambl` and `X05M1300.bmbl` in `X05M13.ambl` | 2 |

No repeat is inside one archive. So the repeat is a **data fact, not a decode error**: two map archives
hold the same placement, with the same id, position, scale and body. Why the pair exists is not proved.

A second grouping by slot 0 alone does not separate records: all 415 have slot 0 = `0`, and slot 22 is
also constant `0`. Every other slot (1–21 and 23) varies.

## 6. The 7.5% tail: bodies with no resource key

146 of the 1,941 records that carry an argument (7.5%) have a first value that is **not** a `0x6c` key
of the same map.

| Measure | Value |
| --- | --- |
| records | **146** |
| by shape | 1 arg ×110, 10 ×18, 15 ×12, 4 ×4, 23 ×2 |
| first value type | integer in **146 of 146** |
| first value equals the `0x73` id immediately before it | 16 |
| first value equals the 0-based placement index | **0** |
| top first values | `4` ×16, `7` ×8, `9` ×7, `8` ×6, `10` ×5 |

The largest group is the 110 one-argument records. They are the same shape as §4 but their value is not
in the map's `0x6c` key set. So the provable name for this group is **"a resource reference with no
match in the companion `.bmdj`"**, not a resource key.

### 6.1 The joins that were tested

`Probe-DqixPlacementNonKey.ps1` tests every one of the 146 first values against each candidate set:

| Test on the first value | Hits | The test does not hold because |
| --- | ---: | --- |
| a `0x6d` first argument in the same map | 15 | `0x6d` is the **placement count**: its one integer equals the `0x6f` row count in the same `.bmdj` in **751 of 751** rows. It is one value per `.bmdj`, 44 values corpus-wide, so it is a count, not a key list. The 15 hits are the same small numbers. |
| any integer argument of a `0x6d` | 15 | the same set. |
| a `0x6f` first argument in the same map | 9 | `0x6f` keys are `0..(count-1)`, so a small value matches by position, not by identity. |
| a `0x6f` second argument in the same map | 0 | — |
| a `0x73` id anywhere in the same script | 17 | 16 of the 17 are the `0x73` immediately before; one other id matches. There is no chain. |
| a `0x73` id anywhere in the same map | 17 | the same 17; no further id matches. |
| the 0-based placement index | 0 | — |
| in `0..(0x6f count - 1)` | 8 | a range effect, not a key equality. |
| a `0x6c` key of any map in the corpus | 100 | the values are small (`2`–`11`), and each is a key in 113–515 of the 667 maps. The test is not selective. |

**No test holds.** The 146 values are not `0x6d` keys, not `0x6f` keys, not the `0x73` id chain, not the
index, and not a selective resource key. They stay **unexplained**; they are not named.

Example values in one script: `C01\C01M1200.bmbl` carries `107`, `108`, `109`, `115`, `116`; these are
far above the resource key range of that map, and no test explains them. This is where evidence ends. A
name here would be a guess.

## 7. Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Measure-DqixPlacementShapes.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Probe-DqixPlacementPair.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\v1-01\Probe-DqixPlacementNonKey.ps1
```

Expected: `measured member: C01/C01M0000.bmbl, 2464 bytes, SHA-256
e462f5e1c40c394e56d772a8851c250364523557bf2476eeac4acc9c88d16dfa`; `0x74 records: 2301`; `1 args: 812
records`; `24 args: 415 records`; `first value is a 0x6c key of the same map: 702 of 812`; `a string is
a map archive name: 415 of 415`; `records with an argument whose first value is not a 0x6c key: 146`;
`a 0x6d first argument in the same map: 15 of 146`; `the 0x73 id immediately before it: 16 of 146`;
`the 0-based placement index: 0 of 146`; `0x6d first value equals the count of 0x6f rows in the same
.bmdj: 751 of 751 0x6d rows`; `repeat groups whose paired 0x73 is also identical: 16 of 16`.

## 8. Unproved

- The meaning of every slot except: `0x73`'s id/three floats/scale, the `0x74` resource key, and the
  `0x74` map name.
- Why slot 2 holds `10` or `8`, and what slots 1, 3, 5, 6, 11, 21 select.
- The unit, order and meaning of the floats in slots 7–20 and 23.
- The 146 non-key first values are closed, not named: every join in §6.1 fails (`0x6d` 15 of 146,
  `0x6f` 9, the `0x73` id 17 with 16 adjacent, index 0, cross-map key 100 but not selective).
- Whether the 5-variant shapes (5, 6, 21, 22, 23 arguments) are one record kind with optional slots or
  different kinds that share a count.

## For the port

Read a `0x74` by its argument count; do not assume a fixed length. Use only these facts:

- slot 0 is the resource key in the 1-arg shape (702 of 812, 86.5%); in the 24-arg shape slot 0 is
  always `0`, so do not use it as a key selector there;
- slot 4 of the 24-arg shape is another map archive base name;
- slots typed `f` are floats and slots typed `i` are integers.

Show a record you cannot read as "unread body", never as a guessed field. Do not draw a network view:
a placement body is map data.

## What a viewer needs

For each `0x73`, one dot at its position, and from the paired `0x74`: the resource key, and for the
24-arg body the map name at slot 4 as a link. Nothing else can be labelled today.
