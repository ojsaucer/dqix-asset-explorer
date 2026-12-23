using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Copy-only, palette-preserving edits. Read/Decode remain the verification authority.
public static class DqixTextureRoundTrip
{
    public sealed class Metadata
    {
        public string Kind, SourcePath, SourceHash, PalettePath, PaletteHash, TextureName, PaletteName;
        public int TextureIndex, PaletteIndex, Frame, Part, Bank, Width, Height, Bits, Format;
        public int DataOffset, DataLength;
        public bool ZeroTransparent;
        public uint Params;
    }
    public sealed class ByteRange
    {
        public int Offset, Length;
        public string BeforeHash, AfterHash;
        public bool Unchanged;
    }
    public sealed class Proof
    {
        public string Kind, SourcePath, OutputPath, InputPng, SourceHashBefore, SourceHashAfter;
        public string OutputHash, PaletteHashBefore, PaletteHashAfter;
        public int Width, Height, Format, Bits, DataOffset, DataLength, ChangedBytes;
        public bool PixelExact, PaletteExact, UnrelatedBytesUnchanged, SourceUnchanged;
        public ByteRange[] UnrelatedRanges;
    }
    public sealed class Capability
    {
        public string Kind, Format, Status, Constraints;
    }
    public static Capability[] Capabilities()
    {
        return new Capability[] {
            Cap("Nitro TEX0", "2 PLTT4 / 3 PLTT16 / 4 PLTT256", "implemented", "Exact RGBA in original palette; index-zero alpha from params; native dimensions; equal-size texel patch."),
            Cap("Nitro TEX0", "6 A5I3", "implemented", "Original 8-color palette and exactly DS-expanded 5-bit alpha; native dimensions."),
            Cap("Nitro TEX0", "1 A3I5", "unsupported", "No verified encoder in this proof."),
            Cap("Nitro TEX0", "5 compressed 4x4", "unsupported", "Block palette/mode optimization not implemented; never silently treated as indexed."),
            Cap("Nitro TEX0", "7 direct / 0 none", "unsupported", "Outside this indexed-palette proof."),
            Cap("SPR", "v3 4bpp / v4 8bpp", "implemented", "Native part only, not composited frame; embedded palette unchanged; zero index transparent."),
            Cap("BNCG CHAR / NCGR RGCN", "tiled 4bpp / 8bpp", "implemented", "Existing PALT/NCLR bank; explicit complete native tile grid only; no linear/VRAM-transfer/display-dimension guesses."),
            Cap("PAC / NARC", "equal-length member", "implemented", "Strictly parsed bounded archive; one member range patched; header, offsets, padding and other members unchanged."),
            Cap("Nintendo LZ10", "0x10", "implemented", "Bounded decode and deterministic literal-only encode; output may grow; no same-size guarantee or ROM reinsertion."),
            Cap("Other wrappers / ROM", "LZ11 / custom / filesystem", "unsupported", "No generic archive rebuild, ROM write or in-game validity claim.")
        };
    }
    static Capability Cap(string kind, string format, string status, string constraints)
    { return new Capability { Kind = kind, Format = format, Status = status, Constraints = constraints }; }
    static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static void Bounds(byte[] b, int o, int n)
    { Require(o >= 0 && n >= 0 && o <= b.Length - n, "Metadata offset/size exceeds resource."); }
    static int U16(byte[] b, int o) { Bounds(b, o, 2); return b[o] | b[o + 1] << 8; }
    static int U32(byte[] b, int o)
    {
        Bounds(b, o, 4);
        uint n = (uint)(b[o] | b[o + 1] << 8 | b[o + 2] << 16 | b[o + 3] << 24);
        Require(n <= Int32.MaxValue, "Offset/size exceeds supported bounds.");
        return (int)n;
    }
    static string Magic(byte[] b, int o) { Bounds(b, o, 4); return Encoding.ASCII.GetString(b, o, 4); }
    public static string Hash(byte[] b)
    { using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
    public static string FileHash(string path) { return Hash(File.ReadAllBytes(path)); }
    static byte[] Slice(byte[] b, int o, int n)
    { Bounds(b, o, n); byte[] v = new byte[n]; Buffer.BlockCopy(b, o, v, 0, n); return v; }
    static bool Equal(byte[] a, byte[] b)
    { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
    static Metadata Base(string path, string kind)
    { return new Metadata { SourcePath = Path.GetFullPath(path), SourceHash = FileHash(path), Kind = kind }; }
    static void Supported(int f)
    { Require(f == 2 || f == 3 || f == 4 || f == 6, "Unsupported Nitro encoding format " + f + " (format 5 compressed blocks explicitly unsupported)."); }
    public static Metadata Nitro(string path, int textureIndex, int paletteIndex)
    {
        DqixTextureEvidence.Resource r = DqixTextureEvidence.Read(path);
        Require(textureIndex >= 0 && textureIndex < r.Textures.Count && paletteIndex >= 0 && paletteIndex < r.Palettes.Count, "Missing texture/palette metadata.");
        DqixTextureEvidence.Texture t = r.Textures[textureIndex];
        Supported(t.Format);
        Metadata m = Base(path, "nitro-texture");
        m.TextureIndex = textureIndex; m.PaletteIndex = paletteIndex;
        m.TextureName = t.Name; m.PaletteName = r.Palettes[paletteIndex].Name;
        m.Width = t.Width; m.Height = t.Height; m.Format = t.Format; m.Params = t.Params;
        m.ZeroTransparent = (t.Params & (1u << 29)) != 0;
        m.Bits = t.Format == 2 ? 2 : t.Format == 3 ? 4 : 8;
        m.PalettePath = m.SourcePath; m.PaletteHash = Hash(r.Palettes[paletteIndex].Data);
        byte[] b = File.ReadAllBytes(path);
        int ordinal = 0;
        for (int i = 0; i < U16(b, 14); i++)
        {
            int block = U32(b, U16(b, 12) + i * 4);
            if (Magic(b, block) != "TEX0") continue;
            int dict = checked(block + U16(b, block + 14));
            Bounds(b, dict, 12); int count = b[dict + 1];
            int records = checked(dict + 16 + count * 4);
            for (int j = 0; j < count; j++, ordinal++)
                if (ordinal == textureIndex)
                {
                    int record = records + j * 8;
                    m.DataOffset = checked(block + U32(b, block + 20) + U16(b, record) * 8);
                    m.DataLength = t.Data.Length;
                    Require(Equal(Slice(b, m.DataOffset, m.DataLength), t.Data), "Texture metadata disagrees with existing Read.");
                    return m;
                }
        }
        throw new InvalidDataException("Texture metadata offset not found.");
    }
    public static Metadata SpritePart(string path, int frameIndex, int partIndex)
    {
        byte[] b = File.ReadAllBytes(path);
        DqixGraphics.Sprite s = DqixGraphics.ReadSprite(b);
        Require(frameIndex >= 0 && frameIndex < s.Frames.Count && partIndex >= 0 && partIndex < s.Frames[frameIndex].Parts.Count, "Missing SPR frame/part metadata.");
        Metadata m = Base(path, "sprite-part");
        m.Frame = frameIndex; m.Part = partIndex; m.Bits = s.Bits;
        DqixGraphics.Part p = s.Frames[frameIndex].Parts[partIndex];
        m.Width = p.Width; m.Height = p.Height;
        m.ZeroTransparent = true; m.PalettePath = m.SourcePath;
        m.PaletteHash = Hash(Slice(b, s.PaletteOffset, b.Length - s.PaletteOffset));
        int o = 4;
        for (int f = 0; f < s.Frames.Count; f++)
        {
            o += 8;
            for (int j = 0; j < s.Frames[f].Parts.Count; j++)
            {
                o += 8;
                int n = s.Frames[f].Parts[j].Pixels.Length;
                if (f == frameIndex && j == partIndex) { m.DataOffset = o; m.DataLength = n; }
                o += n;
            }
        }
        Require(Equal(Slice(b, m.DataOffset, m.DataLength), p.Pixels), "SPR offset disagrees with ReadSprite.");
        return m;
    }
    static DqixGraphics.Tiles ReadTiles(byte[] b)
    { return Magic(b, 0) == "CHAR" ? DqixGraphics.ReadTiles(b) : DqixGraphics.ReadNcgr(b); }
    static ushort[] Palette(Metadata m, DqixGraphics.Tiles t)
    {
        Require(!String.IsNullOrEmpty(m.PalettePath), "Missing original palette metadata.");
        byte[] b = File.ReadAllBytes(m.PalettePath);
        if (Magic(b, 0) == "PALT")
        {
            ushort[] all = DqixGraphics.ReadPalette(b);
            int n = 1 << t.Bits, start = t.Bits == 4 ? checked(m.Bank * n) : 0;
            Require(m.Bank >= 0 && (t.Bits != 8 || m.Bank == 0) && start <= all.Length - n, "Missing original palette bank.");
            ushort[] p = new ushort[n]; Array.Copy(all, start, p, 0, n); return p;
        }
        DqixGraphics.NitroPalette np = DqixGraphics.ReadNclr(b);
        Require(np.Bits == t.Bits, "Palette bit-depth mismatch.");
        int bank = Array.IndexOf(np.Banks, m.Bank);
        Require(bank >= 0, "Missing original NCLR palette bank.");
        return np.Colors[bank];
    }
    public static Metadata TileSheet(string path, string palettePath, int bank)
    {
        Require(!String.IsNullOrEmpty(palettePath), "Missing original palette metadata.");
        byte[] b = File.ReadAllBytes(path);
        DqixGraphics.Tiles t = ReadTiles(b);
        Require(!t.Linear && !t.VramTransfer && !t.DisplayDimensions && t.Count == t.Width * t.Height, "Unsupported tile layout: requires complete explicit tiled dimensions, no transfer/display/linear guess.");
        Metadata m = Base(path, "native-tile-sheet");
        m.PalettePath = Path.GetFullPath(palettePath); m.PaletteHash = FileHash(palettePath); m.Bank = bank;
        m.Width = t.Width * 8; m.Height = t.Height * 8; m.Bits = t.Bits; m.ZeroTransparent = true;
        Palette(m, t);
        if (Magic(b, 0) == "CHAR") m.DataOffset = 16;
        else
        {
            int o = 16;
            for (int i = 0; i < U16(b, 14); i++)
            {
                if (Magic(b, o) == "RAHC") { m.DataOffset = checked(o + 8 + U32(b, o + 28)); break; }
                o = checked(o + U32(b, o + 4));
            }
        }
        m.DataLength = t.Pixels.Length;
        Require(Equal(Slice(b, m.DataOffset, m.DataLength), t.Pixels), "Tile offset disagrees with ReadTiles/ReadNcgr.");
        return m;
    }
    static Metadata Refresh(Metadata m)
    {
        Require(m != null && !String.IsNullOrEmpty(m.SourceHash), "Missing original resource metadata.");
        Metadata fresh;
        if (m.Kind == "nitro-texture") fresh = Nitro(m.SourcePath, m.TextureIndex, m.PaletteIndex);
        else if (m.Kind == "sprite-part") fresh = SpritePart(m.SourcePath, m.Frame, m.Part);
        else if (m.Kind == "native-tile-sheet") fresh = TileSheet(m.SourcePath, m.PalettePath, m.Bank);
        else throw new InvalidDataException("Missing or unsupported kind metadata.");
        Require(m.SourceHash == fresh.SourceHash && m.PaletteHash == fresh.PaletteHash, "Original resource or palette changed since metadata was captured.");
        Require(m.Width == fresh.Width && m.Height == fresh.Height && m.DataOffset == fresh.DataOffset &&
            m.DataLength == fresh.DataLength && m.Bits == fresh.Bits && m.Format == fresh.Format &&
            m.Params == fresh.Params && m.ZeroTransparent == fresh.ZeroTransparent, "Invalid dimensions/offset/format metadata.");
        return fresh;
    }
    public static Bitmap Decode(Metadata metadata)
    {
        Metadata m = Refresh(metadata);
        if (m.Kind == "nitro-texture")
        {
            DqixTextureEvidence.Resource r = DqixTextureEvidence.Read(m.SourcePath);
            return DqixTextureEvidence.Decode(r.Textures[m.TextureIndex], r.Palettes[m.PaletteIndex]);
        }
        byte[] b = File.ReadAllBytes(m.SourcePath);
        if (m.Kind == "sprite-part")
        {
            DqixGraphics.Sprite s = DqixGraphics.ReadSprite(b);
            return DqixTextureEvidence.SpritePart(m.Width, m.Height, m.Bits, s.Frames[m.Frame].Parts[m.Part].Pixels, s.Palette);
        }
        DqixGraphics.Tiles t = ReadTiles(b);
        return DqixGraphics.RenderTiles(t, Palette(m, t), 0);
    }
    static Dictionary<int, int> ColorMap(Metadata m)
    {
        Dictionary<int, int> map = new Dictionary<int, int>();
        if (m.Kind == "nitro-texture")
        {
            DqixTextureEvidence.Resource r = DqixTextureEvidence.Read(m.SourcePath);
            DqixTextureEvidence.Texture original = r.Textures[m.TextureIndex];
            int count = m.Format == 2 ? 4 : m.Format == 3 ? 16 : 256;
            // Enumerate encoded texels through the existing decoder, including A5I3 alpha.
            DqixTextureEvidence.Texture probe = new DqixTextureEvidence.Texture {
                Width = 8, Height = 8, Format = m.Format, Params = original.Params,
                Data = new byte[64 * m.Bits / 8], Extra = new byte[0]
            };
            for (int i = 0; i < count; i++)
            {
                probe.Data[0] = (byte)i;
                using (Bitmap b = DqixTextureEvidence.Decode(probe, r.Palettes[m.PaletteIndex]))
                {
                    int color = b.GetPixel(0, 0).ToArgb();
                    if (!map.ContainsKey(color)) map.Add(color, i);
                }
            }
        }
        else
        {
            ushort[] palette;
            if (m.Kind == "sprite-part") palette = DqixGraphics.ReadSprite(File.ReadAllBytes(m.SourcePath)).Palette;
            else palette = Palette(m, ReadTiles(File.ReadAllBytes(m.SourcePath)));
            map.Add(0, 0);
            for (int i = 1; i < Math.Min(palette.Length, 1 << m.Bits); i++)
            {
                int color = DqixGraphics.Color555(palette[i]);
                if (!map.ContainsKey(color)) map.Add(color, i);
            }
        }
        return map;
    }
    public static bool PixelsEqual(Bitmap a, Bitmap b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return false;
        for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++)
            if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) return false;
        return true;
    }
    static ByteRange Range(byte[] before, byte[] after, int o, int n)
    {
        string a = Hash(Slice(before, o, n)), b = Hash(Slice(after, o, n));
        return new ByteRange { Offset = o, Length = n, BeforeHash = a, AfterHash = b, Unchanged = a == b };
    }
    static void NewOutput(string output, params string[] inputs)
    {
        string full = Path.GetFullPath(output);
        foreach (string input in inputs)
            Require(!String.Equals(full, Path.GetFullPath(input), StringComparison.OrdinalIgnoreCase), "Copy-only output must not overwrite an original/input.");
        Require(!File.Exists(full), "Copy-only output already exists.");
        Require(Directory.Exists(Path.GetDirectoryName(full)), "Output directory must already exist.");
    }
    public static Proof EncodePng(Metadata metadata, string pngPath, string outputPath)
    {
        Metadata m = Refresh(metadata);
        NewOutput(outputPath, m.SourcePath, m.PalettePath, pngPath);
        byte[] before = File.ReadAllBytes(m.SourcePath), after = (byte[])before.Clone();
        Dictionary<int, int> map = ColorMap(m);
        using (Bitmap png = new Bitmap(pngPath))
        using (Bitmap original = Decode(m))
        {
            Require(png.RawFormat.Guid == ImageFormat.Png.Guid, "Input must be actual PNG pixels.");
            Require(png.Width == m.Width && png.Height == m.Height, "Invalid dimensions: PNG must exactly match original native dimensions.");
            for (int y = 0; y < m.Height; y++) for (int x = 0; x < m.Width; x++)
            {
                int color = png.GetPixel(x, y).ToArgb(), encoded;
                Require(map.TryGetValue(color, out encoded), "Nonrepresentable RGBA pixel at " + x + "," + y + ": " + color.ToString("X8") + "; palette/alpha must match exactly.");
                int n = m.Kind == "native-tile-sheet" ?
                    ((y / 8) * (m.Width / 8) + x / 8) * 64 + (y % 8) * 8 + x % 8 : y * m.Width + x;
                int o = m.DataOffset + n * m.Bits / 8, shift = (n % (8 / m.Bits)) * m.Bits;
                // Preserve duplicate-palette index choices when pixels are unchanged.
                if (color == original.GetPixel(x, y).ToArgb()) continue;
                int mask = ((1 << m.Bits) - 1) << shift;
                after[o] = (byte)((after[o] & ~mask) | encoded << shift);
            }
            ByteRange[] ranges = new ByteRange[] {
                Range(before, after, 0, m.DataOffset),
                Range(before, after, m.DataOffset + m.DataLength, before.Length - m.DataOffset - m.DataLength)
            };
            int changes = 0; for (int i = 0; i < before.Length; i++) if (before[i] != after[i]) changes++;
            File.WriteAllBytes(outputPath, after);
            try
            {
                Metadata copied = m.Kind == "nitro-texture" ? Nitro(outputPath, m.TextureIndex, m.PaletteIndex) :
                    m.Kind == "sprite-part" ? SpritePart(outputPath, m.Frame, m.Part) : TileSheet(outputPath, m.PalettePath, m.Bank);
                using (Bitmap decoded = Decode(copied))
                {
                    Require(PixelsEqual(png, decoded), "Encoded copy does not decode to the input PNG.");
                    string sourceAfter = FileHash(m.SourcePath);
                    Require(sourceAfter == m.SourceHash && copied.PaletteHash == m.PaletteHash, "Original source/palette integrity changed.");
                    Require(ranges[0].Unchanged && ranges[1].Unchanged, "Unrelated resource bytes changed.");
                    return new Proof {
                        Kind = m.Kind, SourcePath = m.SourcePath, OutputPath = Path.GetFullPath(outputPath), InputPng = Path.GetFullPath(pngPath),
                        SourceHashBefore = m.SourceHash, SourceHashAfter = sourceAfter, OutputHash = Hash(after),
                        PaletteHashBefore = m.PaletteHash, PaletteHashAfter = copied.PaletteHash,
                        Width = m.Width, Height = m.Height, Format = m.Format, Bits = m.Bits,
                        DataOffset = m.DataOffset, DataLength = m.DataLength, ChangedBytes = changes,
                        PixelExact = true, PaletteExact = true, UnrelatedBytesUnchanged = true, SourceUnchanged = true, UnrelatedRanges = ranges
                    };
                }
            }
            catch { File.Delete(outputPath); throw; }
        }
    }
    public static byte[] DecodeLz10(byte[] b)
    {
        Bounds(b, 0, 4); Require(b[0] == 0x10, "Expected LZ10 compression.");
        int size = b[1] | b[2] << 8 | b[3] << 16;
        Require(size > 0 && size <= 0xffffff, "Invalid LZ10 decoded size.");
        byte[] result = new byte[size]; int src = 4, dst = 0;
        while (dst < size)
        {
            Bounds(b, src, 1); int flags = b[src++];
            for (int bit = 7; bit >= 0 && dst < size; bit--)
            {
                if ((flags & (1 << bit)) == 0) { Bounds(b, src, 1); result[dst++] = b[src++]; }
                else
                {
                    Bounds(b, src, 2); int a = b[src++], c = b[src++];
                    int length = (a >> 4) + 3, distance = ((a & 15) << 8 | c) + 1;
                    Require(distance <= dst && length <= size - dst, "Invalid LZ10 back-reference.");
                    for (int j = 0; j < length; j++) { result[dst] = result[dst - distance]; dst++; }
                }
            }
        }
        Require(b.Length - src <= 3, "Unsupported LZ10 trailing payload.");
        for (; src < b.Length; src++) Require(b[src] == 0, "Unsupported nonzero LZ10 padding.");
        return result;
    }
    public static byte[] EncodeLz10Literal(byte[] b)
    {
        Require(b != null && b.Length > 0 && b.Length <= 0xffffff, "LZ10 literal encoder size must be 1..16777215.");
        using (MemoryStream output = new MemoryStream())
        {
            output.WriteByte(0x10); output.WriteByte((byte)b.Length); output.WriteByte((byte)(b.Length >> 8)); output.WriteByte((byte)(b.Length >> 16));
            for (int i = 0; i < b.Length; i += 8) { output.WriteByte(0); output.Write(b, i, Math.Min(8, b.Length - i)); }
            return output.ToArray();
        }
    }
    public static ByteRange LocatePacMember(byte[] archive, string member)
    {
        List<DqixGraphics.PacEntry> entries = DqixGraphics.ReadPac(archive);
        int o = 0; ByteRange found = null;
        foreach (DqixGraphics.PacEntry e in entries)
        {
            if (e.Name == member) { Require(found == null, "Ambiguous PAC member."); found = new ByteRange { Offset = o + 80, Length = e.Data.Length }; }
            o = checked(o + U32(archive, o + 72));
        }
        Require(found != null, "Missing PAC member."); return found;
    }
    public static ByteRange LocateNarcMember(byte[] archive, int index)
    {
        Require(Magic(archive, 0) == "NARC" && U16(archive, 4) == 0xfffe && U16(archive, 6) == 0x100 &&
            U32(archive, 8) == archive.Length && U16(archive, 12) == 16 && U16(archive, 14) == 3, "Unsupported NARC header.");
        int o = 16, fat = -1, image = -1, imageLength = 0;
        string[] names = new string[] { "BTAF", "BTNF", "GMIF" };
        for (int i = 0; i < 3; i++)
        {
            Require(Magic(archive, o) == names[i], "Unsupported NARC block order.");
            int n = U32(archive, o + 4); Require(n >= 8, "Invalid NARC block size."); Bounds(archive, o, n);
            if (i == 0) fat = o;
            if (i == 2) { image = o + 8; imageLength = n - 8; }
            o = checked(o + n);
        }
        Require(o == archive.Length, "NARC trailing bytes.");
        int count = U16(archive, fat + 8);
        Require(U32(archive, fat + 4) == 12 + count * 8 && index >= 0 && index < count, "Missing NARC member or malformed FAT.");
        int previous = 0, start = 0, end = 0;
        for (int i = 0; i < count; i++)
        {
            int a = U32(archive, fat + 12 + i * 8), z = U32(archive, fat + 16 + i * 8);
            Require(a >= previous && z >= a && z <= imageLength, "Overlapping/out-of-bounds NARC member.");
            previous = z; if (i == index) { start = a; end = z; }
        }
        return new ByteRange { Offset = image + start, Length = end - start };
    }
    public static Proof PatchArchive(string source, string output, byte[] replacement, ByteRange member)
    {
        Require(member != null && replacement != null, "Missing archive member metadata.");
        NewOutput(output, source);
        byte[] before = File.ReadAllBytes(source), after = (byte[])before.Clone();
        Bounds(before, member.Offset, member.Length);
        Require(replacement.Length == member.Length, "Archive patch size mismatch: only equal-length replacement is supported.");
        ByteRange authoritative = null;
        if (Magic(before, 0) == "NARC")
        {
            int count = U16(before, 24);
            for (int i = 0; i < count; i++) { ByteRange r = LocateNarcMember(before, i); if (r.Offset == member.Offset && r.Length == member.Length) authoritative = r; }
        }
        else
        {
            foreach (DqixGraphics.PacEntry e in DqixGraphics.ReadPac(before))
            { ByteRange r = LocatePacMember(before, e.Name); if (r.Offset == member.Offset && r.Length == member.Length) authoritative = r; }
        }
        Require(authoritative != null, "Archive member metadata not authoritative.");
        Buffer.BlockCopy(replacement, 0, after, member.Offset, member.Length);
        ByteRange[] ranges = new ByteRange[] { Range(before, after, 0, member.Offset),
            Range(before, after, member.Offset + member.Length, before.Length - member.Offset - member.Length) };
        int changed = 0; for (int i = 0; i < before.Length; i++) if (before[i] != after[i]) changed++;
        File.WriteAllBytes(output, after);
        string beforeHash = Hash(before), afterHash = FileHash(source);
        Require(beforeHash == afterHash && ranges[0].Unchanged && ranges[1].Unchanged, "Archive/source integrity changed.");
        return new Proof { Kind = Magic(before, 0) == "NARC" ? "NARC" : "PAC", SourcePath = Path.GetFullPath(source),
            OutputPath = Path.GetFullPath(output), SourceHashBefore = beforeHash, SourceHashAfter = afterHash, OutputHash = Hash(after),
            SourceUnchanged = true, UnrelatedBytesUnchanged = true, DataOffset = member.Offset, DataLength = member.Length,
            ChangedBytes = changed, UnrelatedRanges = ranges };
    }
}
