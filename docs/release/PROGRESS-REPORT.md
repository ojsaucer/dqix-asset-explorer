# Progress report, Phase 0

> Historical Phase 0 progress report, written 2026-12-12. Heads, exe hashes, gate counts and open items below are superseded by the 2026-12-15 audit in `docs/release/STATUS.md`.

The directive names 15 fields. This file holds 15 numbered fields. Each one states the fact it records,
the evidence, and the commit or run that produced it. Evidence from two executables is never mixed in
one figure; where a number comes from an older build, the field says so.

1. **Cycle.** Phase 0, opened 2026-12-12 by A1. No resource category is active.
2. **Integration commit at the start of the cycle.** `b44fc38`. The cycle-start block is
   `docs/release/PHASE0-CYCLE-START.md`.
3. **Active work.** Phase 0 only: ownership and contracts (done), branch reconciliation (decision table
   written, replay not run), one copy of every source (guard exists, reduction not done), the four
   critical failure groups (two fixed this cycle), workspace containment (not audited), a republished
   executable (not done this cycle), a proven window launch (not proved), one capability matrix (written),
   one progress report (this file).
4. **Executable a user can run.** `DQIXAssetExplorer.exe`, 298,275,670 bytes, SHA-256
   `3e7a21ae049f89125f157af9ad5f69e1a732c36d4ea89d5d610acc75a4190d9f`, published from `cb4e5e9`. It
   opened a real window on the desktop at 14:31 against `ws-prep3`: the title bar reads "DQIX private
   library - original images and previews", the page footer reads `15961 / 15961 unique PNGs | page 1 of
   160 | private, no uploads`, and a texture preview is painted. The previous build (`e8a5326c…0cea17`)
   ran alone in an empty folder and exported one textured glTF. The size includes FFmpeg (139 MB) inside
   the exe, by directive.
5. **Prepared workspace of record.** `ws-prep3\a5bbe96f69256d97\b-1d73e6bb6acf`, exit 0, `assets.csv`
   15,961 rows, `occurrences.csv` 20,954 rows, 9,221 `.nsbmd` rows from 7,877 distinct paths.
6. **Gate.** Green on `6b230a2`: 131 suites, 629 PASS, 0 FAIL, 1 skip report. The skip is
   `Test-DqixObg.ps1` (research CSV not accessible) and is not counted as a pass. A new suite,
   `Test-DqixFileOwnership.ps1`, runs in the gate from this cycle; the gate has not yet run on the
   commits after `6b230a2`.
7. **One authoritative implementation.** The integration tree. Seven branches hold no commit that is
   missing and stop being sources. Four still hold work to replay: `v1/01` (8 commits), `v1/03` (39),
   `v1/04-shell` (46), `v1/04-qa` (32). Two close without code: `dotnet10-compat` and
   `research/unidentified`. See `docs/release/BRANCH-RECONCILIATION.md`.
8. **Ownership.** `dqix-file-owners.json` gives every one of the 310 production files exactly one owner:
   A1 152, A2 55, A3 103, A4 0. `Test-DqixFileOwnership.ps1` fails the gate when the map and the tree
   disagree. Both copies of a paired source carry one owner.
9. **Containment.** Not audited this cycle. The published exe writes its tools into
   `<workspace>\Runtime\tools` and the model identity and caches stay under the workspace. A full audit of
   every write is open.
10. **Critical failures.** Fixed this cycle: the thread-exception-mode startup crash (F-09: the mode is
    now set on the first line of `Main`, before any control exists) and the workspace join that looked for
    `UNPACKED` at the workspace root and showed 0 packages (it now follows the checkpoint's build). Open:
    the row-ownership rule, the damaged-model and used-folder refusal proofs, and the build-identity
    defect from notes 55 and 56.
11. **Capability matrix.** `docs/release/CAPABILITY-MATRIX.md`: one row per family, one denominator set,
    a state per figure, and `not measured` where no run this cycle produced a number.
12. **Not measured.** Windowed painting; per-family identification and export coverage beyond the rows
    marked verified; movie conversion through the embedded decoder; the full workspace containment audit.
13. **Skips and blocked checks.** `Test-DqixObg.ps1` skips and is reported, not passed. The clean-room
    gate needs a ROM and explicit approval and did not run.
14. **Evidence discipline.** Every number above names the build or run that produced it. A figure from
    another build is labelled, for example A2's audio counts.
15. **Owner decisions needed.** (a) Approve the replay order for `v1/01`, then `v1/04-qa`, then
    `v1/04-shell`, then `v1/03`. (b) Confirm that `v1/03`'s text page waits for Phase 0 to close.
    (c) Approve a window launch on your desktop so item 7 can be proved with a real paint.
