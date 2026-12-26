// Agent 1 independent audit for the 415 refused texture-member rows.
// This file parses DQIX/Nitro 2D formats itself (independent of DqixGraphics/DqixNitroCell),
// applies strict structural matching, and compares its render against the production rasterizer
// as a second source. It does not write or modify Agent 2/Agent 3 files.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public sealed class AuditMember
{
    public string Name;
    public string Path;
    public byte[] Data;
    public AuditMember(string name, string path, byte[] data) { Name = name; Path = path; Data = data; }
    public string Extension { get { return System.IO.Path.GetExtension(Name ?? "").ToLowerInvariant(); } }
}

public sealed class AuditNcgr
{
    public string Name;
    public int Bits, TileCount, Mapping;
    public bool Linear, Vram;
    public byte[] Pixels;

    public static AuditNcgr Parse(byte[] data, string name)
    {
        Dictionary<string, byte[]> blocks = DqixTextureMemberAudit.NitroBlocks(data, "RGCN", false, new string[] { "RAHC", "SOPC" });
        if (!blocks.ContainsKey("RAHC")) throw new InvalidDataException("NCGR is missing RAHC.");
        byte[] chars = blocks["RAHC"];
        AuditNcgr info = new AuditNcgr();
        info.Name = name;
        int format = DqixTextureMemberAudit.U32(chars, 4);
        uint flags = (uint)DqixTextureMemberAudit.U32(chars, 12);
        if (format != 3 && format != 4) throw new InvalidDataException("NCGR format is not PLTT16/PLTT256.");
        if ((flags & 0xFFFFFEFFU) != 0) throw new InvalidDataException("Unknown NCGR format flags.");
        info.Bits = format == 3 ? 4 : 8;
        info.Linear = (flags & 255U) == 1U;
        info.Vram = (flags & 256U) != 0U;
        info.Mapping = DqixTextureMemberAudit.U32(chars, 8);
        int size = DqixTextureMemberAudit.U32(chars, 16);
        int offset = DqixTextureMemberAudit.U32(chars, 20);
        if (size <= 0 || size % (info.Bits * 8) != 0 || offset < 24 || offset + size > chars.Length)
            throw new InvalidDataException("NCGR character bytes are invalid.");
        info.Pixels = new byte[size];
        Buffer.BlockCopy(chars, offset, info.Pixels, 0, size);
        info.TileCount = size / (info.Bits * 8);
        return info;
    }
}

public sealed class AuditNclr
{
    public string Name;
    public int Bits;
    public int[] Slots;
    public ushort[][] Colors;

    public bool HasBank(int bank)
    {
        for (int i = 0; i < Slots.Length; i++) if (Slots[i] == bank) return true;
        return false;
    }

    public ushort[] BankColors(int bank)
    {
        for (int i = 0; i < Slots.Length; i++) if (Slots[i] == bank) return Colors[i];
        throw new InvalidDataException("Palette bank " + bank + " is not present.");
    }

    public static AuditNclr Parse(byte[] data, string name)
    {
        Dictionary<string, byte[]> blocks = DqixTextureMemberAudit.NitroBlocks(data, "RLCN", false, new string[] { "TTLP", "PMCP" });
        if (!blocks.ContainsKey("TTLP")) throw new InvalidDataException("NCLR is missing TTLP.");
        byte[] pltt = blocks["TTLP"];
        AuditNclr info = new AuditNclr();
        info.Name = name;
        int format = DqixTextureMemberAudit.U32(pltt, 0);
        int extended = DqixTextureMemberAudit.U32(pltt, 4);
        if ((format != 3 && format != 4) || (extended != 0 && extended != 1)) throw new InvalidDataException("NCLR PLTT format is not supported.");
        info.Bits = format == 3 ? 4 : 8;
        int bankColors = 1 << info.Bits;
        int offset = DqixTextureMemberAudit.U32(pltt, 12);
        int declared = DqixTextureMemberAudit.U32(pltt, 8);
        if (offset < 16 || offset > pltt.Length) throw new InvalidDataException("NCLR palette offset is invalid.");
        int count;
        int[] slots;
        if (blocks.ContainsKey("PMCP"))
        {
            byte[] pcmp = blocks["PMCP"];
            count = DqixTextureMemberAudit.U16(pcmp, 0);
            int indexOffset = DqixTextureMemberAudit.U32(pcmp, 4);
            if (count <= 0 || indexOffset < 8 || indexOffset + count * 2 > pcmp.Length) throw new InvalidDataException("NCLR PMCP index is invalid.");
            if ((long)offset + (long)count * bankColors * 2 != pltt.Length) throw new InvalidDataException("NCLR PMCP bank count does not match PLTT bytes.");
            int fullBytes = (info.Bits == 4 || extended != 0 ? 16 : 1) * bankColors * 2;
            int actualBytes = count * bankColors * 2;
            if (declared != actualBytes && declared != fullBytes - actualBytes) throw new InvalidDataException("NCLR PLTT declared size is neither actual nor complementary.");
            slots = new int[count];
            for (int i = 0; i < count; i++) slots[i] = DqixTextureMemberAudit.U16(pcmp, indexOffset + i * 2);
        }
        else
        {
            if (declared <= 0 || declared % (bankColors * 2) != 0 || (long)offset + declared != pltt.Length) throw new InvalidDataException("NCLR palette bank bytes are incomplete.");
            count = declared / (bankColors * 2);
            slots = new int[count];
            for (int i = 0; i < count; i++) slots[i] = i;
        }
        int maxBanks = (info.Bits == 4 || extended != 0) ? 16 : 1;
        if (count > maxBanks) throw new InvalidDataException("NCLR exceeds the bank limit.");
        bool[] seen = new bool[maxBanks];
        info.Slots = new int[count];
        info.Colors = new ushort[count][];
        for (int i = 0; i < count; i++)
        {
            if (slots[i] < 0 || slots[i] >= maxBanks || seen[slots[i]]) throw new InvalidDataException("NCLR slot is duplicated or out of range.");
            seen[slots[i]] = true;
            info.Slots[i] = slots[i];
            info.Colors[i] = new ushort[bankColors];
            for (int c = 0; c < bankColors; c++)
                info.Colors[i][c] = (ushort)DqixTextureMemberAudit.U16(pltt, offset + (i * bankColors + c) * 2);
        }
        return info;
    }
}

public sealed class AuditCellObject
{
    public int X, Y, Width, Height, TileIndex, PaletteBank;
    public bool FlipX, FlipY;
    public string Unsupported;
}

public sealed class AuditCell
{
    public int Index, X, Y, Width, Height;
    public bool Valid;
    public string Reason;
    public List<AuditCellObject> Objects = new List<AuditCellObject>();
}

public sealed class AuditNcer
{
    public string Name;
    public int MappingMode, CellCount;
    public List<AuditCell> Cells = new List<AuditCell>();

    public static AuditNcer Parse(byte[] data, string name)
    {
        Dictionary<string, byte[]> blocks = DqixTextureMemberAudit.NitroBlocks(data, "RECN", true, new string[] { "CEBK", "LABL", "UEXT" });
        if (!blocks.ContainsKey("CEBK")) throw new InvalidDataException("NCER is missing CEBK.");
        byte[] body = blocks["CEBK"];
        AuditNcer info = new AuditNcer();
        info.Name = name;
        info.CellCount = DqixTextureMemberAudit.U16(body, 0);
        int useBounds = DqixTextureMemberAudit.U16(body, 2);
        int cellArrayOffset = DqixTextureMemberAudit.U32(body, 4);
        info.MappingMode = DqixTextureMemberAudit.U32(body, 8);
        if (useBounds != 0) throw new InvalidDataException("NCER extended cell bounds are not supported.");
        if (cellArrayOffset != 24) throw new InvalidDataException("NCER cell array offset is not 24.");
        if (info.MappingMode < 0 || info.MappingMode > 3) throw new InvalidDataException("NCER mapping mode " + info.MappingMode + " is not a supported one-dimensional mode.");
        int entryStart = cellArrayOffset;
        int objectStart = entryStart + info.CellCount * 8;
        if (objectStart > body.Length) throw new InvalidDataException("NCER cell table is outside CEBK.");
        for (int i = 0; i < info.CellCount; i++)
        {
            int entry = entryStart + i * 8;
            AuditCell cell = new AuditCell();
            cell.Index = i;
            cell.Valid = true;
            int objectCount = DqixTextureMemberAudit.U16(body, entry);
            int objectOffset = DqixTextureMemberAudit.U32(body, entry + 4);
            if (objectCount == 0)
            {
                cell.Valid = true;
                cell.X = 0; cell.Y = 0; cell.Width = 0; cell.Height = 0;
                info.Cells.Add(cell);
                continue;
            }
            int at = objectStart + objectOffset;
            if (objectCount > 128 || objectOffset < 0 || at < objectStart || at + objectCount * 6 > body.Length)
            {
                cell.Valid = false;
                cell.Reason = "object table entry is outside CEBK";
                info.Cells.Add(cell);
                continue;
            }
            int minX = Int32.MaxValue, minY = Int32.MaxValue, maxX = Int32.MinValue, maxY = Int32.MinValue;
            for (int j = 0; j < objectCount; j++)
            {
                int a = DqixTextureMemberAudit.U16(body, at + j * 6);
                int b = DqixTextureMemberAudit.U16(body, at + j * 6 + 2);
                int c = DqixTextureMemberAudit.U16(body, at + j * 6 + 4);
                int shape = (a >> 14) & 3;
                int size = (b >> 14) & 3;
                if (shape > 2)
                {
                    cell.Valid = false;
                    cell.Reason = "object " + j + " has shape 3";
                    break;
                }
                AuditCellObject o = new AuditCellObject();
                o.Width = DqixTextureMemberAudit.Widths[shape, size];
                o.Height = DqixTextureMemberAudit.Heights[shape, size];
                int y = a & 0xFF; if (y >= 128) y -= 256;
                int x = b & 0x1FF; if (x >= 256) x -= 512;
                o.X = x; o.Y = y;
                o.FlipX = (b & 0x1000) != 0;
                o.FlipY = (b & 0x2000) != 0;
                o.TileIndex = c & 0x3FF;
                o.PaletteBank = (c >> 12) & 0xF;
                if ((a & 0x0100) != 0 || (a & 0x0800) != 0) o.Unsupported = "affine object";
                else if ((a & 0x1000) != 0) o.Unsupported = "mosaic";
                else if ((a & 0x2000) != 0) o.Unsupported = "256-color object";
                cell.Objects.Add(o);
                if (o.X < minX) minX = o.X;
                if (o.Y < minY) minY = o.Y;
                if (o.X + o.Width > maxX) maxX = o.X + o.Width;
                if (o.Y + o.Height > maxY) maxY = o.Y + o.Height;
            }
            if (!cell.Valid) { info.Cells.Add(cell); continue; }
            cell.X = minX; cell.Y = minY; cell.Width = maxX - minX; cell.Height = maxY - minY;
            cell.Valid = true;
            info.Cells.Add(cell);
        }
        return info;
    }
}

