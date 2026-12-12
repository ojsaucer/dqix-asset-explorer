# Rows with no stamp: which known layout fits

Reader: `tests/readers/coverage/Invoke-DqixNoShapeTests.ps1` (read-only). Four layouts are tried on
the bytes: count at zero (u32, or its low 12 bits) with in-range offsets, an offset table whose
first two entries increase and stay inside the row, the size-x8 wrapper, and a u16 table (many
distinct values, no offset structure). A row that fits none stays `unchecked`.

## texture-member rows with no stamp (3,655)

| fit | rows | meaning | state |
|---|---|---|---|
| **count at zero** | **2,519** | u32 count (2–4,096) and a table of records whose first two offsets land inside the row | **decoded** (`texture-member-table`) |
| u16 table | 461 | 64+ distinct u16 in the first 256 bytes, no offset structure | `not proved` |
| none | 670 | nothing fits | `unchecked` |
| offset table | 1 | increasing offsets; records not decoded | `not proved` |

So nearly seven rows in ten of the "no stamp" group **are** a counted table; the rest are a value
table or nothing. The count-at-zero proof is bounded: the first two offsets are checked, not every
record, and the basis says so.

## The small families, sampled 24 each

`Invoke-DqixFamilySamples.ps1 -Families unknown,data-table,effect-table,font,package,sprite`

| family | rows | sampled result | what it is |
|---|---|---|---|
| unknown | 557 | **printable text 23 / 24** | these are text-bearing rows with no family name; the family name is the defect, not the bytes |
| font | 25 | size-x8 wrapper 15, no fit 9 | mostly wrapped, payload not decoded |
| package | 123 | size-x8 wrapper 13, `GPC2`@0 10, none 1 | two shapes: wrapped payloads and plain GPC2 containers |
| data-table | 303 | no probe fits 24 / 24 | needs a per-file table reader |
| effect-table | 102 | no probe fits 24 / 24 | same |
| sprite | 1,526 (78 left) | no probe fits | the 78 remain with the loader (see below) |

None of these is promoted by the sample. `unknown` is the one worth acting on next: 557 rows that
carry printable text but no family name should be renamed by a reader, not guessed at.

## Hand to Agent 3: the 75 sprite rows over the loader's bound

`Invoke-DqixSpriteExponentList.ps1` walks the `.spr` payload of the 78 rows the loader refused.

| selector carried | rows | note |
|---|---|---|
| `wx = 15` | **60** | `hy` within the bound |
| `hy = 9` | **15** | `wx = 1` |
| walk did not start (`wx = -1`) | 3 | version or header not read; no selector claimed |

75 of the 78 refused rows are wrapped (5-byte size-x8 prefix), and the loader accepts the payload before
it rejects the exponent. The full list is `sprite-exponents.csv`; the loader code is untouched.

## Hand to Agent 1: the census SHA-256 on those wrapped rows

For the wrapped sprite rows the census SHA-256 matches **neither** the stored bytes **nor** the
payload at +5. One row:

| field | value |
|---|---|
| row | `data/data/ani/sg.gp2!sg13_fr.spr`, 782 bytes |
| census sha256 | `12146d4958de09b951434f7959cfceda00f48d51aa34297ee4770b8b6af266c8` |
| stored bytes sha256 | `f9ab1ec8111f6ec56eb4cc7c5c3b8701a062c5c9350616eac0d9d1163be7cf0f` |
| payload at +5 sha256 | `0d8777f36f8ac0fc1bb87775781c451f2a70ae36f3cb66d1e3dee658b845cb41` |

All 78 were checked: **0 match the stored bytes, 0 match the payload.** So the census identity for
those rows is not the bytes on disk. That breaks the rule that identity is the stored bytes, and two
rows with different stored bytes could compare equal. My own reports use the stored-byte SHA-256.
## The 673-row remainder, sampled (2026-12-12)

120 rows taken at random from `texture-member-no-shape`, read from the ROM at their census offsets.
640 of the 673 rows are `.bcfg`. Head bytes of the sample: `01 03 00 00 05 05 00 00 00 50 00 03`, and
`01 15 00 00` on the others: the same `01 xx 00 00` head as the scenario scripts. Sizes cluster at
160 B (42 of 120), then 176, 240, 272, 224 and 96 B. **No framing fits**, so the rows stay `unchecked`
and the family is renamed `bcfg-config`.

## The 436-row remainder, sampled (2026-12-12)

120 rows taken at random from `unnamed-bytes`. 70 are `.bin` under `evspt_lv5` with head
`84 00 00 00 81 00 00 10`, size 16 on most; 40 are `.svn-base` files with the text `K 13 / svn:mime-ty`;
1 is `.svn/entries`, printable text. The SVN rows are **not game resources** and are renamed
`svn-metadata`. The `.bin` rows stay `unnamed-bytes`: no framing is proved.