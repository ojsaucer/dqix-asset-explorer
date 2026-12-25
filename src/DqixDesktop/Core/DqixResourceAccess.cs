using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Reader/extractor for the universal inventory's ResourceId form:
//   fat:<n>, region:<name>, gap:0x<start 8 hex>, each followed by zero or more !<member index>.
// All packages are read from the ROM as slices; metadata tables are bounded and member payloads
// stay lazy, so a bounded range read never materialises a whole package.
public static class DqixResourceAccess
{
    public const int MaxRangeBytes = 1048576;
    public const long MaxGpcDecodedBytes = 128L * 1024 * 1024;
    public const long MaxLzDecodedBytes = 16L * 1024 * 1024;
    public const int MaxPacEntries = 100000;
    public const int MaxCountOffsetEntries = 1000000;

    internal static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static DqixResourceSession Open(string romPath)
    {
        return new DqixResourceSession(romPath);
    }

    public static long Size(string romPath, string resourceId)
    {
        using (DqixResourceSession session = Open(romPath)) return session.Size(resourceId);
    }

    public static byte[] ReadRange(string romPath, string resourceId, long offset, int length)
    {
        using (DqixResourceSession session = Open(romPath)) return session.ReadRange(resourceId, offset, length);
    }

    public static string ReadHexRange(string romPath, string resourceId, long offset, int length)
    {
        using (DqixResourceSession session = Open(romPath)) return session.ReadHexRange(resourceId, offset, length);
    }

    public static string Extract(string romPath, string resourceId, string destinationPath)
    {
        return Extract(romPath, resourceId, destinationPath, "");
    }

    public static string Extract(string romPath, string resourceId, string destinationPath, string preparedWorkspaceRoot)
    {
        using (DqixResourceSession session = Open(romPath))
            return session.Extract(resourceId, destinationPath, preparedWorkspaceRoot);
    }

    internal static int U16(byte[] b, int p)
    {
        return b[p] | b[p + 1] << 8;
    }

    internal static long U32(byte[] b, int p)
    {
        return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    internal static string Hex(byte[] bytes)
    {
        StringBuilder text = new StringBuilder(bytes.Length * 2);
        foreach (byte value in bytes) text.Append(value.ToString("x2", Inv));
        return text.ToString();
    }
}

public sealed class DqixResourceSession : IDisposable
{
    readonly FileStream romStream;
    readonly string romFullPath;
    readonly DqixResSource romSource;
    readonly DqixResRomLayout layout;
    readonly Dictionary<string, DqixResContainer> containerCache = new Dictionary<string, DqixResContainer>(StringComparer.Ordinal);
    readonly Queue<string> containerOrder = new Queue<string>();
    bool disposed;

    internal DqixResourceSession(string romPath)
    {
        if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.", "romPath");
        if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath, romPath);
        romFullPath = Path.GetFullPath(romPath);
        romStream = new FileStream(romPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.RandomAccess);
        romSource = new DqixResFileSource(romStream, 0, romStream.Length);
        layout = new DqixResRomLayout(romSource);
    }

    public long Size(string resourceId)
    {
        CheckDisposed();
        return Resolve(resourceId).Length;
    }

    public byte[] ReadRange(string resourceId, long offset, int length)
    {
        CheckDisposed();
        DqixResSource source = Resolve(resourceId);
        long size = source.Length;
        if (offset < 0) throw new ArgumentOutOfRangeException("offset", "Offset must not be negative.");
        if (offset > size) throw new ArgumentOutOfRangeException("offset", "Offset is past the end of the resource.");
        long remaining = size - offset;
        if (length < 0) throw new ArgumentOutOfRangeException("length", "Length must not be negative.");
        if (length > DqixResourceAccess.MaxRangeBytes)
            throw new ArgumentOutOfRangeException("length", "Range read exceeds the per-call cap of " + DqixResourceAccess.MaxRangeBytes + " bytes.");
        long wanted = length == 0 ? Math.Min((long)DqixResourceAccess.MaxRangeBytes, remaining) : Math.Min((long)length, remaining);
        if (wanted == 0) return new byte[0];
        byte[] buffer = new byte[(int)wanted];
        source.ReadExact(offset, buffer, 0, buffer.Length);
        return buffer;
    }

    public string ReadHexRange(string resourceId, long offset, int length)
    {
        byte[] bytes = ReadRange(resourceId, offset, length);
        if (bytes.Length == 0) return "(empty file)";
        StringBuilder text = new StringBuilder();
        for (int cursor = 0; cursor < bytes.Length; cursor += 16)
        {
            if (text.Length > 0) text.Append("\r\n");
            text.Append((offset + cursor).ToString("X8", DqixResourceAccess.Inv));
            text.Append("  ");
            int count = Math.Min(16, bytes.Length - cursor);
            for (int index = 0; index < 16; index++)
            {
                if (index < count) text.Append(bytes[cursor + index].ToString("X2", DqixResourceAccess.Inv));
                else text.Append("  ");
                if (index < 15) text.Append(' ');
            }
            text.Append("  |");
            for (int index = 0; index < count; index++)
            {
                byte value = bytes[cursor + index];
                text.Append(value >= 32 && value < 127 ? (char)value : '.');
            }
            text.Append('|');
        }
        return text.ToString();
    }

