using Avalonia.Media.Imaging;
using DqixAvalonia.Models;

namespace DqixAvalonia.Services;

public interface IAssetCatalogService
{
    /// <summary>
    /// Reads existing prepared-workspace catalogs on a worker thread and returns real resource records.
    /// No game parser runs in the UI assembly.
    /// </summary>
    Task<CatalogSnapshot> LoadAsync(CancellationToken cancellationToken);
}

public enum ImageLoadStatus
{
    Loaded,
    Missing,
    Failed,
    Unavailable
}

public sealed record ImageLoadResult(Bitmap? Image, ImageLoadStatus Status, string? Message = null);

/// <summary>
/// Portable abstraction over the existing thumbnail caches. The current adapter reads the prepared
/// thumbnail PNG files with bounded concurrency and a small LRU bitmap cache. A future core service
/// can implement the same interface with the shared thumbnail scheduler.
/// </summary>
public interface IThumbnailService
{
    Task<ImageLoadResult> LoadThumbnailAsync(string? relativePath, CancellationToken cancellationToken);
    Task<ImageLoadResult> LoadPreviewAsync(string? relativePath, CancellationToken cancellationToken);
    Task<ImageLoadResult> LoadComposedPreviewAsync(IReadOnlyList<ResourceRecord> parts, CancellationToken cancellationToken);
}

public sealed class WorkspaceLocation
{
    public string? Root { get; init; }
    public string? AttemptedPath { get; init; }
    public string? Error { get; init; }
    public string Source { get; init; } = "";
    public bool IsAvailable => !string.IsNullOrEmpty(Root);
}
