# Item prices

Settled on the USA ROM (`YDQE`) by `tests/tables/itemprices/Invoke-DqixItemPrices.ps1` and
`tests/tables/itemprices/DqixItemPrices.cs`. Re-verified on 2026-12-29 against the full
`item-recipes-verified-2026-12-29.md` pass. The rule below is measured from the bytes and checked
against public shop and guide prices; every field the check does not settle is marked raw.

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
that walks to the end of the member reads that section as records. `itemdt_def.nat` (15,780 B,
245 records) is not a shop table and is described in `item-recipes-verified-2026-12-29.md`.

## Record layout (32 bytes, record base = four bytes before id)

| Offset | Size | Field | State |
|---:|---:|---|---|
| +0x00 | 2 | action number 0 (252 = none) | values proved; action meaning Corroborated |
| +0x02 | 2 | action number 1 (252 = none) | values proved; action meaning Corroborated |
| +0x04 | 2 | **item id** | proved (matches `itemname` ids, 1,178/1,178) |
| +0x06 | 2 | **sell price word** — what a shop gives | proved |
| +0x08 | 2 | **buy price or its code** — what a shop asks | proved |
| +0x0A | 2 | 0 on all 1,178 records | raw |
| +0x0C | 4 | differs per record | raw |
| +0x10 | 4 | offset of the next record's name in the names block | proved on 1,169/1,169 non-last records |
| +0x14 | 4 | metadata (rarity bits at +0x15 bits 1–3) | raw except rarity Corroborated |
| +0x18 | 4 | metadata | raw |
| +0x1C | 4 | metadata / graphic word | raw |

## The buy price (`+0x08`)

`+0x08` is either a literal buy price or one of four codes applied to `+0x06`:

| `+0x08` | Buy price | Records |
|---|---|---:|
| `0xFFFF` | `2 x +0x06` | 731 |
| `0xFFFE` | `2 x +0x06 + 1` | 4 |
| `0xFFFD` | `2 x +0x06 - 1` | 2 |
| `0xFFFC` | `10 x +0x06` | 108 |
| other (literal) | that value | 4 |
| `0x0000` | no shop buy price | 329 |

The four literal rows are bamboo lance 20500 (85), halberd 20512 (11,200), lightning conductor
20407 (15,800) and hero spear 20516 (39,000). All four match the literal value in `+0x08`; bamboo
lance and halberd also match published shop prices. Code `0x0000` means no shop sells the item;
the buy price is absent, not zero.

The native USA `GetItemBuyPrice_020de194` implements this same table (`0xFFFF` x2, `0xFFFE`
x2+1, `0xFFFD` x2-1, `0xFFFC` x10) and also has a `0xFFFB` x100 entry that no USA item uses; a
word below `0xFFFB` is returned as the literal buy price. `GetShopItemPrice_ov003_02175898` then
applies the shop rate as `(rate x buy_price) / 100` with unsigned division by 100.

## The sell price (`+0x06`)

**Sell price is the `+0x06` word for every item, including literal-buy and code-0 rows.** A shop
gives `+0x06` for the item; a shop asks the buy price above.

The old rule `sell = buy / 2` is **wrong** on 114 of the 849 priced rows (all 108 `0xFFFC` rows,
both `0xFFFD` rows and all 4 literal-buy rows). Plain clothes 13005 is also a counterexample
(buy 30, sell word 3, published sell 3); the earlier proof value 15 was a wrong assumption, not a
ROM value. Real counterexamples:

| Item | Id | Code at +0x08 | Word at +0x06 (sell) | Buy from formula | Old buy/2 |
|---|---:|---:|---:|---:|---:|
| copper sword | 20004 | `0xFFFC` | **15** | 150 | 75 (wrong) |
| bamboo lance | 20500 | 85 (literal) | **8** | 85 | 42 (wrong) |
| oak staff | 20403 | `0xFFFC` | **12** | 120 | 60 (wrong) |
| leather whip | 20300 | `0xFFFD` | **48** | 95 | 47 (wrong) |
| hero spear | 20516 | 39,000 (literal) | **18,000** | 39,000 | 19,500 (wrong) |
| lightning conductor | 20407 | 15,800 (literal) | **7,800** | 15,800 | 7,900 (wrong) |

Further support: the 330 items sold by a shop are exactly the 330 items with a non-zero buy code
and a sell word above 0; none of the 140 items with sell word 0 is sold by any shop; iron ore
22071 has code 0 (no shop buy price) and sell word 120, matching the companion's displayed Sell
120; the halberd stores sell 6,600 while buying for 11,200.

## What a shop does (USA handler, 2026-12-29)

The USA shop handler is decoded in `item-recipes-verified-2026-12-29.md` §9 from the retail ROM:

