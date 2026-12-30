using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dqix.Working;
using DqixAvalonia.Controls;
using WpfVector3D = System.Windows.Media.Media3D.Vector3D;

namespace DqixAvalonia.Views;

/// <summary>Avalonia-only monster preview and animation-resource view.</summary>
public sealed class MonsterWorkflowNativeHost : UserControl
{
    private static readonly object FlowDiagnosticGate = new();
    private readonly DqixSemanticIndex _semanticIndex;
    private readonly DqixModelBrowser _modelBrowser;
    private readonly ModelViewport _viewport;
    private readonly TextBlock _heading;
    private readonly TextBlock _selectionNote;
    private readonly ComboBox _clipPicker;
    private readonly Slider _frameSlider;
    private readonly TextBlock _frameLabel;
    private readonly ComboBox _speedPicker;
    private readonly ToggleButton _loopToggle;
    private readonly ToggleButton _lightingToggle;
    private readonly ToggleButton _wireframeToggle;
    private readonly ToggleButton _texturesToggle;
    private readonly Button _playButton;
    private readonly Button _pauseButton;
    private readonly ListBox _animationList;
    private readonly Grid _pageGrid;
    private DqixSemanticEntity? _selectedEntity;
    private string _pendingEntityId = "";
    private string _pendingModelCode = "";
    private string _selectedContextId = "";
    private bool _showAnimationList;
    private bool _updatingControls;
    private bool _dragging;
    private bool _panDrag;
    private Point _lastPointer;
    private bool _disposed;

    public string SelectedModelCode => _selectedEntity?.FindResourceByRole("model") is { } model
        ? Path.GetFileNameWithoutExtension(DqixSemanticEntity.FileNameOf(model.RelativePath))
        : "";
    public int RenderedPartCount => _modelBrowser.CurrentResult?.Mesh?.Parts.Count ?? 0;
    public int RenderedTextureCount => _modelBrowser.CurrentResult?.Mesh?.Parts
        .Select(part => part.TexturePath).Where(path => !string.IsNullOrWhiteSpace(path))
        .Distinct(StringComparer.OrdinalIgnoreCase).Count() ?? 0;

