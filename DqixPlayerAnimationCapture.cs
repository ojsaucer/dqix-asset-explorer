using System;
using System.Collections.Generic;
using System.Globalization;

// Worker D: versioned, decoder-neutral contracts for player animation capture.
// These types describe evidence and validation only; they do not decode or render.

public static class DqixPlayerAnimationRejectionReasons
{
    public const string NullContract = "null-contract";
    public const string UnsupportedSchema = "unsupported-schema-version";
    public const string InvalidArchiveHash = "invalid-archive-hash";
    public const string ArchiveHashMismatch = "archive-hash-mismatch";
    public const string InvalidMemberHash = "invalid-member-hash";
    public const string MemberHashMismatch = "member-hash-mismatch";
    public const string MissingClipName = "missing-clip-name";
    public const string InvalidClipIndex = "invalid-clip-index";
    public const string ClipMismatch = "clip-mismatch";
    public const string MissingSkeleton = "missing-skeleton";
    public const string SkeletonIncompatible = "skeleton-incompatible";
    public const string InvalidTimeRange = "invalid-normalized-time-range";
    public const string InvalidFrameCount = "invalid-frame-count";
    public const string InvalidFrameHash = "invalid-deterministic-frame-hash";
    public const string FrameHashCountMismatch = "frame-hash-count-mismatch";
    public const string GifFrameCountMismatch = "gif-frame-count-mismatch";
}

public class DqixPlayerAnimationTimeRange
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;
    public double Start;
    public double End;

    public DqixPlayerAnimationTimeRange() { }
    public DqixPlayerAnimationTimeRange(double start, double end) { Start = start; End = end; }
}

public class DqixPlayerAnimationEvidence
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;
    public string ArchiveSHA256 = "";
    public string MemberPath = "";
    public string MemberSHA256 = "";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string SourceSkeletonId = "";
    public string TargetSkeletonId = "";
    public bool SkeletonCompatible;
    public DqixPlayerAnimationTimeRange NormalizedTimeRange = new DqixPlayerAnimationTimeRange();
    public List<string> DeterministicFrameSHA256 = new List<string>();
    public int GifFrameCount;
}

public class DqixPlayerAnimationCaptureRequest
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;
    public string ArchiveSHA256 = "";
    public string MemberSHA256 = "";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string TargetSkeletonId = "";
    public DqixPlayerAnimationTimeRange NormalizedTimeRange = new DqixPlayerAnimationTimeRange();
    public int FrameCount;
}

public class DqixPlayerAnimationCaptureResult
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;
    public bool Accepted;
    public List<string> RejectionReasons = new List<string>();
    public string ArchiveSHA256 = "";
    public string MemberSHA256 = "";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string TargetSkeletonId = "";
    public DqixPlayerAnimationTimeRange NormalizedTimeRange = new DqixPlayerAnimationTimeRange();
    public List<string> DeterministicFrameSHA256 = new List<string>();
    public int GifFrameCount;
}

