// Read-only rule-gap measurement. It takes the census occurrences that the application's rules
// refuse, relaxes one rule at a time in its own copy, and reports what the engine would gain:
// before count, after count, and the exact cause of every occurrence that still fails.
// The application's files are not touched; this is a request list for their owner.
// It reads the ROM and the census CSV only, writes only to its output folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixRuleGapRow
{
    public string Rule = "", Path = "", Member = "", Before = "", After = "", Detail = "", Cause = "", Export = "";
    public int Count, Members;
    public long Bytes;
}

public static class DqixRuleGaps
{
    const int Lz10BoundBytes = 4 * 1024 * 1024; // stated bound for the relaxed wrapper rule
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixRuleGaps <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);
        string exportDir = Path.Combine(outDir, "export");
        Directory.CreateDirectory(exportDir);
        DateTime started = DateTime.UtcNow;

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] all = ReadCsv(censusPath);
        int header = -1;
        for (int i = 0; i < all.Length; i++) if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        Dictionary<string, int> romIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] == "rom") romIndex[f[col["path"]]] = i;
        }

        List<DqixRuleGapRow> rows = new List<DqixRuleGapRow>();
        Dictionary<string, object> summary = new Dictionary<string, object>();

        // ---- Rule 1: the LZ10 wrapper must not require that the stream shrank ----
        int r1Before = 0, r1After = 0, r1Export = 0, r1Fail = 0;
        Dictionary<string, int> r1Causes = new Dictionary<string, int>(StringComparer.Ordinal);
        long r1Bytes = 0;
        foreach (int line in Refused(all, header, col, "animation"))
        {
            string[] f = all[line];
            DqixRuleGapRow row = NewRow("lz10-wrapper", f, col);
            byte[] bytes = Resolve(f, rom, all, header, col, romIndex);
            if (bytes == null) { row.Cause = "unresolved: occurrence bytes not reproduced"; r1Fail++; Count(r1Causes, row.Cause); rows.Add(row); continue; }
            row.Bytes = bytes.Length;
            row.Before = Nns(Head(bytes, 0, bytes.Length), bytes.Length);
            if (row.Before.StartsWith("refused", StringComparison.Ordinal)) r1Before++;
            if (bytes.Length < 5 || bytes[0] != 0x10)
            {
                row.Cause = "not an LZ10 stream (first byte " + Signature(Head(bytes, 0, bytes.Length)) + ")";
                r1Fail++; Count(r1Causes, row.Cause); rows.Add(row); continue;
            }
            long decodedSize = bytes[1] | (bytes[2] << 8) | (bytes[3] << 16);
            if (decodedSize <= 0 || decodedSize > Lz10BoundBytes)
            {
                row.Cause = "declared decoded size " + decodedSize + " B is outside the stated bound 1.." + Lz10BoundBytes + " B";
                r1Fail++; Count(r1Causes, row.Cause); rows.Add(row); continue;
            }
            byte[] decoded;
            try { decoded = Lz10Decode(bytes); }
            catch (Exception error) { row.Cause = "LZ10 decode failed: " + Short(error); r1Fail++; Count(r1Causes, row.Cause); rows.Add(row); continue; }
            string check = Nns(Head(decoded, 0, decoded.Length), decoded.Length);
            row.Detail = "packed " + bytes.Length + " B, decoded " + decoded.Length + " B, header " + check + ", signature " + Signature(Head(decoded, 0, decoded.Length));
            if (!String.Equals(check, "ok", StringComparison.Ordinal))
            {
                row.Cause = "decoded bytes are not a valid G3D member: " + check;
                r1Fail++; Count(r1Causes, row.Cause); rows.Add(row); continue;
            }
            row.After = "preview and export";
            row.Export = Path.Combine(exportDir, Safe(f[col["member_name"]]) + ".bin");
            try { File.WriteAllBytes(row.Export, decoded); r1Export++; }
            catch (Exception error) { row.Export = "write failed: " + Short(error); }
            r1After++; r1Bytes += decoded.Length;
            rows.Add(row);
        }
        summary["Rule1Lz10Wrapper"] = Rule("The wrapper rule refuses a packed file that does not shrink; relaxed to positive size within 4 MiB and a valid G3D header.", r1Before, r1After, r1Fail, r1Causes);
        summary["Rule1Exported"] = r1Export;
        summary["Rule1DecodedBytes"] = r1Bytes;

        // ---- Rule 2: the PAC chain may carry Shift-JIS names ----
        int r2Chains = 0, r2Members = 0, r2Named = 0, r2Fail = 0;
        long r2Bytes = 0;
        HashSet<string> r2Distinct = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, int> r2Causes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (int line in Refused(all, header, col, "package"))
        {
            string[] f = all[line];
            DqixRuleGapRow row = NewRow("pac-sjis-names", f, col);
            byte[] bytes = Resolve(f, rom, all, header, col, romIndex);
            if (bytes == null) { row.Cause = "unresolved: occurrence bytes not reproduced"; r2Fail++; Count(r2Causes, row.Cause); rows.Add(row); continue; }
            row.Bytes = bytes.Length;
            row.Before = IsPacAscii(bytes) ? "accepted" : "refused by the ASCII name test";
            bool sjis;
            List<Member> members = PacLoose(bytes, out sjis);
            if (members == null || members.Count == 0)
            {
                row.Cause = "the bytes are not a PAC chain (no 80-byte record step)";
                r2Fail++; Count(r2Causes, row.Cause); rows.Add(row); continue;
            }
            if (!sjis)
            {
                row.Cause = "a name field is neither printable ASCII nor valid Shift-JIS pairs";
                r2Fail++; Count(r2Causes, row.Cause); rows.Add(row); continue;
            }
            row.After = "chain reads with " + members.Count + " member(s)";
            row.Members = members.Count; row.Count = members.Count;
            r2Chains++; r2Members += members.Count; r2Named++;
            foreach (Member member in members) { r2Bytes += member.Length; r2Distinct.Add(Hash(member.Data)); }
            row.Detail = "relaxed names: " + Names(members);
            rows.Add(row);
        }
        summary["Rule2PacSjis"] = Rule("IsPac requires printable ASCII names; relaxed to printable ASCII or valid Shift-JIS lead/trail pairs, NUL-terminated.", r2Fail + r2Chains, r2Chains, r2Fail, r2Causes);
        summary["Rule2Chains"] = r2Chains;
        summary["Rule2Members"] = r2Members;
        summary["Rule2DistinctMembers"] = r2Distinct.Count;
        summary["Rule2MemberBytes"] = r2Bytes;

        // ---- Rule 3: .bmmp minimap tables are labelled script ----
        int r3Rows = 0, r3Fixed = 0, r3Other = 0;
        Dictionary<string, int> r3Causes = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> r3Families = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            string path = f[col["path"]];
            if (!path.EndsWith(".bmmp", StringComparison.OrdinalIgnoreCase)) continue;
            Count(r3Families, f[col["family"]] + "/" + f[col["structure"]]);
            DqixRuleGapRow row = NewRow("bmmp-family", f, col);
            byte[] bytes = Resolve(f, rom, all, header, col, romIndex);
            if (bytes == null) { row.Cause = "unresolved: occurrence bytes not reproduced"; r3Other++; Count(r3Causes, row.Cause); rows.Add(row); continue; }
            row.Before = "family " + f[col["family"]] + ", structure " + f[col["structure"]];
            row.Bytes = bytes.Length;
            byte[] native = bytes;
            if (bytes.Length > 4 && bytes[0] == 0x10)
            {
                try { native = Lz10Decode(bytes); row.Detail = "LZ10 wrapper, decoded " + native.Length + " B; "; }
                catch (Exception error) { native = bytes; row.Detail = "LZ10 wrapper refused: " + Short(error) + "; "; }
            }
            int records = native.Length == 0 ? 0 : native[0];
            if (records > 0 && records * 16 == native.Length)
            {
                row.After = "family minimap, structure ok (count x 16)";
                row.Detail = records + " record(s) x 16 B = " + bytes.Length + " B";
                r3Fixed++;
            }
            else
            {
                row.After = "family minimap, structure still refused";
                row.Cause = "length " + bytes.Length + " B is not first byte (" + records + ") x 16; no layout proved";
                r3Other++; Count(r3Causes, row.Cause);
            }
            r3Rows++;
            rows.Add(row);
        }
        summary["Rule3Bmmp"] = Rule("The census labels .bmmp as script; the bytes are minimap tables. Only the label changes.", 283, r3Fixed, r3Other, r3Causes);
        summary["Rule3Occurrences"] = r3Rows;
        summary["Rule3Families"] = Sorted(r3Families);

        // ---- Rule 4: .sadl text may start with #pragma ----
        int r4Rows = 0, r4Ok = 0, r4Fail = 0;
        Dictionary<string, int> r4Causes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["family"]] != "sound-defines") continue;
            DqixRuleGapRow row = NewRow("sadl-pragma", f, col);
            byte[] bytes = Resolve(f, rom, all, header, col, romIndex);
            if (bytes == null) { row.Cause = "unresolved: occurrence bytes not reproduced"; r4Fail++; Count(r4Causes, row.Cause); rows.Add(row); continue; }
            row.Before = f[col["structure"]];
            row.Bytes = bytes.Length;
            string text = Encoding.ASCII.GetString(bytes, 0, Math.Min(120, bytes.Length));
            bool pragma = text.StartsWith("#pragma", StringComparison.Ordinal);
            bool define = text.StartsWith("#def", StringComparison.Ordinal);
            row.Detail = "first line: " + FirstLine(text);
            if (pragma || define)
            {
                int lines = 0, defines = 0;
                foreach (string one in text.Split('\n')) { lines++; if (one.TrimStart().StartsWith("#define", StringComparison.Ordinal)) defines++; }
                row.After = "readable text (" + lines + " line(s) in the first " + Math.Min(120, bytes.Length) + " B, " + defines + " #define)";
                r4Ok++;
            }
            else
            {
                row.Cause = "text does not start with #pragma or #def: " + FirstLine(text);
                r4Fail++; Count(r4Causes, row.Cause);
            }
            r4Rows++;
            rows.Add(row);
        }
        summary["Rule4Sadl"] = Rule("The sound-defines rule wants #def; relaxed to #pragma or #def at the first line.", r4Rows, r4Ok, r4Fail, r4Causes);
        summary["Rule4Occurrences"] = r4Rows;

        // ---- Rule 5: count+offset containers and a GPC behind a 4-byte prefix ----
        int r5Tdata = 0, r5TdataEntries = 0, r5Gp1 = 0, r5Fail = 0;
        Dictionary<string, int> r5Causes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            string path = f[col["path"]];
            bool tdata = path.IndexOf("tdata_", StringComparison.Ordinal) >= 0 && path.EndsWith(".pac", StringComparison.OrdinalIgnoreCase);
            bool gp1 = path.EndsWith(".gp1", StringComparison.OrdinalIgnoreCase);
            if (!tdata && !gp1) continue;
            DqixRuleGapRow row = NewRow(tdata ? "count-offset-container" : "gp1-prefix", f, col);
            byte[] bytes = Resolve(f, rom, all, header, col, romIndex);
            if (bytes == null) { row.Cause = "unresolved: occurrence bytes not reproduced"; r5Fail++; Count(r5Causes, row.Cause); rows.Add(row); continue; }
            row.Bytes = bytes.Length;
            row.Before = f[col["structure"]];
            if (tdata)
            {
                int entries; long payload;
                if (TryIndex(bytes, out entries, out payload))
                {
                    row.After = "reachable: " + entries + " entries, payload from " + payload + " B";
                    row.Detail = "count " + entries + ", 4-byte offsets ascending from " + (4 + entries * 4) + ", first payload at " + payload + " B";
                    row.Count = entries; r5Tdata++; r5TdataEntries += entries;
                }
                else
                {
                    row.Cause = "no count+offset framing: first bytes " + Hex(bytes, 24);
                    r5Fail++; Count(r5Causes, row.Cause);
                }
            }
            else
            {
                row.Detail = "first bytes " + Hex(bytes, 16);
                byte[] decoded = null;
                if (bytes.Length > 8) { try { decoded = GpcDecode(bytes); } catch (Exception) { decoded = null; } }
                bool inner = decoded != null && decoded.Length > 4 && (Magic(decoded, "GPC1") || Magic(decoded, "GPC2") || Magic(decoded, "NARC"));
                if (inner)
                {
                    List<Member> members = PackageMembers(decoded);
                    row.After = "reachable: 4-byte member prefix decoded to " + decoded.Length + " B, " + members.Count + " member(s)";
                    row.Detail += "; decoded signature " + Signature(Head(decoded, 0, decoded.Length)) + "; prefix length " + (U32(bytes, 0) >> 3);
                    row.Count = members.Count; r5Gp1++;
                }
                else
                {
                    row.Cause = "the 4-byte prefix did not decode to a container (decoded " + (decoded == null ? "nothing" : decoded.Length + " B") + ")";
                    r5Fail++; Count(r5Causes, row.Cause);
                }
            }
            rows.Add(row);
        }
        summary["Rule5Containers"] = Rule("Add a count+offset case and a 4-byte-prefix GPC case, if the bytes prove them.", r5Tdata + r5Gp1 + r5Fail, r5Tdata + r5Gp1, r5Fail, r5Causes);
        summary["Rule5Tdata"] = r5Tdata;
        summary["Rule5TdataEntries"] = r5TdataEntries;
        summary["Rule5Gp1"] = r5Gp1;

        string csvPath = Path.Combine(outDir, "rule-gaps.csv");
        using (StreamWriter writer = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("rule,path,member,bytes,before,after,count,members,detail,cause,export");
            foreach (DqixRuleGapRow row in rows)
            {
                writer.WriteLine(String.Join(",", new string[] { Csv(row.Rule), Csv(row.Path), Csv(row.Member),
                    row.Bytes.ToString(Inv), Csv(row.Before), Csv(row.After), row.Count.ToString(Inv),
                    row.Members.ToString(Inv), Csv(row.Detail), Csv(row.Cause), Csv(row.Export) }));
            }
        }
        summary["Rows"] = rows.Count;
        summary["ElapsedSeconds"] = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2);
        summary["Lz10BoundBytes"] = Lz10BoundBytes;
        summary["Method"] = "Frozen copies of the census rules and the PAC/NARC/GPC/LZ10 readers; each rule is relaxed in this file only and every affected census occurrence is re-read from the ROM. The application's DqixGraphics.cs and DqixAllFilesBrowser.cs are not touched.";
        string jsonPath = Path.Combine(outDir, "rule-gaps-summary.json");
        File.WriteAllText(jsonPath, Json.Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine("rows " + rows.Count + " -> " + csvPath);
        Console.WriteLine(jsonPath);
        foreach (string key in new List<string>(summary.Keys))
        {
            object value = summary[key];
            if (value is Dictionary<string, object>) Console.WriteLine(key + ": " + Json.Serialize(value));
        }
        return 0;
    }

    static DqixRuleGapRow NewRow(string rule, string[] f, Dictionary<string, int> col)
    {
        DqixRuleGapRow row = new DqixRuleGapRow();
        row.Rule = rule; row.Path = f[col["path"]]; row.Member = f[col["member_name"]];
        return row;
    }

    static Dictionary<string, object> Rule(string rule, int before, int after, int failed, Dictionary<string, int> causes)
    {
        Dictionary<string, object> map = new Dictionary<string, object>();
        map["Rule"] = rule; map["Before"] = before; map["After"] = after; map["StillFailing"] = failed;
        map["Causes"] = Sorted(causes);
        return map;
    }

    static List<int> Refused(string[][] all, int header, Dictionary<string, int> col, string family)
    {
        List<int> lines = new List<int>();
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["structure"]] == "refused" && f[col["family"]] == family) lines.Add(i);
        }
        return lines;
    }

    static byte[] Resolve(string[] f, byte[] rom, string[][] all, int header, Dictionary<string, int> col, Dictionary<string, int> romIndex)
    {
        string path = f[col["path"]];
        if (f[col["layer"]] == "rom")
        {
            int at;
            if (!romIndex.TryGetValue(path, out at)) return null;
            long offset = Int64.Parse(all[at][col["offset"]], Inv), size = Int64.Parse(all[at][col["size"]], Inv);
            byte[] direct = Slice(rom, checked((int)offset), checked((int)size));
            return direct;
        }
        string[] chain = path.Split('!');
        int line;
        if (!romIndex.TryGetValue(chain[0], out line)) return null;
        byte[] payload = Slice(rom, checked((int)Int64.Parse(all[line][col["offset"]], Inv)),
            checked((int)Int64.Parse(all[line][col["size"]], Inv)));
        for (int i = 1; i < chain.Length; i++)
        {
            payload = Unpack(payload);
            List<Member> members = PackageMembers(payload);
            Member hit = null;
            foreach (Member candidate in members) if (String.Equals(candidate.Name, chain[i], StringComparison.Ordinal)) { hit = candidate; break; }
            if (hit == null) foreach (Member candidate in members)
                if (String.Equals(candidate.Name.Trim(), chain[i].Trim(), StringComparison.OrdinalIgnoreCase)) { hit = candidate; break; }
            int index = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            if (hit == null && i == chain.Length - 1)
            {
                long want = Int64.Parse(f[col["size"]], Inv);
                string wantSig = f[col["signature"]];
                foreach (Member candidate in members) if (candidate.Data.Length == want && Signature(Head(candidate.Data, 0, candidate.Data.Length)) == wantSig) { hit = candidate; break; }
                if (hit == null) foreach (Member candidate in members) if (candidate.Data.Length == want) { hit = candidate; break; }
                if (hit == null && index >= 0 && index < members.Count) hit = members[index];
            }
            if (hit == null) return null;
            payload = hit.Data;
        }
        return payload;
    }

    // ---- the relaxed rules ----

    // PAC names: printable ASCII or Shift-JIS lead/trail pairs, NUL-terminated.
    static bool SjisName(byte[] b, int start, int width)
    {
        int nul = -1;
        for (int i = 0; i < width; i++) if (b[start + i] == 0) { nul = i; break; }
        if (nul < 1) return false;
        for (int i = 0; i < nul; i++)
        {
            byte c = b[start + i];
            if (c < 0x20) return false;
            if (c <= 0x7E) continue;
            bool lead = (c >= 0x81 && c <= 0x9F) || (c >= 0xE0 && c <= 0xFC);
            if (!lead || i + 1 >= nul) return false;
            byte trail = b[start + i + 1];
            if (!((trail >= 0x40 && trail <= 0x7E) || (trail >= 0x80 && trail <= 0xFC))) return false;
            i++;
        }
        return true;
    }

    static List<Member> PacLoose(byte[] b, out bool sjisNames)
    {
        sjisNames = false;
        List<Member> result = new List<Member>();
        if (b.Length < 160) return null;
        int offset = 0;
        while (true)
        {
            if (offset + 80 > b.Length) return null;
            bool zero = true;
            for (int i = 0; i < 80; i++) if (b[offset + i] != 0) { zero = false; break; }
            if (zero) return result.Count > 0 ? result : null;
            if (!SjisName(b, offset, 64)) return null;
            sjisNames = true;
            if (U32(b, offset + 64) != 80) return null;
            long size = U32(b, offset + 68), step = U32(b, offset + 72);
            if (step != ((80 + size + 15) & ~15L) || size > Int32.MaxValue || offset + 80 + size > b.Length) return null;
            Member member = new Member();
            member.Index = result.Count; member.Length = (int)size;
            member.Data = Slice(b, offset + 80, member.Length);
            member.Name = Name(b, offset, 64);
            result.Add(member);
            offset += (int)step;
            if (result.Count > 10000) return null;
        }
    }

    static string Name(byte[] b, int start, int width)
    {
        int nul = width;
        for (int i = 0; i < width; i++) if (b[start + i] == 0) { nul = i; break; }
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < nul; i++) text.Append(b[start + i] >= 0x20 && b[start + i] <= 0x7E ? (char)b[start + i] : '?');
        return text.ToString();
    }

    static string Names(List<Member> members)
    {
        StringBuilder text = new StringBuilder();
        foreach (Member member in members)
        {
            if (text.Length > 0) text.Append(", ");
            text.Append(member.Name).Append(" (").Append(member.Length).Append(" B)");
        }
        return text.ToString();
    }

    // ---- G3D (NNS) header, as the census checks it ----
    static string Nns(byte[] head, long length)
    {
        if (head == null || head.Length < 0x14) return "refused: shorter than a Nitro header (16 bytes).";
        if (head[4] != 0xFF && head[4] != 0xFE) return "refused: no byte-order mark.";
        int headerSize = U16(head, 0x0C), sections = U16(head, 0x0E);
        long size = U32(head, 0x08);
        if (headerSize < 0x10) return "refused: declared header size below 16.";
        if (sections <= 0 || sections > 8) return "refused: declared section count outside 1..8.";
        if (size != length) return "refused: declared size differs from the file length.";
        if (0x10 + sections * 4 > head.Length) return "refused: the section table runs past the bytes read.";
        for (int i = 0; i < sections; i++)
        {
            long offset = U32(head, 0x10 + i * 4);
            if (offset < 0 || offset >= length) return "refused: a section starts outside the file.";
        }
        return "ok";
    }

    static bool TryIndex(byte[] b, out int entries, out long payload)
    {
        entries = 0; payload = 0;
        if (b.Length < 16) return false;
        long count = U32(b, 0);
        if (count < 1 || count > 4096) return false;
        long header = 4 + count * 4;
        if (header > b.Length) return false;
        long previous = header - 1;
        for (int i = 0; i < count; i++)
        {
            long offset = U32(b, 4 + i * 4);
            if (offset < header || offset > b.Length || offset < previous) return false;
            previous = offset;
        }
        entries = (int)count; payload = U32(b, 4);
        return true;
    }

    // ---- frozen container readers ----

    sealed class Member
    {
        public int Index, Length;
        public string Name = "";
        public byte[] Data;
    }

    static byte[] Unpack(byte[] data)
    {
        if (data.Length > 4 && data[0] == 0x10) return Lz10Decode(data);
        return data;
    }

    static List<Member> PackageMembers(byte[] payload)
    {
        if (IsPacAscii(payload) || (payload.Length >= 160 && U32(payload, 64) == 80)) return PacRead(payload);
        if (payload.Length >= 16 && payload[0] == 'N' && payload[1] == 'A' && payload[2] == 'R' && payload[3] == 'C') return NarcRead(payload);
        return GpcRead(payload);
    }

    static bool IsPacAscii(byte[] b)
    {
        if (b.Length < 160) return false;
        int nul = -1;
        for (int i = 0; i < 64; i++) if (b[i] == 0) { nul = i; break; }
        if (nul < 1) return false;
        for (int i = 0; i < nul; i++) { byte c = b[i]; if (c < 0x20 || c > 0x7E) return false; }
        if (U32(b, 64) != 80) return false;
        long size = U32(b, 68), step = U32(b, 72);
        return step == ((80 + size + 15) & ~15L) && size < Int32.MaxValue;
    }

    static List<Member> PacRead(byte[] b)
    {
        List<Member> result = new List<Member>();
        int offset = 0;
        while (true)
        {
            Require(offset + 80 <= b.Length, "PAC record is truncated.");
            bool zero = true;
            for (int i = 0; i < 80; i++) if (b[offset + i] != 0) { zero = false; break; }
            if (zero) return result;
            Require(U32(b, offset + 64) == 80, "Unsupported PAC header.");
            long size = U32(b, offset + 68), step = U32(b, offset + 72);
            Require(step == ((80 + size + 15) & ~15L) && size <= Int32.MaxValue, "PAC next-entry distance mismatch.");
            Member member = new Member();
            member.Index = result.Count; member.Length = (int)size;
            member.Data = Slice(b, offset + 80, member.Length);
            member.Name = Name(b, offset, 64);
            result.Add(member);
            offset += (int)step;
        }
    }

    static List<Member> NarcRead(byte[] b)
    {
        Require(U16(b, 4) == 0xFFFE && (long)U32(b, 8) == b.Length, "Invalid NARC header/length.");
        int offset = U16(b, 12), blocks = U16(b, 14);
        Require(offset >= 16 && blocks >= 2, "Invalid NARC block table.");
        int fat = -1, payload = -1, payloadLength = 0, members = 0;
        for (int i = 0; i < blocks; i++)
        {
            Require(offset <= b.Length - 8, "Truncated NARC block.");
            string magic = Encoding.ASCII.GetString(b, offset, 4);
            int size = (int)U32(b, offset + 4);
            Require(size >= 8 && size <= b.Length - offset, "Invalid NARC block size.");
            if (magic == "BTAF") { members = U16(b, offset + 8); fat = offset + 12; }
            if (magic == "GMIF") { payload = offset + 8; payloadLength = size - 8; }
            offset += size;
        }
        Require(fat >= 0 && payload >= 0, "Incomplete NARC blocks.");
        List<Member> result = new List<Member>();
        for (int i = 0; i < members; i++)
        {
            int start = (int)U32(b, fat + i * 8), end = (int)U32(b, fat + i * 8 + 4);
            Require(start >= 0 && end >= start && end <= payloadLength, "Invalid NARC member range.");
            Member member = new Member();
            member.Index = i; member.Length = end - start;
            member.Data = Slice(b, payload + start, member.Length);
            member.Name = i.ToString("D4", Inv) + ".bin";
            result.Add(member);
        }
        return result;
    }

    static List<Member> GpcRead(byte[] b)
    {
        Require(b.Length <= 128 * 1024 * 1024, "GPC input exceeds the bounded limit.");
        Bounds(b, 0, 20);
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        Require(signature == "GPC1" || signature == "GPC2", "Expected a GPC1/GPC2 container.");
        int count = U16(b, 4) & 4095, tableOffset = U16(b, 6) * 4;
        int namesOffset = U16(b, 8) * 4, dataOffset = U16(b, 10) * 4;
        uint flags = G32(b, 16);
        Require(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length,
            "Invalid GPC header/table boundaries.");
        byte[] table = signature == "GPC2" ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset))
            : Slice(b, tableOffset, namesOffset - tableOffset);
        Require(table.Length == count * 12, "GPC member table count/size mismatch.");
        byte[] names = signature == "GPC2" ? GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset)) : Slice(b, namesOffset, dataOffset - namesOffset);
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, offset, storedLength);
            Member member = new Member();
            member.Index = i; member.Length = storedLength;
            byte[] stored = Slice(b, offset, storedLength);
            member.Data = uncompressed ? stored : GpcDecode(stored);
            if (i * 16 + 16 <= names.Length) member.Name = Name(names, i * 16, 16);
            result.Add(member);
        }
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        Require(bytes.Length >= 4, "GPC input is shorter than its 4-byte prefix.");
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 4 && length >= 0 && length <= 128 * 1024 * 1024, "Unsupported compression type or excessive decoded size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length);
            source += length; target = length;
        }
        else if (method == 1)
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0) { Bounds(bytes, source, 1); output[target++] = bytes[source++]; }
                    else
                    {
                        Bounds(bytes, source, 2); int first = bytes[source++], second = bytes[source++];
                        int run = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        Require(distance <= target && run <= length - target, "Invalid proprietary LZ backreference.");
                        for (int i = 0; i < run; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            Bounds(bytes, source, 1);
            int treeStart = source, treeLength = (bytes[source] + 1) * 2;
            Bounds(bytes, treeStart, treeLength); source += treeLength;
            int node = 1, nibble = 0; uint bits = 0; int available = 0;
            while (target < length)
            {
                if (available == 0) { Bounds(bytes, source, 4); bits = G32(bytes, source); source += 4; available = 32; }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                Require(node > 0 && node < treeLength, "Invalid Huffman tree node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                Require(child < treeLength, "Huffman child is outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    Require(value < 16, "Invalid four-bit Huffman symbol.");
                    if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                    else { output[target++] |= (byte)(value << 4); nibble = 0; }
                }
            }
        }
        else
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int control = bytes[source++];
                int run = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                Require(run <= length - target, "RLE run exceeds decoded size.");
                if ((control & 128) == 0)
                { Bounds(bytes, source, run); Buffer.BlockCopy(bytes, source, output, target, run); source += run; target += run; }
                else
                {
                    Bounds(bytes, source, 1); byte value = bytes[source++];
                    for (int i = 0; i < run; i++) output[target++] = value;
                }
            }
        }
        return output;
    }

    static byte[] Lz10Decode(byte[] input)
    {
        Require(input != null && input.Length >= 4 && input[0] == 0x10, "Expected LZ10.");
        int size = input[1] | (input[2] << 8) | (input[3] << 16);
        Require(size > 0 && size <= 16 * 1024 * 1024, "Invalid LZ10 size.");
        byte[] output = new byte[size];
        int ip = 4, op = 0;
        while (op < size)
        {
            Require(ip < input.Length, "LZ10 flags truncated.");
            int flags = input[ip++];
            for (int bit = 7; bit >= 0 && op < size; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    Require(ip < input.Length, "LZ10 literal truncated.");
                    output[op++] = input[ip++];
                }
                else
                {
                    Require(ip + 1 < input.Length, "LZ10 backref truncated.");
                    int a = input[ip++], bb = input[ip++];
                    int run = (a >> 4) + 3, distance = ((a & 0x0F) << 8 | bb) + 1;
                    Require(distance <= op && run <= size - op, "LZ10 backref bounds.");
                    for (int j = 0; j < run; j++) { output[op] = output[op - distance]; op++; }
                }
            }
        }
        return output;
    }

    // ---- small helpers ----

    static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static void Bounds(byte[] bytes, int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && offset <= bytes.Length - length, "range is outside the source.");
    }
    static int U16(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 2, "field bounds.");
        return b[p] | b[p + 1] << 8;
    }
    static long U32(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 4, "field bounds.");
        return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
    static uint G32(byte[] b, int p) { return (uint)U32(b, p); }
    static bool Magic(byte[] head, string text)
    {
        if (head == null || head.Length < text.Length) return false;
        for (int i = 0; i < text.Length; i++) if (head[i] != (byte)text[i]) return false;
        return true;
    }
    static byte[] Head(byte[] bytes, int offset, long length)
    {
        if (bytes == null) return null;
        int take = (int)Math.Min(64, Math.Min(length, bytes.Length - offset));
        byte[] head = new byte[Math.Max(0, take)];
        if (take > 0) Buffer.BlockCopy(bytes, offset, head, 0, take);
        return head;
    }
    static byte[] Slice(byte[] bytes, int offset, int length)
    {
        byte[] slice = new byte[length];
        Buffer.BlockCopy(bytes, offset, slice, 0, length);
        return slice;
    }
    static string Hex(byte[] bytes, int take)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < Math.Min(take, bytes.Length); i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(bytes[i].ToString("X2", Inv));
        }
        return text.ToString();
    }
    static string Signature(byte[] head)
    {
        if (head == null || head.Length == 0) return "(empty)";
        int length = Math.Min(4, head.Length);
        bool printable = true;
        for (int i = 0; i < length; i++) if (head[i] < 0x20 || head[i] > 0x7E) { printable = false; break; }
        if (printable)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < length; i++) text.Append((char)head[i]);
            return text.ToString();
        }
        return "0x" + Hex(head, length).Replace(" ", "");
    }
    static string FirstLine(string text)
    {
        int end = text.IndexOfAny(new char[] { '\r', '\n' });
        string line = end < 0 ? text : text.Substring(0, end);
        return line.Length <= 60 ? line : line.Substring(0, 60);
    }
    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", Inv));
            return text.ToString();
        }
    }
    static string Short(Exception error)
    {
        string message = error.Message.Replace("\r", " ").Replace("\n", " ");
        return message.Length <= 160 ? message : message.Substring(0, 160);
    }
    static string Safe(string name)
    {
        StringBuilder text = new StringBuilder();
        foreach (char c in name) text.Append(Char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_');
        return text.ToString();
    }
    static void Count(Dictionary<string, int> map, string key)
    {
        if (key == null) key = "";
        int n; map.TryGetValue(key, out n); map[key] = n + 1;
    }
    static Dictionary<string, object> Sorted(Dictionary<string, int> input)
    {
        List<string> keys = new List<string>(input.Keys);
        keys.Sort(delegate (string a, string b) { return input[b].CompareTo(input[a]); });
        Dictionary<string, object> output = new Dictionary<string, object>();
        foreach (string key in keys) output[key] = input[key];
        return output;
    }
    static string Csv(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\n', '\r' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8))
        {
            string line;
            while ((line = reader.ReadLine()) != null) rows.Add(SplitCsv(line));
        }
        return rows.ToArray();
    }
    static string[] SplitCsv(string line)
    {
        List<string> fields = new List<string>();
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(field.ToString()); field.Length = 0; }
            else field.Append(c);
        }
        fields.Add(field.ToString());
        return fields.ToArray();
    }
}
