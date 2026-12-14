# Evidence contracts for the two unnamed sets

Date: 2026-12-13. Branch `phase0/a2-reconcile`, start commit `3e55abc`, integration head read at
`ce66d8c`. ROM `a5bbe96f…599b32` (YDQE, USA, En/Fr/Es, 268,435,456 bytes).

Two sets in `resource-failures.csv` and `resource-regressions.csv` cannot be named from a run today.
This note states what a run must write so that each set can be named from evidence next time. It asks
for no run and changes no production file.

## 1. Per-row failure file for the export volumes

Owner: the agent who owns the export volume (`Program.cs` on `v1/04-shell`). Today the sprite volume
prints `1,369 exported, 12 refused` and writes no record of which 12. The same gap applies to any
volume that reports a refusal count.

The volume must write one file per run, `failures.csv`, beside its own output folder, with one row per
refused row and these fields, in this order:

| Field | Meaning | Example |
| --- | --- | --- |
| `run_id` | the run's own identifier, the same string the log prints | `sprite-2026-12-13T14:02:11Z` |
| `volume` | which export volume wrote the row | `sprite` |
| `row_index` | the row's position in the volume's own list, from 0 | `1042` |
| `catalog_id` | the catalog row id the volume read | `a001402` |
| `source` | the catalog `Source` string, container and member, exactly as the row holds it | `data\ani\sg.gp2 > sg12_en.spr` |
| `source_path` | the file the volume opened, absolute or workspace-relative | `TEXTURE_EXPORT\assets\a001402\export\sg12_en.spr` |
| `ancestry` | the container chain, outermost first, ` > ` between parts; empty for a loose file | `data\ani\sg.gp2 > sg12_en.spr` |
| `sha256` | SHA-256 of the bytes the volume read, lowercase hex, 64 characters | `3ef0987b…9cd6e2` |
| `bytes` | the byte count of those bytes | `782` |
| `refusal_code` | a short stable token for the rule that refused it, no spaces | `wide-v4-no-layout-approval` |
| `refusal_text` | the sentence the reader returned, verbatim | `Wide version-4 sprite selectors >=5 require exact-source caller layout approval.` |
| `stage` | where the refusal happened: `open`, `decode`, `render`, `write` | `decode` |

Rules for the file:

1. One row per refused row. A row that is exported writes no row here.
2. The three outcomes must add up: `exported + refused + skipped = rows offered`, and the log prints
   all three. A row the volume never offered is `skipped` with its own `refusal_code`
   (`not-offered`), so a skip can never hide inside the refusal count.
3. `sha256` is the hash of the bytes actually read, not of the file on disk, so a stale copy is
   visible.
4. The file is written even when the count is zero: a header-only file proves the run looked.
5. The file is not committed. It is a run artifact; this note is the contract.

With that file, the 12 wide version-4 rows become nameable, and so does any future refusal set.

## 2. Capture condition for the BCFG shortfall

Owner: the preparation pipeline (`Prepare-DqixWorkspace.ps1` and its stages). The 1,009 `.bcfg`
occurrences belong to build `b-251d452f2153`, which no longer exists, so they stay BLOCKED.

A fresh preparation build settles it once if the texture export stage writes, for every occurrence it
considers, one row in `TEXTURE_EXPORT/files.csv` with these fields already present: `Id`, `Parent`,
`Source`, `Path`, `Extension`, `Bytes`, `SHA256`, `Status`, `Detail`. The missing part is the decision,
so the stage must also write:

| Field | Meaning |
| --- | --- |
| `Written` | `true` when the bytes were written to disk, `false` when they were not |
| `SkipReason` | when `Written` is `false`: `not-requested`, `duplicate-content`, `container-refused`, `size-limit` or `error`; empty when written |
| `WrittenPath` | the path written, empty when not written |
| `WrittenSHA256` | SHA-256 of the file on disk after the write, so a short write is visible |

The condition that proves the run was complete, and that a later reader can check without trusting a
log line:

1. `files.csv` row count equals the count the stage prints, and the stage prints it as
   `considered = written + skipped`, with the two parts named.
2. Every row with `Written = true` has a file at `WrittenPath` whose SHA-256 equals `WrittenSHA256`,
   and `WrittenSHA256` equals `SHA256` (the source bytes).
3. Every row with `Written = false` names a `SkipReason` from the list above; no row has an empty
   reason and no file.
4. The stage receipt records the row count, the written count, the skipped count and the SHA-256 of
   `files.csv` itself, so a reused stage can be compared with a fresh one.
5. The receipt is present and verified for the stage folder. A reused stage without a receipt is not
   evidence (this is the defect recorded in `docs/release/INTEGRATION_LEDGER.md` section 12).

When such a build exists, the 1,009 can be named by joining the old row set to the new one on
`Source` and `SHA256`, and each missing entry gets one of the three causes: never written, written
under another name, or never requested.

## 3. What this note does not do

It does not ask for a preparation run, does not change a stage, and does not move either set out of
BLOCKED or UNTESTED. It only fixes the shape of the evidence that would settle them.
