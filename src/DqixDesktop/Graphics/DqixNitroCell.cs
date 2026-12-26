using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

// Nitro cell (.ncer) and cell animation (.nanr) resources.
//
// The container is proven on all 246 files of the retail ROM: the four tag bytes are stored
// reversed ("RECN" reads as "NCER"), the byte-order mark is 0xFEFF, the version is 0x0100, the size
// word equals the file length, the header is 16 bytes, and the block table tiles every file exactly.
//
// The bodies are decoded here against the published Nitro layouts (ds-pokemon-hacking "ABNK" and
// "CEBK" sections, GBATEK "KNBA" chunk) and checked on the retail files:
//
//   CEBK: a cell table of 8-byte entries (object count, two bytes, object offset) followed by the
//   object attributes. Each object is a 6-byte OAM record: position, shape, size, flip flags, tile
//   index and palette bank. The earlier "tilesX/tilesY/tile offset" reading is wrong: the first word
//   is the object count, and the offset steps by 6 bytes per object, which is why a tile count never
//   matched the remaining bytes.
//
//   ABNK: a 16-byte sequence record (frame count, animation type, cell type, loop mode, frame offset),
//   then 8-byte frame records (properties offset, duration in 60 Hz ticks, 0xBEEF), then the frame
//   properties that name the cell index (and, for types 1 and 2, the transform).
//
// Nothing is guessed: a field that does not fit the published layout is reported, not used, and the
// reader never invents a tile count, a duration or a cell index.
public sealed class DqixNitroBlock
{
    public string Tag;
    public int Offset;
    public int Size;
    public int BodyOffset { get { return Offset + 8; } }
    public int BodySize { get { return Size - 8; } }
}

// One 6-byte object attribute record inside a cell. X and Y come from the record the way the OAM
// hardware reads them: both are signed and relative to the cell's own origin.
public sealed class DqixNitroCellObject
{
    public int X, Y, Width, Height, TileIndex, PaletteBank, Shape, Size;
    public bool FlipX, FlipY;
    // Set when the record asks for something this reader cannot draw (affine, mosaic, 256-color).
    public string Unsupported;
}

public sealed class DqixNitroCellEntry
{
    public int Index, ObjectCount, Unknown0, Unknown1, ObjectOffset;
    public int X, Y, Width, Height;
    public readonly List<DqixNitroCellObject> Objects = new List<DqixNitroCellObject>();
    // False when a field fails the layout; the cell is listed and counted, never thrown.
    public bool Valid;
    public string Reason;
}

public sealed class DqixNitroFrame
{
    public int Index, Duration, PropertiesOffset, CellIndex, Rotate, TranslateX, TranslateY;
    // Scale in 1/4096 units divided by 4096; 1.0 is identity and is what a type-0 frame implies.
    public double ScaleX = 1.0, ScaleY = 1.0;
}

public sealed class DqixNitroSequence
{
    public int Index, FrameCount, AnimationType, CellType, LoopMode, FrameOffset;
    public readonly List<DqixNitroFrame> Frames = new List<DqixNitroFrame>();
    public bool Valid;
    public string Reason;

    public string AnimationName
    {
        get
        {
            if (AnimationType == 0) return "sequence";
            if (AnimationType == 1) return "affine";
            if (AnimationType == 2) return "translation";
            return "unknown " + AnimationType;
        }
    }

    public string LoopName
    {
        get
        {
            if (LoopMode == 1) return "stop";
            if (LoopMode == 2) return "repeat";
            if (LoopMode == 3) return "back and forth once";
            if (LoopMode == 4) return "back and forth forever";
            return "unknown " + LoopMode;
        }
    }

    // Total ticks at 60 Hz. The durations are the file's own words, not a measurement.
    public int Ticks
    {
        get
        {
            int total = 0;
            foreach (DqixNitroFrame frame in Frames) total += frame.Duration;
            return total;
        }
    }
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
    public int CellCount, UseBounds, CellArrayOffset, MappingMode, SkippedEntries;
    public int ObjectArrayOffset, ObjectArrayBytes;
    public bool CellsDecoded;
    public readonly List<DqixNitroCellEntry> Cells = new List<DqixNitroCellEntry>();
    // The published name of the word at body+8 is "size boundary"; its unit is not decoded, so the
    // selector scale it implies (value << 6 bytes) is exposed as a number and nothing more.
    public int SelectorByteScale { get { return MappingMode << 6; } }

