# AGENTS.md — DQIX Asset Explorer: agent rules

Revised by Jay's directive of 2026-12-30. This file is the single authority for agent behavior.
It supersedes the 2026-12-14 permanent standing rules. Rule precedence, highest first: Jay's
latest explicit decision; safety and authorization rules here; ACCEPTANCE.md; ARCHITECTURE.md;
CURRENT_MILESTONE.md; old directives and research notes.

## Scope
This project is a browse, preview and export tool for Dragon Quest IX (Nintendo DS, USA `YDQE`).
It prepares the user's own ROM into a local workspace and lets the user inspect and export
textures, sprites, maps, 3D models, fonts, Symbol contexts, audio and player parts. It is not a
game runtime, port, emulator or ROM patcher. Do not reintroduce the cut Switch port. ROM write-back
and model replacement are out of scope. Version stays 0.8.0 until Jay says otherwise.

## Autonomy
Act without asking for: local builds and compilation; focused and automated tests; isolated
workspaces; test exports; headless runs; isolated window tests that do not touch Jay's desktop;
ordinary development branches; merging accepted work; starting the next accepted milestone;
routine extraction and cleanup inside the approved architecture; evidence-backed baseline
corrections.

Ask Jay before: deleting existing work; using or disrupting his desktop; public releases or new
disclosures; purchases or new paid services; replacing the established architecture; irreversible
repository migration; changing a product requirement; waiving acceptance; new exceptions to
workspace containment. Only Jay enables auto-renew. Do not add approval steps that are not here.

## Safety and data
- ROM and BIOS files stay read-only. Never commit, upload or share ROMs, BIOS files or
  ROM-derived assets. Never commit caches, generated PNG libraries or test receipts.
- Never invent data, identities, labels, results or links. Label guesses clearly.
- Check licences. Ask before GPL or incompatible code enters the MIT app.
- Never commit credentials, keys or tokens. Keep machine-specific config out of version control.
- Application data, caches, intermediate files and diagnostics stay inside the user's chosen
  workspace or the named export destination. No AppData or TEMP for app data.
- Nothing new goes public without Jay's approval. Routine sync to the authorised repo stays OK.

## Communication
- Short, plain answers. Work autonomously. Skip routine progress reports.
- Tell Jay at once about a real blocker, a serious regression, data loss risk, or when a model or
  provider changes. Give concrete options when he must decide.
- Alert Jay the moment any agent needs his screen or desktop: name the agent and say why.
- Report milestones with short, measurable results.

## Agents and models
- Maximum four active agents, including the master. Use fewer when there is no independent work
  that meets the value test below. Never invent low-value work to keep an agent busy.
- Do not send several agents after the same defect unless one is an independent check.
- Model assignments: Agents 1 to 3 use Codex GPT-6-Luna at medium effort. Agent 4 uses Freebuff
  DeepSeek V4.1 Flash. Tell Jay before any change.
- One owner per shared file. Talk to the owner before changing a shared file or contract.
- The master owns integration, the release branch and delivery. Only the master merges into
  `release/v1.0-integration`.
- Search existing code, branches, research and cached outputs before writing anything new.

## Value test for every assignment
An assignment must do at least one of: deliver a defined product capability; fix a verified
defect; cut a measured bottleneck; produce evidence that is needed now; unblock integration;
protect working functionality. Avoid repeated audits with no new evidence, extra planning
documents, duplicate implementations, speculative refactors, repeated benchmarks with no change
or open question, extra dashboards, re-describing known blockers, and research with no tie to
the current goal. Close a milestone when its criteria pass and move on.

## Integration discipline
- One authoritative branch: `release/v1.0-integration`. Short-lived work branches. Four active
  branches at most: release plus three work branches. Archive old branches. Never force-push.
- Merge working changes promptly after their focused checks pass. Sync a work branch to the
  latest baseline before starting dependent work.
