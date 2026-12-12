# Sprites: counts, frame step and export, 2026-12-12

## How many there are

- **1,381 sprite sources** in this prepared workspace (`data/ani/...spr` and similar).
- **264 of them have more than one frame.** I read every source: 1,381 of 1,381 scanned, frames
  loaded through `DqixSpritePreview.Load`.
- The first multi-frame source is `data\ani\damage_num.spr`, with **9 frames, with a frame box that reads 0 to 9**. It sits on page 1, row 27.

These numbers do **not** match the earlier "1,448 of 1,526 sprites decode" figure. Different census,
different workspace, or both; I have not reconciled it and I am not going to quote one as the other.

## The page now says how many there are

A line above the sprite list reads:

```
Sprites in this workspace: 1381 sources; this page shows 100 of 1381 matches.
```

Its control name is `SpriteWorkspaceCount`, so a probe can read it.

## Frame step, proved

```
SPRITES frame range: 0 to 9
SPRITES preview: 8x16 image
SPRITES frame step EXERCISED: frame box 1 of 9
```

## Sprite export, proved

The probe exported into a `sprites` folder that did **not** exist. The app created it:

```
sprites/assembled-7c3c207a1b7e4d7e97e9243defb12147/current.png
signature 89504e470d0a1a0a   width 8   height 16   bytes 218
sha256 990bdd5651d7d11409f2647122195393f69cc359b8a1cda2794a47f6db9ce116
```

Next to it: `assembled-export.json` and `verification.json`.

## Two code changes from this

- `ExportCurrentSpritePng` now makes the folder a user picked, or says plainly why it cannot, the same
  rule the texture export follows.
- `InspectFrame` refuses a frame that does not exist and says so in the sprite status line, instead of
  throwing `Frame index out of bounds`. A one-frame sprite used to throw there.

## The worker stop is fixed

An export writes `export-report.json` with `Completed: true` **after** its last file. The probe now
waits for that file and reads `AssetCount` from it:

```
TEXTURES report: completed=true assetCount=100 occurrenceCount=492
TEXTURES export: 100 PNG file(s) in ...
```

The folder count and the report now agree, so a half-finished folder cannot be read as a result.
