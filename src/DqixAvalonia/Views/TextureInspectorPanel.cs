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
using SkiaSharp;

namespace DqixAvalonia.Views;

/// <summary>First-slice texture inspection UI backed only by DqixTextureInspector results.</summary>
public sealed class TextureInspectorPanel : UserControl
{
    private readonly TextBlock _counts;
    private readonly TextBlock _countNote;
    private readonly TextBlock _status;
    private readonly StackPanel _thumbnails;
    private readonly Border _viewerFrame;
    private readonly Canvas _imageCanvas;
    private readonly Canvas _pixelGridCanvas;
    private readonly Canvas _uvCanvas;
    private readonly Image _image;
    private readonly TextBlock _facts;
    private readonly TextBlock _technicalFacts;
    private readonly TextBlock _pixelReadout;
    private readonly StackPanel _paletteSwatches;
    private readonly StackPanel _usedByList;
    private readonly Button _zoomLabel;
    private readonly ToggleButton _uvToggle;
    private readonly ToggleButton _pixelGridToggle;
    private readonly ToggleButton _surfaceToggle;
    private readonly Slider _uvOpacity;
    private readonly ComboBox _backgroundPicker;
    private readonly TextBox _customBackground;
    private DqixTextureInspectorResult? _result;
    private DqixTextureInspectorTexture? _selected;
    private DqixTextureInspectorPalette? _selectedPalette;
    private DqixTextureInspectorBinding? _selectedBinding;
    private readonly Dictionary<string, Bitmap> _bitmaps = new(StringComparer.Ordinal);
    private uint[] _rgbaPixels = Array.Empty<uint>();
    private double _zoomFactor = 1;
    private bool _fitPending;
    private bool _panning;
    private Point _pointerOrigin;
    private double _panX;
    private double _panY;

    public event Action<DqixTextureInspectorTexture?>? SelectedTextureChanged;
    public event Action<string>? UsedByModelSelected;
    public event Action<bool>? SurfaceHighlightChanged;
    public DqixTextureInspectorTexture? SelectedTexture => _selected;
    public bool SurfaceHighlightEnabled => _surfaceToggle.IsChecked == true;
    public int UvOutlineCount => _uvCanvas.Children.Count;
    public int ZoomLevel => (int)Math.Round(_zoomFactor, MidpointRounding.AwayFromZero);
    public bool TextureFillsDisplayBounds => _image.Stretch == Stretch.Fill;
    public double TextureDisplayWidth => _image.Width;
    public double MaximumUvOutlineWidth => _uvCanvas.Children.OfType<Avalonia.Controls.Shapes.Rectangle>()
        .Select(outline => outline.Width).DefaultIfEmpty(0).Max();

