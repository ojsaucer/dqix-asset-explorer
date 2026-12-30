// Item price reader. It joins the item-name table (itemname_en) to the nine per-category item data
// tables and decodes the two price words at record +0x06 and +0x08. The container reader is the
// items table's (DqixItemsTable.DecodedMember), so this file adds no second GPC reader.
//
// Verified rule: +0x06 is the price a shop gives (the sell price word); +0x08 is the buy price
// itself or a code scaled on +0x06. See docs/specs/item-prices.md. It writes only to the output
// folder it is given.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixItemPriceRow
{
    public int ItemId, RecordIndex, RecordOffset;
    public string Name = "", Category = "", Source = "";
    public int PriceWord, PriceCode;
    public int BuyPrice = -1, SellPrice = -1;
    public string State = "";
}

public sealed class DqixItemPriceProof
{
    public int ItemId, ExpectedBuy, ExpectedSell, ActualBuy, ActualSell;
    public string Name = "", Source = "";
    public bool Passed;
}

public static class DqixItemPrices
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly string[] Categories = new string[] { "w", "s", "b", "u", "h", "a", "l", "d", "t" };

    public static string Run(string prmDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        List<DqixItemPriceRow> rows = new List<DqixItemPriceRow>();
        Dictionary<int, string> names = Names(Path.Combine(prmDir, "itemname.gp2"));
        Dictionary<string, int> codes = new Dictionary<string, int>(StringComparer.Ordinal);
        int unpriced = 0, literal = 0, unknownCode = 0, skippedSlots = 0;
        List<string> categoryCounts = new List<string>();

        foreach (string c in Categories)
        {
            string path = Path.Combine(prmDir, "itemdt_" + c + ".gp2");
            if (!File.Exists(path)) { categoryCounts.Add(c + ": missing"); continue; }
            byte[] data = DqixItemsTable.DecodedMember(path, "itemdt_" + c + "_en");
            // The head's u16 at +0x00 holds the record count in its low 12 bits; the equipment
            // stats section follows the records, so reading to the end of the member would read it.
            int declared = N16(data, 0) & 0xFFF;
            if (32 + declared * 32 > data.Length) throw new InvalidDataException("itemdt_" + c + " declares more records than the member holds.");
            int count = 0;
            for (int i = 0; i < declared; i++)
            {
                int r = 32 + i * 32;
                DqixItemPriceRow row = new DqixItemPriceRow();
                row.Category = c;
                row.RecordOffset = r;
                row.RecordIndex = count;
                row.ItemId = N16(data, r + 4);
                row.PriceWord = N16(data, r + 6);
                row.PriceCode = N16(data, r + 8);
                row.Source = "data/data/prm/itemdt_" + c + ".gp2!itemdt_" + c + "_en.nat";
                string name;
                if (!names.TryGetValue(row.ItemId, out name)) { skippedSlots++; continue; }
                row.Name = name;

                int buy = -1;
                string state;
                switch (row.PriceCode)
                {
                    case 0xFFFF: buy = row.PriceWord * 2; state = "code 0xFFFF: buy = 2 x +0x06"; break;
                    case 0xFFFE: buy = row.PriceWord * 2 + 1; state = "code 0xFFFE: buy = 2 x +0x06 + 1"; break;
                    case 0xFFFD: buy = row.PriceWord * 2 - 1; state = "code 0xFFFD: buy = 2 x +0x06 - 1"; break;
                    case 0xFFFC: buy = row.PriceWord * 10; state = "code 0xFFFC: buy = 10 x +0x06"; break;
                    case 0: buy = 0; state = "no shop buy price (code 0); sell = +0x06 word"; unpriced++; break;
                    default:
                        buy = row.PriceCode; state = "literal buy price at +0x08; sell = +0x06 word"; literal++;
                        break;
                }
                row.BuyPrice = buy;
                row.SellPrice = row.PriceWord;
                row.State = state;
                string key = "0x" + row.PriceCode.ToString("X4", Inv);
                int seen;
                codes.TryGetValue(key, out seen);
                codes[key] = seen + 1;
                rows.Add(row);
                count++;
            }
            categoryCounts.Add(c + ": " + count + " records");
        }

        // The proofs: buy and sell prices from the USA bytes and the public checks named in the doc.
        object[] expected = new object[]
        {
            new object[] { 20004, "copper sword", 150, 15, "companion copper sword and DQIX wiki Signature Series guide (buy 150; sell 15)" },
            new object[] { 20500, "bamboo lance", 85, 8, "DQIX wiki Items (Signature Series guide) and companion bamboo lance (buy 85; sell 8)" },
            new object[] { 20403, "oak staff", 120, 12, "public shop buy 120; USA +0x06 word 12, code 0xFFFC" },
            new object[] { 20300, "leather whip", 95, 48, "public shop buy 95; USA +0x06 word 48, code 0xFFFD" },
            new object[] { 20516, "hero spear", 39000, 18000, "USA literal +0x08 39,000; +0x06 word 18,000" },
            new object[] { 20407, "lightning conductor", 15800, 7800, "USA literal +0x08 15,800; +0x06 word 7,800" },
            new object[] { 20512, "halberd", 11200, 6600, "dqnine.wikidot.com halberd and DQIX wiki Signature Series guide (buy 11,200; sell 6,600)" },
            new object[] { 22071, "iron ore", 0, 120, "USA code 0 (no shop buy price); +0x06 sell word 120 (companion Sell 120)" },
            new object[] { 22000, "medicinal herb", 8, 4, "guíasnintendo, Pedrania item shop; thonky list of shops" },
            new object[] { 22004, "antidotal herb", 10, 5, "guíasnintendo, Pedrania item shop" },
            new object[] { 20005, "soldier's sword", 240, 120, "guíasnintendo, Pedrania weapon shop" },
            new object[] { 20003, "rapier", 480, 240, "guíasnintendo, Pedrania weapon shop; ludo.guide Coffinwell" },
            new object[] { 13101, "leather armour", 180, 90, "guíasnintendo, Stornway armour shop" },
            new object[] { 13005, "plain clothes", 30, 3, "dragonquest-wiki plain clothes; dragonquest.fandom.com; Angel Falls item shop (buy 30; sell 3)" },
            new object[] { 12410, "bandana", 45, 22, "guíasnintendo, Stornway armour shop" },
            new object[] { 12191, "iron helmet", 1100, 550, "ludo.guide Dourbridge; ludo.guide Alltrades Abbey" },
            new object[] { 21291, "leather shield", 90, 45, "icksmehl shop inventory; FC2 shop summary" },
            new object[] { 18007, "gold ring", 220, 110, "guíasnintendo, Stornway item shop" }
        };
        List<DqixItemPriceProof> proofs = new List<DqixItemPriceProof>();
        int failed = 0;
        foreach (object[] e in expected)
        {
            int id = (int)e[0];
            DqixItemPriceProof proof = new DqixItemPriceProof();
            proof.ItemId = id; proof.Name = (string)e[1];
            proof.ExpectedBuy = (int)e[2]; proof.ExpectedSell = (int)e[3];
            proof.Source = (string)e[4];
            DqixItemPriceRow hit = null;
            foreach (DqixItemPriceRow row in rows) if (row.ItemId == id) { hit = row; break; }
            proof.ActualBuy = hit == null ? -1 : hit.BuyPrice;
            proof.ActualSell = hit == null ? -2 : hit.SellPrice;
            proof.Passed = hit != null && proof.ActualBuy == proof.ExpectedBuy
                && proof.ActualSell == proof.ExpectedSell;
            if (!proof.Passed) failed++;
            proofs.Add(proof);
        }

        StringBuilder csv = new StringBuilder();
        csv.AppendLine("item_id,name,category,buy_price,sell_price,record_index,source_path");
        foreach (DqixItemPriceRow row in rows)
            csv.Append(row.ItemId.ToString(Inv)).Append(',')
               .Append(Escape(row.Name)).Append(',')
               .Append(row.Category).Append(',')
               .Append(row.BuyPrice.ToString(Inv)).Append(',')
               .Append(row.SellPrice.ToString(Inv)).Append(',')
               .Append(row.RecordIndex.ToString(Inv)).Append(',')
               .Append(row.Source).AppendLine();
        string csvPath = Path.Combine(outDir, "item-prices.csv");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "itemname_en joined to the nine itemdt_<c>_en tables; sell = +0x06 price word; buy = +0x08 literal or code on +0x06 (0 = no shop buy price).";
        summary["Rows"] = rows.Count;
        summary["Priced"] = rows.Count - unpriced;
        summary["NoShopPrice"] = unpriced;
        summary["LiteralPrices"] = literal;
        summary["SmallLiteralPrices"] = unknownCode;
        summary["SkippedSlots"] = skippedSlots;
        summary["PriceCodes"] = codes;
        summary["Categories"] = categoryCounts;
        summary["ProofsPassed"] = proofs.Count - failed;
        summary["ProofsFailed"] = failed;
        summary["Proofs"] = proofs;
        File.WriteAllText(Path.Combine(outDir, "item-prices.json"), Json.Serialize(summary), new UTF8Encoding(false));

        Console.WriteLine("item prices: " + rows.Count + " records, " + (rows.Count - unpriced) + " priced, " + unpriced + " with no shop price");
        Console.WriteLine("proofs: " + (proofs.Count - failed) + " passed, " + failed + " failed");
        foreach (DqixItemPriceProof proof in proofs)
            Console.WriteLine("  " + (proof.Passed ? "PASS" : "FAIL") + " " + proof.Name + " buy " + proof.ActualBuy + " (want " + proof.ExpectedBuy + ") sell " + proof.ActualSell + " (want " + proof.ExpectedSell + ")");
        Console.WriteLine("csv: " + csvPath);
        if (failed > 0) throw new InvalidDataException(failed + " price proofs failed; see item-prices.json.");
        return Path.Combine(outDir, "item-prices.json");
    }

    // The name table's layout is proved in docs/specs/items-table.md: u16 count at +0, 16-byte
    // records at +4, id u16 at record +0x0C, strings from 4 + 16 x count.
    static Dictionary<int, string> Names(string gp2Path)
    {
        Dictionary<int, string> map = new Dictionary<int, string>();
        byte[] data = DqixItemsTable.DecodedMember(gp2Path, "itemname_en");
        int count = N16(data, 0);
        int baseOffset = 4 + count * 16;
        for (int i = 0; i < count; i++)
        {
            int rec = 4 + i * 16;
            int id = N16(data, rec + 12);
            int at = baseOffset + (int)N32(data, rec);
            if (!map.ContainsKey(id)) map[id] = Text(data, at);
        }
        return map;
    }

    static int N16(byte[] d, int at) { return d[at] | (d[at + 1] << 8); }
    static long N32(byte[] d, int at) { return (long)d[at] | ((long)d[at + 1] << 8) | ((long)d[at + 2] << 16) | ((long)d[at + 3] << 24); }
    static string Text(byte[] d, int at)
    {
        if (at < 0 || at >= d.Length) return "";
        int end = at;
        while (end < d.Length && d[end] != 0) end++;
        return Encoding.UTF8.GetString(d, at, end - at);
    }
    static string Escape(string text)
    {
        if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
