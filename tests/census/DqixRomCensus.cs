// Read-only resource census for one NDS ROM. Self-contained: it compiles alone with Add-Type and does
// not load the application.
//
// Population A: every FAT entry of the ROM filesystem, one row per occurrence, named from the FNT or
// from the ARM9/ARM7 overlay tables.
// Population B (optional): every member of the NARC containers found in population A, recursively.
//
// The family rule, the structural check and the capability proof table are copies of
// DqixAllFilesBrowser.cs (DqixFamilyMap, DqixStructureCheck, DqixCapabilityLedger.CreateDefault) at
// commit 9992341, so the census speaks the browser's vocabulary. Copies are frozen on purpose: the
// census must not change when the browser does, and the summary records the rule table it used.
// Nothing here writes to the ROM or to a prepared workspace.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixCensusEntry
{
    public string Layer;        // "rom" or "member"
    public string Path;         // "data/a/b.bin", "overlay/overlay_0000.bin", "data/a.narc!3:name"
    public string Container;    // "" for a ROM entry, the container path for a member
    public string MemberName;   // "" for a ROM entry
    public int MemberIndex;     // -1 for a ROM entry
    public long Offset;         // ROM offset for a ROM entry; offset inside its container for a member
    public long Size;
    public string SHA256;
    public string Signature;
    public string Family;
    public string Structure;
    public string Note;
    public string OccurrenceId;   // exact identity: "fat:<index>" or "<parent occurrence>!<member index>"
    public int Depth;             // 0 for a FAT entry, 1+ for a container member
}

public sealed class DqixCensusProof
{
    public string Family;
    public int FilesProved;
    public int PreviewProved;
    public int ExportProved;
    public string Missing;
    public DqixCensusProof(string family, int files, int preview, int export, string missing)
    { Family = family; FilesProved = files; PreviewProved = preview; ExportProved = export; Missing = missing; }
}

// Frozen copies of the application's own rules. Provenance: DqixAllFilesBrowser.cs at 9992341.
public static class DqixCensusRules
{
    public static string ByName(string relativePath)
    {
        string name = (relativePath ?? String.Empty).ToLowerInvariant();
        string extension = Path.GetExtension(name);
        if (extension == ".mods") return "movie";
        if (extension == ".nsbtx" || extension == ".btx" || extension == ".btx0") return "texture";
        if (extension == ".nsbmd" || extension == ".bmd") return "model";
        if (extension == ".nsbca" || extension == ".nsbtp" || extension == ".nsbma" || extension == ".nsbta") return "animation";
        if (extension == ".sseq") return "sequence";
        if (extension == ".sdat" || extension == ".swar" || extension == ".strm") return "audio";
        if (IsArchiveExtension(extension)) return "package";
        if (extension == ".ambl" || extension == ".amdj" || extension == ".bmbl" || extension == ".mapt") return "map";
        if (extension == ".nftr" || name.IndexOf("font", StringComparison.Ordinal) >= 0) return "font";
        if (name.IndexOf("str_", StringComparison.Ordinal) >= 0 || extension == ".mes") return "text";
        if (extension == ".bncg" || extension == ".bncl" || extension == ".bnsc" || extension == ".nclr"
            || extension == ".ncgr" || extension == ".bcfg" || extension == ".cchr") return "texture-member";
        if (extension == ".spr") return "sprite";
        if (extension == ".ncer") return "cell";
        if (extension == ".nanr") return "cell-animation";
        if (extension == ".obg") return "minimap";
        if (extension == ".mbk" || extension == ".map") return "minimap-manifest";
        if (extension == ".col2") return "collision";
        if (extension == ".bmdj" || extension == ".bmmp" || extension == ".bmed" || extension == ".bpos" || extension == ".dat") return "script";
        if (extension == ".stb") return "event-script";
        if (extension == ".bact") return "battle-action";
        if (extension == ".nat") return "data-table";
        if (extension == ".lia") return "screen-layer";
        if (extension == ".beff") return "effect-table";
        if (extension == ".sadl") return "sound-defines";
        return "unknown";
    }

    public static bool IsArchiveExtension(string extension)
    {
        return extension == ".chr" || extension == ".gp2" || extension == ".gp1" || extension == ".pac" || extension == ".narc"
            || extension == ".bat" || extension == ".bats" || extension == ".mon" || extension == ".cmot"
            || extension == ".npc" || extension == ".mse" || extension == ".cmed" || extension == ".nsarc";
    }

    public static string ByContent(byte[] head)
    {
        if (head == null || head.Length < 4) return null;
        int a = head[0], b = head[1], c = head[2], d = head[3];
        if (a == 'N') { if (b == 'A' && c == 'R' && d == 'C') return "package"; }
        if (a == 'G') { if (b == 'P' && c == 'C' && (d == '1' || d == '2')) return "package"; }
        if (a == 'B')
        {
            if (b == 'T' && c == 'X' && d == '0') return "texture";
            if (b == 'M' && c == 'D' && d == '0') return "model";
            if (b == 'C' && c == 'A' && d == '0') return "animation";
            if (b == 'T' && c == 'P' && d == '0') return "animation";
            if (b == 'M' && c == 'A' && d == '0') return "animation";
            if (b == 'T' && c == 'A' && d == '0') return "animation";
        }
        if (a == 'R') { if (b == 'E' && c == 'C' && d == 'N') return "cell"; }
        if (a == 'R') { if (b == 'N' && c == 'A' && d == 'N') return "cell-animation"; }
        if (a == 'M' && b == 'O' && c == 'D' && d == 'S') return "movie";
        if (a == 'S' && b == 'D' && c == 'A' && d == 'T') return "audio";
        if (a == 'L' && b == 'I' && c == '5' && d == 0) return "screen-layer";
        if (a == 'S' && b == 'B' && c == '2' && d == 0) return "event-script";
        if (a == 0x23 && b == 0x64 && c == 0x65 && d == 0x66) return "sound-defines";
        return null;
    }

    public static string FamilyOf(string relativePath, byte[] head, long length)
    {
        string byContent = ByContent(head);
        if (byContent != null) return byContent;
        string extension = Path.GetExtension((relativePath ?? String.Empty).ToLowerInvariant());
        if (extension == ".bin" || extension == ".mes" || extension == ".dat")
            return IsTable(head, length) ? "text" : ByName(relativePath);
        return ByName(relativePath);
    }

    static int I32(byte[] b, int p) { return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }

    public static bool IsTable(byte[] head, long length)
    {
        return Matches(head, length) || InstructionOnly(head, length);
    }

    static bool Matches(byte[] head, long length)
    {
        if (!MatchesHead(head)) return false;
        int blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (blob > length) return false;
        if (blob == length) return size == 0 && strings == 0;
        if (size <= 0 || blob + size > length) return false;
        if (strings > 65536) return false;
        return true;
    }

    static bool MatchesHead(byte[] head)
    {
        if (head == null || head.Length < 0x20) return false;
        if (head[0] == 0x4E && head[1] == 0x41 && head[2] == 0x52 && head[3] == 0x43) return false;
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (blob < 0x10) return false;
        if (size < 0) return false;
        if (size > 0 && strings <= 0) return false;
        if (blob < head.Length && head[blob] == 0) return false;
        return true;
    }

    static bool InstructionOnly(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return false;
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (size != 0 || strings != 0) return false;
        return blob > 0 && blob == length;
    }

    public static string Signature(byte[] head)
    {
        if (head == null || head.Length == 0) return "(empty)";
        int length = head.Length < 4 ? head.Length : 4;
        bool printable = true;
        for (int i = 0; i < length; i++) if (head[i] < 0x20 || head[i] > 0x7E) { printable = false; break; }
        StringBuilder text = new StringBuilder();
        if (printable)
        {
            for (int i = 0; i < length; i++) text.Append((char)head[i]);
            return text.ToString();
        }
        text.Append("0x");
        for (int i = 0; i < length; i++) text.Append(head[i].ToString("X2", CultureInfo.InvariantCulture));
        return text.ToString();
    }

    static bool Magic(byte[] head, string text)
    {
        return MagicAt(head, 0, text);
    }

    static bool MagicAt(byte[] head, int at, string text)
    {
        if (head == null || at < 0 || head.Length < at + text.Length) return false;
        for (int i = 0; i < text.Length; i++) if (head[at + i] != (byte)text[i]) return false;
        return true;
    }

    static int U16(byte[] head, int at) { if (head == null || at + 1 >= head.Length) return -1; return head[at] | head[at + 1] << 8; }
    static long U32(byte[] head, int at)
    {
        if (head == null || at + 3 >= head.Length) return -1;
        return (long)(uint)(head[at] | head[at + 1] << 8 | head[at + 2] << 16 | head[at + 3] << 24);
    }