    public TextureInspectorPanel(string workspace)
    {
        Background = Brush("#111720");
        _counts = Text("No verified model texture data loaded.", 11, "#A7B4C2");
        _countNote = Text("", 10, "#8192A2");
        _status = Text("Select a monster with a verified model to inspect source-bound textures.", 11, "#A7B4C2");
        _thumbnails = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var thumbnailScroll = new ScrollViewer
        {
            Content = _thumbnails,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Height = 104
        };

        _image = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        _imageCanvas = new Canvas { ClipToBounds = true, MinWidth = 0, MinHeight = 0 };
        _imageCanvas.Children.Add(_image);
        _pixelGridCanvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        _imageCanvas.Children.Add(_pixelGridCanvas);
        _uvCanvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        _imageCanvas.Children.Add(_uvCanvas);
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
        _viewerFrame.PointerWheelChanged += OnPointerWheelChanged;
        _viewerFrame.PointerCaptureLost += (_, _) => _panning = false;
        _viewerFrame.SizeChanged += (_, _) =>
        {
            _imageCanvas.Width = Math.Max(0, _viewerFrame.Bounds.Width);
            _imageCanvas.Height = Math.Max(0, _viewerFrame.Bounds.Height);
            _pixelGridCanvas.Width = _imageCanvas.Width;
            _pixelGridCanvas.Height = _imageCanvas.Height;
            _uvCanvas.Width = _imageCanvas.Width;
            _uvCanvas.Height = _imageCanvas.Height;
            ApplyImagePlacement();
        };

        var zoomOut = SmallButton("−", () => ZoomAt(Math.Max(0.01, _zoomFactor - 1), new Point(_viewerFrame.Bounds.Width / 2, _viewerFrame.Bounds.Height / 2)));
        var zoomIn = SmallButton("+", () => ZoomAt(_zoomFactor + 1, new Point(_viewerFrame.Bounds.Width / 2, _viewerFrame.Bounds.Height / 2)));
        _zoomLabel = SmallButton("100%", SetOneToOne);
        var fit = SmallButton("Fit", FitToView);
        var oneToOne = SmallButton("1:1", SetOneToOne);
        var reset = SmallButton("Reset", ResetView);
        _uvToggle = new ToggleButton { Content = "UV overlay", Padding = new Thickness(8, 4), FontSize = 10 };
        _uvToggle.IsCheckedChanged += (_, _) => ApplyUvOverlay();
        _uvOpacity = new Slider { Minimum = 0.1, Maximum = 1.0, Value = 0.72, Width = 84, VerticalAlignment = VerticalAlignment.Center };
        _uvOpacity.PropertyChanged += (_, args) => { if (args.Property == RangeBase.ValueProperty) ApplyUvOverlay(); };
        _pixelGridToggle = new ToggleButton { Content = "Pixel grid", Padding = new Thickness(8, 4), FontSize = 10 };
        _pixelGridToggle.IsCheckedChanged += (_, _) => ApplyPixelGrid();
        _surfaceToggle = new ToggleButton { Content = "Show on Model", Padding = new Thickness(8, 4), FontSize = 10, IsChecked = false };
        _surfaceToggle.IsCheckedChanged += (_, _) => SurfaceHighlightChanged?.Invoke(_surfaceToggle.IsChecked == true);
        _backgroundPicker = new ComboBox { Width = 92, ItemsSource = new[] { "Checkerboard", "Black", "White", "Custom" }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
        _backgroundPicker.SelectionChanged += (_, _) => ApplyBackground();
        _customBackground = new TextBox { Width = 74, Text = "#202832", Watermark = "#RRGGBB", IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        var applyBackground = SmallButton("Set", ApplyBackground);
        applyBackground.IsVisible = false;
        _backgroundPicker.SelectionChanged += (_, _) =>
        {
            var custom = StringComparer.Ordinal.Equals(_backgroundPicker.SelectedItem?.ToString(), "Custom");
            _customBackground.IsVisible = custom;
            applyBackground.IsVisible = custom;
        };
        var exportPng = SmallButton("Export PNG", () => _ = ExportPngAsync());
        var exportStored = SmallButton("Export Original", () => _ = ExportStoredAsync());
        var zoomRow = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in new Control[] { zoomOut, _zoomLabel, zoomIn, fit, oneToOne, reset, _uvToggle, Text("UV opacity", 10, "#A7B4C2"), _uvOpacity,
                     _pixelGridToggle, _surfaceToggle, _backgroundPicker, _customBackground, applyBackground, exportPng, exportStored })
        {
            control.Margin = new Thickness(2);
            zoomRow.Children.Add(control);
        }

        _facts = Text("Select a texture.", 11, "#D2DCE6");
        _facts.TextWrapping = TextWrapping.Wrap;
        _facts.VerticalAlignment = VerticalAlignment.Top;
        _technicalFacts = Text("No source information.", 10, "#A7B4C2");
        _technicalFacts.TextWrapping = TextWrapping.Wrap;
        _pixelReadout = Text("Pixel: move over the texture", 10, "#A7B4C2");
        _paletteSwatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var viewerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,270"), ColumnSpacing = 10, MinHeight = 0 };
        viewerGrid.Children.Add(_viewerFrame);
        _usedByList = new StackPanel { Spacing = 3 };
        var usedByScroll = new ScrollViewer
        {
            Content = _usedByList,
            MaxHeight = 180,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var factContent = new StackPanel { Spacing = 8 };
        factContent.Children.Add(_facts);
        factContent.Children.Add(Text("Palette", 11, "#A7B4C2"));
        factContent.Children.Add(new ScrollViewer
        {
            Content = _paletteSwatches,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Height = 28
        });
        factContent.Children.Add(Text("Used by", 11, "#A7B4C2"));
        factContent.Children.Add(usedByScroll);
        factContent.Children.Add(new Expander
        {
            Header = "Source details",
            IsExpanded = false,
            Content = _technicalFacts
        });
        var factPanel = new Border
        {
            Background = Brush("#151D27"), BorderBrush = Brush("#30404F"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = factContent
        };
        viewerGrid.Children.Add(factPanel); Grid.SetColumn(factPanel, 1);
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto"), RowSpacing = 6, MinHeight = 0 };
        var countHeader = new StackPanel { Spacing = 1 };
        countHeader.Children.Add(_counts); countHeader.Children.Add(_countNote);
        body.Children.Add(countHeader);
        body.Children.Add(thumbnailScroll); Grid.SetRow(thumbnailScroll, 1);
        body.Children.Add(zoomRow); Grid.SetRow(zoomRow, 2);
        body.Children.Add(_pixelReadout); Grid.SetRow(_pixelReadout, 3);
        body.Children.Add(viewerGrid); Grid.SetRow(viewerGrid, 4);
        body.Children.Add(_status); Grid.SetRow(_status, 5);
        Content = body;
    }

    public void SetLoading(string message)
    {
        _selected = null;
        _selectedPalette = null;
        _selectedBinding = null;
        _rgbaPixels = Array.Empty<uint>();
        _result = null;
        _image.Source = null;
        _thumbnails.Children.Clear();
        _usedByList.Children.Clear();
        ClearBitmaps();
        SelectedTextureChanged?.Invoke(null);
        _status.Text = message;
        _counts.Text = "Inspecting verified model texture bindings…";
        _countNote.Text = "";
    }

    public void SetUnavailable(string message)
    {
        SetSurfaceHighlight(false);
        ClearBitmaps();
        _result = null;
        _selected = null;
        _rgbaPixels = Array.Empty<uint>();
        _thumbnails.Children.Clear();
        _image.Source = null;
        _facts.Text = "No texture facts available.";
        _technicalFacts.Text = "No source information.";
        _paletteSwatches.Children.Clear();
        SelectedTextureChanged?.Invoke(null);
        _counts.Text = "Material bindings: 0 · Unique textures: 0 · Unique palettes: 0";
        _countNote.Text = "";
        _usedByList.Children.Clear();
        _status.Text = message;
    }

    public void SetResult(DqixTextureInspectorResult result)
    {
        SetSurfaceHighlight(false);
        ClearBitmaps();
        _result = result;
        _selected = null;
        _rgbaPixels = Array.Empty<uint>();
        _zoomFactor = 1;
        _panX = 0;
        _panY = 0;
        _fitPending = true;
        _thumbnails.Children.Clear();
        _counts.Text = string.Format(CultureInfo.InvariantCulture,
            "Material bindings: {0:N0} · Unique textures: {1:N0} · Unique palettes: {2:N0}",
            result.MaterialBindingCount, result.UniqueTextureMemberCount, result.UniquePaletteCount);
        _countNote.Text = "Bindings count material uses; thumbnails count unique texture members; palettes count unique palette members.";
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
        _status.Text = result.Textures.Count == 0 ? "No verified textures are available." : "Wheel zooms around the pointer; drag to pan. Fit, 1:1 and Reset are available above.";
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
        try
        {
            var pixels = DqixTextureInspectorPixels.DecodedRgbaPixels(texture, palette);
            using var bitmap = new SKBitmap(texture.Width, texture.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            for (var y = 0; y < texture.Height; y++)
            for (var x = 0; x < texture.Width; x++)
            {
                var rgba = pixels[y * texture.Width + x];
                bitmap.SetPixel(x, y, new SKColor((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba));
            }
            using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = encoded.AsStream();
            return new Bitmap(stream);
        }
        catch { return null; }
    }

    private void Select(DqixTextureInspectorTexture texture)
    {
        _selected = texture;
        _selectedPalette = PickPalette(_result!, texture);
        _selectedBinding = _result!.Bindings.FirstOrDefault(item => item.State == "Verified" && item.TextureIdentity == texture.Identity);
        _image.Source = _bitmaps.TryGetValue(texture.Identity, out var bitmap) ? bitmap : null;
        try { _rgbaPixels = DqixTextureInspectorPixels.DecodedRgbaPixels(texture, _selectedPalette); }
        catch { _rgbaPixels = Array.Empty<uint>(); }
        // Zoom and pan are inspector-view state, so changing the selected texture keeps the
        // user's current inspection scale and position instead of silently returning to fit.
        ApplyImagePlacement();
        _facts.Text = Facts(texture, _selectedPalette, _selectedBinding);
        _technicalFacts.Text = TechnicalFacts(texture, _selectedBinding);
        UpdatePaletteSwatches();
        UpdatePixelReadout(null);
        _usedByList.Children.Clear();
        if (texture.UsedByModelIds.Count == 0)
            _usedByList.Children.Add(Text("No additional verified model links.", 10, "#8192A2"));
        else
            foreach (var modelId in texture.UsedByModelIds)
            {
                var button = SmallButton(modelId, () => UsedByModelSelected?.Invoke(modelId));
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                _usedByList.Children.Add(button);
            }
        ApplyUvOverlay();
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
        SelectedTextureChanged?.Invoke(texture);
    }

    public void SelectTextureByIdentity(string identity)
    {
        var texture = _result?.Textures.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Identity, identity));
        if (texture is not null) Select(texture);
    }

    public void SetUvOverlayForProof(bool enabled, int zoom)
    {
        _uvToggle.IsChecked = enabled;
        SetZoom(zoom);
        ApplyUvOverlay();
    }

    public void SetSurfaceHighlight(bool enabled) => _surfaceToggle.IsChecked = enabled;

    private void ApplyUvOverlay()
    {
        _uvCanvas.Children.Clear();
        if (_uvToggle.IsChecked != true || _selected is null || _result is null) return;
        var alpha = (byte)Math.Clamp((int)Math.Round(_uvOpacity.Value * 255), 0, 255);
        var pen = new SolidColorBrush(Color.FromArgb(alpha, 0x62, 0xE6, 0xBC));
        foreach (var triangle in _result.UvTriangles.Where(item => StringComparer.Ordinal.Equals(item.TextureIdentity, _selected.Identity)))
        {
            var x = _panX + triangle.MinU * _zoomFactor;
            var y = _panY + triangle.MinV * _zoomFactor;
            var width = Math.Max(1, (triangle.MaxU - triangle.MinU) * _zoomFactor);
            var height = Math.Max(1, (triangle.MaxV - triangle.MinV) * _zoomFactor);
            var outline = new Avalonia.Controls.Shapes.Rectangle
            {
                Width = width, Height = height, Fill = Brushes.Transparent,
                Stroke = pen, StrokeThickness = 1, IsHitTestVisible = false
            };
            Canvas.SetLeft(outline, x); Canvas.SetTop(outline, y);
            _uvCanvas.Children.Add(outline);
        }
    }

    private void UpdatePaletteSwatches()
    {
        _paletteSwatches.Children.Clear();
        if (_selectedPalette is null || _selectedPalette.RgbaEntries.Length == 0)
        {
            _paletteSwatches.Children.Add(Text("No verified palette entries.", 10, "#8192A2"));
            return;
        }
        for (var i = 0; i < _selectedPalette.RgbaEntries.Length; i++)
        {
            var rgba = _selectedPalette.RgbaEntries[i];
            var r = (byte)(rgba >> 24); var g = (byte)(rgba >> 16); var b = (byte)(rgba >> 8); var a = (byte)rgba;
            var swatch = new Border
            {
                Width = 18,
                Height = 18,
                Background = new SolidColorBrush(Color.FromArgb(a, r, g, b)),
                BorderBrush = Brush("#526170"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2)
            };
            ToolTip.SetTip(swatch, $"{_selectedPalette.Name} · index {i} · #{r:X2}{g:X2}{b:X2}{a:X2}");
            _paletteSwatches.Children.Add(swatch);
        }
    }

    private void UpdatePixelReadout(Point? viewPoint)
    {
        if (_selected is null || viewPoint is null || _zoomFactor <= 0)
        {
            _pixelReadout.Text = "Pixel: move over the texture";
            return;
        }
        var x = (int)Math.Floor((viewPoint.Value.X - _panX) / _zoomFactor);
        var y = (int)Math.Floor((viewPoint.Value.Y - _panY) / _zoomFactor);
        if (x < 0 || y < 0 || x >= _selected.Width || y >= _selected.Height || _rgbaPixels.Length != _selected.Width * _selected.Height)
        {
            _pixelReadout.Text = "Pixel: outside texture";
            return;
        }
        var rgba = _rgbaPixels[y * _selected.Width + x];
        var r = (byte)(rgba >> 24); var g = (byte)(rgba >> 16); var b = (byte)(rgba >> 8); var a = (byte)rgba;
        var paletteIndex = DqixTextureInspectorPixels.PaletteIndexAt(_selected, x, y);
        _pixelReadout.Text = $"Pixel {x}, {y} · RGBA {r}, {g}, {b}, {a} · #{r:X2}{g:X2}{b:X2}{a:X2}"
            + (paletteIndex is int index ? $" · Palette index {index}" : "");
    }

    private static string Facts(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette? palette, DqixTextureInspectorBinding? binding)
    {
        var provenance = binding is null ? "unbound" : binding.Provenance.StartsWith("rule-chosen", StringComparison.OrdinalIgnoreCase)
            || binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase) ? "rule-chosen" : "normal";
        return $"{texture.Name}\n{texture.Width} × {texture.Height}\nStored format: {texture.FormatCode} · {texture.FormatName}\nBit depth: {texture.BitDepth}\nPalette: {(palette is null ? "none" : palette.Name + " · " + palette.EntryCount + " entries")}\nBinding: {provenance}";
    }

    private static string TechnicalFacts(DqixTextureInspectorTexture texture, DqixTextureInspectorBinding? binding)
    {
        var source = texture.Source;
        var palette = binding?.PaletteSource;
        var provenance = binding is null ? "unbound" : binding.Provenance.StartsWith("rule-chosen", StringComparison.OrdinalIgnoreCase)
            || binding.Provenance.Contains("rule", StringComparison.OrdinalIgnoreCase) ? "rule-chosen" : "normal";
        return $"Texture source: {source?.ArchivePath} ! {source?.MemberPath}\nTexture byte offset: {source?.ByteOffset} ({source?.OffsetDomain})\nPalette source: {palette?.ArchivePath} ! {palette?.MemberPath}\nPalette byte offset: {palette?.ByteOffset} ({palette?.OffsetDomain})\nBinding: {provenance}";
    }

    private void SetZoom(int zoom)
    {
        var center = new Point(_viewerFrame.Bounds.Width / 2, _viewerFrame.Bounds.Height / 2);
        ZoomAt(Math.Max(0.01, zoom), center);
    }

    private void ZoomAt(double nextZoom, Point viewPoint)
    {
        if (double.IsNaN(nextZoom) || double.IsInfinity(nextZoom)) return;
        nextZoom = Math.Clamp(nextZoom, 0.01, 16384);
        if (Math.Abs(nextZoom - _zoomFactor) < 1e-12) return;
        var imageX = (viewPoint.X - _panX) / _zoomFactor;
        var imageY = (viewPoint.Y - _panY) / _zoomFactor;
        _panX = viewPoint.X - imageX * nextZoom;
        _panY = viewPoint.Y - imageY * nextZoom;
        _zoomFactor = nextZoom;
        _fitPending = false;
        ApplyImagePlacement();
    }

    private void FitToView()
    {
        if (_selected is null || _viewerFrame.Bounds.Width <= 0 || _viewerFrame.Bounds.Height <= 0) { _fitPending = true; return; }
        var width = Math.Max(1, _viewerFrame.Bounds.Width - 8);
        var height = Math.Max(1, _viewerFrame.Bounds.Height - 8);
        _zoomFactor = Math.Min(width / (double)_selected.Width, height / (double)_selected.Height);
        _panX = (_viewerFrame.Bounds.Width - _selected.Width * _zoomFactor) / 2;
        _panY = (_viewerFrame.Bounds.Height - _selected.Height * _zoomFactor) / 2;
        _fitPending = false;
        ApplyImagePlacement();
    }

    private void SetOneToOne()
    {
        _zoomFactor = 1;
        _fitPending = false;
        if (_selected is not null)
        {
            _panX = (_viewerFrame.Bounds.Width - _selected.Width) / 2;
            _panY = (_viewerFrame.Bounds.Height - _selected.Height) / 2;
        }
        ApplyImagePlacement();
    }

    private void ResetView()
    {
        _zoomFactor = 1;
        _panX = 0;
        _panY = 0;
        _fitPending = false;
        ApplyImagePlacement();
    }

    private void ApplyImagePlacement()
    {
        if (_image.Source is not Bitmap bitmap) return;
        if (_fitPending && _viewerFrame.Bounds.Width > 0 && _viewerFrame.Bounds.Height > 0 && _selected is not null)
        {
            _zoomFactor = Math.Min(Math.Max(1, _viewerFrame.Bounds.Width - 8) / (double)bitmap.PixelSize.Width,
                Math.Max(1, _viewerFrame.Bounds.Height - 8) / (double)bitmap.PixelSize.Height);
            _panX = (_viewerFrame.Bounds.Width - bitmap.PixelSize.Width * _zoomFactor) / 2;
            _panY = (_viewerFrame.Bounds.Height - bitmap.PixelSize.Height * _zoomFactor) / 2;
            _fitPending = false;
        }
        _image.Width = bitmap.PixelSize.Width * _zoomFactor;
        _image.Height = bitmap.PixelSize.Height * _zoomFactor;
        _zoomLabel.Content = (_zoomFactor * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        Canvas.SetLeft(_image, _panX);
        Canvas.SetTop(_image, _panY);
        Canvas.SetLeft(_uvCanvas, 0);
        Canvas.SetTop(_uvCanvas, 0);
        _imageCanvas.InvalidateVisual();
        ApplyUvOverlay();
        ApplyPixelGrid();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_viewerFrame).Properties.IsLeftButtonPressed) return;
        _panning = true; _pointerOrigin = e.GetPosition(_viewerFrame); e.Pointer.Capture(_viewerFrame); e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(_viewerFrame);
        if (_panning)
        {
            _panX += point.X - _pointerOrigin.X; _panY += point.Y - _pointerOrigin.Y; _pointerOrigin = point;
            ApplyImagePlacement();
        }
        UpdatePixelReadout(point);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _panning = false; e.Pointer.Capture(null);
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0) return;
        var anchor = e.GetPosition(_viewerFrame);
        ZoomAt(_zoomFactor * Math.Pow(1.2, Math.Clamp(e.Delta.Y, -4, 4)), anchor);
        e.Handled = true;
    }

