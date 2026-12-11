# NARC reader: change list for the master

The reader is written and measured (`tests\v1-01\Measure-DqixNarcCensus.ps1`,
`docs\workbench\narc-census.md`). It is not in the app, because the structure check and the direct-open
path are master-owned files. This is the whole change, in the order it must land.

## 1. New reader file

Add `DqixNarc.cs` at the repository root, next to `DqixGpcVerifier.cs`. It is the `NarcReader` class
already used by the census (stamp, order `0xFFFE`, version `0x0100`, size, block `0x10`, count 3,
`BTAF`, `BTNF`, `GMIF`; 8-byte FAT entries relative to `GMIF + 8`; every offset bounded). Register it in:

- `CompileAll2.ps1` (compiled helper list),
- the startup fingerprint list,
- `dqix-release-files.json`,
- and classify it in `DqixPreparationStages.ps1` as application-only, because it produces no stage
  output.

## 2. Direct-open path

`DqixGraphics.ReadPac` ends with "Unsupported PAC header (tdata packs and NARC require another
decoder)." Add a NARC branch before that refusal:

```
if (NarcReader.IsNarc(data)) -> members with names "member<index>", ancestry "<file>/member<index>"
```

Do not remove the refusal for other formats. Only NARC gets a branch.

Measured reach of that one branch (`docs\specs\pac.md`, section 4): three `.pac` files are NARCs —
`event_lv5\inevent.pac` (2 members), `scenario\flditem.pac` (126) and `tmap\param.pac` (13). That is
**141 members** the direct-open path refuses today, including the first `.dat` members that a container
index can reach (`p_500.dat` … `p_514.dat`).

## 3. Structure check

`DqixCoverage` already labels a container `NARC` at the magic check (around line 765), but it does not
list the members. After the reader is registered, give the `NARC` node the same child walk as `PAC`,
with names from the FAT order and an ancestry that includes the parent member name:

```
btarc.nsarc/member43/member4
```

Nested NARCs recurse to the same depth the census uses (4; the ROM needs 3).

## 4. Name table

The reader parses `BTNF` (folder table at the FNT start, root id `0xF000`, control byte plus Latin-1
name, u16 subfolder id). All 24,679 members in the prepared workspace carry a name. The index stays the
identity and the name sits beside it. A NARC that ships no names falls back to `member<index>`; do not
turn that fallback into a fabricated name.

## 5. Registry and gate

- `Measure-DqixNarcCensus.ps1` is a measurement script, not a `Test-Dqix*.ps1`, so it needs no registry
  row. If it becomes a suite, it needs a row with `Gate: false` and honest evidence.
- If the reader lands as `DqixNarc.cs`, a new contract suite should cover: a valid NARC, a truncated FAT,
  a size mismatch, and one nested NARC. Name it and register it in the same commit as the reader.

## 6. Catalog label: "screen-layer" does not match a family

Agent 03's `docs/workbench/per-file-pass-2026-12-11.md` groups its 1,141 refusals as `animation`,
`package`, `script` and `sound-defines`. It has no `screen-layer` family and no count of 38.
The numbers that exist here are: `RCSN` (NSCR) **0** anywhere in the tree, `SCRN` **149** PAC members,
`CHAR` 96, `PALT` 83, `.lia` **8** files. None is 38.

**Ask: relabel the family to `screen` and group `.bncg`, `.bncl` and `.bnsc` together.** Those are the
files that exist, and together they compose into a picture: 149 `.bnsc` screens, 96 `.bncg` tile banks
and 83 `.bncl` palettes in this workspace. All 149 screens compose with zero failures
(`docs/workbench/bnsc-viewer-wiring.md`). The counts and the proof go with the label, so the browser
shows a family that can be counted and drawn. A family name that no file matches is worse than no
label.

## 7. What the change buys

24,679 members in 4,129 containers, 52 of them containers, 47 `BTP0` members, all 2,683 `.chr` files and
all 7 `.nsarc` files, with zero refusals from the reader during the census.
