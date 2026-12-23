using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class DqixContactSheet
{
    public sealed class Entry
    {
        public string Label, Path;
    }
    public sealed class Slot
    {
        public Rectangle Bounds, ImageBounds, LabelBounds;
    }
    public static Slot[] Write(Entry[] entries, string output, string title, int columns, int maximumZoom)
    {
        if (entries == null || entries.Length == 0 || entries.Length > 4096 ||
            columns < 1 || columns > 20 || maximumZoom < 1 || maximumZoom > 8)
            throw new ArgumentException("Invalid contact-sheet limits.");
        int cellWidth = 110, cellHeight = 76;
        using (var font = new Font(FontFamily.GenericMonospace, 8))
        {
            using (var measure = new Bitmap(1, 1))
            using (var graphics = Graphics.FromImage(measure))
            {
                foreach (Entry entry in entries)
                {
                    if (entry == null || entry.Label == null || entry.Label.Length > 160 ||
                        String.IsNullOrEmpty(entry.Path))
                        throw new ArgumentException("Invalid contact-sheet entry.");
                    using (var image = Image.FromFile(entry.Path))
                    {
                        if (image.Width > 4096 || image.Height > 4096)
                            throw new InvalidDataException("Contact-sheet image exceeds limits.");
                        cellWidth = Math.Max(cellWidth, Math.Max(image.Width + 12,
                            (int)Math.Ceiling(graphics.MeasureString(entry.Label, font).Width) + 12));
                        cellHeight = Math.Max(cellHeight, image.Height + 32);
                    }
                }
            }
            int rows = (entries.Length + columns - 1) / columns;
            int width = checked(columns * cellWidth), height = checked(rows * cellHeight + 36);
            if (width > 16384 || height > 16384 || (long)width * height > 32000000)
                throw new InvalidDataException("Contact-sheet canvas exceeds limits.");
            var slots = new List<Slot>();
            using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.FromArgb(48, 48, 48));
                graphics.DrawString(title ?? "", font, Brushes.White, new RectangleF(4, 4, width - 8, 28));
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                for (int i = 0; i < entries.Length; i++)
                {
                    int x = i % columns * cellWidth, y = i / columns * cellHeight + 36;
                    var slot = new Slot {
                        Bounds = new Rectangle(x, y, cellWidth, cellHeight),
                        LabelBounds = new Rectangle(x + 6, y + 2, cellWidth - 12, 18)
                    };
                    var state = graphics.Save();
                    try
                    {
                        graphics.SetClip(slot.Bounds);
                        graphics.DrawString(entries[i].Label, font, Brushes.White, slot.LabelBounds);
                        using (var image = Image.FromFile(entries[i].Path))
                        {
                            int zoom = Math.Min(maximumZoom, Math.Min((cellWidth - 12) / image.Width,
                                (cellHeight - 28) / image.Height));
                            if (zoom < 1) throw new InvalidDataException("Contact-sheet slot cannot contain its source image.");
                            slot.ImageBounds = new Rectangle(x + 6, y + 24, image.Width * zoom, image.Height * zoom);
                            graphics.DrawImage(image, slot.ImageBounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
                        }
                    }
                    finally { graphics.Restore(state); }
                    slots.Add(slot);
                }
                bitmap.Save(output, ImageFormat.Png);
            }
            return slots.ToArray();
        }
    }
}
