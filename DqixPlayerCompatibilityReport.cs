using System;
using System.Collections.Generic;

// Worker C: versioned, evidence-only player compatibility report.
// C# 5 / .NET Framework Add-Type compatible.  This file deliberately does not
// load, decode, or render player resources.

public enum DqixPlayerCompatibilityStatus
{
    Unknown = 0,
    Accepted = 1,
    Rejected = 2
}

public class DqixPlayerTransform
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string BoneId = "";
    public double TranslationX;
    public double TranslationY;
    public double TranslationZ;
    public double RotationX;
    public double RotationY;
    public double RotationZ;
    public double RotationW = 1.0;
    public double ScaleX = 1.0;
    public double ScaleY = 1.0;
    public double ScaleZ = 1.0;

    public DqixPlayerTransform() { }
}

public class DqixPlayerRequiredResource
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ResourceId = "";
    public string ResourceHash = "";
    public bool Present;
    public string Provenance = "unknown";

    public DqixPlayerRequiredResource() { }
}

public class DqixPlayerSkeletonCompatibility
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string SourceSkeletonId = "";
    public string TargetSkeletonId = "";
    public bool Known;
    public bool Compatible;
    public string Provenance = "unknown";
    public string Detail = "";

    public DqixPlayerSkeletonCompatibility() { }
}

public class DqixPlayerCompatibilityPart
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string PartId = "";
    public string SourceHash = "";
    public string GeometryHash = "";
    public string MaterialHash = "";
    public string SkeletonId = "";
    public List<string> RequiredBones = new List<string>();
    public List<string> RequiredResourceIds = new List<string>();
    public List<DqixPlayerTransform> Transforms = new List<DqixPlayerTransform>();
    public DqixPlayerCompatibilityStatus Status = DqixPlayerCompatibilityStatus.Unknown;
    public string RejectionReason = "";
    public string Provenance = "unknown";

    public DqixPlayerCompatibilityPart() { }
}

public class DqixPlayerCompatibilityReport
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ReportId = "";
    public string ReportHash = "";
    public string TargetSkeletonId = "";
    public List<DqixPlayerCompatibilityPart> Parts = new List<DqixPlayerCompatibilityPart>();
    public List<DqixPlayerSkeletonCompatibility> SkeletonCompatibility = new List<DqixPlayerSkeletonCompatibility>();
    public List<DqixPlayerRequiredResource> RequiredResources = new List<DqixPlayerRequiredResource>();
    public string Provenance = "unknown";
    public string GeneratedBy = "";

    public DqixPlayerCompatibilityReport() { }

    public DqixPlayerCompatibilityPart FindPart(string partId)
    {
        foreach (DqixPlayerCompatibilityPart part in Parts)
        {
            if (part != null && string.Equals(part.PartId, partId, StringComparison.Ordinal)) return part;
        }
        return null;
    }

    public DqixPlayerRequiredResource FindResource(string resourceId)
    {
        foreach (DqixPlayerRequiredResource resource in RequiredResources)
        {
            if (resource != null && string.Equals(resource.ResourceId, resourceId, StringComparison.Ordinal)) return resource;
        }
        return null;
    }
}

public class DqixPlayerCompatibilityValidation
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;
    public bool IsValid;
    public List<string> Errors = new List<string>();
    public List<string> AcceptedPartIds = new List<string>();
    public List<string> RejectedPartIds = new List<string>();

    public DqixPlayerCompatibilityValidation() { }
}

