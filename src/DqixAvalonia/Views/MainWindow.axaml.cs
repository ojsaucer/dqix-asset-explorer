using System.ComponentModel;
using System.IO;
using System.Threading;
using Dqix.Working;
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
    private const double MaxBrowserWidth = 800;
    private const double MinDetailWidth = 450;

    private readonly MainWindowViewModel _vm;
    private double _navWidth = 220;
    private double _browserWidth = 300;
    private double _navWidthShare = 0.15;
    private double _browserWidthShare = 0.36;
    private double _layoutReferenceWidth;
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
    private bool _modelPreviewClosed;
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
        SizeChanged += OnWindowSizeChanged;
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
            _navWidthShare = 0.15;
            _browserWidthShare = 0.36;
        }
        else
        {
            _navWidthShare = Math.Clamp(_navWidth / Math.Max(targetWidth, 1), 0.10, 0.30);
            _browserWidthShare = Math.Clamp(_browserWidth / Math.Max(targetWidth, 1), 0.12, 0.40);
        }

        ApplyProportionalPanelWidths(targetWidth);
    }

    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (!_layoutReady || _layoutReferenceWidth <= 0 || _draggingNav || _draggingBrowser || e.NewSize.Width <= 0)
        {
            return;
        }

        ApplyProportionalPanelWidths(e.NewSize.Width);
    }

    private void ApplyProportionalPanelWidths(double width)
    {
        if (width <= 0 || _draggingNav || _draggingBrowser)
        {
            return;
        }

        _navWidth = Math.Clamp(width * _navWidthShare, MinNavWidth, Math.Max(MinNavWidth, width * 0.30));
        _browserWidth = Math.Clamp(width * _browserWidthShare, MinBrowserWidth, Math.Max(MinBrowserWidth, width * 0.40));
        var leftPanelBudget = Math.Max(MinNavWidth + MinBrowserWidth, width - MinDetailWidth);
        var extraNav = _navWidth - MinNavWidth;
        var extraBrowser = _browserWidth - MinBrowserWidth;
        var extraBudget = Math.Max(0, leftPanelBudget - MinNavWidth - MinBrowserWidth);
        var extras = extraNav + extraBrowser;
        if (extras > extraBudget && extras > 0)
        {
            var scale = extraBudget / extras;
            _navWidth = MinNavWidth + extraNav * scale;
            _browserWidth = MinBrowserWidth + extraBrowser * scale;
        }
        _layoutReferenceWidth = width;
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
        }
#endif
        DisposeModelPreview();
#if WINDOWS
        _modelStartup?.Dispose();
        _modelStartup = null;
#endif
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
        if (e.PropertyName == nameof(MainWindowViewModel.ShowModelWorkspace))
        {
            if (!_vm.ShowModelWorkspace) CloseModelPreview();
            else if (_modelPreviewClosed)
            {
                _modelPreviewClosed = false;
#if WINDOWS
                _modelBrowser?.ResumeScheduling();
#endif
                if (_monsterWorkflowHost is not null)
                {
                    if (_vm.IsMonstersPage) _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
                    else if (_vm.IsModelsPage) _monsterWorkflowHost.SelectModelCode(SelectedModelCode());
                }
            }
        }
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
                    _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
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
            _monsterWorkflowHost?.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsModelsPage)
        {
            _monsterWorkflowHost?.SelectModelCode(SelectedModelCode());
        }
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedAsset) && _vm.IsMapsPage)
        {
            SelectCurrentMap();
        }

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
            if (_vm.IsMonstersPage) _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
            else if (_vm.IsModelsPage) _monsterWorkflowHost.SelectModelCode(SelectedModelCode());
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
        _monsterWorkflowHost = new MonsterWorkflowNativeHost(_vm.WorkspaceRoot)
        {
            IsVisible = _vm.IsMonstersPage || _vm.IsModelsPage
        };
        if (_vm.IsMonstersPage) _monsterWorkflowHost.SelectMonsterEntity(_vm.SelectedAsset?.Record.Id);
        else if (_vm.IsModelsPage) _monsterWorkflowHost.SelectModelCode(SelectedModelCode());
        ModelWorkflowContainer.Children.Add(_monsterWorkflowHost);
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

    private async void CloseModelPreview()
    {
        if (_modelPreviewClosed) return;
#if WINDOWS
        if (_monsterWorkflowHost is null && _modelBrowser is null) return;
#else
        if (_monsterWorkflowHost is null) return;
#endif
        _modelPreviewClosed = true;
#if WINDOWS
        var browser = _modelBrowser;
        if (_monsterWorkflowHost is not null) _monsterWorkflowHost.ResetForClose();
        else if (browser is not null)
        {
            browser.CancelPending();
            browser.BeginCloseDrain();
            browser.ClearRenderTarget();
        }
        ModelWorkflowContainer.IsVisible = false;
        if (browser is not null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!browser.IsQuiescent && clock.ElapsedMilliseconds < 5000)
                await Task.Delay(5);
        }
#else
        _monsterWorkflowHost?.ResetForClose();
        ModelWorkflowContainer.IsVisible = false;
#endif
    }

    private void DisposeModelPreview()
    {
#if WINDOWS
        var browser = _modelBrowser;
        var host = _monsterWorkflowHost;
        _modelBrowser = null;
        _monsterWorkflowHost = null;
        _modelBrowserInitializationStarted = false;
        ModelWorkflowContainer.IsVisible = false;
        if (browser is not null)
        {
            browser.CancelPending();
            browser.BeginCloseDrain();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!browser.IsQuiescent && clock.ElapsedMilliseconds < 5000)
                Thread.Sleep(5);
        }
        host?.DisposeWorkflow();
        ModelWorkflowContainer.Children.Clear();
        browser?.Dispose();
#else
        var host = _monsterWorkflowHost;
        _monsterWorkflowHost = null;
        ModelWorkflowContainer.IsVisible = false;
        host?.DisposeWorkflow();
        ModelWorkflowContainer.Children.Clear();
#endif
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
        MapViewSummaryText.Text = "Loading interactive map scene Â· " + requested;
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
            var item = new MenuItem { Header = (isCurrent ? "âœ“  " : "    ") + captured.Label };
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
            _monsterWorkflowHost?.ShowStatusMessage($"Exported textured GLB: {Path.GetFileName(result.GlbPath)} Â· {result.GlbBytes:N0} bytes Â· {result.TexturedMaterials:N0} textured materials");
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

    private void OnGameSelectorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control target)
        {
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Items.Add(new MenuItem { Header = "DQIX Â· USA (prepared workspace)", IsEnabled = false });
        var settings = new MenuItem { Header = "Workspace settingsâ€¦" };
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
        var width = Math.Max(Width, 1);
        _navWidthShare = Math.Clamp(_navWidth / width, 0.10, 0.30);
        _browserWidthShare = Math.Clamp(_browserWidth / width, 0.12, 0.40);
        _layoutReferenceWidth = width;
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
