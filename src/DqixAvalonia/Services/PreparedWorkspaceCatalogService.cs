using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using DqixAvalonia.Models;

namespace DqixAvalonia.Services;

/// <summary>
/// Thin read-only adapter over prepared workspace catalog files. It reads existing exports:
/// TEXTURE_LIBRARY/assets.csv, SEMANTIC_INDEX/semantic-index.json, TEXTURE_EXPORT/files.csv and
/// FONT_MASK_LIBRARY/manifest.json. It does not decode ROM containers or copy game parsers.
/// </summary>
public sealed class PreparedWorkspaceCatalogService : IAssetCatalogService
{
    private static readonly Regex MonsterGroupPattern = new(@"([A-Za-z0-9_]+)\.mon\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex EnemyGroupPattern = new(@"enemy\.gp2!([A-Za-z0-9_]+)\.mon", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LayoutOffsetPattern = new(@"x=(\d+);\s*y=(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LayoutFramePattern = new(@"frame=(d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly (string Key, string Label)[] MonsterDataFieldOrder =
    {
        ("internalMonsterId", "Internal monster ID"), ("bestiaryNumber", "Bestiary number"),
        ("localizedNames", "Localized names"), ("modelCode", "Model code"), ("maxHp", "Max HP"),
        ("maxMp", "Max MP"), ("attack", "Attack"), ("defence", "Defence"), ("agility", "Agility"),
        ("experience", "Experience"), ("gold", "Gold"), ("elementResistances", "Element resistances"),
        ("plainAttackResistance", "Plain attack resistance"), ("ailmentResistances", "Ailment resistances"),
        ("commonDrop", "Common drop"), ("rareDrop", "Rare drop"), ("extraActions", "Extra actions"),
        ("actionNumbers", "Action numbers")
    };

    private readonly string? _workspaceRoot;

    public PreparedWorkspaceCatalogService(string? workspaceRoot)
    {
        _workspaceRoot = workspaceRoot;
    }

    public async Task<CatalogSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_workspaceRoot))
        {
            throw new InvalidOperationException("No prepared workspace is available.");
        }

        var total = Stopwatch.StartNew();
        var warnings = new List<string>();
        var timings = new Dictionary<string, double>();

        var sourceLoadWall = Stopwatch.StartNew();
        var texturesTask = Task.Run(() => LoadTextures(_workspaceRoot, cancellationToken), cancellationToken);
        var semanticTask = Task.Run(() => LoadSemantic(_workspaceRoot, cancellationToken), cancellationToken);
        var inventoryTask = Task.Run(() => LoadInventory(_workspaceRoot, cancellationToken), cancellationToken);
        var fontsTask = Task.Run(() => LoadFonts(_workspaceRoot, cancellationToken), cancellationToken);

        await Task.WhenAll(texturesTask, semanticTask, inventoryTask, fontsTask).ConfigureAwait(false);
        sourceLoadWall.Stop();

        var textures = await texturesTask.ConfigureAwait(false);
        var semantic = await semanticTask.ConfigureAwait(false);
        var inventory = await inventoryTask.ConfigureAwait(false);
        var fonts = await fontsTask.ConfigureAwait(false);

        timings["textures"] = textures.Milliseconds;
        timings["semantic"] = semantic.Milliseconds;
        timings["inventory"] = inventory.Milliseconds;
        timings["fonts"] = fonts.Milliseconds;
        timings["sourceLoadWall"] = Math.Round(sourceLoadWall.Elapsed.TotalMilliseconds, 1);
        warnings.AddRange(textures.Warnings);
        warnings.AddRange(semantic.Warnings);
        warnings.AddRange(inventory.Warnings);
        warnings.AddRange(fonts.Warnings);

        cancellationToken.ThrowIfCancellationRequested();

        var linkWatch = Stopwatch.StartNew();
        var references = LinkSemanticRecords(textures.Records, semantic, inventory.Records, _workspaceRoot, warnings);
        linkWatch.Stop();
        timings["links"] = Math.Round(linkWatch.Elapsed.TotalMilliseconds, 1);

        var categories = BuildCategories(textures, semantic, inventory, fonts);

        var equipmentIds = new HashSet<int>(semantic.Equipment
            .Where(record => record.ItemNumericId.HasValue)
            .Select(record => record.ItemNumericId!.Value));
        var uniqueItemSearchRecords = semantic.Items
            .Where(record => !record.ItemNumericId.HasValue || !equipmentIds.Contains(record.ItemNumericId.Value))
            .ToList();
        var searchPool = new List<ResourceRecord>(
            semantic.Monsters.Count + semantic.Equipment.Count + uniqueItemSearchRecords.Count
            + textures.Records.Count + inventory.Records.Count + fonts.Records.Count);
        searchPool.AddRange(semantic.Monsters);
        searchPool.AddRange(semantic.Equipment);
        searchPool.AddRange(uniqueItemSearchRecords);
        searchPool.AddRange(textures.Records);
        searchPool.AddRange(inventory.Records);
        searchPool.AddRange(fonts.Records);

        var recordsById = new Dictionary<string, ResourceRecord>(searchPool.Count + semantic.Items.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var record in searchPool.Concat(semantic.Items))
        {
            recordsById.TryAdd(record.Id, record);
        }

        var dependencyIndexWatch = Stopwatch.StartNew();
        var verifiedRelationOwnersByPath = new Dictionary<string, List<ResourceRecord>>(StringComparer.OrdinalIgnoreCase);
        var verifiedRelationOwnerIdsByPath = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in searchPool)
        {
            var pathsForAsset = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var relation in asset.Relations)
            {
                if (string.IsNullOrWhiteSpace(relation.RelativePath)
                    || !string.Equals(relation.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
                    continue;
                var path = NormalizeRelationPath(relation.RelativePath);
                if (!pathsForAsset.Add(path)) continue;
                if (!verifiedRelationOwnersByPath.TryGetValue(path, out var owners))
                {
                    owners = new List<ResourceRecord>();
                    verifiedRelationOwnersByPath.Add(path, owners);
                    verifiedRelationOwnerIdsByPath.Add(path, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                }
                if (verifiedRelationOwnerIdsByPath[path].Add(asset.Id)) owners.Add(asset);
            }
        }

        var inventoryRecordsByPath = new Dictionary<string, ResourceRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var inventoryRecord in inventory.Records)
        {
            var path = NormalizeInventoryPath(inventoryRecord.SourcePath);
            if (path.Length > 0) inventoryRecordsByPath.TryAdd(path, inventoryRecord);
        }
        foreach (var path in verifiedRelationOwnersByPath.Keys.ToArray())
            verifiedRelationOwnersByPath[path] = verifiedRelationOwnersByPath[path]
                .OrderBy(owner => owner.Name, StringComparer.OrdinalIgnoreCase).ToList();
        dependencyIndexWatch.Stop();
        timings["dependencyIndex"] = Math.Round(dependencyIndexWatch.Elapsed.TotalMilliseconds, 1);
        timings["sourceLoad"] = Math.Round(textures.Milliseconds + semantic.Milliseconds + inventory.Milliseconds + fonts.Milliseconds, 1);
        timings["catalogIndex"] = Math.Round((timings.TryGetValue("links", out var linksMs) ? linksMs : 0) + dependencyIndexWatch.Elapsed.TotalMilliseconds, 1);

        var recipes = semantic.Items.SelectMany(record => record.RecipesMade).DistinctBy(recipe => recipe.Number).ToList();

        total.Stop();
        timings["total"] = Math.Round(total.Elapsed.TotalMilliseconds, 1);

        return new CatalogSnapshot
        {
            WorkspaceRoot = _workspaceRoot,
            Categories = categories,
            SearchPool = searchPool,
            RecordsById = recordsById,
            ReferencesByRecordId = references,
            VerifiedRelationOwnersByPath = verifiedRelationOwnersByPath,
            InventoryRecordsByPath = inventoryRecordsByPath,
            TimingsMs = timings,
            Warnings = warnings,
            TextureCount = textures.Records.Count,
            SemanticEntityCount = semantic.Monsters.Count + semantic.Items.Count,
            InventoryCount = inventory.Records.Count,
            FontCount = fonts.Records.Count,
            ItemCount = semantic.Items.Count,
            EquipmentCount = semantic.Equipment.Count,
            RecipeCount = recipes.Count,
            RecipeBookLinkCount = recipes.Sum(recipe => recipe.Books.Count),
            ShopSlotCount = semantic.Items.Sum(record => record.ShopPlacements.Count)
        };
    }

    private static string NormalizeRelationPath(string path) => (path ?? "").Replace('\\', '/').TrimStart('/');

