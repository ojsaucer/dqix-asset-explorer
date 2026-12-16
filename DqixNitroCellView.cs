using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

// A small preview control for one cell animation frame. It is self-contained on purpose: the panel
// does not need to know how a cell is built. Bind the decoded cell bank, its NCGR tiles and its NCLR
// palette once, then ask for a sequence and a frame index.
//
//   DqixNitroCellView view = new DqixNitroCellView();
//   view.Bind(cellBank, tiles, palette);
//   view.ShowFrame(animation.Sequences[0], 2);
//
// Nothing is guessed. A frame that names a multi cell (sequence cell type 2) is refused with a reason,
// because a multi cell needs an NMCR bank and this ROM holds no NMCR file. A cell with no objects is an
// empty frame: it is drawn as nothing and said so. A missing tile or palette bank throws, and the
// message stays on the control instead of a half-drawn picture.
public sealed class DqixNitroCellView : UserControl
{
    DqixNitroResource bank;
    DqixGraphics.Tiles tiles;
    DqixGraphics.NitroPalette palette;
    DqixNitroSequence sequence;
    int frameIndex = -1;
    Bitmap picture;
    string status = "No cell bank is bound.";
    bool failed;
    bool staticCell;

    public DqixNitroCellView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(32, 32, 36);
        ForeColor = Color.FromArgb(230, 230, 230);
        TabStop = false;
        status = "No cell bank is bound.";
    }

    // The reader's own words: what is shown, or why nothing is.
    public string Status { get { return status; } }
    public bool Failed { get { return failed; } }
    public int FrameIndex { get { return frameIndex; } }
    public bool IsStaticCell { get { return staticCell && sequence == null; } }
    public int CellIndex
    {
        get
        {
            if (sequence == null)
                return staticCell && bank != null && frameIndex >= 0 && frameIndex < bank.Cells.Count ? frameIndex : -1;
            return frameIndex < 0 || frameIndex >= sequence.Frames.Count ? -1 : sequence.Frames[frameIndex].CellIndex;
        }
    }

    public void Bind(DqixNitroResource cellBank, DqixGraphics.Tiles characterGraphics, DqixGraphics.NitroPalette paletteSource)
    {
        bank = cellBank;
        tiles = characterGraphics;
        palette = paletteSource;
        sequence = null;
        frameIndex = -1;
        failed = false;
        staticCell = false;
        ClearPicture();
        if (bank == null) status = "No cell bank is bound.";
        else if (!bank.IsCell) status = "The bound resource is " + bank.Magic + ", not a cell bank.";
        else status = bank.CellCount + " cell(s) ready. Show a sequence and a frame.";
        Invalidate();
    }

    // Draws one frame of one sequence. Returns false when the frame cannot be drawn, with the reason
    // in Status; the control then shows that text and no picture.
    public bool ShowFrame(DqixNitroSequence animationSequence, int index)
    {
        sequence = animationSequence;
        frameIndex = index;
        failed = false;
        staticCell = false;
        ClearPicture();
        try
        {
            if (bank == null) throw new InvalidDataException("Bind a cell bank first.");
            if (tiles == null || palette == null) throw new InvalidDataException("Bind the NCGR tiles and the NCLR palette first.");
            if (!bank.IsCell) throw new InvalidDataException("The bound resource is " + bank.Magic + ", not a cell bank.");
            if (animationSequence == null) throw new InvalidDataException("There is no sequence to show.");
            if (!animationSequence.Valid) throw new InvalidDataException("Sequence " + animationSequence.Index + " was not decoded: " + animationSequence.Reason);
            if (animationSequence.CellType == 2) throw new InvalidDataException("Sequence " + animationSequence.Index + " animates multi cells (cell type 2). A multi cell needs an NMCR bank, and this ROM holds no NMCR file.");
            if (animationSequence.CellType != 1) throw new InvalidDataException("Sequence " + animationSequence.Index + " has cell type " + animationSequence.CellType + ", which is not a single cell.");
            if (index < 0 || index >= animationSequence.Frames.Count) throw new InvalidDataException("Frame " + index + " is outside the " + animationSequence.Frames.Count + " frame(s) of sequence " + animationSequence.Index + ".");
            DqixNitroFrame frame = animationSequence.Frames[index];
            if (frame.CellIndex < 0 || frame.CellIndex >= bank.Cells.Count) throw new InvalidDataException("Frame " + index + " names cell " + frame.CellIndex + ", which the bank does not hold.");
            DqixNitroCellEntry cell = bank.Cells[frame.CellIndex];
            if (!cell.Valid) throw new InvalidDataException("Cell " + frame.CellIndex + " was not decoded: " + cell.Reason);
            if (cell.Width <= 0 || cell.Height <= 0)
            {
                // An empty cell is a real frame: it draws nothing, and the control says so.
                status = "Frame " + index + " shows cell " + frame.CellIndex + ", which has no objects, so the frame is empty.";
                Invalidate();
                return true;
            }
            picture = DqixNitroCellRaster.Compose(cell, tiles, palette);
            status = "Frame " + index + " of " + animationSequence.Frames.Count + " shows cell " + frame.CellIndex
                + " (" + frame.Duration + " tick(s) at 60 Hz), " + cell.Objects.Count + " object(s), "
                + cell.Width + "x" + cell.Height + " pixel(s).";
            Invalidate();
            return true;
        }
        catch (Exception error)
        {
            failed = true;
            status = error.Message;
            ClearPicture();
            Invalidate();
            return false;
        }
    }

    // Draws one decoded cell directly when the package has no NANR sequence. No frame timing is
    // claimed: this is a static cell preview, not an animation frame.
    public bool ShowCell(int index)
    {
        sequence = null;
        frameIndex = index;
        failed = false;
        staticCell = true;
        ClearPicture();
        try
        {
            if (bank == null) throw new InvalidDataException("Bind a cell bank first.");
            if (tiles == null || palette == null) throw new InvalidDataException("Bind the NCGR tiles and the NCLR palette first.");
            if (!bank.IsCell) throw new InvalidDataException("The bound resource is " + bank.Magic + ", not a cell bank.");
            if (index < 0 || index >= bank.Cells.Count) throw new InvalidDataException("Cell " + index + " is outside the " + bank.Cells.Count + " cell(s) of the bank.");
            DqixNitroCellEntry cell = bank.Cells[index];
            if (!cell.Valid) throw new InvalidDataException("Cell " + index + " was not decoded: " + cell.Reason);
            if (cell.Width <= 0 || cell.Height <= 0)
            {
                status = "Static cell " + index + " has no objects, so the cell is empty (no NANR sequence in this package; no timing is claimed).";
                Invalidate();
                return true;
            }
            picture = DqixNitroCellRaster.Compose(cell, tiles, palette);
            status = "Static cell " + index + " (no NANR sequence in this package), " + cell.Objects.Count + " object(s), "
                + cell.Width + "x" + cell.Height + " pixel(s). No frame timing is claimed.";
            Invalidate();
            return true;
        }
        catch (Exception error)
        {
            failed = true;
            status = error.Message;
            ClearPicture();
            Invalidate();
            return false;
        }
    }

    // A copy of the bitmap the control currently displays, or null when the frame is empty or refused.
    public Bitmap RenderFrameBitmap()
    {
        return picture == null ? null : new Bitmap(picture);
    }

    // The next frame, for a host timer. Loop mode 1 and 3 stop at the last frame; 2 and 4 wrap.
    public bool Step()
    {
        if (sequence == null || !sequence.Valid || sequence.Frames.Count == 0) return false;
        int next = frameIndex + 1;
        if (next >= sequence.Frames.Count)
        {
            if (sequence.LoopMode == 1 || sequence.LoopMode == 3) next = sequence.Frames.Count - 1;
            else next = 0;
        }
        return ShowFrame(sequence, next);
    }

    public void Clear()
    {
        sequence = null;
        frameIndex = -1;
        failed = false;
        staticCell = false;
        ClearPicture();
        status = bank == null ? "No cell bank is bound." : "Ready.";
        Invalidate();
    }

    void ClearPicture()
    {
        if (picture != null) { picture.Dispose(); picture = null; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        string caption = status ?? String.Empty;
        if (picture == null)
        {
            using (SolidBrush brush = new SolidBrush(failed ? Color.FromArgb(255, 170, 150) : ForeColor))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                Rectangle text = ClientRectangle;
                text.Inflate(-8, -8);
                graphics.DrawString(caption, Font, brush, text, format);
            }
            return;
        }
        // Whole-number scaling keeps the pixels crisp, the same rule the texture panel uses.
        int scale = Math.Max(1, Math.Min((ClientSize.Width - 8) / picture.Width, (ClientSize.Height - 24) / Math.Max(1, picture.Height)));
        int width = picture.Width * scale, height = picture.Height * scale;
        int left = Math.Max(0, (ClientSize.Width - width) / 2);
        int top = Math.Max(0, (ClientSize.Height - height - 16) / 2);
        InterpolationMode previous = graphics.InterpolationMode;
        PixelOffsetMode previousOffset = graphics.PixelOffsetMode;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(picture, new Rectangle(left, top, width, height));
        graphics.InterpolationMode = previous;
        graphics.PixelOffsetMode = previousOffset;
        using (SolidBrush brush = new SolidBrush(ForeColor))
            graphics.DrawString(caption, Font, brush, new Rectangle(4, ClientSize.Height - 18, Math.Max(1, ClientSize.Width - 8), 16));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClearPicture();
        base.Dispose(disposing);
    }
}
