# Item prices, run of 2026-12-11

Run on the retail USA ROM, read-only, with
`tests/tables/itemprices/Invoke-DqixItemPrices.ps1` (exit 0). It copies twelve item packages into
`%TEMP%\a03-itemprices\packages\` and writes `item-prices.csv` and `item-prices.json` to
`%TEMP%\a03-itemprices\`. The container reader is the items table's; no second GPC reader.

| | |
|---|---:|
| Item rows (one per name record) | 1,178 |
| With a buy price | 849 |
| With no shop price (code `0x0000`) | 329 |
| Literal buy prices | 4 |
| Name joined for every row | 1,178 of 1,178 |
| Records skipped for having no name | 0 |
| Proofs passed | 14 of 14 |

Category counts, which sum to the name count: w 268, s 45, b 183, u 85, h 132, a 78, l 101,
d 52, t 234.

## Price codes found

| Code | Meaning | Records |
|---|---|---:|
| `0xFFFF` | buy = 2 x `+0x06` | 731 |
| `0xFFFC` | buy = 10 x `+0x06` | 108 |
| `0xFFFE` | buy = 2 x `+0x06` + 1 | 4 |
| `0xFFFD` | buy = 2 x `+0x06` - 1 | 2 |
| `0x0000` | no shop price | 329 |
| other | literal buy price | 4 |

Buy prices run from 8 (medicinal herb) to 90,000 (wedding dress). The five dearest are wedding
dress 90,000, metal king spear 60,000, metal king sword 60,000, metal king armour 58,000 and
orichalcum claws 56,000. These follow the game's rank: the strongest gear costs the most.

The four literal rows are bamboo lance 85 and halberd 11,200 (both match a shop price), and
lightning conductor 15,800 and hero spear 39,000 (no shop list confirms either; the hero spear is
a chest-only item). Their `+0x08` value is exported as a buy price with that limit stated.

## The proofs

Thirteen rows check buy and sell against a public shop list, and the halberd checks buy only
because its sell price is a fixed exception (6,600, not half of 11,200).

| Item | Id | Buy | Sell | Public source |
|---|---:|---:|---:|---|
| medicinal herb | 22000 | 8 | 4 | guíasnintendo (Pedrania item shop); thonky list of shops |
| antidotal herb | 22004 | 10 | 5 | guíasnintendo (Pedrania item shop) |
| copper sword | 20004 | 150 | 75 | guíasnintendo (Pedrania weapon shop); thonky list of shops |
| soldier's sword | 20005 | 240 | 120 | guíasnintendo (Pedrania weapon shop) |
| rapier | 20003 | 480 | 240 | guíasnintendo (Pedrania weapon shop); ludo.guide Coffinwell |
| bamboo lance | 20500 | 85 | 42 | guíasnintendo (Pedrania weapon shop); icksmehl shop inventory |
| oak staff | 20403 | 120 | 60 | guíasnintendo (Pedrania weapon shop); ludo.guide Coffinwell |
| leather armour | 13101 | 180 | 90 | guíasnintendo (Stornway armour shop) |
| plain clothes | 13005 | 30 | 15 | guíasnintendo (Stornway armour shop) |
| bandana | 12410 | 45 | 22 | guíasnintendo (Stornway armour shop) |
| iron helmet | 12191 | 1100 | 550 | ludo.guide Dourbridge; ludo.guide Alltrades Abbey |
| leather shield | 21291 | 90 | 45 | icksmehl shop inventory; FC2 shop summary |
| gold ring | 18007 | 220 | 110 | guíasnintendo (Stornway item shop) |
| halberd | 20512 | 11,200 | fixed 6,600 | dqnine.wikidot.com halberd |

Sources (read 2026-12-11):
`https://www.guiasnintendo.com/0_NINTENDO_DS/dragon_quest_IX/dragon_quest_IX_sp/local_pedrania.html`,
`.../local_moralejadelsoto.html`, `.../local_draquipoche.html`,
`https://www.thonky.com/dragon-quest-ix/list-of-shops`,
`https://www.ludo.guide/guide/dragon-quest-ix/coffinwell`,
`https://www.ludo.guide/guide/dragon-quest-ix/dourbridge`,
`https://www.ludo.guide/guide/dragon-quest-ix/alltrades-abbey`,
`https://www.icksmehl.de/spiele/dragon-quest-9/ladeninventar`,
`http://dq9dswiki.web.fc2.com/matomeshop.html`,
`http://dqnine.wikidot.com/halberd`.

The sell rule (half the buy price, rounded down) is also the public rule on the Dragon Quest Wiki
item list: an item without its own listed sell price sells for half of its buy price. Fixed sell
prices exist and are named, not predicted.

## What stays raw

- The 329 records with code `0x0000` have no shop price in this table. Their `+0x06` value is
  printed in the JSON state text but not exported as a price. Example: the wonder helm stores
  26,000, which may be a fixed sell value or something else.
- The action words at `+0x00`/`+0x02` and the words at `+0x0A` to `+0x1F`.
- `itemdt_def.nat` is not read.
- Two of the four literal rows are not confirmed by a shop list.
- Fixed sell prices that differ from half the buy price (halberd 6,600) are not predicted.

## For the master

Viewer columns: `item_id, name, category, buy_price, sell_price, record_index, source_path`.
Show `sell_price` as half the buy price, and show "no shop price" instead of 0 for the 329 rows
whose `buy_price` is 0.
