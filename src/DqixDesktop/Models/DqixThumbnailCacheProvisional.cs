using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

// TEMPORARY CONTRACT BRIDGE (Agent 3 Phase 4 branch).
//
// Agent 2 owns src/DqixDesktop/Models/DqixThumbnailMasterStore.cs and
// src/DqixDesktop/Models/DqixThumbnailCache.cs. Neither file exists at the Phase 4 start
// point (release/v1.0-integration 92ac862). This file implements the exact shared
// signatures from docs/workbench/thumbnail-shared-interfaces-2026-12-27.md sections 4 and 7
// so the scheduler and the model browser cutover compile and can be tested against the
// contract. Delete this file when Agent 2 lands the owned files.

// Display derivative of one canonical 256x256 master. Produces a fresh display-sized
// Bitmap (exact requested box, aspect preserved by scaling the square master) with no
// generator call. The shared DqixThumbnailImage in DqixTextureViewer.cs is a generic
// thumbnail helper and is left untouched.
public static class DqixThumbnailDerivative
{
    public static readonly Color MasterBackground = Color.FromArgb(255, 28, 32, 42);

    public static Bitmap FitExact(Bitmap source, int width, int height)
    {
        if (source == null) return null;
        width = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, width));
        height = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, height));
        Bitmap target = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(target))
        {
            graphics.Clear(MasterBackground);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = width < source.Width ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.None;
            using (ImageAttributes attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
        }
        return target;
    }
}

public sealed class DqixThumbnailMasterEntry
{
    public string MasterKey, FilePath, PngSha256;
    public string ContextId, SourceSha256, NativeSha256, InventorySha256;
    public string PoseFingerprint, RenderFingerprint;
    public string Generator, GeneratorVersion;
    public DqixThumbnailFallbackReason FallbackReason;
    public string FallbackDetail;
    public DqixThumbnailResolvedPose ResolvedPose;
    public bool Visible;
    public int Width, Height;
    public long Bytes;
    public DateTime CreatedUtc, LastAccessUtc;
}

public sealed class DqixThumbnailUnavailableEntry
{
    public string MasterKey, Fingerprint, Reason, Detail;
    public DateTime UpdatedUtc;
}

public sealed class DqixThumbnailMasterStore : IDisposable
{
    public const int MaxEntries = 20000;
    public const long MaxBytes = 512L * 1024L * 1024L;
    public const int MaxPngBytes = 2 * 1024 * 1024;
    public const int MaxUnavailable = 512;

    readonly object gate = new object();
    readonly object flushGate = new object();
    readonly string workspace;
    readonly string root;
    readonly string indexPath;
    readonly string mastersRoot;
    readonly Dictionary<string, DqixThumbnailMasterEntry> entries = new Dictionary<string, DqixThumbnailMasterEntry>(StringComparer.Ordinal);
    readonly Dictionary<string, DqixThumbnailUnavailableEntry> unavailable = new Dictionary<string, DqixThumbnailUnavailableEntry>(StringComparer.Ordinal);
    readonly HashSet<string> writing = new HashSet<string>(StringComparer.Ordinal);
    readonly Timer flushTimer;
    bool dirty, disposed;
    int writesSinceMaintain;

    public DqixThumbnailMasterStore(string workspace)
    {
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("workspace");
        this.workspace = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        this.root = Path.Combine(Path.Combine(Path.Combine(this.workspace, "VIEWER_USER_DATA"), "thumbnail-master-v1"));
        this.indexPath = Path.Combine(root, "index-v1.json");
        this.mastersRoot = Path.Combine(root, "masters");
        EnsureDirectory(root);
        EnsureDirectory(mastersRoot);
        LoadIndexOrRebuild();
        flushTimer = new Timer(delegate { try { if (dirty) Flush(); } catch (Exception) { } }, null, Timeout.Infinite, Timeout.Infinite);
        Maintain();
    }

    public DqixThumbnailMasterStore(string workspace, string explicitRoot)
        : this(workspace, explicitRoot, true)
    {
    }

    DqixThumbnailMasterStore(string workspace, string explicitRoot, bool validate)
    {
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("workspace");
        this.workspace = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string candidate = Path.GetFullPath(explicitRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!IsInside(this.workspace, candidate)) throw new InvalidOperationException("The thumbnail master store root must stay inside the prepared workspace.");
        this.root = candidate;
        this.indexPath = Path.Combine(root, "index-v1.json");
        this.mastersRoot = Path.Combine(root, "masters");
        EnsureDirectory(root);
        EnsureDirectory(mastersRoot);
        LoadIndexOrRebuild();
        flushTimer = new Timer(delegate { try { if (dirty) Flush(); } catch (Exception) { } }, null, Timeout.Infinite, Timeout.Infinite);
        Maintain();
    }

