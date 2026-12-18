using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// The context stage: it labels every candidate row with a category, a confidence and a language
    /// note, carries known 2D failures into review, and writes its own manifest directory. It reads
    /// the candidates manifest and never changes the candidate images.
    /// </summary>
    public static class ContextStage
    {
        public sealed class Summary
        {
            public int CandidateOccurrences, ReviewItems, FailuresCarried, FailuresSuperseded;
            public string OutputDirectory;
        }

        static readonly string[] Categories = new string[] { "UI", "Items_Equipment", "Characters", "Monsters", "Environments", "Effects", "Unclassified" };

        static readonly Dictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "m", "headgear" }, { "b", "armor" }, { "g", "gloves" }, { "p", "legwear" },
            { "r", "footwear" }, { "w", "weapons" }, { "s", "shields" }, { "c", "accessories" }, { "i", "items" }
        };

        static readonly Regex CharacterParts = new Regex(
            @"(?i)\\chara_pc\.gp2 > p_([mbgprws])\d{3}\.nsb(?:md|tx)(?: > |$)|\\chara_pd\.gp2 > d_([mbgprws])\d{3}\.nsb(?:md|tx)(?: > |$)",
            RegexOptions.CultureInvariant);
        static readonly Regex ItemIcons = new Regex(
            @"(?i)(?:^|[\\ >])data\\ani\\d_([mbgprcwsi])\d{3}\.spr(?: > |$)", RegexOptions.CultureInvariant);
        static readonly Regex TextContext = new Regex(
            @"(?i)(font|message|mes_|word|text|label|title|skillname|credits)", RegexOptions.CultureInvariant);
        static readonly Regex Hex64 = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

        sealed class Rule
        {
            public Regex Pattern;
            public string Category, Subcategory, Evidence;
        }

        sealed class Approval
        {
            public string Source, SourceSHA256, Language, Evidence;
        }

        public static Summary Run(string buildDirectory, string sourceRoot, string outputDirectory, string candidateDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            string workspace = Path.GetFullPath(buildDirectory);
            string inputRoot = Path.GetFullPath(candidateDirectory);
            string output = Path.GetFullPath(outputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Choose a new context manifest directory: " + output);

            List<string[]> rows = CandidateStage.ReadCsv(Path.Combine(inputRoot, "candidates.csv"));
            List<string[]> reviews = CandidateStage.ReadCsv(Path.Combine(inputRoot, "review.csv"));
            // New manifests store build-relative paths; old manifests store absolute paths. Normalize
            // both to relative so context output stays portable and old workspaces still read.
            foreach (string[] row in rows.Skip(1))
                foreach (int column in PathColumns(rows[0])) NormalizePath(row, column, workspace);
            foreach (string[] row in reviews.Skip(1))
                foreach (int column in PathColumns(reviews[0])) NormalizePath(row, column, workspace);
            Dictionary<string, int> index = Index(rows[0]);
            int categoryColumn = Column(index, "Category"), languageColumn = Column(index, "Language");
            int sourceColumn = Column(index, "Source"), sourcePathColumn = Column(index, "SourcePath");
            int kindColumn = Column(index, "Kind"), originalIdColumn = Column(index, "OriginalId");

            // A published single file has no source tree: the workspace copy the build wrote is the same
            // file, so the rule is the same and the bytes are the ones this build was made from.
            List<Rule> rules = ReadRules(Dqix.Working.DqixBundledSources.ContractFile(sourceRoot, "dqix-context-rules.json"));
            Dictionary<string, Approval> approvals = ReadApprovals(Dqix.Working.DqixBundledSources.ContractFile(sourceRoot, "dqix-language-evidence.json"));
            Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            object hashGate = new object();

            string[][] outputRows = new string[rows.Count - 1][];
            Exception[] rowFailures = new Exception[rows.Count - 1];
            System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
            parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            parallelOptions.CancellationToken = token;
            System.Threading.Tasks.Parallel.For(1, rows.Count, parallelOptions, delegate(int i)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                string[] row = rows[i];
                string source = Cell(row, sourceColumn), category = Cell(row, categoryColumn);
                Context context = Classify(source, category);
                if (context.Category != "Items_Equipment")
                {
                    foreach (Rule rule in rules)
                    {
                        if (!rule.Pattern.IsMatch(source)) continue;
                        context.Category = rule.Category; context.Subcategory = rule.Subcategory;
                        context.Evidence = rule.Evidence;
                        context.Confidence = "Source context";
                        break;
                    }
                }
                string language = Cell(row, languageColumn);
                string languageEvidence = "Filename heuristic only; Neutral is not a guarantee about unrecognized text.";
                if (language == "English") languageEvidence = "Explicit English filename/archive marker; individual text still requires review if conflicting evidence appears.";
                else if (language != "Neutral" && language != "Unknown") languageEvidence = "Explicit non-English marker; excluded by library language policy.";
                if (language == "Neutral" &&
                    (context.Category == "UI" && context.Subcategory != "Navigation graphics" || TextContext.IsMatch(source)))
                {
                    language = "Unknown";
                    languageEvidence = "Potential text-bearing context without verified language; withheld pending review.";
                }
                else if (language == "Neutral" && (context.Category == "Items_Equipment" || context.Category == "Monsters" || context.Category == "Environments"))
                {
                    languageEvidence = "Non-text source context inferred from evidenced asset family; unknown text remains reviewable.";
                }
                Approval approval;
                if (approvals.TryGetValue(source, out approval))
                {
                    if (language != "Neutral" && language != "Unknown" && language != approval.Language)
                        throw new InvalidDataException("Neutral-language evidence conflicts with an explicit language marker.");
                    string path = Cell(row, sourcePathColumn);
                    string hash;
                    lock (hashGate) hashes.TryGetValue(path, out hash);
                    if (hash == null)
                    {
                        hash = DqixPreparationFiles.Hash(PreparationPaths.Resolve(workspace, path), token);
                        lock (hashGate) { if (!hashes.ContainsKey(path)) hashes[path] = hash; }
                    }
                    if (!String.Equals(hash, approval.SourceSHA256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Reviewed neutral-language source bytes changed: " + source);
                    language = approval.Language;
                    languageEvidence = approval.Evidence + "; source SHA256=" + approval.SourceSHA256;
                }
                Set(row, categoryColumn, context.Category);
                Set(row, languageColumn, language);
                outputRows[i - 1] = Append(row, new string[] { context.Evidence, context.Confidence, context.Subcategory, languageEvidence });
                }
                catch (Exception failure) { rowFailures[i - 1] = failure; }
            });
            for (int i = 0; i < rowFailures.Length; i++) if (rowFailures[i] != null) throw rowFailures[i];

            // Existing 2D failures reach review unless a recovered sprite part already covers them.
            List<string[]> failed = CandidateStage.ReadCsv(Path.Combine(workspace, "TEXTURE_2D\\files.csv"));
            Dictionary<string, int> failedIndex = Index(failed[0]);
            HashSet<string> recovered = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] row in outputRows)
                if (Cell(row, index, "Kind") == "sprite-part") recovered.Add(Cell(row, index, "OriginalId") ?? "");
            int carried = 0, failedRows = 0;
            for (int i = 1; i < failed.Count; i++)
            {
                if (Cell(failed[i], failedIndex, "Status") != "failed") continue;
                failedRows++;
                if (recovered.Contains("TEXTURE_2D:" + Cell(failed[i], failedIndex, "Id"))) continue;
                carried++;
                reviews.Add(new string[] { Cell(failed[i], failedIndex, "Source"), Cell(failed[i], failedIndex, "Path"),
                    "TEXTURE_2D:" + Cell(failed[i], failedIndex, "Id"), "Deferred existing 2D source failure: " + Cell(failed[i], failedIndex, "Detail") });
            }
            if (outputRows.Length == 0) throw new InvalidDataException("No candidates to classify.");

            Directory.CreateDirectory(output);
            string[] columns = new string[rows[0].Length + 4];
            Array.Copy(rows[0], columns, rows[0].Length);
            columns[rows[0].Length] = "ClassificationEvidence";
            columns[rows[0].Length + 1] = "ClassificationConfidence";
            columns[rows[0].Length + 2] = "Subcategory";
            columns[rows[0].Length + 3] = "LanguageEvidence";
            List<string[]> outputRowsList = new List<string[]>(outputRows);
            WriteCsv(Path.Combine(output, "candidates.csv"), columns, outputRowsList);
            WriteCsv(Path.Combine(output, "review.csv"), reviews[0], reviews.GetRange(1, reviews.Count - 1));
            WriteSummary(Path.Combine(output, "summary.json"), outputRows.Length, reviews.Count - 1, carried, failedRows - carried,
                PreparationPaths.Relative(workspace, inputRoot), outputRowsList, index);
            log("DQIX context: " + Text(outputRows.Length) + " rows, " + Text(reviews.Count - 1) + " review; " + output);
            return new Summary
            {
                CandidateOccurrences = outputRows.Length,
                ReviewItems = reviews.Count - 1,
                FailuresCarried = carried,
                FailuresSuperseded = failedRows - carried,
                OutputDirectory = output
            };
        }

        sealed class Context
        {
            public string Category, Evidence, Confidence, Subcategory;
        }

        static Context Classify(string source, string category)
        {
            Context result = new Context
            {
                Category = category,
                Evidence = "Original source/archive context; individual asset identity not mapped.",
                Confidence = "Context only",
                Subcategory = "Unresolved context"
            };
            source = source ?? "";
            Match match = CharacterParts.Match(source);
            if (match.Success)
            {
                string slot = Slot(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
                result.Category = "Items_Equipment";
                result.Evidence = "Character-parts member naming: " + slot + " slot; source member, not shared internal texture name. https://github.com/DQIX/wiki/blob/master/Character-Parts.md";
                result.Confidence = "Documented naming convention";
                result.Subcategory = "Equipment - " + slot;
                return result;
            }
            match = ItemIcons.Match(source);
            if (match.Success)
            {
                string slot = Slot(match.Groups[1].Value);
                result.Category = "Items_Equipment";
                result.Evidence = "Item-icon source naming: " + slot + " slot; numeric item identity not mapped. https://github.com/DQIX/wiki/blob/master/Item-Icons.md";
                result.Confidence = "Documented naming convention";
                result.Subcategory = "Item icons - " + slot;
                return result;
            }
            if (category == "Unclassified")
            {
                result.Evidence = "No verified category mapping for original source context.";
                result.Confidence = "Unclassified";
            }
            return result;
        }

        static string Slot(string letter)
        {
            string slot;
            return Slots.TryGetValue((letter ?? "").ToLowerInvariant(), out slot) ? slot : null;
        }

        static List<Rule> ReadRules(string path)
        {
            Dictionary<string, object> root = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            object schema;
            if (root == null || !root.TryGetValue("SchemaVersion", out schema) || Convert.ToInt32(schema, CultureInfo.InvariantCulture) != 1)
                throw new InvalidDataException("Unsupported context rule schema.");
            List<Rule> rules = new List<Rule>();
            object list;
            if (!root.TryGetValue("Rules", out list)) return rules;
            foreach (object item in AsList(list))
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null) continue;
                string category = RowText(row, "Category");
                bool known = false;
                foreach (string name in Categories) if (name == category) known = true;
                if (!known) throw new InvalidDataException("Invalid context rule category.");
                Rule rule = new Rule { Category = category, Subcategory = RowText(row, "Subcategory"), Evidence = RowText(row, "Evidence") };
                // An invalid pattern must fail here, before any row is classified.
                rule.Pattern = new Regex(RowText(row, "Pattern") ?? "", RegexOptions.CultureInvariant);
                rules.Add(rule);
            }
            return rules;
        }

        static Dictionary<string, Approval> ReadApprovals(string path)
        {
            Dictionary<string, Approval> approvals = new Dictionary<string, Approval>(StringComparer.Ordinal);
            if (!File.Exists(path)) return approvals;
            Dictionary<string, object> root = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            object schema;
            if (root == null || !root.TryGetValue("SchemaVersion", out schema) || Convert.ToInt32(schema, CultureInfo.InvariantCulture) != 1)
                throw new InvalidDataException("Unsupported language-evidence schema.");
            object list;
            if (root.TryGetValue("Approvals", out list))
            {
                foreach (object item in AsList(list))
                {
                    Dictionary<string, object> row = item as Dictionary<string, object>;
                    if (row == null) continue;
                    Approval approval = new Approval
                    {
                        Source = RowText(row, "Source"),
                        SourceSHA256 = RowText(row, "SourceSHA256"),
                        Language = RowText(row, "Language"),
                        Evidence = RowText(row, "Evidence")
                    };
                    if (String.IsNullOrEmpty(approval.Source) || !Hex64.IsMatch(approval.SourceSHA256 ?? "") ||
                        (approval.Language != "Neutral" && approval.Language != "English") || String.IsNullOrEmpty(approval.Evidence))
                        throw new InvalidDataException("Invalid hash-bound reviewed-language evidence.");
                    if (approvals.ContainsKey(approval.Source)) throw new InvalidDataException("Duplicate language-evidence source.");
                    approvals.Add(approval.Source, approval);
                }
            }
            return approvals;
        }

        /// <summary>PowerShell's ConvertTo-Json layout for this ordered dictionary, including the group list.</summary>
        static void WriteSummary(string path, int candidates, int reviews, int carried, int superseded, string sourceImages, List<string[]> rows, Dictionary<string, int> index)
        {
            List<string> names = new List<string>();
            List<int> counts = new List<int>();
            foreach (string[] row in rows)
            {
                string name = Cell(row, index, "Category") ?? "";
                int position = -1;
                for (int i = 0; i < names.Count; i++) if (String.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) { position = i; break; }
                if (position < 0) { names.Add(name); counts.Add(1); }
                else counts[position]++;
            }
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n");
            text.Append("    \"CandidateOccurrences\":  ").Append(Text(candidates)).Append(",\r\n");
            text.Append("    \"ReviewItems\":  ").Append(Text(reviews)).Append(",\r\n");
            text.Append("    \"Existing2DFailuresCarriedIntoReview\":  ").Append(Text(carried)).Append(",\r\n");
            text.Append("    \"Existing2DFailuresSupersededByNativeRecovery\":  ").Append(Text(superseded)).Append(",\r\n");
            text.Append("    \"Categories\":  [\r\n");
            for (int i = 0; i < names.Count; i++)
            {
                text.Append("                       {\r\n");
                text.Append("                           \"Name\":  \"").Append(Json(names[i])).Append("\",\r\n");
                text.Append("                           \"Count\":  ").Append(Text(counts[i])).Append("\r\n");
                text.Append("                       }").Append(i + 1 < names.Count ? "," : "").Append("\r\n");
            }
            text.Append("                   ],\r\n");
            text.Append("    \"SourceImagesDirectory\":  \"").Append(Json(sourceImages)).Append("\",\r\n");
            text.Append("    \"CompleteGameCoverageClaimed\":  false\r\n");
            text.Append("}\r\n");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        static string Json(string value)
        {
            StringBuilder text = new StringBuilder(value ?? "");
            for (int i = text.Length - 1; i >= 0; i--)
            {
                char character = text[i];
                switch (character)
                {
                    case '\\': text.Insert(i, '\\'); break;
                    case '"': text.Insert(i, '\\'); break;
                    case '\n': text.Remove(i, 1); text.Insert(i, "\\n"); break;
                    case '\r': text.Remove(i, 1); text.Insert(i, "\\r"); break;
                    case '\t': text.Remove(i, 1); text.Insert(i, "\\t"); break;
                }
            }
            return text.ToString();
        }

        static void WriteCsv(string path, string[] columns, List<string[]> rows)
        {
            StringBuilder text = new StringBuilder();
            text.Append(Line(columns));
            foreach (string[] row in rows) text.Append(Line(row));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        static string Line(string[] values)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append('"').Append((values[i] ?? "").Replace("\"", "\"\"")).Append('"');
            }
            return text.Append("\r\n").ToString();
        }

        static Dictionary<string, int> Index(string[] header)
        {
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) if (!index.ContainsKey(header[i])) index[header[i]] = i;
            return index;
        }

        static IEnumerable<int> PathColumns(string[] header)
        {
            for (int i = 0; i < header.Length; i++)
            {
                string name = header[i];
                if (name == "ImagePath" || name == "SourcePath" || name == "PalettePath" || name == "DecodedSourcePath") yield return i;
            }
        }

        static void NormalizePath(string[] row, int column, string workspace)
        {
            if (column < 0 || column >= row.Length || String.IsNullOrEmpty(row[column])) return;
            row[column] = PreparationPaths.Relative(workspace, row[column]);
        }

        static int Column(Dictionary<string, int> index, string name)
        {
            int position;
            return index.TryGetValue(name, out position) ? position : -1;
        }

        static string Cell(string[] row, Dictionary<string, int> index, string name)
        {
            return Cell(row, Column(index, name));
        }

        static string Cell(string[] row, int position)
        {
            return position >= 0 && position < row.Length ? row[position] : "";
        }

        static void Set(string[] row, int position, string value)
        {
            if (position >= 0 && position < row.Length) row[position] = value ?? "";
        }

        static string[] Append(string[] row, string[] extra)
        {
            string[] result = new string[row.Length + extra.Length];
            Array.Copy(row, result, row.Length);
            Array.Copy(extra, 0, result, row.Length, extra.Length);
            return result;
        }

        static string RowText(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }

        static string Text(int value) { return value.ToString(CultureInfo.InvariantCulture); }
    }
}
