using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// The symbols stage body, ported from Export-DqixRomSymbols.ps1. Same inputs, same
    /// package layout, same verification; the package still says what it is: candidate
    /// palettes, not game colours.
    /// </summary>
    public static class SymbolsStage
    {
        // Numbers the script asserts before it accepts a symbol package.
        public const int SymbolEntryCount = 53;

        /// <summary>The symbols stage: SYMBOL_LIBRARY_ROM, candidate palettes only.</summary>
        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            token.ThrowIfCancellationRequested();
            string data = Path.GetFullPath(dataDirectory);
            string unpacked = Path.Combine(data, "UNPACKED");
            if (!Directory.Exists(unpacked)) throw new InvalidDataException("ROM root directory not found: " + unpacked);
            string output = Path.Combine(data, "SYMBOL_LIBRARY_ROM");
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Symbol output must be fresh.");

            log("Building candidate-only symbol package from the unpacked ROM");
            string pin = DqixRomSymbolExtractor.Build(data, "SYMBOL_LIBRARY_ROM");
            token.ThrowIfCancellationRequested();
            if (File.Exists(Path.Combine(output, "INCOMPLETE.txt"))) throw new InvalidDataException("Symbol package has not passed verification.");
            string verificationPath = Path.Combine(output, "verification.json");
            if (!File.Exists(verificationPath)) throw new InvalidDataException("Symbol package wrote no verification.json.");
            Dictionary<string, object> verification = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(verificationPath)) as Dictionary<string, object>;
            if (verification == null) throw new InvalidDataException("Symbol verification.json is not a JSON object.");
            int entries = (int)Number(verification, "Entries");
            int contexts = (int)Number(verification, "Contexts");
            if (entries != SymbolEntryCount || contexts != SymbolEntryCount)
                throw new InvalidDataException("Symbol package entry count mismatch: " + entries.ToString(CultureInfo.InvariantCulture) + "/" + contexts.ToString(CultureInfo.InvariantCulture));
            log("SYMBOL_LIBRARY_ROM: " + entries.ToString(CultureInfo.InvariantCulture) + " entries, " + contexts.ToString(CultureInfo.InvariantCulture) +
                " candidate contexts, manifest " + pin);
            return entries.ToString(CultureInfo.InvariantCulture) + " entries, " + contexts.ToString(CultureInfo.InvariantCulture) + " candidate contexts";
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static double Number(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null) return 0;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }
    }
}
