# Synthetic workspace generator

`New-DqixSyntheticWorkspace.ps1` builds a complete, deterministic prepared-workspace fixture for
independent acceptance and test infrastructure. Every byte is original synthetic content made by
this script: no game data, no ROM and no derived assets are used or produced. It is separate from
real-ROM acceptance and is clearly labelled synthetic in its files.

## How to run

Windows PowerShell 5.1:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1 -OutputPath J:/dqix-synthetic-workspace/run1 -Seed 20270102
```

PowerShell 7 (Linux):

```bash
pwsh -NoProfile -File tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1 -OutputPath /tmp/dqix-synthetic-workspace/run1 -Seed 20270102
```

Parameters:

- `-OutputPath` (required): workspace folder. It is refused when it is not empty unless `-Force` is given.
- `-Seed` (default `20270102`): one integer seed. The same seed produces the same bytes byte for byte on Windows and Linux.
- `-Force`: replace an existing output folder.

To prove determinism, run twice into two fresh folders and compare the tree:

```bash
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1 -OutputPath J:/dqix-synthetic-workspace/run1 -Seed 20270102
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/synthetic-workspace/New-DqixSyntheticWorkspace.ps1 -OutputPath J:/dqix-synthetic-workspace/run2 -Seed 20270102
```

## The seed

The seed drives one small deterministic xorshift generator. It chooses monster stats,
resistances, drop item IDs, palette colours, 4bpp texel patterns, BCA0 clip frame counts and the
synthetic descriptor hashes. Nothing depends on time, locale, machine names or path separators.
Generated text files are UTF-8 without BOM with LF line endings; paths inside generated files use
forward slashes only. PNGs use stored (uncompressed) zlib blocks so they are byte-identical across
.NET runtimes.

## Layout produced

```
<workspace>/
  checkpoint/viewer-checkpoint.json          normal startup checkpoint (relative paths, manifest pins, counts)
  synthetic-expected.json                    generator's own computed expectations for tests
  TEXTURE_LIBRARY/
    assets.csv                               canonical texture assets (8 rows)
    occurrences.csv                          per-source occurrences (9 rows)
    textures/Monsters/*.png                  synthetic previews of monster textures
    textures/Items_Equipment/*.png           synthetic previews of equipment and item icons
    thumbnails/*.png                         synthetic thumbnails (same 8x8 images)
  TEXTURE_EXPORT/files.csv                   export inventory of every generated binary and PNG
  UNIVERSAL_INVENTORY/
    universal-inventory.json                 All Files inventory for every generated workspace file (synthetic ROM source)
  SEMANTIC_INDEX/
    semantic-index.json                      synthetic monsters, equipment, items, stats and relationships
    semantic-index.manifest.json             manifest with output hash/bytes and matching synthetic RomSHA256
  SYNTHETIC_RECORDS/
    monsters.csv                             generated monster record table (source of the stats)
    equipment.csv                            generated equipment record table
    items.csv                                generated item record table
  UNPACKED/
    models/synth_{blob,sentinel,ember,gale}.nsbmd      synthetic BMD0 quad geometry
    models/synth_{blob,sentinel,ember,gale}_tex.nsbtx synthetic BTX0 indexed texture banks
    models/synth_{blob,sentinel,ember,gale}.nsbca     synthetic BCA0 one-bone skeletal clips
    icons/*.nsbtx                            synthetic BTX0 icon texture banks
    unsupported/synth_cipher.bin             present file with unsupported signature SYNX
```

`TEXTURE_EXPORT/files.csv` and `SYNTHETIC_RECORDS/*` are the exportable test assets. Every
generated file except `synthetic-expected.json` is listed in that file's `Expectations.Files` array
with its exact byte length and SHA-256.

The checkpoint names `ManifestDirectory = TEXTURE_LIBRARY` and `DataWorkspace = .` and pins
`assets.csv` and `occurrences.csv` by SHA-256. The semantic index manifest carries a matching
`RomSHA256` (a hash of a synthetic marker string, not a real ROM hash), `Status = complete`, and
the exact output size and SHA-256. `preparation-identity.json` is deliberately absent, so the build
is accepted as an unrecorded fixture by `BuildActivation`; no preparation receipts or database are
claimed.

## Synthetic cases covered

| Case | What it is for |
| --- | --- |
| `monster-records` | Six original monsters `monster:0001` to `monster:0006` with names (`Kind = in-game`, plus `Synthetic = true` provenance) and all 18 `MonsterData.Fields` keys, each with state, value, unit and provenance. Legacy `Metadata` HP, MP, Attack, Defense, Agility, Experience and Gold mirror the same field values. |
| `model-geometry` | Four synthetic BMD0 quad models, one each for `synth_blob`, `synth_sentinel`, `synth_ember`, `synth_gale`. |
| `indexed-textures-palettes` | Eight synthetic 8x8 4bpp indexed BTX0 banks with generated 16-entry palettes and matching PNG previews (one occurrence each except `synth_item_crystal_*`, which has two occurrences from two sources). |
| `animation` | Four synthetic BCA0 one-bone clips (`idle`) with seed-derived frame counts, parented to their models in the export inventory so the model index attaches them. Semantic roles and relationship types use `animation`, `drop`, `icon` and `equipment`. |
| `statistics-and-verified-relationships` | Statistics are computed from the generated records; verified resource and relationship counts, stat sums and per-monster values are written to `synthetic-expected.json`. Drop relationships point to generated item entities. |
| `equipment-and-items` | Two equipment entities (`equipment:0001`, `equipment:0002`) and two item entities (`item:0001`, `item:0002`) with icon banks, verified icon links and verified equipment-to-item links. |
| `missing-resource` | `monster:0005` references `UNPACKED/models/synth_absent.nsbmd`, which is intentionally absent; its model resource and relationship are marked `missing` and listed in `UnresolvedRelationships`. |
| `unsupported-resource` | `monster:0006` references `UNPACKED/unsupported/synth_cipher.bin`, a present file with unsupported signature `SYNX`; its model resource and relationship are marked `unsupported` and listed in `UnresolvedRelationships`. |
| `exportable-assets` | `TEXTURE_EXPORT/files.csv` lists all generated binaries and PNGs with size and SHA-256; `SYNTHETIC_RECORDS/*.csv` hold the generated record tables and are referenced by `gameplay-record` resources; `UNIVERSAL_INVENTORY/universal-inventory.json` lists every generated workspace file with valid source, parent, size and SHA-256 fields for the All Files page. |

## Testing against the generator's numbers

`synthetic-expected.json` is the only source of expected values for tests. It records:

- checkpoint counts (`CanonicalAssets = 8`, `Occurrences = 9`) and manifest directory,
- entity counts (`Total = 10`, `Monsters = 6`, `Equipment = 2`, `Items = 2`),
- verified/missing/unsupported resource and relationship counts,
- per-monster statistics and their sums,
- each entity's name, links and icon asset ID,
- each canonical texture's ID, pixel hash, path and occurrence count,
- every generated file's relative path, byte count and SHA-256.

Tests must compare the app's loaded/displayed values against this file. Do not copy expected values
out of the app.
