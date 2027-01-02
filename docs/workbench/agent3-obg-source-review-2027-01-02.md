# OBG corpus source review (2027-01-02)

## Result

The OBG real-data corpus cannot be built from the evidence currently on this machine without treating values produced by the OBG reader under test as expected values. `scripts/regional-map-evidence/obg-source-layout-proof.csv` and the retained research preview images referenced by its `Preview` column were not found. No CSV was added and no ROM-derived bytes or images were copied into the repository. `Test-DqixObg.ps1` remains allowlisted; its 1,220 synthetic assertions are not corpus coverage.

## Search 1: prepared schema-2 workspace

Workspace checked:

`J:\dqix-fresh-prep-2027-01-01\workspace-library-fixed\a5bbe96f69256d97\b-251d452f2153-a04a772a`

The workspace has 104,031 inventory entries and 268 rows for `data\pack_lv5\minimap.gp2 > *.obg`. The original `UNPACKED\data\data\pack_lv5\minimap.gp2` is present (2,815,656 bytes, SHA-256 `7293c4b2e6a1412c2179d5a0e0dd71b7e0c47044d6d68164833075aaa1408ad4`). `TEXTURE_LIBRARY\obg-sources.csv` also has 268 rows with source identity, workspace path, source hash, dimensions, tile count and offsets. Its `PreviewPath` cells are empty and its dispositions say `source-preview-only`; it is derived inspection metadata, not an independent layout proof. The inventory identifies and hashes source files but does not state expected native layout fields. Using this OBG index or regenerating values through `DqixObg.Read` / `Get-DqixObgCandidates.ps1` would make the reader or its own derivative its oracle, so it cannot close the requested independent corpus check.

## Search 2: ROM, decomp and format research

ROM checked at `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` (268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`). The prepared workspace's `minimap.gp2` is the extracted source archive. This establishes that source bytes are available, not independent OBG layout expectations or expected rendered pixels.

Reviewed existing references before considering any new reader:

- `docs\workbench\ASSET-COVERAGE-DECOMP-RESEARCH-2026-10-22.md` and `docs\workbench\decomp-reference-index.md`: useful decomp leads for GP2/resource linkage, but no independently recorded OBG per-member layout oracle or reference images.
- `docs\workbench\DQIX-SCENE-AREA-RESEARCH.md`: identifies 244 location OBGs within the 268-source index and the map-to-area relationship; it does not record the requested per-row byte layout.
- `docs\workbench\export-full-row-manifest-2026-12-16.tsv` and its verification report: record all 268 minimap rows as render passes plus source identity/hash, output dimensions, and aggregate output metrics. They do not retain the expected OBG layout columns or the 3 PNG files required by `-RequireCorpus`.
- `tests\readers\loosebin\Test-DqixLooseBinIndependent.ps1`: independently establishes the GPC2 member census (including 268 OBG members) but its byte-level expected records concern `shipMPos.bin`, not OBG layout.
- Existing parser and source candidate generator (`src\DqixDesktop\Graphics\DqixGraphics.cs`, `scripts\Get-DqixObgCandidates.ps1`) expose the proposed layout fields, but they cannot serve as independent expected data for the same parser.

A machine search across `J:\` found no `obg-source-layout-proof.csv` or OBG-named PNG corpus. The repository has no `scripts\regional-map-evidence` directory. Earlier `TEXTURE_LIBRARY\obg-sources.csv` copies found on J: have the same derived form and empty `PreviewPath` fields; they do not supply the missing oracle or images.

## What would make the corpus real

A reviewer needs an independently sourced, reproducible record for all 268 source labels and each expected layout field, plus the three retained expected PNGs. Suitable evidence would be a reviewed independent format implementation/specification or a ROM-backed extraction/proof process that records the raw member bytes, their hashes, the byte positions/values used for each expected field, and the three reference image hashes. The proof CSV should retain those provenance fields and a receipt binding it to the ROM and extraction method. Until then, a CSV generated from the current parser, its candidate output, or its rendered previews would be circular and is not acceptable.

## Gate state

On this short-lived branch based at `9467815271ddfdc437158ffd1e14220c17e4f0ad`, `scripts\Test-DqixPublicReadiness.ps1` still has three allowlisted skips: `Test-DqixObg.ps1`, `Test-DqixOverlayEvidence.ps1`, and `Test-DqixPlayerPreviewRealSample.ps1`. This is the count in the branch's actual gate script; the separately accepted overlay change at `926bf19a` is still on its own branch and is not part of this base.
