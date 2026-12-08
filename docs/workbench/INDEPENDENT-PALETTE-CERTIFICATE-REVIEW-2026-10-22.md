# Independent palette certificate review — 2026-10-22

**Reviewer:** independent (not the implementation author)
**Scope:** metadata-only. No ROM bytes, images, or private proof artifacts included.
**Files reviewed:** `DqixSymbolNativeAudit.cs`, `Test-DqixSymbolNativeAudit.ps1`,
`docs/workbench/WORKER-RELEASE-EXECUTION-PLAN-2026-10-22.md` (sections 2 and 3).

## Reviewed certificate identity

- ROM SHA256: `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
- Certificate kind: `dqix-reviewed-static-palette-chain-audit`
- Schema/Certificate version: 1
- Status: `native-anchor-replay-passed`
- Release gate status: `independent-chain-review-required`
- `GameColorAdmissionAuthorized`: false
- `RuntimeObserved`: false
- Context count: 21 (13 main-menu + 8 battle)

## Verdict per context

The current certificate is an exact native-byte/branch/table/palette replay of a prior
bounded interpretation. It does **not** yet provide the complete consumer-chain proof
required by plan sections 2.2–2.4. Therefore none of the 21 contexts is justified as a
"bounded static loaded-context palette" by the current certificate.

| # | Entry ID | Engine | Cell/Bank | Verdict |
|---|----------|--------|-----------|---------|
| 1 | windata3-v000 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 2 | windata3-v001 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 3 | windata3-v002 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 4 | windata3-v003 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 5 | windata3-v004 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 6 | windata3-v005 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 7 | windata3-v006 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 8 | windata3-v007 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 9 | windata3-v008 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 10 | windata3-v009 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 11 | windata3-v010 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 12 | windata3-v011 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 13 | windata3-v012 | main | cell 42 / bank 7 | Not justified (candidate-only) |
| 14 | obj-bt3-en-cell021 | sub | cell 21 / bank 11–15 | Not justified (candidate-only) |
| 15 | obj-bt3-en-cell022 | sub | cell 22 / bank 11–15 | Not justified (candidate-only) |
| 16 | obj-bt3-en-cell023 | sub | cell 23 / bank 11–15 | Not justified (candidate-only) |
| 17 | obj-bt3-en-cell024 | sub | cell 24 / bank 11–15 | Not justified (candidate-only) |
| 18 | obj-bt3-en-cell026 | sub | cell 26 / bank 11–15 | Not justified (candidate-only) |
| 19 | obj-bt3-en-cell027 | sub | cell 27 / bank 11–15 | Not justified (candidate-only) |
| 20 | obj-bt3-en-cell028 | sub | cell 28 / bank 11–15 | Not justified (candidate-only) |
| 21 | obj-bt3-en-cell029 | sub | cell 29 / bank 11–15 | Not justified (candidate-only) |

## Gaps blocking justification

1. **Full temporal write inventory (main + battle):** The certificate states boundaries but does
   not independently enumerate all later writes/fades/blending/sub-engine paths that could
   alter the loaded palette. Boundary claims are asserted, not proven.
2. **Helper non-aliasing:** Helpers `0x0205AED0`, `0x0205AF38` and their callees are only
   checked by entry words; full aliasing/write analysis for selected records is missing.
   The signed override path (`0x0205AD58` load, `0x0205AD80/84` bypass, `0x0205AD98–ADA4`
   writes) is not yet shown to be free of intervening aliasing calls.
3. **Renderer/engine ownership:** Main-menu renderer creation (`0x0215624C`), skill-menu
   handoff (`0x02168D54`), and battle overlay0 state4 / parent `+0x11C` / sub-engine
   flag `+0x50` are checked only by entry words; ownership and dispatch are not fully
   established. Engine identity is inferred partly from context text.
4. **PLTT/PCMP destinations:** The complete transfer paths (selected stored palette slot,
   format, upload base, PCMP logical bank, exact destination words) are not independently
   verified; only selected branch identities are replayed. Battle bank byte ranges
   (bank11–15) and excluded bank14 are not yet fully established.
5. **Draw reachability:** NCER cell42 mapping/selector/attr2 retention under signed
   override `-1`, battle `+0x22`/`+0x26` handling with `+0x25` remaining `-1`, cell31
   alternate path, and post-upload patch execution order are not fully proven. Source-slot
   identity checks do not establish vocation/battle semantic names or actual gameplay
   reachability.
6. **Mutation coverage:** Tests cover unreviewed ROM and tampered ARM9 bytes only; per-range,
   per-literal, per-call-target, per-table-entry, per-PLTT/PCMP-slot, per-NCER-field, and
   per-write-interval mutations are not yet implemented.

## Decompilation corroboration (research only, not runtime dependency)

- `func_0205ac40` confirms attr2 is only overwritten when the signed palette field is
  >= 0; for the reviewed contexts (palette = -1) NCER attr2 survives OAM construction.
- `WrapAddByteField0x22` (`0x0205AED0`) writes only offset +0x22 (store at `0x0205AF04` =
  `E5C5E022`); `SetBitfieldStoreBytes0205af38` (`0x0205AF38`) writes only +0x23/+0x24
  (stores at `0x0205AF74`/`78` = `05C65023`/`05C64024`). Neither touches +0x25.
- `func_ov013_02185cc0` confirms main icon pair {42,5}: tile source `40+4*v`, 128 bytes,
  destination `selector*32` (219*32=7008).
- `SetupChunksAndDispatch_0205ab78` confirms mode = (byte50==0)?1:2, so battle uses tier 2
  (sub) upload path.
- `func_020b08b8` confirms PCMP-driven upload to `base + src` with size 0x20 (standard)
  for non-extended palettes.

## Conclusion

No promotion is authorized. All 21 contexts remain candidate-only. `RuntimeObserved`
remains false. `GameColorAdmissionAuthorized` remains false. Any promotion requires
completion of the gaps above, a fresh independent review of the completed implementation,
and explicit owner authorization. Bank14/cell25 and dynamic HP contexts remain excluded.