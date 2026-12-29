using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace DqixAvalonia.Views;

/// <summary>Hosts the existing WinForms model browser, including its software renderer and controls.</summary>
public sealed class ModelBrowserNativeHost : NativeControlHost
{
    private readonly DqixModelBrowser _browser;
    private IntPtr _nativeHandle;

    public ModelBrowserNativeHost(DqixModelBrowser browser)
    {
        _browser = browser;
        ClipToBounds = true;
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _browser.Dock = System.Windows.Forms.DockStyle.Fill;
        _browser.CreateControl();
        var handle = _browser.Handle;
        if (parent.Handle != IntPtr.Zero)
        {
            SetParent(handle, parent.Handle);
        }

        _nativeHandle = handle;
        return new PlatformHandle(handle, "HWND");
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var arranged = base.ArrangeOverride(finalSize);
        if (_nativeHandle != IntPtr.Zero)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            var origin = topLevel is null ? null : this.TranslatePoint(new Point(0, 0), topLevel);
            if (origin is null)
            {
                return arranged;
            }

            var scale = topLevel?.RenderScaling ?? 1.0;
            var x = (int)Math.Round(origin.Value.X * scale);
            var y = (int)Math.Round(origin.Value.Y * scale);
            var width = Math.Max(1, (int)Math.Round(arranged.Width * scale));
            var height = Math.Max(1, (int)Math.Round(arranged.Height * scale));
            _browser.Size = new System.Drawing.Size(width, height);
            SetWindowPos(_nativeHandle, IntPtr.Zero, x, y, width, height, SwpNoZOrder | SwpNoActivate);
        }

        return arranged;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (control.Handle != IntPtr.Zero)
        {
            SetParent(control.Handle, IntPtr.Zero);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
