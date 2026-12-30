// Research-only dump and cross-check for DQIX monster tables (USA YDQE) and the DQ9Recompiled
// companion pack. Run with Bun:
//   bun dump-monsters.mjs <usa-rom.nds> <companion-pack-dir> <out-dir>
// It reads the ROM directly through NDS FAT/FNT, decodes the GPC2 members, verifies every field
// against the battle table, and compares all companion ids. Writes JSON only; no ROM assets.
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { join } from "node:path";

const [romPath, packDir, outDir] = process.argv.slice(2);
if (!romPath || !packDir || !outDir) {
  console.error("usage: bun dump-monsters.mjs <usa-rom.nds> <companion-pack-dir> <out-dir>");
  process.exit(2);
}
mkdirSync(outDir, { recursive: true });

const rom = readFileSync(romPath);
const u16 = (b, p) => b[p] | (b[p + 1] << 8);
const s16 = (b, p) => { const v = u16(b, p); return v >= 0x8000 ? v - 0x10000 : v; };
const u32 = (b, p) => (b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)) >>> 0;
const hex = (n, w = 8) => "0x" + (n >>> 0).toString(16).toUpperCase().padStart(w, "0");
const sha256 = (b) => createHash("sha256").update(b).digest("hex");
const ascii = (b, p, n) => Buffer.from(b.buffer, b.byteOffset + p, n).toString("latin1");

// ---- NDS FAT/FNT ----
function walkFnt(paths) {
  const fntOff = u32(rom, 0x40), fntSize = u32(rom, 0x44);
  const directories = u32(rom, fntOff + 4) >>> 16;
  const seen = new Set();
  function walk(dirOffset, prefix, depth) {
    if (depth > 64 || seen.has(dirOffset)) throw new Error("bad FNT directory");
    seen.add(dirOffset);
    const sub = u32(rom, dirOffset);
    if (sub < directories * 8 || sub >= fntSize) throw new Error("bad FNT subtable");
    let pos = fntOff + sub;
    const firstFileId = u32(rom, dirOffset + 4) & 0xFFFF;
    let fileIndex = 0;
    const limit = fntOff + fntSize;
    while (pos < limit) {
      const lenByte = rom[pos];
      if (lenByte === 0) return;
      const isDir = (lenByte & 0x80) !== 0;
      const len = lenByte & 0x7F;
      if (!len || pos + 1 + len > limit) throw new Error("bad FNT entry");
      const name = ascii(rom, pos + 1, len);
      pos += 1 + len;
      if (isDir) {
        const childId = u16(rom, pos); pos += 2;
        walk(fntOff + (childId - 0xF000) * 8, prefix ? prefix + "/" + name : name, depth + 1);
      } else {
        paths.set(firstFileId + fileIndex, prefix ? prefix + "/" + name : name);
        fileIndex++;
      }
    }
    throw new Error("unterminated FNT");
  }
  walk(fntOff, "", 0);
  return { fntOff, fntSize, fatOff: u32(rom, 0x48), fatSize: u32(rom, 0x4C), directories };
}
const fsMeta = walkFnt(new Map());
function readRomFile(path) {
  // walk again to find file id
  const paths = new Map();
  walkFnt(paths);
  const wanted = path.startsWith("data/") ? path.slice(5) : path;
  for (const [id, name] of paths) {
    if (name === path || name === wanted) {
      const off = u32(rom, fsMeta.fatOff + id * 8), end = u32(rom, fsMeta.fatOff + id * 8 + 4);
      return rom.subarray(off, end);
    }
  }
  throw new Error("ROM file not found: " + path + " (FNT has " + [...paths.values()].filter(n => n.includes("mon_")).slice(0, 5).join(", ") + ")");
}

