using System.Collections;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dqix.Working;
using DqixAvalonia.Controls;
using DqixAvalonia.Services;

namespace DqixAvalonia.Views;

/// <summary>Avalonia-only monster preview and animation-resource view.</summary>
public sealed class MonsterWorkflowNativeHost : UserControl
{
    private static readonly object FlowDiagnosticGate = new();
    private readonly DqixSemanticIndex _semanticIndex;
    private readonly DqixModelBrowser _modelBrowser;
    private readonly ModelViewport _viewport;
    private readonly PreviewFrameHandoff _frameHandoff = new();
    private readonly ModelPartVisibilityState _partVisibility = new();
    private long _selectionGeneration;
    private readonly ModelSurfaceHighlightOverlay _surfaceHighlightOverlay;
    private readonly TextBlock _heading;
    private readonly TextBlock _identityLine;
    private readonly Border _variantMarker;
    private readonly TextBlock _variantMarkerText;
    private readonly TextBlock _rendererStatus;
    private readonly TextBlock _selectionNote;
    private readonly Slider _frameSlider;
    private readonly TextBlock _frameLabel;
    private readonly TextBlock _timeReadout;
    private readonly ComboBox _speedPicker;
    private readonly ToggleButton _loopToggle;
    private readonly ToggleButton _appearThenStandToggle;
    private readonly ToggleButton _lightingToggle;
    private readonly ToggleButton _wireframeToggle;
    private readonly ToggleButton _texturesToggle;
    private readonly ToggleButton _floorToggle;
    private readonly ToggleButton _skeletonToggle;
    private readonly ToggleButton _restPoseToggle;
    private readonly ToggleButton _partsToggle;
    private readonly StackPanel _partVisibilityItems;
    private readonly Border _partVisibilityPanel;
    private readonly Button _playButton;
    private readonly Button _exportClipButton;
    private readonly Button _previousFrameButton;
    private readonly Button _nextFrameButton;
    private readonly ListBox _animationList;
    private readonly WrapPanel _clipButtonPanel;
    private readonly List<(ClipChoice Clip, Button Button)> _clipButtons = new();
    private readonly Grid _pageGrid;
    private readonly Grid _previewPage;
    private readonly Grid _hostRoot;
    private readonly Grid _viewportControls;
    private readonly Border _stageBorder;
    private readonly Button _expandViewportButton;
    private readonly Button _viewportSettingsNotice;
    private readonly TextureInspectorPanel _textureInspectorPanel;
    private readonly string _workspace;
    private DqixTextureInspector? _textureInspector;
    private DqixTextureInspectorResult? _textureInspectorResult;
    private List<DqixTextureInspectorModelRef>? _textureModelInventory;
    private readonly SemaphoreSlim _textureInspectGate = new(1, 1);
    private readonly Border _rigSidebar;
    private readonly ColumnDefinition _rigSidebarColumn;
    private readonly TreeView _boneTree;
    private readonly TextBlock _boneEmptyMessage;
    private readonly TextBlock _boneFacts;
    private DqixSemanticEntity? _selectedEntity;
    private string _pendingEntityId = "";
    private string _pendingModelCode = "";
    private string _selectedContextId = "";
    private string _clipsContextId = "";
    private bool _updatingControls;
    private bool _dragging;
    private bool _panDrag;
    private bool _boneTreeSync;
    private bool _leftPointerDown;
    private bool _pointerMoved;
    private Point _lastPointer;
    private bool _disposed;
    private bool _userLoopEnabled;
    private bool _restPoseActive;
    private ClipChoice? _standClip;
    private string? _activeClipName;
    private string? _oneShotClipName;
    private string _oneShotContextId = "";
    private bool _oneShotCompletionExpected;
    private long _playbackGeneration;
    private TopLevel? _renderTopLevel;
    private Stopwatch? _pendingFrameClock;
    private string _pendingFramePage = "Monsters";
    private string _pendingFramePageId = "monsters";
    private string _pendingFrameContextId = "";
    private bool _pendingFrameCold;
    private string _animationCacheNotice = "";
    private string _autoplayNotice = "";
    private string _modelBaseNote = "";
    private Stopwatch? _pendingClipSwitchClock;
    private string _pendingClipSwitchName = "";
    private string _pendingClipSwitchContextId = "";
    private bool _pendingClipSwitchCold;
    private readonly HashSet<string> _pickedClips = new(StringComparer.Ordinal);
    private bool _showTextures;
    private bool _expandedViewportMode;
    private bool _preserveCameraOnViewportResize;
    private bool _rigSidebarVisibleBeforeExpansion;
    private GridLength _rigSidebarWidthBeforeExpansion;
    private int _textureLoadGeneration;

    public string SelectedModelCode => _selectedEntity?.FindResourceByRole("model") is { } model
        ? Path.GetFileNameWithoutExtension(DqixSemanticEntity.FileNameOf(model.RelativePath))
        : "";
    public int RenderedPartCount => _modelBrowser.CurrentResult?.Mesh?.Parts.Count ?? 0;
    public int RenderedTextureCount => _modelBrowser.CurrentResult?.Mesh?.Parts
        .Select(part => part.TexturePath).Where(path => !string.IsNullOrWhiteSpace(path))
        .Distinct(StringComparer.OrdinalIgnoreCase).Count() ?? 0;

    public bool IsExpandedViewport => _expandedViewportMode;
    public bool CanExpandViewport => _previewPage.IsVisible && !_showTextures;
    public event Action<bool>? ExpandedViewportRequested;

    public void SetExpandedViewportMode(bool expanded)
    {
        if (_expandedViewportMode == expanded) return;
        _expandedViewportMode = expanded;
        _preserveCameraOnViewportResize = true;
        if (expanded)
        {
            _rigSidebarVisibleBeforeExpansion = _rigSidebar.IsVisible;
            _rigSidebarWidthBeforeExpansion = _rigSidebarColumn.Width;
        }
        _hostRoot.RowDefinitions[0].Height = expanded ? new GridLength(0) : GridLength.Auto;
        _hostRoot.RowSpacing = expanded ? 0 : 3;
        _selectionNote.IsVisible = !expanded;
        _viewportControls.IsVisible = !expanded;
        _rigSidebar.IsVisible = expanded ? false : _rigSidebarVisibleBeforeExpansion;
        _rigSidebarColumn.Width = expanded ? new GridLength(0) : _rigSidebarWidthBeforeExpansion;
        _stageBorder.BorderThickness = expanded ? new Thickness(0) : new Thickness(1);
        _stageBorder.CornerRadius = expanded ? new CornerRadius(0) : new CornerRadius(8);
        _expandViewportButton.Content = expanded ? "Exit (Esc)" : "Expand (F11)";
    }
    public void UpdateSelectionThumbnail(Avalonia.Media.Imaging.Bitmap? thumbnail) => _viewport.ShowSelectionThumbnail(thumbnail);

