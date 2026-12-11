// Read-only stride proof for the four families the census counts highest after the item tables:
// actdt_a, actdt_b, mon_trv1, mon_trv2. The test closes on the member length:
//   head u32: record count in bits 0-11, text size in bits 12-31
//   4 + count x stride + textSize == member length, for every language member
// and the text area must be NUL-terminated strings that end exactly at the member end. A member
// that does not close fails the run (exit 1). Every record is written as raw bytes; the only text a
// row carries is the text that the record's own offset points at, and only when that offset lands
// on a string start. Nothing else is named. The ROM is opened read-only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixStrideProof
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    sealed class Family
    {
        public string Name;
        public int Stride;
        public Family(string name, int stride) { Name = name; Stride = stride; }
    }

    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixStrideProof <rom> <census.csv> <outDir>");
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

        List<Family> families = new List<Family>();
        families.Add(new Family("actdt_a", 60));
        families.Add(new Family("actdt_b", 60));
        families.Add(new Family("mon_trv1", 8));
        families.Add(new Family("mon_trv2", 8));

        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        StringBuilder csv = new StringBuilder();
        csv.Append("family,language,record,raw_hex,word0,word1,text_at_offset\n");
        int members = 0, closed = 0, stringsTotal = 0, recordRows = 0, textRows = 0, offsetLands = 0, offsetsSeen = 0;
        List<string> failures = new List<string>();

        foreach (Family family in families)
        {
            foreach (string[] f in rows)
            {
                if (f.Length < rows[0].Length) continue;
                if (f[col["layer"]] != "rom") continue;
                string path = f[col["path"]];
                if (path.IndexOf("/" + family.Name + ".gp2", StringComparison.Ordinal) < 0) continue;
                int offset = Int32.Parse(f[col["offset"]], Inv), size = Int32.Parse(f[col["size"]], Inv);
                byte[] container = new byte[size];
                Array.Copy(rom, offset, container, 0, size);
                List<KeyValuePair<string, byte[]>> list;
                try { list = DqixRefusedFamilies.ReadMembers(container, path); }
                catch (Exception error) { failures.Add(family.Name + " " + path + ": " + error.Message); continue; }
                foreach (KeyValuePair<string, byte[]> pair in list)
                {
                    if (pair.Key.IndexOf(family.Name, StringComparison.Ordinal) < 0) continue;
                    members++;
                    byte[] d = pair.Value;
                    uint head = U32(d, 0);
                    int count = (int)(head & 0xFFF), textSize = (int)(head >> 12);
                    int recordEnd = 4 + count * family.Stride;
                    bool lengthCloses = recordEnd + textSize == d.Length;
                    bool textCloses = true;
                    int strings = 0, at = recordEnd;
                    while (at < d.Length)
                    {
                        int end = at;
                        while (end < d.Length && d[end] != 0) end++;
                        if (end >= d.Length) { textCloses = false; break; }
                        if (end > at) strings++;
                        at = end + 1;
                    }
                    if (at != d.Length) textCloses = false;
                    stringsTotal += strings;
                    if (lengthCloses && textCloses) closed++;
                    else failures.Add(family.Name + " " + pair.Key + ": length " + d.Length + " count " + count + " textSize " + textSize + " recordEnd " + recordEnd);

                    int lands = 0, seen = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int baseAt = 4 + i * family.Stride;
                        string text = "";
                        uint word0 = U32(d, baseAt);
                        uint word1 = family.Stride >= 8 ? U32(d, baseAt + 4) : 0;
                        if (family.Stride == 8)
                        {
                            seen++;
                            int textAt = recordEnd + (int)word1;
                            bool start = textAt >= recordEnd && textAt < d.Length && (textAt == recordEnd || d[textAt - 1] == 0);
                            if (start)
                            {
                                int end = textAt;
                                while (end < d.Length && d[end] != 0) end++;
                                text = Encoding.UTF8.GetString(d, textAt, end - textAt);
                                if (text.Length > 0) lands++;
                            }
                        }
                        csv.Append(family.Name).Append(',').Append(LangOf(pair.Key)).Append(',')
                           .Append(i.ToString(Inv)).Append(',').Append(Hex(d, baseAt, family.Stride)).Append(',')
                           .Append(word0.ToString(Inv)).Append(',')
                           .Append(family.Stride >= 8 ? word1.ToString(Inv) : "").Append(',')
                           .Append(Csv(text)).Append('\n');
                        recordRows++;
                        if (text.Length > 0) textRows++;
                    }
                    offsetsSeen += seen;
                    offsetLands += lands;

                    Dictionary<string, object> check = new Dictionary<string, object>();
                    check["Family"] = family.Name;
                    check["Member"] = pair.Key;
                    check["Language"] = LangOf(pair.Key);
                    check["Length"] = d.Length;
                    check["Stride"] = family.Stride;
                    check["Count"] = count;
                    check["TextSize"] = textSize;
                    check["RecordEnd"] = recordEnd;
                    check["LengthCloses"] = lengthCloses;
                    check["TextCloses"] = textCloses;
                    check["TextStrings"] = strings;
                    if (family.Stride == 8) { check["OffsetLandsOnText"] = lands; check["OffsetRecords"] = seen; }
                    checks.Add(check);

                    Console.WriteLine(family.Name + " " + pair.Key + " len " + d.Length + " count " + count
                        + " stride " + family.Stride + " text " + textSize + " end " + recordEnd
                        + " closes " + (lengthCloses && textCloses) + " strings " + strings
                        + (family.Stride == 8 ? " offsetLands " + lands + "/" + seen : ""));
                }
            }
        }

        File.WriteAllText(Path.Combine(outDir, "stride-records.csv"), csv.ToString(), new UTF8Encoding(false));
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "head u32 count (bits 0-11) and text size (bits 12-31); 4 + count x stride + textSize must equal the member length; text area must be NUL-terminated strings to the end.";
        summary["Members"] = members;
        summary["MembersClosed"] = closed;
        summary["RecordRows"] = recordRows;
        summary["TextRows"] = textRows;
        summary["TextStrings"] = stringsTotal;
        summary["OffsetRecords"] = offsetsSeen;
        summary["OffsetLandsOnText"] = offsetLands;
        summary["Failures"] = failures.Count > 20 ? failures.GetRange(0, 20) : failures;
        summary["FailureCount"] = failures.Count;
        summary["Checks"] = checks;
        File.WriteAllText(Path.Combine(outDir, "stride-proof-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("members " + closed + "/" + members + " closed; records " + recordRows + " text rows " + textRows
            + "; offsets landing on text " + offsetLands + "/" + offsetsSeen);
        Console.WriteLine("summary: " + Path.Combine(outDir, "stride-proof-summary.json"));
        return failures.Count == 0 && closed == members && members > 0 ? 0 : 1;
    }

    static string LangOf(string name)
    {
        string stem = name;
        int dot = stem.LastIndexOf('.');
        if (dot > 0) stem = stem.Substring(0, dot);
        int us = stem.LastIndexOf('_');
        if (us > 0 && stem.Length - us - 1 == 2) return stem.Substring(us + 1);
        return "";
    }

    static string Csv(string value)
    {
        if (value == null) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\n', '\r' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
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