    public string Extract(string resourceId, string destinationPath, string preparedWorkspaceRoot)
    {
        CheckDisposed();
        DqixResSource source = Resolve(resourceId);
        if (String.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("A destination file is required.", "destinationPath");
        string destination = DqixExportRules.RequireNewFile(destinationPath, "resource export file name");
        // The ROM folder and every folder above it are read-only. This check uses the ROM this
        // session actually holds, so it holds even when startup registration never named that ROM.
        string romFolder = Path.GetDirectoryName(romFullPath);
        string destinationFolder = Path.GetDirectoryName(destination);
        if (!String.IsNullOrEmpty(romFolder) && !String.IsNullOrEmpty(destinationFolder))
        {
            string trimmedRomFolder = romFolder.TrimEnd('\\', '/');
            string root = Path.GetPathRoot(romFullPath);
            bool romAtDriveRoot = !String.IsNullOrEmpty(root) && String.Equals(trimmedRomFolder, root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            bool destinationAtOrAboveRom = DqixExportRules.IsAtOrUnder(trimmedRomFolder, destinationFolder);
            bool destinationInsideRom = !romAtDriveRoot && DqixExportRules.IsAtOrUnder(destinationFolder, trimmedRomFolder);
            if (String.Equals(destination, romFullPath, StringComparison.OrdinalIgnoreCase) || destinationAtOrAboveRom || destinationInsideRom)
                throw new IOException("Export refused: the resource export file \"" + destination + "\" is in the ROM folder \"" + romFolder +
                    "\" or a parent folder of the ROM folder (a protected location). The ROM folder and the folders above it are read-only; choose a destination outside them.");
        }
        if (!String.IsNullOrWhiteSpace(preparedWorkspaceRoot))
        {
            string workspace = Path.GetFullPath(preparedWorkspaceRoot).TrimEnd('\\', '/');
            if (IsInside(destination, workspace))
                throw new IOException("Export refused: the resource export file \"" + destination + "\" is inside a protected location \"" + workspace + "\". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.");
        }
        return WriteExtracted(source, destination);
    }

    // Writes a transient panel copy into the exact workspace stage folder created for it. This is
    // application state under <workspace>\Staging\members\<guid>, not a user export destination, so
    // the workspace source protection above stays in force and the stage rule admits only a new file
    // inside that one fresh folder.
    public string ExtractStaged(string resourceId, string destinationPath, string preparedWorkspaceRoot, string stageFolder)
    {
        CheckDisposed();
        DqixResSource source = Resolve(resourceId);
        string destination = DqixExportRules.RequireNewStageFile(destinationPath, stageFolder, preparedWorkspaceRoot, "staged member file name");
        return WriteExtracted(source, destination);
    }

    string WriteExtracted(DqixResSource source, string destination)
    {
        string directory = Path.GetDirectoryName(destination);
        if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        string hash;
        using (SHA256 sha = SHA256.Create())
        {
            byte[] buffer = new byte[65536];
            long done = 0;
            FileStream output = null;
            try
            {
                output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536);
                while (done < source.Length)
                {
                    int chunk = (int)Math.Min(buffer.Length, source.Length - done);
                    int got = source.ReadAt(done, buffer, 0, chunk);
                    if (got <= 0) throw new EndOfStreamException("Unexpected end of resource bytes.");
                    sha.TransformBlock(buffer, 0, got, null, 0);
                    output.Write(buffer, 0, got);
                    done += got;
                }
                output.Flush();
                output.Dispose();
                output = null;
            }
            catch
            {
                if (output != null) { try { output.Dispose(); } catch (IOException) { } }
                try { if (File.Exists(destination)) File.Delete(destination); } catch (IOException) { }
                throw;
            }
            source.Finish();
            sha.TransformFinalBlock(buffer, 0, 0);
            hash = DqixResourceAccess.Hex(sha.Hash);
        }
        return hash;
    }

    static bool IsInside(string full, string root)
    {
        return String.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            || (full.Length > root.Length && full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
            || (full.Length > root.Length && full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase));
    }

    internal DqixResSource Resolve(string resourceId)
    {
        if (String.IsNullOrWhiteSpace(resourceId)) throw new ArgumentException("A ResourceId is required.", "resourceId");
        string[] parts = resourceId.Split('!');
        string root = parts[0];
        DqixResSource current;
        if (root.StartsWith("fat:", StringComparison.Ordinal))
        {
            int number;
            if (!Int32.TryParse(root.Substring(4), NumberStyles.None, DqixResourceAccess.Inv, out number))
                throw new ArgumentException("Invalid resource id: " + resourceId, "resourceId");
            current = layout.FatSource(number);
        }
        else if (root.StartsWith("region:", StringComparison.Ordinal))
        {
            current = layout.RegionSource(root.Substring(7));
        }
        else if (root.StartsWith("gap:0x", StringComparison.OrdinalIgnoreCase))
        {
            string hex = root.Substring(6);
            long start;
            if (hex.Length == 0 || hex.Length > 16 || !Int64.TryParse(hex, NumberStyles.AllowHexSpecifier, DqixResourceAccess.Inv, out start))
                throw new ArgumentException("Invalid resource id: " + resourceId, "resourceId");
            current = layout.GapSource(start);
        }
        else throw new ArgumentException("Invalid resource id: " + resourceId, "resourceId");

        string prefix = root;
        for (int part = 1; part < parts.Length; part++)
        {
            int index;
            if (!Int32.TryParse(parts[part], NumberStyles.None, DqixResourceAccess.Inv, out index))
                throw new ArgumentException("Invalid resource id: " + resourceId, "resourceId");
            DqixResContainer container;
            if (!containerCache.TryGetValue(prefix, out container))
            {
                container = OpenContainer(current);
                containerCache[prefix] = container;
                containerOrder.Enqueue(prefix);
                while (containerOrder.Count > 128)
                {
                    string old = containerOrder.Dequeue();
                    containerCache.Remove(old);
                }
            }
            current = container.GetMember(index);
            prefix = prefix + "!" + parts[part];
        }
        return current;
    }

    internal static DqixResContainer OpenContainer(DqixResSource node)
    {
        DqixResSource payload = node;
        DqixResSource lz;
        if (DqixResLzSource.TryOpen(node, out lz)) payload = lz;
        byte[] head = payload.Length >= 4 ? payload.ReadBytes(0, 4) : new byte[0];
        if (head.Length == 4 && head[0] == 'N' && head[1] == 'A' && head[2] == 'R' && head[3] == 'C')
            return new DqixResNarcContainer(payload);
        if (head.Length == 4 && head[0] == 'G' && head[1] == 'P' && head[2] == 'C' && (head[3] == '1' || head[3] == '2'))
            return new DqixResGpcContainer(payload);
        if (LooksLikePac(payload))
            return new DqixResPacContainer(payload);
        DqixResContainer container;
        if (DqixResCountOffsetContainer.TryOpen(payload, out container)) return container;
        if (DqixResPrefixed.TryOpen(payload, out container)) return container;
        throw new InvalidDataException("Container reader did not recognise the bytes for member lookup.");
    }

    static bool LooksLikePac(DqixResSource source)
    {
        if (source.Length < 160) return false;
        byte[] b = source.ReadBytes(0, 160);
        bool nul = false;
        for (int i = 0; i < 64; i++) if (b[i] == 0) { nul = true; break; }
        if (!nul) return false;
        long header = DqixResourceAccess.U32(b, 64);
        if (header != 80) return false;
        long size = DqixResourceAccess.U32(b, 68), step = DqixResourceAccess.U32(b, 72);
        if (size == 0xFFFFFFFFL && step == 0xFFFFFFFFL) return false;
        long expected = (80 + size + 15) & ~15L;
        return size < Int32.MaxValue && step == expected;
    }

    void CheckDisposed()
    {
        if (disposed) throw new ObjectDisposedException("DqixResourceSession");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        containerCache.Clear();
        containerOrder.Clear();
        try { romStream.Dispose(); } catch (IOException) { }
    }
}

internal abstract class DqixResSource
{
    public abstract long Length { get; }
    public abstract int ReadAt(long offset, byte[] buffer, int bufferOffset, int count);
    public virtual void Finish() { }

    public void ReadExact(long offset, byte[] buffer, int bufferOffset, int count)
    {
        int done = 0;
        while (done < count)
        {
            int got = ReadAt(offset + done, buffer, bufferOffset + done, count - done);
            if (got <= 0) throw new EndOfStreamException("Unexpected end of resource bytes.");
            done += got;
        }
    }

    public byte[] ReadBytes(long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > Length || count > Length - offset)
            throw new InvalidDataException("Range is outside the source.");
        byte[] data = new byte[count];
        ReadExact(offset, data, 0, count);
        return data;
    }
}

