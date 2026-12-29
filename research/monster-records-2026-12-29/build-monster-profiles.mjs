// Build provenance-carrying per-monster profiles from a generated semantic index and a
// prepared USA YDQE workspace. The ROM and extracted files are read only; output is JSON.
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const [semanticPath, workspace, outPath] = process.argv.slice(2);
if (!semanticPath || !workspace || !outPath) {
  console.error("usage: bun build-monster-profiles.mjs <semantic-index.json> <workspace> <output.json>");
  process.exit(2);
}
const semantic = JSON.parse(readFileSync(semanticPath, "utf8"));
const prm = join(workspace, "UNPACKED", "data", "data", "prm");
const mapRoot = join(workspace, "UNPACKED", "data", "data", "map");
const u16 = (b, p) => b.readUInt16LE(p);
const u32 = (b, p) => b.readUInt32LE(p);
const hex = (n) => "0x" + n.toString(16).toUpperCase();

function readTagged(path) {
  const b = readFileSync(path);
  if (b.length < 16) throw new Error(`tagged script is short: ${path}`);
  const count = u32(b, 0), stringStart = u32(b, 4), stringLength = u32(b, 8);
  if (stringStart < 16 || stringStart + stringLength > b.length || count > (b.length - 16) / 4)
    throw new Error(`invalid tagged script header: ${path}`);
  const rows = [];
  let p = 16;
  for (let index = 0; index < count; index++) {
    if (p + 4 > stringStart) throw new Error(`instruction header exceeds string pool: ${path} #${index}`);
    const opcode = u16(b, p), argc = b[p + 2];
    const argsAt = p + Math.ceil((3 + Math.ceil(argc / 4)) / 4) * 4;
    if (argsAt + argc * 4 > stringStart) throw new Error(`instruction args exceed string pool: ${path} #${index}`);
    const args = [];
    for (let i = 0; i < argc; i++) {
      const tag = (b[p + 3 + Math.floor(i / 4)] >> (2 * (i % 4))) & 3;
      const raw = b.readInt32LE(argsAt + i * 4);
      if (tag === 1) args.push(raw);
      else if (tag === 2) args.push(b.readFloatLE(argsAt + i * 4));
      else if (tag === 0 && raw === -1) args.push("");
      else if (tag === 0 && raw >= 0 && raw < stringLength) {
        const start = stringStart + raw;
        const end = b.indexOf(0, start);
        if (end < 0 || end >= stringStart + stringLength) throw new Error(`unterminated script string: ${path} #${index}`);
        args.push(new TextDecoder("shift-jis").decode(b.subarray(start, end)));
      } else if (tag === 0 && raw < 0) args.push(null);
      else throw new Error(`unsupported tagged argument type ${tag}: ${path} #${index}`);
    }
    rows.push({ index, offset: p, opcode, args });
    p = argsAt + argc * 4;
  }
  return rows;
}

function readMonsInfo(path) {
  const b = readFileSync(path);
  if (b.length < 8) throw new Error("mons_info2.nat is shorter than its header");
  const count = u16(b, 0), stringCount = u16(b, 2), byteCount = u32(b, 4) & 0x7fffffff;
  const nodesAt = 8, indexAt = nodesAt + count * 0x30, stringsAt = indexAt + stringCount * 4;
  if (stringsAt + byteCount !== b.length) throw new Error(`mons_info2 bounds fail: ${stringsAt}+${byteCount} != ${b.length}`);
  const byId = new Map();
  for (let row = 0; row < count; row++) {
    const p = nodesAt + row * 0x30, id = u16(b, p + 4), n = b[p + 0x0c], first = u32(b, p + 0x2c);
    if (n > 0 && first + n > stringCount) throw new Error(`mons_info2 string index out of range at row ${row}`);
    const animations = [];
    for (let i = 0; i < n; i++) {
      const off = u32(b, indexAt + (first + i) * 4);
      if (off >= byteCount) throw new Error(`mons_info2 string offset out of range at row ${row}`);
      const start = stringsAt + off;
      let end = start;
      while (end < b.length && b[end] !== 0) end++;
      if (end >= b.length) throw new Error(`mons_info2 string is unterminated at row ${row}`);
      animations.push(b.toString("ascii", start, end));
    }
    if (byId.has(id)) throw new Error(`duplicate mons_info2 internal id ${id}`);
    byId.set(id, { row, offset: hex(p), count: n, animations });
  }
  return { count, stringCount, byId };
}

