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
  SHA-256 `C4612F6A1EB721F1474469B536DA779168E300036A985D769B6CE08B84DC6483`, version 1.0.0.0.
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
The six files stay at `C:\Users\johnn\Desktop\v1-acceptance\movies-a2-b251v2\` with the census that
names them. The MP4s are not committed: they are generated output, 34.7 MB together.

Every MP4 is MPEG-4 Part 2 Simple Profile (`mp4v`), 256x192, at the source's rate, with one video
stream and no audio stream. The re-encode is at `-q:v 3`, so the picture is close to the original but
not the original.

## Does any path handle a movie with sound? No. It is a named limit.

- **Reader.** `DqixModsMovie` counts each chunk's audio-block count in `FrameAudioBlocks`, but the
  walk advances `cursor += 4 + payloadSize` and never skips those audio bytes. A file with audio
  would therefore land off the keyframe table and be refused: "MODS frame chunks end at X but the
  frame data ends at Y". Sound is not parsed.
- **Exporter.** `DqixMovieTools.ExportMp4` always passes `-an`, so a soundtrack would be dropped.
- **Player.** `DqixMoviePlayer.Play` asks for `-f rawvideo -pix_fmt yuv420p -` with no audio map. A
  probe of that exact argument shape on a synthetic file with an AAC track exits 0 and writes video
  frames only, so the sound is silently dropped, never decoded, never played.
- **Data.** All six retail files carry audio codec 0 and zero audio blocks in 285 to 2,310 chunks.

So no audio path exists, and none of the six needs one. This is the family's limit, not a defect.

## Reproduce

```bat
set BIN=src\DqixDesktop\bin\Release\net10.0-windows
xcopy /Y tools\ffmpeg\ffmpeg.exe %BIN%\tools\ffmpeg\
%BIN%\DQIXAssetExplorer.exe -FamilyProbe movie ^
  -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-clean\a5bbe96f69256d97\b-251d452f2153 ^
  -Out <a new empty folder> ^
  -RomPath C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds
```

Expected: `movie rows 6`, `movie files found 6 of 6`, six `exported` lines each ending
"verified against the container", `movies proved 6; refused or unverified 0; rows 6`, exit 0, and
`movies-census.json` in the output folder.

## What is still missing for a full 6/6

6 of 6 is met for export and decode. What the family still does not have:

1. **No sound path, by design.** A movie with audio would be refused by the reader today. Named limit.
2. **Picture fidelity is unproved.** No MP4 frame was compared with the game's own picture, and the
   player's own YCgCo conversion may convert a colour space FFmpeg already produced.
3. **The bitstream is FFmpeg's.** The frame counts and durations are container facts confirmed by a
   decode; the pictures are not read by this project.
4. **No windowed acceptance run.** Agent 4 runs the real acceptance; this turn used no window.
5. **The player was not proved on all six.** The page, the play button and the stop button were not
   driven here. Only the export and the decode were.
6. **One container version and one codec id.** `MODSN2`, another video codec id, and any file with
   audio are unproved.
