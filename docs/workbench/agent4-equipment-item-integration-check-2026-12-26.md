# Agent 4: equipment and item naming check and harness rerun (2026-12-26)

Owner: Agent 4 (QA and acceptance).
Release head merged: `d288e77` (merge of `f20e981`, Agent 1's `6b566f9`, and Agent 3's `39d0fd8`). Merge commit on `work/agent4-review-qa-2026-12-26`: `62b19b1`.
Agent 4 changed only `tests/agent4/**` and `docs/workbench/agent4-*`. No product code, `ci/**`, gate script or CI YAML was edited by me. No exe build. All results below are automated and headless, not manual GUI.

Reported but not checked by me: GitLab pipeline `3249737690` on `39d0fd8` is SUCCESS (full gate 153 suites, 141 passed, 12 skipped, ledger verified). Pipeline `3249817701` on `d288e77` was running; I make no claim about its result. No real GitLab pipeline was run from this PC.

## 1. Harness reruns on `62b19b1` (release `d288e77`)

| Run | Exact result line | Exit |
| --- | --- | --- |
| `tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot <export of d288e77>` | `RESULT total=55 pass=55 fail=0` | 0 |
| `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root <worktree>` | `RESULT total=12 pass=12 fail=0 root=C:\Users\johnn\AppData\Local\Temp\a4-n1-reg` | 0 |

## 2. Independent check of Agent 1's equipment and item naming (`6b566f9`)

Method: I built the release generator 1.1 index myself with `scripts/Build-DqixSemanticIndex.ps1 -Out <temp>` from the prepared workspace (`a5bbe96f...`, `b-0cf8eb52468f`) and the universal inventory. I then read the index, the raw `itemname.gp2` members (my own GPC2 and NAT reader in `tests/agent4/Verify-Agent4EquipmentItemIndex.py`), the raw `chara_pc.gp2` / `chara_pd.gp2` archives and the inventory. All 73 checks in that script pass on the 1.1 index.

Build output: `complete SchemaVersion=1 Entities=2560 VerifiedNames=12795 Inferred=13627 Ambiguous=6 Unresolved=5 Equipment=944 Items=1178 SourceFingerprint=bf8848e2a74edbf34a08639b7e4a89203c2ab2c73ce708f498091b60b6a14e3d`.
My output: `semantic-index.json` 37,160,931 B sha256 `bb1f34488e2b0016e0ef0bc20c75a9598f196e9c35903bc31ee0d4888f40da7f`; manifest 95,235 B sha256 `fbd29b1922860e767a59810fe77eef45c79dabba9b9dab38ec5c62fa02f87f3c`; generator 1.1; SchemaVersion 1.
Agent 1's own `tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1` passes on my regenerated index: `PASS: 42511 equipment/item semantic index checks`.

### 2.1 Counts recomputed from data (all reproduced)

| Claim | Result |
| --- | --- |
| 944 equipment, 1,178 items, 438 monsters, 2,560 entities | Reproduced. Ids sorted and unique; monster names 2,185 unchanged |
| 5 names (de/en/es/fr/it) for every definition | Reproduced: 2,122 entities x 5 = 10,610 verified in-game names, none empty, none with markup. Each `stored="..."` in the name evidence equals my raw `itemname_<lang>.nat` parse for that item id |
| Model classes: verified 5, inferred 706, ambiguous 0, no dedicated model 233 (equipment) / 467 (items) | Reproduced. All 5 verified entities also carry one inferred menu (`d_`) model link, so 711 entities have at least one inferred model link (5 + 706) |
| Icons 753 linked / 191 missing (equipment), 985 / 193 (items) | Reproduced; every linked icon resource id is in the inventory |
| 246 equipment and 480 item records unresolved; 480 in the manifest list | Reproduced |
| No-dedicated-model categories: accessory 52, body 27, footwear 14, gloves 16, head 13, legwear 8, shield 10, weapon 93; tool 234 | Reproduced exactly |
| 562 entities with field and menu models; shared visual assets 152 links per set; 6 ambiguous rows on 12193 (2) and 16256 (1) per set; 944 verified item -> equipment links | Reproduced |
| Inferred 13,627, ambiguous 6, verified names 12,795; monster unresolved 5 (all on `monster:0900`) | Reproduced |
| Item names equal equipment names for the same id | Reproduced (0 differences) |