const fieldRows = readTagged(join(prm, "encfld.bin"));
const mapRows = readTagged(join(mapRoot, "maplist9.bin"));
const areaByMap = new Map();
for (const row of mapRows) {
  if (row.opcode !== 0x67 || row.args.length !== 22 || !Number.isInteger(row.args[0]) || typeof row.args[4] !== "string") continue;
  const mapId = row.args[0], areaCode = row.args[4];
  if (!areaByMap.has(mapId)) areaByMap.set(mapId, new Set());
  areaByMap.get(mapId).add(areaCode);
}
const mapListAreaCodes = new Set([...areaByMap.values()].flatMap((codes) => [...codes]));
const encounterById = new Map();
let currentMapId = null, currentZone = null;
for (const row of fieldRows) {
  if (row.opcode === 0x69 && Number.isInteger(row.args[0])) { currentMapId = row.args[0]; currentZone = null; continue; }
  if (row.opcode === 0x68 && Number.isInteger(row.args[0])) { currentZone = row.args[0]; continue; }
  if (row.opcode !== 0x67 || !Number.isInteger(row.args[0])) continue;
  const packedMonster = row.args[0], internalId = packedMonster & 0x0fff;
  const areas = [...(areaByMap.get(currentMapId) ?? [])];
  const entry = {
    table: "UNPACKED/data/data/prm/encfld.bin", opcode: "0x67", instruction: row.index, offset: hex(row.offset),
    mapId: currentMapId, zone: currentZone, packedMonster, internalMonsterId: internalId,
    byteState: "Verified", interpretationState: "Corroborated", state: "Corroborated",
    source: "USA bytes; DQIX Encounters opcode interpretation is corroborated against companion documentation and USA script structure"
  };
  if (areas.length === 1) entry.areaCode = areas[0];
  else {
    entry.state = "Unknown";
    entry.unknownReason = areas.length ? "map ID maps to multiple area codes" : "no unique maplist9 area-code row for this map ID";
  }
  if (!encounterById.has(internalId)) encounterById.set(internalId, []);
  encounterById.get(internalId).push(entry);
}