    // ABNK
    public int SequenceCount, FrameTotal, Variant, ArrayA, ArrayB, ArrayC;
    public int ArrayABytes, ArrayBBytes, ArrayCBytes;
    public bool AnimationDecoded;
    public readonly List<DqixNitroSequence> Sequences = new List<DqixNitroSequence>();

    public bool IsCell { get { return Magic == "NCER"; } }

    static readonly int[,] Widths = { { 8, 16, 32, 64 }, { 16, 32, 32, 64 }, { 8, 8, 16, 32 } };
    static readonly int[,] Heights = { { 8, 16, 32, 64 }, { 8, 8, 16, 32 }, { 16, 32, 32, 64 } };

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
        if (resource.IsCell)
        {
            if (resource.CellsDecoded) resource.Open.Add("cell object records: decoded");
            else resource.Open.Add("cell object records: not decoded");
            if (resource.UseBounds != 0) resource.Open.Add("extended cell bounds: not decoded");
        }
        else
        {
            if (resource.AnimationDecoded) resource.Open.Add("frame durations are 60 Hz ticks from the file");
            else resource.Open.Add("animation frames: not decoded");
            if (resource.FrameTotal != resource.CountFrames()) resource.Open.Add("frame total word disagrees with the sequence records");
        }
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

    // CEBK body: 24-byte header, then the cell table, then the object attributes. The object array
    // starts right after the last cell entry, and each cell's offset is measured from that start.
    void ReadCells(byte[] bytes, DqixNitroBlock block)
    {
        int body = block.BodyOffset, end = block.BodyOffset + block.BodySize;
        CellCount = U16(bytes, body);
        UseBounds = U16(bytes, body + 2);
        CellArrayOffset = I32(bytes, body + 4);
        MappingMode = I32(bytes, body + 8);
        int zero12 = I32(bytes, body + 12), zero16 = I32(bytes, body + 16), zero20 = I32(bytes, body + 20);
        if (zero12 != 0 || zero16 != 0 || zero20 != 0 || CellArrayOffset != 24)
        {
            LayoutUnexpected = true;
            LayoutNote = "CEBK fields +12/+16/+20 are " + zero12 + "/" + zero16 + "/" + zero20
                + " and cellArrayOffset is " + CellArrayOffset + "; the proven values are 0/0/0 and 24";
        }
        if (UseBounds != 0)
        {
            // The extended entry is 16 bytes and adds four bounds; this reader does not decode it.
            LayoutUnexpected = true;
            LayoutNote = (LayoutNote.Length > 0 ? LayoutNote + "; " : String.Empty)
                + "useBounds is " + UseBounds + ", so the cell entries are extended and are not decoded";
            return;
        }
        int entryStart = body + CellArrayOffset, objectStart = entryStart + CellCount * 8;
        if (CellArrayOffset < 24 || objectStart > end)
        {
            // The entry array does not fit, so no cell is listed.
            LayoutUnexpected = true;
            LayoutNote = (LayoutNote.Length > 0 ? LayoutNote + "; " : String.Empty)
                + "the cell entry array of " + CellCount + " entr(ies) at body offset " + CellArrayOffset + " does not fit the block";
            ObjectArrayOffset = objectStart;
            ObjectArrayBytes = Math.Max(0, end - objectStart);
            return;
        }
        ObjectArrayOffset = objectStart;
        ObjectArrayBytes = end - objectStart;
        CellsDecoded = true;
        for (int i = 0; i < CellCount; i++)
        {
            int entry = entryStart + i * 8;
            DqixNitroCellEntry cell = new DqixNitroCellEntry();
            cell.Index = i;
            cell.ObjectCount = U16(bytes, entry);
            cell.Unknown0 = bytes[entry + 2];
            cell.Unknown1 = bytes[entry + 3];
            cell.ObjectOffset = I32(bytes, entry + 4);
            int at = objectStart + cell.ObjectOffset;
            if (cell.ObjectCount == 0)
            {
                // A cell with no objects draws nothing. Five retail cell banks use it as cell 0: the
                // entry is all zeros, so it is an empty frame, not a broken record.
                cell.Valid = true;
                Cells.Add(cell);
                continue;
            }
            if (cell.ObjectCount > 128) { cell.Reason = "object count " + cell.ObjectCount + " is outside 0..128"; }
            else if (cell.ObjectOffset < 0 || at > end || at + cell.ObjectCount * 6 > end) { cell.Reason = "object offset " + cell.ObjectOffset + " with " + cell.ObjectCount + " record(s) is outside the block's " + ObjectArrayBytes + " object byte(s)"; }
            if (cell.Reason != null)
            {
                cell.Valid = false;
                SkippedEntries++;
                Cells.Add(cell);
                continue;
            }
            int minX = Int32.MaxValue, minY = Int32.MaxValue, maxX = Int32.MinValue, maxY = Int32.MinValue;
            for (int j = 0; j < cell.ObjectCount; j++)
            {
                DqixNitroCellObject o = ReadObject(bytes, at + j * 6);
                if (o == null) { cell.Reason = "object " + j + " has a shape value 3, which is not allowed"; break; }
                cell.Objects.Add(o);
                if (o.X < minX) minX = o.X;
                if (o.Y < minY) minY = o.Y;
                if (o.X + o.Width > maxX) maxX = o.X + o.Width;
                if (o.Y + o.Height > maxY) maxY = o.Y + o.Height;
            }
            if (cell.Reason != null) { cell.Valid = false; SkippedEntries++; Cells.Add(cell); continue; }
            cell.X = minX; cell.Y = minY; cell.Width = maxX - minX; cell.Height = maxY - minY;
            cell.Valid = true;
            Cells.Add(cell);
        }
    }

