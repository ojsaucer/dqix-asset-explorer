# CURRENT_MILESTONE.md — Integration, stabilization and delivery (from 2026-12-30)

Temporary file. Archive it when this milestone closes. This supersedes earlier milestone notes.

## Goal
Deliver one unified, tested Avalonia exe from `release/v1.0-integration`. The release branch has
not moved in three reviews and the last ten pipelines failed. Convergence and a usable exe come
before anything else.

## State at 2026-12-30 01:45
- release/v1.0-integration `ba18be78`
- Agent 1 `296cba79` (native decode; a long texture-rule run is finishing)
- Agent 2 `8da48638` (master; renderer, GPU overlay, cache retry)
- Agent 3 `abe8cf5d` (Avalonia shell, animation concept work in progress)
- Agent 4 `32a449e3` (`work/agent4-items-2026-12-29`)

## Assignments
- Master (Agent 2 chat): integrate. Merge A2 then A3 into release and fix shared renderer files
  directly. Then Agent 1 and Agent 4 compatible work. Focused tests after each step. Owns release.
- Agent 1: native decoding and shared core. Remaining pixel differences; UV differences proven
  from game behaviour; native skinning across contexts; expose native geometry, textures,
  animation and materials through shared contracts; start a net10.0 shared core for Avalonia needs.
- Agent 2 (when not integrating): map scene lock refactor in `MapSceneAvaloniaView.cs` (no lock held
  during rasterization), latest-frame priority, cancel stale renders, bounded pending work,
  responsive camera, GPU resource reuse, measure on F02 against old numbers (software cold 8.63 s,
  GPU cold 12.69 s, software warm redraw 70.38 ms, GPU warm redraw 236.53 ms).
- Agent 3: one-click animation. Clip buttons built from the real clip list; Stand plays and loops
  on load; completion from real playback state; concept layout; then Avalonia-native dialogs and
  removal of legacy desktop dependency, with Agent 1.
- Agent 4: own the one coordinated gate. Locks for heavy operations, test registration, combined
  viewport suite, file/cache failures in isolation, independent GLB checks, semantic database
  checks, parity matrix, a real Linux build attempt with concrete blockers.

## Order
1. Master merges A2 + A3, combined viewport suite green or failures named.
2. Agent 1 + Agent 4 work joins.
3. Agent 4 runs one coordinated full gate.
4. Build the runnable exe; run the Slime and F02 workflows in ACCEPTANCE.md.
5. Linux build attempt; update the dashboard as work lands.

## Blockers being worked
- GPU bounds assertion never reached; texture toggle fixture contradiction.
- `Wrong occurrence source row cannot bind a canonical asset` in the broad preview suite.
- Cache `pending-*` move denial (retried, traced) and timestamp share violation (made best-effort).
- Avalonia exe has never been checked by Jay on his own screen; a visual check is his call.

## Deliverables
Integration commit; runnable Avalonia exe and where it is stored; gate result or exact failures;
verified one-click animation; working GPU map viewer; independent GLB check; new performance
numbers; Linux build result; short blocker list; updated dashboard.

## Standing restrictions for this milestone
No new features outside this list. No new audits or readiness documents. No competing gates or
side-by-side heavy benchmarks. No ROM regeneration or database rebuild unless required. No legacy
UI cosmetics. Thumbnails stay frozen. Do not weaken tests.
