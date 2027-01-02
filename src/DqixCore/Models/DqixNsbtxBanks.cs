using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public sealed class DqixNsbtx
{
    public const int MaxBytes = 16777216;
    public string Source;
    public int Version, Size, TexOffset, SectionCount;

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static DqixNsbtx Read(byte[] bytes, string source)
    {
        // 734 texture banks sit inside an LZ10 wrapper. Unpack first, then read the BTX0 with the same
        // code a plain file uses; a wrapper that will not unpack keeps a named refusal.
        if (bytes != null && bytes.Length > 0 && bytes[0] == 0x10)
        {
            try { bytes = DqixLzDecompressor.Decompress(bytes); }
            catch (InvalidDataException error) { throw new InvalidDataException("Packed texture bank could not be unpacked: " + error.Message + " (" + source + ")."); }
        }
        Need(bytes != null && bytes.Length >= 0x14, "NSBTX is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "NSBTX size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        string stamp = Encoding.ASCII.GetString(bytes, 0, 4);
        Need(stamp == "BTX0", "Signature \"" + stamp + "\" is not BTX0.");
        int order = bytes[4] | bytes[5] << 8;
        Need(order == 0xFEFF, "NSBTX byte-order marker is " + order.ToString("X4") + ", expected FEFF.");
        DqixNsbtx texture = new DqixNsbtx();
        texture.Source = source;
        texture.Version = (bytes[6] | bytes[7] << 8);
        texture.Size = bytes[8] | bytes[9] << 8 | bytes[10] << 16 | bytes[11] << 24;
        Need(texture.Size >= 0x14 && texture.Size <= bytes.Length, "NSBTX declares " + texture.Size + " bytes inside a " + bytes.Length + "-byte file.");
        texture.SectionCount = bytes[0x0E] | bytes[0x0F] << 8;
        Need(texture.SectionCount > 0 && texture.SectionCount <= 16, "NSBTX declares " + texture.SectionCount + " sections.");
        texture.TexOffset = -1;
        for (int i = 0; i < texture.SectionCount; i++)
        {
            int at = 0x10 + i * 4;
            Need(at + 4 <= bytes.Length, "NSBTX section offset " + i + " is outside the file.");
            int offset = bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24;
            Need(offset >= 0 && offset <= bytes.Length - 8, "NSBTX section " + i + " at " + offset + " is outside the file.");
            if (Encoding.ASCII.GetString(bytes, offset, 4) == "TEX0" && texture.TexOffset < 0) texture.TexOffset = offset;
        }
        Need(texture.TexOffset >= 0, "NSBTX declares no TEX0 section.");
        return texture;
    }

    // Attaching appends this container's textures to the model and decodes them with the palettes
    // its own materials name, so the palette rule is the same one a BMD0's TEX0 uses.
    // Merge path: decode the sibling against the model's own materials, then take only the
    // textures the model does not already have. Existing texels keep their decoded RGBA, so a
    // palette index that referred to the model's own palettes is never re-read under a new list.
    public static int AttachMissing(byte[] bytes, DqixNsbmdModel model, string source)
    {
        Need(model != null, "A model is required to attach textures to.");
        DqixNsbtx texture = Read(bytes, source);
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        carrier.Materials.AddRange(model.Materials);
        DqixNsbmdReader.ReadTex0(bytes, texture.TexOffset, carrier, source);
        int added = 0;
        foreach (DqixNsbmdTexture candidate in carrier.Textures)
        {
            if (model.FindTexture(candidate.Name) != null) continue;
            candidate.Bank = source;
            if (String.IsNullOrEmpty(candidate.Provenance)) candidate.Provenance = "sibling bank " + Path.GetFileName(source == null ? "" : source);
            model.Textures.Add(candidate);
            added++;
        }
        foreach (int[] palette in carrier.Palettes) model.Palettes.Add(palette);
        foreach (string name in carrier.PaletteNames) model.PaletteNames.Add(name);
        return added;
    }

    // The name rule, exactly: attach only the textures the caller names, and only when the bank
    // carries that exact name and its texels decode. A bank can carry hundreds of other textures;
    // taking them all lets a material resolve against a name no rule chose, which is a guess.
    public static int AttachNames(byte[] bytes, DqixNsbmdModel model, string source, List<string> names)
    {
        return AttachNames(bytes, model, source, names, null, 0);
    }

    // provenance names the rule that chose this bank, so a report can tell a proved area-chain
    // binding from the unique-name fallback. stamp identifies the bank's bytes; 0 reads it from the
    // file when the source is a path.
    public static int AttachNames(byte[] bytes, DqixNsbmdModel model, string source, List<string> names, string provenance, long stamp)
    {
        Need(model != null, "A model is required to attach textures to.");
        Need(names != null && names.Count > 0, "At least one texture name is required.");
        long identity = stamp != 0 ? stamp : DqixNsbtxBankCache.StampOf(source);
        if (identity == 0) identity = bytes == null ? 0 : bytes.Length;
        DqixNsbtxBankCache.Parsed parsed = DqixNsbtxBankCache.ParsedFor(bytes, source, identity);
        // The palette a name is decoded with comes from this model's own material names, so the decoded
        // texels are keyed by that palette and two models with different palettes never share them.
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        carrier.Materials.AddRange(model.Materials);
        carrier.Palettes.AddRange(parsed.Palettes);
        carrier.PaletteNames.AddRange(parsed.PaletteNames);
        string label = String.IsNullOrEmpty(provenance) ? "bank " + Path.GetFileNameWithoutExtension(source == null ? "" : source) : provenance;
        int added = 0;
        foreach (string name in names)
        {
            DqixNsbmdTexture template = parsed.Find(name);
            if (template == null) continue;
            if (model.FindTexture(name) != null) continue;
            int paletteIndex = DqixNsbmdReader.PaletteFor(carrier, template);
            byte[] rgba = DqixNsbtxBankCache.Decode(parsed, template, paletteIndex);
            if (rgba == null) continue;
            model.Textures.Add(DqixNsbtxBankCache.Copy(template, rgba, paletteIndex, parsed.Palettes.Count, source, label));
            added++;
        }
        if (added == 0) return 0;
        foreach (int[] palette in parsed.Palettes) model.Palettes.Add(palette);
        foreach (string paletteName in parsed.PaletteNames) model.PaletteNames.Add(paletteName);
        return added;
    }

    public static int Attach(byte[] bytes, DqixNsbmdModel model, string source)
    {
        Need(model != null, "A model is required to attach textures to.");
        DqixNsbtx texture = Read(bytes, source);
        int before = model.Textures.Count;
        DqixNsbmdReader.ReadTex0(bytes, texture.TexOffset, model, source);
        for (int i = before; i < model.Textures.Count; i++)
        {
            model.Textures[i].Bank = source;
            if (String.IsNullOrEmpty(model.Textures[i].Provenance)) model.Textures[i].Provenance = "sibling bank " + Path.GetFileName(source == null ? "" : source);
        }
        return model.Textures.Count - before;
    }
}

/// Decoded texture tables, bounded and keyed by content identity. A census asks the same bank for the
// same names thousands of times, and every request used to unpack, parse and decode the whole bank
// again. The cache keeps a parsed bank (names, sizes, palettes, texels undecoded) and each texture
// decoded under the palette its model names, so a repeated (bank, name, palette) costs a copy and not
// a decode. Both tables are bounded, stamped by the bank's length and write time, and held under one
// lock so a preview can read while a census runs.
public static class DqixNsbtxBankCache
{
    public const int MaxParsed = 16;
    public const int MaxDecoded = 4096;
    public const long MaxDecodedBytes = 192L * 1024 * 1024;
    public const int MaxFiles = 64;
    public const long MaxFileBytes = 128L * 1024 * 1024;
    static readonly object Gate = new object();
    static readonly Dictionary<string, Parsed> parsedBanks = new Dictionary<string, Parsed>(StringComparer.Ordinal);
    static readonly LinkedList<string> parsedOrder = new LinkedList<string>();
    static readonly Dictionary<string, byte[]> decoded = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    static readonly LinkedList<string> decodedOrder = new LinkedList<string>();
    static readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    static readonly Dictionary<string, long> fileStamps = new Dictionary<string, long>(StringComparer.Ordinal);
    static readonly LinkedList<string> fileOrder = new LinkedList<string>();
    static long decodedBytes, fileBytes;
    public static int Hits, Misses, Evictions, FileHits, FileMisses, FileEvictions;
    // A measurement switch, so the cost of the cache can be compared with the plain decode on the same
    // tree. It never changes the result, only whether the entry is kept.
    public static readonly bool Disabled = Environment.GetEnvironmentVariable("DQIX_NO_BANK_CACHE") == "1";

    // One bank parsed but not decoded: the TEX0 dictionary of the bank, its palettes, and the bytes the
    // texels point into.
    public sealed class Parsed
    {
        public string Key, Source;
        public byte[] Bytes;
        public readonly List<DqixNsbmdTexture> Textures = new List<DqixNsbmdTexture>();
        public readonly List<int[]> Palettes = new List<int[]>();
        public readonly List<string> PaletteNames = new List<string>();
        public DqixNsbmdTexture Find(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            foreach (DqixNsbmdTexture texture in Textures)
                if (String.Equals(texture.Name, name, StringComparison.OrdinalIgnoreCase)) return texture;
            return null;
        }
    }

    // The identity of a bank file: length and write time. A path that does not exist (an area member) has
    // no stamp of its own, so its caller passes the archive's stamp instead.
    public static long StampOf(string path)
    {
        if (String.IsNullOrEmpty(path)) return 0;
        try
        {
            FileInfo info = new FileInfo(path);
            return info.Exists ? info.Length ^ info.LastWriteTimeUtc.Ticks : 0;
        }
        catch (IOException) { return 0; }
    }

    static byte[] Unwrap(byte[] bytes)
    {
        if (bytes != null && bytes.Length > 0 && bytes[0] == 0x10)
        {
            try { return DqixAssetContainers.DecodeLz10(bytes); }
            catch (InvalidDataException) { return null; }
        }
        return bytes;
    }

    public static Parsed ParsedFor(byte[] bytes, string source, long stamp)
    {
        string key = (source == null ? "" : source) + "|" + stamp.ToString(CultureInfo.InvariantCulture);
        lock (Gate)
        {
            Parsed cached;
            if (parsedBanks.TryGetValue(key, out cached))
            {
                parsedOrder.Remove(key); parsedOrder.AddLast(key);
                return cached;
            }
        }
        byte[] content = Unwrap(bytes);
        if (content == null) throw new InvalidDataException("Packed bank " + source + " could not be unpacked.");
        DqixNsbtx texture = DqixNsbtx.Read(content, source);
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        DqixNsbmdReader.ReadTex0(content, texture.TexOffset, carrier, source, false);
        Parsed parsed = new Parsed { Key = key, Source = source, Bytes = content };
        parsed.Textures.AddRange(carrier.Textures);
        parsed.Palettes.AddRange(carrier.Palettes);
        parsed.PaletteNames.AddRange(carrier.PaletteNames);
        if (!Disabled)
        {
            lock (Gate)
            {
                if (!parsedBanks.ContainsKey(key)) parsedOrder.AddLast(key);
                parsedBanks[key] = parsed;
                while (parsedOrder.Count > MaxParsed)
                {
                    string oldest = parsedOrder.First.Value;
                    parsedOrder.RemoveFirst();
                    parsedBanks.Remove(oldest);
                }
            }
        }
        return parsed;
    }

    // The texels of one name under one palette. The key is the bank, the name and the palette index, so
    // two models that ask for the same picture share the decode and two palettes never share it.
    public static byte[] Decode(Parsed parsed, DqixNsbmdTexture texture, int paletteIndex)
    {
        string key = parsed.Key + "|" + texture.Name + "#" + paletteIndex.ToString(CultureInfo.InvariantCulture);
        lock (Gate)
        {
            byte[] cached;
            if (decoded.TryGetValue(key, out cached)) { Hits++; decodedOrder.Remove(key); decodedOrder.AddLast(key); return cached; }
            Misses++;
        }
        byte[] rgba = DqixNsbmdReader.DecodeTexels(parsed.Bytes, texture, parsed.Palettes, 0, paletteIndex);
        if (rgba == null) return null;
        if (!Disabled)
        {
            lock (Gate)
            {
                if (!decoded.ContainsKey(key)) decodedOrder.AddLast(key);
                byte[] prior;
                if (decoded.TryGetValue(key, out prior) && prior != null) decodedBytes -= prior.Length;
                decoded[key] = rgba;
                decodedBytes += rgba.Length;
                while (decodedOrder.Count > 1 && (decoded.Count > MaxDecoded || decodedBytes > MaxDecodedBytes))
                {
                    string oldest = decodedOrder.First.Value;
                    decodedOrder.RemoveFirst();
                    byte[] removed;
                    if (decoded.TryGetValue(oldest, out removed)) { decodedBytes -= removed.Length; decoded.Remove(oldest); Evictions++; }
                }
            }
        }
        return rgba;
    }

    // A texture cloned for one model: the decoded texels are shared read-only, while the bank and the
    // rule that chose it belong to this model.
    public static DqixNsbmdTexture Copy(DqixNsbmdTexture texture, byte[] rgba, int paletteIndex, int paletteCount, string bank, string provenance)
    {
        DqixNsbmdTexture copy = new DqixNsbmdTexture();
        copy.Index = texture.Index; copy.Name = texture.Name; copy.Format = texture.Format;
        copy.Width = texture.Width; copy.Height = texture.Height; copy.DataOffset = texture.DataOffset;
        copy.Parameters = texture.Parameters; copy.OriginalWidth = texture.OriginalWidth; copy.OriginalHeight = texture.OriginalHeight;
        copy.Rgba = rgba; copy.PaletteIndex = paletteIndex; copy.PaletteCount = paletteCount;
        copy.Bank = bank; copy.Provenance = provenance;
        return copy;
    }

    // Raw bytes of a bank file, kept while its stamp matches. The unique-name rule used to read the
    // same bank once per model; a census asks it thousands of times.
    public static byte[] ReadAllBytes(string path)
    {
        if (String.IsNullOrEmpty(path)) return null;
        long stamp = StampOf(path);
        if (stamp == 0) return null;
        lock (Gate)
        {
            byte[] cached;
            long known;
            if (files.TryGetValue(path, out cached) && fileStamps.TryGetValue(path, out known) && known == stamp)
            {
                FileHits++;
                fileOrder.Remove(path); fileOrder.AddLast(path);
                return cached;
            }
        }
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (IOException) { return null; }
        lock (Gate)
        {
            FileMisses++;
            if (!files.ContainsKey(path)) fileOrder.AddLast(path);
            byte[] prior;
            if (files.TryGetValue(path, out prior) && prior != null) fileBytes -= prior.Length;
            files[path] = bytes; fileStamps[path] = stamp; fileBytes += bytes.Length;
            while (fileOrder.Count > 1 && (files.Count > MaxFiles || fileBytes > MaxFileBytes))
            {
                string oldest = fileOrder.First.Value;
                fileOrder.RemoveFirst();
                byte[] removed;
                if (files.TryGetValue(oldest, out removed)) { fileBytes -= removed.Length; files.Remove(oldest); fileStamps.Remove(oldest); FileEvictions++; }
            }
        }
        return bytes;
    }
}
// A model that names a texture it does not carry usually is not missing data: the texels sit in
// another NSBTX in the same prepared build. This index binds a name only when every bank that carries
// it holds byte-identical bank data, so the copies are one texture and no picture can be chosen
// wrongly. Two banks whose data differs is a refusal, never a pick. Measured on the USA retail build,
// 4,498 of 4,510 such models name only textures that some archive holds.
