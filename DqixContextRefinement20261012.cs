using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class DqixContextRefinement20261012
{
    public sealed class CsvTable
    {
        public string[] Headers;
        public List<string[]> Rows = new List<string[]>();
        public Dictionary<string, int> Columns = new Dictionary<string, int>(StringComparer.Ordinal);

        public static CsvTable Read(string path)
        {
            var table = new CsvTable();
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
            {
                var fields = new List<string>();
                var field = new StringBuilder();
                bool quoted = false, closed = false, atStart = true;
                int value;
                while ((value = reader.Read()) >= 0)
                {
                    char c = (char)value;
                    if (quoted)
                    {
                        if (c == '"')
                        {
                            if (reader.Peek() == '"') { reader.Read(); field.Append('"'); }
                            else { quoted = false; closed = true; }
                        }
                        else field.Append(c);
                        continue;
                    }
                    if (c == '"' && atStart) { quoted = true; atStart = false; continue; }
                    if (c == ',' || c == '\r' || c == '\n')
                    {
                        fields.Add(field.ToString());
                        field.Clear(); atStart = true; closed = false;
                        if (c == ',') continue;
                        if (c == '\r' && reader.Peek() == '\n') reader.Read();
                        table.AddRecord(fields.ToArray()); fields.Clear();
                        continue;
                    }
                    Require(!closed && c != '"', "Malformed CSV quoting.");
                    field.Append(c); atStart = false;
                }
                Require(!quoted, "Unterminated CSV field.");
                if (field.Length > 0 || fields.Count > 0 || closed)
                {
                    fields.Add(field.ToString());
                    table.AddRecord(fields.ToArray());
                }
            }
            Require(table.Headers != null, "Missing CSV header.");
            return table;
        }

        void AddRecord(string[] fields)
        {
            if (Headers == null)
            {
                Headers = fields;
                for (int i = 0; i < fields.Length; i++)
                    Require(!Columns.ContainsKey(fields[i]), "Duplicate CSV column.");
                for (int i = 0; i < fields.Length; i++) Columns.Add(fields[i], i);
            }
            else
            {
                Require(fields.Length == Headers.Length, "CSV row width mismatch.");
                Rows.Add(fields);
            }
        }

        public string Get(string[] row, string name)
        {
            int index;
            return Columns.TryGetValue(name, out index) ? row[index] ?? "" : "";
        }

        public void Set(string[] row, string name, string value)
        {
            row[Columns[name]] = value ?? "";
        }

        public void AddColumns(string[] names)
        {
            var headers = new List<string>(Headers);
            foreach (string name in names)
                if (!Columns.ContainsKey(name)) { Columns.Add(name, headers.Count); headers.Add(name); }
            Headers = headers.ToArray();
            for (int i = 0; i < Rows.Count; i++)
            {
                string[] row = Rows[i];
                Array.Resize(ref row, Headers.Length);
                Rows[i] = row;
            }
        }

        public void Write(string path)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                WriteRow(writer, Headers);
                foreach (var row in Rows) WriteRow(writer, row);
            }
        }

        static void WriteRow(TextWriter writer, string[] row)
        {
            for (int i = 0; i < row.Length; i++)
            {
                if (i > 0) writer.Write(',');
                writer.Write('"');
                writer.Write((row[i] ?? "").Replace("\"", "\"\""));
                writer.Write('"');
            }
            writer.Write("\r\n");
        }

        public void RebasePaths(string inputRoot, string outputRoot)
        {
            foreach (string column in new[] { "Path", "ThumbnailPath", "CanonicalPath", "ImagePath", "SourcePath", "PalettePath", "DecodedSourcePath" })
            {
                int index;
                if (!Columns.TryGetValue(column, out index)) continue;
                foreach (var row in Rows)
                {
                    string path = row[index];
                    if (String.IsNullOrEmpty(path) || Path.IsPathRooted(path)) continue;
                    string absolute = Path.GetFullPath(Path.Combine(inputRoot, path));
                    var root = new Uri(outputRoot.TrimEnd('\\') + "\\");
                    row[index] = Uri.UnescapeDataString(root.MakeRelativeUri(new Uri(absolute)).ToString()).Replace('/', '\\');
                }
            }
        }
    }
    public sealed class CastRecord
    {
        public string Name;
        public int MemberIndex, RecordOffset;
        public uint CharacterId, Kind;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    static uint U32(byte[] bytes, int offset)
    {
        Require(offset >= 0 && offset <= bytes.Length - 4, "Truncated cast field.");
        return BitConverter.ToUInt32(bytes, offset);
    }

    public static List<CastRecord> ReadCast(byte[] archive)
    {
        var members = DqixAssetContainers.ReadNarc(archive);
        int block = BitConverter.ToUInt16(archive, 12), names = -1, nameLength = 0;
        for (int i = 0; i < BitConverter.ToUInt16(archive, 14); i++)
        {
            int size = checked((int)U32(archive, block + 4));
            if (Encoding.ASCII.GetString(archive, block, 4) == "BTNF")
            {
                Require(names < 0 && size >= 16, "Duplicate or truncated NARC names.");
                names = block + 8;
                nameLength = size - 8;
            }
            block += size;
        }
        Require(names >= 0 && BitConverter.ToUInt16(archive, names + 6) == 1,
            "Cast archive must have one named root directory.");
        int cursor = checked(names + (int)U32(archive, names));
        int memberIndex = BitConverter.ToUInt16(archive, names + 4);
        var result = new List<CastRecord>();
        var seen = new HashSet<int>();
        int castTables = 0;
        while (true)
        {
            Require(cursor >= names + 8 && cursor < names + nameLength, "Cast name out of bounds.");
            int length = archive[cursor++];
            if (length == 0) break;
            Require(length < 128 && cursor + length <= names + nameLength, "Nested or truncated cast name.");
            string filename = Encoding.ASCII.GetString(archive, cursor, length);
            cursor += length;
            Require(memberIndex < members.Count && seen.Add(memberIndex), "Invalid cast member index.");
            if (filename.EndsWith("npc.bin", StringComparison.OrdinalIgnoreCase))
            {
                result.AddRange(ReadTable(members[memberIndex].Data, memberIndex));
                castTables++;
            }
            memberIndex++;
        }
        Require(seen.Count == members.Count && castTables > 0, "Incomplete cast archive enumeration.");
        return result;
    }

    static List<CastRecord> ReadTable(byte[] bytes, int memberIndex)
    {
        Require(bytes.Length >= 16, "Truncated cast table.");
        int instructions = checked((int)U32(bytes, 0));
        int strings = checked((int)U32(bytes, 4));
        int stringLength = checked((int)U32(bytes, 8));
        Require(strings >= 16 && strings <= bytes.Length && stringLength <= bytes.Length - strings,
            "Cast string table outside member.");
        var result = new List<CastRecord>();
        int cursor = 16, read = 0;
        while (cursor < strings)
        {
            if (U32(bytes, cursor) == UInt32.MaxValue) { cursor += 4; continue; }
            int offset = cursor, tag = BitConverter.ToUInt16(bytes, cursor), count = bytes[cursor + 2];
            int header = (3 + ((count + 3) / 4) + 3) & ~3;
            Require(cursor + header + count * 4 <= strings, "Cast instruction exceeds stream.");
            int values = cursor + header;
            if (tag == 3)
            {
                Require(count == 5 && bytes[offset + 3] == 0x05 && bytes[offset + 4] == 0x01,
                    "Unexpected cast parameter types.");
                uint kind = U32(bytes, values + 4), nameOffset = U32(bytes, values + 12);
                if (nameOffset != UInt32.MaxValue)
                {
                    Require(nameOffset < stringLength, "Cast name offset exceeds string table.");
                    int start = checked(strings + (int)nameOffset), end = start;
                    while (end < strings + stringLength && bytes[end] != 0) end++;
                    Require(end < strings + stringLength && end > start, "Unterminated or empty cast name.");
                    string name = Encoding.ASCII.GetString(bytes, start, end - start);
                    foreach (char c in name) Require(c >= 32 && c < 127, "Non-ASCII cast source name.");
                    result.Add(new CastRecord { Name = name, Kind = kind, CharacterId = U32(bytes, values + 4),
                        MemberIndex = memberIndex, RecordOffset = offset });
                }
            }
            cursor += header + count * 4;
            read++;
        }
        Require(cursor == strings && read == instructions, "Cast instruction count or boundary mismatch.");
        return result;
    }

    public static string[] ReadSpriteAnimations(byte[] bytes, int tailOffset, int frameCount)
    {
        Require(tailOffset >= 4 && tailOffset <= bytes.Length - 34 && frameCount > 0,
            "Truncated sprite animation header.");
        int count = checked((int)U32(bytes, tailOffset + 30));
        Require(count > 0 && count <= 4096, "Invalid animation name count.");
        int cursor = tailOffset + 34;
        var names = new string[count];
        for (int i = 0; i < count; i++)
        {
            Require(cursor <= bytes.Length - 30, "Truncated animation name.");
            int end = cursor;
            while (end < cursor + 30 && bytes[end] != 0) end++;
            Require(end < cursor + 30, "Unterminated animation name.");
            names[i] = Encoding.ASCII.GetString(bytes, cursor, end - cursor);
            foreach (char c in names[i]) Require(c >= 32 && c < 127, "Non-ASCII animation name.");
            cursor += 30;
        }
        for (int i = 0; i < count; i++)
        {
            int steps = checked((int)U32(bytes, cursor));
            cursor += 4;
            Require(steps >= 0 && steps <= (bytes.Length - cursor) / 12, "Truncated animation step arrays.");
            for (int j = 0; j < steps; j++)
                Require(U32(bytes, cursor + steps * 8 + j * 4) < frameCount, "Animation frame index out of bounds.");
            cursor += steps * 12;
        }
        Require(cursor == bytes.Length, "Unexplained sprite animation bytes.");
        return names;
    }
}
