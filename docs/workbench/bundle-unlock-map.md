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

First step, already gated: `Test-DqixSoundInventoryEvidence.ps1 -BundlePath
<bundle> -ReceiptPath <new>.json [-ExpectationsPath <declared.json>]`. It reads
the SDAT rows from `UNPACKED-listing.csv`, parses each archive it can find with
the existing `DqixAudioInventoryScanner` (no second parser), and reports per
archive the entries per signature and the byte span each signature accounts for
(a span measured to the next signature, labelled a span rather than a declared
length). Archives declared but not shipped are reported as not-present and
counted. With an expectations file every declared count is compared with the
parse and a disagreement refuses, naming the archive and the signature.

**4. P2-05 models, P2-07 maps, P2-06 graphics fidelity.** Each starts with its
inventory rows (signatures, area resources, palette/context evidence) and only
then touches conversion. P2-06 also depends on the checkpoint identity rows, so
it inherits P1-01's reconciliation.

First step for P2-05, already gated: `Test-DqixModelInventoryEvidence.ps1
-BundlePath <bundle> -ReceiptPath <new>.json`. It reads the `BMD0`/`BTX0` rows
from `TEXTURE_EXPORT/files.csv`, reconciles each against the `UNPACKED` listing
that declares the file set, groups them by container directory, reports how many
models have a texture beside them and which do not, compares the declared length
with the recorded byte count, and - when the file itself is shipped - reads its
magic after `DqixLzDecompressor` has decoded an LZ10 file, refusing a magic that
disagrees with the record. Rows the listing never declares are refusals; listing
rows the pass never recorded are reported as a coverage number.

First step for P2-07, already gated: `Test-DqixAreaResourceInventory.ps1
-BundlePath <bundle> -ReceiptPath <new>.json`. It reconciles the build's own map
inventory (`TEXTURE_MAPS\obg-sources.csv` plus its `summary.json` declaration
kind and source count) against `TEXTURE_2D\files.csv` and `UNPACKED-listing.csv`:
the summary's `InventorySHA256` must be the shipped inventory's hash, every
source's hash must equal the texture pass's recorded hash for that file, and every
length must match the listing. Each is a refusal. Reported as numbers: the OBG
count, the map keys they cover, sources per family, and the map keys with no model
beside them. Map keys are labelled from the file name; the build's `g<group>r<key>`
scene folders need the ROM-derived area scene analysis and are not claimed here.

First step for P2-06, already gated: `Test-DqixGraphicsFidelityInventory.ps1
-BundlePath <bundle> -ReceiptPath <new>.json`. It takes the checkpoint's identity
rows as given and asks whether they, the library summary's declared counts and the
texture pass's record still describe the same set: declared `CanonicalAssets`,
`Occurrences` and `ExactDuplicatesMerged` against the rows present, every
occurrence's asset against the canonical assets, each asset's recorded
`OccurrenceCount` against what names it, and every occurrence's source against
`TEXTURE_EXPORT/files.csv` by name and SHA256. Reported as evidence: canonical
assets by the source member's signature, the distinct `Palette` values with the
count that is empty, and assets whose image path is empty - findings, not
refusals.

First step for P2-08, already gated: `Test-DqixExtensionBreakdown.ps1 -BundlePath
<bundle> -ReceiptPath <new>.json [-Top <n>]`. It turns the `UNPACKED` listing into
count, bytes, inspected count and largest member per extension, ordered by bytes,
and writes the whole table into the receipt so the unknown-format queue has its
starting order. Refusals: inspected counts against the pass summary's declared
`InspectedFiles`, recorded bytes against the listing lengths of the same files, an
inspected file the listing never declares, and a listing with two entries of the
same name. `checkpoint/summary.json` declares canonical asset and occurrence
counts, which are identity counts of images and not file counts, so it is read for
context and deliberately not compared with a file total.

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

## State at this commit

The ROM-free surface is exhausted for this backlog. Every suite that can run
without prepared data is written, gated and green: **109 ROM-free suites, 2074
registry checks**. What is finished:

- P1-03 in full: All Files listing, hex view with byte ranges, raw export, bounded
  batch extraction with a manifest, catalog reconciliation, all gated.
- P2-01: identity-driven export parity, sprite/frame identity derivation, and the
  refusal properties that keep a preview identity out of an asset identity.
- P3-02's synthetic half: measured export throughput with a receipt.
- The owner path: the collection block in `rom-gated-artifacts-request.md`, the
  intake acceptance check, and a fixture that runs the document's block verbatim
  so the instructions and the checker cannot drift apart. That fixture already
  found two real defects in the request itself - the manifest listing itself and a
  re-run nesting each stage directory inside itself - both fixed in the document.

**The single remaining precondition is one accepted bundle.** Everything after
this point is measurement against prepared data, and the first measurement is the
intake receipt.

### The moment the bundle arrives, in this order

1. Run the intake command from the request document. On refusal, report the named
   file and stop; nothing else happens until a clean bundle exists.
2. On acceptance, record the receipt (file count, verified count, bytes, ROM
   SHA256) as the starting measurement for every item below.
3. P1-01: run `Test-DqixRomInventoryReconciliation.ps1 -BundlePath <bundle>
   -ReceiptPath <new>.json`. It reconciles `UNPACKED-listing.csv` against
   `TEXTURE_EXPORT/files.csv` and `checkpoint/summary.json`, prints matched/total
   and every unmatched path with its reason, and refuses on any mismatch. Its
   assertions already run unattended on synthetic bundles in the gate, so the
   first real run is measurement rather than debugging.
4. P1-02: run `Test-DqixArchiveMemberReconciliation.ps1 -BundlePath <bundle>
   -ReceiptPath <new>.json`. It compares recorded members against the member files
   extracted under `assets\<id>\files` and `assets\<id>\export`, checks every
   duplicate's `CanonicalId` points at an extracted container with the same hash
   in one hop, lists orphan members and counts unresolved rows by the pass's own
   reason. Its assertions already run on synthetic containers in the gate.
5. P2-02 inventory, then P2-03 audio; P2-05 models; P2-07 maps; P2-06 graphics
   fidelity; P2-08 text; P2-09 the unresolved queue from step 4.
6. P3-01 relationship joins on the checkpoint identity rows.
7. P3-02's clean-room half, which needs the owner's own clean-room run.

Each step lands as its own suite: `real-checkpoint` while it needs the bundle,
promoted to gate material only if the same assertions can run unattended on
synthetic stand-ins.

## Run it as one command

The bundle steps are also available as one run, which is what to hand back:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixBundleReadiness.ps1 `
    -BundlePath <bundle> -ReceiptDirectory <new directory>
```

It runs nine steps in the order above - intake, root inventory, archive members,
sound, models, maps, graphics, extension breakdown, unknown queue - each in its
own process with the same detached bounded invocation the gate uses, and stops at
the first refusal. The refusal prints the step number, the question that step was
answering, and that step's own reason lines, then exits non-zero; the receipts
written so far stay where the verdict says they are. A passing run prints one
verdict line and writes `readiness.json` beside the step receipts.

Its own assertions run in the gate on three synthetic bundles: one all nine steps
accept, one that must refuse at the inventory step, and a path that is not a
bundle at all. So both the stopping behaviour and the reporting are measured, and
the first real run is measurement rather than debugging.
