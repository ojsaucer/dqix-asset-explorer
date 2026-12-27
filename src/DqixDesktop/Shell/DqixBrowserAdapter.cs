using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// M2 shared browsing contract (DQIX-UI-CONSISTENCY-ROM-ONLY-PLAN sections 2-3).
// Small shared services/adapters only: no UI rewrite, no WPF/UI-thread dependency,
// Windows PowerShell 5.1 / .NET Framework Add-Type compatible (C# 5 surface only).
// A preview click or export never changes texture-basket / font-pick state; these
// types carry no selection side effects.

// Per-item capabilities, determined per selected item/context, not just by tab.
// Native export and rendered-preview export are separate actions.
[Flags]
public enum DqixBrowserCapability
{
    None = 0,
    StillImage = 1,
    TimedPreview = 2,
    InterpolatedSampling = 4,
    NativeExport = 8,
    MetadataOnly = 16
}

// Standardized browsing states with actionable reasons (section 2 rule 6).
public enum DqixBrowserItemState
{
    Loading = 0,
    Ready = 1,
    PreviewOnly = 2,
    MetadataOnly = 3,
    Unavailable = 4
}

// Stable source/context identity plus display and capability data for one row/tile.
public sealed class DqixBrowserItemDescriptor
{
    public string Identity = "";
    public string Label = "";
    public string Subtitle = "";
    public string Detail = "";
    public string UnavailableReason;
    public DqixBrowserItemState State = DqixBrowserItemState.Loading;
    public DqixBrowserCapability Capabilities = DqixBrowserCapability.None;
    // Explicitly untextured (verified geometry, no verified texture) is distinct
    // from Unavailable (no preview at all) and from Loading. Never substituted
    // with an unrelated fallback image.
    public bool ExplicitlyUntextured;
    // Additive diagnostic capability; existing state/capability flags remain the
    // presentation contract and are not replaced by this evidence record.
    // Kept object-typed so legacy Add-Type consumers that compile only the
    // browser shell remain source-compatible; runtime viewers attach a
    // DqixAssetCapability instance here.
    public object AssetCapability;
}

// Minimal adapter every section exposes so list and grid stay in parity.
public interface IDqixBrowserAdapter
{
    int Count { get; }
    DqixBrowserItemDescriptor Describe(int index);
    // Returns a display-only bitmap, or null when Loading/Unavailable.
    // Implementations must validate source/context before returning a cached bitmap.
    Bitmap RenderThumbnail(int index, int maxWidth, int maxHeight, CancellationToken token);
    string CapabilitySummary(int index);
}

// Per-section inspection state preserved across list/grid toggles and tab
// switches (selection, query, filters, sort, page/scroll, loaded preview).
public sealed class DqixBrowserState
{
    public string SelectedIdentity = "";
    public string LoadedPreviewIdentity = "";
    public string Query = "";
    public string Filter = "";
    public string Sort = "";
    public int Page;
    public int ScrollIndex = -1;
    public int SelectedIndex = -1;
    public DqixBrowserState Clone()
    {
        return new DqixBrowserState
        {
            SelectedIdentity = SelectedIdentity, LoadedPreviewIdentity = LoadedPreviewIdentity,
            Query = Query, Filter = Filter, Sort = Sort, Page = Page,
            ScrollIndex = ScrollIndex, SelectedIndex = SelectedIndex
        };
    }
}

