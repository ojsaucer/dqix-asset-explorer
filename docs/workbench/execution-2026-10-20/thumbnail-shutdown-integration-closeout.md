# Thumbnail shutdown integration closeout — 2026-10-21

## Disposition

**The bounded thumbnail shutdown fix is integrated and synthetically verified.**
The original independent P2 repaint defect is closed for the reviewed model/viewer
UI-thread shutdown paths. This is not release/candidate, native-model performance,
human/DPI, forced-exit recovery, or total disk-cache boundedness acceptance.

The worker implemented the correction; the integrator did not author the lifecycle
code and independently replayed the original failure scenarios after the correction.
The requested second-agent rereview could not run because of a subscription usage
limit. Do not describe that failed agent invocation as a completed review or sign-off.

## Stable-source integration

`Test-DqixWorkbenchAcceptance.ps1`: **39/39 PASS**, exit **0**. All six snapshotted
lifecycle implementation/harness/test files were unchanged during the run and still
matched on a subsequent hash check. Retained evidence:

- `%LOCALAPPDATA%\Temp\opencode\s2ca17c\acceptance.log`
- sibling `result.json` and `source-before.json`.

The earlier 39-pass run under `hf81210` had three changed source files and remains
mixed-source evidence, not this final snapshot's acceptance.

Final additional checks, fresh PowerShell 5.1 STA processes, exit 0:

- `Test-DqixReleaseSafety.ps1`: **108 checks PASS**;
  `%LOCALAPPDATA%\Temp\opencode\thumbnail-final-release-safety.log`.
- `Test-DqixPublicReadiness.ps1`: **17/17 ROM-free suites PASS**;
  `%LOCALAPPDATA%\Temp\opencode\thumbnail-final-public-readiness.log`.

Author-side expanded shutdown regression is **63 checks**, and model thumbnails
**107 checks**; exact seven-suite commands/results/hashes remain in
`thumbnail-shutdown-fix.md` and `%LOCALAPPDATA%\Temp\opencode\p2-9a92bf`.

## Independent integrator replay of P2

The archival independent probe loads an old compiled assembly, so running it unchanged
would not test current production code. The integrator created a task-local adapted
probe that uses the current source compilation preamble only, not the author's
fixture/assertion body, then replays the original two scenarios with fixed-behavior
assertions. No production/test code was edited for the replay.

Command:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Temp\opencode\thumbnail-independent-final-20261021.ps1"
```

Result: exit **0**, **4 PASS**:

1. A real model grid seeded with a borrowed bitmap plus an unrelated blocked legacy
   list worker times out truthfully, retains the browser, and detaches the tile image.
2. The original actual private gallery `Draw` call now succeeds without a disposed
   image exception while shutdown remains incomplete.
3. An active store refuses new borrowed-image acquisitions after shutdown request.
4. After the factory exits, drain succeeds and the actual ready dictionary is empty.

All fixture gates were released and workers drained; no fixture timeout was accepted.
Evidence: `%LOCALAPPDATA%\Temp\opencode\ts-b5e795cf\independent-bitmap-result.json`,
its fresh `helpers.dll` and `source-hashes.json`; raw log at
`%LOCALAPPDATA%\Temp\opencode\thumbnail-independent-final-20261021.log`.

Source inspection confirms `DqixTileGallery.DetachImages` traverses all child
controls, not only visible galleries; viewer shutdown invokes it before any store
can release ready images, and standalone model shutdown detaches its own gallery.
`Get` returns null once shutdown is requested, preventing paint/refresh callbacks
from reacquiring released images. This preserves the UI-thread ownership contract;
the API is not a general-purpose cross-thread bitmap lease.

## Reviewed current SHA256 identities

| File | SHA256 |
| --- | --- |
| `DqixTextureViewer.cs` | `6B756F68C02315018EC3FAB13359F02705F8E73C2EAAEB43EF8FD6E78FC099BA` |
| `DqixModelPreview.cs` | `6E1DC9DF476EF01C0F0F0D1C2C0990040EBBEDBA4F192685AA84FB4AD1356428` |
| `DqixBrowserAdapter.cs` | `B380AFC1F0AE641105ED1DCDF6B50A39BDA159CC1383CD201B4EDCAA9F7B3A65` |
| `Measure-DqixCandidatePerformance.ps1` | `309BCD9173D7C99427F506522BE3D4CC58F3B7BFBA8CBFA0ACA4D8B5834FAF7D` |
| `Test-DqixThumbnailShutdown.ps1` | `D8820422C0B0D7012514756F00618E1088DDFD833D1C0E3C9537A4B8E7DF4B40` |
| `Test-DqixWorkbenchAcceptance.ps1` | `CC06B7F2A1ECF1356C08099585D213432F84AFCCE2DBDDA5448E3B9E19EDAD30` |

## Remaining work outside this fix

**Follow-up measurement completed:** the current packaged build
`human-review-20261021-123246` passed all configured existing-data performance checks.
Native-model cache warmed once then stayed stable across three post-drain warm
samples; old pending directories stayed at 45 with zero new names, and checkpoint
hash stayed unchanged. See `human-review-preparation.md` for exact identity, values
and the corrected outer inventory total calculation. This is bounded native-model
development evidence, not candidate/fresh-ROM, crash-orphan or human acceptance.

- Development-bundle native model-thumbnail/post-quiescence cache measurement is
  now recorded above; repeat on the final candidate after its identity is frozen.
- Historical orphan cleanup still needs a live-writer-safe policy. No existing cache
  was deleted and no forced-exit/power-loss orphan guarantee was introduced.
- An uncooperative legacy factory can still cause an explicitly reported timeout;
  retained resources are deliberate, not successful shutdown certification.
- Fresh candidate preparation still needs explicit approval; human/DPI and relevant
  external-device acceptance remain separate gates. No commit or publication occurred.
