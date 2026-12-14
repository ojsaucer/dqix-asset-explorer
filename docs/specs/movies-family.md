# The movie family, contract and measured record

Date: 2026-12-14. Branch `feat/movies-a2`, based on `release/v1.0-integration` at `5a76262`.
Agent 2, resource engineering, movies. Six movies, all of them proved.

## What the application already had, and what this turn added

Read first, not rewritten:

| Piece | Where | What it proves |
| --- | --- | --- |
| Container reader `DqixModsMovie` | `src/DqixDesktop/DqixModelResources.cs` (and the root helper copy) | Reads the MODS header, walks one chunk per frame, requires the walk to land exactly on the keyframe table and to find the declared frame count, parses the keyframe table. Refuses a file that disagrees. |
| Mobiclip header reader `DqixMobiclip` | `DqixMobiclip.cs` | Reads the first bits of one frame payload (intra/inter, quantizer). Refuses to guess the body. |
| Converter rule and probe `DqixMovieTools` | `DqixMovieTools.cs` | Finds the shipped FFmpeg, asks it for the `mods` demuxer and `mobiclip` decoder, and names a build that lacks either. |
| Export path `DqixMovieTools.ExportMp4` | `DqixMovieTools.cs` | Writes the MP4 to a part file in `Staging\movies`, moves it into place only on FFmpeg exit 0, refuses an existing destination. |
| Player `DqixMoviePlayer` | `DqixMovieTools.cs` | Pipes `yuv420p` frames from FFmpeg and paints them at the file's rate. |
| Movies page | `src/DqixDesktop/Shell/MoviesPage.cs` | Lists `.mods` files, shows the container sentence, plays and exports through the same two classes. |
| Headless probe | `src/DqixDesktop/Program.cs` `-MovieProbe`, `-FamilyProbe movie` | One movie through export and a null decode; the family probe exported up to three files with no decode proof. |

Added this turn, to settle the contract and make the family proof complete:

- `DqixMovieResource.cs`: the contract record, the build-catalog reader with per-row hash checks, the
  ROM locator, and the FFmpeg decode check of a produced file.
- `-FamilyProbe movie` now exports every `.mods` row (not three), decodes each written file, compares
  the decode with the container's own numbers, and writes `movies-census.json` beside the MP4s.
- `DqixMovieTools.Describe` now prints the duration, so the page shows frames / rate.

## The contract

One record per movie, consumed by the page, the probes and the census:

```
Id           build catalog id, a006407 to a006412
Source       catalog path below the unpacked data root, e.g. data\movie\xenlon_OP_A.mods
Path         the file on disk
Container    the six magic bytes, MODSN3 in all six
Codec        the video codec id from the header, 10, named Mobiclip
Width, Height, FrameRate, FrameCount, KeyFrameCount    the header's own numbers
Duration     FrameCount / FrameRate. The container holds no timestamp, so this is the only
             duration the bytes describe. It is computed, never stored, and the page now shows it.
HasAudio     audio codec id is not 0, or any chunk declares audio blocks. False in all six.
Export       MP4 (MPEG-4 Part 2), one video track, no audio track; proved by a decode
```

The app never showed a duration before this turn. The rule is exact: `durationSeconds =
frameCount / frameRate`. For 1,196 frames at 12 fps that is 99.666667 s; the display text
`00:01:39.666` is the same number cut to milliseconds. No other timing exists in these bytes.

## Population check

Checked against `b-251d452f2153\TEXTURE_EXPORT\files.csv` and the ROM:

- Rows whose extension is `.mods`: **6**, ids `a006407` to `a006412`. Row `a006406`
  (`movielist.bin`, 384 bytes, `.bin`) is not a movie.
- Every row's `Bytes` and `SHA256` matches the file on disk. A mismatch is a refusal in the reader.
- Every whole file was found inside the ROM in one pass, 6 of 6, at the offsets below. The ROM is
  268,435,456 bytes, SHA-256 `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`
  (`YDQE`, the owner's copy). Nothing was copied out of it and nothing was written to it.

| Id | File | Bytes | ROM offset |
| --- | --- | ---: | ---: |
| a006407 | TD_nouhin_DS_form.mods | 1,898,140 | 203,843,072 (`0xC266600`) |
| a006408 | to_be_conteinued_A.mods | 245,148 | 205,742,080 (`0xC436000`) |
| a006409 | to_be_conteinued_B.mods | 154,760 | 205,987,328 (`0xC471E00`) |
| a006410 | xenlon_DR_henshu_DS.mods | 4,470,876 | 206,142,464 (`0xC497C00`) |
| a006411 | xenlon_OP_A.mods | 1,973,308 | 210,613,760 (`0xC8DB600`) |
| a006412 | xenlon_OP_B.mods | 2,218,764 | 212,587,520 (`0xCABD400`) |

## Export results, 6 of 6

Produced by the application's own export path (`DqixMovieTools.ExportMp4`, the method the Movies
page calls) on 2026-12-14, from the build named in `docs/release/census-movies.json`:

