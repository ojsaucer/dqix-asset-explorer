// Read-only reader for the SB2 script bank (".stb"), the 736 occurrences the census labels
// event-script. Container layout follows ojsaucer/DQIX-3DS tools/dqixsb2.py (fixed 0x40 header,
// id/offset table, payloads from data_offset); instruction encoding follows DQIX/dqix-decomp
// src/Resource/Script.cpp at 6bc290369117830e839bd363ca1536858c89d98b and DQIX/dqix-script-disasm
// src/Script.cpp (MIT): u16 opcode, u8 argument count, 2-bit argument types padded to 4 bytes,
// then one u32 per argument (0 a string offset, 1 an int, 2 a float, 3 invalid).
//
// The USA bytes prove the instruction stream runs from data_offset to entry_offset: the walk lands
// exactly on entry_offset in every file that has the shape, so entry_offset is the end of code and
// the start of the entry data the table points into. The entry data itself has no proved layout and
// is reported raw.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixSb2Row
{
    public string Path = "", Status = "", Reason = "";
    public int Size, TableCount, EntryOffset, DataOffset, ReservedNonZero;
    public int Instructions, Opcodes, Args, StringRefs, NullRefs, EntryBytes;
    public int TypeBad, Unresolved;
    public string Shape = "";
}

