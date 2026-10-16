using System;
using System.Collections.Generic;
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
