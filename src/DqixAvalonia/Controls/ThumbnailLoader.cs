using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using DqixAvalonia.ViewModels;

namespace DqixAvalonia.Controls;

/// <summary>
/// Attached behavior for virtualized thumbnail tiles. It starts a request when the image enters the
/// visual tree and cancels it when the container is recycled or scrolled away.
/// </summary>
public static class ThumbnailLoader
{
    public static readonly AttachedProperty<AssetItemViewModel?> AssetProperty =
        AvaloniaProperty.RegisterAttached<Image, AssetItemViewModel?>("Asset", typeof(ThumbnailLoader));

    private static readonly AttachedProperty<CancellationTokenSource?> RequestProperty =
        AvaloniaProperty.RegisterAttached<Image, CancellationTokenSource?>("Request", typeof(ThumbnailLoader));

    private static readonly AttachedProperty<bool> HookedProperty =
        AvaloniaProperty.RegisterAttached<Image, bool>("Hooked", typeof(ThumbnailLoader));

    private static readonly AttachedProperty<bool> AttachedProperty =
        AvaloniaProperty.RegisterAttached<Image, bool>("Attached", typeof(ThumbnailLoader));

    static ThumbnailLoader()
    {
        AssetProperty.Changed.AddClassHandler<Image>((image, _) => Restart(image));
    }

    public static void SetAsset(Image image, AssetItemViewModel? value) => image.SetValue(AssetProperty, value);
    public static AssetItemViewModel? GetAsset(Image image) => image.GetValue(AssetProperty);

    private static void EnsureHooks(Image image)
    {
        if (image.GetValue(HookedProperty))
        {
            return;
        }

        image.SetValue(HookedProperty, true);
        image.AttachedToVisualTree += (_, _) =>
        {
            image.SetValue(AttachedProperty, true);
            Restart(image);
        };
        image.DetachedFromVisualTree += (_, _) =>
        {
            image.SetValue(AttachedProperty, false);
            Cancel(image);
        };
    }

    private static void Restart(Image image)
    {
        EnsureHooks(image);
        Cancel(image);
        if (!image.GetValue(AttachedProperty) && image.GetVisualRoot() is null)
        {
            return;
        }

        var asset = image.GetValue(AssetProperty);
        if (asset is null)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        image.SetValue(RequestProperty, cts);
        _ = asset.RequestThumbnailAsync(cts.Token);
    }

    private static void Cancel(Image image)
    {
        var previous = image.GetValue(RequestProperty);
        if (previous is null)
        {
            return;
        }

        image.SetValue(RequestProperty, null);
        try
        {
            previous.Cancel();
        }
        catch
        {
            // Already disposed or cancelled.
        }
        finally
        {
            previous.Dispose();
        }
    }
}
