// Nitro TEX0 layout and decoding verified against scurest/apicula (0BSD):
// src/nitro/tex.rs, src/nitro/info_block.rs, src/nds/decode_texture.rs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public static class DqixTextureEvidence
{
    public sealed class Texture
    {
        public string Name;
        public int Width, Height, Format, OriginalWidth, OriginalHeight;
        public uint Params;
        public byte[] Data, Extra;
        public int EntryIndex, BlockOffset, DataOffset, ExtraOffset, NameOffset;
        public byte[] NameBytes;
    }
    public sealed class Palette
    {
        public string Name;
        public int Offset;
        public byte[] Data;
        public int EntryIndex, BlockOffset, DataOffset, NameOffset;
        public byte[] NameBytes;
    }
    public sealed class Resource
    {
        public List<Texture> Textures = new List<Texture>();
        public List<Palette> Palettes = new List<Palette>();
    }
    public sealed class StaticMaterialBinding
    {
        public int BlockOffset, ModelIndex, MaterialIndex, MaterialNameOffset;
        public byte[] ModelNameBytes, MaterialNameBytes, TextureNameBytes, PaletteNameBytes;
        public string Reason;
        // Asset-link chain id from dqix-asset-links.json (e.g. "monster-to-model", "texture-to-model").
        // Null when no chain matches the binding's model name.
        public string ChainId;
    }
    sealed class BindingDictionary
    {
        public int Count, Data, Names, End;
    }
    static void Range(byte[] b, int start, int count, int lower, int end)
    {
        Bounds(b, start, count);
        Check(start >= lower && start <= end - count, "Material binding range escapes its owning resource.");
    }
    static BindingDictionary BindingDict(byte[] b, int offset, int lower, int end)
    {
        Range(b, offset, 12, lower, end);
        int n = b[offset + 1], size = U16(b, offset + 2);
        int relativeData = 12 + n * 4;
        int data = checked(offset + relativeData);
        Range(b, offset, size, lower, end);
        Check(b[offset] == 0 && U16(b, offset + 4) == 8 &&
            U16(b, offset + 6) == relativeData, "Unsupported material dictionary layout.");
        Range(b, data, 4, offset, offset + size);
        Check(U16(b, data) == 4 && U16(b, data + 2) == 4 + n * 4 &&
            size == relativeData + 4 + n * 20, "Unsupported material dictionary stride or name slots.");
        BindingDictionary d = new BindingDictionary();
        d.Count = n; d.Data = data + 4; d.Names = d.Data + n * 4; d.End = offset + size;
        return d;
    }
    static byte[][] MaterialNames(byte[] b, int material, int end, int indexLower, BindingDictionary d, int count,
        out bool[] conflicts)
    {
        byte[][] names = new byte[count][];
        conflicts = new bool[count];
        for (int i = 0; i < d.Count; i++)
        {
            int entry = d.Data + i * 4;
            int indices = checked(material + U16(b, entry)), n = b[entry + 2];
            if (n > 0) Range(b, indices, n, indexLower, end);
            for (int previous = 0; previous < i; previous++)
                Check(!RawNameEquals(Slice(b, d.Names + previous * 16, 16),
                    Slice(b, d.Names + i * 16, 16)), "Duplicate raw names in material pairing dictionary.");
            byte[] name = Slice(b, d.Names + i * 16, 16);
            for (int j = 0; j < n; j++)
            {
                int index = b[indices + j];
                Check(index < count, "Material pairing index exceeds material count.");
                if (names[index] != null && !RawNameEquals(names[index], name)) conflicts[index] = true;
                names[index] = name;
            }
        }
        return names;
    }
    public static bool RawNameEquals(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != 16 || b.Length != 16) return false;
        for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false;
        return true;
    }
    // Inspection is independent of TEX0 admission. Returned opaque names never relax Read().
    public static List<StaticMaterialBinding> ReadStaticMaterialBindings(string path)
    {
        return ReadStaticMaterialBindings(File.ReadAllBytes(path));
    }
    // Extracts a 16-byte NSBXX raw name as a trimmed string. The decomp (NameList.cpp)
    // requires all 16 bytes for lookup, but for attribution/display the trailing nulls are
    // trimmed. Use RawNameEquals for exact comparison.
    public static string ReadTrimmedName(byte[] nameBytes)
    {
        if (nameBytes == null || nameBytes.Length == 0) return "";
        int end = nameBytes.Length;
        while (end > 0 && nameBytes[end - 1] == 0) end--;
        return Encoding.ASCII.GetString(nameBytes, 0, end);
    }
    public static List<StaticMaterialBinding> ReadStaticMaterialBindings(byte[] b)
    {
        Bounds(b, 0, 16);
        string magic = Encoding.ASCII.GetString(b, 0, 4);
        Check((magic == "BMD0" || magic == "BTX0") && U16(b, 4) == 0xfeff &&
            U32(b, 8) == b.Length, "Unsupported static binding Nitro header.");
        int header = U16(b, 12), blocks = U16(b, 14);
        Check(header >= 16 && blocks > 0 && blocks <= 64, "Invalid static binding block table.");
        Bounds(b, header, blocks * 4);
        List<StaticMaterialBinding> result = new List<StaticMaterialBinding>();
        List<int[]> ranges = new List<int[]>();
        for (int block = 0; block < blocks; block++)
        {
            int start = Number(U32(b, header + block * 4));
            Bounds(b, start, 8);
            int length = Number(U32(b, start + 4)), end = checked(start + length);
            Check(start >= header + blocks * 4 && length >= 8, "Invalid static binding block bounds.");
            Bounds(b, start, length);
            foreach (int[] r in ranges) Check(start >= r[1] || r[0] >= end, "Overlapping static binding blocks.");
            ranges.Add(new int[] {start, end});
            if (Encoding.ASCII.GetString(b, start, 4) != "MDL0") continue;
            BindingDictionary models = BindingDict(b, start + 8, start + 8, end);
            for (int model = 0; model < models.Count; model++)
            {
                int m = checked(start + Number(U32(b, models.Data + model * 4)));
                Range(b, m, 28, models.End, end);
                int modelEnd = checked(m + Number(U32(b, m)));
                Range(b, m, modelEnd - m, models.End, end);
                int material = checked(m + Number(U32(b, m + 8)));
                Range(b, material, 4, m + 28, modelEnd);
                BindingDictionary mats = BindingDict(b, material + 4, material + 4, modelEnd);
                Check(mats.Count == b[m + 24], "Material count disagrees with model header.");
                for (int j = 0; j < mats.Count; j++)
                    Range(b, checked(material + Number(U32(b, mats.Data + j * 4))), 4, mats.End, modelEnd);
                BindingDictionary images = BindingDict(b, checked(material + U16(b, material)), mats.End, modelEnd);
                BindingDictionary palettes = BindingDict(b, checked(material + U16(b, material + 2)), mats.End, modelEnd);
                Check(images.End <= material + U16(b, material + 2) ||
                    palettes.End <= material + U16(b, material), "Overlapping material pairing dictionaries.");
                bool[] tc, pc;
                int indexLower = Math.Max(images.End, palettes.End);
                byte[][] tn = MaterialNames(b, material, modelEnd, indexLower, images, mats.Count, out tc);
                byte[][] pn = MaterialNames(b, material, modelEnd, indexLower, palettes, mats.Count, out pc);
                for (int j = 0; j < mats.Count; j++)
                {
                    StaticMaterialBinding binding = new StaticMaterialBinding();
                    binding.BlockOffset = start; binding.ModelIndex = model; binding.MaterialIndex = j; binding.MaterialNameOffset = mats.Names + j * 16;
                    binding.ModelNameBytes = Slice(b, models.Names + model * 16, 16);
                    binding.MaterialNameBytes = Slice(b, mats.Names + j * 16, 16);
                    binding.TextureNameBytes = tn[j]; binding.PaletteNameBytes = pn[j];
                    binding.Reason = tc[j] || pc[j] ? "conflicting-material-index-lists" :
                        tn[j] == null ? "material-has-no-texture-list-reference" :
                        pn[j] == null ? "material-has-no-palette-list-reference" : "";
                    result.Add(binding);
                }
            }
        }
        return result;
    }
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
    static void Bounds(byte[] bytes, int offset, int count)
    {
        Check(offset >= 0 && count >= 0 && offset <= bytes.Length - count, "Nitro data is truncated or out of bounds.");
    }
    static int U16(byte[] bytes, int offset)
    {
        Bounds(bytes, offset, 2);
        return bytes[offset] | bytes[offset + 1] << 8;
    }
    static uint U32(byte[] bytes, int offset)
    {
        Bounds(bytes, offset, 4);
        return (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
    }
    static int Number(uint value)
    {
        Check(value <= Int32.MaxValue, "Nitro offset is too large.");
        return (int)value;
    }
    static byte[] Slice(byte[] bytes, int offset, int count)
    {
        Bounds(bytes, offset, count);
        byte[] copy = new byte[count];
        Buffer.BlockCopy(bytes, offset, copy, 0, count);
        return copy;
    }
    static string Name(byte[] bytes, int offset)
    {
        Bounds(bytes, offset, 16);
        int length = 0;
        while (length < 16 && bytes[offset + length] != 0) {
            Check(bytes[offset + length] >= 32 && bytes[offset + length] < 127, "Non-ASCII Nitro name needs review.");
            length++;
        }
        for (int i = length; i < 16; i++)
            Check(bytes[offset + i] == 0, "Nonzero fixed-width Nitro name padding needs raw-name binding review.");
        return Encoding.ASCII.GetString(bytes, offset, length);
    }
    static int Dictionary(byte[] bytes, int offset, int stride, out int count, out int names, bool rawInspection)
    {
        Bounds(bytes, offset, 12);
        Check(bytes[offset] == 0, "Unsupported Nitro dictionary.");
        count = bytes[offset + 1];
        int data = checked(offset + 12 + count * 4);
        Check(U16(bytes, data) == stride, "Unexpected Nitro dictionary stride.");
        data += 4;
        names = checked(data + count * stride);
        Bounds(bytes, names, count * 16);
        if (rawInspection)
        {
            Check(offset >= 60, "Nitro dictionary overlaps TEX0 header.");
            int size = U16(bytes, offset + 2);
            Bounds(bytes, offset, size);
            Check(size == names + count * 16 - offset &&
                U16(bytes, offset + 4) == 8 &&
                U16(bytes, offset + 6) == 12 + count * 4 &&
                U16(bytes, data - 2) == 4 + count * stride,
                "Unsupported Nitro dictionary offsets or name slots.");
        }
        return data;
    }
    public static Resource Read(string path)
    {
        return ReadCore(path, false);
    }
    // Inspection only: opaque names have no display key; all 16 bytes remain authoritative.
    public static Resource ReadRawNamesForInspection(string path)
    {
        return ReadCore(path, true);
    }
    public static Resource ReadRawNamesForInspection(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        return ReadCore(bytes, true);
    }
    public sealed class VerifiedMaterial
    {
        public Texture Texture;
        public Palette Palette;
        public StaticMaterialBinding Binding;
    }
    public static string DisplayName(byte[] name)
    {
        Check(name != null && name.Length == 16, "Native display name needs exactly sixteen bytes.");
        int end = Array.IndexOf(name, (byte)0); if (end < 0) end = 16;
        bool printable = true;
        for (int i = 0; i < 16; i++)
            if (i < end ? name[i] < 32 || name[i] >= 127 : name[i] != 0) printable = false;
        return printable ? Encoding.ASCII.GetString(name, 0, end) :
            "raw16:" + BitConverter.ToString(name).Replace("-", "");
    }
    public static VerifiedMaterial ReadVerifiedRawMaterial(string path, string leafSHA256,
        Func<byte[]> verifyOriginalLeaf, StaticMaterialBinding context, int textureBlock, int textureEntry,
        int paletteBlock, int paletteEntry)
    {
        Check(verifyOriginalLeaf != null && context != null && RawNameEquals(context.TextureNameBytes, context.TextureNameBytes) &&
            RawNameEquals(context.PaletteNameBytes, context.PaletteNameBytes), "Missing original proof or exact raw context.");
        byte[] original = verifyOriginalLeaf(), local = File.ReadAllBytes(path);
        Check(original != null && original.Length == local.Length, "Original leaf differs.");
        using (var sha = SHA256.Create())
            Check(String.Equals(BitConverter.ToString(sha.ComputeHash(original)).Replace("-", ""), leafSHA256,
                StringComparison.OrdinalIgnoreCase), "Original leaf hash differs.");
        for (int i = 0; i < local.Length; i++) Check(local[i] == original[i], "Local leaf differs from original source.");
        Resource resource = ReadCore(local, true);
        Texture texture = null; Palette palette = null; int textureMatches = 0, paletteMatches = 0;
        var blocks = new HashSet<int>();
        foreach (var t in resource.Textures)
        {
            blocks.Add(t.BlockOffset);
            if (!RawNameEquals(t.NameBytes, context.TextureNameBytes)) continue;
            textureMatches++;
            if (t.BlockOffset == textureBlock && t.EntryIndex == textureEntry) texture = t;
        }
        foreach (var p in resource.Palettes)
        {
            if (!RawNameEquals(p.NameBytes, context.PaletteNameBytes)) continue;
            paletteMatches++;
            if (p.BlockOffset == paletteBlock && p.EntryIndex == paletteEntry) palette = p;
        }
        Check(blocks.Count == 1 && textureBlock == paletteBlock && textureMatches == 1 && paletteMatches == 1 &&
            texture != null && palette != null, "Absent/ambiguous exact raw texture/palette entry.");
        StaticMaterialBinding selected = null;
        foreach (var binding in ReadStaticMaterialBindings(local))
        {
            if (binding.BlockOffset != context.BlockOffset || binding.ModelIndex != context.ModelIndex ||
                binding.MaterialIndex != context.MaterialIndex) continue;
            Check(selected == null && binding.Reason == "" &&
                RawNameEquals(binding.TextureNameBytes, context.TextureNameBytes) &&
                RawNameEquals(binding.PaletteNameBytes, context.PaletteNameBytes), "Exact common-material-index context differs.");
            selected = binding;
        }
        Check(selected != null, "Original material context absent.");
        texture.Name = DisplayName(texture.NameBytes); palette.Name = DisplayName(palette.NameBytes);
        return new VerifiedMaterial { Texture = texture, Palette = palette, Binding = selected };
    }
    static string InspectionName(byte[] bytes, int offset, bool rawInspection)
    {
        if (!rawInspection) return Name(bytes, offset);
        Bounds(bytes, offset, 16);
        int length = 0;
        while (length < 16 && bytes[offset + length] != 0)
        {
            if (bytes[offset + length] < 32 || bytes[offset + length] >= 127) return "";
            length++;
        }
        for (int i = length; i < 16; i++) if (bytes[offset + i] != 0) return "";
        return Encoding.ASCII.GetString(bytes, offset, length);
    }
    static Resource ReadCore(string path, bool rawInspection)
    {
        return ReadCore(File.ReadAllBytes(path), rawInspection);
    }
    static Resource ReadCore(byte[] bytes, bool rawInspection)
    {
        Bounds(bytes, 0, 16);
        string magic = Encoding.ASCII.GetString(bytes, 0, 4);
        Check(magic == "BMD0" || magic == "BTX0", "Expected decoded BMD0 or BTX0.");
        Check(U32(bytes, 8) == bytes.Length, "Nitro declared length mismatch.");
        int count = U16(bytes, 14), header = U16(bytes, 12);
        Bounds(bytes, header, count * 4);
        if (rawInspection)
        {
            Check(U16(bytes, 4) == 0xfeff && header >= 16 && count > 0 && count <= 64,
                "Unsupported Nitro header for raw-name inspection.");
            List<int[]> ranges = new List<int[]>();
            for (int i = 0; i < count; i++)
            {
                int start = Number(U32(bytes, header + i * 4));
                int size = Number(U32(bytes, checked(start + 4)));
                Check(start >= header + count * 4 && size >= 8, "Invalid Nitro block bounds.");
                Bounds(bytes, start, size);
                foreach (int[] range in ranges)
                    Check(start >= range[1] || range[0] >= start + size, "Overlapping Nitro blocks.");
                ranges.Add(new int[] { start, start + size });
            }
        }
        Resource resource = new Resource();
        for (int i = 0; i < count; i++)
        {
            int offset = Number(U32(bytes, header + i * 4));
            Bounds(bytes, offset, 8);
            if (Encoding.ASCII.GetString(bytes, offset, 4) != "TEX0") continue;
            byte[] tex = Slice(bytes, offset, Number(U32(bytes, offset + 4)));
            Bounds(tex, 0, 60);
            byte[] palette = Slice(tex, Number(U32(tex, 56)), U16(tex, 48) * 8);
            int names, n;
            int data = Dictionary(tex, U16(tex, 14), 8, out n, out names, rawInspection);
            if (rawInspection)
            {
                int textureEnd = names + n * 16;
                int paletteOffset = Number(U32(tex, 52)), paletteCount, paletteNames;
                Dictionary(tex, paletteOffset, 4, out paletteCount, out paletteNames, true);
                int paletteEnd = paletteNames + paletteCount * 16;
                Check(textureEnd <= paletteOffset || paletteEnd <= U16(tex, 14), "Overlapping Nitro dictionaries.");
                List<int[]> payloads = new List<int[]>();
                foreach (int field in new int[] { 12, 28, 40, 48 })
                {
                    int length = field == 40 ? U16(tex, 28) * 4 : U16(tex, field) * 8;
                    if (length == 0) continue;
                    int start = Number(U32(tex, field == 12 ? 20 : field == 28 ? 36 : field == 40 ? 40 : 56));
                    Bounds(tex, start, length);
                    Check(start >= 60 && (start >= textureEnd || start + length <= U16(tex, 14)) &&
                        (start >= paletteEnd || start + length <= paletteOffset), "Nitro payload overlaps header or name slots.");
                    foreach (int[] range in payloads)
                        Check(start >= range[1] || range[0] >= start + length, "Overlapping Nitro payloads.");
                    payloads.Add(new int[] { start, start + length });
                }
            }
            for (int j = 0; j < n; j++)
            {
                uint parameters = U32(tex, data + j * 8);
                Texture t = new Texture();
                t.Name = InspectionName(tex, names + j * 16, rawInspection);
                t.NameBytes = Slice(tex, names + j * 16, 16);
                t.NameOffset = checked(offset + names + j * 16);
                t.EntryIndex = j; t.BlockOffset = offset;
                t.Params = parameters;
                uint originalSize = U32(tex, data + j * 8 + 4);
                t.OriginalWidth = (int)(originalSize & 2047);
                t.OriginalHeight = (int)((originalSize >> 11) & 2047);
                t.Width = 8 << (int)((parameters >> 20) & 7);
                t.Height = 8 << (int)((parameters >> 23) & 7);
                t.Format = (int)((parameters >> 26) & 7);
                Check(t.Format > 0, "Format-zero texture cannot be decoded.");
                int pixels = checked(t.Width * t.Height);
                int length = t.Format == 2 || t.Format == 5 ? pixels / 4 :
                    t.Format == 3 ? pixels / 2 : t.Format == 7 ? pixels * 2 : pixels;
                int relative = (int)(parameters & 65535) * 8;
                int start = Number(U32(tex, t.Format == 5 ? 36 : 20));
                if (rawInspection)
                    Check(relative <= U16(tex, t.Format == 5 ? 28 : 12) * 8 - length,
                        "Texture range exceeds declared Nitro payload.");
                t.Data = Slice(tex, checked(start + relative), length);
                t.DataOffset = checked(offset + start + relative);
                t.ExtraOffset = t.Format == 5 ? checked(offset + Number(U32(tex, 40)) + relative / 2) : -1;
                t.Extra = t.Format == 5 ? Slice(tex, checked(Number(U32(tex, 40)) + relative / 2), length / 2) : new byte[0];
                resource.Textures.Add(t);
            }
            data = Dictionary(tex, Number(U32(tex, 52)), 4, out n, out names, rawInspection);
            for (int j = 0; j < n; j++)
            {
                Palette p = new Palette();
                p.Name = InspectionName(tex, names + j * 16, rawInspection);
                p.NameBytes = Slice(tex, names + j * 16, 16);
                p.NameOffset = checked(offset + names + j * 16);
                p.EntryIndex = j; p.BlockOffset = offset;
                p.Offset = U16(tex, data + j * 4) * 8;
                Check(p.Offset < palette.Length, "Palette offset exceeds TEX0 palette block.");
                p.Data = palette;
                p.DataOffset = checked(offset + Number(U32(tex, 56)) + p.Offset);
                resource.Palettes.Add(p);
            }
        }
        return resource;
    }
    public static string ContentIdentity(Texture texture)
    {
        Check(texture != null && texture.Data != null && texture.Extra != null, "Texture content identity needs decoded buffers.");
        using (SHA256 hash = SHA256.Create())
        {
            // The low 16 parameter bits are a storage offset, not texture content.
            byte[] header = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(texture.Params & 0xffff0000U), 0, header, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(texture.Width), 0, header, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(texture.Height), 0, header, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(texture.Format), 0, header, 12, 4);
            hash.TransformBlock(header, 0, header.Length, header, 0);
            hash.TransformBlock(texture.Data, 0, texture.Data.Length, texture.Data, 0);
            hash.TransformFinalBlock(texture.Extra, 0, texture.Extra.Length);
            return BitConverter.ToString(hash.Hash).Replace("-", "");
        }
    }
    static int Extend(int five) { return (five << 3) | (five >> 2); }
    static int Color(ushort rgb, int alpha)
    {
        return unchecked((int)((uint)Extend(alpha) << 24)) |
            Extend(rgb & 31) << 16 | Extend((rgb >> 5) & 31) << 8 | Extend((rgb >> 10) & 31);
    }
    static ushort PaletteColor(Palette p, int index)
    {
        Check(p != null, "Texture needs an evidenced palette.");
        return (ushort)U16(p.Data, checked(p.Offset + index * 2));
    }
    static int Blend(int a, int b, int wa, int wb, int denominator)
    {
        uint result = 0;
        for (int shift = 0; shift <= 24; shift += 8)
            result |= (uint)((wa * ((a >> shift) & 255) + wb * ((b >> shift) & 255)) / denominator) << shift;
        return unchecked((int)result);
    }
    public static Bitmap Decode(Texture t, Palette p)
    {
        int[] pixels = new int[t.Width * t.Height];
        bool zeroTransparent = (t.Params & (1u << 29)) != 0;
        for (int y = 0; y < t.Height; y++)
        for (int x = 0; x < t.Width; x++)
        {
            int n = y * t.Width + x, index = 0, alpha = 31;
            switch (t.Format)
            {
                case 1:
                    index = t.Data[n] & 31;
                    int a3 = t.Data[n] >> 5;
                    alpha = a3 << 2 | a3 >> 1;
                    break;
                case 2: index = (t.Data[n / 4] >> ((n & 3) * 2)) & 3; break;
                case 3: index = (t.Data[n / 2] >> ((n & 1) * 4)) & 15; break;
                case 4: index = t.Data[n]; break;
                case 6: index = t.Data[n] & 7; alpha = t.Data[n] >> 3; break;
                case 7:
                    ushort direct = (ushort)U16(t.Data, n * 2);
                    pixels[n] = Color(direct, (direct & 32768) != 0 ? 31 : 0);
                    continue;
                case 5:
                    int block = (y / 4) * (t.Width / 4) + x / 4;
                    int bits = 2 * (4 * (y & 3) + (x & 3));
                    int texel = (int)((U32(t.Data, block * 4) >> bits) & 3);
                    int extra = U16(t.Extra, block * 2), mode = extra >> 14;
                    int baseColor = (extra & 16383) * 2;
                    if (texel == 3 && mode < 2) { pixels[n] = 0; continue; }
                    if (mode == 1 && texel == 2 || mode == 3 && texel >= 2)
                    {
                        int c0 = Color(PaletteColor(p, baseColor), 31), c1 = Color(PaletteColor(p, baseColor + 1), 31);
                        pixels[n] = mode == 1 ? Blend(c0, c1, 1, 1, 2) :
                            texel == 2 ? Blend(c0, c1, 5, 3, 8) : Blend(c0, c1, 3, 5, 8);
                    }
                    else pixels[n] = Color(PaletteColor(p, baseColor + texel), 31);
                    continue;
                default: throw new InvalidDataException("Unsupported texture format.");
            }
            if ((t.Format == 2 || t.Format == 3 || t.Format == 4) && index == 0 && zeroTransparent) alpha = 0;
            pixels[n] = Color(PaletteColor(p, index), alpha);
        }
        return Raster(t.Width, t.Height, pixels);
    }
    public static Bitmap SpritePart(int width, int height, int bits, byte[] source, ushort[] palette)
    {
        Check(width > 0 && height > 0 && width <= 8192 && height <= 8192 && (bits == 4 || bits == 8), "Invalid sprite part dimensions or bit depth.");
        int count = checked(width * height);
        Check(source.Length == count * bits / 8, "Sprite part pixel length mismatch.");
        int[] pixels = new int[count];
        for (int n = 0; n < pixels.Length; n++)
        {
            int index = bits == 8 ? source[n] : (source[n / 2] >> ((n & 1) * 4)) & 15;
            if (index != 0 && index < palette.Length) pixels[n] = Color(palette[index], 31);
        }
        return Raster(width, height, pixels);
    }
    static Bitmap Raster(int width, int height, int[] pixels)
    {
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < height; y++) Marshal.Copy(pixels, y * width, IntPtr.Add(data.Scan0, y * data.Stride), width);
            } finally { bitmap.UnlockBits(data); }
            return bitmap;
        } catch { bitmap.Dispose(); throw; }
    }

}