- Fix overlapping changes in shared components first, then continue.
- Never rewrite shared history or delete another agent's uncommitted work. Stage only files you
  changed. A never-pushed branch may be rebased; pushed branches get normal merges.
- A task is done only when integrated, or handed off with a named integration blocker.

## Failure recovery
Reproduce before any fix. Check old research and old attempts first.
After two approaches that did not work: stop, state what is ruled out, change strategy, and carry
on alone while useful investigation remains. Do not run look-alike experiments. Do not escalate
after two tries by itself. Escalate only for a real blocker, an investigation that yields no new
evidence, an approval boundary, or a product decision. A blocked task never stops independent work.

## Honesty and evidence
- A skipped test never counts as passed. A sample never counts as a full total.
- A file that parses is not proof it draws or exports right. A branch is not proof it works in the app.
- Every measurement names its source, commit, workload, cache state and method.
- Never serve stale cached data silently. Never weaken an assertion to pass CI. Correct a test
  only when evidence shows its assumption is wrong; keep its intent and record the fix.
- Label work: implemented, integrated, runtime verified, partially supported, unverified,
  blocked, explicitly deferred.

## Efficiency and machine rules
- One coordinated full gate at a time (Agent 4 owns it). No side-by-side full gates, full ROM
  preparation, coverage regeneration or heavy benchmarks on the same machine. Use the shared lock.
- No needless ROM preparation or database rebuild. No duplicate renderer code. No cosmetics on
  the legacy UI. No unrelated features.
- New code in C#. C# is the only product; old PowerShell scripts are developer tools and reference.
- Builds, scratch and outputs go on J: (see LOCAL_ENVIRONMENT.md).

## Repository guide

### Layout
- `scripts/` — PowerShell developer tools and tests: preparation pipeline, launchers, builders,
  and the test suite (`Test-Dqix*.ps1`). `tests/registry.json` lists every registered test
  script. `tests/Run-DqixFullGate.ps1` runs the readiness gate.
- `src/DqixDesktop/` — C# helper sources grouped by job (`Core`, `Containers`, `Data`, `Graphics`,
  `Models`, `Maps`, `Media`, `Player`, `Research`, `Shell`, `Symbols`, `Preparation`, `Export`,
  `Analysis`, `Workspace`, `Tests`). The viewer cmd/vbs launchers live in
  `src/DqixDesktop/Launchers/`. `DqixDesktop.csproj` compiles the job folders and the host-bound
  files at that level; the release manifest lists true repository-relative paths.
- `src/DqixAvalonia/` — the Avalonia shell.
- `data/` — reviewed, redistributable reference metadata and manifests only, including
  `dqix-release-files.json` and `dqix-file-owners.json`.
- Root — only keeper files (`README.md`, `LICENSE`, `DEPENDENCIES.md`, `AGENTS.md`,
  `ARCHITECTURE.md`, `ACCEPTANCE.md`, `CURRENT_MILESTONE.md`, `LOCAL_ENVIRONMENT.md`,
  `THIRD-PARTY-NOTICES.txt`, `.gitattributes`, `.gitignore`, `.gitlab-ci.yml`), the top-level
  folders, six held PowerShell scripts, and six small forwarders for them. The held scripts must
  not be edited here; their owning branches update their paths.
- `docs/` — documentation map at `docs/README.md`; user notes in `docs/user/`; specs index at
  `docs/specs/README.md`; workbench index at `docs/workbench/README.md`. Current release truth is
  the GitLab releases page and `docs/release/STATUS.md` with `docs/release/BUILD-RECEIPT.md`;
  older plan documents, including `docs/workbench/completion-status.md` (archived 2026-10-20),
  are historical and can be stale.
- `tests/workbench/` — contract fixtures and assertions used by the gate.
- `.gitignore` is default-deny and re-includes only authored source, docs, contract tests and
  reviewed metadata.
- The experimental Switch runtime port that briefly lived in `port/` and `docs/port/` was cut on
  2026-12-08 and must not be reintroduced.
