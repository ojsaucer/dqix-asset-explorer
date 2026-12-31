// Minimal ROM identity/import helper (M5). Parses an NDS header and computes a ROM hash.
// Also extracts every file from an NDS ROM's FAT/FNT.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public sealed class DqixRomIdentity
{
    public string Path;
    public string SHA256;
    public long Bytes;
    public string Title;
    public string GameCode;
    public string MakerCode;
    public int RomVersion;
    public bool Supported;
    public string Reason;
}

// Exact byte span of one named file in the NDS FAT. Bytes are copied from the read-only ROM image.
public sealed class DqixRomFileRange
{
    public string Path;
    public int FileId;
    public long Offset;
    public int Length;
    public byte[] Bytes;
}

public static class DqixRomImport
{
    public static DqixRomIdentity Read(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("ROM path is required.");
        if (!File.Exists(path)) throw new FileNotFoundException("ROM not found: " + path);
        var info = new FileInfo(path);
        if (info.Length < 512) throw new InvalidDataException("ROM is too small to be a valid NDS image.");
        DqixRomIdentity id = new DqixRomIdentity();
        id.Path = Path.GetFullPath(path);
        id.Bytes = info.Length;
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            id.SHA256 = sb.ToString();
        }
        byte[] header = new byte[512];
        using (var stream = File.OpenRead(path)) { int read = stream.Read(header, 0, header.Length); if (read < header.Length) throw new InvalidDataException("ROM header truncated."); }
        id.Title = ReadAscii(header, 0, 12).TrimEnd('\0', ' ');
        id.GameCode = ReadAscii(header, 12, 4).TrimEnd('\0', ' ');
        id.MakerCode = ReadAscii(header, 16, 2).TrimEnd('\0', ' ');
        id.RomVersion = header[0x1E];
        id.Supported = id.GameCode.StartsWith("YDQE", StringComparison.Ordinal);
        id.Reason = id.Supported ? null : "Unsupported ROM revision/game code: " + id.GameCode + " (only USA YDQE is supported).";
        return id;
    }

    static string ReadAscii(byte[] bytes, int offset, int length)
    {
        var chars = new char[length];
        for (int i = 0; i < length; i++)
        {
            byte b = bytes[offset + i];
            chars[i] = (b >= 0x20 && b < 0x7F) ? (char)b : '\0';
        }
        return new string(chars);
    }

    public static string ResolveWorkspace(DqixRomIdentity identity, string preferredRoot)
    {
        if (identity == null) throw new ArgumentNullException("identity");
        // The workspace is chosen by the user and passed in. There is no silent fallback to a folder in
        // AppData: a caller without a workspace is a defect, not a reason to write somewhere else.
        if (String.IsNullOrWhiteSpace(preferredRoot)) throw new ArgumentException("A workspace root is required for a ROM scope.", "preferredRoot");
        string root = preferredRoot;
        if (identity.SHA256 == null || identity.SHA256.Length != 64) throw new InvalidDataException("Missing full ROM hash.");
        // Short directory names keep Windows PowerShell 5.1 paths below MAX_PATH.
        // Full SHA256 values remain mandatory in every stage/checkpoint receipt.
        string scoped = Path.Combine(root, identity.SHA256.Substring(0, 16));
        NoLinks(scoped);
        return Path.GetFullPath(scoped);
    }

    // Reads several named FAT files from one ROM pass. Names use the paths recorded by the NDS FNT,
    // without the extra "data/" extraction directory used by ExtractRom.
    public static Dictionary<string, DqixRomFileRange> ReadNamedFiles(string romPath, IEnumerable<string> relativePaths)
    {
        if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.", "romPath");
        if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath);
        if (relativePaths == null) throw new ArgumentNullException("relativePaths");
        byte[] rom = File.ReadAllBytes(romPath);
        if (rom.Length < 512) throw new InvalidDataException("ROM is too small to be a valid NDS image.");
        if (!ReadAscii(rom, 12, 4).StartsWith("YDQE", StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported ROM revision/game code: " + ReadAscii(rom, 12, 4) + " (only USA YDQE is supported).");
        uint fntOffset = ReadU32(rom, 0x40), fntSize = ReadU32(rom, 0x44);
        uint fatOffset = ReadU32(rom, 0x48), fatSize = ReadU32(rom, 0x4C);
        if ((long)fatOffset + fatSize > rom.Length || (long)fntOffset + fntSize > rom.Length || fntSize < 8 || fatSize % 8 != 0)
            throw new InvalidDataException("NDS FAT/FNT ranges exceed ROM size.");
        int fileCount = checked((int)(fatSize / 8));
        int directories = (int)(ReadU32(rom, checked((int)fntOffset + 4)) >> 16);
        if (directories < 1 || directories > 4096 || directories * 8L > fntSize)
            throw new InvalidDataException("Invalid ROM directory count.");
        Dictionary<int, string> paths = new Dictionary<int, string>();
        WalkFnt(rom, fntOffset, fntOffset, 0xF000, "", paths, CancellationToken.None,
            new HashSet<uint>(), fntSize, directories, 0);
        Dictionary<string, int> idsByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<int, string> pair in paths)
        {
            if (idsByPath.ContainsKey(pair.Value)) throw new InvalidDataException("Duplicate ROM filename path: " + pair.Value);
            idsByPath.Add(pair.Value, pair.Key);
        }
        Dictionary<string, DqixRomFileRange> result = new Dictionary<string, DqixRomFileRange>(StringComparer.OrdinalIgnoreCase);
        foreach (string requested in relativePaths)
        {
            if (String.IsNullOrWhiteSpace(requested)) throw new ArgumentException("A requested ROM path is empty.", "relativePaths");
            string normalized = requested.Replace('/', '\\').TrimStart('\\');
            int fileId;
            if (!idsByPath.TryGetValue(normalized, out fileId))
                throw new FileNotFoundException("Named NDS FAT file is missing: " + normalized);
            if (fileId < 0 || fileId >= fileCount) throw new InvalidDataException("NDS FNT file id is outside the FAT: " + normalized);
            long start = ReadU32(rom, checked((int)fatOffset + fileId * 8));
            long end = ReadU32(rom, checked((int)fatOffset + fileId * 8 + 4));
            if (end < start || end - start > Int32.MaxValue || start + (end - start) > rom.Length)
                throw new InvalidDataException("NDS FAT byte range is invalid: " + normalized);
            int length = checked((int)(end - start));
            byte[] copy = new byte[length];
            Buffer.BlockCopy(rom, checked((int)start), copy, 0, length);
            result[requested] = new DqixRomFileRange { Path = normalized, FileId = fileId, Offset = start, Length = length, Bytes = copy };
        }
        return result;
    }

    // Extracts every file from an NDS ROM's FAT/FNT into <workspace>\rom\<path>.
    // File IDs in FAT are implicit: each directory's firstFileId + file index within that directory.
    public static int ExtractRom(DqixRomIdentity identity, string romPath, string workspace, CancellationToken token, Action<string> progress)
    {
        if (identity == null) throw new ArgumentNullException("identity");
        if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath);
        token.ThrowIfCancellationRequested();
        string unpacked = Path.Combine(workspace, "UNPACKED");
        NoLinks(unpacked);
        if (Directory.Exists(unpacked) || File.Exists(unpacked)) throw new IOException("Extraction output must be fresh: " + unpacked);
        string romRoot = Path.Combine(unpacked, "data");
        byte[] rom = File.ReadAllBytes(romPath);
        using (var sha = SHA256.Create())
            if (!String.Equals(BitConverter.ToString(sha.ComputeHash(rom)).Replace("-", ""), identity.SHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("ROM changed after identity verification.");
        uint fntOffset = ReadU32(rom, 0x40);
        uint fntSize = ReadU32(rom, 0x44);
        uint fatOffset = ReadU32(rom, 0x48);
        uint fatSize = ReadU32(rom, 0x4C);
        if ((long)fatOffset + fatSize > rom.Length || (long)fntOffset + fntSize > rom.Length || fntSize < 8 || fatSize % 8 != 0)
            throw new InvalidDataException("NDS FAT/FNT ranges exceed ROM size.");
        int fileCount = (int)(fatSize / 8);
        if (fileCount < 1 || fileCount > 100000) throw new InvalidDataException("Implausible NDS file count: " + fileCount);

        // Walk FNT to build fileId -> relative path map.
        // NDS FNT subtable format:
        //   Directory entry: nameLen (high bit set) + name + 2-byte dirId
        //   File entry:      nameLen (high bit clear) + name (NO id; file id is implicit)
        // File id = directory.firstFileId + (number of file entries seen in this directory so far).
        var paths = new Dictionary<int, string>();
        int directories = (int)(ReadU32(rom, (int)fntOffset + 4) >> 16);
        if (directories < 1 || directories > 4096 || directories * 8L > fntSize) throw new InvalidDataException("Invalid ROM directory count.");
        WalkFnt(rom, fntOffset, fntOffset, 0xF000, "", paths, token, new HashSet<uint>(), fntSize, directories, 0);
        var writes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        AddSlice(writes, "header.bin", rom, 0, 512);
        AddHeaderSlice(writes, "arm9.bin", rom, 0x20, 0x2C);
        // The Nitro ARM9 footer is stored immediately after the header-declared
        // image size. Preserve it when present, matching normal NDS extraction.
        int arm9End = checked((int)ReadU32(rom, 0x20) + (int)ReadU32(rom, 0x2C));
        if (arm9End <= rom.Length - 12 && ReadU32(rom, arm9End) == 0xDEC00621U)
        {
            writes.Remove("arm9.bin");
            AddSlice(writes, "arm9.bin", rom, checked((int)ReadU32(rom, 0x20)), checked((int)ReadU32(rom, 0x2C) + 12));
        }
        AddHeaderSlice(writes, "arm7.bin", rom, 0x30, 0x3C);
        AddHeaderSlice(writes, "y9.bin", rom, 0x50, 0x54);
        AddHeaderSlice(writes, "y7.bin", rom, 0x58, 0x5C);
        var overlays = new Dictionary<int, string>();
        for (int cpu = 0; cpu < 2; cpu++)
        {
            int off = checked((int)ReadU32(rom, cpu == 0 ? 0x50 : 0x58));
            int size = checked((int)ReadU32(rom, cpu == 0 ? 0x54 : 0x5C));
            if (size % 32 != 0 || (long)off + size > rom.Length) throw new InvalidDataException("Overlay table bounds.");
            for (int p = off; p < off + size; p += 32)
            {
                int file = checked((int)ReadU32(rom, p + 24));
                if (file < 0 || file >= fileCount || overlays.ContainsKey(file)) throw new InvalidDataException("Invalid overlay FAT identity.");
                overlays.Add(file, (cpu == 0 ? "overlay\\overlay_" : "overlay7\\overlay_") + ReadU32(rom, p).ToString("D4") + ".bin");
            }
        }

        int written = 0;
        for (int i = 0; i < fileCount; i++)
        {
            token.ThrowIfCancellationRequested();
            uint off = ReadU32(rom, (int)fatOffset + i * 8);
            uint end = ReadU32(rom, (int)fatOffset + i * 8 + 4);
            if (end < off) throw new InvalidDataException("Inverted FAT entry.");
            uint sz = end - off;
            if ((long)off + (long)sz > rom.Length || sz > 128 * 1024 * 1024) throw new InvalidDataException("FAT entry bounds/size limit.");
            string rel;
            if (overlays.TryGetValue(i, out rel)) { }
            else if (paths.TryGetValue(i, out rel)) rel = "data\\" + rel;
            else rel = "unnamed\\file_" + i.ToString("D5") + ".bin";
            string[] parts = rel.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int pi = 0; pi < parts.Length; pi++)
            {
                if (parts[pi] == "." || parts[pi] == ".." || parts[pi].TrimEnd(' ', '.') != parts[pi] || parts[pi].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("Unsafe ROM filename.");
            }
            rel = String.Join(Path.DirectorySeparatorChar.ToString(), parts);
            AddSlice(writes, rel, rom, (int)off, (int)sz);
            written++;
            if (progress != null && (i % 500 == 0)) progress("Extracted " + i + " / " + fileCount + " files...");
        }
        foreach (int file in paths.Keys) if (file >= fileCount) throw new InvalidDataException("ROM filename has no FAT entry.");
        // All bounds/names are checked before creating output. CreateNew never overwrites an earlier run.
        string[] destinations = new string[writes.Count];
        byte[][] slices = new byte[writes.Count][];
        int writeIndex = 0;
        string unpackedRoot = Path.GetFullPath(unpacked).TrimEnd('\\') + "\\";
        foreach (var write in writes)
        {
            token.ThrowIfCancellationRequested();
            string dest = Path.GetFullPath(Path.Combine(unpacked, write.Key));
            if (!dest.StartsWith(unpackedRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ROM output escapes workspace.");
            NoLinks(dest);
            destinations[writeIndex] = dest;
            slices[writeIndex] = write.Value;
            writeIndex++;
        }
        System.Threading.Tasks.ParallelOptions writeOptions = new System.Threading.Tasks.ParallelOptions();
        writeOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
        System.Threading.Tasks.Parallel.For(0, destinations.Length, writeOptions, delegate(int index)
        {
            token.ThrowIfCancellationRequested();
            string dest = destinations[index];
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            using (var fs = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None)) fs.Write(slices[index], 0, slices[index].Length);
        });
        if (progress != null) progress("WalkFnt found " + paths.Count + " named files; FAT has " + fileCount + " files.");
        if (progress != null) progress("Extracted " + written + " files.");
        return written;
    }

    static void WalkFnt(byte[] rom, uint fntBase, uint dirOffset, int dirId, string prefix,
        Dictionary<int, string> paths, CancellationToken token, HashSet<uint> visited, uint fntSize, int directories, int depth)
    {
        token.ThrowIfCancellationRequested();
        if (depth > 64) throw new InvalidDataException("ROM directory depth limit.");
        if (!visited.Add(dirOffset) || dirOffset < fntBase || (long)dirOffset + 8 > (long)fntBase + directories * 8) throw new InvalidDataException("Invalid/cyclic ROM directory.");
        uint sub = ReadU32(rom, (int)dirOffset);
        if (sub < directories * 8 || sub >= fntSize) throw new InvalidDataException("ROM filename subtable bounds.");
        int pos = (int)(fntBase + sub);
        uint firstFileId = ReadU32(rom, (int)dirOffset + 4) & 0xFFFF;
        int fileIndex = 0;
        int limit = checked((int)(fntBase + fntSize));
        while (pos < limit)
        {
            byte nameLen = rom[pos];
            if (nameLen == 0) return;
            bool isDir = (nameLen & 0x80) != 0;
            int len = nameLen & 0x7F;
            if (len == 0 || pos + 1 + len > limit) throw new InvalidDataException("ROM filename bounds.");
            // Validate printable ASCII.
            bool printable = true;
            for (int ni = 0; ni < len; ni++) { byte c = rom[pos + 1 + ni]; if (c < 0x20 || c > 0x7E) { printable = false; break; } }
            if (!printable) throw new InvalidDataException("Non-ASCII ROM filename is unsupported.");
            string name = Encoding.ASCII.GetString(rom, pos + 1, len);
            if (name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.TrimEnd(' ', '.') != name)
                throw new InvalidDataException("Unsafe ROM filename component.");
            pos = pos + 1 + len;
            if (isDir)
            {
                if (pos + 2 > limit) throw new InvalidDataException("ROM directory ID truncated.");
                int childDirId = rom[pos] | (rom[pos + 1] << 8);
                pos += 2;
                if (childDirId < 0xF000 || childDirId - 0xF000 >= directories) throw new InvalidDataException("ROM directory ID out of range.");
                string childPrefix = String.IsNullOrEmpty(prefix) ? name : prefix + "\\" + name;
                uint childDirOffset = fntBase + (uint)((childDirId - 0xF000) * 8);
                WalkFnt(rom, fntBase, childDirOffset, childDirId, childPrefix, paths, token, visited, fntSize, directories, depth + 1);
            }
            else
            {
                int fileId = (int)firstFileId + fileIndex;
                fileIndex++;
                if (fileId >= 0 && fileId < 1000000)
                {
                    string rel = String.IsNullOrEmpty(prefix) ? name : prefix + "\\" + name;
                    if (paths.ContainsKey(fileId)) throw new InvalidDataException("Duplicate ROM filename ID.");
                    paths[fileId] = rel;
                }
            }
        }
        throw new InvalidDataException("Unterminated ROM filename table.");
    }

    static void NoLinks(string path)
    {
        if (Path.GetFullPath(path).StartsWith("\\\\") || Path.GetFullPath(path).Substring(2).Contains(":")) throw new IOException("A local workspace is required.");
        for (string p = Path.GetFullPath(path); !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("ROM workspace contains a reparse point.");
    }
    static void AddHeaderSlice(Dictionary<string, byte[]> writes, string name, byte[] rom, int offsetField, int sizeField)
    { AddSlice(writes, name, rom, checked((int)ReadU32(rom, offsetField)), checked((int)ReadU32(rom, sizeField))); }
    static void AddSlice(Dictionary<string, byte[]> writes, string name, byte[] rom, int offset, int length)
    {
        if (offset < 0 || length < 0 || offset > rom.Length - length || writes.ContainsKey(name)) throw new InvalidDataException("ROM slice bounds/duplicate output.");
        var bytes = new byte[length]; Buffer.BlockCopy(rom, offset, bytes, 0, length); writes.Add(name, bytes);
    }

    static uint ReadU32(byte[] b, int off)
    {
        if (off < 0 || off + 4 > b.Length) throw new InvalidDataException("NDS read out of range.");
        return (uint)(b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24));
    }
}
