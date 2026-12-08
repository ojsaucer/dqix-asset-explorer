# Remaining release gates — 2026-10-22

## Candidate identity

All acceptance below concerns release manifest SHA256
`82F61FD7F175C450A3EF09EAB5231BEAD9AA33D292D0110ED3FD6FB2B7548C96`
and fresh checkpoint
`C1BCDA11308A75E366A118483B0DD614EDE2482F6CAB4E5A701AC97085A9A86D`.
No runtime source/allowlist changes were made during this gate work. New review and
audit tools are source-checkout utilities, not additions to that frozen bundle.

| Gate | Status |
|---|---|
| Uninterrupted ROM-to-checkpoint + actual packaged launcher, fonts/symbols | PASS; previous integration record |
| ROM-free release regression | PASS, 20 suites; previous integration record |
| Final-byte performance | PASS, four samples and all unchanged configured budgets |
| Owner visual/keyboard/animation/resize/research acceptance | Pending hands-on results for the identified build |
| Real Windows 150% / 200% display scale | Pending hands-on results; simulated font scaling is not acceptance |
| Runtime-proven symbol palettes | Not approved; original-ROM anchor replay completed, independent chain review still required |
| Release scope | Owner requires proven game-color contexts; candidate-only v1 rejected |
| Version/tag/publication | Final publication review pending; nothing published |

## Performance gate closed

`Measure-DqixCandidatePerformance.ps1` ran against the completed clean-room app/data
with one cold application-cache sample and three warm samples, no profiling or
navigation-only shortcut, no budget changes or discarded samples.

| Budget | Observed | Limit |
|---|---:|---:|
| Cold first useful | 21,961.6 ms | 60,000 ms |
| Warm first useful | 20,189.7 ms | 30,000 ms |
| Warm search | 308.132 ms | 500 ms |
| Native preview | 42.595 ms | 250 ms |
| Map preview | 83.637 ms | 250 ms |
| UI heartbeat p95 / max | 92.694 / 229.261 ms | 200 / 1,000 ms |
| First model available | 41,669.28 ms | 180,000 ms |
| Warm peak working set | 322.6 MiB | 1,024 MiB |
| Startup cache | 151,659,947 bytes in all three warm cycles | no monotonic growth |

Local evidence: `%LOCALAPPDATA%\Temp\opencode\release-perf-20261022-results\performance.json`
and `release-perf-20261022.log`. OS disk cache and existing model cache were not
cleared. Measurement can populate the prepared workspace's disposable model cache.
It does not imply manual review or certify physical external-drive performance.

## Owner review packet ready

`New-DqixReleaseReviewPacket.ps1` creates a fresh, private review packet after checking
application hashes, exact code-bundle file set, validated checkpoint and resource
bindings. It copies no ROM/game assets. Generated launchers recheck all application
hashes and the checkpoint before opening the viewer, and use explicit fresh state
paths rather than triggering preparation or adopting existing research.
`Test-DqixReleaseReviewPacket.ps1` passed **13 safety checks** against the frozen
app/checkpoint: pinning, generated PowerShell syntax, explicit state, no copied game
assets, refusal of existing/overlapping/junction outputs and invalid checkpoints,
preservation of existing work and unchanged checkpoint bytes.

Current packet: `%LOCALAPPDATA%\Temp\opencode\rv-20261022\Open-Review.cmd`, with adjacent
`REVIEW.md`; build **release-review-20261022-005933**. It uses the clean byte-identical
`rf-56097d91` bundle and the completed fresh checkpoint. The already-used clean-room
app has normal reserved `DQIX_DATA` diagnostic files from launcher tests; those were
not deleted or treated as shipping assets, and the packet builder correctly refused
that populated tree's non-code file set. Actual review therefore uses the clean copy.

Report Pass/Fail/Skipped per row, real display settings, exact messages/actions and
screenshots of visual failures. Fonts and Symbols need search cleared before counting
539/53 rows. Symbols must retain candidate warnings. Do not infer a Pass from these
automated gates or copy the old manual review's results onto this build.

After the owner's proven-color scope decision below, this packet is an **interim UX
review** of the existing candidate-only build. Findings are useful for resolving
the earlier UI defects, but the final approved palette integration will require a
new pinned packet and an affected-feature recheck. Current performance results
likewise apply only to the existing bytes and must be renewed after runtime changes.

## Palette proof: stronger evidence, no silent admission

Added source-only tools:

- `DqixSymbolNativeAudit.cs`
- `Audit-DqixSymbolNativeBindings.ps1`
- `Test-DqixSymbolNativeAudit.ps1`

The audit holds the original ROM read-only, requires its exact reviewed USA SHA256,
checks original ARM9/Nitro footer and overlay/FAT identities, decodes native code,
and checks eight ARM call targets, five signed-override instruction anchors, two
loader literal references, resource strings, cursor/status tables and original
NCLR/PCMP banks. It needs no private proof package, pre-rendered image, decomp
checkout or network. Its JSON contains metadata/hashes, not ROM/code/image dumps.

