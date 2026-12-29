# Connected Slime profile (USA YDQE, 2026-12-29)

This is a one-monster evidence chain for Slime (`monster:0001`). The machine-readable record is
[slime-profile-2026-12-29.json](../../data/slime-profile-2026-12-29.json). Claims are labelled
**Verified**, **Corroborated**, **Candidate**, or **Unknown**. Animation assignment uses the
additional explicit label **Inferred** because package membership does not prove runtime use.

## Identity chain — Verified

The English `mon_data` row 0 at file offset `0x4` carries internal id 1 at `+0x08`, bestiary
number 1 at `+0x10`, and model code `z000a` via the string-pool offset at `+0x04`. The English
name is `slime`; the other ROM language members give German `Schleim`, Spanish `limo`, French
`gluant`, and Italian `Slime`. Each language's `mon_data` and `mon_list` row 0 agrees on internal
id 1 and model code `z000a`.

The same internal id reaches battle table row 0 (`mon_btldata.nat` file offset `0x4`; 132 bytes).
The low 15 bits of that record's `+0x00` value are 1. `mon_moddata.nat` row 0 (`0x4`; 64 bytes)
also starts with id 1. This is the row chain `mon_data +0x08 = low15(mon_btldata +0x00) =
mon_moddata +0x00 = 1`, and it is the same join represented by semantic entity `monster:0001`.

## Stats and drops

| Field | Value | State | USA source |
|---|---:|---|---|
| Max HP | 8 | **Verified** | `mon_btldata +0x5C`, mirrored by `mon_moddata +0x02` |
| Max MP | 2 | **Verified** | `mon_btldata +0x5E`, mirrored by `mon_moddata +0x04` |
| Attack | 10 | **Verified** | `mon_btldata +0x60`, mirrored by `mon_moddata +0x08` |
| Defence | 7 | **Verified** | `mon_btldata +0x62`, mirrored by `mon_moddata +0x0A` |
| Agility | 7 | **Verified** | `mon_btldata +0x64`, mirrored by `mon_moddata +0x06` |
| Experience | 2 | **Verified** | `mon_btldata +0x08`, mirrored by `mon_moddata +0x28` |
| Gold | 4 | **Verified** | `mon_btldata +0x0C`, mirrored by `mon_moddata +0x2C` |
| Extra actions | 0 | **Corroborated** | `mon_btldata +0x10` bits 8–10; `mon_moddata +0x0C` bits 9–11 |
| Element resistance bytes | 125, 125, 125, 125, 125, 125, 125 | **Corroborated** | `mon_moddata +0x10..+0x16`; exact copy from `mon_btldata +0x6C..+0x72`, agrees with Companion |
| Plain Attack resistance | 100 | **Corroborated** | `mon_moddata +0x17`; slot 8 interpretation from the DQIX wiki |
| Ailment resistance bytes | 100, 100, 100, 100, 100, 0, 100, 100, 100, 100, 100, 100, 100, 100 | **Corroborated** | `mon_moddata +0x18..+0x25`; exact battle-table copy, agrees with Companion |
| Common drop | item 22000, step 1 = **1/8** | **Verified** | `mon_btldata +0x04` item / `+0x02` step |
| Rare drop | item 22087, step 2 = **1/16** | **Verified** | `mon_btldata +0x06` item / `+0x03` step |
| Action numbers | 1, 225, 1, 1, 225, 1 | **Corroborated** | `mon_btldata +0x18..+0x23`; exact copy at `mon_moddata +0x32..+0x3D` |

Resistance storage is byte values in hundredths; the UI may show each value divided by 100 as a
percentage. Action values remain numeric IDs; this profile does not attach unproved action names.
The drop chance mapping used here is the verified battle-table step convention (step 1 = 1/8,
step 2 = 1/16; step 7 = Never).

## Model and animation links

**Verified:** `mon_data` code `z000a` resolves to package `enemy.gp2!z000a.mon` (`fat:6451!165`)
and its BMD model `z000a.cchr!z000a.nsbmd` (`fat:6451!165!1!5`). Generator 1.4 records the
package and model member as verified resources.

The same USA package contains these 12 members. Package membership is **Verified**. The USA
`mons_info2.nat` row for internal id 1 names nine exact clips, and Overlay 14's bestiary loader
loads the CCHR/CMOT archives then calls `MaybeSetRegularAnimation(info->animations_[0], 0)`.
Therefore the nine exact name matches are **Verified** model-to-clip links. `sake.nsbca` and the
two BCFG members are still **Inferred** because the Slime `mons_info2` row does not name them.

