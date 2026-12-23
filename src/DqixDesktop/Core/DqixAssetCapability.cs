using System;
using System.Collections.Generic;

// Worker A: capability and failure taxonomy (ASSET-COVERAGE-PARALLEL-EXECUTION-PLAN).
// Additive, versioned-ish capability record. No decoder logic; only vocabulary.
// C# 5 / .NET Framework Add-Type compatible.

public enum DqixAssetPreviewStatus
{
    Unknown = 0,
    Viewable = 1,
    MetadataOnly = 2,
    Unsupported = 3,
    Corrupted = 4,
    AssemblyRequired = 5
}

public static class DqixAssetCapabilityReasonCodes
{
    public const string None = "none";
    public const string MissingGeometry = "missing-geometry";
    public const string InvalidGeometry = "invalid-geometry";
    public const string MissingTexture = "missing-texture";
    public const string UnsupportedMaterial = "unsupported-material";
    public const string MissingAnimationBinding = "missing-animation-binding";
    public const string ConverterFailure = "converter-failure";
    public const string RuntimeAssemblyRequired = "runtime-assembly-required";
    public const string MissingRelatedResource = "missing-related-resource";
    public const string CorruptInput = "corrupt-input";
    public const string UnsupportedSignature = "unsupported-signature";
    public const string MetadataOnly = "metadata-only";
}

public class DqixAssetCapability
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string AssetId = "";
    public string SourceHash = "";
    public string AssetFamily = "";
    public string NativeSignature = "";

    public bool GeometryAvailable;
    public bool MaterialAvailable;
    public bool TextureAvailable;
    public bool AnimationAvailable;

    public DqixAssetPreviewStatus PreviewStatus = DqixAssetPreviewStatus.Unknown;
    public string PreviewStatusText = "";
    public string ReasonCode = DqixAssetCapabilityReasonCodes.None;
    public string Detail = "";
    public string Provenance = "unknown";
    public string Confidence = "unknown";

    public DqixAssetCapability() { }

    public DqixAssetCapability(string assetId, string sourceHash, string assetFamily, string nativeSignature)
    {
        AssetId = assetId ?? "";
        SourceHash = sourceHash ?? "";
        AssetFamily = assetFamily ?? "";
        NativeSignature = nativeSignature ?? "";
    }

    public DqixAssetCapability(string assetId, string sourceHash, string assetFamily, string nativeSignature,
        bool geometryAvailable, bool materialAvailable, bool textureAvailable, bool animationAvailable,
        DqixAssetPreviewStatus previewStatus, string reasonCode, string detail, string provenance, string confidence)
        : this(assetId, sourceHash, assetFamily, nativeSignature)
    {
        GeometryAvailable = geometryAvailable;
        MaterialAvailable = materialAvailable;
        TextureAvailable = textureAvailable;
        AnimationAvailable = animationAvailable;
        PreviewStatus = previewStatus;
        ReasonCode = string.IsNullOrEmpty(reasonCode) ? DqixAssetCapabilityReasonCodes.None : reasonCode;
        Detail = detail ?? "";
        Provenance = string.IsNullOrEmpty(provenance) ? "unknown" : provenance;
        Confidence = string.IsNullOrEmpty(confidence) ? "unknown" : confidence;
        PreviewStatusText = ReasonCode;
    }

    public bool IsViewable { get { return PreviewStatus == DqixAssetPreviewStatus.Viewable; } }

    public static DqixAssetCapability Create(string assetId, string sourceHash, string assetFamily, string nativeSignature)
    {
        return new DqixAssetCapability(assetId, sourceHash, assetFamily, nativeSignature);
    }

    public static string NormalizeReason(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return DqixAssetCapabilityReasonCodes.None;
        string value = raw.Trim().ToLowerInvariant();
        if (value.Contains("missing geometry") || value.Contains("no geometry")) return DqixAssetCapabilityReasonCodes.MissingGeometry;
        if (value.Contains("invalid geometry") || value.Contains("bad geometry")) return DqixAssetCapabilityReasonCodes.InvalidGeometry;
        if (value.Contains("missing texture") || value.Contains("no texture")) return DqixAssetCapabilityReasonCodes.MissingTexture;
        if (value.Contains("unsupported material")) return DqixAssetCapabilityReasonCodes.UnsupportedMaterial;
        if (value.Contains("animation") && value.Contains("binding")) return DqixAssetCapabilityReasonCodes.MissingAnimationBinding;
        if (value.Contains("converter")) return DqixAssetCapabilityReasonCodes.ConverterFailure;
        if (value.Contains("assembly") || value.Contains("runtime")) return DqixAssetCapabilityReasonCodes.RuntimeAssemblyRequired;
        if (value.Contains("corrupt")) return DqixAssetCapabilityReasonCodes.CorruptInput;
        return value;
    }

    public static DqixAssetCapability FromFailure(string assetId, string sourceHash, string assetFamily, string nativeSignature,
        string reasonCode, string detail, string provenance, string confidence)
    {
        DqixAssetCapability capability = new DqixAssetCapability(assetId, sourceHash, assetFamily, nativeSignature);
        capability.PreviewStatus = DqixAssetPreviewStatus.Unsupported;
        capability.ReasonCode = string.IsNullOrEmpty(reasonCode) ? DqixAssetCapabilityReasonCodes.UnsupportedSignature : reasonCode;
        capability.Detail = detail ?? "";
        capability.Provenance = string.IsNullOrEmpty(provenance) ? "inferred" : provenance;
        capability.Confidence = string.IsNullOrEmpty(confidence) ? "unknown" : confidence;
        capability.PreviewStatusText = capability.ReasonCode;
        return capability;
    }

    public static string MapStatus(string status)
    {
        return NormalizeReason(status);
    }

    public static string MapException(Exception ex)
    {
        if (ex == null) return DqixAssetCapabilityReasonCodes.None;
        return NormalizeReason(ex.Message);
    }

    public static string GetReasonCode(DqixAssetCapability capability)
    {
        if (capability == null) return DqixAssetCapabilityReasonCodes.None;
        return capability.ReasonCode;
    }

    public static List<string> AllReasonCodes()
    {
        return new List<string>
        {
            DqixAssetCapabilityReasonCodes.None,
            DqixAssetCapabilityReasonCodes.MissingGeometry,
            DqixAssetCapabilityReasonCodes.InvalidGeometry,
            DqixAssetCapabilityReasonCodes.MissingTexture,
            DqixAssetCapabilityReasonCodes.UnsupportedMaterial,
            DqixAssetCapabilityReasonCodes.MissingAnimationBinding,
            DqixAssetCapabilityReasonCodes.ConverterFailure,
            DqixAssetCapabilityReasonCodes.RuntimeAssemblyRequired,
            DqixAssetCapabilityReasonCodes.MissingRelatedResource,
            DqixAssetCapabilityReasonCodes.CorruptInput,
            DqixAssetCapabilityReasonCodes.UnsupportedSignature,
            DqixAssetCapabilityReasonCodes.MetadataOnly
        };
    }
}

// Alias names for compatibility with plan wording.
public sealed class AssetCapability : DqixAssetCapability
{
    public AssetCapability() : base() { }
    public AssetCapability(string assetId, string sourceHash, string assetFamily, string nativeSignature)
        : base(assetId, sourceHash, assetFamily, nativeSignature) { }
}

// AssetCapabilityReasonCodes is an alias for DqixAssetCapabilityReasonCodes at the
// Dqix-prefixed name; static members are accessed through DqixAssetCapabilityReasonCodes.
