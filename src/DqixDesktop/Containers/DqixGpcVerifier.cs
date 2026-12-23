using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public static class DqixGpcVerifier
{
    public sealed class Member
    {
        public int Index, Offset, StoredLength, CompressionType;
        public uint CRC;
        public string Name, SHA256;
        public byte[] NameBytes, Data;
    }
    public sealed class Archive
    {
        public string Signature;
        public bool Uncompressed;
        public int UnreferencedPayloadBytes;
        public readonly List<Member> Members = new List<Member>();
    }
    public sealed class Decoded
    {
        public byte[] Data;
        public int CompressionType, ConsumedBytes;
    }
    const int Limit = 128 * 1024 * 1024;
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    static void Bounds(byte[] bytes, int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && offset <= bytes.Length - length, "GPC range is outside the source.");
    }
    static int U16(byte[] bytes, int offset)
    {
        Bounds(bytes, offset, 2); return bytes[offset] | bytes[offset + 1] << 8;
    }
    static uint U32(byte[] bytes, int offset)
    {
        Bounds(bytes, offset, 4);
        return (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
    }
    static byte[] Slice(byte[] bytes, int offset, int length)
    {
        Bounds(bytes, offset, length); byte[] output = new byte[length];
        Buffer.BlockCopy(bytes, offset, output, 0, length); return output;
    }
    public static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    public static uint NameCRC(byte[] bytes)
    {
        uint crc = UInt32.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320U);
        }
        return ~crc;
    }
    public static Decoded Decode(byte[] bytes)
    {
        Require(bytes.Length <= Limit, "Compressed input exceeds the bounded limit.");
        uint prefix = U32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 4 && length <= Limit, "Unsupported compression type or excessive decoded size.");
        if (method == 0) Bounds(bytes, 4, length);
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length); source += length;
        }
        else if (method == 1)
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0)
                    {
                        Bounds(bytes, source, 1); output[target++] = bytes[source++];
                    }
                    else
                    {
                        Bounds(bytes, source, 2); int first = bytes[source++], second = bytes[source++];
                        int count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        Require(distance <= target && count <= length - target, "Invalid proprietary LZ backreference.");
                        for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            Bounds(bytes, source, 1);
            int treeStart = source, treeLength = (bytes[source] + 1) * 2;
            Bounds(bytes, treeStart, treeLength); source += treeLength;
            int node = 1, available = 0, nibble = 0; uint bits = 0;
            while (target < length)
            {
                if (available == 0) { bits = U32(bytes, source); source += 4; available = 32; }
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
                int count = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                Require(count <= length - target, "RLE run exceeds decoded size.");
                if ((control & 128) == 0)
                {
                    Bounds(bytes, source, count); Buffer.BlockCopy(bytes, source, output, target, count); source += count; target += count;
                }
                else
                {
                    Bounds(bytes, source, 1); byte value = bytes[source++];
                    for (int i = 0; i < count; i++) output[target++] = value;
                }
            }
        }
        Require(bytes.Length - source <= 3, "Unexplained trailing compressed bytes.");
        return new Decoded { Data = output, CompressionType = method, ConsumedBytes = source };
    }
    public static Archive ReadPackedGpc1(byte[] bytes)
    {
        Decoded decoded = Decode(bytes);
        Require(decoded.Data.Length >= 4 && Encoding.ASCII.GetString(decoded.Data, 0, 4) == "GPC1", "Packed GP1 did not decode to GPC1.");
        return Read(decoded.Data);
    }
    public static Archive Read(byte[] bytes)
    {
        Require(bytes.Length <= Limit, "GPC input exceeds the bounded limit.");
        Bounds(bytes, 0, 20);
        string signature = Encoding.ASCII.GetString(bytes, 0, 4);
        Require(signature == "GPC1" || signature == "GPC2", "Expected a GPC1/GPC2 container.");
        int count = U16(bytes, 4) & 4095, tableOffset = U16(bytes, 6) * 4;
        int namesOffset = U16(bytes, 8) * 4, dataOffset = U16(bytes, 10) * 4;
        uint flags = U32(bytes, 16);
        Require(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= bytes.Length,
            "Invalid GPC header/table boundaries.");
        Require((flags >> 29) == 0 && (long)(flags & 0x0FFFFFFF) * 4 == bytes.Length - dataOffset,
            "GPC payload-size/flag mismatch.");
        byte[] table, names;
        if (signature == "GPC2")
        {
            Require((U32(bytes, tableOffset) >> 3) == U16(bytes, 12) * 4 &&
                (U32(bytes, namesOffset) >> 3) == U16(bytes, 14) * 4,
                "GPC compressed metadata prefixes differ from declared lengths.");
            table = Decode(Slice(bytes, tableOffset, namesOffset - tableOffset)).Data;
            names = Decode(Slice(bytes, namesOffset, dataOffset - namesOffset)).Data;
            Require(table.Length == U16(bytes, 12) * 4 && names.Length == U16(bytes, 14) * 4,
                "Decoded GPC metadata lengths differ from the header.");
        }
        else
        {
            table = Slice(bytes, tableOffset, namesOffset - tableOffset);
            names = Slice(bytes, namesOffset, dataOffset - namesOffset);
        }
        Require(table.Length == count * 12, "GPC member table count/size mismatch.");
        // The native GPC1 accessor returns stored bytes; the GPC2 stream loader obeys the compression flag.
        Archive archive = new Archive { Signature = signature, Uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0 };
        uint previousCrc = 0;
        for (int i = 0; i < count; i++)
        {
            uint crc = U32(table, i * 12);
            Require(i == 0 || crc > previousCrc, "GPC CRC table is not strictly ordered.");
            previousCrc = crc;
            int offset = checked(dataOffset + (int)(U32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(U32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(bytes, offset, storedLength);
            Require(offset >= dataOffset && storedLength > 0, "Invalid GPC member range.");
            archive.Members.Add(new Member { Index = i, CRC = crc, Offset = offset, StoredLength = storedLength });
        }
        List<Member> physical = new List<Member>(archive.Members);
        physical.Sort(delegate(Member a, Member b) { return a.Offset.CompareTo(b.Offset); });
        int nameOffset = 0, previousEnd = dataOffset; long totalOutput = 0;
        Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        foreach (Member member in physical)
        {
            Require(member.Offset >= previousEnd, "Overlapping GPC members.");
            archive.UnreferencedPayloadBytes += member.Offset - previousEnd;
            previousEnd = member.Offset + member.StoredLength;
            int end = nameOffset;
            while (end < names.Length && names[end] != 0) end++;
            Require(end > nameOffset && end < names.Length, "Missing/unterminated GPC filename.");
            member.NameBytes = Slice(names, nameOffset, end - nameOffset); nameOffset = end + 1;
            member.Name = encoding.GetString(member.NameBytes);
            Require(Hash(encoding.GetBytes(member.Name)) == Hash(member.NameBytes), "GPC filename failed CP932 byte round trip.");
            Require(!Path.IsPathRooted(member.Name) && member.Name.IndexOf(':') < 0 &&
                Array.TrueForAll(member.Name.Replace('/', '\\').Split('\\'), delegate(string part) {
                    return part != "" && part != "." && part != "..";
                }), "Unsafe GPC member name.");
            Require(NameCRC(member.NameBytes) == member.CRC, "GPC filename CRC does not match its table entry.");
            byte[] stored = Slice(bytes, member.Offset, member.StoredLength);
            if (archive.Uncompressed) { member.Data = stored; member.CompressionType = -1; }
            else
            {
                Require((U32(stored, 0) >> 3) <= Limit - totalOutput, "GPC aggregate decoded payload exceeds the bounded limit.");
                Decoded decoded = Decode(stored); member.Data = decoded.Data; member.CompressionType = decoded.CompressionType;
            }
            totalOutput += member.Data.Length;
            Require(totalOutput <= Limit, "GPC aggregate decoded payload exceeds the bounded limit.");
            member.SHA256 = Hash(member.Data);
        }
        for (int p = nameOffset; p < names.Length; p++) Require(names[p] == 0, "Nonzero trailing GPC filename padding.");
        archive.UnreferencedPayloadBytes += bytes.Length - previousEnd;
        return archive;
    }
}

// A package opened as a unit: one GPC1/GPC2 container, its members, and the two exports a person
// asked for. Every structural check stays in DqixGpcVerifier.Read; this class only totals what that
// reader already proved and writes the two forms: the archive exactly as stored, and its members
// written out under their own names so another tool can use them.
public sealed class DqixPackage
{
    public string Path { get; private set; }
    public string Signature { get; private set; }
    public string SHA256 { get; private set; }
    public int MemberCount { get; private set; }
    public long StoredBytes { get; private set; }
    public long DecodedBytes { get; private set; }
    public long FileBytes { get; private set; }
    public string SourceHeaderHex { get { return DqixPackageZip.HeaderHex(source, 16); } }
    // True when the container stored its members compressed and the reader decoded them, which is the
    // GPC2 stream case; false for GPC1 and for a GPC2 that stores members as they are.
    public bool MembersAreDecoded { get; private set; }
    public int UnreferencedPayloadBytes { get; private set; }
    private readonly List<DqixGpcVerifier.Member> members = new List<DqixGpcVerifier.Member>();
    public IList<DqixGpcVerifier.Member> Members { get { return members; } }
    private byte[] source;

    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static string Name(string path)
    {
        string name = System.IO.Path.GetFileName(path ?? String.Empty);
        return String.IsNullOrEmpty(name) ? "package.bin" : name;
    }

    static string Stem(string path)
    {
        string stem = System.IO.Path.GetFileNameWithoutExtension(path ?? String.Empty);
        return String.IsNullOrEmpty(stem) ? "package" : stem;
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4"));
            else text.Append(c);
        }
        return text.ToString();
    }

    public static DqixPackage Read(byte[] bytes, string path)
    {
        Need(bytes != null && bytes.Length > 0, "A package needs its bytes.");
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
        DqixPackage package = new DqixPackage();
        package.source = bytes;
        package.Path = path ?? String.Empty;
        package.Signature = archive.Signature;
        package.SHA256 = DqixGpcVerifier.Hash(bytes);
        package.FileBytes = bytes.Length;
        package.MembersAreDecoded = !archive.Uncompressed;
        package.UnreferencedPayloadBytes = archive.UnreferencedPayloadBytes;
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            Need(member.Data != null && member.StoredLength > 0, "A package member has no data.");
            package.members.Add(member);
            package.StoredBytes += member.StoredLength;
            package.DecodedBytes += member.Data.Length;
        }
        package.MemberCount = package.members.Count;
        Need(package.MemberCount > 0, "A package with no members is not a package.");
        return package;
    }

    public static DqixPackage ReadFile(string path)
    {
        Need(!String.IsNullOrEmpty(path) && File.Exists(path), "The package file does not exist: " + path);
        return Read(File.ReadAllBytes(path), path);
    }

    public string Describe()
    {
        return Signature + " package \"" + Name(Path) + "\": " + MemberCount + " member(s), " + StoredBytes
            + " stored byte(s), " + DecodedBytes + " byte(s) decoded, " + FileBytes + " file byte(s); members were "
            + (MembersAreDecoded ? "compressed in the container and decoded by the reader" : "stored as they are")
            + (UnreferencedPayloadBytes > 0 ? ", " + UnreferencedPayloadBytes + " unreferenced payload byte(s)" : String.Empty) + ".";
    }

    // Spacing between what the container holds and what a member costs once it is decoded. Equal for
    // a stored container; the honest number to show beside the stored length otherwise.
    public static string SizePair(DqixGpcVerifier.Member member)
    {
        Need(member != null, "A member is required.");
        return member.StoredLength + " stored / " + (member.Data == null ? 0 : member.Data.Length) + " decoded";
    }

    string Destination(string parent, string suffix)
    {
        Need(!String.IsNullOrEmpty(parent), "A destination folder is required.");
        if (parent.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("Package exports require a local destination.");
        string full = System.IO.Path.GetFullPath(parent);
        Need(Directory.Exists(full), "The package export parent folder must already exist.");
        string sourceDirectory = String.IsNullOrEmpty(Path) ? null : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path));
        Need(String.IsNullOrEmpty(sourceDirectory) || !String.Equals(sourceDirectory.TrimEnd('\\'), full.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase),
            "A package export cannot write into the folder that holds the package.");
        string output = System.IO.Path.Combine(full, Stem(Path) + suffix + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        return output;
    }

    string Manifest(bool original, string writtenName)
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"schemaVersion\":1,\"kind\":\"").Append(original ? "dqix-package-original" : "dqix-package-members")
            .Append("\",\"source\":\"").Append(Escape(Name(Path))).Append("\",\"signature\":\"").Append(Escape(Signature))
            .Append("\",\"sha256\":\"").Append(SHA256).Append("\",\"fileBytes\":").Append(FileBytes)
            .Append(",\"memberCount\":").Append(MemberCount).Append(",\"storedBytes\":").Append(StoredBytes)
            .Append(",\"decodedBytes\":").Append(DecodedBytes).Append(",\"membersAreDecoded\":").Append(MembersAreDecoded ? "true" : "false")
            .Append(",\"unreferencedPayloadBytes\":").Append(UnreferencedPayloadBytes);
        if (original) text.Append(",\"written\":\"").Append(Escape(writtenName)).Append("\",\"note\":\"The archive file is copied byte for byte; the members in it are unchanged.\"");
        else text.Append(",\"note\":\"Member bytes are written under each member's own name; stored is the container size, decoded is the file size.\"");
        text.Append(",\"members\":[");
        for (int i = 0; i < members.Count; i++)
        {
            DqixGpcVerifier.Member member = members[i];
            if (i > 0) text.Append(',');
            text.Append("{\"name\":\"").Append(Escape(member.Name)).Append("\",\"index\":").Append(member.Index)
                .Append(",\"storedBytes\":").Append(member.StoredLength).Append(",\"decodedBytes\":").Append(member.Data.Length)
                .Append(",\"compressionType\":").Append(member.CompressionType).Append(",\"crc\":").Append(member.CRC)
                .Append(",\"sha256\":\"").Append(member.SHA256).Append("\"}");
        }
        text.Append("]}");
        return text.ToString();
    }

    static void Commit(string output)
    {
        string marker = System.IO.Path.Combine(output, "INCOMPLETE.txt");
        File.Delete(marker);
    }

    // The archive in its original form: the exact source bytes, checked again after the write.
    public string ExportOriginal(string parent)
    {
        Need(source != null && source.Length > 0, "The package bytes are not loaded.");
        string output = Destination(parent, "-original-");
        Directory.CreateDirectory(output);
        string marker = System.IO.Path.Combine(output, "INCOMPLETE.txt");
        File.WriteAllText(marker, "Export incomplete; do not use.", new UTF8Encoding(false));
        string written = Name(Path);
        string target = System.IO.Path.Combine(output, written);
        DqixExportRules.RequireNewFile(target, "package file name");
        File.WriteAllBytes(target, source);
        Need(String.Equals(DqixGpcVerifier.Hash(File.ReadAllBytes(target)), SHA256, StringComparison.OrdinalIgnoreCase),
            "The written package bytes differ from the source bytes.");
        File.WriteAllText(System.IO.Path.Combine(output, "package.json"), Manifest(true, written), new UTF8Encoding(false));
        Commit(output);
        return output;
    }

    // The members in a standard form: a folder tree of plain files with their own names.
    public string ExportMembers(string parent)
    {
        Need(source != null && source.Length > 0, "The package bytes are not loaded.");
        string output = Destination(parent, "-members-");
        Directory.CreateDirectory(output);
        string marker = System.IO.Path.Combine(output, "INCOMPLETE.txt");
        File.WriteAllText(marker, "Export incomplete; do not use.", new UTF8Encoding(false));
        string root = output.TrimEnd('\\') + "\\";
        foreach (DqixGpcVerifier.Member member in members)
        {
            string relative = member.Name.Replace('/', '\\');
            string[] parts = relative.Split('\\');
            string directory = output;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                Need(parts[i] != "" && parts[i] != "." && parts[i] != "..", "Unsafe package member name: " + member.Name);
                directory = System.IO.Path.Combine(directory, parts[i]);
            }
            string leaf = parts[parts.Length - 1];
            Need(leaf != "" && leaf != "." && leaf != "..", "Unsafe package member name: " + member.Name);
            Directory.CreateDirectory(directory);
            string target = System.IO.Path.Combine(directory, leaf);
            Need(target.StartsWith(root, StringComparison.OrdinalIgnoreCase), "A package member name escapes the export folder.");
            Need(!File.Exists(target), "Two package members share the name \"" + member.Name + "\" on this file system.");
            File.WriteAllBytes(target, member.Data);
            Need(String.Equals(DqixGpcVerifier.Hash(File.ReadAllBytes(target)), member.SHA256, StringComparison.OrdinalIgnoreCase),
                "The written member \"" + member.Name + "\" differs from the decoded bytes.");
        }
        File.WriteAllText(System.IO.Path.Combine(output, "package.json"), Manifest(false, null), new UTF8Encoding(false));
        Commit(output);
        return output;
    }
}