    static bool IsInside(string parent, string child)
    {
        string prefix = parent.EndsWith(Path.DirectorySeparatorChar.ToString()) ? parent : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static string ProductionRoot(string workspace)
    {
        return Path.Combine(Path.GetFullPath(workspace), "VIEWER_USER_DATA", "thumbnail-master-v1");
    }

    public string Root { get { return root; } }
    public string IndexPath { get { return indexPath; } }
    public int EntryCount { get { lock (gate) return entries.Count; } }
    public long TotalBytes { get { lock (gate) { long total = 0; foreach (DqixThumbnailMasterEntry entry in entries.Values) total += entry.Bytes; return total; } } }

    static void EnsureDirectory(string path)
    {
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
    }

    void LoadIndexOrRebuild()
    {
        bool loaded = false;
        if (File.Exists(indexPath))
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = Int32.MaxValue;
                Dictionary<string, object> document = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(indexPath));
                if (document != null && String.Equals(Text(document, "StoreVersion"), DqixThumbnailContract.MasterStoreVersion, StringComparison.Ordinal) &&
                    Convert.ToInt32(document["SchemaVersion"], CultureInfo.InvariantCulture) == 1 &&
                    entries != null)
                {
                    loaded = true;
                    entries.Clear();
                    unavailable.Clear();
                    object rawEntries;
                    System.Collections.IEnumerable entryItems = null;
                    if (document.TryGetValue("Entries", out rawEntries)) entryItems = rawEntries as System.Collections.IEnumerable;
                    if (entryItems != null && !(rawEntries is string))
                    {
                        foreach (object item in entryItems)
                        {
                            Dictionary<string, object> map = item as Dictionary<string, object>;
                            if (map == null) continue;
                            DqixThumbnailMasterEntry entry = ReadEntry(map);
                            if (entry == null) continue;
                            DqixThumbnailMasterEntry existing;
                            if (entries.TryGetValue(entry.MasterKey, out existing) && existing.CreatedUtc > entry.CreatedUtc) continue;
                            entries[entry.MasterKey] = entry;
                        }
                    }
                    object rawUnavailable;
                    System.Collections.IEnumerable unavailableItems = null;
                    if (document.TryGetValue("Unavailable", out rawUnavailable)) unavailableItems = rawUnavailable as System.Collections.IEnumerable;
                    if (unavailableItems != null && !(rawUnavailable is string))
                    {
                        foreach (object item in unavailableItems)
                        {
                            Dictionary<string, object> map = item as Dictionary<string, object>;
                            if (map == null) continue;
                            DqixThumbnailUnavailableEntry entry = new DqixThumbnailUnavailableEntry();
                            entry.MasterKey = Text(map, "MasterKey");
                            entry.Fingerprint = Text(map, "Fingerprint");
                            entry.Reason = Text(map, "Reason");
                            entry.Detail = Text(map, "Detail");
                            entry.UpdatedUtc = ParseUtc(Text(map, "UpdatedUtc"));
                            if (IsHexKey(entry.MasterKey)) unavailable[entry.MasterKey] = entry;
                        }
                    }
                }
            }
            catch (Exception) { loaded = false; }
            if (!loaded)
            {
                try
                {
                    string quarantine = indexPath + ".corrupt-" + Guid.NewGuid().ToString("N");
                    File.Move(indexPath, quarantine);
                }
                catch (Exception) { }
            }
        }
        if (!loaded)
        {
            // First construction or corrupt index: one reconciliation scan of masters\.
            entries.Clear();
            unavailable.Clear();
            try
            {
                if (Directory.Exists(mastersRoot))
                {
                    foreach (string shard in Directory.GetDirectories(mastersRoot))
                    {
                        foreach (string file in Directory.GetFiles(shard, "*.png"))
                        {
                            string masterKey = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                            if (!IsHexKey(masterKey)) continue;
                            try
                            {
                                byte[] bytes = File.ReadAllBytes(file);
                                if (bytes.Length <= 0 || bytes.Length > MaxPngBytes) continue;
                                using (MemoryStream stream = new MemoryStream(bytes))
                                using (Bitmap check = new Bitmap(stream))
                                {
                                    if (check.Width != DqixThumbnailContract.MasterWidth || check.Height != DqixThumbnailContract.MasterHeight) continue;
                                }
                                DqixThumbnailMasterEntry entry = new DqixThumbnailMasterEntry();
                                entry.MasterKey = masterKey;
                                entry.FilePath = file;
                                entry.PngSha256 = Sha256Hex(bytes);
                                entry.Width = DqixThumbnailContract.MasterWidth;
                                entry.Height = DqixThumbnailContract.MasterHeight;
                                entry.Bytes = bytes.Length;
                                entry.Visible = true;
                                entry.Generator = "";
                                entry.GeneratorVersion = "";
                                entry.ResolvedPose = new DqixThumbnailResolvedPose();
                                entry.CreatedUtc = File.GetCreationTimeUtc(file);
                                entry.LastAccessUtc = File.GetLastWriteTimeUtc(file);
                                entries[masterKey] = entry;
                            }
                            catch (Exception) { }
                        }
                    }
                }
            }
            catch (Exception) { }
            dirty = true;
        }
        Maintain();
    }

    static string Text(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) return "";
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    static long Long(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) return 0;
        try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
    }

    static int Int(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) return 0;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
    }

    static bool Bool(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) return false;
        try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); } catch (Exception) { return false; }
    }

    DqixThumbnailMasterEntry ReadEntry(Dictionary<string, object> map)
    {
        DqixThumbnailMasterEntry entry = new DqixThumbnailMasterEntry();
        entry.MasterKey = Text(map, "MasterKey").ToLowerInvariant();
        entry.FilePath = Text(map, "File").Replace('/', Path.DirectorySeparatorChar);
        entry.Width = Int(map, "Width");
        entry.Height = Int(map, "Height");
        entry.Bytes = Long(map, "Bytes");
        entry.PngSha256 = Text(map, "PngSha256");
        entry.ContextId = Text(map, "ContextId");
        entry.SourceSha256 = Text(map, "SourceSha256");
        entry.NativeSha256 = Text(map, "NativeSha256");
        entry.InventorySha256 = Text(map, "InventorySha256");
        entry.PoseFingerprint = Text(map, "PoseFingerprint");
        entry.RenderFingerprint = Text(map, "RenderFingerprint");
        entry.Generator = Text(map, "Generator");
        entry.GeneratorVersion = Text(map, "GeneratorVersion");
        DqixThumbnailFallbackReason fallback = DqixThumbnailFallbackReason.None;
        try { fallback = (DqixThumbnailFallbackReason)Enum.Parse(typeof(DqixThumbnailFallbackReason), Text(map, "FallbackReason")); }
        catch (Exception) { fallback = DqixThumbnailFallbackReason.None; }
        entry.FallbackReason = fallback;
        entry.FallbackDetail = Text(map, "FallbackDetail");
        entry.Visible = Bool(map, "Visible");
        entry.CreatedUtc = ParseUtc(Text(map, "CreatedUtc"));
        entry.LastAccessUtc = ParseUtc(Text(map, "LastAccessUtc"));
        entry.ResolvedPose = new DqixThumbnailResolvedPose();
        object rawPose;
        if (map.TryGetValue("ResolvedPose", out rawPose))
        {
            Dictionary<string, object> pose = rawPose as Dictionary<string, object>;
            if (pose != null)
            {
                entry.ResolvedPose.PoseKind = Text(pose, "PoseKind");
                entry.ResolvedPose.ClipRule = Text(pose, "ClipRule");
                entry.ResolvedPose.ClipIndex = Int(pose, "ClipIndex");
                entry.ResolvedPose.ClipName = Text(pose, "ClipName");
                entry.ResolvedPose.FrameFraction = Double(pose, "FrameFraction");
                entry.ResolvedPose.FrameAttempt = Int(pose, "FrameAttempt");
                entry.ResolvedPose.UsedOtherClipFallback = Bool(pose, "UsedOtherClipFallback");
                entry.ResolvedPose.UsedIgnoreAlphaFallback = Bool(pose, "UsedIgnoreAlphaFallback");
                entry.ResolvedPose.UsedRestFallback = Bool(pose, "UsedRestFallback");
                entry.ResolvedPose.UsedTurnedYawFallback = Bool(pose, "UsedTurnedYawFallback");
            }
        }
        if (!IsHexKey(entry.MasterKey)) return null;
        if (entry.Width != DqixThumbnailContract.MasterWidth || entry.Height != DqixThumbnailContract.MasterHeight) return null;
        if (String.IsNullOrEmpty(entry.FilePath)) entry.FilePath = RelativeMasterFile(entry.MasterKey);
        string combined = Path.IsPathRooted(entry.FilePath) ? entry.FilePath : Path.Combine(root, entry.FilePath);
        string full = Path.GetFullPath(combined);
        if (!IsInside(mastersRoot, full)) return null;
        entry.FilePath = full;
        return entry;
    }

    static double Double(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || value == null) return 0;
        try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
    }

    static string RelativeMasterFile(string masterKey)
    {
        return "masters/" + masterKey.Substring(0, 2) + "/" + masterKey + ".png";
    }

    static bool IsHexKey(string key)
    {
        if (String.IsNullOrEmpty(key) || key.Length != 64) return false;
        foreach (char c in key) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        return true;
    }

    static string FormatUtc(DateTime value)
    {
        return value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    static DateTime ParseUtc(string text)
    {
        DateTime value;
        if (!String.IsNullOrEmpty(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value)) return value;
        return DateTime.UtcNow;
    }

    static string Sha256Hex(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }

    public bool TryGetEntry(string masterKey, out DqixThumbnailMasterEntry entry)
    {
        entry = null;
        if (!IsHexKey(masterKey)) return false;
        lock (gate)
        {
            if (!entries.TryGetValue(masterKey, out entry)) return false;
            return true;
        }
    }

    public Bitmap ReadMaster(DqixThumbnailMasterEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry == null || !IsHexKey(entry.MasterKey)) return null;
        string path;
        string expectedSha;
        lock (gate)
        {
            DqixThumbnailMasterEntry current;
            if (!entries.TryGetValue(entry.MasterKey, out current)) return null;
            path = current.FilePath;
            expectedSha = current.PngSha256 ?? "";
        }
        try
        {
            string full = Path.GetFullPath(path);
            if (!IsInside(mastersRoot, full) || !File.Exists(full)) { RemoveStale(entry.MasterKey); return null; }
            FileInfo info = new FileInfo(full);
            if (info.Length <= 0 || info.Length > MaxPngBytes) { RemoveStale(entry.MasterKey); return null; }
            byte[] bytes = File.ReadAllBytes(full);
            token.ThrowIfCancellationRequested();
            if (expectedSha.Length == 64 && !String.Equals(Sha256Hex(bytes), expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                RemoveStale(entry.MasterKey);
                return null;
            }
            using (MemoryStream stream = new MemoryStream(bytes))
            using (Bitmap decoded = new Bitmap(stream))
            {
                if (decoded.Width != DqixThumbnailContract.MasterWidth || decoded.Height != DqixThumbnailContract.MasterHeight)
                {
                    RemoveStale(entry.MasterKey);
                    return null;
                }
                return new Bitmap(decoded);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { RemoveStale(entry.MasterKey); return null; }
    }

    void RemoveStale(string masterKey)
    {
        Remove(masterKey);
    }

    public void WriteMaster(DqixThumbnailIdentity masterIdentity, DqixThumbnailGenerateResult result, CancellationToken token)
    {
        if (masterIdentity == null) throw new ArgumentNullException("masterIdentity");
        if (result == null) throw new ArgumentNullException("result");
        if (!masterIdentity.IsMaster) throw new InvalidOperationException("Only a 256x256 master identity can write a thumbnail master.");
        if (!result.Success || result.Image == null) throw new InvalidOperationException("A thumbnail master write needs a successful generation result with an image.");
        token.ThrowIfCancellationRequested();
        string masterKey = masterIdentity.MasterKey;
        if (!IsHexKey(masterKey)) throw new InvalidOperationException("The master key is not a 64 hex string.");
        if (result.Image.Width != DqixThumbnailContract.MasterWidth || result.Image.Height != DqixThumbnailContract.MasterHeight)
            throw new InvalidOperationException("The thumbnail master must be 256x256.");

        byte[] png;
        using (MemoryStream buffer = new MemoryStream())
        {
            result.Image.Save(buffer, ImageFormat.Png);
            png = buffer.ToArray();
        }
        if (png.Length <= 0 || png.Length > MaxPngBytes) throw new InvalidOperationException("The thumbnail master PNG is outside the size bound.");
        token.ThrowIfCancellationRequested();
        string relative = RelativeMasterFile(masterKey);
        string shard = Path.Combine(mastersRoot, masterKey.Substring(0, 2));
        string finalPath = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        string pendingPath = finalPath + "." + Guid.NewGuid().ToString("N") + ".pending";
        EnsureDirectory(shard);
        lock (gate) writing.Add(masterKey);
        try
        {
            using (FileStream stream = new FileStream(pendingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(png, 0, png.Length);
                stream.Flush(true);
            }
            using (MemoryStream checkStream = new MemoryStream(File.ReadAllBytes(pendingPath)))
            using (Bitmap check = new Bitmap(checkStream))
            {
                if (check.Width != DqixThumbnailContract.MasterWidth || check.Height != DqixThumbnailContract.MasterHeight)
                    throw new InvalidOperationException("The pending thumbnail master did not decode as 256x256.");
            }
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (File.Exists(finalPath))
                {
                    try { File.Replace(pendingPath, finalPath, null); }
                    catch (Exception)
                    {
                        File.Delete(finalPath);
                        File.Move(pendingPath, finalPath);
                    }
                }
                else File.Move(pendingPath, finalPath);

                DateTime now = DateTime.UtcNow;
                DqixThumbnailMasterEntry existing;
                entries.TryGetValue(masterKey, out existing);
                DqixThumbnailMasterEntry entry = new DqixThumbnailMasterEntry();
                entry.MasterKey = masterKey;
                entry.FilePath = finalPath;
                entry.PngSha256 = Sha256Hex(png);
                entry.ContextId = masterIdentity.ContextId ?? "";
                entry.SourceSha256 = masterIdentity.SourceSha256 ?? "";
                entry.NativeSha256 = masterIdentity.NativeSha256 ?? "";
                entry.InventorySha256 = masterIdentity.InventorySha256 ?? "";
                entry.PoseFingerprint = masterIdentity.Pose == null ? "" : masterIdentity.Pose.CanonicalText();
                entry.RenderFingerprint = masterIdentity.RenderOptions == null ? "" : masterIdentity.RenderOptions.CanonicalText();
                entry.Generator = result.Generator.ToString();
                entry.GeneratorVersion = result.GeneratorVersion ?? "";
                entry.FallbackReason = result.FallbackReason;
                entry.FallbackDetail = Bound(result.FallbackDetail, 1024);
                entry.ResolvedPose = CopyPose(result.ResolvedPose);
                entry.Visible = result.Visible;
                entry.Width = DqixThumbnailContract.MasterWidth;
                entry.Height = DqixThumbnailContract.MasterHeight;
                entry.Bytes = png.Length;
                entry.CreatedUtc = existing != null ? existing.CreatedUtc : now;
                entry.LastAccessUtc = now;
                entries[masterKey] = entry;
                unavailable.Remove(masterKey);
                dirty = true;
                writesSinceMaintain++;
            }
            ScheduleFlush();
        }
        finally
        {
            try { if (File.Exists(pendingPath)) File.Delete(pendingPath); } catch (Exception) { }
            lock (gate) writing.Remove(masterKey);
        }
        bool maintain;
        lock (gate) maintain = writesSinceMaintain >= 32 || entries.Count > MaxEntries || TotalBytes > MaxBytes;
        if (maintain) Maintain();
    }

    static DqixThumbnailResolvedPose CopyPose(DqixThumbnailResolvedPose pose)
    {
        DqixThumbnailResolvedPose copy = new DqixThumbnailResolvedPose();
        if (pose == null) return copy;
        copy.PoseKind = pose.PoseKind; copy.ClipRule = pose.ClipRule; copy.ClipIndex = pose.ClipIndex; copy.ClipName = pose.ClipName;
        copy.FrameFraction = pose.FrameFraction; copy.FrameAttempt = pose.FrameAttempt;
        copy.UsedOtherClipFallback = pose.UsedOtherClipFallback; copy.UsedIgnoreAlphaFallback = pose.UsedIgnoreAlphaFallback;
        copy.UsedRestFallback = pose.UsedRestFallback; copy.UsedTurnedYawFallback = pose.UsedTurnedYawFallback;
        return copy;
    }

    static string Bound(string text, int limit)
    {
        if (String.IsNullOrEmpty(text)) return "";
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length <= limit ? text : text.Substring(0, limit);
    }

    public void MarkUnavailable(DqixThumbnailIdentity masterIdentity, string fingerprint, string reason, string detail)
    {
        if (masterIdentity == null) return;
        string masterKey = masterIdentity.MasterKey;
        if (!IsHexKey(masterKey)) return;
        DqixThumbnailUnavailableEntry entry = new DqixThumbnailUnavailableEntry();
        entry.MasterKey = masterKey;
        entry.Fingerprint = fingerprint ?? masterIdentity.Fingerprint;
        entry.Reason = String.IsNullOrEmpty(reason) ? "Unavailable" : Bound(reason, 128);
        entry.Detail = Bound(detail, 1024);
        entry.UpdatedUtc = DateTime.UtcNow;
        lock (gate)
        {
            if (disposed) return;
            unavailable[masterKey] = entry;
            dirty = true;
        }
        ScheduleFlush();
    }

    public bool TryGetUnavailable(string masterKey, out DqixThumbnailUnavailableEntry entry)
    {
        entry = null;
        if (!IsHexKey(masterKey)) return false;
        lock (gate) return unavailable.TryGetValue(masterKey, out entry);
    }

    public void ClearUnavailable(string masterKey)
    {
        if (!IsHexKey(masterKey)) return;
        lock (gate)
        {
            if (unavailable.Remove(masterKey)) dirty = true;
        }
    }

    public void Touch(string masterKey)
    {
        if (!IsHexKey(masterKey)) return;
        lock (gate)
        {
            DqixThumbnailMasterEntry entry;
            if (entries.TryGetValue(masterKey, out entry))
            {
                entry.LastAccessUtc = DateTime.UtcNow;
                dirty = true;
            }
        }
        ScheduleFlush();
    }

    public void Maintain()
    {
        List<string> deletePaths = new List<string>();
        lock (gate)
        {
            if (disposed) return;
            writesSinceMaintain = 0;
            long totalBytes = 0;
            foreach (DqixThumbnailMasterEntry entry in entries.Values) totalBytes += entry.Bytes;
            if (entries.Count > MaxEntries || totalBytes > MaxBytes)
            {
                List<DqixThumbnailMasterEntry> ordered = new List<DqixThumbnailMasterEntry>(entries.Values);
                ordered.Sort(delegate(DqixThumbnailMasterEntry a, DqixThumbnailMasterEntry b) { return a.LastAccessUtc.CompareTo(b.LastAccessUtc); });
                int count = entries.Count;
                foreach (DqixThumbnailMasterEntry entry in ordered)
                {
                    if (count <= MaxEntries && totalBytes <= MaxBytes) break;
                    if (writing.Contains(entry.MasterKey)) continue;
                    entries.Remove(entry.MasterKey);
                    totalBytes -= entry.Bytes;
                    count--;
                    deletePaths.Add(entry.FilePath);
                    dirty = true;
                }
            }
            if (unavailable.Count > MaxUnavailable)
            {
                List<DqixThumbnailUnavailableEntry> ordered = new List<DqixThumbnailUnavailableEntry>(unavailable.Values);
                ordered.Sort(delegate(DqixThumbnailUnavailableEntry a, DqixThumbnailUnavailableEntry b) { return a.UpdatedUtc.CompareTo(b.UpdatedUtc); });
                int drop = unavailable.Count - MaxUnavailable;
                for (int i = 0; i < drop && i < ordered.Count; i++)
                {
                    unavailable.Remove(ordered[i].MasterKey);
                    dirty = true;
                }
            }
        }
        foreach (string path in deletePaths)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }
    }

    public void Remove(string masterKey)
    {
        if (!IsHexKey(masterKey)) return;
        string path = null;
        lock (gate)
        {
            DqixThumbnailMasterEntry entry;
            if (entries.TryGetValue(masterKey, out entry))
            {
                entries.Remove(masterKey);
                path = entry.FilePath;
                dirty = true;
            }
        }
        if (path != null)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
            ScheduleFlush();
        }
    }

    void ScheduleFlush()
    {
        Timer timer = flushTimer;
        if (timer == null || disposed) return;
        try { timer.Change(400, Timeout.Infinite); }
        catch (ObjectDisposedException) { }
    }

    public void Flush()
    {
        lock (flushGate)
        {
            string json;
            bool shouldWrite = false;
            lock (gate)
            {
                if (disposed && !dirty) return;
                if (!dirty && File.Exists(indexPath)) return;
                json = SerializeIndexLocked();
                dirty = false;
                shouldWrite = true;
            }
            if (!shouldWrite) return;
            string pending = indexPath + "." + Guid.NewGuid().ToString("N") + ".pending";
            try
            {
                using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(true);
                }
                lock (flushGate)
                {
                    if (File.Exists(indexPath))
                    {
                        try { File.Replace(pending, indexPath, null); }
                        catch (Exception)
                        {
                            File.Delete(indexPath);
                            File.Move(pending, indexPath);
                        }
                    }
                    else File.Move(pending, indexPath);
                }
            }
            catch (Exception error)
            {
                lock (gate) dirty = true;
                System.Diagnostics.Trace.TraceError("Thumbnail master index flush: " + error.Message);
            }
            finally
            {
                try { if (File.Exists(pending)) File.Delete(pending); } catch (Exception) { }
            }
        }
    }

    string SerializeIndexLocked()
    {
        List<object> entryList = new List<object>();
        foreach (DqixThumbnailMasterEntry entry in entries.Values)
        {
            Dictionary<string, object> map = new Dictionary<string, object>();
            map["MasterKey"] = entry.MasterKey;
            map["File"] = RelativeMasterFile(entry.MasterKey);
            map["Width"] = entry.Width;
            map["Height"] = entry.Height;
            map["Bytes"] = entry.Bytes;
            map["PngSha256"] = entry.PngSha256;
            map["ContextId"] = entry.ContextId;
            map["SourceSha256"] = entry.SourceSha256;
            map["NativeSha256"] = entry.NativeSha256;
            map["InventorySha256"] = entry.InventorySha256;
            map["PoseFingerprint"] = entry.PoseFingerprint;
            map["RenderFingerprint"] = entry.RenderFingerprint;
            map["Generator"] = entry.Generator;
            map["GeneratorVersion"] = entry.GeneratorVersion;
            map["FallbackReason"] = entry.FallbackReason.ToString();
            map["FallbackDetail"] = entry.FallbackDetail;
            Dictionary<string, object> pose = new Dictionary<string, object>();
            DqixThumbnailResolvedPose resolved = entry.ResolvedPose ?? new DqixThumbnailResolvedPose();
            pose["PoseKind"] = resolved.PoseKind; pose["ClipRule"] = resolved.ClipRule; pose["ClipIndex"] = resolved.ClipIndex;
            pose["ClipName"] = resolved.ClipName; pose["FrameFraction"] = resolved.FrameFraction; pose["FrameAttempt"] = resolved.FrameAttempt;
            pose["UsedOtherClipFallback"] = resolved.UsedOtherClipFallback; pose["UsedIgnoreAlphaFallback"] = resolved.UsedIgnoreAlphaFallback;
            pose["UsedRestFallback"] = resolved.UsedRestFallback; pose["UsedTurnedYawFallback"] = resolved.UsedTurnedYawFallback;
            map["ResolvedPose"] = pose;
            map["Visible"] = entry.Visible;
            map["CreatedUtc"] = FormatUtc(entry.CreatedUtc);
            map["LastAccessUtc"] = FormatUtc(entry.LastAccessUtc);
            entryList.Add(map);
        }
        List<object> unavailableList = new List<object>();
        foreach (DqixThumbnailUnavailableEntry entry in unavailable.Values)
        {
            Dictionary<string, object> map = new Dictionary<string, object>();
            map["MasterKey"] = entry.MasterKey;
            map["Fingerprint"] = entry.Fingerprint;
            map["Reason"] = entry.Reason;
            map["Detail"] = entry.Detail;
            map["UpdatedUtc"] = FormatUtc(entry.UpdatedUtc);
            unavailableList.Add(map);
        }
        Dictionary<string, object> document = new Dictionary<string, object>();
        document["Kind"] = "dqix-thumbnail-master-index";
        document["SchemaVersion"] = 1;
        document["StoreVersion"] = DqixThumbnailContract.MasterStoreVersion;
        document["Entries"] = entryList;
        document["Unavailable"] = unavailableList;
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = Int32.MaxValue;
        return serializer.Serialize(document);
    }

    public void ReloadFromDisk()
    {
        lock (flushGate)
        {
            lock (gate)
            {
                entries.Clear();
                unavailable.Clear();
            }
            LoadIndexOrRebuild();
        }
    }

    public void Dispose()
    {
        bool first;
        lock (gate)
        {
            first = !disposed;
            disposed = true;
        }
        if (!first) return;
        Timer timer = flushTimer;
        if (timer != null) { try { timer.Dispose(); } catch (Exception) { } }
        try
        {
            lock (gate) dirty = true;
            Flush();
        }
        catch (Exception) { }
    }
}

