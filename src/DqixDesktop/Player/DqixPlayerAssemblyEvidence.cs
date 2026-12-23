using System;
using System.Collections.Generic;

// Worker C: player resource and runtime-assembly research schemas.

public enum DqixPlayerAssemblyStatus
{
    Unknown = 0,
    Proven = 1,
    Inferred = 2,
    Candidate = 3,
    Rejected = 4
}

public class DqixPlayerAssemblyPart
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string PartId = "";
    public string SourceHash = "";
    public string Archive = "";
    public string SkeletonId = "";
    public string Slot = "";
    public DqixPlayerAssemblyStatus Status = DqixPlayerAssemblyStatus.Unknown;
    public string Confidence = "unknown";
    public string Detail = "";

    public DqixPlayerAssemblyPart() { }

    public static DqixPlayerAssemblyPart Create(string partId, string sourceHash, string archive, string skeletonId)
    {
        return new DqixPlayerAssemblyPart { PartId = partId ?? "", SourceHash = sourceHash ?? "", Archive = archive ?? "", SkeletonId = skeletonId ?? "" };
    }
}

public class DqixPlayerAssemblyCompatibility
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string SourceSkeletonId = "";
    public string TargetSkeletonId = "";
    public bool Compatible;
    public string Reason = "";
    public string Confidence = "unknown";

    public DqixPlayerAssemblyCompatibility() { }
}

public class DqixPlayerAssemblyEvidence
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ManifestId = "";
    public string SourceHash = "";
    public List<DqixPlayerAssemblyPart> Parts = new List<DqixPlayerAssemblyPart>();
    public List<DqixPlayerAssemblyCompatibility> Compatibility = new List<DqixPlayerAssemblyCompatibility>();
    public Dictionary<string, string> CandidateSlots = new Dictionary<string, string>();
    public string Provenance = "unknown";
    public string Confidence = "unknown";

    public DqixPlayerAssemblyEvidence() { }

    public DqixPlayerAssemblyPart FindPart(string partId)
    {
        foreach (var part in Parts)
        {
            if (string.Equals(part.PartId, partId, StringComparison.Ordinal)) return part;
        }
        return null;
    }
}

public static class DqixPlayerAssemblyValidator
{
    public static List<string> CompatibleParts(DqixPlayerAssemblyEvidence evidence, string targetSkeletonId)
    {
        List<string> result = new List<string>();
        if (evidence == null) return result;
        foreach (var part in evidence.Parts)
        {
            bool compatible = false;
            foreach (var compat in evidence.Compatibility)
            {
                if (string.Equals(compat.SourceSkeletonId, part.SkeletonId, StringComparison.Ordinal) &&
                    string.Equals(compat.TargetSkeletonId, targetSkeletonId, StringComparison.Ordinal) &&
                    compat.Compatible)
                {
                    compatible = true;
                    break;
                }
            }
            if (compatible || string.Equals(part.SkeletonId, targetSkeletonId, StringComparison.Ordinal))
            {
                result.Add(part.PartId);
            }
        }
        return result;
    }

    public static DqixPlayerPreviewConfiguration BuildPreviewConfiguration(DqixPlayerAssemblyEvidence evidence, string targetSkeletonId, System.Collections.IEnumerable selectedPartIds, string animationClipId)
    {
        DqixPlayerPreviewConfiguration configuration = new DqixPlayerPreviewConfiguration();
        configuration.ConfigurationId = (evidence == null ? "synthetic" : evidence.ManifestId) + "-preview";
        configuration.TargetSkeletonId = targetSkeletonId ?? "";
        configuration.AnimationClipId = animationClipId ?? "";
        configuration.UseAnimation = !string.IsNullOrEmpty(animationClipId);
        configuration.Provenance = evidence == null ? "user-selected" : evidence.Provenance;
        configuration.Confidence = evidence == null ? "unknown" : evidence.Confidence;
        if (evidence == null || selectedPartIds == null) return configuration;
        HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
        if (selectedPartIds != null)
        {
            foreach (object item in selectedPartIds)
            {
                if (item != null) selected.Add(item.ToString());
            }
        }
        foreach (var part in evidence.Parts)
        {
            if (!selected.Contains(part.PartId)) continue;
            DqixPlayerPreviewPartBinding binding = new DqixPlayerPreviewPartBinding();
            binding.PartId = part.PartId;
            binding.SourceHash = part.SourceHash;
            binding.MaterialBinding = part.Slot;
            configuration.Parts.Add(binding);
        }
        return configuration;
    }
}

// Aliases
public sealed class PlayerAssemblyEvidence : DqixPlayerAssemblyEvidence
{
    public PlayerAssemblyEvidence() : base() { }
}

public sealed class PlayerAssemblyPart : DqixPlayerAssemblyPart
{
    public PlayerAssemblyPart() : base() { }
}
