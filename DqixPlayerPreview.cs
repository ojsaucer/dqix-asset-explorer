using System;
using System.Collections.Generic;

// Worker D: player scene and animation adapter schemas/interfaces.

public class DqixPlayerPreviewPartBinding
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string PartId = "";
    public string SourceHash = "";
    public double OffsetX;
    public double OffsetY;
    public double OffsetZ;
    public double ScaleX = 1.0;
    public double ScaleY = 1.0;
    public double ScaleZ = 1.0;
    public string MaterialBinding = "";

    public DqixPlayerPreviewPartBinding() { }
}

public class DqixPlayerPreviewConfiguration : IPlayerPreviewConfiguration
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ConfigurationId = "";
    public string TargetSkeletonId = "";
    public List<DqixPlayerPreviewPartBinding> Parts = new List<DqixPlayerPreviewPartBinding>();
    public string AnimationClipId = "";
    public bool UseAnimation;
    public string Provenance = "user-selected";
    public string Confidence = "unknown";

    public DqixPlayerPreviewConfiguration() { }

    string IPlayerPreviewConfiguration.ConfigurationId { get { return ConfigurationId; } set { ConfigurationId = value; } }
    string IPlayerPreviewConfiguration.TargetSkeletonId { get { return TargetSkeletonId; } set { TargetSkeletonId = value; } }
    List<DqixPlayerPreviewPartBinding> IPlayerPreviewConfiguration.Parts { get { return Parts; } set { Parts = value; } }
}

public class DqixPlayerPreviewRejection
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string PartId = "";
    public string ReasonCode = "none";
    public string Detail = "";

    public DqixPlayerPreviewRejection() { }
}

public class DqixPlayerPreviewScene : IPlayerPreviewScene
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ConfigurationId = "";
    public List<string> AcceptedParts = new List<string>();
    public List<DqixPlayerPreviewRejection> RejectedParts = new List<DqixPlayerPreviewRejection>();
    public List<string> AcceptedAnimations = new List<string>();
    public List<DqixPlayerPreviewRejection> RejectedAnimations = new List<DqixPlayerPreviewRejection>();
    public string RestPoseStatus = "not-rendered";
    public string DiagnosticDetail = "";

    public DqixPlayerPreviewScene() { }

    public DqixPlayerPreviewScene(DqixPlayerPreviewConfiguration configuration)
    {
        if (configuration != null) ConfigurationId = configuration.ConfigurationId ?? "";
    }

    string IPlayerPreviewScene.ConfigurationId { get { return ConfigurationId; } set { ConfigurationId = value; } }
    List<string> IPlayerPreviewScene.AcceptedParts { get { return AcceptedParts; } set { AcceptedParts = value; } }
    List<DqixPlayerPreviewRejection> IPlayerPreviewScene.RejectedParts { get { return RejectedParts; } set { RejectedParts = value; } }

    public void AcceptPart(string partId)
    {
        if (!string.IsNullOrEmpty(partId) && !AcceptedParts.Contains(partId)) AcceptedParts.Add(partId);
    }

    public void RejectPart(string partId, string reasonCode, string detail)
    {
        RejectedParts.Add(new DqixPlayerPreviewRejection { PartId = partId ?? "", ReasonCode = reasonCode ?? "none", Detail = detail ?? "" });
    }

    public void AcceptAnimation(string clipId)
    {
        if (!string.IsNullOrEmpty(clipId) && !AcceptedAnimations.Contains(clipId)) AcceptedAnimations.Add(clipId);
    }

    public void RejectAnimation(string clipId, string reasonCode, string detail)
    {
        RejectedAnimations.Add(new DqixPlayerPreviewRejection { PartId = clipId ?? "", ReasonCode = reasonCode ?? "none", Detail = detail ?? "" });
    }

    public string CaptureFrame()
    {
        return "frame:" + string.Join(",", AcceptedParts);
    }
}

// Interfaces requested by plan (narrow composition API).
public interface IPlayerPreviewConfiguration
{
    string ConfigurationId { get; set; }
    string TargetSkeletonId { get; set; }
    List<DqixPlayerPreviewPartBinding> Parts { get; set; }
}

public interface IPlayerPreviewScene
{
    string ConfigurationId { get; set; }
    List<string> AcceptedParts { get; set; }
    List<DqixPlayerPreviewRejection> RejectedParts { get; set; }
}

public static class DqixPlayerPreviewValidator
{
    public static bool IsSkeletonCompatible(string partSkeletonId, string targetSkeletonId)
    {
        return !string.IsNullOrEmpty(partSkeletonId) && string.Equals(partSkeletonId, targetSkeletonId, StringComparison.Ordinal);
    }

    public static bool IsTransformValid(DqixPlayerPreviewPartBinding binding)
    {
        if (binding == null) return false;
        if (binding.ScaleX == 0 || binding.ScaleY == 0 || binding.ScaleZ == 0) return false;
        return true;
    }

    public static DqixPlayerPreviewScene Compose(DqixPlayerPreviewConfiguration configuration, Func<string, string, bool> skeletonCompatible)
    {
        DqixPlayerPreviewScene scene = new DqixPlayerPreviewScene(configuration);
        if (configuration == null) return scene;
        foreach (var binding in configuration.Parts)
        {
            bool compatible = skeletonCompatible != null
                ? skeletonCompatible(binding.PartId, configuration.TargetSkeletonId)
                : IsSkeletonCompatible(binding.PartId, configuration.TargetSkeletonId);
            if (compatible && IsTransformValid(binding))
            {
                scene.AcceptPart(binding.PartId);
            }
            else
            {
                scene.RejectPart(binding.PartId, "incompatible-part", "Part is not compatible with the target skeleton or has an invalid transform.");
            }
        }
        if (configuration.UseAnimation && !string.IsNullOrEmpty(configuration.AnimationClipId))
        {
            scene.AcceptAnimation(configuration.AnimationClipId);
        }
        scene.RestPoseStatus = scene.AcceptedParts.Count > 0 ? "rest-pose-ready" : "no-accepted-parts";
        return scene;
    }
}

// Aliases
public sealed class PlayerPreviewConfiguration : DqixPlayerPreviewConfiguration
{
    public PlayerPreviewConfiguration() : base() { }
}

public sealed class PlayerPreviewScene : DqixPlayerPreviewScene
{
    public PlayerPreviewScene() : base() { }
    public PlayerPreviewScene(DqixPlayerPreviewConfiguration configuration) : base(configuration) { }
}

public sealed class PlayerPreviewPartBinding : DqixPlayerPreviewPartBinding
{
    public PlayerPreviewPartBinding() : base() { }
}
