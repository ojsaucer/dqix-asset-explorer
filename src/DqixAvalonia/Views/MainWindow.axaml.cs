using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using Dqix.Working;
#if WINDOWS
using Dqix.Export;
#endif
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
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
    private bool _monsterGridLayout = true;
    private int _monsterGridColumns = 3;
    private string _lastDetailScrollAssetId = "";
    private readonly Dictionary<string, double> _detailScrollOffsets = new(StringComparer.OrdinalIgnoreCase);
    private bool _modelBrowserInitializationStarted;
    private bool _mapSceneInitializationStarted;
    private string? _pendingModelContextName;
#if WINDOWS
    private StartupResult? _modelStartup;
    private DqixModelBrowser? _modelBrowser;
    private Task<StartupResult>? _workspaceStartupTask;
#endif
    private MonsterWorkflowNativeHost? _monsterWorkflowHost;
    private MapSceneAvaloniaView? _mapSceneView;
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
        _monsterGridColumns = viewModel.MonsterGridColumns;
        _pendingModelContextName = viewModel.InitialModelContextName;
        DataContext = viewModel;
        UpdateMonsterBrowserPresentation();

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
        _vm.DependencyActionRequested += OnDependencyActionRequested;
        DetailSectionsScrollViewer.ScrollChanged += OnDetailSectionsScrollChanged;
        _lastDetailScrollAssetId = _vm.SelectedAsset?.Id ?? "";
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Opened += OnOpened;
        Closing += OnClosing;
    }

    private async void OnCopyStatisticValue(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.CommandParameter is not StatisticRow row)
            return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(row.CopyText);
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        var openClock = UiPerformance.StartClock();
        var openCold = UiPerformance.BeginCold("app|window-open");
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

        UiPerformance.Record("App", "app", "page", "all", null, "open", UiPerformance.ElapsedMs(openClock),
            openCold, _vm.BrowserItems.Count, _vm.LoadError is null ? "loaded" : "failed", _vm.LoadError ?? "Main window opened");

        ScheduleSelectionSync();
        if (_vm.IsModelWorkspacePage)
        {
            _ = InitializeModelBrowserAsync();
        }
        if (_vm.IsMapsPage) _ = InitializeMapSceneAsync();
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
#if WINDOWS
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
#endif
        _monsterWorkflowHost?.DisposeWorkflow();
        _monsterWorkflowHost = null;
        _mapSceneView?.Dispose();
        _mapSceneView = null;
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
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset)) RestoreDetailScrollForSelection();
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
            UpdateMonsterBrowserPresentation();
            ModelWorkflowContainer.IsVisible = _vm.ShowModelWorkspace;
            MapScenePage.IsVisible = _vm.IsMapsPage;
            if (_vm.IsModelWorkspacePage) _ = InitializeModelBrowserAsync();
            if (_monsterWorkflowHost is not null)
            {
                _monsterWorkflowHost.IsVisible = _vm.IsMonstersPage || _vm.IsModelsPage;
                _monsterWorkflowHost.ShowRigAndBones(_vm.ActiveTab?.Kind == TabKind.RigAndBones);
                _monsterWorkflowHost.ShowTexturesTab(_vm.IsMonstersPage && _vm.ActiveTab?.Kind == TabKind.Textures);
                if (e.PropertyName == nameof(MainWindowViewModel.IsMonstersPage) && _vm.IsMonstersPage)
#if WINDOWS
                    _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id, _vm.SelectedAssetThumbnail);
#else
                    _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
#endif
                else if (e.PropertyName == nameof(MainWindowViewModel.IsModelsPage) && _vm.IsModelsPage)
                    _monsterWorkflowHost.SelectModelCode(SelectedModelCode());
            }
        }
        if (e.PropertyName is nameof(MainWindowViewModel.ShowMapBrowser) or nameof(MainWindowViewModel.IsMapsPage))
        {
            if (_vm.IsMapsPage) _ = InitializeMapSceneAsync();
            MapScenePage.IsVisible = _vm.IsMapsPage;
            if (_mapSceneView is not null) _mapSceneView.IsVisible = _vm.IsMapsPage;
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsMonstersPage)
        {
#if WINDOWS
            _monsterWorkflowHost?.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id, _vm.SelectedAssetThumbnail);
#else
            _monsterWorkflowHost?.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
#endif
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsModelsPage)
        {
#if WINDOWS
            _monsterWorkflowHost?.SelectModelCode(SelectedModelCode(), _vm.SelectedAssetThumbnail);
#else
            _monsterWorkflowHost?.SelectModelCode(SelectedModelCode());
#endif
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsMapsPage)
        {
            SelectCurrentMap();
        }
#if WINDOWS
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAssetThumbnail))
            _monsterWorkflowHost?.UpdateSelectionThumbnail(_vm.SelectedAssetThumbnail);
#endif

        if (e.PropertyName is nameof(MainWindowViewModel.SelectedAsset)
            or nameof(MainWindowViewModel.BrowserItems)
            or nameof(MainWindowViewModel.ShowDetailView)
            or nameof(MainWindowViewModel.ShowBrowserControls))
        {
            UpdateMonsterBrowserPresentation();
            ScheduleSelectionSync();
        }
    }

    private void OnDetailSectionsScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_lastDetailScrollAssetId.Length > 0)
            _detailScrollOffsets[_lastDetailScrollAssetId] = DetailSectionsScrollViewer.Offset.Y;
    }

    private void RestoreDetailScrollForSelection()
    {
        var id = _vm.SelectedAsset?.Id ?? "";
        _lastDetailScrollAssetId = id;
        var offset = id.Length > 0 ? _detailScrollOffsets.GetValueOrDefault(id) : 0;
        Dispatcher.UIThread.Post(() =>
        {
            if (string.Equals(_vm.SelectedAsset?.Id, id, StringComparison.OrdinalIgnoreCase))
                DetailSectionsScrollViewer.Offset = new Vector(0, offset);
        }, DispatcherPriority.Loaded);
    }

    private async void OnDependencyActionRequested(object? sender, DependencyActionEventArgs e)
    {
        if (e.Row.MemberPath.Contains('!'))
        {
            await HandleNestedDependencyActionAsync(e.Action, e.Row);
            return;
        }

        if (e.Action == DependencyAction.CopyPath)
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null) await clipboard.SetTextAsync(e.Row.MemberPath);
            return;
        }

