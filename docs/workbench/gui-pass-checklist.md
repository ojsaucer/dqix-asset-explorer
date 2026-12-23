# GUI pass checklist (V1.0 release gate)

This is the only check that closes V1.0. Everything else is automated. None of the screens below has
been looked at by the agent; the tests prove the code path, not the window.

Time: about ten minutes. Use a machine with the prepared workspace from the ROM.

Start it:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 -RomPath "D:\Games\dqix.nds"
```

Do the steps in this order. After each step, write "ok" or what you see.

## 1. Window opens

- **Do:** wait for the window.
- **Correct:** the main window appears with tabs "Preview", "Sprite preview", "Details", "3D models",
  "Research", "Audio", "All Files", plus "Maps (derived preview)", "Fonts" and "Battle UI" in the
  inspector. A status line shows the workspace.
- **If wrong:** note which tab is missing and any error text in the status line.

## 2. Models tab

- **Do:** open the "3D models" tab. Pick one model from the list, for example `p_h050a` under
  `chara`. Open a second one with a different shape.
- **Correct:** a list of models appears. The selected model shows its node, shape and material
  counts, and a render with texture. Press play on a pose clip and the mesh moves.
- **If wrong:** say if the list is empty, if the render is blank or black, or if the counts are zero.

## 3. Audio tab

- **Do:** open the "Audio" tab. Pick one archive. Select a row and press Play.
- **Correct:** rows show codec and length. Play gives sound for a stream or sample. Stop silences it.
- **If wrong:** say if the tab is empty, if rows have no length, or if Play does nothing.

## 4. All Files: package row

- **Do:** open the "All Files" tab. Select a package, for example `data/data/chara/chara.chr`. Look at
  the middle list and the hex panel.
- **Correct:** the member list fills with names and sizes. The hex panel shows the selected member.
  The status line names the package.
- **If wrong:** say if the member list stays empty.

## 5. Movie row

- **Do:** select a movie in the All Files list, for example `data/data/movie/mv0000.mods`. Press
  "Export archive...". Choose an empty folder.
- **Correct:** the status line says what the movie holds: frame count, size, rate, codec. The export
  writes the frame-table JSON and the keyframe slices into the folder you chose.
- **If wrong:** say the exact status text.

## 6. Text row

- **Do:** select a text table, for example `data/data/movie/movielist.bin`. Press "Export archive...".
  Choose an empty folder.
- **Correct:** the status line shows the string count and the encoding (ASCII or Shift-JIS). The
  export writes a UTF-8 text file and a JSON file.
- **If wrong:** say the exact status text, and whether the encoding looks wrong for the strings.

## 7. Map archive

- **Do:** select `data/data/map/B01M05.ambl`. Read the member list, then press "Export member" on the
  `.nsbtx` row. Choose a file name and save.
- **Correct:** three rows: the `.bmbl` says "BMBL map block: layout not interpreted, bytes exportable
  as a member", the `.dat` says "Text: 1 string(s)", and the `.nsbtx` says "BTX0: 19 texture(s),
  19 palette(s)". The saved `.nsbtx` exists and is not empty.
- **If wrong:** say which row text differs and how many textures it reports.

## 8. Raw export of an unknown container

- **Do:** select `data/data/menu/bg_lv5.pac`. Press "Export raw" and save it as `bg_lv5.pac`. Compare
  the file size with the original.
- **Correct:** the status line says the size and a hex signature (it looks like `0x828C8296`) and that
  there is no reader for this container. The saved file is the same size as the original.
- **If wrong:** say the size shown and the size you got.

## 9. Whole-package export

- **Do:** select a package again, for example `chara.chr`. Press "Export archive...". Choose an empty
  folder. Press it a second time into the same folder.
- **Correct:** the first export fills the folder with member files. The second export refuses, because
  the folder is no longer empty.
- **If wrong:** say what the second press did.

## What to send back

For each step: the number, "ok" or one sentence on what you saw, and the exact status text if there
was one. A screenshot per step is enough. Do not fix anything on the machine; report it.
