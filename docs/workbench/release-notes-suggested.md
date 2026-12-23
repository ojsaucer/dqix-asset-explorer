# DQIX Asset Explorer 0.8.0

A viewer and exporter for **Dragon Quest IX** (Nintendo DS, USA `YDQE`) assets.

## Highlights

- **One portable Windows exe.** Apicula and FFmpeg are built in. No install and no
  other tools are needed.
- **All Files tab.** See every file found in the ROM, including unknown and refused
  files.
- **View and export** 2D and 3D maps, models and animations, textures, audio, movies,
  fonts, and gameplay tables.
- **Safe by design.** Nothing is uploaded. The ROM is read-only. No game assets are
  included.

## Get started

1. Download the latest exe from the [releases page](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/releases).
2. Put the exe in a folder you own. Do not put it in `Program Files` or a synced folder.
3. Run `DQIXAssetExplorer.exe`.
4. Pick your ROM (USA `YDQE`). Keep the ROM outside the workspace folder.
5. Pick a workspace folder. The first preparation takes 40 to 75 minutes. Later opens
   are fast because they reuse the workspace.

## Known limits

Numbers are from the audit on commit `5cd920e8`.

- **Models**: 8,804 checked. 8,481 look clean in the rest view; 117 are pink (documented
  exception); 31 are invisible data; 175 are refused (155 are rigs with no mesh).
- **Thumbnails**: 57 list thumbnails are blank.
- **Animations**: withheld for 1,121 models.
- **Maps**: 43 map textures are missing in 30 areas; 219 of 669 3D maps have no 2D link.
- **Packages**: export writes raw member files only. There is no archive writer and no
  re-import.
- **Certification**: nothing is Certified.

## License

MIT. See [LICENSE](../../LICENSE).

---

This is an unofficial project. It is not affiliated with Nintendo, Square Enix, or Level-5.
