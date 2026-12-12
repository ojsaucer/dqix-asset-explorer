# The 1,105 refused archive reads, largest class first

The capability matrix records 1,105 census occurrences that no reader opens. They are not one problem.
Measured classes (`refusal-classes.csv`, 1,105 = the sum of the rows below):

| class | rows | what it is |
|---|---|---|
| **bit-length-prefixed** | **628** | a container this project does not read |
| lz10-decoded | 444 | payload opens after LZ10, contents still not read |
| unexplained | 14 | no rule fits yet |
| plain-table | 12 | a table with no header |
| pac-chain | 5 | a PAC whose records name further PACs |
| gpc-prefixed | 2 | a GPC container behind a prefix |

## The largest class: bit-length-prefixed, 628 rows

These are **345 `.pac` files under `data/data/ani` and 283 `.bmmp` files**. Both hold the same header law.

Header law, tested on all 628 rows:

    u32 at offset 0 = (file size << 3) | kind

| test | result |
|---|---|
| `u32 >> 3` equals the file size | **628 of 628** |
| low 3 bits | 1 on 498 rows, 2 on 28 rows, 3 on 102 rows |

That is a proved wrapper: every one of the 628 rows states its own size in the first word, and the three
low bits split them into three variants. It is **not** a decode of the contents.

After the header comes one `0x00` byte and then NUL-separated name pieces. On 126 rows the pieces join to
a known member name:

| joined extension | rows |
|---|---|
| `.bncg` | 76 |
| `.NCGR` | 40 |
| `.NCER` | 40 |
| `.bncl` | 34 |
| `.bnsc` | 16 |

So at least 126 of the 628 rows are **small picture archives**: cell graphics, cell screens, cell
palettes and screens in the usual Nintendo DS forms. The other 502 keep the header law but do not give a
name in the first 4,096 bytes; what follows is not identified here.

Example, `data/data/ani/bg_cm_ec.gp2!bg_cm_ec.pac`, 22,288 B:

    81 b8 02 00 00 63 6d 5f 65 79 65 63 6f 00 6c 5f 63 68 61 72 61 2e 00 62 6e 63 67 00 ...
    (size<<3|1)  0  'cm_eyeco'  0 'l_chara.'  0 'bncg' 0 ...

## What is proved here and what is not

Proved: the header law on 628 of 628 rows, and the three low-bit variants.
Not proved: where the records start, how long each one is, and how the name pieces bind to records.
Nothing is promoted. The rows stay refused with a sharper reason: "bit-length-prefixed container;
header law proved, records not read".

## Next step, in order

1. Find the record table after the name pieces on the 126 named rows, and prove it on all 126.
2. Only then read the records, and check the picture readers in the application on one of them.