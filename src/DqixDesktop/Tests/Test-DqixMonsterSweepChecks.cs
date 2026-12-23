using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Media.Media3D;

// Validation-only numerical checks. No dependency on viewer types or native assets.
public sealed class DqixMonsterSweepChecks
{
    public sealed class Measurement
    {
        public int ReferencedVertices;
        public double RestDisplacement, ClipDisplacement, ExtentRatio, DisplacementRatio;
        public Rect3D Bounds;
    }
    readonly IList<Point3D>[] positions;
    readonly int[][] used;
    readonly Point3D[][] rest;
    Point3D[][] clipStart;
    readonly double restExtent;

    public DqixMonsterSweepChecks(IList<Point3D>[] positions, IList<int>[] indices)
    {
        if (positions == null || indices == null || positions.Length != indices.Length || positions.Length == 0)
            throw new InvalidDataException("Invalid sweep geometry lists.");
        this.positions = positions;
        used = indices.Select(x => x.Distinct().ToArray()).ToArray();
        for (int p = 0; p < used.Length; p++)
            if (used[p].Any(i => i < 0 || i >= positions[p].Count)) throw new InvalidDataException("Sweep index bounds.");
        rest = Capture(); clipStart = rest;
        var bounds = BoundsOf(rest);
        restExtent = Math.Max(1e-12, Diagonal(bounds));
    }
    static bool Finite(double n) { return !Double.IsNaN(n) && !Double.IsInfinity(n); }
    static void Validate(Point3D p)
    {
        if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z)) throw new InvalidDataException("Nonfinite sampled pose.");
    }
    Point3D[][] Capture()
    {
        return used.Select((list, p) => list.Select(i => positions[p][i]).ToArray()).ToArray();
    }
    static Rect3D BoundsOf(Point3D[][] parts)
    {
        var bounds = Rect3D.Empty;
        foreach (var points in parts) foreach (var point in points) { Validate(point); bounds.Union(point); }
        if (bounds.IsEmpty) throw new InvalidDataException("No referenced sweep vertices.");
        return bounds;
    }
    static double Diagonal(Rect3D b)
    {
        return Math.Sqrt(b.SizeX * b.SizeX + b.SizeY * b.SizeY + b.SizeZ * b.SizeZ);
    }
    public void BeginClip() { clipStart = Capture(); }
    public Measurement Measure(CancellationToken token)
    {
        var result = new Measurement { Bounds = Rect3D.Empty };
        for (int p = 0; p < used.Length; p++)
            for (int j = 0; j < used[p].Length; j++)
            {
                if ((j & 1023) == 0) token.ThrowIfCancellationRequested();
                var point = positions[p][used[p][j]]; Validate(point);
                result.Bounds.Union(point); result.ReferencedVertices++;
                result.RestDisplacement = Math.Max(result.RestDisplacement, (point - rest[p][j]).Length);
                result.ClipDisplacement = Math.Max(result.ClipDisplacement, (point - clipStart[p][j]).Length);
            }
        result.ExtentRatio = Diagonal(result.Bounds) / restExtent;
        result.DisplacementRatio = result.RestDisplacement / restExtent;
        return result;
    }
    public static int Foreground(byte[] pixels)
    {
        if (pixels == null || pixels.Length != 256 * 192 * 4) throw new InvalidDataException("Sweep frame must be 256x192 BGRA.");
        int count = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] != 42 || pixels[i + 1] != 32 || pixels[i + 2] != 28) count++;
        return count;
    }
    public static string PixelHash(byte[] pixels)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(pixels)).Replace("-", "").ToLowerInvariant();
    }
}