public static class DqixEventScript
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int N16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "u16 out of range."); return b[p] | b[p + 1] << 8; }
    static uint G32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 out of range.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
    static byte[] Slice(byte[] b, int offset, int length)
    {
        Need(offset >= 0 && length >= 0 && offset <= b.Length - length, "range outside the file.");
        byte[] r = new byte[length]; Buffer.BlockCopy(b, offset, r, 0, length); return r;
    }

    // Level-5 block: u32 (decoded size << 3 | method); methods 0 raw, 1 LZ10, 2/3 Huffman, 4 RLE.
    static byte[] Decode(byte[] bytes)
    {
        Need(bytes.Length >= 4, "compressed stream shorter than its prefix.");
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Need(method <= 4 && length <= 64 * 1024 * 1024, "unsupported compression or excessive size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0) { Need(source <= bytes.Length - length, "raw block past its stream."); Buffer.BlockCopy(bytes, source, output, 0, length); source += length; target = length; }
        else if (method == 1)
        {
            while (target < length)
            {
                Need(source < bytes.Length, "LZ10 stream ended inside a flag byte.");
                int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0) { Need(source < bytes.Length, "LZ10 literal past the stream."); output[target++] = bytes[source++]; }
                    else
                    {
                        Need(source + 1 < bytes.Length, "LZ10 match past the stream.");
                        int first = bytes[source++], second = bytes[source++];
                        int count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        Need(distance <= target && count <= length - target, "invalid LZ10 backreference.");
                        for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            Need(source < bytes.Length, "Huffman stream ended before its tree.");
            int treeStart = source, treeLength = (bytes[source] + 1) * 2;
            Need(source + treeLength <= bytes.Length, "Huffman tree past the stream."); source += treeLength;
            int node = 1, nibble = 0; uint bits = 0; int available = 0;
            while (target < length)
            {
                if (available == 0) { bits = G32(bytes, source); source += 4; available = 32; }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                Need(node > 0 && node < treeLength, "invalid Huffman node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                Need(child < treeLength, "Huffman child outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    Need(value < 16, "invalid four-bit Huffman symbol.");
                    if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                    else { output[target++] |= (byte)(value << 4); nibble = 0; }
                }
            }
        }
        else
        {
            while (target < length)
            {
                Need(source < bytes.Length, "RLE stream ended inside a control byte.");
                int control = bytes[source++];
                int count = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                Need(count <= length - target, "RLE run exceeds the decoded size.");
                if ((control & 128) == 0) { Need(source + count <= bytes.Length, "RLE literal past the stream."); Buffer.BlockCopy(bytes, source, output, target, count); source += count; target += count; }
                else { Need(source < bytes.Length, "RLE value past the stream."); byte value = bytes[source++]; for (int i = 0; i < count; i++) output[target++] = value; }
            }
        }
        Need(bytes.Length - source <= 3, "unexplained trailing compressed bytes.");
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

    public sealed class GpcMember { public string Name = ""; public byte[] Data; }

    // GPC2 container: header 0x14, compressed member table and name block, then payload blocks.
    public static List<GpcMember> ReadGpc(byte[] b)
    {
        Need(b.Length >= 20 && Encoding.ASCII.GetString(b, 0, 4) == "GPC2", "expected a GPC2 container.");
        int count = N16(b, 4) & 4095, tableOffset = N16(b, 6) * 4;
        int namesOffset = N16(b, 8) * 4, dataOffset = N16(b, 10) * 4;
        uint flags = G32(b, 16);
        Need(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length, "invalid GPC header.");
        Need((long)(flags & 0x0FFFFFFF) * 4 == b.Length - dataOffset, "GPC payload size mismatch.");
        byte[] table = Decode(Slice(b, tableOffset, namesOffset - tableOffset));
        byte[] names = Decode(Slice(b, namesOffset, dataOffset - namesOffset));
        Need(table.Length == count * 12, "GPC member table size mismatch.");
        List<GpcMember> members = new List<GpcMember>();
        Dictionary<uint, int> byCrc = new Dictionary<uint, int>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            GpcMember member = new GpcMember();
            member.Data = Decode(Slice(b, offset, storedLength));
            members.Add(member);
            byCrc[G32(table, i * 12)] = i;
        }
        int nameAt = 0;
        while (nameAt < names.Length)
        {
            int end = nameAt;
            while (end < names.Length && names[end] != 0) end++;
            if (end == nameAt) break;
            byte[] nameBytes = Slice(b, names[nameAt] == 0 ? nameAt : nameAt, end - nameAt);
            int index;
            if (byCrc.TryGetValue(NameCrc(nameBytes), out index)) members[index].Name = Encoding.ASCII.GetString(nameBytes);
            nameAt = end + 1;
        }
        return members;
    }

    // Walks the instruction stream from data_offset to entry_offset, exactly.
    static void WalkCode(byte[] b, int start, int end, DqixSb2Row row, Dictionary<int, int> opcodes)
    {
        int pos = start;
        while (pos < end)
        {
            if (pos + 4 > end) throw new InvalidDataException("instruction header crosses entry_offset at 0x" + pos.ToString("x", Inv));
            int opcode = N16(b, pos);
            int numArgs = b[pos + 2];
            if (numArgs > 32) throw new InvalidDataException("opcode 0x" + opcode.ToString("x4", Inv) + " claims " + numArgs + " arguments at 0x" + pos.ToString("x", Inv));
            int head = 3 + (numArgs + 3) / 4;
            head += (4 - (head % 4)) % 4;
            if (pos + head + 4 * numArgs > end) throw new InvalidDataException("arguments cross entry_offset at 0x" + pos.ToString("x", Inv));
            int count;
            opcodes.TryGetValue(opcode, out count);
            opcodes[opcode] = count + 1;
            row.Instructions++;
            for (int i = 0; i < numArgs; i++)
            {
                int type = (b[pos + 3 + (i / 4)] >> (2 * (i % 4))) & 3;
                row.Args++;
                if (type == 3) { row.TypeBad++; continue; }
                if (type != 0) continue;
                int offset = unchecked((int)G32(b, pos + head + 4 * i));
                if (offset == -1) { row.NullRefs++; continue; }
                row.StringRefs++;
                // The entry data is the only proved string region, so an argument is resolved when it
                // points inside it. Anything else stays counted as unresolved, not as a name.
                if (offset < 0 || offset >= b.Length - end) row.Unresolved++;
            }
            pos += head + 4 * numArgs;
        }
        if (pos != end) throw new InvalidDataException("walk ends at 0x" + pos.ToString("x", Inv) + ", not at entry_offset 0x" + end.ToString("x", Inv));
    }

    public static DqixSb2Row Read(string path, byte[] b)
    {
        DqixSb2Row row = new DqixSb2Row();
        row.Path = path; row.Size = b.Length;
        Need(b.Length >= 0x40, "file is smaller than the 0x40 header");
        Need(b[0] == (byte)'S' && b[1] == (byte)'B' && b[2] == (byte)'2' && b[3] == 0, "wrong magic");
        int entryOffset = (int)G32(b, 4), dataOffset = (int)G32(b, 8), headerSize = (int)G32(b, 12), count = (int)G32(b, 16);
        row.EntryOffset = entryOffset; row.DataOffset = dataOffset; row.TableCount = count;
        Need(headerSize == 0x40, "header size is " + headerSize);
        Need(count > 0 && count <= 1024, "table count " + count + " is not plausible");
        Need(dataOffset == 0x40 + 8 * count, "data offset 0x" + dataOffset.ToString("x", Inv) + " is not 0x40 + 8 x " + count);

        int reserved = 0;
        for (int i = 0x14; i < 0x40; i++) if (b[i] != 0) reserved++;
        row.ReservedNonZero = reserved;
        HashSet<int> ids = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int id = (int)G32(b, 0x40 + 8 * i), offset = (int)G32(b, 0x44 + 8 * i);
            Need(ids.Add(id), "duplicate table id " + id);
            Need(offset % 4 == 0, "table offset 0x" + offset.ToString("x", Inv) + " is not 4-byte aligned");
            Need(offset >= entryOffset && offset < b.Length, "table offset 0x" + offset.ToString("x", Inv) + " is outside the entry region");
        }
        Dictionary<int, int> opcodes = new Dictionary<int, int>();
        if (entryOffset > dataOffset && entryOffset <= b.Length)
        {
            row.Shape = "code-then-entries";
            row.EntryBytes = b.Length - entryOffset;
            WalkCode(b, dataOffset, entryOffset, row, opcodes);
        }
        else
        {
            // Shape B: the code starts at data_offset and runs until an instruction no longer fits.
            // The boundary is a measurement, not an assumption; the rest of the file stays unread.
            row.Shape = "code-open-ended";
            int pos = dataOffset;
            while (pos + 4 <= b.Length)
            {
                int numArgs = b[pos + 2];
                if (numArgs > 32) break;
                int head = 3 + (numArgs + 3) / 4;
                head += (4 - (head % 4)) % 4;
                if (pos + head + 4 * numArgs > b.Length) break;
                int opcode = N16(b, pos);
                int seen;
                opcodes.TryGetValue(opcode, out seen);
                opcodes[opcode] = seen + 1;
                for (int i = 0; i < numArgs; i++)
                {
                    int type = (b[pos + 3 + (i / 4)] >> (2 * (i % 4))) & 3;
                    row.Args++;
                    if (type == 3) row.TypeBad++;
                    else if (type == 0) { int value = unchecked((int)G32(b, pos + head + 4 * i)); if (value == -1) row.NullRefs++; else row.StringRefs++; }
                }
                row.Instructions++;
                pos += head + 4 * numArgs;
            }
            if (row.Instructions == 0) throw new InvalidDataException("no instruction fits at data_offset 0x" + dataOffset.ToString("x", Inv));
            row.EntryBytes = b.Length - pos;
        }
        row.Opcodes = opcodes.Count;
        row.Status = "ok";
        return row;
    }

    public static string Run(string romPath, string censusPath, string outDir)
    {
        Directory.CreateDirectory(outDir);
        byte[] rom = File.ReadAllBytes(romPath);
        Dictionary<string, int[]> romFiles = new Dictionary<string, int[]>(StringComparer.Ordinal);
        List<string[]> rows = new List<string[]>();
        // Columns are read by header name, so the census can add a column without breaking this reader.
        Dictionary<string, int> col = null;
        int layerAt = -1, pathAt = -1, indexAt = -1, offsetAt = -1, sizeAt = -1, familyAt = -1;
        foreach (string line in File.ReadLines(censusPath))
        {
            string[] f = line.Split(',');
            if (col == null)
            {
                col = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < f.Length; i++) col[f[i]] = i;
                if (!col.TryGetValue("layer", out layerAt) || !col.TryGetValue("path", out pathAt)
                    || !col.TryGetValue("member_index", out indexAt) || !col.TryGetValue("offset", out offsetAt)
                    || !col.TryGetValue("size", out sizeAt) || !col.TryGetValue("family", out familyAt))
                { Console.Error.WriteLine("census header lacks a required column"); return null; }
                continue;
            }
            int widest = Math.Max(familyAt, Math.Max(sizeAt, Math.Max(offsetAt, Math.Max(indexAt, pathAt))));
            if (f.Length <= widest) continue;
            if (f[layerAt] == "rom" && !f[pathAt].Contains("!"))
                romFiles[f[pathAt]] = new int[] { int.Parse(f[offsetAt], Inv), int.Parse(f[sizeAt], Inv) };
            if (f[familyAt] == "event-script") rows.Add(f);
        }
        if (col == null) { Console.Error.WriteLine("census is empty"); return null; }
        List<DqixSb2Row> results = new List<DqixSb2Row>();
        Dictionary<string, int> reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        long instructions = 0, args = 0, refs = 0, nulls = 0, unresolved = 0, typeBad = 0;
        foreach (string[] f in rows)
        {
            string path = f[pathAt];
            string outer = path.Contains("!") ? path.Substring(0, path.IndexOf('!')) : path;
            string tail = path.Contains("!") ? path.Substring(path.LastIndexOf('!') + 1) : "";
            DqixSb2Row row;
            try
            {
                int[] extent;
                Need(romFiles.TryGetValue(outer, out extent), "outer file " + outer + " is not a ROM file row");
                byte[] bytes = Slice(rom, extent[0], extent[1]);
                if (tail.Length > 0)
                {
                    List<GpcMember> members = ReadGpc(bytes);
                    GpcMember found = null;
                    foreach (GpcMember m in members) if (m.Name == tail) { found = m; break; }
                    if (found == null)
                    {
                        int index = int.Parse(f[indexAt], Inv);
                        Need(index >= 0 && index < members.Count, "member " + tail + " is not named and index " + index + " is out of range");
                        found = members[index];
                    }
                    bytes = found.Data;
                }
                row = Read(path, bytes);
            }
            catch (Exception error)
            {
                row = new DqixSb2Row();
                row.Path = path; row.Status = "refused"; row.Reason = error.Message;
            }
            results.Add(row);
            if (row.Status != "ok")
            {
                int n;
                reasons.TryGetValue(row.Reason, out n);
                reasons[row.Reason] = n + 1;
                continue;
            }
            instructions += row.Instructions; args += row.Args; refs += row.StringRefs;
            nulls += row.NullRefs; unresolved += row.Unresolved; typeBad += row.TypeBad;
        }
        StringBuilder csv = new StringBuilder();
        csv.AppendLine("path,size,table_count,entry_offset,data_offset,reserved_nonzero,shape,instructions,distinct_opcodes,args,string_refs,null_refs,unresolved_refs,type_bad,entry_bytes,status,reason");
        foreach (DqixSb2Row row in results)
        {
            csv.Append(row.Path).Append(',').Append(row.Size).Append(',').Append(row.TableCount).Append(',')
               .Append(row.EntryOffset).Append(',').Append(row.DataOffset).Append(',').Append(row.ReservedNonZero).Append(',').Append(row.Shape).Append(',')
               .Append(row.Instructions).Append(',').Append(row.Opcodes).Append(',').Append(row.Args).Append(',')
               .Append(row.StringRefs).Append(',').Append(row.NullRefs).Append(',').Append(row.Unresolved).Append(',')
               .Append(row.TypeBad).Append(',').Append(row.EntryBytes).Append(',').Append(row.Status).Append(',').Append(Quote(row.Reason)).AppendLine();
        }
        string csvPath = Path.Combine(outDir, "event-scripts.csv");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));
        int ok = 0, shapeA = 0, shapeB = 0;
        foreach (DqixSb2Row row in results)
        {
            if (row.Status != "ok") continue;
            ok++;
            if (row.Shape == "code-then-entries") shapeA++; else shapeB++;
        }
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "SB2 container per DQIX-3DS tools/dqixsb2.py; code walk from data_offset to entry_offset with the instruction encoding of DQIX/dqix-decomp src/Resource/Script.cpp at 6bc2903 and DQIX/dqix-script-disasm src/Script.cpp (MIT); entry data reported raw";
        summary["Files"] = results.Count;
        summary["Parsed"] = ok;
        summary["Refused"] = results.Count - ok;
        summary["ShapeCodeThenEntries"] = shapeA;
        summary["ShapeCodeOpenEnded"] = shapeB;
        summary["Instructions"] = instructions;
        summary["Args"] = args;
        summary["StringRefs"] = refs;
        summary["NullRefs"] = nulls;
        summary["UnresolvedRefs"] = unresolved;
        summary["TypeBad"] = typeBad;
        Dictionary<string, object> reasonTable = new Dictionary<string, object>();
        foreach (KeyValuePair<string, int> pair in reasons) reasonTable[pair.Key] = pair.Value;
        summary["Reasons"] = reasonTable;
        string jsonPath = Path.Combine(outDir, "event-scripts-summary.json");
        File.WriteAllText(jsonPath, Json.Serialize(summary), new UTF8Encoding(false));
        return jsonPath;
    }

    static string Quote(string value)
    {
        if (value.IndexOf(',') < 0 && value.IndexOf('"') < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
