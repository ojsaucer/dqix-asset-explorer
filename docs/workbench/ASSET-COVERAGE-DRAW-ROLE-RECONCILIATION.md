# Asset coverage: draw-role reconciliation

**Scope.** Read-only reconciliation of the USA decomp and
`ddebugging/dqix-equipment-trace.log`. “Kind” means the `r2` index observed at
the model path builder (`0x02072E94`). “Object” means the party-object index
produced by the USA offset table. Status is one of **proven**, **inferred**,
**candidate**, or **unknown**.

## Evidence model

The USA `BuildOffsetTable02072e34` source constructs, for party `n`, the
object sequence:

```text
n, 12n+19, 12n+20, 12n+21, 12n+22, 12n+23, 12n+25, 12n+27, 12n+28, 12n+29, -1
```

Overlay 17 loads tasks by loop index and stores them in `tasks[i]`; completion
uses the same table to select the receiving object. Therefore, for party 0,
kind `i` maps to the object in row `i`. This is **proven** arithmetic and
data-flow, not a semantic slot declaration.

| kind | object | USA draw local/name | current role assessment |
|---:|---:|---|---|
| 0 | 0 | no named draw local | **candidate** body/base |
| 1 | 19 | `shadowId` | **unknown**; path can be secondary model |
| 2 | 20 | `weaponId` | **unknown** in this trace; no controlled path observation |
| 3 | 21 | `shieldId` | **candidate** helm path, but name conflicts |
| 4 | 22 | no named draw local | **candidate** helm texture companion |
| 5 | 23 | no named draw local | **candidate** gloves texture companion |
| 6 | 25 | no named draw local | **candidate** shoes texture companion |
| 7 | 27 | `headId` | **candidate** material/mesh companion |
| 8 | 28 | `accessoryId` | **candidate** sword; physical role not proven |
| 9 | 29 | `extraId` | **candidate** shield; physical role not proven |

The terminal `-1` is not a load kind (**proven**).

## Trace-to-object reconciliation

The path hook logs `r1=0` (party 0), `r2=kind`, and the generated resource.
Representative evidence is:

* kind 8 at log lines 52 and 9202, with `p_w024.nsbmd` completed by the
  `PATH_WRITE` sequence at lines 9213–9225 (**proven load/resource relation**);
* kind 9 at line 168291 (**proven kind observation**; the corresponding path
  is the controlled shield resource in the trace set);
* kinds 3, 4, and 7 at lines 303230–303303, producing `p_h030b.nsbmd` and
  `p_h030a.nsbtx` (**proven path observations**);
* kind 0 at 415996–416019 (`p_b162.nsbmd`), kind 5 at 520690–520713
  (`p_g286.nsbtx`), kinds 0/1 at 666262–666303 (`p_b209` plus secondary
  resource), and kind 6 at 776848–776871 (`p_r120.nsbtx`).

The load sequence proves that the path builder was asked for those resources.
It does **not** prove that the resource contributes visible geometry, which
draw branch consumes it, or which body attachment/bone it occupies.

## Draw-name conflicts

The USA `func_ov017_0218eafc` draw source names selected IDs as follows:

```text
shadowId    = 12n+19   (object 19 for party 0)
weaponId    = 12n+20   (object 20)
shieldId    = 12n+21   (object 21)
headId      = 12n+27   (object 27)
accessoryId = 12n+28   (object 28)
extraId     = 12n+29   (object 29)
```

These are **proven variable names and draw paths**, but they are not proven
semantic names for the load kinds. Consequently:

* kind 8 → object 28 → `accessoryId` conflicts with the observed sword path;
* kind 9 → object 29 → `extraId` conflicts with the observed shield path;
* kind 3 → object 21 → `shieldId` conflicts with the observed helm path;
* the source name `weaponId` points to object 20/kind 2, while the observed
  sword is kind 8/object 28.

The safest conclusion is **proven** kind/object mapping, **candidate** visual
labels from controlled resource changes, and **unknown** physical draw role.
Do not rename object 28 or 29 to weapon/shield solely from filenames or local
variable names.

## What would prove the physical visual role?

### Preferred additional trace hook

Add a read-only execution hook at the first object-selection/draw dispatch in
`func_ov017_0218eafc`, not only at its current entry (`0x0218EAFC`). Record,
for each party member and frame:

1. the selected object ID and the branch/local ID (`weaponId`, `shieldId`,
   `accessoryId`, or `extraId`);
2. the object pointer and its model/render-task pointer;
3. the task index or resource-path pointer that created that model; and
4. whether the branch submits geometry (including the conditional-drop flag).

A controlled run changing only the sword, followed by one changing only the
shield, would prove role when the changed resource’s pointer/hash is observed
at the corresponding submitted draw call. The existing repeated
`party-draw` lines only show loop activity (`r1` values 0, 2, 3); they contain
none of these identities and are therefore insufficient.

### Static proof alternative

A USA decomp/disassembly data-flow slice can close the gap if it follows each
of objects 20, 21, 28, and 29 from task completion through the draw dispatch
to the model/geometry submission, including conditional visibility and any
object-to-object texture transfer. A source-level assignment is enough only
when it reaches the render call; a local variable name alone is not.

## Status summary

* **Proven:** kind `i` is the Overlay 17 task/load index; party-0 mapping is
  `[0,19,20,21,22,23,25,27,28,29]`; listed trace paths are generated by the
  listed kinds; draw-local names and their object arithmetic exist.
* **Inferred:** none. In particular, “sword means `weaponId`” is not a valid
  inference against the observed kind 8/object 28 path.
* **Candidate:** kind 8 is the visible sword resource and kind 9 the visible
  shield resource; kind 3/4/7 are helm-related candidates.
* **Unknown:** which physical draw submission consumes object 28 or 29, and
  whether the source names describe current semantic roles, legacy names, or
  intermediate render attachments.

No code, ROM, save data, or assets were modified.
