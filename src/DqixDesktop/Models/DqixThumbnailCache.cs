using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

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

// Cache-local bitmap copy and display helpers. Display images use the limiting-axis uniform
// nearest fit, with coverage-preserving recovery when nearest would blank a non-blank master,
// and are derived from one canonical 256x256 master; they are never written back to disk.
// Every method returns a fresh Bitmap that the caller owns; the cache keeps its own private
// copies.
internal static class DqixThumbnailBitmapTools
{
    public const int BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;

    public static Bitmap CloneArgb(Bitmap source)
    {
        if (source == null) throw new ArgumentNullException("source");
        Bitmap output = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        Rectangle area = new Rectangle(0, 0, source.Width, source.Height);
        BitmapData from = null, to = null;
        try
        {
            from = source.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            to = output.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            int rowBytes = source.Width * 4;
            byte[] line = new byte[rowBytes];
            for (int y = 0; y < source.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(from.Scan0, y * from.Stride), line, 0, rowBytes);
                Marshal.Copy(line, 0, IntPtr.Add(to.Scan0, y * to.Stride), rowBytes);
            }
            return output;
        }
        catch (ArgumentException)
        {
            if (from != null) { try { source.UnlockBits(from); } catch (Exception) { } from = null; }
            if (to != null) { try { output.UnlockBits(to); } catch (Exception) { } to = null; }
            try
            {
                using (Graphics graphics = Graphics.FromImage(output))
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.DrawImageUnscaled(source, 0, 0);
                }
                return output;
            }
            catch (Exception)
            {
                output.Dispose();
                throw;
            }
        }
        finally
        {
            if (from != null) { try { source.UnlockBits(from); } catch (Exception) { } }
            if (to != null) { try { output.UnlockBits(to); } catch (Exception) { } }
        }
    }

    // Fit the 256x256 master with one uniform scale from the occupied bounding box's limiting
    // axis, clamp so the occupied box fits both axes, centre the scaled master canvas on the
    // exact requested canvas over the canonical background, and copy with nearest-neighbour
    // pixels. This keeps release framing and avoids the edge halo of area averaging or bicubic.
    // Nearest sampling can skip a thin line or a single lit pixel when downscaling, so a blank
    // nearest result over a non-blank master is re-sampled with footprint coverage: each display
    // pixel takes the nearest non-background master pixel inside its footprint. Non-blank
    // nearest displays stay byte-identical, so accepted framing rows do not move.
    public static Bitmap FitDisplay(Bitmap source, int width, int height)
    {
        if (source == null) throw new ArgumentNullException("source");
        if (width < 1 || height < 1 || width > 256 || height > 256) throw new ArgumentOutOfRangeException("height", "Thumbnail display size must be 1..256.");
        if (source.Width == width && source.Height == height) return CloneArgb(source);
        int sourceWidth = source.Width, sourceHeight = source.Height;
        int minX = sourceWidth, minY = sourceHeight, maxX = -1, maxY = -1;
        int[] pixels = new int[sourceWidth * sourceHeight];
        BitmapData bits = source.LockBits(new Rectangle(0, 0, sourceWidth, sourceHeight), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < sourceHeight; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * sourceWidth, sourceWidth);
            int background = (BackgroundR << 16) | (BackgroundG << 8) | BackgroundB;
            for (int y = 0; y < sourceHeight; y++)
            {
                int row = y * sourceWidth;
                for (int x = 0; x < sourceWidth; x++)
                {
                    if ((pixels[row + x] & 0x00FFFFFF) == background) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        finally { source.UnlockBits(bits); }

        Bitmap target = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        int drawWidth = 0, drawHeight = 0, drawX = 0, drawY = 0;
        using (Graphics graphics = Graphics.FromImage(target))
        {
            graphics.Clear(Color.FromArgb(255, BackgroundR, BackgroundG, BackgroundB));
            if (maxX < minX || maxY < minY) return target;
            int boxWidth = maxX - minX + 1, boxHeight = maxY - minY + 1;
            double scale = boxWidth > boxHeight ? width / (double)sourceWidth : height / (double)sourceHeight;
            scale = Math.Min(scale, Math.Min(width / (double)boxWidth, height / (double)boxHeight));
            drawWidth = Math.Max(1, (int)Math.Round(sourceWidth * scale));
            drawHeight = Math.Max(1, (int)Math.Round(sourceHeight * scale));
            drawX = (int)Math.Round((width - drawWidth) / 2.0);
            drawY = (int)Math.Round((height - drawHeight) / 2.0);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighSpeed;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.SmoothingMode = SmoothingMode.None;
            graphics.DrawImage(source, new Rectangle(drawX, drawY, drawWidth, drawHeight), 0, 0, sourceWidth, sourceHeight, GraphicsUnit.Pixel);
        }
        if (maxX >= minX && maxY >= minY && !HasVisiblePixel(target))
            CoverBlankDisplay(pixels, sourceWidth, sourceHeight, target, drawWidth, drawHeight, drawX, drawY);
        return target;
    }

    static bool HasVisiblePixel(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        BitmapData bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = width * 4;
            byte[] line = new byte[rowBytes];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), line, 0, rowBytes);
                for (int x = 0; x < line.Length; x += 4)
                    if (line[x] != (byte)BackgroundB || line[x + 1] != (byte)BackgroundG || line[x + 2] != (byte)BackgroundR)
                        return true;
            }
            return false;
        }
        finally { image.UnlockBits(bits); }
    }

    // Coverage-preserving re-sample of the same fitted draw rectangle. Each target pixel takes
    // one exact source pixel (the non-background source pixel nearest its footprint centre), so
    // one- and two-pixel master features survive instead of dropping to background.
    static void CoverBlankDisplay(int[] sourcePixels, int sourceWidth, int sourceHeight, Bitmap target,
        int drawWidth, int drawHeight, int drawX, int drawY)
    {
        int width = target.Width, height = target.Height;
        int background = (BackgroundR << 16) | (BackgroundG << 8) | BackgroundB;
        BitmapData bits = target.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int[] output = new int[width * height];
            for (int y = 0; y < height; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), output, y * width, width);
            bool wrote = false;
            for (int y = 0; y < drawHeight; y++)
            {
                int targetY = drawY + y;
                if (targetY < 0 || targetY >= height) continue;
                double fy0 = y * (double)sourceHeight / drawHeight;
                double fy1 = (y + 1) * (double)sourceHeight / drawHeight;
                int sy0 = Math.Max(0, (int)Math.Floor(fy0));
                int sy1 = Math.Min(sourceHeight - 1, (int)Math.Ceiling(fy1) - 1);
                if (sy1 < sy0) sy1 = sy0;
                double cy = (fy0 + fy1) / 2.0;
                for (int x = 0; x < drawWidth; x++)
                {
                    int targetX = drawX + x;
                    if (targetX < 0 || targetX >= width) continue;
                    double fx0 = x * (double)sourceWidth / drawWidth;
                    double fx1 = (x + 1) * (double)sourceWidth / drawWidth;
                    int sx0 = Math.Max(0, (int)Math.Floor(fx0));
                    int sx1 = Math.Min(sourceWidth - 1, (int)Math.Ceiling(fx1) - 1);
                    if (sx1 < sx0) sx1 = sx0;
                    double cx = (fx0 + fx1) / 2.0;
                    double best = double.MaxValue;
                    int chosen = 0;
                    for (int sy = sy0; sy <= sy1; sy++)
                    {
                        int row = sy * sourceWidth;
                        for (int sx = sx0; sx <= sx1; sx++)
                        {
                            int color = sourcePixels[row + sx];
                            if ((color & 0x00FFFFFF) == background) continue;
                            double dx = sx + 0.5 - cx, dy = sy + 0.5 - cy;
                            double distance = dx * dx + dy * dy;
                            if (distance < best) { best = distance; chosen = color; }
                        }
                    }
                    if (best < double.MaxValue)
                    {
                        output[targetY * width + targetX] = chosen;
                        wrote = true;
                    }
                }
            }
            // The fitted rectangle can extend a few pixels past a non-square canvas; a master
            // whose only pixels are in that clipped band still gets one visible display pixel.
            if (!wrote)
            {
                for (int sy = 0; sy < sourceHeight && !wrote; sy++)
                {
                    for (int sx = 0; sx < sourceWidth; sx++)
                    {
                        int color = sourcePixels[sy * sourceWidth + sx];
                        if ((color & 0x00FFFFFF) == background) continue;
                        int targetX = drawX + (int)Math.Floor((sx + 0.5) * drawWidth / sourceWidth);
                        int targetY = drawY + (int)Math.Floor((sy + 0.5) * drawHeight / sourceHeight);
                        if (targetX < 0) targetX = 0; else if (targetX >= width) targetX = width - 1;
                        if (targetY < 0) targetY = 0; else if (targetY >= height) targetY = height - 1;
                        output[targetY * width + targetX] = color;
                        wrote = true;
                        break;
                    }
                }
            }
            for (int y = 0; y < height; y++)
                Marshal.Copy(output, y * width, IntPtr.Add(bits.Scan0, y * bits.Stride), width);
        }
        finally { target.UnlockBits(bits); }
    }
}

