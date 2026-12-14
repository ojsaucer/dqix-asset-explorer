# Group 11 — NPC and map event archives (`.npc`, `.mse`, `.cmed`)

**Count:** 98 files, 488,012 bytes.

| Extension | Files | Bytes | First four bytes | Members the container names |
| --- | ---: | ---: | --- | --- |
| `.npc` | 74 | 302,684 | `NARC` | `<area>npc.bin`, `<area>place.bin` |
| `.mse` | 12 | 64,524 | `NARC` | `<map>.bmed`, `<map>.cmed` |
| `.cmed` | 12 | 61,804 | `NARC` | (member of `.mse`) |

**State:** explained by the member names in the container's own table.

## Where they sit

| Extension | Path | Example |
| --- | --- | --- |
| `.npc` | `UNPACKED/data/data/scenario/*.npc` | `C01.npc`, `M09.npc` |
| `.mse` | `UNPACKED/data/data/map/*.mse` | `M09M15E1.mse`, `M12M10E1.mse` |
| `.cmed`, `.bmed` | extracted members of those `.mse` | `M09M15E1.cmed`, `M09M15E1.bmed` |

## What the parent says about the member

This group is the clearest case of a parent naming its members. `M09.npc` is a NARC whose `BTNF`
name block reads `M09npc.bin` and `M09place.bin`; `C01.npc` reads `C01npc.bin` and `C01place.bin`.
`M09M15E1.mse` is a NARC whose name block reads `M09M15E1.bmed` and `M09M15E1.cmed`. So the parent
declares two members, whose names say what they are: NPC definitions and NPC placement, or a map
event script and its companion data.

## Evidence

1. **`NARC` magic with `BTAF` and `BTNF` tables**, i.e. the standard Nitro container that
   `DqixAssetContainers` already opens. Member count 2 in every `.npc` checked.
2. **Member names in the name block**, quoted above. This is the game's own naming, not a guess
   from the leaf extension.
3. **`.bmed` is already explained** as the script container (group 2): `F20M00E1.bmed` decodes to
   opcode rows and the strings `F20M00E1.chr` and `copy`.

## What it is, and what it is not

**It is** per-area content in a NARC wrapper: who stands where (`.npc`), and what happens on a map
event (`.mse` → `.bmed` + `.cmed`).

**It is not** a new format. Three of the four artefact kinds here are standard NARC containers that
the tool already lists and extracts; the fourth (`.bmed`) is the script container of group 2.

## What a reader gains

A cheap win: 74 of the 98 files need only an extension entry to be counted as packages, and the
26 `.mse`/`.cmed` files open as packages the same way. It also gives the map path an NPC list,
which the map preview does not have today.

## The one experiment that settles it

Open `C01.npc` with the package reader and extract both members; then check whether
`C01place.bin` ids appear in `C01M*.bmdj` placements. If they do, the NPC placement is joined to
the map script and the group stops being an island.
