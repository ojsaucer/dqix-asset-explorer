# Font/symbol preparation and release integration — 2026-10-21

Development verification, not release approval. No commit, upload, or publication.

## Implemented

- ROM preparation generates fonts and candidate-only symbols in separate,
  cancellation-monitored child processes before the texture pipeline.
- Both stages use ROM/application-bound exact-file-set SHA256 receipts. Interrupted
  output is retained; resume verifies content instead of accepting directory presence.
- The checkpoint pins both stage receipts, both manifests, and the original ROM
  extraction receipt. Native source hashes must match that extraction receipt.
  A self-consistent regenerated package over changed extracted bytes is rejected.
- Initializer/launcher validation verifies both packages, their sources and images;
  the actual form receives the same font/symbol pins. No private-package discovery
  or copying is introduced. Conflicting symbol CLI overrides fail even headlessly.
- The allowlist ships producer/helper code only. Legacy checkpoints without resource
  bindings retain the older optional behavior, not a silently upgraded trust model.
- Fixed a producer/export integration defect: symbol `ConsumerProof` must be JSON,
  because the existing exporter deserializes it into bound context metadata. Candidate
  metadata now describes a source-bound recipe rather than incorrectly describing
  every menu preview as an encoded NCER palette bank.

## Evidence completed

- `font-symbol-public-readiness-final.log`: **20/20 ROM-free suites PASS**.
  The separately strengthened preparation suite subsequently passed **24 checks**,
  including actual child success/nonzero exit, output capture and prompt cancellation.
- `Test-DqixResourcePackages.ps1`: **13 checks PASS**, covering foreign ROMs,
  wrong pins, original extraction substitution, edited receipts/sources, extra files,
  self-consistent post-extraction source changes, cancellation and relative relocation.
- `font-symbol-checkpoint-final.log`: **53 checkpoint integrity checks PASS**.
- Binary bundle `%LOCALAPPDATA%\Temp\opencode\rf-56097d91`: 98 runtime source/notice
  files plus the pinned licensed Apicula executable, 99 hashed manifest entries,
  100 files including `release-manifest.json`; no game imagery or private packages.
  Release manifest SHA256:
  `82F61FD7F175C450A3EF09EAB5231BEAD9AA33D292D0110ED3FD6FB2B7548C96`.
- `Test-DqixPreparedResourceIntegration.ps1` against that bundle:
  `%LOCALAPPDATA%\Temp\opencode\ri-dbe7d753\evidence.json`, **5 main checks plus
  8 actual-control checks PASS**. Both producers run using copied real extracted
  resources; the catalog and ROM identity are intentionally synthetic. Actual packaged
  launcher reports 539 font / 53 symbol entries. The real main form opens, Fonts and
  Symbols navigate, previews render, and both export paths succeed. Symbol status
  explicitly says its palette is not admitted. Foreign symbol override and native
  source tampering fail closed. All original application hashes and the exact bundle
  file set remain intact after generation/testing.
- Earlier fixture attempts failed on a missing Evidence field, a synthetic PNG
  incorrectly labelled as a sprite, and test setup for saved selections. Those are
  not counted as passes. The symbol JSON export defect above was an actual producer
  defect and was corrected before the final bundle/probe.

Logs named above are local under `%LOCALAPPDATA%\Temp\opencode`; do not upload
unreviewed logs or probe folders, which contain paths and locally derived game data.

## Full clean-room run

- The initial `font-symbol-cleanroom.log` run was explicitly interrupted when the
  extraction-receipt binding was strengthened. Its retained outputs are not a pass.
- **Completed 2026-10-22:** `font-symbol-cleanroom-final.log` reports **passed** for
  the uninterrupted strengthened-code run at
  `%LOCALAPPDATA%\DqixViewerValidation\dc-e8bffbd8`.
  Fresh preparation produced **15,961 canonical assets / 20,954 occurrences**.
  The actual packaged launcher passed, including **1,446 sprite sources, 268 maps,
  539 font entries and 53 symbol identities**. Both ROM resource bindings validated;
  `GameAssetsPublished=false`.
- Its app release manifest is exactly the independently probed bundle above:
  `82F61FD7F175C450A3EF09EAB5231BEAD9AA33D292D0110ED3FD6FB2B7548C96`.
  Checkpoint SHA256:
  `C1BCDA11308A75E366A118483B0DD614EDE2482F6CAB4E5A701AC97085A9A86D`.
  Font manifest SHA256:
  `401C1F5D609001236AFD7F89F98B7B6B82327F53F39F6F6B5A8B7D728740C982`.
  Symbol manifest SHA256:
  `5C9FCB858CDD0DA43A11FBADE20B1D0146F49DE40BA85D913B87209A0E3AA491`.
  This establishes cold preparation plus packaged launcher/resource acceptance,
  not new manual visual/DPI, performance-budget or runtime-palette proof.

## Still pending

Updated 2026-10-22: see `../RELEASE-GATES-2026-10-22.md`. Final-byte performance now
passes all configured budgets; the owner packet is ready and original-ROM static
palette anchors replay for 21 contexts, without authorizing game-color admission.

- Owner visual/keyboard/DPI acceptance, not replaced by the successful clean-room,
  performance run or automated form probes.
- **Runtime palette proof:** the producer intentionally emits only candidate contexts.
  Historical evidence established 13 main-menu contexts and eight bounded battle
  status contexts, but its proof drivers depend on private work trees, private
  instruction/consumer tables, and a pinned decomp checkout. Those dependencies were
  inspected, not copied or executed as public first-run tooling. A public local
  verifier must reproduce the loader/upload/engine/override chain from original ROM
  code and resource identities before any of those contexts can be promoted. Static
  context boundaries, later palette writes, blending/fades and dynamic HP overrides
  must remain explicit. Pixel equality alone is not consumer binding or semantics.
- Final release version/tag/notes and publication review. Existing frozen candidates
  and previous manual results do not cover these new source bytes.
