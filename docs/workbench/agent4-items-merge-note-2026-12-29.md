# Agent 4 items branch merge note (2026-12-29)

Branch: `work/agent4-items-2026-12-29` at `a34d808`. Test merge into release head `c1159e9`
in a separate worktree: clean, no conflicts (`0b24f151f8b6d0197795580c61114d0a57f26648`, not pushed).
Full ROM-free gate on the test merge: declared 156; passed 144; failed 0; skipped 12 (15 skip
reports, all on the allowlist); policy PASS; exit 0.

## What the branch changes

It records the verified USA item, recipe, shop and alchemy tables, fixes the sell-price rule to
the raw `+0x06` word (18/18 price proofs), adds semantic action coverage, classifies equipment
and tool archive asset roles, and verifies tool icon coverage including the two absent sprites
(`d_i125.spr`, `d_i126.spr`).

Files changed against `c1159e9` (10):
- `data/items-recipes/item-recipes-index.json` (new)
- `docs/specs/item-prices.md`
- `docs/specs/items-table.md`
- `docs/specs/item-recipes-verified-2026-12-29.md` (new)
- `docs/workbench/shell-acceptance-2026-12-29.md` (new)
- `src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs`
- `tests/tables/itemprices/DqixItemPrices.cs`
- `tests/tables/itemsrecipes/DqixItemRecipeIndex.cs` (new)
- `tests/tables/itemsrecipes/Invoke-DqixItemRecipeIndex.ps1` (new)
- `tests/tables/itemsrecipes/Invoke-DqixSemanticActionsRegression.ps1` (new)

## What Jay's answer changes

Jay's answer changes only the sell-price rule and nothing else. If he rejects the verified
`+0x06` sell-price rule, only that rule and the values/docs/assertions that state it need to
change. If he accepts it, no change is needed. No item, recipe, shop, alchemy, equipment, tool,
icon, index-schema or shell finding depends on his answer.

## Free space

C: free before the gate: 2,195,431,424 B. After the gate: 1,754,066,944 B. Lowest sample during
the gate: 1,733,431,296 B, above the 1 GB stop threshold.

Merge to release remains on hold until Jay answers the sell-price question.
