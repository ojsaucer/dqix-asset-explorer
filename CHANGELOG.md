# Changelog

> Agent 2's record from `feat/movies-a2`, kept as written. The release records are
> `docs/release/CHANGELOG.md` and `docs/release/STATUS.md`.

Newest first. Each entry names the branch, the change and the proof that exists for it.

## 2026-12-14, second pass, branch `feat/movies-a2`

**Movies: the player is proved on all six, and the batch and its cancel are measured.**

- `-MoviePlay <file>` drives the page's own `DqixMoviePlayer` and waits for the whole movie. All six
  presented their declared frame count at the declared rate (1,196/12, 285/15, 285/15, 2,310/12,
  1,960/12, 1,960/12), exit 0.
- `-MovieBatch` runs the product exporter over every catalog row in one pass, prints `progress i of 6`
  and writes the census. Six of six verified, `staging leftovers: 0`, exit 0. With `-CancelAfter 1`
  the cancel stopped movie 2 after 0.024 s: one MP4, no part file, no half-written file, no ffmpeg
  left, exit 3.
- Both switches read no prepared workspace and start no preparation. `-FamilyProbe movie` still works.
- `DqixMovieTools.Describe` prints the duration, so the Movies page shows frames / rate.
- `docs/workbench/resource-coverage-summary.json` gained an `ActiveFamily` block: six movie rows and
  the seven capabilities (discovery, identification, structural decode, meaningful preview, original
  extraction, standard export, full intersection), all PASS, totals 6 each.
- `docs/workbench/movies-acceptance-2026-12-14.md` is the screen procedure for Agent 4.
- Wording settled: a file with audio blocks is **refused** by the chunk walk, and the exporter would
  drop a soundtrack **silently** with `-an`; both are stated. Picture fidelity rests on the one shipped
  FFmpeg decoder, so a re-decode cannot prove it.
- The new helper stays out of `CompileAll2.ps1`, `dqix-release-files.json`, `DqixPreparationStages.ps1`
  and `ApplicationFiles.cs`, because editing those changes the `textures` stage key and forces
  re-preparation. Only the application compiles it.
- **Incident:** an interrupted measurement re-prepared `textures` in build `b-251d452f2153`. The catalog
  was restored to its 77,360 rows, but the textures receipt is gone and `INCOMPLETE.txt` remains, so a
  fresh preparation is needed. See `docs/release/STATUS.md`.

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
