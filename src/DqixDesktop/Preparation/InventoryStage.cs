using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// The inventory stage body: runs the universal inventory producer against the ROM and the
    /// build's UNPACKED folder, and writes universal-inventory.json and its summary into the
    /// stage's staged output folder. The stage is transactional like every other preparation stage.
    /// </summary>
    public static class InventoryStage
    {
        public const string DirectoryName = "UNIVERSAL_INVENTORY";

        public sealed class Summary
        {
            public int Entries;
            public int Containers;
            public int SchemaVersion;
            public string InventorySHA256;
            public string SummarySHA256;
            public string SummaryPath;
            public double GenerationMilliseconds;
        }

        public static Summary Run(string buildDirectory, string stagingDirectory, string romPath, Action<string> log, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(romPath)) throw new InvalidDataException("The inventory stage needs the ROM path.");
            if (String.IsNullOrWhiteSpace(stagingDirectory)) throw new InvalidDataException("The inventory stage needs a staging directory.");
            token.ThrowIfCancellationRequested();
            Stopwatch clock = Stopwatch.StartNew();
            if (log != null) log("Building universal inventory from the ROM");
            DqixUniversalInventoryResult result = DqixUniversalInventory.Build(romPath, buildDirectory);
            token.ThrowIfCancellationRequested();
            string inventoryPath = DqixUniversalInventory.Write(result, stagingDirectory);
            string summaryPath = Path.Combine(stagingDirectory, DqixUniversalInventory.SummaryFileName);
            if (!File.Exists(inventoryPath)) throw new InvalidDataException("The inventory stage wrote no universal-inventory.json.");
            if (!File.Exists(summaryPath)) throw new InvalidDataException("The inventory stage wrote no universal-inventory-summary.json.");
            Summary summary = new Summary();
            summary.Entries = result.Entries.Count;
            foreach (DqixInventoryEntry entry in result.Entries)
                if (entry.ChildCount > 0 && String.Equals(entry.ParsingStatus, "parsed", StringComparison.OrdinalIgnoreCase)) summary.Containers++;
            summary.SchemaVersion = DqixUniversalInventory.SchemaVersion;
            summary.InventorySHA256 = HashFile(inventoryPath);
            summary.SummarySHA256 = HashFile(summaryPath);
            summary.SummaryPath = DirectoryName + "/" + DqixUniversalInventory.SummaryFileName;
            summary.GenerationMilliseconds = clock.Elapsed.TotalMilliseconds;
            if (log != null) log("Universal inventory: " + summary.Entries + " entries, " + summary.Containers + " parsed containers, schema " +
                summary.SchemaVersion + ", sha256 " + summary.InventorySHA256);
            return summary;
        }

        static string HashFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                System.Text.StringBuilder builder = new System.Text.StringBuilder(hash.Length * 2);
                foreach (byte value in hash) builder.Append(value.ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
