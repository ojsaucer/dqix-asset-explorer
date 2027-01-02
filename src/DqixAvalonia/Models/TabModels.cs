using DqixAvalonia.ViewModels;
namespace DqixAvalonia.Models;

public enum TabKind
{
    Preview,
    RigAndBones,
    Textures,
    Statistics,
    Files,
    Variants,
    Palette,
    References,
    Recipes,
    Availability
}

public sealed class TabViewModel : ObservableObject
{
    private bool _isActive;

    public required TabKind Kind { get; init; }
    public required string Label { get; init; }
    public string AutomationId => "Tab_" + Kind;

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

public sealed class TabSectionViewModel
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public List<DetailRow> Rows { get; init; } = new();
    public List<FileDependencyGroupViewModel> Dependencies { get; init; } = new();
    public List<StatisticGroup> StatisticGroups { get; init; } = new();
    public List<AssetItemViewModel> Related { get; init; } = new();
    public string EmptyMessage { get; init; } = "";

    public bool HasRows => Rows.Count > 0;
    public bool HasDependencies => Dependencies.Count > 0;
    public bool HasStatisticGroups => StatisticGroups.Count > 0;
    public bool ShowRows => HasRows && !HasStatisticGroups;
    public bool HasRelated => Related.Count > 0;
    public bool HasEmptyMessage => string.IsNullOrEmpty(Title) == false && Rows.Count == 0 && Related.Count == 0 && Dependencies.Count == 0 && StatisticGroups.Count == 0 && !string.IsNullOrEmpty(EmptyMessage);
    public bool ShowHeader => !string.IsNullOrEmpty(Title);
    public bool ShowSubtitle => !string.IsNullOrEmpty(Subtitle);
}

public sealed class FileDependencyGroupViewModel
{
    public required string Title { get; init; }
    public required List<FileDependencyRowViewModel> Rows { get; init; }
}

public sealed class FileDependencyRowViewModel
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Role { get; init; }
    public required string Size { get; init; }
    public required string Container { get; init; }
    public required string Offset { get; init; }
    public required string MemberPath { get; init; }
    public required string Confidence { get; init; }
    public ResourceRecord? TargetRecord { get; init; }
    public string? PhysicalContainerPath { get; init; }
    public string StoredSize { get; init; } = "not resolved";
    public string DecodedSize { get; init; } = "not resolved";
    public string ParentCompression { get; init; } = "not checked";
    public string DecodeStatus { get; init; } = "not decoded";
    public List<DependencyAssetViewModel> UsedBy { get; init; } = new();
    public int UsedByCount => UsedBy.Count;
    public bool HasUsedBy => UsedBy.Count > 0;
    public bool CanOpen => TargetRecord is not null;
    public string OpenLabel => MemberPath.Contains('!') ? "Preview member" : "Open preview";
    public bool CanReveal => TargetRecord?.Type == ResourceType.InventoryFile;
    public bool CanExport => PhysicalContainerPath is not null;
    public bool CanExportConverted => CanExport && string.Equals(Path.GetExtension(Name), ".nsbmd", StringComparison.OrdinalIgnoreCase);
    public string UsedBySummary => UsedByCount == 0 ? "Used By: 0 verified assets" : $"Used By: {UsedByCount} verified asset(s)";
}

public sealed class DependencyAssetViewModel
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required ResourceRecord Record { get; init; }
}

public enum DependencyAction
{
    OpenPreview,
    CopyPath,
    Export,
    ExportRaw,
    ExportConverted
}

public sealed class DependencyActionEventArgs(DependencyAction action, FileDependencyRowViewModel row) : EventArgs
{
    public DependencyAction Action { get; } = action;
    public FileDependencyRowViewModel Row { get; } = row;
}

public sealed class CatalogSnapshot
{
    public string WorkspaceRoot { get; init; } = "";
    public Dictionary<string, CategoryData> Categories { get; init; } = new();
    public List<ResourceRecord> SearchPool { get; init; } = new();
    public Dictionary<string, ResourceRecord> RecordsById { get; init; } = new();
    public Dictionary<string, List<ResourceRecord>> ReferencesByRecordId { get; init; } = new();
    /// <summary>Verified relation paths mapped to assets that use them, built once per catalog.</summary>
    public Dictionary<string, List<ResourceRecord>> VerifiedRelationOwnersByPath { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Normalized inventory paths mapped to their first catalog record, preserving catalog order.</summary>
    public Dictionary<string, ResourceRecord> InventoryRecordsByPath { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, double> TimingsMs { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
    public int TextureCount { get; init; }
    public int SemanticEntityCount { get; init; }
    public int InventoryCount { get; init; }
    public int FontCount { get; init; }
    public int ItemCount { get; init; }
    public int EquipmentCount { get; init; }
    public int RecipeCount { get; init; }
    public int RecipeBookLinkCount { get; init; }
    public int ShopSlotCount { get; init; }
}

public sealed class CategoryData
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public List<ResourceRecord> Records { get; init; } = new();
    public string EmptyMessage { get; init; } = "";
}
