// Format references: https://github.com/DQIX/wiki/blob/main/{Sprites,Pac,Menu-Backgrounds}.md
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class DqixGraphics
{
    public sealed class Part
    {
        public int X, Y, Width, Height;
        public byte[] Pixels;
        public int PixelOffset = -1;
    }
    public sealed class Frame
    {
        public int Width, Height;
        public List<Part> Parts = new List<Part>();
    }
    public sealed class Sprite
    {
        public List<Frame> Frames = new List<Frame>();
        public ushort[] Palette;
        public int Version, Bits, PaletteOffset, TrailingBytes;
    }
    public sealed class Tiles
    {
        public int Count, Width, Height, Bits;
        public byte[] Pixels;
        public bool Linear, DisplayDimensions, VramTransfer;
        public uint Mapping;
        public int PixelOffset = -1;
    }
    public sealed class NitroPalette
    {
        public int Bits;
        public bool Extended;
        public int[] Banks;
        public ushort[][] Colors;
    }
    public sealed class Screen
    {
        public int Width, Height;
        public ushort[] Entries;
        public int ColorMode = -1;
    }
    public sealed class PacEntry
    {
        public string Name;
        public byte[] Data;
        public uint Unknown;
        public int Index, RecordOffset, DataOffset, Stride;
        public byte[] NameBytes;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    static void Bounds(byte[] data, int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && offset <= data.Length - length,
            "Truncated data or invalid length at offset " + offset + ".");
    }
    static ushort U16(byte[] data, int offset)
    {
        Bounds(data, offset, 2);
        return (ushort)(data[offset] | data[offset + 1] << 8);
    }
    static uint U32(byte[] data, int offset)
    {
        Bounds(data, offset, 4);
        return (uint)(data[offset] | data[offset + 1] << 8 |
            data[offset + 2] << 16 | data[offset + 3] << 24);
    }
    static int Length(uint value)
    {
        Require(value <= Int32.MaxValue, "Length exceeds supported bounds.");
        return (int)value;
    }
    static byte[] Slice(byte[] data, int offset, int length)
    {
        Bounds(data, offset, length);
        byte[] result = new byte[length];
        Buffer.BlockCopy(data, offset, result, 0, length);
        return result;
    }
    static void Magic(byte[] data, string magic)
    {
        Bounds(data, 0, 4);
        Require(Encoding.ASCII.GetString(data, 0, 4) == magic, "Expected " + magic + " magic.");
    }
    static void Dimensions(int width, int height)
    {
        Require(width > 0 && height > 0 && width <= 8192 && height <= 8192 &&
            (long)width * height <= 16777216, "Invalid or excessive image dimensions.");
    }
    public static int Color555(ushort color)
    {
        int r = color & 31, g = (color >> 5) & 31, b = (color >> 10) & 31;
        return unchecked((int)0xff000000) | ((r << 3 | r >> 2) << 16) |
            ((g << 3 | g >> 2) << 8) | (b << 3 | b >> 2);
    }
    static Bitmap BitmapFrom(int width, int height, int[] pixels)
    {
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; y++)
                    Marshal.Copy(pixels, y * width, IntPtr.Add(bits.Scan0, y * bits.Stride), width);
            }
            finally { bitmap.UnlockBits(bits); }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }
    public static Sprite ReadSprite(byte[] data)
    {
        int count = U16(data, 0);
        Require(count > 0 && count <= 4096, "Invalid sprite frame count.");
        Sprite sprite = new Sprite();
        sprite.Version = U16(data, 2);
        Require(sprite.Version == 3 || sprite.Version == 4, "Unsupported sprite version (expected 3 or 4).");
        // Local n001a_test/dqa_rox version-4 files walk cleanly as 8bpp to 256-color palettes.
        sprite.Bits = sprite.Version == 3 ? 4 : 8;
        int offset = 4;
        long totalPixels = 0;
        for (int f = 0; f < count; f++)
        {
            Frame frame = new Frame();
            frame.Width = U16(data, offset);
            frame.Height = U16(data, offset + 2);
            Dimensions(frame.Width, frame.Height);
            totalPixels += (long)frame.Width * frame.Height;
            Require(totalPixels <= 268435456, "Sprite exceeds total frame pixel limit.");
            int parts = U16(data, offset + 4);
            Require(U16(data, offset + 6) == 0, "Unknown sprite frame reserved field.");
            offset += 8;
            for (int p = 0; p < parts; p++)
            {
                Part part = new Part();
                part.X = unchecked((short)U16(data, offset));
                part.Y = unchecked((short)U16(data, offset + 2));
                int wx = U16(data, offset + 4), hy = U16(data, offset + 6);
                // Runtime stores 8 << selector; English dqa sprites include exponent 5.
                Require(wx <= 7 && hy <= 7, "Sprite part exponent exceeds bounded native dimensions.");
                part.Width = 8 << wx;
                part.Height = 8 << hy;
                offset += 8;
                int size = part.Width * part.Height * sprite.Bits / 8;
                part.PixelOffset = offset;
                part.Pixels = Slice(data, offset, size);
                offset += size;
                frame.Parts.Add(part);
            }
            sprite.Frames.Add(frame);
        }
        sprite.PaletteOffset = offset;
        int colors = Length(U32(data, offset));
        offset += 4;
        Require(colors > 0 && colors <= 256, "Invalid sprite palette count.");
        Bounds(data, offset, colors * 2);
        sprite.Palette = new ushort[colors];
        for (int i = 0; i < colors; i++) sprite.Palette[i] = U16(data, offset + i * 2);
        sprite.TrailingBytes = data.Length - offset - colors * 2;
        return sprite;
    }
    public static Bitmap RenderFrame(Sprite sprite, int frameIndex)
    {
        Require(frameIndex >= 0 && frameIndex < sprite.Frames.Count, "Frame index out of bounds.");
        Frame frame = sprite.Frames[frameIndex];
        int[] pixels = new int[frame.Width * frame.Height];
        foreach (Part part in frame.Parts)
        {
            for (int y = 0; y < part.Height; y++)
                for (int x = 0; x < part.Width; x++)
                {
                    int linear = y * part.Width + x;
                    int index = sprite.Bits == 8 ? part.Pixels[linear] :
                        (part.Pixels[linear / 2] >> ((linear & 1) * 4)) & 15;
                    int dx = part.X + x, dy = part.Y + y;
                    // Out-of-palette SPR pixels do not draw over earlier parts.
                    if (index != 0 && index < sprite.Palette.Length &&
                        dx >= 0 && dx < frame.Width && dy >= 0 && dy < frame.Height)
                        pixels[dy * frame.Width + dx] = Color555(sprite.Palette[index]);
                }
        }
        return BitmapFrom(frame.Width, frame.Height, pixels);
    }
    public static Tiles ReadTiles(byte[] data)
    {
        Magic(data, "CHAR");
        Tiles tiles = new Tiles();
        tiles.Count = U16(data, 4);
        tiles.Width = U16(data, 6);
        tiles.Height = U16(data, 8);
        int flag = U16(data, 10);
        Require(flag == 0x7c00 || flag == 0x7c01, "Unknown CHAR bit-depth flag.");
        tiles.Bits = flag == 0x7c00 ? 4 : 8;
        Dimensions(tiles.Width * 8, tiles.Height * 8);
        Require(tiles.Count == tiles.Width * tiles.Height, "CHAR tile count does not match dimensions.");
        int size = Length(U32(data, 12));
        Require(size == tiles.Count * (tiles.Bits == 4 ? 32 : 64), "CHAR byte count mismatch.");
        Require((long)data.Length == 16L + size, "CHAR file length mismatch.");
        tiles.Pixels = Slice(data, 16, size);
        tiles.PixelOffset = 16;
        return tiles;
    }
    public static ushort[] ReadPalette(byte[] data)
    {
        Magic(data, "PALT");
        int size = Length(U32(data, 8));
        Require(size > 0 && size <= 512 && size % 2 == 0 &&
            (long)data.Length == 12L + size, "Invalid PALT byte count.");
        ushort[] colors = new ushort[size / 2];
        for (int i = 0; i < colors.Length; i++) colors[i] = U16(data, 12 + i * 2);
        return colors;
    }
    public static Screen ReadScreen(byte[] data)
    {
        Magic(data, "SCRN");
        Screen screen = new Screen();
        screen.Width = U16(data, 4);
        screen.Height = U16(data, 6);
        Dimensions(screen.Width * 8, screen.Height * 8);
        int count = screen.Width * screen.Height;
        int size = Length(U32(data, 12));
        Require(size == count * 2 && (long)data.Length == 16L + size, "SCRN byte count mismatch.");
        screen.Entries = new ushort[count];
        for (int i = 0; i < count; i++) screen.Entries[i] = U16(data, 16 + i * 2);
        return screen;
    }
    // Offsets, flags, sparse PCMP banks and screen panel order verified against:
    // github.com/Garhoogin/NitroPaint: object/Nitro{Character,Palette,Screen}.c
    // github.com/pleonex/tinke: Plugins/Images/Images/{NCGR,NCLR,NSCR}.cs
    static Dictionary<string, byte[]> NitroBlocks(byte[] data, string magic, params string[] allowed)
    {
        Magic(data, magic);
        Require(U16(data, 4) == 0xfeff, "Unsupported Nitro byte order.");
        int version = U16(data, 6);
        Require(version == 0x100 || version == 0x101, "Unsupported Nitro resource version.");
        Require(U32(data, 8) == data.Length && U16(data, 12) == 16, "Invalid Nitro file/header size.");
        int count = U16(data, 14), offset = 16;
        Require(count > 0 && count <= 16, "Invalid Nitro block count.");
        Dictionary<string, byte[]> blocks = new Dictionary<string, byte[]>();
        for (int i = 0; i < count; i++)
        {
            Bounds(data, offset, 8);
            string name = Encoding.ASCII.GetString(data, offset, 4);
            int size = Length(U32(data, offset + 4));
            Require(size >= 8, "Invalid Nitro block size.");
            Bounds(data, offset, size);
            Require(Array.IndexOf(allowed, name) >= 0 && !blocks.ContainsKey(name),
                "Unknown or duplicate Nitro block: " + name);
            blocks.Add(name, Slice(data, offset + 8, size - 8));
            offset += size;
        }
        Require(offset == data.Length, "Nitro block lengths do not cover the resource.");
        return blocks;
    }
    public static Tiles ReadNcgr(byte[] data)
    {
        Dictionary<string, byte[]> blocks = NitroBlocks(data, "RGCN", "RAHC", "SOPC");
        Require(blocks.ContainsKey("RAHC"), "NCGR is missing RAHC.");
        byte[] chars = blocks["RAHC"];
        Bounds(chars, 0, 24);
        Tiles tiles = new Tiles();
        tiles.Height = U16(chars, 0);
        tiles.Width = U16(chars, 2);
        uint format = U32(chars, 4), flags = U32(chars, 12);
        Require(format == 3 || format == 4, "NCGR supports only PLTT16/PLTT256 pixels.");
        Require((flags & ~0x101U) == 0, "Unknown NCGR character-format flags.");
        tiles.Bits = format == 3 ? 4 : 8;
        tiles.Linear = (flags & 255) == 1;
        tiles.VramTransfer = (flags & 256) != 0;
        tiles.Mapping = U32(chars, 8);
        Require(tiles.Mapping == 0 || tiles.Mapping == 0x10 || tiles.Mapping == 0x100010 ||
            tiles.Mapping == 0x200010 || tiles.Mapping == 0x300010, "Unknown NCGR OBJ mapping mode.");
        int size = Length(U32(chars, 16)), offset = Length(U32(chars, 20));
        Require(offset >= 24 && size > 0 && size % (tiles.Bits * 8) == 0, "Invalid NCGR character length/offset.");
        tiles.Pixels = Slice(chars, offset, size);
        int blockOffset = U16(data, 12);
        for (int i = 0; i < U16(data, 14); i++)
        {
            if (Encoding.ASCII.GetString(data, blockOffset, 4) == "RAHC") {
                tiles.PixelOffset = checked(blockOffset + 8 + offset);
                break;
            }
            blockOffset = checked(blockOffset + Length(U32(data, blockOffset + 4)));
        }
        Require(tiles.PixelOffset >= 0, "NCGR source pixel block is missing.");
        tiles.Count = size / (tiles.Bits * 8);
        if (tiles.Width == 0xffff || tiles.Height == 0xffff ||
            (long)tiles.Width * tiles.Height != tiles.Count || tiles.Mapping != 0)
        {
            Require(!tiles.Linear || (tiles.Width != 0xffff && tiles.Height != 0xffff &&
                (long)tiles.Width * tiles.Height == tiles.Count),
                "Linear NCGR needs explicit valid dimensions; pixel pitch cannot be guessed.");
            if (!tiles.Linear)
            {
                tiles.DisplayDimensions = true;
                tiles.Width = Math.Min(32, tiles.Count);
                tiles.Height = (tiles.Count + tiles.Width - 1) / tiles.Width;
            }
        }
        Dimensions(tiles.Width * 8, tiles.Height * 8);
        return tiles;
    }
    public static NitroPalette ReadNclr(byte[] data)
    {
        Dictionary<string, byte[]> blocks = NitroBlocks(data, "RLCN", "TTLP", "PMCP");
        Require(blocks.ContainsKey("TTLP"), "NCLR is missing TTLP.");
        byte[] pltt = blocks["TTLP"];
        Bounds(pltt, 0, 16);
        uint format = U32(pltt, 0), extended = U32(pltt, 4);
        Require((format == 3 || format == 4) && extended <= 1, "Unsupported NCLR palette format.");
        NitroPalette palette = new NitroPalette();
        palette.Bits = format == 3 ? 4 : 8;
        palette.Extended = extended != 0;
        int bankColors = 1 << palette.Bits;
        int offset = Length(U32(pltt, 12)), declared = Length(U32(pltt, 8));
        Require(offset >= 16 && offset <= pltt.Length, "Invalid NCLR palette offset.");
        int count;
        if (blocks.ContainsKey("PMCP"))
        {
            byte[] pcmp = blocks["PMCP"];
            count = U16(pcmp, 0);
            int indexOffset = Length(U32(pcmp, 4));
            Require(indexOffset >= 8, "Invalid NCLR PCMP index offset.");
            Bounds(pcmp, indexOffset, count * 2);
            Require(count > 0 && (long)offset + count * bankColors * 2 == pltt.Length,
                "NCLR PCMP bank count does not match available color data.");
            // Some Nitro tools write a complementary TTLP length for compressed palettes.
            int fullBytes = (palette.Bits == 4 || palette.Extended ? 16 : 1) * bankColors * 2;
            int actualBytes = count * bankColors * 2;
            Require(declared == actualBytes || declared == fullBytes - actualBytes,
                "NCLR compressed palette length is neither actual nor documented complementary size.");
            palette.Banks = new int[count];
            for (int i = 0; i < count; i++) palette.Banks[i] = U16(pcmp, indexOffset + i * 2);
        }
        else
        {
            Require(declared > 0 && declared % (bankColors * 2) == 0 &&
                (long)offset + declared == pltt.Length, "NCLR incomplete palette bank or byte count mismatch.");
            count = declared / (bankColors * 2);
            palette.Banks = new int[count];
            for (int i = 0; i < count; i++) palette.Banks[i] = i;
        }
        int maxBanks = palette.Bits == 4 || palette.Extended ? 16 : 1;
        Require(count <= maxBanks, "NCLR exceeds supported palette bank count.");
        HashSet<int> seen = new HashSet<int>();
        palette.Colors = new ushort[count][];
        for (int i = 0; i < count; i++)
        {
            Require(palette.Banks[i] < maxBanks && seen.Add(palette.Banks[i]), "NCLR duplicate/out-of-range PCMP bank.");
            palette.Colors[i] = new ushort[bankColors];
            for (int c = 0; c < bankColors; c++)
                palette.Colors[i][c] = U16(pltt, offset + (i * bankColors + c) * 2);
        }
        return palette;
    }
    public static Screen ReadNscr(byte[] data)
    {
        Dictionary<string, byte[]> blocks = NitroBlocks(data, "RCSN", "NRCS");
        Require(blocks.ContainsKey("NRCS"), "NSCR is missing NRCS.");
        byte[] scrn = blocks["NRCS"];
        int width = U16(scrn, 0), height = U16(scrn, 2);
        Dimensions(width, height);
        Require(width % 8 == 0 && height % 8 == 0, "NSCR dimensions must be multiples of eight.");
        int mode = U16(scrn, 4), format = U16(scrn, 6);
        Require(mode <= 2 && format <= 2, "Unsupported NSCR color mode or screen format.");
        Require(format != 1 || mode == 1, "Affine NSCR requires a single 256-color palette.");
        Screen screen = new Screen();
        screen.Width = width / 8; screen.Height = height / 8; screen.ColorMode = mode;
        int count = screen.Width * screen.Height;
        int size = Length(U32(scrn, 8));
        Require(size == count * (format == 1 ? 1 : 2) && (long)size + 12 == scrn.Length,
            "NSCR entry byte count mismatch.");
        screen.Entries = new ushort[count];
        if (format == 0)
        {
            int src = 12;
            // DS text maps are stored as 32x32-tile panels, not whole-image rows.
            for (int py = 0; py < screen.Height; py += 32)
                for (int px = 0; px < screen.Width; px += 32)
                    for (int y = py; y < Math.Min(py + 32, screen.Height); y++)
                        for (int x = px; x < Math.Min(px + 32, screen.Width); x++, src += 2)
                            screen.Entries[y * screen.Width + x] = U16(scrn, src);
        }
        else
            for (int i = 0; i < count; i++)
                screen.Entries[i] = format == 1 ? scrn[12 + i] : U16(scrn, 12 + i * 2);
        return screen;
    }
    static ushort[] NitroBank(NitroPalette palette, int bank)
    {
        int found = Array.IndexOf(palette.Banks, bank);
        Require(found >= 0, "Screen references an absent NCLR palette bank.");
        return palette.Colors[found];
    }
    public static Bitmap RenderTiles(Tiles tiles, NitroPalette palette, int bank)
    {
        Require(tiles.Bits == palette.Bits, "NCGR/NCLR bit-depth mismatch.");
        return RenderTiles(tiles, NitroBank(palette, bank), 0);
    }
    public static Bitmap RenderScreen(Tiles tiles, NitroPalette palette, Screen screen)
    {
        Require(tiles.Bits == palette.Bits && screen.ColorMode >= 0 &&
            (tiles.Bits == 4 ? screen.ColorMode == 0 : screen.ColorMode != 0),
            "NCGR/NCLR/NSCR bit-depth or color-mode mismatch.");
        int width = screen.Width * 8, height = screen.Height * 8;
        int[] pixels = new int[width * height];
        for (int t = 0; t < screen.Entries.Length; t++)
        {
            int entry = screen.Entries[t];
            int bank = screen.ColorMode == 1 ? 0 : (entry >> 12) & 15;
            DrawTile(pixels, width, (t % screen.Width) * 8, (t / screen.Width) * 8,
                tiles, NitroBank(palette, bank), entry & 1023, 0, (entry & 1024) != 0, (entry & 2048) != 0);
        }
        return BitmapFrom(width, height, pixels);
    }
    static int TileIndex(Tiles tiles, int tile, int x, int y)
    {
        int linear = tiles.Linear ? ((tile / tiles.Width) * 8 + y) * tiles.Width * 8 +
            (tile % tiles.Width) * 8 + x : tile * 64 + y * 8 + x;
        return tiles.Bits == 8 ? tiles.Pixels[linear] :
            (tiles.Pixels[linear / 2] >> ((linear & 1) * 4)) & 15;
    }
    static void DrawTile(int[] pixels, int width, int dx, int dy, Tiles tiles,
        ushort[] palette, int tile, int bank, bool hflip, bool vflip)
    {
        Require(tile >= 0 && tile < tiles.Count, "SCRN tile index exceeds CHAR tile count.");
        int paletteBase = tiles.Bits == 4 ? bank * 16 : 0;
        int required = tiles.Bits == 4 ? 16 : 256;
        Require(paletteBase >= 0 && paletteBase + required <= palette.Length,
            "Palette bank or bit depth exceeds available PALT colors.");
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int index = TileIndex(tiles, tile, hflip ? 7 - x : x, vflip ? 7 - y : y);
                if (index != 0)
                    pixels[(dy + y) * width + dx + x] = Color555(palette[paletteBase + index]);
            }
    }
    public static Bitmap RenderTiles(Tiles tiles, ushort[] palette, int bank)
    {
        int width = tiles.Width * 8, height = tiles.Height * 8;
        int[] pixels = new int[width * height];
        for (int t = 0; t < tiles.Count; t++)
            DrawTile(pixels, width, (t % tiles.Width) * 8, (t / tiles.Width) * 8,
                tiles, palette, t, bank, false, false);
        return BitmapFrom(width, height, pixels);
    }
    public static int[] ResolveTileBanks(Tiles tiles, Screen[] screens)
    {
        Require(!tiles.DisplayDimensions && !tiles.VramTransfer &&
            tiles.Count == tiles.Width * tiles.Height && (tiles.Bits == 4 || tiles.Bits == 8), "Native tile geometry is not evidenced.");
        int[] banks = new int[tiles.Count];
        for (int i = 0; i < banks.Length; i++) banks[i] = -1;
        foreach (Screen screen in screens)
        {
            Require(screen.ColorMode < 0 || (tiles.Bits == 4 ? screen.ColorMode == 0 : screen.ColorMode != 0),
                "Tilemap bit depth does not match character data.");
            foreach (ushort entry in screen.Entries)
            {
                int tile = entry & 1023;
                int bank = tiles.Bits == 8 && screen.ColorMode == 1 ? 0 : (entry >> 12) & 15;
                Require(tile < tiles.Count, "Tilemap references an absent native tile.");
                Require(banks[tile] < 0 || banks[tile] == bank,
                    "Source tile has multiple genuine palette-bank references.");
                banks[tile] = bank;
            }
        }
        for (int t = 0; t < banks.Length; t++)
            if (banks[t] < 0)
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        Require(TileIndex(tiles, t, x, y) == 0,
                            "Unreferenced nontransparent tile has no evidenced palette.");
        return banks;
    }
    public static Bitmap RenderTiles(Tiles tiles, ushort[] palette, int[] banks)
    {
        Require(banks != null && banks.Length == tiles.Count, "Native tile bank-map length mismatch.");
        int width = tiles.Width * 8, height = tiles.Height * 8;
        int[] pixels = new int[width * height];
        for (int t = 0; t < tiles.Count; t++)
        {
            Require(banks[t] >= -1 && banks[t] <= 15 && (tiles.Bits == 4 || banks[t] <= 0),
                "Native palette-bank map is unsupported for this bit depth.");
            if (banks[t] < 0)
            {
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        Require(TileIndex(tiles, t, x, y) == 0, "Palette-independent tile must be transparent.");
                continue;
            }
            DrawTile(pixels, width, (t % tiles.Width) * 8, (t / tiles.Width) * 8,
                tiles, palette, t, banks[t], false, false);
        }
        return BitmapFrom(width, height, pixels);
    }
    public static Bitmap RenderScreen(Tiles tiles, ushort[] palette, Screen screen)
    {
        int width = screen.Width * 8, height = screen.Height * 8;
        int[] pixels = new int[width * height];
        for (int t = 0; t < screen.Entries.Length; t++)
        {
            int entry = screen.Entries[t];
            DrawTile(pixels, width, (t % screen.Width) * 8, (t / screen.Width) * 8,
                tiles, palette, entry & 1023, (entry >> 12) & 15,
                (entry & 1024) != 0, (entry & 2048) != 0);
        }
        return BitmapFrom(width, height, pixels);
    }
    public static string SafeMemberName(string name)
    {
        Require(!String.IsNullOrWhiteSpace(name), "Empty PAC member name.");
        name = name.Replace('/', '\\');
        Require(!Path.IsPathRooted(name) && name.IndexOf(':') < 0, "Rooted PAC member path.");
        foreach (string segment in name.Split('\\'))
        {
            Require(segment.Length > 0 && segment != "." && segment != ".." &&
                !segment.EndsWith(".") && !segment.EndsWith(" ") &&
                segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0,
                "Unsafe PAC member path.");
            string stem = segment.Split('.')[0].ToUpperInvariant();
            Require(stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL" &&
                !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                    stem[3] >= '0' && stem[3] <= '9'), "Reserved PAC member name.");
        }
        return name;
    }
    public static List<PacEntry> ReadPac(byte[] data)
    {
        List<PacEntry> entries = new List<PacEntry>();
        // A NARC is its own container and gets its own branch. Every other format keeps the refusal
        // below, because a reader that guesses is worse than no reader. A NARC that fails to parse
        // keeps its named refusal and is never returned as a short list.
        if (NarcReader.IsNarc(data))
        {
            NarcFile narc = NarcReader.Read(data);
            Require(narc.Error == null, "NARC refused: " + narc.Error);
            foreach (NarcMember member in narc.Members)
            {
                PacEntry narcEntry = new PacEntry();
                narcEntry.Name = member.Name;
                narcEntry.NameBytes = member.NameBytes;
                narcEntry.Data = member.Data;
                narcEntry.Index = entries.Count;
                // The same columns a PAC row carries, so a caller needs no format branch: the record
                // is the FAT entry, the data offset is absolute, and a NARC has no per-member padding.
                narcEntry.RecordOffset = member.RecordOffset;
                narcEntry.DataOffset = member.Offset;
                narcEntry.Stride = member.Length;
                narcEntry.Unknown = 0;
                entries.Add(narcEntry);
            }
            return entries;
        }
        int offset = 0;
        while (true)
        {
            Bounds(data, offset, 80);
            bool zero = true;
            for (int i = 0; i < 80; i++) if (data[offset + i] != 0) { zero = false; break; }
            uint header = U32(data, offset + 64);
            uint size = U32(data, offset + 68);
            uint step = U32(data, offset + 72);
            if (zero || (size == UInt32.MaxValue && step == UInt32.MaxValue))
            {
                Require(offset + 80 == data.Length, "PAC data follows end marker.");
                return entries;
            }
            Require(header == 80, "Unsupported PAC header (a tdata pack needs another decoder).");
            int nul = Array.IndexOf<byte>(data, 0, offset, 64);
            Require(nul >= offset, "PAC filename lacks NUL terminator.");
            PacEntry entry = new PacEntry();
            byte[] name = Slice(data, offset, nul - offset);
            Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            string decodedName = encoding.GetString(name);
            byte[] encodedName = encoding.GetBytes(decodedName);
            Require(encodedName.Length == name.Length, "PAC filename encoding does not round trip.");
            for (int i = 0; i < name.Length; i++)
                Require(encodedName[i] == name[i], "PAC filename encoding changes source bytes.");
            foreach (char character in decodedName)
                Require(!Char.IsControl(character), "PAC filename contains control characters.");
            entry.Name = SafeMemberName(decodedName);
            entry.NameBytes = Slice(data, offset, 64);
            entry.Index = entries.Count; entry.RecordOffset = offset;
            entry.DataOffset = offset + 80; entry.Stride = Length(step);
            long expected = (80L + size + 15) & ~15L;
            Require(step == expected && expected <= Int32.MaxValue, "PAC next-entry distance mismatch.");
            Bounds(data, offset, (int)expected);
            entry.Data = Slice(data, offset + 80, Length(size));
            entry.Unknown = U32(data, offset + 76);
            entries.Add(entry);
            Require(entries.Count <= 100000, "PAC entry limit exceeded.");
            offset += (int)expected;
        }
    }
}

