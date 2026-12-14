# The `BMBL` wording fix — a note for the app agent

Short note. Read it top to bottom and do the steps in the order given. **This note changes no
application file.** Research only, per `research/unidentified/README.md`.

## The fact

`BMBL` is an area **script**. `DqixAreaModelManifest` reads it for `0x65` scene groups (a name and a
position) and `0x6c` resource keys (texture-bank names). It holds no vertex, no triangle and no count of
either.

The collision geometry is the area's **`.col2`** resource, the one the loader builds as
`ARC:/<name>.col2`. Its layout is proven: a 60-byte header, then 28-byte triangle records, then three
cell-lookup arrays (see [`14-col2-record-layout.md`](14-col2-record-layout.md)).

The tool does not export `.col2` yet. The sentence that must go is the one that puts the geometry *in*
`BMBL`, because it says the wrong thing about where the data is and it will still be wrong after the
exporter lands.

## The sentence to use

Long form, for prose and for the report note:

> The collision surface is the area's `.col2` resource, not the `BMBL` block. `BMBL` is the area script
> that names the resources; the geometry is in `.col2`, as 28-byte triangle records.

Short form, for the UI:

> Geometry export writes the placed models only; the collision surface is the area's `.col2` file,
> which this tool does not decode yet.

Empty-file sentence:

> Model geometry only: collision is the area's `.col2` file, which is not decoded yet, so the collision
> file is empty.

Do not write "BMBL collision surface" in any form. Do not write "not in the map archives": the `.col2`
**is** in the map archive (`.amdj`).

## The ten places

| # | File | Line | Current text | Replace with |
| ---: | --- | ---: | --- | --- |
| 1 | `DqixAreaScenes.cs` | 1837 | `the collision surface (BMBL) is not decoded` | `the collision surface is the area's .col2 file, which is not decoded yet` |
| 2 | `DqixAreaScenes.cs` | 1973 | `Model geometry only: collision (BMBL) is not decoded, so the collision file is empty` | the empty-file sentence above |
| 3 | `Test-DqixUiSmoke.ps1` | 67 | regex `collision surface \\(BMBL\\) is not decoded` | regex for `collision surface is the area's .col2 file, which is not decoded yet` |
| 4 | `Test-DqixUiSmoke.ps1` | 68 | regex `collision \\(BMBL\\) is not decoded` | regex for `collision is the area's .col2 file, which is not decoded yet` |
| 5 | `DqixMapGeometryExport.cs` | 79–80 | `The collision surface is the BMBL block, which this loader reports but does not decode` | `The collision surface is the area's .col2 resource, which this loader names but does not decode` |
| 6 | `DqixMapGeometryExport.cs` | 143–144 | `The collision surface is the BMBL block,\r\n# which this tool does not decode` | keep the words `no collision model geometry` (a test matches them) and add `Collision is the area's .col2 file, which is not decoded yet` |
| 7 | `DqixMapGeometryExport.cs` | 178 | `Collision is the BMBL block, which this tool reports but does not decode` | the long-form sentence above |
| 8 | `Test-DqixMapGeometryExport.ps1` | 103 | `The BMBL collision surface is not decoded by this tool` | `The collision surface is the area's .col2 file, which is not decoded by this tool` |
| 9 | `docs/workbench/feature-status.md` | 311–313 | `the collision surface is the BMBL block` | the long-form sentence |
| 10 | `docs/workbench/v1-plan.md` | 102–103 | `The collision surface is not in the map archives of this ROM` | `The collision surface is in the map archives: one .col2 per area. The exporter does not decode it yet.` |

Two more, same change, lower risk — do them with step 3 of the order below:

| File | Line | Current text |
| --- | ---: | --- |
| `docs/workbench/whole-rom-coverage.md` | 113 | `the BMBL block is not decoded` |
| `tests/registry.json` | 1491 | the `Note` field quotes `the collision surface is BMBL, which this tool does not decode` |

## The order, so the gate never goes red

**Step 1 — one commit: the UI and the UI test together.**
Rows 1, 2, 3 and 4. `Test-DqixUiSmoke.ps1` matches the current sentence **verbatim**
(`-match '... collision surface \(BMBL\) is not decoded'`). Change `DqixAreaScenes.cs` alone and the
gate fails; relax the test alone and the check stops checking. Change both in one commit. Keep the
test's shape: it must still match the sentence that the UI actually prints, and it must still fail if
that sentence loses the `.col2` claim.

**Step 2 — one commit: the exporter and its test together.**
Rows 5, 6, 7 and 8. `Test-DqixMapGeometryExport.ps1:102` asserts the OBJ comment contains
`no collision model geometry`, so keep that phrase in the new comment. Line 103 prints the sentence the
test itself reports, so it changes with the comment.

**Step 3 — one commit: the three workbench documents and the registry note.**
Rows 9, 10, plus `whole-rom-coverage.md:113` and `tests/registry.json:1491`. Do these last: the
registry note describes what the tests assert, so it must quote the new text, not the old. The
`v1-plan.md` row is a factual correction as well as a wording fix — that file currently says the
collision surface is not in the map archives, which is false.

After step 3, run `Test-DqixPublicReadiness.ps1` once. It is the only check that covers all three
steps, and it is ROM-free.

## What not to do

- Do not change the behaviour of the collision file in the same commit as these sentences. The
  exporter still writes an empty collision OBJ, and every sentence above says so.
- Do not delete the `.collision.obj` output or the `CollisionDecoded` field. They are the honest state
  and a test reads them.
- Do not add "BMBL" to a user-facing sentence as a synonym for collision. If the script needs a
  mention, name it as the script that lists resources.
