using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// The recovery stage: read TEXTURE_EXPORT/files.csv and recover Nitro models, textures and
    /// palettes wrapped in NARC or LZ10 containers into TEXTURE_WRAPPED. This is the C# body of the
    /// inline PowerShell recovery; both use the same container readers and write the same manifests.
    /// </summary>
    public static class RecoveryStage
    {
        static readonly string[] ResourceColumns = new string[]
        {
            "Key", "Source", "Path", "Decoded", "Parent", "Status", "Canonical", "Context", "IsNitro",
            "WrapperChain", "RootOriginalId", "DecodedSHA256"
        };
        static readonly string[] ReviewColumns = new string[] { "Source", "SourcePath", "OriginalId", "Reason" };

        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            token.ThrowIfCancellationRequested();
            string data = Path.GetFullPath(dataDirectory);
            string input = Path.Combine(data, "TEXTURE_EXPORT", "files.csv");
            if (!File.Exists(input)) throw new InvalidDataException("Recovery needs the texture export manifest: " + input);
            string output = Path.Combine(data, "TEXTURE_WRAPPED");
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Recovery output must be fresh: " + output);
            Directory.CreateDirectory(Path.Combine(output, "decoded"));

            List<string[]> table = CandidateStage.ReadCsv(input);
            List<DqixRow> records = new List<DqixRow>();
            List<DqixRow> reviews = new List<DqixRow>();
            int recovered = 0, examined = 0;
            Dictionary<string, int> columns = Header(table);
            int pathColumn, statusColumn, idColumn, sourceColumn, parentColumn;
            if (!columns.TryGetValue("Path", out pathColumn) || !columns.TryGetValue("Status", out statusColumn) ||
                !columns.TryGetValue("Id", out idColumn) || !columns.TryGetValue("Source", out sourceColumn) || !columns.TryGetValue("Parent", out parentColumn))
                throw new InvalidDataException("Recovery input manifest is missing required columns.");

            Action<byte[], string, string, string, string, string, int> find = null;
            find = delegate(byte[] bytes, string rootPath, string rootId, string source, string chain, string context, int depth)
            {
                if (depth > 8) throw new InvalidDataException("Wrapper nesting exceeds the configured limit.");
                string magic = DqixAssetContainers.Signature(bytes);
                if (magic == "BMD0" || magic == "BTX0" || magic == "BTP0")
                {
                    recovered++;
                    string extension = magic == "BMD0" ? ".nsbmd" : magic == "BTX0" ? ".nsbtx" : ".nsbtp";
                    string relativeDecoded = Path.Combine("decoded", String.Format(CultureInfo.InvariantCulture, "r{0:D7}{1}", recovered, extension));
                    string absoluteDecoded = Path.Combine(output, relativeDecoded);
                    File.WriteAllBytes(absoluteDecoded, bytes);
                    DqixRow row = new DqixRow();
                    row.Add("Key", "WRAPPED:" + DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(source)));
                    row.Add("Source", source);
                    row.Add("Path", PreparationPaths.Relative(data, rootPath));
                    row.Add("Decoded", PreparationPaths.Relative(data, absoluteDecoded));
                    row.Add("Parent", context);
                    row.Add("Status", "recovered-nitro");
                    row.Add("Canonical", "");
                    row.Add("Context", context);
                    row.Add("IsNitro", "True");
                    row.Add("WrapperChain", chain);
                    row.Add("RootOriginalId", "TEXTURE_EXPORT:" + rootId);
                    row.Add("DecodedSHA256", DqixAssetContainers.Hash(bytes));
                    records.Add(row);
                }
                else if (magic == "NARC")
                {
                    string containerHash = DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(source));
                    foreach (DqixAssetContainers.Member member in DqixAssetContainers.ReadNarc(bytes))
                    {
                        string name = String.Format(CultureInfo.InvariantCulture, "member[{0:D4}]", member.Index);
                        string step = "{\"Type\":\"NARC\",\"Index\":" + member.Index.ToString(CultureInfo.InvariantCulture) +
                            ",\"Offset\":" + member.Offset.ToString(CultureInfo.InvariantCulture) +
                            ",\"Length\":" + member.Length.ToString(CultureInfo.InvariantCulture) + "}";
                        find(member.Data, rootPath, rootId, source + " > " + name, chain + "|" + step,
                            "WRAPPED:container:" + containerHash, depth + 1);
                    }
                }
                else if (bytes.Length >= 4 && bytes[0] == 16)
                {
                    byte[] decoded = DqixAssetContainers.DecodeLz10(bytes);
                    find(decoded, rootPath, rootId, source + " > LZ10", chain + "|{\"Type\":\"LZ10\"}", context, depth + 1);
                }
            };

            for (int i = 1; i < table.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                string[] row = table[i];
                if (Cell(row, statusColumn) != "unresolved") continue;
                string storedPath = Cell(row, pathColumn);
                string rowPath = PreparationPaths.Resolve(data, storedPath);
                byte[] bytes = File.ReadAllBytes(rowPath);
                bool validSprite = false;
                if (bytes.Length >= 4 && bytes[0] == 16 && bytes[1] == 0 && (bytes[2] == 3 || bytes[2] == 4) && bytes[3] == 0)
                {
                    try { DqixGraphics.ReadSprite(bytes); validSprite = true; } catch (Exception) { validSprite = false; }
                }
                if (bytes.Length >= 4 && bytes[0] == 16 && !validSprite)
                {
                    examined++;
                    try
                    {
                        string id = Cell(row, idColumn);
                        find(bytes, rowPath, id, Cell(row, sourceColumn), "", "TEXTURE_EXPORT:" + Cell(row, parentColumn), 0);
                    }
                    catch (Exception error)
                    {
                        DqixRow review = new DqixRow();
                        review.Add("Source", Cell(row, sourceColumn));
                        review.Add("SourcePath", PreparationPaths.Relative(data, rowPath));
                        review.Add("OriginalId", "TEXTURE_EXPORT:" + Cell(row, idColumn));
                        review.Add("Reason", "Wrapper recovery failed: " + error.Message);
                        reviews.Add(review);
                    }
                }
            }

            LibraryStage.WriteCsv(Path.Combine(output, "resources.csv"), records, ResourceColumns);
            LibraryStage.WriteCsv(Path.Combine(output, "review.csv"), reviews, ReviewColumns);
            Dictionary<string, object> summary = new Dictionary<string, object>();
            summary["WrapperSourcesExamined"] = examined;
            summary["NitroResources"] = records.Count;
            summary["ReviewItems"] = reviews.Count;
            summary["FullGameCompletenessClaimed"] = false;
            AtomicFile.Write(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
            log("Wrapper recovery: examined " + examined.ToString(CultureInfo.InvariantCulture) + "; recovered " +
                records.Count.ToString(CultureInfo.InvariantCulture) + "; unresolved " + reviews.Count.ToString(CultureInfo.InvariantCulture));
            return records.Count.ToString(CultureInfo.InvariantCulture) + " recovered Nitro resources, " +
                reviews.Count.ToString(CultureInfo.InvariantCulture) + " review items, " +
                examined.ToString(CultureInfo.InvariantCulture) + " wrapper sources examined";
        }

        static Dictionary<string, int> Header(List<string[]> table)
        {
            Dictionary<string, int> columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (table.Count == 0) return columns;
            for (int i = 0; i < table[0].Length; i++)
                if (!columns.ContainsKey(table[0][i])) columns[table[0][i]] = i;
            return columns;
        }

        static string Cell(string[] row, int index)
        {
            return index >= 0 && index < row.Length ? row[index] ?? "" : "";
        }
    }
}
