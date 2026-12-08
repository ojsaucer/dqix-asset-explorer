using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Read-only replay of the narrowly reviewed USA static palette-chain anchors.
// This is an audit, NOT an admission producer: it never changes package statuses.
// Exact source identity + native checks make the old interpretation reviewable
// without a private proof tree or decomp checkout. They are not live observation.
public static class DqixSymbolNativeAudit
{
    public const string ReviewedRom = "a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32";
    static void Require(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    static uint U32(byte[] b,int p){Require(b!=null && p>=0 && p<=b.Length-4,"Native audit range exceeds input.");return BitConverter.ToUInt32(b,p);}
    static int U16(byte[] b,int p){Require(b!=null && p>=0 && p<=b.Length-2,"Native audit range exceeds input.");return b[p]|b[p+1]<<8;}
    static string Hash(byte[] b){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    static string Address(uint v){return "0x"+v.ToString("X8");}
    static byte[] Read(FileStream input,long offset,int size)
    {
        Require(size>=0 && size<=64*1024*1024 && offset>=0 && offset<=input.Length-size,"Native audit ROM range invalid.");
        var bytes=new byte[size];input.Position=offset;int read=0;
        while(read<size){int n=input.Read(bytes,read,size-read);Require(n>0,"Short native audit read.");read+=n;}return bytes;
    }
    static byte[] Fat(FileStream input,byte[] header,int id)
    {
        uint offset=U32(header,0x48),size=U32(header,0x4c);
        Require(id>=0 && size%8==0 && (long)id*8+8<=size,"Native audit FAT identity invalid.");
        byte[] row=Read(input,(long)offset+id*8,8);uint start=U32(row,0),end=U32(row,4);
        Require(end>=start && end-start<=64*1024*1024,"Native audit FAT range invalid.");return Read(input,start,checked((int)(end-start)));
    }
    static void Pin(byte[] bytes,string expected,string label){Require(String.Equals(Hash(bytes),expected,StringComparison.OrdinalIgnoreCase),"Unreviewed native source: "+label);}
    static int Offset(byte[] image,uint imageBase,uint address,int size)
    {
        long offset=(long)address-imageBase;Require(offset>=0 && size>=0 && offset<=image.Length-size,"Native virtual address exceeds image.");return (int)offset;
    }
    public static uint BranchTarget(uint word,uint address)
    {
        Require((word & 0x0f000000U)==0x0b000000U && (word>>28)!=15,"Expected an ARM BL instruction.");
        int displacement=(int)(word & 0xffffffU);if(displacement>=0x800000)displacement-=0x1000000;
        long target=(long)address+8+displacement*4L;Require(target>=0 && target<=UInt32.MaxValue,"ARM branch target overflow.");return (uint)target;
    }
    public static uint LiteralAddress(uint word,uint address)
    {
        Require((word & 0x0f7f0000U)==0x051f0000U && (word>>28)!=15,"Expected a PC-relative ARM literal load.");
        long result=(long)address+8+((word & 0x800000U)!=0?1:-1)*(long)(word & 4095);
        Require(result>=0 && result<=UInt32.MaxValue,"ARM literal address overflow.");return (uint)result;
    }
    static byte[] Member(byte[] archive,string name)
    {
        byte[] found=null;foreach(var m in DqixGpcVerifier.Read(archive).Members)if(m.Name==name){Require(found==null,"Ambiguous audit GP2 member.");found=m.Data;}
        Require(found!=null,"Missing audit GP2 member: "+name);return found;
    }
    static byte[] Leaf(byte[] pac,string name)
    {
        byte[] found=null;foreach(var m in DqixGraphics.ReadPac(pac))if(m.Name==name){Require(found==null,"Ambiguous audit PAC member.");found=m.Data;}
        Require(found!=null,"Missing audit PAC member: "+name);return found;
    }
    static string PaletteHash(DqixGraphics.NitroPalette palette,int bank)
    {
        Require(palette.Bits==4 && !palette.Extended,"Expected standard OBJ4 palette.");
        for(int i=0;i<palette.Banks.Length;i++)if(palette.Banks[i]==bank){byte[] b=new byte[32];for(int c=0;c<16;c++){b[c*2]=(byte)palette.Colors[i][c];b[c*2+1]=(byte)(palette.Colors[i][c]>>8);}return Hash(b);}
        throw new InvalidDataException("Native audit palette bank is absent.");
    }
    public static object Audit(string romPath)
    {
        var checks=new List<object>();var sources=new List<object>();var contexts=new List<object>();
        using(var input=new FileStream(romPath,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            string romHash;using(var sha=SHA256.Create())romHash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            Require(romHash==ReviewedRom,"Native palette audit supports only the exact reviewed USA ROM SHA256; no revision fallback.");
            byte[] header=Read(input,0,512),armStored=Read(input,U32(header,0x20),checked((int)U32(header,0x2c)+12));
            Pin(armStored,"c7e619bd6a3a59cc89d3f3a785ffb05aa78b67119cd8396868584fbcb0e2acae","ARM9 including Nitro footer");
            Require(U32(armStored,armStored.Length-12)==0xdec00621U,"Missing ARM9 Nitro footer.");
            var core=new byte[armStored.Length-12];Buffer.BlockCopy(armStored,0,core,0,core.Length);
            byte[] arm=DqixOverlayEvidence.DecodeBlz(core,checked(core.Length+(int)U32(core,core.Length-4)));
            Pin(arm,"1b6261a3775c70671d799446fbd3e2c673ff24f89420339d73f03b70312feac3","decoded ARM9");
            byte[] y9=Read(input,U32(header,0x50),checked((int)U32(header,0x54)));
            Pin(y9,"01cfc6e095b2e471c9e4e28f1edc73f3679e8df87b5f3cc2155a5c17eb8d8007","overlay table");Require(y9.Length%32==0,"Invalid overlay table size.");
            var images=new Dictionary<string,byte[]>();var bases=new Dictionary<string,uint>();images.Add("main",arm);bases.Add("main",0x02000000);
            sources.Add(new {Id="arm9",StoredSHA256=Hash(armStored),DecodedSHA256=Hash(arm)});sources.Add(new {Id="y9",StoredSHA256=Hash(y9)});
            int[] ids={0,2,13};string[] pins={"da7ed929ebf0cb7d9a66f10bd9f4ac5edcf94541e85c3b549d1c3006888ebc73","92a2569ca05b4a077104427b9130e290d80d20a07c6498a519d448b132103b1f","21c96c913f55e93a715fabc7603e96a57c2c497557f02a03905677d300ed6c2b"};
            for(int n=0;n<ids.Length;n++)
            {
                int row=-1;for(int p=0;p<y9.Length;p+=32)if(U32(y9,p)==ids[n]){Require(row<0,"Duplicate overlay ID.");row=p;}
                Require(row>=0,"Required overlay absent.");int file=checked((int)U32(y9,row+24)),expected=checked((int)U32(y9,row+8));
                byte[] stored=Fat(input,header,file);Pin(stored,pins[n],"overlay "+ids[n]);
                byte[] decoded=stored.Length<expected?DqixOverlayEvidence.DecodeBlz(stored,expected):stored;
                Require(decoded.Length==expected,"Overlay runtime size differs.");string id="ov"+ids[n];images.Add(id,decoded);bases.Add(id,U32(y9,row+4));
                sources.Add(new {Id=id,FileId=file,RuntimeBase=Address(bases[id]),StoredSHA256=Hash(stored),DecodedSHA256=Hash(decoded)});
            }
            // OAM constructor and signed palette-override ownership (metadata-only anchors).
            // Constructor entry/return and attr2 halfword copy stores; see independent review 2026-10-22.
            Require(Offset(arm,0x02000000,0x020B0A1C,4)+0x364<=arm.Length,"OAM constructor range exceeds decoded ARM9.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0A1C,4))==0xE92D4FF8U,"OAM constructor entry differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0D60,4))==0xE28DD020U,"OAM constructor epilogue differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0D64,4))==0xE8BD8FF8U,"OAM constructor return differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0A88,4))==0xE1D640B2U,"OAM constructor attr2 source load differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0A8C,4))==0xE1C840B2U,"OAM constructor attr2 destination store differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0A90,4))==0xE1D640B4U,"OAM constructor attr2+2 source load differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020B0A94,4))==0xE1C840B4U,"OAM constructor attr2+2 destination store differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x0205AED0,4))==0xE92D4038U,"OAM helper 0x0205AED0 entry differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x0205AF38,4))==0xE92D4070U,"OAM helper 0x0205AF38 entry differs.");
            // Helper store anchors: only +0x22 (AED0) and +0x23/+0x24 (AF38); no +0x25 store.
            Require(U32(arm,Offset(arm,0x02000000,0x0205AF04,4))==0xE5C5E022U,"Helper 0x0205AED0 +0x22 store differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x0205AF74,4))==0x05C65023U,"Helper 0x0205AF38 +0x23 store differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x0205AF78,4))==0x05C64024U,"Helper 0x0205AF38 +0x24 store differs.");
            // Constructor call site and signed override anchors (already checked below); add call target.
            uint ctorCallWord=U32(arm,Offset(arm,0x02000000,0x0205AD54,4));
            Require(BranchTarget(ctorCallWord,0x0205AD54)==0x020B0A1C,"OAM constructor call target differs.");
            checks.Add(new {Kind="OAM-constructor-attr2-copy",Image="main",Address="0x020B0A88",Target="0x020B0A94"});
            // Main-menu renderer/handoff/upload anchors (metadata-only).
            Require(U32(images["ov2"],Offset(images["ov2"],bases["ov2"],0x0215624C,4))==0xE92D4FF8U,"Main renderer creation entry differs.");
            Require(U32(images["ov2"],Offset(images["ov2"],bases["ov2"],0x02168D54,4))==0xE92D40F0U,"Skill-menu handoff entry differs.");
            Require(U32(images["ov13"],Offset(images["ov13"],bases["ov13"],0x02185CC0,4))==0xE92D41F0U,"Tile upload entry differs.");
            Require(U32(arm,Offset(arm,0x02000000,0x020421B0,4))==0xE59F1008U,"Tile accessor entry differs.");
            checks.Add(new {Kind="main-renderer-entry",Image="ov2",Address="0x0215624C"});
            checks.Add(new {Kind="skill-menu-handoff-entry",Image="ov2",Address="0x02168D54"});
            checks.Add(new {Kind="tile-upload-entry",Image="ov13",Address="0x02185CC0"});
            checks.Add(new {Kind="tile-accessor-entry",Image="main",Address="0x020421B0"});
            // Exact reviewed branch identities, decoded independently from their ARM words.
            string[] branchImages={"main","main","main","main","ov2","ov13","ov0","ov0"};
            uint[] callSites={0x0205a584,0x0205a62c,0x0205a6f0,0x0205ac18,0x02156a64,0x02185dc4,0x021724e8,0x02172e18};
            uint[] targets={0x0205a658,0x0205ab78,0x0205a198,0x020b08b8,0x0205a528,0x020421b0,0x0205a444,0x0205a528};
            for(int i=0;i<callSites.Length;i++)
            {
                string image=branchImages[i];uint word=U32(images[image],Offset(images[image],bases[image],callSites[i],4));
                Require(BranchTarget(word,callSites[i])==targets[i],"Reviewed loader/upload branch differs.");
                checks.Add(new {Kind="ARM-BL",Image=image,Address=Address(callSites[i]),Target=Address(targets[i])});
            }
            uint[] wordSites={0x0205a1e0,0x0205a1e4,0x0205ad58,0x0205ad80,0x0205ad84};
            uint[] words={0xe2410001,0xe5c40025,0xe1d462d5,0xe3560000,0xba000007};
            for(int i=0;i<wordSites.Length;i++){Require(U32(arm,Offset(arm,0x02000000,wordSites[i],4))==words[i],"Reviewed signed palette override anchor differs.");checks.Add(new {Kind="reviewed-override-anchor",Image="main",Address=Address(wordSites[i])});}
            uint[] loads={0x021568dc,0x021568e0};uint[] literalValues={0x0216ced4,0x0216cee8};
            for(int i=0;i<loads.Length;i++)
            {
                uint word=U32(images["ov2"],Offset(images["ov2"],bases["ov2"],loads[i],4)),literal=LiteralAddress(word,loads[i]);
                Require(U32(images["ov2"],Offset(images["ov2"],bases["ov2"],literal,4))==literalValues[i],"Native loader literal differs.");
                checks.Add(new {Kind="resource-literal-reference",Address=Address(loads[i]),Literal=Address(literalValues[i])});
            }
            string[] pathImages={"main","ov2","ov2"};uint[] pathAddresses={0x020f000b,0x0216ced4,0x0216cee8};string[] paths={"/data/ani/windata3.bncg","data/ani/obj_tm.gp2","obj_tm_<LG>.pac"};
            for(int i=0;i<paths.Length;i++)Require(DqixOverlayEvidence.ReadAsciiString(images[pathImages[i]],Offset(images[pathImages[i]],bases[pathImages[i]],pathAddresses[i],60),60)==paths[i],"Native resource path differs.");
            int cursor=Offset(images["ov13"],bases["ov13"],0x02187da4,8);
            Require(U32(images["ov13"],cursor)==42 && U32(images["ov13"],cursor+4)==5,"Reviewed main cursor registration differs.");
            int subIcon=Offset(images["ov13"],bases["ov13"],0x02187d9c,8);
            Require(U32(images["ov13"],subIcon)==32 && U32(images["ov13"],subIcon+4)==7,"Reviewed sub cursor registration differs.");
            byte[] wind=Fat(input,header,1468),menuRoot=Fat(input,header,1424),battleRoot=Fat(input,header,1395);
            Pin(wind,"657260dacf83ed01f899ebf47834533f475d6f55acd4a0c7ec680473515028e6","windata3");
            Pin(menuRoot,"29399c5587ec0798304fc849185247eeb97bc15095d65607f8ae4cf6e0fb1813","obj_tm.gp2");
            Pin(battleRoot,"352e39206b75805fd52f7bd9fa657f2ee2544c86625a01ff2f7cd83beb5cebb6","obj_bt3.gp2");
            sources.Add(new {Id="windata3",FileId=1468,StoredSHA256=Hash(wind)});sources.Add(new {Id="obj_tm",FileId=1424,StoredSHA256=Hash(menuRoot)});sources.Add(new {Id="obj_bt3",FileId=1395,StoredSHA256=Hash(battleRoot)});
            byte[] menu=Member(menuRoot,"obj_tm_en.pac"),menuCells=Leaf(menu,"obj_topmenu.NCER");
            int block=U16(menuCells,12),data=block+8,count=U16(menuCells,data),table=checked(data+(int)U32(menuCells,data+4));
            Require(Encoding.ASCII.GetString(menuCells,0,4)=="RECN" && Encoding.ASCII.GetString(menuCells,block,4)=="KBEC" && count>42 && U16(menuCells,data+2)==0 && U32(menuCells,data+8)==0,"Unsupported main cursor table.");
            int descriptor=table+42*8,oam=checked(table+count*8+(int)U32(menuCells,descriptor+4));
            Require(U16(menuCells,descriptor)==1 && U16(menuCells,oam)==0 && U16(menuCells,oam+2)==0x4000 && (U16(menuCells,oam+4)>>12)==7,"Main cursor42 native OBJ geometry/bank differs.");
            var menuPalette=DqixGraphics.ReadNclr(Leaf(menu,"obj_topmenu.NCLR"));string menuHash=PaletteHash(menuPalette,7);
            for(int i=0;i<13;i++)contexts.Add(new {EntryId="windata3-v"+i.ToString("D3"),Engine="main",Cell=42,FirstSourceTile=40+i*4,Bank=7,PaletteSHA256=menuHash,
                Context="main-topmenu-vocation-cursor42-loaded",Boundary="After English topmenu upload and vocation tile substitution; no later palette writes/fades/blending/sub-engine claim"});
            byte[] battle=Member(battleRoot,"obj_bt3_en.pac");var cells=DqixRomSymbolExtractor.ReadCells(Leaf(battle,"obj_bt.NCER"));
            var palette=DqixGraphics.ReadNclr(Leaf(battle,"obj_bt.NCLR"));int[] approved={21,22,23,24,26,27,28,29};int[] selectorOrder={21,22,23,24,25,27,28,29,26};
            byte[] ov0=images["ov0"];uint ovBase=bases["ov0"];
            for(int i=0;i<selectorOrder.Length;i++){
                int at=Offset(ov0,ovBase,0x021833b0U+(uint)i,1);Require(21+ov0[at]==selectorOrder[i],"Native status-to-cell table differs.");
                Require(U32(ov0,Offset(ov0,ovBase,0x02183460U+(uint)i*4,4))!=0,"Native status flag table ended early.");
            }
            Require(U32(ov0,Offset(ov0,ovBase,0x02183460U+(uint)selectorOrder.Length*4,4))==0,"Native status flag terminator differs.");
            foreach(int i in approved){var cell=cells[i];Require(cell.Parts.Length==1 && cell.Width==16 && cell.Height==16,"Battle status geometry differs.");int bank=cell.Parts[0].Bank;Require(bank==11 || bank==12 || bank==13 || bank==15,"Unreviewed battle status bank.");
                contexts.Add(new {EntryId="obj-bt3-en-cell"+i.ToString("D3"),Engine="sub",Cell=i,Bank=bank,PaletteSHA256=PaletteHash(palette,bank),Context="sub-battle-status-original-bank-loaded",
                    Boundary="After English battle PAC upload with initialized signed -1 palette override; bank14/cell25 and later writes/fades/blending excluded"});
            }
            Require(contexts.Count==21,"Unexpected static audit slice.");
            return new {SchemaVersion=1,CertificateVersion=1,Kind="dqix-reviewed-static-palette-chain-audit",RomSHA256=romHash,Status="native-anchor-replay-passed",ReleaseGateStatus="independent-chain-review-required",
                GameColorAdmissionAuthorized=false,RuntimeObserved=false,PackageModified=false,PrivateProofInputsRequired=false,DecompCheckoutRequired=false,
                Limitation="Exact native-byte/branch/table/palette replay of a prior bounded interpretation, not independent symbolic execution, live rendering proof, or approval to promote candidate contexts.",
                ReviewedSourceCommit="63f616d3f5c9ed2542eb888f16ad7ab57403557d",NativeSources=sources.ToArray(),NativeChecks=checks.ToArray(),Contexts=contexts.ToArray()};
        }
    }
}