// ---- GPC2 / method 0-4 decode (same rules as DqixMonstersTable.cs) ----
function decodeGpcStream(bytes) {
  let source = 0;
  const prefix = u32(bytes, source); source += 4;
  const method = prefix & 7, length = prefix >>> 3;
  const output = new Uint8Array(length);
  let target = 0;
  if (method === 0) {
    output.set(bytes.subarray(source, source + length)); target = length; source += length;
  } else if (method === 1) {
    while (target < length) {
      const flags = bytes[source++];
      for (let bit = 7; bit >= 0 && target < length; bit--) {
        if ((flags & (1 << bit)) === 0) output[target++] = bytes[source++];
        else {
          const first = bytes[source++], second = bytes[source++];
          const count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
          if (distance > target || count > length - target) throw new Error("bad LZ backref");
          for (let i = 0; i < count; i++) output[target] = output[target - distance], target++;
        }
      }
    }
  } else if (method === 2 || method === 3) {
    const treeStart = source, treeLength = (bytes[source] + 1) * 2; source += treeLength;
    let node = 1, nibble = 0, bits = 0, available = 0;
    while (target < length) {
      if (available === 0) { bits = u32(bytes, source); source += 4; available = 32; }
      const branch = bits >>> 31; bits <<= 1; available--;
      const descriptor = bytes[treeStart + node];
      const child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
      if (child >= treeLength) throw new Error("bad Huffman child");
      if ((descriptor & (branch === 0 ? 128 : 64)) === 0) { node = child; continue; }
      const value = bytes[treeStart + child]; node = 1;
      if (method === 3) output[target++] = value;
      else {
        if (value >= 16) throw new Error("bad nibble");
        if (nibble === 0) { output[target] = value; nibble = 1; }
        else { output[target++] |= value << 4; nibble = 0; }
      }
    }
  } else {
    while (target < length) {
      const control = bytes[source++];
      const count = (control & 127) + ((control & 128) === 0 ? 1 : 3);
      if ((control & 128) === 0) { output.set(bytes.subarray(source, source + count), target); source += count; target += count; }
      else { const value = bytes[source++]; for (let i = 0; i < count; i++) output[target++] = value; }
    }
  }
  if (bytes.length - source > 3) throw new Error("trailing compressed bytes");
  return output;
}
function crc32(bytes) {
  let crc = 0xFFFFFFFF;
  for (const value of bytes) {
    crc ^= value;
    for (let bit = 0; bit < 8; bit++) crc = (crc >>> 1) ^ ((crc & 1) ? 0xEDB88320 : 0);
  }
  return (~crc) >>> 0;
}
function readGpc(bytes) {
  if (ascii(bytes, 0, 4) !== "GPC2") throw new Error("not GPC2");
  const count = u16(bytes, 4) & 4095, tableOffset = u16(bytes, 6) * 4;
  const namesOffset = u16(bytes, 8) * 4, dataOffset = u16(bytes, 10) * 4;
  const table = decodeGpcStream(bytes.subarray(tableOffset, namesOffset));
  const names = decodeGpcStream(bytes.subarray(namesOffset, dataOffset));
  const members = [];
  const byCrc = new Map();
  for (let i = 0; i < count; i++) {
    const offset = dataOffset + (u32(table, i * 12 + 4) & 0xFFFFFF) * 4;
    const storedLength = u32(table, i * 12 + 8) & 0xFFFFFF;
    if (offset + storedLength > bytes.length) throw new Error("GPC member out of bounds");
    members.push({ data: decodeGpcStream(bytes.subarray(offset, offset + storedLength)), name: "" });
    byCrc.set(u32(table, i * 12), i);
  }
  let at = 0;
  while (at < names.length) {
    let end = at; while (end < names.length && names[end] !== 0) end++;
    if (end === at) break;
    const nameBytes = names.subarray(at, end);
    const idx = byCrc.get(crc32(nameBytes));
    if (idx !== undefined) members[idx].name = ascii(names, at, end - at);
    at = end + 1;
  }
  return members;
}
function nulText(b, start, off) {
  const at = start + off;
  if (at < 0 || at >= b.length) throw new Error("string offset outside file");
  let end = at; while (end < b.length && b[end] !== 0) end++;
  return ascii(b, at, end - at);
}

// ---- mon_data_<lang>.nat ----
function readMonData(b) {
  const head = u32(b, 0), count = head & 0xFFF, stringBytes = head >>> 12;
  if (4 + count * 28 + stringBytes !== b.length) throw new Error("mon_data length mismatch");
  const stringsStart = 4 + count * 28;
  const rows = [];
  for (let i = 0; i < count; i++) {
    const at = 4 + i * 28;
    const flags = u16(b, at + 0x0A);
    rows.push({
      index: i, offset: at,
      nameOff: u32(b, at), codeOff: u32(b, at + 4),
      nameRaw: nulText(b, stringsStart, u32(b, at)),
      code: nulText(b, stringsStart, u32(b, at + 4)),
      number: u16(b, at + 8),
      flags,
      level: flags & 0x7F,
      family: (flags >>> 7) & 0xF,
      fallOff: (flags >>> 11) & 1,
      metal: (flags >>> 12) & 1,
      radius: s16(b, at + 0x0C),
      height: s16(b, at + 0x0E),
      kind: u16(b, at + 0x10),
      battleSize: s16(b, at + 0x12),
      pluralOff: u32(b, at + 0x14),
      pluralRaw: nulText(b, stringsStart, u32(b, at + 0x14)),
      grammar: u32(b, at + 0x18)
    });
  }
  return { count, stringBytes, rows };
}