public sealed class DqixNativeTextureBankRecord
{
    public int TextureEntryIndex;
    public string TextureName;
    public int PaletteEntryIndex;
    public string OutputName;
    public bool Emitted;
    public string Reason;
}

/// <summary>
/// Opt-in standalone NSBTX emission for Apicula's --more-textures use case. The
/// default is off. A paletted texture is emitted only when its own bank contains
/// exactly one palette whose embedded name is exactly textureName + "_pl".
/// </summary>
public static class DqixNativeTextureBankExporter
{
    public static List<DqixNativeTextureBankRecord> Export(string bankPath, string outputDirectory, bool moreTextures)
    {
        List<DqixNativeTextureBankRecord> results = new List<DqixNativeTextureBankRecord>();
        if (!moreTextures) return results;
        DqixTextureEvidence.Resource resource = DqixTextureEvidence.Read(bankPath);
        Directory.CreateDirectory(outputDirectory);
        HashSet<string> outputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixTextureEvidence.Texture texture in resource.Textures)
        {
            string name = DqixTextureEvidence.ReadTrimmedName(texture.NameBytes);
            DqixNativeTextureBankRecord result = new DqixNativeTextureBankRecord {
                TextureEntryIndex = texture.EntryIndex, TextureName = name, PaletteEntryIndex = -1,
                OutputName = "", Emitted = false, Reason = ""
            };
            bool safe = !String.IsNullOrEmpty(name) && name != "." && name != ".." &&
                String.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
            if (safe)
                for (int i = 0; i < name.Length; i++) if (name[i] < 0x20 || name[i] > 0x7e) { safe = false; break; }
            if (!safe) { result.Reason = "embedded-texture-name-not-safe-printable-ASCII"; results.Add(result); continue; }

            DqixTextureEvidence.Palette palette = null;
            if (texture.Format != 7)
            {
                string expectedName = name + "_pl";
                List<DqixTextureEvidence.Palette> matches = new List<DqixTextureEvidence.Palette>();
                foreach (DqixTextureEvidence.Palette candidate in resource.Palettes)
                    if (String.Equals(DqixTextureEvidence.ReadTrimmedName(candidate.NameBytes), expectedName, StringComparison.Ordinal))
                        matches.Add(candidate);
                if (matches.Count != 1)
                {
                    result.Reason = "no-unique-same-bank-palette-named:" + expectedName + ":count=" + matches.Count;
                    results.Add(result); continue;
                }
                palette = matches[0]; result.PaletteEntryIndex = palette.EntryIndex;
            }
            string outputName = name + ".png";
            if (!outputNames.Add(outputName)) { result.Reason = "duplicate-output-name"; results.Add(result); continue; }
            string outputPath = Path.Combine(outputDirectory, outputName);
            if (File.Exists(outputPath)) throw new IOException("Native texture-bank output already exists: " + outputPath);
            using (Bitmap bitmap = DqixTextureEvidence.Decode(texture, palette)) bitmap.Save(outputPath, ImageFormat.Png);
            result.OutputName = outputName; result.Emitted = true; result.Reason = "embedded-texture-name-and-unique-same-bank-name-derived-palette";
            results.Add(result);
        }
        return results;
    }
}
