# Asset capability taxonomy (Worker A)

Status: implemented as additive schemas. No decoder or admission changes.

## Reason codes

- `missing-geometry`
- `invalid-geometry`
- `missing-texture`
- `unsupported-material`
- `missing-animation-binding`
- `converter-failure`
- `runtime-assembly-required`
- `missing-related-resource`
- `corrupt-input`
- `unsupported-signature`
- `metadata-only`
- `none`

## Schema

`DqixAssetCapability` (alias `AssetCapability`) is a versioned additive record with:
asset identity, source hash, asset family, native signature, geometry/material/texture/animation
availability, preview status, reason code, detail, provenance, and confidence.

Unsupported rows remain visible; reason codes distinguish failure classes. No asset is silently dropped.