internal sealed class DqixResFileSource : DqixResSource
{
    readonly FileStream stream;
    readonly long start, length;
    public DqixResFileSource(FileStream stream, long start, long length)
    {
        this.stream = stream; this.start = start; this.length = length;
    }
    public override long Length { get { return length; } }
    public override int ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException("offset");
        if (offset >= length || count <= 0) return 0;
        int want = (int)Math.Min(count, length - offset);
        stream.Seek(start + offset, SeekOrigin.Begin);
        int done = 0;
        while (done < want)
        {
            int got = stream.Read(buffer, bufferOffset + done, want - done);
            if (got <= 0) break;
            done += got;
        }
        return done;
    }
}

internal sealed class DqixResMemorySource : DqixResSource
{
    readonly byte[] data;
    readonly int start, length;
    public DqixResMemorySource(byte[] data, int start, int length)
    {
        this.data = data; this.start = start; this.length = length;
    }
    public override long Length { get { return length; } }
    public override int ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException("offset");
        if (offset >= length || count <= 0) return 0;
        int want = (int)Math.Min(count, length - offset);
        Buffer.BlockCopy(data, start + (int)offset, buffer, bufferOffset, want);
        return want;
    }
}

internal sealed class DqixResSliceSource : DqixResSource
{
    readonly DqixResSource parent;
    readonly long start, length;
    public DqixResSliceSource(DqixResSource parent, long start, long length)
    {
        if (start < 0 || length < 0 || start > parent.Length || length > parent.Length - start)
            throw new InvalidDataException("Slice range is outside the source.");
        this.parent = parent; this.start = start; this.length = length;
    }
    public override long Length { get { return length; } }
    public override int ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException("offset");
        if (offset >= length || count <= 0) return 0;
        int want = (int)Math.Min(count, length - offset);
        return parent.ReadAt(start + offset, buffer, bufferOffset, want);
    }
    public override void Finish() { parent.Finish(); }
}

internal sealed class DqixResRomLayout
{
    readonly DqixResSource rom;
    readonly byte[] header;
    readonly byte[] fat;
    readonly Dictionary<string, long[]> regions = new Dictionary<string, long[]>(StringComparer.Ordinal);
    readonly List<long[]> gaps = new List<long[]>();
    readonly List<long[]> spans = new List<long[]>();
    readonly int fileCount;
    readonly long fatOffset;

    public DqixResRomLayout(DqixResSource rom)
    {
        this.rom = rom;
        long romLength = rom.Length;
        if (romLength < 512) throw new InvalidDataException("ROM is too small to be a valid NDS image.");
        header = rom.ReadBytes(0, 512);
        long fntOffset = DqixResourceAccess.U32(header, 0x40), fntSize = DqixResourceAccess.U32(header, 0x44);
        fatOffset = DqixResourceAccess.U32(header, 0x48);
        long fatSize = DqixResourceAccess.U32(header, 0x4C);
        if (fatOffset + fatSize > romLength || fntOffset + fntSize > romLength || fntSize < 8 || fatSize % 8 != 0)
            throw new InvalidDataException("NDS FAT/FNT ranges exceed ROM size.");
        long countLong = fatSize / 8;
        if (countLong < 1 || countLong > 100000)
            throw new InvalidDataException("Implausible NDS file count: " + countLong.ToString(DqixResourceAccess.Inv));
        fileCount = (int)countLong;
        byte[] fntHead = rom.ReadBytes(fntOffset + 4, 4);
        long directories = DqixResourceAccess.U32(fntHead, 0) >> 16;
        if (directories < 1 || directories > 4096 || directories * 8L > fntSize)
            throw new InvalidDataException("Invalid ROM directory count.");
        fat = rom.ReadBytes(fatOffset, (int)fatSize);
        for (int i = 0; i < fileCount; i++)
        {
            long off = DqixResourceAccess.U32(fat, i * 8), end = DqixResourceAccess.U32(fat, i * 8 + 4);
            if (end < off || off + (end - off) > romLength)
                throw new InvalidDataException("Invalid FAT entry " + i + ".");
            spans.Add(new long[] { off, end });
        }
        AddRegion("header", 0, 512);
        AddRegion("fnt-table", fntOffset, fntSize);
        AddRegion("fat-table", fatOffset, fatSize);
        long arm9Offset = DqixResourceAccess.U32(header, 0x20), arm9Size = DqixResourceAccess.U32(header, 0x2C);
        long arm9End = arm9Offset + arm9Size, arm9Total = arm9Size;
        if (arm9End <= romLength - 12)
        {
            byte[] magic = rom.ReadBytes(arm9End, 4);
            if (DqixResourceAccess.U32(magic, 0) == 0xDEC00621L) arm9Total += 12;
        }
        AddRegion("arm9-image", arm9Offset, arm9Total);
        AddRegion("arm7-image", DqixResourceAccess.U32(header, 0x30), DqixResourceAccess.U32(header, 0x3C));
        AddRegion("arm9-overlay-table", DqixResourceAccess.U32(header, 0x50), DqixResourceAccess.U32(header, 0x54));
        AddRegion("arm7-overlay-table", DqixResourceAccess.U32(header, 0x58), DqixResourceAccess.U32(header, 0x5C));
        long bannerOffset = DqixResourceAccess.U32(header, 0x68);
        if (bannerOffset > 0 && bannerOffset < romLength)
            AddRegion("banner", bannerOffset, Math.Min(0x840, romLength - bannerOffset));

        List<long[]> sorted = new List<long[]>(spans);
        sorted.Sort(delegate(long[] a, long[] b)
        {
            int d = a[0].CompareTo(b[0]);
            return d != 0 ? d : a[1].CompareTo(b[1]);
        });
        long covered = 0, previousEnd = 0;
        foreach (long[] span in sorted)
        {
            if (span[0] > previousEnd) gaps.Add(new long[] { previousEnd, span[0] });
            if (span[1] > previousEnd) previousEnd = span[1];
            if (span[1] > covered) covered = span[1];
        }
        if (covered < romLength) gaps.Add(new long[] { covered, romLength });
    }

    void AddRegion(string name, long offset, long size)
    {
        if (offset < 0 || size < 0 || offset + size > rom.Length)
            throw new InvalidDataException("ROM region outside the image: " + name);
        regions[name] = new long[] { offset, size };
        spans.Add(new long[] { offset, offset + size });
    }

    public DqixResSource FatSource(int index)
    {
        if (index < 0 || index >= fileCount)
            throw new ArgumentOutOfRangeException("resourceId", "FAT file index " + index + " is outside the ROM file count " + fileCount + ".");
        long off = DqixResourceAccess.U32(fat, index * 8), end = DqixResourceAccess.U32(fat, index * 8 + 4);
        return new DqixResSliceSource(rom, off, end - off);
    }

    public DqixResSource RegionSource(string name)
    {
        long[] range;
        if (!regions.TryGetValue(name, out range))
            throw new ArgumentException("Unknown ROM region id: region:" + name, "resourceId");
        return new DqixResSliceSource(rom, range[0], range[1]);
    }

