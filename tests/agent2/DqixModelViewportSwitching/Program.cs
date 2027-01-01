using DqixAvalonia.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using DqixAvalonia;
using SkiaSharp;

var checks = 0;
void Assert(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    checks++;
    Console.WriteLine("PASS: " + name);
}

var handoff = new PreviewFrameHandoff();
var oldGeneration = handoff.BeginSelection();
Assert(handoff.IsThumbnailVisible, "selection shows its thumbnail while loading");
Assert(handoff.SetResolvedContext(oldGeneration, "large-rig"), "current selection resolves its renderer context");
var latestGeneration = handoff.BeginSelection();
Assert(handoff.IsThumbnailVisible, "rapid selection keeps the latest thumbnail visible");
Assert(!handoff.SetResolvedContext(oldGeneration, "large-rig"), "obsolete selection cannot install a renderer context");
Assert(!handoff.AcceptVisibleFrame(oldGeneration, "large-rig", true), "obsolete load cannot overwrite the latest selection");
Assert(!handoff.AcceptVisibleFrame(latestGeneration, "shared-variant", false), "blank first frame does not replace the thumbnail");
Assert(!handoff.AcceptVisibleFrame(latestGeneration, "large-rig", true), "wrong model frame does not replace the thumbnail");
Assert(handoff.SetResolvedContext(latestGeneration, "shared-variant"), "latest selection context is accepted");
Assert(handoff.AcceptVisibleFrame(latestGeneration, "shared-variant", true), "first visible frame for latest selection is accepted");
Assert(!handoff.IsThumbnailVisible, "accepted live frame replaces the thumbnail");

var parts = new ModelPartVisibilityState();
parts.Reset(new[] { true, true, false, true });
Assert(parts.Count == 4 && parts.IsVisible(0) && !parts.IsVisible(2), "part visibility starts from each mesh part's current state");
Assert(parts.SetVisible(1, false) && !parts.IsVisible(1), "one part can be hidden independently");
Assert(parts.IsVisible(0) && !parts.IsVisible(2) && parts.IsVisible(3), "changing one part preserves the others");
Assert(!parts.SetVisible(9, false), "out-of-range part selection is rejected");

Assert(ViewportExpansionShortcuts.Resolve(Key.F11, false, false, true) == ViewportExpansionAction.Expand,
    "F11 enters expanded viewport mode");
Assert(ViewportExpansionShortcuts.Resolve(Key.F11, false, true, true) == ViewportExpansionAction.Collapse,
    "F11 toggles expanded viewport mode off");
Assert(ViewportExpansionShortcuts.Resolve(Key.Escape, false, true, true) == ViewportExpansionAction.Collapse,
    "Escape leaves expanded viewport mode");
Assert(ViewportExpansionShortcuts.Resolve(Key.F11, true, false, true) == ViewportExpansionAction.None
    && ViewportExpansionShortcuts.Resolve(Key.Escape, true, true, true) == ViewportExpansionAction.None,
    "F11 and Escape are suppressed while text input has focus");

var captureRoot = "J:\\dqix-viewport-switching-2026-12-31";
Directory.CreateDirectory(captureRoot);
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
var expansionRoot = new Grid { RowDefinitions = new RowDefinitions("54,*") };
var normalSurface = new Grid { ColumnDefinitions = new ColumnDefinitions("150,200,*") };
Grid.SetRow(normalSurface, 1);
var normalSlot = new Grid();
Grid.SetColumn(normalSlot, 2);
normalSurface.Children.Add(normalSlot);
var expandedLayer = new Grid { IsVisible = false, ZIndex = 10 };
Grid.SetRowSpan(expandedLayer, 2);
var expandedSlot = new Grid();
expandedLayer.Children.Add(expandedSlot);
expansionRoot.Children.Add(normalSurface);
expansionRoot.Children.Add(expandedLayer);
var statefulViewportHost = new StatefulViewportHost
{
    CameraState = "yaw=31.5;zoom=4.2",
    AnimationState = "clip=Stand;frame=17;playing=true"
};
normalSlot.Children.Add(statefulViewportHost);
var expansionWindow = new Window { Content = expansionRoot, Width = 900, Height = 600, SystemDecorations = SystemDecorations.None };
expansionWindow.Position = new PixelPoint(-5000, -5000);
expansionWindow.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
expansionWindow.Measure(new Size(900, 600));
expansionWindow.Arrange(new Rect(0, 0, 900, 600));
var normalViewportBounds = statefulViewportHost.Bounds;
var cameraBeforeExpansion = statefulViewportHost.CameraState;
var animationBeforeExpansion = statefulViewportHost.AnimationState;
var expansionCoordinator = new ViewportExpansionCoordinator(normalSurface, expandedLayer, normalSlot, expandedSlot, statefulViewportHost);
Assert(expansionCoordinator.SetExpanded(true), "expanded mode moves the existing viewport host into the full-window layer");
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
expansionWindow.Measure(new Size(900, 600));
expansionWindow.Arrange(new Rect(0, 0, 900, 600));
Assert(statefulViewportHost.Bounds.Width > normalViewportBounds.Width
    && statefulViewportHost.Bounds.Height > normalViewportBounds.Height,
    "expanded mode grows the viewport render area beyond the normal workspace column");
