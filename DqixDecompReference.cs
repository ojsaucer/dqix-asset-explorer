using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Offline decomp reference importer (Wave 2, task I1).
//
// Imports a pinned decomp configuration (region, module/overlay list, symbols,
// source ranges) and emits a small redistributable reference index with
// provenance. It performs no network access and never executes build scripts or
// commands supplied by imported metadata. Checkouts are validated by reading
// commit identifiers only.
public static class DqixDecompReference
{
    public const int DefaultFormatVersion = 1;
    public const string DefaultSourceLicenseNote =
        "Reference metadata only. Decomp source code and large datasets are not bundled; redistribution rights must be reviewed before publishing source excerpts.";
    public const string DefaultGenerationRecipe =
        "Import pinned config (region, modules/overlays, symbols, source ranges) with commit override; label unresolved/ambiguous targets; build immutable commit-bound URLs; serialize small JSON index with provenance. No checkout build or network access.";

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
    }

    public sealed class SourceRangeEntry
    {
        public string Path;
        public string Module; // module/overlay identity
        public string Source; // alias for Path
        public string File; // alias for Path
        public int? Start;
        public int? StartLine; // alias for Start
        public int? End;
        public int? EndLine; // alias for End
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

    // Upstream-format parsers (text only; no build execution).
    // symbols.txt style: "name = 0xADDRESS" or "name 0xADDRESS module"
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
            result.Add(new SymbolEntry { Name = name, Symbol = name, Address = address, Module = mod });
        }
        return result;
    }

    // delinks.txt style: "module startAddress endAddress" or "module: start-end"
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
                    result.Add(new SourceRangeEntry { Path = path, Module = path, Start = s, End = e, Source = path, File = path });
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
                    result.Add(new SourceRangeEntry { Path = module, Module = module, Start = s2, End = e2 });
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
