using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Dqix.Preparation
{
    /// <summary>Native BTP0 pattern-key references used by texture candidate preparation.</summary>
    public static class DqixNativeNitroPatternReader
    {
        public sealed class PatternReference
        {
            public string Pattern, Material, Texture, Palette;
            public int Frame;
        }
        sealed class Dictionary
        {
            public int Count, Data, Names;
        }
        static void Need(bool value, string message)
        {
            if (!value) throw new InvalidDataException(message);
        }
        static void Range(byte[] bytes, int offset, int length)
        {
            Need(bytes != null && offset >= 0 && length >= 0 && offset <= bytes.Length - length,
                "BTP0 range leaves the resource.");
        }
        static int U16(byte[] bytes, int offset)
        {
            Range(bytes, offset, 2);
            return bytes[offset] | bytes[offset + 1] << 8;
        }
        static uint U32(byte[] bytes, int offset)
        {
            Range(bytes, offset, 4);
            return (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
        }
        static int Offset(byte[] bytes, int offset)
        {
            uint value = U32(bytes, offset);
            Need(value <= Int32.MaxValue, "BTP0 offset exceeds supported range.");
            return (int)value;
        }
        static string Name(byte[] bytes, int offset)
        {
            Range(bytes, offset, 16);
            int count = 0;
            while (count < 16 && bytes[offset + count] != 0)
            {
                Need(bytes[offset + count] >= 32 && bytes[offset + count] < 127,
                    "BTP0 name is not printable ASCII.");
                count++;
            }
            for (int i = count; i < 16; i++) Need(bytes[offset + i] == 0, "BTP0 name padding is nonzero.");
            return Encoding.ASCII.GetString(bytes, offset, count);
        }
        static Dictionary ReadDictionary(byte[] bytes, int offset, int stride, int sectionEnd)
        {
            Range(bytes, offset, 12);
            Need(bytes[offset] == 0, "Unsupported BTP0 dictionary header.");
            int count = bytes[offset + 1];
            int data = checked(offset + 12 + count * 4);
            Range(bytes, data, 4);
            Need(U16(bytes, data) == stride, "Unexpected BTP0 dictionary entry stride.");
            data += 4;
            int names = checked(data + count * stride);
            Need(names <= sectionEnd && count <= (sectionEnd - names) / 16, "BTP0 dictionary names leave the section.");
            return new Dictionary { Count = count, Data = data, Names = names };
        }
        public static List<PatternReference> Read(byte[] bytes)
        {
            Range(bytes, 0, 20);
            Need(Encoding.ASCII.GetString(bytes, 0, 4) == "BTP0" &&
                U16(bytes, 4) == 0xfeff && Offset(bytes, 8) == bytes.Length && U16(bytes, 12) == 16,
                "Invalid BTP0 header.");
            int sections = U16(bytes, 14);
            Need(sections > 0 && sections <= 16 && 16 + sections * 4 <= bytes.Length, "BTP0 section count.");
            List<PatternReference> references = new List<PatternReference>();
            for (int s = 0; s < sections; s++)
            {
                int block = Offset(bytes, 16 + s * 4);
                Range(bytes, block, 8);
                int blockSize = Offset(bytes, block + 4);
                Need(Encoding.ASCII.GetString(bytes, block, 4) == "PAT0" &&
                    blockSize >= 8 && blockSize <= bytes.Length - block,
                    "Invalid BTP0 PAT0 section.");
                int end = block + blockSize;
                Dictionary clips = ReadDictionary(bytes, block + 8, 4, end);
                for (int c = 0; c < clips.Count; c++)
                {
                    int animation = checked(block + Offset(bytes, clips.Data + c * 4));
                    Range(bytes, animation, 12);
                    int frames = U16(bytes, animation + 4);
                    Need(frames > 0, "BTP0 clip has no frames.");
                    int textureCount = bytes[animation + 6], paletteCount = bytes[animation + 7];
                    int textureNames = checked(animation + U16(bytes, animation + 8));
                    int paletteNames = checked(animation + U16(bytes, animation + 10));
                    Range(bytes, textureNames, textureCount * 16);
                    Range(bytes, paletteNames, paletteCount * 16);
                    Dictionary tracks = ReadDictionary(bytes, animation + 12, 8, end);
                    string pattern = Name(bytes, clips.Names + c * 16);
                    for (int t = 0; t < tracks.Count; t++)
                    {
                        int entry = tracks.Data + t * 8;
                        uint keyCount = U32(bytes, entry);
                        Need(keyCount > 0 && keyCount <= 65536, "BTP0 pattern key count.");
                        int keys = checked(animation + U16(bytes, entry + 6));
                        Range(bytes, keys, checked((int)keyCount * 4));
                        string material = Name(bytes, tracks.Names + t * 16);
                        int previous = -1;
                        for (int k = 0; k < keyCount; k++)
                        {
                            int key = keys + k * 4;
                            int frame = U16(bytes, key), textureIndex = bytes[key + 2], paletteIndex = bytes[key + 3];
                            Need(frame >= previous && frame < frames &&
                                textureIndex < textureCount && paletteIndex < paletteCount,
                                "Invalid BTP0 pattern key indices.");
                            previous = frame;
                            references.Add(new PatternReference {
                                Pattern = pattern, Material = material,
                                Texture = Name(bytes, textureNames + textureIndex * 16),
                                Palette = Name(bytes, paletteNames + paletteIndex * 16),
                                Frame = frame
                            });
                        }
                    }
                }
            }
            return references;
        }
    }
}
