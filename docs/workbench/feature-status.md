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
| Model/animation: clip identity by source path, ancestry and native kind | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Model/animation: duplicate clip file names counted and surfaced | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |


## What the identity change replaced

Before this cycle the All Files surface identified an entry by its path for listing but
carried no identity beyond it: `DqixAllFileEntry` held only `RelativePath`, `FullPath`
and `Length`, the status line printed the leaf-level path with no ancestry, and nothing
counted two files that share a leaf name. A resource is now identified by its
workspace-relative full source path, with the container chain recorded separately and a
native identifier carried when a container knows one. Leaf names remain display labels.

## Animation identity (cycle 2)

The four inventory sites in `DqixModelResources.cs` that built a clip row with
`Name = Path.GetFileName(path)` now build it through `DqixAnimationIdentity.Create`,
which keeps the leaf as a display label and adds the workspace-relative source path
(`Identity`), the container chain (`Ancestry`) and the native kind (`NativeId`, `(none)`
when unknown - never a zero id). Ordering keys moved from the leaf to the identity, so
two clips that share a file name keep a stable order instead of collapsing into one
indistinguishable row. A duplicated clip file name is counted
(`DuplicateLeafCount`) and appended to `AnimationBinding` when it occurs, so the surface
says out loud that two rows share a name and are distinct by source path.

The identity primitives live beside the model index rather than beside
`DqixResourceIdentity`, because several suites compile the model helper set without the
All Files helper; the meaning of the two is the same.
## Outstanding real-data work per item

Every row above needs an accepted owner bundle for real-data verification. Nothing else
is missing for the synthetic state; the bundle is required only for certification, and a
single missing artifact blocks that one item's certification rather than the workstream.