#if WINDOWS
        if (StringComparer.OrdinalIgnoreCase.Equals(e.Row.Role, "model") && _modelBrowser?.CanExportGltf == true)
        {
            ExportSelectedModelGlb();
            return;
        }
#endif
        if (e.Row.PhysicalContainerPath is not { } source || e.Row.MemberPath.Contains('!')) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        var destination = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export dependency member",
            SuggestedFileName = Path.GetFileName(source),
            DefaultExtension = Path.GetExtension(source).TrimStart('.')
        });
        var path = destination?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        File.Copy(source, path, overwrite: true);
    }

    private async Task HandleNestedDependencyActionAsync(DependencyAction action, FileDependencyRowViewModel row)
    {
#if WINDOWS
        if (row.PhysicalContainerPath is not { } parentPath || !File.Exists(parentPath)) return;
        DqixRelationMemberData member;
        try
        {
            // The workspace parent is already extracted. Offset zero is only an API base for the
            // member walker; the UI reports ContainerOffset and never presents its ROM offset.
            member = DqixArchiveMemberActions.ReadContainerRelation(File.ReadAllBytes(parentPath), 0, parentPath, row.MemberPath);
            if (string.Equals(member.Layout, "unavailable", StringComparison.OrdinalIgnoreCase))
            {
                if (action == DependencyAction.OpenPreview)
                    ShowNestedMemberPreview(row, member, "Preview unavailable: " + (member.Reason ?? "the member decoder returned no bytes."));
                return;
            }
            if (action == DependencyAction.ExportRaw && member.StoredBytes is { Length: > 0 })
            {
                var rawStorage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (rawStorage is null) return;
                var rawFile = await rawStorage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export raw stored nested member",
                    SuggestedFileName = Path.GetFileNameWithoutExtension(row.Name) + ".stored.bin",
                    DefaultExtension = "stored.bin"
                });
                var rawPath = rawFile?.TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(rawPath)) File.WriteAllBytes(rawPath, member.StoredBytes);
                return;
            }
            if (member.DecodedBytes is not { Length: > 0 })
            {
                if (action == DependencyAction.OpenPreview)
                    ShowNestedMemberPreview(row, member, "Preview unavailable: " + (member.Reason ?? "the member decoder returned no bytes."));
                return;
            }
        }
        catch (Exception ex)
        {
            if (action == DependencyAction.OpenPreview)
                ShowNestedMemberPreview(row, null, "Preview unavailable: " + ex.GetBaseException().Message);
            return;
        }

        if (action == DependencyAction.OpenPreview)
        {
            ShowNestedMemberPreview(row, member, DecodeNestedMemberSummary(row.Name, member.DecodedBytes));
            return;
        }

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;
        if (action == DependencyAction.ExportConverted)
        {
            var destination = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export nested model as GLB",
                SuggestedFileName = Path.GetFileNameWithoutExtension(row.Name) + ".glb",
                DefaultExtension = "glb"
            });
            var target = destination?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(target)) return;
            ExportNestedModelGlb(row.Name, member.DecodedBytes, target);
            return;
        }

        var raw = action == DependencyAction.ExportRaw;
        var extension = raw ? ".stored.bin" : Path.GetExtension(row.Name);
        var suggested = Path.GetFileNameWithoutExtension(row.Name) + extension;
        var picked = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = raw ? "Export raw stored nested member" : "Export decoded nested member",
            SuggestedFileName = suggested,
            DefaultExtension = extension.TrimStart('.')
        });
        var output = picked?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(output)) return;
        File.WriteAllBytes(output, raw ? member.StoredBytes : member.DecodedBytes);
#else
        _monsterWorkflowHost?.ShowStatusMessage("Nested member preview and export are unavailable on this target because the container member service is not yet in the shared core.");