### 2.2 Verified model links, end to end

All five verified model links check out: the entity resource (Role model, Confidence verified), the inventory entry, the archive member in `chara_pc.gp2`, and the decoded member SHA-256 in the evidence record.

| Entity | ResourceId | Member | Member SHA-256 (from the archive) |
| --- | --- | --- | --- |
| equipment:12193 | fat:6449!144 | p_m193.nsbmd | c5ca5ba1b8996b43… |
| equipment:13162 | fat:6449!808 | p_b162.nsbmd | de1e6c1432b666f3… |
| equipment:16256 | fat:6449!1320 | p_p256.nsbmd | 1a02639757077b7a… |
| equipment:20024 (Rusty Sword) | fat:6449!889 | p_w024.nsbmd | d7877cb0d42dc721… (full hash matches evidence and the research doc) |
| equipment:21009 (Rusty Shield) | fat:6449!746 | p_s009.nsbmd | 0e178132f6c99852… (full hash matches evidence and the research doc) |

The same five are verified on the `item:` entities. `docs/workbench/ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md` lines 125-126 and 163-164 hold the Rusty Sword and Rusty Shield mapping and traces; the doc's headings call the traced mapping "direct model-load proof".

### 2.3 Inferred links

- All 2,536 inferred model relationships (1,268 equipment + 1,268 items) name a member that exists in `chara_pc.gp2` or `chara_pd.gp2`, and the resource id resolves in the inventory to the same member.
- Every own-number inferred member's number equals `itemId % 1000`.
- Sample of 3 decoded end to end (`equipment:12171 -> p_m171.nsbmd`, `equipment:12180 -> p_m180.nsbmd`, `equipment:12182 -> p_m182.nsbmd`): decoded archive SHA-256 equals the inventory SHA-256.
- Presentation: the index and the page label these links `inferred` (model availability, related list `[inferred]`), except that the details pane says "Model availability: inferred". No inferred link is shown as verified. One wording note: the related list for external textures and icons also shows `[inferred]`; the details pane says "Model, icon and texture links keep their confidence; shared visual assets are ambiguous". I found no place where inferred is presented as verified.

### 2.4 No overwrite, no invented name

- No entity has a non-verified relationship that shares a target with a verified relationship of the same type; no entity has two model resources for the same resource id with different confidence; each verified model relationship has exactly one verified model resource. The inferred menu link (`d_…`) sits beside the verified field link (`p_…`), never on it.
- Every display name in the index is the verified `itemname` string for that item id (10,610 checks against my raw parse). All 1,178 item ids are present in all five raw tables (id walk 1,178 each). No name is invented for a record with no name (none of the 2,122 equipment/item entities lacks a name; the only unnamed monster `monster:0900` keeps its unresolved note).

### 2.5 Branch contents

