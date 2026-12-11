# Change list: `DqixAreaScenes.ReadScript`, file-length bound and raw-first read

Handover for the master. `DqixAreaScenes.cs` is master-owned, so this is the change list, not the edit.
Measured need: `docs/specs/script-opcodes.md` §1–§2.

## 1. The bound

Today, line 255:

```csharp
Need(start >= 16 && count <= 20000 && count <= (start - 16) / 4, "Scene instruction count limit.");
```

Two problems. The fixed `20000` never binds in this corpus (largest fitting count is 5,004), and the
`(start - 16) / 4` form refuses a file whose string pool is small but whose count would still fit the
whole file.

Replace with a bound taken from the file, and a refusal that names both numbers:

```csharp
int maxCount = (b.Length - 16) / 4;
Need(count > 0, "Scene instruction count is 0.");
Need(count <= maxCount, "Scene instruction count " + count + " does not fit in " + b.Length + " bytes (largest " + maxCount + ").");
Need(start >= 16 && start + length <= b.Length, "Scene string pool outside the file.");
```

Keep the per-instruction checks (`argc <= 128`, no crossing into the pool, tags 0–2). They are correct and
they catch the three real `.dat` files, which are not scripts.

## 2. Raw first, LZ only on failure

Three files — `scenario\str_inn.bin`, `bin\percol.bin`, `map\ineventdata3.bin` — were lost because their
first word is a count whose low byte is `0x10` or `0x11`, which looks like an LZ stamp. Three `.npc`
members (`D14npc.bin`, `S06npc.bin`, `S12place.bin`) fail the same way: their LZ size word is 0, so they
are not compressed at all.

Rule, at every call site that reads a member or a loose file:

1. Try the raw bytes.
2. If that throws, try LZ, and only when `b[0]` is `0x10` or `0x11` **and** the 24-bit size is between 32
   and 8 MiB **and** is not equal to the stored length.
3. If both fail, report both reasons by name. Never keep only the last one.

In C#, the size read must cast the bytes (`(int)b[1] | ((int)b[2] << 8) | ((int)b[3] << 16)`). A `byte`
shifted by 8 is 0 in Windows PowerShell 5.1, and the same mistake hid the LZ path in the census for one
run.

## 3. Effect

| Measure | Before | After |
| --- | --- | --- |
| script files read | 1,719 | **1,725** |
| instructions | 62,089 | **62,188** |
| refusals | 15 | **9**, all named in `refused-tables.md` |

The current totals are **2,463 files and 65,642 instructions**, with **6 refusals**. The three `.dat`
files were removed from the refusal list later: they are Level-5 PACs of 81 scripts
(`docs\specs\pac.md`, section 5). The 657 `.dat` members of the `.ambl` archives are LZ10 scripts and
are counted too (`docs\specs\script-opcodes.md` §1). Opcode coverage over the 2,463 scripts is **2,385
scripts (96.8%)** with a named or carried opcode; `0x03` (bare-name reference) and `0x12` (stored model
path) were proved after the earlier count of 2,156. The 78 scripts with no named opcode and the 60
unnamed opcodes are grouped in `docs\specs\script-opcodes.md` §6.3. The `0x74` body shapes are in
`docs\specs\placement-shapes.md`, and `0x6d` is proved there as the `.bmdj` placement count.

## 4. Acceptance

- `bin\apinfo.bin` reads 4,012 instructions; `bin\charapreset.bin` reads 30.
- `bin\spell.dat` is now split as a Level-5 PAC into 14 records, and each record reads as a script. It
  is no longer refused; a file that is neither NARC nor PAC is still refused by name.
- `scenario\str_inn.bin` reads 16 instructions; `bin\percol.bin` 17; `map\ineventdata3.bin` 17.
- `D14.npc`, `S06.npc`, `S12.npc` read both members each.
