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

## Next step for R1 (not done)

Index archive members as catalog rows:

- Walk packages once and record member identity (`package path!member path`), family and size into a
  cached index under the workspace (`catalog-members.json`), keyed by the package's full hash so it
  can be verified and rebuilt.
- Build it in the background with progress, never on the UI thread; reuse it on later opens.
- Merge the member rows into the same search and filter, so `p_h050a` finds the model inside
  `chara.chr` and opens the 3D models tab on it.

Until that exists, the catalog is honest about what it can see: files, not members.