public sealed class DqixThumbnailCache : IDisposable
{
    public const int MaxMasterMemoryEntries = 64;
    public const int MaxDisplayMemoryEntries = 512;
    const long MaxMasterMemoryBytes = 32L * 1024L * 1024L;
    const long MaxDisplayMemoryBytes = 64L * 1024L * 1024L;
    const int MasterWidth = 256, MasterHeight = 256;

    struct DisplayKey : IEquatable<DisplayKey>
    {
        public string MasterKey;
        public int Width, Height;
        public bool Equals(DisplayKey other)
        {
            return Width == other.Width && Height == other.Height &&
                String.Equals(MasterKey, other.MasterKey, StringComparison.OrdinalIgnoreCase);
        }
        public override bool Equals(object obj) { return obj is DisplayKey && Equals((DisplayKey)obj); }
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MasterKey == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(MasterKey);
                hash = hash * 397 ^ Width;
                return hash * 397 ^ Height;
            }
        }
    }
    sealed class MasterMemoryEntry
    {
        public Bitmap Image;
        public DqixThumbnailMasterEntry Metadata;
        public long Bytes;
        public DateTime LastUseUtc;
    }
    sealed class DisplayMemoryEntry
    {
        public Bitmap Image;
        public string MasterKey;
        public DqixThumbnailMasterEntry Metadata;
        public long Bytes;
        public DateTime LastUseUtc;
    }

    readonly DqixThumbnailMasterStore store;
    readonly bool ownsStore;
    readonly object memoryGate = new object();
    readonly Dictionary<string, MasterMemoryEntry> masterMemory = new Dictionary<string, MasterMemoryEntry>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<DisplayKey, DisplayMemoryEntry> displayMemory = new Dictionary<DisplayKey, DisplayMemoryEntry>();
    long masterMemoryBytes, displayMemoryBytes;
    bool disposed;

    public DqixThumbnailCache(string workspace)
    {
        store = new DqixThumbnailMasterStore(workspace);
        ownsStore = true;
    }
    public DqixThumbnailCache(DqixThumbnailMasterStore store)
    {
        if (store == null) throw new ArgumentNullException("store");
        this.store = store;
        ownsStore = false;
    }

    public string MasterRoot { get { return store.Root; } }
    public DqixThumbnailMasterStore Store { get { return store; } }
    public long MasterDiskBytes { get { return store.TotalBytes; } }
    public int MasterCount { get { return store.EntryCount; } }

    static bool Same(string first, string second)
    {
        return String.Equals(first ?? "", second ?? "", StringComparison.OrdinalIgnoreCase);
    }
    static bool MatchesIdentity(DqixThumbnailMasterEntry metadata, DqixThumbnailIdentityData identity)
    {
        if (metadata == null) return false;
        return Same(metadata.ContextId, identity.ContextId) && Same(metadata.SourceSha256, identity.SourceSha256) &&
            Same(metadata.NativeSha256, identity.NativeSha256) && Same(metadata.InventorySha256, identity.InventorySha256);
    }
    // A cached blank master from an older sampling rule retries once under the new rule. Visible
    // masters and blanks already produced by the current rule stay cached without a re-render.
    static bool NeedsSamplingRetry(DqixThumbnailMasterEntry metadata)
    {
        return metadata != null && !metadata.Visible &&
            metadata.SamplingVersion < DqixThumbnailMasterStore.SamplingRuleVersion;
    }

    public DqixThumbnailLookup Lookup(object identity, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed) throw new ObjectDisposedException("DqixThumbnailCache");
        DqixThumbnailIdentityData current = DqixThumbnailIdentityReader.Read(identity, false);
        string masterKey = current.MasterKey;
        int width = current.Width, height = current.Height;
        var result = new DqixThumbnailLookup { MasterKey = masterKey, Hit = DqixThumbnailCacheHit.Miss };
        if (width < 1 || width > 256 || height < 1 || height > 256) return result;

        // Unavailable records are tied to the exact master fingerprint. A different
        // fingerprint is a miss that retries, never a cached failure.
        DqixThumbnailUnavailableEntry unavailable;
        if (store.TryGetUnavailable(masterKey, out unavailable))
        {
            if (String.Equals(unavailable.Fingerprint ?? "", current.Fingerprint ?? "", StringComparison.Ordinal))
            {
                result.Hit = DqixThumbnailCacheHit.Unavailable;
                result.UnavailableReason = unavailable.Reason ?? "";
                return result;
            }
            return result;
        }

        DqixThumbnailMasterEntry entry;
        bool hasEntry = store.TryGetEntry(masterKey, out entry);
        if (hasEntry && !MatchesIdentity(entry, current)) return result;

        bool masterSize = width == MasterWidth && height == MasterHeight;
        DisplayKey displayKey = new DisplayKey { MasterKey = masterKey, Width = width, Height = height };
        if (!masterSize)
        {
            lock (memoryGate)
            {
                DisplayMemoryEntry display;
                if (displayMemory.TryGetValue(displayKey, out display))
                {
                    if (MatchesIdentity(display.Metadata, current) && !NeedsSamplingRetry(display.Metadata))
                    {
                        display.LastUseUtc = DateTime.UtcNow;
                        result.Found = true;
                        result.Hit = DqixThumbnailCacheHit.MemoryDisplay;
                        result.Master = display.Metadata;
                        result.Image = DqixThumbnailBitmapTools.CloneArgb(display.Image);
                        return result;
                    }
                    RemoveDisplayLocked(displayKey);
                }
            }
        }
        lock (memoryGate)
        {
            MasterMemoryEntry master;
            if (masterMemory.TryGetValue(masterKey, out master))
            {
                if (MatchesIdentity(master.Metadata, current) && !NeedsSamplingRetry(master.Metadata))
                {
                    master.LastUseUtc = DateTime.UtcNow;
                    if (masterSize)
                    {
                        result.Found = true;
                        result.Hit = DqixThumbnailCacheHit.MemoryMaster;
                        result.Master = master.Metadata;
                        result.Image = DqixThumbnailBitmapTools.CloneArgb(master.Image);
                        return result;
                    }
                    Bitmap resized = DqixThumbnailBitmapTools.FitDisplay(master.Image, width, height);
                    rememberDisplayLocked(displayKey, masterKey, master.Metadata, DqixThumbnailBitmapTools.CloneArgb(resized));
                    result.Found = true;
                    result.Hit = DqixThumbnailCacheHit.ResizedFromMaster;
                    result.Master = master.Metadata;
                    result.Image = resized;
                    return result;
                }
                removeDisplaysForMasterLocked(masterKey);
                RemoveMasterLocked(masterKey);
            }
        }
        if (!hasEntry || NeedsSamplingRetry(entry)) return result;

        Bitmap fromDisk = store.ReadMaster(entry, token);
        if (fromDisk == null) return result;
        try
        {
            store.Touch(masterKey);
            lock (memoryGate)
            {
                rememberMasterLocked(masterKey, entry, DqixThumbnailBitmapTools.CloneArgb(fromDisk));
                if (masterSize)
                {
                    result.Found = true;
                    result.Hit = DqixThumbnailCacheHit.DiskMaster;
                    result.Master = entry;
                    result.Image = DqixThumbnailBitmapTools.CloneArgb(fromDisk);
                    return result;
                }
                Bitmap resized = DqixThumbnailBitmapTools.FitDisplay(fromDisk, width, height);
                rememberDisplayLocked(displayKey, masterKey, entry, DqixThumbnailBitmapTools.CloneArgb(resized));
                result.Found = true;
                result.Hit = DqixThumbnailCacheHit.ResizedFromMaster;
                result.Master = entry;
                result.Image = resized;
                return result;
            }
        }
        finally { fromDisk.Dispose(); }
    }

    public void PutMaster(object masterIdentity, object result, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed) throw new ObjectDisposedException("DqixThumbnailCache");
        DqixThumbnailIdentityData identity = DqixThumbnailIdentityReader.Read(masterIdentity, true);
        store.WriteMaster(masterIdentity, result, token);
        Bitmap source = DqixThumbnailReflection.Get(result, "Image") as Bitmap;
        if (source == null) return;
        DqixThumbnailMasterEntry entry;
        if (!store.TryGetEntry(identity.MasterKey, out entry)) return;
        Bitmap copy = DqixThumbnailBitmapTools.CloneArgb(source);
        lock (memoryGate)
        {
            removeDisplaysForMasterLocked(identity.MasterKey);
            rememberMasterLocked(identity.MasterKey, entry, copy);
        }
    }

    public void MarkUnavailable(object masterIdentity, string fingerprint, string reason, string detail)
    {
        if (disposed) throw new ObjectDisposedException("DqixThumbnailCache");
        DqixThumbnailIdentityData identity = DqixThumbnailIdentityReader.Read(masterIdentity, false);
        store.MarkUnavailable(masterIdentity, fingerprint, reason, detail);
        lock (memoryGate)
        {
            RemoveMasterLocked(identity.MasterKey);
            removeDisplaysForMasterLocked(identity.MasterKey);
        }
    }

    public bool IsUnavailable(object identity, out string reason)
    {
        reason = null;
        if (disposed) throw new ObjectDisposedException("DqixThumbnailCache");
        DqixThumbnailIdentityData current = DqixThumbnailIdentityReader.Read(identity, false);
        DqixThumbnailUnavailableEntry unavailable;
        if (!store.TryGetUnavailable(current.MasterKey, out unavailable)) return false;
        if (!String.Equals(unavailable.Fingerprint ?? "", current.Fingerprint ?? "", StringComparison.Ordinal)) return false;
        reason = unavailable.Reason ?? "";
        return true;
    }

    public void ClearMemory()
    {
        lock (memoryGate)
        {
            foreach (var pair in masterMemory) DisposeQuietly(pair.Value.Image);
            foreach (var pair in displayMemory) DisposeQuietly(pair.Value.Image);
            masterMemory.Clear(); displayMemory.Clear();
            masterMemoryBytes = 0; displayMemoryBytes = 0;
        }
    }

    public void Invalidate(object identity)
    {
        if (disposed) throw new ObjectDisposedException("DqixThumbnailCache");
        DqixThumbnailIdentityData data = DqixThumbnailIdentityReader.Read(identity, false);
        store.Remove(data.MasterKey);
        store.ClearUnavailable(data.MasterKey);
        store.Flush();
        lock (memoryGate)
        {
            RemoveMasterLocked(data.MasterKey);
            removeDisplaysForMasterLocked(data.MasterKey);
        }
    }

    static void DisposeQuietly(Bitmap image)
    {
        if (image == null) return;
        try { image.Dispose(); } catch (Exception) { }
    }

    void RemoveMasterLocked(string masterKey)
    {
        MasterMemoryEntry entry;
        if (!masterMemory.TryGetValue(masterKey, out entry)) return;
        masterMemory.Remove(masterKey);
        masterMemoryBytes = Math.Max(0, masterMemoryBytes - entry.Bytes);
        DisposeQuietly(entry.Image);
    }
    void RemoveDisplayLocked(DisplayKey key)
    {
        DisplayMemoryEntry entry;
        if (!displayMemory.TryGetValue(key, out entry)) return;
        displayMemory.Remove(key);
        displayMemoryBytes = Math.Max(0, displayMemoryBytes - entry.Bytes);
        DisposeQuietly(entry.Image);
    }
    void removeDisplaysForMasterLocked(string masterKey)
    {
        var keys = new List<DisplayKey>();
        foreach (var pair in displayMemory)
            if (String.Equals(pair.Key.MasterKey, masterKey, StringComparison.OrdinalIgnoreCase)) keys.Add(pair.Key);
        foreach (DisplayKey key in keys) RemoveDisplayLocked(key);
    }
    void rememberMasterLocked(string masterKey, DqixThumbnailMasterEntry metadata, Bitmap image)
    {
        RemoveMasterLocked(masterKey);
        long bytes = (long)image.Width * image.Height * 4L;
        masterMemory[masterKey] = new MasterMemoryEntry { Image = image, Metadata = metadata, Bytes = bytes, LastUseUtc = DateTime.UtcNow };
        masterMemoryBytes += bytes;
        while (masterMemory.Count > MaxMasterMemoryEntries || masterMemoryBytes > MaxMasterMemoryBytes)
        {
            string oldestKey = null; DateTime oldest = DateTime.MaxValue;
            foreach (var pair in masterMemory)
                if (pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; }
            if (oldestKey == null) break;
            RemoveMasterLocked(oldestKey);
        }
    }
    void rememberDisplayLocked(DisplayKey key, string masterKey, DqixThumbnailMasterEntry metadata, Bitmap image)
    {
        RemoveDisplayLocked(key);
        long bytes = (long)image.Width * image.Height * 4L;
        displayMemory[key] = new DisplayMemoryEntry { Image = image, MasterKey = masterKey, Metadata = metadata, Bytes = bytes, LastUseUtc = DateTime.UtcNow };
        displayMemoryBytes += bytes;
        while (displayMemory.Count > MaxDisplayMemoryEntries || displayMemoryBytes > MaxDisplayMemoryBytes)
        {
            DisplayKey oldestKey = default(DisplayKey); DateTime oldest = DateTime.MaxValue; bool found = false;
            foreach (var pair in displayMemory)
                if (pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; found = true; }
            if (!found) break;
            RemoveDisplayLocked(oldestKey);
        }
    }

    public void Dispose()
    {
        lock (memoryGate)
        {
            if (disposed) return;
            disposed = true;
            foreach (var pair in masterMemory) DisposeQuietly(pair.Value.Image);
            foreach (var pair in displayMemory) DisposeQuietly(pair.Value.Image);
            masterMemory.Clear(); displayMemory.Clear();
            masterMemoryBytes = 0; displayMemoryBytes = 0;
        }
        if (ownsStore) store.Dispose();
        else { try { store.Flush(); } catch (ObjectDisposedException) { } }
    }
}
