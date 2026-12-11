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

## 6. What the change buys

24,679 members in 4,129 containers, 52 of them containers, 47 `BTP0` members, all 2,683 `.chr` files and
all 7 `.nsarc` files, with zero refusals from the reader during the census.
