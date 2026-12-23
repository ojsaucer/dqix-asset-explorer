# Source-bound monster naming pilot

Implemented 2026-10-19. This adapter observes original data; it does **not** certify
human naming proposals, grant ResearchStore Verified status, or rename anything.
It is wired into the viewer, startup fingerprint, compile lists, and release allowlist;
the reviewed manifest ships flat as `dqix-monster-naming-pilot-sources.json`.

## Source review and scope

The authored offline index is
`dqix-monster-naming-pilot-sources.json` (shipped flat like the other evidence
manifests so the release bundle stays directory-free), pinned exclusively to
[`ZevyaDev/dqix-decomp@e40c44b35bc9583a8a0afaca2e8751f8da294533`](https://github.com/ZevyaDev/dqix-decomp/tree/e40c44b35bc9583a8a0afaca2e8751f8da294533).
It records actual full symbols, modules, source paths, source-line ranges, and
separate binary start/end-exclusive addresses from symbols/delinks. These ranges
are not interchangeable. Each reference exposes immutable source, symbols, and
delinks URLs. Source hashes are UTF-8/LF Git-blob SHA256 values, checked against the
pinned Git objects during implementation; checkout CRLF conversion is normalized.
The reviewed manifest itself is checksum-bound in the adapter, also LF-normalized.
Other source-index bytes/revisions fail closed; this is not a generic index importer.

The concrete reviewed loader chain is **combat**, not an asserted bestiary-list
population chain:

1. `Overlay_25/func_ov025_021e771c.cpp:74-92`: extracts localized definition data,
   applies numeric selection, and invokes monster loading.
2. `Main/func_0206f230.cpp:39-98`: numeric lookup and definition copying.
3. `Overlay_0/LoadGPCFile02166008.cpp:10-18` and
   `Overlay_0/func_ov000_02166070.cpp:80-123`: enemy archive, model filename,
   character archive, and object loading.
4. `World/Object3D.cpp:1112-1135`, then `870-877`: native model loading and
   `Model3D::SetAndProcessRawFile` (`Graphics/Model3D.cpp:87-92`).
5. `Graphics/Model3D.cpp:194-198` and `Graphics/NSBXX/TEX.cpp:326-341`:
   model/material texture and palette attachment.

Paths in this list are under `src/Combat/` unless explicitly beginning `World/`
or `Graphics/`. Structure citations are under `include/Resource/MonsterDefinition.h`
and `src/Combat/Main/{InitEntryListFromSource0206f170,RelocateThreeFields,func_0206ef94}.cpp`.

Only USA/en, revision-zero **layout** is supported. Runtime checks include the
NDS header game code/revision, y9 overlay mappings, BLZ structure, and exact strings
at reviewed overlay addresses. There is intentionally no bundled ROM hash whitelist.
These checks cannot rule out patched ARM code or certify whole-ROM identity/binary
equivalence. `Limitations` makes that explicit; code references are candidates backed
by reviewed source and observed selectors, never runtime-execution proof. Synthetic
selector-compatible overlay tests deliberately demonstrate this distinction.

Numeric monster ID 2 is the private acceptance pilot. It is **not** asserted to be
bestiary display number 2. Names are read from `mon_data.gp2`'s English definition
member, not inferred from appearance or from filenames. `mons_info2.nat` and
`mon_moddata.nat` are not treated as this definition table. Bestiary list population,
animation assignment, shared textures, field variants, EUR, and JPN remain outside
this pilot.

## API for background integration

Compile `DqixMonsterNamingPilot.cs` together with these existing dependencies:

- `DqixGpcVerifier.cs`
- `DqixGp2Extractor.cs` (required by `DqixAssetContainers`)
- `DqixAssetContainers.cs`
- `DqixTextureEvidence.cs`
- `DqixOverlayEvidence.cs`

References: `System`, `System.Core`, `System.Drawing`, `System.Web.Extensions`.
No PowerShell, UI, catalog, research-store, decomp-checkout, network, or converter
dependency in the provider. Include the reviewed JSON manifest as read-only data.
Parent owns compiler/startup/release integration; that wiring is now present (compile
lists, viewer, startup fingerprint binding, and release allowlist).

```csharp
var inputs = new DqixMonsterNamingPilot.Inputs {
    DataWorkspace = dataRoot,            // root containing extracted/local resources
    UnpackedRoot = unpackedRoot,        // optional; defaults to dataRoot/UNPACKED
    SourceIndexPath = reviewedIndexPath,
    Region = "USA", Language = "en", MonsterId = 2
};
var result = DqixMonsterNamingPilot.Investigate(inputs, token);
var matches = DqixMonsterNamingPilot.ResolveAssets(
    result, occurrenceRows, (row, field) => row.Field(field), token);
```

`T` in `ResolveAssets<T>` can be the parent's `DqixCatalogRow`; only `AssetId`,
`SourceSHA256`, and `ReplacementMetadata` are requested. Supply **occurrence** rows,
not only canonical summaries. There is no dependency on `DqixCatalogRow` itself.
The helper returns no bulk native files and performs no writes. Do not run it in
startup or the UI thread. Cancellation is checked during file reads, record/name
loops, occurrence iteration, and before/after existing bounded decoder calls. The
existing GPC/NARC/BLZ/native parsers do not accept cancellation internally; a single
bounded decode/hash is not interruptible. Inputs are capped at 64 MiB, native
models/CCHR output at 8 MiB, named NARCs at 16 MiB, and source manifests at 128 KiB.
The reused GPC reader validates its entire bounded archive table/payload, not just a
caller-trusted offset. There is no corpus preparation or eager startup scan.

Render these result members:

- `Monster`: observed display name, model name, numeric ID, record index/offset,
  string-pool offsets and record hash. Do not replace original names with proposals.
- `Chain`: typed container/decoder/record/selector hops; index, owning-container
  offset, stored/decoded lengths, hashes, parent identity, source-reference key.
- `Materials`: model/material indices, exact raw sixteen-byte names, native
  texture/palette indices and coordinates; display labels are not identity keys.
- `SourceReferences`: exact `Module`, `Symbol`, binary range, immutable URLs,
  separate source line range, canonical source hash and stable source identity.
  Entries with nonempty `Symbol` are loader/code-reference **candidates** for an
  explicit user selection; do not auto-select or auto-certify a semantic proposal.
- `AssetMatches`: `Exact`, `Unresolved`, or `Ambiguous` per material, candidate IDs
  and reasons. `ResolvedAssetIds()` returns only unambiguous exact IDs.
- `ProofId`, `ContextId`, material/hop/reference IDs: deterministic source/content
  identities, not file-path identities. Historical and prepared catalogs share them.
- `ClaimScope`, `Limitations`, `UnverifiedReasons`: show these, not a blanket
  "Verified" badge. `DataChainComplete` only means this bounded data-chain parsing
  completed without unresolved material bindings. It says nothing about proposals,
  binary equivalence, current execution, or upstream acceptance.

`Investigate` throws on unsupported/malformed/missing inputs. `ResolveAssets` keeps
per-material metadata disagreements unresolved, and rejects stale original inputs
or mutated result proof fields. Cancellation propagates. Hosts should discard the
failed operation's result rather than display its previous matches as current.
`Revalidate(result, token)` rehashes original inputs plus successfully bound native
files; call before reusing an old observation. Results are not concurrent-mutation
objects: run investigation/matching sequentially in one background operation, then
publish the result on the UI thread. No proof object is a persistence authorization.

## Exact occurrence matching

The adapter accepts both historical compressed-CCHR and prepared native-NSBMD
provenance layouts. It checks the exact `DecodedSHA256` against the original nested
leaf, then checks the actual local native file, raw names, texture block/entry,
palette entry/offset, pixel/extra offsets and lengths, dimensions, format, parameters,
and exact material binding. Palette donors outside that leaf are not inferred.
Occurrence source hashes must identify an actual proven chain resource. Display
`Source`, `SourceTexture`, `Palette`, and partial filenames are never proof keys.
Multiple exact occurrences remain ambiguous, even if their asset IDs are equal.
Multi-model material-index ambiguity also fails closed.

The current historical and prepared inputs resolve the same two actual browser IDs;
they are discovered at runtime, not bundled as ROM-derived fixtures. A real sibling
variant with a similar stem does not match. `EncodingVerified` and legacy archive
verification flags are neither trusted nor rewritten by this adapter.

The generic texture helper currently exposes byte-array native inspection only as
private overloads. To keep generic parsers untouched, the adapter invokes exactly
those existing overload signatures with reflection. Missing signatures fail closed.
This is a narrow compatibility seam, not a second texture decoder. A future parent-
approved public byte-array overload could replace it without changing the proof API.

## Isolated commands and tests

```powershell
# Existing prepared data; no extraction, viewer, or preparation starts.
.\scripts\Get-DqixMonsterNamingPilot.ps1 -DataWorkspace $dataRoot `
  -OccurrencesPath "$dataRoot\TEXTURE_LIBRARY\occurrences.csv" -MonsterId 2

# Synthetic only (default; does not require game data or checkout).
.\scripts\Test-DqixMonsterNamingPilot.ps1

# Optional private acceptance; no private reports are persisted by this test.
.\scripts\Test-DqixMonsterNamingPilot.ps1 `
  -PrivateHistoricalWorkspace $historicalRoot `
  -PrivateHistoricalOccurrences $historicalOccurrences `
  -PrivatePreparedWorkspace $preparedRoot `
  -PrivatePreparedOccurrences $preparedOccurrences `
  -PrivateSourceCheckout $optionalCheckout
```

The CLI supports optional `-ValidateSourceCheckout` to check canonical source hashes,
full symbols/address sizes and enclosing delinks. It validates those source files,
not the checkout's branch name or Git HEAD; normal offline operation needs no checkout.
Optional `-PrivateReportPath` uses CreateNew, requires an existing parent directory,
and must be outside the data workspace and original unpacked root. It never overwrites.
Dot-sourcing the wrapper only loads helpers/functions and starts no investigation.

Synthetic fixtures are authored in the test, retained under the approved temporary
workspace, and contain no extracted game assets. Private assertions derive names,
hashes and asset IDs at runtime; reports, decoded strings, original hashes and native
game assets must remain private and outside release bundles. Source citations and
canonical public source hashes are separate from ROM hashes.

Validation on 2026-10-19: **39 synthetic checks + 17 optional private checks = 56
passed**. Private checks used both retained catalog sets without preparation,
including actual ID2 resolution, identical stable proof/browser identities, real
sibling-variant exclusion, ambiguous duplicate joins, stale proof rejection, and
the pinned source/symbol/delink audit. A prepared-only rerun passed 47 checks.

The main-viewer wiring is additionally exercised by the opt-in real-data
`Test-DqixMonsterNamingWorkflow.ps1`: **23 checks passed twice** on the completed
prepared workspace (no preparation). It covers the Investigate button chain, exact
`z000b_00_5b79887df473a9ab` / `z000b_01_d216a789a2fa20ce` browser matches, preview,
explicit citation with immutable URL + source hash, saved `Hypothesis` proposal,
local review, metadata/Markdown export, and durable reopen. These remain adapter and
automated-viewer checks, not manual or release/clean-room certification.

Licenses: upstream decomp is Unlicense; reused Nitro parsing credits apicula/0BSD
in `DqixTextureEvidence.cs`. This change does not package upstream source/game bytes
or alter existing notices. Preserve those credits when wiring dependencies.