    // Copies of DqixStructureCheck (same file, same commit).
    static string Nns(byte[] head, long length, byte[] whole)
    {
        if (head == null || head.Length < 0x14) return "refused: shorter than a Nitro header (16 bytes).";
        long expected = length;
        if (head[0] == 0x10 && head.Length >= 0x18)
        {
            long decoded = (long)(head[1] | head[2] << 8 | head[3] << 16);
            if (decoded <= 0) return "refused: declared decoded size is not a positive size.";
            if (decoded > 0x10000000) return "refused: declared decoded size is larger than any G3D member.";
            // The stream itself decides. A declared size below the payload is normal slack, so the
            // only test that means anything is a real decode that must land on the declared size.
            if (whole != null && whole.Length == length)
            {
                byte[] unpacked;
                try { unpacked = DqixRomCensus.Lz10Decode(whole); }
                catch (Exception) { return "refused: the declared LZ10 stream does not decode."; }
                if (unpacked.Length != decoded)
                    return "refused: the decoded length " + unpacked.Length + " differs from the declared " + decoded + ".";
                return "wrapped: LZ10 wrapper";
            }
            return "wrapped: LZ10 wrapper";
        }
        bool bigMark = head[4] == 0xFF && head[5] == 0xFE;
        bool littleMark = head[4] == 0xFE && head[5] == 0xFF;
        if (!bigMark && !littleMark) return "refused: no byte-order mark.";
        int headerSize = U16(head, 0x0C), sections = U16(head, 0x0E);
        long size = U32(head, 0x08);
        if (headerSize < 0x10) return "refused: declared header size below 16.";
        if (sections <= 0 || sections > 8) return "refused: declared section count outside 1..8.";
        if (size != expected) return "refused: declared size differs from the file length.";
        if (0x10 + sections * 4 > head.Length) return "refused: the section table runs past the bytes read.";
        for (int i = 0; i < sections; i++)
        {
            long offset = U32(head, 0x10 + i * 4);
            if (offset < 0 || offset >= expected) return "refused: a section starts outside the file.";
        }
        return "ok";
    }

    static string Package(byte[] head, long length)
    {
        if (Magic(head, "NARC"))
        {
            long size = U32(head, 0x08);
            if (size != length) return "refused: declared size differs from the file length.";
            return "ok";
        }
        if (Magic(head, "GPC1") || Magic(head, "GPC2"))
            return length < 0x20 ? "refused: shorter than a GPC header (32 bytes)." : "ok";
        // A GPC whose magic sits five bytes in: the container is real, and the prefix is part of it.
        if (head != null && head.Length >= 9 && (MagicAt(head, 5, "GPC1") || MagicAt(head, 5, "GPC2")))
            return length < 0x25 ? "refused: shorter than a prefixed GPC header (37 bytes)." : "ok (prefixed GPC)";
        // A PAC named-record chain: a PAC header, then records with names.
        if (head != null && head.Length >= 4 && (Magic(head, "PAC ") || Magic(head, "PAC\0")))
            return length < 0x10 ? "refused: shorter than a PAC header (16 bytes)." : "ok";
        if (head != null && head.Length > 0 && head[0] == 0x10) return "ok";
        return "refused: no NARC, GPC1/GPC2 (plain or prefixed) or PAC magic.";
    }

    static string NitroCell(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return "refused: shorter than the 16-byte header.";
        if (!Magic(head, "RECN") && !Magic(head, "RNAN")) return "refused: no RECN or RNAN tag.";
        long size = U32(head, 0x08);
        int headerSize = U16(head, 0x0C), blocks = U16(head, 0x0E);
        if (size != length) return "refused: declared size differs from the file length.";
        if (headerSize != 0x10) return "refused: declared header size is not 16.";
        if (blocks != 3) return "refused: declared block count is not 3.";
        return "ok";
    }

    static string Minimap(byte[] head, long length)
    {
        if (head == null || head.Length < 8) return "refused: shorter than the 8-byte header.";
        long tiles = U32(head, 0x04);
        if (tiles < 1 || tiles > 1024) return "refused: tile count outside 1..1024.";
        long afterTiles = 40 + tiles * 32;
        if (afterTiles > length) return "refused: the declared tiles need more bytes than the file has.";
        if ((length - afterTiles) % 2 != 0) return "refused: the screen entries are not whole 2-byte pairs.";
        return "ok";
    }

    static string Lz10(byte[] head, long length, int minimumDecoded)
    {
        if (head == null || head.Length < 4) return "refused: shorter than the 4-byte LZ10 header.";
        if (head[0] != 0x10) return "refused: type byte is not LZ10.";
        long decoded = (long)(head[1] << 16 | head[2] << 8 | head[3]);
        if (decoded < minimumDecoded) return "refused: declared decoded size is below the payload header.";
        return "ok";
    }

    static string Movie(byte[] head, long length)
    {
        if (!Magic(head, "MODS")) return "refused: no MODS magic.";
        long frames = U32(head, 0x08), width = U32(head, 0x0C), height = U32(head, 0x10), table = U32(head, 0x28);
        if (frames <= 0) return "refused: the frame count is zero.";
        if (width <= 0 || height <= 0) return "refused: the picture size is zero.";
        if (table <= 0 || table >= length) return "refused: the keyframe table starts outside the file.";
        return "ok";
    }

    public static string Check(string family, byte[] head, long length)
    {
        return Check(family, head, length, null);
    }

    public static string Check(string family, byte[] head, long length, byte[] whole)
    {
        switch (family)
        {
            case "texture":
            case "model":
            case "animation":
                return Nns(head, length, whole);
            case "package":
                return Package(head, length);
            case "cell":
            case "cell-animation":
                return NitroCell(head, length);
            case "minimap":
                return Magic(head, "NARC") ? Package(head, length) : Minimap(head, length);
            case "collision":
                return Lz10(head, length, 60);
            case "script":
                return Magic(head, "NARC") ? Package(head, length) : Lz10(head, length, 16);
            case "event-script":
                return Magic(head, "SB2") ? "ok" : "refused: no SB2 00 header.";
            case "screen-layer":
                return Magic(head, "LI5") ? "ok" : "refused: no LI5 00 header.";
            case "sound-defines":
                return Magic(head, "#def") ? "ok" : "refused: no #def header.";
            case "audio":
                return Magic(head, "SDAT") ? "ok" : "refused: no SDAT magic.";
            case "movie":
                return Movie(head, length);
            default:
                return "unchecked";
        }
    }

    // DqixCapabilityLedger.CreateDefault() at the same commit, as data: files proved, previews proved,
    // exports proved. -1 means the run proved the path but recorded no count. 0 means not proved.
    public static List<DqixCensusProof> Proofs()
    {
        List<DqixCensusProof> list = new List<DqixCensusProof>();
        list.Add(new DqixCensusProof("texture", 1495, 1495, 1495, ""));
        list.Add(new DqixCensusProof("texture-member", -1, -1, -1, "cell composition (NCER/NANR) is not applied, so a member is shown alone."));
        list.Add(new DqixCensusProof("sprite", 1446, 1446, 1446, ""));
        list.Add(new DqixCensusProof("model", 2517, 2517, 205, "4,510 models name a texture no bank serves; 2,666 of them stay unbound."));
        list.Add(new DqixCensusProof("animation", 5148, 4822, 3, "frames between samples hold the previous sample; shape vertices follow SBC skinning."));
        list.Add(new DqixCensusProof("text", 22736, -1, -1, "the command records that bind a string to a menu slot are not decoded, so the order is file order."));
        list.Add(new DqixCensusProof("package", 4480, 4480, 27, "a package that fails to open is reported as refused and its members stay absent."));
        list.Add(new DqixCensusProof("map", 3, 3, 3, "the BMBL block is an area script, not geometry; the collision surface is the area .col2, which is not exported."));
        list.Add(new DqixCensusProof("font", 3, 3, 3, "the prepared build's font pin drifted after its checkpoint, so font export is refused until the stage re-runs."));
        list.Add(new DqixCensusProof("movie", 6, 6, 3, "the Mobiclip bitstream is decoded by the bundled converter, not by this code."));
        list.Add(new DqixCensusProof("audio", 3, 3, 1, "SSAR sequence archives are not decoded; 17 of 8,809 notes name no resolvable instrument."));
        list.Add(new DqixCensusProof("cell", 138, 0, 0, "the CEBK cell records are not decoded, so a cell cannot be drawn."));
        list.Add(new DqixCensusProof("cell-animation", 108, 0, 0, "the ABNK frame arrays are not decoded."));
        list.Add(new DqixCensusProof("minimap", 268, 0, 0, "the .MBK/.MAP coding is not found, so those files stay raw-only."));
        list.Add(new DqixCensusProof("minimap-manifest", 0, 0, 0, "refuted as a raster; the coded manifest's names are split by control bytes."));
        list.Add(new DqixCensusProof("collision", 1178, 0, 0, "sections 2-4 and the 4-byte tail of each record are not decoded; 651 degenerate triangles carry a zero normal."));
        list.Add(new DqixCensusProof("script", 0, 0, 0, "the opcode table is documented but has not been run over the payloads."));
        list.Add(new DqixCensusProof("event-script", 0, 0, 0, "the block layout fails the offset-table test on 0 of 736 files."));
        list.Add(new DqixCensusProof("battle-action", 0, 0, 0, "the record layer is not decoded; the script framing fails on 0 of 930 files."));
        list.Add(new DqixCensusProof("data-table", 0, 0, 0, "no single record layout: the itemdt 0x3c/0x20 shape fits 3 of 303 files."));
        list.Add(new DqixCensusProof("effect-table", 0, 0, 0, "unexplained: 0x24 is a table size, and the nine sections are not read."));
        list.Add(new DqixCensusProof("screen-layer", 0, 0, 0, "the body is not decoded."));
        list.Add(new DqixCensusProof("sound-defines", 0, 0, 0, "plain text, readable, with no dedicated view."));
        list.Add(new DqixCensusProof("sequence", 0, 0, 0, "SSEQ and SSAR are counted and listed only."));
        return list;
    }
}

