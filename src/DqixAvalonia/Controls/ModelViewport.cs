using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DqixAvalonia.Controls;

/// <summary>Copies renderer frames into an Avalonia-owned bitmap and displays their backend provenance.</summary>
public sealed class ModelViewport : Control
{
    private WriteableBitmap? _frame;
    private string _backend = "unavailable";
    private string _reason = "No renderer frame has been presented.";

    public string Backend => _backend;
    public string Reason => _reason;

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

    }

    public void ClearFrame()
    {
        _frame?.Dispose();
        _frame = null;
        _backend = "unavailable";
        _reason = "No renderer frame has been presented.";
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _frame?.Dispose();
        _frame = null;
    }
}
