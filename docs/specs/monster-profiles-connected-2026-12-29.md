# Connected monster profiles (USA YDQE, 2026-12-29)

Machine-readable output: [monster-profiles-2026-12-29.json](../../data/monster-profiles-2026-12-29.json).
The generator is [build-monster-profiles.mjs](../../research/monster-records-2026-12-29/build-monster-profiles.mjs);
the full-set real-ROM regression is [Test-DqixMonsterProfiles.ps1](../../tests/Test-DqixMonsterProfiles.ps1).
This is decoded research data, not committed ROM assets.

## Join results

| Join or evidence stage | Clean rows / denominator | Result |
|---|---:|---|
| Unique internal monster IDs | 438/438 | Every entity ID agrees with its profile's internal ID. |
| `mon_data` to `mon_btldata` battle row | 438/438 | Verified join by internal ID. |
| `mon_data` to `mon_moddata` fields | 438/438 | 18 gameplay fields per profile, each with state and source provenance. |
| Localized name row | 438/438 | The row is represented for all records; 437 have a nonempty English name. |
| Model-code field | 438/438 | Every profile carries the model code from `mon_data`. |
| Model package and model resource | 438/438 | Generator 1.4 resolves one verified `enemy.gp2` package and model resource for each record. |
| `mons_info2` animation row | 438/438 | USA nodes join uniquely by their internal-ID key. |
| Profiles with same-bestiary variant links | 185/438 | Other profiles have no semantic variant relationship. |
| Profiles with encounter rows | 260/438 | Direct USA `encfld.bin` rows join to `maplist9.bin`; 178 IDs have no `encfld` row. |

All core table/model joins close cleanly. The profile index records these exceptions rather than
inventing values:

- Nine rows have bestiary number zero: internal IDs **509, 510, 776, 777, 778, 779, 800, 801,
  900**. They remain valid internal records and retain their other joins.
- Internal ID **900** has no localized names in the semantic index. Its model code and other
  table joins remain present. The English, German, Spanish, French, and Italian tables each have
  437 nonempty localized values.
- The exact 178 IDs without a parsed `encfld` row are listed in
  `summary.joinExceptions.encounterRowsMissing` in the JSON. This is not evidence that those
  monsters never spawn: the evidence needed is a trace/census of alternate battle, placement,
  and script-spawn paths.
- No internal ID is missing from `mons_info2.nat`, and no encountered row failed its unique
  map-ID-to-area-code join in this USA run.

Each `fields` entry preserves the Generator 1.4 value, type, unit, state, and `Provenance`
(`SourceTable`, `Offset`, `InternalIdJoin`, and note). Additional profile sections for names,
battle row, model, variants, encounters, `mons_info2`, and animations also carry state and source.
Unknown encounter absences include an `evidenceNeeded` explanation.

## Encounter join

The source is USA `UNPACKED/data/data/prm/encfld.bin` plus `UNPACKED/data/data/map/maplist9.bin`.
The tagged-script reader preserves each instruction index and byte offset. Within `encfld.bin`,
the active `0x69` map and `0x68` zone context is carried forward to each `0x67` monster row; the
low 12 bits of that row's first integer argument are joined to the internal monster ID. A
matching `maplist9.bin` `0x67` row has 22 arguments, with map ID at argument 0 and area code at
argument 4. Every encounter row in this run resolves to exactly one area code.

The USA bytes prove the row values and offsets. The opcodes' map/zone/roamer meanings are
**Corroborated** by DQIX encounter documentation and their matching script structure; the
profile does not label that interpretation as direct decomp proof. The checked-in data contains
**1,044 encounter rows** covering **260 internal IDs** in **210 of 872 distinct area codes** in
`maplist9.bin`. Each row
stores both `byteState: Verified` and `interpretationState: Corroborated`. No encounter-area
claim is inferred from the companion's `areas` lists.

## Animation assignment

The original semantic index had 5,419 animation/config package-membership links labelled
inferred. The USA `mons_info2.nat` format is now decoded against decomp evidence:

- Header: u16 node count 438, u16 string-reference count 2,826, followed by the node array.
- Each 0x30-byte node has the internal-ID key at `+0x04`, number of animation names at `+0x0C`,
  and first animation-string index at `+0x2C`.
- String-reference offsets follow the node array; strings begin at byte offset `0x7E50` in the
  file for this USA resource. All node IDs are unique and join to all 438 monster profiles.
- In Overlay 14, the game loads the monster's `modelName.mon` member from `enemy.gp2`, extracts
  `.cchr` and `.cmot`, passes each to `LoadFromCCHROrCMOTArchive`, reads `mons_info2` by the same
  internal ID, and calls `MaybeSetRegularAnimation(info->animations_[0], 0)`. The exact names in
  each model-info row are matched to exact `.nsbca` member stems.

That proves **2,826/5,419** ID-to-animation-member links by exact name. The remaining **2,593**
links stay **Inferred**: the animation member exists in the model package, but its stem is absent
from that monster's `mons_info2` record. BCFG membership links without a matching model-info
clip name also remain inferred. The record proves the bestiary loader selects its first listed
clip; it does not prove that every listed clip is selected in every gameplay mode.

For Slime specifically, `mons_info2` row 0 lists `stand`, `run`, `attack0a`, `appear`, `damage`,
`death`, `attack1a`, `escape`, and `call`. Those nine NSBCA links are Verified. `sake.nsbca` and
the two BCFG members remain Inferred. See the [connected Slime profile](slime-profile-connected-2026-12-29.md).

## Reproduction

The test verifies the supplied ROM SHA against the prepared workspace, generates Generator 1.4
semantic output under `%TEMP%`, runs the research profile builder over that output and the
read-only USA workspace, then checks the full index and all state/provenance labels. It also
checks the encounter and animation totals above. It does not build the app or run the full gate.
