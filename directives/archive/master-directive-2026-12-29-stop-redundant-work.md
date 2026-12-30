# MASTER DIRECTIVE — Stop Redundant Work & Complete Integration

Received 2026-12-29 16:08 (Jay, Freebuff Android app). Project: DQIX Asset Explorer. Priority: P0.
Agents: 4. Integration baseline: ba18be78 or latest integrated descendant.

## 1. Primary objective
Deliver a functional, integrated Avalonia application using existing native decoding, rendering, semantic databases and export capabilities. Execution over research, planning, benchmarks and audits.

## 2. Immediate stop-work rules
Suspend:
- additional general architecture and readiness audits
- repeated ownership and merge-planning documents
- redundant performance benchmarks without relevant code changes
- unnecessary full database regeneration
- independent full-suite validation by multiple agents
- cosmetic improvements to the legacy Windows interface
- new feature expansion unrelated to integration
- repeated documentation of previously established blockers

Documentation records meaningful implementation changes, newly discovered defects and verified outcomes. Do not spend a cycle on reports without advancing implementation or resolving a concrete blocker.

## 3. Master agent — Execute the integration
- Merge order: 1 Agent 3 (Avalonia), 2 Agent 2 (GPU rendering), 3 Agent 1 (native decoding), 4 Agent 4 (items and semantic relationships).
- No further merge-readiness audit.
- Resolve known conflicts directly with the responsible agents, especially DqixModelPreview.cs and DqixModelRaster.cs.
- Focused compilation and regression checks after each integration step; one coordinated full validation gate on the combined result.
- Preserve the existing Windows app and all working functionality throughout migration.
- Restore GitLab runner availability where possible; continue local validation when CI is unavailable.

## 4. Mandatory testing policy
Exclusive coordination for expensive operations:
- Source development: parallel
- Component compilation: parallel where resources permit
- Focused regression tests: individual agents
- Full validation gate: one designated owner
- Full ROM preparation: exclusive
- Full coverage regeneration: exclusive
- Performance benchmarks: exclusive quiet-machine window
- Release packaging: Master agent

Use a shared machine-wide lock or equivalent across worktrees for expensive operations. Investigate both recent "Unable to remove the file to be replaced" failures under isolated conditions; decide contention or genuine file-lifecycle defect from evidence, not assumption. Centralize test registration and derive expected counts from a canonical registry; keep protection against deleted tests and unauthorized skips; eliminate manual suite-count constants where possible.

## 5. Agent 1 — Correct comparison methodology and integrate native decoding
Immediate: investigate potentially invalid pixel comparisons.
- Full candidate comparison reported 21,127 Apicula outputs, 21,136 native outputs, 7,226 pixel-identical, 13,901 pixel-different, 9 additional native outputs.
- CandidateStage.cs generates sequential filenames; Measure-DqixFullCandidateStage.ps1 compares relative filenames. Additional or reordered outputs shift filenames and create false mismatches.
Steps: match outputs by stable original resource identity (archive path, member identity, texture identity, palette identity, decoding parameters); preserve multiplicity; compare decoded pixel hashes independent of generated filenames; find the first ordering divergence; classify mismatches as reordered, additional valid outputs, missing, or genuine defects; reuse retained output dirs and manifests; do not regenerate the pipeline unless evidence is unavailable.
Native integration: connect native geometry, material, texture and animation readers to the shared application core; expose decoded resources to the Avalonia renderer and exporters; remove unconditional Apicula requirements from native operations; verified per-resource fallback; preserve cache and workspace compatibility; prioritize the complete Slime workflow.
Do not remove Apicula from distribution until native compatibility is established.
Deliverable: corrected comparison results and a working shared native resource-loading implementation consumed by the integrated app.

