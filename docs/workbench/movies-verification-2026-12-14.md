# Movie family, independent verification (2026-12-14)

Agent 4's signature on the movie evidence produced by Agent 2. Measurement only. No app code, suite
or record of another agent was edited. No window was opened. The damaged workspace `b-251d452f2153`
was not read, measured or touched.

Workspace for every number here: `DQIX_DATA/a5bbe96f69256d97`, build `b-0cf8eb52468f`.
Sources: its `UNPACKED/data/data/movie`. MP4s: `C:\Users\johnn\Desktop\v1-acceptance\movies-a2-b251v3`,
written by Agent 2; I hashed and decoded them here.

QA verified that the six `.mods` files in `b-0cf8eb52468f` hash identically to the ones in
`b-50987fd22d0f-35e64eab`, so every number below carries to the accepted build unchanged.

## What I compared with

- `docs/release/census-movies.json` in the `feat/movies-a2` worktree (read only).
- `docs/workbench/movies-acceptance-2026-12-14.md` in the same worktree (read only).
- `docs/workbench/resource-coverage-summary.json` in the same worktree, which states all six movies
  pass all seven capabilities.

## My numbers beside the recorded ones

| Movie | Source B, mine | MP4 B, mine | Source SHA-256 | MP4 SHA-256 | My decode frames | Recorded frames |
| --- | ---: | ---: | --- | --- | ---: | ---: |
| TD_nouhin_DS_form.mods | 1,898,140 | 6,904,431 | same | same | 1,196 | 1,196 |
| to_be_conteinued_A.mods | 245,148 | 302,152 | same | same | 285 | 285 |
| to_be_conteinued_B.mods | 154,760 | 133,143 | same | same | 285 | 285 |
| xenlon_DR_henshu_DS.mods | 4,470,876 | 11,647,051 | same | same | 2,310 | 2,310 |
| xenlon_OP_A.mods | 1,973,308 | 8,453,544 | same | same | 1,960 | 1,960 |
| xenlon_OP_B.mods | 2,218,764 | 7,286,690 | same | same | 1,960 | 1,960 |

"Same" means my SHA-256 equals the value in `census-movies.json` character for character, on all
twelve files. Headers read from the bytes: `MODS` N3, video codec 10, 256x192, 12 or 15 fps,
keyframes 57 / 1 / 1 / 131 / 54 / 54, audio codec 0, channels 0, rate 0, and 0 audio blocks.

Totals recomputed: **7,996 frames**, **656.833333 s**, **0 audio streams**, MP4 total **34,727,011 B**.
Every one agrees with the record.

## The seven capabilities, per movie

Each cell is one of three words only: **confirmed by me**, **read from a record**, **not tested**.

| Movie | discovery | identification | structural decode | meaningful preview | original extraction | standard export | full intersection |
| --- | --- | --- | --- | --- | --- | --- | --- |
| TD_nouhin_DS_form | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | confirmed by me | not tested |
| to_be_conteinued_A | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | read from a record | not tested |
| to_be_conteinued_B | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | read from a record | not tested |
| xenlon_DR_henshu_DS | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | read from a record | not tested |
| xenlon_OP_A | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | read from a record | not tested |
| xenlon_OP_B | confirmed by me | confirmed by me | confirmed by me | not tested | confirmed by me | read from a record | not tested |

What each word rests on:

- **discovery, confirmed by me.** `TEXTURE_EXPORT/files.csv` in this build holds exactly six `.mods`
  rows, ids `a006407` to `a006412`, signature `MODS`, and all six files are present.
- **identification, confirmed by me.** Header fields read from each file's own bytes, as listed above.
- **structural decode, confirmed by me.** I walked one chunk per frame from `0x34`, advancing 4 plus
  the chunk size, and the walk landed exactly on the keyframe table in all six: 1,196 / 285 / 285 /
  2,310 / 1,960 / 1,960 frames, 0 audio blocks.
- **meaningful preview, not tested.** The claim says the app's player presented every declared frame
  at the declared rate. That needs the window. I confirmed only that each MP4 decodes to every
  declared frame, which is a different claim.
- **original extraction, confirmed by me.** The ROM is SHA-256 `a5bbe96f…75599b32`. At the offset the
  record names, the ROM slice has the same SHA-256 as the file, for all six files.
- **standard export.** TD: confirmed by me. My own run of the canonical app wrote 6,904,431 B with
  SHA-256 `070F3AB42D655C123AF31BDF4F8928AAD74716C02CA7AA1C97E97BA3A92F003C`, equal to the record.
  The other five: read from a record. I hashed and decoded their MP4s and both agree, but I did not
  perform those five exports.
- **full intersection, not tested.** It needs every other capability, and one of them is not tested.

## Disagreements with the records

| # | Where | What |
| --- | --- | --- |
| 1 | `census-movies.json`, `app` | Names exe `D590E78D…158D`, version `1.0.0.0`. The canonical exe is `912c80de…d8a3`, version `1.0.0+uncommitted.fcde2651…`. No movie number is affected. |
| 2 | `census-movies.json`, `catalog`; acceptance page, build line | Cite `b-251d452f2153`, which the owner now forbids. The same six files in `b-50987fd22d0f-35e64eab` have identical SHA-256 values, so every number was re-derived from the allowed build. |
| 3 | `resource-coverage-summary.json`, `CapabilityRules.meaningful preview` | Says the player presented every declared frame "at the declared rate", but the same file gives `PlaySeconds` 5.932 for TD, whose content lasts 99.667 s, and 2.6 to 6.4 s for all six. Both cannot be true of a real-time play. |
| 4 | `docs/workbench/per-resource-capability.md` (2026-12-11) | Still says movie export is proved on 3 of 6. It is stale against the new record. |
| 5 | The app's own movie listing | `-FamilyProbe movie` reported **36** `.mods` files in this workspace, not 6: six movies in six build folders. The Movies page walks folders the same way. "Six" is true only when the population comes from the build catalog. |

