#if WINDOWS
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DqixAvalonia.Controls;
using DqixAvalonia.Services;

namespace DqixAvalonia.Views;

/// <summary>Interactive Avalonia surface for a verified assembled map scene.</summary>
public sealed class MapSceneAvaloniaView : UserControl, IDisposable
{
    private readonly record struct CameraPoint(double X, double Y, double Z)
    {
        public static CameraPoint operator -(CameraPoint left, CameraPoint right) => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
        public static CameraPoint operator +(CameraPoint left, CameraPoint right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
    }

    private readonly DqixModelOptions _options;
    private readonly string _mapRoot;
    private readonly ModelViewport _viewport;
    private readonly TextBlock _status;
    private readonly object _sceneGate = new();
    private readonly MapRenderTaskScheduler _renderScheduler = new();
    private readonly Dictionary<string, MapSceneCacheEntry> _sceneCache = new(StringComparer.Ordinal);
    private DqixAreaScenes.Scene? _scene;
    private string _sceneCacheIdentity = "";
    private long _sceneCacheBytes;
    private DqixModelCamera? _camera;
    private IReadOnlyList<CameraPoint> _cameraFitPoints = Array.Empty<CameraPoint>();
    private double _minimumZoomDistance;
    private readonly DqixModelMesh _renderMesh = new();
    private DqixGpuViewport? _gpuViewport;
    private TopLevel? _renderTopLevel;
    private CancellationTokenSource? _loadCancellation;
    private string _area = "";
    private int _generation;
    private bool _dragging;
    private bool _panning;
    private bool _disposed;
    private Point _lastPointer;
    private Stopwatch? _pendingFirstFrameClock;
    private bool _pendingFirstFrameCold;
    private string _pendingFirstFrameArea = "";
    private const long MapSceneCacheBudgetBytes = 256L * 1024 * 1024;
    private const int MapSceneCacheEntryLimit = 3;

    private sealed class MapSceneCacheEntry
    {
        public required string Identity { get; init; }
        public required DqixAreaScenes.Scene Scene { get; init; }
        public required long EstimatedBytes { get; init; }
        public long LastUseTicks { get; set; }
    }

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
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    public async Task SelectAreaAsync(string area)
    {
        var selectClock = UiPerformance.StartClock();
        area = (area ?? "").Trim();
        if (area.Length == 0 || _disposed) return;
        var firstFrameCold = UiPerformance.BeginCold("viewport|map|" + area);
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
        string cacheIdentity;
        bool cacheHit;
        try
        {
            (loaded, cacheIdentity, cacheHit) = await Task.Run(() => LoadOrGetCachedScene(area, source.Token), source.Token);
        }
        catch (OperationCanceledException)
        {
            UiPerformance.Record("Maps", "maps", "viewport", "map", ".nsbmd", "first frame",
                UiPerformance.ElapsedMs(selectClock), firstFrameCold, 0, "cancelled", "Area load cancelled: " + area);
            return;
        }
        catch (Exception error)
        {
            if (!_disposed && generation == Volatile.Read(ref _generation))
                SetStatus("Map scene unavailable: " + error.Message);
            UiPerformance.Record("Maps", "maps", "viewport", "map", ".nsbmd", "first frame",
                UiPerformance.ElapsedMs(selectClock), firstFrameCold, 0, "failed", error.Message);
            return;
        }

        if (_disposed || generation != Volatile.Read(ref _generation))
        {
            if (!cacheHit) loaded.Dispose();
            return;
        }
        lock (_sceneGate)
        {
            if (_scene is not null && !ReferenceEquals(_scene, loaded))
            {
                var previous = _scene;
                if (!RememberScene(_sceneCacheIdentity, previous)) previous.Dispose();
            }
            _scene = loaded;
            _sceneCacheIdentity = cacheIdentity;
            _camera = null;
            _pendingFirstFrameClock = selectClock;
            _pendingFirstFrameCold = firstFrameCold;
            _pendingFirstFrameArea = area;
        }
        FitCamera(resetAngle: true);
    }

    private (DqixAreaScenes.Scene Scene, string Identity, bool CacheHit) LoadOrGetCachedScene(string area, CancellationToken token)
    {
        string identity = MapSceneCacheIdentity(area, token);
        lock (_sceneGate)
        {
            if (_sceneCache.TryGetValue(identity, out var cached))
            {
                cached.LastUseTicks = Stopwatch.GetTimestamp();
                FlowDiagnostic("map-scene-cache", $"hit area={area}; bytes={cached.EstimatedBytes}; entries={_sceneCache.Count}");
                return (cached.Scene, identity, true);
            }
        }
        FlowDiagnostic("map-scene-cache", $"miss area={area}");
        return (DqixAreaScenes.Load(_options, area, token, null), identity, false);
    }

    private string MapSceneCacheIdentity(string area, CancellationToken token)
    {
        string codeRoot = string.IsNullOrWhiteSpace(_options.CodeDirectory) ? _options.Workspace : _options.CodeDirectory;
        var identity = new StringBuilder(area).Append('\n').Append(Path.GetFullPath(_options.Workspace)).Append('\n');
        foreach (var helper in _options.HelperHashes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            string actual = DqixModelResources.Hash(DqixModelResources.HelperFile(_options, codeRoot, helper.Key), token);
            if (!actual.Equals(helper.Value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Viewer helper changed; restart viewer: " + helper.Key);
            identity.Append(helper.Key).Append('=').Append(actual).Append('\n');
        }
        string[] converterCandidates = string.IsNullOrWhiteSpace(_options.ConverterPath)
            ? Array.Empty<string>()
            : new[] { _options.ConverterPath };
        string? converter = converterCandidates.Concat(new[] { codeRoot, _options.Workspace }
                .Where(folder => !string.IsNullOrWhiteSpace(folder))
                .SelectMany(folder => new[]
                {
                    Path.Combine(folder!, "apicula-latest-windows", "apicula.exe"),
                    Path.Combine(folder!, "apicula.exe"),
                    Path.Combine(folder!, "Runtime", "tools", "apicula-latest-windows", "apicula.exe")
                }))
            .FirstOrDefault(File.Exists);
        if (converter is null) throw new InvalidDataException("The map view cannot find its converter (apicula.exe).");
        string converterHash = DqixModelResources.Hash(converter, token);
        if (!converterHash.Equals(DqixModelResources.ConverterSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unsupported scene converter: " + converter);
        identity.Append("converter=").Append(Path.GetFullPath(converter)).Append(':').Append(converterHash).Append('\n');

        string ambl = DqixAreaScenes.ResolveAmblPath(_mapRoot, area, token)
            ?? throw new InvalidDataException("No BMBL companion for area.");
        string amdj = DqixModelResources.LocalPath(_mapRoot, area + ".amdj");
        identity.Append("ambl=").Append(Path.GetFullPath(ambl)).Append(':').Append(DqixModelResources.Hash(ambl, token)).Append('\n');
        identity.Append("amdj=").Append(Path.GetFullPath(amdj)).Append(':').Append(DqixModelResources.Hash(amdj, token));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
    }

    private bool RememberScene(string identity, DqixAreaScenes.Scene scene)
    {
        if (string.IsNullOrEmpty(identity)) return false;
        if (_sceneCache.ContainsKey(identity)) return true;
        long estimate = EstimateSceneBytes(scene);
        if (estimate <= 0 || estimate > MapSceneCacheBudgetBytes) return false;
        _sceneCache[identity] = new MapSceneCacheEntry
        {
            Identity = identity,
            Scene = scene,
            EstimatedBytes = estimate,
            LastUseTicks = Stopwatch.GetTimestamp()
        };
        _sceneCacheBytes += estimate;
        while (_sceneCache.Count > MapSceneCacheEntryLimit || _sceneCacheBytes > MapSceneCacheBudgetBytes)
        {
            var victim = _sceneCache.Values.Where(entry => !ReferenceEquals(entry.Scene, _scene))
                .OrderBy(entry => entry.LastUseTicks).FirstOrDefault();
            if (victim is null) break;
            _sceneCache.Remove(victim.Identity);
            _sceneCacheBytes -= victim.EstimatedBytes;
            victim.Scene.Dispose();
        }
        FlowDiagnostic("map-scene-cache", $"store area={scene.Area}; bytes={estimate}; retained={_sceneCacheBytes}; entries={_sceneCache.Count}");
        return _sceneCache.ContainsKey(identity);
    }

    private static long EstimateSceneBytes(DqixAreaScenes.Scene scene)
    {
        long bytes = 0;
        var parts = new HashSet<DqixModelPart>();
        var textures = new HashSet<DqixModelTexture>();
        var nativeTextures = new HashSet<DqixTextureEvidence.Texture>();
        foreach (var state in scene.States)
        {
            if (state.Part is { } part && parts.Add(part))
            {
                bytes += (long)part.Positions.Count * 24 + (long)part.UV.Count * 16
                    + (long)part.SourceUV.Count * 16 + (long)part.Indices.Count * sizeof(int)
                    + (long)part.Normals.Count * 24;
            }
            AddFrame(state.Rest);
            foreach (var frame in state.Frames.Values) AddFrame(frame);
        }
        return bytes;

        void AddFrame(DqixAreaScenes.MaterialFrame? frame)
        {
            if (frame is null) return;
            if (frame.Texture is { } texture && textures.Add(texture)) bytes += texture.Pixels.LongLength;
            if (frame.NativeTexture is { } native && nativeTextures.Add(native))
                bytes += (native.Data?.LongLength ?? 0) + (native.Extra?.LongLength ?? 0) + (native.NameBytes?.LongLength ?? 0);
            if (frame.UV is { } uv) bytes += (long)uv.Count * 16;
        }
    }

    private void FitCamera(bool resetAngle)
    {
        if (_disposed) return;
        var (width, height) = ViewportPixelSize();
        if (_viewport.Bounds.Width <= 0 || _viewport.Bounds.Height <= 0) return;
        lock (_sceneGate)
        {
            if (_scene is null) return;
            var parts = _scene.EvaluateAt(Math.Max(0, _scene.FirstVisibleTimeOfDay()), 0);
            var yaw = resetAngle || _camera is null ? DqixModelThumbnailRecipe.CanonicalYaw : _camera.Yaw;
            var pitch = resetAngle || _camera is null ? DqixModelThumbnailRecipe.CanonicalPitch : _camera.Pitch;
            var fitParts = 0;
            var fitTriangles = 0;
            var mesh = VisibleGeometryForFit(parts);
            fitParts = mesh.Parts.Count;
            fitTriangles = mesh.Triangles;
            _camera = FrameVisibleMapGeometry(mesh, yaw, pitch, width, height);
            _cameraFitPoints = MapFitPoints(mesh);
            _minimumZoomDistance = MinimumMapCameraDistance(_cameraFitPoints, _camera);
            FlowDiagnostic("map-camera-fit", $"area={_area}; viewport={width}x{height}; sceneParts={parts.Count}; fitParts={fitParts}; fitTriangles={fitTriangles}; center={_camera.Center}; radius={_camera.Radius:0.###}; distance={_camera.Distance:0.###}; yaw={_camera.Yaw:0.###}; pitch={_camera.Pitch:0.###}");
        }
        RenderCurrentFrame(width, height);
    }

    private (int Width, int Height) ViewportPixelSize()
    {
        var scaling = _renderTopLevel?.RenderScaling ?? 1.0;
        return (Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Width * scaling)),
            Math.Max(1, (int)Math.Ceiling(_viewport.Bounds.Height * scaling)));
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged -= OnRenderScalingChanged;
        _renderTopLevel = TopLevel.GetTopLevel(_viewport);
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged += OnRenderScalingChanged;
        if (_camera is null) FitCamera(resetAngle: true);
        else
        {
            var (width, height) = ViewportPixelSize();
            RenderCurrentFrame(width, height);
        }
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged -= OnRenderScalingChanged;
        _renderTopLevel = null;
    }

    private void OnRenderScalingChanged(object? sender, EventArgs e)
    {
        var (width, height) = ViewportPixelSize();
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

                var p0 = part.Positions[i0];
                var p1 = part.Positions[i1];
                var p2 = part.Positions[i2];
                var edge1X = p1.X - p0.X;
                var edge1Y = p1.Y - p0.Y;
                var edge1Z = p1.Z - p0.Z;
                var edge2X = p2.X - p0.X;
                var edge2Y = p2.Y - p0.Y;
                var edge2Z = p2.Z - p0.Z;
                var crossX = edge1Y * edge2Z - edge1Z * edge2Y;
                var crossY = edge1Z * edge2X - edge1X * edge2Z;
                var crossZ = edge1X * edge2Y - edge1Y * edge2X;
                if (crossX * crossX + crossY * crossY + crossZ * crossZ < 1e-18)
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
        var sourcePoints = mesh.Parts.SelectMany(part => part.Indices.Select(index => part.Positions[index])).ToList();
        if (sourcePoints.Count == 0)
            return new DqixModelCamera { Yaw = yaw, Pitch = pitch };
        sourcePoints = DqixModelCameraBounds.WithoutOutliers(sourcePoints);
        var points = sourcePoints.Select(point => new CameraPoint(point.X, point.Y, point.Z)).ToList();

        var minX = points.Min(point => point.X);
        var maxX = points.Max(point => point.X);
        var minY = points.Min(point => point.Y);
        var maxY = points.Max(point => point.Y);
        var minZ = points.Min(point => point.Z);
        var maxZ = points.Max(point => point.Z);
        var center = new CameraPoint((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
        var forward = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Vector(-Math.Sin(yaw) * Math.Cos(pitch), -Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch)));
        var right = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(forward, AvaloniaCameraMath.Vector(0, 1, 0)));
        var up = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(right, forward));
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
                averageForward += Dot(point - center, forward);
            var averageDepth = distance + averageForward / points.Count;
            var shiftRight = middleX * aspect * tanHalf * averageDepth;
            var shiftUp = middleY * tanHalf * averageDepth;
            center += new CameraPoint(right.X * shiftRight + up.X * shiftUp,
                right.Y * shiftRight + up.Y * shiftUp, right.Z * shiftRight + up.Z * shiftUp);
        }

        distance = RequiredMapDistance(points, center, right, up, forward, aspect, tanHalf, targetExtent);
        DqixModelCameraBounds.Fit(mesh, out _, out var radius);
        // The area viewer starts at a reading scale: retain the projected fit, then move 25%
        // closer when the camera stays outside the visible map geometry.
        var candidateDistance = distance * 0.75;
        var safeDistance = 0.0;
        foreach (var point in points)
            safeDistance = Math.Max(safeDistance, -Dot(point - center, forward));
        distance = Math.Max(candidateDistance, safeDistance + Math.Max(radius * 0.05, 1e-4));
        return new DqixModelCamera
        {
            Center = new((float)center.X, (float)center.Y, (float)center.Z),
            Radius = Math.Max(1e-6, radius),
            Distance = distance,
            Yaw = yaw,
            Pitch = pitch
        };
    }