const info = readMonsInfo(join(prm, "mons_info2.nat"));
const entities = semantic.Entities.filter((e) => e.EntityType === "monster");
const profiles = [];
const totals = {
  profiles: entities.length, uniqueInternalIds: new Set(), bestiaryPopulated: 0, englishNamed: 0,
  battleRecordJoins: 0, gameplayFieldSets: 0, modelCodeFields: 0, verifiedModelLinks: 0,
  monsterInfoRows: 0, variantLinkedProfiles: 0, encounterProfiles: 0, encounterRows: 0,
  mappedEncounterRows: 0, unmappedEncounterRows: 0, distinctAreaCodes: new Set(),
  animationLinks: 0, verifiedAnimationLinks: 0, inferredAnimationLinks: 0,
  localizedNamesByLanguage: { de: 0, en: 0, es: 0, fr: 0, it: 0 }
};
const exceptions = { bestiaryNumberZero: [], englishNameMissing: [], encounterRowsMissing: [], monsterInfoRowsMissing: [] };
for (const entity of entities) {
  const fields = entity.MonsterData?.Fields ?? {};
  const id = fields.internalMonsterId?.Value;
  if (!Number.isInteger(id)) throw new Error(`missing internalMonsterId in ${entity.EntityId}`);
  if (totals.uniqueInternalIds.has(id)) throw new Error(`duplicate semantic monster internal id ${id}`);
  totals.uniqueInternalIds.add(id);
  const names = (entity.Names ?? []).map((n) => ({
    language: n.Language, value: n.Name, state: n.Confidence === "verified" ? "Verified" : n.Confidence === "corroborated" ? "Corroborated" : "Candidate",
    source: n.Evidence?.Source ?? "semantic index", record: n.Evidence?.Record ?? null
  }));
  for (const name of names) if (name.value && Object.hasOwn(totals.localizedNamesByLanguage, name.language)) totals.localizedNamesByLanguage[name.language]++;
  if (names.some((n) => n.language === "en" && n.value)) totals.englishNamed++;
  else exceptions.englishNameMissing.push(id);
  if (fields.bestiaryNumber?.Value) totals.bestiaryPopulated++;
  else exceptions.bestiaryNumberZero.push(id);
  if (entity.Relationships?.some((r) => r.Type === "gameplay-record" && r.Confidence === "verified")) totals.battleRecordJoins++;
  if (Object.keys(fields).length === 18) totals.gameplayFieldSets++;
  if (fields.modelCode?.Value) totals.modelCodeFields++;
  const modelRelationship = (entity.Relationships ?? []).find((r) => r.Type === "model" && r.Confidence === "verified");
  if (modelRelationship) totals.verifiedModelLinks++;
  const mi = info.byId.get(id);
  if (mi) totals.monsterInfoRows++;
  else exceptions.monsterInfoRowsMissing.push(id);
  const variants = (entity.Relationships ?? []).filter((r) => r.Type === "variant").map((r) => ({
    entityId: r.TargetEntityId, state: r.Confidence === "verified" ? "Verified" : "Corroborated", source: r.Evidence?.Source, record: r.Evidence?.Record
  }));
  if (variants.length) totals.variantLinkedProfiles++;
  const encounters = encounterById.get(id) ?? [];
  if (encounters.length) totals.encounterProfiles++;
  else exceptions.encounterRowsMissing.push(id);
  totals.encounterRows += encounters.length;
  for (const e of encounters) {
    if (e.areaCode) { totals.mappedEncounterRows++; totals.distinctAreaCodes.add(e.areaCode); }
    else totals.unmappedEncounterRows++;
  }
  const resourceById = new Map((entity.Resources ?? []).map((r) => [r.ResourceId, r]));
  const animations = (entity.Relationships ?? []).filter((r) => r.Type === "animation").map((r) => {
    const resource = resourceById.get(r.TargetResourceId);
    const memberPath = resource?.RelativePath ?? r.Evidence?.Source ?? "";
    const leaf = memberPath.split("!").at(-1) ?? "";
    const clipName = leaf.replace(/\.(nsbca|bcfg)$/i, "").split(".").at(-1);
    const explicitlyNamed = !!mi?.animations.some((name) => name === clipName);
    const assignmentState = explicitlyNamed ? "Verified" : "Inferred";
    totals.animationLinks++;
    if (explicitlyNamed) totals.verifiedAnimationLinks++; else totals.inferredAnimationLinks++;
    return {
      resourceId: r.TargetResourceId, memberPath, member: leaf, clipName,
      membershipState: resource?.Confidence === "verified" ? "Verified" : "Candidate",
      assignmentState,
      assignmentSource: explicitlyNamed
        ? "mons_info2.nat exact animation-name list joined by internal ID; Overlay-14 loads the model/motion archive and selects info->animations_[0]"
        : "semantic package membership only; no exact clip-name match in the USA mons_info2 record",
      state: assignmentState
    };
  });
  profiles.push({
    entityId: entity.EntityId,
    fields: Object.fromEntries(Object.entries(fields).map(([name, field]) => [name, field])),
    localizedNames: {
      value: names, state: names.length ? "Verified" : "Unknown",
      source: "mon_data.gp2 and mon_list.gp2 language tables; each value has its own source and record"
    },
    battleRecord: {
      value: entity.Relationships?.find((r) => r.Type === "gameplay-record")?.TargetResourceId ?? null,
      state: entity.Relationships?.some((r) => r.Type === "gameplay-record" && r.Confidence === "verified") ? "Verified" : "Unknown",
      source: "mon_btldata.nat; record join by internal monster ID",
      evidence: entity.Relationships?.find((r) => r.Type === "gameplay-record")?.Evidence ?? null
    },
    model: {
      value: fields.modelCode?.Value ?? null,
      state: modelRelationship?.Confidence === "verified" ? "Verified" : "Unknown",
      source: fields.modelCode?.Provenance?.SourceTable ?? "mon_data model-code source",
      relationships: (entity.Relationships ?? []).filter((r) => ["package", "model"].includes(r.Type)).map((r) => ({ type: r.Type, resourceId: r.TargetResourceId, state: r.Confidence === "verified" ? "Verified" : "Corroborated", source: r.Evidence?.Source, record: r.Evidence?.Record }))
    },
    variants: { value: variants, state: variants.length ? "Verified" : "Verified", source: "mon_data bestiary number/model-code grouping; semantic index relationship evidence" },
    encounters: {
      value: encounters, state: encounters.length ? "Corroborated" : "Unknown",
      source: "encfld.bin 0x67 joined to map context 0x69/0x68 and maplist9.bin 0x67; unmatched rows retained with reason",
      evidenceNeeded: encounters.length ? null : "Trace alternate encounter, placement, and script-spawn paths; absence from encfld.bin alone does not establish that this monster never appears."
    },
    monsterInfo: mi ? { value: mi.animations, state: "Verified", source: "mons_info2.nat", row: mi.row, offset: mi.offset, animationCount: mi.count } : { value: [], state: "Unknown", source: "mons_info2.nat has no internal-ID row" },
    animations: { value: animations, state: animations.some((a) => a.assignmentState === "Verified") ? "Verified" : animations.length ? "Inferred" : "Unknown", source: "enemy.gp2 nested resources plus mons_info2 exact clip names and Overlay-14 loader trace" }
  });
}

