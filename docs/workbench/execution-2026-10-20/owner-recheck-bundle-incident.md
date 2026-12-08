# Owner recheck bundle incident — 2026-10-21

## Summary

The owner's manual recheck could not start. Two separate defects were found in the
handoff bundle, both in the packaging/hand-off step rather than in the application
logic. The bundle was repaired, re-verified and relocated; the exact launcher now
validates end to end from its final location.

## Defect 1 — the launcher file could not run (owner-visible)

`Open-recheck.cmd` had been generated with literal `` `r`n `` escape text instead of
real line breaks, so the whole file was one malformed command line. `cmd.exe`
displayed the window, failed to resolve the command, and the window closed. The
application was never started, so nothing appeared to "load".

Cause: the generator built the batch text with a single-quoted PowerShell string
containing `` `r`n ``, which is not an escape in single quotes. Every generated
wrapper in this session had the same defect.

Fix: the launcher was rewritten with real newlines, uses `%~dp0` so it resolves its
own app folder regardless of location, forwards any extra arguments (for example
`-ValidateOnly`), and pauses only when the app reports failure. It was then executed
exactly as the owner would run it.

## Defect 2 — the packaged app folder was missing 11 files (blocks startup)

The `app` directory of the handoff bundle was missing 11 allowlisted runtime files,
including `DqixGraphics.cs`. Startup therefore failed with the honest message
`Required viewer startup dependency is missing: DqixGraphics.cs`, which is exactly
the protection the startup helper is supposed to apply.

Scope: the same 11 files were absent from **all four** bundles built in this
session (`recheck-20261021-145744`, `owner-final-20261021-174124`,
`owner-recheck-20261021-180054`, `owner-current-20261021-180739`), while each
bundle's `app.zip` still contained all 93 files. The files were the oldest
generations in each bundle. The deletions happened after each build.

Cause: **not yet identified.** Every test cleanup path inspected is scoped to its own
GUID-named temporary directory, and no reviewed source path deletes release
allowlist entries. The 11 names do not correspond to one reviewed cleanup routine.
The earlier bundle verifications reported "zero mismatches" because they compared
only files that were present; a missing-file check was added afterwards and exposed
this.

Mitigation applied: the bundle was rebuilt from its intact archive, all **93**
entries were verified present **and** hash-matched against the release manifest, and
the bundle was copied out of the shared `%TEMP%\opencode` scratch area (where all
session scaffolding and test runs live) to a stable location. The exact launcher was
validated from that location: exit 0, 15,961 canonical assets, 268 map sources.
A real GUI launch from that launcher was also performed and closed cleanly.

## Verification from the final location

| Check | Result |
| --- | --- |
| `Open-recheck.cmd` with `-ValidateOnly` | exit 0; CanonicalAssets 15,961; MapSources 268; FullRowsResolved 268 |
| Real GUI launch through `Open-recheck.cmd` | loading window, then `DQIX private library - original images and previews` visible in **8.5 s**; closed cleanly; launcher exited |
| Packaged research workflow against the relocated bundle | **45 checks PASS**, exit 0 (`state\auto-research-check`) |
| Packaged file presence and hashes after the copy | **93/93 present, 0 mismatches** |
| Repository release inputs | 92/92 present; pinned converter present and hash-matched |

## Final handoff

- Location: `C:\Users\johnn\Desktop\dqix-owner-recheck-20261021`
- Entry point: `Open-recheck.cmd`; `START-HERE.txt` and `HUMAN-RECHECK.md` beside it.
- Fresh manual project root: `C:\Users\johnn\Desktop\dqix-owner-recheck-20261021\state\human`
- Manifest SHA256: `B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`
- 93/93 packaged files present and hash-matched after the copy.
- The app still uses the existing R3 prepared workspace for the catalog; the
  owner's project, cache, selections and exports stay under this folder's `state`.

## Follow-up required

1. Identify what removed the 11 files from four bundles in the shared temp area.
   Until then, do not treat a bundle in that area as durable evidence, and always
   verify **presence** as well as hashes for every manifest entry.
2. Generate every future batch/launcher wrapper with real newlines and add a
   generated-file parse check so this class of defect cannot ship again.
3. Re-run the owner's focused rows (H2b sprite speed, H3a model viewport, H5 simple
   explanation, H7 review-history discovery) against this bundle and record the
   build ID with the results.
