using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Dqix.Data;

// Tier 2 of the thumbnail cache: one canonical 256x256 PNG master per MasterKey under
// <Workspace>\VIEWER_USER_DATA\thumbnail-master-v1. index-v1.json is the single authority for
// lookups, byte accounting, LRU eviction and unavailable records. No directory enumeration runs
// on a lookup or on an ordinary write; the only scan is first construction/index recovery.
public sealed class DqixThumbnailStoredPose
{
    public string PoseKind = "";
    public string ClipRule = "";
    public int ClipIndex = -1;
    public string ClipName = "";
    public double FrameFraction = -1.0;
    public int FrameAttempt = -1;
    public bool UsedOtherClipFallback;
    public bool UsedIgnoreAlphaFallback;
    public bool UsedRestFallback;
    public bool UsedTurnedYawFallback;
}

public sealed class DqixThumbnailMasterEntry
{
    public string MasterKey, FilePath, PngSha256;
    public string ContextId, SourceSha256, NativeSha256, InventorySha256;
    public string PoseFingerprint, RenderFingerprint;
    public string Generator, GeneratorVersion;
    // Stored as its exact contract name so the JSON index and diagnostics stay stable even
    // when Agent 1's generator enum type is not present in this assembly yet.
    public string FallbackReason;
    public string FallbackDetail;
    public object ResolvedPose;
    public bool Visible;
    // Frame-sampling rule version that produced this master. Old indexes lack the field (0);
    // only a blank master from an older version is retried, so visible masters stay cached.
    public int SamplingVersion;
    public int FrameEvaluations;
    public int Width, Height;
    public long Bytes;
    public DateTime CreatedUtc, LastAccessUtc;
}

public sealed class DqixThumbnailUnavailableEntry
{
    public string MasterKey, Fingerprint, Reason, Detail;
    public DateTime UpdatedUtc;
}

// Small reflection bridge for the Agent 1/Agent 3 contract types (identity, generation result,
// resolved pose and generator enums). Agent 2 owns the cache, not those types; using field and
// property names from the shared contract lets this branch compile and pass its gate alone while
// accepting the strongly typed objects when the other phases land.
internal static class DqixThumbnailReflection
{
    internal static object Unwrap(object value)
    {
        if (value == null) return null;
        Type type = value.GetType();
        if (type.FullName == "System.Management.Automation.PSObject")
        {
            PropertyInfo baseProperty = type.GetProperty("BaseObject", BindingFlags.Public | BindingFlags.Instance);
            if (baseProperty != null) return Unwrap(baseProperty.GetValue(value, null));
        }
        return value;
    }
    internal static object Get(object target, string name)
    {
        target = Unwrap(target);
        if (target == null) return null;
        var dictionary = target as IDictionary<string, object>;
        if (dictionary != null)
        {
            object found;
            if (dictionary.TryGetValue(name, out found)) return found;
            foreach (var pair in dictionary)
                if (String.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (property != null && property.GetIndexParameters().Length == 0) return property.GetValue(target, null);
        return null;
    }
    internal static bool Has(object target, string name)
    {
        target = Unwrap(target);
        if (target == null) return false;
        var dictionary = target as IDictionary<string, object>;
        if (dictionary != null)
        {
            foreach (var pair in dictionary)
                if (String.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        Type type = target.GetType();
        return type.GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) != null ||
            type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) != null;
    }
    internal static string Text(object target, string name)
    {
        object value = Get(target, name);
        if (value == null) return null;
        return value.ToString();
    }
    internal static int Int(object target, string name, int fallback)
    {
        object value = Get(target, name);
        if (value == null) return fallback;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return fallback; }
    }
    internal static double Double(object target, string name, double fallback)
    {
        object value = Get(target, name);
        if (value == null) return fallback;
        try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return fallback; }
    }
    internal static bool Bool(object target, string name)
    {
        object value = Get(target, name);
        if (value == null) return false;
        try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return false; }
    }
    internal static object Call(object target, string name)
    {
        target = Unwrap(target);
        if (target == null) return null;
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
        if (method == null) return null;
        try { return method.Invoke(target, null); }
        catch (TargetInvocationException error) { if (error.InnerException != null) throw error.InnerException; throw; }
    }
    internal static bool IsHex(string text)
    {
        if (String.IsNullOrEmpty(text) || text.Length != 64) return false;
        foreach (char c in text)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        return true;
    }
    internal static string Lower(string text) { return text == null ? null : text.ToLowerInvariant(); }
    internal static string Sha256(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
}

internal sealed class DqixThumbnailIdentityData
{
    internal string MasterKey, Fingerprint, ContextId, SourceSha256, NativeSha256, InventorySha256;
    internal string PoseFingerprint, RenderFingerprint;
    internal int Width, Height;
    internal bool IsMaster;
}