    public MonsterWorkflowNativeHost(DqixModelBrowser browser, string workspace)
    {
        _modelBrowser = browser ?? throw new ArgumentNullException(nameof(browser));
        _semanticIndex = DqixSemanticIndex.Load(workspace, "");

        _viewport = new ModelViewport
        {
            ClipToBounds = true,
            MinWidth = 0,
            MinHeight = 0,
            Focusable = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _viewport.SizeChanged += (_, _) => FitCameraToThumbnailRecipe(resetAngle: false);
        _heading = NewText("Loading verified monster data...", 16, FontWeight.SemiBold);
        _selectionNote = NewText(_semanticIndex.StatusMessage, 11, FontWeight.Normal);
        _selectionNote.Foreground = Brush("#A7B4C2");
        _selectionNote.TextWrapping = TextWrapping.Wrap;

        _clipPicker = new ComboBox { MinWidth = 120, MaxWidth = 205, PlaceholderText = "No clips" };
        _frameSlider = new Slider { Minimum = 0, Maximum = 0, Width = 112, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        _frameLabel = NewText("0 / 0", 10, FontWeight.Normal);
        _frameLabel.Foreground = Brush("#A7B4C2");
        _speedPicker = new ComboBox { Width = 52, IsEnabled = false, SelectedIndex = 1 };
        foreach (var speed in new[] { "0.5x", "1x", "2x", "4x", "8x" }) _speedPicker.Items.Add(speed);
        _loopToggle = Toggle("Loop");
        _lightingToggle = Toggle("Lighting");
        _wireframeToggle = Toggle("Wireframe");
        _texturesToggle = Toggle("Textures");
        _playButton = Button("Play");
        _pauseButton = Button("Pause");
        _animationList = new ListBox { MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };

        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        toolbar.Children.Add(Button("Fit", () => _modelBrowser.Fit()));
        toolbar.Children.Add(Button("Reset", AlignCameraToThumbnailRecipe));
        toolbar.Children.Add(_clipPicker);
        toolbar.Children.Add(_playButton);
        toolbar.Children.Add(_pauseButton);
        toolbar.Children.Add(_frameSlider);
        toolbar.Children.Add(_frameLabel);
        toolbar.Children.Add(_speedPicker);
        toolbar.Children.Add(_loopToggle);
        toolbar.Children.Add(_lightingToggle);
        toolbar.Children.Add(_wireframeToggle);
        toolbar.Children.Add(_texturesToggle);

        var preview = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8, MinHeight = 0 };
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
        stage.PointerPressed += OnPointerPressed;
        stage.PointerMoved += OnPointerMoved;
        stage.PointerReleased += OnPointerReleased;
        stage.PointerCaptureLost += OnPointerCaptureLost;
        stage.PointerWheelChanged += OnPointerWheelChanged;
        preview.Children.Add(stage);
        Grid.SetRow(stage, 0);
        preview.Children.Add(toolbar);
        Grid.SetRow(toolbar, 1);

        var animationPage = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8, MinHeight = 0 };
        animationPage.Children.Add(NewText("Animation clips loaded from the selected verified model.", 11, FontWeight.Normal));
        Grid.SetRow(_animationList, 1);
        animationPage.Children.Add(_animationList);

        _pageGrid = new Grid { MinHeight = 0 };
        _pageGrid.Children.Add(preview);
        _pageGrid.Children.Add(animationPage);
        preview.Name = "MonsterPreviewPage";
        animationPage.Name = "MonsterAnimationsPage";

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), RowSpacing = 7, MinHeight = 0, ClipToBounds = true };
        root.Children.Add(_heading);
        Grid.SetRow(_heading, 0);
        root.Children.Add(_selectionNote);
        Grid.SetRow(_selectionNote, 1);
        root.Children.Add(_pageGrid);
        Grid.SetRow(_pageGrid, 2);
        Content = root;

        _modelBrowser.FrameRendered += OnFrameRendered;
        _modelBrowser.ModelLoaded += OnModelLoaded;
        _modelBrowser.SelectionChanged += OnModelSelectionChanged;
        _modelBrowser.IndexReadyChanged += OnIndexReady;
        _modelBrowser.UseSelectedTextureOnly(false);
        _modelBrowser.ShowAnimationsPanel = false;
        _clipPicker.SelectionChanged += (_, _) => SelectPickedClip();
        _playButton.Click += (_, _) => PlaySelectedClip();
        _pauseButton.Click += (_, _) => _modelBrowser.PauseAnimation();
        _loopToggle.IsChecked = _modelBrowser.Loop;
        _loopToggle.IsCheckedChanged += (_, _) => _modelBrowser.Loop = _loopToggle.IsChecked == true;
        _lightingToggle.IsChecked = _modelBrowser.Lighting;
        _lightingToggle.IsCheckedChanged += (_, _) => _modelBrowser.Lighting = _lightingToggle.IsChecked == true;
        _wireframeToggle.IsChecked = _modelBrowser.Wireframe;
        _wireframeToggle.IsCheckedChanged += (_, _) => _modelBrowser.Wireframe = _wireframeToggle.IsChecked == true;
        _texturesToggle.IsChecked = _modelBrowser.Textures;
        _texturesToggle.IsCheckedChanged += (_, _) => _modelBrowser.Textures = _texturesToggle.IsChecked == true;
        _frameSlider.ValueChanged += (_, _) =>
        {
            if (_updatingControls || !_frameSlider.IsEnabled) return;
            _modelBrowser.ScrubAnimation((int)Math.Round(_frameSlider.Value));
            UpdateFrameReadout();
        };
        _animationList.SelectionChanged += (_, _) =>
        {
            if (_animationList.SelectedItem is ClipChoice clip)
            {
                _clipPicker.SelectedItem = clip;
                _modelBrowser.SelectClip(clip.Name);
                UpdateFrameControls();
            }
        };
        _pageGrid.Children[1].IsVisible = false;

        if (_modelBrowser.IndexReady) OnIndexReady();
        else _modelBrowser.StartIndex();
    }

    public void SelectMonsterEntity(string? entityId)
    {
        _pendingModelCode = "";
        _pendingEntityId = entityId ?? "";
        _selectedEntity = _semanticIndex.Get(_pendingEntityId);
        FlowDiagnostic("monster-selection", $"id={_pendingEntityId}; found={_selectedEntity is not null}; entityType={_selectedEntity?.EntityType ?? "unknown"}; indexLoaded={_semanticIndex.IsLoaded}; rendererIndexReady={_modelBrowser.IndexReady}");
        _selectedContextId = "";
        if (_selectedEntity is null || !StringComparer.OrdinalIgnoreCase.Equals(_selectedEntity.EntityType, "monster"))
        {
            _heading.Text = "Select a monster";
            _selectionNote.Text = _semanticIndex.IsLoaded
                ? "The selected catalog row has no matching monster entity in the verified semantic index."
                : "Monster data unavailable: " + _semanticIndex.StatusMessage;
            _clipPicker.Items.Clear();
            _animationList.Items.Clear();
            return;
        }

        var label = _semanticIndex.EntityLabel(_selectedEntity, "en", DqixSemanticNameMode.InGame);
        _heading.Text = label;
        var resource = BodyModelResource(_selectedEntity);
        FlowDiagnostic("monster-body-resource", resource is null
            ? "verified model resource=none"
            : $"verified model path={resource.RelativePath}; resourceId={resource.ResourceId}; sha256={EvidenceSha256(resource.EvidenceRecord)}");
        _selectionNote.Text = resource is null
            ? "No verified body model resource is recorded for this monster."
            : "Verified body model: " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " · resolving renderer context...";
        _modelBrowser.ClearClip();
        _clipPicker.Items.Clear();
        _animationList.Items.Clear();
        if (_modelBrowser.IndexReady) SelectVerifiedBodyModel();
    }

    public void SelectModelCode(string? modelCode)
    {
        _pendingEntityId = "";
        _selectedEntity = null;
        _pendingModelCode = Path.GetFileNameWithoutExtension(modelCode ?? "").Trim();
        _selectedContextId = "";
        _modelBrowser.ClearClip();
        _clipPicker.Items.Clear();
        _animationList.Items.Clear();
        if (_pendingModelCode.Length == 0)
        {
            _heading.Text = "Select a model";
            _selectionNote.Text = "Choose a verified model row to preview its scene.";
            return;
        }
        _heading.Text = "Model " + _pendingModelCode;
        _selectionNote.Text = _modelBrowser.IndexFailed
            ? "Model index unavailable: " + (_modelBrowser.LastError ?? "the verified renderer index could not be read")
            : "Resolving the verified model context...";
        if (_modelBrowser.IndexReady) SelectCatalogModel();
    }

    public void ShowAnimationList(bool visible)
    {
        _showAnimationList = visible;
        if (_pageGrid.Children.Count > 1)
        {
            _pageGrid.Children[0].IsVisible = !visible;
            _pageGrid.Children[1].IsVisible = visible;
        }
    }

    public void DisposeWorkflow()
    {
        if (_disposed) return;
        _disposed = true;
        _modelBrowser.FrameRendered -= OnFrameRendered;
        _modelBrowser.ModelLoaded -= OnModelLoaded;
        _modelBrowser.SelectionChanged -= OnModelSelectionChanged;
        _modelBrowser.IndexReadyChanged -= OnIndexReady;
    }

    public void ShowStatusMessage(string message) => _selectionNote.Text = message ?? "";

    private void OnIndexReady()
    {
        if (Dispatcher.UIThread.CheckAccess()) SelectPendingModel();
        else Dispatcher.UIThread.Post(SelectPendingModel);
    }

    private void SelectPendingModel()
    {
        if (_pendingModelCode.Length > 0) SelectCatalogModel();
        else SelectVerifiedBodyModel();
    }

    private void SelectCatalogModel()
    {
        if (_modelBrowser.Index is null || _pendingModelCode.Length == 0) return;
        var matches = _modelBrowser.Index.Contexts.Where(context =>
            StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.NativePath), _pendingModelCode)
            || StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.SourcePath), _pendingModelCode)
            || StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileNameWithoutExtension(context.Source), _pendingModelCode))
            .ToArray();
        if (matches.Length != 1)
        {
            _selectionNote.Text = matches.Length == 0
                ? "Model " + _pendingModelCode + " was not found in the verified renderer index."
                : "Model " + _pendingModelCode + " has multiple renderer contexts; no context was guessed.";
            return;
        }
        if (StringComparer.Ordinal.Equals(_selectedContextId, matches[0].Id))
        {
            RefreshModelState();
            return;
        }
        _selectedContextId = matches[0].Id;
        _modelBrowser.SelectContext(matches[0].Id);
    }

    private void SelectVerifiedBodyModel()
    {
        var entity = _semanticIndex.Get(_pendingEntityId);
        if (entity is null || _modelBrowser.Index is null)
        {
            FlowDiagnostic("monster-context-resolution", $"stopped; entityFound={entity is not null}; rendererIndexReady={_modelBrowser.Index is not null}");
            return;
        }
        var resource = BodyModelResource(entity);
        if (resource is null)
        {
            _selectionNote.Text = "No verified body model resource is recorded for this monster. Effects and unrelated models are not used as body fallbacks.";
            return;
        }

        var expected = Normalize(resource.RelativePath);
        var expectedHash = EvidenceSha256(resource.EvidenceRecord);
        var matches = _modelBrowser.Index.Contexts.Where(context =>
            ContextPathMatches(context.Source, expected)
            || ContextPathMatches(context.SourcePath, expected)
            || ContextPathMatches(context.NativePath, expected)
            || (expectedHash.Length == 64 && StringComparer.OrdinalIgnoreCase.Equals(context.NativeSHA256, expectedHash))
            || StringComparer.Ordinal.Equals(context.OriginalId, resource.ResourceId))
            .ToArray();

        FlowDiagnostic("monster-context-resolution", $"bodyPath={resource.RelativePath}; hashMatchAvailable={expectedHash.Length == 64}; matches={matches.Length}; contexts={string.Join(" | ", matches.Select(context => $"{context.Id}:{context.NativePath}"))}");

        if (matches.Length != 1)
        {
            _selectionNote.Text = matches.Length == 0
                ? "Verified body model " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " was not found in the renderer index."
                : "Verified body model has multiple renderer contexts; no model was guessed.";
            return;
        }

        _selectedEntity = entity;
        if (StringComparer.Ordinal.Equals(_selectedContextId, matches[0].Id))
        {
            RefreshModelState();
            return;
        }
        _selectedContextId = matches[0].Id;
        FlowDiagnostic("monster-frame-request", $"select-context={matches[0].Id}; source={matches[0].Source}; native={matches[0].NativePath}");
        _modelBrowser.SelectContext(matches[0].Id);
    }

    private static DqixSemanticResource? BodyModelResource(DqixSemanticEntity entity)
    {
        var resource = entity.FindResourceByRole("model");
        return resource is not null && StringComparer.OrdinalIgnoreCase.Equals(resource.Confidence, "verified")
            ? resource
            : null;
    }

    private void OnModelLoaded() => Dispatch(() =>
    {
        AlignCameraToThumbnailRecipe();
        RefreshModelState();
        var result = _modelBrowser.CurrentResult;
        var mesh = result?.Mesh;
        FlowDiagnostic("monster-model-loaded", $"context={_modelBrowser.CurrentContext?.Id}; native={_modelBrowser.CurrentContext?.NativePath}; disposition={_modelBrowser.CurrentContext?.LastDisposition}; parts={mesh?.Parts.Count ?? 0}; triangles={mesh?.Triangles ?? 0}; textures={RenderedTextureCount}");
    });
    private void OnModelSelectionChanged() => Dispatch(RefreshModelState);

    private void AlignCameraToThumbnailRecipe() => FitCameraToThumbnailRecipe(resetAngle: true);

    private void FitCameraToThumbnailRecipe(bool resetAngle)
    {
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var width = (int)Math.Ceiling(_viewport.Bounds.Width);
        var height = (int)Math.Ceiling(_viewport.Bounds.Height);
        if (mesh is null || width <= 0 || height <= 0) return;

        var camera = _modelBrowser.CurrentCamera;
        var targetYaw = resetAngle ? DqixModelThumbnailRecipe.CanonicalYaw : camera.Yaw;
        var targetPitch = resetAngle ? DqixModelThumbnailRecipe.CanonicalPitch : camera.Pitch;
        var yaw = targetYaw - camera.Yaw;
        var pitch = targetPitch - camera.Pitch;
        if (Math.Abs(yaw) > 1e-9 || Math.Abs(pitch) > 1e-9) _modelBrowser.Orbit(yaw, pitch);
        _modelBrowser.Fit();

        var target = DqixModelThumbnailFraming.Frame(mesh, targetYaw, targetPitch, width, height);
        camera = _modelBrowser.CurrentCamera;
        if (camera.Distance > 0 && target.Distance > 0)
            _modelBrowser.Zoom(target.Distance / camera.Distance);

        camera = _modelBrowser.CurrentCamera;
        var forward = camera.Center - camera.Position;
        if (forward.LengthSquared < 1e-18) return;
        forward.Normalize();
        var right = WpfVector3D.CrossProduct(forward, new WpfVector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) return;
        right.Normalize();
        var up = WpfVector3D.CrossProduct(right, forward);
        if (up.LengthSquared < 1e-18) return;
        up.Normalize();
        var centerDelta = target.Center - camera.Center;
        var scale = camera.Distance * 0.0015;
        if (scale <= 0) return;
        var dx = -(centerDelta.X * right.X + centerDelta.Y * right.Y + centerDelta.Z * right.Z) / scale;
        var dy = (centerDelta.X * up.X + centerDelta.Y * up.Y + centerDelta.Z * up.Z) / scale;
        if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6) _modelBrowser.Pan(dx, dy);
    }

    private void RefreshModelState()
    {
        if (_disposed) return;
        if (_pendingModelCode.Length > 0)
        {
            var current = _modelBrowser.CurrentContext;
            var modelMesh = _modelBrowser.CurrentResult?.Mesh;
            _heading.Text = "Model " + _pendingModelCode;
            _selectionNote.Text = modelMesh is null
                ? "Model " + _pendingModelCode + " · no renderable geometry: " + (current?.LastDisposition ?? _modelBrowser.LastError ?? "renderer has no geometry result")
                : "Model " + _pendingModelCode + " · " + modelMesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
            RefreshClips();
            return;
        }
        var entity = _semanticIndex.Get(_pendingEntityId);
        var resource = entity is null ? null : BodyModelResource(entity);
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var model = resource is null ? "unknown" : DqixSemanticEntity.FileNameOf(resource.RelativePath);
        _selectionNote.Text = mesh is null
            ? "Body model " + model + " · no renderable geometry: " + (_modelBrowser.CurrentContext?.LastDisposition ?? _modelBrowser.LastError ?? "renderer has no geometry result")
            : "Body model " + model + " · " + mesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
        _heading.Text = entity is null ? "Monster preview" : _semanticIndex.EntityLabel(entity, "en", DqixSemanticNameMode.InGame);
        RefreshClips();
    }

    private void RefreshClips()
    {
        var oldName = (_clipPicker.SelectedItem as ClipChoice)?.Name;
        var choices = _modelBrowser.Clips.Select(clip => new ClipChoice(clip.Name, DqixModelSkin.Frames(clip))).ToArray();
        var active = choices.FirstOrDefault(choice => StringComparer.Ordinal.Equals(choice.Name, oldName))
            ?? choices.FirstOrDefault();
        _updatingControls = true;
        try
        {
            _clipPicker.Items.Clear();
            _animationList.Items.Clear();
            foreach (var choice in choices)
            {
                _clipPicker.Items.Add(choice);
                _animationList.Items.Add(choice);
            }
            if (active is not null)
            {
                _clipPicker.SelectedItem = active;
                _animationList.SelectedItem = active;
            }
        }
        finally { _updatingControls = false; }
        if (active is not null) _modelBrowser.SelectClip(active.Name);
        UpdateFrameControls();
    }

    private void SelectPickedClip()
    {
        if (_updatingControls || _clipPicker.SelectedItem is not ClipChoice clip) return;
        _modelBrowser.SelectClip(clip.Name);
        UpdateFrameControls();
    }

    private void PlaySelectedClip()
    {
        if (_clipPicker.SelectedItem is ClipChoice clip) _modelBrowser.PlayAnimation(clip.Name);
    }

    private void UpdateFrameControls()
    {
        var clip = _clipPicker.SelectedItem as ClipChoice;
        var frames = clip?.Frames ?? 0;
        _updatingControls = true;
        try
        {
            _frameSlider.Maximum = Math.Max(0, frames - 1);
            _frameSlider.IsEnabled = frames > 0;
            _frameSlider.Value = Math.Clamp(_modelBrowser.AnimationFrame, 0, Math.Max(0, frames - 1));
            _frameLabel.Text = frames == 0 ? "0 / 0" : $"{_modelBrowser.AnimationFrame + 1} / {frames}";
            _loopToggle.IsChecked = _modelBrowser.Loop;
        }
        finally { _updatingControls = false; }
    }

    private void UpdateFrameReadout()
    {
        var frames = (_clipPicker.SelectedItem as ClipChoice)?.Frames ?? 0;
        _updatingControls = true;
        try
        {
            _frameSlider.Maximum = Math.Max(0, frames - 1);
            _frameSlider.Value = Math.Clamp(_modelBrowser.AnimationFrame, 0, Math.Max(0, frames - 1));
            _frameLabel.Text = frames == 0 ? "0 / 0" : $"{_modelBrowser.AnimationFrame + 1} / {frames}";
        }
        finally { _updatingControls = false; }
    }

    private void OnFrameRendered(DqixModelFrame frame, string backend, string reason)
    {
        if (frame is null) return;
        FlowDiagnostic("monster-frame-result", $"width={frame.Width}; height={frame.Height}; backend={backend}; reason={reason}; context={_modelBrowser.CurrentContext?.Id}; native={_modelBrowser.CurrentContext?.NativePath}");
        FlowDiagnostic("monster-frame-presenter", $"hostVisible={IsVisible}; hostBounds={Bounds}; viewportVisible={_viewport.IsVisible}; viewportBounds={_viewport.Bounds}; viewportParent={_viewport.Parent?.GetType().Name}");
        var pixels = frame.Pixels.ToArray();
        Dispatch(() =>
        {
            if (_disposed) return;
            _viewport.PresentFrame(frame.Width, frame.Height, pixels, backend, reason);
            UpdateFrameReadout();
        });
    }

    private static void FlowDiagnostic(string stage, string detail)
    {
        var path = Environment.GetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            lock (FlowDiagnosticGate)
            {
                File.AppendAllText(path, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                    + "\t" + stage + "\t" + detail + Environment.NewLine);
            }
        }
        catch
        {
            // Optional launch diagnostics must not affect model loading.
        }
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        _dragging = point.Properties.IsLeftButtonPressed || point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
        _panDrag = point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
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
        if (_panDrag) _modelBrowser.Pan(dx, dy);
        else _modelBrowser.Orbit(dx * 0.01, dy * 0.01);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        _panDrag = false;
        e.Pointer.Capture(null);
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _dragging = false;
        _panDrag = false;
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y != 0) _modelBrowser.Zoom(e.Delta.Y > 0 ? 0.88 : 1.14);
    }

    private static Button Button(string text, Action? action = null)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(8, 4),
            Margin = new Thickness(2),
            MinWidth = 42,
            FontSize = 10.5,
            Background = Brush("#202B36"),
            Foreground = Brush("#E2EAF0"),
            BorderBrush = Brush("#364654"),
            BorderThickness = new Thickness(1)
        };
        if (action is not null) button.Click += (_, _) => action();
        return button;
    }

    private static ToggleButton Toggle(string text) => new()
    {
        Content = text,
        Padding = new Thickness(7, 4),
        Margin = new Thickness(2),
        FontSize = 10.5,
        Background = Brush("#202B36"),
        Foreground = Brush("#E2EAF0"),
        BorderBrush = Brush("#364654"),
        BorderThickness = new Thickness(1)
    };

    private static TextBlock NewText(string text, double size, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Brush("#E2EAF0"),
        VerticalAlignment = VerticalAlignment.Center
    };

    private static IBrush Brush(string value) => new SolidColorBrush(Color.Parse(value));
    private static void Dispatch(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    private static string EvidenceSha256(string? record)
    {
        if (string.IsNullOrWhiteSpace(record)) return "";
        foreach (var item in record.Split(';'))
            if (item.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) return item[7..].Trim();
        return "";
    }

    private static bool ContextPathMatches(string? candidate, string expected)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(expected)) return false;
        var normalized = Normalize(candidate);
        return StringComparer.OrdinalIgnoreCase.Equals(normalized, expected)
            || normalized.EndsWith("/" + expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value) => (value ?? "").Replace('\\', '/').TrimStart('/');
    private sealed record ClipChoice(string Name, int Frames)
    {
        public override string ToString() => Frames > 0 ? $"{Path.GetFileNameWithoutExtension(Name)} · {Frames} frames" : Path.GetFileNameWithoutExtension(Name);
    }
}
