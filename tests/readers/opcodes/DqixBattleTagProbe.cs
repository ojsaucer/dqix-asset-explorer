// Read-only look at the battle-action records that fail their tag check. It reads the record CSV the
// battle-action reader already wrote, applies the same predicates the opcode pass uses, and prints
// every failing record with its raw values and its type bits, so the shape can be judged from the
// bytes instead of from the count.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixBattleTagProbe
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    // Same predicates as DqixOpcodeNames.ValidateActionTag for the three tags that fail.
    static bool Fits(int tag, int values, int types, uint value0, uint value1)
    {
        if (tag == 1) return values <= 2;
        if (tag == 8) return values <= 1 && (values == 0 || value0 <= 60000);
        if (tag == 79) return values <= 2 && value0 <= 6;
        return true;
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 2)
        {
            Console.Error.WriteLine("usage: DqixBattleTagProbe <battle-action-records.csv> <outDir>");
            return 2;
        }
        string records = args[0], outDir = args[1];
        if (!File.Exists(records)) { Console.Error.WriteLine("records not found: " + records); return 2; }
        Directory.CreateDirectory(outDir);

        string[][] rows = ReadCsv(records);
        if (rows.Length < 2) { Console.Error.WriteLine("no rows"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < rows[0].Length; c++) col[rows[0][c]] = c;

        int total = 0, failed = 0;
        Dictionary<string, int> shapes = new Dictionary<string, int>(StringComparer.Ordinal);
        StringBuilder csv = new StringBuilder();
        csv.Append("path,member,record_index,section,offset,tag,value_count,type_bits,value_0,value_1,value_2,value_3,value_4,value_5,value_6,value_7\n");
        for (int i = 1; i < rows.Length; i++)
        {
            string[] f = rows[i];
            if (f.Length < rows[0].Length) continue;
            int tag = Int32.Parse(f[col["tag"]], Inv);
            if (tag != 1 && tag != 8 && tag != 79) continue;
            total++;
            int values = Int32.Parse(f[col["value_count"]], Inv), types = Int32.Parse(f[col["type_bits"]], Inv);
            uint value0 = U(f, col["value_0"]), value1 = U(f, col["value_1"]);
            string shape = tag + "|n=" + values + "|t0=" + (types & 3) + "|v0=" + value0;
            int seen; shapes.TryGetValue("tag " + shape, out seen); shapes["tag " + shape] = seen + 1;
            if (Fits(tag, values, types, value0, value1)) continue;
            failed++;
            csv.Append(String.Join(",", new string[] {
                f[col["path"]], f[col["member"]], f[col["record_index"]], f[col["section"]], f[col["offset"]],
                tag.ToString(Inv), values.ToString(Inv), types.ToString(Inv),
                f[col["value_0"]], f[col["value_1"]], f[col["value_2"]], f[col["value_3"]],
                f[col["value_4"]], f[col["value_5"]], f[col["value_6"]], f[col["value_7"]] })).Append('\n');
            Console.WriteLine("fail " + f[col["path"]] + " ! " + f[col["member"]] + " record " + f[col["record_index"]]
                + " offset " + f[col["offset"]] + " tag " + tag + " values " + values + " types 0x" + types.ToString("X2", Inv)
                + " [" + f[col["value_0"]] + " " + f[col["value_1"]] + " " + f[col["value_2"]] + " " + f[col["value_3"]] + "]");
        }

        File.WriteAllText(Path.Combine(outDir, "battle-tag-failures.csv"), csv.ToString(), new UTF8Encoding(false));
        List<KeyValuePair<string, int>> order = new List<KeyValuePair<string, int>>(shapes);
        order.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
        List<Dictionary<string, object>> table = new List<Dictionary<string, object>>();
        foreach (KeyValuePair<string, int> pair in order)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Shape"] = pair.Key; row["Records"] = pair.Value;
            table.Add(row);
        }
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "The battle-action record CSV read back and filtered with the same predicates as DqixOpcodeNames.ValidateActionTag.";
        summary["RecordsOnTheThreeTags"] = total;
        summary["Failed"] = failed;
        summary["Shapes"] = table;
        File.WriteAllText(Path.Combine(outDir, "battle-tag-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine("records on tags 1/8/79 " + total + ", failed " + failed);
        foreach (Dictionary<string, object> row in table) Console.WriteLine("  " + row["Records"] + "  " + row["Shape"]);
        return 0;
    }

    static uint U(string[] f, int at)
    {
        if (f.Length <= at || f[at].Length == 0) return 0;
        return UInt32.Parse(f[at], Inv);
    }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        List<string> field = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8))
        {
            int ch;
            while ((ch = reader.Read()) >= 0)
            {
                char c = (char)ch;
                if (quoted)
                {
                    if (c == '"') { if (reader.Peek() == '"') { cell.Append('"'); reader.Read(); } else quoted = false; }
                    else cell.Append(c);
                    continue;
                }
                if (c == '"') { quoted = true; continue; }
                if (c == ',') { field.Add(cell.ToString()); cell.Length = 0; continue; }
                if (c == '\n') { field.Add(cell.ToString()); cell.Length = 0; rows.Add(field.ToArray()); field.Clear(); continue; }
                if (c == '\r') continue;
                cell.Append(c);
            }
        }
        if (cell.Length > 0 || field.Count > 0) { field.Add(cell.ToString()); rows.Add(field.ToArray()); }
        return rows.ToArray();
    }
}
