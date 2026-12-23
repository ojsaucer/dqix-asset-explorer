using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// One run of a stage's resources through DqixResourceStore. A stage discovers all its resources
    /// first, calls Plan, reuses cached records for identities the plan keeps, processes and records the
    /// rest, then calls Commit. Identity, input fingerprint, decoder version, processor version and
    /// dependencies all come from the shared stage table entry and the build-relative source paths.
    /// A stage with no store context, or a store that is absent, empty or damaged, processes every
    /// resource as a full rebuild; the store is only a cache of per-resource output.
    /// </summary>
    public sealed class DqixStageResourceSession : IDisposable
    {
        static Dictionary<string, string> ambientDependencyHashes;
        static string ambientSourceRoot;

        sealed class Registered
        {
            public DqixResourceOutput Output;
            public Dictionary<string, byte[]> Artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        }

        public readonly string Stage;
        public readonly string BuildDirectory;
        public readonly string StoreRoot;
        public readonly string DecoderVersion;
        public readonly string ProcessorVersion;
        public readonly bool Disabled;
        public DqixResourceRunResult Result;

        DqixResourceStore store;
        Dictionary<string, DqixResourceDescriptor> normalized = new Dictionary<string, DqixResourceDescriptor>(StringComparer.Ordinal);
        Dictionary<string, string> decoderVersions = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, string> processorVersions = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, DqixResourceRecord> oldRecords = new Dictionary<string, DqixResourceRecord>(StringComparer.Ordinal);
        HashSet<string> reuseIdentities = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, Registered> registered = new Dictionary<string, Registered>(StringComparer.Ordinal);
        bool planned;

        /// <summary>PrepareService calls this with the identity hashes it already computed.</summary>
        public static void UseDependencyHashes(Dictionary<string, string> hashes, string sourceRoot = null)
        {
            ambientDependencyHashes = hashes;
            ambientSourceRoot = sourceRoot;
        }

        public static void ClearDependencyHashes()
        {
            ambientDependencyHashes = null;
            ambientSourceRoot = null;
        }

        /// <summary>
        /// Opens the store for one stage. Stage names are the shared stage table names. The store lives
        /// inside the build folder, so a -Force fresh build folder starts with no store.
        /// </summary>
        public static DqixStageResourceSession Open(string stage, string buildDirectory, bool force = false)
        {
            string build = Path.GetFullPath(buildDirectory);
            Dictionary<string, string> hashes;
            string tableRoot;
            if (!TryFindStageHashes(stage, out hashes, out tableRoot))
                return new DqixStageResourceSession(stage, build, null, "", "", true, force);
            string decoder = CanonicalHash("dqix-stage-decoder-1\n" + stage + "\n" + HashLines(stage, hashes, true));
            string processor = CanonicalHash("dqix-stage-processor-1\n" + stage + "\n" + HashLines(stage, hashes, false));
            string storeRoot = Path.Combine(build, ".prepared-resources", stage);
            return new DqixStageResourceSession(stage, build, storeRoot, decoder, processor, false, force);
        }

        DqixStageResourceSession(string stage, string build, string storeRoot, string decoder, string processor, bool disabled, bool force)
        {
            Stage = stage ?? "";
            BuildDirectory = build ?? "";
            StoreRoot = storeRoot ?? "";
            DecoderVersion = decoder ?? "";
            ProcessorVersion = processor ?? "";
            Disabled = disabled || String.IsNullOrEmpty(StoreRoot);
            if (Disabled) return;
            if (force && Directory.Exists(StoreRoot))
            {
                string allowed = Path.GetFullPath(Path.Combine(BuildDirectory, ".prepared-resources", Stage));
                if (!String.Equals(Path.GetFullPath(StoreRoot), allowed, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refusing to clear a stage resource store outside the build folder.");
                Directory.Delete(StoreRoot, true);
            }
            store = new DqixResourceStore(StoreRoot);
        }

        public void Dispose() { }

        /// <summary>Turn a file path into the build-relative path a resource record stores.</summary>
        public string RelativePath(string path)
        {
            if (String.IsNullOrEmpty(path)) return "";
            return (PreparationPaths.Relative(BuildDirectory, path) ?? "").Replace('\\', '/').TrimStart('/');
        }

        /// <summary>Builds a normalized descriptor with the stable identity the store uses.</summary>
        public DqixResourceDescriptor Describe(string kind, string sourcePath, string containerChain, string contentSHA256, long bytes, params string[] dependsOn)
        {
            string k = (kind ?? "").Trim().ToLowerInvariant();
            string p = (sourcePath ?? "").Replace('\\', '/').Trim('/');
            string c = (containerChain ?? "").Replace('\\', '/').Trim('/');
            DqixResourceDescriptor d = new DqixResourceDescriptor();
            d.Kind = k;
            d.SourcePath = p;
            d.ContainerChain = c;
            d.Identity = DqixIncrementalResourceIdentity.Build(k, p, c);
            d.ContentSHA256 = (contentSHA256 ?? "").Trim().ToLowerInvariant();
            d.Bytes = bytes;
            List<string> deps = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (dependsOn != null)
                foreach (string dep in dependsOn)
                    if (!String.IsNullOrEmpty(dep) && seen.Add(dep)) deps.Add(dep);
            deps.Sort(StringComparer.Ordinal);
            d.DependsOn = deps.ToArray();
            return d;
        }

        public DqixResourceDescriptor DescribeFile(string kind, string sourcePath, string containerChain, string filePath, params string[] dependsOn)
        {
            long bytes = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
            string hash = File.Exists(filePath) ? HashFile(filePath) : CanonicalHash("");
            return Describe(kind, sourcePath, containerChain, hash, bytes, dependsOn);
        }

        /// <summary>
        /// Plans every resource for this stage run. A missing, empty or damaged manifest schedules every
        /// resource for processing. Dependency changes propagate through the same rules the store uses.
        /// </summary>
        public DqixResourcePlan Plan(DqixResourceDescriptor[] resources)
        {
            if (planned) throw new InvalidOperationException("A stage resource session is planned once.");
            planned = true;
            normalized.Clear();
            reuseIdentities.Clear();
            oldRecords.Clear();
            List<DqixResourceDescriptor> array = new List<DqixResourceDescriptor>();
            if (resources != null)
            {
                foreach (DqixResourceDescriptor raw in resources)
                {
                    if (raw == null) throw new ArgumentException("A resource descriptor is required.");
                    string k = (raw.Kind ?? "").Trim().ToLowerInvariant();
                    string p = (raw.SourcePath ?? "").Replace('\\', '/').Trim('/');
                    string c = (raw.ContainerChain ?? "").Replace('\\', '/').Trim('/');
                    if (k.Length == 0) throw new ArgumentException("A resource kind is required.");
                    if (p.Length == 0) throw new ArgumentException("A resource source path is required.");
                    string identity = String.IsNullOrEmpty(raw.Identity) ? DqixIncrementalResourceIdentity.Build(k, p, c) : raw.Identity.Trim();
                    if (normalized.ContainsKey(identity)) throw new ArgumentException("Duplicate resource identity: " + identity);
                    string hash = (raw.ContentSHA256 ?? "").Trim().ToLowerInvariant();
                    if (hash.Length != 64) throw new ArgumentException("Resource content hash must be a SHA-256 hex value.");
                    List<string> deps = new List<string>();
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    if (raw.DependsOn != null)
                        foreach (string dep in raw.DependsOn)
                            if (!String.IsNullOrEmpty(dep) && seen.Add(dep)) deps.Add(dep);
                    deps.Sort(StringComparer.Ordinal);
                    DqixResourceDescriptor d = new DqixResourceDescriptor();
                    d.Identity = identity;
                    d.Kind = k;
                    d.SourcePath = p;
                    d.ContainerChain = c;
                    d.ContentSHA256 = hash;
                    d.Bytes = raw.Bytes;
                    d.DependsOn = deps.ToArray();
                    normalized[identity] = d;
                    array.Add(d);
                    decoderVersions[k] = DecoderVersion;
                    processorVersions[k] = ProcessorVersion;
                }
            }
            DqixResourceDescriptor[] all = array.ToArray();
            if (Disabled)
            {
                DqixResourcePlan plain = new DqixResourcePlan();
                plain.TotalDiscovered = all.Length;
                foreach (DqixResourceDescriptor d in all)
                {
                    DqixResourcePlanEntry entry = new DqixResourcePlanEntry();
                    entry.Identity = d.Identity;
                    entry.Kind = d.Kind;
                    entry.Reason = "store-disabled";
                    entry.Resource = d;
                    plain.Process.Add(entry);
                }
                return plain;
            }
            DqixResourcePlan plan = store.Plan(all, decoderVersions, processorVersions);
            string problem;
            oldRecords = store.LoadRecords(out problem);
            foreach (string identity in plan.Reuse) reuseIdentities.Add(identity);
            return plan;
        }

        /// <summary>True when the plan keeps the cached record for this identity.</summary>
        public bool TryReuse(string identity, out DqixResourceRecord record)
        {
            record = null;
            if (Disabled || !reuseIdentities.Contains(identity)) return false;
            return oldRecords.TryGetValue(identity, out record);
        }

        /// <summary>Reads a cached artifact's bytes from the content-addressed store.</summary>
        public byte[] ReadReusedArtifact(DqixResourceRecord record, string relativePath)
        {
            if (record == null) throw new ArgumentNullException("record");
            string wanted = (relativePath ?? "").Replace('\\', '/').TrimStart('/');
            foreach (DqixResourceArtifact artifact in record.Artifacts)
                if (String.Equals(artifact.Path, wanted, StringComparison.Ordinal))
                {
                    string path = Path.Combine(Path.Combine(StoreRoot, DqixResourceStore.ObjectsFolder), artifact.SHA256);
                    if (!File.Exists(path)) throw new InvalidDataException("Cached resource artifact is missing: " + artifact.SHA256);
                    return File.ReadAllBytes(path);
                }
            throw new InvalidDataException("Resource record has no cached artifact: " + wanted);
        }

        /// <summary>Records the artifacts and fields a processed resource produced.</summary>
        public void RecordOutput(DqixResourceDescriptor resource, DqixResourceOutput output, Dictionary<string, byte[]> artifacts)
        {
            if (resource == null) throw new ArgumentNullException("resource");
            if (output == null) throw new ArgumentNullException("output");
            if (!normalized.ContainsKey(resource.Identity)) throw new InvalidOperationException("Resource was not planned: " + resource.Identity);
            Registered entry = new Registered { Output = output };
            if (artifacts != null)
                foreach (KeyValuePair<string, byte[]> pair in artifacts)
                {
                    string relative = (pair.Key ?? "").Replace('\\', '/').TrimStart('/');
                    if (relative.Length == 0 || relative.IndexOf(':') >= 0) throw new InvalidOperationException("Artifact path must be relative: " + pair.Key);
                    string[] parts = relative.Split('/');
                    foreach (string part in parts)
                        if (part.Length == 0 || part == "." || part == "..") throw new InvalidOperationException("Artifact path leaves the resource folder: " + pair.Key);
                    entry.Artifacts[relative] = pair.Value ?? new byte[0];
                }
            registered[resource.Identity] = entry;
        }

        public void RecordRefused(DqixResourceDescriptor resource, string reason)
        {
            DqixResourceOutput output = new DqixResourceOutput();
            output.Status = "refused";
            output.Reason = reason ?? "";
            RecordOutput(resource, output, null);
        }

        /// <summary>
        /// Writes the artifacts of processed resources and commits the manifest and index. The store's
        /// lock, staging, atomic index-then-manifest commit and full-rebuild rules are the store's own.
        /// </summary>
        public DqixResourceRunResult Commit(CancellationToken token = default(CancellationToken))
        {
            if (!planned) throw new InvalidOperationException("Plan must be called before Commit.");
            if (Disabled) return null;
            List<DqixResourceDescriptor> all = new List<DqixResourceDescriptor>(normalized.Values);
            all.Sort(delegate(DqixResourceDescriptor a, DqixResourceDescriptor b) { return StringComparer.Ordinal.Compare(a.Identity, b.Identity); });
            DqixResourceProcessor processor = delegate(DqixResourceInput input)
            {
                Registered entry;
                if (!registered.TryGetValue(input.Resource.Identity, out entry))
                    throw new InvalidOperationException("No processed output was recorded for planned resource: " + input.Resource.Identity);
                DqixResourceOutput result = new DqixResourceOutput();
                result.Status = entry.Output.Status;
                result.Reason = entry.Output.Reason;
                foreach (KeyValuePair<string, string> pair in entry.Output.Fields) result.Fields[pair.Key] = pair.Value;
                foreach (string relative in entry.Artifacts.Keys)
                {
                    string target = Path.Combine(input.OutputDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
                    string dir = Path.GetDirectoryName(target);
                    if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllBytes(target, entry.Artifacts[relative]);
                    DqixResourceArtifact artifact = new DqixResourceArtifact();
                    artifact.Path = relative;
                    result.Artifacts.Add(artifact);
                }
                return result;
            };
            Result = store.Apply(all.ToArray(), decoderVersions, processorVersions, processor, token);
            return Result;
        }

        // ---- dependency hashes and versions from the shared stage table ----

        static bool TryFindStageHashes(string stage, out Dictionary<string, string> hashes, out string root)
        {
            hashes = null;
            root = null;
            Dictionary<string, string> ambient = ambientDependencyHashes;
            List<string> candidates = new List<string>();
            if (!String.IsNullOrEmpty(ambientSourceRoot)) { candidates.Add(Path.GetFullPath(ambientSourceRoot)); }
            foreach (string candidate in SourceRootCandidates()) if (!candidates.Contains(candidate)) candidates.Add(candidate);
            foreach (string candidate in candidates)
            {
                string table = Path.Combine(candidate, "data", "dqix-preparation-stages.json");
                if (!File.Exists(table)) table = Path.Combine(candidate, "dqix-preparation-stages.json");
                if (!File.Exists(table)) continue;
                Dictionary<string, object> parsed;
                try { parsed = DqixResourceJson.Parse(File.ReadAllText(table, Encoding.UTF8)) as Dictionary<string, object>; }
                catch { continue; }
                if (parsed == null || Convert.ToInt64(parsed.ContainsKey("SchemaVersion") ? parsed["SchemaVersion"] : 0, CultureInfo.InvariantCulture) != 1) continue;
                List<object> rows = parsed.ContainsKey("Stages") ? parsed["Stages"] as List<object> : null;
                if (rows == null) continue;
                Dictionary<string, object> row = null;
                foreach (object item in rows)
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry != null && String.Equals(DqixResourceJson.Text(entry, "Name"), stage, StringComparison.Ordinal)) { row = entry; break; }
                }
                if (row == null) continue;
                Dictionary<string, string> computed = new Dictionary<string, string>(StringComparer.Ordinal);
                bool complete = true;
                foreach (string name in DeclaredNames(row))
                {
                    string hash;
                    if (ambient != null && ambient.TryGetValue(name, out hash) && !String.IsNullOrEmpty(hash))
                    {
                        computed[name] = hash.ToLowerInvariant();
                        continue;
                    }
                    string file = Path.Combine(candidate, name.Replace('/', '\\'));
                    if (!File.Exists(file) && name.IndexOf('/') < 0 && name.IndexOf('\\') < 0)
                    {
                        string desktop = Path.Combine(candidate, "src", "DqixDesktop");
                        if (Directory.Exists(desktop))
                        {
                            string[] found = Directory.GetFiles(desktop, name, SearchOption.AllDirectories);
                            if (found.Length > 0) file = found[0];
                        }
                        if (!File.Exists(file))
                        {
                            string data = Path.Combine(candidate, "data", name);
                            if (File.Exists(data)) file = data;
                        }
                    }
                    if (!File.Exists(file)) { complete = false; break; }
                    try { computed[name] = HashFile(file); } catch { complete = false; break; }
                }
                if (!complete) continue;
                hashes = computed;
                root = candidate;
                return true;
            }
            return false;
        }

        static IEnumerable<string> SourceRootCandidates()
        {
            List<string> seen = new List<string>();
            HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string start in new string[] { Environment.CurrentDirectory, AppDomain.CurrentDomain.BaseDirectory })
            {
                if (String.IsNullOrEmpty(start)) continue;
                string current = Path.GetFullPath(start);
                for (int depth = 0; depth < 8 && !String.IsNullOrEmpty(current); depth++)
                {
                    if (added.Add(current)) { seen.Add(current); yield return current; }
                    DirectoryInfo parent = Directory.GetParent(current);
                    current = parent == null ? null : parent.FullName;
                }
            }
        }

        static List<string> DeclaredNames(Dictionary<string, object> row)
        {
            List<string> names = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in new string[] { "Files", "Bodies", "Scripts", "Tools" })
            {
                List<object> list = row.ContainsKey(key) ? row[key] as List<object> : null;
                if (list == null) continue;
                foreach (object item in list)
                {
                    string name = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!String.IsNullOrEmpty(name) && seen.Add(name)) names.Add(name);
                }
            }
            return names;
        }

        // Decoder version covers the stage's declared input files and pinned tools (the data formats the
        // stage reads). Processor version covers its declared stage bodies and scripts (how it writes
        // output). A viewer or GUI file is in neither list, so editing it moves no version.
        static string HashLines(string stage, Dictionary<string, string> hashes, bool decoder)
        {
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> pair in hashes)
            {
                bool body = pair.Key.StartsWith("src/", StringComparison.OrdinalIgnoreCase) ||
                    (pair.Key.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase));
                if (decoder ? !body : body) lines.Add(pair.Key + ":" + pair.Value);
            }
            lines.Sort(StringComparer.Ordinal);
            return String.Join("\n", lines.ToArray());
        }

        public static string HashFile(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        public static string CanonicalHash(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text ?? ""));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }
    }
}
