# Worker plan: close palette proof and reach release

**Prepared:** 2026-10-22  
**Purpose:** Handoff plan for a coding/research worker with limited owner interaction.  
**Authority boundary:** This plan authorizes investigation, tests, candidate code and
release preparation only. It does **not** authorize changing a context to
`proven-game-colors`, publishing a build, tagging a release, or uploading game-derived
images. Obtain explicit owner approval at the gates marked **OWNER DECISION**.

## 0. Read first / preserve state

1. Read `docs/workbench/RELEASE-GATES-2026-10-22.md`,
   `docs/workbench/execution-2026-10-20/font-symbol-integration-2026-10-21.md`,
   `docs/workbench/FONT_SYMBOL_ROM_PRODUCERS.md`, and the independent review pasted
   into the handoff conversation dated 2026-10-22.
2. Treat the working tree as owner work. Run `git status --short` and preserve all
   modified/untracked files. Do not reset, clean, mass-format, rebase, or rewrite
   history. Do not overwrite the identified clean bundle/checkpoint/evidence.
3. Do not copy ROMs, unpacked code, game imagery, private evidence packages, or
   private proof folders into a release bundle, public repository, issue, or upload.
   Local evidence outputs may contain paths/assets; keep them private and report
   hashes/counts rather than attaching them.
