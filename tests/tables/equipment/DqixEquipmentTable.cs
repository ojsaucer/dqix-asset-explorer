// Equipment stats table for Dragon Quest IX (USA). The tool reads the retail ROM through the
// census offsets, opens the itemdt_*.gp2 containers with a frozen GPC2 reader, decodes one member,
// and joins the entry names to the item names. Probe mode prints the head words and the stride
// evidence before any field is decoded, so a layout claim is only made when the bytes agree.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public sealed class DqixEquipRow
{
    public string Category, Name = "", ItemName = "";
    public int EntryIndex, ItemId = -1, Attack = -1, Defence = -1, Block = -1, Evasion = -1, Critical = -1;
    public int Deftness = -1, Agility = -1, MagicalMight = -1, WeaponKind = -1, Vocations = -1, Coup = -1;
    public bool Male, Female;
    public uint Word0, Word1, Word2;
}

public static class DqixEquipmentTable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const int MaxDecoded = 4 * 1024 * 1024;

    static readonly string[] Categories = new string[] { "w", "s", "b", "u", "h", "a", "l", "d" };
    static readonly Dictionary<string, string> CategoryName = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "w", "weapon" }, { "s", "shield" }, { "b", "body" }, { "u", "legwear" },
        { "h", "head" }, { "a", "gloves" }, { "l", "footwear" }, { "d", "accessory" }
    };

    // ---- census ---------------------------------------------------------------------------

    static Dictionary<string, string[]> ReadCensus(string path)
    {
        Dictionary<string, string[]> rows = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string[] lines = File.ReadAllLines(path);
        string[] head = Split(lines[0]);
        int pathAt = -1, offsetAt = -1, sizeAt = -1, indexAt = -1, memberAt = -1;
        for (int i = 0; i < head.Length; i++)
        {
            if (head[i] == "path") pathAt = i;
            if (head[i] == "offset") offsetAt = i;
            if (head[i] == "size") sizeAt = i;
            if (head[i] == "member_index") indexAt = i;
            if (head[i] == "member_name") memberAt = i;
        }
        for (int i = 1; i < lines.Length; i++)
        {
            string[] f = Split(lines[i]);
            if (f.Length <= Math.Max(Math.Max(pathAt, offsetAt), Math.Max(sizeAt, indexAt))) continue;
            if (f[offsetAt].Length == 0 || f[sizeAt].Length == 0) continue;
            if (!rows.ContainsKey(f[pathAt]))
            {
                rows.Add(f[pathAt], new string[] { f[offsetAt], f[sizeAt], f[indexAt], memberAt < f.Length ? f[memberAt] : "" });
            }
        }
        return rows;
    }

    static string[] Split(string line)
    {
        // The census has no quoted fields, so a plain split is exact.
        return line.Split(',');
    }

    static byte[] ReadContainer(string romPath, Dictionary<string, string[]> census, string path)
    {
        string[] row;
        if (!census.TryGetValue(path, out row)) throw new InvalidDataException("The census has no row for " + path + ".");
        long offset = Int64.Parse(row[0], Inv), size = Int64.Parse(row[1], Inv);
        if (size <= 0 || size > 32 * 1024 * 1024) throw new InvalidDataException("Refusing an implausible container size for " + path + ".");
        byte[] bytes = new byte[size];
        using (FileStream stream = new FileStream(romPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            stream.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < bytes.Length)
            {
                int n = stream.Read(bytes, read, bytes.Length - read);
                if (n <= 0) throw new InvalidDataException("The ROM ends inside " + path + ".");
                read += n;
            }
        }
        return bytes;
    }

    static byte[] Member(string romPath, Dictionary<string, string[]> census, string containerPath, string wanted)
    {
        byte[] container = ReadContainer(romPath, census, containerPath);
        List<byte[]> members = GpcRead(container);
        if (members == null) throw new InvalidDataException(containerPath + " is not a GPC1/GPC2 container.");
        string[] row;
        int index = censusTryIndex(census, containerPath, wanted, out row);
        if (index >= 0 && index < members.Count) return members[index];
        throw new InvalidDataException("Member " + wanted + " is not at index " + index + " of " + containerPath + ".");
    }

    static int censusTryIndex(Dictionary<string, string[]> census, string containerPath, string member, out string[] row)
    {
        string key = containerPath + "!" + member;
        if (census.TryGetValue(key, out row))
        {
            int index;
            if (Int32.TryParse(row[2], NumberStyles.Integer, Inv, out index)) return index;
        }
        return -1;
    }

    // ---- container (frozen copy of the application's GPC reader) ---------------------------

    static List<byte[]> GpcRead(byte[] b)
    {
        if (b.Length < 20) return null;
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        if (signature != "GPC1" && signature != "GPC2") return null;
        int count = U16(b, 4) & 4095, tableOffset = U16(b, 6) * 4;
        int namesOffset = U16(b, 8) * 4, dataOffset = U16(b, 10) * 4;
        uint flags = G32(b, 16);
        if (tableOffset != 20 || namesOffset < tableOffset || dataOffset < namesOffset || dataOffset > b.Length) return null;
        if ((flags >> 29) != 0 || (long)(flags & 0x0FFFFFFF) * 4 != b.Length - dataOffset) return null;
        byte[] table = signature == "GPC2" ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset)) : Slice(b, tableOffset, namesOffset - tableOffset);
        if (table.Length != count * 12) return null;
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<byte[]> result = new List<byte[]>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            if (offset < 0 || storedLength < 0 || offset > b.Length - storedLength) return null;
            byte[] stored = Slice(b, offset, storedLength);
            result.Add(uncompressed ? stored : GpcDecode(stored));
        }
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        if (bytes.Length < 4) throw new InvalidDataException("compressed member is too short");
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        if (method > 3 || length <= 0 || length > MaxDecoded) throw new InvalidDataException("unsupported compression method or size");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            if (length != bytes.Length - 4) throw new InvalidDataException("stored length mismatch");
            Buffer.BlockCopy(bytes, 4, output, 0, length);
            return output;
        }
        if (method != 1) throw new InvalidDataException("compression method " + method + " is not decoded by this tool");
        while (target < length)
        {
            int flags = bytes[source++];
            for (int bit = 7; bit >= 0 && target < length; bit--)
            {
                if ((flags & (1 << bit)) == 0) output[target++] = bytes[source++];
                else
                {
                    int first = bytes[source++], second = bytes[source++];
                    int run = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                    if (distance > target || run > length - target) throw new InvalidDataException("invalid backreference");
                    for (int i = 0; i < run; i++) { output[target] = output[target - distance]; target++; }
                }
            }
        }
        return output;
    }

    // ---- names table ----------------------------------------------------------------------

    // itemname_en.nat: u16 count, u16 not established, count x 16 bytes, then the strings.
    // Record field 3 (bytes +0x0C) is the item id; fields 0 and 1 are string offsets.
    static Dictionary<int, string> ReadItemNames(byte[] b)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        int count = U16(b, 0);
        if (count <= 0 || count > 4000) throw new InvalidDataException("item name count " + count + " is implausible");
        int baseAt = 4 + count * 16;
        for (int i = 0; i < count; i++)
        {
            int record = 4 + i * 16;
            int id = (int)U32(b, record + 12);
            int offset = (int)U32(b, record);
            string text = CString(b, baseAt + offset);
            if (text.Length > 0) names[id] = text;
        }
        return names;
    }

    static string CString(byte[] b, int at)
    {
        if (at < 0 || at >= b.Length) return "";
        StringBuilder text = new StringBuilder();
        while (at < b.Length && b[at] != 0 && b[at] >= 0x20 && b[at] <= 0x7E) { text.Append((char)b[at]); at++; }
        return text.ToString();
    }

    // ---- probe ----------------------------------------------------------------------------

    public static string Probe(string romPath, string censusPath, string outDir)
    {
        Directory.CreateDirectory(outDir);
        Dictionary<string, string[]> census = ReadCensus(censusPath);
        StringBuilder report = new StringBuilder();
        Dictionary<int, string> names = null;
        try { names = ReadItemNames(Member(romPath, census, "data/data/prm/itemname.gp2", "itemname_en.nat")); }
        catch (Exception error) { report.AppendLine("names: " + Short(error)); }
        if (names != null) report.AppendLine("names: " + names.Count + " ids; first 3: " + FirstNames(names));
        foreach (string c in Categories)
        {
            string container = "data/data/prm/itemdt_" + c + ".gp2";
            string member = "itemdt_" + c + "_en.nat";
            try
            {
                byte[] b = Member(romPath, census, container, member);
                File.WriteAllBytes(Path.Combine(outDir, "itemdt_" + c + "_en.bin"), b);
                report.AppendLine("category " + c + " (" + CategoryName[c] + "): " + b.Length + " B");
                report.AppendLine("  head: " + Hex(b, 0, 32));
                report.AppendLine("  u32 at +0x00 " + U32(b, 0) + ", +0x04 " + U32(b, 4) + ", +0x08 " + U32(b, 8) + ", +0x0C " + U32(b, 12));
                int namesLen = (int)U32(b, 8);
                report.AppendLine("  namesLen(+0x08) " + namesLen + ", entries start " + (b.Length - namesLen));
                int records = U16(b, 0) & 0x0FFF;
                report.AppendLine("  count(+0x00 bits 0-11) " + records + ", 64*count+100 " + (64 * records + 100));
                StringBuilder ids = new StringBuilder();
                for (int k = 0; k < 6; k++)
                {
                    int at = 32 + k * 32 + 4;
                    if (at + 4 > b.Length) break;
                    ids.Append(U32(b, at)).Append(' ');
                }
                report.AppendLine("  record ids at 32+32k+4: " + ids);
                StringBuilder words = new StringBuilder();
                for (int k = 0; k < 3; k++)
                {
                    int at = 32 * records + k * 32;
                    words.Append("entry " + k + " at " + at + ":");
                    for (int w = 0; w < 8; w++) words.Append(' ').Append(G32(b, at + w * 4).ToString("X8", Inv));
                    words.Append("  |  ");
                }
                report.AppendLine("  " + words);
                StringBuilder tail = new StringBuilder();
                int start = Math.Max(0, b.Length - namesLen);
                tail.Append(b.Length - start).Append(" B from ").Append(start).Append(": ");
                tail.Append(CString(b, start)).Append(" | ").Append(CString(b, start + 12));
                report.AppendLine("  names block: " + tail);
            }
            catch (Exception error) { report.AppendLine("category " + c + ": " + Short(error)); }
        }
        string path = Path.Combine(outDir, "probe.txt");
        File.WriteAllText(path, report.ToString());
        return path;
    }

    // ---- table ---------------------------------------------------------------------------

    // Layout proved on the USA ROM: u16 at +0x00 bits 0-11 = record count N, u32 at +0x08 =
    // names block length L. Records occupy 32..32+32N, equipment entries start at 32N (entry 0
    // shares its first 32 bytes with the last record), entries end at 64N, 100 bytes are not read,
    // and the names block ends the file: 64N + 100 + L == file length in all eight categories.
    public static string Run(string romPath, string censusPath, string outDir)
    {
        Directory.CreateDirectory(outDir);
        Dictionary<string, string[]> census = ReadCensus(censusPath);
        List<DqixEquipRow> rows = new List<DqixEquipRow>();
        List<Dictionary<string, object>> summary = new List<Dictionary<string, object>>();
        int nonzeroWord6 = 0, nonzeroWord7 = 0;

        foreach (string c in Categories)
        {
            string container = "data/data/prm/itemdt_" + c + ".gp2";
            string member = "itemdt_" + c + "_en.nat";
            byte[] b;
            try { b = Member(romPath, census, container, member); }
            catch (Exception error)
            {
                summary.Add(new Dictionary<string, object> { { "category", CategoryName[c] }, { "letter", c }, { "refusal", Short(error) } });
                continue;
            }
            int n = U16(b, 0) & 0x0FFF;
            int namesLength = (int)U32(b, 8);
            int namesAt = 64 * n + 100;
            bool layout = namesAt + namesLength == b.Length;
            if (!layout) throw new InvalidDataException("category " + c + ": 64N+100+L does not equal the file length");
            List<string> names = BlockNames(b, namesAt, namesLength);
            if (names.Count != n) throw new InvalidDataException("category " + c + ": " + names.Count + " names for " + n + " entries");
            for (int k = 0; k < n; k++)
            {
                int at = 32 * n + 32 * k;
                DqixEquipRow row = new DqixEquipRow();
                row.Category = CategoryName[c]; row.EntryIndex = k; row.Name = names[k];
                uint w0 = G32(b, at), w1 = G32(b, at + 4), w2 = G32(b, at + 8);
                uint w3 = G32(b, at + 12), w4 = G32(b, at + 16), w5 = G32(b, at + 20);
                uint w6 = G32(b, at + 24), w7 = G32(b, at + 28);
                row.Word0 = w0; row.Word1 = w1; row.Word2 = w2;
                row.Attack = (int)(w5 & 0x3FF);
                row.Defence = (int)((w5 >> 10) & 0x3FF);
                row.Block = (int)(w6 & 0x3FF);
                row.Evasion = (int)((w6 >> 10) & 0x3FF);
                row.Critical = (int)((w6 >> 20) & 0x3FF);
                row.Deftness = (int)(w7 & 0x3FF);
                row.Agility = (int)((w7 >> 10) & 0x3FF);
                row.MagicalMight = (int)((w7 >> 20) & 0x3FF);
                row.WeaponKind = (int)((w3 >> 7) & 0xF);
                row.Vocations = (int)(w4 & 0xFFF);
                row.Coup = (int)((w4 >> 20) & 0x7F);
                row.Male = (w4 & (1u << 27)) != 0;
                row.Female = (w4 & (1u << 28)) != 0;
                if (w6 != 0) nonzeroWord6++;
                if (w7 != 0) nonzeroWord7++;
                rows.Add(row);
            }
            summary.Add(new Dictionary<string, object>
            {
                { "category", CategoryName[c] }, { "letter", c }, { "file", container + "!" + member },
                { "bytes", b.Length }, { "count", n }, { "names", names.Count },
                { "layout", "64N+100+L == file length (" + namesAt + "+" + namesLength + ")" },
                { "entriesAt", 32 * n }, { "firstEntry", names[0] }
            });
        }

        string csv = Path.Combine(outDir, "equipment.csv");
        using (StreamWriter writer = new StreamWriter(csv, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("category,entry_index,name,attack,defence,block_chance_tenth_pct,evasion_tenth_pct,critical_tenth_pct,deftness,agility,magical_might,weapon_kind,vocations_mask,coup_bonus,male_allowed,female_allowed,raw_word_0,raw_word_1,raw_word_2");
            foreach (DqixEquipRow r in rows)
            {
                writer.WriteLine(String.Join(",", new string[]
                {
                    r.Category, r.EntryIndex.ToString(Inv), Quote(r.Name), r.Attack.ToString(Inv), r.Defence.ToString(Inv),
                    r.Block.ToString(Inv), r.Evasion.ToString(Inv), r.Critical.ToString(Inv), r.Deftness.ToString(Inv),
                    r.Agility.ToString(Inv), r.MagicalMight.ToString(Inv), r.WeaponKind.ToString(Inv), r.Vocations.ToString(Inv),
                    r.Coup.ToString(Inv), r.Male ? "1" : "0", r.Female ? "1" : "0",
                    r.Word0.ToString(Inv), r.Word1.ToString(Inv), r.Word2.ToString(Inv)
                }));
            }
        }

        string json = Path.Combine(outDir, "equipment.json");
        StringBuilder text = new StringBuilder();
        text.Append("{\n  \"schema\": \"dqix-equipment-1\",\n  \"categories\": [\n");
        for (int i = 0; i < summary.Count; i++)
        {
            text.Append("    ").Append(Json(summary[i])).Append(i + 1 < summary.Count ? ",\n" : "\n");
        }
        text.Append("  ],\n  \"rows\": [\n");
        for (int i = 0; i < rows.Count; i++)
        {
            DqixEquipRow r = rows[i];
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["category"] = r.Category; o["entry_index"] = r.EntryIndex; o["name"] = r.Name;
            o["attack"] = r.Attack; o["defence"] = r.Defence;
            o["block_chance_tenth_pct"] = r.Block; o["evasion_tenth_pct"] = r.Evasion; o["critical_tenth_pct"] = r.Critical;
            o["deftness"] = r.Deftness; o["agility"] = r.Agility; o["magical_might"] = r.MagicalMight;
            o["weapon_kind"] = r.WeaponKind; o["vocations_mask"] = r.Vocations; o["coup_bonus"] = r.Coup;
            o["male_allowed"] = r.Male; o["female_allowed"] = r.Female;
            o["raw_word_0"] = r.Word0; o["raw_word_1"] = r.Word1; o["raw_word_2"] = r.Word2;
            text.Append("    ").Append(Json(o)).Append(i + 1 < rows.Count ? ",\n" : "\n");
        }
        text.Append("  ]\n}\n");
        File.WriteAllText(json, text.ToString(), new UTF8Encoding(false));

        Dictionary<string, object> result = new Dictionary<string, object>();
        result["schema"] = "dqix-equipment-summary-1";
        result["rom"] = romPath;
        result["census"] = censusPath;
        result["categories"] = summary.Count;
        result["rows"] = rows.Count;
        result["entriesWithWord6"] = nonzeroWord6;
        result["entriesWithWord7"] = nonzeroWord7;
        result["csv"] = csv;
        result["json"] = json;
        string summaryPath = Path.Combine(outDir, "equipment-summary.json");
        File.WriteAllText(summaryPath, "{\n" + String.Join(",\n", new string[]
        {
            "  \"schema\": \"dqix-equipment-summary-1\"",
            "  \"rom\": " + Quote(romPath),
            "  \"census\": " + Quote(censusPath),
            "  \"categories\": " + summary.Count.ToString(Inv),
            "  \"rows\": " + rows.Count.ToString(Inv),
            "  \"entriesWithWord6\": " + nonzeroWord6.ToString(Inv),
            "  \"entriesWithWord7\": " + nonzeroWord7.ToString(Inv),
            "  \"csv\": " + Quote(csv),
            "  \"json\": " + Quote(json),
            "  \"detail\": " + JsonArray(summary)
        }) + "\n}\n", new UTF8Encoding(false));
        return summaryPath;
    }

    static List<string> BlockNames(byte[] b, int at, int length)
    {
        List<string> names = new List<string>();
        int end = at + length, cursor = at;
        while (cursor < end)
        {
            StringBuilder text = new StringBuilder();
            while (cursor < end && b[cursor] != 0) { text.Append((char)b[cursor]); cursor++; }
            cursor++;
            // The name text is markup: "<1>" is an apostrophe, so "soldier<1>s sword" reads "soldier's sword".
            names.Add(text.ToString().Replace("<1>", "'"));
        }
        return names;
    }

    static string JsonArray(List<Dictionary<string, object>> items)
    {
        StringBuilder text = new StringBuilder("[");
        for (int i = 0; i < items.Count; i++) { if (i > 0) text.Append(", "); text.Append(Json(items[i])); }
        return text.Append(']').ToString();
    }

    static string Json(Dictionary<string, object> map)
    {
        StringBuilder text = new StringBuilder("{");
        bool first = true;
        foreach (KeyValuePair<string, object> pair in map)
        {
            if (!first) text.Append(", ");
            first = false;
            text.Append(Quote(pair.Key)).Append(": ");
            if (pair.Value is string) text.Append(Quote((string)pair.Value));
            else if (pair.Value is bool) text.Append((bool)pair.Value ? "true" : "false");
            else text.Append(Convert.ToString(pair.Value, Inv));
        }
        return text.Append('}').ToString();
    }

    static string Quote(string value)
    {
        if (value == null) return "\"\"";
        StringBuilder text = new StringBuilder("\"");
        foreach (char ch in value)
        {
            if (ch == '"' || ch == '\\') text.Append('\\').Append(ch);
            else if (ch < 0x20) text.Append(' ');
            else text.Append(ch);
        }
        return text.Append('"').ToString();
    }

    static string FirstNames(Dictionary<int, string> names)
    {
        List<int> keys = new List<int>(names.Keys);
        keys.Sort();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < keys.Count && i < 3; i++) text.Append(keys[i].ToString(Inv)).Append("=").Append(names[keys[i]]).Append("; ");
        return text.ToString();
    }

    static string Hex(byte[] b, int at, int take)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < take && at + i < b.Length; i++) { if (i > 0) text.Append(' '); text.Append(b[at + i].ToString("X2", Inv)); }
        return text.ToString();
    }

    static string Short(Exception error)
    {
        string message = error.Message.Replace("\r", " ").Replace("\n", " ");
        return message.Length <= 160 ? message : message.Substring(0, 160);
    }

    static int U16(byte[] b, int p)
    {
        if (p < 0 || p > b.Length - 2) throw new InvalidDataException("field bounds");
        return b[p] | b[p + 1] << 8;
    }

    static long U32(byte[] b, int p)
    {
        if (p < 0 || p > b.Length - 4) throw new InvalidDataException("field bounds");
        return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    static uint G32(byte[] b, int p) { return (uint)U32(b, p); }

    static byte[] Slice(byte[] b, int offset, int length)
    {
        if (offset < 0 || length < 0 || offset > b.Length - length) throw new InvalidDataException("slice outside the source");
        byte[] slice = new byte[length];
        Buffer.BlockCopy(b, offset, slice, 0, length);
        return slice;
    }
}
