// Read-only framing proof for the data-table families that carry no reader. One rule covers them:
// the head u32 holds the record count in bits 0-11 and the text size in bits 12-31, and
//   4 + count x stride + textSize == member length
// with the text area made of NUL-terminated strings that end on the member's last byte. The stride
// is declared per family where it was proved, and searched (2..64) where it was not: a member whose
// body closes on exactly one stride is proved, and a family that closes on none or on several is
// reported with its candidates and refused. Loose files (no package) are decoded with the product
// LZ10 decompressor. Every record is written as raw bytes; the only text a row carries is the text
// its own offset points at, and only when that offset lands on a string start.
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
        public bool Loose;
        public bool DecodeMember;
        public string Package;
        public Family(string name, int stride, bool loose) { Name = name; Stride = stride; Loose = loose; }
        public Family(string name, int stride, bool loose, bool decode) : this(name, stride, loose) { DecodeMember = decode; }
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
        families.Add(new Family("actdt_a", 60, false));
        families.Add(new Family("actdt_b", 60, false));
        families.Add(new Family("mon_trv1", 8, false));
        families.Add(new Family("mon_trv2", 8, false));
        families.Add(new Family("skl_art", 16, false));
        families.Add(new Family("strstd", 8, false));
        families.Add(new Family("enchab", 0, false));
        // These two live inside the actdt packages, not in a package of their own.
        families.Add(new Family("actdamage_a", 0, false, true) { Package = "actdt_a" });
        families.Add(new Family("actdamage_b", 0, false, true) { Package = "actdt_b" });
        families.Add(new Family("tv", 32, true));
        families.Add(new Family("expadj", 4, true));
        families.Add(new Family("actname", 0, true));
        families.Add(new Family("itembtlprm", 0, true));
        families.Add(new Family("mon_moddata", 0, true));
        families.Add(new Family("mons_info2", 0, true));
        families.Add(new Family("verinfo", 0, true));

        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        StringBuilder csv = new StringBuilder();
        csv.Append("family,language,record,raw_hex,word0,word1,text_at_offset\n");
        int members = 0, closed = 0, recordRows = 0, textRows = 0, offsetsSeen = 0, offsetLands = 0, autoStrides = 0;
        List<string> failures = new List<string>();

        foreach (Family family in families)
        {
            List<KeyValuePair<string, byte[]>> sources = Sources(rom, rows, col, family, failures);
            int familyClosed = 0;
            foreach (KeyValuePair<string, byte[]> pair in sources)
            {
                members++;
                byte[] d = pair.Value;
                uint head = U32(d, 0);
                int count = (int)(head & 0xFFF), textSize = (int)(head >> 12);
                int stride = family.Stride;
                List<int> candidates = new List<int>();
                if (stride == 0 && count > 0)
                {
                    for (int s = 2; s <= 64; s++) if (4 + count * s + textSize == d.Length) candidates.Add(s);
                    stride = candidates.Count == 1 ? candidates[0] : 0;
                    if (candidates.Count == 1) autoStrides++;
                }
                int recordEnd = stride > 0 ? 4 + count * stride : 0;
                bool lengthCloses = stride > 0 && count > 0 && recordEnd + textSize == d.Length;
                bool textCloses = true;
                int strings = 0;
                if (lengthCloses && textSize > 0)
                {
                    int at = recordEnd;
                    while (at < d.Length)
                    {
                        int end = at;
                        while (end < d.Length && d[end] != 0) end++;
                        if (end >= d.Length) { textCloses = false; break; }
                        if (end > at) strings++;
                        at = end + 1;
                    }
                    if (at != d.Length) textCloses = false;
                }
                bool ok = lengthCloses && textCloses;
                if (ok) { closed++; familyClosed++; }
                else
                {
                    string why = stride == 0
                        ? "no single stride in 2..64 closes (count " + count + ", text " + textSize + ", candidates " + candidates.Count + ")"
                        : (lengthCloses ? "the text area does not end on the member end" : "the length does not close at stride " + stride + " (end " + recordEnd + " + text " + textSize + " vs " + d.Length + ")");
                    failures.Add(family.Name + " " + pair.Key + ": " + why);
                }

                int lands = 0, seen = 0;
                for (int i = 0; ok && i < count; i++)
                {
                    int baseAt = 4 + i * stride;
                    uint word0 = U32(d, baseAt);
                    uint word1 = stride >= 8 ? U32(d, baseAt + 4) : 0;
                    string text = "";
                    if (stride >= 8 && textSize > 0)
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
                       .Append(i.ToString(Inv)).Append(',').Append(Hex(d, baseAt, stride)).Append(',')
                       .Append(word0.ToString(Inv)).Append(',')
                       .Append(stride >= 8 ? word1.ToString(Inv) : "").Append(',')
                       .Append(Csv(text)).Append('\n');
                    recordRows++;
                    if (text.Length > 0) textRows++;
                }
                offsetsSeen += seen;
                offsetLands += lands;

                Dictionary<string, object> check = new Dictionary<string, object>();
                check["Family"] = family.Name;
                check["Member"] = pair.Key;
                check["Loose"] = family.Loose;
                check["Length"] = d.Length;
                check["Head"] = "0x" + head.ToString("X8", Inv);
                check["Count"] = count;
                check["TextSize"] = textSize;
                check["Stride"] = stride;
                check["StrideCandidates"] = candidates;
                check["RecordEnd"] = recordEnd;
                check["LengthCloses"] = lengthCloses;
                check["TextCloses"] = textCloses;
                check["TextStrings"] = strings;
                check["OffsetLandsOnText"] = lands;
                check["OffsetRecords"] = seen;
                checks.Add(check);
                Console.WriteLine(family.Name + " " + pair.Key + " len " + d.Length + " count " + count
                    + " stride " + stride + " text " + textSize + " end " + recordEnd + " closes " + ok
                    + " strings " + strings + (stride >= 8 && textSize > 0 ? " offsetLands " + lands + "/" + seen : ""));
            }
            if (sources.Count == 0) failures.Add(family.Name + ": no member found in the census");
            Console.WriteLine(family.Name + " members " + sources.Count + " closed " + familyClosed);
        }

        File.WriteAllText(Path.Combine(outDir, "stride-records.csv"), csv.ToString(), new UTF8Encoding(false));
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 2;
        summary["Method"] = "head u32 count (bits 0-11) and text size (bits 12-31); 4 + count x stride + textSize must equal the member length; the text area must be NUL-terminated strings ending on the member end. Strides are declared where proved and searched 2..64 where not.";
        summary["Members"] = members;
        summary["MembersClosed"] = closed;
        summary["AutoStrideProved"] = autoStrides;
        summary["RecordRows"] = recordRows;
        summary["TextRows"] = textRows;
        summary["OffsetRecords"] = offsetsSeen;
        summary["OffsetLandsOnText"] = offsetLands;
        summary["FailureCount"] = failures.Count;
        summary["Failures"] = failures.Count > 40 ? failures.GetRange(0, 40) : failures;
        summary["Checks"] = checks;
        File.WriteAllText(Path.Combine(outDir, "stride-proof-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("members " + closed + "/" + members + " closed; records " + recordRows + " text rows " + textRows
            + "; offsets landing on text " + offsetLands + "/" + offsetsSeen + "; failures " + failures.Count);
        Console.WriteLine("summary: " + Path.Combine(outDir, "stride-proof-summary.json"));
        return failures.Count == 0 && closed == members && members > 0 ? 0 : 1;
    }

    // Every member of one family: the members of its package, or the loose file, with LZ10 decoded
    // when the file carries that prefix.
    static List<KeyValuePair<string, byte[]>> Sources(byte[] rom, string[][] rows, Dictionary<string, int> col, Family family, List<string> failures)
    {
        List<KeyValuePair<string, byte[]>> list = new List<KeyValuePair<string, byte[]>>();
        foreach (string[] f in rows)
        {
            if (f.Length < rows[0].Length) continue;
            if (f[col["layer"]] != "rom") continue;
            string path = f[col["path"]];
            int offset = Int32.Parse(f[col["offset"]], Inv), size = Int32.Parse(f[col["size"]], Inv);
            if (!family.Loose)
            {
                string package = family.Package != null ? family.Package : family.Name;
                if (path.IndexOf("/" + package + ".gp2", StringComparison.Ordinal) < 0) continue;
                byte[] container = new byte[size];
                Array.Copy(rom, offset, container, 0, size);
                List<KeyValuePair<string, byte[]>> members;
                try { members = DqixRefusedFamilies.ReadMembers(container, path); }
                catch (Exception error) { failures.Add(path + ": " + error.Message); continue; }
                foreach (KeyValuePair<string, byte[]> pair in members)
                {
                    if (pair.Key.IndexOf(family.Name, StringComparison.Ordinal) < 0) continue;
                    KeyValuePair<string, byte[]> member = pair;
                    if (family.DecodeMember && member.Value.Length > 4 && (member.Value[0] == 0x10 || member.Value[0] == 0x11))
                    {
                        // A leading 0x10 or 0x11 byte is often an LZ stream, but a small table can start
                        // with the same byte as its count (17 here). When the stream does not decode the
                        // bytes are used as they stand, and the framing test judges them.
                        try { member = new KeyValuePair<string, byte[]>(member.Key, DqixLzDecompressor.Decompress(member.Value)); }
                        catch (Exception) { }
                    }
                    list.Add(member);
                }
            }
            else
            {
                string name = path.Substring(path.LastIndexOf('/') + 1);
                string stem = name;
                int dot = stem.LastIndexOf('.');
                if (dot > 0) stem = stem.Substring(0, dot);
                if (!stem.Equals(family.Name, StringComparison.OrdinalIgnoreCase)) continue;
                byte[] data = new byte[size];
                Array.Copy(rom, offset, data, 0, size);
                if (data.Length > 4 && data[0] == 0x10)
                {
                    try { data = DqixLzDecompressor.Decompress(data); }
                    catch (Exception error) { failures.Add(path + ": " + error.Message); continue; }
                }
                list.Add(new KeyValuePair<string, byte[]>(name, data));
            }
        }
        return list;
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
