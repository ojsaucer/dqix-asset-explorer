using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

// Standalone decoders and converted exporters for the 2026-12-25 common-format coverage gaps.
// This file does not change the existing texture viewer, all-files page or gameplay page. It
// reuses the product readers already in the repository and adds only the narrow pieces the
// gap proof needs: LZ10-aware text/BCFG/animation wrappers, the documented NAT string-table
// layout, structured exports, and the tile-index-fit pairing rule for sibling BNCG/BNCL/BNSC
// members. Every refusal keeps the exact measured reason; no grid, palette or binding is guessed.
public static class DqixCovGapExports
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static uint U32(byte[] b, int at)
    {
        Need(b != null && at >= 0 && at <= b.Length - 4, "u32 field is outside the member at " + at + ".");
        return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }

    static bool LooksLz10(byte[] b)
    {
        if (b == null || b.Length < 4 || b[0] != 0x10) return false;
        int size = b[1] | (b[2] << 8) | (b[3] << 16);
        return size > 0 && size <= 16 * 1024 * 1024;
    }

    static byte[] DecodeIfLz10(byte[] stored, out bool decoded)
    {
        Need(stored != null && stored.Length > 0, "Member holds no bytes.");
        if (!LooksLz10(stored)) { decoded = false; return stored; }
        decoded = true;
        return DqixLzDecompressor.DecompressLz10(stored);
    }

    static void EnsureDirectory(string path)
    {
        if (!String.IsNullOrEmpty(path) && !Directory.Exists(path)) Directory.CreateDirectory(path);
    }

    static string JsonText(string value)
    {
        if (value == null) return "null";
        StringBuilder text = new StringBuilder();
        text.Append('"');
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c == '\n') text.Append("\\n");
            else if (c == '\r') text.Append("\\r");
            else if (c == '\t') text.Append("\\t");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", Inv));
            else text.Append(c);
        }
        text.Append('"');
        return text.ToString();
    }

    static string CsvCell(string value)
    {
        if (value == null) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string Leaf(string name)
    {
        string path = (name ?? "").Replace('\\', '/').Replace('!', '/');
        int slash = path.LastIndexOf('/');
        return slash < 0 ? path : path.Substring(slash + 1);
    }

    static string ExtensionOf(string name)
    {
        string leaf = Leaf(name);
        int dot = leaf.LastIndexOf('.');
        return dot < 0 ? "" : leaf.Substring(dot).ToLowerInvariant();
    }

    static string StemOf(string name)
    {
        string leaf = Leaf(name);
        int dot = leaf.LastIndexOf('.');
        return dot < 0 ? leaf : leaf.Substring(0, dot);
    }

    public sealed class TextResult
    {
        public string Format = "";
        public string Decoded = "no";
        public int Rows;
        public int Records;
        public int Instructions;
        public int DeclaredStrings;
        public string Note = "";
    }

    // 657 .dat members are LZ10-compressed text tables. Decode first, then use the existing
    // DqixTextTable / DqixTextActions readers and CSV/JSON/TXT exporter without changing them.
    public static TextResult ExportText(byte[] stored, string source, string outDir, string stem)
    {
        Need(!String.IsNullOrEmpty(outDir), "A text export folder is required.");
        Need(!String.IsNullOrEmpty(stem), "A text export stem is required.");
        bool decoded;
        byte[] bytes = DecodeIfLz10(stored, out decoded);
        DqixTextTable table = DqixTextTable.Read(bytes, source);
        DqixTextActions.ExportTable(table, stem, outDir);
        TextResult result = new TextResult();
        result.Format = "DQIX-text-table";
        result.Decoded = decoded ? "yes" : "no";
        result.Records = table.RecordCount;
        result.Instructions = table.InstructionCount;
        result.DeclaredStrings = table.DeclaredStrings;
        result.Rows = table.MenuOrder.Count > 0 ? table.MenuOrder.Count : table.Strings.Count;
        result.Note = result.Rows.ToString(Inv) + " string(s) in " + result.Records.ToString(Inv) + " record(s)"
            + (decoded ? "; LZ10 decoded " + bytes.Length.ToString(Inv) + " byte(s)" : "");
        return result;
    }

    // Nuanced string bank documented for DQIX scenario .nat members (NATData):
    //   0x00 u32 head: bits 0-11 entry count; bits 12-30 string pool byte size; bit 31 initialized
    //   0x04 count * 8-byte entries: u32 id, u32 offset relative to the string base
    //   base = 4 + count * 8; strings are NUL-terminated at base + offset.
    // Proved against str_in11_de.nat (13 entries, 1559-byte pool, file 1667 bytes = 108 + 1559).
    public sealed class NatResult
    {
        public int Count;
        public int PoolSize;
        public int FileLength;
        public int MaxId;
    }

    static string DecodeNulText(byte[] bytes, int at, int end, out string encoding)
    {
        encoding = "utf-8";
        byte[] slice = new byte[end - at];
        Array.Copy(bytes, at, slice, 0, slice.Length);
        try { return new UTF8Encoding(false, true).GetString(slice); }
        catch (DecoderFallbackException)
        {
            encoding = "shift-jis";
            return Encoding.GetEncoding(932).GetString(slice);
        }
    }

    public static NatResult ExportNatString(byte[] raw, string source, string outDir, string stem)
    {
        Need(raw != null && raw.Length >= 12, "NAT string table is shorter than its 4-byte header and one 8-byte entry.");
        uint head = U32(raw, 0);
        int count = (int)(head & 0xFFF);
        int poolSize = (int)((head >> 12) & 0x7FFFF);
        Need(count > 0, "NAT string table declares zero entries.");
        int baseOffset = 4 + count * 8;
        Need(baseOffset <= raw.Length, "NAT string base " + baseOffset + " is outside the " + raw.Length + "-byte file.");
        Need(baseOffset + poolSize == raw.Length, "NAT string pool size " + poolSize + " at base " + baseOffset + " does not close the " + raw.Length + "-byte file.");
        EnsureDirectory(outDir);
        StringBuilder csv = new StringBuilder();
        StringBuilder txt = new StringBuilder();
        StringBuilder json = new StringBuilder();
        csv.Append("id,offset,encoding,text\r\n");
        json.Append("{\"Kind\":\"dqix-nat-string-table\",\"Source\":").Append(JsonText(source))
            .Append(",\"Header\":").Append(head.ToString(Inv)).Append(",\"Count\":").Append(count.ToString(Inv))
            .Append(",\"PoolSize\":").Append(poolSize.ToString(Inv)).Append(",\"FileLength\":").Append(raw.Length.ToString(Inv))
            .Append(",\"Strings\":[");
        int maxId = 0;
        for (int i = 0; i < count; i++)
        {
            int at = 4 + i * 8;
            int id = (int)U32(raw, at);
            int offset = (int)U32(raw, at + 4);
            Need(offset >= 0 && offset < poolSize, "NAT entry " + i + " offset " + offset + " is outside the pool of " + poolSize + " byte(s).");
            int start = baseOffset + offset;
            int end = start;
            while (end < raw.Length && raw[end] != 0) end++;
            Need(end < raw.Length, "NAT entry " + i + " string is not NUL-terminated.");
            string encoding;
            string value = DecodeNulText(raw, start, end, out encoding);
            if (id > maxId) maxId = id;
            csv.Append(id.ToString(Inv)).Append(',').Append(offset.ToString(Inv)).Append(',')
                .Append(CsvCell(encoding)).Append(',').Append(CsvCell(value)).Append("\r\n");
            txt.Append(id.ToString(Inv)).Append('\t').Append(offset.ToString(Inv)).Append('\t').Append(encoding).Append('\t').Append(value).Append("\r\n");
            if (i > 0) json.Append(',');
            json.Append("{\"id\":").Append(id.ToString(Inv)).Append(",\"offset\":").Append(offset.ToString(Inv))
                .Append(",\"encoding\":").Append(JsonText(encoding)).Append(",\"text\":").Append(JsonText(value)).Append('}');
        }
        json.Append("]}");
        File.WriteAllText(Path.Combine(outDir, stem + ".csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, stem + ".txt"), txt.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, stem + ".json"), json.ToString(), new UTF8Encoding(false));
        NatResult result = new NatResult();
        result.Count = count;
        result.PoolSize = poolSize;
        result.FileLength = raw.Length;
        result.MaxId = maxId;
        return result;
    }

    // 503 of the 504 .mes gap rows are MES glyph files already parsed by DqixMesFont. The existing
    // exporter writes the occupancy-mask PNG; the zero-glyph file keeps its named refusal.
    public sealed class MesResult
    {
        public int Width, Height, GlyphCount, UniqueKeyCount, UndecodableKeyCount;
    }

    public static MesResult ExportMes(byte[] raw, string source, string outDir, string stem)
    {
        DqixMesFont font = DqixMesFont.Parse(raw, source);
        Need(font.GlyphCount > 0, "refused: MES declares 0 glyphs; no glyph mask sheet can be exported.");
        EnsureDirectory(outDir);
        string png = Path.Combine(outDir, stem + ".png");
        font.ExportPngTo(png);
        StringBuilder json = new StringBuilder();
        json.Append("{\"Kind\":\"dqix-mes-occupancy-sheet\",\"Source\":").Append(JsonText(source))
            .Append(",\"Width\":").Append(font.Width.ToString(Inv)).Append(",\"Height\":").Append(font.Height.ToString(Inv))
            .Append(",\"GlyphCount\":").Append(font.GlyphCount.ToString(Inv))
            .Append(",\"UniqueKeyCount\":").Append(font.UniqueKeyCount.ToString(Inv))
            .Append(",\"UndecodableKeyCount\":").Append(font.UndecodableKeyCount.ToString(Inv))
            .Append(",\"Metrics\":").Append(JsonText(font.MetricsText())).Append('}');
        File.WriteAllText(Path.Combine(outDir, stem + ".json"), json.ToString(), new UTF8Encoding(false));
        MesResult result = new MesResult();
        result.Width = font.Width; result.Height = font.Height; result.GlyphCount = font.GlyphCount;
        result.UniqueKeyCount = font.UniqueKeyCount; result.UndecodableKeyCount = font.UndecodableKeyCount;
        return result;
    }

    // 19 BTA0/BTP0 animation clips are LZ10-compressed. Decode with the existing
    // DqixAnimationFormats reader and JSON writer for the published range. Map BTA0 clips
    // whose stored u16 frame count is above the old 4096 cap decode with the repository's
    // native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks) after strict container checks.
    public sealed class AnimationResult
    {
        public string Kind = "";
        public bool Decoded;
        public int Frames;
        public int Channels;
        public string Rule = "";
    }

    static int U16At(byte[] b, int at)
    {
        Need(b != null && at >= 0 && at <= b.Length - 2, "u16 field is outside the member at " + at + ".");
        return b[at] | (b[at + 1] << 8);
    }

    static string StampAt(byte[] b, int at)
    {
        Need(b != null && at >= 0 && at <= b.Length - 4, "Four-character stamp is outside the member at " + at + ".");
        return Encoding.ASCII.GetString(b, at, 4);
    }

    // BTA0 map clips store a u16 frame count at M\0AT + 4 (proved on 14 real map sky clips with
    // 5401 and 7561 frames). The section dictionary and M\0AT clip stamps, clip dictionary
    // stride 0x28 and all track/channel bounds are checked here; the five UV channels are then
    // decoded by the repository's existing native SDK MAT sampler (not a guessed rule).
    static DqixAnimationFormats.Clip ReadMapBtaClip(byte[] bytes, string source)
    {
        Need(bytes.Length >= 20 && StampAt(bytes, 0) == "BTA0", "Map BTA0: missing BTA0 signature.");
        Need(U16At(bytes, 4) == 0xFEFF && U16At(bytes, 6) == 1, "Map BTA0: unsupported byte order or version.");
        Need((long)U32(bytes, 8) == bytes.Length && U16At(bytes, 12) == 16 && U16At(bytes, 14) == 1,
            "Map BTA0: invalid header size, file length or section count.");
        int block = (int)U32(bytes, 16);
        Need(block >= 20 && block + 8 <= bytes.Length && StampAt(bytes, block) == "SRT0",
            "Map BTA0: missing SRT0 section.");
        int sectionSize = (int)U32(bytes, block + 4);
        Need(sectionSize >= 20 && block + sectionSize == bytes.Length, "Map BTA0: SRT0 section does not close the file.");
        int dictAt = block + 8;
        Need(dictAt + 12 <= bytes.Length, "Map BTA0: truncated clip dictionary.");
        int count = bytes[dictAt + 1];
        Need(bytes[dictAt] == 0 && count > 0, "Map BTA0: clip dictionary declares zero clips or is not a node dictionary.");
        int entryAt = dictAt + 12 + count * 4;
        Need(entryAt + 4 <= bytes.Length && U16At(bytes, entryAt) == 4, "Map BTA0: clip dictionary entry stride is not 4.");
        int dataAt = entryAt + 4;
        Need(dataAt + count * 20 <= bytes.Length, "Map BTA0: clip dictionary entries are outside the file.");
        int frames = U16At(bytes, block + (int)U32(bytes, dataAt) + 4);
        for (int c = 0; c < count; c++)
        {
            int clipAt = block + (int)U32(bytes, dataAt + c * 4);
            Need(clipAt >= dictAt && clipAt + 8 <= bytes.Length, "Map BTA0: clip offset is outside the section.");
            Need(StampAt(bytes, clipAt) == "M\0AT", "Map BTA0: clip stamp is not M.0.AT.");
            int storedFrames = U16At(bytes, clipAt + 4);
            Need(storedFrames >= 1, "Map BTA0: clip frame count is zero.");
            Need(storedFrames == frames, "Map BTA0: clips disagree on frame count.");
        }
        List<DqixAreaScenes.MaterialTrack> tracks = DqixAreaScenes.ReadMaterialTracks(bytes, true);
        Need(tracks.Count > 0, "Map BTA0: no material tracks.");
        DqixAnimationFormats.Clip clip = new DqixAnimationFormats.Clip();
        clip.Kind = "nsbta"; clip.Source = source; clip.Frames = frames; clip.FrameRate = 60; clip.FramesDerived = false;
        string[] names = { "uvScaleX", "uvScaleY", "uvRotation", "uvTranslationU", "uvTranslationV" };
        string[] notes = {
            "scale X, fixed 1.12 divided by 4096; native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks)",
            "scale Y, fixed 1.12 divided by 4096; native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks)",
            "packed low16 sin/high16 cos, fixed 1.12; native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks)",
            "translation U, fixed 1.10.5 divided by 32; native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks)",
            "translation V, fixed 1.10.5 divided by 32; native SDK MAT sampler (DqixAreaScenes.ReadMaterialTracks)"
        };
        foreach (DqixAreaScenes.MaterialTrack track in tracks)
        {
            Need(track.Frames == frames, "Map BTA0: decoded track frame count disagrees with the stored clip.");
            for (int c = 0; c < 5; c++)
            {
                Need(track.Channels[c] != null && track.Channels[c].Length == frames, "Map BTA0: decoded channel length mismatch.");
                DqixAnimationFormats.Channel channel = new DqixAnimationFormats.Channel();
                channel.Target = track.Material; channel.Name = names[c]; channel.Note = notes[c]; channel.Unsupported = false;
                for (int f = 0; f < frames; f++)
                    channel.Values.Add(c == 0 || c == 1 ? track.Channels[c][f] / 4096.0 :
                        c == 2 ? track.Channels[c][f] : track.Channels[c][f] / 32.0);
                clip.Channels.Add(channel);
            }
        }
        return clip;
    }

    public static AnimationResult ExportAnimation(byte[] stored, string source, string outDir, string stem)
    {
        bool decoded;
        byte[] bytes = DecodeIfLz10(stored, out decoded);
        Need(bytes.Length >= 4, "Animation member is shorter than its signature.");
        string signature = Encoding.ASCII.GetString(bytes, 0, 4);
        string kind = DqixAnimationClipActions.KindOfSignature(signature);
        Need(kind != null, "Animation signature \"" + signature + "\" is not BTA0/BCA0/BMA0/BTP0.");
        DqixAnimationFormats.Clip clip;
        string rule;
        if (kind == "nsbta")
        {
            try
            {
                clip = DqixAnimationFormats.Read(kind, bytes, source);
                rule = "existing-reader";
            }
            catch (InvalidDataException error)
            {
                if (error.Message.IndexOf("frame count", StringComparison.OrdinalIgnoreCase) < 0) throw;
                clip = ReadMapBtaClip(bytes, source);
                rule = "map-bta0-native-sampler";
            }
        }
        else
        {
            clip = DqixAnimationFormats.Read(kind, bytes, source);
            rule = "existing-reader";
        }
        Need(clip.Channels.Count > 0, "Animation decoded to zero channels.");
        EnsureDirectory(outDir);
        DqixAnimationFormats.WriteJson(clip, Path.Combine(outDir, stem + ".json"));
        AnimationResult result = new AnimationResult();
        result.Kind = kind; result.Decoded = decoded; result.Frames = clip.Frames; result.Channels = clip.Channels.Count; result.Rule = rule;
        return result;
    }

    // 126 BCFG gap rows are three LZ10-compressed BCFG scripts. Decode, then reuse DqixBcfgPreview
    // and its existing CSV/JSON clip-list exporter.
    public sealed class BcfgResult
    {
        public bool Decoded;
        public int Clips;
        public int Rows;
    }

    // One LZ10-aware BCFG reader for the package viewer, All Files clips, the converted route and the
    // coverage probe. DqixBcfgPreview.Read stays the single header/clip-name parser; this wrapper only
    // decompresses the 126 LZ10-compressed gap rows before that parser sees the bytes.
    public static DqixBcfgPreview ReadBcfgDecoded(byte[] stored, string source, out bool decoded)
    {
        decoded = false;
        try
        {
            if (stored == null || stored.Length == 0) return DqixBcfgPreview.Read(stored, source);
            byte[] bytes = DecodeIfLz10(stored, out decoded);
            return DqixBcfgPreview.Read(bytes, source);
        }
        catch (Exception error)
        {
            DqixBcfgPreview preview = new DqixBcfgPreview();
            preview.SourceName = source ?? String.Empty;
            preview.Status = "refused";
            preview.Reason = error.Message;
            return preview;
        }
    }

    public static BcfgResult ExportBcfg(byte[] stored, string source, string outDir, string stem)
    {
        bool decoded;
        DqixBcfgPreview preview = ReadBcfgDecoded(stored, source, out decoded);
        Need(preview.Status == "ok", "BCFG reader refused decoded script: " + preview.Reason);
        EnsureDirectory(outDir);
        preview.ExportClipList(Path.Combine(outDir, stem + ".csv"), "csv");
        preview.ExportClipList(Path.Combine(outDir, stem + ".json"), "json");
        BcfgResult result = new BcfgResult();
        result.Decoded = decoded; result.Clips = preview.ClipCount; result.Rows = preview.Rows.Count;
        return result;
    }

    // 38 LI5 screen-layer rows already parse in DqixScreenLayerPreview; this adds the converted
    // CSV/JSON/TXT exports. The raw record fields stay raw; no layer is drawn.
    public sealed class ScreenLayerResult
    {
        public int Rows, Layers, Middle, Names, Tail;
    }

    public static ScreenLayerResult ExportScreenLayer(byte[] raw, string source, string outDir, string stem)
    {
        DqixScreenLayerPreview preview = DqixScreenLayerPreview.Read(raw, source);
        Need(preview.Status == "ok", "LI5 screen-layer reader refused: " + preview.Reason);
        EnsureDirectory(outDir);
        StringBuilder csv = new StringBuilder();
        for (int c = 0; c < preview.Columns.Count; c++)
        {
            if (c > 0) csv.Append(',');
            csv.Append(CsvCell(preview.Columns[c]));
        }
        csv.Append("\r\n");
        StringBuilder txt = new StringBuilder();
        foreach (string[] row in preview.Rows)
        {
            for (int c = 0; c < preview.Columns.Count; c++)
            {
                string value = c < row.Length ? row[c] : "";
                if (c > 0) csv.Append(',');
                csv.Append(CsvCell(value));
                if (c > 0) txt.Append('\t');
                txt.Append(value ?? "");
            }
            csv.Append("\r\n");
            txt.Append("\r\n");
        }
        StringBuilder json = new StringBuilder();
        json.Append("{\"Kind\":\"dqix-li5-screen-layer-table\",\"Source\":").Append(JsonText(source))
            .Append(",\"Layout\":").Append(JsonText(preview.Layout)).Append(",\"Note\":").Append(JsonText(preview.Note))
            .Append(",\"LayerCount\":").Append(preview.LayerCount.ToString(Inv))
            .Append(",\"MiddleCount\":").Append(preview.MiddleCount.ToString(Inv))
            .Append(",\"NameSlots\":").Append(preview.NameSlots.ToString(Inv))
            .Append(",\"TailCount\":").Append(preview.TailCount.ToString(Inv))
            .Append(",\"Names\":[");
        for (int i = 0; i < preview.Names.Count; i++)
        {
            if (i > 0) json.Append(',');
            json.Append(JsonText(preview.Names[i]));
        }
        json.Append("],\"TailValues\":[");
        for (int i = 0; i < preview.TailValues.Count; i++)
        {
            if (i > 0) json.Append(',');
            json.Append(preview.TailValues[i].ToString(Inv));
        }
        json.Append("],\"Layers\":[");
        for (int i = 0; i < preview.LayerRecordValues.Count; i++)
        {
            if (i > 0) json.Append(',');
            json.Append('[');
            int[] values = preview.LayerRecordValues[i];
            for (int c = 0; c < values.Length; c++) { if (c > 0) json.Append(','); json.Append(values[c].ToString(Inv)); }
            json.Append(']');
        }
        json.Append("],\"MiddleRecords\":[");
        for (int i = 0; i < preview.MiddleRecordValues.Count; i++)
        {
            if (i > 0) json.Append(',');
            json.Append('[');
            int[] values = preview.MiddleRecordValues[i];
            for (int c = 0; c < values.Length; c++) { if (c > 0) json.Append(','); json.Append(values[c].ToString(Inv)); }
            json.Append(']');
        }
        json.Append("]}");
        File.WriteAllText(Path.Combine(outDir, stem + ".csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, stem + ".txt"), txt.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, stem + ".json"), json.ToString(), new UTF8Encoding(false));
        ScreenLayerResult result = new ScreenLayerResult();
        result.Rows = preview.Rows.Count; result.Layers = preview.LayerCount; result.Middle = preview.MiddleCount;
        result.Names = preview.NameSlots; result.Tail = preview.TailCount;
        return result;
    }

    public sealed class TextureResult
    {
        public string Kind = "";
        public string Pairing = "";
        public string TilesName = "";
        public string PaletteName = "";
        public string Bank = "";
        public int Width, Height, Bits, TileCount, Banks, ScreenCount, PaletteColors;
        public string Sha256 = "";
    }

    // Writes one bitmap as PNG and reloads it. An exported PNG is accepted only when its dimensions
    // and 32bpp ARGB pixel hash equal the bitmap it came from; a differing file is deleted.
    public static string SavePngVerified(Bitmap bitmap, string pngPath)
    {
        if (bitmap == null) throw new InvalidDataException("No bitmap to write as PNG.");
        if (String.IsNullOrEmpty(pngPath)) throw new ArgumentException("A PNG path is required.");
        EnsureDirectory(Path.GetDirectoryName(pngPath));
        string rgba = DqixTextureExport.NativeRgbaHash(bitmap);
        bitmap.Save(pngPath, ImageFormat.Png);
        try
        {
            using (Bitmap reloaded = new Bitmap(pngPath))
            {
                if (reloaded.Width != bitmap.Width || reloaded.Height != bitmap.Height ||
                    !String.Equals(DqixTextureExport.NativeRgbaHash(reloaded), rgba, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Exported PNG pixels differ from the preview pixels.");
            }
        }
        catch
        {
            try { if (File.Exists(pngPath)) File.Delete(pngPath); } catch { }
            throw;
        }
        return HashFile(pngPath);
    }

    // Shared PNG export entry for the image viewers: refuses an existing destination through the one
    // DqixExportRules check and then verifies the written pixels with SavePngVerified.
    public static string WritePngVerified(Bitmap bitmap, string destinationPath, string label)
    {
        if (bitmap == null) throw new InvalidDataException("No bitmap to write as PNG.");
        string path = DqixExportRules.RequireNewFile(destinationPath, String.IsNullOrEmpty(label) ? "PNG export file name" : label);
        return SavePngVerified(bitmap, path);
    }

    public sealed class PaletteResult
    {
        public string Kind = "";
        public string Encoding = "rgb555-le16";
        public int Width, Height;
        public int Bits;          // Explicit NCLR bit depth; 0 for BNCL (PALT has no bit-depth field).
        public int PreviewBits;   // Legacy viewer field: BNCL 16 colors -> 4, 256 -> 8; NCLR = Bits.
        public int PaletteColors, PaletteBanks, BankSize;
        public string Bank = "";
        public ushort[] Colors = new ushort[0];
        public int[] BankIds = new int[0];
        public string SourceSHA256 = "";
        public string SwatchSHA256 = "";
    }

    // Flat 16x16-pixel cells on the viewer's dark background, 16 columns. The layout is identical to
    // the original palette swatch so preview pixels and exported PNG bytes stay stable.
    static Bitmap RenderPaletteSwatch(ushort[] colors)
    {
        if (colors == null || colors.Length == 0) throw new InvalidDataException("Palette holds no colors.");
        int columns = Math.Min(16, colors.Length);
        int rows = (colors.Length + columns - 1) / columns;
        const int cell = 16;
        int width = columns * cell, height = rows * cell;
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(255, 24, 27, 34));
                using (SolidBrush brush = new SolidBrush(Color.White))
                {
                    for (int i = 0; i < colors.Length; i++)
                    {
                        int argb = DqixGraphics.Color555(colors[i]);
                        brush.Color = Color.FromArgb((argb >> 16) & 255, (argb >> 8) & 255, argb & 255);
                        g.FillRectangle(brush, (i % columns) * cell, (i / columns) * cell, cell, cell);
                    }
                }
            }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    // Decodes one BNCL (PALT) or NCLR (RLCN) palette member without guessing. BNCL keeps its flat
    // stored color list; NCLR keeps the explicit TTLP bit depth, bank size and PCMP bank IDs, and the
    // colors stay in stored TTLP order (Banks[].FirstColor maps a bank to its flat color offset).
    public static bool TryConvertPalette(byte[] bytes, string memberName, out PaletteResult result, out Bitmap swatch, out string reason)
    {
        result = null; swatch = null; reason = "";
        try
        {
            if (bytes == null || bytes.Length == 0) throw new InvalidDataException("Palette member holds no bytes.");
            string magic = bytes.Length >= 4 ? Encoding.ASCII.GetString(bytes, 0, 4) : "";
            PaletteResult data = new PaletteResult();
            if (magic == "PALT")
            {
                ushort[] colors;
                try { colors = DqixGraphics.ReadPalette(bytes); }
                catch (Exception error) { throw new InvalidDataException("BNCL decode refused: " + error.Message); }
                data.Kind = "BNCL";
                data.Colors = colors;
                data.PaletteColors = colors.Length;
                data.PaletteBanks = colors.Length % 16 == 0 ? colors.Length / 16 : 0;
                data.PreviewBits = colors.Length == 16 ? 4 : (colors.Length == 256 ? 8 : 0);
                data.Bank = "all";
            }
            else if (magic == "RLCN")
            {
                DqixGraphics.NitroPalette palette;
                try { palette = DqixGraphics.ReadNclr(bytes); }
                catch (Exception error) { throw new InvalidDataException("NCLR decode refused: " + error.Message); }
                data.Kind = "NCLR";
                data.Bits = palette.Bits;
                data.PreviewBits = palette.Bits;
                data.BankSize = 1 << palette.Bits;
                data.PaletteBanks = palette.Banks == null ? 0 : palette.Banks.Length;
                data.BankIds = palette.Banks ?? new int[0];
                List<ushort> all = new List<ushort>();
                if (palette.Colors != null)
                    foreach (ushort[] bank in palette.Colors) if (bank != null) all.AddRange(bank);
                data.Colors = all.ToArray();
                data.PaletteColors = data.Colors.Length;
                data.Bank = "all-banks";
            }
            else throw new InvalidDataException("Palette member does not start with PALT or RLCN.");
            data.SourceSHA256 = Sha256Hex(bytes);
            swatch = RenderPaletteSwatch(data.Colors);
            data.Width = swatch.Width; data.Height = swatch.Height;
            result = data;
            return true;
        }
        catch (Exception error)
        {
            if (swatch != null) { swatch.Dispose(); swatch = null; }
            result = null; reason = error.Message; return false;
        }
    }

    // Documented editable palette file (palette.json). One color object per stored color carries the
    // exact 15-bit word and its expanded 8-bit channels, so an editor can change either form. NCLR
    // adds its explicit Bits, BankSize and Banks (PCMP bank IDs -> flat color offsets); BNCL adds no
    // bank table because PALT has none (its bank split belongs to the consuming tile/screen data).
    public static void WritePaletteJson(PaletteResult data, string sourceName, string path)
    {
        if (data == null) throw new ArgumentNullException("data");
        StringBuilder json = new StringBuilder();
        json.Append("{\r\n");
        json.Append("  \"Kind\": \"dqix-palette\",\r\n");
        json.Append("  \"SchemaVersion\": 1,\r\n");
        json.Append("  \"Format\": ").Append(JsonText(data.Kind)).Append(",\r\n");
        json.Append("  \"Converter\": \"palette-swatch\",\r\n");
        json.Append("  \"SourceName\": ").Append(JsonText(sourceName ?? "")).Append(",\r\n");
        json.Append("  \"SourceSHA256\": ").Append(JsonText(data.SourceSHA256)).Append(",\r\n");
        json.Append("  \"Encoding\": \"rgb555-le16\",\r\n");
        if (data.Kind == "NCLR")
        {
            json.Append("  \"Bits\": ").Append(data.Bits.ToString(Inv)).Append(",\r\n");
            json.Append("  \"BankSize\": ").Append(data.BankSize.ToString(Inv)).Append(",\r\n");
            json.Append("  \"Banks\": [\r\n");
            for (int i = 0; i < data.BankIds.Length; i++)
            {
                json.Append("    {\"Bank\": ").Append(data.BankIds[i].ToString(Inv))
                    .Append(", \"FirstColor\": ").Append((i * data.BankSize).ToString(Inv))
                    .Append(", \"ColorCount\": ").Append(data.BankSize.ToString(Inv)).Append("}")
                    .Append(i + 1 < data.BankIds.Length ? ",\r\n" : "\r\n");
            }
            json.Append("  ],\r\n");
        }
        json.Append("  \"ColorCount\": ").Append(data.Colors.Length.ToString(Inv)).Append(",\r\n");
        json.Append("  \"Colors\": [\r\n");
        for (int i = 0; i < data.Colors.Length; i++)
        {
            int color = data.Colors[i];
            int r = color & 31, g = (color >> 5) & 31, b = (color >> 10) & 31;
            int r8 = (r << 3) | (r >> 2), g8 = (g << 3) | (g >> 2), b8 = (b << 3) | (b >> 2);
            json.Append("    {\"Index\": ").Append(i.ToString(Inv))
                .Append(", \"Rgb555\": ").Append(color.ToString(Inv))
                .Append(", \"R\": ").Append(r8.ToString(Inv))
                .Append(", \"G\": ").Append(g8.ToString(Inv))
                .Append(", \"B\": ").Append(b8.ToString(Inv)).Append("}")
                .Append(i + 1 < data.Colors.Length ? ",\r\n" : "\r\n");
        }
        json.Append("  ]\r\n}\r\n");
        EnsureDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
    }

    // Editable palette file + verified PNG swatch for BNCL/NCLR rows. Both outputs come from the same
    // decoded color list; the palette file carries the stored member SHA-256 and the PNG is reloaded
    // and pixel-checked before the export counts as complete.
    public static PaletteResult ExportPalette(byte[] stored, string source, string outDir)
    {
        Need(!String.IsNullOrEmpty(outDir), "A palette export folder is required.");
        PaletteResult result; Bitmap swatch; string reason;
        if (!TryConvertPalette(stored, source, out result, out swatch, out reason))
            throw new InvalidDataException("BNCL/NCLR palette export refused: " + reason);
        using (swatch)
        {
            EnsureDirectory(outDir);
            WritePaletteJson(result, source, Path.Combine(outDir, "palette.json"));
            result.SwatchSHA256 = SavePngVerified(swatch, Path.Combine(outDir, "palette.png"));
        }
        return result;
    }

    static bool ValidateTiles(DqixGraphics.Tiles tiles, out string reason)
    {
        reason = "";
        try
        {
            if (tiles == null) { reason = "decode produced no tile sheet"; return false; }
            if (tiles.Linear) { reason = "linear tile layout"; return false; }
            if (tiles.VramTransfer) { reason = "VRAM-transfer tile layout"; return false; }
            if (tiles.DisplayDimensions) { reason = "no explicit native tile dimensions"; return false; }
            if (tiles.Bits != 4 && tiles.Bits != 8) { reason = "bit depth " + tiles.Bits + " unsupported"; return false; }
            if (tiles.Width <= 0 || tiles.Height <= 0 || tiles.Count <= 0 || tiles.Count != tiles.Width * tiles.Height) { reason = "tile count does not match native grid"; return false; }
            return true;
        }
        catch (Exception error) { reason = error.Message; return false; }
    }

    static bool TryScreenTiles(byte[] screenBytes, DqixGraphics.Screen screen, byte[] targetBytes, out DqixGraphics.Tiles tiles, out string reason)
    {
        tiles = null; reason = "";
        try
        {
            tiles = DqixGraphics.ReadTiles(targetBytes);
            if (!ValidateTiles(tiles, out reason)) return false;
            foreach (ushort entry in screen.Entries)
                if ((entry & 1023) >= tiles.Count) { reason = "tile index " + (entry & 1023) + " >= " + tiles.Count + " tiles"; return false; }
            return true;
        }
        catch (Exception error) { reason = error.Message; tiles = null; return false; }
    }

    static DqixTextureMemberSource ChoosePairStrict(List<DqixTextureMemberSource> pool, string targetName, string extension, out string method)
    {
        method = "";
        List<DqixTextureMemberSource> candidates = new List<DqixTextureMemberSource>();
        foreach (DqixTextureMemberSource source in pool)
            if (source != null && ExtensionOf(source.Name) == extension) candidates.Add(source);
        string stem = StemOf(targetName);
        List<DqixTextureMemberSource> exact = new List<DqixTextureMemberSource>();
        foreach (DqixTextureMemberSource candidate in candidates)
            if (String.Equals(StemOf(candidate.Name), stem, StringComparison.OrdinalIgnoreCase)) exact.Add(candidate);
        if (exact.Count == 1) { method = "exact-basename"; return exact[0]; }
        if (exact.Count == 0 && candidates.Count == 1) { method = "unique-in-group"; return candidates[0]; }
        return null;
    }

    static string CandidateList(List<DqixTextureMemberSource> pool, string extension)
    {
        List<string> names = new List<string>();
        foreach (DqixTextureMemberSource source in pool)
            if (source != null && ExtensionOf(source.Name) == extension) names.Add(source.Name);
        return "[" + String.Join("; ", names.ToArray()) + "]";
    }

    static void AddPool(List<DqixTextureMemberSource> pool, IEnumerable<DqixTextureMemberSource> siblings, DqixTextureMemberSource target)
    {
        if (siblings != null)
            foreach (DqixTextureMemberSource source in siblings)
                if (source != null && source.Data != null) pool.Add(source);
        if (target != null && target.Data != null)
        {
            bool present = false;
            foreach (DqixTextureMemberSource source in pool)
                if (ReferenceEquals(source, target) || String.Equals(Leaf(source.Name), Leaf(target.Name), StringComparison.OrdinalIgnoreCase)) { present = true; break; }
            if (!present) pool.Add(target);
        }
    }

    // BNSC with a unique tile-index-fit BNCG candidate and an exact-basename or unique BNCL pair.
    // The tile-index-fit rule is a hard bound: every SCRN entry (tile index 0..1023) must be less
    // than the candidate BNCG tile count. No candidate may tie; no grid, palette bank or image is guessed.
    // Core build (no file write) used by both the viewer preview and the converted export.
    public static bool TryBuildScreen(byte[] screenBytes, string screenName, IEnumerable<DqixTextureMemberSource> siblings, out TextureResult result, out Bitmap bitmapOut, out string reason)
    {
        result = null; bitmapOut = null; reason = "";
        Bitmap bitmap = null;
        try
        {
            if (screenBytes == null || screenBytes.Length == 0) throw new InvalidDataException("BNSC member holds no bytes.");
            DqixGraphics.Screen screen = DqixGraphics.ReadScreen(screenBytes);
            DqixTextureMemberSource target = new DqixTextureMemberSource(screenName, screenBytes);
            List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
            AddPool(pool, siblings, target);
            List<DqixTextureMemberSource> fits = new List<DqixTextureMemberSource>();
            foreach (DqixTextureMemberSource candidate in pool)
            {
                if (ExtensionOf(candidate.Name) != ".bncg") continue;
                DqixGraphics.Tiles probe;
                string fitReason;
                if (TryScreenTiles(screenBytes, screen, candidate.Data, out probe, out fitReason)) fits.Add(candidate);
            }
            if (fits.Count == 0) { reason = "No sibling BNCG tile count covers every SCRN tile index; no tileset pairing is proved."; return false; }
            if (fits.Count > 1)
            {
                List<string> names = new List<string>();
                foreach (DqixTextureMemberSource fit in fits) names.Add(fit.Name);
                reason = "Tile-index fit is ambiguous: " + fits.Count + " BNCG candidates cover every SCRN tile index [" + String.Join("; ", names.ToArray()) + "].";
                return false;
            }
            DqixTextureMemberSource tilesSource = fits[0];
            DqixGraphics.Tiles tiles = DqixGraphics.ReadTiles(tilesSource.Data);
            string paletteMethod;
            DqixTextureMemberSource paletteSource = ChoosePairStrict(pool, screenName, ".bncl", out paletteMethod);
            if (paletteSource == null) { reason = "Missing or ambiguous BNCL palette pairing for " + Leaf(screenName) + "."; return false; }
            ushort[] palette = DqixGraphics.ReadPalette(paletteSource.Data);
            int banks;
            if (tiles.Bits == 4)
            {
                if (palette.Length % 16 != 0) throw new InvalidDataException("PALT color count " + palette.Length + " is not a whole number of 16-color banks.");
                banks = palette.Length / 16;
            }
            else
            {
                if (palette.Length < 256) throw new InvalidDataException("PALT holds " + palette.Length + " colors; 8bpp needs 256.");
                banks = 1;
            }
            if (banks < 1) throw new InvalidDataException("PALT holds no complete palette bank.");
            foreach (ushort entry in screen.Entries)
            {
                int bank = tiles.Bits == 4 ? (entry >> 12) & 15 : 0;
                int required = tiles.Bits == 4 ? 16 : 256;
                if (bank >= banks) throw new InvalidDataException("SCRN references palette bank " + bank + " but PALT holds " + banks + " bank(s).");
                if (bank * required + required > palette.Length) throw new InvalidDataException("SCRN palette bank exceeds PALT colors.");
            }
            bitmap = DqixGraphics.RenderScreen(tiles, palette, screen);
            result = new TextureResult();
            result.Kind = "BNSC"; result.TilesName = tilesSource.Name; result.PaletteName = paletteSource.Name;
            result.Pairing = "tiles=tile-index-fit(unique); palette=" + paletteMethod;
            result.Bank = "per-entry"; result.Bits = tiles.Bits; result.TileCount = tiles.Count; result.Banks = banks;
            result.PaletteColors = palette.Length;
            result.Width = bitmap.Width; result.Height = bitmap.Height; result.ScreenCount = 1;
            bitmapOut = bitmap; bitmap = null;
            return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    public static bool TryExportScreen(byte[] screenBytes, string screenName, IEnumerable<DqixTextureMemberSource> siblings, string pngPath, out TextureResult result, out string reason)
    {
        result = null; reason = "";
        if (String.IsNullOrEmpty(pngPath)) { reason = "A PNG path is required."; return false; }
        TextureResult built; Bitmap bitmap; string why;
        if (!TryBuildScreen(screenBytes, screenName, siblings, out built, out bitmap, out why)) { reason = why; return false; }
        try
        {
            using (bitmap) built.Sha256 = SavePngVerified(bitmap, pngPath);
            result = built; return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
    }

    static List<DqixTextureMemberSource> BoundScreensByFit(List<DqixTextureMemberSource> pool, DqixTextureMemberSource tilesSource, DqixTextureMemberSource paletteSource)
    {
        List<DqixTextureMemberSource> screens = new List<DqixTextureMemberSource>();
        foreach (DqixTextureMemberSource candidate in pool)
        {
            if (ExtensionOf(candidate.Name) != ".bnsc") continue;
            try
            {
                DqixGraphics.Screen screen = DqixGraphics.ReadScreen(candidate.Data);
                List<DqixTextureMemberSource> fits = new List<DqixTextureMemberSource>();
                foreach (DqixTextureMemberSource tileCandidate in pool)
                {
                    if (ExtensionOf(tileCandidate.Name) != ".bncg") continue;
                    DqixGraphics.Tiles probe;
                    string fitReason;
                    if (TryScreenTiles(candidate.Data, screen, tileCandidate.Data, out probe, out fitReason)) fits.Add(tileCandidate);
                }
                if (fits.Count != 1 || !String.Equals(Leaf(fits[0].Name), Leaf(tilesSource.Name), StringComparison.OrdinalIgnoreCase)) continue;
                string paletteMethod;
                DqixTextureMemberSource palette = ChoosePairStrict(pool, candidate.Name, ".bncl", out paletteMethod);
                if (palette == null) continue;
                if (paletteSource != null && !ReferenceEquals(palette, paletteSource)) continue;
                screens.Add(candidate);
            }
            catch (Exception) { }
        }
        return screens;
    }

    // BNCG tile sheet with one proved palette pair (exact basename, unique, or screen-evidence
    // resolved by tile-index-fit screens), and palette banks proved per tile by those same screens.
    // Core build (no file write) used by both the viewer preview and the converted export.
    public static bool TryBuildTile(byte[] tileBytes, string tileName, IEnumerable<DqixTextureMemberSource> siblings, out TextureResult result, out Bitmap bitmapOut, out string reason)
    {
        result = null; bitmapOut = null; reason = "";
        Bitmap bitmap = null;
        try
        {
            if (tileBytes == null || tileBytes.Length == 0) throw new InvalidDataException("BNCG member holds no bytes.");
            DqixGraphics.Tiles tiles = DqixGraphics.ReadTiles(tileBytes);
            string tileReason;
            if (!ValidateTiles(tiles, out tileReason)) throw new InvalidDataException("BNCG decode refused: " + tileReason);
            DqixTextureMemberSource target = new DqixTextureMemberSource(tileName, tileBytes);
            List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
            AddPool(pool, siblings, target);
            string paletteMethod;
            DqixTextureMemberSource paletteSource = ChoosePairStrict(pool, tileName, ".bncl", out paletteMethod);
            string pairing = paletteMethod;
            List<DqixTextureMemberSource> evidence = new List<DqixTextureMemberSource>();
            if (paletteSource == null)
            {
                List<DqixTextureMemberSource> matched = new List<DqixTextureMemberSource>();
                foreach (DqixTextureMemberSource candidate in pool)
                {
                    if (ExtensionOf(candidate.Name) != ".bncl") continue;
                    List<DqixTextureMemberSource> bound = BoundScreensByFit(pool, target, candidate);
                    if (bound.Count > 0) matched.Add(candidate);
                }
                if (matched.Count != 1)
                {
                    reason = "Missing or ambiguous BNCL palette pairing; tile-index-fit sibling screens bind " + matched.Count + " palette candidate(s). Candidates: " + CandidateList(pool, ".bncl") + ".";
                    return false;
                }
                paletteSource = matched[0];
                evidence = BoundScreensByFit(pool, target, paletteSource);
                pairing = "screen-evidence";
            }
            ushort[] palette = DqixGraphics.ReadPalette(paletteSource.Data);
            int banks;
            if (tiles.Bits == 4)
            {
                if (palette.Length % 16 != 0) throw new InvalidDataException("PALT color count " + palette.Length + " is not a whole number of 16-color banks.");
                banks = palette.Length / 16;
            }
            else
            {
                if (palette.Length < 256) throw new InvalidDataException("PALT holds " + palette.Length + " colors; 8bpp needs 256.");
                banks = 1;
            }
            if (banks < 1) throw new InvalidDataException("PALT holds no complete palette bank.");
            if (banks == 1)
            {
                bitmap = DqixGraphics.RenderTiles(tiles, palette, 0);
                result = new TextureResult();
                result.Bank = "0";
            }
            else
            {
                if (evidence.Count == 0) evidence = BoundScreensByFit(pool, target, paletteSource);
                if (evidence.Count == 0)
                {
                    reason = "Ambiguous palette bank binding: " + paletteSource.Name + " holds " + banks + " banks; no single bank is proved for " + Leaf(tileName) + ".";
                    return false;
                }
                DqixGraphics.Screen[] screens = new DqixGraphics.Screen[evidence.Count];
                for (int i = 0; i < evidence.Count; i++) screens[i] = DqixGraphics.ReadScreen(evidence[i].Data);
                int[] tileBanks;
                try { tileBanks = DqixGraphics.ResolveTileBanks(tiles, screens); }
                catch (Exception error)
                {
                    reason = "Ambiguous palette bank binding: " + paletteSource.Name + " holds " + banks + " banks for " + Leaf(tileName) + "; screen evidence refused: " + error.Message;
                    return false;
                }
                bitmap = DqixGraphics.RenderTiles(tiles, palette, tileBanks);
                result = new TextureResult();
                result.Bank = "per-tile-from-screens";
                pairing = pairing + "; banks=screen-evidence(" + evidence.Count.ToString(Inv) + ")";
            }
            result.Kind = "BNCG"; result.TilesName = tileName; result.PaletteName = paletteSource.Name;
            result.Pairing = pairing;
            result.Bits = tiles.Bits; result.TileCount = tiles.Count; result.Banks = banks;
            result.PaletteColors = palette.Length;
            result.Width = bitmap.Width; result.Height = bitmap.Height; result.ScreenCount = evidence.Count;
            bitmapOut = bitmap; bitmap = null;
            return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    public static bool TryExportTile(byte[] tileBytes, string tileName, IEnumerable<DqixTextureMemberSource> siblings, string pngPath, out TextureResult result, out string reason)
    {
        result = null; reason = "";
        if (String.IsNullOrEmpty(pngPath)) { reason = "A PNG path is required."; return false; }
        TextureResult built; Bitmap bitmap; string why;
        if (!TryBuildTile(tileBytes, tileName, siblings, out built, out bitmap, out why)) { reason = why; return false; }
        try
        {
            using (bitmap) built.Sha256 = SavePngVerified(bitmap, pngPath);
            result = built; return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
    }

    public sealed class NcgrCellResult
    {
        public string Kind = "NCGR";
        public string Pairing = "";
        public string TilesName = "";
        public string PaletteName = "";
        public string NcerName = "";
        public int Bits, TileCount, Banks, CellCount, PaletteColors;
        public string[] Files = new string[0];
        public string Sha256 = "";
    }

    sealed class NcgrCandidate
    {
        public DqixTextureMemberSource Source;
        public DqixGraphics.Tiles Tiles;
    }

    sealed class NclrCandidate
    {
        public DqixTextureMemberSource Source;
        public DqixGraphics.NitroPalette Palette;
    }

    sealed class NcerCandidate
    {
        public DqixTextureMemberSource Source;
        public DqixNitroResource Bank;
    }

    // Structural compatibility edges used by the R2 unique perfect matching. They apply the same
    // strict rules as the one-each path: full NCER tile coverage with the 1 << mode tile stride,
    // valid objects and palette banks that the NCER objects name. Empty string means compatible.
    static string NcerNcgrEdge(DqixGraphics.Tiles tiles, DqixNitroResource bank)
    {
        if (bank == null || !bank.IsCell || !bank.CellsDecoded || bank.Cells.Count == 0 || bank.Cells.Count != bank.CellCount)
            return "NCER cell bank is not fully decoded";
        if (tiles == null) return "NCGR did not decode";
        if (tiles.Linear) return "NCGR is linear";
        if (tiles.VramTransfer) return "NCGR is VRAM-transfer";
        if (tiles.Bits != 4 && tiles.Bits != 8) return "NCGR bit depth is not supported";
        if (tiles.Count <= 0) return "NCGR holds no tiles";
        int expectedMapping = (bank.MappingMode << 20) | 0x10;
        if (tiles.Mapping != (uint)expectedMapping) return "NCER mapping mode differs from NCGR OBJ mapping";
        int tileUnit = 1 << bank.MappingMode;
        bool[] covered = new bool[tiles.Count];
        foreach (DqixNitroCellEntry cell in bank.Cells)
        {
            if (!cell.Valid) return "NCER cell is invalid";
            foreach (DqixNitroCellObject obj in cell.Objects)
            {
                if (obj.Unsupported != null) return "NCER object is unsupported";
                if (obj.Width <= 0 || obj.Height <= 0 || obj.Width % 8 != 0 || obj.Height % 8 != 0) return "NCER object bounds are not 8x8 aligned";
                int cols = obj.Width / 8, rows = obj.Height / 8;
                int baseTile = obj.TileIndex * tileUnit;
                int maxTile = baseTile + (rows - 1) * cols + (cols - 1);
                if (baseTile < 0 || maxTile >= tiles.Count) return "NCER object references a tile outside the NCGR";
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < cols; x++) covered[baseTile + y * cols + x] = true;
            }
        }
        int coveredCount = 0;
        for (int i = 0; i < covered.Length; i++) if (covered[i]) coveredCount++;
        if (coveredCount != tiles.Count) return "NCER cells do not cover every NCGR tile";
        return "";
    }

    static string NcerNclrEdge(DqixNitroResource bank, DqixGraphics.NitroPalette palette)
    {
        if (bank == null || !bank.IsCell || !bank.CellsDecoded || bank.Cells.Count == 0 || bank.Cells.Count != bank.CellCount)
            return "NCER cell bank is not fully decoded";
        if (palette == null) return "NCLR did not decode";
        if (palette.Bits != 4 && palette.Bits != 8) return "NCLR bit depth is not supported";
        foreach (DqixNitroCellEntry cell in bank.Cells)
        {
            if (!cell.Valid) return "NCER cell is invalid";
            foreach (DqixNitroCellObject obj in cell.Objects)
            {
                if (obj.Unsupported != null) return "NCER object is unsupported";
                if (palette.Bits == 8)
                {
                    if (obj.PaletteBank != 0) return "NCER names a non-zero palette bank for an 8bpp NCLR";
                    if (Array.IndexOf(palette.Banks, 0) < 0) return "NCLR does not hold bank 0";
                }
                else if (Array.IndexOf(palette.Banks, obj.PaletteBank) < 0) return "NCLR does not hold a named palette bank";
            }
        }
        return "";
    }

    static int CountPerfectMatchings(bool[,] fit, int n, int row, bool[] used, int[] current, int[] first, ref bool firstSet)
    {
        if (row == n)
        {
            if (!firstSet)
            {
                firstSet = true;
                for (int i = 0; i < n; i++) first[i] = current[i];
            }
            return 1;
        }
        int count = 0;
        for (int col = 0; col < n; col++)
        {
            if (!fit[row, col] || used[col]) continue;
            used[col] = true; current[row] = col;
            count += CountPerfectMatchings(fit, n, row + 1, used, current, first, ref firstSet);
            used[col] = false;
            if (count > 1) break;
        }
        return count;
    }

    static int CompareByLeaf(DqixTextureMemberSource a, DqixTextureMemberSource b)
    {
        return String.Compare(Leaf(a.Name), Leaf(b.Name), StringComparison.OrdinalIgnoreCase);
    }

    // One strict validator for the one-each, R1 and R2 paths. The messages are the exact wording
    // the converted export already reported, so every remaining refusal keeps its reason.
    static void ValidateNcgrSet(DqixGraphics.Tiles tiles, DqixGraphics.NitroPalette palette, string nclrName, DqixNitroResource bank)
    {
        if (!bank.IsCell || !bank.CellsDecoded || bank.Cells.Count == 0 || bank.Cells.Count != bank.CellCount)
            throw new InvalidDataException("NCER cell bank is not fully decoded (cells " + bank.Cells.Count + "/" + bank.CellCount + ").");
        if (palette.Bits != tiles.Bits)
            throw new InvalidDataException("NCGR bit depth " + tiles.Bits + " differs from NCLR bit depth " + palette.Bits + ".");
        int expectedMapping = (bank.MappingMode << 20) | 0x10;
        if (tiles.Mapping != (uint)expectedMapping)
            throw new InvalidDataException("NCER mapping mode " + bank.MappingMode + " differs from NCGR OBJ mapping 0x" + tiles.Mapping.ToString("x") + ".");
        int tileUnit = 1 << bank.MappingMode;
        bool[] covered = new bool[tiles.Count];
        foreach (DqixNitroCellEntry cell in bank.Cells)
        {
            if (!cell.Valid) throw new InvalidDataException("NCER cell " + cell.Index + " is invalid: " + cell.Reason);
            foreach (DqixNitroCellObject obj in cell.Objects)
            {
                if (obj.Unsupported != null) throw new InvalidDataException("NCER cell " + cell.Index + " uses unsupported " + obj.Unsupported + ".");
                if (obj.Width <= 0 || obj.Height <= 0 || obj.Width % 8 != 0 || obj.Height % 8 != 0)
                    throw new InvalidDataException("NCER cell " + cell.Index + " object has non-8x8-aligned bounds " + obj.Width + "x" + obj.Height + ".");
                if (Array.IndexOf(palette.Banks, obj.PaletteBank) < 0)
                    throw new InvalidDataException("NCER cell " + cell.Index + " names palette bank " + obj.PaletteBank + ", which " + Leaf(nclrName) + " does not hold.");
                int cols = obj.Width / 8, rows = obj.Height / 8;
                int baseTile = obj.TileIndex * tileUnit;
                int maxTile = baseTile + (rows - 1) * cols + (cols - 1);
                if (baseTile < 0 || maxTile >= tiles.Count)
                    throw new InvalidDataException("NCER cell " + cell.Index + " object references tile " + maxTile + ", outside " + tiles.Count + " NCGR tile(s).");
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < cols; x++) covered[baseTile + y * cols + x] = true;
            }
        }
        int coveredCount = 0;
        for (int i = 0; i < covered.Length; i++) if (covered[i]) coveredCount++;
        if (coveredCount != tiles.Count)
            throw new InvalidDataException("NCER cells reference " + coveredCount + " of " + tiles.Count + " NCGR tiles; unreferenced tile has no proved cell order or palette bank.");
    }

    // NCGR has no native sheet grid where CHAR width/height are 0xFFFF. The real consumer is the
    // OBJ sprite set: one NCGR, one NCLR and one NCER loaded into one OBJSpriteSet. NCER OAM records
    // give each cell's pixel size, exact tile order and palette bank; the NCLR supplies those banks.
    // Companion resolution keeps every strict rule and has three proved forms, in this order:
    //   1. one NCGR, one NCLR and one NCER in the pool (the existing container rule);
    //   2. R1 loose same-directory exact-stem NCLR and NCER companions for the target NCGR;
    //   3. R2 unique structural perfect matching (2..6 NCGR/NCLR/NCER) by full NCER tile coverage
    //      and NCER-to-NCLR palette-bank slots; only a single matching count of 1 is accepted.
    // Any other pool keeps the existing named refusal. No grid, bank or image is guessed.
    public static bool TryBuildNcgrCells(byte[] ncgrBytes, string ncgrName, IEnumerable<DqixTextureMemberSource> siblings, int maxCells, out NcgrCellResult result, out List<Bitmap> cells, out string reason)
    {
        result = null; cells = null; reason = "";
        List<Bitmap> rendered = null;
        try
        {
            if (ncgrBytes == null || ncgrBytes.Length == 0) throw new InvalidDataException("NCGR member holds no bytes.");
            DqixGraphics.Tiles tiles = DqixGraphics.ReadNcgr(ncgrBytes);
            if (tiles.Linear) throw new InvalidDataException("NCGR OBJ cell export refused: linear tile layout.");
            if (tiles.VramTransfer) throw new InvalidDataException("NCGR OBJ cell export refused: VRAM-transfer tile layout.");
            if (tiles.Bits != 4 && tiles.Bits != 8) throw new InvalidDataException("NCGR OBJ cell export refused: unsupported bit depth " + tiles.Bits + ".");
            if (tiles.Count <= 0) throw new InvalidDataException("NCGR holds no tiles.");
            DqixTextureMemberSource target = new DqixTextureMemberSource(ncgrName, ncgrBytes);
            List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
            AddPool(pool, siblings, target);
            List<DqixTextureMemberSource> ncgrList = new List<DqixTextureMemberSource>();
            List<DqixTextureMemberSource> nclrList = new List<DqixTextureMemberSource>();
            List<DqixTextureMemberSource> ncerList = new List<DqixTextureMemberSource>();
            DqixTextureMemberSource ncgr = null;
            foreach (DqixTextureMemberSource member in pool)
            {
                string ext = ExtensionOf(member.Name);
                if (ext == ".ncgr") { ncgrList.Add(member); if (ncgr == null && String.Equals(Leaf(member.Name), Leaf(ncgrName), StringComparison.OrdinalIgnoreCase)) ncgr = member; }
                else if (ext == ".nclr") nclrList.Add(member);
                else if (ext == ".ncer") ncerList.Add(member);
            }
            DqixTextureMemberSource useNclr = null;
            DqixTextureMemberSource useNcer = null;
            string pairingKind = "";
            string directReason = "";
            if (ncgrList.Count != 1 || ncgr == null)
                directReason = "OBJ sprite pairing is ambiguous: container holds " + ncgrList.Count + " NCGR member(s) for " + Leaf(ncgrName) + "; no unique NCGR member is bound.";
            else if (nclrList.Count != 1 || ncerList.Count != 1)
                directReason = "OBJ sprite pairing is not proved: container holds " + ncgrList.Count + " NCGR, " + nclrList.Count + " NCLR and " + ncerList.Count + " NCER members; one each is required.";
            else
            {
                useNclr = nclrList[0];
                useNcer = ncerList[0];
                pairingKind = "unique-in-container";
            }
            if (useNclr == null || useNcer == null)
            {
                // R1: loose exact-stem NCLR and NCER companions for this target name.
                string stem = StemOf(ncgrName);
                List<DqixTextureMemberSource> stemNclr = new List<DqixTextureMemberSource>();
                List<DqixTextureMemberSource> stemNcer = new List<DqixTextureMemberSource>();
                foreach (DqixTextureMemberSource member in pool)
                {
                    string ext = ExtensionOf(member.Name);
                    if (ext != ".nclr" && ext != ".ncer") continue;
                    if (!String.Equals(StemOf(member.Name), stem, StringComparison.OrdinalIgnoreCase)) continue;
                    if (ext == ".nclr") stemNclr.Add(member); else stemNcer.Add(member);
                }
                if (stemNclr.Count == 1 && stemNcer.Count == 1)
                {
                    useNclr = stemNclr[0];
                    useNcer = stemNcer[0];
                    pairingKind = "loose-exact-stem";
                }
            }
            if (useNclr == null || useNcer == null)
            {
                // R2: unique structural perfect matching over equal-size sets of 2..6 companions.
                int n = ncgrList.Count;
                if (n >= 2 && n <= 6 && nclrList.Count == n && ncerList.Count == n)
                {
                    List<DqixTextureMemberSource> g = new List<DqixTextureMemberSource>(ncgrList);
                    List<DqixTextureMemberSource> p = new List<DqixTextureMemberSource>(nclrList);
                    List<DqixTextureMemberSource> c = new List<DqixTextureMemberSource>(ncerList);
                    g.Sort(CompareByLeaf); p.Sort(CompareByLeaf); c.Sort(CompareByLeaf);
                    int targetIndex = -1, targetHits = 0;
                    List<NcgrCandidate> gc = new List<NcgrCandidate>();
                    for (int i = 0; i < n; i++)
                    {
                        NcgrCandidate cand = new NcgrCandidate(); cand.Source = g[i];
                        try { cand.Tiles = DqixGraphics.ReadNcgr(g[i].Data); } catch (Exception) { cand.Tiles = null; }
                        gc.Add(cand);
                        if (String.Equals(Leaf(g[i].Name), Leaf(ncgrName), StringComparison.OrdinalIgnoreCase)) { targetIndex = i; targetHits++; }
                    }
                    List<NclrCandidate> pc = new List<NclrCandidate>();
                    for (int i = 0; i < n; i++)
                    {
                        NclrCandidate cand = new NclrCandidate(); cand.Source = p[i];
                        try { cand.Palette = DqixGraphics.ReadNclr(p[i].Data); } catch (Exception) { cand.Palette = null; }
                        pc.Add(cand);
                    }
                    List<NcerCandidate> cc = new List<NcerCandidate>();
                    for (int i = 0; i < n; i++)
                    {
                        NcerCandidate cand = new NcerCandidate(); cand.Source = c[i];
                        try { cand.Bank = DqixNitroResource.Read(c[i].Data, c[i].Name); } catch (Exception) { cand.Bank = null; }
                        cc.Add(cand);
                    }
                    if (targetIndex >= 0 && targetHits == 1)
                    {
                        bool[,] fitG = new bool[n, n];
                        bool[,] fitP = new bool[n, n];
                        for (int i = 0; i < n; i++)
                            for (int j = 0; j < n; j++)
                            {
                                fitG[i, j] = NcerNcgrEdge(gc[j].Tiles, cc[i].Bank).Length == 0;
                                fitP[i, j] = NcerNclrEdge(cc[i].Bank, pc[j].Palette).Length == 0;
                            }
                        bool firstGSet = false, firstPSet = false;
                        int[] firstG = new int[n], firstP = new int[n];
                        int countG = CountPerfectMatchings(fitG, n, 0, new bool[n], new int[n], firstG, ref firstGSet);
                        int countP = CountPerfectMatchings(fitP, n, 0, new bool[n], new int[n], firstP, ref firstPSet);
                        if (countG == 1 && countP == 1)
                        {
                            int matchedNcer = -1;
                            for (int i = 0; i < n; i++) if (firstG[i] == targetIndex) matchedNcer = i;
                            if (matchedNcer >= 0)
                            {
                                int matchedNclr = firstP[matchedNcer];
                                if (matchedNclr >= 0 && matchedNclr < n)
                                {
                                    useNclr = pc[matchedNclr].Source;
                                    useNcer = cc[matchedNcer].Source;
                                    pairingKind = "structural-unique-match";
                                }
                            }
                        }
                    }
                }
            }
            if (useNclr == null || useNcer == null)
            {
                reason = directReason.Length > 0 ? directReason : "OBJ sprite pairing is not proved.";
                return false;
            }
            DqixGraphics.NitroPalette palette = DqixGraphics.ReadNclr(useNclr.Data);
            DqixNitroResource bank = DqixNitroResource.Read(useNcer.Data, useNcer.Name);
            ValidateNcgrSet(tiles, palette, useNclr.Name, bank);
            int cellLimit = maxCells > 0 ? Math.Min(maxCells, bank.Cells.Count) : bank.Cells.Count;
            rendered = new List<Bitmap>();
            for (int i = 0; i < cellLimit; i++)
                rendered.Add(DqixNitroCellRaster.Compose(bank.Cells[i], tiles, palette));
            result = new NcgrCellResult();
            result.Kind = "NCGR";
            result.TilesName = Leaf(ncgrName);
            result.PaletteName = Leaf(useNclr.Name);
            result.NcerName = Leaf(useNcer.Name);
            result.Pairing = "objset=" + pairingKind + "; cells=NCER-OAM; banks=NCER-object";
            result.Bits = tiles.Bits;
            result.TileCount = tiles.Count;
            result.Banks = palette.Banks.Length;
            result.PaletteColors = tiles.Bits == 4 ? palette.Banks.Length * 16 : palette.Banks.Length * 256;
            result.CellCount = bank.Cells.Count;
            result.Files = new string[0];
            cells = rendered; rendered = null;
            return true;
        }
        catch (Exception error)
        {
            if (rendered != null) foreach (Bitmap cell in rendered) if (cell != null) cell.Dispose();
            result = null; cells = null; reason = error.Message; return false;
        }
    }

    public static bool TryExportNcgr(byte[] ncgrBytes, string ncgrName, IEnumerable<DqixTextureMemberSource> siblings, string outDir, out NcgrCellResult result, out string reason)
    {
        result = null; reason = "";
        if (String.IsNullOrEmpty(outDir)) { reason = "An output directory is required."; return false; }
        NcgrCellResult built; List<Bitmap> cells; string why;
        if (!TryBuildNcgrCells(ncgrBytes, ncgrName, siblings, 0, out built, out cells, out why)) { reason = why; return false; }
        try
        {
            EnsureDirectory(outDir);
            string[] files = new string[cells.Count];
            byte[] hash;
            using (MemoryStream combined = new MemoryStream())
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    string path = Path.Combine(outDir, "cell-" + i.ToString("D3", Inv) + ".png");
                    SavePngVerified(cells[i], path);
                    files[i] = path;
                    byte[] bytes = File.ReadAllBytes(path);
                    combined.Write(bytes, 0, bytes.Length);
                }
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                    hash = sha.ComputeHash(combined.ToArray());
            }
            built.Files = files;
            built.Sha256 = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            result = built; return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
        finally { if (cells != null) foreach (Bitmap cell in cells) if (cell != null) cell.Dispose(); }
    }

    // Viewer-only preview for an NCGR whose RAHC carries explicit native tile dimensions and is not
    // an OBJ set (no NCER companion). It uses the same palette pairing rule and renderer as the old
    // preview; the converted export route still accepts only proved NCER OAM cells.
    public static bool TryBuildNcgrTileSheet(byte[] ncgrBytes, string ncgrName, IEnumerable<DqixTextureMemberSource> siblings, out TextureResult result, out Bitmap bitmapOut, out string reason)
    {
        result = null; bitmapOut = null; reason = "";
        Bitmap bitmap = null;
        try
        {
            if (ncgrBytes == null || ncgrBytes.Length == 0) throw new InvalidDataException("NCGR member holds no bytes.");
            DqixGraphics.Tiles tiles;
            try { tiles = DqixGraphics.ReadNcgr(ncgrBytes); }
            catch (Exception error) { throw new InvalidDataException("NCGR decode refused: " + error.Message); }
            if (tiles.Linear) throw new InvalidDataException("NCGR uses a linear tile layout; native tiled layout is not proved.");
            if (tiles.VramTransfer) throw new InvalidDataException("NCGR uses a VRAM-transfer tile layout; no runtime mapping is decoded.");
            if (tiles.DisplayDimensions) throw new InvalidDataException("NCGR has no explicit native tile dimensions; no guessed grid is allowed.");
            if (tiles.Bits != 4 && tiles.Bits != 8) throw new InvalidDataException("NCGR bit depth " + tiles.Bits + " is unsupported.");
            if (tiles.Width <= 0 || tiles.Height <= 0 || tiles.Count <= 0 || tiles.Count != tiles.Width * tiles.Height)
                throw new InvalidDataException("NCGR tile count does not match an explicit native tile grid.");
            DqixTextureMemberSource target = new DqixTextureMemberSource(ncgrName, ncgrBytes);
            List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
            AddPool(pool, siblings, target);
            string paletteMethod;
            DqixTextureMemberSource paletteSource = ChoosePairStrict(pool, ncgrName, ".nclr", out paletteMethod);
            if (paletteSource == null)
                throw new InvalidDataException("Missing or ambiguous palette pairing for " + Leaf(ncgrName) + ". Candidates: " + CandidateList(pool, ".nclr"));
            DqixGraphics.NitroPalette palette;
            try { palette = DqixGraphics.ReadNclr(paletteSource.Data); }
            catch (Exception error) { throw new InvalidDataException("NCLR decode refused: " + error.Message); }
            if (palette.Bits != tiles.Bits)
                throw new InvalidDataException("NCGR/NCLR bit-depth mismatch: tile sheet is " + tiles.Bits + "bpp, palette is " + palette.Bits + "bpp.");
            int banks = palette.Banks == null ? 0 : palette.Banks.Length;
            if (banks < 1) throw new InvalidDataException("NCLR holds no palette bank.");
            if (banks != 1)
                throw new InvalidDataException("Ambiguous palette bank binding: " + paletteSource.Name + " holds " + banks + " banks; no single bank is proved for " + Leaf(ncgrName) + ".");
            int bank = palette.Banks[0];
            bitmap = DqixGraphics.RenderTiles(tiles, palette, bank);
            result = new TextureResult();
            result.Kind = "NCGR";
            result.Pairing = paletteMethod;
            result.TilesName = ncgrName;
            result.PaletteName = paletteSource.Name;
            result.Bank = bank.ToString(Inv);
            result.Bits = tiles.Bits;
            result.TileCount = tiles.Count;
            result.Banks = banks;
            result.PaletteColors = tiles.Bits == 4 ? banks * 16 : banks * 256;
            result.Width = bitmap.Width; result.Height = bitmap.Height; result.ScreenCount = 0;
            bitmapOut = bitmap; bitmap = null;
            return true;
        }
        catch (Exception error) { reason = error.Message; result = null; return false; }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    // 42 code rows are platform code and tables. The honest converted form is a lossless C source
    // byte array (not disassembly): standard C source a normal editor opens, with source, size
    // and SHA-256 comments and every stored byte in order. No ARM/Thumb instruction is guessed.
    public sealed class CodeArrayResult
    {
        public int Bytes;
        public int HexRows;
        public string Sha256 = "";
    }

    public static CodeArrayResult ExportCodeArray(byte[] raw, string source, string outDir, string stem)
    {
        Need(raw != null, "Code member is null.");
        Need(!String.IsNullOrEmpty(outDir), "A code export folder is required.");
        Need(!String.IsNullOrEmpty(stem), "A code export stem is required.");
        EnsureDirectory(outDir);
        string sha;
        using (System.Security.Cryptography.SHA256 hasher = System.Security.Cryptography.SHA256.Create())
            sha = BitConverter.ToString(hasher.ComputeHash(raw)).Replace("-", "").ToLowerInvariant();
        string arrayName = "dqix_";
        foreach (char c in stem.ToLowerInvariant())
            arrayName += ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) ? c : '_';
        if (arrayName.Length == 5) arrayName += "member";
        StringBuilder text = new StringBuilder();
        text.Append("/* DQIX code export: lossless C byte array (not disassembly).\r\n");
        text.Append(" * Source resource: ").Append((source ?? "").Replace("*/", "* /")).Append("\r\n");
        text.Append(" * Stored byte count: ").Append(raw.Length.ToString(Inv)).Append("\r\n");
        text.Append(" * SHA-256: ").Append(sha).Append("\r\n");
        text.Append(" * Bytes are listed in stored order, 16 per line, as C hexadecimal constants.\r\n");
        text.Append(" */\r\n");
        if (raw.Length == 0)
            text.Append("/* Zero-length member: no bytes to encode. */\r\n");
        else
        {
            text.Append("static const unsigned char ").Append(arrayName).Append("[").Append(raw.Length.ToString(Inv)).Append("] = {\r\n");
            for (int i = 0; i < raw.Length; i += 16)
            {
                int end = Math.Min(i + 16, raw.Length);
                text.Append("    ");
                for (int j = i; j < end; j++)
                {
                    if (j > i) text.Append(' ');
                    text.Append("0x").Append(raw[j].ToString("x2", Inv));
                    if (j + 1 < raw.Length) text.Append(',');
                }
                text.Append("\r\n");
            }
            text.Append("};\r\n");
        }
        File.WriteAllText(Path.Combine(outDir, stem + ".c"), text.ToString(), new UTF8Encoding(false));
        CodeArrayResult result = new CodeArrayResult();
        result.Bytes = raw.Length;
        result.HexRows = (raw.Length + 15) / 16;
        result.Sha256 = sha;
        return result;
    }

    // 1 rom-region row is the standard 2,112-byte NDS banner: version/CRC16, 16-color BGR555
    // palette at 0x20, 32x32 4bpp icon at 0x40, and six 0x100-byte UTF-16LE title blocks at 0x240.
    // CRC16 is verified over 0x20..end against the stored value before any output is written.
    public sealed class BannerResult
    {
        public int Width = 32;
        public int Height = 32;
        public int Titles = 6;
        public int Crc16;
        public int IconBytes = 512;
    }

    public static BannerResult ExportBanner(byte[] raw, string source, string outDir, string stem)
    {
        Need(raw != null && raw.Length == 0x840, "NDS banner must be exactly 2,112 (0x840) bytes.");
        int version = raw[0] | (raw[1] << 8);
        Need(version == 1, "NDS banner version " + version.ToString(Inv) + " is not 1.");
        int storedCrc = raw[2] | (raw[3] << 8);
        int crc = 0xFFFF;
        for (int i = 0x20; i < raw.Length; i++)
        {
            crc ^= raw[i];
            for (int bit = 0; bit < 8; bit++) crc = ((crc & 1) != 0) ? ((crc >> 1) ^ 0xA001) : (crc >> 1);
        }
        crc &= 0xFFFF;
        Need(crc == storedCrc, "NDS banner CRC16 " + crc.ToString("x4", Inv) + " differs from stored " + storedCrc.ToString("x4", Inv) + ".");
        EnsureDirectory(outDir);
        Color[] colors = new Color[16];
        for (int i = 0; i < 16; i++)
        {
            int v = raw[0x20 + i * 2] | (raw[0x20 + i * 2 + 1] << 8);
            int r5 = v & 31, g5 = (v >> 5) & 31, b5 = (v >> 10) & 31;
            colors[i] = Color.FromArgb((r5 << 3) | (r5 >> 2), (g5 << 3) | (g5 >> 2), (b5 << 3) | (b5 >> 2));
        }
        string png = Path.Combine(outDir, stem + ".png");
        using (Bitmap icon = new Bitmap(32, 32, PixelFormat.Format24bppRgb))
        {
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    byte packed = raw[0x40 + y * 16 + (x >> 1)];
                    int index = (x & 1) == 0 ? (packed & 0x0F) : ((packed >> 4) & 0x0F);
                    icon.SetPixel(x, y, colors[index]);
                }
            }
            icon.Save(png, ImageFormat.Png);
        }
        StringBuilder titles = new StringBuilder();
        for (int t = 0; t < 6; t++)
        {
            int at = 0x240 + t * 0x100;
            int nul = 0;
            while (nul + 1 < 0x100 && (raw[at + nul] != 0 || raw[at + nul + 1] != 0)) nul += 2;
            for (int k = nul; k < 0x100; k++)
                Need(raw[at + k] == 0, "NDS banner title block " + t + " has non-zero bytes after its UTF-16 terminator.");
            string title = Encoding.Unicode.GetString(raw, at, nul);
            title = title.Replace("\r", "\\r").Replace("\n", "\\n");
            titles.Append("title_").Append(t.ToString(Inv)).Append('=').Append(title).Append("\r\n");
        }
        File.WriteAllText(Path.Combine(outDir, stem + ".txt"), titles.ToString(), new UTF8Encoding(false));
        BannerResult result = new BannerResult();
        result.Crc16 = crc;
        return result;
    }

    static int TdataSection(string source)
    {
        string path = (source ?? "").Replace('\\', '/');
        int bang = path.LastIndexOf('!');
        string leaf = bang < 0 ? path : path.Substring(bang + 1);
        int dot = leaf.LastIndexOf('.');
        string stem = dot < 0 ? leaf : leaf.Substring(0, dot);
        int section;
        if (!Int32.TryParse(stem, NumberStyles.None, Inv, out section) || section < 0 || section > 16)
            throw new InvalidDataException("tdata member name is not a 0000..0016 section: " + leaf);
        return section;
    }

    static string HexOf(byte[] raw, int at, int length)
    {
        Need(raw != null && at >= 0 && length >= 0 && at + length <= raw.Length, "Hex slice is outside the member.");
        StringBuilder hex = new StringBuilder(length * 2);
        for (int i = 0; i < length; i++) hex.Append(raw[at + i].ToString("x2", Inv));
        return hex.ToString();
    }

    // 85 tdata rows are 17 CountOffset sections in five language packages. Eleven fixed-record
    // sections (0-3,5-7,9,10,12, plus 8 with stride 28) close exactly as u16 count + equal records.
    // Text sections 4,11,13,16 use the proved tdata layout: u16 count, then u8 raw (or five u16
    // raw fields in section 16) followed by text tokens (u16 kind=8, u16 length, bytes).
    // Sections 14 and 15 have no proved layout and keep an exact named refusal. Fixed-record CSVs
    // keep raw record hex only; no field name or semantic is guessed.
    public sealed class TdataResult
    {
        public int Section;
        public string Shape = "";
        public int Count;
        public int RecordSize;
        public int TextFields;
        public int Bytes;
    }

    public static TdataResult ExportTdata(byte[] raw, string source, string outDir, string stem)
    {
        Need(raw != null && raw.Length >= 2, "tdata section is shorter than its u16 count.");
        int section = TdataSection(source);
        if (section == 14 || section == 15)
            throw new InvalidDataException("refused: tdata section " + section + " (" + raw.Length.ToString(Inv) + " bytes) has no proved record layout.");
        int count = U16At(raw, 0);
        int recordSize = -1;
        switch (section)
        {
            case 0: recordSize = 4; break;
            case 1: recordSize = 4; break;
            case 2: recordSize = 2; break;
            case 3: recordSize = 4; break;
            case 5: recordSize = 4; break;
            case 6: recordSize = 3; break;
            case 7: recordSize = 4; break;
            case 8: recordSize = 28; break;
            case 9: recordSize = 3; break;
            case 10: recordSize = 4; break;
            case 12: recordSize = 4; break;
        }
        EnsureDirectory(outDir);
        StringBuilder csv = new StringBuilder();
        StringBuilder json = new StringBuilder();
        TdataResult result = new TdataResult();
        result.Section = section;
        result.Count = count;
        result.Bytes = raw.Length;
        if (recordSize >= 0)
        {
            Need((long)2 + (long)count * recordSize == raw.Length,
                "tdata section " + section + ": u16 count " + count + " x stride " + recordSize + " does not close " + raw.Length + " bytes.");
            csv.Append("record_index,offset,record_hex\r\n");
            json.Append("{\"Kind\":\"dqix-tdata-fixed-records\",\"Source\":").Append(JsonText(source))
                .Append(",\"Section\":").Append(section.ToString(Inv))
                .Append(",\"Count\":").Append(count.ToString(Inv))
                .Append(",\"RecordSize\":").Append(recordSize.ToString(Inv))
                .Append(",\"Records\":[");
            for (int i = 0; i < count; i++)
            {
                int offset = 2 + i * recordSize;
                string recordHex = HexOf(raw, offset, recordSize);
                csv.Append(i.ToString(Inv)).Append(',').Append(offset.ToString(Inv)).Append(',').Append(recordHex).Append("\r\n");
                if (i > 0) json.Append(',');
                json.Append("{\"index\":").Append(i.ToString(Inv)).Append(",\"offset\":").Append(offset.ToString(Inv))
                    .Append(",\"hex\":").Append(JsonText(recordHex)).Append('}');
            }
            json.Append("]}");
            result.Shape = "fixed";
            result.RecordSize = recordSize;
        }
        else
        {
            int textsPer = (section == 4 || section == 13) ? 1 : section == 11 ? 5 : section == 16 ? 2 : -1;
            Need(textsPer > 0, "tdata section " + section + " is not a proved fixed or text layout.");
            int prefix = section == 16 ? 10 : 1;
            csv.Append("record_index,raw_prefix_hex");
            for (int t = 0; t < textsPer; t++) csv.Append(",text_").Append(t.ToString(Inv));
            csv.Append("\r\n");
            json.Append("{\"Kind\":\"dqix-tdata-text-records\",\"Source\":").Append(JsonText(source))
                .Append(",\"Section\":").Append(section.ToString(Inv))
                .Append(",\"Count\":").Append(count.ToString(Inv))
                .Append(",\"TextFields\":").Append(textsPer.ToString(Inv))
                .Append(",\"Records\":[");
            int pos = 2;
            for (int i = 0; i < count; i++)
            {
                Need(pos + prefix <= raw.Length, "tdata section " + section + " record " + i + " prefix is truncated.");
                string prefixHex = HexOf(raw, pos, prefix);
                pos += prefix;
                csv.Append(i.ToString(Inv)).Append(',').Append(prefixHex);
                if (i > 0) json.Append(',');
                json.Append("{\"index\":").Append(i.ToString(Inv)).Append(",\"raw_prefix_hex\":").Append(JsonText(prefixHex)).Append(",\"texts\":[");
                for (int t = 0; t < textsPer; t++)
                {
                    Need(pos + 4 <= raw.Length, "tdata section " + section + " text token header is truncated.");
                    int kind = U16At(raw, pos);
                    int length = U16At(raw, pos + 2);
                    pos += 4;
                    Need(kind == 8, "tdata section " + section + ": text token kind " + kind + " is not 8.");
                    Need(pos + length <= raw.Length, "tdata section " + section + ": text bytes are truncated.");
                    for (int k = 0; k < length; k++)
                        Need(raw[pos + k] < 0x80, "refused: tdata section " + section + " text contains non-ASCII byte at " + (pos + k) + "; no ASCII roundtrip proved for this package.");
                    string value = Encoding.ASCII.GetString(raw, pos, length);
                    pos += length;
                    if (t > 0) json.Append(',');
                    json.Append(JsonText(value));
                    csv.Append(',').Append(CsvCell(value));
                }
                json.Append("]}");
                csv.Append("\r\n");
            }
            Need(pos == raw.Length, "tdata section " + section + ": parser ended at " + pos + " of " + raw.Length + " bytes.");
            json.Append("]}");
            result.Shape = "text";
            result.RecordSize = prefix;
            result.TextFields = textsPer;
            result.Bytes = raw.Length;
        }
        File.WriteAllText(Path.Combine(outDir, stem + ".csv"), csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, stem + ".json"), json.ToString(), new UTF8Encoding(false));
        return result;
    }

    static string HashFile(string path)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }

    // Shared production export dispatch. One classifier chooses the converter for a row and both the
    // single-row and the batch GUI export call it, so they can never disagree about a format. It
    // calls the existing converter above or the existing product reader; it does not duplicate a
    // decoder. A route is offered only where a converted output was proved. All other rows keep
    // their existing exports and are refused here with a named reason.
    public sealed class DqixExportRoute
    {
        public string Family = "";
        public string Format = "";
        public string Converter = "";
        public string OutputKind = "";
        public string Description = "";
        public bool Supported;
        public string Reason = "";
    }

    public sealed class DqixConvertedExportResult
    {
        public string Status = "refused";
        public string ResourceId = "";
        public string OriginalPath = "";
        public string Family = "";
        public string Format = "";
        public string Converter = "";
        public string OutputKind = "";
        public string Folder = "";
        public string SourceSHA256 = "";
        public string Message = "";
        public List<string> Files = new List<string>();
    }

    public sealed class DqixConvertedBatchResult
    {
        public string Destination = "";
        public int Total;
        public int Written;
        public int Refused;
        public int Failed;
        public bool Cancelled;
        public List<DqixConvertedExportResult> Rows = new List<DqixConvertedExportResult>();
        public List<string> Failures = new List<string>();
        public string ManifestPath = "";
        public string Summary
        {
            get
            {
                string text = "converted export: " + Written.ToString(Inv) + " written, " + Refused.ToString(Inv) + " refused, " + Failed.ToString(Inv) + " failed"
                    + (Cancelled ? ", cancelled" : ", complete") + "; " + Failures.Count.ToString(Inv) + " failure message(s).";
                return text;
            }
        }
    }

    static string QuoteJson(string value)
    {
        if (value == null) return "null";
        return JsonText(value);
    }

    static string Sha256Hex(byte[] bytes)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes ?? new byte[0])).Replace("-", "").ToLowerInvariant();
    }

    static volatile string toolCommit;

    // The commit the running build came from. A published exe carries it in ProductVersion
    // (0.8.0+<sha> / 1.0.0+<sha>); a source-tree PowerShell helper compile has no commit stamp, so
    // it records "source-tree" instead of inventing one. provenance.json stores this value.
    public static string ToolCommit()
    {
        string cached = toolCommit;
        if (cached != null) return cached;
        string commit = "";
        try
        {
            object[] found = typeof(DqixCovGapExports).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
            if (found != null && found.Length > 0)
            {
                string info = ((System.Reflection.AssemblyInformationalVersionAttribute)found[0]).InformationalVersion ?? "";
                int plus = info.IndexOf('+');
                commit = (plus >= 0 ? info.Substring(plus + 1) : info).Trim();
            }
        }
        catch (Exception) { commit = ""; }
        if (String.IsNullOrEmpty(commit)) commit = "source-tree";
        toolCommit = commit;
        return commit;
    }

    // The tdata CountOffset .bin section name is the 0000..0016 leaf under tdata_<lang>.pac.
    static int TdataSectionOf(string filename, string originalPath)
    {
        string leaf = Leaf(String.IsNullOrEmpty(filename) ? originalPath : filename).ToLowerInvariant();
        string path = (originalPath ?? "").Replace('\\', '/').ToLowerInvariant();
        if (!path.Contains("tdata.gp2!tdata_") || !path.Contains(".pac!")) return -1;
        if (!path.EndsWith(".bin", StringComparison.Ordinal) || leaf.Length != 8) return -1;
        string stem = leaf.Substring(0, 4);
        int section;
        if (!Int32.TryParse(stem, NumberStyles.None, Inv, out section) || section < 0 || section > 16) return -1;
        return section;
    }

    public static DqixExportRoute ResolveExportRoute(string category, string format, string originalFilename, string originalPath)
    {
        string family = (category ?? "").Trim().ToLowerInvariant();
        string fmt = (format ?? "").Trim().ToUpperInvariant();
        string leafName = String.IsNullOrEmpty(originalFilename) ? Leaf(originalPath) : originalFilename;
        string ext = ExtensionOf(leafName);
        DqixExportRoute route = new DqixExportRoute();
        route.Family = family; route.Format = fmt;
        route.Supported = false;
        route.Reason = "No confirmed converted export route for family \"" + family + "\" and format \"" + fmt + "\".";
        if (family == "unknown")
        {
            int section = TdataSectionOf(originalFilename, originalPath);
            if (section >= 0)
            {
                route.Converter = "tdata-section"; route.OutputKind = "csv+json";
                route.Description = "tdata section " + section.ToString(Inv) + " record table (CSV + JSON)";
                if (section == 14 || section == 15)
                {
                    route.Reason = "refused: tdata section " + section.ToString(Inv) + " has no proved record layout.";
                    return route;
                }
                route.Supported = true; route.Reason = "";
            }
            return route;
        }
        switch (family)
        {
            case "text":
                if (ext == ".dat")
                {
                    route.Converter = "text-table"; route.OutputKind = "csv+json+txt";
                    route.Description = "text table, LZ10-aware (CSV + JSON + TXT)"; route.Supported = true; route.Reason = "";
                }
                else if (ext == ".nat")
                {
                    route.Converter = "nat-string"; route.OutputKind = "csv+json+txt";
                    route.Description = "NAT string bank (CSV + JSON + TXT)"; route.Supported = true; route.Reason = "";
                }
                else if (ext == ".mes")
                {
                    route.Converter = "mes-sheet"; route.OutputKind = "png+json";
                    route.Description = "MES glyph occupancy sheet + metrics (PNG + JSON)"; route.Supported = true; route.Reason = "";
                }
                else route.Reason = "No confirmed converted export route for text member \"" + leafName + "\" (only .dat, .nat and .mes are proved).";
                break;
            case "animation":
                if (fmt == "BTA0" || fmt == "BCA0" || fmt == "BMA0" || fmt == "BTP0"
                    || ext == ".bta" || ext == ".bca" || ext == ".bma" || ext == ".btp")
                {
                    route.Converter = "animation-clip"; route.OutputKind = "json";
                    route.Description = "animation clip, LZ10-aware with map BTA0 decoder (JSON)"; route.Supported = true; route.Reason = "";
                }
                else route.Reason = "No confirmed converted export route for animation format \"" + fmt + "\".";
                break;
            case "texture-member":
                if (fmt == "BCFG" || ext == ".bcfg")
                {
                    route.Converter = "bcfg-clips"; route.OutputKind = "csv+json";
                    route.Description = "BCFG clip list, LZ10-aware (CSV + JSON)"; route.Supported = true; route.Reason = "";
                }
                else if (fmt == "BNSC" || ext == ".bnsc")
                {
                    route.Converter = "bnsc-screen"; route.OutputKind = "png";
                    route.Description = "BNSC screen with strict tile-fit pairing (PNG)"; route.Supported = true; route.Reason = "";
                }
                else if (fmt == "BNCG" || ext == ".bncg")
                {
                    route.Converter = "bncg-tile"; route.OutputKind = "png";
                    route.Description = "BNCG tile sheet with screen-proved palette banks (PNG)"; route.Supported = true; route.Reason = "";
                }
                else if (fmt == "NCGR" || ext == ".ncgr")
                {
                    route.Converter = "ncgr-cells"; route.OutputKind = "png (one per NCER cell)";
                    route.Description = "NCGR OBJ cells through NCER OAM records (PNG files)"; route.Supported = true; route.Reason = "";
                }
                else if (fmt == "BNCL" || ext == ".bncl" || fmt == "NCLR" || ext == ".nclr")
                {
                    route.Converter = "palette-swatch"; route.OutputKind = "json+png";
                    route.Description = "BNCL/NCLR palette (editable JSON palette + PNG swatch)"; route.Supported = true; route.Reason = "";
                }
                else route.Reason = "No confirmed converted export route for texture-member format \"" + fmt + "\"; existing PNG/clip exports stay available.";
                break;
            case "data-table":
                if (fmt == "NAT" || ext == ".nat")
                {
                    route.Converter = "nat-table"; route.OutputKind = "csv+json";
                    route.Description = "NAT data table through DqixNatPreview (CSV + JSON)"; route.Supported = true; route.Reason = "";
                }
                else route.Reason = "No confirmed converted export route for data-table format \"" + fmt + "\".";
                break;
            case "screen-layer":
                route.Converter = "screen-layer"; route.OutputKind = "csv+json+txt";
                route.Description = "LI5 screen-layer table (CSV + JSON + TXT)"; route.Supported = true; route.Reason = "";
                break;
            case "code":
                route.Converter = "code-array"; route.OutputKind = "c";
                route.Description = "lossless C byte array, not disassembly (.c)"; route.Supported = true; route.Reason = "";
                break;
            case "rom-region":
                if (fmt == "BANNER" || Leaf(leafName).Equals("banner", StringComparison.OrdinalIgnoreCase))
                {
                    route.Converter = "nds-banner"; route.OutputKind = "png+txt";
                    route.Description = "NDS banner icon + six titles (PNG + TXT)"; route.Supported = true; route.Reason = "";
                }
                else route.Reason = "No confirmed converted export route for rom-region \"" + fmt + "\".";
                break;
            default:
                break;
        }
        return route;
    }

    static void RunRouteConverter(DqixExportRoute route, byte[] bytes, string sourceName, IEnumerable<DqixTextureMemberSource> siblings, string folder)
    {
        switch (route.Converter)
        {
            case "text-table": ExportText(bytes, sourceName, folder, "table"); break;
            case "nat-string": ExportNatString(bytes, sourceName, folder, "nat"); break;
            case "mes-sheet": ExportMes(bytes, sourceName, folder, "mes"); break;
            case "animation-clip": ExportAnimation(bytes, sourceName, folder, "clip"); break;
            case "bcfg-clips": ExportBcfg(bytes, sourceName, folder, "bcfg"); break;
            case "palette-swatch": ExportPalette(bytes, sourceName, folder); break;
            case "bnsc-screen":
                {
                    TextureResult result; string reason;
                    if (!TryExportScreen(bytes, sourceName, siblings, Path.Combine(folder, "screen.png"), out result, out reason))
                        throw new InvalidDataException("BNSC screen export refused: " + reason);
                    break;
                }
            case "bncg-tile":
                {
                    TextureResult result; string reason;
                    if (!TryExportTile(bytes, sourceName, siblings, Path.Combine(folder, "tiles.png"), out result, out reason))
                        throw new InvalidDataException("BNCG tile export refused: " + reason);
                    break;
                }
            case "ncgr-cells":
                {
                    NcgrCellResult result; string reason;
                    if (!TryExportNcgr(bytes, sourceName, siblings, folder, out result, out reason))
                        throw new InvalidDataException("NCGR OBJ cell export refused: " + reason);
                    break;
                }
            case "nat-table":
                {
                    DqixNatPreview table = DqixNatPreview.Read(bytes, sourceName);
                    if (table.Status != "ok") throw new InvalidDataException("NAT data table refused: " + table.Reason);
                    table.ExportCsvTo(Path.Combine(folder, "table.csv"));
                    table.ExportJsonTo(Path.Combine(folder, "table.json"));
                    break;
                }
            case "screen-layer": ExportScreenLayer(bytes, sourceName, folder, "screen-layer"); break;
            case "code-array": ExportCodeArray(bytes, sourceName, folder, "member"); break;
            case "nds-banner": ExportBanner(bytes, sourceName, folder, "banner"); break;
            case "tdata-section": ExportTdata(bytes, sourceName, folder, "section"); break;
            default: throw new InvalidDataException(route.Reason.Length > 0 ? route.Reason : "No converter is bound to route \"" + route.Converter + "\".");
        }
    }

    static void DeletePartial(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // Removes only paths this export operation owns: its staging folder, the empty destination
    // folder it created, and empty parent folders it created. A chosen folder stays in place.
    static void CleanupFailedSingleExport(string partial, string folder, bool destinationExisted, List<string> createdParents)
    {
        if (partial != null) DeletePartial(partial);
        if (!destinationExisted && !String.IsNullOrEmpty(folder))
        {
            try { if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        if (createdParents == null) return;
        foreach (string created in createdParents)
        {
            try { if (Directory.Exists(created) && Directory.GetFileSystemEntries(created).Length == 0) Directory.Delete(created); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // Test seam: runs immediately before a completed export is published into its destination.
    // A test can throw here to prove the destination ownership rule before any move happens.
    public static Action<string> PublishBeforeMoveHook;

    // Publishes the completed entries into an existing empty folder the user chose. The folder
    // itself stays in place. If a move fails, only the entries this operation already moved are
    // removed, so the user's original empty folder is left empty and intact.
    static void PublishIntoExistingEmptyFolder(string partial, string folder)
    {
        List<string> moved = new List<string>();
        try
        {
            foreach (string entry in Directory.GetFileSystemEntries(partial))
            {
                string name = Path.GetFileName(entry);
                string target = Path.Combine(folder, name);
                if (File.Exists(target) || Directory.Exists(target))
                    throw new IOException("Export refused: destination already holds " + name + ".");
                if (Directory.Exists(entry)) Directory.Move(entry, target); else File.Move(entry, target);
                moved.Add(target);
            }
        }
        catch
        {
            for (int i = moved.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (Directory.Exists(moved[i])) Directory.Delete(moved[i], true);
                    else if (File.Exists(moved[i])) File.Delete(moved[i]);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    // Convert one row into a new or empty destination folder. The conversion runs in a private
    // partial folder inside it; only a complete result (converter files + provenance.json) is moved
    // into the destination. A refusal, failure or cancel removes the partial folder and leaves no
    // file that could look like a completed export.
    public static DqixConvertedExportResult ExportConvertedRow(
        string resourceId, string originalPath, string category, string format, string originalFilename,
        byte[] bytes, IEnumerable<DqixTextureMemberSource> siblings, string destinationFolder,
        System.Threading.CancellationToken token, string recordedSourceSHA256 = null)
    {
        DqixExportRoute route = ResolveExportRoute(category, format, originalFilename, originalPath);
        DqixConvertedExportResult result = new DqixConvertedExportResult();
        result.ResourceId = resourceId ?? ""; result.OriginalPath = originalPath ?? "";
        result.Family = route.Family; result.Format = route.Format; result.Converter = route.Converter; result.OutputKind = route.OutputKind;
        result.Folder = destinationFolder ?? "";
        // Always hash the exact input bytes this converter receives. A recorded inventory digest is
        // only an expectation: it is compared with the computed value and never copied into
        // provenance. The raw input hash is SourceSHA256; each decoded output file is hashed in
        // Files[].SHA256, so a converter that decodes bytes stores explicit raw and decoded hashes.
        string computedSourceSHA256 = Sha256Hex(bytes);
        result.SourceSHA256 = computedSourceSHA256;
        if (!route.Supported)
        {
            result.Status = "refused"; result.Message = route.Reason;
            return result;
        }
        if (!String.IsNullOrEmpty(recordedSourceSHA256)
            && !String.Equals(recordedSourceSHA256.Trim(), computedSourceSHA256, StringComparison.OrdinalIgnoreCase))
        {
            result.Status = "refused";
            result.Message = "Export refused: SHA-256 hash mismatch for " + (resourceId ?? "")
                + "; inventory expects " + recordedSourceSHA256.Trim().ToLowerInvariant()
                + " but the input bytes hash is " + computedSourceSHA256 + ".";
            return result;
        }
        string partial = null;
        string folder = null;
        bool destinationExisted = false;
        bool moved = false;
        List<string> createdParents = new List<string>();
        try
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(destinationFolder)) throw new ArgumentException("A destination folder is required.");
            DqixExportRules.RequireNewFolder(destinationFolder);
            folder = Path.GetFullPath(destinationFolder).TrimEnd('\\', '/');
            result.Folder = folder;
            string parent = Path.GetDirectoryName(folder);
            if (String.IsNullOrEmpty(parent)) throw new InvalidDataException("The destination folder has no parent folder: " + folder);
            string cursor = parent;
            while (!String.IsNullOrEmpty(cursor) && !Directory.Exists(cursor)) { createdParents.Add(cursor); cursor = Path.GetDirectoryName(cursor); }
            if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);
            destinationExisted = Directory.Exists(folder);
            if (!destinationExisted) Directory.CreateDirectory(folder);
            partial = Path.Combine(parent, Path.GetFileName(folder) + ".dqix-partial-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            Directory.CreateDirectory(partial);
            string sourceName = String.IsNullOrEmpty(originalPath) ? (originalFilename ?? "") : originalPath;
            RunRouteConverter(route, bytes, sourceName, siblings, partial);
            token.ThrowIfCancellationRequested();
            string[] produced = Directory.GetFiles(partial, "*", SearchOption.AllDirectories);
            if (produced.Length == 0) throw new InvalidDataException("Converter produced no output files.");
            Array.Sort(produced, StringComparer.OrdinalIgnoreCase);
            string outputPath = folder.Replace('\\', '/');
            string commit = ToolCommit();
            StringBuilder provenance = new StringBuilder();
            provenance.Append("{\r\n  \"Kind\": \"dqix-converted-export\",\r\n  \"ResourceId\": ").Append(QuoteJson(resourceId))
                .Append(",\r\n  \"OriginalPath\": ").Append(QuoteJson(originalPath))
                .Append(",\r\n  \"Family\": ").Append(QuoteJson(route.Family))
                .Append(",\r\n  \"Format\": ").Append(QuoteJson(route.Format))
                .Append(",\r\n  \"Converter\": ").Append(QuoteJson(route.Converter))
                .Append(",\r\n  \"OutputKind\": ").Append(QuoteJson(route.OutputKind))
                .Append(",\r\n  \"SourceSHA256\": ").Append(QuoteJson(result.SourceSHA256))
                .Append(",\r\n  \"Commit\": ").Append(QuoteJson(commit))
                .Append(",\r\n  \"OutputPath\": ").Append(QuoteJson(outputPath))
                .Append(",\r\n  \"Files\": [");
            for (int i = 0; i < produced.Length; i++)
            {
                string relative = produced[i].Substring(partial.Length).TrimStart('\\', '/');
                string relativeSlash = relative.Replace('\\', '/');
                provenance.Append(i > 0 ? ",\r\n" : "\r\n    {").Append(i > 0 ? "{" : "")
                    .Append("\"Name\": ").Append(QuoteJson(relativeSlash))
                    .Append(", \"Path\": ").Append(QuoteJson(outputPath + "/" + relativeSlash))
                    .Append(", \"Bytes\": ").Append(new FileInfo(produced[i]).Length.ToString(Inv))
                    .Append(", \"SHA256\": ").Append(QuoteJson(HashFile(produced[i]))).Append("}");
                result.Files.Add(relative);
            }
            provenance.Append("\r\n  ]\r\n}\r\n");
            File.WriteAllText(Path.Combine(partial, "provenance.json"), provenance.ToString(), new UTF8Encoding(false));
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length != 0)
                throw new IOException("Export refused: destination already holds files.");
            Action<string> beforePublish = PublishBeforeMoveHook;
            if (beforePublish != null) beforePublish(folder);
            if (destinationExisted)
            {
                // The user chose this empty folder. Keep it in place and publish the completed
                // staging entries into it, rolling back only entries this operation moved.
                PublishIntoExistingEmptyFolder(partial, folder);
                DeletePartial(partial);
                moved = true; partial = null;
            }
            else
            {
                // This operation created the empty destination. Replace that owned empty folder
                // with the completed staging folder in one move.
                if (Directory.Exists(folder)) Directory.Delete(folder);
                Directory.Move(partial, folder);
                moved = true; partial = null;
            }
            result.Status = "pass";
            result.Message = route.Description + "; " + result.Files.Count.ToString(Inv) + " file(s); provenance.json written";
            return result;
        }
        catch (OperationCanceledException)
        {
            CleanupFailedSingleExport(partial, folder, destinationExisted, createdParents);
            result.Status = "cancelled"; result.Message = "Export cancelled; no partial output was left.";
            return result;
        }
        catch (Exception error)
        {
            CleanupFailedSingleExport(partial, folder, destinationExisted, createdParents);
            result.Status = "refused"; result.Message = error.Message;
            return result;
        }
    }
}