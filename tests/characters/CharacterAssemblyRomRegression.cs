using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Read-only direct-USA-ROM regression for the current bounded character assembly
// sample. It checks exact member membership and native signatures without exporting
// any ROM-derived files. The file offsets are resolved from the pinned ROM FAT IDs.
public static class CharacterAssemblyRomRegression
{
    const string RomSha = "a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32";
    const string PdSha = "4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26";
    const string PcSha = "7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5";
    const string MpSha = "ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437";
    const string PresetArchiveSha = "ce9ccd72c6685f383634f19165b9f8bbff9ec92fa2d6018608870e142047dcac";
    const string PresetEnglishSha = "2ceaeace2ea1d364c3250f62016be228782f60c75cfc3a4d757d23a4bfc9de75";
    const string AccessoryArchiveSha = "c1873ca489dc55d346a87badbc8d533f7c72f525d3eabab676b2ecd80bea938c";
    const string AccessoryTableSha = "d953601b90dc91b2bbb0dd396043d85d822bc19f06c385b5d4af8651fbf3ea2f";

    sealed class Sample
    {
        public string Id, Rig;
        public string[] Members;
        public Sample(string id, string rig, params string[] members) { Id = id; Rig = rig; Members = members; }
    }

    sealed class ScriptRow
    {
        public int Opcode;
        public object[] Values;
    }

    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static string HashFile(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static byte[] ReadFat(string romPath, int index)
    {
        using (FileStream stream = new FileStream(romPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (BinaryReader reader = new BinaryReader(stream))
        {
            Need(stream.Length >= 512, "ROM is shorter than the NDS header.");
            stream.Position = 0x48;
            uint fatOffset = reader.ReadUInt32(), fatBytes = reader.ReadUInt32();
            Need(fatBytes % 8 == 0 && index >= 0 && index < fatBytes / 8, "Pinned FAT index is outside the ROM FAT.");
            stream.Position = fatOffset + index * 8L;
            uint start = reader.ReadUInt32(), end = reader.ReadUInt32();
            Need(end >= start && end <= stream.Length && end - start <= 32 * 1024 * 1024, "Pinned FAT range is invalid or too large.");
            stream.Position = start;
            byte[] bytes = reader.ReadBytes(checked((int)(end - start)));
            Need(bytes.Length == end - start, "ROM ended inside a pinned FAT range.");
            return bytes;
        }
    }

    static void VerifyBodySizeRows(byte[] rom)
    {
        const uint overlayTableAddress = 0x0218AA70;
        Need(rom != null && rom.Length >= 0x60, "ROM is too short for the USA overlay table.");
        uint overlayTableOffset = BitConverter.ToUInt32(rom, 0x50);
        Need(overlayTableOffset <= rom.Length - 10 * 32, "USA overlay table does not contain overlay 9.");
        int entry = checked((int)overlayTableOffset) + 9 * 32;
        uint overlayId = BitConverter.ToUInt32(rom, entry);
        uint overlayRam = BitConverter.ToUInt32(rom, entry + 4);
        uint overlaySize = BitConverter.ToUInt32(rom, entry + 8);
        uint overlayFile = BitConverter.ToUInt32(rom, entry + 16);
        Need(overlayId == 9 && overlayRam == 0x021842A0 && overlaySize == 0x6AC0,
            "USA overlay 9 identity or load range differs from the recorded build.");
        Need(overlayTableAddress >= overlayRam && overlayTableAddress + 40 <= overlayRam + overlaySize,
            "USA overlay 9 body-size table falls outside the overlay load range.");
        long tableFile = (long)overlayFile + overlayTableAddress - overlayRam;
        Need(tableFile >= 0 && tableFile <= rom.Length - 40, "USA overlay 9 body-size bytes fall outside the ROM.");
        short[] values = new short[20];
        for (int i = 0; i < values.Length; i++) values[i] = BitConverter.ToInt16(rom, checked((int)tableFile) + i * 2);
        short[] expected = new short[] { 3340, 4879, 6679, 6938, 8734, 9253, 8739, 4890, 3855, 4112,
            4625, 4883, 4883, 5395, 7963, 6429, 7193, 8991, 8996, 8481 };
        for (int i = 0; i < expected.Length; i++)
            Need(values[i] == expected[i], "USA overlay 9 body-size table row " + (i / 2) + " field " + (i % 2) + " differs.");
    }

    static Dictionary<string, DqixGpcVerifier.Member> MemberMap(DqixGpcVerifier.Archive archive, string label)
    {
        Dictionary<string, DqixGpcVerifier.Member> map = new Dictionary<string, DqixGpcVerifier.Member>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            Need(!String.IsNullOrEmpty(member.Name), label + " has an unnamed member at " + member.Index + ".");
            Need(!map.ContainsKey(member.Name), label + " has duplicate member name " + member.Name + ".");
            map.Add(member.Name, member);
        }
        return map;
    }

    static DqixGpcVerifier.Member Require(Dictionary<string, DqixGpcVerifier.Member> map, string member, string label)
    {
        DqixGpcVerifier.Member value;
        Need(map.TryGetValue(member, out value), label + " does not contain " + member + ".");
        return value;
    }

    static void Signature(DqixGpcVerifier.Member member, string expected, string label)
    {
        Need(member.Data != null && member.Data.Length >= 4 && Encoding.ASCII.GetString(member.Data, 0, 4) == expected,
            label + " expected " + expected + " at " + member.Name + ".");
    }

    static Dictionary<string, NarcMember> ReadMotionPack(DqixGpcVerifier.Member member)
    {
        NarcFile narc = NarcReader.Read(member.Data);
        Need(String.IsNullOrEmpty(narc.Error), member.Name + " NARC decode failed: " + narc.Error);
        Dictionary<string, NarcMember> map = new Dictionary<string, NarcMember>(StringComparer.OrdinalIgnoreCase);
        foreach (NarcMember part in narc.Members)
        {
            if (!String.IsNullOrEmpty(part.Name)) map[part.Name] = part;
        }
        return map;
    }

    static List<string> ReadBcfgNames(byte[] data, string label)
    {
        Need(data != null && data.Length >= 16, label + " BCFG is too short.");
        int offset = BitConverter.ToInt32(data, 4), count = BitConverter.ToInt32(data, 12);
        Need(offset >= 16 && offset < data.Length && count >= 1 && count <= 256, label + " BCFG header is invalid.");
        List<string> result = new List<string>();
        int cursor = offset;
        while (cursor < data.Length && result.Count < count)
        {
            while (cursor < data.Length && (data[cursor] == 0 || data[cursor] == 0xff)) cursor++;
            int start = cursor;
            while (cursor < data.Length && data[cursor] != 0 && data[cursor] != 0xff) cursor++;
            if (cursor > start) result.Add(Encoding.ASCII.GetString(data, start, cursor - start));
        }
        Need(result.Count == count, label + " BCFG names count differs from its header.");
        return result;
    }

    static List<ScriptRow> ReadTaggedTable(byte[] data, string label)
    {
        Need(data != null && data.Length >= 16, label + " tagged table is too short.");
        int count = BitConverter.ToInt32(data, 0), pool = BitConverter.ToInt32(data, 4), poolLength = BitConverter.ToInt32(data, 8);
        Need(count >= 1 && count <= 512 && pool >= 16 && pool <= data.Length && poolLength >= 0 && poolLength <= data.Length - pool,
            label + " tagged table header is invalid.");
        List<ScriptRow> rows = new List<ScriptRow>();
        int pos = 16;
        for (int row = 0; row < count; row++)
        {
            Need(pos <= pool - 4, label + " instruction header overlaps its string pool.");
            int opcode = BitConverter.ToUInt16(data, pos), argc = data[pos + 2];
            int tagBytes = (argc + 3) / 4;
            int args = pos + ((3 + tagBytes + 3) & ~3);
            Need(argc <= 128 && args <= pool - argc * 4, label + " instruction arguments overlap its string pool.");
            object[] values = new object[argc];
            for (int i = 0; i < argc; i++)
            {
                int kind = (data[pos + 3 + i / 4] >> (2 * (i % 4))) & 3;
                int value = BitConverter.ToInt32(data, args + i * 4);
                if (kind == 1) values[i] = value;
                else if (kind == 2) values[i] = BitConverter.ToSingle(data, args + i * 4);
                else if (kind == 0)
                {
                    if (value == -1) values[i] = String.Empty;
                    else
                    {
                        Need(value >= 0 && value < poolLength, label + " string offset is outside its pool.");
                        int at = pool + value, end = at;
                        while (end < pool + poolLength && data[end] != 0) end++;
                        Need(end < pool + poolLength, label + " has an unterminated string.");
                        values[i] = Encoding.UTF8.GetString(data, at, end - at);
                    }
                }
                else throw new InvalidDataException(label + " uses an unsupported argument tag.");
            }
            rows.Add(new ScriptRow { Opcode = opcode, Values = values });
            pos = args + argc * 4;
        }
        Need(pos == pool, label + " instruction end differs from the string-pool offset.");
        return rows;
    }

    public static string Run(string romPath)
    {
        Need(File.Exists(romPath), "USA ROM not found: " + romPath);
        Need(String.Equals(HashFile(romPath), RomSha, StringComparison.OrdinalIgnoreCase), "USA ROM SHA-256 differs from the required YDQE image.");
        VerifyBodySizeRows(File.ReadAllBytes(romPath));

        byte[] pdBytes = ReadFat(romPath, 6450), pcBytes = ReadFat(romPath, 6449), mpBytes = ReadFat(romPath, 6448), accessoryBytes = ReadFat(romPath, 6477), presetBytes = ReadFat(romPath, 1493);
        Need(String.Equals(Hash(pdBytes), PdSha, StringComparison.OrdinalIgnoreCase), "chara_pd.gp2 SHA-256 mismatch.");
        Need(String.Equals(Hash(pcBytes), PcSha, StringComparison.OrdinalIgnoreCase), "chara_pc.gp2 SHA-256 mismatch.");
        Need(String.Equals(Hash(mpBytes), MpSha, StringComparison.OrdinalIgnoreCase), "chara_mp.gp2 SHA-256 mismatch.");
        Need(String.Equals(Hash(accessoryBytes), AccessoryArchiveSha, StringComparison.OrdinalIgnoreCase), "itemdt_d.gp2 SHA-256 mismatch.");
        Need(String.Equals(Hash(presetBytes), PresetArchiveSha, StringComparison.OrdinalIgnoreCase), "presetdt.gp2 SHA-256 mismatch.");
        DqixGpcVerifier.Archive pdArchive = DqixGpcVerifier.Read(pdBytes), pcArchive = DqixGpcVerifier.Read(pcBytes), mpArchive = DqixGpcVerifier.Read(mpBytes);
        DqixGpcVerifier.Archive accessoryArchive = DqixGpcVerifier.Read(accessoryBytes);
        DqixGpcVerifier.Archive presetArchive = DqixGpcVerifier.Read(presetBytes);
        Need(pdArchive.Members.Count == 1385 && pcArchive.Members.Count == 1373 && mpArchive.Members.Count == 137,
            "Character archive member count differs from the USA baseline.");
        Dictionary<string, DqixGpcVerifier.Member> pd = MemberMap(pdArchive, "chara_pd.gp2");
        Dictionary<string, DqixGpcVerifier.Member> pc = MemberMap(pcArchive, "chara_pc.gp2");
        Dictionary<string, DqixGpcVerifier.Member> mp = MemberMap(mpArchive, "chara_mp.gp2");
        DqixGpcVerifier.Member presetTable = Require(MemberMap(presetArchive, "presetdt.gp2"), "presetdt_en.bin", "presetdt.gp2");
        Need(presetArchive.Members.Count == 5 && String.Equals(presetTable.SHA256, PresetEnglishSha, StringComparison.OrdinalIgnoreCase),
            "presetdt.gp2 English member identity/hash mismatch.");
        List<ScriptRow> presetRows = ReadTaggedTable(presetTable.Data, "presetdt_en.bin");
        List<ScriptRow> presetRecords = new List<ScriptRow>();
        foreach (ScriptRow row in presetRows) if (row.Opcode == 0x6a) presetRecords.Add(row);
        Need(presetRecords.Count == 12, "USA presetdt English table no longer has 12 character records.");
        ScriptRow erinn = null;
        foreach (ScriptRow row in presetRecords)
            if (row.Values.Length > 1 && String.Equals(row.Values[1] as string, "Erinn", StringComparison.Ordinal)) erinn = row;
        Need(erinn != null && erinn.Values.Length == 35, "USA presetdt has no 35-field Erinn preset.");
        Need(Convert.ToInt32(erinn.Values[0]) == 9 && Convert.ToInt32(erinn.Values[2]) == 1 &&
            Convert.ToInt32(erinn.Values[3]) == 14622 && Convert.ToInt32(erinn.Values[9]) == 13622 &&
            Convert.ToInt32(erinn.Values[10]) == -1 && Convert.ToInt32(erinn.Values[11]) == 9031 &&
            Convert.ToInt32(erinn.Values[12]) == 9011 && Convert.ToInt32(erinn.Values[14]) == 17140 &&
            Convert.ToInt32(erinn.Values[15]) == 12432 && Convert.ToInt32(erinn.Values[16]) == -1 &&
            Convert.ToInt32(erinn.Values[17]) == -1 && Convert.ToInt32(erinn.Values[18]) == -1,
            "USA Erinn preset gender/appearance/equipment fields differ from the recorded row.");
        DqixGpcVerifier.Member accessoryTable = Require(MemberMap(accessoryArchive, "itemdt_d.gp2"), "itemdt_d_en.nat", "itemdt_d.gp2");
        Need(String.Equals(accessoryTable.SHA256, AccessoryTableSha, StringComparison.OrdinalIgnoreCase), "itemdt_d_en.nat SHA-256 mismatch.");
        Need(accessoryTable.Data.Length >= 0x1c + 32 && BitConverter.ToUInt16(accessoryTable.Data, 0) == 52, "accessory table header/row count mismatch.");
        uint graphicWord = BitConverter.ToUInt32(accessoryTable.Data, 0x1c);
        Need(((graphicWord >> 20) & 0xff) == (uint)'c' && (graphicWord & 0x3ff) == 0 && ((graphicWord >> 10) & 0x3ff) == 0,
            "Strength ring graphic key differs from c000 for both body selectors.");
        int accessoryNameOffset = 64 * 52 + 100, accessoryNameEnd = 64 * 52 + 100;
        while (accessoryNameEnd < accessoryTable.Data.Length && accessoryTable.Data[accessoryNameEnd] != 0) accessoryNameEnd++;
        Need(accessoryNameEnd > accessoryNameOffset && String.Equals(Encoding.ASCII.GetString(accessoryTable.Data, accessoryNameOffset, accessoryNameEnd - accessoryNameOffset), "strength ring", StringComparison.OrdinalIgnoreCase),
            "Accessory table entry 0 is not strength ring.");
        Need(!pc.ContainsKey("p_c000.nsbmd") && !pc.ContainsKey("p_c000.nsbtx") && !pd.ContainsKey("d_c000.nsbmd") && !pd.ContainsKey("d_c000.nsbtx"),
            "Strength ring unexpectedly has a player-rig model or texture member.");

        Sample[] samples = new Sample[] {
            new Sample("pd-base", "chara_pd", "d_b090.nsbmd", "d_p090.nsbmd", "d_a090.nsbmd"),
            new Sample("pc-base", "chara_pc", "p_b090.nsbmd", "p_p090.nsbmd"),
            new Sample("pd-head", "chara_pd", "d_f004.nsbmd", "d_h030c.nsbmd", "d_h030a.nsbtx"),
            new Sample("pc-head", "chara_pc", "p_f004.nsbmd", "p_h030c.nsbmd", "p_h030a.nsbtx"),
            new Sample("pd-hand-gear", "chara_pd", "d_w024.nsbmd", "d_s009.nsbmd"),
            new Sample("pc-hand-gear", "chara_pc", "p_w024.nsbmd", "p_s009.nsbmd"),
            new Sample("pd-hat", "chara_pd", "d_m304.nsbmd", "d_h030c.nsbmd", "d_h030a.nsbtx"),
            new Sample("pc-torso-gloves", "chara_pc", "p_b162.nsbmd", "p_g286.nsbtx"),
            new Sample("pc-legwear-footwear", "chara_pc", "p_b209.nsbmd", "p_p256.nsbmd", "p_r120.nsbtx"),
            new Sample("pd-standing-animation", "chara_pd", "md0201m.nsbca", "md0201m.bcfg"),
            new Sample("pc-motion-samples", "chara_pc", "mp0201n.chr", "mp0201ne.chr", "mp0201be.chr"),
            new Sample("hero-role-motion-set-candidate", "chara_pc", "mp0200n.chr", "mp0200b.chr", "mp0200be.chr"),
            new Sample("Erinn-preset-chara_pc", "chara_pc", "p_a622.nsbtx", "p_b622.nsbmd", "p_f011.nsbmd", "p_h110c.nsbmd", "p_m432.nsbmd", "p_r140.nsbtx"),
            new Sample("Erinn-preset-chara_pd", "chara_pd", "d_a622.nsbmd", "d_b622.nsbmd", "d_f011.nsbmd", "d_h110c.nsbmd", "d_m432.nsbmd", "d_r140.nsbmd"),
            new Sample("cold-start-party-batch", "chara_pd", "d_b209.nsbmd", "d_p228.nsbmd", "d_f004.nsbmd", "d_h030c.nsbmd", "d_h030a.nsbtx", "d_g029.nsbmd", "d_r303.nsbmd", "d_m304.nsbmd", "d_w026.nsbmd", "d_s190.nsbmd", "md0201m.nsbca", "md0201m.bcfg")
        };
        Need(samples.Length >= 10, "Representative configuration set is below ten rows.");
        HashSet<string> rigForms = new HashSet<string>(StringComparer.Ordinal);
        int decodedSamples = 0;
        foreach (Sample sample in samples)
        {
            Dictionary<string, DqixGpcVerifier.Member> source = sample.Rig == "chara_pd" ? pd : pc;
            foreach (string name in sample.Members)
            {
                if (name.StartsWith("mp02", StringComparison.OrdinalIgnoreCase)) Require(mp, name, "chara_mp.gp2");
                else
                {
                    DqixGpcVerifier.Member member = Require(source, name, sample.Rig + ".gp2");
                    if (name.EndsWith(".nsbmd", StringComparison.OrdinalIgnoreCase)) Signature(member, "BMD0", sample.Id);
                    else if (name.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase)) Signature(member, "BTX0", sample.Id);
                    else if (name.EndsWith(".nsbca", StringComparison.OrdinalIgnoreCase)) Signature(member, "BCA0", sample.Id);
                    else if (name.EndsWith(".bcfg", StringComparison.OrdinalIgnoreCase)) ReadBcfgNames(member.Data, sample.Id + "/" + name);
                    else if (name.EndsWith(".chr", StringComparison.OrdinalIgnoreCase)) ReadMotionPack(member);
                }
            }
            rigForms.Add(sample.Rig);
            decodedSamples++;
        }

        DqixGpcVerifier.Member pdBcfg = Require(pd, "md0201m.bcfg", "chara_pd.gp2");
        List<string> pdNames = ReadBcfgNames(pdBcfg.Data, "md0201m.bcfg");
        Need(pdNames.Contains("stand") && pdNames.Contains("stand_cm"), "md0201m BCFG lost stand/stand_cm.");
        Dictionary<string, NarcMember> idlePack = ReadMotionPack(Require(mp, "mp0201n.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> walkPack = ReadMotionPack(Require(mp, "mp0201ne.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> battlePack = ReadMotionPack(Require(mp, "mp0201be.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> reactionPack = ReadMotionPack(Require(mp, "mp0201b.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> itemPack = ReadMotionPack(Require(mp, "mp0201bi.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> magicPack = ReadMotionPack(Require(mp, "mp0201bm.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> startPack = ReadMotionPack(Require(mp, "mp0201s.chr", "chara_mp.gp2"));
        Need(idlePack.ContainsKey("stand.nsbca") && idlePack.ContainsKey("mp0201n.bcfg") && idlePack.ContainsKey("run.nsbca"), "pc idle/run motion pack is incomplete.");
        Need(walkPack.ContainsKey("walk.nsbca") && walkPack.ContainsKey("mp0201ne.bcfg"), "pc walk motion pack is incomplete.");
        Need(battlePack.ContainsKey("attack1a.nsbca") && battlePack.ContainsKey("mp0201be.bcfg"), "pc attack motion pack is incomplete.");
        Need(ReadBcfgNames(idlePack["mp0201n.bcfg"].Data, "mp0201n.bcfg").Contains("stand") && ReadBcfgNames(idlePack["mp0201n.bcfg"].Data, "mp0201n.bcfg").Contains("run"), "pc idle/run BCFG names are incomplete.");
        Need(ReadBcfgNames(walkPack["mp0201ne.bcfg"].Data, "mp0201ne.bcfg").Contains("walk"), "pc walk BCFG name is missing.");
        Need(ReadBcfgNames(battlePack["mp0201be.bcfg"].Data, "mp0201be.bcfg").Contains("attack1a"), "pc attack1a BCFG name is missing.");
        Need(battlePack["attack1a.nsbca"].Data.Length >= 4 && String.Equals(Encoding.ASCII.GetString(battlePack["attack1a.nsbca"].Data, 0, 4), "BCA0", StringComparison.Ordinal),
            "pc attack1a viewer clip is not a complete BCA0 animation member.");
        string[] reactions = ReadBcfgNames(reactionPack["mp0201b.bcfg"].Data, "mp0201b.bcfg").ToArray();
        foreach (string name in new string[] { "damage", "death", "guard", "slip", "dance" })
        {
            Need(Array.IndexOf(reactions, name) >= 0, "pc reaction BCFG is missing " + name + ".");
            Need(reactionPack.ContainsKey(name + ".nsbca"), "pc reaction pack is missing " + name + ".nsbca.");
        }
        Need(ReadBcfgNames(itemPack["mp0201bi.bcfg"].Data, "mp0201bi.bcfg").Contains("item") && itemPack.ContainsKey("item.nsbca"), "pc item BCFG/NSBCA is missing.");
        Need(ReadBcfgNames(magicPack["mp0201bm.bcfg"].Data, "mp0201bm.bcfg").Contains("magic") && magicPack.ContainsKey("magic.nsbca"), "pc magic BCFG/NSBCA is missing.");
        Need(ReadBcfgNames(walkPack["mp0201ne.bcfg"].Data, "mp0201ne.bcfg").Contains("hasigo_in") &&
            ReadBcfgNames(walkPack["mp0201ne.bcfg"].Data, "mp0201ne.bcfg").Contains("hasigo_loop") &&
            ReadBcfgNames(walkPack["mp0201ne.bcfg"].Data, "mp0201ne.bcfg").Contains("hasigo_out") &&
            ReadBcfgNames(walkPack["mp0201ne.bcfg"].Data, "mp0201ne.bcfg").Contains("takara"),
            "pc interaction BCFG lost ladder/treasure names.");
        foreach (string name in new string[] { "hasigo_in", "hasigo_loop", "hasigo_out", "takara", "hirou" })
            Need(walkPack.ContainsKey(name + ".nsbca"), "pc interaction pack is missing " + name + ".nsbca.");
        Need(ReadBcfgNames(startPack["mp0201s.bcfg"].Data, "mp0201s.bcfg").Contains("start") && startPack.ContainsKey("start.nsbca"), "pc start BCFG/NSBCA is missing.");
        Dictionary<string, NarcMember> heroIdlePack = ReadMotionPack(Require(mp, "mp0200n.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> heroActionPack = ReadMotionPack(Require(mp, "mp0200b.chr", "chara_mp.gp2"));
        Dictionary<string, NarcMember> heroAttackPack = ReadMotionPack(Require(mp, "mp0200be.chr", "chara_mp.gp2"));
        Need(heroIdlePack.ContainsKey("mp0200n.bcfg") && heroIdlePack.ContainsKey("stand.nsbca"), "Hero-role idle motion pack is incomplete.");
        Need(heroActionPack.ContainsKey("mp0200.bact") && heroAttackPack.ContainsKey("mp0200be.bcfg") &&
            heroAttackPack.ContainsKey("attack1a.nsbca"), "Hero-role action/attack motion packs are incomplete.");

        return "PASS: ROM YDQE " + RomSha + "; decoded chara_pd=" + pdArchive.Members.Count +
            " chara_pc=" + pcArchive.Members.Count + " chara_mp=" + mpArchive.Members.Count +
            "; configurations=" + decodedSamples + " across rigForms=" + rigForms.Count +
            "; decoded USA overlay9 body-size table 5 rows per gender selector; decoded pd stand/stand_cm and pc stand/run/walk/attack/reaction/item/magic/ladder/treasure/start package names; verified USA attack1a BCFG/BCA0 viewer clip, Hero-role mp0200 motion-pack members and named Erinn preset row/parts across both rig archives; strength ring resolves c000 with no p_c000/d_c000 model.";
    }
}
