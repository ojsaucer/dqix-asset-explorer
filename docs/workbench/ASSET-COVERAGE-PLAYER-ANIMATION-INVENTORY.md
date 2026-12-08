# Player animation asset coverage inventory

Research-only receipt. No code, ROM, or extracted asset was modified.

## Evidence labels

- **[Measured]** read from the extracted member inventory or exact archive hash.
- **[Decomp]** present in the local USA decomp source.
- **[Candidate]** useful association evidence, but not proof of game-time meaning.
- **[Gap]** not established by the inspected bytes/source.

## Archive scope and counts

| Archive | SHA-256 | Members | Relevant members |
|---|---|---:|---|
| `data/pack_lv5/chara_pc.gp2` | `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5` | 1,373 | 796 NSBMD, 551 NSBTX, 26 CHR; **no NSBCA/BCFG** |
| `data/pack_lv5/chara_pd.gp2` | `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26` | 1,385 | 1,117 NSBMD, 207 NSBTX, 28 BCFG, 27 NSBCA, 6 CHR |

**[Measured]** Counts and archive hashes are from the read-only member inventory at
`%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022\player-archive-inventory.json`;
member hashes below are from `player-archive-member-inventory.json`. All listed rows are
members of `chara_pd.gp2`.

## BCFG member inventory

All BCFG members are 96 bytes. The inventory scanner reports the first four bytes as a
non-signature value (`05 00 00 00` or `06 00 00 00`), so the extension—not a Nitro magic
string—is the native class label. **[Measured]**

| Member | SHA-256 | Member | SHA-256 |
|---|---|---|---|
| `d_hane.bcfg` | `f412bb1675d7f2a0fae24432cadde782e1dbe13df500db3502efaf670f789bae` | `d_leg.bcfg` | `60ef289247c7fa7c0a0b87287493042f9892368237d5da459d9b7ccb073ffe6b` |
| `md0200m.bcfg` | `bb8ae89b2b6d869b60dd56418b4ec4b7b0367877dd02552e350354bb41dbdf8e` | `md0200w.bcfg` | `bb8ae89b2b6d869b60dd56418b4ec4b7b0367877dd02552e350354bb41dbdf8e` |
| `md0201m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0201w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0203m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0203w.bcfg` | `380062d721aaa1e4691810fc295ff42595f4f07544320eb4cef21b185877b418` |
| `md0204m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0204w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0205m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0205w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0206m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0206w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0207m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0207w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0208m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0208w.bcfg` | `17b3999455c40f270857297ab3a770a9413eb5e47d87b1035ccd22737e9fce6c` |
| `md0209m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0209w.bcfg` | `a7154f88e1817365c7253d97180d7ddd180f6034635c48595f3fb286ebfbfedb` |
| `md0210m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0210w.bcfg` | `541d3778399ddf24c344a653aa58190cd9e0bdc0d5106702ee7d98df95d0181f` |
| `md0211m.bcfg` | `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c` | `md0211w.bcfg` | `08dabb774143591ff9811173219ffe32dfa011ce5125f5b0ab39361784aedb19` |
| `md0212m.bcfg` | `b5fe7a23a9fac660a70abd550e77c3b703bc974516a9283ce1589da838794d33` | `md0212w.bcfg` | `f6a0eaf7edc2b46faa294661a35804c0a640bd653c26a2eba6f03a22ef412e65` |
| `md0213m.bcfg` | `b0700c01c0bdd6489c3f5a5b22a4d482b4546156cb3897e323e6af91872049af` | `md0213w.bcfg` | `93a2272597f10b488f1a7fd57bfd57f03c2969426728108870ed7ff0e9c8d983` |

Repeated hashes are real duplicate bytes, not deduplicated members.

## NSBCA member inventory

