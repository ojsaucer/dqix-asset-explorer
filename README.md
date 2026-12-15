# DQIX Asset Explorer

A Windows desktop viewer for inspecting **Dragon Quest IX** textures, sprites,
maps, and supported 3D models. It preserves original asset identities and keeps
native images clearly separate from derived previews and unverified palette
contexts.

**Scope:** this project covers preparing a supported ROM and browsing, inspecting
and exporting its files. It is not a game runtime, engine port, emulator, or
ROM-patching tool; the earlier experimental Switch port is no longer part of this
repository.

**Universal access:** preparation writes a `UNIVERSAL_INVENTORY` record, and the
All Files page lists every discovered entry with its source location, status and
limits. See [Universal Inventory and All Files workflow](docs/workbench/universal-inventory-all-files-2026-12-15.md).
The repository is hosted on [GitLab](https://gitlab.com/ojsauce-group2/dqix-asset-explorer).

> **Work in progress.** Supports the USA `YDQE` ROM family. Hash-bound evidence
> may reject other revisions or modified ROMs. **No ROM or extracted game asset
> is included.** Use your own legally obtained copy. This is an unofficial
> project and is not affiliated with Nintendo, Square Enix, or Level-5.

---

## 1. What you need

| Item | Required? | Notes |
|---|---|---|
| Windows 10/11 | Yes | |
| Windows PowerShell 5.1 | Yes | Use `powershell.exe`, **not** PowerShell 7 (`pwsh`). |
| .NET Framework | Yes | Ships with Windows. |
| Your own DQIX ROM (USA `YDQE`) | For asset browsing | `.nds` file. Never modified by this tool. Metadata-only research review does not require it. |
| Free disk space | Yes | About 2.15 GB for one prepared workspace. Source: the QA preparation receipt `prepare-c.txt` for build 61bcbff4, a 2.15 GB measured peak. |
| Apicula converter | Bundled | Included in the portable executable. Source checkouts need a pinned install (see [DEPENDENCIES.md](DEPENDENCIES.md)). |

## 2. Install

### Option A — Portable executable (recommended)

1. The repository is `https://gitlab.com/ojsauce-group2/dqix-asset-explorer` (private
   GitLab project; SSH remote `gitlab-dqix` is
   `git@gitlab-dqix:ojsauce-group2/dqix-asset-explorer.git`). Get the latest portable
   exe from the canonical branch pipeline's `package:portable` artifact, or take the
   file named in [BUILD-RECEIPT.md](docs/release/BUILD-RECEIPT.md) on the build PC
   (for example `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`). There is no
   public GitHub release page for this project.
2. Put the single exe in a folder you own, e.g. `C:\Tools\DQIX Asset Explorer\`.
    - **Do not** put it inside `Program Files` or a synced/cloud folder.
    - Keep application and data roots short: Windows path-length limits still apply
      to generated files and retained recovery journals.
3. Verify the size and SHA-256 against
   [RELEASE-EVIDENCE-CHECKLIST.md](docs/release/RELEASE-EVIDENCE-CHECKLIST.md) before use.
   No installer or registry changes are needed.

### Option B — From source

1. Clone the repository:
   ```powershell
   git clone https://gitlab.com/ojsauce-group2/dqix-asset-explorer.git
   cd dqix-asset-explorer
   ```
2. Install the pinned Apicula tool if your build needs it (see [DEPENDENCIES.md](DEPENDENCIES.md)).
3. Build the portable single-file exe:
   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Publish-DqixSingleFile.ps1 -Output dist
   ```
   The built exe and embedded FFmpeg are in `dist\`. A source-checkout bundle can
   still be made with `Build-DqixRelease.ps1 -OutputPath .\RELEASE_BUNDLE -Zip`.
4. Use the built portable exe as in Option A.

## 3. First run

1. Start **`DQIXAssetExplorer.exe`**.
2. On first launch choose your USA `YDQE` `.nds` ROM. Keep the ROM outside the
   managed data workspace. **Nothing is uploaded and the ROM is never modified.**
3. Preparation writes the workspace you choose (pass `-Workspace` for a fixed root).
   It includes the universal inventory stage, which writes
   `UNIVERSAL_INVENTORY\universal-inventory.json` and its summary.
4. Preparation takes roughly **20–40 minutes** the first time. A progress window
   shows each stage. Please don't close it.
5. When finished the viewer opens automatically. Later launches reuse prepared
   data, but startup and model indexing still take time; no fast-start guarantee
   is made. Current development measurements are not fresh-candidate acceptance.

### Command-line (window-free) preparation

```powershell
DQIXAssetExplorer.exe -Prepare "D:\Games\dqix.nds" -Workspace "D:\DQIXData" -NoOpen
DQIXAssetExplorer.exe -Workspace "D:\DQIXData"
DQIXAssetExplorer.exe -Workspace "D:\DQIXData" -ValidateOnly
DQIXAssetExplorer.exe -SelfCheck
DQIXAssetExplorer.exe -Version
```

- Pass `-Workspace` explicitly and use a dedicated data root. Keep the ROM outside
  that data workspace.
- Selection is bound to the full ROM hash, so multiple prepared ROMs need an
  explicit ROM or workspace path.
- Verified stages can resume. An interrupted or unverified stage is retained.
- **Do not edit generated manifests.** Older wrapper scripts such as
  `Prepare-DqixWorkspace.ps1`, `Start-DqixTextureViewer.ps1` and
  `Open-DqixTextureViewer.cmd` belong to earlier source/bundle flows; use the
  portable exe commands above for a current workspace.

## 4. Using the viewer

- **All Files** lists every entry in the universal inventory, including unknown and
  refused resources, with source location, identification and extraction availability.
  Use it to inspect the full discovered set rather than only known families. Its
  guarantees and limits are in the
  [Universal Inventory and All Files workflow](docs/workbench/universal-inventory-all-files-2026-12-15.md).
- Browse **Textures**, **Sprites**, **Maps**, **Models**, **Fonts**, and **Battle UI**
  (symbols) from the sections. Current source builds generate font masks and a
  bounded 53-identity symbol package locally during ROM preparation. Older bundles
  and checkpoints may still report these sections unavailable; existing workspaces
  are not silently upgraded.
- Font masks are white/transparent occupancy previews, not game colors or proven
  Unicode mappings. Generated symbol palettes are explicitly **unverified
  candidates**, not proven in-game appearances or exhaustive runtime palette sets.
- Search is shared across sections; texture picks stay shared while font and
  Battle UI picks are separate.
- Native images, derived previews, and unverified palette contexts are labelled
  distinctly — only native images are trusted source assets.
- Model renders and PNG/GIF preview exports are inspection derivatives, not
  certified in-game rendering or replacement-ready assets.

For **metadata-only research review**, open the standalone window without preparing
a ROM:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Open-DqixResearchWindow.ps1
```

Create a separate research project, preview/import the supplied research JSON, and
save explicitly. `Reviewed` means local review, not upstream acceptance. The flat
bundle does not include the default reviewed citation index; use a review packet's
index with `DqixCitationCheck.ps1 -IndexPath <index> -ResearchPath <research-json>`.
Metadata alone cannot re-observe the original game-resource chain.

New to Research? Choose **Guided help** on **Proposals and local review** for
plain-language steps and explanations. Select a saved proposal to read **Evidence
and local review history**, including reviewer, rationale and timestamp. Source
checkouts also contain the [Research beginner guide](docs/workbench/RESEARCH-BEGINNER-GUIDE.md).

## 5. Troubleshooting

| Problem | What to try |
|---|---|
| "No prepared checkpoint" | Run preparation first (step 3) or pass `-CheckpointPath`. |
| Preparation seems stuck | It is probably still inspecting textures. Wait; a timeout is a failed gate, not a reason to skip. |
| Wrong/modified ROM rejected | Only the USA `YDQE` family is supported; hash-bound evidence rejects other revisions. |
| Fonts or Battle UI unavailable | Older checkpoints may lack the ROM-generated packages. New preparation creates them in a fresh hash-scoped build; do not copy private packages or edit pins. A changed/missing checkpoint-bound package is an integrity failure, not an optional skip. |
| Viewer won't start after a crash | If `RecoveryRequired` is reported, use explicit repair recovery below; do not bypass it with preparation or `-Force`. Otherwise retain the error and diagnose before rebuilding. |
| Antivirus blocks the exe | Apicula is a third-party tool; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). |

