# Request: prepared-workspace artifacts for the ROM-gated backlog

## Start here

Run the collection block in section 1 first - it builds the bundle and writes its
manifest; put the bundle anywhere outside your workspace (the example below uses
`D:\dqix-owner-bundle`) and then run this one command against that path:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixBundleReadiness.ps1 `
    -BundlePath 'D:\dqix-owner-bundle' -ReceiptDirectory 'D:\dqix-owner-bundle-receipts'
```

It runs the intake and the eight reconciliations in order and stops at the first
refusal, printing the step, the question it was answering and its reason; send
that verdict line and the receipt directory back. Section 6 lists what to send.

Every ROM-free suite in this repository is green (see the gate). What remains in
the handoff cannot be advanced without data that only exists after a preparation
run against your own ROM. This document lists exactly what to send, in what
layout, so one collection pass unblocks all of it.

**Nothing here requires you to send the ROM, a save file, or an emulator image.**
The artifacts are derived data from a workspace you already produced.

## 1. What to collect

A preparation build lives under `<data-root>\<scope>\b-<hash>\` and contains the
stage directories declared in `DqixPreparationStages.ps1`. The bundle below is
that directory minus `UNPACKED` plus one generated listing; `UNPACKED` is the
bulk of the bytes and only its listing is needed.

Create the bundle next to your workspace (not inside it), then hash it:

```powershell
$build = '<data-root>\<scope>\b-<hash>'          # the active build directory
$bundle = 'D:\dqix-owner-bundle'                  # anywhere outside the workspace
$dirs = 'checkpoint','TEXTURE_LIBRARY','TEXTURE_METADATA','TEXTURE_EXPORT',
        'TEXTURE_2D','TEXTURE_MAPS','TEXTURE_CANDIDATES','TEXTURE_CONTEXT',
        'FONT_MASK_LIBRARY','SYMBOL_LIBRARY_ROM'
New-Item -ItemType Directory -Force -Path $bundle | Out-Null
foreach ($d in $dirs) {
    $source = Join-Path $build $d
    if (Test-Path -LiteralPath $source) {
        # Copy the contents into a directory of the same name. Copy-Item with a
        # directory destination that already exists would nest the source inside
        # it (checkpoint\checkpoint\...), which the intake would then refuse.
        $target = Join-Path $bundle $d
        if (-not (Test-Path -LiteralPath $target)) { New-Item -ItemType Directory -Force -Path $target | Out-Null }
        Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force
    }
}
# The UNPACKED listing is required; the files themselves are not.
Get-ChildItem -LiteralPath (Join-Path $build 'UNPACKED') -Recurse -File |
    Select-Object FullName, Length,
        @{ Name = 'SHA256'; Expression = { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } } |
    Export-Csv -LiteralPath (Join-Path $bundle 'UNPACKED-listing.csv') -NoTypeInformation -Encoding UTF8
# Manifest of the bundle itself. The manifest is excluded: Export-Csv creates the
# file before the enumeration runs, so without the filter the manifest lists itself
# with a hash that changes every run.
Get-ChildItem -LiteralPath $bundle -Recurse -File |
    Where-Object Name -ne 'bundle-manifest.csv' |
    Select-Object FullName, Length,
        @{ Name = 'SHA256'; Expression = { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } } |
    Export-Csv -LiteralPath (Join-Path $bundle 'bundle-manifest.csv') -NoTypeInformation -Encoding UTF8
