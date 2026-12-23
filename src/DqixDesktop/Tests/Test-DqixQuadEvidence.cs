using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

public static class DqixQuadEvidence
{
    public sealed class Finding
    {
        public int Polygon, Material, Crossings;
        public string Kind;
        public double Distance, Extent;
        public int[] Indices;
        public double[] Coordinates;
    }

    public static class DqixBindEvidence
    {
        public sealed class Result
        {
            public int Joints, ConstantHomogeneousNodes;
            public double MaximumTwoSidedResidual;
        }
        static double[] Values(string text)
        {
            return text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Select(s=>Double.Parse(s,CultureInfo.InvariantCulture)).ToArray();
        }
        static double[] Identity() { return new double[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1}; }
        static double[] Multiply(double[] a,double[] b)
        {
            var c=new double[16];
            for(int r=0;r<4;r++)for(int col=0;col<4;col++)for(int k=0;k<4;k++)c[r*4+col]+=a[r*4+k]*b[k*4+col];
            return c;
        }
        static double Residual(double[] m)
        {
            var id=Identity();return Enumerable.Range(0,16).Max(i=>Math.Abs(m[i]-id[i]));
        }
        public static Result Inspect(string path)
        {
            XNamespace ns="http://www.collada.org/2005/11/COLLADASchema";
            var doc=XDocument.Load(path);var result=new Result();
            var ids=doc.Descendants().Where(e=>e.Attribute("id")!=null).ToDictionary(e=>(string)e.Attribute("id"),e=>e);
            var skin=doc.Descendants(ns+"skin").SingleOrDefault();if(skin==null)return result;
            var inputs=skin.Element(ns+"joints").Elements(ns+"input").ToArray();
            var names=ids[inputs.Single(e=>(string)e.Attribute("semantic")=="JOINT").Attribute("source").Value.Substring(1)]
                .Element(ns+"Name_array").Value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            var inverse=Values(ids[inputs.Single(e=>(string)e.Attribute("semantic")=="INV_BIND_MATRIX").Attribute("source").Value.Substring(1)].Element(ns+"float_array").Value);
            result.Joints=names.Length;
            for(int i=0;i<names.Length;i++)
            {
                var world=Identity();
                for(var node=ids[names[i]];node!=null&&node.Name==ns+"node";node=node.Parent)
                {
                    var matrices=node.Elements(ns+"matrix").ToArray();
                    if(matrices.Length>1)throw new InvalidOperationException("Independent proof expects one local converter matrix.");
                    if(matrices.Length==1)
                    {
                        var local=Values(matrices[0].Value);
                        if(local[12]!=0||local[13]!=0||local[14]!=0)throw new InvalidOperationException("Actual perspective terms in bind proof.");
                        if(local[15]!=1)result.ConstantHomogeneousNodes++;
                        world=Multiply(local,world);
                    }
                }
                var inv=inverse.Skip(i*16).Take(16).ToArray();
                result.MaximumTwoSidedResidual=Math.Max(result.MaximumTwoSidedResidual,Math.Max(Residual(Multiply(inv,world)),Residual(Multiply(world,inv))));
            }
            return result;
        }
    }
    static double Cross(Point a, Point b, Point c)
    {
        return (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
    }
    public static List<Finding> Inspect(string path)
    {
        XNamespace ns = "http://www.collada.org/2005/11/COLLADASchema";
        var doc = XDocument.Load(path);
        var mesh = doc.Descendants(ns+"mesh").Single();
        string source = mesh.Element(ns+"vertices").Elements(ns+"input").Single(e=>(string)e.Attribute("semantic")=="POSITION").Attribute("source").Value.Substring(1);
        var words = mesh.Elements(ns+"source").Single(e=>(string)e.Attribute("id")==source).Element(ns+"float_array").Value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        var a = words.Select(s=>Double.Parse(s,CultureInfo.InvariantCulture)).ToArray();
        var result = new List<Finding>(); int polygon=0;
        foreach(var primitive in mesh.Elements().Where(e=>e.Name==ns+"polylist"||e.Name==ns+"triangles"))
        {
            var indices=primitive.Element(ns+"p").Value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Select(Int32.Parse).ToArray();
            var counts=primitive.Name==ns+"triangles"?Enumerable.Repeat(3,Int32.Parse(primitive.Attribute("count").Value)).ToArray():
                primitive.Element(ns+"vcount").Value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Select(Int32.Parse).ToArray();
            int cursor=0;
            foreach(int count in counts)
            {
                if(count==4)
                {
                    var ids=indices.Skip(cursor).Take(4).ToArray();
                    var p=ids.Select(i=>new Point3D(a[i*3],a[i*3+1],a[i*3+2])).ToArray();
                    var normal=Vector3D.CrossProduct(p[1]-p[0],p[2]-p[1]);
                    bool rejected=false;
                    for(int j=1;j<4;j++)
                        if(Vector3D.DotProduct(normal,Vector3D.CrossProduct(p[(j+1)%4]-p[j],p[(j+2)%4]-p[(j+1)%4])) < -1e-7) rejected=true;
                    if(rejected)
                    {
                        var normals=Enumerable.Range(0,4).Select(j=>Vector3D.CrossProduct(p[(j+1)%4]-p[j],p[(j+2)%4]-p[j])).ToArray();
                        var best=normals.OrderByDescending(v=>v.LengthSquared).First();best.Normalize();
                        double extent=Enumerable.Range(0,4).Max(j=>(p[j]-p[0]).Length);
                        double distance=Enumerable.Range(0,4).Max(j=>Math.Abs(Vector3D.DotProduct(best,p[j]-p[0])));
                        int axis=Math.Abs(best.X)>Math.Abs(best.Y)?0:1;
                        if(Math.Abs(best.Z)>(axis==0?Math.Abs(best.X):Math.Abs(best.Y)))axis=2;
                        var q=p.Select(v=>axis==0?new Point(v.Y,v.Z):axis==1?new Point(v.X,v.Z):new Point(v.X,v.Y)).ToArray();
                        double eps=extent*extent*1e-10;
                        int crossings=0;
                        for(int j=0;j<2;j++)
                        {
                            double u=Cross(q[j],q[j+1],q[j+2]),v=Cross(q[j],q[j+1],q[(j+3)%4]);
                            double w=Cross(q[j+2],q[(j+3)%4],q[j]),z=Cross(q[j+2],q[(j+3)%4],q[j+1]);
                            if(u*v < -eps*eps && w*z < -eps*eps)crossings++;
                        }
                        result.Add(new Finding { Polygon=polygon,Material=Int32.Parse(primitive.Attribute("material").Value.Replace("material","")),
                            Kind=distance>Math.Max(1e-8,extent*1e-6)?"nonplanar":crossings>0?"self-intersecting":"planar-concave",
                            Crossings=crossings,Distance=distance,Extent=extent,Indices=ids,Coordinates=p.SelectMany(v=>new[]{v.X,v.Y,v.Z}).ToArray()});
                    }
                }
                cursor+=count;polygon++;
            }
        }
        return result;
    }
}
