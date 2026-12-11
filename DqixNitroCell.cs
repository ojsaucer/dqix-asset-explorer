using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Nitro cell (.ncer) and cell animation (.nanr) resources.
//
// The container is proven on all 246 files of the retail ROM: the four tag bytes are stored
// reversed ("RECN" reads as "NCER"), the byte-order mark is 0xFEFF, the version is 0x0100, the size
// word equals the file length, the header is 16 bytes, and the block table tiles every file exactly.
//
// What is proven inside the blocks: the CEBK cell grid (a count and 8-byte entries) and the ABNK
// three array offsets. What is NOT decoded, and is not guessed here: the cell tile array and the
// animation arrays. Each cell entry has a tile count candidate (tilesX * tilesY) that matches the
// leftover bytes in only 1 of 138 files, so this reader never turns an entry into a tile count, and
// it never presents a frame duration. It exposes the raw array byte lengths instead.
//
// Byte layouts follow research/unidentified/specs/nitro-cell-and-animation.md on the
// research/unidentified branch.
public sealed class DqixNitroBlock
{
    public string Tag;
    public int Offset;
    public int Size;
    public int BodyOffset { get { return Offset + 8; } }
    public int BodySize { get { return Size - 8; } }
}

public sealed class DqixNitroCellEntry
{
    public int Index, TilesX, TilesY, TileOffset;
    // False when a field fails the proven range; the entry is listed and counted, never thrown.
    public bool Valid;
    public string Reason;
}

public sealed class DqixNitroResource
{
    public const int MaxBytes = 16 * 1024 * 1024;
    public string Source;
    public string Magic;
    public int Version, FileSize, HeaderSize, BlockCount;
    public readonly List<DqixNitroBlock> Blocks = new List<DqixNitroBlock>();
    public readonly List<string> Labels = new List<string>();
    public string Uext = String.Empty;
    // True when a proven layout field is off (rule 7 or 9): the file is still accepted, and the
    // reader says which field was off instead of inventing a meaning for it.
    public bool LayoutUnexpected;
    public string LayoutNote = String.Empty;
    public readonly List<string> Open = new List<string>();

    // CEBK
    public int CellCount, MappingMode, CellArrayOffset, SkippedEntries, TileArrayBytes;
    public bool TileArrayDecoded;
    public readonly List<DqixNitroCellEntry> Cells = new List<DqixNitroCellEntry>();

    // ABNK
    public int SequenceCount, Variant, ArrayA, ArrayB, ArrayC;
    public int ArrayABytes, ArrayBBytes, ArrayCBytes;
    public bool AnimationDecoded;