#endif
    }

    private static string DecodeNestedMemberSummary(string memberName, byte[] bytes)
    {
        try
        {
            var extension = Path.GetExtension(memberName);
#if WINDOWS
            if (string.Equals(extension, ".nsbmd", StringComparison.OrdinalIgnoreCase))
                return "NSBMD model\n\n" + DqixNsbmd.Read(bytes, memberName).Describe();
            if (string.Equals(extension, ".nat", StringComparison.OrdinalIgnoreCase))
                return "Native text table\n\n" + DqixTextTable.Read(bytes, memberName).Describe();
#endif
            return "Decoded member bytes\n\nType: " + (extension.Length > 1 ? extension[1..].ToUpperInvariant() : "unknown")
                + "\nBytes: " + bytes.Length.ToString("N0") + "\nSignature: " + DqixAssetContainers.Signature(bytes);
        }
        catch (Exception ex)
        {
            return "Preview unavailable: the " + Path.GetExtension(memberName).TrimStart('.')
                + " decoder rejected this member. " + ex.GetBaseException().Message;
        }
    }

    private void ShowNestedMemberPreview(FileDependencyRowViewModel row, DqixRelationMemberData? member, string summary)
    {
        var provenance = member is null
            ? "Parent: " + row.Container + "\nMember: " + row.Name + "\nStored size: unavailable\nDecoded size: unavailable\nParent compression: unavailable"
            : "Parent: " + row.Container + "\nMember: " + member.MemberName
                + "\nStored size: " + member.StoredLength.ToString("N0") + " bytes"
                + "\nDecoded size: " + (member.DecodedBytes?.Length ?? 0).ToString("N0") + " bytes"
                + "\nParent compression: " + row.ParentCompression;
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(20), MaxWidth = 780 };
        body.Children.Add(new TextBlock { Text = "Nested member preview", FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        body.Children.Add(new TextBlock { Text = provenance, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        body.Children.Add(new Border { Height = 1, Background = Avalonia.Media.Brushes.Gray });
        body.Children.Add(new TextBlock { Text = summary, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontFamily = "Consolas" });
        var window = new Window
        {
            Title = row.Name,
            Width = 820,
            Height = 620,
            MinWidth = 520,
            MinHeight = 360,
            Content = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }
        };
        window.Show(this);
    }

    private static void ExportNestedModelGlb(string memberName, byte[] bytes, string destination)
    {
#if WINDOWS
        var stageRoot = destination + ".dqix-stage-" + Guid.NewGuid().ToString("N");
        var exportDirectory = stageRoot + "-out";
        Directory.CreateDirectory(stageRoot);
        try
        {
            var modelPath = Path.Combine(stageRoot, Path.GetFileName(memberName));
            File.WriteAllBytes(modelPath, bytes);
            var result = DqixGltfExport.ExportGlb(modelPath, "", exportDirectory);
            File.Copy(result.GlbPath, destination, overwrite: true);
        }
        finally
        {
            if (Directory.Exists(stageRoot)) Directory.Delete(stageRoot, recursive: true);
            if (Directory.Exists(exportDirectory)) Directory.Delete(exportDirectory, recursive: true);
        }
#else
        throw new PlatformNotSupportedException("Nested model export is unavailable until the model exporter is moved to the shared core.");
#endif
    }

    private void OnMonsterGridModeClick(object? sender, RoutedEventArgs e) => SetMonsterGridLayout(true);

    private void OnMonsterListModeClick(object? sender, RoutedEventArgs e) => SetMonsterGridLayout(false);

    private void SetMonsterGridLayout(bool grid)
    {
        _monsterGridLayout = grid;
        UpdateMonsterBrowserPresentation();
    }

    private void OnMonsterGridSmallClick(object? sender, RoutedEventArgs e) => SetMonsterGridDensity(4);
    private void OnMonsterGridMediumClick(object? sender, RoutedEventArgs e) => SetMonsterGridDensity(3);
    private void OnMonsterGridLargeClick(object? sender, RoutedEventArgs e) => SetMonsterGridDensity(2);

    private void SetMonsterGridDensity(int columns)
    {
        _monsterGridColumns = Math.Clamp(columns, 2, 4);
        _vm.UpdateMonsterGridColumns(_monsterGridColumns);
        UpdateMonsterBrowserPresentation();
    }

    private void UpdateMonsterBrowserPresentation()
    {
        if (_vm is null) return;
        var showMonsterViews = _vm.IsMonstersPage && _vm.ShowBrowserControls;
        MonsterGridModeButton.IsVisible = _vm.IsMonstersPage;
        MonsterListModeButton.IsVisible = _vm.IsMonstersPage;
        MonsterGridModeButton.IsChecked = _monsterGridLayout;
        MonsterListModeButton.IsChecked = !_monsterGridLayout;
        MonsterGridDensityPanel.IsVisible = showMonsterViews && _monsterGridLayout;
        MonsterGridSmallButton.IsChecked = _monsterGridColumns == 4;
        MonsterGridMediumButton.IsChecked = _monsterGridColumns == 3;
        MonsterGridLargeButton.IsChecked = _monsterGridColumns == 2;
        MonsterGridScroll.Classes.Set("densitySmall", _monsterGridColumns == 4);
        MonsterGridScroll.Classes.Set("densityMedium", _monsterGridColumns == 3);
        MonsterGridScroll.Classes.Set("densityLarge", _monsterGridColumns == 2);
        MonsterGridScroll.IsVisible = showMonsterViews && _monsterGridLayout;
        AssetList.IsVisible = _vm.ShowBrowserControls && !(_vm.IsMonstersPage && _monsterGridLayout);
    }

    private void OnMonsterGridItemClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not AssetItemViewModel asset) return;
        _ = _vm.UpdateSelectionAsync(asset, new[] { asset });
    }

    private async Task InitializeModelBrowserAsync()
    {
#if WINDOWS
        if (_modelBrowserInitializationStarted || _modelBrowser is not null)
        {
            return;
        }

        _modelBrowserInitializationStarted = true;
        try
        {
            var startup = await GetWorkspaceStartupAsync();
            _modelStartup = startup;
            _modelBrowser = new DqixModelBrowser(startup.Library, startup.Library.ModelOptions)
            {
                Visible = false
            };
            // The WinForms control supplies the existing renderer and its UI dispatcher only.
            // Create a hidden handle so async model/index callbacks do not require a visible HWND host.
            _modelBrowser.CreateControl();
            _modelBrowser.ModelLoaded += OnModelBrowserStateChanged;
            _modelBrowser.SelectionChanged += OnModelBrowserStateChanged;
            _modelBrowser.IndexReadyChanged += OnModelBrowserStateChanged;
            _monsterWorkflowHost = new MonsterWorkflowNativeHost(_modelBrowser, _vm.WorkspaceRoot)
            {
                IsVisible = _vm.IsMonstersPage || _vm.IsModelsPage
            };
            _monsterWorkflowHost.ShowRigAndBones(_vm.ActiveTab?.Kind == TabKind.RigAndBones);
            _monsterWorkflowHost.ShowTexturesTab(_vm.IsMonstersPage && _vm.ActiveTab?.Kind == TabKind.Textures);
            if (_vm.IsMonstersPage)
            {
#if WINDOWS
                _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id, _vm.SelectedAssetThumbnail);
#else
                _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
#endif
            }
            else if (_vm.IsModelsPage) _monsterWorkflowHost.SelectModelCode(SelectedModelCode(), _vm.SelectedAssetThumbnail);
            ModelWorkflowContainer.IsVisible = _vm.ShowModelWorkspace;
            ModelWorkflowContainer.Children.Add(_monsterWorkflowHost);
            _modelBrowser.Activate(null);
            WriteFlowDiagnostic("model-host-attached", $"category={_vm.SelectedAsset?.Record.CategoryId}; tab={_vm.ActiveTab?.Label}; showModelWorkspace={_vm.ShowModelWorkspace}; hostVisible={_monsterWorkflowHost.IsVisible}; hostBounds={_monsterWorkflowHost.Bounds}; containerVisible={ModelWorkflowContainer.IsVisible}; containerBounds={ModelWorkflowContainer.Bounds}");
            DispatcherTimer.RunOnce(() =>
            {
                var parent = ModelWorkflowContainer.Parent as Control;
                var grandparent = parent?.Parent as Control;
                WriteFlowDiagnostic("model-host-layout", $"hostVisible={_monsterWorkflowHost?.IsVisible}; hostBounds={_monsterWorkflowHost?.Bounds}; containerVisible={ModelWorkflowContainer.IsVisible}; containerBounds={ModelWorkflowContainer.Bounds}; parent={parent?.GetType().Name}:{parent?.Bounds}:{parent?.IsVisible}; grandparent={grandparent?.GetType().Name}:{grandparent?.Bounds}:{grandparent?.IsVisible}");
            }, TimeSpan.FromMilliseconds(500));
        }
        catch (Exception error)
        {
            ModelWorkflowContainer.Children.Clear();
            ModelWorkflowContainer.Children.Add(new TextBlock
            {
                Text = "Model preview unavailable: " + error.Message,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#A7B4C2"))
            });
        }
