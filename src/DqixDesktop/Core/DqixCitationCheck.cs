using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Read-only metadata cross-check between a stored research citation pin (a
// DqixResearchStore.CodeReference on a proposal, claim or relationship) and the
// reviewed offline decomp reference index (data/reference-index/reference-index.json,
// format 2, commit e40c44b). This is a citation check, never verification: it makes
// no claim of proof, upstream acceptance, binary equivalence or resource identity,
// it writes nothing, and it never marks research records stale.
public static class DqixCitationCheck
{
    public const long MaxIndexBytes = 16 * 1024 * 1024;
    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    static readonly string[] SummaryStatuses = { "Match", "AddressOnly", "SymbolMismatch", "Ambiguous", "UnresolvedEntry", "OutsideIndex", "ModuleNotIndexed", "RegionUnsupported", "RepositoryMismatch", "RevisionMismatch", "InvalidPin" };
    static readonly string[] SummaryLabels = { "match", "address-only", "symbol-mismatch", "ambiguous", "unresolved-entry", "outside-index", "module-not-indexed", "region-unsupported", "repository-mismatch", "revision-mismatch", "invalid-pin" };
    // Same owner/repository segment rule as DqixResearchStore.ValidateCodeReference.
    static readonly Regex RepositoryShape = new Regex("\\A[A-Za-z0-9][A-Za-z0-9_.-]{0,99}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\\z", RegexOptions.CultureInvariant);

    // Format-2 index shape. The public field names match the reviewed index JSON keys
    // exactly; JavaScriptSerializer ignores unknown members such as ModuleEntries,
    // Provenance or AmbiguousTargets.
    public sealed class CitationIndex
    {
        public int FormatVersion;
        public string Repository, Commit, Branch, Region;
        public string[] Modules, Overlays;
        public SymbolEntry[] Symbols;
        public RangeEntry[] SourceRanges;

        public sealed class SymbolEntry
        {
            public string Name, Symbol, Address, Module, Status, Resolution, Reason, UnresolvedReason, Kind, Key, SourcePath;
        }
        public sealed class RangeEntry
        {
            public string Path, Module, Source, File;
            public int StartLine, EndLine, Start, End;
            public string BinaryStart, BinaryEndExclusive, SourceSHA256, Key, Symbol, Commit, Status, Resolution, ImmutableUrl, Url;
        }

        // Reads only. Fails closed with a clear exception for a missing/empty/oversized
        // file, invalid JSON, a non-format-2 index, a malformed commit, or an index
        // that lists no modules. Individual unresolved entries are a status, not an error.
        public static CitationIndex Load(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A reference index path is required.");
            string full;
            try { full = Path.GetFullPath(path); }
            catch (Exception error) { throw new InvalidDataException("Reference index path is not a usable local path: " + error.Message); }
            if (!File.Exists(full)) throw new FileNotFoundException("Reference index not found: " + full + ".", full);
            long length = new FileInfo(full).Length;
            if (length == 0) throw new InvalidDataException("Reference index is empty: " + full + ".");
            if (length > MaxIndexBytes) throw new InvalidDataException("Reference index exceeds the 16 MB reader bound: " + full + ".");
            string json = File.ReadAllText(full, StrictUtf8);
            CitationIndex index;
            try { index = new JavaScriptSerializer { MaxJsonLength = (int)MaxIndexBytes }.Deserialize<CitationIndex>(json); }
            catch (Exception error) { throw new InvalidDataException("Reference index is not valid JSON: " + error.Message); }
            if (index == null) throw new InvalidDataException("Reference index root must be an object.");
            if (index.FormatVersion != 2) throw new InvalidDataException("Unsupported reference index format version " + index.FormatVersion.ToString(CultureInfo.InvariantCulture) + "; format 2 is required.");
            if (String.IsNullOrWhiteSpace(index.Repository)) throw new InvalidDataException("Reference index Repository is required.");
            if (String.IsNullOrWhiteSpace(index.Region)) throw new InvalidDataException("Reference index Region is required.");
            if (index.Commit == null || !Regex.IsMatch(index.Commit, "\\A[0-9a-fA-F]{40}\\z")) throw new InvalidDataException("Reference index Commit must be a full 40-hex revision.");
            if (index.Modules == null || index.Modules.Length == 0) throw new InvalidDataException("Reference index lists no indexed modules.");
            if (index.Symbols == null) index.Symbols = new SymbolEntry[0];
            if (index.SourceRanges == null) index.SourceRanges = new RangeEntry[0];
            if (index.Overlays == null) index.Overlays = new string[0];
            return index;
        }
    }

    public sealed class CitationResult
    {
        public string RecordType, RecordId, Author, Status, Reason, Module, Address, Symbol, SourcePath, ImmutableUrl;
    }

    // Exact-only citation check. No fuzzy matching and no demangle: repository identity
    // is normalized and compared case-insensitively, module, region and symbol use ordinal
    // equality, commit and address hex use case-insensitive equality.
    public static CitationResult CheckPin(CitationIndex index, DqixResearchStore.CodeReference pin)
    {
        if (index == null) throw new ArgumentNullException("index");
        var result = new CitationResult();
        try { DqixResearchStore.ValidateCodeReference(pin); }
        catch (Exception error) { result.Status = "InvalidPin"; result.Reason = error.Message; return result; }
        string indexRepository = NormalizeRepository(index.Repository);
        if (indexRepository == null)
        {
            result.Status = "RepositoryMismatch";
            result.Reason = "Pin repository " + pin.repository + " cannot be compared to owner/repository because the reviewed index repository " + Show(index.Repository) + " is not a valid owner/repository; expected an HTTPS GitHub URL (https://github.com/<owner>/<repository>) or a bare <owner>/<repository>.";
            return result;
        }
        if (!String.Equals(pin.repository, indexRepository, StringComparison.OrdinalIgnoreCase))
        {
            result.Status = "RepositoryMismatch";
            result.Reason = "Pin repository " + pin.repository + " is not the reviewed index repository " + index.Repository + ".";
            return result;
        }
        if (!String.Equals(pin.commit, index.Commit, StringComparison.OrdinalIgnoreCase))
        {
            result.Status = "RevisionMismatch";
            result.Reason = "Pin commit " + pin.commit + " is not the reviewed index commit " + index.Commit + ".";
            return result;
        }
        if (!String.Equals(pin.region, index.Region, StringComparison.Ordinal))
        {
            result.Status = "RegionUnsupported";
            result.Reason = "Pin region " + pin.region + " is not covered by the reviewed index; the reviewed index region is " + index.Region + ".";
            return result;
        }
        bool moduleIndexed = false;
        foreach (string module in index.Modules) if (String.Equals(module, pin.module, StringComparison.Ordinal)) moduleIndexed = true;
        if (!moduleIndexed)
        {
            result.Status = "ModuleNotIndexed";
            result.Reason = "Pin module " + pin.module + " is not covered by the reviewed index; indexed modules: " + String.Join(", ", index.Modules) + ".";
            return result;
        }
        var candidates = new List<CitationIndex.SymbolEntry>();
        foreach (var entry in index.Symbols)
            if (entry != null && String.Equals(Trim(entry.Module), pin.module, StringComparison.Ordinal) && String.Equals(Trim(entry.Address), pin.address.Trim(), StringComparison.OrdinalIgnoreCase))
                candidates.Add(entry);
        if (candidates.Count == 0)
        {
            result.Status = "OutsideIndex";
            result.Reason = pin.module + " " + pin.address.Trim() + " is outside the reviewed manifest coverage; the reviewed index has no entry at this module and address.";
            return result;
        }
        if (candidates.Count > 1)
        {
            var names = new List<string>();
            foreach (var entry in candidates) names.Add(String.IsNullOrEmpty(entry.Symbol) ? "(unnamed entry)" : entry.Symbol);
            result.Status = "Ambiguous";
            result.Reason = "Multiple reviewed index entries match " + pin.module + " " + pin.address.Trim() + ": " + String.Join(", ", names.ToArray()) + ".";
            return result;
        }
        var candidate = candidates[0];
        if (!Resolved(candidate.Status) || !Resolved(candidate.Resolution))
        {
            result.Status = "UnresolvedEntry";
            string detail = !String.IsNullOrWhiteSpace(candidate.Reason) ? candidate.Reason : candidate.UnresolvedReason;
            result.Reason = "The reviewed index entry for " + Trim(candidate.Module) + " " + Trim(candidate.Address) + " is not resolved (status " + Show(candidate.Status) + ", resolution " + Show(candidate.Resolution) + ").";
            if (!String.IsNullOrWhiteSpace(detail)) result.Reason += " " + detail;
            return result;
        }
        if (String.IsNullOrWhiteSpace(pin.symbol))
        {
            result.Status = "AddressOnly";
            Fill(result, index, candidate);
            result.Reason = "The pin asserts no symbol; the reviewed index names this address " + Show(candidate.Symbol) + ". An address-only pin is not a match.";
            return result;
        }
        if (!String.Equals(pin.symbol, candidate.Symbol, StringComparison.Ordinal))
        {
            result.Status = "SymbolMismatch";
            result.Reason = "Pin symbol " + pin.symbol + " is not the reviewed index symbol " + Show(candidate.Symbol) + " at " + Trim(candidate.Module) + " " + Trim(candidate.Address) + ".";
            return result;
        }
        result.Status = "Match";
        Fill(result, index, candidate);
        result.Reason = "The pin matches the reviewed index entry " + candidate.Module + " " + candidate.Address + " " + candidate.Symbol + " exactly.";
        return result;
    }

    // Deterministic order: proposals by id (ordinal), then claims, then relationships.
    public static List<CitationResult> CheckStore(CitationIndex index, DqixResearchStore store)
    {
        if (index == null) throw new ArgumentNullException("index");
        if (store == null) throw new ArgumentNullException("store");
        var results = new List<CitationResult>();
        var proposals = new List<DqixResearchStore.FieldProposal>();
        if (store.proposals != null) foreach (var record in store.proposals) if (record != null) proposals.Add(record);
        proposals.Sort(delegate(DqixResearchStore.FieldProposal left, DqixResearchStore.FieldProposal right) { return StringComparer.Ordinal.Compare(Key(left.id), Key(right.id)); });
        foreach (var record in proposals)
        {
            var result = CheckPin(index, record.codeReference);
            result.RecordType = "proposal";
            result.RecordId = record.id;
            result.Author = record.author;
            results.Add(result);
        }
        var claims = new List<DqixResearchStore.Claim>();
        if (store.claims != null) foreach (var record in store.claims) if (record != null) claims.Add(record);
        claims.Sort(delegate(DqixResearchStore.Claim left, DqixResearchStore.Claim right) { return StringComparer.Ordinal.Compare(Key(left.id), Key(right.id)); });
        foreach (var record in claims)
        {
            var result = CheckPin(index, record.sourcePin);
            result.RecordType = "claim";
            result.RecordId = record.id;
            result.Author = record.author;
            results.Add(result);
        }
        var relationships = new List<DqixResearchStore.Relationship>();
        if (store.relationships != null) foreach (var record in store.relationships) if (record != null) relationships.Add(record);
        relationships.Sort(delegate(DqixResearchStore.Relationship left, DqixResearchStore.Relationship right) { return StringComparer.Ordinal.Compare(Key(left.id), Key(right.id)); });
        foreach (var record in relationships)
        {
            var result = CheckPin(index, record.sourcePin);
            result.RecordType = "relationship";
            result.RecordId = record.id;
            result.Author = String.Empty;
            results.Add(result);
        }
        return results;
    }

    // Deterministic, wall-clock free count summary with lowercase status labels.
    public static string Summarize(IEnumerable<CitationResult> results)
    {
        if (results == null) throw new ArgumentNullException("results");
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (var result in results)
        {
            if (result == null) continue;
            total++;
            string status = result.Status ?? "";
            int count;
            counts.TryGetValue(status, out count);
            counts[status] = count + 1;
        }
        var parts = new List<string>();
        for (int i = 0; i < SummaryStatuses.Length; i++)
        {
            int count;
            if (counts.TryGetValue(SummaryStatuses[i], out count) && count > 0) parts.Add(count.ToString(CultureInfo.InvariantCulture) + " " + SummaryLabels[i]);
        }
        return total.ToString(CultureInfo.InvariantCulture) + " citations: " + (parts.Count == 0 ? "none" : String.Join(", ", parts.ToArray()));
    }

    static void Fill(CitationResult result, CitationIndex index, CitationIndex.SymbolEntry candidate)
    {
        result.Module = candidate.Module;
        result.Address = candidate.Address;
        result.Symbol = candidate.Symbol;
        result.SourcePath = candidate.SourcePath;
        result.ImmutableUrl = null;
        foreach (var range in index.SourceRanges)
        {
            if (range == null || !Resolved(range.Status) || String.IsNullOrEmpty(range.ImmutableUrl) || String.IsNullOrEmpty(range.Symbol)) continue;
            if (String.Equals(Trim(range.Module), Trim(candidate.Module), StringComparison.Ordinal) && String.Equals(Trim(range.Symbol), Trim(candidate.Symbol), StringComparison.Ordinal))
            {
                result.ImmutableUrl = range.ImmutableUrl;
                return;
            }
        }
    }
    // Accepts exactly https://github.com/<owner>/<repository> (case-insensitive scheme/host,
    // optional trailing slash and .git on the repository segment) or a bare
    // <owner>/<repository>. Other schemes/hosts, query/fragment, extra path segments, empty
    // segments and invalid characters fail closed with null.
    static string NormalizeRepository(string value)
    {
        if (value == null) return null;
        string candidate = value;
        const string github = "https://github.com/";
        if (candidate.StartsWith(github, StringComparison.OrdinalIgnoreCase))
        {
            candidate = candidate.Substring(github.Length);
            if (candidate.IndexOf('?') >= 0 || candidate.IndexOf('#') >= 0) return null;
            if (candidate.EndsWith("/", StringComparison.Ordinal)) candidate = candidate.Substring(0, candidate.Length - 1);
            if (candidate.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) candidate = candidate.Substring(0, candidate.Length - 4);
        }
        return RepositoryShape.IsMatch(candidate) ? candidate : null;
    }
    static bool Resolved(string value) { return !String.IsNullOrEmpty(value) && String.Equals(value.Trim(), "resolved", StringComparison.OrdinalIgnoreCase); }
    static string Trim(string value) { return value == null ? null : value.Trim(); }
    static string Show(string value) { return String.IsNullOrEmpty(value) ? "(none)" : value; }
    static string Key(string id) { return id ?? ""; }
}
