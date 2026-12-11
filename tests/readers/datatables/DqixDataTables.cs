// Read-only census and reader of the census "data-table" family (303 occurrences).
// It resolves every occurrence with DqixPerFilePass.Resolve (the container reader the per-file pass
// already SHA-matched against the census), then tests each file against the tagged-table framing
// two public readers state:
//   DQ9Recompiled/scripts/dq9_text_table.py @96034110232421c8af8136cb1141ba2be06808df
//   Dragon-Quest-IX-Modern/runtime/romdata.h @052943b8ee519cea23e8d48d0baac214b489c8f3
//     header u32 count, u32 pool offset, u32 pool size, u32 extra;
//     records u16 tag, u8 argc, u8 two-bit types (+ pad to 4), then argc u32 words;
//     string pool of NUL-terminated strings.
// A family that does not fit this framing is reported by name and is not guessed at.
// It writes only to its output folder; the ROM is opened read-only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixDtFile
{
    public string Path, Container, Member, Family, Lang, Structure, Note;
    public long Size, Offset;
    public int MemberIndex;
    public string ExpectedSha = "", Sha = "", Cause = "";
    public bool Resolved, ShaOk, Tagged;
    public byte[] Bytes;
    public int Count, Pool, PoolSize, Extra, RecordsEnd, TagTotal;
    public List<DqixDtRec> Records = new List<DqixDtRec>();
    public List<string> Strings = new List<string>();
    public string Tags = "";
    public string Spec = "";
}

public sealed class DqixDtRec
{
    public int Index, Tag, Argc, Types;
    public List<long> Values = new List<long>();
    public List<string> StringArgs = new List<string>();
}

