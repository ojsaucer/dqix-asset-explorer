using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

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