    public DqixResSource GapSource(long start)
    {
        foreach (long[] gap in gaps)
            if (gap[0] == start) return new DqixResSliceSource(rom, gap[0], gap[1] - gap[0]);
        throw new ArgumentException("Unknown ROM gap id: gap:0x" + start.ToString("X8", DqixResourceAccess.Inv), "resourceId");
    }
}

internal abstract class DqixResContainer
{
    public abstract int Count { get; }
    public abstract DqixResSource GetMember(int index);

    protected static void CheckIndex(int index, int count)
    {
        if (index < 0 || index >= count)
            throw new InvalidDataException("Member index " + index + " is outside container member count " + count + ".");
    }
}

internal sealed class DqixResNarcContainer : DqixResContainer
{
    readonly DqixResSource payload;
    readonly int count, dataOffset;
    readonly int[] starts, ends;

    public DqixResNarcContainer(DqixResSource payload)
    {
        this.payload = payload;
        long length = payload.Length;
        if (length < 0x20) throw new InvalidDataException("no NARC stamp");
        byte[] h = payload.ReadBytes(0, 0x20);
        if (h[0] != 'N' || h[1] != 'A' || h[2] != 'R' || h[3] != 'C') throw new InvalidDataException("no NARC stamp");
        int order = DqixResourceAccess.U16(h, 4);
        if (order != 0xFFFE) throw new InvalidDataException("byte order " + order.ToString("X4", DqixResourceAccess.Inv));
        int version = DqixResourceAccess.U16(h, 6);
        if (version != 0x0100) throw new InvalidDataException("version " + version.ToString("X4", DqixResourceAccess.Inv));
        long declared = DqixResourceAccess.U32(h, 8);
        if (declared != length) throw new InvalidDataException("declared " + declared + " != " + length);
        int headerSize = DqixResourceAccess.U16(h, 12);
        if (headerSize != 0x10) throw new InvalidDataException("header size " + headerSize);
        int chunkCount = DqixResourceAccess.U16(h, 14);
        if (chunkCount != 3) throw new InvalidDataException("chunk count " + chunkCount);

        int btaf = 0x10;
        if (length < btaf + 8) throw new InvalidDataException("BTAF size");
        byte[] btafHead = payload.ReadBytes(btaf, 8);
        if (btafHead[0] != 'B' || btafHead[1] != 'T' || btafHead[2] != 'A' || btafHead[3] != 'F') throw new InvalidDataException("no BTAF");
        long btafSize = DqixResourceAccess.U32(btafHead, 4);
        if (btafSize < 12 || btafSize > length - btaf) throw new InvalidDataException("BTAF size");
        byte[] countBytes = payload.ReadBytes(btaf + 8, 2);
        count = DqixResourceAccess.U16(countBytes, 0);
        long fntb = btaf + btafSize;
        if (fntb + 8 > length) throw new InvalidDataException("no BTNF");
        byte[] fntHead = payload.ReadBytes(fntb, 8);
        if (fntHead[0] != 'B' || fntHead[1] != 'T' || fntHead[2] != 'N' || fntHead[3] != 'F') throw new InvalidDataException("no BTNF");
        long fntbSize = DqixResourceAccess.U32(fntHead, 4);
        long gmif = fntb + fntbSize;
        if (gmif < fntb || gmif + 8 > length) throw new InvalidDataException("no GMIF");
        byte[] gmifHead = payload.ReadBytes(gmif, 8);
        if (gmifHead[0] != 'G' || gmifHead[1] != 'M' || gmifHead[2] != 'I' || gmifHead[3] != 'F') throw new InvalidDataException("no GMIF");
        long gmifSize = DqixResourceAccess.U32(gmifHead, 4);
        long data = gmif + 8;
        if (gmifSize < 8 || data + gmifSize - 8 > length) throw new InvalidDataException("GMIF size");
        dataOffset = (int)Math.Min(data, Int32.MaxValue);
        byte[] records = payload.ReadBytes(btaf + 12, count * 8);
        starts = new int[count];
        ends = new int[count];
        for (int i = 0; i < count; i++)
        {
            long start = (uint)DqixResourceAccess.U32(records, i * 8);
            long end = (uint)DqixResourceAccess.U32(records, i * 8 + 4);
            if (start > Int32.MaxValue || end > Int32.MaxValue || end < start || data + end > length)
                throw new InvalidDataException("FAT entry " + i);
            starts[i] = (int)start;
            ends[i] = (int)end;
        }
    }

    public override int Count { get { return count; } }
    public override DqixResSource GetMember(int index)
    {
        CheckIndex(index, count);
        return new DqixResSliceSource(payload, (long)dataOffset + starts[index], ends[index] - starts[index]);
    }
}

internal sealed class DqixResGpcMember
{
    public int Index, StoredLength, CRC;
    public long Offset;
    public string Name = "";
    public byte[] NameBytes;
}

internal sealed class DqixResGpcContainer : DqixResContainer
{
    readonly DqixResSource payload;
    readonly bool uncompressed;
    readonly DqixResGpcMember[] members;

