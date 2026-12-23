# Second-person review packet

## Status and limits (read first)

- The **mechanics** of this packet are tested synthetically only
  (`Test-DqixSecondPersonReviewPacket.ps1`): build, redaction, determinism, the
  reviewer round trip, conflicts, and refusals. No human second-person review was
  executed for any real project, and this document must never be cited as if one was.
- A packet carries **no ROM, no game bytes, no ROM hash**, and no extracted resource.
  It is metadata, reviewed public source references, and this guide.
- "Reviewed" in a research package means a named human added a **local review
  entry**. It never means upstream naming acceptance, build/clean-room validation,
  or certified proof of any kind.
- A reviewer working from a packet can confirm that records import, that the local
  review flow works, and whether the stated claims are consistent with the reviewed
  manifests. Without private prepared game data they cannot re-observe the original
  resource chain; the packet does not pretend otherwise.

## What the reviewer receives

Every packet directory contains exactly these files (no subdirectories):

| File | Contents |
| --- | --- |
| `packet-manifest.json` | Packet schema version, packet/project identity, per-file sizes and SHA256, and the explicit redaction list. `GeneratedAtUtc` is `null` by design (no wall-clock values). |
| `research-export.json` | `ExportJson` of the owner's current durable research state (entities, relationships, claims, proposals, reviews). A metadata-only `DqixResearchStore` package. |
| `research-export.md` | `ExportMarkdown` of the same state, for human reading. |
| `pilot-manifest.json` | Byte copy of the reviewed pilot source manifest `dqix-monster-naming-pilot-sources.json`. |
| `reference-index.json` | Byte copy of `data/reference-index/reference-index.json` (format 2, resolved at `e40c44b`). |
| `review-guide.md` | Byte copy of this guide. |

Deliberately **not** in a packet: `project.json`, ROM source identity (kind,
`relativePath`, `fullHash`, size), external source paths, history archives
(`research/history/`), and any extracted or game content. `packet-manifest.json`
lists these omissions under `Redactions`.

## How the owner builds a packet

Close the project in the app first. The builder refuses a project whose
`project.lock` is present; stale-owner inspection is explicit and never automatic.

```powershell
# From the repository root, with the project closed in the viewer:
.\scripts\New-DqixSecondPersonReviewPacket.ps1 -ProjectDirectory <project>\projects\<id> -OutputDirectory <fresh-or-empty-dir>
```

Optional parameters: `-PacketId` (default `review-<projectId>`),
`-ManifestPath`, `-ReferenceIndexPath`, `-ReviewGuidePath`.
Read-only readiness, no writes:

```powershell
Get-DqixReviewPacketReadiness -ProjectDirectory <project>\projects\<id> -OutputDirectory <fresh-or-empty-dir>
```
Readiness accepts the same `-ManifestPath`, `-ReferenceIndexPath` and `-ReviewGuidePath`
parameters, so an explicitly supplied input is the one that gets validated.

The builder writes nothing when it refuses (invalid/not-a-project directory, live
`project.lock`, missing or invalid `research\research.json`, non-empty output
directory, an output directory inside `<project>\research`, or a missing input
file). Two builds with the same inputs and the same `-PacketId` are byte-identical,
including `packet-manifest.json`. No absolute source-project path is written into
any packet file. Verify the packet on receipt:

```powershell
# For each entry in packet-manifest.json Files[]: Bytes and SHA256 must match.
$m = Get-Content .\packet-manifest.json -Raw | ConvertFrom-Json
$m.Files | ForEach-Object { $h=(Get-FileHash -LiteralPath (Join-Path $PWD $_.Name) -Algorithm SHA256).Hash; "{0} {1} {2}" -f $_.Name,$h,($_.SHA256 -eq $h.ToLower()) }
```

## Reviewer steps (through the distributed app, no prepared game data required)

1. From the extracted application bundle, open the **standalone research window**:
   `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Open-DqixResearchWindow.ps1`.
   This entry point needs no ROM or prepared workspace. Do not use the ordinary
   texture-viewer launcher for a metadata-only review: it requires prepared data.
2. Choose `NewProject` in that window and name it e.g.
   `Second-person review of <packet id>`.
3. Preview the import: set `ImportPath` to the packet's `research-export.json`,
   choose `PreviewImport`. Confirm the preview is valid and that the conflict grid
   is empty (a fresh project has nothing to conflict with). `ApplyImport` then
   `SaveResearch`.
4. Inspect every record before reviewing anything: each proposal's name,
   rationale, author, state, and pinned source reference; each claim and its
   source pin; the entities and relationships the pins join. Confirm the proposal
   text still says what the reviewer is being asked to check (hypothesis, not
   proof). `Reviewed`/`Hypothesis`/`Build` states are shown separately and must not
   be conflated.
