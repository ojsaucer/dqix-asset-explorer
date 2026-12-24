using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Area collision (.col2) resources.
//
// The whole file is proven: the layout comes from the game's own collider
// (ZevyaDev/dqix-decomp, src/Combat/Main/func_0204c030.cpp and func_02031188.cpp) and was tested on
// all 1,178 .col2 files of the retail ROM. See research/unidentified/14-col2-record-layout.md on the
// research/unidentified branch.
//
// Header, 60 bytes: type 3 at 0x00, grid shift at 0x04, the min corner (i16 x, y, z) at 0x08, the
// max corner at 0x0E, the triangle count at 0x14, the cell size at 0x18, columns at 0x1C, rows at
// 0x20, and the first section at 0x24.
//
// Section 1 (at 60): triangleCount records of 28 bytes. Twelve i16: three vertices, then a normal.
// The last 4 bytes are six 4-bit indices into those twelve shorts (0x18 low/high, 0x19 low/high,
// 0x1A low/high) that give the triangle's own min and max corner, plus a visited bit and seven bits
// at 0x1B. The seven bits reach the caller and no code read here uses them, so their meaning is open
// and this reader only exposes them.
//
// Section 2 (at w(0x28)): one u8 count per cell, padded to 4 bytes.
// Section 3 (at w(0x2C)): one u16 start per cell.
// Section 4 (at w(0x30)): the u16 triangle index list.
// Section 5 (at w(0x38)): w(0x34) records of 8 bytes; the collider never reads it, so its meaning is
// open and it is only counted.
//
// The cell count is (w(0x30) - w(0x2C)) / 2. It is NOT columns * rows: that formula matches 771 of
// 1,178 files, so it is never used here. The grid is staggered: cell = row * columns + column + row/2.
//
// World position = vertex * 2^shift / 4096. The scale is per file; a fixed 1/256 is wrong.
public sealed class DqixCollisionTriangle
{
    public int Index;
    // Raw i16 components: three vertices then the normal, in the order the unpacker reads them.
    public readonly int[] Vertices = new int[9];
    public readonly int[] Normal = new int[3];
    // The six nibbles, as indices into the twelve shorts, and the corners they name.
    public readonly int[] BoxIndices = new int[6];
    public readonly int[] BoxMin = new int[3];
    public readonly int[] BoxMax = new int[3];
    public bool Visited;
    // Bits 1..7 of the byte at 0x1B. Meaning open: the collider copies them out and nothing read
    // here uses them.
    public int Flags;
    // World coordinates, y up, in the same order as Vertices.
    public readonly float[] World = new float[9];
}

public sealed class DqixCollisionCell
{
    public int Index, Row, Column, Count, Start;
    public readonly List<int> Triangles = new List<int>();
}

public sealed class DqixCollision
{
    public const int MaxBytes = 16 * 1024 * 1024;
    public const int HeaderBytes = 60;
    public const int TriangleBytes = 28;

    public string Source;
    public int Type, Shift, TriangleCount, CellSize, Columns, Rows;
    public int MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
    public int Section1, Section2, Section3, Section4, Section5, TailCount;
    public int CellCount, IndexListEntries;
    public readonly List<DqixCollisionTriangle> Triangles = new List<DqixCollisionTriangle>();
    public readonly List<DqixCollisionCell> Cells = new List<DqixCollisionCell>();
    public readonly List<string> Open = new List<string>();