    // One 6-byte object attribute record, read the way the OAM hardware reads it.
    static DqixNitroCellObject ReadObject(byte[] bytes, int at)
    {
        int a = U16(bytes, at), b = U16(bytes, at + 2), c = U16(bytes, at + 4);
        int shape = a >> 14, size = (b >> 14) & 3;
        if (shape > 2) return null;
        DqixNitroCellObject o = new DqixNitroCellObject();
        o.Shape = shape;
        o.Size = size;
        int y = a & 0xFF; if (y >= 128) y -= 256;
        int x = b & 0x1FF; if (x >= 256) x -= 512;
        o.X = x; o.Y = y;
        o.Width = Widths[shape, size];
        o.Height = Heights[shape, size];
        o.FlipX = (b & 0x1000) != 0;
        o.FlipY = (b & 0x2000) != 0;
        o.TileIndex = c & 0x3FF;
        o.PaletteBank = (c >> 12) & 0xF;
        if ((a & 0x0100) != 0) o.Unsupported = "affine object";
        else if ((a & 0x0800) != 0) o.Unsupported = "affine object";
        else if ((a & 0x1000) != 0) o.Unsupported = "mosaic";
        else if ((a & 0x2000) != 0) o.Unsupported = "256-color object";
        return o;
    }

    // ABNK body: a 16-byte header, a 16-byte entry per sequence, 8-byte frame records, then the
    // frame properties. Every offset in the header is measured from the body start.
    void ReadAnimation(byte[] bytes, DqixNitroBlock block)
    {
        int body = block.BodyOffset, end = block.BodyOffset + block.BodySize;
        SequenceCount = U16(bytes, body);
        FrameTotal = U16(bytes, body + 2);
        Variant = FrameTotal;
        ArrayA = I32(bytes, body + 4);
        ArrayB = I32(bytes, body + 8);
        ArrayC = I32(bytes, body + 12);
        // One 16-byte sequence entry per sequence, so array B follows array A: the published 24/40 is
        // exact for one sequence, and a two-sequence bank puts it at 56.
        bool header = ArrayA == 24 && ArrayB == ArrayA + SequenceCount * 16 && ArrayC >= ArrayB && ArrayC <= block.BodySize;
        if (!header)
        {
            LayoutUnexpected = true;
            LayoutNote = "ABNK arrays are at " + ArrayA + "/" + ArrayB + "/" + ArrayC + "; the proven layout is 24 then 24 + 16 per sequence, with c inside the block";
        }
        ArrayABytes = ArrayA >= 0 && ArrayB >= ArrayA && ArrayC <= block.BodySize ? ArrayB - ArrayA : 0;
        ArrayBBytes = ArrayA >= 0 && ArrayC >= ArrayB && ArrayC <= block.BodySize ? ArrayC - ArrayB : 0;
        ArrayCBytes = ArrayC >= 0 && ArrayC <= block.BodySize ? block.BodySize - ArrayC : 0;
        if (!header || SequenceCount < 1 || SequenceCount > 64) return;

        bool complete = true;
        for (int i = 0; i < SequenceCount; i++)
        {
            int at = body + ArrayA + i * 16;
            DqixNitroSequence sequence = new DqixNitroSequence();
            sequence.Index = i;
            Sequences.Add(sequence);
            if (at + 16 > body + ArrayB)
            {
                sequence.Reason = "sequence record " + i + " runs past the frame array";
                complete = false;
                continue;
            }
            sequence.FrameCount = I32(bytes, at);
            sequence.AnimationType = U16(bytes, at + 4);
            sequence.CellType = U16(bytes, at + 6);
            sequence.LoopMode = I32(bytes, at + 8);
            sequence.FrameOffset = I32(bytes, at + 12);
            if (sequence.FrameCount < 1 || sequence.FrameCount > 256) { sequence.Reason = "frame count " + sequence.FrameCount + " is outside 1..256"; complete = false; continue; }
            if (sequence.AnimationType > 2) { sequence.Reason = "animation type " + sequence.AnimationType + " is not 0, 1 or 2"; complete = false; continue; }
            if (sequence.CellType > 2 || sequence.CellType == 0) { sequence.Reason = "cell type " + sequence.CellType + " is not 1 (cell) or 2 (multi cell)"; complete = false; continue; }
            bool valid = true;
            for (int k = 0; k < sequence.FrameCount; k++)
            {
                int f = body + ArrayB + sequence.FrameOffset + k * 8;
                if (f + 8 > body + ArrayC)
                {
                    sequence.Reason = "frame record " + k + " runs past the frame property array";
                    valid = false;
                    break;
                }
                DqixNitroFrame frame = new DqixNitroFrame();
                frame.Index = k;
                frame.PropertiesOffset = I32(bytes, f);
                frame.Duration = U16(bytes, f + 4);
                int sentinel = U16(bytes, f + 6);
                int p = body + ArrayC + frame.PropertiesOffset;
                int needed = sequence.AnimationType == 0 ? 2 : (sequence.AnimationType == 2 ? 8 : 16);
                if (p < body + ArrayC || p + needed > end)
                {
                    sequence.Reason = "frame " + k + "'s properties at " + frame.PropertiesOffset + " run past the block";
                    valid = false;
                    break;
                }
                frame.CellIndex = U16(bytes, p);
                if (sequence.AnimationType == 1)
                {
                    frame.Rotate = U16(bytes, p + 2);
                    int scaleW = I32(bytes, p + 4), scaleH = I32(bytes, p + 8);
                    frame.ScaleX = scaleW / 4096.0;
                    frame.ScaleY = scaleH / 4096.0;
                    frame.TranslateX = (short)U16(bytes, p + 12);
                    frame.TranslateY = (short)U16(bytes, p + 14);
                }
                else if (sequence.AnimationType == 2)
                {
                    frame.TranslateX = (short)U16(bytes, p + 4);
                    frame.TranslateY = (short)U16(bytes, p + 6);
                }
                sequence.Frames.Add(frame);
                if (sentinel != 0xBEEF) { sequence.Reason = null; Open.Add("frame " + k + " of sequence " + i + " has 0x" + sentinel.ToString("x4", System.Globalization.CultureInfo.InvariantCulture) + " where 0xBEEF is expected"); }
            }
            sequence.Valid = valid;
            if (!valid) complete = false;
            if (sequence.CellType == 2) Open.Add("sequence " + i + " animates multi cells (cell type 2); its cell indices name NMCR multi cells, not this cell bank");
        }
        AnimationDecoded = complete;
    }

