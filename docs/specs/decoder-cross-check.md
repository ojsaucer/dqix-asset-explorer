# Decoder cross-check: what each reader reads, and where two readers disagree

Readers: `tests/readers/coverage/Invoke-DqixDecoderCrossCheck.ps1` joins the measured outputs and
writes `disagreements.csv`, `census-reads-chain-refuses.csv` and `animation-families.csv`.
Measured on the USA release, ROM SHA-256 `a5bbe96f…59b32`, 2026-12-12.

A disagreement is never settled by a vote. Each rule below carries the byte fact that decides it.

## 1. Reader inventory

| reader | family | rows it sees | rows it reads | rows it refuses | state |
|---|---|---|---|---|---|
| `DqixRomCensus` (master) | all occurrences | 70,211 | 36,086 (29,307 `ok`, 6,779 `wrapped`) | 1,141 | **unchecked: 32,984** |
| `Invoke-DqixRefusalStudy` | the 1,141 refused rows | 1,141 | 487 | 640 described, 14 unexplained | run |
| `Invoke-DqixPacMeasure` | every `.pac` occurrence | 501 | 123 physical (541 records) | 378 (375 members, 3 physical) | run |
| `Invoke-DqixGpcMethod3` | `iteminfo_en.gp2` | 5 `.nat` members | 5 | 0 (12/12 checks) | run |
| `Invoke-DqixLooseFamilyProbe` | 7 loose families | 7 | 7 | 0 | run |
| `Invoke-DqixMonsterAnimationSweep` (`v1/02-catalog`) | models and clips | — | — | — | **not run** |
| `Test-DqixAnimatedExport`, `Test-DqixAnimationSamplingAcceptance` | GIF export and sampling | — | — | — | **not run** |

The animation sweep is not run because it is not a ROM reader. It needs a built desktop app, a
validation snapshot with its SHA-256, a checkpoint and a writable workspace, and it launches a
worker per model. It reports `ModelsPassed` / `ModelsReview` / `ModelsFailed` and
`ClipsIndexed` / `ClipsParsed` / `ClipsSampled` / `ClipsRendered`, with the note "unparsed clips
remain untested". **So no animation row is claimed from it here.** What can be counted without the
app is the population it walks:

| extension | occurrences | refused by the census | read by the census |
|---|---|---|---|
| `.nsbca` | 10,301 | 10 | 10,291 |
| `.nsbta` | 1,678 | 467 | 1,211 |
| `.nsbma` | 2,299 | 1 | 2,298 |
| `.nsbmd` | 8,782 | 0 | 8,782 |

## 2. Disagreements

### D1 — 478 rows: the census refuses valid LZ10

The census refuses 478 rows because the declared decoded size "does not exceed the packed length".
It compares the declared size with the **file** length. The honest comparison is with the
**payload** length, `file size - 4`. All 478 decode, and 467 of them are `.nsbta` (the rest: 10
`.nsbca`, 1 `.nsbma`).

**Census is wrong; the LZ10 rule is right.** Evidence: `B01M05.amdj!B01M05N1.nsbta`, 420 bytes,
header `10 a4 01 00` = 420, payload 416, decoded output starts `42 54 41 30` (`BTA0`).

### D2 — 2 rows: the census refuses, the chain rule passes, neither is proved

`data/data/ani/bg_qm.pac` and `data/data/ani/bg_lv5.pac` pass the PAC chain field checks (header
size 80, stride, terminator) and give 3 records each. But the first record's name field starts with
non-text bytes: `bg_qm.pac` begins `71 74 82 8c 5f 30 31 2e 62 6e 63 67 00`, that is garbage then
`_01.bncg`.

**Neither side is proved.** The census is right that there is no `NARC` or GPC magic. The chain is
right that the field layout fits. The meaning is unproved, so both files stay `not decoded` in the
capability matrix, with this note. This changes the earlier claim that these two "open".

### D3 — 33 rows: the chain rule refuses what is a NARC

The census does not refuse 33 `.pac` rows; the chain rule does. All 33 are **NARC archives**:

| rows | where the `NARC` magic sits | examples |
|---|---|---|
| 3 physical | offset 0 | `inevent.pac`, `flditem.pac`, `param.pac` |
| 30 members | offset 5 | `bgii20.gp2!bgii20_de.pac`, `bgii20_es`, `bgii20_fr`, `bgii20_en`, `bgii20_it`, `bgii21_it` … |

`flditem.pac` first bytes: `4e 41 52 43 fe ff 00 01 68 c6 00 00 10 00 03 00 42 54 41 46`
(`NARC`, size 50,792, then `BTAF`). `bgii20_de.pac` first bytes:
`e1 04 02 00 00 4e 41 52 43 …` (5-byte prefix, then `NARC`).

**The chain rule is wrong; the census is right to leave them open.** The census's row says only
`structure=ok` with no detail, so it does not prove a decode; but it does not refuse a NARC either.

## 3. What the `.pac` extension really covers

The extension is used for three different byte shapes. This is the answer to "is the pattern one
thing or three": **three**, and only the first is a PAC.

| shape | physical files | members | evidence |
|---|---|---|---|
| PAC named-record chain | 123 (+2 unproved, D2) | 0 | header size 80 at +64, stride, terminator |
| NARC archive | 3 | 30 | `NARC` + `BTAF`, at offset 0 or 5 |
| bit-length pattern (file size × 8 in the top bits) | 0 | 345 | first `u32 >> 3` equals the file size |

375 members = 345 + 30, which is why the refusal study's 345 `.pac` rows and the chain's 375
refusals differ by exactly 30.

**The 30 are not a separate structure.** Measured 30/30 (`Invoke-DqixBitLengthWrapperCheck.ps1`):
first `u32 >> 3` equals the file size, the low three bits are `0x1`, byte 4 is zero, and `NARC`
starts at offset 5. That is the **same bit-length wrapper** the 345 name payloads carry, with a
NARC as its payload. One wrapper, two payload kinds. The wrapper's meaning stays unproved, so those
30 rows are `not proved` in the capability matrix, not `no`.

## 4. What this changes in other documents

- `docs/specs/refusals.md`: the 2 `.pac` "PAC chain" rows are **unproved**, not decoded. The 3
  physical PAC refusals are NARCs, not an unknown format.
- `docs/specs/pac-named-entry-chain.md`: "123 open" becomes "121 proved + 2 that pass the field
  checks with a non-text name". `param.pac` is a NARC and its members are the bit-length pattern.
