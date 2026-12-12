# Capability matrix: one row per resource

Reader: `tests/readers/coverage/Invoke-DqixCapabilityMatrix.ps1` (read-only).
Output: `capability-matrix.csv` (**70,211 rows**, one per resource occurrence),
`capability-by-family.csv`, `capability-totals.json`.
Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`.

## Fields

The eight directive fields, plus two honesty columns:

| field | values | how it is filled |
|---|---|---|
| `discovered` | yes | the row is in the census, so it exists in the ROM |
| `identified` | yes, no | `no` only for `family = unknown` |
| `structurally_decoded` | yes, no, not proved, unchecked | see the rule below |
| `previewable` | not tested, no | **not tested** for every family with a viewer surface; **no** for bytecode, tables and wrappers. I checked no image, so nothing is claimed |
| `original_byte_exportable` | yes | R6 proved all 7,516 stored files are on disk by path; the census gives each member's offset and size |
| `standard_format_exportable` | yes, no, not tested | yes only with a measured run (`docs/specs/export-fidelity.md`) |
| `fidelity_limits` | text | what the export loses, per family |
| `refusal_reason` | text | census reason, plus the measured class |
| `decode_basis` | measured here, census rule, field checks only, – | who proved it: this agent, or the census rule |
| `claim_basis` / `evidence` | text | the run and the count behind a `yes` |

The `structurally_decoded` rule:

- census `ok` or `wrapped` → **yes**, basis *census rule*
- census `unchecked` → **unchecked**
- census `refused` and the row is one of the 478 valid LZ10 → **yes**, basis *measured here*
- census `refused` and one of the 3 `.dat` PAC chains → **yes**, basis *measured here*
- census `refused` and one of the 2 PAC-shaped `.pac` → **not proved** (field checks pass, the name is not text)
- census `refused` and bit-length pattern, plain table, GPC magic, unexplained → **no**
- census reads it and the chain refuses it (30 `.gp2` members with `NARC` at offset 5) → **not proved**
- the 3 physical `.pac` with `NARC` at offset 0 → **yes**, basis *census rule* (the census reads them as a NARC)

## Totals

| field | count |
|---|---|
| rows | 70,211 |
| `identified` = yes | 69,654 |
| `structurally_decoded` = yes | 36,416 |
| `structurally_decoded` = not proved | **32** (2 PAC-shaped `.pac` + 30 NARC-at-offset-5 members) |
| `structurally_decoded` = no | 658 |
| `structurally_decoded` = unchecked | 33,105 |
| `standard_format_exportable` = yes | 25,804 |
| `standard_format_exportable` = not tested | 30,024 |
| `standard_format_exportable` = no | 14,383 |
| families | 24 |

## By family

| family | rows | decoded yes | not proved | no | unchecked | std format |
|---|---|---|---|---|---|---|
| text | 24,009 | 0 | 0 | 0 | 24,009 | yes (177 files) |
| animation | 14,846 | 14,846 | 0 | 0 | 0 | not tested (Agent 4) |
| model | 8,787 | 8,787 | 0 | 0 | 0 | not tested (Agent 3) |
| package | 8,089 | 7,587 | 32 | 349 | 121 | no |
| texture-member | 4,865 | 0 | 0 | 0 | 4,865 | not tested |
| script | 1,724 | 1,416 | 0 | 308 | 0 | no |
| sprite | 1,526 | 0 | 0 | 0 | 1,526 | not tested |
| texture | 1,492 | 1,492 | 0 | 0 | 0 | yes (1 checked) |
| collision | 1,178 | 1,178 | 0 | 0 | 0 | no |
| battle-action | 930 | 0 | 0 | 0 | 930 | no |
| event-script | 736 | 736 | 0 | 0 | 0 | no |
| map | 664 | 0 | 0 | 0 | 664 | no |
| unknown | 557 | 0 | 0 | 0 | 557 | no |
| data-table | 303 | 0 | 0 | 0 | 303 | yes (5,050 records) |
| minimap | 268 | 268 | 0 | 0 | 0 | no |
| effect-table | 102 | 0 | 0 | 0 | 102 | no |
| screen-layer | 38 | 38 | 0 | 0 | 0 | no |
| cell | 33 | 33 | 0 | 0 | 0 | no |
| font | 25 | 0 | 0 | 0 | 25 | no |
| cell-animation | 23 | 23 | 0 | 0 | 0 | no |
| movie | 6 | 6 | 0 | 0 | 0 | no |
| sound-defines | 4 | 3 | 0 | 1 | 0 | no |
| minimap-manifest | 3 | 0 | 0 | 0 | 3 | no |
| audio | 3 | 3 | 0 | 0 | 0 | no |

## Families whose claim rests on fewer than three measured examples

**20 of 24 families.** The only families with three or more measured examples are `text` (177),
`data-table` (5,050), `animation` (478 decoded LZ10 rows) and `package` (121 PAC chains).

The 20 thin families are: `model`, `texture-member`, `script`, `sprite`, `texture` (1 example),
`collision`, `battle-action`, `event-script`, `map`, `unknown`, `minimap`, `effect-table`,
`screen-layer`, `cell`, `font`, `cell-animation`, `movie`, `sound-defines`, `minimap-manifest`,
`audio`.

For these, the row states the census rule's result and nothing more. A family claim is not
extended from one case: `texture` says **yes** on the strength of one checked PNG, and the spec
says so instead of implying a family-wide proof.

## What this matrix does not say

- It does not say a decoded family is *understood*. `package` rows are decoded as containers; the
  meaning of their payloads is in `docs/specs/refusals.md`.
- It does not say a preview exists. `previewable` is **not tested** wherever a viewer surface
  exists, because I did not look at one image.
- It does not add the populations together. 70,211 is occurrences; physical files are 7,516.