Local run: `%LOCALAPPDATA%\Temp\opencode\palette-candidate-audit-20261022\native-palette-audit.json`.
**21 bounded contexts / 15 recorded instruction anchors** replayed; all **21**
palette fingerprints match the frozen candidate package: 13 main-menu vocation
contexts and eight sub-engine battle status contexts. Seven ROM-free synthetic
tests pass for signed branch/literal arithmetic, invalid opcodes and unreviewed-ROM
refusal. Original-ROM and checkpoint identities are retained in the report.

The result intentionally says `independent-chain-review-required`,
`GameColorAdmissionAuthorized=false`, `RuntimeObserved=false`, and
`PackageModified=false`. It replays the prior interpretation's byte identities and
selected anchors; it is not a new independent symbolic/dataflow proof. In particular:

1. Independently confirm renderer ownership, engine selection, upload destination,
   tile substitution and preservation of the signed -1 palette override along the
   complete relevant consumer path, not only the selected call/instruction anchors.
2. Retain narrow post-upload boundaries. Later palette writes, fades/blending and
   sub-engine substitutions are not globally ruled out. Bank14/cell25 is excluded
   from the reviewed battle slice; dynamic HP contexts are not covered.
3. Review and authorize any public admission recipe before changing context status
   or integrating proofs into first-run production. That would change runtime bytes
   and require renewed package/clean-room/performance acceptance.

**Owner decision (2026-10-22): require proven game-color contexts before release.**
Candidate-only v1 was explicitly rejected. The owner authorized a separate read-only
review agent to examine the complete native consumer-chain evidence and identify
gaps; this is not authorization to automatically promote palettes and does not replace
manual/DPI review. Release remains blocked on the review, proof integration and renewed
acceptance above. Pixel/byte matches alone are not approval or runtime proof.

### Independent chain-review findings (2026-10-22)

The independent reviewer recommends **no promotion yet** for either group. It
independently matched 1,843 menu instruction words and 2,006 battle instruction words
to code decoded from the original ROM and fetched the pinned public decomp sources.
This confirms that recorded words correspond to the ROM; it does not prove the
interpretation of the complete rendering path.

- Both chains call OAM constructor `0x020B0A1C`, called from `0x0205AD54`. Its native
  implementation is present in the decoded ARM9 (size `0x364`); the historical
  scripts omitted the function's instruction range. The caller's signed palette
  check follows at `0x0205AD58`. Skipping the later override alone was insufficient
  evidence that NCER attr2 survived construction. A focused read-only disassembly
  found the constructor copies attr2 at `0x020B0A94`; in the reviewed helper body,
  subsequent coordinate/OAM writes target attr0/attr1, not attr2. This is useful
  corroboration, not yet a committed full certificate covering all relevant paths.
- Main cursor registration/replacement arithmetic is credible and bounded: cell42,
  selector219, bytes at tile `40+4*v`, 128-byte copy and destination offset7008.
  The current audit constructs those identities rather than verifying every native
  accessor/replacement instruction. Full skill-menu renderer handoff and relevant
  helper ownership coverage remain open.
- Battle bank upload/PCMP interpretation is credible, and the `+0x22` first-object
  field is distinct from the signed palette override at `+0x25`. The public uploader
  establishes a path worth certifying, but the current audit checks only selected
  branch anchors, not engine/base/format/dataflow or complete record construction.
- Known palette patches are bounded and do not overlap the selected banks, but the
  full in-path temporal write inventory, helper non-aliasing and selected-draw gates
  need explicit review. Exclude battle bank14/cell25 and dynamic HP contexts.

Required next work is in the subagent review result supplied on 2026-10-22: pin and
review complete bounded code/table/literal ranges; establish renderer/engine ownership,
exact PLTT/PCMP destination, NCER preservation through the OAM constructor, replacement
tile transfer and draw reachability; and inventory every relevant write over the
specific post-upload interval. Add mutation tests that alter each predicate/callee and
fail closed. Only then request explicit owner authorization for exactly 21 contexts.

### Manual-review safety

`Test-DqixReleaseReviewPacket.ps1` passed **13 checks**. The packet rechecks every app
hash, pins the validated checkpoint/manifest, copies no game assets, refuses unsafe
destinations, and uses isolated selections/cache/project directories. As the current
bundle still contains only candidate palettes, its owner review is interim: useful
for remaining UI/keyboard/resize/DPI feedback, but palette acceptance and performance
must be rechecked against the eventual proven-color build. Do not call the current
packet a final release acceptance.

Integrity recheck after performance/audit work: **99 frozen application hashes,
98 unchanged allowlisted runtime source files, and the checkpoint pin all match**.
No candidate context status, source package, or frozen runtime code was modified.

All listed local reports/packets contain private paths or locally derived data;
review/redact before sharing. No source commit, tag, upload or public release occurred.

Worker handoff: `docs/workbench/WORKER-RELEASE-EXECUTION-PLAN-2026-10-22.md` gives
the ordered proof, review, integration, regression, manual and publication gates.
Next deliverable is a complete metadata-only native certificate plus mutation tests
and fresh independent review—not a release ZIP.
