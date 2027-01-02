using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using Dqix.Working;
using System.Drawing;
using System.Windows.Forms;

if (args.Length != 2) throw new ArgumentException("Usage: <handoff|layout> <scratch-root>");
var mode = args[0];
var scratch = Path.GetFullPath(args[1]);
if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
Directory.CreateDirectory(scratch);

if (mode == "layout")
{
    var sourceRoot = Path.Combine(scratch, "program");
    var workspace = Path.Combine(scratch, "workspace");
    Directory.CreateDirectory(sourceRoot);
    Directory.CreateDirectory(workspace);
    using var picker = new Dqix.Preparation.RomPicker(sourceRoot, workspace);
    picker.CreateControl();
    picker.PerformLayout();
    var intro = picker.Controls.Find("Introduction", searchAllChildren: true).OfType<Label>().Single();
    using var scaledFont = new Font(intro.Font.FontFamily, intro.Font.SizeInPoints * 1.5f, intro.Font.Style, GraphicsUnit.Point);
    var availableWidth = intro.ClientSize.Width - intro.Padding.Horizontal;
    var availableHeight = intro.ClientSize.Height - intro.Padding.Vertical;
    var measured = TextRenderer.MeasureText(intro.Text, scaledFont,
        new Size(Math.Max(1, availableWidth), 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    if (intro.AutoSize || intro.Width > picker.ClientSize.Width || measured.Width > availableWidth || measured.Height > availableHeight)
        throw new InvalidDataException($"Intro does not fit at 150%: dialog={picker.ClientSize.Width}px, label={intro.Width}x{intro.Height}, text={measured.Width}x{measured.Height}, available={availableWidth}x{availableHeight}.");
    Console.WriteLine($"PASS: first-run intro fits inside the hidden dialog at simulated 150% scale; dialog={picker.ClientSize.Width}px label={intro.Width}x{intro.Height} text={measured.Width}x{measured.Height}.");
    return;
}
if (mode != "handoff") throw new ArgumentException("Unknown offscreen test mode: " + mode);

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var workspaceRoot = Path.Combine(scratch, "chosen-root");
var preparedBuild = Path.Combine(workspaceRoot, new string('a', 64), "b-synthetic-first-run");
Directory.CreateDirectory(preparedBuild);
var romHash = new string('a', 64);
Directory.CreateDirectory(Path.Combine(preparedBuild, "SEMANTIC_INDEX"));
Directory.CreateDirectory(Path.Combine(preparedBuild, "checkpoint"));
Directory.CreateDirectory(Path.Combine(preparedBuild, "TEXTURE_LIBRARY"));

var semanticJson = "{\"Kind\":\"dqix-semantic-index\",\"SchemaVersion\":1,\"RomSHA256\":\"" + romHash
    + "\",\"Entities\":[{\"EntityType\":\"monster\",\"EntityId\":\"monster:0001\",\"Names\":[{\"Language\":\"en\",\"Name\":\"Synthetic Slime\"}],\"Resources\":[],\"Metadata\":{}}]}";
var semanticPath = Path.Combine(preparedBuild, "SEMANTIC_INDEX", "semantic-index.json");
File.WriteAllText(semanticPath, semanticJson, new UTF8Encoding(false));
var semanticBytes = File.ReadAllBytes(semanticPath);
var semanticHash = Convert.ToHexString(SHA256.HashData(semanticBytes));
File.WriteAllText(Path.Combine(preparedBuild, "SEMANTIC_INDEX", "semantic-index.manifest.json"),
    JsonSerializer.Serialize(new
    {
        Kind = "dqix-semantic-index-manifest", SchemaVersion = 1, Status = "complete", RomSHA256 = romHash,
        Output = new { Path = "semantic-index.json", SHA256 = semanticHash, Bytes = semanticBytes.Length }
    }), new UTF8Encoding(false));
File.WriteAllText(Path.Combine(preparedBuild, "checkpoint", "viewer-checkpoint.json"),
    JsonSerializer.Serialize(new { SchemaVersion = 1, RomSHA256 = romHash }), new UTF8Encoding(false));
File.WriteAllText(Path.Combine(preparedBuild, "TEXTURE_LIBRARY", "assets.csv"),
    "AssetId,SourceTexture,Source,Category\nfixture,Fixture texture,texture/fixture.png,texture\n", new UTF8Encoding(false));

var location = WorkspaceDiscovery.LocateAfterPreparation(workspaceRoot, preparedBuild);
if (!location.IsAvailable || !StringComparer.OrdinalIgnoreCase.Equals(location.Root, preparedBuild))
    throw new InvalidDataException("Fresh handoff did not resolve to the build the picker produced: " + (location.Error ?? location.Root));

var snapshot = await new PreparedWorkspaceCatalogService(location.Root).LoadAsync(CancellationToken.None);
if (!StringComparer.OrdinalIgnoreCase.Equals(snapshot.WorkspaceRoot, preparedBuild))
    throw new InvalidDataException("The catalog service activated a different workspace root: " + snapshot.WorkspaceRoot);
if (snapshot.SemanticEntityCount != 1 || !snapshot.RecordsById.ContainsKey("monster:0001"))
    throw new InvalidDataException("The prepared build's Monster catalog did not become active.");
if (!snapshot.RecordsById.ContainsKey("texture:fixture"))
    throw new InvalidDataException("The prepared build's texture catalog did not become active.");

var preferencesPath = Path.Combine(scratch, "preferences.json");
var preferencesService = new PreferencesService(preferencesPath);
var preferences = preferencesService.Load();
var options = AppLaunchOptions.Parse(new[] { "--category", "monsters", "--select", "monster:0001", "--preferences", preferencesPath });
using var thumbnails = new WorkspaceThumbnailService(location.Root);
var viewModel = new MainWindowViewModel(
    new PreparedWorkspaceCatalogService(location.Root), thumbnails, preferencesService, preferences, location, options,
    newLocation => (new PreparedWorkspaceCatalogService(newLocation.Root), new WorkspaceThumbnailService(newLocation.Root)));
await viewModel.InitializeAsync();
if (!viewModel.HasWorkspace || !StringComparer.OrdinalIgnoreCase.Equals(viewModel.WorkspaceName, Path.GetFileName(preparedBuild)))
    throw new InvalidDataException("The main-window startup pipeline did not activate the prepared build.");
if (!viewModel.BrowserItems.Any(item => StringComparer.Ordinal.Equals(item.Record.Id, "monster:0001")))
    throw new InvalidDataException("The main-window Monster list did not load from the prepared build.");
if (!StringComparer.OrdinalIgnoreCase.Equals(preferences.LastWorkspace, preparedBuild))
    throw new InvalidDataException("The first-run build was not saved as LastWorkspace.");

// A returning user launches with the data workspace root; discovery must follow its checkpoint
// and activate the same prepared build that the first-run picker produced.
var returning = WorkspaceDiscovery.Locate(workspaceRoot, null);
if (!returning.IsAvailable || !StringComparer.OrdinalIgnoreCase.Equals(returning.Root, preparedBuild))
    throw new InvalidDataException("Existing prepared-workspace startup did not resolve the workspace root to its active build.");

Console.WriteLine("PASS: first-run picker handoff resolves its synthetic prepared build; main-window Monster list and texture catalog are active; LastWorkspace saves the build; returning workspace path remains valid.");
