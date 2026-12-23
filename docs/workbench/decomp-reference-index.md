# Offline decomp reference index (I1 / R06)

Status: the bespoke `data/reference-index/decomp-reference-config.json` scaffold is
deleted (staging left to the integrator) and `data/reference-index/reference-index.json`
is now regenerated from the reviewed pilot manifest plus the pinned local decomp
checkout with exact-only matching. This document records the pin reconciliation,
the matching rule, the format, the generation recipe, and the evidence run.

## 1. Pin reconciliation

- The stale plan pin `0b9299991f2a03717689e531c64804f909bafd98` is retired. It was
  the source of the old scaffold index (and its `0b92999...` commit-bound URLs).
- The evidence pin is `e40c44b35bc9583a8a0afaca2e8751f8da294533`. The reviewed
  manifest (`dqix-monster-naming-pilot-sources.json`), the scratch checkout
  (`TEXTURE_LIBRARY_V2.work/sub-skillmenu-cursor32-20261015/scratch/dqix-decomp`),
  and the regenerated index now all carry this commit. `0b9299` no longer appears
  anywhere in the regenerated index.
- The generator fails closed when the checkout commit does not match the manifest
  commit (same message style as the legacy validator: `Decomp commit mismatch:
  expected ..., actual ...`), and it does not write the output file on any failure.

## 2. Exact-only matching rule

There is no fuzzy, substring, case-insensitive, prefix, or demangled matching
anywhere on the reviewed path (`DqixDecompReference.GenerateReviewedIndex`). For
every manifest reference:

1. **Manifest gates**: `SchemaVersion` must be 1, and `Repository`, `Commit`,
   `Region`, and a non-empty `References` list are required. The checkout commit
   must match `Commit` (`CommitMatches`).
2. **Module map** (exact names, path built from `<region-lower>`):
   - `arm9` -> `config/<region>/arm9/`
   - `itcm` -> `config/<region>/arm9/itcm/`
   - `dtcm` -> `config/<region>/arm9/dtcm/`
   - `ovNNN` (digits only) -> `config/<region>/arm9/overlays/ovNNN/`
   - anything else -> unresolved `unknown-module`; nothing is guessed or padded.
3. **Symbol** (references with a non-empty `Symbol` and a parseable binary range):
   parse the module `symbols.txt` and require **exactly one** entry whose name is
   ordinal-equal to the manifest symbol, whose `kind:` is `function`, and whose
   `addr:` equals `BinaryStart` by hex value comparison. Names are preserved
   verbatim (C/Itanium-mangled names included).
4. **Delinks**: find the per-source block for `SourcePath` in the module
   `delinks.txt` and require the manifest binary range to fit inside one `.text`
   range of that block (`range.start <= BinaryStart` and
   `BinaryEndExclusive <= range.end`). Global section lines that appear before the
   first file block are never attached to a file; `//` comments and `complete` are
   ignored.
5. **Source**: the file must exist under the checkout; its SHA256 over UTF-8 bytes
   with CRLF normalized to LF must equal `SourceSHA256`; `SourceStartLine` to
   `SourceEndLine` must be inside the file (1-based, inclusive). The definition
   reference has an empty `Symbol` and no binary range, so it resolves as
   source-only when the source checks pass.

## 3. Format 2 field separation

`data/reference-index/reference-index.json` is written by
`DqixDecompReference.GenerateReviewedIndex` and is deterministic: UTF-8 without
BOM, LF line endings, four-space indent, arrays in manifest order, no wall-clock
timestamps (`GeneratedAtUtc` is null throughout). Two runs over the same inputs
are byte-identical. Field separation in `SourceRanges` entries:

- `BinaryStart` / `BinaryEndExclusive`: the binary address range exactly as the
  reviewed manifest spells it (for example `"0x0206ef48"`); the manifest's `0x...`
  form is preserved, not converted.
- `Start` / `End` / `StartLine` / `EndLine`: source **line numbers only**.
- `SourceSHA256`, `Commit`, `ImmutableUrl` (built for the manifest commit via
  `BuildImmutableUrl`), and `Symbol` (the link back to the resolved symbol name);
  `Symbols[]` entries carry `Key`, `Kind`, `SourcePath` as the forward link.

The legacy `ParseDelinksText` keeps its historical behavior of storing binary
addresses in `Start`/`End` for backward compatibility (the types document this
exception); the reviewed generator uses `ParseDelinksBlocks`, which keeps binary
ranges in `BinaryStart`/`BinaryEndExclusive` only.

## 4. Generation recipe

```powershell
. .\scripts\DqixDecompReference.ps1
New-DqixDecompReferenceIndex `
    -ManifestPath .\dqix-monster-naming-pilot-sources.json `
    -CheckoutPath .\TEXTURE_LIBRARY_V2.work\sub-skillmenu-cursor32-20261015\scratch\dqix-decomp `
    -OutputPath .\data\reference-index\reference-index.json
