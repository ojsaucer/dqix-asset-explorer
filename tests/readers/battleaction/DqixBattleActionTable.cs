// Read-only battle-action (.bact) reader. It resolves every census occurrence's bytes from the ROM,
// checks the SHA-256 against the census row, then reads the file as the tagged data table the DQIX
// wiki describes (Battle-Action-Scripts.md): u32 instruction count, u32 string offset, u32 string
// size, u32 string count, then records of u16 tag, u8 value count, u8 type bits, count x u32.
// The container readers (NARC, GPC1/GPC2, PAC, LZ10) are frozen copies of the ones the per-file
// pass proved on this ROM. Nothing is written outside the output folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixBactRow
{
    public string Path, Container, Member, Sha, ShaOk, Result;
    public long Size;
    public int Sections, Records, Values;
    public string Tags = "", Order = "";
}

public static class DqixBattleActionTable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixBattleActionTable <rom> <census.csv> <outDir> [dumpScript]");
            return 2;
        }
        string romPath = args[0], census = args[1], outDir = args[2];
        string capture = args.Length > 3 ? args[3] : "";
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        Directory.CreateDirectory(outDir);
        byte[] rom = File.ReadAllBytes(romPath);

        string[][] all = ReadCsv(census);
        int header = -1;
        for (int i = 0; i < all.Length; i++) if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        Dictionary<string, int> pathIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        List<int> wanted = new List<int>();
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] == "rom") pathIndex[f[col["path"]]] = i;
            if (f[col["family"]] == "battle-action") wanted.Add(i);
        }
        Console.WriteLine("battle-action occurrences: " + wanted.Count);

        List<DqixBactRow> rows = new List<DqixBactRow>();
        Dictionary<int, int> tagCounts = new Dictionary<int, int>();
        StringBuilder recordCsv = new StringBuilder();
        recordCsv.Append("path,member,record_index,section,offset,tag,value_count,type_bits,value_0,value_1,value_2,value_3,value_4,value_5,value_6,value_7\n");
        int resolved = 0, shaOk = 0, parsed = 0, recordsTotal = 0, sectionsTotal = 0, shown = 0, extraTotal = 0, extraMarkedTotal = 0;

        foreach (int i in wanted)
        {
            string[] f = all[i];
            string path = f[col["path"]];
            DqixBactRow row = new DqixBactRow();
            row.Path = path; row.Container = f[col["container"]]; row.Member = f[col["member_name"]];
            row.Sha = f[col["sha256"]]; row.Size = Int64.Parse(f[col["size"]], Inv);
            rows.Add(row);
            byte[] bytes;
            try { bytes = Resolve(path, f[col["member_index"]], rom, all, header, col, pathIndex); }
            catch (Exception error) { row.Result = "unresolved: " + Short(error); continue; }
            if (bytes == null) { row.Result = "unresolved: no member found"; continue; }
            resolved++;
            row.ShaOk = Hash(bytes) == row.Sha ? "yes" : "no";
            if (row.ShaOk == "yes") shaOk++;
            try
            {
                byte[] native = bytes.Length > 4 && bytes[0] == 0x10 ? Lz10Decode(bytes) : bytes;
                int sections, records, extraWords, extraMarked;
                List<string> tagOrder;
                row.Result = Parse(native, out sections, out records, tagCounts, recordCsv, path, row.Member, out tagOrder, out extraWords, out extraMarked);
                extraTotal += extraWords; extraMarkedTotal += extraMarked;
                row.Sections = sections; row.Records = records;
                row.Order = String.Join(" ", tagOrder.ToArray());
                row.Tags = TopTags(native);
                if (row.Result == "ok") { parsed++; recordsTotal += records; sectionsTotal += sections; }
            }
            catch (Exception error) { row.Result = "parse failed: " + Short(error); }
            if (capture.Length > 0 && path.IndexOf(capture, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Console.WriteLine("capture " + path + " " + bytes.Length + " B");
                PrintInstructions(bytes);
            }
            if (row.Result.StartsWith("refused", StringComparison.Ordinal) && shown < 3)
            {
                shown++;
                Console.WriteLine("refused " + path + ": " + row.Result);
                Console.WriteLine("  bytes " + Hex(bytes, 0, Math.Min(200, bytes.Length)));
            }
        }

        string csvPath = Path.Combine(outDir, "battle-action.csv");
        using (StreamWriter w = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
        {
            w.WriteLine("path,container,member,size,sha_ok,sections,records,result");
            foreach (DqixBactRow row in rows)
                w.WriteLine(String.Join(",", new string[] { Csv(row.Path), Csv(row.Container), Csv(row.Member),
                    row.Size.ToString(Inv), row.ShaOk, row.Sections.ToString(Inv), row.Records.ToString(Inv), Csv(row.Result) }));
        }
        File.WriteAllText(Path.Combine(outDir, "battle-action-records.csv"), recordCsv.ToString(), new UTF8Encoding(false));

        List<string> keys = new List<string>();
        foreach (KeyValuePair<int, int> pair in tagCounts) keys.Add(pair.Key.ToString(Inv) + "=" + pair.Value.ToString(Inv));
        keys.Sort(delegate (string a, string b) { return Int32.Parse(b.Substring(b.IndexOf('=') + 1), Inv).CompareTo(Int32.Parse(a.Substring(a.IndexOf('=') + 1), Inv)); });

        Dictionary<string, object> summary = new Dictionary<string, object>();
        Dictionary<string, int> resultCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (DqixBactRow row in rows) { int n; resultCounts.TryGetValue(row.Result, out n); resultCounts[row.Result] = n + 1; }
        summary["Occurrences"] = wanted.Count;
        summary["Resolved"] = resolved;
        summary["ShaMatched"] = shaOk;
        summary["Parsed"] = parsed;
        summary["Sections"] = sectionsTotal;
        summary["Records"] = recordsTotal;
        int monsters = 0;
        foreach (DqixBactRow row in rows) if (row.Path.IndexOf("enemy.gp2", StringComparison.OrdinalIgnoreCase) >= 0) monsters++;
        summary["MonsterScripts"] = monsters;
        summary["ExtraWords"] = extraTotal;
        summary["ExtraWordsMarked0xFFFFFF"] = extraMarkedTotal;
        summary["Results"] = resultCounts;
        summary["TagCounts"] = keys.ToArray();
        summary["Method"] = "Each .bact is read as the tagged data table of DQIX wiki Battle-Action-Scripts.md: u32 instruction count, u32 string offset, u32 string size, u32 string count, then records of u16 tag, u8 count, u8 type bits and count x u32. Container readers are frozen copies of the per-file pass.";
        File.WriteAllText(Path.Combine(outDir, "battle-action-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("resolved " + resolved + " sha " + shaOk + " parsed " + parsed);
        Console.WriteLine("sections " + sectionsTotal + " records " + recordsTotal);
        foreach (KeyValuePair<string, int> pair in resultCounts) Console.WriteLine("  [" + pair.Value + "] " + pair.Key);
        Console.WriteLine(Path.Combine(outDir, "battle-action-summary.json"));
        return 0;
    }

    // ---- the tagged data table ----
    static string Parse(byte[] b, out int sections, out int records, Dictionary<int, int> tagCounts,
        StringBuilder csv, string path, string member, out List<string> tagOrder, out int extraWords, out int extraMarked)
    {
        sections = 0; records = 0; tagOrder = new List<string>();
        extraWords = 0; extraMarked = 0;
        if (b.Length < 16) return "refused: shorter than the 16-byte table header.";
        long count = U32(b, 0), strings = U32(b, 4), stringSize = U32(b, 8), stringCount = U32(b, 12);
        if (count < 1 || count > 200000) return "refused: instruction count outside 1..200000.";
        if (strings != b.Length && (strings < 16 || strings > b.Length)) return "refused: string-table offset outside the file.";
        if (stringSize != 0 && strings + stringSize > b.Length) return "refused: string block runs past the file.";
        int at = 16, section = 0, seen = 0;
        while (seen < count)
        {
            if (at + 4 > b.Length) return "refused: record header at " + at + " is past the file.";
            int tag = U16(b, at), values = b[at + 2], types = b[at + 3];
            if (tag == 0xFFFF) return "refused: end mark at " + at + " before the declared count.";
            if (values > 32) return "refused: record at " + at + " declares " + values + " values (" + Hex(b, at - 8, 20) + ")";
            // A record of more than four values carries one extra leading word (0xFFFFFF0X), which the
            // count byte does not include; the walk reaches the string table only with it.
            if (values > 4)
            {
                extraWords++;
                if ((U32(b, at + 4) & 0xFF000000L) == 0xFF000000L) extraMarked++;
            }
            int need = 4 + values * 4 + (values > 4 ? 4 : 0);
            if (at + need > b.Length) return "refused: record at " + at + " runs past the file.";
            seen++;
            if (tag == 1 || tag == 16) { sections++; section++; if (tagOrder.Count < 6) tagOrder.Add(tag.ToString(Inv)); }
            int n;
            tagCounts.TryGetValue(tag, out n); tagCounts[tag] = n + 1;
            StringBuilder line = new StringBuilder();
            line.Append(Csv(path)).Append(',').Append(Csv(member)).Append(',').Append((records).ToString(Inv)).Append(',')
                .Append(section.ToString(Inv)).Append(',').Append(at.ToString(Inv)).Append(',').Append(tag.ToString(Inv)).Append(',')
                .Append(values.ToString(Inv)).Append(',').Append(types.ToString(Inv));
            int valuesAt = at + 4 + (values > 4 ? 4 : 0);
            for (int v = 0; v < 8; v++)
            {
                line.Append(',');
                if (v < values) line.Append(U32(b, valuesAt + v * 4).ToString(Inv));
            }
            csv.Append(line.ToString()).Append('\n');
            records++;
            at += need;
            if ((at & 3) != 0) at += 4 - (at & 3);
        }
        // The record stream closes on 0xFFFFFFFF filler before the string table.
        while (at + 4 <= b.Length && at + 4 <= strings && U32(b, at) == 0xFFFFFFFF) at += 4;
        if ((long)at > strings) return "refused: records end at " + at + ", past the string table at " + strings + ".";
        if (strings < b.Length && at != strings) return "refused: records end at " + at + " but the string table starts at " + strings + ".";
        return "ok";
    }

    static string TopTags(byte[] b)
    {
        Dictionary<int, int> local = new Dictionary<int, int>();
        int at = 16; long count = U32(b, 0), strings = U32(b, 4);
        for (int i = 0; i < count && at + 4 <= b.Length; i++)
        {
            int tag = U16(b, at), values = b[at + 2], n;
            if (values > 32) break;
            local.TryGetValue(tag, out n); local[tag] = n + 1;
            at += 4 + values * 4;
            if ((at & 3) != 0) at += 4 - (at & 3);
        }
        List<int> keys = new List<int>(local.Keys);
        keys.Sort(delegate (int a, int c) { return local[c].CompareTo(local[a]); });
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < keys.Count && i < 8; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(keys[i].ToString(Inv)).Append(':').Append(local[keys[i]].ToString(Inv));
        }
        return text.ToString();
    }

    // Instruction list with strings resolved. A value whose 2-bit type is 0 is an offset into the
    // string block; the others are numbers.
    static void PrintInstructions(byte[] b)
    {
        long count = U32(b, 0), strings = U32(b, 4);
        int at = 16;
        for (int i = 0; i < count && at + 4 <= b.Length; i++)
        {
            int tag = U16(b, at), values = b[at + 2], types = b[at + 3];
            if (values > 32) break;
            int valuesAt = at + 4 + (values > 4 ? 4 : 0);
            StringBuilder line = new StringBuilder();
            line.Append(i.ToString("D3", Inv)).Append("  ").Append(tag.ToString(Inv));
            for (int v = 0; v < values; v++)
            {
                int type = (types >> (2 * v)) & 3;
                long value = U32(b, valuesAt + v * 4);
                line.Append(' ');
                if (type == 0 && strings + value < b.Length)
                {
                    int start = (int)(strings + value), end = start;
                    while (end < b.Length && b[end] != 0) end++;
                    line.Append('"').Append(Encoding.ASCII.GetString(b, start, end - start)).Append('"');
                }
                else if (type == 2) line.Append(BitConverter.ToSingle(b, valuesAt + v * 4).ToString("0.####", Inv));
                else line.Append(value.ToString(Inv));
            }
            Console.WriteLine("  " + line.ToString());
            at += 4 + values * 4 + (values > 4 ? 4 : 0);
        }
    }

    // ---- occurrence resolution (frozen from the per-file pass) ----
    sealed class Member { public int Index; public byte[] Data; public string Name = ""; }

    static byte[] Resolve(string path, string memberIndexText, byte[] rom, string[][] all, int header, Dictionary<string, int> col,
        Dictionary<string, int> pathIndex)
    {
        string[] chain = path.Split('!');
        int at = pathIndex[chain[0]];
        byte[] payload = Slice(rom, checked((int)Int64.Parse(all[at][col["offset"]], Inv)), checked((int)Int64.Parse(all[at][col["size"]], Inv)));
        for (int i = 1; i < chain.Length; i++)
        {
            payload = Unpack(payload);
            List<Member> members = PackageMembers(payload);
            Member hit = null;
            foreach (Member candidate in members) if (String.Equals(candidate.Name, chain[i], StringComparison.Ordinal)) { hit = candidate; break; }
            int index = memberIndexText.Length == 0 ? -1 : Int32.Parse(memberIndexText, Inv);
            if (hit == null && index >= 0 && index < members.Count) hit = members[index];
            if (hit == null) return null;
            payload = hit.Data;
        }
        return payload;
    }

    static byte[] Unpack(byte[] data) { if (data.Length > 4 && data[0] == 0x10) return Lz10Decode(data); return data; }

    static List<Member> PackageMembers(byte[] payload)
    {
        if (IsNarc(payload)) return NarcRead(payload);
        if (IsPac(payload)) return PacRead(payload);
        return GpcRead(payload);
    }

    static bool IsNarc(byte[] b) { return b.Length >= 16 && b[0] == 'N' && b[1] == 'A' && b[2] == 'R' && b[3] == 'C'; }
    static bool IsPac(byte[] b)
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
            int nul = -1;
            for (int i = 0; i < 64; i++) if (b[offset + i] == 0) { nul = i; break; }
            Require(nul >= 1, "PAC name lacks a NUL.");
            Require(U32(b, offset + 64) == 80, "Unsupported PAC header.");
            long size = U32(b, offset + 68), step = U32(b, offset + 72);
            Require(step == ((80 + size + 15) & ~15L) && size <= Int32.MaxValue, "PAC step mismatch.");
            Member m = new Member();
            m.Index = result.Count;
            m.Data = Slice(b, offset + 80, (int)size);
            StringBuilder name = new StringBuilder();
            for (int i = 0; i < nul; i++) name.Append(b[offset + i] >= 0x20 && b[offset + i] <= 0x7E ? (char)b[offset + i] : '?');
            m.Name = name.ToString();
            result.Add(m);
            offset += (int)step;
            Require(result.Count < 100000, "PAC entry limit.");
        }
    }

    static List<Member> NarcRead(byte[] b)
    {
        Require(U16(b, 4) == 0xFFFE && (long)U32(b, 8) == b.Length, "Invalid NARC header.");
        int offset = U16(b, 12), blocks = U16(b, 14), fat = -1, payload = -1, payloadLength = 0, members = 0;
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
        int previousEnd = 0;
        for (int i = 0; i < members; i++)
        {
            int start = (int)U32(b, fat + i * 8), end = (int)U32(b, fat + i * 8 + 4);
            Require(start >= previousEnd && end >= start && end <= payloadLength, "Invalid NARC member range.");
            Member m = new Member();
            m.Index = i; m.Data = Slice(b, payload + start, end - start);
            m.Name = i.ToString("D4", Inv) + ".bin";
            result.Add(m); previousEnd = end;
        }
        return result;
    }

    static List<Member> GpcRead(byte[] b)
    {
        Require(b.Length <= 128 * 1024 * 1024, "GPC input exceeds the limit.");
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        Require(signature == "GPC1" || signature == "GPC2", "Expected a GPC1/GPC2 container.");
        int count = U16(b, 4) & 4095, tableOffset = U16(b, 6) * 4, namesOffset = U16(b, 8) * 4, dataOffset = U16(b, 10) * 4;
        uint flags = G32(b, 16);
        Require(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length, "Invalid GPC header.");
        Require((flags >> 29) == 0 && (long)(flags & 0x0FFFFFFF) * 4 == b.Length - dataOffset, "GPC payload-size mismatch.");
        if (signature == "GPC2") Require((G32(b, tableOffset) >> 3) == U16(b, 12) * 4, "GPC prefix mismatch.");
        byte[] table = signature == "GPC2" ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset)) : Slice(b, tableOffset, namesOffset - tableOffset);
        Require(table.Length == count * 12, "GPC member table mismatch.");
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        Dictionary<uint, int> byCrc = new Dictionary<uint, int>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, offset, storedLength);
            Member m = new Member();
            m.Index = i;
            byte[] stored = Slice(b, offset, storedLength);
            m.Data = uncompressed ? stored : GpcDecode(stored);
            m.Name = i.ToString("D4", Inv) + ".bin";
            result.Add(m);
            byCrc[G32(table, i * 12)] = i;
        }
        // The name block is ordered by payload position and each member table word 0 is the CRC of
        // its name, so a name binds to its member by CRC, not by index.
        if (signature == "GPC2" && namesOffset < dataOffset)
        {
            byte[] names = GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset));
            int at = 0;
            while (at < names.Length)
            {
                int end = at;
                while (end < names.Length && names[end] != 0) end++;
                if (end == at) break;
                byte[] name = Slice(names, at, end - at);
                int index;
                if (byCrc.TryGetValue(NameCrc(name), out index)) result[index].Name = Encoding.ASCII.GetString(name);
                at = end + 1;
            }
        }
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 4 && length <= 128 * 1024 * 1024, "Unsupported compression or size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0) { Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length); target = length; source += length; }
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
                        Require(distance <= target && run <= length - target, "Invalid LZ backreference.");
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
                if (available == 0) { bits = G32(bytes, source); source += 4; available = 32; }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                Require(node > 0 && node < treeLength, "Invalid Huffman node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                Require(child < treeLength, "Huffman child outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    Require(value < 16, "Invalid 4-bit symbol.");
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
                Require(run <= length - target, "RLE run exceeds size.");
                if ((control & 128) == 0) { Bounds(bytes, source, run); Buffer.BlockCopy(bytes, source, output, target, run); source += run; target += run; }
                else
                {
                    Bounds(bytes, source, 1); byte value = bytes[source++];
                    for (int i = 0; i < run; i++) output[target++] = value;
                }
            }
        }
        return output;
    }

    static uint NameCrc(byte[] bytes)
    {
        uint crc = UInt32.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320U);
        }
        return ~crc;
    }

    static byte[] Lz10Decode(byte[] input)
    {
        Require(input.Length >= 4 && input[0] == 0x10, "Expected LZ10.");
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
                if ((flags & (1 << bit)) == 0) { Require(ip < input.Length, "LZ10 literal truncated."); output[op++] = input[ip++]; }
                else
                {
                    Require(ip + 1 < input.Length, "LZ10 backref truncated.");
                    int a = input[ip++], bb = input[ip++];
                    int run = (a >> 4) + 3, distance = ((a & 15) << 8 | bb) + 1;
                    Require(distance <= op && run <= size - op, "LZ10 backref bounds.");
                    for (int j = 0; j < run; j++) { output[op] = output[op - distance]; op++; }
                }
            }
        }
        return output;
    }

    // ---- helpers ----
    static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static void Bounds(byte[] b, int offset, int length) { Require(offset >= 0 && length >= 0 && offset <= b.Length - length, "Range outside the source."); }
    static int U16(byte[] b, int p) { Require(p >= 0 && p <= b.Length - 2, "field bounds"); return b[p] | b[p + 1] << 8; }
    static long U32(byte[] b, int p) { Require(p >= 0 && p <= b.Length - 4, "field bounds"); return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static uint G32(byte[] b, int p) { return (uint)U32(b, p); }
    static byte[] Slice(byte[] b, int offset, int length) { byte[] s = new byte[length]; Buffer.BlockCopy(b, offset, s, 0, length); return s; }
    static string Hash(byte[] bytes) { using (SHA256 sha = SHA256.Create()) { StringBuilder t = new StringBuilder(); foreach (byte v in sha.ComputeHash(bytes)) t.Append(v.ToString("x2", Inv)); return t.ToString(); } }
    static string Hex(byte[] b, int at, int take)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < take; i++)
        {
            int p = at + i;
            if (i > 0) text.Append(' ');
            text.Append(p >= 0 && p < b.Length ? b[p].ToString("X2", Inv) : "--");
        }
        return text.ToString();
    }

    static string Short(Exception e) { string m = e.Message.Replace("\r", " ").Replace("\n", " "); return m.Length <= 160 ? m : m.Substring(0, 160); }
    static string Csv(string v)
    {
        if (String.IsNullOrEmpty(v)) return "";
        if (v.IndexOfAny(new char[] { ',', '"', '\n', '\r' }) < 0) return v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }
    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        using (StreamReader r = new StreamReader(path, Encoding.UTF8)) { string line; while ((line = r.ReadLine()) != null) rows.Add(SplitCsv(line)); }
        return rows.ToArray();
    }
    static string[] SplitCsv(string line)
    {
        List<string> fields = new List<string>(); StringBuilder f = new StringBuilder(); bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { f.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else f.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(f.ToString()); f.Length = 0; }
            else f.Append(c);
        }
        fields.Add(f.ToString());
        return fields.ToArray();
    }
}
