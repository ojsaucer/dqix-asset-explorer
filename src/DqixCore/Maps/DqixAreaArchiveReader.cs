using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

/// <summary>Portable readers for the named area archives and BMDJ/BMBL script facts used by bank resolution.</summary>
public static class DqixAreaArchiveReader
{
    public sealed class Instruction
    {
        public int Opcode;
        public object[] Args;
        public int Int(int i) { Need(i >= 0 && i < Args.Length && Args[i] is int, "Expected integer area argument."); return (int)Args[i]; }
        public string Text(int i) { Need(i >= 0 && i < Args.Length && Args[i] is string, "Expected string area argument."); return (string)Args[i]; }
        public double Number(int i)
        {
            Need(i >= 0 && i < Args.Length && (Args[i] is double || Args[i] is int), "Expected numeric area argument.");
            double value = Convert.ToDouble(Args[i]);
            Need(!Double.IsNaN(value) && !Double.IsInfinity(value) && Math.Abs(value) <= 1000000, "Area numeric limit.");
            return value;
        }
    }

    public sealed class Member
    {
        public string Name, StoredHash, NativeHash;
        public int Index, Offset, StoredLength;
        public byte[] Data;
    }

    public sealed class Archive
    {
        public string Path, SHA256;
        public readonly Dictionary<string, Member> Members = new Dictionary<string, Member>(StringComparer.Ordinal);
    }

