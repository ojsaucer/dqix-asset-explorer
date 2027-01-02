using System.Diagnostics;
using System.Globalization;
using System.Management.Automation;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DqixAvalonia;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;
using SkiaSharp;

namespace DqixAvaloniaHeadless;

internal static class Program
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Dictionary<string, int> Counts = new(StringComparer.Ordinal);
    private static readonly List<string> GroupOrder = new()
    {
        "startup", "monsters", "equipment", "items", "missingResource", "unsupportedResource", "texturePreview", "cleanClose"
    };

    private static int _total;
    private static string _workspace = "";
    private static JsonElement _expectedRoot;

    public static int Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var root = FindRepoRoot();
        var temp = Path.Combine(Path.GetTempPath(), "dqix-avalonia-headless-" + Guid.NewGuid().ToString("N")[..12]);
        var exitCode = 0;
        try
        {
            Directory.CreateDirectory(temp);
            _workspace = Path.Combine(temp, "workspace");
            GenerateWorkspace(Path.Combine(root, "tests", "synthetic-workspace", "New-DqixSyntheticWorkspace.ps1"), _workspace);
            _expectedRoot = LoadJson(Path.Combine(_workspace, "synthetic-expected.json")).RootElement.Clone();

            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia()
                .WithInterFont()
                .SetupWithoutStarting();

            Exception? failure = null;
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await RunUiTestsAsync(Path.Combine(temp, "preferences.json"));
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    Dispatcher.UIThread.ExitAllFrames();
                }
            });
            Dispatcher.UIThread.MainLoop(CancellationToken.None);
            if (failure is not null) throw new InvalidOperationException("UI test failed.", failure);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FATAL|" + error);
            exitCode = 1;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
        }
        return exitCode;
    }

    private static async Task RunUiTestsAsync(string preferencesPath)
    {
        var expected = _expectedRoot.GetProperty("Expectations");
        var expectedEntities = expected.GetProperty("Entities");
        var expectedMonsters = expected.GetProperty("Monsters");
        var expectedEquipment = expected.GetProperty("Equipment");
        var expectedItems = expected.GetProperty("Items");
        var expectedTextures = expected.GetProperty("Textures");
        var expectedInventoryCount = expected.GetProperty("Files").EnumerateArray()
            .Count(file =>
            {
                var path = file.GetProperty("Path").GetString() ?? "";
                return path.StartsWith("UNPACKED/", StringComparison.Ordinal)
                    || path.StartsWith("TEXTURE_LIBRARY/textures/", StringComparison.Ordinal)
                    || path.StartsWith("TEXTURE_LIBRARY/thumbnails/", StringComparison.Ordinal);
            });
        var expectedMonsterCount = expectedEntities.GetProperty("Monsters").GetInt32();
        var expectedEquipmentCount = expectedEntities.GetProperty("Equipment").GetInt32();
        var expectedItemCount = expectedEntities.GetProperty("Items").GetInt32();
        var expectedTextureCount = expectedTextures.GetArrayLength();
        // The portable catalog summary counts named Monsters plus Items rows; equipment is its own category.
        var expectedNamedEntities = expectedEntities.GetProperty("Monsters").GetInt32() + expectedEntities.GetProperty("Items").GetInt32();

        var startup = PortableAppStartup.Create(new[]
        {
            "--workspace", _workspace,
            "--preferences", preferencesPath
        });
        var window = startup.Window;
        var thumbnails = startup.Thumbnails;
        window.Width = 1280;
        window.Height = 760;
        window.Show();

        var vm = window.DataContext as MainWindowViewModel ?? throw new InvalidDataException("Main window has no view model.");
        await WaitUntilAsync(() => vm.ShowWorkspaceContent && !vm.IsLoading && vm.Title == "Monsters" && vm.BrowserItems.Count == expectedMonsterCount,
            "workspace load and initial Monsters page");
        var catalogBadge = vm.WorkspaceChipDetail;

        // ----- startup -----
        Assert("startup", "noLoadError", !vm.HasLoadError && vm.ShowWorkspaceContent, "error=" + (vm.LoadError ?? "none"));
        var startupTexts = VisibleTexts(window);
        Assert("startup", "monstersTitleVisible", startupTexts.Contains("Monsters") && startupTexts.Contains($"{expectedMonsterCount} resources"),
            "title=Monsters;count=" + expectedMonsterCount + " resources");
        Assert("startup", "preparedWorkspaceBadge", catalogBadge == "Prepared workspace" && vm.WorkspaceRoot == _workspace,
            "badge=" + catalogBadge);

        vm.ShowSettingsCommand.Execute(null);
        await WaitUntilAsync(() => vm.ShowSettingsView && vm.SettingsRows.Count > 0, "Settings view");
        Pump();
        var settingsBlocks = VisibleBlocks(window);
        var settingsTexts = settingsBlocks.Select(block => block.Text ?? "").ToHashSet(StringComparer.Ordinal);
        var expectedCatalogRow = $"{expectedTextureCount:N0} textures · {expectedNamedEntities:N0} named entities · {expectedInventoryCount:N0} inventory files · 0 font masks";
        Assert("startup", "settingsHeadingVisible", settingsTexts.Contains("Settings"), "heading=Settings");
        Assert("startup", "verifiedIndexCatalogRow", settingsTexts.Contains("Catalog loaded") && settingsTexts.Contains(expectedCatalogRow),
            "expected=" + expectedCatalogRow + ";actual=" + (vm.SettingsRows.FirstOrDefault(row => row.Label == "Catalog loaded")?.Value ?? "none"));
        Assert("startup", "verifiedIndexSourceRow",
            settingsTexts.Contains("Catalog source files")
            && vm.SettingsRows.Any(row => row.Label == "Catalog source files"
                && row.Value.Contains("SEMANTIC_INDEX/semantic-index.json", StringComparison.Ordinal)),
            "source=SEMANTIC_INDEX/semantic-index.json");
        var warnings = vm.SettingsRows.Where(row => row.Label == "Workspace warning").Select(row => row.Value).ToList();
        var semanticWarnings = warnings.Where(warning =>
            warning.Contains("semantic index", StringComparison.OrdinalIgnoreCase)
            || warning.Contains("named records", StringComparison.OrdinalIgnoreCase)
            || warning.Contains("not admitted", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert("startup", "verifiedIndexNoWarning", semanticWarnings.Count == 0, "warnings=" + string.Join("|", warnings));
        Assert("startup", "catalogSummaryCounts", vm.CatalogSummary == $"{expectedTextureCount:N0} textures · {expectedNamedEntities:N0} named entities · {expectedInventoryCount:N0} files",
            "summary=" + vm.CatalogSummary);
        var startupFrame = Capture(window);
        Assert("startup", "renderedFrame", startupFrame.Width > 0 && startupFrame.Height > 0 && NonBackgroundFraction(startupFrame) > 0.05,
            $"frame={startupFrame.Width}x{startupFrame.Height};nonBackground={NonBackgroundFraction(startupFrame):F2}");

        // ----- monsters -----
        vm.SelectNavCommand.Execute("monsters");
        await WaitUntilAsync(() => vm.Title == "Monsters" && !vm.IsBrowserBusy && vm.BrowserItems.Count == expectedMonsterCount, "Monsters page");
        Pump();
        var expectedMonsterIds = expectedMonsters.EnumerateArray()
            .Select(entity => entity.GetProperty("EntityId").GetString() ?? "")
            .OrderBy(id => id, StringComparer.Ordinal).ToList();
        var actualMonsterIds = vm.BrowserItems.Select(item => item.Record.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        Assert("monsters", "exactBrowserIds", actualMonsterIds.SequenceEqual(expectedMonsterIds), string.Join(",", actualMonsterIds));
        var cardNames = GetMonsterCardNames(window);
        var expectedMonsterNames = expectedMonsters.EnumerateArray()
            .Select(entity => DisplayName(entity.GetProperty("Name").GetString() ?? ""))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
        Assert("monsters", "exactRenderedCards", cardNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).SequenceEqual(expectedMonsterNames),
            string.Join("|", cardNames));
        foreach (var expectedMonster in expectedMonsters.EnumerateArray())
        {
            var id = expectedMonster.GetProperty("EntityId").GetString() ?? "";
            var name = expectedMonster.GetProperty("Name").GetString() ?? "";
            var card = FindMonsterCard(window, DisplayName(name));
            if (card is null) Assert("monsters", "card_" + id, false, "missing card " + DisplayName(name));
            card!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(() => vm.SelectedAsset?.Record.Id == id, "select monster " + id);
            await SelectTabAsync(window, vm, TabKind.Statistics, () => vm.SelectedAsset?.Record.Id == id && vm.TabSections.Count > 0);
            Pump();
            Assert("monsters", "selected_" + id, vm.SelectedAsset?.Record.Id == id && VisibleTexts(window).Contains(name),
                "name=" + name);
            var statisticPairs = GetVisibleStatisticPairs(window);
            foreach (var (label, expectedField, suffix) in MonsterStatisticFields)
            {
                var expectedValue = expectedMonster.GetProperty(expectedField).GetInt32().ToString(CultureInfo.InvariantCulture) + " " + suffix;
                var found = statisticPairs.Any(pair => pair.Label == label && pair.Value == expectedValue);
                Assert("monsters", $"stat_{id}_{expectedField}", found, $"{label}={expectedValue}");
            }
        }
        var monsterFrame = Capture(window);
        Assert("monsters", "statisticsRendered", monsterFrame.Width > 0 && NonBackgroundFraction(monsterFrame) > 0.05,
            $"frame={monsterFrame.Width}x{monsterFrame.Height};nonBackground={NonBackgroundFraction(monsterFrame):F2}");

        // ----- equipment and items -----
        await CheckEntityCategoryAsync(window, vm, "equipment", "Equipment", expectedEquipment, "equipment");
        await CheckEntityCategoryAsync(window, vm, "items", "Items", expectedItems, "items");

        // ----- missing and unsupported monster resources -----
        await CheckUnresolvedMonsterAsync(window, vm, expectedMonsters, "monster:0005", "Synth Phantom", "missing", "Missing",
            "UNPACKED/models/synth_absent.nsbmd", "Missing resource case", "missingResource");
        await CheckUnresolvedMonsterAsync(window, vm, expectedMonsters, "monster:0006", "Synth Cipher", "unsupported", "Unsupported",
            "UNPACKED/unsupported/synth_cipher.bin", "Unsupported resource case", "unsupportedResource");

        // ----- texture preview -----
        vm.SelectNavCommand.Execute("textures");
        await WaitUntilAsync(() => vm.Title == "Textures" && !vm.IsBrowserBusy && vm.BrowserItems.Count == expectedTextureCount, "Textures page");
        var expectedTexture = expectedTextures.EnumerateArray().First();
        var textureAssetId = expectedTexture.GetProperty("AssetId").GetString() ?? "";
        var textureRecordId = "texture:" + textureAssetId;
        var textureItem = vm.BrowserItems.FirstOrDefault(item => item.Record.Id == textureRecordId);
        if (textureItem is null)
        {
            Assert("texturePreview", "textureItemPresent", false, textureRecordId);
        }
        else
        {
            await vm.UpdateSelectionAsync(textureItem, new[] { textureItem });
            await WaitUntilAsync(() => vm.SelectedAsset?.Record.Id == textureRecordId && vm.PreviewState == PreviewLoadState.Ready && vm.PreviewBitmap is not null,
                "texture preview ready");
            Pump();
            Assert("texturePreview", "previewReady", vm.PreviewState == PreviewLoadState.Ready && vm.PreviewBitmap is not null,
                "state=" + vm.PreviewState);
            var expectedWidth = expectedTexture.GetProperty("Width").GetInt32();
            var expectedHeight = expectedTexture.GetProperty("Height").GetInt32();
            Assert("texturePreview", "bitmapDimensions",
                vm.PreviewBitmap!.PixelSize.Width == expectedWidth && vm.PreviewBitmap.PixelSize.Height == expectedHeight,
                $"bitmap={vm.PreviewBitmap.PixelSize.Width}x{vm.PreviewBitmap.PixelSize.Height}");
            var dimensionsLabel = $"{expectedWidth} × {expectedHeight}";
            Assert("texturePreview", "dimensionsLabelVisible",
                vm.SelectedAsset?.Record.DimensionsLabel == dimensionsLabel
                && VisibleTexts(window).Contains("TEXTURE · " + dimensionsLabel),
                "label=TEXTURE · " + dimensionsLabel);
            var stage = window.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(border => AutomationProperties.GetAutomationId(border) == "PreviewStage");
            var previewImage = stage?.GetVisualDescendants().OfType<Image>()
                .FirstOrDefault(image => image.Source is not null && image.IsEffectivelyVisible);
            Assert("texturePreview", "previewStageAndImageVisible",
                stage is not null && stage.IsEffectivelyVisible && stage.Bounds.Width > 0 && stage.Bounds.Height > 0
                && previewImage is not null && previewImage.Bounds.Width > 0 && previewImage.Bounds.Height > 0,
                stage is null ? "stage=null" : $"stage={stage.Bounds.Width:F0}x{stage.Bounds.Height:F0};image={(previewImage is null ? "null" : $"{previewImage.Bounds.Width:F0}x{previewImage.Bounds.Height:F0}")}");
            using var frame = Capture(window);
            var sourcePath = Path.Combine(_workspace, "TEXTURE_LIBRARY", expectedTexture.GetProperty("Path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
            using var source = SKBitmap.Decode(sourcePath) ?? throw new InvalidDataException("Generated texture PNG did not decode: " + sourcePath);
            var sourceColors = new HashSet<string>(StringComparer.Ordinal);
            for (var y = 0; y < source.Height; y++)
                for (var x = 0; x < source.Width; x++)
                {
                    var color = source.GetPixel(x, y);
                    if (color.Alpha > 0) sourceColors.Add($"{color.Red},{color.Green},{color.Blue}");
                }
            var matchedPercent = previewImage is null ? 0 : RenderedImageMatchPercent(frame, window, previewImage, sourceColors);
            Assert("texturePreview", "renderedPixelsMatchSource", matchedPercent >= 20.0,
                $"sourceColors={sourceColors.Count};matched={matchedPercent:F1}%");

            // ----- clean close -----
            var host = Field(window, "_monsterWorkflowHost") as MonsterWorkflowNativeHost;
            var hostPresentBeforeClose = host is not null;
            var thumbnailGate = SemaphoreCount(thumbnails, "_thumbnailGate");
            var previewGate = SemaphoreCount(thumbnails, "_previewGate");
            await WaitUntilAsync(() => SemaphoreCount(thumbnails, "_thumbnailGate") == 4 && SemaphoreCount(thumbnails, "_previewGate") == 2,
                "thumbnail workers idle before close");
            window.Close();
            Pump();
            await Task.Delay(100);
            Pump();

            Assert("cleanClose", "noVisibleWindow", !window.IsVisible,
                "visible=" + window.IsVisible);
            Assert("cleanClose", "previewHostDisposedAndTimerStopped",
                hostPresentBeforeClose && ReadBool(host, "_disposed")
                && Field(host, "_playbackTimer") is DispatcherTimer timer && !timer.IsEnabled,
                $"host={hostPresentBeforeClose};disposed={(hostPresentBeforeClose && ReadBool(host, "_disposed"))}");
            var container = window.FindControl<Panel>("ModelWorkflowContainer");
            Assert("cleanClose", "previewHostRemoved",
                Field(window, "_monsterWorkflowHost") is null && container is not null && container.Children.Count == 0,
                "hostField=null;containerChildren=" + (container?.Children.Count ?? -1));
            thumbnails.Dispose();
            Assert("cleanClose", "thumbnailServiceDisposed",
                ReadBool(thumbnails, "_disposed")
                && (await thumbnails.LoadPreviewAsync("TEXTURE_LIBRARY/textures/Monsters/synth_blob_54354245cb31cccf.png", CancellationToken.None)).Status == ImageLoadStatus.Unavailable,
                "disposed=true;loadRejected=true");
            Assert("cleanClose", "noPendingThumbnailWorkers",
                thumbnailGate == 4 && previewGate == 2,
                $"thumbnailGate={thumbnailGate}/4;previewGate={previewGate}/2");
        }

        PrintSummary();
    }

    private static readonly (string Label, string Field, string Suffix)[] MonsterStatisticFields =
    {
        ("Max HP", "maxHp", "HP"),
        ("Max MP", "maxMp", "MP"),
        ("Attack", "attack", "stat"),
        ("Defence", "defence", "stat"),
        ("Agility", "agility", "stat"),
        ("Experience", "experience", "XP"),
        ("Gold", "gold", "gold")
    };

    private static async Task CheckEntityCategoryAsync(Window window, MainWindowViewModel vm, string category, string title,
        JsonElement expectedArray, string group)
    {
        vm.SelectNavCommand.Execute(category);
        await WaitUntilAsync(() => vm.Title == title && !vm.IsBrowserBusy && vm.BrowserItems.Count == expectedArray.GetArrayLength(), title + " page");
        Pump();
        var expectedIds = expectedArray.EnumerateArray()
            .Select(entity => entity.GetProperty("EntityId").GetString() ?? "")
            .OrderBy(id => id, StringComparer.Ordinal).ToList();
        var actualIds = vm.BrowserItems.Select(item => item.Record.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        Assert(group, "exactRows", actualIds.SequenceEqual(expectedIds), string.Join(",", actualIds));
        var visibleTexts = VisibleTexts(window);
        Assert(group, "titleAndCountVisible",
            visibleTexts.Contains(title) && visibleTexts.Contains($"{expectedArray.GetArrayLength()} resources"),
            $"title={title};count={expectedArray.GetArrayLength()} resources");

        foreach (var expected in expectedArray.EnumerateArray())
        {
            var id = expected.GetProperty("EntityId").GetString() ?? "";
            var name = expected.GetProperty("Name").GetString() ?? "";
            var displayName = DisplayName(name);
            var itemId = expected.GetProperty("ItemId").GetInt32();
            var itemCategory = expected.GetProperty("Category").GetString() ?? "";
            var item = vm.BrowserItems.FirstOrDefault(candidate => candidate.Record.Id == id);
            if (item is null)
            {
                Assert(group, "row_" + id, false, "missing row " + id);
                continue;
            }
            Assert(group, "row_" + id,
                item.DisplayName == displayName && item.Subtitle == $"{itemCategory} · ID {itemId}" && VisibleTexts(window).Contains(displayName),
                $"{displayName}|{item.Subtitle}");

            await vm.UpdateSelectionAsync(item, new[] { item });
            await WaitUntilAsync(() => vm.SelectedAsset?.Record.Id == id, "select " + id);
            await SelectTabAsync(window, vm, TabKind.Textures, () => vm.SelectedAsset?.Record.Id == id);
            Pump();
            var iconAssetId = expected.GetProperty("IconAssetId").GetString() ?? "";
            var expectedTextureId = "texture:" + iconAssetId;
            var linkedIds = item.Record.RelatedTextures.Select(record => record.Id).ToList();
            Assert(group, "iconLink_" + id, linkedIds.Contains(expectedTextureId), $"expected={expectedTextureId};actual={string.Join(",", linkedIds)}");
            var relatedButtons = window.GetVisualDescendants().OfType<Button>()
                .Where(button => button.Classes.Contains("related") && button.IsEffectivelyVisible).ToList();
            var relatedMatch = relatedButtons
                .Select(button => button.DataContext as AssetItemViewModel)
                .FirstOrDefault(related => related?.Id == expectedTextureId);
            Assert(group, "iconRow_" + id,
                relatedMatch is not null && relatedMatch.DisplayName == DisplayName(relatedMatch.Record.Name),
                relatedMatch is null ? "missing related row " + expectedTextureId : $"row={relatedMatch.DisplayName};id={relatedMatch.Id}");
        }
    }

    private static async Task CheckUnresolvedMonsterAsync(Window window, MainWindowViewModel vm, JsonElement expectedMonsters,
        string entityId, string name, string relationConfidence, string displayedStatus, string relativePath, string notePrefix, string group)
    {
        vm.SelectNavCommand.Execute("monsters");
        await WaitUntilAsync(() => vm.Title == "Monsters" && !vm.IsBrowserBusy && vm.BrowserItems.Count == expectedMonsters.GetArrayLength(), "Monsters page for " + entityId);
        Pump();
        var card = FindMonsterCard(window, DisplayName(name));
        if (card is null)
        {
            Assert(group, "cardVisible", false, "missing card " + DisplayName(name));
            return;
        }
        card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitUntilAsync(() => vm.SelectedAsset?.Record.Id == entityId, "select " + entityId);
        await SelectTabAsync(window, vm, TabKind.Statistics, () => vm.SelectedAsset?.Record.Id == entityId && vm.TabSections.Count > 0);
        Pump();
        var modelRelation = vm.SelectedAsset!.Record.Relations.FirstOrDefault(relation =>
            string.Equals(relation.Role, "model", StringComparison.OrdinalIgnoreCase));
        Assert(group, "relationConfidence", modelRelation is not null && modelRelation.Confidence == relationConfidence,
            "confidence=" + (modelRelation?.Confidence ?? "none"));

        var expander = window.GetVisualDescendants().OfType<Expander>()
            .Where(control => control.IsEffectivelyVisible)
            .FirstOrDefault(control =>
            {
                var headerTexts = control.GetVisualDescendants().OfType<TextBlock>()
                    .Where(block => block.IsEffectivelyVisible).Select(block => block.Text ?? "").ToList();
                return headerTexts.Contains("model") && headerTexts.Contains(relativePath);
            });
        if (expander is not null)
        {
            expander.IsExpanded = true;
            Pump();
        }
        var texts = VisibleBlocks(window).Select(block => block.Text ?? "").ToList();
        Assert(group, "unresolvedRowVisible",
            expander is not null && texts.Contains(relativePath) && texts.Contains("Status: " + displayedStatus),
            $"status=Status: {displayedStatus};path={relativePath}");
        Assert(group, "unresolvedNoteVisible", texts.Any(text => text.Contains(notePrefix, StringComparison.Ordinal)),
            "note=" + notePrefix);
        Assert(group, "noCrash",
            window.IsVisible && !vm.HasLoadError && !vm.IsLoading && vm.BrowserItems.Count == expectedMonsters.GetArrayLength()
            && vm.SelectedAsset?.Record.Id == entityId,
            "windowVisible=true;loadError=none");
    }

    private static async Task SelectTabAsync(Window window, MainWindowViewModel vm, TabKind kind, Func<bool> selected)
    {
        var tab = vm.Tabs.FirstOrDefault(candidate => candidate.Kind == kind);
        if (tab is null) throw new InvalidDataException($"Tab {kind} is not available for the selected asset.");
        vm.SelectTabCommand.Execute(tab);
        await WaitUntilAsync(() => vm.ActiveTab?.Kind == kind && selected(), "select tab " + kind);
        Pump();
    }

    private static List<(string Label, string Value)> GetVisibleStatisticPairs(Window window)
    {
        var pairs = new List<(string, string)>();
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>().Where(control => control.IsEffectivelyVisible))
        {
            var header = expander.Header as Control;
            var headerTexts = header?.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.IsEffectivelyVisible)
                .Select(block => block.Text ?? "").Where(text => text.Length > 0).ToList() ?? new List<string>();
            if (headerTexts.Count >= 2) pairs.Add((headerTexts[0], headerTexts[1]));
        }
        return pairs;
    }

    private static Button? FindMonsterCard(Window window, string displayName)
    {
        return window.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Classes.Contains("monsterGridCard") && button.IsEffectivelyVisible)
            .FirstOrDefault(button => string.Equals(AutomationProperties.GetName(button), displayName, StringComparison.Ordinal));
    }

    private static List<string> GetMonsterCardNames(Window window)
    {
        return window.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Classes.Contains("monsterGridCard") && button.IsEffectivelyVisible)
            .Select(button => AutomationProperties.GetName(button) ?? "")
            .Where(name => name.Length > 0)
            .ToList();
    }

    private static List<TextBlock> VisibleBlocks(Visual root)
    {
        return root.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(block.Text))
            .ToList();
    }

    private static HashSet<string> VisibleTexts(Visual root)
    {
        return VisibleBlocks(root).Select(block => block.Text ?? "").ToHashSet(StringComparer.Ordinal);
    }

    private static SKBitmap Capture(Window window)
    {
        Pump();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame() ?? throw new InvalidDataException("Avalonia.Headless returned no rendered frame.");
        using var buffer = new MemoryStream();
        frame.Save(buffer);
        buffer.Position = 0;
        return SKBitmap.Decode(buffer) ?? throw new InvalidDataException("Rendered frame could not be decoded as PNG.");
    }

    private static double NonBackgroundFraction(SKBitmap bitmap)
    {
        if (bitmap.Width == 0 || bitmap.Height == 0) return 0;
        var background = bitmap.GetPixel(0, 0);
        var changed = 0;
        var total = 0;
        for (var y = 0; y < bitmap.Height; y += 4)
            for (var x = 0; x < bitmap.Width; x += 4)
            {
                total++;
                var color = bitmap.GetPixel(x, y);
                if (Math.Abs(color.Red - background.Red) + Math.Abs(color.Green - background.Green) + Math.Abs(color.Blue - background.Blue) > 36) changed++;
            }
        return total == 0 ? 0 : (double)changed / total;
    }

    private static double RenderedImageMatchPercent(SKBitmap frame, Window window, Image image, HashSet<string> sourceColors)
    {
        var origin = image.TranslatePoint(new Point(0, 0), window) ?? new Point(0, 0);
        var scaleX = window.Bounds.Width > 0 ? frame.Width / window.Bounds.Width : 1.0;
        var scaleY = window.Bounds.Height > 0 ? frame.Height / window.Bounds.Height : 1.0;
        var left = (int)Math.Ceiling((origin.X + 2) * scaleX);
        var top = (int)Math.Ceiling((origin.Y + 2) * scaleY);
        var right = (int)Math.Floor((origin.X + image.Bounds.Width - 2) * scaleX);
        var bottom = (int)Math.Floor((origin.Y + image.Bounds.Height - 2) * scaleY);
        left = Math.Clamp(left, 0, frame.Width - 1);
        top = Math.Clamp(top, 0, frame.Height - 1);
        right = Math.Clamp(right, left, frame.Width - 1);
        bottom = Math.Clamp(bottom, top, frame.Height - 1);
        var matches = 0;
        var total = 0;
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                total++;
                var color = frame.GetPixel(x, y);
                if (sourceColors.Contains($"{color.Red},{color.Green},{color.Blue}")) matches++;
            }
        return total == 0 ? 0 : matches * 100.0 / total;
    }

    private static string DisplayName(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToUpper(name[0], CultureInfo.InvariantCulture) + name[1..];

    private static void GenerateWorkspace(string scriptPath, string outputPath)
    {
        using var shell = PowerShell.Create();
        // Set-ExecutionPolicy is a Windows-only cmdlet in PowerShell 7 and throws
        // PlatformNotSupportedException on Linux, where script policy is not enforced.
        var bypassPolicy = OperatingSystem.IsWindows()
            ? "Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force; "
            : "";
        shell.AddScript(bypassPolicy + ". $args[0] -OutputPath $args[1] -Seed 20270102 -Force")
            .AddArgument(scriptPath)
            .AddArgument(outputPath);
        shell.Invoke();
        if (shell.HadErrors || shell.Streams.Error.Count > 0)
        {
            var messages = string.Join(" | ", shell.Streams.Error.Select(error => error.ToString()));
            throw new InvalidDataException("Synthetic workspace generator failed: " + messages);
        }
        if (!File.Exists(Path.Combine(outputPath, "synthetic-expected.json")))
            throw new InvalidDataException("Synthetic workspace generator did not write synthetic-expected.json.");
    }

    private static JsonDocument LoadJson(string path) =>
        JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "src", "DqixAvalonia", "DqixAvalonia.csproj"))
                && File.Exists(Path.Combine(directory.FullName, "tests", "synthetic-workspace", "New-DqixSyntheticWorkspace.ps1")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Repository root was not found above " + AppContext.BaseDirectory);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string description, int timeoutMilliseconds = 30000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Timed out waiting for " + description + ".");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(15);
        }
        Pump();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Assert(string group, string name, bool condition, string detail)
    {
        _total++;
        Counts[group] = Counts.TryGetValue(group, out var count) ? count + 1 : 1;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + group + "." + name + "|" + detail);
        if (!condition) throw new InvalidOperationException($"Assertion failed: {group}.{name} ({detail})");
    }

    private static void PrintSummary()
    {
        foreach (var group in GroupOrder)
            Console.WriteLine($"ASSERTIONS|{group}|{Counts.GetValueOrDefault(group)}");
        Console.WriteLine($"TOTAL_ASSERTIONS|{_total}");
        Console.WriteLine("RESULT|PASS");
    }

    private static object? Field(object? instance, string name) =>
        instance?.GetType().GetField(name, Flags)?.GetValue(instance);

    private static bool ReadBool(object? instance, string name)
    {
        var value = instance?.GetType().GetField(name, Flags)?.GetValue(instance)
            ?? instance?.GetType().GetProperty(name, Flags)?.GetValue(instance);
        return value is bool boolean && boolean;
    }

    private static int SemaphoreCount(object instance, string fieldName)
    {
        return Field(instance, fieldName) is SemaphoreSlim gate ? gate.CurrentCount : -1;
    }
}
