using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using DqixAvalonia;
using DqixAvalonia.Controls;
using Dqix.Working;
using DqixAvalonia.Views;
using System.Text;
using System.Globalization;
using Size = Avalonia.Size;

if (args.Length != 2) throw new ArgumentException("Usage: offscreen <prepared-workspace> <capture-folder>");
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var workspace = Path.GetFullPath(args[0]);
var captureFolder = Path.GetFullPath(args[1]);
Directory.CreateDirectory(captureFolder);
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();

var semantic = DqixSemanticIndex.Load(workspace, "");
if (!semantic.IsLoaded) throw new InvalidDataException("Semantic index unavailable: " + semantic.StatusMessage);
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
