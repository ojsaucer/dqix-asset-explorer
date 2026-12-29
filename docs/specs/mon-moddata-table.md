# `mon_moddata.nat`

The initial 2026-12-11 stride-only note is superseded by the complete USA verification:
[monster-records-verified-2026-12-29.md](monster-records-verified-2026-12-29.md).

The table is a 4-byte header followed by 438 records of 64 bytes (`4 + 438 x 64 = 28,036`).
All 438 rows join one-to-one to `mon_data` and `mon_btldata` by the internal monster number.
It is a compact duplicate of selected battle fields, not an independent stats source. The linked
report gives each offset, width, status, comparison basis, packed-bit mapping, unresolved roles,
and the companion cross-reference.