    public DqixResGpcContainer(DqixResSource payload)
    {
        this.payload = payload;
        long length = payload.Length;
        if (length < 20) throw new InvalidDataException("GPC range is outside the source.");
        byte[] h = payload.ReadBytes(0, 20);
        string signature = Encoding.ASCII.GetString(h, 0, 4);
        if (signature != "GPC1" && signature != "GPC2") throw new InvalidDataException("Expected a GPC1/GPC2 container.");
        int count = DqixResourceAccess.U16(h, 4) & 4095;
        int tableOffset = DqixResourceAccess.U16(h, 6) * 4;
        int namesOffset = DqixResourceAccess.U16(h, 8) * 4;
        int dataOffset = DqixResourceAccess.U16(h, 10) * 4;
        int declaredTable = DqixResourceAccess.U16(h, 12) * 4;
        int declaredNames = DqixResourceAccess.U16(h, 14) * 4;
        long flags = DqixResourceAccess.U32(h, 16);
        if (!(tableOffset == 20 && namesOffset >= tableOffset && dataOffset >= namesOffset && dataOffset <= length))
            throw new InvalidDataException("Invalid GPC header/table boundaries.");
        if (!((flags >> 29) == 0 && (flags & 0x0FFFFFFF) * 4 == length - dataOffset))
            throw new InvalidDataException("GPC payload-size/flag mismatch.");
        byte[] table, names;
        if (signature == "GPC2")
        {
            if (tableOffset + 4 > length || namesOffset + 4 > length) throw new InvalidDataException("GPC range is outside the source.");
            long tp = DqixResourceAccess.U32(payload.ReadBytes(tableOffset, 4), 0);
            long np = DqixResourceAccess.U32(payload.ReadBytes(namesOffset, 4), 0);
            if ((tp >> 3) != declaredTable || (np >> 3) != declaredNames)
                throw new InvalidDataException("GPC compressed metadata prefixes differ from declared lengths.");
            byte[] ctable = payload.ReadBytes(tableOffset, namesOffset - tableOffset);
            byte[] cnames = payload.ReadBytes(namesOffset, dataOffset - namesOffset);
            table = DqixGpcVerifier.Decode(ctable).Data;
            names = DqixGpcVerifier.Decode(cnames).Data;
            if (table.Length != declaredTable || names.Length != declaredNames)
                throw new InvalidDataException("Decoded GPC metadata lengths differ from the header.");
        }
        else
        {
            table = payload.ReadBytes(tableOffset, namesOffset - tableOffset);
            names = payload.ReadBytes(namesOffset, dataOffset - namesOffset);
        }
        if (table.Length != count * 12) throw new InvalidDataException("GPC member table count/size mismatch.");
        uncompressed = signature == "GPC1" || (flags & 0x10000000) != 0;
        members = new DqixResGpcMember[count];
        long previousCrc = 0;
        for (int i = 0; i < count; i++)
        {
            int crc = (int)(uint)DqixResourceAccess.U32(table, i * 12);
            if (i > 0 && (uint)crc <= (uint)previousCrc) throw new InvalidDataException("GPC CRC table is not strictly ordered.");
            previousCrc = (uint)crc;
            long offset = dataOffset + (DqixResourceAccess.U32(table, i * 12 + 4) & 0xFFFFFF) * 4;
            int storedLength = (int)(DqixResourceAccess.U32(table, i * 12 + 8) & 0xFFFFFF);
            if (offset < 0 || offset > length || storedLength < 0 || storedLength > length - offset)
                throw new InvalidDataException("GPC range is outside the source.");
            if (offset < dataOffset || storedLength <= 0) throw new InvalidDataException("Invalid GPC member range.");
            DqixResGpcMember member = new DqixResGpcMember();
            member.Index = i; member.CRC = crc; member.Offset = offset; member.StoredLength = storedLength;
            members[i] = member;
        }
        List<DqixResGpcMember> physical = new List<DqixResGpcMember>(members);
        physical.Sort(delegate(DqixResGpcMember a, DqixResGpcMember b) { return a.Offset.CompareTo(b.Offset); });
        int nameOffset = 0;
        long previousEnd = dataOffset;
        Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        foreach (DqixResGpcMember member in physical)
        {
            if (member.Offset < previousEnd) throw new InvalidDataException("Overlapping GPC members.");
            previousEnd = member.Offset + member.StoredLength;
            int end = nameOffset;
            while (end < names.Length && names[end] != 0) end++;
            if (!(end > nameOffset && end < names.Length)) throw new InvalidDataException("Missing/unterminated GPC filename.");
            byte[] nameBytes = new byte[end - nameOffset];
            Buffer.BlockCopy(names, nameOffset, nameBytes, 0, nameBytes.Length);
            nameOffset = end + 1;
            member.NameBytes = nameBytes;
            member.Name = encoding.GetString(nameBytes);
            if (DqixGpcVerifier.Hash(encoding.GetBytes(member.Name)) != DqixGpcVerifier.Hash(nameBytes))
                throw new InvalidDataException("GPC filename failed CP932 byte round trip.");
            if (Path.IsPathRooted(member.Name) || member.Name.IndexOf(':') >= 0 ||
                !Array.TrueForAll(member.Name.Replace('/', '\\').Split('\\'), delegate(string part)
                { return part != "" && part != "." && part != ".."; }))
                throw new InvalidDataException("Unsafe GPC member name.");
            if (DqixGpcVerifier.NameCRC(nameBytes) != (uint)member.CRC)
                throw new InvalidDataException("GPC filename CRC does not match its table entry.");
        }
        for (int p = nameOffset; p < names.Length; p++)
            if (names[p] != 0) throw new InvalidDataException("Nonzero trailing GPC filename padding.");
    }

    public override int Count { get { return members.Length; } }
    public override DqixResSource GetMember(int index)
    {
        CheckIndex(index, members.Length);
        DqixResGpcMember member = members[index];
        DqixResSource stored = new DqixResSliceSource(payload, member.Offset, member.StoredLength);
        if (uncompressed) return stored;
        return new DqixResGpcSource(stored, 0, member.StoredLength);
    }
}

internal sealed class DqixResPacContainer : DqixResContainer
{
    readonly DqixResSource payload;
    readonly List<long> offsets = new List<long>();
    readonly List<int> sizes = new List<int>();

    public DqixResPacContainer(DqixResSource payload)
    {
        this.payload = payload;
        long length = payload.Length;
        long offset = 0;
        while (true)
        {
            if (offset < 0 || offset + 80 > length)
                throw new InvalidDataException("Truncated data or invalid length at offset " + offset + ".");
            byte[] record = payload.ReadBytes(offset, 80);
            bool zero = true;
            for (int i = 0; i < 80; i++) if (record[i] != 0) { zero = false; break; }
            long header = DqixResourceAccess.U32(record, 64);
            long size = DqixResourceAccess.U32(record, 68);
            long step = DqixResourceAccess.U32(record, 72);
            if (zero || (size == 0xFFFFFFFFL && step == 0xFFFFFFFFL))
            {
                if (offset + 80 != length) throw new InvalidDataException("PAC data follows end marker.");
                break;
            }
            if (header != 80) throw new InvalidDataException("Unsupported PAC header (a tdata pack needs another decoder).");
            int nul = -1;
            for (int i = 0; i < 64; i++) if (record[i] == 0) { nul = i; break; }
            if (nul < 0) throw new InvalidDataException("PAC filename lacks NUL terminator.");
            byte[] nameBytes = new byte[nul];
            Buffer.BlockCopy(record, 0, nameBytes, 0, nul);
            Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            string decodedName = encoding.GetString(nameBytes);
            byte[] encodedName = encoding.GetBytes(decodedName);
            if (encodedName.Length != nameBytes.Length) throw new InvalidDataException("PAC filename encoding does not round trip.");
            for (int i = 0; i < nameBytes.Length; i++)
                if (encodedName[i] != nameBytes[i]) throw new InvalidDataException("PAC filename encoding changes source bytes.");
            foreach (char character in decodedName)
                if (Char.IsControl(character)) throw new InvalidDataException("PAC filename contains control characters.");
            DqixGraphics.SafeMemberName(decodedName);
            long expected = (80L + size + 15) & ~15L;
            if (step != expected || expected > Int32.MaxValue) throw new InvalidDataException("PAC next-entry distance mismatch.");
            if (offset + expected > length)
                throw new InvalidDataException("Truncated data or invalid length at offset " + offset + ".");
            if (size > Int32.MaxValue) throw new InvalidDataException("Length exceeds supported bounds.");
            offsets.Add(offset + 80);
            sizes.Add((int)size);
            if (offsets.Count > DqixResourceAccess.MaxPacEntries) throw new InvalidDataException("PAC entry limit exceeded.");
            offset += (int)expected;
        }
    }

    public override int Count { get { return offsets.Count; } }
    public override DqixResSource GetMember(int index)
    {
        CheckIndex(index, offsets.Count);
        return new DqixResSliceSource(payload, offsets[index], sizes[index]);
    }
}

