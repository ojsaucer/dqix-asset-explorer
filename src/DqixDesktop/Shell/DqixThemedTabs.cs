using System;
using System.Drawing;
using System.Windows.Forms;

/// <summary>
/// A tab control whose page frame takes the window's colour.
///
/// Windows draws the frame around a tab page in the system window colour, which is white, so a dark
/// window showed a bright one-pixel line along the page edges. This control paints that frame again
/// in the colour the theme asks for, right after the system paints it. Nothing else changes: the same
/// tab pages, the same selection, the same events.
/// </summary>
public sealed class DqixThemedTabs : TabControl
{
    private Color frameColor = Color.Empty;

    /// <summary>The colour of the page frame. Empty keeps the system look.</summary>
    public Color FrameColor
    {
        get { return frameColor; }
        set
        {
            if (frameColor == value) return;
            frameColor = value;
            Invalidate();
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (frameColor.IsEmpty || !IsHandleCreated || IsDisposed) return;
        try
        {
            // WM_PAINT paints the live window. WM_PRINT and WM_PRINTCLIENT paint into a caller's
            // device context, which is also how the self-test pictures the window, so the frame must be
            // drawn in all three or a picture would show an edge the window no longer has.
            if (m.Msg == 0x000F)
            {
                using (Graphics g = Graphics.FromHwnd(Handle)) PaintFrame(g);
            }
            else if ((m.Msg == 0x0317 || m.Msg == 0x0318) && m.WParam != IntPtr.Zero)
            {
                using (Graphics g = Graphics.FromHdc(m.WParam)) PaintFrame(g);
            }
        }
        catch (Exception) { }
    }

    private void PaintFrame(Graphics g)
    {
        Rectangle page = DisplayRectangle;
        using (SolidBrush brush = new SolidBrush(frameColor))
        {
            // Four pixels, inside and outside the page edge: the system frame is drawn on the page
            // edge or just outside it, depending on the control style, and both sides must go.
            g.FillRectangle(brush, page.Left - 3, page.Top - 3, page.Width + 6, 4);
            g.FillRectangle(brush, page.Left - 3, page.Bottom - 1, page.Width + 6, 4);
            g.FillRectangle(brush, page.Left - 3, page.Top - 3, 4, page.Height + 6);
            g.FillRectangle(brush, page.Right - 1, page.Top - 3, 4, page.Height + 6);
        }
    }
}
