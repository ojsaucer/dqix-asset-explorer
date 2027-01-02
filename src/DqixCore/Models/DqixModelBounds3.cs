using System;
using System.Numerics;

// Small mutable axis-aligned bounds value replacing WPF Rect3D in shared model contracts.
public struct DqixModelBounds3
{
    double x, y, z, sx, sy, sz;
    bool empty;
    public double X { get { return x; } }
    public double Y { get { return y; } }
    public double Z { get { return z; } }
    public double SizeX { get { return sx; } }
    public double SizeY { get { return sy; } }
    public double SizeZ { get { return sz; } }
    public bool IsEmpty { get { return empty; } }
    public static DqixModelBounds3 Empty { get { return new DqixModelBounds3 { empty = true }; } }
    public DqixModelBounds3(double x, double y, double z, double sizeX, double sizeY, double sizeZ)
    { this.x=x; this.y=y; this.z=z; sx=sizeX; sy=sizeY; sz=sizeZ; empty=false; }
    public void Union(Vector3 point)
    {
        if (empty) { x=point.X; y=point.Y; z=point.Z; sx=sy=sz=0; empty=false; return; }
        double maxX=Math.Max(x+sx,point.X), maxY=Math.Max(y+sy,point.Y), maxZ=Math.Max(z+sz,point.Z);
        x=Math.Min(x,point.X); y=Math.Min(y,point.Y); z=Math.Min(z,point.Z); sx=maxX-x; sy=maxY-y; sz=maxZ-z;
    }
}