| Package member | Resource ID | Membership | Model assignment |
|---|---|---|---|
| `cchr/appear.nsbca` | `fat:6451!165!1!0` | **Verified** | **Verified** |
| `cchr/attack0a.nsbca` | `fat:6451!165!1!1` | **Verified** | **Verified** |
| `cchr/run.nsbca` | `fat:6451!165!1!2` | **Verified** | **Verified** |
| `cchr/stand.nsbca` | `fat:6451!165!1!3` | **Verified** | **Verified** |
| `cchr/z000a.bcfg` | `fat:6451!165!1!4` | **Verified** | **Inferred** |
| `cmot/attack1a.nsbca` | `fat:6451!165!2!0` | **Verified** | **Verified** |
| `cmot/call.nsbca` | `fat:6451!165!2!1` | **Verified** | **Verified** |
| `cmot/damage.nsbca` | `fat:6451!165!2!2` | **Verified** | **Verified** |
| `cmot/death.nsbca` | `fat:6451!165!2!3` | **Verified** | **Verified** |
| `cmot/escape.nsbca` | `fat:6451!165!2!4` | **Verified** | **Verified** |
| `cmot/sake.nsbca` | `fat:6451!165!2!5` | **Verified** | **Inferred** |
| `cmot/z000a.bcfg` | `fat:6451!165!2!6` | **Verified** | **Inferred** |

The nine `mons_info2` names are `stand`, `run`, `attack0a`, `appear`, `damage`, `death`,
`attack1a`, `escape`, and `call`. The same table's first entry is directly passed to
`MaybeSetRegularAnimation` in the bestiary model loader. The config files are present in the
container, but their filenames do not appear in this model's animation-name list.

**Corroborated:** USA resources also include `enemy.gp2!z000a_f.mon` and model
`z000a_f.cchr!z000a_f.nsbmd`. The EU-derived wiki describes the `_f` package pattern as field
motions; Slime has USA field-encounter rows below. This supports, but does not independently
trace, the game's use of the field package for Slime.

## Map appearances

**Verified bytes; Corroborated interpretation:** the USA `encfld.bin` tagged script contains
three roamer rows whose low 12-bit monster number is 1. The current map and zone context is shown
below. Matching map IDs in USA `maplist9.bin` resolve to area codes. The opcode meanings are
consistent with the in-repo reader and EU-derived DQIX wiki documentation; the raw offsets and
values are directly from USA files.

| Area | Map ID | Zone | `encfld.bin` instruction / offset |
|---|---:|---:|---|
| F01 | 20001 | 12 | 5 / `0x4C` |
| F01 | 20001 | 14 | 11 / `0x8C` |
| F43 | 20043 | 280 | 1731 / `0x5504` |

That is **2 area codes** and **3 encounter rows**. `maplist9.bin` map-ID rows are instruction 14
at `0x360` (20001 → F01) and instruction 15 at `0x3C4` (20043 → F43). Other area keys reported
by the Companion are not treated as verified USA appearances. **Unknown:** whether other
placement or script spawn paths instantiate Slime; establishing that needs a complete runtime
trace or a validated census of those spawn paths.

## Relationships

The drops join to verified item entities `item:22000` (English name `medicinal herb`, item-name
row 944 at `0x3B04`) and `item:22087` (`slimedrop`, row 1014 at `0x3F64`). These are IDs/names
from the item-name table; no extra item behavior is inferred here.

Generator 1.4 entity `monster:0001` has verified same-bestiary variant links to
`monster:0266`, `monster:0267`, `monster:0290`, and `monster:0291`. The IDs 266/267 share
bestiary number 1 with a different model code (`z000d`); 290/291 share bestiary number 1 and
model code `z000a`. The grouping is **Verified** by `mon_data` identity and index links; the
specific runtime role of each variant is **Unknown** based on grouping alone.

## Test and limits

[Test-DqixSlimeProfile.ps1](../../tests/Test-DqixSlimeProfile.ps1) verifies the ROM hash against
the prepared workspace, checks the direct table values and record chain, builds the semantic
index into `%TEMP%`, and parses the USA encounter/map scripts. The full-set
[Test-DqixMonsterProfiles.ps1](../../tests/Test-DqixMonsterProfiles.ps1) additionally regenerates
the connected profile index and checks the nine Verified and three Inferred Slime animation links.

Still **Unknown**: dispatch of Slime clips beyond the bestiary loader's first named clip, and all
possible Slime appearances outside the encounter rows parsed here. Evidence that would settle
these is the game-state-to-clip selector trace and a complete map/placement/spawn traversal of
every source that can instantiate monster ID 1.
