# Textures: the export is proved, and why it looked broken, 2026-12-12

## A PNG on disk, read back

```
textures/DqixTextureSelection_20261212_124309_.../textures/Characters_02_dec86fc556374544_02.png
signature 89504e470d0a1a0a   (PNG)
width 256   height 256   bytes 16,746
sha256 36316fa7ffab706c055f1e529f29f90a9c274e1e9ec703d5f617494dfa796fa1
```

The export wrote **108 PNGs** and an `export-report.json` in the same folder. Another file from the
same run: `Effects_010100500_01_57855fb9d14b652c_010100500_01.png`, 32×32, 315 bytes, sha256
`d0cfb83e00ce4b3459d2b3591b417c44b7ee109cda92d1cfb0500490f9db0fd5`.

## Why the earlier runs exported nothing

`DqixTextureViewer.cs` exists twice: at the repository root and in `src/DqixDesktop`. **The build
compiles the `src/DqixDesktop` copy.** Every fix I put into the root copy (folder creation, the honest
empty result, the DIAG lines) did nothing. Once the same edits were applied to the compiled copy, the
export wrote files on the first run.

This is the second time this pair has caught me; the model resources pair caught me the same way
earlier in the day.

## What the app now says

The export path sets one of three outcomes in the page's status line:

- `Verified export complete: N original PNGs, M occurrences. <folder>`
- `Nothing was exported: the selection named no original PNGs that could be written.`
- `Export failed: <reason> Nothing was written.`
- `Cannot create the export folder <path>: <reason>. Nothing was exported.`

A temporary line labelled `DIAG export: ...` prints the selection size, the folder, the result counts
and any failure to the log. It must be removed before a release.

## Still open

- The probe cannot read the status line: `Controls.Find("TextureStatus")` returns nothing, so the
  label is not a child of the shell in the tree the probe searches. The words are set; the probe
  cannot yet confirm them.
- "Select all matches" with no filter selected **15,680 assets** while the page showed **99**. That is
  a scope hazard for a real user: the button acts on the whole catalog, not the visible page.
- `DqixTextureViewer.cs` drift: 2,294 lines in 107 hunks against the pinned 2,020 in 86.
