using System;
using System.Collections.Generic;

// UI-neutral diagnostic inventory model. It consumes frozen evidence rows and
// deliberately does not infer slot semantics, decode assets, or assemble models.
public sealed class DqixEquipmentInventoryRow
{
    public string RowId = "";
    public string CandidateKind = "unknown";
    public string DisplayName = "";
    public string Slot = "unknown";
    public string SlotStatus = "unknown";
    public string ThreeDStatus = "unknown";
    public string Compatibility = "unknown";
    public string NativeSignature = "unknown";
    public string ResourcePath = "";
    public string SourceHash = "";
    public string Provenance = "";
    public string Detail = "";

    public override string ToString()
    {
        string name = String.IsNullOrEmpty(DisplayName) ? ResourcePath : DisplayName;
        if (String.IsNullOrEmpty(name)) name = RowId;
        return name + " [" + ThreeDStatus + "]";
    }
}

public sealed class DqixEquipmentInventoryFilter
{
    public string Query = "";
    public string Slot = "";
    public string SlotStatus = "";
    public string ThreeDStatus = "";
    public string Compatibility = "";
}

public sealed class DqixEquipmentInventoryModel
{
    private readonly List<DqixEquipmentInventoryRow> rows = new List<DqixEquipmentInventoryRow>();
    private readonly List<DqixEquipmentInventoryRow> visible = new List<DqixEquipmentInventoryRow>();
    private DqixEquipmentInventoryFilter filter = new DqixEquipmentInventoryFilter();

    public IList<DqixEquipmentInventoryRow> Rows { get { return rows.AsReadOnly(); } }
    public IList<DqixEquipmentInventoryRow> VisibleRows { get { return visible.AsReadOnly(); } }
    public DqixEquipmentInventoryFilter Filter { get { return filter; } }

    public void Add(DqixEquipmentInventoryRow row)
    {
        if (row == null) return;
        rows.Add(row);
        Refilter();
    }

    public void AddRange(IEnumerable<DqixEquipmentInventoryRow> values)
    {
        if (values == null) return;
        foreach (var row in values) if (row != null) rows.Add(row);
        Refilter();
    }

    public void SetFilter(DqixEquipmentInventoryFilter value)
    {
        filter = value ?? new DqixEquipmentInventoryFilter();
        Refilter();
    }

    public void Refilter()
    {
        visible.Clear();
        foreach (var row in rows)
        {
            if (!Matches(row, filter)) continue;
            visible.Add(row);
        }
    }

    public IList<DqixEquipmentInventoryRow> Page(int page, int pageSize)
    {
        if (pageSize < 1) throw new ArgumentOutOfRangeException("pageSize");
        if (page < 0) page = 0;
        List<DqixEquipmentInventoryRow> result = new List<DqixEquipmentInventoryRow>();
        int start = page * pageSize;
        for (int i = start; i < start + pageSize && i < visible.Count; i++) result.Add(visible[i]);
        return result.AsReadOnly();
    }

    private static bool Matches(DqixEquipmentInventoryRow row, DqixEquipmentInventoryFilter value)
    {
        if (!string.IsNullOrEmpty(value.Slot) && !EqualsIgnoreCase(row.Slot, value.Slot)) return false;
        if (!string.IsNullOrEmpty(value.SlotStatus) && !EqualsIgnoreCase(row.SlotStatus, value.SlotStatus)) return false;
        if (!string.IsNullOrEmpty(value.ThreeDStatus) && !EqualsIgnoreCase(row.ThreeDStatus, value.ThreeDStatus)) return false;
        if (!string.IsNullOrEmpty(value.Compatibility) && !EqualsIgnoreCase(row.Compatibility, value.Compatibility)) return false;
        if (!string.IsNullOrEmpty(value.Query))
        {
            string q = value.Query.ToLowerInvariant();
            string text = (row.DisplayName + " " + row.ResourcePath + " " + row.SourceHash + " " + row.Detail).ToLowerInvariant();
            if (text.IndexOf(q, StringComparison.Ordinal) < 0) return false;
        }
        return true;
    }

    private static bool EqualsIgnoreCase(string a, string b)
    {
        return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