For a moved workspace, run `Repair-DqixPreparedWorkspace.ps1 -Workspace "D:\DQIXData"`
to inspect the plan, then repeat with `-Apply` only after reviewing it. For an
interrupted repair, use the exact workspace and ROM scope reported by the error:

```powershell
.\Repair-DqixPreparedWorkspace.ps1 -Workspace "D:\DQIXData" -Scope "D:\DQIXData\<rom-scope>" -Recover
# After reviewing the rollback plan, repeat with -Recover -Apply.
```

Recovery restores retained originals; preserve `repair.recovery.json` and backups
until recovery succeeds. Do not edit manifests or delete the journal to bypass a
refusal. Synthetic NTFS interruption/relocation checks are recorded; real
power-loss, exFAT and removable-media behavior is not certified.

## 6. Limits

- First-run setup builds supported Nitro textures and 2D source assets, not the
  entire historically reviewed private library. Opaque resources stay explicit.
- Universal Inventory does not prove every ROM byte was explored or identified.
  Schema v1 does not yet emit the contract's partially-discovered,
  valid-source-location or unexplored summary fields; unknown rows, refused
  rows and gaps stay visible. On the retail ROM the canonical inventory has
  104,031 entries and 8,193 opened containers; the five `tdata` PAC containers
  `fat:7514!0..4` are parsed `CountOffset` rows with 17 child rows each (85
  children), not refused rows. The accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY`;
  prepare a fresh workspace for All Files evidence.
- Model renders and preview exports are inspection derivatives with approximate
  timing. Candidate palettes remain unverified.
- No ROM write-back, equipped-player assembly, or full-game completeness claim.
- About 2.15 GB of free space for one prepared workspace, from the QA preparation receipt `prepare-c.txt` for build 61bcbff4 (a 2.15 GB measured peak); preparation can take a while.

## 7. For developers (source checkout)

Tests run from a source checkout; test scripts and their private outputs are
**not** included in portable application bundles.

Prepared data is keyed by the ROM and by the code that produces each stage, not
by the whole application. Editing the viewer, a research panel, a launcher or
this README does not create a new preparation build or re-run extraction; the
existing verified stages are re-used. Changing a decoder invalidates that stage
and everything downstream of it. Inspect the decision before preparing:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Prepare-DqixWorkspace.ps1 `
    -RomPath "D:\Games\dqix.nds" -Workspace "D:\DQIXData" -Plan
