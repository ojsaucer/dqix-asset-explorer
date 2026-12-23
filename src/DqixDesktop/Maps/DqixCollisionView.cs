using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A wireframe view of one area's collision (.col2) surface.
//
// It draws the triangles the reader proves: world position = vertex * 2^shift / 4096, y up, winding
// as stored. The nibble box is never used to move a vertex. The view is isometric so a flat surface
// still reads as a surface, and it is a plain Control with no dependency on the viewer, so a headless
// run can render it to a bitmap and save a PNG.
public sealed class DqixCollisionView : Control
{
    DqixCollision collision;
    int highlightRow = -1, highlightColumn = -1;

    public DqixCollisionView()
    {
        Name = "CollisionView";
        BackColor = Color.FromArgb(24, 26, 32);
        DoubleBuffered = true;
        ShowCollision = true;
    }

    // The toggle the Maps panel uses: off draws the model view alone, on draws the wireframe over it.
    public bool ShowCollision { get; set; }

    public DqixCollision Collision
    {
        get { return collision; }
        set { collision = value; Invalidate(); }
    }

    public int HighlightRow { get { return highlightRow; } }
    public int HighlightColumn { get { return highlightColumn; } }

    // Hover: the cell under the pointer, or none. The cell's own triangles are drawn in a second
    // colour, so a reader can see which triangles a collision query would return.
    public void HighlightCell(int row, int column)
    {
        if (row == highlightRow && column == highlightColumn) return;
        highlightRow = row; highlightColumn = column;
        Invalidate();
    }

    public void ClearHighlight() { HighlightCell(-1, -1); }

    public string StatusText()
    {
        if (collision == null) return "Collision: no area loaded.";
        if (!ShowCollision) return "Collision: hidden. " + collision.Summary();
        string text = collision.Summary();
        DqixCollisionCell cell = collision.CellAt(highlightRow, highlightColumn);
        if (cell != null) text += " Cell " + cell.Row + "," + cell.Column + ": " + cell.Count + " triangle(s).";
        return text;
    }

    public Bitmap RenderToBitmap()
    {
        return RenderToBitmap(Math.Max(1, Width), Math.Max(1, Height));
    }

    public Bitmap RenderToBitmap(int width, int height)
    {
        int w = Math.Max(1, width), h = Math.Max(1, height);
        Bitmap bitmap = new Bitmap(w, h);
        using (Graphics graphics = Graphics.FromImage(bitmap)) Draw(graphics, w, h);
        return bitmap;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Draw(e.Graphics, Width, Height);
    }

    void Draw(Graphics graphics, int width, int height)
    {
        graphics.Clear(BackColor);
        if (collision == null || !ShowCollision || collision.Triangles.Count == 0) return;
        float minX = Single.MaxValue, minY = Single.MaxValue, minZ = Single.MaxValue;
        float maxX = Single.MinValue, maxY = Single.MinValue, maxZ = Single.MinValue;
        foreach (DqixCollisionTriangle triangle in collision.Triangles)
            for (int v = 0; v < 3; v++)
            {
                float x = triangle.World[v * 3], y = triangle.World[v * 3 + 1], z = triangle.World[v * 3 + 2];
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
                if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
            }
        // Isometric: x and z spread, y lifts. The scale fits the projected box into the control.
        float cos = 0.8660254f, sin = 0.5f;
        float spanX = (maxX - minX) * cos + (maxZ - minZ) * cos;
        float spanY = (maxX - minX) * sin + (maxZ - minZ) * sin + (maxY - minY);
        float scale = Math.Min((width - 16f) / Math.Max(1f, spanX), (height - 16f) / Math.Max(1f, spanY));
        if (scale <= 0 || Single.IsInfinity(scale)) scale = 1f;
        float offsetX = width / 2f - ((minX - minZ) * cos) * scale;
        float offsetY = height / 2f + ((minX + minZ) * sin - (minY + maxY) / 2f) * scale;
        PointF[] points = new PointF[3];
        using (Pen edge = new Pen(Color.FromArgb(120, 200, 255), 1f))
        using (Pen hot = new Pen(Color.FromArgb(255, 170, 60), 2f))
        {
            DqixCollisionCell cell = collision.CellAt(highlightRow, highlightColumn);
            HashSet<int> marked = new HashSet<int>();
            if (cell != null) foreach (int index in cell.Triangles) marked.Add(index);
            foreach (DqixCollisionTriangle triangle in collision.Triangles)
            {
                for (int v = 0; v < 3; v++)
                {
                    float x = triangle.World[v * 3], y = triangle.World[v * 3 + 1], z = triangle.World[v * 3 + 2];
                    points[v] = new PointF(offsetX + (x - z) * cos * scale, offsetY - ((x + z) * sin - y) * scale);
                }
                graphics.DrawPolygon(marked.Contains(triangle.Index) ? hot : edge, points);
            }
        }
    }
}
