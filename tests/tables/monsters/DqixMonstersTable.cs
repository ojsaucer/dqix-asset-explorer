// Read-only monster table reader for Dragon Quest IX (USA). It decodes the GPC2 containers with the
// same rules the census uses, then reads mon_data_<lang>.nat, mon_btldata.nat and mon_list_<lang>.nat.
// Nothing is written except the CSV/JSON the driver asks for. Field names follow the published DQIX
// wiki layout and keep its "not established" fields marked raw in the spec, not invented.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixGpcMember
{
    public string Name = "";
    public byte[] Data;
}

public sealed class DqixMonsterRow
{
    public int MonsterNumber, Level, Family, Metal, Kind, Radius1024, HeightFx32, BattleSize4096;
    public int Hp, Mp, Attack, Defence, Agility, Experience, Gold;
    public int Drop1, Drop2, DropChanceStep1, DropChanceStep2;
    public string Name = "", Code = "";
    public int[] Resistances = new int[21];
}

public static class DqixMonstersTable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- container and byte helpers (same rules as tests/census/DqixRomCensus.cs) ----
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int N16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "u16 bounds."); return b[p] | b[p + 1] << 8; }
    static uint G32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 bounds.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
    static void Bounds(byte[] b, int offset, int length) { Need(offset >= 0 && length >= 0 && offset <= b.Length - length, "Range outside the file."); }
    static byte[] Slice(byte[] b, int offset, int length) { Bounds(b, offset, length); byte[] r = new byte[length]; Buffer.BlockCopy(b, offset, r, 0, length); return r; }

    static byte[] Decode(byte[] bytes)
    {
        Need(bytes.Length >= 4, "Compressed stream shorter than its prefix.");
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Need(method <= 4 && length <= 64 * 1024 * 1024, "Unsupported compression type or excessive decoded size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0) { Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length); source += length; target = length; }
        else if (method == 1)
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0) { Bounds(bytes, source, 1); output[target++] = bytes[source++]; }
                    else
                    {
                        Bounds(bytes, source, 2); int first = bytes[source++], second = bytes[source++];
                        int count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        Need(distance <= target && count <= length - target, "Invalid LZ backreference.");
                        for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            Bounds(bytes, source, 1);
            int treeStart = source, treeLength = (bytes[source] + 1) * 2;
            Bounds(bytes, treeStart, treeLength); source += treeLength;
            int node = 1, nibble = 0; uint bits = 0; int available = 0;
            while (target < length)
            {
                if (available == 0) { bits = G32(bytes, source); source += 4; available = 32; }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                Need(node > 0 && node < treeLength, "Invalid Huffman tree node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                Need(child < treeLength, "Huffman child is outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    Need(value < 16, "Invalid four-bit Huffman symbol.");
                    if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                    else { output[target++] |= (byte)(value << 4); nibble = 0; }
                }
            }
        }
        else
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int control = bytes[source++];
                int count = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                Need(count <= length - target, "RLE run exceeds decoded size.");
                if ((control & 128) == 0) { Bounds(bytes, source, count); Buffer.BlockCopy(bytes, source, output, target, count); source += count; target += count; }
                else { Bounds(bytes, source, 1); byte value = bytes[source++]; for (int i = 0; i < count; i++) output[target++] = value; }
            }
        }
        Need(bytes.Length - source <= 3, "Unexplained trailing compressed bytes.");
        return output;
    }

    public static List<DqixGpcMember> ReadGpc(byte[] b)
    {
        Need(b.Length >= 20 && Encoding.ASCII.GetString(b, 0, 4) == "GPC2", "Expected a GPC2 container.");
        int count = N16(b, 4) & 4095, tableOffset = N16(b, 6) * 4;
        int namesOffset = N16(b, 8) * 4, dataOffset = N16(b, 10) * 4;
        uint flags = G32(b, 16);
        Need(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length, "Invalid GPC header.");
        Need((long)(flags & 0x0FFFFFFF) * 4 == b.Length - dataOffset, "GPC payload size mismatch.");
        byte[] table = Decode(Slice(b, tableOffset, namesOffset - tableOffset));
        byte[] names = Decode(Slice(b, namesOffset, dataOffset - namesOffset));
        Need(table.Length == count * 12, "GPC member table size mismatch.");
        List<DqixGpcMember> members = new List<DqixGpcMember>();
        Dictionary<uint, int> byCrc = new Dictionary<uint, int>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, offset, storedLength);
            DqixGpcMember member = new DqixGpcMember();
            member.Data = Decode(Slice(b, offset, storedLength));
            members.Add(member);
            byCrc[G32(table, i * 12)] = i;
        }
        // Names sit in payload order; the table's first word is the CRC of each name, so the name is
        // bound to its member by CRC, not by position.
        int nameAt = 0;
        while (nameAt < names.Length)
        {
            int end = nameAt;
            while (end < names.Length && names[end] != 0) end++;
            if (end == nameAt) break;
            byte[] nameBytes = Slice(names, nameAt, end - nameAt);
            uint crc = NameCrc(nameBytes);
            int index;
            if (byCrc.TryGetValue(crc, out index)) members[index].Name = Encoding.ASCII.GetString(nameBytes);
            nameAt = end + 1;
        }
        return members;
    }

    static uint NameCrc(byte[] bytes)
    {
        uint crc = UInt32.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320U);
        }
        return ~crc;
    }

    static string Text(byte[] file, int stringsStart, int offset)
    {
        int at = stringsStart + offset;
        Need(at >= 0 && at < file.Length, "String offset outside the file.");
        int end = at;
        while (end < file.Length && file[end] != 0) end++;
        return Encoding.ASCII.GetString(file, at, end - at);
    }

    // mon_data_<lang>.nat: head word (count low 12 bits, string bytes high 20), then 28-byte records.
    public static List<DqixMonsterRow> ReadMonData(byte[] file, out int count, out int stringsStart)
    {
        uint head = G32(file, 0);
        count = (int)(head & 0xFFF);
        int stringBytes = (int)(head >> 12);
        Need(count > 0 && count <= 4096, "mon_data count is not bounded.");
        Need(4 + count * 28 + stringBytes == file.Length, "mon_data length does not match count x 28 + strings: "
            + (4 + count * 28 + stringBytes) + " vs " + file.Length);
        stringsStart = 4 + count * 28;
        List<DqixMonsterRow> rows = new List<DqixMonsterRow>();
        for (int i = 0; i < count; i++)
        {
            int at = 4 + i * 28;
            DqixMonsterRow row = new DqixMonsterRow();
            row.Name = Text(file, stringsStart, (int)G32(file, at));
            row.Code = Text(file, stringsStart, (int)G32(file, at + 4));
            row.MonsterNumber = N16(file, at + 8);
            int flags = N16(file, at + 0x0A);
            row.Level = flags & 0x7F;
            row.Family = (flags >> 7) & 0x0F;
            row.Metal = (flags >> 12) & 1;
            row.Radius1024 = (short)N16(file, at + 0x0C);
            row.HeightFx32 = (short)N16(file, at + 0x0E);
            row.Kind = N16(file, at + 0x10);
            row.BattleSize4096 = (short)N16(file, at + 0x12);
            rows.Add(row);
        }
        return rows;
    }

    // mon_btldata.nat: u32 count, then count x 132 bytes. Bit 15 of +0 is set on every record.
    public static Dictionary<int, DqixMonsterRow> ReadBattleData(byte[] file, out int count)
    {
        count = (int)G32(file, 0);
        Need(count > 0 && count <= 4096, "mon_btldata count is not bounded.");
        Need(4 + count * 132 == file.Length, "mon_btldata length does not match count x 132: " + (4 + count * 132) + " vs " + file.Length);
        Dictionary<int, DqixMonsterRow> map = new Dictionary<int, DqixMonsterRow>();
        for (int i = 0; i < count; i++)
        {
            int at = 4 + i * 132;
            DqixMonsterRow row = new DqixMonsterRow();
            row.MonsterNumber = N16(file, at) & 0x7FFF;
            row.DropChanceStep1 = file[at + 2];
            row.DropChanceStep2 = file[at + 3];
            row.Drop1 = N16(file, at + 4);
            row.Drop2 = N16(file, at + 6);
            row.Experience = (int)G32(file, at + 8);
            row.Gold = N16(file, at + 0x0C);
            row.Hp = N16(file, at + 0x5C);
            row.Mp = N16(file, at + 0x5E);
            row.Attack = N16(file, at + 0x60);
            row.Defence = N16(file, at + 0x62);
            row.Agility = N16(file, at + 0x64);
            for (int r = 0; r < 21; r++) row.Resistances[r] = file[at + 0x6C + r];
            map[row.MonsterNumber] = row;
        }
        return map;
    }

    // mon_list_<lang>.nat: head word (count low 12 bits, strings high 20), then 32-byte records.
    public static List<DqixMonsterRow> ReadMonList(byte[] file, out int count)
    {
        uint head = G32(file, 0);
        count = (int)(head & 0xFFF);
        int stringBytes = (int)(head >> 12);
        Need(4 + count * 32 + stringBytes == file.Length, "mon_list length does not match count x 32 + strings: "
            + (4 + count * 32 + stringBytes) + " vs " + file.Length);
        int stringsStart = 4 + count * 32;
        List<DqixMonsterRow> rows = new List<DqixMonsterRow>();
        for (int i = 0; i < count; i++)
        {
            int at = 4 + i * 32;
            DqixMonsterRow row = new DqixMonsterRow();
            row.Code = Text(file, stringsStart, (int)G32(file, at + 4));
            row.Name = Text(file, stringsStart, (int)G32(file, at + 8));
            row.MonsterNumber = N16(file, at + 0x0C);
            rows.Add(row);
        }
        return rows;
    }

    public static string Run(string romRoot, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string dataDir = romRoot;
        byte[] monDataGp2 = File.ReadAllBytes(Path.Combine(dataDir, "mon_data.gp2"));
        byte[] monListGp2 = File.ReadAllBytes(Path.Combine(dataDir, "mon_list.gp2"));
        byte[] monBtl = File.ReadAllBytes(Path.Combine(dataDir, "mon_btldata.nat"));

        List<DqixGpcMember> dataMembers = ReadGpc(monDataGp2);
        List<DqixGpcMember> listMembers = ReadGpc(monListGp2);
        DqixGpcMember dataEn = null, listEn = null;
        foreach (DqixGpcMember m in dataMembers) if (m.Name == "mon_data_en.nat") dataEn = m;
        foreach (DqixGpcMember m in listMembers) if (m.Name == "mon_list_en.nat") listEn = m;
        Need(dataEn != null && listEn != null, "English monster members are missing.");

        int dataCount, stringsStart, btlCount, listCount;
        List<DqixMonsterRow> data = ReadMonData(dataEn.Data, out dataCount, out stringsStart);
        Dictionary<int, DqixMonsterRow> battle = ReadBattleData(monBtl, out btlCount);
        List<DqixMonsterRow> list = ReadMonList(listEn.Data, out listCount);

        // Join: mon_data order defines rows; battle data by monster number; list codes are keyed by number.
        Dictionary<int, string> codeByName = new Dictionary<int, string>();
        foreach (DqixMonsterRow row in list) if (!codeByName.ContainsKey(row.MonsterNumber)) codeByName[row.MonsterNumber] = row.Code;
        int joined = 0, missing = 0;
        List<DqixMonsterRow> rows = new List<DqixMonsterRow>();
        foreach (DqixMonsterRow row in data)
        {
            DqixMonsterRow b;
            if (!battle.TryGetValue(row.MonsterNumber, out b)) { missing++; continue; }
            joined++;
            row.Hp = b.Hp; row.Mp = b.Mp; row.Attack = b.Attack; row.Defence = b.Defence; row.Agility = b.Agility;
            row.Experience = b.Experience; row.Gold = b.Gold;
            row.Drop1 = b.Drop1; row.Drop2 = b.Drop2;
            row.DropChanceStep1 = b.DropChanceStep1; row.DropChanceStep2 = b.DropChanceStep2;
            row.Resistances = b.Resistances;
            string code;
            if (codeByName.TryGetValue(row.MonsterNumber, out code)) row.Code = code;
            rows.Add(row);
        }

        string csvPath = Path.Combine(outDir, "monsters.csv");
        string[] columns = { "monster_number", "name", "code", "level", "family", "metal", "kind", "radius_1024",
            "height_fx32", "battle_size_4096", "hp", "mp", "attack", "defence", "agility", "experience", "gold",
            "drop_1", "drop_2", "drop_chance_step_1", "drop_chance_step_2", "resistances_21" };
        StringBuilder csv = new StringBuilder();
        csv.AppendLine(String.Join(",", columns));
        List<Dictionary<string, object>> json = new List<Dictionary<string, object>>();
        foreach (DqixMonsterRow row in rows)
        {
            string resistance = String.Join(" ", Array.ConvertAll(row.Resistances, delegate (int v) { return v.ToString(Inv); }));
            object[] values = { row.MonsterNumber, row.Name, row.Code, row.Level, row.Family, row.Metal, row.Kind,
                row.Radius1024, row.HeightFx32, row.BattleSize4096, row.Hp, row.Mp, row.Attack, row.Defence, row.Agility,
                row.Experience, row.Gold, row.Drop1, row.Drop2, row.DropChanceStep1, row.DropChanceStep2, resistance };
            csv.AppendLine(String.Join(",", Array.ConvertAll(values, delegate (object v) { return Csv(v); })));
            Dictionary<string, object> item = new Dictionary<string, object>();
            for (int i = 0; i < columns.Length; i++) item[columns[i]] = values[i];
            json.Add(item);
        }
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        File.WriteAllText(Path.Combine(outDir, "monsters.json"), serializer.Serialize(json), new UTF8Encoding(false));

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["MonDataRecords"] = dataCount;
        summary["MonDataStringsStart"] = stringsStart;
        summary["MonDataStringsBytes"] = dataEn.Data.Length - stringsStart;
        summary["MonBattleDataRecords"] = btlCount;
        summary["MonListRecords"] = listCount;
        summary["Joined"] = joined;
        summary["MissingBattleData"] = missing;
        summary["Rows"] = rows.Count;
        summary["DistinctNumbers"] = countDistinctNumbers(rows);
        summary["Csv"] = csvPath;
        string summaryPath = Path.Combine(outDir, "monsters-summary.json");
        File.WriteAllText(summaryPath, serializer.Serialize(summary), new UTF8Encoding(false));

        WriteSample(rows);
        return summaryPath;
    }

    static int countDistinctNumbers(List<DqixMonsterRow> rows)
    {
        HashSet<int> seen = new HashSet<int>();
        foreach (DqixMonsterRow row in rows) seen.Add(row.MonsterNumber);
        return seen.Count;
    }

    static string Csv(object value)
    {
        string text = value == null ? "" : Convert.ToString(value, Inv);
        if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 && text.IndexOf('\n') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static void WriteSample(List<DqixMonsterRow> rows)
    {
        int[] wanted = { 1, 2, 3, 6, 17, 91, 211, 271 };
        foreach (int number in wanted)
        {
            foreach (DqixMonsterRow row in rows)
            {
                if (row.MonsterNumber != number) continue;
                Console.WriteLine("sample " + number + ": " + row.Name + " code=" + row.Code + " lvl=" + row.Level
                    + " fam=" + row.Family + " kind=" + row.Kind + " HP=" + row.Hp + " MP=" + row.Mp + " ATK=" + row.Attack
                    + " DEF=" + row.Defence + " AGI=" + row.Agility + " EXP=" + row.Experience + " G=" + row.Gold
                    + " drops=" + row.Drop1 + "/" + row.Drop2 + " steps=" + row.DropChanceStep1 + "/" + row.DropChanceStep2);
            }
        }
    }
}
