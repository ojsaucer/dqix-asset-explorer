using System;

// Decoded texture bytes in the established BGRA order. Decoding and file access are performed by
// platform adapters; this type stores only explicit pixel bytes and verified addressing metadata.
public sealed class DqixModelTexture
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Pixels { get; private set; }
    bool? alphaEvidence;
    public bool HasAlphaEvidence
    {
        get
        {
            if (!alphaEvidence.HasValue)
            {
                bool found = false;
                if (Pixels != null) for (int i = 3; i < Pixels.Length; i += 4) if (Pixels[i] < 255) { found = true; break; }
                alphaEvidence = found;
            }
            return alphaEvidence.Value;
        }
    }
    public bool RepeatS, RepeatT, MirrorS, MirrorT;
    public static DqixModelTexture FromBgra(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0 || pixels == null || pixels.Length != checked(width * height * 4))
            throw new ArgumentException("Texture requires a complete BGRA pixel buffer.");
        return new DqixModelTexture { Width = width, Height = height, Pixels = pixels };
    }
}