`git diff --numstat abed381 d288e77` lists 28 text files: `.cs`, `.ps1`, `.md`, `.json`, working-tree metadata. `git diff abed381 d288e77` has 0 binary patches; no `.nds`, `.nsbmd`, `.nsbtx`, `.spr`, `.png` or other asset file is added. The relationship manifest JSON is 1,715 lines of metadata, with no absolute machine path (`C:\` count 0) and no ROM name dump.

### 2.6 Doc numbers I could not reproduce

- **Agent 1 doc, section 2, "equipment has … 949 verified rows"**: data has 960 verified relationship rows on equipment entities (944 gameplay-record + 5 model + 11 texture; the manifest `RelationshipCounts.Equipment` agrees: 944 + 5 + 11). 949 is 944 + 5 and omits the 11 verified texture rows. Items: 2,138 verified rows (944 equipment link + 1,178 gameplay-record + 5 model + 11 texture). Doc error, non-blocking.
- **Agent 1 doc hashes `576280c5…` (index) and `886d8107…` (manifest)**: not reproducible. The byte sizes match (37,160,931 and 95,235), the source fingerprint matches, but the SHA-256 differs because `GeneratedUtc` is inside both files. The original 1.1 output was overwritten in the prepared workspace: `<workspace>\SEMANTIC_INDEX` now holds a generator **1.2** index (`fe970f6b…`, 40,690,029 B, `state.json` CompletedUtc 13:56Z), produced from uncommitted 1.2 work in Agent 1's worktree `dqix-wt/agent1-review` (generator name 1.2, `StaticMaterialBinding.Reason`, binding handling for untextured materials). The release code at `d288e77` is 1.1. Non-blocking for release; the workspace index is not a release file and Agent 2 loads whatever index is present.

### 2.7 Not recomputed by me

- The 7 runtime-traced mappings themselves. I confirmed the two Rusty mappings against the research doc and the archive hashes; the trace evidence is cited, not re-observed.
- Agent 1's `itemdt` stats/price values and weapon-kind classification (Attack 7 / price 150 for Copper Sword, etc.) beyond reading the data: I did not re-parse every `itemdt_*_t.nat` field. I did confirm all 268 weapons carry a weapon type with confidence `inferred`, all 676 equipment entities are not weapons with `WeaponType` null, and category is present on every equipment/item entity.

## 3. Agent 2's viewer integration (`d288e77`)

Automated runs: `scripts/Test-DqixMonsterSemanticViews.ps1` -> `PASS: 179 monster semantic view checks (synthetic ROM-free fixture)`, exit 0; `scripts/Test-DqixSemanticIndex.ps1` -> `PASS: 8 semantic index consumer contract checks`, exit 0. Both are synthetic. Agent 2 reports the work as automated only with no GUI view; I did not look at the UI either.

Static reading:
- **Monster totals unchanged**: `DqixMonsterPage.cs` now counts only `EntityType == monster` in the status line and the "x of y monsters" total. Mixed index with equipment/items changes no monster number. The 179 synthetic checks include "Monster page counts only monsters from the mixed index".
- **Unnamed shows the technical filename**: `FirstVerifiedName` only returns `verified` `in-game` names in the requested language; `EntityLabel` and `DisplayNames` return `TechnicalName` in every mode when none exists, and the page uses `index.EntityLabel`. `TechnicalName` extends to equipment/items: icon member, then first non-table resource filename, then entity id.
- **No inferred name replaces a real one**: names shown as friendly come only from `FirstVerifiedName`; inferred links appear only in the related list and carry their confidence label.
- **Sort/filter fields**: `SortFields` = Name, Category, WeaponType, ItemId, ModelAvailability, ModelGroup; filters = the same minus Name. Attack, Defense, Price, vocation and stat fields are not exposed. Missing metadata goes last in both directions (`CompareText`/`CompareNumber` return 1 for missing ascending and keep missing last descending; `NaturalCompare` treats empty as last). Note: the 1.1 index has no explicit "usable/sortable" marker; the exposed set is a fixed allow-list in Agent 2's code and every field in it is present on every equipment/item entity (category and item id always, WeaponType on all 268 weapons, ModelAvailability on all, ModelGroup falling back to the model filename stem). No sort reads a value that some equipment/item row lacks a recorded source for.
- **No asset decode during interaction**: the page touches only the loaded index. Its only file calls are the per-viewer view-state JSON read/write; asset opening goes through the viewer's `OpenEquipmentResource` -> existing `OpenMember(resourceId)` dispatch. Related navigation keeps the page selection; Back to Equipment restores the tab.
- **Monsters tab behaviour**: the Equipment & Items tab is appended after Monsters; `AllFilesPage.cs` only changes the entity label wording from "Monster …" to a generic label for non-monster entities.

Open limit: no manual GUI view of the new tab, no real-153 gate run on `d288e77` from this PC. The synthetic view checks and my static reading are not GUI verification.

## 4. Helper drift record (Agent 2 / suite)

- Current record matches the files as they stand: `scripts/Test-DqixHelperDrift.ps1` -> `PASS: 6 helper file(s) verified as single-source; 65 check(s). Record generated 2026-12-26.`, exit 0. Recorded SHA-256, bytes and lines of all six helpers equal the current `src/DqixDesktop` files.
- The two changed entries match real changes: `DqixResearchStore.cs` (`5b19a78c…`, commit `618836b` / merge `70b3e2c`, ExportJson field order) and `DqixTextureViewer.cs` (`8d7b31e6…`, commit `d288e77`, Equipment & Items tab). The other four helpers have no commit since `7a7ada0` and their records are unchanged.
- Tamper proof (my own runs on exports of `d288e77` in temp): appended a comment to `src/DqixDesktop/DqixResearchStore.cs` -> `FAIL: the single source changed for DqixResearchStore.cs; update the record with -EmitBaseline after review`, exit 1. Unchanged export -> PASS, exit 0. The record does not hide a real source change.
- **Defect (owner: suite, `scripts/Test-DqixHelperDrift.ps1` line 46)**: `$rootPath = Join-Path $PSScriptRoot $pair` resolves to `scripts\<file>`, not the repo root. A loose copy placed in `scripts\` is caught (exit 1), but a loose copy restored at the repo root is **not** caught: I copied `DqixTextureViewer.cs` to the repo root of an export and the suite printed PASS, exit 0. The original loose copies were at the repo root at `ea59b806`. Pre-existing guard gap, not caused by the record change and not hiding the changed files; non-blocking for this release, fix to `Join-Path (Split-Path -Parent $PSScriptRoot) $pair` or `Join-Path $PSScriptRoot '..'`.

## 5. Findings summary

| # | Owner | Finding | Blocks release |
| --- | --- | --- | --- |
| 1 | Agent 1 | Doc says 949 verified equipment rows; data has 960 (944 + 5 model + 11 texture) | No (doc only) |
| 2 | Agent 1 | Doc hashes `576280c5…` / `886d8107…` not reproducible (timestamp inside files; workspace 1.1 output overwritten by an uncommitted 1.2 run) | No (release code is 1.1; rebuild passes all counts and Agent 1's own 42,511 checks) |
| 3 | Suite | `Test-DqixHelperDrift.ps1` line 46 checks `scripts\` instead of the repo root, so a restored loose root copy passes | No (pre-existing; fix recommended) |
| 4 | Agent 2 | No GUI view; synthetic + static only; no explicit usable-field marker in the index | No (limit, recorded) |

## 6. Reproduce

```bash
T=$(mktemp -d); mkdir -p "$T/rel" "$T/idx"
git archive d288e77 | tar -x -C "$T/rel"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4CiGateAudit.ps1 -ReleaseRoot "$T/rel" -WorkRoot "$T/audit" -OutLog "$T/audit.log"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 -Root "$PWD" -TestRoot "$T/reg"
WS='C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'
INV='C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Build-DqixSemanticIndex.ps1 -Workspace "$WS" -InventoryPath "$INV" -Out "$(cygpath -w "$T/idx")"
py tests/agent4/Verify-Agent4EquipmentItemIndex.py "$(cygpath -w "$T/idx")" "$WS" "$INV"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent1/Verify-DqixEquipmentItemSemanticIndex.ps1 -IndexDir "$(cygpath -w "$T/idx")"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-DqixHelperDrift.ps1
```
