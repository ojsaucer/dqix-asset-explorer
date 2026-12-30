# ACCEPTANCE.md — DQIX Asset Explorer: product requirements and acceptance

## Product requirements
One portable Windows exe, no required outside tools. It must: find and represent every supported
ROM resource; browse, preview, inspect, play back and export; run single and batch export safely;
avoid corruption and wrong resource choice; prepare a ROM automatically; reuse valid prepared
workspaces; stay responsive. Keep requirements at the level of whole entities: complete monsters,
assembled characters, animations, environments. Do not turn asset browsing into a game engine.

## Versioned coverage baselines
Baselines are versioned and evidence-backed, not frozen counts. Reference values (2026-12-30):
- 104,031 inventory occurrences
- 96,568 non-gap resource occurrences
- 96,318 applicable resource occurrences
- 250 verified empty placeholders
- 7,463 accounted-for physical ROM regions
- 438 monster profiles
- 8,804 model contexts
- 669 map areas

Keep resource identities, relationships and capabilities. Evidence may correct, reclassify or
deduplicate a baseline. Each change must: name affected resources; state the cause; keep original
provenance; show that old supported resources stay reachable; update coverage math and tests.
Never hide a real discovery to keep an old number. Measure discovery, classification, resource
understanding, raw export integrity, applicable preview, applicable converted export, visual
fidelity, semantic links and real GUI verification as separate numbers. Never inflate coverage
with placeholders, generic readers, wrong denominators or guesses.

## Texture and material accuracy
- The 2026-12-17 pink cohort (117 models, 183 parts) is kept as a permanent regression record.
  Work to reduce unexplained cases using native evidence. Track: original, resolved, remaining,
  newly found, and intentional untextured geometry. Goal: zero unexplained material failures.
- Approved rule (2026-12-30): with no TEX0, use NSBTX banks in the model's own container only.
  Exact texture and palette names are required, and exactly one bank must match. Keep the ten-bank
  limit. Tag these rows as rule-chosen in provenance.
- No guessed names, no far-away single-copy textures, no cross-area texture without proof on the
  ROM, no appearance "fixed" by inventing a material link.

## Thumbnails
Accepted and feature-frozen. No more thumbnail optimization, redesign or research unless Jay
asks. Allowed: regression fixes, compatibility with Avalonia and Linux, shared-infrastructure
changes, cache integrity fixes. Keep accepted thumbnail behaviour; avoid needless regeneration.

## Exports
"Converted export" means any file type written to a format a separate third-party editor opens
(MIDI to `.mid`). Raw byte copies are a separate thing. Exports must check with independent tools
(Blender for GLB) and keep raw export integrity. Alpha-disabled overrides never go into exports.

## Parity and no silent loss
The legacy app is the migration baseline. Keep the parity matrix current. Labels: implemented,
integrated, runtime verified, partially supported, unverified, blocked, explicitly deferred.
Functionality stays reachable in the legacy app until its replacement is verified in Avalonia.
Never quietly remove or downgrade a function to ease migration. Disabled controls say why.

## Acceptance workflow for the runnable exe
Monster: open a prepared workspace; search Slime; pick its verified profile; show its textured
model; Stand plays automatically; rotate and zoom; click an attack; it returns to Stand by itself;
test pause, restart, scrub and speed; switch model during playback; show verified stats; export a
textured GLB; check it in Blender.
Map: open the map library; pick F02 or another verified area; load the real textured scene; orbit,
pan and zoom smoothly; show the active backend; switch area without a freeze; return to the first
area and show resource reuse; export and check the scene independently.
Test the compiled app. No simulate-only demos or placeholders count.

## Performance targets (i7-9750H, RTX 2060, 16 GB)
Launch under 3 s. Workspace reopen under 5 s. Search under 100 ms. Category switch under 300 ms.
Cached model open under 500 ms. First 30 cold thumbnails under 5 s. First 30 cached thumbnails
under 250 ms. Playback 60 FPS. Normal map 60 FPS. Complex map at least 30 FPS. Background UI
stalls under 100 ms. Measure what the user actually sees. Report misses honestly. Do not hold the
exe back only for stretch targets.

## Optimizing
Before a real optimization: baseline, profile the real workflow, name the top cost, set the
expected gain. After: repeat under like conditions; record hardware, commit, workload, resolution
and cache state; compare equal output and visual quality. Prefer removing needless or repeated
work, non-blocking UI, reuse, fewer allocations, good concurrency. Never tune a fake benchmark.
No repeat benchmarks without a change or a real question.

## Release
Gate must pass, or every remaining failure is listed by name. Record exe provenance: commit,
SHA-256, version. List skipped suites and their reasons. No public release without Jay's yes.
Version stays 0.8.0 until Jay changes it.
