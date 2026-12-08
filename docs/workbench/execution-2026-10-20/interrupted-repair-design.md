# Interrupted repair recovery — proposed, not implemented

Read-only subagent review, continued integration session. This is a design
handback, not evidence of crash-safe repair or authorization for ROM preparation.

## Current limitation

Per-file replacement and caught-exception rollback do not make the seven-file
repair crash-atomic. Termination after checkpoint replacement can leave the old
pointer bound to old bytes. Do not claim power-loss or interruption acceptance.

## Minimal recovery protocol

- Publish a complete immutable scope-local journal before the first replacement;
  retain original backups outside receipt-managed stages. Construct every final
  replacement first, including receipts and the pointer.
- Record schema/kind, transaction/ROM identity, safe scope-relative target and
  backup paths, and original/intended SHA256 and lengths for every file.
- Serialize cooperating writers and recheck pending state after acquiring the
  exclusion mechanism. A pending journal blocks all ordinary apply operations.
- Replace files atomically, pointer last; verify all intended bytes and semantics
  before removing the active journal. Keep retained backups.
- Provide read-only recovery planning and separately explicit rollback apply.
  Recovery restores originals, not roll-forward/resume. Never mutate during plan.

## Recovery validation before any write

- Bind ROM identity independently to the scope and `rom-identity.json`.
- Reject rooted/traversal/device/ADS paths, links and reparse ancestors,
  duplicate/overlapping target and backup paths, and arbitrary scope-local files.
  Allow only the known pointer, selected checkpoint, map indexes and receipts.
- Verify every backup against its original hash and length. Every current target
  must equal either its original or intended bytes; a third state or missing file
  refuses the entire recovery without writes.
- Validate the intended replacements' semantic relationship to the originals;
  hashes inside an editable journal are not authentication.
- Restore changed targets in reverse order, verify all originals, then remove
  only the journal. Failed or interrupted recovery retains journal and backups
  and must be safely repeatable.

## Pending-state readers

Add a shared read-only guard to `DqixWorkspace.ps1` and use it before normal
pointer/checkpoint interpretation in `Read-DqixPreparedWorkspace`,
`Find-DqixCheckpoint`, `Get-DqixPreparedWorkspaceStatus`, and ordinary repair.
Explicit-checkpoint startup in `Start-DqixTextureViewer.ps1` also needs the guard
using physical managed-scope ancestry, not recorded absolute data paths. Pending
state must terminate discovery rather than initiate preparation or ordinary repair.
Internal verification needs a narrowly scoped transaction-aware path, not a public
ignore-journal switch.

## Required synthetic proof

Interrupt a child process before/after every replacement, after journal publish,
during recovery, and after verification before journal removal. Verify byte-exact
rollback, retained backups, repeated recovery, no-write plans, third-state and
backup tamper refusal, malformed/outside/reparse journals, and concurrent apply.
Do not infer power-loss/exFAT behavior from these tests.