    public MonsterWorkflowNativeHost(DqixModelBrowser browser, string workspace)
    {
        _modelBrowser = browser ?? throw new ArgumentNullException(nameof(browser));
        _workspace = workspace;
        _textureInspectorPanel = new TextureInspectorPanel(workspace) { IsVisible = false };
        _surfaceHighlightOverlay = new ModelSurfaceHighlightOverlay
        {
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _textureInspectorPanel.SelectedTextureChanged += OnInspectorTextureSelected;
        _textureInspectorPanel.SurfaceHighlightChanged += enabled =>
        {
            _surfaceHighlightOverlay.IsVisible = enabled;
            UpdateModelSurfaceHighlight();
        };
        _textureInspectorPanel.UsedByModelSelected += OpenUsedByModel;
        _modelBrowser.UseExternalAnimationControls = true;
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
        _viewport.SizeChanged += (_, _) =>
        {
            if (!_preserveCameraOnViewportResize) FitCameraToThumbnailRecipe(resetAngle: false);
            UpdateViewportRenderSize();
        };
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        _heading = NewText("Loading verified monster data...", 16, FontWeight.SemiBold);
        _identityLine = NewText("", 10.5, FontWeight.Normal);
        _identityLine.Foreground = Brush("#A7B4C2");
        _identityLine.TextTrimming = TextTrimming.CharacterEllipsis;
        _variantMarkerText = NewText("", 9, FontWeight.SemiBold);
        _variantMarkerText.Foreground = Brush("#D5F3E7");
        _variantMarker = new Border
        {
            Background = Brush("#244D40"),
            BorderBrush = Brush("#397A62"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Child = _variantMarkerText
        };
        _rendererStatus = NewText("Renderer: unavailable", 10, FontWeight.Normal);
        _rendererStatus.Foreground = Brush("#8FA2B3");
        _selectionNote = NewText(_semanticIndex.StatusMessage, 11, FontWeight.Normal);
        _selectionNote.Foreground = Brush("#A7B4C2");
        _selectionNote.TextWrapping = TextWrapping.Wrap;

        _frameSlider = new Slider { Minimum = 0, Maximum = 0, Width = 112, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        _frameLabel = NewText("Frame 0 / 0", 10, FontWeight.Normal);
        _frameLabel.Foreground = Brush("#A7B4C2");
        _timeReadout = NewText("0.00 / 0.00 s", 10, FontWeight.Normal);
        _timeReadout.Foreground = Brush("#A7B4C2");
        _speedPicker = new ComboBox { Width = 68, IsEnabled = true, SelectedIndex = 1 };
        foreach (var speed in new[] { "0.5x", "1x", "2x", "4x", "8x" }) _speedPicker.Items.Add(speed);
        _speedPicker.SelectedIndex = 1;
        _loopToggle = Toggle("Loop");
        _appearThenStandToggle = Toggle("Appear → Stand");
        _exportClipButton = Button("Export clip");
        _lightingToggle = Toggle("Lighting");
        _wireframeToggle = Toggle("Wireframe");
        _texturesToggle = Toggle("Textures");
        _floorToggle = Toggle("Floor");
        _skeletonToggle = Toggle("Show skeleton");
        _restPoseToggle = Toggle("Rest pose");
        _partsToggle = Toggle("Parts");
        _playButton = Button("Play");
        _previousFrameButton = Button("◀|", () => StepFrame(-1));
        _nextFrameButton = Button("|▶", () => StepFrame(1));
        _animationList = new ListBox { MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        _boneTree = new TreeView { MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        _boneTree.SelectionChanged += (_, _) =>
        {
            if (_boneTreeSync) return;
            if (_boneTree.SelectedItem is TreeViewItem item && item.Tag is int jointIndex)
                _modelBrowser.SelectJoint(jointIndex);
            else _modelBrowser.SelectJoint(-1);
        };
        _boneFacts = NewText("Select a joint to inspect its stored local transform.", 10, FontWeight.Normal);
        _boneFacts.TextWrapping = TextWrapping.Wrap;
        _boneFacts.Foreground = Brush("#C8D2DC");
        _boneEmptyMessage = NewText("No verified skeleton is available for this model.", 11, FontWeight.Normal);
        _boneEmptyMessage.TextWrapping = TextWrapping.Wrap;
        _boneEmptyMessage.Foreground = Brush("#A7B4C2");

        _clipButtonPanel = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Stretch };
        _partVisibilityItems = new StackPanel { Spacing = 2 };
        _partVisibilityPanel = new Border
        {
            IsVisible = false,
            Width = 390,
            MaxHeight = 420,
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush("#536577"),
            Background = Brush("#E8121B24"),
            Child = new StackPanel { Spacing = 4, Children =
            {
                new Button { Content = "Show all", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(7, 2) },
                new ScrollViewer { Content = _partVisibilityItems, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            } }
        };
        if (_partVisibilityPanel.Child is StackPanel partPanel && partPanel.Children[0] is Button showAllButton)
            showAllButton.Click += (_, _) => SetAllPartsVisible();
        _partsToggle.IsCheckedChanged += (_, _) => _partVisibilityPanel.IsVisible = _partsToggle.IsChecked == true;
        var actionScroll = new ScrollViewer
        {
            Content = _clipButtonPanel,
            MaxHeight = 76,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            AllowAutoHide = true
        };

        var playbackRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing = 5 };
        _frameSlider.Width = 240;
        var playbackControls = new Control[] { _previousFrameButton, _playButton, _nextFrameButton, _frameSlider,
            _frameLabel, _timeReadout, _speedPicker, _loopToggle, _appearThenStandToggle, _exportClipButton };
        for (var index = 0; index < playbackControls.Length; index++)
        {
            playbackControls[index].VerticalAlignment = VerticalAlignment.Center;
            playbackRow.Children.Add(playbackControls[index]);
            Grid.SetColumn(playbackControls[index], index);
        }
        _viewportControls = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 3 };
        _viewportControls.Children.Add(playbackRow);
        _viewportControls.Children.Add(actionScroll);
        Grid.SetRow(actionScroll, 1);

        var overlay = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6)
        };
        var fitButton = CompactButton("Fit", () => { _preserveCameraOnViewportResize = false; _modelBrowser.Fit(); });
        var resetButton = CompactButton("Reset", AlignCameraToThumbnailRecipe);
        var lightButton = CompactToggle("Light", _lightingToggle);
        var wireButton = CompactToggle("Wire", _wireframeToggle);
        var textureButton = CompactToggle("Tex", _texturesToggle);
        var floorButton = CompactToggle("Floor", _floorToggle);
        var cameraPreset = new ComboBox { Width = 82, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
        foreach (var preset in new[] { "3/4", "Front", "Side", "Back", "Top" }) cameraPreset.Items.Add(preset);
        cameraPreset.SelectionChanged += (_, _) => ApplyCameraPreset(cameraPreset.SelectedIndex);
        var pngButton = CompactButton("PNG", () => _ = ExportViewportPngAsync());
        _expandViewportButton = CompactButton("Expand (F11)", () => ExpandedViewportRequested?.Invoke(!_expandedViewportMode));
        ToolTip.SetTip(_expandViewportButton, "Expand the model viewport (F11); Escape returns.");
        _viewportSettingsNotice = CompactButton("Background / projection: not yet available", () => { });
        _viewportSettingsNotice.IsEnabled = false;
        ToolTip.SetTip(_viewportSettingsNotice, "Waiting for the shared GPU preview session settings API.");
        foreach (var control in new Control[] { fitButton, resetButton, lightButton, wireButton,
                     textureButton, floorButton, cameraPreset, pngButton, _expandViewportButton, _viewportSettingsNotice })
        {
            control.Margin = new Thickness(2);
            overlay.Children.Add(control);
        }
        var stageContent = new Grid();
        stageContent.Children.Add(_viewport);
        stageContent.Children.Add(_surfaceHighlightOverlay);
        stageContent.Children.Add(overlay);
        var partTools = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Spacing = 4 };
        partTools.Children.Add(_partsToggle);
        partTools.Children.Add(_partVisibilityPanel);
        stageContent.Children.Add(partTools);

        _previewPage = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 2, MinHeight = 0 };
        _stageBorder = new Border
        {
            Background = Brush("#1B2029"),
            BorderBrush = Brush("#30404F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Child = stageContent,
            MinHeight = 0
        };
        _stageBorder.PointerPressed += OnPointerPressed;
        _stageBorder.PointerMoved += OnPointerMoved;
        _stageBorder.PointerReleased += OnPointerReleased;
        _stageBorder.PointerCaptureLost += OnPointerCaptureLost;
        _stageBorder.PointerWheelChanged += OnPointerWheelChanged;
        var rigLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("*,0"), ColumnSpacing = 8, MinHeight = 0 };
        rigLayout.Children.Add(_stageBorder);
        Grid.SetColumn(_stageBorder, 0);
        _rigSidebarColumn = rigLayout.ColumnDefinitions[1];
        _rigSidebar = new Border
        {
            Background = Brush("#151D27"),
            BorderBrush = Brush("#30404F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            ClipToBounds = true,
            IsVisible = false
        };
        var rigPanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto"), RowSpacing = 8, MinHeight = 0 };
        rigPanel.Children.Add(NewText("Bone hierarchy", 13, FontWeight.SemiBold));
        _boneTree.IsVisible = false;
        rigPanel.Children.Add(_boneTree);
        Grid.SetRow(_boneTree, 1);
        _boneEmptyMessage.IsVisible = false;
        rigPanel.Children.Add(_boneEmptyMessage);
        Grid.SetRow(_boneEmptyMessage, 1);
        _skeletonToggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        _restPoseToggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        rigPanel.Children.Add(_boneFacts);
        Grid.SetRow(_boneFacts, 2);
        rigPanel.Children.Add(_skeletonToggle);
        Grid.SetRow(_skeletonToggle, 3);
        rigPanel.Children.Add(_restPoseToggle);
        Grid.SetRow(_restPoseToggle, 4);
        _rigSidebar.Child = rigPanel;
        rigLayout.Children.Add(_rigSidebar);
        Grid.SetColumn(_rigSidebar, 1);

        _previewPage.Children.Add(rigLayout);
        Grid.SetRow(rigLayout, 0);
        _previewPage.Children.Add(_viewportControls);
        Grid.SetRow(_viewportControls, 1);

        _pageGrid = new Grid { MinHeight = 0 };
        _previewPage.Name = "MonsterPreviewPage";
        _pageGrid.Children.Add(_previewPage);
        _pageGrid.Children.Add(_textureInspectorPanel);

        _hostRoot = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 3, MinHeight = 0, ClipToBounds = true };
        _hostRoot.Children.Add(_selectionNote);
        Grid.SetRow(_selectionNote, 0);
        _hostRoot.Children.Add(_pageGrid);
        Grid.SetRow(_pageGrid, 1);
        Content = _hostRoot;

        _modelBrowser.FrameRendered += OnFrameRendered;
        _modelBrowser.ModelLoaded += OnModelLoaded;
        _modelBrowser.SelectionChanged += OnModelSelectionChanged;
        _modelBrowser.JointSelectionChanged += OnJointSelectionChanged;
        _modelBrowser.IndexReadyChanged += OnIndexReady;
        _modelBrowser.UseSelectedTextureOnly(false);
        _modelBrowser.ShowAnimationsPanel = false;
        UpdateViewportRenderSize();
        _playButton.Click += (_, _) => TogglePlayback();
        _exportClipButton.Click += (_, _) => _ = ExportSelectedClipAsync();
        _speedPicker.SelectionChanged += (_, _) =>
        {
            if (_updatingControls || _speedPicker.SelectedItem is not string speed) return;
            if (double.TryParse(speed.TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier))
                _modelBrowser.SetAnimationMultiplier(multiplier);
        };
        _rendererStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        _rendererStatus.MaxWidth = 340;
        // This is user preference only. Renderer loop state also represents policy-driven
        // Stand looping, so it must never drive the toggle's checked state.
        _loopToggle.IsChecked = false;
        _loopToggle.IsCheckedChanged += (_, _) =>
        {
            if (_updatingControls) return;
            _userLoopEnabled = _loopToggle.IsChecked == true;
            var active = CurrentClipChoice;
            var isStand = active is not null && StringComparer.Ordinal.Equals(active.Name, _standClip?.Name);
            if (_userLoopEnabled)
            {
                if (active is not null) BeginLoop(active, restart: false);
            }
            else if (active is not null && !isStand)
            {
                BeginOneShot(active, restart: false);
            }
        };
        _appearThenStandToggle.IsChecked = true;
        _appearThenStandToggle.IsCheckedChanged += (_, _) =>
        {
            if (_updatingControls || _appearThenStandToggle.IsChecked == true) return;
            if (CurrentClipChoice is { } active && StringComparer.Ordinal.Equals(active.Name, ChooseAppearClip(_clipButtons.Select(pair => pair.Clip).ToArray())?.Name))
            {
                if (_standClip is not null) PlayStand(restart: true);
                else { _modelBrowser.ClearClip(); SetRestPoseState(true); }
            }
        };
        _lightingToggle.IsChecked = _modelBrowser.Lighting;
        _lightingToggle.IsCheckedChanged += (_, _) => _modelBrowser.Lighting = _lightingToggle.IsChecked == true;
        _wireframeToggle.IsChecked = _modelBrowser.Wireframe;
        _wireframeToggle.IsCheckedChanged += (_, _) => _modelBrowser.Wireframe = _wireframeToggle.IsChecked == true;
        _texturesToggle.IsChecked = _modelBrowser.Textures;
        _texturesToggle.IsCheckedChanged += (_, _) => _modelBrowser.Textures = _texturesToggle.IsChecked == true;
        _floorToggle.IsChecked = false;
        _floorToggle.IsCheckedChanged += (_, _) => _modelBrowser.GridFloorEnabled = _floorToggle.IsChecked == true;
        _skeletonToggle.IsChecked = _modelBrowser.Skeleton;
        _skeletonToggle.IsCheckedChanged += (_, _) => _modelBrowser.Skeleton = _skeletonToggle.IsChecked == true;
        _restPoseToggle.IsChecked = false;
        _restPoseToggle.IsCheckedChanged += (_, _) =>
        {
            if (_updatingControls) return;
            _restPoseActive = _restPoseToggle.IsChecked == true;
            if (_restPoseActive)
            {
                _oneShotCompletionExpected = false;
                _modelBrowser.ResetBindPose();
            }
            else if (CurrentClipChoice is { } clip)
            {
                if (_userLoopEnabled) BeginLoop(clip, restart: true);
                else if (IsStand(clip.Name)) PlayStand(restart: true);
                else BeginOneShot(clip, restart: true);
            }
            UpdateFrameControls();
        };
        _frameSlider.ValueChanged += (_, _) =>
        {
            if (_updatingControls || !_frameSlider.IsEnabled) return;
            _oneShotCompletionExpected = false;
            _modelBrowser.ScrubAnimation((int)Math.Round(_frameSlider.Value));
            UpdateFrameReadout();
        };
        _frameSlider.PointerPressed += (_, _) => _oneShotCompletionExpected = false;
        _animationList.SelectionChanged += (_, _) =>
        {
            if (!_updatingControls && _animationList.SelectedItem is ClipChoice clip)
            {
                PlayClipOnce(clip, restart: true);
            }
        };
        if (_modelBrowser.IndexReady) OnIndexReady();
        else _modelBrowser.StartIndex();
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged -= OnRenderScalingChanged;
        _renderTopLevel = TopLevel.GetTopLevel(_viewport);
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged += OnRenderScalingChanged;
        UpdateViewportRenderSize();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_renderTopLevel is not null) _renderTopLevel.ScalingChanged -= OnRenderScalingChanged;
        _renderTopLevel = null;
    }

    private void OnRenderScalingChanged(object? sender, EventArgs e) => UpdateViewportRenderSize();

    private void UpdateViewportRenderSize()
    {
        var scaling = _renderTopLevel?.RenderScaling ?? 1.0;
        var width = (int)Math.Ceiling(_viewport.Bounds.Width * scaling);
        var height = (int)Math.Ceiling(_viewport.Bounds.Height * scaling);
        if (width > 0 && height > 0) _modelBrowser.SetExternalRenderSize(width, height);
    }

    public void SelectMonsterEntity(string? entityId, Avalonia.Media.Imaging.Bitmap? selectionThumbnail = null)
    {
        _selectionGeneration = _frameHandoff.BeginSelection();
        _viewport.ShowSelectionThumbnail(selectionThumbnail);
        CancelPlaybackForSelectionChange();
        ClearDisplayedModelFrame();
        _pendingModelCode = "";
        _pendingEntityId = entityId ?? "";
        _selectedEntity = _semanticIndex.Get(_pendingEntityId);
        FlowDiagnostic("monster-selection", $"id={_pendingEntityId}; found={_selectedEntity is not null}; entityType={_selectedEntity?.EntityType ?? "unknown"}; indexLoaded={_semanticIndex.IsLoaded}; rendererIndexReady={_modelBrowser.IndexReady}");
        _selectedContextId = "";
        if (_showTextures) _ = LoadTextureInspectorAsync();
        if (_selectedEntity is null || !StringComparer.OrdinalIgnoreCase.Equals(_selectedEntity.EntityType, "monster"))
        {
            _heading.Text = "Select a monster";
            UpdateMonsterIdentityHeader();
            _selectionNote.Text = _semanticIndex.IsLoaded
                ? "The selected catalog row has no matching monster entity in the verified semantic index."
                : "Monster data unavailable: " + _semanticIndex.StatusMessage;
            _animationList.Items.Clear();
            RebuildClipButtons(Array.Empty<ClipChoice>());
            return;
        }

        var label = _semanticIndex.EntityLabel(_selectedEntity, "en", DqixSemanticNameMode.InGame);
        _heading.Text = label;
        UpdateMonsterIdentityHeader();
        var resource = BodyModelResource(_selectedEntity);
        FlowDiagnostic("monster-body-resource", resource is null
            ? "verified model resource=none"
            : $"verified model path={resource.RelativePath}; resourceId={resource.ResourceId}; sha256={EvidenceSha256(resource.EvidenceRecord)}");
        _selectionNote.Text = resource is null
            ? "No verified body model resource is recorded for this monster."
            : "Verified body model: " + DqixSemanticEntity.FileNameOf(resource.RelativePath) + " · resolving renderer context...";
        _animationList.Items.Clear();
        RebuildClipButtons(Array.Empty<ClipChoice>());
        if (_modelBrowser.IndexReady) SelectVerifiedBodyModel();
    }

    public void SelectModelCode(string? modelCode, Avalonia.Media.Imaging.Bitmap? selectionThumbnail = null)
    {
        _selectionGeneration = _frameHandoff.BeginSelection();
        _viewport.ShowSelectionThumbnail(selectionThumbnail);
        CancelPlaybackForSelectionChange();
        ClearDisplayedModelFrame();
        _pendingEntityId = "";
        _selectedEntity = null;
        _pendingModelCode = Path.GetFileNameWithoutExtension(modelCode ?? "").Trim();
        _selectedContextId = "";
        UpdateMonsterIdentityHeader();
        _animationList.Items.Clear();
        RebuildClipButtons(Array.Empty<ClipChoice>());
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

    private void ClearDisplayedModelFrame()
    {
        // Keep the last complete image beneath the new selection thumbnail. The selected model's
        // first visible frame replaces it after the renderer confirms the current context.
    }

    public void ShowRigAndBones(bool visible)
    {
        _rigSidebar.IsVisible = visible;
        _rigSidebarColumn.Width = visible ? new GridLength(250) : new GridLength(0);
    }

    public void ShowTexturesTab(bool visible)
    {
        _showTextures = visible;
        _textureInspectorPanel.IsVisible = visible;
        _previewPage.IsVisible = !visible;
        if (visible) _ = LoadTextureInspectorAsync();
    }

    private async Task LoadTextureInspectorAsync()
    {
        var generation = Interlocked.Increment(ref _textureLoadGeneration);
        _textureInspectorResult = null;
        _surfaceHighlightOverlay.Update(null, null, new HashSet<int>());
        var entity = _semanticIndex.Get(_pendingEntityId);
        var resource = entity is null ? null : BodyModelResource(entity);
        if (entity is null || resource is null || !StringComparer.OrdinalIgnoreCase.Equals(entity.EntityType, "monster"))
        {
            _textureInspectorPanel.SetUnavailable("Select a monster with a verified model resource to inspect textures.");
            return;
        }

        DqixTextureInspectorModelRef reference;
        try { reference = DqixTextureInspectorModelRef.FromMemberPath(entity.EntityId, resource.RelativePath); }
        catch (Exception error)
        {
            _textureInspectorPanel.SetUnavailable("Verified model source is not inspectable: " + error.Message);
            return;
        }

        _textureInspectorPanel.SetLoading("Reading source-bound texture bindings for " + entity.TechnicalName + "…");
        try
        {
            _textureInspector ??= new DqixTextureInspector(_workspace);
            _textureModelInventory ??= BuildTextureModelInventory(reference);
            await _textureInspectGate.WaitAsync();
            DqixTextureInspectorResult result;
            try { result = await Task.Run(() => _textureInspector!.Inspect(reference, _textureModelInventory)); }
            finally { _textureInspectGate.Release(); }
            if (!_disposed && _showTextures && generation == Volatile.Read(ref _textureLoadGeneration))
            {
                _textureInspectorResult = result;
                _textureInspectorPanel.SetResult(result);
            }
        }
        catch (Exception error)
        {
            if (!_disposed && _showTextures && generation == Volatile.Read(ref _textureLoadGeneration))
                _textureInspectorPanel.SetUnavailable("Texture inspection failed: " + error.Message);
        }
    }

    private List<DqixTextureInspectorModelRef> BuildTextureModelInventory(DqixTextureInspectorModelRef selected)
    {
        var inventory = new List<DqixTextureInspectorModelRef>();
        foreach (var entity in _semanticIndex.Entities)
        {
            var model = entity.FindResourceByRole("model");
            if (model is null || !StringComparer.OrdinalIgnoreCase.Equals(model.Confidence, "verified")) continue;
            try { inventory.Add(DqixTextureInspectorModelRef.FromMemberPath(entity.EntityId, model.RelativePath)); }
            catch (ArgumentException) { }
        }
        if (!inventory.Any(item => StringComparer.Ordinal.Equals(item.ModelId, selected.ModelId)
            && StringComparer.OrdinalIgnoreCase.Equals(item.MemberPath, selected.MemberPath))) inventory.Add(selected);
        return inventory;
    }

    private void OnInspectorTextureSelected(DqixTextureInspectorTexture? texture) => UpdateModelSurfaceHighlight();

    private void UpdateModelSurfaceHighlight()
    {
        var selectedPart = _partVisibility.SelectedIndex;
        if (_textureInspectorPanel.SurfaceHighlightEnabled != true || _textureInspectorResult is null
            || _textureInspectorPanel.SelectedTexture is not { } texture)
        {
            _surfaceHighlightOverlay.Update(_modelBrowser.CurrentResult?.Mesh, _modelBrowser.CurrentCamera, new HashSet<int>(), selectedPart);
            return;
        }
        var materialIndices = _textureInspectorResult.Bindings
            .Where(binding => binding.State == "Verified" && StringComparer.Ordinal.Equals(binding.TextureIdentity, texture.Identity))
            .Select(binding => binding.MaterialIndex).ToHashSet();
        _surfaceHighlightOverlay.Update(_modelBrowser.CurrentResult?.Mesh, _modelBrowser.CurrentCamera, materialIndices, selectedPart);
    }

    private void OpenUsedByModel(string modelId)
    {
        var entity = _semanticIndex.Get(modelId);
        if (entity is null) return;
        if (StringComparer.OrdinalIgnoreCase.Equals(entity.EntityType, "monster"))
        {
            SelectMonsterEntity(entity.EntityId);
            return;
        }
        var model = entity.FindResourceByRole("model");
        if (model is not null) SelectModelCode(Path.GetFileNameWithoutExtension(DqixSemanticEntity.FileNameOf(model.RelativePath)));
    }

    public void DisposeWorkflow()
    {
        if (_disposed) return;
        _disposed = true;
        _modelBrowser.FrameRendered -= OnFrameRendered;
        _modelBrowser.JointSelectionChanged -= OnJointSelectionChanged;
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
            _frameHandoff.SetResolvedContext(_selectionGeneration, _selectedContextId);
            RefreshModelState();
            return;
        }
        _selectedContextId = matches[0].Id;
        _frameHandoff.SetResolvedContext(_selectionGeneration, _selectedContextId);
        BeginModelFrameSample(matches[0].Id, _pendingEntityId.Length == 0 ? "Models" : "Monsters",
            _pendingEntityId.Length == 0 ? "models" : "monsters");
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
            _frameHandoff.SetResolvedContext(_selectionGeneration, _selectedContextId);
            RefreshModelState();
            return;
        }
        _selectedContextId = matches[0].Id;
        _frameHandoff.SetResolvedContext(_selectionGeneration, _selectedContextId);
        BeginModelFrameSample(matches[0].Id, "Monsters", "monsters");
        FlowDiagnostic("monster-frame-request", $"select-context={matches[0].Id}; source={matches[0].Source}; native={matches[0].NativePath}");
        _modelBrowser.SelectContext(matches[0].Id);
    }

    private void BeginModelFrameSample(string contextId, string page, string pageId)
    {
        _pendingFrameContextId = contextId;
        _pendingFramePage = page;
        _pendingFramePageId = pageId;
        _pendingFrameCold = UiPerformance.BeginCold("viewport|model|" + contextId);
        _pendingFrameClock = UiPerformance.StartClock();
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
        var cacheOk = _modelBrowser.PreloadCurrentModelAnimations(out var preparedClipCount, out var cachedBytes, out var cacheReason);
        var totalClipCount = _modelBrowser.Clips.Count;
        var cacheComplete = cacheOk && preparedClipCount == totalClipCount;
        FlowDiagnostic("monster-animation-cache", $"ok={cacheOk}; preparedClipCount={preparedClipCount}; totalClipCount={totalClipCount}; cachedBytes={cachedBytes}; reason={cacheReason}");
        _animationCacheNotice = cacheComplete
            ? ""
            : $"Animation preload incomplete: {preparedClipCount}/{totalClipCount} clips prepared, {cachedBytes:N0} bytes cached · {cacheReason}";
        _autoplayNotice = "";
        RefreshModelState(allowAutoplay: true, forceAutoplay: true);
        AlignCameraToThumbnailRecipe();
        var result = _modelBrowser.CurrentResult;
        var mesh = result?.Mesh;
        FlowDiagnostic("monster-model-loaded", $"context={_modelBrowser.CurrentContext?.Id}; native={_modelBrowser.CurrentContext?.NativePath}; disposition={_modelBrowser.CurrentContext?.LastDisposition}; parts={mesh?.Parts.Count ?? 0}; triangles={mesh?.Triangles ?? 0}; textures={RenderedTextureCount}");
        _partVisibility.ClearSelection();
        RebuildPartVisibilityList(mesh);
        if (_showTextures) _ = LoadTextureInspectorAsync();
    });
    private void OnModelSelectionChanged() => Dispatch(() => RefreshModelState(allowAutoplay: false));

    private void AlignCameraToThumbnailRecipe()
    {
        _preserveCameraOnViewportResize = false;
        FitCameraToThumbnailRecipe(resetAngle: true);
    }

    private void FitCameraToThumbnailRecipe(bool resetAngle)
    {
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var width = (int)Math.Ceiling(_viewport.Bounds.Width);
        var height = (int)Math.Ceiling(_viewport.Bounds.Height);
        if (mesh is null || width <= 0 || height <= 0) return;

        // The reset anchor is measured from the named stand pose, never whichever clip
        // happened to be first in the converter output.
        var standIndex = FindStandIndex(mesh.Clips);
        var active = _animationList.SelectedItem as ClipChoice;
        var activeIndex = active is null ? -1 : mesh.Clips.FindIndex(clip => StringComparer.Ordinal.Equals(clip.Name, active.Name));
        var activeSeconds = activeIndex >= 0
            ? Math.Clamp(_modelBrowser.AnimationFrame / Math.Max(1.0, DqixModelSkin.SampleRate(mesh.Clips[activeIndex])), 0, Math.Max(0, mesh.Clips[activeIndex].Duration))
            : 0;
        if (DqixModelSkin.Supported(mesh)) DqixModelSkin.Pose(mesh, standIndex >= 0 ? standIndex : -1, 0);
        // Build the camera target while the mesh is in its Stand/idle/rest anchor pose.
        // UpdateGridFloorPlane temporarily poses that anchor too, then restores the active
        // Appear/action clip; computing Frame after it would silently frame the active pose.
        var target = DqixModelThumbnailFraming.Frame(mesh, resetAngle ? DqixModelThumbnailRecipe.CanonicalYaw : _modelBrowser.CurrentCamera.Yaw,
            resetAngle ? DqixModelThumbnailRecipe.CanonicalPitch : _modelBrowser.CurrentCamera.Pitch, width, height);
        UpdateGridFloorPlane(mesh);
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
        var forward = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Vector(
            camera.Center.X - camera.Position.X, camera.Center.Y - camera.Position.Y, camera.Center.Z - camera.Position.Z));
        if (forward.LengthSquared() < 1e-18f) return;
        var right = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(forward, AvaloniaCameraMath.Vector(0, 1, 0)));
        if (right.LengthSquared() < 1e-18f) return;
        var up = AvaloniaCameraMath.Normalize(AvaloniaCameraMath.Cross(right, forward));
        if (up.LengthSquared() < 1e-18f) return;
        var scale = camera.Distance * 0.0015;
        if (scale <= 0) return;
        var centerDeltaX = target.Center.X - camera.Center.X;
        var centerDeltaY = target.Center.Y - camera.Center.Y;
        var centerDeltaZ = target.Center.Z - camera.Center.Z;
        var dx = -(centerDeltaX * right.X + centerDeltaY * right.Y + centerDeltaZ * right.Z) / scale;
        var dy = (centerDeltaX * up.X + centerDeltaY * up.Y + centerDeltaZ * up.Z) / scale;
        if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6) _modelBrowser.Pan(dx, dy);
    }

    private void UpdateGridFloorPlane(DqixModelMesh mesh)
    {
        if (mesh is null) return;
        var active = _animationList.SelectedItem as ClipChoice;
        var activeIndex = active is null ? -1 : mesh.Clips.FindIndex(clip => StringComparer.Ordinal.Equals(clip.Name, active.Name));
        var activeSeconds = activeIndex >= 0
            ? Math.Clamp(_modelBrowser.AnimationFrame / Math.Max(1.0, DqixModelSkin.SampleRate(mesh.Clips[activeIndex])), 0, Math.Max(0, mesh.Clips[activeIndex].Duration))
            : 0;
        var standIndex = FindStandIndex(mesh.Clips);
        var posedForFloor = DqixModelSkin.Supported(mesh);
        if (posedForFloor) DqixModelSkin.Pose(mesh, standIndex >= 0 ? standIndex : -1, 0);

        var minX = double.PositiveInfinity; var minY = double.PositiveInfinity; var minZ = double.PositiveInfinity;
        var maxX = double.NegativeInfinity; var maxY = double.NegativeInfinity; var maxZ = double.NegativeInfinity;
        foreach (var part in mesh.Parts)
        {
            if (part is null || part.HiddenByNodeVisibility || part.Positions is null || part.Indices is null) continue;
            for (var i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                var ia = part.Indices[i]; var ib = part.Indices[i + 1]; var ic = part.Indices[i + 2];
                if ((uint)ia >= (uint)part.Positions.Count || (uint)ib >= (uint)part.Positions.Count || (uint)ic >= (uint)part.Positions.Count) continue;
                var a = part.Positions[ia]; var b = part.Positions[ib]; var c = part.Positions[ic];
                var ab = new Vector3((float)(b.X - a.X), (float)(b.Y - a.Y), (float)(b.Z - a.Z));
                var ac = new Vector3((float)(c.X - a.X), (float)(c.Y - a.Y), (float)(c.Z - a.Z));
                if (Vector3.Cross(ab, ac).LengthSquared() < 1e-16f) continue;
                Include(a.X, a.Y, a.Z); Include(b.X, b.Y, b.Z); Include(c.X, c.Y, c.Z);
            }
        }

        if (posedForFloor)
        {
            if (activeIndex >= 0) DqixModelSkin.Pose(mesh, activeIndex, activeSeconds);
            else DqixModelSkin.Pose(mesh, -1, 0);
        }

        if (double.IsPositiveInfinity(minY)) return;
        var height = Math.Max(0.01, maxY - minY);
        var scale = Math.Max(0.01, height / 6.0);
        _modelBrowser.SetGridFloorPlane(new Vector3((float)((minX + maxX) * 0.5), (float)minY, (float)((minZ + maxZ) * 0.5)), Vector3.UnitY, scale);

        void Include(double x, double y, double z)
        {
            minX = Math.Min(minX, x); minY = Math.Min(minY, y); minZ = Math.Min(minZ, z);
            maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); maxZ = Math.Max(maxZ, z);
        }
    }

    private void RefreshModelState(bool allowAutoplay = true, bool forceAutoplay = false)
    {
        if (_disposed) return;
        if (_pendingModelCode.Length > 0)
        {
            var current = _modelBrowser.CurrentContext;
            var modelMesh = _modelBrowser.CurrentResult?.Mesh;
            _heading.Text = "Model " + _pendingModelCode;
            _modelBaseNote = modelMesh is null
                ? "Model " + _pendingModelCode + " · no renderable geometry: " + (current?.LastDisposition ?? _modelBrowser.LastError ?? "renderer has no geometry result")
                : modelMesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
            UpdateModelNotice();
            RefreshClips(allowAutoplay, forceAutoplay);
            RefreshBoneHierarchy();
            return;
        }
        var entity = _semanticIndex.Get(_pendingEntityId);
        var resource = entity is null ? null : BodyModelResource(entity);
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        _heading.Text = entity is null ? "Unknown monster" : _semanticIndex.EntityLabel(entity, "en", DqixSemanticNameMode.InGame);
        UpdateMonsterIdentityHeader();
        _modelBaseNote = mesh is null
            ? "No renderable geometry: " + (_modelBrowser.CurrentContext?.LastDisposition ?? _modelBrowser.LastError ?? "renderer has no geometry result")
            : mesh.Parts.Count.ToString("N0", CultureInfo.InvariantCulture) + " parts · " + RenderedTextureCount.ToString("N0", CultureInfo.InvariantCulture) + " textures";
        UpdateModelNotice();
        RefreshClips(allowAutoplay, forceAutoplay);
        RefreshBoneHierarchy();
    }

    private void UpdateMonsterIdentityHeader()
    {
        var entity = _selectedEntity;
        if (entity is null || !StringComparer.OrdinalIgnoreCase.Equals(entity.EntityType, "monster"))
        {
            _identityLine.Text = "";
            _variantMarkerText.Text = "";
            ToolTip.SetTip(_variantMarker, null);
            _variantMarker.IsVisible = false;
            return;
        }

        var hasBestiaryNumber = entity.BestiaryNumber is > 0;
        var bestiary = hasBestiaryNumber
            ? "Bestiary #" + entity.BestiaryNumber.GetValueOrDefault().ToString("D3", CultureInfo.InvariantCulture)
            : "Bestiary unknown";
        var level = entity.Level.HasValue
            ? "Level " + entity.Level.Value.ToString(CultureInfo.InvariantCulture)
            : "Level unknown";
        var model = !String.IsNullOrWhiteSpace(entity.ModelCode) ? "Model ID " + entity.ModelCode : "Model ID unknown";
        _identityLine.Text = bestiary + "  |  " + level + "  |  " + model;

        var sharedModel = entity.SharedModelMonsterNumbers.Count > 0;
        var sameBestiary = entity.SameBestiaryMonsterNumbers.Count > 0;
        if (!sharedModel && !sameBestiary)
        {
            _variantMarkerText.Text = "";
            ToolTip.SetTip(_variantMarker, null);
            _variantMarker.IsVisible = false;
            return;
        }

        _variantMarkerText.Text = sharedModel
            ? "Shared model"
            : hasBestiaryNumber
                ? "Variant #" + entity.BestiaryNumber.GetValueOrDefault().ToString("D3", CultureInfo.InvariantCulture)
                : "Variant (bestiary unknown)";
        ToolTip.SetTip(_variantMarker, ExplainMonsterDuplicate(entity, sharedModel));
        _variantMarker.IsVisible = true;
    }

    private string ExplainMonsterDuplicate(DqixSemanticEntity entity, bool sharedModel)
    {
        var peerNumbers = sharedModel ? entity.SharedModelMonsterNumbers : entity.SameBestiaryMonsterNumbers;
        var peers = peerNumbers.Select(number => _semanticIndex.Get("monster:" + number.ToString("D4", CultureInfo.InvariantCulture)))
            .Where(candidate => candidate is not null).ToArray();
        var peer = peers.FirstOrDefault(candidate => entity.Level.HasValue && candidate!.Level.HasValue && candidate.Level.Value != entity.Level.Value)
            ?? peers.FirstOrDefault();
        if (peer is null)
            return "The verified index records a related monster row, but does not explain why this record repeats.";
        var peerName = _semanticIndex.EntityLabel(peer, "en", DqixSemanticNameMode.InGame);
        var relation = sharedModel
            ? "model " + (!String.IsNullOrWhiteSpace(entity.ModelCode) ? entity.ModelCode : "unknown")
            : "bestiary number " + (entity.BestiaryNumber is > 0 ? entity.BestiaryNumber.Value.ToString("D3", CultureInfo.InvariantCulture) : "unknown");
        if (!sharedModel && entity.BestiaryNumber is not > 0)
            return "The verified index links these rows while their bestiary numbers are unknown; it does not establish why they repeat.";
        if (entity.Level.HasValue && peer.Level.HasValue && entity.Level.Value != peer.Level.Value)
            return "The " + relation + " is also linked to " + peerName + " at level " + peer.Level.Value.ToString(CultureInfo.InvariantCulture)
                + "; this record is level " + entity.Level.Value.ToString(CultureInfo.InvariantCulture) + ".";
        if (!sharedModel && !StringComparer.Ordinal.Equals(entity.ModelCode, peer.ModelCode))
            return "Shares " + relation + " with " + peerName + ", but the model ids differ; the index does not explain the visual difference.";
        return "The " + relation + " is also linked to " + peerName + "; the index does not say why these records are separate.";
    }

    private void UpdateModelNotice()
    {
        var baseText = _modelBaseNote;
        if (!string.IsNullOrWhiteSpace(_animationCacheNotice)) baseText += " · " + _animationCacheNotice;
        if (!string.IsNullOrWhiteSpace(_autoplayNotice)) baseText += " · " + _autoplayNotice;
        _selectionNote.Text = baseText;
    }

    private void RefreshClips(bool allowAutoplay = true, bool forceAutoplay = false)
    {
        var sameContext = StringComparer.Ordinal.Equals(_clipsContextId, _selectedContextId);
        var oldName = sameContext ? _activeClipName : null;
        _clipsContextId = _selectedContextId;
        var usedLabels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var choices = _modelBrowser.Clips
            .Select(clip => new ClipChoice(clip.Name, UniqueClipLabel(ReadableClipLabel(clip.Name), usedLabels),
                DqixModelSkin.Frames(clip), DqixModelSkin.SampleRate(clip), clip.Duration))
            .Where(choice => choice.Frames > 0 && choice.SampleRate > 0)
            .Select((choice, index) => (choice, index))
            .OrderBy(pair => ClipOrder(pair.choice.Name))
            .ThenBy(pair => ClipVariantOrder(pair.choice.DisplayName))
            .ThenBy(pair => pair.choice.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(pair => pair.index)
            .Select(pair => pair.choice)
            .ToArray();
        _standClip = ChooseStandClip(choices);
        var appear = ChooseAppearClip(choices);
        FlowDiagnostic("stand-clip-choice", _standClip is null
            ? $"context={_selectedContextId}; choice=rest pose; reason=no stand/idle-named clip"
            : $"context={_selectedContextId}; choice={_standClip.Name}; reason={StandChoiceReason(_standClip.Name)}; frames={_standClip.Frames}");
        var startMonsterAutoplay = allowAutoplay && (forceAutoplay || !sameContext || oldName is null);
        if (!sameContext) _pickedClips.Clear();
        var active = choices.FirstOrDefault(choice => StringComparer.Ordinal.Equals(choice.Name, oldName)) ?? _standClip ?? appear;
        _updatingControls = true;
        try
        {
            _animationList.Items.Clear();
            RebuildClipButtons(choices);
            foreach (var choice in choices)
            {
                _animationList.Items.Add(choice);
            }
            if (active is not null)
            {
                _animationList.SelectedItem = active;
            }
        }
        finally { _updatingControls = false; }
        if (active is not null)
        {
            if (!StringComparer.Ordinal.Equals(_activeClipName, active.Name))
                _modelBrowser.SelectClip(active.Name);
            _activeClipName = active.Name;
            if (startMonsterAutoplay) StartMonsterAutoplay(appear);
        }
        else
        {
            _modelBrowser.ClearClip();
            _modelBrowser.Loop = false;
            _activeClipName = null;
            if (startMonsterAutoplay) StartMonsterAutoplay(appear);
        }
        UpdateModelNotice();
        HighlightActiveClip();
        UpdateFrameControls();
    }

    private void RebuildClipButtons(IReadOnlyList<ClipChoice> choices)
    {
        _clipButtons.Clear();
        _clipButtonPanel.Children.Clear();
        foreach (var clip in choices)
        {
            var button = Button(clip.DisplayName, () => PlayClipOnce(clip, restart: true));
            button.Padding = new Thickness(9, 5);
            button.Margin = new Thickness(2);
            button.MinWidth = 72;
            button.FontSize = 10.5;
            ToolTip.SetTip(button, clip.Name);
            _clipButtons.Add((clip, button));
            _clipButtonPanel.Children.Add(button);
        }
        HighlightActiveClip();
    }

    private void PlaySelectedClip()
    {
        if (CurrentClipChoice is not { } clip)
        {
            if (_standClip is not null) PlayStand();
            return;
        }
        if (IsStand(clip.Name))
        {
            PlayStand();
            return;
        }
        if (_userLoopEnabled) BeginLoop(clip, restart: false);
        else BeginOneShot(clip, restart: false);
    }

    private void TogglePlayback()
    {
        if (_modelBrowser.IsAnimating)
        {
            _oneShotCompletionExpected = false;
            _modelBrowser.PauseAnimation();
            UpdateFrameReadout();
            return;
        }
        if (CurrentClipChoice is not { } clip) { PlaySelectedClip(); return; }
        if (IsStand(clip.Name)) PlayStand(restart: false);
        else if (_userLoopEnabled) BeginLoop(clip, restart: false);
        else BeginOneShot(clip, restart: false);
        UpdateFrameReadout();
    }

    public bool HandleAnimationShortcut(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (!_pageGrid.IsVisible || !_previewPage.IsVisible || _showTextures || _modelBrowser.CurrentResult?.Mesh is null) return false;
        var shortcut = AnimationPlaybackControls.Resolve(key, textInputFocused: false, modifiers: modifiers);
        switch (shortcut.Action)
        {
            case AnimationControlAction.TogglePlayback: TogglePlayback(); return true;
            case AnimationControlAction.PreviousFrame: StepFrame(-1); return true;
            case AnimationControlAction.NextFrame: StepFrame(1); return true;
            case AnimationControlAction.FirstFrame: SetFrame(0); return true;
            case AnimationControlAction.LastFrame: SetFrame((CurrentClipChoice?.Frames ?? 1) - 1); return true;
            case AnimationControlAction.ToggleLoop: _loopToggle.IsChecked = AnimationPlaybackControls.ToggleLoop(_loopToggle.IsChecked == true); return true;
            case AnimationControlAction.FitModel:
                _preserveCameraOnViewportResize = false;
                _modelBrowser.Fit();
                return true;
            case AnimationControlAction.SelectClip:
                if (shortcut.ClipIndex < 0 || shortcut.ClipIndex >= _clipButtons.Count) return false;
                PlayClipOnce(_clipButtons[shortcut.ClipIndex].Clip, restart: true);
                return true;
            default: return false;
        }
    }

    private void SetFrame(int frame)
    {
        if (_restPoseActive) return;
        var clip = CurrentClipChoice;
        if (clip is null || clip.Frames <= 0) return;
        _oneShotCompletionExpected = false;
        _modelBrowser.ScrubAnimation(Math.Clamp(frame, 0, clip.Frames - 1));
        UpdateFrameReadout();
    }

    private async Task ExportSelectedClipAsync()
    {
        var clipChoice = CurrentClipChoice;
        var clips = _modelBrowser.CurrentResult?.Mesh?.Clips;
        var clip = clipChoice is null ? null : clips?.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Name, clipChoice.Name));
        if (clip is null) { _selectionNote.Text = "Selected clip export refused: no decoded clip data is available."; return; }
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _selectionNote.Text = "Clip export picker is unavailable."; return; }
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export decoded animation clip JSON",
            SuggestedFileName = (string.IsNullOrWhiteSpace(clip.Name) ? "animation" : clip.Name) + ".json",
            DefaultExtension = "json",
            FileTypeChoices = new[] { new FilePickerFileType("JSON animation clip") { Patterns = new[] { "*.json" } } }
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var written = AnimationPlaybackControls.ExportClip(clip, path, out var message);
            _selectionNote.Text = written is null ? message : "Exported decoded clip: " + Path.GetFileName(written);
        }
        catch (Exception ex) { _selectionNote.Text = "Clip export refused: " + ex.Message; }
    }

    // Monster Autoplay: Appear plays once, then Stand (or idle) loops. Picked actions play
    // once and return to that loop unless the user has enabled Loop.
    private void StartMonsterAutoplay(ClipChoice? appear)
    {
        if (!AnimationPlaybackControls.ShouldPlayAppearThenStand(_appearThenStandToggle.IsChecked == true)) appear = null;
        if (_userLoopEnabled)
        {
            _autoplayNotice = "Loop is on; choose a clip to play it in a loop.";
            _modelBrowser.Loop = false;
            UpdateModelNotice();
            return;
        }
        if (appear is not null)
        {
            _autoplayNotice = _standClip is null
                ? "Monster Autoplay: Appear once, then native rest pose (no Stand or idle clip)."
                : $"Monster Autoplay: {appear.DisplayName} once, then {_standClip.DisplayName} loop.";
            BeginOneShot(appear, restart: true);
        }
        else if (_standClip is not null)
        {
            _autoplayNotice = "Monster Autoplay: no Appear clip; " + _standClip.DisplayName + " loop.";
            PlayStand(restart: true);
        }
        else
        {
            _autoplayNotice = "Monster Autoplay: no Appear, Stand, or idle clip; native rest pose selected.";
            _modelBrowser.ClearClip();
            _modelBrowser.Loop = false;
            _activeClipName = null;
            SetRestPoseState(true);
            FlowDiagnostic("monster-autoplay-choice", $"context={_selectedContextId}; choice=native rest pose; reason=no appear, stand, or idle clip");
        }
        UpdateModelNotice();
    }

    private void PlayStand(bool restart = false)
    {
        if (_standClip is null) return;
        SetRestPoseState(false);
        _playbackGeneration++;
        _oneShotClipName = null;
        _oneShotCompletionExpected = false;
        if (restart && StringComparer.Ordinal.Equals(_activeClipName, _standClip.Name))
            _modelBrowser.StopAnimation();
        _modelBrowser.Loop = true;
        _activeClipName = _standClip.Name;
        BeginClipSwitchTiming(_standClip);
        _modelBrowser.PlayAnimation(_standClip.Name);
        SelectClipInViews(_standClip);
        HighlightActiveClip();
    }

    private void PlayClipOnce(ClipChoice clip, bool restart)
    {
        if (_restPoseActive)
        {
            _activeClipName = clip.Name;
            SelectClipInViews(clip);
            HighlightActiveClip();
            UpdateBoneFacts();
            return;
        }
        if (IsStand(clip.Name)) { PlayStand(restart: true); return; }
        if (_userLoopEnabled) BeginLoop(clip, restart);
        else BeginOneShot(clip, restart);
    }

    private void BeginOneShot(ClipChoice clip, bool restart)
    {
        SetRestPoseState(false);
        _playbackGeneration++;
        _oneShotClipName = clip.Name;
        _oneShotContextId = _selectedContextId;
        _oneShotCompletionExpected = true;
        if (restart && StringComparer.Ordinal.Equals(_activeClipName, clip.Name))
            _modelBrowser.StopAnimation();
        _modelBrowser.Loop = false;
        _activeClipName = clip.Name;
        BeginClipSwitchTiming(clip);
        _modelBrowser.PlayAnimation(clip.Name);
        SelectClipInViews(clip);
        HighlightActiveClip();
    }

    private void BeginLoop(ClipChoice clip, bool restart)
    {
        SetRestPoseState(false);
        _playbackGeneration++;
        _oneShotClipName = null;
        _oneShotCompletionExpected = false;
        if (restart && StringComparer.Ordinal.Equals(_activeClipName, clip.Name))
            _modelBrowser.StopAnimation();
        _modelBrowser.Loop = true;
        _activeClipName = clip.Name;
        BeginClipSwitchTiming(clip);
        _modelBrowser.PlayAnimation(clip.Name);
        SelectClipInViews(clip);
        HighlightActiveClip();
    }

    private void BeginClipSwitchTiming(ClipChoice clip)
    {
        _pendingClipSwitchName = clip.Name;
        _pendingClipSwitchContextId = _selectedContextId;
        _pendingClipSwitchCold = _pickedClips.Add(_selectedContextId + "\0" + clip.Name);
        _pendingClipSwitchClock = Stopwatch.StartNew();
    }

    private void SelectClipInViews(ClipChoice clip)
    {
        _updatingControls = true;
        try
        {
            _animationList.SelectedItem = clip;
        }
        finally { _updatingControls = false; }
        _activeClipName = clip.Name;
        UpdateFrameControls();
    }

    private void HighlightActiveClip()
    {
        foreach (var (clip, button) in _clipButtons)
        {
            var active = StringComparer.Ordinal.Equals(clip.Name, _activeClipName);
            button.Background = Brush(active ? "#123B2D" : "#202B36");
            button.BorderBrush = Brush(active ? "#52C69A" : "#364654");
            button.Foreground = Brush(active ? "#8FE8C4" : "#E2EAF0");
        }
    }

    private ClipChoice? CurrentClipChoice => _animationList.SelectedItem as ClipChoice;

    private void RefreshBoneHierarchy()
    {
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var jointCount = mesh?.JointParent?.Length ?? 0;
        var hasSkeleton = mesh is not null && jointCount > 0 && mesh.BindPositions is { Length: > 0 };
        _boneTreeSync = true;
        try
        {
            _boneTree.Items.Clear();
            _boneTree.SelectedItem = null;
        }
        finally { _boneTreeSync = false; }
        _boneTree.IsVisible = hasSkeleton;
        _boneEmptyMessage.IsVisible = !hasSkeleton;
        _skeletonToggle.IsEnabled = hasSkeleton;
        _restPoseToggle.IsEnabled = hasSkeleton;
        if (!hasSkeleton || mesh is null) { UpdateBoneFacts(); return; }

        var nodes = new TreeViewItem[jointCount];
        for (var index = 0; index < jointCount; index++)
        {
            nodes[index] = new TreeViewItem { Header = "Joint " + index.ToString(CultureInfo.InvariantCulture), Tag = index, IsExpanded = index == 0 };
        }
        var roots = new List<TreeViewItem>();
        for (var index = 0; index < jointCount; index++)
        {
            var parent = mesh.JointParent![index];
            if (parent >= 0 && parent < index)
                nodes[parent].Items.Add(nodes[index]);
            else
                roots.Add(nodes[index]);
        }
        if (roots.Count == 0) roots.Add(nodes[0]);
        foreach (var root in roots) _boneTree.Items.Add(root);
        if (_modelBrowser.SelectedJointIndex >= 0 && _modelBrowser.SelectedJointIndex < jointCount)
        {
            var selected = nodes[_modelBrowser.SelectedJointIndex];
            selected.IsSelected = true;
            _boneTreeSync = true;
            try { _boneTree.SelectedItem = selected; } finally { _boneTreeSync = false; }
        }
        UpdateBoneFacts();
    }

    private void OnJointSelectionChanged(int jointIndex)
    {
        if (_disposed) return;
        Dispatch(() =>
        {
            if (_disposed) return;
            _boneTreeSync = true;
            try
            {
                var selected = FindBoneNode(_boneTree.Items, jointIndex);
                _boneTree.SelectedItem = selected;
                if (selected is not null) selected.IsSelected = true;
            }
            finally { _boneTreeSync = false; }
            UpdateBoneFacts();
        });
    }

    private static TreeViewItem? FindBoneNode(IEnumerable items, int jointIndex)
    {
        foreach (var value in items)
        {
            if (value is not TreeViewItem item) continue;
            if (item.Tag is int index && index == jointIndex) return item;
            var nested = FindBoneNode(item.Items, jointIndex);
            if (nested is not null) return nested;
        }
        return null;
    }

    private void UpdateBoneFacts()
    {
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        var joint = _modelBrowser.SelectedJointIndex;
        if (mesh is null || mesh.JointParent is null || joint < 0 || joint >= mesh.JointParent.Length
            || mesh.JointRestLocal is null || joint >= mesh.JointRestLocal.Length)
        {
            _boneFacts.Text = "Select a joint to inspect its stored local transform.";
            return;
        }
        var clip = CurrentClipChoice;
        var clipIndex = -1;
        var seconds = 0.0;
        if (!_restPoseActive && clip is not null)
        {
            clipIndex = mesh.Clips.FindIndex(item => StringComparer.Ordinal.Equals(item.Name, clip.Name));
            if (clipIndex >= 0) seconds = _modelBrowser.AnimationFrame / Math.Max(1.0, clip.SampleRate);
        }
        var local = DqixModelSkin.JointLocalMatrix(mesh, joint, clipIndex, seconds, _modelBrowser.SmoothMotion);
        var sx = Math.Sqrt(local.M11 * local.M11 + local.M12 * local.M12 + local.M13 * local.M13);
        var sy = Math.Sqrt(local.M21 * local.M21 + local.M22 * local.M22 + local.M23 * local.M23);
        var sz = Math.Sqrt(local.M31 * local.M31 + local.M32 * local.M32 + local.M33 * local.M33);
        string rotation = "unavailable";
        if (sx > 1e-12 && sy > 1e-12 && sz > 1e-12)
        {
            var rotationMatrix = new Matrix4x4(
                (float)(local.M11 / sx), (float)(local.M12 / sx), (float)(local.M13 / sx), 0,
                (float)(local.M21 / sy), (float)(local.M22 / sy), (float)(local.M23 / sy), 0,
                (float)(local.M31 / sz), (float)(local.M32 / sz), (float)(local.M33 / sz), 0,
                0, 0, 0, 1);
            var q = Quaternion.CreateFromRotationMatrix(rotationMatrix);
            rotation = $"({q.X:0.000}, {q.Y:0.000}, {q.Z:0.000}, {q.W:0.000})";
        }
        var parent = mesh.JointParent[joint];
        _boneFacts.Text = "Joint ID: " + joint.ToString(CultureInfo.InvariantCulture)
            + (parent >= 0 ? "  Parent ID: " + parent.ToString(CultureInfo.InvariantCulture) : "  Parent ID: none")
            + "\nLocal position: (" + local.OffsetX.ToString("0.000", CultureInfo.InvariantCulture) + ", " + local.OffsetY.ToString("0.000", CultureInfo.InvariantCulture) + ", " + local.OffsetZ.ToString("0.000", CultureInfo.InvariantCulture) + ")"
            + "\nLocal rotation quaternion: " + rotation
            + "\nLocal scale: (" + sx.ToString("0.000", CultureInfo.InvariantCulture) + ", " + sy.ToString("0.000", CultureInfo.InvariantCulture) + ", " + sz.ToString("0.000", CultureInfo.InvariantCulture) + ")"
            + "\nPose: " + (_restPoseActive ? "rest" : (clip?.DisplayName ?? "rest")) + " | frame " + (_restPoseActive ? "-" : (_modelBrowser.AnimationFrame + 1).ToString(CultureInfo.InvariantCulture));
    }

    private void StepFrame(int delta)
    {
        if (_restPoseActive) return;
        var clip = CurrentClipChoice;
        if (clip is null || clip.Frames <= 0) return;
        SetFrame(AnimationPlaybackControls.StepFrame(_modelBrowser.AnimationFrame, delta, clip.Frames));
    }

    private void SetRestPoseState(bool active)
    {
        _restPoseActive = active;
        _updatingControls = true;
        try { _restPoseToggle.IsChecked = active; }
        finally { _updatingControls = false; }
        UpdateFrameControls();
    }

    private void UpdateFrameControls()
    {
        var clip = CurrentClipChoice;
        var frames = clip?.Frames ?? 0;
        _updatingControls = true;
        try
        {
            _frameSlider.Maximum = Math.Max(0, frames - 1);
            _frameSlider.IsEnabled = frames > 0 && !_restPoseActive;
            _previousFrameButton.IsEnabled = frames > 0 && !_restPoseActive;
            _nextFrameButton.IsEnabled = frames > 0 && !_restPoseActive;
            _frameSlider.Value = Math.Clamp(_modelBrowser.AnimationFrame, 0, Math.Max(0, frames - 1));
            _frameLabel.Text = _restPoseActive ? "Rest pose" : AnimationPlaybackControls.FrameText(_modelBrowser.AnimationFrame, frames);
            _loopToggle.IsChecked = _userLoopEnabled;
            _playButton.Content = AnimationPlaybackControls.PlayButtonText(_modelBrowser.IsAnimating);
            _timeReadout.Text = _restPoseActive ? "Rest pose" : AnimationPlaybackControls.TimeText(_modelBrowser.AnimationTime,
                clip is null ? 0 : clip.Duration > 0 ? clip.Duration : clip.Frames / Math.Max(1.0, clip.SampleRate));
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
            _frameSlider.IsEnabled = frames > 0 && !_restPoseActive;
            _previousFrameButton.IsEnabled = frames > 0 && !_restPoseActive;
            _nextFrameButton.IsEnabled = frames > 0 && !_restPoseActive;
            _frameSlider.Value = Math.Clamp(_modelBrowser.AnimationFrame, 0, Math.Max(0, frames - 1));
            _frameLabel.Text = _restPoseActive ? "Rest pose" : AnimationPlaybackControls.FrameText(_modelBrowser.AnimationFrame, frames);
            _playButton.Content = AnimationPlaybackControls.PlayButtonText(_modelBrowser.IsAnimating);
            var clip = CurrentClipChoice;
            _timeReadout.Text = _restPoseActive ? "Rest pose" : AnimationPlaybackControls.TimeText(_modelBrowser.AnimationTime,
                clip is null ? 0 : clip.Duration > 0 ? clip.Duration : clip.Frames / Math.Max(1.0, clip.SampleRate));
        }
        finally { _updatingControls = false; }
    }

    private void OnFrameRendered(DqixModelFrame frame, string backend, string reason)
    {
        if (frame is null) return;
        var frameContextId = _modelBrowser.CurrentContext?.Id;
        var frameGeneration = _selectionGeneration;
        if (!_frameHandoff.AcceptVisibleFrame(frameGeneration, frameContextId, frame.HasVisibleGeometry))
        {
            FlowDiagnostic("monster-frame-result-ignored", $"selected={_selectedContextId}; frameContext={frameContextId}; visible={frame.HasVisibleGeometry}; generation={frameGeneration}");
            return;
        }
        var firstFrameClock = StringComparer.Ordinal.Equals(_pendingFrameContextId, _selectedContextId)
            ? _pendingFrameClock : null;
        var firstFramePage = _pendingFramePage;
        var firstFramePageId = _pendingFramePageId;
        var firstFrameCold = _pendingFrameCold;
        var firstFrameContextId = _pendingFrameContextId;
        _pendingFrameClock = null;
        var clipSwitchClock = StringComparer.Ordinal.Equals(_pendingClipSwitchContextId, _selectedContextId)
            && StringComparer.Ordinal.Equals(_pendingClipSwitchName, _activeClipName) ? _pendingClipSwitchClock : null;
        var clipSwitchName = _pendingClipSwitchName;
        var clipSwitchContextId = _pendingClipSwitchContextId;
        var clipSwitchCold = _pendingClipSwitchCold;
        _pendingClipSwitchClock = null;
        FlowDiagnostic("monster-frame-result", $"width={frame.Width}; height={frame.Height}; visible={frame.HasVisibleGeometry}; clip={_activeClipName}; backend={backend}; reason={reason}; context={_modelBrowser.CurrentContext?.Id}; native={_modelBrowser.CurrentContext?.NativePath}");
        FlowDiagnostic("monster-frame-presenter", $"hostVisible={IsVisible}; hostBounds={Bounds}; viewportVisible={_viewport.IsVisible}; viewportBounds={_viewport.Bounds}; viewportParent={_viewport.Parent?.GetType().Name}");
        if (clipSwitchClock is not null)
        {
            var elapsed = clipSwitchClock.Elapsed.TotalMilliseconds;
            var temperature = clipSwitchCold ? "cold-first-pick" : "warm-repeat-pick";
            FlowDiagnostic("monster-clip-switch", $"context={clipSwitchContextId}; clip={clipSwitchName}; temperature={temperature}; ms={elapsed:0.###}; visible={frame.HasVisibleGeometry}; cacheExpected=true; reason={reason}");
            UiPerformance.Record("Monsters", "monsters", "viewport", "model", ".nsbmd", "clip switch first frame",
                elapsed, clipSwitchCold, 1, frame.HasVisibleGeometry ? "visible" : "blank",
                $"context={clipSwitchContextId}; clip={clipSwitchName}; cacheExpected=true; reason={reason}");
        }
        var pixels = frame.Pixels.ToArray();
        Dispatch(() =>
        {
            if (_disposed) return;
            _viewport.PresentFrame(frame.Width, frame.Height, pixels, backend, reason);
            _viewport.ShowLiveFrame();
            UpdateModelSurfaceHighlight();
            if (firstFrameClock is not null)
                UiPerformance.Record(firstFramePage, firstFramePageId, "viewport", "model", ".nsbmd",
                    "first frame", UiPerformance.ElapsedMs(firstFrameClock), firstFrameCold, 1, backend,
                    "context=" + firstFrameContextId + "; reason=" + reason);
            _rendererStatus.Text = ReadGpuStatus();
            UpdateBoneFacts();
            ToolTip.SetTip(_rendererStatus, _rendererStatus.Text);
            UpdateFrameReadout();
            QueueOneShotCompletionCheck();
        });
    }

    private void RebuildPartVisibilityList(DqixModelMesh? mesh)
    {
        _partVisibilityItems.Children.Clear();
        if (mesh?.Parts is null) return;
        _partVisibility.Reset(mesh.Parts.Select(part => !part.HiddenByNodeVisibility));
        foreach (var row in ModelPartInspection.Rows(mesh, _partVisibility))
        {
            var partIndex = row.PartIndex;
            var part = mesh.Parts[partIndex];
            var partName = row.Name;
            var check = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = $"Visible · {partName} · mesh {row.MeshId} · {row.TriangleCount} tri · {row.VertexCount} vert · {row.Material} · tex {row.Texture}",
                    TextWrapping = TextWrapping.Wrap
                },
                IsChecked = row.IsVisible,
                FontSize = 9,
                Tag = partIndex,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinWidth = 0
            };
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.Tag is not int selectedIndex || _modelBrowser.CurrentResult?.Mesh?.Parts is not { } parts
                    || selectedIndex < 0 || selectedIndex >= parts.Count) return;
                var visible = check.IsChecked == true;
                if (!_partVisibility.SetVisible(selectedIndex, visible)) return;
                parts[selectedIndex].HiddenByNodeVisibility = !visible;
                _partVisibility.Select(selectedIndex);
                // This existing renderer option queues a fresh GPU frame. Scene matching notices
                // the visibility change and updates the resident render part before drawing.
                _modelBrowser.Wireframe = _modelBrowser.Wireframe;
                UpdateModelSurfaceHighlight();
            };
            var select = PartActionButton("Select", () => SelectPart(partIndex));
            var focus = PartActionButton("Focus", () => FocusPart(partIndex));
            var isolate = PartActionButton("Only", () => SetOnlyPartVisible(partIndex));
            var hide = PartActionButton("Hide", () => SetPartVisible(partIndex, false));
            var export = PartActionButton("Export", () => _ = ExportPartAsync(partIndex));
            var rowPanel = new StackPanel { Spacing = 3 };
            rowPanel.Children.Add(check);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Margin = new Thickness(14, 0, 0, 2) };
            actions.Children.Add(select); actions.Children.Add(focus); actions.Children.Add(isolate); actions.Children.Add(hide); actions.Children.Add(export);
            rowPanel.Children.Add(actions);
            _partVisibilityItems.Children.Add(rowPanel);
        }
        UpdateModelSurfaceHighlight();
    }

    private static Button PartActionButton(string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(7, 2), FontSize = 10 };
        button.Click += (_, _) => action();
        return button;
    }

    private void SetPartVisible(int index, bool visible)
    {
        var parts = _modelBrowser.CurrentResult?.Mesh?.Parts;
        if (parts is null || index < 0 || index >= parts.Count || !_partVisibility.SetVisible(index, visible)) return;
        parts[index].HiddenByNodeVisibility = !visible;
        _modelBrowser.Wireframe = _modelBrowser.Wireframe;
        RebuildPartVisibilityList(_modelBrowser.CurrentResult?.Mesh);
    }

    private void SelectPart(int index)
    {
        if (!_partVisibility.Select(index)) return;
        _modelBrowser.SelectPart(index);
        UpdateModelSurfaceHighlight();
    }

    private void SetOnlyPartVisible(int index)
    {
        var parts = _modelBrowser.CurrentResult?.Mesh?.Parts;
        if (parts is null || index < 0 || index >= parts.Count) return;
        _partVisibility.ShowOnly(index);
        for (var i = 0; i < parts.Count; i++) parts[i].HiddenByNodeVisibility = !_partVisibility.IsVisible(i);
        _modelBrowser.Wireframe = _modelBrowser.Wireframe;
        RebuildPartVisibilityList(_modelBrowser.CurrentResult?.Mesh);
    }

    private void SetAllPartsVisible()
    {
        var parts = _modelBrowser.CurrentResult?.Mesh?.Parts;
        if (parts is null) return;
        _partVisibility.ShowAll();
        foreach (var part in parts) part.HiddenByNodeVisibility = false;
        _modelBrowser.Wireframe = _modelBrowser.Wireframe;
        RebuildPartVisibilityList(_modelBrowser.CurrentResult?.Mesh);
    }

    private void FocusPart(int index)
    {
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        if (mesh?.Parts is null || index < 0 || index >= mesh.Parts.Count) return;
        var part = mesh.Parts[index];
        if (part.Positions.Count == 0) return;
        _partVisibility.Select(index);
        var center = new System.Windows.Media.Media3D.Point3D(part.Positions.Average(p => p.X), part.Positions.Average(p => p.Y), part.Positions.Average(p => p.Z));
        var camera = _modelBrowser.CurrentCamera;
        if (camera.TryProjectPoint(center, _viewport.Bounds.Width, _viewport.Bounds.Height, out var x, out var y, out _))
            _modelBrowser.Pan(-(x - _viewport.Bounds.Width / 2), -(y - _viewport.Bounds.Height / 2));
        UpdateModelSurfaceHighlight();
    }

    private async Task ExportPartAsync(int index)
    {
        var parts = _modelBrowser.CurrentResult?.Mesh?.Parts;
        if (parts is null || index < 0 || index >= parts.Count) return;
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _selectionNote.Text = "Part export picker is unavailable."; return; }
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export mesh part as GLB",
            SuggestedFileName = (string.IsNullOrWhiteSpace(parts[index].ModelName) ? $"part-{index + 1}" : parts[index].ModelName) + ".glb",
            DefaultExtension = "glb",
            FileTypeChoices = new[] { new FilePickerFileType("glTF binary") { Patterns = new[] { "*.glb" } } }
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var written = ModelPartInspection.ExportGlb(parts[index], path, out var message);
            _selectionNote.Text = written is null ? message : $"Exported part and manifest: {Path.GetFileName(written)}";
        }
        catch (Exception ex) { _selectionNote.Text = "Part export refused: " + ex.Message; }
    }

    private void ApplyCameraPreset(int index)
    {
        if (_modelBrowser.CurrentResult is null) return;
        _modelBrowser.ResetCamera();
        var camera = _modelBrowser.CurrentCamera;
        var targetYaw = index switch { 1 => 0.0, 2 => Math.PI / 2, 3 => Math.PI, 4 => 0.0, _ => camera.Yaw };
        var targetPitch = index == 4 ? 1.20 : index == 1 || index == 2 || index == 3 ? 0.0 : camera.Pitch;
        _modelBrowser.Orbit(targetYaw - camera.Yaw, targetPitch - camera.Pitch);
    }

    private async Task ExportViewportPngAsync()
    {
        var provider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (provider is null) { _selectionNote.Text = "PNG save picker is unavailable."; return; }
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export model viewport PNG",
            SuggestedFileName = (_selectedEntity is null ? _pendingModelCode : _selectedEntity.ModelCode) + "-viewport.png",
            DefaultExtension = "png",
            FileTypeChoices = new[] { new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } } }
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!_viewport.SavePng(path)) _selectionNote.Text = "No live model frame is available to export yet.";
        else _selectionNote.Text = "Exported viewport PNG: " + Path.GetFileName(path);
    }

    private void QueueOneShotCompletionCheck()
    {
        if (!_oneShotCompletionExpected || _oneShotClipName is null) return;
        if (_modelBrowser.Loop)
        {
            _oneShotCompletionExpected = false;
            _oneShotClipName = null;
            return;
        }
        var generation = _playbackGeneration;
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || generation != _playbackGeneration || !_oneShotCompletionExpected
                || !StringComparer.Ordinal.Equals(_oneShotContextId, _selectedContextId)
                || !StringComparer.Ordinal.Equals(_oneShotClipName, _activeClipName)) return;

            var clip = _modelBrowser.Clips.FirstOrDefault(item => StringComparer.Ordinal.Equals(item.Name, _oneShotClipName));
            if (clip is null) return;
            var lastFrame = Math.Max(0, DqixModelSkin.Frames(clip) - 1);
            if (_modelBrowser.AnimationFrame < lastFrame) return;

            // The renderer stops a normal one-shot at its authored duration. A clip without
            // duration metadata reaches its final sampled frame but needs the UI to stop it.
            if (_modelBrowser.IsAnimating)
            {
                if (clip.Duration > 0) return;
                _modelBrowser.PauseAnimation();
            }

            _oneShotCompletionExpected = false;
            _oneShotClipName = null;
            if (_standClip is not null) PlayStand(restart: true);
            else
            {
                _modelBrowser.ClearClip();
                _activeClipName = null;
                HighlightActiveClip();
                UpdateFrameControls();
            }
        });
    }

    private void CancelPlaybackForSelectionChange()
    {
        _playbackGeneration++;
        _oneShotCompletionExpected = false;
        _oneShotClipName = null;
        _activeClipName = null;
        if (_modelBrowser.IsAnimating) _modelBrowser.StopAnimation();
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
        _leftPointerDown = point.Properties.IsLeftButtonPressed;
        _pointerMoved = false;
        _dragging = point.Properties.IsLeftButtonPressed || point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
        _panDrag = point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;
        _lastPointer = point.Position;
        if (_dragging) e.Pointer.Capture((IInputElement)sender!);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging) return;
        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _lastPointer.X) > 2 || Math.Abs(position.Y - _lastPointer.Y) > 2) _pointerMoved = true;
        var dx = position.X - _lastPointer.X;
        var dy = position.Y - _lastPointer.Y;
        _lastPointer = position;
        if (_panDrag) _modelBrowser.Pan(dx, dy);
        else _modelBrowser.Orbit(dx * 0.01, dy * 0.01);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var click = _leftPointerDown && !_pointerMoved;
        var position = e.GetPosition(_viewport);
        if (click && _skeletonToggle.IsChecked == true && _viewport.Bounds.Width > 0 && _viewport.Bounds.Height > 0)
            _modelBrowser.SelectJointAt(position.X / _viewport.Bounds.Width, position.Y / _viewport.Bounds.Height,
                _viewport.Bounds.Width, _viewport.Bounds.Height, 14);
        _leftPointerDown = false;
        _dragging = false;
        _panDrag = false;
        e.Pointer.Capture(null);
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _leftPointerDown = false;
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
            ?? choices.FirstOrDefault(choice => StringComparer.OrdinalIgnoreCase.Equals(NormalizeClipName(choice.Name), "idle"))
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name).StartsWith("idle_", StringComparison.Ordinal)
                || NormalizeClipName(choice.Name).StartsWith("idle ", StringComparison.Ordinal));
    }

    private static ClipChoice? ChooseAppearClip(IReadOnlyList<ClipChoice> choices)
    {
        return choices.FirstOrDefault(choice => StringComparer.OrdinalIgnoreCase.Equals(NormalizeClipName(choice.Name), "appear"))
            ?? choices.FirstOrDefault(choice => NormalizeClipName(choice.Name).StartsWith("appear_", StringComparison.Ordinal)
                || NormalizeClipName(choice.Name).StartsWith("appear ", StringComparison.Ordinal));
    }

    private static string StandChoiceReason(string name)
    {
        var normalized = NormalizeClipName(name);
        if (normalized == "stand") return "exact stand clip name";
        if (normalized == "idle") return "exact idle clip name";
        return "idle clip name";
    }

    private static int FindStandIndex(IReadOnlyList<DqixModelClip> clips)
    {
        var choice = ChooseStandClip(clips.Select(clip => new ClipChoice(clip.Name, ReadableClipLabel(clip.Name),
            DqixModelSkin.Frames(clip), DqixModelSkin.SampleRate(clip), clip.Duration)).ToArray());
        if (choice is null) return -1;
        for (var index = 0; index < clips.Count; index++)
            if (StringComparer.Ordinal.Equals(clips[index].Name, choice.Name)) return index;
        return -1;
    }

    private static string NormalizeClipName(string? value) => (value ?? "").Trim().ToLowerInvariant();

    private bool IsStand(string? value)
    {
        return _standClip is not null && StringComparer.Ordinal.Equals(_standClip.Name, value);
    }

    private static string? ActionKind(string? value)
    {
        var name = NormalizeClipName(value);
        if (name == "stand" || name.StartsWith("stand_", StringComparison.Ordinal) || name.StartsWith("stand ", StringComparison.Ordinal)
            || name == "idle" || name.StartsWith("idle_", StringComparison.Ordinal) || name.StartsWith("idle ", StringComparison.Ordinal)) return "Stand";
        if (name == "appear" || name.StartsWith("appear_", StringComparison.Ordinal) || name.StartsWith("appear ", StringComparison.Ordinal)) return "Appear";
        if (name == "run" || name.StartsWith("run_", StringComparison.Ordinal) || name.StartsWith("run ", StringComparison.Ordinal)) return "Run";
        if (name.Contains("walk")) return "Walk";
        if (name.Contains("attack") || name.Contains("atk")) return "Attack";
        if (name.Contains("cast") || name.Contains("spell") || name.Contains("magic")) return "Cast";
        if (name.Contains("damage") || name.Contains("hit")) return "Damage";
        if (name.Contains("defeat") || name.Contains("dead") || name.Contains("death")) return "Defeat";
        return null;
    }

    private static string ReadableClipLabel(string name)
    {
        var readable = Path.GetFileNameWithoutExtension(name).Replace('_', ' ').Replace('-', ' ').Replace('.', ' ').Trim();
        var kind = ActionKind(readable);
        if (kind is null) return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(readable);
        var tokens = kind switch
        {
            "Stand" => new[] { "stand", "idle" },
            "Appear" => new[] { "appear" },
            "Run" => new[] { "run" },
            "Walk" => new[] { "walk" },
            "Attack" => new[] { "attack", "atk" },
            "Cast" => new[] { "cast", "spell", "magic" },
            "Damage" => new[] { "damage", "hit" },
            "Defeat" => new[] { "defeat", "dead", "death" },
            _ => Array.Empty<string>()
        };
        var lower = readable.ToLowerInvariant();
        var token = tokens.FirstOrDefault(candidate => lower.Contains(candidate, StringComparison.Ordinal));
        if (token is null) return kind;
        var index = lower.IndexOf(token, StringComparison.Ordinal);
        var suffix = readable[(index + token.Length)..].Trim(' ', '_', '-', '.', ':');
        if (suffix.StartsWith("ing", StringComparison.OrdinalIgnoreCase) || suffix == "s") suffix = "";
        var label = kind == "Stand" && token == "idle" ? "Idle" : kind;
        return suffix.Length == 0 ? label : label + " " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(suffix);
    }

    private static int ClipOrder(string name) => ActionKind(name) switch
    {
        "Stand" => 0,
        "Attack" => 1,
        "Appear" => 2,
        "Run" => 3,
        "Walk" => 4,
        "Cast" => 5,
        "Damage" => 6,
        "Defeat" => 7,
        _ => 8
    };

    private static int ClipVariantOrder(string displayName)
    {
        var token = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal) ? ordinal : int.MaxValue;
    }

    private static string UniqueClipLabel(string label, IDictionary<string, int> used)
    {
        used.TryGetValue(label, out var count);
        used[label] = count + 1;
        return count == 0 ? label : label + " (" + (count + 1).ToString(CultureInfo.InvariantCulture) + ")";
    }

    private sealed record ClipChoice(string Name, string DisplayName, int Frames, double SampleRate, double Duration)
    {
        public override string ToString() => Frames > 0 ? $"{DisplayName} · {Frames} frames" : DisplayName;
    }
}
