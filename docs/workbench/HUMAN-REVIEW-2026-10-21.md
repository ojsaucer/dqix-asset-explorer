# Human review — current development build

**Results received:** owner feedback is recorded in
`execution-2026-10-20/owner-review-results-2026-10-21.md`. Four sections passed,
four failed, and one was skipped. The instructions below remain the original
reproduction procedure, not an all-pass or current release-acceptance record.

**Recheck of the failed rows only:** see `OWNER-RECHECK-2026-10-21.md`. It requires
a newer identified bundle; the reviewed build above does not contain those fixes.

Time: **15–20 minutes**, plus optional DPI/second-person checks. This records real
usability observations, not release approval. Do not fill a Pass without doing the
step; Skipped is useful feedback too. The older manual checklist is historical.

**Ready to start:** packaged research checks and the existing-data automated timing
run have finished. All configured timing budgets passed on this review bundle;
your hands-on feedback is still needed and is not replaced by that automation.

## Start here

1. Finish with any existing viewer windows so you do not confuse builds; save your
   work normally. No need to delete, move or repair existing data.
2. Double-click:
   `C:\Users\johnn\AppData\Local\Temp\opencode\human-review-20261021-123246\Open-manual-review.cmd`
3. This uses a separately packaged app and existing prepared data. **It should not
   ask for a ROM, start preparation, or need the internet.** If it does, cancel and
   report that; do not start a new preparation.
4. Use only this fresh root for manual research projects:
   `C:\Users\johnn\AppData\Local\Temp\opencode\mr-fd5235\human`
   Keep any test exports under the same short state root's `exports` folder. Do not
   edit generated manifests or point outputs into the app/prepared-data folders.

Your projects, saved selections and exports use fresh review state. Model previews
may still populate the disposable model cache belonging to the existing prepared
workspace; that is not a change to source game bytes. Do not delete either cache.

Build ID: `human-review-20261021-123246`. Manifest SHA256:
`BED7C210DE68748EC568C0F4B32645CF44EDD696933111323CD10015278EAD21`.
This bundle includes the corrected thumbnail shutdown. Its packaged research
workflow passed 45 automated checks. It is not a fresh-ROM release candidate.

## Main review

| ID | What to do | What to look for |
| --- | --- | --- |
| H1 Startup | Launch once, then close and launch again. Roughly time loading feedback and usable first results separately. | Visible progress, no silent exit, no setup prompt, and understandable status. Report actual waits rather than only "slow". |
| H2 Browsing | Visit Textures, Sprites, Maps, Models. Search for a term you see, clear it, change list/grid, select a few entries, and switch away/back. Let Models finish its first index. | Correct preview matches selection; query/selection do not unexpectedly reset; stale previews are not presented as the new selection. Optional Symbols/Fonts/Battle UI can honestly report unavailable. |
| H3 Layout/theme | Resize smaller, maximize, drag splitters, toggle Dark mode. If available, open a scene/area window from Maps/Models too. | Readable text, reachable buttons, consistent chrome. Specifically look for the old artifact showing a strip of library/grid between the preview and results. Screenshots before and after resize are valuable. An unavailable optional area window is Skipped, not guessed Pass. |
| H4 Keyboard | With this app focused, use Tab, Shift+Tab, Enter/Space and the displayed Alt accelerators. Try Ctrl+1 through Ctrl+6 for sections. | Visible focus, no keyboard traps or duplicate/unexpected actions. Record the exact key and focused control for a failure. |
| H5 Source-backed proposal | Complete the numbered research steps below. | Can you find the workflow without source knowledge? Is observation clearly different from a semantic naming hypothesis? |
| H6 Cancel close during thumbnails | With the H5 project open, select its proposal and append a short unsaved phrase to its rationale. Switch to Models/grid and scroll/select while thumbnails load, then click the window X. When Save/Discard/Cancel appears, choose **Cancel**. | The app may briefly wait for workers, but must remain usable after Cancel. Research text/project remain; returning to Models loads thumbnails again. No repaint exception, disposed-image error, or lost draft. A clear incomplete-shutdown message is a reportable limitation, not a silent successful close. Do not force-kill to finish the test. |
| H7 Save/reopen/export | Save the proposal, note the displayed project directory, close normally, relaunch the same CMD, then use Research > Open project with that directory. Export the metadata report using the default fresh output path. | Proposal/name/author/rationale/source pin survive. Reopening a project is explicit, not automatic. Both JSON and Markdown reports exist; export does not change the original assets. |