Assert(ReferenceEquals(expandedSlot.Children.Single(), statefulViewportHost)
    && statefulViewportHost.CameraState == cameraBeforeExpansion
    && statefulViewportHost.AnimationState == animationBeforeExpansion,
    "expanded mode preserves the same host, camera state and active animation state");
Assert(expansionCoordinator.SetExpanded(false) && ReferenceEquals(normalSlot.Children.Single(), statefulViewportHost),
    "returning from expanded mode restores the same live viewport host");
expansionWindow.Close();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
Console.WriteLine($"MONSTER-VIEWPORT-SWITCHING|checks={checks}|handoff=latest-only|parts=independent|expanded=preserved");

using var thumbnailPixels = new SKBitmap(320, 220, SKColorType.Bgra8888, SKAlphaType.Premul);
using (var canvas = new SKCanvas(thumbnailPixels))
{
    canvas.Clear(new SKColor(26, 36, 48));
    using var body = new SKPaint { Color = new SKColor(126, 204, 165), IsAntialias = true };
    canvas.DrawRoundRect(new SKRect(120, 42, 200, 182), 28, 28, body);
    canvas.DrawCircle(160, 44, 28, body);
    using var accent = new SKPaint { Color = new SKColor(230, 168, 100), IsAntialias = true };
    canvas.DrawCircle(134, 82, 8, accent);
    canvas.DrawCircle(186, 82, 8, accent);
}
using var encoded = SKImage.FromBitmap(thumbnailPixels).Encode(SKEncodedImageFormat.Png, 100);
using var thumbnailStream = new MemoryStream(encoded.ToArray());
using var thumbnail = new Bitmap(thumbnailStream);
var viewport = new ModelViewport();
var offscreen = new Window { Content = viewport, Width = 900, Height = 600, SystemDecorations = SystemDecorations.None };
offscreen.Position = new PixelPoint(-5000, -5000);
offscreen.Show();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
offscreen.Measure(new Size(900, 600));
offscreen.Arrange(new Rect(0, 0, 900, 600));
viewport.PresentFrame(1, 1, new byte[] { 41, 32, 27, 255 }, "pending", "Baseline pre-thumbnail transition state.");
using (var target = new RenderTargetBitmap(new PixelSize(1350, 900), new Vector(144, 144)))
{
    target.Render(offscreen);
    target.Save(Path.Combine(captureRoot, "switch-before-blank-150.png"));
}
viewport.ShowSelectionThumbnail(thumbnail);
using (var target = new RenderTargetBitmap(new PixelSize(1350, 900), new Vector(144, 144)))
{
    target.Render(offscreen);
    target.Save(Path.Combine(captureRoot, "switch-thumbnail-pending-150.png"));
}

viewport.PresentFrame(320, 220, ConvertToBgra(thumbnailPixels), "synthetic", "Handoff display-state capture only; not an application model render.");
viewport.ShowLiveFrame();
Avalonia.Threading.Dispatcher.UIThread.RunJobs();
using (var target = new RenderTargetBitmap(new PixelSize(1350, 900), new Vector(144, 144)))
{
    target.Render(offscreen);
    target.Save(Path.Combine(captureRoot, "switch-live-frame-pending-state-150.png"));
}
offscreen.Close();
Console.WriteLine("CAPTURE|150-percent-logical-900x600|synthetic-state-only|J:\\dqix-viewport-switching-2026-12-31");

static byte[] ConvertToBgra(SKBitmap bitmap)
{
    var output = new byte[bitmap.Width * bitmap.Height * 4];
    for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var color = bitmap.GetPixel(x, y);
            var offset = (y * bitmap.Width + x) * 4;
            output[offset] = color.Blue;
            output[offset + 1] = color.Green;
            output[offset + 2] = color.Red;
            output[offset + 3] = color.Alpha;
        }
    return output;
}

sealed class StatefulViewportHost : Control
{
    public string CameraState { get; set; } = "";
    public string AnimationState { get; set; } = "";
}
