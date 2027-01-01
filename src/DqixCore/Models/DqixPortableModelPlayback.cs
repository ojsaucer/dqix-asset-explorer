using System;
using System.IO;
using System.Linq;
using Dqix.Rendering;

/// <summary>A prepared native model plus one exact skeletal clip, held for frame-by-frame rendering.</summary>
public sealed class DqixPortableModelPlayback
{
    private readonly DqixNsbmdModel _model;
    public DqixPortableNsbcaAnimation Clip { get; private set; }
    public int Frames { get { return Clip == null ? 0 : Clip.Frames; } }

    private DqixPortableModelPlayback(DqixNsbmdModel model, DqixPortableNsbcaAnimation clip)
    {
        _model = model;
        Clip = clip;
    }

    public static DqixPortableModelPlayback Load(string workspace, string modelResource, string animationResource)
    {
        DqixNsbmdModel model = DqixNsbmdSceneBuilder.ReadWorkspaceModel(workspace, modelResource);
        byte[] bytes = DqixNsbmdSceneBuilder.ReadWorkspaceMemberBytes(workspace, animationResource);
        var clips = DqixPortableNsbca.Read(bytes, animationResource);
        DqixPortableNsbcaAnimation stand = clips.FirstOrDefault(clip => String.Equals(Normalize(clip.Name), "stand", StringComparison.Ordinal))
            ?? clips.FirstOrDefault(clip => String.Equals(Normalize(clip.Name), "idle", StringComparison.Ordinal))
            ?? clips.FirstOrDefault(clip => Normalize(clip.Name).StartsWith("idle_", StringComparison.Ordinal));
        if (stand == null) throw new InvalidDataException("The verified animation resource has no Stand or Idle clip.");
        return new DqixPortableModelPlayback(model, stand);
    }

    public RenderScene BuildScene(int frame)
    {
        if (Clip == null) throw new InvalidOperationException("No verified skeletal clip is loaded.");
        return DqixNsbmdSceneBuilder.Build(_model, Clip, frame);
    }

    private static string Normalize(string value) => (value ?? "").Trim().ToLowerInvariant();
}
