// Read-only proof of the spell and skill record layout, and the only two files that carry it.
// The census rows for data/data/prm/spelltable.bin and data/data/prm/skilltable.bin are byte ranges
// in the ROM. Each file is tested against one rule, with no fallback:
//   head   u32 count, u32 pool offset, u32 pool size, u32 extra
//   record u16 tag, u8 argc, u8 two-bit type map, pad to 4, then argc u32 words
//   pool   the bytes [pool, pool + poolSize) hold NUL-separated text
// A file closes only when the walk of exactly `count` records stops at or before the pool, every
// byte between the walk end and the pool is 0x00 or 0xFF, and every byte after the pool is 0xFF.
// Two files that close under the same rule are the second copy of the family. Nothing is guessed:
// a file that does not close is written with its cause and the run fails.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixSpellSkillTables
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    sealed class Row
    {
        public string File, Sha;
        public long Offset, Size;
        public int Count, Pool, PoolSize, Extra, Records, WalkEnd, Tail;
        public string Cause = "", PoolText = "";
        public bool Closed;
        public SortedDictionary<int, int> Tags = new SortedDictionary<int, int>();
        public List<int[]> Args = new List<int[]>();
        public List<int> Argc = new List<int>(), T = new List<int>(), Types = new List<int>();
    }
    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixSpellSkillTables <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);
        byte[] rom = File.ReadAllBytes(romPath);
        string[] wanted = { "data/data/prm/spelltable.bin", "data/data/prm/skilltable.bin" };
        var rows = new List<Row>();
        string[] lines = File.ReadAllLines(censusPath);
        string[] head = lines[0].Split(',');
        int cLayer = Array.IndexOf(head, "layer"), cPath = Array.IndexOf(head, "path"), cOffset = Array.IndexOf(head, "offset"),
            cSize = Array.IndexOf(head, "size"), cSha = Array.IndexOf(head, "sha256");
        if (cLayer < 0 || cPath < 0 || cOffset < 0 || cSize < 0 || cSha < 0)
        {
            Console.Error.WriteLine("census lacks layer/path/offset/size/sha256");
            return 2;
        }
        for (int i = 1; i < lines.Length; i++)
        {
            string[] f = Split(lines[i], head.Length);
            if (f == null || f[cLayer] != "rom") continue;
            bool hit = false;
            foreach (string w in wanted) if (f[cPath] == w) hit = true;
            if (!hit) continue;
            var row = new Row { File = f[cPath], Offset = long.Parse(f[cOffset], Inv), Size = long.Parse(f[cSize], Inv), Sha = f[cSha] };
            if (row.Offset < 0 || row.Size < 16 || row.Offset + row.Size > rom.Length)
            {
                row.Cause = "census range is outside the ROM";
                rows.Add(row);
                continue;
            }
            row.Args.Clear(); row.Argc.Clear(); row.T.Clear(); row.Types.Clear();
            Parse(rom, row);
            rows.Add(row);
        }
        foreach (string w in wanted)
            if (!rows.Exists(r => r.File == w))
            {
                var missing = new Row { File = w, Cause = "census has no rom row for this path" };
                rows.Add(missing);
            }
        rows.Sort((a, b) => string.CompareOrdinal(a.File, b.File));
        var json = new JavaScriptSerializer();
        var summary = new Dictionary<string, object>();
        var list = new List<object>();
        foreach (var r in rows)
        {
            var recs = new List<object>();
            for (int i = 0; i < r.Args.Count; i++)
            {
                var rec = new Dictionary<string, object>
                {
                    { "file", Path.GetFileName(r.File) }, { "record_index", i }, { "tag", r.T[i] },
                    { "argc", r.Argc[i] }, { "types", r.Types[i] }
                };
                for (int a = 0; a < 9; a++) rec["arg" + a] = a < r.Args[i].Length ? (object)r.Args[i][a] : null;
                recs.Add(rec);
            }
            list.Add(new Dictionary<string, object>
            {
                { "file", r.File }, { "offset", r.Offset }, { "size", r.Size }, { "sha256", r.Sha },
                { "count", r.Count }, { "pool_offset", r.Pool }, { "pool_size", r.PoolSize }, { "extra", r.Extra },
                { "records", r.Records }, { "walk_end", r.WalkEnd }, { "tail_bytes", r.Tail },
                { "pool_text", r.PoolText }, { "closed", r.Closed }, { "cause", r.Cause },
                { "tags", TagMap(r.Tags) }, { "records_out", recs }
            });
        }
        summary["files"] = list;
        summary["closed"] = rows.TrueForAll(r => r.Closed);
        summary["records"] = Sum(rows, r => r.Records);
        summary["closed_files"] = rows.FindAll(r => r.Closed).Count;
        summary["files_tested"] = rows.Count;
        File.WriteAllText(Path.Combine(outDir, "spell-skill-tables.json"), json.Serialize(summary), new UTF8Encoding(false));
        int maxArgc = 0;
        foreach (var r in rows) foreach (int a in r.Argc) if (a > maxArgc) maxArgc = a;
        var csv = new StringBuilder();
        csv.Append("file,record_index,tag,argc,types");
        for (int a = 0; a < maxArgc; a++) csv.Append(",arg").Append(a);
        csv.AppendLine();
        foreach (var r in rows)
            for (int i = 0; i < r.Args.Count; i++)
            {
                csv.Append(Path.GetFileName(r.File)).Append(',').Append(i).Append(',').Append(r.T[i]).Append(',')
                    .Append(r.Argc[i]).Append(',').Append("0x").Append(r.Types[i].ToString("X2", Inv));
                for (int a = 0; a < maxArgc; a++) csv.Append(',').Append(a < r.Args[i].Length ? r.Args[i][a].ToString(Inv) : "");
                csv.AppendLine();
            }
        File.WriteAllText(Path.Combine(outDir, "spell-skill-records.csv"), csv.ToString(), new UTF8Encoding(false));
        foreach (var r in rows)
            Console.WriteLine((r.Closed ? "CLOSED " : "REFUSED ") + r.File + ": " + r.Records + " of " + r.Count
                + " records, walk end " + r.WalkEnd + ", pool " + r.Pool + " + " + r.PoolSize + ", tail " + r.Tail
                + (r.Cause.Length > 0 ? ", " + r.Cause : ""));
        Console.WriteLine("closed " + summary["closed_files"] + " of " + summary["files_tested"] + " files, "
            + summary["records"] + " records, out " + outDir);
        return rows.TrueForAll(r => r.Closed) ? 0 : 1;
    }
    static Dictionary<string, int> TagMap(SortedDictionary<int, int> tags)
    {
        var map = new Dictionary<string, int>();
        foreach (var e in tags) map["0x" + e.Key.ToString("X4", Inv)] = e.Value;
        return map;
    }
    static int Sum(List<Row> rows, Func<Row, int> f) { int t = 0; foreach (var r in rows) t += f(r); return t; }
    static string[] Split(string line, int n)
    {
        var parts = line.Split(',');
        return parts.Length == n ? parts : null;
    }
    static void Parse(byte[] rom, Row r)
    {
        byte[] b = new byte[r.Size];
        Buffer.BlockCopy(rom, (int)r.Offset, b, 0, b.Length);
        r.Count = BitConverter.ToInt32(b, 0); r.Pool = BitConverter.ToInt32(b, 4);
        r.PoolSize = BitConverter.ToInt32(b, 8); r.Extra = BitConverter.ToInt32(b, 12);
        if (r.Count < 1 || r.Count > 20000) { r.Cause = "count " + r.Count + " is not plausible"; return; }
        if (r.Pool < 16 || r.Pool + r.PoolSize > b.Length) { r.Cause = "pool range is outside the file"; return; }
        int p = 16;
        for (int j = 0; j < r.Count; j++)
        {
            if (p + 4 > r.Pool) { r.Cause = "record " + j + " overruns the pool at " + p; return; }
            int tag = BitConverter.ToUInt16(b, p), argc = b[p + 2], types = b[p + 3];
            int argsAt = p + ((3 + (argc + 3) / 4 + 3) & ~3);
            if (argsAt + argc * 4 > r.Pool) { r.Cause = "record " + j + " arguments overrun the pool at " + p; return; }
            var v = new int[argc];
            for (int a = 0; a < argc; a++) v[a] = BitConverter.ToInt32(b, argsAt + a * 4);
            r.T.Add(tag); r.Argc.Add(argc); r.Types.Add(types); r.Args.Add(v);
            if (!r.Tags.ContainsKey(tag)) r.Tags[tag] = 0;
            r.Tags[tag]++;
            r.Records = j + 1;
            p = argsAt + argc * 4;
        }
        r.WalkEnd = p;
        for (int i = p; i < r.Pool; i++)
            if (b[i] != 0x00 && b[i] != 0xFF) { r.Cause = "non-padding byte 0x" + b[i].ToString("X2", Inv) + " at " + i + " before the pool"; return; }
        r.Tail = b.Length - (r.Pool + r.PoolSize);
        for (int i = r.Pool + r.PoolSize; i < b.Length; i++)
            if (b[i] != 0xFF) { r.Cause = "non-0xFF byte 0x" + b[i].ToString("X2", Inv) + " after the pool at " + i; return; }
        r.PoolText = Encoding.UTF8.GetString(b, r.Pool, r.PoolSize).Replace('\0', '|');
        r.Closed = true;
    }
}
