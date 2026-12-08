# Palette certificate review request — 2026-10-22

Status: **review requested, not approved.** No context promoted.

## What changed
- `DqixSymbolNativeAudit.cs`: added OAM constructor entry/return and attr2 halfword copy anchors
  (`0x020B0A1C` entry `E92D4FF8`, epilogue `E28DD020`, return `E8BD8FF8`,
  attr2 loads/stores at `0x020B0A88/8C/90/94`), constructor call target
  `0x0205AD54 -> 0x020B0A1C`, and helper entries `0x0205AED0`/`0x0205AF38`.
- `Test-DqixSymbolNativeAudit.ps1`: added mutation checks for unreviewed ROM and
  tampered ARM9 bytes.

## What remains candidate
- All 21 contexts remain candidate-only. `GameColorAdmissionAuthorized=false`,
  `RuntimeObserved=false`, `PackageModified=false`.
- Full temporal write inventory, helper non-aliasing proof, renderer/engine ownership,
  PLTT/PCMP destinations and draw reachability still require independent review.
- Bank14/cell25 and dynamic HP contexts remain excluded.

## Request
A reviewer other than the implementation author should inspect the complete native
chain certificate and mutation tests and state whether each exact context qualifies
as a bounded static loaded-context palette. No promotion without explicit owner
authorization.