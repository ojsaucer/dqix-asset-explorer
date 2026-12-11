# Dragon Quest IX Asset Explorer V1.0 — release notes

A read-only browser and export tool for the USA Dragon Quest IX ROM (`YDQE`). It looks inside the
game's files and writes out what it finds. It never writes to the ROM, and it never installs anything.

## What it does today

- One download, `DQIXAssetExplorer.exe`. No .NET runtime, no PowerShell, no FFmpeg, no administrator
  rights, nothing installed.
- Everything it writes goes into one workspace folder that the user picks: the prepared build, the
  exports, the diagnostics and the temporary work.
- Prepare a ROM once (20 to 40 minutes), then browse textures, models, maps, fonts, symbols, audio and
  movies, and export each family: PNG, DAE/OBJ with MTL, JSON, WAV, MP4.
- A second launch reuses the prepared build and is fast.

## Measured numbers

| Number | Value | Where it comes from |
| --- | --- | --- |
| Download size | 136,619,008 bytes | `Release-DqixSingleFile.ps1` receipt, `artifacts\release.txt` |
| Start of the download, clean folder | 4.4 s for two starts | the guard run in the same command |
| Writes outside the workspace during that start | 0 files, measured in a private TEMP and LOCALAPPDATA | the guard run, 15 checks |
| Movie export from the download | 6,904,431 bytes, 00:01:39.67, 12 fps, decodes with exit 0 | `tests/v1-01/Test-DqixMovieOneFile.ps1` |
| Archive read (GPC2, 1,373 members) | 231 ms | `docs/specs/gpc2.md`, measured run |
| Prepared workspace | 15,680 assets, 20,578 occurrences, checkpoint `validated` | the owner's prepared build, `a5bbe96f69256d97\b-7cba6c682658` |
| Catalog open | under 5 s | the owner's run on that prepared build |
| Models | 13,108 | catalog count on that prepared build |
| Members behind NARC containers (not yet in the app) | 24,679 in 4,129 archives: `.chr` 12,201, `.nsarc` 975, other 11,362, `.pac` 141 | the NARC census, `docs/workbench/narc-census.md`; the app still refuses these until the reader lands |
| Sounds | 1,875 | catalog count on that prepared build |

## What ships with the download

The FFmpeg decoder and its licence travel inside the download and are placed in
`<workspace>\Runtime\tools` on the first start. A release also carries, beside the download:

- `FFmpeg-LICENSE.txt` — the licence text of the LGPL build that is shipped;
- `FFmpeg-NOTICE.txt` — the build note that names the source and the build date;
- `release.txt` — size, SHA-256, build date, the three file names and the workspace used for the
  guarded start.

The binary is never committed to the repository; a build copies it from `tools\ffmpeg`.

## Limits that stand

- USA `YDQE` only. The ROM SHA-256 must be `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Read only: no ROM write-back, no model replacement, no game runtime.
- A movie plays and exports only through the shipped FFmpeg; the tool does not decode Mobiclip itself.
- A texture or model that the reader refuses is reported with its offset and left out; nothing is
  replaced with a guess.
- The Models capture path has a known stall under investigation by the viewer owner. The movie path,
  which had the same symptom, is fixed and checked six runs in a row.

## How to run it

1. Copy the download to an empty folder.
2. Run it, choose a workspace folder, and choose your ROM.
3. Wait for preparation, then use the window.
4. The full steps for a fresh machine are in `docs/workbench/release-checklist.md`.
