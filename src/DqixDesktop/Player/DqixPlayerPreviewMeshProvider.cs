using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

public interface IDqixPlayerPreviewMeshProvider
{
    // Returns a parsed, hash-verified mesh for an explicitly selected row.
    // Null means the row cannot currently be rendered; callers must retain the row.
    DqixModelMesh Resolve(DqixEquipmentInventoryRow row, CancellationToken token);
}

public sealed class DqixPlayerPreviewRenderService
{
    private readonly IDqixPlayerPreviewMeshProvider provider;

    public DqixPlayerPreviewRenderService(IDqixPlayerPreviewMeshProvider provider)
    {
        if (provider == null) throw new ArgumentNullException("provider");
        this.provider = provider;
    }

    public Bitmap Render(DqixPlayerPreviewSession session, string targetSkeletonId, int width, int height, CancellationToken token)
    {
        if (session == null) throw new ArgumentNullException("session");
        List<DqixPlayerPreviewRenderPart> parts = new List<DqixPlayerPreviewRenderPart>();
        foreach (var pair in session.Selected)
        {
            token.ThrowIfCancellationRequested();
            DqixEquipmentInventoryRow row = pair.Value;
            if (row == null || !string.Equals(row.Compatibility, "yes", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(row.ThreeDStatus, "3d-compatible", StringComparison.OrdinalIgnoreCase))
                continue;
            DqixModelMesh mesh = provider.Resolve(row, token);
            if (mesh == null) continue;
            parts.Add(new DqixPlayerPreviewRenderPart
            {
                PartId = row.RowId,
                Mesh = mesh,
                Binding = new DqixPlayerPreviewPartBinding { PartId = row.RowId, SourceHash = row.SourceHash, MaterialBinding = row.Slot }
            });
        }
        if (parts.Count == 0) throw new InvalidOperationException("No selected parts resolved to compatible meshes.");
        return DqixPlayerPreviewRenderAdapter.RenderRestPose(parts, session.Camera, width, height, token);
    }
}
