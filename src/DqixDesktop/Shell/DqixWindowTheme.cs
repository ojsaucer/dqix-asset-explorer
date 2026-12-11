using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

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

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string subApplication, string subIdList);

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

    /// <summary>
    /// Gives one native control the dark theme handle, which is the one call Windows needs to draw
    /// its own field, arrow and scroll bar in the dark set. Best effort: a control that keeps its light
    /// drawing is left as it is.
    /// </summary>
    public static void ApplyDarkControl(Control control)
    {
        if (control == null || !control.IsHandleCreated) return;
        try
        {
            // The window must allow dark mode for this control before its theme handle takes effect.
            // A drop-down and an edit field use their own dark theme class.
            SetPreferredAppModeForWindow(control.Handle, true);
            string themeName = control is ComboBox || control is TextBox ? "DarkMode_CFD" : "DarkMode_Explorer";
            SetWindowTheme(control.Handle, themeName, null);
            control.Invalidate();
        }
        catch (Exception) { }
    }

    /// <summary>Puts one control back to the standard theme handle.</summary>
    public static void ApplyLightControl(Control control)
    {
        if (control == null || !control.IsHandleCreated) return;
        try { SetWindowTheme(control.Handle, "", ""); }
        catch (Exception) { }
    }

    /// <summary>
    /// Applies the handle to every control of a kind Windows draws itself: a text field, a drop-down,
    /// a list, a grid and its scroll bar. The walk repeats because a section can create its panel later.
    /// </summary>
    public static void ApplyToControlTree(Control root, bool dark, int depth = 0)
    {
        if (root == null || depth > 12) return;
        // A spinner is not in this list on purpose. uxtheme has no dark spin class, so the dark
        // theme handle makes its own paint throw "Visual Style handle creation operation did not
        // succeed"; the spinner keeps the system colours instead, as the dark theme note records.
        if (root is ComboBox || root is TextBox || root is ListBox || root is ListView || root is TreeView ||
            root is DataGridView || root is ScrollBar || root is RichTextBox)
        {
            if (dark) ApplyDarkControl(root); else ApplyLightControl(root);
        }
        foreach (Control child in root.Controls) ApplyToControlTree(child, dark, depth + 1);
    }
}