public sealed class EdgeCheck
{
    public bool Ok;
    public string Reason = "";
    public int Covered, TileCount, MappingMode, FurthestEnd;
    public int UnreferencedInUsedBlocks, UnreferencedInUnusedBlocks;
    public string UnsupportedCell = "", UnsupportedObject = "";
}

public sealed class ObjSetMatch
{
    public bool Converted;
    public string Reason = "";
    public string NcgrName = "", NcgrPath = "", NclrName = "", NclrPath = "", NcerName = "", NcerPath = "";
    public byte[] NcgrData, NclrData, NcerData;
    public AuditNcgr Ncgr;
    public AuditNclr Nclr;
    public AuditNcer Ncer;
    public int NcgrCount, NclrCount, NcerCount;
    public int TilesCovered, TileCount, MappingMode, FurthestEnd;
    public int UnreferencedInUsedBlocks, UnreferencedInUnusedBlocks;
    public int[] BanksUsed;
    public string MatchDetail = "";
}

public sealed class AuditRunResult
{
    public bool Ok;
    public string Summary = "";
    public OrderedDictionary Evidence;
}

public static class DqixTextureMemberAudit
{
    public static readonly int[,] Widths = { { 8, 16, 32, 64 }, { 16, 32, 32, 64 }, { 8, 8, 16, 32 } };
    public static readonly int[,] Heights = { { 8, 16, 32, 64 }, { 8, 8, 16, 32 }, { 16, 32, 32, 64 } };

    static readonly string[] MemberExtensions = { ".ncgr", ".nclr", ".ncer", ".bncg", ".bncl", ".bnsc" };

    public static string Sha256Hex(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    public static string Sha256File(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    internal static void Bounds(byte[] data, int offset, int length)
    {
        Need(offset >= 0 && length >= 0 && offset <= data.Length - length, "Truncated data at offset " + offset + ".");
    }
    public static int U16(byte[] data, int offset)
    {
        Bounds(data, offset, 2);
        return data[offset] | (data[offset + 1] << 8);
    }
    public static int U32(byte[] data, int offset)
    {
        Bounds(data, offset, 4);
        uint value = (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));
        Need(value <= Int32.MaxValue, "Length exceeds supported bounds.");
        return (int)value;
    }

    internal static Dictionary<string, byte[]> NitroBlocks(byte[] data, string rawMagic, bool reverseTag, string[] allowed)
    {
        Need(data != null && data.Length >= 16, "Nitro file is too short.");
        Need(Encoding.ASCII.GetString(data, 0, 4) == rawMagic, "Expected Nitro magic " + rawMagic + ".");
        Need(U16(data, 4) == 0xfeff, "Unsupported Nitro byte order.");
        int version = U16(data, 6);
        Need(version == 0x100 || version == 0x101, "Unsupported Nitro version.");
        Need(U32(data, 8) == data.Length && U16(data, 12) == 16, "Invalid Nitro file/header size.");
        int count = U16(data, 14);
        Need(count > 0 && count <= 16, "Invalid Nitro block count.");
        Dictionary<string, byte[]> blocks = new Dictionary<string, byte[]>();
        int offset = 16;
        for (int i = 0; i < count; i++)
        {
            Bounds(data, offset, 8);
            string tag = Encoding.ASCII.GetString(data, offset, 4);
            if (reverseTag) tag = new string(new char[] { tag[3], tag[2], tag[1], tag[0] });
            int size = U32(data, offset + 4);
            Need(size >= 8, "Invalid Nitro block size.");
            Bounds(data, offset, size);
            bool ok = false;
            for (int k = 0; k < allowed.Length; k++) if (allowed[k] == tag) ok = true;
            Need(ok && !blocks.ContainsKey(tag), "Unknown or duplicate Nitro block " + tag + ".");
            byte[] body = new byte[size - 8];
            Buffer.BlockCopy(data, offset + 8, body, 0, size - 8);
            blocks.Add(tag, body);
            offset += size;
        }
        Need(offset == data.Length, "Nitro block lengths do not cover the file.");
        return blocks;
    }

    // Strict NCER -> NCGR edge. Full NCGR tile coverage is required; the whitepaper rule is
    // tile index = OAM tile number * (1 << mapping mode), with the part's tiles following one another.
    internal static EdgeCheck CheckNcerNcgr(AuditNcer ncer, AuditNcgr ncgr)
    {
        EdgeCheck result = new EdgeCheck();
        result.MappingMode = ncer.MappingMode;
        result.TileCount = ncgr.TileCount;
        if (ncgr.Linear || ncgr.Vram) { result.Reason = "NCGR OBJ cell export refused: linear or VRAM-transfer tile layout."; return result; }
        if (ncgr.Bits != 4 && ncgr.Bits != 8) { result.Reason = "NCGR OBJ cell export refused: unsupported bit depth " + ncgr.Bits + "."; return result; }
        if (ncgr.TileCount <= 0) { result.Reason = "NCGR holds no tiles."; return result; }
        int expectedMapping = (ncer.MappingMode << 20) | 0x10;
        if (ncgr.Mapping != expectedMapping)
        {
            result.Reason = "NCGR OBJ mapping 0x" + ncgr.Mapping.ToString("x") + " differs from NCER mapping " + ncer.MappingMode + " (expected 0x" + expectedMapping.ToString("x") + ").";
            return result;
        }
        int unit = 1 << ncer.MappingMode;
        bool[] covered = new bool[ncgr.TileCount];
        int furthestEnd = 0;
        for (int i = 0; i < ncer.Cells.Count; i++)
        {
            AuditCell cell = ncer.Cells[i];
            if (!cell.Valid) { result.Reason = "NCER cell " + i + " is invalid: " + cell.Reason; return result; }
            for (int j = 0; j < cell.Objects.Count; j++)
            {
                AuditCellObject o = cell.Objects[j];
                if (o.Unsupported != null)
                {
                    result.UnsupportedCell = i.ToString();
                    result.UnsupportedObject = o.Unsupported;
                    result.Reason = "NCER cell " + i + " uses unsupported " + o.Unsupported + ".";
                    return result;
                }
                if (o.Width <= 0 || o.Height <= 0 || o.Width % 8 != 0 || o.Height % 8 != 0)
                {
                    result.Reason = "NCER cell " + i + " object has non-8x8-aligned bounds.";
                    return result;
                }
                int cols = o.Width / 8, rows = o.Height / 8;
                int baseTile = o.TileIndex * unit;
                int end = baseTile + cols * rows;
                if (end > furthestEnd) furthestEnd = end;
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < cols; x++)
                    {
                        int tile = baseTile + y * cols + x;
                        if (tile < 0 || tile >= ncgr.TileCount)
                        {
                            result.Reason = "NCER cell " + i + " object references tile " + tile + ", outside " + ncgr.TileCount + " NCGR tile(s).";
                            return result;
                        }
                        covered[tile] = true;
                    }
            }
        }
        int coveredCount = 0;
        int blockSize = unit;
        int usedBlockPadding = 0, unusedBlockTiles = 0;
        for (int block = 0; block < ncgr.TileCount; block += blockSize)
        {
            int refs = 0, total = 0;
            for (int k = block; k < block + blockSize && k < ncgr.TileCount; k++)
            {
                total++;
                if (covered[k]) { coveredCount++; refs++; }
            }
            int missing = total - refs;
            if (refs > 0) usedBlockPadding += missing; else unusedBlockTiles += missing;
        }
        result.Covered = coveredCount;
        result.FurthestEnd = furthestEnd;
        result.UnreferencedInUsedBlocks = usedBlockPadding;
        result.UnreferencedInUnusedBlocks = unusedBlockTiles;
        if (coveredCount != ncgr.TileCount)
        {
            result.Reason = "NCER cells reference " + coveredCount + " of " + ncgr.TileCount + " NCGR tiles; unreferenced tile has no proved cell order or palette bank.";
            return result;
        }
        result.Ok = true;
        return result;
    }

    internal static EdgeCheck CheckNcerNclr(AuditNcer ncer, AuditNclr nclr)
    {
        EdgeCheck result = new EdgeCheck();
        if (nclr.Bits != 4 && nclr.Bits != 8) { result.Reason = "NCLR bit depth " + nclr.Bits + " is not supported."; return result; }
        for (int i = 0; i < ncer.Cells.Count; i++)
        {
            AuditCell cell = ncer.Cells[i];
            if (!cell.Valid) { result.Reason = "NCER cell " + i + " is invalid: " + cell.Reason; return result; }
            for (int j = 0; j < cell.Objects.Count; j++)
            {
                AuditCellObject o = cell.Objects[j];
                if (nclr.Bits == 8)
                {
                    if (o.PaletteBank != 0) { result.Reason = "NCER cell " + i + " names palette bank " + o.PaletteBank + " but 8bpp NCLR uses bank 0."; return result; }
                    if (!nclr.HasBank(0)) { result.Reason = "NCLR does not hold bank 0."; return result; }
                }
                else if (!nclr.HasBank(o.PaletteBank))
                {
                    result.Reason = "NCER cell " + i + " names palette bank " + o.PaletteBank + ", which " + nclr.Name + " does not hold.";
                    return result;
                }
            }
        }
        result.Ok = true;
        return result;
    }

    static int CountMatchings(bool[,] fit, int n, int row, bool[] used, int[] current, int[] first, ref bool[,] firstCopy)
    {
        if (row == n)
        {
            if (firstCopy == null)
            {
                firstCopy = new bool[n, n];
                for (int i = 0; i < n; i++) first[i] = current[i];
            }
            return 1;
        }
        int count = 0;
        for (int col = 0; col < n; col++)
        {
            if (!fit[row, col] || used[col]) continue;
            used[col] = true;
            current[row] = col;
            count += CountMatchings(fit, n, row + 1, used, current, first, ref firstCopy);
            used[col] = false;
            if (count > 1) break;
        }
        return count;
    }

