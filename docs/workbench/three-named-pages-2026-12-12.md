# The three named pages, 2026-12-12

The directive names fifteen categories. Twelve had pages. This change adds the other three, so the
window now has fifteen, and the navigation audit opens all of them.

## Overview

A real summary, not a second welcome screen. It shows the workspace path, the number of files on disk,
the size on disk, the newest file (the prepared date), the catalog row count and the shared occurrence
count, then a count per file type, and one button per main section so the page is also the way in.

The walk stops at ten seconds or 400,000 files and says "stopped at the cap" when it stops early. It
runs on a worker, so the page opens at once.

## Gameplay Data

Reads the typed string tables (`str_*.bin`) on a worker, inside a twenty-second and 400-table cap. It
shows a grid with the table name and the typed row, a search box that filters as you type, a details
line for the chosen row, and an export button that writes CSV and JSON through the existing typed
export. The button is greyed with a plain reason until rows exist.

## Unidentified Resources

Scans the workspace once, inside twenty seconds and 3,000 rows, and lists every file whose first four
bytes match no format the app reads. Each row gives the container folder, the path inside the
workspace, the size and a plain reason, for example "The first four bytes are not a format the app
reads: ".". The chosen row can be saved as original bytes, unchanged, to `EXPORTS/UNIDENTIFIED`.
When nothing is unidentified the status line says so instead of showing an empty grid.

## Audit after the change

```
PAGE Overview              open=True rows=100 controls=27/3/225  heading="Overview - this workspace at a glance"
PAGE Gameplay Data         open=True rows=100 controls=27/3/225  heading="Gameplay Data - typed tables"
PAGE Unidentified Resources open=True rows=100 controls=27/3/225 heading="Unidentified Resources - files no reader claims"
COLD START: 7254 ms (process start to window)
WARM START: 5526 ms (second open, 268 rows)
AUDIT: 15 pages, 538 working, 98 disabled, 3007 hidden, 0 problem(s)
```

`NO PAGE` no longer appears: all fifteen directive categories have a page.

## A defect the change found and fixed

The heading line chose its text from a six-name list indexed by the section number. Adding three
sections put two of them past the end of that list, and each of the new pages threw "Index was outside
the bounds of the array" when opened. The audit caught it on the first run; the three headings are now
named in the same line, and the run above is clean.

## What these checks do not prove

- **One workspace deep.** Every number comes from the prepared workspace `b-7cba6c682658`. Fonts and
  Symbols report their own "optional package is missing" text; a workspace with those packages is not
  tested.
- **The gameplay export** was not exercised in this run: no rows were chosen, so the button stayed
  greyed with its reason. The CSV and JSON writer itself is the one the gameplay probe already uses.
- **The unidentified scan** ran inside its cap; the number of rows it found is in the status line on
  the page, not in this note.
- **Scaled layouts** at 125 and 150 percent are not checked yet.
