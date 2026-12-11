# Item prices

Settled on the USA ROM (`YDQE`) by `tests/tables/itemprices/Invoke-DqixItemPrices.ps1` and
`tests/tables/itemprices/DqixItemPrices.cs`. The price rule below is measured from the bytes and
checked against public shop lists; every field that the check does not settle is marked raw.

## Table ids

| Id | Member | Head | Records |
|---|---|---:|---:|
| `data/data/prm/itemdt_w.gp2!itemdt_w_en.nat` | weapons | 32 B | 268 |
| `data/data/prm/itemdt_s.gp2!itemdt_s_en.nat` | shields | 32 B | 45 |
| `data/data/prm/itemdt_b.gp2!itemdt_b_en.nat` | body armour | 32 B | 183 |
| `data/data/prm/itemdt_u.gp2!itemdt_u_en.nat` | legwear | 32 B | 85 |
| `data/data/prm/itemdt_h.gp2!itemdt_h_en.nat` | headgear | 32 B | 132 |
| `data/data/prm/itemdt_a.gp2!itemdt_a_en.nat` | gloves | 32 B | 78 |
| `data/data/prm/itemdt_l.gp2!itemdt_l_en.nat` | footwear | 32 B | 101 |
| `data/data/prm/itemdt_d.gp2!itemdt_d_en.nat` | accessories | 32 B | 52 |
| `data/data/prm/itemdt_t.gp2!itemdt_t_en.nat` | tools | 32 B | 234 |

The nine counts sum to 1,178, the item-name record count. The head's u16 at `+0x00` holds the
record count in its low 12 bits; the equipment stats section follows the records, so a reader
that walks to the end of the member reads that section as records. `itemdt_def.nat` (15,780 B)
is not read here and stays raw.

## Record layout (32 bytes)

| Offset | Size | Field | State |
|---:|---:|---|---|
| +0x00 | 2 | two action numbers (252 = none) | raw |
| +0x02 | 2 | second action number | raw |
| +0x04 | 2 | **item id** | proved (matches `itemname` ids) |
| +0x06 | 2 | **price word** | proved for coded rows |
| +0x08 | 2 | **buy price or its code** | proved |
| +0x0A | 2 | 0 on every record read | raw |
| +0x0C | 4 | differs per record | raw |
| +0x10 | 4 | differs per record | raw |
| +0x14 | 4 | differs per category | raw |
| +0x18 | 4 | differs per record | raw |
| +0x1C | 4 | differs per record | raw |

## The buy price

`+0x08` is either a literal buy price or one of four codes applied to `+0x06`:

| `+0x08` | Buy price | Records |
|---|---|---:|
| `0xFFFF` | `2 x +0x06` | 731 |
| `0xFFFE` | `2 x +0x06 + 1` | 4 |
| `0xFFFD` | `2 x +0x06 - 1` | 2 |
| `0xFFFC` | `10 x +0x06` | 108 |
| other (literal) | that value | 4 |
| `0x0000` | no shop price; `+0x06` is raw | 329 |

The four literal rows are bamboo lance 85 and halberd 11,200, which match published shop prices,
and lightning conductor 15,800 and hero spear 39,000, which no shop list confirms (the hero spear
is a chest-only item). Two of the four are proved, two are not.

## The sell price

Sell price is derived as `buy / 2`, rounded down. Thirteen of the fourteen proofs check that
derived value against a published sell price and all match. The rule has fixed-price exceptions:
the halberd buys for 11,200 and sells for 6,600, not 5,600. The game's own value for those items
is often the `+0x06` word (halberd 6,600, hero spear 18,000), but not always (bamboo lance stores
8 and sells for 42), so `+0x06` is not a general sell price and is exported as raw for literal
rows.

## Proofs

Fourteen rows across seven categories. Thirteen check buy and sell; the halberd checks buy only
because its sell price is a fixed exception.

| Item | Id | Buy | Sell | Public source |
|---|---:|---:|---:|---|
| medicinal herb | 22000 | 8 | 4 | guíasnintendo Pedrania; thonky shops |
| antidotal herb | 22004 | 10 | 5 | guíasnintendo Pedrania |
| copper sword | 20004 | 150 | 75 | guíasnintendo Pedrania; thonky shops |
| soldier's sword | 20005 | 240 | 120 | guíasnintendo Pedrania |
| rapier | 20003 | 480 | 240 | guíasnintendo Pedrania; ludo.guide Coffinwell |
| bamboo lance | 20500 | 85 | 42 | guíasnintendo Pedrania; icksmehl |
| oak staff | 20403 | 120 | 60 | guíasnintendo Pedrania; ludo.guide Coffinwell |
| leather armour | 13101 | 180 | 90 | guíasnintendo Stornway |
| plain clothes | 13005 | 30 | 15 | guíasnintendo Stornway |
| bandana | 12410 | 45 | 22 | guíasnintendo Stornway |
| iron helmet | 12191 | 1100 | 550 | ludo.guide Dourbridge; Alltrades Abbey |
| leather shield | 21291 | 90 | 45 | icksmehl; FC2 shop summary |
| gold ring | 18007 | 220 | 110 | guíasnintendo Stornway |
| halberd | 20512 | 11,200 | (fixed 6,600) | dqnine.wikidot.com halberd |

## Exported columns (item-prices.csv, item-prices.json)

`item_id, name, category, buy_price, sell_price, record_index, source_path`

`category` is the letter of the `itemdt_<c>` table the record lives in: `w` weapons, `s` shields,
`b` body, `u` legwear, `h` head, `a` gloves, `l` footwear, `d` accessories, `t` tools.

## What is not proved

- The meaning of `+0x0A` and every word from `+0x0C` to `+0x1F`.
- Code `0x0000` means only "no shop price in this table". The 329 records keep `+0x06` as raw;
  whether that number is a fixed sell price is not proved.
- Two of the four literal rows (lightning conductor, hero spear) are not confirmed by a shop list.
- Fixed sell prices that differ from half the buy price are not predicted; they are named
  exceptions, not a formula.
- `itemdt_def.nat`.
- The action numbers at `+0x00`/`+0x02`.

## External references

- Published facts used: the `.nat` header (u32 count in the low 12 bits, pool size in the high
  bits) and the item id at record `+0x0C` of the name table, from `DQ9Recompiled` commit
  `96034110232421c8af8136cb1141ba2be06808df`, `scripts/dq9_text_table.py`.
- `Dragon-Quest-IX-Modern` commit `052943b8ee519cea23e8d48d0baac214b489c8f3`,
  `runtime/romdata.h` publishes item name lookup and equipment stats, but no price function, so
  the price rule above is measured here and not taken from that project.
- No code was copied; the encoder and decoder here are written from the USA bytes.
