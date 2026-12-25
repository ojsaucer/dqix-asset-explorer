using System;
using System.Collections.Generic;

// UI-neutral diagnostic preview state. Rendering/decoding remains outside this
// type; unknown rows cannot silently become selected assembly parts.
public sealed class DqixPlayerPreviewCamera
{
    public double Yaw = 0.5;
    public double Pitch = 0.15;
    public double Distance = 1.0;
    public double PanX, PanY;

    // Same pitch limit and defaults as DqixModelCamera and the map view.
    public const double PitchLimit = 1.4;
    public void Orbit(double yawDelta, double pitchDelta)
    {
        Yaw += yawDelta;
        Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + pitchDelta));
    }

    // Legacy additive zoom kept for the session capture contract.
    public void Zoom(double delta)
    {
        Distance = Math.Max(0.1, Math.Min(100.0, Distance + delta));
    }

    // Interactive zoom uses the same multiplicative factor and radius bounds as model and map.
    public void ZoomBy(double factor)
    {
        if (!(factor > 0)) return;
        Distance = Math.Max(0.02, Math.Min(20.0, Distance * factor));
    }

    public void Pan(double dxPixels, double dyPixels)
    {
        PanX -= dxPixels * 0.0015 * Distance;
        PanY += dyPixels * 0.0015 * Distance;
    }

    public void Reset()
    {
        Yaw = 0.5; Pitch = 0.15; Distance = 1.0; PanX = 0; PanY = 0;
    }
}

public sealed class DqixPlayerPreviewCaptureRequest
{
    public const int SchemaVersion = 1;
    public string Format = "png";
    public int Width = 256;
    public int Height = 192;
    public int FrameCount = 1;
    public string AnimationName = "";
    public double NormalizedStart;
    public double NormalizedEnd;
}

public sealed class DqixPlayerPreviewSession
{
    private readonly Dictionary<string, DqixEquipmentInventoryRow> selected = new Dictionary<string, DqixEquipmentInventoryRow>(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> rejectionReasons = new List<string>();

    public const int SchemaVersion = 1;
    public DqixPlayerPreviewCamera Camera = new DqixPlayerPreviewCamera();
    public string AnimationName = "";
    public bool AnimationEvidenceAvailable;
    public IList<string> RejectionReasons { get { return rejectionReasons.AsReadOnly(); } }
    public IDictionary<string, DqixEquipmentInventoryRow> Selected { get { return selected; } }

    public bool Select(DqixEquipmentInventoryRow row)
    {
        if (row == null || string.IsNullOrEmpty(row.RowId)) return false;
        if (!string.Equals(row.Compatibility, "yes", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(row.ThreeDStatus, "3d-compatible", StringComparison.OrdinalIgnoreCase))
        {
            rejectionReasons.Add(row.RowId + ": row is not proven 3D-compatible");
            return false;
        }
        string slot = string.IsNullOrEmpty(row.Slot) ? "unknown" : row.Slot;
        selected[slot] = row;
        return true;
    }

    public void ClearSelection(string slot)
    {
        if (slot != null) selected.Remove(slot);
    }

    public bool SetAnimation(string name, bool evidenceAvailable)
    {
        if (!evidenceAvailable || string.IsNullOrEmpty(name))
        {
            AnimationName = "";
            AnimationEvidenceAvailable = false;
            return false;
        }
        AnimationName = name;
        AnimationEvidenceAvailable = true;
        return true;
    }

    public DqixPlayerPreviewConfiguration CreateConfiguration(string targetSkeletonId)
    {
        DqixPlayerPreviewConfiguration configuration = new DqixPlayerPreviewConfiguration();
        configuration.ConfigurationId = "player-preview-session";
        configuration.TargetSkeletonId = targetSkeletonId ?? "";
        configuration.AnimationClipId = AnimationName;
        configuration.UseAnimation = AnimationEvidenceAvailable;
        configuration.Provenance = "user-selected";
        configuration.Confidence = "candidate";
        foreach (var pair in selected)
        {
            DqixEquipmentInventoryRow row = pair.Value;
            configuration.Parts.Add(new DqixPlayerPreviewPartBinding
            {
                PartId = row.RowId,
                SourceHash = row.SourceHash,
                MaterialBinding = row.Slot
            });
        }
        return configuration;
    }

    public DqixPlayerPreviewScene ComposeDiagnosticScene(string targetSkeletonId, Func<string, string, bool> compatibility)
    {
        DqixPlayerPreviewConfiguration configuration = CreateConfiguration(targetSkeletonId);
        return DqixPlayerPreviewValidator.Compose(configuration, compatibility);
    }

    public DqixPlayerPreviewCaptureRequest CreateCapture(string format, int width, int height, int frameCount)
    {
        string normalized = (format ?? "png").ToLowerInvariant();
        if (normalized != "png" && normalized != "gif") throw new ArgumentException("Only PNG and GIF capture are supported.", "format");
        if (width < 1 || height < 1 || width > 4096 || height > 4096) throw new ArgumentOutOfRangeException("width");
        if (frameCount < 1 || frameCount > 600) throw new ArgumentOutOfRangeException("frameCount");
        if (normalized == "gif" && !AnimationEvidenceAvailable) throw new InvalidOperationException("GIF capture requires a verified animation selection.");
        return new DqixPlayerPreviewCaptureRequest
        {
            Format = normalized,
            Width = width,
            Height = height,
            FrameCount = normalized == "png" ? 1 : frameCount,
            AnimationName = AnimationName,
            NormalizedStart = 0.0,
            NormalizedEnd = normalized == "png" ? 0.0 : 1.0
        };
    }
}
