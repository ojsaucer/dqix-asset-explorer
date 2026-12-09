using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Disk adapter for the existing bounded managed archive readers. No external extractor.
public static class DqixArchiveExtraction
{
    sealed class UnsafeName : IOException { public UnsafeName() : base("Unsafe archive member name.") { } }
    static void NameNeed(bool ok) { if (!ok) throw new UnsafeName(); }
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "NARC name field bounds."); return b[p] | b[p + 1] << 8; }
    static int U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "NARC name field bounds."); uint n = BitConverter.ToUInt32(b, p); Need(n <= Int32.MaxValue, "NARC name offset limit."); return (int)n; }
    static string SafePath(string root, string relative)
    {
        NameNeed(!String.IsNullOrEmpty(relative) && !Path.IsPathRooted(relative));
        foreach (string part in relative.Replace('/', '\\').Split('\\'))
        {
            NameNeed(part.Length > 0 && part != "." && part != ".." && part.TrimEnd(' ', '.') == part && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
            string stem = part.Split('.')[0].ToUpperInvariant();
            NameNeed(stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL" &&
                !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9'));
        }
        string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', '\\')));
        Need(path.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase), "Archive member escapes output.");
        for (string p = path; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if (Directory.Exists(p) || File.Exists(p)) Need((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0, "Archive output contains a reparse point.");
        return path;
    }
    static void Write(string root, string name, byte[] data, HashSet<string> used)
    {
        string path = SafePath(root, name); Need(used.Add(path), "Duplicate archive output name.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(data, 0, data.Length);
    }
    static void Names(byte[] b, int start, int end, int id, int dirs, string prefix, Dictionary<int, string> names, HashSet<int> seen, int depth)
    {
        Need(depth <= 64, "NARC directory depth limit.");
        Need(id >= 0 && id < dirs && seen.Add(id), "Invalid/cyclic NARC directory.");
        int entry = checked(start + id * 8); Need(entry <= end - 8, "NARC directory bounds.");
        int pos = checked(start + U32(b, entry)), file = U16(b, entry + 4);
        Need(pos >= start + dirs * 8 && pos < end, "NARC filename subtable bounds.");
        while (true)
        {
            Need(pos < end, "Unterminated NARC filename table."); int tag = b[pos++]; if (tag == 0) return;
            int length = tag & 127; Need(length > 0 && pos <= end - length, "NARC filename bounds.");
            string name = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b, pos, length); pos += length;
            NameNeed(name.IndexOf('\\') < 0 && name.IndexOf('/') < 0);
            string relative = prefix + name;
            if ((tag & 128) != 0)
            { Need(pos <= end - 2 && seen.Count < 4096, "NARC directory limit."); int child = U16(b, pos) - 0xF000; pos += 2; Names(b, start, end, child, dirs, relative + "\\", names, seen, depth + 1); }
            else { Need(!names.ContainsKey(file), "Duplicate NARC file ID."); names.Add(file++, relative); }
        }
    }
    // Returns false for an intentionally numbered fallback. Original names/bytes
    // remain in the source archive; numbered identities never assert those names.
    public static bool ExtractNarc(byte[] bytes, string destination)
    {
        Need(U16(bytes, 6) == 0x100 && U16(bytes, 12) == 16 && U16(bytes, 14) <= 8, "Unsupported NARC version/block layout.");
        var members = DqixAssetContainers.ReadNarc(bytes); var names = new Dictionary<int, string>();
        int cursor = U16(bytes, 12);
        bool preserved = true;
        try
        {
            for (int i = 0; i < U16(bytes, 14); i++)
            {
                int length = U32(bytes, cursor + 4);
                if (Encoding.ASCII.GetString(bytes, cursor, 4) == "BTNF")
                {
                    Need(length >= 16, "NARC filename block truncated."); int start = cursor + 8, dirs = U16(bytes, start + 6);
                    // A four-byte subtable offset denotes an intentionally nameless NARC.
                    if (U32(bytes, start) != 4)
                    { Need(dirs > 0 && dirs <= 4096, "NARC directory count limit."); Names(bytes, start, cursor + length, 0, dirs, "", names, new HashSet<int>(), 0); }
                }
                cursor += length;
            }
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names.Values) NameNeed(paths.Add(SafePath(destination, name)));
            foreach (string path in paths)
                for (string parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
                    NameNeed(!paths.Contains(parent));
        }
        catch (UnsafeName) { names.Clear(); preserved = false; }
        catch (DecoderFallbackException) { names.Clear(); preserved = false; }
        catch (PathTooLongException) { names.Clear(); preserved = false; }
        foreach (int id in names.Keys) Need(id < members.Count, "NARC filename has no FAT member.");
        if (names.Count != members.Count) { names.Clear(); preserved = false; }
        Directory.CreateDirectory(destination); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var member in members)
        { string name; if (!names.TryGetValue(member.Index, out name)) name = member.Index.ToString("D4") + ".bin"; Write(destination, name, member.Data, used); }
        return preserved;
    }
    public static void ExtractGpc(byte[] bytes, string destination)
    {
        var archive = DqixGpcVerifier.Read(bytes); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(destination);
        foreach (var member in archive.Members) Write(destination, member.Name, member.Data, used);
    }
}
