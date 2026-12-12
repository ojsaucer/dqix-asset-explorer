// Read-only string extraction and opcode-lead measurement for the `scenario-script` family.
//
// The row is a stream of 8-byte cells. A cell is text when every byte is printable ASCII (0x20..0x7E),
// or when a printable run of 2 or more bytes starts the cell, holds a letter, and the rest is 0x00
// padding. A full cell continues into the next cell.
//
// Two outputs, two names:
//   cells        - one line per cell run, broken at every padded cell (the raw reading).
//   joined-lines - a line runs across padded cells until a non-text cell, so a sentence cut by a cell
//                  boundary is put back together. basis: not proved.
//
// The opcode table counts the bytes that FOLLOW each candidate lead byte (0x01, 0x10, 0xFF) inside a
// non-text cell. No opcode is named: only the layouts are measured.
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

    // A line must read as text: three letters, a space or a markup tag or a backslash escape, and no
    // long run of one repeated character (a padding table such as "UUUUUUUUTU" is not text).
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

    static bool HasLetter(string s)
    {
        for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return true;
        return false;
    }

    // Returns the text of one cell, or null. `full` says the cell had no padding, so the cell run goes on.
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

    static readonly byte[] Leads = new byte[] { 0x01, 0x10, 0xFF };

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 4)
        {
            Console.Error.WriteLine("usage: DqixScenarioStrings <rom> <census.csv> <text-banks.csv> <outDir> [minLength] [joinSample]");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], bankPath = args[2], outDir = args[3];
        int minLength = args.Length > 4 ? int.Parse(args[4], Inv) : 4;
        int joinSample = args.Length > 5 ? int.Parse(args[5], Inv) : 200;
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] rows = ReadCsv(censusPath);
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < rows[0].Length; c++) col[rows[0][c]] = c;

        HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
        string[][] banks = ReadCsv(bankPath);
        Dictionary<string, int> bcol = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < banks[0].Length; c++) bcol[banks[0][c]] = c;
        for (int i = 1; i < banks.Length; i++)
        {
            if (banks[i].Length <= bcol["shape"]) continue;
            if (banks[i][bcol["shape"]] == "none") wanted.Add(banks[i][bcol["path"]]);
        }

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

        StringBuilder cellsCsv = new StringBuilder();
        cellsCsv.Append("path,size,cells,text_cells,cells_lines,total_chars,max_cell_line,first\n");
        StringBuilder joinedCsv = new StringBuilder();
        joinedCsv.Append("path,size,joined_lines,joined_chars,max_joined,joins,first\n");
        StringBuilder sample = new StringBuilder();
        StringBuilder joinSamples = new StringBuilder();
        StringBuilder ops = new StringBuilder();

        // lead byte -> layout (second and third byte) -> cell count, and row coverage
        Dictionary<int, Dictionary<int, long>> layoutCells = new Dictionary<int, Dictionary<int, long>>();
        Dictionary<int, Dictionary<int, int>> layoutRows = new Dictionary<int, Dictionary<int, int>>();
        Dictionary<int, int> rowsWithLead = new Dictionary<int, int>();
        foreach (byte lead in Leads)
        {
            layoutCells[(int)lead] = new Dictionary<int, long>();
            layoutRows[(int)lead] = new Dictionary<int, int>();
            rowsWithLead[(int)lead] = 0;
        }

        long cellText = 0, cell01 = 0, cell10 = 0, cellFF = 0, cellOther = 0;
        int checkedRows = 0, cellRows = 0, cellStrings = 0, cellChars = 0, maxCellLine = 0;
        int joinedRows = 0, joinedLLines = 0, joinedChars = 0, maxJoined = 0, joins = 0, joinCount = 0;
        List<string> cells = new List<string>();
        List<string> joined = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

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

            cells.Clear();
            joined.Clear();
            int textCells = 0, rowJoins = 0;
            string current = "";      // the cell run
            string sentence = "";     // the joined run
            bool lastWasPadded = false;
            HashSet<int> rowLeads = new HashSet<int>();

            for (int c = 0; c + 1 < size; c += 8)
            {
                bool full;
                string t = Cell(b, c, out full);
                if (t == null)
                {
                    // cell-type census: what this cell is
                    byte type = b[c];
                    if (type == 0x01) cell01++;
                    else if (type == 0x10) cell10++;
                    else if (type == 0xFF) cellFF++;
                    else cellOther++;
                    if (current.Length >= minLength && IsLine(current)) cells.Add(current);
                    if (sentence.Length >= minLength && IsLine(sentence)) joined.Add(sentence);
                    current = "";
                    sentence = "";
                    lastWasPadded = false;
                    // opcode lead measurement
                    byte lead = b[c];
                    if (Array.IndexOf(Leads, lead) >= 0 && c + 2 < size)
                    {
                        int layout = (b[c + 1] << 8) | b[c + 2];
                        long n;
                        layoutCells[(int)lead].TryGetValue(layout, out n);
                        layoutCells[(int)lead][layout] = n + 1;
                        if (!rowLeads.Contains((int)lead))
                        {
                            rowLeads.Add((int)lead);
                            int m;
                            layoutRows[(int)lead].TryGetValue(layout, out m);
                            layoutRows[(int)lead][layout] = m + 1;
                        }
                    }
                    continue;
                }
                textCells++;
                cellText++;
                current += t;
                if (lastWasPadded)
                {
                    rowJoins++;
                    // Only a join where BOTH sides read as text is a sample worth reading back.
                    if (joinCount < joinSample && sentence.Length >= 4 && IsLine(sentence) && t.Length >= 4 && IsLine(t))
                    {
                        joinCount++;
                        joinSamples.Append("left: [").Append(sentence).Append("] right: [").Append(t).Append("] joined: [").Append(sentence).Append(t).Append("]\n");
                    }
                }
                sentence += t;
                lastWasPadded = false;
                if (!full)
                {
                    if (current.Length >= minLength && IsLine(current)) cells.Add(current);
                    current = "";
                    lastWasPadded = true;
                }
            }
            if (current.Length >= minLength && IsLine(current)) cells.Add(current);
            if (sentence.Length >= minLength && IsLine(sentence)) joined.Add(sentence);
            foreach (int lead in rowLeads) rowsWithLead[lead]++;

            int chars = 0, longest = 0;
            foreach (string s in cells) { chars += s.Length; if (s.Length > longest) longest = s.Length; }
            if (longest > maxCellLine) maxCellLine = longest;
            if (cells.Count > 0) cellRows++;
            cellStrings += cells.Count; cellChars += chars;
            cellsCsv.Append(Quote(path)).Append(',').Append(size).Append(',').Append((size + 7) / 8).Append(',').Append(textCells)
                .Append(',').Append(cells.Count).Append(',').Append(chars).Append(',').Append(longest)
                .Append(',').Append(Quote(cells.Count > 0 ? cells[0] : "")).Append('\n');

            int jchars = 0, jlongest = 0;
            foreach (string s in joined) { jchars += s.Length; if (s.Length > jlongest) jlongest = s.Length; }
            if (jlongest > maxJoined) maxJoined = jlongest;
            if (joined.Count > 0) joinedRows++;
            joinedLLines += joined.Count; joinedChars += jchars; joins += rowJoins;
            joinedCsv.Append(Quote(path)).Append(',').Append(size).Append(',').Append(joined.Count).Append(',').Append(jchars)
                .Append(',').Append(jlongest).Append(',').Append(rowJoins)
                .Append(',').Append(Quote(joined.Count > 0 ? joined[0] : "")).Append('\n');

            if (joinedRows <= 12 && joined.Count > 0 && sample.Length < 4000)
            {
                sample.Append("--- ").Append(path).Append(" (").Append(size).Append(" B, ").Append(joined.Count).Append(" joined lines)\n");
                for (int k = 0; k < joined.Count && k < 5; k++) sample.Append("   ").Append(joined[k]).Append('\n');
            }
        }

        ops.Append("lead_byte,byte2,byte3,cells,rows_with_this_layout,rows_with_lead,share\n");
        foreach (byte lead in Leads)
        {
            Dictionary<int, long> lc = layoutCells[(int)lead];
            List<int> order = new List<int>(lc.Keys);
            order.Sort(delegate (int a, int b2) { return lc[b2].CompareTo(lc[a]); });
            for (int i = 0; i < order.Count && i < 8; i++)
            {
                int lay = order[i];
                int rnum;
                layoutRows[(int)lead].TryGetValue(lay, out rnum);
                int total = rowsWithLead[(int)lead];
                double share = total == 0 ? 0 : Math.Round(100.0 * rnum / total, 1);
                ops.Append("0x").Append(lead.ToString("X2", Inv))
                   .Append(",").Append("0x").Append(((lay >> 8) & 0xFF).ToString("X2", Inv))
                   .Append(",").Append("0x").Append((lay & 0xFF).ToString("X2", Inv))
                   .Append(",").Append(lc[lay]).Append(',').Append(rnum).Append(',').Append(total).Append(',').Append(share).Append('\n');
            }
        }

        File.WriteAllText(Path.Combine(outDir, "cells.csv"), cellsCsv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "joined-lines.csv"), joinedCsv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "joined-lines-sample.txt"), sample.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "joins-sample.txt"), joinSamples.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "opcode-leads.csv"), ops.ToString(), new UTF8Encoding(false));

        StringBuilder summary = new StringBuilder();
        summary.Append("rows read ").Append(checkedRows).Append('\n');
        summary.Append("  CELLS (raw): rows ").Append(cellRows).Append(", strings ").Append(cellStrings)
               .Append(", chars ").Append(cellChars).Append(", longest ").Append(maxCellLine).Append('\n');
        summary.Append("  JOINED-LINES: rows ").Append(joinedRows).Append(", lines ").Append(joinedLLines)
               .Append(", chars ").Append(joinedChars).Append(", longest ").Append(maxJoined).Append('\n');
        summary.Append("  joins (padded cell followed by a text cell): ").Append(joins).Append('\n');
        summary.Append("  joins where both sides read as text (sampled): ").Append(joinCount).Append('\n');
        long allCells = cellText + cell01 + cell10 + cellFF + cellOther;
        summary.Append("  CELL TYPES: text ").Append(cellText).Append(", 0x01 ").Append(cell01)
               .Append(", 0x10 ").Append(cell10).Append(", 0xFF ").Append(cellFF)
               .Append(", other ").Append(cellOther).Append(", total ").Append(allCells).Append('\n');
        summary.Append("  CELL SHARES: text ").Append(allCells == 0 ? 0 : Math.Round(100.0 * cellText / allCells, 1))
               .Append("%, 0x01 ").Append(allCells == 0 ? 0 : Math.Round(100.0 * cell01 / allCells, 1))
               .Append("%, 0x10 ").Append(allCells == 0 ? 0 : Math.Round(100.0 * cell10 / allCells, 1))
               .Append("%, 0xFF ").Append(allCells == 0 ? 0 : Math.Round(100.0 * cellFF / allCells, 1))
               .Append("%, other ").Append(allCells == 0 ? 0 : Math.Round(100.0 * cellOther / allCells, 1)).Append("%\n");
        foreach (byte lead in Leads)
        {
            summary.Append("  lead 0x").Append(lead.ToString("X2", Inv)).Append(": rows ").Append(rowsWithLead[(int)lead]).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "scenario-strings-summary.txt"), summary.ToString(), new UTF8Encoding(false));
        Console.Write(summary.ToString());
        return 0;
    }

    static string Quote(string s)
    {
        if (s.IndexOf(',') < 0 && s.IndexOf('"') < 0 && s.IndexOf('\n') < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
