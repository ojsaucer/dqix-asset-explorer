using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

// USA font formats: fi 1.1 indexes a shared fd 1.0 MSB-first bit sheet.
// f8.mes is a rebased-offset key-pair table, not eight guessed glyphs.
// Output is occupancy only; neither Unicode semantics nor game colours are inferred.
public static class DqixFontMaskExtractor
{
    public const string Kind = "white-transparent-occupancy-inspection-masks-not-game-colors";
    public static readonly string[] FontBankFiles = { "fi_s7.bin", "fi_me.bin", "fd_s7.bin", "fd_me.bin", "font_lv5.gp2" };
    public sealed class Glyph
    {
        public DqixFontEntry Entry;
        public byte[] Occupancy;
    }
    public sealed class FontMaskLibrary
    {
        public readonly List<Glyph> Glyphs = new List<Glyph>();
        public readonly List<Dictionary<string, string>> Spacing = new List<Dictionary<string, string>>();
        public readonly List<DqixFontFile> Sources = new List<DqixFontFile>();
    }
    static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
    static void Range(byte[] b, int p, int n) { Require(b != null && p >= 0 && n >= 0 && p <= b.Length - n, "Font range exceeds input."); }
    static int U16(byte[] b, int p) { Range(b, p, 2); return b[p] | b[p + 1] << 8; }
    static int I16(byte[] b, int p) { return (short)U16(b, p); }
    static int U32(byte[] b, int p) { Range(b, p, 4); uint v = BitConverter.ToUInt32(b, p); Require(v <= Int32.MaxValue, "Font offset/count overflow."); return (int)v; }
    public static string Hash(byte[] b) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", ""); }
    static string Hex(byte[] b, int p, int n) { Range(b, p, n); return BitConverter.ToString(b, p, n); }
    static Dictionary<string, string> Fields(params object[] pairs)
    {
        var result = new Dictionary<string, string>();
        for (int i = 0; i < pairs.Length; i += 2) result.Add((string)pairs[i], Convert.ToString(pairs[i + 1], System.Globalization.CultureInfo.InvariantCulture));
        return result;
    }
    static DqixFontEntry Entry(string bank, int index, string key, int width, int height)
    {
        return new DqixFontEntry { Id = bank + ":" + index + ":" + key, Bank = bank, Index = index, RawKeyHex = key,
            Width = width, Height = height, MetadataOnly = width == 0, Png = "", SHA256 = "", Label = "Raw key; meaning unresolved",
            Meaning = Fields("Status", "unresolved", "Description", "Raw source key only; no Unicode or runtime role assigned", "InputUnicode", "", "InputKey", "", "Role", "", "Confidence", "", "Lookup", "source table order", "DuplicateIndices", ""), Metrics = Fields() };
    }
    public static void ParseProportional(FontMaskLibrary output, string bank, byte[] fi, byte[] fd)
    {
        Require(bank == "s7" || bank == "me", "Unsupported proportional font bank.");
        Range(fi, 0, 24); Range(fd, 0, 16);
        Require(Encoding.ASCII.GetString(fi, 0, 4) == "1.1\0" && Encoding.ASCII.GetString(fd, 0, 4) == "1.0\0", "Unsupported fi/fd version.");
        int count = U32(fi, 4), pairs = U32(fi, 8), pairOffset = U32(fi, 12), entries = U32(fi, 16), keys = U32(fi, 20);
        Require(count > 0 && count <= 4096 && pairs <= 65536, "Invalid font counts.");
        Range(fi, pairOffset, checked(pairs * 4)); Range(fi, entries, checked(count * 8));
        Require(pairOffset >= 24 && entries >= pairOffset + pairs * 4 && keys >= entries + count * 8 && keys <= fi.Length, "Overlapping font tables.");
        int widthBits = U16(fd, 4), height = U16(fd, 6), size = U32(fd, 8), pixels = U32(fd, 12);
        Require(widthBits > 0 && widthBits % 8 == 0 && height == 12 && size == widthBits / 8 * height && pixels >= 16, "Invalid fd sheet geometry.");
        Range(fd, pixels, size); Require(pixels + size == fd.Length, "Unexpected fd trailing data.");
        int pitch = widthBits / 8, slot = bank == "s7" ? 0 : 1;
        for (int i = 0; i < pairs; i++)
        {
            int p = pairOffset + i * 4;
            Require(fi[p] < count && fi[p + 1] < count, "Spacing references an absent glyph.");
            output.Spacing.Add(Fields("Bank", bank, "FontSlot", slot, "Index", i, "RecordOffset", p, "RawRecordHex", Hex(fi, p, 4),
                "Key", U16(fi, p), "LeftIndex", fi[p], "RightIndex", fi[p + 1], "Delta", (sbyte)fi[p + 2], "UninterpretedByte", fi[p + 3]));
        }
        for (int i = 0; i < count; i++)
        {
            int p = entries + i * 8, key = U32(fi, p), width = (sbyte)fi[p + 4], flags = fi[p + 5], length = flags & 63, start = I16(fi, p + 6);
            Require(width >= 0 && start >= 0 && start <= widthBits - width && length > 0 && key >= keys, "Invalid glyph metrics/key.");
            Range(fi, key, length + 1); Require(fi[key + length] == 0, "Font key is not terminated.");
            for (int k = 0; k < length; k++) Require(fi[key + k] != 0, "Embedded NUL in font key.");
            var entry = Entry(bank, i, Hex(fi, key, length), width, height);
            entry.Metrics = Fields("Bank", bank, "FontSlot", slot, "Index", i, "EntryOffset", p, "KeyPointer", key, "KeyLength", length,
                "Width", width, "Flags", flags, "BitOffset", start, "LowSixBitLength", length, "HighFlagBits", flags & 192,
                "Height", height, "RowPitchBytes", pitch, "RawEntryHex", Hex(fi, p, 8), "RawKeyHex", entry.RawKeyHex);
            byte[] occupancy = new byte[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                occupancy[y * width + x] = (byte)((fd[pixels + y * pitch + (start + x) / 8] >> (7 - (start + x) % 8)) & 1);
            output.Glyphs.Add(new Glyph { Entry = entry, Occupancy = occupancy });
        }
    }
    public static void ParseEight(FontMaskLibrary output, byte[] data)
    {
        Range(data, 0, 16);
        int width = U16(data, 0), count = U16(data, 6), keys = U32(data, 8), glyphs = U32(data, 12);
        Require(width == 8 && data[2] == 8 && data[3] == 8 && count > 0 && count <= 4096 && keys >= 16, "Unsupported f8 header.");
        Range(data, keys, count * 2); Range(data, glyphs, count * 8);
        Require(glyphs >= keys + count * 2 && glyphs + count * 8 == data.Length, "Overlapping/trailing f8 table.");
        for (int i = 0; i < count; i++)
        {
            string key = Hex(data, keys + i * 2, 2).Replace("-", "");
            var entry = Entry("f8", i, key, 8, 8);
            entry.Metrics = Fields("KeyOffset", keys + i * 2, "GlyphOffset", glyphs + i * 8, "RawGlyphHex", Hex(data, glyphs + i * 8, 8), "RowPitchBytes", 1);
            byte[] occupancy = new byte[64];
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) occupancy[y * 8 + x] = (byte)((data[glyphs + i * 8 + y] >> x) & 1);
            output.Glyphs.Add(new Glyph { Entry = entry, Occupancy = occupancy });
        }
    }
    public static FontMaskLibrary Extract(string romRoot, string outputPath)
    {
        string root = Path.GetFullPath(romRoot), pack = Path.Combine(root, "data", "data", "pack_lv5");
        var result = new FontMaskLibrary(); var bytes = new Dictionary<string, byte[]>();
        foreach (string name in FontBankFiles)
        {
            string path = Path.Combine(pack, name); DqixViewerStartup.NoLinks(path);
            bytes.Add(name, File.ReadAllBytes(path));
            result.Sources.Add(new DqixFontFile { Path = "UNPACKED\\data\\data\\pack_lv5\\" + name, SHA256 = Hash(bytes[name]) });
        }
        ParseProportional(result, "s7", bytes["fi_s7.bin"], bytes["fd_s7.bin"]);
        ParseProportional(result, "me", bytes["fi_me.bin"], bytes["fd_me.bin"]);
        int decoded; ParseEight(result, DqixGp2Extractor.ExtractFileFromGp2(bytes["font_lv5.gp2"], "f8.mes", out decoded));
        return result;
    }
    static void Json(string path, object value) { File.WriteAllText(path, new JavaScriptSerializer().Serialize(value), new UTF8Encoding(false)); }
    public static void WritePackage(FontMaskLibrary library, string outputPath)
    {
        WritePackage(library, outputPath, CancellationToken.None);
    }

