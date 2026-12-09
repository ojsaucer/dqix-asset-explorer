# Catalog notes (R1)

## What exists now

`DqixResourceCatalog` classifies a prepared file from its name and extension, gives it a family and
the capability level that family reaches, and the All Files panel shows the result with a search box
and a family dropdown. Search is a case-insensitive substring over the relative path. The view is
filtered; the catalog itself keeps every row, so a filtered-away identity is never lost.

## Real-ROM measurement (owner's USA image, prepared build `b-50987fd22d0f-35e64eab`)

- 7,521 files indexed from `UNPACKED`, load 1,140 ms, no disk I/O per file beyond the enumeration.
- Families found: package 4,480, map 1,350, unknown 1,668, text 14, movie 6, audio 3.
- Search `p_h050a`: **0 hits**. Family `texture`: **absent**.

## The gap this measurement exposes

Model and texture files do not exist as separate files in the prepared tree: they are members of
`.chr`/`.gp2` packages. A file-level catalog therefore cannot reach the two families the tool
supports best, and a user searching for a model name gets nothing. R1 is not satisfied by a
file-level catalog alone.

## Member index (done)

Index archive members as catalog rows:

- Walk packages once and record member identity (`package path!member path`), family and size into a
  cached index under the workspace (`catalog-members.json`), keyed by the package's full hash so it
  can be verified and rebuilt.
- Build it in the background with progress, never on the UI thread; reuse it on later opens.
- Merge the member rows into the same search and filter, so `p_h050a` finds the model inside
  `chara.chr` and opens the 3D models tab on it.

Until that exists, the catalog is honest about what it can see: files, not members.

## Member index (implemented)

Every package is opened once and its members recorded as catalog rows. The index is cached beside
the prepared data as `catalog-members-1.tsv`, with the package count in the header, so a cache from
another build is refused instead of trusted. It is built on a worker thread, never on the UI thread.

Measured on the owner's ROM (build `b-50987fd22d0f-35e64eab`):

- 4,480 packages, **74,511 members**, build **54.1 s** (one time), cache **4.2 MB**.
- Cache load into the panel: **116 ms**.
- Search `p_h050a`: **48 ms**, 2 member hits, shown as `package!member`.
- Choosing the first hit returns `data/data/pack_lv5/chara_pc.gp2!p_h050a.nsbmd` and selects that
  package, so the member list, hex view and export controls point at the right container.
- Search `nsbtx`: **11 ms**, capped at 400 member rows.

Member hits appear in the lower list with the package path as context; the status line reports the
file hits and the member hits separately. Record-to-slot binding is still not interpreted.

## Packaged text tables (done, R3)

The text tab lists loose `str_*.bin` / `.mes` files and, from the cached member index, the members
whose name starts with `str_` or ends with `.mes`. A name proves nothing: `str_ark_de.nat` inside
`str_ark.gp2` is not a table. So each candidate is read once on a worker thread and listed only when
its bytes parse as a table. The parse is the filter; the panel never shows an empty table for a
member it could not read.

Real-ROM measurement (same build):

- 14 loose tables, 1,101 strings, 157 ms.
- 910 packaged candidates read, **96** kept as tables, 5,406 strings in total; 0.43 s for the whole
  pass, because each package is read once and the result is held.
- First packaged table: `data\data\bin\menu\str_fms.gp2!str_fms_de.bin`, 29 strings, ASCII block,
  30 record slots.
- Cross-table search `Prinz`: **20 ms**, 8 hits across 110 tables.
- Record CSV for that table: 1,720 bytes; JSON 2,198 bytes.

Still open for R4: the command records that bind a string to a menu slot are not decoded, so the
order is the string order in the file. The JSON says that in a `slotBinding` field.
