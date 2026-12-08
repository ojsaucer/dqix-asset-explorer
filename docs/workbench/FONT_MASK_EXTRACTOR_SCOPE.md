# Font Mask Extractor — Scoped Implementation Plan

> Historical proposal, superseded by `FONT_SYMBOL_ROM_PRODUCERS.md` (2026-10-21).
> Its guessed dimensions/bank counts and eight-glyph GP2 assumption were incorrect.
> The implemented decoder produces s7 (245), me (242), and f8 (52) entries.
> **Do not package FONT_MASK_LIBRARY or any generated game imagery in a release.**
> Ship producer code; generate data locally. Implementation/validation status and
> the remaining pipeline integration work are recorded in the replacement document.

**Date:** 2026-10-21  
**Goal:** Add a ROM-backed font mask extractor to the preparation pipeline so the public bundle includes `FONT_MASK_LIBRARY` without requiring a separately prepared private package.

---

## 1. Input Sources (ROM data)

From `Build-DqixFontLibrary.ps1`, the 5 source files under `data/data/pack_lv5/`:
| File | Role | Bank |
|------|------|------|
| `fi_s7.bin` | Primary font bank (proportional) | fi_s7 / fi |
| `fi_me.bin` | Supplemental font bank (proportional) | fi_me / fi |
| `fd_s7.bin` | Primary font bank (fixed-width) | fd_s7 / fd |
| `fd_me.bin` | Supplemental font bank (fixed-width) | fd_me / fd |
| `font_lv5.gp2` | GP2 archive with additional font data | (archive) |

All located at `data/data/pack_lv5/` in the unpacked ROM.

---

## 2. Target Output: `FONT_MASK_LIBRARY` package

Structure (matching current sealed package):
```
FONT_MASK_LIBRARY/
├── manifest.json          # Schema v1, 539 entries (537 PNG + 2 metadata), 127 spacing
├── seal.json              # Schema v1, manifest hash, counts
├── masks/
│   ├── fi-000.png ... fi-XXX.png
│   ├── fi_me-XXX.png
│   ├── fd-XXX.png
│   ├── fd_me-XXX.png
│   └── f8-XXX.png (8 entries, unresolved/eight-proof)
├── evidence/
│   ├── coverage-report.json
│   ├── eight-report.json
│   ├── meanings-report.json
│   └── proportional-report.json
├── manifest.json
├── seal.json
└── sources (in manifest)
```

Current sealed package stats (from `Build-DqixFontLibrary.ps1`):
- 539 entries (537 PNG + 2 metadata-only)
- 127 spacing records
- 3 proportional banks (fi, fi_me) + 2 fixed banks (fd, fd_me) + 1 unresolved bank (f8)
- 5 source files + 4 evidence files

---

## 3. ROM Data Format (from decomp leads)

Relevant decomp structures (pin `bde5d45`):
- `FontBankLoader` — loads primary/supplemental font banks with per-variant tasks
- `FontGlyphTable` — `glyphWidth`, `glyphHeight`, `glyphCount`, `keys`, `glyphs`
- `GlyphMetrics` — `rowHeight`, `columnWidth`, `displayMode`
- `GlyphBitmapContext` — glyph buffer + color scheme

File formats (from decomp):
- Bank files (`.bin`) — raw glyph bitmap data + index tables
- `font_lv5.gp2` — GP2 archive containing additional font data

---

## 4. Scope: Minimal Viable Extractor (ROM → FONT_MASK_LIBRARY)

### Phase 1: Bank parser (core)
- Parse the 4 `.bin` bank files (`fi_s7.bin`, `fi_me.bin`, `fd_s7.bin`, `fd_me.bin`)
- Parse `font_lv5.gp2` (GP2 archive) for additional glyph data
- Extract per-glyph bitmap data, dimensions, and index mapping
- Output: per-glyph raw bitmap bytes + dimensions + bank/index identity

### Phase 2: Mask PNG generation
- Convert raw glyph bitmaps to 1-bit PNG (white/transparent)
- Naming: `{bank}-{index:D3}.png` (e.g., `fi-000.png`, `fd-042.png`, `f8-007.png`)
- Bank naming: `fi`, `fi_me` → `fi`; `fd`, `fd_me` → `fd`; GP2 extras → `f8`

