using System;
using System.IO;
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
        public sealed class Summary
        {
            public int Entries;
            public int Containers;
        }

        public static Summary Run(string buildDirectory, string stagingDirectory, string romPath, Action<string> log, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(romPath)) throw new InvalidDataException("The inventory stage needs the ROM path.");
            if (String.IsNullOrWhiteSpace(stagingDirectory)) throw new InvalidDataException("The inventory stage needs a staging directory.");
            token.ThrowIfCancellationRequested();
            if (log != null) log("Building universal inventory from the ROM");
            DqixUniversalInventoryResult result = DqixUniversalInventory.Build(romPath, buildDirectory);
            token.ThrowIfCancellationRequested();
            DqixUniversalInventory.Write(result, stagingDirectory);
            Summary summary = new Summary();
            summary.Entries = result.Entries.Count;
            foreach (DqixInventoryEntry entry in result.Entries)
                if (entry.ChildCount > 0 && String.Equals(entry.ParsingStatus, "parsed", StringComparison.OrdinalIgnoreCase)) summary.Containers++;
            if (log != null) log("Universal inventory: " + summary.Entries + " entries, " + summary.Containers + " parsed containers");
            return summary;
        }
    }
}