internal static class DqixThumbnailIdentityReader
{
    internal static DqixThumbnailIdentityData Read(object identity, bool requireMaster)
    {
        object value = DqixThumbnailReflection.Unwrap(identity);
        if (value == null) throw new ArgumentNullException("identity");
        int width = DqixThumbnailReflection.Int(value, "Width", 256);
        int height = DqixThumbnailReflection.Int(value, "Height", 256);
        bool isMaster = DqixThumbnailReflection.Has(value, "IsMaster")
            ? DqixThumbnailReflection.Bool(value, "IsMaster")
            : width == 256 && height == 256;
        object master = value;
        if (!isMaster)
        {
            if (requireMaster) throw new ArgumentException("WriteMaster accepts only a 256x256 master identity.");
            object converted = DqixThumbnailReflection.Call(value, "ToMaster");
            if (converted != null) master = DqixThumbnailReflection.Unwrap(converted);
        }
        string masterKey = DqixThumbnailReflection.Text(master, "MasterKey");
        if (!DqixThumbnailReflection.IsHex(masterKey)) throw new ArgumentException("Thumbnail identity has no valid MasterKey.");
        var result = new DqixThumbnailIdentityData
        {
            MasterKey = masterKey.ToLowerInvariant(),
            // Unavailable records are keyed by the exact master fingerprint even when the
            // caller passes a display identity.
            Fingerprint = DqixThumbnailReflection.Text(master, "Fingerprint"),
            ContextId = DqixThumbnailReflection.Text(master, "ContextId"),
            SourceSha256 = DqixThumbnailReflection.Lower(DqixThumbnailReflection.Text(master, "SourceSha256")),
            NativeSha256 = DqixThumbnailReflection.Lower(DqixThumbnailReflection.Text(master, "NativeSha256")),
            InventorySha256 = DqixThumbnailReflection.Lower(DqixThumbnailReflection.Text(master, "InventorySha256")),
            Width = width, Height = height, IsMaster = isMaster
        };
        result.PoseFingerprint = DqixThumbnailReflection.Text(master, "PoseFingerprint");
        if (String.IsNullOrEmpty(result.PoseFingerprint))
        {
            object pose = DqixThumbnailReflection.Get(master, "Pose");
            object text = DqixThumbnailReflection.Call(pose, "CanonicalText");
            result.PoseFingerprint = text == null ? "" : text.ToString();
        }
        result.RenderFingerprint = DqixThumbnailReflection.Text(master, "RenderFingerprint");
        if (String.IsNullOrEmpty(result.RenderFingerprint))
        {
            object render = DqixThumbnailReflection.Get(master, "RenderOptions");
            object text = DqixThumbnailReflection.Call(render, "CanonicalText");
            result.RenderFingerprint = text == null ? "" : text.ToString();
        }
        if (String.IsNullOrEmpty(result.Fingerprint)) result.Fingerprint = DqixThumbnailReflection.Text(master, "Fingerprint");
        if (String.IsNullOrEmpty(result.Fingerprint)) result.Fingerprint = result.MasterKey;
        return result;
    }
}

public sealed class DqixThumbnailMasterStore : IDisposable
{
    public const int MaxEntries = 20000;
    public const long MaxBytes = 512L * 1024L * 1024L;
    public const long MaxMasterPngBytes = 2L * 1024L * 1024L;
    public const int MasterWidth = 256;
    public const int MasterHeight = 256;
    public const string StoreVersion = "dqix-thumbnail-master-1";
    // Version 2 adds the 0/50/80 fallback sampling positions (Jay 2026-12-28).
    public const int SamplingRuleVersion = 2;
    public const int MaxUnavailable = 512;
    const int SchemaVersion = 1;
    const string IndexFileName = "index-v1.json";

    sealed class ResolvedPoseRecord
    {
        public string PoseKind = "", ClipRule = "", ClipName = "";
        public int ClipIndex = -1, FrameAttempt = -1;
        public double FrameFraction = -1.0;
        public bool UsedOtherClipFallback, UsedIgnoreAlphaFallback, UsedRestFallback, UsedTurnedYawFallback;
    }
    sealed class MasterEntryRecord
    {
        public string MasterKey, File, PngSha256, ContextId, SourceSha256, NativeSha256, InventorySha256;
        public string PoseFingerprint, RenderFingerprint, Generator, GeneratorVersion, FallbackReason, FallbackDetail;
        public ResolvedPoseRecord ResolvedPose = new ResolvedPoseRecord();
        public int SamplingVersion, FrameEvaluations;
        public int Width, Height;
        public long Bytes;
        public bool Visible;
        public string CreatedUtc, LastAccessUtc;
    }
    sealed class UnavailableRecord
    {
        public string MasterKey, Fingerprint, Reason, Detail, UpdatedUtc;
    }
    sealed class IndexDocument
    {
        public string Kind = "dqix-thumbnail-master-index";
        public int SchemaVersion = 1;
        public string StoreVersion = "dqix-thumbnail-master-1";
        public List<MasterEntryRecord> Entries = new List<MasterEntryRecord>();
        public List<UnavailableRecord> Unavailable = new List<UnavailableRecord>();
    }

