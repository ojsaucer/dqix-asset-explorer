using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using DqixAvalonia;
using DqixAvalonia.Controls;
using Dqix.Working;
using DqixAvalonia.Views;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using System.Text;
using System.Globalization;
using Size = Avalonia.Size;

if (args.Length is < 2 or > 3) throw new ArgumentException("Usage: offscreen <prepared-workspace> <capture-folder> [files-only]");
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var workspace = Path.GetFullPath(args[0]);
var captureFolder = Path.GetFullPath(args[1]);
Directory.CreateDirectory(captureFolder);
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();

var semantic = DqixSemanticIndex.Load(workspace, "");
if (!semantic.IsLoaded) throw new InvalidDataException("Semantic index unavailable: " + semantic.StatusMessage);
var filesOnly = args.Length == 3 && StringComparer.OrdinalIgnoreCase.Equals(args[2], "files-only");
if (!filesOnly)
{
var refs = semantic.ByType("monster")
    .Select(entity => (entity, model: entity.FindResourceByRole("model")))
    .Where(pair => pair.model is not null && StringComparer.OrdinalIgnoreCase.Equals(pair.model.Confidence, "verified"))
    .Select(pair => (pair.entity, reference: DqixTextureInspectorModelRef.FromMemberPath(pair.entity.EntityId, pair.model!.RelativePath)))
    .ToArray();
if (refs.Length < 3) throw new InvalidDataException("Fewer than three verified monster model references are available.");

var inspector = new DqixTextureInspector(workspace);
var all = refs.Select(pair => pair.reference).ToArray();
var results = inspector.InspectMany(all, all);
var byId = refs.Select((pair, index) => (pair.entity, result: results[index])).ToArray();
var selected = new List<(DqixSemanticEntity entity, DqixTextureInspectorResult result)>();
var chosenRule = byId.FirstOrDefault(pair => pair.result.Bindings.Any(binding => binding.State == "Verified" && binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase)));
if (chosenRule.entity is not null) selected.Add(chosenRule);
var alpha = byId.FirstOrDefault(pair => pair.result.Textures.Any(texture => texture.FormatCode is 1 or 5 or 6 or 7));
if (alpha.entity is not null && selected.All(pair => pair.entity.EntityId != alpha.entity.EntityId)) selected.Add(alpha);
foreach (var preferred in new[] { "z045b", "z084b", "z045a", "z000a" })
{
    var pair = byId.FirstOrDefault(item => StringComparer.OrdinalIgnoreCase.Equals(item.entity.ModelCode, preferred));
    if (pair.entity is not null && selected.All(item => item.entity.EntityId != pair.entity.EntityId)) selected.Add(pair);
    if (selected.Count >= 3) break;
}
foreach (var pair in byId)
{
    if (selected.Count >= 3) break;
    if (selected.All(item => item.entity.EntityId != pair.entity.EntityId)) selected.Add(pair);
}
if (selected.Count < 3) throw new InvalidDataException("Could not select three distinct monster inspection results.");

