# Extraction verification — 2026-12-15

Status: **Real-data Verified** for the listed rows and batch through the All Files
page/store and `DqixResourceAccess` source from commit `13e6191` (those files are
unchanged from baseline `915b7ac8`). Not a full sweep of all 104,031 rows; latest-exe
GUI extraction is pending the manual checklist.

## Identity and method

- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 bytes,
  SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Inventory: canonical `universal-inventory.json`, SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` (summary
  `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`).
- Machine: JAY, Windows 11 Home 10.0.26300, i7-9750H 2.60 GHz, 15.8 GB RAM.
- Commit: `13e6191` on `a3/all-files-acceptance-2026-12-15` (base `875b9f9`).
- Driver: `tests/qa/Invoke-DqixAllFilesAcceptance.ps1`, real compiled
  `Dqix.Working.AllFilesPage` controls in an off-screen host (no visible window),
  real ROM and canonical inventory copied into the temp workspace.
- Evidence: `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json`
  and `logs/allfiles-acceptance-run1.log`.
- Method: `AllFilesPage.ExtractSingle` / `ExtractBatch` → `DqixAllFilesStore` →
  `DqixResourceSession.Extract`; each saved file was then opened again from disk
  and hashed; each single sample's source bytes were also re-read through
  `DqixResourceAccess.ReadRange` and hashed. Saved files were removed with the
  temp work folder at the end; no ROM-derived assets were committed.

## Individual extractions (11 of 11 matched)

| Case | ResourceId | Saved name / path | Layer, depth | Format | Bytes | Saved-file SHA-256 (re-read from disk) | Decode check on saved bytes |
| --- | --- | --- | --- | --- | ---: | --- | --- |
| flat SPR | `fat:35` | `data/data/ani/al_qu.spr` | rom, 0 | SPR | 494 | `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` | `DqixGraphics.ReadSprite`: frames=1, palette=16, version=3 |
| nested BMD0 | `fat:1475!34!3` | `data/data/bin/btarc.nsarc!eb0000.chr!eb0000.nsbmd` | member, 2 | BMD0 | 3,676 | `7d3a1803ee289d6f964a637e318a04eb4d21f7c7676a5ee87d91a50ea65ad28d` | BMD0 header: sections=2, size=3676, headerSize=16 |
| GPC2 container | `fat:42` | `data/data/ani/bg_cm_ec.gp2` | rom, 0 | GPC2 | 15,192 | `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d` | `DqixGpcVerifier.Read`: members=1; first member SHA `caef29efbd790df4a4bd6a4c29d494e774e8edf5c870dec57f65b93ede8fe414` equals child `fat:42!0` |
| nested PAC container | `fat:42!0` | `data/data/ani/bg_cm_ec.gp2!bg_cm_ec.pac` | member, 1 | PAC | 22,288 | `caef29efbd790df4a4bd6a4c29d494e774e8edf5c870dec57f65b93ede8fe414` | raw bytes: magic `cm_eyeco` (0x636D5F657965636F) |
| CountOffset container | `fat:7514!0` | `data/data/tmap/tdata.gp2!tdata_fr.pac` | member, 1 | CountOffset | 7,516 | `575c4d5f20f9520a349e2a9ec3b1b8d40cfa88c57f2f84e970f397680a2c0a50` | count=17, header=72 bytes, offsets 72..7516; all 17 child slices match inventory rows `fat:7514!0!0..16` (size and SHA-256) |
| CountOffset child | `fat:7514!0!0` | `data/data/tmap/tdata.gp2!tdata_fr.pac!0000.bin` | member, 2 | unknown | 38 | `c27d3eba16229ee8a275c346b094e42a2b649a0330cb489dc6d18a419c47f6af` | raw bytes: `09 00 02 3C 01 03 3D 50 ...` |
| unknown member | `fat:1475!52` | `data/data/bin/btarc.nsarc!.svn/entries` | member, 1 | unknown | 7,428 | `6d55f847517dcaa5b1e3eb6503c7ee2b5e629b8cac281457cc09c415615fb891` | raw bytes: `38 0A 0A 64 69 72 0A 31` (`.svn` leftover noted in inventory) |
| wrapper-only | `fat:4974!0` | `data/data/map/ats_B.ambl!B00M0000.bats` | member, 1 | LZ10 | 144 | `d92d284ed0e6d80b8e97081493a2e808b59ba2bc2eb803a3f47dfe6d04045582` | raw wrapper bytes: `10 30 02 00 03 09 00 00 ...`; no inner decode claimed |
| refused row | `fat:5473!0` | `data/data/map/D04M02E1.mse!D04M02E1.bmed` | member, 1 | BMED | 160 | `e0d455299a97fed0efc35c8839e49fb1490d02656f58056a1480bb2a27d0bd4f` | raw bytes: `0B 00 00 00 80 00 00 00 ...`; inventory refusal is `refused: type byte is not LZ10.`; raw extraction still works |
| unreferenced gap | `gap:0x00000200` | `unreferenced/0x00000200..0x00004000` | gap, 0 | unknown | 15,872 | `34b5967471aa480e7634bb7cbd5efc8a7b2c234306ed836cd789eb5448b1cfbf` | raw bytes start `00 00 00 00...` |
| zero-byte region | `region:arm7-overlay-table` | `region/arm7-overlay-table` | region, 0 | unknown | 0 | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (empty SHA-256) | empty file |

Every row above passed: one file written, no failure, saved length equals inventory
`Size`, saved disk SHA-256 equals inventory SHA-256, source bytes read through the
shared access helper equal inventory SHA-256, and the single-line manifest carries the
disk hash and resource id. Individual extraction times in the driver were 6.3–91.8 ms
(most 24–66 ms).

## Batch extraction (100 of 100 matched)

- Sample: 100 distinct rows of size 1..65,536 bytes from the canonical inventory
  (unique safe relative paths), including nested members, unknown, wrapper-only,
  refused, gap, duplicate-content pair `fat:7`/`fat:18`, and duplicate-filename rows.
- Result: 100 files written under `SafeRelativePath(OriginalPath)`, 0 failures,
  755,580 bytes total; `extraction-manifest.txt` has 100 lines and each line starts
  with the saved file's disk SHA-256 and names the resource id.
- Every one of the 100 saved files was re-opened from disk and hashed; all 100 equal
  the inventory SHA-256.
- Batch timing in the driver: 3,011.6 ms write; 832.3 ms for the 100-file disk hash
  re-read (PowerShell hashing wrapper).
- Duplicate-filename batch check: `fat:42!0!6` and `fat:47!0!6` (both
  `cm_win_clear_chara.bncg`) wrote 2 files to distinct paths with hashes matching
  their rows.

## Collision and destination behavior

| Check | Result |
| --- | --- |
| Single extraction into folder already holding the file | Second call refused (`already holds`/`already exists`); existing file SHA and `LastWriteTimeUtc` unchanged; folder still has one file |
| Duplicate filename rows into one folder | First row (`fat:42!0!6`, SHA `ad31f4068cf5968f4f308fc637f1a3b7e43fc533dcb3f48c95dad85ac5787101`) written; second (`fat:47!0!6`) refused; first file unchanged |
| Same row twice in one batch | 1 file written; failure `fat:35: duplicate relative path ... in this batch.`; manifest has 1 line |
| Batch target pre-exists | Pre-existing sentinel file (`AA BB CC`) kept unchanged; 2 other rows written; failure says `destination already exists for ...`; manifest has 2 lines |
| Batch folder already holds `extraction-manifest.txt` | 0 files written; refusal `Batch refused: destination already holds extraction-manifest.txt.`; sentinel content `KEEP` and only file unchanged |
| Batch over explicit limit (3 rows, limit 2) | Refused before writing: `Batch refused: 3 rows exceeds the limit of 2.`; destination not created |
| Batch above 500-row maximum (501 rows) | Refused: `exceeds the limit of 500` |
| Empty batch | Refused: `Batch refused: no rows are selected.` |
| Staging via `MaterializeRow` twice | `al_qu.spr`, then `f659d857548544c281deaa099bfaffc9_al_qu.spr`; both exist and both hash equal inventory |
| Destination inside workspace | Refused: `Export refused: ... is inside a protected location ...`; no file created in workspace |
| Destination inside application folder | Refused with protected-location message; target folder not created |
| Destination is an existing file | Refused: `The destination is a file, not a folder: ...` |
| Destination beneath a file | Refused with `Cannot create "...destination-is-a-file.txt" because a file or directory with the same name already exists.`; no output written |
| Empty destination | Refused: `A destination folder is required.` |
| Direct `DqixResourceAccess.Extract` into workspace | Refused with protected-location message; no file created |

## Failure record and limits

- No unexpected extraction failure occurred in the 11 individual samples, the
  100-row batch, the duplicate-name batch or the collision tests.
- The refused inventory row `fat:5473!0` is a decode refusal (`BMED`,
  `refused: type byte is not LZ10.`); its raw bytes remain readable and extractable,
  and the saved file matched its inventory hash. This is not an extraction failure.
- Unknown, wrapper-only and gap rows extract as raw bytes; no decoded-asset claim is
  made for them beyond the checks listed above.
- The tests cover the listed samples only; the 309 refused and 8,574 unknown rows
  are not all individually extracted. No synthetic fixture is used in these claims.