    private static double RequiredMapDistance(IReadOnlyList<CameraPoint> points,
        CameraPoint center, Vector3 right, Vector3 up, Vector3 forward,
        double aspect, double tanHalf, double targetExtent)
    {
        var distance = 1e-3;
        foreach (var point in points)
        {
            var relative = point - center;
            var depthOffset = Dot(relative, forward);
            var horizontal = Dot(relative, right);
            var vertical = Dot(relative, up);
            distance = Math.Max(distance, Math.Abs(horizontal) / (targetExtent * aspect * tanHalf) - depthOffset);
            distance = Math.Max(distance, Math.Abs(vertical) / (targetExtent * tanHalf) - depthOffset);
            distance = Math.Max(distance, -depthOffset + 1e-3);
        }
        return distance * 1.01;
    }

    private static void GetProjectedMapBounds(IReadOnlyList<CameraPoint> points,
        CameraPoint center, Vector3 right, Vector3 up, Vector3 forward,
        double distance, double aspect, double tanHalf, out double minX, out double maxX, out double minY, out double maxY)
    {
        minX = minY = double.MaxValue;
        maxX = maxY = double.MinValue;
        foreach (var point in points)
        {
            var relative = point - center;
            var depth = Math.Max(1e-3, distance + Dot(relative, forward));
            var screenX = Dot(relative, right) / (aspect * tanHalf * depth);
            var screenY = Dot(relative, up) / (tanHalf * depth);
            minX = Math.Min(minX, screenX);
            maxX = Math.Max(maxX, screenX);
            minY = Math.Min(minY, screenY);
            maxY = Math.Max(maxY, screenY);
        }
    }