#else
        if (_modelBrowserInitializationStarted) return;
        _modelBrowserInitializationStarted = true;
        ModelWorkflowContainer.Children.Clear();
        ModelWorkflowContainer.Children.Add(new MonsterWorkflowNativeHost(_vm.WorkspaceRoot));
        ModelWorkflowContainer.IsVisible = _vm.ShowModelWorkspace;
#endif
    }

    private static void WriteFlowDiagnostic(string stage, string detail)
    {
        var path = Environment.GetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS");
        if (string.IsNullOrWhiteSpace(path)) return;
        try { File.AppendAllText(path, DateTime.UtcNow.ToString("O") + "\t" + stage + "\t" + detail + Environment.NewLine); }
        catch { }
    }

    private string SelectedModelCode()
    {
        var record = _vm.SelectedAsset?.Record;
        return record is null ? "" : Path.GetFileNameWithoutExtension(record.SourcePath ?? record.Name);
    }

#if WINDOWS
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
#endif

    private async Task InitializeMapSceneAsync()
    {
        if (_mapSceneInitializationStarted || _mapSceneView is not null) return;
        _mapSceneInitializationStarted = true;
#if WINDOWS
        MapViewSummaryText.Text = "Loading verified map scene renderer...";
        try
        {
            var startup = await GetWorkspaceStartupAsync();
            var options = startup.Library.ModelOptions
                ?? throw new InvalidDataException("The prepared workspace did not provide map scene options.");
            var mapRoot = DqixAreaScenes.MapFolder(options.Workspace);
            MapScenePage.IsVisible = _vm.IsMapsPage;
            _mapSceneView = new MapSceneAvaloniaView(options, mapRoot) { IsVisible = _vm.IsMapsPage };
            _mapSceneView.StatusChanged += message => MapViewSummaryText.Text = message;
            MapViewContainer.Children.Add(_mapSceneView);
            SelectCurrentMap();
        }
        catch (Exception error)
        {
            MapViewSummaryText.Text = "Map scene renderer unavailable: " + error.Message;
        }
#else
        MapScenePage.IsVisible = _vm.IsMapsPage;
        _mapSceneView = new MapSceneAvaloniaView(_vm.WorkspaceRoot) { IsVisible = _vm.IsMapsPage };
        MapViewContainer.Children.Add(_mapSceneView);
        MapViewSummaryText.Text = "Map preview unavailable: the native map scene service is not available on this target. The prepared workspace remains open.";
#endif
    }

    private void SelectCurrentMap()
    {
        if (_mapSceneView is null) return;
        var record = _vm.SelectedAsset?.Record;
        var requested = record is null ? "" : Path.GetFileNameWithoutExtension(record.SourcePath ?? record.Name);
        if (string.IsNullOrWhiteSpace(requested))
        {
            MapViewSummaryText.Text = "Select a verified .amdj area to load its interactive scene.";
            return;
        }
        MapViewSummaryText.Text = "Loading interactive map scene · " + requested;
        _ = _mapSceneView.SelectAreaAsync(requested);
    }

    private void OnModelBrowserStateChanged()
    {
#if WINDOWS
        Dispatcher.UIThread.Post(() =>
        {
            TrySelectRequestedModelContext();
        });
#endif
    }

    private bool TrySelectRequestedModelContext()
    {
#if WINDOWS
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
            _monsterWorkflowHost?.SelectModelCode(requested);
            return true;
        }

        _pendingModelContextName = null;
        _monsterWorkflowHost?.SelectModelCode(requested);
        return true;
#else
        return false;
#endif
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
        var exportMenuClock = UiPerformance.StartClock();
        var exportMenuCold = UiPerformance.BeginCold("export|menu");
        if (sender is not Control target)
        {
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", null,
                "export", UiPerformance.ElapsedMs(exportMenuClock), exportMenuCold, 0, "unavailable", "Export menu has no target control");
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
#if WINDOWS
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
        if (_vm.IsMonstersPage && _vm.SelectedAsset?.Record.Type == ResourceType.Monster)
        {
            var package = new MenuItem { Header = "Export complete monster package...", IsEnabled = _modelBrowser?.CanExportGltf == true };
            package.Click += (_, _) => _ = ExportSelectedMonsterPackage();
            flyout.Items.Add(package);
        }
        if (_vm.IsMonstersPage)
        {
            var batch = new MenuItem { Header = $"Export selected monsters as packages... ({_vm.SelectedAssets.Count})", IsEnabled = _vm.SelectedAssets.Any(asset => asset.Record.Type == ResourceType.Monster) };
            batch.Click += (_, _) => _ = ExportSelectedMonsterBatch();
            flyout.Items.Add(batch);
            var selectAll = new MenuItem { Header = "Select all shown monsters" };
            selectAll.Click += async (_, _) => await SelectAllShownMonsters();
            flyout.Items.Add(selectAll);
        }
