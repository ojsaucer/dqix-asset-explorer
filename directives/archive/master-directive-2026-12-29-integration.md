# MASTER DIRECTIVE — Integration, Convergence & Cross-Platform Milestone
Received from Jay 2026-12-29 14:31 (America/Denver). Copy of his words.

Project: DQIX Asset Explorer
Priority: P0
Agents: 4
Integration branch: release/v1.0-integration

## 1. Primary objective
Produce the first functional, integrated build of the redesigned DQIX Asset Explorer: Avalonia interface, native decoding, GPU rendering, semantic databases and existing export functionality. Freeze unrelated feature expansion. Priority is integration. Preserve the existing Windows application as a functional reference throughout migration.

## 2. Immediate master-agent responsibilities
- Restore GitLab CI runner availability or establish equivalent local validation while blocked.
- Review all outstanding development branches.
- Identify overlapping files, incompatible interfaces, duplicated functionality.
- Establish shared contracts for catalog access, asset identities, decoded resources, rendering, playback, thumbnails, exporting.
- Assign exclusive file ownership.
- Establish a baseline of existing functionality and performance.
- Integrate completed work incrementally, validating after each merge. No massive untested merge.

## 3. Target architecture
Avalonia Application (Windows / Linux) -> Shared Application Services -> Native DQIX Resource Core -> Rendering / Thumbnails / Exporters; Rendering -> GPU / Software.
All consumers progressively share the same decoded asset representation. Avoid duplicating parsing, conversion, resource resolution or business logic between legacy app and Avalonia. Keep platform-specific functionality behind replaceable interfaces.

## 4. Agent assignments
AGENT 1 — Native resource core and Apicula independence
- Integrate existing native texture and resource-reference readers.
- Expose native model geometry, materials, textures, skeletons, animations through shared contracts.
- Direct consumption by renderer, thumbnail generator, exporters; replace unnecessary intermediate file conversions.
- Automatic per-resource Apicula fallback for supported native failures; record every fallback, reason, cost.
- Investigate the 25/40 thumbnail pixel discrepancies; compare UVs, vertex colours, draw states, rasterization.
- Measure complete preparation performance with equivalent workloads.
- Preserve workspace compatibility. Extract reusable parts from DqixModelResources.cs gradually.
Acceptance: native resources consumable without Apicula init; verified texture relationships intact; no unexplained coverage regression; native and fallback usage measurable; shared decoding compiles without Windows-only deps. Keep Apicula bundled until full replacement is proven.

AGENT 2 — GPU rendering and viewport integration
- Connect the OpenGL renderer to the redesigned interface.
- Efficient presentation directly into the viewport where supported; minimize GPU-to-CPU readback and sync.
- Keep geometry, textures resident on GPU; eliminate per-frame scene reconstruction.
- Continue native skeletal, material, UV and texture-pattern animation.
- Integrate interactive GPU map viewing; keep software fallback.
- Implement and validate the Linux OpenGL context backend.
- Correct blank geometry, collapsed poses, transparency, blending discrepancies.
- Use foreground-aware visual comparisons, silhouette overlap, bounding boxes, material-level validation. Whole-image pixel similarity alone is insufficient.
- Benchmark at 1280x720, 1920x1080 and maximized.
Targets (min / preferred): static model navigation 60 / 120 FPS; animated playback 60 / 120 FPS; ordinary map navigation 60 / 90 FPS; complex map navigation 30 / 60 FPS; cached model switching 250 / 100 ms; cached map switching 2 s / 1 s.
Report presented FPS, frame-time percentiles, resource loading, memory usage, interaction latency separately. Do not enable GPU rendering universally until each workload shows sufficient performance and accuracy.

AGENT 3 — Avalonia application and user experience
Transform the Avalonia shell into a functional application. Preserve the approved visual direction, layout, custom icon. Connect existing services over cosmetic refinement.
- ROM selection and workspace opening; preparation progress, cancellation, recovery; prepared-workspace support.
- Real 3D model and map viewports; native thumbnail services.
- Animation playback, scrubbing, speed controls.
- Search, filtering, sorting, navigation history; favorites and recent assets.
- Functional single and batch export; related-resource navigation; persistent preferences.
- Clear loading, empty, unsupported, failure states.
- Replace temporary texture-sheet previews with real rendered models where available.
- Connect verified in-game names, statistics, equipment, recipes, relationship data through shared services.
- Keep the interface responsive; preserve selection, camera, navigation context.
Acceptance: every enabled control does its advertised function; no simulated functionality or misleading placeholders; expensive processing off the UI thread; verify display scaling 100/125/150/200%; usable at 1366x768 and 1920x1080; screenshots and interaction evidence from the actual executable.

