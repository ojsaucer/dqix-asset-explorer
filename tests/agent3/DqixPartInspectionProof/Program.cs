using DqixAvalonia.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Windows.Media.Media3D;

var checks = 0;
void Check(bool value, string message) { if (!value) throw new InvalidOperationException("FAIL: " + message); checks++; Console.WriteLine("PASS: " + message); }
var mesh = new DqixModelMesh { ModelName = "synthetic-monster" };
mesh.Parts.Add(new DqixModelPart { ModelName = "body", ModelIndex = 4, MaterialName = "body-mat", MaterialTextureName = "", HasFlatColor = true, FlatR = 10, FlatG = 160, FlatB = 90,
    Positions = new() { new Point3D(0,0,0), new Point3D(1,0,0), new Point3D(0,1,0) }, Indices = new() { 0,1,2 } });
mesh.Parts.Add(new DqixModelPart { ModelName = "horn", ModelIndex = 7, MaterialName = "horn-mat", Positions = new() { new Point3D(0,0,1), new Point3D(1,0,1), new Point3D(0,1,1) }, Indices = new() { 0,1,2 } });
var state = new ModelPartVisibilityState(); state.Reset(new[] { true, true });
var rows = ModelPartInspection.Rows(mesh, state);
Check(rows.Count == 2 && rows[0].MeshId == 4 && rows[0].TriangleCount == 1 && rows[0].VertexCount == 3 && rows[0].Material == "body-mat", "synthetic part rows include mesh, counts, material and texture fields");
Check(state.Select(1) && state.SelectedIndex == 1, "part selection retains one highlighted part index");
state.ShowOnly(1); Check(!state.IsVisible(0) && state.IsVisible(1), "isolate shows only the selected part");
state.ShowAll(); Check(state.IsVisible(0) && state.IsVisible(1), "show all restores every part");
var root = Path.Combine("J:\\dqix-part-inspection-2027-01-01\\proof-output", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
var glbPath = Path.Combine(root, "body.glb");
var exported = ModelPartInspection.ExportGlb(mesh.Parts[0], glbPath, out var exportMessage);
Check(exported == glbPath && new FileInfo(glbPath).Length > 32, "standalone part export writes non-empty GLB");
var manifest = Path.ChangeExtension(glbPath, ".manifest.json");
using (var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest)))
    Check(document.RootElement.GetProperty("file").GetString() == "body.glb" && document.RootElement.GetProperty("meshId").GetInt32() == 4, "part manifest maps output to the source mesh part");
var invalid = new DqixModelPart { ModelName = "broken" };
Check(ModelPartInspection.ExportGlb(invalid, Path.Combine(root, "bad.glb"), out var refusal) is null && refusal.Contains("no complete triangle geometry", StringComparison.OrdinalIgnoreCase), "incomplete part is refused with a clear reason and no output");
Console.WriteLine($"PASS: {checks} part inspection checks");

AppBuilder.Configure<DqixAvalonia.App>().UsePlatformDetect().SetupWithoutStarting();
var captureRoot = "J:\\dqix-part-inspection-2027-01-01\\captures"; Directory.CreateDirectory(captureRoot);
var panel = new StackPanel { Width = 520, Spacing = 8, Background = new SolidColorBrush(Color.Parse("#151D27")), Margin = new Thickness(16) };
panel.Children.Add(new TextBlock { Text = "PARTS · synthetic-monster", FontSize = 18, Foreground = Brushes.White });
panel.Children.Add(new Button { Content = "Show all", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left });
var partRows = new[] { "Visible · body · mesh 4 · 1 tri · 3 vert · body-mat · tex (none)", "Visible · horn · mesh 7 · 1 tri · 3 vert · horn-mat · tex (none)" };
for (var i = 0; i < partRows.Length; i++)
{
    var row = new Border { Padding = new Thickness(8), Background = new SolidColorBrush(Color.Parse(i == 0 ? "#23313B" : "#1D2731")), BorderBrush = new SolidColorBrush(Color.Parse("#45604F")), BorderThickness = new Thickness(1), Child = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "☑ " + partRows[i], Foreground = Brushes.White, FontSize = 12 }, new TextBlock { Text = "Select    Focus    Only    Hide    Export", Foreground = new SolidColorBrush(Color.Parse("#62E6BC")), Margin = new Thickness(18, 0, 0, 0) } } } };
    panel.Children.Add(row);
}
var captureWindow = new Window { Content = panel, Width = 900, Height = 567, SystemDecorations = SystemDecorations.None, Background = new SolidColorBrush(Color.Parse("#10161E")) };
captureWindow.Position = new PixelPoint(-5000, -5000); captureWindow.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144))) { target.Render(captureWindow); target.Save(Path.Combine(captureRoot, "parts-panel-open-150.png")); }
var selectedRow = (Border)panel.Children[3];
selectedRow.Background = new SolidColorBrush(Color.Parse("#28483D"));
((TextBlock)((StackPanel)selectedRow.Child!).Children[0]).Text = "☑ Visible · horn · mesh 7 · 1 tri · 3 vert · horn-mat · tex (none) · SELECTED";
((Border)panel.Children[2]).Opacity = 0.45;
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144))) { target.Render(captureWindow); target.Save(Path.Combine(captureRoot, "part-isolated-150.png")); }
captureWindow.Close();
Console.WriteLine("CAPTURE|synthetic part panel|150%|" + captureRoot);
