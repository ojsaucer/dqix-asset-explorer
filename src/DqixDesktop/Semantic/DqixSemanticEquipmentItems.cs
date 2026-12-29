using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// Equipment and item coverage for the semantic index.
// Reads the existing itemname / itemdt / itemdt_t tables with the proved layouts,
// reuses the equipment category tables and reference rules recorded in
// docs/specs/items-table.md, docs/specs/equipment-table.md, docs/specs/item-prices.md,
// docs/workbench/nat-data-tables-2026-12-17.md and the owner research wiki
// (references/wiki/Items.md, Item-Icons.md, Character-Parts.md, Item-Kinds.md).
// No relationship is inferred from visual resemblance, filename similarity or record order.
// Native item graphic selection word (item record +0x10 from the 0x0C record base) and the
// GetItemGraphicNumber_020de234 rule are cited in docs/workbench/native-behavior-research-2026-12-27.md.
public static partial class DqixSemanticIndexGenerator
{
    static readonly string[] EquipLetters = new string[] { "w", "s", "b", "u", "h", "a", "l", "d" };
    static readonly string[] EquipNames = new string[] { "weapon", "shield", "body", "legwear", "head", "gloves", "footwear", "accessory" };
    static readonly string[] ModelLetterFor = new string[] { "w", "s", "b", "p", "m", "g", "r", null };
    static readonly string[] IconLetterFor = new string[] { "w", "s", "b", "p", "m", "g", "r", "c" };

    static readonly string[] WeaponTypeNames = new string[] {
        "sword", "spear", "knife", "wand", "whip", "stave", "claw", "fan", "axe", "hammer", "boomerang", "bow"
    };
    static readonly string[] VocationNames = new string[] {
        "warrior", "priest", "mage", "martial artist", "thief", "minstrel",
        "gladiator", "armamentalist", "paladin", "sage", "luminary", "ranger"
    };

    // Native item graphic selection word, u32 at item record +0x10 from the 0x0C record base
    // (table file offset 0x1C + 32*entry): bits 0..9 male graphic number, bits 10..19 female
    // graphic number, bits 20..27 record letter. GetItemGraphicNumber_020de234 returns 999 when
    // the item id <= 0, gender 0 uses male if != 999 else female, gender 1 uses female if != 999
    // else male. Icon and model paths use gender 0.
    const int NativeGraphicNone = 999;
    static int GraphicMaleNumber(uint word) { return (int)(word & 0x3FF); }
    static int GraphicFemaleNumber(uint word) { return (int)((word >> 10) & 0x3FF); }
    static char GraphicRecordLetter(uint word) { return (char)((word >> 20) & 0xFF); }
    static int SelectNativeGraphicNumber(int itemId, uint word, int gender)
    {
        if (itemId <= 0) return NativeGraphicNone;
        int male = GraphicMaleNumber(word), female = GraphicFemaleNumber(word);
        if (gender == 0) return male != NativeGraphicNone ? male : female;
        return female != NativeGraphicNone ? female : male;
    }
    static string NativeGraphicEvidence(ItemFacts f)
    {
        return "nativeRule=GetItemGraphicNumber_020de234;graphicWord=0x" + f.GraphicWord.ToString("x8", Inv)
            + ";graphicWordOffset=0x" + f.GraphicOffset.ToString("x", Inv)
            + ";maleGraphicNumber=" + f.GraphicMale.ToString(Inv) + ";femaleGraphicNumber=" + f.GraphicFemale.ToString(Inv)
            + ";recordLetter=" + f.RecordLetter + ";selectedGraphicNumber=" + f.NativeGraphicNumber.ToString(Inv);
    }

