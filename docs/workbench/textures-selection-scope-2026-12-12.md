# Textures: selection scope, and another export read back, 2026-12-12

## Rule now in the code

- **"Select all matches" acts on the rows on the page.** It walks the visible grid rows and reports
  `Selected N of M matches: this page only. Change the page or the filter to reach the rest.`
- **"Select entire catalog"** is a separate button, clearly named, and reports
  `Selected all M matches, not just this page.`
- The export status names the scope it used: `Verified export complete: N of M selected original PNGs, ...`

## Read-back

Selection after "Select all matches" on page 1 of 99 rows: **100 asset ids** (99 rows plus one row
picked earlier in the same session), against 15,680 before the change. The scope fix works.

Export of that selection, read back from disk:

```
Unclassified_bt_combo1_en_f000_part00_ed16ff7959f4847d_bt_combo1_en_f000_part00.png
signature 89504e470d0a1a0a   width 32   height 16   bytes 215
sha256 6e64f3c23487d40e6464cf29f7ca51a5f8b88280f5589099c99f1e3be8e20d41
```

`TEXTURE CHECKS: 0 problem(s)`.

## Why the file count is not the selection count

The export runs on a worker. The probe's process exits when its last step prints, which ends the
worker part-way. The folder held 4 PNGs at the first check and 13 shortly after; the run that wrote
108 PNGs did the same. This affects the **probe**, not a user, who keeps the window open.

## Still open

- The probe still cannot read the page status line (`TextureStatus` is not in the tree it searches),
  so the new wording is set in code but not read back through a control.
- Sprite frame step and sprite export remain unproved. The sprite page shows one source because
  `spriteSource` is built from the selected texture's occurrences; the workspace-wide sprite count
  appears in the page status line as `N / <total> sprite sources`.
