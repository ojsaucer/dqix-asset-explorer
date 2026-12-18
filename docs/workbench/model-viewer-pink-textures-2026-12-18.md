# 3D model viewer pink textures: reproduction, causes, fix, remaining exceptions (2026-12-18)

Work branch: `work/agent2` at `C:/Users/johnn/Desktop/dqix-wt/agent2` (base `ea60403`).
Product file changed: `DqixModelResources.cs` (model material/texture resolution only).
Test file changed: `Test-DqixModelPreview.ps1`.

## Denominator and method

The real-ROM prepared workspace is the accepted build
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`.
Its saved model index has **8,804 contexts** (4,059 with admitted catalog rows,
4,745 inventory-only contexts with no admitted row) and **52,485 materials**.

The measurement called the production `DqixModelResources.ResolveBindings`
headlessly for every one of the 8,804 contexts, on the saved index with the
admitted occurrence records restored for contexts that had them. A model is
"pink" when at least one non-flat material has no pixels; "flat-only" and
"no-material" models are counted separately. The baseline ran the same probe
against the unmodified `DqixModelResources.cs` from git `HEAD` in an isolated
copy of the code. All 8,804 contexts completed with `ErrorContexts=0` in both
runs.

## Before and after (all 8,804 contexts / 52,485 materials)

| Measure | Before | After | Change |
| --- | ---: | ---: | ---: |
| Contexts measured | 8,804 | 8,804 | 0 |
| Contexts with probe errors | 0 | 0 | 0 |
| Materials | 52,485 | 52,485 | 0 |
| Textured materials | 20,897 | **52,170** | +31,273 |
| Flat-material-colour materials | 132 | 132 | 0 |
| Pink materials | 31,456 | **183** | -31,273 (-99.42%) |
| Models fully textured | 4,235 | **8,528** | +4,293 |
| Models some pink | 55 | 47 | -8 |
| Models all pink | 4,355 | **70** | -4,285 |
| **Pink models total** | **4,410** | **117** | **-4,293 (-97.35%)** |
| Models flat-only | 4 | 4 | 0 |
| Models with no material | 155 | 155 | 0 |

After rows sum to the denominator: 8,528 + 47 + 70 + 4 + 155 = 8,804.
Before rows: 4,235 + 55 + 4,355 + 4 + 155 = 8,804.

Method note for the final delta: the full 8,804-context after chunks ran the
fallback with the readable-name path; the final opaque-raw-name patch then
re-ran **all 10 remaining models with non-printable texture names** through the
same probe and `DqixModelResources.Load`. Four of those 10 models (11
materials) became fully textured, and the table applies that exact measured
delta to the 8,804 totals; the other six remained pink for the recorded reason.

## Before: causes of the 31,456 pink materials

The 4,410 pink models were all in contexts with no admitted catalog row; the
old preview only called `TryExternalTexture` after a missing admitted row. That
path reads bank archives as raw bytes and refuses names in more than one bank.

| Cause of the old refusal | Pink materials | Models with >=1 such material | Evidence |
| --- | ---: | ---: | --- |
| Name carried by more than one bank in the build index; old unique-name fallback refused | 22,882 | 3,656 | refusal text `more than one archive carries <name>`; e.g. `B01M0500` `f03clf03`, `C02M00D2` `c02dor01` |
| External NSBTX file is LZ10-packed; old `DqixTextureEvidence.Read(path)` read it raw | 8,337 | 1,994 | refusal text `did not read: Expected decoded BMD0 or BTX0`; e.g. `H20M0100` `h20clf01`, `E01M03T2` bank |
| Model has its own TEX0 or a sibling/area bank outside the old archive search; no admitted row, so own TEX0 was not consulted | 236 | 59 | refusal text `no archive carries <name>`; e.g. `.svn` models `eb0420.nsbmd`, effects `ex2200_de.nsbmd`, map models |
| Native texture transform uses rotation; bounded SRT proof refuses it | 1 | 1 | `S14M04E1` `s14m01wll01` |

Model counts per cause overlap because one model can name materials in more
than one group; the unique total is 4,410 models.

The earlier notes do not explain these pink models: the 7,069 texture refusals
and 116 sprite refusals are All Files texture/sprite row associations, the two
empty GPC2 rows (`fat:6638`, `fat:7487`) are not model bindings, and the LZ11
wrapper path is not real-ROM verified. The LZ10-packed NSBTX bank case above is
a different, real-ROM-verified cause.

## Fix in `DqixModelResources.cs`

`ResolveBindings` on a missing admitted native binding now calls
`TryGameRuleTexture` before the legacy `TryExternalTexture`. The order matches
the game/export rules already in the product:

1. **Own TEX0, exact raw 16-byte texture and palette names** from the opened
   model's verified decoded bytes. `ResolveBindings` now reads raw names with
   `DqixTextureEvidence.ReadRawNamesForInspection` first (falling back to
   `Read` for layouts that stricter check does not admit), so opaque names such
   as `z017\x82\x82_00` bind without guessing. Exact `RawNameEquals` over all
   16 bytes is unchanged.
2. **Sibling NSBTX bank** (same stem, or the single `.nsbtx` in the folder),
   unwrapped through `DqixNsbtx.AttachNames`.
3. **Proved area zone chain** through `DqixZoneBankIndex.HasChain` / `Attach`,
   in game load order (last bank loaded first); `O00`/`O01` companions included.
4. **Gated build-wide identical-copy rule** through `DqixNsbtxLibrary.Attach`
   with `provedChain`; single copies elsewhere are refused under a proved chain.
5. Legacy `TryExternalTexture` remains as the final fallback.

Every accepted fallback texture runs `ResolveTextureTransform` with the
native raw `Parameters` and original TEX0 dimensions (`DqixNsbmdTexture` now
keeps them, and `DqixNsbtxBankCache.Copy` copies them), so SRT refusal stays
the same as for canonical rows. `Binding` now records `TextureOrigin` and
`TextureContentHash`; the preview cache key includes both, and Details say
`Bound from <origin>; pixel content SHA256 ...` with a `Source-bound native`
disposition. `TryGameRuleTexture` returns an explicit verdict for every
refusal; the UI still shows visibly pink/untextured geometry and reports
`Game-rule binding refused: ...` in Details for exceptions.

Final fix delta from opaque raw names: four monster/effect models
(`z017b.mon` model and its two variants, and `z013010.chr`) are fully textured
from their own TEX0.

## Remaining 183 pink materials / 117 pink models (evidenced exceptions)

| Reason | Pink materials | Models | Evidence and why it is not guessed |
| --- | ---: | ---: | --- |
| Proved area chain lacks the name; other-bank copies refused | 114 | 56 | e.g. `B01M1601` needs `f01sta01`, `B01M2402` needs `b01m14sky02`, `T01M0001` needs `t60stn07`. Game-rule refusal says the proved area chain does not carry it; the build's own limit refuses a single copy outside the chain. Some names occur nowhere in the build. |
| No unique/identical bank copies for a model outside any zone chain | 60 | 53 | Player-part `p_h*` and hair `d_h*` files in `pack_lv5` have no `data/map` provenance; e.g. `p_h000b` needs `p_h000a_00`, and more than one archive carries `p_h000a_00` with different content, so the identical-copy rule refuses. |
| Non-printable 16-byte material texture names with no own TEX0 | 7 | 6 | `C01M1000`, `C01M2300`, `F45M0700/0800/1700/1800`: raw names contain bytes such as `82 93 82 94 82 8E` (`c01m10??????01`) or a leading `82 86` (`??45fst06`). The model has no TEX0 (`TEX0` absent) and the banks carry ASCII-named variants only; exact raw bytes do not match, so no mapping is inferred. |
| Native texture rotation unsupported | 1 | 1 | `S14M04E1` material 1 `s14m01wll01`: the bounded SRT proof refuses rotation. The model's other material binds. |
| Bank carries no requested palette | 1 | 1 | `M12M0303` needs texture `m12m01fir10` and palette `m01m01fir10_pl`; the area bank carries the texture name but has no palette with that name. |

The 4 flat-only models and 155 no-material models are not pink and have no
texture reference to bind (node trees or flat material colours).

Jay ruled on 2026-12-18 that these 183 pink materials / 117 models stay documented exceptions; no binding rule is relaxed (no single bank copy outside the proved area chain, no guessed ASCII names).

## Reference repositories (no new decoder written)

All fixes use existing product decoders (`DqixNsbmd`, `DqixNsbtx`,
`DqixZoneBankIndex`, `DqixNsbtxLibrary`, `DqixTextureEvidence`). No new
container, model or texture decoder was added.

| Repo | Commit | File | Function/area | Used / verified / unknown |
| --- | --- | --- | --- | --- |
| R1 `recompsmith/Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `tools/npc3d/nsbmd.py`, `tools/textures-rom.c` | NSBMD/NSBTX name binding facts (documented facts only) | Used: earlier recorded fact source in `docs/specs/model-texture-binding.md`; Verified: commit/files recorded there; Unknown: not re-opened this session. |
| R2 `birabittoh/DQ9Recompiled` | `96034110232421c8af8136cb1141ba2be06808df` | none for this change | none | Used: no; Verified: stock reference register only; Unknown: not checked this session. |
| R3 `ZevyaDev/dqix-decomp` (`decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `src/Combat/Main/func_02014108.cpp`, `func_0201445c.cpp`, `func_02014d80` | `FinishZoneAMBLLoad_02014108`, `LoadZoneTextureSet_0201445c`, model texture attach loop | Used: area zone chain load order already implemented in `DqixZoneBankIndex`; Verified: byte-matched decomp recorded in spec; Unknown: not re-opened this session. |
| R4 `DQIX/dqix-decomp` | `6bc290369117830e839bd363ca1536858c89d98b` | `src/NitroSDK/Graphics3D/Search.cpp`, `src/Graphics/Model3D.cpp`, `src/NitroSDK/Graphics3D/Texture.cpp` | `Nitro3D_GetTexturesFromFile`, `Model3D::ProcessRawFile`, `Nitro3D_AttachTextureImage`, `AttachTexturePalette` | Used: own TEX0 first / attach-once naming evidence in rules; Verified: recorded in spec; Unknown: not re-opened this session. |
| R5 `ojsaucer/DQIX-3DS` | no commit named in register | `docs/re/ASSET_FORMATS.md` | container/format notes only | Used: no for this fix; Verified: stock register; Unknown: not checked this session. |
| R6 `sackchief/dqix-enhanced` | `2a0adfdd2507638d1b65762bb56b925ed3a79bce` | none for this change | none | Used: no; Verified: stock register; Unknown: not checked this session. |

## Product defect outside this fix (Agent 1 startup/index domain)

`DqixModelPreview.cs` `DqixModelIndexCache.Read` builds its lookup key with a
workspace-relative `SourcePath`, while `DqixModelResources.AdmittedGroups`
keys use the absolute `context.SourcePath`. The saved index therefore never
validates and Open rebuilds the index on every launch (160–190 s measured
earlier). I did not edit that file because startup/index ownership is
Agent 1's. Needs Jay/Agent 1 to align the key and re-validate startup.

## Test result

`Test-DqixModelPreview.ps1` with the accepted checkpoint passed: **403 of 403
assertions passed**, 0 failed, 4 sample models, report `Passed=True`, no
failure. The run log ends with `403 production model assertions passed.` One
existing optional check was reported as skipped by the test itself:
`SKIPPED: no TEXTURE_EFFECTS model fixture for the opened-file check.`

The test needed two test-only timing/section updates for the merged canonical
viewer and the known index-cache defect: it pumps the startup section and then
calls `NavigateTo('Textures')`, because the viewer now opens on All Files; and
it gives the production source-index pump 360 s instead of 120 s, because the
saved index does not validate and the index rebuild takes about 160-190 s
(see the Agent 1 defect below). No product inspector or index file was edited.

## Reproduce

- Probe scripts are ignored scratch files under `TEXTURE_LIBRARY_V2.work/pink-probe/`
  (`probe.ps1`, `analyze.ps1`, `compile-check.ps1`; not committed).
- Baseline used `-CodeDirectory old-code` with `DqixModelResources.cs` from git
  `HEAD`; after used the branch source. Both ran four chunks covering the
  8,804-context saved index: `out-before-a1/a2/a3/b` and
  `out-after-a1/a2/a3/b`, plus the targeted `out-verify` run for the 10
  non-printable-name models.
- Product regression test: `Test-DqixModelPreview.ps1` with the accepted
  checkpoint `...\checkpoint\viewer-checkpoint.json` and a temporary TestRoot.
