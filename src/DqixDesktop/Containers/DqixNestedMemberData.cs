using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public sealed class DqixRelationMemberData
{
    public string RelationPath;
    public string SourceRomPath;
    public string ParentRelationPath;
    public string MemberName;
    public string Layout;
    public string OffsetLayer;
    public string Reason;
    public long? RomOffset;
    public long ContainerOffset = -1;
    public int StoredLength;
    public byte[] StoredBytes;
    public byte[] DecodedBytes;
    public string StoredSha256;
    public string DecodedSha256;
}

/// <summary>
/// Reads one verified semantic relation directly from the read-only ROM using DqixRomImport and
/// the existing NARC/GPC/PAC/container readers. A layered result has an offset only in the named
/// decoded byte layer; it never projects that offset onto unrelated compressed ROM bytes.
/// </summary>
public static class DqixNestedMemberDataReader
{
    sealed class Request
    {
        public string Original;
        public string RomFilePath;
        public string[] Members;
    }

    sealed class DirectMember
    {
        public int Index;
        public long Offset;
        public int StoredLength;
        public string Name;
        public byte[] StoredBytes;
        public byte[] DecodedBytes;
    }

    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    public static DqixRelationMemberData ReadRelationFromRom(string romPath, string semanticRelativePath)
    {
        List<DqixRelationMemberData> results = ReadRelationsFromRom(romPath, new[] { semanticRelativePath });
        return results[0];
    }

