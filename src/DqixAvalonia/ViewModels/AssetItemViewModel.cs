using Avalonia.Media.Imaging;
using DqixAvalonia.Models;
using DqixAvalonia.Services;

namespace DqixAvalonia.ViewModels;

public enum ThumbnailState
{
    None,
    Loading,
    Ready,
    Unavailable,
    Failed
}

/// <summary>
/// One browser row. Thumbnails load only when a realized row asks for them, and each request is cancellable.
/// </summary>
public sealed class AssetItemViewModel : ObservableObject
{
    private readonly IThumbnailService _thumbnails;
    private Bitmap? _thumbnail;
    private ThumbnailState _state;
    private bool _isFavorite;
    private bool _isSelected;
    private int _requestVersion;

    public AssetItemViewModel(ResourceRecord record, IThumbnailService thumbnails)
    {
        Record = record;
        _thumbnails = thumbnails;
    }

    public ResourceRecord Record { get; }
    public string Id => Record.Id;
    public string Name => Record.Name;
    public string DisplayName => string.IsNullOrEmpty(Name) ? Name : char.ToUpper(Name[0], System.Globalization.CultureInfo.InvariantCulture) + Name[1..];
    public string Subtitle => Record.Subtitle;
    public string PlaceholderGlyph => Record.PlaceholderGlyph;
    public bool HasThumbnail => _thumbnail != null;
    public bool ShowPlaceholder => _thumbnail == null;
    public Bitmap? Thumbnail => _thumbnail;

    public bool IsFavorite
    {
        get => _isFavorite;
        set => SetProperty(ref _isFavorite, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public ThumbnailState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(ShowPlaceholder));
            }
        }
    }

    public async Task RequestThumbnailAsync(CancellationToken cancellationToken)
    {
        if (_thumbnail != null || string.IsNullOrWhiteSpace(Record.ThumbnailPath))
        {
            return;
        }

        if (_state is ThumbnailState.Loading or ThumbnailState.Unavailable or ThumbnailState.Failed)
        {
            return;
        }

        var version = Interlocked.Increment(ref _requestVersion);
        var thumbnailClock = UiPerformance.StartClock();
        var thumbnailCold = UiPerformance.BeginCold("thumbnail|" + Record.Id);
        State = ThumbnailState.Loading;
        try
        {
            var result = await _thumbnails.LoadThumbnailAsync(Record.ThumbnailPath, cancellationToken);
            if (cancellationToken.IsCancellationRequested || version != _requestVersion)
            {
                return;
            }

            if (result.Image != null)
            {
                _thumbnail = result.Image;
                OnPropertyChanged(nameof(Thumbnail));
                OnPropertyChanged(nameof(HasThumbnail));
                OnPropertyChanged(nameof(ShowPlaceholder));
                State = ThumbnailState.Ready;
            }
            else
            {
                State = result.Status == ImageLoadStatus.Failed ? ThumbnailState.Failed : ThumbnailState.Unavailable;
            }
            UiPerformance.Record(Record.CategoryId, Record.CategoryId, "item", Record.Type.ToString().ToLowerInvariant(),
                Record.Extension, "preview", UiPerformance.ElapsedMs(thumbnailClock), thumbnailCold, 1,
                State.ToString().ToLowerInvariant(), Record.Name);
        }
        catch (OperationCanceledException)
        {
            if (version == _requestVersion)
            {
                State = ThumbnailState.None;
            }
            UiPerformance.Record(Record.CategoryId, Record.CategoryId, "item", Record.Type.ToString().ToLowerInvariant(),
                Record.Extension, "preview", UiPerformance.ElapsedMs(thumbnailClock), thumbnailCold, 1, "cancelled", Record.Name);
        }
        catch
        {
            if (version == _requestVersion)
            {
                State = ThumbnailState.Failed;
            }
            UiPerformance.Record(Record.CategoryId, Record.CategoryId, "item", Record.Type.ToString().ToLowerInvariant(),
                Record.Extension, "preview", UiPerformance.ElapsedMs(thumbnailClock), thumbnailCold, 1, "failed", Record.Name);
        }
    }
}