// Mode-0 layout verified against the local OBG loader at 0203BB3C:
// 8-byte header, 16 RGB555 colors, native 4bpp tiles, row-major screen entries.
public static class DqixObg
{
    public sealed class Resource
    {
        public readonly int WidthTiles, HeightTiles, Mode, TileCount;
        public readonly byte HeaderByte3;
        public readonly ushort[] Palette, Entries;
        public readonly byte[] Pixels;
        public readonly int PaletteOffset = 8, PixelOffset = 40, ScreenOffset;

        internal Resource(byte[] data, int tileCount, int screenOffset)
        {
            WidthTiles = data[0];
            HeightTiles = data[1];
            Mode = data[2];
            HeaderByte3 = data[3];
            TileCount = tileCount;
            ScreenOffset = screenOffset;
            Palette = new ushort[16];
            for (int i = 0; i < Palette.Length; i++)
                Palette[i] = U16(data, PaletteOffset + i * 2);
            Pixels = new byte[screenOffset - PixelOffset];
            Buffer.BlockCopy(data, PixelOffset, Pixels, 0, Pixels.Length);
            Entries = new ushort[WidthTiles * HeightTiles];
            for (int i = 0; i < Entries.Length; i++)
                Entries[i] = U16(data, screenOffset + i * 2);
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static ushort U16(byte[] data, int offset)
    {
        return (ushort)(data[offset] | data[offset + 1] << 8);
    }

    public static Resource Read(byte[] data)
    {
        if (data == null) throw new ArgumentNullException("data");
        Require(data.Length >= 8, "Truncated OBG header.");
        // Dimensions are single unsigned bytes, so 255 is the native upper bound.
        Require(data[0] != 0 && data[1] != 0, "OBG dimensions must be 1..255 tiles.");
        Require(data[2] == 0, "Only OBG mode 0 is supported.");
        uint count = (uint)data[4] | (uint)data[5] << 8 |
            (uint)data[6] << 16 | (uint)data[7] << 24;
        Require(count >= 1 && count <= 1024, "OBG tile count must be 1..1024.");
        int screenOffset = checked(40 + (int)count * 32);
        int entries = checked((int)data[0] * data[1]);
        int length = checked(screenOffset + entries * 2);
        Require(data.Length == length, "OBG length does not exactly match its native layout.");
        for (int i = 0; i < entries; i++)
        {
            ushort entry = U16(data, screenOffset + i * 2);
            Require((entry & 0xf000) == 0, "OBG screen entries must use palette bank 0.");
            Require((entry & 0x03ff) < count, "OBG screen tile index exceeds its tile bank.");
        }
        return new Resource(data, (int)count, screenOffset);
    }

    public static Bitmap RenderTile(Resource resource, int tileIndex)
    {
        if (resource == null) throw new ArgumentNullException("resource");
        if (tileIndex < 0 || tileIndex >= resource.TileCount)
            throw new ArgumentOutOfRangeException("tileIndex");
        byte[] pixels = new byte[32];
        Buffer.BlockCopy(resource.Pixels, tileIndex * 32, pixels, 0, pixels.Length);
        DqixGraphics.Tiles tile = new DqixGraphics.Tiles {
            Count = 1, Width = 1, Height = 1, Bits = 4, Pixels = pixels
        };
        // Preserve the native color at index 0; shared rendering makes it transparent.
        return DqixGraphics.RenderTiles(tile, resource.Palette, 0);
    }

    public static Bitmap RenderMap(Resource resource)
    {
        if (resource == null) throw new ArgumentNullException("resource");
        // The bank has no inferred sheet geometry. RenderScreen addresses native tiles.
        DqixGraphics.Tiles tiles = new DqixGraphics.Tiles {
            Count = resource.TileCount, Bits = 4, Pixels = resource.Pixels
        };
        DqixGraphics.Screen screen = new DqixGraphics.Screen {
            Width = resource.WidthTiles, Height = resource.HeightTiles,
            Entries = resource.Entries, ColorMode = 0
        };
        return DqixGraphics.RenderScreen(tiles, resource.Palette, screen);
    }

    public static void VerifyTileImage(Resource resource, int tileIndex, string imagePath)
    {
        using (Bitmap expected = RenderTile(resource, tileIndex))
        using (Bitmap actual = new Bitmap(imagePath))
        {
            Require(actual.Width == 8 && actual.Height == 8, "OBG candidate is not a native 8x8 tile.");
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    Require(expected.GetPixel(x, y).ToArgb() == actual.GetPixel(x, y).ToArgb(),
                        "OBG candidate pixels differ from the bound native tile.");
        }
    }
}
