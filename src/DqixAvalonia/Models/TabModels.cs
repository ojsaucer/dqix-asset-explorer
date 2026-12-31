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
    public List<StatisticGroup> StatisticGroups { get; init; } = new();
    public List<AssetItemViewModel> Related { get; init; } = new();
    public string EmptyMessage { get; init; } = "";

    public bool HasRows => Rows.Count > 0;
    public bool HasStatisticGroups => StatisticGroups.Count > 0;
    public bool ShowRows => HasRows && !HasStatisticGroups;
    public bool HasRelated => Related.Count > 0;
    public bool HasEmptyMessage => string.IsNullOrEmpty(Title) == false && Rows.Count == 0 && Related.Count == 0 && !string.IsNullOrEmpty(EmptyMessage);
    public bool ShowHeader => !string.IsNullOrEmpty(Title);
    public bool ShowSubtitle => !string.IsNullOrEmpty(Subtitle);
}

public sealed class CatalogSnapshot
{
    public string WorkspaceRoot { get; init; } = "";
    public Dictionary<string, CategoryData> Categories { get; init; } = new();
    public List<ResourceRecord> SearchPool { get; init; } = new();
    public Dictionary<string, ResourceRecord> RecordsById { get; init; } = new();
    public Dictionary<string, List<ResourceRecord>> ReferencesByRecordId { get; init; } = new();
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
