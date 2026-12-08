# Runtime kind / object-index reconciliation

**Scope.** USA decomp and `ddebugging/dqix-equipment-trace.log`, party member
`n = 0`. `Kind` below means the value observed in the path-builder call's
`r2`; it is the Overlay 17 load-loop index, not a proven semantic equipment
name. Status labels are **proven**, **inferred**, **candidate**, or **unknown**.

## Static object table

`BuildOffsetTable02072e34(n, out)` computes `base = n * 12` and writes, in
table positions 0..10:

```text
[ n, base+19, base+20, base+21, base+22, base+23,
  base+25, base+27, base+28, base+29, -1 ]
```

For party 0, the complete mapping is therefore:

| load position / runtime kind | table field | BuildOffsetTable object index | status |
|---:|---|---:|---|
| 0 | f0  | 0  | **proven** |
| 1 | f4  | 19 | **proven** |
| 2 | f8  | 20 | **proven; not requested/observed here** |
| 3 | fc  | 21 | **proven** |
| 4 | f10 | 22 | **proven** |
| 5 | f14 | 23 | **proven** |
| 6 | f18 | 25 | **proven** |
| 7 | f1c | 27 | **proven** |
| 8 | f20 | 28 | **proven** |
| 9 | f24 | 29 | **proven** |

The terminating f28 value is `-1` and is not a load kind. Source:
`dqix-decomp/src/Combat/Main/BuildOffsetTable02072e34.cpp:18-30`.

## Runtime path observations

The trace records `r1 = 0` (party 0) and the requested kind in `r2` at
`0x02072e94`. The observed controlled resources are:

| kind | BuildOffset object | trace resource/path | semantic reading | status |
|---:|---:|---|---|---|
| 0 | 0  | `p_b162.nsbmd`; also `p_b209.nsbmd` in another change | body/base-looking model; trousers change has a secondary kind 1 | path and object mapping **proven**; “body” **candidate** |
| 1 | 19 | `p_p256.nsbmd` (secondary with `p_b209`) | secondary model/shadow-looking slot | path/object **proven**; role **unknown** |
| 3 | 21 | helm change enters `p_h030b.nsbmd` | helm-looking resource | path/object **proven**; role **candidate** |
| 4 | 22 | `p_h030a.nsbtx` | helm texture companion | path/object **proven**; role **candidate** |
| 5 | 23 | `p_g286.nsbtx` | gloves texture companion | path/object **proven**; role **candidate** |
| 6 | 25 | `p_r120.nsbtx` | shoes texture companion | path/object **proven**; role **candidate** |
| 7 | 27 | `p_m193.nsbmd` after helm load | material/mesh-looking companion | path/object **proven**; role **unknown/candidate** |
| 8 | 28 | `p_w024.nsbmd` | visible Rusty Sword resource | path/object **proven**; weapon role **candidate** |
| 9 | 29 | `p_s009.nsbmd` | visible Rusty Shield resource | path/object **proven**; shield role **candidate** |

Evidence anchors: sword kind 8 at trace lines 51-60 and 9214-9225;
shield kind 9 at 168291-168314; helm kinds 3/4/7 at 303230-303303;
body kind 0 at 415996-416019; gloves kind 5 at 520690-520713;
trousers kinds 0/1 at 666262-666303; shoes kind 6 at 776848-776871.
The trace's repeated draw hits are not additional load evidence.

## Overlay 17 load/draw comparison

`func_ov017_021b38c8` calls `func_02072afc` for eleven `objectIds`, then
iterates `i = 0..10`; the path builder receives `i`, and the loaded task is
stored in `tasks[i]` (`func_ov017_021b38c8.cpp:64-115`). Completion code calls
`BuildOffsetTable` and uses `table.v[i]` to select the object receiving that
task (`func_ov017_021b3e14.cpp:114-146`). Thus the numeric reconciliation above
is **proven** even when the resource's semantic role is not.

The draw routine independently names selected object indices
(`func_ov017_0218eafc.cpp:81-128`):

```text
shadowId    = idx*12 + 0x13  -> party 0 object 19
weaponId    = idx*12 + 0x14  -> object 20
shieldId    = idx*12 + 0x15  -> object 21
headId      = idx*12 + 0x1b  -> object 27
accessoryId = idx*12 + 0x1c  -> object 28
extraId     = idx*12 + 0x1d  -> object 29
```

These names are **proven variable names and draw paths**, not necessarily the
meaning of the corresponding runtime kind. In particular:

* trace kind **8** loads the sword, but maps to object **28**, whose draw local
  is named `accessoryId`; this is a direct **name/path conflict**, not proof
  that the sword is an accessory;
* trace kind **9** loads the shield, but maps to object **29**, whose draw
  local is named `extraId`; same conflict;
* trace kind **3** loads the helm, but maps to object **21**, whose draw local
  is named `shieldId`; same conflict;
* the statically named `weaponId` object **20** is table position/kind **2**,
  which is absent from the requested trace observations; its relation to the
  visible sword is therefore **unknown**, despite the variable name;
* kind **7** maps to object **27**, matching the draw local `headId`, but the
  trace path is `p_m193.nsbmd`, while the helm's primary model is kind 3
  `p_h030b.nsbmd`; the relationship is **candidate**, not a semantic proof;
* kind **1** maps to object **19**, matching `shadowId` by arithmetic, but the
  loaded `p_p256` path and draw behavior do not prove “shadow”; role remains
  **unknown**.

The draw code also draws object 19 only as the shadow object and conditionally
drops objects 20, 21, 27, 29, and 28. It does not establish names for objects
0, 22, 23, or 25. Their load paths are therefore only object/resource
relationships, with semantic labels **candidate** or **unknown** as above.

## Conclusion

**Proven:** runtime kind `i` is the Overlay 17 task slot; for party 0 its
object index is `[0,19,20,21,22,23,25,27,28,29]` by the table; the listed
trace paths were generated from the listed kinds. **Inferred:** none of the
draw-local names can be substituted for kind names. **Candidate:** visible
item labels (weapon, shield, helm, body, gloves, trousers, shoes) correlate
with paths, but not yet with the draw locals. **Unknown:** the semantic role
of kinds 1, 4, 5, 6, and 7, and why the visible sword/shield/helm paths occupy
objects whose draw locals are named accessory/extra/shield. No code, ROM, or
asset was modified.
