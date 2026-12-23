# Top menu restructure screenshots and self-test evidence

Worktree: `work/q1f-menu-restructure`, base `3722a07dd83f`.

The screenshots come from the Release build of `DQIXAssetExplorer.exe` run with
`-SelfTest` against the prepared workspace
`C:/Users/johnn/Desktop/v1-acceptance/v10-fresh-9e7e095-2026-12-18/workspace`.
The full `-Screenshots` output stayed in the untracked worktree folder
`q1f-menu-report/shots/`; the files below are the copies for review.

## Screenshots

- `screenshots/menu-file.png` - File menu open (dark theme).
- `screenshots/menu-2d.png` - 2D menu open.
- `screenshots/menu-3d.png` - 3D menu open.
- `screenshots/menu-data.png` - Data menu open.
- `screenshots/menu-text.png` - Text menu open.
- `screenshots/menu-view.png` - View menu open.
- `screenshots/viewer-2d-textures-1920x1080.png` - Textures viewer, left tab column gone.
- `screenshots/viewer-2d-sprites-1920x1080.png` - Sprites viewer, left tab column gone.
- `screenshots/viewer-models-1920x1080.png` - Models viewer, left tab column gone.
- `screenshots/viewer-text-1920x1080.png` - Text viewer, left tab column gone.

`selftest-report.txt` is the matching self-test report. All eleven workspace
families passed at 1920x1080 and 1366x768 with no clipping. The one failed row is
`Layout after restart`: the base viewer deliberately opens All Files and does not
restore the saved section, search or asset; the menu change did not touch that
code path. The model binding row was skipped because `-Model` was not passed.
