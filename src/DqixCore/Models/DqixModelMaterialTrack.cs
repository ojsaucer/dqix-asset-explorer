// Platform-neutral model material and pattern animation contracts. These records contain only
// verified source identities and channel samples; renderer-specific pixel and geometry types stay
// at their respective boundaries.
using System.Collections.Generic;
using System.Numerics;

public sealed class DqixModelMaterialTrack
{
    public string ClipName;
    public string Material;
    public int Frames;
    public int[][] Channels;
    public bool UV;
}

public sealed class DqixModelPatternKey
{
    public int Frame;
    public string Texture;
    public string Palette;
    public string Path;
    public string TextureSHA256;
    public List<Vector2> UV = new List<Vector2>();
}

public sealed class DqixModelPatternTrack
{
    public string Material;
    public readonly List<DqixModelPatternKey> Keys = new List<DqixModelPatternKey>();
    public DqixModelPatternKey Sample(int frame)
    {
        if (Keys.Count == 0) return null;
        var key = Keys[0];
        foreach (var next in Keys) { if (next.Frame > frame) break; key = next; }
        return key;
    }
}

public sealed class DqixModelPatternClip
{
    public string Name;
    public int Frames;
    public readonly List<DqixModelPatternTrack> Tracks = new List<DqixModelPatternTrack>();
}
