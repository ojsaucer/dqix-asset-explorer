# DQIX decomp research for asset-coverage blockers

Sources reviewed: public `ZevyaDev/dqix-decomp`, branches `main`,
`decomp-matching`, `badges`, `badges-matching`, and `naming-pass`, plus the
repository's pinned `dqix-decomp-leads.json`. Public branch names are evidence
of source availability, not proof that a relationship applies to a particular
asset.

## Findings relevant to G2/G3/G4

### Model and texture linkage — useful lead

`src/Graphics/Model3D.cpp` shows that runtime model loading dispatches on the
native NSB signature, not merely the filename extension. For `NSBMD`, the model
can link a TEX0 resource; `ApplyTexturesFromModel` and `NSBXX_LinkTEX0ToMDL0`
provide a concrete path for external texture attachment. The local pinned leads
record that this link is by fixed-width runtime names. This supports inspecting
raw names, hashes, and TEX0/MDL0 membership; it does **not** prove that two
arbitrary archive members belong together.

### Animation linkage — useful lead

The decomp source exposes animation attachment through model render context:
skeletal/material/visibility tracks are added by `Model3D::AddAnimation`.
The pinned local leads identify separate initializers for MAM/MAT/MPT (material
name links) and JAC (bone-matrix index links). The local zone-resource lead also
records a flag-to-slot table: BCA, BMA, BTA, BTP, and BCFG occupy distinct
animation slots. This gives Worker C/D a concrete evidence checklist: compare
raw names, bone counts/order, slot flags, and source hashes before accepting a
clip.

### GP2 and resource identity — useful lead

The pinned leads identify a matched `ExtractFileFromGP2` helper and emphasize
retaining member paths, numeric indices, offsets, lengths, and decoded hashes.
That is directly useful for a reproducible player fixture. Filename similarity
alone remains insufficient.

### “Empty” models — narrowed hypothesis, not proof

`Model3D::ProcessRawFile` can leave its internal model pointer null when the
container has no usable first model/name-list offset, while the outer resource
may still contain texture or animation data. The source also supports standalone
animation signatures and external TEX0 attachment. Therefore “empty” rows can
include a container with no model geometry, a model whose name-list/model offset
is unusable, or a resource intended to be attached at runtime. These are
diagnostic hypotheses only; each row needs native bytes and parser diagnostics.

### Audio — no sufficient native playback proof found

The reviewed branch/file set is primarily graphics, filesystem, and decomp
infrastructure. It does not by itself establish a safe SDAT sequence-to-bank-
to-sample playback implementation. Continue with metadata-only native audio
unless an explicit sound implementation, format specification, and approved
runtime decoder are found.

## Recommended research tools

### Required for G2/G3

1. **Pinned ROM and checkpoint identity tools** — existing hash/checkpoint tools
   in this repository, plus a read-only evidence manifest writer.
2. **GP2/GPC/NARC extractor with raw member metadata** — preserve archive/member
   identity, offsets, compression wrapper, decoded hash, and bytes.
3. **NSBXX structural inspector** — report BMD/BTX signatures, MDL0/TEX0 names,
   fixed-width name bytes, bone list/count/order, materials, and bounds.
4. **Animation inspector** — parse BCA/BMA/BTA/BTP/BCFG/JAC identities and expose
   name/index binding evidence without claiming semantic slots.
5. **Byte-level diff/disassembler** — Ghidra with NTRGhidra/dsd symbols, or an
   equivalent ARM/overlay disassembler, to verify callers and runtime tables.

### Useful for confirmation

6. **DeSmuME or no$gba debugger** — observe a known player/equipment screen and
   capture resource-load calls, filenames/virtual paths, and selected indices.
7. **Ghidra data-flow scripts** — trace GP2/NARC member selection through model,
   texture, palette, and animation loaders; export addresses and hashes.
8. **Raw archive hex viewer and small fixture generator** — make corrupt/missing-
   dependency cases while retaining exact input bytes.
9. **Audio-specific parser/decoder research tool** — only after a format source,
   license, and deterministic local runtime are approved. A signature scanner is
   not a decoder.

## USA symbol anchors from the pinned branch

The USA `symbols.txt` in the checked-out `decomp-matching` snapshot provides
useful static-analysis anchors, including:

- `Object3D::LoadType0AnimationFromFile` at `0x02036120`;
- `Object3D::LoadType0AnimationPackageFromBCFGScript` at `0x02036294`;
- `Object3D::LoadFromCCHROrCMOTArchive` at `0x02036804`;
- `Object3D::GetLoadedAnimationRecord` at `0x02037558`;
- `BCFG::SearchAnimationByName` at `0x02034768`;
- `Object3D::ApplyAnimations` at `0x02035554`.

These names make the next Ghidra pass more targeted: inspect callers and data
structures around archive loading, BCFG lookup, animation records, and model
application. They are static anchors, not evidence that a particular player
archive member uses a particular slot.

## Branch/revision handling

The public fork currently exposes `main`, `decomp-matching`, `badges`,
`badges-matching`, and `naming-pass`; a referenced experimental branch may exist
in the upstream organization but is not present in this fork's branch list.
Pin a commit before citing any function or structure. Reconcile the local
`dqix-decomp-leads.json` pins with the exact public commit used for each finding.