4. Current accepted baseline (must remain unchanged until review):
   - Runtime release-manifest SHA256:
     `82F61FD7F175C450A3EF09EAB5231BEAD9AA33D292D0110ED3FD6FB2B7548C96`
   - Clean-room checkpoint SHA256:
     `C1BCDA11308A75E366A118483B0DD614EDE2482F6CAB4E5A701AC97085A9A86D`
   - ROM: exact reviewed USA image, SHA256
     `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
   - Fresh clean-room result: 15,961 assets, 20,954 occurrences, 1,446 sprite
     sources, 268 maps, 539 font entries, 53 symbol identities; actual launcher
     passed, no game assets published.
   - Performance: all configured budgets passed on this exact candidate (details in
     `RELEASE-GATES-2026-10-22.md`).
   - Manual packet: `%LOCALAPPDATA%\Temp\opencode\rv-20261022\Open-Review.cmd`;
     **interim only**, because it contains candidate-only palette contexts.

## 1. Separate the gates; do not collapse them

There are three independent acceptance outcomes:

1. **Bounded static palette proof**: original code/data establish a narrowly scoped
   loaded-context palette chain. This is not live execution or all-state coverage.
2. **Owner release-scope decision**: owner has already decided that candidate-only
   symbol palettes are insufficient for v1; proven game-color contexts are required.
   The worker must not revisit or silently weaken this decision.
3. **Release acceptance**: after approved proof is integrated, rerun clean-room,
   package integrity, performance and a new owner visual/DPI review on the final
   identified bytes. Passing one gate never substitutes for another.

Current anchor replay (`palette-candidate-audit-20261022`) is **not** the complete
static proof: it checks 15 selected native anchors and matches all 21 generated
candidate palette fingerprints. It authorizes **zero** promotions.

## 2. Phase A — Build the complete read-only native certificate

### 2.1 Establish a reproducible analysis environment

- Use the exact ROM SHA above and its original extracted ARM9 (including 12-byte
  Nitro footer), `y9.bin`, and FAT overlays. Recompute and record each hash before
  analysis. Do not trust only the existing `UNPACKED` tree or a previously authored
  summary.
- Decode ARM9/overlays with a reviewed, bounds-checked decoder; verify decoded output
  lengths against overlay records. If using Capstone for analysis, install it only
  under an approved task-local temp directory and pin its version; do not make the
  application depend on it.
- Pin exact original-ROM file IDs, offsets, lengths, and hashes for resource roots
  and PAC members. Reject duplicate/ambiguous member names and unreviewed ROM hashes.
- Keep output metadata-only: addresses, words, source IDs, hashes, interval bounds,
  predicate results and limits. Do not write raw code/ROM/image payloads to reports.

### 2.2 Close the OAM-construction blocker first

Review full `0x020B0A1C` (`0x364` bytes; decoded ARM9) and its caller at
`0x0205AC40` through the subsequent signed override and draw setup.

- Independently establish the function entry/size/return and every path controlled
  by the caller parameters. Explain the relevant affine/transform branches instead
  of assuming that the normal NCER path is selected.
- In particular prove for the eight approved battle cells and menu cursor42 that
  native NCER attr2 is copied into the constructed destination object and not
  overwritten by affine mapping, scaling, translation, matrix, or exit branches.
- Verify the signed-byte load at `0x0205AD58`, the negative bypass at
  `0x0205AD80/84`, and the positive override writes at `0x0205AD98–0x0205ADA4`.
  Confirm no intervening call can change `+0x25` or alias the selected object.
- Record the helper's exact code hash/range and relevant store instructions, but do
  not use a hash alone as the argument. A review note should state why each store
  does or does not touch the attr2 palette field.
- Check related helpers such as `0x0205AED0`, `0x0205AF38` and their callees for
  aliasing/writes to the approved records. The prior reviewer specifically noted
  that patch helpers must be shown not to alias selected cells.

**Stop condition:** if constructor semantics, caller arguments, or a relevant callee
cannot be bounded, retain candidate status and report the exact unresolved path.

### 2.3 Close the main-menu chain (13 contexts)

Bound the narrow path that renders `windata3-v000…v012` as main-menu cursor42:

- Original `obj_tm.gp2` → unique `obj_tm_en.pac` → unique `obj_topmenu.NCER`,
  `obj_topmenu.NCGR`, `obj_topmenu.NCLR`; verify the exact member bytes against the
  original ROM. Verify NCLR format4bpp/nonextended, PLTT slot and PCMP mapping to
  logical bank7, exact 32-byte palette slice, and RGB555 interpretation.
- Independently review loader state/ownership: overlay2 resource request at
  `0x0216CED4/0x0216CEE8`, renderer creation at `0x0215624C`, resource dispatch,
  initialization, skill-menu handoff (`0x02168D54`), and main engine state.
- Review complete PLTT/PCMP transfer path, not just branch
  `0x0205A62C -> 0x0205AB78` / `0x0205AC18 -> 0x020B08B8`. Establish selected stored
  palette slot, format, upload base, PCMP logical bank and exact destination words.
  Public pinned references include `SetupChunksAndDispatch_0205ab78.cpp`,
  `func_020b08b8.cpp`, and `src/System/LoadToVRAM.cpp`.
- Verify NCER cell42 is exactly one ordinary mapping-0 OAM object, selector219,
  attr2 bank7, and its constructed OAM record retains that bank when signed override
  is -1.
- Verify tile path through `GetArrayElement02184338`, registration
  `{cell42, shift5}` at `0x02187DA4`, accessor at `0x020421B0`, and upload from
  `0x02185CC0`: source offset16 in `windata3.bncg`, 92 native tiles, tile start
  `40+4*v`, four consecutive 32-byte tiles, exactly128 bytes, selector destination
  `219*32 = 7008` bytes. Verify all `v=0..12` arithmetic and source/destination
  ranges. These checks establish source-slot identities, not vocation semantic names
  or actual gameplay reachability of every value.
- Cover every relevant caller/branch and prove the reviewed cell/record owns the
  substituted tile data. Preserve limits: loaded main-menu context only; not skill
  cursor32, fades, blending, sub-engine, later replacement or global absence of
  writes.

### 2.4 Close the battle chain (8 contexts)

Bound precisely cells21,22,23,24,26,27,28,29 in the USA English battle renderer:

- Original `obj_bt3.gp2` → unique `obj_bt3_en.pac` → native NCER/NCGR/NCLR. Verify
  original-ROM/FAT/GPC identity, mapping2/4bpp/nonlinear/non-VRAM-transfer NCGR,
  cell geometry, selector banks, NCLR/PCMP logical-bank mapping and palette bytes.
- Verify renderer ownership and engine: overlay0 state4 path, renderer at parent
  `+0x11C`, sub-engine flag at `+0x50`, sub standard-OBJ base and English resource
  name/member; cover initialization and resource dispatch. Do not infer engine only
  from context text.
- Review PLTT/PCMP path to the **sub standard OBJ** destination. Establish each
  selected bank's exact byte range: bank11 `0x05000760..77F`, bank12
  `0x05000780..79F`, bank13 `0x050007A0..7BF`, bank15 `0x050007E0..7FF`.
  Explain the excluded bank14 range `0x050007C0..7DF`.
- Verify actual native status-table gates, table-to-cell selector and `+0x22` as
  first OAM object (not palette). Verify writes to `+0x22` and priority `+0x26`,
  while `+0x25` remains signed -1, and verify attr2 survives OAM construction.
  Include the cell31 alternate path and selection/state conditions in the scope.
- Audit post-upload helpers/patches in execution order. Establish non-aliasing for
  selected records. Verify bank14 bulk write `[0x1C0,0x1E0)` and index9/11 patches
  (`0x1D2/0x1D6`) are disjoint from approved banks. Resolve the prior proof's explicit
  unresolved caller-order caveat for object `+0x22/+0x24`; do not claim “no selected
  bank write” from a list of known patches alone.
- Preserve limits: eight cells only; no cell25/bank14, cell31, dynamic HP contexts,
  semantic labels (including “death”), fade/blending proof, all battle states or
  live-frame claim.

### 2.5 The certificate format and fail-closed tests

Create a public local verifier whose output binds proof predicates to the exact ROM,
extraction, native code, resource members, layout, palette slices and package entries.
It may replay a completed human-reviewed static argument without full symbolic
execution, but MUST NOT merely hash ranges and repeat an unreviewed interpretation.
Use source IDs/relative paths and hashes; no absolute developer paths/private tree
dependencies. No decomp checkout/network is needed at end-user run if the reviewed
predicate manifest/source metadata is shipped and original native bytes are present.

Mutation tests must alter each reviewed range, literal, call target, table entry,
PLTT/PCMP slot/destination, NCER mapping/selector/attr2, OAM constructor input/output,
signed override, call ordering, and write interval; each mutation must refuse proof.
Also test missing/truncated overlay, unsupported branches/callees, duplicate archive
members, unsupported engine/mode and changed ROM. Verify exactly21 bounded proofs;
all remaining entries and unreviewed contexts remain candidates/unresolved. Ensure
false/missing evidence can never set proven status and that a package/file rename or
rehashed manifest does not bypass its external checkpoint pin.

**Never bundle the game-derived palette images or private proof artifacts.** If the
approved proof changes schema/manifest status, update the producer/pin contract and
produce new local packages from ROM; candidate hashes are not proof receipts.

## 3. Independent review and owner authorization

1. Have a reviewer other than the implementation author inspect the complete native
   chain certificate and mutation tests. The previously authorized read-only review
   is already complete; it did **not** approve promotion. Obtain a fresh review of the
   completed implementation, not just the historical findings.
2. Provide the reviewer a metadata-only packet: exact source/native hashes, address
   ranges, relevant instruction words, flow/dataflow explanation, palette/bank
   table, temporal write boundaries, test results and stated exclusions. Do not send
   ROM files, PNGs, whole overlays, private cache/project dumps or owner paths.
3. Ask explicitly whether each exact context is justified as a **bounded static
   loaded-context palette**. Keep `RuntimeObserved=false`; do not imply live display
   verification.
4. **OWNER DECISION:** present the review result and request explicit permission to
   promote exactly the approved contexts. Do not infer permission from an approval
   report or from this plan. If any context lacks proof, leave it candidate.

## 4. Integrate only approved proofs

After explicit owner authorization:

1. Update symbol manifest schema/predicates and startup verification to require the
   exact certificate/evidence hashes. Preserve the external checkpoint pin and fail
   closed on unknown/missing certificate versions.
2. Change statuses only for explicitly approved contexts. Do not promote all entries
   or palettes based on package-wide flags. Preserve separate candidate contexts and
   limits in UI, tooltips, details, search, exports and documentation.
3. Add audit and mutation tests to `Test-DqixPublicReadiness.ps1` only if they are
   ROM-free. The original-ROM proof integration remains an opt-in local-ROM suite;
   never expose game imagery in CI output/artifacts.
4. Review preview/export metadata so “proven” refers only to the exact bounded
   static loaded context; no native replacement readiness, semantic identity,
   universal usage or live rendering claim.

## 5. Rebuild and rerun all gates on final bytes

The existing candidate's green results do not transfer after edits. On a fresh,
identified binary code bundle and clean data root:

1. Run all ROM-free readiness suites and resource/certificate mutation tests.
2. Run fresh uninterrupted ROM-to-checkpoint preparation and actual launcher
   validation. Require receipt/source hash binding, nonempty catalog, fonts, exact
   approved symbols, and absence of copied game data from app bundle.
3. Run the packaged Fonts/Symbols actual-control probe, including preview/export and
   proof status presentation. Verify checkpoint/manifest pins, relocation and source
   tamper refusals.
4. Rerun unchanged performance budgets against the exact final manifest/checkpoint.
   Do not clear/replace prior performance evidence, relax limits, or discard samples.
5. Build a new owner-review packet pinned to final manifest/checkpoint. Request
   hands-on UI, keyboard, 150%/200% real DPI, sprite speed, model viewport, scene,
   research and cancel-close results. Record Pass/Fail/Skipped honestly. If results
   trigger changes, start again at item1 for changed bytes.
6. Complete source license/dependency notices, allowlist/file-set audit, secret/path
   scan, README/release notes/version, and ensure generated ROM assets/private proof
   files are excluded. Review the actual ZIP listing and SHA256.
7. **OWNER DECISION:** request explicit release approval. Until granted, do not tag,
   upload, publish, or claim “release ready.”

## 6. Stop conditions

Stop and report a blocker (do not improvise a pass) if:

- Exact reviewed ROM/native bytes differ or any in-path native helper remains
  uninterpreted/unchecked.
- Complete engine/upload/PCMP/attr2/draw ownership or post-upload write boundaries
  cannot be proved for a context.
- A test would require bundling game data, relying on private absolute paths, or
  calling a pixel hash “consumer proof.”
- An owner/reviewer decision is ambiguous, manual/DPI feedback is missing, or any
  changed final byte lacks its renewed applicable gates.

## 7. Current final disposition

Performance is PASS for the existing candidate. The review packet is ready and its
13 safety tests pass; it is **interim** until proven palette contexts are integrated.
Original-ROM anchor replay matches 21 candidate palette fingerprints, but independent
review found incomplete consumer-chain proof; no contexts were promoted. **Not ready
for publication.** The next worker deliverable is a complete metadata-only static
certificate + mutation suite and fresh independent review, not a new release ZIP.
