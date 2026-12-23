using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// F1: Measured incremental preparation and caching (model layer).
// Cache keys include source/context/dependency/tool versions.
// Corruption and dependency changes trigger rebuild. No integrity checks skipped.
//
// Resource-level incremental processing (Agent 2, 2026-12-18):
// A resource store keeps one record per stable resource identity with its content
// SHA-256, independent decoder and processor versions, dependencies and artifact
// hashes. A run reprocesses only resources whose content, decoder version,
// processor version, dependency state or artifact bytes changed. Unchanged records
// are kept as they are. New objects are written before the index and manifest are
// replaced, index first and manifest last. The index stores the SHA-256 of the
// manifest it was built from, so an interrupted run never leaves a trusted index
// that disagrees with the manifest: the next load rejects it and rebuilds it. After
// the manifest commit succeeds, the store removes its own content-addressed object
// files that no record in the new manifest references; before the commit it never
// deletes an object, so a failed or interrupted run leaves the old manifest valid.

public class DqixPreparationStageReceipt
{
    public string Stage = "";
    public string SourceHash = "";
    public string Context = "";
    public string DependencyVersion = "";
    public string ToolVersion = "";
    public string ResultHash = "";
    public bool Validated = false;
    public DateTime CreatedAt = DateTime.UtcNow;
    public string CacheKey = "";

    public string ComputeKey()
    {
        string input = Stage + "|" + SourceHash + "|" + Context + "|" + DependencyVersion + "|" + ToolVersion;
        using (var sha = SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder();
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            CacheKey = sb.ToString();
            return CacheKey;
        }
    }
}

public class DqixPreparationCache
{
    public string Root = "";
    public long MaxBytes = 1024L * 1024L * 1024L;
    public int MaxEntries = 10000;

    public DqixPreparationCache() { }
    public DqixPreparationCache(string root) { Root = root; }

    public string StageDirectory(string stage)
    {
        if (string.IsNullOrEmpty(Root)) throw new InvalidOperationException("Root not set");
        if (string.IsNullOrEmpty(stage)) stage = "default";
        if (stage.IndexOf("..", StringComparison.Ordinal) >= 0) throw new ArgumentException("unsafe stage name");
        if (stage.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0) throw new ArgumentException("unsafe stage name");
        if (Path.IsPathRooted(stage)) throw new ArgumentException("unsafe stage name");
        return Path.Combine(Root, "generated", "stages", stage);
    }

    // Legacy four-argument form. It compares the receipt with its own recorded context; use the
    // five-argument form with the current context to detect a changed context.
    public bool IsValidReceipt(DqixPreparationStageReceipt receipt, string currentSourceHash, string currentDependencyVersion, string currentToolVersion)
    {
        if (receipt == null) return false;
        return IsValidReceipt(receipt, currentSourceHash, receipt.Context, currentDependencyVersion, currentToolVersion);
    }

    public bool IsValidReceipt(DqixPreparationStageReceipt receipt, string currentSourceHash, string currentContext, string currentDependencyVersion, string currentToolVersion)
    {
        if (receipt == null) return false;
        if (!receipt.Validated) return false;
        if (!string.Equals(receipt.SourceHash, currentSourceHash, StringComparison.Ordinal)) return false;
        if (!string.Equals(receipt.Context, currentContext, StringComparison.Ordinal)) return false;
        if (!string.Equals(receipt.DependencyVersion, currentDependencyVersion, StringComparison.Ordinal)) return false;
        if (!string.Equals(receipt.ToolVersion, currentToolVersion, StringComparison.Ordinal)) return false;
        // Recompute key into a local variable; never mutate the stored receipt.
        string recomputed = ComputeKeyFor(receipt);
        if (!string.Equals(recomputed, receipt.CacheKey, StringComparison.Ordinal)) return false;
        return true;
    }

    // The five-argument form plus a check that the output file still matches ResultHash.
    public bool IsValidReceipt(DqixPreparationStageReceipt receipt, string currentSourceHash, string currentContext, string currentDependencyVersion, string currentToolVersion, string outputPath)
    {
        if (!IsValidReceipt(receipt, currentSourceHash, currentContext, currentDependencyVersion, currentToolVersion)) return false;
        if (string.IsNullOrEmpty(outputPath)) return false;
        return VerifyOutput(outputPath, receipt.ResultHash);
    }