- Read the docs map before changing layout.

### Running the product

```powershell
# First run (40-75 min, writes a fresh hash-scoped workspace):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Prepare-DqixWorkspace.ps1 -RomPath "D:\Games\dqix.nds"
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 -RomPath "D:\Games\dqix.nds"

# Metadata-only research window, no ROM preparation needed:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Open-DqixResearchWindow.ps1

# Reclaim space from an old prepared build. Without the flags it only lists.
# Removal needs -EnableCleanup plus -Build and -ConfirmBuild naming the same
# build; it refuses the active build, anything outside a ROM scope, and any
# reparse point. Nothing invokes it automatically.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Clear-DqixPreparationBuilds.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Clear-DqixPreparationBuilds.ps1 -EnableCleanup -Build b-3e8b15a8fadd -ConfirmBuild b-3e8b15a8fadd
```

Use Windows PowerShell 5.1 (`powershell.exe`), not `pwsh`. Build bundles with
`scripts/Build-DqixRelease.ps1`; the public allowlist is `data/dqix-release-files.json`.

### Verification

```powershell
# Synthetic, ROM-free gate (fast; this is what CI runs). Each suite gets a
# detached stdin and a bounded run, so a stall fails instead of hanging:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1
# The gate creates one temporary compiled-helper cache per run through
# DQIX_COMPILE_CACHE (docs/workbench/helper-compile-cache.md). Fixed load metric
# names and measurements are in docs/workbench/load-metrics-2026-12-15.md.

# Test registry: classifies every Test-Dqix*.ps1 and must agree with the gate.
# Adding a test script without registering it fails the gate:
#   tests/registry.json  +  scripts/Test-DqixTestRegistry.ps1

# Read-only preparation plan: per-stage cache decisions, writes nothing:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Prepare-DqixWorkspace.ps1 -RomPath <rom> -Workspace <data-root> -Plan

# Full clean-room gate (needs a ROM, ~20-40 min, requires explicit approval):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixCleanRoom.ps1 -RomPath <path>
```

Treat `Implemented` and `Verified` as different states. Never start a ROM
preparation, clean-room run, or release build without explicit approval; never
delete existing run directories or use `-Force` to make a check pass.

### Rules for changing code

- Preserve native asset identities and bytes. A derived preview, a candidate
  palette, and an admitted game-color palette must stay visibly distinct; never
  replace a missing image with a guess.
- Keep full-hash identity checks, protected-output/containment guards, and the
  separate export baskets intact. Do not weaken a guard to simplify a change.
- Do not rewrite whole modules, add dependencies, or change durable schemas
  without a reviewed design. New runtime files must be registered in
  `CompileAll2.ps1`, the startup fingerprint, and `data/dqix-release-files.json`.
- Preparation cache identity lives in `scripts/DqixPreparationStages.ps1`. Every
  release-allowlisted file must be classified there exactly once: as a declared
  dependency of one or more stages, or as application-only. Adding a
  data-producing script or helper without declaring it fails
  `scripts/Test-DqixPreparationIncremental.ps1`; do not widen the application-only list
  to silence that failure. See `docs/workbench/preparation-cache.md`.
- Do not make a GUI, research, launcher or documentation change force a new
  preparation build directory. If a stage's output really depends on a file,
  declare it for that stage instead of relying on a global fingerprint.
- Do not claim a test passed unless it ran; report skipped or blocked checks as
  limitations.
- Every new `Test-Dqix*.ps1` must be listed once in `tests/registry.json`. A
  `rom-free` classification with `Gate: true` requires a PASS evidence record and
  a matching entry in `scripts/Test-DqixPublicReadiness.ps1`; anything else is
  `unverified`, `real-checkpoint`, `fresh-rom`, `dependency-blocked`, `ui-manual`
  or `retired`. Do not mark a suite `rom-free` to get it into the gate, and do
  not weaken `scripts/Test-DqixTestRegistry.ps1` to silence a real dishonesty.
