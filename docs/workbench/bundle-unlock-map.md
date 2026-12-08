# What the bundle unlocks, and in what order

Precondition for every row: `Test-DqixOwnerBundle.ps1 -BundlePath <bundle>
-ReceiptPath <new>.json` exits 0 and writes its receipt. No row starts before
that receipt exists. If the intake refuses, nothing below runs.

The bundle contents are specified in
[`rom-gated-artifacts-request.md`](rom-gated-artifacts-request.md); section 6 of
that document is the short version for the owner.

## Order

**1. P1-01 root inventory (first).** Every later denominator - "enumerated FAT
entries / total FAT entries", "members / declared members", "unresolved bytes" -
is counted against the file set this item reconciles. Doing any other item first
would produce percentages with an unknown base.

First verification: a `real-checkpoint` suite that reads `UNPACKED-listing.csv`,
`checkpoint/summary.json` and `TEXTURE_EXPORT/files.csv`, reconciles FAT ids
against recorded rows, and reports the unmatched count with the reason for each
(unnamed, overlay, or not recorded). Measured output: matched / total, and the
list of unmatched ids. It becomes gate material only if it can run unattended on
synthetic stand-ins with the same assertions.

**2. P1-02 recursive enumeration.** Needs `TEXTURE_EXPORT/files.csv`,
`summary.json` and `conversions.csv`. First verification: per-container member
counts against the recorded rows, duplicates by occurrence path, unresolved
entries listed by reason. Independent-parser cross-check waits for a second
parser; the single-parser reconciliation is what the bundle proves now.

**3. P2-02 native SDAT inventory, then P2-03 audio.** The SDAT item is a listing
job first: every entry type, its offsets and sizes, reconciled against the
`UNPACKED` listing rows the bundle already carries. Audio preview/export is only
started after that inventory exists, because a decoder without an inventory
cannot state what it does not handle.

**4. P2-05 models, P2-07 maps, P2-06 graphics fidelity.** Each starts with its
inventory rows (signatures, area resources, palette/context evidence) and only
then touches conversion. P2-06 also depends on the checkpoint identity rows, so
it inherits P1-01's reconciliation.

**5. P2-08 text and structured data, then P2-09 unknowns.** Text formats are
unknown until the size-by-extension breakdown says which archives are worth
opening; P2-09 is the queue of what P1-02 could not classify, so it must run
after P1-02, not before.

**6. P3-01 relationships.** Runs on the checkpoint identity rows; it is a join
problem, so it is only meaningful once the identities are reconciled (P1-01).

**7. P3-02 clean room.** Needs a fresh `Test-DqixCleanRoom.ps1` receipt produced
by the owner. The synthetic half is already gated; this row is the ROM half and
stays a separate approval.

## What each artifact proves, and what it cannot

| Artifact | Proves | Cannot prove |
|---|---|---|
| `bundle-manifest.csv` | The bytes arrived unchanged | That the build was current |
| `checkpoint/summary.json` + `viewer-checkpoint.json` | Which ROM SHA256 the build came from, and that the build agreed with itself | That the ROM is a supported region |
| `checkpoint/*.csv` | Asset and occurrence identities the toolchain resolves through | That every asset was decoded |
| `TEXTURE_EXPORT/files.csv` | Which FAT rows were extracted, with signature, size and hash | Which containers were never opened |
| `UNPACKED-listing.csv` | The actual extracted file set on disk | That extraction covered every FAT entry (that is P1-01's question) |
| Stage directories | Which stages ran and what they produced | That a stage's output is semantically correct |

## Standing rules for this phase

- Numbers go in receipts; assertions are invariants (counts reconcile, hashes
  match, refusals are named). A wall-clock figure is recorded, never asserted
  beyond a pathological ceiling.
- A suite that needs the bundle stays `real-checkpoint` and out of the gate until
  it can pass unattended on synthetic stand-ins with the same assertions.
- Export semantics remain byte-exact; any change to exported bytes is a
  regression and is reverted, with the measured cause recorded here.
- Nothing from the bundle is committed. Tests take it by parameter or environment
  variable, never by a path in the repository.
