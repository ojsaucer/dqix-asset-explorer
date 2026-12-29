using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

namespace DqixAvalonia.Views;

/// <summary>Hosts the existing WinForms model browser, including its software renderer and controls.</summary>
public sealed class ModelBrowserNativeHost : NativeControlHost
{
    private readonly DqixModelBrowser _browser;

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

        return new PlatformHandle(handle, "HWND");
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
}
