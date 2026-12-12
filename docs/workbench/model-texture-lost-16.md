# The 16 models that lost the borrowed image

Work note for the owner's answer 1 on 2026-12-12: a proved chain beats a build-wide image, so the
models whose chain lacks the named texture may not take a picture from some other area's bank. This
note keeps the list so the decision can be checked later.

**State at VIS-02 (chain2).** All 16 had an image that came from a bank outside their own chain. The
chain gate in VIS-03 removed that image. All 16 are membership-only chains: the model's archive names an
area but no placement record names the model, so the chain is the archive's own load order.

| Model | File | Shapes | Why the chain has no image |
| --- | --- | --- | --- |
| C04M06D3 | `TEXTURE_EXPORT/assets/a005398/files/C04M06D3.nsbmd` | 1 | chain bank lacks the name; two banks elsewhere carry identical copies |
| F10M9901 | `TEXTURE_EXPORT/assets/a005622/files/F10M9901.nsbmd` | 1 | same |
| F49M0097 | `TEXTURE_EXPORT/assets/a005698/files/F49M0097.nsbmd` | 1 | same |
| X03M09D1 | `TEXTURE_EXPORT/assets/a006227/files/X03M09D1.nsbmd` | 1 | same |
| X03M09D2 | `TEXTURE_EXPORT/assets/a006227/files/X03M09D2.nsbmd` | 1 | same |
| a028294 | `TEXTURE_EXPORT/assets/a028294/decoded.nsbmd` | 1 | same, decoded twin of a shipped model |
| a030015 | `TEXTURE_EXPORT/assets/a030015/decoded.nsbmd` | 1 | same |
| a030722 | `TEXTURE_EXPORT/assets/a030722/decoded.nsbmd` | 1 | same |
| a035044 | `TEXTURE_EXPORT/assets/a035044/decoded.nsbmd` | 1 | same |
| a035045 | `TEXTURE_EXPORT/assets/a035045/decoded.nsbmd` | 1 | same |
| S04M0003 | `TEXTURE_EXPORT/assets/a006079/files/S04M0003.nsbmd` | 3 | two candidate banks, different texture data |
| X03M0901 | `TEXTURE_EXPORT/assets/a006227/files/X03M0901.nsbmd` | 6 | three candidates, different texture data |
| X03M0902 | `TEXTURE_EXPORT/assets/a006227/files/X03M0902.nsbmd` | 6 | three candidates, different texture data |
| a033751 | `TEXTURE_EXPORT/assets/a033751/decoded.nsbmd` | 3 | two candidates, different texture data |
| a035042 | `TEXTURE_EXPORT/assets/a035042/decoded.nsbmd` | 6 | three candidates, different texture data |
| a035043 | `TEXTURE_EXPORT/assets/a035043/decoded.nsbmd` | 6 | three candidates, different texture data |

The nine `a*` files are the decoded twins of shipped models: the same data the game loads after its LZ
step, prepared separately. They are not extra models in the cartridge.

**State after the identical-copy rule (2026-12-12).** All 16 carry an image again, and none of them takes
a picture that the owner refused:

- The 10 models whose candidate banks hold byte-identical texture data bind under the owner's rule and
  are labelled `unique-name fallback (N identical banks)`; the count is in the texture's provenance.
- The 6 models whose candidates were listed as different (`S04M0003`, `X03M0901`, `X03M0902`,
  `a033751`, `a035042`, `a035043`) now bind because their difference was in bytes outside the texture:
  the texel bytes, format, size and palette data are identical once the area archive copies are indexed
  as candidate banks too. If a future build changes any of those banks, the rule refuses them again.

Census at this state: 12,996 models with a mesh, 12,911 with an image, 85 open (24 name in no bank, 61
two-bank with different content). Before the rule: 12,900 with an image and 97 open.

**The six, labelled `differs outside texture bytes`.** The owner's answer on 2026-12-12: these six bind
and need no owner check, and the label says why. Their texture data is byte-identical once the area
archive copies are candidate banks too; the difference between their old candidate list and the binding
is outside the texel bytes, the format, the size and the pixel data. The six are `S04M0003`,
`X03M0901`, `X03M0902`, `a033751`, `a035042` and `a035043`. Evidence per model: the census reason moved
from `two-bank, different content` to `has image`, and the exported provenance carries the identical-copy
count. If any of them ever binds on data that is not byte-identical, the rule refuses it and it returns
to the open list.
