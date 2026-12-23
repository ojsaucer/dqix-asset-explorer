# ROM-backed font and symbol producers

Implemented 2026-10-21. This is development work, **not an approved release**.
Preparation, checkpoint-pinned viewer discovery and release-file closure are wired
in the current source; acceptance status below must not be read as publication.
Existing private packages are neither overwritten nor used as generation inputs.

## Fonts

- `DqixFontMaskExtractor.cs` reads fi 1.1 index/key/spacing tables and paired fd 1.0
  bit sheets: s7 and me, 12 pixels high with native variable width. It preserves
  duplicate raw keys by bank/index and zero-width records as metadata only.
- The named `f8.mes` GP2 member is decoded by the existing bounded GPC reader.
  Its offset-based table supplies 52 ordered key pairs and 8x8 glyphs, not eight
  assumed glyphs. s7/me sheet bits are MSB-first; f8 rows are LSB-first.
- The USA source produces 539 entries, 537 RGBA masks and 127 signed spacing
  records. Foreground is opaque white; unset pixels are transparent black.
- Meaning stays unresolved. No Unicode, runtime key-role, game-colour or complete
  game-font coverage claim is reconstructed from historical semantic annotations.
- Schema 2 contains relative source paths, actual source/evidence/image hashes,
  populated entries and spacing, and a locally generated extraction report.
  No historical report is copied. An incomplete marker fences failed generation.

`DqixFontLibrary(workspace, textures, expectedManifestSHA256)` accepts schema 2 with
an explicit externally retained manifest pin. It verifies source/evidence hashes,
counts, identities, geometry, spacing references and contained paths. Image bytes
and dimensions are verified on native reads/exports. A self-authored `seal.json`
is **not** an external trust anchor and is not used to silently authorize a package.
The old two-argument constructor keeps the historical schema-1 manifest pin.
Exports now report the actual loaded package pin.

Standalone generation (use an already extracted ROM, not a new full preparation):

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Export-DqixFontMasks.ps1 `
  -RomRoot D:\DQIXData\UNPACKED -OutputPath D:\DQIXData\FONT_MASK_LIBRARY
```

The paths must be sibling `UNPACKED`/`FONT_MASK_LIBRARY` directories in a dedicated
data workspace. Outputs must be fresh and separate from source code/native inputs.
Standalone callers must retain the returned manifest pin outside the package.
Normal preparation now records it in the ROM checkpoint's resource binding.

## Symbols

`DqixRomSymbolExtractor.cs` / `Export-DqixRomSymbols.ps1` need only three extracted
ROM resources: `obj_bt3.gp2`, `obj_tm.gp2`, `windata3.bncg` under
`UNPACKED/data/data/ani`. No original ROM filename, checkout, network, private
evidence tree, existing symbol package or reviewed PNG is required.

The bounded producer reconstructs:

- All 40 `obj_bt3_en.pac` NCER cells from their NCGR, with signed origins, native
  union bounds, OAM priority, flips and mapping-2 selector scale (128 bytes).
- The 13 existing windata3 tile-group identities, retaining exact native tile order.
- One **candidate-palette-unverified** context per identity: encoded battle bank,
  or the bounded menu-bank-7 recipe. Palette words are read through NCLR/PCMP.

Every saved PNG is checked by a separate destination-first arithmetic pixel
verifier, then bound to source/layout/palette/pixel hashes using the existing symbol
proof contract. Source hashes are rechecked before completion. Full layout/origin
metadata is preserved for inspection/export. Generated packages use the existing
symbol loader and still require explicit candidate opt-in.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Export-DqixRomSymbols.ps1 `
  -Workspace D:\DQIXData -PackageRelative SYMBOL_LIBRARY_ROM
```

