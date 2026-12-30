using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DqixAvalonia.Controls;
using System.Windows.Media.Media3D;
using WpfVector3D = System.Windows.Media.Media3D.Vector3D;

namespace DqixAvalonia.Views;

/// <summary>Interactive Avalonia surface for a verified assembled map scene.</summary>
public sealed class MapSceneAvaloniaView : UserControl, IDisposable
{
    private readonly DqixModelOptions _options;
    private readonly string _mapRoot;
    private readonly ModelViewport _viewport;
    private readonly TextBlock _status;
    private readonly object _sceneGate = new();
    private DqixAreaScenes.Scene? _scene;
    private DqixModelCamera? _camera;
    private CancellationTokenSource? _loadCancellation;
    private string _area = "";
    private int _generation;
    private bool _dragging;
    private bool _panning;
    private bool _disposed;
    private Point _lastPointer;

    public event Action<string>? StatusChanged;

    public MapSceneAvaloniaView(DqixModelOptions options, string mapRoot)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _mapRoot = mapRoot ?? throw new ArgumentNullException(nameof(mapRoot));
        _viewport = new ModelViewport
        {
            ClipToBounds = true,
            MinWidth = 0,
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Focusable = true
        };
        _status = new TextBlock
        {
            Text = "Select a verified map area.",
            Foreground = Brush("#A7B4C2"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var fit = new Button { Content = "Fit", Padding = new Thickness(9, 4), MinWidth = 46 };
        var reset = new Button { Content = "Reset", Padding = new Thickness(9, 4), MinWidth = 50 };
        fit.Click += (_, _) => FitCamera(resetAngle: false);
        reset.Click += (_, _) => FitCamera(resetAngle: true);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        toolbar.Children.Add(fit);
        toolbar.Children.Add(reset);
        toolbar.Children.Add(_status);
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 7, MinHeight = 0 };
        var stage = new Border
        {
            Background = Brush("#1B2029"),
            BorderBrush = Brush("#30404F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Child = _viewport,
            MinHeight = 0
        };
        root.Children.Add(stage);
        Grid.SetRow(stage, 0);
        root.Children.Add(toolbar);
        Grid.SetRow(toolbar, 1);
        Content = root;
        stage.PointerPressed += OnPointerPressed;
        stage.PointerMoved += OnPointerMoved;
        stage.PointerReleased += OnPointerReleased;
        stage.PointerCaptureLost += OnPointerCaptureLost;
        stage.PointerWheelChanged += OnPointerWheelChanged;
        _viewport.SizeChanged += (_, _) => FitCamera(resetAngle: false);
    }

    public async Task SelectAreaAsync(string area)
    {
        area = (area ?? "").Trim();
        if (area.Length == 0 || _disposed) return;
        CancellationTokenSource source;
        var generation = Interlocked.Increment(ref _generation);
        lock (_sceneGate)
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            source = new CancellationTokenSource();
            _loadCancellation = source;
            _area = area;
            SetStatus("Loading verified map scene " + area + "...");
        }

        DqixAreaScenes.Scene loaded;
        try
        {
            loaded = await Task.Run(() => DqixAreaScenes.Load(_options, area, source.Token, null), source.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            if (!_disposed && generation == Volatile.Read(ref _generation))
                SetStatus("Map scene unavailable: " + error.Message);
            return;
        }

        if (_disposed || generation != Volatile.Read(ref _generation))
        {
            loaded.Dispose();
            return;
        }
        lock (_sceneGate)
        {
            _scene?.Dispose();
            _scene = loaded;
            _camera = null;
        }
        FitCamera(resetAngle: true);
    }

    private void FitCamera(bool resetAngle)
    {
        if (_disposed) return;
        var width = Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Width));
        var height = Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Height));
        if (_viewport.Bounds.Width <= 0 || _viewport.Bounds.Height <= 0) return;
        lock (_sceneGate)
        {
            if (_scene is null) return;
            var parts = _scene.EvaluateAt(Math.Max(0, _scene.FirstVisibleTimeOfDay()), 0);
            var yaw = resetAngle || _camera is null ? DqixModelThumbnailRecipe.CanonicalYaw : _camera.Yaw;
            var pitch = resetAngle || _camera is null ? DqixModelThumbnailRecipe.CanonicalPitch : _camera.Pitch;
            var mesh = VisibleGeometryForFit(parts);
            _camera = FrameVisibleMapGeometry(mesh, yaw, pitch, width, height);
            FlowDiagnostic("map-camera-fit", $"area={_area}; viewport={width}x{height}; sceneParts={parts.Count}; fitParts={mesh.Parts.Count}; fitTriangles={mesh.Triangles}; center={_camera.Center}; radius={_camera.Radius:0.###}; distance={_camera.Distance:0.###}; yaw={_camera.Yaw:0.###}; pitch={_camera.Pitch:0.###}");
        }
        RenderCurrentFrame(width, height);
    }

    private static void FlowDiagnostic(string stage, string detail)
    {
        var path = Environment.GetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            File.AppendAllText(path, DateTime.UtcNow.ToString("O") + "\t" + stage + "\t" + detail + Environment.NewLine);
        }
        catch { }
    }

    private static DqixModelMesh VisibleGeometryForFit(IReadOnlyList<DqixModelPart> parts)
    {
        var mesh = new DqixModelMesh();
        foreach (var part in parts)
        {
            if (part is null || part.HiddenByNodeVisibility || part.Positions is null || part.Indices is null)
                continue;

            var drawableIndices = new List<int>(part.Indices.Count);
            for (var i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                var i0 = part.Indices[i];
                var i1 = part.Indices[i + 1];
                var i2 = part.Indices[i + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= part.Positions.Count || i1 >= part.Positions.Count || i2 >= part.Positions.Count)
                    continue;

                var edge1 = part.Positions[i1] - part.Positions[i0];
                var edge2 = part.Positions[i2] - part.Positions[i0];
                if (System.Windows.Media.Media3D.Vector3D.CrossProduct(edge1, edge2).LengthSquared < 1e-18)
                    continue;

                drawableIndices.Add(i0);
                drawableIndices.Add(i1);
                drawableIndices.Add(i2);
            }

            if (drawableIndices.Count == 0) continue;
            mesh.Parts.Add(new DqixModelPart
            {
                Positions = part.Positions,
                Indices = drawableIndices
            });
        }
        return mesh;
    }

    private static DqixModelCamera FrameVisibleMapGeometry(DqixModelMesh mesh, double yaw, double pitch, int width, int height)
    {
        var points = new List<System.Windows.Media.Media3D.Point3D>();
        foreach (var part in mesh.Parts)
            foreach (var index in part.Indices)
                points.Add(part.Positions[index]);
        if (points.Count == 0)
            return new DqixModelCamera { Yaw = yaw, Pitch = pitch };
        points = DqixModelCameraBounds.WithoutOutliers(points);

        var minX = points.Min(point => point.X);
        var maxX = points.Max(point => point.X);
        var minY = points.Min(point => point.Y);
        var maxY = points.Max(point => point.Y);
        var minZ = points.Min(point => point.Z);
        var maxZ = points.Max(point => point.Z);
        var center = new System.Windows.Media.Media3D.Point3D((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
        var forward = new WpfVector3D(-Math.Sin(yaw) * Math.Cos(pitch), -Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));
        forward.Normalize();
        var right = WpfVector3D.CrossProduct(forward, new WpfVector3D(0, 1, 0));
        right.Normalize();
        var up = WpfVector3D.CrossProduct(right, forward);
        up.Normalize();
        var aspect = Math.Max(0.1, Math.Max(1, width) / (double)Math.Max(1, height));
        var tanHalf = Math.Tan(45.0 * Math.PI / 360.0);
        const double targetExtent = 0.90;

        double distance = 1;
        for (var iteration = 0; iteration < 8; iteration++)
        {
            distance = RequiredMapDistance(points, center, right, up, forward, aspect, tanHalf, targetExtent);
            GetProjectedMapBounds(points, center, right, up, forward, distance, aspect, tanHalf,
                out var minScreenX, out var maxScreenX, out var minScreenY, out var maxScreenY);
            var middleX = (minScreenX + maxScreenX) * 0.5;
            var middleY = (minScreenY + maxScreenY) * 0.5;
            if (Math.Abs(middleX) < 0.002 && Math.Abs(middleY) < 0.002) break;

            var averageForward = 0.0;
            foreach (var point in points)
                averageForward += WpfVector3D.DotProduct(point - center, forward);
            var averageDepth = distance + averageForward / points.Count;
            var shiftRight = middleX * aspect * tanHalf * averageDepth;
            var shiftUp = middleY * tanHalf * averageDepth;
            center = new System.Windows.Media.Media3D.Point3D(
                center.X + right.X * shiftRight + up.X * shiftUp,
                center.Y + right.Y * shiftRight + up.Y * shiftUp,
                center.Z + right.Z * shiftRight + up.Z * shiftUp);
        }

        distance = RequiredMapDistance(points, center, right, up, forward, aspect, tanHalf, targetExtent);
        DqixModelCameraBounds.Fit(mesh, out _, out var radius);
        return new DqixModelCamera
        {
            Center = center,
            Radius = Math.Max(1e-6, radius),
            Distance = distance,
            Yaw = yaw,
            Pitch = pitch
        };
    }

    private static double RequiredMapDistance(IReadOnlyList<System.Windows.Media.Media3D.Point3D> points,
        System.Windows.Media.Media3D.Point3D center, WpfVector3D right, WpfVector3D up, WpfVector3D forward,
        double aspect, double tanHalf, double targetExtent)
    {
        var distance = 1e-3;
        foreach (var point in points)
        {
            var relative = point - center;
            var depthOffset = WpfVector3D.DotProduct(relative, forward);
            var horizontal = WpfVector3D.DotProduct(relative, right);
            var vertical = WpfVector3D.DotProduct(relative, up);
            distance = Math.Max(distance, Math.Abs(horizontal) / (targetExtent * aspect * tanHalf) - depthOffset);
            distance = Math.Max(distance, Math.Abs(vertical) / (targetExtent * tanHalf) - depthOffset);
            distance = Math.Max(distance, -depthOffset + 1e-3);
        }
        return distance * 1.01;
    }

    private static void GetProjectedMapBounds(IReadOnlyList<System.Windows.Media.Media3D.Point3D> points,
        System.Windows.Media.Media3D.Point3D center, WpfVector3D right, WpfVector3D up, WpfVector3D forward,
        double distance, double aspect, double tanHalf, out double minX, out double maxX, out double minY, out double maxY)
    {
        minX = minY = double.MaxValue;
        maxX = maxY = double.MinValue;
        foreach (var point in points)
        {
            var relative = point - center;
            var depth = Math.Max(1e-3, distance + WpfVector3D.DotProduct(relative, forward));
            var screenX = WpfVector3D.DotProduct(relative, right) / (aspect * tanHalf * depth);
            var screenY = WpfVector3D.DotProduct(relative, up) / (tanHalf * depth);
            minX = Math.Min(minX, screenX);
            maxX = Math.Max(maxX, screenX);
            minY = Math.Min(minY, screenY);
            maxY = Math.Max(maxY, screenY);
        }
    }

    private void RenderCurrentFrame(int width, int height)
    {
        if (_disposed) return;
        var generation = Interlocked.Increment(ref _generation);
        DqixAreaScenes.Scene? scene;
        DqixModelCamera? camera;
        string area;
        lock (_sceneGate)
        {
            scene = _scene;
            camera = _camera is null ? null : new DqixModelCamera
            {
                Center = _camera.Center,
                Radius = _camera.Radius,
                Distance = _camera.Distance,
                Yaw = _camera.Yaw,
                Pitch = _camera.Pitch,
                FieldOfView = _camera.FieldOfView
            };
            area = _area;
        }
        if (scene is null || camera is null) return;

        _ = Task.Run(() =>
        {
            try
            {
                DqixModelFrame frame;
                int parts;
                int triangles;
                lock (_sceneGate)
                {
                    if (!ReferenceEquals(scene, _scene)) return;
                    var sceneParts = scene.EvaluateAt(Math.Max(0, scene.FirstVisibleTimeOfDay()), 0);
                    parts = sceneParts.Count;
                    triangles = sceneParts.Sum(part => part.Indices?.Count ?? 0) / 3;
                    frame = new DqixModelFrame(width, height, 28, 32, 42);
                    DqixModelRasterizer.Render(frame, camera, sceneParts, scene.Texture,
                        DqixAreaScenes.SceneRasterOptions(false), CancellationToken.None);
                }
                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed || generation != Volatile.Read(ref _generation)) return;
                    _viewport.PresentFrame(frame.Width, frame.Height, frame.Pixels, "software",
                        "assembled verified map scene · Y-up · " + area);
                    SetStatus(area + " · " + parts.ToString("N0") + " parts · " + triangles.ToString("N0") + " triangles · drag to orbit, wheel to zoom");
                    FlowDiagnostic("map-frame-presented", $"area={area}; frame={frame.Width}x{frame.Height}; parts={parts}; triangles={triangles}; cameraRadius={camera.Radius:0.###}; cameraDistance={camera.Distance:0.###}");
                });
            }
            catch (Exception error)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_disposed && generation == Volatile.Read(ref _generation))
                        SetStatus("Map render unavailable: " + error.Message);
                });
            }
        });
    }

    private void SetStatus(string message)
    {
        _status.Text = message;
        StatusChanged?.Invoke(message);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        _dragging = point.Properties.IsLeftButtonPressed || point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
        _panning = point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
        _lastPointer = point.Position;
        if (_dragging) e.Pointer.Capture((IInputElement)sender!);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging) return;
        var position = e.GetPosition(this);
        var dx = position.X - _lastPointer.X;
        var dy = position.Y - _lastPointer.Y;
        _lastPointer = position;
        lock (_sceneGate)
        {
            if (_camera is null) return;
            if (_panning)
            {
                var forward = _camera.Center - _camera.Position;
                if (forward.LengthSquared > 1e-18) forward.Normalize();
                var right = WpfVector3D.CrossProduct(forward, new WpfVector3D(0, 1, 0));
                if (right.LengthSquared > 1e-18) right.Normalize();
                var up = WpfVector3D.CrossProduct(right, forward);
                if (up.LengthSquared > 1e-18) up.Normalize();
                var scale = 2 * _camera.Distance * Math.Tan(_camera.FieldOfView * Math.PI / 360.0) / Math.Max(1, _viewport.Bounds.Height);
                _camera.Center = new System.Windows.Media.Media3D.Point3D(
                    _camera.Center.X + (-dx * right.X + dy * up.X) * scale,
                    _camera.Center.Y + (-dx * right.Y + dy * up.Y) * scale,
                    _camera.Center.Z + (-dx * right.Z + dy * up.Z) * scale);
            }
            else _camera.Orbit(dx * 0.01, dy * 0.01);
        }
        RenderCurrentFrame(Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Width)), Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Height)));
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        _panning = false;
        e.Pointer.Capture(null);
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _dragging = false;
        _panning = false;
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        lock (_sceneGate) _camera?.Zoom(e.Delta.Y > 0 ? 0.88 : 1.14);
        RenderCurrentFrame(Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Width)), Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Height)));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Interlocked.Increment(ref _generation);
        lock (_sceneGate)
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
            _scene?.Dispose();
            _scene = null;
        }
    }

    private static IBrush Brush(string value) => new SolidColorBrush(Color.Parse(value));
}