internal sealed class DqixResCountOffsetContainer : DqixResContainer
{
    readonly DqixResSource payload;
    readonly int count, header;

    DqixResCountOffsetContainer(DqixResSource payload, int count, int header)
    {
        this.payload = payload; this.count = count; this.header = header;
    }

    public static bool TryOpen(DqixResSource payload, out DqixResContainer container)
    {
        container = null;
        long length = payload.Length;
        if (length < 8) return false;
        long count = DqixResourceAccess.U32(payload.ReadBytes(0, 4), 0);
        if (count < 1 || count > DqixResourceAccess.MaxCountOffsetEntries) return false;
        long header = 4 + count * 4;
        if (header > length) return false;
        long previous = header;
        byte[] block = new byte[4096 * 4];
        long index = 0;
        while (index < count)
        {
            int take = (int)Math.Min(4096, count - index);
            payload.ReadExact(4 + index * 4, block, 0, take * 4);
            for (int i = 0; i < take; i++)
            {
                long value = DqixResourceAccess.U32(block, i * 4);
                if (value < header || value > length || value < previous) return false;
                previous = value;
            }
            index += take;
        }
        container = new DqixResCountOffsetContainer(payload, (int)count, (int)header);
        return true;
    }

    public override int Count { get { return count; } }
    public override DqixResSource GetMember(int index)
    {
        CheckIndex(index, count);
        byte[] first = payload.ReadBytes(4 + index * 4, 4);
        long start = DqixResourceAccess.U32(first, 0);
        long end = count > 1 && index + 1 < count ? DqixResourceAccess.U32(payload.ReadBytes(4 + (index + 1) * 4, 4), 0) : payload.Length;
        if (end < start || end > payload.Length || start < header)
            throw new InvalidDataException("Count+offset entry " + index + " has an invalid range.");
        return new DqixResSliceSource(payload, start, end - start);
    }
}

internal static class DqixResPrefixed
{
    public static bool TryOpen(DqixResSource payload, out DqixResContainer container)
    {
        container = null;
        if (payload.Length < 4) return false;
        byte[] head = payload.ReadBytes(0, 4);
        long prefix = DqixResourceAccess.U32(head, 0);
        int method = (int)(prefix & 7);
        long length = prefix >> 3;
        if (method > 4 || length < 4 || length > DqixResourceAccess.MaxGpcDecodedBytes) return false;
        byte[] first;
        try
        {
            DqixResGpcSource decoded = new DqixResGpcSource(payload, 0, payload.Length);
            first = decoded.ReadBytes(0, 4);
        }
        catch (InvalidDataException) { return false; }
        if (!((first[0] == 'G' && first[1] == 'P' && first[2] == 'C' && (first[3] == '1' || first[3] == '2')))) return false;
        container = new DqixResGpcContainer(new DqixResGpcSource(payload, 0, payload.Length));
        return true;
    }
}

// Shared buffered sequential reader over a compressed slice with exact logical position.
internal sealed class DqixResSliceReader
{
    readonly DqixResSource source;
    readonly long start, length;
    readonly byte[] buffer = new byte[16384];
    int bufferPos, bufferLen;
    long pos;

    public DqixResSliceReader(DqixResSource source, long start, long length)
    {
        this.source = source; this.start = start; this.length = length;
    }

    public long Position { get { return pos; } }
    public long Remaining { get { return length - pos; } }

    public byte ReadByte(string errorMessage)
    {
        if (pos >= length) throw new InvalidDataException(errorMessage);
        if (bufferPos >= bufferLen)
        {
            int want = (int)Math.Min(buffer.Length, length - pos);
            int got = source.ReadAt(start + pos, buffer, 0, want);
            if (got <= 0) throw new InvalidDataException(errorMessage);
            bufferPos = 0; bufferLen = got;
        }
        pos++;
        return buffer[bufferPos++];
    }

    public void ReadBytes(byte[] target, int offset, int count, string errorMessage)
    {
        for (int i = 0; i < count; i++) target[offset + i] = ReadByte(errorMessage);
    }
}

internal abstract class DqixResProgressiveDecoder
{
    protected readonly DqixResSliceReader Reader;
    protected readonly long OutputLength;
    protected long Produced;
    protected bool Finished;

    protected DqixResProgressiveDecoder(DqixResSliceReader reader, long outputLength)
    {
        Reader = reader; OutputLength = outputLength;
    }

    public long ProducedBytes { get { return Produced; } }

    public int Fill(byte[] buffer, int offset, int count)
    {
        int written = 0;
        while (written < count && Produced < OutputLength)
        {
            if (!Step(buffer, offset + written))
                break;
            written++;
            Produced++;
        }
        if (Produced >= OutputLength && !Finished) ValidateEnd();
        return written;
    }

    protected abstract bool Step(byte[] buffer, int index);

    protected virtual void ValidateEnd()
    {
        Finished = true;
        if (Reader.Remaining > 3) throw new InvalidDataException("Unexplained trailing compressed bytes.");
    }

    public virtual void Finish()
    {
        if (!Finished) ValidateEnd();
    }
}

internal sealed class DqixResGpcDecoder : DqixResProgressiveDecoder
{
    readonly int method;
    readonly int[] tree;
    int flags, flagBits;
    int pendingBackref, pendingDistance;
    int pendingLiteral, pendingRepeatCount;
    byte pendingRepeatValue;
    int bitsAvailable;
    uint bitBuffer;
    int node = 1, nibble;
    byte lowNibble;

    public DqixResGpcDecoder(DqixResSliceReader reader, int method, long length)
        : base(reader, length)
    {
        this.method = method;
        if (method == 2 || method == 3)
        {
            byte treeHead = reader.ReadByte("GPC range is outside the source.");
            int treeLength = (treeHead + 1) * 2;
            tree = new int[treeLength];
            tree[0] = treeHead;
            for (int i = 1; i < treeLength; i++) tree[i] = reader.ReadByte("GPC range is outside the source.");
        }
    }

    protected override bool Step(byte[] buffer, int index)
    {
        if (method == 1) return StepLz(buffer, index);
        if (method == 2) return StepHuffman(buffer, index, true);
        if (method == 3) return StepHuffman(buffer, index, false);
        return StepRle(buffer, index);
    }

    bool StepLz(byte[] buffer, int index)
    {
        if (pendingBackref > 0)
        {
            byte value = bufferHistory[(int)((Produced - pendingDistance) & 4095)];
            buffer[index] = value;
            bufferHistory[(int)(Produced & 4095)] = value;
            pendingBackref--;
            return true;
        }
        if (flagBits == 0)
        {
            flags = Reader.ReadByte("GPC range is outside the source.");
            flagBits = 8;
        }
        int bit = (flags >> (flagBits - 1)) & 1;
        flagBits--;
        if (bit == 0)
        {
            byte literal = Reader.ReadByte("GPC range is outside the source.");
            buffer[index] = literal;
            bufferHistory[(int)(Produced & 4095)] = literal;
            return true;
        }
        int first = Reader.ReadByte("GPC range is outside the source.");
        int second = Reader.ReadByte("GPC range is outside the source.");
        int runCount = (first >> 4) + 3;
        int distance = ((first & 15) << 8 | second) + 1;
        if (!(distance <= Produced && runCount <= OutputLength - Produced))
            throw new InvalidDataException("Invalid proprietary LZ backreference.");
        pendingBackref = runCount;
        pendingDistance = distance;
        return StepLz(buffer, index);
    }

