using System;
using System.IO;
using System.Threading;

// Adapter from the evidence index to the existing model-resource loader. The
// caller supplies the hash-bound context resolver; this type never searches by
// filename or invents a context.
public sealed class DqixIndexedPlayerMeshProvider : IDqixPlayerPreviewMeshProvider
{
    private readonly DqixModelResources resources;
    private readonly Func<DqixEquipmentInventoryRow, DqixModelContext> contextResolver;

    public DqixIndexedPlayerMeshProvider(DqixModelResources resources, Func<string, DqixModelContext> contextResolver)
    {
        if (resources == null) throw new ArgumentNullException("resources");
        if (contextResolver == null) throw new ArgumentNullException("contextResolver");
        this.resources = resources;
        this.contextResolver = delegate(DqixEquipmentInventoryRow row) { return contextResolver(row.RowId); };
    }

    public DqixIndexedPlayerMeshProvider(DqixModelResources resources, Func<DqixEquipmentInventoryRow, DqixModelContext> contextResolver)
    {
        if (resources == null) throw new ArgumentNullException("resources");
        if (contextResolver == null) throw new ArgumentNullException("contextResolver");
        this.resources = resources;
        this.contextResolver = contextResolver;
    }

    public DqixModelMesh Resolve(DqixEquipmentInventoryRow row, CancellationToken token)
    {
        if (row == null || string.IsNullOrEmpty(row.RowId)) throw new ArgumentNullException("row");
        token.ThrowIfCancellationRequested();
        DqixModelContext context = contextResolver(row);
        if (context == null) throw new InvalidOperationException("No hash-bound model context exists for inventory row.");
        if (!string.IsNullOrEmpty(row.SourceHash) && !string.Equals(row.SourceHash, context.SourceSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Inventory hash does not match the resolved model context.");
        DqixModelResult result = resources.Load(context, false, token, null);
        if (result == null || result.Mesh == null) throw new InvalidDataException("Resolved model produced no mesh.");
        return result.Mesh;
    }
}
