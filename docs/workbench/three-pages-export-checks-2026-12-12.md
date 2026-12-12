# Three pages: counts and export checks, 2026-12-12

## Overview now shows two count blocks

One block counts files by type (the extension a file has). The other counts files by resource kind
(model, texture, sprite, animation, text, gameplay table, audio, movie, map, font, unknown). The page
says next to the second block: "A kind is read from the file name, not from its content". A file that
refuses to open is still counted under the kind its name gives. The status line names both blocks so no
reader adds them together.

## Export checks, run for real

`-ExportChecks -Workspace <ws> -CheckpointPath <checkpoint>` opens the window far off screen, goes to
each page, chooses a row, runs the same save the user runs, and reads the files back.

```
GAMEPLAY row 0: str_dbg_bc.bin | string offset into the data section (Script::GetDataString 0x02030A84) - ????
GAMEPLAY save said: Gameplay Data: saved 1,612 row(s) ... CSV reads back identical field by field; JSON rebuilt from the CSV is byte-identical.
GAMEPLAY files: gameplay.csv 1613 data row(s), gameplay.json 517756 chars
GAMEPLAY read back: first row is the chosen row: True, JSON names the table: True
GAMEPLAY: PASS, CSV and JSON hold the chosen row's table and its own values
UNIDENTIFIED files 2249
UNIDENTIFIED bytes: source 167876, saved 167876, same bytes: True
UNIDENTIFIED: PASS, the saved file is the source file byte for byte
EXPORT CHECKS: 0 problem(s)
```

## Two real defects the checks found, and the fix

1. **Gameplay export could never run.** It wrote into `EXPORTS` under the workspace, and the shared
   containment rule refused that destination, because the workspace is a protected location. The page
   now has a "Choose export folder..." button, keeps the save grey with "Choose an export folder
   first." until a folder outside the game data is picked, and shows the guard's own sentence if a save
   is ever refused.
2. **The unidentified save ignored the containment rule.** It copied straight into the workspace. It now
   uses the same chosen folder as the gameplay save, so both exports obey one rule.

Two smaller fixes: the gameplay grid showed the type name ("DqixGameplayRow") instead of the row's own
values, and the unidentified scan walked the whole workspace, listing the app's own logs. It now reads
only the game's `UNPACKED` tree, which is why the count moved from 3,000 at the cap to 2,249 real rows.

## Audit after the change

```
AUDIT: 15 pages, 536 working, 99 disabled, 3053 hidden, 0 problem(s)
COLD START: 8750 ms (process start to window)
WARM START: 7254 ms (second open, 268 rows)
```

## Checks that are one-workspace-deep

Every number here comes from the prepared workspace `b-7cba6c682658`, build `b-7cba6c682658`, on this
machine:

- the fifteen page counts and the audit's control totals;
- both export checks, which ran on rows from that workspace only;
- the Overview file counts and kind counts;
- cold and warm start, which vary by run (7.2 to 10.7 s cold, 4.8 to 7.3 s warm in today's runs);
- the Fonts and Symbols pages report their optional package as missing; a workspace with those packages
  is not tested.
