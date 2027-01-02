using System.Globalization;

namespace DqixAvalonia.Models;

public enum ResourceType
{
    Monster,
    Equipment,
    Item,
    Map,
    Texture,
    Font,
    InventoryFile
}

public sealed record ResourceRelation(
    string Role,
    string RelativePath,
    string? Confidence,
    string? ResourceId = null,
    string? TargetEntityId = null);

public sealed record DetailRow(string Label, string Value);
public sealed record StatisticRow(string Label, string Value, string Unit, string Status, string Source, string Offset, string Note)
{
    public string DisplayValue
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Value) || Value.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return Value;
            if (bool.TryParse(Value, out var flag)) return flag ? "Yes" : "No";
            if (Unit == "-" || string.IsNullOrWhiteSpace(Unit)) return Value;
            if (Label.Equals("Level", StringComparison.OrdinalIgnoreCase)
                && Unit.Equals("levels", StringComparison.OrdinalIgnoreCase)) return Value;

            var displayUnit = Unit;
            if (int.TryParse(Value, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var count))
            {
                displayUnit = (displayUnit.ToLowerInvariant(), count) switch
                {
                    ("records", 1) => "record",
                    ("vertices", 1) => "vertex",
                    ("polygons", 1) => "polygon",
                    ("triangles", 1) => "triangle",
                    ("quads", 1) => "quad",
                    ("materials", 1) => "material",
                    ("textures", 1) => "texture",
                    ("clips", 1) => "clip",
                    ("files", 1) => "file",
                    ("actions/turn", 1) => "action/turn",
                    _ => displayUnit
                };
            }
            return Value + " " + displayUnit;
        }
    }
    public string CopyText => Label + ": " + DisplayValue;
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
}
public sealed record StatisticGroup(string Title, string Description, IReadOnlyList<StatisticRow> Rows);
public sealed record RecipeIngredient(int ItemId, string Name, int Quantity);
public sealed record RecipeBookPlacement(int Book, string File, int Map, int CaseNumber, int RecipeNumber);
public sealed record ShopItemPlacement(int ShopNumber, int Slot, int Rate, int Kind);
public sealed record ItemRecipeRecord(
    int Number,
    int ResultItemId,
    string ResultName,
    int Success,
    int SuccessMin,
    int SuccessMax,
    bool SuccessFixed,
    IReadOnlyList<RecipeIngredient> Ingredients,
    IReadOnlyList<RecipeBookPlacement> Books)
{
    public string SuccessDisplay => !SuccessFixed && SuccessMin != SuccessMax
        ? $"{SuccessMin} to {SuccessMax}%"
        : $"{Success}%";
}

/// <summary>
/// Portable record shape proposed for the shared catalog contract (see docs/workbench/avalonia-shell-2026-12-29.md).
/// The UI never reads game files directly. A catalog service fills these records from existing prepared output.
/// </summary>
public sealed class ResourceRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string CategoryId { get; init; }
    public required string CategoryLabel { get; init; }
    public required string TypeLabel { get; init; }
    public ResourceType Type { get; init; }
    public string Subtitle { get; set; } = "";

    // Relative to the prepared workspace root, using forward slashes.
    public string? ThumbnailPath { get; set; }
    public string? PreviewPath { get; set; }
    public string? PreviewNote { get; set; }
    public bool IsComposedPreview { get; set; }
    public string? UnavailableMessage { get; set; }

    public string? Source { get; init; }
    public string? SourcePath { get; init; }
    public string? OriginalId { get; init; }
    public string? RawCategory { get; init; }
    public string? Subcategory { get; init; }
    public string? AssetKind { get; init; }
    public string? Tags { get; init; }
    public string? Palette { get; init; }
    public string? PaletteSource { get; init; }
    public string? Layout { get; init; }
    public string? Language { get; init; }
    public string? PixelHash { get; init; }
    public string? SourceSha256 { get; init; }
    public string? ReplacementReadiness { get; init; }
    public string? Status { get; init; }
    public string? Extension { get; init; }
    public string? ParentId { get; init; }
    public string? ClassificationConfidence { get; init; }
    public string? Signature { get; init; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public long? ByteSize { get; init; }
    public int OccurrenceCount { get; init; }

    public string? EntityType { get; init; }
    public string? SharedModelGroup { get; set; }
    public string? DisplayCategory { get; init; }
    public int? ItemNumericId { get; set; }
    public int? BuyPrice { get; set; }
    public int? SellPrice { get; set; }
    public int? Attack { get; set; }
    public int? Defence { get; set; }
    public string? ItemType { get; set; }
    public string? VisualEffect { get; set; }
    public string? VisualEffectState { get; set; }
    public List<ItemRecipeRecord> RecipesMade { get; } = new();
    public List<ItemRecipeRecord> RecipesUsed { get; } = new();
    public List<RecipeBookPlacement> RecipeBookPlacements { get; } = new();
    public List<ShopItemPlacement> ShopPlacements { get; } = new();
    public List<ResourceRelation> Relations { get; init; } = new();
    public List<ResourceRecord> RelatedTextures { get; init; } = new();
    public List<DetailRow> Statistics { get; init; } = new();
    public List<StatisticGroup> StatisticsGroups { get; init; } = new();

    public string SizeLabel
    {
        get
        {
            if (ByteSize is null)
            {
                return "";
            }

            var bytes = ByteSize.Value;
            if (bytes < 1024)
            {
                return $"{bytes} B";
            }

            if (bytes < 1024 * 1024)
            {
                return $"{bytes / 1024.0:0.#} KB";
            }

            return $"{bytes / (1024.0 * 1024.0):0.##} MB";
        }
    }

    public string DimensionsLabel => Width is > 0 && Height is > 0 ? $"{Width} × {Height}" : "";

    public string PlaceholderGlyph
    {
        get
        {
            if (Type == ResourceType.Monster) return "M";
            if (Type == ResourceType.Equipment) return "E";
            if (Type == ResourceType.Item) return "I";
            if (Type == ResourceType.Map) return "MAP";
            if (Type == ResourceType.Texture) return "T";
            if (Type == ResourceType.Font) return "A";
            return Extension?.ToLowerInvariant() switch
            {
                ".nsbmd" => "3D",
                ".nsbca" or ".nsbta" or ".nsbma" or ".nsbtp" => "AN",
                ".spr" or ".bncg" => "SP",
                ".mods" => "MV",
                ".nat" => "TX",
                ".dat" => "DT",
                ".sdat" or ".sadl" => "AU",
                ".amdj" => "MAP",
                _ => "•"
            };
        }
    }

    public bool Matches(string query)
    {
        return Contains(Name, query)
            || Contains(Id, query)
            || Contains(Subtitle, query)
            || Contains(Source, query)
            || Contains(SourcePath, query)
            || Contains(OriginalId, query)
            || Contains(RawCategory, query)
            || Contains(Subcategory, query)
            || Contains(Tags, query)
            || Contains(CategoryLabel, query)
            || Contains(TypeLabel, query)
            || Contains(AssetKind, query)
            || Contains(ItemType, query)
            || Contains(BuyPrice?.ToString(CultureInfo.InvariantCulture), query)
            || Contains(SellPrice?.ToString(CultureInfo.InvariantCulture), query)
            || Contains(Attack?.ToString(CultureInfo.InvariantCulture), query)
            || Contains(Defence?.ToString(CultureInfo.InvariantCulture), query)
            || Contains(VisualEffect, query)
            || Contains(PlaceholderGlyph, query);
    }

    private static bool Contains(string? value, string query)
    {
        return !string.IsNullOrEmpty(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}
