using System.Runtime.InteropServices;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace DqixAvalonia.Controls;
/// <summary>Shared preview settings seam. The renderer session owns these settings and their camera math.</summary>
public enum ModelViewportProjectionMode
{
    Perspective,
    Orthographic
}

/// <summary>
/// Implemented by the model preview session when its GPU settings API is available. Avalonia UI must
/// forward these choices here instead of implementing a second projection or background path.
/// </summary>
public interface IModelViewportSessionSettings
{
    void SetViewportBackground(byte r, byte g, byte b);
    void SetProjectionMode(ModelViewportProjectionMode mode, double orthographicHeight);
}

public enum ViewportExpansionAction
{
    None,
    Expand,
    Collapse
}

/// <summary>Keyboard policy shared by the window handler and the ROM-free expansion test.</summary>
public static class ViewportExpansionShortcuts
{
    public static ViewportExpansionAction Resolve(Key key, bool textInputFocused, bool isExpanded, bool canExpand)
    {
        if (textInputFocused) return ViewportExpansionAction.None;
        if (key == Key.F11 && canExpand)
            return isExpanded ? ViewportExpansionAction.Collapse : ViewportExpansionAction.Expand;
        if (key == Key.Escape && isExpanded) return ViewportExpansionAction.Collapse;
        return ViewportExpansionAction.None;
    }
}

/// <summary>Moves one live viewport host between its normal slot and a full-window overlay.</summary>
public sealed class ViewportExpansionCoordinator
{
    private readonly Control _normalSurface;
    private readonly Control _expandedLayer;
    private readonly Panel _normalSlot;
    private readonly Panel _expandedSlot;
    private readonly Control _viewportHost;

    public bool IsExpanded { get; private set; }

    public ViewportExpansionCoordinator(Control normalSurface, Control expandedLayer, Panel normalSlot,
        Panel expandedSlot, Control viewportHost)
    {
        _normalSurface = normalSurface ?? throw new ArgumentNullException(nameof(normalSurface));
        _expandedLayer = expandedLayer ?? throw new ArgumentNullException(nameof(expandedLayer));
        _normalSlot = normalSlot ?? throw new ArgumentNullException(nameof(normalSlot));
        _expandedSlot = expandedSlot ?? throw new ArgumentNullException(nameof(expandedSlot));
        _viewportHost = viewportHost ?? throw new ArgumentNullException(nameof(viewportHost));
    }

    public bool SetExpanded(bool expanded)
    {
        if (expanded == IsExpanded) return true;
        var source = expanded ? _normalSlot : _expandedSlot;
        var target = expanded ? _expandedSlot : _normalSlot;
        if (!source.Children.Contains(_viewportHost)) return false;
        source.Children.Remove(_viewportHost);
        target.Children.Add(_viewportHost);
        _normalSurface.IsVisible = !expanded;
        _expandedLayer.IsVisible = expanded;
        IsExpanded = expanded;
        return true;
    }
}

public sealed class PreviewFrameHandoff
{
    private long _generation;
    private string _contextId = "";
    private bool _thumbnailVisible;

    public bool IsThumbnailVisible => _thumbnailVisible;
    public long BeginSelection() { _contextId = ""; _thumbnailVisible = true; return Interlocked.Increment(ref _generation); }
    public bool SetResolvedContext(long generation, string contextId)
    {
        if (generation != Volatile.Read(ref _generation) || string.IsNullOrWhiteSpace(contextId)) return false;
        _contextId = contextId;
        return true;
    }
    public bool AcceptVisibleFrame(long generation, string? contextId, bool hasVisibleGeometry)
    {
        var accepted = generation == Volatile.Read(ref _generation) && hasVisibleGeometry
            && !string.IsNullOrEmpty(_contextId) && StringComparer.Ordinal.Equals(_contextId, contextId);
        if (accepted) _thumbnailVisible = false;
        return accepted;
    }
}

