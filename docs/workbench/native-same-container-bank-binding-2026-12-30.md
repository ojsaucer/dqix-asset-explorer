# Native same-container texture bank binding (2026-12-30)

## Rule

For an indexed model with no own TEX0 entries, the native resolver may inspect NSBTX members in that model's exact source GP2 container. A bank qualifies only when its parsed NSBTX carries exactly one texture with the material's exact texture name and exactly one palette with the material's exact palette name. The resolver derives the texture stem from the texture name before its final underscore and selects only when exactly one qualifying bank member has that exact stem. The source GP2 must contain exactly one member matching the model member name and indexed model SHA-256. Other binding rules and plain model-TEX0 provenance remain unchanged.

Successful bindings expose the bank member path, member index and SHA-256 as `ChosenBankIdentity`, the number of exact texture/palette candidate banks as `BindingCandidateCount`, and a provenance string beginning `rule-chosen same-container GP2 bank`. A model's own TEX0 continues to use its existing provenance and has no chosen-bank identity.

## Known limit from the inspected samples

All ten exact-name banks for each of `d_h170c.nsbmd`, `d_h000c.nsbmd` and `p_h010f.nsbmd` decode to ten different RGBA images under the material's exact named palette. The unique member-stem match selects one of those ten images. This rule therefore makes a consequential image choice even though it is deterministic. Review should retain these three rows and their candidate count of 10 for future inspection.

The production resolver check selected:

| Model | Candidate banks | Chosen GP2 member | Decoded pixel SHA-256 |
| --- | ---: | --- | --- |
| `d_h170c.nsbmd` | 10 | `chara_pd.gp2!d_h170a.nsbtx`, member 326 | `58b86d884960cf0da9ccd66ecdaa4fa5f5c1572b42a260be927bc77ed3a2f454` |
| `d_h000c.nsbmd` | 10 | `chara_pd.gp2!d_h000a.nsbtx`, member 997 | `db5c210a7614d5f56a55ae73574480fe9f9b4844b954deb9442c8b50aea60fd8` |
| `p_h010f.nsbmd` | 10 | `chara_pc.gp2!p_h010a.nsbtx`, member 1133 | `3196d44ad2b4fa1ae581524f8196a587a0997f4afb3c14ff5707da8822130520` |

The full candidate bank identities, pixel hashes and production provenance are retained outside the repository in `J:\dqix-native-nonmonster-coverage-2026-12-29\same-container-rule-production-check.json` and `same-container-texture-hashes.json`.
