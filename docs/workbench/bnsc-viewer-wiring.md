# Screen preview: wiring list for the master

The composition works and is proved on 149 screens. This is the smallest change that puts it in the
viewer. The code already exists in `tests\v1-01\Invoke-DqixBnscCompose.ps1` (the `BnCompose` class); it
is not in the app because the panel is master-owned.

## 1. One new helper file

Add `DqixBnsc.cs` at the repository root with the `BnCompose.Compose(byte[] chars, byte[] palette, byte[] screen)`
method exactly as written in the test script. It returns a `Bitmap` and an `Error` string, and uses the
DQIX wiki field rules already recorded in `docs\specs\screen-layers.md` §6.

Register it in the four places a new runtime file needs:

- `CompileAll2.ps1`,
- the startup fingerprint list,
- `dqix-release-files.json`,
- `DqixPreparationStages.ps1`, as application-only (it produces no stage output).

## 2. Where the call goes

In the All Files preview, where a `.bnsc` member is opened today:

1. `DqixGraphics.ReadPac(...)` on the host `.pac` (already done for other members);
2. take the opened `.bnsc`, then look for `<stem>.bncg` and `<stem>.bncl` in the same pack;
3. if a name is missing, take the largest `.bncg` and `.bncl` in the pack (the published note says every
   one of its 659 screens fits the largest);
4. call `BnCompose.Compose(char.Data, pal.Data, screen.Data)`;
5. show `Bitmap` in the picture panel; if `Error` is set, show the message with the pack and member names
   and name the missing member.

## 3. The button

Add **Compose screen** next to the existing picture actions for `.bnsc` members, and an **Export PNG**
that saves the same bitmap at native size (256×192 for most screens) named
`<pac stem>__<screen name>.png`. Keep it out of the export baskets: this is a derived preview, not a
native asset.

## 4. Test to register

`Test-DqixBnscCompose.ps1` should assert: `bg_bt.bnsc` composes to 256×192, `bg_iilist.bnsc` composes,
and a pack without a `.bncl` fails with the named message. Register it in `tests/registry.json` as
`real-checkpoint`, `Gate: false`.

## 5. Batch export

The tool already writes a whole export set: `Invoke-DqixBnscCompose.ps1 -All -ExportRoot <ws>\Exports`
creates `<ws>\Exports\screens-<timestamp>\`, one PNG per screen plus `manifest.json`. The manifest lists
the source `.bnsc`, its `.bncg` and `.bncl` with their SHA-256 values, the PNG name and its hash, the
size and the count of flipped tiles. A run writes a new folder and never reuses one.

For the app, the same call belongs behind an **Export all screens** button that writes into the export
basket folder; the PNGs are derived previews, so they stay out of the native baskets.

## 5a. Sprites, the same shape

`.spr` needs the same three pieces of wiring, with one helper in place of `BnCompose`:
`DqixSpr.cs` with `SprCompose.Read(bytes, frameIndex)`, called for a `.spr` leaf in All Files, a frame
picker (0 to `frameCount - 1`), and **Export PNG** at 1× and 8×. The rules are in
`docs/specs/spr.md`; 1,297 of 1,298 sheets in `data\ani` compose, and frame 0 gives every item icon.

## 6. What the user sees

149 screens become drawable, at native size, with no missing pieces: the batch composed all 149 with
zero failures, and the export set holds 149 PNGs and one manifest.