- App: `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe`, 162,816 bytes,
  SHA-256 `D590E78DE78966D55A081F9787A0E96C19520A31965611298334D384B55E158D`, version 1.0.0.0.
- FFmpeg: `tools\ffmpeg\ffmpeg.exe` beside the exe, version `N-129650-g2b5f17425f-20261208`,
  SHA-256 `6E1E81C2A3968D6BC365A6EE2ACD00578E8882751BD25B68DDBF13062B15D15D`, `mods` demuxer and
  `mobiclip` decoder both present.

Each MP4 was then decoded again by that FFmpeg (`-f null -`), and the decode's frame count, duration,
size and rate were compared with the container's header. All six agree.

| Id | MP4 bytes | MP4 SHA-256 | Decoded frames | Decoded duration | Duration from header |
| --- | ---: | --- | ---: | ---: | ---: |
| a006407 | 6,904,431 | `070F3AB42D655C123AF31BDF4F8928AAD74716C02CA7AA1C97E97BA3A92F003C` | 1,196 | 99.666667 s | 1,196 / 12 = 99.666667 s |
| a006408 | 302,152 | `333B16F35BA634ED2E8F4DFC91FDE37E9951CEC743052D12A9EFD363C6D32247` | 285 | 19.000000 s | 285 / 15 = 19 s |
| a006409 | 133,143 | `27A2CE32799C1FF81FD551FF5AD95B8242486CC63BEE3C503FB51AE6F964873A` | 285 | 19.000000 s | 285 / 15 = 19 s |
| a006410 | 11,647,051 | `911F09FF9926DF063A9900C5E01A2D8E06FEBB9ACCD8EC6C57AE8AA4733378A7` | 2,310 | 192.500000 s | 2,310 / 12 = 192.5 s |
| a006411 | 8,453,544 | `7345D750BECF0B11135D115EF9BD38E0FD780FB250F3D1B50BD37A3432A187C4` | 1,960 | 163.333333 s | 1,960 / 12 = 163.333333 s |
| a006412 | 7,286,690 | `1CE29F56502AA2CE2FA934CCFD0755808B951130F1A49901A2E707C7FCFB3DFC` | 1,960 | 163.333333 s | 1,960 / 12 = 163.333333 s |

Totals: 7,996 frames, 656.833333 s (10 min 56.8 s), 0 audio streams, 6 of 6 verified, 0 refused.
The six files stay at `C:\Users\johnn\Desktop\v1-acceptance\movies-a2-b251v3\` with the census that
names them. The MP4s are not committed: they are generated output, 34.7 MB together.

Every MP4 is MPEG-4 Part 2 Simple Profile (`mp4v`), 256x192, at the source's rate, with one video
stream and no audio stream. The re-encode is at `-q:v 3`, so the picture is close to the original but
not the original.

## A movie with sound: the reader refuses it, and the exporter would drop it silently

These are two different behaviours and both are named here.

- **Reader: a deliberate refusal.** `DqixModsMovie` counts each chunk's audio-block count in
  `FrameAudioBlocks`, but the walk advances `cursor += 4 + payloadSize` and never skips those audio
  bytes. A file that carries audio blocks therefore lands off the keyframe table and is **refused**:
  "MODS frame chunks end at X but the frame data ends at Y". That is a refusal by design, not a silent
  drop: no audio is parsed, so the file is not described.
- **Exporter: a silent drop, and it is not hidden.** `DqixMovieTools.ExportMp4` always passes `-an`.
  A movie that somehow reached the exporter with a soundtrack would lose that sound without a
  message. A probe of the exporter's exact argument shape on a synthetic file with an AAC track
  exited 0 and wrote one video track. This is the behaviour a future audio path must replace.
- **Player: the sound is dropped too.** `DqixMoviePlayer.Play` asks for `-f rawvideo -pix_fmt
  yuv420p -` with no audio map, so the same synthetic probe wrote video frames only.
- **Data.** All six retail files carry audio codec 0 and zero audio blocks in 285 to 2,310 chunks.

So the family is silent: a sound movie is refused before export, and the exporter would drop the
sound if one reached it. None of the six needs an audio path.

## Playback, six of six (2026-12-14)

`-MoviePlay` drives the page's own `DqixMoviePlayer` on one file and waits until the decoder child has
finished and the frame count stops moving. Every movie presented its declared frame count, at the
rate the container declares.

| Movie | Declared frames | Frames presented | Rate used | Play seconds |
| --- | ---: | ---: | ---: | ---: |
| TD_nouhin_DS_form | 1,196 | 1,196 | 12 fps | 5.932 |
| to_be_conteinued_A | 285 | 285 | 15 fps | 2.622 |
| to_be_conteinued_B | 285 | 285 | 15 fps | 3.045 |
| xenlon_DR_henshu_DS | 2,310 | 2,310 | 12 fps | 6.120 |
| xenlon_OP_A | 1,960 | 1,960 | 12 fps | 5.656 |
| xenlon_OP_B | 1,960 | 1,960 | 12 fps | 6.358 |

The seconds are how long the decode took, not the film's length. The player consumes frames as fast
as FFmpeg produces them and paints the newest one at the file's rate, so 99.7 s of movie is decoded in
about 6 s. The content's duration stays frames / rate, and the exported MP4 keeps it.

## Batch export, and what a cancel does

`-MovieBatch` runs `DqixMovieTools.ExportMp4` over every catalog row in one pass. Measured 2026-12-14:

- Progress: one `progress i of 6: <id> <file>` line before each movie and one `progress i of 6: done in
  N s` after it. Measured times: 1.574, 0.396, 0.415, 2.111, 1.497, 1.732 s.
- End: `staging leftovers: 0 item(s)`, `mp4 files written: 6 of 6`, `movies proved 6; refused or
  unverified 0; rows 6`, exit 0.

With `-CancelAfter 1` the cancel was armed before the first movie:

- Movie 1 finished in 1.176 s. The cancel fired during movie 2, 0.024 s in.
- Output: `cancelled: a006408 stopped after 0.024 s; the export did not move a file to
  ...\to_be_conteinued_A.mp4`, then `staging leftovers: 0 item(s)`, `mp4 files written: 1 of 6`,
  `batch cancelled after 2 of 6`, exit 3.
- The destination folder held only `TD_nouhin_DS_form.mp4` and the census file. The staging folder
  held no part file, the destination held no half-written MP4, and no `ffmpeg.exe` process remained.
  (`batch cancelled after 2 of 6` counts the movie the cancel stopped; one MP4 was written.)

## Reproduce

```bat
set BIN=src\DqixDesktop\bin\Release\net10.0-windows
xcopy /Y tools\ffmpeg\ffmpeg.exe %BIN%\tools\ffmpeg\
set BUILD=C:\Users\johnn\Desktop\v1-acceptance\ws-clean\a5bbe96f69256d97\b-251d452f2153

