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
    // The stored name bytes, so a reader can keep the name's identity instead of rebuilding it. A name
    // inside a subdirectory is joined with '/' by this reader, and the bytes follow that spelling.
    public byte[] NameBytes;
    // Start is relative to the GMIF image; Offset is absolute in the file. Coverage needs the absolute
    // value because it copies the member straight out of the archive bytes.
    public int Start, Offset, Length;
    // The FAT record this member came from, so the row reports a record offset like a PAC row does.
    public int RecordOffset;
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
    // The name table is a tree of directories: every directory holds a name list and the indexes of
    // the members it names. A subdirectory entry names a child directory instead of a member.
    static string[] Names(byte[] b, int fnt, int size, int count)
    {
        string[] names = new string[count];
        try
        {
            if (size <= 16 || U32(b, fnt + 8) == 0) return names;
            int start = fnt + 8, limit = fnt + size, dirs = U16(b, fnt + 14);
            if (dirs <= 0 || dirs > 4096 || dirs * 8 > size - 8) return names;
            Walk(b, start, limit, 0, "", dirs, names, new HashSet<int>());
        }
        catch (Exception)
        {
            for (int i = 0; i < names.Length; i++) names[i] = null;
        }
        return names;
    }
    static void Walk(byte[] b, int start, int limit, int dir, string prefix, int dirs,
        string[] names, HashSet<int> visited)
    {
        if (dir < 0 || dir >= dirs || !visited.Add(dir)) throw new InvalidOperationException("directory " + dir);
        int p = start + (int)U32(b, start + dir * 8), id = U16(b, start + dir * 8 + 4);
        if (p < start + dirs * 8 || p >= limit) throw new InvalidOperationException("directory offset");
        while (true)
        {
            if (p >= limit) throw new InvalidOperationException("name truncation");
            int tag = b[p++];
            if (tag == 0) return;
            int length = tag & 127;
            if (length == 0 || p + length > limit) throw new InvalidOperationException("name length");
            string name = prefix + Encoding.ASCII.GetString(b, p, length); p += length;
            if ((tag & 128) != 0)
            {
                if (p + 2 > limit) throw new InvalidOperationException("subdirectory");
                int child = U16(b, p) - 0xF000; p += 2;
                // A nested name is joined with '/' so one ancestry separator serves both the tree and
                // the catalogue reader.
                Walk(b, start, limit, child, name + "/", dirs, names, visited);
            }
            else
            {
                if (id >= names.Length) throw new InvalidOperationException("file id " + id);
                names[id++] = name;
            }
        }
    }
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

            // Names are optional. A table that does not parse cleanly leaves every name empty and the
            // caller uses member<index>; nothing is guessed from a damaged table.
            string[] names = Names(b, fntb, fntbSize, count);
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
                member.NameBytes = Encoding.ASCII.GetBytes(member.Name);
                member.Start = start;
                member.Offset = data + start;
                member.Length = length;
                member.RecordOffset = rec;
                member.Data = copy;
                file.Members.Add(member);
            }
            file.Count = count;
        }
        catch (Exception error) { file.Error = error.Message; }
        return file;
    }
}
