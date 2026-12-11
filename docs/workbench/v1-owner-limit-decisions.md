# Four V1.0 limits: the owner's decisions

Agent 04, 2026-12-11. Branch `csharp-migration`.
**The owner answered on 2026-12-11. All four are active work now. None is a waiver, and none is
called an approved limit.** Each item names one owner and the evidence that will close it.

---

## Decision 1 - material associations are not waived

**Owner:** Agent 02. **State:** active, L28.

The 4,510 models with no material record stay a defect. The owner does not accept them as a limit.
Agent 02 now researches how the game really binds a texture to a model and must deliver:

- a language-independent specification of the binding, written from loader evidence;
- one reproducible case: a named model, its named texture, and the step that proves the pair;
- no fabricated weights and no guessed pairings.

The 8,738 export refusals attributed to skin expressions are the same work: find the real cause
before any export count moves.

**Closes when:** the specification exists, at least one case is proved on our ROM, and the model
corpus is rerun with the refusal reasons recounted.

---

## Decision 2 - 39% unidentified is not accepted

**Owner:** Agent 03. **State:** active, L27 and L29.

Step one is the known classification omissions, `NARC` (1,195 files) first. Step two groups the
rest by extension, signature, compression, ancestry and structure, biggest family first. Step three
reconciles the numbers with our older coverage statistics. A published percentage needs a
reconciled denominator.

**Closes when:** the census rule has no known omission, every remaining family is grouped and
counted, and the coverage page reconciles with the census.

---

## Decision 3 - sound effects ship in V1.0

**Owner:** Agent 03. **State:** active, L30.

All 1,900 used SSAR entries (819 `se_norm`, 1,081 `se_btl`) must be accessible, playable and
exportable where the data allows. A refusal must name its reason.

**Closes when:** the Audio viewer plays and exports a proved sample, the refusals are counted by
reason, and a ROM-free suite covers the entry path with a synthetic SSAR.

---

## Decision 4 - clean room approved

**Owner:** Agent 01 with Agent 04. **State:** active, L24 and L31.

The owner approved **one** fresh preparation from the ROM into a new folder. That folder becomes
the clean-room workspace for Phase D. Everything else in the clean room (`Test-DqixCleanRoom.ps1`)
keeps its own approval rule.

One preparation runs now: `C:\Users\johnn\Desktop\v1-acceptance\ws-clean`, started
2026-12-11 01:49, ROM `v1-acceptance\rom\dqix.nds`. Nothing outside that folder is written.

**Closes when:** every viewer, export, dependency, portability and performance requirement is
checked in that workspace, and the receipt is in the dossier.

---

## Workspace blocker L26: the owner's rule

Do **not** relax `CheckpointLocator`. Agent 01 makes `-Prepare` write the activation pointer
(`prepared-workspace.json`) for every completed build, so a build whose own receipt says complete
is accepted. A relaxation would hide the defect: the missing pointer is a real write that never
happened.