```

C# API (stable names): `DqixDecompReference.GenerateReviewedIndex(manifestPath,
checkoutPath, outputPath)` writes and returns the index; the two-argument overload
is a read-only variant that writes nothing. The wrapper
`New-DqixDecompReferenceIndex` returns the parsed index. The legacy config import
(`Import-DqixDecompReference`), `Test-DqixDecompCommit`, and
`Get-DqixDecompReferenceCommit` are unchanged.

## 5. Verification steps and exact failure reasons

`Test-DqixDecompReference.ps1` runs 135 checks: 30 legacy config-import checks
(kept) plus 105 reviewed-generator checks over synthetic temp fixtures (invented
names; no upstream files copied). Reported totals: legacy 30, reviewed 105.
`Test-DqixDecompUpstreamFormats.ps1` (unchanged) still passes its 8 real-format
parser checks.

Slice verification (2026-10-19): `Test-DqixWorkbenchAcceptance.ps1` 26/26 PASS,
`Test-DqixReleaseSafety.ps1` 105 checks PASS, `Verify-DqixDependencies.ps1
-Workspace . -SourceOnly` 89 files verified, `CompileAll2.ps1` compile ok. Note
for `git diff --check`: `DqixDecompReference.cs` is tracked as CRLF + BOM, so the
default whitespace rules report every added line as "trailing whitespace" (CR at
end of line). The state is preserved as required; `git -c core.whitespace=cr-at-eol
diff --check` is fully clean, confirming there is no real trailing whitespace.

Failure reasons are exact and single-purpose. `UnresolvedTargets[]` carries
status `unresolved`; `AmbiguousTargets[]` carries status `ambiguous`; both carry
the manifest reference `Key` as `Target` and the failing aspect in `Detail`:

| Reason | Meaning |
| --- | --- |
| `unknown-module` | module is not arm9/itcm/dtcm/ovNNN; symbol cannot be checked |
| `binary-range-missing` | symbol reference has no parseable/ordered binary range |
| `no-exact-symbol` | zero ordinal-equal symbol names (case differences never resolve) |
| `duplicate-symbol` | more than one ordinal-equal symbol name in `symbols.txt` (ambiguous) |
| `kind-mismatch` | the single match is not `kind:function` |
| `address-mismatch` | the single match's `addr:` differs from `BinaryStart` (hex compare) |
| `delinks-block-missing` | no per-source block for `SourcePath` in the module delinks |
| `delinks-range-mismatch` | the binary range does not fit inside a `.text` range of that block |
| `ambiguous-file-range` | multiple file blocks (or multiple same-block `.text` ranges) contain the range (ambiguous) |
| `source-missing` | the source file is absent (or the path escapes the checkout) |
| `source-hash-mismatch` | normalized SHA256 differs from `SourceSHA256` |
| `source-line-range-out-of-bounds` | `SourceStartLine..SourceEndLine` outside the file |

Symbol/source entries keep independent statuses: for example a reference can have
a resolved symbol but `source-hash-mismatch` (or the reverse, as the case-diff
fixture shows), so consumers see exactly which aspect failed. The unresolved
`SourceRanges` entries carry no `ImmutableUrl`.

## 6. Evidence run (real checkout, read-only)

Command: the recipe above, against the scratch checkout. The checkout was not
modified (`git -C <checkout> status --short` produced zero lines before and after
the run).

- Manifest: `dqix-monster-naming-pilot-sources.json`, 13 references
  (12 symbol-backed plus the source-only `definition` reference).
- Index: 12/12 symbols resolved, 13/13 source ranges resolved, 0 unresolved,
  0 ambiguous.
- Modules used: `arm9`, `ov025`, `ov000`; overlays: `ov025`, `ov000`.
- Size: 23,949 bytes (< 100 KB target; metadata only, no source text).
- SHA256: `63f625fbc167e845dabb3218535d070ba12d02252b90ab02609c78191de54c40`.
- Commit: `e40c44b35bc9583a8a0afaca2e8751f8da294533` (index, provenance, and all
  `ImmutableUrl`s); no `0b92999` remains.

Sample resolved entries:

- `relocate`: `_Z28RelocateThreeFields_0206ef48P12List0206f170P17MonsterDefinition`
  at `0x0206ef48`, module `arm9`, kind `function`; source
  `src/Combat/Main/RelocateThreeFields.cpp` lines 6-12, binary range
  `0x0206ef48..0x0206ef94`, URL
  `.../blob/e40c44b.../src/Combat/Main/RelocateThreeFields.cpp#L6-L12`.
- `combat-table-loader`: `func_ov025_021e771c` at `0x021e771c`, module `ov025`;
  source `src/Combat/Overlay_25/func_ov025_021e771c.cpp` lines 74-92, binary range
  `0x021e771c..0x021e7890`.

Parser edge cases found while checking the real checkout (labeled, not guessed):
the arm9 `delinks.txt` contains 5,050 file blocks and 5,006 `.text` range lines
with zero multi-`.text` per-file blocks in the real data (the synthetic tests
cover the multi-range case anyway); the global linker layout sections (`.text`
`0x02000000..0x020e5920`, etc.) precede the first block and are never attached to
a file; mangled and `kind:data(byte[...])` symbol lines parse verbatim; every
manifest symbol name occurs exactly once in its module `symbols.txt`.

## 7. Limits (not claimed)

- This is offline reference metadata only: no binary-equivalence proof, no ROM
  hashes, and no source text are included or implied.
- Coverage is driven only by the reviewed manifest: the index covers exactly the
  references present there (`arm9`, `ov025`, `ov000`), not all modules/overlays or
  the full symbol table.
- No updater wiring, no viewer/startup integration, and no upstream submission
  are part of this slice.
- No release-readiness claim is made here; release gates are separate.

## 8. Files in this slice

- `DqixDecompReference.cs` (generator, exact parsers, deterministic writer)
- `DqixDecompReference.ps1` (`New-DqixDecompReferenceIndex`, updated recipe)
- `Test-DqixDecompReference.ps1` (legacy 30 checks + reviewed 105 checks)
- `data/reference-index/reference-index.json` (regenerated, format 2)
- `data/reference-index/decomp-reference-config.json` (deleted; staging left to the integrator)
- `docs/workbench/decomp-reference-index.md` (this document)