    readonly byte[] bufferHistory = new byte[4096];

    bool StepHuffman(byte[] buffer, int index, bool nibbleMode)
    {
        while (true)
        {
            if (bitsAvailable == 0)
            {
                byte b0 = Reader.ReadByte("GPC range is outside the source.");
                byte b1 = Reader.ReadByte("GPC range is outside the source.");
                byte b2 = Reader.ReadByte("GPC range is outside the source.");
                byte b3 = Reader.ReadByte("GPC range is outside the source.");
                bitBuffer = (uint)(b0 | b1 << 8 | b2 << 16 | b3 << 24);
                bitsAvailable = 32;
            }
            int branch = (int)(bitBuffer >> 31);
            bitBuffer <<= 1;
            bitsAvailable--;
            if (!(node > 0 && node < tree.Length)) throw new InvalidDataException("Invalid Huffman tree node.");
            int descriptor = tree[node];
            int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
            if (child < 0 || child >= tree.Length) throw new InvalidDataException("Huffman child is outside the tree.");
            if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
            int value = tree[child];
            node = 1;
            if (!nibbleMode)
            {
                buffer[index] = (byte)value;
                return true;
            }
            if (value >= 16) throw new InvalidDataException("Invalid four-bit Huffman symbol.");
            if (nibble == 0) { lowNibble = (byte)value; nibble = 1; continue; }
            buffer[index] = (byte)(lowNibble | (value << 4));
            nibble = 0;
            return true;
        }
    }

    bool StepRle(byte[] buffer, int index)
    {
        if (pendingRepeatCount > 0)
        {
            buffer[index] = pendingRepeatValue;
            pendingRepeatCount--;
            return true;
        }
        if (pendingLiteral > 0)
        {
            buffer[index] = Reader.ReadByte("GPC range is outside the source.");
            pendingLiteral--;
            return true;
        }
        int control = Reader.ReadByte("GPC range is outside the source.");
        int runCount = (control & 127) + ((control & 128) == 0 ? 1 : 3);
        if (runCount > OutputLength - Produced) throw new InvalidDataException("RLE run exceeds decoded size.");
        if ((control & 128) == 0)
        {
            pendingLiteral = runCount;
            return StepRle(buffer, index);
        }
        pendingRepeatValue = Reader.ReadByte("GPC range is outside the source.");
        pendingRepeatCount = runCount;
        return StepRle(buffer, index);
    }
}

internal sealed class DqixResGpcSource : DqixResSource
{
    readonly DqixResSource compressed;
    readonly long baseOffset, compressedLength, decodedLength;
    readonly int method;
    readonly byte[] chunk = new byte[65536];
    DqixResGpcDecoder decoder;
    long chunkBase;
    int chunkCount;

    public DqixResGpcSource(DqixResSource compressed, long baseOffset, long compressedLength)
    {
        this.compressed = compressed;
        this.baseOffset = baseOffset;
        this.compressedLength = compressedLength;
        if (compressedLength > DqixResourceAccess.MaxGpcDecodedBytes)
            throw new InvalidDataException("Compressed input exceeds the bounded limit.");
        if (compressedLength < 4) throw new InvalidDataException("GPC range is outside the source.");
        byte[] head = new byte[4];
        ReadCompressedExact(0, head, 4);
        long prefix = DqixResourceAccess.U32(head, 0);
        method = (int)(prefix & 7);
        long length = prefix >> 3;
        if (!(method <= 4 && length <= DqixResourceAccess.MaxGpcDecodedBytes))
            throw new InvalidDataException("Unsupported compression type or excessive decoded size.");
        if (method == 0 && 4 + length > compressedLength)
            throw new InvalidDataException("GPC range is outside the source.");
        decodedLength = length;
    }

    void ReadCompressedExact(long offset, byte[] buffer, int count)
    {
        int done = 0;
        while (done < count)
        {
            if (offset + done >= compressedLength) throw new InvalidDataException("GPC range is outside the source.");
            int got = compressed.ReadAt(baseOffset + offset + done, buffer, done, (int)Math.Min(count - done, compressedLength - offset - done));
            if (got <= 0) throw new InvalidDataException("GPC range is outside the source.");
            done += got;
        }
    }

    public override long Length { get { return decodedLength; } }

    public override int ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException("offset");
        if (offset >= decodedLength || count <= 0) return 0;
        int want = (int)Math.Min(count, decodedLength - offset);
        if (method == 0)
        {
            int got;
            int done = 0;
            while (done < want)
            {
                if (4 + offset + done >= compressedLength) throw new InvalidDataException("GPC range is outside the source.");
                got = compressed.ReadAt(baseOffset + 4 + offset + done, buffer, bufferOffset + done,
                    (int)Math.Min(want - done, compressedLength - 4 - offset - done));
                if (got <= 0) throw new InvalidDataException("GPC range is outside the source.");
                done += got;
            }
            return done;
        }
        if (decoder == null || offset < chunkBase || offset >= chunkBase + chunkCount)
        {
            long generated = decoder == null ? 0 : decoder.ProducedBytes;
            if (decoder == null || offset < generated)
            {
                decoder = new DqixResGpcDecoder(new DqixResSliceReader(compressed, baseOffset + 4, compressedLength - 4), method, decodedLength);
                chunkBase = 0; chunkCount = 0; generated = 0;
            }
            while (generated < offset)
            {
                int skip = (int)Math.Min(chunk.Length, offset - generated);
                int got = decoder.Fill(chunk, 0, skip);
                if (got <= 0) break;
                generated += got;
            }
            chunkBase = decoder.ProducedBytes;
            int fillWant = (int)Math.Min(chunk.Length, decodedLength - chunkBase);
            chunkCount = fillWant > 0 ? decoder.Fill(chunk, 0, fillWant) : 0;
            if (chunkCount <= 0) return 0;
        }
        int within = (int)(offset - chunkBase);
        int take = Math.Min(want, chunkCount - within);
        Buffer.BlockCopy(chunk, within, buffer, bufferOffset, take);
        return take;
    }

    public override void Finish()
    {
        if (method == 0)
        {
            if (compressedLength - (4 + decodedLength) > 3) throw new InvalidDataException("Unexplained trailing compressed bytes.");
            return;
        }
        if (decoder == null)
        {
            if (decodedLength == 0)
            {
                decoder = new DqixResGpcDecoder(new DqixResSliceReader(compressed, baseOffset + 4, compressedLength - 4), method, 0);
                decoder.Finish();
            }
            return;
        }
        decoder.Finish();
    }
}

