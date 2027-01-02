using System;
using System.IO;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>Produces the verified semantic catalog as a normal receipt-backed preparation stage.</summary>
    public static class SemanticIndexStage
    {
        public const string Name = "semantic-index";
        public const string DirectoryName = "SEMANTIC_INDEX";

        public sealed class Summary
        {
            public int EntityCount;
            public string GeneratorSummary;
        }

        public static Summary Run(string buildDirectory, string stagingDirectory, string romSha256, Action<string> log, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(buildDirectory)) throw new InvalidDataException("The semantic-index stage needs the prepared build directory.");
            if (String.IsNullOrWhiteSpace(stagingDirectory)) throw new InvalidDataException("The semantic-index stage needs a staging directory.");
            string inventoryPath = Path.Combine(buildDirectory, "UNIVERSAL_INVENTORY", "universal-inventory.json");
            string checkpointPath = Path.Combine(buildDirectory, "checkpoint", "viewer-checkpoint.json");
            if (!File.Exists(inventoryPath)) throw new FileNotFoundException("The semantic-index stage needs the ROM-built universal inventory.", inventoryPath);
            if (!File.Exists(checkpointPath)) throw new FileNotFoundException("The semantic-index stage needs the prepared checkpoint.", checkpointPath);
            token.ThrowIfCancellationRequested();
            if (log != null) log("Building semantic index from verified prepared ROM tables and inventory");

            string summary = DqixSemanticIndexGenerator.Run(buildDirectory, stagingDirectory, inventoryPath, true);
            token.ThrowIfCancellationRequested();
            Dqix.Working.DqixSemanticIndex index = Dqix.Working.DqixSemanticIndex.LoadFromDirectory(stagingDirectory, romSha256);
            if (!index.IsLoaded || index.EntityCount <= 0)
                throw new InvalidDataException("The semantic-index generator did not produce a verified index: " + index.Status + "; " + index.StatusMessage);

            var result = new Summary { EntityCount = index.EntityCount, GeneratorSummary = summary };
            if (log != null) log("Semantic index: " + index.EntityCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " verified entities; manifest and evidence are complete.");
            return result;
        }
    }
}
