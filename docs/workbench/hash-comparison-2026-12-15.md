# Hash comparison results — 2026-12-15

Status: **Real-data Verified** for the listed extractions. Scope and identity are the
same as [extraction-verification-2026-12-15.md](extraction-verification-2026-12-15.md).

- ROM SHA-256: `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
- Canonical inventory SHA-256:
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.
- Commit: `13e6191` (All Files page/store/access/export sources unchanged from
  `915b7ac8`). Machine: JAY, Windows 11 Home 10.0.26300, i7-9750H 2.60 GHz,
  15.8 GB RAM.
- Method: for every individual sample the driver (1) read the inventory SHA-256,
  (2) re-read the source bytes through `DqixResourceAccess.ReadRange` and hashed
  them, (3) exported through `AllFilesPage.ExtractSingle`, then (4) **re-opened the
  saved file from disk with a fresh SHA-256 stream and hashed it**. The disk hash
  was not taken from bytes before writing, nor from the returned manifest line.
  For the batch, every one of the 100 saved files was re-opened and hashed; the
  manifest line's hash and resource id were also checked, and the batch hash
  verification was separately run by the fixed-name probe over 101 files.
- Evidence: `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json`
  (`HashComparisons`, 11 entries) and `logs/allfiles-acceptance-run1.log` (`HASH|...`
  lines); probe log `logs/probe-built.out` (`POINT|all files hash verified files|101`,
  `PERF|load.all_files_hash_verify|67`).

## Individual source-to-export comparison (11 of 11 exact matches)

| ResourceId | Bytes | Inventory SHA-256 | Source bytes re-read SHA-256 | Saved file re-read from disk SHA-256 | Match |
| --- | ---: | --- | --- | --- | --- |
| `fat:35` | 494 | `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` | `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` | `3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4` | yes |
| `fat:1475!34!3` | 3,676 | `7d3a1803ee289d6f964a637e318a04eb4d21f7c7676a5ee87d91a50ea65ad28d` | same | same | yes |
| `fat:42` | 15,192 | `e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d` | same | same | yes |
| `fat:42!0` | 22,288 | `caef29efbd790df4a4bd6a4c29d494e774e8edf5c870dec57f65b93ede8fe414` | same | same | yes |
| `fat:7514!0` | 7,516 | `575c4d5f20f9520a349e2a9ec3b1b8d40cfa88c57f2f84e970f397680a2c0a50` | same | same | yes |
| `fat:7514!0!0` | 38 | `c27d3eba16229ee8a275c346b094e42a2b649a0330cb489dc6d18a419c47f6af` | same | same | yes |
| `fat:1475!52` | 7,428 | `6d55f847517dcaa5b1e3eb6503c7ee2b5e629b8cac281457cc09c415615fb891` | same | same | yes |
| `fat:4974!0` | 144 | `d92d284ed0e6d80b8e97081493a2e808b59ba2bc2eb803a3f47dfe6d04045582` | same | same | yes |
| `fat:5473!0` | 160 | `e0d455299a97fed0efc35c8839e49fb1490d02656f58056a1480bb2a27d0bd4f` | same | same | yes |
| `gap:0x00000200` | 15,872 | `34b5967471aa480e7634bb7cbd5efc8a7b2c234306ed836cd789eb5448b1cfbf` | same | same | yes |
| `region:arm7-overlay-table` | 0 | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` | same | same | yes |

The CountOffset container's saved bytes were additionally validated by parsing
its 17 offsets and computing each child slice SHA-256 from the saved file; all 17
equal the corresponding inventory child rows (`fat:7514!0!0..16`).

## Batch and probe results

- Driver batch: 100 of 100 saved files re-opened from disk; all equal the inventory
  SHA-256; 100 manifest lines, each carrying the saved-file hash and resource id.
  The duplicate-content pair `fat:7` / `fat:18` was among them and both extracted
  files matched the shared content hash; duplicate-filename rows
  `fat:42!0!6` / `fat:47!0!6` wrote separate paths with their own matching hashes.
- Probe (`load.all_files_hash_verify`, fixed metric): re-read and hashed 101 saved
  files (1 single + 100 batch) in 67 ms in the standalone run and 82 ms in the
  `Test-DqixPerformance.ps1` repeat; all matched.
- No destructive/refused case produced a file; those cases are in
  [extraction-verification-2026-12-15.md](extraction-verification-2026-12-15.md)
  and [failed-resources-2026-12-15.md](failed-resources-2026-12-15.md).
- The hash checks above use the All Files page/store/access code from `13e6191`
  (unchanged from `915b7ac8`). The latest exe was verified separately for loading
  the canonical inventory; latest-exe GUI extraction/hash confirmation is in the
  manual checklist.
