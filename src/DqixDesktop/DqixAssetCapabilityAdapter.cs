using System;
using System.Collections.Generic;

// Adapter helpers for mapping common asset status strings and exceptions to
// DqixAssetCapability reason codes. Additive only; no decoder/game semantics.
// .NET Framework / C# 5 Add-Type compatible.
public static class DqixAssetCapabilityAdapter
{
    public static string MapStatus(string family, string status)
    {
        if (string.IsNullOrEmpty(status))
            return DqixAssetCapabilityReasonCodes.None;

        string normalized = status.Trim().ToLowerInvariant().Replace('_', ' ').Replace('-', ' ');
        string reason = DqixAssetCapability.NormalizeReason(normalized);

        if (IsSupportedReason(reason))
            return reason;

        // Common status vocabulary not covered by NormalizeReason.
        if (normalized.Contains("viewable") || normalized.Contains("ready") ||
            normalized.Contains("available") || normalized.Contains("supported") ||
            normalized == "ok" || normalized == "success" || normalized == "none")
            return DqixAssetCapabilityReasonCodes.None;
        if (normalized.Contains("metadata"))
            return DqixAssetCapabilityReasonCodes.MetadataOnly;
        if (normalized.Contains("corrupt"))
            return DqixAssetCapabilityReasonCodes.CorruptInput;
        if (normalized.Contains("assembly") || normalized.Contains("runtime"))
            return DqixAssetCapabilityReasonCodes.RuntimeAssemblyRequired;
        if (normalized.Contains("converter"))
            return DqixAssetCapabilityReasonCodes.ConverterFailure;
        if (normalized.Contains("animation") && normalized.Contains("binding"))
            return DqixAssetCapabilityReasonCodes.MissingAnimationBinding;
        if (normalized.Contains("texture") && (normalized.Contains("missing") || normalized.Contains("no ")))
            return DqixAssetCapabilityReasonCodes.MissingTexture;
        if (normalized.Contains("geometry"))
        {
            if (normalized.Contains("invalid") || normalized.Contains("bad"))
                return DqixAssetCapabilityReasonCodes.InvalidGeometry;
            if (normalized.Contains("missing") || normalized.Contains("no "))
                return DqixAssetCapabilityReasonCodes.MissingGeometry;
        }
        if (normalized.Contains("material") && normalized.Contains("unsupported"))
            return DqixAssetCapabilityReasonCodes.UnsupportedMaterial;
        if (normalized.Contains("unsupported"))
            return DqixAssetCapabilityReasonCodes.UnsupportedSignature;
        if (normalized.Contains("missing") && normalized.Contains("resource"))
            return DqixAssetCapabilityReasonCodes.MissingRelatedResource;

        // Fall back to the original NormalizeReason result (may be an
        // unsupported/free-form value).
        return DqixAssetCapability.NormalizeReason(status);
    }

    public static string MapException(Exception exception)
    {
        if (exception == null)
            return DqixAssetCapabilityReasonCodes.None;
        return DqixAssetCapability.MapException(exception);
    }

