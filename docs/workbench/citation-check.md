# Citation check against the reviewed reference index

## Purpose

The reviewed offline decomp reference index
(`data/reference-index/reference-index.json`, format 2, commit
`e40c44b35bc9583a8a0afaca2e8751f8da294533`, region USA) had no consumer in the app.
`DqixCitationCheck.cs` + `DqixCitationCheck.ps1` are the first consumer: a **read-only
metadata cross-check** that tells a researcher whether a stored citation pin
(`DqixResearchStore.CodeReference` on a proposal, claim or relationship) falls inside the
reviewed index, with an explicit reason for every outcome.

It is a citation check, never verification.

## What it does not claim

- It is **not verification** and not a build, clean-room or runtime observation.
- It does **not** claim upstream naming acceptance, binary equivalence, or resource
  identity. Matching a symbol name to a reviewed entry says only that the citation
  matches the reviewed manifest.
- It does **not** compare `contentFingerprint` (the pin's optional source-file SHA256);
  the reviewed index has no counterpart field, so the check says nothing about it.
- Coverage is limited to the reviewed manifest: **12 symbol entries** (`Symbols[]`) and
  **13 source ranges** (`SourceRanges[]`) for the modules `arm9`, `ov025`, `ov000` at the
  reconciled pin. Everything else is outside the index, and must be reported as such
  rather than quietly accepted.
- It never writes research, never changes `session.Dirty`, never marks a record stale and
  never calls a store mutator. `CitationIndex.Load` reads one file and nothing else.

## Exact-only matching rules

- Repository identity is compared before commit, so a foreign repository naming the same
  commit cannot match. The index `Repository` is normalized to `owner/repository`:
  `https://github.com/<owner>/<repository>` is accepted with case-insensitive scheme/host,
  an optional trailing `/` and an optional `.git` on the repository segment; a bare
  `<owner>/<repository>` is also accepted. Comparison is case-insensitive. Other
  schemes/hosts (e.g. GitLab), query/fragment, extra path segments, empty segments and
  invalid characters fail closed as `RepositoryMismatch`.
- Commit and address hex are compared case-insensitively (addresses are `0x` + 8 hex
  digits by pin validation); index entries are trimmed before comparison.
- Module, region and symbol are compared **ordinally** to the pin's stored values.
- No fuzzy matching and no demangling: a demangled or guessed symbol is a
  `SymbolMismatch`, not a match.
- `overlay_25` and `ov025` are different identifiers. A pin using `overlay_25` against an
  `ov025` address is `ModuleNotIndexed`, never a match.
- Identity order is: record validity, repository, commit, region, module, then
  module+address lookup, then uniqueness, then the entry's resolved state, then the
  asserted symbol.

## Statuses

| Status | Meaning | Fields filled |
| --- | --- | --- |
| `Match` | Pin repository, commit, region, module, address and symbol all match one resolved reviewed entry exactly. | module, address, symbol, source path, immutable URL |
| `AddressOnly` | The module+address is indexed and resolved, but the pin asserts no symbol. This is **not** a match. | module, address, indexed symbol, source path, immutable URL |
| `SymbolMismatch` | Module+address is indexed, the asserted symbol is not the reviewed symbol. | - |
| `Ambiguous` | More than one reviewed entry shares the module+address. | - |
| `UnresolvedEntry` | The single matching reviewed entry is not `resolved`; its recorded reason is kept. | - |
| `OutsideIndex` | The module is indexed but no reviewed entry has this address (outside the reviewed manifest coverage). | - |
| `ModuleNotIndexed` | The pin module is not one of the reviewed modules. | - |
| `RegionUnsupported` | The pin region is not the reviewed index region (USA). | - |
| `RepositoryMismatch` | The pin repository is not the reviewed index repository, or the index repository cannot be normalized to `owner/repository` (non-GitHub host, query/fragment, extra/empty segment, invalid characters). | - |
| `RevisionMismatch` | The pin commit is not the reviewed index commit. | - |
| `InvalidPin` | The pin fails the store's own validation (`DqixResearchStore.ValidateCodeReference`). | - |

A status is a report, not an error. The immutable URL comes from the first reviewed source
range whose module and symbol match and whose status is `resolved`; otherwise it is empty.

## CLI usage

```powershell
# From the repository root. Mismatches are reported; the check exits 0 whenever it ran.
.\scripts\DqixCitationCheck.ps1 -IndexPath .\data\reference-index\reference-index.json -ResearchPath <project>\projects\<id>\research\research.json

# A research export package works the same way (e.g. a packet's research-export.json).
.\scripts\DqixCitationCheck.ps1 -IndexPath <packet>\reference-index.json -ResearchPath <packet>\research-export.json

# Deterministic machine-readable output (Index, Summary, Results with fixed field order).
.\scripts\DqixCitationCheck.ps1 -IndexPath ... -ResearchPath ... -Json
```

Human output prints one line per record
(`<recordType> <recordId>[( <author>)]: <status> - <reason>`), the summary line and the
index repository/commit. `Summarize` uses lowercase labels in a fixed order (match,
address-only, symbol-mismatch, ambiguous, unresolved-entry, outside-index,
module-not-indexed, region-unsupported, repository-mismatch, revision-mismatch,
invalid-pin) and omits zero counts; it contains no wall-clock value. A missing or
unparseable input is a non-zero exit with a clear message and writes nothing.

## Panel usage

The Research tab of the viewer (and the standalone `Open-DqixResearchWindow.ps1` host)
shows a **Check citations** button with a summary label (`CitationSummary`) and a result
list (`CitationResults`) next to the reference fields. The viewer points the panel at the
prepared workspace's `data\reference-index\reference-index.json`; the standalone launcher
points it at the repository copy. The button is enabled whenever a project is open
(read-only legacy projects included, since the check only reads). Clicking it reports:

- no open session: `Citation check unavailable: no research project is open.`
- no configured path: an unavailable message naming the missing path;
- a load error (missing/invalid index): the error message;
- success: one row per stored citation plus the summary, the reviewed index commit and the
  sentence `No research was modified.`

## Who consumes it

- A researcher checking stored hypotheses against the reviewed manifest before citing them.
- A **second-person reviewer** working from a packet: the packet ships the reviewed
  `reference-index.json` and the exported research, so the reviewer can run the exact same
  check against the packet copies without any prepared game data or network access.
- The verification test `Test-DqixCitationCheck.ps1` (synthetic + reviewed-index checks).

## Evidence and limits

`Test-DqixCitationCheck.ps1` (115 checks) covers the load refusals, all eleven statuses
(including `overlay_25` vs `ov025` and repository identity precedence), store
ordering/identity, the summary wording (never "verified"/"proof"), byte-unchanged research
and index files after every check, the CLI in both output modes with failure exit codes,
and the actual panel controls through `PerformClick` including the missing-index and
no-session cases. Repository cases cover a reviewed pin, case-varied owner/repository, a
foreign repository with the same commit (and with a wrong commit), an index URL with
`.git/`, a bare owner/repository index, and fail-closed GitLab/query/fragment/extra-segment
values. An independent reviewer probe (23 checks) additionally matched all 12 reviewed
symbols from their own identity with commit-bound URLs, confirmed module
identity/spelling distinctions and the negative statuses, and found two fresh-process
`-Json` runs byte-identical while refusals wrote nothing. The synthetic project is metadata
only; no ROM preparation, extraction or real citation workflow is exercised, and the check
is not a substitute for human review or upstream acceptance.

The index is **caller-supplied and not authenticated**: `CitationIndex.Load` reads whatever
local path the caller passes, and its `Repository` field is metadata inside that file. The
check never contacts GitHub, never fetches the repository, and cannot prove the index was
produced from the repository it names. Repository identity matching is therefore a
comparison of supplied metadata, not proof of provenance.
