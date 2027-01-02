using System;
using System.IO;

/// <summary>Platform-neutral decoder for verified texture-inspector member data.</summary>
public static class DqixTextureInspectorPixels
{
    /// <summary>Returns texels packed as 0xRRGGBBAA, matching the inspector's pixel readout.</summary>
    public static uint[] DecodedRgbaPixels(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette palette)
    {
        if (texture == null || texture.NativeData == null) throw new ArgumentException("A verified texture is required.", nameof(texture));
        if (palette != null && !HasPalette(texture, palette)) throw new InvalidDataException("Palette is not an exact material-proved palette relationship for this texture member.");
        if (texture.Width <= 0 || texture.Height <= 0) throw new InvalidDataException("Texture dimensions are invalid.");

        var count = checked(texture.Width * texture.Height);
        var output = new uint[count];
        var zeroTransparent = (texture.NativeParameters & (1u << 29)) != 0;
        for (var y = 0; y < texture.Height; y++)
        for (var x = 0; x < texture.Width; x++)
        {
            var pixel = y * texture.Width + x;
            var index = 0;
            var alpha = 31;
            switch (texture.FormatCode)
            {
                case 1:
                    RequireLength(texture.NativeData, pixel + 1, "A3I5 texture is truncated.");
                    index = texture.NativeData[pixel] & 31;
                    var a3 = texture.NativeData[pixel] >> 5;
                    alpha = a3 << 2 | a3 >> 1;
                    break;
                case 2:
                    RequireLength(texture.NativeData, pixel / 4 + 1, "4-color texture is truncated.");
                    index = (texture.NativeData[pixel / 4] >> ((pixel & 3) * 2)) & 3;
                    break;
                case 3:
                    RequireLength(texture.NativeData, pixel / 2 + 1, "16-color texture is truncated.");
                    index = (texture.NativeData[pixel / 2] >> ((pixel & 1) * 4)) & 15;
                    break;
                case 4:
                    RequireLength(texture.NativeData, pixel + 1, "256-color texture is truncated.");
                    index = texture.NativeData[pixel];
                    break;
                case 5:
                    if (texture.Width % 4 != 0 || texture.Height % 4 != 0) throw new InvalidDataException("4x4-compressed texture dimensions are invalid.");
                    var block = (y / 4) * (texture.Width / 4) + x / 4;
                    var dataOffset = checked(block * 4);
                    var extraOffset = checked(block * 2);
                    RequireLength(texture.NativeData, dataOffset + 4, "4x4-compressed texture data is truncated.");
                    RequireLength(texture.NativeExtra, extraOffset + 2, "4x4-compressed texture parameters are truncated.");
                    var bits = 2 * (4 * (y & 3) + (x & 3));
                    var texel = (int)((ReadU32(texture.NativeData, dataOffset) >> bits) & 3);
                    var extra = ReadU16(texture.NativeExtra, extraOffset);
                    var mode = extra >> 14;
                    var baseColor = (extra & 16383) * 2;
                    if (texel == 3 && mode < 2) { output[pixel] = 0; continue; }
                    if ((mode == 1 && texel == 2) || (mode == 3 && texel >= 2))
                    {
                        var c0 = PaletteColor(palette, baseColor);
                        var c1 = PaletteColor(palette, baseColor + 1);
                        output[pixel] = mode == 1
                            ? Blend(c0, c1, 1, 1, 2)
                            : texel == 2 ? Blend(c0, c1, 5, 3, 8) : Blend(c0, c1, 3, 5, 8);
                    }
                    else output[pixel] = PaletteColor(palette, baseColor + texel);
                    continue;
                case 6:
                    RequireLength(texture.NativeData, pixel + 1, "A5I3 texture is truncated.");
                    index = texture.NativeData[pixel] & 7;
                    alpha = texture.NativeData[pixel] >> 3;
                    break;
                case 7:
                    RequireLength(texture.NativeData, checked(pixel * 2 + 2), "Direct-color texture is truncated.");
                    var direct = ReadU16(texture.NativeData, pixel * 2);
                    output[pixel] = Color(direct, (direct & 32768) != 0 ? 31 : 0);
                    continue;
                default:
                    throw new InvalidDataException("Unsupported texture format code " + texture.FormatCode + ".");
            }

            if ((texture.FormatCode == 2 || texture.FormatCode == 3 || texture.FormatCode == 4) && index == 0 && zeroTransparent) alpha = 0;
            output[pixel] = Color(PaletteRgb(palette, index), alpha);
        }
        return output;
    }

