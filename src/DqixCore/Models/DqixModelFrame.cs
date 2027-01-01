using System;

// Renderer output buffer. Pixels retain the established BGRA byte order; platform adapters
// decide how to present or encode the buffer without changing pixel values.
public sealed class DqixModelFrame
{
    public readonly int Width, Height;
    public readonly byte[] Pixels;
    public readonly int BackgroundR, BackgroundG, BackgroundB;
    public bool TransparentOutput;
    public bool HasVisibleGeometry;
    public bool UsedTurnedYawFallback;
    readonly float[] depth;
    public DqixModelFrame(int width, int height, int r, int g, int b)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width", "Frame dimensions outside bounded support.");
        Width = width; Height = height; BackgroundR = r; BackgroundG = g; BackgroundB = b;
        Pixels = new byte[width * height * 4]; depth = new float[width * height];
        for (int i = 0; i < Pixels.Length; i += 4) { Pixels[i] = (byte)b; Pixels[i + 1] = (byte)g; Pixels[i + 2] = (byte)r; Pixels[i + 3] = 255; }
    }
    public DqixModelFrame(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width", "Frame dimensions outside bounded support.");
        Width = width; Height = height; Pixels = new byte[width * height * 4]; depth = new float[width * height]; TransparentOutput = true;
    }
    public float[] Depth { get { return depth; } }
}