// ---- mon_list_<lang>.nat ----
function readMonList(b) {
  const head = u32(b, 0), count = head & 0xFFF, stringBytes = head >>> 12;
  if (4 + count * 32 + stringBytes !== b.length) throw new Error("mon_list length mismatch");
  const stringsStart = 4 + count * 32;
  const rows = [];
  for (let i = 0; i < count; i++) {
    const at = 4 + i * 32;
    rows.push({
      index: i, offset: at,
      w0: u32(b, at), code: nulText(b, stringsStart, u32(b, at + 4)),
      name: nulText(b, stringsStart, u32(b, at + 8)),
      number: u16(b, at + 0x0C),
      u0e: u16(b, at + 0x0E),
      tail: [u32(b, at + 0x10), u32(b, at + 0x14), u32(b, at + 0x18), u32(b, at + 0x1C)],
      rawHex: Buffer.from(b.subarray(at, at + 32)).toString("hex")
    });
  }
  return { count, stringBytes, rows };
}

// ---- mon_moddata.nat ----
function readMod(b) {
  const head = u32(b, 0), count = head & 0xFFF, high = head >>> 12;
  if (4 + count * 64 !== b.length) throw new Error("mon_moddata length mismatch");
  const rows = [];
  for (let i = 0; i < count; i++) {
    const at = 4 + i * 64;
    const r = {
      index: i, offset: at, rawHex: Buffer.from(b.subarray(at, at + 64)).toString("hex"),
      number: u16(b, at + 0x00), hp: u16(b, at + 0x02), mp: u16(b, at + 0x04),
      agility: u16(b, at + 0x06), attack: u16(b, at + 0x08), defence: u16(b, at + 0x0A),
      word: u32(b, at + 0x0C),
      resistances: Array.from(b.subarray(at + 0x10, at + 0x26)),
      u26: b[at + 0x26], u27: b[at + 0x27],
      exp: u32(b, at + 0x28), gold: u32(b, at + 0x2C),
      dropStep1: b[at + 0x30], dropStep2: b[at + 0x31],
      actions: [0, 1, 2, 3, 4, 5].map(k => u16(b, at + 0x32 + k * 2)),
      lastU16: u16(b, at + 0x3E)
    };
    r.wordBits = {
      aiRule: r.word & 7,
      onceMask: (r.word >>> 3) & 0x3F,
      extraActions: (r.word >>> 9) & 7,
      bits12to19: (r.word >>> 12) & 0xFF,
      bits20to21: (r.word >>> 20) & 3,
      reserved: (r.word >>> 22) & 0x3FF
    };
    rows.push(r);
  }
  return { count, high, rows };
}

// ---- mon_btldata.nat ----
function readBtl(b) {
  const count = u32(b, 0);
  if (4 + count * 132 !== b.length) throw new Error("mon_btldata length mismatch");
  const rows = [];
  for (let i = 0; i < count; i++) {
    const at = 4 + i * 132;
    const word = u32(b, at + 0x10);
    rows.push({
      index: i, offset: at, rawHex: Buffer.from(b.subarray(at, at + 132)).toString("hex"),
      numberRaw: u16(b, at), number: u16(b, at) & 0x7FFF,
      dropStep1: b[at + 2], dropStep2: b[at + 3], drop1: u16(b, at + 4), drop2: u16(b, at + 6),
      exp: u32(b, at + 8), gold: u16(b, at + 0x0C), u0e: u16(b, at + 0x0E),
      word,
      u14: [u16(b, at + 0x14), u16(b, at + 0x16)],
      actions: [0, 1, 2, 3, 4, 5].map(k => u16(b, at + 0x18 + k * 2)),
      enrage: u32(b, at + 0x24),
      u28: [b[at + 0x28], b[at + 0x29]],
      mid2aTo5b: Buffer.from(b.subarray(at + 0x2A, at + 0x5C)).toString("hex"),
      hp: u16(b, at + 0x5C), mp: u16(b, at + 0x5E), attack: u16(b, at + 0x60),
      defence: u16(b, at + 0x62), agility: u16(b, at + 0x64), u66: u16(b, at + 0x66),
      u68: u32(b, at + 0x68),
      resistances: Array.from(b.subarray(at + 0x6C, at + 0x82)),
      u82: b[at + 0x82], u83: b[at + 0x83]
    });
  }
  return { count, rows };
}

