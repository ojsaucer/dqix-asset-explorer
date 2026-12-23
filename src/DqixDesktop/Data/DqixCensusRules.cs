// Shared family, structure and signature rules used by the census and the universal inventory.
// Moved from tests/census/DqixRomCensus.cs; frozen copies of the application rules.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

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
                try { unpacked = DqixLzDecompressor.DecompressLz10(whole); }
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

    // Script DAT layout (data/data/tmap/param.pac!p_50x.dat): raw 2,417-byte tables of 99 x 24-byte
    // level rows, a 1-byte level-up move count and 10 x 4-byte move slots. This is the framing check
    // of DqixScriptDatPreview.Read; no row parsing is repeated here.
    public static string ScriptDat(byte[] storedBytes)
    {
        if (storedBytes == null) return "refused: no bytes.";
        if (storedBytes.Length != 2417)
            return "refused: param DAT length " + storedBytes.Length.ToString(CultureInfo.InvariantCulture) + " is not 2417.";
        int moveCount = storedBytes[2376];
        if (moveCount > 10)
            return "refused: level-up move count " + moveCount.ToString(CultureInfo.InvariantCulture) + " is above 10.";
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
        return Check(family, head, length, null, null);
    }

    public static string Check(string family, byte[] head, long length, byte[] whole)
    {
        return Check(family, head, length, whole, null);
    }

    public static string Check(string family, byte[] head, long length, byte[] whole, string format)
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
                if (Magic(head, "NARC")) return Package(head, length);
                if (String.Equals(format, "DAT", StringComparison.OrdinalIgnoreCase))
                {
                    if (whole == null)
                        return length == 2417 ? "refused: no bytes."
                            : "refused: param DAT length " + length.ToString(CultureInfo.InvariantCulture) + " is not 2417.";
                    return ScriptDat(whole);
                }
                return Lz10(head, length, 16);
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
        list.Add(new DqixCensusProof("texture", 2226, 2226, 2226, ""));
        list.Add(new DqixCensusProof("texture-member", -1, -1, -1, "cell composition (NCER/NANR) is not applied, so a member is shown alone."));
        list.Add(new DqixCensusProof("sprite", 1526, 1441, 1441, "1,526 of 1,526 .spr files read on 2026-12-11; 1,441 previewed on 2026-12-14; 37 wide version-4 sprites refused; no preview claim on the other 48 in that run."));
        list.Add(new DqixCensusProof("model", 13108, 13108, 13108, "6 named models are refused (empty pairing dictionary); 4,510 models name a texture no bank serves; 2,666 of them stay unbound."));
        list.Add(new DqixCensusProof("animation", 5148, 4822, 3, "frames between samples hold the previous sample; shape vertices follow SBC skinning."));
        list.Add(new DqixCensusProof("text", 23214, 0, 0, "795 of 24,009 text files refused; no family-wide preview run; package text members are absent from the Gameplay grid."));
        list.Add(new DqixCensusProof("package", 4480, 4480, 27, "a package that fails to open is reported as refused and its members stay absent."));
        list.Add(new DqixCensusProof("map", 3, 3, 3, "the BMBL block is an area script, not geometry; the collision surface is the area .col2, which is not exported."));
        list.Add(new DqixCensusProof("font", 3, 3, 3, "3 of 25 font rows have recorded previews; the MES reader and Fonts panel overlay are proved headlessly on real .mes files, but real window display is unverified; prepared font pin drift refuses the sealed font export until the stage re-runs."));
        list.Add(new DqixCensusProof("movie", 6, 6, 3, "the Mobiclip bitstream is decoded by the bundled converter, not by this code."));
        list.Add(new DqixCensusProof("audio", 3, 3, 1, "SSAR sequence archives are not decoded; 17 of 8,809 notes name no resolvable instrument."));
        list.Add(new DqixCensusProof("cell", 138, 3, 3, "Only 3 of 138 banks are frame-proven; multi-cell sequences are named and not drawn; a package with one NCER, one NCGR, one NCLR and 0 NANR draws a static cell 0 without timing (29 such packages attempted headlessly: 19 draw a cell 0 picture, 5 report an empty cell 0, 5 refuse because cell 0 holds affine objects the raster does not draw); 5 packages with two complete sets remain a named single-pairing refusal."));
        list.Add(new DqixCensusProof("cell-animation", 108, 3, 3, "Only 3 banks are frame-proven; frame durations are the file's own 60 Hz ticks, not a measured rate."));
        list.Add(new DqixCensusProof("minimap", 268, 268, 0, "The .MBK/.MAP coding is not found, so those three files stay raw-only; preview is derived, not a native export target."));
        list.Add(new DqixCensusProof("minimap-manifest", 0, 0, 0, "refuted as a raster; the coded manifest's names are split by control bytes."));
        list.Add(new DqixCensusProof("collision", 1178, 1, 0, "Only C01A0000 has a rendered view PNG; the exact .col2 row now opens in the Maps 3D collision layer; sections 2-4 and the 4-byte tail of each record are not decoded; 651 degenerate triangles carry a zero normal."));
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
