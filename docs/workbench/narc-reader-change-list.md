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
decoder)." Add one branch at the top of `ReadPac`, before the record walk. Do not remove the refusal
below it: a file that is neither NARC nor a Level-5 PAC must still be refused by name.

```csharp
public static List<PacEntry> ReadPac(byte[] data)
{
    List<PacEntry> entries = new List<PacEntry>();
    if (NarcReader.IsNarc(data))
    {
        NarcFile archive = NarcReader.Read(data);              // sets Error, does not throw
        Require(archive.Error == null, "NARC refused: " + archive.Error);
        foreach (NarcMember member in archive.Members)
        {
            PacEntry entry = new PacEntry();
            entry.Name = member.Name ?? ("member" + member.Index);   // stored name, else the index only
            entry.NameBytes = member.NameBytes;                        // see section 4
            entry.Data = member.Data;
            entry.Index = member.Index;
            entry.RecordOffset = member.RecordOffset;                  // new field, see below
            entry.DataOffset = member.AbsoluteStart;                   // new field, see below
            entry.Stride = member.Length;                              // a NARC has no per-member padding
            entry.Unknown = 0;                                         // no word on a NARC record
            entries.Add(entry);
        }
        return entries;
    }
    /* the existing Level-5 PAC walk, unchanged, with its refusal at the end */
}
```

Three fields the census reader does not have yet, because it only needs `Name` and `Data`:

| Field | Value | Why |
| --- | --- | --- |
| `NarcMember.NameBytes` | the raw name bytes from `BTNF`, Latin-1 | keeps the name's identity byte for byte |
| `NarcMember.RecordOffset` | `0x10 + 0x0C + index * 8`, the FAT record | the PAC walk reports a record offset; a NARC must too |
| `NarcMember.AbsoluteStart` | the data-section base plus `Start` | `Start` is relative to `GMIF + 8`, and `ReadPac` reports absolute offsets |

Do not pass the NARC name through `SafeMemberName` here. That guard belongs to export, and a display
name that fails it must not refuse the whole archive.

**`DqixCoverage` must change with it.** Line ~590 writes `RecordOffset`, `DataOffset`, `Stride` and
`RawNameBytesBase64` of exactly 64 bytes, because a Level-5 PAC name field is 64 bytes. A NARC name is
as long as it is. Write `NameBytes.Length` bytes and let the reader report the length; do not pad a NARC
name to 64 with zeros, which would invent bytes.

Measured reach of that one branch (`docs\specs\pac.md`, section 4): three `.pac` files are NARCs —
`event_lv5\inevent.pac` (2 members), `scenario\flditem.pac` (126) and `tmap\param.pac` (13). That is
**141 members** the direct-open path refuses today, including the first `.dat` members that a container
index can reach (`p_500.dat` … `p_514.dat`).

The branch does not touch the `.dat` family: `spell.dat`, `spell2.dat` and `battleaction.dat` are
Level-5 PACs and the existing walk already reads their 81 members (`docs\specs\pac.md`, section 5).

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

Agent 03's `docs/workbench/per-file-pass-2026-12-11.md` (older 1,141-row v3 pass, superseded;
fresh census measured 2026-12-15 on ROM SHA-256 `a5bbe96f...59b32` refuses 661 structure rows,
workspace `.../ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` checked by inventory with 7,521 files
matched) groups its 1,141 refusals as `animation`, `package`, `script` and `sound-defines`.
It has no `screen-layer` family and no count of 38.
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