### Phase 3: Evidence reconstruction
- Reconstruct evidence JSON from ROM data (or carry forward historical evidence)
- Spacing records from glyph metrics
- Source/evidence file hashes

### Phase 4: Manifest & seal
- Generate `manifest.json` (schema v1, exact field names)
- Generate `seal.json` with manifest SHA256
- Exact match to existing sealed package structure

### Phase 5: Pipeline integration
- Add as a stage in `Invoke-DqixRomPreparation.ps1`
- Output to `FONT_MASK_LIBRARY` under data workspace
- Run after texture extraction, before library stage

---

## 4. Acceptance Criteria

| Check | Pass Condition |
|-------|----------------|
| Package created | `FONT_MASK_LIBRARY/manifest.json` exists with correct schema |
| Entry count | 539 entries (537 PNG + 2 metadata) |
| Mask files | 537 PNGs in `masks/` with correct naming |
| Dimensions | All masks match bank dimensions (fi/fi_me: 8×12?; fd/fd_me: 8×12?; f8: 8×12?) |
| Hash integrity | `seal.json` manifest hash matches computed hash |
| Pipeline integration | Runs as a preparation stage; output under data workspace |

---

## 5. Implementation Tasks

| Task | Description | Owner |
|------|-------------|-------|
| 1 | Write C# `FontBankParser` for 4 `.bin` formats | You |
| 2 | Extract glyph bitmaps from `font_lv5.gp2` (GP2) | You |
| 3 | Generate 1-bit PNG masks with correct naming | You |
| 4 | Reconstruct evidence JSON or carry forward historical | You |
| 4 | Generate `manifest.json` + `seal.json` | You |
| 5 | Add preparation stage `Export-DqixFontMasks.ps1` | You |
| 5 | Integrate into `Invoke-DqixRomPreparation.ps1` | You |
| 6 | Add tests: `Test-DqixFontMasks.ps1` | You |

---

## 5. Risks & Unknowns

| Risk | Mitigation |
|------|------------|
| Bank format not fully understood | Start with parser for known banks (fi/fd); defer GP2 until later |
| Glyph mapping to Unicode | Defer Unicode mapping; output raw glyph index + bank |
| Color scheme / palette | Font masks are 1-bit occupancy; palette is handled by viewer |
| GP2 archive format | Use existing `DqixGp2Extractor` if available |
| Per-glyph metrics (spacing) | Reconstruct from glyph width/advance in bank data |

---

## 6. Acceptance Test (Minimal)

```powershell
# After running preparation:
$lib = [DqixFontLibrary]::new("FONT_MASK_LIBRARY", $textures)
$lib.FontsAvailable      # true
$lib.Manifest.EntryCount -eq 539
$lib.Manifest.PngCount   -eq 537
$lib.ById.Count          -eq 539
(Get-ChildItem "FONT_MASK_LIBRARY\masks" *.png).Count -eq 537
(Get-FileHash "FONT_MASK_LIBRARY\manifest.json").Hash -eq (Get-Content FONT_MASK_LIBRARY\seal.json | ConvertFrom-Json).ManifestSHA256
```

---

## 6. Deliverables

1. `DqixFontMaskExtractor.cs` — C# parser/extractor (compilable via `Add-Type`)
2. `Export-DqixFontMasks.ps1` — PowerShell wrapper for preparation pipeline
3. `Test-DqixFontMasks.ps1` — synthetic + real-data tests
4. Pipeline integration in `Invoke-DqixRomPreparation.ps1`
5. Updated `dqix-release-files.json` to include `FONT_MASK_LIBRARY` in release

---

## 7. Out of Scope (Deferred)

- Unicode mapping / character identity (deferred to research tool)
- Proportional font rendering (viewer already handles)
- GP2 internal format reverse-engineering (if not needed for masks)
- Battle UI / Symbols package (separate scope)

---

**Status:** Ready for implementation. No ROM preparation or external dependencies required beyond the unpacked ROM. The existing `Build-DqixFontLibrary.ps1` and evidence files document the exact output format.