Optional H8 (3 minutes): after saving/exporting, create another project named
`Human import review` under the same manual root. In **Import / export**, choose the
JSON just exported from the first project's `outputs` folder, **Preview import**,
inspect the record/conflict count, then **Apply reviewed import** and **Save research**.
Confirm the proposal/author/source pin appear unchanged. A fresh project should have
no conflicts. If it reports a conflict, stop before applying and report the details;
do not edit JSON or make an arbitrary keep/use choice just to finish.

### H5 research steps

1. Switch to Research. Enter the manual `human` root above in **Portable root**,
   name the project `Human UI review`, and choose **New project**. Note the displayed
   **Project directory** for H7; a GUID directory name is expected.
2. Choose **Source investigation...**, then **Investigate monster record 2**.
   This is a bounded ID-2 pilot, not a general investigation of any current texture.
3. Explicitly choose a **Source-bound texture**, then a **Relevant source function**.
   Inspect the evidence/limitations and preview. Do not invent an address or edit pins.
4. Choose **Use citation in my proposal**. Supply:
   - Name: `manual_review_candidate`
   - Author: your name or stable reviewer label
   - Rationale: `UI test hypothesis only; this semantic name is not established.`
     Retain the generated citation/evidence text rather than replacing it.
5. Choose **Create hypothesis proposal**, then **Save research**. Check that it is
   labelled Hypothesis/local research, not verified semantics or upstream acceptance.
6. On a stored row, optionally enter your reviewer label and a short rationale, choose
   **Review selected proposal locally**, then save. This is your local owner review;
   it is not a separate person's independent review.

## Optional display-scale check (5 minutes)

If convenient, repeat H3/H4 at real Windows **150% and 200% display scale**, then
restore your original setting. Close/reopen the app at each scale. Do not substitute
browser zoom or resizing for display scaling. If you do not want to change settings,
report your current scale and mark the other scales Skipped. Record resolution,
monitor count, clipping, unreadable text and unreachable actions.

If you normally use a screen reader, report control announcements/focus problems;
otherwise mark screen-reader testing Skipped. No new hardware or software is needed.

## Feedback to send back

Copy this and fill it in. One screenshot or short recording per reproducible visual
failure is more useful than a long general description. Do not send a ROM, extracted
assets, entire caches or unreviewed diagnostic folders. Redact personal paths when
sharing screenshots/logs outside this private review.

```text
Build: human-review-20261021-123246
Windows version:
Screen resolution / Windows scale / monitor count:
App stored on internal drive or external drive:

H1 Startup: Pass / Fail / Skipped
  First launch: loading feedback ~__s; useful results ~__s
  Second launch: loading feedback ~__s; useful results ~__s
H2 Browsing:
H3 Layout/theme (including old preview/library artifact):
H4 Keyboard:
H5 Research proposal:
H6 Close -> Cancel while thumbnails load:
H7 Save/reopen/export:
H8 Optional import round-trip:
150% / 200% / screen-reader checks: Pass / Fail / Skipped (which?)

For each failure:
  Test ID and exact starting tab/view:
  Clicks/keys, in order:
  Expected:
  Actual (copy exact message):
  Repeats every time / sometimes / once:
  Screenshot/recording attached:
  Any lost work, wrong preview, or unsafe-looking claim:

Most confusing part:
One change that would help most:
```

If startup fails, send the text in
`C:\Users\johnn\AppData\Local\Temp\opencode\mr-fd5235\startup-failure.txt`.
If a window appears stuck, note elapsed time/status and report it rather than
deleting caches, forcing preparation or closing unrelated processes.

## Separate second-person research review

The owner usability pass above does **not** close independent human review. Another
person can use the packaged standalone `Open-DqixResearchWindow.ps1` with a metadata
review packet, without a ROM. Follow `second-person-review-packet.md`: fresh project,
preview/import JSON, inspect the hypotheses and cited source, add their own named
local review, save, export and return JSON plus findings. They must state what they
could not verify without game data. Nothing is submitted upstream automatically.

The current owner's hands-on feedback can be returned first; no need to wait for
another reviewer, a second monitor or an external drive.