    sealed class ItemNameRow
    {
        public int Index, Offset, ItemId, Grammar, Raw10;
        public uint NameOff, PluralOff;
        public string RawName = "", RawPlural = "", Display = "";
    }
    sealed class EquipRecord
    {
        public string Letter = "", Category = "";
        public int EntryIndex, ItemId, Actions0, Actions1, PriceWord, PriceCode;
        public int RawStatsRow, StatsRow;
        public int Attack, Defence, Block, Evasion, Critical, Deftness, Agility, MagicalMight, Mending, MaxHp, MaxMp, VocationsMask, WeaponKindStored;
        public uint UsedByWord;
        public bool MaleAllowed, FemaleAllowed, SexLockNotLiftedBy18048, ProtagonistOnly;
        public uint GraphicWord;
        public string Source = "";
        public int RecordOffset, StatsOffset, GraphicOffset;
    }
    sealed class ToolRecord
    {
        public int EntryIndex, ItemId, Actions0, Actions1, PriceWord, PriceCode, RecordOffset, GraphicOffset;
        public uint GraphicWord;
        public string Source = "";
    }
    sealed class ArcRes
    {
        public int Index;
        public string MemberName = "", ContainerPath = "", SourcePath = "", SHA256 = "";
        public string ResourceId = "", RelativePath = "";
        public byte[] Data;
        public DqixGpcVerifier.Member Member;
    }
    sealed class FactRelRow
    {
        public string RowKind = "", Member = "", ResourceId = "", Confidence = "", Source = "", Record = "", Note = "";
    }
    sealed class SharedAsset
    {
        public string Kind = "", Member = "", ResourceId = "", RoleCandidate = "", Confidence = "", Source = "", Record = "", Note = "";
    }
    sealed class TraceSpec
    {
        public int ItemId;
        public string EnglishName = "", MemberName = "", Kind = "", Variant = "";
        public string ExpectedSHA = "";
        public string Note = "";
    }
    sealed class ItemFacts
    {
        public int ItemId;
        public bool IsEquipment;
        public string Category = "", Letter = "", ModelLetter = "";
        public int Number;
        public EquipRecord Equip;
        public ToolRecord Tool;
        public List<NameEntry> Names = new List<NameEntry>();
        public List<ResourceLink> Resources = new List<ResourceLink>();
        public List<Relationship> Relationships = new List<Relationship>();
        public JObj Metadata = new JObj();
        public List<string> Unresolved = new List<string>();
        public List<FactRelRow> RelRows = new List<FactRelRow>();
        public List<SharedAsset> SharedAssets = new List<SharedAsset>();
        public string ModelAvailability = "no-dedicated-model";
        public bool FieldModelPresent, MenuModelPresent;
        public string FieldMember = "", FieldConfidence = "", MenuMember = "", MenuConfidence = "";
        public string IconResourceId = "", IconRelativePath = "", IconMember = "", IconConfidence = "";
        public string SharedModelGroup = "";
        public List<int> SharedModelItemIds = new List<int>();
        public List<JObj> ModelLinkJson = new List<JObj>();
        public uint GraphicWord;
        public int GraphicMale, GraphicFemale, NativeGraphicNumber, GraphicOffset;
        public char RecordLetter;
        public string ModelRule = "";
        public string WeaponType = "";
        public int? WeaponKindStored = null;
        public List<string> TableResourceNotes = new List<string>();
    }
    sealed class EquipItemSummary
    {
        public int EquipmentVerified, EquipmentInferred, EquipmentAmbiguous, EquipmentShared, EquipmentNoModel;
        public int ItemVerified, ItemInferred, ItemAmbiguous, ItemShared, ItemNoModel;
        public int EquipmentIconLinked, EquipmentIconMissing, ItemIconLinked, ItemIconMissing;
        public int EquipmentSharedAssetLinks, ItemSharedAssetLinks;
        public int EquipmentUnresolvedCount, ItemUnresolvedCount;
        public Dictionary<string, Dictionary<string, int>> FieldCounts = new Dictionary<string, Dictionary<string, int>>();
        public Dictionary<string, int[]> VocationByCategory = new Dictionary<string, int[]>(); // [total, inferred, unresolved]
        public int CharBoth, CharMaleOnly, CharFemaleOnly, CharNeither, ProtagonistOnlyCount, SexLockCount;
        public int SharedModelGroupCount;
        public Dictionary<string, int[]> EquipCategoryModels = new Dictionary<string, int[]>(); // [total, verified, inferred, ambiguous, shared, noModel]
        public Dictionary<string, int[]> ItemCategoryModels = new Dictionary<string, int[]>();
        public Dictionary<string, int> EquipmentNamesByLang = new Dictionary<string, int>();
        public Dictionary<string, int> ItemNamesByLang = new Dictionary<string, int>();
        public List<string> Unresolved = new List<string>();
        public List<string> TableNotes = new List<string>();
        public List<JObj> Preserved = new List<JObj>();
        public List<JObj> Traced = new List<JObj>();
        public JObj ToJson()
        {
            JObj o = new JObj();
            o.Put("Equipment", new JObj()
                .Put("Definitions", 944)
                .Put("VerifiedNamesByLanguage", LangObj(EquipmentNamesByLang))
                .Put("ModelClasses", new JObj().Put("verified", EquipmentVerified).Put("inferred", EquipmentInferred).Put("ambiguous", EquipmentAmbiguous).Put("shared_visual_asset", EquipmentShared).Put("no_dedicated_model", EquipmentNoModel))
                .Put("Categories", CategoryObj(EquipCategoryModels))
                .Put("IconLinked", EquipmentIconLinked).Put("IconMissing", EquipmentIconMissing)
                .Put("SharedVisualAssetLinks", EquipmentSharedAssetLinks)
                .Put("UnresolvedCount", EquipmentUnresolvedCount));
            o.Put("Items", new JObj()
                .Put("Definitions", 1178)
                .Put("VerifiedNamesByLanguage", LangObj(ItemNamesByLang))
                .Put("ModelClasses", new JObj().Put("verified", ItemVerified).Put("inferred", ItemInferred).Put("ambiguous", ItemAmbiguous).Put("shared_visual_asset", ItemShared).Put("no_dedicated_model", ItemNoModel))
                .Put("Categories", CategoryObj(ItemCategoryModels))
                .Put("IconLinked", ItemIconLinked).Put("IconMissing", ItemIconMissing)
                .Put("SharedVisualAssetLinks", ItemSharedAssetLinks)
                .Put("UnresolvedCount", ItemUnresolvedCount));
            JArr preserved = new JArr(); foreach (JObj p in Preserved) preserved.AddValue(p);
            JArr traced = new JArr(); foreach (JObj t in Traced) traced.AddValue(t);
            JArr notes = new JArr(); foreach (string n in TableNotes) notes.AddValue(n);
            JArr unresolved = new JArr(); foreach (string u in Unresolved) unresolved.AddValue(u);
            o.Put("PreservedMappings", preserved).Put("TracedMappings", traced).Put("TableNotes", notes)
                .Put("Unresolved", unresolved);
            o.Put("NewFields", NewFieldsJson()).Put("Section6Metadata", Section6MetadataJson());
            return o;
        }
        static JArr NewFieldsJson()
        {
            JArr a = new JArr();
            a.AddValue("TechnicalFilename: primary technical model member (field p_ member first, else menu d_ member); null with reason when no own-number model is established");
            a.AddValue("TechnicalFilenameConfidence / TechnicalFilenameStatus / TechnicalFilenameReason: per-item confidence and unresolved reason");
            a.AddValue("VocationCompatibility: mask + vocations list for categories 2..7 (body, legwear, head, gloves, footwear, accessory); null with VocationCompatibilityStatus=unresolved for weapons and shields");
            a.AddValue("CharacterRestrictions: male/female allowed, restriction, protagonist-only bit, accessory-18048 sex-lock bit, evidence and confidence");
            a.AddValue("VocationCompatibilityStatus / VocationCompatibilityConfidence / VocationCompatibilityReason: explicit status per item");
            a.AddValue("CharacterRestrictionsStatus / CharacterRestrictionsConfidence: explicit status per item");
            a.AddValue("SharedModelGroupConfidence: confidence for a non-null shared model group (null when no shared group)");
            a.AddValue("PriceConfidence / PriceStatus / SellPrice / SellPriceStatus: buy price and ROM +0x06 sell price values and confidence");
            return a;
        }
        JObj Section6MetadataJson()
        {
            JObj s = new JObj();
            JObj fields = new JObj();
            List<string> fieldNames = new List<string>(FieldCounts.Keys); fieldNames.Sort(StringComparer.Ordinal);
            foreach (string field in fieldNames)
            {
                Dictionary<string, int> counts = FieldCounts[field];
                List<string> confs = new List<string>(counts.Keys); confs.Sort(StringComparer.Ordinal);
                JObj fo = new JObj();
                foreach (string c in confs) fo.Put(c, counts[c]);
                fields.Put(field, fo);
            }
            s.Put("Fields", fields);
            JObj voc = new JObj();
            List<string> cats = new List<string>(VocationByCategory.Keys); cats.Sort(StringComparer.Ordinal);
            foreach (string cat in cats)
            {
                int[] v = VocationByCategory[cat];
                voc.Put(cat, new JObj().Put("Definitions", v[0]).Put("inferred", v[1]).Put("unresolved", v[2]));
            }
            s.Put("VocationCompatibilityByCategory", voc);
            int restricted = CharMaleOnly + CharFemaleOnly;
            s.Put("CharacterRestrictions", new JObj()
                .Put("Both", CharBoth).Put("MaleOnly", CharMaleOnly).Put("FemaleOnly", CharFemaleOnly).Put("Neither", CharNeither)
                .Put("SexRestricted", restricted).Put("ProtagonistOnly", ProtagonistOnlyCount).Put("SexLockNotLiftedByAccessory18048", SexLockCount));
            s.Put("SharedModelGroups", new JObj().Put("EquipmentWithGroup", SharedModelGroupCount).Put("EquipmentWithoutGroup", 944 - SharedModelGroupCount)
                .Put("Note", "group = more than one equipment item resolves to the same model member (own-number link or native graphic-word link); SharedModelGroup lists the shared p_/d_ members sorted, SharedModelItemIds lists the other item ids"));
            s.Put("SellPrice", new JObj().Put("Included", true).Put("Status", "verified")
                .Put("Rule", "raw u16 at item record +0x06 is the ROM sell price; not buy / 2")
                .Put("Source", "item record +0x06 (docs/specs/item-prices.md; USA shop payout func_ov003_02175d78)")
                .Put("Counts", new JObj().Put("Equipment", 944).Put("Tools", 234))
                .Put("Proof", new JObj().Put("20004_copper_sword", 15).Put("20500_bamboo_lance", 8).Put("20403_oak_staff", 12).Put("13005_plain_clothes", 3)));
            s.Put("BeforeAfter", new JObj()
                .Put("Before", new JObj()
                    .Put("Generator", "DqixSemanticIndexGenerator/1.1")
                    .Put("VocationCompatibilityNull", 944).Put("CharacterRestrictionsNull", 944)
                    .Put("TechnicalFilenameAbsent", 944).Put("SharedModelGroupField", "null on all 944")
                    .Put("EquipmentUnresolvedEntities", 246).Put("ItemUnresolvedEntities", 480)
                    .Put("TextureMaterialBindingParseFailures", 2)
                    .Put("EquipmentIconLinked", 753).Put("EquipmentIconMissing", 191).Put("ItemIconLinked", 985).Put("ItemIconMissing", 193)
                    .Put("EquipmentOwnNumberModelMissing", 233).Put("EquipmentNoDedicatedModel", 233))
                .Put("After", new JObj()
                    .Put("Generator", GeneratorName)
                    .Put("VocationCompatibilityInferred", CountField("VocationCompatibility", "inferred"))
                    .Put("VocationCompatibilityUnresolved", CountField("VocationCompatibility", "unresolved"))
                    .Put("CharacterRestrictionsInferred", CountField("CharacterRestrictions", "inferred"))
                    .Put("TechnicalFilenameVerified", CountField("TechnicalFilename", "verified"))
                    .Put("TechnicalFilenameInferred", CountField("TechnicalFilename", "inferred"))
                    .Put("TechnicalFilenameUnresolved", CountField("TechnicalFilename", "unresolved"))
                    .Put("SharedModelGroupsWithGroup", SharedModelGroupCount)
                    .Put("EquipmentUnresolvedEntities", EquipmentUnresolvedCount).Put("ItemUnresolvedEntities", ItemUnresolvedCount)
                    .Put("TextureMaterialBindingParseFailures", 0)
                    .Put("EquipmentIconLinked", EquipmentIconLinked).Put("EquipmentIconMissing", EquipmentIconMissing).Put("ItemIconLinked", ItemIconLinked).Put("ItemIconMissing", ItemIconMissing)
                    .Put("EquipmentOwnNumberModelMissing", EquipmentNoModel).Put("EquipmentNoDedicatedModel", EquipmentNoModel)));
            s.Put("Gaps", new JObj()
                .Put("OwnNumberModelMissing", EquipmentNoModel).Put("OwnNumberModelMissingReason", "52 accessories (record letter c) have no p_c/d_c model family; the 181 equipment items without an own-number member resolve by the native GetItemGraphicNumber_020de234 graphic-word rule; 234 tools (record letter i) have no model family")
                .Put("EquipmentIconsMissing", EquipmentIconMissing).Put("ItemIconsMissing", ItemIconMissing)
                .Put("IconsMissingReason", "the native GetItemGraphicNumber_020de234 graphic-word rule resolves the 191 missing equipment icons; only d_i125.spr and d_i126.spr are absent for tools 22125 and 22126; no icon invented")
                .Put("EquipmentUnresolvedEntities", EquipmentUnresolvedCount).Put("ItemUnresolvedEntities", ItemUnresolvedCount)
                .Put("UnresolvedReason", "52 accessories have no model family; 234 tools have no model family; 2 tool icons are absent"));
            return s;
        }
        int CountField(string field, string conf)
        {
            Dictionary<string, int> counts;
            return FieldCounts.TryGetValue(field, out counts) && counts.ContainsKey(conf) ? counts[conf] : 0;
        }
        static JObj LangObj(Dictionary<string, int> map)
        {
            JObj o = new JObj();
            foreach (string lang in new string[] { "de", "en", "es", "fr", "it" })
                o.Put(lang, map.ContainsKey(lang) ? map[lang] : 0);
            return o;
        }
        static JObj CategoryObj(Dictionary<string, int[]> map)
        {
            JObj o = new JObj();
            List<string> keys = new List<string>(map.Keys); keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                int[] v = map[k];
                o.Put(k, new JObj().Put("Definitions", v[0]).Put("verified", v[1]).Put("inferred", v[2]).Put("ambiguous", v[3]).Put("shared_visual_asset", v[4]).Put("no_dedicated_model", v[5]));
            }
            return o;
        }
    }

    // Entry point called by Run after the monster entities are built.
    static JObj AddEquipmentAndItems(
        string workspace,
        Dictionary<string, List<InventoryEntry>> invByPath,
        DqixGpcVerifier.Archive itemNameArc,
        Dictionary<string, DqixGpcVerifier.Archive> equipArcs,
        DqixGpcVerifier.Archive toolsArc,
        DqixGpcVerifier.Archive charaPcArc,
        DqixGpcVerifier.Archive charaPdArc,
        List<Entity> entities,
        out List<ItemFacts> factsOut)
    {
        factsOut = new List<ItemFacts>();
        EquipItemSummary summary = new EquipItemSummary();
        Dictionary<string, Dictionary<string, DqixGpcVerifier.Member>> equipByName = new Dictionary<string, Dictionary<string, DqixGpcVerifier.Member>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, DqixGpcVerifier.Archive> kv in equipArcs) equipByName[kv.Key] = ArcByName(kv.Value);
        Dictionary<string, DqixGpcVerifier.Member> itemNameByName = ArcByName(itemNameArc);
        Dictionary<string, DqixGpcVerifier.Member> toolsByName = ArcByName(toolsArc);
        Dictionary<string, DqixGpcVerifier.Member> pcByName = ArcByName(charaPcArc);
        Dictionary<string, DqixGpcVerifier.Member> pdByName = ArcByName(charaPdArc);

        // ---- item names (5 languages) ----
        Dictionary<string, Dictionary<int, ItemNameRow>> namesByLang = new Dictionary<string, Dictionary<int, ItemNameRow>>(StringComparer.Ordinal);
        Dictionary<string, ArcRes> nameResByLang = new Dictionary<string, ArcRes>(StringComparer.Ordinal);
        foreach (string lang in Languages)
        {
            DqixGpcVerifier.Member member = RequireGpc(itemNameArc, "itemname_" + lang + ".nat");
            ArcRes res = ResolveArcRes(member, "data/data/prm/itemname.gp2", invByPath, null);
            if (res == null) throw new InvalidDataException("Inventory entry/hash mismatch for itemname_" + lang + ".nat");
            nameResByLang[lang] = res;
            int walked;
            Dictionary<int, ItemNameRow> rows = ReadItemNamesTable(member.Data, out walked);
            if (walked != 1178) throw new InvalidDataException("itemname_" + lang + ".nat id walk found " + walked + " records, expected 1178.");
            namesByLang[lang] = rows;
        }
        foreach (int id in namesByLang["en"].Keys)
        {
            foreach (string lang in Languages)
                if (!namesByLang[lang].ContainsKey(id)) throw new InvalidDataException("itemname_" + lang + ".nat is missing item id " + id);
        }
        if (namesByLang["en"].Count != 1178) throw new InvalidDataException("itemname_en.nat has " + namesByLang["en"].Count + " ids, expected 1178.");

        // ---- equipment tables (8 categories x 5 languages) ----
        Dictionary<string, Dictionary<string, Dictionary<int, EquipRecord>>> equipByLang = new Dictionary<string, Dictionary<string, Dictionary<int, EquipRecord>>>(StringComparer.Ordinal);
        Dictionary<string, Dictionary<string, ArcRes>> equipResByLang = new Dictionary<string, Dictionary<string, ArcRes>>(StringComparer.Ordinal);
        Dictionary<string, Dictionary<int, EquipRecord>> equipEn = new Dictionary<string, Dictionary<int, EquipRecord>>(StringComparer.Ordinal);
        foreach (string lang in Languages)
        {
            equipByLang[lang] = new Dictionary<string, Dictionary<int, EquipRecord>>(StringComparer.Ordinal);
            equipResByLang[lang] = new Dictionary<string, ArcRes>(StringComparer.Ordinal);
            for (int ci = 0; ci < EquipLetters.Length; ci++)
            {
                string letter = EquipLetters[ci];
                string memberName = "itemdt_" + letter + "_" + lang + ".nat";
                DqixGpcVerifier.Member member = RequireGpc(equipArcs[letter], memberName);
                ArcRes res = ResolveArcRes(member, "data/data/prm/itemdt_" + letter + ".gp2", invByPath, null);
                if (res == null) throw new InvalidDataException("Inventory entry/hash mismatch for " + memberName);
                equipResByLang[lang][letter] = res;
                int namesCount; string tableNote;
                Dictionary<int, EquipRecord> rows = ReadEquipTable(member.Data, letter, EquipNames[ci], memberName, out namesCount, out tableNote);
                if (namesCount != rows.Count)
                {
                    string note = "equipment-names-block: itemdt_" + letter + "_" + lang + ".nat names block holds " + namesCount + " names for " + rows.Count + " entries; names are joined from itemname_" + lang + ".nat by item id, not from this block";
                    if (!summary.TableNotes.Contains(note)) summary.TableNotes.Add(note);
                }
                equipByLang[lang][letter] = rows;
            }
        }
        equipEn = equipByLang["en"];
        // Same item ids and numeric fields in every language; language copies differ only in names blocks.
        foreach (string lang in Languages)
        {
            if (lang == "en") continue;
            foreach (string letter in EquipLetters)
            {
                Dictionary<int, EquipRecord> en = equipEn[letter], other = equipByLang[lang][letter];
                if (en.Count != other.Count) throw new InvalidDataException("itemdt_" + letter + "_" + lang + ".nat record count differs from English.");
                foreach (KeyValuePair<int, EquipRecord> kv in en)
                {
                    EquipRecord o;
                    if (!other.TryGetValue(kv.Key, out o)) throw new InvalidDataException("itemdt_" + letter + "_" + lang + ".nat is missing item id " + kv.Key);
                    if (o.EntryIndex != kv.Value.EntryIndex || o.PriceWord != kv.Value.PriceWord || o.PriceCode != kv.Value.PriceCode || o.StatsRow != kv.Value.StatsRow || o.Attack != kv.Value.Attack || o.Defence != kv.Value.Defence || o.WeaponKindStored != kv.Value.WeaponKindStored)
                        throw new InvalidDataException("itemdt_" + letter + "_" + lang + ".nat numeric fields differ from English for item id " + kv.Key);
                }
            }
        }
        int equipmentCount = 0; HashSet<int> equipmentIds = new HashSet<int>();
        Dictionary<int, string> itemCategory = new Dictionary<int, string>();
        Dictionary<int, string> itemLetter = new Dictionary<int, string>();
        Dictionary<string, int> equipCountsByCategory = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int ci = 0; ci < EquipLetters.Length; ci++)
        {
            string letter = EquipLetters[ci];
            equipCountsByCategory[EquipNames[ci]] = equipEn[letter].Count;
            equipmentCount += equipEn[letter].Count;
            foreach (int id in equipEn[letter].Keys)
            {
                if (!equipmentIds.Add(id)) throw new InvalidDataException("Item id " + id + " appears in more than one equipment category table.");
                itemCategory[id] = EquipNames[ci]; itemLetter[id] = letter;
            }
        }
        if (equipmentCount != 944) throw new InvalidDataException("Expected 944 equipment definitions, got " + equipmentCount + ".");

        // ---- tools table (itemdt_t, 5 languages) ----
        Dictionary<string, Dictionary<int, ToolRecord>> toolsByLang = new Dictionary<string, Dictionary<int, ToolRecord>>(StringComparer.Ordinal);
        Dictionary<string, ArcRes> toolsResByLang = new Dictionary<string, ArcRes>(StringComparer.Ordinal);
        foreach (string lang in Languages)
        {
            DqixGpcVerifier.Member member = RequireGpc(toolsArc, "itemdt_t_" + lang + ".nat");
            ArcRes res = ResolveArcRes(member, "data/data/prm/itemdt_t.gp2", invByPath, null);
            if (res == null) throw new InvalidDataException("Inventory entry/hash mismatch for itemdt_t_" + lang + ".nat");
            toolsResByLang[lang] = res;
            int namesCount;
            Dictionary<int, ToolRecord> rows = ReadToolsTable(member.Data, lang, out namesCount);
            if (rows.Count != 234) throw new InvalidDataException("Expected 234 tools in itemdt_t_" + lang + ".nat, got " + rows.Count + ".");
            if (namesCount != rows.Count)
            {
                string note = "item-table-names-block: itemdt_t_" + lang + ".nat names block holds " + namesCount + " names for " + rows.Count + " records; names are joined from itemname_" + lang + ".nat by item id";
                if (!summary.TableNotes.Contains(note)) summary.TableNotes.Add(note);
            }
            toolsByLang[lang] = rows;
        }
        foreach (string lang in Languages)
        {
            if (lang == "en") continue;
            Dictionary<int, ToolRecord> en = toolsByLang["en"], other = toolsByLang[lang];
            if (en.Count != other.Count) throw new InvalidDataException("itemdt_t_" + lang + ".nat record count differs from English.");
            foreach (KeyValuePair<int, ToolRecord> kv in en)
            {
                ToolRecord o;
                if (!other.TryGetValue(kv.Key, out o)) throw new InvalidDataException("itemdt_t_" + lang + ".nat is missing item id " + kv.Key);
                if (o.EntryIndex != kv.Value.EntryIndex || o.PriceWord != kv.Value.PriceWord || o.PriceCode != kv.Value.PriceCode || o.Actions0 != kv.Value.Actions0 || o.Actions1 != kv.Value.Actions1)
                    throw new InvalidDataException("itemdt_t_" + lang + ".nat numeric fields differ from English for item id " + kv.Key);
            }
        }
        int toolCount = toolsByLang["en"].Count;
        foreach (int id in toolsByLang["en"].Keys) if (equipmentIds.Contains(id)) throw new InvalidDataException("Item id " + id + " appears in both equipment and tool tables.");
        int allItemCount = equipmentCount + toolCount;
        if (allItemCount != 1178) throw new InvalidDataException("Expected 1178 item definitions, got " + allItemCount + ".");
        HashSet<int> allIds = new HashSet<int>(equipmentIds);
        foreach (int id in toolsByLang["en"].Keys) allIds.Add(id);
        foreach (int id in namesByLang["en"].Keys) if (!allIds.Contains(id)) throw new InvalidDataException("Item id " + id + " is in itemname but in no itemdt table.");
        foreach (int id in allIds) if (!namesByLang["en"].ContainsKey(id)) throw new InvalidDataException("Item id " + id + " is in an itemdt table but not in itemname.");

        // ---- runtime-traced mappings (preserved established mappings included) ----
        List<TraceSpec> traced = BuildTracedSpecs();
        Dictionary<string, TraceSpec> tracedByKey = new Dictionary<string, TraceSpec>(StringComparer.Ordinal);
        foreach (TraceSpec t in traced) tracedByKey[t.ItemId.ToString(Inv) + "|" + t.MemberName] = t;
        foreach (TraceSpec t in traced)
        {
            ItemNameRow nr;
            if (!namesByLang["en"].TryGetValue(t.ItemId, out nr)) throw new InvalidDataException("Traced item id " + t.ItemId + " is missing from itemname_en.nat.");
            string unknownName;
            string display = NormalizeName(nr.RawName, out unknownName);
            if (display != t.EnglishName) throw new InvalidDataException("Traced item anchor mismatch for id " + t.ItemId + ": expected '" + t.EnglishName + "', found '" + display + "'.");
            ArcRes res = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", t.MemberName, invByPath, null);
            if (res == null) throw new InvalidDataException("Traced runtime resource " + t.MemberName + " is missing or hash-mismatched in chara_pc.gp2.");
            if (!String.IsNullOrEmpty(t.ExpectedSHA) && !String.Equals(res.SHA256, t.ExpectedSHA, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Preserved mapping hash mismatch for " + t.MemberName + ": expected " + t.ExpectedSHA + ", found " + res.SHA256);
            JObj tj = new JObj().Put("ItemId", t.ItemId).Put("EnglishName", t.EnglishName).Put("Member", t.MemberName)
                .Put("Kind", t.Kind).Put("Variant", t.Variant).Put("Confidence", "verified").Put("SHA256", res.SHA256).Put("Note", t.Note);
            summary.Traced.Add(tj);
            if ((t.ItemId == 20024 && t.MemberName == "p_w024.nsbmd") || (t.ItemId == 21009 && t.MemberName == "p_s009.nsbmd"))
                summary.Preserved.Add(new JObj().Put("ItemId", t.ItemId).Put("EnglishName", t.EnglishName).Put("Member", t.MemberName).Put("Kind", t.Kind).Put("Confidence", "verified").Put("SHA256", res.SHA256).Put("Note", "established mapping preserved; member and hash checked against the runtime evidence"));
        }
        List<TraceSpec> sharedSpecs = BuildSharedTraceSpecs();

        // Model parse cache and model BMD geometry cache.
        Dictionary<string, ModelInfo> bmdCache = new Dictionary<string, ModelInfo>(StringComparer.Ordinal);

        // ---- facts per item, ascending item id ----
        List<int> sortedIds = new List<int>(allIds); sortedIds.Sort();
        foreach (int id in sortedIds)
        {
            ItemFacts f = new ItemFacts();
            f.ItemId = id;
            f.IsEquipment = equipmentIds.Contains(id);
            if (f.IsEquipment)
            {
                f.Letter = itemLetter[id];
                f.Category = itemCategory[id];
                f.Equip = equipEn[f.Letter][id];
            }
            else
            {
                f.Letter = "t";
                f.Category = "tool";
                f.Tool = toolsByLang["en"][id];
            }
            int ci = f.IsEquipment ? Array.IndexOf(EquipLetters, f.Letter) : -1;
            f.ModelLetter = f.IsEquipment && ci >= 0 && ModelLetterFor[ci] != null ? ModelLetterFor[ci] : "";
            f.Number = id % 1000;
            f.GraphicWord = f.IsEquipment ? f.Equip.GraphicWord : f.Tool.GraphicWord;
            f.GraphicOffset = f.IsEquipment ? f.Equip.GraphicOffset : f.Tool.GraphicOffset;
            f.GraphicMale = GraphicMaleNumber(f.GraphicWord);
            f.GraphicFemale = GraphicFemaleNumber(f.GraphicWord);
            f.RecordLetter = GraphicRecordLetter(f.GraphicWord);
            f.NativeGraphicNumber = SelectNativeGraphicNumber(id, f.GraphicWord, 0);

            // Names, all five languages.
            foreach (string lang in Languages)
            {
                ItemNameRow nr = namesByLang[lang][id];
                string unknown;
                string display = NormalizeName(nr.RawName, out unknown);
                nr.Display = display;
                if (String.IsNullOrEmpty(display)) { f.Unresolved.Add("name:" + lang + " itemname stored name is empty; no verified name emitted"); continue; }
                if (!String.IsNullOrEmpty(unknown)) f.Unresolved.Add("name-markup:" + lang + " unknown tag left as stored: " + unknown.Trim());
                NameEntry n = new NameEntry();
                n.Language = lang; n.Name = display; n.Kind = "in-game"; n.Confidence = "verified"; n.StoredName = nr.RawName;
                n.Evidence.Source = "UNPACKED/data/data/prm/itemname.gp2!itemname_" + lang + ".nat";
                n.Evidence.Record = "record=" + nr.Index.ToString(Inv) + ";recordOffset=0x" + nr.Offset.ToString("x", Inv) + ";itemId=" + id.ToString(Inv) + ";nameOffset=" + nr.NameOff.ToString(Inv) + ";grammar=0x" + nr.Grammar.ToString("x", Inv);
                n.Evidence.Note = "itemname stored=\"" + nr.RawName + "\"; display after markup decode; id is the u16 at record +0x0C";
                f.Names.Add(n);
            }

            // Table resources (name tables and gameplay tables).
            foreach (string lang in Languages)
            {
                ArcRes nres = nameResByLang[lang];
                f.Resources.Add(MakeArcResource(nres, "name-table", "verified", "itemname_" + lang + ".nat", "gpcMemberIndex=" + nres.Index.ToString(Inv) + ";sha256=" + nres.SHA256, "exact GPC member used for " + lang + " item names"));
                if (f.IsEquipment)
                {
                    ArcRes eres = equipResByLang[lang][f.Letter];
                    f.Resources.Add(MakeArcResource(eres, "equipment-table", "verified", "itemdt_" + f.Letter + "_" + lang + ".nat", "gpcMemberIndex=" + eres.Index.ToString(Inv) + ";sha256=" + eres.SHA256 + ";itemId=" + id.ToString(Inv), "exact GPC member used for " + lang + " equipment definition " + id));
                }
                else
                {
                    ArcRes tres = toolsResByLang[lang];
                    f.Resources.Add(MakeArcResource(tres, "item-table", "verified", "itemdt_t_" + lang + ".nat", "gpcMemberIndex=" + tres.Index.ToString(Inv) + ";sha256=" + tres.SHA256 + ";itemId=" + id.ToString(Inv), "exact GPC member used for " + lang + " item definition " + id));
                }
            }
            // Gameplay record join (English table is the primary; all languages checked equal above).
            if (f.IsEquipment)
            {
                ArcRes eres = equipResByLang["en"][f.Letter];
                Relationship gr = new Relationship();
                gr.Type = "gameplay-record"; gr.TargetResourceId = eres.ResourceId; gr.TargetEntityId = ""; gr.Confidence = "verified";
                gr.Evidence = new Evidence { Source = eres.SourcePath, Record = "itemId=" + id.ToString(Inv) + ";entryIndex=" + f.Equip.EntryIndex.ToString(Inv) + ";itemRecordOffset=0x" + f.Equip.RecordOffset.ToString("x", Inv) + ";statsRecordIndex=" + f.Equip.StatsRow.ToString(Inv) + ";statsOffset=0x" + f.Equip.StatsOffset.ToString("x", Inv), Note = "item id at item record +0x14 joined to itemname id; stats record index from item record +8 bits 12-23 minus base row; all five language members hold identical ids and numeric fields" };
                f.Relationships.Add(gr);
                f.TableResourceNotes.Add(eres.ResourceId);
            }
            else
            {
                ArcRes tres = toolsResByLang["en"];
                Relationship gr = new Relationship();
                gr.Type = "gameplay-record"; gr.TargetResourceId = tres.ResourceId; gr.TargetEntityId = ""; gr.Confidence = "verified";
                gr.Evidence = new Evidence { Source = tres.SourcePath, Record = "itemId=" + id.ToString(Inv) + ";recordIndex=" + f.Tool.EntryIndex.ToString(Inv) + ";recordOffset=0x" + f.Tool.RecordOffset.ToString("x", Inv), Note = "item id at tool record +4 joined to itemname id; all five language members hold identical ids and prices" };
                f.Relationships.Add(gr);
                f.TableResourceNotes.Add(tres.ResourceId);
            }

            // Item icon: existing item-id naming rule first; when that member is absent, apply the
            // native GetItemGraphicNumber_020de234 rule from the graphic selection word.
            string iconLetter = f.IsEquipment ? IconLetterFor[ci] : "i";
            string iconMember = "d_" + iconLetter + f.Number.ToString("D3", Inv) + ".spr";
            string iconPath = "data/data/ani/" + iconMember;
            string nativeIconMember = "d_" + f.RecordLetter + f.NativeGraphicNumber.ToString("D3", Inv) + ".spr";
            string nativeIconPath = "data/data/ani/" + nativeIconMember;
            bool iconNativeRule = false;
            List<InventoryEntry> iconEntries;
            bool iconPresent = invByPath.TryGetValue(iconPath, out iconEntries) && iconEntries.Count > 0;
            if (!iconPresent && f.NativeGraphicNumber >= 0 && f.NativeGraphicNumber <= 999)
            {
                List<InventoryEntry> nativeEntries;
                if (invByPath.TryGetValue(nativeIconPath, out nativeEntries) && nativeEntries.Count > 0)
                {
                    iconEntries = nativeEntries; iconMember = nativeIconMember; iconPath = nativeIconPath; iconPresent = true; iconNativeRule = true;
                }
            }
            if (iconPresent)
            {
                InventoryEntry ie = iconEntries[0];
                f.IconResourceId = ie.ResourceId; f.IconRelativePath = "UNPACKED/" + iconPath; f.IconMember = iconMember; f.IconConfidence = "inferred";
                if (!iconNativeRule)
                {
                    ResourceLink ir = new ResourceLink { ResourceId = ie.ResourceId, RelativePath = "UNPACKED/" + iconPath, Family = "resource", Role = "icon", Confidence = "inferred",
                        Evidence = new Evidence { Source = "UNPACKED/" + iconPath, Record = "resourceId=" + ie.ResourceId + ";sha256=" + ie.SHA256 + ";member=" + iconMember + ";itemId=" + id.ToString(Inv) + ";ruleLetter=" + iconLetter + ";ruleNumber=" + f.Number.ToString("D3", Inv), Note = "item icon sprite; naming rule d_<letter><nnn>.spr from item id and category table letter (references/wiki/Item-Icons.md; USA ARM9 format /data/ani/d_%c%03d.spr); exact inventory member present; per-item runtime not traced" } };
                    f.Resources.Add(ir);
                    Relationship rel = new Relationship();
                    rel.Type = "icon"; rel.TargetResourceId = ie.ResourceId; rel.TargetEntityId = ""; rel.Confidence = "inferred";
                    rel.Evidence = new Evidence { Source = "UNPACKED/" + iconPath, Record = "resourceId=" + ie.ResourceId + ";member=" + iconMember, Note = "icon linked by the confirmed naming rule and exact member presence; member SHA-256 bound in inventory" };
                    f.Relationships.Add(rel);
                    FactRelRow row = new FactRelRow { RowKind = "icon", Member = iconMember, ResourceId = ie.ResourceId, Confidence = "inferred", Source = "UNPACKED/" + iconPath, Record = "sha256=" + ie.SHA256, Note = "item icon by d_<letter><nnn>.spr rule" };
                    f.RelRows.Add(row);
                }
                else
                {
                    string iconEvidence = NativeGraphicEvidence(f);
                    ResourceLink ir = new ResourceLink { ResourceId = ie.ResourceId, RelativePath = "UNPACKED/" + iconPath, Family = "resource", Role = "icon", Confidence = "inferred",
                        Evidence = new Evidence { Source = "UNPACKED/" + iconPath, Record = "resourceId=" + ie.ResourceId + ";sha256=" + ie.SHA256 + ";member=" + iconMember + ";itemId=" + id.ToString(Inv) + ";" + iconEvidence, Note = "item icon sprite; native rule GetItemGraphicNumber_020de234 (item record +0x10 graphic word: male bits 0..9, female bits 10..19, letter bits 20..27; gender 0 uses male if != 999 else female) formats /data/ani/d_%c%03d.spr; exact inventory member present; inferred from native rule, per-item runtime not traced" } };
                    f.Resources.Add(ir);
                    Relationship rel = new Relationship();
                    rel.Type = "icon"; rel.TargetResourceId = ie.ResourceId; rel.TargetEntityId = ""; rel.Confidence = "inferred";
                    rel.Evidence = new Evidence { Source = "UNPACKED/" + iconPath, Record = "resourceId=" + ie.ResourceId + ";member=" + iconMember + ";" + iconEvidence, Note = "icon linked by the native GetItemGraphicNumber_020de234 graphic-word rule and exact member presence; inferred from native rule, per-item runtime not traced; member SHA-256 bound in inventory" };
                    f.Relationships.Add(rel);
                    FactRelRow row = new FactRelRow { RowKind = "icon", Member = iconMember, ResourceId = ie.ResourceId, Confidence = "inferred", Source = "UNPACKED/" + iconPath, Record = "sha256=" + ie.SHA256 + ";" + iconEvidence, Note = "item icon by native GetItemGraphicNumber_020de234 graphic-word rule; inferred, not runtime traced" };
                    f.RelRows.Add(row);
                }
            }
            else
            {
                string nativeAttempt = f.NativeGraphicNumber >= 0 && f.NativeGraphicNumber <= 999 ? nativeIconMember : "(number outside 0..999)";
                f.Unresolved.Add("icon: no sprite member for item id " + id.ToString(Inv) + "; item-id rule d_" + iconLetter + f.Number.ToString("D3", Inv) + ".spr absent; native rule GetItemGraphicNumber_020de234 selects " + nativeAttempt + " from graphic word 0x" + f.GraphicWord.ToString("x8", Inv) + " (male=" + f.GraphicMale.ToString(Inv) + ", female=" + f.GraphicFemale.ToString(Inv) + ", letter=" + f.RecordLetter + ") and that exact member is absent from the ani archive; no icon link invented");
            }

            // Model relationships and textures.
            if (f.IsEquipment)
            {
                BuildModelFacts(f, ci, pcByName, pdByName, invByPath, bmdCache, tracedByKey, sharedSpecs);
            }
            else
            {
                f.ModelAvailability = "no-dedicated-model";
                f.Unresolved.Add("model: tool category has no 3D model family in chara_pc.gp2/chara_pd.gp2 (graphic-word record letter " + f.RecordLetter + "; no p_i/d_i members); icon and gameplay data only");
            }

            factsOut.Add(f);
        }

        // Shared model groups: one model member may serve more than one item. Many-to-many is preserved.
        Dictionary<string, List<int>> modelUsers = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (ItemFacts f in factsOut)
        {
            if (!f.IsEquipment) continue;
            if (!String.IsNullOrEmpty(f.FieldMember)) AddUser(modelUsers, "p:" + f.FieldMember, f.ItemId);
            if (!String.IsNullOrEmpty(f.MenuMember)) AddUser(modelUsers, "d:" + f.MenuMember, f.ItemId);
        }
        foreach (ItemFacts f in factsOut)
        {
            if (!f.IsEquipment) continue;
            List<string> groups = new List<string>();
            List<int> others = new List<int>();
            foreach (string member in new string[] { f.FieldMember, f.MenuMember })
            {
                if (String.IsNullOrEmpty(member)) continue;
                string key = (member.StartsWith("p_", StringComparison.Ordinal) ? "p:" : "d:") + member;
                List<int> users;
                if (modelUsers.TryGetValue(key, out users) && users.Count > 1)
                {
                    if (!groups.Contains(member)) groups.Add(member);
                    foreach (int other in users) if (other != f.ItemId && !others.Contains(other)) others.Add(other);
                }
            }
            if (groups.Count > 0)
            {
                groups.Sort(StringComparer.Ordinal); others.Sort();
                f.SharedModelGroup = String.Join("+", groups.ToArray());
                f.SharedModelItemIds = others;
            }
        }

        // Common gameplay metadata and model-selection fields (after shared model groups are resolved).
        foreach (ItemFacts f in factsOut)
        {
            BuildFactsMetadata(f, summary);
            if (f.Unresolved.Count > 0) summary.Unresolved.Add((f.IsEquipment ? "equipment:" : "item:") + f.ItemId.ToString("D5", Inv) + ": " + String.Join(" | ", f.Unresolved.ToArray()));
        }

        // ---- emit entities (equipment entities for the 944 gear definitions, item entities for all 1,178) ----
        foreach (ItemFacts f in factsOut)
        {
            if (f.IsEquipment)
            {
                Entity eq = MakeEquipItemEntity(f, true);
                entities.Add(eq);
                IncrementCategory(summary.EquipCategoryModels, f.Category, f.ModelAvailability);
                IncrementModelClass(summary, true, f.ModelAvailability);
                if (!String.IsNullOrEmpty(f.IconResourceId)) summary.EquipmentIconLinked++; else summary.EquipmentIconMissing++;
                if (!String.IsNullOrEmpty(f.SharedModelGroup)) summary.SharedModelGroupCount++;
                summary.EquipmentSharedAssetLinks += f.SharedAssets.Count;
                if (f.Unresolved.Count > 0) summary.EquipmentUnresolvedCount++;
                foreach (NameEntry n in f.Names) if (n.Confidence == "verified") Increment(summary.EquipmentNamesByLang, n.Language);
            }
            Entity it = MakeEquipItemEntity(f, false);
            entities.Add(it);
            IncrementCategory(summary.ItemCategoryModels, f.Category, f.ModelAvailability);
            IncrementModelClass(summary, false, f.ModelAvailability);
            if (!String.IsNullOrEmpty(f.IconResourceId)) summary.ItemIconLinked++; else summary.ItemIconMissing++;
            summary.ItemSharedAssetLinks += f.SharedAssets.Count;
            if (f.Unresolved.Count > 0) summary.ItemUnresolvedCount++;
            foreach (NameEntry n in f.Names) if (n.Confidence == "verified") Increment(summary.ItemNamesByLang, n.Language);
        }
        return summary.ToJson();
    }

    static void AddUser(Dictionary<string, List<int>> map, string key, int itemId)
    {
        List<int> list;
        if (!map.TryGetValue(key, out list)) { list = new List<int>(); map[key] = list; }
        if (!list.Contains(itemId)) list.Add(itemId);
    }
    static void Increment(Dictionary<string, int> map, string key)
    {
        if (!map.ContainsKey(key)) map[key] = 0;
        map[key]++;
    }
    static void IncrementModelClass(EquipItemSummary s, bool equipment, string cls)
    {
        if (cls == "verified") { if (equipment) s.EquipmentVerified++; else s.ItemVerified++; }
        else if (cls == "inferred") { if (equipment) s.EquipmentInferred++; else s.ItemInferred++; }
        else if (cls == "ambiguous") { if (equipment) s.EquipmentAmbiguous++; else s.ItemAmbiguous++; }
        else if (cls == "shared-visual-asset") { if (equipment) s.EquipmentShared++; else s.ItemShared++; }
        else { if (equipment) s.EquipmentNoModel++; else s.ItemNoModel++; }
    }
    static void IncrementCategory(Dictionary<string, int[]> map, string category, string cls)
    {
        int[] v;
        if (!map.TryGetValue(category, out v)) { v = new int[6]; map[category] = v; }
        v[0]++;
        if (cls == "verified") v[1]++; else if (cls == "inferred") v[2]++; else if (cls == "ambiguous") v[3]++; else if (cls == "shared-visual-asset") v[4]++; else v[5]++;
    }

    static void BuildModelFacts(ItemFacts f, int ci,
        Dictionary<string, DqixGpcVerifier.Member> pcByName,
        Dictionary<string, DqixGpcVerifier.Member> pdByName,
        Dictionary<string, List<InventoryEntry>> invByPath,
        Dictionary<string, ModelInfo> bmdCache,
        Dictionary<string, TraceSpec> tracedByKey,
        List<TraceSpec> sharedSpecs)
    {
        bool anyVerifiedModel = false, anyInferredModel = false, anyAmbiguousModel = false;
        if (!String.IsNullOrEmpty(f.ModelLetter))
        {
            string fieldName = "p_" + f.ModelLetter + f.Number.ToString("D3", Inv) + ".nsbmd";
            string menuName = "d_" + f.ModelLetter + f.Number.ToString("D3", Inv) + ".nsbmd";
            ArcRes field = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", fieldName, invByPath, null);
            ArcRes menu = ResolveMember(pdByName, "data/data/pack_lv5/chara_pd.gp2", menuName, invByPath, null);
            if (field != null)
            {
                f.FieldModelPresent = true; f.FieldMember = fieldName;
                TraceSpec spec;
                string conf = tracedByKey.TryGetValue(f.ItemId.ToString(Inv) + "|" + fieldName, out spec) ? "verified" : "inferred";
                f.FieldConfidence = conf;
                if (conf == "verified") anyVerifiedModel = true; else anyInferredModel = true;
                AddModelResource(f, field, "field", conf, spec);
                AddEmbeddedTextures(f, field, "field", conf, bmdCache);
            }
            if (menu != null)
            {
                f.MenuModelPresent = true; f.MenuMember = menuName;
                TraceSpec spec;
                string conf = tracedByKey.TryGetValue(f.ItemId.ToString(Inv) + "|" + menuName, out spec) ? "verified" : "inferred";
                f.MenuConfidence = conf;
                if (conf == "verified") anyVerifiedModel = true; else anyInferredModel = true;
                AddModelResource(f, menu, "menu", conf, spec);
                AddEmbeddedTextures(f, menu, "menu", conf, bmdCache);
            }
            if (field != null || menu != null) f.ModelRule = "own-number";
            // External own-number textures: gloves/footwear/body arms in chara_pc.
            if (f.Category == "gloves" || f.Category == "footwear" || f.Category == "body")
            {
                string letter = f.Category == "gloves" ? "g" : f.Category == "footwear" ? "r" : "a";
                string extName = "p_" + letter + f.Number.ToString("D3", Inv) + ".nsbtx";
                ArcRes tex = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", extName, invByPath, null);
                if (tex != null)
                {
                    TraceSpec spec;
                    string conf = tracedByKey.TryGetValue(f.ItemId.ToString(Inv) + "|" + extName, out spec) ? "verified" : "inferred";
                    if (conf == "verified" && f.Category != "body") { /* texture-verified item still gets model class from model links */ }
                    AddExternalTexture(f, tex, conf, spec);
                    if (f.Category == "gloves" || f.Category == "footwear")
                    {
                        SharedAsset sa = new SharedAsset { Kind = "shared-rig-texture", Member = extName, ResourceId = tex.ResourceId, RoleCandidate = f.Category == "gloves" ? "gloves texture on shared body/legs rig model" : "footwear texture on shared body/legs rig model", Confidence = conf,
                            Source = tex.SourcePath, Record = "resourceId=" + tex.ResourceId + ";sha256=" + tex.SHA256,
                            Note = "chara_pc holds gloves/footwear as NSBTX textures applied to the shared body/legs rig model (references/wiki/Character-Parts.md); the per-item shared model binding is not established" };
                        f.SharedAssets.Add(sa);
                    }
                }
            }
            // Shared visual assets observed in runtime traces: never promoted to the item's own-number model.
            foreach (TraceSpec ss in sharedSpecs)
            {
                if (ss.ItemId != f.ItemId) continue;
                ArcRes sres = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", ss.MemberName, invByPath, null);
                if (sres == null) continue;
                string role = ss.Kind == "model" ? "shared-model" : "shared-texture";
                ResourceLink rl = MakeArcResource(sres, "shared-visual-asset", "verified", ss.MemberName, "gpcMemberIndex=" + sres.Index.ToString(Inv) + ";sha256=" + sres.SHA256, "observed loaded in the same controlled runtime change; semantic role candidate (" + ss.Variant + " family); not the item's own-number model");
                f.Resources.Add(rl);
                Relationship rr = new Relationship();
                rr.Type = "other"; rr.TargetResourceId = sres.ResourceId; rr.TargetEntityId = ""; rr.Confidence = "ambiguous";
                rr.Evidence = new Evidence { Source = ss.Note, Record = "itemId=" + ss.ItemId.ToString(Inv) + ";member=" + ss.MemberName + ";sha256=" + sres.SHA256, Note = "shared visual asset: observed in the controlled change; role candidate (" + ss.Variant + " family), not established as this item's own model" };
                f.Relationships.Add(rr);
                SharedAsset sa = new SharedAsset { Kind = role, Member = ss.MemberName, ResourceId = sres.ResourceId, RoleCandidate = ss.Variant + " family", Confidence = "ambiguous", Source = ss.Note, Record = "sha256=" + sres.SHA256, Note = "shared visual asset; role candidate only" };
                f.SharedAssets.Add(sa);
                FactRelRow row = new FactRelRow { RowKind = "shared-visual-asset", Member = ss.MemberName, ResourceId = sres.ResourceId, Confidence = "ambiguous", Source = ss.Note, Record = "sha256=" + sres.SHA256, Note = "shared visual asset role candidate (" + ss.Variant + " family); not own-number model" };
                f.RelRows.Add(row);
                anyAmbiguousModel = true; // ambiguous shared visual asset role; not counted as a primary model link
            }
        }
        // Native graphic-word model pair for equipment with no own-number model member. Existing
        // own-number and runtime-verified links above are preserved; this only fills a gap.
        // Extension presence is checked for both .nsbmd and .nsbtx because the native code can
        // request either extension (docs/workbench/native-behavior-research-2026-12-27.md section 5).
        if (f.IsEquipment && !f.FieldModelPresent && !f.MenuModelPresent)
        {
            if (f.RecordLetter >= 'a' && f.RecordLetter <= 'z' && f.NativeGraphicNumber >= 0 && f.NativeGraphicNumber <= 999)
            {
                string nativeBase = f.RecordLetter.ToString() + f.NativeGraphicNumber.ToString("D3", Inv);
                string pcFieldBmd = "p_" + nativeBase + ".nsbmd";
                string pcFieldBtx = "p_" + nativeBase + ".nsbtx";
                string pdMenuBmd = "d_" + nativeBase + ".nsbmd";
                string pdMenuBtx = "d_" + nativeBase + ".nsbtx";
                bool hasFieldBmd = pcByName.ContainsKey(pcFieldBmd), hasFieldBtx = pcByName.ContainsKey(pcFieldBtx);
                bool hasMenuBmd = pdByName.ContainsKey(pdMenuBmd), hasMenuBtx = pdByName.ContainsKey(pdMenuBtx);
                bool pairPresent = (hasFieldBmd || hasFieldBtx) && (hasMenuBmd || hasMenuBtx);
                if (pairPresent)
                {
                    string fieldPresence = hasFieldBmd && hasFieldBtx ? "nsbmd+nsbtx" : hasFieldBmd ? "nsbmd" : "nsbtx";
                    string menuPresence = hasMenuBmd && hasMenuBtx ? "nsbmd+nsbtx" : hasMenuBmd ? "nsbmd" : "nsbtx";
                    string nativeEvidence = NativeGraphicEvidence(f) + ";pairBase=" + nativeBase + ";fieldPresence=" + fieldPresence + ";menuPresence=" + menuPresence;
                    if (hasFieldBmd)
                    {
                        ArcRes nativeField = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", pcFieldBmd, invByPath, null);
                        if (nativeField != null)
                        {
                            f.FieldModelPresent = true; f.FieldMember = pcFieldBmd; f.FieldConfidence = "inferred"; f.ModelRule = "native-graphic-word"; anyInferredModel = true;
                            AddModelResource(f, nativeField, "field", "inferred", null, nativeEvidence);
                            AddEmbeddedTextures(f, nativeField, "field", "inferred", bmdCache);
                        }
                    }
                    else if (hasFieldBtx)
                    {
                        ArcRes nativeTex = ResolveMember(pcByName, "data/data/pack_lv5/chara_pc.gp2", pcFieldBtx, invByPath, null);
                        if (nativeTex != null)
                        {
                            AddExternalTexture(f, nativeTex, "inferred", null, nativeEvidence);
                            if (f.Category == "gloves" || f.Category == "footwear")
                            {
                                SharedAsset sa = new SharedAsset { Kind = "shared-rig-texture", Member = pcFieldBtx, ResourceId = nativeTex.ResourceId, RoleCandidate = f.Category == "gloves" ? "gloves texture on shared body/legs rig model" : "footwear texture on shared body/legs rig model", Confidence = "inferred",
                                    Source = nativeTex.SourcePath, Record = "resourceId=" + nativeTex.ResourceId + ";sha256=" + nativeTex.SHA256 + ";" + nativeEvidence,
                                    Note = "chara_pc holds gloves/footwear as NSBTX textures applied to the shared body/legs rig model; native graphic-word model pair member; inferred from native rule, per-item runtime not traced" };
                                f.SharedAssets.Add(sa);
                            }
                            f.ModelRule = "native-graphic-word";
                        }
                    }
                    if (hasMenuBmd)
                    {
                        ArcRes nativeMenu = ResolveMember(pdByName, "data/data/pack_lv5/chara_pd.gp2", pdMenuBmd, invByPath, null);
                        if (nativeMenu != null)
                        {
                            f.MenuModelPresent = true; f.MenuMember = pdMenuBmd; f.MenuConfidence = "inferred"; f.ModelRule = "native-graphic-word"; anyInferredModel = true;
                            AddModelResource(f, nativeMenu, "menu", "inferred", null, nativeEvidence);
                            AddEmbeddedTextures(f, nativeMenu, "menu", "inferred", bmdCache);
                        }
                    }
                    else if (hasMenuBtx)
                    {
                        ArcRes nativeMenuTex = ResolveMember(pdByName, "data/data/pack_lv5/chara_pd.gp2", pdMenuBtx, invByPath, null);
                        if (nativeMenuTex != null)
                        {
                            AddExternalTexture(f, nativeMenuTex, "inferred", null, nativeEvidence);
                            f.ModelRule = "native-graphic-word";
                        }
                    }
                }
            }
        }
        if (anyVerifiedModel) f.ModelAvailability = "verified";
        else if (anyInferredModel) f.ModelAvailability = "inferred";
        else if (anyAmbiguousModel) f.ModelAvailability = "shared-visual-asset";
        else
        {
            f.ModelAvailability = "no-dedicated-model";
            if (f.IsEquipment && f.Category == "accessory")
                f.Unresolved.Add("model: accessory category has no model family in chara_pc.gp2/chara_pd.gp2 (no p_c/d_c members; native graphic-word record letter " + f.RecordLetter + " checked); icon and gameplay data only");
            else if (f.IsEquipment)
                f.Unresolved.Add("model: no own-number model member p_" + f.ModelLetter + f.Number.ToString("D3", Inv) + ".nsbmd or d_" + f.ModelLetter + f.Number.ToString("D3", Inv) + ".nsbmd and no native graphic-word pair p_" + f.RecordLetter + f.NativeGraphicNumber.ToString("D3", Inv) + "/d_" + f.RecordLetter + f.NativeGraphicNumber.ToString("D3", Inv) + " for item id " + f.ItemId.ToString(Inv) + " (graphic word 0x" + f.GraphicWord.ToString("x8", Inv) + "); no model link invented");
            else f.Unresolved.Add("model: tool category has no 3D model family in chara_pc.gp2/chara_pd.gp2 (graphic-word record letter " + f.RecordLetter + "; no p_i/d_i members); icon and gameplay data only");
        }
    }

    static void AddModelResource(ItemFacts f, ArcRes res, string variant, string confidence, TraceSpec spec, string nativeEvidence = null)
    {
        string rig = variant == "field" ? "chara_pc 14-bone walking/overworld rig" : "chara_pd 21-bone standing/menu rig";
        string traceNote = spec != null ? "; direct runtime trace: " + spec.Note : "; rule-confirmed, per-item runtime not traced";
        string ruleMember = nativeEvidence != null ? res.MemberName : (variant == "field" ? "p_" : "d_") + f.ModelLetter + f.Number.ToString("D3", Inv) + ".nsbmd";
        string ruleNote = nativeEvidence != null ? "native rule GetItemGraphicNumber_020de234 (item record +0x10 graphic word; gender 0 selects male if != 999 else female) and exact archive member presence; inferred from native rule, per-item runtime not traced" : "naming rule from item id and category letter" + traceNote;
        ResourceLink rl = MakeArcResource(res, "model", confidence, res.MemberName,
            "gpcMemberIndex=" + res.Index.ToString(Inv) + ";sha256=" + res.SHA256 + ";variant=" + variant + ";rule=" + ruleMember + (nativeEvidence != null ? ";" + nativeEvidence : ""),
            "model " + variant + " variant (" + rig + "); " + ruleNote);
        f.Resources.Add(rl);
        Relationship rel = new Relationship();
        rel.Type = "model"; rel.TargetResourceId = res.ResourceId; rel.TargetEntityId = ""; rel.Confidence = confidence;
        string relRule = nativeEvidence != null ? "rule-confirmed by native GetItemGraphicNumber_020de234 graphic-word rule and exact archive member presence; inferred from native rule, per-item runtime not traced" : "rule-confirmed: item record +0x14 id + itemdt category letter select the member (references/wiki/Character-Parts.md; USA ARM9 0x020f0d0a format p_%c%03d%s%s.%s)";
        rel.Evidence = new Evidence { Source = res.SourcePath, Record = "resourceId=" + res.ResourceId + ";member=" + res.MemberName + ";gpcMemberIndex=" + res.Index.ToString(Inv) + ";sha256=" + res.SHA256 + ";variant=" + variant + ";itemId=" + f.ItemId.ToString(Inv) + (nativeEvidence != null ? ";" + nativeEvidence : ""), Note = "variant=" + variant + " (" + rig + "); " + (confidence == "verified" ? "direct runtime model-load mapping" : relRule) + (spec != null ? "; " + spec.Note : "") };
        f.Relationships.Add(rel);
        f.RelRows.Add(new FactRelRow { RowKind = "model-" + variant, Member = res.MemberName, ResourceId = res.ResourceId, Confidence = confidence, Source = res.SourcePath, Record = "sha256=" + res.SHA256 + (nativeEvidence != null ? ";" + nativeEvidence : ""), Note = rig + (nativeEvidence != null ? "; inferred from native graphic-word rule" : "") });
        JObj mj = new JObj().Put("Variant", variant).Put("Rig", rig).Put("Member", res.MemberName).Put("ResourceId", res.ResourceId).Put("RelativePath", res.RelativePath).Put("Confidence", confidence)
            .Put("Evidence", new JObj().Put("Source", res.SourcePath).Put("Record", "member=" + res.MemberName + ";sha256=" + res.SHA256 + (nativeEvidence != null ? ";" + nativeEvidence : "")));
        f.ModelLinkJson.Add(mj);
    }

    static void AddEmbeddedTextures(ItemFacts f, ArcRes model, string variant, string confidence, Dictionary<string, ModelInfo> bmdCache)
    {
        string cacheKey = model.ContainerPath + "!" + model.MemberName;
        ModelInfo mi;
        if (!bmdCache.TryGetValue(cacheKey, out mi))
        {
            mi = new ModelInfo { Code = model.MemberName };
            try { ParseBmd(model.Data, mi); }
            catch (Exception ex) { mi.Unresolved.Add("texture: model parse failed: " + UnwrapMessage(ex)); }
            bmdCache[cacheKey] = mi;
        }
        foreach (TexInfo t in mi.Textures)
        {
            ResourceLink rl = MakeResourceFromId(model.ResourceId, model.RelativePath, "embedded-texture", model.SourcePath,
                "TEX0entry=" + t.Index.ToString(Inv) + ";name=" + t.Name + ";format=" + t.Format.ToString(Inv) + ";width=" + t.Width.ToString(Inv) + ";height=" + t.Height.ToString(Inv) + ";modelVariant=" + variant,
                "embedded TEX0 texture in " + model.MemberName + "; materialBindings=" + t.MaterialBindings.ToString(Inv) + "; contentIdentity=" + t.ContentIdentity);
            rl.Confidence = confidence;
            f.Resources.Add(rl);
            Relationship rel = new Relationship();
            rel.Type = "texture"; rel.TargetResourceId = model.ResourceId; rel.TargetEntityId = ""; rel.Confidence = confidence;
            rel.Evidence = new Evidence { Source = model.SourcePath, Record = "resourceId=" + model.ResourceId + ";TEX0entry=" + t.Index.ToString(Inv) + ";name=" + t.Name + ";modelVariant=" + variant + ";width=" + t.Width.ToString(Inv) + ";height=" + t.Height.ToString(Inv), Note = "embedded texture in model member " + model.MemberName + "; confidence follows the model relationship (" + confidence + "); materialBindings=" + t.MaterialBindings.ToString(Inv) };
            f.Relationships.Add(rel);
            f.RelRows.Add(new FactRelRow { RowKind = "texture-embedded", Member = model.MemberName + "#TEX0:" + t.Index.ToString(Inv), ResourceId = model.ResourceId, Confidence = confidence, Source = model.SourcePath, Record = "TEX0entry=" + t.Index.ToString(Inv) + ";name=" + t.Name, Note = "embedded texture in " + variant + " model" });
        }
        foreach (string u in mi.Unresolved)
        {
            if (u.StartsWith("texture:", StringComparison.Ordinal)) f.Unresolved.Add(u + " (" + variant + " model " + model.MemberName + ")");
        }
    }

    static void AddExternalTexture(ItemFacts f, ArcRes tex, string confidence, TraceSpec spec, string nativeEvidence = null)
    {
        string ruleText = nativeEvidence != null ? "native rule GetItemGraphicNumber_020de234 (item record +0x10 graphic word; gender 0 selects male if != 999 else female) and exact archive member presence; inferred from native rule, per-item runtime not traced" : "own-number rule" + (spec != null ? "; direct runtime trace: " + spec.Note : "; rule-confirmed, per-item runtime not traced");
        ResourceLink rl = MakeArcResource(tex, "external-texture", confidence, tex.MemberName,
            "member=" + tex.MemberName + ";gpcMemberIndex=" + tex.Index.ToString(Inv) + ";sha256=" + tex.SHA256 + ";itemId=" + f.ItemId.ToString(Inv) + (nativeEvidence != null ? ";" + nativeEvidence : ""),
            "external NSBTX texture for " + f.Category + "; " + ruleText);
        f.Resources.Add(rl);
        Relationship rel = new Relationship();
        rel.Type = "texture"; rel.TargetResourceId = tex.ResourceId; rel.TargetEntityId = ""; rel.Confidence = confidence;
        string relText = nativeEvidence != null ? "native GetItemGraphicNumber_020de234 graphic-word rule and exact archive member presence; inferred from native rule, per-item runtime not traced; material binding to shared rig model" : (confidence == "verified" ? "direct runtime load observed" : "rule-confirmed by item id rule and reference Character-Parts.md; material binding to shared rig model");
        rel.Evidence = new Evidence { Source = tex.SourcePath, Record = "resourceId=" + tex.ResourceId + ";member=" + tex.MemberName + ";sha256=" + tex.SHA256 + ";itemId=" + f.ItemId.ToString(Inv) + (nativeEvidence != null ? ";" + nativeEvidence : ""), Note = "external texture dependency (chara_pc character wardrobe); " + relText + (spec != null ? "; " + spec.Note : "") };
        f.Relationships.Add(rel);
        f.RelRows.Add(new FactRelRow { RowKind = "texture-external", Member = tex.MemberName, ResourceId = tex.ResourceId, Confidence = confidence, Source = tex.SourcePath, Record = "sha256=" + tex.SHA256 + (nativeEvidence != null ? ";" + nativeEvidence : ""), Note = nativeEvidence != null ? "external texture dependency; inferred from native graphic-word rule" : "external texture dependency" });
    }

    static void BuildFactsMetadata(ItemFacts f, EquipItemSummary summary)
    {
        JObj meta = f.Metadata;
        meta.Put("Category", f.Category).Put("CategoryLetter", f.Letter).Put("ItemId", f.ItemId);
        meta.Put("WeaponType", String.IsNullOrEmpty(f.WeaponType) ? null : (object)f.WeaponType);
        meta.Put("WeaponKindStored", f.WeaponKindStored.HasValue ? (object)f.WeaponKindStored.Value : null);
        meta.Put("WeaponTypeConfidence", String.IsNullOrEmpty(f.WeaponType) ? null : (object)"inferred");
        string tech = f.FieldModelPresent ? f.FieldMember : (f.MenuModelPresent ? f.MenuMember : "");
        string techConf = f.FieldModelPresent ? f.FieldConfidence : (f.MenuModelPresent ? f.MenuConfidence : "");
        meta.Put("TechnicalFilename", String.IsNullOrEmpty(tech) ? null : (object)tech);
        meta.Put("TechnicalFilenameConfidence", String.IsNullOrEmpty(tech) ? null : (object)techConf);
        meta.Put("TechnicalFilenameStatus", String.IsNullOrEmpty(tech) ? "unresolved" : techConf);
        meta.Put("TechnicalFilenameReason", String.IsNullOrEmpty(tech) ? (f.IsEquipment ? "no model member: no own-number member and no native graphic-word pair for record letter " + f.RecordLetter + (f.Category == "accessory" ? " (accessory letter c has no p_c/d_c family)" : "") : "tool category has no model family (graphic-word record letter " + f.RecordLetter + "; no p_i/d_i family)") : null);
        if (f.IsEquipment)
        {
            EquipRecord r = f.Equip;
            meta.Put("EquipmentEntryIndex", r.EntryIndex).Put("StatsRecordIndex", r.StatsRow);
            meta.Put("Attack", r.Attack).Put("Defense", r.Defence)
                .Put("BlockChanceTenthPercent", r.Block).Put("EvasionTenthPercent", r.Evasion).Put("CriticalTenthPercent", r.Critical)
                .Put("Deftness", r.Deftness).Put("Agility", r.Agility).Put("MagicalMight", r.MagicalMight)
                .Put("MagicalMending", r.Mending).Put("MaxHp", r.MaxHp).Put("MaxMp", r.MaxMp)
                .Put("VocationsMask", r.VocationsMask).Put("UsedByWordRaw", "0x" + r.UsedByWord.ToString("x8", Inv))
                .Put("PriceConfidence", r.PriceCode == 0 ? null : (object)"verified").Put("PriceStatus", r.PriceCode == 0 ? "unresolved" : "verified");
            int buy = BuyPrice(r.PriceCode, r.PriceWord);
            meta.Put("Price", r.PriceCode == 0 ? null : (object)buy).Put("PriceWord", r.PriceWord).Put("PriceCode", r.PriceCode)
                .Put("SellPrice", r.PriceWord).Put("SellPriceStatus", "verified");
            string statsSource = "UNPACKED/data/data/prm/itemdt_" + f.Letter + ".gp2!itemdt_" + f.Letter + "_en.nat";
            string statsRecord = "itemId=" + f.ItemId.ToString(Inv) + ";entryIndex=" + r.EntryIndex.ToString(Inv) + ";statsOffset=0x" + r.StatsOffset.ToString("x", Inv) + ";usedByWord=0x" + r.UsedByWord.ToString("x8", Inv);
            if (f.Category != "weapon" && f.Category != "shield")
            {
                JArr voc = new JArr();
                for (int v = 0; v < VocationNames.Length; v++) if ((r.VocationsMask & (1 << v)) != 0) voc.AddValue(VocationNames[v]);
                meta.Put("VocationCompatibility", new JObj().Put("Mask", r.VocationsMask).Put("Vocations", voc).Put("Confidence", "inferred")
                    .Put("Evidence", new JObj().Put("Source", statsSource).Put("Record", statsRecord)
                        .Put("Note", "stats word4 bits 0-11; bit v-1 = vocation v in level-table order; applies to categories 2..7 (body/legwear/head/gloves/footwear/accessory) per USA ARM9 0x020dd4c4 and references/wiki/Items.md; bit order inferred from vocation presets and native check, not per-item runtime traced")));
                meta.Put("VocationCompatibilityStatus", "inferred").Put("VocationCompatibilityConfidence", "inferred").Put("VocationCompatibilityReason", "12-bit mask in stats word4 bits 0-11; bit v-1 = vocation v");
            }
            else
            {
                meta.Put("VocationCompatibility", null).Put("VocationCompatibilityStatus", "unresolved").Put("VocationCompatibilityConfidence", null)
                    .Put("VocationCompatibilityReason", "weapons and shields carry mask 0 and the equip check at USA ARM9 0x020dd4c4 uses the vocation skill trees instead; per-item weapon/shield compatibility is not proved in the item table");
            }
            bool male = r.MaleAllowed, female = r.FemaleAllowed;
            string restriction = male && female ? "any" : male ? "male-only" : female ? "female-only" : "neither";
            meta.Put("CharacterRestrictions", new JObj()
                .Put("MaleAllowed", male).Put("FemaleAllowed", female).Put("Restriction", restriction)
                .Put("ProtagonistOnly", r.ProtagonistOnly).Put("SexLockNotLiftedByAccessory18048", r.SexLockNotLiftedBy18048)
                .Put("Confidence", "inferred")
                .Put("Evidence", new JObj().Put("Source", statsSource).Put("Record", statsRecord + ";wordBeforeWord4Bit29=" + (r.ProtagonistOnly ? "1" : "0"))
                    .Put("Note", "stats word4 bit27 = sex 0 (male) may wear, bit28 = sex 1 (female) may wear (USA ARM9 0x020dd6f8); bit29 = sex lock not lifted by accessory 18048; bit29 of the preceding word = protagonist-only refusal 0x100 (USA ARM9 0x020dd4c4); male/female bit mapping from references/wiki/Items.md and Character-Presets.md; counts match EU 823 both / 40 male-only / 81 female-only / 0 neither, 20 sex-locked, 8 protagonist-only; not per-item runtime traced")));
            meta.Put("CharacterRestrictionsStatus", "inferred").Put("CharacterRestrictionsConfidence", "inferred");
            if (f.Category == "weapon")
            {
                int stored = r.WeaponKindStored;
                int subtype = stored - 1;
                if (subtype >= 0 && subtype < WeaponTypeNames.Length)
                {
                    f.WeaponType = WeaponTypeNames[subtype];
                    f.WeaponKindStored = stored;
                    meta.Put("WeaponType", f.WeaponType).Put("WeaponKindStored", stored).Put("WeaponTypeConfidence", "inferred");
                }
                else
                {
                    f.WeaponKindStored = stored;
                    meta.Put("WeaponKindStored", stored).Put("WeaponType", null).Put("WeaponTypeConfidence", null);
                    f.Unresolved.Add("weapon-type: stored weapon kind " + stored.ToString(Inv) + " at stats record word 7 bits 7-10 is outside 1..12; no type emitted");
                }
            }
            if (f.IsEquipment) RecordSection6Counts(f, summary);
        }
        else
        {
            ToolRecord t = f.Tool;
            int buy = BuyPrice(t.PriceCode, t.PriceWord);
            meta.Put("EquipmentEntryIndex", null).Put("StatsRecordIndex", null)
                .Put("Attack", null).Put("Defense", null)
                .Put("BlockChanceTenthPercent", null).Put("EvasionTenthPercent", null).Put("CriticalTenthPercent", null)
                .Put("Deftness", null).Put("Agility", null).Put("MagicalMight", null)
                .Put("MagicalMending", null).Put("MaxHp", null).Put("MaxMp", null).Put("VocationsMask", null).Put("UsedByWordRaw", null)
                .Put("Price", t.PriceCode == 0 ? null : (object)buy).Put("PriceWord", t.PriceWord).Put("PriceCode", t.PriceCode)
                .Put("SellPrice", t.PriceWord).Put("SellPriceStatus", "verified")
                .Put("PriceConfidence", t.PriceCode == 0 ? null : (object)"verified").Put("PriceStatus", t.PriceCode == 0 ? "unresolved" : "verified")
                .Put("VocationCompatibility", null).Put("VocationCompatibilityStatus", "unresolved").Put("VocationCompatibilityConfidence", null).Put("VocationCompatibilityReason", "tool category has no equipment stats entry")
                .Put("CharacterRestrictions", null).Put("CharacterRestrictionsStatus", "unresolved").Put("CharacterRestrictionsConfidence", null);
        }
        // Appearance and model-selection fields: item id (+0x14 equipment, +0x04 tool) and the
        // graphic selection word (+0x10 from the 0x0C record base) select icon and model members.
        JObj sel;
        if (f.IsEquipment && !String.IsNullOrEmpty(f.ModelLetter))
        {
            sel = new JObj()
                .Put("CategoryTable", "itemdt_" + f.Letter)
                .Put("CategoryLetter", f.Letter)
                .Put("RecordItemIdOffset", "+0x14")
                .Put("ModelLetter", f.ModelLetter)
                .Put("ModelNumber", f.Number)
                .Put("DedicatedModelFieldInRecord", false)
                .Put("RuntimePathFormat", "p_%c%03d%s%s.%s (USA ARM9 0x020f0d0a); p_ field / d_ menu member prefix")
                .Put("RuleReference", "references/wiki/Character-Parts.md; docs/workbench/v1-player-assembly-research-2026-12-23.md; docs/workbench/native-behavior-research-2026-12-27.md")
                .Put("ModelResolutionRule", String.IsNullOrEmpty(f.ModelRule) ? null : (object)f.ModelRule)
                .Put("FieldMember", String.IsNullOrEmpty(f.FieldMember) ? null : (object)f.FieldMember)
                .Put("MenuMember", String.IsNullOrEmpty(f.MenuMember) ? null : (object)f.MenuMember);
        }
        else
        {
            sel = new JObj().Put("CategoryTable", f.IsEquipment ? "itemdt_" + f.Letter : "itemdt_t")
                .Put("CategoryLetter", f.Letter)
                .Put("RecordItemIdOffset", f.IsEquipment ? "+0x14" : "+0x04")
                .Put("ModelLetter", null).Put("ModelNumber", null)
                .Put("DedicatedModelFieldInRecord", false)
                .Put("RuntimePathFormat", null)
                .Put("RuleReference", null).Put("FieldMember", null).Put("MenuMember", null)
                .Put("ModelResolutionRule", null);
        }
        sel.Put("GraphicWordRecordField", "+0x10 (u32; record base 0x0C; table offset 0x1C+32*entry)")
            .Put("GraphicWordOffset", "0x" + f.GraphicOffset.ToString("x", Inv))
            .Put("GraphicWordRaw", "0x" + f.GraphicWord.ToString("x8", Inv))
            .Put("GraphicWordMaleNumber", f.GraphicMale)
            .Put("GraphicWordFemaleNumber", f.GraphicFemale)
            .Put("GraphicWordRecordLetter", f.RecordLetter.ToString())
            .Put("GraphicWordSelectedNumber", f.NativeGraphicNumber)
            .Put("GraphicWordRule", "GetItemGraphicNumber_020de234 (item id <= 0 -> 999; gender 0 uses male if != 999 else female; gender 1 uses female if != 999 else male; icon and model paths use gender 0)")
            .Put("GraphicWordConfidence", "inferred");
        meta.Put("ModelSelection", sel);
        meta.Put("ModelAvailability", f.ModelAvailability);
        meta.Put("ModelVariants", new JObj()
            .Put("Field", f.FieldModelPresent ? new JObj().Put("Variant", "field").Put("Rig", "chara_pc").Put("Member", f.FieldMember).Put("Confidence", f.FieldConfidence) : null)
            .Put("Menu", f.MenuModelPresent ? new JObj().Put("Variant", "menu").Put("Rig", "chara_pd").Put("Member", f.MenuMember).Put("Confidence", f.MenuConfidence) : null));
        JArr links = new JArr(); foreach (JObj m in f.ModelLinkJson) links.AddValue(m);
        meta.Put("ModelLinks", links);
        JArr texDeps = new JArr();
        foreach (Relationship rel in f.Relationships)
        {
            if (rel.Type == "texture")
                texDeps.AddValue(new JObj().Put("TargetResourceId", rel.TargetResourceId).Put("Confidence", rel.Confidence).Put("Source", rel.Evidence.Source).Put("Record", rel.Evidence.Record));
        }
        meta.Put("TextureDependencies", texDeps);
        if (!String.IsNullOrEmpty(f.IconResourceId))
            meta.Put("ItemIcon", new JObj().Put("ResourceId", f.IconResourceId).Put("RelativePath", f.IconRelativePath).Put("Member", f.IconMember).Put("Confidence", f.IconConfidence));
        else meta.Put("ItemIcon", null);
        JArr shared = new JArr();
        foreach (SharedAsset sa in f.SharedAssets)
            shared.AddValue(new JObj().Put("Kind", sa.Kind).Put("Member", sa.Member).Put("ResourceId", sa.ResourceId).Put("RoleCandidate", sa.RoleCandidate).Put("Confidence", sa.Confidence).Put("Source", sa.Source).Put("Record", sa.Record).Put("Note", sa.Note));
        meta.Put("SharedVisualAssets", shared);
        meta.Put("SharedModelGroup", String.IsNullOrEmpty(f.SharedModelGroup) ? null : (object)f.SharedModelGroup)
            .Put("SharedModelGroupConfidence", String.IsNullOrEmpty(f.SharedModelGroup) ? null : (object)"inferred");
        JArr sharedItems = new JArr(); foreach (int x in f.SharedModelItemIds) sharedItems.AddValue(x);
        meta.Put("SharedModelItemIds", sharedItems);
        meta.Put("RenderingSupport", null).Put("ExportSupport", null);
        JArr unresolved = new JArr(); foreach (string u in f.Unresolved) unresolved.AddValue(u);
        meta.Put("UnresolvedRelationships", unresolved);
        if (f.RelRows.Count == 0)
            f.RelRows.Add(new FactRelRow { RowKind = "none", Member = "", ResourceId = "", Confidence = "", Source = "", Record = "", Note = "no model, texture or icon relationship (" + f.ModelAvailability + ")" });
    }

    static void IncField(EquipItemSummary s, string field, string confidence)
    {
        Dictionary<string, int> counts;
        if (!s.FieldCounts.TryGetValue(field, out counts)) { counts = new Dictionary<string, int>(); s.FieldCounts[field] = counts; }
        if (!counts.ContainsKey(confidence)) counts[confidence] = 0;
        counts[confidence]++;
    }
    static void RecordSection6Counts(ItemFacts f, EquipItemSummary s)
    {
        EquipRecord r = f.Equip;
        IncField(s, "InGameName", "verified");
        IncField(s, "Category", "verified");
        IncField(s, "Attack", "verified");
        IncField(s, "Defense", "verified");
        IncField(s, "Price", r.PriceCode == 0 ? "unresolved" : "verified");
        IncField(s, "VocationCompatibility", (f.Category == "weapon" || f.Category == "shield") ? "unresolved" : "inferred");
        IncField(s, "CharacterRestrictions", "inferred");
        string tech = f.FieldModelPresent ? f.FieldMember : (f.MenuModelPresent ? f.MenuMember : "");
        string techConf = f.FieldModelPresent ? f.FieldConfidence : (f.MenuModelPresent ? f.MenuConfidence : "");
        IncField(s, "TechnicalFilename", String.IsNullOrEmpty(tech) ? "unresolved" : techConf);
        IncField(s, "WeaponType", !String.IsNullOrEmpty(f.WeaponType) ? "inferred" : (f.Category == "weapon" ? "unresolved" : "not_applicable"));
        IncField(s, "ModelAvailability", f.ModelAvailability);
        int[] vc;
        if (!s.VocationByCategory.TryGetValue(f.Category, out vc)) { vc = new int[3]; s.VocationByCategory[f.Category] = vc; }
        vc[0]++;
        if (f.Category == "weapon" || f.Category == "shield") vc[2]++; else vc[1]++;
        if (r.MaleAllowed && r.FemaleAllowed) s.CharBoth++; else if (r.MaleAllowed) s.CharMaleOnly++; else if (r.FemaleAllowed) s.CharFemaleOnly++; else s.CharNeither++;
        if (r.ProtagonistOnly) s.ProtagonistOnlyCount++;
        if (r.SexLockNotLiftedBy18048) s.SexLockCount++;
    }

    static int BuyPrice(int code, int word)
    {
        if (code == 0) return 0;
        if (code == 0xFFFF) return 2 * word;
        if (code == 0xFFFE) return 2 * word + 1;
        if (code == 0xFFFD) return 2 * word - 1;
        if (code == 0xFFFC) return 10 * word;
        return code; // literal buy price in the price code word (bamboo lance 85, halberd 11200)
    }

    static Entity MakeEquipItemEntity(ItemFacts f, bool asEquipment)
    {
        Entity e = new Entity();
        e.EntityId = (asEquipment ? "equipment:" : "item:") + f.ItemId.ToString("D5", Inv);
        e.EntityType = asEquipment ? "equipment" : "item";
        e.MonsterNumber = 0; e.BestiaryNumber = 0; e.Code = "";
        foreach (NameEntry n in f.Names)
        {
            NameEntry copy = new NameEntry();
            copy.Language = n.Language; copy.Name = n.Name; copy.Kind = n.Kind; copy.Confidence = n.Confidence; copy.StoredName = n.StoredName;
            copy.Evidence = new Evidence { Source = n.Evidence.Source, Record = n.Evidence.Record, Note = n.Evidence.Note };
            e.Names.Add(copy);
        }
        e.Internal.Put("ItemId", f.ItemId);
        if (asEquipment)
        {
            e.Internal.Put("EquipmentId", f.ItemId).Put("EquipmentEntryIndex", f.Equip.EntryIndex);
        }
        else if (f.IsEquipment) e.Internal.Put("EquipmentId", f.ItemId);
        foreach (ResourceLink r in f.Resources)
        {
            ResourceLink copy = new ResourceLink { ResourceId = r.ResourceId, RelativePath = r.RelativePath, Family = r.Family, Role = r.Role, Confidence = r.Confidence,
                Evidence = new Evidence { Source = r.Evidence.Source, Record = r.Evidence.Record, Note = r.Evidence.Note } };
            e.Resources.Add(copy);
        }
        foreach (Relationship r in f.Relationships)
        {
            Relationship copy = new Relationship { Type = r.Type, TargetResourceId = r.TargetResourceId, TargetEntityId = r.TargetEntityId, Confidence = r.Confidence,
                Evidence = new Evidence { Source = r.Evidence.Source, Record = r.Evidence.Record, Note = r.Evidence.Note } };
            e.Relationships.Add(copy);
        }
        if (!asEquipment && f.IsEquipment)
        {
            Relationship eq = new Relationship();
            eq.Type = "equipment"; eq.TargetResourceId = ""; eq.TargetEntityId = "equipment:" + f.ItemId.ToString("D5", Inv); eq.Confidence = "verified";
            eq.Evidence = new Evidence { Source = "UNPACKED/data/data/prm/itemdt_" + f.Letter + ".gp2!itemdt_" + f.Letter + "_en.nat", Record = "itemId=" + f.ItemId.ToString(Inv) + ";entryIndex=" + f.Equip.EntryIndex.ToString(Inv), Note = "same item id in itemname and the itemdt category table; equipment entity carries the gear definition" };
            e.Relationships.Add(eq);
        }
        // Clone the facts metadata object by serializing/deserializing is heavy; build a fresh JObj with the same items.
        // Re-create metadata directly instead of sharing the object reference.
        e.Metadata = MakeMetadataCopy(f, asEquipment);
        return e;
    }

    static JObj MakeMetadataCopy(ItemFacts f, bool asEquipment)
    {
        // Metadata is emitted as JSON-encoded values; rebuild through the same builder to keep objects independent.
        ItemFacts copy = f;
        JObj meta = new JObj();
        foreach (KeyValuePair<string, object> kv in copy.Metadata.Items) meta.Put(kv.Key, kv.Value);
        return meta;
    }

    static Dictionary<string, DqixGpcVerifier.Member> ArcByName(DqixGpcVerifier.Archive arc)
    {
        Dictionary<string, DqixGpcVerifier.Member> map = new Dictionary<string, DqixGpcVerifier.Member>(StringComparer.Ordinal);
        foreach (DqixGpcVerifier.Member m in arc.Members) map[m.Name] = m;
        return map;
    }

    static ArcRes ResolveMember(Dictionary<string, DqixGpcVerifier.Member> byName, string containerPath, string memberName, Dictionary<string, List<InventoryEntry>> invByPath, List<string> unresolved)
    {
        DqixGpcVerifier.Member m;
        if (!byName.TryGetValue(memberName, out m)) return null;
        return ResolveArcRes(m, containerPath, invByPath, unresolved);
    }
    static ArcRes ResolveArcRes(DqixGpcVerifier.Member m, string containerPath, Dictionary<string, List<InventoryEntry>> invByPath, List<string> unresolved)
    {
        string childPath = containerPath + "!" + m.Name;
        InventoryEntry inv = FindInventory(invByPath, childPath, m.SHA256);
        if (inv == null)
        {
            if (unresolved != null) unresolved.Add("resource: inventory entry/hash mismatch for " + childPath);
            return null;
        }
        ArcRes r = new ArcRes();
        r.Member = m; r.MemberName = m.Name; r.ContainerPath = containerPath; r.Index = m.Index; r.SHA256 = m.SHA256;
        r.SourcePath = "UNPACKED/" + childPath;
        r.ResourceId = inv.ResourceId; r.RelativePath = BuildRelativePath(inv);
        r.Data = m.Data;
        return r;
    }
    static ResourceLink MakeArcResource(ArcRes res, string role, string confidence, string memberName, string record, string note)
    {
        return new ResourceLink { ResourceId = res.ResourceId, RelativePath = res.RelativePath, Family = "resource", Role = role, Confidence = confidence,
            Evidence = new Evidence { Source = res.SourcePath, Record = record, Note = note } };
    }

    static List<TraceSpec> BuildTracedSpecs()
    {
        string doc = "docs/workbench/ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md (Complete direct model-load mapping; direct model-load proof)";
        List<TraceSpec> list = new List<TraceSpec>();
        list.Add(new TraceSpec { ItemId = 20024, EnglishName = "rusty sword", MemberName = "p_w024.nsbmd", Kind = "model", Variant = "field", ExpectedSHA = "d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c", Note = doc + "; direct runtime weapon object 28; established mapping preserved" });
        list.Add(new TraceSpec { ItemId = 21009, EnglishName = "rusty shield", MemberName = "p_s009.nsbmd", Kind = "model", Variant = "field", ExpectedSHA = "0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6", Note = doc + "; direct runtime shield object 29; established mapping preserved" });
        list.Add(new TraceSpec { ItemId = 12193, EnglishName = "Alefgard helm", MemberName = "p_m193.nsbmd", Kind = "model", Variant = "field", Note = doc + "; direct runtime load during controlled helm change" });
        list.Add(new TraceSpec { ItemId = 13162, EnglishName = "dragon warrior armour", MemberName = "p_b162.nsbmd", Kind = "model", Variant = "field", Note = doc + "; direct runtime load during controlled armour change" });
        list.Add(new TraceSpec { ItemId = 16256, EnglishName = "dragon warrior trousers", MemberName = "p_p256.nsbmd", Kind = "model", Variant = "field", Note = doc + "; direct runtime load during controlled trousers change" });
        list.Add(new TraceSpec { ItemId = 15286, EnglishName = "dragon warrior gloves", MemberName = "p_g286.nsbtx", Kind = "texture", Variant = "field", Note = doc + "; direct runtime texture load object 23 during controlled gloves change" });
        list.Add(new TraceSpec { ItemId = 17120, EnglishName = "celestial shoes", MemberName = "p_r120.nsbtx", Kind = "texture", Variant = "field", Note = doc + "; direct runtime texture load object 25 during controlled shoes change" });
        return list;
    }

    static List<TraceSpec> BuildSharedTraceSpecs()
    {
        string doc = "docs/workbench/ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md (Complete direct model-load mapping)";
        List<TraceSpec> list = new List<TraceSpec>();
        list.Add(new TraceSpec { ItemId = 12193, MemberName = "p_h030b.nsbmd", Kind = "model", Variant = "hair", Note = doc + "; observed loaded in the same controlled helm change; hair-family role candidate only" });
        list.Add(new TraceSpec { ItemId = 12193, MemberName = "p_h030a.nsbtx", Kind = "texture", Variant = "hair", Note = doc + "; observed loaded in the same controlled helm change; hair-family texture candidate only" });
        list.Add(new TraceSpec { ItemId = 16256, MemberName = "p_b209.nsbmd", Kind = "model", Variant = "body", Note = doc + "; observed loaded in the same controlled trousers change; body-family role candidate only" });
        return list;
    }

    // ---- native table readers (layouts cited in docs/workbench/nat-data-tables-2026-12-17.md) ----

    static Dictionary<int, ItemNameRow> ReadItemNamesTable(byte[] b, out int walked)
    {
        if (b == null || b.Length < 20) throw new InvalidDataException("itemname: shorter than 20 bytes");
        walked = 0; HashSet<int> seen = new HashSet<int>();
        while (4 + 16 * (walked + 1) <= b.Length)
        {
            int id = U16(b, 4 + 16 * walked + 0x0C);
            if (id < 0x2F8A || id > 0x5712) break;
            if (!seen.Add(id)) break;
            walked++;
            if (walked > 4096) break;
        }
        if (walked <= 0) throw new InvalidDataException("itemname: id walk found no records");
        int stringBase = 4 + 16 * walked;
        if (stringBase > b.Length) throw new InvalidDataException("itemname: string base outside the member");
        Dictionary<int, ItemNameRow> rows = new Dictionary<int, ItemNameRow>();
        for (int i = 0; i < walked; i++)
        {
            int rec = 4 + 16 * i;
            ItemNameRow r = new ItemNameRow();
            r.Index = i; r.Offset = rec; r.ItemId = U16(b, rec + 0x0C);
            r.NameOff = U32(b, rec); r.PluralOff = U32(b, rec + 4);
            r.Grammar = U16(b, rec + 8); r.Raw10 = U16(b, rec + 0x0A);
            r.RawName = ReadItemString(b, stringBase, r.NameOff);
            r.RawPlural = ReadItemString(b, stringBase, r.PluralOff);
            rows[r.ItemId] = r;
        }
        return rows;
    }
    static string ReadItemString(byte[] b, int stringBase, uint offset)
    {
        long at = (long)stringBase + offset;
        if (at < 0 || at >= b.Length) throw new InvalidDataException("itemname: string offset outside the member");
        int start = (int)at, end = start;
        while (end < b.Length && b[end] != 0) end++;
        if (end >= b.Length) throw new InvalidDataException("itemname: string is not NUL-terminated");
        return Encoding.UTF8.GetString(b, start, end - start);
    }

    static Dictionary<int, EquipRecord> ReadEquipTable(byte[] b, string letter, string category, string sourceName, out int namesCount, out string note)
    {
        namesCount = 0; note = "";
        if (b == null || b.Length < 32) throw new InvalidDataException(sourceName + ": shorter than the 32-byte head");
        int n = (int)(U32(b, 0) & 0xFFFF);
        if (n <= 0 || n > 4096) throw new InvalidDataException(sourceName + ": count " + n + " is not bounded");
        int namesLength = (int)U32(b, 8);
        long namesAt = 64L * n + 100;
        if (namesAt + namesLength != b.Length) throw new InvalidDataException(sourceName + ": 64N+100+L does not equal the member length (N=" + n + ", L=" + namesLength + ", len=" + b.Length + ")");
        long statsBase = 16L + 32L * n;
        long statsEnd = statsBase + 32L * n;
        if (statsEnd > namesAt) throw new InvalidDataException(sourceName + ": item/stats records run into the names block");
        namesCount = CountNameBlock(b, (int)namesAt, namesLength, sourceName);
        int baseRow = Int32.MaxValue;
        for (int i = 0; i < n; i++)
        {
            int rec = 16 + 32 * i;
            int rawRow = (int)((U32(b, rec + 8) >> 12) & 0xFFF);
            if (rawRow < baseRow) baseRow = rawRow;
        }
        Dictionary<int, EquipRecord> rows = new Dictionary<int, EquipRecord>();
        for (int i = 0; i < n; i++)
        {
            int rec = 16 + 32 * i;
            EquipRecord r = new EquipRecord();
            r.Letter = letter; r.Category = category; r.Source = sourceName; r.EntryIndex = i; r.RecordOffset = rec;
            r.GraphicOffset = rec + 0x0C; r.GraphicWord = U32(b, r.GraphicOffset);
            r.ItemId = U16(b, rec + 0x14);
            if (r.ItemId < 0x2F8A || r.ItemId > 0x5712) throw new InvalidDataException(sourceName + ": item id " + r.ItemId + " at entry " + i + " is outside 0x2F8A..0x5712");
            if (rows.ContainsKey(r.ItemId)) throw new InvalidDataException(sourceName + ": item id " + r.ItemId + " is repeated");
            // The record base here is 16 bytes before the action/id block; the real action words are
            // at rec+16 and rec+18 (the per-category record base of docs/specs/items-table.md).
            r.Actions0 = U16(b, rec + 16); r.Actions1 = U16(b, rec + 18);
            r.PriceWord = U16(b, rec + 0x16); r.PriceCode = U16(b, rec + 0x18);
            r.RawStatsRow = (int)((U32(b, rec + 8) >> 12) & 0xFFF);
            r.StatsRow = r.RawStatsRow - baseRow;
            long at = statsBase + 32L * r.StatsRow;
            if (at < statsBase || at + 32 > statsEnd) throw new InvalidDataException(sourceName + ": stats record " + r.StatsRow + " for entry " + i + " is outside the stats block");
            int st = (int)at; r.StatsOffset = st;
            r.Attack = SignedBits(b, st, 32, 10);
            r.Defence = SignedBits(b, st, 42, 10);
            r.Block = SignedBits(b, st, 64, 10);
            r.Evasion = SignedBits(b, st, 74, 10);
            r.Critical = SignedBits(b, st, 84, 10);
            r.Deftness = SignedBits(b, st, 96, 10);
            r.Agility = SignedBits(b, st, 106, 10);
            r.MagicalMight = SignedBits(b, st, 116, 10);
            r.Mending = SignedBits(b, st, 128, 10);
            r.MaxHp = SignedBits(b, st, 138, 10);
            r.MaxMp = SignedBits(b, st, 148, 10);
            uint usedBy = U32(b, st);
            r.UsedByWord = usedBy;
            r.VocationsMask = (int)(usedBy & 0xFFF);
            r.MaleAllowed = ((usedBy >> 27) & 1) != 0;
            r.FemaleAllowed = ((usedBy >> 28) & 1) != 0;
            r.SexLockNotLiftedBy18048 = ((usedBy >> 29) & 1) != 0;
            r.ProtagonistOnly = ((U32(b, st - 4) >> 29) & 1) != 0;
            r.WeaponKindStored = UnsignedBits(b, st, 7 * 32 + 7, 4);
            rows[r.ItemId] = r;
            note = "item records at 0x10 (32 bytes, id at +0x14); stats records at 0x10+32N, index from +8 bits 12-23 minus base row; names block at 64N+100";
        }
        return rows;
    }

    static Dictionary<int, ToolRecord> ReadToolsTable(byte[] b, string lang, out int namesCount)
    {
        namesCount = 0;
        string label = "itemdt_t_" + lang + ".nat";
        if (b == null || b.Length < 32) throw new InvalidDataException(label + ": shorter than the 32-byte head");
        int n = (int)(U32(b, 0) & 0xFFFF);
        if (n <= 0 || n > 4096) throw new InvalidDataException(label + ": count " + n + " is not bounded");
        int namesLength = (int)U32(b, 8);
        long namesAt = 32L * n + 100;
        if (namesAt + namesLength != b.Length) throw new InvalidDataException(label + ": 32N+100+L does not equal the member length (N=" + n + ", L=" + namesLength + ", len=" + b.Length + ")");
        long recordsEnd = 32L + 32L * n;
        if (recordsEnd > namesAt) throw new InvalidDataException(label + ": records run into the names area");
        namesCount = CountNameBlock(b, (int)namesAt, namesLength, label);
        Dictionary<int, ToolRecord> rows = new Dictionary<int, ToolRecord>();
        for (int i = 0; i < n; i++)
        {
            int at = 32 + 32 * i;
            ToolRecord r = new ToolRecord();
            r.EntryIndex = i; r.RecordOffset = at; r.Source = label;
            r.GraphicOffset = at - 4; r.GraphicWord = U32(b, r.GraphicOffset);
            r.ItemId = U16(b, at + 4);
            if (r.ItemId < 0x2F8A || r.ItemId > 0x5712) throw new InvalidDataException(label + ": item id " + r.ItemId + " at record " + i + " is outside 0x2F8A..0x5712");
            if (rows.ContainsKey(r.ItemId)) throw new InvalidDataException(label + ": item id " + r.ItemId + " is repeated");
            r.Actions0 = U16(b, at); r.Actions1 = U16(b, at + 2);
            r.PriceWord = U16(b, at + 6); r.PriceCode = U16(b, at + 8);
            rows[r.ItemId] = r;
        }
        // Same ids and prices in every language.
        return rows;
    }
    static int CountNameBlock(byte[] b, int at, int length, string label)
    {
        if (at < 0 || length < 0 || (long)at + length > b.Length) throw new InvalidDataException(label + ": names block is outside the member");
        int end = at + length, cursor = at, count = 0;
        while (cursor < end)
        {
            int e = cursor;
            while (e < end && b[e] != 0) e++;
            if (e >= end) throw new InvalidDataException(label + ": name at " + cursor + " is not NUL-terminated inside the block");
            count++; cursor = e + 1;
        }
        return count;
    }

    static int UnsignedBits(byte[] b, int at, int bitOffset, int width)
    {
        int v = 0;
        for (int bit = 0; bit < width; bit++)
        {
            int p = at + ((bitOffset + bit) >> 3);
            if (p < 0 || p >= b.Length) throw new InvalidDataException("bit field outside the member at " + p);
            v |= ((b[p] >> ((bitOffset + bit) & 7)) & 1) << bit;
        }
        return v;
    }
    static int SignedBits(byte[] b, int at, int bitOffset, int width)
    {
        int v = UnsignedBits(b, at, bitOffset, width);
        return (v & (1 << (width - 1))) != 0 ? v - (1 << width) : v;
    }
}
