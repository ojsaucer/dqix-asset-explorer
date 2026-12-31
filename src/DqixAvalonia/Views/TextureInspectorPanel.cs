using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace DqixAvalonia.Views;

/// <summary>First-slice texture inspection UI backed only by DqixTextureInspector results.</summary>
public sealed class TextureInspectorPanel : UserControl
{
    private readonly TextBlock _counts;
    private readonly TextBlock _status;
    private readonly StackPanel _thumbnails;
    private readonly Border _viewerFrame;
    private readonly Canvas _imageCanvas;
    private readonly Image _image;
    private readonly TextBlock _facts;
    private readonly Button _zoomLabel;
    private DqixTextureInspectorResult? _result;
    private DqixTextureInspectorTexture? _selected;
    private DqixTextureInspectorPalette? _selectedPalette;
    private DqixTextureInspectorBinding? _selectedBinding;
    private readonly Dictionary<string, Bitmap> _bitmaps = new(StringComparer.Ordinal);
    private int _zoom = 1;
    private bool _panning;
    private Point _pointerOrigin;
    private double _panX;
    private double _panY;

    public TextureInspectorPanel(string workspace)
    {
        Background = Brush("#111720");
        _counts = Text("No verified model texture data loaded.", 11, "#A7B4C2");
        _status = Text("Select a monster with a verified model to inspect source-bound textures.", 11, "#A7B4C2");
        _thumbnails = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var thumbnailScroll = new ScrollViewer
        {
            Content = _thumbnails,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Height = 104
        };

        _image = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        _imageCanvas = new Canvas { ClipToBounds = true, MinWidth = 0, MinHeight = 0 };
        _imageCanvas.Children.Add(_image);
        _viewerFrame = new Border
        {
            Background = CheckerBrush(),
            BorderBrush = Brush("#344252"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            ClipToBounds = true,
            Child = _imageCanvas,
            MinHeight = 220
        };
        _viewerFrame.PointerPressed += OnPointerPressed;
        _viewerFrame.PointerMoved += OnPointerMoved;
        _viewerFrame.PointerReleased += OnPointerReleased;
        _viewerFrame.PointerCaptureLost += (_, _) => _panning = false;
        _viewerFrame.SizeChanged += (_, _) => ApplyImagePlacement();

        var zoomOut = SmallButton("−", () => SetZoom(Math.Max(1, _zoom - 1)));
        var zoomIn = SmallButton("+", () => SetZoom(Math.Min(8, _zoom + 1)));
        _zoomLabel = SmallButton("100%", () => SetZoom(1));
        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        zoomRow.Children.Add(zoomOut); zoomRow.Children.Add(_zoomLabel); zoomRow.Children.Add(zoomIn);
        var exportPng = SmallButton("Save PNG", () => _ = ExportPngAsync());
        var exportStored = SmallButton("Save stored bytes", () => _ = ExportStoredAsync());
        zoomRow.Children.Add(exportPng); zoomRow.Children.Add(exportStored);

        _facts = Text("Select a texture.", 11, "#D2DCE6");
        _facts.TextWrapping = TextWrapping.Wrap;
        _facts.VerticalAlignment = VerticalAlignment.Top;
        var viewerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,270"), ColumnSpacing = 10, MinHeight = 0 };
        viewerGrid.Children.Add(_viewerFrame);
        var factPanel = new Border
        {
            Background = Brush("#151D27"), BorderBrush = Brush("#30404F"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = _facts
        };
        viewerGrid.Children.Add(factPanel); Grid.SetColumn(factPanel, 1);
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), RowSpacing = 8, MinHeight = 0 };
        body.Children.Add(_counts);
        body.Children.Add(thumbnailScroll); Grid.SetRow(thumbnailScroll, 1);
        body.Children.Add(zoomRow); Grid.SetRow(zoomRow, 2);
        body.Children.Add(viewerGrid); Grid.SetRow(viewerGrid, 3);
        body.Children.Add(_status); Grid.SetRow(_status, 4);
        Content = body;
    }

    public void SetLoading(string message)
    {
        _status.Text = message;
        _counts.Text = "Inspecting verified model texture bindings…";
    }

