using System;
using System.IO;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>Writes the player-preview inventory from the verified semantic data produced from this ROM.</summary>
    public static class PlayerPreviewInventoryIndexStage
    {
        public const string Name = "equipment-index";
        public const string DirectoryName = "evidence/index";
        public const string FileName = "equipment-inventory-index.json";

        public sealed class Summary
        {
            public int Rows;
            public string IndexSHA256;
            public double GenerationMilliseconds;
        }

        public static Summary Run(string buildDirectory, string stagingDirectory, Action<string> log, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(buildDirectory)) throw new InvalidDataException("The equipment index stage needs the prepared build directory.");
            if (String.IsNullOrWhiteSpace(stagingDirectory)) throw new InvalidDataException("The equipment index stage needs a staging directory.");
            token.ThrowIfCancellationRequested();
            string inventoryPath = Path.Combine(buildDirectory, "UNIVERSAL_INVENTORY", "universal-inventory.json");
            string checkpointPath = Path.Combine(buildDirectory, "checkpoint", "viewer-checkpoint.json");
            if (!File.Exists(inventoryPath)) throw new FileNotFoundException("The equipment index stage needs the ROM-built universal inventory.", inventoryPath);
            if (!File.Exists(checkpointPath)) throw new FileNotFoundException("The equipment index stage needs the prepared checkpoint.", checkpointPath);

            string semanticDirectory = Path.Combine(stagingDirectory, ".semantic-index");
            string semanticPath = Path.Combine(semanticDirectory, "semantic-index.json");
            string outputPath = Path.Combine(stagingDirectory, FileName);
            DateTime start = DateTime.UtcNow;
            try
            {
                if (log != null) log("Building equipment inventory from verified ROM semantic records");
                DqixSemanticIndexGenerator.Run(buildDirectory, semanticDirectory, inventoryPath, true);
                token.ThrowIfCancellationRequested();
                int count = DqixEquipmentInventoryIndexBuilder.Write(semanticPath, outputPath);
                token.ThrowIfCancellationRequested();
                if (!File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
                    throw new InvalidDataException("The equipment index stage wrote no equipment-inventory-index.json.");
                Summary summary = new Summary { Rows = count, IndexSHA256 = HashFile(outputPath), GenerationMilliseconds = (DateTime.UtcNow - start).TotalMilliseconds };
                if (log != null) log("Equipment inventory: " + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " rows, sha256 " + summary.IndexSHA256);
                return summary;
            }
            finally
            {
                if (Directory.Exists(semanticDirectory)) Directory.Delete(semanticDirectory, true);
            }
        }

        private static string HashFile(string path)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                System.Text.StringBuilder value = new System.Text.StringBuilder(hash.Length * 2);
                foreach (byte item in hash) value.Append(item.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return value.ToString();
            }
        }
    }
}