var facts = new List<string>();
for (var i = 0; i < 3; i++)
{
    var pair = selected[i];
    var panel = new TextureInspectorPanel(workspace);
    panel.SetResult(pair.result);
    var offscreenRoot = new Window { Content = panel, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None };
    offscreenRoot.Position = new PixelPoint(-5000, -5000);
    offscreenRoot.Show();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    offscreenRoot.Measure(new Size(900, 566.6667));
    offscreenRoot.Arrange(new Rect(0, 0, 900, 566.6667));
    var path = Path.Combine(captureFolder, $"{pair.entity.ModelCode}-{pair.entity.EntityId.Replace(':', '-')}-textures.png");
    using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
    {
        target.Render(offscreenRoot);
        target.Save(path);
    }
    offscreenRoot.Close();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    using var pixels = SkiaSharp.SKBitmap.Decode(path) ?? throw new InvalidDataException("Offscreen capture did not decode: " + path);
    var background = pixels.GetPixel(0, 0);
    var changed = 0;
    for (var y = 0; y < pixels.Height; y += 2)
        for (var x = 0; x < pixels.Width; x += 2)
        {
            var color = pixels.GetPixel(x, y);
            if (Math.Abs(color.Red - background.Red) + Math.Abs(color.Green - background.Green) + Math.Abs(color.Blue - background.Blue) > 48) changed++;
        }
    var pixelPercent = changed * 4.0 / (pixels.Width * pixels.Height) * 100.0;
    if (pixels.Width != 1350 || pixels.Height != 850 || pixelPercent < 1.0)
        throw new InvalidDataException($"Offscreen panel gate failed for {pair.entity.ModelCode}: {pixels.Width}x{pixels.Height}, detailPixels={pixelPercent:F2}%");
    facts.Add($"{pair.entity.ModelCode}|{pair.entity.EntityId}|bindings={pair.result.MaterialBindingCount}|textures={pair.result.UniqueTextureMemberCount}|palettes={pair.result.UniquePaletteCount}|ruleChosen={pair.result.Bindings.Any(binding => binding.State == "Verified" && binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase))}|alphaFormat={pair.result.Textures.Any(texture => texture.FormatCode is 1 or 5 or 6 or 7)}|detailPixels={pixelPercent:F2}%|{path}");
}
var uvPair = byId.FirstOrDefault(pair => pair.result.UvTriangles.Count > 0 && pair.result.Textures.Any(texture => pair.result.UvTriangles.Any(uv => uv.TextureIdentity == texture.Identity)));
if (uvPair.entity is null) throw new InvalidDataException("No monster exposes service-provided per-triangle UV ranges.");
var uvTextureIdentity = uvPair.result.UvTriangles[0].TextureIdentity;
var uvPanel = new TextureInspectorPanel(workspace);
uvPanel.SetResult(uvPair.result);
uvPanel.SelectTextureByIdentity(uvTextureIdentity);
uvPanel.SetUvOverlayForProof(true, 4);
if (uvPanel.UvOutlineCount == 0) throw new InvalidDataException("UV overlay did not draw any selected texture triangle ranges.");
var uvPath = Path.Combine(captureFolder, $"{uvPair.entity.ModelCode}-uv-overlay-400.png");
var uvRoot = new Window { Content = uvPanel, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None, Position = new PixelPoint(-5000, -5000) };
uvRoot.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
uvRoot.Measure(new Size(900, 566.6667)); uvRoot.Arrange(new Rect(0, 0, 900, 566.6667));
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
{
    target.Render(uvRoot); target.Save(uvPath);
}
uvRoot.Close(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
facts.Add($"{uvPair.entity.ModelCode}|uvTexture={uvTextureIdentity}|triangles={uvPanel.UvOutlineCount}|zoom=400%|{uvPath}");
var sculpturePair = byId.FirstOrDefault(pair => StringComparer.OrdinalIgnoreCase.Equals(pair.entity.ModelCode, "z056c"));
if (sculpturePair.entity is null) throw new InvalidDataException("Aggrosculpture z056c is missing from the verified texture inspection inventory.");
var sculptureTexture = sculpturePair.result.Textures.FirstOrDefault(texture => StringComparer.OrdinalIgnoreCase.Equals(texture.Name, "z056c_01"));
if (sculptureTexture is null) throw new InvalidDataException("Aggrosculpture texture z056c_01 is absent from its verified inspection result.");
var sculptureTriangles = sculpturePair.result.UvTriangles.Where(triangle => StringComparer.Ordinal.Equals(triangle.TextureIdentity, sculptureTexture.Identity)).ToArray();
if (sculptureTriangles.Length == 0) throw new InvalidDataException("Aggrosculpture z056c_01 has no verified UV triangles.");
var expectedUvWidthAtOne = sculptureTriangles.Max(triangle => triangle.MaxU - triangle.MinU);
var sculptureUvPanel = new TextureInspectorPanel(workspace);
sculptureUvPanel.SetResult(sculpturePair.result);
sculptureUvPanel.SelectTextureByIdentity(sculptureTexture.Identity);
var sculptureUvRoot = new Window { Content = sculptureUvPanel, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None, Position = new PixelPoint(-5000, -5000) };
sculptureUvRoot.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
sculptureUvRoot.Measure(new Size(900, 566.6667)); sculptureUvRoot.Arrange(new Rect(0, 0, 900, 566.6667));
var zoomInButton = sculptureUvPanel.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => StringComparer.Ordinal.Equals(button.Content?.ToString(), "+"))
    ?? throw new InvalidDataException("Texture inspector zoom-in button was not found.");
