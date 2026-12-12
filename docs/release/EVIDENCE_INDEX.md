# Evidence index

Date of the sweep: 2026-12-12. Every pass row below was checked by opening its own evidence again,
not by memory. Receipts live outside the repository, in
`C:\Users\johnn\Desktop\v1-acceptance\evidence\`, because the project does not commit test receipts.

| Row | Evidence file | The fact that was re-read |
|-----|---------------|----------------------------|
| QA-01 | `public-gate-2026-12-12.txt` | `PASS: all 119 ROM-free readiness suites with 4 skip report(s)`, `exit=0`, run 2026-12-12 |
| QA-02 | `data-bound-gate-2026-12-12.txt` | `RESULT: 12 data-bound suite(s); 4 passed; 8 deferred; 0 failed.`, `exit=0`, run 2026-12-12 |
| QA-06 | `public-gate-2026-12-12.txt` | `Test-DqixTestRegistry.ps1` passed inside the gate; standalone it prints `PASS: 2756 test registry checks (240 scripts, 10 drivers, 119 ROM-free gate suites, 12 data-bound gate suites, 5 unverified)` |
| QA-04 | `launch-suite-2026-12-12.txt` | `checks 20 failed 0 elapsed_ms 5409`, `exit=0` |
| QA-20 | `invalid-rom-2026-12-12.log` | `could not start.` + `ROM is too small to be a valid NDS image.`, exit 1 |
| QA-23 (fail, F-05) | `readonly-dest-2026-12-12.log` | `Unhandled exception. System.UnauthorizedAccessException ...`, exit 127 |
| QA-21 (fail, F-07) | `corrupt-model-2026-12-12.log` | `InvalidDataException: MDL0 dictionary at 32 declares 0-byte entries.`, exit 127 |
| QA-25 | `export-sweep-2026-12-12.txt` | Unicode path file 3,338 B, SHA-256 `fb928a42…`; `lockA` and `lockB` the same hash |
| QA-30 (partial) | `export-sweep-2026-12-12.txt` | `T00GDS01.gltf` 3,338 B, `T00GDS01.bin` 1,304 B, images 480 B and 224 B, `"version"` and `"meshes"` present |
| QA-31 | `export-sweep-2026-12-12.txt` | `T00GDS01.png 32x32 sRGB 480B`, `T00GDS03.png 32x16 sRGB 224B` |
| QA-32 | `export-sweep-2026-12-12.txt` | WAV 983,084 B `pcm_s16le 32768 Hz mono 15.00 s`; MP4 133,143 B `256x192 ... 15 fps`, 19.00 s. Also `sequence0-2026-12-12.log` and `movie-probe-2026-12-12.log` |
| QA-33 | `csv-excel-2026-12-12.txt`, `export-sweep-2026-12-12.txt` | `EXCEL rows=79366 cols=14`, `A1=Id`, `A2=d0000001`; checkpoint starts `efbbbf`, glTF starts `{"a` |
| QA-40 (partial) | `folder-1280x720.png` (1280x720), `folder-1920x1080.png` (1920x1080), `folder-2560x1440.png` (1940x1100), `1280x720.png` | The 1280x720 picture was opened again: texture list, `jr_sub_chara_en` 256x96 preview, status `9416 / 9416 unique PNGs`, page 1 of 95, no clipped control |
| QA-50 | `docs/release/PUBLIC_TESTING_PACK.md` in the repository | The pack at 6,016 B; read as a tester and the two wrong instructions fixed |
| SYN-1 to SYN-3 (synthetic) | `synthetic-acceptance-2026-12-12.txt` | `PASS dataset matches its manifest :: 5 files, 2868 bytes`; model `nodes=1 shapes=1 indices=6 vertices=4`; bank `texture=unit bank=1 width=8 height=8`; clip `frames=4 tracks=1`; glTF `1 image(s) and 1 material(s), 1 of 1 mesh(es) textured`; PNG `pixel=128,128,128`; NARC `members: 4 named: 4` |
| SYN-4 (fail, F-08) | `synthetic-acceptance-2026-12-12.txt` | `FAIL a damaged model is refused by name` and `FAIL a second export into a used folder is refused`; both read `not readable as a prepared workspace or checkpoint`; `SYNTHETIC ACCEPTANCE: FAIL (2 of 16 checks)` |
| P0 start paths, artifact | `start-paths-artifact-2026-12-12.txt` | Dialog body `Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.`; `-SelfTest` exit 1 with `SELFTEST FAIL: A wait of 120000 ms…`, report written this run |
| P0 start paths, source head `d8624d7` | `start-paths-head-2026-12-12.txt` | Viewer window `DQIX private library - original images and previews` created; dialog `Thread exception mode cannot be changed once any Controls are created on the thread.`; self-test 120 s wait |
| F-08 refusal rule (P1) | `refusal-wording-head-2026-12-12.txt` | `1 of 5 cases meet the rule; 4 fail`, each with its sentence; `cache restored protected=True` |
| Fresh-user run on `437244b` | `freshuser-437244b-2026-12-12.txt` | 2 pass, 0 fail, 7 blocked, exit 2; first window is `prepare a workspace` |
| Fresh-user run on `d8624d7` | `freshuser-head-2026-12-12.txt` | 2 pass, 0 fail, 7 blocked, exit 2; same first window |
| Fresh-user run, silence proof | `freshuser-silence-2026-12-12.txt` | `[FAIL] 3 window start: no window with text within 12 s (process alive)`, exit 1 |
| D-9 in the release safety test | `release-safety-d9-2026-12-12.txt` | `-Release -Build … -Workspace …` exits 1 at the first different sentence, with `SEEN:` and `EXPECTED:` |
| `-SelfCheck` on the F-09 build | `selfcheck-head-2026-12-12.txt` | 29 lines, last `SELF-CHECK: all sections opened`, `EXIT=0`, on the same exe and workspace whose window dies |
| F-09 call site | `docs/release/F-09-CALL-SITE.md` in the repository, read against `src/DqixDesktop/Program.cs` at `d8624d7` | 726 creates the viewer, 775 throws, 786 is `Application.Run`; 321 and 802 set the mode in the right order; `-SelfCheck` returns at 750 |
| D-7 export checks, 900 s | `exportchecks-437244b-900s.txt` | `FINISHED: False`, `EXIT: killed at the budget`, `ELAPSED: 900 s`, `LINES: 5`, last line `Resolved rows: 268, map rows: 268`, `SAVE FOLDER MADE: 0` |
| D-2 to D-6 retest on `437244b` | `known-defects-437244b-2026-12-12.txt` | `D-3 ... ABSENT`, `D-2 ... MISNAMED`, `D-4 ... MISNAMED`, `D-5 ... MISNAMED`, `D-6 ... REPRODUCED`; executable SHA-256 `292fc04e…` |

## What the sweep changed

- **The sweep caught a real break in my own branch.** The new probe runner was called
  `tests/qa/Test-DqixShellProbes.ps1`, and the registry rule treats every `Test-*.ps1` as a suite: the
  first fresh gate run failed at `Test-DqixTestRegistry.ps1` with
  `FAIL: Test script is not registered in tests\registry.json`. The runner is a QA driver, not a gate
  suite, so I renamed it to `tests/qa/Run-DqixShellProbes.ps1`. The registry now passes with
  `2756 test registry checks (240 scripts, 10 drivers, 119 ROM-free gate suites, 12 data-bound gate
  suites, 5 unverified)`. The failed gate receipt is kept as
  `public-gate-failed-2026-12-12.txt`; a fresh run writes `public-gate-2026-12-12.txt`.
- **A disk that was 100% full stopped a gate run.** The second run failed at
  `Test-DqixEndToEndWorkflow.ps1` because `Add-Type` could not write its temporary assembly:
  `There is not enough space on the disk.` That is an environment fault, not a product fault. I
  removed my 5 GB `ws-selftest` copy and the scratch builds in `/tmp`, which left 6.7 GB free; the
  suite then passed alone (45 checks) and the whole gate passed. Receipts: `df` showed `0` free
  before, and the failed run is `public-gate-failed-2026-12-12.txt`.
- No pass row lost its evidence. Every file above exists and was read again today.
- The CSV row needed a new receipt: the Excel row count had lived only in the QA run, so
  `csv-excel-2026-12-12.txt` now records `rows=79366 cols=14`.
- The visual row keeps one picture that was opened again by eye; the other two were measured by
  ImageMagick only.
- QA-05 added two receipts: `synthetic-acceptance-2026-12-12.txt` (16 checks, 14 pass) and
  `known-defects-437244b-2026-12-12.txt` (defect retest on the newest folder build). The dataset
  itself is committed at `tests/qa/synthetic/` with its manifest and generator, so the evidence for
  the synthetic rows is in the repository as well as in the receipt.

## Not evidence

Chat messages, memory of a run, and a build's own claim are not evidence here. A row with no file
above would be downgraded; at this date, none was.
