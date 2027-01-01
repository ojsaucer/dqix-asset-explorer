# Gate skip review (2027-01-01)

The ten entries below are the current `AllowedSkips` in
[`scripts/Test-DqixPublicReadiness.ps1`](../../scripts/Test-DqixPublicReadiness.ps1).
Each suite still runs its ROM-free portion where it has one; an allowlisted skip is
not counted as a pass.

| Suite | Why it skips today | What it needs to run the skipped checks | Smallest unskip work |
| --- | --- | --- | --- |
| `Test-DqixPreviewBackground.ps1` | Gate launches it without a prepared-workspace argument, and the checkout has no `UNPACKED\data\data\pack_lv5\fi_s7.bin`. Four font-mask export cases do not run. | A completed prepared workspace containing `fi_s7.bin` and the sealed font package. | Add a `-Workspace` value from the gate's prepared-workspace setting (or teach the suite to resolve that setting), then run the same four export assertions. |
| `Test-DqixSymbolNativeAudit.ps1` | Its default ROM path is a named ROM beside the test; that file is absent. Six synthetic instruction checks run, but native certificate/tamper cases need a real ROM copy. | The user's ROM path; the suite copies it before mutation and does not edit the original. | Accept `DQIX_ROM_PATH` as the default or pass `-RomPath` from the local gate configuration; keep the original-ROM hash unchanged. |
| `Test-DqixOptionalFonts.ps1` | No private `FONT_MASK_LIBRARY` is found at the repo root or its hard-coded `scripts\DQIX_DATA` search. Two optional-font assertions remain skipped. | A prepared workspace with `FONT_MASK_LIBRARY\manifest.json` and its verified masks/source evidence. | Add a workspace parameter/environment lookup and point it at the prepared package; preserve the existing manifest-pin assertions. |
| `Test-DqixFontSealedExport.ps1` | It looks for the private font package and `UNPACKED\...\fi_s7.bin` under `scripts`; neither is present there. | The prepared workspace's sealed `FONT_MASK_LIBRARY` and unpacked font bank files. | Parameterize its data root to the prepared workspace and run its existing wrong-pin, entry-count and three-bank export checks. |
| `Test-DqixMapGeometryContract.ps1` | Its contract checks run, but the real geometry branch skips without the pinned Apicula converter and prepared map assets. | The pinned `apicula.exe` plus a completed workspace with map inputs and startup-bound area helpers. | Add workspace/converter inputs to the real branch and invoke the existing real map-family probe; keep the named geometry/scene assertions. |
| `Test-DqixObg.ps1` | Synthetic OBG checks run; `scripts\regional-map-evidence\obg-source-layout-proof.csv` is absent. | The reviewed 268-source proof CSV and referenced native OBG/preview evidence. | Supply `-ProofCsv` from the prepared evidence location and use `-RequireCorpus` so missing rows remain failures. |
| `Test-DqixOverlayEvidence.ps1` | The test expects `scripts\UNPACKED\y9.bin`, which is not in the checkout. Real overlay and runtime-evidence assertions do not run. | The prepared workspace's extracted `UNPACKED\y9.bin`. | Add a workspace parameter and resolve `y9.bin` from it; keep the current runtime-table checks intact. |
| `Test-DqixPlayerPreviewRealSample.ps1` | The checked-in-root paths do not contain the ROM-built Rusty Sword sample manifest/index and supporting prepared workspace. The real render/zoom cases do not run. | `evidence\player-model-samples-full-v2\manifest.json`, the equipment index, their referenced meshes/textures and the converter. | Build the evidence bundle from a prepared workspace with the established builder, then pass that workspace to the suite instead of relying on checkout-relative `DQIX_DATA`. |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | Its default `DQIX_DATA\evidence\index\equipment-inventory-index.json` does not exist. | A generated equipment inventory index and the referenced workspace files. | Run `Build-DqixEquipmentInventoryWorkspace.ps1` against the verified source index, then pass the resulting index with `-IndexPath`. |
| `Test-DqixTextureCoverage.ps1` | The verified shared-leaf fixture `ev999993200.nsbmd` is absent from local `TEXTURE_EFFECTS`, `TEXTURE_EXPORT` and `DQIX_DATA` trees. | That exact model member, exported from its source GPC archive into a prepared `TEXTURE_EFFECTS` workspace. | Rebuild the effect output using the script's printed `Export-DqixTextures.ps1 -FileFilter 'ev99*' -SkipConversions` command, then make the test resolve that prepared directory. |

## First two to fix

1. **`Test-DqixPreviewBackground.ps1`**: the test is already parameterized and its
   only missing prerequisite is in the prepared workspace. After the fresh prep
   completes, wire the gate invocation to that workspace and retain all four export
   checks. This is the smallest code change and uses no new fixture format.
2. **`Test-DqixSymbolNativeAudit.ps1`**: the ROM is available locally and the test
   already accepts `-RomPath`. Make the local gate pass the configured ROM path (or
   use a documented `DQIX_ROM_PATH` default); its native checks mutate only a copy.

`Test-DqixPlayerPreviewWorkspaceInventory.ps1` is intentionally not in this first
pair: it requires a separately built inventory index, not just a successful normal
workspace preparation.
