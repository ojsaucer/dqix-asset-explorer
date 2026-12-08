# Player assembly evidence (Worker C) and preview (Worker D)

Status: schemas and validation surfaces implemented. Automatic slot semantics are not claimed.

## Schemas

- `DqixPlayerAssemblyPart`, `DqixPlayerAssemblyEvidence`
- `DqixPlayerAssemblyCompatibility`
- `DqixPlayerPreviewConfiguration`, `DqixPlayerPreviewScene`
- `DqixPlayerPreviewPartBinding`, `DqixPlayerPreviewRejection`

Candidate slot mappings must be labelled `proven`, `inferred`, `candidate`, or `unknown`.
The preview scene reports accepted and rejected parts/animations explicitly.
No complete player is invented from visually similar parts.