var zoomScalePassed = true;
sculptureUvPanel.SetUvOverlayForProof(true, 1);
foreach (var zoom in new[] { 1, 3, 5, 8, 9, 12 })
{
    while (sculptureUvPanel.ZoomLevel < zoom)
        zoomInButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if (sculptureUvPanel.ZoomLevel != zoom)
        throw new InvalidDataException($"Zoom buttons did not reach {zoom * 100}% from the prior step.");
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    var expectedTextureWidth = sculptureTexture.Width * zoom;
    var expectedUvWidth = expectedUvWidthAtOne * zoom;
    var textureWidthMatches = Math.Abs(sculptureUvPanel.TextureDisplayWidth - expectedTextureWidth) < 0.01;
    var uvWidthMatches = Math.Abs(sculptureUvPanel.MaximumUvOutlineWidth - expectedUvWidth) < 0.01;
    var textureFillsZoomedBounds = sculptureUvPanel.TextureFillsDisplayBounds;
    var scalePassed = textureWidthMatches && uvWidthMatches && textureFillsZoomedBounds;
    zoomScalePassed &= scalePassed;
    Console.WriteLine($"TEXTURE_UV_ZOOM|model=z056c|texture=z056c_01|zoom={zoom * 100}%|displayWidth={sculptureUvPanel.TextureDisplayWidth:F2}|expectedTextureWidth={expectedTextureWidth:F2}|uvWidth={sculptureUvPanel.MaximumUvOutlineWidth:F2}|expectedUvWidth={expectedUvWidth:F2}|fillsBounds={textureFillsZoomedBounds}|pass={scalePassed}");
    if (zoom == 3)
    {
        var zoomPath = Path.Combine(captureFolder, "z056c-uv-zoom-300.png");
        using var zoomTarget = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144));
        zoomTarget.Render(sculptureUvRoot); zoomTarget.Save(zoomPath);
        Console.WriteLine("TEXTURE_UV_ZOOM_CAPTURE|" + zoomPath);
    }
}
sculptureUvRoot.Close(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
facts.Add($"z056c|texture=z056c_01|uvTriangles={sculptureTriangles.Length}|zoomSteps=100,300,500,800|scaleTogether={zoomScalePassed}");
if (!zoomScalePassed) throw new InvalidDataException("Texture pixels and UV outlines do not share the same visible zoom transform at every tested step.");
if (args.Length == 3 && StringComparer.OrdinalIgnoreCase.Equals(args[2], "uv-zoom-only"))
{
    Console.WriteLine("TEXTURE_UV_ZOOM_TEST|result=PASS|model=z056c|texture=z056c_01|zoomSteps=100,300,500,800");
    return;
}
var sharedEntry = byId.SelectMany(pair => pair.result.Textures
        .Where(texture => texture.UsedByModelIds.Count > 1)
        .Select(texture => (pair.entity, pair.result, texture)))
    .FirstOrDefault();
var sharedMonsterTextureCount = byId.SelectMany(pair => pair.result.Textures)
    .Count(texture => texture.UsedByModelIds.Count > 1);
var uniqueSharedMonsterTextureCount = byId.SelectMany(pair => pair.result.Textures)
    .Where(texture => texture.UsedByModelIds.Count > 1)
    .Select(texture => texture.Identity).Distinct(StringComparer.Ordinal).Count();
if (sharedEntry.entity is not null)
{
    var sharedPanel = new TextureInspectorPanel(workspace);
    sharedPanel.SetResult(sharedEntry.result);
    sharedPanel.SelectTextureByIdentity(sharedEntry.texture.Identity);
    var sharedPath = Path.Combine(captureFolder, $"{sharedEntry.entity.ModelCode}-shared-used-by.png");
    var sharedRoot = new Window { Content = sharedPanel, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None, Position = new PixelPoint(-5000, -5000) };
    sharedRoot.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    sharedRoot.Measure(new Size(900, 566.6667)); sharedRoot.Arrange(new Rect(0, 0, 900, 566.6667));
    using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
    {
        target.Render(sharedRoot); target.Save(sharedPath);
    }
    sharedRoot.Close(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    facts.Add($"{sharedEntry.entity.ModelCode}|sharedTexture={sharedEntry.texture.Name}|usedBy={string.Join(',', sharedEntry.texture.UsedByModelIds)}|{sharedPath}");
}
var admirePair = byId.First(pair => StringComparer.OrdinalIgnoreCase.Equals(pair.entity.ModelCode, "z045b"));
var admireTexture = admirePair.result.Textures[0];
var selectedMaterials = admirePair.result.Bindings
    .Where(binding => binding.State == "Verified" && StringComparer.Ordinal.Equals(binding.TextureIdentity, admireTexture.Identity))
    .Select(binding => binding.MaterialIndex).ToHashSet();
if (selectedMaterials.Count == 0) throw new InvalidDataException("Admire surface proof texture has no verified material index.");
var checkpoint = CheckpointLocator.Find(workspace) ?? throw new InvalidDataException("Prepared checkpoint not found for model surface proof.");
using var startup = StartupService.Open(workspace, checkpoint.Checkpoint, Path.Combine(workspace, "startup-cache"), CancellationToken.None, message => Console.WriteLine("MODEL-STARTUP|" + message));
var modelResources = new DqixModelResources(startup.Library, startup.Library.ModelOptions);
var modelIndex = modelResources.BuildIndex(CancellationToken.None, message => Console.WriteLine("MODEL-INDEX|" + message));
var modelContexts = modelIndex.Contexts.Where(context =>
    StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.NativePath), "z045b")
    || StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.SourcePath), "z045b")
    || StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.Source), "z045b")).ToArray();
if (modelContexts.Length != 1) throw new InvalidDataException("Admire model context matched " + modelContexts.Length.ToString(CultureInfo.InvariantCulture) + " entries.");
var modelResult = modelResources.LoadNativeOrFallback(modelContexts[0], false, CancellationToken.None, message => Console.WriteLine("MODEL-LOAD|" + message));
var mesh = modelResult.Mesh ?? throw new InvalidDataException("Admire model load produced no mesh.");
var matchedPartCount = mesh.Parts.Count(part => selectedMaterials.Contains(part.MaterialIndex));
if (matchedPartCount == 0 || matchedPartCount >= mesh.Parts.Count)
    throw new InvalidDataException($"Surface proof must mark a proper subset of a multi-part model; parts={mesh.Parts.Count}, matched={matchedPartCount}.");
