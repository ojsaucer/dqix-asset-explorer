// Read-only item, recipe, recipe-book, shop and equipment-stat decoder for Dragon Quest IX (USA).
// It reads the retail ROM at the fixed container offsets recorded in the universal inventory,
// decodes the GPC2 members itself (methods 0 and 1 only), asserts the fields verified in
// docs/specs/item-recipes-verified-2026-12-29.md, and writes a deterministic numeric index.
// No ROM text (item names, plurals, descriptions, book text) is written into the index; names are
// used only as keys for assertions.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public sealed class DqixIrItem
{
    public int Id, RecordIndex, RecordOffset, Sell, Code, Buy = -1;
    public string Cat = "";
    public int SortCategory = -1, Subtype = -1, BagOrder = -1, AlphaRank = -1;
    public bool HasStats;
    public int Attack = -1, Defence = -1, Block = -1, Evasion = -1, Critical = -1;
    public int Deftness = -1, Agility = -1, MagicalMight = -1, WeaponKind = -1, Vocations = -1, Coup = -1;
    public bool Male, Female;
    public int GraphicOffset, GraphicMale, GraphicFemale;
    public uint GraphicWord;
    public char GraphicLetter;
    public string AssetRole = "not_equipment", AssetRoleStatus = "not_equipment";
    public List<string> SelectorBases = new List<string>();
    public List<string> FieldModelMembers = new List<string>();
    public List<string> FieldTextureMembers = new List<string>();
    public List<string> MenuModelMembers = new List<string>();
    public string IconMember = "", IconStatus = "not_equipment";
    public int IconFileId = -1;
    public List<string> IconNearest = new List<string>();
}

public sealed class DqixIrRecipe
{
    public int Number, Result;
    public int[] Ing = new int[3];
    public int[] Count = new int[3];
    public int V8, Success, V10, V11, V12, V13, Category, Subtype, Alchem = -1, Fallback = -1, RankType, RankName;
}

public sealed class DqixIrBook
{
    public string File = "";
    public int Map, CaseNo, BookNo;
    public List<int> Recipes = new List<int>();
}

public sealed class DqixIrShop
{
    public int Order, Number, Value1, Rate, Kind;
    public List<int> Items = new List<int>();
}

public static class DqixItemRecipeIndex
{
    public const string ExpectedRomSha256 = "a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static int checks;
    static readonly StringBuilder Log = new StringBuilder();

    sealed class TagRec
    {
        public int Tag, Offset;
        public long[] Values;
    }

    sealed class MemberInfo
    {
        public string Name;
        public byte[] Data;
        public int Offset, StoredLength, Index;
    }

    sealed class BookJoin
    {
        public int Book, Recipe, Map, CaseNo;
        public string File = "";
    }

    sealed class ShopJoin
    {
        public int Shop, Slot, Rate, Kind;
    }

