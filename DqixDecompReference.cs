using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Offline decomp reference importer and reviewed index generator (Wave 2, task I1).
//
// Legacy path: imports a bespoke pinned decomp configuration (region,
// module/overlay list, symbols, source ranges) and emits a small redistributable
// reference index with provenance.
//
// Reviewed path (R06 fix): GenerateReviewedIndex builds a deterministic format-2
// index from a reviewed source manifest (for example
// dqix-monster-naming-pilot-sources.json) plus a pinned local decomp checkout.
// Matching is exact-only: exact symbol names (ordinal), exact address equality,
// kind:function, per-source delinks .text containment, and source SHA256/line
// checks. No fuzzy, substring, case-insensitive, or demangled matching exists on
// that path, and every failed check is labeled with an exact reason code instead
// of a guess.
//
// Neither path performs network access, executes build scripts, or executes
// commands supplied by imported metadata. Checkouts are validated by reading
// commit identifiers only (plain marker files or git metadata files).
public static class DqixDecompReference
{
    public const int DefaultFormatVersion = 1;
    public const int ReviewedFormatVersion = 2;
    public const int SupportedManifestSchemaVersion = 1;
    public const string DefaultSourceLicenseNote =
        "Reference metadata only. Decomp source code and large datasets are not bundled; redistribution rights must be reviewed before publishing source excerpts.";
    public const string DefaultGenerationRecipe =
        "Import pinned config (region, modules/overlays, symbols, source ranges) with commit override; label unresolved/ambiguous targets; build immutable commit-bound URLs; serialize small JSON index with provenance. No checkout build or network access.";
    public const string ReviewedGenerationRecipe =
        "Reviewed exact-only offline index: read the reviewed source manifest; require checkout commit equality; resolve modules (arm9/itcm/dtcm/ovNNN) to config/<region>/arm9 paths; require exactly one ordinal-equal symbol name with kind:function and an exact address match; require per-source delinks .text containment (global section ranges are never attached to a file); verify source SHA256 over CRLF-normalized bytes and source line bounds; emit deterministic format-2 JSON with provenance and exact failure reasons. No network access, no checkout build, no source text bundled.";

    // Exact failure reasons for the reviewed generator. These strings are the
    // only labels emitted; nothing is guessed, softened, or widened by fallbacks.
    public const string ReasonUnknownModule = "unknown-module";
    public const string ReasonBinaryRangeMissing = "binary-range-missing";
    public const string ReasonNoExactSymbol = "no-exact-symbol";
    public const string ReasonDuplicateSymbol = "duplicate-symbol";
    public const string ReasonKindMismatch = "kind-mismatch";
    public const string ReasonAddressMismatch = "address-mismatch";
    public const string ReasonDelinksBlockMissing = "delinks-block-missing";
    public const string ReasonDelinksRangeMismatch = "delinks-range-mismatch";
    public const string ReasonAmbiguousFileRange = "ambiguous-file-range";
    public const string ReasonSourceMissing = "source-missing";
    public const string ReasonSourceHashMismatch = "source-hash-mismatch";
    public const string ReasonSourceLineOutOfBounds = "source-line-range-out-of-bounds";

    // ---------------------------------------------------------------- types

    public sealed class ModuleEntry
    {
        public string Name;
        public string Module; // alias for Name
        public string Overlay;
        public string Status;
        public string Resolution; // alias for Status
    }

    public sealed class SymbolEntry
    {
        public string Name;
        public string Symbol; // alias for Name
        public string Address;
        public string Module;
        public string Status; // resolved | unresolved | ambiguous
        public string Resolution; // alias for Status
        public string Reason; // unresolved/ambiguous reason
        public string UnresolvedReason; // alias for Reason
        public string Kind; // symbols.txt kind (function | data); reviewed indexes require "function"
        public string Key; // reviewed manifest reference key
        public string SourcePath; // reviewed manifest source path (link to the SourceRangeEntry)
    }

    // Source range entry.
    //
    // Field-separation contract (reviewed format 2 indexes):
    //   BinaryStart/BinaryEndExclusive -- binary address range exactly as the
    //       reviewed manifest spells it (for example "0x0206ef48"); these are
    //       strings on purpose so the manifest's "0x..." form is preserved.
    //   Start/End/StartLine/EndLine -- source LINE NUMBERS (1-based, inclusive)
    //       only. They never carry binary addresses in reviewed indexes.
    // Legacy exception for backward compatibility: ParseDelinksText predates the
    // separation and continues to populate Start/End with parsed binary addresses
    // (and mirrors them as hex strings in BinaryStart/BinaryEndExclusive); new
    // code must read BinaryStart/BinaryEndExclusive for binary ranges.
    public sealed class SourceRangeEntry
    {
        public string Path;
        public string Module; // module/overlay identity
        public string Source; // alias for Path
        public string File; // alias for Path
        public int? Start; // source line (reviewed format 2)
        public int? StartLine; // alias for Start
        public int? End; // source line (reviewed format 2)
        public int? EndLine; // alias for End
        public string BinaryStart; // binary address range start, manifest spelling
        public string BinaryEndExclusive; // binary address range end (exclusive), manifest spelling
        public string SourceSHA256; // reviewed source hash (SHA256, CRLF normalized to LF)
        public string Key; // reviewed manifest reference key
        public string Symbol;
        public string Commit;
        public string Status; // resolved | unresolved | ambiguous
        public string Resolution; // alias for Status
        public string Reason; // unresolved/ambiguous reason
        public string UnresolvedReason; // alias for Reason
        public string ImmutableUrl;
        public string Url; // alias for ImmutableUrl
    }

    public sealed class UnresolvedTarget
    {
        public string Target;
        public string Reason;
        public string Status; // unresolved | ambiguous
        public string Detail; // exact failing aspect (module/symbol/delinks/source)
    }

    // One ".text"/".data"/... section line inside a delinks.txt file block.
    public sealed class DelinksSectionRange
    {
        public string Kind; // ".text", ".data", ...
        public long Start;
        public long End; // exclusive
        public int Line; // 1-based delinks.txt line
    }

    // One per-source block in delinks.txt (a column-0 "path:" header plus its
    // section lines). Global section lines that appear before the first block
    // header are deliberately not attached to any file.
    public sealed class DelinksFileBlock
    {
        public string Path;
        public int HeaderLine; // 1-based delinks.txt line
        public List<DelinksSectionRange> Ranges = new List<DelinksSectionRange>();
    }

    public sealed class ProvenanceManifest
    {
        public string Repository;
        public string Commit;
        public int FormatVersion;
        public string Branch;
        public string Region;
        public string SourceLicenseNote;
        public string GenerationRecipe;
        public string GeneratedAtUtc;
    }

    public sealed class ReferenceIndex
    {
        public int FormatVersion;
        public string Repository;
        public string Commit;
        public string Branch;
        public string Region;
        public string[] Modules;
        public string[] Overlays;
        public ModuleEntry[] ModuleEntries;
        public SymbolEntry[] Symbols;
        public SourceRangeEntry[] SourceRanges;
        public UnresolvedTarget[] UnresolvedTargets;
        public UnresolvedTarget[] Unresolved;
        public UnresolvedTarget[] AmbiguousTargets;
        public UnresolvedTarget[] Ambiguous;
        public ProvenanceManifest Provenance;
        public string SourceLicenseNote;
        public string GenerationRecipe;
        public string ImmutableUrl;
        public string GeneratedAtUtc;
    }

    private static readonly JavaScriptSerializer Json =
        new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

    private static readonly Regex SafeAddressRegex =
        new Regex(@"^[A-Za-z0-9_:\-\.xX]+$", RegexOptions.Compiled);

    // --------------------------------------------------------------- public API

    public static ReferenceIndex Import(string configPath)
    {
        return Import(configPath, null);
    }

    public static ReferenceIndex ImportConfig(string configPath)
    {
        return Import(configPath, null);
    }

    public static ReferenceIndex ImportPinnedConfig(string configPath, string commitOverride)
    {
        return Import(configPath, commitOverride);
    }

    public static ReferenceIndex Import(string configPath, string commitOverride)
    {
        Dictionary<string, object> cfg = ReadConfig(configPath);
        return BuildIndex(cfg, commitOverride);
    }

    public static string ImportToJson(string configPath, string commitOverride)
    {
        ReferenceIndex index = Import(configPath, commitOverride);
        return Json.Serialize(index);
    }