var camera = new DqixModelCamera();
DqixModelCameraBounds.Fit(mesh, out camera.Center, out camera.Radius);
camera.Reset(1350.0 / 850.0);
var textureCache = new Dictionary<string, DqixModelTexture>(StringComparer.OrdinalIgnoreCase);
var renderedModelFrame = new DqixModelFrame(1350, 850);
var renderedSubmissions = DqixModelRasterizer.Render(renderedModelFrame, camera, mesh.Parts, part =>
{
    var texturePath = part.PatternTexture is { Length: > 0 } ? part.PatternTexture : part.TexturePath;
    if (string.IsNullOrWhiteSpace(texturePath)) return null;
    if (!textureCache.TryGetValue(texturePath, out var texture))
    {
        try { texture = DqixModelTexture.FromFile(texturePath); }
        catch (Exception) { return null; }
        textureCache[texturePath] = texture;
    }
    texture.ApplyAddressing(part);
    return texture;
}, new DqixModelRasterOptions { TwoSided = false, HonorDoubleSided = true, FallbackTwoSidedWhenBlank = true }, CancellationToken.None);
if (!renderedModelFrame.HasVisibleGeometry || renderedSubmissions == 0) throw new InvalidDataException("Admire offscreen model render was blank.");
var surfaceViewport = new ModelViewport { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
surfaceViewport.PresentFrame(renderedModelFrame.Width, renderedModelFrame.Height, renderedModelFrame.Pixels, "software raster", "headless source-backed proof frame");
var surfaceOverlay = new ModelSurfaceHighlightOverlay { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
var surfaceStage = new Grid(); surfaceStage.Children.Add(surfaceViewport); surfaceStage.Children.Add(surfaceOverlay);
var surfaceRoot = new Window { Content = surfaceStage, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None, Position = new PixelPoint(-5000, -5000) };
surfaceRoot.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
surfaceRoot.Measure(new Size(900, 566.6667)); surfaceRoot.Arrange(new Rect(0, 0, 900, 566.6667));
surfaceOverlay.Update(mesh, camera, selectedMaterials);
if (surfaceOverlay.ProjectedEdgeCount == 0) throw new InvalidDataException("Surface overlay projected no selected part edges.");
var surfacePath = Path.Combine(captureFolder, "z045b-surface-highlight-preview.png");
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
{
    target.Render(surfaceRoot); target.Save(surfacePath);
}
surfaceRoot.Close(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
facts.Add($"z045b|surfaceTexture={admireTexture.Name}|modelParts={mesh.Parts.Count}|markedParts={matchedPartCount}|outlineEdges={surfaceOverlay.ProjectedEdgeCount}|frame=source-backed software raster; textures={textureCache.Count}; submitted={renderedSubmissions}|{surfacePath}");
var ruleRef = DqixTextureInspectorModelRef.FromMemberPath("pink-player-pd:d_h170c", "UNPACKED/data/data/pack_lv5/chara_pd.gp2!d_h170c.nsbmd");
var ruleResult = inspector.Inspect(ruleRef, new[] { ruleRef });
if (!ruleResult.Bindings.Any(binding => binding.State == "Verified" && binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase)))
    throw new InvalidDataException("The API's verified rule-chosen example no longer resolves.");
var rulePanel = new TextureInspectorPanel(workspace);
rulePanel.SetResult(ruleResult);
var ruleRoot = new Window { Content = rulePanel, Width = 900, Height = 566.6667, SystemDecorations = SystemDecorations.None, Position = new PixelPoint(-5000, -5000) };
ruleRoot.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
ruleRoot.Measure(new Size(900, 566.6667));
ruleRoot.Arrange(new Rect(0, 0, 900, 566.6667));
var rulePath = Path.Combine(captureFolder, "rule-chosen-player-part-textures.png");
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144)))
{
    target.Render(ruleRoot);
    target.Save(rulePath);
}
ruleRoot.Close();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
facts.Add($"non-monster API example|pink-player-pd:d_h170c|bindings={ruleResult.MaterialBindingCount}|ruleChosen=True|{rulePath}");
var ruleChosenMonsterCount = results.Count(result => result.Bindings.Any(binding => binding.State == "Verified" && binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase)));
facts.Add($"SCANNED|verifiedMonsterModels={results.Count}|ruleChosenMonsterModels={ruleChosenMonsterCount}|uniqueSharedTextureMembers={uniqueSharedMonsterTextureCount}|sharedTextureModelOccurrences={sharedMonsterTextureCount}");
File.WriteAllLines(Path.Combine(captureFolder, "texture-panel-capture-facts.txt"), facts);
Console.WriteLine($"TEXTURE-PANEL-OFFSCREEN|captures=3;pixels=1350x850;dips=900x566.6667;dpi=150%;verifiedMonstersScanned={results.Count};ruleChosenMonsterCount={ruleChosenMonsterCount};alphaMonster={(alpha.entity is null ? "none" : alpha.entity.ModelCode)};uniqueSharedTextureMembers={uniqueSharedMonsterTextureCount};sharedTextureModelOccurrences={sharedMonsterTextureCount}");
foreach (var line in facts) Console.WriteLine(line);
}