## Next bounded research pass

1. Select one explicitly identified player archive member from a prepared,
   hash-bound checkpoint.
2. Extract it with member metadata and inspect NSB signatures/MDL0/TEX0 names.
3. Locate one animation resource using the recorded slot/name evidence.
4. Compare skeleton/bone structures and emit a candidate or rejected binding.
5. Only then run the existing preview validator and record rest-pose evidence.

If step 1 cannot be completed, G3 remains blocked. Do not substitute visually
similar models or infer equipment slots from archive order.

## New overlay-17 lead for G3

The USA `src/Combat/Overlay_17/func_ov017_021b3e14.cpp` is a stronger lead than
archive-name inspection alone. It obtains a party member by `self->id`, builds
an offset table, and loads up to eleven model tasks through
`Object3D::SetModelFromFile`. It then creates/stores bone and material render
arrays for selected task indices. Later it loads two additional resources into
the same body object through `LoadFromCCHROrCMOTArchive`; the source labels those
resources only by task indices, not semantic equipment names.

The same function uses `self->id >= 0 && self->id <= 3` as a party-member gate
and reads a table at `data_ov017_021d6b34` to inspect material polygon IDs.
This is candidate evidence for a runtime-assembled party representation, not
proof that task index 0, 1, 11, or 13 means body, head, hair, or equipment.

### Exact next static extraction

Use Ghidra/dsd to recover:

1. `BuildOffsetTable02072e34` and the eleven table values for USA party IDs;
2. the task creation/load callers that produce `self->tasks[0..13]`;
3. the virtual/archive paths and member names passed to those tasks;
4. the data behind `data_ov017_021d6b34`;
5. the `models154` pair tables and their relationship to model/texture hashes.

Only after those are tied to extracted member hashes should a player fixture be
created. The lead materially improves G3 research, but G3 remains blocked until
the selected resources are available and compatible skeleton/transform evidence
is recorded.

## Extracted player archive inventory

Using the read-only dsd extraction and the local GPC verifier, the USA archives are now available for metadata research outside the source tree:

| Archive | SHA-256 | Members | Native member classes |
|---|---|---:|---|
| `data/pack_lv5/chara_pc.gp2` | `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5` | 1,373 | 796 NSBMD, 551 NSBTX, 26 CHR |
| `data/pack_lv5/chara_pd.gp2` | `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26` | 1,385 | 1,117 NSBMD, 207 NSBTX, 28 BCFG, 27 NSBCA, 6 CHR |

The exact metadata report is retained outside the source bundle at `%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022\player-archive-inventory.json`.
The repeatable scanner is `Inspect-DqixPlayerArchives.ps1`; its current
metadata-only run produced 2,758 member rows and labels semantic status as
`unknown` until runtime evidence is available.

The USA decomp source resolves the combat resource path format in `func_02072e94`: `p_%c%03d%s%s.%s`, with native suffix data showing `nsbmd` and `nsbtx`, plus letter/category and optional suffix fields derived from combatant state. This explains why archive members such as `p_w025.nsbmd` and `p_h175a.nsbtx` are useful candidate inputs, but the state-derived values still must be recovered before assigning semantic slots.

The USA `BuildOffsetTable02072e34` source is now resolved: for party member `n`, the 11 object indices are `n`, `12n+19`, `12n+20`, `12n+21`, `12n+22`, `12n+23`, `12n+25`, `12n+27`, `12n+28`, `12n+29`, and a terminating `-1`. This gives a reproducible party-object mapping without assigning semantic slot names.

Overlay 17 also contains explicit texture-transfer operations: one party object
removes its textures and applies textures from another object at an offset-based
index, and a second object performs the same operation from another offset-based
index. This is valuable proof of runtime texture sharing, but the source does
not name those offsets as body, face, hair, or equipment. The fixture must record
these as proven object relationships while leaving semantic slot labels unknown.

## Item-table resolution

The USA bytes and source now resolve the item-table source more concretely:

- `data_020f2a30` points to `itemdt_<LG>.nat`.
- `data_020f2a38` points to `data/prm/itemdt.gp2`.
- The extracted `itemdt.gp2` contains five localized NAT members, including `itemdt_en.nat` (101,500 bytes).
- The character-creation/equipment code extracts that NAT and looks up item records by key before copying eight mapped records into the character record.
- The eight mapping entries are two bytes each: `appearanceIndex` and `recordIndex`; the table contents are ROM evidence but their semantic labels remain unresolved.

This reduces the next blocker to a bounded NAT/item-record parser plus one-item runtime validation. It does not authorize treating the eight numeric entries as named UX slots yet.

The USA slot-map bytes at `0x020e6d74` decode as eight `(appearanceIndex, recordIndex)` pairs:
`(0,0), (1,1), (4,5), (5,6), (6,7), (7,8), (8,9), (0,0)`.
These values are now byte-recorded, but the final duplicate `(0,0)` and the semantic names of the rows require runtime/item-table correlation before exposing them as UX slots.
