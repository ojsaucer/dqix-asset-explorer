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
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixTextRow
{
    public string TextId, Text, Language, Family, File, Member, SourcePath;
    public int Offset, Bytes;
}

// One row for each data-table census occurrence, whether it passes, is a named refusal or fails.
public sealed class DqixTextFile
{
    public string Family, Language, Member, Path, Container, Status, Reason, Sha256;
    public int MemberIndex, Records, Strings;
    public long Size;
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
        List<DqixTextFile> fileRows = new List<DqixTextFile>();
        Dictionary<string, List<DqixTextRow>> specialRows = new Dictionary<string, List<DqixTextRow>>(StringComparer.Ordinal);
        Dictionary<string, byte[]> byteCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int files = 0, read = 0, refused = 0, failed = 0, resolvedFiles = 0, specialFiles = 0, tmnRecords = 0, tmnIdsInRange = 0;
        Dictionary<string, int> refusedCauses = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> statusCounts = new Dictionary<string, int>(StringComparer.Ordinal);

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
            DqixTextFile fr = new DqixTextFile();
            fr.Family = file.Family; fr.Language = file.Lang; fr.Member = file.Member; fr.Path = file.Path;
            fr.Container = file.Container; fr.MemberIndex = file.MemberIndex; fr.Size = file.Size;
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
                fr.Status = "refused"; fr.Reason = why;
                fileRows.Add(fr);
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
            // The proved stride families use the same inner decode rule as DqixStrideProof: a
            // leading 0x10/0x11 byte is an LZ stream when the decompressor accepts it, and the raw
            // bytes when it does not (actdamage_a starts with count 0x11, not an LZ prefix).
            int stride = StrideOf(file.Family);
            if (stride > 0 && file.Bytes.Length > 4 && (file.Bytes[0] == 0x10 || file.Bytes[0] == 0x11))
            {
                try
                {
                    byte[] decoded = DqixLzDecompressor.Decompress(file.Bytes);
                    if (decoded != null && decoded.Length > 0) file.Bytes = decoded;
                }
                catch { }
            }
            fr.Sha256 = Sha256(file.Bytes);
            bool tagged;
            try { tagged = DqixDataTables.Tagged(file); }
            catch (Exception error) { file.Cause = "framing threw: " + error.Message; tagged = false; }
            if (!tagged)
            {
                List<DqixTextRow> produced = null;
                int records = 0;
                string why = null;
                if (stride > 0)
                {
                    try { produced = Stride(file, stride, out records, out why); }
                    catch (Exception error) { why = "stride framing threw: " + error.Message; }
                }
                else
                {
                    try { produced = Special(file, itemNameIds, ref tmnRecords, ref tmnIdsInRange, out records); }
                    catch (Exception error) { why = "special framing threw: " + error.Message; }
                }
                if (produced != null)
                {
                    read++; specialFiles++;
                    fr.Status = "pass"; fr.Reason = ""; fr.Records = records; fr.Strings = produced.Count;
                    fileRows.Add(fr);
                    string key = file.Path + "!" + file.Member + "@" + file.MemberIndex;
                    byteCache[key] = file.Bytes;
                    if (produced.Count > 0 && file.Path.IndexOf('!') >= 0) specialRows[key] = produced;
                    rows.AddRange(produced);
                    continue;
                }
                refused++;
                if (String.IsNullOrEmpty(why)) why = RefusalReason(file);
                int seen; refusedCauses.TryGetValue(why, out seen); refusedCauses[why] = seen + 1;
                fr.Status = "refused"; fr.Reason = why; fr.Records = records;
                fileRows.Add(fr);
                continue;
            }
            read++;
            fr.Status = "pass"; fr.Reason = ""; fr.Records = file.Records.Count; fr.Strings = 0;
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
                fr.Strings++;
            }
            fileRows.Add(fr);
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

        // Write the 303-row manifest: every data-table occurrence gets one status row.
        foreach (DqixTextFile fr in fileRows)
        {
            int seen;
            statusCounts.TryGetValue(fr.Status, out seen); statusCounts[fr.Status] = seen + 1;
        }
        StringBuilder manifest = new StringBuilder();
        manifest.Append("family\tlanguage\tmember\tpath\tcontainer\tmember_index\tstatus\treason\trecords\tstrings\tbytes\tsha256\n");
        foreach (DqixTextFile fr in fileRows)
        {
            manifest.Append(Tab(fr.Family)).Append('\t').Append(Tab(fr.Language)).Append('\t').Append(Tab(fr.Member)).Append('\t')
                .Append(Tab(fr.Path)).Append('\t').Append(Tab(fr.Container)).Append('\t').Append(fr.MemberIndex).Append('\t')
                .Append(fr.Status).Append('\t').Append(Tab(fr.Reason)).Append('\t').Append(fr.Records).Append('\t')
                .Append(fr.Strings).Append('\t').Append(fr.Size).Append('\t').Append(fr.Sha256 ?? "").Append('\n');
        }
        string manifestPath = Path.Combine(outDir, "file-manifest.tsv");
        File.WriteAllText(manifestPath, manifest.ToString(), Utf8);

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
        summary["Method"] = "bstr head, id/offset string bank, itemexpl (id, offset) records, item_tmn 16-byte records with a name tail, itemname 16-byte records with singular/plural names, itemexpl copies in itemexpl.gp2 and iteminfo packages, and proved stride families (actdt_a/b 60, mon_trv1/2 8, skl_art 16, strstd 8, tv 32, expadj 4, actdamage_a/b 8, actname 8, itembtlprm 44, mon_moddata 64); framed with DqixDataTables.Tagged and the existing special/stride framings; strings kept as stored.";
        summary["FileOccurrences"] = files;
        summary["FilesRead"] = read;
        summary["FilesPassed"] = read;
        summary["SpecialFramingFiles"] = specialFiles;
        summary["FilesRefused"] = refused;
        summary["FilesFailed"] = failed;
        summary["StatusCounts"] = statusCounts;
        summary["FileManifest"] = manifestPath;
        summary["FileManifestRows"] = fileRows.Count;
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

        Console.WriteLine("files " + files + " pass " + read + " (special framings " + specialFiles + ") refused " + refused + " fail " + failed);
        Console.WriteLine("file manifest: " + manifestPath + " rows " + fileRows.Count);
        Console.WriteLine("strings " + rows.Count + " bytes " + totalBytes + " verified " + matchedRows + "/" + checkedRows);
        Console.WriteLine("itemexpl " + explRows + " joined " + explJoined + " item_tmn records " + tmnRecords + " ids in name table " + tmnIdsInRange);
        Console.WriteLine("re-read from ROM " + reReadMatched + "/" + reReadRows + " rows over " + reReadMembers + " members");
        Console.WriteLine("summary: " + Path.Combine(outDir, "texts-summary.json"));
        return 0;
    }

    // The two item framings. Each returns null when the bytes do not close, so the caller keeps the
    // named refusal. itemexpl text_id is the item id the record carries. item_tmn names are bound by
    // tail position only, because the record-to-name order is not proved.
    static List<DqixTextRow> Special(DqixDtFile file, Dictionary<string, HashSet<int>> itemNameIds, ref int tmnRecords, ref int tmnIdsInRange, out int records)
    {
        records = 0;
        string container = file.Path;
        int bang = container.LastIndexOf('!');
        if (bang >= 0) container = container.Substring(0, bang);
        int slash = container.LastIndexOf('/');
        if (slash >= 0) container = container.Substring(slash + 1);
        byte[] d = file.Bytes;
        if (d.Length < 8 || file.Member.Length == 0) return null;
        // itemexpl lives in itemexpl.gp2 and is also stored byte-identical inside each iteminfo_*.gp2 package.
        // The same proved framing reads both copies; every census occurrence is exported.
        if ((container == "itemexpl.gp2" || container.StartsWith("iteminfo_", StringComparison.Ordinal)) && file.Member.StartsWith("itemexpl", StringComparison.Ordinal))
        {
            int count = (int)(U32(d, 0) & 0xFFF);
            int baseOffset = 4 + 8 * count;
            if (count <= 0 || baseOffset > d.Length) return null;
            records = count;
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
            records = count;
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
        if (container == "itemname.gp2" && file.Member.StartsWith("itemname", StringComparison.Ordinal))
            return ItemNames(file, out records);
        return null;
    }

    // itemname: the id u16 at record +0x0C is proved; the English head count equals the walk, the
    // other languages are counted by the same walk (DqixItemIds). Names and plurals sit in the
    // NUL-terminated tail at 4 + 16 x count and are addressed by the record's two u32 offsets.
    static List<DqixTextRow> ItemNames(DqixDtFile file, out int records)
    {
        records = 0;
        byte[] d = file.Bytes;
        if (d == null || d.Length < 20) return null;
        HashSet<int> seen = new HashSet<int>();
        int walked = 0;
        while (4 + 16 * (walked + 1) <= d.Length)
        {
            int id = U16(d, 4 + 16 * walked + 0x0C);
            if (id < DqixItemIds.FirstItemId || id > DqixItemIds.LastItemId) break;
            if (!seen.Add(id)) break;
            walked++;
            if (walked > 8192) break;
        }
        int stringBase = 4 + 16 * walked;
        if (walked <= 0 || stringBase > d.Length) return null;
        int at = stringBase, names = 0;
        while (at < d.Length)
        {
            int end = at;
            while (end < d.Length && d[end] != 0) end++;
            if (end >= d.Length) return null;
            if (end > at) names++;
            at = end + 1;
        }
        if (at != d.Length || names < walked) return null;
        List<DqixTextRow> list = new List<DqixTextRow>();
        for (int i = 0; i < walked; i++)
        {
            int rec = 4 + 16 * i;
            int id = U16(d, rec + 0x0C);
            long nameAt = (long)stringBase + U32(d, rec);
            long pluralAt = (long)stringBase + U32(d, rec + 4);
            if (nameAt < stringBase || nameAt >= d.Length || pluralAt < stringBase || pluralAt >= d.Length) return null;
            string name = Nul(d, (int)nameAt), plural = Nul(d, (int)pluralAt);
            if (name == null || plural == null) return null;
            list.Add(TextRow("itemname", file.Lang, id.ToString(Inv), name, (int)nameAt, file));
            list.Add(TextRow("itemname", file.Lang, id.ToString(Inv) + ":plural", plural, (int)pluralAt, file));
        }
        records = walked;
        return list;
    }

    static DqixTextRow TextRow(string family, string language, string textId, string text, int at, DqixDtFile file)
    {
        DqixTextRow row = new DqixTextRow();
        row.TextId = textId; row.Text = text; row.Language = language; row.Family = family;
        row.File = file.Path; row.Member = file.Member; row.SourcePath = Source(file.Path, file.Member);
        row.Offset = at; row.Bytes = Encoding.UTF8.GetByteCount(text);
        return row;
    }

    static int StrideOf(string family)
    {
        switch (family)
        {
            case "actdt_a": case "actdt_b": return 60;
            case "mon_trv1": case "mon_trv2": return 8;
            case "skl_art": return 16;
            case "strstd": return 8;
            case "tv": return 32;
            case "expadj": return 4;
            case "actdamage_a": case "actdamage_b": return 8;
            case "actname": return 8;
            case "itembtlprm": return 44;
            case "mon_moddata": return 64;
            default: return 0;
        }
    }

    // The proved stride framing shared with DqixStrideProof: head u32 count (bits 0-11) and text
    // size (bits 12-31), 4 + count x stride + textSize == member length, and the text area closed
    // by NUL-terminated strings. Only records whose word1 lands on a string start carry text.
    static List<DqixTextRow> Stride(DqixDtFile file, int stride, out int records, out string reason)
    {
        records = 0; reason = "";
        byte[] d = file.Bytes;
        if (d == null || d.Length < 4) { reason = "stride framing: member too short"; return null; }
        uint head = U32(d, 0);
        int count = (int)(head & 0xFFF), textSize = (int)(head >> 12);
        int recordEnd = 4 + count * stride;
        if (count <= 0 || recordEnd + textSize != d.Length)
        {
            reason = "stride " + stride + " does not close: count " + count + ", text " + textSize + ", length " + d.Length;
            return null;
        }
        int at = recordEnd;
        while (at < d.Length)
        {
            int end = at;
            while (end < d.Length && d[end] != 0) end++;
            if (end >= d.Length) { reason = "stride " + stride + ": the text area does not end on the member end"; return null; }
            at = end + 1;
        }
        if (at != d.Length) { reason = "stride " + stride + ": the text area does not end on the member end"; return null; }
        List<DqixTextRow> list = new List<DqixTextRow>();
        for (int i = 0; i < count; i++)
        {
            int baseAt = 4 + i * stride;
            if (stride >= 8 && textSize > 0)
            {
                long textAt = (long)recordEnd + U32(d, baseAt + 4);
                if (textAt >= recordEnd && textAt < d.Length && (textAt == recordEnd || d[textAt - 1] == 0))
                {
                    string text = Nul(d, (int)textAt);
                    if (text != null && text.Length > 0)
                        list.Add(TextRow(file.Family, file.Lang, i.ToString(Inv), text, (int)textAt, file));
                }
            }
        }
        records = count;
        return list;
    }

    // Named reasons for the remaining refusals: numeric tables with no text column and the three
    // families whose count/text split does not close, measured in refused-families-2026-12-11.md.
    static string RefusalReason(DqixDtFile file)
    {
        string family = file.Family;
        if (family == "itemexpl") return "itemexpl framing did not close on the member bytes";
        if (family.StartsWith("itemdt", StringComparison.Ordinal)) return "no text column: numeric item table (itemdt fields raw; itemdt_def layout raw); not a string table";
        if (family == "itemplace2" || family == "itemdrop2") return "no text column: numeric item side table (value, item id word); typed export in DqixItemSideExport";
        if (family == "mon_data") return "no proved text framing: mon_data layout not proved (refused-families-2026-12-11)";
        if (family == "mon_list") return "no proved text framing: mon_list layout not proved (refused-families-2026-12-11)";
        if (family == "mon_btldata") return "no proved text framing: mon_btldata layout not proved (refused-families-2026-12-11)";
        if (family == "enchab") return "no text framing: head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)";
        if (family == "mons_info2") return "no text framing: head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)";
        if (family == "verinfo") return "no text framing: head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved";
        return "not read by a proved text framing (DqixDataTables.Tagged, item or stride framing did not close)";
    }

    static string Sha256(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            StringBuilder text = new StringBuilder();
            foreach (byte b in sha.ComputeHash(bytes)) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string Tab(string value)
    {
        if (value == null) return "";
        return value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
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
        int slash = s.LastIndexOf('/');
        if (slash >= 0) s = s.Substring(slash + 1);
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
