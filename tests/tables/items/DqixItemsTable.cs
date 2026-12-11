// Items table reader. It decodes the GPC2 packages the USA ROM stores under data/data/prm with a
// frozen copy of the census GPC reader, parses the item-name table (itemname.gp2), and writes
// items.csv and items.json. The item data tables (itemdt_*.gp2) and the sort table (itemsort.gp2)
// are measured and reported as raw where their layout is not proved. Read-only: it writes only to
// the output folder it is given.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixItemRow
{
    public int ItemId, RecordIndex, Grammar, Raw10;
    public string Name = "", Plural = "", Source = "";
    public long NameOffset, PluralOffset;
}

public static class DqixItemsTable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static string Run(string prmDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string namePath = Path.Combine(prmDir, "itemname.gp2");
        if (!File.Exists(namePath)) throw new FileNotFoundException("itemname.gp2 is missing.", namePath);

        List<Member> members = GpcRead(File.ReadAllBytes(namePath));
        Member en = null;
        foreach (Member m in members) if (m.Name.IndexOf("itemname_en", StringComparison.Ordinal) >= 0) en = m;
        if (en == null) throw new InvalidDataException("itemname.gp2 holds no itemname_en member.");

        int count = N16(en.Data, 0);
        int baseOffset = 4 + count * 16;
        List<DqixItemRow> rows = new List<DqixItemRow>();
        int minId = Int32.MaxValue, maxId = 0;
        List<string> herbs = new List<string>();
        for (int i = 0; i < count; i++)
        {
            int rec = 4 + i * 16;
            if (rec + 16 > baseOffset) throw new InvalidDataException("The name records overlap the string block.");
            DqixItemRow row = new DqixItemRow();
            row.RecordIndex = i;
            row.NameOffset = G32(en.Data, rec);
            row.PluralOffset = G32(en.Data, rec + 4);
            row.Grammar = N16(en.Data, rec + 8);
            row.Raw10 = N16(en.Data, rec + 10);
            row.ItemId = N16(en.Data, rec + 12);
            row.Name = Text(en.Data, baseOffset + (int)row.NameOffset);
            row.Plural = Text(en.Data, baseOffset + (int)row.PluralOffset);
            row.Source = "data/data/prm/itemname.gp2!itemname_en.nat";
            if (row.ItemId < minId) minId = row.ItemId;
            if (row.ItemId > maxId) maxId = row.ItemId;
            if (row.Name.IndexOf("herb", StringComparison.OrdinalIgnoreCase) >= 0 && herbs.Count < 8)
                herbs.Add("0x" + row.ItemId.ToString("X4", Inv) + " " + row.Name);
            rows.Add(row);
        }

        StringBuilder csv = new StringBuilder();
        csv.AppendLine("item_id,name,plural,grammar,raw_0x10,name_offset,plural_offset,record_index,source_path");
        foreach (DqixItemRow row in rows)
        {
            csv.Append(row.ItemId.ToString(Inv)).Append(',')
               .Append(Escape(row.Name)).Append(',')
               .Append(Escape(row.Plural)).Append(',')
               .Append(row.Grammar.ToString(Inv)).Append(',')
               .Append(row.Raw10.ToString(Inv)).Append(',')
               .Append(row.NameOffset.ToString(Inv)).Append(',')
               .Append(row.PluralOffset.ToString(Inv)).Append(',')
               .Append(row.RecordIndex.ToString(Inv)).Append(',')
               .Append(row.Source).AppendLine();
        }
        string csvPath = Path.Combine(outDir, "items.csv");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "GPC2 members decoded with a frozen copy of the census GPC reader; names read from itemname_en.nat.";
        summary["TableId"] = "data/data/prm/itemname.gp2!itemname_en.nat";
        summary["RecordCount"] = count;
        summary["RecordSize"] = 16;
        summary["RecordBase"] = 4;
        summary["StringBase"] = baseOffset;
        summary["ItemIdMin"] = "0x" + minId.ToString("X4", Inv);
        summary["ItemIdMax"] = "0x" + maxId.ToString("X4", Inv);
        summary["FirstRecord"] = rows.Count > 0 ? rows[0].Name + " 0x" + rows[0].ItemId.ToString("X4", Inv) : "";
        summary["HerbNames"] = herbs;
        summary["Rows"] = rows.Count;
        List<string> proofs = new List<string>();
        foreach (int id in new int[] { 0x2F8A, 0x2F8B, 0x55F0, 0x55F4, 0x4E24 })
            foreach (DqixItemRow row in rows)
                if (row.ItemId == id) proofs.Add("0x" + id.ToString("X4", Inv) + " " + row.Name);
        summary["Proofs"] = proofs;
        summary["SortRecords"] = sortRecords;
        string jsonPath = Path.Combine(outDir, "items.json");
        File.WriteAllText(jsonPath, Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("items: " + count + " records, ids 0x" + minId.ToString("X4", Inv) + "..0x" + maxId.ToString("X4", Inv));
        Console.WriteLine("first: " + (rows.Count > 0 ? rows[0].Name + " (0x" + rows[0].ItemId.ToString("X4", Inv) + ")" : "none"));
        foreach (string herb in herbs) Console.WriteLine("herb: " + herb);
        Console.WriteLine("csv: " + csvPath);

        // Raw measurements of the other two families, so the doc states counts rather than guesses.
        Measure("itemdt.gp2", prmDir, "itemdt_en");
        foreach (string c in new string[] { "w", "s", "b", "u", "h", "a", "l", "d", "t" })
            Measure("itemdt_" + c + ".gp2", prmDir, "itemdt_" + c + "_en");
        MeasureSort(prmDir);
        return jsonPath;
    }

    // One decoded GPC2 member by name fragment. Exposed so a probe can read the raw tables without a
    // second copy of the container reader.
    public static byte[] DecodedMember(string gp2Path, string namePart)
    {
        foreach (Member m in GpcRead(File.ReadAllBytes(gp2Path)))
            if (m.Name.IndexOf(namePart, StringComparison.Ordinal) >= 0) return m.Data;
        throw new InvalidDataException("No member named like " + namePart + " in " + gp2Path + ".");
    }
    static void Measure(string file, string prmDir, string memberName)
    {
        string path = Path.Combine(prmDir, file);
        if (!File.Exists(path)) { Console.WriteLine(file + ": missing"); return; }
        Member en = null;
        foreach (Member m in GpcRead(File.ReadAllBytes(path))) if (m.Name.IndexOf(memberName, StringComparison.Ordinal) >= 0) en = m;
        if (en == null) { Console.WriteLine(file + ": no " + memberName + " member"); return; }
        int firstIdAt = -1;
        for (int p = 0; p + 1 < en.Data.Length; p++) if (N16(en.Data, p) == 0x2F8A) { firstIdAt = p; break; }
        Console.WriteLine(file + "/" + en.Name + ": decoded " + en.Data.Length + ", first 0x2F8A at " + firstIdAt +
            (firstIdAt >= 0 ? ", aligned record starts " + (firstIdAt - 4) + " (mod 32 = " + (firstIdAt - 4) % 32 + ")" : ""));
    }

    static int sortRecords;
    static void MeasureSort(string prmDir)
    {
        string path = Path.Combine(prmDir, "itemsort.gp2");
        if (!File.Exists(path)) { Console.WriteLine("itemsort.gp2: missing"); return; }
        Member en = null;
        foreach (Member m in GpcRead(File.ReadAllBytes(path))) if (m.Name.IndexOf("itemsort_en", StringComparison.Ordinal) >= 0) en = m;
        if (en == null) return;
        int records = 0;
        for (int p = 0; p + 4 <= en.Data.Length; p++)
            if (en.Data[p] == 0x67 && en.Data[p + 1] == 0x00 && en.Data[p + 2] == 0x05) records++;
        sortRecords = records;
        Console.WriteLine("itemsort_en: decoded " + en.Data.Length + ", tag-0x67 count-5 records " + records);
    }

    static string Escape(string text)
    {
        if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 && text.IndexOf('\n') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static string Text(byte[] data, int offset)
    {
        if (offset < 0 || offset >= data.Length) return "";
        int end = offset;
        while (end < data.Length && data[end] != 0) end++;
        return Encoding.ASCII.GetString(data, offset, Math.Min(end - offset, 120));
    }

    sealed class Member
    {
        public string Name;
        public byte[] Data;
        public int Length, Offset, Index;
    }

    static List<Member> GpcRead(byte[] b)
    {
        Require(b.Length <= 128 * 1024 * 1024, "GPC input exceeds the bounded limit.");
        Bounds(b, 0, 20);
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        Require(signature == "GPC1" || signature == "GPC2", "Expected a GPC1/GPC2 container, saw " + signature + ".");
        int count = N16(b, 4) & 4095, tableOffset = N16(b, 6) * 4;
        int namesOffset = N16(b, 8) * 4, dataOffset = N16(b, 10) * 4;
        uint flags = G32(b, 16);
        Require(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length,
            "Invalid GPC header/table boundaries.");
        byte[] table, names;
        if (signature == "GPC2")
        {
            table = GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset));
            names = GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset));
        }
        else
        {
            table = Slice(b, tableOffset, namesOffset - tableOffset);
            names = Slice(b, namesOffset, dataOffset - namesOffset);
        }
        Require(table.Length == count * 12, "GPC member table count/size mismatch.");
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        for (int i = 0; i < count; i++)
        {
            Member member = new Member();
            member.Index = i;
            member.Offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            member.Length = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, member.Offset, member.Length);
            result.Add(member);
        }
        List<Member> physical = new List<Member>(result);
        physical.Sort(delegate (Member a, Member c) { return a.Offset.CompareTo(c.Offset); });
        int nameOffset = 0, previousEnd = dataOffset;
        Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        foreach (Member member in physical)
        {
            Require(member.Offset >= previousEnd, "Overlapping GPC members.");
            previousEnd = member.Offset + member.Length;
            int end = nameOffset;
            while (end < names.Length && names[end] != 0) end++;
            Require(end > nameOffset && end < names.Length, "Missing/unterminated GPC filename.");
            member.Name = encoding.GetString(Slice(names, nameOffset, end - nameOffset));
            nameOffset = end + 1;
            byte[] stored = Slice(b, member.Offset, member.Length);
            member.Data = uncompressed ? stored : GpcDecode(stored);
        }
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 1 && length <= 128 * 1024 * 1024, "Only method 0 and 1 are read here, saw " + method + ".");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length);
            return output;
        }
        while (target < length)
        {
            Bounds(bytes, source, 1); int flags = bytes[source++];
            for (int bit = 7; bit >= 0 && target < length; bit--)
            {
                if ((flags & (1 << bit)) == 0) { Bounds(bytes, source, 1); output[target++] = bytes[source++]; }
                else
                {
                    Bounds(bytes, source, 2); int first = bytes[source++], second = bytes[source++];
                    int run = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                    Require(distance <= target && run <= length - target, "Invalid proprietary LZ backreference.");
                    for (int i = 0; i < run; i++) { output[target] = output[target - distance]; target++; }
                }
            }
        }
        return output;
    }

    static byte[] Slice(byte[] b, int offset, int length)
    {
        Bounds(b, offset, length);
        byte[] part = new byte[length];
        Buffer.BlockCopy(b, offset, part, 0, length);
        return part;
    }

    static int N16(byte[] b, int p) { Bounds(b, p, 2); return b[p] | b[p + 1] << 8; }

    static uint G32(byte[] b, int p) { Bounds(b, p, 4); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }

    static void Bounds(byte[] bytes, int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && (long)offset + length <= bytes.Length, "Read outside the file.");
    }

    static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
}
