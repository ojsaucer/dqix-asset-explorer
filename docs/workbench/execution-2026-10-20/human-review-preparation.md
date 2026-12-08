# Human review preparation — 2026-10-21

**Current state: ready for the owner's manual session.** The current review bundle
passed packaged research (45 checks) and all configured existing-data performance
budgets. Automated measurements are finished; the owner may now use the manual CMD
without interfering with their timing samples.

Prepared a current **development** bundle and a 15–20 minute human test guide.
No new extraction, ROM preparation, clean-room run, candidate freeze, publication,
or existing-cache deletion was performed. No user project was modified.

## Exact review build

- Review ID: `human-review-20261021-123246`.
- Folder: `%LOCALAPPDATA%\Temp\opencode\human-review-20261021-123246`.
- Double-click `Open-manual-review.cmd`; `START-HERE.txt` and `HUMAN-REVIEW.md`
  contain the manual procedure and feedback template.
- Persistent procedure: `docs/workbench/HUMAN-REVIEW-2026-10-21.md`.
- Fresh manual state root: `%LOCALAPPDATA%\Temp\opencode\mr-fd5235`.
  Manual research root is its `human` child; automatic verification uses separate
  `auto-projects` and `perf-cache` children.
- Manifest: **93 entries, zero mismatches**, SHA256
  `BED7C210DE68748EC568C0F4B32645CF44EDD696933111323CD10015278EAD21`.
- Archive SHA256:
  `357F8E1EE91CDD99A4E45E443C96693A1CAAFF15A0CBA0519339705D4AF93633`.
- All packaged files matched the current source at review setup verification.

The wrapper uses an explicit existing R3 checkpoint, separate workspace/startup
cache/selections and failure summary; it does not pass a ROM or run preparation.
The model preview path can populate its existing disposable prepared-workspace
model cache; that cache is not isolated and this is not a whole-drive portability
acceptance claim. The wrapper and instructions live outside the manifest-managed
`app` folder so they do not invalidate its package hashes.

## Verification

Packaged `Test-DqixFreshPackageResearch.ps1`: **45 checks PASS**, exit 0, against
the existing R3 checkpoint. Evidence in the review folder:
`packaged-research.log` and `automated-research\evidence.json`. This verifies the
current package's actual control workflow, not fresh-ROM preparation or human review.

Started a bounded existing-data performance/cache run using one fresh startup-cache
sample and three warm samples, unchanged budgets, current packaged helpers and
post-quiescence cache sampling. It performs no cache deletion. Before/after model
cache inventories and checkpoint hashes are recorded; results are pending at this
entry's creation. Do not infer cache stability from launch alone or erase old orphans.
Logs/results will be recorded under this review folder's `performance` directory and
`post-shutdown-cache-result.json`.

### Returned performance and native-model cache results

The run completed with **Performance=Pass**, exit 0, one cold startup-cache and
three warm samples on the identified bundle. All configured checks passed without
relaxing budgets or dropping samples:

| Metric | Observed | Ceiling |
| --- | ---: | ---: |
| Cold helper-process first useful results | 10.672 s | 60 s |
| Warm first useful results (maximum) | 8.506 s | 30 s |
| Warmed search (maximum, debounce included) | 196.615 ms | 500 ms |
| Native preview (maximum) | 35.126 ms | 250 ms |
| Map preview (maximum) | 110.893 ms | 250 ms |
| First model availability (maximum) | 44.007 s | 180 s |
| UI heartbeat p95 / maximum | 71.600 / 270.374 ms | 200 / 1,000 ms |
| Warm peak working set | 313 MiB | 1,024 MiB |
| Warm startup-cache bytes | 155,876,771 each cycle | No increase |

This harness measures its own worker start through actual form readiness, **not**
CMD/VBS invocation overhead; human startup timing is still valuable. Cold means a
fresh startup application cache, not a cold model cache or OS cache. These are
observations on this internal drive, not external-drive or whole-release acceptance.

Native-model cache bytes increased from **1,946,756 to 2,010,022** during the cold
sample, then remained **2,010,022 in all three warm samples**, after shutdown drain.
The before/after inventory found **45 old pending directories before and after**,
with **zero new pending directory names**. The checkpoint SHA256 is unchanged.
No old orphan was removed. This supports the corrected graceful-shutdown path in
this run; it does not establish forced-exit recovery or a universal cache bound.

Retained `model-cache-before.json` / `model-cache-after.json` contain all file
paths, sizes and hashes. The initial outer inventory's `Measure-Object` call could
not sum ordered-dictionary `Bytes`, so its total fields were null. Totals above were
recomputed from those exact saved file lists, without rerunning the measurement;
`post-shutdown-cache-result-corrected.json` records that correction. The original
result is preserved, not silently rewritten. F1's own per-sample totals and all
budget results were already valid. See `performance\performance.json` and
`performance.log` in the review folder.

## Human evidence requested

Pass/Fail/Skipped by H1–H7 (optional H8 import), OS/resolution/real display scale,
first/second loading and useful-result waits, exact reproducible clicks/keys and
messages, screenshots/short recordings for clipping or repaint artifacts, close ->
Cancel behavior while thumbnails load, saved project/reopen persistence, evidence
vs hypothesis clarity and the most confusing interaction. Optional real 150%/200%
and assistive-technology checks are marked Skipped if unavailable. The owner session
does not stand in for a separate person's metadata-packet review.