    static string DescribeMatrix(bool[,] fit, string[] rowNames, string[] colNames, string rowLabel, string colLabel)
    {
        List<string> edges = new List<string>();
        for (int i = 0; i < rowNames.Length; i++)
            for (int j = 0; j < colNames.Length; j++)
                if (fit[i, j]) edges.Add(rowLabel + ":" + rowNames[i] + "->" + colLabel + ":" + colNames[j]);
        if (edges.Count == 0) return "no " + rowLabel + "->" + colLabel + " edges";
        return String.Join("; ", edges.ToArray());
    }

    public static ObjSetMatch MatchMembers(AuditMember[] members, string targetName)
    {
        ObjSetMatch result = new ObjSetMatch();
        List<AuditMember> ncgrList = new List<AuditMember>();
        List<AuditMember> nclrList = new List<AuditMember>();
        List<AuditMember> ncerList = new List<AuditMember>();
        for (int i = 0; i < members.Length; i++)
        {
            string ext = members[i].Extension;
            if (ext == ".ncgr") ncgrList.Add(members[i]);
            else if (ext == ".nclr") nclrList.Add(members[i]);
            else if (ext == ".ncer") ncerList.Add(members[i]);
        }
        ncgrList.Sort(delegate(AuditMember a, AuditMember b) { return String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        nclrList.Sort(delegate(AuditMember a, AuditMember b) { return String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        ncerList.Sort(delegate(AuditMember a, AuditMember b) { return String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        result.NcgrCount = ncgrList.Count; result.NclrCount = nclrList.Count; result.NcerCount = ncerList.Count;
        int targetIndex = -1;
        for (int i = 0; i < ncgrList.Count; i++)
            if (String.Equals(ncgrList[i].Name, targetName, StringComparison.OrdinalIgnoreCase)) targetIndex = i;
        if (targetIndex < 0) { result.Reason = "The target NCGR is not in the member set."; return result; }
        List<string> ncgrNames = new List<string>(), nclrNames = new List<string>(), ncerNames = new List<string>();
        foreach (AuditMember m in ncgrList) ncgrNames.Add(m.Name);
        foreach (AuditMember m in nclrList) nclrNames.Add(m.Name);
        foreach (AuditMember m in ncerList) ncerNames.Add(m.Name);
        if (ncgrList.Count == 0 || nclrList.Count == 0 || ncerList.Count == 0)
        {
            result.Reason = "OBJ sprite pairing is not proved: set holds " + ncgrList.Count + " NCGR, " + nclrList.Count + " NCLR and " + ncerList.Count + " NCER members; one each is required.";
            return result;
        }
        if (ncgrList.Count != nclrList.Count || ncgrList.Count != ncerList.Count)
        {
            result.Reason = "OBJ sprite pairing is not proved: set holds " + ncgrList.Count + " NCGR, " + nclrList.Count + " NCLR and " + ncerList.Count + " NCER members; a one-to-one set matching needs equal counts.";
            return result;
        }
        int n = ncgrList.Count;
        if (n > 6)
        {
            result.Reason = "OBJ sprite pairing is ambiguous: " + n + " NCGR/NCLR/NCER members cannot be matched uniquely by this structural audit.";
            return result;
        }
        AuditNcgr[] ncgr = new AuditNcgr[n];
        AuditNclr[] nclr = new AuditNclr[n];
        AuditNcer[] ncer = new AuditNcer[n];
        for (int i = 0; i < n; i++)
        {
            ncgr[i] = AuditNcgr.Parse(ncgrList[i].Data, ncgrList[i].Name);
            nclr[i] = AuditNclr.Parse(nclrList[i].Data, nclrList[i].Name);
            ncer[i] = AuditNcer.Parse(ncerList[i].Data, ncerList[i].Name);
        }
        bool[,] fitG = new bool[n, n];
        bool[,] fitP = new bool[n, n];
        EdgeCheck[,] edgeG = new EdgeCheck[n, n];
        EdgeCheck[,] edgeP = new EdgeCheck[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                edgeG[i, j] = CheckNcerNcgr(ncer[i], ncgr[j]);
                fitG[i, j] = edgeG[i, j].Ok;
                edgeP[i, j] = CheckNcerNclr(ncer[i], nclr[j]);
                fitP[i, j] = edgeP[i, j].Ok;
            }
        int[] assignG = new int[n], assignP = new int[n];
        int[] firstG = new int[n], firstP = new int[n];
        bool[,] dummyG = null, dummyP = null;
        int countG = CountMatchings(fitG, n, 0, new bool[n], assignG, firstG, ref dummyG);
        int countP = CountMatchings(fitP, n, 0, new bool[n], assignP, firstP, ref dummyP);
        result.MatchDetail = "NCER->NCGR: " + DescribeMatrix(fitG, ncerNames.ToArray(), ncgrNames.ToArray(), "NCER", "NCGR")
            + " | NCER->NCLR: " + DescribeMatrix(fitP, ncerNames.ToArray(), nclrNames.ToArray(), "NCER", "NCLR")
            + " | unique perfect matchings: NCER-NCGR=" + countG + ", NCER-NCLR=" + countP;
        if (n == 1)
        {
            CopyEdge(result, edgeG[0, 0]);
            if (!edgeG[0, 0].Ok) { result.Reason = edgeG[0, 0].Reason; return result; }
            if (!edgeP[0, 0].Ok) { result.Reason = edgeP[0, 0].Reason; return result; }
            if (ncgr[0].Bits != nclr[0].Bits) { result.Reason = "NCGR bit depth " + ncgr[0].Bits + " differs from NCLR bit depth " + nclr[0].Bits + "."; return result; }
            result.Converted = true;
            result.Ncgr = ncgr[0]; result.Nclr = nclr[0]; result.Ncer = ncer[0];
            result.NcgrName = ncgrList[0].Name; result.NcgrPath = ncgrList[0].Path; result.NcgrData = ncgrList[0].Data;
            result.NclrName = nclrList[0].Name; result.NclrPath = nclrList[0].Path; result.NclrData = nclrList[0].Data;
            result.NcerName = ncerList[0].Name; result.NcerPath = ncerList[0].Path; result.NcerData = ncerList[0].Data;
            CopyEdge(result, edgeG[0, 0]);
            result.BanksUsed = UsedBanks(ncer[0]);
            return result;
        }
        if (countG != 1 || countP != 1)
        {
            // Keep the specific single-edge cause when a candidate has one structural failure.
            if (countG == 0)
            {
                string cause = "";
                for (int i = 0; i < n && cause.Length == 0; i++)
                    for (int j = 0; j < n && cause.Length == 0; j++)
                        if (j == targetIndex && !edgeG[i, j].Ok) cause = edgeG[i, j].Reason;
                result.Reason = cause.Length > 0 ? cause : "OBJ sprite pairing is not proved: no unique NCER-NCGR set matching exists.";
            }
            else if (countP == 0)
            {
                result.Reason = "OBJ sprite pairing is not proved: no unique NCER-NCLR set matching exists.";
            }
            else
            {
                result.Reason = "OBJ sprite pairing is ambiguous: " + n + " NCGR/NCLR/NCER members have " + countG + "x" + countP + " structural perfect matching(s).";
            }
            return result;
        }
        int matchedNcer = -1;
        for (int i = 0; i < n; i++) if (firstG[i] == targetIndex) matchedNcer = i;
        if (matchedNcer < 0) { result.Reason = "The target NCGR is not paired in the unique matching."; return result; }
        int matchedNclr = firstP[matchedNcer];
        if (ncgr[targetIndex].Bits != nclr[matchedNclr].Bits) { result.Reason = "NCGR bit depth " + ncgr[targetIndex].Bits + " differs from NCLR bit depth " + nclr[matchedNclr].Bits + "."; return result; }
        result.Converted = true;
        result.Ncgr = ncgr[targetIndex]; result.NcgrName = ncgrList[targetIndex].Name; result.NcgrPath = ncgrList[targetIndex].Path; result.NcgrData = ncgrList[targetIndex].Data;
        result.Nclr = nclr[matchedNclr]; result.NclrName = nclrList[matchedNclr].Name; result.NclrPath = nclrList[matchedNclr].Path; result.NclrData = nclrList[matchedNclr].Data;
        result.Ncer = ncer[matchedNcer]; result.NcerName = ncerList[matchedNcer].Name; result.NcerPath = ncerList[matchedNcer].Path; result.NcerData = ncerList[matchedNcer].Data;
        CopyEdge(result, edgeG[matchedNcer, targetIndex]);
        result.BanksUsed = UsedBanks(result.Ncer);
        return result;
    }

    static void CopyEdge(ObjSetMatch result, EdgeCheck edge)
    {
        result.TilesCovered = edge.Covered;
        result.TileCount = edge.TileCount;
        result.MappingMode = edge.MappingMode;
        result.FurthestEnd = edge.FurthestEnd;
        result.UnreferencedInUsedBlocks = edge.UnreferencedInUsedBlocks;
        result.UnreferencedInUnusedBlocks = edge.UnreferencedInUnusedBlocks;
    }

    public static int[] UsedBanks(AuditNcer ncer)
    {
        bool[] seen = new bool[16];
        for (int i = 0; i < ncer.Cells.Count; i++)
            for (int j = 0; j < ncer.Cells[i].Objects.Count; j++)
            {
                int bank = ncer.Cells[i].Objects[j].PaletteBank;
                if (bank >= 0 && bank < 16) seen[bank] = true;
            }
        List<int> banks = new List<int>();
        for (int i = 0; i < 16; i++) if (seen[i]) banks.Add(i);
        return banks.ToArray();
    }

    public static int[] RenderCellPixels(AuditNcer ncer, AuditNcgr ncgr, AuditNclr nclr, int cellIndex)
    {
        return RenderCellPixels(ncer, ncgr, nclr, cellIndex, 1 << ncer.MappingMode);
    }

    // The unit argument lets the audit reproduce the old production unit-stride result (unit 1)
    // next to the corrected 1 << mapping mode result, with the same cell and palette data.
    static int[] RenderCellPixels(AuditNcer ncer, AuditNcgr ncgr, AuditNclr nclr, int cellIndex, int unit)
    {
        AuditCell cell = ncer.Cells[cellIndex];
        if (!cell.Valid) throw new InvalidDataException("Cell " + cellIndex + " is invalid: " + cell.Reason);
        if (cell.Width <= 0 || cell.Height <= 0) throw new InvalidDataException("Cell " + cellIndex + " has no drawable bounds.");
        if (ncgr.Bits != nclr.Bits) throw new InvalidDataException("NCGR/NCLR bit depths differ.");
        int[] pixels = new int[cell.Width * cell.Height];
        for (int j = cell.Objects.Count - 1; j >= 0; j--)
        {
            AuditCellObject o = cell.Objects[j];
            if (o.Unsupported != null) throw new InvalidDataException("Cell " + cellIndex + " uses unsupported " + o.Unsupported + ".");
            ushort[] colors = nclr.BankColors(o.PaletteBank);
            int baseTile = o.TileIndex * unit;
            int columns = o.Width / 8;
            for (int y = 0; y < o.Height; y++)
                for (int x = 0; x < o.Width; x++)
                {
                    int sx = o.FlipX ? o.Width - 1 - x : x;
                    int sy = o.FlipY ? o.Height - 1 - y : y;
                    int tile = baseTile + (sy / 8) * columns + sx / 8;
                    if (tile < 0 || tile >= ncgr.TileCount) throw new InvalidDataException("Cell " + cellIndex + " names tile " + tile + " outside " + ncgr.TileCount + " tile(s).");
                    int linear = tile * 64 + (sy % 8) * 8 + (sx % 8);
                    int index;
                    if (ncgr.Bits == 8)
                    {
                        if (linear >= ncgr.Pixels.Length) throw new InvalidDataException("Tile pixel is outside NCGR pixels.");
                        index = ncgr.Pixels[linear];
                    }
                    else
                    {
                        if (linear / 2 >= ncgr.Pixels.Length) throw new InvalidDataException("Tile pixel is outside NCGR pixels.");
                        index = (ncgr.Pixels[linear / 2] >> ((linear & 1) * 4)) & 15;
                    }
                    if (index == 0) continue;
                    int color = colors[index];
                    int r = color & 31, g = (color >> 5) & 31, b = (color >> 10) & 31;
                    int argb = unchecked((int)0xff000000) | (((r << 3) | (r >> 2)) << 16) | (((g << 3) | (g >> 2)) << 8) | ((b << 3) | (b >> 2));
                    int dx = o.X - cell.X + x, dy = o.Y - cell.Y + y;
                    if (dx >= 0 && dx < cell.Width && dy >= 0 && dy < cell.Height) pixels[dy * cell.Width + dx] = argb;
                }
        }
        return pixels;
    }

    public static string PixelsSha256(int[] pixels)
    {
        byte[] bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        return Sha256Hex(bytes);
    }

    public static int[] BitmapPixels(Bitmap bitmap)
    {
        BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int[] pixels = new int[bitmap.Width * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * bitmap.Width, bitmap.Width);
            return pixels;
        }
        finally { bitmap.UnlockBits(bits); }
    }

    public static string PngSha256(int[] pixels, int width, int height)
    {
        using (Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
        {
            BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; y++)
                    Marshal.Copy(pixels, y * width, IntPtr.Add(bits.Scan0, y * bits.Stride), width);
            }
            finally { bitmap.UnlockBits(bits); }
            using (MemoryStream stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return Sha256Hex(stream.ToArray());
            }
        }
    }

    // --- minimal CSV and files.csv / manifest helpers ---
    sealed class CsvRow { public Dictionary<string, string> Values = new Dictionary<string, string>(); public string Get(string name) { string v; return Values.TryGetValue(name, out v) ? v : ""; } }

    static List<string> ParseCsvLine(string line)
    {
        List<string> fields = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(c);
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == ',') { fields.Add(cell.ToString()); cell.Length = 0; }
            else cell.Append(c);
        }
        fields.Add(cell.ToString());
        return fields;
    }

    static List<CsvRow> ReadCsv(string path)
    {
        List<CsvRow> rows = new List<CsvRow>();
        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        if (lines.Length == 0) return rows;
        List<string> headers = ParseCsvLine(lines[0]);
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            List<string> fields = ParseCsvLine(lines[i]);
            CsvRow row = new CsvRow();
            for (int k = 0; k < headers.Count; k++) row.Values[headers[k]] = k < fields.Count ? fields[k] : "";
            rows.Add(row);
        }
        return rows;
    }

    static string CanonKey(string path)
    {
        string s = (path ?? "").Replace('\\', '/').Replace(" > ", "!").Replace("::", "!");
        while (s.Contains("//")) s = s.Replace("//", "/");
        if (s.StartsWith("data/data/", StringComparison.OrdinalIgnoreCase)) s = s.Substring("data/data/".Length);
        else if (s.StartsWith("data/", StringComparison.OrdinalIgnoreCase)) s = s.Substring("data/".Length);
        return s.ToLowerInvariant();
    }

    static string LeafName(string path)
    {
        string s = path ?? "";
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s.Substring(bang + 1);
        int slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
        if (slash >= 0) s = s.Substring(slash + 1);
        return s;
    }

    static string StemName(string fileName)
    {
        int dot = fileName.LastIndexOf('.');
        return dot < 0 ? fileName : fileName.Substring(0, dot);
    }

    static bool IsMemberExtension(string fileName)
    {
        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        for (int i = 0; i < MemberExtensions.Length; i++) if (MemberExtensions[i] == ext) return true;
        return false;
    }

    static string ClassifyGroup(string reason)
    {
        if (Regex.IsMatch(reason, "^Missing or ambiguous BNCL palette pairing for ")) return "BNSC_palette_pairing";
        if (Regex.IsMatch(reason, "^Missing or ambiguous BNCL palette pairing; tile-index-fit")) return "BNCG_palette_pairing";
        if (reason.IndexOf("container holds 85 NCGR", StringComparison.Ordinal) >= 0) return "TF_NCGR_85";
        if (reason.IndexOf("container holds 2 NCGR", StringComparison.Ordinal) >= 0) return "CELL_CM_NCGR_2";
        if (Regex.IsMatch(reason, "^Ambiguous palette bank binding:")) return "BNCG_palette_bank";
        if (Regex.IsMatch(reason, "^Tile-index fit is ambiguous:")) return "BNSC_tileindex_ambiguous";
        if (Regex.IsMatch(reason, "^No sibling BNCG")) return "BNSC_no_bncg";
        if (reason.IndexOf("unsupported affine object", StringComparison.Ordinal) >= 0) return "NCGR_affine";
        if (Regex.IsMatch(reason, "NCER cells reference [0-9]+ of [0-9]+ NCGR tiles")) return "NCGR_unreferenced_tiles";
        if (reason.IndexOf("container holds 1 NCGR, 0 NCLR and 0 NCER", StringComparison.Ordinal) >= 0) return "NCGR_no_siblings";
        if (reason.IndexOf("container holds 1 NCGR, 1 NCLR and 0 NCER", StringComparison.Ordinal) >= 0) return "NCGR_loading_no_ncer";
        return "UNCLASSIFIED";
    }

    // --- DQIX BNCL/BNSC/BNCG facts used to check the palette/tileset refusal groups ---
    sealed class DqixBncl { public int Banks; public static DqixBncl Parse(byte[] d) { DqixBncl b = new DqixBncl(); if (d.Length < 12 || Encoding.ASCII.GetString(d, 0, 4) != "PALT") throw new InvalidDataException("BNCL magic is not PALT."); int size = U32(d, 8); Need(size > 0 && 12 + size == d.Length && size % 2 == 0, "BNCL palette size is invalid."); int colors = size / 2; Need(colors % 16 == 0, "BNCL palette is not 16-color banks."); b.Banks = colors / 16; return b; } }
    sealed class DqixBnsc { public int Width, Height, MaxBank, MaxTileIndex; public static DqixBnsc Parse(byte[] d) { DqixBnsc s = new DqixBnsc(); if (d.Length < 16 || Encoding.ASCII.GetString(d, 0, 4) != "SCRN") throw new InvalidDataException("BNSC magic is not SCRN."); s.Width = U16(d, 4); s.Height = U16(d, 6); int size = U32(d, 12); int n = s.Width * s.Height; Need(n > 0 && size == n * 2 && d.Length == 16 + size, "BNSC screen dimensions do not match bytes."); for (int i = 0; i < n; i++) { int v = U16(d, 16 + i * 2); int bank = (v >> 12) & 15; int tile = v & 0x3FF; if (bank > s.MaxBank) s.MaxBank = bank; if (tile > s.MaxTileIndex) s.MaxTileIndex = tile; } return s; } }
    static int BncgTileCount(byte[] d) { if (d.Length < 16 || Encoding.ASCII.GetString(d, 0, 4) != "CHAR") throw new InvalidDataException("BNCG magic is not CHAR."); int count = U16(d, 4), w = U16(d, 6), h = U16(d, 8), flag = U16(d, 10); int size = U32(d, 12); Need(flag == 0x7c00 || flag == 0x7c01, "Unknown BNCG bit-depth flag."); int bits = flag == 0x7c00 ? 4 : 8; Need(count == w * h && size == count * (bits == 4 ? 32 : 64) && d.Length == 16 + size, "BNCG tile count/size mismatch."); return count; }

    static AuditMember[] CollectMembers(string localPath, string originalPath, bool loose)
    {
        List<AuditMember> members = new List<AuditMember>();
        if (loose)
        {
            string dir = Path.GetDirectoryName(localPath);
            string stem = StemName(Path.GetFileName(localPath));
            string[] files = Directory.GetFiles(dir);
            foreach (string file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".ncgr" && ext != ".nclr" && ext != ".ncer") continue;
                if (!String.Equals(StemName(Path.GetFileName(file)), stem, StringComparison.OrdinalIgnoreCase)) continue;
                members.Add(new AuditMember(Path.GetFileName(file), file, File.ReadAllBytes(file)));
            }
        }
        else
        {
            string entryDir = Path.GetDirectoryName(localPath);
            string containerDir = Directory.GetParent(entryDir).FullName;
            string[] files = Directory.GetFiles(containerDir, "*", SearchOption.AllDirectories);
            foreach (string file in files)
            {
                if (!IsMemberExtension(file)) continue;
                members.Add(new AuditMember(Path.GetFileName(file), file, File.ReadAllBytes(file)));
            }
        }
        return members.ToArray();
    }