    // A stopped write deletes the folder it made. The folder is fresh, so nothing else is inside it.
    public static void WritePackage(FontMaskLibrary library, string outputPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string root = Path.GetFullPath(outputPath); DqixViewerStartup.NoLinks(root);
        Require(!Directory.Exists(root) && !File.Exists(root), "Font output must be fresh.");
        var ids = new HashSet<string>(); var slots = new HashSet<string>();
        foreach (var glyph in library.Glyphs)
        {
            var e = glyph.Entry;
            Require(e != null && (e.Bank == "s7" || e.Bank == "me" || e.Bank == "f8") && e.Index >= 0 && ids.Add(e.Id) && slots.Add(e.Bank + ":" + e.Index) &&
                e.Id == e.Bank + ":" + e.Index + ":" + e.RawKeyHex && e.MetadataOnly == (e.Width == 0) &&
                e.Width >= 0 && e.Width <= 4096 && e.Height == (e.Bank == "f8" ? 8 : 12) && glyph.Occupancy != null && glyph.Occupancy.Length == e.Width * e.Height, "Invalid font output glyph.");
            foreach (byte value in glyph.Occupancy) Require(value <= 1, "Font occupancy must be a bit.");
        }
        Require(library.Glyphs.Count > 0 && library.Sources.Count == 5, "Incomplete font extraction.");
        try
        {
        Directory.CreateDirectory(root); string marker = Path.Combine(root, "INCOMPLETE.txt"); File.WriteAllText(marker, "Font package not validated.");
        Directory.CreateDirectory(Path.Combine(root, "masks")); Directory.CreateDirectory(Path.Combine(root, "evidence"));
        var entries = new List<DqixFontEntry>(); int pngs = 0;
        foreach (var glyph in library.Glyphs)
        {
            token.ThrowIfCancellationRequested();
            var e = glyph.Entry; entries.Add(e);
            if (e.MetadataOnly) continue;
            e.Png = "masks\\" + e.Bank + "-" + e.Index.ToString("D3") + ".png";
            string path = Path.Combine(root, e.Png);
            using (var image = new Bitmap(e.Width, e.Height, PixelFormat.Format32bppArgb))
            {
                for (int y = 0; y < e.Height; y++) for (int x = 0; x < e.Width; x++)
                    image.SetPixel(x, y, glyph.Occupancy[y * e.Width + x] == 0 ? Color.FromArgb(0, 0, 0, 0) : Color.White);
                image.Save(path, ImageFormat.Png);
            }
            e.SHA256 = Hash(File.ReadAllBytes(path)); pngs++;
        }
        string report = Path.Combine(root, "evidence", "extraction.json");
        Json(report, new { SchemaVersion = 1, Producer = "dqix-rom-font-mask-v2", Entries = entries.Count, Pngs = pngs,
            Spacing = library.Spacing.Count, Meaning = "Unresolved; raw keys only", PixelContract = "s7/me MSB-first sheet; f8 LSB-first rows; opaque white / transparent black; no game colors", Sources = library.Sources });
        var manifest = new DqixFontManifest { SchemaVersion = 2, Kind = Kind, Region = "USA/YDQE", PublicPin = "",
            PaletteStatus = "Occupancy masks only; game palette and display transparency unresolved", Coverage = "s7, me and f8 source tables only; not all game fonts or observed usage",
            EntryCount = entries.Count, PngCount = pngs, SpacingCount = library.Spacing.Count, Entries = entries.ToArray(), Spacing = library.Spacing.ToArray(),
            Sources = library.Sources.ToArray(), Evidence = new[] { new DqixFontFile { Path = "evidence\\extraction.json", SHA256 = Hash(File.ReadAllBytes(report)) } } };
        Json(Path.Combine(root, "manifest.json"), manifest);
        Json(Path.Combine(root, "seal.json"), new { SchemaVersion = 2, ManifestSHA256 = Hash(File.ReadAllBytes(Path.Combine(root, "manifest.json"))), Entries = entries.Count, PNGs = pngs, Spacing = library.Spacing.Count });
        File.Delete(marker);
        }
        catch (Exception)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