| Member | Bytes | SHA-256 | Member | Bytes | SHA-256 |
|---|---:|---|---|---:|---|
| `d_hane.nsbca` | 896 | `140d621caeee89224e55b720e5fda2f7626d58cd4a66202a25e1ce848e2a1d50` | `md0200m.nsbca` | 2652 | `90ad2b5a10479e892d500daffebf303bfd50358f7a100e16810aac0f53f74bdc` |
| `md0200w.nsbca` | 2616 | `000aa07dbcd8a4b5de52eeea1b33f4ff435663e960e6d1265117fdf35a3ce23a` | `md0201m.nsbca` | 1812 | `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a` |
| `md0201w.nsbca` | 1732 | `5881bd645c701fc450821427d6fb1859700bf066cd19e48aaae4b86c9071aebc` | `md0203m.nsbca` | 1812 | `0e29e1803c6075c8a0604655bc2d317eb5afce538eb2a646e30826385846946f` |
| `md0203w.nsbca` | 1732 | `0c80152e28ea9e955f0bab09785be546bd84e95eacf72b782a02d990e8bc7070` | `md0204m.nsbca` | 1812 | `405554b7f1b3f76f213a0680ac6978fe2f157be40f0b3dd4b57588e97eecce9d` |
| `md0204w.nsbca` | 1732 | `21ef1e043fb825177b94d10fc62cf1d62d17d1e3aa89f83a720a8b37a022472b` | `md0205m.nsbca` | 1832 | `769b5fc12f03018ffbaf12f40f5c3c73913706db9ee0fe2b45cb1da2d7b0e38a` |
| `md0205w.nsbca` | 1840 | `ec8295aef9ff67d637bfabcb08bfc3fa8137a81a27d32498622edbdac941adc1` | `md0206m.nsbca` | 1832 | `67649251ae459a41c567f47fcc4eac07d88d5d43a15a6e150f3e82a6b504ba99` |
| `md0206w.nsbca` | 1840 | `5cc6749656aee48b40135ec2b81b398120e73e986a575a5454b4c1caf8fd209d` | `md0207m.nsbca` | 1812 | `285ea546bce602f8d09b7f1312b12555d4a790774161d2d0415438e55077abe9` |
| `md0207w.nsbca` | 1732 | `d4e2eadb7f18f15aaf0e0130c0c09b7a66db6cc98d39fe455a4c58a0ee8f4731` | `md0208m.nsbca` | 1812 | `8de42f861cdd156c50b7ccc8749379d8eb9ad8501ea97d66062bbca447ffb0c1` |
| `md0208w.nsbca` | 1732 | `7e9fcf88ae104471ca6de81e7519d5d2cf183eb12c636882430bc45f3fd215b8` | `md0209m.nsbca` | 1812 | `dae7f43e5775f74db307134d6b6cd565ecef5c0064dae18de7f9ef59ea0fdecb` |
| `md0209w.nsbca` | 1732 | `a7154f88e1817365c7253d97180d7ddd180f6034635c48595f3fb286ebfbfedb` | `md0210m.nsbca` | 1868 | `a968e84ed08cf77704ec6e6ce731078eb97cbef90c9df8a99ef34d3399c48069` |
| `md0210w.nsbca` | 1872 | `541d3778399ddf24c344a653aa58190cd9e0bdc0d5106702ee7d98df95d0181f` | `md0211m.nsbca` | 1872 | `4526e77243258de59c4a52f2572adec7943b95f2c750791cf382e99c421ec77c` |
| `md0211w.nsbca` | 1928 | `08dabb774143591ff9811173219ffe32dfa011ce5125f5b0ab39361784aedb19` | `md0212m.nsbca` | 1776 | `b5fe7a23a9fac660a70abd550e77c3b703bc974516a9283ce1589da838794d33` |
| `md0212w.nsbca` | 1800 | `f6a0eaf7edc2b46faa294661a35804c0a640bd653c26a2eba6f03a22ef412e65` | `md0213m.nsbca` | 1812 | `b0700c01c0bdd6489c3f5a5b22a4d482b4546156cb3897e323e6af91872049af` |
| `md0213w.nsbca` | 1732 | `93a2272597f10b488f1a7fd57bfd57f03c2969426728108870ed7ff0e9c8d983` |  |  |  |

## Decomp APIs and selection semantics

**[Decomp]** `include/Resource/BCFG.h` defines `AnimationRecord`: fixed 16-byte `name`,
`startTime`, `endTime`, `frameRate`, and linked size/alternate entries carrying an
`animationIndex`. It exposes `SearchAnimationByName`, `GetAnimationRecord(index)`, and
`GetNumAnimations`.

**[Decomp]** `Object3D.cpp:969-981` loads a BCFG script into a type-0 animation package.
`Object3D.cpp:991-1108` loads the first `.nsbmd`, then maps `.nsbca` to animation type 0,
`.nsbma` to 1, `.nsbtp` to 2, and `.nsbta` to 3; each is created against `pModel_`.
The same archive pass loads `.bcfg` into the package.