var verifiedMonsterEntities = semantic.Entities.Where(entity => StringComparer.OrdinalIgnoreCase.Equals(entity.EntityType, "monster")).ToArray();
var verifiedMemberPaths = verifiedMonsterEntities.SelectMany(entity => entity.Resources)
    .Where(resource => StringComparer.OrdinalIgnoreCase.Equals(resource.Confidence, "verified"))
    .Select(resource => resource.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
var paletteEmptyForEveryMonster = verifiedMonsterEntities.All(entity => !entity.Resources.Any(resource =>
    StringComparer.OrdinalIgnoreCase.Equals(resource.Confidence, "verified")
    && resource.Role.Contains("palette", StringComparison.OrdinalIgnoreCase)));
var filesCaptureFolder = Path.Combine(captureFolder, "files-browser");
Directory.CreateDirectory(filesCaptureFolder);
var filePreferences = new PreferencesService(Path.Combine(filesCaptureFolder, "offscreen-preferences.json"));
using var fileThumbnails = new WorkspaceThumbnailService(workspace);
var fileOptions = AppLaunchOptions.Parse(new[] { "--workspace", workspace, "--category", "all", "--select", "monster:0263", "--tab", "Files" });
var semanticRecords = semantic.Entities.Where(entity => entity.EntityType == "monster")
    .Select(entity => new ResourceRecord
    {
        Id = entity.EntityId,
        Name = entity.Names.FirstOrDefault(name => name.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase))?.Name
            ?? entity.ModelCode ?? entity.EntityId,
        CategoryId = entity.EntityType + "s",
        CategoryLabel = entity.EntityType + "s",
        TypeLabel = entity.EntityType,
        Type = entity.EntityType switch
        {
            "monster" => ResourceType.Monster,
            "equipment" => ResourceType.Equipment,
            _ => ResourceType.Item
        },
        EntityType = entity.EntityType,
        ThumbnailPath = StringComparer.OrdinalIgnoreCase.Equals(entity.ModelCode, "z084b") ? GetPreparedZ084bThumbnail(workspace) : null,
        SharedModelGroup = entity.SharedModelGroup,
        Source = "SEMANTIC_INDEX/semantic-index.json",
        Relations = entity.Resources.Select(resource => new ResourceRelation(resource.Role, resource.RelativePath, resource.Confidence)).ToList()
    }).ToList();
var selectedMonsterRecord = semanticRecords.First(record => StringComparer.OrdinalIgnoreCase.Equals(record.Id, "monster:0263"));
var containerRecords = selectedMonsterRecord.Relations
    .Where(relation => StringComparer.OrdinalIgnoreCase.Equals(relation.Confidence, "verified"))
    .Select(relation => relation.RelativePath.Replace('\\', '/').Split('!', 2)[0])
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(relative =>
    {
        var path = Path.GetFullPath(Path.Combine(workspace, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(path)) return null;
        var info = new FileInfo(path);
        return new ResourceRecord
        {
            Id = "file:semantic-container:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(relative))).Substring(0, 16),
            Name = info.Name,
            CategoryId = "all",
            CategoryLabel = "All files",
            TypeLabel = Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),
            Type = ResourceType.InventoryFile,
            Source = "semantic dependency container",
            SourcePath = path,
            Extension = Path.GetExtension(path).ToLowerInvariant(),
            ByteSize = info.Length
        };
    }).Where(record => record is not null).Cast<ResourceRecord>().ToList();
var recordsForFiles = semanticRecords.Concat(containerRecords).ToList();
var fileCategories = recordsForFiles.GroupBy(record => record.CategoryId).ToDictionary(group => group.Key, group =>
    new CategoryData { Id = group.Key, Title = group.First().CategoryLabel, Records = group.ToList() }, StringComparer.OrdinalIgnoreCase);
fileCategories["all"] = new CategoryData { Id = "all", Title = "All files", Records = recordsForFiles };
var fileSnapshot = new CatalogSnapshot
{
    WorkspaceRoot = workspace,
    Categories = fileCategories,
    SearchPool = recordsForFiles,
    RecordsById = recordsForFiles.ToDictionary(record => record.Id, StringComparer.OrdinalIgnoreCase),
    ReferencesByRecordId = new Dictionary<string, List<ResourceRecord>>(StringComparer.OrdinalIgnoreCase),
    SemanticEntityCount = verifiedMonsterEntities.Length,
    InventoryCount = containerRecords.Count
};
var fileVm = new MainWindowViewModel(new FixedAssetCatalogService(fileSnapshot), fileThumbnails, filePreferences,
    filePreferences.Load(), new WorkspaceLocation { Root = workspace, Source = "offscreen evidence" }, fileOptions);
var fileInitialization = fileVm.InitializeAsync();
while (!fileInitialization.IsCompleted)
{
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    Thread.Sleep(1);
}
fileInitialization.GetAwaiter().GetResult();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Console.WriteLine("FILES-BROWSER-STAGE|initialized");
if (fileVm.SelectedAsset?.Record.Id != "monster:0263" || fileVm.ActiveTab?.Kind != TabKind.Files)
    throw new InvalidDataException("Files browser offscreen fixture did not select monster:0263 on the Files tab.");
