# Universal Inventory and All Files workflow, 2026-12-15

This note documents the existing Universal Inventory producer, its preparation stage and the All
Files access path. It adds no feature and makes no new capability claim. Exact accounting terms,
reconciliation identities and evidence rules are in
[resource-accounting-contract.md](../specs/resource-accounting-contract.md).

## What the inventory is

The universal inventory is a metadata record of resources discovered from the ROM and accepted
additional roots. It is written during preparation by the `inventory` stage:

- `UNIVERSAL_INVENTORY/universal-inventory.json` — one entry per discovered resource occurrence,
  with stable identity, source location, size, hash, detection, identification, extraction
  availability and container relations.
- `UNIVERSAL_INVENTORY/universal-inventory-summary.json` — schema v1 summary of totals, layers,
  unique contents, duplicates, identification classes, categories, containers, byte partition,
  workspace check and invariants.

The inventory uses the schema version recorded in `DqixUniversalInventory.SchemaVersion` (v1 at
this commit). It is produced during a fresh preparation; a workspace from an older build may not
contain it.

## Workflow

1. **Use a fresh workspace for current inventory evidence.** The accepted workspace
   `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` was built before
   the inventory stage merged and has no `UNIVERSAL_INVENTORY` folder. It remains a reference for
   older extraction data, not for inventory files.
2. **Prepare with the portable exe or current source build.** Use a read-only copy of the USA
   `YDQE` ROM and a dedicated data workspace:

   ```powershell
   DQIXAssetExplorer.exe -Prepare "D:\Games\dqix.nds" -Workspace "D:\DQIXData" -NoOpen
   ```

   On first launch the desktop app can also ask for the ROM and workspace. The ROM is never
   modified. Source-checkout preparation steps are in [README.md](../../README.md).
3. **Check the workspace status and receipts.** A complete build has `stage-inventory.json` and
   `UNIVERSAL_INVENTORY/universal-inventory-summary.json`. Use `-ValidateOnly` (and `-SelfCheck`
   for the application self-check) to inspect an existing workspace without preparing again.
4. **Open All Files.** Launch the prepared workspace:

   ```powershell
   DQIXAssetExplorer.exe -Workspace "D:\DQIXData"
   ```

   The All Files page lists every inventory entry, keeps doubtful or unknown resources visible,
   and exposes unchanged native bytes or a clear reason when bytes cannot be read or extracted.
   Use the page to inspect counts and status reasons before trusting a filtered view.

## Preparation receipt fields

Commit `6ed0f54` adds these fields to stage receipts and the preparation run/identity records:

| Field | Where | Meaning |
|---|---|---|
| `PreparationVersion` | Every newly written stage receipt; `preparation-run.json`; `preparation-identity.json` | `AssemblyInformationalVersionAttribute` of the running build, for example `1.0.0+<commit>.<full commit>` |
| `RomSHA256` | Stage receipts and records | SHA-256 of the ROM named by the run |
| `InventorySHA256` | `stage-inventory.json` | SHA-256 of `UNIVERSAL_INVENTORY/universal-inventory.json` |
| `InventorySchemaVersion` | `stage-inventory.json` | Inventory schema version (1) |
| `InventoryEntryCount` | `stage-inventory.json` | Number of entries in the inventory |
| `InventoryGenerationMilliseconds` | `stage-inventory.json` | Time spent building and writing the inventory during the stage |
| `InventorySummaryPath` | `stage-inventory.json` | `UNIVERSAL_INVENTORY/universal-inventory-summary.json` |
| `InventorySummarySHA256` | `stage-inventory.json` | SHA-256 of the summary file |

Old receipts without these fields are still readable; the new fields are written only for newly
executed stages. The baseline executable `DQIXAssetExplorer-915b7ac8ee0d.exe` was built at
`915b7ac8` before commit `6ed0f54` and does not contain these new receipt fields. The latest
executable `DQIXAssetExplorer-44ad09b6033a.exe` (pipeline `3203959894`) is built from code that
includes `6ed0f54`; its receipt fields have synthetic local test proof, not a fresh real-ROM
preparation record in this note.

Local checks at `6ed0f54` on the Windows PC `JAY`: `Test-DqixUniversalInventory.ps1` passed 1006
checks with its synthetic NDS fixture, and `Test-DqixPreparationRecovery.ps1` passed 22 checks
with a built Release DLL and a synthetic receipt fixture (synthetic data only; not real-ROM
verification; `Test-DqixPreparationRecovery.ps1` reports a skip in clean CI when the Release DLL
is absent).

## What Universal Inventory can guarantee

- Every entry in the inventory is reachable from a recorded source location: parent container,
  offset, size and container chain, with a stable occurrence identity.
- Totals and layers reconcile under the contract identities for schema v1 data: entries partition
  into ROM files, archive/container member occurrences, non-FAT regions and gaps; unique content
  hashes and duplicate occurrences/groups agree with occurrence hashes; byte partition accounts
  for ROM bytes and reports overlap.
- Unknown resources are retained instead of dropped, and refused rows stay visible with their
  reason instead of being hidden. On the canonical retail-ROM inventory (104,031 entries, 8,193
  opened containers, 0 refused containers), the five `tdata` PAC containers `fat:7514!0..4` are
  parsed as `CountOffset` containers with 17 children each; all 85 child rows are present,
  browsable and extractable. `PDR = 0` for this producer.
- Output is deterministic for the same input and schema, and synthetic tests compare output and
  identity across repeated runs (as exercised by `Test-DqixUniversalInventory.ps1`).

## What it cannot guarantee

- It is not proof that every byte of the ROM has been explored or identified. Schema v1 does not
  yet emit the contract's `PFE` (physical filesystem entries), `PDR` (partially discovered
  resources), `VSL` (valid source locations), `UnexploredBytes` or `UnexploredRegions` summary
  fields; `Summary.PartiallyDiscoveredEntries` would be a schema v2 field and is not added now.
  Raw runs, gaps, refused rows and unknown entries show why the total alone is not a completeness
  claim.
- It does not infer hidden formats from signatures, and it does not invent identities for unknown
  resources. A probable entry is not a proven resource family.
- All Files shows what the inventory discovered and lets you inspect/export original bytes. It
  does not prove that an unlisted or refused container has no children, does not repair damaged
  containers, and does not provide ROM write-back.
- Extraction availability in the inventory is separate from a workspace's current files on disk;
  the summary's workspace check records matched, mismatched, missing and unmapped files.
- Synthetic fixture success is not real-ROM verification. Real-ROM acceptance of new inventory
  files and receipts needs a fresh preparation and must be reported with the ROM hash, commit,
  hardware, method and dataset in the release records.

## Related records

- [resource-accounting-contract.md](../specs/resource-accounting-contract.md) — exact definitions
  and reconciliation identities.
- [RELEASE-EVIDENCE-CHECKLIST.md](../release/RELEASE-EVIDENCE-CHECKLIST.md) — executable, commit,
  hash, pipeline, test results and limitations.
- [BUILD-RECEIPT.md](../release/BUILD-RECEIPT.md) and [STATUS.md](../release/STATUS.md) — current
  release truth.
