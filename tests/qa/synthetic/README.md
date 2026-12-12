# Synthetic acceptance dataset (QA-05)

This folder holds a small set of invented files. None of them is Dragon Quest IX content: the
model is one quad, the texture is one flat colour, the clip holds still frames, the package carries
those same files, and the text is two words. Total size: 2,868 bytes.

The files go through the real readers, the real glTF writer and the real OBJ and text exports. They
make a decode or export fault appear in seconds, with no ROM and no prepared workspace, so the
same checks keep working on a machine that has no game data. They supplement real-ROM acceptance
and never replace it.

## One-line reproduction

```
powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests\qa\Run-DqixSyntheticAcceptance.ps1 -Exe <build>\DQIXAssetExplorer.exe
```

Drop `-STA` and pass `-SkipManaged` if PowerShell cannot load the app sources; the executable checks
still run.

## The files

| File | Bytes | What it is |
|------|-------|------------|
| `unit.nsbmd` | 480 | BMD0 with one node, one quad shape (4 vertices, 2 triangles), one material that names `unit`, and a render script that binds material 0, node 0 and shape 0 |
| `unit.nsbtx` | 708 | BTX0 with one 8x8 4bpp image named `unit`; palette index 1 is 15-bit grey, index 0 stays transparent |
| `unit.nsbca` | 136 | BCA0 bone clip, 4 frames, one track on bone 0 with constant translation and scale |
| `strings.bin` | 44 | Text table with the words `Hello` and `World` |
| `pack.narc` | 1,500 | NARC holding the four files above under their own names |
| `MANIFEST.json` | — | SHA-256 and size of each file above |

`unit.nsbtx` sits beside `unit.nsbmd` with the same stem, which is the naming rule the app uses to
bind a model to its texture bank.

## What the runner checks

1. Every file still matches `MANIFEST.json`, and the manifest says it holds no game data.
2. The model decodes to one node, one shape, four vertices and six triangle indices.
3. The sibling bank binds the texture the material names.
4. The clip decodes with 4 frames and one track.
5. OBJ export writes 4 vertices, 2 faces, a material library and a skeleton file.
6. Text export writes the two words as text, JSON and CSV.
7. glTF export through the executable writes a glTF, a buffer and one PNG; the glTF parses, holds
   one mesh of two triangles, one texture, one material and one animation, and starts with `{`.
8. The PNG decodes to the palette colour, and the texel that names index 0 is transparent.
9. The package lists four named members, and member 0 extracts byte for byte.
10. A damaged copy is refused and writes no destination; a used folder is refused.

## Rows it can and cannot support

| Matrix row | Synthetic support | Limit |
|------------|-------------------|-------|
| QA-21 corrupt input | yes: a damaged model is refused and writes nothing | the fault is injected by this dataset, not a real damaged asset |
| QA-23 read-only and used destination | yes: both refusals run against `unit.nsbmd` | no ROM, workspace or real export is involved |
| QA-30 glTF export | yes: structure, counts, texture and animation | cannot prove that Blender imports it |
| QA-31 PNG export | yes: the exporter's PNG decodes with a real pixel value | one 8x8 image is not a texture family |
| QA-33 JSON text | yes: glTF JSON parses and has no BOM | not the checkpoint JSON, the CSV tables or the real text |
| QA-11 previews | no | the GUI sections need a prepared workspace |
| QA-32 WAV and MP4 | no | needs a real sequence bank and the Mobiclip decoder |
| QA-03, QA-10, QA-12 fresh-user flow | no | needs the artifact and a real ROM |
| QA-40 visual acceptance | no | needs a real window and a display |

## Rebuild and verify

```
powershell -NoProfile -File tests\qa\New-DqixSyntheticDataset.ps1 -Verify
powershell -NoProfile -File tests\qa\New-DqixSyntheticDataset.ps1 -Force
```

`-Verify` rebuilds the bytes in memory and compares them with the committed files, so a change to
the generator cannot drift from the dataset. `-Force` writes the files again and rewrites
`MANIFEST.json`.

## Why the bytes look the way they do

Each file follows the layout the readers document, not an idealised one: the BMD0 dictionary,
node, shape, GXFIFO command stream, material list and pairing dictionary sit at the offsets retail
models use; the BTX0 header carries the four offsets the reader takes, and each dictionary record
points at its own data; the BCA0 clip uses the flags word `0x3938` that means "all six values
present and constant". A fixture that only filled the fields a test reads would prove nothing
about the reader, so every check above goes through the same code the window and the exporters use.
