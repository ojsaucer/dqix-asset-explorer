# Feature status

Living record for the feature-delivery phase. Four states are kept apart on purpose,
because they are different claims:

- **Implemented** - the code path exists and is reachable from the product surface.
- **Synthetically verified** - an automated suite exercises it on constructed input, and
  that suite is green in the ROM-free gate.
- **Real-data verified** - it has been run against an accepted owner bundle and the
  measured numbers are recorded in a receipt. Nothing in this repository is in this state
  yet; that is what the bundle unlocks.
- **Manually accepted** - a person has used it on real data and said so.

A row may be implemented and synthetically verified while real-data verification is
outstanding. It is never marked verified on the strength of a synthetic fixture.

| Capability | Implemented | Synthetically verified | Real-data verified | Manually accepted |
| --- | --- | --- | --- | --- |
| All Files: resource identity by full source path, ancestry and native id | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: lazy enumeration that skips reparse points | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: bounded, streamed hexadecimal inspection and ranges | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: guarded export (workspace containment, no overwrite, streamed hash) | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: batch extraction with identity column and escape refusals | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |

## What the identity change replaced

Before this cycle the All Files surface identified an entry by its path for listing but
carried no identity beyond it: `DqixAllFileEntry` held only `RelativePath`, `FullPath`
and `Length`, the status line printed the leaf-level path with no ancestry, and nothing
counted two files that share a leaf name. A resource is now identified by its
workspace-relative full source path, with the container chain recorded separately and a
native identifier carried when a container knows one. Leaf names remain display labels.

## Still identified by leaf name

`DqixModelResources.cs` names animation rows with `Path.GetFileName(path)` in four
places. That is the next identity correction and is not claimed here.

## Outstanding real-data work per item

Every row above needs an accepted owner bundle for real-data verification. Nothing else
is missing for the synthetic state; the bundle is required only for certification, and a
single missing artifact blocks that one item's certification rather than the workstream.