#else
        flyout.Items.Add(new MenuItem { Header = "Model export unavailable: native model services are not available on this target.", IsEnabled = false });
#endif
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
        UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", null,
            "export", UiPerformance.ElapsedMs(exportMenuClock), exportMenuCold, flyout.Items.Count, "opened", "Export menu shown");
    }

    private async void ExportSelectedModelGlb()
    {
#if WINDOWS
        var exportClock = UiPerformance.StartClock();
        var exportCold = UiPerformance.BeginCold("export|model-glb");
        if (_modelBrowser is null || !_modelBrowser.CanExportGltf)
        {
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, 0, "unavailable", _modelBrowser?.GltfUnavailableReason);
            return;
        }
        var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storageProvider is null)
        {
            _monsterWorkflowHost?.ShowStatusMessage("Folder selection is not available on this window.");
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, 0, "unavailable", "Storage provider unavailable");
            return;
        }

        var folders = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose where to write the selected model's textured GLB.",
            AllowMultiple = false
        });
        if (folders.Count == 0)
        {
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, 0, "cancelled", "Folder selection cancelled");
            return;
        }

        var destination = folders[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(destination))
        {
            _monsterWorkflowHost?.ShowStatusMessage("Choose a local folder to export the textured GLB.");
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, 0, "unavailable", "Selected folder has no local path");
            return;
        }

        try
        {
            var result = _modelBrowser.ExportGlb(destination);
            _monsterWorkflowHost?.ShowStatusMessage($"Exported textured GLB: {Path.GetFileName(result.GlbPath)} · {result.GlbBytes:N0} bytes · {result.TexturedMaterials:N0} textured materials");
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, result.TexturedMaterials, "exported", result.GlbPath);
        }
        catch (Exception error)
        {
            _monsterWorkflowHost?.ShowStatusMessage("GLB export failed: " + error.Message);
            UiPerformance.Record(_vm.Title, _vm.IsSearchView ? "search" : _vm.CurrentCategoryId, "export", "model", ".glb",
                "export", UiPerformance.ElapsedMs(exportClock), exportCold, 0, "failed", error.Message);
        }
#else
        _monsterWorkflowHost?.ShowStatusMessage("Model export unavailable: native model services are not available on this target.");
#endif
    }

#if WINDOWS
    private async Task ExportSelectedMonsterPackage()
    {
        var selected = _vm.SelectedAsset;
        if (selected?.Record.Type != ResourceType.Monster || _modelBrowser?.CanExportGltf != true)
        {
            _monsterWorkflowHost?.ShowStatusMessage("Select a loaded monster model before exporting its package.");
            return;
        }
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) { _monsterWorkflowHost?.ShowStatusMessage("Folder selection is unavailable."); return; }
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the parent folder for the monster package.", AllowMultiple = false });
        if (folders.Count == 0) return;
        var parent = folders[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(parent)) { _monsterWorkflowHost?.ShowStatusMessage("Choose a local folder for the package."); return; }

        string? gltfStage = null;
        try
        {
            var request = BuildMonsterPackageRequest(selected.Record.Id, selected.Record.Name, out gltfStage);
            var destination = Path.Combine(parent, SafePackageName(selected.Record.Name) + "-package");
            using var cancellation = new CancellationTokenSource();
            var status = new TextBlock { Text = "Preparing package…", Margin = new Thickness(16), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            var cancel = new Button { Content = "Cancel", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 16) };
            var panel = new StackPanel { Children = { status, cancel } };
            var progressWindow = new Window { Title = "Export monster package", Width = 420, SizeToContent = Avalonia.Controls.SizeToContent.Height, CanResize = false, Content = panel };
            cancel.Click += (_, _) => { cancellation.Cancel(); status.Text = "Cancelling…"; };
            EventHandler<WindowClosingEventArgs> closeHandler = (_, e) =>
            {
                if (!cancellation.IsCancellationRequested) { e.Cancel = true; cancellation.Cancel(); status.Text = "Cancelling…"; }
            };
            progressWindow.Closing += closeHandler;
            progressWindow.Show(this);
            try
            {
                var progress = new Progress<string>(message => status.Text = message);
                var result = await Task.Run(() => DqixMonsterExportPackage.Export(request, destination, cancellation.Token, progress));
                _monsterWorkflowHost?.ShowStatusMessage($"Exported monster package with {result.ResourceFiles} original resources and {result.ArtifactFiles} generated files.");
            }
            catch (OperationCanceledException)
            {
                _monsterWorkflowHost?.ShowStatusMessage("Monster package export cancelled; no complete package was left behind.");
            }
            finally { progressWindow.Closing -= closeHandler; progressWindow.Close(); }
        }
        catch (Exception error)
        {
            _monsterWorkflowHost?.ShowStatusMessage("Monster package export refused: " + error.GetBaseException().Message);
        }
        finally
        {
            if (gltfStage is not null && Directory.Exists(gltfStage)) Directory.Delete(gltfStage, true);
        }
    }
#endif

    private async Task SelectAllShownMonsters()
    {
        var shown = _vm.BrowserItems.Where(asset => asset.Record.Type == ResourceType.Monster).ToArray();
        if (shown.Length == 0) return;
        await _vm.UpdateSelectionAsync(shown[0], shown);
        _monsterWorkflowHost?.ShowStatusMessage($"Selected all {shown.Length:N0} shown monsters. Use List view for multi-select before exporting a subset.");
    }

