# First launch, 2026-12-12 (Agent 3, Desktop Experience)

## What changed

- **New `Shell/DqixWelcomeForm.cs`.** The first screen of the program, with three actions and no other
  choice: open a ROM, open a workspace made earlier, or read the short guide. It states the free space
  of the workspace drive, says preparation needs about 3 to 5 GB, and lists what the explorer holds in
  plain words. The guide opens and closes in place; it does not start a second window.
- **`Program.cs`.** A start with no usable workspace now shows the welcome screen. The old path printed
  a command line for the user to copy. A workspace chosen on the welcome screen is resolved again
  before the start path continues, so an older workspace opened from another folder works.
- **`Preparation/RomPicker.cs`.** Added `Preselect(path)`, so the ROM chosen on the welcome screen
  arrives in the preparation window and its compatibility check runs at once. Added an **Elapsed** line
  that ticks once per second while a run is live and stops at the end, and a fixed **If preparation
  stops** line that gives the three usual causes and the next step.

## Evidence, headless, no window on the owner's desktop

Both screens are built, placed off screen at (-6000, -6000), shown, painted with `DrawToBitmap`, and
their controls printed. This is the same pattern the repair dialog already uses.

```
DQIXAssetExplorer.exe -WelcomeShot -Workspace <workspace> -Out <png>
  Welcome: 780x560
  Button: Open a Dragon Quest IX ROM
  Button: Open an existing workspace
  Button: Help and getting started
  Label: Preparation needs about 3 to 5 GB of free space. This drive has 22.6 GB free.

DQIXAssetExplorer.exe -PrepareShot <rom> -Workspace <workspace> -Out <png>
  Prepare: 720x420
  Label: DRAGONQUEST9 (YDQE), 256 MB, SHA-256 a5bbe96f69256d97...
  Label Elapsed: Elapsed: not started
  Button: Prepare
```

Pictures: `%TEMP%\v1-04-welcome.png` and `%TEMP%\v1-04-prepare.png`. They were viewed during this
change: the three actions, the guide button, the free-space line and the compatibility line all render
without clipping at 100 percent.

**Blocked:** 125 and 150 percent scaling, and the live progress and cancel behaviour of a real
preparation, were not captured. A real preparation needs a ROM run and 20 to 40 minutes, and the owner
does not want a window opened on his desktop without his word. Steps for the owner: set display scaling
to 125 percent, start the program with no arguments, press the first button, and take one picture of
the welcome screen and one of the preparation screen while it runs; then press Cancel and confirm the
workspace says incomplete.

## A dead end the section check found and this change fixed

`-SelfCheck` failed two sections: **Animations** and **Movies**. Both pages existed as files, and a
commit on 2026-12-11 had wired them into the navigation, but a later change left the section name
arrays at ten entries. `NavigateTo` therefore refused both names, and extending the state array would
have run past the name arrays in the shell-layout restore. This change puts the two names in all four
places (name list, state array, headings, shell layout), adds the two tab pages and the two navigation
rows, and splits the old `else` branch so a page index cannot fall through to Symbols by accident.

After the fix: `SELF-CHECK: all sections opened`, including `PASS: section opens: Animations` and
`PASS: section opens: Movies`, with the Models, Textures, Audio and Archive control checks still green.

## What is not started from the directive

One navigation system for every category with no duplicate viewers, the per-type viewer control sets,
the "a control that does not work must not look like it works" audit across every page, the cold and
warm start measurements, and screenshots of every major screen.
