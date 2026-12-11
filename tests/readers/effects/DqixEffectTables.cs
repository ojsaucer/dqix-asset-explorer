// Evidence pass for the effect-table family (.beff members in effect .chr files). It adds no
// decoder of its own: it reproduces every occurrence from the retail ROM, checks the census
// SHA-256, then tests framing hypotheses on the bytes and reports what holds. Any layout claim
// here is a measurement, not a guess, and an unnamed field stays unnamed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class EffectRow
{
    public string Path = "", Signature = "", Note = "";
    public int Bytes, Fit, HeaderSize, RecordSize, DeclaredCount, ComputedCount, ShaMatch;
    public string Words = "", Refusal = "", FitName = "";
    public int Ones, OnesFloat, PrefixSame;
}

public sealed class Member
{
    public int Index, Length;
    public string Name = "";
    public byte[] Data;
}

public static class DqixEffectTables
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixEffectTables <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);
        string rawDir = Path.Combine(outDir, "raw");
        Directory.CreateDirectory(rawDir);
        byte[] rom = File.ReadAllBytes(romPath);
        string[][] all = ReadCsv(censusPath);
        int header = -1;
        for (int i = 0; i < all.Length; i++) if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        Dictionary<string, int> byPath = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = header + 1; i < all.Length; i++)
        {
            if (all[i].Length <= col["path"]) continue;
            byPath[all[i][col["path"]]] = i;
        }

        List<EffectRow> rows = new List<EffectRow>();
        Dictionary<string, int> fits = new Dictionary<string, int>(StringComparer.Ordinal);
        int matched = 0, resolved = 0;
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length <= col["family"] || f[col["family"]] != "effect-table") continue;
            EffectRow row = new EffectRow();
            row.Path = f[col["path"]];
            row.Signature = f[col["signature"]];
            byte[] bytes = Resolve(row.Path, rom, all, header, col, byPath);
            if (bytes == null) { row.Refusal = "unresolved: occurrence bytes not reproduced"; rows.Add(row); continue; }
            resolved++;
            row.Bytes = bytes.Length;
            row.ShaMatch = String.Equals(Sha(bytes), f[col["sha256"]], StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            if (row.ShaMatch == 1) matched++;
            row.Words = Words(bytes, 12);
            File.WriteAllBytes(Path.Combine(rawDir, row.Path.Replace('!', '_').Replace('/', '_') + ".bin"), bytes);
            Probe(row, bytes);
            for (int at = 32; at + 8 <= bytes.Length; at += 4)
            {
                if (U32b(bytes, at) != 1) continue;
                row.Ones++;
                float value = BitConverter.ToSingle(bytes, at + 4);
                if (!Single.IsNaN(value) && !Single.IsInfinity(value) && Math.Abs(value) < 100000f) row.OnesFloat++;
            }
            if (bytes.Length >= 32) row.PrefixSame = 1;
            if (row.Fit == 1) Count(fits, row.FitName);
            rows.Add(row);
        }

        string csv = Path.Combine(outDir, "effect-tables.csv");
        using (StreamWriter writer = new StreamWriter(csv, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("path,bytes,sha_match,fit,fit_name,header_size,record_size,declared_count,computed_count,first_words,ones,ones_with_float,prefix32_present,refusal");
            foreach (EffectRow row in rows)
                writer.WriteLine(String.Join(",", Q(row.Path), row.Bytes, row.ShaMatch, row.Fit, Q(row.FitName),
                    row.HeaderSize, row.RecordSize, row.DeclaredCount, row.ComputedCount, Q(row.Words), row.Ones, row.OnesFloat, row.PrefixSame, Q(row.Refusal)));
        }
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["Rows"] = rows.Count;
        summary["Resolved"] = resolved;
        summary["ShaMatched"] = matched;
        summary["LayoutFits"] = fits;
        File.WriteAllText(Path.Combine(outDir, "effect-tables-summary.json"),
            new JavaScriptSerializer().Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine("rows " + rows.Count + " resolved " + resolved + " sha " + matched);
        foreach (KeyValuePair<string, int> pair in fits) Console.WriteLine("  fit " + pair.Key + " x" + pair.Value);
        return 0;
    }

    // Test framing hypotheses: a count word immediately before a fixed-size record area.
    static void Probe(EffectRow row, byte[] b)
    {
        for (int h = 4; h <= 64; h += 4)
        {
            for (int r = 4; r <= 40; r += 4)
            {
                if (h + r > b.Length) continue;
                if ((b.Length - h) % r != 0) continue;
                int computed = (b.Length - h) / r;
                if (computed <= 0) continue;
                int declared = U32b(b, h - 4);
                if (declared != computed) continue;
                row.Fit = 1; row.HeaderSize = h; row.RecordSize = r;
                row.DeclaredCount = declared; row.ComputedCount = computed;
                row.FitName = "count at +0x" + (h - 4).ToString("X2", Inv) + ", " + r + "-byte records";
                return;
            }
        }
    }

    static byte[] Resolve(string path, byte[] rom, string[][] all, int header, Dictionary<string, int> col, Dictionary<string, int> byPath)
    {
        string[] chain = path.Split('!');
        int line;
        if (!byPath.TryGetValue(chain[0], out line)) return null;
        byte[] payload = Slice(rom, (int)Int64.Parse(all[line][col["offset"]], Inv), (int)Int64.Parse(all[line][col["size"]], Inv));
        for (int i = 1; i < chain.Length; i++)
        {
            string sub = String.Join("!", chain, 0, i + 1);
            int rowLine;
            if (!byPath.TryGetValue(sub, out rowLine)) return null;
            string[] rf = all[rowLine];
            payload = Unpack(payload);
            List<Member> members = PackageMembers(payload);
            int index = rf[col["member_index"]].Length == 0 ? -1 : Int32.Parse(rf[col["member_index"]], Inv);
            long want = Int64.Parse(rf[col["size"]], Inv);
            string wantSig = rf[col["signature"]];
            Member hit = null;
            if (index >= 0 && index < members.Count && members[index].Length == want) hit = members[index];
            if (hit == null)
            {
                foreach (Member m in members) if (m.Length == want && Signature(Head(m.Data, 0, m.Data.Length)) == wantSig) { hit = m; break; }
                if (hit == null) foreach (Member m in members) if (m.Length == want) { hit = m; break; }
                if (hit == null && index >= 0 && index < members.Count) hit = members[index];
            }
            if (hit == null) return null;
            payload = hit.Data;
        }
        return payload;
    }

    static List<Member> PackageMembers(byte[] payload)
    {
        if (payload.Length >= 16 && payload[0] == 'N' && payload[1] == 'A' && payload[2] == 'R' && payload[3] == 'C') return NarcRead(payload);
        if (IsPacAscii(payload) || (payload.Length >= 160 && U32b(payload, 64) == 80)) return PacRead(payload);
        return GpcRead(payload);
    }

    static bool IsPacAscii(byte[] b)
    {
        if (b.Length < 160) return false;
        int nul = -1;
        for (int i = 0; i < 64; i++) if (b[i] == 0) { nul = i; break; }
        if (nul < 1) return false;
        for (int i = 0; i < nul; i++) { byte c = b[i]; if (c < 0x20 || c > 0x7E) return false; }
        if (U32b(b, 64) != 80) return false;
        long size = U32b(b, 68), step = U32b(b, 72);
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
            Require(U32b(b, offset + 64) == 80, "Unsupported PAC header.");
            long size = U32b(b, offset + 68), step = U32b(b, offset + 72);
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
        Require(U16(b, 4) == 0xFFFE && (long)U32b(b, 8) == b.Length, "Invalid NARC header/length.");
        int offset = U16(b, 12), blocks = U16(b, 14);
        Require(offset >= 16 && blocks >= 2, "Invalid NARC block table.");
        int fat = -1, payload = -1, payloadLength = 0, members = 0;
        for (int i = 0; i < blocks; i++)
        {
            Require(offset <= b.Length - 8, "Truncated NARC block.");
            string magic = Encoding.ASCII.GetString(b, offset, 4);
            int size = (int)U32b(b, offset + 4);
            Require(size >= 8 && size <= b.Length - offset, "Invalid NARC block size.");
            if (magic == "BTAF") { members = U16(b, offset + 8); fat = offset + 12; }
            if (magic == "GMIF") { payload = offset + 8; payloadLength = size - 8; }
            offset += size;
        }
        Require(fat >= 0 && payload >= 0, "Incomplete NARC blocks.");
        List<Member> result = new List<Member>();
        for (int i = 0; i < members; i++)
        {
            int start = (int)U32b(b, fat + i * 8), end = (int)U32b(b, fat + i * 8 + 4);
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

    static byte[] Unpack(byte[] data)
    {
        if (data.Length > 4 && data[0] == 0x10) return Lz10Decode(data);
        return data;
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

    static string Words(byte[] b, int count)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < count && i * 4 + 4 <= b.Length; i++)
        {
            if (text.Length > 0) text.Append(' ');
            text.Append(U32b(b, i * 4).ToString("X8", Inv));
        }
        return text.ToString();
    }

    static string Signature(byte[] head)
    {
        if (head == null) return "";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 4 && i < head.Length; i++) text.Append(head[i] >= 0x20 && head[i] <= 0x7E ? (char)head[i] : '.');
        return text.ToString();
    }

    static string Sha(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder();
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static byte[] Head(byte[] b, int start, int length)
    {
        if (b == null) return null;
        int take = Math.Min(length, b.Length - start);
        if (take <= 0) return new byte[0];
        byte[] copy = new byte[take];
        Buffer.BlockCopy(b, start, copy, 0, take);
        return copy;
    }

    static byte[] Slice(byte[] b, int start, int length)
    {
        if (start < 0 || length < 0 || start > b.Length - length) throw new InvalidDataException("slice outside the file");
        byte[] copy = new byte[length];
        Buffer.BlockCopy(b, start, copy, 0, length);
        return copy;
    }

    static string Name(byte[] b, int start, int width)
    {
        int nul = width;
        for (int i = 0; i < width; i++) if (b[start + i] == 0) { nul = i; break; }
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < nul; i++) text.Append(b[start + i] >= 0x20 && b[start + i] <= 0x7E ? (char)b[start + i] : '?');
        return text.ToString();
    }

    static int U16(byte[] b, int at) { Bounds(b, at, 2); return b[at] | (b[at + 1] << 8); }
    static int U32b(byte[] b, int at) { Bounds(b, at, 4); return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24); }
    static uint G32(byte[] b, int at) { Bounds(b, at, 4); return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }
    static void Bounds(byte[] b, int at, int size) { if (b == null || at < 0 || size < 0 || at > b.Length - size) throw new InvalidDataException("read outside the file"); }
    static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static void Count(Dictionary<string, int> map, string key)
    {
        int seen;
        map.TryGetValue(key, out seen);
        map[key] = seen + 1;
    }
    static string Q(string value) { return "\"" + (value ?? "").Replace("\"", "\"\"") + "\""; }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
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
            rows.Add(fields.ToArray());
        }
        return rows.ToArray();
    }
}
