// Read-only proof of the GPC2 compression method that `itm_mob_en.nat` uses. The product reader
// (DqixGpcVerifier) already decodes methods 0-4, so this tool calls that reader instead of carrying a
// second decoder. For each member it prints the prefix word (method in the low 3 bits, decoded size
// above it), how many bytes the Huffman walk consumed, and how many bytes are left over; then it
// compares the decoded English item members with the German ones the census shows as identical.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public static class DqixGpcMethod3
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }

    static string Sha(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            StringBuilder sb = new StringBuilder();
            foreach (byte b in hash) sb.Append(b.ToString("x2", Inv));
            return sb.ToString();
        }
    }

    public static int Main(string[] args)
    {
        if (args == null || args.Length < 3)
        {
            Console.Error.WriteLine("usage: DqixGpcMethod3 <rom> <census.csv> <outDir>");
            return 2;
        }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        if (!File.Exists(romPath)) { Console.Error.WriteLine("ROM not found: " + romPath); return 2; }
        if (!File.Exists(censusPath)) { Console.Error.WriteLine("census not found: " + censusPath); return 2; }
        Directory.CreateDirectory(outDir);

        byte[] rom = File.ReadAllBytes(romPath);
        string[][] rows = ReadCsv(censusPath);
        if (rows.Length == 0) { Console.Error.WriteLine("census holds no rows"); return 2; }
        Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int c = 0; c < rows[0].Length; c++) col[rows[0][c]] = c;
        Dictionary<string, int[]> spans = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (string[] f in rows)
        {
            if (f.Length < rows[0].Length) continue;
            if (f[col["layer"]] != "rom") continue;
            spans[f[col["path"]]] = new int[] { Int32.Parse(f[col["offset"]], Inv), Int32.Parse(f[col["size"]], Inv) };
        }

        List<string> failures = new List<string>();
        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        string enPath = "data/data/prm/iteminfo_en.gp2", dePath = "data/data/prm/iteminfo_de.gp2";
        byte[] en = Slice(rom, spans, enPath), de = Slice(rom, spans, dePath);
        if (en == null || de == null) { Console.Error.WriteLine("container span missing from the census"); return 2; }

        int tableAt = U16(en, 6) * 4, namesAt = U16(en, 8) * 4, dataAt = U16(en, 10) * 4;
        Dictionary<string, object> head = new Dictionary<string, object>();
        head["Signature"] = Encoding.ASCII.GetString(en, 0, 4);
        head["HeaderHex"] = Hex(en, 0, 20);
        head["GermanHeaderHex"] = Hex(de, 0, 20);
        head["Count"] = U16(en, 4) & 4095;
        head["TableOffset"] = tableAt; head["NamesOffset"] = namesAt; head["DataOffset"] = dataAt;
        head["TableBytesDeclared"] = U16(en, 12) * 4;
        head["NamesBytesDeclared"] = U16(en, 14) * 4;
        head["Flags"] = "0x" + U32(en, 16).ToString("X8", Inv);
        head["PayloadBytes"] = (long)(U32(en, 16) & 0x0FFFFFFF) * 4;
        head["FileBytes"] = en.Length;
        uint tablePrefix = U32(en, tableAt), namesPrefix = U32(en, namesAt);
        head["TablePrefix"] = "0x" + tablePrefix.ToString("X8", Inv);
        head["TablePrefixMethod"] = (int)(tablePrefix & 7);
        head["TablePrefixDecoded"] = (int)(tablePrefix >> 3);
        head["NamesPrefix"] = "0x" + namesPrefix.ToString("X8", Inv);
        head["NamesPrefixMethod"] = (int)(namesPrefix & 7);
        head["NamesPrefixDecoded"] = (int)(namesPrefix >> 3);
        Console.WriteLine("en header  " + head["HeaderHex"]);
        Console.WriteLine("de header  " + head["GermanHeaderHex"]);
        Console.WriteLine("table prefix 0x" + tablePrefix.ToString("X8", Inv) + " method " + (int)(tablePrefix & 7)
            + " decoded " + (int)(tablePrefix >> 3) + " declared " + U16(en, 12) * 4);
        Console.WriteLine("names prefix 0x" + namesPrefix.ToString("X8", Inv) + " method " + (int)(namesPrefix & 7)
            + " decoded " + (int)(namesPrefix >> 3) + " declared " + U16(en, 14) * 4);

        Check(failures, checks, "member count is 5", (U16(en, 4) & 4095) == 5, (U16(en, 4) & 4095).ToString(Inv));
        Check(failures, checks, "table block starts at 20", tableAt == 20, tableAt.ToString(Inv));
        Check(failures, checks, "metadata offsets are ordered", tableAt <= namesAt && namesAt <= dataAt && dataAt <= en.Length,
            tableAt + "/" + namesAt + "/" + dataAt);
        Check(failures, checks, "payload size closes on the file length",
            (long)(U32(en, 16) & 0x0FFFFFFF) * 4 == en.Length - dataAt,
            ((long)(U32(en, 16) & 0x0FFFFFFF) * 4) + " vs " + (en.Length - dataAt));
        Check(failures, checks, "table block is method 0 and matches its declared size",
            (int)(tablePrefix & 7) == 0 && (int)(tablePrefix >> 3) == U16(en, 12) * 4, (int)(tablePrefix & 7) + "/" + (int)(tablePrefix >> 3));
        Check(failures, checks, "name block is method 1 and matches its declared size",
            (int)(namesPrefix & 7) == 1 && (int)(namesPrefix >> 3) == U16(en, 14) * 4, (int)(namesPrefix & 7) + "/" + (int)(namesPrefix >> 3));

        // One product path: DqixGpcVerifier.Read decodes the metadata and every member.
        DqixGpcVerifier.Archive enArchive = null, deArchive = null;
        try { enArchive = DqixGpcVerifier.Read(en); }
        catch (Exception error) { failures.Add("product reader refused the en container: " + error.Message); }
        try { deArchive = DqixGpcVerifier.Read(de); }
        catch (Exception error) { failures.Add("product reader refused the de container: " + error.Message); }
        if (enArchive == null || deArchive == null)
        {
            Console.WriteLine("read failed");
            Write(outDir, head, checks, failures, null);
            return 1;
        }

        List<Dictionary<string, object>> members = new List<Dictionary<string, object>>();
        Dictionary<string, byte[]> enByName = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int method3 = 0;
        int checkedMembers = 0, closedMembers = 0;
        foreach (DqixGpcVerifier.Member m in enArchive.Members)
        {
            byte[] stored = new byte[m.StoredLength];
            Array.Copy(en, m.Offset, stored, 0, stored.Length);
            uint prefix = U32(stored, 0);
            int method = (int)(prefix & 7), declared = (int)(prefix >> 3);
            DqixGpcVerifier.Decoded walk = null;
            string cause = "";
            try { walk = DqixGpcVerifier.Decode(stored); }
            catch (Exception error) { cause = error.Message; }
            int consumed = walk == null ? 0 : walk.ConsumedBytes;
            int leftover = m.StoredLength - consumed;
            bool closed = walk != null && walk.Data.Length == declared && consumed <= m.StoredLength;
            checkedMembers++;
            if (closed) closedMembers++;
            if (method == 3) method3++;
            enByName[m.Name] = m.Data;
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Name"] = m.Name; row["StoredBytes"] = m.StoredLength; row["DecodedBytes"] = m.Data.Length;
            row["CompressionType"] = method; row["Prefix"] = "0x" + prefix.ToString("X8", Inv);
            row["DeclaredDecoded"] = declared; row["ConsumedBytes"] = consumed; row["LeftoverBytes"] = leftover;
            row["WalkClosed"] = closed; row["Cause"] = cause; row["Sha256"] = Sha(m.Data);
            members.Add(row);
            Console.WriteLine("  " + m.Name + " stored " + m.StoredLength + " method " + method + " declared " + declared
                + " decoded " + m.Data.Length + " consumed " + consumed + " leftover " + leftover + " closed " + closed);
        }
        Check(failures, checks, "every member decodes and closes on its declared size",
            closedMembers == checkedMembers && checkedMembers == 5, closedMembers + "/" + checkedMembers);
        Check(failures, checks, "exactly one member uses method 3", method3 == 1, method3.ToString(Inv));

        Dictionary<string, object> method3Row = null;
        foreach (Dictionary<string, object> row in members) if ((int)row["CompressionType"] == 3) method3Row = row;
        if (method3Row != null)
        {
            Console.WriteLine("method 3 member " + method3Row["Name"] + ": prefix " + method3Row["Prefix"]
                + ", tree bytes " + ((1 + 1) * 2) + " family, decoded " + method3Row["DeclaredDecoded"]
                + ", consumed " + method3Row["ConsumedBytes"] + " of " + method3Row["StoredBytes"]
                + ", leftover " + method3Row["LeftoverBytes"]);
            Check(failures, checks, "method 3 member walks its body to the declared length",
                (bool)method3Row["WalkClosed"], method3Row["Name"] + " leftover " + method3Row["LeftoverBytes"]);
            Check(failures, checks, "method 3 member leaves at most three bytes",
                (int)method3Row["LeftoverBytes"] >= 0 && (int)method3Row["LeftoverBytes"] <= 3, method3Row["LeftoverBytes"].ToString());
        }
        else failures.Add("no method 3 member found");

        // The two item members against the German copy: same name, same length, same bytes.
        List<Dictionary<string, object>> compared = new List<Dictionary<string, object>>();
        Dictionary<string, byte[]> deByName = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (DqixGpcVerifier.Member m in deArchive.Members) deByName[m.Name] = m.Data;
        foreach (string name in new string[] { "itemplace2.nat", "itemdrop2.nat" })
        {
            byte[] a, b;
            Dictionary<string, object> pair = new Dictionary<string, object>();
            pair["Name"] = name;
            bool haveEn = enByName.TryGetValue(name, out a), haveDe = deByName.TryGetValue(name, out b);
            pair["InEnglish"] = haveEn; pair["InGerman"] = haveDe;
            if (!haveEn || !haveDe) { failures.Add(name + " missing on one side"); compared.Add(pair); continue; }
            bool equal = a.Length == b.Length;
            if (equal) for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) { equal = false; break; }
            pair["EnglishBytes"] = a.Length; pair["GermanBytes"] = b.Length;
            pair["ShaEqual"] = Sha(a) == Sha(b); pair["BytesEqual"] = equal; pair["Sha256"] = Sha(a);
            compared.Add(pair);
            Console.WriteLine("  " + name + ": en " + a.Length + " B, de " + b.Length + " B, sha equal " + (Sha(a) == Sha(b)) + ", bytes equal " + equal);
            Check(failures, checks, name + " decodes to the German bytes", equal && Sha(a) == Sha(b), "en " + a.Length + " vs de " + b.Length);
        }

        Write(outDir, head, checks, failures, new object[] { members, compared });
        Console.WriteLine("checks " + (checks.Count - failures.Count) + "/" + checks.Count + " failures " + failures.Count);
        return failures.Count == 0 ? 0 : 1;
    }

    static void Check(List<string> failures, List<Dictionary<string, object>> checks, string name, bool ok, string detail)
    {
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["Check"] = name; row["Ok"] = ok; row["Detail"] = detail;
        checks.Add(row);
        if (!ok) failures.Add(name + " (" + detail + ")");
    }

    static byte[] Slice(byte[] rom, Dictionary<string, int[]> spans, string path)
    {
        int[] span;
        if (!spans.TryGetValue(path, out span)) return null;
        byte[] data = new byte[span[1]];
        Array.Copy(rom, span[0], data, 0, span[1]);
        return data;
    }

    static void Write(string outDir, Dictionary<string, object> head, List<Dictionary<string, object>> checks, List<string> failures, object[] extra)
    {
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "GPC2 header and the two metadata prefixes printed from the ROM; every member decoded with the product reader DqixGpcVerifier; the method-3 member's walk measured (declared size, consumed bytes, leftover); decoded English item members compared byte for byte with the German ones.";
        summary["Header"] = head;
        summary["Checks"] = checks;
        summary["FailureCount"] = failures.Count;
        summary["Failures"] = failures;
        if (extra != null) { summary["Members"] = extra[0]; summary["Compared"] = extra[1]; }
        File.WriteAllText(Path.Combine(outDir, "gpc-method3-summary.json"), Json.Serialize(summary), new UTF8Encoding(false));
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
