using System;
using System.IO;
using Dqix.Preparation;

internal static class Program
{
    private static int Main()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "stage-parent-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string staging = Path.Combine(root, ".equipment-index.staging-test");
            string target = Path.Combine(root, "evidence", "index");
            Directory.CreateDirectory(staging);
            File.WriteAllText(Path.Combine(staging, "equipment-inventory-index.json"), "fixture-bytes");

            if (Directory.Exists(Path.GetDirectoryName(target)))
                throw new InvalidOperationException("The test did not start with a missing nested target parent.");
            PreparationTransaction.PromoteStagedDirectory(staging, target);
            if (!File.Exists(Path.Combine(target, "equipment-inventory-index.json")))
                throw new InvalidOperationException("The staged file was not promoted to the nested target.");
            if (File.ReadAllText(Path.Combine(target, "equipment-inventory-index.json")) != "fixture-bytes")
                throw new InvalidOperationException("The promoted output bytes changed.");
            if (Directory.Exists(staging))
                throw new InvalidOperationException("The staging directory remained after promotion.");

            string blockedRoot = Path.Combine(root, "blocked");
            Directory.CreateDirectory(blockedRoot);
            File.WriteAllText(Path.Combine(blockedRoot, "evidence"), "not-a-directory");
            string blockedStaging = Path.Combine(blockedRoot, ".equipment-index.staging-test");
            string blockedTarget = Path.Combine(blockedRoot, "evidence", "index");
            Directory.CreateDirectory(blockedStaging);
            File.WriteAllText(Path.Combine(blockedStaging, "output.json"), "must-remain-staged");
            bool surfaced = false;
            try { PreparationTransaction.PromoteStagedDirectory(blockedStaging, blockedTarget); }
            catch (IOException) { surfaced = true; }
            if (!surfaced)
                throw new InvalidOperationException("A destination parent blocked by a file was silently accepted.");
            if (!File.Exists(Path.Combine(blockedStaging, "output.json")) || Directory.Exists(blockedTarget))
                throw new InvalidOperationException("A failed promotion lost or partially published staged output.");

            Console.WriteLine("PASS: 6 nested stage directory promotion checks");
            return 0;
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
