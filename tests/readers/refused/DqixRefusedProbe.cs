// Read-only probe for the refused families that carry no proved record grid. It prints the measured
// facts a stride test needs: the decoded member length, the head word, where the trailing text
// starts, how many NUL-terminated strings the tail holds, which even strides divide the body, and
// the first records under the three strides that fit a u32 grid. It names no field: every column is
// a measurement. The ROM is opened read-only and nothing is written outside the output folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixRefusedProbe
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    static uint G32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }

    // The trailing text area starts where the body stops being printable-or-terminator. Walk from the
    // end while every byte is a NUL or a printable byte; the first byte that is neither ends the walk.
    static int TextStart(byte[] b)
    {
        int i = b.Length - 1;
        while (i >= 4 && (b[i] == 0 || b[i] >= 0x20)) i--;
        return i + 1;
    }

    static int StringCount(byte[] b, int from)
    {
        int n = 0;
        int at = from;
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
        if (args == null || args.Length < 4)
        {
            Console.Error.WriteLine("usage: DqixRefusedProbe <rom> <census.csv> <outDir> <family> [family...]");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        List<string[]> rows = new List<string[]>();
        bool quoted = false;
        List<string> field = new List<string>();
        StringBuilder cell = new StringBuilder();
        using (StreamReader reader = new StreamReader(censusPath, Encoding.UTF8))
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
                if (c == '\n')
                {
                    field.Add(cell.ToString()); cell.Length = 0;
                    rows.Add(field.ToArray()); field.Clear();
                    continue;
                }
                if (c == '\r') continue;
                cell.Append(c);
            }
        }
        if (cell.Length > 0 || field.Count > 0) { field.Add(cell.ToString()); rows.Add(field.ToArray()); }
        if (rows.Count == 0) { Console.Error.WriteLine("census holds no rows"); return 2; }

        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        string[] head = rows[0];
        for (int c = 0; c < head.Length; c++) col[head[c].Trim('"')] = c;

        int[] strides = new int[] { 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 28, 32, 36, 40 };
        List<Dictionary<string, object>> report = new List<Dictionary<string, object>>();
        StringBuilder text = new StringBuilder();

        for (int a = 3; a < args.Length; a++)
        {
            string family = args[a];
            int packages = 0, members = 0;
            foreach (string[] f in rows)
            {
                if (f.Length < head.Length) continue;
                if (f[col["layer"]] != "rom") continue;
                string path = f[col["path"]];
                if (path.IndexOf("/" + family + ".gp2", StringComparison.Ordinal) < 0) continue;
                packages++;
                int offset = Int32.Parse(f[col["offset"]], Inv), size = Int32.Parse(f[col["size"]], Inv);
                byte[] container = new byte[size];
                Array.Copy(rom, offset, container, 0, size);
                List<KeyValuePair<string, byte[]>> list;
                try { list = DqixRefusedFamilies.ReadMembers(container, path); }
                catch (Exception error) { text.AppendLine(family + " " + path + " container refused: " + error.Message); continue; }
                foreach (KeyValuePair<string, byte[]> pair in list)
                {
                    if (pair.Key.IndexOf(family, StringComparison.Ordinal) < 0) continue;
                    members++;
                    byte[] d = pair.Value;
                    int L = d.Length;
                    uint h = G32(d, 0);
                    int t = TextStart(d);
                    int body = t - 4;
                    List<int> exact = new List<int>();
                    foreach (int s in strides) if (body > 0 && body % s == 0) exact.Add(s);
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["Family"] = family; m["Member"] = pair.Key; m["Length"] = L;
                    m["Head"] = "0x" + h.ToString("X8", Inv);
                    m["HeadLow12"] = (int)(h & 0xFFF);
                    m["HeadHigh20"] = (int)(h >> 12);
                    m["TextStart"] = t; m["BodyBytes"] = body; m["TextBytes"] = L - t;
                    m["TextStrings"] = StringCount(d, t);
                    m["BodyDivisibleBy"] = exact;
                    m["BodyPerHeadLow12"] = (h & 0xFFF) != 0 && body % (h & 0xFFF) == 0 ? body / (int)(h & 0xFFF) : 0;
                    m["BodyDivisions"] = Divisions(body, strides);
                    m["First16"] = Hex(d, 0, 16);
                    m["BodyHex"] = Hex(d, 4, 48);
                    m["Strings"] = Samples(d, t, 6);
                    List<Dictionary<string, object>> grids = new List<Dictionary<string, object>>();
                    foreach (int s in new int[] { 8, 12, 16 })
                    {
                        if (body <= 0 || body % s != 0) continue;
                        Dictionary<string, object> g = new Dictionary<string, object>();
                        g["Stride"] = s;
                        List<string> recs = new List<string>();
                        for (int i = 0; i < 4 && 4 + (i + 1) * s <= t; i++) recs.Add(Hex(d, 4 + i * s, s));
                        g["Records"] = recs;
                        grids.Add(g);
                    }
                    m["Grids"] = grids;
                    report.Add(m);

                    text.AppendLine(family + " " + pair.Key + ": len " + L + " head 0x" + h.ToString("X8", Inv)
                        + " low12 " + (int)(h & 0xFFF) + " high20 " + (int)(h >> 12)
                        + " textstart " + t + " body " + body + " textbytes " + (L - t)
                        + " strings " + StringCount(d, t)
                        + " divisible {" + string.Join(",", exact.ConvertAll(delegate (int s) { return s.ToString(Inv); }).ToArray()) + "}");
                    text.AppendLine("  first16 " + Hex(d, 0, 16));
                    text.AppendLine("  body   " + Hex(d, 4, 48));
                    foreach (string s in Samples(d, t, 6)) text.AppendLine("  text   " + s);
                }
            }
            text.AppendLine(family + " packages " + packages + " members " + members);
            text.AppendLine();
        }

        string outPath = Path.Combine(outDir, "refused-probe.txt");
        File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "refused-probe.json"), Json.Serialize(report), new UTF8Encoding(false));
        Console.WriteLine(text.ToString());
        Console.WriteLine("wrote " + outPath);
        return 0;
    }

    static List<int> Divisions(int body, int[] strides)
    {
        List<int> list = new List<int>();
        foreach (int s in strides) if (body > 0 && body % s == 0) list.Add(body / s);
        return list;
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
}
