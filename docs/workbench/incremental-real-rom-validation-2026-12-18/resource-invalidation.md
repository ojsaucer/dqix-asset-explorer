# Resource invalidation validation — 2026-12-18

Agent 2 validation for Jay's "Master Directive: Real-ROM Incremental Database Validation".
This milestone verifies resource-level invalidation on the wired stages and records the limits of
the current wiring. No cache redesign was made.

- Branch: `work/agent2-real-rom-validation`, based on `release/v1.0-integration` at
  `0ad2044efec6000ff752deabe6533716e69dad28`.
- Matrix: [resource-invalidation-matrix.csv](resource-invalidation-matrix.csv).
- No ROM preparation was run. No ROM, BIOS, `ws-a2` workspace or `v0.8` was modified. No release
  exe was built. All fixtures were synthetic folders under `%TEMP%`.

## Coverage of the current wiring

| Layer | What is covered | What is not covered |
|---|---|---|
| Resource level, wired stages | `textures` (per root, including archive subtree), `2d` (per directory group), `candidates` 2D sprite and tile groups, `library` (per candidate image row). Content, decoder-version, processor-version and cross-resource dependencies folded into the resource content fingerprint. | `candidates` Nitro/model contexts (`CandidateNitro.cs` runs on every stage run, not through the resource store). |
| Store engine, synthetic | `DqixResourceStore` dependency graph: explicit `DependsOn` propagation, removed dependencies, transitive invalidation, shared texture used by two model previews, archive/model decoder kinds, duplicate content identities, artifact repair. | Not wired to real model or archive-member resources outside the four stages. |
| Stage level only (receipt/identity) | `metadata`, `maps`, `context`, `checkpoint`, `inventory`, `recovery`, `fonts`, `symbols`, plus the Nitro half of `candidates`. A change moves the stage key and its downstream keys; the stage then reruns and its resource-free outputs are rewritten. | No per-resource invalidation or reuse inside these stages. A metadata decoder/body change moves `metadata` and its dependents (`library`, `checkpoint`) but cannot regenerate a subset of metadata resources. |
| Not covered | Model decoding in the real Nitro path and font/symbol resource decoding are not in the resource store. | Recorded as `not covered`, never as `pass`. |

Wired stages do not emit explicit `DependsOn` edges. Their cross-resource dependencies are folded
into the resource input fingerprint: `2d` hashes every file in the directory group, `candidates`
tile groups hash the source tiles, palette, screen files and rendered option PNGs, `library` hashes
the image bytes, and `textures` hashes the whole root file including archive descendants. The
store's explicit dependency graph is verified at the synthetic engine level.

## Defect found and fixed

- Case: `Resource content (candidates rendered tile PNG)` in the matrix.
- Symptom: for a single-bank tile group with `exact-basename` pairing, `CandidateStage` decodes the
  tile option by opening the 2D stage's rendered PNG (`TEXTURE_2D/png/<id>/tiles_bank_NN.png`).
  The tile resource content fingerprint hashed the source sheet, the palette and the screen rows,
  but not that rendered PNG. Changing only the rendered PNG made the stage reuse the cached tile
  result (`0 processed, 2 reused`) and keep the stale preview.
- Focused test: `Test-DqixStageWiringCandidates.ps1` case 9 builds a single-bank palette fixture,
  changes `tiles_bank_00.png`, reruns the stage, and compares with a clean full rebuild. It failed
  before the fix (`0/2`) and passes after (`1/1`, tree equals clean full).
- Fix: `src/DqixDesktop/Preparation/CandidateStage.cs` appends
  `FileHashCached(fileHashes, option.Path)` to each tile option's fingerprint. This is a
  processor-body change only (the file was already declared in `candidates` Bodies); it adds one
  content dependency to tile resources and changes no output format, layout or cache schema.
  Existing tile resources get a new content hash once and regenerate once; sprite resources are
  untouched.
- Verification after fix: `Test-DqixStageWiringCandidates.ps1` PASS, 21 checks.

## Reported limitations (not fixed; a fix would redesign the cache)

- `DqixStageResourceSession` gives every resource in a stage the same stage-scoped decoder version
  (hash of the stage row's `Files` and `Tools`). A change to a decoder or tool that affects only
  one resource kind therefore reprocesses other resources in the same stage:
  - `DqixArchiveExtraction.cs` change reprocesses non-archive roots in `textures`.
  - `apicula.exe` change reprocesses the 2D candidate resources in `candidates` even though the
    Nitro/model contexts it serves are not cached.
  - `DqixTextureEvidence.cs` change reprocesses tile resources in `candidates` as well as sprites.
  A fix needs a per-kind decoder dependency map in the stage table/session; reported instead of
  redesigned here.
- Nitro/model contexts (`CandidateNitro.cs`) run on every `candidates` run and have no resource
  records. A model decoder change therefore cannot be validated at resource level in the current
  wiring; it moves stage keys and stage-level receipts only.
- The metadata stage is not wired to `DqixResourceStore`; metadata is regenerated by stage receipt
  only. The library stage does refresh its own metadata reports from cached image decodes when
  metadata rows change (measured: 0 resource processing for field changes, stale rows removed).

## Exact method and commands

All tests run from the worktree root on Windows PowerShell 5.1, with stdin detached:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixStageWiringLibrary.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixStageWiringTextures.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixStageWiringTwoD.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixStageWiringCandidates.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResourceIncremental.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPreparationIncremental.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPreparationCache.ps1 < /dev/null
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixTestRegistry.ps1 < /dev/null
```

Each stage suite writes its fixture under a fresh `%TEMP%\dqix-...` folder, runs the real stage
method with declared dependency hash maps, reads the logged `processed, reused` counts, and
compares every incremental output tree byte-for-byte with a clean full rebuild in a separate fresh
folder. The engine suite runs `DqixResourceStore` directly with synthetic descriptors and compares
manifest/index bytes with a clean full store. The preparation identity suite verifies stage-key
invalidation for decoder, body and tool changes without executing the ROM pipeline.

## Results measured on this branch

| Suite | Result | Checks |
|---|---|---:|
| `Test-DqixStageWiringLibrary.ps1` | PASS | 34 |
| `Test-DqixStageWiringTextures.ps1` | PASS | 39 |
| `Test-DqixStageWiringTwoD.ps1` | PASS | 22 |
| `Test-DqixStageWiringCandidates.ps1` | PASS | 21 |
| `Test-DqixResourceIncremental.ps1` | PASS | 161 |
| `Test-DqixPreparationIncremental.ps1` | PASS | 631 |
| `Test-DqixPreparationCache.ps1` | PASS | 29 |
| `Test-DqixTestRegistry.ps1` | PASS | 3,146 checks (144 gate suites) |