    readonly string workspace;
    readonly string root, indexPath, mastersPath;
    readonly object gate = new object();
    readonly Dictionary<string, DqixThumbnailMasterEntry> entries = new Dictionary<string, DqixThumbnailMasterEntry>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DqixThumbnailUnavailableEntry> unavailable = new Dictionary<string, DqixThumbnailUnavailableEntry>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> relativeFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> activePins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly DqixJsonSerializer serializer = new DqixJsonSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 16 };
    Timer flushTimer;
    bool dirty, flushScheduled, disposed;
    long totalBytes;
    long byteBudget = MaxBytes;

    public DqixThumbnailMasterStore(string workspace) : this(workspace, null) { }

    public DqixThumbnailMasterStore(string workspace, string explicitRoot)
    {
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("A prepared workspace is required.", "workspace");
        this.workspace = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(this.workspace)) throw new DirectoryNotFoundException("Workspace folder is missing: " + this.workspace);
        string requested = String.IsNullOrEmpty(explicitRoot)
            ? Path.Combine(this.workspace, "VIEWER_USER_DATA", "thumbnail-master-v1")
            : explicitRoot;
        root = DqixModelResources.LocalPath(this.workspace, requested);
        indexPath = Path.Combine(root, IndexFileName);
        mastersPath = Path.Combine(root, "masters");
        EnsurePrivateTree(root);
        Directory.CreateDirectory(mastersPath);
        DqixViewerStartup.NoLinks(mastersPath);
        string environmentBudget = Environment.GetEnvironmentVariable("DQIX_THUMBNAIL_MASTER_BYTES");
        long configured;
        if (!String.IsNullOrEmpty(environmentBudget) && Int64.TryParse(environmentBudget, NumberStyles.Integer, CultureInfo.InvariantCulture, out configured) && configured > 0)
            byteBudget = Math.Max(MaxBytes, Math.Min(1024L * 1024L * 1024L, configured));
        flushTimer = new Timer(OnFlushTimer, null, Timeout.Infinite, Timeout.Infinite);
        lock (gate) { LoadOrRecoverIndexLocked(); }
    }

    void EnsurePrivateTree(string directory)
    {
        var missing = new Stack<string>();
        for (string current = Path.GetFullPath(directory); !String.IsNullOrEmpty(current) && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            missing.Push(current);
            if (String.Equals(current.TrimEnd(Path.DirectorySeparatorChar), workspace, StringComparison.OrdinalIgnoreCase)) break;
        }
        while (missing.Count > 0)
        {
            string next = missing.Pop();
            DqixModelResources.LocalPath(workspace, next);
            DqixViewerStartup.PrivateDirectory(next);
        }
        DqixViewerStartup.NoLinks(directory);
    }

    public string Root { get { return root; } }
    public string IndexPath { get { return indexPath; } }
    public long ByteBudget { get { return byteBudget; } set { if (value > 0) byteBudget = value; } }
    public int EntryCount { get { lock (gate) { return entries.Count; } } }
    public long TotalBytes { get { lock (gate) { return totalBytes; } } }
    public int UnavailableCount { get { lock (gate) { return unavailable.Count; } } }

    public bool TryGetEntry(string masterKey, out DqixThumbnailMasterEntry entry)
    {
        entry = null;
        if (!DqixThumbnailReflection.IsHex(masterKey)) return false;
        lock (gate) { return entries.TryGetValue(masterKey, out entry); }
    }

    public bool TryGetUnavailable(string masterKey, out DqixThumbnailUnavailableEntry entry)
    {
        entry = null;
        if (!DqixThumbnailReflection.IsHex(masterKey)) return false;
        lock (gate) { return unavailable.TryGetValue(masterKey, out entry); }
    }

    static string Iso(DateTime value)
    {
        return value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
    }
    static DateTime ParseIso(string text)
    {
        DateTime value;
        if (!String.IsNullOrEmpty(text) &&
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value))
            return DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return DateTime.MinValue;
    }
    static string SanitizeDetail(string detail)
    {
        if (String.IsNullOrEmpty(detail)) return "";
        string text = detail.Replace('\r', ' ').Replace('\n', ' ').Trim();
        // Keep diagnostics bounded and free of absolute paths outside the workspace.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"[A-Za-z]:\\[^\s""']+", "[path]");
        if (text.Length > 1024) text = text.Substring(0, 1024);
        return text;
    }
    static string ExpectedRelative(string masterKey)
    {
        return "masters/" + masterKey.Substring(0, 2) + "/" + masterKey + ".png";
    }
    string ExpectedPath(string masterKey)
    {
        return DqixModelResources.LocalPath(root, ExpectedRelative(masterKey).Replace('/', Path.DirectorySeparatorChar));
    }
    static string RelativeFromFull(string rootPath, string fullPath)
    {
        string rootPrefix = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(fullPath);
        if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) return "";
        return full.Substring(rootPrefix.Length).Replace('\\', '/');
    }

    void LoadOrRecoverIndexLocked()
    {
        entries.Clear(); unavailable.Clear(); relativeFiles.Clear(); totalBytes = 0; dirty = false;
        if (File.Exists(indexPath))
        {
            bool valid = false;
            try
            {
                string text = File.ReadAllText(indexPath, Encoding.UTF8);
                IndexDocument document = serializer.Deserialize<IndexDocument>(text);
                if (document != null && document.Kind == "dqix-thumbnail-master-index" && document.SchemaVersion == SchemaVersion &&
                    document.StoreVersion == StoreVersion && document.Entries != null)
                {
                    LoadDocumentLocked(document);
                    valid = true;
                }
            }
            catch (Exception) { valid = false; }
            if (!valid) QuarantineIndexLocked();
        }
        if (entries.Count == 0 && !File.Exists(indexPath)) ReconcileMastersLocked();
        EnforceIndexBoundsLocked();
        if (MaintainLocked()) dirty = true;
    }

    void QuarantineIndexLocked()
    {
        try
        {
            if (!File.Exists(indexPath)) return;
            DqixViewerStartup.NoLinks(indexPath);
            string quarantine = indexPath + ".corrupt-" + Guid.NewGuid().ToString("N");
            File.Move(indexPath, quarantine);
        }
        catch (Exception) { }
    }

    void LoadDocumentLocked(IndexDocument document)
    {
        foreach (MasterEntryRecord record in document.Entries)
        {
            if (record == null || !DqixThumbnailReflection.IsHex(record.MasterKey)) continue;
            string key = record.MasterKey.ToLowerInvariant();
            if (record.Width != MasterWidth || record.Height != MasterHeight) continue;
            string relative = ExpectedRelative(key);
            string file = record.File == null ? relative : record.File.Replace('\\', '/');
            if (!String.Equals(file, relative, StringComparison.OrdinalIgnoreCase)) continue;
            string full;
            try { full = DqixModelResources.LocalPath(root, relative.Replace('/', Path.DirectorySeparatorChar)); }
            catch (Exception) { continue; }
            DqixThumbnailMasterEntry entry = EntryFromRecord(key, full, record);
            DqixThumbnailMasterEntry existing;
            if (entries.TryGetValue(key, out existing))
            {
                if (existing.LastAccessUtc >= entry.LastAccessUtc) continue;
                totalBytes -= existing.Bytes;
            }
            entries[key] = entry;
            relativeFiles[key] = relative;
            totalBytes += entry.Bytes;
        }
        if (document.Unavailable != null)
        {
            foreach (UnavailableRecord record in document.Unavailable)
            {
                if (record == null || !DqixThumbnailReflection.IsHex(record.MasterKey)) continue;
                string key = record.MasterKey.ToLowerInvariant();
                DqixThumbnailUnavailableEntry entry = new DqixThumbnailUnavailableEntry
                {
                    MasterKey = key, Fingerprint = record.Fingerprint ?? "", Reason = record.Reason ?? "",
                    Detail = SanitizeDetail(record.Detail), UpdatedUtc = ParseIso(record.UpdatedUtc)
                };
                DqixThumbnailUnavailableEntry existing;
                if (unavailable.TryGetValue(key, out existing) && existing.UpdatedUtc > entry.UpdatedUtc) continue;
                unavailable[key] = entry;
            }
        }
    }

    DqixThumbnailMasterEntry EntryFromRecord(string key, string fullPath, MasterEntryRecord record)
    {
        ResolvedPoseRecord pose = record.ResolvedPose ?? new ResolvedPoseRecord();
        var storedPose = new DqixThumbnailStoredPose
        {
            PoseKind = pose.PoseKind ?? "", ClipRule = pose.ClipRule ?? "", ClipIndex = pose.ClipIndex, ClipName = pose.ClipName ?? "",
            FrameFraction = pose.FrameFraction, FrameAttempt = pose.FrameAttempt,
            UsedOtherClipFallback = pose.UsedOtherClipFallback, UsedIgnoreAlphaFallback = pose.UsedIgnoreAlphaFallback,
            UsedRestFallback = pose.UsedRestFallback, UsedTurnedYawFallback = pose.UsedTurnedYawFallback
        };
        return new DqixThumbnailMasterEntry
        {
            MasterKey = key, FilePath = fullPath, PngSha256 = DqixThumbnailReflection.Lower(record.PngSha256 ?? ""),
            ContextId = record.ContextId ?? "", SourceSha256 = DqixThumbnailReflection.Lower(record.SourceSha256 ?? ""),
            NativeSha256 = DqixThumbnailReflection.Lower(record.NativeSha256 ?? ""), InventorySha256 = DqixThumbnailReflection.Lower(record.InventorySha256 ?? ""),
            PoseFingerprint = record.PoseFingerprint ?? "", RenderFingerprint = record.RenderFingerprint ?? "",
            Generator = record.Generator ?? "", GeneratorVersion = record.GeneratorVersion ?? "",
            FallbackReason = record.FallbackReason ?? "", FallbackDetail = SanitizeDetail(record.FallbackDetail),
            ResolvedPose = storedPose, Visible = record.Visible, SamplingVersion = record.SamplingVersion,
            FrameEvaluations = record.FrameEvaluations, Width = record.Width, Height = record.Height, Bytes = record.Bytes,
            CreatedUtc = ParseIso(record.CreatedUtc), LastAccessUtc = ParseIso(record.LastAccessUtc)
        };
    }

    void ReconcileMastersLocked()
    {
        if (!Directory.Exists(mastersPath)) return;
        try
        {
            foreach (string shard in Directory.GetDirectories(mastersPath))
            {
                string shardName = Path.GetFileName(shard);
                if (shardName.Length != 2 || !DqixThumbnailReflection.IsHex(shardName + new string('0', 62))) continue;
                DqixViewerStartup.NoLinks(shard);
                foreach (string file in Directory.GetFiles(shard, "*.png"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (!DqixThumbnailReflection.IsHex(name) || !String.Equals(name.Substring(0, 2), shardName, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        DqixViewerStartup.NoLinks(file);
                        FileInfo info = new FileInfo(file);
                        if (info.Length <= 0 || info.Length > MaxMasterPngBytes) continue;
                        byte[] bytes = File.ReadAllBytes(file);
                        using (MemoryStream stream = new MemoryStream(bytes))
                        using (Bitmap image = new Bitmap(stream))
                        {
                            if (image.Width != MasterWidth || image.Height != MasterHeight) continue;
                        }
                        string key = name.ToLowerInvariant();
                        string full = DqixModelResources.LocalPath(root, ExpectedRelative(key).Replace('/', Path.DirectorySeparatorChar));
                        DqixThumbnailMasterEntry existing;
                        if (entries.TryGetValue(key, out existing) && existing.LastAccessUtc >= info.LastAccessTimeUtc) continue;
                        var entry = new DqixThumbnailMasterEntry
                        {
                            MasterKey = key, FilePath = full, PngSha256 = DqixThumbnailReflection.Sha256(bytes),
                            Bytes = info.Length, Width = MasterWidth, Height = MasterHeight,
                            CreatedUtc = info.CreationTimeUtc, LastAccessUtc = info.LastAccessTimeUtc,
                            Generator = "", GeneratorVersion = "", FallbackReason = "", FallbackDetail = "",
                            ResolvedPose = new DqixThumbnailStoredPose(), SamplingVersion = SamplingRuleVersion
                        };
                        if (existing != null) totalBytes -= existing.Bytes;
                        entries[key] = entry;
                        relativeFiles[key] = ExpectedRelative(key);
                        totalBytes += entry.Bytes;
                    }
                    catch (Exception) { }
                }
            }
        }
        catch (Exception) { }
        if (entries.Count > 0)
        {
            dirty = true;
            try { SaveIndexLocked(); } catch (Exception) { }
        }
    }

    void EnforceIndexBoundsLocked()
    {
        if (entries.Count > MaxEntries)
        {
            foreach (var pair in entries.OrderBy(e => e.Value.LastAccessUtc).Take(entries.Count - MaxEntries).Select(e => e.Key).ToList())
            {
                totalBytes -= entries[pair].Bytes;
                entries.Remove(pair); relativeFiles.Remove(pair);
                dirty = true;
            }
        }
        if (unavailable.Count > MaxUnavailable)
        {
            foreach (string key in unavailable.OrderBy(e => e.Value.UpdatedUtc).Take(unavailable.Count - MaxUnavailable).Select(e => e.Key).ToList())
            { unavailable.Remove(key); dirty = true; }
        }
    }

    static ResolvedPoseRecord PoseToRecord(object pose)
    {
        var record = new ResolvedPoseRecord();
        if (pose == null) return record;
        var stored = DqixThumbnailReflection.Unwrap(pose) as DqixThumbnailStoredPose;
        if (stored != null)
        {
            record.PoseKind = stored.PoseKind ?? ""; record.ClipRule = stored.ClipRule ?? ""; record.ClipIndex = stored.ClipIndex;
            record.ClipName = stored.ClipName ?? ""; record.FrameFraction = stored.FrameFraction; record.FrameAttempt = stored.FrameAttempt;
            record.UsedOtherClipFallback = stored.UsedOtherClipFallback; record.UsedIgnoreAlphaFallback = stored.UsedIgnoreAlphaFallback;
            record.UsedRestFallback = stored.UsedRestFallback; record.UsedTurnedYawFallback = stored.UsedTurnedYawFallback;
            return record;
        }
        record.PoseKind = DqixThumbnailReflection.Text(pose, "PoseKind") ?? "";
        record.ClipRule = DqixThumbnailReflection.Text(pose, "ClipRule") ?? "";
        record.ClipIndex = DqixThumbnailReflection.Int(pose, "ClipIndex", -1);
        record.ClipName = DqixThumbnailReflection.Text(pose, "ClipName") ?? "";
        record.FrameFraction = DqixThumbnailReflection.Double(pose, "FrameFraction", -1.0);
        record.FrameAttempt = DqixThumbnailReflection.Int(pose, "FrameAttempt", -1);
        record.UsedOtherClipFallback = DqixThumbnailReflection.Bool(pose, "UsedOtherClipFallback");
        record.UsedIgnoreAlphaFallback = DqixThumbnailReflection.Bool(pose, "UsedIgnoreAlphaFallback");
        record.UsedRestFallback = DqixThumbnailReflection.Bool(pose, "UsedRestFallback");
        record.UsedTurnedYawFallback = DqixThumbnailReflection.Bool(pose, "UsedTurnedYawFallback");
        return record;
    }

    void SaveIndexLocked()
    {
        Directory.CreateDirectory(root);
        DqixViewerStartup.NoLinks(root);
        var document = new IndexDocument();
        foreach (var pair in entries.OrderBy(e => e.Value.LastAccessUtc))
        {
            DqixThumbnailMasterEntry entry = pair.Value;
            string relative;
            if (!relativeFiles.TryGetValue(pair.Key, out relative)) relative = ExpectedRelative(pair.Key);
            document.Entries.Add(new MasterEntryRecord
            {
                MasterKey = pair.Key, File = relative, Width = entry.Width, Height = entry.Height, Bytes = entry.Bytes,
                PngSha256 = entry.PngSha256 ?? "", ContextId = entry.ContextId ?? "", SourceSha256 = entry.SourceSha256 ?? "",
                NativeSha256 = entry.NativeSha256 ?? "", InventorySha256 = entry.InventorySha256 ?? "",
                PoseFingerprint = entry.PoseFingerprint ?? "", RenderFingerprint = entry.RenderFingerprint ?? "",
                Generator = entry.Generator ?? "", GeneratorVersion = entry.GeneratorVersion ?? "",
                FallbackReason = entry.FallbackReason ?? "", FallbackDetail = entry.FallbackDetail ?? "",
                ResolvedPose = PoseToRecord(entry.ResolvedPose), Visible = entry.Visible,
                SamplingVersion = entry.SamplingVersion, FrameEvaluations = entry.FrameEvaluations,
                CreatedUtc = Iso(entry.CreatedUtc), LastAccessUtc = Iso(entry.LastAccessUtc)
            });
        }
        foreach (var pair in unavailable.OrderBy(e => e.Value.UpdatedUtc))
            document.Unavailable.Add(new UnavailableRecord
            {
                MasterKey = pair.Key, Fingerprint = pair.Value.Fingerprint ?? "", Reason = pair.Value.Reason ?? "",
                Detail = pair.Value.Detail ?? "", UpdatedUtc = Iso(pair.Value.UpdatedUtc)
            });
        string json = serializer.Serialize(document);
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(json);
        string pending = indexPath + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(indexPath))
            {
                try { File.Replace(pending, indexPath, null); }
                catch (Exception)
                {
                    DqixViewerStartup.NoLinks(indexPath);
                    File.Delete(indexPath);
                    File.Move(pending, indexPath);
                }
            }
            else File.Move(pending, indexPath);
            dirty = false;
        }
        finally
        {
            try { if (File.Exists(pending)) File.Delete(pending); } catch (Exception) { }
        }
    }

    void ScheduleFlushLocked()
    {
        dirty = true;
        if (disposed || flushScheduled) return;
        try { flushScheduled = true; flushTimer.Change(400, Timeout.Infinite); }
        catch (Exception) { flushScheduled = false; }
    }
    void OnFlushTimer(object state)
    {
        try
        {
            lock (gate)
            {
                flushScheduled = false;
                if (disposed || !dirty) return;
                try { SaveIndexLocked(); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    // Returns true when over-limit entries were evicted. Never evicts an actively pinned key.
    bool MaintainLocked()
    {
        bool changed = false;
        while (entries.Count > MaxEntries || totalBytes > Math.Max(1, byteBudget))
        {
            string victim = null; DateTime oldest = DateTime.MaxValue;
            foreach (var pair in entries)
            {
                if (activePins.Contains(pair.Key)) continue;
                if (pair.Value.LastAccessUtc < oldest) { oldest = pair.Value.LastAccessUtc; victim = pair.Key; }
            }
            if (victim == null) break;
            DqixThumbnailMasterEntry entry = entries[victim];
            entries.Remove(victim);
            totalBytes = Math.Max(0, totalBytes - entry.Bytes);
            relativeFiles.Remove(victim);
            try
            {
                string expected = ExpectedPath(victim);
                if (File.Exists(expected)) { DqixViewerStartup.NoLinks(expected); File.Delete(expected); }
            }
            catch (Exception) { }
            changed = true;
        }
        if (changed) dirty = true;
        return changed;
    }

    public Bitmap ReadMaster(DqixThumbnailMasterEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry == null || !DqixThumbnailReflection.IsHex(entry.MasterKey)) return null;
        string key = entry.MasterKey.ToLowerInvariant();
        string expected = ExpectedPath(key);
        string expectedHash = entry.PngSha256 ?? "";
        long expectedBytes = entry.Bytes;
        byte[] bytes = null;
        bool corrupt = false;
        try
        {
            if (!File.Exists(expected)) corrupt = true;
            else
            {
                DqixViewerStartup.NoLinks(expected);
                FileInfo info = new FileInfo(expected);
                if (info.Length <= 0 || info.Length > MaxMasterPngBytes) corrupt = true;
                else if (expectedBytes > 0 && info.Length != expectedBytes) corrupt = true;
                else
                {
                    bytes = File.ReadAllBytes(expected);
                    if (!DqixThumbnailReflection.IsHex(expectedHash) || !String.Equals(DqixThumbnailReflection.Sha256(bytes), expectedHash, StringComparison.OrdinalIgnoreCase))
                        corrupt = true;
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { corrupt = true; }
        if (!corrupt && bytes != null)
        {
            try
            {
                using (MemoryStream stream = new MemoryStream(bytes))
                using (Bitmap decoded = new Bitmap(stream))
                {
                    if (decoded.Width != MasterWidth || decoded.Height != MasterHeight) corrupt = true;
                    else return DqixThumbnailBitmapTools.CloneArgb(decoded);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { corrupt = true; }
        }
        if (corrupt)
        {
            lock (gate)
            {
                DqixThumbnailMasterEntry current;
                if (entries.TryGetValue(key, out current))
                {
                    RemoveEntryLocked(key);
                    ScheduleFlushLocked();
                }
            }
        }
        return null;
    }

    void RemoveEntryLocked(string key)
    {
        DqixThumbnailMasterEntry existing;
        if (!entries.TryGetValue(key, out existing)) return;
        entries.Remove(key);
        totalBytes = Math.Max(0, totalBytes - existing.Bytes);
        relativeFiles.Remove(key);
        try
        {
            string expected = ExpectedPath(key);
            if (File.Exists(expected)) { DqixViewerStartup.NoLinks(expected); File.Delete(expected); }
        }
        catch (Exception) { }
        dirty = true;
    }

    public void WriteMaster(object masterIdentity, object result, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        DqixThumbnailIdentityData identity = DqixThumbnailIdentityReader.Read(masterIdentity, true);
        if (!identity.IsMaster || identity.Width != MasterWidth || identity.Height != MasterHeight)
            throw new ArgumentException("WriteMaster accepts only a 256x256 IsMaster identity.");
        if (result == null) throw new ArgumentNullException("result");
        if (!DqixThumbnailReflection.Bool(result, "Success")) throw new ArgumentException("WriteMaster accepts only a successful generation result.");
        Bitmap image = DqixThumbnailReflection.Get(result, "Image") as Bitmap;
        if (image == null) throw new ArgumentException("Generation result has no master bitmap.");
        if (image.Width != MasterWidth || image.Height != MasterHeight) throw new ArgumentException("Master bitmap must be 256x256.");
        string generator = DqixThumbnailReflection.Text(result, "Generator") ?? "";
        string generatorVersion = DqixThumbnailReflection.Text(result, "GeneratorVersion") ?? "";
        string fallbackReason = DqixThumbnailReflection.Text(result, "FallbackReason") ?? "";
        string fallbackDetail = SanitizeDetail(DqixThumbnailReflection.Text(result, "FallbackDetail"));
        bool visible = DqixThumbnailReflection.Bool(result, "Visible");
        int frameEvaluations = DqixThumbnailReflection.Int(result, "FrameEvaluations", 0);
        ResolvedPoseRecord pose = PoseToRecord(DqixThumbnailReflection.Get(result, "ResolvedPose"));
        byte[] png;
        using (Bitmap copy = DqixThumbnailBitmapTools.CloneArgb(image))
        using (MemoryStream stream = new MemoryStream())
        {
            copy.Save(stream, ImageFormat.Png);
            png = stream.ToArray();
        }
        if (png.Length <= 0 || png.Length > MaxMasterPngBytes) throw new InvalidDataException("Master PNG size is outside the 2 MiB bound.");
        using (MemoryStream checkStream = new MemoryStream(png))
        using (Bitmap check = new Bitmap(checkStream))
        {
            if (check.Width != MasterWidth || check.Height != MasterHeight) throw new InvalidDataException("Encoded master PNG does not decode as 256x256.");
        }
        string sha = DqixThumbnailReflection.Sha256(png);
        string key = identity.MasterKey;
        string shard = Path.Combine(mastersPath, key.Substring(0, 2));
        string finalPath = ExpectedPath(key);
        string pending = Path.Combine(shard, key + "." + Guid.NewGuid().ToString("N") + ".pending");
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(shard)) { Directory.CreateDirectory(shard); DqixViewerStartup.NoLinks(shard); }
            try
            {
                using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(png, 0, png.Length);
                    stream.Flush(true);
                }
                DqixViewerStartup.NoLinks(pending);
                if (File.Exists(finalPath))
                {
                    try { File.Replace(pending, finalPath, null); }
                    catch (Exception)
                    {
                        DqixViewerStartup.NoLinks(finalPath);
                        File.Delete(finalPath);
                        File.Move(pending, finalPath);
                    }
                }
                else File.Move(pending, finalPath);
            }
            finally
            {
                try { if (File.Exists(pending)) File.Delete(pending); } catch (Exception) { }
            }
            DqixThumbnailMasterEntry existing;
            if (entries.TryGetValue(key, out existing)) totalBytes = Math.Max(0, totalBytes - existing.Bytes);
            DateTime now = DateTime.UtcNow;
            var entry = new DqixThumbnailMasterEntry
            {
                MasterKey = key, FilePath = finalPath, PngSha256 = sha, Width = MasterWidth, Height = MasterHeight,
                Bytes = png.LongLength, ContextId = identity.ContextId ?? "", SourceSha256 = identity.SourceSha256 ?? "",
                NativeSha256 = identity.NativeSha256 ?? "", InventorySha256 = identity.InventorySha256 ?? "",
                PoseFingerprint = identity.PoseFingerprint ?? "", RenderFingerprint = identity.RenderFingerprint ?? "",
                Generator = generator, GeneratorVersion = generatorVersion, FallbackReason = fallbackReason,
                FallbackDetail = fallbackDetail, ResolvedPose = pose, Visible = visible,
                SamplingVersion = SamplingRuleVersion, FrameEvaluations = frameEvaluations,
                CreatedUtc = now, LastAccessUtc = now
            };
            entries[key] = entry;
            relativeFiles[key] = ExpectedRelative(key);
            totalBytes += entry.Bytes;
            unavailable.Remove(key);
            MaintainLocked();
            ScheduleFlushLocked();
        }
    }

    public void MarkUnavailable(object masterIdentity, string fingerprint, string reason, string detail)
    {
        DqixThumbnailIdentityData identity = DqixThumbnailIdentityReader.Read(masterIdentity, false);
        string print = String.IsNullOrEmpty(fingerprint) ? identity.Fingerprint : fingerprint;
        string text = String.IsNullOrEmpty(reason) ? "Unavailable" : reason;
        string bounded = SanitizeDetail(detail);
        lock (gate)
        {
            var record = new DqixThumbnailUnavailableEntry
            {
                MasterKey = identity.MasterKey, Fingerprint = print ?? "", Reason = text, Detail = bounded, UpdatedUtc = DateTime.UtcNow
            };
            unavailable[identity.MasterKey] = record;
            if (unavailable.Count > MaxUnavailable)
            {
                foreach (string key in unavailable.OrderBy(e => e.Value.UpdatedUtc).Take(unavailable.Count - MaxUnavailable).Select(e => e.Key).ToList())
                    unavailable.Remove(key);
            }
            ScheduleFlushLocked();
        }
    }

    public void ClearUnavailable(string masterKey)
    {
        if (!DqixThumbnailReflection.IsHex(masterKey)) return;
        lock (gate)
        {
            if (unavailable.Remove(masterKey.ToLowerInvariant())) ScheduleFlushLocked();
        }
    }

    public void Touch(string masterKey)
    {
        if (!DqixThumbnailReflection.IsHex(masterKey)) return;
        lock (gate)
        {
            DqixThumbnailMasterEntry entry;
            if (entries.TryGetValue(masterKey, out entry))
            {
                entry.LastAccessUtc = DateTime.UtcNow;
                dirty = true;
            }
        }
    }

    public void Maintain()
    {
        lock (gate)
        {
            if (MaintainLocked()) ScheduleFlushLocked();
        }
    }

    public void Remove(string masterKey)
    {
        if (!DqixThumbnailReflection.IsHex(masterKey)) return;
        lock (gate)
        {
            if (entries.ContainsKey(masterKey)) ScheduleFlushLocked();
            RemoveEntryLocked(masterKey);
        }
    }

    internal void PinMaster(string masterKey) { if (!String.IsNullOrEmpty(masterKey)) lock (gate) activePins.Add(masterKey.ToLowerInvariant()); }
    internal void UnpinMaster(string masterKey) { if (!String.IsNullOrEmpty(masterKey)) lock (gate) activePins.Remove(masterKey.ToLowerInvariant()); }

    public void Flush()
    {
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException("DqixThumbnailMasterStore");
            if (dirty || !File.Exists(indexPath)) SaveIndexLocked();
        }
    }

    public void ReloadFromDisk()
    {
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException("DqixThumbnailMasterStore");
            LoadOrRecoverIndexLocked();
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            try { if (dirty) SaveIndexLocked(); }
            catch (Exception) { }
            disposed = true;
            try { if (flushTimer != null) { flushTimer.Dispose(); flushTimer = null; } } catch (Exception) { }
        }
    }
}
