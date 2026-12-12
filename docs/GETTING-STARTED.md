# Getting started

This program shows you what is inside your own copy of Dragon Quest IX, and saves what you see as
ordinary files. It never changes the game file.

## First start

1. Open `DQIXAssetExplorer.exe`. No command line is needed.
2. Press **Open a Dragon Quest IX ROM** and choose your game file. It usually ends in `.nds` and is
   about 128 to 256 MB.
3. The program reads the file and shows the game name, the region code and the size. If it cannot use
   the file, it says why in one sentence.
4. Press **Prepare**. The window shows the current step, how long it has been running, and a
   **Cancel** button. The first preparation takes 20 to 40 minutes and needs about 3 to 5 GB of free
   space; the first screen shows the free space of the drive before you start.
5. When preparation ends, the explorer opens. On a later start, press **Open an existing workspace**
   and choose the same folder.

Cancel is safe. A stopped preparation leaves the workspace marked incomplete, so the program cannot
mistake it for a finished one; run it again when you are ready.

## When a step fails

The window keeps the last line: it names the step that stopped and the first thing to check. The
usual causes are a full disk, a folder you cannot write to, or a game file from another region. Fix
that cause and choose the ROM again. Nothing is written beside the program.

## What is on screen

The list on the left holds one page per kind of thing: Overview, All Files, Models, Animations,
Textures, Sprites, Maps, Characters and NPCs, Text and Dialogue, Gameplay Data, Audio, Movies, Fonts,
Archives and Unidentified Resources.

- A page with nothing to show says so, and says what to prepare or choose to fill it.
- Every page has a search box and a place to see the details of what you selected.
- Export buttons use plain words: **Export image**, **Export model**, **Export sound**. A button that
  cannot work on the current selection is greyed out, never a trap.
- Technical detail, when you want it, sits in a panel you can open: it names the file and the step that
  produced the result.

## Keyboard and display

- `Tab` moves between controls, `Enter` presses the focused button, `Esc` closes a dialog.
- The window keeps its layout at 100, 125 and 150 percent display scaling. If a control looks clipped,
  that is a defect; report it with the percentage you use.
- The list on the left takes the arrow keys. The search box takes `Ctrl+A` and `Ctrl+C` like any text.