internal static class DqixResLzSource
{
    public static bool TryOpen(DqixResSource node, out DqixResSource decoded)
    {
        decoded = null;
        if (node.Length <= 4) return false;
        byte[] head = node.ReadBytes(0, Math.Min(8, (int)Math.Min(node.Length, 8)));
        if (head[0] == 0x10)
        {
            if (head.Length < 4) return false;
            long size = head[1] | head[2] << 8 | head[3] << 16;
            if (size <= 0 || size > DqixResourceAccess.MaxLzDecodedBytes) return false;
            DqixResLzDecoded candidate = new DqixResLzDecoded(node, 0x10, 4, size);
            if (!Validate(candidate)) return false;
            decoded = candidate;
            return true;
        }
        if (head[0] == 0x11)
        {
            if (head.Length < 4) return false;
            long size = head[1] | head[2] << 8 | head[3] << 16;
            int start = 4;
            if (size == 0)
            {
                if (head.Length < 8) return false;
                size = DqixResourceAccess.U32(head, 4);
                start = 8;
            }
            if (size <= 0 || size > DqixResourceAccess.MaxLzDecodedBytes) return false;
            DqixResLzDecoded candidate = new DqixResLzDecoded(node, 0x11, start, size);
            if (!Validate(candidate)) return false;
            decoded = candidate;
            return true;
        }
        return false;
    }

    static bool Validate(DqixResLzDecoded candidate)
    {
        try
        {
            byte[] scratch = new byte[65536];
            long done = 0;
            while (done < candidate.Length)
            {
                int want = (int)Math.Min(scratch.Length, candidate.Length - done);
                int got = candidate.ReadAt(done, scratch, 0, want);
                if (got <= 0) return false;
                done += got;
            }
            candidate.Finish();
            return true;
        }
        catch (InvalidDataException) { return false; }
    }
}

internal sealed class DqixResLzDecoder : DqixResProgressiveDecoder
{
    readonly int type;
    readonly byte[] history = new byte[4096];
    int flags, flagBits, pendingBackref, pendingDistance;

    public DqixResLzDecoder(DqixResSliceReader reader, long length, int type)
        : base(reader, length)
    {
        this.type = type;
    }

    byte Read(string message)
    {
        if (Reader.Remaining <= 0) throw new InvalidDataException(message);
        return Reader.ReadByte(message);
    }

    protected override bool Step(byte[] buffer, int index)
    {
        if (pendingBackref > 0)
        {
            byte value = history[(int)((Produced - pendingDistance) & 4095)];
            buffer[index] = value;
            history[(int)(Produced & 4095)] = value;
            pendingBackref--;
            return true;
        }
        if (flagBits == 0)
        {
            flags = Read(type == 0x10 ? "LZ10 flags truncated." : "LZ11 flags truncated.");
            flagBits = 8;
        }
        int bit = (flags >> (flagBits - 1)) & 1;
        flagBits--;
        if (bit == 0)
        {
            byte literal = Read(type == 0x10 ? "LZ10 literal truncated." : "LZ11 literal truncated.");
            buffer[index] = literal;
            history[(int)(Produced & 4095)] = literal;
            return true;
        }
        if (type == 0x10)
        {
            int a = Read("LZ10 backref truncated.");
            int b = Read("LZ10 backref truncated.");
            int runCount = (a >> 4) + 3;
            int distance = ((a & 15) << 8 | b) + 1;
            if (!(distance <= Produced && runCount <= OutputLength - Produced))
                throw new InvalidDataException("LZ10 backref bounds.");
            pendingBackref = runCount;
            pendingDistance = distance;
            return Step(buffer, index);
        }
        int b0 = Read("LZ11 backref truncated.");
        int form = b0 >> 4;
        int length, backDistance;
        if (form >= 2)
        {
            int b1 = Read("LZ11 backref truncated.");
            length = form + 1;
            backDistance = ((b0 & 15) << 8 | b1) + 1;
        }
        else if (form == 0)
        {
            int b1 = Read("LZ11 backref truncated.");
            int b2 = Read("LZ11 backref truncated.");
            length = (((b0 & 15) << 4) | (b1 >> 4)) + 0x11;
            backDistance = ((b1 & 15) << 8 | b2) + 1;
        }
        else
        {
            int b1 = Read("LZ11 backref truncated.");
            int b2 = Read("LZ11 backref truncated.");
            int b3 = Read("LZ11 backref truncated.");
            length = (((b0 & 15) << 12) | (b1 << 4) | (b2 >> 4)) + 0x111;
            backDistance = ((b2 & 15) << 8 | b3) + 1;
        }
        if (!(backDistance <= Produced && length <= OutputLength - Produced))
            throw new InvalidDataException("LZ11 backref bounds.");
        pendingBackref = length;
        pendingDistance = backDistance;
        return Step(buffer, index);
    }

    protected override void ValidateEnd()
    {
        Finished = true;
    }
}

internal sealed class DqixResLzDecoded : DqixResSource
{
    readonly DqixResSource compressed;
    readonly int type, start;
    readonly long decodedLength;
    readonly byte[] chunk = new byte[65536];
    DqixResLzDecoder decoder;
    long chunkBase;
    int chunkCount;

    public DqixResLzDecoded(DqixResSource compressed, int type, int start, long decodedLength)
    {
        this.compressed = compressed; this.type = type; this.start = start; this.decodedLength = decodedLength;
    }

    public override long Length { get { return decodedLength; } }

    public override int ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException("offset");
        if (offset >= decodedLength || count <= 0) return 0;
        int want = (int)Math.Min(count, decodedLength - offset);
        if (decoder == null || offset < chunkBase || offset >= chunkBase + chunkCount)
        {
            long generated = decoder == null ? 0 : decoder.ProducedBytes;
            if (decoder == null || offset < generated)
            {
                decoder = new DqixResLzDecoder(new DqixResSliceReader(compressed, start, compressed.Length - start), decodedLength, type);
                chunkBase = 0; chunkCount = 0; generated = 0;
            }
            while (generated < offset)
            {
                int skip = (int)Math.Min(chunk.Length, offset - generated);
                int got = decoder.Fill(chunk, 0, skip);
                if (got <= 0) break;
                generated += got;
            }
            chunkBase = decoder.ProducedBytes;
            int fillWant = (int)Math.Min(chunk.Length, decodedLength - chunkBase);
            chunkCount = fillWant > 0 ? decoder.Fill(chunk, 0, fillWant) : 0;
            if (chunkCount <= 0) return 0;
        }
        int within = (int)(offset - chunkBase);
        int take = Math.Min(want, chunkCount - within);
        Buffer.BlockCopy(chunk, within, buffer, bufferOffset, take);
        return take;
    }

    public override void Finish()
    {
        if (decoder == null)
        {
            if (decodedLength == 0) { decoder = new DqixResLzDecoder(new DqixResSliceReader(compressed, start, compressed.Length - start), 0, type); decoder.Finish(); }
            return;
        }
        decoder.Finish();
    }
}
