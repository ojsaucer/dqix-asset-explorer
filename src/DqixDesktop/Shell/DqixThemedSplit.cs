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