public static class DqixRomCensus
{
    const int HeadBytes = 64;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    sealed class Agg
    {
        public int Occ;
        public int Empty;
        public long Bytes;
        public long UniqueBytes;
        public readonly HashSet<string> Unique = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Structure = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly HashSet<string> Examples = new HashSet<string>(StringComparer.Ordinal);
        public void Add(DqixCensusEntry e, string structureKey)
        {
            Occ++;
            if (e.Size == 0) Empty++;
            Bytes += e.Size;
            if (Unique.Add(e.SHA256)) UniqueBytes += e.Size;
            int n;
            Structure.TryGetValue(structureKey, out n);
            Structure[structureKey] = n + 1;
            if (Examples.Count < 3) Examples.Add(e.Path);
        }
    }

    public static string Run(string romPath, string outDir, bool includeMembers)
    {
        if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.");
        if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath);
        Directory.CreateDirectory(outDir);
        DateTime started = DateTime.UtcNow;
        byte[] rom = File.ReadAllBytes(romPath);
        if (rom.Length < 512) throw new InvalidDataException("ROM is too small to be a valid NDS image.");

        string romHash = Hash(rom, 0, rom.Length);
        string title = Ascii(rom, 0, 12), gameCode = Ascii(rom, 12, 4), makerCode = Ascii(rom, 16, 2);

        uint fntOffset = U32(rom, 0x40), fntSize = U32(rom, 0x44);
        uint fatOffset = U32(rom, 0x48), fatSize = U32(rom, 0x4C);
        if ((long)fatOffset + fatSize > rom.Length || (long)fntOffset + fntSize > rom.Length || fntSize < 8 || fatSize % 8 != 0)
            throw new InvalidDataException("NDS FAT/FNT ranges exceed ROM size.");
        int fileCount = checked((int)(fatSize / 8));
        int directories = checked((int)(U32(rom, checked((int)fntOffset + 4)) >> 16));

        Dictionary<int, string> paths = new Dictionary<int, string>();
        WalkFnt(rom, fntOffset, fntOffset, "", paths, new HashSet<uint>(), fntSize, directories, 0);
        Dictionary<int, string> overlays = OverlayNames(rom, fileCount);

        List<DqixCensusEntry> romRows = new List<DqixCensusEntry>(fileCount);
        Dictionary<string, Agg> families = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Agg> unknownGroups = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Agg> codeGroups = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> hashCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        HashSet<string> uniqueHashes = new HashSet<string>(StringComparer.Ordinal);   // both layers
        HashSet<string> uniqueRom = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> uniqueMember = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, long> hashBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        Dictionary<string, string> hashSample = new Dictionary<string, string>(StringComparer.Ordinal);
        HashSet<string> pathSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int unnamed = 0, overlayNamed = 0, collisions = 0, named = 0, empty = 0;
        long bytes = 0;

        for (int i = 0; i < fileCount; i++)
        {
            uint off = U32(rom, checked((int)fatOffset + i * 8));
            uint end = U32(rom, checked((int)fatOffset + i * 8 + 4));
            if (end < off || (long)off + (end - off) > rom.Length) throw new InvalidDataException("Invalid FAT entry " + i + ".");
            long size = (long)end - off;

            string rel;
            if (overlays.TryGetValue(i, out rel)) { overlayNamed++; }
            else
            {
                string fntPath;
                if (paths.TryGetValue(i, out fntPath)) { rel = "data/" + fntPath; named++; }
                else { rel = "unnamed/file_" + i.ToString("D5", Inv) + ".bin"; unnamed++; }
            }
            string key = rel;
            if (!pathSet.Add(key)) { collisions++; key = rel + "~" + i.ToString(Inv); pathSet.Add(key); }

            byte[] head = Head(rom, (int)off, size);
            // Only an LZ10 wrapper needs its whole stream, so only those files are copied.
            byte[] whole = null;
            if (head.Length > 0 && head[0] == 0x10 && size > 0 && size <= 64L * 1024 * 1024 && off + size <= rom.Length)
            {
                whole = new byte[size];
                Array.Copy(rom, (int)off, whole, 0, (int)size);
            }
            DqixCensusEntry e = new DqixCensusEntry();
            e.Layer = "rom"; e.Path = key; e.Container = ""; e.MemberName = ""; e.MemberIndex = -1;
            e.Offset = off; e.Size = size;
            e.OccurrenceId = "fat:" + i.ToString(Inv); e.Depth = 0;
            e.SHA256 = Hash(rom, (int)off, (int)size);
            e.Signature = DqixCensusRules.Signature(head);
            e.Family = DqixCensusRules.FamilyOf(key, head, size);
            e.Structure = DqixCensusRules.Check(e.Family, head, size, whole);
            // A PAC is a container the browser's structure check does not know. The application's own
            // DqixGraphics.ReadPac is the reader; IsPac is its header rule.
            if (size >= 160 && String.Equals(e.Family, "package", StringComparison.OrdinalIgnoreCase)
                && e.Structure.StartsWith("refused", StringComparison.Ordinal))
            {
                byte[] pacBytes = Slice(rom, (int)off, (int)size);
                if (IsPac(pacBytes)) e.Structure = "ok (PAC)";
            }
            if (size == 0) { empty++; e.Note = "empty"; }

            romRows.Add(e);
            bytes += size;
            int prior;
            hashCounts.TryGetValue(e.SHA256, out prior);
            hashCounts[e.SHA256] = prior + 1;
            uniqueRom.Add(e.SHA256);
            if (uniqueHashes.Add(e.SHA256)) hashBytes[e.SHA256] = size;
            if (!hashSample.ContainsKey(e.SHA256)) hashSample[e.SHA256] = key;

            Agg fa;
            if (!families.TryGetValue(e.Family, out fa)) { fa = new Agg(); families[e.Family] = fa; }
            fa.Add(e, StructureKey(e.Structure));

            if (IsCode(key)) { Group(codeGroups, CodeKind(key)).Add(e, StructureKey(e.Structure)); }
            else if (String.Equals(e.Family, "unknown", StringComparison.OrdinalIgnoreCase))
            {
                string ext = Path.GetExtension(key.ToLowerInvariant());
                if (String.IsNullOrEmpty(ext)) ext = "(no extension)";
                Group(unknownGroups, ext).Add(e, e.Signature);
            }
        }

        Dictionary<string, object> memberSummary = null;
        int archiveCount = 0, memberCount = 0, memberEmpty = 0, archiveRefused = 0, compressedMembers = 0;
        long memberBytes = 0;
        int maxMemberDepth = 0, cycleStops = 0;
        Dictionary<int, int> depthHistogram = new Dictionary<int, int>();
        Dictionary<string, int> containerKinds = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, Agg> memberFamilies = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Agg> memberUnknown = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        List<DqixCensusEntry> memberRows = new List<DqixCensusEntry>();
        Dictionary<string, string> archiveNotes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (includeMembers)
        {
            HashSet<string> seenContainers = new HashSet<string>(StringComparer.Ordinal);
            foreach (DqixCensusEntry root in romRows)
            {
                if (root.Size < 16) continue;
                byte[] data = Slice(rom, (int)root.Offset, (int)root.Size);
                string note;
                byte[] payload = Unpack(data, out note);
                if (payload == null) { archiveNotes[root.Path] = note; continue; }
                if (!IsPackage(payload)) continue;
                archiveCount++;
                string kind = ContainerKind(payload);
                int kindCount; containerKinds.TryGetValue(kind, out kindCount); containerKinds[kind] = kindCount + 1;
                OpenContainer(payload, root.Path, root.OccurrenceId, 0, memberRows, seenContainers, memberFamilies, memberUnknown,
                    ref memberCount, ref memberEmpty, ref memberBytes, ref archiveRefused, ref compressedMembers, archiveNotes,
                    ref maxMemberDepth, depthHistogram, ref cycleStops);
            }
            foreach (DqixCensusEntry m in memberRows)
            {
                int prior;
                hashCounts.TryGetValue(m.SHA256, out prior);
                hashCounts[m.SHA256] = prior + 1;
                uniqueMember.Add(m.SHA256);
                if (uniqueHashes.Add(m.SHA256)) hashBytes[m.SHA256] = m.Size;
                if (!hashSample.ContainsKey(m.SHA256)) hashSample[m.SHA256] = m.Path;
            }
            memberSummary = MemberSummary(memberRows, memberFamilies, memberUnknown, archiveCount, archiveRefused);
            memberSummary["CompressedMembers"] = compressedMembers;
        }

        string csv = Path.Combine(outDir, "census.csv");
        using (StreamWriter writer = new StreamWriter(csv, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("layer,occurrence_id,path,container,member_name,member_index,depth,offset,size,sha256,signature,family,structure,structure_detail,note");
            foreach (DqixCensusEntry e in romRows) WriteRow(writer, e);
            foreach (DqixCensusEntry e in memberRows) WriteRow(writer, e);
        }

        Dictionary<string, DqixCensusProof> proofTable = new Dictionary<string, DqixCensusProof>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixCensusProof proof in DqixCensusRules.Proofs()) proofTable[proof.Family] = proof;

