// Project a research dump into a compact, reviewable index. The source dump contains raw bytes
// and stays outside the repository; this output contains decoded fields and joins only.
import { readFileSync, writeFileSync } from "node:fs";

const [dumpPath, packDir, outPath] = process.argv.slice(2);
if (!dumpPath || !packDir || !outPath) throw new Error("usage: bun build-index.mjs <monster-dump.json> <companion-pack-dir> <out.json>");
const dump = JSON.parse(readFileSync(dumpPath, "utf8"));
const pack = JSON.parse(readFileSync(`${packDir}/data/game.json`, "utf8"));
const baseById = new Map();
for (const [number, entry] of Object.entries(pack.monsters)) for (const id of entry.ids) baseById.set(id, Number(number));
const addedById = new Map();
for (const entry of pack.added?.monsters || []) for (const row of entry.records || []) addedById.set(row.id, entry.key);
const btlById = new Map(dump.tables.btl.map(row => [row.number, row]));
const records = dump.tables.mod.map(mod => {
  const d = dump.tables.monData.find(row => row.number === mod.number);
  const b = btlById.get(mod.number);
  if (!d || !b) throw new Error(`missing joined row ${mod.number}`);
  return {
    internalNumber: mod.number,
    tableRow: mod.index,
    englishName: d.nameRaw,
    modelCode: d.code,
    bestiaryNumber: d.kind,
    companionBestiaryNumber: baseById.get(mod.number) ?? null,
    companionAddedKey: addedById.get(mod.number) ?? null,
    definition: { level: d.level, family: d.family, metal: !!d.metal, fallOffRefused: !!d.fallOff },
    stats: { hp: mod.hp, mp: mod.mp, attack: mod.attack, agility: mod.agility, defence: mod.defence },
    packedBattleWord: {
      value: `0x${mod.word.toString(16).toUpperCase().padStart(8, "0")}`,
      aiRuleSelector: mod.wordBits.aiRule,
      oncePerBattleMask: mod.wordBits.onceMask,
      extraActions: mod.wordBits.extraActions,
      bits12To19: (mod.word >>> 12) & 255,
      bits20To21: (mod.word >>> 20) & 3,
      reservedBits22To31: mod.wordBits.reserved
    },
    resistances: mod.resistances,
    auxiliaryBytes26To27: [mod.u26, mod.u27],
    experience: mod.exp,
    gold: mod.gold,
    dropChanceSteps: [mod.dropStep1, mod.dropStep2],
    actionNumbers: mod.actions,
    trailingU16: mod.lastU16
  };
});