// ---- load USA tables from ROM ----
const romHash = sha256(rom);
const modBytes = readRomFile("data/data/prm/mon_moddata.nat");
const btlBytes = readRomFile("data/data/prm/mon_btldata.nat");
const dataBytes = readRomFile("data/data/prm/mon_data.gp2");
const listBytes = readRomFile("data/data/prm/mon_list.gp2");
const fldBytes = readRomFile("data/data/prm/fld_mondata.bin");
const info2Bytes = readRomFile("data/data/prm/mons_info2.nat");
const dmyBytes = readRomFile("data/data/prm/mons_dmy.bin");

const dataMembers = readGpc(dataBytes);
const listMembers = readGpc(listBytes);
const dataEn = dataMembers.find(m => m.name === "mon_data_en.nat");
const listEn = listMembers.find(m => m.name === "mon_list_en.nat");
if (!dataEn || !listEn) throw new Error("English member missing");

const monData = readMonData(dataEn.data);
const monList = readMonList(listEn.data);
const mod = readMod(modBytes);
const btl = readBtl(btlBytes);

const hashInfo = {
  romSHA256: romHash,
  mon_moddata: { bytes: modBytes.length, sha256: sha256(modBytes) },
  mon_btldata: { bytes: btlBytes.length, sha256: sha256(btlBytes) },
  mon_data_gp2: { bytes: dataBytes.length, sha256: sha256(dataBytes) },
  mon_list_gp2: { bytes: listBytes.length, sha256: sha256(listBytes) },
  members: {
    mon_data: dataMembers.map(m => ({ name: m.name, bytes: m.data.length, sha256: sha256(m.data) })),
    mon_list: listMembers.map(m => ({ name: m.name, bytes: m.data.length, sha256: sha256(m.data) }))
  },
  fld_mondata_bin: { bytes: fldBytes.length, sha256: sha256(fldBytes) },
  mons_info2_nat: { bytes: info2Bytes.length, sha256: sha256(info2Bytes) },
  mons_dmy_bin: { bytes: dmyBytes.length, sha256: sha256(dmyBytes) }
};

// ---- cross-table verification ----
const verify = {
  counts: { monData: monData.count, monList: monList.count, monMod: mod.count, monBtl: btl.count },
  heads: { monData: hex(u32(dataEn.data, 0)), monList: hex(u32(listEn.data, 0)), monMod: hex(u32(modBytes, 0)), monBtl: hex(u32(btlBytes, 0)) },
  order: {},
  fields: {},
  wordMapping: {},
  wordDistinct: {},
  u26u27: {},
  lastU16: {},
  unknownBytes: {},
  numberRange: {}
};

const sameIndexData = mod.rows.every((r, i) => r.number === monData.rows[i].number);
const sameIndexBtl = mod.rows.every((r, i) => r.number === btl.rows[i].number);
verify.order = { modSameIndexAsMonData: sameIndexData, modSameIndexAsBtl: sameIndexBtl };
const modByNum = new Map(mod.rows.map(r => [r.number, r]));
const btlByNum = new Map(btl.rows.map(r => [r.number, r]));
const dataByNum = new Map(monData.rows.map(r => [r.number, r]));
verify.order.modByNumberMatchesBtlByNumber = mod.rows.every(r => btlByNum.has(r.number));
verify.order.modByNumberMatchesDataByNumber = mod.rows.every(r => dataByNum.has(r.number));
verify.numberRange = {
  distinctNumbers: modByNum.size,
  min: Math.min(...modByNum.keys()), max: Math.max(...modByNum.keys()),
  ranges: (() => {
    const nums = [...modByNum.keys()].sort((a, b) => a - b);
    const ranges = []; let start = nums[0], prev = nums[0];
    for (let i = 1; i < nums.length; i++) {
      if (nums[i] !== prev + 1) { ranges.push([start, prev]); start = nums[i]; }
      prev = nums[i];
    }
    ranges.push([start, prev]); return ranges;
  })()
};