var dependencyRows = fileVm.TabSections.SelectMany(section => section.Dependencies)
    .SelectMany(group => group.Rows).ToList();
if (dependencyRows.Count < 10) throw new InvalidDataException($"Expected grouped verified monster dependencies; found {dependencyRows.Count}.");
var groups = fileVm.TabSections.SelectMany(section => section.Dependencies).Select(group => group.Title).ToArray();
if (groups.Distinct(StringComparer.OrdinalIgnoreCase).Count() < 3)
    throw new InvalidDataException("The selected monster did not produce several dependency groups.");
var sharedDependency = dependencyRows.FirstOrDefault(row => row.UsedByCount > 1);
if (sharedDependency is null) throw new InvalidDataException("No dependency member has more than one verified used-by asset.");
var fileWindow = new MainWindow(fileVm)
{
    Width = 900,
    Height = 566.6667,
    Position = new PixelPoint(-5000, -5000)
};
fileWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
fileWindow.Measure(new Size(900, 566.6667));
fileWindow.Arrange(new Rect(0, 0, 900, 566.6667));
var detailScroll = fileWindow.FindControl<ScrollViewer>("DetailSectionsScrollViewer")
    ?? throw new InvalidDataException("Named Files detail scroll viewer was not found.");
var groupsPath = Path.Combine(filesCaptureFolder, "z084b-dependency-groups.png");
CaptureWindow(fileWindow, groupsPath);
Console.WriteLine("FILES-BROWSER-STAGE|group-capture");
var maxScroll = Math.Max(0, detailScroll.Extent.Height - detailScroll.Viewport.Height);
if (maxScroll < 40) throw new InvalidDataException($"Dependency detail did not scroll: extent={detailScroll.Extent.Height:F1}, viewport={detailScroll.Viewport.Height:F1}.");
detailScroll.Offset = new Vector(0, maxScroll);
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
var sharedDependencyPath = Path.Combine(filesCaptureFolder, "shared-member-used-by.png");
CaptureWindow(fileWindow, sharedDependencyPath);
Console.WriteLine("FILES-BROWSER-STAGE|shared-capture");
var selectedBefore = fileVm.SelectedAsset!.Record.Id;
var targetRow = dependencyRows.FirstOrDefault(row => row.TargetRecord is not null && row.UsedByCount > 1)
    ?? dependencyRows.First(row => row.TargetRecord is not null);
detailScroll.Offset = new Vector(0, Math.Min(maxScroll, 180));
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
var scrollBefore = detailScroll.Offset.Y;
fileVm.OpenDependencyCommand.Execute(targetRow);
Console.WriteLine("FILES-BROWSER-STAGE|open-request|" + targetRow.TargetRecord!.Id);
for (var attempt = 0; attempt < 500 && StringComparer.OrdinalIgnoreCase.Equals(fileVm.SelectedAsset?.Record.Id, selectedBefore); attempt++)
{
    Thread.Sleep(10);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
}
var openedDependencyId = fileVm.SelectedAsset?.Record.Id;
Console.WriteLine("FILES-BROWSER-STAGE|opened|" + openedDependencyId);
if (!StringComparer.OrdinalIgnoreCase.Equals(openedDependencyId, targetRow.TargetRecord!.Id))
    throw new InvalidDataException($"Dependency open did not select its indexed container: expected={targetRow.TargetRecord.Id}, actual={openedDependencyId}.");
fileVm.BackCommand.Execute(null);
Console.WriteLine("FILES-BROWSER-STAGE|back-request");
for (var attempt = 0; attempt < 500 && !StringComparer.OrdinalIgnoreCase.Equals(fileVm.SelectedAsset?.Record.Id, selectedBefore); attempt++)
{
    Thread.Sleep(10);
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
}
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
var scrollAfter = detailScroll.Offset.Y;
Console.WriteLine($"FILES-BROWSER-STAGE|back-result|{fileVm.SelectedAsset?.Record.Id}|{scrollBefore:F1}->{scrollAfter:F1}");
if (!StringComparer.OrdinalIgnoreCase.Equals(fileVm.SelectedAsset?.Record.Id, selectedBefore) || Math.Abs(scrollAfter - scrollBefore) > 2)
    throw new InvalidDataException($"Dependency round trip did not restore state: selection={fileVm.SelectedAsset?.Record.Id}; scroll={scrollBefore:F1}->{scrollAfter:F1}.");