## 6. Agent 2 — Real-world GPU integration and scene-loading performance
F02 measurements: GPU cold 12.69 s, software cold 8.63 s, GPU scene loading 10.68 s, GPU warm redraw 236.53 ms, software warm redraw 70.38 ms (before resident-scene change).
Priorities: measure the resident-scene change once under controlled conditions; find remaining scene-loading bottlenecks; reuse decoded geometry and textures across repeated scene instances; preserve resident GPU buffers, textures, shaders, contexts; cut intermediate conversions; minimize CPU/GPU sync and frame readback; connect the renderer to the actual Avalonia viewport; keep software fallback.
Coordinate with Agent 1 (decoded resource consumption) and Agent 3 (viewport presentation). Prioritize first-frame latency, camera responsiveness, animation playback. No offscreen-FPS chasing while interactive performance is open. Keep foreground-aware visual verification; whole-image similarity alone is not enough.
Deliverable: working textured model viewport and interactive map path in Avalonia, with measured before-and-after application performance.

## 7. Agent 3 — Make Avalonia functional
Avalonia is the primary integration target. Finish the existing merge and connect production functionality, in order:
1. open an existing prepared workspace
2. connect the verified monster database
3. search and select monsters by in-game name
4. display actual textured 3D models through Agent 2's renderer
5. camera rotate, zoom, pan, focus, reset
6. animation select, playback, pause, loop, scrub
7. verified gameplay statistics
8. related-resource navigation
9. functional GLB export
10. interactive map viewing
Reuse existing production services; no duplicate parsing, rendering, export or semantic logic inside Avalonia. Preserve approved visual direction and custom icon; defer cosmetic refinement until the primary workflow works. Then restore the rest: audio, movies, textures, batch exports, specialized viewers.
Deliverable: runnable Avalonia app showing real connected functionality from asset selection through export.

## 8. Agent 4 — Integrated QA and Linux execution
Transition from auditing to implementation and verification:
- integrate items, equipment, recipes, shops and alchemy into the app
- connect verified semantic datasets to shared application services
- maintain the existing feature-parity matrix
- resolve actual integration defects
- coordinate exclusive full-suite validation
- investigate GitLab runner availability
- execute the Linux readiness plan: attempt a real Avalonia Linux build and launch; resolve compiler, dependency and runtime errors
- no further general Linux compatibility audit
- use an available Linux runner, WSL or another authorized Linux environment
- validate exports through independent applications or readers
- keep the coverage baseline and flag regressions
Deliverable: verified integrated results, an actual Linux build outcome, resolved integration defects and a consolidated remaining-blocker list.

## 9. Mandatory milestone — the Slime demonstration
In one integrated Avalonia executable: open an existing prepared workspace; search "Slime"; select the verified monster profile; show its textured 3D model; rotate, zoom, inspect; select and play a verified animation; inspect gameplay statistics; navigate to related resources; export a textured GLB; import the GLB into Blender and verify geometry, textures and animation data.
No placeholders, simulated interactions, cached texture sheets in place of 3D previews, or disconnected demo programs. After it succeeds, expand across all 438 monster profiles and report exceptions individually; then equipment, characters, maps and the rest.

## 10. Secondary milestone — interactive map demonstration
Same app: open a verified 3D map; show correctly positioned textured geometry; navigate interactively; confirm GPU or software backend choice; reopen the map and show resource reuse; export the available textured scene; validate the export independently. Use F02 as the performance regression case.

## 11. Development efficiency rules
Before an expensive operation: what changed since the last measurement, what question will it answer, can existing evidence answer it, will it change a decision. If no, implement. On a dependency blocker, state the exact interface or change needed to the responsible agent and continue independent work. Do not repeat established findings; do not let tests, benchmarks or docs replace product development.

## 12. Reporting requirements
Concise. Each agent reports: functionality implemented; functionality integrated; defects resolved; tests actually executed; measurable performance changes; remaining concrete blockers; next implementation task. Update the existing dashboard; no new overlapping status reports. Master distinguishes branch-only functionality from functionality in the integrated executable.

## 13. Definition of completion
Sprint complete when: all four branches safely integrated; Slime demonstration works end to end; interactive map viewing operational in Avalonia; sequential-filename comparison issue resolved and native decoding discrepancies classified; expensive testing coordinated; integrated validation gate executed; Linux build and runtime attempt produced verifiable results; existing asset coverage preserved; a runnable integrated Windows executable available for user testing.
Do not publish or rename the application to 1.0.
