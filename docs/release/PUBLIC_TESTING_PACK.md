# DQIX Asset Explorer: public testing pack

Version 1.0.0 public beta. This pack is for people who will **use** the tool, not build it.
You do not need a compiler, PowerShell knowledge, or any developer tool.

## 1. Getting started

1. Download `DQIXAssetExplorer.exe`. Keep it in its own folder.
2. Make sure you have your **own** copy of *Dragon Quest IX: Sentinels of the Starry Skies*
   (USA, `YDQE`) as a `.nds` file. The file name ends in `.nds` and it is about 128 MB or more.
   The tool does not download a ROM and does not work without one.
3. Free at least **10 GB** on the drive that will hold the workspace.
4. Double-click `DQIXAssetExplorer.exe`.
5. Choose the ROM when asked, then choose an empty folder for the workspace.
6. Wait while the tool prepares the workspace. The first run takes about **20 to 40 minutes**.
   The window shows each step. Do not close it.
7. When preparation ends, the window says **Prepared the workspace.** Close the tool and start it
   again. Pick the same workspace folder. Later starts reuse the prepared workspace and take
   seconds, not minutes. This restart is needed in this build only; a later build opens the
   workspace for you.
8. Use the left column to open each section: Textures, Sprites, Maps, Models, Fonts, Symbols,
   Audio, Player Preview.
9. Select an item to preview it. Use **Export** to write a file; the tool always asks for an empty
   destination folder and refuses to overwrite.

## 2. Compatibility and system requirements

- Windows 10 or Windows 11, 64-bit.
- 4 GB of RAM or more. 8 GB is recommended for models and maps.
- About 10 GB free disk space for one prepared workspace. Each ROM copy gets its own workspace.
- A display of 1280x720 or larger. 1920x1080 is recommended.
- No internet connection is needed after the download. The tool never uploads your ROM or files.
- The USA revision (`YDQE`) is supported. Other regions and revisions are refused by name; they
  are not silently accepted.

## 3. Known issues

1. **A second copy of the tool cannot open the same prepared workspace while the first copy is
   running.** The second copy shows one clear reason and exits. Close the first copy first.
2. **Preparation needs free space.** If the disk fills, preparation stops with an error and leaves
   the old workspace unchanged. Free space and run it again.
3. **Some sections show metadata only.** A few families have no picture yet; the tool says so
   instead of showing a placeholder picture.
4. **Very long paths and non-ASCII folder names** are supported, but keep the workspace path under
   200 characters to avoid Windows limits on some export tools.
5. **Antivirus software may scan the first start slowly.** This is normal for a new unsigned
   executable.
6. **A known bug:** if the export folder is read-only, full, or the app may not write to it, the
   export can stop with a technical error message instead of one plain sentence. Workaround:
   export into a new folder that you made and can write to, such as one under `Documents`. This is
   fixed in the next build.

## 4. Testing checklist

Please try each line and mark it Pass, Fail, or Not tried. Add a note for every Fail.

| # | Step | Pass? |
|---|------|-------|
| 1 | Start the tool on a machine that never ran it | |
| 2 | Pick the ROM and an empty workspace folder | |
| 3 | Preparation finishes without an error | |
| 4 | Close the tool and start it again; it reuses the workspace | |
| 5 | Open Textures and preview five textures | |
| 6 | Export one texture as PNG and open it in an image viewer | |
| 7 | Open Sprites and export one sprite sheet | |
| 8 | Open Maps and preview one map | |
| 9 | Open Models, preview one model, export glTF | |
| 10 | Open the glTF file in Blender and confirm the mesh is visible | |
| 11 | Open Fonts and export one glyph | |
| 12 | Open Symbols and preview one symbol | |
| 13 | Open Audio and play one sound | |
| 14 | Export one WAV and play it | |
| 15 | Export one MP4 and play it | |
| 16 | Export a CSV and open it in a spreadsheet | |
| 17 | Open Player Preview and preview one weapon | |
| 18 | Cancel a long export; confirm no half-written files remain | |
| 19 | Try a wrong file as the ROM; confirm a clear refusal | |
| 20 | Try a read-only or full destination; confirm a clear refusal (known bug: it may show a technical message) | |
| 21 | Use 125% and 150% display scaling; confirm nothing is cut off | |
| 22 | Move the workspace folder, then reopen the tool and point it at the new place | |

## 5. Bug report template

Copy this into your report and fill every line. One report per problem.

```
Title:
Severity: crash / wrong result / cosmetic
Version (open the Help menu, then About):
Windows version:
Display size and scaling:
What I did (steps 1, 2, 3...):
What I expected:
What happened:
Did it happen again after a restart? yes / no
Files: screenshot, and the Diagnostics report if the tool made one
```

Do **not** attach your ROM, your extracted game files, or your workspace.

## 6. Changelog

### 1.0.0 (public beta)

- First public build: prepare a ROM once, then browse and export textures, sprites, maps, models,
  fonts, symbols, audio, and player-part previews.
- Every export goes to an empty folder and is written all at once or not at all.
- Cancelling an export removes the files it started.
- A prepared workspace is reused on later starts.

## 7. How to send diagnostics safely

1. There is no report button. When a preparation or a check fails, the tool writes a report into
   the `Diagnostics` folder in your workspace. Open that folder and take the newest file or folder
   in it; the name has the date and time.
2. The report lists file names, sizes, hashes and error text. It does **not** contain the ROM.
3. Open the report first and check it. Remove anything you do not want to share.
4. Attach only the report and a screenshot. Never attach the ROM, the workspace, or exported game
   assets.
5. Send the report through the same place you got the test build.
