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
    private Color splitterColor = Color.Empty;

    /// <summary>Resizes that were dropped because the control had no room.</summary>
    public int NoRoomResizes { get; private set; }

    /// <summary>Resizes whose splitter paint GDI+ refused. A user never sees one of these.</summary>
    public int RefusedPaints { get; private set; }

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