AGENT 4 — Integration QA, semantic data and cross-platform validation
- Integrate verified item, equipment, recipe, shop, alchemy datasets.
- Validate the 438 connected monster profiles against the app.
- Verify character assembly and equipment relationships.
- Maintain the canonical coverage ledger.
- Investigate remaining preview and converted-export gaps.
- Restore or independently verify CI; repeatable Windows and Linux build tests.
- Test real application interactions and output files; validate exports through independent readers and applications.
- Clean-workspace, restart, upgrade, interrupted-operation tests.
- Feature-parity matrix legacy Windows app vs Avalonia, each difference classified: implemented and verified / implemented but unverified / partially implemented / missing / intentionally deferred / blocked.
- Prevent existing functionality from silently disappearing.

## 5. Mandatory integrated demonstration (same Avalonia application)
Monster: open prepared workspace; search "Slime"; select verified profile; textured 3D model; rotate, zoom, pan, reset camera; select and play an animation; inspect verified stats; navigate to related resources; export textured GLB; import in Blender and verify.
Map: browse map library; select verified 3D area; load through integrated rendering service; navigate with hardware acceleration; inspect related resources; export textured scene; verify geometry, placement, materials externally.
Cross-platform: compile Avalonia app on Linux; launch without Windows-specific runtime deps; open compatible workspace; browse resources; render a supported model; perform a supported export; document remaining platform blockers.
Headless benchmark, successful compilation or isolated service test do not count as completion.

## 6. Performance and responsiveness targets
Launch <3 s; workspace reopen <5 s; search <100 ms; sort/filter <200 ms; category switch <300 ms; first visible cold thumbnail <500 ms; first 30 cold thumbnails <5 s; first 30 cached thumbnails <250 ms; complete cold thumbnail generation <10 min; complete warm sweep <30 s; UI stall during background processing <100 ms.
Reference machine: i7-9750H, RTX 2060, 16 GB RAM. Record machine load and cache conditions; repeat under comparable conditions; report missed targets honestly.

## 7. Coverage preservation
Reference inventory: 104,031 total resource occurrences; 96,568 non-gap; 96,318 applicable asset occurrences; 100% verified non-gap raw export; 94,690 recorded preview passes; 93,970 applicable common-format export passes; 8,804 model contexts; 669 3D map areas; 438 connected monster profiles.
Keep pursuing 100% applicable preview and export coverage. Keep discovery, raw extraction, metadata inspection, meaningful preview, converted export, visual fidelity separate. Never inflate coverage with placeholders, generic readers, blank renders or unverified output.

## 8. Coordination and development rules
- Master agent owns integration and shared contracts.
- Isolated branch or worktree per agent; no unauthorized edits to another agent's files.
- Shared interface changes coordinated before implementation.
- Integrate working components frequently.
- No competing implementations of the same service.
- Preserve workspace compatibility; avoid unnecessary database rebuilds.
- Persistent application-generated data stays in the user-selected workspace.
- Do not commit ROM-derived assets.
- Do not remove the legacy Windows app until replacement is verified.
- Do not publish, tag or rename to 1.0.
- If blocked by another agent's work, do independent tasks and state the exact required interface.

## 9. Dashboard requirements
Update the shared project dashboard after each meaningful cycle. Each agent reports: completed work; integrated vs branch-only; files changed and commits; measured performance before and after; coverage changes; verified functionality; remaining defects; dependencies on other agents; next actionable task.
Master maintains a consolidated view of Windows readiness, Linux readiness, native decoding independence, rendering fidelity, Avalonia feature parity, release blockers. No completion percentages without a defined denominator and supporting evidence.

## 10. Definition of success
Complete, real browsing, rendering and exporting workflow using the shared resource core, with verified Windows execution and a functioning Linux build for supported cross-platform workflows. One cohesive application. No new major features, ROM re-import or unrelated research until this milestone is achieved.