    // One world unit in the file's own scale: vertex * 2^shift / 4096.
    public float Unit { get { return (float)(1 << Shift) / 4096f; } }

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { return b[p] | (b[p + 1] << 8); }
    static int I16(byte[] b, int p) { return (short)(b[p] | (b[p + 1] << 8)); }
    static int I32(byte[] b, int p) { return b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24); }
    static int Align4(int value) { return (value + 3) & ~3; }
    static string F(float value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }

    // Every .col2 in the retail ROM is LZ10-wrapped (1,178 of 1,178). The reader accepts the stored
    // stream and the decoded body, so a caller never has to know which one it holds.
    public static DqixCollision Read(byte[] bytes, string source)
    {
        Need(bytes != null, "Rule 1 (type): there are no bytes to read.");
        if (bytes.Length >= 4 && bytes[0] == 0x10) bytes = DqixLzDecompressor.Decompress(bytes);
        Need(bytes != null, "Rule 1 (type): there are no bytes to read.");
        Need(bytes.Length >= HeaderBytes, "Rule 1 (type): " + bytes.Length + " byte(s) is too short for a 60-byte collision header.");
        Need(bytes.Length <= MaxBytes, "Collision size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        DqixCollision collision = new DqixCollision();
        collision.Source = source;
        collision.Type = I32(bytes, 0);
        Need(collision.Type == 3, "Rule 1 (type): the resource type is " + collision.Type + ", expected 3.");
        collision.Shift = I32(bytes, 4);
        Need(collision.Shift >= 0 && collision.Shift <= 5,
            "Rule 2 (shift): the grid shift is " + collision.Shift + ", outside the proven range 0..5.");
        collision.MinX = I16(bytes, 0x08); collision.MinY = I16(bytes, 0x0A); collision.MinZ = I16(bytes, 0x0C);
        collision.MaxX = I16(bytes, 0x0E); collision.MaxY = I16(bytes, 0x10); collision.MaxZ = I16(bytes, 0x12);
        collision.TriangleCount = I32(bytes, 0x14);
        collision.CellSize = I16(bytes, 0x18);
        collision.Columns = I32(bytes, 0x1C);
        collision.Rows = I32(bytes, 0x20);
        collision.Section1 = HeaderBytes;
        collision.Section2 = I32(bytes, 0x28);
        collision.Section3 = I32(bytes, 0x2C);
        collision.Section4 = I32(bytes, 0x30);
        collision.Section5 = I32(bytes, 0x38);
        collision.TailCount = I32(bytes, 0x34);

        Need(collision.TriangleCount >= 0 && collision.TriangleCount <= 1000000,
            "Rule 3 (size): the triangle count is " + collision.TriangleCount + ".");
        Need(collision.Section2 >= collision.Section1 && collision.Section3 >= collision.Section2
            && collision.Section4 >= collision.Section3 && collision.Section5 >= collision.Section4
            && collision.Section5 <= bytes.Length,
            "Rule 3 (size): the section offsets " + collision.Section1 + "/" + collision.Section2 + "/" + collision.Section3
            + "/" + collision.Section4 + "/" + collision.Section5 + " do not ascend inside " + bytes.Length + " byte(s).");
        Need(collision.Section1 + collision.TriangleCount * TriangleBytes == collision.Section2,
            "Rule 4 (section 1): " + collision.TriangleCount + " triangle(s) of 28 bytes end at "
            + (collision.Section1 + collision.TriangleCount * TriangleBytes) + ", but section 2 starts at " + collision.Section2 + ".");

        int cellBytes = collision.Section4 - collision.Section3;
        Need(cellBytes % 2 == 0, "Rule 5 (section 3): the cell-start array is " + cellBytes + " byte(s), not a whole number of u16.");
        collision.CellCount = cellBytes / 2;
        Need(collision.CellCount > 0, "Rule 5 (section 3): the cell-start array is empty.");
        int counts = collision.Section3 - collision.Section2;
        Need(counts == Align4(collision.CellCount),
            "Rule 5 (section 2): the count array is " + counts + " byte(s), expected align4(" + collision.CellCount + ") = " + Align4(collision.CellCount) + ".");
        int indexBytes = collision.Section5 - collision.Section4;
        Need(indexBytes % 2 == 0, "Rule 6 (index list): the index list is " + indexBytes + " byte(s), not a whole number of u16.");
        collision.IndexListEntries = indexBytes / 2;
        int tailBytes = bytes.Length - collision.Section5;
        Need(tailBytes == 8 * collision.TailCount,
            "Rule 9 (last block): the last block is " + tailBytes + " byte(s), expected 8 x " + collision.TailCount + ".");

        collision.ReadTriangles(bytes);
        collision.ReadCells(bytes);
        collision.Open.Add("the seven bits at 0x1B: the collider copies them out and no code read here uses them");
        collision.Open.Add("the last block (8-byte records): count and stride proven, meaning not in this chain");
        collision.Open.Add("the cell size at 0x18 and the unused pair at 0x1A: read by the collider without a testable rule");
        return collision;
    }

    void ReadTriangles(byte[] bytes)
    {
        float unit = Unit;
        for (int n = 0; n < TriangleCount; n++)
        {
            int at = Section1 + n * TriangleBytes;
            DqixCollisionTriangle triangle = new DqixCollisionTriangle();
            triangle.Index = n;
            for (int i = 0; i < 9; i++) triangle.Vertices[i] = I16(bytes, at + i * 2);
            for (int i = 0; i < 3; i++) triangle.Normal[i] = I16(bytes, at + (9 + i) * 2);
            int b18 = bytes[at + 0x18], b19 = bytes[at + 0x19], b1A = bytes[at + 0x1A], b1B = bytes[at + 0x1B];
            triangle.BoxIndices[0] = b18 & 0xF; triangle.BoxIndices[1] = (b18 >> 4) & 0xF; triangle.BoxIndices[2] = b19 & 0xF;
            triangle.BoxIndices[3] = (b19 >> 4) & 0xF; triangle.BoxIndices[4] = b1A & 0xF; triangle.BoxIndices[5] = (b1A >> 4) & 0xF;
            for (int i = 0; i < 6; i++)
                Need(triangle.BoxIndices[i] < 12, "Rule 8 (bounds): triangle " + n + " names short " + triangle.BoxIndices[i] + " of 12.");
            triangle.BoxMin[0] = triangle.Vertices[triangle.BoxIndices[0]];
            triangle.BoxMin[1] = triangle.Vertices[triangle.BoxIndices[1]];
            triangle.BoxMin[2] = triangle.Vertices[triangle.BoxIndices[2]];
            triangle.BoxMax[0] = triangle.Vertices[triangle.BoxIndices[3]];
            triangle.BoxMax[1] = triangle.Vertices[triangle.BoxIndices[4]];
            triangle.BoxMax[2] = triangle.Vertices[triangle.BoxIndices[5]];
            triangle.Visited = (b1B & 1) != 0;
            triangle.Flags = (b1B >> 1) & 0x7F;
            for (int v = 0; v < 3; v++)
            {
                int x = triangle.Vertices[v * 3], y = triangle.Vertices[v * 3 + 1], z = triangle.Vertices[v * 3 + 2];
                Need(x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ,
                    "Rule 8 (bounds): triangle " + n + " vertex " + v + " (" + x + ", " + y + ", " + z
                    + ") is outside the header box (" + MinX + ".." + MaxX + ", " + MinY + ".." + MaxY + ", " + MinZ + ".." + MaxZ + ").");
                triangle.World[v * 3] = x * unit;
                triangle.World[v * 3 + 1] = y * unit;
                triangle.World[v * 3 + 2] = z * unit;
            }
            Triangles.Add(triangle);
        }
    }

    void ReadCells(byte[] bytes)
    {
        int running = 0;
        for (int n = 0; n < CellCount; n++)
        {
            DqixCollisionCell cell = new DqixCollisionCell();
            cell.Index = n;
            cell.Count = bytes[Section2 + n];
            cell.Start = U16(bytes, Section3 + n * 2);
            // The grid is staggered: an odd row has one extra column.
            cell.Row = 0;
            while (cell.Row + 1 < Rows && (cell.Row + 1) * Columns + (cell.Row + 1) / 2 <= n) cell.Row++;
            cell.Column = n - (cell.Row * Columns + cell.Row / 2);
            if (cell.Count > 0)
            {
                Need(cell.Start == running,
                    "Rule 7 (cell partition): cell " + n + " starts at " + cell.Start + " but the cells before it end at " + running + ".");
                Need(cell.Start + cell.Count <= IndexListEntries,
                    "Rule 7 (cell partition): cell " + n + " reads " + cell.Count + " entr(ies) from " + cell.Start
                    + ", past the " + IndexListEntries + " entry(ies) of the index list.");
                for (int i = 0; i < cell.Count; i++)
                {
                    int index = U16(bytes, Section4 + (cell.Start + i) * 2);
                    Need(index < TriangleCount,
                        "Rule 6 (index list): entry " + (cell.Start + i) + " names triangle " + index + " of " + TriangleCount + ".");
                    cell.Triangles.Add(index);
                }
                running += cell.Count;
            }
            Cells.Add(cell);
        }
        int spare = IndexListEntries - running;
        Need(spare == 0 || spare == 1,
            "Rule 7 (cell partition): the cells cover " + running + " of " + IndexListEntries + " entries, leaving " + spare + ".");
    }

    // The staggered lookup the collider uses: row * columns + column + row / 2.
    public DqixCollisionCell CellAt(int row, int column)
    {
        if (row < 0 || column < 0) return null;
        int index = row * Columns + column + row / 2;
        if (index < 0 || index >= Cells.Count) return null;
        return Cells[index];
    }

    public string Json()
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"file\":\"").Append(Escape(Path.GetFileName(Source ?? String.Empty)))
            .Append("\",\"type\":").Append(Type.ToString(CultureInfo.InvariantCulture))
            .Append(",\"shift\":").Append(Shift.ToString(CultureInfo.InvariantCulture))
            .Append(",\"unit\":").Append(F(Unit))
            .Append(",\"columns\":").Append(Columns.ToString(CultureInfo.InvariantCulture))
            .Append(",\"rows\":").Append(Rows.ToString(CultureInfo.InvariantCulture))
            .Append(",\"cellSize\":").Append(CellSize.ToString(CultureInfo.InvariantCulture))
            .Append(",\"triangleCount\":").Append(TriangleCount.ToString(CultureInfo.InvariantCulture))
            .Append(",\"cellCount\":").Append(CellCount.ToString(CultureInfo.InvariantCulture))
            .Append(",\"indexListEntries\":").Append(IndexListEntries.ToString(CultureInfo.InvariantCulture))
            .Append(",\"box\":{\"min\":[").Append(MinX).Append(",").Append(MinY).Append(",").Append(MinZ)
            .Append("],\"max\":[").Append(MaxX).Append(",").Append(MaxY).Append(",").Append(MaxZ).Append("]}");
        text.Append(",\"cells\":[");
        for (int i = 0; i < Cells.Count; i++)
        {
            DqixCollisionCell cell = Cells[i];
            if (i > 0) text.Append(",");
            text.Append("{\"index\":").Append(cell.Index.ToString(CultureInfo.InvariantCulture))
                .Append(",\"row\":").Append(cell.Row.ToString(CultureInfo.InvariantCulture))
                .Append(",\"column\":").Append(cell.Column.ToString(CultureInfo.InvariantCulture))
                .Append(",\"count\":").Append(cell.Count.ToString(CultureInfo.InvariantCulture))
                .Append(",\"start\":").Append(cell.Start.ToString(CultureInfo.InvariantCulture))
                .Append(",\"triangles\":[");
            for (int t = 0; t < cell.Triangles.Count; t++)
            {
                if (t > 0) text.Append(",");
                text.Append(cell.Triangles[t].ToString(CultureInfo.InvariantCulture));
            }
            text.Append("]}");
        }
        text.Append("],\"triangles\":[");
        for (int i = 0; i < Triangles.Count; i++)
        {
            DqixCollisionTriangle triangle = Triangles[i];
            if (i > 0) text.Append(",");
            text.Append("{\"index\":").Append(triangle.Index.ToString(CultureInfo.InvariantCulture))
                .Append(",\"world\":[");
            for (int v = 0; v < 9; v++)
            {
                if (v > 0) text.Append(",");
                text.Append(F(triangle.World[v]));
            }
            text.Append("],\"normal\":[").Append(triangle.Normal[0]).Append(",").Append(triangle.Normal[1]).Append(",").Append(triangle.Normal[2])
                .Append("],\"flags\":").Append(triangle.Flags.ToString(CultureInfo.InvariantCulture))
                .Append(",\"visited\":").Append(triangle.Visited ? "true" : "false").Append("}");
        }
        text.Append("],\"open\":[");
        for (int i = 0; i < Open.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append("\"").Append(Escape(Open[i])).Append("\"");
        }
        text.Append("],\"state\":\"named\"}");
        return text.ToString();
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        return text.ToString();
    }

    static string ObjFloat(float value) { return value.ToString("0.######", CultureInfo.InvariantCulture); }

    // Wavefront OBJ of the decoded collision triangles in world space: three vertices and one face
    // per triangle with 1-based indices. Any OBJ editor or Blender opens the file.
    public string ToObj()
    {
        Need(Triangles.Count > 0, "refused: the collision area has no triangles to export.");
        string name = Path.GetFileNameWithoutExtension(Source ?? String.Empty);
        if (String.IsNullOrEmpty(name)) name = "collision";
        StringBuilder safe = new StringBuilder();
        foreach (char c in name) safe.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX collision ").Append(Path.GetFileName(Source ?? String.Empty)).Append("\r\n");
        text.Append("# triangles ").Append(TriangleCount.ToString(CultureInfo.InvariantCulture))
            .Append(" cells ").Append(CellCount.ToString(CultureInfo.InvariantCulture))
            .Append(" shift ").Append(Shift.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        text.Append("o ").Append(safe.ToString()).Append("\r\n");
        for (int t = 0; t < Triangles.Count; t++)
        {
            DqixCollisionTriangle triangle = Triangles[t];
            for (int v = 0; v < 3; v++)
                text.Append("v ").Append(ObjFloat(triangle.World[v * 3])).Append(' ')
                    .Append(ObjFloat(triangle.World[v * 3 + 1])).Append(' ')
                    .Append(ObjFloat(triangle.World[v * 3 + 2])).Append("\r\n");
        }
        for (int t = 0; t < Triangles.Count; t++)
            text.Append("f ").Append((t * 3 + 1).ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append((t * 3 + 2).ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append((t * 3 + 3).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        return text.ToString();
    }

    public string ExportObjTo(string destination)
    {
        Need(Triangles.Count > 0, "refused: the collision area has no triangles to export.");
        string full = DqixExportRules.RequireNewFile(destination, "OBJ file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToObj(), new UTF8Encoding(false));
        return full;
    }

    // One line: the triangle count and the cell count, which is what the view reports.
    public string Summary()
    {
        return Path.GetFileName(Source ?? String.Empty) + ": " + TriangleCount + " triangle(s), " + CellCount
            + " cell(s), shift " + Shift + ", unit 1/" + (4096 >> Shift) + ".";
    }
}
