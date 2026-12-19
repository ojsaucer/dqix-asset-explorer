# Backlog

> Agent 2's record from `feat/movies-a2`, kept as written. The release records are
> `docs/release/BACKLOG.md`, `docs/release/CHANGELOG.md` and `docs/release/STATUS.md`.

Open work that no agent has closed. One item per entry, with the owner and what would prove it done.
This file is a record, not a plan: an item leaves only when its proof exists.

## Open at 2026-12-19, release head `ea59b806`

- **Validation defects (open, not merged).** Real-ROM incremental validation on `9decc2c` reports NOT EQUAL. The report is `docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`, on branch `work/agent1-real-rom-validation` until merged. Four validation defects are being fixed on branch `work/agent2-validation-fixes`; the fixes are not merged and not claimed to pass yet.
- **Release build, receipt and clean room for `ea59b806` (held).** Latest built exe is still `6b50b5e` from 2026-12-15. No exe build, release receipt or clean-room run has been done for current head `ea59b806`; these wait until Master says the fixes and cleanup branches are merged. Nothing is Certified; `accept:release` was not run.
- **ROM-free gate (verified on `7be7888`, merged in `ea59b806`).** PASS all 144 suites, 0 failures, 15 skip reports from 13 suites, exit 0; 468.6 s wall on the quiet PC against the 540.6 s local baseline. Skips are not passes.

## Movies (Agent 2, resource engineering)

1. **Sound path: refused by design, so it is a limit, not a feature gap.** `DqixModsMovie` counts each
   chunk's audio blocks but the walk advances `cursor += 4 + payloadSize`, so a file that carries
   audio blocks lands off the keyframe table and is **refused** with "MODS frame chunks end at X but
   the frame data ends at Y". That refusal is deliberate: no audio is parsed. Separately, the exporter
   `DqixMovieTools.ExportMp4` always passes `-an`, so if a sound movie ever reached it the sound would
   be dropped silently. That is the part this entry does not hide.
   Done when either (a) a synthetic MODS file with audio blocks is refused by name at the reader, and
   the exporter's refusal is named too, or (b) an audio path exists end to end. All six retail files
   carry audio codec 0, so neither is needed for the six today.

2. **Fidelity has one decoder, so it is unproved.** The only Mobiclip decoder here is the shipped
   FFmpeg `N-129650-g2b5f17425f-20261208`. The player and the MP4 both come from it, so a re-decode of
   the MP4 proves the file decodes and its frame count and duration match the container; it does not
   prove the picture is the game's own. No frame was compared with a captured game frame.
   Done when an independent Mobiclip decoder is available (tell the owner before using one) and a
   frame from at least one movie is compared with a reference picture, or the owner rules that the
   single-decoder comparison is enough.

3. **One container version and one codec id only.** All six files are `MODSN3` with video codec id 10
   at 256x192, 12 or 15 fps. `MODSN2`, any other codec id, any other size or rate, and any file with
   audio are unproved. The reader would accept `MODSN2` by signature but no such file was tested.
   Done when a file of another version, codec id or size is read, described and exported, or a named
   refusal is written for it.

## Not in the movie family

- Windowed acceptance of the Movies page (play, stop, export on screen) belongs to Agent 4; the
  procedure is `docs/workbench/movies-acceptance-2026-12-14.md`.
- Cross-category items stay in `docs/release/STATUS.md` "Open tasks" and
  `docs/workbench/post-release-backlog.md`; they are not repeated here.