    public void SetUnavailable(string message)
    {
        ClearBitmaps();
        _result = null;
        _selected = null;
        _thumbnails.Children.Clear();
        _image.Source = null;
        _facts.Text = "No texture facts available.";
        _counts.Text = "Material bindings: 0 · Unique textures: 0 · Unique palettes: 0";
        _status.Text = message;
    }

    public void SetResult(DqixTextureInspectorResult result)
    {
        ClearBitmaps();
        _result = result;
        _selected = null;
        _thumbnails.Children.Clear();
        _counts.Text = string.Format(CultureInfo.InvariantCulture,
            "Material bindings: {0:N0} · Unique textures: {1:N0} · Unique palettes: {2:N0}",
            result.MaterialBindingCount, result.UniqueTextureMemberCount, result.UniquePaletteCount);
        foreach (var texture in result.Textures)
        {
            var palette = PickPalette(result, texture);
            Bitmap? bitmap = DecodeBitmap(texture, palette);
            if (bitmap is not null) _bitmaps[texture.Identity] = bitmap;
            var image = new Image { Source = bitmap, Width = 72, Height = 72, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            var label = Text(texture.Name, 10, "#D2DCE6");
            label.TextWrapping = TextWrapping.Wrap;
            label.MaxWidth = 105;
            var cardContent = new StackPanel { Width = 108, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
            cardContent.Children.Add(image); cardContent.Children.Add(label);
            var card = new ToggleButton
            {
                Content = cardContent,
                IsChecked = false,
                Background = Brush("#1A222D"),
                BorderBrush = Brush("#344252"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(5)
            };
            card.Click += (_, _) => Select(texture);
            _thumbnails.Children.Add(card);
        }
        if (result.Textures.Count > 0) Select(result.Textures[0]);
        else SetUnavailable("No verified texture bindings were found for this model.");
        _status.Text = result.Textures.Count == 0 ? "No verified textures are available." : "Select a texture. Drag the viewer to pan; zoom uses integer steps from 100% to 800%.";
    }

    private static DqixTextureInspectorPalette? PickPalette(DqixTextureInspectorResult result, DqixTextureInspectorTexture texture)
    {
        var binding = result.Bindings.FirstOrDefault(item => item.State == "Verified" && item.TextureIdentity == texture.Identity && item.PaletteIdentity.Length > 0);
        if (binding is not null)
        {
            var exact = texture.Palettes.FirstOrDefault(item => item.Identity == binding.PaletteIdentity);
            if (exact is not null) return exact;
        }
        return texture.Palettes.FirstOrDefault();
    }

    private static Bitmap? DecodeBitmap(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette? palette)
    {
        var path = Path.Combine(Path.GetTempPath(), "dqix-texture-inspector-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            DqixTextureInspector.ExportPng(texture, palette, path);
            using var stream = File.OpenRead(path);
            return new Bitmap(stream);
        }
        catch { return null; }
        finally { try { File.Delete(path); } catch { } }
    }

    private void Select(DqixTextureInspectorTexture texture)
    {
        _selected = texture;
        _selectedPalette = PickPalette(_result!, texture);
        _selectedBinding = _result!.Bindings.FirstOrDefault(item => item.State == "Verified" && item.TextureIdentity == texture.Identity);
        _image.Source = _bitmaps.TryGetValue(texture.Identity, out var bitmap) ? bitmap : null;
        _zoom = 1; _panX = 0; _panY = 0; ApplyImagePlacement();
        _facts.Text = Facts(texture, _selectedPalette, _selectedBinding);
        foreach (var child in _thumbnails.Children)
        {
            if (child is ToggleButton button && button.Content is StackPanel stack && stack.Children.OfType<TextBlock>().FirstOrDefault()?.Text == texture.Name)
            {
                button.IsChecked = true;
                button.BorderBrush = Brush("#62D6AE");
                button.Background = Brush("#20372F");
            }
            else if (child is ToggleButton other)
            {
                other.IsChecked = false;
                other.BorderBrush = Brush("#344252");
                other.Background = Brush("#1A222D");
            }
        }
    }

    private static string Facts(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette? palette, DqixTextureInspectorBinding? binding)
    {
        var source = texture.Source;
        var provenance = binding is null ? "unbound" : binding.Provenance.StartsWith("rule-chosen", StringComparison.OrdinalIgnoreCase)
            || binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase) ? "rule-chosen" : "normal";
        return $"{texture.Name}\n\n{texture.Width} × {texture.Height}\nStored format: {texture.FormatCode} · {texture.FormatName}\nBit depth: {texture.BitDepth}\nPalette: {(palette is null ? "none" : palette.Name + " · " + palette.EntryCount + " entries")}\nSource: {source?.ArchivePath} ! {source?.MemberPath}\nByte offset: {source?.ByteOffset} ({source?.OffsetDomain})\nBinding: {provenance}";
    }

    private void SetZoom(int zoom)
    {
        _zoom = Math.Clamp(zoom, 1, 8);
        _zoomLabel.Content = (_zoom * 100).ToString(CultureInfo.InvariantCulture) + "%";
        ApplyImagePlacement();
    }

    private void ApplyImagePlacement()
    {
        if (_image.Source is not Bitmap bitmap) return;
        _image.Width = bitmap.PixelSize.Width * _zoom;
        _image.Height = bitmap.PixelSize.Height * _zoom;
        if (_panX == 0 && _panY == 0 && _viewerFrame.Bounds.Width > _image.Width && _viewerFrame.Bounds.Height > _image.Height)
        {
            _panX = (_viewerFrame.Bounds.Width - _image.Width) / 2;
            _panY = (_viewerFrame.Bounds.Height - _image.Height) / 2;
        }
        Canvas.SetLeft(_image, _panX);
        Canvas.SetTop(_image, _panY);
        _imageCanvas.InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_viewerFrame).Properties.IsLeftButtonPressed) return;
        _panning = true; _pointerOrigin = e.GetPosition(_viewerFrame); e.Pointer.Capture(_viewerFrame); e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_panning) return;
        var point = e.GetPosition(_viewerFrame);
        _panX += point.X - _pointerOrigin.X; _panY += point.Y - _pointerOrigin.Y; _pointerOrigin = point;
        ApplyImagePlacement();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _panning = false; e.Pointer.Capture(null);
    }

    private async Task ExportPngAsync()
    {
        if (_selected is null) return;
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _status.Text = "PNG save picker is unavailable."; return; }
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save texture PNG",
            SuggestedFileName = SafeName(_selected.Name) + ".png",
            DefaultExtension = "png",
            FileTypeChoices = new[] { new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } } }
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        DqixTextureInspector.ExportPng(_selected, _selectedPalette, path);
        _status.Text = "Saved PNG: " + Path.GetFileName(path);
    }

    private async Task ExportStoredAsync()
    {
        if (_selected is null) return;
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _status.Text = "Folder picker is unavailable."; return; }
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder for the stored texture bytes", AllowMultiple = false });
        if (folders.Count == 0 || string.IsNullOrWhiteSpace(folders[0].TryGetLocalPath())) return;
        var stem = Path.Combine(folders[0].TryGetLocalPath()!, SafeName(_selected.Name));
        var exported = DqixTextureInspector.ExportStoredBytes(_selected, stem);
        _status.Text = "Saved stored bytes: " + Path.GetFileName(exported.TexelDataPath) + " and " + Path.GetFileName(exported.ExtraDataPath);
    }

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var result = new string((value ?? "texture").Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return result.Length == 0 ? "texture" : result;
    }

    private void ClearBitmaps()
    {
        foreach (var bitmap in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
    }

    private static TextBlock Text(string value, double size, string color) => new()
    {
        Text = value, FontSize = size, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center
    };

    private static Button SmallButton(string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(8, 4), FontSize = 10 };
        button.Click += (_, _) => action();
        return button;
    }

    private static SolidColorBrush Brush(string value) => new(Color.Parse(value));

    private static IBrush CheckerBrush()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = Brush("#202832"), Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)) });
        group.Children.Add(new GeometryDrawing { Brush = Brush("#2B3540"), Geometry = new RectangleGeometry(new Rect(0, 0, 8, 8)) });
        group.Children.Add(new GeometryDrawing { Brush = Brush("#2B3540"), Geometry = new RectangleGeometry(new Rect(8, 8, 8, 8)) });
        var tile = new DrawingBrush(group) { DestinationRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute), TileMode = TileMode.Tile };
        return tile;
    }
}