public static class DqixPlayerCompatibilityReportValidator
{
    public static DqixPlayerCompatibilityValidation Validate(DqixPlayerCompatibilityReport report)
    {
        DqixPlayerCompatibilityValidation result = new DqixPlayerCompatibilityValidation();
        if (report == null)
        {
            result.Errors.Add("report-missing");
            return result;
        }

        RequireHash(result, "report", report.ReportHash);
        if (string.IsNullOrEmpty(report.TargetSkeletonId)) result.Errors.Add("target-skeleton-missing");

        foreach (DqixPlayerRequiredResource resource in report.RequiredResources)
        {
            if (resource == null || string.IsNullOrEmpty(resource.ResourceId))
            {
                result.Errors.Add("required-resource-missing");
                continue;
            }
            if (!resource.Present || IsBlank(resource.ResourceHash))
                result.Errors.Add("required-resource-unavailable:" + resource.ResourceId);
        }

        foreach (DqixPlayerCompatibilityPart part in report.Parts)
        {
            if (part == null)
            {
                result.Errors.Add("part-missing");
                continue;
            }
            bool accepted = true;
            RequireHash(result, "part:" + part.PartId + ":source", part.SourceHash);
            RequireHash(result, "part:" + part.PartId + ":geometry", part.GeometryHash);
            RequireHash(result, "part:" + part.PartId + ":material", part.MaterialHash);
            if (string.IsNullOrEmpty(part.PartId) || string.IsNullOrEmpty(part.SkeletonId))
            {
                result.Errors.Add("part-identity-missing");
                accepted = false;
            }

            DqixPlayerSkeletonCompatibility compatibility = FindCompatibility(report, part.SkeletonId, report.TargetSkeletonId);
            if (compatibility == null || !compatibility.Known || !compatibility.Compatible)
            {
                result.Errors.Add("unknown-or-incompatible-skeleton:" + part.SkeletonId);
                accepted = false;
            }

            foreach (string bone in part.RequiredBones)
            {
                bool found = false;
                foreach (DqixPlayerTransform transform in part.Transforms)
                {
                    if (transform != null && string.Equals(transform.BoneId, bone, StringComparison.Ordinal)) { found = true; break; }
                }
                if (!found)
                {
                    result.Errors.Add("required-bone-missing:" + bone);
                    accepted = false;
                }
            }
            foreach (DqixPlayerTransform transform in part.Transforms)
            {
                if (transform == null || transform.ScaleX == 0 || transform.ScaleY == 0 || transform.ScaleZ == 0)
                {
                    result.Errors.Add("zero-scale:" + part.PartId);
                    accepted = false;
                }
            }
            foreach (string resourceId in part.RequiredResourceIds)
            {
                DqixPlayerRequiredResource resource = report.FindResource(resourceId);
                if (resource == null || !resource.Present || IsBlank(resource.ResourceHash))
                {
                    result.Errors.Add("required-resource-unavailable:" + resourceId);
                    accepted = false;
                }
            }
            if (part.Status == DqixPlayerCompatibilityStatus.Rejected) accepted = false;
            if (accepted) result.AcceptedPartIds.Add(part.PartId);
            else result.RejectedPartIds.Add(part.PartId);
        }
        result.IsValid = result.Errors.Count == 0;
        return result;
    }

    public static bool IsValid(DqixPlayerCompatibilityReport report)
    {
        return Validate(report).IsValid;
    }

    public static DqixPlayerCompatibilityValidation ValidateReport(DqixPlayerCompatibilityReport report)
    {
        return Validate(report);
    }

    private static void RequireHash(DqixPlayerCompatibilityValidation result, string label, string hash)
    {
        if (IsBlank(hash)) result.Errors.Add("hash-missing:" + label);
    }

    private static bool IsBlank(string value)
    {
        return string.IsNullOrEmpty(value) || string.IsNullOrEmpty(value.Trim());
    }

    private static DqixPlayerSkeletonCompatibility FindCompatibility(DqixPlayerCompatibilityReport report, string source, string target)
    {
        foreach (DqixPlayerSkeletonCompatibility item in report.SkeletonCompatibility)
        {
            if (item != null && string.Equals(item.SourceSkeletonId, source, StringComparison.Ordinal) &&
                string.Equals(item.TargetSkeletonId, target, StringComparison.Ordinal)) return item;
        }
        return null;
    }
}

// Short aliases for callers using the plan's non-prefixed vocabulary.
public sealed class PlayerCompatibilityReport : DqixPlayerCompatibilityReport { }
public sealed class PlayerCompatibilityPart : DqixPlayerCompatibilityPart { }

public static class DqixPlayerCompatibilityValidator
{
    public static DqixPlayerCompatibilityValidation Validate(DqixPlayerCompatibilityReport report)
    {
        return DqixPlayerCompatibilityReportValidator.Validate(report);
    }

    public static bool IsValid(DqixPlayerCompatibilityReport report)
    {
        return DqixPlayerCompatibilityReportValidator.IsValid(report);
    }
}