const index = {
  schemaVersion: 1,
  title: "DQIX USA monster records and companion cross-reference",
  source: {
    region: "USA YDQE",
    romSha256: dump.inputs.romSHA256,
    tables: {
      mon_moddata: { bytes: dump.inputs.mon_moddata.bytes, sha256: dump.inputs.mon_moddata.sha256, recordCount: records.length, stride: 64 },
      mon_btldata: { bytes: dump.inputs.mon_btldata.bytes, sha256: dump.inputs.mon_btldata.sha256, recordCount: dump.tables.btl.length, stride: 132 },
      mon_data_gp2: { bytes: dump.inputs.mon_data_gp2.bytes, sha256: dump.inputs.mon_data_gp2.sha256 },
      mon_list_gp2: { bytes: dump.inputs.mon_list_gp2.bytes, sha256: dump.inputs.mon_list_gp2.sha256 }
    },
    companionPack: "https://companion.birabittoh.duckdns.org/packs/dq9/data/game.json"
  },
  counts: {
    usaRows: records.length,
    distinctInternalNumbers: new Set(records.map(r => r.internalNumber)).size,
    baseCompanionBestiaryEntries: Object.keys(pack.monsters).length,
    addedCompanionEntries: (pack.added?.monsters || []).length,
    companionBaseInternalIds: baseById.size,
    companionAddedInternalIds: addedById.size,
    unmappedUsaRows: records.filter(r => r.companionBestiaryNumber === null && r.companionAddedKey === null).length,
    distinctBestiaryNumbersIncludingZero: new Set(records.map(r => r.bestiaryNumber)).size,
    kindZeroRows: records.filter(r => r.bestiaryNumber === 0).length,
    distinctModelCodes: new Set(records.map(r => r.modelCode)).size
  },
  fieldStates: [
    { offset: "0x00", width: "u16", name: "internal monster number", state: "Verified", basis: "unique join to mon_data and mon_btldata in all 438 rows" },
    { offset: "0x02", width: "u16", name: "max HP", state: "Verified", basis: "exact copy of mon_btldata +0x5C in all rows; companion matches 307/307 base entries" },
    { offset: "0x04", width: "u16", name: "max MP", state: "Verified", basis: "exact copy of mon_btldata +0x5E in all rows; companion matches 307/307" },
    { offset: "0x06", width: "u16", name: "agility", state: "Verified", basis: "exact copy of mon_btldata +0x64 in all rows; contrasted with defence on differing examples" },
    { offset: "0x08", width: "u16", name: "attack", state: "Verified", basis: "exact copy of mon_btldata +0x60 in all rows; companion matches 307/307" },
    { offset: "0x0A", width: "u16", name: "defence", state: "Verified", basis: "exact copy of mon_btldata +0x62 in all rows; companion matches 307/307" },
    { offset: "0x0C", width: "u32", name: "selected packed battle bits", state: "Verified", basis: "exact bit permutation of selected mon_btldata +0x10 bits in all rows" },
    { offset: "0x0C bits 0-2", width: "3 bits", name: "AI rule selector", state: "Corroborated", basis: "same source bits 5-7 of mon_btldata +0x10; published wiki labels selector" },
    { offset: "0x0C bits 3-8", width: "6 bits", name: "per-slot once-per-battle mask", state: "Corroborated", basis: "same source bits 20-25; published wiki describes once-per-battle action mask" },
    { offset: "0x0C bits 9-11", width: "3 bits", name: "extra actions per turn", state: "Corroborated", basis: "same source bits 8-10; matches companion acts on all 307 base entries" },
    { offset: "0x0C bits 12-19", width: "8 bits", name: "selected source bits 11-18", state: "Unknown", basis: "bit transfer verified; semantic roles not established" },
    { offset: "0x0C bits 20-21", width: "2 bits", name: "selected source bits 3-4", state: "Unknown", basis: "bit transfer verified; semantic roles not established" },
    { offset: "0x0C bits 22-31", width: "10 bits", name: "zero/reserved", state: "Verified", basis: "zero in all 438 rows" },
    { offset: "0x10", width: "22 x u8", name: "element/status resistance values", state: "Verified", basis: "exact copy of mon_btldata +0x6C..+0x81 in all rows" },
    { offset: "0x10..0x16", width: "7 x u8", name: "seven elemental resistance values", state: "Corroborated", basis: "matches companion elements array for 307/307 base entries" },
    { offset: "0x17", width: "u8", name: "plain Attack element (element 8) resistance", state: "Corroborated", basis: "100 in all 438 USA rows; DQIX wiki identifies element 8 as plain Attack and reports 100 for all 438" },
    { offset: "0x18..0x25", width: "14 x u8", name: "ailment resistance values", state: "Corroborated", basis: "matches companion ailments array for 307/307 base entries" },
    { offset: "0x26..0x27", width: "2 x u8", name: "auxiliary bytes", state: "Unknown", basis: "zero in all rows and copied from mon_btldata +0x82..+0x83; meaning unknown" },
    { offset: "0x28", width: "u32", name: "experience", state: "Verified", basis: "exact copy of mon_btldata +0x08 in all rows; companion matches 307/307" },
    { offset: "0x2C", width: "u32", name: "gold", state: "Verified", basis: "exact widened copy of mon_btldata +0x0C in all rows; companion matches 307/307" },
    { offset: "0x30..0x31", width: "2 x u8", name: "drop chance steps", state: "Verified", basis: "exact copy of mon_btldata +0x02..+0x03 in all rows" },
    { offset: "0x32..0x3D", width: "6 x u16", name: "action numbers", state: "Corroborated", basis: "exact copy of mon_btldata +0x18..+0x23 in all rows; wiki calls these inferred action numbers" },
    { offset: "0x3E..0x3F", width: "2-byte tail padding", name: "native 64-byte record padding", state: "Verified", basis: "the USA decomp Struct020a9304 layout has 62 bytes of named fields and 2 bytes of 4-byte-alignment tail padding; record copy size is 64" }
  ],
  records
};
writeFileSync(outPath, JSON.stringify(index, null, 2) + "\n");
console.log(JSON.stringify(index.counts, null, 2));