    /// <summary>Returns the stored palette index at a texel, or null for direct-colour formats.</summary>
    public static int? PaletteIndexAt(DqixTextureInspectorTexture texture, int x, int y)
    {
        if (texture == null || texture.NativeData == null || x < 0 || y < 0 || x >= texture.Width || y >= texture.Height) return null;
        var pixel = checked(y * texture.Width + x);
        switch (texture.FormatCode)
        {
            case 1: return (uint)pixel < (uint)texture.NativeData.Length ? texture.NativeData[pixel] & 31 : (int?)null;
            case 2: return (uint)(pixel / 4) < (uint)texture.NativeData.Length ? (texture.NativeData[pixel / 4] >> ((pixel & 3) * 2)) & 3 : (int?)null;
            case 3: return (uint)(pixel / 2) < (uint)texture.NativeData.Length ? (texture.NativeData[pixel / 2] >> ((pixel & 1) * 4)) & 15 : (int?)null;
            case 4: return (uint)pixel < (uint)texture.NativeData.Length ? texture.NativeData[pixel] : (int?)null;
            case 5:
                if (texture.NativeExtra == null || texture.Width % 4 != 0 || texture.Height % 4 != 0) return null;
                var block = (y / 4) * (texture.Width / 4) + x / 4;
                var blockOffset = checked(block * 2);
                var texelOffset = checked(block * 4);
                if (blockOffset > texture.NativeExtra.Length - 2 || texelOffset > texture.NativeData.Length - 4) return null;
                var bits = 2 * (4 * (y & 3) + (x & 3));
                var texel = (int)((ReadU32(texture.NativeData, texelOffset) >> bits) & 3);
                var extra = ReadU16(texture.NativeExtra, blockOffset);
                return (extra & 16383) * 2 + texel;
            case 6: return (uint)pixel < (uint)texture.NativeData.Length ? texture.NativeData[pixel] & 7 : (int?)null;
            default: return null;
        }
    }

    static bool HasPalette(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette palette)
    {
        foreach (var candidate in texture.Palettes)
            if (candidate != null && String.Equals(candidate.Identity, palette.Identity, StringComparison.Ordinal)) return true;
        return false;
    }

    static uint PaletteColor(DqixTextureInspectorPalette palette, int index)
    {
        return Color(PaletteRgb(palette, index), 31);
    }

    static ushort PaletteRgb(DqixTextureInspectorPalette palette, int index)
    {
        if (palette == null || palette.NativeData == null) throw new InvalidDataException("Texture needs an evidenced palette.");
        var offset = checked(palette.NativeOffset + index * 2);
        if (index < 0 || offset < 0 || offset > palette.NativeData.Length - 2) throw new InvalidDataException("Texture palette index exceeds the verified palette bytes.");
        return ReadU16(palette.NativeData, offset);
    }

    static uint Color(ushort rgb, int alpha)
    {
        var r = Extend(rgb & 31);
        var g = Extend((rgb >> 5) & 31);
        var b = Extend((rgb >> 10) & 31);
        return (uint)(r << 24 | g << 16 | b << 8 | Extend(alpha));
    }

    static uint Blend(uint a, uint b, int wa, int wb, int denominator)
    {
        uint result = 0;
        for (var shift = 0; shift <= 24; shift += 8)
            result |= (uint)((wa * (int)((a >> shift) & 255) + wb * (int)((b >> shift) & 255)) / denominator) << shift;
        return result;
    }

    static int Extend(int five) => (five << 3) | (five >> 2);
    static ushort ReadU16(byte[] data, int offset) => (ushort)(data[offset] | data[offset + 1] << 8);
    static uint ReadU32(byte[] data, int offset) => (uint)(data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24);
    static void RequireLength(byte[] data, int length, string message)
    {
        if (data == null || length < 0 || data.Length < length) throw new InvalidDataException(message);
    }
}