const fieldMismatches = {
  hp: [], mp: [], agility: [], attack: [], defence: [], resistances: [], u26u27: [],
  exp: [], gold: [], dropStep1: [], dropStep2: [], actions: [], word: []
};
let mapMiss = 0;
for (const r of mod.rows) {
  const t = btlByNum.get(r.number);
  if (!t) { mapMiss++; continue; }
  if (r.hp !== t.hp) fieldMismatches.hp.push(r.index);
  if (r.mp !== t.mp) fieldMismatches.mp.push(r.index);
  if (r.agility !== t.agility) fieldMismatches.agility.push(r.index);
  if (r.attack !== t.attack) fieldMismatches.attack.push(r.index);
  if (r.defence !== t.defence) fieldMismatches.defence.push(r.index);
  if (JSON.stringify(r.resistances) !== JSON.stringify(t.resistances)) fieldMismatches.resistances.push(r.index);
  if (r.u26 !== t.u82 || r.u27 !== t.u83) fieldMismatches.u26u27.push(r.index);
  if (r.exp !== t.exp) fieldMismatches.exp.push(r.index);
  if (r.gold !== (t.gold >>> 0)) fieldMismatches.gold.push(r.index);
  if (r.dropStep1 !== t.dropStep1) fieldMismatches.dropStep1.push(r.index);
  if (r.dropStep2 !== t.dropStep2) fieldMismatches.dropStep2.push(r.index);
  if (JSON.stringify(r.actions) !== JSON.stringify(t.actions)) fieldMismatches.actions.push(r.index);
  // permutation mapping check
  const w = r.word, bw = t.word;
  const mapped = ((bw >>> 5) & 7) | (((bw >>> 20) & 0x3F) << 3) | (((bw >>> 8) & 7) << 9)
    | (((bw >>> 11) & 0xFF) << 12) | (((bw >>> 3) & 3) << 20);
  if (w !== mapped) fieldMismatches.word.push({ index: r.index, number: r.number, w: hex(w), btl: hex(bw), mapped: hex(mapped) });
  if (r.lastU16 !== 0) fieldMismatches.actions.push(r.index);
}
verify.fields = {
  mapMiss,
  mismatches: Object.fromEntries(Object.entries(fieldMismatches).map(([k, v]) => [k, v.length])),
  details: fieldMismatches
};
const bitCount = (x) => { let n = 0; while (x) { n += x & 1; x >>>= 1; } return n; };
verify.wordMapping = {
  allMatch: fieldMismatches.word.length === 0,
  distinctWords: new Set(mod.rows.map(r => r.word)).size,
  wordValues: [...new Set(mod.rows.map(r => hex(r.word)))].sort(),
  btlWordDistinct: new Set(btl.rows.map(r => hex(r.word))).size,
  btlUnusedBitsNonZero: {
    bits0to2: btl.rows.filter(r => (r.word & 7) !== 0).length,
    bit19: btl.rows.filter(r => (r.word >>> 19) & 1).length,
    bits26to31: btl.rows.filter(r => (r.word >>> 26) !== 0).length
  },
  modReservedNonZero: mod.rows.filter(r => (r.word >>> 22) !== 0).length,
  byte0x0FNonZero: mod.rows.filter(r => ((r.word >>> 24) & 0xFF) !== 0).length,
  extraActionsDistribution: (() => {
    const m = {};
    for (const r of mod.rows) { const k = r.wordBits.extraActions; m[k] = (m[k] || 0) + 1; }
    return m;
  })()
};
verify.u26u27 = {
  pairs: [...new Set(mod.rows.map(r => r.u26 + "," + r.u27))].sort(),
  counts: (() => { const m = {}; for (const r of mod.rows) { const k = r.u26 + "," + r.u27; m[k] = (m[k] || 0) + 1; } return m; })(),
  nonzeroRows: mod.rows.filter(r => r.u26 !== 0 || r.u27 !== 0).map(r => ({ number: r.number, u82: r.u26, u83: r.u27 }))
};
verify.lastU16 = { nonZeroCount: mod.rows.filter(r => r.lastU16 !== 0).length };
verify.unknownBytes = {
  btlU0eDistinct: [...new Set(btl.rows.map(r => r.u0e))].slice(0, 20),
  btlU14Values: [...new Set(btl.rows.map(r => r.u14.join(",")))].slice(0, 30),
  btlMidNonZeroRows: btl.rows.filter(r => r.mid2aTo5b !== "00".repeat(0x32)).length,
  btlU66Distinct: [...new Set(btl.rows.map(r => r.u66))],
  btlU68DistinctCount: new Set(btl.rows.map(r => r.u68)).size,
  btlU68Values: [...new Set(btl.rows.map(r => hex(r.u68)))].slice(0, 20)
};

// ---- companion pack ----
const game = JSON.parse(readFileSync(join(packDir, "data/game.json"), "utf8"));
const text = JSON.parse(readFileSync(join(packDir, "data/text.en.json"), "utf8"));
const baseEntries = Object.keys(game.monsters).map(k => ({ key: k, number: Number(k), ...game.monsters[k] }));
const added = game.added.monsters;
const companion = {
  baseCount: baseEntries.length,
  addedCount: added.length,
  baseKeysMinMax: [Math.min(...baseEntries.map(e => e.number)), Math.max(...baseEntries.map(e => e.number))],
  baseKeyContiguous: baseEntries.every((e, i) => e.number === i + 1),
  addedSummary: added.map(a => ({ number: a.number, key: a.key, beside: a.beside, haunts: a.haunts, keys: Object.keys(a), ids: a.ids || a.records?.map(r => r.id) || null })),
  formsCount: baseEntries.filter(e => e.forms).length,
  formRowsCount: baseEntries.reduce((n, e) => n + (e.forms ? e.forms.length : 0), 0),
  modelDistinct: new Set(baseEntries.map(e => e.model)).size,
  idsCount: new Set(baseEntries.flatMap(e => e.ids)).size,
  fields: {}
};

