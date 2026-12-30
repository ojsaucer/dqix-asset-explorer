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
    private readonly TextBlock _rendererStatus;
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
    private readonly Button[] _actionButtons;
    private readonly DispatcherTimer _returnToStandTimer;
    private readonly Grid _pageGrid;
    private DqixSemanticEntity? _selectedEntity;
    private string _pendingEntityId = "";
    private string _pendingModelCode = "";
    private string _selectedContextId = "";
    private string _clipsContextId = "";
    private bool _showAnimationList;
    private bool _updatingControls;
    private bool _dragging;
    private bool _panDrag;
    private Point _lastPointer;
    private bool _disposed;
    private ClipChoice? _standClip;
    private DateTime _scheduledStandReturnUtc;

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
        _rendererStatus = NewText("Renderer: unavailable", 10, FontWeight.Normal);
        _rendererStatus.Foreground = Brush("#8FA2B3");
        _selectionNote = NewText(_semanticIndex.StatusMessage, 11, FontWeight.Normal);
        _selectionNote.Foreground = Brush("#A7B4C2");
        _selectionNote.TextWrapping = TextWrapping.Wrap;

        _clipPicker = new ComboBox { MinWidth = 120, MaxWidth = 205, PlaceholderText = "No clips" };
        _frameSlider = new Slider { Minimum = 0, Maximum = 0, Width = 112, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        _frameLabel = NewText("0 / 0", 10, FontWeight.Normal);
        _frameLabel.Foreground = Brush("#A7B4C2");
        _speedPicker = new ComboBox { Width = 68, IsEnabled = false, SelectedIndex = 1 };
        foreach (var speed in new[] { "0.5x", "1x", "2x", "4x", "8x" }) _speedPicker.Items.Add(speed);
        _speedPicker.SelectedIndex = 1;
        _loopToggle = Toggle("Loop");
        _lightingToggle = Toggle("Lighting");
        _wireframeToggle = Toggle("Wireframe");
        _texturesToggle = Toggle("Textures");
        _playButton = Button("Play");
        _pauseButton = Button("Pause");
        _animationList = new ListBox { MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };

        _clipPicker.Width = 104;
        _clipPicker.PlaceholderText = "More";
        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _actionButtons = new[] { "Stand", "Walk", "Attack", "Cast", "Damage", "Defeat" }
            .Select(label => Button(label, () => PlayAction(label)))
            .ToArray();
        foreach (var action in _actionButtons) actionRow.Children.Add(action);
        actionRow.Children.Add(_clipPicker);
        HighlightAction("Stand");

        var playbackRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        playbackRow.Children.Add(_playButton);
        playbackRow.Children.Add(_pauseButton);
        _frameSlider.Width = 190;
        playbackRow.Children.Add(_frameSlider);
        playbackRow.Children.Add(_frameLabel);
        playbackRow.Children.Add(_speedPicker);
        var controls = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 4 };
        controls.Children.Add(playbackRow);
        controls.Children.Add(actionRow);
        Grid.SetRow(actionRow, 1);

        var overlay = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Spacing = 3, Margin = new Thickness(8) };
        overlay.Children.Add(CompactButton("Fit", () => _modelBrowser.Fit()));
        overlay.Children.Add(CompactButton("Reset", AlignCameraToThumbnailRecipe));
        overlay.Children.Add(CompactToggle("Light", _lightingToggle));
        overlay.Children.Add(CompactToggle("Wire", _wireframeToggle));
        overlay.Children.Add(CompactToggle("Loop", _loopToggle));
        overlay.Children.Add(CompactToggle("Tex", _texturesToggle));
        var stageContent = new Grid();
        stageContent.Children.Add(_viewport);
        stageContent.Children.Add(overlay);

        var preview = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 7, MinHeight = 0 };
        var stage = new Border
        {
            Background = Brush("#1B2029"),
            BorderBrush = Brush("#30404F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Child = stageContent,
            MinHeight = 0
        };
        stage.PointerPressed += OnPointerPressed;
        stage.PointerMoved += OnPointerMoved;
        stage.PointerReleased += OnPointerReleased;
        stage.PointerCaptureLost += OnPointerCaptureLost;
        stage.PointerWheelChanged += OnPointerWheelChanged;
        preview.Children.Add(stage);
        Grid.SetRow(stage, 0);
        preview.Children.Add(controls);
        Grid.SetRow(controls, 1);

        var animationPage = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8, MinHeight = 0 };
        animationPage.Children.Add(NewText("Animation clips loaded from the selected verified model.", 11, FontWeight.Normal));
        Grid.SetRow(_animationList, 1);
        animationPage.Children.Add(_animationList);

        _pageGrid = new Grid { MinHeight = 0 };
        _pageGrid.Children.Add(preview);
        _pageGrid.Children.Add(animationPage);
        preview.Name = "MonsterPreviewPage";
        animationPage.Name = "MonsterAnimationsPage";

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        header.Children.Add(_heading);
        header.Children.Add(_rendererStatus);
        Grid.SetColumn(_rendererStatus, 1);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), RowSpacing = 7, MinHeight = 0, ClipToBounds = true };
        root.Children.Add(header);
        Grid.SetRow(header, 0);
        root.Children.Add(_selectionNote);
        Grid.SetRow(_selectionNote, 1);
        root.Children.Add(_pageGrid);
        Grid.SetRow(_pageGrid, 2);
        Content = root;

        _returnToStandTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _returnToStandTimer.Tick += (_, _) =>
        {
            if (_scheduledStandReturnUtc == default || DateTime.UtcNow < _scheduledStandReturnUtc) return;
            _returnToStandTimer.Stop();
            if (_standClip is not null) PlayStand();
        };

        _modelBrowser.FrameRendered += OnFrameRendered;
        _modelBrowser.ModelLoaded += OnModelLoaded;
        _modelBrowser.SelectionChanged += OnModelSelectionChanged;
        _modelBrowser.IndexReadyChanged += OnIndexReady;
        _modelBrowser.UseSelectedTextureOnly(false);
        _modelBrowser.ShowAnimationsPanel = false;
        _clipPicker.SelectionChanged += (_, _) => PlayPickedClip();
        _playButton.Click += (_, _) => PlaySelectedClip();
        _pauseButton.Click += (_, _) => _modelBrowser.PauseAnimation();
        _rendererStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        _rendererStatus.MaxWidth = 340;
        _loopToggle.IsChecked = _modelBrowser.Loop;
        _loopToggle.IsCheckedChanged += (_, _) =>
        {
            var active = CurrentClipChoice;
            var isStand = active is not null && StringComparer.Ordinal.Equals(active.Name, _standClip?.Name);
            if (isStand && _loopToggle.IsChecked != true)
            {
                _loopToggle.IsChecked = true;
                return;
            }
            _modelBrowser.Loop = _loopToggle.IsChecked == true;
        };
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
                _clipPicker.SelectedItem = _clipPicker.Items.Cast<object>().OfType<ClipChoice>()
                    .FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Name, clip.Name));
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
        _returnToStandTimer.Stop();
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
        RefreshModelState();
        AlignCameraToThumbnailRecipe();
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

        // The reset anchor is measured from the named stand pose, never whichever clip
        // happened to be first in the converter output.
        var standIndex = FindStandIndex(mesh.Clips);
        var active = _animationList.SelectedItem as ClipChoice ?? _clipPicker.SelectedItem as ClipChoice;
        var activeIndex = active is null ? -1 : mesh.Clips.FindIndex(clip => StringComparer.Ordinal.Equals(clip.Name, active.Name));
        var activeSeconds = activeIndex >= 0
            ? Math.Clamp(_modelBrowser.AnimationFrame / Math.Max(1.0, DqixModelSkin.SampleRate(mesh.Clips[activeIndex])), 0, Math.Max(0, mesh.Clips[activeIndex].Duration))
            : 0;
        if (standIndex >= 0) DqixModelSkin.Pose(mesh, standIndex, 0);
        var target = DqixModelThumbnailFraming.Frame(mesh, resetAngle ? DqixModelThumbnailRecipe.CanonicalYaw : _modelBrowser.CurrentCamera.Yaw,
            resetAngle ? DqixModelThumbnailRecipe.CanonicalPitch : _modelBrowser.CurrentCamera.Pitch, width, height);
        if (activeIndex >= 0) DqixModelSkin.Pose(mesh, activeIndex, activeSeconds);

        var camera = _modelBrowser.CurrentCamera;
        var targetYaw = resetAngle ? DqixModelThumbnailRecipe.CanonicalYaw : camera.Yaw;
        var targetPitch = resetAngle ? DqixModelThumbnailRecipe.CanonicalPitch : camera.Pitch;
        var yaw = targetYaw - camera.Yaw;
        var pitch = targetPitch - camera.Pitch;
        if (Math.Abs(yaw) > 1e-9 || Math.Abs(pitch) > 1e-9) _modelBrowser.Orbit(yaw, pitch);
        _modelBrowser.Fit();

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
                : modelMesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
            RefreshClips();
            return;
        }
        var entity = _semanticIndex.Get(_pendingEntityId);
        var resource = entity is null ? null : BodyModelResource(entity);
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var model = resource is null ? "unknown" : Path.GetFileNameWithoutExtension(DqixSemanticEntity.FileNameOf(resource.RelativePath));
        var level = entity?.Level is { } monsterLevel ? " · Lv " + monsterLevel.ToString(CultureInfo.InvariantCulture) : "";
        _heading.Text = "Model " + model + level;
        _selectionNote.Text = mesh is null
            ? "No renderable geometry: " + (_modelBrowser.CurrentContext?.LastDisposition ?? _modelBrowser.LastError ?? "renderer has no geometry result")
            : mesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
        RefreshClips();
    }

    private void RefreshClips()
    {
        var sameContext = StringComparer.Ordinal.Equals(_clipsContextId, _selectedContextId);
        var oldName = sameContext ? (_animationList.SelectedItem as ClipChoice)?.Name : null;
        _clipsContextId = _selectedContextId;
        var choices = _modelBrowser.Clips.Select(clip => new ClipChoice(clip.Name, DqixModelSkin.Frames(clip), clip.Duration)).ToArray();
        _standClip = ChooseStandClip(choices);
        FlowDiagnostic("stand-clip-choice", _standClip is null
            ? $"context={_selectedContextId}; choice=rest pose; reason=no stand/idle-named clip"
            : $"context={_selectedContextId}; choice={_standClip.Name}; reason={StandChoiceReason(_standClip.Name)}; frames={_standClip.Frames}");
        var primaryNames = new HashSet<string>(StringComparer.Ordinal);
        if (_standClip is not null) primaryNames.Add(_standClip.Name);
        foreach (var action in new[] { "Walk", "Attack", "Cast", "Damage", "Defeat" })
            if (FindAction(choices, action) is { } primary) primaryNames.Add(primary.Name);
        var active = choices.FirstOrDefault(choice => StringComparer.Ordinal.Equals(choice.Name, oldName)) ?? _standClip;
        _updatingControls = true;
        try
        {
            _clipPicker.Items.Clear();
            _animationList.Items.Clear();
            foreach (var choice in choices.Where(choice => !primaryNames.Contains(choice.Name)))
                _clipPicker.Items.Add(choice);
            foreach (var choice in choices)
            {
                _animationList.Items.Add(choice);
            }
            if (active is not null)
            {
                _animationList.SelectedItem = active;
                if (_clipPicker.Items.Cast<object>().OfType<ClipChoice>().Any(choice => StringComparer.Ordinal.Equals(choice.Name, active.Name)))
                    _clipPicker.SelectedItem = active;
            }
        }
        finally { _updatingControls = false; }
        if (active is not null)
        {
            _modelBrowser.SelectClip(active.Name);
            _modelBrowser.ShowAnimationFrame(0);
            _modelBrowser.Loop = IsStand(active.Name);
        }
        else
        {
            _modelBrowser.ClearClip();
            _modelBrowser.Loop = false;
        }
        foreach (var button in _actionButtons)
        {
            var action = button.Content?.ToString() ?? "";
            button.IsEnabled = action == "Stand" ? _standClip is not null : FindAction(choices, action) is not null;
        }
        HighlightAction(_standClip is null ? "" : "Stand");
        _clipPicker.IsEnabled = choices.Any(choice => !primaryNames.Contains(choice.Name));
        UpdateFrameControls();
    }

    private void PlayPickedClip()
    {
        if (_updatingControls || _clipPicker.SelectedItem is not ClipChoice clip) return;
        PlayClipOnce(clip);
    }

    private void PlaySelectedClip()
    {
        if (_animationList.SelectedItem is ClipChoice chosen) PlayClipOnce(chosen);
        else if (_clipPicker.SelectedItem is ClipChoice clip) PlayClipOnce(clip);
        else if (_standClip is not null) PlayStand();
    }

    private void PlayAction(string action)
    {
        if (StringComparer.OrdinalIgnoreCase.Equals(action, "Stand")) { PlayStand(); return; }
        var clip = _modelBrowser.Clips
            .Select(item => new ClipChoice(item.Name, DqixModelSkin.Frames(item), item.Duration))
            .FirstOrDefault(item => StringComparer.OrdinalIgnoreCase.Equals(ActionKind(item.Name), action));
        if (clip is not null) PlayClipOnce(clip);
    }

    private void PlayStand()
    {
        if (_standClip is null) return;
        _returnToStandTimer.Stop();
        _scheduledStandReturnUtc = default;
        _modelBrowser.Loop = true;
        _modelBrowser.PlayAnimation(_standClip.Name);
        HighlightAction("Stand");
        SelectClipInViews(_standClip);
    }

    private void PlayClipOnce(ClipChoice clip)
    {
        if (IsStand(clip.Name)) { PlayStand(); return; }
        _returnToStandTimer.Stop();
        _modelBrowser.Loop = false;
        _modelBrowser.PlayAnimation(clip.Name);
        HighlightAction(ActionKind(clip.Name) ?? "");
        SelectClipInViews(clip);
        var clipIndex = _modelBrowser.Clips.ToList().FindIndex(item => StringComparer.Ordinal.Equals(item.Name, clip.Name));
        var duration = clip.Duration;
        if (duration <= 0 && clipIndex >= 0)
            duration = clip.Frames / Math.Max(1, DqixModelSkin.SampleRate(_modelBrowser.Clips[clipIndex]));
        if (_standClip is not null && duration > 0)
        {
            _scheduledStandReturnUtc = DateTime.UtcNow.AddSeconds(duration + 0.08);
            _returnToStandTimer.Start();
        }
    }

    private void SelectClipInViews(ClipChoice clip)
    {
        _updatingControls = true;
        try
        {
            _animationList.SelectedItem = clip;
            _clipPicker.SelectedItem = _clipPicker.Items.Cast<object>().OfType<ClipChoice>()
                .FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Name, clip.Name));
        }
        finally { _updatingControls = false; }
        UpdateFrameControls();
    }

    private void HighlightAction(string action)
    {
        foreach (var button in _actionButtons)
        {
            var active = StringComparer.OrdinalIgnoreCase.Equals(button.Content?.ToString(), action);
            button.Background = Brush(active ? "#123B2D" : "#202B36");
            button.BorderBrush = Brush(active ? "#52C69A" : "#364654");
            button.Foreground = Brush(active ? "#8FE8C4" : "#E2EAF0");
        }
    }

    private ClipChoice? CurrentClipChoice => _animationList.SelectedItem as ClipChoice ?? _clipPicker.SelectedItem as ClipChoice;

    private void UpdateFrameControls()
    {
        var clip = CurrentClipChoice;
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
        var frames = CurrentClipChoice?.Frames ?? 0;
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
            _rendererStatus.Text = ReadGpuStatus();
            ToolTip.SetTip(_rendererStatus, _rendererStatus.Text);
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

    private string ReadGpuStatus()
    {
        try
        {
            var property = _modelBrowser.GetType().GetProperty("GpuStatus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            var status = property?.GetValue(_modelBrowser) as string;
            if (string.IsNullOrWhiteSpace(status)) return "Renderer status unavailable in this renderer build.";

            foreach (var backend in new[] { "GPU", "software" })
            {
                var marker = " | " + backend + " drew: ";
                var markerIndex = status.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerIndex < 0) continue;
                var reason = status.Substring(markerIndex + marker.Length).Trim();
                var selectedPrefix = backend + " selected: ";
                if (reason.StartsWith(selectedPrefix, StringComparison.OrdinalIgnoreCase))
                    reason = reason.Substring(selectedPrefix.Length);
                return backend + " · " + reason;
            }

            var selectedIndex = status.LastIndexOf(" | selected: ", StringComparison.OrdinalIgnoreCase);
            if (selectedIndex >= 0)
            {
                var colonIndex = status.IndexOf(':');
                var backendLabel = colonIndex > 0 ? status.Substring(0, colonIndex).Trim() : "renderer";
                return backendLabel + " · selected: " + status.Substring(selectedIndex + " | selected: ".Length).Trim();
            }

            return status;
        }
        catch (Exception ex)
        {
            return "Renderer status unavailable: " + ex.GetBaseException().Message;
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

    private static Button CompactButton(string text, Action action)
    {
        var button = Button(text, action);
        button.Padding = new Thickness(6, 3);
        button.Margin = new Thickness(1);
        button.MinWidth = 0;
        button.FontSize = 9;
        return button;
    }

    private static ToggleButton CompactToggle(string text, ToggleButton toggle)
    {
        toggle.Content = text;
        toggle.Padding = new Thickness(6, 3);
        toggle.Margin = new Thickness(1);
        toggle.MinWidth = 0;
        toggle.FontSize = 9;
        return toggle;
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
    private static ClipChoice? ChooseStandClip(IReadOnlyList<ClipChoice> choices)
    {
        return choices.FirstOrDefault(choice => StringComparer.OrdinalIgnoreCase.Equals(NormalizeClipName(choice.Name), "stand"))
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name) is "standpose" or "stand_pose" or "stand pose")
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name).Contains("stand", StringComparison.OrdinalIgnoreCase))
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name) is "idle" or "idlepose" or "idle_pose" or "idle pose")
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name).Contains("idle", StringComparison.OrdinalIgnoreCase));
    }

    private static string StandChoiceReason(string name)
    {
        var normalized = NormalizeClipName(name);
        if (normalized == "stand") return "exact stand clip name";
        if (normalized == "idle") return "exact idle clip name";
        if (normalized.Contains("stand pose", StringComparison.OrdinalIgnoreCase) || normalized.Contains("stand_pose", StringComparison.OrdinalIgnoreCase) || normalized.Contains("standpose", StringComparison.OrdinalIgnoreCase)) return "stand pose clip name";
        if (normalized.Contains("stand", StringComparison.OrdinalIgnoreCase)) return "stand clip name";
        return "idle clip name";
    }

    private static int FindStandIndex(IReadOnlyList<DqixModelClip> clips)
    {
        var choice = ChooseStandClip(clips.Select(clip => new ClipChoice(clip.Name, DqixModelSkin.Frames(clip), clip.Duration)).ToArray());
        if (choice is null) return -1;
        for (var index = 0; index < clips.Count; index++)
            if (StringComparer.Ordinal.Equals(clips[index].Name, choice.Name)) return index;
        return -1;
    }

    private static string NormalizeClipName(string? value) => (value ?? "").Trim().ToLowerInvariant();

    private static bool IsStand(string? value)
    {
        var name = NormalizeClipName(value);
        return name == "stand" || name.Contains("stand", StringComparison.OrdinalIgnoreCase)
            || name == "idle" || name.Contains("idle", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ActionKind(string? value)
    {
        var name = NormalizeClipName(value);
        if (name.Contains("walk")) return "Walk";
        if (name.Contains("attack") || name.Contains("atk")) return "Attack";
        if (name.Contains("cast") || name.Contains("spell") || name.Contains("magic")) return "Cast";
        if (name.Contains("damage") || name.Contains("hit")) return "Damage";
        if (name.Contains("defeat") || name.Contains("dead") || name.Contains("death")) return "Defeat";
        return null;
    }

    private static ClipChoice? FindAction(IReadOnlyList<ClipChoice> choices, string action) =>
        choices.FirstOrDefault(choice => StringComparer.OrdinalIgnoreCase.Equals(ActionKind(choice.Name), action));

    private sealed record ClipChoice(string Name, int Frames, double Duration)
    {
        public override string ToString() => Frames > 0 ? $"{Path.GetFileNameWithoutExtension(Name)} · {Frames} frames" : Path.GetFileNameWithoutExtension(Name);
    }
}
