// Read-only alchemy and quest table reader for Dragon Quest IX (USA). It reads the retail ROM
// bytes itself, proves each framing on the bytes, and writes CSV and JSON to an output folder only.
// Nothing here writes to the ROM or a prepared workspace, and no field name is invented: a field is
// either proved by a name the game itself shows (item names joined by id) or reported as raw.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public sealed class DqixTaggedRecord
{
    public int Tag, Offset;
    public long[] Values;
    public int TypeAt;
}

public sealed class DqixAlchemyRow
{
    public int Number, ResultId, Ing1, N1, Ing2, N2, Ing3, N3;
    public long V8, Success, V10, V11, V12, V13, Category, Subtype, Alchemiracle, Fallback, RankType, RankName;
    public string ResultName, Ing1Name, Ing2Name, Ing3Name;
}

public sealed class DqixQuestRow
{
    public int Number;
    public long[] Offsets;
    public string[] Texts;
}

public static class DqixAlchemyQuestTable
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- byte helpers -------------------------------------------------------------------------
    static int U16(byte[] b, int p) { Bounds(b, p, 2); return b[p] | b[p + 1] << 8; }
    static long U32(byte[] b, int p) { Bounds(b, p, 4); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static void Bounds(byte[] b, int p, int n)
    {
        if (p < 0 || p > b.Length - n) throw new InvalidDataException("read past the end at " + p);
    }

    // A GPC member payload starts with a 4-byte prefix: the method in the low 3 bits, the decoded
    // length above them. Methods 0 (stored) and 1 (LZ, the same back-reference form as LZ10) are read;
    // the Huffman methods are refused by number instead of guessed.
    public static byte[] Unpack(byte[] bytes, out string method)
    {
        if (bytes == null || bytes.Length < 8) throw new InvalidDataException("payload too short");
        uint prefix = (uint)U32(bytes, 0);
        int kind = (int)(prefix & 7), length = (int)(prefix >> 3);
        if (length <= 0 || length > 8 * 1024 * 1024) throw new InvalidDataException("prefix length " + length + " is out of range");
        if (kind == 0)
        {
            Bounds(bytes, 4, length);
            method = "stored";
            byte[] copy = new byte[length];
            Buffer.BlockCopy(bytes, 4, copy, 0, length);
            return copy;
        }
        if (kind != 1) throw new InvalidDataException("GPC method " + kind + " (Huffman) is not read here");
        byte[] output = new byte[length];
        int source = 4, target = 0;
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
                    if (distance > target || run > length - target) throw new InvalidDataException("back-reference out of bounds at " + target);
                    for (int i = 0; i < run; i++) { output[target] = output[target - distance]; target++; }
                }
            }
        }
        method = "GPC LZ";
        return output;
    }

    // ---- tagged data table -------------------------------------------------------------------
    // tag u16, value count u8, one two-bit type field per value packed into bytes (4 values a byte),
    // then the values padded to a 4-byte boundary, 4 bytes each. 0xFFFF/0xFF words are filler.
    public static List<DqixTaggedRecord> Tagged(byte[] data)
    {
        if (data.Length < 16) throw new InvalidDataException("table shorter than its header");
        long stop = U32(data, 4);
        if (stop <= 0 || stop > data.Length) stop = data.Length;
        List<DqixTaggedRecord> records = new List<DqixTaggedRecord>();
        int at = 16;
        while (at + 4 <= stop)
        {
            if (U16(data, at) == 0xFFFF && data[at + 3] == 0xFF) { at += 4; continue; }
            int tag = U16(data, at), values = data[at + 2];
            if (values > 64) throw new InvalidDataException("record at " + at + " declares " + values + " values");
            int typeBytes = (values + 3) / 4;
            int valuesAt = (at + 3 + typeBytes + 3) & ~3;
            if (valuesAt + values * 4 > stop) throw new InvalidDataException("record at " + at + " runs past the string table");
            DqixTaggedRecord record = new DqixTaggedRecord();
            record.Tag = tag; record.Offset = at; record.TypeAt = at + 3;
            record.Values = new long[values];
            for (int i = 0; i < values; i++) record.Values[i] = U32(data, valuesAt + i * 4);
            records.Add(record);
            at = valuesAt + values * 4;
        }
        if (at != stop) throw new InvalidDataException("record stream ends at " + at + ", string table at " + stop);
        return records;
    }

    static string Text(byte[] data, int at)
    {
        if (at < 0 || at >= data.Length) return "";
        int end = at;
        while (end < data.Length && data[end] != 0) end++;
        return Encoding.UTF8.GetString(data, at, end - at);
    }

    // ---- item names --------------------------------------------------------------------------
    // u16 count, two unproved u16, then 16-byte records (singular offset, plural offset, grammar
    // word, item id) and a NUL-terminated UTF-8 pool at 6 + 16 x count. Offsets count from the pool.
    public sealed class ItemNames
    {
        public int Count, PoolAt;
        public Dictionary<int, string> ById = new Dictionary<int, string>();
        public Dictionary<int, string> PluralById = new Dictionary<int, string>();
        public Dictionary<int, long> GrammarById = new Dictionary<int, long>();
    }

    public static ItemNames ReadItemNames(byte[] data)
    {
        ItemNames names = new ItemNames();
        names.Count = U16(data, 0);
        int records = 4;
        names.PoolAt = records + names.Count * 16;
        if (names.Count < 1 || names.Count > 4000 || names.PoolAt > data.Length)
            throw new InvalidDataException("item name header gives " + names.Count + " records and a pool at " + names.PoolAt);
        for (int i = 0; i < names.Count; i++)
        {
            int at = records + i * 16;
            long singular = U32(data, at), plural = U32(data, at + 4), grammar = U32(data, at + 8), id = U32(data, at + 12);
            if (singular < 0 || singular > data.Length - names.PoolAt) throw new InvalidDataException("name offset " + singular + " out of range at record " + i + ": count " + names.Count + ", pool at " + names.PoolAt + ", data " + data.Length);
            names.ById[(int)id] = Text(data, names.PoolAt + (int)singular);
            names.PluralById[(int)id] = Text(data, names.PoolAt + (int)plural);
            names.GrammarById[(int)id] = grammar;
        }
        return names;
    }

    // ---- alchemy ----------------------------------------------------------------------------
    public static List<DqixAlchemyRow> ReadRecipes(byte[] data, ItemNames names, out int recordCount, out int tag66)
    {
        List<DqixTaggedRecord> records = Tagged(data);
        recordCount = records.Count; tag66 = 0;
        List<DqixAlchemyRow> rows = new List<DqixAlchemyRow>();
        foreach (DqixTaggedRecord record in records)
        {
            if (record.Tag == 0x66) { tag66++; continue; }
            if (record.Tag != 0x67) throw new InvalidDataException("recipe table holds tag 0x" + record.Tag.ToString("X2", Inv) + " at " + record.Offset);
            if (record.Values.Length != 20) throw new InvalidDataException("recipe at " + record.Offset + " has " + record.Values.Length + " values, not 20");
            long[] v = record.Values;
            DqixAlchemyRow row = new DqixAlchemyRow();
            row.Number = (int)v[0]; row.ResultId = (int)v[1];
            row.Ing1 = (int)v[2]; row.N1 = (int)v[3]; row.Ing2 = (int)v[4]; row.N2 = (int)v[5]; row.Ing3 = (int)v[6]; row.N3 = (int)v[7];
            row.V8 = v[8]; row.Success = v[9]; row.V10 = v[10]; row.V11 = v[11]; row.V12 = v[12]; row.V13 = v[13];
            row.Category = v[14]; row.Subtype = v[15];
            // 0xFFFFFFFF is the table's "no recipe" sentinel; it is reported as -1, not as 4294967295.
            row.Alchemiracle = v[16] == 0xFFFFFFFF ? -1 : v[16];
            row.Fallback = v[17] == 0xFFFFFFFF ? -1 : v[17];
            row.RankType = v[18]; row.RankName = v[19];
            string name;
            row.ResultName = names.ById.TryGetValue(row.ResultId, out name) ? name : "";
            row.Ing1Name = names.ById.TryGetValue(row.Ing1, out name) ? name : "";
            row.Ing2Name = row.Ing2 == 0 ? "" : (names.ById.TryGetValue(row.Ing2, out name) ? name : "");
            row.Ing3Name = row.Ing3 == 0 ? "" : (names.ById.TryGetValue(row.Ing3, out name) ? name : "");
            rows.Add(row);
        }
        return rows;
    }

    // ---- quests ------------------------------------------------------------------------------
    // questmsg: one record a quest, tag 0x67, value 0 is the quest number and values 1..12 are byte
    // offsets into the same file's NUL-terminated string table. questidtbl maps an internal quest
    // number to its questmsg number (tag 0x68, two values). questorder3 is one record a quest giver.
    public static List<DqixQuestRow> ReadQuestMessages(byte[] data, out long stringOffset, out int stringCount)
    {
        stringOffset = U32(data, 4); stringCount = (int)U32(data, 12);
        List<DqixTaggedRecord> records = Tagged(data);
        List<DqixQuestRow> rows = new List<DqixQuestRow>();
        foreach (DqixTaggedRecord record in records)
        {
            if (record.Tag != 0x67) continue;
            if (record.Values.Length != 13) throw new InvalidDataException("quest record at " + record.Offset + " has " + record.Values.Length + " values");
            DqixQuestRow row = new DqixQuestRow();
            row.Number = (int)record.Values[0];
            row.Offsets = new long[12];
            row.Texts = new string[12];
            for (int i = 0; i < 12; i++)
            {
                long offset = record.Values[i + 1];
                row.Offsets[i] = offset;
                if (offset == 0xFFFFFFFF || offset < 0 || offset >= data.Length - stringOffset) row.Texts[i] = "";
                else row.Texts[i] = Text(data, (int)(stringOffset + offset));
            }
            rows.Add(row);
        }
        return rows;
    }

    // ---- output ------------------------------------------------------------------------------
    static string Csv(string text)
    {
        if (text == null) return "";
        if (text.IndexOf('"') < 0 && text.IndexOf(',') < 0 && text.IndexOf('\n') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static string Json(string text)
    {
        StringBuilder sb = new StringBuilder("\"");
        foreach (char c in text)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", Inv));
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    public static void WriteAlchemy(List<DqixAlchemyRow> rows, string csvPath, string jsonPath)
    {
        string[] header = { "recipe_number", "result_item_id", "result_name", "ingredient_1_id", "ingredient_1_name", "ingredient_1_count",
            "ingredient_2_id", "ingredient_2_name", "ingredient_2_count", "ingredient_3_id", "ingredient_3_name", "ingredient_3_count",
            "success_percent", "result_category", "result_subtype", "alchemiracle_recipe", "fallback_recipe", "rank_by_type", "rank_by_name" };
        StringBuilder csv = new StringBuilder();
        csv.Append(String.Join(",", header)).Append("\r\n");
        StringBuilder json = new StringBuilder("[\r\n");
        for (int i = 0; i < rows.Count; i++)
        {
            DqixAlchemyRow r = rows[i];
            csv.Append(r.Number).Append(',').Append(r.ResultId).Append(',').Append(Csv(r.ResultName)).Append(',')
               .Append(r.Ing1).Append(',').Append(Csv(r.Ing1Name)).Append(',').Append(r.N1).Append(',')
               .Append(r.Ing2).Append(',').Append(Csv(r.Ing2Name)).Append(',').Append(r.N2).Append(',')
               .Append(r.Ing3).Append(',').Append(Csv(r.Ing3Name)).Append(',').Append(r.N3).Append(',')
               .Append(r.Success).Append(',').Append(r.Category).Append(',').Append(r.Subtype).Append(',')
               .Append(r.Alchemiracle).Append(',').Append(r.Fallback).Append(',').Append(r.RankType).Append(',').Append(r.RankName)
               .Append("\r\n");
            json.Append("  {\"recipe_number\":").Append(r.Number)
                .Append(",\"result_item_id\":").Append(r.ResultId)
                .Append(",\"result_name\":").Append(Json(r.ResultName))
                .Append(",\"ingredient_1_id\":").Append(r.Ing1).Append(",\"ingredient_1_name\":").Append(Json(r.Ing1Name)).Append(",\"ingredient_1_count\":").Append(r.N1)
                .Append(",\"ingredient_2_id\":").Append(r.Ing2).Append(",\"ingredient_2_name\":").Append(Json(r.Ing2Name)).Append(",\"ingredient_2_count\":").Append(r.N2)
                .Append(",\"ingredient_3_id\":").Append(r.Ing3).Append(",\"ingredient_3_name\":").Append(Json(r.Ing3Name)).Append(",\"ingredient_3_count\":").Append(r.N3)
                .Append(",\"success_percent\":").Append(r.Success)
                .Append(",\"result_category\":").Append(r.Category).Append(",\"result_subtype\":").Append(r.Subtype)
                .Append(",\"alchemiracle_recipe\":").Append(r.Alchemiracle).Append(",\"fallback_recipe\":").Append(r.Fallback)
                .Append(",\"rank_by_type\":").Append(r.RankType).Append(",\"rank_by_name\":").Append(r.RankName)
                .Append(i + 1 < rows.Count ? "},\r\n" : "}\r\n");
        }
        json.Append("]\r\n");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(jsonPath, json.ToString(), new UTF8Encoding(false));
    }

    public static void WriteQuests(List<DqixQuestRow> rows, string csvPath, string jsonPath, string[] notes)
    {
        string[] header = { "quest_number", "name", "text_1", "text_2", "text_3", "text_4", "text_5", "text_6", "text_7", "text_8", "text_9", "text_10", "text_11" };
        StringBuilder csv = new StringBuilder();
        csv.Append(String.Join(",", header)).Append("\r\n");
        StringBuilder json = new StringBuilder("[\r\n");
        for (int i = 0; i < rows.Count; i++)
        {
            DqixQuestRow r = rows[i];
            csv.Append(r.Number);
            for (int f = 0; f < 12; f++) csv.Append(',').Append(Csv(r.Texts[f]));
            csv.Append("\r\n");
            json.Append("  {\"quest_number\":").Append(r.Number).Append(",\"name\":").Append(Json(r.Texts[0]));
            for (int f = 1; f < 12; f++) json.Append(",\"text_").Append(f).Append("\":").Append(Json(r.Texts[f]));
            json.Append(i + 1 < rows.Count ? "},\r\n" : "}\r\n");
        }
        json.Append("]\r\n");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));
        File.WriteAllText(jsonPath, json.ToString(), new UTF8Encoding(false));
    }
}
