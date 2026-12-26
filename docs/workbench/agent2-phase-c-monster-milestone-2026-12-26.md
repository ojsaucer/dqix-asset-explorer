# Phase C milestone: verified monster names, sorting/filtering and related navigation, 2026-12-26

Status: implemented and verified headlessly on the ROM-free fixture and on the real semantic index
in the a2 workspace; manual GUI review is pending Jay's screen.

## What changed

- Merged Agent 1 `work/agent1-semantic-index-2026-12-26` (`1720bcc`) into the work branch by fast-forward. No Agent 1 file was rejected.
- `src/DqixDesktop/Data/DqixSemanticIndex.cs`: reader for `SEMANTIC_INDEX\semantic-index.json`
  with the `complete` manifest gate (Kind/SchemaVersion/Status/RomSHA256/Output SHA-256 and bytes),
  statuses loaded/missing/incomplete/stale/unsupported, technical-filename fallback, verified-name
  display modes and the pure `DqixMonsterBrowserModel` (13 sort fields asc/desc, numeric natural
  order, missing-last, secondary internal number then entity id, filter expressions N, a..b,
  >=N, <=N, >N, <N, =N, whole filtered set sorted before paging). `MonsterListNumbers` stays a
  separate list labelled NOT bestiary order; `RenderingSupport`/`ExportSupport` stay unknown.
- `src/DqixDesktop/Shell/DqixMonsterPage.cs`: new Monsters page (search, language, three name
  display modes, filter, sort, reset, 100-row paging, details, related-resource list, open in
  existing viewer, Back to previous selection, keyboard handlers).
- `src/DqixDesktop/Shell/AllFilesPage.cs`: row naming in three modes (default Both, friendly name
  first), no friendly name keeps the old technical row text, lazy index load with the inventory,
  search text extended with linked monster names/ids/model code for model, embedded texture,
  animation and package rows.
- `src/DqixDesktop/DqixTextureViewer.cs`: Monsters tab appended last (existing indices unchanged),
  File menu entry "Monsters", heading button "Back to Monsters", related items opened through the
  existing `OpenMember` dispatch.
- Registration: release allowlist, file owners, compile helper lists, preparation application
  files, semantic generator named analysis-only in release safety, test registry and readiness
  list, pipeline gate suite pin 151 -> 153, helper-drift record for `DqixTextureViewer.cs`.

## Evidence

- `scripts/Test-DqixMonsterSemanticViews.ps1`: PASS 123 synthetic checks (ROM-free gate default);
  PASS 133 checks with `-Workspace <a2 prepared build>` including real index: 438 entities, 437
  named entities across five languages, `monster:0900` -> `z060c.nsbmd` in every display mode,
  `monster:0001` -> `slime` [model code z000a], inferred animation links, unknown support fields.
- `scripts/Test-DqixSemanticIndex.ps1`: gate default PASS 8 manifest-gate checks; real workspace
  `-ExistingOnly` PASS (438 entities, 2185 verified names) and generator mode PASS earlier.
- Known gap: the a2 prepared build has no `UNIVERSAL_INVENTORY\universal-inventory.json`; the
  generator needs `-InventoryPath`, and the All Files page falls back to "missing" for the
  inventory while the Monsters tab still reads the semantic index from the prepared build.