public enum DqixThumbnailCacheHit
{
    Miss = 0,
    MemoryMaster = 1,
    DiskMaster = 2,
    MemoryDisplay = 3,
    ResizedFromMaster = 4,
    Unavailable = 5
}

public sealed class DqixThumbnailLookup
{
    public bool Found;
    public DqixThumbnailCacheHit Hit;
    public Bitmap Image;
    public DqixThumbnailMasterEntry Master;
    public string MasterKey;
    public string UnavailableReason;
}

public sealed class DqixThumbnailCache : IDisposable
{
    public const int MaxMasterMemoryEntries = 64;
    public const int MaxDisplayMemoryEntries = 512;

    sealed class MemoryEntry
    {
        public string Key;
        public Bitmap Image;
        public LinkedListNode<string> Node;
    }

    readonly DqixThumbnailMasterStore store;
    readonly object memoryGate = new object();
    readonly Dictionary<string, MemoryEntry> masterMemory = new Dictionary<string, MemoryEntry>(StringComparer.Ordinal);
    readonly Dictionary<string, MemoryEntry> displayMemory = new Dictionary<string, MemoryEntry>(StringComparer.Ordinal);
    readonly LinkedList<string> masterOrder = new LinkedList<string>();
    readonly LinkedList<string> displayOrder = new LinkedList<string>();
    bool disposed;