if (profiles.length !== 438 || info.count !== 438 || info.byId.size !== 438)
  throw new Error(`expected 438 semantic and mons_info2 profiles; got ${profiles.length}, ${info.count}, ${info.byId.size}`);
if (totals.uniqueInternalIds.size !== 438) throw new Error("semantic monster internal IDs are not unique");
const output = {
  schemaVersion: 1, kind: "dqix-connected-monster-profiles", generatedFrom: semantic.Generator,
  romSHA256: semantic.RomSHA256,
  states: ["Verified", "Corroborated", "Candidate", "Unknown", "Inferred"],
  encounterInterpretation: "Rows and offsets are direct USA bytes. Monster/map/zone opcode meaning is Corroborated from DQIX encounter documentation; Unknown area joins are kept per row.",
  animationInterpretation: "A mons_info2 clip name matching a named animation member is Verified as an ID-to-clip association. Overlay 14 directly selects animations_[0] for its bestiary model; other package members and config files with no exact model-record name remain Inferred.",
  summary: {
    profiles: totals.profiles, uniqueInternalIds: totals.uniqueInternalIds.size,
    bestiaryPopulated: totals.bestiaryPopulated, bestiaryZero: totals.profiles - totals.bestiaryPopulated,
    englishNamed: totals.englishNamed, englishNameMissing: totals.profiles - totals.englishNamed,
    localizedNamesByLanguage: totals.localizedNamesByLanguage,
    battleRecordJoins: totals.battleRecordJoins, gameplayFieldSets: totals.gameplayFieldSets,
    modelCodeFields: totals.modelCodeFields, verifiedModelLinks: totals.verifiedModelLinks,
    monsterInfoRows: totals.monsterInfoRows, variantLinkedProfiles: totals.variantLinkedProfiles,
    profilesWithEncounterRows: totals.encounterProfiles, encounterRows: totals.encounterRows,
    mappedEncounterRows: totals.mappedEncounterRows, unmappedEncounterRows: totals.unmappedEncounterRows,
    mapAreas: mapListAreaCodes.size, mapAreasWithEncounterRows: totals.distinctAreaCodes.size,
    mapAreaCodes: [...totals.distinctAreaCodes].sort(),
    animationLinks: totals.animationLinks, verifiedAnimationLinks: totals.verifiedAnimationLinks,
    inferredAnimationLinks: totals.inferredAnimationLinks,
    joinExceptions: {
      bestiaryNumberZero: exceptions.bestiaryNumberZero.sort((a,b) => a-b),
      englishNameMissing: exceptions.englishNameMissing.sort((a,b) => a-b),
      encounterRowsMissing: exceptions.encounterRowsMissing.sort((a,b) => a-b),
      monsterInfoRowsMissing: exceptions.monsterInfoRowsMissing.sort((a,b) => a-b)
    }
  },
  profiles
};
const { profiles: profileRows, ...header } = output;
const body = profileRows.map((profile) => "    " + JSON.stringify(profile)).join(",\n");
writeFileSync(outPath, JSON.stringify(header, null, 2).slice(0, -1) + ",\n  \"profiles\": [\n" + body + "\n  ]\n}\n", "utf8");
console.log(JSON.stringify({
  profiles: totals.profiles, battleRecordJoins: totals.battleRecordJoins,
  gameplayFieldSets: totals.gameplayFieldSets, modelLinks: totals.verifiedModelLinks,
  monsterInfoRows: totals.monsterInfoRows, encounterProfiles: totals.encounterProfiles,
  encounterRows: totals.encounterRows, mapAreasWithEncounterRows: totals.distinctAreaCodes.size,
  verifiedAnimationLinks: totals.verifiedAnimationLinks, inferredAnimationLinks: totals.inferredAnimationLinks
}));