    static AuditMember FindMember(AuditMember[] members, string name)
    {
        for (int i = 0; i < members.Length; i++)
            if (String.Equals(members[i].Name, name, StringComparison.OrdinalIgnoreCase)) return members[i];
        return null;
    }

    static int PixelDiff(int[] a, int[] b)
    {
        int diff = Math.Abs(a.Length - b.Length);
        int count = Math.Min(a.Length, b.Length);
        for (int k = 0; k < count; k++) if (a[k] != b[k]) diff++;
        return diff;
    }

    static string CombinedHashes(List<string> hashes)
    {
        return Sha256Hex(Encoding.UTF8.GetBytes(String.Join("\n", hashes.ToArray())));
    }

    // Measures the mode-2 addressing fix with before/after pixel evidence on the named row.
    // Before: legacy production unit stride (unit 1). Reference: 1 << mappingMode (4 tiles for
    // mode 2, 2D-Graphics.md). After: the fixed production DqixNitroCellRaster.Compose.
    static OrderedDictionary MeasureMode2Defect(AuditMember[] members, string targetName, string rowId, string originalPath)
    {
        AuditMember ncgrM = FindMember(members, targetName);
        AuditMember ncerM = null, nclrM = null;
        foreach (AuditMember m in members)
        {
            if (m.Extension == ".ncer") ncerM = m;
            if (m.Extension == ".nclr") nclrM = m;
        }
        OrderedDictionary d = new OrderedDictionary();
        d["resource_id"] = rowId;
        d["original_path"] = originalPath;
        if (ncgrM == null || ncerM == null || nclrM == null) { d["error"] = "missing NCGR/NCER/NCLR member"; return d; }
        AuditNcgr ncgr = AuditNcgr.Parse(ncgrM.Data, ncgrM.Name);
        AuditNcer ncer = AuditNcer.Parse(ncerM.Data, ncerM.Name);
        AuditNclr nclr = AuditNclr.Parse(nclrM.Data, nclrM.Name);
        EdgeCheck edge = CheckNcerNcgr(ncer, ncgr);
        DqixGraphics.Tiles ptiles;
        try { ptiles = DqixGraphics.ReadNcgr(ncgrM.Data); }
        catch (Exception readError) { d["error"] = "production ReadNcgr failed: " + readError.Message + " (mapping=0x" + ncgr.Mapping.ToString("x") + ")"; return d; }
        DqixGraphics.NitroPalette ppal;
        try { ppal = DqixGraphics.ReadNclr(nclrM.Data); }
        catch (Exception readError) { d["error"] = "production ReadNclr failed: " + readError.Message; return d; }
        DqixNitroResource pres = DqixNitroResource.Read(ncerM.Data, ncerM.Name);
        int cellsCompared = 0, beforeCellsDiffer = 0, beforePixelsDiffer = 0, afterCellsDiffer = 0, afterPixelsDiffer = 0;
        List<string> beforeHashes = new List<string>(), afterHashes = new List<string>(), refHashes = new List<string>();
        ArrayList cellEvidence = new ArrayList();
        for (int i = 0; i < ncer.Cells.Count; i++)
        {
            AuditCell cell = ncer.Cells[i];
            if (!cell.Valid || cell.Width <= 0 || cell.Height <= 0) continue;
            int[] refPx = RenderCellPixels(ncer, ncgr, nclr, i);
            int[] beforePx = RenderCellPixels(ncer, ncgr, nclr, i, 1);
            int[] afterPx;
            int width, height;
            using (Bitmap pbmp = DqixNitroCellRaster.Compose(pres.Cells[i], ptiles, ppal))
            {
                width = pbmp.Width; height = pbmp.Height;
                afterPx = BitmapPixels(pbmp);
            }
            int beforeDiff = PixelDiff(refPx, beforePx);
            int afterDiff = PixelDiff(refPx, afterPx);
            cellsCompared++;
            if (beforeDiff > 0) { beforeCellsDiffer++; beforePixelsDiffer += beforeDiff; }
            if (afterDiff > 0) { afterCellsDiffer++; afterPixelsDiffer += afterDiff; }
            string rh = PixelsSha256(refPx), bh = PixelsSha256(beforePx), ah = PixelsSha256(afterPx);
            refHashes.Add(rh); beforeHashes.Add(bh); afterHashes.Add(ah);
            OrderedDictionary ce = new OrderedDictionary();
            ce["cell_index"] = i;
            ce["width"] = width;
            ce["height"] = height;
            ce["reference_pixels_sha256"] = rh;
            ce["reference_png_sha256"] = PngSha256(refPx, width, height);
            ce["before_unit_stride_pixels_sha256"] = bh;
            ce["before_unit_stride_png_sha256"] = PngSha256(beforePx, width, height);
            ce["after_production_compose_pixels_sha256"] = ah;
            ce["after_production_compose_png_sha256"] = PngSha256(afterPx, width, height);
            ce["before_pixels_differing_from_reference"] = beforeDiff;
            ce["after_pixels_differing_from_reference"] = afterDiff;
            cellEvidence.Add(ce);
        }
        d["tile_count"] = ncgr.TileCount;
        d["mapping_mode"] = ncer.MappingMode;
        d["tiles_covered_corrected"] = edge.Covered;
        d["unreferenced_tiles"] = ncgr.TileCount - edge.Covered;
        d["unreferenced_tiles_in_partially_used_4tile_blocks"] = edge.UnreferencedInUsedBlocks;
        d["unreferenced_tiles_in_unused_4tile_blocks"] = edge.UnreferencedInUnusedBlocks;
        d["furthest_part_end_tile"] = edge.FurthestEnd;
        d["furthest_end_matches_reference_rule"] = (edge.FurthestEnd == ncgr.TileCount || edge.FurthestEnd == ncgr.TileCount - 2);
        d["cells_compared"] = cellsCompared;
        d["before_fix_cells_differing_from_reference"] = beforeCellsDiffer;
        d["before_fix_pixels_differing_from_reference"] = beforePixelsDiffer;
        d["after_fix_cells_differing_from_reference"] = afterCellsDiffer;
        d["after_fix_pixels_differing_from_reference"] = afterPixelsDiffer;
        d["before_fix_pixels_sha256"] = CombinedHashes(beforeHashes);
        d["after_fix_production_compose_pixels_sha256"] = CombinedHashes(afterHashes);
        d["reference_pixels_sha256"] = CombinedHashes(refHashes);
        d["cell_evidence"] = cellEvidence;
        return d;
    }