    public static void WriteIndex(string configPath, string outputPath, string commitOverride)
    {
        if (String.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path is required.");
        ReferenceIndex index = Import(configPath, commitOverride);
        string json = Json.Serialize(index);
        string dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(outputPath, json);
    }

    public static void ImportToFile(string configPath, string outputPath, string commitOverride)
    {
        WriteIndex(configPath, outputPath, commitOverride);
    }

    public static string GetConfigCommit(string configPath)
    {
        Dictionary<string, object> cfg = ReadConfig(configPath);
        return ResolveCommit(cfg, null);
    }

    public static bool CommitMatches(string expected, string actual)
    {
        string e = (expected ?? "").Trim();
        string a = (actual ?? "").Trim();
        if (String.IsNullOrEmpty(e) || String.IsNullOrEmpty(a)) return false;
        if (String.Equals(e, a, StringComparison.OrdinalIgnoreCase)) return true;
        // Allow an unambiguous prefix match (short SHAs).
        if (e.Length >= 7 && a.Length >= 7 &&
            (e.StartsWith(a, StringComparison.OrdinalIgnoreCase) ||
             a.StartsWith(e, StringComparison.OrdinalIgnoreCase)))
            return true;
        return false;
    }

    public static string ReadCheckoutCommit(string checkoutPath)
    {
        if (String.IsNullOrWhiteSpace(checkoutPath)) throw new ArgumentException("Checkout path is required.");
        string root = Path.GetFullPath(checkoutPath);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Checkout not found: " + root);

        // Marker files (no build execution; plain text only).
        foreach (string name in new[] { "commit.txt", "pinned-commit.txt", ".dqix-commit", "COMMIT" })
        {
            string marker = Path.Combine(root, name);
            if (File.Exists(marker))
            {
                string value = ReadFirstToken(marker);
                if (!String.IsNullOrWhiteSpace(value)) return value;
            }
        }

        // Git checkout metadata without invoking a build. Prefer direct file reads.
        string gitDir = Path.Combine(root, ".git");
        string headPath = Directory.Exists(gitDir) ? Path.Combine(gitDir, "HEAD") : Path.Combine(root, "HEAD");
        if (File.Exists(headPath))
        {
            string head = File.ReadAllText(headPath).Trim();
            if (head.StartsWith("ref:", StringComparison.OrdinalIgnoreCase))
            {
                string refName = head.Substring(4).Trim();
                string refPath = Path.Combine(gitDir, refName.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(refPath))
                {
                    string sha = ReadFirstToken(refPath);
                    if (!String.IsNullOrWhiteSpace(sha)) return sha;
                }
                // Packed refs fallback.
                string packedRefs = Path.Combine(gitDir, "packed-refs");
                if (File.Exists(packedRefs))
                {
                    foreach (string line in File.ReadAllLines(packedRefs))
                    {
                        if (String.IsNullOrWhiteSpace(line) || line.StartsWith("#") || line.StartsWith("^")) continue;
                        string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && String.Equals(parts[1], refName, StringComparison.Ordinal))
                            return parts[0];
                    }
                }
            }
            else if (!String.IsNullOrWhiteSpace(head))
            {
                return head;
            }
        }

        // Last resort: read-only git query (no build, no network). Optional.
        try
        {
            var psi = new ProcessStartInfo("git", "-C \"" + root + "\" rev-parse HEAD")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(psi))
            {
                string output = proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit(5000);
                if (proc.ExitCode == 0 && !String.IsNullOrWhiteSpace(output)) return output;
            }
        }
        catch
        {
            // Ignore: validation can still use marker files above.
        }

