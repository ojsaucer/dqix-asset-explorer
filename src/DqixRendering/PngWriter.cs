// Minimal platform-independent PNG writer (RGBA8888, 8-bit, filter 0, zlib stream).
// No System.Drawing or native image library is needed, so it works on Windows and Linux.
using System;
using System.IO;
using System.IO.Compression;

namespace Dqix.Rendering
{
    public static class PngWriter
    {
        static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        // Writes RGBA8888 pixels, top row first. Alpha is written unchanged.
        public static void WriteRgba(string path, int width, int height, byte[] rgba)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException("width");
            if (rgba == null || rgba.Length < checked(width * height * 4)) throw new ArgumentException("Pixel buffer is smaller than width*height*4.", "rgba");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(Signature, 0, Signature.Length);
                byte[] ihdr = new byte[13];
                WriteBigEndian(ihdr, 0, (uint)width);
                WriteBigEndian(ihdr, 4, (uint)height);
                ihdr[8] = 8;   // bit depth
                ihdr[9] = 6;   // colour type RGBA
                ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
                WriteChunk(stream, "IHDR", ihdr);

                byte[] raw = new byte[checked(height * (1 + width * 4))];
                int src = 0, dst = 0;
                for (int y = 0; y < height; y++)
                {
                    raw[dst++] = 0; // filter type: None
                    Buffer.BlockCopy(rgba, src, raw, dst, width * 4);
                    src += width * 4;
                    dst += width * 4;
                }
                byte[] compressed;
                using (var memory = new MemoryStream())
                {
                    using (var zlib = new ZLibStream(memory, CompressionLevel.Optimal, leaveOpen: true))
                        zlib.Write(raw, 0, raw.Length);
                    compressed = memory.ToArray();
                }
                WriteChunk(stream, "IDAT", compressed);
                WriteChunk(stream, "IEND", Array.Empty<byte>());
            }
        }

        static void WriteBigEndian(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        static void WriteChunk(Stream stream, string type, byte[] data)
        {
            byte[] length = new byte[4];
            WriteBigEndian(length, 0, (uint)data.Length);
            stream.Write(length, 0, 4);
            byte[] typeBytes = new byte[4];
            for (int i = 0; i < 4; i++) typeBytes[i] = (byte)type[i];
            stream.Write(typeBytes, 0, 4);
            if (data.Length > 0) stream.Write(data, 0, data.Length);
            uint crc = Crc(new byte[0], 0, 0, 0xFFFFFFFFu);
            crc = Crc(typeBytes, 0, 4, crc);
            if (data.Length > 0) crc = Crc(data, 0, data.Length, crc);
            crc ^= 0xFFFFFFFFu;
            byte[] crcBytes = new byte[4];
            WriteBigEndian(crcBytes, 0, crc);
            stream.Write(crcBytes, 0, 4);
        }

        static readonly uint[] CrcTable = BuildCrcTable();

        static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        static uint Crc(byte[] data, int offset, int count, uint crc)
        {
            for (int i = 0; i < count; i++) crc = CrcTable[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }
    }
}
