# Changelog

Newest first. Each entry names the branch, the change and the proof that exists for it.

## 2026-12-14, branch `feat/movies-a2` (from `release/v1.0-integration` `5a76262`)

**Movies become a complete resource family, 6 of 6.**

- Added `DqixMovieResource.cs`: the movie contract (id, source path, container, codec, size, rate,
  frame count, duration = frames / rate, has-audio, export capability), a build-catalog reader that
  checks each row's size and SHA-256 against the file, a whole-file ROM locator, and an FFmpeg decode
  check of a produced MP4.
- `-FamilyProbe movie` now exports every `.mods` row of the build catalog, not three, decodes each
  written file, compares the decode with the container, and writes `movies-census.json`.
- `DqixMovieTools.Describe` prints the duration, so the Movies page shows frames / rate.
- Registered the new helper in `CompileAll2.ps1`, `dqix-release-files.json`,
  `DqixPreparationStages.ps1` (application-only, no stage key changed) and
  `src/DqixDesktop/Preparation/ApplicationFiles.cs`.
- Records: `docs/specs/movies-family.md`, `docs/release/census-movies.json`, this file, `BACKLOG.md`.

Proof: six rows `a006407` to `a006412` hashed against the catalog and found whole in the ROM at six
offsets; six MP4s written by `DqixMovieTools.ExportMp4`; every MP4 decoded to 1,196 / 285 / 285 /
2,310 / 1,960 / 1,960 frames with the duration the container implies; exit 0. App build named in the
census. Sound remains a named limit: no path reads it, and all six retail files are silent.

## Before this entry

See `docs/release/STATUS.md` for the integration state and `docs/release/INTEGRATION_LEDGER.md` for
the merge history. This file starts with the movies turn above.