// inspect added structure
writeFileSync(join(outDir, "added-raw.json"), JSON.stringify(added, null, 2));
writeFileSync(join(outDir, "forms-raw.json"), JSON.stringify(baseEntries.filter(e => e.forms), null, 2));

// map companion element/ailment indices to resistance bytes; choose empirically over all ids
function cmpArrays(a, b) { return a.length === b.length && a.every((v, i) => v === b[i]); }
const elemAilMap = { elements: null, ailments: null };
{
  const candidates = [];
  for (let start = 0; start <= 15; start++) {
    if (start + 7 > 22) break;
    let ok = 0, total = 0;
    for (const e of baseEntries) for (const id of e.ids) {
      const row = modByNum.get(id); if (!row) continue; total++;
      if (cmpArrays(row.resistances.slice(start, start + 7), e.elements)) ok++;
    }
    candidates.push({ start, ok, total });
  }
  candidates.sort((a, b) => b.ok - a.ok);
  elemAilMap.elements = candidates[0];
  const ac = [];
  for (let start = 0; start <= 8; start++) {
    let ok = 0, total = 0;
    for (const e of baseEntries) for (const id of e.ids) {
      const row = modByNum.get(id); if (!row) continue; total++;
      if (cmpArrays(row.resistances.slice(start, start + 14), e.ailments)) ok++;
    }
    ac.push({ start, ok, total });
  }
  ac.sort((a, b) => b.ok - a.ok);
  elemAilMap.ailments = ac[0];
}
function stepToDenom(step) {
  const map = { 0: 1, 1: 8, 2: 16, 3: 32, 4: 64, 5: 128, 6: 256, 7: 0 };
  return map[step];
}
let cmpStats = {
  idsInBase: 0, idsMissingFromUsa: [], entries: 0, ids: 0,
  mismatches: { hp: [], mp: [], atk: [], def: [], agi: [], exp: [], gold: [], acts: [], elements: [], ailments: [], model: [], family: [], common: [], rare: [], moves: [] },
  matches: { hp: 0, mp: 0, atk: 0, def: 0, agi: 0, exp: 0, gold: 0, acts: 0, elements: 0, ailments: 0, model: 0, family: 0, common: 0, rare: 0 }
};
for (const e of baseEntries) {
  cmpStats.entries++;
  // compare entry-level fields against primary id row
  const row = modByNum.get(e.ids[0]);
  if (!row) { cmpStats.mismatches.hp.push({ bestiary: e.number, reason: "no primary row" }); continue; }
  const t = btlByNum.get(e.ids[0]);
  const d = dataByNum.get(e.ids[0]);
  const check = (name, actual, expected) => {
    if (actual === expected) cmpStats.matches[name]++;
    else cmpStats.mismatches[name].push({ bestiary: e.number, id: e.ids[0], actual, expected });
  };
  check("hp", row.hp, e.hp); check("mp", row.mp, e.mp); check("atk", row.attack, e.atk);
  check("def", row.defence, e.def); check("agi", row.agility, e.agi);
  check("exp", row.exp, e.exp); check("gold", row.gold, e.gold);
  check("acts", row.wordBits.extraActions, e.acts);
  check("model", d ? d.code : null, e.model);
  check("family", d ? d.family : null, e.family);
  check("common", JSON.stringify([t.drop1, stepToDenom(t.dropStep1)]), JSON.stringify(e.common));
  check("rare", JSON.stringify([t.drop2, stepToDenom(t.dropStep2)]), JSON.stringify(e.rare));
  if (elemAilMap.elements && cmpArrays(row.resistances.slice(elemAilMap.elements.start, elemAilMap.elements.start + 7), e.elements)) cmpStats.matches.elements++; else cmpStats.mismatches.elements.push({ bestiary: e.number, id: e.ids[0] });
  if (elemAilMap.ailments && cmpArrays(row.resistances.slice(elemAilMap.ailments.start, elemAilMap.ailments.start + 14), e.ailments)) cmpStats.matches.ailments++; else cmpStats.mismatches.ailments.push({ bestiary: e.number, id: e.ids[0] });
  for (const id of e.ids) {
    cmpStats.ids++;
    if (modByNum.has(id)) cmpStats.idsInBase++; else cmpStats.idsMissingFromUsa.push({ bestiary: e.number, id });
  }
}
companion.fields = { elemAilMap, cmpStats };

