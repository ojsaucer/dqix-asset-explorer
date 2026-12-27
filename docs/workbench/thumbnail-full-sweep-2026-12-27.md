# Model thumbnail full sweep on a clean cache (8,804 rows), 2026-12-27

Agent 4 (QA). This report measures only; it changes no product code.

**Release code measured:** `8a40524` ("Support tools and verified empty placeholders in the app").
The worktree branch `work/agent4-review-qa-2026-12-26` is at `e54e37e`; its product tree equals `8a40524`. Commit `e54e37e` adds only the earlier report `docs/workbench/thumbnail-unavailable-with-valid-preview-2026-12-27.md`.
`gitlab-dqix/release/v1.0-integration` now points to `55ab02c`, 12 commits ahead of `8a40524`. `git diff --name-only 8a40524 55ab02c` lists only `ci/`, `docs/workbench/`, and `tests/coverage/` files: no `src/`, no product `.cs`, and no application `.ps1` changed. The measured product code is the same on `8a40524` and on the current release head `55ab02c`.

All counts and times below are **totals for all 8,804 model inventory rows**. No result comes from a sample. A short 80-row pilot was used only to validate the harness and is excluded from every count and time.

## 1. Result

### 1.1 Clean-cache cold pass (all 8,804 rows, thumbnail at 102x94)

| Outcome | Rows | Share |
|---|---:|---:|
| Draws visible pixels | 8,392 | 95.32% |
| Fails: Empty geometry | 155 | 1.76% |
| Fails: other reason | 256 | 2.91% |
| Bitmap drawn with zero visible pixels (blank) | 1 | 0.01% |
| **Total** | **8,804** | **100.00%** |

"Visible pixels" means at least one pixel differs from the thumbnail background (RGB 28, 32, 42). "Blank" means the call returned a bitmap with zero non-background pixels. "Null" means the call returned no bitmap.

The 256 "other reason" failures break down by the final captured exception message:

| Final error message | Rows | Area(s) | Result after one retry |
|---|---:|---|---|
| `IOException: Access to the path '<worker cache>\pending-<guid>' is denied.` | 236 | map 137, pack_lv5 61, effect 34, chara_sub 4 | draws visible pixels |
| `InvalidDataException: Converter timeout (20 seconds).` | 1 | effect 1 | draws visible pixels |
| `InvalidDataException: Self-intersecting concave quad is unsupported.` | 12 | map 8, effect 4 | still fails |
| `InvalidDataException: Converter produced no output directory.` | 4 | pack_lv5 4 | still fails |
| `InvalidDataException: Invalid finite COLLADA number.` | 3 | effect 3 | still fails |
| **Total** | **256** | | |

The one blank row is row 2375, area `map`, model `B01M63L5` (`data\map\B01M63.amdj > B01M63L5.nsbmd > decoded.nsbmd`). The thumbnail call returned a bitmap with zero visible pixels in 1,165 ms. Its preview also drew zero pixels.

### 1.2 Warm pass (same caches, all 8,804 rows)

| Outcome | Cold rows | Warm rows | Difference |
|---|---:|---:|---:|
| Visible pixels | 8,392 | 8,392 | 0 rows; pixel counts equal on every row |
| Null (no bitmap) | 411 | 411 | 0 rows |
| Blank bitmap | 1 | 1 | 0 rows |
| Exception thrown | 0 | 0 | 0 rows |

- Cold vs warm state differences: **0 rows**.
- Visible rows whose non-background pixel count changed between cold and warm: **0 of 8,392**.
- All 411 warm nulls were sentinel hits: the failure sentinel matched the fingerprint, no render ran, no error text was captured, and the call took 1 to 25 ms (median 17 ms).
- The 411 null rows are the same 155 Empty geometry rows plus the 256 "other" rows. The warm pass therefore returns the cold failure result and cannot show the transient failures as a difference.

### 1.3 Preview path and single retry (only the 412 non-visible rows)

The preview path ran only for the 412 rows that did not draw a visible thumbnail in the two passes. It did not run for the 8,392 visible rows.

For each of the 412 rows, the harness deleted that row's `.unavailable` sentinel in its worker cache, called the real thumbnail core once more (102x94), and then ran the preview path (load with animations plus a 256x192 raster with the viewer's blank and rest-pose fallbacks).

| Retried thumbnail result | Preview draws pixels | Preview fails Empty geometry | Preview fails other | Preview blank | Total |
|---|---:|---:|---:|---:|---:|
| Draws visible pixels | 237 | 0 | 0 | 0 | 237 |
| Fails Empty geometry | 0 | 155 | 0 | 0 | 155 |
| Fails other reason | 0 | 0 | 19 | 0 | 19 |
| Blank bitmap | 0 | 0 | 0 | 1 | 1 |
| **Total** | **237** | **155** | **19** | **1** | **412** |

- Rows where the thumbnail fails but the preview draws pixels: **237** (2.69% of all 8,804 rows; 57.5% of the 412 failed rows). These are the 236 pending-access-denied rows plus the one converter-timeout row.
- After one sentinel-delete retry, rows that **still fail** the thumbnail: **175** (155 Empty geometry, 19 other reason, 1 blank). None of those 175 rows draws pixels in the preview.
- **Rows that still fail the thumbnail while the preview draws pixels: 0.**
- The 19 rows that still fail with a non-Empty-geometry error are 12 self-intersecting concave quad rows, 4 "Converter produced no output directory" rows, and 3 invalid COLLADA number rows. The same error appears on the preview path for each of them.

### 1.4 Direct answers to the five requested items

1. **Clean cache first:** yes. The cache roots `VIEWER_USER_DATA\agent4-full`, `agent4-full-preview`, and `agent4-full-index` were deleted before the cold pass; the script confirmed the cold cache root did not exist at 03:50:26, before the first cold row.
2. **All 8,804 rows, one cold pass:** 8,392 draw visible pixels; 155 fail with Empty geometry; 256 fail for another reason; 1 returns a blank bitmap. The thumbnail fails but the preview draws pixels for 237 rows in that pass. Preview ran only for the 412 failed rows.
3. **Warm repeat:** 8,392 visible, 411 null (all sentinel hits), 1 blank. Cold and warm differ in 0 rows.
4. **Table of every row that still fails with a visible preview:** none (0 rows). Because the clean pass itself had 237 thumbnail failures with a visible preview, Appendix A lists all 237 by area and model name. Appendix B lists all 175 rows that still fail after one retry.
5. **Wall and per-row times:** section 3. All counts and times are totals, not samples.

## 2. Method

- **Workspace:** read-only ROM was not used by this sweep; the prepared workspace copy at `C:\Users\johnn\AppData\Local\Temp\a4-large-2680534-f6b7\b-251d452f2153` was used. No window was opened and no exe was built.
- **Inventory:** `DqixModelIndexCache.Open(..., fromCache=False)` returned the 8,804-row model index on each run (index build 178.7 s before part 1; 66.7 s on resume).
- **Workers and caches:** 8 worker threads. Row `idx` belongs to worker `idx % 8`. Each worker has its own `DqixModelBrowser` and its own cache root `VIEWER_USER_DATA\agent4-full\w{k}`, and calls the real private `RenderModelThumbnailCore(context, 102, 94, 0, false, token)` by reflection. One thread calls each cache root, so workers do not share a cache.
- **Measurement:** the returned `Bitmap` is counted for pixels that differ from the background. A null return, blank bitmap, or thrown exception is recorded per row. First-chance exceptions on the calling thread are captured; the final exception message gives the failure reason. All 155 Empty geometry rows end with `InvalidDataException: Empty geometry: the converter exported no mesh...`; the 256 other null rows end with the messages listed in section 1.1.
- **Warm pass:** the same 8 browsers and cache roots re-run all 8,804 rows in the same order.
- **Retry and preview:** for the union of rows not visible in cold or warm (412 rows), the harness deletes that row's `thumbnails-v1\<key>.unavailable` sentinel in its worker cache, calls the real thumbnail core once (102x94), then runs the preview: `DqixModelResources.Load(context, false, token, null)` plus a 256x192 raster (nearest sampling, same two-sided and alpha rules, background, ignore-alpha-when-blank fallback, and first-clip rest-pose fallback when still blank). Preview uses separate clean cache roots `agent4-full-preview\w{k}`.
- **Cold pass interruption:** the cold pass ran in two parts because the terminal session dropped and a process stop ended the first process at 7,670 rows. Part 1 ran from 03:50:57 to 04:29:20 (7,670 rows). Before part 2, the harness checked the 1,134 missing rows and deleted any existing thumbnail PNG or sentinel for them (0 were found). Part 2 ran only those 1,134 rows on the same worker cache roots, from 04:37:08 to 04:41:04. Every row was rendered once in the cold pass. Rows never rendered twice. An earlier abandoned attempt produced no saved rows and is not counted.
- **Artifacts (temp, not committed):** `C:\Users\johnn\AppData\Local\Temp\a4-thumb-dd89b9c\full\cold_w0..7.tsv`, `warm_w0..7.tsv`, `retry\retry_w0..7.tsv`, `merged.tsv`, `failed.txt`, `missing_idx.txt`, plus `full2.log` and `resume.log`.

## 3. Timing (totals)

"Per-row call" is the wall time of one row's `RenderModelThumbnailCore` call on its worker thread. "Sum" adds that call time over all rows in the pass (across the 8 workers). "Wall ms/row" is pass wall time divided by rows.

| Pass | Rows | Wall time | Wall ms/row | Sum of per-row call ms | Mean per-row call ms | p50 ms | p90 ms | p95 ms | p99 ms | Max ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Cold clean cache | 8,804 | 2,539.8 s active (2,303 s part 1 + 236.8 s part 2) | 288.5 | 19,799,211 | 2,248.9 | 1,447 | 4,916 | 6,863 | 11,512 | 54,402 |
| Warm cache | 8,804 | 30.923 s | 3.512 | 209,516 | 23.8 | 25 | 32 | 35 | 45 | 122 |
| Retry: one thumbnail call after sentinel delete | 412 | inside 132.349 s retry wall (321.2 ms/row for retry + preview) | - | 634,722 | 1,540.6 | 1,264 | - | 3,767 | - | 16,645 |
| Preview: load + 256x192 raster (only for the 412 failed rows) | 412 | inside 132.349 s retry wall | - | 293,682 | 712.8 | 598.6 | - | 1,512.8 | - | 8,408.7 |