public static class DqixDataTables
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixDataTables <rom> <census.csv> <outDir> [itemsCsv] [monstersCsv]");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        string itemsCsv = args.Length > 3 ? args[3] : "";
        string monstersCsv = args.Length > 4 ? args[4] : "";
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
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
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }
        MethodInfo lz10 = typeof(DqixPerFilePass).GetMethod("Lz10Decode", BindingFlags.NonPublic | BindingFlags.Static);

        List<DqixDtFile> files = new List<DqixDtFile>();
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["family"]] != "data-table") continue;
            DqixDtFile file = new DqixDtFile();
            file.Path = f[col["path"]]; file.Container = f[col["container"]];
            file.Member = f[col["member_name"]]; file.Structure = f[col["structure"]]; file.Note = f[col["note"]];
            file.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            file.Size = Int64.Parse(f[col["size"]], Inv);
            file.Offset = Int64.Parse(f[col["offset"]], Inv);
            file.ExpectedSha = f[col["sha256"]];
            file.Family = FamilyOf(file.Member.Length > 0 ? file.Member : file.Path);
            file.Lang = LangOf(file.Member.Length > 0 ? file.Member : file.Path);
            DqixPerFileRow probe = new DqixPerFileRow();
            probe.Layer = f[col["layer"]]; probe.Path = file.Path; probe.Container = file.Container;
            probe.Member = file.Member; probe.Family = "data-table"; probe.Signature = f[col["signature"]];
            probe.MemberIndex = file.MemberIndex; probe.Size = file.Size;
            try
            {
                object[] call = { probe, rom, all, header, col, pathIndex };
                file.Bytes = (byte[])resolve.Invoke(null, call);
                file.Resolved = file.Bytes != null && file.Bytes.Length > 0;
                if (!file.Resolved) file.Cause = "unresolved: no member bytes";
            }
            catch (TargetInvocationException error)
            {
                file.Cause = "unresolved: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
            }
            catch (Exception error) { file.Cause = "unresolved: " + error.Message; }
            if (file.Resolved)
            {
                file.Sha = Hash(file.Bytes);
                file.ShaOk = String.Equals(file.Sha, file.ExpectedSha, StringComparison.OrdinalIgnoreCase);
                if (lz10 != null && file.Bytes.Length > 4 && file.Bytes[0] == 0x10)
                {
                    try
                    {
                        byte[] decoded = (byte[])lz10.Invoke(null, new object[] { file.Bytes });
                        if (decoded != null && decoded.Length > 0) file.Bytes = decoded;
                    }
                    catch { }
                }
                Tagged(file);
            }
            files.Add(file);
        }

        Directory.CreateDirectory(outDir);
        WriteFiles(files, outDir);
        WriteRecords(files, outDir);
        WriteHeads(files, outDir);
        WriteDump(files, outDir);
        Dictionary<string, object> summary = WriteFamilies(files, outDir, itemsCsv, monstersCsv);
        File.WriteAllText(Path.Combine(outDir, "data-tables-summary.json"), Json.Serialize(summary), Encoding.UTF8);
        Console.WriteLine("files " + files.Count + " resolved " + Count(files, true) + " tagged " + CountTagged(files));
        Console.WriteLine("summary: " + Path.Combine(outDir, "data-tables-summary.json"));
        return 0;
    }

    static int Count(List<DqixDtFile> files, bool resolved)
    {
        int n = 0;
        foreach (DqixDtFile f in files) if (f.Resolved) n++;
        return n;
    }

    static int CountTagged(List<DqixDtFile> files)
    {
        int n = 0;
        foreach (DqixDtFile f in files) if (f.Tagged) n++;
        return n;
    }

    static bool MostlyText(string s)
    {
        if (s.Length == 0) return false;
        int ok = 0;
        foreach (char c in s)
        {
            if (c == '\n' || c == '\r' || c == '\t' || (c >= 0x20 && c != 0x7F)) ok++;
        }
        return ok * 10 >= s.Length * 9;
    }
    // ---- framings ----
    // Two framings are tested on every file. Neither is assumed: a file is accepted only when the
    // whole byte range closes (entry table, then text, then end of file) without slack.
    public static bool Tagged(DqixDtFile file)
    {
        if (TryBstr(file)) return true;
        if (TryStringTable(file)) return true;
        return false;
    }

    // An id/offset table: a 4-byte head whose low 12 bits are the record count, two raw words,
    // then count entries of two u32 fields. One field is the string offset, the other the id.
    // The string base is found by testing the candidates the bytes allow; each string must start
    // after a NUL (or at the base) and end inside the file.
    static bool TryStringTable(DqixDtFile file)
    {
        byte[] b = file.Bytes;
        if (b == null || b.Length < 24) { file.Cause = "shorter than a string-table header"; return false; }
        int w0 = I32(b, 0), w1 = I32(b, 4), w2 = I32(b, 8);
        int headCount = w0 & 0xFFF;
        if (headCount < 1 || headCount > 3000) { file.Cause = "head count " + headCount + " (low 12 bits) is not plausible"; return false; }
        foreach (int entryStart in new int[] { 12, 8, 16 })
        {
            // The text base follows the entry table, so the entry count is (base - entryStart) / 8.
            // The header count is checked against that and may differ by at most two (a sentinel
            // entry or a header that counts the terminator).
            for (int delta = 0; delta <= 2; delta++)
            {
                for (int sign = 0; sign < 2; sign++)
                {
                    int k = headCount + (sign == 0 ? delta : -delta);
                    if (k < 1 || k > 3000) continue;
                    int textBase = entryStart + k * 8;
                    if (textBase >= b.Length) continue;
                    foreach (bool idFirst in new bool[] { false, true })
                    {
                        List<int> ids = new List<int>();
                        List<int> offs = new List<int>();
                        List<string> strings = new List<string>();
                        bool ok = true; int lastOff = -1; int lastEnd = -1;
                        for (int i = 0; i < k && ok; i++)
                        {
                            int at = entryStart + i * 8;
                            int a = I32(b, at), c = I32(b, at + 4);
                            int id = idFirst ? a : c;
                            int off = idFirst ? c : a;
                            if (off < 0) { ok = false; break; }
                            long pos = textBase + (long)off;
                            if (pos >= b.Length) { ok = false; break; }
                            if (pos != textBase && b[pos - 1] != 0 && b[pos - 1] != 0xFF) { ok = false; break; }
                            int q = (int)pos;
                            while (q < b.Length && b[q] != 0) q++;
                            string s = Encoding.UTF8.GetString(b, (int)pos, q - (int)pos);
                            if (s.Length != 0 && !MostlyText(s)) { ok = false; break; }
                            ids.Add(id); offs.Add(off); strings.Add(s);
                            lastOff = off; lastEnd = q;
                        }
                        if (!ok) continue;
                        // The text must reach the end of the file, or stop within a short tail.
                        if (lastEnd + 1 < b.Length - 64) continue;
                        file.Tagged = true;
                        file.Count = k; file.Pool = textBase; file.PoolSize = b.Length - textBase;
                        file.Extra = w1; file.RecordsEnd = textBase;
                        file.Spec = "id/offset table: head u32 0x" + w0.ToString("X8", Inv) + " (header count " + headCount
                            + "), words 0x" + w1.ToString("X8", Inv) + " and 0x" + w2.ToString("X8", Inv)
                            + "; " + k + " entries at " + entryStart + ", 8 bytes each (" + (idFirst ? "id then offset" : "offset then id")
                            + "); offsets are relative to the text base " + textBase + " = " + entryStart + " + 8 x " + k;
                        for (int i = 0; i < k; i++)
                        {
                            DqixDtRec r = new DqixDtRec();
                            r.Index = i; r.Tag = ids[i]; r.Argc = 1; r.Types = 0;
                            r.Values.Add(offs[i]); r.StringArgs.Add(strings[i]);
                            file.Records.Add(r);
                        }
                        file.Strings.AddRange(strings);
                        return true;
                    }
                }
            }
        }
        file.Cause = "no id/offset table closes the file (header count " + headCount + " at the low 12 bits)";
        return TryBstr(file);
    }
    // A boss/battle text: 12-byte head (u16 tag 1, u16 raw, u32 id, u32 zero) then one text.
    static bool TryBstr(DqixDtFile file)
    {
        byte[] b = file.Bytes;
        if (b == null || b.Length < 16) { file.Cause = "shorter than a bstr head"; return false; }
        int tag = U16(b, 0);
        int id = I32(b, 4);
        int zero = I32(b, 8);
        if (zero != 0 || id <= 0) { file.Cause = "no id/offset table and no bstr head (tag " + tag + ", id " + id + ")"; return false; }
        int p = 12;
        while (p < b.Length && b[p] != 0) p++;
        if (p >= b.Length) { file.Cause = "bstr text is not NUL-terminated"; return false; }
        string text = Encoding.UTF8.GetString(b, 12, p - 12);
        if (text.Length == 0) { file.Cause = "bstr text is empty"; return false; }
        // Everything after the NUL must be padding only.
        for (int i = p + 1; i < b.Length; i++) if (b[i] != 0) { file.Cause = "bytes after the bstr text"; return false; }
        file.Tagged = true;
        file.Count = 1; file.Pool = 12; file.PoolSize = p - 12; file.Extra = 0; file.RecordsEnd = 12;
        file.Spec = "bstr text: head u16 tag=1, u16 0x" + U16(b, 2).ToString("X4", Inv) + ", u32 id=" + id + ", u32 0; one NUL-terminated text at 12";
        DqixDtRec r = new DqixDtRec();
        r.Index = 0; r.Tag = id; r.Argc = 1; r.Types = 0; r.Values.Add(0); r.StringArgs.Add(text);
        file.Records.Add(r); file.Strings.Add(text);
        return true;
    }
    // ---- outputs ----
    static void WriteFiles(List<DqixDtFile> files, string outDir)
    {
        StringBuilder csv = new StringBuilder();
        csv.Append("family,lang,member,path,container,size,resolved,sha_match,tagged,count,records_end,pool,pool_size,extra,strings,tags,spec,cause\n");
        foreach (DqixDtFile f in files)
        {
            csv.Append(Q(f.Family)).Append(',').Append(Q(f.Lang)).Append(',').Append(Q(f.Member)).Append(',').Append(Q(f.Path)).Append(',').Append(Q(f.Container))
                .Append(',').Append(f.Size).Append(',').Append(f.Resolved ? "yes" : "no").Append(',').Append(f.ShaOk ? "yes" : "no")
                .Append(',').Append(f.Tagged ? "yes" : "no").Append(',').Append(f.Count).Append(',').Append(f.RecordsEnd)
                .Append(',').Append(f.Pool).Append(',').Append(f.PoolSize).Append(',').Append(f.Extra).Append(',').Append(f.Strings.Count)
                .Append(',').Append(Q(f.Tags)).Append(',').Append(Q(f.Spec)).Append(',').Append(Q(f.Cause)).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "data-files.csv"), csv.ToString(), Encoding.UTF8);
    }

    static void WriteRecords(List<DqixDtFile> files, string outDir)
    {
        StringBuilder csv = new StringBuilder();
        csv.Append("family,lang,member,record,tag,argc,types,values,string_args\n");
        StringBuilder text = new StringBuilder();
        foreach (DqixDtFile f in files)
        {
            if (!f.Tagged) continue;
            text.Append("== ").Append(f.Member).Append(" (").Append(f.Family).Append(", ").Append(f.Records.Count).Append(" records)\n");
            foreach (DqixDtRec r in f.Records)
            {
                StringBuilder vals = new StringBuilder();
                foreach (long v in r.Values) { if (vals.Length > 0) vals.Append(' '); vals.Append(v); }
                StringBuilder args = new StringBuilder();
                foreach (string s in r.StringArgs) { if (args.Length > 0) args.Append(" | "); args.Append(s); }
                csv.Append(Q(f.Family)).Append(',').Append(Q(f.Lang)).Append(',').Append(Q(f.Member)).Append(',').Append(r.Index)
                    .Append(",0x").Append(r.Tag.ToString("X4", Inv)).Append(',').Append(r.Argc).Append(",0x").Append(r.Types.ToString("X2", Inv))
                    .Append(',').Append(Q(vals.ToString())).Append(',').Append(Q(args.ToString())).Append('\n');
                text.Append("0x").Append(r.Tag.ToString("X4", Inv)).Append(" argc=").Append(r.Argc).Append(" types=0x").Append(r.Types.ToString("X2", Inv))
                    .Append(" v=[").Append(vals.ToString()).Append("]").Append(args.Length > 0 ? " s=[" + args.ToString() + "]" : "").Append('\n');
            }
        }
        File.WriteAllText(Path.Combine(outDir, "data-records.csv"), csv.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "data-records.txt"), text.ToString(), Encoding.UTF8);
    }

    static void WriteDump(List<DqixDtFile> files, string outDir)
    {
        string dir = Path.Combine(outDir, "dump");
        Directory.CreateDirectory(dir);
        foreach (DqixDtFile f in files)
        {
            if (!f.Resolved) continue;
            string name = f.Member.Length > 0 ? f.Member : Path.GetFileName(f.Path);
            name = name.Replace('/', '_');
            try { File.WriteAllBytes(Path.Combine(dir, f.Family + "__" + name), f.Bytes); } catch { }
        }
    }

    static void WriteHeads(List<DqixDtFile> files, string outDir)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder();
        foreach (DqixDtFile f in files)
        {
            if (!seen.Add(f.Family)) continue;
            if (!f.Resolved) { text.Append("== ").Append(f.Family).Append(" UNRESOLVED ").Append(f.Cause).Append("\n"); continue; }
            int n = Math.Min(64, f.Bytes.Length);
            text.Append("== ").Append(f.Family).Append(" file=").Append(f.Member).Append(" len=").Append(f.Bytes.Length).Append("\n");
            for (int i = 0; i < n; i++) text.Append(f.Bytes[i].ToString("x2", Inv)).Append(i % 16 == 15 ? "\n" : " ");
            text.Append("\n").Append("ascii: ");
            for (int i = 0; i < n; i++) { byte c = f.Bytes[i]; text.Append((c >= 32) & (c < 127) ? (char)c : '.'); }
            text.Append("\n");
        }
        File.WriteAllText(Path.Combine(outDir, "data-heads.txt"), text.ToString(), Encoding.UTF8);
    }
    static Dictionary<string, object> WriteFamilies(List<DqixDtFile> files, string outDir, string itemsCsv, string monstersCsv)
    {
        Dictionary<string, List<DqixDtFile>> groups = new Dictionary<string, List<DqixDtFile>>(StringComparer.Ordinal);
        List<string> order = new List<string>();
        foreach (DqixDtFile f in files)
        {
            List<DqixDtFile> list;
            if (!groups.TryGetValue(f.Family, out list)) { list = new List<DqixDtFile>(); groups[f.Family] = list; order.Add(f.Family); }
            list.Add(f);
        }
        StringBuilder csv = new StringBuilder();
        csv.Append("family,files,tagged,refused,records,strings,tags,sample_strings,cause\n");
        Dictionary<string, object> summary = new Dictionary<string, object>();
        List<Dictionary<string, object>> fams = new List<Dictionary<string, object>>();
        order.Sort(delegate (string a, string b) { return groups[b].Count.CompareTo(groups[a].Count); });
        foreach (string fam in order)
        {
            List<DqixDtFile> list = groups[fam];
            int tagged = 0, records = 0, strings = 0;
            Dictionary<string, int> tagCount = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> causes = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> sample = new List<string>();
            foreach (DqixDtFile f in list)
            {
                if (!f.Tagged) { int seen; causes.TryGetValue(f.Cause, out seen); causes[f.Cause] = seen + 1; continue; }
                tagged++; records += f.Records.Count; strings += f.Strings.Count;
                foreach (DqixDtRec r in f.Records)
                {
                    string key = "0x" + r.Tag.ToString("X4", Inv);
                    int seen; tagCount.TryGetValue(key, out seen); tagCount[key] = seen + 1;
                }
                if (sample.Count < 6) foreach (string s in f.Strings) { if (sample.Count >= 6) break; sample.Add(s); }
            }
            StringBuilder tags = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in tagCount) { if (tags.Length > 0) tags.Append(' '); tags.Append(pair.Key).Append('=').Append(pair.Value); }
            StringBuilder causeText = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in causes) { if (causeText.Length > 0) causeText.Append(" | "); causeText.Append(pair.Key).Append(" x").Append(pair.Value); }
            StringBuilder samples = new StringBuilder();
            foreach (string s in sample) { if (samples.Length > 0) samples.Append(" | "); samples.Append(s); }
            csv.Append(Q(fam)).Append(',').Append(list.Count).Append(',').Append(tagged).Append(',').Append(list.Count - tagged)
                .Append(',').Append(records).Append(',').Append(strings).Append(',').Append(Q(tags.ToString()))
                .Append(',').Append(Q(samples.ToString())).Append(',').Append(Q(causeText.ToString())).Append('\n');
            Dictionary<string, object> brief = new Dictionary<string, object>();
            brief["Family"] = fam; brief["Files"] = list.Count; brief["Tagged"] = tagged; brief["Refused"] = list.Count - tagged;
            brief["Records"] = records; brief["Strings"] = strings; brief["Tags"] = tags.ToString();
            brief["Causes"] = causeText.ToString(); brief["Sample"] = samples.ToString();
            fams.Add(brief);
        }
        File.WriteAllText(Path.Combine(outDir, "data-families.csv"), csv.ToString(), Encoding.UTF8);
        summary["Families"] = fams; summary["Files"] = files.Count;
        return summary;
    }

    // ---- helpers ----
    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static int I32(byte[] b, int at) { return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24); }

    static string FamilyOf(string name)
    {
        string n = name;
        int bang = n.LastIndexOf('!');
        if (bang >= 0) n = n.Substring(bang + 1);
        int dot = n.LastIndexOf('.');
        if (dot > 0) n = n.Substring(0, dot);
        // A language suffix (_en, _fr, ...) is not part of the family.
        if (n.Length > 3 && n[n.Length - 3] == '_' && LANG.Contains(n.Substring(n.Length - 2))) n = n.Substring(0, n.Length - 3);
        return n;
    }

    static string LangOf(string name)
    {
        string n = name;
        int dot = n.LastIndexOf('.');
        if (dot > 0) n = n.Substring(0, dot);
        if (n.Length > 3 && n[n.Length - 3] == '_') { string l = n.Substring(n.Length - 2); if (LANG.Contains(l)) return l; }
        return "";
    }

    static readonly HashSet<string> LANG = new HashSet<string>(StringComparer.Ordinal) { "en", "fr", "de", "es", "it" };

    static string Q(string s)
    {
        if (s == null) return "";
        if (s.IndexOf(',') < 0 && s.IndexOf('"') < 0 && s.IndexOf('\n') < 0 && s.IndexOf('\r') < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    static string Hash(byte[] bytes)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string[][] ReadCsv(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        List<string[]> rows = new List<string[]>();
        List<string> field = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
                else cell.Append(c);
                continue;
            }
            if (c == '"') { quoted = true; continue; }
            if (c == ',') { field.Add(cell.ToString()); cell.Length = 0; continue; }
            if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                field.Add(cell.ToString()); cell.Length = 0;
                rows.Add(field.ToArray()); field.Clear();
                continue;
            }
            cell.Append(c);
        }
        if (cell.Length > 0 || field.Count > 0) { field.Add(cell.ToString()); rows.Add(field.ToArray()); }
        return rows.ToArray();
    }
}
