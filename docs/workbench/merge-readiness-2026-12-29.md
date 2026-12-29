# Merge readiness dossier — 2026-12-29

Snapshot: `release/v1.0-integration` = `ba18be7801030f853e958998413672c67ff787cc`. Active heads checked from `gitlab-dqix`: A1 `0edee4860a2e92879706833cdd7e2b778aa292c6`, A2 `e7916e7f47b1ac6083ab80f3c0c25a3a28d7ce36`, A3 `4754f51d1c90b1c46720514f3bfbcf90c5dadf7b`, A4 `5202979ecaf8ea2df02afc7e58dbf9fca4d6d66a`.

Facts come from `git diff` and `git merge-tree --write-tree` only. No merge, no release change, no gate. Scratch: `J:/dqix-agent4-merge-readiness-2026-12-29`.

Ownership map: `docs/workbench/ownership-map.md` (after this turn, `docs/workbench/README.md` is owned by Agent 4).

## 1. Files changed by both branch and release after branch point

| Branch | Path | Owner from map | Branch change (one line) | Release change (one line) | Resolution |
| --- | --- | --- | --- | --- | --- |
| A1 `0edee486` | `tests/registry.json` | Agent 4 | Adds registry entries for `tests/agent1/Test-DqixCandidateBatchSelector.ps1` and `Test-DqixNativeCandidateBindings.ps1`; removes none. | Adds 3 monster profile test entries (`Test-DqixMonsterProfiles.ps1`, `Test-DqixSlimeProfile.ps1`, `Test-DqixMonsterRecords.ps1`) and removes the BOM. | Combine: keep release monster tests and add A1's 2 entries. `merge-tree` is clean; merged tree has 306 tests and both A1 tests plus the monster tests. Owner Agent 4 applies the combination. |
| A2 `e7916e7f` | none | — | A2's base is `ba18be7` (release head); 0 commits behind release. | Release has 0 commits after A2's base. | No overlap; merge as-is after the renderer owner check. |
| A3 `4754f51d` | `.gitignore` | Agent 3 | Adds `!/dashboard/` and `!/dashboard/**` near the data rules. | Adds `DqixRenderBench` allow rules and `!/dashboard/` plus `!/dashboard/*.json` near the tools rules. | Combine under Agent 3 ownership and master's release-side dashboard rules: keep `DqixRenderBench` rules and the release dashboard `*.json` rule; remove the duplicate dashboard include. `merge-tree` is clean but leaves duplicate rules at lines 51-53 and 93-95; manual cleanup is required. |
| A3 `4754f51d` | `data/character-assembly-index.json` | Agent 4 | Adds the index with blob `a140e07a3cba8d0f6f1dcc4d88032c1cc8f3a2f4` (commit `55a5f93` matches release encoding). | Adds the same file with blob `a140e07a3cba8d0f6f1dcc4d88032c1cc8f3a2f4`. | Keep release; both blobs are identical. No conflict. Agent 3 reads the release/A4 copy and does not own a different copy. |
| A3 `4754f51d` | `data/dqix-file-owners.json` | Agent 4 | Adds `"Publish-DqixAvaloniaPortable.ps1": "A3"`. | Adds `"Measure-DqixRenderingBaseline.ps1": "A2"`. | Combine both entries; auto-merge is clean. Jay ruling 2026-12-29: Agent 4 owns this gate data file and applies the combination. |
| A3 `4754f51d` | `src/DqixDesktop/Models/DqixModelPreview.cs` | Agent 2 | Adds camera fit to opaque/visible pixels, clip alpha fallback retry, preview-space splitter and startup tab selection (154 insertions, 14 deletions; commits `6b9e560`, `ae64667`, `f08ed69`, `3ea6c35`, `01fe7e7`). | GPU slices 2-3: `DqixGpuViewport` bridge, GPU pose texture upload, fallbacks and scene routing (751 insertions, 33 deletions; commits `de52540`, `3306eda`, `198a55a`). | Combine under Agent 2: keep A2's GPU route/fallback and A3's camera fit and clip-alpha path in one render flow. A3's edits go through Agent 2. Textual `merge-tree` is clean; exact combined behavior is unclear from the diff — settle by compiling and running focused model preview/clip checks. |
| A3 `4754f51d` | `src/DqixDesktop/Models/DqixModelRaster.cs` | Agent 2 | Filters hidden parts and degenerate triangles from `DqixModelCameraBounds.FitPoints` (23 insertions, 9 deletions; commit `e240d74`). | GPU slice 2 changes material UV/colour animation and adds skin matrix helpers in `DqixModelRaster.cs` (284 insertions, 189 deletions; commit `de52540`). | Combine under Agent 2: keep release material/skin code and add A3's visible/degenerate-triangle camera bounds change. A3's edit is in Agent 2's file. Textual `merge-tree` is clean; interaction is unclear from the diff — settle by focused raster/camera checks. |
| A3 `4754f51d` | `tests/registry.json` | Agent 4 | Adds `Test-DqixClipPartAlphaFallback.ps1` to the registry. | Adds the 3 monster profile tests and removes the BOM. | Combine: keep release monster tests and A3's clip-alpha test entry. Auto-merge is clean; owner Agent 4 applies the combination. |
| A4 `5202979e` | `scripts/Test-DqixSemanticIndex.ps1` | Agent 4 | Adds `SellPrice`/`SellPriceStatus` metadata checks and manifest SellPrice proof-row assertions (commit `fa1a38d`). | Commit `3190b5e` bumps generator expectation 1.3 to 1.4 and adds monster gameplay/provenance fixture checks. | Combine: keep release generator 1.4/monster fixture checks and A4 SellPrice checks. Auto-merge clean; merged tree contains both. Owner Agent 4. |
| A4 `5202979e` | `src/DqixDesktop/Data/DqixSemanticIndex.cs` | Agent 4 | Adds `SellPrice`/`SellPriceStatus` fields and parsing (commit `fa1a38d`). | Commit `3190b5e` adds `DqixSemanticField`, `MonsterDataFields` and monster provenance parsing for generator 1.4. | Combine both sets of fields and parsing. Auto-merge clean; merged tree contains both. Owner Agent 4. |
| A4 `5202979e` | `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1` | Agent 4 | Updates SellPrice proof assertions and Rusty Sword sell-price check (commit `fa1a38d`). | Commit `3190b5e` changes generator expectation and description from 1.3 to 1.4. | Combine: keep release generator 1.4 expectation and A4 SellPrice assertions. Auto-merge clean; merged tree contains both. Owner Agent 4. |

