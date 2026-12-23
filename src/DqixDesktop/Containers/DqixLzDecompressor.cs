// Managed Nitro LZ10/LZ11 decompressor (replaces DQIXDecompress.exe dependency).
using System;
using System.IO;
using System.Text;

public static class DqixLzDecompressor
{
    public static byte[] Decompress(byte[] input)
    {
        if (input == null || input.Length < 4) throw new InvalidDataException("LZ input too short.");
        byte type = input[0];
        if (type == 0x10) return DecompressLz10(input);
        if (type == 0x11) return DecompressLz11(input);
        throw new InvalidDataException("Unknown LZ type: 0x" + type.ToString("X2"));
    }

    public static byte[] DecompressLz10(byte[] input)
    {
        if (input == null || input.Length < 4 || input[0] != 0x10) throw new InvalidDataException("Expected LZ10.");
        int size = input[1] | (input[2] << 8) | (input[3] << 16);
        if (size <= 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ10 size.");
        byte[] output = new byte[size];
        int ip = 4, op = 0;
        while (op < size)
        {
            if (ip >= input.Length) throw new InvalidDataException("LZ10 flags truncated.");
            int flags = input[ip++];
            for (int bit = 7; bit >= 0 && op < size; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    if (ip >= input.Length) throw new InvalidDataException("LZ10 literal truncated.");
                    output[op++] = input[ip++];
                }
                else
                {
                    if (ip + 1 >= input.Length) throw new InvalidDataException("LZ10 backref truncated.");
                    int a = input[ip++], b = input[ip++];
                    int length = (a >> 4) + 3;
                    int distance = ((a & 0x0F) << 8 | b) + 1;
                    if (distance > op || length > size - op) throw new InvalidDataException("LZ10 backref bounds.");
                    for (int j = 0; j < length; j++) { output[op] = output[op - distance]; op++; }
                }
            }
        }
        return output;
    }

    public static byte[] DecompressLz11(byte[] input)
    {
        if (input == null || input.Length < 4 || input[0] != 0x11) throw new InvalidDataException("Expected LZ11.");
        int size = input[1] | (input[2] << 8) | (input[3] << 16);
        int start = 4;
        if (size == 0)
        {
            if (input.Length < 8) throw new InvalidDataException("LZ11 extended header truncated.");
            uint extended = BitConverter.ToUInt32(input, 4);
            if (extended > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ11 size.");
            size = (int)extended; start = 8;
        }
        if (size <= 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ11 size.");
        byte[] output = new byte[size];
        int ip = start, op = 0;
        while (op < size)
        {
            if (ip >= input.Length) throw new InvalidDataException("LZ11 flags truncated.");
            int flags = input[ip++];
            for (int bit = 7; bit >= 0 && op < size; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    if (ip >= input.Length) throw new InvalidDataException("LZ11 literal truncated.");
                    output[op++] = input[ip++];
                }
                else
                {
                    if (ip >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                    int b0 = input[ip++];
                    int length, distance;
                    int form = b0 >> 4;
                    if (form >= 2)
                    {
                        // 2-byte form
                        if (ip >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                        int b1 = input[ip++];
                        length = form + 1;
                        distance = ((b0 & 0x0F) << 8 | b1) + 1;
                    }
                    else if (form == 0)
                    {
                        if (ip + 1 >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                        int b1 = input[ip++];
                        int b2 = input[ip++];
                        length = (((b0 & 0x0F) << 4) | (b1 >> 4)) + 0x11;
                        distance = ((b1 & 0x0F) << 8 | b2) + 1;
                    }
                    else
                    {
                        if (ip + 2 >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                        int b1 = input[ip++], b2 = input[ip++], b3 = input[ip++];
                        length = (((b0 & 0x0F) << 12) | (b1 << 4) | (b2 >> 4)) + 0x111;
                        distance = ((b2 & 0x0F) << 8 | b3) + 1;
                    }
                    if (distance > op || length > size - op) throw new InvalidDataException("LZ11 backref bounds.");
                    for (int j = 0; j < length; j++) { output[op] = output[op - distance]; op++; }
                }
            }
        }
        return output;
    }

    // File-based helper for use as a DQIXDecompress replacement.
    public static void Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("Usage: DqixLzDecompress <input> <output>"); return; }
        byte[] input = File.ReadAllBytes(args[0]);
        byte[] output = Decompress(input);
        File.WriteAllBytes(args[1], output);
        Console.WriteLine("Decompressed " + input.Length + " -> " + output.Length + " bytes.");
    }
}
