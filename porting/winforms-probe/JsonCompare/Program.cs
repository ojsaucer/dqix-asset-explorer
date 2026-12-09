using System;
using System.Globalization;
using System.IO;
using Dqix.Data;

// Compares the ported DqixJsonSerializer with System.Web.Script.Serialization.JavaScriptSerializer.
// The old side is produced by compare-json.ps1 (Windows PowerShell 5.1); this side prints its own
// round-trip so the two texts can be compared.
//   JsonCompare roundtrip <input.json> <output.json>
//   JsonCompare depth <RecursionLimit>
static class JsonCompareProgram
{
    static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("usage: JsonCompare roundtrip <in> <out> | depth <limit>"); return 2; }
        if (args[0] == "roundtrip")
        {
            DqixJsonSerializer json = new DqixJsonSerializer();
            json.MaxJsonLength = Int32.MaxValue;
            string text = File.ReadAllText(args[1]);
            object value = json.DeserializeObject(text);
            string again = json.Serialize(value);
            File.WriteAllText(args[2], again);
            Console.WriteLine("roundtrip ok bytes=" + text.Length.ToString(CultureInfo.InvariantCulture) + " out=" + again.Length.ToString(CultureInfo.InvariantCulture));
            return 0;
        }
        if (args[0] == "depth")
        {
            int limit = Int32.Parse(args[1], CultureInfo.InvariantCulture);
            string nested = "";
            for (int i = 0; i < limit + 2; i++) nested += "{\"a\":";
            nested += "1";
            for (int i = 0; i < limit + 2; i++) nested += "}";
            DqixJsonSerializer json = new DqixJsonSerializer();
            json.MaxJsonLength = Int32.MaxValue;
            json.RecursionLimit = limit;
            try
            {
                json.DeserializeObject(nested);
                Console.WriteLine("depth " + limit.ToString(CultureInfo.InvariantCulture) + ": ACCEPTED (limit not enforced)");
                return 0;
            }
            catch (Exception failure)
            {
                Console.WriteLine("depth " + limit.ToString(CultureInfo.InvariantCulture) + ": REFUSED " + failure.GetType().Name);
                return 0;
            }
        }
        Console.Error.WriteLine("unknown mode");
        return 2;
    }
}