public sealed class ModelPartVisibilityState
{
    private bool[] _visible = Array.Empty<bool>();
    public int Count => _visible.Length;
    public int SelectedIndex { get; private set; } = -1;
    public void Reset(IEnumerable<bool> visible)
    {
        _visible = visible.ToArray();
        if (SelectedIndex < 0 || SelectedIndex >= _visible.Length) SelectedIndex = -1;
    }
    public void ClearSelection() => SelectedIndex = -1;
    public bool IsVisible(int index) => index >= 0 && index < _visible.Length && _visible[index];
    public bool Select(int index)
    {
        if (index < 0 || index >= _visible.Length) return false;
        SelectedIndex = index;
        return true;
    }
    public bool SetVisible(int index, bool visible)
    {
        if (index < 0 || index >= _visible.Length) return false;
        _visible[index] = visible;
        return true;
    }
    public void ShowAll() => Array.Fill(_visible, true);
    public void ShowOnly(int index)
    {
        if (index < 0 || index >= _visible.Length) return;
        Array.Fill(_visible, false);
        _visible[index] = true;
        SelectedIndex = index;
    }
}

/// <summary>Copies renderer frames into an Avalonia-owned bitmap and displays their backend provenance.</summary>
public sealed class ModelViewport : Control
{
    private WriteableBitmap? _frame;
    private byte[]? _lastPixels;
    private Avalonia.Media.Imaging.Bitmap? _selectionThumbnail;
    private bool _showSelectionThumbnail;
    private string _backend = "unavailable";
    private string _reason = "No renderer frame has been presented.";

    public string Backend => _backend;
    public string Reason => _reason;

    public void ShowSelectionThumbnail(Avalonia.Media.Imaging.Bitmap? thumbnail)
    {
        _selectionThumbnail = thumbnail;
        _showSelectionThumbnail = thumbnail is not null;
        InvalidateVisual();
    }

    public void ShowLiveFrame()
    {
        _showSelectionThumbnail = false;
        InvalidateVisual();
    }

    public void PresentFrame(int width, int height, ReadOnlyMemory<byte> bgraPixels, string backend, string reason)
    {
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            throw new ArgumentOutOfRangeException(nameof(width), "Frame dimensions must be between 1 and 8192 pixels.");
        var expectedBytes = checked(width * height * 4);
        if (bgraPixels.Length != expectedBytes)
            throw new ArgumentException($"Expected {expectedBytes} BGRA bytes for {width}x{height}; received {bgraPixels.Length}.", nameof(bgraPixels));

        if (_frame is null || _frame.PixelSize.Width != width || _frame.PixelSize.Height != height)
        {
            _frame?.Dispose();
            // The renderer exposes System.Drawing Format32bppArgb bytes, which are straight alpha.
            _frame = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        }

        var copy = bgraPixels.ToArray();
        _lastPixels = copy;
        using (var locked = _frame.Lock())
        {
            var rowBytes = checked(width * 4);
            for (var row = 0; row < height; row++)
                Marshal.Copy(copy, row * rowBytes, IntPtr.Add(locked.Address, row * locked.RowBytes), rowBytes);
        }

        _backend = string.IsNullOrWhiteSpace(backend) ? "unknown" : backend.Trim();
        _reason = string.IsNullOrWhiteSpace(reason) ? "No backend reason was supplied." : reason.Trim();
        InvalidateVisual();
    }

    public bool SavePng(string path)
    {
        if (_frame is null || _lastPixels is null) return false;
        using var bitmap = new SKBitmap(_frame.PixelSize.Width, _frame.PixelSize.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        System.Runtime.InteropServices.Marshal.Copy(_lastPixels, 0, bitmap.GetPixels(), _lastPixels.Length);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(path);
        data.SaveTo(stream);
        return true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        context.FillRectangle(new SolidColorBrush(Color.Parse("#1B2029")), bounds);

        if (_frame is not null && bounds.Width > 0 && bounds.Height > 0)
        {
            // The producer renders at device-pixel dimensions for this control. Drawing to the
            // complete logical bounds also covers fractional-DPI rounding without leaving seams.
            context.DrawImage(_frame, new Rect(0, 0, _frame.PixelSize.Width, _frame.PixelSize.Height), bounds);
        }

        if (_showSelectionThumbnail && _selectionThumbnail is not null && bounds.Width > 0 && bounds.Height > 0
            && _selectionThumbnail.Size.Width > 0 && _selectionThumbnail.Size.Height > 0)
        {
            var size = _selectionThumbnail.Size;
            var scale = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
            var width = size.Width * scale;
            var height = size.Height * scale;
            var destination = new Rect((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height);
            context.DrawImage(_selectionThumbnail, destination);
        }

    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _frame?.Dispose();
        _frame = null;
    }
}