// Source identity supplied by a caller that knows the inventory row. The ZIP manifest records these
// fields so each archive can be traced back to its package occurrence without changing raw export.
public sealed class DqixPackageZipSource
{
    public string ResourceId { get; set; }
    public string OriginalPath { get; set; }
    public string Format { get; set; }
    public string Layer { get; set; }
    public long Offset { get; set; }
    public long SizeBytes { get; set; }
    public string ExpectedSha256 { get; set; }
    public DqixPackageZipSource()
    {
        ResourceId = ""; OriginalPath = ""; Format = ""; Layer = "";
        Offset = -1; SizeBytes = -1; ExpectedSha256 = "";
    }
}
public sealed class DqixPackageZipResult
{
    public string OutputPath { get; private set; }
    public string ZipSHA256 { get; private set; }
    public long ZipBytes { get; private set; }
    public int MemberCount { get; private set; }
    public long MemberBytes { get; private set; }
    public string Format { get; private set; }
    public string Wrapper { get; private set; }
    internal DqixPackageZipResult(string outputPath, string zipSha256, long zipBytes, int memberCount, long memberBytes, string format, string wrapper)
    {
        OutputPath = outputPath; ZipSHA256 = zipSha256; ZipBytes = zipBytes;
        MemberCount = memberCount; MemberBytes = memberBytes; Format = format; Wrapper = wrapper ?? "";
    }
    public string Describe()
    {
        return Format + " package ZIP \"" + System.IO.Path.GetFileName(OutputPath) + "\": " + MemberCount
            + " member file(s), " + MemberBytes + " member byte(s), " + ZipBytes + " ZIP byte(s), SHA256 " + ZipSHA256 + ".";
    }
}