```

Send the directory as an archive, or share it; it is read-only input. If a listed
stage directory does not exist in your build, say which one — the code tolerates
absence, and knowing which are missing is itself a measurement.

## 2. Which item needs which artifact

Paths are relative to the bundle root. Everything is read-only; nothing is copied
back into your workspace and nothing is committed to the repository.

| Item | Needs | Why |
|---|---|---|
| P1-01 root ROM inventory and archive graph | `UNPACKED-listing.csv`, `checkpoint/summary.json`, `TEXTURE_EXPORT/files.csv` | The listing is the FAT-derived file set; `files.csv` carries the per-file signature/size/hash rows recorded during extraction. Reconciling unnamed and overlay entries needs both. |
| P1-02 recursive archive/compression enumeration | `TEXTURE_EXPORT/files.csv`, `TEXTURE_EXPORT/summary.json`, `TEXTURE_EXPORT/conversions.csv` (if present) | Member counts, bytes and duplicate occurrence paths per container, plus the unresolved entries that were never converted. |
| P2-02 native SDAT inventory | `UNPACKED-listing.csv` rows whose extension is `sdat`/`swav`/`swar`/`sseq`/`sbnk`/`strm`, and the files themselves if the listing shows fewer than 200 | SDAT is inventoried from the archive and its members; the listing proves which archive the build actually extracted. |
| P2-03 audio preview/export | the same audio files as P2-02 | Playback/render work needs the native containers, not a summary. |
| P2-04 video | `UNPACKED-listing.csv` rows for video extensions (`mods`, `thp`, `vx`), plus the files if under 200 MB total | Confirms what video inventory exists before any decoder is chosen. |
| P2-05 3D model and animation export | `TEXTURE_EXPORT/files.csv` rows with `BMD0`/`BTX0` signatures, plus the corresponding `UNPACKED` files | Model work needs the native members and the build's own record of which containers held them. |
| P2-06 graphics fidelity | `TEXTURE_CANDIDATES`, `TEXTURE_CONTEXT`, `TEXTURE_METADATA`, `checkpoint/assets.csv`, `checkpoint/occurrences.csv` | Palette/context evidence and the admitted-versus-candidate distinction. |
| P2-07 maps, areas, collision | `TEXTURE_MAPS`, `UNPACKED-listing.csv`, `checkpoint/summary.json` | Area resources and the map-source inventory the build already produced. |
| P2-08 text, scripts, structured data | `UNPACKED-listing.csv` with a size breakdown by extension, plus `TEXTURE_EXPORT/files.csv` | The formats are unknown until the inventory says which extensions and sizes exist. |
| P2-09 remaining unknown formats | `TEXTURE_EXPORT/files.csv` rows whose `Format`/signature is unresolved, plus `TEXTURE_EXPORT/summary.json` | The unresolved occurrence list is the work queue, prioritized by bytes and occurrences. |
| P3-01 verified relationships and player assembly | `checkpoint/assets.csv`, `checkpoint/occurrences.csv`, `checkpoint/obg-sources.csv`, `TEXTURE_LIBRARY` | Joins between equipment, monsters, areas and sound run on the checkpoint's own identity rows. |
| P3-02 clean-room and manual certification | a fresh `Test-DqixCleanRoom.ps1 -RomPath <rom>` receipt, produced by you (20-40 min) | The clean room needs your ROM and your approval; the synthetic half is already gated. |

## 3. Format expectations

- CSV files keep the header row the build wrote; do not re-save them from Excel.
- `UNPACKED-listing.csv` and `bundle-manifest.csv` are the two files this request
  generates; every other file is copied unchanged.
- Hashes are SHA256, uppercase hex, as `Get-FileHash` returns them.
- Relative paths inside `checkpoint/*.csv` stay relative; do not rewrite them to
  absolute paths.

## 4. What happens with the bundle

1. Each artifact is hashed and compared against `bundle-manifest.csv` before use;
   a mismatch is reported, never repaired silently.
2. The work is read-only: no file in the bundle is modified, and no ROM is read.
3. Findings land as gated suites with measured counts and, where they can only be
   reproduced with your data, as `real-checkpoint` suites that stay out of the
   gate until they pass unattended.
4. Nothing from the bundle is committed. Tests reference the bundle by an
   environment variable or parameter, never by a path in the repository.

## 5. What is not needed

- the ROM image itself;
- save files, emulator state, or screenshots;
- `UNPACKED` contents beyond the listing, unless the table above names a specific
  file set (audio, video, BMD/BTX) and the listing shows it is small enough to
  send.

## 6. What to send, and where to put it

1. Run the block in section 1. It reads your existing prepared build and writes
   `D:\dqix-owner-bundle` (or any path outside the workspace) plus
   `UNPACKED-listing.csv` and `bundle-manifest.csv`.
2. Zip that directory, or just leave it in place and tell me the path. Nothing
   else is needed — no ROM image, no saves, no screenshots.
3. I run the intake check first, on that exact directory:
   `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixOwnerBundle.ps1 -BundlePath <your path> -ReceiptPath <somewhere new>.json`
4. It refuses, by name, if any manifest hash or length does not match the file on
   disk, if `checkpoint`, `TEXTURE_EXPORT` or `TEXTURE_LIBRARY` is absent, if a
   required checkpoint file is missing, if `assets.csv` or `occurrences.csv` lacks
   its identity columns, or if the ROM SHA256 disagrees between
   `checkpoint/summary.json` and `checkpoint/viewer-checkpoint.json`. A refusal
   tells you exactly which file to re-copy, so one re-run finishes the job.
5. An accepted run prints the file count, verified count, byte total and the ROM
   SHA256 it accepted, and writes those numbers to the receipt. That receipt is
   the starting point for every ROM-gated item, and no item begins before it
   exists.
