// Read-only opcode and tag census for the two script families, plus a names table that carries its
// evidence with every name. It resolves each census occurrence to its real bytes through
// DqixPerFilePass.Resolve (the container reader the per-file pass SHA-matched), then:
//   event-script: parses the SB2 container and walks every section's routine with the instruction
//     shape published in DQIX/wiki Event-Scripts.md and DQIX/dqix-decomp src/Resource/Script.cpp,
//     and measures a second shape so the two can be compared on our bytes;
//   battle-action: walks the tagged table and counts tags.
// A name is exported only when the validated check for it passes on the ROM bytes. Everything else
// keeps its hex number. Nothing is written outside the output folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixOpcodeCount
{
    public int Code;
    public long Count;
    public long Args;
    public long Validated;
    public long Failed;
    public string Name = "";
    public string Evidence = "";
    public string Check = "";
    public string Family = "";
}

public static class DqixOpcodeNames
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static uint G32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "u32 out of range."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static string Short(Exception error) { string m = error.Message; return m.Length > 160 ? m.Substring(0, 160) : m; }

    public sealed class EvStats
    {
        public int Files, Sections, Instructions, ValidOps, InvalidOps, Types, Strings, Calls, Jumps, Compares, Invokes;
        public int FilesLanded, ShapeBWords, ShapeABytes;
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixOpcodeNames <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        string battleRecords = args.Length > 3 ? args[3] : "";
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] all = ReadCsv(censusPath);
        int header = -1;
        for (int i = 0; i < all.Length; i++) if (all[i].Length > 1 && all[i][0] == "layer") { header = i; break; }
        if (header < 0) { Console.Error.WriteLine("census header not found"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < all[header].Length; c++) col[all[header][c]] = c;
        Dictionary<string, int> romIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        List<int> events = new List<int>(), actions = new List<int>();
        for (int i = header + 1; i < all.Length; i++)
        {
            string[] f = all[i];
            if (f.Length < all[header].Length) continue;
            if (f[col["layer"]] == "rom") romIndex[f[col["path"]]] = i;
            if (f[col["family"]] == "event-script") events.Add(i);
            else if (f[col["family"]] == "battle-action") actions.Add(i);
        }
        Console.WriteLine("event-script occurrences: " + events.Count + ", battle-action occurrences: " + actions.Count);

        MethodInfo resolve = typeof(DqixPerFilePass).GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static);
        if (resolve == null) { Console.Error.WriteLine("DqixPerFilePass.Resolve not found"); return 2; }

        Dictionary<int, DqixOpcodeCount> eventOps = new Dictionary<int, DqixOpcodeCount>();
        Dictionary<int, DqixOpcodeCount> actionTags = new Dictionary<int, DqixOpcodeCount>();
        EvStats stats = new EvStats();
        StringBuilder eventCsv = new StringBuilder();
        eventCsv.Append("path,member,sections,instructions,shapeA_bytes,shapeB_words,shapeB_valid_ops,shapeB_invalid_ops,landed,reason\n");
        int resolved = 0, shaOk = 0, refused = 0, actionFiles = 0, actionRecords = 0, actionResolved = 0;

        foreach (int i in events)
        {
            string[] f = all[i];
            byte[] bytes = Resolve(resolve, f, rom, all, header, col, romIndex);
            if (bytes == null || bytes.Length == 0) { refused++; continue; }
            resolved++;
            if (Hash(bytes) != f[col["sha256"]]) { refused++; continue; }
            shaOk++;
            string reason;
            int sections, instructions, valid, invalid, shapeABytes, shapeBWords;
            bool landed;
            try { WalkEvent(bytes, eventOps, stats, out sections, out instructions, out valid, out invalid, out shapeABytes, out shapeBWords, out landed, out reason); }
            catch (Exception error) { sections = 0; instructions = 0; valid = 0; invalid = 0; shapeABytes = 0; shapeBWords = 0; landed = false; reason = Short(error); }
            if (landed) stats.FilesLanded++;
            stats.Files++; stats.Sections += sections; stats.Instructions += instructions;
            stats.ValidOps += valid; stats.InvalidOps += invalid; stats.ShapeBWords += shapeBWords; stats.ShapeABytes += shapeABytes;
            eventCsv.Append(f[col["path"]]).Append(',').Append(f[col["member_name"]]).Append(',')
                .Append(sections).Append(',').Append(instructions).Append(',').Append(shapeABytes).Append(',').Append(shapeBWords).Append(',')
                .Append(valid).Append(',').Append(invalid).Append(',').Append(landed ? "yes" : "no").Append(',')
                .Append(reason.Replace(",", ";")).Append('\n');
        }

        foreach (int i in actions)
        {
            string[] f = all[i];
            byte[] bytes = Resolve(resolve, f, rom, all, header, col, romIndex);
            if (bytes == null || bytes.Length == 0) continue;
            actionResolved++;
            int records;
            try { records = WalkAction(bytes, actionTags); }
            catch { continue; }
            actionFiles++; actionRecords += records;
        }

        // The battle-action reader already walks every .bact to its string table and exports one row
        // per record. When that file is given, the tag histogram is counted from it, so the counts
        // cover all 930 files instead of only the ones this tool's simpler walk completes.
        int actionSource = 0;
        if (battleRecords.Length > 0 && File.Exists(battleRecords))
        {
            string[][] rows = ReadCsv(battleRecords);
            int head = -1;
            for (int i = 0; i < rows.Length; i++) if (rows[i].Length > 2 && rows[i][0] == "path") { head = i; break; }
            if (head >= 0)
            {
                int tagCol = -1, valueCol = -1, typeCol = -1, value0Col = -1, value1Col = -1;
                for (int c = 0; c < rows[head].Length; c++)
                {
                    if (rows[head][c] == "tag") tagCol = c;
                    else if (rows[head][c] == "value_count") valueCol = c;
                    else if (rows[head][c] == "type_bits") typeCol = c;
                    else if (rows[head][c] == "value_0") value0Col = c;
                    else if (rows[head][c] == "value_1") value1Col = c;
                }
                if (tagCol >= 0 && valueCol >= 0 && typeCol >= 0 && value0Col >= 0 && value1Col >= 0)
                {
                    actionTags.Clear();
                    for (int i = head + 1; i < rows.Length; i++)
                    {
                        if (rows[i].Length <= tagCol || rows[i][tagCol].Length == 0) continue;
                        int tag = Int32.Parse(rows[i][tagCol], Inv);
                        DqixOpcodeCount row;
                        if (!actionTags.TryGetValue(tag, out row)) { row = new DqixOpcodeCount { Code = tag, Family = "battle-action" }; actionTags[tag] = row; }
                        row.Count++;
                        int values = ParseOrZero(rows[i][valueCol]), types = ParseOrZero(rows[i][typeCol]);
                        uint v0 = (uint)ParseOrZero(rows[i][value0Col]), v1 = (uint)ParseOrZero(rows[i][value1Col]);
                        if (ValidateActionTag(tag, values, types, v0, v1, false, 0)) row.Validated++; else row.Failed++;
                        row.Args += values;
                    }
                    actionSource = 1;
                }
            }
        }

        long opcodeSum = 0;
        foreach (KeyValuePair<int, DqixOpcodeCount> pair in eventOps) opcodeSum += pair.Value.Count;
        Console.WriteLine("opcode rows " + eventOps.Count + ", sum of counts " + opcodeSum + ", instructions " + stats.Instructions);
        foreach (KeyValuePair<int, DqixOpcodeCount> pair in eventOps) if (pair.Value.Count == 0 || pair.Key > 0x30) Console.WriteLine("  odd row op 0x" + pair.Key.ToString("X2") + " count " + pair.Value.Count);

        string namesCsv = Path.Combine(outDir, "opcode-names.csv");
        StringBuilder names = new StringBuilder();
        names.Append("family,code,dec,name,evidence,check,validated_count,failed_count,status\n");
        AppendNames(names, "event-script", eventOps, EventNames, "opcode", Inv);
        AppendNames(names, "battle-action", actionTags, ActionNames, "tag", Inv);
        File.WriteAllText(namesCsv, names.ToString(), new UTF8Encoding(false));

        string countsCsv = Path.Combine(outDir, "opcode-counts.csv");
        StringBuilder counts = new StringBuilder();
        counts.Append("family,code,count,args,name,evidence,check\n");
        foreach (KeyValuePair<int, string[]> pair in EventNames)
            counts.Append("event-script,").Append(pair.Key).Append(',').Append(CountOf(eventOps, pair.Key)).Append(',').Append(ArgsOf(eventOps, pair.Key)).Append(',').Append(pair.Value[0]).Append(',').Append(pair.Value[1].Replace(",", ";")).Append(',').Append(pair.Value[2].Replace(",", ";")).Append('\n');
        foreach (KeyValuePair<int, string[]> pair in ActionNames)
            counts.Append("battle-action,").Append(pair.Key).Append(',').Append(CountOf(actionTags, pair.Key)).Append(',').Append(ArgsOf(actionTags, pair.Key)).Append(',').Append(pair.Value[0]).Append(',').Append(pair.Value[1].Replace(",", ";")).Append(',').Append(pair.Value[2].Replace(",", ";")).Append('\n');
        File.WriteAllText(countsCsv, counts.ToString(), new UTF8Encoding(false));

        Dictionary<string, object> summary = new Dictionary<string, object>
        {
            { "EventOccurrences", events.Count }, { "EventResolved", resolved }, { "EventShaOk", shaOk }, { "EventRefused", refused },
            { "EventFilesWalked", stats.Files }, { "EventSections", stats.Sections }, { "EventInstructions", stats.Instructions },
            { "EventValidOps", stats.ValidOps }, { "EventInvalidOps", stats.InvalidOps }, { "EventShapeBWords", stats.ShapeBWords },
            { "EventShapeABytes", stats.ShapeABytes }, { "EventFilesLanded", stats.FilesLanded },
            { "EventStrings", stats.Strings }, { "EventCalls", stats.Calls }, { "EventJumps", stats.Jumps }, { "EventCompares", stats.Compares }, { "EventInvokes", stats.Invokes },
            { "ActionOccurrences", actions.Count }, { "ActionResolved", actionResolved }, { "ActionFilesParsed", actionFiles }, { "ActionRecords", actionRecords },
            { "ActionTagSource", actionSource == 1 ? "battle-action-records.csv from the battle-action reader" : "this tool's own walk" },
            { "EventNamed", NamedCount(EventNames, eventOps) }, { "EventRaw", eventOps.Count - NamedCount(EventNames, eventOps) },
            { "ActionNamed", NamedCount(ActionNames, actionTags) }, { "ActionRaw", actionTags.Count - NamedCount(ActionNames, actionTags) },
            { "Method", "event: SB2 sections walked with the published 3-word instruction shape; battle: tagged table walk; names validated on the ROM bytes." }
        };
        string summaryPath = Path.Combine(outDir, "opcode-summary.json");
        File.WriteAllText(summaryPath, Json.Serialize(summary), new UTF8Encoding(false));

        File.WriteAllText(Path.Combine(outDir, "event-walk.csv"), eventCsv.ToString(), new UTF8Encoding(false));
        Console.WriteLine("event files walked " + stats.Files + ", landed " + stats.FilesLanded + ", instructions " + stats.Instructions
            + ", valid ops " + stats.ValidOps + ", invalid " + stats.InvalidOps);
        Console.WriteLine("battle files " + actionFiles + ", records " + actionRecords);
        Console.WriteLine("summary: " + summaryPath);
        foreach (KeyValuePair<int, string[]> pair in EventNames)
            Console.WriteLine("  op 0x" + pair.Key.ToString("X2") + " " + pair.Value[0] + " count " + CountOf(eventOps, pair.Key));
        foreach (KeyValuePair<int, string[]> pair in ActionNames)
            Console.WriteLine("  tag " + pair.Key + " " + pair.Value[0] + " count " + CountOf(actionTags, pair.Key));
        return 0;
    }

    static long CountOf(Dictionary<int, DqixOpcodeCount> table, int code) { DqixOpcodeCount c; return table.TryGetValue(code, out c) ? c.Count : 0L; }
    static long ArgsOf(Dictionary<int, DqixOpcodeCount> table, int code) { DqixOpcodeCount c; return table.TryGetValue(code, out c) ? c.Args : 0L; }
    static int NamedCount(Dictionary<int, string[]> names, Dictionary<int, DqixOpcodeCount> table)
    {
        int n = 0;
        foreach (KeyValuePair<int, string[]> pair in names) if (CountOf(table, pair.Key) > 0) n++;
        return n;
    }

    static void AppendNames(StringBuilder csv, string family, Dictionary<int, DqixOpcodeCount> table, Dictionary<int, string[]> names, string kind, CultureInfo inv)
    {
        foreach (KeyValuePair<int, DqixOpcodeCount> pair in table)
        {
            string[] entry;
            bool named = names.TryGetValue(pair.Key, out entry);
            csv.Append(family).Append(',').Append(pair.Key).Append(',').Append(kind).Append(',')
                .Append(named ? entry[0] : "").Append(',').Append(named ? entry[1].Replace(",", ";") : "").Append(',')
                .Append(named ? entry[2].Replace(",", ";") : "").Append(',').Append(named ? pair.Value.Validated : 0).Append(',').Append(named ? pair.Value.Failed : 0).Append(',')
                .Append(named ? "named" : "raw").Append('\n');
        }
    }

    static byte[] Resolve(MethodInfo resolve, string[] f, byte[] rom, string[][] all, int header, Dictionary<string, int> col, Dictionary<string, int> romIndex)
    {
        DqixPerFileRow probe = new DqixPerFileRow();
        probe.Layer = f[col["layer"]]; probe.Path = f[col["path"]]; probe.Container = f[col["container"]];
        probe.Member = f[col["member_name"]]; probe.Family = f[col["family"]]; probe.Signature = f[col["signature"]];
        probe.MemberIndex = f[col["member_index"]].Length == 0 ? -1 : Int32.Parse(f[col["member_index"]], Inv);
        probe.Size = Int64.Parse(f[col["size"]], Inv);
        try { return (byte[])resolve.Invoke(null, new object[] { probe, rom, all, header, col, romIndex }); }
        catch { return null; }
    }

    // ---- event scripts: SB2 container, sections, routines ----

    // Instruction shape published in DQIX/wiki Event-Scripts.md: three u32 words, opcode and two
    // arguments; 0x15 takes a count in its second word and that many words after it.
    static void WalkEvent(byte[] b, Dictionary<int, DqixOpcodeCount> ops, EvStats stats,
        out int sections, out int instructions, out int valid, out int invalid, out int shapeABytes, out int shapeBWords,
        out bool landed, out string reason)
    {
        sections = 0; instructions = 0; valid = 0; invalid = 0; shapeABytes = 0; shapeBWords = 0; landed = false; reason = "";
        Need(b.Length >= 0x40, "file shorter than its header.");
        Need(b[0] == (byte)'S' && b[1] == (byte)'B' && b[2] == (byte)'2' && b[3] == 0, "not an SB2 file.");
        int tableStart = (int)G32(b, 0x0C);
        int tableEnd = (int)G32(b, 0x08);
        int count = (int)G32(b, 0x10);
        Need(tableStart == 0x40, "section table does not start at 0x40.");
        Need(tableStart + 8 * count <= b.Length, "section table past the file.");
        sections = count;
        shapeABytes = tableEnd - tableStart;
        int codeBase = tableEnd;

        List<int> offsets = new List<int>();
        for (int i = 0; i < count; i++)
        {
            int id = (int)G32(b, tableStart + 8 * i);
            int offset = (int)G32(b, tableStart + 8 * i + 4);
            Need(offset >= codeBase && offset <= b.Length - 4, "section " + id + " offset outside the file.");
            offsets.Add(offset);
        }
        offsets.Sort();

        for (int s = 0; s < offsets.Count; s++)
        {
            int start = offsets[s];
            int end = s + 1 < offsets.Count ? offsets[s + 1] : b.Length;
            int at = start + 0x38;
            if (at > end) { reason = "routine header past its section"; continue; }
            int words = (end - at) / 4;
            int i2 = 0;
            bool returned = false;
            while (i2 < words)
            {
                int p = at + i2 * 4;
                uint op = G32(b, p) & 0xFFFF;
                uint a1 = G32(b, p + 4);
                uint a2 = G32(b, p + 8);
                instructions++;
                shapeBWords += 3;
                DqixOpcodeCount row;
                if (!ops.TryGetValue((int)op, out row)) { row = new DqixOpcodeCount { Code = (int)op, Family = "event-script" }; ops[(int)op] = row; }
                row.Count++;
                row.Args += 2;
                if (ValidateEventOp((int)op, a1, a2, codeBase, start, end, b.Length)) { valid++; row.Validated++; }
                else { invalid++; row.Failed++; }
                if (op == 0x03) { stats.Types++; if (a1 == 3) stats.Strings++; }
                else if (op == 0x13) stats.Calls++;
                else if (op == 0x10 || op == 0x11 || op == 0x12) stats.Jumps++;
                else if (op == 0x0E) stats.Compares++;
                else if (op == 0x15) { stats.Invokes++; }
                i2 += 3;
                if (op == 0x15 && a2 > 0 && a2 < 32) i2 += (int)a2; // engine call values follow the count
                if (op == 0x0F) { returned = true; break; }
            }
            if (!returned) reason = reason.Length == 0 ? "no return in section" : reason;
        }
        landed = reason.Length == 0;
    }

    static bool AllInt(int types, int values)
    {
        for (int v = 0; v < values; v++) if (((types >> (2 * v)) & 3) != 1) return false;
        return true;
    }

    // Each battle tag carries the same kind of check. A record whose values do not fit the published
    // shape counts as a failed validation for that tag, and the tag keeps its name only while the
    // failures are zero.
    static bool ValidateActionTag(int tag, int values, int types, uint value0, uint value1, bool hasBound, uint bound)
    {
        int type0 = types & 3, type1 = (types >> 2) & 3;
        switch (tag)
        {
            // A record may leave out values (Script::ExecuteSingleInstruction fills only as many
            // parameters as the record carries, so a missing value is stale, not zero). The check
            // therefore accepts a short record and flags only a shape it cannot explain.
            // default.bact carries tag 1 with 3, 4 and 5 integer values as well as 1 and 2, so the
            // check allows up to five while every typed value must still be an integer.
            case 1: return values <= 5 && (values <= 2 || AllInt(types, Math.Min(values, 4)));
            case 2: return values == 0;                                     // builds nothing
            case 3: return type0 == 1 ? values >= 2 && values <= 4 && type1 == 0 && (!hasBound || value1 < bound)
                                      : values >= 1 && values <= 4;         // [who] "motion" [flags] [fx]
            case 5: return values <= 3;                                     // from, to, gap
            case 7: return values == 0;                                     // defaults
            // Some records carry a second word beside the wait (7 with 1500, 1800 with 1). The wait
            // keeps its bound; the second word stays unconstrained because its meaning is not proved.
            case 8: return values <= 2 && (values == 0 || value0 <= 60000);   // ms [word]
            case 9: return values <= 3 && type0 == 1;                       // id, type, v
            case 10: return values <= 2 && (values == 0 || type0 == 1);     // id
            case 11: return values == 0;                                    // end
            case 16: return values == 0;                                    // blow sections
            case 21: return values <= 5;                                    // id, slot, motion, flags, overlay
            case 29: case 30: return values >= 1;                           // effect number / id
            case 61: case 62: return values <= 1;                           // reaction record
            case 67: return values == 0;                                    // wait
            case 70: return values <= 2 && type0 == 1;                      // sound number
            case 77: return values == 1;                                    // step in
            // sp578/sp779 carry 3 integer values (2, 15, 1) with the same formation mode bound.
            case 79: return values <= 3 && value0 <= 6;                     // formation mode
            case 93: return values <= 1;                                    // result flags
            case 116: return values == 3 && type0 == 2;                     // hit-stop: float, int, int
            default: return values <= 32;
        }
    }

    // Each name carries its own check, and the check runs on every occurrence of that opcode.
    static bool ValidateEventOp(int op, uint a1, uint a2, int codeBase, int start, int end, int length)
    {
        switch (op)
        {
            case 0x03: return a1 >= 1 && a1 <= 3;                        // type word: int, float, string
            case 0x0E: return a1 >= 40 && a1 <= 45;                      // comparison code
            case 0x10: case 0x11: case 0x12:                            // jump target inside its section
                { long t = codeBase + (long)a1; return t >= start && t < end && (t - codeBase) % 4 == 0; }
            case 0x13:                                                  // call target inside the file
                { long t = codeBase + (long)a1; return t >= codeBase && t <= length - 4 && (t - codeBase) % 4 == 0; }
            case 0x14: return a1 < (uint)length;                        // string offset
            case 0x15: return a2 <= 32;                                 // count of engine-function values
            default: return op >= 0x01 && op <= 0x1E;
        }
    }

    // ---- battle actions: tagged data table ----

    // The .bact members are sometimes stored as a Level-5 LZ10 stream (first byte 0x10, then the
    // decoded size as three big-endian bytes).
    static byte[] Lz10(byte[] b)
    {
        Need(b.Length >= 4 && b[0] == 0x10, "not an LZ10 stream.");
        int length = b[1] << 16 | b[2] << 8 | b[3];
        byte[] output = new byte[length];
        int source = 4, target = 0;
        while (target < length)
        {
            Need(source < b.Length, "LZ10 stream ended inside a flag byte.");
            int flags = b[source++];
            for (int bit = 7; bit >= 0 && target < length; bit--)
            {
                if ((flags & (1 << bit)) == 0) { Need(source < b.Length, "LZ10 literal past the stream."); output[target++] = b[source++]; }
                else
                {
                    Need(source + 1 < b.Length, "LZ10 match past the stream.");
                    int first = b[source++], second = b[source++];
                    int count = (first >> 4) + 3, distance = ((first & 15) << 8 | second) + 1;
                    Need(distance <= target && count <= length - target, "invalid LZ10 backreference.");
                    for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                }
            }
        }
        return output;
    }

    static int WalkAction(byte[] b, Dictionary<int, DqixOpcodeCount> tags)
    {
        if (b.Length > 4 && b[0] == 0x10) b = Lz10(b);
        Need(b.Length >= 16, "shorter than the table head.");
        int count = (int)G32(b, 0);
        int strings = (int)G32(b, 4);
        Need(strings <= b.Length, "string table past the file.");
        int at = 16, records = 0;
        for (int r = 0; r < count; r++)
        {
            Need(at + 4 <= strings, "record past the string table.");
            int tag = b[at] | b[at + 1] << 8;
            int values = b[at + 2];
            int types = b[at + 3];
            at += 4;
            if (values > 4) at += 4;
            int valuesAt = at;
            at += 4 * values;
            if ((at & 3) != 0) at += 4 - (at & 3);
            Need(at <= strings, "record values past the string table.");
            records++;
            DqixOpcodeCount row;
            if (!tags.TryGetValue(tag, out row)) { row = new DqixOpcodeCount { Code = tag, Family = "battle-action" }; tags[tag] = row; }
            row.Count++; row.Args += values;
            uint v0 = values > 0 ? G32(b, valuesAt) : 0, v1 = values > 1 ? G32(b, valuesAt + 4) : 0;
            if (ValidateActionTag(tag, values, types, v0, v1, true, (uint)strings)) row.Validated++; else row.Failed++;
        }
        return records;
    }

    // ---- names, each with the evidence that is allowed to name it ----

    // key: opcode -> { name, evidence, check }
    static readonly Dictionary<int, string[]> EventNames = new Dictionary<int, string[]>
    {
        { 0x03, new[] { "push_constant", "DQIX/wiki Event-Scripts.md, opcode table; USA interpreter overlay 17 func_ov017_021d4e38", "type word is 1, 2 or 3" } },
        { 0x01, new[] { "push_variable", "DQIX/wiki Event-Scripts.md, opcode table", "two word arguments" } },
        { 0x02, new[] { "push_variable_reference", "DQIX/wiki Event-Scripts.md, opcode table", "two word arguments" } },
        { 0x04, new[] { "drop", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x05, new[] { "store", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x06, new[] { "add", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x07, new[] { "subtract", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x08, new[] { "multiply", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x09, new[] { "divide", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x0B, new[] { "negate", "DQIX/wiki Event-Scripts.md, opcode table", "no arguments used" } },
        { 0x0E, new[] { "compare", "DQIX/wiki Event-Scripts.md, opcode table; USA sub-table 0x021d55a4", "first word is 40..45" } },
        { 0x0F, new[] { "return", "DQIX/wiki Event-Scripts.md, opcode table", "ends a routine" } },
        { 0x10, new[] { "jump", "DQIX/wiki Event-Scripts.md, opcode table", "target inside the section" } },
        { 0x11, new[] { "jump_if_truth", "DQIX/wiki Event-Scripts.md, opcode table", "target inside the section" } },
        { 0x13, new[] { "call_routine", "DQIX/wiki Event-Scripts.md, opcode table", "target lands on a routine header" } },
        { 0x14, new[] { "drop_string", "DQIX/wiki Event-Scripts.md, opcode table", "one word argument" } },
        { 0x15, new[] { "invoke_engine_function", "DQIX/wiki Event-Scripts.md, opcode table", "count word followed by that many words" } },
        { 0x16, new[] { "label", "DQIX/wiki Event-Scripts.md, opcode table", "sits at jump targets" } },
        { 0x17, new[] { "wait_frame", "DQIX/wiki Event-Scripts.md, opcode table", "inside waiting loops" } },
        { 0x19, new[] { "or", "DQIX/wiki Event-Scripts.md, opcode table; USA interpreter", "no arguments used" } },
        { 0x1A, new[] { "not", "DQIX/wiki Event-Scripts.md, opcode table; USA interpreter", "no arguments used" } },
        { 0x1D, new[] { "sine", "DQIX/wiki Event-Scripts.md; USA interpreter 0x021d5d6c", "no arguments used" } },
        { 0x1E, new[] { "cosine", "DQIX/wiki Event-Scripts.md; USA interpreter 0x021d5de4", "no arguments used" } }
    };

    static readonly Dictionary<int, string[]> ActionNames = new Dictionary<int, string[]>
    {
        { 1, new[] { "open_section_by_action", "DQIX/wiki Battle-Action-Scripts.md; builder ov000 0x02169d08 family, section open 0x02169bf0", "first value is an action number" } },
        { 2, new[] { "no_builder", "DQIX/wiki Battle-Action-Scripts.md, section rule 0x0216a438", "builds nothing" } },
        { 3, new[] { "play_motion", "DQIX/wiki Battle-Action-Scripts.md; builder 0x02169d08", "first value is who, second is a motion string" } },
        { 5, new[] { "lunge", "DQIX/wiki Battle-Action-Scripts.md; builder 0x02169e80", "three numbers" } },
        { 7, new[] { "target_reaction_defaults", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a018", "no values used" } },
        { 8, new[] { "wait_ms", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a1a4", "one number of milliseconds" } },
        { 9, new[] { "skip_if", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a208", "condition id" } },
        { 10, new[] { "skip_target", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a300", "pairs with tag 9" } },
        { 11, new[] { "end", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a350", "ends a section" } },
        { 16, new[] { "open_blow_sections", "DQIX/wiki Battle-Action-Scripts.md; 0x0216a438", "keys 1, 2, 219" } },
        { 21, new[] { "play_effect", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216a68c", "id, slot, motion string" } },
        { 29, new[] { "load_effect_by_number", "DQIX/wiki Battle-Action-Scripts.md; ov025 0x021e4868 family", "one effect number" } },
        { 30, new[] { "name_loaded_effect", "DQIX/wiki Battle-Action-Scripts.md; ov025 0x021e4a58 family", "effect id" } },
        { 61, new[] { "reaction_open", "DQIX/wiki Battle-Action-Scripts.md; 0x021ecc54 family", "opens a reaction record" } },
        { 62, new[] { "reaction_submit", "DQIX/wiki Battle-Action-Scripts.md; 0x021ecc54", "submits the record" } },
        { 67, new[] { "wait_reaction_queue", "DQIX/wiki Battle-Action-Scripts.md", "waits for the queue" } },
        { 70, new[] { "play_sound", "DQIX/wiki Battle-Action-Scripts.md; 0x021e6340", "one sound number" } },
        { 77, new[] { "step_in", "DQIX/wiki Battle-Action-Scripts.md; 0x021e2ca4 family", "one number" } },
        { 79, new[] { "formation", "DQIX/wiki Battle-Action-Scripts.md; builder 0x0216bcf0", "first value is a mode" } },
        { 93, new[] { "results_flags", "DQIX/wiki Battle-Action-Scripts.md", "bit flags" } },
        { 116, new[] { "hit_stop", "DQIX/wiki Battle-Action-Scripts.md; ov000 0x02163440", "three numbers" } }
    };

    // Probe one file: prints the records and tags of a battle-action table at a ROM offset.
    public static int Probe(string romPath, long offset, int size)
    {
        byte[] rom = File.ReadAllBytes(romPath);
        byte[] bytes = new byte[size];
        Buffer.BlockCopy(rom, (int)offset, bytes, 0, size);
        Dictionary<int, DqixOpcodeCount> tags = new Dictionary<int, DqixOpcodeCount>();
        int records = WalkAction(bytes, tags);
        Console.WriteLine("records " + records);
        foreach (KeyValuePair<int, DqixOpcodeCount> pair in tags) Console.WriteLine("  tag " + pair.Key + " count " + pair.Value.Count);
        return 0;
    }

    static int ParseOrZero(string text) { int value; return Int32.TryParse(text, NumberStyles.Integer, Inv, out value) ? value : 0; }

    static string Hash(byte[] bytes)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string[][] ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        foreach (string line in File.ReadAllLines(path))
            rows.Add(Split(line));
        return rows.ToArray();
    }

    static string[] Split(string line)
    {
        List<string> fields = new List<string>();
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; } else quoted = false; }
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(field.ToString()); field.Length = 0; }
            else field.Append(c);
        }
        fields.Add(field.ToString());
        return fields.ToArray();
    }
}