// Global display preferences kept separate from per-section inspection state.
// Stored in its own file next to the existing viewer-preferences directory so the
// existing Dark-only schema is never broken; old files migrate by defaulting new
// fields (theme/layout/background/playback) without touching the old file.
public sealed class DqixBrowserDisplayPreferences
{
    public const int SchemaVersionNumber = 2;
    public bool Dark;
    public bool GridLayout;
    public int PreviewBackground;
    public bool SmoothMotion = true;
    public double PlaybackMultiplier = 1.0;
    public string LastError;
    public static DqixBrowserDisplayPreferences Load(string directory, bool darkDefault)
    {
        DqixBrowserDisplayPreferences value = new DqixBrowserDisplayPreferences();
        value.Dark = darkDefault;
        try
        {
            if (String.IsNullOrEmpty(directory)) return value;
            string path = Path.Combine(directory, "browser-display.json");
            if (!File.Exists(path)) return value;
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0 || bytes.Length > 65536) throw new InvalidDataException("Browser display preferences are empty or overlong.");
            string text = Encoding.UTF8.GetString(bytes);
            Dictionary<string, object> obj = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (obj == null) throw new InvalidDataException("Invalid browser display preferences.");
            object schema;
            if (obj.TryGetValue("SchemaVersion", out schema) && schema is int && (int)schema == SchemaVersionNumber)
            {
                object dark;
                if (obj.TryGetValue("DarkMode", out dark) && dark is bool) value.Dark = (bool)dark;
                object grid;
                if (obj.TryGetValue("GridLayout", out grid) && grid is bool) value.GridLayout = (bool)grid;
                object background;
                if (obj.TryGetValue("PreviewBackground", out background) && background is int) value.PreviewBackground = Math.Max(0, Math.Min(3, (int)background));
                object smooth;
                if (obj.TryGetValue("SmoothMotion", out smooth) && smooth is bool) value.SmoothMotion = (bool)smooth;
                object rate;
                if (obj.TryGetValue("PlaybackMultiplier", out rate) && (rate is double || rate is int || rate is decimal))
                {
                    double parsed = Convert.ToDouble(rate, CultureInfo.InvariantCulture);
                    if (!Double.IsNaN(parsed) && !Double.IsInfinity(parsed) && parsed >= 0.25 && parsed <= 4.0) value.PlaybackMultiplier = parsed;
                }
            }
        }
        catch (Exception error) { value.LastError = error.Message; }
        return value;
    }
    public void Save(string directory)
    {
        if (String.IsNullOrEmpty(directory)) throw new ArgumentException("Preferences directory is empty.", "directory");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "browser-display.json");
        string text = "{\"SchemaVersion\":2,\"DarkMode\":" + (Dark ? "true" : "false") +
            ",\"GridLayout\":" + (GridLayout ? "true" : "false") +
            ",\"PreviewBackground\":" + PreviewBackground.ToString(CultureInfo.InvariantCulture) +
            ",\"SmoothMotion\":" + (SmoothMotion ? "true" : "false") +
            ",\"PlaybackMultiplier\":" + PlaybackMultiplier.ToString("R", CultureInfo.InvariantCulture) + "}";
        string pending = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            File.WriteAllText(pending, text, new UTF8Encoding(false, true));
            if (File.Exists(path)) File.Replace(pending, path, null);
            else File.Move(pending, path);
            LastError = null;
        }
        finally { if (File.Exists(pending)) File.Delete(pending); }
    }
}

// Versioned ROM-scoped thumbnail cache keys (section 3). Keys include exact
// model/material/palette dependencies, converter/parser/renderer versions,
// camera recipe and output dimensions. Successful renders and availability
// failures are stored separately; failures are retried when dependency
// fingerprints change. A cache hit never bypasses source/context validation.
public static class DqixModelThumbnailRecipe
{
    public const string Version = "dqix-model-thumb-1";
    public const int ThumbWidth = 112;
    public const int ThumbHeight = 102;
    public const int ListWidth = 44;
    public const int ListHeight = 44;
    // Fixed neutral recipe: first animation clip at its good frame (rest pose only when the model
    // has no clip), neutral lighting/background, fitted canonical camera (yaw 0.5 / pitch 0.15 /
    // FOV 45), fixed aspect, bounded size.
    public const double CanonicalYaw = 0.5;
    public const double CanonicalPitch = 0.15;
    // Turned yaw tried only when the canonical view of a model renders no pixels (edge-on shape).
    public const double TurnedYaw = 0.0;
    public const int NeutralR = 28, NeutralG = 32, NeutralB = 42;
    // cacheKey carries the caller-visible dependency fingerprint that is not part of the
    // geometry identity itself (inventory SHA plus the resolved texture fingerprint when the
    // caller has loaded the parts; empty when the parts are not yet known). Production
    // callers additionally keep a failure sentinel per key so availability failures are
    // cached separately from renders and retried only when the fingerprint changes.
    public static string Fingerprint(string contextId, string sourceSha, string nativeSha, string cacheKey,
        string converterSha, string geometryVersion, string rendererVersion, int width, int height)
    {
        return Version + "\n" + rendererVersion + "\n" + geometryVersion + "\n" + converterSha + "\n" +
            contextId + "\n" + (sourceSha ?? "").ToLowerInvariant() + "\n" + (nativeSha ?? "").ToLowerInvariant() + "\n" +
            (cacheKey ?? "") + "\n" + width + "x" + height + "\n" + CanonicalYaw.ToString("R", CultureInfo.InvariantCulture) +
            "/" + CanonicalPitch.ToString("R", CultureInfo.InvariantCulture) + "/" + TurnedYaw.ToString("R", CultureInfo.InvariantCulture);
    }
    public static string Key(string contextId, string sourceSha, string nativeSha, string cacheKey,
        string converterSha, string geometryVersion, string rendererVersion, int width, int height)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Fingerprint(contextId, sourceSha, nativeSha,
                cacheKey, converterSha, geometryVersion, rendererVersion, width, height)));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }
}