rem Batch export of all six, with progress, no prepared workspace read and no preparation started
%BIN%\DQIXAssetExplorer.exe -MovieBatch -Build "%BUILD%" -Out <a new empty folder> ^
  -Staging %TEMP%\movie-staging -RomPath C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds

rem One movie through the page's own player
%BIN%\DQIXAssetExplorer.exe -MoviePlay "%BUILD%\UNPACKED\data\data\movie\xenlon_OP_A.mods" ^
  -Out <a new empty folder> -Staging %TEMP%\movie-staging

rem The same batch with a cancel armed after 1 second
%BIN%\DQIXAssetExplorer.exe -MovieBatch -Build "%BUILD%" -Out <another new empty folder> ^
  -Staging %TEMP%\movie-staging -CancelAfter 1
```

Expected for the batch: `movie rows 6`, `progress 1 of 6` to `progress 6 of 6`, six `exported` lines
each ending "verified against the container", `staging leftovers: 0 item(s)`, `mp4 files written: 6 of 6`,
`movies proved 6; refused or unverified 0; rows 6`, exit 0, and `movies-census.json` in the output folder.

Expected for the play: `frames shown` equal to `declared frames`, the declared `player rate`, exit 0.

The older `-FamilyProbe movie` path still works and now does the same six exports and decodes, but it
opens the prepared workspace through startup, so the two switches above are the ones to use when a
build must not be touched.

## What is still missing for a full 6/6

6 of 6 is met for export and decode. What the family still does not have:

1. **Sound is refused, not supported.** A file with audio blocks is refused by the chunk walk, and the
   exporter would drop a soundtrack silently (`-an`). All six retail files are silent.
2. **Fidelity rests on one decoder.** The only Mobiclip decoder here is the shipped FFmpeg
   `N-129650-g2b5f17425f-20261208`. The player and the MP4 both come from it, so the re-decode of each
   MP4 proves the file decodes and matches the container's frame count and duration. It does not prove
   the picture is faithful: the same tool cannot check itself. A faithful-picture claim needs a second,
   independent decoder; tell the owner before one is used.
3. **The bitstream is FFmpeg's.** The frame counts and durations are container facts confirmed by a
   decode; the pictures are not read by this project.
4. **The player ran headless, not on screen.** `-MoviePlay` drove `DqixMoviePlayer` on all six, but a
   person did not open a window, and Stop was not clicked. Agent 4 runs the screen acceptance:
   `docs/workbench/movies-acceptance-2026-12-14.md`.
5. **One container version and one codec id.** `MODSN2`, another video codec id, and any file with
   audio are unproved.
