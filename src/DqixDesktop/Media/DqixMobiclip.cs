using System;
using System.IO;
using System.Text;

// Mobiclip frame header, read with our own bit reader.
//
// Source of this layout: "The Mobiclip Formats" (quatric, gist 3e2f0caa5c22a9a8b24d9cf1ffdfe860),
// sections 2.2 and 2.3. No code is copied from FFmpeg or LibMobiclip; the bit order and the header
// fields come from that document.
//
// Bits are read MSB-first over 16-bit little-endian words: each pair of bytes is swapped before the
// bits are taken, and every payload is padded to a 16-bit boundary.
//
//   bit 0    : 1 = intra frame, 0 = inter frame
//   intra    : bit moflex (0 = DS .mods, YCgCo, V then U), bits[2] = dct table index, bits[6] = quantizer
//   inter    : se(v) quantizer delta from the previous frame's quantizer
//
// The rest of the frame (intra modes, residuals, motion) is not decoded: the mode and run/level VLC
// tables are not published in that document, and this file refuses to guess them.
public static class DqixMobiclip
{
    public sealed class FrameHeader
    {
        public bool Intra;
        public bool Moflex;
        public int DctTable;
        public int Quantizer;
        public int QuantizerDelta;
        public int BitsUsed;
        public string Describe()
        {
            StringBuilder text = new StringBuilder();
            text.Append(Intra ? "intra" : "inter");
            if (Intra) text.Append(", ").Append(Moflex ? "MOFLEX variant (YCbCr, U then V)" : "MODS variant (YCgCo, V then U)")
                          .Append(", dct table ").Append(DctTable);
            else text.Append(", quantizer delta ").Append(QuantizerDelta);
            text.Append(", quantizer ").Append(Quantizer).Append(", ").Append(BitsUsed).Append(" bit(s)");
            return text.ToString();
        }
    }

    // MSB-first bit reader over byte-swapped 16-bit little-endian words.
    public sealed class BitReader
    {
        private readonly byte[] data;
        private readonly int limit;
        public int BitPosition;
        public BitReader(byte[] payload, int offset, int length)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            if (offset < 0 || length < 0 || offset + length > payload.Length)
                throw new ArgumentOutOfRangeException("length", "Payload range is outside the frame.");
            data = payload;
            limit = (offset + length) & ~1;
            if (limit > offset + length) limit = offset + length;
            Start = offset;
            End = offset + length;
        }
        public int Start { get; private set; }
        public int End { get; private set; }
        public int BitsLeft { get { return (End - Start) * 8 - BitPosition; } }
        public int ReadBit()
        {
            if (BitPosition >= (End - Start) * 8) throw new InvalidDataException("Bit reader ran past the payload after " + BitPosition + " bit(s).");
            int word = BitPosition >> 4;
            int bitInWord = BitPosition & 15;
            int first = Start + word * 2;
            int second = first + 1 < End ? first + 1 : first;
            // Little-endian word read, then taken from its most significant bit down.
            int value = data[first] | (second > first ? data[second] << 8 : 0);
            BitPosition++;
            return (value >> (15 - bitInWord)) & 1;
        }
        public int ReadBits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++) value = (value << 1) | ReadBit();
            return value;
        }
        // Signed Exp-Golomb, as the inter-frame quantizer delta uses it.
        public int ReadSignedGolomb()
        {
            int zeros = 0;
            while (ReadBit() == 0)
            {
                zeros++;
                if (zeros > 31) throw new InvalidDataException("Exp-Golomb prefix ran past 31 zeros.");
            }
            int rest = zeros == 0 ? 0 : ReadBits(zeros);
            int magnitude = (1 << zeros) - 1 + rest;
            return (magnitude & 1) == 1 ? (magnitude + 1) / 2 : -(magnitude / 2);
        }
    }

    public const int MinQuantizer = 12;
    public const int MaxQuantizer = 161;

    // Reads the header of one frame payload. The quantizer is absolute on an intra frame and a delta
    // from previousQuantizer on an inter frame, so the caller must pass the frame before it.
    public static FrameHeader ReadFrameHeader(byte[] payload, int previousQuantizer)
    {
        if (payload == null || payload.Length < 2) throw new InvalidDataException("A frame payload of at least 2 bytes is required.");
        BitReader reader = new BitReader(payload, 0, payload.Length);
        FrameHeader header = new FrameHeader();
        header.Intra = reader.ReadBit() == 1;
        if (header.Intra)
        {
            header.Moflex = reader.ReadBit() == 1;
            header.DctTable = reader.ReadBits(2);
            header.Quantizer = reader.ReadBits(6);
        }
        else
        {
            header.QuantizerDelta = reader.ReadSignedGolomb();
            header.Quantizer = previousQuantizer + header.QuantizerDelta;
        }
        header.BitsUsed = reader.BitPosition;
        return header;
    }

    // True when the header is inside the range the format allows; used as the test's evidence that
    // the bit order is right on real payloads.
    public static bool QuantizerInRange(FrameHeader header)
    {
        return header != null && header.Quantizer >= MinQuantizer && header.Quantizer <= MaxQuantizer;
    }

    public static string Explain()
    {
        return "Mobiclip header reader only. Layout from \"The Mobiclip Formats\" (quatric gist), sections 2.2 and 2.3. "
            + "The frame body is not decoded: the intra mode, block mask and run/level VLC tables are not in that document.";
    }
}
