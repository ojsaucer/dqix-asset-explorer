using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public static class DqixAssetContainers
{
    public sealed class Member
    {
        public int Index, Offset, Length;
        public byte[] Data;
    }
    static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(message);
    }
    static int U16(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 2, "Truncated container field.");
        return b[p] | b[p + 1] << 8;
    }
    static int U32(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 4, "Truncated container field.");
        uint n = (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
        Require(n <= Int32.MaxValue, "Container offset exceeds supported size.");
        return (int)n;
    }
    public static string Signature(byte[] b)
    {
        return b.Length >= 4 ? Encoding.ASCII.GetString(b, 0, 4) : "";
    }
    public static string Hash(byte[] b)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
    }
    public static byte[] DecodeLz10(byte[] b)
    {
        Require(b.Length >= 4 && b[0] == 16, "Expected LZ10 header.");
        int length = b[1] | b[2] << 8 | b[3] << 16;
        Require(length > 0 && length <= 128 * 1024 * 1024, "Invalid LZ10 output size.");
        byte[] result = new byte[length];
        int src = 4, dst = 0;
        while (dst < length)
        {
            Require(src < b.Length, "Truncated LZ10 flags.");
            int flags = b[src++];
            for (int bit = 7; bit >= 0 && dst < length; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    Require(src < b.Length, "Truncated LZ10 literal.");
                    result[dst++] = b[src++];
                }
                else
                {
                    Require(src <= b.Length - 2, "Truncated LZ10 backreference.");
                    int a = b[src++], c = b[src++];
                    int distance = ((a & 15) << 8 | c) + 1, count = (a >> 4) + 3;
                    Require(distance <= dst && count <= length - dst, "Invalid LZ10 backreference.");
                    for (int i = 0; i < count; i++) { result[dst] = result[dst - distance]; dst++; }
                }
            }
        }
        return result;
    }
    public static Member FindUniqueNarcMember(byte[] original, byte[] decoded, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Require(original != null && original.Length >= 16 && original.Length <= 32 * 1024 * 1024,
            "Model source container size limit.");
        Require(decoded != null && decoded.Length >= 16 && decoded.Length <= 8 * 1024 * 1024 &&
            Signature(decoded) == "BMD0", "Expected bounded native model payload.");
        Require(Signature(original) == "NARC" && U16(original, 4) == 0xFFFE &&
            U16(original, 6) == 0x100 && U16(original, 12) == 16 &&
            U16(original, 14) >= 2 && U16(original, 14) <= 8,
            "External native resource requires a supported NARC source.");
        List<Member> members = ReadNarc(original);
        Require(members.Count <= 4096, "Model source member limit.");
        Member match = null;
        foreach (Member member in members)
        {
            token.ThrowIfCancellationRequested();
            if (member.Length != decoded.Length) continue;
            bool equal = true;
            for (int i = 0; i < decoded.Length; i++)
            {
                if ((i & 65535) == 0) token.ThrowIfCancellationRequested();
                if (member.Data[i] != decoded[i]) { equal = false; break; }
            }
            if (!equal) continue;
            Require(match == null, "Ambiguous native model: duplicate exact NARC members.");
            match = member;
        }
        Require(match != null, "Native model is not an exact member of its NARC source.");
        return match;
    }
    public static List<Member> ReadNarc(byte[] b)
    {
        Require(Signature(b) == "NARC", "Expected NARC container.");
        Require(U16(b, 4) == 0xFFFE && U32(b, 8) == b.Length, "Invalid NARC header/length.");
        int offset = U16(b, 12), blocks = U16(b, 14);
        Require(offset >= 16 && blocks >= 2, "Invalid NARC block table.");
        int fat = -1, payload = -1, payloadLength = 0, members = 0;
        for (int i = 0; i < blocks; i++)
        {
            Require(offset <= b.Length - 8, "Truncated NARC block.");
            string magic = Encoding.ASCII.GetString(b, offset, 4);
            int size = U32(b, offset + 4);
            Require(size >= 8 && size <= b.Length - offset, "Invalid NARC block size.");
            if (magic == "BTAF")
            {
                Require(fat < 0 && size >= 12, "Duplicate/truncated NARC allocation block.");
                members = U16(b, offset + 8);
                Require(members <= (size - 12) / 8, "Truncated NARC allocation entries.");
                fat = offset + 12;
            }
            if (magic == "GMIF")
            {
                Require(payload < 0, "Duplicate NARC payload.");
                payload = offset + 8; payloadLength = size - 8;
            }
            offset += size;
        }
        Require(offset == b.Length && fat >= 0 && payload >= 0, "Incomplete NARC blocks.");
        List<Member> result = new List<Member>();
        int previousEnd = 0;
        for (int i = 0; i < members; i++)
        {
            int start = U32(b, fat + i * 8), end = U32(b, fat + i * 8 + 4);
            Require(start >= previousEnd && end >= start && end <= payloadLength, "Invalid/overlapping NARC member range.");
            Member member = new Member { Index = i, Offset = payload + start, Length = end - start };
            member.Data = new byte[member.Length];
            Buffer.BlockCopy(b, member.Offset, member.Data, 0, member.Length);
            result.Add(member); previousEnd = end;
        }
        return result;
    }
    // Wires NewDevelopmentLead #4 into the viewer: single-member GP2/GPC
    // extraction with <LG> substitution (decomp ExtractFileFromGP2).
    // Returns owned bytes + decoded size via outSize; throws when absent.
    public static byte[] ExtractGp2Member(byte[] gp2Bytes, string innerFilePath, string languageCode, out int outSize)
    {
        return DqixGp2Extractor.ExtractFileFromGp2(gp2Bytes, innerFilePath, languageCode, out outSize);
    }
}