    public bool IsCell { get { return Magic == "NCER"; } }

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { return b[p] | (b[p + 1] << 8); }
    static int I32(byte[] b, int p) { return b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24); }
    static string Hex(byte[] b, int offset, int length)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < length && offset + i < b.Length; i++) text.Append(b[offset + i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        return text.ToString();
    }
    static string Reverse(byte[] b, int p)
    {
        char[] text = new char[4];
        for (int i = 0; i < 4; i++) text[i] = (char)b[p + 3 - i];
        return new string(text);
    }
    static bool Ascii(string tag)
    {
        foreach (char c in tag) if (c < 0x20 || c > 0x7E) return false;
        return true;
    }

    // Rules 1-6 reject; rules 7-9 are accepted states that the caller can read and report.
    public static DqixNitroResource Read(byte[] bytes, string source)
    {
        Need(bytes != null, "Rule 1 (magic): there are no bytes to read.");
        Need(bytes.Length >= 0x10, "Rule 1 (magic): " + bytes.Length + " byte(s) is too short for a Nitro header.");
        Need(bytes.Length <= MaxBytes, "Nitro resource size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        string magic = Reverse(bytes, 0);
        Need(magic == "NCER" || magic == "NANR",
            "Rule 1 (magic): the four bytes are \"" + Hex(bytes, 0, 4) + "\", which reverse to \"" + magic + "\", not NCER or NANR.");
        DqixNitroResource resource = new DqixNitroResource();
        resource.Source = source;
        resource.Magic = magic;
        int mark = U16(bytes, 4), version = U16(bytes, 6);
        Need(mark == 0xFEFF && version == 0x0100,
            "Rule 2 (header): byte-order mark 0x" + mark.ToString("x4", System.Globalization.CultureInfo.InvariantCulture)
            + " and version 0x" + version.ToString("x4", System.Globalization.CultureInfo.InvariantCulture)
            + " are not a Nitro resource; it expects 0xfeff and 0x0100.");
        resource.Version = version;
        resource.FileSize = I32(bytes, 8);
        Need(resource.FileSize == bytes.Length,
            "Rule 3 (file size): the size word says " + resource.FileSize + " byte(s) but the file is " + bytes.Length + " byte(s).");
        resource.HeaderSize = U16(bytes, 0xC);
        Need(resource.HeaderSize == 0x10, "Rule 4 (header size): headerSize is " + resource.HeaderSize + ", expected 16.");
        resource.BlockCount = U16(bytes, 0xE);
        Need(resource.BlockCount == 3, "Rule 4 (header size): blockCount is " + resource.BlockCount + ", expected 3.");

        int offset = resource.HeaderSize;
        for (int n = 0; n < resource.BlockCount; n++)
        {
            Need(offset + 8 <= bytes.Length, "Rule 5 (block at offset " + offset + "): there is no room for a block header.");
            string tag = Reverse(bytes, offset);
            Need(Ascii(tag), "Rule 5 (block at offset " + offset + "): tag \"" + Hex(bytes, offset, 4) + "\" is not four ASCII letters.");
            int size = I32(bytes, offset + 4);
            Need(size >= 8, "Rule 5 (block at offset " + offset + "): size " + size + " is smaller than its own 8-byte header.");
            Need(offset + size <= bytes.Length,
                "Rule 5 (block at offset " + offset + "): the block runs to " + (offset + size) + " but the file is " + bytes.Length + " byte(s).");
            DqixNitroBlock block = new DqixNitroBlock();
            block.Tag = tag; block.Offset = offset; block.Size = size;
            resource.Blocks.Add(block);
            offset += size;
        }
        Need(offset == bytes.Length,
            "Rule 6 (block walk): the blocks end at " + offset + " but the file is " + bytes.Length + " byte(s); the blocks do not tile the file.");
        string expected = magic == "NCER" ? "CEBK" : "ABNK";
        if (resource.Blocks.Count != 3 || resource.Blocks[0].Tag != expected || resource.Blocks[1].Tag != "LABL" || resource.Blocks[2].Tag != "UEXT")
        {
            resource.LayoutUnexpected = true;
            List<string> tags = new List<string>();
            foreach (DqixNitroBlock block in resource.Blocks) tags.Add(block.Tag);
            resource.LayoutNote = "block order is " + String.Join("/", tags.ToArray()) + ", the proven order is " + expected + "/LABL/UEXT";
        }

        foreach (DqixNitroBlock block in resource.Blocks)
        {
            if (block.Tag == "LABL") resource.ReadLabels(bytes, block);
            else if (block.Tag == "UEXT") resource.Uext = Hex(bytes, block.BodyOffset, block.BodySize);
            else if (block.Tag == "CEBK") resource.ReadCells(bytes, block);
            else if (block.Tag == "ABNK") resource.ReadAnimation(bytes, block);
        }
        resource.Open.Add("cell tile array: not decoded");
        resource.Open.Add("cell entry tile count: not proven (tilesX*tilesY fits 1 of 138 files)");
        if (resource.Magic == "NANR") resource.Open.Add("animation arrays: not decoded, so no frame timing is shown");
        return resource;
    }

    // LABL: four zero bytes, then NUL-terminated names. The word at body+0 is zero in every
    // fixture, so the count is derived from the NUL separators, not read as a u16.
    void ReadLabels(byte[] bytes, DqixNitroBlock block)
    {
        int start = block.BodyOffset + 4, end = block.BodyOffset + block.BodySize;
        StringBuilder name = new StringBuilder();
        for (int i = start; i <= end; i++)
        {
            bool atEnd = i == end;
            if (!atEnd && bytes[i] != 0) { name.Append((char)bytes[i]); continue; }
            if (name.Length > 0) Labels.Add(name.ToString());
            name.Length = 0;
        }
    }

    void ReadCells(byte[] bytes, DqixNitroBlock block)
    {
        int body = block.BodyOffset, end = block.BodyOffset + block.BodySize;
        CellCount = U16(bytes, body);
        CellArrayOffset = I32(bytes, body + 4);
        int zero2 = U16(bytes, body + 2), zero12 = I32(bytes, body + 12), zero16 = I32(bytes, body + 16), zero20 = I32(bytes, body + 20);
        MappingMode = I32(bytes, body + 8);
        if (zero2 != 0 || zero12 != 0 || zero16 != 0 || zero20 != 0 || CellArrayOffset != 24)
        {
            LayoutUnexpected = true;
            LayoutNote = "CEBK fields +2/+12/+16/+20 are " + zero2 + "/" + zero12 + "/" + zero16 + "/" + zero20
                + " and cellArrayOffset is " + CellArrayOffset + "; the proven values are 0/0/0/0 and 24";
        }
        int entryStart = body + CellArrayOffset, entryEnd = entryStart + CellCount * 8;
        if (CellArrayOffset < 24 || entryEnd > end)
        {
            // Rule 8's container case: the entry array does not fit, so no entry is listed.
            LayoutUnexpected = true;
            LayoutNote = (LayoutNote.Length > 0 ? LayoutNote + "; " : String.Empty)
                + "the cell entry array of " + CellCount + " entr(ies) at body offset " + CellArrayOffset + " does not fit the block";
            TileArrayBytes = Math.Max(0, end - entryStart);
            return;
        }
        for (int i = 0; i < CellCount; i++)
        {
            DqixNitroCellEntry entry = new DqixNitroCellEntry();
            entry.Index = i;
            entry.TilesX = U16(bytes, entryStart + i * 8);
            entry.TilesY = U16(bytes, entryStart + i * 8 + 2);
            entry.TileOffset = I32(bytes, entryStart + i * 8 + 4);
            if (entry.TilesX < 1 || entry.TilesX > 64) { entry.Valid = false; entry.Reason = "tilesX " + entry.TilesX + " is outside 1..64"; }
            else if (entry.TilesY < 1 || entry.TilesY > 64) { entry.Valid = false; entry.Reason = "tilesY " + entry.TilesY + " is outside 1..64"; }
            else if (entry.TileOffset < 0 || entry.TileOffset >= block.BodySize) { entry.Valid = false; entry.Reason = "tileOffset " + entry.TileOffset + " is outside the block's " + block.BodySize + " body byte(s)"; }
            else entry.Valid = true;
            if (!entry.Valid) SkippedEntries++;
            Cells.Add(entry);
        }
        TileArrayBytes = Math.Max(0, end - entryEnd);
        TileArrayDecoded = false;
    }

    void ReadAnimation(byte[] bytes, DqixNitroBlock block)
    {
        int body = block.BodyOffset;
        SequenceCount = U16(bytes, body);
        Variant = U16(bytes, body + 2);
        ArrayA = I32(bytes, body + 4);
        ArrayB = I32(bytes, body + 8);
        ArrayC = I32(bytes, body + 12);
        bool ok = ArrayA == 24 && ArrayB == 40 && ArrayC >= ArrayB && ArrayC <= block.BodySize;
        if (!ok)
        {
            LayoutUnexpected = true;
            LayoutNote = "ABNK arrays are at " + ArrayA + "/" + ArrayB + "/" + ArrayC + "; the proven values are 24/40 with c inside the block";
        }
        ArrayABytes = ArrayA >= 0 && ArrayB >= ArrayA && ArrayC <= block.BodySize ? ArrayB - ArrayA : 0;
        ArrayBBytes = ArrayA >= 0 && ArrayC >= ArrayB && ArrayC <= block.BodySize ? ArrayC - ArrayB : 0;
        ArrayCBytes = ArrayC >= 0 && ArrayC <= block.BodySize ? block.BodySize - ArrayC : 0;
        AnimationDecoded = false;
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        return text.ToString();
    }

    // The shape from spec section 6: one flat object for a cell, the same keys plus the animation
    // fields for a bank. No extra container is invented.
    public string Json()
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"file\":\"").Append(Escape(Path.GetFileName(Source ?? String.Empty)))
            .Append("\",\"magic\":\"").Append(Magic)
            .Append("\",\"version\":").Append(Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(",\"fileSize\":").Append(FileSize.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(",\"blocks\":[");
        for (int i = 0; i < Blocks.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append("\"").Append(Escape(Blocks[i].Tag)).Append("\"");
        }
        text.Append("]");
        if (IsCell)
        {
            text.Append(",\"cellCount\":").Append(CellCount.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"mappingMode\":").Append(MappingMode.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"cellArrayOffset\":").Append(CellArrayOffset.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"cells\":[");
            for (int i = 0; i < Cells.Count; i++)
            {
                DqixNitroCellEntry entry = Cells[i];
                if (i > 0) text.Append(",");
                text.Append("{\"index\":").Append(entry.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(",\"tilesX\":").Append(entry.TilesX.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(",\"tilesY\":").Append(entry.TilesY.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(",\"tileOffset\":").Append(entry.TileOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("}");
            }
            text.Append("],\"tileArrayBytes\":").Append(TileArrayBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"tileArrayDecoded\":").Append(TileArrayDecoded ? "true" : "false");
        }
        else
        {
            text.Append(",\"sequenceCount\":").Append(SequenceCount.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"variant\":").Append(Variant.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"arrays\":{\"a\":").Append(ArrayA.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"b\":").Append(ArrayB.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"c\":").Append(ArrayC.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("}")
                .Append(",\"animationDecoded\":").Append(AnimationDecoded ? "true" : "false");
        }
        text.Append(",\"labels\":[");
        for (int i = 0; i < Labels.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append("\"").Append(Escape(Labels[i])).Append("\"");
        }
        text.Append("],\"uext\":\"").Append(Escape(Uext)).Append("\",\"state\":\"").Append(Escape(State())).Append("\"}");
        return text.ToString();
    }

    // "named" is the normal state; anything proven-but-off is spelled out, never hidden.
    public string State()
    {
        string state = "named";
        if (LayoutUnexpected) state += ", layout unexpected";
        if (SkippedEntries > 0) state += ", " + SkippedEntries + " cell entr" + (SkippedEntries == 1 ? "y" : "ies") + " skipped";
        return state;
    }

    // One line, in the shape spec section 6 gives for a cell and the same fields for a bank.
    public string Summary()
    {
        string name = Path.GetFileName(Source ?? String.Empty);
        if (IsCell)
            return name + ": " + CellCount + " cell(s), tile array not decoded, " + Labels.Count + " label(s), mapping mode " + MappingMode + ".";
        return name + ": " + SequenceCount + " sequence(s), animation not decoded, " + Labels.Count + " label(s), variant " + Variant + ".";
    }
}
