using System;
using System.Drawing;
using System.Windows.Forms;

/// <summary>
/// The menu and the drop-down menus in the display theme.
///
/// The default menu renderer paints a light strip and light drop-downs whatever the window colors
/// are, so a dark window kept a white band at the top and white pop-ups. This renderer paints both
/// from the theme and draws its own text, arrow and check mark, so the drop-downs stay readable on
/// the dark surface. It changes no command: every item calls the same handler as before.
/// </summary>
public sealed class DqixMenuColors : ProfessionalColorTable
{
    private readonly DqixViewerTheme theme;

    public DqixMenuColors(DqixViewerTheme theme)
    {
        this.theme = theme;
        UseSystemColors = false;
    }

    private Color Surface { get { return theme.IsDark ? theme.ControlSurface : SystemColors.Control; } }
    private Color Popup { get { return theme.IsDark ? theme.Field : SystemColors.Window; } }
    private Color Highlight { get { return theme.Accent; } }

    public override Color MenuStripGradientBegin { get { return Surface; } }
    public override Color MenuStripGradientEnd { get { return Surface; } }
    public override Color ToolStripDropDownBackground { get { return Popup; } }
    public override Color ImageMarginGradientBegin { get { return Popup; } }
    public override Color ImageMarginGradientMiddle { get { return Popup; } }
    public override Color ImageMarginGradientEnd { get { return Popup; } }
    public override Color MenuBorder { get { return theme.Border; } }
    public override Color MenuItemBorder { get { return Highlight; } }
    public override Color MenuItemSelected { get { return Highlight; } }
    public override Color MenuItemSelectedGradientBegin { get { return Highlight; } }
    public override Color MenuItemSelectedGradientEnd { get { return Highlight; } }
    public override Color MenuItemPressedGradientBegin { get { return theme.Pressed; } }
    public override Color MenuItemPressedGradientMiddle { get { return theme.Pressed; } }
    public override Color MenuItemPressedGradientEnd { get { return theme.Pressed; } }
    public override Color SeparatorDark { get { return theme.Border; } }
    public override Color SeparatorLight { get { return theme.IsDark ? theme.ControlSurface : SystemColors.ControlLight; } }
    public override Color ToolStripGradientBegin { get { return Surface; } }
    public override Color ToolStripGradientMiddle { get { return Surface; } }
    public override Color ToolStripGradientEnd { get { return Surface; } }
    public override Color ToolStripBorder { get { return theme.Border; } }
    public override Color ButtonSelectedHighlight { get { return theme.Hover; } }
    public override Color ButtonSelectedHighlightBorder { get { return theme.Border; } }
    public override Color ButtonPressedHighlight { get { return theme.Pressed; } }
    public override Color ButtonPressedHighlightBorder { get { return theme.Border; } }
    public override Color CheckBackground { get { return Popup; } }
    public override Color CheckSelectedBackground { get { return Popup; } }
    public override Color CheckPressedBackground { get { return Popup; } }
}

/// <summary>Draws menu text, arrows and check marks in the theme so a dark drop-down stays readable.</summary>
public sealed class DqixMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly DqixViewerTheme theme;

    public DqixMenuRenderer(DqixViewerTheme theme)
        : base(new DqixMenuColors(theme))
    {
        this.theme = theme;
        RoundedEdges = false;
    }

    private Color Muted { get { return theme.IsDark ? Color.FromArgb(148, 152, 160) : SystemColors.GrayText; } }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e != null && e.Item != null)
            e.TextColor = e.Item.Enabled ? theme.Text : Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        if (e != null && e.Item != null)
            e.ArrowColor = e.Item.Enabled ? theme.Text : Muted;
        base.OnRenderArrow(e);
    }

    // The default check mark is a dark glyph, which disappears on a dark pop-up. Draw a themed box
    // with a light tick instead, in the same place, so a checked item still reads as checked.
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e == null || e.Graphics == null) return;
        Rectangle box = e.ImageRectangle;
        if (box.Width <= 2 || box.Height <= 2) box = new Rectangle(4, 4, 16, 16);
        using (SolidBrush back = new SolidBrush(theme.Accent))
            e.Graphics.FillRectangle(back, box);
        using (Pen edge = new Pen(theme.Border))
            e.Graphics.DrawRectangle(edge, box.Left, box.Top, box.Width - 1, box.Height - 1);
        using (Pen tick = new Pen(theme.SelectionText, 2f))
            e.Graphics.DrawLines(tick, new Point[]
            {
                new Point(box.Left + 4, box.Top + box.Height / 2),
                new Point(box.Left + box.Width / 2 - 1, box.Bottom - 5),
                new Point(box.Right - 4, box.Top + 4)
            });
    }
}