#if WINDOWS
    private async Task ExportSelectedMonsterBatch()
    {
        var selected = _vm.SelectedAssets.Where(asset => asset.Record.Type == ResourceType.Monster).ToArray();
        if (selected.Length == 0) { _monsterWorkflowHost?.ShowStatusMessage("Select one or more monsters first."); return; }
        if (_modelBrowser is null || _monsterWorkflowHost is null) { _monsterWorkflowHost?.ShowStatusMessage("The monster model workspace is not ready."); return; }
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) { _monsterWorkflowHost.ShowStatusMessage("Folder selection is unavailable."); return; }
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the parent folder for the monster batch.", AllowMultiple = false });
        if (folders.Count == 0) return;
        var parent = folders[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(parent)) { _monsterWorkflowHost.ShowStatusMessage("Choose a local folder for the batch."); return; }

        using var cancellation = new CancellationTokenSource();
        var status = new TextBlock { Text = "Starting batch…", Margin = new Thickness(16), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var cancel = new Button { Content = "Cancel", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 16) };
        var progressWindow = new Window { Title = "Export monster batch", Width = 420, SizeToContent = Avalonia.Controls.SizeToContent.Height,
            CanResize = false, Content = new StackPanel { Children = { status, cancel } } };
        cancel.Click += (_, _) => { cancellation.Cancel(); status.Text = "Cancelling batch…"; };
        EventHandler<WindowClosingEventArgs> closeHandler = (_, e) =>
        {
            if (!cancellation.IsCancellationRequested) { e.Cancel = true; cancellation.Cancel(); status.Text = "Cancelling batch…"; }
        };
        progressWindow.Closing += closeHandler;
        progressWindow.Show(this);
        try
        {
            var entries = selected.Select(asset => new DqixMonsterExportPackage.BatchEntry
                { EntityId = asset.Record.Id, DisplayName = asset.Record.Name }).ToArray();
            var progress = new Progress<string>(message => status.Text = message);
            var result = await DqixMonsterExportPackage.ExportBatchAsync(entries,
                Path.Combine(parent, "monster-batch-export"), async (entry, token) =>
                {
                    await SelectMonsterForPackageAsync(entry.EntityId, token);
                    string? gltfStage = null;
                    try
                    {
                        return await Task.Run(() => BuildMonsterPackageRequest(entry.EntityId, entry.DisplayName, out gltfStage), token);
                    }
                    finally { if (gltfStage is not null && Directory.Exists(gltfStage)) Directory.Delete(gltfStage, true); }
                }, cancellation.Token, progress);
            _monsterWorkflowHost.ShowStatusMessage($"Batch complete: {result.Exported} exported, {result.Skipped} skipped. Index: {result.IndexPath}");
        }
        catch (OperationCanceledException)
        {
            _monsterWorkflowHost.ShowStatusMessage("Batch cancelled; staging packages and index were removed.");
        }
        catch (Exception error)
        {
            _monsterWorkflowHost.ShowStatusMessage("Batch export stopped: " + error.GetBaseException().Message);
        }
        finally { progressWindow.Closing -= closeHandler; progressWindow.Close(); }
    }

    private async Task SelectMonsterForPackageAsync(string entityId, CancellationToken cancellationToken)
    {
        if (_modelBrowser is null || _monsterWorkflowHost is null) throw new InvalidOperationException("Monster model workspace is unavailable.");
        var semantic = DqixSemanticIndex.Load(_vm.WorkspaceRoot, "");
        var entity = semantic.Entities.SingleOrDefault(item => string.Equals(item.EntityId, entityId, StringComparison.Ordinal));
        var resource = entity?.FindResourceByRole("model");
        if (resource is null || !string.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("No verified model resource is recorded for this monster.");
        var stored = ReadVerifiedStoredResource(_vm.WorkspaceRoot, resource.RelativePath, out var decoded);
        if (decoded.Length == 0) throw new InvalidDataException("The verified model member has no decoded bytes.");
        var wantedHash = HashBytes(decoded);
        _monsterWorkflowHost.SelectMonsterEntity(entityId);
        for (int attempt = 0; attempt < 600; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = _modelBrowser.CurrentContext;
            if (_modelBrowser.CurrentResult?.Mesh is not null && context is not null
                && string.Equals(context.NativeSHA256, wantedHash, StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(50, cancellationToken);
        }
        throw new InvalidDataException("The selected monster model did not finish loading within 30 seconds.");
    }

    private DqixMonsterExportPackage.Request BuildMonsterPackageRequest(string entityId, string displayName, out string gltfStage)
    {
        var workspace = _vm.WorkspaceRoot;
        var semantic = DqixSemanticIndex.Load(workspace, "");
        var entity = semantic.Entities.SingleOrDefault(item => string.Equals(item.EntityId, entityId, StringComparison.Ordinal));
        if (!semantic.IsLoaded || entity is null) throw new InvalidDataException("No verified semantic monster record is available.");
        var context = _modelBrowser?.CurrentContext;
        var mesh = _modelBrowser?.CurrentResult?.Mesh;
        if (context is null || mesh is null || !File.Exists(context.NativePath)) throw new InvalidDataException("The selected monster has no loaded native model.");
        var modelResource = entity.FindResourceByRole("model");
        if (modelResource is null || !string.Equals(modelResource.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The monster has no verified model resource identity.");

        var request = new DqixMonsterExportPackage.Request { EntityId = entity.EntityId, DisplayName = displayName,
            AppVersion = typeof(MainWindow).Assembly.GetName().Version?.ToString() ?? "0.8.0" };
        var located = CheckpointLocator.Find(workspace);
        if (located is null || !File.Exists(located.Checkpoint)) throw new InvalidDataException("The source checkpoint is unavailable.");
        request.CheckpointIdentity = Path.GetRelativePath(workspace, located.Checkpoint).Replace('\\', '/') + "#sha256=" + HashFile(located.Checkpoint);

        foreach (var resource in entity.Resources.Where(item => string.Equals(item.Confidence, "verified", StringComparison.OrdinalIgnoreCase)))
        {
            var bytes = ReadVerifiedStoredResource(workspace, resource.RelativePath);
            request.Resources.Add(new DqixMonsterExportPackage.StoredResource
            {
                ResourceId = resource.ResourceId, Role = resource.Role, RelativePath = resource.RelativePath,
                Confidence = resource.Confidence, Bytes = bytes
            });
        }
        if (request.Resources.Count == 0 || !request.Resources.Any(item => item.ResourceId == modelResource.ResourceId))
            throw new InvalidDataException("The verified model's original stored bytes were not resolved.");
        foreach (var relationship in entity.Relationships)
            request.Relationships.Add(new DqixMonsterExportPackage.Relationship { Type = relationship.Type,
                SourceResourceId = entity.EntityId, TargetResourceId = relationship.TargetResourceId,
                Confidence = relationship.Confidence, Evidence = relationship.EvidenceRecord + " " + relationship.EvidenceSource });

        gltfStage = Path.Combine(workspace, "Runtime", "monster-package-stage-" + Guid.NewGuid().ToString("N"));
        var gltf = _modelBrowser!.ExportGltf(gltfStage);
        request.Artifacts.Add(new DqixMonsterExportPackage.Artifact { Role = "model", Path = "model/monster.gltf", Bytes = File.ReadAllBytes(gltf.GltfPath), SourceResourceIds = { modelResource.ResourceId } });
        request.Artifacts.Add(new DqixMonsterExportPackage.Artifact { Role = "model-buffer", Path = "model/monster.bin", Bytes = File.ReadAllBytes(gltf.BinPath), SourceResourceIds = { modelResource.ResourceId } });
        foreach (var image in Directory.GetFiles(gltfStage, "*.png", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            var png = File.ReadAllBytes(image);
            var textureName = Path.GetFileNameWithoutExtension(image) + "-" + HashBytes(png).Substring(0, 10) + ".png";
            request.Artifacts.Add(new DqixMonsterExportPackage.Artifact { Role = "texture", Path = "textures/" + textureName, Bytes = png, SourceResourceIds = { modelResource.ResourceId } });
        }
        AddTextureInspectorArtifacts(request, workspace, entity, modelResource, semantic);
        var skeleton = new { jointNames = mesh.JointNames, parents = mesh.JointParent ?? Array.Empty<int>(), hasSkin = mesh.JointNames.Count > 0 };
        request.Artifacts.Add(new DqixMonsterExportPackage.Artifact { Role = "skeleton", Path = "model/skeleton.json", Bytes = JsonSerializer.SerializeToUtf8Bytes(skeleton, new JsonSerializerOptions { WriteIndented = true }), SourceResourceIds = { modelResource.ResourceId } });
        var statisticTables = entity.MonsterDataFields.Values.Select(field => Path.GetFileName(field.SourceTable ?? ""))
            .Where(name => !string.IsNullOrWhiteSpace(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var statisticsSourceIds = entity.Resources.Where(resource => string.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase)
            && (resource.Role.Contains("gameplay", StringComparison.OrdinalIgnoreCase)
                || statisticTables.Contains(DqixSemanticEntity.FileNameOf(resource.RelativePath))))
            .Select(resource => resource.ResourceId).Distinct(StringComparer.Ordinal).ToArray();
        if (statisticsSourceIds.Length == 0) throw new InvalidDataException("No verified gameplay-record resource is linked to this monster's statistics.");
        var statistics = new { entityId = entity.EntityId, displayName, fields = entity.MonsterDataFields.ToDictionary(pair => pair.Key,
            pair => new { pair.Value.Value, pair.Value.DisplayValue, pair.Value.State, pair.Value.SourceTable, pair.Value.Offset, pair.Value.ProvenanceNote }) };
        var statArtifact = new DqixMonsterExportPackage.Artifact { Role = "statistics", Path = "statistics/monster.json", Bytes = JsonSerializer.SerializeToUtf8Bytes(statistics, new JsonSerializerOptions { WriteIndented = true }) };
        statArtifact.SourceResourceIds.AddRange(statisticsSourceIds);
        request.Artifacts.Add(statArtifact);
        return request;
    }

    private static void AddTextureInspectorArtifacts(DqixMonsterExportPackage.Request request, string workspace,
        DqixSemanticEntity entity, DqixSemanticResource modelResource, DqixSemanticIndex semantic)
    {
        var selectedModel = DqixTextureInspectorModelRef.FromMemberPath(entity.EntityId, modelResource.RelativePath);
        var verifiedModels = new List<DqixTextureInspectorModelRef>();
        foreach (var candidate in semantic.Entities)
        {
            var model = candidate.FindResourceByRole("model");
            if (model is null || !string.Equals(model.Confidence, "verified", StringComparison.OrdinalIgnoreCase)) continue;
            try { verifiedModels.Add(DqixTextureInspectorModelRef.FromMemberPath(candidate.EntityId, model.RelativePath)); }
            catch (ArgumentException) { }
        }
        var inspected = new DqixTextureInspector(workspace).Inspect(selectedModel, verifiedModels);
        if (inspected.Textures.Count == 0)
            throw new InvalidDataException("Texture Inspector found no verified texture or UV readout for this model; refusing an incomplete UV package.");

        var uvCsv = new System.Text.StringBuilder("modelId,textureIdentity,partIndex,drawOrdinal,triangleIndex,minU,maxU,minV,maxV,coordinateSpace\r\n");
        var paletteIdentities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var texture in inspected.Textures)
        {
            var selectedPalette = inspected.Bindings.FirstOrDefault(binding => binding.State == "Verified"
                && binding.TextureIdentity == texture.Identity && binding.PaletteIdentity.Length > 0) is { } binding
                ? texture.Palettes.FirstOrDefault(palette => palette.Identity == binding.PaletteIdentity) : null;
            var textureStage = Path.Combine(workspace, "Runtime", "monster-package-texture-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                DqixTextureInspector.ExportPng(texture, selectedPalette, textureStage);
                using var bitmap = new System.Drawing.Bitmap(textureStage);
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 98, 230, 188), 1f))
                {
                    foreach (var triangle in inspected.UvTriangles.Where(item => string.Equals(item.TextureIdentity, texture.Identity, StringComparison.Ordinal)))
                    {
                        graphics.DrawRectangle(pen, (float)triangle.MinU, (float)triangle.MinV,
                            (float)(triangle.MaxU - triangle.MinU), (float)(triangle.MaxV - triangle.MinV));
                        uvCsv.Append(Csv(triangle.ModelId)).Append(',').Append(Csv(triangle.TextureIdentity)).Append(',')
                            .Append(triangle.PartIndex.ToString(CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.DrawOrdinal.ToString(CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.TriangleIndex.ToString(CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.MinU.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.MaxU.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.MinV.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                            .Append(triangle.MaxV.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                            .Append(Csv(triangle.CoordinateSpace)).Append("\r\n");
                    }
                    using var stream = new MemoryStream();
                    bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                    var uvPng = stream.ToArray();
                    var textureStem = SafePackageName(texture.Name) + "-" + HashBytes(System.Text.Encoding.UTF8.GetBytes(texture.Identity)).Substring(0, 10);
                    var uvArtifact = new DqixMonsterExportPackage.Artifact { Role = "uv-layout", Path = "uv/" + textureStem + ".png", Bytes = uvPng };
                    uvArtifact.SourceResourceIds.Add(modelResource.ResourceId);
                    request.Artifacts.Add(uvArtifact);
                }
            }
            finally { if (File.Exists(textureStage)) File.Delete(textureStage); }

            foreach (var palette in texture.Palettes)
            {
                if (!paletteIdentities.Add(palette.Identity)) continue;
                var paletteBytes = DqixTextureInspector.ReadSourceSegment(workspace, palette.Source, false);
                if (paletteBytes.Length == 0 || paletteBytes.Length != palette.EntryCount * 2)
                    throw new InvalidDataException("Texture Inspector palette byte count disagrees with its verified entry count: " + palette.Name);
                var nativePalette = new DqixTextureEvidence.Palette { Name = palette.Name, Data = paletteBytes };
                int swatchWidth = checked(palette.EntryCount * 16);
                var indexes = new byte[checked(swatchWidth * 16)];
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < swatchWidth; x++) indexes[y * swatchWidth + x] = checked((byte)(x / 16));
                var swatchTexture = new DqixTextureEvidence.Texture { Name = palette.Name, Width = swatchWidth, Height = 16, Format = 4, Data = indexes };
                using var swatch = DqixTextureEvidence.Decode(swatchTexture, nativePalette);
                using var swatchStream = new MemoryStream();
                swatch.Save(swatchStream, System.Drawing.Imaging.ImageFormat.Png);
                var paletteStem = SafePackageName(palette.Name) + "-" + HashBytes(System.Text.Encoding.UTF8.GetBytes(palette.Identity)).Substring(0, 10);
                var palettePng = new DqixMonsterExportPackage.Artifact { Role = "palette-swatches", Path = "palettes/" + paletteStem + ".png", Bytes = swatchStream.ToArray() };
                palettePng.SourceResourceIds.Add(modelResource.ResourceId);
                request.Artifacts.Add(palettePng);
                var text = new System.Text.StringBuilder("palette\t").Append(palette.Name).Append("\r\nidentity\t").Append(palette.Identity).Append("\r\nentry\trgb555\r\n");
                for (int entry = 0; entry < palette.EntryCount; entry++)
                {
                    int offset = entry * 2;
                    ushort value = (ushort)(paletteBytes[offset] | paletteBytes[offset + 1] << 8);
                    text.Append(entry.ToString(CultureInfo.InvariantCulture)).Append("\t0x").Append(value.ToString("X4", CultureInfo.InvariantCulture)).Append("\r\n");
                }
                var paletteText = new DqixMonsterExportPackage.Artifact { Role = "palette-data", Path = "palettes/" + paletteStem + ".txt", Bytes = System.Text.Encoding.UTF8.GetBytes(text.ToString()) };
                paletteText.SourceResourceIds.Add(modelResource.ResourceId);
                request.Artifacts.Add(paletteText);
            }
        }
        var csvArtifact = new DqixMonsterExportPackage.Artifact { Role = "uv-data", Path = "uv/triangles.csv", Bytes = System.Text.Encoding.UTF8.GetBytes(uvCsv.ToString()) };
        csvArtifact.SourceResourceIds.Add(modelResource.ResourceId);
        request.Artifacts.Add(csvArtifact);
    }

    private static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

    private static byte[] ReadVerifiedStoredResource(string workspace, string relativePath) => ReadVerifiedStoredResource(workspace, relativePath, out _);

    private static byte[] ReadVerifiedStoredResource(string workspace, string relativePath, out byte[] decodedBytes)
    {
        decodedBytes = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(relativePath)) throw new InvalidDataException("A verified resource has no member path.");
        var parts = relativePath.Replace('\\', '/').Split('!');
        var parentRelative = parts[0];
        var parent = ResolveWorkspaceResource(workspace, parentRelative);
        if (parts.Length == 1) { decodedBytes = File.ReadAllBytes(parent); return decodedBytes; }
        var relation = DqixNestedMemberDataReader.ReadContainerRelation(File.ReadAllBytes(parent), 0, parent, relativePath);
        if (relation.StoredBytes is not { Length: > 0 }) throw new InvalidDataException("Verified nested resource could not be read: " + relativePath + ". " + relation.Reason);
        decodedBytes = relation.DecodedBytes ?? relation.StoredBytes;
        return relation.StoredBytes;
    }

    private static string ResolveWorkspaceResource(string workspace, string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        foreach (var candidate in new[] { Path.Combine(workspace, normalized), Path.Combine(workspace, "UNPACKED", normalized) })
        {
            var full = Path.GetFullPath(candidate);
            if (full.StartsWith(Path.GetFullPath(workspace) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) return full;
        }
        throw new FileNotFoundException("Verified resource file is missing from the prepared workspace.", relativePath);
    }

    private static string SafePackageName(string value) => string.Concat((value ?? "monster").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim('.');
    private static string HashFile(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(); }
    private static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
#endif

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