var roundTripPath = Path.Combine(filesCaptureFolder, "dependency-round-trip-restored.png");
CaptureWindow(fileWindow, roundTripPath);
var filesEvidence = new
{
    selected = selectedBefore,
    verifiedMonsterAssetsScanned = verifiedMonsterEntities.Length,
    uniqueVerifiedMonsterMembersScanned = verifiedMemberPaths.Length,
    groups,
    dependencyRows = dependencyRows.Count,
    sharedMember = sharedDependency.MemberPath,
    sharedUsedByCount = sharedDependency.UsedByCount,
    sharedUsedBy = sharedDependency.UsedBy.Select(asset => new { asset.Id, asset.Name }).ToArray(),
    paletteGroupEmptyForEveryMonster = paletteEmptyForEveryMonster,
    roundTrip = new { openedDependencyId, selectedAfter = fileVm.SelectedAsset!.Record.Id, scrollBefore, scrollAfter },
    pathAndOffsetNote = "Member byte offsets are not present in the current semantic ResourceRelation contract; the view labels them as not recorded. Nested member sizes remain unknown and show the matched container size separately."
};
var evidenceJson = Path.Combine(filesCaptureFolder, "files-browser-evidence.json");
File.WriteAllText(evidenceJson, System.Text.Json.JsonSerializer.Serialize(filesEvidence, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"FILES-BROWSER-OFFSCREEN|assets={verifiedMonsterEntities.Length};members={verifiedMemberPaths.Length};rows={dependencyRows.Count};groups={string.Join(',', groups)};paletteGroupEmptyForEveryMonster={paletteEmptyForEveryMonster};usedBy={sharedDependency.UsedByCount};roundTrip={selectedBefore}->{openedDependencyId}->{fileVm.SelectedAsset.Record.Id};scroll={scrollBefore:F1}->{scrollAfter:F1};captures=3;pixels=1350x850;dpi=150%");
Console.WriteLine("FILES-BROWSER-EVIDENCE|" + evidenceJson);
fileWindow.Close();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();

var densityOutput = Path.Combine(captureFolder, "thumbnail-density");
Directory.CreateDirectory(densityOutput);
var densityPreferencesPath = Path.Combine(densityOutput, "preferences.json");
var densityPreferencesService = new PreferencesService(densityPreferencesPath);
densityPreferencesService.Save(new AppPreferences { MonsterGridColumns = 3 });
using var countedThumbnailsInner = new WorkspaceThumbnailService(workspace);
var countedThumbnails = new CountingThumbnailService(countedThumbnailsInner);
var densityOptions = AppLaunchOptions.Parse(new[] { "--workspace", workspace, "--category", "monsters", "--select", "monster:0263", "--prefs", densityPreferencesPath });
var densityVm = new MainWindowViewModel(new FixedAssetCatalogService(fileSnapshot), countedThumbnails, densityPreferencesService,
    densityPreferencesService.Load(), new WorkspaceLocation { Root = workspace, Source = "offscreen density evidence" }, densityOptions);
PumpUiTask(densityVm.InitializeAsync());
var densityWindow = new MainWindow(densityVm) { Width = 900, Height = 566.6667, Position = new PixelPoint(-5000, -5000) };
densityWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
densityWindow.Measure(new Size(900, 566.6667));
densityWindow.Arrange(new Rect(0, 0, 900, 566.6667));
var densityGrid = densityWindow.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault() ?? throw new InvalidDataException("Monster thumbnail UniformGrid was not found.");
if (!densityWindow.FindControl<Control>("MonsterGridDensityPanel")!.IsVisible)
    throw new InvalidDataException("Monster grid density controls are not visible on the monster grid page.");
CaptureWindow(densityWindow, Path.Combine(densityOutput, "monster-grid-medium.png"));
var callsBeforeDensity = countedThumbnails.ThumbnailCalls;
var smallButton = densityWindow.FindControl<ToggleButton>("MonsterGridSmallButton") ?? throw new InvalidDataException("Small density button was not found.");
smallButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
if (densityGrid.Columns != 4 || densityVm.MonsterGridColumns != 4 || countedThumbnails.ThumbnailCalls != callsBeforeDensity)
    throw new InvalidDataException($"Small density changed columns or requested thumbnails: columns={densityGrid.Columns}; pref={densityVm.MonsterGridColumns}; calls={callsBeforeDensity}->{countedThumbnails.ThumbnailCalls}.");
CaptureWindow(densityWindow, Path.Combine(densityOutput, "monster-grid-small.png"));
var largeButton = densityWindow.FindControl<ToggleButton>("MonsterGridLargeButton") ?? throw new InvalidDataException("Large density button was not found.");
var callsBeforeLarge = countedThumbnails.ThumbnailCalls;
largeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
if (densityGrid.Columns != 2 || densityVm.MonsterGridColumns != 2 || countedThumbnails.ThumbnailCalls != callsBeforeLarge)
    throw new InvalidDataException($"Large density changed columns or requested thumbnails: columns={densityGrid.Columns}; pref={densityVm.MonsterGridColumns}; calls={callsBeforeLarge}->{countedThumbnails.ThumbnailCalls}.");
CaptureWindow(densityWindow, Path.Combine(densityOutput, "monster-grid-large.png"));
var filesTab = densityVm.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Files) ?? throw new InvalidDataException("Files tab was not present during density persistence check.");
densityVm.SelectTabCommand.Execute(filesTab);
if (densityVm.MonsterGridColumns != 2) throw new InvalidDataException("Density reset after switching to Files.");
var previewTab = densityVm.Tabs.First(tab => tab.Kind == TabKind.Preview);
densityVm.SelectTabCommand.Execute(previewTab);
var otherMonster = densityVm.BrowserItems.First(asset => !StringComparer.OrdinalIgnoreCase.Equals(asset.Id, "monster:0263"));
PumpUiTask(densityVm.UpdateSelectionAsync(otherMonster, new[] { otherMonster }));
if (densityVm.MonsterGridColumns != 2) throw new InvalidDataException("Density reset after selecting another monster.");
var abyss = densityVm.BrowserItems.First(asset => StringComparer.OrdinalIgnoreCase.Equals(asset.Id, "monster:0263"));
PumpUiTask(densityVm.UpdateSelectionAsync(abyss, new[] { abyss }));
densityVm.FlushPreferences();
var reopenedPreferences = densityPreferencesService.Load();
if (reopenedPreferences.MonsterGridColumns != 2)
    throw new InvalidDataException("Monster grid density did not persist to preferences.");
