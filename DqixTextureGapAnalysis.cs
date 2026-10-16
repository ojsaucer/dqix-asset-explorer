using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

// Read-only target accounting. A represented target is not a certification of all usages.
public static class DqixTextureGapAnalysis
{
    public sealed class Target
    {
        public string Id, Kind, Name = "", NameBytes = "", ContentHash, Need = "";
        public int Offset, Length, Width, Height, Index = -1, Block = -1, Frame = -1, Part = -1;
        public bool RawInspection;
    }
    public sealed class Inspection
    {
        public string Family, Disposition;
        public List<Target> Targets = new List<Target>();
    }
    sealed class ManifestRow
    {
        public Dictionary<string, string> Row;
        public Dictionary<string, object> Metadata;
        public bool Occurrence;
        public int Number;
    }
    sealed class LedgerIdentity
    {
        public string Key, Source, Parent, Hash, Path, Chain, Aliases;
        public bool Native;
    }
    static IEnumerable<string> AliasNames(LedgerIdentity identity)
    {
        yield return identity.Source;
        var names = Json.Deserialize<string[]>(identity.Aliases);
        if (names != null) foreach (string name in names) yield return name;
    }
    static IEnumerable<LedgerIdentity> Ancestors(LedgerIdentity leaf, Dictionary<string, LedgerIdentity> identities)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (leaf.Parent != "")
        {
            Check(seen.Count < 16 && seen.Add(leaf.Source), "Ancestry binding exceeds bound or cycles.");
            LedgerIdentity parent;
            Check(identities.TryGetValue(leaf.Parent, out parent), "Ancestry binding parent is absent from ledger.");
            yield return parent; leaf = parent;
        }
    }
    static string CheckedHash(string workspace, string path, Dictionary<string, string> hashes)
    {
        string full = SafePath(workspace, path), hash;
        if (!hashes.TryGetValue(full, out hash)) hashes.Add(full, hash = FileHash(full));
        return hash;
    }
    static string BindAncestor(string workspace, ManifestRow row, LedgerIdentity leaf,
        Dictionary<string, LedgerIdentity> identities, Dictionary<string, int> descendantHashes,
        DqixCoverage.VerifiedLeafResolver resolver, Dictionary<string, string> hashes, Dictionary<string, string> proofs)
    {
        var ancestors = Ancestors(leaf, identities).ToList();
        var logical = ancestors.Where(a => AliasNames(a).Contains(Get(row.Row, "Source"), StringComparer.Ordinal)).ToList();
        Check(logical.Count == 1, "Observed source does not uniquely identify a verified ancestor context.");
        string decoded = Meta(row.Metadata, "DecodedRelativePath");
        Check(SameHash(CheckedHash(workspace, decoded, hashes), leaf.Hash), "DecodedRelativePath bytes differ from native ledger leaf.");
        int count;
        bool unique = descendantHashes.TryGetValue(logical[0].Source + "\0" + leaf.Hash, out count) && count == 1;
        string pinnedPath = leaf.Path == "" ? "" : Path.GetFullPath(Path.IsPathRooted(leaf.Path) ? leaf.Path : Path.Combine(workspace, leaf.Path));
        string decodedPath = SafePath(workspace, decoded);
        Check(unique || String.Equals(pinnedPath, decodedPath, StringComparison.OrdinalIgnoreCase),
            "Ancestor contains duplicate native leaf hashes; decoded path does not uniquely select the indexed context.");
        string referencedHash = CheckedHash(workspace, Get(row.Row, "SourcePath"), hashes);
        Check(SameHash(Get(row.Row, "SourceSHA256"), referencedHash) &&
            SameHash(Meta(row.Metadata, "SourceSHA256"), referencedHash),
            "Referenced source file hash differs from declared source SHA256.");
        Check(ancestors.Any(a => SameHash(a.Hash, referencedHash)),
            "Referenced source bytes do not match any pinned ancestor.");
        string proof;
        if (proofs.TryGetValue(leaf.Key, out proof)) return proof;
        var verified = resolver.Resolve(leaf.Key, leaf.Hash, leaf.Chain);
        Check(SameHash(verified.LeafSHA256, leaf.Hash) && verified.IndexChain == leaf.Chain,
            "Independent ancestor-to-native-leaf index proof differs from ledger.");
        proofs.Add(leaf.Key, verified.Proof);
        return verified.Proof;
    }
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
    static string Get(Dictionary<string, string> r, string k)
    {
        string v; return r.TryGetValue(k, out v) ? v : "";
    }
    static string Meta(Dictionary<string, object> r, string k)
    {
        object v; return r != null && r.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
    }
    static bool IntMeta(Dictionary<string, object> m, string k, int n)
    {
        int value; return Int32.TryParse(Meta(m, k), out value) && value == n;
    }
    static string Hash(byte[] b) { return DqixAssetContainers.Hash(b); }
    static string TextHash(string s) { return Hash(Encoding.UTF8.GetBytes(s)); }
    static string FileHash(string p) { return Hash(File.ReadAllBytes(p)); }
    static void Check(bool ok, string text) { if (!ok) throw new InvalidDataException(text); }
    static int U16(byte[] b, int p)
    {
        Check(p >= 0 && p <= b.Length - 2, "Truncated Nitro header.");
        return b[p] | b[p + 1] << 8;
    }
    static int U32(byte[] b, int p)
    {
        Check(p >= 0 && p <= b.Length - 4, "Truncated Nitro field.");
        uint n = BitConverter.ToUInt32(b, p);
        Check(n <= Int32.MaxValue, "Excessive Nitro offset."); return (int)n;
    }
    static void NitroHeader(byte[] b)
    {
        Check(b.Length >= 16 && U16(b, 4) == 0xfeff, "Unsupported Nitro byte order/header.");
        Check(U32(b, 8) == b.Length, "Nitro length mismatch.");
        int h = U16(b, 12), n = U16(b, 14);
        Check(h >= 16 && n > 0 && n <= 64 && h <= b.Length - n * 4, "Invalid Nitro block table.");
        var ranges = new List<int[]>();
        for (int i = 0; i < n; i++)
        {
            int p = U32(b, h + i * 4), size = U32(b, p + 4);
            Check(p >= h + n * 4 && size >= 8 && p <= b.Length - size, "Invalid Nitro block bounds.");
            Check(!ranges.Any(r => p < r[1] && r[0] < p + size), "Overlapping Nitro blocks.");
            ranges.Add(new int[] { p, p + size });
        }
    }
    public static Inspection Inspect(string path, byte[] bytes, string family)
    {
        return Inspect(path, bytes, family, false);
    }
    public static Inspection Inspect(string path, byte[] bytes, string family, bool inspectRawNitroNames)
    {
        var result = new Inspection { Family = family, Disposition = "native-pixel-bearing" };
        if (family == "BTX0" || family == "BMD0")
        {
            Check(DqixAssetContainers.Signature(bytes) == family, "Header differs from ledger family.");
            NitroHeader(bytes);
            Check(FileHash(path) == Hash(bytes), "Native file changed before Nitro reader.");
            DqixTextureEvidence.Resource resource;
            bool rawInspection = false;
            try { resource = DqixTextureEvidence.Read(path); }
            catch (InvalidDataException ex)
            {
                if (!inspectRawNitroNames || (ex.Message != "Non-ASCII Nitro name needs review." &&
                    ex.Message != "Nonzero fixed-width Nitro name padding needs raw-name binding review.")) throw;
                resource = DqixTextureEvidence.ReadRawNamesForInspection(path);
                rawInspection = true;
            }
            Check(FileHash(path) == Hash(bytes), "Native file changed during Nitro reader.");
            foreach (var t in resource.Textures)
                result.Targets.Add(new Target {
                    Id = "tex0:" + t.BlockOffset + ":" + t.EntryIndex, Kind = "nitro-texture",
                    Name = t.Name, NameBytes = Convert.ToBase64String(t.NameBytes),
                    RawInspection = rawInspection,
                    Index = t.EntryIndex, Block = t.BlockOffset, Offset = t.DataOffset,
                    Length = t.Data.Length, Width = t.Width, Height = t.Height,
                    ContentHash = DqixTextureEvidence.ContentIdentity(t).ToLowerInvariant(),
                    Need = rawInspection ? "raw-name-inspection-only; exact-name/material/palette-binding-evidence-needed" :
                        t.Format == 7 ? "" : "palette-and-source-specific-material/pattern-binding-needed"
                });
            if (result.Targets.Count == 0)
                result.Disposition = family == "BMD0" ? "model-no-embedded-textures" : "no-native-texture-targets";
        }
        else if (family == "SPR")
        {
            var sprite = DqixGraphics.ReadSprite(bytes);
            for (int f = 0; f < sprite.Frames.Count; f++)
                for (int p = 0; p < sprite.Frames[f].Parts.Count; p++)
                {
                    var part = sprite.Frames[f].Parts[p];
                    using (var bitmap = DqixTextureEvidence.SpritePart(part.Width, part.Height, sprite.Bits, part.Pixels, sprite.Palette)) {}
                    result.Targets.Add(new Target {
                        Id = "spr:" + f + ":" + p, Kind = "sprite-part", Frame = f, Part = p,
                        Offset = part.PixelOffset, Length = part.Pixels.Length, Width = part.Width, Height = part.Height,
                        ContentHash = TextHash(sprite.Bits + "|" + part.Width + "|" + part.Height + "|" +
                            Hash(part.Pixels) + "|" + Hash(sprite.Palette.SelectMany(c => BitConverter.GetBytes(c)).ToArray())),
                        Need = sprite.Version == 4 && (part.Width > 128 || part.Height > 128) ?
                            "asset-specific-wide-v4-upload-layout-evidence-needed" : ""
                    });
                }
            if (result.Targets.Count == 0) result.Disposition = "sprite-no-pixel-parts";
        }
        else if (family == "OBG")
        {
            var obg = DqixObg.Read(bytes);
            for (int i = 0; i < obg.TileCount; i++)
            {
                byte[] pixels = new byte[32], palette = new byte[32];
                Array.Copy(bytes, 40 + i * 32, pixels, 0, 32);
                Array.Copy(bytes, 8, palette, 0, 32);
                result.Targets.Add(new Target {
                    Id = "obg-tile:" + i, Kind = "obg-tile", Index = i,
                    Offset = 40 + i * 32, Length = 32, Width = 8, Height = 8,
                    ContentHash = TextHash("OBG|4|8|8|" + Hash(pixels) + "|" + Hash(palette)),
                    Need = ""
                });
            }
        }
        else if (family == "CHAR" || family == "RGCN")
        {
            Check(DqixAssetContainers.Signature(bytes) == family, "Header differs from ledger family.");
            var tiles = family == "CHAR" ? DqixGraphics.ReadTiles(bytes) : DqixGraphics.ReadNcgr(bytes);
            // The collector exports native sheets, not arbitrary tile crops or inferred display grids.
            result.Targets.Add(new Target {
                Id = "native-sheet:" + tiles.PixelOffset, Kind = "native-tile-sheet", Offset = tiles.PixelOffset,
                Length = tiles.Pixels.Length, Width = tiles.Width * 8, Height = tiles.Height * 8,
                ContentHash = TextHash(tiles.Bits + "|" + tiles.Width + "|" + tiles.Height + "|" +
                    tiles.Linear + "|" + tiles.Mapping + "|" + Hash(tiles.Pixels)),
                Need = tiles.DisplayDimensions || tiles.VramTransfer ? "native-layout-and-palette-evidence-needed" :
                    "source-specific-palette/tile-bank-binding-needed"
            });
        }
        else throw new InvalidDataException("Unsupported native family.");
        return result;
    }
    // RFC4180, including embedded newlines and escaped quotes; malformed rows fail explicitly.
    static IEnumerable<string[]> CsvRecords(string path)
    {
        using (var reader = new StreamReader(path, Encoding.UTF8, true))
        {
            var fields = new List<string>(); var field = new StringBuilder();
            bool quoted = false, closed = false, started = false;
            int c;
            while ((c = reader.Read()) != -1)
            {
                char ch = (char)c; started = true;
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (reader.Peek() == '"') { reader.Read(); field.Append('"'); }
                        else { quoted = false; closed = true; }
                    }
                    else field.Append(ch);
                }
                else if (ch == ',' || ch == '\r' || ch == '\n')
                {
                    fields.Add(field.ToString()); field.Length = 0; closed = false;
                    if (ch != ',')
                    {
                        if (ch == '\r' && reader.Peek() == '\n') reader.Read();
                        yield return fields.ToArray(); fields.Clear(); started = false;
                    }
                }
                else if (ch == '"' && field.Length == 0 && !closed) quoted = true;
                else { Check(!closed && ch != '"', "Malformed CSV quoting: " + path); field.Append(ch); }
            }
            Check(!quoted, "Unterminated CSV field: " + path);
            if (started) { fields.Add(field.ToString()); yield return fields.ToArray(); }
        }
    }
    static IEnumerable<Dictionary<string, string>> ReadCsv(string path, params string[] required)
    {
        string[] header = null;
        foreach (var values in CsvRecords(path))
        {
            if (header == null)
            {
                header = values;
                Check(header.Distinct(StringComparer.Ordinal).Count() == header.Length, "Duplicate CSV columns: " + path);
                foreach (string k in required) Check(header.Contains(k), "Missing " + k + " column: " + path);
                continue;
            }
            Check(values.Length == header.Length, "CSV column count mismatch: " + path);
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < header.Length; i++) row.Add(header[i], values[i]);
            yield return row;
        }
        Check(header != null, "Empty CSV: " + path);
    }
    sealed class Report : IDisposable
    {
        StreamWriter csv, json;
        string[] columns;
        bool first = true;
        public Report(string directory, string name, params string[] names)
        {
            columns = names;
            csv = new StreamWriter(Path.Combine(directory, name + ".csv"), false, new UTF8Encoding(true));
            json = new StreamWriter(Path.Combine(directory, name + ".json"), false, new UTF8Encoding(false));
            csv.WriteLine(String.Join(",", names.Select(Quote))); json.Write("[\n");
        }
        static string Quote(string s) { return "\"" + s.Replace("\"", "\"\"") + "\""; }
        public void Add(params object[] values)
        {
            Check(values.Length == columns.Length, "Internal report schema mismatch.");
            var row = new Dictionary<string, object>();
            for (int i = 0; i < columns.Length; i++) row.Add(columns[i], values[i]);
            csv.WriteLine(String.Join(",", values.Select(v => Quote(Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""))));
            if (!first) json.Write(",\n"); first = false;
            json.Write(Json.Serialize(row));
        }
        public void Dispose() { csv.Dispose(); json.Write("\n]\n"); json.Dispose(); }
    }
    static string SafePath(string root, string value)
    {
        Check(!String.IsNullOrWhiteSpace(value), "unavailable-byte-blocker: empty ledger leaf path; no public coverage member resolver");
        string p = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(root, value));
        Check(p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase), "path-outside-workspace");
        Check(File.Exists(p), "unavailable-byte-blocker: ledger leaf path absent; no public coverage member resolver");
        for (string q = p; q != null && q.Length >= root.Length; q = Path.GetDirectoryName(q))
            Check((File.GetAttributes(q) & FileAttributes.ReparsePoint) == 0, "untrustworthy-reparse-point-path");
        Check(new FileInfo(p).Length <= 128L * 1024 * 1024, "leaf-exceeds-128MiB-bound");
        return p;
    }
    static bool SameHash(string a, string b)
    {
        return a.Length == 64 && b.Length == 64 && String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
    public static bool RawNameEquals(byte[] nativeNameBytes, string metadataBase64)
    {
        if (nativeNameBytes == null || nativeNameBytes.Length != 16 || String.IsNullOrEmpty(metadataBase64) ||
            metadataBase64.Length > 128) return false;
        try
        {
            byte[] observed = Convert.FromBase64String(metadataBase64);
            return observed.Length == 16 && nativeNameBytes.SequenceEqual(observed);
        }
        catch (FormatException) { return false; }
    }
    static bool MatchesLocation(ManifestRow row, Target t, string hash)
    {
        var m = row.Metadata;
        if (!SameHash(Meta(m, "DecodedSHA256"), hash) || Meta(m, "MappingBlocker") != "" ||
            Get(row.Row, "Kind") != t.Kind || !IntMeta(m, "PixelOffset", t.Offset) ||
            !IntMeta(m, "PixelLength", t.Length) || !IntMeta(m, "Width", t.Width) || !IntMeta(m, "Height", t.Height)) return false;
        if (t.Kind == "nitro-texture")
            return IntMeta(m, "TextureBlockOffset", t.Block) && IntMeta(m, "TextureEntryIndex", t.Index);
        if (t.Kind == "sprite-part") return IntMeta(m, "FrameIndex", t.Frame) && IntMeta(m, "PartIndex", t.Part);
        if (t.Kind == "obg-tile") return IntMeta(m, "TileIndex", t.Index) &&
            IntMeta(m, "PaletteOffset", 8) && IntMeta(m, "PaletteLength", 32);
        return true;
    }
    static bool MatchesName(ManifestRow row, Target target)
    {
        if (target.Kind != "nitro-texture") return true;
        string raw = Meta(row.Metadata, "TextureNameBytes");
        if (raw != "") return RawNameEquals(Convert.FromBase64String(target.NameBytes), raw);
        if (target.RawInspection) return false;
        // Legacy text equality is usable only because the unchanged bounded reader
        // already proved ASCII bytes followed by zero padding, never arbitrary names.
        return Get(row.Row, "SourceTexture") == target.Name;
    }
    public static void Run(string workspace, string ledgerPath, string manifests, string output)
    {
        Run(workspace, ledgerPath, manifests, output, false);
    }
    public static void Run(string workspace, string ledgerPath, string manifests, string output, bool inspectRawNitroNames)
    {
        workspace = Path.GetFullPath(workspace).TrimEnd('\\');
        output = Path.GetFullPath(output).TrimEnd('\\');
        Check(!Directory.Exists(output) && !File.Exists(output), "Output must be fresh.");
        Check(output.StartsWith(workspace + "\\", StringComparison.OrdinalIgnoreCase), "Output must be inside workspace.");
        Check(!output.StartsWith(Path.GetFullPath(manifests).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) &&
            !output.StartsWith(Path.GetDirectoryName(Path.GetFullPath(ledgerPath)) + "\\", StringComparison.OrdinalIgnoreCase) &&
            !output.StartsWith(Path.Combine(workspace, "UNPACKED") + "\\", StringComparison.OrdinalIgnoreCase), "Output overlaps protected inputs.");
        var inputs = new Dictionary<string, string>();
        foreach (string p in new string[] { ledgerPath, Path.Combine(manifests, "occurrences.csv"), Path.Combine(manifests, "candidates.csv"),
            Path.Combine(manifests, "assets.csv"), Path.Combine(manifests, "review.csv") }) inputs.Add(p, FileHash(p));
        Directory.CreateDirectory(output);
        var resolveKeys = new List<string>();
        var identities = new Dictionary<string, LedgerIdentity>(StringComparer.Ordinal);
        foreach (var r in ReadCsv(ledgerPath, "LedgerKey", "Path", "Header", "Format"))
        {
            string family = Get(r, "Format") == "SPR" ? "SPR" : Get(r, "Format") == "OBG" ? "OBG" : Get(r, "Header");
            bool native = new string[] { "BTX0", "BMD0", "CHAR", "RGCN", "SPR", "OBG" }.Contains(family);
            identities.Add(Get(r, "LedgerSource"), new LedgerIdentity { Key = Get(r, "LedgerKey"), Source = Get(r, "LedgerSource"),
                Parent = Get(r, "Ancestor"), Hash = Get(r, "SHA256"), Path = Get(r, "Path"),
                Chain = Get(r, "MemberIndexChain"), Aliases = Get(r, "SourceAliases"), Native = native });
            if (!native) continue;
            try { SafePath(workspace, Get(r, "Path")); }
            catch (InvalidDataException e) { if (e.Message.StartsWith("unavailable-byte-blocker:", StringComparison.Ordinal)) resolveKeys.Add(Get(r, "LedgerKey")); }
        }
        int resolvedLeaves = 0, resolutionErrors = 0;
        int materializedTargets = 0;
        var materializedStatuses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var bySource = new Dictionary<string, List<ManifestRow>>(StringComparer.Ordinal);
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var a in ReadCsv(Path.Combine(manifests, "assets.csv"), "AssetId", "Path"))
            assets[Get(a, "AssetId")] = Path.GetFullPath(Path.IsPathRooted(Get(a, "Path")) ?
                Get(a, "Path") : Path.Combine(manifests, Get(a, "Path")));
        var reviews = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var r in ReadCsv(Path.Combine(manifests, "review.csv"), "Source", "Reason"))
        {
            List<Dictionary<string, string>> rr;
            if (!reviews.TryGetValue(Get(r, "Source"), out rr)) reviews.Add(Get(r, "Source"), rr = new List<Dictionary<string, string>>());
            rr.Add(r);
        }
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unique = new Dictionary<string, HashSet<string>>();
        var familyCounts = new Dictionary<string, int[]>();
        var ranked = new List<object[]>();
        var dispositionCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unknownHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int errorsCount = 0, ledgerCount = 0, targetCount = 0, partialCount = 0, matchedRows = 0;
        int nameIdentityMismatches = 0;
        var assetExists = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var checkedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bindingResults = new Dictionary<string, bool>(StringComparer.Ordinal);
        var ancestryProofs = new Dictionary<string, string>(StringComparer.Ordinal);
        var occurrenceRows = new List<ManifestRow>();
        var matchedOccurrences = new HashSet<int>();
        Func<string, bool> existing = p => {
            bool found;
            if (!assetExists.TryGetValue(p, out found))
            {
                try { found = File.Exists(SafePath(workspace, p)); } catch { found = false; }
                assetExists[p] = found;
            }
            return found;
        };
        using (var errors = new Report(output, "errors", "Stage", "Source", "Path", "Row", "Error"))
        using (var resolutions = new Report(output, "leaf-resolutions", "LedgerKey", "Source", "Status", "BytePath", "Bytes", "RootPath", "RootLedgerSource", "RootSHA256", "IndexChain", "IndexProofSHA256", "LeafSHA256", "Proof", "Error"))
        using (var bindings = new Report(output, "identity-bindings", "LedgerKey", "LeafSource", "Manifest", "ManifestRow", "ObservedSource", "DecodedRelativePath", "Status", "Proof", "Error"))
        using (var unmatched = new Report(output, "unmatched-occurrences", "ManifestRow", "Source", "SourcePath", "SourceTexture", "Kind", "Palette", "OriginalId", "DecodedRelativePath", "DecodedSHA256", "Reason"))
        using (var recoveryTargets = new Report(output, "materialized-targets", "Source", "LedgerKey", "BytePath", "SHA256", "Family", "TargetId", "Name", "Width", "Height", "Status", "Occurrences", "Candidates", "DependencyNeeded", "SourceAliases", "ArchiveChain"))
        using (var resources = new Report(output, "resources", "LedgerKey", "Source", "SHA256", "Header", "Path", "Disposition", "Targets", "RepresentedTargets", "UnrepresentedTargets", "Partial", "Blocker", "SourceAliases", "ArchiveChain", "ProvenanceBindings"))
        using (var targets = new Report(output, "targets", "Rank", "LedgerKey", "Source", "LeafSHA256", "LeafPath", "Family", "TargetId", "Kind", "Name", "Width", "Height", "PixelOffset", "PixelLength", "PayloadIdentity", "Status", "Occurrences", "Candidates", "Blocker", "SourceAliases", "ArchiveChain", "ArchiveMemberMetadata", "ProvenanceBindings", "ReviewContext", "TextureNameBytes", "TextureBlockOffset", "TextureEntryIndex"))
        using (var matches = new Report(output, "matches", "LedgerKey", "Source", "TargetId", "Manifest", "ManifestRow", "ObservedSource", "SourceTexture", "Palette", "PaletteSource", "PaletteSHA256", "Layout", "Bindings", "ImagePath", "AssetId", "Language", "Evidence", "TextureNameBytes", "PaletteNameBytes"))
        {
            foreach (string name in new string[] { "occurrences", "candidates" })
            {
                int number = 1;
                foreach (var r in ReadCsv(Path.Combine(manifests, name + ".csv"), "Source", "Kind", "ReplacementMetadata"))
                {
                    number++;
                    var mr = new ManifestRow { Row = r, Occurrence = name == "occurrences", Number = number };
                    if (mr.Occurrence) occurrenceRows.Add(mr);
                    try {
                        if (Get(r, "ReplacementMetadata") != "")
                            mr.Metadata = Json.Deserialize<Dictionary<string, object>>(Get(r, "ReplacementMetadata"));
                    }
                    catch (Exception e) { errors.Add("manifest-metadata", Get(r, "Source"), name + ".csv", number, e.Message); errorsCount++; }
                    List<ManifestRow> rows;
                    if (!bySource.TryGetValue(Get(r, "Source"), out rows)) bySource.Add(Get(r, "Source"), rows = new List<ManifestRow>());
                    rows.Add(mr);
                }
            }
            var descendantHashes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var leaf in identities.Values.Where(i => i.Native))
                foreach (var ancestor in Ancestors(leaf, identities))
                {
                    string key = ancestor.Source + "\0" + leaf.Hash;
                    int count; descendantHashes.TryGetValue(key, out count); descendantHashes[key] = count + 1;
                    foreach (string alias in AliasNames(ancestor))
                    {
                        List<ManifestRow> rows;
                        if (bySource.TryGetValue(alias, out rows) &&
                            rows.Any(m => SameHash(Meta(m.Metadata, "DecodedSHA256"), leaf.Hash)))
                            resolveKeys.Add(leaf.Key);
                    }
                }
            var resolver = DqixCoverage.CreateVerifiedLeafResolver(workspace, ledgerPath, resolveKeys.Distinct().ToArray());
            foreach (var r in ReadCsv(ledgerPath, "LedgerKey", "Source", "SHA256", "Path", "Header", "Format", "SourceAliases", "ArchiveChain", "ProvenanceBindings"))
            {
                ledgerCount++;
                string source = Get(r, "Source"), hash = Get(r, "SHA256"), header = Get(r, "Header");
                string family = Get(r, "Format") == "SPR" ? "SPR" : Get(r, "Format") == "OBG" ? "OBG" : header;
                string disposition = "out-of-scope-usage/container-or-unknown", blocker = "";
                Inspection inspection = null;
                string leafPath = Get(r, "Path");
                bool materialized = false;
                int represented = 0, unrepresented = 0;
                var aliases = new HashSet<string>(StringComparer.Ordinal) { source, Get(r, "LedgerSource") };
                try
                {
                    var aliasArray = Json.Deserialize<string[]>(Get(r, "SourceAliases"));
                    if (aliasArray != null) foreach (string alias in aliasArray) aliases.Add(alias);
                    if (new string[] { "BTX0", "BMD0", "CHAR", "RGCN", "SPR", "OBG" }.Contains(family))
                    {
                        string path;
                        byte[] bytes;
                        try { path = SafePath(workspace, Get(r, "Path")); bytes = File.ReadAllBytes(path); }
                        catch (InvalidDataException e)
                        {
                            if (!e.Message.StartsWith("unavailable-byte-blocker:", StringComparison.Ordinal)) throw;
                            try
                            {
                                var leaf = resolver.Resolve(Get(r, "LedgerKey"), hash, Get(r, "MemberIndexChain"));
                                Check(SameHash(hash, leaf.LeafSHA256) && Get(r, "MemberIndexChain") == leaf.IndexChain,
                                    "Materialized leaf expected hash/index chain mismatch.");
                                bytes = leaf.Bytes;
                                string directory = Path.Combine(output, "materialized");
                                Directory.CreateDirectory(directory);
                                string extension = family == "BMD0" ? ".nsbmd" : family == "BTX0" ? ".nsbtx" : family == "SPR" ? ".spr" : ".bin";
                                path = Path.Combine(directory, TextHash(Get(r, "LedgerKey")) + extension);
                                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                    stream.Write(bytes, 0, bytes.Length);
                                Check(FileHash(path) == hash.ToLowerInvariant(), "Materialized byte-file hash mismatch.");
                                leafPath = path.Substring(workspace.Length + 1);
                                resolutions.Add(Get(r, "LedgerKey"), source, "verified-materialized", leafPath, bytes.Length,
                                    leaf.RootPath, leaf.RootLedgerSource, leaf.RootSHA256, leaf.IndexChain, leaf.IndexProofSHA256,
                                    leaf.LeafSHA256, leaf.Proof, "");
                                resolvedLeaves++;
                                materialized = true;
                            }
                            catch (Exception ex)
                            {
                                resolutions.Add(Get(r, "LedgerKey"), source, "resolution-blocked", "", 0, "", "", "",
                                    Get(r, "MemberIndexChain"), "", hash, "", ex.Message);
                                resolutionErrors++; throw;
                            }
                        }
                        Check(SameHash(hash, Hash(bytes)), "leaf-hash-mismatch: existing path is not the verified ledger leaf");
                        inspection = Inspect(path, bytes, family, inspectRawNitroNames);
                        disposition = inspection.Disposition;
                        if (!familyCounts.ContainsKey(family)) familyCounts.Add(family, new int[5]);
                        familyCounts[family][0]++;
                        var rows = new List<ManifestRow>();
                        var reviewRows = new List<Dictionary<string, string>>();
                        foreach (string alias in aliases) { List<ManifestRow> rr; if (bySource.TryGetValue(alias, out rr)) rows.AddRange(rr); }
                        LedgerIdentity leafIdentity = identities[Get(r, "LedgerSource")];
                        foreach (var ancestor in Ancestors(leafIdentity, identities))
                            foreach (string alias in AliasNames(ancestor))
                            {
                                List<ManifestRow> rr;
                                if (bySource.TryGetValue(alias, out rr))
                                    rows.AddRange(rr.Where(m => SameHash(Meta(m.Metadata, "DecodedSHA256"), hash)));
                            }
                        foreach (string alias in aliases) { List<Dictionary<string, string>> rr; if (reviews.TryGetValue(alias, out rr)) reviewRows.AddRange(rr); }
                        bool languageBlocked = reviewRows.Any(rr => Get(rr, "Detail") == "Non-English or uncertain text language." ||
                            Get(rr, "Reason") == "Non-English or uncertain text language.");
                        string reviewContext = Json.Serialize(reviewRows.Select(rr => new {
                            Source = Get(rr, "Source"), Reason = Get(rr, "Reason"), Detail = Get(rr, "Detail"),
                            Language = Get(rr, "Language"), SourceTexture = Get(rr, "SourceTexture")
                        }).ToArray());
                        foreach (var t in inspection.Targets)
                        {
                            targetCount++;
                            var mm = rows.Distinct().Where(m => MatchesLocation(m, t, hash)).ToList();
                            var good = new List<ManifestRow>();
                            int rejectedBindings = 0;
                            foreach (var m in mm)
                            {
                                if (!MatchesName(m, t))
                                {
                                    rejectedBindings++;
                                    nameIdentityMismatches++;
                                    bindings.Add(Get(r, "LedgerKey"), source, m.Occurrence ? "occurrences" : "candidates",
                                        m.Number, Get(m.Row, "Source"), Meta(m.Metadata, "DecodedRelativePath"), "identity-mismatch", "",
                                        "Native texture name identity differs: all 16 raw bytes must agree when TextureNameBytes is present; display text cannot override raw identity.");
                                    continue;
                                }
                                if (!aliases.Contains(Get(m.Row, "Source")))
                                {
                                    string key = Get(r, "LedgerKey") + "\0" + m.Occurrence + "\0" + m.Number;
                                    bool bound;
                                    if (!bindingResults.TryGetValue(key, out bound))
                                    {
                                        string proof = "", error = "";
                                        try { proof = BindAncestor(workspace, m, leafIdentity, identities, descendantHashes, resolver, checkedHashes, ancestryProofs); bound = true; }
                                        catch (Exception e) { bound = false; error = e.Message; }
                                        bindingResults.Add(key, bound);
                                        bindings.Add(Get(r, "LedgerKey"), source, m.Occurrence ? "occurrences" : "candidates",
                                            m.Number, Get(m.Row, "Source"), Meta(m.Metadata, "DecodedRelativePath"),
                                            bound ? "verified-ancestor-decoded-target" : "identity-mismatch", proof, error);
                                    }
                                    if (!bound) { rejectedBindings++; continue; }
                                }
                                string image = Get(m.Row, "ImagePath");
                                if (m.Occurrence)
                                {
                                    string assetPath;
                                    if (!assets.TryGetValue(Get(m.Row, "AssetId"), out assetPath)) continue;
                                    image = assetPath;
                                }
                                if (!existing(image)) continue;
                                good.Add(m);
                                if (m.Occurrence) matchedOccurrences.Add(m.Number);
                                matches.Add(Get(r, "LedgerKey"), source, t.Id, m.Occurrence ? "occurrences" : "candidates", m.Number,
                                    Get(m.Row, "Source"), Get(m.Row, "SourceTexture"), Get(m.Row, "Palette"), Get(m.Row, "PaletteSource"),
                                    Meta(m.Metadata, "PaletteSHA256"), Get(m.Row, "Layout"), Get(m.Row, "Bindings"), image,
                                    Get(m.Row, "AssetId"), Get(m.Row, "Language"), Get(m.Row, "Evidence"),
                                    Meta(m.Metadata, "TextureNameBytes"), Meta(m.Metadata, "PaletteNameBytes"));
                                matchedRows++;
                            }
                            int oc = good.Count(m => m.Occurrence), ca = good.Count(m => !m.Occurrence);
                            string status = t.RawInspection ? "evidence-needed" :
                                oc > 0 ? "represented-known-context" : ca > 0 ? "candidate-not-in-cohort" :
                                languageBlocked ? "policy-review-not-image-gap" :
                                rejectedBindings > 0 ? "identity-evidence-needed" :
                                t.Need == "" ? "verified-native-target-no-mapped-image" : "evidence-needed";
                            string need = t.RawInspection ? t.Need :
                                oc > 0 ? "" : ca > 0 ? "candidate-admission/policy-review-not-automatic-missing-PNG" :
                                languageBlocked ? "existing-explicit-non-English/uncertain-language-review; no-admission-authorized" :
                                rejectedBindings > 0 ? "candidate/occurrence-identity-binding-mismatch-see-identity-bindings" : t.Need;
                            if (oc > 0) represented++; else unrepresented++;
                            int rank = status == "verified-native-target-no-mapped-image" ? 100 :
                                status == "candidate-not-in-cohort" ? 70 :
                                status == "evidence-needed" || status == "identity-evidence-needed" ? 40 : 0;
                            if (!counts.ContainsKey(status)) counts.Add(status, 0); counts[status]++;
                            if (materialized)
                            {
                                materializedTargets++;
                                if (!materializedStatuses.ContainsKey(status)) materializedStatuses.Add(status, 0);
                                materializedStatuses[status]++;
                                recoveryTargets.Add(source, Get(r, "LedgerKey"), leafPath, hash, family, t.Id, t.Name, t.Width,
                                    t.Height, status, oc, ca, need, Get(r, "SourceAliases"), Get(r, "ArchiveChain"));
                            }
                            string ukey = family + "|" + status;
                            if (!unique.ContainsKey(ukey)) unique.Add(ukey, new HashSet<string>());
                            unique[ukey].Add(t.ContentHash);
                            familyCounts[family][1]++;
                            if (oc > 0) familyCounts[family][2]++; else familyCounts[family][3]++;
                            if (oc == 0) ranked.Add(new object[] { rank, source, Get(r, "LedgerKey"), family, t.Id,
                                hash, t.ContentHash, status, need, leafPath, Get(r, "SourceAliases"), Get(r, "ArchiveChain") });
                            targets.Add(rank, Get(r, "LedgerKey"), source, hash, leafPath, family, t.Id, t.Kind, t.Name,
                                t.Width, t.Height, t.Offset, t.Length, t.ContentHash, status, oc, ca, need,
                                Get(r, "SourceAliases"), Get(r, "ArchiveChain"), Get(r, "ArchiveMemberMetadata"), Get(r, "ProvenanceBindings"),
                                reviewContext, t.NameBytes, t.Block, t.Index);
                        }
                        if (represented > 0 && unrepresented > 0) { partialCount++; familyCounts[family][4]++; }
                    }
                    else if (Get(r, "Format") == "Unknown") disposition = "unknown-bytes-not-a-texture-count";
                    else if (new string[] { "RLCN", "PALT", "RCSN", "SCRN", "BTP0", "BTA0", "BCA0" }.Contains(header))
                        disposition = "dependency-or-usage-only";
                }
                catch (Exception e)
                {
                    disposition = "inspection-blocked"; blocker = e.Message;
                    if (blocker.Contains("Nitro name") || blocker.Contains("fixed-width Nitro name"))
                        blocker += " Existing bounded reader exposes no Resource/name-entry identities after rejection; raw bytes remain in the hash-pinned native source, not decoded or used for palette assignment.";
                    errors.Add("leaf-inspection", source, Get(r, "Path"), ledgerCount + 1, blocker); errorsCount++;
                }
                if (!dispositionCounts.ContainsKey(disposition)) dispositionCounts.Add(disposition, 0);
                dispositionCounts[disposition]++;
                if (disposition == "unknown-bytes-not-a-texture-count" && hash.Length == 64) unknownHashes.Add(hash);
                resources.Add(Get(r, "LedgerKey"), source, hash, header, leafPath, disposition,
                    inspection == null ? 0 : inspection.Targets.Count, represented, unrepresented,
                    represented > 0 && unrepresented > 0, blocker, Get(r, "SourceAliases"), Get(r, "ArchiveChain"), Get(r, "ProvenanceBindings"));
            }
            resolver.VerifyRootsUnchanged();
            foreach (var m in occurrenceRows.Where(m => !matchedOccurrences.Contains(m.Number)))
                unmatched.Add(m.Number, Get(m.Row, "Source"), Get(m.Row, "SourcePath"), Get(m.Row, "SourceTexture"),
                    Get(m.Row, "Kind"), Get(m.Row, "Palette"), Get(m.Row, "OriginalId"),
                    Meta(m.Metadata, "DecodedRelativePath"), Meta(m.Metadata, "DecodedSHA256"),
                    "No exact enumerated target plus existing canonical image/context proof; not itself a missing-image claim. Check identity-bindings/errors and source family.");
        }
        foreach (var input in inputs) Check(FileHash(input.Key) == input.Value, "Input manifest changed during inventory: " + input.Key);
        var summary = new Dictionary<string, object> {
            { "SchemaVersion", 1 }, { "LedgerRows", ledgerCount }, { "NativeTargets", targetCount },
            { "TargetStatuses", counts }, { "PartiallyRepresentedResources", partialCount }, { "ParseOrByteErrors", errorsCount },
            { "MatchedManifestRows", matchedRows }, { "InputSHA256", inputs }, { "InputsUnchanged", true },
            { "ResourceDispositions", dispositionCounts }, { "UnknownDistinctLedgerSHA256", unknownHashes.Count },
            { "DistinctUnrepresentedSourceResources", ranked.Select(r => (string)r[2]).Distinct().Count() },
            { "DistinctReadySourceResources", ranked.Where(r => (int)r[0] == 100).Select(r => (string)r[2]).Distinct().Count() },
            { "DistinctReadyPayloadIdentities", ranked.Where(r => (int)r[0] == 100).Select(r => (string)r[6]).Distinct().Count() },
            { "MaterializedLeaves", resolvedLeaves }, { "LeafResolutionErrors", resolutionErrors },
            { "MaterializedTargets", materializedTargets }, { "MaterializedTargetStatuses", materializedStatuses },
            { "VerifiedAncestryNativeLeaves", ancestryProofs.Count },
            { "AncestorIdentityMatches", bindingResults.Values.Count(b => b) }, { "AncestorIdentityMismatches", bindingResults.Values.Count(b => !b) },
            { "OriginalRootProofsRevalidated", true },
            { "InputOccurrenceRows", occurrenceRows.Count }, { "MatchedOccurrenceRows", matchedOccurrences.Count },
            { "UnmatchedOccurrenceRows", occurrenceRows.Count - matchedOccurrences.Count },
            { "AllInputOccurrenceRowsMatched", occurrenceRows.Count == matchedOccurrences.Count },
            { "StrongUnmappedNativeTargets", counts.ContainsKey("verified-native-target-no-mapped-image") ? counts["verified-native-target-no-mapped-image"] : 0 },
            { "SupersedesLeafOnlyGapClaims", true }, { "NewImageRecoveryPerformed", false },
            { "TextureNameIdentity", "All 16 raw bytes when metadata supplies TextureNameBytes; entry/block identity remains exact. Display text is not a palette/material binding." },
            { "NameIdentityMismatches", nameIdentityMismatches },
            { "RawNitroNameInspectionEnabled", inspectRawNitroNames },
            { "Limitations", new string[] {
                "No game-wide coverage percentage. Only BTX0/BMD0 TEX0, parsed SPR parts, CHAR/RGCN native sheets enumerated.",
                "Native sheets are collector targets; arbitrary individual tiles are not independent image or palette contexts.",
                "Unknown bytes, containers, models without TEX0, animations, palettes and screens are not missing image counts.",
                "Missing physical leaves use DqixCoverage's existing authoritative Inspect/member indexes and pinned original-root/hash proofs. Materialized bytes and all resolution proofs/errors are persisted only under this fresh evidence directory.",
                "Aliases are imported from the verified baseline SourceAliases; no global hash join or name/palette lookup across sources.",
                "A match requires a verified leaf alias or independently re-verified ancestor/index context, exact native target indices/offset/length/dimensions and decoded SHA256; ancestor matches also hash-check DecodedRelativePath and declared source bytes, reject ambiguous same-hash descendants, and record complete proof or explicit mismatch.",
                "Existing PNG pixels and external palettes are not re-decoded here. Represented-known-context means mapped existing cohort image, not all palettes/material usages certified.",
                "Unmatched targets with unresolved palette/layout are evidence-needed, not proven recoverable missing PNGs. Candidate-only targets may be policy exclusions.",
                "Reviews, collector failures, language/classification decisions are not absent PNG evidence. Exact existing Non-English or uncertain text language reviews become policy-review-not-image-gap, never recovery priority. Target ReviewContext retains other active reviews without guessing supersessions.",
                "Resource duplicate hashes are investigation dedup only; source-specific targets and differing palette/layout contexts remain separate.",
                "No recovery, exports, source/cohort writes, policy changes or merging performed."
                ,"Strict Nitro reading is unchanged. Optional raw-name inspection retries only name rejections with bounded structural checks, preserves all 16 NameBytes and block/entry indices, and keeps every resulting target evidence-needed. Opaque names have no display key; legacy display equality cannot bind raw-inspection targets."
                ,"Raw names do not assign palettes. Static texture/palette binding requires actual common material-index lists; no new ordinal/name/co-residence guesses, appearance permutations or broad material parser are introduced."
            } }
        };
        File.WriteAllText(Path.Combine(output, "summary.json"), Json.Serialize(summary), new UTF8Encoding(false));
        using (var ranking = new Report(output, "ranked-gaps", "Rank", "Source", "LedgerKey", "Family", "TargetId",
            "LeafSHA256", "PayloadIdentity", "Status", "DependencyNeeded", "LeafPath", "SourceAliases", "ArchiveChain"))
            foreach (var row in ranked.OrderByDescending(r => (int)r[0]).ThenBy(r => (string)r[1], StringComparer.Ordinal).ThenBy(r => (string)r[4], StringComparer.Ordinal))
                ranking.Add(row);
        using (var families = new Report(output, "families", "Family", "InspectedResources", "Targets", "RepresentedTargets", "UnrepresentedTargets", "PartialResources", "Status", "DistinctPayloadIdentities"))
            foreach (var f in familyCounts.OrderByDescending(f => f.Value[3]))
                foreach (var u in unique.Where(u => u.Key.StartsWith(f.Key + "|", StringComparison.Ordinal)))
                    families.Add(f.Key, f.Value[0], f.Value[1], f.Value[2], f.Value[3], f.Value[4], u.Key.Substring(f.Key.Length + 1), u.Value.Count);
    }
}