Note: the audit at `6b423dc` listed A4 release overlap as none. A4 now overlaps 3 release files because `fa1a38d` changed them after the audit and release commit `3190b5e` changed them after the branch point.

## 2. The four audit files and real conflicts

At audit head `55a5f93`, A3 overlapped four release files: `.gitignore`, `data/character-assembly-index.json`, `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`. Current A3 head `4754f51` overlaps six release files because it also adds `data/dqix-file-owners.json` and `tests/registry.json` to the release-overlap set.

| Audit file | Finding |
| --- | --- |
| `.gitignore` | Real manual merge cleanup. `git merge-tree` is clean, but both sides add dashboard rules and the result keeps two dashboard include blocks (release lines 51-53 and A3 lines 93-95). Resolve under Agent 3 ownership; master applies release-side dashboard rules. |
| `data/character-assembly-index.json` | Not a conflict. Release and A3 have the identical blob `a140e07a3cba8d0f6f1dcc4d88032c1cc8f3a2f4`. Keep release. |
| `src/DqixDesktop/Models/DqixModelPreview.cs` | Real conflict. Audit calls it a real active A2+A3 conflict; A3 edits an Agent 2-owned file and both add different render flow changes. `git merge-tree` is textually clean, but Agent 2 must combine GPU route/fallback with A3 camera fit and clip-alpha path. |
| `src/DqixDesktop/Models/DqixModelRaster.cs` | Not a textual conflict; ownership conflict risk. `git merge-tree` is clean and release/A3 touch different classes, but Agent 3 edited an Agent 2-owned file. Agent 2 must accept A3's `FitPoints` change and check it with release material/skin code. |

Item index case: A3 and A4 both add `data/items-recipes/item-recipes-index.json` with different bytes. `git merge-tree A3 A4` reports `CONFLICT (add/add): Merge conflict in data/items-recipes/item-recipes-index.json` (exit 1). Use `docs/workbench/item-index-contract-2026-12-29.md`: keep A4's canonical index (1,377,715 bytes, 165 assertions, sell = raw `+0x06`), and make Agent 3 read that file and tolerate the added fields. Do not let A3's older copy overwrite it.

Release overlap merge-tree results: release+A1, release+A2, release+A3 and release+A4 all exit 0 with no conflict markers. The only pairwise conflict in the tested active set is A3+A4 on `data/items-recipes/item-recipes-index.json`.

## 3. Recommended merge order

Jay's order: A3, then A2, then A1, then items.