    private static string NormalizeInventoryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var normalized = path.Replace('\\', '/');
        var marker = normalized.IndexOf("UNPACKED/", StringComparison.OrdinalIgnoreCase);
        return marker >= 0 ? normalized[marker..].TrimStart('/') : normalized.TrimStart('/');
    }

    private static TextureLoadResult LoadTextures(string root, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var path = Path.Combine(root, "TEXTURE_LIBRARY", "assets.csv");
        var records = new List<ResourceRecord>();
        var warnings = new List<string>();
        if (!File.Exists(path))
        {
            warnings.Add("TEXTURE_LIBRARY/assets.csv is not present in this workspace. Texture categories are empty.");
            return new TextureLoadResult(records, warnings, 0);
        }

        using var reader = new CsvReader(path);
        var header = reader.ReadRow();
        if (header is null)
        {
            warnings.Add("TEXTURE_LIBRARY/assets.csv is empty.");
            return new TextureLoadResult(records, warnings, 0);
        }

        var index = BuildIndex(header);
        while (reader.ReadRow() is { } row)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var assetId = Field(row, index, "AssetId");
            if (string.IsNullOrWhiteSpace(assetId))
            {
                continue;
            }

            var sourceTexture = Field(row, index, "SourceTexture");
            var source = Field(row, index, "Source");
            var rawCategory = Field(row, index, "Category");
            var subcategory = Field(row, index, "Subcategory");
            var fileName = Path.GetFileNameWithoutExtension(source.Replace('\\', '/'));
            var name = !string.IsNullOrWhiteSpace(sourceTexture)
                ? sourceTexture
                : !string.IsNullOrWhiteSpace(fileName) ? fileName : assetId;

            var subTitleParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(rawCategory))
            {
                subTitleParts.Add(FriendlyTextureCategory(rawCategory));
            }

            if (!string.IsNullOrWhiteSpace(subcategory)
                && !string.Equals(subcategory, "Unresolved context", StringComparison.OrdinalIgnoreCase))
            {
                subTitleParts.Add(subcategory);
            }

            var thumb = NormalizeRelative(Field(row, index, "ThumbnailPath"));
            var full = NormalizeRelative(Field(row, index, "Path"));

            var record = new ResourceRecord
            {
                Id = "texture:" + assetId,
                Name = name,
                CategoryId = "textures",
                CategoryLabel = "Textures",
                TypeLabel = "Texture",
                Type = ResourceType.Texture,
                Subtitle = string.Join(" · ", subTitleParts),
                ThumbnailPath = string.IsNullOrEmpty(thumb) ? null : "TEXTURE_LIBRARY/" + thumb,
                PreviewPath = string.IsNullOrEmpty(full) ? null : "TEXTURE_LIBRARY/" + full,
                Source = source,
                SourcePath = Field(row, index, "SourcePath"),
                OriginalId = Field(row, index, "OriginalId"),
                RawCategory = rawCategory,
                Subcategory = subcategory,
                AssetKind = Field(row, index, "Kind"),
                Tags = Field(row, index, "Tags"),
                Palette = Field(row, index, "Palette"),
                PaletteSource = Field(row, index, "PaletteSource"),
                Layout = Field(row, index, "Layout"),
                Language = Field(row, index, "Language"),
                PixelHash = Field(row, index, "PixelHash"),
                SourceSha256 = Field(row, index, "SourceSHA256"),
                ReplacementReadiness = Field(row, index, "ReplacementReadiness"),
                ClassificationConfidence = Field(row, index, "ClassificationConfidence"),
                Width = ParseInt(Field(row, index, "Width")),
                Height = ParseInt(Field(row, index, "Height")),
                OccurrenceCount = ParseInt(Field(row, index, "OccurrenceCount")) ?? 0,
                PreviewNote = "Existing texture library image. Nearest-neighbour scaling keeps pixel edges crisp."
            };
            records.Add(record);
        }

        watch.Stop();
        return new TextureLoadResult(records, warnings, Math.Round(watch.Elapsed.TotalMilliseconds, 1));
    }

    private static SemanticLoadResult LoadSemantic(string root, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var monsters = new List<ResourceRecord>();
        var equipment = new List<ResourceRecord>();
        var itemsAll = new List<ResourceRecord>();
        var iconHints = new Dictionary<ResourceRecord, string>();
        var warnings = new List<string>();
        var path = Path.Combine(root, "SEMANTIC_INDEX", "semantic-index.json");
        if (!File.Exists(path))
        {
            warnings.Add("SEMANTIC_INDEX/semantic-index.json is not present in this workspace. Named Monsters, Equipment and Items are empty.");
            return new SemanticLoadResult(monsters, equipment, new List<ResourceRecord>(), iconHints, warnings, 0);
        }

        if (!TryValidateSemanticIndex(root, path, out var indexProblem))
        {
            warnings.Add(indexProblem);
            return new SemanticLoadResult(monsters, equipment, new List<ResourceRecord>(), iconHints, warnings, 0);
        }

        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("Entities", out var entities) || entities.ValueKind != JsonValueKind.Array)
        {
            warnings.Add("SEMANTIC_INDEX/semantic-index.json has no Entities array.");
            return new SemanticLoadResult(monsters, equipment, new List<ResourceRecord>(), iconHints, warnings, 0);
        }

        foreach (var entity in entities.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entityType = (GetString(entity, "EntityType") ?? "").ToLowerInvariant();
            var entityId = GetString(entity, "EntityId");
            if (string.IsNullOrWhiteSpace(entityId) || (entityType != "monster" && entityType != "equipment" && entityType != "item"))
            {
                continue;
            }

            var names = entity.TryGetProperty("Names", out var namesElement) && namesElement.ValueKind == JsonValueKind.Array
                ? namesElement
                : default;
            var name = ExtractEnglishName(names) ?? entityId;
            var relations = new List<ResourceRelation>();
            var resourcePathsById = new Dictionary<string, string>(StringComparer.Ordinal);
            if (entity.TryGetProperty("Resources", out var resources) && resources.ValueKind == JsonValueKind.Array)
            {
                foreach (var resource in resources.EnumerateArray())
                {
                    var role = GetString(resource, "Role") ?? "resource";
                    var relativePath = GetString(resource, "RelativePath") ?? "";
                    var resourceId = GetString(resource, "ResourceId") ?? "";
                    var confidence = GetString(resource, "Confidence");
                    if (!string.IsNullOrWhiteSpace(resourceId)) resourcePathsById[resourceId] = relativePath;
                    if (!string.IsNullOrWhiteSpace(relativePath))
                    {
                        relations.Add(new ResourceRelation(role, relativePath, confidence, resourceId));
                    }
                }
            }
            if (entity.TryGetProperty("Relationships", out var relationships) && relationships.ValueKind == JsonValueKind.Array)
            {
                foreach (var relationship in relationships.EnumerateArray())
                {
                    var role = GetString(relationship, "Type") ?? "";
                    var resourceId = GetString(relationship, "TargetResourceId") ?? "";
                    var targetEntityId = GetString(relationship, "TargetEntityId") ?? "";
                    if (role.Length == 0 || (resourceId.Length == 0 && targetEntityId.Length == 0)) continue;

                    var relativePath = resourceId.Length > 0 && resourcePathsById.TryGetValue(resourceId, out var knownPath)
                        ? knownPath
                        : resourceId.Length > 0 ? resourceId : targetEntityId;
                    var relationshipConfidence = GetString(relationship, "Confidence");
                    var existingIndex = resourceId.Length == 0
                        ? -1
                        : relations.FindIndex(r => r.Role.Equals(role, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(r.ResourceId, resourceId, StringComparison.Ordinal));
                    var relation = new ResourceRelation(role, relativePath, relationshipConfidence, resourceId, targetEntityId);
                    if (existingIndex >= 0) relations[existingIndex] = relation;
                    else relations.Add(relation);
                }
            }

            var metadata = entity.TryGetProperty("Metadata", out var metadataElement) && metadataElement.ValueKind == JsonValueKind.Object
                ? metadataElement
                : default;
            var statistics = new List<DetailRow>();
            var statisticsGroups = entityType == "monster" ? BuildMonsterStatisticsGroups(entity, metadata) : new List<StatisticGroup>();
            var monsterFieldCount = entityType == "monster" ? AddMonsterDataFields(entity, statistics) : 0;
            var sharedGroup = GetString(metadata, "SharedModelGroup");
            var itemId = GetString(metadata, "ItemId") ?? GetString(metadata, "MonsterListNumbers");
            var rawItemCategory = GetString(metadata, "Category");
            var displayCategory = entityType == "monster" ? "Monster" : FriendlyItemCategory(rawItemCategory);
            var itemIconPath = ExtractItemIconPath(metadata);

            string categoryId;
            string categoryLabel;
            string typeLabel;
            ResourceType type;
            string subtitle;
            if (entityType == "monster")
            {
                categoryId = "monsters";
                categoryLabel = "Monsters";
                typeLabel = "Monster";
                type = ResourceType.Monster;
                var level = GetString(metadata, "Level");
                subtitle = !string.IsNullOrWhiteSpace(sharedGroup)
                    ? $"Model {sharedGroup}" + (!string.IsNullOrWhiteSpace(level) ? $" · Lv {level}" : "")
                    : "Monster entity";
                AddStat(statistics, "Shared model group", sharedGroup);
                AddStat(statistics, "Level", level);
                if (monsterFieldCount == 0)
                {
                    AddStat(statistics, "Gameplay fields", "The 18-field provenance extension is not present in this workspace index.");
                    AddStat(statistics, "HP", GetString(metadata, "Hp"));
                    AddStat(statistics, "MP", GetString(metadata, "Mp"));
                    AddStat(statistics, "Attack", GetString(metadata, "Attack"));
                    AddStat(statistics, "Defence", GetString(metadata, "Defense"));
                    AddStat(statistics, "Agility", GetString(metadata, "Agility"));
                    AddStat(statistics, "Experience", GetString(metadata, "Experience"));
                    AddStat(statistics, "Gold", GetString(metadata, "Gold"));
                }
                else if (monsterFieldCount < MonsterDataFieldOrder.Length)
                {
                    AddStat(statistics, "Gameplay field coverage", $"{monsterFieldCount} of {MonsterDataFieldOrder.Length} contract fields are present.");
                }
                AddStat(statistics, "Family", GetString(metadata, "Family"));
                AddStat(statistics, "Metal body", GetBoolLabel(metadata, "Metal"));
                AddStat(statistics, "Texture count", GetString(metadata, "TextureCount"));
                AddStat(statistics, "Animation count", GetString(metadata, "AnimationCount"));
                AddStat(statistics, "Variant count", GetString(metadata, "VariantCount"));
                AddStat(statistics, "Rendering support", GetString(metadata, "RenderingSupport"));
                AddStat(statistics, "Export support", GetString(metadata, "ExportSupport"));
            }
            else if (entityType == "equipment")
            {
                categoryId = "equipment";
                categoryLabel = "Equipment";
                typeLabel = "Equipment";
                type = ResourceType.Equipment;
                subtitle = displayCategory + (!string.IsNullOrWhiteSpace(itemId) ? $" · ID {itemId}" : "");
                AddItemStatistics(statistics, metadata, displayCategory, itemId);
                AddStat(statistics, "Model availability", GetString(metadata, "ModelAvailability"));
                AddStat(statistics, "Model selection", GetString(metadata, "ModelSelection"));
                AddStat(statistics, "Technical filename status", GetString(metadata, "TechnicalFilenameStatus"));
            }
            else
            {
                categoryId = "items";
                categoryLabel = "Items";
                typeLabel = "Item";
                type = ResourceType.Item;
                subtitle = displayCategory + (!string.IsNullOrWhiteSpace(itemId) ? $" · ID {itemId}" : "");
                AddItemStatistics(statistics, metadata, displayCategory, itemId);
            }

            var record = new ResourceRecord
            {
                Id = entityId,
                Name = name,
                CategoryId = categoryId,
                CategoryLabel = categoryLabel,
                TypeLabel = typeLabel,
                Type = type,
                Subtitle = subtitle,
                OriginalId = entityId,
                EntityType = entityType,
                SharedModelGroup = sharedGroup,
                RawCategory = rawItemCategory,
                DisplayCategory = displayCategory,
                AssetKind = entityType,
                Source = "SEMANTIC_INDEX/semantic-index.json",
                Relations = relations,
                Statistics = statistics,
                StatisticsGroups = statisticsGroups,
                UnavailableMessage = entityType switch
                {
                    "monster" => "No cached texture preview is mapped for this monster model group yet.",
                    "equipment" => "No cached icon texture is mapped for this equipment item yet.",
                    _ => "No cached icon texture is mapped for this item yet."
                }
            };

            if (entityType == "monster")
            {
                if (string.IsNullOrWhiteSpace(sharedGroup))
                {
                    sharedGroup = ExtractMonsterGroupFromRelations(relations);
                    record.SharedModelGroup = sharedGroup;
                }

                monsters.Add(record);
            }
            else if (entityType == "equipment")
            {
                equipment.Add(record);
                if (!string.IsNullOrWhiteSpace(itemIconPath))
                {
                    iconHints[record] = itemIconPath;
                }
            }
            else
            {
                // Items includes all 1,178 named itemname rows, including the equipment subset.
                itemsAll.Add(record);

                if (!string.IsNullOrWhiteSpace(itemIconPath))
                {
                    iconHints[record] = itemIconPath;
                }
            }

            if (!string.IsNullOrWhiteSpace(itemIconPath) && !iconHints.ContainsKey(record))
            {
                iconHints[record] = itemIconPath;
            }
        }

        ApplyEmbeddedItemResearch(itemsAll, equipment, warnings, cancellationToken);
        watch.Stop();
        return new SemanticLoadResult(
            monsters,
            equipment,
            itemsAll,
            iconHints,
            warnings,
            Math.Round(watch.Elapsed.TotalMilliseconds, 1));
    }

    private static void ApplyEmbeddedItemResearch(
        List<ResourceRecord> allItems,
        List<ResourceRecord> equipment,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        const string itemResourceName = "DqixAvalonia.Data.item-recipes-index.json";
        var assembly = typeof(PreparedWorkspaceCatalogService).Assembly;
        using var itemStream = assembly.GetManifestResourceStream(itemResourceName);
        if (itemStream is null)
        {
            warnings.Add("The canonical embedded item index is missing. Item prices, recipes, shops and equipment evidence are unavailable.");
            return;
        }

        using var itemDoc = JsonDocument.Parse(itemStream);
        var itemRoot = itemDoc.RootElement;
        var recordsByItemId = allItems
            .Select(record => (Record: record, Id: NumericId(record.Id)))
            .Where(pair => pair.Id.HasValue)
            .ToDictionary(pair => pair.Id!.Value, pair => pair.Record);
        var equipmentByItemId = equipment
            .Select(record => (Record: record, Id: NumericId(record.Id)))
            .Where(pair => pair.Id.HasValue)
            .ToDictionary(pair => pair.Id!.Value, pair => pair.Record);
        var categoryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (itemRoot.TryGetProperty("categories", out var categories) && categories.ValueKind == JsonValueKind.Array)
        {
            foreach (var category in categories.EnumerateArray())
            {
                var letter = GetString(category, "letter");
                var name = GetString(category, "name");
                if (!string.IsNullOrWhiteSpace(letter) && !string.IsNullOrWhiteSpace(name))
                {
                    categoryNames[letter] = name;
                }
            }
        }

        var matchedItems = 0;
        if (itemRoot.TryGetProperty("items", out var itemRows) && itemRows.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in itemRows.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = ParseInt(GetString(row, "id"));
                if (id is null || !recordsByItemId.TryGetValue(id.Value, out var item))
                {
                    continue;
                }

                matchedItems++;
                var categoryKey = GetString(row, "cat") ?? "";
                var category = categoryNames.GetValueOrDefault(categoryKey);
                var buy = ParseInt(GetString(row, "buy"));
                if (buy < 0)
                {
                    buy = null;
                }
                var sell = ParseInt(GetString(row, "sell"));
                item.ItemNumericId = id;
                item.BuyPrice = buy;
                item.SellPrice = sell;
                item.ItemType = category;
                item.Statistics.RemoveAll(stat => stat.Label is "Attack" or "Defence" or "Price");
                item.Statistics.Add(new DetailRow("Item type · Verified", category is null ? "Unknown" : TitleCase(category)));
                item.Statistics.Add(new DetailRow("Buy · Verified", buy is null ? "Unknown" : $"{buy.Value} · itemdt +0x08"));
                item.Statistics.Add(new DetailRow("Sell · Verified", sell is null ? "Unknown" : $"{sell.Value} · itemdt +0x06"));
                if (!string.Equals(categoryKey, "t", StringComparison.OrdinalIgnoreCase))
                {
                    var itemAttack = ParseInt(GetString(row, "attack"));
                    var itemDefence = ParseInt(GetString(row, "defence"));
                    item.Statistics.Add(new DetailRow("Attack · Verified", itemAttack?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
                    item.Statistics.Add(new DetailRow("Defence · Verified", itemDefence?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
                }
                item.Subtitle = $"{(category is null ? "Unknown type" : TitleCase(category))} · ID {id.Value} · Buy {buy?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · Sell {sell?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"}";

                if (!equipmentByItemId.TryGetValue(id.Value, out var gear))
                {
                    continue;
                }

                var attack = ParseInt(GetString(row, "attack"));
                var defence = ParseInt(GetString(row, "defence"));
                gear.ItemNumericId = id;
                gear.BuyPrice = buy;
                gear.SellPrice = sell;
                gear.Attack = attack;
                gear.Defence = defence;
                gear.ItemType = category;
                gear.Statistics.RemoveAll(stat => stat.Label is "Attack" or "Defence" or "Price");
                gear.Statistics.Add(new DetailRow("Attack · Verified", attack?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
                gear.Statistics.Add(new DetailRow("Defence · Verified", defence?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
                var style = ParseInt(GetString(row, "style"));
                var styleStatus = GetString(row, "style_status") ?? "Unknown";
                gear.Statistics.Add(new DetailRow($"Style · {styleStatus}", style?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
                gear.Statistics.Add(new DetailRow("Buy · Verified", buy is null ? "Unknown" : $"{buy.Value} · itemdt +0x08"));
                gear.Statistics.Add(new DetailRow("Sell · Verified", sell is null ? "Unknown" : $"{sell.Value} · itemdt +0x06"));
                gear.Statistics.Add(new DetailRow("Item type · Verified", category is null ? "Unknown" : TitleCase(category)));
                var visual = GetString(row, "asset_role");
                var visualState = GetString(row, "asset_role_status") ?? "Unknown";
                if (!string.IsNullOrWhiteSpace(visual))
                {
                    gear.VisualEffect = visual;
                    gear.VisualEffectState = visualState;
                    gear.Statistics.Add(new DetailRow($"Visual effect · {visualState}", visual));
                    gear.Subtitle = $"{(category is null ? "Unknown type" : TitleCase(category))} · ID {id.Value} · ATK {attack?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · DEF {defence?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · Style {style?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · Visual {visual}";
                }
                else
                {
                    gear.VisualEffect = "Unknown";
                    gear.VisualEffectState = "Unknown";
                    gear.Statistics.Add(new DetailRow("Visual effect · Unknown", "No per-item asset_role value is recorded in the canonical item index."));
                    gear.Subtitle = $"{(category is null ? "Unknown type" : TitleCase(category))} · ID {id.Value} · ATK {attack?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · DEF {defence?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · Style {style?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"} · Visual Unknown";
                }
            }
        }

        if (matchedItems != allItems.Count || matchedItems != 1178)
        {
            warnings.Add($"The embedded item index matched {matchedItems} rows to {allItems.Count} workspace item names; expected 1,178. Unmatched records keep Unknown fields.");
        }

        var namesByItemId = recordsByItemId.ToDictionary(pair => pair.Key, pair => pair.Value.Name);
        var booksByRecipe = new Dictionary<int, List<RecipeBookPlacement>>();
        var bookLinkCount = 0;
        if (itemRoot.TryGetProperty("recipe_books", out var books) && books.ValueKind == JsonValueKind.Array)
        {
            foreach (var book in books.EnumerateArray())
            {
                var bookId = ParseInt(GetString(book, "book"));
                var file = GetString(book, "file") ?? "Unknown";
                var map = ParseInt(GetString(book, "map")) ?? -1;
                var caseNumber = ParseInt(GetString(book, "case")) ?? -1;
                if (bookId is null || !book.TryGetProperty("recipes", out var recipeIds) || recipeIds.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var recipeIdElement in recipeIds.EnumerateArray())
                {
                    if (!recipeIdElement.TryGetInt32(out var recipeId)) continue;
                    if (!booksByRecipe.TryGetValue(recipeId, out var placements))
                    {
                        placements = new List<RecipeBookPlacement>();
                        booksByRecipe[recipeId] = placements;
                    }

                    placements.Add(new RecipeBookPlacement(bookId.Value, file, map, caseNumber, recipeId));
                    bookLinkCount++;
                }
            }
        }

        var recipeCount = 0;
        if (itemRoot.TryGetProperty("recipes", out var recipes) && recipes.ValueKind == JsonValueKind.Array)
        {
            foreach (var recipe in recipes.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var number = ParseInt(GetString(recipe, "number"));
                var resultId = ParseInt(GetString(recipe, "result"));
                if (number is null || resultId is null) continue;
                var ingredients = new List<RecipeIngredient>();
                if (recipe.TryGetProperty("ingredients", out var ingredientRows) && ingredientRows.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ingredient in ingredientRows.EnumerateArray())
                    {
                        if (ingredient.ValueKind != JsonValueKind.Array || ingredient.GetArrayLength() < 2) continue;
                        var ingredientId = ingredient[0].TryGetInt32(out var parsedId) ? parsedId : -1;
                        var quantity = ingredient[1].TryGetInt32(out var parsedQuantity) ? parsedQuantity : 0;
                        if (ingredientId < 0) continue;
                        ingredients.Add(new RecipeIngredient(ingredientId,
                            namesByItemId.GetValueOrDefault(ingredientId, $"Unknown item ID {ingredientId}"), quantity));
                    }
                }

                var booksForRecipe = booksByRecipe.GetValueOrDefault(number.Value) ?? new List<RecipeBookPlacement>();
                var successRange = recipe.TryGetProperty("success_range", out var range) && range.ValueKind == JsonValueKind.Object
                    ? range
                    : default;
                var success = ParseInt(GetString(recipe, "success")) ?? 0;
                var successMin = successRange.ValueKind == JsonValueKind.Object
                    ? ParseInt(GetString(successRange, "min")) ?? success
                    : success;
                var successMax = successRange.ValueKind == JsonValueKind.Object
                    ? ParseInt(GetString(successRange, "max")) ?? success
                    : success;
                var successFixed = successRange.ValueKind != JsonValueKind.Object
                    || !successRange.TryGetProperty("fixed", out var fixedRange)
                    || fixedRange.ValueKind == JsonValueKind.True;
                var recipeRecord = new ItemRecipeRecord(
                    number.Value,
                    resultId.Value,
                    namesByItemId.GetValueOrDefault(resultId.Value, $"Unknown item ID {resultId.Value}"),
                    success,
                    successMin,
                    successMax,
                    successFixed,
                    ingredients,
                    booksForRecipe);
                if (recordsByItemId.TryGetValue(resultId.Value, out var resultRecord))
                {
                    resultRecord.RecipesMade.Add(recipeRecord);
                }

                foreach (var ingredientId in ingredients.Select(ingredient => ingredient.ItemId).Distinct())
                {
                    if (recordsByItemId.TryGetValue(ingredientId, out var ingredientRecord))
                    {
                        ingredientRecord.RecipesUsed.Add(recipeRecord);
                    }
                }

                recipeCount++;
            }
        }

        var recipesByNumber = allItems
            .SelectMany(record => record.RecipesMade.Concat(record.RecipesUsed))
            .DistinctBy(recipe => recipe.Number)
            .ToDictionary(recipe => recipe.Number);
        var shopSlotCount = 0;
        foreach (var item in allItems)
        {
            item.RecipesMade.Clear();
            item.RecipesUsed.Clear();
            item.RecipeBookPlacements.Clear();
            item.ShopPlacements.Clear();
        }

        foreach (var gear in equipment)
        {
            gear.RecipesMade.Clear();
            gear.RecipesUsed.Clear();
            gear.RecipeBookPlacements.Clear();
            gear.ShopPlacements.Clear();
        }

        if (itemRoot.TryGetProperty("items", out itemRows) && itemRows.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in itemRows.EnumerateArray())
            {
                var id = ParseInt(GetString(row, "id"));
                if (id is null || !recordsByItemId.TryGetValue(id.Value, out var item)) continue;

                if (row.TryGetProperty("recipes_made", out var made) && made.ValueKind == JsonValueKind.Array)
                {
                    foreach (var recipeId in made.EnumerateArray())
                        if (recipeId.TryGetInt32(out var parsed) && recipesByNumber.TryGetValue(parsed, out var recipe)) item.RecipesMade.Add(recipe);
                }
                if (row.TryGetProperty("recipes_used", out var used) && used.ValueKind == JsonValueKind.Array)
                {
                    foreach (var recipeId in used.EnumerateArray())
                        if (recipeId.TryGetInt32(out var parsed) && recipesByNumber.TryGetValue(parsed, out var recipe)) item.RecipesUsed.Add(recipe);
                }
                if (row.TryGetProperty("recipe_book_placements", out var itemBooks) && itemBooks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var placement in itemBooks.EnumerateArray())
                    {
                        var book = ParseInt(GetString(placement, "book"));
                        var recipe = ParseInt(GetString(placement, "recipe"));
                        if (book is null || recipe is null) continue;
                        item.RecipeBookPlacements.Add(new RecipeBookPlacement(
                            book.Value,
                            GetString(placement, "file") ?? "Unknown",
                            ParseInt(GetString(placement, "map")) ?? -1,
                            ParseInt(GetString(placement, "case")) ?? -1,
                            recipe.Value));
                    }
                }
                if (row.TryGetProperty("shop_placements", out var itemShops) && itemShops.ValueKind == JsonValueKind.Array)
                {
                    foreach (var placement in itemShops.EnumerateArray())
                    {
                        var shop = ParseInt(GetString(placement, "shop"));
                        var slot = ParseInt(GetString(placement, "slot"));
                        if (shop is null || slot is null) continue;
                        item.ShopPlacements.Add(new ShopItemPlacement(
                            shop.Value,
                            slot.Value,
                            ParseInt(GetString(placement, "rate")) ?? 0,
                            ParseInt(GetString(placement, "kind")) ?? 0));
                        shopSlotCount++;
                    }
                }

                if (equipmentByItemId.TryGetValue(id.Value, out var gear))
                {
                    gear.RecipesMade.AddRange(item.RecipesMade);
                    gear.RecipesUsed.AddRange(item.RecipesUsed);
                    gear.RecipeBookPlacements.AddRange(item.RecipeBookPlacements);
                    gear.ShopPlacements.AddRange(item.ShopPlacements);
                }
            }
        }

        if (matchedItems == 1178 && recipeCount != 470)
        {
            warnings.Add($"The embedded item index contains {recipeCount} recipe rows; expected 470.");
        }
        if (matchedItems == 1178 && bookLinkCount != 345)
        {
            warnings.Add($"The embedded item index contains {bookLinkCount} recipe-book placements; expected 345.");
        }
        if (matchedItems == 1178 && shopSlotCount != 559)
        {
            warnings.Add($"The embedded item index matched {shopSlotCount} shop slots to named items; expected 559.");
        }
    }

    private static int? NumericId(string id)
    {
        var separator = id.LastIndexOf(':');
        return separator >= 0 ? ParseInt(id[(separator + 1)..]) : null;
    }

    private static string TitleCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return char.ToUpperInvariant(value[0]) + value[1..];
    }

    private static bool TryValidateSemanticIndex(string workspaceRoot, string indexPath, out string problem)
    {
        problem = "";
        try
        {
            var folder = Path.GetDirectoryName(indexPath)!;
            var manifestPath = Path.Combine(folder, "semantic-index.manifest.json");
            if (!File.Exists(manifestPath))
            {
                problem = "The semantic index has no manifest, so named records are not admitted.";
                return false;
            }

            using var manifestDoc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var manifest = manifestDoc.RootElement;
            if (GetString(manifest, "Kind") != "dqix-semantic-index-manifest"
                || !manifest.TryGetProperty("SchemaVersion", out var manifestSchema)
                || manifestSchema.GetInt32() != 1)
            {
                problem = "The semantic index manifest uses an unsupported contract.";
                return false;
            }

            if (!string.Equals(GetString(manifest, "Status"), "complete", StringComparison.OrdinalIgnoreCase))
            {
                problem = "The semantic index manifest is incomplete; named records were not admitted.";
                return false;
            }

            var checkpointPath = Path.Combine(workspaceRoot, "checkpoint", "viewer-checkpoint.json");
            if (!File.Exists(checkpointPath))
            {
                problem = "The workspace has no checkpoint ROM hash, so the semantic index freshness cannot be checked.";
                return false;
            }

            using var checkpointDoc = JsonDocument.Parse(File.ReadAllText(checkpointPath));
            var checkpointRom = GetString(checkpointDoc.RootElement, "RomSHA256");
            var manifestRom = GetString(manifest, "RomSHA256");
            if (string.IsNullOrWhiteSpace(checkpointRom)
                || !string.Equals(checkpointRom, manifestRom, StringComparison.OrdinalIgnoreCase))
            {
                problem = "The semantic index ROM hash does not match this workspace; named records were not admitted.";
                return false;
            }

            if (!manifest.TryGetProperty("Output", out var output)
                || !string.Equals(GetString(output, "Path"), "semantic-index.json", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(GetString(output, "SHA256"))
                || !output.TryGetProperty("Bytes", out var bytesElement)
                || !bytesElement.TryGetInt64(out var expectedBytes))
            {
                problem = "The semantic index manifest has no valid output identity.";
                return false;
            }

            var info = new FileInfo(indexPath);
            if (info.Length != expectedBytes)
            {
                problem = "The semantic index size does not match its manifest; named records were not admitted.";
                return false;
            }

            using var stream = File.OpenRead(indexPath);
            var actualHash = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(actualHash, GetString(output, "SHA256"), StringComparison.OrdinalIgnoreCase))
            {
                problem = "The semantic index hash does not match its manifest; named records were not admitted.";
                return false;
            }

            using var indexStream = File.OpenRead(indexPath);
            using var indexDoc = JsonDocument.Parse(indexStream);
            var index = indexDoc.RootElement;
            if (GetString(index, "Kind") != "dqix-semantic-index"
                || !index.TryGetProperty("SchemaVersion", out var indexSchema)
                || indexSchema.GetInt32() != 1
                || !string.Equals(GetString(index, "RomSHA256"), checkpointRom, StringComparison.OrdinalIgnoreCase))
            {
                problem = "The semantic index header does not match the verified workspace contract.";
                return false;
            }

            problem = "Verified semantic index contract loaded.";
            return true;
        }
        catch (Exception ex)
        {
            problem = $"The semantic index contract could not be checked: {ex.Message}";
            return false;
        }
    }

    private static int AddMonsterDataFields(JsonElement entity, List<DetailRow> statistics)
    {
        if (!entity.TryGetProperty("MonsterData", out var monsterData)
            || monsterData.ValueKind != JsonValueKind.Object
            || !monsterData.TryGetProperty("Fields", out var fields)
            || fields.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        var count = 0;
        foreach (var (key, label) in MonsterDataFieldOrder)
        {
            if (!fields.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var state = GetString(field, "State") ?? "State not recorded";
            var unit = GetString(field, "Unit");
            var value = field.TryGetProperty("Value", out var rawValue) ? FormatMonsterFieldValue(key, rawValue) : "Value not recorded";
            var displayValue = GetString(field, "DisplayValue");
            if (!string.IsNullOrWhiteSpace(displayValue))
            {
                value += $" ({displayValue})";
            }
            if (!string.IsNullOrWhiteSpace(unit) && key != "localizedNames")
            {
                value += $" {unit}";
            }

            var source = "Source not recorded";
            var offset = "";
            if (field.TryGetProperty("Provenance", out var provenance) && provenance.ValueKind == JsonValueKind.Object)
            {
                source = GetString(provenance, "SourceTable") ?? source;
                offset = GetString(provenance, "Offset") ?? "";
            }

            statistics.Add(new DetailRow($"{label} · {state}", value + $" · {source}" + (string.IsNullOrWhiteSpace(offset) ? "" : $" {offset}")));
            count++;
        }

        return count;
    }

    private static List<StatisticGroup> BuildMonsterStatisticsGroups(JsonElement entity, JsonElement metadata)
    {
        var groups = new List<StatisticGroup>();
        JsonElement fields = default;
        var hasFields = entity.TryGetProperty("MonsterData", out var monsterData)
            && monsterData.ValueKind == JsonValueKind.Object
            && monsterData.TryGetProperty("Fields", out fields)
            && fields.ValueKind == JsonValueKind.Object;

        StatisticRow Field(string key, string label)
        {
            if (!hasFields || !fields.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.Object)
                return UnknownStatistic(label, "MonsterData.Fields." + key + " is not recorded.");

            var state = GetString(field, "State") ?? "Unknown";
            var unit = key switch
            {
                "internalMonsterId" or "bestiaryNumber" or "localizedNames" or "modelCode" => "-",
                "maxHp" => "HP",
                "maxMp" => "MP",
                "experience" => "XP",
                "extraActions" => "actions/turn",
                "commonDrop" or "rareDrop" => "item ID / chance step",
                "actionNumbers" => "numeric action IDs",
                _ => GetString(field, "Unit") ?? "-"
            };
            var source = "Unknown (not recorded in semantic index)";
            var offset = "Unknown (not recorded in semantic index)";
            var note = "";
            if (field.TryGetProperty("Provenance", out var provenance) && provenance.ValueKind == JsonValueKind.Object)
            {
                source = GetString(provenance, "SourceTable") ?? source;
                offset = GetString(provenance, "Offset") ?? offset;
                note = GetString(provenance, "Note") ?? "";
            }

            var value = field.TryGetProperty("Value", out var rawValue) ? FormatMonsterFieldValue(key, rawValue) : "Unknown";
            if (key == "bestiaryNumber" && rawValue.ValueKind == JsonValueKind.Number && rawValue.TryGetInt32(out var bestiary) && bestiary == 0)
            {
                value = "Unknown";
                state = "Unknown";
                note = "Stored zero is the semantic index sentinel for an unknown bestiary number.";
            }
            else if (!state.Equals("Verified", StringComparison.OrdinalIgnoreCase)
                && !state.Equals("Corroborated", StringComparison.OrdinalIgnoreCase))
            {
                value = "Unknown";
            }

            return new StatisticRow(label, value, unit, state, source, offset, note);
        }

        StatisticRow MetadataRow(JsonElement owner, string property, string label, string unit, string source, string offset, string status, string note = "")
        {
            if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(property, out var raw) || raw.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                return UnknownStatistic(label, $"{property} is not recorded in the semantic index.", source, offset);
            var value = raw.ValueKind == JsonValueKind.String ? raw.GetString() ?? "Unknown" : raw.ToString();
            if (raw.ValueKind == JsonValueKind.Number && raw.TryGetDecimal(out var numeric))
                value = numeric.ToString("N0", CultureInfo.InvariantCulture);
            if (!status.Equals("Verified", StringComparison.OrdinalIgnoreCase)
                && !status.Equals("Corroborated", StringComparison.OrdinalIgnoreCase))
                value = "Unknown";
            return new StatisticRow(label, value, unit, status, source, offset, note);
        }

        var modelResource = FindMonsterResource(entity, "model");
        var modelSource = modelResource.Source;
        var modelStatus = modelResource.Status;
        var modelNote = modelResource.Note;
        const string monsterDataSource = "UNPACKED/data/data/prm/mon_data.gp2!mon_data_en.nat";
        var identityRows = new List<StatisticRow>
        {
            Field("internalMonsterId", "Internal monster ID"),
            Field("bestiaryNumber", "Bestiary number"),
            Field("localizedNames", "Localized names"),
            MetadataRow(metadata, "Level", "Level", "levels", monsterDataSource, "Unknown (semantic index does not retain this field offset)", "Verified"),
            MetadataRow(metadata, "Family", "Family code", "-", monsterDataSource, "Unknown (semantic index does not retain this field offset)", "Verified"),
            MetadataRow(metadata, "Metal", "Metal body", "-", monsterDataSource, "Unknown (semantic index does not retain this field offset)", "Verified"),
            Field("modelCode", "Shared model group"),
            MetadataRow(metadata, "VariantCount", "Variant record count", "records", "Verified semantic-index relationships", "-", "Verified",
                "Count follows the stored bestiary-number grouping, including zero-sentinel groups where present.")
        };
        groups.Add(new StatisticGroup("Counts and identity", "Record identifiers and localized-name coverage from the verified monster index.", identityRows));

        var combatKeys = MonsterDataFieldOrder.Where(field => field.Key is "maxHp" or "maxMp" or "attack" or "defence" or "agility" or "experience" or "gold" or "elementResistances" or "plainAttackResistance" or "ailmentResistances" or "commonDrop" or "rareDrop" or "extraActions" or "actionNumbers");
        groups.Add(new StatisticGroup("Combat", "Battle values and action data from the monster gameplay records.", combatKeys.Select(field => Field(field.Key, field.Label)).ToList()));

        var geometry = metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("Geometry", out var geometryElement)
            ? geometryElement
            : default;
        var geometryRows = new List<StatisticRow>
        {
            Field("modelCode", "Model code"),
            MetadataRow(geometry, "VertexCount", "Vertices", "vertices", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "PolygonCount", "Polygons", "polygons", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "TriangleCount", "Triangles", "triangles", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "QuadCount", "Quads", "quads", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(metadata, "RenderingSupport", "Rendering support", "-", modelSource, "Unknown (not recorded)", "Unknown"),
            MetadataRow(metadata, "ExportSupport", "Export support", "-", modelSource, "Unknown (not recorded)", "Unknown")
        };
        groups.Add(new StatisticGroup("Geometry", "Decoded mesh totals from the exact linked model member.", geometryRows));

        var materialRows = new List<StatisticRow>
        {
            MetadataRow(metadata, "TextureCount", "Texture entries", "textures", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "MaterialCount", "Materials", "materials", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "BoundTextureCount", "Bound textures", "textures", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote),
            MetadataRow(geometry, "Tex0Present", "Embedded TEX0", "-", modelSource, "Unknown (model byte offset not recorded)", modelStatus, modelNote)
        };
        groups.Add(new StatisticGroup("Materials and textures", "Material and embedded texture counts decoded from the linked model.", materialRows));

        var animationResource = FindMonsterResource(entity, "animation");
        var animationKinds = metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("AnimationKinds", out var kinds)
            ? kinds
            : default;
        var animationRows = new List<StatisticRow>
        {
            MetadataRow(metadata, "AnimationCount", "Animation resources", "clips", animationResource.Source, "Unknown (animation byte offset not recorded)", animationResource.Status, animationResource.Note),
            MetadataRow(animationKinds, "BCA0", "Joint animation (BCA0)", "files", animationResource.Source, "Unknown (animation byte offset not recorded)", animationResource.Status, animationResource.Note),
            MetadataRow(animationKinds, "BTA0", "Texture animation (BTA0)", "files", animationResource.Source, "Unknown (animation byte offset not recorded)", animationResource.Status, animationResource.Note),
            MetadataRow(animationKinds, "BMA0", "Material animation (BMA0)", "files", animationResource.Source, "Unknown (animation byte offset not recorded)", animationResource.Status, animationResource.Note),
            MetadataRow(animationKinds, "BCFG", "Animation config (BCFG)", "files", animationResource.Source, "Unknown (animation byte offset not recorded)", animationResource.Status, animationResource.Note)
        };
        groups.Add(new StatisticGroup("Animation", "Animation package counts and kinds linked to the monster model.", animationRows));

        var fileRows = new List<StatisticRow>();
        foreach (var role in new[] { "model-package", "model", "gameplay-record" })
        {
            var resource = FindMonsterResource(entity, role);
            fileRows.Add(new StatisticRow(role, resource.Path.Length == 0 ? "Unknown" : resource.Path, "-", resource.Status, resource.Source, resource.Offset, resource.Note));
        }
        groups.Add(new StatisticGroup("File layout", "Exact semantic-index members and source containers; offsets appear only when recorded.", fileRows));
        return groups;
    }

    private static StatisticRow UnknownStatistic(string label, string note, string source = "Unknown (not recorded in semantic index)", string offset = "Unknown (not recorded in semantic index)")
        => new(label, "Unknown", "-", "Unknown", source, offset, note);

    private static (string Path, string Source, string Offset, string Status, string Note) FindMonsterResource(JsonElement entity, string role)
    {
        if (entity.ValueKind != JsonValueKind.Object || !entity.TryGetProperty("Resources", out var resources) || resources.ValueKind != JsonValueKind.Array)
            return ("", "Unknown (not recorded in semantic index)", "Unknown (not recorded in semantic index)", "Unknown", "No resource list is recorded.");

        foreach (var resource in resources.EnumerateArray())
        {
            if (!string.Equals(GetString(resource, "Role"), role, StringComparison.OrdinalIgnoreCase)) continue;
            var evidence = resource.TryGetProperty("Evidence", out var evidenceElement) && evidenceElement.ValueKind == JsonValueKind.Object ? evidenceElement : default;
            var record = GetString(evidence, "Record") ?? "";
            var offset = Regex.Match(record, @"(?:^|;)offset=([^;]+)", RegexOptions.IgnoreCase);
            var confidence = GetString(resource, "Confidence") ?? "Unknown";
            var status = confidence.Equals("verified", StringComparison.OrdinalIgnoreCase)
                ? "Verified"
                : confidence.Equals("corroborated", StringComparison.OrdinalIgnoreCase)
                    ? "Corroborated"
                    : confidence.Equals("inferred", StringComparison.OrdinalIgnoreCase) ? "Inferred"
                    : confidence.Equals("missing", StringComparison.OrdinalIgnoreCase) ? "Missing"
                    : confidence.Equals("unsupported", StringComparison.OrdinalIgnoreCase) ? "Unsupported" : "Unknown";
            return (GetString(resource, "RelativePath") ?? "", GetString(evidence, "Source") ?? "Unknown (not recorded in semantic index)",
                offset.Success ? offset.Groups[1].Value : "Unknown (not recorded in semantic index)", status,
                string.Join("; ", new[] { record, GetString(evidence, "Note") }.Where(value => !string.IsNullOrWhiteSpace(value))));
        }

        return ("", "Unknown (not recorded in semantic index)", "Unknown (not recorded in semantic index)", "Unknown", $"No {role} resource is recorded.");
    }

    private static string FormatMonsterFieldValue(string key, JsonElement value)
    {
        if (key == "localizedNames" && value.ValueKind == JsonValueKind.Array)
        {
            var languages = value.EnumerateArray()
                .Select(item => GetString(item, "Language"))
                .Where(language => !string.IsNullOrWhiteSpace(language));
            return $"{value.GetArrayLength()} language entries ({string.Join(", ", languages)})";
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            return "[" + string.Join(", ", value.EnumerateArray().Select(item => item.ToString())) + "]";
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            return string.Join("; ", value.EnumerateObject().Select(property => $"{property.Name} {property.Value}"));
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString();
    }

    private static Dictionary<string, List<ResourceRecord>> LinkSemanticRecords(
        List<ResourceRecord> textures,
        SemanticLoadResult semantic,
        List<ResourceRecord> inventory,
        string workspaceRoot,
        List<string> warnings)
    {
        var references = new Dictionary<string, List<ResourceRecord>>(StringComparer.OrdinalIgnoreCase);
        var nativeModelThumbnails = LoadNativeModelThumbnails(workspaceRoot, warnings);

        var spriteMap = new Dictionary<string, List<ResourceRecord>>(StringComparer.OrdinalIgnoreCase);
        var monsterMap = new Dictionary<string, List<ResourceRecord>>(StringComparer.OrdinalIgnoreCase);
        foreach (var texture in textures)
        {
            if (string.IsNullOrWhiteSpace(texture.Source))
            {
                continue;
            }

            var normalizedSource = texture.Source.Replace('\\', '/');
            var lastSegment = normalizedSource[(normalizedSource.LastIndexOfAny(new[] { '/', '>' }) + 1)..].Trim();
            if (lastSegment.EndsWith(".spr", StringComparison.OrdinalIgnoreCase))
            {
                var spriteBase = lastSegment[..^4].Trim();
                if (!string.IsNullOrEmpty(spriteBase))
                {
                    AddToList(spriteMap, spriteBase, texture);
                }
            }

            foreach (Match match in MonsterGroupPattern.Matches(normalizedSource))
            {
                var group = match.Groups[1].Value;
                if (!string.IsNullOrEmpty(group))
                {
                    AddToList(monsterMap, group, texture);
                }
            }
        }

        foreach (var monster in semantic.Monsters)
        {
            var code = monster.SharedModelGroup;
            if (!string.IsNullOrWhiteSpace(code)
                && monsterMap.TryGetValue(code, out var hits)
                && hits.Count > 0)
            {
                var ordered = OrderTextures(hits);
                var best = ordered[0];
                monster.RelatedTextures.AddRange(ordered);
                monster.ThumbnailPath = best.ThumbnailPath;
                monster.PreviewPath = best.PreviewPath ?? best.ThumbnailPath;
                monster.Width = best.Width;
                monster.Height = best.Height;
                monster.PreviewNote = $"Cached source texture part ({best.Name}"
                    + (best.Width is > 0 && best.Height is > 0 ? $", {best.Width}×{best.Height}" : "")
                    + ") from the existing texture library; used only when a verified 3D model thumbnail is unavailable.";

                foreach (var texture in ordered)
                {
                    AddToList(references, texture.Id, monster);
                }
            }

            if (TryResolveNativeModelThumbnail(monster, inventory, nativeModelThumbnails, out var modelThumbnail))
            {
                monster.ThumbnailPath = modelThumbnail;
                monster.PreviewPath = modelThumbnail;
                monster.Width = 256;
                monster.Height = 256;
                monster.PreviewNote = "Cached 3D model thumbnail from VIEWER_USER_DATA/thumbnail-master-v1.";
            }
        }

        var iconTargets = new List<ResourceRecord>();
        iconTargets.AddRange(semantic.Equipment);
        iconTargets.AddRange(semantic.Items);
        foreach (var entity in iconTargets)
        {
            if (!semantic.IconHints.TryGetValue(entity, out var iconPath) || string.IsNullOrWhiteSpace(iconPath))
            {
                iconPath = FindIconRelationPath(entity);
            }

            var iconBase = ExtractFileBase(iconPath);
            List<ResourceRecord> ordered;
            if (!string.IsNullOrEmpty(iconBase) && spriteMap.TryGetValue(iconBase, out var parts) && parts.Count > 0)
            {
                ordered = OrderIconParts(parts);
            }
            else
            {
                // An ItemIcon may name the cached texture image directly; match that exact
                // workspace path or asset ID when no sprite-bank part shares its file base.
                var normalizedIcon = NormalizeRelative(iconPath);
                var direct = textures.FirstOrDefault(texture =>
                    string.Equals(NormalizeRelative(texture.PreviewPath), normalizedIcon, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(NormalizeRelative(texture.ThumbnailPath), normalizedIcon, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(texture.Id, "texture:" + iconBase, StringComparison.OrdinalIgnoreCase));
                if (direct is null)
                {
                    continue;
                }

                ordered = new List<ResourceRecord> { direct };
            }

            var best = ordered[0];
            entity.RelatedTextures.AddRange(ordered);
            entity.ThumbnailPath = best.ThumbnailPath;
            entity.PreviewPath = best.PreviewPath ?? best.ThumbnailPath;
            entity.Width = best.Width;
            entity.Height = best.Height;
            entity.PreviewNote = $"Cached icon sprite part ({best.Name}"
                + (best.Width is > 0 && best.Height is > 0 ? $", {best.Width}×{best.Height}" : "")
                + ") from the existing thumbnail cache. Composed icon preview awaits the shared resource contract.";
            if (TryComputeCompositeSize(ordered, out var compositeWidth, out var compositeHeight, out var compositeParts))
            {
                entity.Width = compositeWidth;
                entity.Height = compositeHeight;
                entity.IsComposedPreview = true;
                entity.PreviewNote = $"Composed from {compositeParts} cached icon sprite parts ({iconBase}.spr) at their cached offsets. The UI composites existing cache images; native icon assembly and the GPU viewport await the shared contract.";
            }
            foreach (var part in ordered)
            {
                AddToList(references, part.Id, entity);
            }
        }

        return references;
    }

    private static Dictionary<string, List<CachedModelThumbnail>> LoadNativeModelThumbnails(
        string workspaceRoot,
        List<string> warnings)
    {
        var result = new Dictionary<string, List<CachedModelThumbnail>>(StringComparer.OrdinalIgnoreCase);
        var cacheRoot = Path.Combine(workspaceRoot, "VIEWER_USER_DATA", "thumbnail-master-v1");
        var indexPath = Path.Combine(cacheRoot, "index-v1.json");
        if (!File.Exists(indexPath))
        {
            return result;
        }

        try
        {
            using var stream = File.OpenRead(indexPath);
            using var document = JsonDocument.Parse(stream);
            if (!document.RootElement.TryGetProperty("Entries", out var entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                warnings.Add("VIEWER_USER_DATA/thumbnail-master-v1/index-v1.json has no Entries array.");
                return result;
            }

            foreach (var entry in entries.EnumerateArray())
            {
                var nativeHash = GetString(entry, "NativeSha256");
                var relative = NormalizeRelative(GetString(entry, "File"));
                var generator = GetString(entry, "Generator");
                var pngHash = GetString(entry, "PngSha256");
                var poseFingerprint = GetString(entry, "PoseFingerprint") ?? "";
                var renderFingerprint = GetString(entry, "RenderFingerprint") ?? "";
                var visible = entry.TryGetProperty("Visible", out var visibleElement)
                    && visibleElement.ValueKind == JsonValueKind.True;
                if (!visible
                    || (generator != "Native" && generator != "Converter")
                    || !IsSha256(nativeHash)
                    || !IsSha256(pngHash)
                    || string.IsNullOrWhiteSpace(relative))
                {
                    continue;
                }

                var fullPath = Path.GetFullPath(Path.Combine(cacheRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
                var fullRoot = Path.GetFullPath(cacheRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!result.TryGetValue(nativeHash!, out var matches))
                {
                    matches = new List<CachedModelThumbnail>();
                    result.Add(nativeHash!, matches);
                }

                matches.Add(new CachedModelThumbnail(relative, fullPath, pngHash!, generator, poseFingerprint, renderFingerprint));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            warnings.Add("VIEWER_USER_DATA/thumbnail-master-v1/index-v1.json could not be read: " + ex.Message);
        }

        return result;
    }

    private static bool TryResolveNativeModelThumbnail(
        ResourceRecord monster,
        List<ResourceRecord> inventory,
        Dictionary<string, List<CachedModelThumbnail>> thumbnailsByNativeHash,
        out string thumbnailPath)
    {
        thumbnailPath = "";
        var modelRelations = monster.Relations
            .Where(relation => string.Equals(relation.Role, "model", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (modelRelations.Length != 1 || string.IsNullOrWhiteSpace(modelRelations[0].RelativePath))
        {
            return false;
        }

        var modelHashes = inventory
            .Where(record => string.Equals(record.Signature, "BMD0", StringComparison.OrdinalIgnoreCase)
                && string.Equals(record.Extension, ".nsbmd", StringComparison.OrdinalIgnoreCase)
                && ModelResourceMatchesInventorySource(modelRelations[0].RelativePath, record.Source))
            .Select(record => record.SourceSha256)
            .Where(IsSha256)
            .Select(hash => hash!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (modelHashes.Length != 1 || !thumbnailsByNativeHash.TryGetValue(modelHashes[0], out var candidates))
        {
            return false;
        }

        var preferredGenerator = candidates.Any(candidate => candidate.Generator == "Native") ? "Native" : "Converter";
        var preferred = candidates.Where(candidate => candidate.Generator == preferredGenerator).ToArray();
        if (preferred.Length == 0)
        {
            return false;
        }

        // A model hash may have masters from several raster/pose recipes in the same workspace.
        // Prefer the exact current monster master contract before treating different historical
        // PNGs as ambiguous. This keeps the regenerated Stand/transparent master authoritative.
        var currentPose = new DqixThumbnailPoseChoice
        {
            ClipPolicy = "stand-else-idle",
            FramePolicy = "first-frame"
        }.CanonicalText();
        var currentRender = DqixThumbnailRenderOptions.CanonicalMaster().CanonicalText();
        var canonical = preferred.Where(candidate =>
                string.Equals(candidate.PoseFingerprint, currentPose, StringComparison.Ordinal)
                && string.Equals(candidate.RenderFingerprint, currentRender, StringComparison.Ordinal))
            .ToArray();
        if (canonical.Length > 0)
        {
            preferred = canonical;
        }

        if (preferred.Select(candidate => candidate.PngSha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
        {
            return false;
        }

        foreach (var selected in preferred.OrderBy(candidate => candidate.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(selected.FullPath))
            {
                continue;
            }

            try
            {
                using var file = File.OpenRead(selected.FullPath);
                var actualHash = Convert.ToHexString(SHA256.HashData(file));
                if (!string.Equals(actualHash, selected.PngSha256, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                thumbnailPath = "VIEWER_USER_DATA/thumbnail-master-v1/" + selected.RelativePath;
                return true;
            }
            catch (IOException)
            {
                // A missing or locked cache image leaves the existing texture fallback available.
            }
            catch (UnauthorizedAccessException)
            {
                // A cache access failure must not prevent the catalog or its fallback from loading.
            }
        }

        return false;
    }

    private static bool ModelResourceMatchesInventorySource(string modelResourcePath, string? inventorySource)
    {
        if (string.IsNullOrWhiteSpace(inventorySource))
        {
            return false;
        }

        var normalizedResource = modelResourcePath.Replace('\\', '/');
        const string unpackedDataPrefix = "UNPACKED/data/";
        if (normalizedResource.StartsWith(unpackedDataPrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalizedResource = normalizedResource[unpackedDataPrefix.Length..];
        }

        var requiredTokens = normalizedResource.Split('!', StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeArchiveToken)
            .Where(token => token.Length > 0)
            .ToArray();
        var sourceTokens = inventorySource.Split('>', StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeArchiveToken)
            .Where(token => token.Length > 0)
            .ToArray();
        if (requiredTokens.Length == 0 || sourceTokens.Length == 0)
        {
            return false;
        }

        var sourceIndex = 0;
        foreach (var required in requiredTokens)
        {
            while (sourceIndex < sourceTokens.Length
                && !string.Equals(sourceTokens[sourceIndex], required, StringComparison.OrdinalIgnoreCase))
            {
                sourceIndex++;
            }

            if (sourceIndex >= sourceTokens.Length)
            {
                return false;
            }

            sourceIndex++;
        }

        return true;
    }

    private static string NormalizeArchiveToken(string value)
    {
        return value.Replace('\\', '/').Trim().TrimEnd('/');
    }

    private static bool IsSha256(string? value)
    {
        return value is { Length: 64 } && value.All(Uri.IsHexDigit);
    }

    private static InventoryLoadResult LoadInventory(string root, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var path = Path.Combine(root, "TEXTURE_EXPORT", "files.csv");
        var records = new List<ResourceRecord>();
        var warnings = new List<string>();
        if (!File.Exists(path))
        {
            warnings.Add("TEXTURE_EXPORT/files.csv is not present in this workspace. Inventory categories are empty.");
            return new InventoryLoadResult(records, warnings, 0);
        }

        using var reader = new CsvReader(path);
        var header = reader.ReadRow();
        if (header is null)
        {
            warnings.Add("TEXTURE_EXPORT/files.csv is empty.");
            return new InventoryLoadResult(records, warnings, 0);
        }

        var index = BuildIndex(header);
        var rowNumber = 0;
        while (reader.ReadRow() is { } row)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rowNumber++;
            var sourceId = Field(row, index, "Id");
            var source = Field(row, index, "Source");
            var fullPath = Field(row, index, "Path");
            var extension = Field(row, index, "Extension").ToLowerInvariant();
            if (string.IsNullOrEmpty(extension) && !string.IsNullOrEmpty(fullPath))
            {
                extension = System.IO.Path.GetExtension(fullPath).ToLowerInvariant();
            }

            var name = ExtractFileNameFromSource(source, fullPath, sourceId, rowNumber);
            var bytes = ParseLong(Field(row, index, "Bytes"));
            var status = Field(row, index, "Status");
            var (type, typeLabel, unavailable) = ClassifyInventory(extension, source);
            var size = FormatSize(bytes);
            var subtitleParts = new List<string>();
            if (!string.IsNullOrEmpty(extension))
            {
                subtitleParts.Add(extension);
            }

            if (!string.IsNullOrEmpty(size))
            {
                subtitleParts.Add(size);
            }

            if (!string.IsNullOrEmpty(status))
            {
                subtitleParts.Add(status);
            }

            var record = new ResourceRecord
            {
                Id = $"file:{sourceId}#{rowNumber}",
                Name = name,
                CategoryId = "all",
                CategoryLabel = "All files",
                TypeLabel = typeLabel,
                Type = type,
                Subtitle = string.Join(" · ", subtitleParts),
                Source = source,
                SourcePath = fullPath,
                OriginalId = sourceId,
                ParentId = Field(row, index, "Parent"),
                Extension = extension,
                Status = status,
                Signature = Field(row, index, "Signature"),
                SourceSha256 = Field(row, index, "SHA256"),
                ByteSize = bytes,
                RawCategory = extension.TrimStart('.'),
                AssetKind = extension.TrimStart('.'),
                UnavailableMessage = unavailable
            };
            records.Add(record);
        }

        watch.Stop();
        return new InventoryLoadResult(records, warnings, Math.Round(watch.Elapsed.TotalMilliseconds, 1));
    }

    private static FontLoadResult LoadFonts(string root, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var path = Path.Combine(root, "FONT_MASK_LIBRARY", "manifest.json");
        var records = new List<ResourceRecord>();
        var warnings = new List<string>();
        if (!File.Exists(path))
        {
            warnings.Add("FONT_MASK_LIBRARY/manifest.json is not present in this workspace. Fonts are empty.");
            return new FontLoadResult(records, warnings, 0);
        }

        try
        {
            using var stream = File.OpenRead(path);
            using var doc = JsonDocument.Parse(stream);
            if (!doc.RootElement.TryGetProperty("Entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
            {
                warnings.Add("FONT_MASK_LIBRARY/manifest.json has no Entries array.");
                return new FontLoadResult(records, warnings, 0);
            }

            foreach (var entry in entries.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = GetString(entry, "Id");
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var bank = GetString(entry, "Bank") ?? "";
                var rawKey = GetString(entry, "RawKeyHex") ?? "";
                var label = GetString(entry, "Label") ?? "Font glyph";
                var png = NormalizeRelative(GetString(entry, "Png"));
                var metadataOnly = entry.TryGetProperty("MetadataOnly", out var metadataOnlyElement) && metadataOnlyElement.ValueKind == JsonValueKind.True;
                var meaning = entry.TryGetProperty("Meaning", out var meaningElement) && meaningElement.ValueKind == JsonValueKind.Object ? meaningElement : default;
                var meaningStatus = GetString(meaning, "Status");
                var meaningDescription = GetString(meaning, "Description");
                var width = ParseInt(GetString(entry, "Width"));
                var height = ParseInt(GetString(entry, "Height"));
                var indexValue = GetString(entry, "Index");
                var relative = string.IsNullOrEmpty(png) ? null : "FONT_MASK_LIBRARY/" + png;
                var stats = new List<DetailRow>();
                AddStat(stats, "Bank", bank);
                AddStat(stats, "Raw key", rawKey);
                AddStat(stats, "Glyph index", indexValue);
                AddStat(stats, "Meaning status", meaningStatus);
                AddStat(stats, "Meaning", meaningDescription);
                AddStat(stats, "Metadata only", metadataOnly ? "Yes" : "No");
                AddStat(stats, "Mask image", string.IsNullOrEmpty(png) ? "None" : png);

                records.Add(new ResourceRecord
                {
                    Id = "font:" + id,
                    Name = string.IsNullOrEmpty(rawKey) ? $"{bank} · glyph {indexValue}" : $"{bank} · {rawKey}",
                    CategoryId = "fonts",
                    CategoryLabel = "Fonts",
                    TypeLabel = "Font glyph",
                    Type = ResourceType.Font,
                    Subtitle = $"{label} · mask {width ?? 0}×{height ?? 0}",
                    ThumbnailPath = relative,
                    PreviewPath = relative,
                    PreviewNote = "Font glyph occupancy mask from FONT_MASK_LIBRARY. The mask does not show game colors.",
                    Source = "FONT_MASK_LIBRARY/manifest.json",
                    SourcePath = relative,
                    OriginalId = id,
                    RawCategory = "fonts",
                    AssetKind = meaningStatus ?? "font-glyph",
                    Tags = label,
                    Status = metadataOnly ? "metadata-only" : "mask ready",
                    Width = width,
                    Height = height,
                    Statistics = stats,
                    UnavailableMessage = metadataOnly ? "This glyph is metadata-only in FONT_MASK_LIBRARY; no mask image exists." : null
                });
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            warnings.Add("FONT_MASK_LIBRARY/manifest.json could not be read: " + ex.Message);
        }

        watch.Stop();
        return new FontLoadResult(records, warnings, Math.Round(watch.Elapsed.TotalMilliseconds, 1));
    }

    private static Dictionary<string, CategoryData> BuildCategories(
        TextureLoadResult textures,
        SemanticLoadResult semantic,
        InventoryLoadResult inventory,
        FontLoadResult fonts)
    {
        var categories = new Dictionary<string, CategoryData>(StringComparer.OrdinalIgnoreCase);

        void Add(string id, string title, string subtitle, IEnumerable<ResourceRecord> records, string emptyMessage = "")
        {
            categories[id] = new CategoryData
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                Records = records as List<ResourceRecord> ?? records.ToList(),
                EmptyMessage = emptyMessage
            };
        }

        Add("monsters", "Monsters", "Named monsters from the semantic index. Previews use mapped cached texture parts.",
            semantic.Monsters, "No named monsters are present in this workspace. Texture-only monster sheets are under Textures.");
        Add("characters", "Characters", "Character source textures from the existing texture library.",
            textures.Records.Where(r => string.Equals(r.RawCategory, "Characters", StringComparison.OrdinalIgnoreCase)));
        Add("equipment", "Equipment", "Verified attack and defence. Style is Unknown; visual effect is item-specific and unlisted items remain Unknown.",
            semantic.Equipment, "No equipment entities are present in this workspace.");
        var recipes = semantic.Items.SelectMany(record => record.RecipesMade).DistinctBy(recipe => recipe.Number).ToList();
        var bookLinks = recipes.Sum(recipe => recipe.Books.Count);
        var shopSlots = semantic.Items.Sum(record => record.ShopPlacements.Count);
        Add("items", "Items", $"{semantic.Items.Count:N0} named rows · {recipes.Count:N0} recipes · {bookLinks:N0} recipe-book placements · {shopSlots:N0} shop slots. Equipment appears here too.",
            semantic.Items, "No named item records are present in this workspace.");
        Add("maps", "Maps", "Area files from the universal inventory with the existing interactive map scene view.",
            inventory.Records.Where(r => r.Extension == ".amdj"), "No .amdj area files are present in this workspace.");
        Add("skills", "Skills", "Skill records are not present in the canonical semantic index.",
            Array.Empty<ResourceRecord>(), "Skills are not in the index yet. No skill rows are available in this prepared workspace.");
        Add("effects", "Effects", "Effect and skill textures from the existing texture library.",
            textures.Records.Where(r => string.Equals(r.RawCategory, "Effects", StringComparison.OrdinalIgnoreCase)));

        Add("models", "Models", "Model files from the universal inventory. GPU preview integration is pending.",
            inventory.Records.Where(r => r.Extension == ".nsbmd"), "No .nsbmd models are present in this workspace.");
        Add("animations", "Animations", "Animation files from the universal inventory.",
            inventory.Records.Where(r => r.Extension is ".nsbca" or ".nsbta" or ".nsbma" or ".nsbtp"),
            "No animation files are present in this workspace.");
        Add("textures", "Textures", "Canonical textures from the existing texture library with cached thumbnails.",
            textures.Records, "No texture library entries are present in this workspace.");
        Add("sprites", "Sprites", "Sprite sheets from the universal inventory.",
            inventory.Records.Where(r => r.Extension == ".spr"), "No .spr sprite sheets are present in this workspace.");
        Add("audio", "Audio", "Sound archives and descriptors from the universal inventory.",
            inventory.Records.Where(r => IsAudio(r.Extension, r.Source)), "No audio resources are present in this workspace.");
        Add("movies", "Movies", "Movie files from the universal inventory.",
            inventory.Records.Where(r => r.Extension == ".mods"), "No .mods movie files are present in this workspace.");
        Add("fonts", "Fonts", "Font glyph occupancy masks from FONT_MASK_LIBRARY. Masks are not game colors.",
            fonts.Records, "No font mask entries are present in this workspace.");
        Add("text", "Text", "Text and name tables from the universal inventory.",
            inventory.Records.Where(r => r.Extension == ".nat"), "No .nat text tables are present in this workspace.");
        Add("scripts", "Scripts", "Script records are not present in the canonical semantic index.",
            Array.Empty<ResourceRecord>(), "Scripts are not in the index yet. No script rows are available in this prepared workspace.");
        Add("datatables", "Data tables", "Data table files from the universal inventory.",
            inventory.Records.Where(r => r.Extension == ".dat"), "No .dat data tables are present in this workspace.");
        Add("all", "All files", "Every row in the universal inventory.",
            inventory.Records, "No inventory files are present in this workspace.");

        Add("favorites", "Favorites", "Resources marked as favorites in this workspace.",
            Array.Empty<ResourceRecord>(), "No favorites yet. Select a resource and press Ctrl+D or use the star button.");
        Add("recent", "Recent", "Recently opened resources.",
            Array.Empty<ResourceRecord>(), "No recent resources yet. Select a resource to add it here.");
        categories["settings"] = new CategoryData
        {
            Id = "settings",
            Title = "Settings",
            Subtitle = "Preferences stored on this computer.",
            EmptyMessage = "Preferences apply to the whole workspace."
        };

        return categories;
    }

    private static bool IsAudio(string? extension, string? source)
    {
        if (extension is ".sdat" or ".sadl" or ".sseq" or ".swav" or ".swar" or ".sbnk" or ".strm")
        {
            return true;
        }

        return !string.IsNullOrEmpty(source)
            && source.Replace('\\', '/').Contains("data/sound/", StringComparison.OrdinalIgnoreCase);
    }

    private static (ResourceType Type, string TypeLabel, string UnavailableMessage) ClassifyInventory(string extension, string? source)
    {
        return extension switch
        {
            ".amdj" => (ResourceType.Map, "Map", "Map previews need the GPU map viewport contract. This area is indexed from the existing inventory."),
            ".nsbmd" => (ResourceType.InventoryFile, "Model", "Model previews need the GPU viewport contract. This model is indexed from the existing inventory."),
            ".nsbca" or ".nsbta" or ".nsbma" or ".nsbtp" => (ResourceType.InventoryFile, "Animation", "Animation playback needs the shared animation state contract. This clip is indexed from the existing inventory."),
            ".spr" => (ResourceType.InventoryFile, "Sprite", "Sprite previews are connected through the texture library. This sprite sheet is indexed from the inventory."),
            ".sdat" or ".sadl" or ".sseq" or ".swav" or ".swar" or ".sbnk" or ".strm" => (ResourceType.InventoryFile, "Audio", "Audio playback is not connected in this shell."),
            ".mods" => (ResourceType.InventoryFile, "Movie", "Movie playback is not connected in this shell."),
            ".nat" => (ResourceType.InventoryFile, "Text table", "Text contents need the portable text reader contract."),
            ".dat" => (ResourceType.InventoryFile, "Data table", "Data-table previews need the portable table reader contract."),
            _ => (ResourceType.InventoryFile, string.IsNullOrEmpty(extension) ? "File" : extension.TrimStart('.').ToUpperInvariant() + " file",
                "No preview is connected for this resource family yet.")
        };
    }

    private static List<ResourceRecord> OrderTextures(List<ResourceRecord> hits)
    {
        return hits
            .OrderByDescending(r => (r.Width ?? 0) * (r.Height ?? 0))
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool TryComputeCompositeSize(List<ResourceRecord> parts, out int width, out int height, out int usedParts)
    {
        width = 0; height = 0; usedParts = 0;
        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part.Layout)) return false;
            var frame = LayoutFramePattern.Match(part.Layout);
            if (frame.Success && frame.Groups[1].Value != "0") continue;
            var offset = LayoutOffsetPattern.Match(part.Layout);
            if (!offset.Success || part.Width is not > 0 || part.Height is not > 0) return false;
            var x = int.Parse(offset.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var y = int.Parse(offset.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            width = Math.Max(width, x + part.Width.Value);
            height = Math.Max(height, y + part.Height.Value);
            usedParts++;
        }
        return usedParts > 1 && width is > 0 and <= 512 && height is > 0 and <= 512;
    }

    private static List<ResourceRecord> OrderIconParts(List<ResourceRecord> parts)
    {
        return parts
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? ExtractEnglishName(JsonElement names)
    {
        if (names.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? fallback = null;
        foreach (var item in names.EnumerateArray())
        {
            var name = GetString(item, "Name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var language = GetString(item, "Language");
            if (string.Equals(language, "en", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }

            fallback ??= name;
        }

        return fallback;
    }

    private static string? ExtractItemIconPath(JsonElement metadata)
    {
        if (metadata.ValueKind != JsonValueKind.Object
            || !metadata.TryGetProperty("ItemIcon", out var icon)
            || icon.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return GetString(icon, "RelativePath") ?? GetString(icon, "Member");
    }

    private static string? FindIconRelationPath(ResourceRecord record)
    {
        return record.Relations.FirstOrDefault(r => r.Role.Equals("icon", StringComparison.OrdinalIgnoreCase))?.RelativePath;
    }

    private static string? ExtractMonsterGroupFromRelations(IEnumerable<ResourceRelation> relations)
    {
        foreach (var relation in relations)
        {
            if (relation.Role.Contains("model", StringComparison.OrdinalIgnoreCase))
            {
                var match = EnemyGroupPattern.Match(relation.RelativePath);
                if (match.Success)
                {
                    return match.Groups[1].Value;
                }
            }
        }

        return null;
    }

    private static string ExtractFileBase(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        var normalized = path.Replace('\\', '/');
        var last = normalized[(normalized.LastIndexOf('/') + 1)..];
        var dot = last.LastIndexOf('.');
        return dot > 0 ? last[..dot] : last;
    }

    private static void AddItemStatistics(List<DetailRow> stats, JsonElement metadata, string displayCategory, string? itemId)
    {
        AddStat(stats, "Category", displayCategory);
        AddStat(stats, "Item ID", itemId);
        AddStat(stats, "Attack", GetString(metadata, "Attack"));
        AddStat(stats, "Defence", GetString(metadata, "Defense"));
        AddStat(stats, "Magical might", GetString(metadata, "MagicalMight"));
        AddStat(stats, "Magical mending", GetString(metadata, "MagicalMending"));
        AddStat(stats, "Max HP", GetString(metadata, "MaxHp"));
        AddStat(stats, "Max MP", GetString(metadata, "MaxMp"));
        AddStat(stats, "Agility", GetString(metadata, "Agility"));
        AddStat(stats, "Deftness", GetString(metadata, "Deftness"));
        AddStat(stats, "Block chance", GetString(metadata, "BlockChanceTenthPercent"));
        AddStat(stats, "Evasion", GetString(metadata, "EvasionTenthPercent"));
        AddStat(stats, "Critical", GetString(metadata, "CriticalTenthPercent"));
        AddStat(stats, "Price", GetString(metadata, "Price"));
    }

    private static void AddStat(List<DetailRow> stats, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            stats.Add(new DetailRow(label, value));
        }
    }

    private static string? GetBoolLabel(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
        {
            return value.GetBoolean() ? "Yes" : "No";
        }

        return value.ValueKind == JsonValueKind.Null ? null : value.ToString();
    }

    private static string? GetString(JsonElement parent, string name)
    {
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.GetRawText()
        };
    }

    private static string FriendlyTextureCategory(string raw)
    {
        return raw switch
        {
            "Items_Equipment" => "Items and equipment",
            "Unclassified" => "Unclassified",
            _ => raw
        };
    }

    private static string FriendlyItemCategory(string? raw)
    {
        return raw?.ToLowerInvariant() switch
        {
            "head" => "Head",
            "body" => "Body",
            "gloves" => "Gloves",
            "legwear" => "Legwear",
            "footwear" => "Footwear",
            "accessory" => "Accessory",
            "weapon" => "Weapon",
            "shield" => "Shield",
            "tool" or "tools" => "Tools",
            null or "" => "Item",
            _ => char.ToUpperInvariant(raw![0]) + raw[1..]
        };
    }

    private static string ExtractFileNameFromSource(string source, string fullPath, string id, int rowNumber)
    {
        var value = source;
        if (!string.IsNullOrEmpty(value))
        {
            var arrow = value.LastIndexOf('>');
            if (arrow >= 0)
            {
                value = value[(arrow + 1)..].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(fullPath))
        {
            value = fullPath;
        }

        if (!string.IsNullOrWhiteSpace(value))
        {
            var normalized = value.Replace('\\', '/');
            var last = normalized[(normalized.LastIndexOf('/') + 1)..].Trim();
            if (!string.IsNullOrWhiteSpace(last))
            {
                return last;
            }
        }

        return string.IsNullOrWhiteSpace(id) ? $"file-{rowNumber}" : id;
    }

    private static Dictionary<string, int> BuildIndex(string[] header)
    {
        var index = new Dictionary<string, int>(header.Length, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Length; i++)
        {
            var key = header[i].Trim().TrimStart('\uFEFF');
            if (!index.ContainsKey(key))
            {
                index[key] = i;
            }
        }

        return index;
    }

    private static string Field(string[] row, Dictionary<string, int> index, string name)
    {
        return index.TryGetValue(name, out var i) && i < row.Length ? row[i].Trim() : "";
    }

    private static int? ParseInt(string? value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null;
    }

    private static long? ParseLong(string? value)
    {
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null;
    }

    private static string FormatSize(long? bytes)
    {
        if (bytes is null)
        {
            return "";
        }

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

    private static string NormalizeRelative(string? value)
    {
        return (value ?? "").Replace('\\', '/').Trim().TrimStart('/');
    }

    private static void AddToList<T>(Dictionary<string, List<T>> map, string key, T value)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<T>();
            map[key] = list;
        }

        list.Add(value);
    }

    private sealed record TextureLoadResult(List<ResourceRecord> Records, List<string> Warnings, double Milliseconds);
    private sealed record SemanticLoadResult(
        List<ResourceRecord> Monsters,
        List<ResourceRecord> Equipment,
        List<ResourceRecord> Items,
        Dictionary<ResourceRecord, string> IconHints,
        List<string> Warnings,
        double Milliseconds);
    private sealed record InventoryLoadResult(List<ResourceRecord> Records, List<string> Warnings, double Milliseconds);
    private sealed record FontLoadResult(List<ResourceRecord> Records, List<string> Warnings, double Milliseconds);
    private sealed record CachedModelThumbnail(
        string RelativePath,
        string FullPath,
        string PngSha256,
        string Generator,
        string PoseFingerprint,
        string RenderFingerprint);
}
