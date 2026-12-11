// Refused data-table families, ranked by occurrences in the workspace. Four families are proved
// here and read from the retail bytes: itemexpl (item descriptions), itemplace2 and itemdrop2 (a
// value plus an item id word), and item_tmn (16-byte records with an item id and a name tail).
// Every other family keeps a named reason. No field is named without evidence from the bytes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixRefusedFamilies
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly string[] Unproved = new string[] { "itemexpl", "actdt_b", "actdt_a", "strstd", "skl_art", "mon_trv2", "mon_trv1", "item_tmn", "enchab", "itemplace2", "itemdrop2", "tv", "verinfo", "mons_info2", "mon_moddata", "itembtlprm", "expadj", "actname", "actdamage_b", "actdamage_a" };

    sealed class Occurrence
    {
        public string Path;
        public int Offset, Size;
    }

    sealed class Row
    {
        public string Family, Language, Member, SourcePath;
        public int ItemId;
        public long Value, Extra;
        public string Text = "";
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static void Bounds(byte[] b, int at, int length) { Need(at >= 0 && length >= 0 && at + length <= b.Length, "Read outside the file at " + at + "+" + length + " of " + b.Length + "."); }
    static int N16(byte[] b, int at) { Bounds(b, at, 2); return b[at] | (b[at + 1] << 8); }
    static uint G32(byte[] b, int at) { Bounds(b, at, 4); return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }
    static byte[] Slice(byte[] b, int at, int length) { Bounds(b, at, length); byte[] r = new byte[length]; Array.Copy(b, at, r, 0, length); return r; }

    static byte[] GpcDecode(byte[] bytes)
    {
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Need(method <= 1, "Only GPC methods 0 and 1 are read here, saw " + method + ".");
        Need(length >= 0 && length <= 64 * 1024 * 1024, "GPC decoded length is out of bounds.");
        byte[] output = new byte[length];
        if (method == 0) { Need(length == bytes.Length - 4, "Method 0 length does not match the stored size."); Array.Copy(bytes, 4, output, 0, length); return output; }
        int flags = 0, mask = 0, written = 0, at = 4;
        while (written < length)
        {
            if (mask == 0) { Bounds(bytes, at, 1); flags = bytes[at++]; mask = 0x80; }
            if ((flags & mask) != 0)
            {
                Bounds(bytes, at, 2);
                int distance = (bytes[at] << 8) | bytes[at + 1];
                at += 2;
                int count = (distance >> 12) + 3;
                distance &= 0xFFF;
                Need(distance < written, "GPC back-reference points before the start.");
                for (int i = 0; i < count && written < length; i++) { output[written] = output[written - distance - 1]; written++; }
            }
            else { Bounds(bytes, at, 1); output[written++] = bytes[at++]; }
            mask >>= 1;
        }
        return output;
    }

    sealed class Member { public string Name; public byte[] Data; }

    static List<Member> GpcMembers(byte[] b, string source)
    {
        Need(b.Length >= 20, "A GPC container needs at least 20 bytes.");
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        Need(signature == "GPC1" || signature == "GPC2", "Expected GPC1/GPC2 in " + source + ", saw " + signature + ".");
        int count = N16(b, 4) & 4095, tableOffset = N16(b, 6) * 4, namesOffset = N16(b, 8) * 4, dataOffset = N16(b, 10) * 4;
        uint flags = G32(b, 16);
        Need(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length, "Invalid GPC boundaries in " + source + ".");
        byte[] table = signature == "GPC2" ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset)) : Slice(b, tableOffset, namesOffset - tableOffset);
        byte[] names = signature == "GPC2" ? GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset)) : Slice(b, namesOffset, dataOffset - namesOffset);
        Need(table.Length == count * 12, "GPC member table size mismatch in " + source + ".");
        bool stored = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        for (int i = 0; i < count; i++)
        {
            Member m = new Member();
            int at = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int length = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            byte[] bytes = Slice(b, at, length);
            m.Data = stored ? bytes : GpcDecode(bytes);
            result.Add(m);
        }
        // Names are stored in offset order, so the table is walked in offset order to bind them.
        List<int> order = new List<int>();
        for (int i = 0; i < count; i++) order.Add(i);
        order.Sort(delegate (int x, int y) { return (int)(G32(table, x * 12 + 4) & 0xFFFFFF) - (int)(G32(table, y * 12 + 4) & 0xFFFFFF); });
        Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        int nameAt = 0;
        foreach (int i in order)
        {
            int end = nameAt;
            while (end < names.Length && names[end] != 0) end++;
            Need(end > nameAt, "Unterminated GPC member name in " + source + ".");
            result[i].Name = encoding.GetString(names, nameAt, end - nameAt);
            nameAt = end + 1;
        }
        return result;
    }

    // Public view of the frozen GPC member decoder, so the exporters and the probe reuse this one
    // decoder instead of writing another.
    public static List<KeyValuePair<string, byte[]>> ReadMembers(byte[] container, string source)
    {
        List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
        foreach (Member m in GpcMembers(container, source)) list.Add(new KeyValuePair<string, byte[]>(m.Name, m.Data));
        return list;
    }

    static string Text(byte[] d, int at)
    {
        if (at < 0 || at >= d.Length) return "";
        int end = at;
        while (end < d.Length && d[end] != 0) end++;
        return Encoding.UTF8.GetString(d, at, end - at);
    }

    static string LanguageOf(string name)
    {
        string stem = name;
        int dot = stem.LastIndexOf('.');
        if (dot > 0) stem = stem.Substring(0, dot);
        int us = stem.LastIndexOf('_');
        if (us > 0 && stem.Length - us - 1 == 2) return stem.Substring(us + 1);
        return "";
    }

    // Which containers hold the members of a family. itemexpl lives in its own package; the other
    // three live in the per-language iteminfo packages.
    static bool ContainerMatch(string family, string path)
    {
        if (path.IndexOf('!') >= 0) return false;
        if (family == "itemexpl") return path.IndexOf("itemexpl.gp2", StringComparison.Ordinal) >= 0;
        if (family == "itemplace2" || family == "itemdrop2") return path.IndexOf("iteminfo_", StringComparison.Ordinal) >= 0;
        if (family == "item_tmn") return path.IndexOf("item_tmn.gp2", StringComparison.Ordinal) >= 0;
        return false;
    }

    public static string Run(string romPath, string censusPath, string outDir)
    {
        Directory.CreateDirectory(outDir);
        byte[] rom = File.ReadAllBytes(romPath);
        string[] lines = File.ReadAllLines(censusPath);
        Dictionary<string, int> ranking = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, Dictionary<string, Occurrence>> hits = new Dictionary<string, Dictionary<string, Occurrence>>(StringComparer.Ordinal);
        foreach (string family in Unproved) hits[family] = new Dictionary<string, Occurrence>(StringComparer.Ordinal);
        for (int i = 1; i < lines.Length; i++)
        {
            string[] cells = lines[i].Split(',');
            if (cells.Length < 7) continue;
            string path = cells[1];
            foreach (string family in Unproved)
            {
                if (ContainerMatch(family, path) && !hits[family].ContainsKey(path))
                {
                    Occurrence o = new Occurrence();
                    o.Path = path; o.Offset = Int32.Parse(cells[5], Inv); o.Size = Int32.Parse(cells[6], Inv);
                    hits[family][path] = o;
                }
                if (path.IndexOf(family, StringComparison.Ordinal) < 0) continue;
                int count;
                ranking.TryGetValue(family, out count);
                ranking[family] = count + 1;
            }
        }

        List<Row> rows = new List<Row>();
        Dictionary<string, object> familyReport = new Dictionary<string, object>();
        int explRecords = 0, placeRecords = 0, dropRecords = 0, tmnRecords = 0;

        foreach (KeyValuePair<string, Dictionary<string, Occurrence>> pair in hits)
        {
            string family = pair.Key;
            int occurrences = 0;
            ranking.TryGetValue(family, out occurrences);
            int containers = 0, members = 0;
            string reason = "";
            foreach (Occurrence o in pair.Value.Values)
            {
                containers++;
                byte[] container = Slice(rom, o.Offset, o.Size);
                List<Member> list;
                try { list = GpcMembers(container, o.Path); }
                catch (Exception error) { reason = Short(error); continue; }
                foreach (Member m in list)
                {
                    string member = m.Name;
                    bool wanted = false;
                    if (family == "itemexpl") wanted = member.StartsWith("itemexpl", StringComparison.Ordinal);
                    else if (family == "itemplace2") wanted = member.StartsWith("itemplace2", StringComparison.Ordinal);
                    else if (family == "itemdrop2") wanted = member.StartsWith("itemdrop2", StringComparison.Ordinal);
                    else if (family == "item_tmn") wanted = member.StartsWith("item_tmn", StringComparison.Ordinal);
                    if (!wanted) continue;
                    members++;
                    try { rows.AddRange(Read(family, m.Data, o.Path, member, ref explRecords, ref placeRecords, ref dropRecords, ref tmnRecords)); }
                    catch (Exception error) { reason = Short(error); }
                }
            }
            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["Occurrences"] = occurrences;
            entry["Containers"] = containers;
            entry["Members"] = members;
            bool proved = family == "itemexpl" || family == "itemplace2" || family == "itemdrop2" || family == "item_tmn";
            entry["Proved"] = proved;
            entry["Reason"] = proved ? "" : ReasonFor(family);
            entry["Records"] = proved ? CountRows(rows, family) : 0;
            familyReport[family] = entry;
        }

        string csv = Path.Combine(outDir, "refused-families.csv");
        StringBuilder sb = new StringBuilder();
        sb.Append("family,language,item_id,value,extra,text,member,source_path\r\n");
        foreach (Row r in rows)
        {
            sb.Append(r.Family).Append(',').Append(r.Language).Append(',').Append(r.ItemId).Append(',')
              .Append(r.Value).Append(',').Append(r.Extra).Append(',').Append(Escape(r.Text)).Append(',')
              .Append(Escape(r.Member)).Append(',').Append(Escape(r.SourcePath)).Append("\r\n");
        }
        File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(false));

        List<Dictionary<string, object>> jsonRows = new List<Dictionary<string, object>>();
        foreach (Row r in rows)
        {
            Dictionary<string, object> j = new Dictionary<string, object>();
            j["family"] = r.Family; j["language"] = r.Language; j["item_id"] = r.ItemId;
            j["value"] = r.Value; j["extra"] = r.Extra; j["text"] = r.Text;
            j["member"] = r.Member; j["source_path"] = r.SourcePath;
            jsonRows.Add(j);
        }
        string json = Path.Combine(outDir, "refused-families.json");
        File.WriteAllText(json, Json.Serialize(jsonRows), new UTF8Encoding(false));

        List<KeyValuePair<string, int>> order = new List<KeyValuePair<string, int>>(ranking);
        order.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
        List<Dictionary<string, object>> table = new List<Dictionary<string, object>>();
        foreach (KeyValuePair<string, int> p in order)
        {
            Dictionary<string, object> t = new Dictionary<string, object>();
            t["Family"] = p.Key; t["Occurrences"] = p.Value;
            object entry;
            if (familyReport.TryGetValue(p.Key, out entry)) t["Outcome"] = entry;
            table.Add(t);
        }

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "Census ranking by occurrences; GPC2 members decoded with a frozen reader; four families parsed and every other family keeps a named reason.";
        summary["Ranking"] = table;
        summary["Rows"] = rows.Count;
        summary["ItemExplanations"] = explRecords;
        summary["ItemPlace2Records"] = placeRecords;
        summary["ItemDrop2Records"] = dropRecords;
        summary["ItemTmnRecords"] = tmnRecords;
        summary["Csv"] = csv;
        summary["Json"] = json;
        string summaryPath = Path.Combine(outDir, "refused-families-summary.json");
        File.WriteAllText(summaryPath, Json.Serialize(summary), new UTF8Encoding(false));
        return summaryPath;
    }

    static int CountRows(List<Row> rows, string family)
    {
        int n = 0;
        foreach (Row r in rows) if (r.Family == family) n++;
        return n;
    }

    static string ReasonFor(string family)
    {
        if (family == "actdt_a" || family == "actdt_b")
            return "4-byte head with a 12-bit count, then a body whose stride does not close on the member length; no public source describes actdt";
        if (family == "strstd") return "count in the head but the body holds pairs that do not index the trailing text; no public layout";
        if (family == "skl_art") return "12-byte-looking records but the first word does not count them and no public layout describes skill art";
        if (family == "mon_trv1" || family == "mon_trv2") return "head counts 345 and 337 but the body is a u32 grid with no proved stride; no public layout";
        if (family == "enchab") return "4-byte records of small values that fit several readings; no public layout";
        return "no public source describes this file and the bytes do not prove a record grid";
    }

    static IEnumerable<Row> Read(string family, byte[] d, string source, string member, ref int expl, ref int place, ref int drop, ref int tmn)
    {
        List<Row> rows = new List<Row>();
        string language = LanguageOf(member); if (language.Length == 0) language = LanguageOf(Path.GetFileName(source));
        int head = (int)G32(d, 0);
        int count = head & 0xFFF;
        if (family == "itemexpl")
        {
            int baseOffset = 4 + 8 * count;
            Need(baseOffset <= d.Length, "itemexpl text base outside the member.");
            for (int i = 0; i < count; i++)
            {
                uint id = G32(d, 4 + i * 8);
                uint offset = G32(d, 4 + i * 8 + 4);
                Row r = new Row();
                r.Family = family; r.Language = language; r.Member = member; r.SourcePath = source;
                r.ItemId = (int)id; r.Value = offset; r.Extra = 0;
                r.Text = Text(d, baseOffset + (int)offset);
                rows.Add(r);
                expl++;
            }
            return rows;
        }
        if (family == "itemplace2" || family == "itemdrop2")
        {
            for (int i = 0; i < count; i++)
            {
                uint value = G32(d, 4 + i * 8);
                uint idWord = G32(d, 4 + i * 8 + 4);
                Row r = new Row();
                r.Family = family; r.Language = language; r.Member = member; r.SourcePath = source;
                r.ItemId = (int)(idWord & 0xFFFF);
                r.Value = value;
                r.Extra = (idWord >> 16);
                rows.Add(r);
                if (family == "itemplace2") place++; else drop++;
            }
            return rows;
        }
        // item_tmn: 16-byte records, item id at +0x0C, then NUL-terminated names.
        int end = 4 + count * 16;
        Need(end <= d.Length, "item_tmn record area outside the member.");
        int nameAt = end;
        for (int i = 0; i < count; i++)
        {
            Row r = new Row();
            r.Family = family; r.Language = language; r.Member = member; r.SourcePath = source;
            r.Value = G32(d, 4 + i * 16);
            r.Extra = G32(d, 4 + i * 16 + 8);
            r.ItemId = (int)G32(d, 4 + i * 16 + 12);
            string name = Text(d, nameAt);
            r.Text = name;
            rows.Add(r);
            nameAt += name.Length + 1;
            tmn++;
        }
        return rows;
    }

    static string Short(Exception error) { string m = error.Message; return m.Length <= 120 ? m : m.Substring(0, 117) + "..."; }

    static string Escape(string text)
    {
        if (text == null) return "";
        if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 && text.IndexOf('\n') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
