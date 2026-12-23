using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class DqixNativeGeometryEvidence
{
    public sealed class SkinCommand
    {
        public int Model, Offset, StoreSlot, Terms, SumBytes;
        public int[] Weights;
    }
    public sealed class Shape
    {
        public int Model, Index, Offset, DisplayOffset, DisplayBytes, Vertices;
        public List<int> BeginModes = new List<int>();
        public List<double[]> RawPositions = new List<double[]>();
    }
    public sealed class Model
    {
        public int Index, Offset, Bytes, Objects, ShapeCount, DeclaredVertices, DeclaredPolygons;
        public List<Shape> Shapes = new List<Shape>();
    }
    byte[] bytes;
    void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    void Range(int offset, int count) { Check(offset >= 0 && count >= 0 && offset <= bytes.Length-count, "Native evidence range."); }
    int U16(int p) { Range(p,2); return BitConverter.ToUInt16(bytes,p); }
    int U32(int p) { Range(p,4); uint n=BitConverter.ToUInt32(bytes,p); Check(n<=Int32.MaxValue,"Native offset bound.");return (int)n; }
    int[] Dictionary(int p, int entrySize, int limit)
    {
        Range(p,8);int n=bytes[p+1],size=U16(p+2),entries=p+U16(p+6);
        Check(n<=limit && size>=8 && U16(entries)==entrySize,"Native evidence dictionary layout.");
        int names=entries+U16(entries+2);Range(p,size);Range(entries+4,n*entrySize);Range(names,n*16);
        Check(names+n*16<=p+size,"Native dictionary name bound.");
        return Enumerable.Range(0,n).Select(i=>entries+4+i*entrySize).ToArray();
    }
    static int Signed10(uint p) { int n=(int)(p&1023); return n>=512?n-1024:n; }
    static int Words(int op)
    {
        switch(op)
        {
            case 0:case 0x11:case 0x15:case 0x41:return 0;
            case 0x10:case 0x12:case 0x13:case 0x14:case 0x20:case 0x21:case 0x22:
            case 0x24:case 0x25:case 0x26:case 0x27:case 0x28:case 0x29:case 0x2a:case 0x2b:
            case 0x30:case 0x31:case 0x32:case 0x33:case 0x40:case 0x50:case 0x60:case 0x72:return 1;
            case 0x23:case 0x71:return 2;
            case 0x1b:case 0x1c:case 0x70:return 3;
            case 0x1a:return 9;
            case 0x17:case 0x19:return 12;
            case 0x16:case 0x18:return 16;
            case 0x34:return 32;
            default:throw new InvalidDataException("Unsupported native evidence GPU opcode: "+op.ToString("X2"));
        }
    }
    Shape ReadShape(int model, int index, int p, int modelEnd)
    {
        Range(p,16);Check(U16(p+2)==16,"Native shape header.");
        int start=checked(p+U32(p+8)),length=U32(p+12),end=checked(start+length);
        Range(start,length);Check(end<=modelEnd && length%4==0,"Native display-list bounds.");
        var result=new Shape {Model=model,Index=index,Offset=p,DisplayOffset=start,DisplayBytes=length};
        var position=new double[3];int cursor=start;
        while(cursor<end)
        {
            int ops=cursor;cursor+=4;
            for(int i=0;i<4;i++)
            {
                int op=bytes[ops+i],words=Words(op);
                Check(cursor<=end-words*4,"Truncated native GPU parameter.");
                uint a=words==0?0:BitConverter.ToUInt32(bytes,cursor);
                uint b=words<2?0:BitConverter.ToUInt32(bytes,cursor+4);cursor+=words*4;
                if(op==0x40){Check(a<4,"Native primitive mode.");result.BeginModes.Add((int)a);}
                switch(op)
                {
                    case 0x23:position=new[]{(short)(a&65535)/4096.0,(short)(a>>16)/4096.0,(short)(b&65535)/4096.0};break;
                    case 0x24:position=new[]{Signed10(a)/64.0,Signed10(a>>10)/64.0,Signed10(a>>20)/64.0};break;
                    case 0x25:position[0]=(short)(a&65535)/4096.0;position[1]=(short)(a>>16)/4096.0;break;
                    case 0x26:position[0]=(short)(a&65535)/4096.0;position[2]=(short)(a>>16)/4096.0;break;
                    case 0x27:position[1]=(short)(a&65535)/4096.0;position[2]=(short)(a>>16)/4096.0;break;
                    case 0x28:position[0]+=Signed10(a)/4096.0;position[1]+=Signed10(a>>10)/4096.0;position[2]+=Signed10(a>>20)/4096.0;break;
                }
                if(op>=0x23&&op<=0x28){result.Vertices++;Check(result.Vertices<=30000,"Native evidence vertex limit.");result.RawPositions.Add((double[])position.Clone());}
            }
        }
        return result;
    }
    public static List<Model> Read(string path)
    {
        var r=new DqixNativeGeometryEvidence();r.bytes=File.ReadAllBytes(path);
        r.Range(0,16);r.Check(r.bytes.Length<=16777216 && r.bytes[0]=='B'&&r.bytes[1]=='M'&&r.bytes[2]=='D'&&r.bytes[3]=='0',"Native BMD0 required.");
        r.Check(r.U16(4)==0xfeff && r.U32(8)==r.bytes.Length && r.U16(12)==16,"Native BMD0 header mismatch.");
        int mdl=-1;for(int i=0;i<r.U16(14);i++){int block=r.U32(16+i*4);r.Range(block,8);if(r.bytes[block]=='M'&&r.bytes[block+1]=='D'&&r.bytes[block+2]=='L'&&r.bytes[block+3]=='0'){r.Check(mdl<0,"Multiple native MDL0 blocks.");mdl=block;}}
        r.Check(mdl>=0,"Missing native MDL0.");int mdlEnd=checked(mdl+r.U32(mdl+4));r.Range(mdl,mdlEnd-mdl);
        int[] models=r.Dictionary(mdl+8,4,64);var result=new List<Model>();
        for(int i=0;i<models.Length;i++)
        {
            int p=checked(mdl+r.U32(models[i])),end=checked(p+r.U32(p));r.Range(p,64);r.Check(end<=mdlEnd,"Native model bounds.");
            var m=new Model{Index=i,Offset=p,Bytes=end-p,Objects=r.bytes[p+23],ShapeCount=r.bytes[p+25],DeclaredVertices=r.U16(p+36),DeclaredPolygons=r.U16(p+38)};
            int shapesBase=checked(p+r.U32(p+12));var shapes=r.Dictionary(shapesBase,4,256);
            r.Check(shapes.Length==m.ShapeCount,"Native shape count mismatch.");
            for(int j=0;j<shapes.Length;j++)m.Shapes.Add(r.ReadShape(i,j,checked(shapesBase+r.U32(shapes[j])),end));
            result.Add(m);
        }
        return result;
    }
    public static List<SkinCommand> ReadSkinCommands(string path)
    {
        var models=Read(path);var r=new DqixNativeGeometryEvidence();r.bytes=File.ReadAllBytes(path);
        var result=new List<SkinCommand>();
        foreach(var model in models)
        {
            int cursor=checked(model.Offset+r.U32(model.Offset+4)),end=checked(model.Offset+r.U32(model.Offset+8));
            r.Check(cursor<=end&&end<=model.Offset+model.Bytes,"Native SBC bounds.");bool ended=false;
            while(cursor<end)
            {
                int start=cursor,op=r.bytes[cursor++],count=0;
                if(op==1){ended=true;break;}
                switch(op)
                {
                    case 0:case 0x0b:case 0x2b:case 0x40:case 0x80:break;
                    case 2:case 0x0c:case 0x0d:case 0x47:count=2;break;
                    case 3:case 4:case 5:case 7:case 8:case 0x24:case 0x44:count=1;break;
                    case 6:count=3;break;
                    case 0x26:case 0x46:count=4;break;
                    case 0x66:count=5;break;
                    case 9:
                        r.Check(cursor<=end-2,"Truncated native skin count.");
                        int n=r.bytes[cursor+1];count=2+n*3;r.Check(n>0&&cursor<=end-count,"Native skin term bounds.");
                        var weights=new int[n];
                        for(int i=0;i<n;i++)
                        {
                            int p=cursor+2+i*3;
                            r.Check(r.bytes[p]<32&&r.bytes[p+1]<model.Objects,"Native skin slot/joint bounds.");
                            weights[i]=r.bytes[p+2];
                        }
                        result.Add(new SkinCommand{Model=model.Index,Offset=start,StoreSlot=r.bytes[cursor],Terms=n,Weights=weights,SumBytes=weights.Sum()});
                        break;
                    default:throw new InvalidDataException("Unsupported native evidence SBC opcode: "+op.ToString("X2"));
                }
                r.Check(cursor<=end-count,"Truncated native SBC command.");cursor+=count;
            }
            r.Check(ended,"Missing native SBC end.");
        }
        return result;
    }
}
