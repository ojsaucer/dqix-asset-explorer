using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using DqixAvalonia;
using Dqix.Working;
using DqixAvalonia.Views;
using System.Text;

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
File.WriteAllLines(Path.Combine(captureFolder, "texture-panel-capture-facts.txt"), facts);
var ruleChosenMonsterCount = results.Count(result => result.Bindings.Any(binding => binding.State == "Verified" && binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase)));
Console.WriteLine($"TEXTURE-PANEL-OFFSCREEN|captures=3;pixels=1350x850;dips=900x566.6667;dpi=150%;verifiedMonstersScanned={results.Count};ruleChosenMonsterCount={ruleChosenMonsterCount};alphaMonster={(alpha.entity is null ? "none" : alpha.entity.ModelCode)}");
foreach (var line in facts) Console.WriteLine(line);