Notes:
- Cold part 1 covered 7,670 rows (mean call 2,398.4 ms, 300.3 ms wall per row). Cold part 2 covered 1,134 rows (mean call 1,237.7 ms, 208.8 ms wall per row).
- Active cold wall is part 1 plus part 2. The interruption gap was 468 s; the total clock span from clean cold start to cold end was 3,007.8 s (50 min 8 s). Index builds (178.7 s before part 1 and 66.7 s during the gap) are reported here and are not part of the pass wall times.
- Warm wall includes reading 8,392 cached PNG thumbnails and checking source and native file hashes, and 411 sentinel reads plus the one blank cache hit.
- The retry wall of 132.349 s covers both the retried thumbnail call and the preview path for the 412 rows; their call times are listed in separate rows above.

## 4. Cold run vs warm run

The warm pass showed no state difference from the cold pass: 0 rows changed outcome and 0 visible rows changed pixel count.

Why: each worker has its own cache root and one thread. The shared-cache prune race described in the earlier report (`2a9634d`) cannot occur inside this setup. The warm pass proves the sentinel behavior instead: all 411 cold null rows returned null again from their `.unavailable` sentinel in 1 to 25 ms.

The clean pass did show a separate transient failure mode:
- 237 of the 412 failed rows (2.69% of all 8,804 rows) failed the first clean render with no bitmap, then drew visible pixels when retried once after deleting the sentinel, and also drew pixels in the preview.
- For 236 of those 237 rows the final error was `IOException: Access to the path '<worker cache>\pending-<guid>' is denied.`; for 1 row it was `InvalidDataException: Converter timeout (20 seconds).`
- Those 237 failures were saved as sticky sentinels. A warm pass without clearing the sentinel reports them as null with no visible error.
- This sweep did not isolate the root cause. It rules out only a shared-cache conflict between workers, since the 8 workers used private cache roots. The earlier prune-race repro used one shared cache. Both the 237 first-attempt failures and the 155 Empty geometry failures remain for Agent 1 to triage.

## 5. By area (totals, all 8,804 rows)

| Area | Rows | Cold visible | Cold failed | Fail then pass one retry | Still fail after retry | Still fail: Empty geometry | Still fail: other (incl. blank) |
|---|---:|---:|---:|---:|---:|---:|---:|
| bin | 36 | 36 | 0 | 0 | 0 | 0 | 0 |
| chara | 41 | 4 | 37 | 0 | 37 | 37 | 0 |
| chara_sub | 387 | 382 | 5 | 4 | 1 | 1 | 0 |
| effect | 1,425 | 1,327 | 98 | 35 | 63 | 56 | 7 |
| enemy | 11 | 6 | 5 | 0 | 5 | 5 | 0 |
| event_lv5 | 33 | 1 | 32 | 0 | 32 | 32 | 0 |
| map | 4,351 | 4,184 | 167 | 137 | 30 | 21 | 9 |
| pack_lv5 | 2,520 | 2,452 | 68 | 61 | 7 | 3 | 4 |
| **Total** | **8,804** | **8,392** | **412** | **237** | **175** | **155** | **20** |

