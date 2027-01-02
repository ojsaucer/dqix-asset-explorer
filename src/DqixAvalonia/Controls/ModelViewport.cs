using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Dqix.Rendering;

namespace DqixAvalonia.Controls;

public sealed class PreviewFrameHandoff
{
    private readonly object _gate = new();
    private long _generation;
    private string _contextId = "";
    private bool _thumbnailVisible;

    public bool IsThumbnailVisible { get { lock (_gate) return _thumbnailVisible; } }
    public long BeginSelection()
    {
        lock (_gate)
        {
            _contextId = "";
            _thumbnailVisible = true;
            return ++_generation;
        }
    }
    public bool SetResolvedContext(long generation, string contextId)
    {
        lock (_gate)
        {
            if (generation != _generation || string.IsNullOrWhiteSpace(contextId)) return false;
            _contextId = contextId;
            return true;
        }
    }
    public bool AcceptVisibleFrame(long generation, string? contextId, bool hasVisibleGeometry)
    {
        lock (_gate)
        {
            var accepted = generation == _generation && hasVisibleGeometry
                && !string.IsNullOrEmpty(_contextId) && StringComparer.Ordinal.Equals(_contextId, contextId);
            if (accepted) _thumbnailVisible = false;
            return accepted;
        }
    }
}

/// <summary>Copies renderer frames into an Avalonia-owned bitmap and displays their backend provenance.</summary>
public sealed class ModelViewport : Control
{
    private WriteableBitmap? _frame;
    private DqixOpenGlViewportRenderer? _gpuRenderer;
    private RenderScene? _nativeModelScene;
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

    /// <summary>Renders through the shared OpenGL backend; a context failure is reported without a software fallback.</summary>
    public bool TryRenderGpu(RenderScene scene, RenderCamera camera, RenderFrameOptions options)
    {
        _gpuRenderer ??= new DqixOpenGlViewportRenderer();
        if (!_gpuRenderer.TryRender(scene, camera, options, out var result) || result?.PixelsRgba is not { Length: > 0 } rgba)
        {
            _backend = "OpenGL unavailable";
            _reason = _gpuRenderer.Status;
            InvalidateVisual();
            return false;
        }

        var bgra = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            bgra[i] = rgba[i + 2];
            bgra[i + 1] = rgba[i + 1];
            bgra[i + 2] = rgba[i];
            bgra[i + 3] = rgba[i + 3];
        }
        PresentFrame(result.Width, result.Height, bgra, "OpenGL", _gpuRenderer.Status);
        return true;
    }

    public bool TryLoadAndRenderNativeModel(string path)
    {
        try
        {
            _nativeModelScene = DqixNsbmdSceneBuilder.Load(path);
            return RenderNativeModelScene();
        }
        catch (Exception error)
        {
            _backend = "Native model unavailable";
            _reason = error.GetBaseException().Message;
            InvalidateVisual();
            return false;
        }
    }

    public bool TryRenderNativeScene(RenderScene scene)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        _nativeModelScene = scene;
        return RenderNativeModelScene();
    }

    public bool TryLoadAndRenderNativeResource(string workspace, string semanticRelativePath)
    {
        try
        {
            _nativeModelScene = DqixNsbmdSceneBuilder.LoadWorkspaceResource(workspace, semanticRelativePath);
            return RenderNativeModelScene();
        }
        catch (Exception error)
        {
            _backend = "Native model unavailable";
            _reason = error.GetBaseException().Message;
            InvalidateVisual();
            return false;
        }
    }

    public bool RenderNativeModelScene()
    {
        if (_nativeModelScene is null) return false;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var width = Math.Clamp((int)Math.Round(Math.Max(1, Bounds.Width) * scale), 1, 2048);
        var height = Math.Clamp((int)Math.Round(Math.Max(1, Bounds.Height) * scale), 1, 2048);
        var aspect = width / (float)height;
        var radius = Math.Max(0.001f, _nativeModelScene.BoundsRadius);
        var distance = (float)PreviewCameraMath.FitDistance(radius, aspect);
        var camera = RenderCamera.FromOrbit(_nativeModelScene.BoundsCenter, radius, distance, 0.5f, 0.15f, 45f,
            Math.Max(0.0001f, radius * 0.01f), Math.Max(radius * 100f, distance + radius), width, height);
        var options = new RenderFrameOptions { Width = width, Height = height, DrawTextured = true, BackgroundR = 28, BackgroundG = 32, BackgroundB = 42 };
        return TryRenderGpu(_nativeModelScene, camera, options);
    }

    public void ClearFrame()
    {
        _frame?.Dispose();
        _frame = null;
        _backend = "unavailable";
        _reason = "No renderer frame has been presented.";
        InvalidateVisual();
    }

    /// <summary>Clears scene and visible frame, and releases the renderer's GPU context and resources.</summary>
    public void ResetSceneAndTarget()
    {
        _nativeModelScene = null;
        _selectionThumbnail = null;
        _showSelectionThumbnail = false;
        _gpuRenderer?.Reset();
        ClearFrame();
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
            context.DrawImage(_selectionThumbnail,
                new Rect((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height));
        }

    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _frame?.Dispose();
        _frame = null;
        _gpuRenderer?.Dispose();
        _gpuRenderer = null;
    }
}
