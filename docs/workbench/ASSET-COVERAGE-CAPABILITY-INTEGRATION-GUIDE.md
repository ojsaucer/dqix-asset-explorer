# Capability integration guide

`DqixAssetCapabilityAdapter` is an additive diagnostic adapter. It does not
change admission, cache identity, or rendering behavior.

## Usage

Call `FromStatus(assetId, sourceHash, family, signature, status, detail)` when
an existing result has a status string. Call `FromException(...)` at a bounded
failure boundary. Preserve the original row and attach the returned capability
as diagnostic metadata.

Supported families include `model`, `texture`, `sprite`, `map`, `font`,
`symbol`, `animation`, `audio`, and `player-part`. The family label is
descriptive and does not prove game semantics.

## Mapping examples

| Existing result | Capability reason/status |
|---|---|
| ready/viewable | `none` / `Viewable` |
| metadata only | `metadata-only` / `MetadataOnly` |
| missing geometry | `missing-geometry` / `Unsupported` |
| invalid geometry | `invalid-geometry` / `Unsupported` |
| missing texture | `missing-texture` / `Unsupported` |
| unsupported material | `unsupported-material` / `Unsupported` |
| missing animation binding | `missing-animation-binding` / `Unsupported` |
| runtime assembly | `runtime-assembly-required` / `AssemblyRequired` |

Unknown failures retain their detail and map to a stable fallback reason rather
than being silently discarded. Every unsupported row must remain listable.

`provenance` and `confidence` must be supplied from evidence; the adapter does
not promote inferred or candidate relationships to proven relationships.
