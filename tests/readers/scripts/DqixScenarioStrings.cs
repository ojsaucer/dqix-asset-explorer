// Read-only string extraction for the `scenario-script` family (15,071 census rows).
//
// The row is a stream of 8-byte cells. A cell is text when every byte is printable ASCII (0x20..0x7E),
// or when a printable run of 2 or more bytes starts the cell, holds a letter, and the rest of the cell
// is 0x00 padding. A full cell (8 printable bytes) continues into the next cell, so cells are joined
// until a padded cell ends the line. Markup (<ADD>, <SHOP=15>, <END>, <:u>, <^e>, <,c>) and the two-byte
// escape \n are kept as written: no character is invented for them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public static class DqixScenarioStrings
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        using (StreamReader r = new StreamReader(path, Encoding.UTF8))
        {
            string line;
            while ((line = r.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                rows.Add(SplitCsv(line));
            }
        }
        return rows.ToArray();
    }

    static string[] SplitCsv(string line)
    {
        List<string> f = new List<string>();
        StringBuilder sb = new StringBuilder();
        bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (q)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else q = false;
                }
                else sb.Append(c);
            }
            else
            {
                if (c == '"') q = true;
                else if (c == ',') { f.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(c);
            }
        }
        f.Add(sb.ToString());
        return f.ToArray();
    }

    static bool IsText(byte b) { return b >= 0x20 && b <= 0x7E; }

    static bool HasLetter(string s)
    {
        for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return true;
        return false;
    }

    // A line must read as text: three letters, a space, a markup tag or an escape, and no long run of
    // one repeated character (a padding table such as "UUUUUUUUTU" is not text).
    static bool IsLine(string s)
    {
        if (s.Length < 4) return false;
        int letters = 0, run = 1, longest = 1;
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsLetter(s[i])) letters++;
            if (i > 0 && s[i] == s[i - 1]) { run++; if (run > longest) longest = run; }
            else run = 1;
        }
        if (letters < 3) return false;
        if (longest > Math.Max(3, s.Length / 2)) return false;
        return s.IndexOf(' ') >= 0 || s.IndexOf('<') >= 0 || s.IndexOf('\\') >= 0;
    }

    // Returns the text of one cell, or null. `full` says the cell had no padding, so the line goes on.
    static string Cell(byte[] b, int at, out bool full)
    {
        full = false;
        int len = Math.Min(8, b.Length - at);
        int run = 0;
        while (run < len && IsText(b[at + run])) run++;
        if (run < 2) return null;
        for (int i = run; i < len; i++) if (b[at + i] != 0) return null;
        string t = Encoding.ASCII.GetString(b, at, run);
        if (!HasLetter(t)) return null;
        if (run == 8) full = true;
        return t;
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 4)
        {
            Console.Error.WriteLine("usage: DqixScenarioStrings <rom> <census.csv> <text-banks.csv> <outDir> [minLength]");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], bankPath = args[2], outDir = args[3];
        int minLength = args.Length > 4 ? int.Parse(args[4], Inv) : 4;
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] rows = ReadCsv(censusPath);
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < rows[0].Length; c++) col[rows[0][c]] = c;

        // Only the rows the text bank reader could not fit are scenario scripts.
        HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
        string[][] banks = ReadCsv(bankPath);
        Dictionary<string, int> bcol = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < banks[0].Length; c++) bcol[banks[0][c]] = c;
        for (int i = 1; i < banks.Length; i++)
        {
            if (banks[i].Length <= bcol["shape"]) continue;
            if (banks[i][bcol["shape"]] == "none") wanted.Add(banks[i][bcol["path"]]);
        }

        // path -> absolute offset, by walking the container chain.
        Dictionary<string, string[]> byPath = new Dictionary<string, string[]>(StringComparer.Ordinal);
        for (int i = 1; i < rows.Length; i++)
        {
            if (rows[i].Length < rows[0].Length) continue;
            string p = rows[i][col["path"]];
            if (!byPath.ContainsKey(p)) byPath[p] = rows[i];
        }
        Dictionary<string, long> abs = new Dictionary<string, long>(StringComparer.Ordinal);
        Func<string, int, long> Abs = null;
        Abs = delegate (string p, int guard)
        {
            long v;
            if (abs.TryGetValue(p, out v)) return v;
            string[] row = byPath[p];
            long o = long.Parse(row[col["offset"]], Inv);
            int depth = int.Parse(row[col["depth"]], Inv);
            if (depth > 0 && guard > 0) o += Abs(row[col["container"]], guard - 1);
            abs[p] = o;
            return o;
        };

        // For the opcode table: the first byte of every cell that is NOT text, counted over cells and
        // over the rows that carry it. A byte is only reported; nothing is named.
        long[] opCells = new long[256];
        int[] opRows = new int[256];
        bool[] rowHas = new bool[256];

        StringBuilder csv = new StringBuilder();
        csv.Append("path,size,cells,text_cells,strings,total_chars,max_line,first\n");
        StringBuilder sample = new StringBuilder();
        int checkedRows = 0, withText = 0, totalStrings = 0, totalChars = 0, noText = 0, maxLine = 0;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        List<string> buffer = new List<string>();

        for (int i = 1; i < rows.Length; i++)
        {
            if (rows[i].Length < rows[0].Length) continue;
            if (rows[i][col["family"]] != "text") continue;
            string path = rows[i][col["path"]];
            if (!seen.Add(path)) continue;
            if (wanted.Count > 0 && !wanted.Contains(path)) continue;

            int size = int.Parse(rows[i][col["size"]], Inv);
            long at = Abs(path, 32);
            if (at < 0 || at + size > rom.Length) continue;
            byte[] b = new byte[size];
            Array.Copy(rom, at, b, 0, size);
            checkedRows++;

            buffer.Clear();
            int cellsText = 0;
            int cells = (size + 7) / 8;
            string current = "";
            for (int k = 0; k < 256; k++) rowHas[k] = false;
            for (int c = 0; c + 1 < size; c += 8)
            {
                bool full;
                string t = Cell(b, c, out full);
                if (t == null)
                {
                    byte first = b[c];
                    opCells[first]++;
                    rowHas[first] = true;
                    if (current.Length >= minLength && IsLine(current)) buffer.Add(current);
                    current = "";
                    continue;
                }
                cellsText++;
                current += t;
                if (!full)
                {
                    if (current.Length >= minLength && IsLine(current)) buffer.Add(current);
                    current = "";
                }
            }
            if (current.Length >= minLength && IsLine(current)) buffer.Add(current);
            for (int k = 0; k < 256; k++) if (rowHas[k]) opRows[k]++;

            int chars = 0, longest = 0;
            foreach (string s in buffer) { chars += s.Length; if (s.Length > longest) longest = s.Length; }
            if (longest > maxLine) maxLine = longest;
            if (buffer.Count > 0) withText++; else noText++;
            totalStrings += buffer.Count;
            totalChars += chars;

            csv.Append(Quote(path)).Append(',').Append(size).Append(',').Append(cells).Append(',').Append(cellsText)
               .Append(',').Append(buffer.Count).Append(',').Append(chars).Append(',').Append(longest)
               .Append(',').Append(Quote(buffer.Count > 0 ? buffer[0] : "")).Append('\n');

            if (withText <= 12 && buffer.Count >= 3 && sample.Length < 4000)
            {
                sample.Append("--- ").Append(path).Append(" (").Append(size).Append(" B, ").Append(buffer.Count).Append(" strings)\n");
                for (int k = 0; k < buffer.Count && k < 6; k++) sample.Append("   ").Append(buffer[k]).Append('\n');
            }
        }

        StringBuilder ops = new StringBuilder();
        ops.Append("first_byte,cells,rows\n");
        List<int> order = new List<int>();
        for (int k = 0; k < 256; k++) if (opCells[k] > 0) order.Add(k);
        order.Sort(delegate (int a, int b2) { return opCells[b2].CompareTo(opCells[a]); });
        for (int i = 0; i < order.Count; i++)
        {
            int k = order[i];
            ops.Append("0x").Append(k.ToString("X2", Inv)).Append(',').Append(opCells[k]).Append(',').Append(opRows[k]).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "opcode-first-bytes.csv"), ops.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "scenario-strings.csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "scenario-strings-sample.txt"), sample.ToString(), new UTF8Encoding(false));
        string summary =
            "rows read " + checkedRows + "\n" +
            "  rows with at least one string : " + withText + "\n" +
            "  strings extracted             : " + totalStrings + "\n" +
            "  characters extracted          : " + totalChars + "\n" +
            "  rows with no string           : " + noText + "\n" +
            "  longest string                : " + maxLine + "\n" +
            "  strings per row (average)     : " + (checkedRows == 0 ? 0 : Math.Round((double)totalStrings / checkedRows, 2)) + "\n";
        File.WriteAllText(Path.Combine(outDir, "scenario-strings-summary.txt"), summary, new UTF8Encoding(false));
        Console.Write(summary);
        return 0;
    }

    static string Quote(string s)
    {
        if (s.IndexOf(',') < 0 && s.IndexOf('"') < 0 && s.IndexOf('\n') < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
