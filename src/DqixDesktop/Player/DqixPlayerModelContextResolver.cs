using System;

// Hash-bound resolver for prepared model contexts. It intentionally refuses
// filename-only or visual-similarity joins.
public sealed class DqixPlayerModelContextResolver
{
    private readonly DqixModelIndex index;
    public DqixPlayerModelContextResolver(DqixModelIndex index)
    {
        if (index == null) throw new ArgumentNullException("index");
        this.index = index;
    }

    public DqixModelContext Resolve(DqixEquipmentInventoryRow row)
    {
        if (row == null || String.IsNullOrEmpty(row.SourceHash)) return null;
        DqixModelContext match = null;
        foreach (DqixModelContext context in index.Contexts)
        {
            if (context == null || String.IsNullOrEmpty(context.SourceSHA256)) continue;
            if (!String.Equals(context.SourceSHA256, row.SourceHash, StringComparison.OrdinalIgnoreCase)) continue;
            if (match != null) throw new InvalidOperationException("Multiple model contexts share the inventory source hash.");
            match = context;
        }
        return match;
    }
}
