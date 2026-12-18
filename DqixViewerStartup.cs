using System;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

public static class DqixViewerTrace
{
    public sealed class Sample
    {
        public string Phase, Kind;
        public int Thread, Gen0, Gen1, Gen2;
        public double Milliseconds;
        public long DomainAllocatedBytes;
        public long Operations, Bytes;
    }
    private static readonly List<Sample> samples = new List<Sample>();
    public static readonly bool Enabled = Initialize();
    private static int epoch, dropped;
    private static bool Initialize()
    {
        bool enabled = Environment.GetEnvironmentVariable("DQIX_VIEWER_PROFILE") == "1";
        if (enabled) AppDomain.MonitoringIsEnabled = true;
        return enabled;
    }
    public struct Scope : IDisposable
    {
        internal string Phase;
        internal long Started, Allocated;
        internal int Epoch, Thread, G0, G1, G2;
        public void Dispose()
        {
            if (Phase == null) return;
            Record(new Sample {
                Phase = Phase, Kind = "work", Thread = Thread,
                Milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - Started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency,
                DomainAllocatedBytes = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - Allocated,
                Gen0 = GC.CollectionCount(0) - G0, Gen1 = GC.CollectionCount(1) - G1, Gen2 = GC.CollectionCount(2) - G2
            }, Epoch);
        }
    }
    public static Scope Begin(string phase)
    {
        if (!Enabled) return default(Scope);
        return new Scope {
            Phase = phase, Started = System.Diagnostics.Stopwatch.GetTimestamp(), Epoch = epoch,
            Thread = Thread.CurrentThread.ManagedThreadId, Allocated = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize,
            G0 = GC.CollectionCount(0), G1 = GC.CollectionCount(1), G2 = GC.CollectionCount(2)
        };
    }
    public static Scope BeginPaint(string name) { return Enabled ? Begin(name + ".paint") : default(Scope); }
    public static void Counter(string phase, long operations, long bytes, long ticks)
    {
        if (!Enabled) return;
        Record(new Sample { Phase = phase, Kind = "counter", Thread = Thread.CurrentThread.ManagedThreadId,
            Operations = operations, Bytes = bytes, Milliseconds = ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency }, epoch);
    }
    private static void Record(Sample sample, int generation)
    {
        lock (samples)
        {
            if (generation != epoch) return;
            if (samples.Count < 4096) samples.Add(sample); else dropped++;
        }
    }
    public static void QueueDelay(long posted)
    {
        if (!Enabled || posted == 0) return;
        Record(new Sample { Phase = "sta.queue", Kind = "queue-wait", Thread = Thread.CurrentThread.ManagedThreadId,
            Milliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - posted) * 1000.0 / System.Diagnostics.Stopwatch.Frequency }, epoch);
    }
    public static void Reset()
    {
        lock (samples) { epoch++; samples.Clear(); dropped = 0; }
    }
    public static Sample[] Snapshot() { lock (samples) return samples.ToArray(); }
    public static int Dropped { get { lock (samples) return dropped; } }
}

public sealed class DqixStartupInput
{
    public string Path, SHA256;
    public bool Csv;
}

public sealed class DqixCatalogRow
{
    internal DqixStartupCatalog Owner;
    internal DqixCatalogTable Table;
    internal long Offset, End;
    internal string[] Compact;
    private PSObject eager;
    public DqixCatalogRow(PSObject row) { eager = row; }
    internal DqixCatalogRow() { }
    public string Field(string name)
    {
        if (eager != null)
        {
            PSPropertyInfo p = eager.Properties[name];
            return p == null || p.Value == null ? "" : LanguagePrimitives.ConvertTo<string>(p.Value);
        }
        int index;
        if (DqixViewerStartup.Columns.TryGetValue(name, out index)) return Compact[index];
        PSObject full = Resolve();
        PSPropertyInfo property = full.Properties[name];
        return property == null ? "" : (string)property.Value;
    }
    public PSObject Resolve() { return eager ?? Owner.Resolve(this); }
}

public sealed class DqixCatalogTable
{
    public string Name;
    public string[] Headers;
    public readonly List<DqixCatalogRow> Rows = new List<DqixCatalogRow>();
    public PSObject[] Materialize()
    {
        PSObject[] rows = new PSObject[Rows.Count];
        for (int i = 0; i < rows.Length; i++) rows[i] = Rows[i].Resolve();
        return rows;
    }
}

