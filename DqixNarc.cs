using System;
using System.Collections.Generic;
using System.Text;

// A NARC container reader. The layout is the published one: stamp, byte order 0xFFFE, version 0x0100,
// whole-file size, header size 0x10, three chunks, then BTAF, BTNF and GMIF. Every FAT entry is
// 8 bytes and every offset is bounded against the file it came from, so a damaged file is refused by
// name instead of returning a short list.
public sealed class NarcMember
{
    public string Name;
    // Start is relative to the GMIF image; Offset is absolute in the file. Coverage needs the absolute
    // value because it copies the member straight out of the archive bytes.
    public int Start, Offset, Length;
    public byte[] Data;
}

public sealed class NarcFile
{
    public int Count;
    public List<NarcMember> Members = new List<NarcMember>();
    public string Error;
}

public static class NarcReader
{
    static int U16(byte[] b, int p)
    {
        if (p < 0 || p + 2 > b.Length) throw new InvalidOperationException("read past " + b.Length + " at " + p);
        return b[p] | (b[p + 1] << 8);
    }
    static uint U32(byte[] b, int p)
    {
        if (p < 0 || p + 4 > b.Length) throw new InvalidOperationException("read past " + b.Length + " at " + p);
        return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24));
    }
    static string Stamp(byte[] b, int p)
    {
        return Encoding.ASCII.GetString(b, p, 4);
    }
    public static bool IsNarc(byte[] b)
    {
        return b != null && b.Length >= 0x20 && Stamp(b, 0) == "NARC";
    }

    // Names are optional in a NARC (Pokemon DP ships none). A name table that does not parse cleanly
    // leaves the names empty and the caller uses "member<index>" instead of inventing a name.
    public static NarcFile Read(byte[] b)
    {
        NarcFile file = new NarcFile();
        try
        {
            if (!IsNarc(b)) throw new InvalidOperationException("no NARC stamp");
            if (U16(b, 4) != 0xFFFE) throw new InvalidOperationException("byte order " + U16(b, 4).ToString("X4"));
            if (U16(b, 6) != 0x0100) throw new InvalidOperationException("version " + U16(b, 6).ToString("X4"));
            if (U32(b, 8) != (uint)b.Length) throw new InvalidOperationException("declared " + U32(b, 8) + " != " + b.Length);
            if (U16(b, 12) != 0x10) throw new InvalidOperationException("header size " + U16(b, 12));
            if (U16(b, 14) != 3) throw new InvalidOperationException("chunk count " + U16(b, 14));

            int btaf = 0x10;
            if (Stamp(b, btaf) != "BTAF") throw new InvalidOperationException("no BTAF");
            int btafSize = (int)U32(b, btaf + 4);
            int count = U16(b, btaf + 8);
            if (count < 0 || count > 65535) throw new InvalidOperationException("file count " + count);
            if (btaf + btafSize > b.Length) throw new InvalidOperationException("BTAF size");

            int fntb = btaf + btafSize;
            if (Stamp(b, fntb) != "BTNF") throw new InvalidOperationException("no BTNF");
            int fntbSize = (int)U32(b, fntb + 4);
            int gmif = fntb + fntbSize;
            if (Stamp(b, gmif) != "GMIF") throw new InvalidOperationException("no GMIF");
            int gmifSize = (int)U32(b, gmif + 4);
            int data = gmif + 8;
            if (data + gmifSize - 8 > b.Length) throw new InvalidOperationException("GMIF size");

            // Names are optional and their table is a tree that this reader does not need: a member is
            // identified by its index and its bytes. Nothing is guessed from a name.
            string[] names = null;
            for (int i = 0; i < count; i++)
            {
                int rec = btaf + 0x0C + i * 8;
                int start = (int)U32(b, rec);
                int end = (int)U32(b, rec + 4);
                if (start < 0 || end < start || data + end > b.Length) throw new InvalidOperationException("FAT entry " + i);
                int length = end - start;
                byte[] copy = new byte[length];
                Array.Copy(b, data + start, copy, 0, length);
                NarcMember member = new NarcMember();
                member.Name = names != null && names[i] != null ? names[i] : "member" + i;
                member.Start = start;
                member.Offset = data + start;
                member.Length = length;
                member.Data = copy;
                file.Members.Add(member);
            }
            file.Count = count;
        }
        catch (Exception error) { file.Error = error.Message; }
        return file;
    }
}
