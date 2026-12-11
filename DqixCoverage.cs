using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Deliberately independent of exporters: their statuses are observations, not proof.
public static class DqixCoverage
{
    sealed class Node
    {
        public string Source, Parent = "", Path = "", Hash = "", Signature = "", Inner = "",
            Format = "Unknown", Detail = "", Index = "", Alias = "";
        public string OriginalSource = "";
        public int SourcePriority = -1;
        public long Bytes;
        public bool Original, Exists, Inspected, Container;
        public int Inventory, Candidates, Occurrences, Reviews, MissingCandidates;
        public int RecoveryRows;
        public bool AliasInferred;
        public string AliasExpectedHash = "";
        public string ArchiveMemberMetadata = "";
        public HashSet<string> Status = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Reasons = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Assets = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> RootIds = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Wrappers = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> ObservedSources = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> InventoryKeys = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> ProvenanceBindings = new HashSet<string>(StringComparer.Ordinal);
    }
    sealed class Member
    {
        public string Name;
        public int Index, Offset, Length;
        public string Metadata = "";
    }
    sealed class State
    {
        public string Root, Library;
        public SortedDictionary<string, Node> Nodes =
            new SortedDictionary<string, Node>(StringComparer.Ordinal);
        public Dictionary<string, string> Paths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Hashes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Node> ArchiveHashes =
            new Dictionary<string, Node>(StringComparer.Ordinal);
        public Dictionary<string, List<Node>> InventoryChildren =
            new Dictionary<string, List<Node>>(StringComparer.Ordinal);
        public Dictionary<string, List<Node>> InventoryPayloads =
            new Dictionary<string, List<Node>>(StringComparer.Ordinal);
        public Dictionary<string, Node> InventoryIds = new Dictionary<string, Node>(StringComparer.Ordinal);
        public Dictionary<string, Node> MemberIndexes = new Dictionary<string, Node>(StringComparer.Ordinal);
        public Dictionary<string, string> SourceAliases = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string[]> Inputs = new List<string[]>();
        public List<string[]> Global = new List<string[]>();
        public HashSet<string> OccurrenceKeys = new HashSet<string>(StringComparer.Ordinal);
        public int CandidateRows, OccurrenceRows, ReviewRows, AssetRows, RecoveryRows, RecoveryReviews, VerifiedRecoveryRows;
        public bool AliasLedgerComplete = true;
        public HashSet<string> LeafCaptureChains;
        public Dictionary<string, byte[]> CapturedLeaves = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public long MaterializationProcessedBytes, MaterializationRetainedBytes;
        public int MaterializationNodes;
        public bool MaterializationLimitExceeded;
    }
    public sealed class VerifiedLeaf
    {
        public byte[] Bytes;
        public string LedgerKey, LedgerSource, RootPath, RootLedgerSource, RootSHA256;
        public string IndexChain, IndexProofSHA256, LeafSHA256, Proof;
    }
    // A planned, read-only resolver over pinned ledger identities. Inspect remains the only crawler.
    public sealed class VerifiedLeafResolver
    {
        readonly string workspace, ledgerPath, ledgerHash;
        readonly Dictionary<string, Dictionary<string, string>> rows = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        readonly Dictionary<string, Dictionary<string, string>> sources = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        readonly Dictionary<string, List<string>> requested = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        readonly Dictionary<string, State> roots = new Dictionary<string, State>(StringComparer.Ordinal);
        readonly Dictionary<string, string> failures = new Dictionary<string, string>(StringComparer.Ordinal);
        internal VerifiedLeafResolver(string root, string coverage, string[] keys)
        {
            workspace = Path.GetFullPath(root).TrimEnd('\\');
            ledgerPath = Path.GetFullPath(coverage);
            ledgerHash = Hash(File.ReadAllBytes(ledgerPath));
            foreach (var row in Csv(ledgerPath))
            {
                Require(rows.Count < 250000, "Verified leaf ledger exceeds 250000 identities.");
                string key = Field(row, "LedgerKey"), source = Source(Field(row, "LedgerSource"));
                Require(key != "" && source != "" && !rows.ContainsKey(key) && !sources.ContainsKey(source),
                    "Verified leaf ledger has absent/duplicate identities.");
                rows.Add(key, row); sources.Add(source, row);
            }
            Require(Hash(File.ReadAllBytes(ledgerPath)) == ledgerHash, "Verified leaf ledger changed while indexing.");
            foreach (string key in keys)
            {
                Dictionary<string, string> leaf;
                Require(rows.TryGetValue(key, out leaf), "Requested leaf ledger identity missing.");
                var ancestor = LedgerRoot(leaf);
                string source = Source(Field(ancestor, "LedgerSource"));
                List<string> list;
                if (!requested.TryGetValue(source, out list)) requested.Add(source, list = new List<string>());
                if (!list.Contains(key)) list.Add(key);
            }
        }
        Dictionary<string, string> LedgerRoot(Dictionary<string, string> row)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (Field(row, "Ancestor") != "")
            {
                Require(seen.Count < 16 && seen.Add(Field(row, "LedgerSource")), "Ledger ancestry exceeds bound or cycles.");
                Dictionary<string, string> parent;
                Require(sources.TryGetValue(Source(Field(row, "Ancestor")), out parent), "Ledger ancestor identity missing.");
                row = parent;
            }
            Require(String.Equals(Field(row, "Original"), "True", StringComparison.OrdinalIgnoreCase),
                "Verified leaf ancestry does not terminate at an original root.");
            return row;
        }
        string RootPath(Dictionary<string, string> row)
        {
            string value = Field(row, "Path");
            Require(value != "", "Original root has no physical path.");
            string path = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(workspace, value));
            Require(path.StartsWith(workspace + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(path),
                "Original root path missing/outside workspace.");
            for (string q = path; q != null && q.Length >= workspace.Length; q = Path.GetDirectoryName(q))
                Require((File.GetAttributes(q) & FileAttributes.ReparsePoint) == 0, "Original root path contains a reparse point.");
            Require(new FileInfo(path).Length <= 128L * 1024 * 1024, "Original root exceeds 128MiB bound.");
            return path;
        }
        byte[] RootBytes(Dictionary<string, string> row)
        {
            using (var stream = new FileStream(RootPath(row), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Require(stream.Length <= 128L * 1024 * 1024, "Original root exceeds 128MiB bound.");
                byte[] bytes = new byte[(int)stream.Length];
                int position = 0;
                while (position < bytes.Length)
                {
                    int count = stream.Read(bytes, position, bytes.Length - position);
                    Require(count > 0, "Original root truncated while reading.");
                    position += count;
                }
                return bytes;
            }
        }
        public VerifiedLeaf Resolve(string ledgerKey, string expectedLeafSHA256, string expectedIndexChain)
        {
            Dictionary<string, string> row;
            Require(rows.TryGetValue(ledgerKey, out row), "Leaf ledger identity missing.");
            string chain = Field(row, "MemberIndexChain"), expected = Field(row, "SHA256");
            Require(expected.Length == 64 && String.Equals(expected, expectedLeafSHA256, StringComparison.OrdinalIgnoreCase),
                "Expected leaf SHA256 differs from pinned ledger.");
            Require(chain == expectedIndexChain && Regex.IsMatch(chain, "^[0-9]+(/[0-9]+){0,15}$"),
                "Expected index chain differs from pinned ledger or is not bounded numeric.");
            var rootRow = LedgerRoot(row);
            string rootSource = Source(Field(rootRow, "LedgerSource"));
            Require(requested.ContainsKey(rootSource) && requested[rootSource].Contains(ledgerKey), "Leaf was not planned for materialization.");
            string failure;
            if (failures.TryGetValue(rootSource, out failure)) throw new InvalidDataException(failure);
            State state;
            if (!roots.TryGetValue(rootSource, out state))
            {
                try
                {
                    string path = RootPath(rootRow);
                    byte[] bytes = RootBytes(rootRow);
                    Require(Hash(bytes) == Field(rootRow, "SHA256"), "Original root SHA256 differs from pinned ledger.");
                    state = new State { Root = workspace, LeafCaptureChains = new HashSet<string>(StringComparer.Ordinal) };
                    foreach (string key in requested[rootSource]) state.LeafCaptureChains.Add(Field(rows[key], "MemberIndexChain"));
                    Node root = Get(state, rootSource);
                    root.Original = true; root.Path = path;
                    Inspect(state, root, bytes, 0);
                    Require(!state.MaterializationLimitExceeded, "Verified leaf inspection exceeded aggregate resource bounds.");
                    Require(Hash(RootBytes(rootRow)) == root.Hash, "Original root changed during verified inspection.");
                    roots.Add(rootSource, state);
                }
                catch (Exception e) { failures[rootSource] = e.Message; throw; }
            }
            Node current = state.Nodes[rootSource];
            Require(Hash(RootBytes(rootRow)) == current.Hash,
                "Original root changed after verified inspection.");
            foreach (string token in chain.Split('/'))
            {
                Require(current.Container && current.Inspected && !current.Reasons.Contains("invalid-or-unsupported-format"),
                    "Index chain attempts traversal through non-container or invalid container.");
                string index = current.Format == "LZ10" ? "LZ10" : token;
                Require(current.Format != "LZ10" || token == "0", "LZ10 descendant index must be zero.");
                Node next;
                Require(state.MemberIndexes.TryGetValue(current.Source + "\0" + index, out next) && next.Index == token,
                    "Authoritative member index missing/mismatched.");
                current = next;
            }
            Require(current.Source == Source(Field(row, "LedgerSource")) && IndexChain(state, current) == chain,
                "Indexed leaf source/chain differs from pinned ledger; name-only traversal forbidden.");
            Require(!current.Container && current.Inspected && current.Hash == expected.ToLowerInvariant(),
                "Indexed leaf is a container or its SHA256 differs from pinned ledger.");
            byte[] payload;
            Require(state.CapturedLeaves.TryGetValue(chain, out payload) && Hash(payload) == current.Hash,
                "Verified leaf payload unavailable or hash differs.");
            string steps;
            Require(VerifiedAncestorReference(state, current, rootSource, Field(rootRow, "SHA256"), out steps),
                "Authoritative root-to-leaf proof unavailable.");
            string proof = "{\"RootLedgerSource\":" + Json(rootSource) + ",\"RootPath\":" + Json(Portable(state, state.Nodes[rootSource].Path)) +
                ",\"RootSHA256\":" + Json(state.Nodes[rootSource].Hash) + ",\"IndexChain\":" + Json(chain) +
                ",\"LeafLedgerSource\":" + Json(current.Source) + ",\"LeafSHA256\":" + Json(current.Hash) +
                ",\"Steps\":" + steps + ",\"ReadOnly\":true,\"WriteBackSupported\":false}";
            return new VerifiedLeaf { Bytes = (byte[])payload.Clone(), LedgerKey = ledgerKey, LedgerSource = current.Source,
                RootPath = state.Nodes[rootSource].Path, RootLedgerSource = rootSource, RootSHA256 = state.Nodes[rootSource].Hash,
                IndexChain = chain, IndexProofSHA256 = Hash(Encoding.UTF8.GetBytes(proof)), LeafSHA256 = current.Hash, Proof = proof };
        }
        public void VerifyRootsUnchanged()
        {
            foreach (var root in roots)
                Require(Hash(RootBytes(sources[root.Key])) == root.Value.Nodes[root.Key].Hash,
                    "Original root changed after verified inspection: " + root.Key);
        }
    }
    public static VerifiedLeafResolver CreateVerifiedLeafResolver(string workspace, string coveragePath, string[] requestedLedgerKeys)
    {
        Require(requestedLedgerKeys != null && requestedLedgerKeys.Length <= 4096, "Verified leaf request set absent/exceeds 4096 bound.");
        return new VerifiedLeafResolver(workspace, coveragePath, requestedLedgerKeys);
    }
    static string Field(Dictionary<string, string> row, string name)
    {
        string s; return row.TryGetValue(name, out s) ? s : "";
    }
    // Streaming RFC4180 reader, including quoted multiline OriginalReview values.
    static IEnumerable<Dictionary<string, string>> Csv(string path)
    {
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8, true))
        {
            string[] header = null;
            foreach (string[] values in CsvRows(reader))
            {
                if (header == null) { header = values; continue; }
                if (values.Length == 1 && values[0] == "") continue;
                if (values.Length != header.Length)
                    throw new InvalidDataException("CSV column count mismatch: " + path);
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < header.Length; i++) row[header[i]] = values[i];
                yield return row;
            }
        }
    }
    static IEnumerable<string[]> CsvRows(TextReader reader)
    {
        var fields = new List<string>(); var text = new StringBuilder();
        bool quoted = false;
        int value;
        while ((value = reader.Read()) >= 0)
        {
            char c = (char)value;
            if (c == '"')
            {
                if (quoted && reader.Peek() == '"') { reader.Read(); text.Append('"'); }
                else quoted = !quoted;
            }
            else if (!quoted && (c == ',' || c == '\r' || c == '\n'))
            {
                fields.Add(text.ToString()); text.Length = 0;
                if (c != ',')
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    yield return fields.ToArray(); fields.Clear();
                }
            }
            else text.Append(c);
        }
        if (quoted) throw new InvalidDataException("Unterminated CSV quote.");
        if (fields.Count > 0 || text.Length > 0)
        { fields.Add(text.ToString()); yield return fields.ToArray(); }
    }
    static string Normalize(string s)
    {
        return s.Replace('/', '\\').Trim();
    }
    static string Source(string s)
    {
        return String.Join(" > ", s.Split(new string[] { " > " }, StringSplitOptions.None)
            .Select(x => Normalize(x)));
    }
    static string Portable(State s, string path)
    {
        if (String.IsNullOrEmpty(path)) return "";
        string full = Path.GetFullPath(path);
        if (full.StartsWith(s.Root + "\\", StringComparison.OrdinalIgnoreCase))
            return full.Substring(s.Root.Length + 1);
        // Paths outside the workspace retain a portable relative locator, never a drive name.
        Uri root = new Uri(s.Root + "\\");
        return Uri.UnescapeDataString(root.MakeRelativeUri(new Uri(full)).ToString()).Replace('/', '\\');
    }
    static string Resolve(State s, string path, string basePath)
    {
        path = Normalize(path);
        if (path == "") return "";
        if (Path.IsPathRooted(path))
        {
            if (File.Exists(path)) return Path.GetFullPath(path);
            // Support a relocated workspace without assuming the old drive still exists.
            foreach (string marker in new string[] { "\\UNPACKED\\", "\\TEXTURE_" })
            {
                int at = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (at >= 0) return Path.Combine(s.Root, path.Substring(at + 1));
            }
            return Path.GetFullPath(path);
        }
        return Path.GetFullPath(Path.Combine(basePath, path));
    }
    static Node Get(State s, string source)
    {
        string original = source;
        source = Source(source);
        string alias;
        if (s.SourceAliases.TryGetValue(source, out alias)) source = alias;
        Node n;
        if (!s.Nodes.TryGetValue(source, out n))
        {
            n = new Node { Source = source };
            int p = source.LastIndexOf(" > ", StringComparison.Ordinal);
            int pac = source.LastIndexOf(".pac::", StringComparison.OrdinalIgnoreCase);
            if (pac >= 0 && pac + 4 > p && pac + 6 < source.Length) n.Parent = source.Substring(0, pac + 4);
            else if (p >= 0) n.Parent = source.Substring(0, p);
            s.Nodes.Add(source, n);
        }
        RememberSource(n, original, 0);
        return n;
    }
    static void RememberSource(Node n, string original, int priority)
    {
        if (String.IsNullOrEmpty(original)) return;
        n.ObservedSources.Add(original);
        if (priority > n.SourcePriority)
        { n.OriginalSource = original; n.SourcePriority = priority; }
    }
    static Node VerifiedPacMember(State s, Node parent, string name, string source, byte[] payload)
    {
        Node observed;
        string spelling = parent.Source + "::" + name;
        if (!s.Nodes.TryGetValue(spelling, out observed)) return Get(s, source);
        string hash = Hash(payload);
        if (observed.Parent != parent.Source || !observed.Exists || observed.Hash != hash)
        {
            observed.Reasons.Add("inventory-member-binding-conflict");
            return Get(s, source);
        }
        Node target = Get(s, source);
        Require(target.Hash == "" || target.Hash == hash, "PAC canonical member byte conflict.");
        Require(observed.Candidates == 0 && observed.Occurrences == 0 && observed.Reviews == 0 &&
            observed.RecoveryRows == 0, "PAC inventory spelling must be bound before usage indexing.");
        target.Inventory += observed.Inventory;
        target.Original |= observed.Original; target.Exists |= observed.Exists;
        if (target.Path == "") target.Path = observed.Path;
        if (target.Hash == "") target.Hash = hash;
        target.Status.UnionWith(observed.Status); target.Reasons.UnionWith(observed.Reasons);
        target.RootIds.UnionWith(observed.RootIds); target.Wrappers.UnionWith(observed.Wrappers);
        target.ObservedSources.UnionWith(observed.ObservedSources);
        if (observed.SourcePriority > target.SourcePriority)
        {
            target.OriginalSource = observed.OriginalSource; target.SourcePriority = observed.SourcePriority;
        }
        foreach (string key in observed.InventoryKeys) { s.InventoryIds[key] = target; target.InventoryKeys.Add(key); }
        List<Node> children;
        if (s.InventoryChildren.TryGetValue(parent.Source, out children))
        {
            children.Remove(observed); if (!children.Contains(target)) children.Add(target);
        }
        if (s.InventoryPayloads.TryGetValue(parent.Source + "\0" + hash, out children))
        {
            children.Remove(observed); if (!children.Contains(target)) children.Add(target);
        }
        s.SourceAliases[spelling] = source;
        s.Nodes.Remove(spelling);
        return target;
    }
    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string FileHash(State s, string path)
    {
        string hash;
        if (!s.Hashes.TryGetValue(path, out hash))
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream file = File.OpenRead(path))
                hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            s.Hashes[path] = hash;
        }
        return hash;
    }
    static void Input(State s, string path, bool required)
    {
        if (!File.Exists(path))
        {
            if (required) s.Global.Add(new string[] { "", "missing-input", Portable(s, path) });
            return;
        }
        s.Inputs.Add(new string[] { Portable(s, path), FileHash(s, path) });
    }
    static uint U32(byte[] b, int p)
    {
        Bounds(b, p, 4); return BitConverter.ToUInt32(b, p);
    }
    static int U16(byte[] b, int p)
    {
        Bounds(b, p, 2); return BitConverter.ToUInt16(b, p);
    }
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
    static void Bounds(byte[] b, int p, int count)
    {
        Require(p >= 0 && count >= 0 && p <= b.Length - count, "Invalid/truncated bounds.");
    }
    static string Magic(byte[] b)
    {
        if (b.Length < 4) return BitConverter.ToString(b);
        return Encoding.ASCII.GetString(b, 0, 4);
    }
    static string Printable(string s)
    {
        return String.Concat(s.Select(c => c >= 32 && c <= 126 ? c.ToString() : "."));
    }
    public static byte[] DecodeLz10(byte[] b)
    {
        Require(b.Length >= 4 && b[0] == 0x10, "Not LZ10.");
        int length = b[1] | b[2] << 8 | b[3] << 16;
        Require(length > 0 && length <= 67108864, "Unsupported LZ10 output size.");
        byte[] output = new byte[length];
        int p = 4, dest = 0;
        while (dest < length)
        {
            Bounds(b, p, 1); int flags = b[p++];
            for (int bit = 7; bit >= 0 && dest < length; bit--)
            {
                if ((flags & (1 << bit)) == 0)
                { Bounds(b, p, 1); output[dest++] = b[p++]; }
                else
                {
                    Bounds(b, p, 2);
                    int count = (b[p] >> 4) + 3;
                    int distance = ((b[p] & 15) << 8 | b[p + 1]) + 1; p += 2;
                    Require(distance <= dest && count <= length - dest,
                        "Invalid LZ10 backreference or output overrun.");
                    for (int i = 0; i < count; i++) { output[dest] = output[dest - distance]; dest++; }
                }
            }
        }
        Require(b.Length - p <= 3, "LZ10 has unexplained trailing bytes.");
        while (p < b.Length) Require(b[p++] == 0, "Nonzero LZ10 padding.");
        return output;
    }
    static bool Sprite(byte[] b)
    {
        try
        {
            int count = U16(b, 0), version = U16(b, 2), p = 4;
            Require(count > 0 && count <= 4096 && (version == 3 || version == 4), "SPR header.");
            for (int f = 0; f < count; f++)
            {
                int w = U16(b, p), h = U16(b, p + 2), parts = U16(b, p + 4);
                Require(w > 0 && h > 0 && w <= 8192 && h <= 8192 && U16(b, p + 6) == 0, "SPR frame.");
                p += 8;
                for (int i = 0; i < parts; i++)
                {
                    int wx = U16(b, p + 4), hy = U16(b, p + 6);
                    Require(wx <= 7 && hy <= 7, "SPR native bounded exponent.");
                    int size = (8 << wx) * (8 << hy) * (version == 3 ? 4 : 8) / 8;
                    p += 8; Bounds(b, p, size); p += size;
                }
            }
            uint colors = U32(b, p); p += 4;
            Require(colors > 0 && colors <= 256, "SPR palette.");
            Bounds(b, p, (int)colors * 2);
            return true;
        }
        catch (InvalidDataException) { return false; }
    }
    static bool SpriteLike(byte[] b)
    {
        return b.Length >= 4 && U16(b, 0) > 0 && U16(b, 0) <= 4096 &&
            (U16(b, 2) == 3 || U16(b, 2) == 4);
    }
    static byte[] DecodeContainerLz10(byte[] b)
    {
        Require(!Sprite(b), "Recovery cannot reinterpret a structurally valid SPR as compression.");
        byte[] decoded = DecodeLz10(b);
        if (SpriteLike(b))
        {
            string magic = Magic(decoded);
            Require(Sprite(decoded) || magic == "NARC" || magic == "GPC1" || magic == "GPC2" ||
                magic == "BMD0" || magic == "BTX0" || magic == "BCA0" || magic == "BMA0" ||
                magic == "BVA0" || magic == "BTA0" || magic == "BTP0" || magic == "CHAR" ||
                magic == "PALT" || magic == "SCRN" || magic == "RGCN" || magic == "RLCN" ||
                magic == "RCSN" || magic == "RECN" || magic == "RNAN",
                "SPR-like header requires strict LZ10 decoding to a recognized resource.");
        }
        return decoded;
    }
    static bool Animation(byte[] b, string magic)
    {
        string block = magic == "BCA0" ? "JNT0" : magic == "BMA0" ? "MAT0" :
            magic == "BVA0" ? "VIS0" : magic == "BTA0" ? "SRT0" : "PAT0";
        try
        {
            Require(U16(b, 4) == 0xfeff && U16(b, 6) == 1 &&
                U32(b, 8) == b.Length, "Animation header.");
            int header = U16(b, 12), count = U16(b, 14);
            Require(count > 0 && count <= 16 && header >= 16 &&
                header + count * 4 <= b.Length, "Animation block table.");
            int end = header + count * 4;
            for (int i = 0; i < count; i++)
            {
                int p = checked((int)U32(b, header + i * 4));
                Bounds(b, p, 8);
                int length = checked((int)U32(b, p + 4));
                Require(p >= end && length >= 8 && p <= b.Length - length &&
                    Encoding.ASCII.GetString(b, p, 4) == block, "Animation block.");
                end = p + length;
            }
            Require(end == b.Length, "Animation trailing data.");
            return true;
        }
        catch (Exception ex)
        {
            if (ex is InvalidDataException || ex is OverflowException) return false;
            throw;
        }
    }
    static List<Member> Gpc(byte[] b)
    {
        Bounds(b, 0, 20);
        int count = U16(b, 4) & 4095, table = U16(b, 6) * 4,
            names = U16(b, 8) * 4, data = U16(b, 10) * 4;
        Require(table >= 20 && names >= table + count * 12 && data >= names && data <= b.Length,
            "GPC1 table boundaries.");
        var members = new List<Member>();
        for (int i = 0; i < count; i++)
        {
            int offset = checked(data + (int)(U32(b, table + 12 * i + 4) & 0xffffff) * 4);
            int size = (int)(U32(b, table + 12 * i + 8) & 0xffffff);
            Bounds(b, offset, size);
            members.Add(new Member { Index = i, Offset = offset, Length = size });
        }
        int pos = names, end = data;
        foreach (Member m in members.OrderBy(x => x.Offset).ThenBy(x => x.Index))
        {
            int stop = pos;
            while (stop < data && b[stop] != 0) stop++;
            Require(stop > pos && stop < data && m.Offset >= end, "GPC1 name/overlap.");
            m.Name = Encoding.ASCII.GetString(b, pos, stop - pos); pos = stop + 1;
            end = m.Offset + m.Length;
        }
        return members;
    }
    static List<Member> Pac(byte[] b)
    {
        var members = new List<Member>(); int p = 0;
        while (true)
        {
            Bounds(b, p, 80);
            bool zero = true;
            for (int i = 0; i < 80; i++) if (b[p + i] != 0) zero = false;
            uint size = U32(b, p + 68), step = U32(b, p + 72);
            if (zero || (size == UInt32.MaxValue && step == UInt32.MaxValue))
            { Require(p + 80 == b.Length, "PAC terminator."); return members; }
            Require(U32(b, p + 64) == 80 && size <= Int32.MaxValue, "PAC header.");
            int stop = Array.IndexOf(b, (byte)0, p, 64);
            Require(stop > p, "PAC name.");
            Encoding encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            string name = encoding.GetString(b, p, stop - p);
            byte[] encoded = encoding.GetBytes(name);
            Require(encoded.Length == stop - p, "PAC CP932 name does not round trip.");
            for (int i = 0; i < encoded.Length; i++)
                Require(encoded[i] == b[p + i], "PAC CP932 encoding changes source bytes.");
            Require(!name.Any(Char.IsControl), "PAC name contains control characters.");
            long expected = (80L + size + 15) & ~15L;
            Require(step == expected && expected <= Int32.MaxValue, "PAC step.");
            Bounds(b, p, (int)step);
            members.Add(new Member { Index = members.Count, Name = name,
                Offset = p + 80, Length = (int)size,
                Metadata = "{\"Format\":\"PAC\",\"NameEncoding\":\"CP932\",\"Index\":" + members.Count +
                    ",\"RecordOffset\":" + p + ",\"DataOffset\":" + (p + 80) + ",\"Stride\":" + step +
                    ",\"RawNameBytesBase64\":" + Json(Convert.ToBase64String(b, p, 64)) + "}" });
            p += (int)step; Require(members.Count <= 100000, "PAC member limit.");
        }
    }
    static List<Member> Narc(byte[] b)
    {
        Require(U16(b, 4) == 0xfffe || U16(b, 4) == 0xfeff, "NARC byte order.");
        Require(U32(b, 8) == b.Length && U16(b, 14) == 3, "NARC size/blocks.");
        int fat = U16(b, 12);
        Bounds(b, fat, 12);
        Require(Encoding.ASCII.GetString(b, fat, 4) == "BTAF", "NARC FAT.");
        int fatSize = checked((int)U32(b, fat + 4)), count = U16(b, fat + 8);
        Require(fatSize == 12 + count * 8, "NARC FAT size.");
        int fnt = fat + fatSize; Bounds(b, fnt, 16);
        Require(Encoding.ASCII.GetString(b, fnt, 4) == "BTNF", "NARC FNT.");
        int fntSize = checked((int)U32(b, fnt + 4));
        Require(fntSize >= 16, "NARC FNT size."); Bounds(b, fnt, fntSize);
        int image = fnt + fntSize; Bounds(b, image, 8);
        Require(Encoding.ASCII.GetString(b, image, 4) == "GMIF" &&
            U32(b, image + 4) == b.Length - image, "NARC image.");
        // The NARC reader in DqixNarc.cs is the one NARC parser in this program. Coverage keeps the
        // strict chunk arithmetic above, because the reader's bounds are looser, and takes the member
        // list from the reader, so the tree and the catalogue show the same count, the same labels and
        // the same ancestry for the same file. A refusal keeps the reader's own words.
        NarcFile file = NarcReader.Read(b);
        Require(file.Error == null, "NARC reader: " + (file.Error == null ? "no members" : file.Error));
        Require(file.Members.Count == count, "NARC reader count " + file.Members.Count + " != " + count);
        var members = new List<Member>();
        foreach (NarcMember member in file.Members)
        {
            Bounds(b, member.Offset, member.Length);
            // A NARC row reports the same columns a PAC row does. The name is as long as it is: padding
            // it to the 64-byte PAC field would invent bytes.
            members.Add(new Member { Index = members.Count, Name = member.Name,
                Offset = member.Offset, Length = member.Length,
                Metadata = "{\"Format\":\"NARC\",\"NameEncoding\":\"ASCII\",\"Index\":" + members.Count +
                    ",\"RecordOffset\":" + member.RecordOffset + ",\"DataOffset\":" + member.Offset +
                    ",\"Stride\":" + member.Length +
                    ",\"RawNameBytesBase64\":" + Json(Convert.ToBase64String(member.NameBytes)) + "}" });
        }
        return members;
    }
    static void Inspect(State s, Node n, byte[] b, int depth)
    {
        if (s.LeafCaptureChains != null)
        {
            s.MaterializationProcessedBytes += b.Length; s.MaterializationNodes++;
            if (s.MaterializationLimitExceeded || s.MaterializationProcessedBytes > 512L * 1024 * 1024 || s.MaterializationNodes > 100000)
            {
                s.MaterializationLimitExceeded = true;
                throw new InvalidDataException("Verified leaf aggregate inspection bound exceeded.");
            }
            string chain = IndexChain(s, n);
            if (s.LeafCaptureChains.Contains(chain) && !s.CapturedLeaves.ContainsKey(chain))
            {
                s.MaterializationRetainedBytes += b.Length;
                if (s.MaterializationRetainedBytes > 128L * 1024 * 1024)
                {
                    s.MaterializationLimitExceeded = true;
                    throw new InvalidDataException("Verified leaf retained bytes exceed 128MiB.");
                }
                s.CapturedLeaves.Add(chain, b);
            }
        }
        string hash = Hash(b);
        if (n.Hash != "" && n.Hash != hash) n.Reasons.Add("source-byte-conflict");
        n.Hash = hash; n.Bytes = b.Length; n.Exists = true;
        if (n.Inspected) return;
        n.Inspected = true; n.Signature = Printable(Magic(b));
        if (depth > 16) { n.Reasons.Add("nesting-limit"); return; }
        string magic = Magic(b);
        try
        {
            if (n.Source.EndsWith(".obg", StringComparison.OrdinalIgnoreCase))
            {
                if (b.Length < 40 || b[0] == 0 || b[1] == 0 || b[2] != 0)
                    throw new InvalidDataException("Invalid or unsupported OBG header.");
                uint count = BitConverter.ToUInt32(b, 4);
                long screen = 40L + count * 32L;
                if (count == 0 || count > 1024 || screen + b[0] * b[1] * 2L != b.Length)
                    throw new InvalidDataException("Invalid OBG pixel/layout bounds.");
                for (int p = (int)screen; p < b.Length; p += 2)
                {
                    int entry = b[p] | b[p + 1] << 8;
                    if ((entry & 1023) >= count || (entry >> 12) != 0)
                        throw new InvalidDataException("OBG references absent tile or palette bank.");
                }
                n.Format = "OBG"; return;
            }
            // Structural SPR validation precedes any LZ test; 10 00 03 00 is 16 SPR frames.
            if (Sprite(b)) { n.Format = "SPR"; return; }
            if (SpriteLike(b) && b[0] != 0x10)
            {
                n.Detail = "Sprite-like header failed structural validation; not assumed LZ10.";
                n.Reasons.Add("invalid-sprite-structure"); return;
            }
            if (magic == "BCA0" || magic == "BMA0" || magic == "BVA0" ||
                magic == "BTA0" || magic == "BTP0")
            {
                if (Animation(b, magic)) n.Format = "VerifiedAnimationNonTexture";
                else n.Reasons.Add("invalid-animation-header");
                return;
            }
            if (magic == "BMD0" || magic == "BTX0" || magic == "CHAR" || magic == "PALT" ||
                magic == "SCRN" || magic == "RGCN" || magic == "RLCN" || magic == "RCSN" ||
                magic == "RECN" || magic == "RNAN")
            {
                n.Format = "GraphicsOrUsageResource";
                // Recognition is not proof of supported layout or complete texture enumeration.
                return;
            }
            if (magic == "GPC2")
            {
                n.Format = "OpaqueGPC2"; n.Container = true;
                n.Reasons.Add("opaque-compressed-container");
                DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(b);
                n.Format = "GPC2"; n.Reasons.Remove("opaque-compressed-container");
                n.Detail = "VerifiedMemberCount=" + archive.Members.Count +
                    "; UnreferencedPayloadBytes=" + archive.UnreferencedPayloadBytes;
                if (archive.UnreferencedPayloadBytes > 0) n.Reasons.Add("unreferenced-container-payload-bytes");
                Node prior;
                if (s.ArchiveHashes.TryGetValue(hash, out prior) && prior.Source != n.Source)
                {
                    if (prior.Alias == n.Source) s.ArchiveHashes[hash] = n;
                    else if (n.Alias == "") n.Alias = prior.Source;
                }
                else s.ArchiveHashes[hash] = n;
                var used = new HashSet<string>(StringComparer.Ordinal);
                foreach (DqixGpcVerifier.Member member in archive.Members)
                {
                    string childSource = n.Source + " > " + Normalize(member.Name);
                    if (!used.Add(childSource))
                    {
                        n.Reasons.Add("duplicate-member-name"); childSource += " [index=" + member.Index + "]";
                    }
                    Node child = Get(s, childSource);
                    child.Index = member.Index.ToString(); child.Parent = n.Source;
                    child.ArchiveMemberMetadata = "{\"Format\":\"GPC2\",\"Index\":" + member.Index +
                        ",\"CRC32\":" + member.CRC + ",\"StoredOffset\":" + member.Offset +
                        ",\"StoredLength\":" + member.StoredLength + ",\"CompressionType\":" + member.CompressionType +
                        ",\"DecodedLength\":" + member.Data.Length + ",\"DecodedSHA256\":" + Json(member.SHA256) +
                        ",\"NameBytesHex\":" + Json(BitConverter.ToString(member.NameBytes).Replace("-", "")) +
                        ",\"ReadOnly\":true,\"WriteBackSupported\":false}";
                    s.MemberIndexes[n.Source + "\0" + member.Index] = child;
                    Inspect(s, child, member.Data, depth + 1);
                }
                return;
            }
            if (magic == "NARC" || magic == "GPC1" ||
                (b.Length >= 80 && U32(b, 64) == 80))
            {
                n.Container = true; n.Format = magic == "NARC" ? "NARC" : magic == "GPC1" ? "GPC1" : "PAC";
                List<Member> members = n.Format == "NARC" ? Narc(b) : n.Format == "GPC1" ? Gpc(b) : Pac(b);
                var uniqueNames = new HashSet<string>(members.GroupBy(x => Normalize(x.Name))
                    .Where(x => x.Count() == 1).Select(x => x.Key), StringComparer.Ordinal);
                n.Detail = "VerifiedMemberCount=" + members.Count;
                Node prior;
                if (s.ArchiveHashes.TryGetValue(hash, out prior) && prior.Source != n.Source)
                {
                    if (prior.Alias == n.Source) s.ArchiveHashes[hash] = n;
                    else if (n.Alias == "") n.Alias = prior.Source;
                }
                else s.ArchiveHashes[hash] = n;
                var used = new HashSet<string>(StringComparer.Ordinal);
                foreach (Member member in members.OrderBy(x => x.Index))
                {
                    byte[] payload = new byte[member.Length];
                    Buffer.BlockCopy(b, member.Offset, payload, 0, payload.Length);
                    string name = Normalize(member.Name);
                    Require(name != "" && !Path.IsPathRooted(name) && !name.Split('\\').Any(x => x == ".." || x == "."),
                        "Unsafe archive member name.");
                    // Prefer an exact filename; numbered NARCs can be joined by payload hash only when unique.
                    // A NARC ancestry uses '/' so the tree and the catalogue reader agree on the same
                    // path for the same member: container/member, not container > member.
                    string childSource = (n.Format == "NARC" ? n.Source + "/" + name : n.Source + " > " + name);
                    if (name.StartsWith("#"))
                    {
                        List<Node> matches;
                        if (s.InventoryPayloads.TryGetValue(n.Source + "\0" + Hash(payload), out matches) &&
                            matches.Count == 1) childSource = matches[0].Source;
                    }
                    if (!used.Add(childSource))
                    {
                        n.Reasons.Add("duplicate-member-name");
                        childSource += " [index=" + member.Index + "]";
                    }
                    Node child = n.Format == "PAC" && uniqueNames.Contains(name) ?
                        VerifiedPacMember(s, n, name, childSource, payload) : Get(s, childSource);
                    child.Index = member.Index.ToString(); child.Parent = n.Source;
                    child.ArchiveMemberMetadata = member.Metadata != "" ? member.Metadata :
                        "{\"Format\":" + Json(n.Format) + ",\"Index\":" + member.Index +
                        ",\"Offset\":" + member.Offset + ",\"Length\":" + member.Length +
                        ",\"DecodedSHA256\":" + Json(Hash(payload)) + ",\"ReadOnly\":true,\"WriteBackSupported\":false}";
                    s.MemberIndexes[n.Source + "\0" + member.Index] = child;
                    Inspect(s, child, payload, depth + 1);
                }
                return;
            }
            if (b.Length >= 4 && b[0] == 0x10)
            {
                byte[] decoded = DecodeContainerLz10(b);
                n.Format = "LZ10"; n.Container = true; n.Inner = Printable(Magic(decoded));
                Node child = Get(s, n.Source + " > @lz10");
                child.Index = "0"; s.MemberIndexes[n.Source + "\0LZ10"] = child;
                child.ArchiveMemberMetadata = "{\"Format\":\"LZ10\",\"Index\":0,\"DecodedLength\":" + decoded.Length +
                    ",\"DecodedSHA256\":" + Json(Hash(decoded)) + ",\"ReadOnly\":true,\"WriteBackSupported\":false}";
                Inspect(s, child, decoded, depth + 1);
                return;
            }
            if (n.Source.EndsWith(".gp1", StringComparison.OrdinalIgnoreCase))
            {
                n.Format = "OpaquePackedGP1"; n.Container = true; n.Reasons.Add("opaque-compressed-container");
                DqixGpcVerifier.Decoded decoded = DqixGpcVerifier.Decode(b);
                DqixGpcVerifier.ReadPackedGpc1(b);
                n.Format = "PackedGP1"; n.Inner = "GPC1"; n.Reasons.Remove("opaque-compressed-container");
                Node child = Get(s, n.Source + " > decompressed.gpc1");
                child.Index = "0"; child.Parent = n.Source;
                child.ArchiveMemberMetadata = "{\"Format\":\"PackedGP1\",\"CompressionType\":" + decoded.CompressionType +
                    ",\"DecodedLength\":" + decoded.Data.Length + ",\"DecodedSHA256\":" + Json(Hash(decoded.Data)) +
                    ",\"ReadOnly\":true,\"WriteBackSupported\":false}";
                s.MemberIndexes[n.Source + "\0" + child.Index] = child;
                Inspect(s, child, decoded.Data, depth + 1);
                n.Detail = "Independently decoded and structurally verified GPC1.";
                return;
            }
            List<Node> observedChildren;
            if (s.InventoryChildren.TryGetValue(n.Source, out observedChildren) &&
                observedChildren.Any(x => x.Source.EndsWith(" > decompressed.gpc1", StringComparison.OrdinalIgnoreCase)))
            {
                n.Format = "OpaquePackedGP1"; n.Container = true;
                n.Reasons.Add("opaque-compressed-container"); return;
            }
            n.Reasons.Add("unknown-header");
        }
        catch (Exception ex)
        {
            if (!(ex is InvalidDataException || ex is OverflowException || ex is ArgumentException)) throw;
            n.Reasons.Add("invalid-or-unsupported-format"); n.Detail = ex.Message;
            if (SpriteLike(b)) n.Reasons.Add("invalid-sprite-structure");
        }
    }
    static Node Match(State s, Dictionary<string, string> row, string basePath, int priority)
    {
        string source = Field(row, "Source");
        if (source != "")
        {
            Node matched = Get(s, source); RememberSource(matched, source, priority); return matched;
        }
        string path = Resolve(s, Field(row, "SourcePath"), basePath), found;
        if (path != "" && s.Paths.TryGetValue(path, out found)) return Get(s, found);
        Node n = Get(s, "@unmapped\\" + Hash(Encoding.UTF8.GetBytes(
            Field(row, "OriginalId") + "|" + Portable(s, path))));
        n.Reasons.Add("unmapped-provenance"); return n;
    }
    static string CandidateKey(State s, Dictionary<string, string> row, string basePath)
    {
        string source = Source(Field(row, "Source")), identity;
        if (s.SourceAliases.TryGetValue(source, out identity)) source = identity;
        return source + "\0" + Field(row, "SourceTexture") + "\0" +
            Field(row, "Palette") + "\0" + Field(row, "Kind") + "\0" +
            Portable(s, Resolve(s, Field(row, "ImagePath"), basePath)) + "\0" +
            Field(row, "OriginalId") + "\0" + Field(row, "Language") + "\0" +
            Field(row, "Layout") + "\0" + Field(row, "Evidence") + "\0" +
            Field(row, "PaletteSource") + "\0" +
            Portable(s, Resolve(s, Field(row, "PalettePath"), basePath)) + "\0" +
            Field(row, "Bindings");
    }
    static void CheckSourcePath(State s, Node n, Dictionary<string, string> row, string basePath)
    {
        string path = Resolve(s, Field(row, "SourcePath"), basePath);
        if (path == "" || !File.Exists(path)) n.Reasons.Add("missing-provenance-source");
        else
        {
            string hash = FileHash(s, path), expected = Field(row, "SourceSHA256");
            if (expected != "" && !String.Equals(expected, hash, StringComparison.OrdinalIgnoreCase))
            {
                n.Reasons.Add("provenance-declared-hash-mismatch");
                return;
            }
            string indexedSource = "";
            if (s.Paths.TryGetValue(path, out indexedSource))
            {
                string identity;
                if (s.SourceAliases.TryGetValue(indexedSource, out identity)) indexedSource = identity;
            }
            else indexedSource = "";
            string steps;
            if (indexedSource != n.Source && VerifiedAncestorReference(s, n, indexedSource, hash, out steps))
            {
                n.ProvenanceBindings.Add("{\"Kind\":\"VerifiedAncestorReference\",\"ReferencedSource\":" + Json(indexedSource) +
                    ",\"ReferencedPath\":" + Json(Portable(s, path)) + ",\"ReferencedSHA256\":" + Json(hash) +
                    ",\"DeclaredSourceSHA256\":" + Json(expected) + ",\"TargetLedgerSource\":" + Json(n.Source) +
                    ",\"TargetSHA256\":" + Json(n.Hash) + ",\"Steps\":" + steps +
                    ",\"ReadOnly\":true,\"WriteBackSupported\":false}");
                return;
            }
            string sharedRoot;
            if (indexedSource != n.Source && VerifiedSharedPhysicalRoot(s, n, indexedSource, hash, out sharedRoot))
            {
                n.ProvenanceBindings.Add("{\"Kind\":\"VerifiedSharedPhysicalRoot\",\"ReferencedSource\":" + Json(indexedSource) +
                    ",\"ReferencedPath\":" + Json(Portable(s, path)) + ",\"ReferencedSHA256\":" + Json(hash) +
                    ",\"DeclaredSourceSHA256\":" + Json(expected) + ",\"TargetLedgerSource\":" + Json(n.Source) +
                    ",\"TargetSHA256\":" + Json(n.Hash) + ",\"RootProof\":" + sharedRoot +
                    ",\"ReadOnly\":true,\"WriteBackSupported\":false}");
                return;
            }
            bool wrongIdentity = indexedSource != "" && indexedSource != n.Source;
            bool wrongBytes = n.Hash != "" && n.Hash != hash;
            if (wrongIdentity) n.Reasons.Add("provenance-source-path-mismatch");
            if (wrongBytes) n.Reasons.Add("provenance-byte-conflict");
            if (wrongIdentity || wrongBytes) return;
            if (n.Path == "") n.Path = Portable(s, path);
            if (!n.Inspected) Inspect(s, n, File.ReadAllBytes(path), 0);
        }
    }
    static bool VerifiedAncestorReference(State s, Node leaf, string source, string hash, out string steps)
    {
        steps = "";
        Node ancestor;
        if (String.IsNullOrEmpty(source) || !s.Nodes.TryGetValue(source, out ancestor) || !ancestor.Inspected ||
            !ancestor.Exists || ancestor.AliasInferred || ancestor.Hash != hash || !leaf.Inspected) return false;
        var chain = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        Node current = leaf;
        while (current != ancestor)
        {
            if (chain.Count >= 32 || !seen.Add(current.Source) || !current.Exists || !current.Inspected ||
                current.AliasInferred || current.Hash == "" || current.Index == "") return false;
            Node parent, indexed;
            if (!s.Nodes.TryGetValue(current.Parent, out parent) || !parent.Container || !parent.Inspected ||
                !parent.Exists || parent.AliasInferred) return false;
            string index = parent.Format == "LZ10" ? "LZ10" : current.Index;
            if (!s.MemberIndexes.TryGetValue(parent.Source + "\0" + index, out indexed) || indexed != current) return false;
            chain.Add("{\"ParentLedgerSource\":" + Json(parent.Source) + ",\"ParentSHA256\":" + Json(parent.Hash) +
                ",\"Index\":" + Json(current.Index) + ",\"ChildLedgerSource\":" + Json(current.Source) +
                ",\"ChildSHA256\":" + Json(current.Hash) + ",\"MemberMetadata\":" +
                (current.ArchiveMemberMetadata == "" ? "null" : current.ArchiveMemberMetadata) + "}");
            current = parent;
        }
        chain.Reverse(); steps = "[" + String.Join(",", chain) + "]"; return chain.Count > 0;
    }
    static Node RootNode(State s, Node node)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (node.Parent != "")
        {
            if (seen.Count >= 32 || !seen.Add(node.Source)) return null;
            Node parent; if (!s.Nodes.TryGetValue(node.Parent, out parent)) return null;
            node = parent;
        }
        return node;
    }
    static bool VerifiedSharedPhysicalRoot(State s, Node target, string source, string hash, out string proof)
    {
        proof = "";
        Node referenced;
        if (String.IsNullOrEmpty(source) || !s.Nodes.TryGetValue(source, out referenced) ||
            target.Hash != hash || referenced.Hash != hash || !target.Inspected || !referenced.Inspected ||
            IndexChain(s, target) != IndexChain(s, referenced)) return false;
        Node first = RootNode(s, target), second = RootNode(s, referenced);
        if (first == null || second == null || first == second || first.Path == "" || second.Path == "" ||
            first.Hash == "" || first.Hash != second.Hash || first.AliasInferred || second.AliasInferred) return false;
        string firstPath = Resolve(s, first.Path, s.Root), secondPath = Resolve(s, second.Path, s.Root);
        if (!String.Equals(firstPath, secondPath, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(firstPath) || FileHash(s, firstPath) != first.Hash) return false;
        string targetSteps, referenceSteps;
        if (!VerifiedAncestorReference(s, target, first.Source, first.Hash, out targetSteps) ||
            !VerifiedAncestorReference(s, referenced, second.Source, second.Hash, out referenceSteps)) return false;
        proof = "{\"PhysicalRootPath\":" + Json(Portable(s, firstPath)) + ",\"PhysicalRootSHA256\":" + Json(first.Hash) +
            ",\"TargetRootLedgerSource\":" + Json(first.Source) + ",\"ReferencedRootLedgerSource\":" + Json(second.Source) +
            ",\"TargetSteps\":" + targetSteps + ",\"ReferencedSteps\":" + referenceSteps + "}";
        return true;
    }
    static void WriteCsv(string path, string[] header, IEnumerable<string[]> rows)
    {
        using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
        {
            writer.WriteLine(String.Join(",", header.Select(Quote)));
            foreach (string[] row in rows) writer.WriteLine(String.Join(",", row.Select(Quote)));
        }
    }
    static string Quote(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
    static string Json(string s)
    {
        return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r")
            .Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
    }
    static string Join(IEnumerable<string> values) { return String.Join(";", values.OrderBy(x => x, StringComparer.Ordinal)); }
    static string IndexChain(State s, Node n)
    {
        var chain = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        while (n.Parent != "" && seen.Add(n.Source))
        {
            chain.Add(n.Index == "" ? "unknown" : n.Index);
            Node parent;
            if (!s.Nodes.TryGetValue(n.Parent, out parent)) { chain.Add("missing"); break; }
            n = parent;
        }
        chain.Reverse(); return chain.Count == 0 ? "root" : String.Join("/", chain);
    }
    static void Recovery(State s, string manifest)
    {
        Input(s, manifest, true);
        if (!File.Exists(manifest)) return;
        string priorPath = "";
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var row in Csv(manifest))
        {
            s.RecoveryRows++;
            string source = Field(row, "Source"), rootId = Field(row, "RootOriginalId");
            Node fallback = RecoveryDisplay(s, source);
            RememberSource(fallback, source, 3);
            fallback.RootIds.Add(rootId); fallback.Wrappers.Add(Field(row, "WrapperChain"));
            try
            {
                Node root;
                Require(s.InventoryIds.TryGetValue(rootId, out root), "Recovery root inventory ID missing.");
                string rootPath = Resolve(s, Field(row, "Path"), Path.GetDirectoryName(manifest));
                Require(File.Exists(rootPath) && s.Paths.ContainsKey(rootPath) &&
                    s.Paths[rootPath] == root.Source, "Recovery root path/ID mismatch.");
                if (priorPath != rootPath) { payloads.Clear(); priorPath = rootPath; }
                byte[] bytes;
                if (!payloads.TryGetValue("", out bytes))
                { bytes = File.ReadAllBytes(rootPath); payloads[""] = bytes; }
                Require(root.Hash == Hash(bytes), "Recovery root bytes changed.");
                Node current = root;
                string display = root.Source, cacheKey = "";
                string chain = Field(row, "WrapperChain");
                var steps = chain.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                Require(steps.Length > 0 && steps.Length <= 16, "Recovery wrapper chain missing/excessive.");
                foreach (string raw in steps)
                {
                    string token = Regex.Replace(raw, @"\s+", "");
                    byte[] next;
                    cacheKey += "|" + token;
                    if (token == "{\"Type\":\"LZ10\"}")
                    {
                        if (!payloads.TryGetValue(cacheKey, out next))
                        { next = DecodeContainerLz10(bytes); payloads[cacheKey] = next; }
                        Inspect(s, current, bytes, 0);
                        Node decoded;
                        Require(s.MemberIndexes.TryGetValue(current.Source + "\0LZ10", out decoded),
                            "Independent LZ10 descendant missing.");
                        current = decoded; display += " > LZ10";
                    }
                    else
                    {
                        Match parsed = Regex.Match(token,
                            "^\\{\"Type\":\"NARC\",\"Index\":([0-9]+),\"Offset\":([0-9]+),\"Length\":([0-9]+)\\}$");
                        Require(parsed.Success && Magic(bytes) == "NARC", "Unsupported recovery wrapper step.");
                        int index = Int32.Parse(parsed.Groups[1].Value),
                            offset = Int32.Parse(parsed.Groups[2].Value), length = Int32.Parse(parsed.Groups[3].Value);
                        List<Member> members = Narc(bytes);
                        Require(index < members.Count && members[index].Index == index &&
                            members[index].Offset == offset && members[index].Length == length,
                            "Recovery NARC index/offset/length mismatch.");
                        if (!payloads.TryGetValue(cacheKey, out next))
                        {
                            next = new byte[length]; Buffer.BlockCopy(bytes, offset, next, 0, length);
                            payloads[cacheKey] = next;
                        }
                        Inspect(s, current, bytes, 0);
                        Node member;
                        Require(s.MemberIndexes.TryGetValue(current.Source + "\0" + index, out member),
                            "Independent NARC descendant missing.");
                        current = member; display += " > member[" + index.ToString("D4") + "]";
                    }
                    bytes = next;
                    s.SourceAliases[Source(display)] = current.Source;
                }
                Require(Source(source) == Source(display), "Recovery source chain differs from verified wrapper steps.");
                string decodedPath = Resolve(s, Field(row, "Decoded"), Path.GetDirectoryName(manifest));
                Require(File.Exists(decodedPath), "Recovered resource file missing.");
                string expected = Field(row, "DecodedSHA256");
                Require(expected != "" && String.Equals(Hash(bytes), expected, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(FileHash(s, decodedPath), expected, StringComparison.OrdinalIgnoreCase),
                    "Recovery decoded hash mismatch.");
                Require(Magic(bytes) == "BMD0" || Magic(bytes) == "BTX0" || Magic(bytes) == "BTP0",
                    "Recovery resource is not a recognized Nitro resource.");
                current.RootIds.Add(rootId); current.Wrappers.Add(chain); current.RecoveryRows++;
                RememberSource(current, source, 3);
                current.Status.Add("recovery-wrapper-verified"); root.Status.Add("recovery-descendants-verified");
                if (current.Path == "") current.Path = Portable(s, decodedPath);
                s.Paths[decodedPath] = current.Source;
                s.SourceAliases[Source(source)] = current.Source;
                if (fallback != current)
                {
                    Require(fallback.Inventory == 0 && fallback.Occurrences == 0 && !fallback.Inspected,
                        "Recovery display source conflicts with existing independently inspected source.");
                    s.Nodes.Remove(fallback.Source);
                }
                s.VerifiedRecoveryRows++;
            }
            catch (Exception ex)
            {
                if (!(ex is InvalidDataException || ex is OverflowException || ex is FormatException ||
                    ex is IOException || ex is ArgumentException)) throw;
                fallback.Reasons.Add("recovery-verification-failed");
                fallback.RecoveryRows++;
                fallback.Detail = ex.Message;
            }
        }
        string review = Path.Combine(Path.GetDirectoryName(manifest), "review.csv");
        Input(s, review, false);
        if (File.Exists(review)) foreach (var row in Csv(review))
        {
            s.RecoveryReviews++;
            Node n = RecoveryDisplay(s, Field(row, "Source"));
            RememberSource(n, Field(row, "Source"), 3);
            n.RootIds.Add(Field(row, "OriginalId"));
            n.Reasons.Add("recovery-review:" + Field(row, "Reason"));
            // A recovery review's SourcePath denotes the wrapper, not this member's bytes.
            // Do not assign the wrapper's hash/existence to its unresolved descendant.
        }
    }
    static Node RecoveryDisplay(State s, string source)
    {
        string[] parts = Source(source).Split(new string[] { " > " }, StringSplitOptions.None);
        int first = Array.IndexOf(parts, "LZ10");
        if (first <= 0) return Get(s, source);
        Node current = Get(s, String.Join(" > ", parts.Take(first)));
        string display = current.Source;
        for (int i = first; i < parts.Length; i++)
        {
            string key = "";
            if (parts[i] == "LZ10") key = "LZ10";
            else
            {
                Match index = Regex.Match(parts[i], "^member\\[([0-9]+)\\]$");
                int value;
                if (index.Success && Int32.TryParse(index.Groups[1].Value, out value)) key = value.ToString();
            }
            Node next;
            if (key == "" || !s.MemberIndexes.TryGetValue(current.Source + "\0" + key, out next))
                return Get(s, current.Source + " > " + String.Join(" > ", parts.Skip(i)));
            current = next; display += " > " + parts[i];
            s.SourceAliases[Source(display)] = current.Source;
        }
        s.SourceAliases[Source(source)] = current.Source;
        return current;
    }
    static void AccountAliases(State s)
    {
        var children = new Dictionary<string, List<Node>>(StringComparer.Ordinal);
        foreach (Node node in s.Nodes.Values)
        {
            if (node.Parent == "") continue;
            List<Node> list;
            if (!children.TryGetValue(node.Parent, out list)) children[node.Parent] = list = new List<Node>();
            list.Add(node);
        }
        foreach (Node alias in s.Nodes.Values.Where(x => x.Alias != "" && x.Container).ToArray())
        {
            Node canonical;
            if (!s.Nodes.TryGetValue(alias.Alias, out canonical))
            { alias.Reasons.Add("alias-target-missing"); s.AliasLedgerComplete = false; continue; }
            var seen = new HashSet<string>(StringComparer.Ordinal) { alias.Source };
            while (canonical.Alias != "")
            {
                if (!seen.Add(canonical.Source) || !s.Nodes.TryGetValue(canonical.Alias, out canonical))
                {
                    alias.Reasons.Add("alias-target-missing-or-cyclic");
                    s.AliasLedgerComplete = false; canonical = null; break;
                }
            }
            if (canonical == null) continue;
            var queue = new Queue<Tuple<Node, Node, int>>();
            queue.Enqueue(Tuple.Create(alias, canonical, 0));
            while (queue.Count > 0)
            {
                var pair = queue.Dequeue();
                List<Node> descendants;
                if (!children.TryGetValue(pair.Item2.Source, out descendants)) continue;
                if (pair.Item3 >= 32)
                { alias.Reasons.Add("alias-descendant-cycle-or-depth-limit"); s.AliasLedgerComplete = false; continue; }
                foreach (Node original in descendants)
                {
                    Node projected = null;
                    if (original.Index != "")
                    {
                        string index = pair.Item2.Format == "LZ10" ? "LZ10" : original.Index;
                        s.MemberIndexes.TryGetValue(pair.Item1.Source + "\0" + index, out projected);
                    }
                    if (projected == null)
                    {
                        string prefix = pair.Item2.Source + " > ";
                        string suffix = original.Source.StartsWith(prefix, StringComparison.Ordinal) ?
                            original.Source.Substring(prefix.Length) :
                            "@inventory-child-" + Hash(Encoding.UTF8.GetBytes(original.Source)).Substring(0, 16);
                        string source = pair.Item1.Source + " > " + suffix;
                        if (!s.Nodes.TryGetValue(source, out projected))
                        {
                            projected = Get(s, source);
                            projected.Parent = pair.Item1.Source; projected.Index = original.Index;
                            projected.Container = original.Container; projected.Alias = original.Source;
                            projected.AliasInferred = true; projected.AliasExpectedHash = original.Hash;
                            projected.Reasons.Add("alias-descendant-payload-not-independently-inspected");
                            projected.Status.Add("alias-descendant-inferred");
                            projected.Detail = "Known canonical descendant: " + original.Source +
                                "; expected header=" + original.Signature + "; usage/existence not inherited.";
                        }
                    }
                    projected.Status.Add("archive-alias-descendant-accounted");
                    queue.Enqueue(Tuple.Create(projected, original, pair.Item3 + 1));
                }
            }
        }
        if (s.Nodes.Values.Any(x => x.Reasons.Contains("alias-target-missing"))) s.AliasLedgerComplete = false;
    }
    static string CoverageStatus(Node n)
    {
        bool reviewed = n.Reviews > 0 || n.Reasons.Any(x => x.StartsWith("recovery-review:", StringComparison.Ordinal));
        if (n.Assets.Count > 0)
            return reviewed ? "partial-exported-reviewed" : "partial-exported";
        if (reviewed) return "reviewed-not-exported";
        if (n.Candidates > 0) return "candidate-not-exported";
        if (n.Reasons.Count == 0) return "format-accounted-no-texture";
        if (n.AliasInferred) return "alias-descendant-unknown";
        if (n.Format == "Unknown") return "unknown-blocked";
        if (n.Container) return "container-blocked";
        if (n.Format == "VerifiedAnimationNonTexture") return "nontexture-with-ledger-blockers";
        return "not-exported-blocked";
    }
    static bool HistoricalIssueResolved(Node n)
    {
        return n.Status.Any(x => x.EndsWith(":failed", StringComparison.OrdinalIgnoreCase)) &&
            n.Exists && n.Inspected && n.Format != "Unknown" && n.Assets.Count > 0 &&
            n.Reviews == 0 && n.MissingCandidates == 0 &&
            !n.Reasons.Any(x => x.StartsWith("recovery-review:", StringComparison.Ordinal) ||
                x.StartsWith("missing-", StringComparison.Ordinal) ||
                x.Contains("conflict") || x.Contains("invalid") || x.Contains("mismatch") || x == "source-missing");
    }
    public static void Run(string workspace, string library, string candidates, string output, Action<string> progress,
        string[] recoveryManifests)
    {
        Run(workspace, library, candidates, output, progress, recoveryManifests, CancellationToken.None);
    }

    // The token stops the run between packs, so a long audit can be cancelled without a dialog and
    // without leaving a half-written ledger.
    public static void Run(string workspace, string library, string candidates, string output, Action<string> progress,
        string[] recoveryManifests, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var s = new State { Root = workspace.TrimEnd('\\'), Library = library.TrimEnd('\\') };
        Require(Directory.Exists(s.Root), "Workspace missing.");
        Require(!Directory.Exists(output) && !File.Exists(output), "Output must be a fresh directory.");
        foreach (string input in new string[] { Path.Combine(s.Root, "UNPACKED"), s.Library })
            Require(!output.StartsWith(input + "\\", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(output, input, StringComparison.OrdinalIgnoreCase), "Output is inside an input.");
        // Pass 1 indexes inventories; no scans per candidate/occurrence.
        var inventories = Directory.GetDirectories(s.Root).Select(x => Path.Combine(x, "files.csv"))
            .Where(File.Exists).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        foreach (string manifest in inventories)
        {
            if (progress != null) progress("Indexing " + Portable(s, manifest));
            Input(s, manifest, true);
            var rows = Csv(manifest).ToArray();
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            int inspected = 0;
            foreach (var row in rows)
            {
                if ((inspected & 1023) == 0) token.ThrowIfCancellationRequested();
                if (++inspected % 10000 == 0 && progress != null)
                    progress("Inventory records: " + inspected + " / " + rows.Length);
                string source = Field(row, "Source");
                if (source == "") { s.Global.Add(new string[] { "", "inventory-source-missing", Portable(s, manifest) }); continue; }
                Node n = Get(s, source); RememberSource(n, source, 2); n.Inventory++;
                n.Status.Add(Path.GetFileName(Path.GetDirectoryName(manifest)) + ":" + Field(row, "Status"));
                string id = Field(row, "Id");
                if (id != "")
                {
                    ids[id] = n.Source;
                    s.InventoryIds[Path.GetFileName(Path.GetDirectoryName(manifest)) + ":" + id] = n;
                    n.InventoryKeys.Add(Path.GetFileName(Path.GetDirectoryName(manifest)) + ":" + id);
                }
                string path = Resolve(s, Field(row, "Path"), s.Root);
                if (path != "")
                {
                    s.Paths[path] = n.Source;
                    if (n.Path == "") n.Path = Portable(s, path);
                    if (File.Exists(path))
                    {
                        string hash = FileHash(s, path);
                        if (n.Hash != "" && n.Hash != hash) n.Reasons.Add("inventory-byte-conflict");
                        n.Hash = hash; n.Exists = true;
                        string declared = Field(row, "SHA256");
                        if (declared != "" && !String.Equals(hash, declared, StringComparison.OrdinalIgnoreCase))
                            n.Reasons.Add("inventory-hash-mismatch");
                    }
                    else n.Reasons.Add("missing-inventory-source");
                }
            }
            foreach (var row in rows)
            {
                string source = Field(row, "Source"); if (source == "") continue;
                Node n = Get(s, source); string parent = Field(row, "Parent"), parentSource;
                if (parent != "" && ids.TryGetValue(parent, out parentSource))
                {
                    if (n.Parent != "" && n.Parent != parentSource) n.Reasons.Add("ancestor-conflict");
                    n.Parent = parentSource;
                }
                else if (parent != "") n.Reasons.Add("missing-inventory-parent");
                string alias = Field(row, "CanonicalId");
                if (alias != "" && ids.TryGetValue(alias, out parentSource)) n.Alias = parentSource;
                else if (alias != "") n.Reasons.Add("alias-target-missing");
            }
        }
        foreach (Node n in s.Nodes.Values)
        {
            if (n.Parent == "") continue;
            List<Node> list;
            if (!s.InventoryChildren.TryGetValue(n.Parent, out list))
                s.InventoryChildren[n.Parent] = list = new List<Node>();
            list.Add(n);
            if (n.Hash == "") continue;
            string key = n.Parent + "\0" + n.Hash;
            if (!s.InventoryPayloads.TryGetValue(key, out list))
                s.InventoryPayloads[key] = list = new List<Node>();
            list.Add(n);
        }
        string unpacked = Path.Combine(s.Root, "UNPACKED"), data = Path.Combine(unpacked, "data");
        if (progress != null) progress("Inspecting original UNPACKED bytes.");
        if (!Directory.Exists(unpacked)) s.Global.Add(new string[] { "", "missing-unpacked", "UNPACKED" });
        else
        {
            string[] originals = Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            for (int index = 0; index < originals.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                string path = originals[index];
                if (progress != null)
                    progress("Pack " + (index + 1) + "/" + originals.Length + ": " + Portable(s, path));
                string source = path.StartsWith(data + "\\", StringComparison.OrdinalIgnoreCase) ?
                    path.Substring(data.Length + 1) : "@system\\" + path.Substring(unpacked.Length + 1);
                Node n = Get(s, source); n.Original = true; n.Path = Portable(s, path); s.Paths[path] = n.Source;
                RememberSource(n, source, 2);
                if (n.Inventory == 0) n.Reasons.Add("original-missing-from-inventories");
                try { Inspect(s, n, File.ReadAllBytes(path), 0); }
                catch (IOException ex) { n.Reasons.Add("source-read-failed"); n.Detail = ex.Message; }
            }
        }
        // Remaining inventory-only descendants (including opaque GP1/GPC2 extractions) are inspected,
        // but their parent-to-payload relation is not certified without independent decoding.
        foreach (Node n in s.Nodes.Values.ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (!s.Nodes.ContainsKey(n.Source)) continue;
            if (!n.Inspected && n.Path != "" && File.Exists(Path.Combine(s.Root, n.Path)))
                Inspect(s, n, File.ReadAllBytes(Path.Combine(s.Root, n.Path)), 0);
        }
        if (recoveryManifests != null) foreach (string manifest in recoveryManifests)
        {
            if (progress != null) progress("Verifying recovery manifest " + Portable(s, manifest));
            Recovery(s, manifest);
        }
        string occurrences = Path.Combine(library, "occurrences.csv"),
            reviews = Path.Combine(library, "review.csv"), assets = Path.Combine(library, "assets.csv");
        if (progress != null) progress("Indexing canonical assets and current occurrences/reviews/candidates.");
        foreach (string path in new string[] { occurrences, reviews, assets, candidates }) Input(s, path, true);
        var assetMap = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(assets)) foreach (var row in Csv(assets))
        {
            s.AssetRows++;
            string id = Field(row, "AssetId"), path = Resolve(s, Field(row, "Path"), library);
            if (id == "" || path == "" || !File.Exists(path))
                s.Global.Add(new string[] { "", "missing-canonical-asset", id });
            else assetMap[id] = Portable(s, path) + "|" + FileHash(s, path);
        }
        if (File.Exists(occurrences)) foreach (var row in Csv(occurrences))
        {
            s.OccurrenceRows++; Node n = Match(s, row, library, 4); n.Occurrences++;
            s.OccurrenceKeys.Add(CandidateKey(s, row, library));
            CheckSourcePath(s, n, row, library);
            string asset;
            if (assetMap.TryGetValue(Field(row, "AssetId"), out asset)) n.Assets.Add(asset);
            else n.Reasons.Add("occurrence-asset-missing");
        }
        if (File.Exists(reviews)) foreach (var row in Csv(reviews))
        {
            s.ReviewRows++; Node n = Match(s, row, library, 3); n.Reviews++;
            n.Reasons.Add("library-review:" + Field(row, "Reason"));
            CheckSourcePath(s, n, row, library);
        }
        if (File.Exists(candidates)) foreach (var row in Csv(candidates))
        {
            s.CandidateRows++; Node n = Match(s, row, Path.GetDirectoryName(candidates), 5); n.Candidates++;
            CheckSourcePath(s, n, row, Path.GetDirectoryName(candidates));
            if (!s.OccurrenceKeys.Contains(CandidateKey(s, row, Path.GetDirectoryName(candidates))))
            { n.MissingCandidates++; n.Reasons.Add("candidate-without-library-occurrence"); }
        }
        foreach (Node n in s.Nodes.Values.ToArray())
        {
            if (n.Parent != "" && !s.Nodes.ContainsKey(n.Parent))
            { Get(s, n.Parent).Reasons.Add("missing-ancestor-source"); n.Reasons.Add("missing-ancestor-source"); }
        }
        AccountAliases(s);
        // Pre-index children once. Alias coverage never inherits occurrences from the canonical source.
        var children = new Dictionary<string, List<Node>>(StringComparer.Ordinal);
        foreach (Node n in s.Nodes.Values)
        {
            if (n.Parent == "") continue;
            List<Node> list;
            if (!children.TryGetValue(n.Parent, out list)) children[n.Parent] = list = new List<Node>();
            list.Add(n);
        }
        foreach (Node n in s.Nodes.Values)
        {
            if (!n.Exists) n.Reasons.Add("source-missing");
            if (n.Format == "Unknown") n.Reasons.Add("unknown-header");
            if (n.Alias != "")
            {
                Node canonical;
                if (!s.Nodes.TryGetValue(n.Alias, out canonical) || n.Hash == "" || n.Hash != canonical.Hash)
                    n.Reasons.Add("unverified-archive-alias");
                n.Reasons.Add("archive-alias-usage-not-certified");
            }
            if (n.Parent != "" && n.Index == "") n.Reasons.Add("member-index-or-payload-link-unverified");
            if (!n.Container && n.Format != "VerifiedAnimationNonTexture" && n.Occurrences == 0)
                n.Reasons.Add("no-library-occurrence");
            if (n.Format == "SPR") n.Reasons.Add("sprite-frame-and-animation-usage-not-certified");
            if (n.Format == "GraphicsOrUsageResource") n.Reasons.Add("texture-palette-binding-completeness-not-certified");
            if (n.Container && !children.ContainsKey(n.Source) && !n.Detail.Contains("VerifiedMemberCount=0"))
                n.Reasons.Add("container-descendants-missing");
        }
        // Descendant blockers roll up to all ancestors while keeping source-exported separate.
        foreach (Node n in s.Nodes.Values)
        {
            if (n.Reasons.Count == 0) continue;
            string parent = n.Parent; var seen = new HashSet<string>();
            while (parent != "" && seen.Add(parent))
            {
                Node ancestor;
                if (!s.Nodes.TryGetValue(parent, out ancestor)) break;
                ancestor.Reasons.Add("descendant-usage-blocker"); parent = ancestor.Parent;
            }
            if (parent != "") n.Reasons.Add("ancestor-cycle");
        }
        Directory.CreateDirectory(output);
        if (progress != null) progress("Writing " + s.Nodes.Count + " coverage sources.");
        WriteCsv(Path.Combine(output, "coverage.csv"), new string[] {
            "LedgerKey","Source","Ancestor","MemberIndex","MemberIndexChain","Path","SHA256","Bytes","SourceExists",
            "Original","InventoryRows","InventoryStatuses","Header","InnerHeader","Format","AliasOf",
            "Candidates","Occurrences","ReviewRows","CandidatesWithoutOccurrence","SourceExported",
            "UsageComplete","Blockers","CanonicalAssetsAndSHA256","Detail","StableSourceKey",
            "SourceRelativePath","SourceSHA256","ArchiveChain","RootOriginalIds","RecoveryRows","ReplacementMetadata",
            "CoverageStatus","AliasDescendantInferred","AliasExpectedSHA256","HistoricalInventoryFailureResolved",
            "LedgerSource","SourceAliases","SourceAliasKeys","ArchiveMemberMetadata","ProvenanceBindings"
        }, s.Nodes.Values.Select(n => new string[] {
            n.Source + "|indexes=" + IndexChain(s, n),
            n.OriginalSource,n.Parent,n.Index,IndexChain(s, n),n.Path,n.Hash,n.Bytes.ToString(),n.Exists.ToString(),n.Original.ToString(),
            n.Inventory.ToString(),Join(n.Status),n.Signature,n.Inner,n.Format,n.Alias,n.Candidates.ToString(),
            n.Occurrences.ToString(),n.Reviews.ToString(),n.MissingCandidates.ToString(),
            (n.Assets.Count > 0).ToString(),(n.Reasons.Count == 0).ToString(),Join(n.Reasons),Join(n.Assets),n.Detail,
            Hash(Encoding.UTF8.GetBytes(n.OriginalSource)),n.Path,n.Hash,
            IndexChain(s, n),Join(n.RootIds),n.RecoveryRows.ToString(),
            "{\"ReadOnly\":true,\"WriteBackSupported\":false,\"RootOriginalIds\":" + Json(Join(n.RootIds)) +
                ",\"WrapperChain\":" + Json(Join(n.Wrappers)) + ",\"AliasInferred\":" +
                (n.AliasInferred ? "true" : "false") + ",\"ExpectedSourceSHA256\":" + Json(n.AliasExpectedHash) +
                ",\"ArchiveMember\":" + (n.ArchiveMemberMetadata == "" ? "null" : n.ArchiveMemberMetadata) + "}",
            CoverageStatus(n),n.AliasInferred.ToString(),n.AliasExpectedHash,HistoricalIssueResolved(n).ToString(),
            n.Source,"[" + String.Join(",", n.ObservedSources.OrderBy(x => x, StringComparer.Ordinal).Select(Json)) + "]",
            "[" + String.Join(",", n.ObservedSources.OrderBy(x => x, StringComparer.Ordinal).Select(x =>
                "{\"Source\":" + Json(x) + ",\"StableSourceKey\":" + Json(Hash(Encoding.UTF8.GetBytes(x))) + "}")) + "]",
            n.ArchiveMemberMetadata,"[" + String.Join(",", n.ProvenanceBindings.OrderBy(x => x, StringComparer.Ordinal)) + "]"
        }));
        var blockers = new List<string[]>(s.Global);
        foreach (Node n in s.Nodes.Values)
            foreach (string reason in n.Reasons.OrderBy(x => x, StringComparer.Ordinal))
                blockers.Add(new string[] { n.Source, reason, n.Hash });
        WriteCsv(Path.Combine(output, "blockers.csv"), new string[] { "Source", "Reason", "SHA256OrInput" }, blockers);
        var summary = new StringBuilder();
        int missingDispositions = s.Global.Count(x => x[1] == "inventory-source-missing") +
            s.Nodes.Values.Count(x => x.Reasons.Contains("unmapped-provenance"));
        bool audited = s.AliasLedgerComplete && s.Global.Count == 0 && missingDispositions == 0;
        summary.Append("{\n  \"SchemaVersion\": 1,\n  \"Complete\": false,\n  \"FullyExported\": false,\n");
        summary.Append("  \"CoverageAudited\": " + (audited ? "true" : "false") + ",\n");
        summary.Append("  \"CoverageAuditedDefinition\": \"All supplied source inventory rows, original UNPACKED files and known canonical archive-alias descendants are represented. Unknown inferred payloads and usages remain blockers; this is not full-game completeness.\",\n");
        summary.Append("  \"SourceExportedDefinition\": \"At least one current library occurrence with an existing canonical asset; not all textures/usages.\",\n");
        summary.Append("  \"UsageCompleteDefinition\": \"No source, review, descendant, layout, palette, alias or unknown-format blockers. Recognized graphics alone cannot certify usage completeness.\",\n");
        summary.Append("  \"Policies\": [\"Unknown is a blocker, never verified nongraphics.\",");
        summary.Append("\"Only structurally checked BCA0/JNT0, BMA0/MAT0, BVA0/VIS0, BTA0/SRT0, BTP0/PAT0 animation files are format-only non-texture; external texture usage is not evaluated.\",");
        summary.Append("\"SPR structural validation precedes strict LZ10 decode. Overlapping SPR-like headers require strict LZ10 decoding to a recognized resource; valid SPRs never become compressed wrappers. LZ10 output has its own hashed child and inner signature; successful decompression does not prove graphics.\",");
        summary.Append("\"Independent NARC, raw GPC1, GPC2 and PAC enumeration establishes member indexes. GPC2 metadata/member compression, filename CRCs and decoded hashes are verified. Packed GP1 is independently decoded and structurally checked as GPC1. Invalid/unsupported containers remain opaque blockers; unreferenced GPC2 payload bytes remain usage blockers.\",");
        summary.Append("\"Archive aliases never inherit occurrence/usage completeness. Identical verified archives are independently enumerated.\",");
        summary.Append("\"Opaque archive aliases project all known canonical descendants into the ledger, but never inherit source existence, actual SHA256, graphics classification or occurrences. AliasExpectedSHA256 is expected canonical evidence only; inferred descendants remain unknown blockers.\",");
        summary.Append("\"PAC names use strict CP932 decode/encode byte round trips, not ASCII replacement. Read-only member metadata retains all 64 name bytes, index, record/data offsets and stride. A large proprietary compression-length interpretation of a filename prefix is not evidence of compression.\",");
        summary.Append("\"Alternate PAC ::member inventory spellings share a ledger identity only after independent enumeration proves a unique exact member name and matching actual payload SHA256 under the same parent. Original spellings and stable source keys are retained; archive aliases never inherit occurrences. Conflicting payloads and duplicate names remain unbound blockers.\",");
        summary.Append("\"A provenance SourcePath may refer to an ancestor container rather than leaf bytes. Acceptance requires matching actual/declared referenced-file hashes and every ancestor-to-leaf edge in the independent member index. Referenced and leaf hashes remain separate in ProvenanceBindings; sibling aliases, unverified edges and bad declarations remain blockers. Ancestor paths are never assigned as leaf payload paths.\",");
        summary.Append("\"Recovery manifests are independently verified against namespaced original inventory IDs, strict LZ10 and NARC member indexes/offsets/lengths and decoded SHA256. Display chains alias the same indexed ledger nodes; recovery reviews remain blockers. Metadata is read-only, not a write-back capability.\",");
        summary.Append("\"All library reviews and candidates absent from occurrences block usage; no language/development exclusion silently certifies a source.\",");
        summary.Append("\"Old inventory failed statuses are historical observations, not current failure blockers. HistoricalInventoryFailureResolved requires current hashed source inspection, an existing canonical occurrence, no active review or missing candidates and no source integrity failure. Native SPR selectors 0 through 7 are structurally inspected; frame/animation usage completeness remains uncertified.\",");
        summary.Append("\"ROM filesystem sources are relative to UNPACKED\\\\data; extracted system artifacts use @system. Archive chains use >. Paths are workspace-relative; unknown indexes remain explicit.\",");
        summary.Append("\"Sources are SHA256-byte hashed; canonical PNG hashes are byte hashes, not pixel-equivalence verification. No all-frame/all-palette claim.\",");
        summary.Append("\"This is a read-only audit of existing artifacts, not a full ROM extraction or runtime-reference analysis.\"],\n");
        summary.Append("  \"StableSourceKeyDefinition\": \"SHA256 of the exact UTF8 Source text, preferring current candidate then occurrence provenance. LedgerSource/LedgerKey retain the normalized indexed identity. SourceAliases and SourceAliasKeys explicitly identify alternate observed spellings/recovery display chains.\",\n");
        var counts = new Dictionary<string, int> {
            {"Sources",s.Nodes.Count},{"OriginalFiles",s.Nodes.Values.Count(x => x.Original)},
            {"OriginalFilesMissingInventory",s.Nodes.Values.Count(x => x.Original && x.Inventory == 0)},
            {"SourceExported",s.Nodes.Values.Count(x => x.Assets.Count > 0)},
            {"UsageComplete",s.Nodes.Values.Count(x => x.Reasons.Count == 0)},
            {"SourcesBlocked",s.Nodes.Values.Count(x => x.Reasons.Count > 0)},
            {"UnknownSources",s.Nodes.Values.Count(x => x.Format == "Unknown")},
            {"OpaqueContainers",s.Nodes.Values.Count(x => x.Format == "OpaqueGPC2" || x.Format == "OpaquePackedGP1")},
            {"VerifiedAnimationNonTextures",s.Nodes.Values.Count(x => x.Format == "VerifiedAnimationNonTexture")},
            {"ArchiveAliases",s.Nodes.Values.Count(x => x.Alias != "")},
            {"AliasDescendantsInferred",s.Nodes.Values.Count(x => x.AliasInferred)},
            {"HistoricalInventoryFailuresResolved",s.Nodes.Values.Count(HistoricalIssueResolved)},
            {"GlobalInputErrors",s.Global.Count},{"MissingSourceDispositions",missingDispositions},
            {"MissingInputFiles",s.Global.Count(x => x[1] == "missing-input")},
            {"MissingSourceFiles",s.Nodes.Values.Count(x => x.Reasons.Contains("missing-inventory-source") ||
                x.Reasons.Contains("missing-provenance-source") || x.Reasons.Contains("source-read-failed"))},
            {"UnverifiedSourceExistence",s.Nodes.Values.Count(x => !x.Exists)},
            {"MissingAliasDispositions",s.Nodes.Values.Count(x =>
                x.Reasons.Contains("alias-target-missing") || x.Reasons.Contains("alias-target-missing-or-cyclic") ||
                x.Reasons.Contains("alias-descendant-cycle-or-depth-limit"))},
            {"RecoveryVerificationFailures",s.Nodes.Values.Count(x => x.Reasons.Contains("recovery-verification-failed"))},
            {"CandidateRows",s.CandidateRows},{"OccurrenceRows",s.OccurrenceRows},{"ReviewRows",s.ReviewRows},
            {"CanonicalAssetRows",s.AssetRows},{"RecoveryRows",s.RecoveryRows},
            {"VerifiedRecoveryRows",s.VerifiedRecoveryRows},{"RecoveryReviewRows",s.RecoveryReviews},
            {"BlockerRows",blockers.Count}
        };
        summary.Append("  \"Counts\": {" + String.Join(",", counts.Select(x => Json(x.Key) + ":" + x.Value)) + "},\n");
        summary.Append("  \"Statuses\": {" + String.Join(",", s.Nodes.Values.GroupBy(CoverageStatus)
            .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => Json(x.Key) + ":" + x.Count())) + "},\n");
        summary.Append("  \"Inputs\": [" + String.Join(",", s.Inputs.Select(x =>
            "{\"Path\":" + Json(x[0]) + ",\"SHA256\":" + Json(x[1]) + "}")) + "]\n}\n");
        File.WriteAllText(Path.Combine(output, "summary.json"), summary.ToString(), new UTF8Encoding(false));
    }
}