var reopenedVm = new MainWindowViewModel(new FixedAssetCatalogService(fileSnapshot), countedThumbnails, densityPreferencesService,
    reopenedPreferences, new WorkspaceLocation { Root = workspace, Source = "offscreen density reload" }, densityOptions);
if (reopenedVm.MonsterGridColumns != 2) throw new InvalidDataException("Monster grid density did not reload with the reopened workspace.");
var mediumButton = densityWindow.FindControl<ToggleButton>("MonsterGridMediumButton") ?? throw new InvalidDataException("Medium density button was not found.");
mediumButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
densityWindow.Width = 760;
densityWindow.Height = 420;
densityWindow.Measure(new Size(760, 420));
densityWindow.Arrange(new Rect(0, 0, 760, 420));
using (var smallCapture = new RenderTargetBitmap(new PixelSize(1140, 630), new Vector(144, 144)))
{
    smallCapture.Render(densityWindow);
    smallCapture.Save(Path.Combine(densityOutput, "monster-grid-small-window.png"));
}
if (densityGrid.Columns != 3 || !densityWindow.FindControl<Control>("MonsterGridDensityPanel")!.IsVisible)
    throw new InvalidDataException("Density controls or medium layout disappeared at the minimum window size.");
densityWindow.Close();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Console.WriteLine($"MONSTER-GRID-DENSITY|columns=4,3,2;thumbnailCalls={countedThumbnails.ThumbnailCalls};densityChangeDelta={countedThumbnails.ThumbnailCalls - callsBeforeDensity};persisted=2;reopened=2;tabSwitch=2;selection=2;smallWindow=760x420dip/1140x630px@150%;captures=4;folder={densityOutput}");

void CaptureWindow(Window window, string path)
{
    using var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144));
    target.Render(window);
    target.Save(path);
}

string? GetPreparedZ084bThumbnail(string root)
{
    const string verifiedNativeSha256 = "4feae8cdeb84d52031471b8f83393e1bb15abdba3f6b3097307bf5baeff57c77";
    var indexPath = Path.Combine(root, "VIEWER_USER_DATA", "thumbnail-master-v1", "index-v1.json");
    if (!File.Exists(indexPath)) return null;
    using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(indexPath));
    if (!document.RootElement.TryGetProperty("Entries", out var entries) || entries.ValueKind != System.Text.Json.JsonValueKind.Array) return null;
    foreach (var entry in entries.EnumerateArray())
    {
        if (entry.TryGetProperty("NativeSha256", out var sha) && StringComparer.OrdinalIgnoreCase.Equals(sha.GetString(), verifiedNativeSha256)
            && entry.TryGetProperty("File", out var file))
        {
            var relative = file.GetString();
            if (!string.IsNullOrWhiteSpace(relative)) return "VIEWER_USER_DATA/thumbnail-master-v1/" + relative.Replace('\\', '/');
        }
    }
    return null;
}

void PumpUiTask(Task task)
{
    while (!task.IsCompleted)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Thread.Sleep(1);
    }
    task.GetAwaiter().GetResult();
    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
}

sealed class FixedAssetCatalogService(CatalogSnapshot snapshot) : IAssetCatalogService
{
    public Task<CatalogSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(snapshot);
    }
}

sealed class CountingThumbnailService(IThumbnailService inner) : IThumbnailService
{
    private int _thumbnailCalls;
    public int ThumbnailCalls => Volatile.Read(ref _thumbnailCalls);
    public Task<ImageLoadResult> LoadThumbnailAsync(string? relativePath, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _thumbnailCalls);
        return inner.LoadThumbnailAsync(relativePath, cancellationToken);
    }
    public Task<ImageLoadResult> LoadPreviewAsync(string? relativePath, CancellationToken cancellationToken) => inner.LoadPreviewAsync(relativePath, cancellationToken);
    public Task<ImageLoadResult> LoadComposedPreviewAsync(IReadOnlyList<ResourceRecord> parts, CancellationToken cancellationToken) => inner.LoadComposedPreviewAsync(parts, cancellationToken);
}
