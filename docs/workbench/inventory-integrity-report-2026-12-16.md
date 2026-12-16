# Inventory integrity report, 2026-12-16

Branch `v1/17-allfiles-routing-audit`. Input:
`C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`; 104,031 rows; ROM bytes 268,435,456).
Reference workspace checked read-only: `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658`.

## Result

**PASS with 0 blocking integrity defects.** All 104,031 rows have a unique identity and usable metadata. Two filename quirks and two metadata observations are documented below; none breaks identity, routing or extraction.

## Identity and metadata checks (all 104,031 rows)

| Check | Result |
| --- | ---: |
| Rows | 104,031 |
| Unique `ResourceId` | 104,031 (0 duplicates) |
| Duplicate `(ParentResourceId, OriginalPath)` keys | 0 keys / 0 rows |
| Empty required fields (`ResourceId`, `OriginalFilename`, `OriginalPath`, `SourceContainer`, `ResourceCategory`, `DetectedFormat`) | 0 |
| Invalid `Offset`, `Size`, `Depth` or `ChildCount` | 0 |
| Invalid `SHA256` format (non-empty values) | 0 |
| Missing `ParentResourceId` target | 0 |
| `ChildCount` mismatch with actual children | 0 |
| Member without parent / non-member with parent | 0 |
| Member `ResourceId` not prefixed by parent ID + `!` | 0 |
| Member path not prefixed by `SourceContainer!` | 0 |
| Root (`rom`/`region`/`gap`) with non-zero depth or parent | 0 |
| ROM or gap row past `Rom.Bytes` | 0 |
| Categories matching `Summary.Categories` | 27 / 27 (0 mismatch) |
| Category-format groups | 53 (sum 104,031) |
| Refused row without `ParseMessage` | 0 |
| Parsed/validated row with `DetectionConfidence=none` | 0 |
| `DuplicateOf` missing target or self-reference | 0 |

## Layer, status and extraction breakdown

| Field | Values |
| --- | --- |
| Layer | rom 7,516; member 89,044; region 8; gap 7,463 |
| ParsingStatus | not-attempted 64,955; parsed 8,193; validated 30,574; refused 309 |
| IdentificationStatus | identified 34,650; probable 60,807; unknown 8,574 |
| DetectionConfidence | confirmed 34,650; probable 60,807; none 8,070; wrapper-only 504 |
| ExtractionAvailability | workspace 7,521; on-demand 96,510 |

## Workspace file verification (7,521 workspace rows)

| Check | Result |
| --- | ---: |
| Workspace rows checked | 7,521 |
| File exists at `WorkspacePath` | 7,521 / 7,521 |
| File size equals row `Size` | 7,521 / 7,521 |
| File SHA-256 equals row `SHA256` | 7,521 / 7,521 |
| Missing files / bad hashes / size mismatches | 0 / 0 / 0 |

All 7,521 workspace files were read and hashed during this audit; the workspace was not modified.

## Refused rows (309)

| Category / format / layer | Rows | Route handling |
| --- | ---: | --- |
| script / BMMP / member | 283 | Routes to Scripts; v1/14 headless probe parsed 283/283 after LZ10 wrapper decode |
| script / BMED / member | 12 | Routes to Scripts; v1/14 headless probe parsed 12/12 |
| script / DAT / member | 13 | Named no-panel refusal; exact inventory `ParseMessage` kept (`p_50x.dat` is not a tagged table) |
| sound-defines / SADL / rom | 1 | Named no-panel refusal; exact inventory `ParseMessage` kept |
| **Total** | **309** | 295 routed to Scripts (headless-proven); 14 named no-panel refusals |

## Metadata observations (not integrity failures)

1. **Compressed-parent member offsets (1,609 rows).** For members whose parent has `DecompressedSize > Size` (LZ-compressed container), `Offset + Size` exceeds the parent's raw `Size` but is within `DecompressedSize` for all 1,609 rows: GPC1->NARC 4, NARC->BMD0 600, NARC->BCA0 647, NARC->BCFG 283, NARC->BMA0 46, NARC->BTA0 29. Offsets are in the parent's decompressed space; 0 violations.
2. **Uncompressed GPC2 member sizes (2,842 rows).** For members under uncompressed GPC2 parents, `Offset + Size` exceeds the parent's `Size` because the member `Size` is its decompressed length. Using the stored span (`CompressedSize` when `0 <= CompressedSize <= Size`, else `Size`), `Offset + stored span <= parent.Size` for all 2,842 rows (0 violations). Largest groups: GPC2->DQIX-text-table 1,844, GPC2->SB2 687, GPC2->NAT 140, GPC2->PAC 75, GPC2->unknown 50, GPC2->SPR 25, GPC2->NARC 11, GPC2->LI5 4, plus 6 single rows.
3. **`CompressedSize > Size` (32 rows).** All are `text`/NAT rows (for example `bstr500_es.nat`: `Size=63`, `CompressedSize=67`, `DecompressedSize=63`). Values are internally consistent and the rows route to Text; recorded as an inventory quirk, not a failure.
4. **`!` in member filenames (2 rows).** `fat:1475!13` `data/data/bin/btarc.nsarc!bt_combo_!_1.spr` and `fat:1475!14` `...!bt_combo_!_2.spr` contain `!` in the filename. `ResourceId` and `OriginalPath` are unique; the only effect is display/path-splitting ambiguity for tools that split on `!`. No duplicate IDs or paths result.

## Conclusion

- Identity and metadata are valid for all 104,031 rows; no missing or wrong required fields were found.
- All 7,521 workspace-backed rows match their workspace file size and SHA-256.
- No inventory changes were made in this branch.