// One converted package export: a stored ZIP archive with the member files and a JSON manifest.
// Members are the bytes the existing readers already verified: GPC2/LZ10 members are decoded,
// stored members are kept as stored. The original package copy and the raw member folder exports
// stay unchanged beside this converted ZIP. No compression or encryption is invented; a package
// with no member files (the valid zero-member GPC2 headers) refuses by name with header evidence.
public static partial class DqixPackageZip
{
    public const int MaxZipMembers = 8192;
    public const int MaxPackageBytes = 128 * 1024 * 1024;
    static readonly uint[] CrcTable = BuildCrcTable();

    sealed class ZipEntry { public string Name; public byte[] Data; }
    sealed class CentralRecord { public byte[] Name; public uint Crc; public uint Size; public long Offset; }
    sealed class PreparedMember
    {
        public int Index;
        public string OriginalName;
        public string ZipPath;
        public byte[] Data;
        public long StoredBytes;
        public long DecodedBytes;
        public long StoredOffset;
        public int CompressionType;
        public string Compression;
        public bool DecodedFromLz10;
        public bool RenamedForCollision;
        public string Sha256;
    }

    static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++) value = (value & 1) == 0 ? value >> 1 : (value >> 1) ^ 0xEDB88320u;
            table[i] = value;
        }
        return table;
    }

    static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++) crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }

    public static bool IsSupportedFormat(string format)
    {
        if (String.IsNullOrEmpty(format)) return false;
        string value = format.Trim();
        return String.Equals(value, "NARC", StringComparison.OrdinalIgnoreCase)
            || String.Equals(value, "PAC", StringComparison.OrdinalIgnoreCase)
            || String.Equals(value, "GPC1", StringComparison.OrdinalIgnoreCase)
            || String.Equals(value, "GPC2", StringComparison.OrdinalIgnoreCase)
            || String.Equals(value, "CountOffset", StringComparison.OrdinalIgnoreCase)
            || String.Equals(value, "prefixed-GPC1", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPackageRow(string category, string format)
    {
        return String.Equals(category, "package", StringComparison.OrdinalIgnoreCase) || IsSupportedFormat(format);
    }

    public static string HeaderHex(byte[] bytes, int limit)
    {
        if (bytes == null || bytes.Length == 0) return "(empty)";
        int count = Math.Min(Math.Min(limit, bytes.Length), 64);
        StringBuilder text = new StringBuilder(count * 3);
        for (int i = 0; i < count; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    public static string SafeStem(string name)
    {
        string leaf = System.IO.Path.GetFileName(name ?? String.Empty);
        string stem = System.IO.Path.GetFileNameWithoutExtension(leaf);
        if (String.IsNullOrEmpty(stem)) stem = "package";
        string invalid = "/\\:*?\"<>|";
        StringBuilder clean = new StringBuilder(stem.Length);
        foreach (char c in stem)
        {
            bool bad = c < 32 || invalid.IndexOf(c) >= 0;
            clean.Append(bad ? '_' : c);
        }
        string value = clean.ToString().Trim().TrimEnd('.');
        if (value.Length == 0 || value == "." || value == "..") value = "package";
        if (value.Length > 96) value = value.Substring(0, 96).TrimEnd('.');
        if (value.Length == 0) value = "package";
        string upper = value.ToUpperInvariant();
        if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL") return "_" + value;
        if (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && upper[3] >= '0' && upper[3] <= '9') return "_" + value;
        return value;
    }

    static string JsonQuote(string value)
    {
        if (value == null) return "\"\"";
        StringBuilder text = new StringBuilder(value.Length + 2);
        text.Append('"');
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c == '\b') text.Append("\\b");
            else if (c == '\f') text.Append("\\f");
            else if (c == '\n') text.Append("\\n");
            else if (c == '\r') text.Append("\\r");
            else if (c == '\t') text.Append("\\t");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        text.Append('"');
        return text.ToString();
    }

    static string SafeMemberSegment(string segment, string what)
    {
        if (String.IsNullOrEmpty(segment)) throw new InvalidDataException("Unsafe " + what + ": an empty path segment.");
        if (segment == "." || segment == "..") throw new InvalidDataException("Unsafe " + what + ": " + segment);
        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder text = new StringBuilder(segment.Length);
        foreach (char character in segment)
        {
            bool bad = character < 32 || character == '/' || character == '\\' || character == ':' || character == '*'
                || character == '?' || character == '"' || character == '<' || character == '>' || character == '|';
            if (!bad)
                foreach (char blocked in invalid) if (character == blocked) { bad = true; break; }
            text.Append(bad ? '_' : character);
        }
        string clean = text.ToString().Trim();
        while (clean.EndsWith(".", StringComparison.Ordinal)) clean = clean.Substring(0, clean.Length - 1);
        if (clean.Length == 0 || clean == "." || clean == "..") clean = "_";
        string upper = clean.ToUpperInvariant();
        string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        foreach (string word in reserved) if (upper == word || upper.StartsWith(word + ".", StringComparison.Ordinal)) clean = "_" + clean;
        if (clean.Length > 110)
        {
            string extension = Path.GetExtension(clean);
            if (extension.Length > 16) extension = "";
            clean = clean.Substring(0, 110 - extension.Length) + extension;
        }
        return DqixExportRules.Name(clean, what);
    }

    static string SafeZipPath(string name, int index, out string displayName)
    {
        string raw = name;
        if (String.IsNullOrEmpty(raw))
        {
            raw = index.ToString("D4", CultureInfo.InvariantCulture) + ".bin";
            displayName = "#" + index.ToString(CultureInfo.InvariantCulture);
        }
        else displayName = raw;
        raw = raw.Replace('\\', '/');
        string[] parts = raw.Split(new char[] { '/' }, StringSplitOptions.None);
        List<string> clean = new List<string>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..")
                throw new InvalidDataException("Unsafe package member name: " + (name ?? String.Empty));
            clean.Add(SafeMemberSegment(parts[i], "ZIP member name"));
        }
        return String.Join("/", clean.ToArray());
    }

    static string UniqueZipPath(string basePath, HashSet<string> used, out bool changed)
    {
        changed = false;
        if (used.Add(basePath)) return basePath;
        changed = true;
        int slash = basePath.LastIndexOf('/');
        string directory = slash >= 0 ? basePath.Substring(0, slash + 1) : "";
        string leaf = slash >= 0 ? basePath.Substring(slash + 1) : basePath;
        string extension = System.IO.Path.GetExtension(leaf);
        string stem = extension.Length > 0 ? leaf.Substring(0, leaf.Length - extension.Length) : leaf;
        for (int n = 2; n < 100000; n++)
        {
            string candidate = directory + stem + "-" + n.ToString(CultureInfo.InvariantCulture) + extension;
            if (used.Add(candidate)) return candidate;
        }
        throw new InvalidDataException("Two package members share the name \"" + basePath + "\" and could not be given unique ZIP paths.");
    }

    static PreparedMember Prepare(int index, string originalName, byte[] data, long storedBytes, long storedOffset, int compressionType, string compression, bool decodedFromLz10, HashSet<string> used)
    {
        if (data == null) throw new InvalidDataException("Package member " + index.ToString(CultureInfo.InvariantCulture) + " has no data.");
        string display;
        string basePath = SafeZipPath(originalName, index, out display);
        bool renamed;
        string zipPath = UniqueZipPath(basePath, used, out renamed);
        PreparedMember member = new PreparedMember();
        member.Index = index;
        member.OriginalName = originalName ?? "";
        member.ZipPath = zipPath;
        member.Data = data;
        member.StoredBytes = storedBytes;
        member.DecodedBytes = data.Length;
        member.StoredOffset = storedOffset;
        member.CompressionType = compressionType;
        member.Compression = compression;
        member.DecodedFromLz10 = decodedFromLz10;
        member.RenamedForCollision = renamed;
        member.Sha256 = DqixGpcVerifier.Hash(data);
        return member;
    }

    static string BuildManifest(string containerKind, string wrapper, DqixPackageZipSource source, string displayName, string sourcePath, string sourceSha, long sourceBytes, IList<PreparedMember> members)
    {
        DqixPackageZipSource meta = source ?? new DqixPackageZipSource();
        long total = 0;
        for (int i = 0; i < members.Count; i++) total += members[i].DecodedBytes;
        StringBuilder json = new StringBuilder();
        json.Append("{\"schemaVersion\":1,\"kind\":\"dqix-package-zip\"");
        json.Append(",\"containerKind\":").Append(JsonQuote(containerKind));
        json.Append(",\"wrapper\":").Append(JsonQuote(wrapper ?? ""));
        json.Append(",\"source\":{");
        json.Append("\"resourceId\":").Append(JsonQuote(meta.ResourceId));
        json.Append(",\"originalPath\":").Append(JsonQuote(meta.OriginalPath));
        json.Append(",\"inventoryFormat\":").Append(JsonQuote(meta.Format));
        json.Append(",\"layer\":").Append(JsonQuote(meta.Layer));
        json.Append(",\"inventoryOffset\":").Append(meta.Offset.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"inventorySizeBytes\":").Append(meta.SizeBytes.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"displayName\":").Append(JsonQuote(displayName));
        json.Append(",\"sourcePath\":").Append(JsonQuote(sourcePath));
        json.Append(",\"sizeBytes\":").Append(sourceBytes.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"sha256\":").Append(JsonQuote(sourceSha));
        json.Append("}");
        json.Append(",\"memberCount\":").Append(members.Count.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"totalMemberBytes\":").Append(total.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"members\":[");
        for (int i = 0; i < members.Count; i++)
        {
            PreparedMember m = members[i];
            if (i > 0) json.Append(',');
            json.Append("{\"index\":").Append(m.Index.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"originalName\":").Append(JsonQuote(m.OriginalName));
            json.Append(",\"zipPath\":").Append(JsonQuote(m.ZipPath));
            json.Append(",\"storedBytes\":").Append(m.StoredBytes.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"decodedBytes\":").Append(m.DecodedBytes.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"storedOffset\":").Append(m.StoredOffset.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"compressionType\":").Append(m.CompressionType.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"compression\":").Append(JsonQuote(m.Compression));
            json.Append(",\"decodedFromLz10\":").Append(m.DecodedFromLz10 ? "true" : "false");
            json.Append(",\"renamedForCollision\":").Append(m.RenamedForCollision ? "true" : "false");
            json.Append(",\"sha256\":").Append(JsonQuote(m.Sha256));
            json.Append("}");
        }
        json.Append("],\"note\":");
        json.Append(JsonQuote("Members are written with the bytes the existing readers verified: GPC2 and LZ10 members are decoded, stored members are kept as stored. The original package copy and raw member exports stay separate."));
        json.Append('}');
        return json.ToString();
    }

    static void WriteU16(Stream stream, int value)
    {
        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)((value >> 8) & 0xFF));
    }

    static void WriteU32(Stream stream, uint value)
    {
        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)((value >> 8) & 0xFF));
        stream.WriteByte((byte)((value >> 16) & 0xFF));
        stream.WriteByte((byte)((value >> 24) & 0xFF));
    }

    static string FileSha256(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.SequentialScan))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static DqixPackageZipResult WriteZip(string containerKind, string wrapper, DqixPackageZipSource source, string displayName, string sourcePath, string sourceSha, long sourceBytes, IList<PreparedMember> members, string destinationPath)
    {
        if (members == null) throw new ArgumentNullException("members");
        if (members.Count > MaxZipMembers) throw new InvalidDataException("Package ZIP member count " + members.Count + " exceeds " + MaxZipMembers + ".");
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination ZIP path is required.", "destinationPath");
        string full = System.IO.Path.GetFullPath(destinationPath);
        DqixExportRules.RequireLocal(full, "package ZIP file");
        string folder = System.IO.Path.GetDirectoryName(full);
        if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            throw new DirectoryNotFoundException("The package ZIP destination folder must already exist: " + (folder ?? String.Empty));
        DqixExportRules.RequireNewFile(full, "package ZIP file name");

        string manifest = BuildManifest(containerKind, wrapper, source, displayName, sourcePath, sourceSha, sourceBytes, members);
        List<ZipEntry> entries = new List<ZipEntry>();
        ZipEntry manifestEntry = new ZipEntry();
        manifestEntry.Name = "manifest.json";
        manifestEntry.Data = new UTF8Encoding(false).GetBytes(manifest);
        entries.Add(manifestEntry);
        long memberBytes = 0;
        for (int i = 0; i < members.Count; i++)
        {
            ZipEntry entry = new ZipEntry();
            entry.Name = members[i].ZipPath;
            entry.Data = members[i].Data;
            entries.Add(entry);
            memberBytes += members[i].DecodedBytes;
        }

        string temp = full + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                List<CentralRecord> central = new List<CentralRecord>();
                for (int i = 0; i < entries.Count; i++)
                {
                    ZipEntry entry = entries[i];
                    if (entry.Data.LongLength > UInt32.MaxValue) throw new InvalidDataException("ZIP entry \"" + entry.Name + "\" exceeds the 4 GB ZIP limit.");
                    byte[] nameBytes = Encoding.UTF8.GetBytes(entry.Name);
                    if (nameBytes.Length > UInt16.MaxValue) throw new InvalidDataException("ZIP entry name is too long: " + entry.Name);
                    uint crc = Crc32(entry.Data);
                    uint size = (uint)entry.Data.Length;
                    long localOffset = stream.Position;
                    if (localOffset > UInt32.MaxValue) throw new InvalidDataException("Package ZIP exceeds the 4 GB ZIP limit.");
                    WriteU32(stream, 0x04034b50u);
                    WriteU16(stream, 20);
                    WriteU16(stream, 0x0800);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0x0021);
                    WriteU32(stream, crc);
                    WriteU32(stream, size);
                    WriteU32(stream, size);
                    WriteU16(stream, nameBytes.Length);
                    WriteU16(stream, 0);
                    stream.Write(nameBytes, 0, nameBytes.Length);
                    stream.Write(entry.Data, 0, entry.Data.Length);
                    CentralRecord record = new CentralRecord();
                    record.Name = nameBytes; record.Crc = crc; record.Size = size; record.Offset = localOffset;
                    central.Add(record);
                }
                long centralStart = stream.Position;
                if (centralStart > UInt32.MaxValue) throw new InvalidDataException("Package ZIP exceeds the 4 GB ZIP limit.");
                for (int i = 0; i < central.Count; i++)
                {
                    CentralRecord record = central[i];
                    WriteU32(stream, 0x02014b50u);
                    WriteU16(stream, 20);
                    WriteU16(stream, 20);
                    WriteU16(stream, 0x0800);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0x0021);
                    WriteU32(stream, record.Crc);
                    WriteU32(stream, record.Size);
                    WriteU32(stream, record.Size);
                    WriteU16(stream, record.Name.Length);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0);
                    WriteU16(stream, 0);
                    WriteU32(stream, 0);
                    WriteU32(stream, (uint)record.Offset);
                    stream.Write(record.Name, 0, record.Name.Length);
                }
                long centralSize = stream.Position - centralStart;
                if (centralSize > UInt32.MaxValue) throw new InvalidDataException("Package ZIP central directory exceeds the 4 GB ZIP limit.");
                WriteU32(stream, 0x06054b50u);
                WriteU16(stream, 0);
                WriteU16(stream, 0);
                WriteU16(stream, central.Count);
                WriteU16(stream, central.Count);
                WriteU32(stream, (uint)centralSize);
                WriteU32(stream, (uint)centralStart);
                WriteU16(stream, 0);
            }
            if (File.Exists(full)) throw new IOException("The package ZIP destination already exists: " + full);
            File.Move(temp, full);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            throw;
        }
        string zipHash = FileSha256(full);
        long zipBytes = new FileInfo(full).Length;
        return new DqixPackageZipResult(full, zipHash, zipBytes, members.Count, memberBytes, containerKind, wrapper);
    }

    static string ZeroMemberMessage(byte[] bytes, string format, DqixPackageZipSource source)
    {
        string text = format + " package has 0 members and no member files to package (format id " + format;
        if (source != null && source.Offset >= 0) text += "; inventory offset " + source.Offset.ToString(CultureInfo.InvariantCulture);
        text += "; header bytes " + HeaderHex(bytes, 16) + "). Only the raw package header exists; raw export is unchanged.";
        return text;
    }

    static void CheckSource(string sourceSha, DqixPackageZipSource source)
    {
        if (source != null && !String.IsNullOrEmpty(source.ExpectedSha256)
            && !String.Equals(source.ExpectedSha256, sourceSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package source SHA-256 " + sourceSha + " differs from the inventory SHA-256 " + source.ExpectedSha256 + ".");
    }

    public static DqixPackageZipResult WritePackage(DqixPackage package, DqixPackageZipSource source, string destinationPath)
    {
        if (package == null) throw new ArgumentNullException("package");
        string format = String.IsNullOrEmpty(package.Signature) ? "GPC2" : package.Signature;
        if (package.MemberCount == 0) throw new InvalidDataException(format + " package has 0 members and no member files to package (format id " + format + "; header bytes " + package.SourceHeaderHex + ").");
        CheckSource(package.SHA256, source);
        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        used.Add("manifest.json");
        List<PreparedMember> members = new List<PreparedMember>();
        for (int i = 0; i < package.Members.Count; i++)
        {
            DqixGpcVerifier.Member member = package.Members[i];
            string compression = member.CompressionType < 0 ? "stored" : "method-" + member.CompressionType.ToString(CultureInfo.InvariantCulture);
            members.Add(Prepare(member.Index, member.Name, member.Data, member.StoredLength, member.Offset, member.CompressionType, compression, false, used));
        }
        string display = String.IsNullOrEmpty(package.Path) ? (source != null ? source.OriginalPath : "package") : System.IO.Path.GetFileName(package.Path);
        string sourcePath = String.IsNullOrEmpty(package.Path) ? (source != null ? source.OriginalPath : "") : package.Path;
        return WriteZip(format, "", source, display, sourcePath, package.SHA256, package.FileBytes, members, destinationPath);
    }

}