    static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) throw new InvalidDataException("ASSERT FAILED: " + message);
        Log.AppendLine("PASS " + message);
    }

    static void Note(string message) { Log.AppendLine(message); }

    // ---- byte helpers -------------------------------------------------------------------------
    static int U16(byte[] b, int p) { Bounds(b, p, 2); return b[p] | b[p + 1] << 8; }
    static long U32(byte[] b, int p) { Bounds(b, p, 4); return (long)(uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static uint U32u(byte[] b, int p) { Bounds(b, p, 4); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static void Bounds(byte[] b, int p, int n)
    {
        if (p < 0 || p > b.Length - n) throw new InvalidDataException("read outside buffer at " + p + " length " + n + " of " + b.Length);
    }
    static byte[] Slice(byte[] b, int offset, int length)
    {
        Bounds(b, offset, length);
        byte[] part = new byte[length];
        Buffer.BlockCopy(b, offset, part, 0, length);
        return part;
    }
    static string CString(byte[] b, int at)
    {
        if (at < 0 || at >= b.Length) return "";
        int end = at;
        while (end < b.Length && b[end] != 0) end++;
        return Encoding.UTF8.GetString(b, at, end - at);
    }
    static string Clean(string name) { return name.Replace("<1>", "'"); }
    static string Hex(uint value) { return "0x" + value.ToString("X8", Inv); }
    static string GraphicRef(char family, char letter, int number) { return family + "_" + letter + number.ToString("000", Inv); }

    // ---- ROM access ---------------------------------------------------------------------------
    static string Sha256(string path)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder sb = new StringBuilder();
            foreach (byte x in hash) sb.Append(x.ToString("x2", Inv));
            return sb.ToString();
        }
    }

    static string Sha256Data(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            StringBuilder sb = new StringBuilder();
            foreach (byte x in hash) sb.Append(x.ToString("x2", Inv));
            return sb.ToString();
        }
    }

    static void FatCheck(string romPath, long fatOffset, long fatSize, int fileId)
    {
        if (fileId < 0 || (long)(fileId + 1) * 8 > fatSize) throw new InvalidDataException("FAT file id outside table: " + fileId);
        byte[] entry = ReadAt(romPath, fatOffset + (long)fileId * 8, 8);
        long start = U32(entry, 0), end = U32(entry, 4);
        if (end <= start || end > 0x10000000L || end - start > 16 * 1024 * 1024) throw new InvalidDataException("bad FAT file range for id " + fileId);
    }

    static byte[] FatFile(string romPath, long fatOffset, long fatSize, int fileId)
    {
        if (fileId < 0 || (long)(fileId + 1) * 8 > fatSize) throw new InvalidDataException("FAT file id outside table: " + fileId);
        byte[] entry = ReadAt(romPath, fatOffset + (long)fileId * 8, 8);
        long start = U32(entry, 0), end = U32(entry, 4);
        if (end <= start || end - start > 16 * 1024 * 1024) throw new InvalidDataException("bad FAT file range for id " + fileId);
        return ReadAt(romPath, start, (int)(end - start));
    }

    static Dictionary<string, int> ReadFntPaths(string romPath, out long fatOffset, out long fatSize)
    {
        byte[] header = ReadAt(romPath, 0x40, 16);
        long fntOffset = U32(header, 0), fntSize = U32(header, 4);
        fatOffset = U32(header, 8); fatSize = (long)U32(header, 12);
        if (fntOffset + fntSize > 0x10000000L || fntSize < 8 || fntSize > 16 * 1024 * 1024 || fatSize % 8 != 0 || fatOffset + fatSize > 0x10000000L)
            throw new InvalidDataException("NDS FNT/FAT bounds are invalid");
        byte[] fnt = ReadAt(romPath, fntOffset, (int)fntSize);
        int directories = (int)(U32(fnt, 4) >> 16);
        if (directories < 1 || directories > 4096 || (long)directories * 8 > fntSize) throw new InvalidDataException("invalid NDS FNT directory count");
        Dictionary<string, int> paths = new Dictionary<string, int>();
        HashSet<int> visited = new HashSet<int>();
        WalkFnt(fnt, 0, "", paths, visited, directories, 0, (int)(fatSize / 8));
        return paths;
    }

    static void WalkFnt(byte[] fnt, int dirIndex, string prefix, Dictionary<string, int> paths, HashSet<int> visited, int directories, int depth, int fileCount)
    {
        if (depth > 64 || dirIndex < 0 || dirIndex >= directories || !visited.Add(dirIndex)) throw new InvalidDataException("invalid/cyclic NDS FNT directory");
        int dirOff = dirIndex * 8;
        long sub = U32(fnt, dirOff);
        if (sub < (long)directories * 8 || sub >= fnt.Length) throw new InvalidDataException("NDS FNT subtable is outside bounds");
        int pos = (int)sub;
        int firstFileId = U16(fnt, dirOff + 4) & 0xFFFF;
        int fileIndex = 0;
        while (pos < fnt.Length)
        {
            byte nameLen = fnt[pos];
            if (nameLen == 0) return;
            bool isDir = (nameLen & 0x80) != 0;
            int len = nameLen & 0x7F;
            if (len == 0 || pos + 1 + len > fnt.Length) throw new InvalidDataException("NDS FNT filename is outside bounds");
            for (int i = 0; i < len; i++) if (fnt[pos + 1 + i] < 0x20 || fnt[pos + 1 + i] > 0x7E) throw new InvalidDataException("NDS FNT filename is not printable ASCII");
            string name = Encoding.ASCII.GetString(fnt, pos + 1, len);
            pos += 1 + len;
            if (isDir)
            {
                if (pos + 2 > fnt.Length) throw new InvalidDataException("NDS FNT directory id is truncated");
                int childId = U16(fnt, pos); pos += 2;
                if (childId < 0xF000 || childId - 0xF000 >= directories) throw new InvalidDataException("NDS FNT directory id is outside bounds");
                string childPrefix = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                WalkFnt(fnt, childId - 0xF000, childPrefix, paths, visited, directories, depth + 1, fileCount);
            }
            else
            {
                int fileId = firstFileId + fileIndex; fileIndex++;
                if (fileId < 0 || fileId >= fileCount) throw new InvalidDataException("NDS FNT file id is outside FAT");
                string rel = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                if (paths.ContainsKey(rel)) throw new InvalidDataException("duplicate NDS FNT path " + rel);
                paths[rel] = fileId;
            }
        }
        throw new InvalidDataException("unterminated NDS FNT subtable");
    }

    static int IconNumber(string name)
    {
        if (name == null || name.Length != 10 || !name.StartsWith("d_i", StringComparison.Ordinal) || !name.EndsWith(".spr", StringComparison.Ordinal))
            throw new InvalidDataException("unexpected icon member name: " + name);
        return Int32.Parse(name.Substring(3, 3), Inv);
    }

    static List<string> NearestIconNames(Dictionary<string, int> sprites, int number)
    {
        List<string> names = new List<string>();
        foreach (string key in sprites.Keys) names.Add(key);
        names.Sort(delegate (string a, string b)
        {
            int da = Math.Abs(IconNumber(a) - number), db = Math.Abs(IconNumber(b) - number);
            int c = da.CompareTo(db); if (c != 0) return c;
            return String.CompareOrdinal(a, b);
        });
        if (names.Count > 5) names.RemoveRange(5, names.Count - 5);
        return names;
    }

    static byte[] ReadAt(string romPath, long offset, int size)
    {
        byte[] buffer = new byte[size];
        using (FileStream stream = new FileStream(romPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            stream.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < size)
            {
                int n = stream.Read(buffer, read, size - read);
                if (n <= 0) throw new InvalidDataException("ROM ends before " + size + " bytes at " + offset);
                read += n;
            }
        }
        return buffer;
    }

    // ---- GPC1/GPC2 (methods 0..3; item tables use 0/1, chara archive metadata uses 1/3) --------
    static List<MemberInfo> GpcIndex(byte[] b)
    {
        if (b.Length < 20) throw new InvalidDataException("container shorter than header");
        string sig = Encoding.ASCII.GetString(b, 0, 4);
        if (sig != "GPC1" && sig != "GPC2") throw new InvalidDataException("not a GPC container: " + sig);
        int count = U16(b, 4) & 4095, tableOffset = U16(b, 6) * 4;
        int namesOffset = U16(b, 8) * 4, dataOffset = U16(b, 10) * 4;
        uint flags = U32u(b, 16);
        if (tableOffset != 20 || namesOffset < tableOffset || dataOffset < namesOffset || dataOffset > b.Length)
            throw new InvalidDataException("invalid GPC header boundaries");
        byte[] table = sig == "GPC2" ? GpcDecode(Slice(b, tableOffset, namesOffset - tableOffset)) : Slice(b, tableOffset, namesOffset - tableOffset);
        byte[] names = sig == "GPC2" ? GpcDecode(Slice(b, namesOffset, dataOffset - namesOffset)) : Slice(b, namesOffset, dataOffset - namesOffset);
        if (table.Length != count * 12) throw new InvalidDataException("GPC member table size mismatch");
        List<MemberInfo> members = new List<MemberInfo>();
        for (int i = 0; i < count; i++)
        {
            MemberInfo m = new MemberInfo();
            m.Index = i;
            m.Offset = checked(dataOffset + (int)(U32(table, i * 12 + 4) & 0xFFFFFF) * 4);
            m.StoredLength = (int)(U32(table, i * 12 + 8) & 0xFFFFFF);
            Bounds(b, m.Offset, m.StoredLength);
            members.Add(m);
        }
        List<MemberInfo> physical = new List<MemberInfo>(members);
        physical.Sort(delegate (MemberInfo a, MemberInfo c) { return a.Offset.CompareTo(c.Offset); });
        int nameAt = 0, previousEnd = dataOffset;
        foreach (MemberInfo m in physical)
        {
            if (m.Offset < previousEnd) throw new InvalidDataException("overlapping GPC members");
            previousEnd = m.Offset + m.StoredLength;
            int end = nameAt;
            while (end < names.Length && names[end] != 0) end++;
            if (end <= nameAt || end >= names.Length) throw new InvalidDataException("bad GPC member name");
            m.Name = Encoding.ASCII.GetString(names, nameAt, end - nameAt);
            nameAt = end + 1;
        }
        return members;
    }

    static List<MemberInfo> GpcRead(byte[] b)
    {
        string sig = Encoding.ASCII.GetString(b, 0, 4);
        uint flags = U32u(b, 16);
        bool uncompressed = sig == "GPC1" || (flags & 0x10000000) != 0;
        List<MemberInfo> members = GpcIndex(b);
        foreach (MemberInfo m in members)
        {
            byte[] stored = Slice(b, m.Offset, m.StoredLength);
            m.Data = uncompressed ? stored : GpcDecode(stored);
        }
        return members;
    }

    static byte[] GpcDecode(byte[] bytes)
    {
        if (bytes.Length < 4) throw new InvalidDataException("compressed member shorter than prefix");
        uint prefix = U32u(bytes, 0);
        int method = (int)(prefix & 7), length = (int)(prefix >> 3);
        if (method > 3 || length <= 0 || length > 8 * 1024 * 1024) throw new InvalidDataException("unsupported GPC method " + method + " or size " + length);
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            if (length != bytes.Length - 4) throw new InvalidDataException("stored GPC length mismatch");
            Buffer.BlockCopy(bytes, 4, output, 0, length);
            return output;
        }
        if (method == 1)
        {
            while (target < length)
            {
                Bounds(bytes, source, 1);
                int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0)
                    {
                        Bounds(bytes, source, 1);
                        output[target++] = bytes[source++];
                    }
                    else
                    {
                        Bounds(bytes, source, 2);
                        int first = bytes[source++], second = bytes[source++];
                        int run = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                        if (distance > target || run > length - target) throw new InvalidDataException("bad GPC backreference");
                        for (int i = 0; i < run; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
            return output;
        }
        Bounds(bytes, source, 1);
        int treeStart = source, treeLength = (bytes[source] + 1) * 2;
        Bounds(bytes, treeStart, treeLength); source += treeLength;
        int node = 1, available = 0, nibble = 0;
        uint bits = 0;
        while (target < length)
        {
            if (available == 0)
            {
                Bounds(bytes, source, 4);
                bits = U32u(bytes, source); source += 4; available = 32;
            }
            int branch = (int)(bits >> 31); bits <<= 1; available--;
            if (node <= 0 || node >= treeLength) throw new InvalidDataException("invalid GPC Huffman node");
            int descriptor = bytes[treeStart + node];
            int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
            if (child >= treeLength) throw new InvalidDataException("GPC Huffman child outside tree");
            if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
            int value = bytes[treeStart + child]; node = 1;
            if (method == 3) output[target++] = (byte)value;
            else
            {
                if (value >= 16) throw new InvalidDataException("invalid GPC four-bit Huffman symbol");
                if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                else { output[target++] |= (byte)(value << 4); nibble = 0; }
            }
        }
        return output;
    }

    static byte[] Member(string romPath, long containerOffset, int containerSize, string namePart)
    {
        List<MemberInfo> members = GpcRead(ReadAt(romPath, containerOffset, containerSize));
        foreach (MemberInfo m in members)
            if (m.Name.IndexOf(namePart, StringComparison.Ordinal) >= 0) return m.Data;
        throw new InvalidDataException("member " + namePart + " not found");
    }

    // ---- tagged data table --------------------------------------------------------------------
    static List<TagRec> Tagged(byte[] data)
    {
        if (data.Length < 16) throw new InvalidDataException("tagged table shorter than header");
        long stop = U32(data, 4);
        if (stop <= 0 || stop > data.Length) stop = data.Length;
        List<TagRec> recs = new List<TagRec>();
        int at = 16;
        while (at + 4 <= stop)
        {
            if (U16(data, at) == 0xFFFF && data[at + 3] == 0xFF) { at += 4; continue; }
            int tag = U16(data, at), values = data[at + 2];
            if (values > 64) throw new InvalidDataException("tagged record at " + at + " declares " + values + " values");
            int typeBytes = (values + 3) / 4;
            int valuesAt = (at + 3 + typeBytes + 3) & ~3;
            if (valuesAt + values * 4 > stop) throw new InvalidDataException("tagged record at " + at + " runs past string table");
            TagRec rec = new TagRec();
            rec.Tag = tag; rec.Offset = at; rec.Values = new long[values];
            for (int i = 0; i < values; i++) rec.Values[i] = U32(data, valuesAt + i * 4);
            recs.Add(rec);
            at = valuesAt + values * 4;
        }
        if (at != stop) throw new InvalidDataException("tagged stream ends at " + at + ", string table at " + stop);
        return recs;
    }

    static int TagType(byte[] data, TagRec rec, int index)
    {
        int bit = index * 2;
        int at = rec.Offset + 3 + (bit / 8);
        Bounds(data, at, 1);
        return (data[at] >> (bit % 8)) & 3;
    }

    // ---- item names ---------------------------------------------------------------------------
    static Dictionary<int, string> ReadItemNames(byte[] data, out Dictionary<int, string> rawNames, out List<int> order)
    {
        int count = U16(data, 0);
        Check(count == 1178, "itemname_en: u16 +0x00 = 1178");
        Check(U16(data, 2) == 2369, "itemname_en: u16 +0x02 = 2369 (raw header word)");
        int pool = 4 + count * 16;
        Check(pool == 18852 && data.Length == 56756, "itemname_en: string pool at 18,852 and decoded length 56,756");
        Dictionary<int, string> clean = new Dictionary<int, string>();
        rawNames = new Dictionary<int, string>();
        order = new List<int>();
        long previousId = -1;
        int emptyPlurals = 0;
        for (int i = 0; i < count; i++)
        {
            int rec = 4 + i * 16;
            long sing = U32(data, rec), plur = U32(data, rec + 4);
            long grammar = U32(data, rec + 8);
            int id = U16(data, rec + 12);
            if (U16(data, rec + 14) != 0) throw new InvalidDataException("itemname id high half not zero");
            if (sing < 0 || sing >= data.Length - pool) throw new InvalidDataException("name offset out of range");
            if (plur < 0 || plur >= data.Length - pool) throw new InvalidDataException("plural offset out of range");
            string name = CString(data, pool + (int)sing);
            string plural = CString(data, pool + (int)plur);
            if (name.Length == 0) throw new InvalidDataException("empty item name at " + i);
            if (plural.Length == 0) emptyPlurals++;
            if (clean.ContainsKey(id)) throw new InvalidDataException("duplicate item name id " + id);
            rawNames[id] = name; clean[id] = Clean(name); order.Add(id);
            if (id <= previousId) throw new InvalidDataException("itemname ids not strictly ascending");
            previousId = id;
            if (i == 0) { Check(id == 12170 && name == "wonder helm" && plural == "wonder helms", "itemname record 0 = wonder helm / wonder helms id 12170"); }
            if (i == 1) { Check(id == 12171 && name == "heavenly helm", "itemname record 1 = heavenly helm id 12171"); }
            if (i == count - 1) { Check(id == 22290, "itemname last id = 22290"); }
        }
        Check(clean.Count == 1178, "itemname: 1,178 distinct ids, 12170..22290");
        Check(emptyPlurals == 67, "itemname: 67 records have an empty plural string (e.g. id 12192 Ragnar's helm)");
        return clean;
    }

    // ---- item tables --------------------------------------------------------------------------
    static int BuyFromCode(int sell, int code)
    {
        if (code == 0xFFFF) return sell * 2;
        if (code == 0xFFFE) return sell * 2 + 1;
        if (code == 0xFFFD) return sell * 2 - 1;
        if (code == 0xFFFC) return sell * 10;
        if (code == 0) return -1;
        return code;
    }

    static List<string> NamesBlock(byte[] d, int at, int length)
    {
        byte[] block = Slice(d, at, length);
        List<string> names = new List<string>();
        int pos = 0;
        while (pos < block.Length)
        {
            int end = pos;
            while (end < block.Length && block[end] != 0) end++;
            if (end <= pos) throw new InvalidDataException("empty name in names block");
            names.Add(Clean(Encoding.UTF8.GetString(block, pos, end - pos)));
            pos = end + 1;
        }
        return names;
    }

    static int RecordOffset(byte[] table, int count, int itemId)
    {
        for (int i = 0; i < count; i++)
            if (U16(table, 32 + 32 * i + 4) == itemId) return 32 + 32 * i;
        return -1;
    }

    static DqixIrItem Item(Dictionary<int, DqixIrItem> map, int id) { DqixIrItem it; if (!map.TryGetValue(id, out it)) throw new InvalidDataException("missing item " + id); return it; }

    // ---- index JSON ---------------------------------------------------------------------------
    static void Num(StringBuilder sb, int v) { sb.Append(v.ToString(Inv)); }
    static void JsonKey(StringBuilder sb, string key) { sb.Append('"').Append(key).Append("\":"); }
    static void JsonStr(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", Inv));
            else sb.Append(c);
        }
        sb.Append('"');
    }

    public static string Run(string romPath, string outDir, string indexPath, bool writeIndex)
    {
        checks = 0; Log.Length = 0;
        string fullRom = Path.GetFullPath(romPath);
        Directory.CreateDirectory(outDir);
        string sha = Sha256(fullRom);
        Check(sha == ExpectedRomSha256, "ROM SHA-256 = a5bbe96f...5599b32");
        Note("ROM " + fullRom + " SHA-256 " + sha);

        // Container locations from the canonical universal inventory (layer=rom).
        Dictionary<int, string> cleanNames; Dictionary<int, string> rawNames; List<int> nameOrder;
        byte[] nameData = Member(fullRom, 227119616L, 129876, "itemname_en");
        cleanNames = ReadItemNames(nameData, out rawNames, out nameOrder);

        string[] cats = new string[] { "w", "s", "b", "u", "h", "a", "l", "d", "t" };
        int[] expect = new int[] { 268, 45, 183, 85, 132, 78, 101, 52, 234 };
        long[] tabOff = new long[] { 226589696L, 226527232L, 226420736L, 226570752L, 226476032L, 226403328L, 226505216L, 226460672L, 226537984L };
        int[] tabSize = new int[] { 53640, 10244, 39784, 18588, 28860, 17296, 21596, 11192, 32752 };
        string[] tabName = new string[] { "weapon", "shield", "body", "legwear", "head", "gloves", "footwear", "accessory", "tools" };

        Dictionary<int, DqixIrItem> itemsById = new Dictionary<int, DqixIrItem>();
        List<DqixIrItem> items = new List<DqixIrItem>();
        Dictionary<string, byte[]> tableData = new Dictionary<string, byte[]>();
        Dictionary<string, List<string>> tableNames = new Dictionary<string, List<string>>();
        Dictionary<string, int> tableCounts = new Dictionary<string, int>();
        Dictionary<int, byte[]> recordFirst12 = new Dictionary<int, byte[]>();
        Dictionary<int, int> codeCounts = new Dictionary<int, int>();
        int recordsTotal = 0, sellZero = 0, priced = 0;
        for (int ci = 0; ci < cats.Length; ci++)
        {
            string ch = cats[ci];
            byte[] d = Member(fullRom, tabOff[ci], tabSize[ci], "itemdt_" + ch + "_en");
            int n = U16(d, 0) & 0xFFF;
            int L = (int)U32(d, 8);
            int namesAt = (ch == "t" ? 32 : 64) * n + 100;
            Check(n == expect[ci], "itemdt_" + ch + ": head count " + n + " = " + expect[ci]);
            Check(namesAt + L == d.Length, "itemdt_" + ch + ": 64N+100+L == length (tools use 32N+100+L)");
            List<string> names = NamesBlock(d, namesAt, L);
            Check(names.Count == n, "itemdt_" + ch + ": names block holds N names (" + n + ")");
            tableData[ch] = d; tableNames[ch] = names; tableCounts[ch] = n;
            for (int i = 0; i < n; i++)
            {
                int p = 32 + 32 * i;
                int id = U16(d, p + 4), sell = U16(d, p + 6), code = U16(d, p + 8);
                int graphicAt = p - 4;
                uint graphicWord = U32u(d, graphicAt);
                if (!cleanNames.ContainsKey(id)) throw new InvalidDataException("itemdt_" + ch + " id " + id + " has no name");
                if (itemsById.ContainsKey(id)) throw new InvalidDataException("duplicate item id " + id);
                DqixIrItem it = new DqixIrItem();
                it.Id = id; it.Cat = ch; it.RecordIndex = i; it.RecordOffset = p;
                it.Sell = sell; it.Code = code; it.Buy = BuyFromCode(sell, code);
                it.GraphicOffset = graphicAt; it.GraphicWord = graphicWord;
                it.GraphicMale = (int)(graphicWord & 0x3FF); it.GraphicFemale = (int)((graphicWord >> 10) & 0x3FF);
                it.GraphicLetter = (char)((graphicWord >> 20) & 0xFF);
                if (it.Buy >= 0) priced++;
                if (sell == 0) sellZero++;
                if (code == 0 && sell == 0) { }
                int seen; codeCounts.TryGetValue(code, out seen); codeCounts[code] = seen + 1;
                itemsById[id] = it; items.Add(it);
                byte[] head = new byte[12];
                Buffer.BlockCopy(d, p, head, 0, 12);
                recordFirst12[id] = head;
                recordsTotal++;
            }
        }
        Check(recordsTotal == 1178 && itemsById.Count == 1178, "nine item tables hold 1,178 unique records joining itemname");
        foreach (int id in nameOrder) if (!itemsById.ContainsKey(id)) throw new InvalidDataException("itemname id " + id + " has no item record");
        Check(itemsById.ContainsKey(22000) && itemsById[22000].Cat == "t" && itemsById[22000].Sell == 4 && itemsById[22000].Code == 0xFFFF && itemsById[22000].Buy == 8, "medicinal herb 22000 sell 4, code 0xFFFF, buy 8");
        Check(itemsById[20004].Sell == 15 && itemsById[20004].Code == 0xFFFC && itemsById[20004].Buy == 150, "copper sword 20004 sell 15, code 0xFFFC, buy 150 (disproves sell=buy/2=75)");
        Check(itemsById[20005].Sell == 120 && itemsById[20005].Buy == 240, "soldier's sword 20005 sell 120, buy 240");
        Check(itemsById[20000].Sell == 3700 && itemsById[20000].Buy == 7400, "warrior's sword 20000 sell 3700, buy 7400");
        Check(itemsById[20007].Sell == 1900 && itemsById[20007].Buy == 3800, "steel broadsword 20007 sell 1900, buy 3800");
        Check(itemsById[20008].Sell == 3450 && itemsById[20008].Buy == 6900, "gigasteel broadsword 20008 sell 3450, buy 6900");
        Check(itemsById[12170].Sell == 26000 && itemsById[12170].Code == 0 && itemsById[12170].Buy == -1, "wonder helm 12170 sell 26000, code 0, no shop buy price");
        Check(itemsById[20500].Sell == 8 && itemsById[20500].Code == 85 && itemsById[20500].Buy == 85, "bamboo lance 20500 sell 8, literal buy 85 (disproves sell=buy/2=42)");
        Check(itemsById[20512].Sell == 6600 && itemsById[20512].Buy == 11200, "halberd 20512 sell 6600, literal buy 11200");
        Check(itemsById[20516].Sell == 18000 && itemsById[20516].Buy == 39000, "hero spear 20516 sell 18000, literal buy 39000");
        Check(itemsById[20407].Sell == 7800 && itemsById[20407].Buy == 15800, "lightning conductor 20407 sell 7800, literal buy 15800");
        Check(itemsById[20403].Sell == 12 && itemsById[20403].Buy == 120, "oak staff 20403 sell 12, code 0xFFFC, buy 120");
        Check(itemsById[20300].Sell == 48 && itemsById[20300].Code == 0xFFFD && itemsById[20300].Buy == 95, "leather whip 20300 sell 48, code 0xFFFD, buy 95");
        int cFFFF, cFFFE, cFFFD, cFFFC, cZero, cLit;
        codeCounts.TryGetValue(0xFFFF, out cFFFF); codeCounts.TryGetValue(0xFFFE, out cFFFE); codeCounts.TryGetValue(0xFFFD, out cFFFD);
        codeCounts.TryGetValue(0xFFFC, out cFFFC); codeCounts.TryGetValue(0, out cZero);
        cLit = 0; foreach (KeyValuePair<int, int> kv in codeCounts) if (kv.Key != 0 && kv.Key != 0xFFFF && kv.Key != 0xFFFE && kv.Key != 0xFFFD && kv.Key != 0xFFFC) cLit += kv.Value;
        Check(cFFFF == 731 && cFFFE == 4 && cFFFD == 2 && cFFFC == 108 && cZero == 329 && cLit == 4, "price codes: 0xFFFF 731, 0xFFFE 4, 0xFFFD 2, 0xFFFC 108, literal 4, zero 329");
        Check(sellZero == 140 && priced == 849, "sell word 0 on 140 items; priced (code != 0) 849 of 1,178");
        // action words on tools and weapons
        byte[] tdata = tableData["t"];
        int atHerb = RecordOffset(tdata, 234, 22000);
        Check(U16(tdata, atHerb) == 255 && U16(tdata, atHerb + 2) == 255, "medicinal herb actions = 255,255");
        int atWing = RecordOffset(tdata, 234, 22019);
        Check(U16(tdata, atWing) == 261 && U16(tdata, atWing + 2) == 252, "chimaera wing actions = 261,252");
        int atCopper = RecordOffset(tableData["w"], 268, 20004);
        Check(U16(tableData["w"], atCopper) == 252 && U16(tableData["w"], atCopper + 2) == 252, "copper sword actions = 252,252");
        int act252 = 0;
        for (int i = 0; i < 234; i++) { int p = 32 + 32 * i; if (U16(tdata, p) == 252 && U16(tdata, p + 2) == 252) act252++; }
        Check(act252 == 159, "159 of 234 tools carry actions 252,252");

        // ---- equipment stats ----------------------------------------------------------------
        int styleCandidateRows = 0, noscarStyleCandidate = -1;
        Dictionary<string, int[]> statsAnchors = new Dictionary<string, int[]>();
        // category -> [nameIndex? handled separately]. Read rows and verify anchors.
        for (int ci = 0; ci < 8; ci++)
        {
            string ch = cats[ci];
            byte[] d = tableData[ch];
            int n = tableCounts[ch];
            List<string> names = tableNames[ch];
            Dictionary<string, int> rowByName = new Dictionary<string, int>();
            for (int k = 0; k < n; k++) if (!rowByName.ContainsKey(names[k])) rowByName[names[k]] = k;
            uint[] rows = new uint[n * 8];
            for (int k = 0; k < n; k++)
            {
                int at = 32 * n + 32 * k;
                uint w0 = U32u(d, at), w1 = U32u(d, at + 4), w2 = U32u(d, at + 8), w3 = U32u(d, at + 12);
                uint w4 = U32u(d, at + 16), w5 = U32u(d, at + 20), w6 = U32u(d, at + 24), w7 = U32u(d, at + 28);
                rows[k * 8] = w0; rows[k * 8 + 1] = w1; rows[k * 8 + 2] = w2; rows[k * 8 + 3] = w3;
                rows[k * 8 + 4] = w4; rows[k * 8 + 5] = w5; rows[k * 8 + 6] = w6; rows[k * 8 + 7] = w7;
                int kind = (int)((w3 >> 7) & 0xF);
                if (ch == "w") { if (kind < 1 || kind > 12) throw new InvalidDataException("weapon kind out of range on row " + k); }
                if (ch == "s" && kind != 13) throw new InvalidDataException("shield kind not 13 on row " + k);
                string nm = names[k];
                DqixIrItem mapped = null;
                foreach (int id in nameOrder) if (cleanNames[id] == nm) { mapped = itemsById[id]; break; }
                if (mapped == null || mapped.Cat != ch) throw new InvalidDataException("stats row " + k + " of " + ch + " has no item record: " + nm);
                if (mapped.HasStats) throw new InvalidDataException("item " + mapped.Id + " assigned stats twice");
                mapped.HasStats = true;
                if (k > 0 && ((w0 >> 20) & 0x3FF) != 0)
                {
                    styleCandidateRows++;
                    if (mapped.Id == 18054) noscarStyleCandidate = (int)((w0 >> 20) & 0x3FF);
                }
                mapped.Attack = (int)(w5 & 0x3FF); mapped.Defence = (int)((w5 >> 10) & 0x3FF);
                mapped.Block = (int)(w6 & 0x3FF); mapped.Evasion = (int)((w6 >> 10) & 0x3FF); mapped.Critical = (int)((w6 >> 20) & 0x3FF);
                mapped.Deftness = (int)(w7 & 0x3FF); mapped.Agility = (int)((w7 >> 10) & 0x3FF); mapped.MagicalMight = (int)((w7 >> 20) & 0x3FF);
                mapped.WeaponKind = kind; mapped.Vocations = (int)(w4 & 0xFFF); mapped.Coup = (int)((w4 >> 20) & 0x7F);
                mapped.Male = (w4 & (1u << 27)) != 0; mapped.Female = (w4 & (1u << 28)) != 0;
                statsAnchors[ch + ":" + nm] = new int[] { k, mapped.Id };
            }
            if (ch == "w")
            {
                Check(Attack(rows, rowByName, "copper sword") == 7, "attack copper sword = 7 (weapons stats row 0)");
                Check(Attack(rows, rowByName, "soldier's sword") == 13, "attack soldier's sword = 13 (row 1)");
                Check(Attack(rows, rowByName, "warrior's sword") == 63, "attack warrior's sword = 63 (row 2)");
                Check(Attack(rows, rowByName, "steel broadsword") == 45, "attack steel broadsword = 45 (row 6)");
                Check(Attack(rows, rowByName, "gigasteel broadsword") == 62, "attack gigasteel broadsword = 62 (row 7)");
            }
            if (ch == "b")
            {
                Check(Defence(rows, rowByName, "leather armour") == 6, "defence leather armour = 6");
                Check(Defence(rows, rowByName, "heavy armour") == 35, "defence heavy armour = 35");
            }
            if (ch == "h")
            {
                Check(Defence(rows, rowByName, "iron helmet") == 11, "defence iron helmet = 11");
                Check(Defence(rows, rowByName, "gigasteel helmet") == 19, "defence gigasteel helmet = 19");
            }
            if (ch == "s")
            {
                Check(Defence(rows, rowByName, "pot lid") == 1 && Block(rows, rowByName, "bronze shield") == 5 && Block(rows, rowByName, "silver platter") == 10 && Block(rows, rowByName, "gold platter") == 20,
                    "shield defence pot lid = 1; block bronze 5, silver platter 10, gold platter 20");
            }
        }
        int withStats = 0; foreach (DqixIrItem it in items) if (it.HasStats) withStats++;
        Check(withStats == 944, "944 of 1,178 items have a stats entry (all equipment); 234 tools do not");

        // ---- equipment archive asset role (chara_pc.gp2 / chara_pd.gp2 member list) ------------
        byte[] fatHeader = ReadAt(fullRom, 0x48, 8);
        long fatOffset = U32(fatHeader, 0), fatSize = (long)U32(fatHeader, 4);
        byte[] pcArchive = FatFile(fullRom, fatOffset, fatSize, 6449);
        byte[] pdArchive = FatFile(fullRom, fatOffset, fatSize, 6450);
        string pcArchiveSha = Sha256Data(pcArchive), pdArchiveSha = Sha256Data(pdArchive);
        List<MemberInfo> pcMembers = GpcIndex(pcArchive);
        List<MemberInfo> pdMembers = GpcIndex(pdArchive);
        Dictionary<string, MemberInfo> pcByName = new Dictionary<string, MemberInfo>();
        foreach (MemberInfo m in pcMembers)
        {
            if (pcByName.ContainsKey(m.Name)) throw new InvalidDataException("duplicate chara_pc member " + m.Name);
            pcByName[m.Name] = m;
        }
        Dictionary<string, MemberInfo> pdByName = new Dictionary<string, MemberInfo>();
        foreach (MemberInfo m in pdMembers)
        {
            if (pdByName.ContainsKey(m.Name)) throw new InvalidDataException("duplicate chara_pd member " + m.Name);
            pdByName[m.Name] = m;
        }
        Check(pcArchiveSha == "7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5" && pcMembers.Count == 1373
            && pdArchiveSha == "4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26" && pdMembers.Count == 1385,
            "chara_pc.gp2 (fat:6449, SHA-256 7e1e...1df5, 1,373 members) and chara_pd.gp2 (fat:6450, SHA-256 4a12...3f26, 1,385 members) archive identities match");
        int roleDedicated = 0, roleSeparate = 0, roleTexture = 0, roleNoModel = 0, roleUnknown = 0, roleMenuModelRows = 0, roleNoModelAbsenceOk = 0;
        foreach (DqixIrItem it in items)
        {
            if (!it.HasStats) continue;
            List<string> stems = new List<string>();
            string maleStem = GraphicRef('p', it.GraphicLetter, it.GraphicMale);
            string femaleStem = GraphicRef('p', it.GraphicLetter, it.GraphicFemale);
            stems.Add(maleStem);
            if (femaleStem != maleStem) stems.Add(femaleStem);
            bool otherExt = false;
            foreach (string stem in stems)
            {
                it.SelectorBases.Add(stem);
                string modelName = stem + ".nsbmd", texName = stem + ".nsbtx";
                string menuName = "d_" + stem.Substring(2) + ".nsbmd";
                if (pcByName.ContainsKey(modelName)) it.FieldModelMembers.Add(modelName);
                if (pcByName.ContainsKey(texName)) it.FieldTextureMembers.Add(texName);
                if (pdByName.ContainsKey(menuName)) it.MenuModelMembers.Add(menuName);
                foreach (string key in pcByName.Keys)
                {
                    if (key.StartsWith(stem + ".", StringComparison.Ordinal) && key != modelName && key != texName) otherExt = true;
                }
            }
            bool anyModel = it.FieldModelMembers.Count > 0, allModel = stems.Count > 0 && it.FieldModelMembers.Count == stems.Count;
            bool anyTex = it.FieldTextureMembers.Count > 0, allTex = stems.Count > 0 && it.FieldTextureMembers.Count == stems.Count;
            if (!otherExt && allModel && !anyTex)
            {
                if (it.Cat == "b") { it.AssetRole = "dedicated_model_present"; roleDedicated++; }
                else { it.AssetRole = "separate_geometry"; roleSeparate++; }
                it.AssetRoleStatus = "verified_archive_member";
            }
            else if (!otherExt && !anyModel && allTex)
            {
                it.AssetRole = "texture_only"; roleTexture++; it.AssetRoleStatus = "verified_archive_member";
            }
            else if (!otherExt && !anyModel && !anyTex && it.MenuModelMembers.Count == 0)
            {
                bool absent = true;
                foreach (string stem in stems)
                {
                    string prefixP = stem + ".", prefixD = "d_" + stem.Substring(2) + ".";
                    foreach (string key in pcByName.Keys) if (key.StartsWith(prefixP, StringComparison.Ordinal)) absent = false;
                    foreach (string key in pdByName.Keys) if (key.StartsWith(prefixD, StringComparison.Ordinal)) absent = false;
                }
                if (absent) { it.AssetRole = "no_dedicated_model"; it.AssetRoleStatus = "verified_archive_absence"; roleNoModel++; roleNoModelAbsenceOk++; }
                else { it.AssetRole = "unknown"; it.AssetRoleStatus = "unknown"; roleUnknown++; }
            }
            else { it.AssetRole = "unknown"; it.AssetRoleStatus = "unknown"; roleUnknown++; }
            if (stems.Count > 0 && it.MenuModelMembers.Count == stems.Count) roleMenuModelRows++;
        }
        Check(roleDedicated == 183 && roleSeparate == 530 && roleTexture == 179 && roleNoModel == 52 && roleUnknown == 0 && roleMenuModelRows == 892,
            "asset role rule checked on all 944 equipment rows: dedicated_model_present 183 (body p_b<nnn>.nsbmd), separate_geometry 530 (weapon/shield/head/legwear p_<letter><nnn>.nsbmd), texture_only 179 (gloves/footwear p_<letter><nnn>.nsbtx only), no_dedicated_model 52 (accessory p_c<nnn> absent), unknown 0; 892 rows have menu d_<letter><nnn>.nsbmd");
        Check(roleNoModel == 52 && roleNoModelAbsenceOk == 52,
            "no_dedicated_model applies to all 52 accessory rows: no p_c<nnn>.* member in chara_pc.gp2 and no d_c<nnn>.* member in chara_pd.gp2");
        int[] ruleSampleIds = new int[] {
            19050, 20103, 20402, 20619,  21004, 21092, 21281, 21298,  13000, 13161, 13301, 13515,  16093, 16216, 16243, 16290,
            12180, 12296, 12432, 12797,  15001, 15023, 15042, 15108,  17091, 17119, 17179, 17395,  18001, 18014, 18027, 18043 };
        string[] ruleSampleModels = new string[] {
            "p_w050", "p_w101", "p_w402", "p_w618",  "p_s004", "p_s092", "p_s281", "p_s298",  "p_b000", "p_b161", "p_b301", "p_b515",  "p_p093", "p_p216", "p_p243", "p_p290",
            "p_m180", "p_m295", "p_m313", "p_m797",  "p_g001", "p_g023", "p_g091", "p_g105",  "p_r091", "p_r119", "p_r179", "p_r391",  "p_c001", "p_c014", "p_c027", "p_c043" };
        string[] ruleSampleRoles = new string[] {
            "separate_geometry", "separate_geometry", "separate_geometry", "separate_geometry",  "separate_geometry", "separate_geometry", "separate_geometry", "separate_geometry",  "dedicated_model_present", "dedicated_model_present", "dedicated_model_present", "dedicated_model_present",  "separate_geometry", "separate_geometry", "separate_geometry", "separate_geometry",
            "separate_geometry", "separate_geometry", "separate_geometry", "separate_geometry",  "texture_only", "texture_only", "texture_only", "texture_only",  "texture_only", "texture_only", "texture_only", "texture_only",  "no_dedicated_model", "no_dedicated_model", "no_dedicated_model", "no_dedicated_model" };
        int ruleSampleBad = 0; HashSet<char> ruleSampleLetters = new HashSet<char>();
        for (int i = 0; i < ruleSampleIds.Length; i++)
        {
            DqixIrItem it = Item(itemsById, ruleSampleIds[i]);
            string stem = GraphicRef('p', it.GraphicLetter, it.GraphicMale);
            string menuName = "d_" + stem.Substring(2) + ".nsbmd";
            string role = ruleSampleRoles[i];
            bool ok = stem == ruleSampleModels[i] && it.AssetRole == role && it.SelectorBases.Contains(stem);
            if (ok && role == "texture_only")
                ok = it.FieldModelMembers.Count == 0 && it.FieldTextureMembers.Contains(stem + ".nsbtx") && pcByName.ContainsKey(stem + ".nsbtx") && !pcByName.ContainsKey(stem + ".nsbmd") && it.MenuModelMembers.Contains(menuName) && pdByName.ContainsKey(menuName);
            else if (ok && role == "no_dedicated_model")
                ok = it.FieldModelMembers.Count == 0 && it.FieldTextureMembers.Count == 0 && it.MenuModelMembers.Count == 0 && !pcByName.ContainsKey(stem + ".nsbmd") && !pcByName.ContainsKey(stem + ".nsbtx") && !pdByName.ContainsKey(menuName);
            else if (ok)
                ok = it.FieldModelMembers.Contains(stem + ".nsbmd") && pcByName.ContainsKey(stem + ".nsbmd") && !pcByName.ContainsKey(stem + ".nsbtx") && it.MenuModelMembers.Contains(menuName) && pdByName.ContainsKey(menuName);
            if (!ok) ruleSampleBad++;
            ruleSampleLetters.Add(it.GraphicLetter);
        }
        Check(ruleSampleBad == 0 && ruleSampleIds.Length == 32 && ruleSampleLetters.Count == 8,
            "asset role rule checked by name on 32 new rows across all 8 letter classes (4 each): p_w050/p_w101/p_w402/p_w618, p_s004/p_s092/p_s281/p_s298, p_b000/p_b161/p_b301/p_b515, p_p093/p_p216/p_p243/p_p290, p_m180/p_m295/p_m313/p_m797, p_g001/p_g023/p_g091/p_g105, p_r091/p_r119/p_r179/p_r391, p_c001/p_c014/p_c027/p_c043");

        // ---- tools: model-archive role and icon archive coverage (data/ani) -------------------
        long iconFatOffset, iconFatSize;
        Dictionary<string, int> romPaths = ReadFntPaths(fullRom, out iconFatOffset, out iconFatSize);
        Dictionary<string, int> aniSprites = new Dictionary<string, int>();
        foreach (KeyValuePair<string, int> kv in romPaths)
        {
            if (!kv.Key.StartsWith("data/ani/d_i", StringComparison.Ordinal) || !kv.Key.EndsWith(".spr", StringComparison.Ordinal)) continue;
            string name = kv.Key.Substring(kv.Key.LastIndexOf('/') + 1);
            if (aniSprites.ContainsKey(name)) throw new InvalidDataException("duplicate ani icon member " + name);
            FatCheck(fullRom, iconFatOffset, iconFatSize, kv.Value);
            aniSprites[name] = kv.Value;
        }
        int pathI125 = 0, pathI126 = 0;
        foreach (string path in romPaths.Keys)
        {
            if (path.IndexOf("i125", StringComparison.OrdinalIgnoreCase) >= 0) pathI125++;
            if (path.IndexOf("i126", StringComparison.OrdinalIgnoreCase) >= 0) pathI126++;
        }
        List<string> nearestI125 = NearestIconNames(aniSprites, 125), nearestI126 = NearestIconNames(aniSprites, 126);
        Check(romPaths.Count == 7481 && aniSprites.Count == 240 && !aniSprites.ContainsKey("d_i125.spr") && !aniSprites.ContainsKey("d_i126.spr") && pathI125 == 0 && pathI126 == 0
            && aniSprites.ContainsKey("d_i124.spr") && aniSprites.ContainsKey("d_i127.spr") && aniSprites.ContainsKey("d_i128.spr"),
            "icon archive data/ani (NDS FNT, 7,481 named paths; FAT ranges checked) holds 240 d_i<nnn>.spr sprites; d_i125.spr and d_i126.spr are absent; no path contains i125/i126; nearest neighbours d_i124.spr, d_i127.spr and d_i128.spr exist");
        int pcPiMembers = 0, pdDiMembers = 0;
        foreach (string key in pcByName.Keys) if (key.StartsWith("p_i", StringComparison.Ordinal)) pcPiMembers++;
        foreach (string key in pdByName.Keys) if (key.StartsWith("d_i", StringComparison.Ordinal)) pdDiMembers++;
        int toolRoleRows = 0, toolRoleNoModel = 0, toolRoleUnknown = 0, toolIconPresent = 0, toolIconAbsent = 0, toolIconUnknown = 0;
        HashSet<string> toolReferencedIcons = new HashSet<string>();
        foreach (DqixIrItem it in items)
        {
            if (it.Cat != "t") continue;
            toolRoleRows++;
            List<string> stems = new List<string>();
            string maleStem = GraphicRef('p', it.GraphicLetter, it.GraphicMale);
            string femaleStem = GraphicRef('p', it.GraphicLetter, it.GraphicFemale);
            stems.Add(maleStem); if (femaleStem != maleStem) stems.Add(femaleStem);
            bool selectorsAbsent = true;
            foreach (string stem in stems)
            {
                string pPrefix = stem + ".", dPrefix = "d_" + stem.Substring(2) + ".";
                foreach (string key in pcByName.Keys) if (key.StartsWith(pPrefix, StringComparison.Ordinal)) selectorsAbsent = false;
                foreach (string key in pdByName.Keys) if (key.StartsWith(dPrefix, StringComparison.Ordinal)) selectorsAbsent = false;
            }
            if (selectorsAbsent) { it.AssetRole = "no_dedicated_model"; it.AssetRoleStatus = "verified_archive_absence"; toolRoleNoModel++; }
            else { it.AssetRole = "unknown"; it.AssetRoleStatus = "unknown"; toolRoleUnknown++; }
            string iconName = "d_" + it.GraphicLetter + it.GraphicMale.ToString("000", Inv) + ".spr";
            string iconName2 = "d_" + it.GraphicLetter + it.GraphicFemale.ToString("000", Inv) + ".spr";
            it.IconMember = iconName;
            bool p1 = aniSprites.ContainsKey(iconName), p2 = aniSprites.ContainsKey(iconName2);
            if (p1 && (iconName2 == iconName || p2))
            {
                it.IconStatus = "present"; it.IconFileId = aniSprites[iconName]; toolIconPresent++;
                toolReferencedIcons.Add(iconName); toolReferencedIcons.Add(iconName2);
            }
            else if (!p1 && !p2)
            {
                it.IconStatus = "absent"; toolIconAbsent++;
                it.IconNearest = NearestIconNames(aniSprites, it.GraphicMale);
                toolReferencedIcons.Add(iconName); toolReferencedIcons.Add(iconName2);
            }
            else { it.IconStatus = "unknown"; toolIconUnknown++; }
        }
        List<string> toolUnreferenced = new List<string>();
        foreach (string key in aniSprites.Keys) if (!toolReferencedIcons.Contains(key)) toolUnreferenced.Add(key);
        toolUnreferenced.Sort(StringComparer.Ordinal);
        Check(pcPiMembers == 0 && pdDiMembers == 0 && toolRoleRows == 234 && toolRoleNoModel == 234 && toolRoleUnknown == 0,
            "tool asset role checked on all 234 rows: no p_i<nnn> member in chara_pc.gp2 and no d_i<nnn> member in chara_pd.gp2 (0 p_i and 0 d_i members total); role no_dedicated_model 234, Unknown 0; tool art is 2D sprite icons in data/ani, not chara_pc.gp2/chara_pd.gp2");
        Check(toolIconPresent == 232 && toolIconAbsent == 2 && toolIconUnknown == 0 && toolUnreferenced.Count == 8
            && String.Join(",", toolUnreferenced.ToArray()) == "d_i127.spr,d_i128.spr,d_i215.spr,d_i236.spr,d_i245.spr,d_i248.spr,d_i252.spr,d_i254.spr",
            "tool icon coverage: 232/234 tool rows resolve d_i<nnn>.spr in data/ani; 2 absent (d_i125.spr, d_i126.spr), 0 Unknown; 8 present d_i sprites are not referenced by any item: d_i127/d_i128/d_i215/d_i236/d_i245/d_i248/d_i252/d_i254");
        DqixIrItem tool125 = Item(itemsById, 22125), tool126 = Item(itemsById, 22126), tool22000 = Item(itemsById, 22000), tool22124 = Item(itemsById, 22124), tool22129 = Item(itemsById, 22129);
        List<string> expectedI125 = new List<string>(new string[] { "d_i124.spr", "d_i123.spr", "d_i127.spr", "d_i122.spr", "d_i128.spr" });
        List<string> expectedI126 = new List<string>(new string[] { "d_i127.spr", "d_i124.spr", "d_i128.spr", "d_i123.spr", "d_i129.spr" });
        Check(tool125.AssetRole == "no_dedicated_model" && tool125.IconStatus == "absent" && SameStringList(tool125.IconNearest, expectedI125)
            && tool126.AssetRole == "no_dedicated_model" && tool126.IconStatus == "absent" && SameStringList(tool126.IconNearest, expectedI126)
            && tool22000.IconMember == "d_i000.spr" && tool22000.IconStatus == "present" && tool22000.IconFileId == 384
            && tool22124.IconMember == "d_i124.spr" && tool22124.IconStatus == "present" && tool22124.IconFileId == 491
            && tool22129.IconMember == "d_i129.spr" && tool22129.IconStatus == "present" && tool22129.IconFileId == 494,
            "missing tool icons proved by name: 22125 selectors p_i125, d_i125.spr absent, nearest d_i124/d_i123/d_i127/d_i122/d_i128; 22126 selectors p_i126, d_i126.spr absent, nearest d_i127/d_i124/d_i128/d_i123/d_i129; present samples d_i000.spr (tool 22000), d_i124.spr (22124), d_i129.spr (22129)");

        // ---- equipment visual selector (item record +0x0C) and Style evidence -----------------
        int visualRows = 0, visualUnusedHighBad = 0;
        Dictionary<char, int> visualCategoryLetters = new Dictionary<char, int>();
        foreach (DqixIrItem it in items)
        {
            if (!it.HasStats) continue;
            visualRows++;
            if (((it.GraphicWord >> 28) & 0xF) != 0) visualUnusedHighBad++;
            int seen; visualCategoryLetters.TryGetValue(it.GraphicLetter, out seen); visualCategoryLetters[it.GraphicLetter] = seen + 1;
            if (it.GraphicOffset != 28 + 32 * it.RecordIndex) throw new InvalidDataException("graphic word offset mismatch on item " + it.Id);
        }
        char[] visualExpectedLetters = new char[] { 'w', 's', 'b', 'p', 'm', 'g', 'r', 'c' };
        int[] visualExpectedCounts = new int[] { 268, 45, 183, 85, 132, 78, 101, 52 };
        bool visualLettersOk = visualCategoryLetters.Count == 8;
        for (int i = 0; i < visualExpectedLetters.Length; i++)
        {
            int got; visualCategoryLetters.TryGetValue(visualExpectedLetters[i], out got);
            if (got != visualExpectedCounts[i]) visualLettersOk = false;
        }
        Check(visualRows == 944 && visualUnusedHighBad == 0 && visualLettersOk,
            "visual selector at item record +0x0C: 944 equipment rows decode to category letters w268 s45 b183 p85 m132 g78 r101 c52; bits 28-31 are 0 on all");
        int[] sampleAssemblyIds = new int[] { 20024, 21009, 12193, 13162, 15286, 16256, 17120, 18000 };
        string[] sampleAssemblyModels = new string[] { "p_w024", "p_s009", "p_m193", "p_b162", "p_g286", "p_p256", "p_r120", "p_c000" };
        int sampleAssemblyBad = 0;
        for (int i = 0; i < sampleAssemblyIds.Length; i++)
        {
            DqixIrItem it = itemsById[sampleAssemblyIds[i]];
            if (GraphicRef('p', it.GraphicLetter, it.GraphicMale) != sampleAssemblyModels[i]
                || GraphicRef('p', it.GraphicLetter, it.GraphicFemale) != sampleAssemblyModels[i]) sampleAssemblyBad++;
        }
        Check(sampleAssemblyBad == 0, "visual selector agrees with all 8 character-assembly samples: rusty sword p_w024, rusty shield p_s009, Alefgard helm p_m193, dragon warrior armour p_b162, gloves p_g286, trousers p_p256, celestial shoes p_r120, strength ring p_c000");
        int[] visualCheckedIds = new int[] {
            20000, 20004, 20005, 20007, 20008, 20017, 20020, 20024,
            21000, 21001, 21002, 21003, 21009, 21010, 21011,
            13001, 13007, 13031, 13097, 13100, 13101, 13162, 13193, 13300 };
        string[] visualCheckedWords = new string[] {
            "0x07700000", "0x07701004", "0x07701405", "0x07701806", "0x07701806", "0x07704411", "0x07704C13", "0x07706018",
            "0x07300000", "0x07300401", "0x07300802", "0x07300C03", "0x07302409", "0x0730280A", "0x0730280A",
            "0x06200401", "0x06202007", "0x06207C1F", "0x06218461", "0x06219064", "0x06219465", "0x062288A2", "0x062304C1", "0x0624B12C" };
        int[] visualCheckedMale = new int[] { 0, 4, 5, 6, 6, 17, 19, 24, 0, 1, 2, 3, 9, 10, 10, 1, 7, 31, 97, 100, 101, 162, 193, 300 };
        int[] visualCheckedFemale = new int[] { 0, 4, 5, 6, 6, 17, 19, 24, 0, 1, 2, 3, 9, 10, 10, 1, 8, 31, 97, 100, 101, 162, 193, 300 };
        char[] visualCheckedLetters = new char[] { 'w','w','w','w','w','w','w','w','s','s','s','s','s','s','s','b','b','b','b','b','b','b','b','b' };
        int visualCheckedBad = 0;
        for (int i = 0; i < visualCheckedIds.Length; i++)
        {
            DqixIrItem it = itemsById[visualCheckedIds[i]];
            if (Hex(it.GraphicWord) != visualCheckedWords[i] || it.GraphicMale != visualCheckedMale[i] || it.GraphicFemale != visualCheckedFemale[i] || it.GraphicLetter != visualCheckedLetters[i]) visualCheckedBad++;
        }
        Check(visualCheckedIds.Length == 24 && visualCheckedBad == 0,
            "visual selector checked on 24 rows (8 weapons, 7 shields, 9 body): exact word, male/female graphic number and record letter match the item record bytes");
        Check(itemsById[13007].GraphicMale == 7 && itemsById[13007].GraphicFemale == 8 && GraphicRef('p', 'b', 7) == "p_b007" && GraphicRef('p', 'b', 8) == "p_b008",
            "visual selector has separate male/female graphic numbers: celestial suit 13007 male 7 -> p_b007, female 8 -> p_b008");
        Check(styleCandidateRows == 8 && noscarStyleCandidate == 60,
            "Style has no decoded item field: 8 non-overlap rows carry raw stats word0 bits20-29; Noscar 18054 raw candidate = 60; trace 0x02083e28 before asserting any Style value");

        // ---- itemsort -----------------------------------------------------------------------
        byte[] sortData = Member(fullRom, 227249664L, 63032, "itemsort_en");
        List<TagRec> sortRecs = Tagged(sortData);
        Check(U32(sortData, 0) == 1181, "itemsort header count = 1,181 (3 meta + 1,178 records)");
        Dictionary<int, long[]> sortById = new Dictionary<int, long[]>();
        int sortTag67 = 0;
        foreach (TagRec r in sortRecs)
        {
            if (r.Tag != 0x67) continue;
            sortTag67++;
            if (r.Values.Length != 5) throw new InvalidDataException("itemsort record with " + r.Values.Length + " values");
            sortById[(int)r.Values[0]] = r.Values;
        }
        Check(sortTag67 == 1178 && sortById.Count == 1178, "itemsort: 1,178 tag-0x67 5-value records");
        Dictionary<int, int> sortCatCounts = new Dictionary<int, int>();
        HashSet<int> bag = new HashSet<int>(), alpha = new HashSet<int>();
        foreach (KeyValuePair<int, long[]> kv in sortById)
        {
            int id = kv.Key; long[] v = kv.Value;
            if (!itemsById.ContainsKey(id)) throw new InvalidDataException("itemsort id " + id + " has no item");
            DqixIrItem it = itemsById[id];
            it.BagOrder = (int)v[1]; it.AlphaRank = (int)v[2]; it.SortCategory = (int)v[3]; it.Subtype = (int)v[4];
            bag.Add(it.BagOrder); alpha.Add(it.AlphaRank);
            int seen; sortCatCounts.TryGetValue(it.SortCategory, out seen); sortCatCounts[it.SortCategory] = seen + 1;
            int expectedSortCat = it.Cat == "t" ? (it.SortCategory == 8 || it.SortCategory == 9 ? it.SortCategory : -1) : Array.IndexOf(cats, it.Cat);
            if (expectedSortCat != it.SortCategory) throw new InvalidDataException("itemsort category " + it.SortCategory + " mismatches item table " + it.Cat + " for " + id);
        }
        Check(bag.Count == 1178 && !bag.Contains(727) && !bag.Contains(728) && bag.Contains(9998) && bag.Contains(9999), "itemsort bag order: 1..1178 except 727,728, plus 9998 and 9999");
        Check(itemsById[22125].BagOrder == 9998 && itemsById[22126].BagOrder == 9999, "itemsort bag order 9998 = mimic stone 22125, 9999 = blarney stone 22126");
        Check(alpha.Count == 1178 && alpha.Contains(1) && alpha.Contains(1178), "itemsort alpha rank is a permutation of 1..1178");
        Check(sortCatCounts.Count == 10 && sortCatCounts[0] == 268 && sortCatCounts[1] == 45 && sortCatCounts[2] == 183 && sortCatCounts[3] == 85 && sortCatCounts[4] == 132 && sortCatCounts[5] == 78 && sortCatCounts[6] == 101 && sortCatCounts[7] == 52 && sortCatCounts[8] == 146 && sortCatCounts[9] == 88,
            "itemsort category counts 268,45,183,85,132,78,101,52,146,88");

        // ---- itemexpl -----------------------------------------------------------------------
        byte[] explData = Member(fullRom, 226643456L, 186876, "itemexpl_en");
        int explCount = (int)(U32(explData, 0) & 0xFFF);
        int explPool = 4 + explCount * 8;
        Check(explCount == 1178 && explPool == 9428 && explData.Length == 75233, "itemexpl_en: 1,178 records, text pool at 9,428, length 75,233");
        List<int> explIds = new List<int>();
        int nonempty = 0, maxAbs = 0;
        for (int i = 0; i < explCount; i++)
        {
            int id = (int)U32(explData, 4 + i * 8);
            long off = U32(explData, 4 + i * 8 + 4);
            explIds.Add(id);
            if (!cleanNames.ContainsKey(id)) throw new InvalidDataException("itemexpl id " + id + " not in itemname");
            long abs = explPool + off;
            if (abs < explPool || abs >= explData.Length) throw new InvalidDataException("itemexpl text offset out of range");
            int at = (int)abs, end = at;
            while (end < explData.Length && explData[end] != 0) end++;
            if (end == at) throw new InvalidDataException("empty itemexpl description for " + id);
            nonempty++;
            if (at + (end - at) > maxAbs) maxAbs = at + (end - at);
            if (id == 12170) Check(Encoding.UTF8.GetString(explData, at, end - at).StartsWith("A holy helm that holds off confusion"), "itemexpl 12170 description starts 'A holy helm that holds off confusion'");
            if (id == 12180) Check(Encoding.UTF8.GetString(explData, at, end - at).StartsWith("Horned headgear for the wild at heart."), "itemexpl 12180 description starts 'Horned headgear for the wild at heart.'");
        }
        bool explSorted = true;
        for (int i = 0; i < explIds.Count; i++) if (explIds[i] != nameOrder[i]) { explSorted = false; break; }
        Check(explSorted && nonempty == 1178 && maxAbs <= explData.Length, "itemexpl: 1,178 records in itemname id order, all 1,178 descriptions non-empty");

        // ---- combined itemdt and itemdt_def -------------------------------------------------
        byte[] comb = Member(fullRom, 226167808L, 235128, "itemdt_en");
        int combN = U16(comb, 0) & 0xFFF;
        Check(combN == 1423 && comb.Length == 101500, "combined itemdt_en: 1,423 32-byte records, length 101,500");
        HashSet<int> combIds = new HashSet<int>();
        List<int> extraIds = new List<int>();
        int combJoined = 0, combSameHead = 0;
        for (int i = 0; i < combN; i++)
        {
            int p = 32 + 32 * i;
            int id = U16(comb, p + 4);
            if (!combIds.Add(id)) throw new InvalidDataException("duplicate combined item id " + id);
            if (itemsById.ContainsKey(id))
            {
                combJoined++;
                byte[] head = recordFirst12[id];
                bool same = true;
                for (int j = 0; j < 12; j++) if (comb[p + j] != head[j]) { same = false; break; }
                if (same) combSameHead++;
            }
            else extraIds.Add(id);
        }
        int combL = (int)U32(comb, 8);
        int combNamesAt = comb.Length - combL;
        Check(combJoined == 1178 && extraIds.Count == 245 && combSameHead == 1178, "combined itemdt_en: 1,178 named records with identical first 12 bytes + 245 unnamed records");
        Check(combL == 17816 && combNamesAt == 83684, "combined itemdt_en: names block 17,816 bytes at 83,684");
        Check(NamesBlock(comb, combNamesAt, combL).Count == 1178, "combined itemdt_en: names block holds 1,178 names");
        Check(combNamesAt == 32 + 32 * combN + 944 * 32 + 100 + 245 * 32 - 32, "combined layout: head+records+944 stats+100 gap+245 extra entries-32 overlap+names = length");
        byte[] wData = tableData["w"];
        int wN = tableCounts["w"];
        bool statsDup = true;
        for (int i = 32; i < wN * 32; i++) if (comb[32 * combN + i] != wData[32 * wN + i]) { statsDup = false; break; }
        Check(statsDup && U32u(comb, 32 * combN + 20) == U32u(wData, 32 * wN + 20), "combined itemdt_en: weapon stats entries 1..267 at 45,568 duplicate itemdt_w, and row 0 carries attack 7");
        byte[] def = Member(fullRom, 226471936L, 3632, "itemdt_def");
        int defN = U16(def, 0) & 0xFFF;
        Check(defN == 245 && def.Length == 15780 && U32(def, 8) == 0 && 64 * defN + 100 == def.Length, "itemdt_def: 245 records, 64N+100 == 15,780, names length 0");
        HashSet<int> defIds = new HashSet<int>();
        int defDiffId994 = 0, defDiffs = 0;
        for (int i = 0; i < defN; i++)
        {
            int p = 32 + 32 * i;
            int id = U16(def, p + 4);
            defIds.Add(id);
            if (cleanNames.ContainsKey(id)) throw new InvalidDataException("itemdt_def id joins itemname: " + id);
            int cp = -1;
            for (int j = 0; j < combN; j++) if (U16(comb, 32 + 32 * j + 4) == id) { cp = 32 + 32 * j; break; }
            if (cp < 0) throw new InvalidDataException("itemdt_def id " + id + " not in combined");
            bool diff = false;
            for (int j = 0; j < 32; j++) if (def[p + j] != comb[cp + j]) { diff = true; break; }
            if (diff) defDiffs++;
            if (id == 994) { defDiffId994 = 1; Check(U32(def, p + 12) == 159 && U32(comb, cp + 12) == 1103, "itemdt_def id 994 word +0x0C = 159 (combined 1103)"); }
        }
        Check(defIds.SetEquals(new HashSet<int>(extraIds)) && defDiffs == 245 && defDiffId994 == 1, "itemdt_def ids equal the 245 unnamed combined ids; all 245 records differ from combined");

        // ---- recipe table -------------------------------------------------------------------
        byte[] recipeData = Member(fullRom, 78144512L, 58124, "recipe_en");
        List<TagRec> recs = Tagged(recipeData);
        int tag66 = 0, tag67 = 0; long tag66Value = -1;
        List<DqixIrRecipe> recipes = new List<DqixIrRecipe>();
        Dictionary<int, DqixIrRecipe> recipeByNumber = new Dictionary<int, DqixIrRecipe>();
        foreach (TagRec r in recs)
        {
            if (r.Tag == 0x66) { tag66++; tag66Value = r.Values[0]; }
            else if (r.Tag == 0x67)
            {
                tag67++;
                if (r.Values.Length != 20) throw new InvalidDataException("recipe record with " + r.Values.Length + " values");
                long[] v = r.Values;
                DqixIrRecipe rr = new DqixIrRecipe();
                rr.Number = (int)v[0]; rr.Result = (int)v[1];
                rr.Ing[0] = (int)v[2]; rr.Count[0] = (int)v[3]; rr.Ing[1] = (int)v[4]; rr.Count[1] = (int)v[5]; rr.Ing[2] = (int)v[6]; rr.Count[2] = (int)v[7];
                rr.V8 = (int)v[8]; rr.Success = (int)v[9]; rr.V10 = (int)v[10]; rr.V11 = (int)v[11]; rr.V12 = (int)v[12]; rr.V13 = (int)v[13];
                rr.Category = (int)v[14]; rr.Subtype = (int)v[15];
                rr.Alchem = v[16] == 0xFFFFFFFF ? -1 : (int)v[16]; rr.Fallback = v[17] == 0xFFFFFFFF ? -1 : (int)v[17];
                rr.RankType = (int)v[18]; rr.RankName = (int)v[19];
                recipes.Add(rr); recipeByNumber[rr.Number] = rr;
            }
            else throw new InvalidDataException("unexpected tag in recipe table");
        }
        Check(recipeData.Length == 41392 && U32(recipeData, 0) == 471 && tag66 == 1 && tag66Value == 470 && tag67 == 470 && recipes.Count == 470, "recipe_en: 41,392 B, header 471 = 1 tag-0x66 (470) + 470 tag-0x67 recipes");
        bool[] numbersSeen = new bool[472];
        HashSet<int> results = new HashSet<int>();
        Dictionary<int, int> succ = new Dictionary<int, int>(), v8c = new Dictionary<int, int>(), v10c = new Dictionary<int, int>(), v11c = new Dictionary<int, int>(), v12c = new Dictionary<int, int>(), v13c = new Dictionary<int, int>();
        int catMatches = 0, subMatches = 0, ingredientLinks = 0, emptyTrailingOk = 0;
        foreach (DqixIrRecipe rr in recipes)
        {
            if (rr.Number < 1 || rr.Number > 471 || numbersSeen[rr.Number]) throw new InvalidDataException("bad/duplicate recipe number " + rr.Number);
            numbersSeen[rr.Number] = true;
            if (!cleanNames.ContainsKey(rr.Result)) throw new InvalidDataException("recipe result without name " + rr.Result);
            if (!results.Add(rr.Result)) throw new InvalidDataException("duplicate recipe result " + rr.Result);
            bool sawEmpty = false;
            for (int j = 0; j < 3; j++)
            {
                if (rr.Ing[j] == 0) { sawEmpty = true; continue; }
                if (sawEmpty) throw new InvalidDataException("recipe " + rr.Number + " has non-empty slot after empty slot");
                if (!cleanNames.ContainsKey(rr.Ing[j])) throw new InvalidDataException("recipe ingredient without name " + rr.Ing[j]);
                if (rr.Count[j] < 1) throw new InvalidDataException("recipe ingredient count < 1");
                ingredientLinks++;
            }
            emptyTrailingOk++;
            DqixIrItem resItem = itemsById[rr.Result];
            if (sortById.ContainsKey(rr.Result) && sortById[rr.Result][3] == rr.Category) catMatches++;
            if (sortById.ContainsKey(rr.Result) && sortById[rr.Result][4] == rr.Subtype) subMatches++;
            Inc(succ, rr.Success); Inc(v8c, rr.V8); Inc(v10c, rr.V10); Inc(v11c, rr.V11); Inc(v12c, rr.V12); Inc(v13c, rr.V13);
        }
        int missingNumbers = 0, onlyGap = 0;
        for (int i = 1; i <= 471; i++) { if (!numbersSeen[i]) { missingNumbers++; if (i == 359) onlyGap = 1; } }
        Check(recipes.Count == 470 && missingNumbers == 1 && onlyGap == 1, "recipe numbers: 470 distinct, 1..471 with 359 the only gap");
        Check(results.Count == 470, "470 distinct recipe result ids, all joined to itemname");
        Check(ingredientLinks > 0 && emptyTrailingOk == 470, "all recipe ingredient ids join itemname; empty slots are trailing on all 470 rows");
        Check(Get(succ, 100) == 448 && Get(succ, 10) == 17 && Get(succ, 20) == 5, "success rate: 448 x 100, 17 x 10, 5 x 20");
        Check(catMatches == 470 && subMatches == 469, "recipe category matches itemsort category 470/470; subtype 469/470");
        DqixIrRecipe kilt = recipeByNumber[285];
        Check(kilt.Result == 16095 && kilt.Category == 3 && kilt.Subtype == 16 && sortById[16095][3] == 3 && sortById[16095][4] == 17, "subtype mismatch: recipe 285 leather kilt id 16095 recipe subtype 16, itemsort subtype 17");
        Check(v8c.Count == 8 && Get(v8c, 0) == 448 && Get(v10c, 100) == 448 && Get(v11c, 0) == 448 && Get(v12c, 0) == 448, "recipe unknown fields: v8=0 and v10=100 and v11=0 and v12=0 on 448 rows");
        Check(Get(v11c, 300) == 22 && Get(v10c, 40) == 12 && Get(v10c, 50) == 10 && Get(v12c, 999) == 17 && Get(v12c, 700) == 5 && Get(v13c, 1) == 339 && Get(v13c, 0) == 131, "recipe unknown fields: v10/v11/v12/v13 distributions");
        DqixIrRecipe r1 = recipeByNumber[1], r2 = recipeByNumber[2], r3 = recipeByNumber[3];
        Check(r1.Result == 20000 && r1.Ing[0] == 20005 && r1.Count[0] == 1 && r1.Ing[1] == 18002 && r1.Count[1] == 1 && r1.Ing[2] == 12400 && r1.Count[2] == 1 && r1.Success == 100, "recipe 1 warrior's sword = soldier's sword x1 + raging ruby x1 + warrior's helm x1");
        Check(r2.Result == 20007 && r2.Ing[0] == 20006 && r2.Count[0] == 1 && r2.Ing[1] == 22071 && r2.Count[1] == 1 && r2.Ing[2] == 22093 && r2.Count[2] == 1 && r2.Success == 100, "recipe 2 steel broadsword = iron broadsword x1 + iron ore x1 + lava lump x1, 100%");
        Check(r3.Result == 20008 && r3.Ing[0] == 20007 && r3.Count[0] == 1 && r3.Ing[1] == 22071 && r3.Count[1] == 2 && r3.Ing[2] == 22077 && r3.Count[2] == 1 && r3.Success == 100, "recipe 3 gigasteel broadsword = steel broadsword x1 + iron ore x2 + Hephaestus' flame x1");
        int steelUse = 0, ironOreUse = 0, lavaUse = 0, ironBroadUse = 0;
        foreach (DqixIrRecipe rr in recipes)
        {
            bool steel = false, ore = false, lava = false, broad = false;
            for (int j = 0; j < 3; j++)
            {
                if (rr.Ing[j] == 20007) steel = true;
                if (rr.Ing[j] == 22071) ore = true;
                if (rr.Ing[j] == 22093) lava = true;
                if (rr.Ing[j] == 20006) broad = true;
            }
            if (steel) steelUse++; if (ore) ironOreUse++; if (lava) lavaUse++; if (broad) ironBroadUse++;
        }
        Check(steelUse == 1 && recipeByNumber[3].Ing[0] == 20007, "steel broadsword used as ingredient only in recipe 3 (gigasteel broadsword)");
        Check(ironOreUse == 29 && lavaUse == 13 && ironBroadUse == 2, "iron ore in 29 recipes; lava lump in 13; iron broadsword in 2 (#2, #6)");
        int f16 = 0, f17 = 0, badLinks = 0;
        foreach (DqixIrRecipe rr in recipes)
        {
            if (rr.Alchem != -1) { f16++; DqixIrRecipe t; if (!recipeByNumber.TryGetValue(rr.Alchem, out t) || t.Fallback != rr.Number) badLinks++; }
            if (rr.Fallback != -1) { f17++; DqixIrRecipe t; if (!recipeByNumber.TryGetValue(rr.Fallback, out t) || t.Alchem != rr.Number) badLinks++; }
        }
        Check(f16 == 22 && f17 == 22 && badLinks == 0, "recipe fields 16/17: 22 alchemiracle links each way, all 44 reciprocal");
        Check(recipeByNumber[17].Alchem == 18 && recipeByNumber[18].Fallback == 17 && recipeByNumber[18].Success == 10 && recipeByNumber[329].Alchem == 330 && recipeByNumber[330].Fallback == 329, "alchemiracle pairs: 17->18 (hypernova sword, 10%), 329->330 (heavenly helm)");
        int baseRows = 0, variantRows = 0, badBase = 0, badVariant = 0, sameVariantIngredients = 0, distinctVariantResults = 0;
        Dictionary<int, int> variantStat = new Dictionary<int, int>();
        foreach (DqixIrRecipe rr in recipes)
        {
            if (rr.Alchem != -1)
            {
                baseRows++;
                if (rr.V8 != 0 || rr.Success != 100 || rr.V10 != 100 || rr.V11 != 0 || rr.V12 != 0) badBase++;
                DqixIrRecipe tv;
                if (recipeByNumber.TryGetValue(rr.Alchem, out tv))
                {
                    bool sameIng = true;
                    for (int j = 0; j < 3; j++) if (rr.Ing[j] != tv.Ing[j] || rr.Count[j] != tv.Count[j]) sameIng = false;
                    if (sameIng) sameVariantIngredients++;
                    if (rr.Result != tv.Result) distinctVariantResults++;
                }
            }
            if (rr.Fallback != -1)
            {
                variantRows++; Inc(variantStat, rr.V8);
                bool ok = rr.V8 >= 1 && rr.V8 <= 7 && (rr.Success == 10 || rr.Success == 20) && (rr.V10 == 40 || rr.V10 == 50) && rr.V11 == 300 && (rr.V12 == 999 || rr.V12 == 700);
                if (!ok) badVariant++;
            }
        }
        Check(baseRows == 22 && variantRows == 22 && badBase == 0 && badVariant == 0, "alchemy chance inputs: 22 base rows fixed 100% and 22 variant rows with chanceStat 1..7, minChance 10/20, maxChance 40/50, statAtMin 300, statAtMax 999/700");
        Check(Get(variantStat, 1) == 4 && Get(variantStat, 2) == 3 && Get(variantStat, 3) == 4 && Get(variantStat, 4) == 3 && Get(variantStat, 5) == 2 && Get(variantStat, 6) == 3 && Get(variantStat, 7) == 3 && variantStat.Count == 7, "alchemy variant chanceStat distribution: stat 1..7 counts 4,3,4,3,2,3,3 (all 7 stat cases used)");
        Check(sameVariantIngredients == 22 && distinctVariantResults == 22, "all 22 alchemiracle variant rows share their base row ingredients/counts and have a distinct result item");
        DqixIrRecipe sample18 = recipeByNumber[18], sample307 = recipeByNumber[307];
        Check(ChanceFor(r2, 0) == 100 && ChanceFor(sample18, 300) == 10 && ChanceFor(sample18, 650) == 25 && ChanceFor(sample18, 999) == 40 && ChanceFor(sample307, 300) == 20 && ChanceFor(sample307, 500) == 35 && ChanceFor(sample307, 700) == 50, "alchemy chance formula samples: normal recipe 2 fixed 100; recipe 18 10/25/40 at stat 300/650/999; recipe 307 20/35/50 at stat 300/500/700");
        int fixedRanges = 0, variantRanges = 0, badRanges = 0;
        foreach (DqixIrRecipe rr in recipes)
        {
            if (rr.V8 == 0)
            {
                fixedRanges++;
                if (rr.Success != 100 || rr.V10 != 100 || rr.V11 != 0 || rr.V12 != 0) badRanges++;
            }
            else
            {
                variantRanges++;
                if (rr.Fallback == -1 || rr.V8 < 1 || rr.V8 > 9 || rr.V10 < rr.Success || rr.V12 <= rr.V11) badRanges++;
            }
        }
        Check(fixedRanges == 448 && variantRanges == 22 && badRanges == 0, "success_range fields: 448 fixed rows min=max=100; 22 variant rows carry a real min..max range and stat thresholds");
        Check(RangeMatches(recipeByNumber[18], "strength", 1, 10, 40, 300, 999, 650, 25), "success_range sample recipe 18 (result 20029): 10-40% strength at 300..999 (10/25/40 at 300/650/999)");
        Check(RangeMatches(recipeByNumber[35], "magical_mending", 6, 10, 40, 300, 999, 650, 25), "success_range sample recipe 35 (result 20523): 10-40% magical_mending at 300..999 (10/25/40 at 300/650/999)");
        Check(RangeMatches(recipeByNumber[330], "resilience", 3, 10, 50, 300, 999, 650, 30), "success_range sample recipe 330 (result 12171): 10-50% resilience at 300..999 (10/30/50 at 300/650/999)");
        Check(RangeMatches(recipeByNumber[51], "deftness", 4, 10, 40, 300, 999, 650, 25), "success_range extra recipe 51 (result 19071): 10-40% deftness at 300..999 (10/25/40 at 300/650/999)");
        Check(RangeMatches(recipeByNumber[307], "magical_might", 7, 20, 50, 300, 700, 500, 35), "success_range extra recipe 307 (result 16234): 20-50% magical_might at 300..700 (20/35/50 at 300/500/700)");
        Check(RangeMatches(recipeByNumber[409], "agility", 2, 20, 50, 300, 700, 500, 35), "success_range extra recipe 409 (result 17417): 20-50% agility at 300..700 (20/35/50 at 300/500/700)");
        // ranks 18/19 and rank19 order == itemsort alphabetical order of results
        HashSet<int> rt = new HashSet<int>(), rn = new HashSet<int>();
        List<DqixIrRecipe> byRankName = new List<DqixIrRecipe>(recipes);
        byRankName.Sort(delegate (DqixIrRecipe a, DqixIrRecipe b) { return a.RankName.CompareTo(b.RankName); });
        bool nameOrderOk = true;
        for (int i = 1; i < byRankName.Count; i++) if (sortById[byRankName[i - 1].Result][2] > sortById[byRankName[i].Result][2]) { nameOrderOk = false; break; }
        foreach (DqixIrRecipe rr in recipes) { rt.Add(rr.RankType); rn.Add(rr.RankName); }
        Check(rt.Count == 470 && rn.Count == 470 && rt.Contains(1) && rt.Contains(471) && rn.Contains(1) && rn.Contains(471) && !rt.Contains(337) && !rn.Contains(233), "recipe ranks 18/19: 470 distinct values each in 1..471, missing 337 / 233");
        Check(nameOrderOk, "recipe field 19 order equals itemsort alphabetical rank order of result ids (470/470)");

        // ---- recipe books (htana) -----------------------------------------------------------
        string[] hLetters = new string[] { "C", "D", "H", "M", "R", "S", "X" };
        long[] hOff = new long[] { 201879552L, 201894912L, 201907712L, 201921536L, 201972736L, 201985536L, 201992192L };
        int[] hSize = new int[] { 15220, 12432, 13792, 50916, 12424, 6332, 7808 };
        List<DqixIrBook> books = new List<DqixIrBook>();
        int plainBooks = 0, bookRecordTotal = 0;
        Dictionary<int, List<DqixIrBook>> byBookNo = new Dictionary<int, List<DqixIrBook>>();
        for (int hi = 0; hi < hLetters.Length; hi++)
        {
            byte[] hd = Member(fullRom, hOff[hi], hSize[hi], "htana" + hLetters[hi] + "_en");
            List<TagRec> hr = Tagged(hd);
            int pool = (int)U32(hd, 4);
            foreach (TagRec rec in hr)
            {
                if (rec.Tag != 0x66) continue;
                bookRecordTotal++;
                if (rec.Values.Length < 7) throw new InvalidDataException("htana record with fewer than 7 values");
                long[] v = rec.Values;
                if (v[2] == 0)
                {
                    plainBooks++;
                    if (rec.Values.Length != 7) throw new InvalidDataException("plain book with recipe values");
                    continue;
                }
                if (v[2] != 1) throw new InvalidDataException("htana value 2 not 0/1");
                DqixIrBook bk = new DqixIrBook();
                bk.File = hLetters[hi]; bk.Map = (int)v[0]; bk.CaseNo = (int)v[1]; bk.BookNo = (int)v[3];
                for (int j = 7; j < rec.Values.Length; j++)
                {
                    int rn2 = (int)v[j];
                    if (!recipeByNumber.ContainsKey(rn2)) throw new InvalidDataException("book teaches unknown recipe " + rn2);
                    bk.Recipes.Add(rn2);
                }
                if (bk.Recipes.Count == 0) throw new InvalidDataException("recipe book with no recipes");
                books.Add(bk);
                List<DqixIrBook> lst; if (!byBookNo.TryGetValue(bk.BookNo, out lst)) { lst = new List<DqixIrBook>(); byBookNo[bk.BookNo] = lst; }
                lst.Add(bk);
                if (bk.File == "X" && bk.BookNo == 7)
                {
                    string text1 = "";
                    long off = v[5];
                    if (off != 0xFFFFFFFF && pool + (int)off < hd.Length) text1 = CString(hd, pool + (int)off);
                    Check(bk.Map == 4202 && bk.CaseNo == 1 && text1.IndexOf("Encyclopaedia of Steel Weapons", StringComparison.Ordinal) >= 0, "book 7 'An Encyclopaedia of Steel Weapons' (htanaX map 4202 case 1)");
                    bool exact = bk.Recipes.Count == 7 && bk.Recipes[0] == 2 && bk.Recipes[1] == 19 && bk.Recipes[2] == 70 && bk.Recipes[3] == 82 && bk.Recipes[4] == 96 && bk.Recipes[5] == 111 && bk.Recipes[6] == 130;
                    Check(exact, "book 7 teaches recipe 2 (steel broadsword) and 6 others: 2,19,70,82,96,111,130");
                }
            }
        }
        HashSet<int> taught = new HashSet<int>();
        int placements = 0;
        foreach (DqixIrBook bk in books) { placements += bk.Recipes.Count; foreach (int rn2 in bk.Recipes) taught.Add(rn2); }
        List<int> dupBooks = new List<int>();
        foreach (KeyValuePair<int, List<DqixIrBook>> kv in byBookNo) if (kv.Value.Count > 1) dupBooks.Add(kv.Key);
        dupBooks.Sort();
        Check(bookRecordTotal == 163 && books.Count == 58 && plainBooks == 105, "htana recipe books: 163 records = 58 recipe-book shelves + 105 plain books");
        Check(byBookNo.Count == 54 && dupBooks.Count == 4 && dupBooks[0] == 2 && dupBooks[1] == 26 && dupBooks[2] == 39 && dupBooks[3] == 54 && !byBookNo.ContainsKey(8), "recipe books: 54 distinct numbers 1..55 missing 8; books 2,26,39,54 each stand on two shelves");
        foreach (int dn in dupBooks) { DqixIrBook a = byBookNo[dn][0], b = byBookNo[dn][1]; Check(a.Map == 50306 && b.Map == 50406, "book " + dn + " duplicated on maps 50306 and 50406"); }
        Check(taught.Count == 327 && placements == 345, "recipe books teach 327 distinct recipes in 345 placements");
        int notTaught = 0; foreach (DqixIrRecipe rr in recipes) if (!taught.Contains(rr.Number)) notTaught++;
        Check(notTaught == 143 && taught.Count + notTaught == 470, "143 of 470 recipes are not taught by any recipe book");
        int pairRows = 0, pairTaught = 0;
        foreach (DqixIrRecipe rr in recipes)
            if (rr.Alchem != -1 || rr.Fallback != -1) { pairRows++; if (taught.Contains(rr.Number)) pairTaught++; }
        Check(pairRows == 44 && pairTaught == 0, "recipe-book data: none of the 44 alchemiracle/fallback recipe rows is in any book's taught list");

        // ---- shops --------------------------------------------------------------------------
        byte[] shopData = ReadAt(fullRom, 203433472L, 3776);
        List<TagRec> shopRecs = Tagged(shopData);
        Check(shopData.Length == 3776 && U32(shopData, 0) == 40 && U32(shopData, 4) == 3744, "shopdata1.bin: 3,776 B, header 40 records, pool at 3,744");
        int tag65 = 0, tag64 = 0, tag66s = 0, shopTag67 = 0;
        long meta65 = -1, meta64 = -1, meta66 = -1;
        bool shop67Types = true;
        List<DqixIrShop> shops = new List<DqixIrShop>();
        foreach (TagRec r in shopRecs)
        {
            if (r.Tag == 0x65) { tag65++; meta65 = r.Values[0]; }
            else if (r.Tag == 0x64) { tag64++; meta64 = r.Values[0]; }
            else if (r.Tag == 0x66) { tag66s++; meta66 = r.Values[0]; }
            else if (r.Tag == 0x67)
            {
                shopTag67++;
                if (r.Values.Length != 22) throw new InvalidDataException("shop record with " + r.Values.Length + " values");
                for (int tj = 0; tj < 22; tj++) if (TagType(shopData, r, tj) != 1) shop67Types = false;
                DqixIrShop sh = new DqixIrShop();
                sh.Order = shopTag67 - 1; sh.Number = (int)r.Values[0]; sh.Value1 = (int)r.Values[1];
                sh.Rate = (int)r.Values[20]; sh.Kind = (int)r.Values[21];
                bool sawEmpty = false;
                for (int j = 2; j <= 19; j++)
                {
                    int iid = (int)r.Values[j];
                    if (iid == 0) { sawEmpty = true; continue; }
                    if (sawEmpty) throw new InvalidDataException("shop " + sh.Number + " has an item after an empty slot");
                    if (!itemsById.ContainsKey(iid)) throw new InvalidDataException("shop " + sh.Number + " sells unknown item " + iid);
                    DqixIrItem it = itemsById[iid];
                    if (it.Buy < 0) throw new InvalidDataException("shop " + sh.Number + " sells item without buy price " + iid);
                    if (it.Sell == 0) throw new InvalidDataException("shop " + sh.Number + " sells sell-word-zero item " + iid);
                    sh.Items.Add(iid);
                }
                shops.Add(sh);
            }
            else throw new InvalidDataException("unexpected shop tag 0x" + r.Tag.ToString("X2", Inv));
        }
        Check(tag65 == 1 && tag64 == 1 && tag66s == 1 && meta65 == 0 && meta64 == 20 && meta66 == 37 && shopTag67 == 37 && shops.Count == 37, "shopdata1.bin: meta tags 0x65[0], 0x64[20], 0x66[37] + 37 tag-0x67 shop records");
        int shopPool = (int)U32(shopData, 4);
        Check(U32(shopData, 8) == 27 && U32(shopData, 12) == 2, "shopdata1.bin header: string pool size 27, string count 2");
        Check(shopRecs.Count > 3 && shopRecs[0].Tag == 0x65 && shopRecs[1].Tag == 0x64 && shopRecs[2].Tag == 0x66 && shopRecs[3].Tag == 0x67, "shopdata1.bin instruction order: 0x65 timestamp, 0x64 date, 0x66 capacity, then 0x67 shop records");
        Check(TagType(shopData, shopRecs[0], 0) == 0 && meta65 == 0 && CString(shopData, shopPool + (int)meta65) == "2009/03/11 20:20:41", "shopdata1.bin tag 0x65: one string param offset 0 = timestamp '2009/03/11 20:20:41'");
        Check(TagType(shopData, shopRecs[1], 0) == 0 && meta64 == 20 && CString(shopData, shopPool + (int)meta64) == "090311", "shopdata1.bin tag 0x64: one string param offset 20 = date '090311'");
        Check(TagType(shopData, shopRecs[2], 0) == 1 && meta66 == 37 && shopTag67 == 37, "shopdata1.bin tag 0x66: one int param 37 = shop record capacity, matching 37 tag-0x67 records");
        Check(shop67Types, "shopdata1.bin: all 37 tag-0x67 records use 22 int parameters");
        HashSet<int> shopNumbers = new HashSet<int>(), sold = new HashSet<int>();
        Dictionary<int, int> rateCounts = new Dictionary<int, int>(), kindCounts = new Dictionary<int, int>(), v1Counts = new Dictionary<int, int>();
        int slots = 0, emptySlots = 0;
        foreach (DqixIrShop sh in shops)
        {
            shopNumbers.Add(sh.Number); Inc(rateCounts, sh.Rate); Inc(kindCounts, sh.Kind); Inc(v1Counts, sh.Value1);
            slots += sh.Items.Count; emptySlots += 18 - sh.Items.Count;
            foreach (int id in sh.Items)
            {
                sold.Add(id);
                DqixIrItem it = itemsById[id];
                if (sh.Kind == 0 && it.SortCategory != 0) throw new InvalidDataException("kind 0 shop has non-weapon");
                if (sh.Kind == 1 && (it.SortCategory < 1 || it.SortCategory > 6)) throw new InvalidDataException("kind 1 shop has non-armour");
                if (sh.Kind == 2 && !(it.SortCategory == 7 || it.SortCategory == 8)) throw new InvalidDataException("kind 2 shop has non-tool/accessory");
                if (sh.Kind == 3 && (it.SortCategory > 8)) throw new InvalidDataException("kind 3 shop has key item");
                if (sh.Kind == 4 && it.SortCategory > 6) throw new InvalidDataException("kind 4 shop has tool/accessory");
                if (sh.Kind == 5 && !(it.SortCategory == 0 || it.SortCategory == 2 || it.SortCategory == 3 || it.SortCategory == 4 || it.SortCategory == 6 || it.SortCategory == 8)) throw new InvalidDataException("kind 5 shop category unexpected");
            }
        }
        Check(shopNumbers.Count == 37 && !shopNumbers.Contains(31) && shopNumbers.Contains(0) && shopNumbers.Contains(37), "shop numbers: 37 distinct values 0..30,32..37; 31 absent");
        Check(shops[0].Number == 32 && shops[1].Number == 0 && shops[2].Number == 1 && shops[3].Number == 36, "shop records are not sorted by shop number: first numbers [32,0,1,36,...]");
        Check(slots == 559 && emptySlots == 107 && slots + emptySlots == 37 * 18, "shop slots: 559 non-empty, 107 empty of 666 (37 x 18)");
        Check(sold.Count == 330, "shop items: 330 distinct item ids, all joined to itemname and all priced");
        Check(Get(rateCounts, 100) == 35 && Get(rateCounts, 500) == 2, "shop rate value 20: 100 on 35 shops, 500 on 2 shops");
        Check(Get(kindCounts, 0) == 8 && Get(kindCounts, 1) == 10 && Get(kindCounts, 2) == 10 && Get(kindCounts, 3) == 6 && Get(kindCounts, 4) == 2 && Get(kindCounts, 5) == 1, "shop kind value 21: counts 8,10,10,6,2,1");
        Check(Get(v1Counts, 1) == 11 && Get(v1Counts, 2) == 6 && Get(v1Counts, 3) == 11 && Get(v1Counts, 4) == 8 && Get(v1Counts, 5) == 1, "shop value 1 distribution: 11,6,11,8,1");
        DqixIrShop sh32 = null, sh0 = null, sh24 = null, sh12 = null, sh34 = null;
        foreach (DqixIrShop sh in shops) { if (sh.Number == 32) sh32 = sh; if (sh.Number == 0) sh0 = sh; if (sh.Number == 24) sh24 = sh; if (sh.Number == 12) sh12 = sh; if (sh.Number == 34) sh34 = sh; }
        Check(sh32 != null && sh32.Items.Count == 18 && sh32.Items.Contains(20004), "shop number 32: 18 items including copper sword (corroborates Angel Falls)");
        Check(sh0 != null && sh0.Items.Count == 18 && sh0.Items.Contains(20004), "shop number 0: 18 items including copper sword (corroborates Stornway weapons)");
        Check(sh24 != null && sh24.Items.Contains(20512), "shop number 24 (record index 27) sells halberd 20512");
        Check(sh12 != null && sh12.Rate == 500 && sh12.Items.Count == 12 && sh34 != null && sh34.Rate == 500 && sh34.Items.Count == 6, "500% shops: number 12 (12 items) and number 34 (6 items)");
        Check(sold.IsSubsetOf(new HashSet<int>(itemsById.Keys)) && sold.Count == 330 && itemsById.Count == 1178, "330 sold items are a subset of the 1,178 identified items");
        Dictionary<int, int> itemShopCount = new Dictionary<int, int>();
        bool noDuplicateWithinShop = true;
        foreach (DqixIrShop sh in shops)
        {
            HashSet<int> inShop = new HashSet<int>();
            foreach (int id in sh.Items)
            {
                if (!inShop.Add(id)) noDuplicateWithinShop = false;
                Inc(itemShopCount, id);
            }
        }
        Dictionary<int, int> multHist = new Dictionary<int, int>();
        int singleShop = 0, multiShop = 0, maxShopsForItem = 0;
        foreach (KeyValuePair<int, int> kv in itemShopCount)
        {
            Inc(multHist, kv.Value);
            if (kv.Value == 1) singleShop++; else multiShop++;
            if (kv.Value > maxShopsForItem) maxShopsForItem = kv.Value;
        }
        Check(itemShopCount.Count == 330 && noDuplicateWithinShop && singleShop == 208 && multiShop == 122 && maxShopsForItem == 15, "shop stock multiplicity: 330 sold items; 208 in one shop only, 122 in 2+ shops; no item repeats within a shop; max 15 shops");
        Check(Get(multHist, 1) == 208 && Get(multHist, 2) == 89 && Get(multHist, 3) == 22 && Get(multHist, 4) == 3 && Get(multHist, 8) == 1 && Get(multHist, 9) == 1 && Get(multHist, 10) == 1 && Get(multHist, 11) == 1 && Get(multHist, 13) == 1 && Get(multHist, 14) == 1 && Get(multHist, 15) == 2 && multHist.Count == 11, "shop multiplicity histogram: 1->208, 2->89, 3->22, 4->3, 8/9/10/11/13/14->1 each, 15->2 (11 buckets)");
        Check(Get(itemShopCount, 22000) == 15 && Get(itemShopCount, 22019) == 15 && Get(itemShopCount, 22004) == 14 && Get(itemShopCount, 22018) == 13 && Get(itemShopCount, 22007) == 11 && Get(itemShopCount, 22015) == 10 && Get(itemShopCount, 22257) == 9 && Get(itemShopCount, 22010) == 8, "most widely sold items: 22000 & 22019 in 15 shops; 22004 in 14; 22018 in 13; 22007 in 11; 22015 in 10; 22257 in 9; 22010 in 8");
        DqixIrShop eq1 = null, eq36 = null, eq26 = null, eq29 = null;
        foreach (DqixIrShop sh in shops)
        {
            if (sh.Number == 1) eq1 = sh; else if (sh.Number == 36) eq36 = sh; else if (sh.Number == 26) eq26 = sh; else if (sh.Number == 29) eq29 = sh;
        }
        int identicalPairs = 0;
        for (int a = 0; a < shops.Count; a++)
            for (int b = a + 1; b < shops.Count; b++)
                if (SameList(shops[a].Items, shops[b].Items)) identicalPairs++;
        Check(eq1 != null && eq36 != null && eq26 != null && eq29 != null && SameList(eq1.Items, eq36.Items) && eq1.Items.Count == 18 && SameList(eq26.Items, eq29.Items) && eq26.Items.Count == 12 && identicalPairs == 2, "only identical full stock lists: shops 1 & 36 (18 items) and shops 26 & 29 (12 items)");
        Note("shops: 559 item links; 330 distinct items; 37 shop records; stock 208 single-shop / 122 multi-shop; identical lists 1=36, 26=29");

        // ---- additive per-item joins (recipes, book placements, shop slots) ----------------
        Dictionary<int, List<int>> recipesMadeByItem = new Dictionary<int, List<int>>();
        Dictionary<int, List<int>> recipesUsedByItem = new Dictionary<int, List<int>>();
        foreach (DqixIrRecipe rr in recipes)
        {
            List<int> madeList;
            if (!recipesMadeByItem.TryGetValue(rr.Result, out madeList)) { madeList = new List<int>(); recipesMadeByItem[rr.Result] = madeList; }
            madeList.Add(rr.Number);
            HashSet<int> seenIngredient = new HashSet<int>();
            for (int j = 0; j < 3; j++)
            {
                if (rr.Ing[j] == 0 || !seenIngredient.Add(rr.Ing[j])) continue;
                List<int> usedList;
                if (!recipesUsedByItem.TryGetValue(rr.Ing[j], out usedList)) { usedList = new List<int>(); recipesUsedByItem[rr.Ing[j]] = usedList; }
                usedList.Add(rr.Number);
            }
        }
        foreach (List<int> list in recipesMadeByItem.Values) list.Sort();
        foreach (List<int> list in recipesUsedByItem.Values) list.Sort();

        Dictionary<int, List<DqixIrBook>> booksByRecipe = new Dictionary<int, List<DqixIrBook>>();
        foreach (DqixIrBook bk in books)
        {
            foreach (int recipeNo in bk.Recipes)
            {
                List<DqixIrBook> list;
                if (!booksByRecipe.TryGetValue(recipeNo, out list)) { list = new List<DqixIrBook>(); booksByRecipe[recipeNo] = list; }
                list.Add(bk);
            }
        }
        Dictionary<int, List<BookJoin>> bookJoinsByItem = new Dictionary<int, List<BookJoin>>();
        HashSet<string> bookJoinSeen = new HashSet<string>();
        foreach (DqixIrRecipe rr in recipes)
        {
            List<DqixIrBook> taughtBy;
            if (!booksByRecipe.TryGetValue(rr.Number, out taughtBy)) continue;
            List<int> touchedItems = new List<int>();
            touchedItems.Add(rr.Result);
            for (int j = 0; j < 3; j++) if (rr.Ing[j] != 0 && !touchedItems.Contains(rr.Ing[j])) touchedItems.Add(rr.Ing[j]);
            foreach (int itemId in touchedItems)
            {
                foreach (DqixIrBook bk in taughtBy)
                {
                    string key = itemId + ":" + bk.BookNo + ":" + rr.Number + ":" + bk.File + ":" + bk.Map + ":" + bk.CaseNo;
                    if (!bookJoinSeen.Add(key)) continue;
                    List<BookJoin> list;
                    if (!bookJoinsByItem.TryGetValue(itemId, out list)) { list = new List<BookJoin>(); bookJoinsByItem[itemId] = list; }
                    BookJoin bj = new BookJoin();
                    bj.Book = bk.BookNo; bj.Recipe = rr.Number; bj.File = bk.File; bj.Map = bk.Map; bj.CaseNo = bk.CaseNo;
                    list.Add(bj);
                }
            }
        }
        foreach (List<BookJoin> list in bookJoinsByItem.Values)
        {
            list.Sort(delegate (BookJoin a, BookJoin b)
            {
                int c = a.Book.CompareTo(b.Book); if (c != 0) return c;
                c = a.Recipe.CompareTo(b.Recipe); if (c != 0) return c;
                c = String.CompareOrdinal(a.File, b.File); if (c != 0) return c;
                c = a.Map.CompareTo(b.Map); if (c != 0) return c;
                return a.CaseNo.CompareTo(b.CaseNo);
            });
        }

        Dictionary<int, List<ShopJoin>> shopJoinsByItem = new Dictionary<int, List<ShopJoin>>();
        foreach (DqixIrShop sh in shops)
        {
            for (int si = 0; si < sh.Items.Count; si++)
            {
                int itemId = sh.Items[si];
                List<ShopJoin> list;
                if (!shopJoinsByItem.TryGetValue(itemId, out list)) { list = new List<ShopJoin>(); shopJoinsByItem[itemId] = list; }
                ShopJoin sj = new ShopJoin();
                sj.Shop = sh.Number; sj.Slot = si + 1; sj.Rate = sh.Rate; sj.Kind = sh.Kind;
                list.Add(sj);
            }
        }
        foreach (List<ShopJoin> list in shopJoinsByItem.Values)
        {
            list.Sort(delegate (ShopJoin a, ShopJoin b)
            {
                int c = a.Shop.CompareTo(b.Shop); if (c != 0) return c;
                return a.Slot.CompareTo(b.Slot);
            });
        }

        int joinMadeTotal = 0, joinUsedTotal = 0, joinBookTotal = 0, joinShopTotal = 0, joinItemsWithRecipeOrBook = 0;
        HashSet<int> joinItemCoverage = new HashSet<int>();
        foreach (KeyValuePair<int, List<int>> kv in recipesMadeByItem) { joinMadeTotal += kv.Value.Count; joinItemCoverage.Add(kv.Key); }
        foreach (KeyValuePair<int, List<int>> kv in recipesUsedByItem) { joinUsedTotal += kv.Value.Count; joinItemCoverage.Add(kv.Key); }
        foreach (KeyValuePair<int, List<BookJoin>> kv in bookJoinsByItem) { joinBookTotal += kv.Value.Count; joinItemCoverage.Add(kv.Key); }
        joinItemsWithRecipeOrBook = joinItemCoverage.Count;
        foreach (KeyValuePair<int, List<ShopJoin>> kv in shopJoinsByItem) { joinShopTotal += kv.Value.Count; }
        Check(joinMadeTotal == 470 && joinUsedTotal == 1267 && joinBookTotal == 1282 && joinShopTotal == 559 && joinItemsWithRecipeOrBook == 681,
            "per-item join totals: 470 recipes_made links, 1,267 recipes_used links, 1,282 recipe_book_placements, 559 shop_placements; 681 items with a recipe or book link");
        int[] sampleEquipmentIds = new int[] { 12170, 12171, 13001, 15000, 16094, 17100, 18000, 18004, 20004, 20007, 20024, 20028, 21000, 21001, 21009, 12193, 13007, 13162, 15286, 16215, 16256, 17120 };
        int[] sampleRecipeCounts = new int[] { 2, 1, 2, 0, 2, 0, 3, 8, 0, 2, 1, 2, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 };
        int[] sampleBookCounts = new int[] { 0, 0, 2, 0, 2, 0, 2, 8, 0, 2, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 };
        int[] sampleShopCounts = new int[] { 0, 0, 1, 1, 1, 1, 0, 2, 2, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0 };
        int sampleBadRows = 0, sampleRowsWithRecipe = 0, sampleRowsWithBook = 0, sampleRowsWithShop = 0, sampleRowsAny = 0;
        int sampleRecipeTotal = 0, sampleBookTotal = 0, sampleShopTotal = 0;
        for (int i = 0; i < sampleEquipmentIds.Length; i++)
        {
            int id = sampleEquipmentIds[i];
            DqixIrItem item;
            if (!itemsById.TryGetValue(id, out item) || !item.HasStats) { sampleBadRows++; continue; }
            HashSet<int> recipeLinks = new HashSet<int>();
            List<int> madeList, usedList;
            if (recipesMadeByItem.TryGetValue(id, out madeList)) foreach (int n in madeList) recipeLinks.Add(n);
            if (recipesUsedByItem.TryGetValue(id, out usedList)) foreach (int n in usedList) recipeLinks.Add(n);
            List<BookJoin> bookList; int bookCount = bookJoinsByItem.TryGetValue(id, out bookList) ? bookList.Count : 0;
            List<ShopJoin> shopList; int shopCount = shopJoinsByItem.TryGetValue(id, out shopList) ? shopList.Count : 0;
            if (recipeLinks.Count != sampleRecipeCounts[i] || bookCount != sampleBookCounts[i] || shopCount != sampleShopCounts[i]) sampleBadRows++;
            sampleRecipeTotal += recipeLinks.Count; sampleBookTotal += bookCount; sampleShopTotal += shopCount;
            if (recipeLinks.Count > 0) sampleRowsWithRecipe++;
            if (bookCount > 0) sampleRowsWithBook++;
            if (shopCount > 0) sampleRowsWithShop++;
            if (recipeLinks.Count + bookCount + shopCount > 0) sampleRowsAny++;
        }
        Check(sampleBadRows == 0 && sampleRowsAny == 15 && sampleRowsWithRecipe == 12 && sampleRowsWithBook == 6 && sampleRowsWithShop == 8 && sampleRecipeTotal == 26 && sampleBookTotal == 17 && sampleShopTotal == 10,
            "equipment joins on the 22 sampled rows: 15 rows with links, 12 rows with 26 recipe links, 6 rows with 17 book placements, 8 rows with 10 shop slots; 7 rows empty");

        // ---- build index and verify/write ---------------------------------------------------
        StringBuilder sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"schema\":\"dqix-item-recipes-index-1\",\n");
        sb.Append("  \"generated\":\"2026-12-29\",\n");
        sb.Append("  \"branch\":\"work/agent4-items-2026-12-29\",\n");
        sb.Append("  \"rom_sha256\":\"").Append(ExpectedRomSha256).Append("\",\n");
        sb.Append("  \"note\":\"Numeric IDs and verified fields only. Names, plurals, descriptions and book text stay in the ROM; join item IDs to itemname_en at run time.\",\n");
        sb.Append("  \"counts\":{");
        JsonKey(sb, "item_names"); Num(sb, 1178); sb.Append(',');
        JsonKey(sb, "equipment"); Num(sb, 944); sb.Append(',');
        JsonKey(sb, "tools"); Num(sb, 234); sb.Append(',');
        JsonKey(sb, "combined_records"); Num(sb, 1423); sb.Append(',');
        JsonKey(sb, "combined_unnamed"); Num(sb, 245); sb.Append(',');
        JsonKey(sb, "itemsort_records"); Num(sb, 1178); sb.Append(',');
        JsonKey(sb, "descriptions"); Num(sb, 1178); sb.Append(',');
        JsonKey(sb, "recipes"); Num(sb, 470); sb.Append(',');
        JsonKey(sb, "recipe_numbers_missing"); JsonStr(sb, "359"); sb.Append(',');
        JsonKey(sb, "recipe_books"); Num(sb, 54); sb.Append(',');
        JsonKey(sb, "recipe_book_shelves"); Num(sb, 58); sb.Append(',');
        JsonKey(sb, "plain_books"); Num(sb, 105); sb.Append(',');
        JsonKey(sb, "recipes_taught"); Num(sb, 327); sb.Append(',');
        JsonKey(sb, "recipes_untaught"); Num(sb, 143); sb.Append(',');
        JsonKey(sb, "shops"); Num(sb, 37); sb.Append(',');
        JsonKey(sb, "shop_slots"); Num(sb, 559); sb.Append(',');
        JsonKey(sb, "shop_items_distinct"); Num(sb, 330); sb.Append(',');
        JsonKey(sb, "shop_rate_500_shops"); Num(sb, 2); sb.Append(',');
        JsonKey(sb, "sell_word_zero"); Num(sb, 140); sb.Append(',');
        JsonKey(sb, "priced"); Num(sb, 849); sb.Append(',');
        JsonKey(sb, "literal_buy_rows"); Num(sb, 4); sb.Append(',');
        JsonKey(sb, "shop_items_single_shop"); Num(sb, 208); sb.Append(',');
        JsonKey(sb, "shop_items_multi_shop"); Num(sb, 122); sb.Append(',');
        JsonKey(sb, "shop_identical_stock_groups"); Num(sb, 2); sb.Append(',');
        JsonKey(sb, "alchemy_alchemiracle_pairs"); Num(sb, 22); sb.Append(',');
        JsonKey(sb, "visual_effect_rows"); Num(sb, 944); sb.Append(',');
        JsonKey(sb, "style_unknown_rows"); Num(sb, 944); sb.Append(',');
        JsonKey(sb, "asset_role_rows"); Num(sb, 944); sb.Append(',');
        JsonKey(sb, "asset_role_dedicated_model_present"); Num(sb, roleDedicated); sb.Append(',');
        JsonKey(sb, "asset_role_separate_geometry"); Num(sb, roleSeparate); sb.Append(',');
        JsonKey(sb, "asset_role_texture_only"); Num(sb, roleTexture); sb.Append(',');
        JsonKey(sb, "asset_role_no_dedicated_model"); Num(sb, roleNoModel); sb.Append(',');
        JsonKey(sb, "asset_role_unknown_rows"); Num(sb, roleUnknown); sb.Append(',');
        JsonKey(sb, "tool_asset_role_rows"); Num(sb, 234); sb.Append(',');
        JsonKey(sb, "tool_asset_role_no_dedicated_model"); Num(sb, 234); sb.Append(',');
        JsonKey(sb, "tool_asset_role_unknown_rows"); Num(sb, 0); sb.Append(',');
        JsonKey(sb, "ani_d_i_sprites"); Num(sb, 240); sb.Append(',');
        JsonKey(sb, "tool_icon_rows"); Num(sb, 234); sb.Append(',');
        JsonKey(sb, "tool_icon_present"); Num(sb, 232); sb.Append(',');
        JsonKey(sb, "tool_icon_absent"); Num(sb, 2); sb.Append(',');
        JsonKey(sb, "tool_icon_unknown_rows"); Num(sb, 0); sb.Append(',');
        JsonKey(sb, "tool_icon_unreferenced_sprites"); Num(sb, 8); sb.Append(',');
        JsonKey(sb, "assertions_passed"); Num(sb, checks);
        sb.Append("},\n");
        sb.Append("  \"categories\":[");
        for (int ci = 0; ci < cats.Length; ci++)
        {
            if (ci > 0) sb.Append(',');
            sb.Append("{\"letter\":"); JsonStr(sb, cats[ci]); sb.Append(",\"name\":"); JsonStr(sb, tabName[ci]); sb.Append(",\"count\":"); Num(sb, tableCounts[cats[ci]]); sb.Append(",\"table_offset\":"); Num(sb, (int)tabOff[ci]); sb.Append(",\"table_size\":"); Num(sb, tabSize[ci]); sb.Append(",\"member\":");
            JsonStr(sb, "itemdt_" + cats[ci] + "_en"); sb.Append('}');
        }
        sb.Append("],\n");
        sb.Append("  \"items\":[\n");
        for (int i = 0; i < items.Count; i++)
        {
            DqixIrItem it = items[i];
            sb.Append("    {\"id\":"); Num(sb, it.Id); sb.Append(",\"cat\":"); JsonStr(sb, it.Cat); sb.Append(",\"record\":"); Num(sb, it.RecordIndex);
            sb.Append(",\"sell\":"); Num(sb, it.Sell); sb.Append(",\"code\":"); Num(sb, it.Code); sb.Append(",\"buy\":"); Num(sb, it.Buy);
            sb.Append(",\"sort_category\":"); Num(sb, it.SortCategory); sb.Append(",\"subtype\":"); Num(sb, it.Subtype);
            sb.Append(",\"bag_order\":"); Num(sb, it.BagOrder); sb.Append(",\"alpha_rank\":"); Num(sb, it.AlphaRank);
            sb.Append(",\"attack\":"); Num(sb, it.Attack); sb.Append(",\"defence\":"); Num(sb, it.Defence);
            sb.Append(",\"block\":"); Num(sb, it.Block); sb.Append(",\"evasion\":"); Num(sb, it.Evasion); sb.Append(",\"critical\":"); Num(sb, it.Critical);
            sb.Append(",\"deftness\":"); Num(sb, it.Deftness); sb.Append(",\"agility\":"); Num(sb, it.Agility); sb.Append(",\"magical_might\":"); Num(sb, it.MagicalMight);
            sb.Append(",\"weapon_kind\":"); Num(sb, it.WeaponKind); sb.Append(",\"vocations_mask\":"); Num(sb, it.Vocations); sb.Append(",\"coup_bonus\":"); Num(sb, it.Coup);
            sb.Append(",\"male\":"); sb.Append(it.Male ? "true" : "false"); sb.Append(",\"female\":"); sb.Append(it.Female ? "true" : "false");
            sb.Append(",\"style\":null,\"style_status\":"); JsonStr(sb, it.HasStats ? "no_per_item_value" : "not_equipment");
            sb.Append(",\"visual_effect\":{\"field_offset\":\"item_record+0x0C\",\"file_offset\":"); Num(sb, it.GraphicOffset);
            sb.Append(",\"graphic_word\":"); sb.Append(((long)it.GraphicWord).ToString(Inv));
            sb.Append(",\"letter\":"); JsonStr(sb, it.GraphicLetter.ToString());
            sb.Append(",\"male_graphic\":"); Num(sb, it.GraphicMale); sb.Append(",\"female_graphic\":"); Num(sb, it.GraphicFemale);
            sb.Append(",\"male_model\":"); JsonStr(sb, GraphicRef('p', it.GraphicLetter, it.GraphicMale));
            sb.Append(",\"female_model\":"); JsonStr(sb, GraphicRef('p', it.GraphicLetter, it.GraphicFemale));
            sb.Append(",\"male_icon\":"); JsonStr(sb, GraphicRef('d', it.GraphicLetter, it.GraphicMale));
            sb.Append(",\"female_icon\":"); JsonStr(sb, GraphicRef('d', it.GraphicLetter, it.GraphicFemale)); sb.Append('}');
            sb.Append(",\"asset_role\":"); JsonStr(sb, it.AssetRole);
            sb.Append(",\"asset_role_status\":"); JsonStr(sb, it.AssetRoleStatus);
            sb.Append(",\"asset_evidence\":");
            if (!it.HasStats) sb.Append("null");
            else
            {
                sb.Append("{\"selector_bases\":["); AppendStringList(sb, it.SelectorBases);
                sb.Append("],\"field_model_members\":["); AppendStringList(sb, it.FieldModelMembers);
                sb.Append("],\"field_texture_members\":["); AppendStringList(sb, it.FieldTextureMembers);
                sb.Append("],\"menu_model_members\":["); AppendStringList(sb, it.MenuModelMembers); sb.Append("]}");
            }
            sb.Append(",\"tool_icon\":");
            if (it.Cat == "t")
            {
                sb.Append("{\"archive\":\"data/ani\",\"member\":"); JsonStr(sb, it.IconMember);
                sb.Append(",\"status\":"); JsonStr(sb, it.IconStatus);
                sb.Append(",\"file_id\":"); if (it.IconFileId >= 0) Num(sb, it.IconFileId); else sb.Append("null");
                sb.Append(",\"nearest_members\":["); AppendStringList(sb, it.IconNearest); sb.Append("]}");
            }
            else sb.Append("null");
            List<int> itemMade, itemUsed;
            sb.Append(",\"recipes_made\":["); AppendIntList(sb, recipesMadeByItem.TryGetValue(it.Id, out itemMade) ? itemMade : null); sb.Append(']');
            sb.Append(",\"recipes_used\":["); AppendIntList(sb, recipesUsedByItem.TryGetValue(it.Id, out itemUsed) ? itemUsed : null); sb.Append(']');
            List<BookJoin> itemBooks;
            sb.Append(",\"recipe_book_placements\":[");
            if (bookJoinsByItem.TryGetValue(it.Id, out itemBooks))
            {
                for (int j = 0; j < itemBooks.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    BookJoin bj = itemBooks[j];
                    sb.Append("{\"book\":"); Num(sb, bj.Book); sb.Append(",\"recipe\":"); Num(sb, bj.Recipe); sb.Append(",\"file\":"); JsonStr(sb, bj.File); sb.Append(",\"map\":"); Num(sb, bj.Map); sb.Append(",\"case\":"); Num(sb, bj.CaseNo); sb.Append('}');
                }
            }
            sb.Append(']');
            List<ShopJoin> itemShops;
            sb.Append(",\"shop_placements\":[");
            if (shopJoinsByItem.TryGetValue(it.Id, out itemShops))
            {
                for (int j = 0; j < itemShops.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    ShopJoin sj = itemShops[j];
                    sb.Append("{\"shop\":"); Num(sb, sj.Shop); sb.Append(",\"slot\":"); Num(sb, sj.Slot); sb.Append(",\"rate\":"); Num(sb, sj.Rate); sb.Append(",\"kind\":"); Num(sb, sj.Kind); sb.Append('}');
                }
            }
            sb.Append(']');
            sb.Append('}');
            sb.Append(i + 1 < items.Count ? ",\n" : "\n");
        }
        sb.Append("  ],\n");
        sb.Append("  \"recipes\":[\n");
        recipes.Sort(delegate (DqixIrRecipe a, DqixIrRecipe b) { return a.Number.CompareTo(b.Number); });
        for (int i = 0; i < recipes.Count; i++)
        {
            DqixIrRecipe rr = recipes[i];
            sb.Append("    {\"number\":"); Num(sb, rr.Number); sb.Append(",\"result\":"); Num(sb, rr.Result); sb.Append(",\"ingredients\":[");
            bool firstIng = true;
            for (int j = 0; j < 3; j++)
            {
                if (rr.Ing[j] == 0) continue;
                if (!firstIng) sb.Append(',');
                firstIng = false;
                sb.Append('['); Num(sb, rr.Ing[j]); sb.Append(','); Num(sb, rr.Count[j]); sb.Append(']');
            }
            sb.Append("],\"success\":"); Num(sb, rr.Success); sb.Append(",\"category\":"); Num(sb, rr.Category); sb.Append(",\"subtype\":"); Num(sb, rr.Subtype);
            sb.Append(",\"alchemiracle\":"); Num(sb, rr.Alchem); sb.Append(",\"fallback\":"); Num(sb, rr.Fallback);
            sb.Append(",\"rank_by_type\":"); Num(sb, rr.RankType); sb.Append(",\"rank_by_name\":"); Num(sb, rr.RankName);
            sb.Append(",\"unknown\":{"); JsonKey(sb, "v8"); Num(sb, rr.V8); sb.Append(','); JsonKey(sb, "v10"); Num(sb, rr.V10); sb.Append(','); JsonKey(sb, "v11"); Num(sb, rr.V11); sb.Append(','); JsonKey(sb, "v12"); Num(sb, rr.V12); sb.Append(','); JsonKey(sb, "v13"); Num(sb, rr.V13); sb.Append("}");
            sb.Append(",\"success_range\":{\"min\":"); Num(sb, rr.Success); sb.Append(",\"max\":"); Num(sb, rr.V10);
            sb.Append(",\"fixed\":"); sb.Append(rr.V8 == 0 ? "true" : "false");
            sb.Append(",\"stat\":"); string statName = ChanceStatName(rr.V8); if (statName == null) sb.Append("null"); else JsonStr(sb, statName);
            sb.Append(",\"stat_id\":"); Num(sb, rr.V8); sb.Append(",\"stat_at_min\":"); Num(sb, rr.V11); sb.Append(",\"stat_at_max\":"); Num(sb, rr.V12); sb.Append("}}");
            sb.Append(i + 1 < recipes.Count ? ",\n" : "\n");
        }
        sb.Append("  ],\n");
        sb.Append("  \"recipe_books\":[\n");
        for (int i = 0; i < books.Count; i++)
        {
            DqixIrBook bk = books[i];
            sb.Append("    {\"book\":"); Num(sb, bk.BookNo); sb.Append(",\"file\":"); JsonStr(sb, bk.File); sb.Append(",\"map\":"); Num(sb, bk.Map); sb.Append(",\"case\":"); Num(sb, bk.CaseNo); sb.Append(",\"recipes\":[");
            for (int j = 0; j < bk.Recipes.Count; j++) { if (j > 0) sb.Append(','); Num(sb, bk.Recipes[j]); }
            sb.Append("]}"); sb.Append(i + 1 < books.Count ? ",\n" : "\n");
        }
        sb.Append("  ],\n");
        sb.Append("  \"shops\":[\n");
        for (int i = 0; i < shops.Count; i++)
        {
            DqixIrShop sh = shops[i];
            sb.Append("    {\"order\":"); Num(sb, sh.Order); sb.Append(",\"number\":"); Num(sb, sh.Number); sb.Append(",\"value1\":"); Num(sb, sh.Value1); sb.Append(",\"rate\":"); Num(sb, sh.Rate); sb.Append(",\"kind\":"); Num(sb, sh.Kind); sb.Append(",\"items\":[");
            for (int j = 0; j < sh.Items.Count; j++) { if (j > 0) sb.Append(','); Num(sb, sh.Items[j]); }
            sb.Append("]}"); sb.Append(i + 1 < shops.Count ? ",\n" : "\n");
        }
        sb.Append("  ],\n");
        sb.Append("  \"shop_stock\":{");
        JsonKey(sb, "record_source"); JsonStr(sb, "shopdata1.bin"); sb.Append(',');
        JsonKey(sb, "shops"); Num(sb, 37); sb.Append(',');
        JsonKey(sb, "slots_per_shop"); Num(sb, 18); sb.Append(',');
        JsonKey(sb, "slots_nonempty"); Num(sb, 559); sb.Append(',');
        JsonKey(sb, "slots_empty"); Num(sb, 107); sb.Append(',');
        JsonKey(sb, "distinct_items"); Num(sb, 330); sb.Append(',');
        JsonKey(sb, "items_one_shop"); Num(sb, 208); sb.Append(',');
        JsonKey(sb, "items_multiple_shops"); Num(sb, 122); sb.Append(',');
        JsonKey(sb, "multiplicity"); sb.Append("{\"1\":208,\"2\":89,\"3\":22,\"4\":3,\"8\":1,\"9\":1,\"10\":1,\"11\":1,\"13\":1,\"14\":1,\"15\":2}"); sb.Append(',');
        JsonKey(sb, "max_shops_per_item"); Num(sb, 15); sb.Append(',');
        JsonKey(sb, "top_items"); sb.Append("[{\"item\":22000,\"shops\":15},{\"item\":22019,\"shops\":15},{\"item\":22004,\"shops\":14},{\"item\":22018,\"shops\":13},{\"item\":22007,\"shops\":11},{\"item\":22015,\"shops\":10},{\"item\":22257,\"shops\":9},{\"item\":22010,\"shops\":8}]"); sb.Append(',');
        JsonKey(sb, "duplicate_within_shop"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "slot_quantity_field"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "stock_unlimited"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "purchase_stack_cap"); Num(sb, 99); sb.Append(',');
        JsonKey(sb, "slot_list_mutated"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "story_or_time_variants_use_separate_shop_numbers"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "identical_stock_groups"); sb.Append("[[1,36],[26,29]]"); sb.Append(',');
        JsonKey(sb, "value1_bank"); sb.Append("{\"base\":1,\"format\":\"str_s%02d.gp2\",\"banks\":5,\"meaning\":\"shop dialogue string bank selector (value1-1)\"}"); sb.Append(',');
        JsonKey(sb, "kind_semantics"); JsonStr(sb, "unknown"); sb.Append('}'); sb.Append(",\n");
        sb.Append("  \"alchemy_behavior\":{");
        JsonKey(sb, "default_chance"); Num(sb, 100); sb.Append(',');
        JsonKey(sb, "chance_formula"); JsonStr(sb, "clamp01(int((stat - stat_at_min) * ((max_chance - min_chance) / (stat_at_max - stat_at_min))) + min_chance); then clamp to [min_chance,max_chance]"); sb.Append(',');
        JsonKey(sb, "chance_stat_field"); JsonStr(sb, "recipe value8 (0 = fixed 100; 1..9 = protagonist stat case)"); sb.Append(',');
        JsonKey(sb, "chance_stat_cases"); sb.Append("{\"1\":\"strength\",\"2\":\"agility\",\"3\":\"resilience\",\"4\":\"deftness\",\"5\":\"charm\",\"6\":\"magical_mending\",\"7\":\"magical_might\",\"8\":\"max_hp\",\"9\":\"max_mp\"}"); sb.Append(',');
        JsonKey(sb, "chance_uses_rank_by_type"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "chance_uses_rank_by_name"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "chance_roll"); JsonStr(sb, "floor(NextRandomMax(GetBTRandom(),10000)/100) < chance"); sb.Append(',');
        JsonKey(sb, "alchemiracle_pairs"); Num(sb, 22); sb.Append(',');
        JsonKey(sb, "base_rows"); Num(sb, 22); sb.Append(',');
        JsonKey(sb, "variant_rows"); Num(sb, 22); sb.Append(',');
        JsonKey(sb, "base_rows_fixed_chance"); Num(sb, 100); sb.Append(',');
        JsonKey(sb, "variant_min_chance"); sb.Append("{\"10\":17,\"20\":5}"); sb.Append(',');
        JsonKey(sb, "variant_max_chance"); sb.Append("{\"40\":12,\"50\":10}"); sb.Append(',');
        JsonKey(sb, "variant_stat_at_min"); sb.Append("{\"300\":22}"); sb.Append(',');
        JsonKey(sb, "variant_stat_at_max"); sb.Append("{\"999\":17,\"700\":5}"); sb.Append(',');
        JsonKey(sb, "variant_chance_stat_counts"); sb.Append("{\"1\":4,\"2\":3,\"3\":4,\"4\":3,\"5\":2,\"6\":3,\"7\":3}"); sb.Append(',');
        JsonKey(sb, "variant_same_ingredients_as_base"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "variant_distinct_result"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "normal_recipe_rolls_random"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "variant_recipe_rolls_random"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "failure_only_for_variant_recipes"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "variant_result_on_success"); JsonStr(sb, "variant_result"); sb.Append(',');
        JsonKey(sb, "variant_result_on_failure"); JsonStr(sb, "base_result"); sb.Append(',');
        JsonKey(sb, "failure_consumes_ingredients"); sb.Append("true"); sb.Append(',');
        JsonKey(sb, "failure_consumes_evidence"); JsonStr(sb, "func_ov006_0215759c called on confirm for success and failure; no success flag parameter"); sb.Append(',');
        JsonKey(sb, "cancel_consumes_ingredients"); sb.Append("false"); sb.Append(',');
        JsonKey(sb, "recipe_gate"); sb.Append("{\"known_bit\":\"GameState alchemy entry bit0 isKnown\",\"made_bit\":\"bit1 isMade\",\"placeholder_text_id\":37,\"confirm_unknown_blocked\":true,\"bookshelf_sets_known\":true,\"bookshelf_requires_global_flag\":\"0x777\",\"bookshelf_once_flag\":\"0x114c + book id\",\"trigger_action_sets_known\":\"0x0a1\",\"success_marks_variant_made_known_and_base_known\":true,\"failure_marks_base_made_known\":true,\"pair_rows_taught_by_books\":0,\"base_alchemiracle_row_learning_source\":\"unknown\"}"); sb.Append('}'); sb.Append(",\n");
        sb.Append("  \"equipment_style\":{\"value\":null,\"status\":\"no_per_item_value\",\"finding\":\"No per-item Style value is present in the itemdt item records or equipment stats rows. Style (charm) is a character stat in level table column 5; equipment rows keep style null.\",\"candidate\":\"Noscar 18054 raw stats word0 bits20-29 = 60; word0 is unverified and the runtime item record begins at word3.\",\"trace_target\":\"0x02083e28 (size 0xc3c) and reads of equipment stats word0 bits20-29\"},\n");
        sb.Append("  \"equipment_visual_effect\":{\"field\":\"item record word +0x0C (file offset 0x1C+32*record_index)\",\"meaning\":\"bits0-9 male graphic number, bits10-19 female graphic number, bits20-27 record letter, bits28-31 unused (0 on all 944 rows)\",\"native_code\":\"GetPreferredPackedField 0x020de234 and model path builder 0x02072e94; model base p_<letter><nnn>, icon base d_<letter><nnn>\",\"rows_decoded\":944,\"checked_rows\":24,\"sample_rows_matched\":8,\"sample_models\":[\"p_w024\",\"p_s009\",\"p_m193\",\"p_b162\",\"p_g286\",\"p_p256\",\"p_r120\",\"p_c000\"]},\n");
        sb.Append("  \"equipment_asset_roles\":{\"archive_pc\":{\"path\":\"data/data/pack_lv5/chara_pc.gp2\",\"fat_id\":6449,\"sha256\":\"7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5\",\"members\":1373},\"archive_pd\":{\"path\":\"data/data/pack_lv5/chara_pd.gp2\",\"fat_id\":6450,\"sha256\":\"4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26\",\"members\":1385},\"rule\":\"decode selector p_<letter><nnn> from item record +0x0C (male and female); check exact member base in chara_pc.gp2 and chara_pd.gp2; field .nsbmd -> dedicated_model_present for body or separate_geometry for other attached slots, field .nsbtx only -> texture_only, no selector member -> no_dedicated_model\",\"roles\":{\"dedicated_model_present\":183,\"separate_geometry\":530,\"texture_only\":179,\"no_dedicated_model\":52,\"unknown\":0},\"sample_rows_checked\":32,\"sample_ids\":[19050,20103,20402,20619,21004,21092,21281,21298,13000,13161,13301,13515,16093,16216,16243,16290,12180,12296,12432,12797,15001,15023,15042,15108,17091,17119,17179,17395,18001,18014,18027,18043]},\n");
        sb.Append("  \"tools_asset_roles\":{\"model_archives\":{\"chara_pc\":\"data/data/pack_lv5/chara_pc.gp2\",\"chara_pd\":\"data/data/pack_lv5/chara_pd.gp2\",\"p_i_members\":0,\"d_i_members\":0},\"rule\":\"tool selector p_i<nnn> checked by exact member against chara_pc.gp2 and chara_pd.gp2; no member -> no_dedicated_model; tool art is 2D icon sprites in data/ani (NDS FNT, 7,481 named paths, 240 d_i<nnn>.spr)\",\"roles\":{\"no_dedicated_model\":234,\"unknown\":0},\"icon_archive\":\"data/ani\",\"icon_coverage\":{\"tool_rows\":234,\"present\":232,\"absent\":2,\"unknown\":0,\"absent_tools\":[{\"id\":22125,\"member\":\"d_i125.spr\",\"nearest_members\":[\"d_i124.spr\",\"d_i123.spr\",\"d_i127.spr\",\"d_i122.spr\",\"d_i128.spr\"]},{\"id\":22126,\"member\":\"d_i126.spr\",\"nearest_members\":[\"d_i127.spr\",\"d_i124.spr\",\"d_i128.spr\",\"d_i123.spr\",\"d_i129.spr\"]}],\"unreferenced_sprites\":[\"d_i127.spr\",\"d_i128.spr\",\"d_i215.spr\",\"d_i236.spr\",\"d_i245.spr\",\"d_i248.spr\",\"d_i252.spr\",\"d_i254.spr\"]}},\n");
        sb.Append("  \"validation\":{\"attacks\":{\"20004\":7,\"20005\":13,\"20000\":63,\"20007\":45,\"20008\":62},\"steel_recipe\":{\"number\":2,\"result\":20007,\"ingredients\":[[20006,1],[22071,1],[22093,1]],\"success\":100,\"book\":7,\"used_in_recipe\":3},\"counts\":{\"recipe_2_taught_by_book_7\":true,\"result_20007_used_only_in_recipe_3\":true,\"iron_ore_recipes\":29,\"lava_lump_recipes\":13}}\n");
        sb.Append("}\n");
        string indexText = sb.ToString();

        if (writeIndex)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(indexPath));
            if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(indexPath, indexText, new UTF8Encoding(false));
            Note("wrote index " + Path.GetFullPath(indexPath) + " (" + indexText.Length + " chars)");
        }
        else
        {
            if (!File.Exists(indexPath)) throw new FileNotFoundException("committed index missing; run with -WriteIndex first", indexPath);
            string committed = File.ReadAllText(indexPath).Replace("\r\n", "\n");
            Check(committed == indexText, "committed index " + Path.GetFileName(indexPath) + " matches regenerated index from ROM");
        }
        File.WriteAllText(Path.Combine(outDir, "checks.txt"), Log.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outDir, "summary.txt"),
            "items=1178 equipment=944 tools=234 combined=1423 unnamed=245 recipes=470 books=54 shelves=58 taught=327 shops=37 shop_slots=559 distinct_sold=330 checks=" + checks + "\n", new UTF8Encoding(false));
        Console.WriteLine("checks passed: " + checks);
        Console.WriteLine("items=1178 (equipment 944, tools 234); recipes=470; recipe books=58 shelves/54 numbers, 327 recipes taught; shops=37, 559 slots, 330 distinct items");
        Console.WriteLine("index: " + (writeIndex ? "wrote " : "verified ") + Path.GetFullPath(indexPath));
        return indexText;
    }

    static int Attack(uint[] rows, Dictionary<string, int> rowByName, string name)
    {
        int k; if (!rowByName.TryGetValue(name, out k)) throw new InvalidDataException("no stats row for " + name);
        return (int)(rows[k * 8 + 5] & 0x3FF);
    }
    static int Defence(uint[] rows, Dictionary<string, int> rowByName, string name)
    {
        int k; if (!rowByName.TryGetValue(name, out k)) throw new InvalidDataException("no stats row for " + name);
        return (int)((rows[k * 8 + 5] >> 10) & 0x3FF);
    }
    static int Block(uint[] rows, Dictionary<string, int> rowByName, string name)
    {
        int k; if (!rowByName.TryGetValue(name, out k)) throw new InvalidDataException("no stats row for " + name);
        return (int)(rows[k * 8 + 6] & 0x3FF);
    }
    static int ChanceFor(DqixIrRecipe rr, int stat)
    {
        if (rr.V8 == 0) return 100;
        int min = rr.Success, max = rr.V10, statAtMin = rr.V11, statAtMax = rr.V12;
        int value = (int)((float)(stat - statAtMin) * ((float)(max - min) / (float)(statAtMax - statAtMin))) + min;
        if (value > 100) value = 100; else if (value < 0) value = 0;
        if (value <= min) value = min;
        if (max <= value) value = max;
        return value;
    }
    static string ChanceStatName(int statId)
    {
        switch (statId)
        {
            case 1: return "strength";
            case 2: return "agility";
            case 3: return "resilience";
            case 4: return "deftness";
            case 5: return "charm";
            case 6: return "magical_mending";
            case 7: return "magical_might";
            case 8: return "max_hp";
            case 9: return "max_mp";
            default: return null;
        }
    }
    static bool RangeMatches(DqixIrRecipe rr, string stat, int statId, int min, int max, int statAtMin, int statAtMax, int midStat, int midValue)
    {
        return rr.Success == min && rr.V10 == max && rr.V8 == statId && rr.V11 == statAtMin && rr.V12 == statAtMax
            && String.Equals(ChanceStatName(statId), stat, StringComparison.Ordinal)
            && ChanceFor(rr, statAtMin) == min && ChanceFor(rr, statAtMax) == max && ChanceFor(rr, midStat) == midValue;
    }
    static void AppendIntList(StringBuilder sb, List<int> list)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); Num(sb, list[i]); }
    }
    static void AppendStringList(StringBuilder sb, List<string> list)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); JsonStr(sb, list[i]); }
    }
    static bool SameList(List<int> a, List<int> b)
    {
        if (a == null || b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }
    static bool SameStringList(List<string> a, List<string> b)
    {
        if (a == null || b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!String.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        return true;
    }
    static void Inc(Dictionary<int, int> map, int key) { int seen; map.TryGetValue(key, out seen); map[key] = seen + 1; }
    static int Get(Dictionary<int, int> map, int key) { int v; map.TryGetValue(key, out v); return v; }
}