```

`-Plan` writes nothing and never prepares implicitly. The dependency map and the
acceptance results are in [docs/workbench/preparation-cache.md](docs/workbench/preparation-cache.md).
Preparation and startup build `AREA_MODEL_MANIFEST` in C# and reuse a matching
manifest; see [docs/workbench/area-model-manifest-2026-12-15.md](docs/workbench/area-model-manifest-2026-12-15.md).

```powershell
# Synthetic, ROM-free readiness (139 suites; CI runs this through Run-DqixPipeline):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1

# Write a JUnit report from the same suite results:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1 -JunitPath .\dist\gate-junit.xml

# Build the portable single-file exe:
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Publish-DqixSingleFile.ps1 -Output dist

# Optional source-checkout bundle:
.\Build-DqixRelease.ps1 -OutputPath "D:\Releases\dqix-new" -Zip
```

The ROM-free gate runs 139 suites and reports its skip counts separately; a skip
is not a pass. CI uploads `dist\gate-summary.txt` and the JUnit report
`dist\gate-junit.xml`; the zero-test-case cause and required/optional job split are in
[docs/workbench/gitlab-ci-reporting-2026-12-15.md](docs/workbench/gitlab-ci-reporting-2026-12-15.md).
The gate creates one temporary compiled-helper cache per run through
`DQIX_COMPILE_CACHE`; see
[docs/workbench/helper-compile-cache.md](docs/workbench/helper-compile-cache.md).
Fixed load metric names and the latest gate and load measurements are in
[docs/workbench/load-metrics-2026-12-15.md](docs/workbench/load-metrics-2026-12-15.md).

The old `Test-DqixCleanRoom.ps1` targets the retired PowerShell bundle allowlist
and is not usable against the current C# allowlist. A portable-exe clean-room
procedure is drafted in
[docs/workbench/clean-room-procedure-2026-12-15.md](docs/workbench/clean-room-procedure-2026-12-15.md)
and has not been run. Each preparation receipt still records hashes and
action/total timings; commit `6ed0f54` adds `PreparationVersion` and inventory
SHA-256, schema/version, entry count, generation time and summary location/hash
to newly written receipts (the baseline `915b7ac8ee0d` exe predates these fields).
Packaging never deletes an existing directory or archive;
`-SourceOnly` creates a code-only bundle. The explicit release allowlist excludes
ROMs, private packages, generated assets, tests, receipts, and unrelated tools.

The documentation map is [docs/README.md](docs/README.md): it lists current release
records, technical notes, the specs index and historical records kept as written.
Longer viewer/research notes live in `DQIX-VIEWER-README.md` (historical private
experiments) and are not first-run instructions. Do not publish local logs or
test artifacts without reviewing them for paths and game data.

## License

Authored project code is [MIT licensed](LICENSE). Third-party notices are in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Neither license grants
rights to game data or derived images.
