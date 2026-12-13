using System;
using System.Drawing;
using System.Windows.Forms;

/// <summary>
/// A split container whose splitter bar takes the window's colour.
///
/// Windows paints the splitter in the system control colour, which is a bright one-pixel line beside a
/// dark pane. This control fills the splitter rectangle in the colour the theme asks for. The pane
/// sizes, the drag behaviour and the two panels are unchanged.
/// </summary>
public sealed class DqixThemedSplit : SplitContainer
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    private bool windowShown;
    private bool layoutQueued;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WatchForm();
    }

    // The window is shown once, and its Shown event is the first moment Windows can paint into it.
    private void WatchForm()
    {
        Form form = FindForm();
        if (form == null || windowShown) return;
        if (form.Visible) { windowShown = true; return; }
        form.Shown += OnFormShown;
    }

    private void OnFormShown(object sender, EventArgs e)
    {
        Form form = sender as Form;
        if (form != null) form.Shown -= OnFormShown;
        windowShown = true;
        QueueLayout();
    }

    // A layout that was held back still has to happen: it is queued on the message loop, which runs it
    // after the message that asked for it, so a resize storm cannot stack layouts.
    private void QueueLayout()
    {
        if (layoutQueued || !IsHandleCreated || IsDisposed) return;
        layoutQueued = true;
        try
        {
            BeginInvoke((Action)delegate
            {
                layoutQueued = false;
                if (!IsDisposed && windowShown) PerformLayout();
            });
        }
        catch (InvalidOperationException) { layoutQueued = false; }
    }

    private Color splitterColor = Color.Empty;

    /// <summary>Resizes that were dropped because the control had no room.</summary>
    public int NoRoomResizes { get; private set; }

    /// <summary>Resizes whose splitter paint GDI+ refused. A user never sees one of these.</summary>
    public int RefusedPaints { get; private set; }

    /// <summary>Layouts held back because the window was not on screen yet.</summary>
    public int DeferredLayouts { get; private set; }

    /// <summary>The colour of the splitter bar. Empty keeps the system look.</summary>
    public Color SplitterColor
    {
        get { return splitterColor; }
        set
        {
            if (splitterColor == value) return;
            splitterColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Windows repaints the splitter bar from the resize handler, and GDI+ refuses that paint when the
    /// bar has no room: it throws a generic ExternalException from RepaintSplitterRect. A window that is
    /// created hidden or squeezed to nothing hits that path at startup, so the layout call is made only
    /// when the control has room, and a refused paint is dropped, never shown to the user.
    /// </summary>
    protected override void OnResize(EventArgs e)
    {
        if (Width <= 0 || Height <= 0) { NoRoomResizes++; return; }
        try { base.OnResize(e); }
        catch (System.Runtime.InteropServices.ExternalException) { RefusedPaints++; }
    }

    /// <summary>
    /// Lays the panes out, but only while Windows can paint the window this control is on.
    ///
    /// A split lays its panels and its splitter bar out in one call, and it paints that bar inside the
    /// layout, from the window's device context. When Windows is not drawing the window, that context has
    /// no surface to draw on: GDI+ refuses the fill with "A generic error occurred in GDI+" from
    /// SplitContainer.RepaintSplitterRect, and the process ends before the window appears. A displayed
    /// desktop hides the fault; a desktop that Windows is not displaying (the private desktop a test
    /// harness uses, or a locked screen) has no surface at all, so the start always died there.
    ///
    /// Nothing can be seen while the window is not drawn, so the layout waits: for the form's Shown event,
    /// which runs after Windows puts the window on screen, and for a tab page that is not selected to
    /// become visible. Windows lays the control out again in both cases, and that pass paints.
    /// </summary>
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (!windowShown) { DeferredLayouts++; QueueLayout(); return; }
        // A split on a tab page that is not selected has a window Windows is not drawing. Its device
        // context has no surface, so the bar paint inside this layout is refused the same way. Windows
        // lays the control out again when its page is selected, and that pass paints.
        if (IsHandleCreated && !IsWindowVisible(Handle)) { DeferredLayouts++; return; }
        base.OnLayout(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (e == null || e.Graphics == null || splitterColor.IsEmpty) return;
        try
        {
            using (SolidBrush brush = new SolidBrush(splitterColor))
            {
                e.Graphics.FillRectangle(brush, SplitterRectangle);
                // The one pixel on each side of the bar belongs to the panes' edge, and Windows draws
                // it in the same light colour.
                Rectangle bar = SplitterRectangle;
                if (Orientation == Orientation.Vertical)
                {
                    e.Graphics.FillRectangle(brush, bar.Left - 1, bar.Top, 1, bar.Height);
                    e.Graphics.FillRectangle(brush, bar.Right, bar.Top, 1, bar.Height);
                }
                else
                {
                    e.Graphics.FillRectangle(brush, bar.Left, bar.Top - 1, bar.Width, 1);
                    e.Graphics.FillRectangle(brush, bar.Left, bar.Bottom, bar.Width, 1);
                }
            }
        }
        catch (Exception) { }
    }
}
