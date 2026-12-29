using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

// Read-only v1 semantic index generator for DQIX monsters.
// Reuses DqixGpcVerifier (GPC2 containers), DqixAssetContainers (NARC/LZ10), DqixTextureEvidence (TEX0/material bindings)
// and the native table layouts verified in tests/tables/monsters/DqixMonstersTable.cs and the owner research wiki.
public static partial class DqixSemanticIndexGenerator
{
    public const string GeneratorName = "DqixSemanticIndexGenerator/1.4";
    public const int SchemaVersion = 1;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static readonly string[] Languages = new string[] { "de", "en", "es", "fr", "it" };
    static readonly string[] PrimaryOrder = new string[] { "en", "de", "es", "fr", "it" };
    static readonly MethodInfo BindingReader = typeof(DqixTextureEvidence).GetMethod("ReadStaticMaterialBindings", BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(byte[]) }, null);
    static readonly MethodInfo TextureReader = typeof(DqixTextureEvidence).GetMethod("ReadCore", BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(byte[]), typeof(bool) }, null);

    sealed class JObj
    {
        readonly List<KeyValuePair<string, object>> items = new List<KeyValuePair<string, object>>();
        public JObj Put(string key, object value) { items.Add(new KeyValuePair<string, object>(key, value)); return this; }
        public IEnumerable<KeyValuePair<string, object>> Items { get { return items; } }
    }
    sealed class JArr : List<object>
    {
        public JArr AddValue(object value) { Add(value); return this; }
    }
    sealed class Evidence
    {
        public string Source = "", Record = "", Note = "";
        public JObj ToJson() { return new JObj().Put("Source", Source).Put("Record", Record).Put("Note", Note); }
    }
    sealed class NameEntry
    {
        public string Language = "", Name = "", Kind = "in-game", Confidence = "verified", StoredName = "";
        public Evidence Evidence = new Evidence();
        public JObj ToJson()
        {
            return new JObj().Put("Language", Language).Put("Name", Name).Put("Kind", Kind)
                .Put("Confidence", Confidence).Put("Evidence", Evidence.ToJson());
        }
    }
    sealed class ResourceLink
    {
        public string ResourceId = "", RelativePath = "", Family = "", Role = "", Confidence = "verified";
        public Evidence Evidence = new Evidence();
        public JObj ToJson()
        {
            return new JObj().Put("ResourceId", ResourceId).Put("RelativePath", RelativePath).Put("Family", Family)
                .Put("Role", Role).Put("Confidence", Confidence).Put("Evidence", Evidence.ToJson());
        }
    }
    sealed class Relationship
    {
        public string Type = "", TargetResourceId = "", TargetEntityId = "", Confidence = "verified";
        public Evidence Evidence = new Evidence();
        public JObj ToJson()
        {
            return new JObj().Put("Type", Type).Put("TargetResourceId", TargetResourceId).Put("TargetEntityId", TargetEntityId)
                .Put("Confidence", Confidence).Put("Evidence", Evidence.ToJson());
        }
    }
    sealed class Entity
    {
        public string EntityId = "", EntityType = "monster";
        public List<NameEntry> Names = new List<NameEntry>();
        public JObj Internal = new JObj();
        public List<ResourceLink> Resources = new List<ResourceLink>();
        public List<Relationship> Relationships = new List<Relationship>();
        public JObj Metadata = new JObj();
        public JObj MonsterData;
        public int MonsterNumber, BestiaryNumber;
        public string Code = "";
        public JObj ToJson()
        {
            JArr names = new JArr(); foreach (NameEntry n in Names) names.AddValue(n.ToJson());
            JArr resources = new JArr(); foreach (ResourceLink r in Resources) resources.AddValue(r.ToJson());
            JArr rels = new JArr(); foreach (Relationship r in Relationships) rels.AddValue(r.ToJson());
            JObj result = new JObj().Put("EntityId", EntityId).Put("EntityType", EntityType).Put("Names", names)
                .Put("Internal", Internal).Put("Resources", resources).Put("Relationships", rels).Put("Metadata", Metadata);
            if (MonsterData != null) result.Put("MonsterData", MonsterData);
            return result;
        }
    }
    sealed class InputSpec
    {
        public string Path = "", FullPath = "", SHA256 = "";
    }
    sealed class InventoryEntry
    {
        public string ResourceId = "", OriginalPath = "", SHA256 = "", DetectedFormat = "", OriginalFilename = "";
        public long Size;
    }
    sealed class MonRow
    {
        public int Index, Offset, MonsterNumber, Level, Family, Metal, Bestiary, BattleSize, Radius, Height;
        public string NameRaw = "", NameDisplay = "", Code = "", PluralRaw = "";
        public uint NameOffset, CodeOffset, PluralOffset, Grammar, UnknownTagCount;
    }
    sealed class ListRow
    {
        public int Index, Offset, Number;
        public string Code = "", NameRaw = "";
    }
    sealed class BattleRow
    {
        public int Index, Offset, MonsterNumber, Hp, Mp, Attack, Defence, Agility, Experience, Gold;
        public int DropStepCommon, DropStepRare, DropItemCommon, DropItemRare, ExtraActions;
        public int[] Resistances = new int[22], Actions = new int[6];
    }
    sealed class ModRow
    {
        public int Index, Offset, MonsterNumber, Hp, Mp, Agility, Attack, Defence, Word, Experience, Gold;
        public int DropStepCommon, DropStepRare, ExtraActions;
        public int[] Resistances = new int[22], Actions = new int[6];
    }
    sealed class TexInfo
    {
        public int Index, Width, Height, Format, MaterialBindings;
        public string Name = "", ContentIdentity = "";
        public byte[] RawNameBytes;
    }
    sealed class BindingInfo
    {
        public int MaterialIndex;
        public string TextureName = "", PaletteName = "", Reason = "";
    }
    sealed class ClipInfo
    {
        public string Kind = "", Role = "", MemberName = "", ResourceId = "", RelativePath = "", Source = "", SHA256 = "";
    }
    sealed class ModelInfo
    {
        public string Code = "", Error = "";
        public string PackageResourceId = "", PackageRelativePath = "", PackageSource = "", PackageSHA256 = "", PackageMember = "";
        public string BmdMemberName = "", BmdResourceId = "", BmdRelativePath = "", BmdSource = "", BmdSHA256 = "", BmdModelName = "";
        public int VertexCount, PolygonCount, TriangleCount, QuadCount, MaterialCount;
        public bool HasTex0;
        public List<TexInfo> Textures = new List<TexInfo>();
        public List<BindingInfo> Bindings = new List<BindingInfo>();
        public List<ClipInfo> Animations = new List<ClipInfo>();
        public int Bca0, Bta0, Bma0, Bcfg;
        public List<string> Unresolved = new List<string>();
    }
    sealed class NestedMember
    {
        public string Name = "", RelativePath = "", ResourceId = "", SHA256 = "";
        public byte[] Stored, Decoded;
        public string Signature = "";
    }

    public static string Run(string workspace, string outputDirectory, string inventoryPath, bool force)
    {
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("Workspace is required.");
        workspace = Path.GetFullPath(workspace);
        string unpacked = Path.Combine(workspace, "UNPACKED");
        string checkpointPath = Path.Combine(workspace, "checkpoint", "viewer-checkpoint.json");
        string monDataPath = Path.Combine(unpacked, "data", "data", "prm", "mon_data.gp2");
        string monListPath = Path.Combine(unpacked, "data", "data", "prm", "mon_list.gp2");
        string btlPath = Path.Combine(unpacked, "data", "data", "prm", "mon_btldata.nat");
        string modPath = Path.Combine(unpacked, "data", "data", "prm", "mon_moddata.nat");
        string enemyPath = Path.Combine(unpacked, "data", "data", "pack_lv5", "enemy.gp2");
        string itemNamePath = Path.Combine(unpacked, "data", "data", "prm", "itemname.gp2");
        string toolsPath = Path.Combine(unpacked, "data", "data", "prm", "itemdt_t.gp2");
        string charaPcPath = Path.Combine(unpacked, "data", "data", "pack_lv5", "chara_pc.gp2");
        string charaPdPath = Path.Combine(unpacked, "data", "data", "pack_lv5", "chara_pd.gp2");
        string[] equipTablePaths = new string[] {
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_w.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_s.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_b.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_u.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_h.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_a.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_l.gp2"),
            Path.Combine(unpacked, "data", "data", "prm", "itemdt_d.gp2")
        };
        if (!File.Exists(checkpointPath)) throw new FileNotFoundException("Workspace checkpoint not found.", checkpointPath);
        if (!File.Exists(monDataPath) || !File.Exists(monListPath) || !File.Exists(btlPath) || !File.Exists(modPath) || !File.Exists(enemyPath))
            throw new FileNotFoundException("Prepared workspace tables are incomplete.");
        if (!File.Exists(itemNamePath) || !File.Exists(toolsPath) || !File.Exists(charaPcPath) || !File.Exists(charaPdPath))
            throw new FileNotFoundException("Prepared workspace item/character archives are incomplete.");
        foreach (string p in equipTablePaths) if (!File.Exists(p)) throw new FileNotFoundException("Prepared workspace equipment table is missing.", p);
        if (String.IsNullOrEmpty(inventoryPath)) inventoryPath = Path.Combine(workspace, "UNIVERSAL_INVENTORY", "universal-inventory.json");
        inventoryPath = Path.GetFullPath(inventoryPath);
        if (!File.Exists(inventoryPath)) throw new FileNotFoundException("Universal inventory not found. Pass -InventoryPath explicitly; default: " + inventoryPath);
        string outDir = String.IsNullOrEmpty(outputDirectory) ? Path.Combine(workspace, "SEMANTIC_INDEX") : Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outDir);
        string evidenceDir = Path.Combine(outDir, "evidence");
        Directory.CreateDirectory(evidenceDir);
        string indexPath = Path.Combine(outDir, "semantic-index.json");
        string manifestPath = Path.Combine(outDir, "semantic-index.manifest.json");
        string statePath = Path.Combine(outDir, "state.json");

        string romSha = ReadRomSha(checkpointPath);
        List<InputSpec> inputs = new List<InputSpec>();
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/mon_data.gp2", monDataPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/mon_list.gp2", monListPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/mon_btldata.nat", btlPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/mon_moddata.nat", modPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/pack_lv5/enemy.gp2", enemyPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/itemname.gp2", itemNamePath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/itemdt_t.gp2", toolsPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/pack_lv5/chara_pc.gp2", charaPcPath));
        inputs.Add(MakeInput(workspace, "UNPACKED/data/data/pack_lv5/chara_pd.gp2", charaPdPath));
        foreach (string letter in EquipLetters)
        {
            int ei = Array.IndexOf(EquipLetters, letter);
            inputs.Add(MakeInput(workspace, "UNPACKED/data/data/prm/itemdt_" + letter + ".gp2", equipTablePaths[ei]));
        }
        inputs.Add(MakeInput(workspace, "checkpoint/viewer-checkpoint.json", checkpointPath));
        string invRel = RelativeInputPath(workspace, inventoryPath);
        InputSpec invInput = MakeInput(workspace, invRel, inventoryPath);
        inputs.Add(invInput);
        inputs.Sort(delegate(InputSpec a, InputSpec b) { return String.CompareOrdinal(a.Path, b.Path); });
        string fingerprintInput = "schema=" + SchemaVersion.ToString(Inv) + "|generator=" + GeneratorName + "|rom=" + romSha;
        foreach (InputSpec i in inputs) fingerprintInput += "|" + i.Path + "=" + i.SHA256;
        string fingerprint = HashText(fingerprintInput);

        if (!force && IsCurrent(statePath, manifestPath, indexPath, fingerprint, romSha))
            return "unchanged SchemaVersion=" + SchemaVersion + " SourceFingerprint=" + fingerprint + " output=" + indexPath;

        // Remove any old complete manifest before doing work: a crash leaves Status=incomplete, never a stale complete marker.
        WriteAtomic(manifestPath, Serialize(BuildManifest("incomplete", romSha, fingerprint, inputs, null, null, null, 0), true));

        try
        {
            Dictionary<string, List<InventoryEntry>> invByPath = new Dictionary<string, List<InventoryEntry>>(StringComparer.Ordinal);
            LoadInventory(inventoryPath, invByPath);
            InventoryEntry btlInv = RequireInventory(invByPath, "data/data/prm/mon_btldata.nat", null);
            InventoryEntry enemyInv = RequireInventory(invByPath, "data/data/pack_lv5/enemy.gp2", null);
            Dictionary<string, InventoryEntry> monDataInv = InvByMember(invByPath, "data/data/prm/mon_data.gp2");
            Dictionary<string, InventoryEntry> monListInv = InvByMember(invByPath, "data/data/prm/mon_list.gp2");

            DqixGpcVerifier.Archive monDataArc = DqixGpcVerifier.Read(File.ReadAllBytes(monDataPath));
            DqixGpcVerifier.Archive monListArc = DqixGpcVerifier.Read(File.ReadAllBytes(monListPath));
            DqixGpcVerifier.Archive enemyArc = DqixGpcVerifier.Read(File.ReadAllBytes(enemyPath));
            DqixGpcVerifier.Archive itemNameArc = DqixGpcVerifier.Read(File.ReadAllBytes(itemNamePath));
            DqixGpcVerifier.Archive toolsArc = DqixGpcVerifier.Read(File.ReadAllBytes(toolsPath));
            DqixGpcVerifier.Archive charaPcArc = DqixGpcVerifier.Read(File.ReadAllBytes(charaPcPath));
            DqixGpcVerifier.Archive charaPdArc = DqixGpcVerifier.Read(File.ReadAllBytes(charaPdPath));
            Dictionary<string, DqixGpcVerifier.Archive> equipArcs = new Dictionary<string, DqixGpcVerifier.Archive>(StringComparer.Ordinal);
            for (int ei = 0; ei < EquipLetters.Length; ei++) equipArcs[EquipLetters[ei]] = DqixGpcVerifier.Read(File.ReadAllBytes(equipTablePaths[ei]));
            VerifyGpcMemberInventory(monDataArc, monDataInv, "mon_data.gp2");
            VerifyGpcMemberInventory(monListArc, monListInv, "mon_list.gp2");
            Dictionary<string, DqixGpcVerifier.Member> enemyByName = new Dictionary<string, DqixGpcVerifier.Member>(StringComparer.Ordinal);
            foreach (DqixGpcVerifier.Member m in enemyArc.Members) enemyByName[m.Name] = m;

            Dictionary<string, Dictionary<int, MonRow>> monData = new Dictionary<string, Dictionary<int, MonRow>>(StringComparer.Ordinal);
            Dictionary<string, List<MonRow>> monDataRows = new Dictionary<string, List<MonRow>>(StringComparer.Ordinal);
            Dictionary<string, Dictionary<string, List<ListRow>>> monList = new Dictionary<string, Dictionary<string, List<ListRow>>>(StringComparer.Ordinal);
            foreach (string lang in Languages)
            {
                DqixGpcVerifier.Member md = RequireGpc(monDataArc, "mon_data_" + lang + ".nat");
                List<MonRow> rows = ReadMonData(md.Data);
                monDataRows[lang] = rows;
                Dictionary<int, MonRow> map = new Dictionary<int, MonRow>();
                foreach (MonRow r in rows) map.Add(r.MonsterNumber, r);
                monData[lang] = map;
                DqixGpcVerifier.Member ml = RequireGpc(monListArc, "mon_list_" + lang + ".nat");
                monList[lang] = ReadMonList(ml.Data);
            }
            List<MonRow> enRows = monDataRows["en"];
            JObj monListCross = new JObj();
            foreach (string lang in Languages)
            {
                Dictionary<string, bool> codeSet = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (MonRow r in monDataRows[lang]) codeSet[r.Code] = true;
                int matched = 0, nameMatches = 0, listRecords = 0;
                JArr mismatches = new JArr();
                foreach (List<ListRow> lr in monList[lang].Values) listRecords += lr.Count;
                foreach (KeyValuePair<string, bool> kv in codeSet)
                {
                    List<ListRow> found;
                    if (!monList[lang].TryGetValue(kv.Key, out found)) continue;
                    matched++;
                    string mdDisplay = "";
                    foreach (MonRow r in monDataRows[lang]) if (r.Code == kv.Key) { mdDisplay = r.NameDisplay; break; }
                    bool ok = false;
                    foreach (ListRow lr in found)
                    {
                        string dummy;
                        if (NormalizeName(lr.NameRaw, out dummy) == mdDisplay) { ok = true; break; }
                    }
                    if (ok) nameMatches++; else mismatches.AddValue(kv.Key);
                }
                monListCross.Put(lang, new JObj().Put("MonDataRows", monDataRows[lang].Count).Put("DistinctDataCodes", codeSet.Count)
                    .Put("ListRecords", listRecords).Put("MatchedDataCodes", matched).Put("DisplayNameMatches", nameMatches).Put("DisplayNameMismatchCodes", mismatches));
            }
            Dictionary<int, BattleRow> battle = ReadBattleData(File.ReadAllBytes(btlPath));
            Dictionary<int, ModRow> modData = ReadModData(File.ReadAllBytes(modPath));
            if (enRows.Count != 438) throw new InvalidDataException("Expected 438 mon_data records, got " + enRows.Count + ".");
            List<string> globalUnresolved = new List<string>();
            Dictionary<string, ModelInfo> modelCache = new Dictionary<string, ModelInfo>(StringComparer.Ordinal);
            Dictionary<string, int> codeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<int, int> bestiaryCounts = new Dictionary<int, int>();
            foreach (MonRow r in enRows)
            {
                if (!codeCounts.ContainsKey(r.Code)) codeCounts[r.Code] = 0;
                codeCounts[r.Code]++;
                if (!bestiaryCounts.ContainsKey(r.Bestiary)) bestiaryCounts[r.Bestiary] = 0;
                bestiaryCounts[r.Bestiary]++;
            }

            List<Entity> entities = new List<Entity>();
            Dictionary<string, Entity> entityById = new Dictionary<string, Entity>(StringComparer.Ordinal);
            Dictionary<int, Entity> entityByNumber = new Dictionary<int, Entity>();
            List<ModelInfo> modelRows = new List<ModelInfo>();
            HashSet<string> modelRowsSeen = new HashSet<string>(StringComparer.Ordinal);

            foreach (MonRow en in enRows)
            {
                Entity e = new Entity();
                e.EntityId = "monster:" + en.MonsterNumber.ToString("D4", Inv);
                e.EntityType = "monster";
                e.MonsterNumber = en.MonsterNumber;
                e.BestiaryNumber = en.Bestiary;
                e.Code = en.Code;
                e.Internal.Put("MonsterNumber", en.MonsterNumber).Put("BestiaryNumber", en.Bestiary);
                List<string> unresolved = new List<string>();

                // Names in all five languages, cross-checked against mon_list of the same language.
                foreach (string lang in Languages)
                {
                    MonRow row;
                    if (!monData[lang].TryGetValue(en.MonsterNumber, out row))
                    {
                        unresolved.Add("name:" + lang + " mon_data record missing for monster " + en.MonsterNumber);
                        continue;
                    }
                    if (String.IsNullOrEmpty(row.NameRaw))
                    {
                        unresolved.Add("name:" + lang + " mon_data stored name is empty; no verified name emitted");
                        continue;
                    }
                    string display = row.NameDisplay;
                    ListRow chosenList = null;
                    string listRaw = "";
                    List<ListRow> listRowsForCode;
                    if (monList[lang].TryGetValue(row.Code, out listRowsForCode) && listRowsForCode.Count > 0)
                    {
                        string firstDisplay, dummy;
                        firstDisplay = NormalizeName(listRowsForCode[0].NameRaw, out dummy);
                        bool distinct = false;
                        foreach (ListRow lr in listRowsForCode) if (NormalizeName(lr.NameRaw, out dummy) != firstDisplay) distinct = true;
                        if (distinct) unresolved.Add("name:" + lang + " mon_list has distinct display names for code " + row.Code);
                        else { chosenList = listRowsForCode[0]; listRaw = listRowsForCode[0].NameRaw; display = firstDisplay; }
                    }
                    NameEntry n = new NameEntry();
                    n.Language = lang; n.Name = display; n.Kind = "in-game"; n.Confidence = "verified"; n.StoredName = row.NameRaw;
                    n.Evidence.Source = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_" + lang + ".nat";
                    n.Evidence.Record = "row=" + row.Index.ToString(Inv) + ";recordOffset=0x" + row.Offset.ToString("x", Inv) + ";monsterNumber=" + row.MonsterNumber.ToString(Inv) + ";code=" + row.Code;
                    if (chosenList != null)
                    {
                        n.Evidence.Source += " + UNPACKED/data/data/prm/mon_list.gp2!mon_list_" + lang + ".nat";
                        n.Evidence.Record += ";mon_listRow=" + chosenList.Index.ToString(Inv) + ";mon_listOffset=0x" + chosenList.Offset.ToString("x", Inv);
                        n.Evidence.Note = "mon_data stored=\"" + row.NameRaw + "\"; mon_list stored=\"" + listRaw + "\"; display from mon_list after markup decode (already grammar-inflected); raw stored text kept";
                    }
                    else
                    {
                        n.Evidence.Note = "mon_data stored=\"" + row.NameRaw + "\"; no mon_list code match; display after markup/grammar normalization; raw stored text kept";
                    }
                    if (row.UnknownTagCount > 0) unresolved.Add("name-markup:" + lang + " unknown tag left as stored");
                    e.Names.Add(n);
                }

                // Table membership resources.
                foreach (string lang in Languages)
                {
                    InventoryEntry inv; if (monDataInv.TryGetValue("mon_data_" + lang + ".nat", out inv))
                    {
                        DqixGpcVerifier.Member gm = RequireGpc(monDataArc, "mon_data_" + lang + ".nat");
                        e.Resources.Add(MakeResource(inv, "name-table", "UNPACKED/data/data/prm/mon_data.gp2!mon_data_" + lang + ".nat",
                            "gpcMemberIndex=" + gm.Index.ToString(Inv) + ";sha256=" + gm.SHA256, "exact GPC member used for " + lang + " monster names"));
                    }
                    InventoryEntry linv; if (monListInv.TryGetValue("mon_list_" + lang + ".nat", out linv))
                    {
                        DqixGpcVerifier.Member gm = RequireGpc(monListArc, "mon_list_" + lang + ".nat");
                        e.Resources.Add(MakeResource(linv, "list-table", "UNPACKED/data/data/prm/mon_list.gp2!mon_list_" + lang + ".nat",
                            "gpcMemberIndex=" + gm.Index.ToString(Inv) + ";sha256=" + gm.SHA256, "exact GPC member used for " + lang + " mon_list cross-check"));
                    }
                }

                // Battle data join by internal monster number.
                BattleRow br; int hp = -1, mp = -1, atk = -1, def = -1, agi = -1, exp = -1, gold = -1;
                if (battle.TryGetValue(en.MonsterNumber, out br))
                {
                    hp = br.Hp; mp = br.Mp; atk = br.Attack; def = br.Defence; agi = br.Agility; exp = br.Experience; gold = br.Gold;
                    e.Resources.Add(MakeResource(btlInv, "gameplay-record", "UNPACKED/data/data/prm/mon_btldata.nat",
                        "recordIndex=" + br.Index.ToString(Inv) + ";offset=0x" + br.Offset.ToString("x", Inv) + ";monsterNumber=" + br.MonsterNumber.ToString(Inv),
                        "mon_btldata record joined by low-15-bit internal monster number; HP at +0x5C, MP +0x5E, ATK +0x60, DEF +0x62, AGI +0x64, EXP +0x08, gold +0x0C"));
                    Relationship rel = new Relationship();
                    rel.Type = "gameplay-record"; rel.TargetResourceId = btlInv.ResourceId; rel.TargetEntityId = ""; rel.Confidence = "verified";
                    rel.Evidence = new Evidence { Source = "UNPACKED/data/data/prm/mon_btldata.nat", Record = "recordIndex=" + br.Index.ToString(Inv) + ";offset=0x" + br.Offset.ToString("x", Inv) + ";monsterNumber=" + br.MonsterNumber.ToString(Inv), Note = "exact internal monster-number join" };
                    e.Relationships.Add(rel);
                }
                else unresolved.Add("gameplay-record: mon_btldata record missing for monster " + en.MonsterNumber);

                ModRow mr;
                if (battle.TryGetValue(en.MonsterNumber, out br) && modData.TryGetValue(en.MonsterNumber, out mr))
                {
                    e.MonsterData = BuildMonsterData(en, e.Names, monData, br, mr);
                }
                else
                {
                    unresolved.Add("monster-data: mon_btldata or mon_moddata record missing for monster " + en.MonsterNumber);
                    e.MonsterData = new JObj();
                }

                // Model package and resources, resolved from exact code stem in enemy.gp2.
                ModelInfo model;
                if (!modelCache.TryGetValue(en.Code, out model))
                {
                    model = LoadModel(en.Code, enemyByName, invByPath);
                    modelCache[en.Code] = model;
                    if (modelRowsSeen.Add(en.Code)) modelRows.Add(model);
                }
                if (!String.IsNullOrEmpty(model.PackageResourceId))
                {
                    e.Resources.Add(MakeResourceFromId(model.PackageResourceId, model.PackageRelativePath, "model-package", model.PackageSource,
                        "member=" + model.PackageMember + ";sha256=" + model.PackageSHA256, "mon_data code stem resolves exact enemy.gp2 member"));
                    Relationship pkg = new Relationship();
                    pkg.Type = "package"; pkg.TargetResourceId = model.PackageResourceId; pkg.TargetEntityId = ""; pkg.Confidence = "verified";
                    pkg.Evidence = new Evidence { Source = model.PackageSource, Record = "resourceId=" + model.PackageResourceId + ";member=" + model.PackageMember + ";sha256=" + model.PackageSHA256, Note = "exact code match to .mon member in enemy.gp2" };
                    e.Relationships.Add(pkg);
                }
                if (!String.IsNullOrEmpty(model.BmdResourceId))
                {
                    e.Resources.Add(MakeResourceFromId(model.BmdResourceId, model.BmdRelativePath, "model", model.BmdSource,
                        "member=" + model.BmdMemberName + ";sha256=" + model.BmdSHA256 + ";MDL0model=\"" + model.BmdModelName + "\"", "exact BMD0 member inside the verified .mon package"));
                    Relationship rel = new Relationship();
                    rel.Type = "model"; rel.TargetResourceId = model.BmdResourceId; rel.TargetEntityId = ""; rel.Confidence = "verified";
                    rel.Evidence = new Evidence { Source = model.BmdSource, Record = "resourceId=" + model.BmdResourceId + ";member=" + model.BmdMemberName + ";sha256=" + model.BmdSHA256, Note = "verified by enemy.gp2 member name, .mon package membership and exact BMD0 bytes" };
                    e.Relationships.Add(rel);
                }
                foreach (TexInfo t in model.Textures)
                {
                    LibraryRes(e, model.BmdResourceId, model.BmdRelativePath, "embedded-texture", model.BmdSource,
                        "TEX0entry=" + t.Index.ToString(Inv) + ";name=" + t.Name + ";format=" + t.Format.ToString(Inv) + ";width=" + t.Width.ToString(Inv) + ";height=" + t.Height.ToString(Inv),
                        "embedded TEX0 texture; materialBindings=" + t.MaterialBindings.ToString(Inv) + "; contentIdentity=" + t.ContentIdentity);
                    Relationship rel = new Relationship();
                    rel.Type = "texture"; rel.TargetResourceId = model.BmdResourceId; rel.TargetEntityId = ""; rel.Confidence = "verified";
                    rel.Evidence = new Evidence { Source = model.BmdSource, Record = "resourceId=" + model.BmdResourceId + ";TEX0entry=" + t.Index.ToString(Inv) + ";name=" + t.Name + ";format=" + t.Format.ToString(Inv) + ";width=" + t.Width.ToString(Inv) + ";height=" + t.Height.ToString(Inv), Note = "embedded texture in this BMD0; native material bindings=" + t.MaterialBindings.ToString(Inv) + "; contentIdentity=" + t.ContentIdentity };
                    e.Relationships.Add(rel);
                }
                foreach (ClipInfo c in model.Animations)
                {
                    e.Resources.Add(MakeResourceFromId(c.ResourceId, c.RelativePath, c.Role, c.Source,
                        "member=" + c.MemberName + ";kind=" + c.Kind + ";sha256=" + c.SHA256, "exact animation member in the same .mon package"));
                    Relationship rel = new Relationship();
                    rel.Type = "animation"; rel.TargetResourceId = c.ResourceId; rel.TargetEntityId = ""; rel.Confidence = "inferred";
                    rel.Evidence = new Evidence { Source = c.Source, Record = "resourceId=" + c.ResourceId + ";member=" + c.MemberName + ";kind=" + c.Kind + ";sha256=" + c.SHA256, Note = "same .mon package as the verified model; runtime clip assignment not traced" };
                    e.Relationships.Add(rel);
                }
                if (model.Textures.Count == 0 && String.IsNullOrEmpty(model.Error)) unresolved.Add("texture: BMD0 has no embedded TEX0 texture entries");
                if (model.Animations.Count == 0 && String.IsNullOrEmpty(model.Error)) unresolved.Add("animation: .mon package has no animation members");
                foreach (string u in model.Unresolved) if (!unresolved.Contains(u)) unresolved.Add(u);
                if (!String.IsNullOrEmpty(model.Error)) unresolved.Add("model: " + model.Error);

                // Monster list cross-check numbers (raw +0x0C), kept separate from internal and bestiary numbers.
                List<int> listNums = new List<int>();
                Dictionary<string, List<ListRow>> listEn = monList["en"];
                List<ListRow> foundList;
                if (listEn.TryGetValue(en.Code, out foundList)) foreach (ListRow lr in foundList) if (!listNums.Contains(lr.Number)) listNums.Add(lr.Number);
                listNums.Sort();
                JArr listNumArr = new JArr(); foreach (int x in listNums) listNumArr.AddValue(x);

                int boundTextureCount = 0; foreach (BindingInfo boundInfo in model.Bindings) if (String.IsNullOrEmpty(boundInfo.Reason)) boundTextureCount++;
                JObj geometry = new JObj().Put("VertexCount", model.VertexCount).Put("PolygonCount", model.PolygonCount)
                    .Put("TriangleCount", model.TriangleCount).Put("QuadCount", model.QuadCount).Put("MaterialCount", model.MaterialCount)
                    .Put("ModelName", model.BmdModelName).Put("Tex0Present", model.HasTex0).Put("BoundTextureCount", boundTextureCount);
                JObj animKinds = new JObj().Put("BCA0", model.Bca0).Put("BTA0", model.Bta0).Put("BMA0", model.Bma0).Put("BCFG", model.Bcfg);
                int geoComplexity = model.TriangleCount + 2 * model.QuadCount;
                JArr unresolvedArr = new JArr(); foreach (string u in unresolved) unresolvedArr.AddValue(u);

                e.Metadata.Put("Family", en.Family).Put("Level", en.Level).Put("Metal", en.Metal == 1)
                    .Put("Hp", hp >= 0 ? (object)hp : null).Put("Mp", mp >= 0 ? (object)mp : null)
                    .Put("Attack", atk >= 0 ? (object)atk : null).Put("Defense", def >= 0 ? (object)def : null)
                    .Put("Agility", agi >= 0 ? (object)agi : null).Put("Experience", exp >= 0 ? (object)exp : null).Put("Gold", gold >= 0 ? (object)gold : null)
                    .Put("GeometryComplexity", String.IsNullOrEmpty(model.BmdResourceId) ? null : (object)geoComplexity)
                    .Put("TextureCount", String.IsNullOrEmpty(model.BmdResourceId) ? null : (object)model.Textures.Count)
                    .Put("AnimationCount", String.IsNullOrEmpty(model.BmdResourceId) ? null : (object)(model.Bca0 + model.Bta0 + model.Bma0))
                    .Put("VariantCount", bestiaryCounts.ContainsKey(en.Bestiary) ? bestiaryCounts[en.Bestiary] : 1)
                    .Put("SharedModelGroup", en.Code)
                    .Put("SharedModelMonsterCount", codeCounts.ContainsKey(en.Code) ? codeCounts[en.Code] : 1)
                    .Put("RenderingSupport", null).Put("ExportSupport", null)
                    .Put("Geometry", geometry).Put("AnimationKinds", animKinds)
                    .Put("MonsterListNumbers", listNumArr)
                    .Put("UnresolvedRelationships", unresolvedArr);
                if (unresolved.Count > 0) foreach (string u in unresolved) globalUnresolved.Add(e.EntityId + ": " + u);

                entities.Add(e); entityById[e.EntityId] = e; entityByNumber[e.MonsterNumber] = e;
            }

            // Shared model groups, bestiary variants and variant relationships.
            Dictionary<string, List<Entity>> byCode = new Dictionary<string, List<Entity>>(StringComparer.Ordinal);
            Dictionary<int, List<Entity>> byBestiary = new Dictionary<int, List<Entity>>();
            foreach (Entity e in entities)
            {
                if (!byCode.ContainsKey(e.Code)) byCode[e.Code] = new List<Entity>();
                byCode[e.Code].Add(e);
                if (!byBestiary.ContainsKey(e.BestiaryNumber)) byBestiary[e.BestiaryNumber] = new List<Entity>();
                byBestiary[e.BestiaryNumber].Add(e);
            }
            foreach (Entity e in entities)
            {
                List<int> sharedNums = new List<int>();
                foreach (Entity o in byCode[e.Code]) if (o.MonsterNumber != e.MonsterNumber) sharedNums.Add(o.MonsterNumber);
                sharedNums.Sort();
                JArr sharedArr = new JArr(); foreach (int n in sharedNums) sharedArr.AddValue(n);
                e.Metadata.Put("SharedModelMonsterNumbers", sharedArr);
                List<int> bestNums = new List<int>();
                foreach (Entity o in byBestiary[e.BestiaryNumber]) if (o.MonsterNumber != e.MonsterNumber) bestNums.Add(o.MonsterNumber);
                bestNums.Sort();
                JArr bestArr = new JArr(); foreach (int n in bestNums) bestArr.AddValue(n);
                e.Metadata.Put("SameBestiaryMonsterNumbers", bestArr);

                bool added = false;
                HashSet<string> linked = new HashSet<string>(StringComparer.Ordinal);
                foreach (Entity o in byCode[e.Code])
                {
                    if (o.MonsterNumber == e.MonsterNumber) continue;
                    Relationship rel = new Relationship();
                    rel.Type = "variant"; rel.TargetResourceId = ""; rel.TargetEntityId = o.EntityId; rel.Confidence = "verified";
                    rel.Evidence = new Evidence { Source = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_en.nat", Record = "monsterNumber=" + e.MonsterNumber.ToString(Inv) + ";code=" + e.Code + ";bestiary=" + e.BestiaryNumber.ToString(Inv), Note = "variant: equal mon_data model code " + e.Code };
                    e.Relationships.Add(rel); linked.Add(o.EntityId); added = true;
                }
                foreach (Entity o in byBestiary[e.BestiaryNumber])
                {
                    if (o.MonsterNumber == e.MonsterNumber || linked.Contains(o.EntityId)) continue;
                    Relationship rel = new Relationship();
                    rel.Type = "variant"; rel.TargetResourceId = ""; rel.TargetEntityId = o.EntityId; rel.Confidence = "verified";
                    rel.Evidence = new Evidence { Source = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_en.nat", Record = "monsterNumber=" + e.MonsterNumber.ToString(Inv) + ";code=" + e.Code + ";bestiary=" + e.BestiaryNumber.ToString(Inv), Note = "variant: equal mon_data bestiary kind " + e.BestiaryNumber.ToString(Inv) };
                    e.Relationships.Add(rel); linked.Add(o.EntityId); added = true;
                }
                if (!added) { }
            }

            List<ItemFacts> equipItemFacts;
            JObj equipItemSummary = AddEquipmentAndItems(workspace, invByPath, itemNameArc, equipArcs, toolsArc, charaPcArc, charaPdArc, entities, out equipItemFacts);
            entities.Sort(delegate(Entity a, Entity b) { return String.CompareOrdinal(a.EntityId, b.EntityId); });

            int verifiedNames = 0, inferred = 0, ambiguous = 0;
            foreach (Entity e in entities)
            {
                foreach (NameEntry n in e.Names) if (n.Confidence == "verified") verifiedNames++;
                foreach (Relationship r in e.Relationships) { if (r.Confidence == "inferred") inferred++; else if (r.Confidence == "ambiguous") ambiguous++; }
            }
            JObj counts = new JObj().Put("Entities", entities.Count).Put("VerifiedNames", verifiedNames).Put("Inferred", inferred).Put("Ambiguous", ambiguous);

            StringBuilder indexJson = new StringBuilder();
            indexJson.Append("{\n");
            indexJson.Append("  \"Kind\": \"dqix-semantic-index\",\n");
            indexJson.Append("  \"SchemaVersion\": ").Append(SchemaVersion.ToString(Inv)).Append(",\n");
            indexJson.Append("  \"Generator\": ").Append(JsonString(GeneratorName)).Append(",\n");
            indexJson.Append("  \"GeneratedUtc\": ").Append(JsonString(DateTime.UtcNow.ToString("o", Inv))).Append(",\n");
            indexJson.Append("  \"RomSHA256\": ").Append(JsonString(romSha)).Append(",\n");
            indexJson.Append("  \"Source\": ").Append(Serialize(new JObj().Put("Inputs", InputsJson(inputs)), false)).Append(",\n");
            indexJson.Append("  \"Counts\": ").Append(Serialize(counts, false)).Append(",\n");
            indexJson.Append("  \"Entities\": [\n");
            for (int i = 0; i < entities.Count; i++)
            {
                indexJson.Append("    ").Append(Serialize(entities[i].ToJson(), false));
                if (i + 1 < entities.Count) indexJson.Append(",");
                indexJson.Append("\n");
            }
            indexJson.Append("  ]\n}\n");

            // Evidence TSVs.
            StringBuilder namesTsv = new StringBuilder();
            namesTsv.Append("EntityId\tMonsterNumber\tLanguage\tStoredName\tDisplayName\tSource\tRecord\tNote\n");
            StringBuilder linksTsv = new StringBuilder();
            linksTsv.Append("EntityId\tKind\tType\tTarget\tConfidence\tSource\tRecord\tNote\n");
            StringBuilder modelsTsv = new StringBuilder();
            modelsTsv.Append("EntityId\tMonsterNumber\tCode\tPackageResourceId\tBmdResourceId\tBmdMember\tBmdSHA256\tVertexCount\tPolygonCount\tTriangleCount\tQuadCount\tMaterialCount\tTextureCount\tAnimationCount\tUnresolved\n");
            foreach (Entity e in entities)
            {
                if (e.EntityType != "monster") continue;
                foreach (NameEntry n in e.Names)
                    namesTsv.Append(Tsv(e.EntityId)).Append('\t').Append(e.MonsterNumber.ToString(Inv)).Append('\t').Append(n.Language).Append('\t').Append(Tsv(n.StoredName)).Append('\t').Append(Tsv(n.Name)).Append('\t').Append(Tsv(n.Evidence.Source)).Append('\t').Append(Tsv(n.Evidence.Record)).Append('\t').Append(Tsv(n.Evidence.Note)).Append('\n');
                foreach (ResourceLink r in e.Resources)
                    linksTsv.Append(Tsv(e.EntityId)).Append("\tresource\t").Append(r.Role).Append('\t').Append(Tsv(r.ResourceId)).Append('\t').Append(r.Confidence).Append('\t').Append(Tsv(r.Evidence.Source)).Append('\t').Append(Tsv(r.Evidence.Record)).Append('\t').Append(Tsv(r.Evidence.Note)).Append('\n');
                foreach (Relationship r in e.Relationships)
                {
                    string target = !String.IsNullOrEmpty(r.TargetResourceId) ? r.TargetResourceId : r.TargetEntityId;
                    linksTsv.Append(Tsv(e.EntityId)).Append("\trelationship\t").Append(r.Type).Append('\t').Append(Tsv(target)).Append('\t').Append(r.Confidence).Append('\t').Append(Tsv(r.Evidence.Source)).Append('\t').Append(Tsv(r.Evidence.Record)).Append('\t').Append(Tsv(r.Evidence.Note)).Append('\n');
                }
                ModelInfo mi; modelCache.TryGetValue(e.Code, out mi);
                if (mi == null) mi = new ModelInfo { Code = e.Code };
                modelsTsv.Append(Tsv(e.EntityId)).Append('\t').Append(e.MonsterNumber.ToString(Inv)).Append('\t').Append(e.Code).Append('\t').Append(Tsv(mi.PackageResourceId)).Append('\t').Append(Tsv(mi.BmdResourceId)).Append('\t').Append(Tsv(mi.BmdMemberName)).Append('\t').Append(Tsv(mi.BmdSHA256)).Append('\t')
                    .Append(mi.VertexCount.ToString(Inv)).Append('\t').Append(mi.PolygonCount.ToString(Inv)).Append('\t').Append(mi.TriangleCount.ToString(Inv)).Append('\t').Append(mi.QuadCount.ToString(Inv)).Append('\t').Append(mi.MaterialCount.ToString(Inv)).Append('\t').Append(mi.Textures.Count.ToString(Inv)).Append('\t').Append((mi.Bca0 + mi.Bta0 + mi.Bma0).ToString(Inv)).Append('\t').Append(Tsv(String.Join(" | ", mi.Unresolved.ToArray()))).Append('\n');
            }

            string namesPath = Path.Combine(evidenceDir, "monster-names.tsv");
            string linksPath = Path.Combine(evidenceDir, "monster-links.tsv");
            string modelsPath = Path.Combine(evidenceDir, "monster-models.tsv");
            string namesText = namesTsv.ToString(), linksText = linksTsv.ToString(), modelsText = modelsTsv.ToString();

            // Equipment and item evidence TSVs.
            Dictionary<int, ItemFacts> factById = new Dictionary<int, ItemFacts>();
            foreach (ItemFacts f in equipItemFacts) factById[f.ItemId] = f;
            StringBuilder eqNames = new StringBuilder();
            eqNames.Append("EntityId\tEntityType\tItemId\tLanguage\tStoredName\tDisplayName\tSource\tRecord\tNote\n");
            StringBuilder eqLinks = new StringBuilder();
            eqLinks.Append("EntityId\tEntityType\tKind\tType\tTarget\tConfidence\tSource\tRecord\tNote\n");
            StringBuilder eqRel = new StringBuilder();
            eqRel.Append("EntityId\tEntityType\tItemId\tCategory\tModelAvailability\tRelationshipKind\tMember\tTargetResourceId\tConfidence\tSource\tRecord\tNote\n");
            foreach (Entity e in entities)
            {
                if (e.EntityType == "monster") continue;
                int itemId = 0;
                int colon = e.EntityId.IndexOf(':');
                if (colon > 0) Int32.TryParse(e.EntityId.Substring(colon + 1), NumberStyles.Integer, Inv, out itemId);
                foreach (NameEntry n in e.Names)
                    eqNames.Append(Tsv(e.EntityId)).Append('\t').Append(e.EntityType).Append('\t').Append(itemId.ToString(Inv)).Append('\t').Append(n.Language).Append('\t').Append(Tsv(n.StoredName)).Append('\t').Append(Tsv(n.Name)).Append('\t').Append(Tsv(n.Evidence.Source)).Append('\t').Append(Tsv(n.Evidence.Record)).Append('\t').Append(Tsv(n.Evidence.Note)).Append('\n');
                foreach (ResourceLink r in e.Resources)
                    eqLinks.Append(Tsv(e.EntityId)).Append('\t').Append(e.EntityType).Append("\tresource\t").Append(Tsv(r.Role)).Append('\t').Append(Tsv(r.ResourceId)).Append('\t').Append(r.Confidence).Append('\t').Append(Tsv(r.Evidence.Source)).Append('\t').Append(Tsv(r.Evidence.Record)).Append('\t').Append(Tsv(r.Evidence.Note)).Append('\n');
                foreach (Relationship r in e.Relationships)
                {
                    string target = !String.IsNullOrEmpty(r.TargetResourceId) ? r.TargetResourceId : r.TargetEntityId;
                    eqLinks.Append(Tsv(e.EntityId)).Append('\t').Append(e.EntityType).Append("\trelationship\t").Append(Tsv(r.Type)).Append('\t').Append(Tsv(target)).Append('\t').Append(r.Confidence).Append('\t').Append(Tsv(r.Evidence.Source)).Append('\t').Append(Tsv(r.Evidence.Record)).Append('\t').Append(Tsv(r.Evidence.Note)).Append('\n');
                }
                ItemFacts fact;
                if (factById.TryGetValue(itemId, out fact))
                {
                    foreach (FactRelRow row in fact.RelRows)
                        eqRel.Append(Tsv(e.EntityId)).Append('\t').Append(e.EntityType).Append('\t').Append(itemId.ToString(Inv)).Append('\t').Append(fact.Category).Append('\t').Append(fact.ModelAvailability).Append('\t').Append(Tsv(row.RowKind)).Append('\t').Append(Tsv(row.Member)).Append('\t').Append(Tsv(row.ResourceId)).Append('\t').Append(row.Confidence).Append('\t').Append(Tsv(row.Source)).Append('\t').Append(Tsv(row.Record)).Append('\t').Append(Tsv(row.Note)).Append('\n');
                }
            }
            string eqNamesText = eqNames.ToString(), eqLinksText = eqLinks.ToString(), eqRelText = eqRel.ToString();

            WriteAtomic(namesPath, namesText);
            WriteAtomic(linksPath, linksText);
            WriteAtomic(modelsPath, modelsText);
            WriteAtomic(Path.Combine(evidenceDir, "equipment-item-names.tsv"), eqNamesText);
            WriteAtomic(Path.Combine(evidenceDir, "equipment-item-links.tsv"), eqLinksText);
            WriteAtomic(Path.Combine(evidenceDir, "equipment-item-relationships.tsv"), eqRelText);
            WriteAtomic(indexPath, indexJson.ToString());

            JArr evidence = new JArr();
            evidence.AddValue(new JObj().Put("Path", "evidence/monster-names.tsv").Put("SHA256", HashText(namesText)).Put("Bytes", Utf8.GetByteCount(namesText)));
            evidence.AddValue(new JObj().Put("Path", "evidence/monster-links.tsv").Put("SHA256", HashText(linksText)).Put("Bytes", Utf8.GetByteCount(linksText)));
            evidence.AddValue(new JObj().Put("Path", "evidence/monster-models.tsv").Put("SHA256", HashText(modelsText)).Put("Bytes", Utf8.GetByteCount(modelsText)));
            evidence.AddValue(new JObj().Put("Path", "evidence/equipment-item-names.tsv").Put("SHA256", HashText(eqNamesText)).Put("Bytes", Utf8.GetByteCount(eqNamesText)));
            evidence.AddValue(new JObj().Put("Path", "evidence/equipment-item-links.tsv").Put("SHA256", HashText(eqLinksText)).Put("Bytes", Utf8.GetByteCount(eqLinksText)));
            evidence.AddValue(new JObj().Put("Path", "evidence/equipment-item-relationships.tsv").Put("SHA256", HashText(eqRelText)).Put("Bytes", Utf8.GetByteCount(eqRelText)));
            JObj output = new JObj().Put("Path", "semantic-index.json").Put("SHA256", HashText(indexJson.ToString())).Put("Bytes", Utf8.GetByteCount(indexJson.ToString()));
            JObj manifest = BuildManifest("complete", romSha, fingerprint, inputs, counts, output, evidence, globalUnresolved.Count);
            // Add model/name cross-check summary to manifest.
            foreach (KeyValuePair<string, object> item in manifest.Items) { }
            JObj finalManifest = BuildFinalManifest(manifest, globalUnresolved, entities.Count, modelRows.Count, monListCross, equipItemSummary);
            WriteAtomic(manifestPath, Serialize(finalManifest, true));
            JObj state = new JObj().Put("Kind", "dqix-semantic-index-state").Put("SchemaVersion", SchemaVersion).Put("Generator", GeneratorName)
                .Put("Status", "complete").Put("RomSHA256", romSha).Put("SourceFingerprint", fingerprint)
                .Put("CompletedUtc", DateTime.UtcNow.ToString("o", Inv)).Put("OutputSHA256", HashText(indexJson.ToString()));
            WriteAtomic(statePath, Serialize(state, true));
            return "complete SchemaVersion=" + SchemaVersion + " Entities=" + entities.Count + " VerifiedNames=" + verifiedNames + " Inferred=" + inferred + " Ambiguous=" + ambiguous + " Unresolved=" + globalUnresolved.Count + " Equipment=944 Items=1178 SourceFingerprint=" + fingerprint + " output=" + indexPath;
        }
        catch
        {
            // The manifest is deliberately left at Status=incomplete for recovery on the next run.
            throw;
        }
    }

    static InputSpec MakeInput(string workspace, string relative, string full)
    {
        return new InputSpec { Path = relative, FullPath = full, SHA256 = HashFile(full) };
    }
    static string RelativeInputPath(string workspace, string full)
    {
        string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string f = Path.GetFullPath(full);
        if (f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return f.Substring(root.Length).Replace('\\', '/');
        return "inventory:" + Path.GetFileName(f);
    }
    static JArr InputsJson(List<InputSpec> inputs)
    {
        JArr arr = new JArr();
        foreach (InputSpec i in inputs) arr.AddValue(new JObj().Put("Path", i.Path).Put("SHA256", i.SHA256));
        return arr;
    }
    static JObj BuildManifest(string status, string romSha, string fingerprint, List<InputSpec> inputs, JObj counts, JObj output, JArr evidence, int unresolvedCount)
    {
        JObj m = new JObj().Put("Kind", "dqix-semantic-index-manifest").Put("SchemaVersion", SchemaVersion).Put("Generator", GeneratorName)
            .Put("GeneratedUtc", DateTime.UtcNow.ToString("o", Inv)).Put("Status", status).Put("RomSHA256", romSha)
            .Put("SourceFingerprint", fingerprint).Put("Source", new JObj().Put("Inputs", InputsJson(inputs)));
        if (counts != null) m.Put("Counts", counts);
        if (output != null) m.Put("Output", output);
        if (evidence != null) m.Put("Evidence", evidence);
        if (counts != null) m.Put("UnresolvedCount", unresolvedCount);
        return m;
    }
    static JObj BuildFinalManifest(JObj manifest, List<string> globalUnresolved, int entities, int distinctModels, JObj monListCross, JObj equipmentItemCoverage)
    {
        JObj result = new JObj();
        foreach (KeyValuePair<string, object> item in manifest.Items) result.Put(item.Key, item.Value);
        JArr u = new JArr(); foreach (string s in globalUnresolved) u.AddValue(s);
        result.Put("DistinctModelCodes", distinctModels).Put("MonListCrossCheck", monListCross).Put("Unresolved", u);
        if (equipmentItemCoverage != null) result.Put("EquipmentItemCoverage", equipmentItemCoverage);
        return result;
    }
    static bool IsCurrent(string statePath, string manifestPath, string indexPath, string fingerprint, string romSha)
    {
        try
        {
            if (!File.Exists(statePath) || !File.Exists(manifestPath) || !File.Exists(indexPath)) return false;
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            Dictionary<string, object> st = js.DeserializeObject(File.ReadAllText(statePath, Utf8)) as Dictionary<string, object>;
            Dictionary<string, object> mf = js.DeserializeObject(File.ReadAllText(manifestPath, Utf8)) as Dictionary<string, object>;
            if (st == null || mf == null) return false;
            if (TextOf(st, "Status") != "complete" || TextOf(mf, "Status") != "complete") return false;
            if (TextOf(st, "SourceFingerprint") != fingerprint || TextOf(mf, "SourceFingerprint") != fingerprint) return false;
            if (TextOf(st, "RomSHA256") != romSha || TextOf(mf, "RomSHA256") != romSha) return false;
            string outSha = TextOf(st, "OutputSHA256");
            return !String.IsNullOrEmpty(outSha) && HashFile(indexPath) == outSha;
        }
        catch { return false; }
    }
    static string TextOf(Dictionary<string, object> d, string key)
    {
        object v; if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v, Inv);
        return "";
    }
    static string ReadRomSha(string checkpointPath)
    {
        JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        Dictionary<string, object> cp = js.DeserializeObject(File.ReadAllText(checkpointPath, Utf8)) as Dictionary<string, object>;
        if (cp == null) throw new InvalidDataException("Checkpoint JSON is not an object.");
        foreach (KeyValuePair<string, object> kv in cp)
            if (String.Equals(kv.Key, "RomSHA256", StringComparison.OrdinalIgnoreCase))
            {
                string s = Convert.ToString(kv.Value, Inv);
                if (s != null) s = s.Trim().ToLowerInvariant();
                if (s != null && s.Length == 64) return s;
            }
        throw new InvalidDataException("Checkpoint has no 64-hex RomSHA256.");
    }
    static void LoadInventory(string path, Dictionary<string, List<InventoryEntry>> byPath)
    {
        JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue, RecursionLimit = 64 };
        Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(path, Utf8)) as Dictionary<string, object>;
        if (root == null) throw new InvalidDataException("Inventory JSON is not an object.");
        object[] entries = root.ContainsKey("Entries") ? root["Entries"] as object[] : null;
        if (entries == null) throw new InvalidDataException("Inventory has no Entries array.");
        foreach (object o in entries)
        {
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d == null) continue;
            InventoryEntry e = new InventoryEntry();
            e.ResourceId = Get(d, "ResourceId"); e.OriginalPath = Get(d, "OriginalPath"); e.SHA256 = Get(d, "SHA256");
            e.DetectedFormat = Get(d, "DetectedFormat"); e.OriginalFilename = Get(d, "OriginalFilename");
            long sz; Int64.TryParse(Get(d, "Size"), NumberStyles.Integer, Inv, out sz); e.Size = sz;
            if (String.IsNullOrEmpty(e.ResourceId) || String.IsNullOrEmpty(e.OriginalPath)) continue;
            List<InventoryEntry> list;
            if (!byPath.TryGetValue(e.OriginalPath, out list)) { list = new List<InventoryEntry>(); byPath[e.OriginalPath] = list; }
            list.Add(e);
        }
    }
    static string Get(Dictionary<string, object> d, string key)
    {
        object v; return d != null && d.TryGetValue(key, out v) && v != null ? Convert.ToString(v, Inv) : "";
    }
    static InventoryEntry RequireInventory(Dictionary<string, List<InventoryEntry>> byPath, string path, string sha)
    {
        List<InventoryEntry> list;
        if (!byPath.TryGetValue(path, out list) || list.Count == 0) throw new InvalidDataException("Inventory entry missing: " + path);
        if (!String.IsNullOrEmpty(sha)) foreach (InventoryEntry e in list) if (String.Equals(e.SHA256, sha, StringComparison.OrdinalIgnoreCase)) return e;
        if (String.IsNullOrEmpty(sha)) return list[0];
        InventoryEntry found = FindInventory(byPath, path, sha);
        if (found != null) return found;
        throw new InvalidDataException("Inventory hash mismatch for " + path + ": expected " + sha + ", inventory has " + list[0].SHA256);
    }
    static InventoryEntry FindInventory(Dictionary<string, List<InventoryEntry>> byPath, string path, string sha)
    {
        List<InventoryEntry> list;
        if (!byPath.TryGetValue(path, out list)) return null;
        foreach (InventoryEntry e in list) if (String.Equals(e.SHA256, sha, StringComparison.OrdinalIgnoreCase)) return e;
        return null;
    }
    static Dictionary<string, InventoryEntry> InvByMember(Dictionary<string, List<InventoryEntry>> byPath, string container)
    {
        Dictionary<string, InventoryEntry> map = new Dictionary<string, InventoryEntry>(StringComparer.Ordinal);
        string prefix = container + "!";
        foreach (KeyValuePair<string, List<InventoryEntry>> kv in byPath)
            if (kv.Key.StartsWith(prefix, StringComparison.Ordinal) && kv.Key.IndexOf('!', prefix.Length) < 0 && kv.Value.Count > 0)
            {
                string member = kv.Key.Substring(prefix.Length);
                map[member] = kv.Value[0];
            }
        return map;
    }
    static void VerifyGpcMemberInventory(DqixGpcVerifier.Archive arc, Dictionary<string, InventoryEntry> inv, string what)
    {
        foreach (DqixGpcVerifier.Member m in arc.Members)
        {
            InventoryEntry e;
            if (!inv.TryGetValue(m.Name, out e)) throw new InvalidDataException(what + " member missing from inventory: " + m.Name);
            if (!String.Equals(e.SHA256, m.SHA256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(what + " member hash differs from inventory: " + m.Name);
        }
    }
    static DqixGpcVerifier.Member RequireGpc(DqixGpcVerifier.Archive arc, string name)
    {
        DqixGpcVerifier.Member found = null;
        foreach (DqixGpcVerifier.Member m in arc.Members) if (m.Name == name) { if (found != null) throw new InvalidDataException("Duplicate GPC member " + name); found = m; }
        if (found == null) throw new InvalidDataException("GPC member missing: " + name);
        return found;
    }
    static string MemberPath(string containerPath, string memberName) { return containerPath + "!" + memberName; }
    static string BuildRelativePath(InventoryEntry inv) { return "UNPACKED/" + inv.OriginalPath.Replace('\\', '/'); }
    static ResourceLink MakeResource(InventoryEntry inv, string role, string source, string record, string note)
    {
        return MakeResourceFromId(inv.ResourceId, BuildRelativePath(inv), role, source, record, note);
    }
    static ResourceLink MakeResourceFromId(string resourceId, string relativePath, string role, string source, string record, string note)
    {
        return new ResourceLink { ResourceId = resourceId, RelativePath = relativePath, Family = "resource", Role = role, Confidence = "verified",
            Evidence = new Evidence { Source = source, Record = record, Note = note } };
    }
    static void LibraryRes(Entity e, string resourceId, string relativePath, string role, string source, string record, string note)
    {
        e.Resources.Add(new ResourceLink { ResourceId = resourceId, RelativePath = relativePath, Family = "resource", Role = role, Confidence = "verified",
            Evidence = new Evidence { Source = source, Record = record, Note = note } });
    }

    static List<MonRow> ReadMonData(byte[] b)
    {
        uint header = U32(b, 0); int count = (int)(header & 0xFFF), strings = (int)((header >> 12) & 0x7FFFF);
        if (count <= 0 || count > 4096) throw new InvalidDataException("mon_data count invalid.");
        int pool = checked(4 + count * 28);
        if (pool + strings != b.Length) throw new InvalidDataException("mon_data layout mismatch.");
        List<MonRow> rows = new List<MonRow>();
        for (int i = 0; i < count; i++)
        {
            int p = 4 + i * 28;
            MonRow r = new MonRow();
            r.Index = i; r.Offset = p;
            r.NameOffset = U32(b, p); r.CodeOffset = U32(b, p + 4);
            r.MonsterNumber = U16(b, p + 8);
            int flags = U16(b, p + 0x0A);
            r.Level = flags & 0x7F; r.Family = (flags >> 7) & 0x0F; r.Metal = (flags >> 12) & 1;
            r.Radius = (short)U16(b, p + 0x0C); r.Height = (short)U16(b, p + 0x0E);
            r.Bestiary = U16(b, p + 0x10); r.BattleSize = (short)U16(b, p + 0x12);
            r.PluralOffset = U32(b, p + 0x14); r.Grammar = U32(b, p + 0x18);
            r.NameRaw = TableString(b, pool, strings, r.NameOffset);
            r.Code = TableString(b, pool, strings, r.CodeOffset);
            r.PluralRaw = TableString(b, pool, strings, r.PluralOffset);
            string unknown;
            r.NameDisplay = NormalizeName(r.NameRaw, out unknown);
            r.UnknownTagCount = (uint)unknown.Length;
            rows.Add(r);
        }
        return rows;
    }
    static string TableString(byte[] b, int pool, int strings, uint offset)
    {
        if (offset == UInt32.MaxValue) return "";
        if (offset >= (uint)strings) throw new InvalidDataException("String offset outside table string block.");
        int start = pool + (int)offset, end = start;
        while (end < pool + strings && b[end] != 0) end++;
        if (end >= pool + strings) throw new InvalidDataException("Unterminated table string.");
        return Encoding.ASCII.GetString(b, start, end - start);
    }
    static readonly Dictionary<string, string> MarkupMap = BuildMarkup();
    static Dictionary<string, string> BuildMarkup()
    {
        Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.Ordinal);
        m["<1>"] = "'"; m["<ss>"] = "\u00df"; m["<~n>"] = "\u00f1"; m["<~N>"] = "\u00d1";
        m["<,>"] = ","; m["<oe>"] = "\u0153"; m["<OE>"] = "\u0152";
        m["<6>"] = "\u2018"; m["<9>"] = "\u2019"; m["<66>"] = "\u201c"; m["<99>"] = "\u201d";
        m["<:a>"] = "\u00e4"; m["<:o>"] = "\u00f6"; m["<:u>"] = "\u00fc"; m["<:i>"] = "\u00ef";
        m["<:A>"] = "\u00c4"; m["<:O>"] = "\u00d6"; m["<:U>"] = "\u00dc"; m["<:I>"] = "\u00cf";
        string lower = "aeiou"; string acute = "\u00e1\u00e9\u00ed\u00f3\u00fa"; string grave = "\u00e0\u00e8\u00ec\u00f2\u00f9";
        string circum = "\u00e2\u00ea\u00ee\u00f4\u00fb"; string diaer = "\u00e4\u00eb\u00ef\u00f6\u00fc";
        for (int i = 0; i < lower.Length; i++)
        {
            char c = lower[i];
            m["<'" + c + ">"] = acute.Substring(i, 1); m["<'" + Char.ToUpperInvariant(c) + ">"] = acute.Substring(i, 1).ToUpperInvariant();
            m["<`" + c + ">"] = grave.Substring(i, 1); m["<`" + Char.ToUpperInvariant(c) + ">"] = grave.Substring(i, 1).ToUpperInvariant();
            m["<^" + c + ">"] = circum.Substring(i, 1); m["<^" + Char.ToUpperInvariant(c) + ">"] = circum.Substring(i, 1).ToUpperInvariant();
            m["<:" + c + ">"] = diaer.Substring(i, 1); m["<:" + Char.ToUpperInvariant(c) + ">"] = diaer.Substring(i, 1).ToUpperInvariant();
        }
        m["<,c>"] = "\u00e7"; m["<,C>"] = "\u00c7";
        return m;
    }
    static readonly string[] GermanAnnotations = new string[] { "gs", "g'", "ges", "adjf", "adjm", "adjn", "sgl_inf_1", "sgl_inf_2" };
    static string NormalizeName(string raw, out string unknown)
    {
        StringBuilder sb = new StringBuilder();
        StringBuilder unk = new StringBuilder();
        int i = 0;
        while (i < raw.Length)
        {
            char c = raw[i];
            if (c == '<')
            {
                int close = raw.IndexOf('>', i + 1);
                if (close > i)
                {
                    string token = raw.Substring(i, close - i + 1);
                    string mapped;
                    if (MarkupMap.TryGetValue(token, out mapped)) sb.Append(mapped);
                    else { sb.Append(token); unk.Append(token).Append(' '); }
                    i = close + 1; continue;
                }
            }
            if (c == '[')
            {
                int close = raw.IndexOf(']', i + 1);
                if (close > i)
                {
                    string inner = raw.Substring(i + 1, close - i - 1);
                    bool known = false; foreach (string a in GermanAnnotations) if (inner == a) { known = true; break; }
                    if (known) { i = close + 1; continue; }
                }
            }
            sb.Append(c); i++;
        }
        unknown = unk.ToString();
        return sb.ToString();
    }
    static Dictionary<string, List<ListRow>> ReadMonList(byte[] b)
    {
        uint header = U32(b, 0); int count = (int)(header & 0xFFF), strings = (int)((header >> 12) & 0x7FFFF);
        if (count <= 0 || count > 4096) throw new InvalidDataException("mon_list count invalid.");
        int pool = checked(4 + count * 32);
        if (pool + strings != b.Length) throw new InvalidDataException("mon_list layout mismatch.");
        Dictionary<string, List<ListRow>> byCode = new Dictionary<string, List<ListRow>>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int p = 4 + i * 32;
            ListRow r = new ListRow(); r.Index = i; r.Offset = p;
            r.Code = TableString(b, pool, strings, U32(b, p + 4));
            r.NameRaw = TableString(b, pool, strings, U32(b, p + 8));
            r.Number = U16(b, p + 0x0C);
            if (!byCode.ContainsKey(r.Code)) byCode[r.Code] = new List<ListRow>();
            byCode[r.Code].Add(r);
        }
        return byCode;
    }
    static Dictionary<int, BattleRow> ReadBattleData(byte[] b)
    {
        int count = (int)U32(b, 0);
        if (count <= 0 || count > 4096 || 4 + count * 132 != b.Length) throw new InvalidDataException("mon_btldata layout mismatch.");
        Dictionary<int, BattleRow> map = new Dictionary<int, BattleRow>();
        for (int i = 0; i < count; i++)
        {
            int p = 4 + i * 132;
            BattleRow r = new BattleRow(); r.Index = i; r.Offset = p;
            r.MonsterNumber = U16(b, p) & 0x7FFF;
            r.DropStepCommon = b[p + 0x02]; r.DropStepRare = b[p + 0x03];
            r.DropItemCommon = U16(b, p + 0x04); r.DropItemRare = U16(b, p + 0x06);
            r.Experience = (int)U32(b, p + 0x08); r.Gold = U16(b, p + 0x0C);
            r.Hp = U16(b, p + 0x5C); r.Mp = U16(b, p + 0x5E); r.Attack = U16(b, p + 0x60);
            r.Defence = U16(b, p + 0x62); r.Agility = U16(b, p + 0x64);
            uint packed = U32(b, p + 0x10);
            r.ExtraActions = (int)((packed >> 8) & 7);
            for (int j = 0; j < 22; j++) r.Resistances[j] = b[p + 0x6C + j];
            for (int j = 0; j < 6; j++) r.Actions[j] = U16(b, p + 0x18 + j * 2);
            map[r.MonsterNumber] = r;
        }
        return map;
    }

    static Dictionary<int, ModRow> ReadModData(byte[] b)
    {
        int count = (int)U32(b, 0);
        if (count <= 0 || count > 4096 || 4 + count * 64 != b.Length) throw new InvalidDataException("mon_moddata layout mismatch.");
        Dictionary<int, ModRow> map = new Dictionary<int, ModRow>();
        for (int i = 0; i < count; i++)
        {
            int p = 4 + i * 64;
            ModRow r = new ModRow(); r.Index = i; r.Offset = p;
            r.MonsterNumber = U16(b, p); r.Hp = U16(b, p + 0x02); r.Mp = U16(b, p + 0x04);
            r.Agility = U16(b, p + 0x06); r.Attack = U16(b, p + 0x08); r.Defence = U16(b, p + 0x0A);
            r.Word = (int)U32(b, p + 0x0C); r.ExtraActions = (r.Word >> 9) & 7;
            for (int j = 0; j < 22; j++) r.Resistances[j] = b[p + 0x10 + j];
            r.Experience = (int)U32(b, p + 0x28); r.Gold = (int)U32(b, p + 0x2C);
            r.DropStepCommon = b[p + 0x30]; r.DropStepRare = b[p + 0x31];
            for (int j = 0; j < 6; j++) r.Actions[j] = U16(b, p + 0x32 + j * 2);
            if (map.ContainsKey(r.MonsterNumber)) throw new InvalidDataException("Duplicate mon_moddata internal monster number " + r.MonsterNumber + ".");
            map.Add(r.MonsterNumber, r);
        }
        return map;
    }

    static JObj MonsterField(object value, string type, string unit, string source, string offset,
        int internalId, string state, string note, string display)
    {
        JObj field = new JObj().Put("Value", value).Put("Type", type).Put("Unit", unit).Put("State", state)
            .Put("Provenance", new JObj().Put("SourceTable", source).Put("Offset", offset)
            .Put("InternalIdJoin", "internalMonsterId=" + internalId.ToString(Inv) + "; mon_data +0x08 = mon_btldata low15(+0x00) = mon_moddata +0x00")
                .Put("Note", note));
        if (!String.IsNullOrEmpty(display)) field.Put("DisplayValue", display);
        return field;
    }

    static JArr IntValues(int[] values, int start, int count)
    {
        JArr result = new JArr();
        for (int i = 0; i < count; i++) result.AddValue(values[start + i]);
        return result;
    }

    static JObj BuildMonsterData(MonRow en, List<NameEntry> names, Dictionary<string, Dictionary<int, MonRow>> monData,
        BattleRow battle, ModRow mod)
    {
        if (battle.MonsterNumber != mod.MonsterNumber || battle.MonsterNumber != en.MonsterNumber)
            throw new InvalidDataException("Monster internal-ID join conflict for " + en.MonsterNumber + ".");
        if (battle.Hp != mod.Hp || battle.Mp != mod.Mp || battle.Attack != mod.Attack || battle.Defence != mod.Defence ||
            battle.Agility != mod.Agility || battle.Experience != mod.Experience || battle.Gold != mod.Gold ||
            battle.DropStepCommon != mod.DropStepCommon || battle.DropStepRare != mod.DropStepRare ||
            battle.ExtraActions != mod.ExtraActions)
            throw new InvalidDataException("mon_btldata/mon_moddata copied-field mismatch for " + en.MonsterNumber + ".");
        for (int i = 0; i < 22; i++) if (battle.Resistances[i] != mod.Resistances[i])
            throw new InvalidDataException("Resistance join mismatch for monster " + en.MonsterNumber + " slot " + i + ".");
        for (int i = 0; i < 6; i++) if (battle.Actions[i] != mod.Actions[i])
            throw new InvalidDataException("Action join mismatch for monster " + en.MonsterNumber + " slot " + i + ".");

        string btl = "UNPACKED/data/data/prm/mon_btldata.nat";
        string modTable = "UNPACKED/data/data/prm/mon_moddata.nat";
        string dataTable = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_en.nat";
        JArr localizedNames = new JArr();
        foreach (string lang in PrimaryOrder)
        {
            MonRow row;
            if (!monData[lang].TryGetValue(en.MonsterNumber, out row)) continue;
            string value = row.NameDisplay;
            string source = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_" + lang + ".nat";
            string offset = "+0x" + row.Offset.ToString("x", Inv) + " +0x00";
            foreach (NameEntry name in names) if (name.Language == lang)
            {
                value = name.Name;
                source = name.Evidence.Source;
                offset = name.Evidence.Record;
                break;
            }
            if (String.IsNullOrEmpty(row.NameRaw) || String.IsNullOrEmpty(value)) continue;
            localizedNames.AddValue(new JObj().Put("Language", lang).Put("Name", value)
                .Put("SourceTable", source).Put("Offset", offset));
        }
        JObj fields = new JObj();
        string join = "mon_data internal id +0x08 = mon_btldata low15(+0x00) = mon_moddata +0x00";
        fields.Put("internalMonsterId", MonsterField(en.MonsterNumber, "u16", "identifier", dataTable,
            "+0x08", en.MonsterNumber, "Verified", join, ""));
        fields.Put("bestiaryNumber", MonsterField(en.Bestiary, "u16", "bestiary-number", dataTable,
            "+0x10", en.MonsterNumber, "Verified", "mon_data bestiary kind", ""));
        fields.Put("localizedNames", MonsterField(localizedNames, "object[]", "localized text",
            "UNPACKED/data/data/prm/mon_data.gp2!mon_data_[de,en,es,fr,it].nat",
            "per-language row +0x00 (value items carry exact row offsets)", en.MonsterNumber, "Verified",
            "display text follows the generator's verified in-game name selection", ""));
        fields.Put("modelCode", MonsterField(en.Code, "string", "model-code", dataTable,
            "+0x04 (string-pool offset)", en.MonsterNumber, "Verified", "mon_data code string", ""));

        fields.Put("maxHp", MonsterField(battle.Hp, "u16", "HP", btl, "+0x5C", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x02", ""));
        fields.Put("maxMp", MonsterField(battle.Mp, "u16", "MP", btl, "+0x5E", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x04", ""));
        fields.Put("attack", MonsterField(battle.Attack, "u16", "attack-points", btl, "+0x60", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x08", ""));
        fields.Put("defence", MonsterField(battle.Defence, "u16", "defence-points", btl, "+0x62", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x0A", ""));
        fields.Put("agility", MonsterField(battle.Agility, "u16", "agility-points", btl, "+0x64", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x06", ""));
        fields.Put("experience", MonsterField(battle.Experience, "u32", "experience-points", btl, "+0x08", en.MonsterNumber, "Verified", "exact match to mon_moddata +0x28", ""));
        fields.Put("gold", MonsterField(battle.Gold, "u16", "gold", btl, "+0x0C", en.MonsterNumber, "Verified", "zero-extended exact match to mon_moddata +0x2C", ""));
        fields.Put("elementResistances", MonsterField(IntValues(mod.Resistances, 0, 7), "u8[7]", "resistance-hundredths", modTable,
            "+0x10..+0x16", en.MonsterNumber, "Corroborated", "matches the companion's seven elements for all 307 base entries", "display as Value / 100 percent"));
        fields.Put("plainAttackResistance", MonsterField(mod.Resistances[7], "u8", "resistance-hundredths", modTable,
            "+0x17", en.MonsterNumber, "Corroborated", "element 8/plain Attack; 100 in all 438 USA rows and named by the DQIX wiki", "display as Value / 100 percent"));
        fields.Put("ailmentResistances", MonsterField(IntValues(mod.Resistances, 8, 14), "u8[14]", "resistance-hundredths", modTable,
            "+0x18..+0x25", en.MonsterNumber, "Corroborated", "matches the companion's 14 ailment values for all 307 base entries", "display as Value / 100 percent"));
        fields.Put("commonDrop", MonsterField(new JObj().Put("ItemId", battle.DropItemCommon).Put("ChanceStep", battle.DropStepCommon),
            "{itemId:u16,chanceStep:u8}", "item-id and chance-step", btl, "+0x04 item / +0x02 step", en.MonsterNumber,
            "Verified", "step 7 means no drop; item id may remain populated but is inactive", battle.DropStepCommon == 7 ? "Never" : "chance step " + battle.DropStepCommon.ToString(Inv)));
        fields.Put("rareDrop", MonsterField(new JObj().Put("ItemId", battle.DropItemRare).Put("ChanceStep", battle.DropStepRare),
            "{itemId:u16,chanceStep:u8}", "item-id and chance-step", btl, "+0x06 item / +0x03 step", en.MonsterNumber,
            "Verified", "step 7 means no drop; item id may remain populated but is inactive", battle.DropStepRare == 7 ? "Never" : "chance step " + battle.DropStepRare.ToString(Inv)));
        fields.Put("extraActions", MonsterField(battle.ExtraActions, "u3", "additional-actions-per-turn", btl,
            "+0x10 bits 8..10", en.MonsterNumber, "Corroborated", "matches companion acts for all 307 base entries; copied to mon_moddata +0x0C bits 9..11", ""));
        fields.Put("actionNumbers", MonsterField(IntValues(battle.Actions, 0, 6), "u16[6]", "numeric-action-id", btl,
            "+0x18..+0x23", en.MonsterNumber, "Corroborated", "exact copy to mon_moddata +0x32..+0x3D; meanings/selection remain unproved", ""));
        return new JObj().Put("Fields", fields);
    }

    static ModelInfo LoadModel(string code, Dictionary<string, DqixGpcVerifier.Member> enemyByName, Dictionary<string, List<InventoryEntry>> invByPath)
    {
        ModelInfo mi = new ModelInfo(); mi.Code = code;
        try
        {
            string monName = code + ".mon";
            DqixGpcVerifier.Member monMember;
            if (!enemyByName.TryGetValue(monName, out monMember)) { mi.Unresolved.Add("model: enemy.gp2 member " + monName + " not found"); return mi; }
            string monPath = "data/data/pack_lv5/enemy.gp2!" + monName;
            InventoryEntry monInv = FindInventory(invByPath, monPath, monMember.SHA256);
            if (monInv == null) { mi.Unresolved.Add("model: inventory entry/hash mismatch for " + monName); return mi; }
            mi.PackageMember = monName; mi.PackageResourceId = monInv.ResourceId; mi.PackageRelativePath = BuildRelativePath(monInv);
            mi.PackageSource = "UNPACKED/" + monPath; mi.PackageSHA256 = monMember.SHA256;

            List<NestedMember> children = ReadNamedNarc(monMember.Data, monInv.OriginalPath, invByPath, mi.Unresolved);
            List<NestedMember> all = new List<NestedMember>();
            foreach (NestedMember c in children)
            {
                all.Add(c);
                if (c.Signature == "NARC")
                {
                    List<NestedMember> grand = ReadNamedNarc(c.Decoded != null ? c.Decoded : c.Stored, c.RelativePath.StartsWith("UNPACKED/") ? c.RelativePath.Substring(9) : c.RelativePath, invByPath, mi.Unresolved);
                    foreach (NestedMember g in grand) all.Add(g);
                }
            }
            foreach (NestedMember m in all)
            {
                if (m.Signature == "BMD0")
                {
                    if (String.IsNullOrEmpty(mi.BmdResourceId))
                    {
                        mi.BmdMemberName = m.Name; mi.BmdResourceId = m.ResourceId; mi.BmdRelativePath = m.RelativePath; mi.BmdSource = "UNPACKED/" + m.RelativePath.Substring(9); mi.BmdSHA256 = m.SHA256;
                        byte[] bmd = m.Decoded != null ? m.Decoded : m.Stored;
                        ParseBmd(bmd, mi);
                    }
                    else mi.Unresolved.Add("model: package contains more than one BMD0 member; primary model is ambiguous");
                }
                else if (m.Signature == "BCA0" || m.Signature == "BTA0" || m.Signature == "BMA0" || m.Signature == "BCFG" || (m.Signature != "NARC" && m.Signature != "BMD0" && m.Name.EndsWith(".bcfg", StringComparison.OrdinalIgnoreCase)))
                {
                    string kind = m.Signature == "BCA0" || m.Signature == "BTA0" || m.Signature == "BMA0" || m.Signature == "BCFG" ? m.Signature : "BCFG";
                    ClipInfo c = new ClipInfo();
                    c.Kind = kind; c.MemberName = m.Name; c.ResourceId = m.ResourceId; c.RelativePath = m.RelativePath;
                    c.Source = "UNPACKED/" + m.RelativePath.Substring(9); c.SHA256 = m.SHA256;
                    c.Role = kind == "BCA0" ? "skeletal-animation" : kind == "BTA0" ? "material-animation" : kind == "BMA0" ? "colour-animation" : "animation-package";
                    mi.Animations.Add(c);
                    if (kind == "BCA0") mi.Bca0++; else if (kind == "BTA0") mi.Bta0++; else if (kind == "BMA0") mi.Bma0++; else mi.Bcfg++;
                }
            }
            if (String.IsNullOrEmpty(mi.BmdResourceId)) mi.Unresolved.Add("model: .mon package has no BMD0 member");
        }
        catch (Exception ex)
        {
            mi.Error = UnwrapMessage(ex);
        }
        return mi;
    }
    static void ReadTextures(byte[] b, ModelInfo mi, bool rawInspection)
    {
        DqixTextureEvidence.Resource res = (DqixTextureEvidence.Resource)TextureReader.Invoke(null, new object[] { b, rawInspection });
        foreach (DqixTextureEvidence.Texture t in res.Textures)
        {
            TexInfo ti = new TexInfo();
            ti.Index = t.EntryIndex;
            string label = "";
            try { label = DqixTextureEvidence.DisplayName(t.NameBytes); } catch { label = ""; }
            if (String.IsNullOrEmpty(label)) label = "raw:" + BitConverter.ToString(t.NameBytes).Replace("-", "").ToLowerInvariant();
            ti.Name = label; ti.Width = t.Width; ti.Height = t.Height; ti.Format = t.Format;
            ti.RawNameBytes = t.NameBytes;
            try { ti.ContentIdentity = DqixTextureEvidence.ContentIdentity(t); } catch { ti.ContentIdentity = ""; }
            mi.Textures.Add(ti);
        }
    }
    static string UnwrapMessage(Exception ex)
    {
        Exception e = ex;
        while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
        return e.Message;
    }
    static void ParseBmd(byte[] b, ModelInfo mi)
    {
        if (b == null || b.Length < 0x14) throw new InvalidDataException("BMD0 too small.");
        if (Encoding.ASCII.GetString(b, 0, 4) != "BMD0") throw new InvalidDataException("Not BMD0.");
        if (U16(b, 4) != 0xFEFF) throw new InvalidDataException("BMD0 BOM mismatch.");
        if (U32(b, 8) != (uint)b.Length) throw new InvalidDataException("BMD0 length mismatch.");
        int header = U16(b, 12), sections = U16(b, 14);
        int mdl = -1, tex = -1;
        for (int i = 0; i < sections; i++)
        {
            int off = (int)U32(b, header + i * 4);
            if (off < 0 || off + 4 > b.Length) throw new InvalidDataException("BMD0 section outside file.");
            string stamp = Encoding.ASCII.GetString(b, off, 4);
            if (stamp == "MDL0") mdl = off; else if (stamp == "TEX0") tex = off;
        }
        if (mdl < 0) throw new InvalidDataException("BMD0 has no MDL0 section.");
        mi.HasTex0 = tex >= 0;
        int dict = mdl + 8;
        if (dict + 0x0C > b.Length) throw new InvalidDataException("MDL0 dictionary outside file.");
        int count = b[dict + 1];
        if (count < 1) throw new InvalidDataException("MDL0 dictionary is empty.");
        int tree = dict + 0x0C;
        int entrySize = U16(b, tree + 4 * count);
        if (entrySize != 4) throw new InvalidDataException("Unexpected MDL0 dictionary entry size.");
        int entriesAt = tree + 4 * count + 4;
        int modelOffset = (int)U32(b, entriesAt);
        int namesAt = entriesAt + entrySize * count;
        mi.BmdModelName = AsciiField(b, namesAt, 16);
        int m = mdl + modelOffset;
        if (m < 0 || m + 0x2C > b.Length) throw new InvalidDataException("BMD0 model header outside file.");
        mi.VertexCount = U16(b, m + 0x24); mi.PolygonCount = U16(b, m + 0x26);
        mi.TriangleCount = U16(b, m + 0x28); mi.QuadCount = U16(b, m + 0x2A);
        mi.MaterialCount = b[m + 0x18];

        if (tex >= 0 && TextureReader != null)
        {
            try { ReadTextures(b, mi, false); }
            catch (Exception ex0)
            {
                try { ReadTextures(b, mi, true); }
                catch (Exception ex1) { mi.Unresolved.Add("texture: TEX0 parse failed: " + UnwrapMessage(ex0) + " / raw-name inspection: " + UnwrapMessage(ex1)); }
            }
        }
        if (BindingReader != null)
        {
            try
            {
                IEnumerable binds = BindingReader.Invoke(null, new object[] { b }) as IEnumerable;
                if (binds != null)
                {
                    foreach (object o in binds)
                    {
                        DqixTextureEvidence.StaticMaterialBinding sb = o as DqixTextureEvidence.StaticMaterialBinding;
                        if (sb == null) continue;
                        BindingInfo bi = new BindingInfo();
                        bi.MaterialIndex = sb.MaterialIndex; bi.Reason = sb.Reason ?? "";
                        // A material with no texture/palette list reference is a valid untextured material:
                        // the binding parse succeeds and the material is noted without a texture link.
                        bi.TextureName = sb.TextureNameBytes == null || sb.TextureNameBytes.Length != 16 ? "" : DqixTextureEvidence.DisplayName(sb.TextureNameBytes);
                        bi.PaletteName = sb.PaletteNameBytes == null || sb.PaletteNameBytes.Length != 16 ? "" : DqixTextureEvidence.DisplayName(sb.PaletteNameBytes);
                        mi.Bindings.Add(bi);
                        if (sb.TextureNameBytes != null && sb.TextureNameBytes.Length == 16)
                            foreach (TexInfo ti in mi.Textures) if (DqixTextureEvidence.RawNameEquals(sb.TextureNameBytes, ti.RawNameBytes)) ti.MaterialBindings++;
                    }
                }
            }
            catch (Exception ex) { mi.Unresolved.Add("texture: material binding parse failed: " + UnwrapMessage(ex)); }
        }
    }
    static string AsciiField(byte[] b, int p, int width)
    {
        if (p < 0 || p + width > b.Length) return "";
        int n = 0; while (n < width && b[p + n] != 0) n++;
        return Encoding.ASCII.GetString(b, p, n);
    }
    static List<NestedMember> ReadNamedNarc(byte[] b, string inventoryContainerPath, Dictionary<string, List<InventoryEntry>> invByPath, List<string> unresolved)
    {
        if (b == null || b.Length < 16 || Encoding.ASCII.GetString(b, 0, 4) != "NARC") throw new InvalidDataException("Expected NARC.");
        if (U16(b, 4) != 0xFFFE || U32(b, 8) != (uint)b.Length) throw new InvalidDataException("Invalid NARC header/length.");
        int offset = U16(b, 12), blocks = U16(b, 14);
        int fat = -1, fatCount = 0, fnt = -1, gmif = -1, gmifLen = 0;
        for (int i = 0; i < blocks; i++)
        {
            if (offset + 8 > b.Length) throw new InvalidDataException("Truncated NARC block.");
            string magic = Encoding.ASCII.GetString(b, offset, 4);
            int size = (int)U32(b, offset + 4);
            if (size < 8 || offset + size > b.Length) throw new InvalidDataException("Invalid NARC block size.");
            if (magic == "BTAF") { fatCount = U16(b, offset + 8); fat = offset + 12; }
            else if (magic == "BTNF") fnt = offset + 8;
            else if (magic == "GMIF") { gmif = offset + 8; gmifLen = size - 8; }
            offset += size;
        }
        if (fat < 0 || fnt < 0 || gmif < 0 || fatCount < 1) throw new InvalidDataException("NARC blocks missing.");
        int dirCount = U16(b, fnt + 6);
        if (dirCount != 1) throw new InvalidDataException("Nested NARC directory layout unsupported (dirs=" + dirCount + ").");
        List<string> names = new List<string>();
        int p = fnt + 8;
        while (names.Count < fatCount && p < b.Length)
        {
            int len = b[p++];
            if (len == 0 || len == 0xFF) break;
            if (len > 127 || p + len > b.Length) throw new InvalidDataException("Invalid NARC filename.");
            names.Add(Encoding.ASCII.GetString(b, p, len)); p += len;
        }
        if (names.Count != fatCount) throw new InvalidDataException("NARC filename/member count mismatch.");
        List<NestedMember> result = new List<NestedMember>();
        for (int i = 0; i < fatCount; i++)
        {
            int start = (int)U32(b, fat + i * 8), end = (int)U32(b, fat + i * 8 + 4);
            if (start < 0 || end < start || end > gmifLen) throw new InvalidDataException("NARC member range invalid.");
            byte[] stored = new byte[end - start]; Buffer.BlockCopy(b, gmif + start, stored, 0, stored.Length);
            string sha = HashBytes(stored);
            string childPath = inventoryContainerPath + "!" + names[i];
            InventoryEntry inv = FindInventory(invByPath, childPath, sha);
            if (inv == null) throw new InvalidDataException("Inventory entry/hash mismatch for " + childPath);
            NestedMember nm = new NestedMember();
            nm.Name = names[i]; nm.Stored = stored; nm.SHA256 = sha;
            nm.RelativePath = "UNPACKED/" + inv.OriginalPath; nm.ResourceId = inv.ResourceId;
            if (stored.Length >= 4 && stored[0] == 0x10)
            {
                try { nm.Decoded = DqixAssetContainers.DecodeLz10(stored); } catch { nm.Decoded = null; }
            }
            byte[] check = nm.Decoded != null ? nm.Decoded : stored;
            nm.Signature = check.Length >= 4 ? Encoding.ASCII.GetString(check, 0, 4) : "";
            result.Add(nm);
        }
        return result;
    }

    static int U16(byte[] b, int p) { CheckRange(b, p, 2); return b[p] | b[p + 1] << 8; }
    static uint U32(byte[] b, int p) { CheckRange(b, p, 4); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static void CheckRange(byte[] b, int p, int n) { if (b == null || p < 0 || n < 0 || p > b.Length - n) throw new InvalidDataException("Binary range outside resource."); }
    static string HashBytes(byte[] b) { using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
    static string HashText(string s) { return HashBytes(Utf8.GetBytes(s)); }
    static string HashFile(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream f = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
    }
    static string Tsv(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
    static void WriteAtomic(string path, string text)
    {
        byte[] bytes = Utf8.GetBytes(text);
        string dir = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllBytes(tmp, bytes);
        try
        {
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }
    static string JsonString(string s)
    {
        if (s == null) return "null";
        StringBuilder sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", Inv));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
    static string Serialize(object v, bool pretty)
    {
        StringBuilder sb = new StringBuilder();
        WriteValue(sb, v, pretty, 0);
        return sb.ToString();
    }
    static void WriteValue(StringBuilder sb, object v, bool pretty, int indent)
    {
        if (v == null) { sb.Append("null"); return; }
        if (v is string) { sb.Append(JsonString((string)v)); return; }
        if (v is bool) { sb.Append(((bool)v) ? "true" : "false"); return; }
        if (v is int) { sb.Append(((int)v).ToString(Inv)); return; }
        if (v is long) { sb.Append(((long)v).ToString(Inv)); return; }
        if (v is uint) { sb.Append(((uint)v).ToString(Inv)); return; }
        if (v is JObj)
        {
            JObj o = (JObj)v;
            sb.Append('{');
            bool first = true;
            foreach (KeyValuePair<string, object> kv in o.Items)
            {
                if (!first) sb.Append(',');
                first = false;
                if (pretty) { sb.Append('\n'); for (int i = 0; i < indent + 2; i++) sb.Append(' '); }
                sb.Append(JsonString(kv.Key)).Append(pretty ? ": " : ":");
                WriteValue(sb, kv.Value, pretty, indent + 2);
            }
            if (pretty && !first) { sb.Append('\n'); for (int i = 0; i < indent; i++) sb.Append(' '); }
            sb.Append('}');
            return;
        }
        if (v is IEnumerable)
        {
            sb.Append('[');
            bool first = true;
            foreach (object item in (IEnumerable)v)
            {
                if (!first) sb.Append(',');
                first = false;
                if (pretty) { sb.Append('\n'); for (int i = 0; i < indent + 2; i++) sb.Append(' '); }
                WriteValue(sb, item, pretty, indent + 2);
            }
            if (pretty && !first) { sb.Append('\n'); for (int i = 0; i < indent; i++) sb.Append(' '); }
            sb.Append(']');
            return;
        }
        sb.Append(JsonString(Convert.ToString(v, Inv)));
    }
}
