using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Dqix.Data;

// Bounded USA symbol slice, built only from extracted ROM resources. No historical
// package, reviewed PNG, private receipt or network is an input. All colours remain
// opt-in candidates: reconstructing bytes does not prove a consumer's palette choice.
public static class DqixRomSymbolExtractor
{
    public sealed class Part
    {
        public int X, Y, Width, Height, Tile, Bank;
        public bool FlipX, FlipY;
    }
    public sealed class Cell
    {
        public int X, Y, Width, Height;
        public Part[] Parts;
    }
    static readonly int[,] Widths = { { 8,16,32,64 }, { 16,32,32,64 }, { 8,8,16,32 } };
    static readonly int[,] Heights = { { 8,16,32,64 }, { 8,8,16,32 }, { 16,32,32,64 } };
    static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
    static void Range(byte[] b, int p, int n) { Require(b != null && p >= 0 && n >= 0 && p <= b.Length - n, "Symbol range exceeds input."); }
    static int U16(byte[] b, int p) { Range(b,p,2); return b[p] | b[p+1] << 8; }
    static int U32(byte[] b, int p) { Range(b,p,4); uint v = BitConverter.ToUInt32(b,p); Require(v <= Int32.MaxValue,"Symbol integer overflow."); return (int)v; }
    // Package bytes and their hashes must match the script's writer; see DqixPackageJson.
    static void Json(string path, object value) { File.WriteAllText(path, DqixPackageJson.Serialize(value), new UTF8Encoding(false)); }
    static string Nested(object value) { return DqixPackageJson.Serialize(value); }
    public static Cell[] ReadCells(byte[] ncer)
    {
        Range(ncer,0,16); Require(Encoding.ASCII.GetString(ncer,0,4)=="RECN" && U32(ncer,8)==ncer.Length,"Invalid NCER.");
        int block=U16(ncer,12); Range(ncer,block,20);
        Require(Encoding.ASCII.GetString(ncer,block,4)=="KBEC","Missing CEBK.");
        int end=checked(block+U32(ncer,block+4)), data=block+8;
        Require(end<=ncer.Length && U16(ncer,data+2)==0 && U32(ncer,data+8)==2,"Only ordinary mapping-2 cells are supported.");
        int count=U16(ncer,data), table=checked(data+U32(ncer,data+4)), oamBase=checked(table+count*8);
        Require(count>0 && count<=4096 && table>=data+12 && oamBase<=end,"Invalid cell table.");
        var cells=new Cell[count];
        for(int i=0;i<count;i++)
        {
            int n=U16(ncer,table+i*8), start=checked(oamBase+U32(ncer,table+i*8+4));
            Require(n>0 && n<=128 && start>=oamBase && start<=end-n*6,"Invalid cell OAM range.");
            var parts=new Part[n];int minX=512,minY=256,maxX=-512,maxY=-256;
            for(int j=0;j<n;j++)
            {
                int a=U16(ncer,start+j*6),b=U16(ncer,start+j*6+2),c=U16(ncer,start+j*6+4),shape=a>>14,size=b>>14;
                Require((a & 0x3f00)==0 && shape<3,"Affine, disabled, mosaic, special mode or 8bpp OAM is unsupported.");
                int x=b & 511,y=a & 255;if(x>=256)x-=512;if(y>=128)y-=256;
                var p=new Part { X=x,Y=y,Width=Widths[shape,size],Height=Heights[shape,size],Tile=c & 1023,Bank=c>>12,FlipX=(b & 4096)!=0,FlipY=(b & 8192)!=0 };
                parts[j]=p;minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x+p.Width);maxY=Math.Max(maxY,y+p.Height);
            }
            cells[i]=new Cell { X=minX,Y=minY,Width=maxX-minX,Height=maxY-minY,Parts=parts };
        }
        return cells;
    }
    static int Index(byte[] pixels, Part p, int x, int y)
    {
        if(p.FlipX)x=p.Width-1-x;if(p.FlipY)y=p.Height-1-y;
        int bitPixel=(y/8*(p.Width/8)+x/8)*64+y%8*8+x%8, offset=checked(p.Tile*128+bitPixel/2);
        Range(pixels,offset,1);return (pixels[offset] >> (bitPixel%2*4)) & 15;
    }
    static int Argb(ushort value)
    {
        int r=value & 31,g=(value>>5)&31,b=(value>>10)&31;
        return unchecked((int)0xff000000) | ((r*8+r/4)<<16) | ((g*8+g/4)<<8) | b*8+b/4;
    }
    public static Bitmap Render(Cell cell, byte[] pixels, ushort[] colors)
    {
        Require(cell!=null && cell.Width>0 && cell.Height>0 && cell.Width<=1024 && cell.Height<=512 && colors!=null && colors.Length==16,"Invalid symbol render inputs.");
        var image=new Bitmap(cell.Width,cell.Height,PixelFormat.Format32bppArgb);
        try {
            for(int j=cell.Parts.Length-1;j>=0;j--){var p=cell.Parts[j];
                for(int y=0;y<p.Height;y++)for(int x=0;x<p.Width;x++){
                    int v=Index(pixels,p,x,y);if(v!=0)image.SetPixel(p.X-cell.X+x,p.Y-cell.Y+y,Color.FromArgb(Argb(colors[v])));
                }
            }
            return image;
        } catch {image.Dispose();throw;}
    }
    // Independent destination-first pixel check: choose the first covering nonzero
    // object, expand packed nibbles arithmetically and RGB555 through quotient/modulo.
    // Does not call Render(), Index(), Argb() or compare a renderer with itself.
    public static void VerifyPixels(Bitmap image, Cell cell, byte[] pixels, ushort[] colors)
    {
        Require(image.Width==cell.Width && image.Height==cell.Height,"Symbol raster dimensions differ.");
        for(int y=0;y<cell.Height;y++)for(int x=0;x<cell.Width;x++)
        {
            int expected=0;
            foreach(var p in cell.Parts)
            {
                int px=x+cell.X-p.X,py=y+cell.Y-p.Y;if(px<0 || py<0 || px>=p.Width || py>=p.Height)continue;
                if(p.FlipX)px=p.Width-px-1;if(p.FlipY)py=p.Height-py-1;
                int t=(py/8)*(p.Width/8)+px/8, sample=t*64+(py%8)*8+px%8, at=checked(p.Tile*128+sample/2);
                Range(pixels,at,1);int v=sample%2==0 ? pixels[at]%16 : pixels[at]/16;if(v==0)continue;
                int c=colors[v],r=c%32,g=c/32%32,b=c/1024%32;
                expected=Color.FromArgb(255,r*8+r/4,g*8+g/4,b*8+b/4).ToArgb();break;
            }
            Require(image.GetPixel(x,y).ToArgb()==expected,"Independent source pixel comparison failed.");
        }
    }
    static byte[] Gp2(byte[] bytes,string name) { int size;return DqixGp2Extractor.ExtractFileFromGp2(bytes,name,out size); }
    static byte[] Pac(byte[] bytes,string name)
    {
        byte[] result=null;foreach(var member in DqixGraphics.ReadPac(bytes))if(member.Name==name){Require(result==null,"Ambiguous PAC member.");result=member.Data;}
        Require(result!=null,"Missing PAC member: "+name);return result;
    }
    static byte[] Read(string path){DqixViewerStartup.NoLinks(path);return File.ReadAllBytes(path);}
    static DqixSymbolFile Source(string id,string path,byte[] bytes){return new DqixSymbolFile { Id=id,Path=path,SHA256=DqixSymbolLibrary.Hash(bytes) };}
    static byte[] Slice(byte[] b,int p,int n){Range(b,p,n);var result=new byte[n];Buffer.BlockCopy(b,p,result,0,n);return result;}
    // The parser honours PCMP; store just the selected RGB555 words as a bound
    // generated leaf, avoiding assumptions about NCLR header size/bank contiguity.
    static byte[] PaletteBytes(ushort[] colors){byte[] b=new byte[32];for(int i=0;i<16;i++){b[i*2]=(byte)colors[i];b[i*2+1]=(byte)(colors[i]>>8);}return b;}
    static ushort[] Bank(DqixGraphics.NitroPalette palette,int bank)
    {
        Require(palette.Bits==4 && !palette.Extended,"Expected standard OBJ4 palette.");
        for(int i=0;i<palette.Banks.Length;i++)if(palette.Banks[i]==bank)return palette.Colors[i];
        throw new InvalidDataException("Requested symbol palette bank is absent.");
    }
    public static string Build(string workspace,string packageRelative)
    {
        string root=Path.GetFullPath(workspace),output=DqixSymbolLibrary.RelativeFile(root,packageRelative);
        Require(packageRelative.IndexOf('\\')<0 && packageRelative.StartsWith("SYMBOL_LIBRARY_",StringComparison.Ordinal),"Use a top-level SYMBOL_LIBRARY_ package.");
        Require(!Directory.Exists(output) && !File.Exists(output),"Symbol output must be fresh.");
        string ani="UNPACKED\\data\\data\\ani\\";
        byte[] battleRoot=Read(DqixSymbolLibrary.RelativeFile(root,ani+"obj_bt3.gp2")),menuRoot=Read(DqixSymbolLibrary.RelativeFile(root,ani+"obj_tm.gp2")),wind=Read(DqixSymbolLibrary.RelativeFile(root,ani+"windata3.bncg"));
        byte[] battle=Gp2(battleRoot,"obj_bt3_en.pac"),menu=Gp2(menuRoot,"obj_tm_en.pac");
        byte[] ncgr=Pac(battle,"obj_bt.NCGR"),ncer=Pac(battle,"obj_bt.NCER");
        var tiles=DqixGraphics.ReadNcgr(ncgr);Require(tiles.Bits==4 && !tiles.Linear && !tiles.VramTransfer && tiles.Mapping==0x200010,"Unsupported battle NCGR mapping.");
        var cells=ReadCells(ncer);Require(cells.Length==40,"Unsupported battle cell count.");
        var battlePalette=DqixGraphics.ReadNclr(Pac(battle,"obj_bt.NCLR"));
        var menuPalette=DqixGraphics.ReadNclr(Pac(menu,"obj_topmenu.NCLR"));
        // windata3 is a raw bncg header followed by 4bpp tiles (not a Nitro NCGR).
        Range(wind,0,16);Require(Encoding.ASCII.GetString(wind,0,4)=="CHAR" && U32(wind,12)==wind.Length-16,"Unsupported windata3 payload size.");
        byte[] windPixels=Slice(wind,16,wind.Length-16);
        Directory.CreateDirectory(output);string marker=Path.Combine(output,"INCOMPLETE.txt");File.WriteAllText(marker,"Symbol package has not passed verification.");
        Directory.CreateDirectory(Path.Combine(output,"images"));Directory.CreateDirectory(Path.Combine(output,"evidence"));Directory.CreateDirectory(Path.Combine(output,"sources"));Directory.CreateDirectory(Path.Combine(output,"proofs"));
        var sources=new List<DqixSymbolFile> { Source("obj-bt3-root",ani+"obj_bt3.gp2",battleRoot),Source("obj-tm-root",ani+"obj_tm.gp2",menuRoot),Source("windata3",ani+"windata3.bncg",wind) };
        string report=Path.Combine(output,"evidence","extraction.json");
        Json(report,new { SchemaVersion=1, Producer="dqix-rom-symbols-v1", Scope="40 obj_bt3_en cells and 13 windata3 tile groups", NativeNcgrSHA256=DqixSymbolLibrary.Hash(ncgr), NativeNcerSHA256=DqixSymbolLibrary.Hash(ncer),
            PaletteStatus="All previews are unverified candidates, never consumer-proven game colours", PixelCheck="Destination-first arithmetic verifier checks every saved RGBA pixel against native source bytes", Sources=sources.ToArray() });
        var evidence=new[] { Source("extraction",packageRelative+"\\evidence\\extraction.json",File.ReadAllBytes(report)) };
        var entries=new List<DqixSymbolEntry>();
        var layouts=new List<object>();
        var work=new List<Tuple<DqixSymbolEntry,Cell,byte[],ushort[],string>>();
        for(int i=0;i<53;i++)
        {
            bool isWind=i<13;int index=isWind?i:i-13;Cell cell;byte[] pixels;ushort[] colors;string paletteId;
            if(isWind){cell=new Cell { X=0,Y=0,Width=16,Height=16,Parts=new[] { new Part { Width=16,Height=16,Tile=10+index,Bank=7 } } };pixels=windPixels;colors=Bank(menuPalette,7);paletteId="menu-bank07";}
            else {
                cell=cells[index];pixels=tiles.Pixels;int bank=cell.Parts[0].Bank;
                foreach(var p in cell.Parts)Require(p.Bank==bank,"Mixed-bank cells need an explicit multi-bank recipe.");
                colors=Bank(battlePalette,bank);paletteId="battle-bank"+bank.ToString("D2");
            }
            string id=isWind?"windata3-v"+index.ToString("D3"):"obj-bt3-en-cell"+index.ToString("D3");
            object layout=isWind ? (object)new { Kind="native-tile-group", GraphicsSourceId="windata3", ByteOffset=1296+index*128, ByteLength=128, FirstTile=40+index*4, TileCount=4, TileOrder="TL,TR,BL,BR", Width=16, Height=16 } :
                new { Kind="native-ncer-cell", GraphicsSourceId="obj-bt3-root", PacName="obj_bt3_en.pac", NcgrName="obj_bt.NCGR", NcerName="obj_bt.NCER", Cell=index, Mapping=2, SelectorByteScale=128, Objects=cell.Parts };
            layouts.Add(layout);
            var e=new DqixSymbolEntry { Id=id,Family=isWind?"windata3":"obj_bt3-en",Index=index,Width=cell.Width,Height=cell.Height,
                LayoutFingerprint=DqixSymbolLibrary.Hash(Encoding.UTF8.GetBytes(Nested(layout))),SourceIds=isWind?new[] {"windata3","obj-tm-root"}:new[] {"obj-bt3-root"},
                UnresolvedReason="Runtime consumer palette binding has not been established by this local producer." };
            entries.Add(e);work.Add(Tuple.Create(e,cell,pixels,colors,paletteId));
        }
        // Produce candidate contexts and independently check their decoded PNGs.
        foreach(var item in work)
        {
            var e=item.Item1;var cell=item.Item2;var colors=item.Item4;string paletteId=item.Item5;
            string leaf="sources\\"+paletteId+".rgb555";
            if(!File.Exists(Path.Combine(output,leaf))){byte[] b=PaletteBytes(colors);File.WriteAllBytes(Path.Combine(output,leaf),b);sources.Add(Source(paletteId,packageRelative+"\\"+leaf,b));}
            string png="images\\"+e.Id+".png";
            using(var image=Render(cell,item.Item3,colors))image.Save(Path.Combine(output,png),ImageFormat.Png);
            string rgba;using(var saved=new Bitmap(Path.Combine(output,png))){VerifyPixels(saved,cell,item.Item3,colors);rgba=DqixSymbolLibrary.RgbaHash(saved);}
            e.Contexts=new[] {new DqixSymbolContext { Id="rom-source-palette-candidate",Status=DqixSymbolLibrary.CandidateStatus,Png=png,SHA256=DqixSymbolLibrary.Hash(Path.Combine(output,png)),RgbaSHA256=rgba,
                Bank=cell.Parts[0].Bank,PaletteSourceId=paletteId,PaletteSourceIds=e.Family=="windata3"?new[]{"obj-tm-root",paletteId}:new[]{"obj-bt3-root",paletteId},PaletteOffset=0,PaletteLength=32,
                PaletteFingerprint=DqixSymbolLibrary.Hash(PaletteBytes(colors)),PaletteEncoding="RGB555-le16-standard-OBJ4-NCLR-bank",IndexZero="transparent",AlphaRule="index 0 transparent black; other indices opaque",
                ConsumerProof=Nested(new { Kind="source-bound-palette-candidate-v1", PaletteRecipe=e.Family=="windata3"?"bounded-menu-bank-7":"encoded-NCER-attr2-bank", GameColorsProven=false,
                    Limitation="No runtime upload, override or consumer binding is proven." }),EvidenceIds=new[]{"extraction"},ProofPath=packageRelative+"\\proofs\\"+e.Id+".json" } };
        }
        var manifest=new DqixSymbolManifest { SchemaVersion=1,Kind="source-bound-symbol-inspection",Producer="DqixRomSymbolExtractor/v1",Coverage="53 source-bound identities; candidate palettes only. No semantic names, no proven game colours, no exhaustive runtime bank/usage claim.",Sources=sources.ToArray(),Evidence=evidence,Entries=entries.ToArray() };
        foreach(var e in manifest.Entries)foreach(var context in e.Contexts)
        {
            string proof=DqixSymbolLibrary.RelativeFile(root,context.ProofPath);
            Json(proof,new DqixSymbolProof { SchemaVersion=1,Kind="independent-symbol-pixel-proof",EntryId=e.Id,ContextId=context.Id,BindingSHA256=DqixSymbolLibrary.ComputeBinding(manifest,e,context) });
            context.ProofSHA256=DqixSymbolLibrary.Hash(proof);
        }
        var serializer=new DqixJsonSerializer();
        var raw=(Dictionary<string,object>)serializer.DeserializeObject(serializer.Serialize(manifest));
        var rawEntries=(object[])raw["Entries"];
        for(int i=0;i<rawEntries.Length;i++)((Dictionary<string,object>)rawEntries[i]).Add("Layout",layouts[i]);
        Json(Path.Combine(output,"manifest.json"),raw);string pin=DqixSymbolLibrary.Hash(Path.Combine(output,"manifest.json"));
        // Reject changed source files before completing, rather than sealing stale inputs.
        foreach(var file in manifest.Sources)Require(DqixSymbolLibrary.Hash(DqixSymbolLibrary.RelativeFile(root,file.Path))==file.SHA256,"Symbol source changed while building.");
        File.Delete(marker);
        try {
            var library=new DqixSymbolLibrary(root,packageRelative,pin,null);
            foreach(var e in manifest.Entries)foreach(var c in e.Contexts)using(var image=library.ReadNative(e.Id,c.Id,false,true)) { }
            Json(Path.Combine(output,"verification.json"),new { SchemaVersion=1,ManifestSHA256=pin,Entries=entries.Count,Contexts=entries.Count,NativeReplacementReady=false,GameColorsProven=false });
        } catch {File.WriteAllText(marker,"Symbol verification failed.");throw;}
        return pin;
    }
}