Area is the first folder name under `data\` in the row source. For the map area, the 9 "other" final failures are 8 self-intersecting concave quad rows plus the one blank row `B01M63L5`. For pack_lv5, the 4 "other" final failures are the converter-no-output rows `z038a`, `z038a_f`, `z038c`, `z038c_f`. For effect, the 7 "other" final failures are 4 self-intersecting rows plus 3 invalid COLLADA rows.

## 6. Table: rows that still fail with a visible preview

After the single sentinel-delete retry, there are **0 rows** where the thumbnail still fails and the preview draws pixels.

For the clean-cache pass itself there are **237 rows** where the thumbnail failed and the preview drew pixels. All 237 are listed in Appendix A by area and model name; every one of them succeeded on the one retry. Appendix B lists all 175 rows that still fail after the retry (preview fails or is blank on every one).

## 7. Limits

- The harness calls the product's real thumbnail core and the real model resource load plus raster code, but it is not the GUI. No window opened, and no interactive UI behavior was tested.
- Preview ran only for the 412 rows that failed the thumbnail in cold or warm, as asked. The other 8,392 rows were not sent through the preview path.
- The cold pass needed two parts after a tooling interruption (section 2). No cache existed before the cold pass; no row was rendered twice in it.
- Failure reasons come from the final captured first-chance exception text on each calling thread. The earlier Trace.TraceError text is not captured; the exception text is used instead.
- No ROM-derived asset is included in this report. The ROM was left untouched and is not part of this sweep's inputs beyond the existing prepared workspace copy.

## Appendix A: 237 rows where the clean-cache thumbnail failed and the preview drew pixels

All 237 returned null on the clean-cache cold call, returned null from the saved sentinel on the warm pass, then drew visible pixels on one retry after sentinel deletion, and drew visible pixels in the preview at 256x192.

| Row | Area | Model name | Source leaf | Clean-pass thumbnail | Preview |
|---:|---|---|---|---|---|
| 118 | chara_sub | s016 | data\chara_sub\s016.chr > s016.nsbmd | null (1557 ms) | visible (4111 px) |
| 120 | chara_sub | s016f02 | data\chara_sub\s016f02.chr > s016f02.nsbmd | null (1300 ms) | visible (8575 px) |
| 279 | chara_sub | s105l | data\chara_sub\s105l4.chr > s105l.nsbmd | null (2292 ms) | visible (3705 px) |
| 373 | chara_sub | s182 | data\chara_sub\s182.chr > s182.nsbmd | null (9727 ms) | visible (1705 px) |
| 734 | effect | eb0111 | data\effect\eb0111.chr > eb0111.nsbmd | null (3541 ms) | visible (3795 px) |
| 852 | effect | et0000 | data\effect\et0000.chr > et0000.nsbmd | null (7721 ms) | visible (3992 px) |
| 863 | effect | et0110 | data\effect\et0110.chr > et0110.nsbmd | null (4800 ms) | visible (5000 px) |
| 877 | effect | et0320 | data\effect\et0320.chr > et0320.nsbmd | null (1899 ms) | visible (5832 px) |
| 901 | effect | et0601 | data\effect\et0601.chr > et0601.nsbmd | null (1685 ms) | visible (2989 px) |
| 988 | effect | et2310 | data\effect\et2310.chr > et2310.nsbmd | null (2517 ms) | visible (7979 px) |
| 989 | effect | et2320 | data\effect\et2320.chr > et2320.nsbmd | null (2504 ms) | visible (8111 px) |
| 1020 | effect | et2740 | data\effect\et2740.chr > et2740.nsbmd | null (3072 ms) | visible (6233 px) |
| 1021 | effect | et2741 | data\effect\et2741.chr > et2741.nsbmd | null (1814 ms) | visible (656 px) |
| 1024 | effect | et2820 | data\effect\et2820.chr > et2820.nsbmd | null (3673 ms) | visible (4971 px) |
| 1151 | effect | ev055200000 | data\effect\ev055200000.chr > ev055200000.nsbmd | null (1711 ms) | visible (7784 px) |
| 1196 | effect | ev095100000 | data\effect\ev095100000.chr > ev095100000.nsbmd | null (2544 ms) | visible (1139 px) |
| 1234 | effect | ev142200100 | data\effect\ev142200100.chr > ev142200100.nsbmd | null (1794 ms) | visible (10700 px) |
| 1256 | effect | ev151200200 | data\effect\ev151200200.chr > ev151200200.nsbmd | null (3260 ms) | visible (5099 px) |
| 1271 | effect | ev155100000 | data\effect\ev155100000.chr > ev155100000.nsbmd | null (1295 ms) | visible (4869 px) |
| 1326 | effect | ev175300000 | data\effect\ev175300000.chr > ev175300000.nsbmd | null (7086 ms) | visible (9759 px) |
| 1385 | effect | ev209140000 | data\effect\ev209140000.chr > ev209140000.nsbmd | null (1433 ms) | visible (50 px) |
| 1387 | effect | ev209730000 | data\effect\ev209730000.chr > ev209730000.nsbmd | null (3943 ms) | visible (1595 px) |
| 1442 | effect | ev999993200 | data\effect\ev99_liner.gp1 > decompressed.gpc1 > ev999993200.chr > ev999993200.nsbmd | null (1843 ms) | visible (2558 px) |
| 1481 | effect | ex2200_de | data\effect\ex2200_de.chr > ex2200_de.nsbmd | null (2399 ms) | visible (7468 px) |
| 1482 | effect | ex2200_en | data\effect\ex2200_en.chr > ex2200_en.nsbmd | null (2849 ms) | visible (7468 px) |
| 1488 | effect | ex2201_en | data\effect\ex2201_en.chr > ex2201_en.nsbmd | null (2135 ms) | visible (4900 px) |
| 1536 | effect | z009020 | data\effect\z009020.chr > z009020.nsbmd | null (1747 ms) | visible (9649 px) |
| 1545 | effect | z011100 | data\effect\z011100.chr > z011100.nsbmd | null (2857 ms) | visible (2405 px) |
| 1614 | effect | z033000 | data\effect\z033000.chr > z033000.nsbmd | null (1376 ms) | visible (3030 px) |
| 1641 | effect | z040000 | data\effect\z040000.chr > z040000.nsbmd | null (1295 ms) | visible (4134 px) |
| 1684 | effect | z050000 | data\effect\z050000.chr > z050000.nsbmd | null (1645 ms) | visible (3810 px) |
| 1713 | effect | z054010 | data\effect\z054010.chr > z054010.nsbmd | null (1090 ms) | visible (7872 px) |
| 1766 | effect | z065011 | data\effect\z065011.chr > z065011.nsbmd | null (1614 ms) | visible (4622 px) |
| 1810 | effect | z071120 | data\effect\z071120.chr > z071120.nsbmd | null (1922 ms) | visible (12429 px) |
| 1814 | effect | z072120 | data\effect\z072120.chr > z072120.nsbmd | null (1744 ms) | visible (6910 px) |
| 1838 | effect | z076030 | data\effect\z076030.chr > z076030.nsbmd | null (1778 ms) | visible (32 px) |
| 1842 | effect | z076120 | data\effect\z076120.chr > z076120.nsbmd | null (1489 ms) | visible (10910 px) |
| 1854 | effect | z079210 | data\effect\z079210.chr > z079210.nsbmd | null (1889 ms) | visible (4057 px) |
| 1866 | effect | z081020 | data\effect\z081020.chr > z081020.nsbmd | null (1857 ms) | visible (12427 px) |
| 2069 | map | B01M24L1 | data\map\B01M24.amdj > B01M24L1.nsbmd > decoded.nsbmd | null (1808 ms) | visible (403 px) |
| 2108 | map | B01M28L2 | data\map\B01M28.amdj > B01M28L2.nsbmd > decoded.nsbmd | null (1803 ms) | visible (1640 px) |
| 2159 | map | B01M34L2 | data\map\B01M34.amdj > B01M34L2.nsbmd > decoded.nsbmd | null (1281 ms) | visible (2906 px) |
| 2180 | map | B01M36N1 | data\map\B01M36.amdj > B01M36N1.nsbmd > decoded.nsbmd | null (1288 ms) | visible (1098 px) |
| 2204 | map | B01M41E2 | data\map\B01M41.amdj > B01M41E2.nsbmd > decoded.nsbmd | null (1249 ms) | visible (1949 px) |
| 2215 | map | B01M42M1 | data\map\B01M42.amdj > B01M42M1.nsbmd > decoded.nsbmd | null (1335 ms) | visible (2807 px) |
| 2234 | map | B01M44L2 | data\map\B01M44.amdj > B01M44L2.nsbmd > decoded.nsbmd | null (935 ms) | visible (1030 px) |
| 2241 | map | B01M45E1 | data\map\B01M45.amdj > B01M45E1.nsbmd > decoded.nsbmd | null (1494 ms) | visible (518 px) |
| 2244 | map | B01M45L2 | data\map\B01M45.amdj > B01M45L2.nsbmd > decoded.nsbmd | null (1472 ms) | visible (432 px) |
| 2344 | map | B01M59L2 | data\map\B01M59.amdj > B01M59L2.nsbmd > decoded.nsbmd | null (1244 ms) | visible (590 px) |
| 2358 | map | B01M61L2 | data\map\B01M61.amdj > B01M61L2.nsbmd > decoded.nsbmd | null (1271 ms) | visible (1954 px) |
| 2395 | map | B01M6600 | data\map\B01M66.amdj > B01M6600.nsbmd > decoded.nsbmd | null (1629 ms) | visible (1856 px) |
| 2409 | map | B01M67N1 | data\map\B01M67.amdj > B01M67N1.nsbmd > decoded.nsbmd | null (1028 ms) | visible (1447 px) |
| 2414 | map | B01M68L3 | data\map\B01M68.amdj > B01M68L3.nsbmd > decoded.nsbmd | null (1212 ms) | visible (937 px) |
| 2450 | map | B01M74L1 | data\map\B01M74.amdj > B01M74L1.nsbmd > decoded.nsbmd | null (1225 ms) | visible (1566 px) |
| 2485 | map | B01M80E2 | data\map\B01M80.amdj > B01M80E2.nsbmd > decoded.nsbmd | null (1027 ms) | visible (651 px) |
| 2511 | map | B02M0698 | data\map\B02M06.amdj > B02M0698.nsbmd > decoded.nsbmd | null (1008 ms) | visible (349 px) |
| 2531 | map | B02M1300 | data\map\B02M13.amdj > B02M1300.nsbmd > decoded.nsbmd | null (1238 ms) | visible (848 px) |
| 2535 | map | B02M13L2 | data\map\B02M13.amdj > B02M13L2.nsbmd > decoded.nsbmd | null (1325 ms) | visible (875 px) |
| 2698 | map | B06M1100 | data\map\B06M11.amdj > B06M1100.nsbmd > decoded.nsbmd | null (2198 ms) | visible (1956 px) |
| 2722 | map | B07M1100 | data\map\B07M11.amdj > B07M1100.nsbmd > decoded.nsbmd | null (1232 ms) | visible (45 px) |
| 2748 | map | B08M1200 | data\map\B08M12.amdj > B08M1200.nsbmd > decoded.nsbmd | null (1550 ms) | visible (3527 px) |
| 2752 | map | B08M1500 | data\map\B08M15.amdj > B08M1500.nsbmd > decoded.nsbmd | null (2133 ms) | visible (2680 px) |
| 2755 | map | B08M1600 | data\map\B08M16.amdj > B08M1600.nsbmd > decoded.nsbmd | null (1526 ms) | visible (1832 px) |
| 2757 | map | B08M1700 | data\map\B08M17.amdj > B08M1700.nsbmd > decoded.nsbmd | null (2642 ms) | visible (2372 px) |
| 2956 | map | C02M01L1 | data\map\C02M01.amdj > C02M01L1.nsbmd > decoded.nsbmd | null (1210 ms) | visible (1045 px) |
| 2985 | map | C02M05F1 | data\map\C02M05.amdj > C02M05F1.nsbmd > decoded.nsbmd | null (1201 ms) | visible (104 px) |
| 3001 | map | C02M0901 | data\map\C02M09.amdj > C02M0901.nsbmd > decoded.nsbmd | null (1035 ms) | visible (389 px) |
| 3040 | map | C02M19D3 | data\map\C02M19.amdj > C02M19D3.nsbmd > decoded.nsbmd | null (932 ms) | visible (7452 px) |
| 3119 | map | C04M09G2 | data\map\C04M09.amdj > C04M09G2.nsbmd > decoded.nsbmd | null (2079 ms) | visible (3995 px) |
| 3230 | map | D04M02B1 | data\map\D04M02.amdj > D04M02B1.nsbmd > decoded.nsbmd | null (1234 ms) | visible (25 px) |
| 3246 | map | D04M0301 | data\map\D04M03.amdj > D04M0301.nsbmd > decoded.nsbmd | null (969 ms) | visible (3536 px) |
| 3288 | map | D06M0598 | data\map\D06M05.amdj > D06M0598.nsbmd > decoded.nsbmd | null (1146 ms) | visible (366 px) |
| 3374 | map | D09M0402 | data\map\D09M04.amdj > D09M0402.nsbmd > decoded.nsbmd | null (1318 ms) | visible (884 px) |
| 3379 | map | D09M0407 | data\map\D09M04.amdj > D09M0407.nsbmd > decoded.nsbmd | null (1516 ms) | visible (4423 px) |
| 3399 | map | D12M0106 | data\map\D12M01.amdj > D12M0106.nsbmd > decoded.nsbmd | null (1641 ms) | visible (4015 px) |
| 3415 | map | D12M05G1 | data\map\D12M05.amdj > D12M05G1.nsbmd > decoded.nsbmd | null (1602 ms) | visible (10948 px) |
| 3435 | map | D13M0201 | data\map\D13M02.amdj > D13M0201.nsbmd > decoded.nsbmd | null (2484 ms) | visible (2195 px) |
| 3450 | map | D14M0000 | data\map\D14.amdj > D14M0000.nsbmd > decoded.nsbmd | null (1271 ms) | visible (1555 px) |
| 3477 | map | D14M0300 | data\map\D14M03.amdj > D14M0300.nsbmd > decoded.nsbmd | null (6480 ms) | visible (4496 px) |
| 3484 | map | D14M0598 | data\map\D14M05.amdj > D14M0598.nsbmd > decoded.nsbmd | null (1036 ms) | visible (17 px) |
| 3498 | map | D14M07S4 | data\map\D14M07.amdj > D14M07S4.nsbmd > decoded.nsbmd | null (1278 ms) | visible (4209 px) |
| 3640 | map | F01M01E2 | data\map\F01M01.amdj > F01M01E2.nsbmd > decoded.nsbmd | null (966 ms) | visible (3771 px) |
| 3642 | map | F01M01E4 | data\map\F01M01.amdj > F01M01E4.nsbmd > decoded.nsbmd | null (1142 ms) | visible (85 px) |
| 3621 | map | F01M1400 | data\map\F01.amdj > F01M1400.nsbmd > decoded.nsbmd | null (1640 ms) | visible (2004 px) |
| 3622 | map | F01M1500 | data\map\F01.amdj > F01M1500.nsbmd > decoded.nsbmd | null (1486 ms) | visible (1452 px) |
| 3625 | map | F01M2200 | data\map\F01.amdj > F01M2200.nsbmd > decoded.nsbmd | null (1779 ms) | visible (1875 px) |
| 3645 | map | F02M0000 | data\map\F02.amdj > F02M0000.nsbmd > decoded.nsbmd | null (1414 ms) | visible (1918 px) |
| 3666 | map | F02M4100 | data\map\F02.amdj > F02M4100.nsbmd > decoded.nsbmd | null (1360 ms) | visible (1056 px) |
| 3675 | map | F03M1200 | data\map\F03.amdj > F03M1200.nsbmd > decoded.nsbmd | null (2200 ms) | visible (1820 px) |
| 3676 | map | F03M1301 | data\map\F03.amdj > F03M1301.nsbmd > decoded.nsbmd | null (1782 ms) | visible (1472 px) |
| 3711 | map | F05M2300 | data\map\F05.amdj > F05M2300.nsbmd > decoded.nsbmd | null (1916 ms) | visible (1682 px) |
| 3833 | map | F11M1400 | data\map\F11.amdj > F11M1400.nsbmd > decoded.nsbmd | null (1558 ms) | visible (1116 px) |
| 3844 | map | F12M0200 | data\map\F12.amdj > F12M0200.nsbmd > decoded.nsbmd | null (1150 ms) | visible (2310 px) |
| 3848 | map | F12M1200 | data\map\F12.amdj > F12M1200.nsbmd > decoded.nsbmd | null (2151 ms) | visible (2772 px) |
| 3850 | map | F12M2000 | data\map\F12.amdj > F12M2000.nsbmd > decoded.nsbmd | null (1369 ms) | visible (1695 px) |
| 3924 | map | F18M2400 | data\map\F18.amdj > F18M2400.nsbmd > decoded.nsbmd | null (1824 ms) | visible (2060 px) |
| 3966 | map | F21M00G1 | data\map\F21.amdj > F21M00G1.nsbmd > decoded.nsbmd | null (1491 ms) | visible (20 px) |
| 3981 | map | F22M1300 | data\map\F22.amdj > F22M1300.nsbmd > decoded.nsbmd | null (2039 ms) | visible (1584 px) |
| 4000 | map | F24M0100 | data\map\F24.amdj > F24M0100.nsbmd > decoded.nsbmd | null (1389 ms) | visible (1595 px) |
| 4019 | map | F26M2200 | data\map\F26.amdj > F26M2200.nsbmd > decoded.nsbmd | null (4697 ms) | visible (1670 px) |
| 4033 | map | F27M2000 | data\map\F27.amdj > F27M2000.nsbmd > decoded.nsbmd | null (1432 ms) | visible (2362 px) |
| 4040 | map | F27M3400 | data\map\F27.amdj > F27M3400.nsbmd > decoded.nsbmd | null (1489 ms) | visible (1438 px) |
| 4173 | map | F38M0013 | data\map\F38.amdj > F38M0013.nsbmd > decoded.nsbmd | null (1132 ms) | visible (1228 px) |
| 4212 | map | F40M4200 | data\map\F40.amdj > F40M4200.nsbmd > decoded.nsbmd | null (1774 ms) | visible (3273 px) |
| 4263 | map | F47M9999 | data\map\F47.amdj > F47M9999.nsbmd > decoded.nsbmd | null (1537 ms) | visible (2281 px) |
| 4269 | map | F48M1600 | data\map\F48.amdj > F48M1600.nsbmd > decoded.nsbmd | null (1535 ms) | visible (2119 px) |
| 4301 | map | F56M2100 | data\map\F56.amdj > F56M2100.nsbmd > decoded.nsbmd | null (1526 ms) | visible (2414 px) |
| 4333 | map | F62M4300 | data\map\F62.amdj > F62M4300.nsbmd > decoded.nsbmd | null (1476 ms) | visible (1868 px) |
| 4365 | map | H06M01G1 | data\map\H06.amdj > H06M01G1.nsbmd > decoded.nsbmd | null (1265 ms) | visible (10893 px) |
| 4396 | map | H17M0100 | data\map\H17.amdj > H17M0100.nsbmd > decoded.nsbmd | null (1921 ms) | visible (935 px) |
| 4465 | map | M01M09N1 | data\map\M01M09.amdj > M01M09N1.nsbmd > decoded.nsbmd | null (1239 ms) | visible (434 px) |
| 4497 | map | M02M00D5 | data\map\M02.amdj > M02M00D5.nsbmd > decoded.nsbmd | null (977 ms) | visible (3752 px) |
| 4505 | map | M02M00N4 | data\map\M02.amdj > M02M00N4.nsbmd > decoded.nsbmd | null (1168 ms) | visible (4821 px) |
| 4567 | map | M03M00D8 | data\map\M03.amdj > M03M00D8.nsbmd > decoded.nsbmd | null (20307 ms) | visible (5872 px) |
| 4600 | map | M03M04G2 | data\map\M03M04.amdj > M03M04G2.nsbmd > decoded.nsbmd | null (1205 ms) | visible (9699 px) |
| 4623 | map | M03M0901 | data\map\M03M09.amdj > M03M0901.nsbmd > decoded.nsbmd | null (4403 ms) | visible (1706 px) |
| 4628 | map | M03M09N1 | data\map\M03M09.amdj > M03M09N1.nsbmd > decoded.nsbmd | null (977 ms) | visible (5060 px) |
| 4647 | map | M03M11N1 | data\map\M03M11.amdj > M03M11N1.nsbmd > decoded.nsbmd | null (1380 ms) | visible (5060 px) |
| 4678 | map | M05M0100 | data\map\M05M01.amdj > M05M0100.nsbmd > decoded.nsbmd | null (1668 ms) | visible (4492 px) |
| 4695 | map | M05M0500 | data\map\M05M05.amdj > M05M0500.nsbmd > decoded.nsbmd | null (2354 ms) | visible (5029 px) |
| 4732 | map | M08M00D2 | data\map\M08.amdj > M08M00D2.nsbmd > decoded.nsbmd | null (1165 ms) | visible (3438 px) |
| 4769 | map | M08M08L1 | data\map\M08M08.amdj > M08M08L1.nsbmd > decoded.nsbmd | null (6663 ms) | visible (772 px) |
| 4879 | map | M09M1302 | data\map\M09M13.amdj > M09M1302.nsbmd > decoded.nsbmd | null (1060 ms) | visible (963 px) |
| 4882 | map | M09M1400 | data\map\M09M14.amdj > M09M1400.nsbmd > decoded.nsbmd | null (1385 ms) | visible (1136 px) |
| 4925 | map | M10M07G1 | data\map\M10M07.amdj > M10M07G1.nsbmd > decoded.nsbmd | null (1127 ms) | visible (10225 px) |
| 4959 | map | M11M01D2 | data\map\M11M01.amdj > M11M01D2.nsbmd > decoded.nsbmd | null (1006 ms) | visible (10516 px) |
| 4976 | map | M11M03D3 | data\map\M11M03.amdj > M11M03D3.nsbmd > decoded.nsbmd | null (1143 ms) | visible (9092 px) |
| 5013 | map | M11M08D2 | data\map\M11M08.amdj > M11M08D2.nsbmd > decoded.nsbmd | null (1279 ms) | visible (7211 px) |
| 5080 | map | M12M1103 | data\map\M12M11.amdj > M12M1103.nsbmd > decoded.nsbmd | null (6258 ms) | visible (1558 px) |
| 5106 | map | M13M01F1 | data\map\M13M01.amdj > M13M01F1.nsbmd > decoded.nsbmd | null (1308 ms) | visible (485 px) |
| 5109 | map | M13M01N1 | data\map\M13M01.amdj > M13M01N1.nsbmd > decoded.nsbmd | null (1100 ms) | visible (1329 px) |
| 5118 | map | M13M03G1 | data\map\M13M03.amdj > M13M03G1.nsbmd > decoded.nsbmd | null (1000 ms) | visible (7719 px) |
| 5144 | map | M13M1000 | data\map\M13M10.amdj > M13M1000.nsbmd > decoded.nsbmd | null (2210 ms) | visible (1798 px) |
| 5178 | map | O00M4100 | data\map\O00b.amdj > O00M4100.nsbmd > decoded.nsbmd | null (2010 ms) | visible (1011 px) |
| 5187 | map | O00M9911 | data\map\O00b.amdj > O00M9911.nsbmd > decoded.nsbmd | null (1116 ms) | visible (5304 px) |
| 5237 | map | R01M03N1 | data\map\R01M03.amdj > R01M03N1.nsbmd > decoded.nsbmd | null (963 ms) | visible (110 px) |
| 5248 | map | R01M09D3 | data\map\R01M09.amdj > R01M09D3.nsbmd > decoded.nsbmd | null (1277 ms) | visible (8026 px) |
| 5270 | map | R02M0200 | data\map\R02M02.amdj > R02M0200.nsbmd > decoded.nsbmd | null (1748 ms) | visible (4090 px) |
| 5273 | map | R02M02L1 | data\map\R02M02.amdj > R02M02L1.nsbmd > decoded.nsbmd | null (1163 ms) | visible (531 px) |
| 5314 | map | R03M02N1 | data\map\R03M02.amdj > R03M02N1.nsbmd > decoded.nsbmd | null (1299 ms) | visible (1792 px) |
| 5320 | map | R03M03G2 | data\map\R03M03.amdj > R03M03G2.nsbmd > decoded.nsbmd | null (1699 ms) | visible (11303 px) |
| 5324 | map | R03M04D3 | data\map\R03M03.amdj > R03M04D3.nsbmd > decoded.nsbmd | null (1656 ms) | visible (5652 px) |
| 5351 | map | R04M0200 | data\map\R04M02.amdj > R04M0200.nsbmd > decoded.nsbmd | null (1945 ms) | visible (3342 px) |
| 5376 | map | R04M05D3 | data\map\R04M05.amdj > R04M05D3.nsbmd > decoded.nsbmd | null (935 ms) | visible (10425 px) |
| 5398 | map | S01M01E1 | data\map\S01M01.amdj > S01M01E1.nsbmd > decoded.nsbmd | null (1653 ms) | visible (2625 px) |
| 5430 | map | S03M00L3 | data\map\S03.amdj > S03M00L3.nsbmd > decoded.nsbmd | null (1054 ms) | visible (831 px) |
| 5432 | map | S03M00N2 | data\map\S03.amdj > S03M00N2.nsbmd > decoded.nsbmd | null (1583 ms) | visible (871 px) |
| 5445 | map | S05M0000 | data\map\S05.amdj > S05M0000.nsbmd > decoded.nsbmd | null (1736 ms) | visible (2506 px) |
| 5532 | map | S07M00DE | data\map\S07M07.amdj > S07M00DE.nsbmd > decoded.nsbmd | null (1148 ms) | visible (393 px) |
| 5478 | map | S07M00G3 | data\map\S07.amdj > S07M00G3.nsbmd > decoded.nsbmd | null (1114 ms) | visible (8112 px) |
| 5543 | map | S08M00D1 | data\map\S08.amdj > S08M00D1.nsbmd > decoded.nsbmd | null (1169 ms) | visible (7910 px) |
| 5580 | map | S10M00D1 | data\map\S10.amdj > S10M00D1.nsbmd > decoded.nsbmd | null (1418 ms) | visible (4239 px) |
| 5623 | map | S14M01E3 | data\map\S14M01.amdj > S14M01E3.nsbmd > decoded.nsbmd | null (1257 ms) | visible (2105 px) |
| 5650 | map | S15M00N1 | data\map\S15.amdj > S15M00N1.nsbmd > decoded.nsbmd | null (938 ms) | visible (1596 px) |
| 5676 | map | T01M02D2 | data\map\T01M02.amdj > T01M02D2.nsbmd > decoded.nsbmd | null (953 ms) | visible (8607 px) |
| 5691 | map | T01M0500 | data\map\T01M05.amdj > T01M0500.nsbmd > decoded.nsbmd | null (1257 ms) | visible (580 px) |
| 5711 | map | T01M0702 | data\map\T01M07.amdj > T01M0702.nsbmd > decoded.nsbmd | null (1215 ms) | visible (9906 px) |
| 5714 | map | T01M0705 | data\map\T01M07.amdj > T01M0705.nsbmd > decoded.nsbmd | null (1120 ms) | visible (5006 px) |
| 5732 | map | T02M00D2 | data\map\T02.amdj > T02M00D2.nsbmd > decoded.nsbmd | null (1423 ms) | visible (9088 px) |
| 5745 | map | T02M02N1 | data\map\T02M02.amdj > T02M02N1.nsbmd > decoded.nsbmd | null (990 ms) | visible (236 px) |
| 5765 | map | T02M0601 | data\map\T02M06.amdj > T02M0601.nsbmd > decoded.nsbmd | null (1320 ms) | visible (2164 px) |
| 5830 | map | X01M05D4 | data\map\X01M05.amdj > X01M05D4.nsbmd > decoded.nsbmd | null (1272 ms) | visible (7533 px) |
| 5840 | map | X01M06D2 | data\map\X01M06.amdj > X01M06D2.nsbmd > decoded.nsbmd | null (1231 ms) | visible (7022 px) |
| 5862 | map | X01M10E3 | data\map\X01M10.amdj > X01M10E3.nsbmd > decoded.nsbmd | null (1678 ms) | visible (5885 px) |
| 5941 | map | X04M0002 | data\map\X04.amdj > X04M0002.nsbmd > decoded.nsbmd | null (1682 ms) | visible (3824 px) |
| 5972 | map | X04M0402 | data\map\X04M04.amdj > X04M0402.nsbmd > decoded.nsbmd | null (1588 ms) | visible (4834 px) |
| 6013 | map | X04M11G5 | data\map\X04M11.amdj > X04M11G5.nsbmd > decoded.nsbmd | null (2304 ms) | visible (179 px) |
| 6020 | map | X04M12D2 | data\map\X04M12.amdj > X04M12D2.nsbmd > decoded.nsbmd | null (1623 ms) | visible (5673 px) |
| 6081 | map | X05M03L1 | data\map\X05M03.amdj > X05M03L1.nsbmd > decoded.nsbmd | null (1421 ms) | visible (5465 px) |
| 6098 | map | X05M05D2 | data\map\X05M05.amdj > X05M05D2.nsbmd > decoded.nsbmd | null (1069 ms) | visible (7533 px) |
| 6104 | map | X05M05L | data\map\X05M05.amdj > X05M05L.nsbmd > decoded.nsbmd | null (1158 ms) | visible (53 px) |
| 6159 | map | X05M11E3 | data\map\X05M11.amdj > X05M11E3.nsbmd > decoded.nsbmd | null (1524 ms) | visible (7600 px) |
| 6171 | map | X05M1304 | data\map\X05M13.amdj > X05M1304.nsbmd > decoded.nsbmd | null (1124 ms) | visible (1676 px) |
| 6172 | map | X05M1305 | data\map\X05M13.amdj > X05M1305.nsbmd > decoded.nsbmd | null (1780 ms) | visible (1596 px) |
| 6177 | map | X05M13D3 | data\map\X05M13.amdj > X05M13D3.nsbmd > decoded.nsbmd | null (5346 ms) | visible (7718 px) |
| 6206 | map | Z02MD04A | data\map\Z02M01.amdj > Z02MD04A.nsbmd > decoded.nsbmd | null (2264 ms) | visible (4943 px) |
| 7089 | pack_lv5 | d_a006 | data\pack_lv5\chara_pd.gp2 > d_a006.nsbmd | null (1442 ms) | visible (402 px) |
| 7169 | pack_lv5 | d_a201 | data\pack_lv5\chara_pd.gp2 > d_a201.nsbmd | null (1538 ms) | visible (402 px) |
| 7171 | pack_lv5 | d_a203 | data\pack_lv5\chara_pd.gp2 > d_a203.nsbmd | null (1451 ms) | visible (402 px) |
| 7202 | pack_lv5 | d_a391 | data\pack_lv5\chara_pd.gp2 > d_a391.nsbmd | null (1075 ms) | visible (402 px) |
| 7214 | pack_lv5 | d_a514 | data\pack_lv5\chara_pd.gp2 > d_a514.nsbmd | null (934 ms) | visible (402 px) |
| 7248 | pack_lv5 | d_a625 | data\pack_lv5\chara_pd.gp2 > d_a625.nsbmd | null (1332 ms) | visible (402 px) |
| 7287 | pack_lv5 | d_b014 | data\pack_lv5\chara_pd.gp2 > d_b014.nsbmd | null (1155 ms) | visible (7326 px) |
| 7359 | pack_lv5 | d_b197 | data\pack_lv5\chara_pd.gp2 > d_b197.nsbmd | null (893 ms) | visible (4716 px) |
| 7479 | pack_lv5 | d_f012 | data\pack_lv5\chara_pd.gp2 > d_f012.nsbmd | null (838 ms) | visible (6708 px) |
| 7490 | pack_lv5 | d_f023 | data\pack_lv5\chara_pd.gp2 > d_f023.nsbmd | null (1326 ms) | visible (6708 px) |
| 7511 | pack_lv5 | d_g028 | data\pack_lv5\chara_pd.gp2 > d_g028.nsbmd | null (996 ms) | visible (656 px) |
| 7536 | pack_lv5 | d_g101 | data\pack_lv5\chara_pd.gp2 > d_g101.nsbmd | null (1730 ms) | visible (830 px) |
| 7544 | pack_lv5 | d_g200 | data\pack_lv5\chara_pd.gp2 > d_g200.nsbmd | null (1248 ms) | visible (917 px) |
| 7553 | pack_lv5 | d_g298 | data\pack_lv5\chara_pd.gp2 > d_g298.nsbmd | null (1552 ms) | visible (857 px) |
| 7601 | pack_lv5 | d_h090b | data\pack_lv5\chara_pd.gp2 > d_h090b.nsbmd | null (1025 ms) | visible (1922 px) |
| 7639 | pack_lv5 | d_h160e | data\pack_lv5\chara_pd.gp2 > d_h160e.nsbmd | null (1249 ms) | visible (3016 px) |
| 7683 | pack_lv5 | d_m184 | data\pack_lv5\chara_pd.gp2 > d_m184.nsbmd | null (1595 ms) | visible (4834 px) |
| 7722 | pack_lv5 | d_m315 | data\pack_lv5\chara_pd.gp2 > d_m315.nsbmd | null (1073 ms) | visible (5028 px) |
| 7792 | pack_lv5 | d_m805 | data\pack_lv5\chara_pd.gp2 > d_m805.nsbmd | null (1354 ms) | visible (75 px) |
| 7816 | pack_lv5 | d_m915 | data\pack_lv5\chara_pd.gp2 > d_m915.nsbmd | null (1186 ms) | visible (6276 px) |
| 7819 | pack_lv5 | d_p090 | data\pack_lv5\chara_pd.gp2 > d_p090.nsbmd | null (942 ms) | visible (6921 px) |
| 7864 | pack_lv5 | d_p256 | data\pack_lv5\chara_pd.gp2 > d_p256.nsbmd | null (1387 ms) | visible (7018 px) |
| 7886 | pack_lv5 | d_p307 | data\pack_lv5\chara_pd.gp2 > d_p307.nsbmd | null (1205 ms) | visible (6518 px) |
| 8059 | pack_lv5 | d_w107 | data\pack_lv5\chara_pd.gp2 > d_w107.nsbmd | null (1109 ms) | visible (1066 px) |
| 6292 | pack_lv5 | p_b005 | data\pack_lv5\chara_pc.gp2 > p_b005.nsbmd | null (1391 ms) | visible (3579 px) |
| 6297 | pack_lv5 | p_b011 | data\pack_lv5\chara_pc.gp2 > p_b011.nsbmd | null (1226 ms) | visible (4011 px) |
| 6311 | pack_lv5 | p_b031 | data\pack_lv5\chara_pc.gp2 > p_b031.nsbmd | null (1055 ms) | visible (2798 px) |
| 6316 | pack_lv5 | p_b036 | data\pack_lv5\chara_pc.gp2 > p_b036.nsbmd | null (1651 ms) | visible (3527 px) |
| 6346 | pack_lv5 | p_b101 | data\pack_lv5\chara_pc.gp2 > p_b101.nsbmd | null (1118 ms) | visible (3401 px) |
| 6374 | pack_lv5 | p_b202 | data\pack_lv5\chara_pc.gp2 > p_b202.nsbmd | null (1447 ms) | visible (4611 px) |
| 6415 | pack_lv5 | p_b506 | data\pack_lv5\chara_pc.gp2 > p_b506.nsbmd | null (1454 ms) | visible (4436 px) |
| 6417 | pack_lv5 | p_b513 | data\pack_lv5\chara_pc.gp2 > p_b513.nsbmd | null (1474 ms) | visible (4473 px) |
| 6418 | pack_lv5 | p_b514 | data\pack_lv5\chara_pc.gp2 > p_b514.nsbmd | null (1305 ms) | visible (4323 px) |
| 6422 | pack_lv5 | p_b518 | data\pack_lv5\chara_pc.gp2 > p_b518.nsbmd | null (1365 ms) | visible (3868 px) |
| 6485 | pack_lv5 | p_f006 | data\pack_lv5\chara_pc.gp2 > p_f006.nsbmd | null (1440 ms) | visible (7615 px) |
| 6520 | pack_lv5 | p_h030b | data\pack_lv5\chara_pc.gp2 > p_h030b.nsbmd | null (734 ms) | visible (1343 px) |
| 6549 | pack_lv5 | p_h090a | data\pack_lv5\chara_pc.gp2 > p_h090a.nsbmd | null (991 ms) | visible (3833 px) |
| 6559 | pack_lv5 | p_h110a | data\pack_lv5\chara_pc.gp2 > p_h110a.nsbmd | null (1377 ms) | visible (4070 px) |
| 6575 | pack_lv5 | p_h140b | data\pack_lv5\chara_pc.gp2 > p_h140b.nsbmd | null (1426 ms) | visible (2499 px) |
| 6598 | pack_lv5 | p_h180e | data\pack_lv5\chara_pc.gp2 > p_h180e.nsbmd | null (1232 ms) | visible (3482 px) |
| 6614 | pack_lv5 | p_h220a | data\pack_lv5\chara_pc.gp2 > p_h220a.nsbmd | null (1331 ms) | visible (3377 px) |
| 6708 | pack_lv5 | p_m493 | data\pack_lv5\chara_pc.gp2 > p_m493.nsbmd | null (1280 ms) | visible (5562 px) |
| 6749 | pack_lv5 | p_m815 | data\pack_lv5\chara_pc.gp2 > p_m815.nsbmd | null (1180 ms) | visible (2283 px) |
| 6759 | pack_lv5 | p_m911 | data\pack_lv5\chara_pc.gp2 > p_m911.nsbmd | null (2049 ms) | visible (6643 px) |
| 6763 | pack_lv5 | p_m915 | data\pack_lv5\chara_pc.gp2 > p_m915.nsbmd | null (1786 ms) | visible (4507 px) |
| 6811 | pack_lv5 | p_p256 | data\pack_lv5\chara_pc.gp2 > p_p256.nsbmd | null (1210 ms) | visible (7904 px) |
| 6813 | pack_lv5 | p_p258 | data\pack_lv5\chara_pc.gp2 > p_p258.nsbmd | null (1042 ms) | visible (8950 px) |
| 6871 | pack_lv5 | p_s297 | data\pack_lv5\chara_pc.gp2 > p_s297.nsbmd | null (1317 ms) | visible (3266 px) |
| 6877 | pack_lv5 | p_s394 | data\pack_lv5\chara_pc.gp2 > p_s394.nsbmd | null (1428 ms) | visible (1915 px) |
| 6880 | pack_lv5 | p_test0 | data\pack_lv5\chara_pc.gp2 > p_test0.nsbmd | null (1409 ms) | visible (3856 px) |
| 6893 | pack_lv5 | p_w013 | data\pack_lv5\chara_pc.gp2 > p_w013.nsbmd | null (1471 ms) | visible (476 px) |
| 6904 | pack_lv5 | p_w053 | data\pack_lv5\chara_pc.gp2 > p_w053.nsbmd | null (1303 ms) | visible (1084 px) |
| 6919 | pack_lv5 | p_w105 | data\pack_lv5\chara_pc.gp2 > p_w105.nsbmd | null (1267 ms) | visible (1173 px) |
| 6923 | pack_lv5 | p_w114 | data\pack_lv5\chara_pc.gp2 > p_w114.nsbmd | null (1024 ms) | visible (1141 px) |
| 6928 | pack_lv5 | p_w119 | data\pack_lv5\chara_pc.gp2 > p_w119.nsbmd | null (1069 ms) | visible (1195 px) |
| 6938 | pack_lv5 | p_w156 | data\pack_lv5\chara_pc.gp2 > p_w156.nsbmd | null (998 ms) | visible (7428 px) |
| 6959 | pack_lv5 | p_w301a | data\pack_lv5\chara_pc.gp2 > p_w301a.nsbmd | null (1571 ms) | visible (110 px) |
| 6982 | pack_lv5 | p_w400 | data\pack_lv5\chara_pc.gp2 > p_w400.nsbmd | null (968 ms) | visible (1518 px) |
| 7001 | pack_lv5 | p_w495 | data\pack_lv5\chara_pc.gp2 > p_w495.nsbmd | null (1137 ms) | visible (659 px) |
| 7014 | pack_lv5 | p_w516 | data\pack_lv5\chara_pc.gp2 > p_w516.nsbmd | null (1416 ms) | visible (517 px) |
| 7027 | pack_lv5 | p_w612 | data\pack_lv5\chara_pc.gp2 > p_w612.nsbmd | null (1009 ms) | visible (376 px) |

## Appendix B: 175 rows that still fail the thumbnail after one retry

These rows fail the thumbnail in the cold pass and still fail after the sentinel is deleted and the core is called once more. Their previews also fail or are blank. The 155 rows with `Empty geometry` are listed with that reason; the 20 others show the final error text (one row is a blank render with no error).

| Row | Area | Model name | Source leaf | Retry thumbnail | Preview | Reason |
|---:|---|---|---|---|---|---|
| 939 | effect | et1031 | data\effect\et1031.chr > et1031.nsbmd | null | fail | InvalidDataException: Invalid finite COLLADA number. |
| 1114 | effect | ev040100100 | data\effect\ev040100100.chr > ev040100100.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 1139 | effect | ev055000900 | data\effect\ev055000900.chr > ev055000900.nsbmd | null | fail | InvalidDataException: Invalid finite COLLADA number. |
| 1304 | effect | ev165300200 | data\effect\ev165300200.chr > ev165300200.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 1347 | effect | ev180001700 | data\effect\ev180001700.chr > ev180001700.nsbmd | null | fail | InvalidDataException: Invalid finite COLLADA number. |
| 1384 | effect | ev208910000 | data\effect\ev208910000.chr > ev208910000.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 1499 | effect | kadai1_okayama | data\effect\kadai1_okayama.chr > kadai1_okayama.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 2375 | map | B01M63L5 | data\map\B01M63.amdj > B01M63L5.nsbmd > decoded.nsbmd | blank | blank | (blank render, no visible pixels) |
| 2618 | map | B03M0200 | data\map\B03M02.amdj > B03M0200.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 2686 | map | B06M0400 | data\map\B06M04.amdj > B06M0400.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 3781 | map | F07M02G2 | data\map\F07M02.amdj > F07M02G2.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 4369 | map | H07M0000 | data\map\H07.amdj > H07M0000.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 5399 | map | S01M01E2 | data\map\S01M01.amdj > S01M01E2.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 5904 | map | X03M0105 | data\map\X03M01.amdj > X03M0105.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 5945 | map | X04M0006 | data\map\X04.amdj > X04M0006.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 6153 | map | X05M10E8 | data\map\X05M10.amdj > X05M10E8.nsbmd > decoded.nsbmd | null | fail | InvalidDataException: Self-intersecting concave quad is unsupported. |
| 8519 | pack_lv5 | z038a | data\pack_lv5\enemy.gp2 > z038a.mon > z038a.cchr > decoded.cchr > z038a.nsbmd | null | fail | InvalidDataException: Converter produced no output directory. |
| 8520 | pack_lv5 | z038a_f | data\pack_lv5\enemy.gp2 > z038a_f.mon > z038a_f.cchr > decoded.cchr > z038a_f.nsbmd | null | fail | InvalidDataException: Converter produced no output directory. |
| 8523 | pack_lv5 | z038c | data\pack_lv5\enemy.gp2 > z038c.mon > z038c.cchr > decoded.cchr > z038c.nsbmd | null | fail | InvalidDataException: Converter produced no output directory. |
| 8524 | pack_lv5 | z038c_f | data\pack_lv5\enemy.gp2 > z038c_f.mon > z038c_f.cchr > decoded.cchr > z038c_f.nsbmd | null | fail | InvalidDataException: Converter produced no output directory. |
| 36 | chara | ms00_moon_c | data\chara\ms00_moon_c.chr > ms00_moon_c.nsbmd | null | fail | Empty geometry |
| 37 | chara | ms01_gbreak_c | data\chara\ms01_gbreak_c.chr > ms01_gbreak_c.nsbmd | null | fail | Empty geometry |
| 38 | chara | ms01_gslash_c | data\chara\ms01_gslash_c.chr > ms01_gslash_c.nsbmd | null | fail | Empty geometry |
| 39 | chara | ms03_bung_c | data\chara\ms03_bung_c.chr > ms03_bung_c.nsbmd | null | fail | Empty geometry |
| 40 | chara | ms03_impact_c | data\chara\ms03_impact_c.chr > ms03_impact_c.nsbmd | null | fail | Empty geometry |
| 41 | chara | ms06_jspark_c | data\chara\ms06_jspark_c.chr > ms06_jspark_c.nsbmd | null | fail | Empty geometry |
| 42 | chara | ms06_jspark_ew | data\chara\ms06_jspark_ew.chr > ms06_jspark_ew.nsbmd | null | fail | Empty geometry |
| 43 | chara | ms07_shinra_c | data\chara\ms07_shinra_c.chr > ms07_shinra_c.nsbmd | null | fail | Empty geometry |
| 44 | chara | ms07_shinra_ew | data\chara\ms07_shinra_ew.chr > ms07_shinra_ew.nsbmd | null | fail | Empty geometry |
| 45 | chara | ms07_shinra_ew | data\chara\ms07_shinra_ew0.chr > ms07_shinra_ew.nsbmd | null | fail | Empty geometry |
| 46 | chara | ms07_shinra_ew | data\chara\ms07_shinra_ew1.chr > ms07_shinra_ew.nsbmd | null | fail | Empty geometry |
| 47 | chara | ms07_shinra_ew | data\chara\ms07_shinra_ew2.chr > ms07_shinra_ew.nsbmd | null | fail | Empty geometry |
| 48 | chara | ms08_gthrow_c | data\chara\ms08_gthrow_c.chr > ms08_gthrow_c.nsbmd | null | fail | Empty geometry |
| 49 | chara | ms08_squall_c | data\chara\ms08_squall_c.chr > ms08_squall_c.nsbmd | null | fail | Empty geometry |
| 50 | chara | ms09_shining_c | data\chara\ms09_shining_c.chr > ms09_shining_c.nsbmd | null | fail | Empty geometry |
| 51 | chara | ms10_daijya_c | data\chara\ms10_daijya_c.chr > ms10_daijya_c.nsbmd | null | fail | Empty geometry |
| 54 | chara | ms12_smash_c | data\chara\ms12_smash_c.chr > ms12_smash_c.nsbmd | null | fail | Empty geometry |
| 55 | chara | ms_dancer_c1 | data\chara\ms_dancer_c1.chr > ms_dancer_c1.nsbmd | null | fail | Empty geometry |
| 56 | chara | ms_dancer_c2 | data\chara\ms_dancer_c2.chr > ms_dancer_c2.nsbmd | null | fail | Empty geometry |
| 57 | chara | ms_gnebula_c | data\chara\ms_gnebula_c.chr > ms_gnebula_c.nsbmd | null | fail | Empty geometry |
| 58 | chara | ms_gold_c | data\chara\ms_gold_c.chr > ms_gold_c.nsbmd | null | fail | Empty geometry |
| 61 | chara | ms_ookami_c | data\chara\ms_ookami_c.chr > ms_ookami_c.nsbmd | null | fail | Empty geometry |
| 62 | chara | ms_sht_c | data\chara\ms_sht_c.chr > ms_sht_c.nsbmd | null | fail | Empty geometry |
| 63 | chara | sp001c000a | data\chara\sp001c000a.chr > sp001c000a.nsbmd | null | fail | Empty geometry |
| 64 | chara | sp_batobuto_c | data\chara\sp_batobuto_c.chr > sp_batobuto_c.nsbmd | null | fail | Empty geometry |
| 65 | chara | sp_ken_c | data\chara\sp_ken_c.chr > sp_ken_c.nsbmd | null | fail | Empty geometry |
| 66 | chara | sp_mahoken_c | data\chara\sp_mahoken_c.chr > sp_mahoken_c.nsbmd | null | fail | Empty geometry |
| 67 | chara | sp_mase_c | data\chara\sp_mase_c.chr > sp_mase_c.nsbmd | null | fail | Empty geometry |
| 68 | chara | sp_masetou_c | data\chara\sp_masetou_c.chr > sp_masetou_c.nsbmd | null | fail | Empty geometry |
| 69 | chara | sp_palasou_c | data\chara\sp_palasou_c.chr > sp_palasou_c.nsbmd | null | fail | Empty geometry |
| 70 | chara | sp_ren_c | data\chara\sp_ren_c.chr > sp_ren_c.nsbmd | null | fail | Empty geometry |
| 71 | chara | sp_sen_c | data\chara\sp_sen_c.chr > sp_sen_c.nsbmd | null | fail | Empty geometry |
| 72 | chara | sp_senren_c | data\chara\sp_senren_c.chr > sp_senren_c.nsbmd | null | fail | Empty geometry |
| 73 | chara | sp_supa_c | data\chara\sp_supa_c.chr > sp_supa_c.nsbmd | null | fail | Empty geometry |
| 74 | chara | sp_tabi_c | data\chara\sp_tabi_c.chr > sp_tabi_c.nsbmd | null | fail | Empty geometry |
| 75 | chara | sp_tabisupa_c | data\chara\sp_tabisupa_c.chr > sp_tabisupa_c.nsbmd | null | fail | Empty geometry |
| 76 | chara | sp_tou_c | data\chara\sp_tou_c.chr > sp_tou_c.nsbmd | null | fail | Empty geometry |
| 232 | chara_sub | s065b | data\chara_sub\s065b.chr > s065b.nsbmd | null | fail | Empty geometry |
| 482 | effect | b006011 | data\effect\b006011.chr > b006011.nsbmd | null | fail | Empty geometry |
| 493 | effect | b007211 | data\effect\b007211.chr > b007211.nsbmd | null | fail | Empty geometry |
| 500 | effect | b008111 | data\effect\b008111.chr > b008111.nsbmd | null | fail | Empty geometry |
| 530 | effect | b014051 | data\effect\b014051.chr > b014051.nsbmd | null | fail | Empty geometry |
| 537 | effect | b015031 | data\effect\b015031.chr > b015031.nsbmd | null | fail | Empty geometry |
| 567 | effect | b020041 | data\effect\b020041.chr > b020041.nsbmd | null | fail | Empty geometry |
| 574 | effect | b021041 | data\effect\b021041.chr > b021041.nsbmd | null | fail | Empty geometry |
| 596 | effect | b023101 | data\effect\b023101.chr > b023101.nsbmd | null | fail | Empty geometry |
| 607 | effect | b100041 | data\effect\b100041.chr > b100041.nsbmd | null | fail | Empty geometry |
| 614 | effect | b101041 | data\effect\b101041.chr > b101041.nsbmd | null | fail | Empty geometry |
| 620 | effect | b102031 | data\effect\b102031.chr > b102031.nsbmd | null | fail | Empty geometry |
| 627 | effect | b103041 | data\effect\b103041.chr > b103041.nsbmd | null | fail | Empty geometry |
| 633 | effect | b104041 | data\effect\b104041.chr > b104041.nsbmd | null | fail | Empty geometry |
| 641 | effect | b105041 | data\effect\b105041.chr > b105041.nsbmd | null | fail | Empty geometry |
| 650 | effect | b106051 | data\effect\b106051.chr > b106051.nsbmd | null | fail | Empty geometry |
| 658 | effect | b107061 | data\effect\b107061.chr > b107061.nsbmd | null | fail | Empty geometry |
| 667 | effect | b108061 | data\effect\b108061.chr > b108061.nsbmd | null | fail | Empty geometry |
| 682 | effect | b109041 | data\effect\b109041.chr > b109041.nsbmd | null | fail | Empty geometry |
| 693 | effect | b110051 | data\effect\b110051.chr > b110051.nsbmd | null | fail | Empty geometry |
| 706 | effect | b111101 | data\effect\b111101.chr > b111101.nsbmd | null | fail | Empty geometry |
| 717 | effect | b112081 | data\effect\b112081.chr > b112081.nsbmd | null | fail | Empty geometry |
| 995 | effect | et2501 | data\effect\et2501.chr > et2501.nsbmd | null | fail | Empty geometry |
| 1055 | effect | ev004_stone2 | data\effect\ev004_stone2.chr > ev004_stone2.nsbmd | null | fail | Empty geometry |
| 1056 | effect | ev004_stone3 | data\effect\ev004_stone3.chr > ev004_stone3.nsbmd | null | fail | Empty geometry |
| 1440 | effect | ev999993321 | data\effect\ev999993321.chr > ev999993321.nsbmd | null | fail | Empty geometry |
| 1533 | effect | z008111 | data\effect\z008111.chr > z008111.nsbmd | null | fail | Empty geometry |
| 1537 | effect | z009021 | data\effect\z009021.chr > z009021.nsbmd | null | fail | Empty geometry |
| 1549 | effect | z013011 | data\effect\z013011.chr > z013011.nsbmd | null | fail | Empty geometry |
| 1573 | effect | z023011 | data\effect\z023011.chr > z023011.nsbmd | null | fail | Empty geometry |
| 1585 | effect | z026011 | data\effect\z026011.chr > z026011.nsbmd | null | fail | Empty geometry |
| 1603 | effect | z030011 | data\effect\z030011.chr > z030011.nsbmd | null | fail | Empty geometry |
| 1608 | effect | z031011 | data\effect\z031011.chr > z031011.nsbmd | null | fail | Empty geometry |
| 1612 | effect | z032021 | data\effect\z032021.chr > z032021.nsbmd | null | fail | Empty geometry |
| 1617 | effect | z033111 | data\effect\z033111.chr > z033111.nsbmd | null | fail | Empty geometry |
| 1633 | effect | z037211 | data\effect\z037211.chr > z037211.nsbmd | null | fail | Empty geometry |
| 1635 | effect | z038111 | data\effect\z038111.chr > z038111.nsbmd | null | fail | Empty geometry |
| 1639 | effect | z039021 | data\effect\z039021.chr > z039021.nsbmd | null | fail | Empty geometry |
| 1651 | effect | z041231 | data\effect\z041231.chr > z041231.nsbmd | null | fail | Empty geometry |
| 1660 | effect | z043211 | data\effect\z043211.chr > z043211.nsbmd | null | fail | Empty geometry |
| 1673 | effect | z048011 | data\effect\z048011.chr > z048011.nsbmd | null | fail | Empty geometry |
| 1683 | effect | z049231 | data\effect\z049231.chr > z049231.nsbmd | null | fail | Empty geometry |
| 1693 | effect | z051111 | data\effect\z051111.chr > z051111.nsbmd | null | fail | Empty geometry |
| 1707 | effect | z053011 | data\effect\z053011.chr > z053011.nsbmd | null | fail | Empty geometry |
| 1714 | effect | z054011 | data\effect\z054011.chr > z054011.nsbmd | null | fail | Empty geometry |
| 1724 | effect | z056111 | data\effect\z056111.chr > z056111.nsbmd | null | fail | Empty geometry |
| 1736 | effect | z059121 | data\effect\z059121.chr > z059121.nsbmd | null | fail | Empty geometry |
| 1744 | effect | z060111 | data\effect\z060111.chr > z060111.nsbmd | null | fail | Empty geometry |
| 1758 | effect | z064011 | data\effect\z064011.chr > z064011.nsbmd | null | fail | Empty geometry |
| 1771 | effect | z065221 | data\effect\z065221.chr > z065221.nsbmd | null | fail | Empty geometry |
| 1793 | effect | z069131 | data\effect\z069131.chr > z069131.nsbmd | null | fail | Empty geometry |
| 1817 | effect | z072231 | data\effect\z072231.chr > z072231.nsbmd | null | fail | Empty geometry |
| 1825 | effect | z073221 | data\effect\z073221.chr > z073221.nsbmd | null | fail | Empty geometry |
| 1856 | effect | z079221 | data\effect\z079221.chr > z079221.nsbmd | null | fail | Empty geometry |
| 1860 | effect | z080121 | data\effect\z080121.chr > z080121.nsbmd | null | fail | Empty geometry |
| 1871 | effect | z081141 | data\effect\z081141.chr > z081141.nsbmd | null | fail | Empty geometry |
| 1884 | effect | z084021 | data\effect\z084021.chr > z084021.nsbmd | null | fail | Empty geometry |
| 1889 | enemy | b022a_c | data\enemy\b022a_c.chr > b022a_c.nsbmd | null | fail | Empty geometry |
| 1890 | enemy | b023a_c | data\enemy\b023a_c.chr > b023a_c.nsbmd | null | fail | Empty geometry |
| 1891 | enemy | z000d_c | data\enemy\z000d_c.chr > z000d_c.nsbmd | null | fail | Empty geometry |
| 1892 | enemy | z034b_c | data\enemy\z034_c.chr > z034b_c.nsbmd | null | fail | Empty geometry |
| 1899 | enemy | z083b_c | data\enemy\z083_c.chr > z083b_c.nsbmd | null | fail | Empty geometry |
| 1930 | event_lv5 | c02cam | data\event_lv5\ev29160c000.chr > c02cam.nsbmd | null | fail | Empty geometry |
| 1900 | event_lv5 | cam | data\event_lv5\cam.chr > cam.nsbmd | null | fail | Empty geometry |
| 1901 | event_lv5 | ev01000ac000 | data\event_lv5\ev01000ac000.chr > ev01000ac000.nsbmd | null | fail | Empty geometry |
| 1902 | event_lv5 | ev01000bc000 | data\event_lv5\ev01000bc000.chr > ev01000bc000.nsbmd | null | fail | Empty geometry |
| 1903 | event_lv5 | ev01000c000 | data\event_lv5\ev01000c000.chr > ev01000c000.nsbmd | null | fail | Empty geometry |
| 1904 | event_lv5 | ev01000cc000 | data\event_lv5\ev01000cc000.chr > ev01000cc000.nsbmd | null | fail | Empty geometry |
| 1905 | event_lv5 | ev01000dc000 | data\event_lv5\ev01000dc000.chr > ev01000dc000.nsbmd | null | fail | Empty geometry |
| 1906 | event_lv5 | ev01000ec000 | data\event_lv5\ev01000ec000.chr > ev01000ec000.nsbmd | null | fail | Empty geometry |
| 1907 | event_lv5 | ev03060c000 | data\event_lv5\ev03060c000.chr > ev03060c000.nsbmd | null | fail | Empty geometry |
| 1908 | event_lv5 | ev03170c000 | data\event_lv5\ev03170c000.chr > ev03170c000.nsbmd | null | fail | Empty geometry |
| 1909 | event_lv5 | ev03210c000 | data\event_lv5\ev03210c000.chr > ev03210c000.nsbmd | null | fail | Empty geometry |
| 1910 | event_lv5 | ev04020c000 | data\event_lv5\ev04020c000.chr > ev04020c000.nsbmd | null | fail | Empty geometry |
| 1911 | event_lv5 | ev05500c000 | data\event_lv5\ev05500c000.chr > ev05500c000.nsbmd | null | fail | Empty geometry |
| 1912 | event_lv5 | ev05500c000a | data\event_lv5\ev05500c000a.chr > ev05500c000a.nsbmd | null | fail | Empty geometry |
| 1913 | event_lv5 | ev05500c000b | data\event_lv5\ev05500c000b.chr > ev05500c000b.nsbmd | null | fail | Empty geometry |
| 1914 | event_lv5 | ev05500c000c | data\event_lv5\ev05500c000c.chr > ev05500c000c.nsbmd | null | fail | Empty geometry |
| 1915 | event_lv5 | ev05520c000 | data\event_lv5\ev05520c000.chr > ev05520c000.nsbmd | null | fail | Empty geometry |
| 1916 | event_lv5 | ev07500c000 | data\event_lv5\ev07500c000.chr > ev07500c000.nsbmd | null | fail | Empty geometry |
| 1917 | event_lv5 | ev07510c000 | data\event_lv5\ev07510c000.chr > ev07510c000.nsbmd | null | fail | Empty geometry |
| 1918 | event_lv5 | ev13540c000 | data\event_lv5\ev13540c000.chr > ev13540c000.nsbmd | null | fail | Empty geometry |
| 1919 | event_lv5 | ev14510c000 | data\event_lv5\ev14510c000.chr > ev14510c000.nsbmd | null | fail | Empty geometry |
| 1920 | event_lv5 | ev14520c000 | data\event_lv5\ev14520c000.chr > ev14520c000.nsbmd | null | fail | Empty geometry |
| 1921 | event_lv5 | ev14520c000b | data\event_lv5\ev14520c000b.chr > ev14520c000b.nsbmd | null | fail | Empty geometry |
| 1922 | event_lv5 | ev14540c000 | data\event_lv5\ev14540c000.chr > ev14540c000.nsbmd | null | fail | Empty geometry |
| 1923 | event_lv5 | ev15500c000 | data\event_lv5\ev15500c000.chr > ev15500c000.nsbmd | null | fail | Empty geometry |
| 1925 | event_lv5 | ev18000c000 | data\event_lv5\ev18000c000.chr > ev18000c000.nsbmd | null | fail | Empty geometry |
| 1926 | event_lv5 | ev18000c000c | data\event_lv5\ev18000c000c.chr > ev18000c000c.nsbmd | null | fail | Empty geometry |
| 1927 | event_lv5 | ev18000c000d | data\event_lv5\ev18000c000d.chr > ev18000c000d.nsbmd | null | fail | Empty geometry |
| 1928 | event_lv5 | ev18000c000x | data\event_lv5\ev18000c000x.chr > ev18000c000x.nsbmd | null | fail | Empty geometry |
| 1929 | event_lv5 | ev21592c000 | data\event_lv5\ev21592c000.chr > ev21592c000.nsbmd | null | fail | Empty geometry |
| 1931 | event_lv5 | ev29515c000 | data\event_lv5\ev29515c000.chr > ev29515c000.nsbmd | null | fail | Empty geometry |
| 1932 | event_lv5 | ev29518c000 | data\event_lv5\ev29518c000.chr > ev29518c000.nsbmd | null | fail | Empty geometry |
| 2816 | map | C01I00 | data\map\C01I00.chr > C01I00.nsbmd | null | fail | Empty geometry |
| 2948 | map | C02I00 | data\map\C02I00.chr > C02I00.nsbmd | null | fail | Empty geometry |
| 3070 | map | C04I00 | data\map\C04I00.chr > C04I00.nsbmd | null | fail | Empty geometry |
| 3392 | map | D12I00 | data\map\D12I00.chr > D12I00.nsbmd | null | fail | Empty geometry |
| 3722 | map | F06M0000 | data\map\F06.amdj > F06M0000.nsbmd > decoded.nsbmd | null | fail | Empty geometry |
| 3773 | map | F07M5200 | data\map\F07.amdj > F07M5200.nsbmd > decoded.nsbmd | null | fail | Empty geometry |
| 4424 | map | M01I00 | data\map\M01I00.chr > M01I00.nsbmd | null | fail | Empty geometry |
| 4506 | map | M02I00 | data\map\M02I00.chr > M02I00.nsbmd | null | fail | Empty geometry |
| 4576 | map | M03I00 | data\map\M03I00.chr > M03I00.nsbmd | null | fail | Empty geometry |
| 4677 | map | M05I00 | data\map\M05I00.chr > M05I00.nsbmd | null | fail | Empty geometry |
| 4708 | map | M07I00 | data\map\M07I00.chr > M07I00.nsbmd | null | fail | Empty geometry |
| 4739 | map | M08I00 | data\map\M08I00.chr > M08I00.nsbmd | null | fail | Empty geometry |
| 4794 | map | M09I00 | data\map\M09I00.chr > M09I00.nsbmd | null | fail | Empty geometry |
| 4911 | map | M10I00 | data\map\M10I00.chr > M10I00.nsbmd | null | fail | Empty geometry |
| 4955 | map | M11I00 | data\map\M11I00.chr > M11I00.nsbmd | null | fail | Empty geometry |
| 5038 | map | M12I00 | data\map\M12I00.chr > M12I00.nsbmd | null | fail | Empty geometry |
| 5104 | map | M13I00 | data\map\M13I00.chr > M13I00.nsbmd | null | fail | Empty geometry |
| 5662 | map | T01I00 | data\map\T01I00.chr > T01I00.nsbmd | null | fail | Empty geometry |
| 5734 | map | T02I00 | data\map\T02I00.chr > T02I00.nsbmd | null | fail | Empty geometry |
| 5873 | map | X02I00 | data\map\X02I00.chr > X02I00.nsbmd | null | fail | Empty geometry |
| 6209 | map | Z02MO01A | data\map\Z02M01.amdj > Z02MO01A.nsbmd > decoded.nsbmd | null | fail | Empty geometry |
| 6284 | pack_lv5 | mp0200sc | data\pack_lv5\chara_mp.gp2 > mp0200sc.chr > mp0200sc.nsbmd | null | fail | Empty geometry |
| 6285 | pack_lv5 | mp0200sp | data\pack_lv5\chara_mp.gp2 > mp0200sp.chr > mp0200sp.nsbmd | null | fail | Empty geometry |
| 6286 | pack_lv5 | mp0208bw | data\pack_lv5\chara_mp.gp2 > mp0208bw.chr > mp0208bw.nsbmd | null | fail | Empty geometry |