Ruling (Jay, 2026-12-29): the merge order stays **A3, then A2, then A1, then items**. Agent 3's gate runs against `ba18be7` now; a different first step would discard that gate. The A2-first case below is kept as the fallback if the Agent 3 merge fails.

Recorded A2-first fallback (not the current order): **A2, then A3, then A1, then items**. I disagree only with the first two steps; I agree A1 is third and items is last.

1. **A2 first.** A2 is based on current release head (`ba18be7`, 0 behind) and owns the renderer, `DqixModelPreview.cs` and `DqixModelRaster.cs`; this lands the GPU route and rasterizer before another agent edits those files.
2. **A3 second.** A3's edits to `DqixModelPreview.cs` and `DqixModelRaster.cs` belong to Agent 2, so merge A3 after A2 and resolve those two files with Agent 2; also resolve `.gitignore`, character index, file-owners and registry here. A3's older item index is temporary until the items merge replaces it with A4's canonical copy.
3. **A1 third.** A1 has one release overlap (`tests/registry.json`) owned by Agent 4; combine its 2 test entries with release's 3 monster tests. A1's native decode/preparation changes do not touch renderer or UI files.
4. **Items last.** A4 owns the canonical item index; merging last lets A4 resolve the A3 add/add conflict by keeping A4's index and the +0x06 sell data. A4 also combines its 3 release-overlap semantic/test files with release generator 1.4 work.

Reason for the A2-first fallback: if A3 merges before A2, A3's renderer edits become the base that A2 must later reconcile, and the owner of `DqixModelPreview.cs`/`DqixModelRaster.cs` (Agent 2) would resolve a merge in the wrong direction. Merging A2 first keeps the owner's GPU flow on top and makes A3's edits a reviewable handoff.

## 4. Hand checks at each merge

**A2 merge**
- Confirm A2 changes only its 11 files and no release files.
- Check `DqixModelPreview.cs` GPU route/fallback and `DqixModelRaster.cs` material/skin code are present.
- Run focused renderer/model preview checks; confirm no release renderer change was dropped.
- Note that A3's `DqixModelPreview.cs` and `DqixModelRaster.cs` edits will need Agent 2 review in the next merge.

**A3 merge**
- `.gitignore`: remove duplicate dashboard rules; keep `DqixRenderBench` entries and master's release-side dashboard rules; keep Agent 3 as owner.
- `data/character-assembly-index.json`: keep release blob; confirm no diff.
- `DqixModelPreview.cs`: Agent 2 remains owner; A3's camera-fit and clip-alpha edits go to Agent 2, who applies them in its own branch. Agent 2 is still busy: note this and do not send anything now. Run focused preview/clip checks when Agent 2 applies the edits.
- `DqixModelRaster.cs`: Agent 2 combines release material/skin changes with A3 `FitPoints` hidden/degenerate triangle filter; run raster/camera checks.
- `data/dqix-file-owners.json`: Agent 4 combines both entries (Jay ruling 2026-12-29); auto-merge is clean.
- `tests/registry.json`: combine release monster tests and A3 `Test-DqixClipPartAlphaFallback.ps1`; parse JSON.
- `data/items-recipes/item-recipes-index.json`: record A3's older copy as temporary; final resolution must keep A4's canonical index per contract.

**A1 merge**
- `tests/registry.json`: parse JSON; confirm release's 3 monster tests and A1's 2 new tests are all present; no test removed.
- Check A1's native decode/preparation source and `data/dqix-preparation-stages.json` changed as expected.
- Confirm `tests/agent1/Test-DqixCandidateBatchSelector.ps1` and A1 artifacts are in the map's owner scope; no ROM assets.
- Run focused native candidate/preparation checks.

**Items merge**
- Resolve `data/items-recipes/item-recipes-index.json` by keeping A4's canonical file (1,377,715 bytes; 1,178 items; proof sell 15/8/12/3); reject A3's older copy.
- Confirm `src/DqixDesktop/Data/DqixSemanticIndex.cs`, `scripts/Test-DqixSemanticIndex.ps1` and `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1` keep release generator 1.4/monster checks and A4 SellPrice changes.
- Run focused item price and item/recipe checks; confirm `docs/workbench/item-index-contract-2026-12-29.md` matches the index.
- Confirm no release file is reverted and no ROM-derived asset is committed.

## 5. Unclear items

- `DqixModelPreview.cs` combined behavior and `DqixModelRaster.cs` combined behavior after resolving A2/A3/release edits: exact runtime effect is unclear from the diff. What would settle it: compile and run focused model preview, clip-alpha, raster and camera checks.