        List<string> names = new List<string>(families.Keys);
        names.Sort(delegate (string a, string b)
        {
            int diff = families[b].Occ.CompareTo(families[a].Occ);
            return diff != 0 ? diff : StringComparer.Ordinal.Compare(a, b);
        });
        List<Dictionary<string, object>> familyRows = new List<Dictionary<string, object>>();
        foreach (string name in names)
        {
            Agg fa = families[name];
            DqixCensusProof proof;
            proofTable.TryGetValue(name, out proof);
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Family"] = name;
            row["Occurrences"] = fa.Occ;
            row["UniqueContents"] = fa.Unique.Count;
            row["Bytes"] = fa.Bytes;
            row["UniqueBytes"] = fa.UniqueBytes;
            row["Empty"] = fa.Empty;
            row["Structure"] = Sorted(fa.Structure);
            row["Examples"] = new List<string>(fa.Examples);
            row["NativeReader"] = proof != null && proof.FilesProved != 0;
            row["Preview"] = proof != null && proof.PreviewProved != 0;
            row["ConvertedExport"] = proof != null && proof.ExportProved != 0;
            row["LedgerFilesProved"] = proof == null ? 0 : proof.FilesProved;
            row["LedgerPreviewProved"] = proof == null ? 0 : proof.PreviewProved;
            row["LedgerExportProved"] = proof == null ? 0 : proof.ExportProved;
            row["LedgerMissing"] = proof == null ? "" : proof.Missing;
            familyRows.Add(row);
        }

        // Per-occurrence capability, both layers. Each row inherits its family's proven path (the
        // frozen ledger) and is counted on its own; a row whose own structure check refused is counted
        // in RefusedStructure. Two denominators are printed: every occurrence, and every occurrence
        // without the 35 ARM9 overlays and the .svn-base leftovers.
        List<DqixCensusEntry> allRows = new List<DqixCensusEntry>(romRows);
        allRows.AddRange(memberRows);
        int allOcc = 0, adjustedOcc = 0, excludedOcc = 0;
        int readAll = 0, readAdj = 0, previewAll = 0, previewAdj = 0, exportAll = 0, exportAdj = 0;
        int refusedAll = 0, refusedAdj = 0, noReaderAll = 0, noReaderAdj = 0;
        foreach (DqixCensusEntry row in allRows)
        {
            bool excluded = IsCode(row.Path)
                || (row.Note != null && row.Note.IndexOf("version-control", StringComparison.Ordinal) >= 0);
            allOcc++;
            if (excluded) excludedOcc++; else adjustedOcc++;
            bool refusedHere = row.Structure != null && row.Structure.StartsWith("refused", StringComparison.Ordinal);
            if (refusedHere) { refusedAll++; if (!excluded) refusedAdj++; }
            DqixCensusProof proof;
            if (!proofTable.TryGetValue(row.Family, out proof) || proof == null) { noReaderAll++; if (!excluded) noReaderAdj++; continue; }
            if (proof.FilesProved != 0) { readAll++; if (!excluded) readAdj++; }
            else { noReaderAll++; if (!excluded) noReaderAdj++; }
            if (proof.PreviewProved != 0) { previewAll++; if (!excluded) previewAdj++; }
            if (proof.ExportProved != 0) { exportAll++; if (!excluded) exportAdj++; }
        }
        Dictionary<string, object> capability = new Dictionary<string, object>();
        capability["Occurrences"] = allOcc;
        capability["ExcludedOccurrences"] = excludedOcc;
        capability["AdjustedOccurrences"] = adjustedOcc;
        capability["RawExportAll"] = allOcc;
        capability["RawExportAdjusted"] = adjustedOcc;
        capability["NativeReader"] = readAll;
        capability["NativeReaderAdjusted"] = readAdj;
        capability["Preview"] = previewAll;
        capability["PreviewAdjusted"] = previewAdj;
        capability["ConvertedExport"] = exportAll;
        capability["ConvertedExportAdjusted"] = exportAdj;
        capability["NoNativeReader"] = noReaderAll;
        capability["NoNativeReaderAdjusted"] = noReaderAdj;
        capability["RefusedStructure"] = refusedAll;
        capability["RefusedStructureAdjusted"] = refusedAdj;

        Dictionary<string, object> population = new Dictionary<string, object>();
        population["Occurrences"] = fileCount;
        population["UniqueContents"] = uniqueRom.Count;
        population["DuplicateOccurrencesHidden"] = fileCount - uniqueRom.Count;
        population["Bytes"] = bytes;
        population["UniqueBytes"] = SumUnique(hashBytes, uniqueRom);
        population["MemberUniqueContents"] = uniqueMember.Count;
        population["AllLayersOccurrences"] = fileCount + memberCount;
        population["AllLayersUniqueContents"] = uniqueHashes.Count;
        population["AllLayersDuplicateOccurrencesHidden"] = (fileCount + memberCount) - uniqueHashes.Count;
        population["EmptyOccurrences"] = empty;
        population["NamedByFnt"] = named;
        population["NamedByOverlayTable"] = overlayNamed;
        population["Unnamed"] = unnamed;
        population["PathCollisionsResolved"] = collisions;