// Disposable derivative store on disk under the ROM-scoped model cache, with
// bounded memory/disk use and eviction. Corrupt/stale entries rebuild safely.
public sealed class DqixModelThumbnailCache
{
    private readonly string directory;
    private readonly object gate = new object();
    private readonly Dictionary<string, Bitmap> memory = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
    private readonly Queue<string> order = new Queue<string>();
    private const int MaxMemoryEntries = 256;
    private const long MaxDiskBytes = 64 * 1024 * 1024;
    public DqixModelThumbnailCache(string modelCacheDirectory)
    {
        directory = Path.Combine(modelCacheDirectory ?? "", "thumbnails-v1");
    }
    public string Directory { get { return directory; } }
    public Bitmap GetMemory(string key)
    {
        lock (gate) { Bitmap value; return memory.TryGetValue(key, out value) ? value : null; }
    }
    // Workers must copy under the same gate as eviction/clear, not retain a borrowed image.
    public Bitmap CopyMemory(string key)
    {
        lock (gate) { Bitmap value; return memory.TryGetValue(key, out value) ? new Bitmap(value) : null; }
    }
    public void PutMemory(string key, Bitmap image)
    {
        if (String.IsNullOrEmpty(key) || image == null) return;
        lock (gate)
        {
            Bitmap existing;
            if (memory.TryGetValue(key, out existing)) { if (!Object.ReferenceEquals(existing, image)) image.Dispose(); return; }
            memory.Add(key, image); order.Enqueue(key);
            while (memory.Count > MaxMemoryEntries && order.Count > 0)
            {
                string oldest = order.Dequeue();
                Bitmap drop;
                if (memory.TryGetValue(oldest, out drop)) { memory.Remove(oldest); try { drop.Dispose(); } catch (ObjectDisposedException) { } }
            }
        }
    }
    public void ClearMemory()
    {
        lock (gate)
        {
            foreach (Bitmap image in memory.Values) try { image.Dispose(); } catch (ObjectDisposedException) { }
            memory.Clear(); order.Clear();
        }
    }
    public string DiskPath(string key)
    {
        if (String.IsNullOrEmpty(key) || key.Length != 64) return null;
        foreach (char c in key) if (!Uri.IsHexDigit(c)) return null;
        return Path.Combine(directory, key + ".png");
    }
    // Returns a fresh Bitmap copy when the file validates; corrupt/stale files
    // are deleted and reported as a miss so the caller rebuilds.
    public Bitmap ReadDisk(string key)
    {
        string path = DiskPath(key);
        if (path == null) return null;
        try
        {
            if (!File.Exists(path)) return null;
            FileInfo info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > 1048576) { try { File.Delete(path); } catch (IOException) { } return null; }
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Bitmap source = new Bitmap(stream))
                {
                    if (source.Width <= 0 || source.Height <= 0 || source.Width > 512 || source.Height > 512) { try { File.Delete(path); } catch (IOException) { } return null; }
                    return new Bitmap(source);
                }
            }
            catch (IOException) { return null; }
            catch (Exception) { try { File.Delete(path); } catch (IOException) { } return null; }
        }
        catch (Exception) { return null; }
    }
    public void WriteDisk(string key, Bitmap image)
    {
        string path = DiskPath(key);
        if (path == null || image == null) return;
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            EvictDisk();
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".pending";
            image.Save(pending, ImageFormat.Png);
            if (File.Exists(path)) File.Delete(path);
            File.Move(pending, path);
        }
        catch (Exception error) { Trace.TraceError("Model thumbnail cache write " + key + ": " + error.Message); }
    }
    // Availability failures are cached separately from renders: a sentinel file holds the
    // dependency fingerprint of the failed attempt. A later attempt with the same fingerprint
    // is still failed (no retry storm); a changed fingerprint retries. A cache hit never
    // bypasses source/context validation; the caller revalidates before serving either kind.
    public string FailurePath(string key)
    {
        if (String.IsNullOrEmpty(key) || key.Length != 64) return null;
        foreach (char c in key) if (!Uri.IsHexDigit(c)) return null;
        return Path.Combine(directory, key + ".unavailable");
    }
    public bool IsFailed(string key, string fingerprint)
    {
        string path = FailurePath(key);
        if (path == null) return false;
        try
        {
            if (!File.Exists(path)) return false;
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 4096) { try { File.Delete(path); } catch (IOException) { } return false; }
            return String.Equals(text, fingerprint ?? "", StringComparison.Ordinal);
        }
        catch (Exception) { return false; }
    }
    public void MarkFailed(string key, string fingerprint)
    {
        string path = FailurePath(key);
        if (path == null) return;
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".pending";
            File.WriteAllText(pending, fingerprint ?? "", new UTF8Encoding(false, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(pending, path);
        }
        catch (Exception error) { Trace.TraceError("Model thumbnail failure cache write " + key + ": " + error.Message); }
    }
    public void ClearFailure(string key)
    {
        string path = FailurePath(key);
        if (path == null) return;
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
    }
    private void EvictDisk()
    {
        try
        {
            if (!System.IO.Directory.Exists(directory)) return;
            FileInfo[] files = new DirectoryInfo(directory).GetFiles("*.png");
            long total = 0;
            foreach (FileInfo file in files) total += file.Length;
            if (total <= MaxDiskBytes) return;
            Array.Sort(files, delegate(FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
            foreach (FileInfo file in files)
            {
                if (total <= MaxDiskBytes) break;
                try { total -= file.Length; file.Delete(); }
                catch (IOException) { }
            }
        }
        catch (Exception error) { Trace.TraceError("Model thumbnail cache eviction: " + error.Message); }
    }
    public long DiskBytes()
    {
        try
        {
            if (!System.IO.Directory.Exists(directory)) return 0;
            long total = 0;
            foreach (FileInfo file in new DirectoryInfo(directory).GetFiles("*.png")) total += file.Length;
            return total;
        }
        catch (Exception) { return 0; }
    }
}

// Cold/warm latency, UI heartbeat and memory/cache size recorder used to set
// budgets on a representative large result set before enforcing them.
public sealed class DqixBrowserMetrics
{
    private readonly object gate = new object();
    private readonly List<double> coldMs = new List<double>();
    private readonly List<double> warmMs = new List<double>();
    private double lastHeartbeatMs;
    public void RecordCold(double milliseconds) { lock (gate) coldMs.Add(milliseconds); }
    public void RecordWarm(double milliseconds) { lock (gate) warmMs.Add(milliseconds); }
    public void RecordHeartbeat(double milliseconds) { lock (gate) lastHeartbeatMs = milliseconds; }
    public string Summarize(long cacheBytes)
    {
        double cold, warm, beat;
        int coldCount, warmCount;
        lock (gate)
        {
            coldCount = coldMs.Count; warmCount = warmMs.Count; beat = lastHeartbeatMs;
            cold = Percentile(coldMs, 50); warm = Percentile(warmMs, 50);
        }
        long memory = GC.GetTotalMemory(false);
        return String.Format(CultureInfo.InvariantCulture,
            "thumbnails: cold p50 {0:0.#} ms over {1}, warm p50 {2:0.#} ms over {3}, heartbeat {4:0.#} ms, managed {5:0.#} MB, disk {6:0.#} MB",
            cold, coldCount, warm, warmCount, beat, memory / 1048576.0, cacheBytes / 1048576.0);
    }
    private static double Percentile(List<double> values, double percentile)
    {
        if (values.Count == 0) return 0;
        List<double> sorted = new List<double>(values);
        sorted.Sort();
        int rank = Math.Max(0, Math.Min(sorted.Count - 1, (int)Math.Round((percentile / 100.0) * (sorted.Count - 1))));
        return sorted[rank];
    }
}