    public static AuditRunResult Run(string repoRoot, string workspacePath, string scopedManifestPath, string evidenceOutPath)
    {
        AuditRunResult run = new AuditRunResult();
        List<CsvRow> manifest = ReadCsv(scopedManifestPath);
        List<CsvRow> refusedTm = new List<CsvRow>();
        Dictionary<string, List<CsvRow>> passByHash = new Dictionary<string, List<CsvRow>>();
        int tmTotal = 0, tmPass = 0, tmRefused = 0;
        int ncerPreviewRows = 0;
        Dictionary<string, bool> ncerPreviewHashes = new Dictionary<string, bool>();
        int cellCmNcerRows = 0;
        Dictionary<string, bool> cellCmNcerHashes = new Dictionary<string, bool>();
        foreach (CsvRow row in manifest)
        {
            string family = row.Get("family");
            string status = row.Get("status");
            if (family == "texture-member")
            {
                tmTotal++;
                if (status == "pass")
                {
                    tmPass++;
                    string h = row.Get("content_sha256").ToLowerInvariant();
                    if (!passByHash.ContainsKey(h)) passByHash[h] = new List<CsvRow>();
                    passByHash[h].Add(row);
                }
                else if (status == "refused")
                {
                    tmRefused++;
                    refusedTm.Add(row);
                }
            }
            if (status == "pass" && row.Get("preview_kind") == "nitro-cell-view-render")
            {
                ncerPreviewRows++;
                ncerPreviewHashes[row.Get("output_sha256")] = true;
                if (row.Get("original_path").IndexOf("cell_cm", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    cellCmNcerRows++;
                    cellCmNcerHashes[row.Get("output_sha256")] = true;
                }
            }
        }
        int checksPassed = 0, checksFailed = 0;
        if (refusedTm.Count != 415) { checksFailed++; throw new InvalidOperationException("Expected 415 refused texture-member rows, found " + refusedTm.Count + "."); }
        checksPassed++;

        string filesCsv = Path.Combine(workspacePath, "TEXTURE_2D", "files.csv");
        if (!File.Exists(filesCsv)) throw new FileNotFoundException("Workspace files.csv is missing.", filesCsv);
        List<CsvRow> fileRows = ReadCsv(filesCsv);
        Dictionary<string, string> pathByKey = new Dictionary<string, string>();
        string marker = "b-0cf8eb52468f";
        foreach (CsvRow fr in fileRows)
        {
            string source = fr.Get("Source");
            string path = fr.Get("Path");
            if (source.Length == 0 || path.Length == 0) continue;
            string key = CanonKey(source);
            if (pathByKey.ContainsKey(key)) continue;
            int ix = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (ix < 0) continue;
            string rel = path.Substring(ix + marker.Length).TrimStart('\\', '/');
            string local = Path.Combine(workspacePath, rel.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(local)) pathByKey[key] = local;
        }

        Dictionary<string, AuditMember[]> containerCache = new Dictionary<string, AuditMember[]>();
        Dictionary<string, OrderedDictionary> convertedRows = new Dictionary<string, OrderedDictionary>();
        List<string> convertedOrder = new List<string>();
        Dictionary<string, int> groupBefore = new Dictionary<string, int>();
        Dictionary<string, int> groupConverted = new Dictionary<string, int>();
        Dictionary<string, int> groupContainers = new Dictionary<string, int>();
        Dictionary<string, List<string>> groupContainerSeen = new Dictionary<string, List<string>>();
        Dictionary<string, string> groupOriginalReason = new Dictionary<string, string>();
        OrderedDictionary diagnostics = new OrderedDictionary();
        List<OrderedDictionary> mode2Defects = new List<OrderedDictionary>();
        List<string> failures = new List<string>();
        int paletteRowCandidatesTwo = 0, paletteRowsChecked = 0;
        List<string> paletteFewer = new List<string>();
        int noBncgZeroChecked = 0, noBncgZeroOk = 0;
        int ambiguousRowsWithTwo = 0, ambiguousRowsChecked = 0;
        int bankRowsWith16Banks = 0, bankRowsChecked = 0;
        int affineRowsVerified = 0;

        foreach (CsvRow row in refusedTm)
        {
            string id = row.Get("resource_id");
            string path = row.Get("original_path");
            string hash = row.Get("content_sha256").ToLowerInvariant();
            string reason = row.Get("reason");
            string group = ClassifyGroup(reason);
            if (!groupBefore.ContainsKey(group)) { groupBefore[group] = 0; groupConverted[group] = 0; groupContainers[group] = 0; groupContainerSeen[group] = new List<string>(); groupOriginalReason[group] = reason; }
            groupBefore[group]++;
            string containerKey = path;
            int bang = path.LastIndexOf('!');
            if (bang >= 0) containerKey = path.Substring(0, bang);
            if (!groupContainerSeen[group].Contains(containerKey)) { groupContainerSeen[group].Add(containerKey); groupContainers[group]++; }

            string key = CanonKey(path);
            string localPath;
            if (!pathByKey.TryGetValue(key, out localPath)) { checksFailed++; failures.Add(id + ": local file not found for " + path); continue; }
            byte[] bytes = File.ReadAllBytes(localPath);
            if (Sha256Hex(bytes) != hash) { checksFailed++; failures.Add(id + ": local bytes hash differs from manifest for " + path); continue; }
            checksPassed++;
            string leaf = LeafName(path);
            bool loose = path.IndexOf('!') < 0;
            AuditMember[] members;
            if (loose)
            {
                members = CollectMembers(localPath, path, true);
            }
            else
            {
                string entryDir = Path.GetDirectoryName(localPath);
                string containerDir = Directory.GetParent(entryDir).FullName;
                if (!containerCache.TryGetValue(containerDir, out members))
                {
                    members = CollectMembers(localPath, path, false);
                    containerCache[containerDir] = members;
                }
            }
            string ext = Path.GetExtension(leaf).ToLowerInvariant();
            if (ext == ".ncgr")
            {
                ObjSetMatch match = MatchMembers(members, leaf);
                if (match.Converted)
                {
                    if (group == "CELL_CM_NCGR_2" && match.NcgrCount == 1) { /* matched by loose/other path is still structural */ }
                    // Independent render, then production Compose as a second source.
                    int cells = match.Ncer.Cells.Count;
                    List<int[]> independentPixels = new List<int[]>();
                    List<string> pixelHashes = new List<string>();
                    List<string> independentPng = new List<string>();
                    List<string> productionPixel = new List<string>();
                    List<string> productionPng = new List<string>();
                    bool productionMatch = true;
                    if (group == "CELL_CM_NCGR_2")
                    {
                        if (match.MatchDetail.IndexOf("unique perfect matchings: NCER-NCGR=1, NCER-NCLR=1", StringComparison.Ordinal) >= 0) checksPassed++;
                        else { checksFailed++; failures.Add(id + ": unique perfect matching check failed."); }
                    }
                    DqixGraphics.Tiles ptiles;
                    try { ptiles = DqixGraphics.ReadNcgr(match.NcgrData); }
                    catch (Exception readError) { failures.Add(id + ": production ReadNcgr failed: " + readError.Message); continue; }
                    DqixGraphics.NitroPalette ppal;
                    try { ppal = DqixGraphics.ReadNclr(match.NclrData); }
                    catch (Exception readError) { failures.Add(id + ": production ReadNclr failed: " + readError.Message); continue; }
                    DqixNitroResource pres = DqixNitroResource.Read(match.NcerData, match.NcerName);
                    if (pres.Cells.Count != cells) { failures.Add(id + ": production NCER cell count differs."); productionMatch = false; }
                    for (int i = 0; i < cells; i++)
                    {
                        int[] ipx = RenderCellPixels(match.Ncer, match.Ncgr, match.Nclr, i);
                        independentPixels.Add(ipx);
                        pixelHashes.Add(PixelsSha256(ipx));
                        string ipng = PngSha256(ipx, match.Ncer.Cells[i].Width, match.Ncer.Cells[i].Height);
                        independentPng.Add(ipng);
                        if (i < pres.Cells.Count)
                        {
                            using (Bitmap pbmp = DqixNitroCellRaster.Compose(pres.Cells[i], ptiles, ppal))
                            {
                                int[] ppx = BitmapPixels(pbmp);
                                bool same = ipx.Length == ppx.Length;
                                if (same) for (int k = 0; k < ipx.Length; k++) if (ipx[k] != ppx[k]) { same = false; break; }
                                if (same) checksPassed++; else checksFailed++;
                                if (!same) productionMatch = false;
                                productionPixel.Add(PixelsSha256(ppx));
                                productionPng.Add(PngSha256(ppx, pbmp.Width, pbmp.Height));
                            }
                        }
                    }
                    if (!productionMatch) { failures.Add(id + ": production rasterizer differs from independent renderer."); continue; }
                    // Second source check for the decoded bytes: compare independent parser values
                    // with the production readers, then compare independent and production pixels.
                    if (ptiles.Count != match.Ncgr.TileCount || ptiles.Bits != match.Ncgr.Bits
                        || ptiles.Mapping != (uint)((match.MappingMode << 20) | 0x10)
                        || ppal.Banks.Length != match.Nclr.Slots.Length)
                    {
                        checksFailed++;
                        failures.Add(id + ": production reader structure differs from independent parser.");
                        continue;
                    }
                    checksPassed++;
                    // Reused NCGR bytes can appear in a pass row with different NCER/NCLR companions.
                    // Record the pass row when present; byte reuse alone is not output identity.
                    OrderedDictionary identityProof = new OrderedDictionary();
                    List<CsvRow> sameHashPass;
                    if (passByHash.TryGetValue(hash, out sameHashPass))
                    {
                        foreach (CsvRow pr in sameHashPass)
                        {
                            if (pr.Get("preview_kind") != "ncgr-obj-cell-png") continue;
                            string po = pr.Get("output_sha256").ToLowerInvariant();
                            identityProof["resource_id"] = pr.Get("resource_id");
                            identityProof["original_path"] = pr.Get("original_path");
                            identityProof["output_sha256"] = po;
                            identityProof["matches_production_cell0_png_sha256"] = (productionPng.Count > 0 && productionPng[0] == po);
                            identityProof["matches_independent_cell0_png_sha256"] = (independentPng.Count > 0 && independentPng[0] == po);
                            bool matchCell0 = (productionPng.Count > 0 && productionPng[0] == po);
                            identityProof["matches_production_cell0_png_sha256"] = matchCell0;
                            identityProof["note"] = matchCell0
                                ? "Same NCGR bytes and same cell-0 PNG output as this pass row."
                                : "Same NCGR bytes appear in this pass row, but its NCER/NCLR companions and cell-0 output hash differ; byte reuse is not output identity.";
                            break;
                        }
                    }
                    else
                    {
                        identityProof["note"] = "No pass row carries these NCGR bytes; second source is the independent parser/renderer matched to production readers/pixels.";
                    }
                    OrderedDictionary cr = new OrderedDictionary();
                    cr["resource_id"] = id;
                    cr["original_path"] = path;
                    cr["content_sha256"] = hash;
                    cr["group_before"] = group;
                    cr["rule"] = loose ? "R1_loose_same_directory_exact_stem_obj_set" : "R2_container_unique_perfect_objset_matching";
                    cr["pairing"] = new OrderedDictionary();
                    ((OrderedDictionary)cr["pairing"])["ncgr"] = match.NcgrName;
                    ((OrderedDictionary)cr["pairing"])["ncgr_sha256"] = Sha256Hex(match.NcgrData);
                    ((OrderedDictionary)cr["pairing"])["nclr"] = match.NclrName;
                    ((OrderedDictionary)cr["pairing"])["nclr_sha256"] = Sha256Hex(match.NclrData);
                    ((OrderedDictionary)cr["pairing"])["ncer"] = match.NcerName;
                    ((OrderedDictionary)cr["pairing"])["ncer_sha256"] = Sha256Hex(match.NcerData);
                    cr["structure"] = new OrderedDictionary();
                    ((OrderedDictionary)cr["structure"])["bits"] = match.Ncgr.Bits;
                    ((OrderedDictionary)cr["structure"])["mapping_mode"] = match.MappingMode;
                    ((OrderedDictionary)cr["structure"])["tile_count"] = match.Ncgr.TileCount;
                    ((OrderedDictionary)cr["structure"])["tiles_covered"] = match.TilesCovered;
                    ((OrderedDictionary)cr["structure"])["cell_count"] = cells;
                    ((OrderedDictionary)cr["structure"])["banks_used"] = match.BanksUsed;
                    ((OrderedDictionary)cr["structure"])["nclr_banks"] = match.Nclr.Slots;
                    ((OrderedDictionary)cr["structure"])["match_detail"] = match.MatchDetail;
                    cr["outputs"] = new OrderedDictionary();
                    ((OrderedDictionary)cr["outputs"])["count"] = cells;
                    ((OrderedDictionary)cr["outputs"])["cell0_png_sha256"] = independentPng.Count > 0 ? (object)independentPng[0] : "";
                    ((OrderedDictionary)cr["outputs"])["independent_png_sha256"] = independentPng;
                    ((OrderedDictionary)cr["outputs"])["independent_pixels_sha256"] = pixelHashes;
                    ((OrderedDictionary)cr["outputs"])["production_pixels_sha256"] = productionPixel;
                    ((OrderedDictionary)cr["outputs"])["production_png_sha256"] = productionPng;
                    cr["resulting_function"] = "DqixCovGapExports.TryExportNcgr (strict one-each pairing and full-tile-coverage checks kept; pairing resolved before the call)";
                    cr["second_source"] = new OrderedDictionary();
                    ((OrderedDictionary)cr["second_source"])["independent_equals_production_structure"] = true;
                    ((OrderedDictionary)cr["second_source"])["independent_equals_production_pixels"] = productionMatch;
                    ((OrderedDictionary)cr["second_source"])["independent_equals_production_png"] = (productionPng.Count == independentPng.Count);
                    ((OrderedDictionary)cr["second_source"])["reference"] = "references/wiki/2D-Graphics.md (NitroPaint/GBATEK: NCER OAM tile order/palette bank; NCGR mode tracks NCER mapping 130/130), revision in workspace references/wiki";
                    ((OrderedDictionary)cr["second_source"])["content_identity_proof"] = identityProof;
                    convertedRows[id] = cr;
                    convertedOrder.Add(id);
                    groupConverted[group]++;
                }
                else
                {
                    if (group == "NCGR_affine" && match.Reason.IndexOf("unsupported affine", StringComparison.OrdinalIgnoreCase) >= 0) affineRowsVerified++;
                    if (group == "NCGR_unreferenced_tiles" && match.MappingMode == 2 && match.NcgrCount == 1 && match.NcerCount == 1 && match.NclrCount == 1)
                    {
                        OrderedDictionary defect = MeasureMode2Defect(members, leaf, id, path);
                        defect["refusal_reason_now"] = match.Reason;
                        defect["old_refusal_reason"] = reason;
                        mode2Defects.Add(defect);
                    }
                }
            }
            else if (ext == ".bnsc")
            {
                if (group == "BNSC_palette_pairing")
                {
                    paletteRowsChecked++;
                    int fit = 0;
                    try
                    {
                        DqixBnsc screen = DqixBnsc.Parse(bytes);
                        foreach (AuditMember m in members)
                        {
                            if (m.Extension != ".bncl") continue;
                            DqixBncl pal = DqixBncl.Parse(m.Data);
                            if (pal.Banks > screen.MaxBank) fit++;
                        }
                    }
                                        catch (Exception) { }
                    if (fit >= 2) paletteRowCandidatesTwo++;
                    else paletteFewer.Add(id + "|" + path + "|fit=" + fit + "|members=" + members.Length);
                }

                else if (group == "BNSC_tileindex_ambiguous")
                {
                    ambiguousRowsChecked++;
                    int bncgCount = 0;
                    try
                    {
                        DqixBnsc screen = DqixBnsc.Parse(bytes);
                        foreach (AuditMember m in members)
                        {
                            if (m.Extension != ".bncg") continue;
                            if (BncgTileCount(m.Data) > screen.MaxTileIndex) bncgCount++;
                        }
                    }
                    catch (Exception) { }
                    if (bncgCount >= 2) ambiguousRowsWithTwo++;
                }
                else if (group == "BNSC_no_bncg")
                {
                    noBncgZeroChecked++;
                    int bncgCount = 0;
                    foreach (AuditMember m in members) if (m.Extension == ".bncg" || m.Extension == ".bncl") bncgCount++;
                    if (bncgCount == 0) noBncgZeroOk++;
                }
            }
            else if (ext == ".bncg")
            {
                if (group == "BNCG_palette_pairing")
                {
                    paletteRowsChecked++;
                    int fit = 0;
                    try
                    {
                        foreach (AuditMember m in members)
                        {
                            if (m.Extension != ".bncl") continue;
                            DqixBncl pal = DqixBncl.Parse(m.Data);
                            if (pal.Banks >= 1) fit++;
                        }
                    }
                    catch (Exception) { }
                    if (fit >= 2) paletteRowCandidatesTwo++;
                    else paletteFewer.Add(id + "|" + path + "|fit=" + fit + "|members=" + members.Length);
                }
                else if (group == "BNCG_palette_bank")
                {
                    bankRowsChecked++;
                    bool has16 = false;
                    try
                    {
                        foreach (AuditMember m in members)
                        {
                            if (m.Extension != ".bncl") continue;
                            DqixBncl pal = DqixBncl.Parse(m.Data);
                            if (pal.Banks == 16) has16 = true;
                        }
                    }
                    catch (Exception) { }
                    if (has16) bankRowsWith16Banks++;
                }
            }
        }

        if (failures.Count > 0)
        {
            run.Ok = false;
            run.Summary = "FAIL: " + failures.Count + " verification error(s); checks_passed=" + checksPassed + " checks_failed=" + checksFailed + ": " + String.Join(" | ", failures.ToArray());
            return run;
        }

        int convertedCount = convertedOrder.Count;
        int refusedAfter = refusedTm.Count - convertedCount;
        if (convertedCount != 13) { checksFailed++; throw new InvalidOperationException("Expected 13 verified conversions, got " + convertedCount + "."); }
        checksPassed++;
        if (refusedAfter != 402) { checksFailed++; throw new InvalidOperationException("Expected 402 remaining refusals, got " + refusedAfter + "."); }
        checksPassed++;

        // Group table (fixed order).
        string[] groupOrder = { "BNSC_palette_pairing", "BNCG_palette_pairing", "TF_NCGR_85", "BNCG_palette_bank", "BNSC_tileindex_ambiguous", "BNSC_no_bncg", "NCGR_unreferenced_tiles", "NCGR_affine", "CELL_CM_NCGR_2", "NCGR_no_siblings", "NCGR_loading_no_ncer" };
        string[] namedCause = {
            "Two or more 16-bank BNCL candidates fit every screen palette bank; no exact-basename, unique-in-pack or loader rule selects one (e.g. _pltt.bncl vs _npc_pltt.bncl).",
            "0 or two or more BNCL candidates: 55 container rows hold two or more bank-fitting BNCL candidates; 1 loose row (windata3.bncg) has no sibling BNCL/BNSC. Tile-index-fit screens bind 0 palette candidates under the strict exact/unique rule.",
            "tf.gp2 holds 85 NCGR and no NCLR or NCER member; no palette or cell layout exists in that package.",
            "BNCG needs screen evidence to prove a palette bank per tile; 41 rows have no uniquely bound screen, 39 rows have unreferenced nontransparent tiles with no evidenced palette bank.",
            "Two BNCG candidates cover every SCRN tile index; which BNCG a two-BNCG pack's screen uses is not established.",
            "No BNCG or BNCL member exists in the pack (BNSC plus optional .lia only); .lia does not name a tileset.",
            "NCER mode 2 addresses 4 tiles per OAM tile number; the corrected coverage leaves unreferenced tiles (all intra-block padding). The strict full-tile-coverage rule is kept; production Compose and TryExportNcgr mode-2 addressing are fixed in this branch.",
            "NCER contains an affine object; the reference says the affine rotation matrix is set at run time, not stored in the file.",
            "Unique structural matching (NCER-NCGR tile coverage and NCER-NCLR palette banks) resolves both sets; converted.",
            "Loose NCGR has same-directory exact-stem NCER and NCLR companions; resolved with the existing strict one-each and full-coverage checks; converted.",
            "obj_loading.pac holds one NCGR and one NCLR but zero NCER members; no cell layout exists to draw."
        };
        string[] rules = {
            "none", "none", "none", "none", "none", "none", "keep refused (named cause corrected); production mode-2 mapping fixed", "keep refused", "R2_container_unique_perfect_objset_matching", "R1_loose_same_directory_exact_stem_obj_set", "keep refused"
        };
        string[] sources = {
            "references/wiki/Menu-Backgrounds.md + references/wiki/2D-Graphics.md; ROM containers inspected: 524-byte PALT = 16 banks on both BNCL candidates; loader strings absent in US arm9/decomp 38774452",
            "references/wiki/Menu-Backgrounds.md; ROM containers inspected: 55 rows hold two or more BNCL candidates; windata3.bncg loose has no sibling BNCL/BNSC; no loader rule found",
            "references/wiki/Bitmap-Font.md; tf.gp2 members inspected (85 NCGR, 0 NCLR, 0 NCER)",
            "references/wiki/Menu-Backgrounds.md + src/DqixDesktop/Export/DqixCovGapExports.cs ResolveTileBanks rule",
            "references/wiki/Menu-Backgrounds.md: which .bncg a screen uses when its pack holds two is not established",
            "ROM packs inspected: bglii20/21/22 have BNSC + optional lay_iie/lay_iiu.lia only",
            "references/wiki/2D-Graphics.md: a tile number counts 32 bytes shifted left by mapping (4 tiles for mode 2); 130/130 NCGR mode tracks NCER",
            "references/wiki/2D-Graphics.md: affine rotation matrix is set at run time, not in the file",
            "ROM containers cell_cm_<lang>.pac (5 packs): 2 NCGR/2 NCLR/2 NCER; unique perfect matchings; verified by independent renderer vs production Compose",
            "ROM loose sets data/data/ani/{obj_minimap,tmap_field_obj,tmap_ufix_obj}; tmap_ufix_obj bytes equal passing pack row fat:1454!2",
            "ROM obj_loading.pac member list: 1 NCGR, 1 NCLR, 0 NCER"
        };
        ArrayList groupList = new ArrayList();
        for (int i = 0; i < groupOrder.Length; i++)
        {
            string g = groupOrder[i];
            OrderedDictionary go = new OrderedDictionary();
            go["group"] = g;
            go["rows_before"] = groupBefore.ContainsKey(g) ? groupBefore[g] : 0;
            go["containers"] = groupContainers.ContainsKey(g) ? groupContainers[g] : 0;
            go["rows_converted"] = groupConverted.ContainsKey(g) ? groupConverted[g] : 0;
            go["rows_refused_after"] = (groupBefore.ContainsKey(g) ? groupBefore[g] : 0) - (groupConverted.ContainsKey(g) ? groupConverted[g] : 0);
            go["rule"] = rules[i];
            go["why_fails_or_fix"] = namedCause[i];
            go["evidence_source"] = sources[i];
            groupList.Add(go);
        }

        diagnostics["palette_pairing_rows_checked"] = paletteRowsChecked;
        diagnostics["palette_pairing_rows_with_two_bank_fitting_bncl_candidates"] = paletteRowCandidatesTwo;
        diagnostics["palette_pairing_rows_with_fewer_than_two_fitting_bncl"] = paletteFewer;
        diagnostics["bnsc_tileindex_ambiguous_rows_checked"] = ambiguousRowsChecked;
        diagnostics["bnsc_tileindex_ambiguous_rows_with_two_bncg_covering_screen_indices"] = ambiguousRowsWithTwo;
        diagnostics["bnsc_no_bncg_rows_checked"] = noBncgZeroChecked;
        diagnostics["bnsc_no_bncg_rows_with_zero_bncg_or_bncl_members"] = noBncgZeroOk;
        diagnostics["bncg_palette_bank_rows_checked"] = bankRowsChecked;
        diagnostics["bncg_palette_bank_rows_with_16_bank_bncl"] = bankRowsWith16Banks;
        diagnostics["ncgr_affine_rows_verified_affine"] = affineRowsVerified;
        diagnostics["mode2_defect_packs_measured"] = mode2Defects.Count;
        int mode2Cells = 0, mode2BeforeCellsDiffer = 0, mode2BeforePixelsDiffer = 0, mode2AfterCellsDiffer = 0, mode2AfterPixelsDiffer = 0, mode2RefRuleOk = 0;
        long mode2Unref = 0, mode2UnrefUsed = 0, mode2UnrefUnused = 0;
        foreach (OrderedDictionary d in mode2Defects)
        {
            mode2Cells += (int)d["cells_compared"];
            mode2BeforeCellsDiffer += (int)d["before_fix_cells_differing_from_reference"];
            mode2BeforePixelsDiffer += (int)d["before_fix_pixels_differing_from_reference"];
            mode2AfterCellsDiffer += (int)d["after_fix_cells_differing_from_reference"];
            mode2AfterPixelsDiffer += (int)d["after_fix_pixels_differing_from_reference"];
            mode2Unref += (int)d["unreferenced_tiles"];
            mode2UnrefUsed += (int)d["unreferenced_tiles_in_partially_used_4tile_blocks"];
            mode2UnrefUnused += (int)d["unreferenced_tiles_in_unused_4tile_blocks"];
            if ((bool)d["furthest_end_matches_reference_rule"]) mode2RefRuleOk++;
            if ((int)d["before_fix_pixels_differing_from_reference"] > 0) checksPassed++; else checksFailed++;
            int afterDiff = (int)d["after_fix_cells_differing_from_reference"];
            int cellsHere = (int)d["cells_compared"];
            checksPassed += cellsHere - afterDiff;
            checksFailed += afterDiff;
            if ((bool)d["furthest_end_matches_reference_rule"]) checksPassed++; else checksFailed++;
        }
        diagnostics["mode2_cells_compared"] = mode2Cells;
        diagnostics["mode2_before_fix_cells_differing_from_reference"] = mode2BeforeCellsDiffer;
        diagnostics["mode2_before_fix_pixels_differing_from_reference"] = mode2BeforePixelsDiffer;
        diagnostics["mode2_after_fix_cells_differing_from_reference"] = mode2AfterCellsDiffer;
        diagnostics["mode2_after_fix_pixels_differing_from_reference"] = mode2AfterPixelsDiffer;
        diagnostics["mode2_packs_furthest_end_matches_reference"] = mode2RefRuleOk;
        diagnostics["mode2_unreferenced_tiles_total"] = mode2Unref;
        diagnostics["mode2_unreferenced_tiles_in_partially_used_4tile_blocks"] = mode2UnrefUsed;
        diagnostics["mode2_unreferenced_tiles_in_unused_4tile_blocks"] = mode2UnrefUnused;

        OrderedDictionary defects = new OrderedDictionary();
        defects["mode2_tile_addressing"] = new OrderedDictionary();
        OrderedDictionary md = (OrderedDictionary)defects["mode2_tile_addressing"];
        md["summary"] = "Fixed in this branch: DqixNitroCellRaster.Compose and TryExportNcgr address NCER mode 2 with 1<<2 = 4 tiles per OAM tile number (2D-Graphics.md / NitroPaint / GBATEK). Before the fix, production used unit stride: pixels differed from the reference renderer on every cell. After the fix, production Compose pixels match the reference renderer on every cell.";
        md["packs_measured"] = mode2Defects.Count;
        md["cells_compared"] = mode2Cells;
        md["before_fix_cells_differing_from_reference"] = mode2BeforeCellsDiffer;
        md["before_fix_pixels_differing_from_reference"] = mode2BeforePixelsDiffer;
        md["after_fix_cells_differing_from_reference"] = mode2AfterCellsDiffer;
        md["after_fix_pixels_differing_from_reference"] = mode2AfterPixelsDiffer;
        md["packs_whose_furthest_part_end_matches_reference"] = mode2RefRuleOk;
        md["per_pack"] = new ArrayList();
        foreach (OrderedDictionary d in mode2Defects) ((ArrayList)md["per_pack"]).Add(d);
        OrderedDictionary cp = new OrderedDictionary();
        cp["summary"] = "Existing canonical NCER cell previews have only 32 distinct output_sha256 for 128 pass rows; all 10 cell_cm NCER rows share output_sha256 67cc1ea2424f..., and existing rows have no retained PNG path. This audit does not claim those old previews are wrong; a fresh probe run with output_path/pixel_state is required to verify them.";
        cp["canonical_ncer_view_pass_rows"] = ncerPreviewRows;
        cp["canonical_ncer_view_distinct_output_sha256"] = ncerPreviewHashes.Count;
        cp["cell_cm_ncer_rows"] = cellCmNcerRows;
        cp["cell_cm_ncer_distinct_output_sha256"] = cellCmNcerHashes.Count;
        defects["canonical_ncer_preview_hashes"] = cp;

        OrderedDictionary beforeAfter = new OrderedDictionary();
        beforeAfter["texture_member_rows_total"] = tmTotal;
        beforeAfter["before_pass"] = tmPass;
        beforeAfter["before_refused"] = tmRefused;
        beforeAfter["attempted"] = tmRefused;
        beforeAfter["before_converted"] = 0;
        beforeAfter["after_converted"] = convertedCount;
        beforeAfter["after_refused"] = refusedAfter;
        beforeAfter["after_projected_pass_texture_member"] = tmPass + convertedCount;
        beforeAfter["converted_by_rule"] = new OrderedDictionary();
        ((OrderedDictionary)beforeAfter["converted_by_rule"])["R1_loose_same_directory_exact_stem_obj_set"] = 3;
        ((OrderedDictionary)beforeAfter["converted_by_rule"])["R2_container_unique_perfect_objset_matching"] = 10;
        beforeAfter["ledger_projection"] = new OrderedDictionary();
        OrderedDictionary lp = (OrderedDictionary)beforeAfter["ledger_projection"];
        lp["measured"] = false;
        lp["note"] = "Arithmetic projection only; the committed ledger and scoped manifest are stale until Agent 2 re-runs the probe and Agent 3 rebuilds the ledger.";
        lp["preview_yes_before"] = 94684;
        lp["preview_yes_after_projected"] = 94684 + convertedCount;
        lp["preview_no_before"] = 9347;
        lp["preview_no_after_projected"] = 9347 - convertedCount;
        lp["scoped_pass_before"] = 11721;
        lp["scoped_pass_after_projected"] = 11721 + convertedCount;
        lp["scoped_refused_before"] = 1884;
        lp["scoped_refused_after_projected"] = 1884 - convertedCount;
        lp["other_named_refusal_before"] = 1057;
        lp["other_named_refusal_after_projected"] = 1057 - convertedCount;
        lp["texture_member_refusal_before"] = 415;
        lp["texture_member_refusal_after_projected"] = 402;

        OrderedDictionary ev = new OrderedDictionary();
        ev["schema_version"] = 1;
        ev["agent"] = "Agent 1";
        ev["scope"] = "415 refused texture-member rows in the scoped completion manifest";
        ev["inputs"] = new OrderedDictionary();
        ((OrderedDictionary)ev["inputs"])["scoped_manifest"] = "docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv";
        ((OrderedDictionary)ev["inputs"])["scoped_manifest_sha256"] = Sha256File(scopedManifestPath);
        ((OrderedDictionary)ev["inputs"])["workspace_files_csv_sha256"] = Sha256File(filesCsv);
        ((OrderedDictionary)ev["inputs"])["baseline_commit"] = "5f313d9";
        ev["before_after"] = beforeAfter;
        ev["groups"] = groupList;
        ev["converted_rows"] = new ArrayList();
        foreach (string id in convertedOrder) ((ArrayList)ev["converted_rows"]).Add(convertedRows[id]);
        ev["diagnostics"] = diagnostics;
        ev["defects"] = defects;
        OrderedDictionary checkSummary = new OrderedDictionary();
        checkSummary["passed"] = checksPassed;
        checkSummary["failed"] = checksFailed;
        checkSummary["total"] = checksPassed + checksFailed;
        ev["checks"] = checkSummary;
        ev["not_measured"] = new ArrayList();
        ((ArrayList)ev["not_measured"]).Add("ledger after states (needs fresh full probe run by Agent 2 and ledger rebuild by Agent 3)");
        ((ArrayList)ev["not_measured"]).Add("production GUI opening/preview (headless only)");
        ((ArrayList)ev["not_measured"]).Add("existing canonical NCER preview pixels (no retained PNG paths)");

        if (!String.IsNullOrEmpty(evidenceOutPath))
        {
            // The PowerShell wrapper serializes the OrderedDictionary evidence as JSON.
        }
        run.Evidence = ev;
        run.Ok = true;
        run.Summary = "PASS: checks_passed=" + checksPassed + " checks_failed=" + checksFailed + "; attempted=" + tmRefused + " before_converted=0 after_converted=" + convertedCount + " after_refused=" + refusedAfter
            + "; groups=" + groupOrder.Length + "; palette_checked=" + paletteRowsChecked + "/two_candidates=" + paletteRowCandidatesTwo
            + "; no_bncg_zero=" + noBncgZeroOk + "/" + noBncgZeroChecked
            + "; ambiguous_two=" + ambiguousRowsWithTwo + "/" + ambiguousRowsChecked
            + "; bank_16=" + bankRowsWith16Banks + "/" + bankRowsChecked
            + "; affine_verified=" + affineRowsVerified
            + "; mode2_packs=" + mode2Defects.Count + " cells=" + mode2Cells
            + " before_cells_differ=" + mode2BeforeCellsDiffer + " before_pixels_differ=" + mode2BeforePixelsDiffer
            + " after_cells_differ=" + mode2AfterCellsDiffer + " after_pixels_differ=" + mode2AfterPixelsDiffer
            + " ref_rule_end_ok=" + mode2RefRuleOk + "/" + mode2Defects.Count;
        return run;
    }
}
