## Player preview contract (Worker D)

### Interfaces

- `IPlayerPreviewConfiguration`
  - `ConfigurationId`
  - `TargetSkeletonId`
  - `Parts`
- `IPlayerPreviewScene`
  - `ConfigurationId`
  - `AcceptedParts`
  - `RejectedParts`

### Validation rules

1. Skeleton compatibility must be checked before a part is accepted.
2. Transforms with a zero scale component are rejected.
3. Missing parts are reported in `RejectedParts`.
4. Animation clips are attached only when evidence or explicit user selection supports them.
5. The scene reports `AcceptedParts`, `RejectedParts`, `AcceptedAnimations`, and `RejectedAnimations`.

### Frame capture

- `CaptureFrame()` returns a deterministic diagnostic string based on accepted parts.
- Rest pose status is `rest-pose-ready` when at least one compatible part is accepted.

### Provenance

Every configuration carries `Provenance` and `Confidence`. Automatic slot semantics are not claimed.