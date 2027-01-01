using DqixAvalonia.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using System.Windows.Media.Media3D;

var checks = 0;
void Check(bool value, string message) { if (!value) throw new InvalidOperationException("FAIL: " + message); checks++; Console.WriteLine("PASS: " + message); }

var clip = new DqixModelClip { Name = "Attack 1", Duration = 1.0,
    Tracks = new() { new DqixModelJointTrack { Joint = 2, Times = new[] { 0.0, 0.5 }, Frames = new[] { Matrix3D.Identity, Matrix3D.Identity } } } };
Check(AnimationPlaybackControls.PlayButtonText(true) == "Pause" && AnimationPlaybackControls.PlayButtonText(false) == "Play", "contextual playback button reflects playing and paused state");
Check(AnimationPlaybackControls.ToggleLoop(false) && !AnimationPlaybackControls.ToggleLoop(true), "Loop shortcut toggles the user's loop setting in both directions");
Check(AnimationPlaybackControls.ShouldPlayAppearThenStand(true) && !AnimationPlaybackControls.ShouldPlayAppearThenStand(false), "Appear then Stand can be enabled or disabled by the setting");
Check(AnimationPlaybackControls.StepFrame(0, -1, 8) == 0 && AnimationPlaybackControls.StepFrame(7, 1, 8) == 7, "frame stepping clamps at both clip ends");
Check(AnimationPlaybackControls.FrameText(4, 9) == "Frame 5 / 9" && AnimationPlaybackControls.TimeText(.5, 1) == "0.50 / 1.00 s", "timeline shows frame position and clip duration");
var shortcutCases = new (Key Key, AnimationControlAction Action)[]
{
    (Key.Space, AnimationControlAction.TogglePlayback), (Key.Left, AnimationControlAction.PreviousFrame), (Key.Right, AnimationControlAction.NextFrame),
    (Key.Home, AnimationControlAction.FirstFrame), (Key.End, AnimationControlAction.LastFrame), (Key.L, AnimationControlAction.ToggleLoop), (Key.F, AnimationControlAction.FitModel),
    (Key.D1, AnimationControlAction.SelectClip), (Key.D2, AnimationControlAction.SelectClip), (Key.D3, AnimationControlAction.SelectClip),
    (Key.D4, AnimationControlAction.SelectClip), (Key.D5, AnimationControlAction.SelectClip), (Key.D6, AnimationControlAction.SelectClip),
    (Key.D7, AnimationControlAction.SelectClip), (Key.D8, AnimationControlAction.SelectClip), (Key.D9, AnimationControlAction.SelectClip),
    (Key.NumPad1, AnimationControlAction.SelectClip), (Key.NumPad2, AnimationControlAction.SelectClip), (Key.NumPad3, AnimationControlAction.SelectClip),
    (Key.NumPad4, AnimationControlAction.SelectClip), (Key.NumPad5, AnimationControlAction.SelectClip), (Key.NumPad6, AnimationControlAction.SelectClip),
    (Key.NumPad7, AnimationControlAction.SelectClip), (Key.NumPad8, AnimationControlAction.SelectClip), (Key.NumPad9, AnimationControlAction.SelectClip)
};
foreach (var (key, action) in shortcutCases)
{
    var result = AnimationPlaybackControls.Resolve(key, false);
    Check(result.Action == action, $"{key} shortcut resolves to {action}");
    Check(AnimationPlaybackControls.Resolve(key, true).Action == AnimationControlAction.None, $"{key} is suppressed while text input has focus");
}
Check(AnimationPlaybackControls.Resolve(Key.F, false, KeyModifiers.Control).Action == AnimationControlAction.None, "modified keys do not collide with global shortcuts");
Check(ViewportExpansionShortcuts.Resolve(Key.F11, false, false, true) == ViewportExpansionAction.Expand
    && ViewportExpansionShortcuts.Resolve(Key.F11, true, false, true) == ViewportExpansionAction.None, "existing F11 expansion shortcut remains and respects typing suppression");

var outputRoot = "J:\\dqix-animation-controls-2027-01-01\\proof-output"; Directory.CreateDirectory(outputRoot);
var clipPath = Path.Combine(outputRoot, "synthetic-attack-" + Guid.NewGuid().ToString("N") + ".json");
var clipWritten = AnimationPlaybackControls.ExportClip(clip, clipPath, out var clipReason);
Check(clipWritten == clipPath && new FileInfo(clipPath).Length > 0 && File.ReadAllText(clipPath).Contains("Attack 1", StringComparison.Ordinal), "one decoded animation clip exports with its track samples");
Check(AnimationPlaybackControls.ExportClip(new DqixModelClip { Name = "empty" }, clipPath + ".bad", out var clipRefusal) is null
    && clipRefusal.Contains("no verified decoded", StringComparison.OrdinalIgnoreCase), "clip export refuses an empty decoded clip with a reason");

AppBuilder.Configure<DqixAvalonia.App>().UsePlatformDetect().SetupWithoutStarting();
var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing = 5 };
var controlItems = new Control[] { new Button { Content = "◀|" }, new Button { Content = "Pause" }, new Button { Content = "|▶" } };
var midTimeline = new Slider { Minimum = 0, Maximum = 9, Value = 0, Width = 240, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
var frameReadout = new TextBlock { Text = "Frame 1 / 10", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
var timeReadout = new TextBlock { Text = "0.00 / 1.00 s", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
controlItems = controlItems.Concat(new Control[] { midTimeline, frameReadout, timeReadout,
    new ComboBox { Width = 65, SelectedIndex = 1, ItemsSource = new[] { "0.5x", "1x", "2x", "4x" } },
    new ToggleButton { Content = "Loop", IsChecked = false }, new ToggleButton { Content = "Appear → Stand", IsChecked = true },
    new Button { Content = "Export clip" } }).ToArray();
for (var i = 0; i < controlItems.Length; i++) { controlItems[i].VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; row.Children.Add(controlItems[i]); Grid.SetColumn(controlItems[i], i); }
var window = new Window { Content = new Border { Background = new SolidColorBrush(Color.Parse("#151D27")), Padding = new Thickness(12), Child = row }, Width = 900, Height = 567, SystemDecorations = SystemDecorations.None };
window.Position = new PixelPoint(-5000, -5000); window.Show(); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
var captures = "J:\\dqix-animation-controls-2027-01-01\\captures"; Directory.CreateDirectory(captures);
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144))) { target.Render(window); target.Save(Path.Combine(captures, "animation-control-row-150.png")); }
midTimeline.Value = 5; frameReadout.Text = "Frame 6 / 10"; timeReadout.Text = "0.50 / 1.00 s"; Avalonia.Threading.Dispatcher.UIThread.RunJobs();
using (var target = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(144, 144))) { target.Render(window); target.Save(Path.Combine(captures, "animation-timeline-mid-150.png")); }
window.Close();
Console.WriteLine($"PASS: {checks} animation control checks");
Console.WriteLine("CAPTURE|synthetic animation controls|150%|" + captures);
