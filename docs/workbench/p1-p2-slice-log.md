# P1/P2 slice log

Measured state only. Newest first. Every entry was gated on the committed bytes.

## 2026-12-08 — P2-01 slice 1: identity-driven export parity

`Test-DqixTextureExportIdentity.ps1` (graphics, rom-free, gate) — **32 assertions, 1.8 s**.
Two synthetic catalogs of the same three assets, the second row-shuffled with an
unselected extra asset; both exported by `AssetId`. Pins: byte-identical PNGs
against native sources, identical decoded pixels, catalog row order independent of
export selection and order, portable path agreement, all four aliases with their
source hash, 3 verification records per export, per-export manifest hashes that
differ because the catalogs differ, distinct identities with identical bytes never
merged, repeated identity collapsing to one asset with aliases intact, unknown
identity refused with a scoped report that never claims completion, and stale pixel
hash still refusing.

Gate at this commit: 105 ROM-free suites, 2014 registry checks.

## 2026-12-08 — P1-03 complete: All Files, hex, raw export, catalog reconciliation

- `DqixAllFilesBrowser.cs`: enumeration, canonical hex, byte ranges with true offsets,
  raw export with overwrite/self refusals, bounded batch extraction with a
  `manifest.sha256`, and catalog reconciliation from `assets.csv` (RFC 4180 reader,
  present/missing/duplicate counts, append-only merge into the listing).
- `Test-DqixAllFilesBrowser.ps1`: **60 assertions, 1.2 s**, gated.
- Registration completed in `CompileAll2.ps1`, the startup fingerprint,
  `dqix-release-files.json`, `DqixPreparationStages.ps1` (application-only), and the
  four further compile lists that name the viewer (`Initialize-DqixSymbolsHelpers`,
  `Invoke-DqixModelValidation`, `Invoke-DqixMonsterAnimationSweep`,
  `Measure-DqixCandidatePerformance`, `Audit-DqixRetainedGeometry`).

## 2026-12-08 — measured blockers on the rest of P2

These need a prepared ROM workspace, which is owner-only. None of them was started.

| Item | Measured reason |
|---|---|
| P1-01 root ROM inventory | needs the ROM; no synthetic substitute validates FAT reconciliation |
| P1-02 recursive archive enumeration | needs the ROM; independent parser cross-checks require real members |
| P2-02 native SDAT inventory | needs the ROM's sound archive |
| P2-03 audio preview/export | depends on P2-02 |
| P2-04 video | needs the ROM to confirm MODS/other inventory |
| P2-05 3D model/animation export | needs the ROM's BMD/BTX members |
| P2-06 graphics fidelity | needs real palettes/contexts |
| P2-07 maps/collision | needs the ROM's area resources |
| P2-08 text/scripts/tables | needs the ROM's data archives |
| P2-09 unknown formats | needs the ROM's unresolved occurrences |

Work that stays ROM-free and continues: adapter parity on synthetic fixtures
(P2-01), and the measurable parts of P3-02 that do not require the clean room.