    public static bool IsSupportedReason(string reason)
    {
        if (string.IsNullOrEmpty(reason))
            return false;
        string candidate = DqixAssetCapability.NormalizeReason(reason);
        foreach (string code in DqixAssetCapability.AllReasonCodes())
        {
            if (string.Equals(code, reason, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(code, candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    // FromStatus overloads
    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status, string detail)
    {
        return FromStatus(assetId, sourceHash, family, signature, status, detail, "adapter", "inferred");
    }

    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status, string detail, string provenance, string confidence)
    {
        string reason = MapStatus(family, status);
        DqixAssetCapability capability = DqixAssetCapability.FromFailure(assetId, sourceHash, family, signature, reason, detail, provenance, confidence);
        if (reason == DqixAssetCapabilityReasonCodes.None)
        {
            capability.PreviewStatus = DqixAssetPreviewStatus.Viewable;
            capability.PreviewStatusText = "viewable";
        }
        else if (reason == DqixAssetCapabilityReasonCodes.MetadataOnly)
        {
            capability.PreviewStatus = DqixAssetPreviewStatus.MetadataOnly;
            capability.PreviewStatusText = "metadata-only";
        }
        else if (reason == DqixAssetCapabilityReasonCodes.RuntimeAssemblyRequired)
        {
            capability.PreviewStatus = DqixAssetPreviewStatus.AssemblyRequired;
            capability.PreviewStatusText = "assembly-required";
        }
        return capability;
    }

    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status)
    {
        return FromStatus(assetId, sourceHash, family, signature, status, "", "adapter", "inferred");
    }

    // FromException overloads
    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception, string detail)
    {
        return FromException(assetId, sourceHash, family, signature, exception, detail, "adapter", "inferred");
    }

    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception, string detail, string provenance, string confidence)
    {
        string reason = MapException(exception);
        string finalDetail = detail;
        if (string.IsNullOrEmpty(finalDetail) && exception != null)
            finalDetail = exception.Message;
        return DqixAssetCapability.FromFailure(assetId, sourceHash, family, signature, reason, finalDetail, provenance, confidence);
    }

    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception)
    {
        return FromException(assetId, sourceHash, family, signature, exception, null, "adapter", "inferred");
    }

    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, string detail, Exception exception)
    {
        return FromException(assetId, sourceHash, family, signature, exception, detail, "adapter", "inferred");
    }

    public static DqixAssetCapability FromException(Exception exception, string assetId, string sourceHash, string family, string signature, string detail)
    {
        return FromException(assetId, sourceHash, family, signature, exception, detail, "adapter", "inferred");
    }

    public static DqixAssetCapability FromException(Exception exception)
    {
        return FromException("", "", "", "", exception, null, "adapter", "inferred");
    }

    public static DqixAssetCapability FromException(Exception exception, string detail)
    {
        return FromException("", "", "", "", exception, detail, "adapter", "inferred");
    }
}

// Compatibility alias.
public static class AssetCapabilityAdapter
{
    public static string MapStatus(string family, string status) { return DqixAssetCapabilityAdapter.MapStatus(family, status); }
    public static string MapException(Exception exception) { return DqixAssetCapabilityAdapter.MapException(exception); }
    public static bool IsSupportedReason(string reason) { return DqixAssetCapabilityAdapter.IsSupportedReason(reason); }

    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status, string detail)
    { return DqixAssetCapabilityAdapter.FromStatus(assetId, sourceHash, family, signature, status, detail); }
    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status, string detail, string provenance, string confidence)
    { return DqixAssetCapabilityAdapter.FromStatus(assetId, sourceHash, family, signature, status, detail, provenance, confidence); }
    public static DqixAssetCapability FromStatus(string assetId, string sourceHash, string family, string signature, string status)
    { return DqixAssetCapabilityAdapter.FromStatus(assetId, sourceHash, family, signature, status); }

    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception, string detail)
    { return DqixAssetCapabilityAdapter.FromException(assetId, sourceHash, family, signature, exception, detail); }
    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception, string detail, string provenance, string confidence)
    { return DqixAssetCapabilityAdapter.FromException(assetId, sourceHash, family, signature, exception, detail, provenance, confidence); }
    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, Exception exception)
    { return DqixAssetCapabilityAdapter.FromException(assetId, sourceHash, family, signature, exception); }
    public static DqixAssetCapability FromException(string assetId, string sourceHash, string family, string signature, string detail, Exception exception)
    { return DqixAssetCapabilityAdapter.FromException(assetId, sourceHash, family, signature, detail, exception); }
    public static DqixAssetCapability FromException(Exception exception, string assetId, string sourceHash, string family, string signature, string detail)
    { return DqixAssetCapabilityAdapter.FromException(exception, assetId, sourceHash, family, signature, detail); }
    public static DqixAssetCapability FromException(Exception exception) { return DqixAssetCapabilityAdapter.FromException(exception); }
    public static DqixAssetCapability FromException(Exception exception, string detail) { return DqixAssetCapabilityAdapter.FromException(exception, detail); }
}