    public static string ComputeKeyFor(DqixPreparationStageReceipt r)
    {
        if (r == null) return "";
        string input = r.Stage + "|" + r.SourceHash + "|" + r.Context + "|" + r.DependencyVersion + "|" + r.ToolVersion;
        using (var sha = SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder();
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    // A receipt is corrupt when it is missing, empty, has no matching sidecar hash, does not parse
    // as a JSON object with Stage and CacheKey, or its stored CacheKey does not match its fields.
    public bool IsCorrupt(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return true;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Length == 0) return true;
            string sidecar = path + ".sha256";
            if (!File.Exists(sidecar)) return true;
            string expected = File.ReadAllText(sidecar, Encoding.UTF8).Trim();
            if (expected.Length != 64) return true;
            byte[] bytes = File.ReadAllBytes(path);
            string actual = HashBytes(bytes);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) return true;
            string text = Encoding.UTF8.GetString(bytes);
            // Strip UTF-8 BOM if present.
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            if (string.IsNullOrWhiteSpace(text)) return true;
            object parsed = DqixResourceJson.Parse(text);
            Dictionary<string, object> obj = parsed as Dictionary<string, object>;
            if (obj == null) return true;
            if (!obj.ContainsKey("Stage") || !obj.ContainsKey("CacheKey")) return true;
            DqixPreparationStageReceipt receipt = ReceiptFromObject(obj);
            if (receipt == null) return true;
            if (!string.Equals(ComputeKeyFor(receipt), receipt.CacheKey, StringComparison.Ordinal)) return true;
            return false;
        }
        catch { return true; }
    }

    public void WriteReceipt(DqixPreparationStageReceipt receipt, string outputPath)
    {
        if (receipt == null) throw new ArgumentNullException("receipt");
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("An output path is required.");
        receipt.ComputeKey();
        string dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string json = SimpleJson(receipt);
        byte[] bytes = new UTF8Encoding(false).GetBytes(json);
        string tmp = outputPath + ".tmp-" + Guid.NewGuid().ToString("N");
        string sidecar = outputPath + ".sha256";
        string sidecarTmp = sidecar + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (new FileInfo(tmp).Length == 0) throw new IOException("staged write produced empty file");
            string hash = HashBytes(File.ReadAllBytes(tmp));
            byte[] sidecarBytes = new UTF8Encoding(false).GetBytes(hash);
            using (FileStream stream = new FileStream(sidecarTmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(sidecarBytes, 0, sidecarBytes.Length);
                stream.Flush(true);
            }
            ReplaceFile(tmp, outputPath);
            ReplaceFile(sidecarTmp, sidecar);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            try { if (File.Exists(sidecarTmp)) File.Delete(sidecarTmp); } catch { }
        }
    }

    public DqixPreparationStageReceipt ReadReceipt(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        if (IsCorrupt(path)) return null;
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (json.Length > 0 && json[0] == '\uFEFF') json = json.Substring(1);
            object parsed = DqixResourceJson.Parse(json);
            Dictionary<string, object> obj = parsed as Dictionary<string, object>;
            if (obj == null) return null;
            DqixPreparationStageReceipt receipt = ReceiptFromObject(obj);
            if (receipt == null) return null;
            if (!string.Equals(ComputeKeyFor(receipt), receipt.CacheKey, StringComparison.Ordinal)) return null;
            return receipt;
        }
        catch { return null; }
    }

    static DqixPreparationStageReceipt ReceiptFromObject(Dictionary<string, object> obj)
    {
        if (obj == null) return null;
        var r = new DqixPreparationStageReceipt();
        r.Stage = DqixResourceJson.Text(obj, "Stage");
        r.SourceHash = DqixResourceJson.Text(obj, "SourceHash");
        r.Context = DqixResourceJson.Text(obj, "Context");
        r.DependencyVersion = DqixResourceJson.Text(obj, "DependencyVersion");
        r.ToolVersion = DqixResourceJson.Text(obj, "ToolVersion");
        r.ResultHash = DqixResourceJson.Text(obj, "ResultHash");
        r.CacheKey = DqixResourceJson.Text(obj, "CacheKey");
        r.Validated = DqixResourceJson.Bool(obj, "Validated");
        string created = DqixResourceJson.Text(obj, "CreatedAt");
        DateTime createdValue;
        if (!string.IsNullOrEmpty(created) && DateTime.TryParse(created, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out createdValue))
            r.CreatedAt = createdValue;
        return r;
    }

    // Minimal JSON serialization (no external deps).
    private static string SimpleJson(DqixPreparationStageReceipt r)
    {
        return "{"
            + "\"Stage\":\"" + DqixResourceJson.Escape(r.Stage) + "\","
            + "\"SourceHash\":\"" + DqixResourceJson.Escape(r.SourceHash) + "\","
            + "\"Context\":\"" + DqixResourceJson.Escape(r.Context) + "\","
            + "\"DependencyVersion\":\"" + DqixResourceJson.Escape(r.DependencyVersion) + "\","
            + "\"ToolVersion\":\"" + DqixResourceJson.Escape(r.ToolVersion) + "\","
            + "\"ResultHash\":\"" + DqixResourceJson.Escape(r.ResultHash) + "\","
            + "\"Validated\":" + (r.Validated ? "true" : "false") + ","
            + "\"CreatedAt\":\"" + DqixResourceJson.Escape(r.CreatedAt.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)) + "\","
            + "\"CacheKey\":\"" + DqixResourceJson.Escape(r.CacheKey) + "\""
            + "}";
    }

    static string HashBytes(byte[] bytes)
    {
        using (var sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    static void ReplaceFile(string source, string target)
    {
        if (File.Exists(target)) File.Replace(source, target, null);
        else File.Move(source, target);
    }

    // Verify an output file against an expected hash (ResultHash).
    public bool VerifyOutput(string path, string expectedHash)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        if (string.IsNullOrEmpty(expectedHash)) return false;
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            string actual = HashBytes(bytes);
            return string.Equals(actual, expectedHash, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // Partial result marker: a partial result is NOT a validated complete checkpoint.
    public bool IsPartialResult(DqixPreparationStageReceipt receipt)
    {
        return receipt == null || !receipt.Validated;
    }

    public void EnforceBounds(List<DqixPreparationStageReceipt> entries)
    {
        if (entries == null) return;
        while (entries.Count > MaxEntries) entries.RemoveAt(0);
    }

    // Byte-bound eviction: remove oldest until total size <= MaxBytes.
    public void EnforceByteBounds(List<DqixPreparationStageReceipt> entries, Func<DqixPreparationStageReceipt, long> sizeOf)
    {
        if (entries == null || sizeOf == null) return;
        long total = 0;
        foreach (var e in entries) total += sizeOf(e);
        int idx = 0;
        while (total > MaxBytes && idx < entries.Count)
        {
            total -= sizeOf(entries[idx]);
            entries.RemoveAt(idx);
        }
    }

    // Stage directory safety: reject traversal/absolute.
    public static bool IsSafeStageName(string stage)
    {
        if (string.IsNullOrEmpty(stage)) return false;
        if (stage.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
        if (stage.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0) return false;
        if (Path.IsPathRooted(stage)) return false;
        return true;
    }
}

// ---- Resource-level incremental processing ---------------------------------

public sealed class DqixResourceDescriptor
{
    public string Identity = "";
    public string Kind = "";
    public string SourcePath = "";
    public string ContainerChain = "";
    public string ContentSHA256 = "";
    public long Bytes = 0;
    public string[] DependsOn = new string[0];
}

public sealed class DqixResourceArtifact
{
    public string Path = "";
    public string SHA256 = "";
    public long Bytes = 0;
}

public sealed class DqixResourceInput
{
    public DqixResourceDescriptor Resource;
    public string OutputDirectory = "";
    public string StoreRoot = "";
}

public sealed class DqixResourceOutput
{
    public List<DqixResourceArtifact> Artifacts = new List<DqixResourceArtifact>();
    public string Status = "ok";
    public string Reason = "";
    public Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);
}

public delegate DqixResourceOutput DqixResourceProcessor(DqixResourceInput input);

public sealed class DqixResourceRecord
{
    public string Identity = "";
    public string Kind = "";
    public string SourcePath = "";
    public string ContainerChain = "";
    public string ContentSHA256 = "";
    public long Bytes = 0;
    public string DecoderVersion = "";
    public string ProcessorVersion = "";
    public string Status = "ok";
    public string Reason = "";
    public List<string> DependsOn = new List<string>();
    public List<DqixResourceArtifact> Artifacts = new List<DqixResourceArtifact>();
    public Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);
}

public sealed class DqixResourcePlanEntry
{
    public string Identity = "";
    public string Kind = "";
    public string Reason = "";
    public DqixResourceDescriptor Resource;
}

public sealed class DqixResourcePlan
{
    public List<DqixResourcePlanEntry> Process = new List<DqixResourcePlanEntry>();
    public List<string> Reuse = new List<string>();
    public List<string> Remove = new List<string>();
    public int TotalDiscovered = 0;
    public int TotalExisting = 0;
    public bool ManifestInvalid = false;
    public string ManifestProblem = "";
}

public sealed class DqixResourceRunResult
{
    public DqixResourcePlan Plan;
    public List<string> Processed = new List<string>();
    public List<string> Reused = new List<string>();
    public List<string> Removed = new List<string>();
    public List<string> Refused = new List<string>();
    public int TotalRecords = 0;
    public double ElapsedMilliseconds = 0;
    public string ManifestSHA256 = "";
    public string IndexSHA256 = "";
    public string ManifestPath = "";
    public string IndexPath = "";
    public bool Committed = false;
}

public sealed class DqixResourceIndex
{
    public string ManifestSHA256 = "";
    public int Count = 0;
    public SortedDictionary<string, int> Kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public SortedDictionary<string, List<string>> Content = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
    public SortedDictionary<string, List<string>> Dependencies = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
    public SortedDictionary<string, List<string>> Dependents = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
    public SortedDictionary<string, List<string>> Artifacts = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
}

public static class DqixIncrementalResourceIdentity
{
    // A stable identity names the kind, the source path and the container chain. Two members with
    // the same name in different archives, or the same index in different archives, differ by the
    // chain. Duplicate content in two places keeps two identities and shares one content hash.
    public static string Build(string kind, string sourcePath, string containerChain)
    {
        string k = (kind ?? "").Trim().ToLowerInvariant();
        string p = (sourcePath ?? "").Replace('\\', '/').Trim('/');
        string c = (containerChain ?? "").Replace('\\', '/').Trim('/');
        if (k.Length == 0) throw new ArgumentException("A resource kind is required.");
        if (p.Length == 0) throw new ArgumentException("A resource source path is required.");
        return k + "|" + p + "|" + c;
    }
}

public sealed class DqixResourceStore
{
    public const int SchemaVersion = 1;
    public const string ManifestFileName = "resource-manifest.json";
    public const string IndexFileName = "resource-index.json";
    public const string ObjectsFolder = "objects";
    public const string LockFileName = ".resource.lock";

    public string Root = "";

    public DqixResourceStore() { }
    public DqixResourceStore(string root) { Root = root ?? ""; }

    public DqixResourcePlan Plan(DqixResourceDescriptor[] discovered, Dictionary<string, string> decoderVersions, Dictionary<string, string> processorVersions)
    {
        List<DqixResourceDescriptor> list = NormalizeAll(discovered);
        Dictionary<string, DqixResourceDescriptor> discoveredMap = new Dictionary<string, DqixResourceDescriptor>(StringComparer.Ordinal);
        foreach (DqixResourceDescriptor d in list) discoveredMap[d.Identity] = d;
        DqixResourcePlan plan = new DqixResourcePlan();
        plan.TotalDiscovered = list.Count;
        string problem;
        Dictionary<string, DqixResourceRecord> existing = LoadRecords(out problem);
        if (problem.Length > 0) { plan.ManifestInvalid = true; plan.ManifestProblem = problem; }
        plan.TotalExisting = existing.Count;

        Dictionary<string, string> reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DqixResourceDescriptor d in list)
        {
            string decoder = VersionFor(decoderVersions, d.Kind, "decoder version");
            string processor = VersionFor(processorVersions, d.Kind, "processor version");
            DqixResourceRecord record;
            if (!existing.TryGetValue(d.Identity, out record)) { reasons[d.Identity] = "new"; continue; }
            if (record.Kind != d.Kind || record.SourcePath != d.SourcePath || record.ContainerChain != d.ContainerChain) { reasons[d.Identity] = "identity-fields-changed"; continue; }
            if (record.ContentSHA256 != d.ContentSHA256 || record.Bytes != d.Bytes) { reasons[d.Identity] = "content-changed"; continue; }
            if (record.DecoderVersion != decoder) { reasons[d.Identity] = "decoder-changed"; continue; }
            if (record.ProcessorVersion != processor) { reasons[d.Identity] = "processor-changed"; continue; }
            if (!SameStrings(record.DependsOn, d.DependsOn)) { reasons[d.Identity] = "dependencies-changed"; continue; }
            string artifactProblem = VerifyRecordArtifacts(record);
            if (artifactProblem.Length > 0) { reasons[d.Identity] = artifactProblem; continue; }
        }

        HashSet<string> removed = new HashSet<string>(StringComparer.Ordinal);
        foreach (string identity in existing.Keys) if (!discoveredMap.ContainsKey(identity)) removed.Add(identity);

        // Dependency awareness: a changed, new or removed resource invalidates every resource that
        // depends on it, transitively. A dependency that is no longer discovered also invalidates
        // the dependent, so a removed input cannot leave a stale derived artifact behind.
        Dictionary<string, List<string>> dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (DqixResourceDescriptor d in list)
        {
            foreach (string dep in d.DependsOn)
            {
                List<string> dependentList;
                if (!dependents.TryGetValue(dep, out dependentList)) { dependentList = new List<string>(); dependents[dep] = dependentList; }
                dependentList.Add(d.Identity);
                // A dependency that was just removed invalidates the dependent once. A dependency
                // that was already absent from the previous committed manifest does not invalidate
                // the dependent again: its committed record already describes that outcome.
                if (!discoveredMap.ContainsKey(dep) && removed.Contains(dep) && !reasons.ContainsKey(d.Identity))
                    reasons[d.Identity] = "dependency-removed";
            }
        }
        Queue<string> queue = new Queue<string>();
        foreach (string identity in reasons.Keys) queue.Enqueue(identity);
        foreach (string identity in removed) queue.Enqueue(identity);
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            if (!visited.Add(current)) continue;
            List<string> dependentList;
            if (!dependents.TryGetValue(current, out dependentList)) continue;
            foreach (string dependent in dependentList)
            {
                if (!discoveredMap.ContainsKey(dependent)) continue;
                if (reasons.ContainsKey(dependent)) continue;
                reasons[dependent] = "dependency-changed";
                queue.Enqueue(dependent);
            }
        }

        List<string> processIds = new List<string>(reasons.Keys);
        processIds.Sort(StringComparer.Ordinal);
        foreach (string identity in processIds)
        {
            DqixResourcePlanEntry entry = new DqixResourcePlanEntry();
            entry.Identity = identity;
            entry.Kind = discoveredMap[identity].Kind;
            entry.Reason = reasons[identity];
            entry.Resource = discoveredMap[identity];
            plan.Process.Add(entry);
        }
        foreach (DqixResourceDescriptor d in list) if (!reasons.ContainsKey(d.Identity)) plan.Reuse.Add(d.Identity);
        plan.Reuse.Sort(StringComparer.Ordinal);
        plan.Remove.AddRange(removed);
        plan.Remove.Sort(StringComparer.Ordinal);
        return plan;
    }

    public DqixResourceRunResult Apply(DqixResourceDescriptor[] discovered, Dictionary<string, string> decoderVersions, Dictionary<string, string> processorVersions, DqixResourceProcessor processor, CancellationToken token)
    {
        if (processor == null) throw new ArgumentNullException("processor");
        if (string.IsNullOrEmpty(Root)) throw new InvalidOperationException("A resource store root is required.");
        Stopwatch clock = Stopwatch.StartNew();
        string root = Path.GetFullPath(Root);
        Directory.CreateDirectory(root);
        FileStream lockStream = null;
        string staging = null;
        try
        {
            try
            {
                lockStream = new FileStream(Path.Combine(root, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException error)
            {
                throw new InvalidOperationException("Another incremental resource run is using this store: " + root + " (" + error.Message + ")", error);
            }
            CleanStaging(root);
            DqixResourcePlan plan = Plan(discovered, decoderVersions, processorVersions);
            string problem;
            Dictionary<string, DqixResourceRecord> oldRecords = LoadRecords(out problem);
            Dictionary<string, DqixResourceRecord> newRecords = new Dictionary<string, DqixResourceRecord>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, DqixResourceRecord> pair in oldRecords) newRecords[pair.Key] = pair.Value;
            foreach (string identity in plan.Remove) newRecords.Remove(identity);

            staging = Path.Combine(root, ".staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            List<DqixResourceRecord> processedRecords = new List<DqixResourceRecord>();
            DqixResourceRunResult result = new DqixResourceRunResult();
            result.Plan = plan;

            foreach (DqixResourcePlanEntry entry in plan.Process)
            {
                token.ThrowIfCancellationRequested();
                DqixResourceDescriptor d = entry.Resource;
                string decoder = VersionFor(decoderVersions, d.Kind, "decoder version");
                string processorVersion = VersionFor(processorVersions, d.Kind, "processor version");
                string resourceDir = Path.Combine(staging, HashText(d.Identity));
                Directory.CreateDirectory(resourceDir);
                DqixResourceInput input = new DqixResourceInput();
                input.Resource = d;
                input.OutputDirectory = resourceDir;
                input.StoreRoot = root;
                DqixResourceOutput output;
                try { output = processor(input); }
                catch (Exception error)
                {
                    throw new InvalidOperationException("Resource processing failed for " + d.Identity + ": " + error.Message, error);
                }
                if (output == null) throw new InvalidOperationException("Resource processor returned no result for " + d.Identity + ".");
                string status = string.IsNullOrEmpty(output.Status) ? "ok" : output.Status.Trim().ToLowerInvariant();
                if (status != "ok" && status != "refused")
                    throw new InvalidOperationException("Resource processor returned an unknown status for " + d.Identity + ": " + status);
                List<DqixResourceArtifact> artifacts = new List<DqixResourceArtifact>();
                if (status == "ok")
                {
                    if (output.Artifacts != null)
                    {
                        HashSet<string> artifactPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        string resourceRoot = Path.GetFullPath(resourceDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                        foreach (DqixResourceArtifact artifact in output.Artifacts)
                        {
                            if (artifact == null || string.IsNullOrEmpty(artifact.Path))
                                throw new InvalidOperationException("Resource processor returned an artifact with no path for " + d.Identity + ".");
                            string relative = artifact.Path.Replace('\\', '/').TrimStart('/');
                            if (relative.Length == 0 || relative.IndexOf(':') >= 0 || relative.StartsWith("/", StringComparison.Ordinal))
                                throw new InvalidOperationException("Resource artifact path must be relative: " + artifact.Path);
                            string[] parts = relative.Split('/');
                            foreach (string part in parts)
                                if (part.Length == 0 || part == "." || part == "..")
                                    throw new InvalidOperationException("Resource artifact path leaves the resource folder: " + artifact.Path);
                            if (!artifactPaths.Add(relative))
                                throw new InvalidOperationException("Resource processor returned a duplicate artifact path: " + relative);
                            string sourcePath = Path.GetFullPath(Path.Combine(resourceDir, relative.Replace('/', Path.DirectorySeparatorChar)));
                            if (!sourcePath.StartsWith(resourceRoot, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException("Resource artifact path leaves the resource folder: " + artifact.Path);
                            if (!File.Exists(sourcePath))
                                throw new InvalidOperationException("Resource processor declared an artifact that was not written: " + relative);
                            string hash = HashFile(sourcePath);
                            long bytes = new FileInfo(sourcePath).Length;
                            StoreObject(root, sourcePath, hash);
                            DqixResourceArtifact stored = new DqixResourceArtifact();
                            stored.Path = relative;
                            stored.SHA256 = hash;
                            stored.Bytes = bytes;
                            artifacts.Add(stored);
                        }
                    }
                    artifacts.Sort(delegate(DqixResourceArtifact a, DqixResourceArtifact b) { return StringComparer.Ordinal.Compare(a.Path, b.Path); });
                }
                else
                {
                    if (output.Artifacts != null && output.Artifacts.Count > 0)
                        throw new InvalidOperationException("A refused resource must not produce artifacts: " + d.Identity);
                }
                DqixResourceRecord record = new DqixResourceRecord();
                record.Identity = d.Identity;
                record.Kind = d.Kind;
                record.SourcePath = d.SourcePath;
                record.ContainerChain = d.ContainerChain;
                record.ContentSHA256 = d.ContentSHA256;
                record.Bytes = d.Bytes;
                record.DecoderVersion = decoder;
                record.ProcessorVersion = processorVersion;
                record.Status = status;
                record.Reason = output.Reason ?? "";
                record.DependsOn = new List<string>(d.DependsOn);
                record.Artifacts = artifacts;
                record.Fields = new Dictionary<string, string>(StringComparer.Ordinal);
                if (output.Fields != null)
                    foreach (KeyValuePair<string, string> pair in output.Fields) record.Fields[pair.Key] = pair.Value ?? "";
                newRecords[d.Identity] = record;
                processedRecords.Add(record);
                result.Processed.Add(d.Identity);
                if (status == "refused") result.Refused.Add(d.Identity);
            }

            string manifestText = SerializeManifest(newRecords);
            string manifestPath = Path.Combine(root, ManifestFileName);
            string indexPath = Path.Combine(root, IndexFileName);
            // The index records the hash of the manifest it was built from. The old index is checked
            // against the manifest still on disk before either file is replaced.
            string oldIndexProblem;
            DqixResourceIndex oldIndex = LoadIndex(out oldIndexProblem);
            DqixResourceIndex index;
            if (oldIndex == null || oldIndex.Count != oldRecords.Count || plan.ManifestInvalid || problem.Length > 0)
                index = BuildIndex(newRecords);
            else
                index = UpdateIndex(oldIndex, oldRecords, plan.Remove, processedRecords, newRecords);
            index.ManifestSHA256 = HashText(manifestText);
            string indexText = SerializeIndex(index);
            // Write the index first and the manifest last. The manifest is the single commit point.
            // If the process stops between these two writes, the index hash does not match the
            // manifest on disk, so the next load rejects the index and rebuilds it.
            AtomicWriteText(indexPath, indexText);
            AtomicWriteText(manifestPath, manifestText);
            // The manifest above is the commit point. Only after it is replaced can an object that
            // the new manifest does not reference be removed safely: before this line the old
            // manifest may still be the committed one and may still need the object. A run that
            // stops before the commit leaves every object in place. A run that stops during this
            // cleanup leaves only unreferenced objects, which the next committed run removes.
            PruneUnreferencedObjects(root, newRecords);

            result.Reused.AddRange(plan.Reuse);
            result.Removed.AddRange(plan.Remove);
            result.TotalRecords = newRecords.Count;
            result.ManifestPath = manifestPath;
            result.IndexPath = indexPath;
            result.ManifestSHA256 = HashText(manifestText);
            result.IndexSHA256 = HashText(indexText);
            result.ElapsedMilliseconds = clock.Elapsed.TotalMilliseconds;
            result.Committed = true;
            return result;
        }
        finally
        {
            if (staging != null && Directory.Exists(staging)) { try { Directory.Delete(staging, true); } catch { } }
            if (lockStream != null) lockStream.Dispose();
        }
    }

    public Dictionary<string, DqixResourceRecord> LoadRecords(out string problem)
    {
        problem = "";
        Dictionary<string, DqixResourceRecord> records = new Dictionary<string, DqixResourceRecord>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(Root)) return records;
        string path = Path.Combine(Root, ManifestFileName);
        if (!File.Exists(path)) return records;
        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            object parsed = DqixResourceJson.Parse(text);
            Dictionary<string, object> root = parsed as Dictionary<string, object>;
            if (root == null) throw new FormatException("Resource manifest is not a JSON object.");
            if (DqixResourceJson.Long(root, "SchemaVersion") != SchemaVersion) throw new FormatException("Unsupported resource manifest schema.");
            if (DqixResourceJson.Text(root, "Kind") != "dqix-resource-manifest") throw new FormatException("Not a resource manifest.");
            List<object> rows = DqixResourceJson.Array(root, "Records");
            foreach (object rowObj in rows)
            {
                Dictionary<string, object> row = rowObj as Dictionary<string, object>;
                if (row == null) throw new FormatException("Resource manifest record is not an object.");
                DqixResourceRecord record = ReadRecord(row);
                if (records.ContainsKey(record.Identity)) throw new FormatException("Duplicate resource identity in manifest: " + record.Identity);
                records[record.Identity] = record;
            }
        }
        catch (Exception error)
        {
            problem = error.Message;
            records.Clear();
        }
        return records;
    }

    public DqixResourceIndex LoadIndex(out string problem)
    {
        problem = "";
        if (string.IsNullOrEmpty(Root)) return null;
        string path = Path.Combine(Root, IndexFileName);
        if (!File.Exists(path)) return null;
        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            object parsed = DqixResourceJson.Parse(text);
            Dictionary<string, object> root = parsed as Dictionary<string, object>;
            if (root == null) throw new FormatException("Resource index is not a JSON object.");
            if (DqixResourceJson.Long(root, "SchemaVersion") != SchemaVersion) throw new FormatException("Unsupported resource index schema.");
            if (DqixResourceJson.Text(root, "Kind") != "dqix-resource-index") throw new FormatException("Not a resource index.");
            DqixResourceIndex index = new DqixResourceIndex();
            index.ManifestSHA256 = DqixResourceJson.Text(root, "ManifestSHA256");
            index.Count = (int)DqixResourceJson.Long(root, "Count");
            ReadIntMap(root, "Kinds", index.Kinds);
            ReadListMap(root, "Content", index.Content);
            ReadListMap(root, "Dependencies", index.Dependencies);
            ReadListMap(root, "Dependents", index.Dependents);
            ReadListMap(root, "Artifacts", index.Artifacts);
            string manifestPath = Path.Combine(Root, ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                problem = "Resource index has no manifest on disk.";
                return null;
            }
            string manifestHash = HashFile(manifestPath);
            if (index.ManifestSHA256.Length != 64 ||
                !string.Equals(index.ManifestSHA256, manifestHash, StringComparison.OrdinalIgnoreCase))
            {
                problem = "Resource index does not match the manifest on disk.";
                return null;
            }
            return index;
        }
        catch (Exception error)
        {
            problem = error.Message;
            return null;
        }
    }

    // ---- internals ---------------------------------------------------------

    static List<DqixResourceDescriptor> NormalizeAll(DqixResourceDescriptor[] discovered)
    {
        List<DqixResourceDescriptor> list = new List<DqixResourceDescriptor>();
        if (discovered == null) return list;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (DqixResourceDescriptor source in discovered)
        {
            DqixResourceDescriptor d = Normalize(source);
            if (!seen.Add(d.Identity)) throw new ArgumentException("Duplicate resource identity: " + d.Identity);
            list.Add(d);
        }
        return list;
    }

    static DqixResourceDescriptor Normalize(DqixResourceDescriptor source)
    {
        if (source == null) throw new ArgumentException("A resource descriptor is required.");
        string kind = (source.Kind ?? "").Trim().ToLowerInvariant();
        if (kind.Length == 0) throw new ArgumentException("A resource kind is required.");
        string path = (source.SourcePath ?? "").Replace('\\', '/').Trim('/');
        if (path.Length == 0) throw new ArgumentException("A resource source path is required.");
        string chain = (source.ContainerChain ?? "").Replace('\\', '/').Trim('/');
        string identity = string.IsNullOrEmpty(source.Identity) ? DqixIncrementalResourceIdentity.Build(kind, path, chain) : source.Identity.Trim();
        if (identity.Length == 0) throw new ArgumentException("A resource identity is required.");
        string hash = NormalizeHash(source.ContentSHA256, "Resource content hash");
        if (source.Bytes < 0) throw new ArgumentException("Resource size cannot be negative.");
        List<string> deps = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        if (source.DependsOn != null)
        {
            foreach (string dep in source.DependsOn)
            {
                if (string.IsNullOrEmpty(dep)) continue;
                if (string.Equals(dep, identity, StringComparison.Ordinal)) throw new ArgumentException("A resource cannot depend on itself: " + identity);
                if (seen.Add(dep)) deps.Add(dep);
            }
        }
        deps.Sort(StringComparer.Ordinal);
        DqixResourceDescriptor copy = new DqixResourceDescriptor();
        copy.Identity = identity;
        copy.Kind = kind;
        copy.SourcePath = path;
        copy.ContainerChain = chain;
        copy.ContentSHA256 = hash;
        copy.Bytes = source.Bytes;
        copy.DependsOn = deps.ToArray();
        return copy;
    }

    static string NormalizeHash(string value, string field)
    {
        if (string.IsNullOrEmpty(value)) throw new ArgumentException(field + " is required.");
        string hash = value.Trim().ToLowerInvariant();
        if (hash.Length != 64) throw new ArgumentException(field + " must be a SHA-256 hex value.");
        for (int i = 0; i < hash.Length; i++)
        {
            char c = hash[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) throw new ArgumentException(field + " must be a SHA-256 hex value.");
        }
        return hash;
    }

    static string VersionFor(Dictionary<string, string> versions, string kind, string label)
    {
        if (versions == null) throw new ArgumentException(label + " map is required.");
        string value;
        if (!versions.TryGetValue(kind, out value) || string.IsNullOrEmpty(value))
            throw new ArgumentException("No " + label + " declared for resource kind: " + kind);
        return value;
    }

    static bool SameStrings(List<string> left, string[] right)
    {
        if (left == null || right == null) return false;
        if (left.Count != right.Length) return false;
        for (int i = 0; i < left.Count; i++) if (!string.Equals(left[i], right[i], StringComparison.Ordinal)) return false;
        return true;
    }

    string VerifyRecordArtifacts(DqixResourceRecord record)
    {
        if (record.Status == "refused")
        {
            if (record.Artifacts.Count != 0) return "record-invalid";
            return "";
        }
        if (record.Status != "ok") return "record-invalid";
        foreach (DqixResourceArtifact artifact in record.Artifacts)
        {
            if (string.IsNullOrEmpty(artifact.SHA256) || artifact.SHA256.Length != 64) return "artifact-missing";
            if (string.IsNullOrEmpty(Root)) return "artifact-missing";
            string path = Path.Combine(Path.Combine(Root, ObjectsFolder), artifact.SHA256);
            if (!File.Exists(path)) return "artifact-missing";
            if (new FileInfo(path).Length != artifact.Bytes) return "artifact-missing";
            if (!string.Equals(HashFile(path), artifact.SHA256, StringComparison.OrdinalIgnoreCase)) return "artifact-missing";
        }
        return "";
    }

    static DqixResourceRecord ReadRecord(Dictionary<string, object> row)
    {
        DqixResourceRecord record = new DqixResourceRecord();
        record.Identity = DqixResourceJson.Text(row, "Identity");
        if (string.IsNullOrEmpty(record.Identity)) throw new FormatException("Resource manifest record has no identity.");
        record.Kind = DqixResourceJson.Text(row, "Kind");
        record.SourcePath = DqixResourceJson.Text(row, "SourcePath");
        record.ContainerChain = DqixResourceJson.Text(row, "ContainerChain");
        record.ContentSHA256 = DqixResourceJson.Text(row, "ContentSHA256");
        record.Bytes = DqixResourceJson.Long(row, "Bytes");
        record.DecoderVersion = DqixResourceJson.Text(row, "DecoderVersion");
        record.ProcessorVersion = DqixResourceJson.Text(row, "ProcessorVersion");
        record.Status = DqixResourceJson.Text(row, "Status");
        if (record.Status.Length == 0) record.Status = "ok";
        record.Reason = DqixResourceJson.Text(row, "Reason");
        foreach (object item in DqixResourceJson.Array(row, "DependsOn"))
        {
            string dep = item as string;
            if (!string.IsNullOrEmpty(dep)) record.DependsOn.Add(dep);
        }
        record.DependsOn.Sort(StringComparer.Ordinal);
        HashSet<string> artifactPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (object item in DqixResourceJson.Array(row, "Artifacts"))
        {
            Dictionary<string, object> artifactRow = item as Dictionary<string, object>;
            if (artifactRow == null) throw new FormatException("Resource manifest artifact is not an object.");
            DqixResourceArtifact artifact = new DqixResourceArtifact();
            artifact.Path = DqixResourceJson.Text(artifactRow, "Path");
            artifact.SHA256 = DqixResourceJson.Text(artifactRow, "SHA256");
            artifact.Bytes = DqixResourceJson.Long(artifactRow, "Bytes");
            if (string.IsNullOrEmpty(artifact.Path) || string.IsNullOrEmpty(artifact.SHA256))
                throw new FormatException("Resource manifest artifact has no path or hash.");
            if (!artifactPaths.Add(artifact.Path)) throw new FormatException("Resource manifest has a duplicate artifact path: " + artifact.Path);
            record.Artifacts.Add(artifact);
        }
        record.Artifacts.Sort(delegate(DqixResourceArtifact a, DqixResourceArtifact b) { return StringComparer.Ordinal.Compare(a.Path, b.Path); });
        Dictionary<string, object> fields = DqixResourceJson.Object(row, "Fields");
        if (fields != null)
            foreach (KeyValuePair<string, object> pair in fields)
                record.Fields[pair.Key] = pair.Value == null ? "" : Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
        return record;
    }

    static void AddUnique(SortedDictionary<string, List<string>> map, string key, string value)
    {
        List<string> list;
        if (!map.TryGetValue(key, out list)) { list = new List<string>(); map[key] = list; }
        if (!list.Contains(value)) list.Add(value);
    }

    static void RemoveUnique(SortedDictionary<string, List<string>> map, string key, string value)
    {
        List<string> list;
        if (!map.TryGetValue(key, out list)) return;
        list.Remove(value);
        if (list.Count == 0) map.Remove(key);
    }

    static void AddToIndex(DqixResourceIndex index, DqixResourceRecord record)
    {
        int count;
        index.Kinds.TryGetValue(record.Kind, out count);
        index.Kinds[record.Kind] = count + 1;
        AddUnique(index.Content, record.ContentSHA256, record.Identity);
        if (record.DependsOn.Count > 0)
        {
            List<string> deps = new List<string>(record.DependsOn);
            deps.Sort(StringComparer.Ordinal);
            index.Dependencies[record.Identity] = deps;
            foreach (string dep in deps) AddUnique(index.Dependents, dep, record.Identity);
        }
        foreach (DqixResourceArtifact artifact in record.Artifacts) AddUnique(index.Artifacts, artifact.SHA256, record.Identity);
    }

    static void RemoveFromIndex(DqixResourceIndex index, DqixResourceRecord record)
    {
        int count;
        if (index.Kinds.TryGetValue(record.Kind, out count))
        {
            if (count <= 1) index.Kinds.Remove(record.Kind);
            else index.Kinds[record.Kind] = count - 1;
        }
        RemoveUnique(index.Content, record.ContentSHA256, record.Identity);
        List<string> deps;
        if (index.Dependencies.TryGetValue(record.Identity, out deps))
        {
            foreach (string dep in deps) RemoveUnique(index.Dependents, dep, record.Identity);
            index.Dependencies.Remove(record.Identity);
        }
        foreach (DqixResourceArtifact artifact in record.Artifacts) RemoveUnique(index.Artifacts, artifact.SHA256, record.Identity);
    }

    static DqixResourceIndex BuildIndex(Dictionary<string, DqixResourceRecord> records)
    {
        DqixResourceIndex index = new DqixResourceIndex();
        index.Count = records.Count;
        List<string> ids = new List<string>(records.Keys);
        ids.Sort(StringComparer.Ordinal);
        foreach (string id in ids) AddToIndex(index, records[id]);
        return index;
    }

    static DqixResourceIndex UpdateIndex(DqixResourceIndex index, Dictionary<string, DqixResourceRecord> oldRecords, List<string> removed, List<DqixResourceRecord> processed, Dictionary<string, DqixResourceRecord> allRecords)
    {
        foreach (string identity in removed)
        {
            DqixResourceRecord old;
            if (oldRecords.TryGetValue(identity, out old)) RemoveFromIndex(index, old);
        }
        foreach (DqixResourceRecord record in processed)
        {
            DqixResourceRecord old;
            if (oldRecords.TryGetValue(record.Identity, out old)) RemoveFromIndex(index, old);
            AddToIndex(index, record);
        }
        index.Count = allRecords.Count;
        return index;
    }

    static string SerializeManifest(Dictionary<string, DqixResourceRecord> records)
    {
        List<string> ids = new List<string>(records.Keys);
        ids.Sort(StringComparer.Ordinal);
        StringBuilder sb = new StringBuilder();
        sb.Append("{\n  \"SchemaVersion\": 1,\n  \"Kind\": \"dqix-resource-manifest\",\n  \"Records\": [");
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) sb.Append(",");
            sb.Append("\n");
            AppendRecord(sb, records[ids[i]]);
        }
        if (ids.Count > 0) sb.Append("\n  ");
        sb.Append("]\n}\n");
        return sb.ToString();
    }

    static void AppendRecord(StringBuilder sb, DqixResourceRecord record)
    {
        sb.Append("    {\n");
        sb.Append("      \"Identity\": ").Append(DqixResourceJson.Quote(record.Identity)).Append(",\n");
        sb.Append("      \"Kind\": ").Append(DqixResourceJson.Quote(record.Kind)).Append(",\n");
        sb.Append("      \"SourcePath\": ").Append(DqixResourceJson.Quote(record.SourcePath)).Append(",\n");
        sb.Append("      \"ContainerChain\": ").Append(DqixResourceJson.Quote(record.ContainerChain)).Append(",\n");
        sb.Append("      \"ContentSHA256\": ").Append(DqixResourceJson.Quote(record.ContentSHA256)).Append(",\n");
        sb.Append("      \"Bytes\": ").Append(record.Bytes.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("      \"DecoderVersion\": ").Append(DqixResourceJson.Quote(record.DecoderVersion)).Append(",\n");
        sb.Append("      \"ProcessorVersion\": ").Append(DqixResourceJson.Quote(record.ProcessorVersion)).Append(",\n");
        sb.Append("      \"Status\": ").Append(DqixResourceJson.Quote(record.Status)).Append(",\n");
        sb.Append("      \"Reason\": ").Append(DqixResourceJson.Quote(record.Reason)).Append(",\n");
        List<string> deps = new List<string>(record.DependsOn);
        deps.Sort(StringComparer.Ordinal);
        sb.Append("      \"DependsOn\": [");
        for (int i = 0; i < deps.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(DqixResourceJson.Quote(deps[i]));
        }
        sb.Append("],\n");
        List<DqixResourceArtifact> artifacts = new List<DqixResourceArtifact>(record.Artifacts);
        artifacts.Sort(delegate(DqixResourceArtifact a, DqixResourceArtifact b) { return StringComparer.Ordinal.Compare(a.Path, b.Path); });
        sb.Append("      \"Artifacts\": [");
        for (int i = 0; i < artifacts.Count; i++)
        {
            if (i > 0) sb.Append(",");
            sb.Append("\n        {\"Path\": ").Append(DqixResourceJson.Quote(artifacts[i].Path))
              .Append(", \"SHA256\": ").Append(DqixResourceJson.Quote(artifacts[i].SHA256))
              .Append(", \"Bytes\": ").Append(artifacts[i].Bytes.ToString(CultureInfo.InvariantCulture)).Append("}");
        }
        if (artifacts.Count > 0) sb.Append("\n      ");
        sb.Append("],\n");
        List<string> keys = new List<string>(record.Fields.Keys);
        keys.Sort(StringComparer.Ordinal);
        sb.Append("      \"Fields\": {");
        for (int i = 0; i < keys.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(DqixResourceJson.Quote(keys[i])).Append(": ").Append(DqixResourceJson.Quote(record.Fields[keys[i]]));
        }
        sb.Append("}\n    }");
    }

    static string SerializeIndex(DqixResourceIndex index)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\n  \"SchemaVersion\": 1,\n  \"Kind\": \"dqix-resource-index\",\n");
        sb.Append("  \"ManifestSHA256\": ").Append(DqixResourceJson.Quote(index.ManifestSHA256)).Append(",\n");
        sb.Append("  \"Count\": ").Append(index.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("  \"Kinds\": "); AppendIntMap(sb, index.Kinds); sb.Append(",\n");
        sb.Append("  \"Content\": "); AppendListMap(sb, index.Content); sb.Append(",\n");
        sb.Append("  \"Dependencies\": "); AppendListMap(sb, index.Dependencies); sb.Append(",\n");
        sb.Append("  \"Dependents\": "); AppendListMap(sb, index.Dependents); sb.Append(",\n");
        sb.Append("  \"Artifacts\": "); AppendListMap(sb, index.Artifacts); sb.Append("\n}\n");
        return sb.ToString();
    }

    static void AppendIntMap(StringBuilder sb, SortedDictionary<string, int> map)
    {
        sb.Append("{");
        bool first = true;
        foreach (KeyValuePair<string, int> pair in map)
        {
            if (!first) sb.Append(", ");
            first = false;
            sb.Append(DqixResourceJson.Quote(pair.Key)).Append(": ").Append(pair.Value.ToString(CultureInfo.InvariantCulture));
        }
        sb.Append("}");
    }

    static void AppendListMap(StringBuilder sb, SortedDictionary<string, List<string>> map)
    {
        sb.Append("{");
        bool first = true;
        foreach (KeyValuePair<string, List<string>> pair in map)
        {
            if (!first) sb.Append(", ");
            first = false;
            List<string> values = new List<string>(pair.Value);
            values.Sort(StringComparer.Ordinal);
            sb.Append(DqixResourceJson.Quote(pair.Key)).Append(": [");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(DqixResourceJson.Quote(values[i]));
            }
            sb.Append("]");
        }
        sb.Append("}");
    }

    static void ReadIntMap(Dictionary<string, object> root, string name, SortedDictionary<string, int> target)
    {
        Dictionary<string, object> map = DqixResourceJson.Object(root, name);
        if (map == null) return;
        foreach (KeyValuePair<string, object> pair in map) target[pair.Key] = (int)DqixResourceJson.ToLong(pair.Value);
    }

    static void ReadListMap(Dictionary<string, object> root, string name, SortedDictionary<string, List<string>> target)
    {
        Dictionary<string, object> map = DqixResourceJson.Object(root, name);
        if (map == null) return;
        foreach (KeyValuePair<string, object> pair in map)
        {
            List<object> items = pair.Value as List<object>;
            if (items == null) throw new FormatException("Resource index map " + name + " has a non-array value.");
            List<string> values = new List<string>();
            foreach (object item in items)
            {
                string text = item as string;
                if (text == null) throw new FormatException("Resource index map " + name + " has a non-string entry.");
                values.Add(text);
            }
            target[pair.Key] = values;
        }
    }

    static void PruneUnreferencedObjects(string root, Dictionary<string, DqixResourceRecord> records)
    {
        string objects = Path.Combine(root, ObjectsFolder);
        if (!Directory.Exists(objects)) return;
        HashSet<string> referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixResourceRecord record in records.Values)
            foreach (DqixResourceArtifact artifact in record.Artifacts)
                if (!String.IsNullOrEmpty(artifact.SHA256)) referenced.Add(artifact.SHA256);
        foreach (string file in Directory.GetFiles(objects))
        {
            string name = Path.GetFileName(file);
            if (!IsObjectFileName(name)) continue;
            if (referenced.Contains(name)) continue;
            File.Delete(file);
        }
    }

    // The store writes object files as objects/<lowercase SHA-256>. Only files with that exact
    // name shape are store-owned objects; anything else in the folder is left alone.
    static bool IsObjectFileName(string name)
    {
        if (String.IsNullOrEmpty(name) || name.Length != 64) return false;
        foreach (char c in name)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }

    static void CleanStaging(string root)
    {
        try
        {
            foreach (string dir in Directory.GetDirectories(root, ".staging-*"))
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            foreach (string pattern in new string[] { ManifestFileName + ".tmp-*", IndexFileName + ".tmp-*" })
            {
                foreach (string file in Directory.GetFiles(root, pattern))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch (DirectoryNotFoundException) { }
    }

    static void StoreObject(string root, string sourcePath, string hash)
    {
        string objects = Path.Combine(root, ObjectsFolder);
        Directory.CreateDirectory(objects);
        string target = Path.Combine(objects, hash);
        if (File.Exists(target))
        {
            if (new FileInfo(target).Length == new FileInfo(sourcePath).Length &&
                string.Equals(HashFile(target), hash, StringComparison.OrdinalIgnoreCase)) return;
            string tempExisting = target + ".tmp-" + Guid.NewGuid().ToString("N");
            File.Copy(sourcePath, tempExisting, true);
            try { File.Replace(tempExisting, target, null); }
            catch
            {
                try { if (File.Exists(tempExisting)) File.Delete(tempExisting); } catch { }
                throw;
            }
            return;
        }
        string temp = target + ".tmp-" + Guid.NewGuid().ToString("N");
        File.Copy(sourcePath, temp, true);
        try { File.Move(temp, target); }
        catch (IOException)
        {
            if (File.Exists(target)) { try { File.Delete(temp); } catch { } }
            else throw;
        }
    }

    static void AtomicWriteText(string path, string text)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        byte[] bytes = new UTF8Encoding(false).GetBytes(text);
        using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
        try
        {
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    public static string HashBytes(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    public static string HashText(string text)
    {
        return HashBytes(new UTF8Encoding(false).GetBytes(text ?? ""));
    }

    public static string HashFile(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }
}

// A small strict JSON reader and writer with no external dependency, so the same cache model
// compiles in Windows PowerShell 5.1 and in the .NET 10 desktop application.
internal static class DqixResourceJson
{
    public static string Escape(string value)
    {
        if (value == null) return "";
        StringBuilder sb = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    public static string Quote(string value)
    {
        return "\"" + Escape(value) + "\"";
    }

    public static object Parse(string text)
    {
        if (text == null) throw new FormatException("JSON text is missing.");
        int index = 0;
        object value = ParseValue(text, ref index);
        SkipWhitespace(text, ref index);
        if (index != text.Length) throw new FormatException("Unexpected text after JSON value.");
        return value;
    }

    static void SkipWhitespace(string text, ref int index)
    {
        while (index < text.Length)
        {
            char c = text[index];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') index++;
            else break;
        }
    }

    static object ParseValue(string text, ref int index)
    {
        SkipWhitespace(text, ref index);
        if (index >= text.Length) throw new FormatException("Unexpected end of JSON.");
        char c = text[index];
        if (c == '{') return ParseObject(text, ref index);
        if (c == '[') return ParseArray(text, ref index);
        if (c == '"') return ParseString(text, ref index);
        if (c == 't') { Expect(text, ref index, "true"); return true; }
        if (c == 'f') { Expect(text, ref index, "false"); return false; }
        if (c == 'n') { Expect(text, ref index, "null"); return null; }
        return ParseNumber(text, ref index);
    }

    static void Expect(string text, ref int index, string word)
    {
        if (index + word.Length > text.Length || string.CompareOrdinal(text, index, word, 0, word.Length) != 0)
            throw new FormatException("Invalid JSON token.");
        index += word.Length;
    }

    static Dictionary<string, object> ParseObject(string text, ref int index)
    {
        Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.Ordinal);
        index++;
        SkipWhitespace(text, ref index);
        if (index < text.Length && text[index] == '}') { index++; return obj; }
        while (true)
        {
            SkipWhitespace(text, ref index);
            if (index >= text.Length || text[index] != '"') throw new FormatException("Expected a JSON property name.");
            string key = ParseString(text, ref index);
            SkipWhitespace(text, ref index);
            if (index >= text.Length || text[index] != ':') throw new FormatException("Expected ':' after a JSON property name.");
            index++;
            object value = ParseValue(text, ref index);
            if (obj.ContainsKey(key)) throw new FormatException("Duplicate JSON property: " + key);
            obj[key] = value;
            SkipWhitespace(text, ref index);
            if (index >= text.Length) throw new FormatException("Unterminated JSON object.");
            if (text[index] == ',') { index++; continue; }
            if (text[index] == '}') { index++; return obj; }
            throw new FormatException("Expected ',' or '}' in JSON object.");
        }
    }

    static List<object> ParseArray(string text, ref int index)
    {
        List<object> list = new List<object>();
        index++;
        SkipWhitespace(text, ref index);
        if (index < text.Length && text[index] == ']') { index++; return list; }
        while (true)
        {
            list.Add(ParseValue(text, ref index));
            SkipWhitespace(text, ref index);
            if (index >= text.Length) throw new FormatException("Unterminated JSON array.");
            if (text[index] == ',') { index++; continue; }
            if (text[index] == ']') { index++; return list; }
            throw new FormatException("Expected ',' or ']' in JSON array.");
        }
    }

    static string ParseString(string text, ref int index)
    {
        if (text[index] != '"') throw new FormatException("Expected a JSON string.");
        index++;
        StringBuilder sb = new StringBuilder();
        while (index < text.Length)
        {
            char c = text[index++];
            if (c == '"') return sb.ToString();
            if (c < 0x20) throw new FormatException("Control character in JSON string.");
            if (c != '\\') { sb.Append(c); continue; }
            if (index >= text.Length) throw new FormatException("Unterminated JSON escape.");
            char escape = text[index++];
            switch (escape)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    if (index + 4 > text.Length) throw new FormatException("Short JSON unicode escape.");
                    string hex = text.Substring(index, 4);
                    int code;
                    if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        throw new FormatException("Invalid JSON unicode escape.");
                    sb.Append((char)code);
                    index += 4;
                    break;
                default: throw new FormatException("Invalid JSON escape.");
            }
        }
        throw new FormatException("Unterminated JSON string.");
    }

    static object ParseNumber(string text, ref int index)
    {
        int start = index;
        if (index < text.Length && text[index] == '-') index++;
        while (index < text.Length)
        {
            char c = text[index];
            if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') index++;
            else break;
        }
        if (index == start) throw new FormatException("Invalid JSON value.");
        string raw = text.Substring(start, index - start);
        long integer;
        if (raw.IndexOf('.') < 0 && raw.IndexOf('e') < 0 && raw.IndexOf('E') < 0 &&
            long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) return integer;
        double number;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            throw new FormatException("Invalid JSON number.");
        return number;
    }

    public static string Text(Dictionary<string, object> obj, string key)
    {
        object value;
        if (obj == null || !obj.TryGetValue(key, out value) || value == null) return "";
        if (value is string) return (string)value;
        if (value is bool) return ((bool)value) ? "true" : "false";
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    public static long Long(Dictionary<string, object> obj, string key)
    {
        object value;
        if (obj == null || !obj.TryGetValue(key, out value) || value == null) return 0;
        return ToLong(value);
    }

    public static long ToLong(object value)
    {
        if (value == null) return 0;
        if (value is long) return (long)value;
        if (value is int) return (int)value;
        if (value is double) return (long)(double)value;
        long parsed;
        if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
        return 0;
    }

    public static bool Bool(Dictionary<string, object> obj, string key)
    {
        object value;
        if (obj == null || !obj.TryGetValue(key, out value) || value == null) return false;
        if (value is bool) return (bool)value;
        return string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
    }

    public static List<object> Array(Dictionary<string, object> obj, string key)
    {
        object value;
        if (obj == null || !obj.TryGetValue(key, out value) || value == null) return new List<object>();
        List<object> list = value as List<object>;
        if (list == null) throw new FormatException("JSON property " + key + " is not an array.");
        return list;
    }

    public static Dictionary<string, object> Object(Dictionary<string, object> obj, string key)
    {
        object value;
        if (obj == null || !obj.TryGetValue(key, out value) || value == null) return null;
        Dictionary<string, object> child = value as Dictionary<string, object>;
        if (child == null) throw new FormatException("JSON property " + key + " is not an object.");
        return child;
    }
}
