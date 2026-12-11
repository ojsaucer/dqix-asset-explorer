// Read-only validation of the LIA screen-layer family (data/data/ani/lay_*.lia and its .gp2 members).
// Every occurrence is resolved to its real bytes with DqixPerFilePass.Resolve, the resolver the
// per-file pass already SHA-matched against the census, and member-level LZ10 is unpacked with the
// same verified decoder. No second container reader is introduced and nothing is written except the
// output folder. The container layout checked here is stated in docs/specs/lia-screen-layer.md.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixScreenLayerRow
{
    public string Path, Container, Member, Cause = "", NameSlot0 = "", NameSlot1 = "", NameEncoding = "";
    public int MemberIndex, Count, A, B, C, TailBytes, TailMax, NameSlots;
    public long StoredLength, ResolvedLength;
    public bool Resolved, Compressed, ShaOk, Valid;
}

public static class DqixScreenLayers
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixScreenLayers <rom> <census.csv> <outDir>");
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

        MethodInfo resolve = typeof(DqixPerFilePass).GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static);
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }
        MethodInfo lz10 = typeof(DqixPerFilePass).GetMethod("Lz10Decode", BindingFlags.NonPublic | BindingFlags.Static);
        if (lz10 == null) { Console.Error.WriteLine("DqixPerFilePass.Lz10Decode not found"); return 2; }

        List<DqixScreenLayerRow> rows = new List<DqixScreenLayerRow>();
        int valid = 0, lz = 0, shaOk = 0;
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["family"]] != "screen-layer") continue;
            DqixScreenLayerRow row = new DqixScreenLayerRow();
            row.Path = f[col["path"]]; row.Container = f[col["container"]]; row.Member = f[col["member_name"]];
            row.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            row.StoredLength = Int64.Parse(f[col["size"]], Inv);
            DqixPerFileRow probe = new DqixPerFileRow();
            probe.Layer = f[col["layer"]]; probe.Path = row.Path; probe.Container = row.Container;
            probe.Member = row.Member; probe.Family = "screen-layer"; probe.Signature = f[col["signature"]];
            probe.MemberIndex = row.MemberIndex; probe.Size = row.StoredLength;
            byte[] bytes = null;
            try
            {
                object[] call = { probe, rom, all, header, col, pathIndex };
                bytes = (byte[])resolve.Invoke(null, call);
            }
            catch (TargetInvocationException error)
            {
                row.Cause = "unresolved: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
            }
            catch (Exception error) { row.Cause = "unresolved: " + error.Message; }
            if (bytes != null && bytes.Length > 0)
            {
                row.Resolved = true;
                row.ShaOk = row.Member.Length > 0
                    ? String.Equals(Hash(bytes), f[col["sha256"]], StringComparison.OrdinalIgnoreCase)
                    : String.Equals(Hash(bytes), f[col["sha256"]], StringComparison.OrdinalIgnoreCase);
                if (row.ShaOk) shaOk++;
                if (bytes.Length > 4 && bytes[0] == 0x10)
                {
                    try
                    {
                        byte[] decoded = (byte[])lz10.Invoke(null, new object[] { bytes });
                        if (decoded != null && decoded.Length > 0) { bytes = decoded; row.Compressed = true; lz++; }
                        else row.Cause = "LZ10 header but the stream decoded to nothing";
                    }
                    catch (TargetInvocationException error)
                    {
                        row.Cause = "LZ10 decode failed: " + (error.InnerException == null ? error.Message : error.InnerException.Message);
                    }
                }
                row.ResolvedLength = bytes.Length;
                if (row.Cause.Length == 0) Validate(bytes, row);
            }
            else if (row.Cause.Length == 0) row.Cause = "unresolved: no bytes";
            if (row.Valid) valid++;
            rows.Add(row);
        }

        // CSV and JSON are written only to the output folder.
        StringBuilder csv = new StringBuilder();
        csv.AppendLine("path,container,member,member_index,stored_length,decoded_length,resolved,compressed,sha_ok,valid,count,a,b,c,tail_bytes,tail_max,name_slot0,name_slot1,name_slots,name_encoding,cause");
        foreach (DqixScreenLayerRow r in rows)
        {
            csv.Append(Csv(r.Path)).Append(',').Append(Csv(r.Container)).Append(',').Append(Csv(r.Member)).Append(',')
                .Append(r.MemberIndex.ToString(Inv)).Append(',').Append(r.StoredLength.ToString(Inv)).Append(',')
                .Append(r.ResolvedLength.ToString(Inv)).Append(',').Append(r.Resolved ? "1" : "0").Append(',')
                .Append(r.Compressed ? "1" : "0").Append(',').Append(r.ShaOk ? "1" : "0").Append(',')
                .Append(r.Valid ? "1" : "0").Append(',').Append(r.Count.ToString(Inv)).Append(',')
                .Append(r.A.ToString(Inv)).Append(',').Append(r.B.ToString(Inv)).Append(',').Append(r.C.ToString(Inv)).Append(',')
                .Append(r.TailBytes.ToString(Inv)).Append(',').Append(r.TailMax.ToString(Inv)).Append(',')
                .Append(Csv(r.NameSlot0)).Append(',').Append(Csv(r.NameSlot1)).Append(',').Append(r.NameSlots.ToString(Inv)).Append(',').Append(Csv(r.NameEncoding)).Append(',')
                .Append(Csv(r.Cause)).AppendLine();
        }
        File.WriteAllText(Path.Combine(outDir, "screen-layers.csv"), csv.ToString(), new UTF8Encoding(false));

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Family"] = "screen-layer";
        summary["Occurrences"] = rows.Count;
        summary["Resolved"] = Count(rows, delegate (DqixScreenLayerRow r) { return r.Resolved; });
        summary["ShaMatched"] = shaOk;
        summary["Lz10Members"] = lz;
        summary["Valid"] = valid;
        summary["Refused"] = rows.Count - valid;
        Dictionary<string, int> causes = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> names = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (DqixScreenLayerRow r in rows)
        {
            if (r.Cause.Length > 0)
            {
                string key = r.Cause;
                int seen;
                causes.TryGetValue(key, out seen);
                causes[key] = seen + 1;
            }
            if (r.NameSlot0.Length > 0)
            {
                int seen;
                names.TryGetValue(r.NameSlot0, out seen);
                names[r.NameSlot0] = seen + 1;
            }
        }
        Dictionary<string, object> causeTable = new Dictionary<string, object>();
        foreach (KeyValuePair<string, int> pair in causes) causeTable[pair.Key] = pair.Value;
        summary["Causes"] = causeTable;
        summary["NameSlot0Values"] = names.Count;
        summary["ElapsedSeconds"] = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2);
        string json = Path.Combine(outDir, "screen-layers-summary.json");
        File.WriteAllText(json, Json.Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine(json);
        Console.WriteLine("occurrences " + rows.Count + " resolved " + Count(rows, delegate (DqixScreenLayerRow r) { return r.Resolved; })
            + " sha " + shaOk + " lz10 " + lz + " valid " + valid + " refused " + (rows.Count - valid));
        return 0;
    }

    static int Count(List<DqixScreenLayerRow> rows, Predicate<DqixScreenLayerRow> test)
    {
        int n = 0;
        foreach (DqixScreenLayerRow r in rows) if (test(r)) n++;
        return n;
    }

    // The layout the spec states. Every bound is checked against the file it came from.
    static void Validate(byte[] b, DqixScreenLayerRow row)
    {
        if (b.Length < 28) { row.Cause = "shorter than the 28-byte header"; return; }
        if (b[0] != 'L' || b[1] != 'I' || b[2] != '5' || b[3] != 0) { row.Cause = "no LI5\\0 magic"; return; }
        if (b[8] != 'N' || b[9] != 'D' || b[10] != 'S' || b[11] != 0) { row.Cause = "no NDS\\0 tag"; return; }
        uint headerSize = U32(b, 4);
        if (headerSize != 28) { row.Cause = "header size " + headerSize + " is not 28"; return; }
        uint count = U32(b, 0x18);
        int a = (int)U32(b, 0x0C), bb = (int)U32(b, 0x10), c = (int)U32(b, 0x14);
        row.Count = (int)count; row.A = a; row.B = bb; row.C = c;
        if (count == 0 || count > 4096) { row.Cause = "layer count " + count + " is out of range"; return; }
        long expectedA = 28L + 28L * count;
        if (expectedA != a) { row.Cause = "layer table ends at " + expectedA + " but the next block is at " + a; return; }
        if (a > bb || bb > c || c > b.Length) { row.Cause = "block offsets are not ascending inside the file"; return; }
        int nameBlock = c - bb;
        if (nameBlock <= 0 || nameBlock % 32 != 0) { row.Cause = "the name block is " + nameBlock + " bytes, not a multiple of 32"; return; }
        row.NameSlots = nameBlock / 32;
        if ((b.Length - c) % 2 != 0) { row.Cause = "tail is an odd number of bytes"; return; }
        row.TailBytes = b.Length - c;
        int max = 0;
        for (int i = c; i + 1 < b.Length; i += 2) { int v = U16(b, i); if (v > max) max = v; }
        row.TailMax = max;
        row.NameSlot0 = SlotName(b, bb);
        row.NameSlot1 = SlotName(b, bb + 32);
        row.NameEncoding = "empty";
        if (bb < b.Length && b[bb] != 0)
        {
            bool ascii = true;
            for (int i = bb; i < bb + 32 && i < b.Length && b[i] != 0; i++) if (b[i] < 0x20 || b[i] > 0x7E) ascii = false;
            row.NameEncoding = ascii ? "ascii" : (DqixText.IsShiftJis(b, bb) ? "shift-jis" : "unknown");
        }
        row.Valid = true;
    }

    static string SlotName(byte[] b, int at)
    {
        int end = at;
        while (end < at + 32 && end < b.Length && b[end] != 0) end++;
        byte[] slice = new byte[end - at];
        Array.Copy(b, at, slice, 0, slice.Length);
        if (DqixText.IsAscii(slice)) return DqixText.ASCII.GetString(slice);
        string sjis;
        if (DqixText.TryGetShiftJis(slice, out sjis)) return sjis;
        return "raw:" + BitConverter.ToString(slice);
    }

    static uint U32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
    static int U16(byte[] b, int o) { return b[o] | (b[o + 1] << 8); }

    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] h = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(h.Length * 2);
            foreach (byte x in h) text.Append(x.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string Csv(string text)
    {
        if (text == null) return "";
        if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 && text.IndexOf('\n') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        List<string> field = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        using (StreamReader reader = new StreamReader(path, System.Text.Encoding.UTF8))
        {
            int next;
            while ((next = reader.Read()) >= 0)
            {
                char ch = (char)next;
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (reader.Peek() == '"') { reader.Read(); cell.Append('"'); }
                        else quoted = false;
                    }
                    else cell.Append(ch);
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { field.Add(cell.ToString()); cell.Length = 0; }
                else if (ch == '\n')
                {
                    field.Add(cell.ToString()); cell.Length = 0;
                    rows.Add(field.ToArray()); field.Clear();
                }
                else if (ch != '\r') cell.Append(ch);
            }
        }
        if (cell.Length > 0 || field.Count > 0) { field.Add(cell.ToString()); rows.Add(field.ToArray()); }
        return rows.ToArray();
    }
}

public static class DqixText
{
    public static readonly System.Text.Encoding ASCII = System.Text.Encoding.ASCII;

    public static bool IsAscii(byte[] bytes)
    {
        foreach (byte b in bytes) if (b < 0x20 || b > 0x7E) return false;
        return true;
    }

    public static bool IsShiftJis(byte[] b, int at)
    {
        int end = at;
        while (end < at + 32 && end < b.Length && b[end] != 0) end++;
        byte[] slice = new byte[end - at];
        Array.Copy(b, at, slice, 0, slice.Length);
        string text;
        return TryGetShiftJis(slice, out text);
    }

    public static bool TryGetShiftJis(byte[] bytes, out string text)
    {
        text = "";
        try
        {
            System.Text.Encoding sjis = System.Text.Encoding.GetEncoding(932);
            string decoded = sjis.GetString(bytes);
            byte[] back = sjis.GetBytes(decoded);
            if (back.Length != bytes.Length) return false;
            for (int i = 0; i < back.Length; i++) if (back[i] != bytes[i]) return false;
            text = decoded;
            return decoded.Length > 0;
        }
        catch { return false; }
    }
}
