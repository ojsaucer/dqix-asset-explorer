using System.ComponentModel;
using System.IO;
using System.Threading;
using Dqix.Working;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DqixAvalonia.Models;
using DqixAvalonia.ViewModels;

namespace DqixAvalonia.Views;

public partial class MainWindow : Window
{
    private const double MinNavWidth = 140;
    private const double MaxNavWidth = 420;
    private const double MinBrowserWidth = 180;
    private const double MaxBrowserWidth = 560;

    private readonly MainWindowViewModel _vm;
    private double _navWidth = 220;
    private double _browserWidth = 300;
    private bool _navCollapsed;
    private bool _browserCollapsed;
    private bool _syncingSelection;
    private bool _layoutReady;
    private bool _hasSavedPreferences;
    private bool _selectionSyncScheduled;
    private bool _modelBrowserInitializationStarted;
    private bool _mapViewInitializationStarted;
    private string? _pendingModelContextName;
    private StartupResult? _modelStartup;
    private DqixModelBrowser? _modelBrowser;
    private Task<StartupResult>? _workspaceStartupTask;
    private DqixMapViewPanel? _mapView;
    private ModelBrowserNativeHost? _modelBrowserHost;
    private MonsterWorkflowNativeHost? _monsterWorkflowHost;
    private readonly ColumnDefinition _navColumn;
    private readonly ColumnDefinition _navSplitterColumn;
    private readonly ColumnDefinition _browserColumn;
    private readonly ColumnDefinition _browserSplitterColumn;

    public MainWindow()
    {
        InitializeComponent();
        _navColumn = ShellColumns.ColumnDefinitions[0];
        _navSplitterColumn = ShellColumns.ColumnDefinitions[1];
        _browserColumn = ShellColumns.ColumnDefinitions[2];
        _browserSplitterColumn = ShellColumns.ColumnDefinitions[3];
        _vm = null!;
    }

    public MainWindow(MainWindowViewModel viewModel) : this()
    {
        _vm = viewModel;
        _pendingModelContextName = viewModel.InitialModelContextName;
        DataContext = viewModel;

        if (_vm.InitialWindowWidth is { } width)
        {
            Width = width;
        }

        if (_vm.InitialWindowHeight is { } height)
        {
            Height = height;
        }

        _hasSavedPreferences = File.Exists(_vm.PreferencesPath);
        var preferences = _vm.PreferencesService.Load();
        _navWidth = Math.Clamp(preferences.NavWidth, MinNavWidth, MaxNavWidth);
        _browserWidth = Math.Clamp(preferences.BrowserWidth, MinBrowserWidth, MaxBrowserWidth);
        _navCollapsed = preferences.NavCollapsed;
        _browserCollapsed = preferences.BrowserCollapsed;

        _vm.ClearSelectionRequested += OnClearSelectionRequested;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Opened += OnOpened;
        Closing += OnClosing;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        FitWindowAndLayout();
        _layoutReady = true;
        try
        {
            await _vm.InitializeAsync();
        }
        catch
        {
            // The view model reports load failures through its failure state.
        }

        ScheduleSelectionSync();
        if (_vm.IsModelWorkspacePage)
        {
            _ = InitializeModelBrowserAsync();
        }
        if (_vm.IsMapsPage)
        {
            _ = InitializeMapViewAsync();
        }
    }

