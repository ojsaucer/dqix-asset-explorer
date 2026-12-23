# Player Preview integrated contract closeout

Use `Test-DqixPlayerPreviewIntegratedContract.ps1` as the bounded closeout
gate. It uses synthetic index rows and an in-memory triangle only; it does not
copy, decode, or promote game assets.

## Contract checklist

- [x] Workspace inventory index loads through the browser boundary.
- [x] Unknown/candidate rows remain visible but are not silently selected.
- [x] A missing mesh provider fails closed.
- [x] Selection is explicit and restricted to proven 3D-compatible rows.
- [x] A connected provider receives a rest-pose render request and returns the
      requested bitmap dimensions.
- [x] PNG capture is normalized to one frame.
- [x] GIF capture is blocked until verified animation evidence is selected.
- [x] Cancellation is observed before provider work proceeds.
- [x] Browser and rendered-image disposal is repeatable.
- [x] A stale completion cannot replace the newest request result. The test
      includes a small request-generation oracle because the current WinForms
      surface is synchronous; any future asynchronous host must preserve this
      rule.

## Run

```powershell
pwsh -NoProfile -File .\scripts\Test-DqixPlayerPreviewIntegratedContract.ps1
```

The test fixture is temporary and synthetic. A failure is a contract failure,
not evidence that an unverified asset should be promoted. Do not weaken the
fail-closed checks to make an unknown row render.

## Frozen real-sample boundary (2026-10-23)

The integrated shell now loads the real prepared inventory and renders the
hash-bound Rusty Sword sample individually. Rusty Shield is likewise a
controlled individually renderable rigid sample. These facts do not promote
the surface to a complete equipment preview: shared skeleton compatibility,
attachment bones/transforms, complete assembly, and game-animation pose
compatibility remain unproven. See
`ASSET-COVERAGE-PLAYER-PREVIEW-FROZEN-SLICE.md` and
`ASSET-COVERAGE-PLAYER-ASSEMBLY-REAL-SAMPLE-RECEIPT.md`.
