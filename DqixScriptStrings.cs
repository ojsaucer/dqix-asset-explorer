// Read-only script text for the prepared workspace.
//
// The scenario and event scripts are streams of 8-byte cells: printable text with markup, mixed with
// opcode cells. This helper writes the text a person can read, and nothing it does not read:
//
//   cells.csv         one row per cell run, broken at every padded cell   (measured)
//   joined-lines.csv  one row per line that runs across padded cells      (not proved)
//   refusals.csv      the sources this pass could not open
//   summary.json      the counts, and the basis of each output
//
// Markup is kept as written: <ADD>, <SHOP=15>, <END>, <:u> for u-umlaut, <^e> for e-circumflex, and the
// two-character \n. No character is invented from a tag, and no opcode is named.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public static class DqixScriptStrings
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    // The scenario and event script folders. The pack, bin and pack_lv5 folders hold the remaining
    // 632 script rows, but they also hold text banks, and only the census tells them apart, so this
    // stage does not read them: it would mix bank text into script text.
    static readonly string[] Folders = new string[]
    {
        "scenario", "event", "evspt_lv5"
    };

    // A joined line stops after this many cells: a join that runs across a whole table is not a line.
    const int MaxJoinCells = 64;

    static bool IsText(byte b) { return b >= 0x20 && b <= 0x7E; }

    // A script member is a localised .bin: `024_it.bin`, `ev14560_es.bin`, `101_fr.bin`. That is the
    // name shape every census `scenario-script` row carries, so the stage keeps the same scope as the
    // census and does not read the table-like .bin members that sit beside them.
    static bool IsScriptMember(string name)
    {
        if (!name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) return false;
        string stem = Path.GetFileNameWithoutExtension(name);
        int cut = stem.LastIndexOf('_');
        if (cut < 0 || cut == stem.Length - 1) return false;
        string lang = stem.Substring(cut + 1);
        return lang == "en" || lang == "fr" || lang == "de" || lang == "it" || lang == "es";
    }

    static bool HasLetter(string s)
    {
        for (int i = 0; i < s.Length; i++) if (char.IsLetter(s[i])) return true;
        return false;
    }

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

    static string Quote(string s)
    {
        if (s == null) return "";
        StringBuilder o = new StringBuilder();
        o.Append('"');
        foreach (char c in s)
        {
            if (c == '"') o.Append("\"\"");
            else if (c == '\r' || c == '\n') o.Append(' ');
            else if (c < 32) o.Append(' ');
            else o.Append(c);
        }
        o.Append('"');
        return o.ToString();
    }

    // Extracts the two outputs from one source. `member` is empty for a loose file.
    static void Extract(string sourcePath, string member, byte[] b,
        StringBuilder cells, StringBuilder lines,
        ref int cellCount, ref int lineCount, ref int rows, ref int chars)
    {
        int size = b.Length;
        int row = 0;
        string current = "";
        string sentence = "";
        int currentStart = 0, sentenceStart = 0, joinCells = 0;
        bool lastWasPadded = false;
        int at = 0;
        for (; at + 1 < size; at += 8)
        {
            int cellIndex = at / 8;
            bool full;
            string t = Cell(b, at, out full);
            if (t == null)
            {
                if (current.Length >= 4 && IsLine(current))
                {
                    row++;
                    cells.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row)
                         .Append(',').Append(currentStart).Append(',').Append(Quote(current)).Append('\n');
                    cellCount++; chars += current.Length;
                }
                if (sentence.Length >= 4 && IsLine(sentence))
                {
                    lines.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row + 1)
                         .Append(',').Append(sentenceStart).Append(',').Append(cellIndex - 1).Append(',').Append(Quote(sentence)).Append('\n');
                    lineCount++;
                }
                current = ""; sentence = ""; lastWasPadded = false;
                continue;
            }
            if (current.Length == 0) currentStart = cellIndex;
            if (sentence.Length == 0) sentenceStart = cellIndex;
            current += t;
            sentence += t;
            joinCells++;
            // A raw run also stops at 64 cells: a printable run that goes on for a whole file is not a line.
            if (current.Length >= MaxJoinCells * 8)
            {
                if (current.Length >= 4 && IsLine(current))
                {
                    row++;
                    cells.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row)
                         .Append(',').Append(currentStart).Append(',').Append(Quote(current)).Append('\n');
                    cellCount++; chars += current.Length;
                }
                current = "";
            }
            if (lastWasPadded) { row++; }
            if (joinCells >= MaxJoinCells)
            {
                if (sentence.Length >= 4 && IsLine(sentence))
                {
                    lines.Append(Quote(sourcePath)).Append(",").Append(Quote(member)).Append(",").Append(row + 1)
                         .Append(",").Append(sentenceStart).Append(",").Append(cellIndex).Append(",").Append(Quote(sentence)).Append('\n');
                    lineCount++;
                }
                sentence = "";
                joinCells = 0;
                lastWasPadded = false;
            }
            lastWasPadded = false;
            if (!full)
            {
                if (current.Length >= 4 && IsLine(current))
                {
                    row++;
                    cells.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row)
                         .Append(',').Append(currentStart).Append(',').Append(Quote(current)).Append('\n');
                    cellCount++; chars += current.Length;
                }
                current = "";
                lastWasPadded = true;
            }
        }
        if (current.Length >= 4 && IsLine(current))
        {
            row++;
            cells.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row)
                 .Append(',').Append(currentStart).Append(',').Append(Quote(current)).Append('\n');
            cellCount++; chars += current.Length;
        }
        if (sentence.Length >= 4 && IsLine(sentence))
        {
            lines.Append(Quote(sourcePath)).Append(',').Append(Quote(member)).Append(',').Append(row + 1)
                 .Append(',').Append(sentenceStart).Append(',').Append((size - 1) / 8).Append(',').Append(Quote(sentence)).Append('\n');
            lineCount++;
        }
    }

    // unpackedRoot is the prepared workspace's UNPACKED directory. outputDir receives SCRIPT_STRINGS.
    public static string Write(string unpackedRoot, string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        StringBuilder cells = new StringBuilder("source_path,member,row,cell_index,text\n");
        StringBuilder lines = new StringBuilder("source_path,member,row,start_cell,end_cell,text\n");
        StringBuilder refusals = new StringBuilder("source_path,member,reason\n");

        int files = 0, packages = 0, members = 0, loose = 0, refused = 0;
        int cellCount = 0, lineCount = 0, rows = 0, chars = 0;

        string data = Path.Combine(unpackedRoot, "data", "data");
        if (!Directory.Exists(data)) throw new DirectoryNotFoundException("UNPACKED data folder not found: " + data);

        foreach (string folder in Folders)
        {
            string dir = Path.Combine(data, folder);
            if (!Directory.Exists(dir)) continue;
            string[] found = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
            Array.Sort(found, StringComparer.Ordinal);
            foreach (string path in found)
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".gp2" && ext != ".bin") continue;
                files++;
                string relative = path.Substring(unpackedRoot.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (ext == ".bin")
                {
                    loose++;
                    Extract(relative, "", File.ReadAllBytes(path), cells, lines, ref cellCount, ref lineCount, ref rows, ref chars);
                    continue;
                }
                // A package: every member is read with the product reader, which decodes what the
                // container stored compressed.
                try
                {
                    DqixPackage package = DqixPackage.ReadFile(path);
                    packages++;
                    foreach (DqixGpcVerifier.Member member in package.Members)
                    {
                        if (member.Name == null || !IsScriptMember(member.Name)) continue;
                        if (member.Data == null || member.Data.Length == 0) continue;
                        members++;
                        Extract(relative, member.Name, member.Data, cells, lines, ref cellCount, ref lineCount, ref rows, ref chars);
                    }
                }
                catch (Exception error)
                {
                    refused++;
                    refusals.Append(Quote(relative)).Append(",,").Append(Quote(error.Message)).Append('\n');
                }
            }
        }

        File.WriteAllText(Path.Combine(outputDir, "cells.csv"), cells.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outputDir, "joined-lines.csv"), lines.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outputDir, "refusals.csv"), refusals.ToString(), new UTF8Encoding(false));

        StringBuilder summary = new StringBuilder();
        summary.Append("{\n");
        summary.Append("  \"schema\": \"dqix-script-strings-1\",\n");
        summary.Append("  \"sources\": ").Append(files).Append(",\n");
        summary.Append("  \"packages\": ").Append(packages).Append(",\n");
        summary.Append("  \"package_members\": ").Append(members).Append(",\n");
        summary.Append("  \"loose_files\": ").Append(loose).Append(",\n");
        summary.Append("  \"refused_sources\": ").Append(refused).Append(",\n");
        summary.Append("  \"cells\": ").Append(cellCount).Append(",\n");
        summary.Append("  \"cell_characters\": ").Append(chars).Append(",\n");
        summary.Append("  \"joined_lines\": ").Append(lineCount).Append(",\n");
        summary.Append("  \"joined_rows\": ").Append(lineCount).Append(",\n");
        summary.Append("  \"cells_basis\": \"measured: a cell run ends at a padded cell\",\n");
        summary.Append("  \"joined_basis\": \"not proved: a line runs across padded cells\",\n");
        summary.Append("  \"markup\": \"kept as written; no character is invented from a tag\",\n");
        summary.Append("  \"opcodes\": \"not named: no lead byte has a layout on 90 percent of rows\"\n");
        summary.Append("}\n");
        File.WriteAllText(Path.Combine(outputDir, "summary.json"), summary.ToString(), new UTF8Encoding(false));
        return summary.ToString();
    }
}