    public static List<DqixRelationMemberData> ReadRelationsFromRom(string romPath, IEnumerable<string> semanticRelativePaths)
    {
        if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.", "romPath");
        if (semanticRelativePaths == null) throw new ArgumentNullException("semanticRelativePaths");
        List<Request> requests = new List<Request>();
        HashSet<string> romFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in semanticRelativePaths)
        {
            Request request = Parse(path);
            requests.Add(request);
            romFiles.Add(request.RomFilePath);
        }
        if (requests.Count == 0) return new List<DqixRelationMemberData>();
        Dictionary<string, DqixRomFileRange> sources = DqixRomImport.ReadNamedFiles(romPath, romFiles);
        List<DqixRelationMemberData> result = new List<DqixRelationMemberData>(requests.Count);
        foreach (Request request in requests)
        {
            DqixRomFileRange source;
            if (!sources.TryGetValue(request.RomFilePath, out source))
            {
                result.Add(Unavailable(request, "The named outer file is not present in the NDS FNT/FAT."));
                continue;
            }
            try { result.Add(ReadContainerRelation(source.Bytes, source.Offset, source.Path, request)); }
            catch (Exception error)
            {
                result.Add(Unavailable(request, error.GetBaseException().Message));
            }
        }
        return result;
    }

    // Kept public for ROM-free contract tests and for callers that already read the outer file with
    // the NDS reader. sourceOffset is the verified FAT start of sourceBytes in the ROM.
    public static DqixRelationMemberData ReadContainerRelation(byte[] sourceBytes, long sourceOffset,
        string sourceName, string semanticRelativePath)
    {
        Request request = Parse(semanticRelativePath);
        if (sourceBytes == null) return Unavailable(request, "The outer file has no bytes.");
        if (sourceOffset < 0) return Unavailable(request, "The outer file has no proven ROM byte offset.");
        return ReadContainerRelation(sourceBytes, sourceOffset, sourceName, request);
    }

    static DqixRelationMemberData ReadContainerRelation(byte[] sourceBytes, long sourceOffset,
        string sourceName, Request request)
    {
        if (request.Members.Length == 0) return Unavailable(request, "The relation path names an outer file, not a member.");
        byte[] currentBytes = sourceBytes;
        long currentRomBase = sourceOffset;
        string currentLayer = "ROM file " + sourceName;
        for (int i = 0; i < request.Members.Length; i++)
        {
            bool wrapperDecoded;
            string wrapperLayer;
            List<DirectMember> members = ReadDirectMembers(currentBytes, currentLayer, out wrapperDecoded, out wrapperLayer);
            if (wrapperDecoded)
            {
                currentBytes = Unwrap(currentBytes);
                currentRomBase = -1;
                currentLayer = wrapperLayer;
                members = ReadDirectMembers(currentBytes, currentLayer, out wrapperDecoded, out wrapperLayer);
                if (wrapperDecoded) throw new InvalidDataException("Nested wrapper decoding exceeded the supported single layer.");
            }

            string wanted = request.Members[i];
            List<DirectMember> hits = new List<DirectMember>();
            int numericIndex = -1;
            bool indexForm = wanted.Length > 1 && wanted[0] == '#' && Int32.TryParse(wanted.Substring(1), out numericIndex);
            foreach (DirectMember member in members)
            {
                if (indexForm ? member.Index == numericIndex && String.IsNullOrEmpty(member.Name)
                    : String.Equals(member.Name, wanted, StringComparison.Ordinal)) hits.Add(member);
            }
            if (hits.Count != 1)
                return Unavailable(request, hits.Count == 0
                    ? "The exact stored member name is absent from " + currentLayer + "."
                    : "The exact stored member name is duplicated in " + currentLayer + "; refusing an ambiguous relation.");

            DirectMember selected = hits[0];
            if (selected.StoredLength != selected.StoredBytes.Length)
                throw new InvalidDataException("Container reader returned a stored range whose byte count differs from its length.");
            bool final = i == request.Members.Length - 1;
            if (final)
            {
                bool plain = currentRomBase >= 0;
                return new DqixRelationMemberData
                {
                    RelationPath = request.Original,
                    SourceRomPath = request.RomFilePath,
                    ParentRelationPath = ParentPath(request.Original),
                    MemberName = wanted,
                    Layout = plain ? "plain-range" : "layered",
                    OffsetLayer = plain ? "ROM" : currentLayer,
                    Reason = plain ? "The member's stored range is contiguous in the original ROM container chain."
                        : "The member offset is relative to " + currentLayer + "; an ancestor was packed or decompressed, so no plain ROM range can represent this member.",
                    RomOffset = plain ? (long?)(currentRomBase + selected.Offset) : null,
                    ContainerOffset = selected.Offset,
                    StoredLength = selected.StoredLength,
                    StoredBytes = selected.StoredBytes,
                    DecodedBytes = selected.DecodedBytes,
                    StoredSha256 = Hash(selected.StoredBytes),
                    DecodedSha256 = Hash(selected.DecodedBytes)
                };
            }

            bool unchanged = Equal(selected.StoredBytes, selected.DecodedBytes);
            if (!unchanged)
            {
                currentRomBase = -1;
                currentLayer = "decoded stream of member " + selected.Name + " in " + currentLayer;
            }
            else if (currentRomBase >= 0)
            {
                currentRomBase += selected.Offset;
                currentLayer = request.Original.Substring(0, request.Original.IndexOf('!')) + "!" +
                    String.Join("!", request.Members, 0, i + 1);
            }
            currentBytes = selected.DecodedBytes;
            if (currentBytes == null) throw new InvalidDataException("A verified intermediate member has no decoded bytes.");
        }
        return Unavailable(request, "No final member was selected.");
    }

    static List<DirectMember> ReadDirectMembers(byte[] bytes, string source, out bool wrapperDecoded, out string wrapperLayer)
    {
        wrapperDecoded = false;
        wrapperLayer = source;
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature != "NARC" && signature != "GPC1" && signature != "GPC2")
        {
            byte[] decoded = null;
            if (bytes.Length > 0 && (bytes[0] == 0x10 || bytes[0] == 0x11))
            {
                decoded = DqixLzDecompressor.Decompress(bytes);
            }
            else
            {
                try
                {
                    DqixGpcVerifier.Decoded candidate = DqixGpcVerifier.Decode(bytes);
                    string inner = DqixAssetContainers.Signature(candidate.Data);
                    if (inner == "NARC" || inner == "GPC1" || inner == "GPC2") decoded = candidate.Data;
                }
                catch (InvalidDataException) { }
            }
            if (decoded != null)
            {
                wrapperDecoded = true;
                wrapperLayer = "decoded wrapper stream from " + source;
                return new List<DirectMember>();
            }
        }

        List<DirectMember> result = new List<DirectMember>();
        if (signature == "GPC1" || signature == "GPC2")
        {
            DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
            foreach (DqixGpcVerifier.Member member in archive.Members)
            {
                byte[] stored = Slice(bytes, member.Offset, member.StoredLength);
                result.Add(new DirectMember { Index = member.Index, Name = member.Name, Offset = member.Offset,
                    StoredLength = member.StoredLength, StoredBytes = stored, DecodedBytes = member.Data });
            }
            return result;
        }

        DqixArchiveView view = DqixArchiveView.Read(bytes, source);
        foreach (DqixArchiveMember member in view.MemberList)
        {
            byte[] stored = Slice(bytes, member.Offset, member.Length);
            result.Add(new DirectMember { Index = member.Index, Name = member.Named ? member.Name : null,
                Offset = member.Offset, StoredLength = member.Length, StoredBytes = stored, DecodedBytes = member.Data });
        }
        return result;
    }

    static byte[] Unwrap(byte[] bytes)
    {
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature == "NARC" || signature == "GPC1" || signature == "GPC2") return bytes;
        if (bytes.Length > 0 && (bytes[0] == 0x10 || bytes[0] == 0x11))
        {
            byte[] decoded = DqixLzDecompressor.Decompress(bytes);
            string inner = DqixAssetContainers.Signature(decoded);
            if (inner == "NARC" || inner == "GPC1" || inner == "GPC2") return decoded;
        }
        DqixGpcVerifier.Decoded prefixed = DqixGpcVerifier.Decode(bytes);
        string prefixSignature = DqixAssetContainers.Signature(prefixed.Data);
        if (prefixSignature == "NARC" || prefixSignature == "GPC1" || prefixSignature == "GPC2") return prefixed.Data;
        throw new InvalidDataException("Wrapper did not decode to a supported container.");
    }

    static Request Parse(string path)
    {
        Request request = new Request { Original = path ?? "" };
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A semantic relation path is required.", "path");
        string normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("UNPACKED/", StringComparison.OrdinalIgnoreCase)) normalized = normalized.Substring(9);
        if (normalized.StartsWith("data/", StringComparison.OrdinalIgnoreCase)) normalized = normalized.Substring(5);
        string[] parts = normalized.Split(new[] { '!' }, StringSplitOptions.None);
        if (parts.Length < 2 || String.IsNullOrWhiteSpace(parts[0])) throw new ArgumentException("A nested relation path must contain an outer NDS file and at least one exact member name.", "path");
        for (int i = 0; i < parts.Length; i++)
            if (String.IsNullOrWhiteSpace(parts[i]) || parts[i] == "." || parts[i] == "..") throw new ArgumentException("A relation path contains an empty or unsafe segment.", "path");
        request.RomFilePath = parts[0].Replace('/', '\\');
        request.Members = new string[parts.Length - 1];
        Array.Copy(parts, 1, request.Members, 0, request.Members.Length);
        return request;
    }

    static string ParentPath(string path)
    {
        int index = path.LastIndexOf('!');
        return index < 0 ? "" : path.Substring(0, index);
    }

    static byte[] Slice(byte[] bytes, long offset, int length)
    {
        Need(bytes != null && offset >= 0 && length >= 0 && offset <= bytes.Length - (long)length,
            "Container member range is outside its immediate byte layer.");
        byte[] copy = new byte[length];
        Buffer.BlockCopy(bytes, checked((int)offset), copy, 0, length);
        return copy;
    }

    static bool Equal(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static string Hash(byte[] bytes)
    {
        if (bytes == null) return "";
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static DqixRelationMemberData Unavailable(Request request, string reason)
    {
        return new DqixRelationMemberData
        {
            RelationPath = request == null ? "" : request.Original,
            SourceRomPath = request == null ? "" : request.RomFilePath,
            ParentRelationPath = request == null ? "" : ParentPath(request.Original),
            Layout = "unavailable",
            OffsetLayer = "none",
            Reason = reason ?? "No verified byte range is available."
        };
    }
}