    public DqixThumbnailCache(string workspace)
        : this(new DqixThumbnailMasterStore(workspace))
    {
    }

    public DqixThumbnailCache(DqixThumbnailMasterStore store)
    {
        if (store == null) throw new ArgumentNullException("store");
        this.store = store;
    }

    public string MasterRoot { get { return store.Root; } }
    public DqixThumbnailMasterStore Store { get { return store; } }

    public DqixThumbnailLookup Lookup(DqixThumbnailIdentity identity, CancellationToken token)
    {
        DqixThumbnailLookup result = new DqixThumbnailLookup();
        if (identity == null) return result;
        token.ThrowIfCancellationRequested();
        DqixThumbnailIdentity master = identity.ToMaster();
        string masterKey = master.MasterKey;
        int width = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, identity.Width));
        int height = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, identity.Height));
        bool isMasterSize = width == DqixThumbnailContract.MasterWidth && height == DqixThumbnailContract.MasterHeight;
        string displayKey = DqixThumbnailKey.DisplayKey(masterKey, width, height);
        result.MasterKey = masterKey;

        // Unavailable record only matches the exact current fingerprint.
        DqixThumbnailUnavailableEntry unavailableEntry;
        if (store.TryGetUnavailable(masterKey, out unavailableEntry) &&
            String.Equals(unavailableEntry.Fingerprint, master.Fingerprint, StringComparison.Ordinal))
        {
            result.Found = false;
            result.Hit = DqixThumbnailCacheHit.Unavailable;
            result.UnavailableReason = unavailableEntry.Reason ?? "Unavailable";
            return result;
        }

        DqixThumbnailMasterEntry entry;
        store.TryGetEntry(masterKey, out entry);
        bool hasEntry = entry != null;
        if (hasEntry && !EntryMatchesIdentity(entry, master)) hasEntry = false;

        // Display memory cache.
        Bitmap displayCopy = CopyMemory(displayMemory, displayOrder, displayKey, MaxDisplayMemoryEntries);
        if (displayCopy != null)
        {
            result.Found = true;
            result.Hit = isMasterSize ? DqixThumbnailCacheHit.MemoryMaster : DqixThumbnailCacheHit.MemoryDisplay;
            result.Image = displayCopy;
            result.Master = hasEntry ? entry : null;
            return result;
        }

        // Master memory cache.
        Bitmap masterCopy = CopyMemory(masterMemory, masterOrder, masterKey, MaxMasterMemoryEntries);
        if (masterCopy != null)
        {
            try
            {
                Bitmap output;
                if (isMasterSize) output = masterCopy;
                else
                {
                    output = DqixThumbnailDerivative.FitExact(masterCopy, width, height);
                    masterCopy.Dispose();
                }
                if (output == null) return result;
                Bitmap cached = new Bitmap(output);
                PutMemory(displayMemory, displayOrder, displayKey, cached, MaxDisplayMemoryEntries);
                result.Found = true;
                result.Hit = isMasterSize ? DqixThumbnailCacheHit.MemoryMaster : DqixThumbnailCacheHit.ResizedFromMaster;
                result.Image = output;
                result.Master = hasEntry ? entry : null;
                return result;
            }
            catch (Exception) { return result; }
        }

        if (!hasEntry || entry == null) return result;
        Bitmap decoded = null;
        try
        {
            decoded = store.ReadMaster(entry, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { decoded = null; }
        if (decoded == null) return result;
        try
        {
            DqixThumbnailMasterEntry current;
            if (!store.TryGetEntry(masterKey, out current)) current = entry;
            PutMemory(masterMemory, masterOrder, masterKey, new Bitmap(decoded), MaxMasterMemoryEntries);
            Bitmap output;
            if (isMasterSize) output = decoded;
            else
            {
                output = DqixThumbnailDerivative.FitExact(decoded, width, height);
                decoded.Dispose();
            }
            if (output == null) return result;
            PutMemory(displayMemory, displayOrder, displayKey, new Bitmap(output), MaxDisplayMemoryEntries);
            store.Touch(masterKey);
            result.Found = true;
            result.Hit = isMasterSize ? DqixThumbnailCacheHit.DiskMaster : DqixThumbnailCacheHit.ResizedFromMaster;
            result.Image = output;
            result.Master = current;
            return result;
        }
        catch (Exception)
        {
            try { if (decoded != null) decoded.Dispose(); } catch (Exception) { }
            return result;
        }
    }

    static bool EntryMatchesIdentity(DqixThumbnailMasterEntry entry, DqixThumbnailIdentity master)
    {
        // Entries rebuilt from a recovery scan have no identity metadata; the key still
        // pins the file. Entries written by WriteMaster must match every live hash.
        bool hasMetadata = !String.IsNullOrEmpty(entry.SourceSha256) || !String.IsNullOrEmpty(entry.NativeSha256) ||
            !String.IsNullOrEmpty(entry.ContextId) || !String.IsNullOrEmpty(entry.InventorySha256);
        if (!hasMetadata) return true;
        return String.Equals(entry.ContextId ?? "", master.ContextId ?? "", StringComparison.Ordinal) &&
            String.Equals(entry.SourceSha256 ?? "", master.SourceSha256 ?? "", StringComparison.OrdinalIgnoreCase) &&
            String.Equals(entry.NativeSha256 ?? "", master.NativeSha256 ?? "", StringComparison.OrdinalIgnoreCase) &&
            String.Equals(entry.InventorySha256 ?? "", master.InventorySha256 ?? "", StringComparison.OrdinalIgnoreCase);
    }

    Bitmap CopyMemory(Dictionary<string, MemoryEntry> map, LinkedList<string> order, string key, int maxEntries)
    {
        lock (memoryGate)
        {
            MemoryEntry entry;
            if (!map.TryGetValue(key, out entry)) return null;
            try
            {
                order.Remove(entry.Node);
                order.AddFirst(entry.Node);
                return new Bitmap(entry.Image);
            }
            catch (Exception)
            {
                map.Remove(key);
                order.Remove(entry.Node);
                return null;
            }
        }
    }

    void PutMemory(Dictionary<string, MemoryEntry> map, LinkedList<string> order, string key, Bitmap image, int maxEntries)
    {
        if (image == null) return;
        lock (memoryGate)
        {
            MemoryEntry existing;
            if (map.TryGetValue(key, out existing))
            {
                try { existing.Image.Dispose(); } catch (Exception) { }
                existing.Image = image;
                order.Remove(existing.Node);
                order.AddFirst(existing.Node);
                return;
            }
            MemoryEntry entry = new MemoryEntry();
            entry.Key = key;
            entry.Image = image;
            entry.Node = new LinkedListNode<string>(key);
            order.AddFirst(entry.Node);
            map[key] = entry;
            while (map.Count > maxEntries && order.Last != null)
            {
                string oldest = order.Last.Value;
                order.RemoveLast();
                MemoryEntry drop;
                if (map.TryGetValue(oldest, out drop))
                {
                    map.Remove(oldest);
                    try { drop.Image.Dispose(); } catch (Exception) { }
                }
            }
        }
    }

    public void PutMaster(DqixThumbnailIdentity masterIdentity, DqixThumbnailGenerateResult result, CancellationToken token)
    {
        if (masterIdentity == null) throw new ArgumentNullException("masterIdentity");
        if (result == null) throw new ArgumentNullException("result");
        token.ThrowIfCancellationRequested();
        DqixThumbnailIdentity master = masterIdentity.ToMaster();
        store.WriteMaster(master, result, token);
        store.ClearUnavailable(master.MasterKey);
        if (result.Success && result.Image != null)
        {
            try { PutMemory(masterMemory, masterOrder, master.MasterKey, new Bitmap(result.Image), MaxMasterMemoryEntries); }
            catch (Exception) { }
        }
    }

    public void MarkUnavailable(DqixThumbnailIdentity masterIdentity, string fingerprint, string reason, string detail)
    {
        if (masterIdentity == null) return;
        store.MarkUnavailable(masterIdentity.ToMaster(), fingerprint, reason, detail);
    }

    public bool IsUnavailable(DqixThumbnailIdentity identity, out string reason)
    {
        reason = "";
        if (identity == null) return false;
        DqixThumbnailIdentity master = identity.ToMaster();
        DqixThumbnailUnavailableEntry entry;
        if (!store.TryGetUnavailable(master.MasterKey, out entry)) return false;
        if (!String.Equals(entry.Fingerprint, master.Fingerprint, StringComparison.Ordinal)) return false;
        reason = entry.Reason ?? "Unavailable";
        return true;
    }

    public void ClearMemory()
    {
        lock (memoryGate)
        {
            foreach (MemoryEntry entry in masterMemory.Values) { try { entry.Image.Dispose(); } catch (Exception) { } }
            foreach (MemoryEntry entry in displayMemory.Values) { try { entry.Image.Dispose(); } catch (Exception) { } }
            masterMemory.Clear(); displayMemory.Clear();
            masterOrder.Clear(); displayOrder.Clear();
        }
    }

    public void Invalidate(DqixThumbnailIdentity identity)
    {
        if (identity == null) return;
        string masterKey = identity.ToMaster().MasterKey;
        lock (memoryGate)
        {
            MemoryEntry entry;
            if (masterMemory.TryGetValue(masterKey, out entry))
            {
                masterMemory.Remove(masterKey); masterOrder.Remove(entry.Node);
                try { entry.Image.Dispose(); } catch (Exception) { }
            }
            List<string> displayKeys = new List<string>();
            foreach (KeyValuePair<string, MemoryEntry> pair in displayMemory)
                if (pair.Key.StartsWith(masterKey + ":", StringComparison.Ordinal)) displayKeys.Add(pair.Key);
            foreach (string key in displayKeys)
            {
                MemoryEntry display;
                if (displayMemory.TryGetValue(key, out display))
                {
                    displayMemory.Remove(key); displayOrder.Remove(display.Node);
                    try { display.Image.Dispose(); } catch (Exception) { }
                }
            }
        }
        store.Remove(masterKey);
    }

    public long MasterDiskBytes { get { return store.TotalBytes; } }
    public int MasterCount { get { return store.EntryCount; } }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { ClearMemory(); } catch (Exception) { }
        try { store.Dispose(); } catch (Exception) { }
    }
}