public sealed class DqixStartupCatalog : IDisposable
{
    internal FileStream Stream;
    internal DqixStartupInput[] Inputs;
    public string Fingerprint, CacheState;
    public readonly List<DqixCatalogTable> Tables = new List<DqixCatalogTable>();
    public long ResolvedRows { get; private set; }
    public DqixCatalogTable Table(string name)
    {
        foreach (DqixCatalogTable table in Tables) if (table.Name == name) return table;
        throw new InvalidDataException("Required catalog table is absent: " + name);
    }
    public bool HasTable(string name) { foreach (DqixCatalogTable table in Tables) if (table.Name == name) return true; return false; }
    public PSObject Resolve(DqixCatalogRow row)
    {
        lock (this)
        {
            if (Stream == null) throw new ObjectDisposedException("DqixStartupCatalog");
            DqixViewerStartup.Check(Object.ReferenceEquals(row.Owner, this), "Foreign catalog record.");
            Stream.Position = row.Offset;
            var result = new PSObject();
            using (var reader = new BinaryReader(Stream, DqixViewerStartup.Utf8, true))
                foreach (string header in row.Table.Headers)
                    result.Properties.Add(new PSNoteProperty(header, DqixViewerStartup.ReadText(reader, row.End)));
            DqixViewerStartup.Check(Stream.Position == row.End, "Full provenance boundary mismatch.");
            ResolvedRows++;
            return result;
        }
    }
    public void VerifyInputs(CancellationToken token, Func<bool> requested = null)
    {
        foreach (DqixStartupInput input in Inputs)
        {
            DqixViewerStartup.NoLinks(input.Path);
            using (var file = new FileStream(input.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
                DqixViewerStartup.Check(String.Equals(DqixViewerStartup.Hash(file, file.Length, token, requested), input.SHA256, StringComparison.OrdinalIgnoreCase), "Authoritative input changed: " + input.Path);
        }
    }
    public void Dispose() { lock (this) { if (Stream != null) { Stream.Dispose(); Stream = null; } } }
}

public static class DqixViewerStartup
{
    // Named phase timings of the last Load call, in milliseconds: hash, cache_read, cache_build.
    public static readonly Dictionary<string, double> LastLoadTimings = new Dictionary<string, double>(StringComparer.Ordinal);
    private const int Magic = 0x44515350, Version = 2;
    public const int MaxText = 4194304, MaxRecord = 16777216, MaxColumns = 256, MaxRows = 1000000;
    public const long MaxInput = 2147483648L, MaxCache = 8589934592L;
    internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    internal static readonly string[] Projection = {
        "AssetId", "SourceTexture", "Path", "Category", "Width", "Height", "PixelHash", "Tags",
        "OccurrenceCount", "CanonicalPath", "Source", "SourceSHA256", "SourcePath", "SourceContextCategory",
        "Subcategory", "SourceContextSubcategory", "Kind", "Layout", "OriginalId", "ThumbnailPath",
        "ImagePath", "PalettePath", "Name", "TileCount", "Disposition"
    };
    internal static readonly Dictionary<string, int> Columns = Index(Projection);
    private static Dictionary<string, int> Index(string[] fields)
    {
        var result = new Dictionary<string, int>(fields.Length, StringComparer.Ordinal);
        for (int i = 0; i < fields.Length; i++) result.Add(fields[i], i);
        return result;
    }
    internal static void Check(bool condition, string error) { if (!condition) throw new InvalidDataException(error); }
    public static void NoLinks(string path)
    {
        for (string p = Path.GetFullPath(path); !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            try { Check((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0, "Reparse-point path rejected: " + p); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
    public static void PrivateDirectory(string path)
    {
        Check(Path.IsPathRooted(path) && !path.StartsWith("\\\\", StringComparison.Ordinal) && path.TrimEnd('\\').Length > 3, "Cache requires a dedicated local directory.");
        NoLinks(path);
        for (string p = Path.GetFullPath(path); !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            string name = Path.GetFileName(p);
            Check(!((name.StartsWith("TEXTURE_", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".work", StringComparison.OrdinalIgnoreCase)) ||
                name.Equals("UNPACKED", StringComparison.OrdinalIgnoreCase) || name.Equals("native", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("sources", StringComparison.OrdinalIgnoreCase) || name.Equals("library", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("manifests", StringComparison.OrdinalIgnoreCase)), "Cache is inside a protected source/library tree.");
            Check(!File.Exists(Path.Combine(p, "assets.csv")) && !File.Exists(Path.Combine(p, "occurrences.csv")) &&
                !File.Exists(Path.Combine(p, "export-report.json")), "Cache is inside a manifest/export directory.");
        }
        var user = WindowsIdentity.GetCurrent().User;
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        if (!Directory.Exists(path))
        {
            // The folder is made with its rule already in place. A folder made first and given the
            // rule second keeps the rule its parent gave it when the volume refuses the second write,
            // and the next start then refused the cache it had just made (F-22, a workspace on J:).
            try { CreatePrivateDirectory(path, PrivateRules(user, system, true)); }
            catch (Exception error)
            {
                if (!AllowSharedCache) throw new PrivateRuleUnavailableException(path, error);
                Directory.CreateDirectory(path);
            }
        }
        NoLinks(path);
        if (AllowSharedCache) return;
        if (!CurrentUserOnly(ReadPrivateAcl(path), user, system)) throw new PrivateRuleUnavailableException(path, null);
    }

    /// <summary>
    /// True when the folder's effective rules let only the current user and SYSTEM in and the user holds
    /// full control. A folder with no explicit rule takes every rule from a folder the preparation made
    /// private, which is equally safe. A folder with an explicit rule must be protected from inheritance.
    /// </summary>
    static bool CurrentUserOnly(FileSystemSecurity actual, SecurityIdentifier user, SecurityIdentifier system)
    {
        if (actual == null || !actual.GetOwner(typeof(SecurityIdentifier)).Equals(user)) return false;
        bool access = false, explicitRule = false;
        foreach (FileSystemAccessRule rule in actual.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (!rule.IsInherited) explicitRule = true;
            if (rule.AccessControlType != AccessControlType.Allow) continue;
            if (!rule.IdentityReference.Equals(user) && !rule.IdentityReference.Equals(system)) return false;
            if (rule.IdentityReference.Equals(user) && (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl) access = true;
        }
        return access && (actual.AreAccessRulesProtected || !explicitRule);
    }

    static DirectorySecurity PrivateRules(SecurityIdentifier user, SecurityIdentifier system, bool owner)
    {
        DirectorySecurity acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        if (owner) acl.SetOwner(user);
        foreach (SecurityIdentifier sid in new SecurityIdentifier[] { user, system })
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        return acl;
    }

    static FileSystemSecurity ReadPrivateAcl(string path)
    {
        return new DirectoryInfo(path).GetAccessControl();
    }

    static void CreatePrivateDirectory(string path, DirectorySecurity acl)
    {
        Directory.CreateDirectory(path, acl);
    }

    /// <summary>
    /// Creates one folder of a prepared workspace with the current-user-only rule already in place, so
    /// every folder below it inherits that rule. False when the volume cannot hold the rule; the caller
    /// reports it and the start asks the person before it uses such a folder.
    /// </summary>
    public static bool PrivateWorkspaceFolder(string path)
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().User;
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            if (!Directory.Exists(path)) CreatePrivateDirectory(path, PrivateRules(user, system, true));
            if (CurrentUserOnly(ReadPrivateAcl(path), user, system)) return true;
            // A folder this application made before this rule existed is repaired in place. Writing the
            // rule without the owner is what some volumes allow when they refuse the owner write.
            new DirectoryInfo(path).SetAccessControl(PrivateRules(user, system, false));
            return CurrentUserOnly(ReadPrivateAcl(path), user, system);
        }
        catch (Exception) { return false; }
    }

    /// <summary>True when a person chose to keep a cache folder the volume cannot make private.</summary>
    public static bool AllowSharedCache;

    /// <summary>
    /// The cache folder cannot hold a current-user-only rule. One sentence names the folder, what is
    /// wrong and what the person can do; the window offers to continue or to choose another folder.
    /// </summary>
    public sealed class PrivateRuleUnavailableException : Exception
    {
        public readonly string Folder;
        public PrivateRuleUnavailableException(string folder, Exception inner)
            : base("Cannot use the cache " + folder + ". It is not private or current-user owned. Make the folder private for your user, or choose a workspace folder on a drive that allows folder permissions, then run again.", inner)
        {
            Folder = folder;
        }
    }
    internal static string Hash(Stream stream, long length, CancellationToken token, Func<bool> requested = null)
    {
        using (var sha = SHA256.Create())
        {
            byte[] buffer = new byte[65536];
            while (length > 0)
            {
                token.ThrowIfCancellationRequested();
                if (requested != null && requested()) throw new OperationCanceledException("Catalog verification cancelled.");
                int n = stream.Read(buffer, 0, (int)Math.Min(length, buffer.Length));
                if (n == 0) throw new EndOfStreamException();
                sha.TransformBlock(buffer, 0, n, buffer, 0); length -= n;
            }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }
    }
    private static FileStream Lock(string directory, CancellationToken token, Action<string> progress)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string path = Path.Combine(directory, "build.lock");
        bool reported = false;
        while (true)
        {
            token.ThrowIfCancellationRequested(); NoLinks(path);
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                if (clock.Elapsed.TotalMinutes > 5) throw new IOException("Startup cache lock unavailable for five minutes.");
                if (!reported) { progress("Waiting for another verified cache builder…"); reported = true; }
                if (token.WaitHandle.WaitOne(50)) token.ThrowIfCancellationRequested();
            }
        }
    }
    public static DqixStartupCatalog Load(string root, string directory, string schema, DqixStartupInput[] identities, CancellationToken token, Action<string> progress)
    {
        token.ThrowIfCancellationRequested();
        root = Path.GetFullPath(root).TrimEnd('\\'); directory = Path.GetFullPath(directory).TrimEnd('\\');
        Check(Directory.Exists(root) && !root.StartsWith("\\\\", StringComparison.Ordinal), "Manifest root unavailable/not local."); NoLinks(root);
        // The viewer now binds the Player Preview contracts and their renderer
        // helpers in addition to the original catalog helpers. Keep the set
        // bounded, but allow the complete exact-input identity list.
        Check(identities != null && identities.Length > 0 && identities.Length <= 128 && !String.IsNullOrEmpty(schema), "Invalid startup identity set.");
        Check(!String.Equals(root, directory, StringComparison.OrdinalIgnoreCase) && !root.StartsWith(directory + "\\", StringComparison.OrdinalIgnoreCase) && !directory.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase), "Cache overlaps manifest tree.");
        foreach (DqixStartupInput input in identities)
            Check(!Path.GetFullPath(input.Path).StartsWith(directory + "\\", StringComparison.OrdinalIgnoreCase), "Cache overlaps authoritative input.");
        PrivateDirectory(directory);
        using (var heldLock = Lock(directory, token, progress))
        {
            var files = new List<FileStream>();
            LastLoadTimings.Clear();
            System.Diagnostics.Stopwatch phaseClock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                string key;
                using (DqixViewerTrace.Begin("startup.hash-first-pass"))
                using (var buffer = new MemoryStream())
                using (var binding = new BinaryWriter(buffer, Utf8, true))
                {
                    binding.Write(Version); WriteText(binding, root); WriteText(binding, schema);
                    foreach (string field in Projection) WriteText(binding, field);
                    // Open every input first (same order, same share mode, same messages), then hash
                    // them together. The files stay open until the end of Load, so the open handles
                    // guard the bytes exactly as the former sequential pass did; only the reading
                    // and SHA-256 work now overlaps across inputs.
                    for (int i = 0; i < identities.Length; i++)
                    {
                        DqixStartupInput input = identities[i];
                        token.ThrowIfCancellationRequested(); NoLinks(input.Path);
                        Check(input.SHA256 != null && input.SHA256.Length == 64, "Invalid expected input SHA256.");
                        var file = new FileStream(input.Path, FileMode.Open, FileAccess.Read, FileShare.Read); files.Add(file);
                        Check(file.Length <= MaxInput, "Authoritative input exceeds bounded format capacity.");
                        progress("Verifying " + Path.GetFileName(input.Path));
                    }
                    string[] hashes = new string[identities.Length];
                    Action<int> hashInput = delegate(int i)
                    {
                        hashes[i] = Hash(files[i], files[i].Length, token);
                    };
                    if (identities.Length >= 2)
                    {
                        var options = new System.Threading.Tasks.ParallelOptions();
                        options.MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount);
                        try { System.Threading.Tasks.Parallel.For(0, identities.Length, options, hashInput); }
                        catch (AggregateException error)
                        {
                            OperationCanceledException cancelled = error.InnerException as OperationCanceledException;
                            if (cancelled != null) throw cancelled;
                            if (error.InnerException != null) throw error.InnerException;
                            throw;
                        }
                    }
                    else hashInput(0);
                    for (int i = 0; i < identities.Length; i++)
                    {
                        DqixStartupInput input = identities[i];
                        string hash = hashes[i];
                        Check(String.Equals(hash, input.SHA256, StringComparison.OrdinalIgnoreCase), "AUTHORITATIVE HASH MISMATCH: " + input.Path);
                        files[i].Position = 0; WriteText(binding, Path.GetFullPath(input.Path)); WriteText(binding, hash);
                        binding.Write(files[i].Length); binding.Write(input.Csv);
                    }
                    binding.Flush(); buffer.Position = 0; key = Hash(buffer, buffer.Length, token);
                }
                LastLoadTimings["hash"] = phaseClock.Elapsed.TotalMilliseconds; phaseClock.Restart();
                string cache = Path.Combine(directory, "catalog.bin"); NoLinks(cache);
                DqixStartupCatalog catalog = null;
                if (File.Exists(cache))
                {
                    try { using (DqixViewerTrace.Begin("startup.cache-read")) catalog = Read(cache, key, token); catalog.CacheState = "warm"; progress("Verified warm catalog cache"); }
                    catch (InvalidDataException ex) { progress("REBUILD stale/corrupt cache: " + ex.Message); }
                    catch (EndOfStreamException ex) { progress("REBUILD truncated cache: " + ex.Message); }
                    catch (DecoderFallbackException ex) { progress("REBUILD corrupt cache encoding: " + ex.Message); }
                    LastLoadTimings["cache_read"] = phaseClock.Elapsed.TotalMilliseconds; phaseClock.Restart();
                }
                if (catalog == null)
                {
                    progress("Building verified compact catalog");
                    PruneStaleParts(directory);
                    string part = Path.Combine(directory, "build-" + Guid.NewGuid().ToString("N") + ".part");
                    try
                    {
                        Write(part, identities, files, key, token, progress);
                        using (var valid = Read(part, key, token)) { }
                        progress("Publishing verified catalog"); token.ThrowIfCancellationRequested();
                        NoLinks(cache); NoLinks(part); PrivateDirectory(directory);
                        Publish(part, cache);
                        catalog = Read(cache, key, token); catalog.CacheState = "cold";
                    }
                    finally { if (File.Exists(part)) { NoLinks(part); File.Delete(part); } LastLoadTimings["cache_build"] = phaseClock.Elapsed.TotalMilliseconds; }
                }
                // No second hashing pass. Every input stays open with FileShare.Read
                // from the pass above until the finally below disposes it, and Windows
                // enforces that in both directions: a write open is refused while such a
                // handle is held, and an already-open writer makes the read open fail in
                // the first place (both measured; see docs/workbench/preparation-cache.md).
                // The bytes consumed by a rebuild therefore cannot differ from the bytes
                // hashed and compared to the expected SHA256 above, so re-hashing them
                // only repeated that work: 1.54 s of a 22 s start. If this share mode is
                // ever relaxed, this check must come back.
                catalog.Inputs = identities; return catalog;
            }
            finally { foreach (FileStream file in files) file.Dispose(); }
        }
    }
    // Publishing the cache replaces any prior catalog.bin. File.Replace intermittently fails with Win32
    // error 1175 ("Unable to remove the file to be replaced") while an indexer, sync client or scanner
    // briefly holds the destination, so retry and then fall back to a plain remove-and-move. The cache is
    // re-read and hash-verified right after publishing, so a non-atomic publish cannot admit bad data.
    private static void Publish(string part, string cache)
    {
        for (int attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                if (File.Exists(cache)) File.Replace(part, cache, null); else File.Move(part, cache);
                return;
            }
            catch (IOException) { if (attempt == 10) break; }
            catch (UnauthorizedAccessException) { if (attempt == 10) break; }
            System.Threading.Thread.Sleep(25 * attempt);
        }
        if (File.Exists(cache)) File.Delete(cache);
        File.Move(part, cache);
    }
    // Every build writes a uniquely named temporary file and removes it in a finally, so any other
    // build-*.part still in the directory belongs to a process that was killed mid-build; a part is
    // never resumed. Prune ones older than an hour (skipping anything still in use, or freshly created
    // by a concurrent build) so a killed build cannot leak its multi-hundred-megabyte temporary file.
    private static void PruneStaleParts(string directory)
    {
        if (!Directory.Exists(directory)) return;
        DateTime cutoff = DateTime.UtcNow.AddHours(-1);
        foreach (string stale in Directory.GetFiles(directory, "build-*.part"))
        {
            try { if (File.GetLastWriteTimeUtc(stale) < cutoff) { NoLinks(stale); File.Delete(stale); } }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    // Streaming adaptation of the existing strict context-refinement reader; no line/comma splitting.
    public static IEnumerable<string[]> Csv(TextReader reader, CancellationToken token)
    {
        var fields = new List<string>(); var field = new StringBuilder();
        bool quoted = false, closed = false, start = true, any = false; int value, chars = 0;
        while ((value = reader.Read()) >= 0)
        {
            if ((++chars & 4095) == 0) token.ThrowIfCancellationRequested();
            Check(chars <= MaxRecord && field.Length <= MaxText, "CSV record/field exceeds bounds.");
            char c = (char)value; any = true;
            if (quoted)
            {
                if (c == '"') { if (reader.Peek() == '"') { reader.Read(); field.Append('"'); } else { quoted = false; closed = true; } }
                else field.Append(c);
                continue;
            }
            if (c == '"' && start) { quoted = true; start = false; continue; }
            if (c == ',' || c == '\r' || c == '\n')
            {
                fields.Add(field.ToString()); field.Length = 0; start = true; closed = false;
                Check(fields.Count <= MaxColumns, "Too many CSV columns.");
                if (c == ',') continue;
                if (c == '\r' && reader.Peek() == '\n') reader.Read();
                yield return fields.ToArray(); fields.Clear(); chars = 0; any = false; continue;
            }
            Check(!closed && c != '"', "Malformed CSV quoting."); field.Append(c); start = false;
        }
        token.ThrowIfCancellationRequested(); Check(!quoted && field.Length <= MaxText, "Unterminated/oversized CSV field.");
        if (any) { fields.Add(field.ToString()); Check(fields.Count <= MaxColumns, "Too many CSV columns."); yield return fields.ToArray(); }
    }
    private static void Headers(string[] headers)
    {
        Check(headers.Length > 0 && headers.Length <= MaxColumns, "Invalid CSV header count.");
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string header in headers) Check(!String.IsNullOrEmpty(header) && unique.Add(header), "Empty/duplicate CSV header.");
    }
    private static void Write(string path, DqixStartupInput[] inputs, List<FileStream> files, string key, CancellationToken token, Action<string> progress)
    {
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536))
        using (var writer = new BinaryWriter(output, Utf8, true))
        {
            writer.Write(Magic); writer.Write(Version); WriteText(writer, key);
            int tables = 0; foreach (var input in inputs) if (input.Csv) tables++;
            Check(tables > 0 && tables <= 8, "Invalid table count."); writer.Write(tables);
            for (int f = 0; f < files.Count; f++)
            {
                if (!inputs[f].Csv) continue;
                files[f].Position = 0;
                if (files[f].Length >= 3)
                {
                    int a = files[f].ReadByte(), b = files[f].ReadByte(), c = files[f].ReadByte();
                    if (a != 239 || b != 187 || c != 191) files[f].Position = 0;
                }
                string[] headers = null; Dictionary<string, int> columns = null; int rows = 0; long countAt = 0;
                using (var reader = new StreamReader(files[f], Utf8, false, 65536, true))
                    foreach (string[] row in Csv(reader, token))
                    {
                        if (headers == null)
                        {
                            headers = row; Headers(row); columns = Index(row);
                            WriteText(writer, Path.GetFileName(inputs[f].Path)); writer.Write(row.Length);
                            foreach (string name in row) WriteText(writer, name);
                            countAt = output.Position; writer.Write(0); continue;
                        }
                        Check(row.Length == headers.Length && rows < MaxRows, "CSV row count/width mismatch.");
                        token.ThrowIfCancellationRequested();
                        if ((rows & 4095) == 0) progress("Indexing " + Path.GetFileName(inputs[f].Path) + ": " + rows);
                        long at = output.Position; writer.Write(0); long start = output.Position;
                        foreach (string value in row) WriteText(writer, value);
                        long end = output.Position; Check(end - start <= MaxRecord, "Full record exceeds bound.");
                        output.Position = at; writer.Write((int)(end - start)); output.Position = end;
                        foreach (string column in Projection) { int i; WriteText(writer, columns.TryGetValue(column, out i) ? row[i] : ""); }
                        Check(output.Length <= MaxCache - 64, "Cache exceeds bound."); rows++;
                    }
                Check(headers != null, "Missing CSV header.");
                long finish = output.Position; output.Position = countAt; writer.Write(rows); output.Position = finish;
            }
            writer.Flush(); long length = output.Length; output.Position = 0;
            string hash = Hash(output, length, token); output.Position = length;
            writer.Write(Encoding.ASCII.GetBytes(hash)); writer.Flush(); output.Flush(true);
        }
    }
    private static DqixStartupCatalog Read(string path, string key, CancellationToken token)
    {
        NoLinks(path);
        var result = new DqixStartupCatalog { Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536), Fingerprint = key };
        try
        {
            var file = result.Stream;
            Check(file.Length >= 80 && file.Length <= MaxCache, "Invalid cache length."); long end = file.Length - 64;
            // Read the cache payload once. The checksum and the header/row parse used to read the
            // same 142 MB from disk twice; the bytes are held once (bounded fast path up to
            // 2 GB) and the stream stays open for row resolution.
            string actual;
            byte[] payload = null;
            int payloadLength = end <= Int32.MaxValue ? (int)end : -1;
            using (DqixViewerTrace.Begin("startup.cache-checksum"))
            {
                if (payloadLength >= 0)
                {
                    payload = new byte[payloadLength];
                    file.Position = 0;
                    int filled = 0;
                    while (filled < payloadLength)
                    {
                        token.ThrowIfCancellationRequested();
                        int read = file.Read(payload, filled, payloadLength - filled);
                        if (read == 0) throw new EndOfStreamException("Truncated compact cache.");
                        filled += read;
                    }
                    using (var sha = SHA256.Create()) actual = BitConverter.ToString(sha.ComputeHash(payload, 0, payloadLength)).Replace("-", "");
                }
                else actual = Hash(file, end, token);
            }
            byte[] footer = new byte[64];
            Check(file.Read(footer, 0, 64) == 64 && actual == Encoding.ASCII.GetString(footer), "Cache checksum mismatch.");
            file.Position = 0;
            {
                var reader = new CompactReader(file, end, payload);
                Check(reader.ReadInt32() == Magic && reader.ReadInt32() == Version, "Cache version mismatch.");
                Check(reader.ReadText() == key, "Cache input/root/schema/helper/policy binding differs.");
                int tables = reader.ReadInt32(); Check(tables > 0 && tables <= 8, "Invalid cache table count.");
                var names = new HashSet<string>(StringComparer.Ordinal);
                var metadataStrings = new Dictionary<string, string>(StringComparer.Ordinal);
                long seekTicks = 0, seekCount = 0, skippedBytes = 0;
                for (int t = 0; t < tables; t++)
                {
                    var table = new DqixCatalogTable { Name = reader.ReadText() }; Check(names.Add(table.Name), "Duplicate cache table.");
                    int columns = reader.ReadInt32(); Check(columns > 0 && columns <= MaxColumns, "Invalid column count.");
                    table.Headers = new string[columns]; for (int i = 0; i < columns; i++) table.Headers[i] = reader.ReadText();
                    Headers(table.Headers);
                    int rows = reader.ReadInt32(); Check(rows >= 0 && rows <= MaxRows, "Invalid row count.");
                    for (int n = 0; n < rows; n++)
                    {
                        token.ThrowIfCancellationRequested(); int bytes = reader.ReadInt32(); long start = reader.Position;
                        Check(bytes >= columns * 4 && bytes <= MaxRecord && start + bytes <= end, "Invalid full-row bounds.");
                        long seekStarted = DqixViewerTrace.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        reader.Skip(bytes);
                        if (DqixViewerTrace.Enabled) { seekTicks += System.Diagnostics.Stopwatch.GetTimestamp() - seekStarted; seekCount++; skippedBytes += bytes; }
                        var row = new DqixCatalogRow { Owner = result, Table = table, Offset = start, End = start + bytes, Compact = new string[Projection.Length] };
                        for (int i = 0; i < row.Compact.Length; i++)
                        {
                            string value = reader.ReadText(), existing;
                            if (value.Length != 0 && (i == 3 || i == 4 || i == 5 || i == 7 || i == 8 ||
                                i == 10 || i == 11 || i == 12 || i == 13 || i == 14 || i == 15 || i == 16 || i == 21 || i == 23 || i == 24))
                            {
                                if (metadataStrings.TryGetValue(value, out existing)) value = existing;
                                else if (metadataStrings.Count < 16384) metadataStrings.Add(value, value);
                            }
                            row.Compact[i] = value;
                        }
                        table.Rows.Add(row);
                    }
                    result.Tables.Add(table);
                }
                Check(reader.Position == end, "Cache trailing/missing payload.");
                DqixViewerTrace.Counter("startup.cache-full-row-skip", seekCount, skippedBytes, seekTicks);
            }
            return result;
        }
        catch { result.Dispose(); throw; }
    }
    private sealed class CompactReader
    {
        private readonly Stream source;
        private readonly long end;
        private readonly byte[] sourceBytes;
        private readonly byte[] buffer = new byte[65536];
        private byte[] scratch = new byte[256];
        private int offset, available;
        public long Position { get; private set; }
        public CompactReader(Stream source, long end) : this(source, end, null) { }
        public CompactReader(Stream source, long end, byte[] all)
        {
            this.source = source; this.end = end; this.sourceBytes = all; Position = all == null ? source.Position : 0;
            Check(Position >= 0 && end >= Position && end <= source.Length, "Invalid compact reader bounds.");
        }
        private void Refill()
        {
            if (source.Position != Position) source.Position = Position;
            offset = 0;
            available = source.Read(buffer, 0, (int)Math.Min(buffer.Length, end - Position));
            if (available == 0) throw new EndOfStreamException("Truncated compact cache.");
        }
        private void Copy(byte[] destination, int count)
        {
            int written = 0;
            while (written < count)
            {
                if (available == 0) Refill();
                int take = Math.Min(available, count - written);
                Buffer.BlockCopy(buffer, offset, destination, written, take);
                offset += take; available -= take; Position += take; written += take;
            }
        }
        public int ReadInt32()
        {
            Check(Position + 4 <= end, "Truncated integer.");
            if (sourceBytes != null)
            {
                int direct = (int)Position; Position += 4;
                return unchecked(sourceBytes[direct] | sourceBytes[direct + 1] << 8 | sourceBytes[direct + 2] << 16 | sourceBytes[direct + 3] << 24);
            }
            byte[] bytes = buffer; int index = offset;
            if (available < 4)
            {
                Copy(scratch, 4); bytes = scratch; index = 0;
            }
            else { offset += 4; available -= 4; Position += 4; }
            return unchecked(bytes[index] | bytes[index + 1] << 8 | bytes[index + 2] << 16 | bytes[index + 3] << 24);
        }
        public string ReadText()
        {
            int length = ReadInt32();
            Check(length >= 0 && length <= MaxText * 4 && Position + length <= end, "Invalid text bounds.");
            if (length == 0) return String.Empty;
            if (sourceBytes != null)
            {
                int start = (int)Position; Position += length;
                string direct = Utf8.GetString(sourceBytes, start, length);
                Check(direct.Length <= MaxText, "Decoded text exceeds bound."); return direct;
            }
            string value;
            if (length <= available)
            {
                value = Utf8.GetString(buffer, offset, length);
                offset += length; available -= length; Position += length;
            }
            else
            {
                if (scratch.Length < length) scratch = new byte[length];
                Copy(scratch, length); value = Utf8.GetString(scratch, 0, length);
            }
            Check(value.Length <= MaxText, "Decoded text exceeds bound."); return value;
        }
        public void Skip(int bytes)
        {
            Check(bytes >= 0 && Position + bytes <= end, "Invalid full-row bounds.");
            if (sourceBytes != null) { Position += bytes; return; }
            if (bytes <= available) { offset += bytes; available -= bytes; }
            else { offset = available = 0; }
            Position += bytes;
        }
    }
    private static void WriteText(BinaryWriter writer, string text)
    {
        text = text ?? ""; Check(text.Length <= MaxText, "Text exceeds bound.");
        byte[] bytes = Utf8.GetBytes(text); writer.Write(bytes.Length); writer.Write(bytes);
    }
    internal static string ReadText(BinaryReader reader, long end)
    {
        Check(reader.BaseStream.Position + 4 <= end, "Truncated text length."); int length = reader.ReadInt32();
        Check(length >= 0 && length <= MaxText * 4 && reader.BaseStream.Position + length <= end, "Invalid text bounds.");
        if (length == 0) return String.Empty;
        byte[] bytes = reader.ReadBytes(length); Check(bytes.Length == length, "Truncated text.");
        string value = Utf8.GetString(bytes); Check(value.Length <= MaxText, "Decoded text exceeds bound."); return value;
    }
}
