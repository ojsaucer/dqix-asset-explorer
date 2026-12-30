# MASTER DIRECTIVE — INTEGRATION, STABILIZATION & FUNCTIONAL DELIVERY (Jay, 2026-12-30 01:45)

Priority P0. Agents: 4.

## Primary objective
Deliver one unified, tested Avalonia executable. Release branch unchanged for three reviews; agents fix overlapping problems on separate branches; last ten GitLab pipelines failed. Prioritize convergence, correctness, executable delivery.

## 1. Master — integration first
Baseline refs: release `ba18be78`, A1 `296cba79`, A2 `6b793832` (now `8da48638`), A3 `abe8cf5d`, A4 `32a449e3`. Use newer descendants.
- Combine A2 and A3 overlapping renderer corrections first (A3 fixed the synthetic texture fixture; A2 added GPU overlay rendering; both fail different assertions in the same viewport suite).
- Test the combined view before hunting more failures.
- Then integrate the remaining compatible native decoding, semantic database and QA infrastructure changes.
- Preserve working functionality. Resolve conflicts directly. One owner per shared file. Short-lived branches. Sync agents to the new baseline. Focused tests after each change. One coordinated full gate. Never weaken assertions.
- Do not commission another general integration audit.

## 2. Agent 1 — native decoding and shared core
Identity-based image comparison done; now: remaining pixel discrepancies; native vs Apicula UV differences with game evidence; native skeletal skinning across contexts; expose native geometry/textures/animation/material through shared contracts; drop redundant intermediate conversions; keep per-resource Apicula fallback; reuse decoded geometry/textures; start extracting platform-independent code from DqixDesktop into a shared core targeting net10.0, Avalonia needs first; no wholesale rewrite; keep workspace compatibility; no needless DB regen.

## 3. Agent 2 — rendering and interactive performance
- Resolve combined viewport regression failures; verify texture toggle, bounds, lighting, wireframe, overlays on both backends.
- Connect GPU map rendering to the real Avalonia map viewport; keep automatic software fallback.
- Persistent GPU resource reuse; less readback and sync; do not rebuild unchanged scenes per frame.
- `MapSceneAvaloniaView.cs`: `_sceneGate` is held during software rasterization while camera input takes the same lock. Refactor with safe scene snapshots, short sync windows, resource lifetime.
- Latest-frame priority, cancel obsolete renders, bounded pending work, responsive camera during expensive renders, reuse static scene evaluations.
- Measure on F02 and other maps. Old F02: software cold 8.63 s, GPU cold 12.69 s, software warm redraw 70.38 ms, GPU warm redraw 236.53 ms. No isolated GPU benchmarks without a code change.

## 4. Agent 3 — Avalonia and animation experience
A. Dynamic animation buttons: one per playable clip, readable names, variants kept (Attack 1/2/3), common first, wrap rows, bounded scrollable area, no More dropdown, no menu needed.
B. Default: on load PLAY and loop the exact Stand clip; else verified idle; else resting pose. Explicit playback start.
C. Completion by real playback completion/state, no UtcNow countdown or fixed timers. One click plays once then returns to Stand. Switch at once. Click active restarts. Pause blocks auto return. Speed changes keep completion. Scrubbing does not end an action. Model switch cancels playback and pending callbacks. Camera unchanged.
D. Layout per concept: compact clip buttons under viewport, mint active highlight, slim timeline, accessible speed control, compact camera/render controls, max viewport, no clutter or redundant controls.
E. Replace WinForms dialogs with Avalonia-native storage providers/dialogs. No new Windows-only dependencies. Work with Agent 1 to remove the legacy desktop dependency. Keep map viewer and GLB export.

## 5. Agent 4 — independent QA and release engineering
Own coordinated full-suite testing and executable validation. Exclusive-operation locks; automated test registration; verify combined viewport suite; investigate filesystem/cache failures in isolation; validate exported GLBs independently; verify semantic relationships and database; maintain parity matrix; actual Linux build attempt with concrete blockers; fix cross-platform issues in own ownership. No new Linux readiness report.

## 6. Mandatory acceptance workflow for the runnable exe
Monster: open workspace, search Slime, select profile, textured model, auto Stand, rotate/zoom, click attack, auto return, pause/restart/scrub/speed, switch model mid-play, stats, export textured GLB, validate in Blender.
Map: open library, F02 or verified area, textured scene, responsive orbit/pan/zoom, show backend, switch area without freeze, reopen original and show reuse, export and validate.

## 7. Efficiency rules
No competing full gates. No simultaneous heavy benchmarks. No needless ROM prep or DB rebuild. No repeat audits without new evidence. No duplicate renderer implementations. No unrelated features or legacy cosmetics. No long-lived branches. No weakened tests. Parallel code and focused tests OK; serialize heavy machine work.

## 8. Targets (i7-9750H, RTX 2060, 16 GB)
Launch <3 s; workspace reopen <5 s; search <100 ms; category switch <300 ms; cached model open <500 ms; first 30 cold thumbnails <5 s; first 30 cached <250 ms; playback 60 FPS; normal map 60 FPS; complex map >=30 FPS; background stalls <100 ms. Measure presented performance with app overhead. Report misses honestly.

## 9. Preserve
104,031 inventory occurrences; 96,568 non-gap resource occurrences; 96,318 applicable asset occurrences; raw export integrity; preview/export coverage; 438 monster profiles; 8,804 model contexts; 669 map areas; compatible workspaces; user storage locations; single exe; future Linux; 2.0 ROM reconstruction path. Do not remove Apicula before native replacements are verified.

## 10. Deliverables
Unified integration commit; runnable Avalonia exe; passing gate or exact failures; verified one-click animation; working map viewer; independent GLB validation; new perf numbers; Linux build result; short blocker list; updated dashboard. Label: implemented, integrated, runtime verified, unverified, blocked.
