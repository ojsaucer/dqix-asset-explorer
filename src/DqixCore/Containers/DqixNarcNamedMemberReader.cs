using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public sealed class DqixNarcNamedMember
{
    public int Index;
    public string Name;
    public byte[] Bytes;
}

/// <summary>Reads NARC file names from BTNF and binds them to BTAF members by their stored file id.</summary>
public static class DqixNarcNamedMemberReader
{
    static DqixNarcNamedMemberReader() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }

    public static List<DqixNarcNamedMember> Read(byte[] bytes)
    {
        List<DqixAssetContainers.Member> raw = DqixAssetContainers.ReadNarc(bytes);
        var names = new Dictionary<int, string>();
        int cursor = U16(bytes, 12), blocks = U16(bytes, 14);
        for (int i = 0; i < blocks; i++)
        {
            Need(cursor <= bytes.Length - 8, "NARC block header leaves the stored container.");
            int size = U32(bytes, cursor + 4);
            Need(size >= 8 && size <= bytes.Length - cursor, "NARC block has an invalid length.");
            if (Encoding.ASCII.GetString(bytes, cursor, 4) == "BTNF")
            {
                int start = cursor + 8, end = cursor + size;
                Need(end - start >= 8, "NARC name table is truncated.");
                if (U32(bytes, start) != 4) ReadNames(bytes, start, end, names);
            }
            cursor += size;
        }
        var result = new List<DqixNarcNamedMember>(raw.Count);
        foreach (DqixAssetContainers.Member member in raw)
        {
            names.TryGetValue(member.Index, out string name);
            result.Add(new DqixNarcNamedMember { Index = member.Index, Name = name, Bytes = member.Data });
        }
        return result;
    }

    static void ReadNames(byte[] bytes, int start, int end, Dictionary<int, string> names)
    {
        int directories = U16(bytes, start + 6);
        Need(directories > 0 && directories <= 4096, "NARC name directory count is outside the supported range.");
        Walk(bytes, start, end, 0, directories, "", names, new HashSet<int>(), 0);
    }

    static void Walk(byte[] bytes, int start, int end, int directory, int directories, string prefix,
        Dictionary<int, string> names, HashSet<int> seen, int depth)
    {
        Need(depth <= 64 && directory >= 0 && directory < directories && seen.Add(directory), "NARC name directory graph is invalid.");
        int entry = start + directory * 8;
        Need(entry >= start && entry <= end - 8, "NARC directory entry leaves its name block.");
        int position = start + U32(bytes, entry), file = U16(bytes, entry + 4);
        Need(position >= start + directories * 8 && position < end, "NARC name records leave their name block.");
        while (true)
        {
            Need(position < end, "NARC name table has no directory terminator.");
            int tag = bytes[position++];
            if (tag == 0) return;
            int length = tag & 0x7f;
            Need(length > 0 && position <= end - length, "NARC member name is truncated.");
            string name = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes, position, length);
            position += length;
            Need(name.IndexOf('/') < 0 && name.IndexOf('\\') < 0, "NARC member name contains a path separator.");
            string relative = prefix + name;
            if ((tag & 0x80) != 0)
            {
                Need(position <= end - 2, "NARC subdirectory link is truncated.");
                Walk(bytes, start, end, U16(bytes, position) - 0xf000, directories, relative + "/", names, seen, depth + 1);
                position += 2;
            }
            else
            {
                Need(!names.ContainsKey(file), "NARC file id is named more than once.");
                names.Add(file++, relative);
            }
        }
    }

    static void Need(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
    static int U16(byte[] bytes, int position) { Need(position >= 0 && position <= bytes.Length - 2, "NARC field is truncated."); return bytes[position] | bytes[position + 1] << 8; }
    static int U32(byte[] bytes, int position) { Need(position >= 0 && position <= bytes.Length - 4, "NARC field is truncated."); return bytes[position] | bytes[position + 1] << 8 | bytes[position + 2] << 16 | bytes[position + 3] << 24; }
}