        List<Dictionary<string, object>> shared = new List<Dictionary<string, object>>();
        foreach (KeyValuePair<string, int> pair in hashCounts)
        {
            if (pair.Value < 2) continue;
            Dictionary<string, object> row = new Dictionary<string, object>();
            long size;
            if (!hashBytes.TryGetValue(pair.Key, out size)) size = 0;
            string sample;
            if (!hashSample.TryGetValue(pair.Key, out sample)) sample = "";
            row["SHA256"] = pair.Key; row["Occurrences"] = pair.Value; row["Bytes"] = size;
            row["Example"] = sample;
            shared.Add(row);
        }
        shared.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
        { return ((int)b["Occurrences"]).CompareTo((int)a["Occurrences"]); });
        if (shared.Count > 40) shared.RemoveRange(40, shared.Count - 40);

        Dictionary<string, object> regions = new Dictionary<string, object>();
        regions["Header"] = RegionRow(rom, 0, 512, hashCounts);
        int arm9Size = checked((int)U32(rom, 0x2C));
        int arm9End = checked((int)U32(rom, 0x20) + arm9Size);
        int arm9Length = arm9Size;
        if (arm9End <= rom.Length - 12 && U32(rom, arm9End) == 0xDEC00621U) arm9Length += 12;
        regions["Arm9"] = RegionRow(rom, checked((int)U32(rom, 0x20)), arm9Length, hashCounts);
        regions["Arm7"] = RegionRow(rom, checked((int)U32(rom, 0x30)), checked((int)U32(rom, 0x3C)), hashCounts);
        // y9.bin and y7.bin are the overlay tables the extractor writes beside the FAT files.
        regions["Y9"] = RegionRow(rom, checked((int)U32(rom, 0x50)), checked((int)U32(rom, 0x54)), hashCounts);
        regions["Y7"] = RegionRow(rom, checked((int)U32(rom, 0x58)), checked((int)U32(rom, 0x5C)), hashCounts);

        DateTime ended = DateTime.UtcNow;
        double seconds = (ended - started).TotalSeconds;
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["GeneratedUtc"] = ended.ToString("o", Inv);
        summary["Rom"] = new Dictionary<string, object> {
            { "Path", Path.GetFullPath(romPath) }, { "SHA256", romHash }, { "Bytes", rom.Length },
            { "Title", title }, { "GameCode", gameCode }, { "MakerCode", makerCode } };
        summary["Method"] = "Population A is every FAT entry of the ROM filesystem, read from the ROM bytes; names come from "
            + "the FNT and the ARM9/ARM7 overlay tables. Population B is every member of the NARC containers found in population A, "
            + "recursively. Family, structure and capability use frozen copies of the application's own rules "
            + "(DqixAllFilesBrowser.cs at 9992341). Nothing was read from a prepared workspace.";
        summary["RomFileSystem"] = new Dictionary<string, object> {
            { "FatEntries", fileCount }, { "FatBytes", fatSize }, { "FntBytes", fntSize },
            { "FntDirectories", directories }, { "FntNamedFiles", paths.Count }, { "OverlayEntries", overlays.Count } };
        summary["Population"] = population;
        summary["Capability"] = capability;
        summary["Families"] = familyRows;
        summary["Unidentified"] = GroupRows(unknownGroups);
        summary["Code"] = GroupRows(codeGroups);
        summary["Regions"] = regions;
        summary["Partition"] = Partition(rom, romRows, fntOffset, fntSize, fatOffset, fatSize);
        summary["Recursion"] = new Dictionary<string, object> {
            { "DepthLimit", 3 }, { "MaxMemberDepth", maxMemberDepth },
            { "ContainersVisited", archiveCount }, { "CycleStops", cycleStops },
            { "MembersByDepth", DepthRows(depthHistogram) },
            { "Note", "A container is opened only when its SHA-256 has not been seen before, so a cycle stops on its first repeat. Depth is the nesting level of the member; the guard refuses to open a container deeper than 3." } };
        summary["ContainerVariants"] = Sorted(containerKinds);
        summary["CapabilityStates"] = CapabilityStates(allRows, proofTable);
        summary["SharedContents"] = shared;
        summary["Members"] = memberSummary;
        if (includeMembers)
        {
            Dictionary<string, object> refusals = new Dictionary<string, object>();
            List<string> refusalKeys = new List<string>(archiveNotes.Keys);
            refusalKeys.Sort(StringComparer.Ordinal);
            foreach (string key in refusalKeys) refusals[key] = archiveNotes[key];
            summary["ArchiveRefusals"] = refusals;
        }
        summary["ElapsedSeconds"] = Math.Round(seconds, 2);
        summary["BytesPerSecond"] = seconds > 0 ? (long)(bytes / seconds) : 0;
        summary["OccurrencesPerSecond"] = seconds > 0 ? (long)(fileCount / seconds) : 0;

        string json = Path.Combine(outDir, "census-summary.json");
        File.WriteAllText(json, Json.Serialize(summary), new UTF8Encoding(false));
        return json;
    }

    static void OpenContainer(byte[] payload, string containerPath, string containerId, int depth, List<DqixCensusEntry> rows,
        HashSet<string> seen, Dictionary<string, Agg> memberFamilies, Dictionary<string, Agg> memberUnknown,
        ref int memberCount, ref int memberEmpty, ref long memberBytes, ref int refused, ref int compressedMembers,
        Dictionary<string, string> notes, ref int maxDepth, Dictionary<int, int> depthHistogram, ref int cycleStops)
    {
        if (depth > 3) return;
        string containerHash = Hash(payload, 0, payload.Length);
        if (!seen.Add(containerHash)) { cycleStops++; return; }
        List<Member> members;
        try { members = PackageMembers(payload); }
        catch (Exception error) { refused++; notes[containerPath] = error.Message; return; }

        HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < members.Count; i++)
        {
            Member member = members[i];
            byte[] data = member.Data ?? new byte[0];
            string key = member.Name;
            if (!usedNames.Add(key)) key = member.Name + "~" + i.ToString(Inv);
            byte[] head = Head(data, 0, data.Length);
            DqixCensusEntry e = new DqixCensusEntry();
            e.Layer = "member";
            e.Path = containerPath + "!" + key;
            e.Container = containerPath;
            e.MemberName = member.Name;
            e.MemberIndex = member.Index;
            e.OccurrenceId = containerId + "!" + member.Index.ToString(Inv);
            e.Depth = depth + 1;
            e.Offset = member.Offset;
            e.Size = data.Length;
            if (e.Depth > maxDepth) maxDepth = e.Depth;
            int depthCount; depthHistogram.TryGetValue(e.Depth, out depthCount); depthHistogram[e.Depth] = depthCount + 1;
            e.SHA256 = Hash(data, 0, data.Length);
            e.Signature = DqixCensusRules.Signature(head);
            e.Family = DqixCensusRules.FamilyOf(key, head, data.Length);
            e.Structure = DqixCensusRules.Check(e.Family, head, data.Length, data);
            if (data.Length == 0) { memberEmpty++; e.Note = "empty"; }
            if (key.ToLowerInvariant().IndexOf(".svn", StringComparison.Ordinal) >= 0)
                e.Note = "not a game resource: version-control leftover";
            if (member.Compressed) { compressedMembers++; e.Note = "stored compressed, type " + member.CompressionType; }
            rows.Add(e);
            memberCount++;
            memberBytes += data.Length;

            Agg fa;
            if (!memberFamilies.TryGetValue(e.Family, out fa)) { fa = new Agg(); memberFamilies[e.Family] = fa; }
            fa.Add(e, StructureKey(e.Structure));
            if (String.Equals(e.Family, "unknown", StringComparison.OrdinalIgnoreCase))
            {
                string ext = Path.GetExtension(key.ToLowerInvariant());
                if (String.IsNullOrEmpty(ext)) ext = "(no extension)";
                Group(memberUnknown, ext).Add(e, e.Signature);
            }

            if (data.Length >= 16)
            {
                string note;
                byte[] nested = Unpack(data, out note);
                if (nested != null && IsPackage(nested) && (IsNarc(nested) || IsGpc(nested)))
                    OpenContainer(nested, e.Path, e.OccurrenceId, depth + 1, rows, seen, memberFamilies, memberUnknown,
                        ref memberCount, ref memberEmpty, ref memberBytes, ref refused, ref compressedMembers, notes,
                        ref maxDepth, depthHistogram, ref cycleStops);
            }
        }
    }

    // One package as its own reader returns it: NARC members in index order, GPC members by name.
    static List<Member> PackageMembers(byte[] payload)
    {
        List<Member> result = new List<Member>();
        if (IsPac(payload)) return PacRead(payload);
        if (IsNarc(payload))
        {
            List<Member> members = NarcRead(payload);
            Dictionary<int, string> narcNames = NarcNames(payload);
            foreach (Member member in members)
            {
                string name;
                if (!narcNames.TryGetValue(member.Index, out name) || String.IsNullOrEmpty(name))
                    name = member.Index.ToString("D4", Inv) + ".bin";
                member.Name = name;
                result.Add(member);
            }
            return result;
        }
        return GpcRead(payload);
    }

    static Dictionary<string, object> MemberSummary(List<DqixCensusEntry> rows, Dictionary<string, Agg> families,
        Dictionary<string, Agg> unknown, int archives, int refused)
    {
        HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0; int empty = 0;
        foreach (DqixCensusEntry e in rows) { unique.Add(e.SHA256); bytes += e.Size; if (e.Size == 0) empty++; }
        List<string> names = new List<string>(families.Keys);
        names.Sort(delegate (string a, string b)
        {
            int diff = families[b].Occ.CompareTo(families[a].Occ);
            return diff != 0 ? diff : StringComparer.Ordinal.Compare(a, b);
        });
        List<Dictionary<string, object>> familyRows = new List<Dictionary<string, object>>();
        foreach (string name in names)
        {
            Agg fa = families[name];
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Family"] = name; row["Occurrences"] = fa.Occ; row["UniqueContents"] = fa.Unique.Count;
            row["Bytes"] = fa.Bytes; row["Empty"] = fa.Empty; row["Structure"] = Sorted(fa.Structure);
            row["Examples"] = new List<string>(fa.Examples);
            familyRows.Add(row);
        }
        Dictionary<string, object> result = new Dictionary<string, object>();
        result["ArchivesOpened"] = archives;
        result["ArchivesRefused"] = refused;
        result["Members"] = rows.Count;
        result["UniqueContents"] = unique.Count;
        result["DuplicateOccurrencesHidden"] = rows.Count - unique.Count;
        result["Bytes"] = bytes;
        result["EmptyMembers"] = empty;
        result["Families"] = familyRows;
        result["Unidentified"] = GroupRows(unknown);
        result["Note"] = "Member occurrences of the NARC containers in this ROM, read from the ROM bytes. An archive member that is itself a NARC was opened to depth 3.";
        return result;
    }

    sealed class Member
    {
        public int Index, Offset, Length, CompressionType;
        public string Name;
        public byte[] Data;
        public bool Compressed;
    }

    static List<Member> NarcRead(byte[] b)
    {
        Require(b.Length >= 16 && b[0] == 'N' && b[1] == 'A' && b[2] == 'R' && b[3] == 'C', "Expected NARC container.");
        Require(N16(b, 4) == 0xFFFE && N32(b, 8) == b.Length, "Invalid NARC header/length.");
        int offset = N16(b, 12), blocks = N16(b, 14);
        Require(offset >= 16 && blocks >= 2, "Invalid NARC block table.");
        int fat = -1, payload = -1, payloadLength = 0, members = 0;
        for (int i = 0; i < blocks; i++)
        {
            Require(offset <= b.Length - 8, "Truncated NARC block.");
            string magic = Encoding.ASCII.GetString(b, offset, 4);
            int size = N32(b, offset + 4);
            Require(size >= 8 && size <= b.Length - offset, "Invalid NARC block size.");
            if (magic == "BTAF")
            {
                Require(fat < 0 && size >= 12, "Duplicate/truncated NARC allocation block.");
                members = N16(b, offset + 8);
                Require(members <= (size - 12) / 8, "Truncated NARC allocation entries.");
                fat = offset + 12;
            }
            if (magic == "GMIF")
            {
                Require(payload < 0, "Duplicate NARC payload.");
                payload = offset + 8; payloadLength = size - 8;
            }
            offset += size;
        }
        Require(offset == b.Length && fat >= 0 && payload >= 0, "Incomplete NARC blocks.");
        List<Member> result = new List<Member>();
        int previousEnd = 0;
        for (int i = 0; i < members; i++)
        {
            int start = N32(b, fat + i * 8), end = N32(b, fat + i * 8 + 4);
            Require(start >= previousEnd && end >= start && end <= payloadLength, "Invalid/overlapping NARC member range.");
            Member member = new Member();
            member.Index = i; member.Offset = payload + start; member.Length = end - start;
            member.Data = new byte[member.Length];
            Buffer.BlockCopy(b, member.Offset, member.Data, 0, member.Length);
            result.Add(member); previousEnd = end;
        }
        return result;
    }

    // Copy of DqixGpcVerifier (same commit): GPC1 stores members as they are; GPC2 stores each member
    // as a compressed stream that Decode unpacks. Member bytes are the decoded native bytes.
    static List<Member> GpcRead(byte[] b)
    {
        Require(b.Length <= 128 * 1024 * 1024, "GPC input exceeds the bounded limit.");
        Bounds(b, 0, 20);
        string signature = Encoding.ASCII.GetString(b, 0, 4);
        Require(signature == "GPC1" || signature == "GPC2", "Expected a GPC1/GPC2 container.");
        int count = N16(b, 4) & 4095, tableOffset = N16(b, 6) * 4;
        int namesOffset = N16(b, 8) * 4, dataOffset = N16(b, 10) * 4;
        uint flags = G32(b, 16);
        Require(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= b.Length,
            "Invalid GPC header/table boundaries.");
        Require((flags >> 29) == 0 && (long)(flags & 0x0FFFFFFF) * 4 == b.Length - dataOffset,
            "GPC payload-size/flag mismatch.");
        byte[] table, names;
        if (signature == "GPC2")
        {
            Require((G32(b, tableOffset) >> 3) == N16(b, 12) * 4 &&
                (G32(b, namesOffset) >> 3) == N16(b, 14) * 4,
                "GPC compressed metadata prefixes differ from declared lengths.");
            table = GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset));
            names = GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset));
        }
        else
        {
            table = Slice(b, tableOffset, namesOffset - tableOffset);
            names = Slice(b, namesOffset, dataOffset - namesOffset);
        }
        Require(table.Length == count * 12, "GPC member table count/size mismatch.");
        bool uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        List<Member> result = new List<Member>();
        uint previousCrc = 0;
        for (int i = 0; i < count; i++)
        {
            uint crc = G32(table, i * 12);
            Require(i == 0 || crc > previousCrc, "GPC CRC table is not strictly ordered.");
            previousCrc = crc;
            int offset = checked(dataOffset + (int)(G32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            int storedLength = (int)(G32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, offset, storedLength);
            Require(offset >= dataOffset && storedLength > 0, "Invalid GPC member range.");
            Member member = new Member();
            member.Index = i; member.Offset = offset; member.Length = storedLength;
            result.Add(member);
        }
        List<Member> physical = new List<Member>(result);
        physical.Sort(delegate (Member a, Member c) { return a.Offset.CompareTo(c.Offset); });
        int nameOffset = 0, previousEnd = dataOffset;
        Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        foreach (Member member in physical)
        {
            Require(member.Offset >= previousEnd, "Overlapping GPC members.");
            previousEnd = member.Offset + member.Length;
            int end = nameOffset;
            while (end < names.Length && names[end] != 0) end++;
            Require(end > nameOffset && end < names.Length, "Missing/unterminated GPC filename.");
            byte[] nameBytes = Slice(names, nameOffset, end - nameOffset);
            nameOffset = end + 1;
            member.Name = encoding.GetString(nameBytes);
            Require(NameCrc(nameBytes) == G32(table, member.Index * 12), "GPC filename CRC does not match its table entry.");
            byte[] stored = Slice(b, member.Offset, member.Length);
            if (uncompressed) { member.Data = stored; member.CompressionType = -1; }
            else
            {
                uint prefix = G32(stored, 0);
                member.CompressionType = (int)(prefix & 7);
                member.Data = GpcDecode(stored);
                member.Compressed = true;
            }
        }
        return result;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        uint prefix = G32(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        Require(method <= 4 && length <= 128 * 1024 * 1024, "Unsupported compression type or excessive decoded size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            Bounds(bytes, source, length); Buffer.BlockCopy(bytes, source, output, 0, length);
            source += length; target = length;
        }
        else if (method == 1)
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0) { Bounds(bytes, source, 1); output[target++] = bytes[source++]; }
                    else
                    {
                        Bounds(bytes, source, 2); int first = bytes[source++], second = bytes[source++];
                        int count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        Require(distance <= target && count <= length - target, "Invalid proprietary LZ backreference.");
                        for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            Bounds(bytes, source, 1);
            int treeStart = source, treeLength = (bytes[source] + 1) * 2;
            Bounds(bytes, treeStart, treeLength); source += treeLength;
            int node = 1, nibble = 0; uint bits = 0; int available = 0;
            while (target < length)
            {
                if (available == 0) { bits = G32(bytes, source); source += 4; available = 32; }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                Require(node > 0 && node < treeLength, "Invalid Huffman tree node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                Require(child < treeLength, "Huffman child is outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    Require(value < 16, "Invalid four-bit Huffman symbol.");
                    if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                    else { output[target++] |= (byte)(value << 4); nibble = 0; }
                }
            }
        }
        else
        {
            while (target < length)
            {
                Bounds(bytes, source, 1); int control = bytes[source++];
                int count = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                Require(count <= length - target, "RLE run exceeds decoded size.");
                if ((control & 128) == 0)
                { Bounds(bytes, source, count); Buffer.BlockCopy(bytes, source, output, target, count); source += count; target += count; }
                else
                {
                    Bounds(bytes, source, 1); byte value = bytes[source++];
                    for (int i = 0; i < count; i++) output[target++] = value;
                }
            }
        }
        Require(bytes.Length - source <= 3, "Unexplained trailing compressed bytes.");
        return output;
    }

    // Copy of DqixGpcVerifier.NameCRC: the table's first word is the CRC of the CP932 name bytes.
    static uint NameCrc(byte[] bytes)
    {
        uint crc = UInt32.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320U);
        }
        return ~crc;
    }

    // GPC table fields are unsigned: a name CRC can set the top bit.
    static uint G32(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 4, "GPC field bounds.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    static void Bounds(byte[] bytes, int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && offset <= bytes.Length - length, "GPC range is outside the source.");
    }

    static bool IsGpc(byte[] b)
    {
        return b.Length >= 4 && b[0] == 'G' && b[1] == 'P' && b[2] == 'C' && (b[3] == '1' || b[3] == '2');
    }

    static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int N16(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 2, "NARC field bounds.");
        return b[p] | b[p + 1] << 8;
    }
    static int N32(byte[] b, int p)
    {
        Require(p >= 0 && p <= b.Length - 4, "NARC field bounds.");
        long n = (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
        Require(n <= Int32.MaxValue, "NARC offset limit.");
        return (int)n;
    }

    static string ContainerKind(byte[] b)
    {
        if (IsPac(b)) return "PAC";
        if (IsNarc(b)) return "NARC";
        if (IsGpc(b)) return b.Length >= 4 && b[3] == '2' ? "GPC2" : "GPC1";
        return "other";
    }

    // Every byte of the ROM belongs to one part of this partition: a FAT entry, a named non-FAT table,
    // or a gap that no FAT entry and no named table covers. The declared parts minus the overlap must
    // equal the covered bytes, and the covered bytes plus the gaps must equal the ROM length.
    static Dictionary<string, object> Partition(byte[] rom, List<DqixCensusEntry> rows,
        uint fntOffset, uint fntSize, uint fatOffset, uint fatSize)
    {
        long romBytes = rom.Length;
        List<long[]> spans = new List<long[]>();
        long fatBytes = 0;
        foreach (DqixCensusEntry e in rows)
        {
            spans.Add(new long[] { e.Offset, e.Offset + e.Size });
            fatBytes += e.Size;
        }
        List<Dictionary<string, object>> tableRows = new List<Dictionary<string, object>>();
        long tableBytes = 0;
        AddTable(tableRows, rom, "header", 0, 512, ref tableBytes);
        AddTable(tableRows, rom, "fnt-table", fntOffset, fntSize, ref tableBytes);
        AddTable(tableRows, rom, "fat-table", fatOffset, fatSize, ref tableBytes);
        // The code images and the two overlay tables sit outside the FAT. The ARM9 image may carry a
        // 12-byte footer, which the Regions block already measures; it is named here as well.
        int arm9Offset = checked((int)U32(rom, 0x20)), arm9Size = checked((int)U32(rom, 0x2C));
        int arm9End = arm9Offset + arm9Size;
        int arm9Total = arm9Size;
        if (arm9End <= rom.Length - 12 && U32(rom, arm9End) == 0xDEC00621U) arm9Total += 12;
        AddTable(tableRows, rom, "arm9-image", (uint)arm9Offset, (uint)arm9Total, ref tableBytes);
        AddTable(tableRows, rom, "arm7-image", U32(rom, 0x30), U32(rom, 0x3C), ref tableBytes);
        AddTable(tableRows, rom, "arm9-overlay-table", U32(rom, 0x50), U32(rom, 0x54), ref tableBytes);
        AddTable(tableRows, rom, "arm7-overlay-table", U32(rom, 0x58), U32(rom, 0x5C), ref tableBytes);
        int bannerOffset = checked((int)U32(rom, 0x68));
        if (bannerOffset > 0 && bannerOffset < rom.Length)
            AddTable(tableRows, rom, "banner", (uint)bannerOffset, (uint)Math.Min(0x840, rom.Length - bannerOffset), ref tableBytes);
        foreach (Dictionary<string, object> row in tableRows)
            spans.Add(new long[] { (long)row["Offset"], (long)row["Offset"] + (long)row["Size"] });

        spans.Sort(delegate (long[] a, long[] b) { int d = a[0].CompareTo(b[0]); return d != 0 ? d : a[1].CompareTo(b[1]); });
        long covered = 0, overlap = 0, previousEnd = 0;
        List<long[]> gaps = new List<long[]>();
        foreach (long[] span in spans)
        {
            if (span[0] > previousEnd) gaps.Add(new long[] { previousEnd, span[0] });
            if (span[0] < previousEnd) overlap += Math.Min(previousEnd, span[1]) - span[0];
            if (span[1] > previousEnd) previousEnd = span[1];
            if (span[1] > covered) covered = span[1];
            if (span[0] < 0 || span[1] > romBytes) throw new InvalidDataException("Partition span outside the ROM.");
        }
        if (covered < romBytes) gaps.Add(new long[] { covered, romBytes });

        List<Dictionary<string, object>> gapRows = new List<Dictionary<string, object>>();
        long gapBytes = 0;
        foreach (long[] gap in gaps)
        {
            if (gap[1] <= gap[0]) continue;
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Kind"] = "gap";
            row["Name"] = "unused:0x" + gap[0].ToString("X", Inv);
            row["Offset"] = gap[0]; row["Size"] = gap[1] - gap[0];
            row["SHA256"] = Hash(rom, (int)gap[0], (int)(gap[1] - gap[0]));
            row["Note"] = "no FAT entry and no named table covers this range";
            gapRows.Add(row); gapBytes += gap[1] - gap[0];
        }

        long uniqueCovered = 0, last = 0;
        foreach (long[] span in spans)
        {
            long start = Math.Max(span[0], last);
            if (span[1] > start) { uniqueCovered += span[1] - start; last = span[1]; }
        }
        Dictionary<string, object> result = new Dictionary<string, object>();
        result["RomBytes"] = romBytes;
        result["FatEntries"] = rows.Count;
        result["FatEntryBytes"] = fatBytes;
        result["NonFatRegions"] = tableRows.Count;
        result["NonFatBytes"] = tableBytes;
        result["GapRegions"] = gapRows.Count;
        result["GapBytes"] = gapBytes;
        result["OverlapBytes"] = overlap;
        result["CoveredBytes"] = uniqueCovered;
        result["DeclaredBytes"] = fatBytes + tableBytes;
        result["Matches"] = (fatBytes + tableBytes - overlap == uniqueCovered) && (uniqueCovered + gapBytes == romBytes);
        result["Identity"] = "FatEntryBytes + NonFatBytes - OverlapBytes = CoveredBytes; CoveredBytes + GapBytes = RomBytes";
        result["Tables"] = tableRows;
        result["Gaps"] = gapRows;
        result["LargestGaps"] = Largest(gapRows, 10);
        return result;
    }

    static void AddTable(List<Dictionary<string, object>> rows, byte[] rom, string name, uint offset, uint size, ref long total)
    {
        if (size == 0 || (long)offset + size > rom.Length) return;
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["Kind"] = "non-fat"; row["Name"] = name; row["Offset"] = (long)offset; row["Size"] = (long)size;
        row["SHA256"] = Hash(rom, (int)offset, (int)size);
        row["Note"] = "named by the NDS header, not by a FAT entry";
        rows.Add(row); total += size;
    }

    static Dictionary<string, object> DepthRows(Dictionary<int, int> depth)
    {
        List<int> keys = new List<int>(depth.Keys);
        keys.Sort();
        Dictionary<string, object> rows = new Dictionary<string, object>();
        foreach (int key in keys) rows[key.ToString(Inv)] = depth[key];
        return rows;
    }

    static List<Dictionary<string, object>> Largest(List<Dictionary<string, object>> rows, int count)
    {
        List<Dictionary<string, object>> copy = new List<Dictionary<string, object>>(rows);
        copy.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
        { return ((long)b["Size"]).CompareTo((long)a["Size"]); });
        if (copy.Count > count) copy.RemoveRange(count, copy.Count - count);
        return copy;
    }

    // Twelve capability states, counted per occurrence and per unique content. States 10-12 come from
    // the frozen family ledger, so their basis is the family and not a per-file proof; each row says so.
    static List<Dictionary<string, object>> CapabilityStates(List<DqixCensusEntry> rows, Dictionary<string, DqixCensusProof> proofs)
    {
        string[] names = {
            "bytes-available", "sha256-computed", "family-identified", "identity-named",
            "ancestry-recorded", "structure-checked", "structure-verified", "structure-refused",
            "raw-exportable", "native-reader", "preview", "decoded-export"
        };
        List<Dictionary<string, object>> result = new List<Dictionary<string, object>>();
        foreach (string name in names)
        {
            int occurrences = 0; HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
            string basis = "occurrence";
            foreach (DqixCensusEntry e in rows)
            {
                bool hit;
                if (name == "bytes-available" || name == "raw-exportable") hit = true;
                else if (name == "sha256-computed") hit = !String.IsNullOrEmpty(e.SHA256) && e.SHA256.Length == 64;
                else if (name == "family-identified") hit = !String.Equals(e.Family, "unknown", StringComparison.OrdinalIgnoreCase);
                else if (name == "identity-named") hit = e.Path != null && !e.Path.StartsWith("unnamed/", StringComparison.Ordinal);
                else if (name == "ancestry-recorded") hit = !String.IsNullOrEmpty(e.OccurrenceId);
                else if (name == "structure-checked") hit = e.Structure != null && !String.Equals(e.Structure, "unchecked", StringComparison.Ordinal);
                else if (name == "structure-verified") hit = e.Structure != null && (e.Structure == "ok" || e.Structure.StartsWith("ok (", StringComparison.Ordinal));
                else if (name == "structure-refused") hit = e.Structure != null && e.Structure.StartsWith("refused", StringComparison.Ordinal);
                else
                {
                    basis = "family-ledger";
                    DqixCensusProof proof;
                    if (!proofs.TryGetValue(e.Family, out proof) || proof == null) hit = false;
                    else if (name == "native-reader") hit = proof.FilesProved != 0;
                    else if (name == "preview") hit = proof.PreviewProved != 0;
                    else hit = proof.ExportProved != 0;
                }
                if (!hit) continue;
                occurrences++; unique.Add(e.SHA256);
            }
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["State"] = name; row["Occurrences"] = occurrences; row["UniqueContents"] = unique.Count; row["Basis"] = basis;
            result.Add(row);
        }
        return result;
    }

    static Dictionary<string, object> RegionRow(byte[] rom, int offset, int length, Dictionary<string, int> hashCounts)
    {
        string hash = Hash(rom, offset, length);
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["Offset"] = offset; row["Size"] = length; row["SHA256"] = hash;
        int stored;
        row["AlsoAFatEntry"] = hashCounts.TryGetValue(hash, out stored) && stored > 0;
        return row;
    }

    static bool IsCode(string path)
    {
        string p = path.ToLowerInvariant();
        return p == "header.bin" || p == "arm9.bin" || p == "arm7.bin" || p == "y9.bin" || p == "y7.bin"
            || p.StartsWith("overlay/", StringComparison.Ordinal) || p.StartsWith("overlay7/", StringComparison.Ordinal);
    }

    static string CodeKind(string path)
    {
        if (path.EndsWith("header.bin", StringComparison.OrdinalIgnoreCase)) return "header";
        if (path.EndsWith("arm9.bin", StringComparison.OrdinalIgnoreCase)) return "arm9";
        if (path.EndsWith("arm7.bin", StringComparison.OrdinalIgnoreCase)) return "arm7";
        if (path.EndsWith("y9.bin", StringComparison.OrdinalIgnoreCase)) return "arm9-overlay-table";
        if (path.EndsWith("y7.bin", StringComparison.OrdinalIgnoreCase)) return "arm7-overlay-table";
        return path.StartsWith("overlay7/", StringComparison.OrdinalIgnoreCase) ? "arm7-overlay" : "arm9-overlay";
    }

    static Agg Group(Dictionary<string, Agg> groups, string key)
    {
        Agg value;
        if (!groups.TryGetValue(key, out value)) { value = new Agg(); groups[key] = value; }
        return value;
    }

    static List<Dictionary<string, object>> GroupRows(Dictionary<string, Agg> groups)
    {
        List<string> keys = new List<string>(groups.Keys);
        keys.Sort(delegate (string a, string b) { return groups[b].Occ.CompareTo(groups[a].Occ); });
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (string key in keys)
        {
            Agg a = groups[key];
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Key"] = key; row["Occurrences"] = a.Occ; row["UniqueContents"] = a.Unique.Count;
            row["Bytes"] = a.Bytes; row["Empty"] = a.Empty; row["Detail"] = Sorted(a.Structure);
            row["Examples"] = new List<string>(a.Examples);
            rows.Add(row);
        }
        return rows;
    }

    static Dictionary<string, object> Sorted(Dictionary<string, int> input)
    {
        List<string> keys = new List<string>(input.Keys);
        keys.Sort(StringComparer.Ordinal);
        Dictionary<string, object> output = new Dictionary<string, object>();
        foreach (string key in keys) output[key] = input[key];
        return output;
    }

    static long SumUnique(Dictionary<string, long> map, HashSet<string> keys)
    {
        long total = 0;
        foreach (string key in keys)
        {
            long size;
            if (map.TryGetValue(key, out size)) total += size;
        }
        return total;
    }

    static string StructureKey(string check)
    {
        if (String.IsNullOrEmpty(check)) return "(none)";
        int colon = check.IndexOf(':');
        return colon > 0 ? check.Substring(0, colon) : check;
    }

    static void WriteRow(StreamWriter writer, DqixCensusEntry e)
    {
        writer.WriteLine(String.Join(",", new string[] {
            Csv(e.Layer), Csv(e.OccurrenceId), Csv(e.Path), Csv(e.Container), Csv(e.MemberName),
            e.MemberIndex.ToString(Inv), e.Depth.ToString(Inv), e.Offset.ToString(Inv), e.Size.ToString(Inv),
            Csv(e.SHA256), Csv(e.Signature), Csv(e.Family), Csv(StructureKey(e.Structure)), Csv(e.Structure), Csv(e.Note) }));
    }

    static string Csv(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\n', '\r' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static byte[] Head(byte[] bytes, int offset, long length)
    {
        int take = (int)Math.Min(HeadBytes, length);
        byte[] head = new byte[take];
        if (take > 0) Buffer.BlockCopy(bytes, offset, head, 0, take);
        return head;
    }

    static byte[] Slice(byte[] bytes, int offset, int length)
    {
        byte[] slice = new byte[length];
        Buffer.BlockCopy(bytes, offset, slice, 0, length);
        return slice;
    }

    static byte[] Unpack(byte[] data, out string note)
    {
        note = "";
        if (data.Length > 4 && data[0] == 0x10)
        {
            try { note = "LZ10 wrapper"; return Lz10Decode(data); }
            catch (Exception) { note = "LZ10 wrapper refused"; return null; }
        }
        return data;
    }

    // Copy of DqixLzDecompressor.DecompressLz10 (same commit).
    public static byte[] Lz10Decode(byte[] input)
    {
        if (input == null || input.Length < 4 || input[0] != 0x10) throw new InvalidDataException("Expected LZ10.");
        int size = input[1] | (input[2] << 8) | (input[3] << 16);
        if (size <= 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ10 size.");
        byte[] output = new byte[size];
        int ip = 4, op = 0;
        while (op < size)
        {
            if (ip >= input.Length) throw new InvalidDataException("LZ10 flags truncated.");
            int flags = input[ip++];
            for (int bit = 7; bit >= 0 && op < size; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                {
                    if (ip >= input.Length) throw new InvalidDataException("LZ10 literal truncated.");
                    output[op++] = input[ip++];
                }
                else
                {
                    if (ip + 1 >= input.Length) throw new InvalidDataException("LZ10 backref truncated.");
                    int a = input[ip++], b = input[ip++];
                    int run = (a >> 4) + 3;
                    int distance = ((a & 0x0F) << 8 | b) + 1;
                    if (distance > op || run > size - op) throw new InvalidDataException("LZ10 backref bounds.");
                    for (int j = 0; j < run; j++) { output[op] = output[op - distance]; op++; }
                }
            }
        }
        return output;
    }

    static bool IsNarc(byte[] b)
    {
        return b.Length >= 16 && b[0] == 'N' && b[1] == 'A' && b[2] == 'R' && b[3] == 'C';
    }

    static bool IsPackage(byte[] b) { return IsNarc(b) || IsGpc(b) || IsPac(b); }

    // The PAC named-entry chain, read with the same header rule as DqixGraphics.ReadPac: a 64-byte
    // name field, header size 80 at +64, data size at +68, next-entry distance at +72, data at +80.
    // The chain ends with an 80-byte zero record or size=step=0xFFFFFFFF.
    static bool IsPac(byte[] b)
    {
        if (b.Length < 160) return false;
        int nul = -1;
        for (int i = 0; i < 64; i++) if (b[i] == 0) { nul = i; break; }
        if (nul < 1) return false;
        for (int i = 0; i < nul; i++) { byte c = b[i]; if (c < 0x20 || c > 0x7E) return false; }
        if (G32(b, 64) != 80) return false;
        long size = G32(b, 68), step = G32(b, 72);
        return step == ((80 + size + 15) & ~15L) && size < Int32.MaxValue;
    }

    static List<Member> PacRead(byte[] b)
    {
        List<Member> result = new List<Member>();
        int offset = 0;
        while (true)
        {
            Require(offset + 80 <= b.Length, "PAC record is truncated.");
            bool zero = true;
            for (int i = 0; i < 80; i++) if (b[offset + i] != 0) { zero = false; break; }
            if (zero)
            {
                // The terminator is an 80-byte zero record. Real PACs pad the file with zeros after it;
                // bg_btl3.pac ends with 1,392 zero bytes after its terminator.
                for (int p = offset + 80; p < b.Length; p++) Require(b[p] == 0, "PAC data follows the end marker.");
                return result;
            }
            int nul = -1;
            for (int i = 0; i < 64; i++) if (b[offset + i] == 0) { nul = i; break; }
            Require(nul >= 1, "PAC filename lacks a NUL terminator.");
            Require(G32(b, offset + 64) == 80, "Unsupported PAC header.");
            long size = G32(b, offset + 68), step = G32(b, offset + 72);
            Require(step == ((80 + size + 15) & ~15L) && size <= Int32.MaxValue, "PAC next-entry distance mismatch.");
            Member member = new Member();
            member.Index = result.Count; member.Offset = offset + 80; member.Length = (int)size;
            member.Data = Slice(b, member.Offset, member.Length);
            member.Name = Encoding.ASCII.GetString(b, offset, nul);
            result.Add(member);
            Require(result.Count <= 100000, "PAC entry limit exceeded.");
            offset += (int)step;
        }
    }

    // NARC filename table (BTNF), walked the same way DqixArchiveExtraction walks it. A failed walk
    // returns no names, and the members keep their numeric identities.
    static Dictionary<int, string> NarcNames(byte[] b)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        try
        {
            int cursor = N16(b, 12);
            int blocks = N16(b, 14);
            for (int i = 0; i < blocks; i++)
            {
                int length = N32(b, cursor + 4);
                if (b[cursor] == 'B' && b[cursor + 1] == 'T' && b[cursor + 2] == 'N' && b[cursor + 3] == 'F')
                {
                    int start = cursor + 8;
                    int dirs = N16(b, start + 6);
                    if (N32(b, start) == 4) break;
                    NarcDir(b, start, cursor + length, 0, dirs, "", names, new HashSet<int>(), 0);
                }
                cursor += length;
            }
        }
        catch (Exception) { names.Clear(); }
        return names;
    }

    static void NarcDir(byte[] b, int start, int end, int id, int dirs, string prefix, Dictionary<int, string> names,
        HashSet<int> seen, int depth)
    {
        if (depth > 64 || id < 0 || id >= dirs || !seen.Add(id)) return;
        int entry = start + id * 8;
        if (entry > end - 8) return;
        int pos = start + N32(b, entry);
        int file = N16(b, entry + 4);
        while (pos < end)
        {
            int tag = b[pos++];
            if (tag == 0) return;
            int length = tag & 127;
            if (length <= 0 || pos > end - length) return;
            string name = Encoding.ASCII.GetString(b, pos, length);
            pos += length;
            string relative = prefix + name;
            if ((tag & 128) != 0)
            {
                if (pos > end - 2) return;
                int child = N16(b, pos) - 0xF000;
                pos += 2;
                NarcDir(b, start, end, child, dirs, relative + "/", names, seen, depth + 1);
            }
            else
            {
                if (!names.ContainsKey(file)) names.Add(file, relative);
                file++;
            }
        }
    }

    static Dictionary<int, string> OverlayNames(byte[] rom, int fileCount)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        for (int cpu = 0; cpu < 2; cpu++)
        {
            int off = checked((int)U32(rom, cpu == 0 ? 0x50 : 0x58));
            int size = checked((int)U32(rom, cpu == 0 ? 0x54 : 0x5C));
            if (size % 32 != 0 || (long)off + size > rom.Length) throw new InvalidDataException("Overlay table bounds.");
            for (int p = off; p < off + size; p += 32)
            {
                int file = checked((int)U32(rom, p + 24));
                if (file < 0 || file >= fileCount || names.ContainsKey(file)) continue;
                names.Add(file, (cpu == 0 ? "overlay/overlay_" : "overlay7/overlay_")
                    + U32(rom, p).ToString("D4", Inv) + ".bin");
            }
        }
        return names;
    }

    static void WalkFnt(byte[] rom, uint fntBase, uint dirOffset, string prefix, Dictionary<int, string> paths,
        HashSet<uint> visited, uint fntSize, int directories, int depth)
    {
        if (depth > 64) throw new InvalidDataException("ROM directory depth limit.");
        if (!visited.Add(dirOffset) || dirOffset < fntBase || (long)dirOffset + 8 > (long)fntBase + directories * 8)
            throw new InvalidDataException("Invalid/cyclic ROM directory.");
        uint sub = U32(rom, (int)dirOffset);
        if (sub < directories * 8 || sub >= fntSize) throw new InvalidDataException("ROM filename subtable bounds.");
        int pos = (int)(fntBase + sub);
        uint firstFileId = U32(rom, (int)dirOffset + 4) & 0xFFFF;
        int fileIndex = 0;
        int limit = checked((int)(fntBase + fntSize));
        while (pos < limit)
        {
            byte nameLen = rom[pos];
            if (nameLen == 0) return;
            bool isDir = (nameLen & 0x80) != 0;
            int len = nameLen & 0x7F;
            if (len == 0 || pos + 1 + len > limit) throw new InvalidDataException("ROM filename bounds.");
            for (int ni = 0; ni < len; ni++)
            {
                byte c = rom[pos + 1 + ni];
                if (c < 0x20 || c > 0x7E) throw new InvalidDataException("Non-ASCII ROM filename is unsupported.");
            }
            string name = Encoding.ASCII.GetString(rom, pos + 1, len);
            pos = pos + 1 + len;
            if (isDir)
            {
                if (pos + 2 > limit) throw new InvalidDataException("ROM directory ID truncated.");
                int childDirId = rom[pos] | (rom[pos + 1] << 8);
                pos += 2;
                if (childDirId < 0xF000 || childDirId - 0xF000 >= directories) throw new InvalidDataException("ROM directory ID out of range.");
                string childPrefix = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                uint childDirOffset = fntBase + (uint)((childDirId - 0xF000) * 8);
                WalkFnt(rom, fntBase, childDirOffset, childPrefix, paths, visited, fntSize, directories, depth + 1);
            }
            else
            {
                int fileId = (int)firstFileId + fileIndex;
                fileIndex++;
                string rel = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                if (!paths.ContainsKey(fileId)) paths.Add(fileId, rel);
            }
        }
        throw new InvalidDataException("Unterminated ROM filename table.");
    }

    static string Ascii(byte[] bytes, int offset, int length)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < length; i++)
        {
            byte b = bytes[offset + i];
            if (b >= 0x20 && b < 0x7F) text.Append((char)b);
        }
        return text.ToString();
    }

    static string Hash(byte[] bytes, int offset, int length)
    {
        using (SHA256 sha = SHA256.Create())
        {
            if (length > 0) sha.TransformBlock(bytes, offset, length, null, 0);
            sha.TransformFinalBlock(new byte[0], 0, 0);
            byte[] digest = sha.Hash;
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte b in digest) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static uint U32(byte[] b, int p)
    {
        if (p < 0 || p + 4 > b.Length) throw new InvalidDataException("NDS read out of range.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
}
