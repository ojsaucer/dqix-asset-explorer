# Movies acceptance, for Agent 4

Date: 2026-12-14. Scope: the six retail `.mods` movies only. Run this on screen, by hand. A headless
run is not an acceptance run.

## What to use

- Build: `C:\Users\johnn\Desktop\v1-acceptance\ws-clean\a5bbe96f69256d97\b-251d452f2153`
- Movies: `<build>\UNPACKED\data\data\movie\` (`TD_nouhin_DS_form.mods`, `to_be_conteinued_A.mods`,
  `to_be_conteinued_B.mods`, `xenlon_DR_henshu_DS.mods`, `xenlon_OP_A.mods`, `xenlon_OP_B.mods`)
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` (read only, never copied into the repo)
- Reference MP4s from the proved run: `C:\Users\johnn\Desktop\v1-acceptance\movies-a2-b251v3\`
- Record: `docs/release/census-movies.json`, `docs/specs/movies-family.md`

## 1. Source hashes (check these first)

| Id | File | SHA-256 of the `.mods` file |
| --- | --- | --- |
| a006407 | TD_nouhin_DS_form.mods | `F94A513550F8AAD935BDEE83C9B805706FCD996BE8B10EE7CDFA85986B3CA0A5` |
| a006408 | to_be_conteinued_A.mods | `E49B19A794AD5528C540062FA6CC806369F156E9A3335C199C487794E124CBBC` |
| a006409 | to_be_conteinued_B.mods | `21EEF0C34ADEBEDF9FB076AC197821B9BE726FFC43153E8F5DFAE4DE6B09D148` |
| a006410 | xenlon_DR_henshu_DS.mods | `BBA2DFC351B8545A15CFC4577E2A887111B0C92B98F7EBA57B14C421B4B20E3A` |
| a006411 | xenlon_OP_A.mods | `302E097A94E0F22A6B7782193455514D0D57192B0996D5EE33EB1E4120635BA9` |
| a006412 | xenlon_OP_B.mods | `DBBD57EDEA14E071162BDDFE8A35E8E27EF399DA20CCFE51C8156117B1F2DECC` |

## 2. Play each movie in the app

1. Start `DQIXAssetExplorer.exe -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-clean`.
2. Open the Movies page and select each of the six files in turn.
3. Press Play. Let it finish. Press Stop only for the next movie.
4. For each movie, note what the page says and what you see:

| Movie | Frames the page must report | Rate | Duration it must imply |
| --- | ---: | ---: | ---: |
| TD_nouhin_DS_form | 1,196 | 12 fps | 99.667 s |
| to_be_conteinued_A | 285 | 15 fps | 19.000 s |
| to_be_conteinued_B | 285 | 15 fps | 19.000 s |
| xenlon_DR_henshu_DS | 2,310 | 12 fps | 192.500 s |
| xenlon_OP_A | 1,960 | 12 fps | 163.333 s |
| xenlon_OP_B | 1,960 | 12 fps | 163.333 s |

A movie that stops after a few frames is a failure. Write down the number of frames the page
reports; it must equal the table.

## 3. Export each movie

1. Select a movie, press `Export MP4...`, choose a new empty folder per movie.
2. Compare the file's SHA-256 with the sentence below; it must match.

| Movie | MP4 SHA-256 | Bytes |
| --- | --- | ---: |
| TD_nouhin_DS_form | `070F3AB42D655C123AF31BDF4F8928AAD74716C02CA7AA1C97E97BA3A92F003C` | 6,904,431 |
| to_be_conteinued_A | `333B16F35BA634ED2E8F4DFC91FDE37E9951CEC743052D12A9EFD363C6D32247` | 302,152 |
| to_be_conteinued_B | `27A2CE32799C1FF81FD551FF5AD95B8242486CC63BEE3C503FB51AE6F964873A` | 133,143 |
| xenlon_DR_henshu_DS | `911F09FF9926DF063A9900C5E01A2D8E06FEBB9ACCD8EC6C57AE8AA4733378A7` | 11,647,051 |
| xenlon_OP_A | `7345D750BECF0B11135D115EF9BD38E0FD780FB250F3D1B50BD37A3432A187C4` | 8,453,544 |
| xenlon_OP_B | `1CE29F56502AA2CE2FA934CCFD0755808B951130F1A49901A2E707C7FCFB3DFC` | 7,286,690 |

3. Open each MP4 in the normal Windows player. It must play from the first frame to the last with
   no error, and its length must match the duration column above.

## 4. Frames to look at

For each movie, look at: the first frame, a frame near one third, a frame near two thirds, and the
last frame. In the app, pause and step with the player; in the MP4, seek to those times.

| Movie | Times to look at |
| --- | --- |
| TD_nouhin_DS_form | 0 s, 33 s, 66 s, 99.6 s |
| to_be_conteinued_A / B | 0 s, 6 s, 13 s, 18.9 s |
| xenlon_DR_henshu_DS | 0 s, 64 s, 128 s, 192.5 s |
| xenlon_OP_A / B | 0 s, 54 s, 109 s, 163.3 s |

## 5. What "correct picture" means here, and what it cannot mean

Only one decoder in this project reads Mobiclip: the shipped FFmpeg build
`N-129650-g2b5f17425f-20261208`. The player and the MP4 both come from it. So a person can check
that the picture is a **coherent Nintendo DS movie**, not that it is the game's exact picture:

- Recognizable shapes and characters. No large green, magenta or grey blocks.
- Colours look like the film, not inverted, not washed to grey, not a single hue.
- Motion is continuous. No frames swapped, repeated out of order, or upside down.
- The size is 256x192 and the picture is not stretched or sheared.
- The MP4 and the app show the same scene at the same time.

This is the limit of the acceptance: with one decoder, agreement between the player and the MP4
proves the plumbing, not the fidelity. A faithful-picture claim needs a second, independent
Mobiclip decoder. If one is found, tell the owner before it is used.

## 6. Report

For each movie: frames the page reported, the duration it played, the MP4 hash match, and any frame
where the picture was wrong. Write "not run" for anything you did not do. A skipped check is not a
pass.