Rounding only, not a disagreement: the census writes `00:01:39.666`, my decode reports `00:01:39.67`.

## Defect 1: the converter outlives the app and leaves a finished part file

Reproduction, run on the canonical app, workspace above:

1. `-FamilyProbe movie -Workspace <workspace> -Limit 6 -Out <new folder>`, with `DQIX_FFMPEG` set to
   the pinned binary.
2. Wait until `Staging\movies\<guid>\movie.part.mp4` appears, then hard-kill the app process
   (`kill -9`, app pid 6705).

What I saw:

| Moment | Observation |
| --- | --- |
| Part file first seen | `Staging/movies/2c620381822e4100b13f2d611f4cd6b5/movie.part.mp4`, 524,332 B |
| 0.5 s later, at the kill | part file 524,332 B; destination folder empty |
| 0.2 s after the kill | `ffmpeg.exe` still running, pid 32636; part file 2,097,196 B; destination still empty |
| 4 s after the kill | `ffmpeg.exe` gone; part file **6,904,431 B**; destination still empty |
| Leftover SHA-256 | `070F3AB42D655C123AF31BDF4F8928AAD74716C02CA7AA1C97E97BA3A92F003C`, equal to a correct TD MP4 |
| Next headless start | `Staging/movies` was empty: the start sweep removed the leftover |

So three things are true. The destination never receives a half-written MP4. The converter keeps
working after the app is gone. A full-size MP4 sits in the workspace `Staging` folder until the next
start removes it. On a machine with a full disk, or when the app is restarted much later, that file
is unaccounted space.

Scope of this measurement: this is a **hard kill**, not the in-app Cancel button. The headless movie
path passes no cancel token, so the Cancel path is read from the code only: cancel kills the child,
the `finally` block deletes the staging folder, and the destination appears only at the last
`File.Move`.

## Defect 2: the canonical `bin` layout cannot find its own FFmpeg

Reproduction, same command and workspace, with `DQIX_FFMPEG` **not** set:

```
movie files in the workspace 36
movie export needs the pinned MP4 tool: FFmpeg 4.4 or newer is required: it carries the MODS
demuxer and the MobiClip decoder. The application ships it in the workspace Runtime folder or
beside the application exe; DQIX_FFMPEG may name another copy.
```

Nothing was written; the destination folder stayed empty.

Cause, measured: `DqixMovieTools.Locate()` looks in `<workspace>\Runtime\tools`, then in
`AppDomain.BaseDirectory`, which is `src\DqixDesktop\bin\Release\net10.0-windows`. That folder has no
`tools` directory. The binary is at the repository root, `tools\ffmpeg\ffmpeg.exe`, SHA-256
`6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d`. With `DQIX_FFMPEG` naming that
file, the same command exported TD_nouhin_DS_form.mp4, 6,904,431 B, SHA-256 `070F3AB4…F003C`.

So the canonical compiled exe can decode and play a movie only if the binary is placed in one of the
two searched folders, or if a person sets the variable by hand. Neither is what the refusal message
promises.

## Windowed test list (prepared, not run)

Nine to ten minutes of the owner's time, inside the 15-minute limit. One line each.

| # | Test | One line to follow | Time | What it proves |
| --- | --- | --- | ---: | --- |
| 1 | Movie list | Open the app on `b-50987fd22d0f-35e64eab`, open Movies, and say how many rows appear and whether names repeat. | 1 min | Whether the folder walk shows 6 or 36 rows. |
| 2 | Play the long movie | Select TD_nouhin_DS_form, press Play, let it run to the end, and read the frame count and the status line. | 2 min | The missing preview claim: does the player paint all 1,196 frames? |
| 3 | Play a title card | Play to_be_conteinued_A and say whether the copyright text is sharp and upright. | 1 min | A second rate (15 fps) and a text card, read by eye. |
| 4 | Cancel an export | Start an MP4 export of TD, press Cancel after about two seconds, then say whether the destination holds any file and whether Task Manager shows `ffmpeg.exe`. | 2 min | Whether the Cancel button leaves nothing and no converter, which the hard-kill test cannot show. |
| 5 | Close during an export | Start an export, close the window while it runs, then say whether Task Manager shows `ffmpeg.exe` and whether `Staging\movies` holds a `movie.part.mp4`. | 2 min | Whether the close path has the same leak as the hard kill. |
| 6 | Export without the variable | With no `DQIX_FFMPEG` set, press Export MP4 and say whether it refuses. | 1 min | Whether Defect 2 reaches the window path, not only the headless one. |

Total: **9 minutes**, plus about 1 minute of settling between tests.

### What cannot fit in 15 minutes

The performance items that need the screen cannot share this session. Each needs its own controlled
run and a stopwatch: cold start to the first visible window, the first texture page, a model preview,
a sprite preview, a map preview, one search, one category change, a thumbnail page, animation frame
times, and shutdown. That is ten runs, and cold start alone needs a fresh cache and a restart. They
stay unmeasured until a separate session.

Also out of scope for a window session: movie fidelity. One decoder cannot prove it, so it needs a
second, independent Mobiclip decoder.

## Still missing after that session

- The per-frame movie rate: counts were measured, time per frame was not.
- The other five exports, if the session exports only TD. They stay "read from a record".
- Every performance item in the list above.
- The split between hashing and parsing inside the catalog open.
- Batch export of a whole page, and individual texture, sprite, audio and map export timings.