**[Decomp]** `Object3D::MaybeSetRegularAnimation(name, flags)` searches loaded packages,
calls `BCFG::SearchAnimationByName`, rejects an unavailable type-1 track, then activates
the matching BCFG ordinal. `MaybeSetBCFGAnimation(index, flags)` selects directly by
ordinal. `SetNormalizedAnimationTime` supports deterministic scrubbing. `GetLoadedAnimationRecord`
also performs an exact record-name search across loaded packages.

## Associating clips with the traced player base model

1. **[Decomp]** Treat the party base object as the traced runtime object `idx*12+0x13`
   (the adjacent proven object graph has weapon `+0x14`, shield `+0x15`, head `+0x1b`,
   accessory `+0x1c`, extra `+0x1d`). Do not infer a semantic archive prefix from order.
2. **[Candidate]** For a `chara_pd.gp2` candidate, retain archive hash, member hash,
   member name, and GP2 member index. Prefer same-stem groups such as
   `md0210m.bcfg` + `md0210m.nsbca` only as a reproducible candidate key.
3. **[Decomp]** Load the candidate NSBMD as the base model, load its BCFG and NSBCA
   package, then select by BCFG name or ordinal. The runtime source proves this lookup
   path, not that filename stem alone identifies the correct model.
4. **[Required compatibility]** Compare NSBMD/NSBCA skeleton joint count, order/names,
   track targets, and successful `CreateData(pModel_)`. Record rejection if any fails.
5. **[Gap]** The extracted GP2 inventory does not prove which of 1,117 models is the
   party base model, nor that BCFG ordinal N equals staged NSBCA ordinal N. Multi-model
   `chara_pd.gp2` membership is therefore not sufficient by itself.

### Minimum evidence receipt for promotion

`archive SHA256`, model member/hash, BCFG member/hash, NSBCA member/hash, BCFG record
name/index/start/end/rate, runtime load path or decomp caller, skeleton compatibility,
and a successful selected-pose result. Until that receipt exists, label the clip
**candidate** (same archive/stem) or **unknown** (cross-container/ordinal-only), never
authoritative.

## Runtime BCFG clip discovery

The cold-start runtime batch loaded `md0201m.bcfg` and `md0201m.nsbca` from
`chara_pd.gp2`. The 96-byte BCFG header decodes to two clip records/names:

```text
stand
stand_cm
```

The BCFG member hash is `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c`; the paired NSBCA hash is `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`.

This promotes clip discovery from unknown to **runtime-associated candidate**.
The remaining proof is structural BCA joint/track compatibility and successful
application/sampling against the loaded base model.

## Runtime animation application evidence

The cold-start trace now observes all three stages:

- `ANIMATION_CREATE` at `0x0207E090`;
- `ANIMATION_ADD` at `0x0207EBF0`;
- `ANIMATION_APPLY` at `0x02035554`.

The runtime batch also loaded `md0201m.nsbca` and `md0201m.bcfg`, whose BCFG names
are `stand` and `stand_cm`. Therefore the existence and application pipeline is
**proven runtime evidence** for the loaded player scene. The exact selected BCFG
record, successful return status, target skeleton identity, and deterministic
pose/GIF sample remain **unknown/candidate** and require one clip-selection trace
plus a captured normalized frame.

## Runtime clip selection proof

The cold-start trace captured named clip selection through the game's
`MaybeSetRegularAnimation` path:

- `stand` selected repeatedly with flags `0x10` and `0`;
- `run` selected during movement;
- no `stand_cm` selection was observed in this run;
- no normalized-time setter call was observed.

Therefore named player animation selection is **proven runtime behavior** for
`stand` and `run` in the captured session. `stand_cm` remains a candidate clip,
and deterministic normalized-time scrubbing remains a viewer-side experiment.

## Animation success-return proof

The final trace captured successful return values (`0x00000001`) for
`Animation3D::CreateData`, named animation selection, and indexed BCFG
selection. This promotes runtime animation creation and selection from
candidate to **proven** for the captured player session. No natural game call
to `SetNormalizedAnimationTime` was observed; normalized scrubbing remains a
viewer-side deterministic sampling task, not a missing runtime-load proof.

## Frozen animation boundary (2026-10-23)

Runtime package association and successful create/select/apply operations are
proven evidence. `stand` and `run` remain runtime-associated candidates, not
fully compatible player animations: base-model identity, skeleton/joint-order
compatibility, normalized-time game-pose samples, deterministic runtime frame
hashes, and GIF repeatability remain unproven.
