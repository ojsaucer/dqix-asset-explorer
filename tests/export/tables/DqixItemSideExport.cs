// Read-only typed export for the two item tables whose framing is proved and whose values are not:
// itemplace2 and itemdrop2. Each record is (raw value, id word); the item id is the low 16 bits of
// the id word. The raw value keeps its label and no meaning is attached to it.
// Check that keeps every item id in range: the item-name id column of the same language is read
// first, its smallest and largest id give the range, and every exported item id must sit in that
// range and be present in that column. One miss fails the run (exit 1).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixItemSideExport
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
    static readonly string[] Languages = new string[] { "en", "fr", "de", "it", "es" };

    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }
    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }

    static string LangOf(string name)
    {
        string stem = name;
        int dot = stem.LastIndexOf('.');
        if (dot > 0) stem = stem.Substring(0, dot);
        foreach (string lang in Languages) if (stem.EndsWith("_" + lang, StringComparison.Ordinal)) return lang;
        return "";
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixItemSideExport <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] rows = ReadCsv(censusPath);
        if (rows.Length == 0) { Console.Error.WriteLine("census holds no rows"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < rows[0].Length; c++) col[rows[0][c]] = c;
        Dictionary<string, int[]> spans = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (string[] f in rows)
        {
            if (f.Length < rows[0].Length) continue;
            if (f[col["layer"]] != "rom") continue;
            spans[f[col["path"]]] = new int[] { Int32.Parse(f[col["offset"]], Inv), Int32.Parse(f[col["size"]], Inv) };
        }

        // The item-name id column: the range and the membership set every exported item id must pass.
        Dictionary<string, HashSet<int>> itemIds = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int[]> span in spans)
        {
            if (!span.Key.EndsWith("/itemname.gp2", StringComparison.Ordinal)) continue;
            foreach (KeyValuePair<string, byte[]> pair in Members(rom, span.Key, span.Value))
            {
                if (!pair.Key.StartsWith("itemname", StringComparison.Ordinal)) continue;
                string note;
                HashSet<int> set = DqixItemIds.Read(pair.Value, out note);
                Console.WriteLine("item-name id column " + pair.Key + ": " + set.Count + " ids (" + note + ")");
                if (set.Count > 0) itemIds[LangOf(pair.Key)] = set;
            }
        }
        int minId = Int32.MaxValue, maxId = Int32.MinValue;
        foreach (KeyValuePair<string, HashSet<int>> pair in itemIds)
        {
            int lo = Int32.MaxValue, hi = Int32.MinValue;
            foreach (int id in pair.Value) { if (id < minId) minId = id; if (id > maxId) maxId = id; if (id < lo) lo = id; if (id > hi) hi = id; }
            Console.WriteLine("item-name id column " + pair.Key + ": " + pair.Value.Count + " ids in " + lo + ".." + hi);
        }
        if (minId > maxId) { Console.Error.WriteLine("item-name id column not read"); return 2; }

        StringBuilder csv = new StringBuilder();
        csv.Append("family,language,record,item_id,raw_value,raw_id_word,member,source_path\n");
        List<Dictionary<string, object>> json = new List<Dictionary<string, object>>();
        List<string> failures = new List<string>();
        Dictionary<string, object> perMember = new Dictionary<string, object>();
        int total = 0, inRange = 0, inColumn = 0;

        foreach (KeyValuePair<string, int[]> span in spans)
        {
            if (!span.Key.Contains("/iteminfo_")) continue;
            foreach (KeyValuePair<string, byte[]> pair in Members(rom, span.Key, span.Value))
            {
                string family;
                if (pair.Key == "itemplace2.nat") family = "itemplace2";
                else if (pair.Key == "itemdrop2.nat") family = "itemdrop2";
                else continue;
                byte[] d = pair.Value;
                if (d.Length < 8) { failures.Add(pair.Key + " too short in " + span.Key); continue; }
                int count = (int)(U32(d, 0) & 0xFFF);
                int recordEnd = 4 + 8 * count;
                if (count <= 0 || recordEnd > d.Length) { failures.Add(pair.Key + " record area outside the member in " + span.Key); continue; }
                string language = LangOf(span.Key);
                HashSet<int> set;
                if (!itemIds.TryGetValue(language, out set) && itemIds.Count == 1) foreach (HashSet<int> one in itemIds.Values) set = one;
                if (set == null) set = new HashSet<int>();
                bool columnIsOwnLanguage = itemIds.ContainsKey(language);
                string sha = Sha256(d);
                int localInRange = 0, localInColumn = 0, localViaOtherColumn = 0, high16Set = 0;
                for (int i = 0; i < count; i++)
                {
                    uint rawValue = U32(d, 4 + i * 8);
                    uint idWord = U32(d, 4 + i * 8 + 4);
                    int itemId = (int)(idWord & 0xFFFF);
                    if (itemId >= minId && itemId <= maxId) localInRange++; else failures.Add(family + " " + language + " record " + i + ": item id " + itemId + " outside " + minId + ".." + maxId);
                    if (set.Contains(itemId)) { localInColumn++; if (!columnIsOwnLanguage) localViaOtherColumn++; }
                    else failures.Add(family + " " + language + " record " + i + ": item id " + itemId + " not in the item-name id column");
                    if ((idWord >> 16) != 0) high16Set++;
                    csv.Append(family).Append(',').Append(language).Append(',').Append(i.ToString(Inv)).Append(',')
                       .Append(itemId.ToString(Inv)).Append(',').Append(rawValue.ToString(Inv)).Append(',')
                       .Append(idWord.ToString(Inv)).Append(',').Append(pair.Key).Append(',').Append(span.Key).Append('\n');
                    Dictionary<string, object> j = new Dictionary<string, object>();
                    j["family"] = family; j["language"] = language; j["record"] = i; j["item_id"] = itemId;
                    j["raw_value"] = rawValue; j["raw_id_word"] = idWord; j["member"] = pair.Key; j["source_path"] = span.Key;
                    json.Add(j);
                    total++;
                }
                inRange += localInRange; inColumn += localInColumn;
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["Family"] = family; m["Language"] = language; m["Records"] = count;
                m["InRange"] = localInRange; m["InItemNameColumn"] = localInColumn;
                m["TailBytes"] = d.Length - recordEnd; m["MemberBytes"] = d.Length; m["CheckedViaOtherLanguageColumn"] = localViaOtherColumn;
                m["Sha256"] = sha; m["IdWordHigh16Set"] = high16Set;
                perMember[span.Key + "!" + pair.Key] = m;
                Console.WriteLine(family + " " + language + " records " + count + " in range " + localInRange + " in id column " + localInColumn + " tail " + (d.Length - recordEnd));
            }
        }

        File.WriteAllText(Path.Combine(outDir, "item-side-tables.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "item-side-tables.json"), Json.Serialize(json), new UTF8Encoding(false));

        int distinctSha = 0;
        Dictionary<string, HashSet<string>> shas = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (Dictionary<string, object> m in perMember.Values)
        {
            string family = (string)m["Family"], sha = (string)m["Sha256"];
            HashSet<string> seen;
            if (!shas.TryGetValue(family, out seen)) { seen = new HashSet<string>(); shas[family] = seen; }
            seen.Add(sha);
        }
        foreach (HashSet<string> seen in shas.Values) distinctSha += seen.Count;

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "head u32 count (bits 0-11); 8-byte records (raw value, id word); item id = id word low 16 bits; item ids checked against the item-name id column of the same language (DqixItemIds), and counted separately when the column had to come from another language.";
        summary["ItemIdRange"] = new object[] { minId, maxId };
        summary["Records"] = total;
        summary["InRange"] = inRange;
        summary["InItemNameColumn"] = inColumn;
        summary["DistinctMemberShas"] = distinctSha;
        summary["Members"] = perMember;
        summary["FailureCount"] = failures.Count;
        summary["Failures"] = failures.Count > 20 ? failures.GetRange(0, 20) : failures;
        File.WriteAllText(Path.Combine(outDir, "item-side-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("records " + total + " in range " + inRange + " in id column " + inColumn + " failures " + failures.Count);
        Console.WriteLine("summary: " + Path.Combine(outDir, "item-side-summary.json"));
        return failures.Count == 0 && total > 0 ? 0 : 1;
    }

    static List<KeyValuePair<string, byte[]>> Members(byte[] rom, string path, int[] span)
    {
        byte[] container = new byte[span[1]];
        Array.Copy(rom, span[0], container, 0, span[1]);
        try { return DqixRefusedFamilies.ReadMembers(container, path); }
        catch (Exception error) { Console.Error.WriteLine(path + " refused: " + error.Message); return new List<KeyValuePair<string, byte[]>>(); }
    }

    static string Sha256(byte[] data)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            StringBuilder sb = new StringBuilder();
            foreach (byte b in hash) sb.Append(b.ToString("x2", Inv));
            return sb.ToString();
        }
    }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        List<string> field = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8))
        {
            int ch;
            while ((ch = reader.Read()) >= 0)
            {
                char c = (char)ch;
                if (quoted)
                {
                    if (c == '"') { if (reader.Peek() == '"') { cell.Append('"'); reader.Read(); } else quoted = false; }
                    else cell.Append(c);
                    continue;
                }
                if (c == '"') { quoted = true; continue; }
                if (c == ',') { field.Add(cell.ToString()); cell.Length = 0; continue; }
                if (c == '\n') { field.Add(cell.ToString()); cell.Length = 0; rows.Add(field.ToArray()); field.Clear(); continue; }
                if (c == '\r') continue;
                cell.Append(c);
            }
        }
        if (cell.Length > 0 || field.Count > 0) { field.Add(cell.ToString()); rows.Add(field.ToArray()); }
        return rows.ToArray();
    }
}