// class mapping of all 438 USA rows
const baseIdToBestiary = new Map();
for (const e of baseEntries) for (const id of e.ids) baseIdToBestiary.set(id, e.number);
const addedIdToKey = new Map();
for (const a of added) {
  const ids = a.ids || (a.records ? a.records.map(r => r.id) : []);
  for (const id of ids) addedIdToKey.set(id, a.key);
}
const usRows = mod.rows.map(r => {
  const d = dataByNum.get(r.number), t = btlByNum.get(r.number);
  return {
    index: r.index, number: r.number, kind: d.kind, name: d.nameRaw, code: d.code, level: d.level, family: d.family,
    metal: d.metal, fallOff: d.fallOff, hp: r.hp, mp: r.mp, atk: r.attack, def: r.defence, agi: r.agility,
    exp: r.exp, gold: r.gold, acts: r.wordBits.extraActions, aiRule: r.wordBits.aiRule,
    onceMask: r.wordBits.onceMask, word: r.word, dropStep1: r.dropStep1, dropStep2: r.dropStep2,
    drop1: t.drop1, drop2: t.drop2, bossBit: (t.enrage >>> 28) & 1,
    companionBaseBestiary: baseIdToBestiary.has(r.number) ? baseIdToBestiary.get(r.number) : null,
    companionAddedKey: addedIdToKey.has(r.number) ? addedIdToKey.get(r.number) : null
  };
});
const rowsByKind = new Map();
for (const r of usRows) {
  if (!rowsByKind.has(r.kind)) rowsByKind.set(r.kind, []);
  rowsByKind.get(r.kind).push(r);
}
const unmappedUsa = usRows.filter(r => r.companionBaseBestiary === null && r.companionAddedKey === null);
const classSummary = {
  totalRows: usRows.length,
  mappedBase: usRows.filter(r => r.companionBaseBestiary !== null).length,
  mappedAddedOnly: usRows.filter(r => r.companionBaseBestiary === null && r.companionAddedKey !== null).length,
  unmapped: unmappedUsa.length,
  kind0Rows: usRows.filter(r => r.kind === 0).length,
  kind0Examples: usRows.filter(r => r.kind === 0),
  unmappedRows: unmappedUsa,
  multiRowKinds: [...rowsByKind.entries()].filter(([k, v]) => v.length > 1).length,
  multiRowKindExtraRows: [...rowsByKind.values()].reduce((n, v) => n + Math.max(0, v.length - 1), 0),
  kindsWithRows: rowsByKind.size,
  examplesMultiRow: [...rowsByKind.entries()].filter(([k, v]) => v.length > 1).slice(0, 8).map(([k, v]) => ({
    kind: k, rows: v.map(r => ({ number: r.number, name: r.name, code: r.code, hp: r.hp, exp: r.exp, modelCode: r.code, companionBaseBestiary: r.companionBaseBestiary }))
  })),
  sharedModels: (() => {
    const byCode = new Map();
    for (const r of usRows) { if (!byCode.has(r.code)) byCode.set(r.code, []); byCode.get(r.code).push(r); }
    const groups = [...byCode.entries()].filter(([c, v]) => v.length > 1);
    return { distinctCodes: byCode.size, sharedCodeGroups: groups.length, rowsInSharedGroups: groups.reduce((n, [, v]) => n + v.length, 0),
      top: groups.sort((a, b) => b[1].length - a[1].length).slice(0, 8).map(([code, v]) => ({ code, count: v.length, numbers: v.map(r => r.number), names: v.map(r => r.name) })) };
  })(),
  companionIdsMissingFromUsa: cmpStats.idsMissingFromUsa,
  bestiary303: rowsByKind.get(303)?.map(r => ({ number: r.number, name: r.name, code: r.code, hp: r.hp, atk: r.atk, def: r.def, agi: r.agi, companionBaseBestiary: r.companionBaseBestiary, companionAddedKey: r.companionAddedKey })) || []
};

