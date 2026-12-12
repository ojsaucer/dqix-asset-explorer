# Navigation and control audit, 2026-12-12

`-NavigationAudit -Workspace <ws> -CheckpointPath <checkpoint> -Out <csv>` opens every page, shows the
window far off screen so the layout is real, and records one row per control. It exits 1 when a page
has a defect, so the check is a number, not an opinion.

## What it measures, per page

- that the page opens, and its heading;
- the status line, which is the page's empty state as well as its report;
- how many rows the page holds;
- that the shared search box exists and is live;
- that the details pane is reachable;
- for every button, field and menu item: **works**, **disabled** with the plain reason a user reads,
  or **hidden**. A grey control with no reason is a defect. An export control that is live while the
  page lists nothing is a defect.

## Result on the prepared workspace `b-7cba6c682658`

```
PAGE Textures         rows 100  controls 49/4/138    "15680 / 15680 unique PNGs | page 1 of 157"
PAGE Sprites          rows 100  controls 48/9/133    "1381 / 1381 sprite sources | page 1 of 14"
PAGE Maps             rows 100  controls 34/9/152    "Preview only - exports use original PNGs..."
PAGE Models           rows 100  controls 48/16/167   "0 model files | page 1 of 1 | Preview only"
PAGE Fonts            rows 100  controls 28/10/198   "Fonts unavailable: the optional font mask package..."
PAGE Symbols          rows 100  controls 28/15/205   "Symbols unavailable: No optional symbol evidence..."
PAGE Audio            rows 100  controls 28/9/208    "Audio: native formats are metadata-only..."
PAGE Player Preview   rows 100  controls 34/2/216    "Player Preview: select a controlled 3D-compatible sample."
PAGE All Files        rows 100  controls 36/9/200    "All Files: 0 file(s)"
PAGE Text             rows 100  controls 29/2/214    "Load text tables started."
PAGE Animations       rows 100  controls 26/3/217    "Animations: every native clip..."
PAGE Movies           rows 100  controls 28/2/216    "Movies: MODS containers, the in-app player and MP4 export."
COLD START: 10707 ms (process start to window)
WARM START: 5448 ms (second open, 268 rows)
AUDIT: 12 pages, 420 working, 90 disabled, 2260 hidden, 0 problem(s)
```

## What was wrong and what was fixed

- **Every page reported `status=""`** at first: the audit could not find the status line because the
  label had no name. The viewer now exposes `StatusText`, and the label is named for accessibility.
- **58 grey controls had no reason.** A new `ControlSweep` runs after the shell publishes its chrome
  and gives every disabled control one plain sentence: "Choose a clip first.", "Nothing is playing.",
  "This is already the first page.", and one honest fallback for the rest. The numbers above are after
  this change; before it the audit reported 70 problems.
- **Buttons named by symbol only** (`|<`, `<`, `>`, `>|`) were the worst case: a user cannot read them,
  and the sweep now says "This is already the first page." or "This is already the last page.".
- **The search box** was named "Search active section"; it is now "Search" with a description that says
  what typing does.

## Pages the directive names but the window does not have

`NO PAGE: Overview`, `NO PAGE: Gameplay Data`, `NO PAGE: Unidentified Resources`. The other twelve
directive categories map onto the twelve pages: Characters and NPCs to Player Preview, Archives to All
Files, Text and Dialogue to Text. These three need a decision: Overview is a summary page that does not
exist yet, Gameplay Data has tables inside the Text page but no page of its own, and Unidentified
Resources is a filter, not a page. I did not invent a page to make the list look complete.

## Not done in this pass

The per-type viewer control sets from the directive (orbit, pan, zoom and the rest), and the headless
125 and 150 percent scaling check. The scaling check is next: lay out the welcome and ROM screens with
a scaled font, measure every control against the client area, and fail on clipping.

## Known limitation of the audit

The audit runs on one prepared workspace. A page whose optional package is missing (Fonts, Symbols)
reports its own unavailable text, and that text is what the audit records; it does not prove the page
works when the package is present.