**Limits:** independent pixel reconstruction is not runtime palette proof. This
producer does not import the private package's 21 proven contexts, grayscale
authorizations or dynamic HP palette cascade. It does not infer symbol names.
Its one-context previews are not exhaustive runtime appearance/bank coverage.
Unsupported mappings, mixed-bank cells, affine/disabled/8bpp/special-mode objects
are rejected rather than guessed. Future proven contexts need separately reviewed
consumer/loader evidence; do not relabel these candidates as game colours.

## Verification

```powershell
# ROM-free binary fixtures and package/tamper tests:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixFontMasks.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixRomSymbols.ps1

# Optional private reference comparisons; references are tests only:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixFontMasks.ps1 `
  -RomRoot .\UNPACKED -ReferencePackage .\FONT_MASK_LIBRARY
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixRomSymbols.ps1 `
  -RomRoot .\UNPACKED -ReferencePackage .\SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J
```

Local results: every font mask matches the independent historical package across
32,428 RGBA pixels. All 53 symbol rasters pass the independent source verifier;
49 also match historical contexts using the same numeric palette bank. Four
historical entries have no equivalent same-bank reference context and are not
claimed independently reference-matched. Existing font, optional-font and symbol
regression suites also pass. Generated fixtures/images stay in ignored local roots.

Producer-only targeted runs: font decoder/package **19**, ROM symbols **120**, historical
Fonts **566**, optional-font UI **29**, existing Symbols **206** checks passed
(940 total). Both standalone exporter entry points also completed on disposable
copies of the required extracted resources. That earlier producer-only pass did
not perform a full ROM preparation, release build, commit or publication. Subsequent
integration evidence is recorded below and in `execution-2026-10-20/font-symbol-integration-2026-10-21.md`.

## Preparation / discovery integration

`Invoke-DqixRomPreparation.ps1` now runs `fonts` and `symbols` after extraction,
with exact-file-set SHA256 stage receipts bound to the ROM and application
fingerprint. Separate child processes avoid stale/duplicate compiled helpers;
the parent drains output, observes cancellation, and rejects nonzero exits or
timeouts. Failed/incomplete stages are retained, not treated as resumable success.

`New-DqixRomCheckpoint.ps1 -IncludeResourcePackages` pins both manifests and both
stage receipts in `ResourcePackages`. `DqixResourcePackages.ps1` enforces the fixed
package identities, ROM/fingerprint agreement, receipt file sets, manifest pins,
and source hashes. It also pins the extraction receipt and requires every native
resource source to match its original extraction record, not just a newly generated
package's self-consistent hashes. All paths remain relative and survive moves.
No arbitrary package directory or self-authored seal is used for automatic trust.

The initializer revalidates these bindings and both actual loaders/images before
reporting 539 font / 53 symbol entries. The main form receives those exact pins;
`-ValidateOnly` includes their counts. Conflicting explicit symbol overrides fail.
Legacy checkpoints without bindings retain their old optional behavior; upgrading
requires a new preparation build, not a silent private-package copy or edit.

The explicit public allowlist includes only producer/helper code, not generated
packages or tests. The ROM-free gate now registers 20 suites. Clean-room acceptance
requires both checkpoint resource bindings in addition to the nonempty catalog and
actual launcher validation.

## Remaining release gates

The isolated bundle/resource UI probe passes (real resources, synthetic catalog and
ROM identity); 20 ROM-free suites pass, and the strengthened resource receipt tests
pass 13 checks. The separate child-process cancellation/exit tests pass within the
24-check preparation suite. The final uninterrupted clean-room ROM run completed
successfully on 2026-10-22: 15,961 assets / 20,954 occurrences, actual launcher and
both resource packages validated (539 font / 53 symbol entries). It used the same
release manifest as the isolated resource/UI probe. Final-byte performance also
passes all configured budgets (2026-10-22); see `RELEASE-GATES-2026-10-22.md`.
Actual owner/DPI acceptance remains pending. Runtime
symbol palette proofs remain a separate research task: no generated candidate is
promoted by this integration. The previous frozen candidate does not contain this
work and its manual acceptance does not cover these changes.
