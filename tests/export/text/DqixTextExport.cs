// Read-only text export. It writes every string the two proved framings already read, from every
// census occurrence, to CSV and JSON. It reuses the verified container resolver
// (DqixPerFilePass.Resolve) and the two framings in DqixDataTables.Tagged; it re-implements neither.
// The ROM is opened read-only and nothing is written outside the output folder.
//   bstr:        head 12 bytes, u32 number at +0x04, one NUL-terminated text at +0x0C
//   string bank: head u32 count (low 12 bits), 8-byte (id, offset) entries, text base 12 + 8K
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
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] == "rom") pathIndex[f[col["path"]]] = i;
        }

        MethodInfo resolve = typeof(DqixPerFilePass).GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo lz10 = typeof(DqixPerFilePass).GetMethod("Lz10Decode", BindingFlags.NonPublic | BindingFlags.Static);
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }

        List<DqixTextRow> rows = new List<DqixTextRow>();
        Dictionary<string, byte[]> byteCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int files = 0, read = 0, refused = 0, resolvedFiles = 0;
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
                row.SourcePath = file.Path + (file.Member.Length > 0 ? "!" + file.Member : "");
                row.Offset = (int)at;
                row.Bytes = Encoding.UTF8.GetByteCount(text);
                rows.Add(row);
            }
        }

        // Verification: re-read a spread sample from the cached bytes and compare byte for byte.
        int checkedRows = 0, matchedRows = 0;
        int step = Math.Max(1, rows.Count / 60);
        for (int i = 0; i < rows.Count; i += step)
        {
            DqixTextRow row = rows[i];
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
        summary["SchemaVersion"] = 1;
        summary["Method"] = "bstr head and id/offset string bank, walked with DqixDataTables.Tagged over every data-table census occurrence; strings kept as stored.";
        summary["FileOccurrences"] = files;
        summary["FilesRead"] = read;
        summary["FilesRefused"] = refused;
        summary["ResolvedFiles"] = resolvedFiles;
        summary["Strings"] = rows.Count;
        summary["TextBytes"] = totalBytes;
        summary["Languages"] = byLanguage;
        summary["Families"] = byFamily;
        summary["RefusedCauses"] = refusedCauses;
        summary["VerificationChecked"] = checkedRows;
        summary["VerificationMatched"] = matchedRows;
        summary["CsvBytes"] = new FileInfo(Path.Combine(outDir, "texts.csv")).Length;
        summary["JsonBytes"] = new FileInfo(Path.Combine(outDir, "texts.json")).Length;
        File.WriteAllText(Path.Combine(outDir, "texts-summary.json"), Json.Serialize(summary), Utf8);

        Console.WriteLine("files " + files + " read " + read + " refused " + refused);
        Console.WriteLine("strings " + rows.Count + " bytes " + totalBytes + " verified " + matchedRows + "/" + checkedRows);
        Console.WriteLine("summary: " + Path.Combine(outDir, "texts-summary.json"));
        return 0;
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