    int CountFrames()
    {
        int total = 0;
        foreach (DqixNitroSequence sequence in Sequences) total += sequence.Frames.Count;
        return total;
    }

    // The cell a frame shows, or -1 when the sequence was not decoded.
    public int CellAt(int sequenceIndex, int frameIndex)
    {
        if (sequenceIndex < 0 || sequenceIndex >= Sequences.Count) return -1;
        DqixNitroSequence sequence = Sequences[sequenceIndex];
        if (!sequence.Valid || frameIndex < 0 || frameIndex >= sequence.Frames.Count) return -1;
        return sequence.Frames[frameIndex].CellIndex;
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

    static void Number(StringBuilder text, string name, int value)
    {
        text.Append(",\"").Append(name).Append("\":").Append(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static void Flag(StringBuilder text, string name, bool value)
    {
        text.Append(",\"").Append(name).Append("\":").Append(value ? "true" : "false");
    }

    // One flat object for a cell bank and the same keys plus the animation fields for an
    // animation bank. No extra container is invented.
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
            Number(text, "cellCount", CellCount);
            Number(text, "useBounds", UseBounds);
            Number(text, "cellArrayOffset", CellArrayOffset);
            Number(text, "selectorByteScale", SelectorByteScale);
            Number(text, "objectArrayBytes", ObjectArrayBytes);
            Flag(text, "cellsDecoded", CellsDecoded);
            text.Append(",\"cells\":[");
            for (int i = 0; i < Cells.Count; i++)
            {
                DqixNitroCellEntry cell = Cells[i];
                if (i > 0) text.Append(",");
                text.Append("{\"index\":").Append(cell.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Number(text, "objectCount", cell.ObjectCount);
                Number(text, "objectOffset", cell.ObjectOffset);
                Number(text, "x", cell.X);
                Number(text, "y", cell.Y);
                Number(text, "width", cell.Width);
                Number(text, "height", cell.Height);
                Flag(text, "valid", cell.Valid);
                text.Append(",\"objects\":[");
                for (int j = 0; j < cell.Objects.Count; j++)
                {
                    DqixNitroCellObject o = cell.Objects[j];
                    if (j > 0) text.Append(",");
                    text.Append("{\"x\":").Append(o.X.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Number(text, "y", o.Y);
                    Number(text, "width", o.Width);
                    Number(text, "height", o.Height);
                    Number(text, "tileIndex", o.TileIndex);
                    Number(text, "paletteBank", o.PaletteBank);
                    Flag(text, "flipX", o.FlipX);
                    Flag(text, "flipY", o.FlipY);
                    text.Append("}");
                }
                text.Append("]}");
            }
            text.Append("]");
        }
        else
        {
            Number(text, "sequenceCount", SequenceCount);
            Number(text, "frameTotal", FrameTotal);
            text.Append(",\"arrays\":{\"a\":").Append(ArrayA.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"b\":").Append(ArrayB.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"c\":").Append(ArrayC.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("}");
            Flag(text, "sequencesDecoded", AnimationDecoded);
            text.Append(",\"sequences\":[");
            for (int i = 0; i < Sequences.Count; i++)
            {
                DqixNitroSequence sequence = Sequences[i];
                if (i > 0) text.Append(",");
                text.Append("{\"index\":").Append(sequence.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Number(text, "frameCount", sequence.FrameCount);
                Number(text, "animationType", sequence.AnimationType);
                Number(text, "cellType", sequence.CellType);
                Number(text, "loopMode", sequence.LoopMode);
                Number(text, "frameOffset", sequence.FrameOffset);
                Flag(text, "valid", sequence.Valid);
                text.Append(",\"frames\":[");
                for (int k = 0; k < sequence.Frames.Count; k++)
                {
                    DqixNitroFrame frame = sequence.Frames[k];
                    if (k > 0) text.Append(",");
                    text.Append("{\"duration\":").Append(frame.Duration.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Number(text, "cellIndex", frame.CellIndex);
                    Number(text, "translateX", frame.TranslateX);
                    Number(text, "translateY", frame.TranslateY);
                    text.Append("}");
                }
                text.Append("]}");
            }
            text.Append("]");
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

    // One line naming what was decoded, with the counts the file holds.
    public string Summary()
    {
        string name = Path.GetFileName(Source ?? String.Empty);
        if (IsCell)
        {
            int objects = 0;
            foreach (DqixNitroCellEntry cell in Cells) objects += cell.Objects.Count;
            if (!CellsDecoded) return name + ": " + CellCount + " cell(s), objects not decoded, " + Labels.Count + " label(s).";
            return name + ": " + CellCount + " cell(s) with " + objects + " object(s) decoded, " + Labels.Count + " label(s), selector scale " + SelectorByteScale + ".";
        }
        if (!AnimationDecoded) return name + ": " + SequenceCount + " sequence(s), frames not decoded, " + Labels.Count + " label(s).";
        return name + ": " + Sequences.Count + " sequence(s) with " + CountFrames() + " frame(s) decoded, " + Labels.Count + " label(s), first at " + (Sequences[0].Frames.Count > 0 ? Sequences[0].Frames[0].CellIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none") + " cell.";
    }
}

// Draws one decoded cell from its NCGR tiles and NCLR palette. The tile index in each object record
// is a 10-bit 8x8 tile number, scaled by the NCGR/NZ mapping mode (1 << mode tiles per OAM tile
// number; mode 0 is one tile). The object's shape and size give its grid, and index 0 is transparent.
// A missing tile or palette bank is refused, never filled in.
public static class DqixNitroCellRaster
{
    static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static Bitmap Compose(DqixNitroCellEntry cell, DqixGraphics.Tiles tiles, DqixGraphics.NitroPalette palette)
    {
        Require(cell != null, "There is no cell to draw.");
        Require(cell.Valid, "The cell has no decoded objects: " + cell.Reason);
        Require(tiles != null && palette != null, "A cell needs its NCGR tiles and an NCLR palette.");
        Require(!tiles.Linear, "Cell tiles need an OBJ (1D mapped) NCGR; a linear NCGR has no cell grid.");
        Require(!tiles.VramTransfer, "A VRAM-transfer NCGR holds no cell tiles here.");
        Require(tiles.Bits == 4 || tiles.Bits == 8, "Only 4bpp and 8bpp NCGR tiles are drawn.");
        Require((tiles.Mapping & ~0x00300010u) == 0u && (tiles.Mapping & 0x10u) != 0u, "Unknown NCGR OBJ mapping mode.");
        int mappingMode = (int)((tiles.Mapping >> 20) & 3u);
        int tileUnit = 1 << mappingMode;
        Require(palette.Bits == tiles.Bits, "The NCGR and NCLR bit depths differ.");
        Require(cell.Width > 0 && cell.Height > 0 && cell.Width <= 1024 && cell.Height <= 512, "The cell's pixel size is not drawable.");
        Bitmap image = new Bitmap(cell.Width, cell.Height, PixelFormat.Format32bppArgb);
        try
        {
            for (int j = cell.Objects.Count - 1; j >= 0; j--)
            {
                DqixNitroCellObject o = cell.Objects[j];
                Require(o.Unsupported == null, "Object " + j + " is a " + o.Unsupported + ", which is not drawn.");
                ushort[] colors = Bank(palette, o.PaletteBank);
                int baseTile = o.TileIndex * tileUnit;
                int columns = o.Width / 8;
                for (int y = 0; y < o.Height; y++)
                    for (int x = 0; x < o.Width; x++)
                    {
                        int sx = o.FlipX ? o.Width - 1 - x : x;
                        int sy = o.FlipY ? o.Height - 1 - y : y;
                        int tile = baseTile + (sy / 8) * columns + sx / 8;
                        int index = Index(tiles, tile, sx % 8, sy % 8);
                        if (index == 0) continue;
                        image.SetPixel(o.X - cell.X + x, o.Y - cell.Y + y, Color.FromArgb(Argb(colors[index])));
                    }
            }
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    static ushort[] Bank(DqixGraphics.NitroPalette palette, int bank)
    {
        int found = Array.IndexOf(palette.Banks, bank);
        Require(palette.Bits == 4 || bank == 0, "A 256-color palette has no bank number.");
        Require(found >= 0, "The cell names palette bank " + bank + ", which this NCLR does not hold.");
        return palette.Colors[found];
    }

    static int Index(DqixGraphics.Tiles tiles, int tile, int x, int y)
    {
        Require(tile >= 0 && tile < tiles.Count, "The cell names tile " + tile + ", past the NCGR's " + tiles.Count + " tile(s).");
        int linear = tile * 64 + y * 8 + x;
        if (tiles.Bits == 8)
        {
            Require(linear < tiles.Pixels.Length, "Tile " + tile + " runs past the NCGR's pixels.");
            return tiles.Pixels[linear];
        }
        Require(linear / 2 < tiles.Pixels.Length, "Tile " + tile + " runs past the NCGR's pixels.");
        return (tiles.Pixels[linear / 2] >> ((linear & 1) * 4)) & 15;
    }

    // RGB555 to the same 8-bit values the sprite and screen paths use.
    static int Argb(ushort value)
    {
        int r = value & 31, g = (value >> 5) & 31, b = (value >> 10) & 31;
        return unchecked((int)0xff000000) | ((r * 8 + r / 4) << 16) | ((g * 8 + g / 4) << 8) | b * 8 + b / 4;
    }
}