// mon_list analysis
const listNumbers = [...new Set(monList.rows.map(r => r.number))];
const listCheck = {
  count: monList.rows.length,
  numberDistinct: listNumbers.length,
  numberMin: Math.min(...listNumbers), numberMax: Math.max(...listNumbers),
  firstRows: monList.rows.slice(0, 8),
  numbersMissingFrom1to307: (() => { const s = new Set(listNumbers); const m = []; for (let i = 1; i <= 307; i++) if (!s.has(i)) m.push(i); return m; })(),
  numbersOutside1to307: listNumbers.filter(n => n < 1 || n > 307),
  duplicateNumbers: listNumbers.filter(n => monList.rows.filter(r => r.number === n).length > 1),
  w0Distinct: new Set(monList.rows.map(r => r.w0)).size,
  u0eDistinct: [...new Set(monList.rows.map(r => r.u0e))],
  tailNonZeroCount: monList.rows.filter(r => r.tail.some(x => x !== 0)).length,
  codeMatchesMonData: monList.rows.filter(r => { const d = dataByNum.get(r.number); return d && d.code === r.code; }).length,
  nameMatchesMonData: monList.rows.filter(r => { const d = dataByNum.get(r.number); return d && d.nameRaw === r.name; }).length,
  byNumberKindMatches: monList.rows.filter(r => r.number === dataByNum.get(r.number)?.kind).length
};

// Selection for the 25+ comparison table (30 representative bestiary entries)
const compareKinds = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 14, 15, 16, 17, 18, 19, 20, 46, 54, 70, 91, 180, 250, 290, 297, 300, 301, 302, 303, 307];
const compareRows = compareKinds.map(k => {
  const e = baseEntries.find(x => x.number === k);
  if (!e) return { bestiary: k, missingCompanion: true };
  const entries = usRows.filter(r => r.kind === k || (r.companionBaseBestiary === k));
  const primary = usRows.find(r => r.number === e.ids[0]) || entries[0];
  const formKinds = e.forms ? e.forms.map(f => f.number || f.kind || f.id || null) : null;
  return {
    bestiary: k, name: entries[0]?.name ?? "", companionSlug: text.monsters?.[String(k)]?.[0] ?? null,
    companionIds: e.ids, usaRowsForKind: entries.map(r => r.number),
    model: e.model, usaModel: primary?.code, familyCompanion: e.family, familyUsa: primary?.family,
    hp: e.hp, mp: e.mp, atk: e.atk, def: e.def, agi: e.agi, exp: e.exp, gold: e.gold, acts: e.acts,
    usaPrimary: primary ? { number: primary.number, hp: primary.hp, mp: primary.mp, atk: primary.atk, def: primary.def, agi: primary.agi, exp: primary.exp, gold: primary.gold, acts: primary.acts, dropStep1: primary.dropStep1, dropStep2: primary.dropStep2, drop1: primary.drop1, drop2: primary.drop2 } : null,
    elementsCompanion: e.elements, ailmentsCompanion: e.ailments,
    common: e.common, rare: e.rare,
    allStatsMatch: primary ? (primary.hp === e.hp && primary.mp === e.mp && primary.atk === e.atk && primary.def === e.def && primary.agi === e.agi && primary.exp === e.exp && primary.gold === e.gold && primary.acts === e.acts) : false,
    defDiffersAgi: e.def !== e.agi,
    forms: e.forms || null
  };
});

const result = {
  generatedUtc: new Date().toISOString(),
  inputs: hashInfo,
  verify,
  companion,
  classSummary,
  monList: listCheck,
  compareRows,
  tables: {
    monData: monData.rows,
    monListRows: monList.rows,
    mod: mod.rows,
    btl: btl.rows
  }
};
writeFileSync(join(outDir, "monster-dump.json"), JSON.stringify(result, null, 2));
writeFileSync(join(outDir, "us-rows.json"), JSON.stringify(usRows, null, 2));
console.log(JSON.stringify({
  hashInfo,
  verify: { order: verify.order, counts: verify.counts, numberRange: verify.numberRange, fields: verify.fields.mismatches, wordMapping: verify.wordMapping, u26u27: verify.u26u27, lastU16: verify.lastU16 },
  companion: { baseCount: companion.baseCount, addedCount: companion.addedCount, addedSummary: companion.addedSummary, formsCount: companion.formsCount, formRowsCount: companion.formRowsCount, modelDistinct: companion.modelDistinct, idsCount: companion.idsCount, elemAilMap: companion.fields.elemAilMap, matches: companion.fields.cmpStats.matches, mismatchCounts: Object.fromEntries(Object.entries(companion.fields.cmpStats.mismatches).map(([k, v]) => [k, v.length])), mismatchSamples: Object.fromEntries(Object.entries(companion.fields.cmpStats.mismatches).map(([k, v]) => [k, v.slice(0, 3)])), idsMissingFromUsa: companion.fields.cmpStats.idsMissingFromUsa },
  classSummary: { ...classSummary, examplesMultiRow: classSummary.examplesMultiRow.slice(0, 3), unmappedRows: classSummary.unmappedRows.slice(0, 30), kind0Examples: classSummary.kind0Examples },
  monList: listCheck,
  compareRows: compareRows.map(r => ({ ...r, forms: r.forms ? r.forms.length : null }))
}, null, 2));