- **Ask price:** `GetItemBuyPrice_020de194` reads the item buy code (`+0x08`) and applies the table
  above. `GetShopItemPrice_ov003_02175898` computes `floor(rate x buy_price / 100)`; `rate` comes
  from shop record `+0x20` at `+0x28`, copied to RAM shop `+0x86c` by `LoadShop_ov003_02174a80`.
  Rate 100 shops ask the buy price; the two rate-500 shops (numbers 12 Dourbridge and 34 Gortress)
  ask five times the buy price. All 12 Dourbridge public prices match the formula (medicinal herb
  8 -> 40, antidotal herb 10 -> 50, moonwort bulb 30 -> 150, magic water 500 -> 2,500, bow tie
  1,600 -> 8,000).
- **Sell payout:** `func_ov003_02175d78` multiplies the raw `+0x06` sell word by the quantity, caps
  the total at 9,999,999 gold (`0x98967f`), and never reads the shop rate. A shop pays `+0x06`
  unscaled, even at a 500% shop.
- **Charge path:** `func_ov003_02175924` calls `GetShopItemPrice`, multiplies by the quantity,
  checks party gold, and subtracts the result (`0x0217595c` call, `0x0217596c` multiply,
  `0x0217597c` subtract).

## Proofs

Eighteen rows across the item categories. Each checks buy and sell against the USA formula and the
named public check. Copper sword, bamboo lance, oak staff, leather whip, hero spear and lightning
conductor are the six rows that disprove the old rule.

| Item | Id | Buy | Sell | Public source / proof |
|---|---:|---:|---:|---|
| copper sword | 20004 | 150 | 15 | companion copper sword; DQIX wiki Signature Series guide (buy 150; sell 15) |
| bamboo lance | 20500 | 85 | 8 | DQIX wiki Items (Signature Series guide); companion (buy 85; sell 8) |
| oak staff | 20403 | 120 | 12 | public shop buy 120; USA +0x06 word 12, code `0xFFFC` |
| leather whip | 20300 | 95 | 48 | public shop buy 95; USA +0x06 word 48, code `0xFFFD` |
| hero spear | 20516 | 39,000 | 18,000 | USA literal +0x08 39,000; +0x06 word 18,000 |
| lightning conductor | 20407 | 15,800 | 7,800 | USA literal +0x08 15,800; +0x06 word 7,800 |
| halberd | 20512 | 11,200 | 6,600 | dqnine.wikidot.com halberd; DQIX wiki Signature Series guide |
| iron ore | 22071 | (none, code 0) | 120 | USA code 0; +0x06 word 120; companion Sell 120 |
| medicinal herb | 22000 | 8 | 4 | guíasnintendo Pedrania; thonky shops |
| antidotal herb | 22004 | 10 | 5 | guíasnintendo Pedrania |
| soldier's sword | 20005 | 240 | 120 | guíasnintendo Pedrania |
| rapier | 20003 | 480 | 240 | guíasnintendo Pedrania; ludo.guide Coffinwell |
| leather armour | 13101 | 180 | 90 | guíasnintendo Stornway |
| plain clothes | 13005 | 30 | 3 | dragonquest-wiki plain clothes; dragonquest.fandom.com; Angel Falls item shop (buy 30; sell 3); the old proof value 15 was wrong |
| bandana | 12410 | 45 | 22 | guíasnintendo Stornway |
| iron helmet | 12191 | 1100 | 550 | ludo.guide Dourbridge; Alltrades Abbey |
| leather shield | 21291 | 90 | 45 | icksmehl; FC2 shop summary |
| gold ring | 18007 | 220 | 110 | guíasnintendo Stornway |

## Exported columns (item-prices.csv, item-prices.json)

`item_id, name, category, buy_price, sell_price, record_index, source_path`

`sell_price` is always the `+0x06` word. `buy_price` is the formula/literal value, or `0` where the
buy code is `0x0000` (no shop buy price). `category` is the letter of the `itemdt_<c>` table the
record lives in: `w` weapons, `s` shields, `b` body, `u` legwear, `h` head, `a` gloves, `l` footwear,
`d` accessories, `t` tools.

## What is not proved

- The meaning of `+0x0A` and every word from `+0x0C` to `+0x1F` except the next-name offset and
  rarity noted above.
- Whether the UI allows selling an item whose `+0x06` is 0; the payout routine would add 0.
  Otherwise the payout routine pays raw `+0x06` without reading the shop rate.
- The meaning of `shopdata1.bin` value 1, shop kind value 21 (Corroborated only), and header meta
  tags `0x65`/`0x64`/`0x66`.
- Whether another region stores rate values other than 100 or 500; the USA file has only those two
  (35 shops at 100, 2 shops at 500), and the native formula is fixed code.
- The action numbers' meaning beyond their values.
- `itemdt_def.nat` as a price table (it holds 245 unnamed records).

## External references

- Published facts used: the `.nat` header, item id at itemname record `+0x0C`, and the price rules
  from the DQIX wiki `Items.md` (Signature Series guide evidence), cross-checked on the USA ROM;
  companion pages for copper sword, bamboo lance, halberd, steel broadsword, gigasteel broadsword
  and iron ore.
- `DQ9Recompiled` commit `96034110232421c8af8136cb1141ba2be06808df` and
  `Dragon-Quest-IX-Modern` commit `052943b8ee519cea23e8d48d0baac214b489c8f3` are layout references
  only; no code was copied.