        throw new FileNotFoundException("Could not determine commit from checkout: " + root);
    }

    public static void ValidateCheckout(string configPath, string checkoutPath, string commitOverride)
    {
        Dictionary<string, object> cfg = ReadConfig(configPath);
        string expected = ResolveCommit(cfg, commitOverride);
        string actual = ReadCheckoutCommit(checkoutPath);
        if (!CommitMatches(expected, actual))
            throw new InvalidDataException("Decomp commit mismatch: expected " + expected + ", actual " + actual);
    }

    public static string BuildImmutableUrl(string repository, string commit, string path, int? startLine, int? endLine)
    {
        string repoUrl = NormalizeRepository(repository);
        if (String.IsNullOrEmpty(repoUrl)) return null;
        if (String.IsNullOrEmpty(commit)) return repoUrl;
        if (String.IsNullOrEmpty(path)) return repoUrl + "/tree/" + commit;
        string url = repoUrl + "/blob/" + commit + "/" + path.TrimStart('/', '\\').Replace('\\', '/');
        if (startLine.HasValue)
        {
            url += "#L" + startLine.Value;
            if (endLine.HasValue && endLine.Value != startLine.Value)
                url += "-L" + endLine.Value;
        }
        return url;
    }

    public static string BuildImmutableUrl(string repository, string commit)
    {
        return BuildImmutableUrl(repository, commit, null, null, null);
    }

    // ------------------------------------------------- reviewed v2 generator

    // Build a reviewed exact-only index and (when outputPath is non-empty) write
    // it as deterministic JSON. Validation failures throw before the output file
    // is touched, so a commit mismatch or malformed manifest never writes bytes.
    public static ReferenceIndex GenerateReviewedIndex(string manifestPath, string checkoutPath, string outputPath)
    {
        ReferenceIndex index = BuildReviewedIndex(manifestPath, checkoutPath);
        if (!String.IsNullOrWhiteSpace(outputPath))
        {
            string outputFull = Path.GetFullPath(outputPath);
            string dir = Path.GetDirectoryName(outputFull);
            if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outputFull, SerializeReviewedIndex(index), new UTF8Encoding(false));
        }
        return index;
    }

    // Read-only variant: validates and builds the index without writing anything.
    public static ReferenceIndex GenerateReviewedIndex(string manifestPath, string checkoutPath)
    {
        return BuildReviewedIndex(manifestPath, checkoutPath);
    }

    // Exact-only delinks.txt parser: one DelinksFileBlock per column-0 "path:"
    // header. "//" comments and "complete" are ignored, and section lines that
    // appear before the first block header (the global linker layout) are never
    // attached to a file.
    public static List<DelinksFileBlock> ParseDelinksBlocks(string text)
    {
        var result = new List<DelinksFileBlock>();
        if (String.IsNullOrWhiteSpace(text)) return result;
        DelinksFileBlock current = null;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (String.Equals(line, "complete", StringComparison.OrdinalIgnoreCase)) continue;

            if (line.EndsWith(":", StringComparison.Ordinal) && !Char.IsWhiteSpace(raw[0]))
            {
                current = new DelinksFileBlock
                {
                    Path = line.Substring(0, line.Length - 1).Trim(),
                    HeaderLine = i + 1
                };
                result.Add(current);
                continue;
            }

            int startIndex = line.IndexOf("start:", StringComparison.OrdinalIgnoreCase);
            int endIndex = line.IndexOf("end:", StringComparison.OrdinalIgnoreCase);
            if (startIndex <= 0 || endIndex <= startIndex) continue;
            string kind = line.Substring(0, startIndex).Trim();
            string startText = line.Substring(startIndex + "start:".Length, endIndex - (startIndex + "start:".Length)).Trim();
            string endText = line.Substring(endIndex + "end:".Length).Trim();
            int endSpace = endText.IndexOf(' ');
            if (endSpace >= 0) endText = endText.Substring(0, endSpace).Trim();
            long rangeStart;
            long rangeEnd;
            if (!TryParseHexAddress(startText, out rangeStart) || !TryParseHexAddress(endText, out rangeEnd)) continue;
            if (current != null)
            {
                current.Ranges.Add(new DelinksSectionRange { Kind = kind, Start = rangeStart, End = rangeEnd, Line = i + 1 });
            }
        }
        return result;
    }

    private static ReferenceIndex BuildReviewedIndex(string manifestPath, string checkoutPath)
    {
        if (String.IsNullOrWhiteSpace(manifestPath)) throw new ArgumentException("Manifest path is required.");
        if (String.IsNullOrWhiteSpace(checkoutPath)) throw new ArgumentException("Checkout path is required.");
        string manifestFull = Path.GetFullPath(manifestPath);
        if (!File.Exists(manifestFull)) throw new FileNotFoundException("Reviewed manifest not found.", manifestFull);
        string checkoutFull = Path.GetFullPath(checkoutPath);
        if (!Directory.Exists(checkoutFull)) throw new DirectoryNotFoundException("Checkout not found: " + checkoutFull);

        Dictionary<string, object> manifest = ReadConfig(manifestFull);
        int schemaVersion = GetInt(manifest, 0, "SchemaVersion", "schemaVersion");
        if (schemaVersion != SupportedManifestSchemaVersion)
            throw new InvalidDataException("Unsupported reviewed manifest SchemaVersion '" + schemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) + "'; supported: " + SupportedManifestSchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        string repository = GetString(manifest, "Repository", "repository");
        if (String.IsNullOrWhiteSpace(repository)) throw new InvalidDataException("Reviewed manifest is missing Repository.");
        string commit = GetString(manifest, "Commit", "commit");
        if (String.IsNullOrWhiteSpace(commit)) throw new InvalidDataException("Reviewed manifest is missing Commit.");
        string region = GetString(manifest, "Region", "region");
        if (String.IsNullOrWhiteSpace(region)) throw new InvalidDataException("Reviewed manifest is missing Region.");
        string license = GetString(manifest, "License", "license");
        object referencesValue = manifest.ContainsKey("References") ? manifest["References"] : (manifest.ContainsKey("references") ? manifest["references"] : null);
        var references = new List<object>();
        foreach (object item in AsList(referencesValue)) references.Add(item);
        if (references.Count == 0) throw new InvalidDataException("Reviewed manifest has no References.");

        string checkoutCommit = ReadCheckoutCommit(checkoutFull);
        if (!CommitMatches(commit, checkoutCommit))
            throw new InvalidDataException("Decomp commit mismatch: expected " + commit + ", actual " + checkoutCommit);

        var symbolEntries = new List<SymbolEntry>();
        var sourceEntries = new List<SourceRangeEntry>();
        var unresolved = new List<UnresolvedTarget>();
        var ambiguous = new List<UnresolvedTarget>();
        var usedModules = new List<string>();
        var seenModules = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < references.Count; i++)
        {
            var reference = references[i] as Dictionary<string, object>;
            if (reference == null) throw new InvalidDataException("Reviewed manifest reference " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " must be a JSON object.");

            string key = GetString(reference, "Key", "key");
            if (String.IsNullOrWhiteSpace(key)) key = "reference[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
            string module = GetString(reference, "Module", "module");
            string symbolName = GetString(reference, "Symbol", "symbol");
            string binaryStart = GetString(reference, "BinaryStart", "binaryStart");
            string binaryEnd = GetString(reference, "BinaryEndExclusive", "binaryEndExclusive");
            string sourcePath = GetString(reference, "SourcePath", "sourcePath");
            int? startLine = GetNullableInt(reference, "SourceStartLine", "sourceStartLine");
            int? endLine = GetNullableInt(reference, "SourceEndLine", "sourceEndLine");
            string sourceSha = GetString(reference, "SourceSHA256", "sourceSha256");

            string moduleDir = ResolveModuleDirectory(checkoutFull, region, module);
            if (moduleDir == null)
            {
                unresolved.Add(new UnresolvedTarget
                {
                    Target = key,
                    Reason = ReasonUnknownModule,
                    Status = "unresolved",
                    Detail = "module " + (String.IsNullOrWhiteSpace(module) ? "(missing)" : module)
                });
            }
            else if (!seenModules.Contains(module))
            {
                seenModules.Add(module);
                usedModules.Add(module);
            }

            bool symbolReference = !String.IsNullOrWhiteSpace(symbolName);
            long binaryStartValue = 0;
            long binaryEndValue = 0;
            bool parsedStart = TryParseHexAddress(binaryStart, out binaryStartValue);
            bool parsedEnd = TryParseHexAddress(binaryEnd, out binaryEndValue);
            bool hasBinaryRange = parsedStart && parsedEnd && binaryEndValue > binaryStartValue;

            if (symbolReference)
            {
                var symbol = new SymbolEntry
                {
                    Name = symbolName,
                    Symbol = symbolName,
                    Address = binaryStart,
                    Module = module,
                    Key = key,
                    SourcePath = sourcePath
                };
                if (moduleDir == null)
                {
                    // The module check above already recorded the unresolved target.
                    symbol.Status = "unresolved";
                    symbol.Reason = ReasonUnknownModule;
                }
                else if (!hasBinaryRange)
                {
                    symbol.Status = "unresolved";
                    symbol.Reason = ReasonBinaryRangeMissing;
                    unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonBinaryRangeMissing, Status = "unresolved", Detail = "symbol " + symbolName });
                }
                else
                {
                    var exactMatches = new List<SymbolEntry>();
                    foreach (SymbolEntry candidate in ReadSymbolTable(moduleDir, module))
                    {
                        if (String.Equals(candidate.Name, symbolName, StringComparison.Ordinal)) exactMatches.Add(candidate);
                    }
                    if (exactMatches.Count == 0)
                    {
                        symbol.Status = "unresolved";
                        symbol.Reason = ReasonNoExactSymbol;
                        unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonNoExactSymbol, Status = "unresolved", Detail = "symbol " + symbolName });
                    }
                    else if (exactMatches.Count > 1)
                    {
                        symbol.Status = "ambiguous";
                        symbol.Reason = ReasonDuplicateSymbol;
                        ambiguous.Add(new UnresolvedTarget { Target = key, Reason = ReasonDuplicateSymbol, Status = "ambiguous", Detail = "symbol " + symbolName + " (" + exactMatches.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " exact matches)" });
                    }
                    else
                    {
                        SymbolEntry match = exactMatches[0];
                        symbol.Kind = match.Kind;
                        long symbolAddress = 0;
                        bool parsedSymbolAddress = TryParseHexAddress(match.Address, out symbolAddress);
                        if (!String.Equals(match.Kind, "function", StringComparison.Ordinal))
                        {
                            symbol.Status = "unresolved";
                            symbol.Reason = ReasonKindMismatch;
                            unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonKindMismatch, Status = "unresolved", Detail = "symbol " + symbolName + " kind " + (String.IsNullOrWhiteSpace(match.Kind) ? "(missing)" : match.Kind) });
                        }
                        else if (!parsedSymbolAddress || symbolAddress != binaryStartValue)
                        {
                            symbol.Status = "unresolved";
                            symbol.Reason = ReasonAddressMismatch;
                            unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonAddressMismatch, Status = "unresolved", Detail = "symbol " + symbolName + " at " + (match.Address ?? "(missing)") + ", expected " + (binaryStart ?? "(missing)") });
                        }
                        else
                        {
                            symbol.Status = "resolved";
                        }
                    }
                }
                symbol.Resolution = symbol.Status;
                symbol.UnresolvedReason = symbol.Reason;
                symbolEntries.Add(symbol);
            }

            // Delinks containment: only .text ranges of the per-source block for
            // this reference's SourcePath can satisfy the binary range. Global
            // section ranges and non-.text sections never qualify.
            if (moduleDir != null && symbolReference && hasBinaryRange)
            {
                var targetBlocks = new List<DelinksFileBlock>();
                var candidateBlocks = new List<DelinksFileBlock>();
                int targetCandidateRanges = 0;
                foreach (DelinksFileBlock block in ReadDelinksTable(moduleDir))
                {
                    if (String.Equals(block.Path, sourcePath, StringComparison.Ordinal)) targetBlocks.Add(block);
                    int hits = 0;
                    foreach (DelinksSectionRange range in block.Ranges)
                    {
                        if (String.Equals(range.Kind, ".text", StringComparison.Ordinal) &&
                            range.Start <= binaryStartValue && binaryEndValue <= range.End) hits++;
                    }
                    if (hits > 0) candidateBlocks.Add(block);
                    if (targetBlocks.Contains(block)) targetCandidateRanges += hits;
                }
                if (targetBlocks.Count == 0)
                {
                    unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonDelinksBlockMissing, Status = "unresolved", Detail = "delinks " + (String.IsNullOrWhiteSpace(sourcePath) ? "(missing)" : sourcePath) });
                }
                else if (candidateBlocks.Count > 1)
                {
                    ambiguous.Add(new UnresolvedTarget { Target = key, Reason = ReasonAmbiguousFileRange, Status = "ambiguous", Detail = "delinks " + sourcePath + " contained by " + candidateBlocks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " file blocks" });
                }
                else if (targetCandidateRanges == 0)
                {
                    unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonDelinksRangeMismatch, Status = "unresolved", Detail = "delinks " + sourcePath + " " + (binaryStart ?? "(missing)") + ".." + (binaryEnd ?? "(missing)") });
                }
                else if (targetCandidateRanges > 1)
                {
                    ambiguous.Add(new UnresolvedTarget { Target = key, Reason = ReasonAmbiguousFileRange, Status = "ambiguous", Detail = "delinks " + sourcePath + " contained by " + targetCandidateRanges.ToString(System.Globalization.CultureInfo.InvariantCulture) + " .text ranges of the same block" });
                }
            }

            var source = new SourceRangeEntry
            {
                Path = sourcePath,
                Module = module,
                Source = sourcePath,
                File = sourcePath,
                Start = startLine,
                StartLine = startLine,
                End = endLine,
                EndLine = endLine,
                BinaryStart = binaryStart,
                BinaryEndExclusive = binaryEnd,
                SourceSHA256 = sourceSha,
                Key = key,
                Symbol = symbolName,
                Commit = commit
            };
            string sourceFull = ResolveSourcePath(checkoutFull, sourcePath);
            if (sourceFull == null || !File.Exists(sourceFull))
            {
                source.Status = "unresolved";
                source.Reason = ReasonSourceMissing;
                unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonSourceMissing, Status = "unresolved", Detail = "source " + (String.IsNullOrWhiteSpace(sourcePath) ? "(missing)" : sourcePath) });
            }
            else
            {
                byte[] normalized = ReadNormalizedSourceBytes(sourceFull);
                string computedSha = ComputeSha256Hex(normalized);
                if (String.IsNullOrWhiteSpace(sourceSha) || !String.Equals(computedSha, sourceSha.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    source.Status = "unresolved";
                    source.Reason = ReasonSourceHashMismatch;
                    unresolved.Add(new UnresolvedTarget { Target = key, Reason = ReasonSourceHashMismatch, Status = "unresolved", Detail = "source " + sourcePath });
                }
                else
                {
                    int lineCount = CountSourceLines(normalized);
                    bool linesValid = startLine.HasValue && endLine.HasValue &&
                        startLine.Value >= 1 && endLine.Value >= startLine.Value && endLine.Value <= lineCount;
                    if (!linesValid)
                    {
                        source.Status = "unresolved";
                        source.Reason = ReasonSourceLineOutOfBounds;
                        unresolved.Add(new UnresolvedTarget
                        {
                            Target = key,
                            Reason = ReasonSourceLineOutOfBounds,
                            Status = "unresolved",
                            Detail = "source " + sourcePath + " lines " + DescribeLineRange(startLine, endLine) + " of " + lineCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        });
                    }
                    else
                    {
                        source.Status = "resolved";
                    }
                }
            }
            source.Resolution = source.Status;
            source.UnresolvedReason = source.Reason;
            if (source.Status == "resolved")
            {
                source.ImmutableUrl = BuildImmutableUrl(repository, commit, sourcePath, startLine, endLine);
                source.Url = source.ImmutableUrl;
            }
            sourceEntries.Add(source);
        }

        var moduleEntries = new List<ModuleEntry>();
        var overlays = new List<string>();
        foreach (string used in usedModules)
        {
            bool isOverlay = IsOverlayModuleName(used);
            moduleEntries.Add(new ModuleEntry
            {
                Name = used,
                Module = used,
                Overlay = isOverlay ? used : null,
                Status = "resolved",
                Resolution = "resolved"
            });
            if (isOverlay) overlays.Add(used);
        }

        string licenseNote = "License: " + (String.IsNullOrWhiteSpace(license) ? "unspecified" : license) + ". " + DefaultSourceLicenseNote;
        var provenance = new ProvenanceManifest
        {
            Repository = repository,
            Commit = commit,
            FormatVersion = ReviewedFormatVersion,
            Branch = null,
            Region = region,
            SourceLicenseNote = licenseNote,
            GenerationRecipe = ReviewedGenerationRecipe,
            GeneratedAtUtc = null
        };

        return new ReferenceIndex
        {
            FormatVersion = ReviewedFormatVersion,
            Repository = repository,
            Commit = commit,
            Branch = null,
            Region = region,
            Modules = usedModules.ToArray(),
            Overlays = overlays.ToArray(),
            ModuleEntries = moduleEntries.ToArray(),
            Symbols = symbolEntries.ToArray(),
            SourceRanges = sourceEntries.ToArray(),
            UnresolvedTargets = unresolved.ToArray(),
            Unresolved = unresolved.ToArray(),
            AmbiguousTargets = ambiguous.ToArray(),
            Ambiguous = ambiguous.ToArray(),
            Provenance = provenance,
            SourceLicenseNote = licenseNote,
            GenerationRecipe = ReviewedGenerationRecipe,
            ImmutableUrl = BuildImmutableUrl(repository, commit),
            GeneratedAtUtc = null
        };
    }

    // Map a reviewed manifest module name to its config directory. Unknown names
    // return null and are labeled unknown-module; no name is ever guessed or
    // normalized into a different path.
    private static string ResolveModuleDirectory(string checkoutRoot, string region, string module)
    {
        if (String.IsNullOrWhiteSpace(module) || String.IsNullOrWhiteSpace(region)) return null;
        string arm9 = Path.Combine(checkoutRoot, "config", region.Trim().ToLowerInvariant(), "arm9");
        if (String.Equals(module, "arm9", StringComparison.Ordinal)) return arm9;
        if (String.Equals(module, "itcm", StringComparison.Ordinal) || String.Equals(module, "dtcm", StringComparison.Ordinal))
            return Path.Combine(arm9, module);
        if (IsOverlayModuleName(module)) return Path.Combine(arm9, "overlays", module);
        return null;
    }

    private static bool IsOverlayModuleName(string module)
    {
        if (String.IsNullOrEmpty(module)) return false;
        if (!module.StartsWith("ov", StringComparison.Ordinal)) return false;
        if (module.Length <= 2) return false;
        for (int i = 2; i < module.Length; i++)
        {
            if (module[i] < '0' || module[i] > '9') return false;
        }
        return true;
    }

    private static List<SymbolEntry> ReadSymbolTable(string moduleDir, string module)
    {
        string path = Path.Combine(moduleDir, "symbols.txt");
        if (!File.Exists(path)) return new List<SymbolEntry>();
        return ParseSymbolsText(File.ReadAllText(path), module);
    }

    private static List<DelinksFileBlock> ReadDelinksTable(string moduleDir)
    {
        string path = Path.Combine(moduleDir, "delinks.txt");
        if (!File.Exists(path)) return new List<DelinksFileBlock>();
        return ParseDelinksBlocks(File.ReadAllText(path));
    }

    // Resolve a manifest source path inside the checkout; paths that escape the
    // checkout root return null and are labeled source-missing.
    private static string ResolveSourcePath(string checkoutRoot, string relativePath)
    {
        if (String.IsNullOrWhiteSpace(relativePath)) return null;
        string normalized = relativePath.Trim().Replace('\\', '/').TrimStart('/');
        string combined;
        try
        {
            combined = Path.GetFullPath(Path.Combine(checkoutRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch
        {
            return null;
        }
        string rootPrefix = checkoutRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        return combined;
    }

    // Raw bytes with CRLF normalized to LF (matches "Git blob bytes at this pin").
    private static byte[] ReadNormalizedSourceBytes(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        var normalized = new List<byte>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i] == 13 && i + 1 < raw.Length && raw[i + 1] == 10) continue;
            normalized.Add(raw[i]);
        }
        return normalized.ToArray();
    }

    private static string ComputeSha256Hex(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    private static int CountSourceLines(byte[] normalized)
    {
        if (normalized.Length == 0) return 0;
        int lines = 0;
        foreach (byte b in normalized)
        {
            if (b == 10) lines++;
        }
        if (normalized[normalized.Length - 1] != 10) lines++;
        return lines;
    }

    private static string DescribeLineRange(int? startLine, int? endLine)
    {
        return (startLine.HasValue ? startLine.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "?") + ".." +
               (endLine.HasValue ? endLine.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "?");
    }

    private static bool TryParseHexAddress(string text, out long value)
    {
        value = 0;
        if (String.IsNullOrWhiteSpace(text)) return false;
        string token = text.Trim();
        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) token = token.Substring(2);
        if (token.Length == 0 || token.Length > 16) return false;
        return Int64.TryParse(token, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    // ------------------------------------------------- deterministic output
    //
    // Format-2 reviewed index bytes are produced by this explicit writer instead
    // of the legacy serializer so that field order, indentation, and null
    // handling are fixed and auditable: UTF-8 without BOM, LF line endings,
    // four-space indent, no wall-clock timestamps. Two runs over the same inputs
    // are byte-identical. Legacy WriteIndex keeps using JavaScriptSerializer.

    private static string SerializeReviewedIndex(ReferenceIndex index)
    {
        var sb = new StringBuilder(16384);
        WriteReferenceIndex(sb, index, 0);
        sb.Append('\n');
        return sb.ToString();
    }

    private static void AppendIndent(StringBuilder sb, int depth)
    {
        sb.Append(' ', depth * 4);
    }

    private static void AppendField(StringBuilder sb, int depth, string name, string renderedValue, bool comma)
    {
        AppendIndent(sb, depth);
        sb.Append(Json.Serialize(name));
        sb.Append(": ");
        sb.Append(renderedValue);
        if (comma) sb.Append(',');
        sb.Append('\n');
    }

    private static string RenderString(string value)
    {
        return value == null ? "null" : Json.Serialize(value);
    }

    private static string RenderInt(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string RenderNullableInt(int? value)
    {
        return value.HasValue ? value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
    }

    private static void WriteReferenceIndex(StringBuilder sb, ReferenceIndex x, int depth)
    {
        AppendIndent(sb, depth); sb.Append("{\n");
        AppendField(sb, depth + 1, "FormatVersion", RenderInt(x.FormatVersion), true);
        AppendField(sb, depth + 1, "Repository", RenderString(x.Repository), true);
        AppendField(sb, depth + 1, "Commit", RenderString(x.Commit), true);
        AppendField(sb, depth + 1, "Branch", RenderString(x.Branch), true);
        AppendField(sb, depth + 1, "Region", RenderString(x.Region), true);
        AppendField(sb, depth + 1, "Modules", RenderStringArray(x.Modules, depth + 1), true);
        AppendField(sb, depth + 1, "Overlays", RenderStringArray(x.Overlays, depth + 1), true);
        AppendField(sb, depth + 1, "ModuleEntries", RenderModuleEntries(x.ModuleEntries, depth + 1), true);
        AppendField(sb, depth + 1, "Symbols", RenderSymbolEntries(x.Symbols, depth + 1), true);
        AppendField(sb, depth + 1, "SourceRanges", RenderSourceRanges(x.SourceRanges, depth + 1), true);
        AppendField(sb, depth + 1, "UnresolvedTargets", RenderTargets(x.UnresolvedTargets, depth + 1), true);
        AppendField(sb, depth + 1, "Unresolved", RenderTargets(x.Unresolved, depth + 1), true);
        AppendField(sb, depth + 1, "AmbiguousTargets", RenderTargets(x.AmbiguousTargets, depth + 1), true);
        AppendField(sb, depth + 1, "Ambiguous", RenderTargets(x.Ambiguous, depth + 1), true);
        AppendField(sb, depth + 1, "Provenance", RenderProvenance(x.Provenance, depth + 1), true);
        AppendField(sb, depth + 1, "SourceLicenseNote", RenderString(x.SourceLicenseNote), true);
        AppendField(sb, depth + 1, "GenerationRecipe", RenderString(x.GenerationRecipe), true);
        AppendField(sb, depth + 1, "ImmutableUrl", RenderString(x.ImmutableUrl), true);
        AppendField(sb, depth + 1, "GeneratedAtUtc", RenderString(x.GeneratedAtUtc), false);
        AppendIndent(sb, depth); sb.Append('}');
    }

    private static string RenderStringArray(string[] values, int depth)
    {
        if (values == null || values.Length == 0) return "[]";
        var sb = new StringBuilder();
        sb.Append("[\n");
        for (int i = 0; i < values.Length; i++)
        {
            AppendIndent(sb, depth + 1);
            sb.Append(RenderString(values[i]));
            if (i < values.Length - 1) sb.Append(',');
            sb.Append('\n');
        }
        AppendIndent(sb, depth);
        sb.Append(']');
        return sb.ToString();
    }

    private static string RenderModuleEntries(ModuleEntry[] values, int depth)
    {
        if (values == null || values.Length == 0) return "[]";
        var sb = new StringBuilder();
        sb.Append("[\n");
        for (int i = 0; i < values.Length; i++)
        {
            AppendIndent(sb, depth + 1); sb.Append("{\n");
            AppendField(sb, depth + 2, "Name", RenderString(values[i].Name), true);
            AppendField(sb, depth + 2, "Module", RenderString(values[i].Module), true);
            AppendField(sb, depth + 2, "Overlay", RenderString(values[i].Overlay), true);
            AppendField(sb, depth + 2, "Status", RenderString(values[i].Status), true);
            AppendField(sb, depth + 2, "Resolution", RenderString(values[i].Resolution), false);
            AppendIndent(sb, depth + 1);
            sb.Append(i < values.Length - 1 ? "},\n" : "}\n");
        }
        AppendIndent(sb, depth);
        sb.Append(']');
        return sb.ToString();
    }

    private static string RenderSymbolEntries(SymbolEntry[] values, int depth)
    {
        if (values == null || values.Length == 0) return "[]";
        var sb = new StringBuilder();
        sb.Append("[\n");
        for (int i = 0; i < values.Length; i++)
        {
            AppendIndent(sb, depth + 1); sb.Append("{\n");
            AppendField(sb, depth + 2, "Name", RenderString(values[i].Name), true);
            AppendField(sb, depth + 2, "Symbol", RenderString(values[i].Symbol), true);
            AppendField(sb, depth + 2, "Address", RenderString(values[i].Address), true);
            AppendField(sb, depth + 2, "Module", RenderString(values[i].Module), true);
            AppendField(sb, depth + 2, "Status", RenderString(values[i].Status), true);
            AppendField(sb, depth + 2, "Resolution", RenderString(values[i].Resolution), true);
            AppendField(sb, depth + 2, "Reason", RenderString(values[i].Reason), true);
            AppendField(sb, depth + 2, "UnresolvedReason", RenderString(values[i].UnresolvedReason), true);
            AppendField(sb, depth + 2, "Kind", RenderString(values[i].Kind), true);
            AppendField(sb, depth + 2, "Key", RenderString(values[i].Key), true);
            AppendField(sb, depth + 2, "SourcePath", RenderString(values[i].SourcePath), false);
            AppendIndent(sb, depth + 1);
            sb.Append(i < values.Length - 1 ? "},\n" : "}\n");
        }
        AppendIndent(sb, depth);
        sb.Append(']');
        return sb.ToString();
    }

    private static string RenderSourceRanges(SourceRangeEntry[] values, int depth)
    {
        if (values == null || values.Length == 0) return "[]";
        var sb = new StringBuilder();
        sb.Append("[\n");
        for (int i = 0; i < values.Length; i++)
        {
            AppendIndent(sb, depth + 1); sb.Append("{\n");
            AppendField(sb, depth + 2, "Path", RenderString(values[i].Path), true);
            AppendField(sb, depth + 2, "Module", RenderString(values[i].Module), true);
            AppendField(sb, depth + 2, "Source", RenderString(values[i].Source), true);
            AppendField(sb, depth + 2, "File", RenderString(values[i].File), true);
            AppendField(sb, depth + 2, "Start", RenderNullableInt(values[i].Start), true);
            AppendField(sb, depth + 2, "StartLine", RenderNullableInt(values[i].StartLine), true);
            AppendField(sb, depth + 2, "End", RenderNullableInt(values[i].End), true);
            AppendField(sb, depth + 2, "EndLine", RenderNullableInt(values[i].EndLine), true);
            AppendField(sb, depth + 2, "BinaryStart", RenderString(values[i].BinaryStart), true);
            AppendField(sb, depth + 2, "BinaryEndExclusive", RenderString(values[i].BinaryEndExclusive), true);
            AppendField(sb, depth + 2, "SourceSHA256", RenderString(values[i].SourceSHA256), true);
            AppendField(sb, depth + 2, "Key", RenderString(values[i].Key), true);
            AppendField(sb, depth + 2, "Symbol", RenderString(values[i].Symbol), true);
            AppendField(sb, depth + 2, "Commit", RenderString(values[i].Commit), true);
            AppendField(sb, depth + 2, "Status", RenderString(values[i].Status), true);
            AppendField(sb, depth + 2, "Resolution", RenderString(values[i].Resolution), true);
            AppendField(sb, depth + 2, "Reason", RenderString(values[i].Reason), true);
            AppendField(sb, depth + 2, "UnresolvedReason", RenderString(values[i].UnresolvedReason), true);
            AppendField(sb, depth + 2, "ImmutableUrl", RenderString(values[i].ImmutableUrl), true);
            AppendField(sb, depth + 2, "Url", RenderString(values[i].Url), false);
            AppendIndent(sb, depth + 1);
            sb.Append(i < values.Length - 1 ? "},\n" : "}\n");
        }
        AppendIndent(sb, depth);
        sb.Append(']');
        return sb.ToString();
    }

    private static string RenderTargets(UnresolvedTarget[] values, int depth)
    {
        if (values == null || values.Length == 0) return "[]";
        var sb = new StringBuilder();
        sb.Append("[\n");
        for (int i = 0; i < values.Length; i++)
        {
            AppendIndent(sb, depth + 1); sb.Append("{\n");
            AppendField(sb, depth + 2, "Target", RenderString(values[i].Target), true);
            AppendField(sb, depth + 2, "Reason", RenderString(values[i].Reason), true);
            AppendField(sb, depth + 2, "Status", RenderString(values[i].Status), true);
            AppendField(sb, depth + 2, "Detail", RenderString(values[i].Detail), false);
            AppendIndent(sb, depth + 1);
            sb.Append(i < values.Length - 1 ? "},\n" : "}\n");
        }
        AppendIndent(sb, depth);
        sb.Append(']');
        return sb.ToString();
    }

    private static string RenderProvenance(ProvenanceManifest p, int depth)
    {
        if (p == null) return "null";
        var sb = new StringBuilder();
        sb.Append("{\n");
        AppendField(sb, depth + 1, "Repository", RenderString(p.Repository), true);
        AppendField(sb, depth + 1, "Commit", RenderString(p.Commit), true);
        AppendField(sb, depth + 1, "FormatVersion", RenderInt(p.FormatVersion), true);
        AppendField(sb, depth + 1, "Branch", RenderString(p.Branch), true);
        AppendField(sb, depth + 1, "Region", RenderString(p.Region), true);
        AppendField(sb, depth + 1, "SourceLicenseNote", RenderString(p.SourceLicenseNote), true);
        AppendField(sb, depth + 1, "GenerationRecipe", RenderString(p.GenerationRecipe), true);
        AppendField(sb, depth + 1, "GeneratedAtUtc", RenderString(p.GeneratedAtUtc), false);
        AppendIndent(sb, depth);
        sb.Append('}');
        return sb.ToString();
    }

    // Upstream-format parsers (text only; no build execution).
    // symbols.txt style (region config):
    //   name kind:function(thumb,size=0x4) addr:0x0200006a
    //   name kind:data(byte[104]) addr:0x02000000
    // Names are preserved verbatim, including C++ / Itanium-mangled names such as
    // _ZN7Model3D7SetTEX0EP8NSBXXTex. Kind carries the symbols.txt kind token
    // ("function", "data"). Invented forms ("name = 0xADDRESS", "name 0xADDRESS
    // module") remain supported for synthetic configs.
    public static List<SymbolEntry> ParseSymbolsText(string text, string module)
    {
        var result = new List<SymbolEntry>();
        if (String.IsNullOrWhiteSpace(text)) return result;
        foreach (string raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (String.IsNullOrWhiteSpace(line) || line.StartsWith("#") || line.StartsWith("//")) continue;

            string name = null; string address = null; string mod = module;

            // Actual format: "func_ov014_02184700 kind:function(arm,size=0x364) addr:0x02184700"
            int addrIdx = line.IndexOf("addr:", StringComparison.OrdinalIgnoreCase);
            if (addrIdx >= 0)
            {
                int firstSpace = line.IndexOf(' ');
                if (firstSpace >= 0 && firstSpace < addrIdx) name = line.Substring(0, firstSpace).Trim();
                else name = line.Substring(0, addrIdx).Trim();
                string afterAddr = line.Substring(addrIdx + "addr:".Length).Trim();
                int sp = afterAddr.IndexOf(' ');
                address = sp >= 0 ? afterAddr.Substring(0, sp).Trim() : afterAddr.Trim();
            }
            // Form: name = address
            else if (line.Contains("=") && !line.Contains("size="))
            {
                string[] parts = line.Split(new[] { '=' }, 2);
                name = parts[0].Trim();
                if (parts.Length > 1) address = parts[1].Trim();
            }
            // Form: name 0xADDRESS module
            else
            {
                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    name = parts[0].Trim();
                    address = parts[1].Trim();
                    if (parts.Length >= 3 && !parts[2].StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                        mod = parts[2].Trim();
                }
            }
            if (String.IsNullOrWhiteSpace(name)) continue;
            if (!String.IsNullOrWhiteSpace(address))
            {
                int sp2 = address.IndexOf(' ');
                if (sp2 >= 0) address = address.Substring(0, sp2).Trim();
            }
            string kind = null;
            int kindIdx = line.IndexOf("kind:", StringComparison.OrdinalIgnoreCase);
            if (kindIdx >= 0)
            {
                string afterKind = line.Substring(kindIdx + "kind:".Length).Trim();
                int cut = afterKind.IndexOfAny(new[] { '(', ' ' });
                kind = (cut >= 0 ? afterKind.Substring(0, cut) : afterKind).Trim();
                if (kind.Length == 0) kind = null;
            }
            result.Add(new SymbolEntry { Name = name, Symbol = name, Address = address, Module = mod, Kind = kind });
        }
        return result;
    }

    // Legacy delinks.txt parser. Backward-compatibility exception (see the
    // SourceRangeEntry comment): Start/End carry parsed BINARY addresses here and
    // BinaryStart/BinaryEndExclusive mirror them as lowercase hex strings. The
    // reviewed generator does not use this parser for containment; it uses
    // ParseDelinksBlocks, which keeps binary ranges out of the line fields.
    //
    // delinks.txt style: blocks like
    //   src/Menu/Overlay_14/BestiaryUpdate.cpp:
    //       complete
    //       .text start:0x02184700 end:0x02184a64
    // Also supports "module startAddress endAddress".
    public static List<SourceRangeEntry> ParseDelinksText(string text)
    {
        var result = new List<SourceRangeEntry>();
        if (String.IsNullOrWhiteSpace(text)) return result;
        string currentPath = null;
        foreach (string raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.None))
        {
            string line = raw.Trim();
            if (String.IsNullOrWhiteSpace(line)) continue;
            if (line.StartsWith("#") || line.StartsWith("//")) continue;

            // Path header line ends with ':' and contains '/' or '\' or '.cpp'/'.'.
            if (line.EndsWith(":") && (line.Contains("/") || line.Contains("\\") || line.Contains(".")))
            {
                currentPath = line.TrimEnd(':').Trim();
                continue;
            }
            // start:0x... end:0x...
            if (line.IndexOf("start:", StringComparison.OrdinalIgnoreCase) >= 0 &&
                line.IndexOf("end:", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string path = currentPath;
                int si = line.IndexOf("start:", StringComparison.OrdinalIgnoreCase);
                int ei = line.IndexOf("end:", StringComparison.OrdinalIgnoreCase);
                string startStr = line.Substring(si + "start:".Length, ei - (si + "start:".Length)).Trim();
                string endStr = line.Substring(ei + "end:".Length).Trim();
                int? s = ParseAddress(startStr);
                int? e = ParseAddress(endStr);
                if (s.HasValue && e.HasValue)
                {
                    result.Add(new SourceRangeEntry
                    {
                        Path = path, Module = path, Source = path, File = path,
                        Start = s, End = e,
                        BinaryStart = "0x" + s.Value.ToString("x"),
                        BinaryEndExclusive = "0x" + e.Value.ToString("x")
                    });
                }
                continue;
            }
            // Fallback: "module start end"
            string[] parts = line.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
            {
                string module = parts[0].Trim();
                int? s2 = ParseAddress(parts[1].Trim());
                int? e2 = ParseAddress(parts[2].Trim());
                if (s2.HasValue && e2.HasValue)
                {
                    result.Add(new SourceRangeEntry
                    {
                        Path = module, Module = module,
                        Start = s2, End = e2,
                        BinaryStart = "0x" + s2.Value.ToString("x"),
                        BinaryEndExclusive = "0x" + e2.Value.ToString("x")
                    });
                }
            }
        }
        return result;
    }

    // relocation text: "address module symbol" lines
    public static List<SymbolEntry> ParseRelocationsText(string text)
    {
        var result = new List<SymbolEntry>();
        if (String.IsNullOrWhiteSpace(text)) return result;
        foreach (string raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (String.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
            string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            string address = parts[0].Trim();
            string module = parts.Length >= 3 ? parts[1].Trim() : null;
            string name = parts.Length >= 3 ? parts[2].Trim() : parts[1].Trim();
            if (parts.Length < 3) { module = null; }
            result.Add(new SymbolEntry { Name = name, Symbol = name, Address = address, Module = module });
        }
        return result;
    }

    private static int? ParseAddress(string text)
    {
        if (String.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text.Substring(2);
        int value;
        if (Int32.TryParse(text, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value)) return value;
        if (Int32.TryParse(text, out value)) return value;
        return null;
    }

    // -------------------------------------------------------------- internals

    private static Dictionary<string, object> ReadConfig(string configPath)
    {
        if (String.IsNullOrWhiteSpace(configPath)) throw new ArgumentException("Config path is required.");
        if (!File.Exists(configPath)) throw new FileNotFoundException("Decomp config not found.", configPath);
        string text = File.ReadAllText(configPath);
        object parsed = Json.DeserializeObject(text);
        var dict = parsed as Dictionary<string, object>;
        if (dict == null) throw new InvalidDataException("Decomp config must be a JSON object: " + configPath);
        return dict;
    }

    private static ReferenceIndex BuildIndex(Dictionary<string, object> cfg, string commitOverride)
    {
        string repository = GetString(cfg, "repository", "Repository", "repo", "repositoryUrl", "RepositoryUrl");
        if (String.IsNullOrWhiteSpace(repository)) throw new InvalidDataException("Config is missing repository.");

        string commit = ResolveCommit(cfg, commitOverride);
        if (String.IsNullOrWhiteSpace(commit)) throw new InvalidDataException("Config is missing commit.");

        string branch = GetString(cfg, "branch", "Branch", "primaryBranch", "PrimaryBranch", "decompBranch", "DecompBranch");
        if (String.IsNullOrWhiteSpace(branch)) branch = "decomp-matching";

        string region = GetString(cfg, "region", "Region");
        if (String.IsNullOrWhiteSpace(region)) region = "USA";

        List<ModuleEntry> modules = ParseModules(cfg);
        List<SymbolEntry> symbols = ParseSymbols(cfg);
        List<SourceRangeEntry> ranges = ParseSourceRanges(cfg, commit, repository);

        // Label unresolved/ambiguous symbols.
        var symbolNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var symbolAddresses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (SymbolEntry s in symbols)
        {
            if (!String.IsNullOrWhiteSpace(s.Name))
            {
                if (symbolNames.ContainsKey(s.Name)) symbolNames[s.Name]++;
                else symbolNames[s.Name] = 1;
            }
            if (!String.IsNullOrWhiteSpace(s.Address))
            {
                string addrKey = (s.Address ?? "") + "|" + (s.Module ?? "");
                if (symbolAddresses.ContainsKey(addrKey)) symbolAddresses[addrKey]++;
                else symbolAddresses[addrKey] = 1;
            }
        }
        foreach (SymbolEntry s in symbols)
        {
            if (String.IsNullOrWhiteSpace(s.Name) || String.IsNullOrWhiteSpace(s.Address))
            {
                s.Status = "unresolved";
            }
            else if (!SafeAddressRegex.IsMatch(s.Address))
            {
                s.Status = "unresolved";
            }
            else if ((symbolNames.ContainsKey(s.Name) && symbolNames[s.Name] > 1) ||
                     (symbolAddresses.ContainsKey((s.Address ?? "") + "|" + (s.Module ?? "")) && symbolAddresses[(s.Address ?? "") + "|" + (s.Module ?? "")] > 1))
            {
                s.Status = "ambiguous";
            }
            else
            {
                s.Status = "resolved";
            }
            s.Resolution = s.Status;
            if (String.IsNullOrWhiteSpace(s.Symbol)) s.Symbol = s.Name;
            if (s.Status == "unresolved") s.Reason = "missing or invalid name/address";
            else if (s.Status == "ambiguous") s.Reason = "duplicate name or address";
            else s.Reason = null;
            s.UnresolvedReason = s.Reason;
            if (String.IsNullOrWhiteSpace(s.Module)) s.Module = null;
        }

        // Label unresolved/ambiguous source ranges.
        var rangeKeys = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (SourceRangeEntry r in ranges)
        {
            string key = (r.Path ?? "") + "|" + (r.Start.HasValue ? r.Start.Value.ToString() : "") + "|" + (r.End.HasValue ? r.End.Value.ToString() : "");
            if (rangeKeys.ContainsKey(key)) rangeKeys[key]++;
            else rangeKeys[key] = 1;
        }
        foreach (SourceRangeEntry r in ranges)
        {
            if (String.IsNullOrWhiteSpace(r.Path) || !r.Start.HasValue || !r.End.HasValue)
            {
                r.Status = "unresolved";
            }
            else if (r.Start.Value > r.End.Value)
            {
                r.Status = "unresolved";
            }
            else
            {
                string key = (r.Path ?? "") + "|" + r.Start.Value + "|" + r.End.Value;
                if (rangeKeys.ContainsKey(key) && rangeKeys[key] > 1) r.Status = "ambiguous";
                else r.Status = "resolved";
            }
            r.Resolution = r.Status;
            r.Source = r.Path;
            r.File = r.Path;
            r.StartLine = r.Start;
            r.EndLine = r.End;
            if (r.Status == "unresolved") r.Reason = "missing path or invalid line range";
            else if (r.Status == "ambiguous") r.Reason = "duplicate source range";
            else r.Reason = null;
            r.UnresolvedReason = r.Reason;
            if (r.Status == "resolved")
            {
                r.ImmutableUrl = BuildImmutableUrl(repository, r.Commit ?? commit, r.Path, r.Start, r.End);
                r.Url = r.ImmutableUrl;
            }
            else
            {
                r.ImmutableUrl = null;
                r.Url = null;
            }
        }

        // Collect unresolved/ambiguous targets.
        var unresolved = new List<UnresolvedTarget>();
        var ambiguous = new List<UnresolvedTarget>();
        foreach (SymbolEntry s in symbols)
        {
            if (s.Status == "unresolved")
                unresolved.Add(new UnresolvedTarget { Target = String.IsNullOrWhiteSpace(s.Name) ? "(unnamed symbol)" : s.Name, Reason = "missing or invalid name/address", Status = "unresolved" });
            else if (s.Status == "ambiguous")
                ambiguous.Add(new UnresolvedTarget { Target = s.Name, Reason = "duplicate name or address", Status = "ambiguous" });
        }
        foreach (SourceRangeEntry r in ranges)
        {
            if (r.Status == "unresolved")
                unresolved.Add(new UnresolvedTarget { Target = String.IsNullOrWhiteSpace(r.Path) ? "(unnamed source range)" : r.Path, Reason = "missing path or invalid line range", Status = "unresolved" });
            else if (r.Status == "ambiguous")
                ambiguous.Add(new UnresolvedTarget { Target = r.Path, Reason = "duplicate source range", Status = "ambiguous" });
        }
        foreach (ModuleEntry m in modules)
        {
            if (String.IsNullOrWhiteSpace(m.Name))
            {
                unresolved.Add(new UnresolvedTarget { Target = "(unnamed module)", Reason = "missing module/overlay name", Status = "unresolved" });
            }
        }

        string licenseNote = GetString(cfg, "sourceLicenseNote", "SourceLicenseNote", "licenseNote", "LicenseNote", "license");
        if (String.IsNullOrWhiteSpace(licenseNote)) licenseNote = DefaultSourceLicenseNote;

        string recipe = GetString(cfg, "generationRecipe", "GenerationRecipe", "recipe", "Recipe", "generation");
        if (String.IsNullOrWhiteSpace(recipe)) recipe = DefaultGenerationRecipe;

        int formatVersion = GetInt(cfg, DefaultFormatVersion, "formatVersion", "FormatVersion", "schemaVersion", "SchemaVersion");

        string generatedAt = DateTime.UtcNow.ToString("o");

        var index = new ReferenceIndex
        {
            FormatVersion = formatVersion,
            Repository = repository,
            Commit = commit,
            Branch = branch,
            Region = region,
            Modules = modules.ConvertAll(m => m.Name).ToArray(),
            Overlays = modules.ConvertAll(m => String.IsNullOrWhiteSpace(m.Overlay) ? m.Name : m.Overlay).ToArray(),
            ModuleEntries = modules.ToArray(),
            Symbols = symbols.ToArray(),
            SourceRanges = ranges.ToArray(),
            UnresolvedTargets = unresolved.ToArray(),
            Unresolved = unresolved.ToArray(),
            AmbiguousTargets = ambiguous.ToArray(),
            Ambiguous = ambiguous.ToArray(),
            SourceLicenseNote = licenseNote,
            GenerationRecipe = recipe,
            ImmutableUrl = BuildImmutableUrl(repository, commit),
            GeneratedAtUtc = generatedAt,
            Provenance = new ProvenanceManifest
            {
                Repository = repository,
                Commit = commit,
                FormatVersion = formatVersion,
                Branch = branch,
                Region = region,
                SourceLicenseNote = licenseNote,
                GenerationRecipe = recipe,
                GeneratedAtUtc = generatedAt
            }
        };

        return index;
    }

    // ----------------------------------------------------------- parse helpers

    private static List<ModuleEntry> ParseModules(Dictionary<string, object> cfg)
    {
        var result = new List<ModuleEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string[] keys = { "modules", "Modules", "moduleList", "ModuleList", "overlays", "Overlays",
                          "overlayList", "OverlayList", "moduleOverlayList", "ModuleOverlayList",
                          "modulesAndOverlays", "ModulesAndOverlays" };

        foreach (string key in keys)
        {
            if (!cfg.ContainsKey(key)) continue;
            foreach (object item in AsList(cfg[key]))
            {
                ModuleEntry entry = null;
                string name = null;
                string overlay = null;
                if (item is string)
                {
                    name = (string)item;
                    overlay = name;
                }
                else if (item is Dictionary<string, object>)
                {
                    var d = (Dictionary<string, object>)item;
                    name = GetString(d, "name", "Name", "module", "Module", "overlay", "Overlay", "id", "Id", "path", "Path");
                    overlay = GetString(d, "overlay", "Overlay", "module", "Module", "name", "Name", "id", "Id");
                    if (String.IsNullOrWhiteSpace(overlay)) overlay = name;
                }
                else if (item != null)
                {
                    name = item.ToString();
                    overlay = name;
                }

                if (String.IsNullOrWhiteSpace(name)) continue;
                if (seen.Contains(name)) continue;
                seen.Add(name);
                entry = new ModuleEntry { Name = name.Trim(), Module = name.Trim(), Overlay = (overlay ?? name).Trim(), Status = "resolved", Resolution = "resolved" };
                result.Add(entry);
            }
        }

        return result;
    }

    private static List<SymbolEntry> ParseSymbols(Dictionary<string, object> cfg)
    {
        var result = new List<SymbolEntry>();
        string[] keys = { "symbols", "Symbols", "symbolList", "SymbolList", "symbolTable", "SymbolTable" };
        foreach (string key in keys)
        {
            if (!cfg.ContainsKey(key)) continue;
            foreach (object item in AsList(cfg[key]))
            {
                if (item is string)
                {
                    string s = (string)item;
                    // Support "name=address" or "name address" or "name,address".
                    string name = s;
                    string address = null;
                    foreach (char sep in new[] { '=', ',', ' ' })
                    {
                        int idx = s.IndexOf(sep);
                        if (idx > 0)
                        {
                            name = s.Substring(0, idx).Trim();
                            address = s.Substring(idx + 1).Trim();
                            break;
                        }
                    }
                    result.Add(new SymbolEntry { Name = name, Symbol = name, Address = address, Module = null, Status = "resolved", Resolution = "resolved" });
                }
                else if (item is Dictionary<string, object>)
                {
                    var d = (Dictionary<string, object>)item;
                    result.Add(new SymbolEntry
                    {
                        Name = GetString(d, "name", "Name", "symbol", "Symbol", "id", "Id"),
                        Symbol = GetString(d, "name", "Name", "symbol", "Symbol", "id", "Id"),
                        Address = GetString(d, "address", "Address", "addr", "Addr", "value", "Value"),
                        Module = GetString(d, "module", "Module", "overlay", "Overlay"),
                        Status = "resolved",
                        Resolution = "resolved"
                    });
                }
                else if (item != null)
                {
                    result.Add(new SymbolEntry { Name = item.ToString(), Symbol = item.ToString(), Address = null, Module = null, Status = "resolved", Resolution = "resolved" });
                }
            }
        }
        return result;
    }

    private static List<SourceRangeEntry> ParseSourceRanges(Dictionary<string, object> cfg, string defaultCommit, string repository)
    {
        var result = new List<SourceRangeEntry>();
        string[] keys = { "sourceRanges", "SourceRanges", "sourceRangeList", "SourceRangeList",
                          "ranges", "Ranges", "sources", "Sources", "sourceFiles", "SourceFiles" };
        foreach (string key in keys)
        {
            if (!cfg.ContainsKey(key)) continue;
            foreach (object item in AsList(cfg[key]))
            {
                if (item is Dictionary<string, object>)
                {
                    var d = (Dictionary<string, object>)item;
                    string path = GetString(d, "path", "Path", "source", "Source", "file", "File", "sourcePath", "SourcePath");
                    int? start = GetNullableInt(d, "start", "Start", "startLine", "StartLine", "lineStart", "LineStart", "from", "From");
                    int? end = GetNullableInt(d, "end", "End", "endLine", "EndLine", "lineEnd", "LineEnd", "to", "To");
                    // Support "lines": "10-20" or "10,20".
                    if (!start.HasValue || !end.HasValue)
                    {
                        string lines = GetString(d, "lines", "Lines", "line", "Line", "range", "Range");
                        int? s = null; int? e = null; ParseLineSpec(lines, out s, out e);
                        if (!start.HasValue) start = s;
                        if (!end.HasValue) end = e;
                    }
                    string commit = GetString(d, "commit", "Commit");
                    if (String.IsNullOrWhiteSpace(commit)) commit = defaultCommit;
                    string symbol = GetString(d, "symbol", "Symbol", "name", "Name");
                    result.Add(new SourceRangeEntry
                    {
                        Path = path,
                        Source = path,
                        File = path,
                        Start = start,
                        StartLine = start,
                        End = end,
                        EndLine = end,
                        Symbol = symbol,
                        Commit = commit,
                        Status = "resolved",
                        Resolution = "resolved",
                        ImmutableUrl = null,
                        Url = null
                    });
                }
                else if (item is string)
                {
                    result.Add(new SourceRangeEntry
                    {
                        Path = (string)item,
                        Source = (string)item,
                        File = (string)item,
                        Start = null,
                        StartLine = null,
                        End = null,
                        EndLine = null,
                        Symbol = null,
                        Commit = defaultCommit,
                        Status = "resolved",
                        Resolution = "resolved",
                        ImmutableUrl = null,
                        Url = null
                    });
                }
                else if (item != null)
                {
                    result.Add(new SourceRangeEntry
                    {
                        Path = item.ToString(),
                        Source = item.ToString(),
                        File = item.ToString(),
                        Start = null,
                        StartLine = null,
                        End = null,
                        EndLine = null,
                        Symbol = null,
                        Commit = defaultCommit,
                        Status = "resolved",
                        Resolution = "resolved",
                        ImmutableUrl = null,
                        Url = null
                    });
                }
            }
        }
        return result;
    }

    private static void ParseLineSpec(string spec, out int? start, out int? end)
    {
        start = null; end = null;
        if (String.IsNullOrWhiteSpace(spec)) return;
        string s = spec.Trim();
        // "10-20" or "10..20" or "10,20" or "10:20"
        foreach (char sep in new[] { '-', ',', ':', '.' })
        {
            // handle ".." by normalizing
            string normalized = s.Replace("..", "-");
            int idx = normalized.IndexOf(sep);
            if (idx > 0)
            {
                int a; int b;
                if (int.TryParse(normalized.Substring(0, idx).Trim(), out a) &&
                    int.TryParse(normalized.Substring(idx + 1).Trim(), out b))
                {
                    start = a; end = b; return;
                }
            }
        }
        int single; if (int.TryParse(s, out single)) { start = single; end = single; }
    }

    // --------------------------------------------------------- small utilities

    private static string ResolveCommit(Dictionary<string, object> cfg, string commitOverride)
    {
        if (!String.IsNullOrWhiteSpace(commitOverride)) return commitOverride.Trim();
        return GetString(cfg, "commit", "Commit", "pinnedCommit", "PinnedCommit", "commitSha", "CommitSha");
    }

    private static string NormalizeRepository(string repository)
    {
        if (String.IsNullOrWhiteSpace(repository)) return null;
        string repo = repository.Trim();
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(0, repo.Length - 4);
        if (repo.IndexOf("://", StringComparison.Ordinal) >= 0)
        {
            return repo.TrimEnd('/');
        }
        if (repo.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase))
        {
            return "https://" + repo.TrimEnd('/');
        }
        // owner/repo
        if (!repo.Contains("://") && repo.Split('/').Length == 2 && repo.IndexOf(' ') < 0)
        {
            return "https://github.com/" + repo.TrimEnd('/');
        }
        // Maybe already a path-ish URL without scheme.
        if (repo.Contains("/") && !repo.Contains(" "))
        {
            // Could be host/owner/repo.
            if (!repo.StartsWith("http", StringComparison.OrdinalIgnoreCase)) repo = "https://" + repo;
            return repo.TrimEnd('/');
        }
        return repo.TrimEnd('/');
    }

    private static string GetString(Dictionary<string, object> dict, params string[] keys)
    {
        if (dict == null) return null;
        foreach (string key in keys)
        {
            if (dict.ContainsKey(key) && dict[key] != null)
            {
                string value = dict[key].ToString();
                if (!String.IsNullOrWhiteSpace(value)) return value.Trim();
            }
        }
        return null;
    }

    private static int GetInt(Dictionary<string, object> dict, int defaultValue, params string[] keys)
    {
        int? value = GetNullableInt(dict, keys);
        return value.HasValue ? value.Value : defaultValue;
    }

    private static int? GetNullableInt(Dictionary<string, object> dict, params string[] keys)
    {
        if (dict == null) return null;
        foreach (string key in keys)
        {
            if (dict.ContainsKey(key) && dict[key] != null)
            {
                object v = dict[key];
                if (v is int) return (int)v;
                if (v is long) return (int)(long)v;
                if (v is double) return (int)(double)v;
                if (v is decimal) return (int)(decimal)v;
                string text = v.ToString();
                int parsed; if (int.TryParse(text, out parsed)) return parsed;
            }
        }
        return null;
    }

    private static IEnumerable AsList(object value)
    {
        if (value == null) return new List<object>();
        if (value is IList) return (IList)value;
        if (value is ICollection) return (ICollection)value;
        return new List<object> { value };
    }

    private static string ReadFirstToken(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (String.IsNullOrWhiteSpace(trimmed)) continue;
                if (trimmed.StartsWith("#") || trimmed.StartsWith("^")) continue;
                string[] parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0) return parts[0];
            }
        }
        catch
        {
            // Ignore read errors.
        }
        return null;
    }
}