    private void FitWindowAndLayout()
    {
        var targetWidth = Width;
        var targetHeight = Height;
        try
        {
            var screen = Screens.Primary;
            if (screen is not null)
            {
                var scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                var workWidth = screen.WorkingArea.Width / scale;
                var workHeight = screen.WorkingArea.Height / scale;
                if (workWidth > 0)
                {
                    targetWidth = Math.Min(targetWidth, Math.Max(MinWidth, workWidth - 16));
                }

                if (workHeight > 0)
                {
                    targetHeight = Math.Min(targetHeight, Math.Max(MinHeight, workHeight - 44));
                }
            }
        }
        catch
        {
            // Fall back to the requested window size.
        }

        Width = targetWidth;
        Height = targetHeight;
        if (!_hasSavedPreferences)
        {
            _navWidth = Math.Clamp(targetWidth * 0.15, MinNavWidth, 220);
            _browserWidth = Math.Clamp(targetWidth * 0.20, MinBrowserWidth, 300);
        }
        else
        {
            var maxLeft = Math.Max(MinNavWidth + MinBrowserWidth, targetWidth - 300);
            if (_navWidth + _browserWidth > maxLeft)
            {
                var ratio = maxLeft / (_navWidth + _browserWidth);
                _navWidth = Math.Clamp(_navWidth * ratio, MinNavWidth, 260);
                _browserWidth = Math.Clamp(_browserWidth * ratio, MinBrowserWidth, 360);
            }
        }

        ApplyLayout();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_modelBrowser is not null)
        {
            _modelBrowser.ModelLoaded -= OnModelBrowserStateChanged;
            _modelBrowser.SelectionChanged -= OnModelBrowserStateChanged;
            _modelBrowser.IndexReadyChanged -= OnModelBrowserStateChanged;
            _modelBrowser.Dispose();
            _modelBrowser = null;
        }
        _modelStartup?.Dispose();
        _modelStartup = null;
        _monsterWorkflowHost?.DisposeWorkflow();
        _monsterWorkflowHost = null;
        _mapView?.Dispose();
        _mapView = null;
        PersistLayout();
        _vm.FlushPreferences();
    }

    private void ApplyLayout()
    {
        _navColumn.Width = new GridLength(_navCollapsed ? 0 : _navWidth);
        _navColumn.MinWidth = _navCollapsed ? 0 : MinNavWidth;
        _navSplitterColumn.Width = new GridLength(_navCollapsed ? 36 : 5);
        NavPanel.IsVisible = !_navCollapsed;
        NavSplitter.IsVisible = !_navCollapsed;
        NavRestoreButton.IsVisible = _navCollapsed;

        _browserColumn.Width = new GridLength(_browserCollapsed ? 0 : _browserWidth);
        _browserColumn.MinWidth = _browserCollapsed ? 0 : MinBrowserWidth;
        _browserSplitterColumn.Width = new GridLength(_browserCollapsed ? 36 : 5);
        BrowserPanel.IsVisible = !_browserCollapsed;
        BrowserSplitter.IsVisible = !_browserCollapsed;
        BrowserRestoreButton.IsVisible = _browserCollapsed;
    }

    private void PersistLayout()
    {
        if (_layoutReady)
        {
            if (!_navCollapsed && _navColumn.ActualWidth >= MinNavWidth)
            {
                _navWidth = Math.Clamp(_navColumn.ActualWidth, MinNavWidth, MaxNavWidth);
            }

            if (!_browserCollapsed && _browserColumn.ActualWidth >= MinBrowserWidth)
            {
                _browserWidth = Math.Clamp(_browserColumn.ActualWidth, MinBrowserWidth, MaxBrowserWidth);
            }
        }

        _vm.UpdateLayoutPreferences(_navWidth, _browserWidth, _navCollapsed, _browserCollapsed);
    }

    private void OnToggleNavClick(object? sender, RoutedEventArgs e)
    {
        if (!_navCollapsed && _navColumn.ActualWidth >= MinNavWidth)
        {
            _navWidth = Math.Clamp(_navColumn.ActualWidth, MinNavWidth, MaxNavWidth);
        }

        _navCollapsed = !_navCollapsed;
        ApplyLayout();
        PersistLayout();
    }

    private void OnToggleBrowserClick(object? sender, RoutedEventArgs e)
    {
        if (!_browserCollapsed && _browserColumn.ActualWidth >= MinBrowserWidth)
        {
            _browserWidth = Math.Clamp(_browserColumn.ActualWidth, MinBrowserWidth, MaxBrowserWidth);
        }

        _browserCollapsed = !_browserCollapsed;
        ApplyLayout();
        PersistLayout();
    }

    private void OnClearSelectionRequested(object? sender, EventArgs e)
    {
        _syncingSelection = true;
        try
        {
            AssetList.SelectedItems?.Clear();
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((e.PropertyName is nameof(MainWindowViewModel.ShowModelWorkspace) or nameof(MainWindowViewModel.IsModelWorkspacePage))
            && _vm.IsModelWorkspacePage)
        {
            _ = InitializeModelBrowserAsync();
        }
        if (e.PropertyName is nameof(MainWindowViewModel.IsModelsPage)
            or nameof(MainWindowViewModel.IsMonstersPage)
            or nameof(MainWindowViewModel.ActiveTab)
            or nameof(MainWindowViewModel.ShowModelWorkspace))
        {
            if (_vm.IsModelWorkspacePage) _ = InitializeModelBrowserAsync();
            if (_vm.IsModelsPage && _modelBrowser is not null && _modelBrowserHost is null)
            {
                _modelBrowserHost = new ModelBrowserNativeHost(_modelBrowser);
                ModelWorkflowContainer.Children.Add(_modelBrowserHost);
            }
            else if (!_vm.IsModelsPage && _modelBrowserHost is not null)
            {
                ModelWorkflowContainer.Children.Remove(_modelBrowserHost);
                _modelBrowserHost = null;
            }
            if (_monsterWorkflowHost is not null)
            {
                _monsterWorkflowHost.IsVisible = _vm.IsMonstersPage;
                _monsterWorkflowHost.ShowAnimationList(_vm.ActiveTab?.Kind == TabKind.Animations);
                if (_vm.IsMonstersPage) _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
            }
        }
        if ((e.PropertyName is nameof(MainWindowViewModel.ShowMapBrowser) or nameof(MainWindowViewModel.IsMapsPage))
            && _vm.IsMapsPage)
        {
            _ = InitializeMapViewAsync();
        }

        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsMapsPage)
        {
            SelectCurrentMap();
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsMonstersPage)
        {
            _monsterWorkflowHost?.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
        }

        if (e.PropertyName is nameof(MainWindowViewModel.SelectedAsset)
            or nameof(MainWindowViewModel.BrowserItems)
            or nameof(MainWindowViewModel.ShowDetailView)
            or nameof(MainWindowViewModel.ShowBrowserControls))
        {
            ScheduleSelectionSync();
        }
    }

    private async Task InitializeModelBrowserAsync()
    {
        if (_modelBrowserInitializationStarted || _modelBrowser is not null)
        {
            return;
        }

        _modelBrowserInitializationStarted = true;
        ModelBrowserSummaryText.Text = "Loading the verified model index...";
        try
        {
            var startup = await GetWorkspaceStartupAsync();
            _modelStartup = startup;
            _modelBrowser = new DqixModelBrowser(startup.Library, startup.Library.ModelOptions)
            {
                Visible = true
            };
            _modelBrowser.ModelLoaded += OnModelBrowserStateChanged;
            _modelBrowser.SelectionChanged += OnModelBrowserStateChanged;
            _modelBrowser.IndexReadyChanged += OnModelBrowserStateChanged;
            _monsterWorkflowHost = new MonsterWorkflowNativeHost(_modelBrowser, _vm.WorkspaceRoot)
            {
                IsVisible = _vm.IsMonstersPage
            };
            _monsterWorkflowHost.ShowAnimationList(_vm.ActiveTab?.Kind == TabKind.Animations);
            _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
            if (_vm.IsModelsPage)
            {
                _modelBrowserHost = new ModelBrowserNativeHost(_modelBrowser);
                ModelWorkflowContainer.Children.Add(_modelBrowserHost);
            }
            ModelWorkflowContainer.Children.Add(_monsterWorkflowHost);
            _modelBrowser.Activate(null);
            UpdateModelBrowserSummary();
        }
        catch (Exception error)
        {
            ModelBrowserSummaryText.Text = "Model preview unavailable: " + error.Message;
        }
    }

    private async Task<StartupResult> GetWorkspaceStartupAsync()
    {
        if (_modelStartup is not null) return _modelStartup;
        _workspaceStartupTask ??= Task.Run(() =>
        {
            var root = _vm.WorkspaceRoot;
            var located = CheckpointLocator.Find(root);
            if (located is null)
            {
                throw new InvalidDataException("The prepared workspace has no accepted checkpoint for the map scene view.");
            }

            return StartupService.Open(root, located.Checkpoint, Path.Combine(root, "startup-cache"), CancellationToken.None, _ => { });
        });
        _modelStartup = await _workspaceStartupTask;
        return _modelStartup;
    }

    private async Task InitializeMapViewAsync()
    {
        if (_mapViewInitializationStarted || _mapView is not null) return;
        _mapViewInitializationStarted = true;
        MapViewSummaryText.Text = "Loading the verified interactive map scene view...";
        try
        {
            var startup = await GetWorkspaceStartupAsync();
            var options = startup.Library.ModelOptions
                ?? throw new InvalidDataException("The prepared workspace did not provide bound map scene options.");
            var mapRoot = DqixAreaScenes.MapFolder(options.Workspace);
            _mapView = new DqixMapViewPanel(options, mapRoot);
            MapViewContainer.Children.Add(new MapViewNativeHost(_mapView));
            SelectCurrentMap();
        }
        catch (Exception error)
        {
            MapViewSummaryText.Text = "Map scene view unavailable: " + error.Message;
        }
    }

    private void SelectCurrentMap()
    {
        if (_mapView is null) return;
        var record = _vm.SelectedAsset?.Record;
        var requested = record is null ? null : Path.GetFileNameWithoutExtension(record.SourcePath ?? record.Name);
        if (string.IsNullOrWhiteSpace(requested) || !_mapView.HasMap(requested))
        {
            MapViewSummaryText.Text = "Interactive scene view ready. Select a verified .amdj area from the Maps list.";
            return;
        }

        try
        {
            if (_mapView.SelectMap(requested))
            {
                _mapView.Start(requested);
                MapViewSummaryText.Text = "Loading interactive map scene · " + requested;
                ScheduleMapViewStatusUpdate(requested, 0);
            }
            else
            {
                MapViewSummaryText.Text = "No renderable map scene is recorded for " + requested + ".";
            }
        }
        catch (Exception error)
        {
            MapViewSummaryText.Text = "Map scene unavailable for " + requested + ": " + error.Message;
        }
    }

    private void ScheduleMapViewStatusUpdate(string mapId, int attempt)
    {
        DispatcherTimer.RunOnce(() =>
        {
            if (_mapView is null || !IsVisible) return;
            if (_mapView.RenderCount > 0)
            {
                MapViewSummaryText.Text = $"Interactive map scene · {mapId} · {_mapView.PartCount:N0} rendered parts · {_mapView.TriangleCount:N0} triangles · {_mapView.RenderCount:N0} frame(s)";
                return;
            }

            var status = _mapView.Controls.Find("MapViewStatus", true)
                .OfType<System.Windows.Forms.Label>()
                .FirstOrDefault()?.Text;
            if (!string.IsNullOrWhiteSpace(status)) MapViewSummaryText.Text = status;
            if (attempt < 120) ScheduleMapViewStatusUpdate(mapId, attempt + 1);
        }, TimeSpan.FromSeconds(1));
    }

    private void OnModelBrowserStateChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (TrySelectRequestedModelContext())
            {
                return;
            }

            UpdateModelBrowserSummary();
        });
    }

    private bool TrySelectRequestedModelContext()
    {
        if (_pendingModelContextName is not { } requested || _modelBrowser is null)
        {
            return false;
        }

        if (!_modelBrowser.IndexReady)
        {
            if (!_modelBrowser.IndexFailed)
            {
                return false;
            }

            _pendingModelContextName = null;
            ModelBrowserSummaryText.Text = "Requested model " + requested + " could not be selected because the model index failed: "
                + (_modelBrowser.LastError ?? "unknown index error");
            return true;
        }

        var matches = _modelBrowser.Index.Contexts
            .Where(context => string.Equals(Path.GetFileNameWithoutExtension(context.NativePath), requested, StringComparison.OrdinalIgnoreCase))
            .ToList();
        _pendingModelContextName = null;
        if (matches.Count != 1)
        {
            ModelBrowserSummaryText.Text = matches.Count == 0
                ? "Requested model " + requested + " was not found in the verified model index."
                : "Requested model " + requested + " matched " + matches.Count + " contexts; selection is ambiguous.";
            return true;
        }

        _modelBrowser.SelectContext(matches[0].Id);
        return false;
    }

    private void UpdateModelBrowserSummary()
    {
        if (_modelBrowser is null)
        {
            return;
        }

        var context = _modelBrowser.CurrentContext;
        var mesh = _modelBrowser.CurrentResult?.Mesh;
        if (context is null)
        {
            ModelBrowserSummaryText.Text = _modelBrowser.IsBusy
                ? "Indexing verified model contexts..."
                : _modelBrowser.IndexFailed
                    ? "Model index unavailable: " + (_modelBrowser.LastError ?? "The model index could not be read.")
                    : $"{_modelBrowser.IndexCount:N0} verified model contexts. Select one to render.";
            return;
        }

        var modelName = Path.GetFileNameWithoutExtension(context.NativePath);
        if (mesh is null)
        {
            ModelBrowserSummaryText.Text = "Model " + modelName + " · Preview unavailable: "
                + (context.LastDisposition ?? _modelBrowser.LastError ?? "Geometry was not loaded.");
            return;
        }

        var textures = mesh.Parts
            .Select(part => part.TexturePath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var clips = _modelBrowser.Clips.Count;
        var pageName = _vm.IsMonstersPage ? _vm.SelectedAsset?.DisplayName + " · " : "";
        ModelBrowserSummaryText.Text = $"{pageName}Model {modelName} · {mesh.Parts.Count:N0} parts · {textures:N0} textures · {clips:N0} clips"
            + (mesh.Parts.Count == 0 ? " · Geometry unavailable: " + context.LastDisposition : "");
    }

    private void ScheduleSelectionSync()
    {
        if (_selectionSyncScheduled)
        {
            return;
        }

        _selectionSyncScheduled = true;
        DispatcherTimer.RunOnce(() =>
        {
            _selectionSyncScheduled = false;
            SyncSelectionFromViewModel();
        }, TimeSpan.FromMilliseconds(90));
    }

    private void SyncSelectionFromViewModel()
    {
        if (_syncingSelection || !_vm.ShowBrowserControls)
        {
            return;
        }

        var selected = _vm.SelectedAsset;
        if (selected is null)
        {
            if (AssetList.SelectedItems is { Count: > 0 })
            {
                _syncingSelection = true;
                try
                {
                    AssetList.SelectedItems.Clear();
                }
                finally
                {
                    _syncingSelection = false;
                }
            }

            return;
        }

        if (!AssetList.Items.Contains(selected))
        {
            ScheduleSelectionSync();
            return;
        }

        var current = AssetList.SelectedItems?.OfType<AssetItemViewModel>().ToList() ?? new List<AssetItemViewModel>();
        if ((current.Count == 1 && ReferenceEquals(current[0], selected)) || current.Contains(selected))
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            if (AssetList.SelectedItems is { } selectedItems)
            {
                selectedItems.Clear();
                selectedItems.Add(selected);
            }
        }
        catch
        {
            // Selection sync is best-effort during virtualized list updates.
        }
        finally
        {
            _syncingSelection = false;
        }

        ScrollSelectedIntoView(selected);
    }

    private void ScrollSelectedIntoView(AssetItemViewModel selected)
    {
        var index = AssetList.Items.IndexOf(selected);
        if (index >= 0)
        {
            AssetList.ScrollIntoView(index);
        }

        DispatcherTimer.RunOnce(() =>
        {
            if (!ReferenceEquals(_vm.SelectedAsset, selected))
            {
                return;
            }

            try
            {
                var currentIndex = AssetList.Items.IndexOf(selected);
                var container = currentIndex >= 0 ? AssetList.ContainerFromIndex(currentIndex) : null;
                if (container is not null)
                {
                    container.BringIntoView();
                }
                else if (currentIndex >= 0)
                {
                    AssetList.ScrollIntoView(currentIndex);
                }
            }
            catch
            {
                // The row may have been virtualized away.
            }
        }, TimeSpan.FromMilliseconds(150));
    }

    private void OnAssetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        var selected = AssetList.SelectedItems?.OfType<AssetItemViewModel>().ToList() ?? new List<AssetItemViewModel>();
        if (selected.Count == 0)
        {
            // List control reset during filtering or category changes; the view model sets the new selection.
            return;
        }

        var primary = e.AddedItems?.OfType<AssetItemViewModel>().LastOrDefault()
            ?? AssetList.SelectedItem as AssetItemViewModel
            ?? selected[^1];
        _ = _vm.UpdateSelectionAsync(primary, selected);
    }

    private bool _draggingNav;
    private bool _draggingBrowser;
    private double _dragStartX;
    private double _dragStartWidth;

    private void OnNavSplitterPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(ContentGrid).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _draggingNav = true;
        _draggingBrowser = false;
        _dragStartX = e.GetPosition(ContentGrid).X;
        _dragStartWidth = _navWidth;
        e.Pointer.Capture((IInputElement?)sender);
        e.Handled = true;
    }

    private void OnNavSplitterPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_draggingNav)
        {
            return;
        }

        var point = e.GetCurrentPoint(ContentGrid);
        if (!point.Properties.IsLeftButtonPressed)
        {
            FinishSplitterDrag(e.Pointer);
            return;
        }

        _navWidth = Math.Clamp(_dragStartWidth + point.Position.X - _dragStartX, MinNavWidth, MaxNavWidth);
        _navColumn.Width = new GridLength(_navWidth);
        e.Handled = true;
    }

    private void OnNavSplitterPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggingNav)
        {
            FinishSplitterDrag(e.Pointer);
            e.Handled = true;
        }
    }

    private void OnBrowserSplitterPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(ContentGrid).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _draggingBrowser = true;
        _draggingNav = false;
        _dragStartX = e.GetPosition(ContentGrid).X;
        _dragStartWidth = _browserWidth;
        e.Pointer.Capture((IInputElement?)sender);
        e.Handled = true;
    }

    private void OnBrowserSplitterPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_draggingBrowser)
        {
            return;
        }

        var point = e.GetCurrentPoint(ContentGrid);
        if (!point.Properties.IsLeftButtonPressed)
        {
            FinishSplitterDrag(e.Pointer);
            return;
        }

        _browserWidth = Math.Clamp(_dragStartWidth + point.Position.X - _dragStartX, MinBrowserWidth, MaxBrowserWidth);
        _browserColumn.Width = new GridLength(_browserWidth);
        e.Handled = true;
    }

    private void OnBrowserSplitterPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggingBrowser)
        {
            FinishSplitterDrag(e.Pointer);
            e.Handled = true;
        }
    }


    private void OnSortClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control target)
        {
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var option in _vm.SortOptions)
        {
            var captured = option;
            var isCurrent = ReferenceEquals(captured, _vm.SelectedSort);
            var item = new MenuItem { Header = (isCurrent ? "✓  " : "    ") + captured.Label };
            item.Click += (_, _) => _vm.SetSortCommand.Execute(captured.Key);
            flyout.Items.Add(item);
        }

        flyout.ShowAt(target);
    }

    private void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control target)
        {
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        if (_modelBrowser is not null && _modelBrowser.CanExportGltf)
        {
            var glb = new MenuItem { Header = "Export selected model as textured GLB..." };
            glb.Click += (_, _) => ExportSelectedModelGlb();
            flyout.Items.Add(glb);
        }
        else
        {
            flyout.Items.Add(new MenuItem { Header = _modelBrowser?.GltfUnavailableReason ?? "Select a renderable model to export a textured GLB.", IsEnabled = false });
        }
        var files = new MenuItem { Header = "Open Files tab" };
        files.Click += (_, _) =>
        {
            if (_vm.ShowFilesTabCommand.CanExecute(null))
            {
                _vm.ShowFilesTabCommand.Execute(null);
            }
        };
        flyout.Items.Add(files);
        flyout.ShowAt(target);
    }

    private void ExportSelectedModelGlb()
    {
        if (_modelBrowser is null || !_modelBrowser.CanExportGltf) return;
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose where to write the selected model's textured GLB.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        try
        {
            var result = _modelBrowser.ExportGlb(dialog.SelectedPath);
            ModelBrowserSummaryText.Text = $"Exported textured GLB: {Path.GetFileName(result.GlbPath)} · {result.GlbBytes:N0} bytes · {result.TexturedMaterials:N0} textured materials";
        }
        catch (Exception error)
        {
            ModelBrowserSummaryText.Text = "GLB export failed: " + error.Message;
        }
    }

    private void OnGameSelectorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control target)
        {
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Items.Add(new MenuItem { Header = "DQIX · USA (prepared workspace)", IsEnabled = false });
        var settings = new MenuItem { Header = "Workspace settings…" };
        settings.Click += (_, _) =>
        {
            if (_vm.ShowSettingsCommand.CanExecute(null))
            {
                _vm.ShowSettingsCommand.Execute(null);
            }
        };
        flyout.Items.Add(settings);
        flyout.ShowAt(target);
    }

    private void OnSplitterCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _draggingNav = false;
        _draggingBrowser = false;
    }

    private void FinishSplitterDrag(IPointer pointer)
    {
        _draggingNav = false;
        _draggingBrowser = false;
        pointer.Capture(null);
        PersistLayout();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);

        if (ctrl && shift && e.Key == Key.B)
        {
            OnToggleNavClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.B)
        {
            OnToggleBrowserClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (ctrl && (e.Key == Key.K || e.Key == Key.F))
        {
            GlobalSearchBox.Focus();
            GlobalSearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.D)
        {
            if (_vm.ToggleFavoriteCommand.CanExecute(null))
            {
                _vm.ToggleFavoriteCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (alt && e.Key == Key.Left)
        {
            if (_vm.BackCommand.CanExecute(null))
            {
                _vm.BackCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (alt && e.Key == Key.Right)
        {
            if (_vm.ForwardCommand.CanExecute(null))
            {
                _vm.ForwardCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (ReferenceEquals(focused, GlobalSearchBox))
            {
                _vm.GlobalSearchText = "";
                e.Handled = true;
            }
            else if (focused is TextBox textBox && !ReferenceEquals(textBox, GlobalSearchBox))
            {
                _vm.BrowserFilterText = "";
                e.Handled = true;
            }
        }
    }
}