    private void ApplyBackground()
    {
        var choice = _backgroundPicker.SelectedItem?.ToString();
        if (choice == "Black") _viewerFrame.Background = Brushes.Black;
        else if (choice == "White") _viewerFrame.Background = Brushes.White;
        else if (choice == "Custom")
        {
            try { _viewerFrame.Background = new SolidColorBrush(Color.Parse(_customBackground.Text ?? "#202832")); }
            catch (FormatException) { _status.Text = "Custom background needs a valid color such as #202832."; }
        }
        else _viewerFrame.Background = CheckerBrush();
    }

    private void ApplyPixelGrid()
    {
        _pixelGridCanvas.Children.Clear();
        if (_pixelGridToggle.IsChecked != true || _selected is null || _zoomFactor < 2 || _viewerFrame.Bounds.Width <= 0 || _viewerFrame.Bounds.Height <= 0) return;
        var pen = new SolidColorBrush(Color.FromArgb(72, 0xA7, 0xC2, 0xD7));
        var startX = Math.Max(0, (int)Math.Ceiling(-_panX / _zoomFactor));
        var endX = Math.Min(_selected.Width, (int)Math.Floor((_viewerFrame.Bounds.Width - _panX) / _zoomFactor));
        var startY = Math.Max(0, (int)Math.Ceiling(-_panY / _zoomFactor));
        var endY = Math.Min(_selected.Height, (int)Math.Floor((_viewerFrame.Bounds.Height - _panY) / _zoomFactor));
        if ((endX - startX) + (endY - startY) > 2500) return;
        for (var x = startX; x <= endX; x++)
        {
            var line = new Avalonia.Controls.Shapes.Line { StartPoint = new Point(_panX + x * _zoomFactor, 0), EndPoint = new Point(_panX + x * _zoomFactor, _viewerFrame.Bounds.Height), Stroke = pen, StrokeThickness = 0.5 };
            _pixelGridCanvas.Children.Add(line);
        }
        for (var y = startY; y <= endY; y++)
        {
            var line = new Avalonia.Controls.Shapes.Line { StartPoint = new Point(0, _panY + y * _zoomFactor), EndPoint = new Point(_viewerFrame.Bounds.Width, _panY + y * _zoomFactor), Stroke = pen, StrokeThickness = 0.5 };
            _pixelGridCanvas.Children.Add(line);
        }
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
#if WINDOWS
        DqixTextureInspector.ExportPng(_selected, _selectedPalette, path);
        _status.Text = "Saved PNG: " + Path.GetFileName(path);
#else
        try
        {
            var pixels = DqixTextureInspectorPixels.DecodedRgbaPixels(_selected, _selectedPalette);
            using var bitmap = new SKBitmap(_selected.Width, _selected.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            for (var y = 0; y < _selected.Height; y++)
            for (var x = 0; x < _selected.Width; x++)
            {
                var rgba = pixels[y * _selected.Width + x];
                bitmap.SetPixel(x, y, new SKColor((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba));
            }
            using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(path);
            encoded.SaveTo(output);
        }
        catch (Exception error) { _status.Text = "Texture PNG export failed: " + error.GetBaseException().Message; return; }
        _status.Text = "Saved PNG: " + Path.GetFileName(path);
#endif
    }

    private async Task ExportStoredAsync()
    {
        if (_selected is null) return;
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _status.Text = "Folder picker is unavailable."; return; }
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder for the stored texture bytes", AllowMultiple = false });
        if (folders.Count == 0 || string.IsNullOrWhiteSpace(folders[0].TryGetLocalPath())) return;
        var stem = Path.Combine(folders[0].TryGetLocalPath()!, SafeName(_selected.Name));
#if WINDOWS
        var exported = DqixTextureInspector.ExportStoredBytes(_selected, stem);
        _status.Text = "Saved stored bytes: " + Path.GetFileName(exported.TexelDataPath) + " and " + Path.GetFileName(exported.ExtraDataPath);
#else
        var dataPath = stem + ".texel.bin";
        var extraPath = stem + ".extra.bin";
        try
        {
            File.WriteAllBytes(dataPath, _selected.NativeData);
            File.WriteAllBytes(extraPath, _selected.NativeExtra ?? Array.Empty<byte>());
            _status.Text = "Saved stored bytes: " + Path.GetFileName(dataPath) + " and " + Path.GetFileName(extraPath);
        }
        catch (Exception error) { _status.Text = "Stored texture export failed: " + error.GetBaseException().Message; }
#endif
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

/// <summary>Outline-only overlay for the mesh parts bound to the selected texture.</summary>
public sealed class ModelSurfaceHighlightOverlay : Control
{
    private readonly List<(Point A, Point B)> _edges = new();
    private static readonly Pen ShadowPen = new(new SolidColorBrush(Color.Parse("#C00B1118")), 2.4);
    private static readonly Pen MintPen = new(new SolidColorBrush(Color.Parse("#E862E6BC")), 1.15);
    public int ProjectedEdgeCount => _edges.Count;

    public void Update(DqixModelMesh? mesh, DqixModelCamera? camera, ISet<int> materialIndices)
    {
        _edges.Clear();
        if (mesh is null || camera is null || materialIndices.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            InvalidateVisual();
            return;
        }

        var eyePoint = camera.Position;
        var eye = new System.Numerics.Vector3((float)eyePoint.X, (float)eyePoint.Y, (float)eyePoint.Z);
        var center = new System.Numerics.Vector3((float)camera.Center.X, (float)camera.Center.Y, (float)camera.Center.Z);
        var forward = System.Numerics.Vector3.Normalize(center - eye);
        var right = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(forward, System.Numerics.Vector3.UnitY));
        var up = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(right, forward));
        if (forward.LengthSquared() < 1e-12f || right.LengthSquared() < 1e-12f || up.LengthSquared() < 1e-12f) return;
        var aspect = Bounds.Width / Bounds.Height;
        var tanHalf = Math.Tan(camera.FieldOfView * Math.PI / 360.0);
        var uniqueEdges = new HashSet<(int Part, int A, int B)>();

        for (var partIndex = 0; partIndex < mesh.Parts.Count; partIndex++)
        {
            var part = mesh.Parts[partIndex];
            if (part is null || part.HiddenByNodeVisibility || !materialIndices.Contains(part.MaterialIndex)
                || part.Positions is null || part.Indices is null) continue;
            for (var i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                var a = part.Indices[i]; var b = part.Indices[i + 1]; var c = part.Indices[i + 2];
                AddEdge(partIndex, part, a, b);
                AddEdge(partIndex, part, b, c);
                AddEdge(partIndex, part, c, a);
            }
        }
        InvalidateVisual();

        void AddEdge(int partIndex, DqixModelPart part, int a, int b)
        {
            if ((uint)a >= (uint)part.Positions.Count || (uint)b >= (uint)part.Positions.Count) return;
            var low = Math.Min(a, b); var high = Math.Max(a, b);
            if (!uniqueEdges.Add((partIndex, low, high))) return;
            var pointA = part.Positions[a];
            var pointB = part.Positions[b];
            if (!Project(pointA.X, pointA.Y, pointA.Z, out var start) || !Project(pointB.X, pointB.Y, pointB.Z, out var end)) return;
            if (start.X < -1 || start.Y < -1 || start.X > Bounds.Width + 1 || start.Y > Bounds.Height + 1
                || end.X < -1 || end.Y < -1 || end.X > Bounds.Width + 1 || end.Y > Bounds.Height + 1) return;
            _edges.Add((start, end));
        }

        bool Project(double px, double py, double pz, out Point projected)
        {
            var relative = new System.Numerics.Vector3((float)px, (float)py, (float)pz) - eye;
            var depth = System.Numerics.Vector3.Dot(relative, forward);
            if (depth <= 1e-4f) { projected = default; return false; }
            var x = System.Numerics.Vector3.Dot(relative, right) / (aspect * tanHalf * depth);
            var y = System.Numerics.Vector3.Dot(relative, up) / (tanHalf * depth);
            projected = new Point((x * .5 + .5) * Bounds.Width, (.5 - y * .5) * Bounds.Height);
            return true;
        }
    }

    public override void Render(DrawingContext context)
    {
        foreach (var edge in _edges)
        {
            context.DrawLine(ShadowPen, edge.A, edge.B);
            context.DrawLine(MintPen, edge.A, edge.B);
        }
    }
}
