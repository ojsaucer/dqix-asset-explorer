# MODS movie container (Nintendo DS "Mobiclip")

Format spec for the container only. Status: implemented and verified on the seven retail movies of the
supported ROM (2026-12-11). The picture payload inside the chunks is a Mobiclip bitstream (an H.264-like
codec); this spec stops at the chunk and frame-table level, because that is all this tool reads. Decoding
the pictures is done by FFmpeg's `mobiclip` decoder.

All values are little-endian. Offsets are byte offsets from the start of the file.

## 1. Header

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 6 | `MODSN2` or `MODSN3`. Byte 4 is `N`; byte 5 is `2` or `3`. |
| 0x06 | 2 | Video codec id. `10` in every file of this ROM. |
| 0x08 | 4 | Frame count. |
| 0x0C | 4 | Width in pixels. `256` in every file of this ROM. |
| 0x10 | 4 | Height in pixels. `192` in every file of this ROM. |
| 0x14 | 4 | Frame rate as a 24.8 fixed-point number: `fps = value / 0x1000000`. |
| 0x18 | 2 | Audio codec id. `0` means no audio. |
| 0x1A | 2 | Audio channels. |
| 0x1C | 4 | Audio sample rate. |
| 0x20 | 4 | Largest frame payload in bytes. |
| 0x24 | 4 | Audio info offset. `0` when there is no audio. |
| 0x28 | 4 | Keyframe table offset. |
| 0x2C | 4 | Keyframe count. |
| 0x30 | 2 | `HE`. |
| 0x32 | 2 | Not used by this reader. |
| 0x34 | — | First frame chunk. |

## 2. Frame chunks

Chunks run from 0x34 to the start of the keyframe table (or to the audio info block when that comes
first, whichever is lower).

Each chunk starts with one 32-bit word:

```
payloadSize = word >> 14        audioBlocks = word & 0x3FFF
```

`audioBlocks` bytes of audio payload follow the video payload when the file carries audio.
The next chunk starts at `chunk + 4 + payloadSize`.

The walk must land exactly on the end of the frame data and must find exactly the frame count the
header declares. Both are checked; a mismatch names the frame number and the offset.

## 3. Keyframe table

`keyframeCount` entries of 8 bytes at `keyTableOffset`:

| Offset | Size | Meaning |
| --- | --- | --- |
| +0 | 4 | Frame index. |
| +4 | 4 | Byte offset of that frame's chunk. Must fall inside the frame data (0x34 up to the table). |

## 4. Measured cases

Both files are from the prepared workspace `a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\movie`.

| Measure | `TD_nouhin_DS_form.mods` | `to_be_conteinued_A.mods` |
| --- | --- | --- |
| file size | 1,898,140 bytes | 245,148 bytes |
| SHA-256 | `f94a513550f8aad935bdee83c9b805706fcd996be8b10ee7cdfa85986b3ca0a5` | `e49b19a794ad5528c540062fa6cc806369f156e9a3335c199c487794e124cbbc` |
| video codec | 10 | 10 |
| frames | 1,196 | 285 |
| size | 256x192 | 256x192 |
| frame rate | 12 | 15 |
| audio | none | none |
| largest frame | 14,256 | 5,280 |
| keyframe count | 57 | 1 |
| keyframe table | 1,897,684 | 245,140 |
| first frame chunk | offset 56, payload 228 | offset 56, payload 228 |
| last chunk end | 1,897,684 = table start | 245,140 = table start |

In `TD_nouhin_DS_form.mods` the first keyframe entry is frame 0 at offset 52: the first chunk word sits
at 52 and its payload at 56, so the keyframe table points at the word, not at the payload. The last
keyframe is at 1,807,652.

## 5. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$path = '<workspace>\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\movie\TD_nouhin_DS_form.mods'
$m = [DqixModsMovie]::Read([IO.File]::ReadAllBytes($path), $path)
$m.FrameCount; $m.Width; $m.Height; $m.Fps; $m.KeyTableOffset; $m.KeyFrameCount; $m.FrameOffsets[0]
```

Expected: `1196`, `256`, `192`, `12`, `1897684`, `57`, `56`.

## 6. Limits

- The container carries no picture data that this tool interprets. The tool reports chunks and the
  frame table; a picture comes only from FFmpeg, which is shipped with the application.
- The header fields at 0x32 and the audio block layout are not parsed. No file of this ROM carries
  audio (`audio codec 0`), so those paths are unverified and are reported as such.

## For the port

A native implementation must hand the video payload to a Mobiclip decoder and honour the keyframe
table, because a frame after a keyframe depends on earlier frames. Audio is not parsed and must stay
opaque. The app shells out to FFmpeg for playback and export, so it never decodes the stream itself.
