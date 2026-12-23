using System;
using System.IO;
using System.Text;

public static class DqixOverlayEvidence
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    public static byte[] DecodeBlz(byte[] input, int expectedLength)
    {
        Require(input != null && input.Length >= 8, "Truncated BLZ footer.");
        Require(expectedLength > input.Length && expectedLength <= 64 * 1024 * 1024,
            "Unsupported BLZ output size.");
        int footer = input.Length - 8;
        int compressedLength = input[footer] | input[footer + 1] << 8 | input[footer + 2] << 16;
        int headerLength = input[footer + 3];
        uint extraLength = BitConverter.ToUInt32(input, footer + 4);
        Require((long)input.Length + extraLength == expectedLength, "BLZ/runtime output size mismatch.");
        Require(headerLength >= 8 && headerLength <= compressedLength &&
            compressedLength <= input.Length, "Invalid BLZ footer bounds.");
        for (int i = input.Length - headerLength; i < footer; i++)
            Require(input[i] == 0xff, "Invalid BLZ footer padding.");

        // The footer's compressed span includes its padding/footer, not the raw prefix.
        int prefix = input.Length - compressedLength;
        int source = input.Length - headerLength;
        int destination = expectedLength;
        byte[] output = new byte[expectedLength];
        Buffer.BlockCopy(input, 0, output, 0, prefix);
        while (destination > prefix)
        {
            Require(source > prefix, "Truncated BLZ control byte.");
            int flags = input[--source];
            for (int bit = 7; bit >= 0 && destination > prefix; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    Require(source > prefix, "Truncated BLZ literal.");
                    output[--destination] = input[--source];
                }
                else
                {
                    Require(source - prefix >= 2, "Truncated BLZ backreference.");
                    int high = input[--source], low = input[--source];
                    int length = (high >> 4) + 3, distance = ((high & 15) << 8 | low) + 3;
                    Require(length <= destination - prefix, "BLZ backreference exceeds output.");
                    for (int i = 0; i < length; i++)
                    {
                        --destination;
                        Require(destination + distance < output.Length, "BLZ backreference precedes decoded bytes.");
                        output[destination] = output[destination + distance];
                    }
                }
            }
        }
        Require(source == prefix, "BLZ has unexplained compressed bytes.");
        return output;
    }

    public static string ReadAsciiString(byte[] bytes, int offset, int maximumLength)
    {
        Require(bytes != null && offset >= 0 && maximumLength > 0 &&
            offset <= bytes.Length - maximumLength, "Runtime string bounds are invalid.");
        for (int length = 0; length < maximumLength; length++)
        {
            byte value = bytes[offset + length];
            if (value == 0) return Encoding.ASCII.GetString(bytes, offset, length);
            Require(value >= 32 && value <= 126, "Runtime string is not printable ASCII.");
        }
        throw new InvalidDataException("Runtime string is not terminated within its symbol envelope.");
    }
}