    static DqixAreaArchiveReader() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }

    public static Archive ReadArchive(string path, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Area archive path is required.", nameof(path));
        var info = new FileInfo(path);
        Need(info.Exists && info.Length <= 32 * 1024 * 1024, "Area archive is missing or exceeds the 32 MiB input limit.");
        byte[] bytes = File.ReadAllBytes(path);
        token.ThrowIfCancellationRequested();
        var raw = DqixAssetContainers.ReadNarc(bytes);
        Need(raw.Count <= 4096, "Area member count limit.");
        int position = U16(bytes, 12), names = -1, end = -1;
        for (int i = 0; i < U16(bytes, 14); i++)
        {
            int size = Offset(bytes, position + 4); Range(bytes, position, size);
            if (Encoding.ASCII.GetString(bytes, position, 4) == "BTNF")
            {
                Need(names < 0, "Duplicate NARC names.");
                names = position + 8; end = position + size;
            }
            position = checked(position + size);
        }
        Need(names >= 0 && names <= end - 8 && U16(bytes, names + 6) == 1 && U16(bytes, names + 4) == 0, "Only a flat named area NARC is supported.");
        position = checked(names + Offset(bytes, names));
        Need(position >= names + 8 && position < end, "Area NARC name offset.");
        var result = new Archive { Path = path, SHA256 = DqixAssetContainers.Hash(bytes) };
        long decodedLength = 0;
        foreach (DqixAssetContainers.Member member in raw)
        {
            token.ThrowIfCancellationRequested();
            Need(position < end, "Truncated area member name.");
            int nameLength = bytes[position++];
            Need(nameLength > 0 && nameLength < 128 && position <= end - nameLength, "Area subdirectories/empty names unsupported.");
            string name = Encoding.ASCII.GetString(bytes, position, nameLength); position += nameLength;
            Need(name.All(c => c >= 32 && c < 127) && name.IndexOfAny(new[] { '/', '\\', ':', '"' }) < 0 && name.IndexOf("..", StringComparison.Ordinal) < 0, "Unsafe area member name.");
            byte[] data = member.Data;
            if (data.Length >= 4 && (data[0] == 0x10 || data[0] == 0x11))
            {
                int declared = data[1] | data[2] << 8 | data[3] << 16;
                Need(declared > 0 && declared <= 8 * 1024 * 1024, "Decoded area member limit.");
                data = DqixLzDecompressor.Decompress(data);
            }
            decodedLength += data.Length; Need(decodedLength <= 64 * 1024 * 1024, "Decoded area archive limit.");
            Need(!result.Members.ContainsKey(name), "Duplicate area member name.");
            result.Members.Add(name, new Member { Name = name, Index = member.Index, Offset = member.Offset, StoredLength = member.Length,
                StoredHash = DqixAssetContainers.Hash(member.Data), NativeHash = DqixAssetContainers.Hash(data), Data = data });
        }
        Need(position < end && bytes[position] == 0, "Unexpected NARC filename count.");
        return result;
    }

    public static string ResolveAmblPath(string mapRoot, string area, CancellationToken token)
    {
        Need(!String.IsNullOrEmpty(area) && area.All(c => Char.IsLetterOrDigit(c) || c == '_'), "Unsafe area name.");
        string direct = System.IO.Path.Combine(mapRoot, area + ".ambl");
        if (File.Exists(direct)) return direct;
        if (area.Length != 4 || (area[3] != 'a' && area[3] != 'b')) return null;
        string shared = System.IO.Path.Combine(mapRoot, area.Substring(0, 3) + ".ambl");
        if (!File.Exists(shared)) return null;
        Archive archive = ReadArchive(shared, token);
        foreach (Member member in archive.Members.Values)
        {
            if (!member.Name.EndsWith(".bmbl", StringComparison.Ordinal)) continue;
            foreach (Instruction instruction in ReadScript(member.Data))
                if (instruction.Opcode == 0x65 && instruction.Args.Length >= 5 && instruction.Text(4) == area) return shared;
        }
        return null;
    }

    public static string NormalizeBankAliasName(string name)
    {
        if (String.IsNullOrEmpty(name) || name.Length < 2 || !Char.IsLetter(name[0])) return name;
        int i = 1;
        while (i < name.Length && name[i] == '0') i++;
        return i <= 1 || i >= name.Length ? name : name.Substring(0, 1) + name.Substring(i);
    }

    public static Member ResolveBankMember(Archive archive, string name, out string storedName, out string aliasError)
    {
        storedName = name; aliasError = null;
        if (archive == null || String.IsNullOrEmpty(name)) return null;
        if (archive.Members.TryGetValue(name + ".nsbtx", out Member exact)) return exact;
        string normalized = NormalizeBankAliasName(name);
        if (String.Equals(normalized, name, StringComparison.Ordinal)) return null;
        var matches = new List<Member>();
        foreach (Member member in archive.Members.Values)
        {
            if (!member.Name.EndsWith(".nsbtx", StringComparison.Ordinal)) continue;
            string stem = member.Name.Substring(0, member.Name.Length - 6);
            if (String.Equals(NormalizeBankAliasName(stem), normalized, StringComparison.Ordinal)) matches.Add(member);
        }
        if (matches.Count == 1) { storedName = matches[0].Name.Substring(0, matches[0].Name.Length - 6); return matches[0]; }
        if (matches.Count > 1)
        {
            matches.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
            aliasError = "Ambiguous BMBL shared texture bank alias: " + name + " matches " + String.Join(",", matches.Select(member => member.Name.Substring(0, member.Name.Length - 6))) + ".";
        }
        return null;
    }

    public static List<Instruction> ReadScript(byte[] bytes)
    {
        string raw;
        try { return ScriptBody(bytes); }
        catch (InvalidDataException error) { raw = error.Message; }
        string lz = null;
        byte[] expanded = Expand(bytes, out lz);
        if (expanded != null)
        {
            try { return ScriptBody(expanded); }
            catch (InvalidDataException error) { lz = error.Message; }
        }
        throw new InvalidDataException("raw: " + raw + (lz == null ? "" : "; LZ: " + lz));
    }

    static byte[] Expand(byte[] bytes, out string reason)
    {
        reason = null;
        if (bytes == null || bytes.Length < 8 || (bytes[0] != 0x10 && bytes[0] != 0x11)) return null;
        int size = bytes[1] | bytes[2] << 8 | bytes[3] << 16;
        if (size < 32 || size > 8 * 1024 * 1024 || size == bytes.Length) return null;
        try { return DqixLzDecompressor.Decompress(bytes); }
        catch (Exception error) { reason = error.Message; return null; }
    }

    static List<Instruction> ScriptBody(byte[] bytes)
    {
        Range(bytes, 0, 16); int count = Offset(bytes, 0), start = Offset(bytes, 4), length = Offset(bytes, 8);
        Need(start >= 16, "Scene string pool starts at " + start + ", below 16.");
        Need(count <= (bytes.Length - 16) / 4, "Declared scene count " + count + " does not fit in " + bytes.Length + " bytes (largest fitting count " + ((bytes.Length - 16) / 4) + ").");
        Range(bytes, start, length);
        var result = new List<Instruction>(); int position = 16;
        for (int row = 0; row < count; row++)
        {
            Range(bytes, position, 4); Need(position <= start - 4, "Scene instructions overlap strings."); int argumentCount = bytes[position + 2];
            Need(argumentCount <= 128, "Scene argument limit."); int arguments = checked(position + ((3 + (argumentCount + 3) / 4 + 3) & ~3));
            Need(arguments <= start - argumentCount * 4, "Scene arguments overlap strings."); var values = new object[argumentCount];
            for (int i = 0; i < argumentCount; i++)
            {
                int kind = bytes[position + 3 + i / 4] >> (2 * (i % 4)) & 3, value = I32(bytes, arguments + i * 4);
                if (kind == 1) values[i] = value;
                else if (kind == 2)
                {
                    double number = BitConverter.ToSingle(bytes, arguments + i * 4);
                    Need(!Double.IsNaN(number) && !Double.IsInfinity(number), "Nonfinite scene argument."); values[i] = number;
                }
                else if (kind == 3)
                {
                    int offset = value;
                    Need(offset >= 0 && offset < length, "Scene string offset is outside the string pool.");
                    int at = start + offset, stop = at;
                    while (stop < start + length && bytes[stop] != 0) stop++;
                    Need(stop < start + length && stop - at <= 1024, "Unterminated/oversized scene string.");
                    values[i] = Encoding.GetEncoding(932).GetString(bytes, at, stop - at);
                }
                else throw new InvalidDataException("Unsupported scene parameter tag.");
            }
            result.Add(new Instruction { Opcode = U16(bytes, position), Args = values }); position = arguments + argumentCount * 4;
        }
        return result;
    }

    static void Need(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
    static void Range(byte[] bytes, int position, int length) { Need(bytes != null && position >= 0 && length >= 0 && position <= bytes.Length - length, "Truncated area data."); }
    static int U16(byte[] bytes, int position) { Range(bytes, position, 2); return bytes[position] | bytes[position + 1] << 8; }
    static int I32(byte[] bytes, int position) { Range(bytes, position, 4); return BitConverter.ToInt32(bytes, position); }
    static int Offset(byte[] bytes, int position) { int value = I32(bytes, position); Need(value >= 0, "Invalid area offset/count."); return value; }
}
