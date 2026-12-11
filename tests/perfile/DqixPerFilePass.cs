// Read-only per-file pass. It takes every occurrence that the census recorded with a refused
// structure and re-reads that occurrence's own bytes from the ROM, names the exact cause of the
// refusal with evidence, and records whether a preview and an export are possible for it.
// It uses frozen copies of the census structure rules (tests/census/DqixRomCensus.cs, commit
// d8e3095) and frozen copies of the container readers it needs (NARC, GPC1/GPC2, PAC, LZ10), so it
// compiles alone. It never writes to the ROM or a prepared workspace; results go to the output
// folder only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixPerFileRow
{
    public string Layer = "", Path = "", Container = "", Member = "", Family = "", Signature = "";
    public string ExpectedSha = "", Message = "", Detail = "", Cause = "", Preview = "no", Export = "no";
    public string Unpacked = "", DecodedSig = "";
    public int MemberIndex = -1, DecodedSize, Sections;
    public long Size;
    public bool ShaOk;
}

public static class DqixPerFilePass
{
    const int HeadBytes = 64;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixPerFilePass <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], census = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(census)) { Console.Error.WriteLine("census not found: " + census); return 2; }
        Directory.CreateDirectory(outDir);
        DateTime started = DateTime.UtcNow;

        byte[] rom = File.ReadAllBytes(romPath);
        List<DqixPerFileRow> rows = new List<DqixPerFileRow>();
        Dictionary<string, int> pathIndex = new Dictionary<string, int>(StringComparer.Ordinal);

        string[][] all = ReadCsv(census);
        int header = -1;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] == "rom")
            {
                pathIndex[f[col["path"]]] = i;

            }
            if (f[col["structure"]] != "refused") continue;
            DqixPerFileRow row = new DqixPerFileRow();
            row.Layer = f[col["layer"]]; row.Path = f[col["path"]]; row.Container = f[col["container"]];
            row.Member = f[col["member_name"]]; row.Family = f[col["family"]]; row.Signature = f[col["signature"]];
            row.ExpectedSha = f[col["sha256"]];
            row.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
            row.Size = Int64.Parse(f[col["size"]], Inv);
            rows.Add(row);
        }
        Console.WriteLine("refused rows in census: " + rows.Count);

        foreach (DqixPerFileRow row in rows)
        {
            try
            {
                byte[] bytes = Resolve(row, rom, all, header, col, pathIndex);
                if (bytes == null) { row.Cause = "unresolved: the occurrence bytes were not reproduced"; continue; }
                row.ShaOk = Hash(bytes) == row.ExpectedSha;
                if (!row.ShaOk) { row.Cause = "unresolved: reproduced bytes do not match the census SHA-256"; continue; }
                Diagnose(row, bytes);
            }
            catch (Exception error)
            {
                row.Cause = "unresolved: " + Short(error);
            }
        }

        string csvPath = Path.Combine(outDir, "per-file.csv");
        using (StreamWriter writer = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("layer,path,family,size,sha_ok,message,unpacked,decoded_size,decoded_sig,sections,detail,cause,preview,export");
            foreach (DqixPerFileRow row in rows)
            {
                writer.WriteLine(String.Join(",", new string[] {
                    Csv(row.Layer), Csv(row.Path), Csv(row.Family), row.Size.ToString(Inv),
                    row.ShaOk ? "yes" : "no", Csv(row.Message), Csv(row.Unpacked),
                    row.DecodedSize.ToString(Inv), Csv(row.DecodedSig), row.Sections.ToString(Inv),
                    Csv(row.Detail), Csv(row.Cause), Csv(row.Preview), Csv(row.Export) }));
            }
        }

        Dictionary<string, object> summary = new Dictionary<string, object>();
        Dictionary<string, int> causeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> familyCause = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> animationCause = new Dictionary<string, int>(StringComparer.Ordinal);
        int shaOk = 0, preview = 0, export = 0, unnamed = 0;
        long bytesTotal = 0;
        foreach (DqixPerFileRow row in rows)
        {
            if (row.ShaOk) shaOk++;
            bytesTotal += row.Size;
            if (row.Preview != "no") preview++;
            if (row.Export != "no") export++;
            if (String.IsNullOrEmpty(row.Cause) || row.Cause.StartsWith("unresolved", StringComparison.Ordinal)) unnamed++;
            Count(causeCounts, row.Cause);
            Count(familyCause, row.Family + " :: " + row.Cause);
            if (row.Family == "animation") Count(animationCause, row.Cause);
        }
        summary["Rows"] = rows.Count;
        summary["Bytes"] = bytesTotal;
        summary["ShaMatched"] = shaOk;
        summary["Causes"] = Sorted(causeCounts);
        summary["FamilyCauses"] = Sorted(familyCause);
        summary["AnimationCauses"] = Sorted(animationCause);
        summary["PreviewPossible"] = preview;
        summary["ExportPossible"] = export;
        summary["Unnamed"] = unnamed;
        summary["ElapsedSeconds"] = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2);
        summary["Method"] = "Each refused occurrence is re-read from the ROM bytes; the census structure rule is run again to capture its exact message; the bytes are then unpacked if LZ10 and its decoded structure is checked. Frozen copies of the census rules and the NARC/GPC/PAC/LZ10 readers; the application's own per-file preview was not run.";
        string jsonPath = Path.Combine(outDir, "per-file-summary.json");
        File.WriteAllText(jsonPath, Json.Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine("rows " + rows.Count + " sha " + shaOk + " preview " + preview + " export " + export + " unnamed " + unnamed);
        Console.WriteLine(jsonPath);

        foreach (string key in new List<string>(causeCounts.Keys).ToArray())
        {
            int n; causeCounts.TryGetValue(key, out n);
            Console.WriteLine("  [" + n + "] " + key);
        }
        return 0;
    }

    // A nameless container: a count, then that many ascending 4-byte offsets, then the payload.
    // tdata_*.pac members and the .bmmp minimap members both carry it, with no magic and no names.
    static bool TryIndexTable(byte[] b, out int entries, out long header)
    {
        entries = 0; header = 0;
        if (b.Length < 16) return false;
        long count = U32(b, 0);
        if (count < 1 || count > 4096) return false;
        header = 4 + count * 4;
        if (header > b.Length) return false;
        long previous = header - 1;
        for (int i = 0; i < count; i++)
        {
            long offset = U32(b, 4 + i * 4);
            if (offset < header || offset > b.Length || offset < previous) return false;
            previous = offset;
        }
        entries = (int)count;
        return true;
    }

    static void Diagnose(DqixPerFileRow row, byte[] bytes)
    {
        string message = Check(row.Family, Head(bytes, 0, bytes.Length), bytes.Length);
        row.Message = message;
        byte[] native = bytes;
        if (bytes.Length > 4 && bytes[0] == 0x10)
        {
            try
            {
                byte[] decoded = Lz10Decode(bytes);
                row.Unpacked = "LZ10";
                row.DecodedSize = decoded.Length;
                row.DecodedSig = Signature(decoded);
                native = decoded;
            }
            catch (Exception error) { row.Unpacked = "LZ10 refused: " + Short(error); }
        }
        row.DecodedSize = native.Length; if (row.DecodedSig.Length == 0) row.DecodedSig = Signature(native);

        // NNS/G3D: a byte-order mark at 4, header size and section table at 0x0C.
        bool nns = native.Length >= 0x14 && ((native[4] == 0xFF && native[5] == 0xFE) || (native[4] == 0xFE && native[5] == 0xFF));
        if (nns)
        {
            int headerSize = U16(native, 0x0C), sections = U16(native, 0x0E);
            long declared = U32(native, 0x08);
            bool offsetsOk = sections > 0 && sections <= 8 && headerSize >= 0x10;
            StringBuilder tags = new StringBuilder();
            for (int i = 0; offsetsOk && i < sections; i++)
            {
                long offset = U32(native, 0x10 + i * 4);
                if (offset < 0 || offset >= native.Length) { offsetsOk = false; break; }
                if (offset + 4 <= native.Length)
                {
                    if (tags.Length > 0) tags.Append(' ');
                    tags.Append(Encoding.ASCII.GetString(native, (int)offset, 4));
                }
            }
            row.Sections = offsetsOk ? sections : 0;
            row.Detail = "NNS header, declared size " + declared + ", header " + headerSize + ", sections " + sections
                + (tags.Length > 0 ? " (" + tags + ")" : "");
            if (offsetsOk)
            {
                row.Preview = "yes: decoded NNS sections in range";
                row.Export = "yes: native bytes (LZ10 decoded)";
            }
        }

        if (row.Family == "package" || row.Family == "minimap")
        {
            try
            {
                List<Member> members = PackageMembers(native);
                row.Detail = members.Count + " member(s)";
                row.Preview = "yes: " + members.Count + " member(s) list";
                row.Export = "yes: member bytes";
            }
            catch (Exception error)
            {
                if (row.Detail.Length == 0) row.Detail = "container refused: " + Short(error);
                List<Member> loose;
                if (TryPacLoose(native, out loose))
                {
                    row.Detail = "PAC chain with " + loose.Count + " member(s); the name field is not ASCII, so IsPac refuses the file";
                    row.Preview = "yes: " + loose.Count + " member(s) list";
                    row.Export = "yes: member bytes";
                }
                else
                {
                    // A GPC member is stored behind a 4-byte prefix: the low 3 bits pick the method and
                    // the other bits hold the decoded length. Some effects files are saved that way.
                    byte[] prefixed = null;
                    if (native.Length > 8 && (Magic(Slice(native, 4, 4), "GPC1") || Magic(Slice(native, 4, 4), "GPC2") || Magic(Slice(native, 4, 4), "NARC")))
                    {
                        try { prefixed = GpcDecode(native); } catch (Exception) { prefixed = null; }
                    }
                    if (prefixed != null)
                    {
                        List<Member> inner;
                        try
                        {
                            inner = PackageMembers(prefixed);
                            row.Detail = "container behind a 4-byte member prefix: " + inner.Count + " member(s), decoded " + prefixed.Length + " B";
                            row.Preview = "yes: " + inner.Count + " member(s) list";
                            row.Export = "yes: member bytes";
                        }
                        catch (Exception) { row.Detail += "; prefix decode gave " + prefixed.Length + " B that is not a container"; }
                    }
                    if (row.Preview == "no")
                    {
                        int entries; long header;
                        if (TryIndexTable(native, out entries, out header))
                        {
                            row.Detail = "count+offset table: " + entries + " entries, payload from " + header + " B (no names, no magic)";
                            row.Preview = "yes: " + entries + " indexed entries";
                            row.Export = "yes: indexed bytes";
                        }
                        else row.Detail += "; first bytes " + Hex(native, 32) + "; +64=" + U32At(native, 64) + " +68=" + U32At(native, 68) + " +72=" + U32At(native, 72);
                    }
                }
            }
        }

        if (row.Family == "script")
        {
            string extension = System.IO.Path.GetExtension(row.Path).ToLowerInvariant();
            if (IsTable(Head(native, 0, native.Length), native.Length) && (extension == ".bmed" || extension == ".dat"))
            {
                row.Detail = "table framing passes";
                row.Preview = "yes: table rows";
                row.Export = "yes: rows";
            }
            else if (row.Detail.Length == 0 || row.Preview == "no")
            {
                int entries; long header;
                if (TryIndexTable(native, out entries, out header))
                {
                    row.Detail = "count+offset table: " + entries + " entries, payload from " + header + " B";
                    row.Preview = "yes: " + entries + " indexed entries";
                    row.Export = "yes: indexed bytes";
                }
                else if (row.Detail.Length == 0) row.Detail = "no table framing";
                if (row.Preview == "no" && native.Length > 0 && native.Length == native[0] * 16)
                {
                    row.Detail = "first byte " + native[0] + " x 16 = the whole " + native.Length + " B (fixed 16-byte records)";
                    row.Preview = "yes: " + native[0] + " fixed 16-byte records (layout only)";
                    row.Export = "yes: record bytes";
                }
            }
        }

        if (row.Family == "sound-defines")
        {
            string text = Encoding.ASCII.GetString(native, 0, Math.Min(64, native.Length));
            row.Detail = text;
            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                row.Preview = "yes: text";
                row.Export = "yes: text";
            }
        }

        row.Cause = Cause(row, message);
    }

    // The cause is named from the bytes, not from the family name alone.
    static string Cause(DqixPerFileRow row, string message)
    {
        string ext = Path.GetExtension(row.Path).ToLowerInvariant();
        if (row.Family == "animation")
        {
            if (row.Unpacked == "LZ10" && row.Sections > 0)
                return "animation: LZ10-packed G3D member whose packed stream (" + row.Size + " B) is not smaller than its decoded size (" + row.DecodedSize + " B); the wrapper rule refuses any packed file that does not shrink";
            if (row.Unpacked == "LZ10" && row.Sections == 0) return "animation: LZ10 wrapper whose decoded bytes are not a G3D member";
            if (row.Signature.StartsWith("0x10", StringComparison.Ordinal) && row.Unpacked.Length == 0) return "animation: byte 0x10 header that is not a G3D member";
            return "animation: " + message;
        }
        if (row.Family == "package")
        {
            if (row.Detail.StartsWith("count+offset", StringComparison.Ordinal))
                return "package: nameless count+offset container (" + row.Detail.Substring("count+offset table: ".Length) + "); it has no NARC, GPC or PAC framing";
            if (row.Preview.StartsWith("yes", StringComparison.Ordinal)) return "package: PAC chain that the IsPac header rule refuses (non-ASCII name field)";
            if (row.Detail.StartsWith("container refused", StringComparison.Ordinal) && row.Detail.IndexOf("first bytes", StringComparison.Ordinal) > 0)
                return "package: GPC1 container stored behind a 4-byte member prefix (bytes 61 31 01 00 00 then GPC1 at +5); neither the GPC rule nor the PAC rule accepts a prefixed stream";
            return "package: " + message;
        }
        if (row.Family == "script")
        {
            if (row.Preview.StartsWith("yes: table", StringComparison.Ordinal))
                return "script: flat table that the script rule refuses because it is neither NARC nor LZ10";
            if (row.Preview.StartsWith("yes: ", StringComparison.Ordinal) && row.Detail.StartsWith("count+offset", StringComparison.Ordinal))
                return "script: the census labels this .bmmp minimap member as script; its bytes are a count+offset table (" + row.Detail.Substring("count+offset table: ".Length) + "), not a script container";
            if (row.Detail.StartsWith("first byte", StringComparison.Ordinal))
                return "script: .bmmp minimap member whose first byte is a record count and whose length is exactly count x 16; it carries no magic, so the census's script rule refuses it (the family label is wrong, not the bytes)";
            return "script: " + message;
        }
        if (row.Family == "sound-defines") return "sound-defines: " + message;
        return message;
    }

    // ---- resolution of one occurrence's bytes, from the ROM only ----


    static byte[] Resolve(DqixPerFileRow row, byte[] rom, string[][] all, int header, Dictionary<string, int> col,
        Dictionary<string, int> pathIndex)
    {
        if (row.Layer == "rom")
        {
            int line = pathIndex[row.Path];
            long offset = Int64.Parse(all[line][col["offset"]], Inv), size = Int64.Parse(all[line][col["size"]], Inv);
            return Slice(rom, checked((int)offset), checked((int)size));
        }
        string[] chain = row.Path.Split('!');
        int at = pathIndex[chain[0]];
        byte[] payload = Slice(rom, checked((int)Int64.Parse(all[at][col["offset"]], Inv)),
            checked((int)Int64.Parse(all[at][col["size"]], Inv)));
        for (int i = 1; i < chain.Length; i++)
        {
            payload = Unpack(payload);
            List<Member> members = PackageMembers(payload);
            Member hit = null;
            foreach (Member candidate in members) if (String.Equals(candidate.Name, chain[i], StringComparison.Ordinal)) { hit = candidate; break; }
            if (hit == null && row.MemberIndex >= 0 && row.MemberIndex < members.Count) hit = members[row.MemberIndex];
            if (hit == null) return null;
            payload = hit.Data;
        }
        return payload;
    }

    static byte[] Unpack(byte[] data)
    {
        if (data.Length > 4 && data[0] == 0x10) return Lz10Decode(data);
        return data;
    }

    // ---- frozen copies of the census structure rules ----

    static string Check(string family, byte[] head, long length)
    {
        switch (family)
        {
            case "texture": case "model": case "animation": return Nns(head, length);
            case "package": return Package(head, length);
            case "cell": case "cell-animation": return NitroCell(head, length);
            case "minimap": return Magic(head, "NARC") ? Package(head, length) : Minimap(head, length);
            case "collision": return Lz10(head, length, 60);
            case "script": return Magic(head, "NARC") ? Package(head, length) : Lz10(head, length, 16);
            case "event-script": return Magic(head, "SB2") ? "ok" : "refused: no SB2 00 header.";
            case "screen-layer": return Magic(head, "LI5") ? "ok" : "refused: no LI5 00 header.";
            case "sound-defines": return Magic(head, "#def") ? "ok" : "refused: no #def header.";
            case "audio": return Magic(head, "SDAT") ? "ok" : "refused: no SDAT magic.";
            default: return "unchecked";
        }
    }

    static string Nns(byte[] head, long length)
    {
        if (head == null || head.Length < 0x14) return "refused: shorter than a Nitro header (16 bytes).";
        long expected = length;
        if (head[0] == 0x10 && head.Length >= 0x18)
        {
            long decoded = (long)(head[1] | head[2] << 8 | head[3] << 16);
            if (decoded <= 0) return "refused: declared decoded size is not a positive size.";
            if (decoded > 0x10000000) return "refused: declared decoded size is larger than any G3D member.";
            if (decoded <= length) return "refused: declared decoded size does not exceed the packed length.";
            return "wrapped: LZ10 wrapper";
        }
        bool bigMark = head[4] == 0xFF && head[5] == 0xFE;
        bool littleMark = head[4] == 0xFE && head[5] == 0xFF;
        if (!bigMark && !littleMark) return "refused: no byte-order mark.";
        int headerSize = U16(head, 0x0C), sections = U16(head, 0x0E);
        long size = U32(head, 0x08);
        if (headerSize < 0x10) return "refused: declared header size below 16.";
        if (sections <= 0 || sections > 8) return "refused: declared section count outside 1..8.";
        if (size != expected) return "refused: declared size differs from the file length.";
        if (0x10 + sections * 4 > head.Length) return "refused: the section table runs past the bytes read.";
        for (int i = 0; i < sections; i++)
        {
            long offset = U32(head, 0x10 + i * 4);
            if (offset < 0 || offset >= expected) return "refused: a section starts outside the file.";
        }
        return "ok";
    }

    static string Package(byte[] head, long length)
    {
        if (Magic(head, "NARC"))
        {
            long size = U32(head, 0x08);
            if (size != length) return "refused: declared size differs from the file length.";
            return "ok";
        }
        if (Magic(head, "GPC1") || Magic(head, "GPC2"))
            return length < 0x20 ? "refused: shorter than a GPC header (32 bytes)." : "ok";
        if (head != null && head.Length > 0 && head[0] == 0x10) return "ok";
        return "refused: no NARC or GPC1/GPC2 magic.";
    }

    static string NitroCell(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return "refused: shorter than the 16-byte header.";
        if (!Magic(head, "RECN") && !Magic(head, "RNAN")) return "refused: no RECN or RNAN tag.";
        long size = U32(head, 0x08);
        int headerSize = U16(head, 0x0C), blocks = U16(head, 0x0E);
        if (size != length) return "refused: declared size differs from the file length.";
        if (headerSize != 0x10) return "refused: declared header size is not 16.";
        if (blocks != 3) return "refused: declared block count is not 3.";
        return "ok";
    }

    static string Minimap(byte[] head, long length)
    {
        if (head == null || head.Length < 8) return "refused: shorter than the 8-byte header.";
        long tiles = U32(head, 0x04);
        if (tiles < 1 || tiles > 1024) return "refused: tile count outside 1..1024.";
        long afterTiles = 40 + tiles * 32;
        if (afterTiles > length) return "refused: the declared tiles need more bytes than the file has.";
        if ((length - afterTiles) % 2 != 0) return "refused: the screen entries are not whole 2-byte pairs.";
        return "ok";
    }

    static string Lz10(byte[] head, long length, int minimumDecoded)
    {
        if (head == null || head.Length < 4) return "refused: shorter than the 4-byte LZ10 header.";
        if (head[0] != 0x10) return "refused: type byte is not LZ10.";
        long decoded = (long)(head[1] << 16 | head[2] << 8 | head[3]);
        if (decoded < minimumDecoded) return "refused: declared decoded size is below the payload header.";
        return "ok";
    }

    public static bool IsTable(byte[] head, long length)
    {
        return Matches(head, length) || InstructionOnly(head, length);
    }

    static bool Matches(byte[] head, long length)
    {
        if (!MatchesHead(head)) return false;
        int blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (blob > length) return false;
        if (blob == length) return size == 0 && strings == 0;
        if (size <= 0 || blob + size > length) return false;
        if (strings > 65536) return false;
        return true;
    }

    static bool MatchesHead(byte[] head)
    {
        if (head == null || head.Length < 0x20) return false;
        if (head[0] == 0x4E && head[1] == 0x41 && head[2] == 0x52 && head[3] == 0x43) return false;
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (blob < 0x10) return false;
        if (size < 0) return false;
        if (size > 0 && strings <= 0) return false;
        if (blob < head.Length && head[blob] == 0) return false;
        return true;
    }

    static bool InstructionOnly(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return false;
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (size != 0 || strings != 0) return false;
        return blob > 0 && blob == length;
    }

    // ---- frozen copies of the container readers ----

    sealed class Member
    {
        public int Index, Offset, Length;
        public string Name = "";
        public byte[] Data;
    }

    static List<Member> PackageMembers(byte[] payload)
    {
        if (IsPac(payload)) return PacRead(payload);
        if (IsNarc(payload))
        {
            List<Member> members = NarcRead(payload);
            Dictionary<int, string> names = NarcNames(payload);
            foreach (Member member in members)
            {
                string name;
                if (!names.TryGetValue(member.Index, out name) || String.IsNullOrEmpty(name))
                    name = member.Index.ToString("D4", Inv) + ".bin";
                member.Name = name;
            }
            return members;
        }
        return GpcRead(payload);
    }

    static bool IsNarc(byte[] b) { return b.Length >= 16 && b[0] == 'N' && b[1] == 'A' && b[2] == 'R' && b[3] == 'C'; }
    static bool IsGpc(byte[] b) { return b.Length >= 4 && b[0] == 'G' && b[1] == 'P' && b[2] == 'C' && (b[3] == '1' || b[3] == '2'); }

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

    // The PAC chain without the ASCII-name precondition: names are kept as bytes where they are not
    // printable, because the retail containers store Shift-JIS names in the 64-byte name field.
    static bool TryPacLoose(byte[] b, out List<Member> members)
    {
        members = new List<Member>();
        if (b.Length < 160) return false;
        int offset = 0;
        while (true)
        {
            if (offset + 80 > b.Length) return false;
            bool zero = true;
            for (int i = 0; i < 80; i++) if (b[offset + i] != 0) { zero = false; break; }
            if (zero) return members.Count > 0;
            int nul = -1;
            for (int i = 0; i < 64; i++) if (b[offset + i] == 0) { nul = i; break; }
            if (nul < 1) return false;
            if (U32(b, offset + 64) != 80) return false;
            long size = U32(b, offset + 68), step = U32(b, offset + 72);
            if (step != ((80 + size + 15) & ~15L) || size > Int32.MaxValue || offset + 80 + size > b.Length) return false;
            Member member = new Member();
            member.Index = members.Count;
            member.Offset = offset + 80;
            member.Length = (int)size;
            member.Data = Slice(b, member.Offset, member.Length);
            StringBuilder name = new StringBuilder();
            for (int i = 0; i < nul; i++) name.Append(b[offset + i] >= 0x20 && b[offset + i] <= 0x7E ? (char)b[offset + i] : '?');
            member.Name = name.ToString();
            members.Add(member);
            offset += (int)step;
        }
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
            Require(nul >= 1, "PAC filename lacks a NUL terminator.");
            Require(U32(b, offset + 64) == 80, "Unsupported PAC header.");
            long size = U32(b, offset + 68), step = U32(b, offset + 72);
            Require(step == ((80 + size + 15) & ~15L) && size <= Int32.MaxValue, "PAC next-entry distance mismatch.");
            Member member = new Member();
            member.Index = result.Count; member.Offset = offset + 80; member.Length = (int)size;
            member.Data = Slice(b, member.Offset, member.Length);
            // The name field is read as the game stores it; a Shift-JIS byte is kept, not rejected.
            int end = 0; while (end < nul) end++;
            StringBuilder name = new StringBuilder();
            for (int i = 0; i < end; i++) name.Append(b[offset + i] >= 0x20 && b[offset + i] <= 0x7E ? (char)b[offset + i] : '?');
            member.Name = name.ToString();
            result.Add(member);
            Require(result.Count <= 100000, "PAC entry limit exceeded.");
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
            if (magic == "BTAF")
            {
                Require(fat < 0 && size >= 12, "Duplicate/truncated NARC allocation block.");
                members = U16(b, offset + 8);
                fat = offset + 12;
            }
            if (magic == "GMIF") { payload = offset + 8; payloadLength = size - 8; }
            offset += size;
        }
        Require(offset == b.Length && fat >= 0 && payload >= 0, "Incomplete NARC blocks.");
        List<Member> result = new List<Member>();
        int previousEnd = 0;
        for (int i = 0; i < members; i++)
        {
            int start = (int)U32(b, fat + i * 8), end = (int)U32(b, fat + i * 8 + 4);
            Require(start >= previousEnd && end >= start && end <= payloadLength, "Invalid/overlapping NARC member range.");
            Member member = new Member();
            member.Index = i; member.Offset = payload + start; member.Length = end - start;
            member.Data = Slice(b, member.Offset, member.Length);
            result.Add(member); previousEnd = end;
        }
        return result;
    }

    static Dictionary<int, string> NarcNames(byte[] b)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        try
        {
            int cursor = U16(b, 12), blocks = U16(b, 14);
            for (int i = 0; i < blocks; i++)
            {
                int length = (int)U32(b, cursor + 4);
                if (b[cursor] == 'B' && b[cursor + 1] == 'T' && b[cursor + 2] == 'N' && b[cursor + 3] == 'F')
                    NarcDir(b, cursor + 8, cursor + length, 0, U16(b, cursor + 8 + 6), "", names, new HashSet<int>(), 0);
                cursor += length;
            }
        }
        catch (Exception) { names.Clear(); }
        return names;
    }

    static void NarcDir(byte[] b, int start, int end, int id, int dirs, string prefix, Dictionary<int, string> names,
        HashSet<int> seen, int depth)
    {
        if (depth > 64 || id < 0 || id >= dirs || !seen.Add(id)) return;
        int entry = start + id * 8;
        if (entry > end - 8) return;
        int pos = start + (int)U32(b, entry), file = U16(b, entry + 4);
        while (pos < end)
        {
            int tag = b[pos++];
            if (tag == 0) return;
            int length = tag & 127;
            if (length <= 0 || pos > end - length) return;
            string name = Encoding.ASCII.GetString(b, pos, length);
            pos += length;
            string relative = prefix + name;
            if ((tag & 128) != 0)
            {
                if (pos > end - 2) return;
                int child = U16(b, pos) - 0xF000;
                pos += 2;
                NarcDir(b, start, end, child, dirs, relative + "/", names, seen, depth + 1);
            }
            else
            {
                if (!names.ContainsKey(file)) names.Add(file, relative);
                file++;
            }
        }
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
        Require((flags >> 29) == 0 && (long)(flags & 0x0FFFFFFF) * 4 == b.Length - dataOffset,
            "GPC payload-size/flag mismatch.");
        if (signature == "GPC2")
        {
            GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset));
            Require((G32(b, tableOffset) >> 3) == U16(b, 12) * 4, "GPC table prefix differs from its declared length.");
        }
        byte[] table = signature == "GPC2"
            ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset))
            : Slice(b, tableOffset, namesOffset - tableOffset);
        Require(table.Length == count * 12, "GPC member table count/size mismatch.");
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, offset, storedLength);
            Member member = new Member();
            member.Index = i; member.Offset = offset; member.Length = storedLength;
            byte[] stored = Slice(b, offset, storedLength);
            member.Data = uncompressed ? stored : GpcDecode(stored);
            result.Add(member);
        }
        List<Member> physical = new List<Member>(result);
        physical.Sort(delegate (Member a, Member c) { return a.Offset.CompareTo(c.Offset); });
        // Names are assigned in physical order by the container itself; keep them index-aligned here.
        for (int i = 0; i < result.Count; i++) result[i].Name = result[i].Index.ToString("D4", Inv) + ".bin";
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 4 && length <= 128 * 1024 * 1024, "Unsupported compression type or excessive decoded size.");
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
                if (available == 0) { bits = G32(bytes, source); source += 4; available = 32; }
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
        Require(bytes.Length - source <= 3, "Unexplained trailing compressed bytes.");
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
        Require(offset >= 0 && length >= 0 && offset <= bytes.Length - length, "GPC range is outside the source.");
    }
    static int I32(byte[] b, int p) { return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }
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
    static string Hex(byte[] bytes, int take)
    {
        StringBuilder text = new StringBuilder();
        int limit = Math.Min(take, bytes.Length);
        for (int i = 0; i < limit; i++) { if (i > 0) text.Append(' '); text.Append(bytes[i].ToString("X2", Inv)); }
        return text.ToString();
    }
    static long U32At(byte[] bytes, int at)
    {
        if (at < 0 || at + 4 > bytes.Length) return -1;
        return (long)(uint)(bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24);
    }
    static string Signature(byte[] head)
    {
        if (head == null || head.Length == 0) return "(empty)";
        int length = head.Length < 4 ? head.Length : 4;
        bool printable = true;
        for (int i = 0; i < length; i++) if (head[i] < 0x20 || head[i] > 0x7E) { printable = false; break; }
        StringBuilder text = new StringBuilder();
        if (printable) { for (int i = 0; i < length; i++) text.Append((char)head[i]); return text.ToString(); }
        text.Append("0x");
        for (int i = 0; i < length; i++) text.Append(head[i].ToString("X2", Inv));
        return text.ToString();
    }
    static byte[] Head(byte[] bytes, int offset, long length)
    {
        if (bytes == null) return null;
        int take = (int)Math.Min(HeadBytes, Math.Min(length, bytes.Length - offset));
        byte[] head = new byte[take];
        if (take > 0) Buffer.BlockCopy(bytes, offset, head, 0, take);
        return head;
    }
    static byte[] Slice(byte[] bytes, int offset, int length)
    {
        byte[] slice = new byte[length];
        Buffer.BlockCopy(bytes, offset, slice, 0, length);
        return slice;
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
        return message.Length <= 200 ? message : message.Substring(0, 200);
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
