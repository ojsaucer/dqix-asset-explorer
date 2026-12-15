# Native browse and export proof (COV-02)

Tool: `tests/census/DqixCensusExportProof.cs`, driver
`tests/census/Invoke-DqixCensusExportProof.ps1`. Run on 2026-12-11 against the retail ROM
and `%TEMP%\a03-census-v4\census.csv`. Exit 0. Outputs:
`%TEMP%\a03-proof\export-proof.csv` and `export-proof.json`. The ROM is read in place; no
second copy of the corpus is made and no byte is written to the output folder.

**Correction measured 2026-12-15.** Fresh census run against
`C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds` (SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, 268,435,456 bytes), output
`C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/census.csv` and
`census-summary.json`. Refused rows are **661** (633 unique contents), all with a stated cause;
not 1,141. The census reads the ROM only; the universal inventory recheck used accepted workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` (7,521 UNPACKED files
matched). Refusal records in `ArchiveRefusals` are 189 (179 LZ10 wrapper + 10 PAC NUL).

## Result

| Measure | Value |
|---|---:|
| Occurrences | 70,211 |
| FAT-entry rows | 7,516 |
| Container-member rows | 62,695 |
| Bytes available | 70,211 |
| Identity resolved | 70,211 |
| Ancestry resolved | 70,211 |
| SHA-256 records checked | 70,211 |
| SHA-256 matched | 70,211 |
| SHA-256 mismatched | 0 |
| FAT rows re-read from the ROM and re-hashed | 7,516 |
| Refused rows | 661 |
| Refused with a cause | 661 |
| Refused without a cause | 0 |
| Problem rows | 0 |
| Total bytes named | 487,482,319 |

The 7,516 FAT rows are re-read from the ROM at their offset and hashed again; all match.
A member row is checked against its parent occurrence id and its depth (parent depth + 1);
the parent must be a census row. A GPC2 parent stores compressed members, so a member
offset counts inside the decoded payload, not the stored container, and no size bound is
applied across that boundary. The member SHA-256 is the hash of the decoded bytes.

## Refusals

Every refused row now carries its full cause in `structure_detail` in `census.csv` and in
the proof report. The cause is the reader's own message, for example a refused container
signature or a refused member stream. No refusal is counted as a pass.

Independent member re-reads exist elsewhere and stay separate: the text export re-read
6,245 item-table rows from the ROM, and the item-side export re-read 5,050 drop and
placement rows. Those numbers are not added to the 70,211 above.

## Native and decoded export

The census states both. A native row is a row whose family the frozen ledger proves read
(65,814 occurrences); a decoded-export row is a row whose family the ledger proves has a
converted export (64,312). The proof report does not merge the two, and no row is called
decoded because a family representative was.

## Reachability of uninterpreted resources

An occurrence with no reader keeps its bytes, identity, ancestry and SHA-256, so the
universal file viewer can reach it by its occurrence id. This proof checks that identity
path; it does not open the window on the owner's desktop.

## Output

The driver reads the census into memory (70,211 rows), checks every row, then writes
export-proof.csv and export-proof.json. Those two reports are the only files written.
