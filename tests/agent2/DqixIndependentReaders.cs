// Independent readers owned by Agent 2's consolidated-conversion tests. This file must not
// reference any production Dqix type: it parses the source BNCL (PALT) / NCLR (RLCN) palette bytes
// and the written PNG files from scratch, so a test can compare the exported palette.json and
// palette.png against the source bytes without trusting the production decoder or encoder.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Dqix.Agent2.Test
{
    public sealed class IndependentPaletteSource
    {
        public string Format = "";
        public int Bits;
        public int BankSize;
        public int[] BankIds = new int[0];
        public int[] Colors = new int[0];
        public bool HasPcmp;
        public int DeclaredTtlpBytes;
    }

    public sealed class IndependentPng
    {
        public int Width;
        public int Height;
        public int BitDepth;
        public int ColorType;
        public byte[] Rgba = new byte[0];
    }

    public sealed class IndependentSwatchCheck
    {
        public bool Ok;
        public int Width;
        public int Height;
        public int PixelsCompared;
        public string Message = "";
    }

    public static class DqixIndependentReaders
    {
        static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        static int U16(byte[] b, int at)
        {
            Need(b != null && at >= 0 && at <= b.Length - 2, "u16 outside buffer");
            return b[at] | (b[at + 1] << 8);
        }

        static int I32(byte[] b, int at)
        {
            Need(b != null && at >= 0 && at <= b.Length - 4, "u32 outside buffer");
            return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24);
        }

        static uint U32(byte[] b, int at)
        {
            return (uint)I32(b, at);
        }

        static string Stamp(byte[] b, int at)
        {
            Need(b != null && at >= 0 && at <= b.Length - 4, "stamp outside buffer");
            return Encoding.ASCII.GetString(b, at, 4);
        }

        public static IndependentPaletteSource ReadPaletteSource(byte[] bytes)
        {
            Need(bytes != null && bytes.Length >= 4, "palette source is shorter than four bytes");
            string magic = Stamp(bytes, 0);
            IndependentPaletteSource result = new IndependentPaletteSource();
            if (magic == "PALT")
            {
                int size = (int)U32(bytes, 8);
                Need(size > 0 && size <= 512 && size % 2 == 0 && bytes.Length == 12 + size, "PALT byte count does not close the member");
                result.Format = "BNCL";
                result.Colors = new int[size / 2];
                for (int i = 0; i < result.Colors.Length; i++) result.Colors[i] = U16(bytes, 12 + i * 2);
                return result;
            }
            Need(magic == "RLCN", "source magic is neither PALT nor RLCN: " + magic);
            Need(U16(bytes, 4) == 0xFEFF, "RLCN byte order is not 0xFEFF");
            int version = U16(bytes, 6);
            Need(version == 0x100 || version == 0x101, "RLCN version is unsupported");
            Need(U32(bytes, 8) == (uint)bytes.Length, "RLCN total size differs from the member length");
            Need(U16(bytes, 12) == 16, "RLCN header size is not 16");
            int blockCount = U16(bytes, 14);
            Need(blockCount > 0 && blockCount <= 16, "RLCN block count is invalid");
            int cursor = 16;
            Dictionary<string, byte[]> blocks = new Dictionary<string, byte[]>();
            for (int i = 0; i < blockCount; i++)
            {
                Need(cursor + 8 <= bytes.Length, "RLCN block header is truncated");
                string tag = Stamp(bytes, cursor);
                int size = (int)U32(bytes, cursor + 4);
                Need(size >= 8 && cursor + size <= bytes.Length, "RLCN block size is invalid");
                Need(tag == "TTLP" || tag == "PMCP", "RLCN has an unexpected block " + tag);
                Need(!blocks.ContainsKey(tag), "RLCN has a duplicate block " + tag);
                byte[] payload = new byte[size - 8];
                Array.Copy(bytes, cursor + 8, payload, 0, payload.Length);
                blocks[tag] = payload;
                cursor += size;
            }
            Need(cursor == bytes.Length, "RLCN blocks do not close the member");
            Need(blocks.ContainsKey("TTLP"), "RLCN is missing TTLP");
            byte[] pltt = blocks["TTLP"];
            Need(pltt.Length >= 16, "TTLP header is truncated");
            int format = (int)U32(pltt, 0);
            int extended = (int)U32(pltt, 4);
            Need((format == 3 || format == 4) && extended <= 1, "TTLP format or extended flag is unsupported");
            result.Bits = format == 3 ? 4 : 8;
            result.BankSize = 1 << result.Bits;
            int declared = (int)U32(pltt, 8);
            int offset = (int)U32(pltt, 12);
            result.DeclaredTtlpBytes = declared;
            Need(offset >= 16 && offset <= pltt.Length, "TTLP palette offset is invalid");
            int count;
            if (blocks.ContainsKey("PMCP"))
            {
                result.HasPcmp = true;
                byte[] pcmp = blocks["PMCP"];
                Need(pcmp.Length >= 8, "PMCP header is truncated");
                count = U16(pcmp, 0);
                int indexOffset = (int)U32(pcmp, 4);
                Need(indexOffset >= 8 && indexOffset + count * 2 <= pcmp.Length, "PMCP bank index table is outside the block");
                Need(count > 0 && offset + count * result.BankSize * 2 == pltt.Length, "PMCP bank count does not match TTLP color bytes");
                int fullBytes = (result.Bits == 4 || extended != 0 ? 16 : 1) * result.BankSize * 2;
                int actualBytes = count * result.BankSize * 2;
                Need(declared == actualBytes || declared == fullBytes - actualBytes, "TTLP declared size is neither actual nor the documented complement");
                result.BankIds = new int[count];
                for (int i = 0; i < count; i++) result.BankIds[i] = U16(pcmp, indexOffset + i * 2);
            }
            else
            {
                Need(declared > 0 && declared % (result.BankSize * 2) == 0 && offset + declared == pltt.Length, "TTLP declared size does not close the color bytes");
                count = declared / (result.BankSize * 2);
                result.BankIds = new int[count];
                for (int i = 0; i < count; i++) result.BankIds[i] = i;
            }
            int maxBanks = result.Bits == 4 || extended != 0 ? 16 : 1;
            Need(count > 0 && count <= maxBanks, "NCLR bank count exceeds the format limit");
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                Need(result.BankIds[i] >= 0 && result.BankIds[i] < maxBanks, "NCLR bank id is out of range");
                Need(seen.Add(result.BankIds[i]), "NCLR bank ids are duplicated");
            }
            result.Format = "NCLR";
            result.Colors = new int[count * result.BankSize];
            for (int i = 0; i < count; i++)
                for (int c = 0; c < result.BankSize; c++)
                    result.Colors[i * result.BankSize + c] = U16(pltt, offset + (i * result.BankSize + c) * 2);
            return result;
        }

        static uint[] crcTable;

        static uint Crc32(byte[] data, int offset, int count)
        {
            if (crcTable == null)
            {
                uint[] table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                    table[n] = c;
                }
                crcTable = table;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < count; i++) crc = crcTable[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static uint BE32(byte[] b, int at)
        {
            Need(b != null && at >= 0 && at <= b.Length - 4, "u32be outside buffer");
            return ((uint)b[at] << 24) | ((uint)b[at + 1] << 16) | ((uint)b[at + 2] << 8) | b[at + 3];
        }

        static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            for (int i = 0; i < data.Length; i++)
            {
                a = (a + data[i]) % 65521u;
                b = (b + a) % 65521u;
            }
            return (b << 16) | a;
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc) return a;
            if (pb <= pc) return b;
            return c;
        }

        public static IndependentPng ReadPng(byte[] bytes)
        {
            byte[] signature = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
            Need(bytes != null && bytes.Length >= 8, "PNG is shorter than its signature");
            for (int i = 0; i < 8; i++) Need(bytes[i] == signature[i], "PNG signature byte " + i + " differs");
            int pos = 8;
            bool sawIhdr = false, sawIend = false;
            int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
            MemoryStream idat = new MemoryStream();
            while (pos + 12 <= bytes.Length)
            {
                uint length = BE32(bytes, pos);
                Need(length <= (uint)int.MaxValue && pos + 12L + length <= bytes.Length, "PNG chunk length exceeds the file");
                string type = Stamp(bytes, pos + 4);
                uint storedCrc = BE32(bytes, pos + 8 + (int)length);
                uint crc = Crc32(bytes, pos + 4, 4 + (int)length);
                Need(crc == storedCrc, "PNG chunk " + type + " CRC differs");
                if (type == "IHDR")
                {
                    Need(!sawIhdr && length == 13, "PNG IHDR is malformed");
                    width = (int)BE32(bytes, pos + 8);
                    height = (int)BE32(bytes, pos + 12);
                    bitDepth = bytes[pos + 16];
                    colorType = bytes[pos + 17];
                    int compression = bytes[pos + 18], filter = bytes[pos + 19];
                    interlace = bytes[pos + 20];
                    Need(compression == 0 && filter == 0 && interlace == 0, "PNG compression/filter/interlace method is unsupported");
                    Need(bitDepth == 8 && (colorType == 2 || colorType == 6), "PNG is not 8-bit RGB/RGBA");
                    sawIhdr = true;
                }
                else if (type == "IDAT")
                {
                    Need(sawIhdr, "PNG IDAT appears before IHDR");
                    idat.Write(bytes, pos + 8, (int)length);
                }
                else if (type == "IEND")
                {
                    sawIend = true;
                    pos += 12 + (int)length;
                    break;
                }
                pos += 12 + (int)length;
            }
            Need(sawIhdr && sawIend, "PNG is missing IHDR or IEND");
            Need(width > 0 && height > 0 && width <= 8192 && height <= 8192, "PNG dimensions are invalid");
            byte[] z = idat.ToArray();
            Need(z.Length >= 6, "PNG zlib stream is truncated");
            Need((z[0] & 15) == 8, "PNG zlib compression method is not deflate");
            Need((z[1] & 0x20) == 0, "PNG zlib preset dictionary is unsupported");
            Need(((z[0] << 8) | z[1]) % 31 == 0, "PNG zlib header check bits differ");
            int bpp = colorType == 6 ? 4 : 3;
            int stride = width * bpp;
            int expectedRaw = height * (1 + stride);
            byte[] raw;
            using (MemoryStream input = new MemoryStream(z, 2, z.Length - 6))
            using (DeflateStream deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (MemoryStream output = new MemoryStream())
            {
                deflate.CopyTo(output);
                raw = output.ToArray();
            }
            Need(raw.Length == expectedRaw, "PNG inflated byte count " + raw.Length + " differs from " + expectedRaw);
            Need(BE32(z, z.Length - 4) == Adler32(raw), "PNG zlib Adler-32 differs");
            byte[] prev = new byte[stride];
            byte[] cur = new byte[stride];
            byte[] rgba = new byte[width * height * 4];
            int source = 0, dest = 0;
            for (int y = 0; y < height; y++)
            {
                int filter = raw[source++];
                for (int x = 0; x < stride; x++)
                {
                    int value = raw[source++];
                    int a = x >= bpp ? cur[x - bpp] : 0;
                    int b = y > 0 ? prev[x] : 0;
                    int c = (y > 0 && x >= bpp) ? prev[x - bpp] : 0;
                    switch (filter)
                    {
                        case 0: break;
                        case 1: value += a; break;
                        case 2: value += b; break;
                        case 3: value += (a + b) >> 1; break;
                        case 4: value += Paeth(a, b, c); break;
                        default: throw new InvalidDataException("PNG scanline filter " + filter + " is invalid");
                    }
                    cur[x] = (byte)(value & 255);
                }
                for (int x = 0; x < width; x++)
                {
                    rgba[dest++] = cur[x * bpp];
                    rgba[dest++] = cur[x * bpp + 1];
                    rgba[dest++] = cur[x * bpp + 2];
                    rgba[dest++] = bpp == 4 ? cur[x * bpp + 3] : (byte)255;
                }
                byte[] swap = prev; prev = cur; cur = swap;
            }
            IndependentPng png = new IndependentPng();
            png.Width = width; png.Height = height; png.BitDepth = bitDepth; png.ColorType = colorType; png.Rgba = rgba;
            return png;
        }

        // The expected swatch is built from source palette bytes only: 16 columns of 16x16 cells,
        // stored color order, channel expansion (v5 << 3) | (v5 >> 2), dark background (24,27,34),
        // opaque alpha. Every decoded PNG pixel is compared.
        public static IndependentSwatchCheck CheckSwatch(byte[] sourcePaletteBytes, byte[] pngBytes)
        {
            IndependentSwatchCheck check = new IndependentSwatchCheck();
            try
            {
                IndependentPaletteSource src = ReadPaletteSource(sourcePaletteBytes);
                IndependentPng png = ReadPng(pngBytes);
                int count = src.Colors.Length;
                int columns = Math.Min(16, count);
                int rows = (count + columns - 1) / columns;
                int width = columns * 16, height = rows * 16;
                check.Width = width; check.Height = height;
                if (png.Width != width || png.Height != height)
                {
                    check.Message = "PNG is " + png.Width + "x" + png.Height + ", expected " + width + "x" + height;
                    return check;
                }
                int compared = 0;
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int index = (y / 16) * columns + (x / 16);
                        int r = 24, g = 27, b = 34;
                        if (index < count)
                        {
                            int word = src.Colors[index];
                            int r5 = word & 31, g5 = (word >> 5) & 31, b5 = (word >> 10) & 31;
                            r = (r5 << 3) | (r5 >> 2);
                            g = (g5 << 3) | (g5 >> 2);
                            b = (b5 << 3) | (b5 >> 2);
                        }
                        int at = (y * width + x) * 4;
                        compared++;
                        if (png.Rgba[at] != r || png.Rgba[at + 1] != g || png.Rgba[at + 2] != b || png.Rgba[at + 3] != 255)
                        {
                            check.Message = "pixel (" + x + "," + y + ") is (" + png.Rgba[at] + "," + png.Rgba[at + 1] + "," + png.Rgba[at + 2] + "," + png.Rgba[at + 3]
                                + "), expected (" + r + "," + g + "," + b + ",255) for color index " + index;
                            return check;
                        }
                    }
                }
                check.PixelsCompared = compared;
                check.Ok = true;
                return check;
            }
            catch (Exception error)
            {
                check.Message = error.Message;
                return check;
            }
        }

        public static string DescribePng(byte[] pngBytes)
        {
            IndependentPng png = ReadPng(pngBytes);
            return png.Width + "x" + png.Height + " colorType=" + png.ColorType + " bitDepth=" + png.BitDepth;
        }
    }
}
