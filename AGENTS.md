# Repository instructions

## Scope

This project is a **browsing and export toolchain for Dragon Quest IX (Nintendo
DS, USA `YDQE`) files**. It prepares a user's own ROM into a local, hash-scoped
workspace and then lets the user inspect and export textures, sprites, maps, 3D
models, fonts, battle-UI ("Symbols") contexts, audio, and player-part previews.

It is **not** a game runtime, engine port, emulator, or ROM patching tool. The
experimental Switch runtime port that briefly lived in `port/` and `docs/port/`
was cut on 2026-12-08 and must not be reintroduced. ROM write-back, general
model replacement, and full-game coverage claims are out of scope.

Do not commit ROMs, extracted assets, generated PNG libraries, font/symbol
packages, caches, or test receipts. `.gitignore` is default-deny and re-includes
only authored source, docs, contract tests, and reviewed metadata.

## Layout

- `scripts/` — PowerShell application and tests: preparation pipeline, launchers,
  builders, and the test suite (`Test-Dqix*.ps1`). `tests/registry.json` lists every
  registered test script. `tests/Run-DqixFullGate.ps1` runs the readiness gate.
- `src/DqixDesktop/` — C# helper sources grouped by job (`Core`, `Containers`, `Data`,
  `Graphics`, `Models`, `Maps`, `Media`, `Player`, `Research`, `Shell`, `Symbols`,
  `Preparation`, `Export`, `Analysis`, `Workspace`, `Tests`). The viewer cmd/vbs
  launchers live in `src/DqixDesktop/Launchers/`. `DqixDesktop.csproj` compiles the
  job folders and the host-bound files at that level; the release manifest lists
  true repository-relative paths.
- `data/` — reviewed, redistributable reference metadata and manifests, including
  `dqix-release-files.json` and `dqix-file-owners.json`.
- Root — only keeper files (`README.md`, `LICENSE`, `DEPENDENCIES.md`, `AGENTS.md`,
  `THIRD-PARTY-NOTICES.txt`, `.gitattributes`, `.gitignore`, `.gitlab-ci.yml`), the
  top-level folders, six held PowerShell scripts, and six small forwarders for them.
  The held scripts must not be edited here; their owning branches update their paths.
- `docs/` — documentation map at `docs/README.md`; user notes in `docs/user/`;
  specs index at `docs/specs/README.md`; workbench index at `docs/workbench/README.md`.
  Current release truth is the GitLab releases page and `docs/release/STATUS.md` with
  `docs/release/BUILD-RECEIPT.md`; older plan documents, including
  `docs/workbench/completion-status.md` (archived 2026-10-20), are historical and can be stale.
- `tests/workbench/` — contract fixtures and assertions used by the gate.
- `data/` — reviewed, redistributable reference metadata only.

## Running the product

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

## Verification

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

## Rules for changing code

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
