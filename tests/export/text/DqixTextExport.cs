// Read-only text export. It writes every string the proved framings read, from every census
// occurrence, to CSV and JSON. It reuses the verified container resolver (DqixPerFilePass.Resolve),
// the two framings in DqixDataTables.Tagged and the frozen GPC member decoder
// (DqixRefusedFamilies.ReadMembers); it re-implements neither. The ROM is opened read-only and
// nothing is written outside the output folder.
//   bstr:        head 12 bytes, u32 number at +0x04, one NUL-terminated text at +0x0C
//   string bank: head u32 count (low 12 bits), 8-byte (id, offset) entries, text base 12 + 8K
//   itemexpl:    head u32 count (bits 0-11), 8-byte (item id, text offset) records, text base
//                4 + 8 x count; text_id is the item id
//   item_tmn:    head u32 count (bits 0-11) and text size (bits 12-31), 16-byte records, then
//                70 names; the tail names are bound by tail position only, so text_id is tail:<n>
// Strings are exported exactly as stored: <PAGE>, <1>, <ALL_RECOVER=1,1,999 and //Name// are kept.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixTextRow
{
    public string TextId, Text, Language, Family, File, Member, SourcePath;
    public int Offset, Bytes;
}

public static class DqixTextExport
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
    static readonly string[] Languages = new string[] { "en", "fr", "de", "it", "es" };
    static readonly Encoding Utf8 = new UTF8Encoding(false);

    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    // A NUL-terminated text at a byte offset, or null when the offset does not start a text.
    static string Nul(byte[] b, int at)
    {
        if (at < 0 || at >= b.Length) return null;
        int end = at;
        while (end < b.Length && b[end] != 0) end++;
        if (end >= b.Length) return null;
        return Encoding.UTF8.GetString(b, at, end - at);
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixTextExport <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] all = ReadCsv(censusPath);
        int header = -1;
        for (int i = 0; i < all.Length; i++) if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        Dictionary<string, int> pathIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int[]> romSpans = new Dictionary<string, int[]>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] != "rom") continue;
            string path = f[col["path"]];
            pathIndex[path] = i;
            romSpans[path] = new int[] { Int32.Parse(f[col["offset"]], Inv), Int32.Parse(f[col["size"]], Inv) };
        }

        // The item-name id column, one set per language. The join test counts how many item ids the
        // itemexpl and item_tmn rows carry that this column already holds.
        Dictionary<string, HashSet<int>> itemNameIds = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        int itemNameMembers = 0, itemNameIdsRead = 0;
        List<string> itemNameNotes = new List<string>();
        foreach (KeyValuePair<string, int[]> span in romSpans)
        {
            if (!span.Key.EndsWith("/itemname.gp2", StringComparison.Ordinal)) continue;
            byte[] container = new byte[span.Value[1]];
            Array.Copy(rom, span.Value[0], container, 0, span.Value[1]);
            List<KeyValuePair<string, byte[]>> members;
            try { members = DqixRefusedFamilies.ReadMembers(container, span.Key); }
            catch (Exception error) { Console.Error.WriteLine("itemname package refused: " + error.Message); continue; }
            foreach (KeyValuePair<string, byte[]> pair in members)
            {
                if (!pair.Key.StartsWith("itemname", StringComparison.Ordinal)) continue;
                string note;
                HashSet<int> set = DqixItemIds.Read(pair.Value, out note);
                itemNameNotes.Add(pair.Key + ": " + note);
                Console.WriteLine("itemname member " + pair.Key + " ids " + set.Count + " (" + note + ")");
                if (set.Count == 0) continue;
                itemNameIds[LangOf(pair.Key)] = set;
                itemNameIdsRead += set.Count;
                itemNameMembers++;
            }
        }

        MethodInfo resolve = typeof(DqixPerFilePass).GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo lz10 = typeof(DqixPerFilePass).GetMethod("Lz10Decode", BindingFlags.NonPublic | BindingFlags.Static);
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }

        List<DqixTextRow> rows = new List<DqixTextRow>();
        Dictionary<string, List<DqixTextRow>> specialRows = new Dictionary<string, List<DqixTextRow>>(StringComparer.Ordinal);
        Dictionary<string, byte[]> byteCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int files = 0, read = 0, refused = 0, resolvedFiles = 0, specialFiles = 0, tmnRecords = 0, tmnIdsInRange = 0;
        Dictionary<string, int> refusedCauses = new Dictionary<string, int>(StringComparer.Ordinal);

        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["family"]] != "data-table") continue;
            files++;
            DqixDtFile file = new DqixDtFile();
            file.Path = f[col["path"]]; file.Container = f[col["container"]];
            file.Member = f[col["member_name"]]; file.Structure = f[col["structure"]];
            file.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            file.Size = Int64.Parse(f[col["size"]], Inv);
            file.Offset = Int64.Parse(f[col["offset"]], Inv);
            string name = file.Member.Length > 0 ? file.Member : file.Path;
            file.Family = FamilyOf(name);
            file.Lang = LangOf(name);
            DqixPerFileRow probe = new DqixPerFileRow();
            probe.Layer = f[col["layer"]]; probe.Path = file.Path; probe.Container = file.Container;
            probe.Member = file.Member; probe.Family = "data-table"; probe.Signature = f[col["signature"]];
            probe.MemberIndex = file.MemberIndex; probe.Size = file.Size;
            try
            {
                object[] call = { probe, rom, all, header, col, pathIndex };
                file.Bytes = (byte[])resolve.Invoke(null, call);
            }
            catch (TargetInvocationException error)
            {
                file.Bytes = null;
                file.Cause = "unresolved: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
            }
            catch (Exception error) { file.Bytes = null; file.Cause = "unresolved: " + error.Message; }
            if (file.Bytes == null || file.Bytes.Length == 0)
            {
                refused++;
                string why = file.Cause.Length > 0 ? file.Cause : "unresolved: no member bytes";
                int seen; refusedCauses.TryGetValue(why, out seen); refusedCauses[why] = seen + 1;
                continue;
            }
            resolvedFiles++;
            if (lz10 != null && file.Bytes.Length > 4 && file.Bytes[0] == 0x10)
            {
                try
                {
                    byte[] decoded = (byte[])lz10.Invoke(null, new object[] { file.Bytes });
                    if (decoded != null && decoded.Length > 0) file.Bytes = decoded;
                }
                catch { }
            }
            bool tagged;
            try { tagged = DqixDataTables.Tagged(file); }
            catch (Exception error) { file.Cause = "framing threw: " + error.Message; tagged = false; }
            if (!tagged)
            {
                List<DqixTextRow> produced;
                try { produced = Special(file, itemNameIds, ref tmnRecords, ref tmnIdsInRange); }
                catch (Exception error) { produced = null; file.Cause = "item framing threw: " + error.Message; }
                if (produced != null && produced.Count > 0)
                {
                    read++; specialFiles++;
                    string key = file.Path + "!" + file.Member + "@" + file.MemberIndex;
                    byteCache[key] = file.Bytes;
                    specialRows[file.Path + "!" + file.Member] = produced;
                    rows.AddRange(produced);
                    continue;
                }
                refused++;
                string why = file.Cause.Length > 0 ? file.Cause : "neither framing closes the file";
                int seen; refusedCauses.TryGetValue(why, out seen); refusedCauses[why] = seen + 1;
                continue;
            }
            read++;
            string cacheKey = file.Path + "!" + file.Member + "@" + file.MemberIndex;
            byteCache[cacheKey] = file.Bytes;
            foreach (DqixDtRec rec in file.Records)
            {
                if (rec.StringArgs.Count == 0) continue;
                string text = rec.StringArgs[0];
                long at = (long)file.Pool + rec.Values[0];
                DqixTextRow row = new DqixTextRow();
                row.TextId = rec.Tag.ToString(Inv);
                row.Text = text;
                row.Language = file.Lang;
                row.Family = file.Family;
                row.File = file.Path;
                row.Member = file.Member;
                row.SourcePath = Source(file.Path, file.Member);
                row.Offset = (int)at;
                row.Bytes = Encoding.UTF8.GetByteCount(text);
                rows.Add(row);
            }
        }

        // Verification 1: re-read a spread sample of the tag/offset rows from the cached bytes.
        int checkedRows = 0, matchedRows = 0;
        int step = Math.Max(1, rows.Count / 60);
        for (int i = 0; i < rows.Count; i += step)
        {
            DqixTextRow row = rows[i];
            if (row.Family == "itemexpl" || row.Family == "item_tmn") continue;
            string key = row.File + "!" + row.Member;
            byte[] bytes = null;
            foreach (KeyValuePair<string, byte[]> pair in byteCache)
            {
                if (pair.Key.StartsWith(key + "@", StringComparison.Ordinal)) { bytes = pair.Value; break; }
            }
            if (bytes == null) continue;
            checkedRows++;
            byte[] expected = Encoding.UTF8.GetBytes(row.Text);
            if (row.Offset + expected.Length <= bytes.Length)
            {
                bool same = true;
                for (int b = 0; b < expected.Length; b++) if (bytes[row.Offset + b] != expected[b]) { same = false; break; }
                if (same) matchedRows++;
            }
        }

        // Verification 2: read every itemexpl and item_tmn row again from the ROM bytes - slice the
        // package again by its census span, decode it again, and compare each text byte for byte.
        int reReadRows = 0, reReadMatched = 0, reReadMembers = 0;
        List<string> reReadFailures = new List<string>();
        foreach (KeyValuePair<string, List<DqixTextRow>> group in specialRows)
        {
            DqixTextRow first = group.Value[0];
            int[] span;
            string containerPath = first.File;
            int mark = containerPath.LastIndexOf('!');
            if (mark >= 0) containerPath = containerPath.Substring(0, mark);
            if (!romSpans.TryGetValue(containerPath, out span)) { reReadFailures.Add("no census span for " + containerPath); continue; }
            byte[] container = new byte[span[1]];
            Array.Copy(rom, span[0], container, 0, span[1]);
            List<KeyValuePair<string, byte[]>> members;
            try { members = DqixRefusedFamilies.ReadMembers(container, first.File); }
            catch (Exception error) { reReadFailures.Add(first.File + " refused on re-read: " + error.Message); continue; }
            byte[] memberBytes = null;
            foreach (KeyValuePair<string, byte[]> pair in members) if (pair.Key == first.Member) { memberBytes = pair.Value; break; }
            if (memberBytes == null) { reReadFailures.Add(first.Member + " missing on re-read"); continue; }
            reReadMembers++;
            foreach (DqixTextRow row in group.Value)
            {
                reReadRows++;
                string text = Nul(memberBytes, row.Offset);
                if (text != null && text == row.Text) reReadMatched++;
                else reReadFailures.Add(row.SourcePath + " at " + row.Offset + " differs on re-read");
            }
        }

        // Join test: how many item ids the itemexpl rows carry that the item-name id column holds.
        int explRows = 0, explJoined = 0;
        Dictionary<string, int> explJoinedByLanguage = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (DqixTextRow row in rows)
        {
            if (row.Family != "itemexpl") continue;
            explRows++;
            HashSet<int> set;
            int id;
            if (!Int32.TryParse(row.TextId, NumberStyles.Integer, Inv, out id)) continue;
            if (itemNameIds.TryGetValue(row.Language, out set) && set.Contains(id))
            {
                explJoined++;
                int seen; explJoinedByLanguage.TryGetValue(row.Language, out seen); explJoinedByLanguage[row.Language] = seen + 1;
            }
        }

        // Outputs.
        StringBuilder csv = new StringBuilder();
        csv.Append("text_id,text,language,family,file,member,source_path,offset,bytes\n");
        Dictionary<string, int> byLanguage = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> byFamily = new Dictionary<string, int>(StringComparer.Ordinal);
        long totalBytes = 0;
        foreach (DqixTextRow row in rows)
        {
            csv.Append(Q(row.TextId)).Append(',').Append(Q(row.Text)).Append(',').Append(Q(row.Language)).Append(',')
                .Append(Q(row.Family)).Append(',').Append(Q(row.File)).Append(',').Append(Q(row.Member)).Append(',')
                .Append(Q(row.SourcePath)).Append(',').Append(row.Offset).Append(',').Append(row.Bytes).Append('\n');
            string lang = row.Language.Length == 0 ? "(none)" : row.Language;
            int seen; byLanguage.TryGetValue(lang, out seen); byLanguage[lang] = seen + 1;
            byFamily.TryGetValue(row.Family, out seen); byFamily[row.Family] = seen + 1;
            totalBytes += row.Bytes;
        }
        File.WriteAllText(Path.Combine(outDir, "texts.csv"), csv.ToString(), Utf8);

        List<Dictionary<string, object>> json = new List<Dictionary<string, object>>();
        foreach (DqixTextRow row in rows)
        {
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["text_id"] = row.TextId; item["text"] = row.Text; item["language"] = row.Language;
            item["family"] = row.Family; item["file"] = row.File; item["member"] = row.Member;
            item["source_path"] = row.SourcePath; item["offset"] = row.Offset; item["bytes"] = row.Bytes;
            json.Add(item);
        }
        File.WriteAllText(Path.Combine(outDir, "texts.json"), Json.Serialize(json), Utf8);

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 2;
        summary["Method"] = "bstr head, id/offset string bank, itemexpl (id, offset) records and item_tmn 16-byte records with a name tail; framed with DqixDataTables.Tagged and two item framings; strings kept as stored.";
        summary["FileOccurrences"] = files;
        summary["FilesRead"] = read;
        summary["SpecialFramingFiles"] = specialFiles;
        summary["FilesRefused"] = refused;
        summary["ResolvedFiles"] = resolvedFiles;
        summary["Strings"] = rows.Count;
        summary["TextBytes"] = totalBytes;
        summary["ItemExplanations"] = byFamily.ContainsKey("itemexpl") ? byFamily["itemexpl"] : 0;
        summary["ItemExplRowsWithItemIdInNameTable"] = explJoined;
        summary["ItemExplRowsCheckedForJoin"] = explRows;
        summary["ItemExplJoinByLanguage"] = explJoinedByLanguage;
        summary["ItemTmnRecords"] = tmnRecords;
        summary["ItemTmnRecordsWithItemIdInNameTable"] = tmnIdsInRange;
        summary["ItemTmnTextRows"] = byFamily.ContainsKey("item_tmn") ? byFamily["item_tmn"] : 0;
        summary["ItemNameIdColumn"] = "u16 count of each itemname_<lang>.nat, id u16 at record +0x0C";
        summary["ItemNameMembers"] = itemNameMembers;
        summary["ItemNameNotes"] = itemNameNotes;
        summary["ItemNameIdsRead"] = itemNameIdsRead;
        summary["Languages"] = byLanguage;
        summary["Families"] = byFamily;
        summary["RefusedCauses"] = refusedCauses;
        summary["VerificationChecked"] = checkedRows;
        summary["VerificationMatched"] = matchedRows;
        summary["ItemRowReReadMembers"] = reReadMembers;
        summary["ItemRowReReadRows"] = reReadRows;
        summary["ItemRowReReadMatched"] = reReadMatched;
        summary["ItemRowReReadFailures"] = reReadFailures.Count > 20 ? reReadFailures.GetRange(0, 20) : reReadFailures;
        summary["CsvBytes"] = new FileInfo(Path.Combine(outDir, "texts.csv")).Length;
        summary["JsonBytes"] = new FileInfo(Path.Combine(outDir, "texts.json")).Length;
        File.WriteAllText(Path.Combine(outDir, "texts-summary.json"), Json.Serialize(summary), Utf8);

        Console.WriteLine("files " + files + " read " + read + " (item framings " + specialFiles + ") refused " + refused);
        Console.WriteLine("strings " + rows.Count + " bytes " + totalBytes + " verified " + matchedRows + "/" + checkedRows);
        Console.WriteLine("itemexpl " + explRows + " joined " + explJoined + " item_tmn records " + tmnRecords + " ids in name table " + tmnIdsInRange);
        Console.WriteLine("re-read from ROM " + reReadMatched + "/" + reReadRows + " rows over " + reReadMembers + " members");
        Console.WriteLine("summary: " + Path.Combine(outDir, "texts-summary.json"));
        return 0;
    }

    // The two item framings. Each returns null when the bytes do not close, so the caller keeps the
    // named refusal. itemexpl text_id is the item id the record carries. item_tmn names are bound by
    // tail position only, because the record-to-name order is not proved.
    static List<DqixTextRow> Special(DqixDtFile file, Dictionary<string, HashSet<int>> itemNameIds, ref int tmnRecords, ref int tmnIdsInRange)
    {
        string container = file.Path;
        int bang = container.LastIndexOf('!');
        if (bang >= 0) container = container.Substring(0, bang);
        int slash = container.LastIndexOf('/');
        if (slash >= 0) container = container.Substring(slash + 1);
        byte[] d = file.Bytes;
        if (d.Length < 8 || file.Member.Length == 0) return null;
        if (container == "itemexpl.gp2" && file.Member.StartsWith("itemexpl", StringComparison.Ordinal))
        {
            int count = (int)(U32(d, 0) & 0xFFF);
            int baseOffset = 4 + 8 * count;
            if (count <= 0 || baseOffset > d.Length) return null;
            List<DqixTextRow> list = new List<DqixTextRow>();
            for (int i = 0; i < count; i++)
            {
                int id = (int)U32(d, 4 + i * 8);
                int offset = (int)U32(d, 4 + i * 8 + 4);
                string text = Nul(d, baseOffset + offset);
                if (text == null) return null;
                DqixTextRow row = new DqixTextRow();
                row.TextId = id.ToString(Inv);
                row.Text = text;
                row.Language = LangOf(file.Member);
                row.Family = "itemexpl";
                row.File = file.Path;
                row.Member = file.Member;
                row.SourcePath = Source(file.Path, file.Member);
                row.Offset = baseOffset + offset;
                row.Bytes = Encoding.UTF8.GetByteCount(text);
                list.Add(row);
            }
            return list;
        }
        if (container == "item_tmn.gp2" && file.Member.StartsWith("item_tmn", StringComparison.Ordinal))
        {
            uint head = U32(d, 0);
            int count = (int)(head & 0xFFF), textSize = (int)(head >> 12);
            int recordEnd = 4 + 16 * count;
            if (count <= 0 || recordEnd + textSize != d.Length) return null;
            HashSet<int> set;
            bool haveSet = itemNameIds.TryGetValue(LangOf(file.Member), out set);
            for (int i = 0; i < count; i++)
            {
                tmnRecords++;
                if (haveSet && set.Contains((int)U32(d, 4 + i * 16 + 0x0C))) tmnIdsInRange++;
            }
            List<DqixTextRow> list = new List<DqixTextRow>();
            int at = recordEnd, index = 0;
            while (at < d.Length)
            {
                string text = Nul(d, at);
                if (text == null) return null;
                DqixTextRow row = new DqixTextRow();
                row.TextId = "tail:" + index.ToString(Inv);
                row.Text = text;
                row.Language = LangOf(file.Member);
                row.Family = "item_tmn";
                row.File = file.Path;
                row.Member = file.Member;
                row.SourcePath = Source(file.Path, file.Member);
                row.Offset = at;
                row.Bytes = Encoding.UTF8.GetByteCount(text);
                list.Add(row);
                at = SkipText(d, at);
                index++;
            }
            return list;
        }
        return null;
    }

    // The census member path already ends with !member; do not append the member twice.
    static string Source(string path, string member)
    {
        if (member.Length == 0) return path;
        if (path.EndsWith("!" + member, StringComparison.Ordinal)) return path;
        return path + "!" + member;
    }

    // Offset of the next byte after the NUL terminator at or after `at`.
    static int SkipText(byte[] d, int at)
    {
        while (at < d.Length && d[at] != 0) at++;
        return at + 1;
    }

    static string FamilyOf(string name)
    {
        string s = name;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s.Substring(bang + 1);
        int dot = s.LastIndexOf('.');
        if (dot > 0) s = s.Substring(0, dot);
        foreach (string lang in Languages)
        {
            if (s.Length > 3 && s.EndsWith("_" + lang, StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 3);
                break;
            }
        }
        // bstr member names carry the block number; the family is the block kind, not the number.
        if (s.Length > 4 && s.StartsWith("bstr", StringComparison.Ordinal))
        {
            bool digits = true;
            for (int i = 4; i < s.Length; i++) if (!Char.IsDigit(s[i])) { digits = false; break; }
            if (digits) return "bstr";
        }
        return s;
    }

    static string LangOf(string name)
    {
        string s = name;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s.Substring(bang + 1);
        int dot = s.LastIndexOf('.');
        if (dot > 0) s = s.Substring(0, dot);
        foreach (string lang in Languages)
        {
            if (s.EndsWith("_" + lang, StringComparison.OrdinalIgnoreCase)) return lang;
        }
        return "";
    }

    static string Q(string value)
    {
        if (value == null) return "\"\"";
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
                    if (c == '"')
                    {
                        if (reader.Peek() == '"') { cell.Append('"'); reader.Read(); }
                        else quoted = false;
                    }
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
        return rows.ToArray();
    }
}
