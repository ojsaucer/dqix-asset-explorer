using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using DqixAvalonia.Models;
using SkiaSharp;

namespace DqixAvalonia.Services;

/// <summary>
/// Adapter over the existing prepared PNG thumbnail caches: TEXTURE_LIBRARY/thumbnails for texture
/// sheets and FONT_MASK_LIBRARY/masks for font glyph masks. Requests are bounded and cancellable.
/// Only visible list rows request images, so the UI never asks for every thumbnail at once.
/// </summary>
public sealed class WorkspaceThumbnailService : IThumbnailService, IDisposable
{
    private static readonly Regex LayoutOffsetPattern = new(@"x=(d+);s*y=(d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LayoutFramePattern = new(@"frame=(d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private const int ThumbnailConcurrency = 4;
    private const int PreviewConcurrency = 2;
    private const int ThumbnailCacheCapacity = 320;
    private const int PreviewCacheCapacity = 24;

    private readonly string? _workspaceRoot;
    private readonly SemaphoreSlim _thumbnailGate = new(ThumbnailConcurrency, ThumbnailConcurrency);
    private readonly SemaphoreSlim _previewGate = new(PreviewConcurrency, PreviewConcurrency);
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _thumbnailEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheEntry> _thumbnailLru = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _previewEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheEntry> _previewLru = new();
    private bool _disposed;

    public WorkspaceThumbnailService(string? workspaceRoot)
    {
        _workspaceRoot = workspaceRoot;
    }

    public Task<ImageLoadResult> LoadThumbnailAsync(string? relativePath, CancellationToken cancellationToken)
    {
        return LoadAsync(relativePath, isPreview: false, cancellationToken);
    }

    public Task<ImageLoadResult> LoadPreviewAsync(string? relativePath, CancellationToken cancellationToken)
    {
        return LoadAsync(relativePath, isPreview: true, cancellationToken);
    }

    public Task<ImageLoadResult> LoadComposedPreviewAsync(IReadOnlyList<ResourceRecord> parts, CancellationToken cancellationToken)
    {
        return LoadComposedAsync(parts, cancellationToken);
    }

    private async Task<ImageLoadResult> LoadComposedAsync(IReadOnlyList<ResourceRecord> parts, CancellationToken cancellationToken)
    {
        if (_disposed) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Image service is closed.");
        if (string.IsNullOrWhiteSpace(_workspaceRoot) || parts.Count == 0) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "No composite layers.");
        var layers = new List<(string FullPath, int X, int Y, int Width, int Height)>();
        try
        {
            foreach (var part in parts)
            {
                if (string.IsNullOrWhiteSpace(part.Layout)) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Composite layer has no layout offset.");
                var frame = LayoutFramePattern.Match(part.Layout);
                if (frame.Success && frame.Groups[1].Value != "0") continue;
                var offset = LayoutOffsetPattern.Match(part.Layout);
                if (!offset.Success || part.Width is not > 0 || part.Height is not > 0) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Composite layer has no usable offset or size.");
                var relativePath = part.PreviewPath ?? part.ThumbnailPath;
                if (string.IsNullOrWhiteSpace(relativePath)) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Composite layer has no cached image.");
                var fullPath = ResolvePath(_workspaceRoot, relativePath);
                if (!File.Exists(fullPath)) return new ImageLoadResult(null, ImageLoadStatus.Missing, "A cached composite layer image is not present.");
                var x = int.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture);
                var y = int.Parse(offset.Groups[2].Value, CultureInfo.InvariantCulture);
                layers.Add((fullPath, x, y, part.Width.Value, part.Height.Value));
            }
        }
        catch
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Composite layers could not be resolved.");
        }
        if (layers.Count == 0) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "No composite layers.");
        var width = layers.Max(layer => layer.X + layer.Width);
        var height = layers.Max(layer => layer.Y + layer.Height);
        if (width is <= 0 or > 512 || height is <= 0 or > 512) return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Composite size is outside the preview limits.");
        var cacheKey = "composite:" + string.Join("|", layers.Select(layer => $"{layer.FullPath}@{layer.X},{layer.Y}"));
        if (TryGetCached(cacheKey, isPreview: true, out var cached)) return new ImageLoadResult(cached, ImageLoadStatus.Loaded);
        try { await _previewGate.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { return new ImageLoadResult(null, ImageLoadStatus.Unavailable); }
        try
        {
            if (TryGetCached(cacheKey, isPreview: true, out cached)) return new ImageLoadResult(cached, ImageLoadStatus.Loaded);
            var bitmap = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var canvasBitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (var canvas = new SKCanvas(canvasBitmap))
                {
                    canvas.Clear(SKColors.Transparent);
                    foreach (var layer in layers)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using var layerBitmap = SKBitmap.Decode(layer.FullPath) ?? throw new InvalidOperationException("A cached composite layer image could not be decoded.");
                        using var paint = new SKPaint { FilterQuality = SKFilterQuality.None, IsAntialias = false };
                        canvas.DrawBitmap(layerBitmap, layer.X, layer.Y, paint);
                    }
                    canvas.Flush();
                }
                using var image = SKImage.FromBitmap(canvasBitmap);
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                using var stream = new MemoryStream(data.ToArray(), writable: false);
                return new Bitmap(stream);
            }, cancellationToken).ConfigureAwait(false);
            AddToCache(cacheKey, bitmap, isPreview: true);
            return new ImageLoadResult(bitmap, ImageLoadStatus.Loaded);
        }
        catch (OperationCanceledException) { return new ImageLoadResult(null, ImageLoadStatus.Unavailable); }
        catch (Exception ex) { return new ImageLoadResult(null, ImageLoadStatus.Failed, ex.Message); }
        finally { _previewGate.Release(); }
    }

    private async Task<ImageLoadResult> LoadAsync(string? relativePath, bool isPreview, CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Image service is closed.");
        }

        if (string.IsNullOrWhiteSpace(_workspaceRoot) || string.IsNullOrWhiteSpace(relativePath))
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "No image path.");
        }

        string fullPath;
        try
        {
            fullPath = ResolvePath(_workspaceRoot, relativePath);
        }
        catch
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable, "Image path is outside the prepared workspace.");
        }

        if (!File.Exists(fullPath))
        {
            return new ImageLoadResult(null, ImageLoadStatus.Missing, "The cached image file is not present.");
        }

        if (TryGetCached(fullPath, isPreview, out var cached))
        {
            return new ImageLoadResult(cached, ImageLoadStatus.Loaded);
        }

        var gate = isPreview ? _previewGate : _thumbnailGate;
        try
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable);
        }

        try
        {
            if (TryGetCached(fullPath, isPreview, out cached))
            {
                return new ImageLoadResult(cached, ImageLoadStatus.Loaded);
            }

            if (!File.Exists(fullPath))
            {
                return new ImageLoadResult(null, ImageLoadStatus.Missing, "The cached image file is not present.");
            }

            var bitmap = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bytes = File.ReadAllBytes(fullPath);
                using var stream = new MemoryStream(bytes, writable: false);
                return new Bitmap(stream);
            }, cancellationToken).ConfigureAwait(false);

            AddToCache(fullPath, bitmap, isPreview);
            return new ImageLoadResult(bitmap, ImageLoadStatus.Loaded);
        }
        catch (OperationCanceledException)
        {
            return new ImageLoadResult(null, ImageLoadStatus.Unavailable);
        }
        catch (Exception ex)
        {
            return new ImageLoadResult(null, ImageLoadStatus.Failed, ex.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    private static string ResolvePath(string root, string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Path escapes workspace root.");
        }

        return fullPath;
    }

    private bool TryGetCached(string fullPath, bool isPreview, out Bitmap? bitmap)
    {
        lock (_cacheGate)
        {
            var entries = isPreview ? _previewEntries : _thumbnailEntries;
            var lru = isPreview ? _previewLru : _thumbnailLru;
            if (entries.TryGetValue(fullPath, out var node))
            {
                lru.Remove(node);
                lru.AddFirst(node);
                bitmap = node.Value.Bitmap;
                return true;
            }
        }

        bitmap = null;
        return false;
    }

    private void AddToCache(string fullPath, Bitmap bitmap, bool isPreview)
    {
        lock (_cacheGate)
        {
            var entries = isPreview ? _previewEntries : _thumbnailEntries;
            var lru = isPreview ? _previewLru : _thumbnailLru;
            var capacity = isPreview ? PreviewCacheCapacity : ThumbnailCacheCapacity;
            if (entries.ContainsKey(fullPath))
            {
                return;
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(fullPath, bitmap));
            lru.AddFirst(node);
            entries[fullPath] = node;
            while (entries.Count > capacity && lru.Last is { } last)
            {
                lru.RemoveLast();
                entries.Remove(last.Value.Path);
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _thumbnailGate.Dispose();
        _previewGate.Dispose();
    }

    private sealed record CacheEntry(string Path, Bitmap Bitmap);
}