5. Add the independent review: select the proposal (or claim) in the research
   list, type your name in `Reviewer` and your finding in `ReviewRationale`, then
   `ReviewProposal` and `SaveResearch`. The review is stored as a new record with
   your identity; the proposal keeps its own author.
6. Export and return: set `ReportPath` to a fresh path in the project's
   `outputs\` directory and use `ExportReport`. Send back the JSON half (the `.md`
   half is for humans; the JSON is what the owner imports). Also send a short note
   of anything you could not verify from the packet alone.

Conflicts appear in the `ImportConflicts` grid after `PreviewImport` when an
incoming record differs from your local one; each row has a Keep existing / Use
incoming choice. `ApplyImport` refuses all mutation until every conflicting row has
an explicit choice. Nothing is overwritten without that choice.

## Owner merge-back (on the owner's machine, project closed)

1. Open the owner project; `ImportPath` = the returned JSON; `PreviewImport`.
2. If the reviewer added only new reviews and unchanged records, the conflict grid
   is empty: `ApplyImport`, `SaveResearch`. The proposal keeps its id, author, and
   source pin.
3. If the grid is not empty (e.g. the owner edited the proposal after sending the
   packet), choose per row. The reviewer's review records are new ids and are
   retained either way; the proposal record itself follows your explicit choice.
4. Record that the review happened and by whom, and keep the returned JSON with
   the project's `outputs\` or hand-off notes. A returned review is a local review
   entry, not acceptance: claims stay hypotheses unless separately validated.

## Claims checklist for the ID 2 pilot

Check each claim against the artifacts in the packet (and, for the owner, the
private prepared workspace). None of these checks rename anything or assert a
bestiary display number.

| Claim | Expected artifact | How to verify |
| --- | --- | --- |
| Numeric monster **ID 2** definition record is read from the English definition member of `mon_data.gp2` | `pilot-manifest.json` reference `record-definition` / loader chain entries; proposal rationale citing the exact source range | The source ranges in `reference-index.json` resolve at `e40c44b`; the numeric id is a stored record selector, not a filename or appearance guess; `mons_info2.nat` / `mon_moddata.nat` are not that table |
| Model binding for ID 2 uses the **`z000b`** model stem | pilot manifest model-filename entry; proposal rationale | The manifest's model-name reference is the only place the model stem comes from; no display label is used as an identity key |
| The two exact textures are `z000b_00_5b79887df473a9ab` and `z000b_01_d216a789a2fa20ce` | `research-export.json` entities/relationships for the two texture assets; proposal/claim rationales if cited | Exact asset ids appear in the export; `Exact` matching (no `Unresolved`/`Ambiguous`) is only observable in the private prepared workspace, not from the packet alone |

## Citation checks against the reviewed reference index

`reference-index.json` in the packet is the reviewed index, format 2, resolved at
`e40c44b35bc9583a8a0afaca2e8751f8da294533` (Unlicense):

- **12 symbols** (`Symbols[]`) and **13 source ranges** (`SourceRanges[]`), plus the
  module entries for `arm9`, `ov025`, `ov000`;
- every citation in a proposal should match one reviewed symbol/range: repository
  `ZevyaDev/dqix-decomp`, full 40-hex commit, region `USA`, exact module and
  `0x`-prefixed address, and the source-path + line range from `SourceRanges[]`;
- binary addresses and source line ranges are **not** interchangeable; a pin that
  swaps them is wrong;
- anything not covered by these entries is outside the reviewed index; treat it as
  unverified and note it rather than accepting it.

The flat public bundle does not include the standalone window's default nested
`data\reference-index\reference-index.json`. Its in-window citation check therefore
reports unavailable unless an index is configured; this is not a failed import.
Use the packet's own reviewed index with the bundled read-only CLI instead:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\DqixCitationCheck.ps1 `
    -IndexPath "<packet>\reference-index.json" `
    -ResearchPath "<packet>\research-export.json"
```

Inspect each reported status; successful command execution is not proof that every
pin matches. This metadata cross-check neither observes the game resources nor
establishes upstream acceptance. A visible standalone-window packaged smoke check
was performed on 2026-10-20; it is not a human review or full packet acceptance.

## Optional reviewer command (private prepared workspace only)

If (and only if) the reviewer has the owner's **private** prepared workspace — it
is not shipped with the release and must not be redistributed — the mechanical
workflow can additionally be exercised against real prepared data without any
preparation or extraction:

```powershell
.\scripts\Test-DqixMonsterNamingWorkflow.ps1 -CheckpointPath <prepared>\checkpoint\viewer-checkpoint.json
```

This runs 23 synthetic-plus-automated-viewer checks on that machine. It still is
not a human review, not upstream acceptance, and not a clean-room or ROM-identity
claim; it only demonstrates that the local mechanics behave as documented.