    private static double Dot(CameraPoint point, Vector3 direction) =>
        point.X * direction.X + point.Y * direction.Y + point.Z * direction.Z;

    private static IReadOnlyList<CameraPoint> MapFitPoints(DqixModelMesh mesh)
    {
        var points = mesh.Parts.SelectMany(part => part.Indices.Select(index => part.Positions[index])).ToList();
        return DqixModelCameraBounds.WithoutOutliers(points)
            .Select(point => new CameraPoint(point.X, point.Y, point.Z)).ToList();
    }

    private static double MinimumMapCameraDistance(IReadOnlyList<CameraPoint> points, DqixModelCamera camera)
    {
        // Keep a stable 8% camera-distance floor. Terrain clearance is handled by raising the
        // target as needed during the wheel step, so tall maps do not get an unusable far clamp.
        return Math.Max(1e-4, camera.Radius * 0.08);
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

        _ = Task.Factory.StartNew(() =>
        {
            try
            {
                DqixModelFrame frame;
                int parts;
                int triangles;
                var backend = "software";
                var reason = "DQIX_RENDER_BACKEND=software override";
                lock (_sceneGate)
                {
                    if (!ReferenceEquals(scene, _scene)) return;
                    var sceneParts = scene.EvaluateAt(Math.Max(0, scene.FirstVisibleTimeOfDay()), 0);
                    parts = sceneParts.Count;
                    triangles = sceneParts.Sum(part => part.Indices?.Count ?? 0) / 3;
                    frame = new DqixModelFrame(width, height, 28, 32, 42);
                    _renderMesh.Parts.Clear();
                    _renderMesh.Parts.AddRange(sceneParts);
                    var states = scene.States.Where(state => state.Part is not null).ToDictionary(state => state.Part);
                    DqixModelTexture ResolveTexture(DqixModelPart part)
                    {
                        if (!states.TryGetValue(part, out var state)) return null!;
                        if (state.Rest != null && state.Rest.Path == part.TexturePath) return state.Rest.Texture;
                        return state.Frames.Values.Where(sample => sample != null && sample.Path == part.TexturePath)
                            .Select(sample => sample.Texture).FirstOrDefault()!;
                    }
                    var raster = DqixAreaScenes.SceneRasterOptions(false);
                    var requestedKind = Dqix.Rendering.RenderBackendSelector.Resolve(null, out var backendSource);
                    var requested = requestedKind != Dqix.Rendering.RenderBackendKind.Software;
                    reason = requestedKind == Dqix.Rendering.RenderBackendKind.Auto
                        ? "automatic static map-scene preview" : backendSource + " override";
                    var gpuDrawn = false;
                    if (requested)
                    {
                        _gpuViewport ??= new DqixGpuViewport();
                        gpuDrawn = _gpuViewport.TryRenderStaticParts(_renderMesh, camera, raster,
                            ResolveTexture, frame, out _);
                        backend = gpuDrawn ? "GPU" : "software";
                        if (!gpuDrawn) reason = "GPU init/draw failed: " +
                            (!string.IsNullOrEmpty(_gpuViewport.FailureReason) ? _gpuViewport.FailureReason : _gpuViewport.FallbackReason);
                    }
                    if (!gpuDrawn && !requested)
                        DqixModelRasterizer.Render(frame, camera, sceneParts, scene.Texture,
                            raster, CancellationToken.None);
                    else if (!gpuDrawn)
                        throw new InvalidOperationException("GPU map rendering failed: " + reason);
                }
                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed || generation != Volatile.Read(ref _generation)) return;
                    _viewport.PresentFrame(frame.Width, frame.Height, frame.Pixels, backend,
                        reason + " · assembled verified map scene · Y-up · " + area);
                    if (_pendingFirstFrameClock is { } firstFrameClock
                        && StringComparer.Ordinal.Equals(_pendingFirstFrameArea, area))
                    {
                        _pendingFirstFrameClock = null;
                        UiPerformance.Record("Maps", "maps", "viewport", "map", ".nsbmd", "first frame",
                            UiPerformance.ElapsedMs(firstFrameClock), _pendingFirstFrameCold, parts, backend,
                            "area=" + area + "; reason=" + reason + "; triangles=" + triangles);
                    }
                    SetStatus(area + " · " + parts.ToString("N0") + " parts · " + triangles.ToString("N0") + " triangles · " + backend + " renderer · drag to orbit, wheel to zoom");
                    FlowDiagnostic("map-frame-presented", $"area={area}; frame={frame.Width}x{frame.Height}; backend={backend}; reason={reason}; parts={parts}; triangles={triangles}; cameraRadius={camera.Radius:0.###}; cameraDistance={camera.Distance:0.###}");
                });
            }
            catch (Exception error)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_disposed && generation == Volatile.Read(ref _generation))
                    {
                        if (_pendingFirstFrameClock is { } firstFrameClock
                            && StringComparer.Ordinal.Equals(_pendingFirstFrameArea, area))
                        {
                            _pendingFirstFrameClock = null;
                            UiPerformance.Record("Maps", "maps", "viewport", "map", ".nsbmd", "first frame",
                                UiPerformance.ElapsedMs(firstFrameClock), _pendingFirstFrameCold, 0, "failed", error.Message);
                        }
                        SetStatus("Map render unavailable: " + error.Message);
                    }
                });
            }
        }, CancellationToken.None, TaskCreationOptions.DenyChildAttach, _renderScheduler);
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
                var forward = AvaloniaCameraMath.Vector(_camera.Center.X - _camera.Position.X,
                    _camera.Center.Y - _camera.Position.Y, _camera.Center.Z - _camera.Position.Z);
                forward = AvaloniaCameraMath.Normalize(forward);
                var right = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(forward, AvaloniaCameraMath.Vector(0, 1, 0)));
                var up = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(right, forward));
                var scale = 2 * _camera.Distance * Math.Tan(_camera.FieldOfView * Math.PI / 360.0) / Math.Max(1, _viewport.Bounds.Height);
                _camera.Center = new(
                    (float)(_camera.Center.X + (-dx * right.X + dy * up.X) * scale),
                    (float)(_camera.Center.Y + (-dx * right.Y + dy * up.Y) * scale),
                    (float)(_camera.Center.Z + (-dx * right.Z + dy * up.Z) * scale));
            }
            else _camera.Orbit(dx * 0.01, dy * 0.01);
            _minimumZoomDistance = MinimumMapCameraDistance(_cameraFitPoints, _camera);
        }
        var (width, height) = ViewportPixelSize();
        RenderCurrentFrame(width, height);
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
        lock (_sceneGate)
        {
            if (_camera is not null)
            {
                // Avalonia normalizes PointerWheelEventArgs.Delta to wheel steps (normally 1
                // per notch), unlike WinForms' raw 120-unit MouseWheelEventArgs.Delta. Using
                // the WinForms divisor made every real notch almost inert. Exponentiating the
                // normalized delta keeps high-resolution partial steps smooth and makes the
                // 8% floor reachable in a handful of ordinary notches.
                var factor = Math.Pow(0.5, e.Delta.Y);
                var minimum = Math.Max(1e-4, _minimumZoomDistance);
                var maximum = Math.Max(minimum, _camera.Radius * 20.0);
                var distance = Math.Clamp(_camera.Distance * factor, minimum, maximum);
                if (_cameraFitPoints.Count > 0)
                {
                    // Keep the eye above the highest map surface. The distance floor is computed
                    // from the current target so zoom never moves the target up into the sky.
                    var terrainFloor = _cameraFitPoints.Max(point => point.Y) + Math.Max(1e-4, _camera.Radius * 0.002);
                    var eyeHeight = _camera.Center.Y + Math.Sin(_camera.Pitch) * distance;
                    if (eyeHeight < terrainFloor)
                        _camera.Center = new(_camera.Center.X, (float)(_camera.Center.Y + terrainFloor - eyeHeight), _camera.Center.Z);
                    _minimumZoomDistance = MinimumMapCameraDistance(_cameraFitPoints, _camera);
                }
                _camera.Distance = distance;
            }
        }
        var (width, height) = ViewportPixelSize();
        RenderCurrentFrame(width, height);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Interlocked.Increment(ref _generation);
        DqixGpuViewport? gpuViewport;
        lock (_sceneGate)
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
            var scenes = new HashSet<DqixAreaScenes.Scene>(_sceneCache.Values.Select(entry => entry.Scene));
            if (_scene is not null) scenes.Add(_scene);
            foreach (var scene in scenes) scene.Dispose();
            _sceneCache.Clear();
            _sceneCacheBytes = 0;
            _scene = null;
            _cameraFitPoints = Array.Empty<CameraPoint>();
            _minimumZoomDistance = 0;
            gpuViewport = _gpuViewport;
            _gpuViewport = null;
        }
        if (gpuViewport is not null)
            Task.Factory.StartNew(gpuViewport.Dispose, CancellationToken.None,
                TaskCreationOptions.DenyChildAttach, _renderScheduler).GetAwaiter().GetResult();
        _renderScheduler.Dispose();
    }

    private sealed class MapRenderTaskScheduler : TaskScheduler, IDisposable
    {
        private readonly BlockingCollection<Task> _tasks = new();
        private readonly Thread _thread;
        private bool _disposed;

        public MapRenderTaskScheduler()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "DQIX map GPU render" };
            _thread.Start();
        }

        protected override IEnumerable<Task>? GetScheduledTasks() => _tasks.ToArray();

        protected override void QueueTask(Task task)
        {
            if (_disposed) throw new InvalidOperationException("Map render scheduler is disposed.");
            _tasks.Add(task);
        }

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) =>
            Thread.CurrentThread == _thread && TryExecuteTask(task);

        private void Run()
        {
            foreach (var task in _tasks.GetConsumingEnumerable()) TryExecuteTask(task);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _tasks.CompleteAdding();
            if (Thread.CurrentThread != _thread) _thread.Join();
            _tasks.Dispose();
        }
    }

    private static IBrush Brush(string value) => new SolidColorBrush(Color.Parse(value));
}
#else
using Avalonia.Controls;
using Avalonia.Media;

namespace DqixAvalonia.Views;

/// <summary>Visible platform status for the map scene service on plain net10.0.</summary>
public sealed class MapSceneAvaloniaView : UserControl, IDisposable
{
    public event Action<string>? StatusChanged;

    public MapSceneAvaloniaView(string workspace)
    {
        Content = new TextBlock
        {
            Text = "Interactive map preview is unavailable on this target because the native map scene service still depends on the Windows adapter. The prepared workspace is open: " + workspace,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#A7B4C2")),
            Margin = new Avalonia.Thickness(12)
        };
    }

    public Task SelectAreaAsync(string area)
    {
        const string message = "Interactive map preview is unavailable on this target because the native map scene service still depends on the Windows adapter.";
        StatusChanged?.Invoke(message);
        return Task.CompletedTask;
    }

    public void Dispose() { }
}
#endif
