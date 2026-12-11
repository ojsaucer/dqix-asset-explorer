// Read-only probe for the refused families that live as a single loose file in the ROM (no package),
// for example data/data/prm/actname.nat. Loose files are Level-5 LZ10 streams, so the product
// decompressor (DqixLzDecompressor) decodes them. For each family it prints the decoded length, the
// first bytes, the head words, where the trailing text starts, how many NUL-terminated strings the
// tail holds, and which even strides divide the body. It names no field.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixLooseFamilyProbe
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }

    static int TextStart(byte[] b)
    {
        int i = b.Length - 1;
        while (i >= 0 && (b[i] == 0 || b[i] >= 0x20)) i--;
        return i + 1;
    }

    static int Strings(byte[] b, int from)
    {
        int n = 0, at = from;
        while (at < b.Length)
        {
            int end = at;
            while (end < b.Length && b[end] != 0) end++;
            if (end > at) n++;
            at = end + 1;
        }
        return n;
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixLooseFamilyProbe <rom> <census.csv> <outDir> [family...]");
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

        List<string> families = new List<string>();
        for (int i = 3; i < args.Length; i++) families.Add(args[i]);
        int[] strides = new int[] { 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 28, 32, 36, 40, 44, 48 };
        StringBuilder text = new StringBuilder();
        List<Dictionary<string, object>> report = new List<Dictionary<string, object>>();

        foreach (string family in families)
        {
            int found = 0;
            foreach (string[] f in rows)
            {
                if (f.Length < rows[0].Length) continue;
                if (f[col["layer"]] != "rom") continue;
                string path = f[col["path"]];
                if (path.IndexOf('!') >= 0) continue;
                string name = path.Substring(path.LastIndexOf('/') + 1);
                string stem = name;
                int dot = stem.LastIndexOf('.');
                if (dot > 0) stem = stem.Substring(0, dot);
                if (!stem.Equals(family, StringComparison.OrdinalIgnoreCase)) continue;
                found++;
                int offset = Int32.Parse(f[col["offset"]], Inv), size = Int32.Parse(f[col["size"]], Inv);
                byte[] stored = new byte[size];
                Array.Copy(rom, offset, stored, 0, size);
                byte[] d = stored;
                string kind = "stored";
                if (stored.Length > 4 && stored[0] == 0x10)
                {
                    try { d = DqixLzDecompressor.Decompress(stored); kind = "lz10"; }
                    catch (Exception error) { text.AppendLine(family + " " + path + ": decompress failed: " + error.Message); continue; }
                }
                int t = TextStart(d);
                int body = t;
                List<int> exact = new List<int>();
                foreach (int s in strides) if (body > 0 && body % s == 0) exact.Add(s);
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["Family"] = family; m["Path"] = path; m["StoredBytes"] = size; m["DecodedBytes"] = d.Length;
                m["Kind"] = kind; m["Head"] = "0x" + (d.Length >= 4 ? U32(d, 0).ToString("X8", Inv) : "--------");
                m["TextStart"] = t; m["TextBytes"] = d.Length - t; m["TextStrings"] = Strings(d, t);
                m["BodyDivisibleBy"] = exact;
                m["First32"] = Hex(d, 0, 32);
                m["TailSample"] = Samples(d, t, 6);
                report.Add(m);
                text.AppendLine(family + " " + path + ": stored " + size + " decoded " + d.Length + " (" + kind + ")"
                    + " head 0x" + (d.Length >= 4 ? U32(d, 0).ToString("X8", Inv) : "--------")
                    + " textstart " + t + " textbytes " + (d.Length - t) + " strings " + Strings(d, t)
                    + " divisible {" + string.Join(",", exact.ConvertAll(delegate (int s) { return s.ToString(Inv); }).ToArray()) + "}");
                text.AppendLine("  first32 " + Hex(d, 0, 32));
                foreach (string s in Samples(d, t, 6)) text.AppendLine("  text " + s);
            }
            if (found == 0) text.AppendLine(family + ": no loose file in the census");
            text.AppendLine();
        }

        string outPath = Path.Combine(outDir, "loose-probe.txt");
        File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "loose-probe.json"), Json.Serialize(report), new UTF8Encoding(false));
        Console.WriteLine(text.ToString());
        Console.WriteLine("wrote " + outPath);
        return 0;
    }

    static List<string> Samples(byte[] d, int from, int max)
    {
        List<string> list = new List<string>();
        int at = from;
        while (at < d.Length && list.Count < max)
        {
            int end = at;
            while (end < d.Length && d[end] != 0) end++;
            if (end > at) list.Add(Encoding.UTF8.GetString(d, at, end - at));
            at = end + 1;
        }
        return list;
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
