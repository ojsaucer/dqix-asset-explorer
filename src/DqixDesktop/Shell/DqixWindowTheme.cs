using System;
using System.Runtime.InteropServices;

/// <summary>
/// Asks Windows to draw its own parts of this window in dark mode: the title bar and the common
/// controls it owns, such as scroll bars and edit borders.
///
/// The display theme changes the app's own colours, but Windows keeps painting scroll bars and the
/// window frame in the light system colours. This one call tells Windows the window is dark. Nothing
/// here changes a control, a value or an export; it is a frame colour request that Windows may ignore
/// on an older build, so every call is best effort.
/// </summary>
public static class DqixWindowTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // Undocumented but long-stable uxtheme entry point: lets a window opt in to dark mode for the
    // themed parts Windows draws for it.
    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
    private static extern int SetPreferredAppModeForWindow(IntPtr window, bool allowDark);

    public static void Apply(IntPtr window, bool dark)
    {
        if (window == IntPtr.Zero) return;
        int value = dark ? 1 : 0;
        try { DwmSetWindowAttribute(window, DwmUseImmersiveDarkMode, ref value, sizeof(int)); }
        catch (Exception) { }
        try { DwmSetWindowAttribute(window, DwmUseImmersiveDarkModeBefore20H1, ref value, sizeof(int)); }
        catch (Exception) { }
        try { SetPreferredAppModeForWindow(window, dark); }
        catch (Exception) { }
    }
}
