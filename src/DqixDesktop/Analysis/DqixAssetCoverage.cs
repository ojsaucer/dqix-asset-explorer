using System;
using System.Collections.Generic;

// Worker F: acceptance and coverage accounting schemas.

public class DqixAssetCoverageCounts
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public int Viewable;
    public int MetadataOnly;
    public int Unsupported;
    public int Corrupted;
    public int AssemblyRequired;
    public int Total;

    public DqixAssetCoverageCounts() { }

    public int Accounted { get { return Viewable + MetadataOnly + Unsupported + Corrupted + AssemblyRequired; } }
}

public class DqixAssetCoverageRow
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string AssetFamily = "";
    public string NativeSignature = "";
    public string PreviewStatus = "";
    public string ReasonCode = "";
    public int Count;

    public DqixAssetCoverageRow() { }
}

public class DqixAssetCoverageReport
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string ReportId = "";
    public List<DqixAssetCoverageRow> Rows = new List<DqixAssetCoverageRow>();
    public DqixAssetCoverageCounts Counts = new DqixAssetCoverageCounts();
    public string GeneratedAt = "";
    public string Provenance = "measured";

    public DqixAssetCoverageReport() { }

    public void AddRow(string assetFamily, string nativeSignature, string previewStatus, string reasonCode, int count)
    {
        Rows.Add(new DqixAssetCoverageRow
        {
            AssetFamily = assetFamily ?? "",
            NativeSignature = nativeSignature ?? "",
            PreviewStatus = previewStatus ?? "",
            ReasonCode = reasonCode ?? "",
            Count = count
        });
    }
}

public static class DqixAssetCoverageAccumulator
{
    public static DqixAssetCoverageReport Build(IEnumerable<DqixAssetCapability> capabilities, string reportId)
    {
        DqixAssetCoverageReport report = new DqixAssetCoverageReport();
        report.ReportId = reportId ?? "";
        report.GeneratedAt = DateTime.UtcNow.ToString("o");
        if (capabilities == null) return report;

        Dictionary<string, DqixAssetCoverageRow> rows = new Dictionary<string, DqixAssetCoverageRow>(StringComparer.Ordinal);
        foreach (DqixAssetCapability capability in capabilities)
        {
            if (capability == null) continue;
            string status = capability.PreviewStatus.ToString();
            string reason = capability.ReasonCode ?? "none";
            string key = (capability.AssetFamily ?? "") + "\n" + (capability.NativeSignature ?? "") + "\n" + status + "\n" + reason;
            DqixAssetCoverageRow row;
            if (!rows.TryGetValue(key, out row))
            {
                row = new DqixAssetCoverageRow
                {
                    AssetFamily = capability.AssetFamily ?? "",
                    NativeSignature = capability.NativeSignature ?? "",
                    PreviewStatus = status,
                    ReasonCode = reason
                };
                rows.Add(key, row);
                report.Rows.Add(row);
            }
            row.Count++;
            report.Counts.Total++;
            switch (capability.PreviewStatus)
            {
                case DqixAssetPreviewStatus.Viewable: report.Counts.Viewable++; break;
                case DqixAssetPreviewStatus.MetadataOnly: report.Counts.MetadataOnly++; break;
                case DqixAssetPreviewStatus.Corrupted: report.Counts.Corrupted++; break;
                case DqixAssetPreviewStatus.AssemblyRequired: report.Counts.AssemblyRequired++; break;
                default: report.Counts.Unsupported++; break;
            }
        }
        return report;
    }
}

// Aliases
public sealed class AssetCoverageReport : DqixAssetCoverageReport
{
    public AssetCoverageReport() : base() { }
}

public sealed class AssetCoverageCounts : DqixAssetCoverageCounts
{
    public AssetCoverageCounts() : base() { }
}