public static class DqixPlayerAnimationCaptureValidator
{
    public static bool IsSHA256(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length != 64) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        }
        return true;
    }

    public static bool IsNormalizedRange(DqixPlayerAnimationTimeRange range)
    {
        return range != null && !Double.IsNaN(range.Start) && !Double.IsInfinity(range.Start) &&
            !Double.IsNaN(range.End) && !Double.IsInfinity(range.End) &&
            range.Start >= 0.0 && range.Start <= 1.0 && range.End >= 0.0 && range.End <= 1.0 &&
            range.Start <= range.End;
    }

    public static List<string> ValidateEvidence(DqixPlayerAnimationEvidence evidence)
    {
        List<string> reasons = new List<string>();
        if (evidence == null) { reasons.Add(DqixPlayerAnimationRejectionReasons.NullContract); return reasons; }
        if (evidence.schemaVersion != DqixPlayerAnimationEvidence.SchemaVersion) reasons.Add(DqixPlayerAnimationRejectionReasons.UnsupportedSchema);
        if (!IsSHA256(evidence.ArchiveSHA256)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidArchiveHash);
        if (!IsSHA256(evidence.MemberSHA256)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidMemberHash);
        if (String.IsNullOrEmpty(evidence.ClipName)) reasons.Add(DqixPlayerAnimationRejectionReasons.MissingClipName);
        if (evidence.ClipIndex < 0) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidClipIndex);
        if (String.IsNullOrEmpty(evidence.SourceSkeletonId) || String.IsNullOrEmpty(evidence.TargetSkeletonId)) reasons.Add(DqixPlayerAnimationRejectionReasons.MissingSkeleton);
        if (!evidence.SkeletonCompatible) reasons.Add(DqixPlayerAnimationRejectionReasons.SkeletonIncompatible);
        if (!IsNormalizedRange(evidence.NormalizedTimeRange)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidTimeRange);
        ValidateFrames(evidence.DeterministicFrameSHA256, evidence.GifFrameCount, reasons);
        return reasons;
    }

    public static List<string> ValidateRequest(DqixPlayerAnimationCaptureRequest request)
    {
        List<string> reasons = new List<string>();
        if (request == null) { reasons.Add(DqixPlayerAnimationRejectionReasons.NullContract); return reasons; }
        if (request.schemaVersion != DqixPlayerAnimationCaptureRequest.SchemaVersion) reasons.Add(DqixPlayerAnimationRejectionReasons.UnsupportedSchema);
        if (!IsSHA256(request.ArchiveSHA256)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidArchiveHash);
        if (!IsSHA256(request.MemberSHA256)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidMemberHash);
        if (String.IsNullOrEmpty(request.ClipName)) reasons.Add(DqixPlayerAnimationRejectionReasons.MissingClipName);
        if (request.ClipIndex < 0) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidClipIndex);
        if (String.IsNullOrEmpty(request.TargetSkeletonId)) reasons.Add(DqixPlayerAnimationRejectionReasons.MissingSkeleton);
        if (!IsNormalizedRange(request.NormalizedTimeRange)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidTimeRange);
        if (request.FrameCount <= 0) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidFrameCount);
        return reasons;
    }

    public static List<string> ValidateResult(DqixPlayerAnimationCaptureRequest request, DqixPlayerAnimationCaptureResult result)
    {
        List<string> reasons = ValidateRequest(request);
        if (result == null) { reasons.Add(DqixPlayerAnimationRejectionReasons.NullContract); return reasons; }
        if (result.schemaVersion != DqixPlayerAnimationCaptureResult.SchemaVersion) reasons.Add(DqixPlayerAnimationRejectionReasons.UnsupportedSchema);
        if (request == null) return reasons;
        if (!String.Equals(request.ArchiveSHA256, result.ArchiveSHA256, StringComparison.OrdinalIgnoreCase)) reasons.Add(DqixPlayerAnimationRejectionReasons.ArchiveHashMismatch);
        if (!String.Equals(request.MemberSHA256, result.MemberSHA256, StringComparison.OrdinalIgnoreCase)) reasons.Add(DqixPlayerAnimationRejectionReasons.MemberHashMismatch);
        if (!String.Equals(request.ClipName, result.ClipName, StringComparison.Ordinal)) reasons.Add(DqixPlayerAnimationRejectionReasons.ClipMismatch);
        if (request.ClipIndex != result.ClipIndex) reasons.Add(DqixPlayerAnimationRejectionReasons.ClipMismatch);
        if (!String.Equals(request.TargetSkeletonId, result.TargetSkeletonId, StringComparison.Ordinal)) reasons.Add(DqixPlayerAnimationRejectionReasons.SkeletonIncompatible);
        if (!SameRange(request.NormalizedTimeRange, result.NormalizedTimeRange)) reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidTimeRange);
        if (request.FrameCount != result.GifFrameCount) reasons.Add(DqixPlayerAnimationRejectionReasons.GifFrameCountMismatch);
        ValidateFrames(result.DeterministicFrameSHA256, request.FrameCount, reasons);
        return reasons;
    }

    public static bool Accepts(List<string> reasons) { return reasons != null && reasons.Count == 0; }

    static bool SameRange(DqixPlayerAnimationTimeRange a, DqixPlayerAnimationTimeRange b)
    {
        return IsNormalizedRange(a) && IsNormalizedRange(b) && a.Start == b.Start && a.End == b.End;
    }

    static void ValidateFrames(List<string> hashes, int expectedCount, List<string> reasons)
    {
        if (hashes == null) { reasons.Add(DqixPlayerAnimationRejectionReasons.FrameHashCountMismatch); return; }
        if (expectedCount < 0 || hashes.Count != expectedCount) reasons.Add(DqixPlayerAnimationRejectionReasons.FrameHashCountMismatch);
        for (int i = 0; i < hashes.Count; i++) if (!IsSHA256(hashes[i])) { reasons.Add(DqixPlayerAnimationRejectionReasons.InvalidFrameHash); break; }
    }
}
