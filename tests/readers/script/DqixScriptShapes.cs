// Read-only census of payload shapes inside the census "script" family.
// It resolves each occurrence to its real bytes by calling DqixPerFilePass.Resolve (the reader the
// per-file pass already verified against the census SHA-256), so no second container reader is
// introduced. It writes only to its output folder; the ROM is opened read-only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixScriptShapeRow
{
    public string Path, Container, Member, Signature, Structure, Note;
    public int MemberIndex;
    public long Size, Offset;
    public bool Resolved, Compressed, ShaOk;
    public string ExpectedSha = "";
    public int RawLength, DecodedLength;
    public string Cause = "";
    public byte[] Bytes;
    public string Sha = "";
}

public static class DqixScriptShapes
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixScriptShapes <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);
        DateTime started = DateTime.UtcNow;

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

        // The per-file pass resolver is the only container reader used here.
        MethodInfo resolve = typeof(DqixPerFilePass).GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static);
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }
        MethodInfo lz10 = typeof(DqixPerFilePass).GetMethod("Lz10Decode", BindingFlags.NonPublic | BindingFlags.Static);
        if (lz10 == null) { Console.Error.WriteLine("DqixPerFilePass.Lz10Decode not found"); return 2; }

        List<DqixScriptShapeRow> rows = new List<DqixScriptShapeRow>();
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["family"]] != "script") continue;
            DqixScriptShapeRow row = new DqixScriptShapeRow();
            row.Path = f[col["path"]]; row.Container = f[col["container"]];
            row.Member = f[col["member_name"]]; row.Signature = f[col["signature"]];
            row.Structure = f[col["structure"]]; row.Note = f[col["note"]];
            row.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            row.Size = Int64.Parse(f[col["size"]], Inv);
            row.ExpectedSha = f[col["sha256"]];
            row.Offset = Int64.Parse(f[col["offset"]], Inv);
            DqixPerFileRow probe = new DqixPerFileRow();
            probe.Layer = f[col["layer"]]; probe.Path = row.Path; probe.Container = row.Container;
            probe.Member = row.Member; probe.Family = "script"; probe.Signature = row.Signature;
            probe.MemberIndex = row.MemberIndex; probe.Size = row.Size;
            try
            {
                object[] call = { probe, rom, all, header, col, pathIndex };
                row.Bytes = (byte[])resolve.Invoke(null, call);
                row.Resolved = row.Bytes != null && row.Bytes.Length > 0;
                if (!row.Resolved) row.Cause = "unresolved: no member bytes";
            }
            catch (TargetInvocationException error)
            {
                row.Cause = "unresolved: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
            }
            catch (Exception error) { row.Cause = "unresolved: " + error.Message; }
            if (row.Resolved)
            {
                row.Sha = Hash(row.Bytes);
                row.ShaOk = String.Equals(row.Sha, row.ExpectedSha, StringComparison.OrdinalIgnoreCase);
                row.RawLength = row.Bytes.Length;
                row.DecodedLength = row.Bytes.Length;
                // A member can carry its own LZ10 stream; the container reader only unpacks containers.
                // The decode is the per-file pass's own verified LZ10 reader.
                if (row.Bytes.Length > 4 && row.Bytes[0] == 0x10)
                {
                    try
                    {
                        byte[] decoded = (byte[])lz10.Invoke(null, new object[] { row.Bytes });
                        if (decoded != null && decoded.Length > 0)
                        {
                            row.Compressed = true; row.Bytes = decoded; row.DecodedLength = decoded.Length;
                        }
                        else row.Cause = "LZ10 header but the stream decoded to nothing";
                    }
                    catch (TargetInvocationException error)
                    {
                        row.Cause = "LZ10 header but decode failed: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
                    }
                }
            }
            rows.Add(row);
        }

        // ---- distinct payload shapes ----
        // A shape is: member extension, the first 8 bytes, and the base-2 length bucket.
        // Nothing about a shape is assumed: two files that differ in any of the three are two shapes.
        Dictionary<string, List<DqixScriptShapeRow>> groups = new Dictionary<string, List<DqixScriptShapeRow>>(StringComparer.Ordinal);
        List<string> order = new List<string>();
        foreach (DqixScriptShapeRow row in rows)
        {
            if (!row.Resolved) continue;
            string key = Ext(row) + "|" + Hex(row.Bytes, 8) + "|" + Bucket(row.Bytes.Length);
            List<DqixScriptShapeRow> list;
            if (!groups.TryGetValue(key, out list)) { list = new List<DqixScriptShapeRow>(); groups[key] = list; order.Add(key); }
            list.Add(row);
        }
        order.Sort(delegate (string a, string b) { return groups[b].Count.CompareTo(groups[a].Count); });

        StringBuilder csv = new StringBuilder();
        csv.Append("shape,count,ext,first_16_hex,length_min,length_max,length_bucket,signature_counts,structure_ok,structure_refused,sample_paths\n");
        List<Dictionary<string, object>> summary = new List<Dictionary<string, object>>();
        int shape = 0;
        foreach (string key in order)
        {
            List<DqixScriptShapeRow> list = groups[key];
            shape++;
            long min = Int64.MaxValue, max = 0;
            Dictionary<string, int> sigs = new Dictionary<string, int>(StringComparer.Ordinal);
            int ok = 0, refused = 0;
            StringBuilder samples = new StringBuilder();
            foreach (DqixScriptShapeRow row in list)
            {
                if (row.Bytes.Length < min) min = row.Bytes.Length;
                if (row.Bytes.Length > max) max = row.Bytes.Length;
                int seen;
                sigs.TryGetValue(row.Signature, out seen); sigs[row.Signature] = seen + 1;
                if (row.Structure == "ok") ok++; else refused++;
                if (samples.Length < 300) { if (samples.Length > 0) samples.Append(' '); samples.Append(row.Path); }
            }
            StringBuilder sigText = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in sigs) { if (sigText.Length > 0) sigText.Append('|'); sigText.Append(pair.Key).Append('=').Append(pair.Value); }
            string ext = Ext(list[0]), first16 = Hex(list[0].Bytes, 16), bucket = Bucket(list[0].Bytes.Length);
            csv.Append(shape).Append(',').Append(list.Count).Append(',').Append(ext).Append(',').Append(first16)
                .Append(',').Append(min).Append(',').Append(max).Append(',').Append(bucket)
                .Append(",ok=").Append(ok).Append(';').Append(sigText.ToString())
                .Append(',').Append(ok).Append(',').Append(refused)
                .Append(',').Append(Q(samples.ToString())).Append('\n');
            Dictionary<string, object> brief = new Dictionary<string, object>();
            brief["Shape"] = shape; brief["Count"] = list.Count; brief["Ext"] = ext;
            brief["First16Hex"] = first16; brief["Min"] = min; brief["Max"] = max; brief["Bucket"] = bucket;
            brief["StructureOk"] = ok; brief["StructureRefused"] = refused; brief["Signatures"] = sigText.ToString();
            summary.Add(brief);
        }
        File.WriteAllText(Path.Combine(outDir, "script-shapes.csv"), csv.ToString(), Encoding.UTF8);

        // One decoded sample per shape, so a human can check the bytes the shape table names.
        string dumpDir = Path.Combine(outDir, "dump");
        Directory.CreateDirectory(dumpDir);
        int dumped = 0;
        foreach (string key in order)
        {
            List<DqixScriptShapeRow> list = groups[key];
            dumped++;
            if (list[0].Bytes.Length > 8192) continue;
            File.WriteAllBytes(Path.Combine(dumpDir, "shape" + dumped.ToString("D3", Inv) + "_" + Ext(list[0]) + ".bin"), list[0].Bytes);
        }

        StringBuilder perFile = new StringBuilder();
        perFile.Append("layer_path,container,member,size,resolved,sha_match,compressed,raw_length,decoded_length,ext,first_16_hex,sha256,cause\n");
        foreach (DqixScriptShapeRow row in rows)
        {
            perFile.Append(Q(row.Path)).Append(',').Append(Q(row.Container)).Append(',').Append(Q(row.Member)).Append(',')
                .Append(row.Size).Append(',').Append(row.Resolved ? "yes" : "no").Append(',').Append(row.ShaOk ? "yes" : "no").Append(',').Append(row.Compressed ? "lz10" : "stored")
                .Append(',').Append(row.RawLength).Append(',').Append(row.DecodedLength).Append(',').Append(Ext(row)).Append(',')
                .Append(row.Resolved ? Hex(row.Bytes, 16) : "").Append(',').Append(row.Sha).Append(',').Append(Q(row.Cause)).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "script-files.csv"), perFile.ToString(), Encoding.UTF8);

        // ---- tagged table check over every resolved payload ----
        // Framing checked here is the one two public readers state:
        //   DQ9Recompiled/scripts/dq9_text_table.py @96034110232421c8af8136cb1141ba2be06808df
        //   Dragon-Quest-IX-Modern/runtime/romdata.h @052943b8ee519cea23e8d48d0baac214b489c8f3
        // header u32 count, u32 pool offset, u32 pool size, u32 extra; records u16 tag, u8 argc,
        // 2-bit types padded to 4 bytes, then argc u32 words; pool NUL-terminated strings.
        StringBuilder recCsv = new StringBuilder();
        recCsv.Append("path,record,tag,argc,type_bits,values,string_args\n");
        StringBuilder fileCsv = new StringBuilder();
        fileCsv.Append("path,ext,parse,records,count,pool,pool_size,extra,records_end,records_end_is_pool,tags\n");
        int parsed = 0, strict = 0, paddedEnd = 0, recordsTotal = 0, failDumps = 0;
        Dictionary<string, int> tagCount = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> failCause = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (DqixScriptShapeRow row in rows)
        {
            if (!row.Resolved) continue;
            string cause;
            List<int[]> records;
            int count, pool, poolSize, extra;
            if (!TryTagged(row.Bytes, out cause, out records, out count, out pool, out poolSize, out extra))
            {
                int seen; failCause.TryGetValue(cause, out seen); failCause[cause] = seen + 1;
                if (row.Bytes.Length <= 8192 && failDumps < 20) { File.WriteAllBytes(Path.Combine(outDir, "dump", "fail" + (++failDumps).ToString("D2", Inv) + "_" + Ext(row) + ".bin"), row.Bytes); }
                fileCsv.Append(Q(row.Path)).Append(',').Append(Ext(row)).Append(",no,,,,,,,").Append(Q(cause)).Append('\n');
                continue;
            }
            parsed++;
            int end = 16;
            for (int i = 0; i < records.Count; i++) end += RecordSize(row.Bytes, end);
            if (end == pool) strict++;
            bool gapPadded = true;
            for (int g = end; g < pool; g++) if (row.Bytes[g] != 0xFF) { gapPadded = false; break; }
            if (gapPadded) paddedEnd++;
            recordsTotal += records.Count;
            StringBuilder tags = new StringBuilder();
            for (int i = 0; i < records.Count; i++)
            {
                int[] rec = records[i];
                string tag = rec[0].ToString("x4", Inv);
                int seen; tagCount.TryGetValue(tag, out seen); tagCount[tag] = seen + 1;
                if (tags.Length < 200) { if (tags.Length > 0) tags.Append(' '); tags.Append(tag); }
                StringBuilder values = new StringBuilder(), strings = new StringBuilder();
                int typeByte = row.Bytes[rec[1] + 3];
                int argc = rec[2];
                for (int a = 0; a < argc; a++)
                {
                    uint value = (uint)U32(row.Bytes, rec[1] + rec[3] + 4 * a);
                    if (a > 0) values.Append(' ');
                    values.Append(value.ToString(Inv));
                    int type = ((typeByte >> (2 * (a % 4))) & 3);
                    if (type == 0 && (strings.Length == 0 || strings[strings.Length - 1] != '|')) strings.Append(a).Append('=').Append(PoolString(row.Bytes, pool, poolSize, value)).Append('|');
                }
                recCsv.Append(Q(row.Path)).Append(',').Append(i).Append(',').Append(tag).Append(',').Append(argc).Append(',')
                    .Append(TypeBits(row.Bytes, rec[1], argc)).Append(',').Append(Q(values.ToString())).Append(',').Append(Q(strings.ToString())).Append('\n');
            }
            fileCsv.Append(Q(row.Path)).Append(',').Append(Ext(row)).Append(",yes,").Append(records.Count).Append(',')
                .Append(count).Append(',').Append(pool).Append(',').Append(poolSize).Append(',').Append(extra).Append(',')
                .Append(end).Append(',').Append(end == pool ? "yes" : "no").Append(',').Append(Q(tags.ToString())).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "tagged-files.csv"), fileCsv.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "tagged-records.csv"), recCsv.ToString(), Encoding.UTF8);

        Dictionary<string, object> tagged = new Dictionary<string, object>();
        tagged["FilesChecked"] = rows.Count;
        tagged["Parsed"] = parsed;
        tagged["RecordsEndAtPool"] = strict;
        tagged["RecordsEndInFfPadding"] = paddedEnd;
        tagged["Records"] = recordsTotal;
        tagged["Failed"] = rows.Count - parsed;
        Dictionary<string, object> fails = new Dictionary<string, object>();
        foreach (KeyValuePair<string, int> pair in failCause) fails[pair.Key] = pair.Value;
        tagged["FailureCauses"] = fails;
        tagged["TagHistogram"] = Sorted(tagCount);
        File.WriteAllText(Path.Combine(outDir, "tagged-summary.json"), Json.Serialize(tagged), Encoding.UTF8);
        Console.WriteLine("tagged tables: parsed " + parsed + " of " + rows.Count + ", records " + recordsTotal + ", end at pool " + strict);

        Dictionary<string, object> top = new Dictionary<string, object>();
        top["Rows"] = rows.Count;
        top["Resolved"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return r.Resolved; }).Count;
        top["Unresolved"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return !r.Resolved; }).Count;
        top["Shapes"] = groups.Count;
        top["MinimapRows"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return r.Path.IndexOf("minimap.gp2", StringComparison.Ordinal) >= 0; }).Count;
        top["ShaMatched"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return r.ShaOk; }).Count;
        top["Lz10Members"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return r.Compressed; }).Count;
        top["StoredMembers"] = rows.FindAll(delegate (DqixScriptShapeRow r) { return r.Resolved && !r.Compressed; }).Count;
        top["Shapes"] = groups.Count;
        top["Top"] = summary;
        top["ElapsedSeconds"] = Math.Round((DateTime.UtcNow - started).TotalSeconds, 1);
        top["Method"] = "Census 'script' rows resolved with DqixPerFilePass.Resolve; shapes grouped by extension, first 8 bytes and base-2 length bucket.";
        File.WriteAllText(Path.Combine(outDir, "script-shapes-summary.json"), Json.Serialize(top), Encoding.UTF8);

        Console.WriteLine("script rows " + rows.Count + " resolved " + top["Resolved"] + " shapes " + groups.Count + " elapsed " + top["ElapsedSeconds"] + " s");
        foreach (Dictionary<string, object> brief in summary)
        {
            if ((int)brief["Count"] < 5) continue;
            Console.WriteLine("  shape " + brief["Shape"] + ": " + brief["Count"] + " x " + brief["Ext"] + " first " + brief["First16Hex"]
                + " len " + brief["Min"] + ".." + brief["Max"] + " ok " + brief["StructureOk"] + " refused " + brief["StructureRefused"]);
        }
        return 0;
    }

    // Parses one payload as a tagged data table. Cause is set when it is not one.
    static bool TryTagged(byte[] b, out string cause, out List<int[]> records, out int count, out int pool, out int poolSize, out int extra)
    {
        cause = ""; records = null; count = pool = poolSize = extra = 0;
        if (b.Length < 16) { cause = "shorter than the 16-byte header"; return false; }
        count = (int)U32(b, 0); pool = (int)U32(b, 4); poolSize = (int)U32(b, 8); extra = (int)U32(b, 12);
        if (pool < 16 || pool > b.Length) { cause = "pool offset outside the file"; return false; }
        if (poolSize < 0 || pool + poolSize > b.Length) { cause = "string pool runs past the file"; return false; }
        if (count < 0 || count > 20000) { cause = "record count out of range"; return false; }
        records = new List<int[]>(count);
        int p = 16;
        for (int i = 0; i < count; i++)
        {
            if (p + 4 > pool) { cause = "records run into the pool"; return false; }
            int tag = b[p] | b[p + 1] << 8, argc = b[p + 2];
            int head = 3 + Math.Max(1, (argc + 3) / 4);
            head += (4 - head % 4) % 4;
            if (p + head + 4 * argc > pool) { cause = "a record runs into the pool"; return false; }
            records.Add(new int[] { tag, p, argc, head });
            p += head + 4 * argc;
        }
        return true;
    }

    static int RecordSize(byte[] b, int at)
    {
        int argc = b[at + 2];
        int head = 3 + Math.Max(1, (argc + 3) / 4);
        head += (4 - head % 4) % 4;
        return head + 4 * argc;
    }

    static string TypeBits(byte[] b, int at, int argc)
    {
        int bytes = Math.Max(1, (argc + 3) / 4);
        StringBuilder text = new StringBuilder();
        for (int a = 0; a < argc; a++)
        {
            int typeByte = b[at + 3 + a / 4];
            if (a > 0) text.Append(' ');
            text.Append((typeByte >> (2 * (a % 4))) & 3);
        }
        return text.ToString();
    }

    static string PoolString(byte[] b, int pool, int poolSize, uint offset)
    {
        if (offset == 0xFFFFFFFF) return "(none)";
        long at = pool + offset;
        if (offset > poolSize || at >= b.Length) return "(offset out of pool)";
        int end = (int)at;
        while (end < b.Length && b[end] != 0) end++;
        StringBuilder text = new StringBuilder();
        for (int i = (int)at; i < end; i++)
        {
            byte value = b[i];
            if (value >= 32 && value < 127) text.Append((char)value);
            else text.Append('<').Append(value.ToString("x2", Inv)).Append('>');
        }
        return text.ToString();
    }

    static Dictionary<string, object> Sorted(Dictionary<string, int> counts)
    {
        List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(counts);
        list.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
        Dictionary<string, object> table = new Dictionary<string, object>();
        foreach (KeyValuePair<string, int> pair in list) table[pair.Key] = pair.Value;
        return table;
    }

    static string Ext(DqixScriptShapeRow row)
    {
        string name = row.Member;
        if (String.IsNullOrEmpty(name)) name = Path.GetFileName(row.Path);
        int dot = name.LastIndexOf('.');
        return dot >= 0 ? name.Substring(dot + 1).ToLowerInvariant() : "(none)";
    }

    static string Bucket(int length)
    {
        int bucket = 0;
        long size = 1;
        while (size < length && bucket < 30) { size <<= 1; bucket++; }
        return "2^" + bucket.ToString(Inv);
    }

    static string Hex(byte[] bytes, int take)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < bytes.Length && i < take; i++) text.Append(bytes[i].ToString("x2", Inv));
        return text.ToString();
    }

    static string Hash(byte[] bytes)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder();
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static long U32(byte[] b, int p) { return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }

    static string Q(string value) { return "\"" + (value == null ? "" : value.Replace("\"", "\"\"")) + "\""; }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        StringBuilder field = new StringBuilder();
        List<string> current = new List<string>();
        bool quoted = false;
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8))
        {
            int c;
            while ((c = reader.Read()) >= 0)
            {
                char ch = (char)c;
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (reader.Peek() == '"') { reader.Read(); field.Append('"'); }
                        else quoted = false;
                    }
                    else field.Append(ch);
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { current.Add(field.ToString()); field.Length = 0; }
                else if (ch == '\n')
                {
                    current.Add(field.ToString()); field.Length = 0;
                    rows.Add(current.ToArray()); current.Clear();
                }
                else if (ch != '\r') field.Append(ch);
            }
        }
        if (field.Length > 0 || current.Count > 0) { current.Add(field.ToString()); rows.Add(current.ToArray()); }
        return rows.ToArray();
    }
}
