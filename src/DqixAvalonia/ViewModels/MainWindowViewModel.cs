using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using DqixAvalonia.Models;
using DqixAvalonia.Services;

namespace DqixAvalonia.ViewModels;

public enum PreviewLoadState
{
    None,
    Loading,
    Ready,
    Unavailable,
    Failed
}

public sealed class SortOption
{
    public required string Label { get; init; }
    public required string Key { get; init; }
    public override string ToString() => Label;
}

public sealed class MainWindowViewModel : ObservableObject
{
    private static readonly SortOption[] AllSortOptions =
    {
        new() { Label = "Default order", Key = "default" },
        new() { Label = "Name (A–Z)", Key = "name_asc" },
        new() { Label = "Name (Z–A)", Key = "name_desc" },
        new() { Label = "Category, then name", Key = "category" },
        new() { Label = "Size (largest first)", Key = "size_desc" }
    };

    private static readonly JsonSerializerOptions DiagnosticJson = new() { WriteIndented = true };

    private IAssetCatalogService _catalogService;
    private IThumbnailService _thumbnails;
    private readonly PreferencesService _preferencesService;
    private readonly AppPreferences _preferences;
    private WorkspaceLocation _location;
    private readonly AppLaunchOptions _options;
    private readonly Func<WorkspaceLocation, (IAssetCatalogService Catalog, IThumbnailService Thumbnails)>? _workspaceServicesFactory;
    private readonly HashSet<string> _favorites;
    private readonly List<string> _favoriteOrder;
    private readonly List<string> _recent;
    private readonly Dictionary<ResourceRecord, AssetItemViewModel> _vmCache = new();
    private readonly ConcurrentDictionary<string, Lazy<List<FileDependencyGroupViewModel>>> _dependencyGroupsCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<NavNode> _allNavNodes = new();
    private readonly List<NavState> _history = new();
    private CatalogSnapshot? _catalog;
    private int _historyIndex = -1;
    private bool _suppressQueries;
    private bool _isRestoringState;
    private bool _initialized;
    private bool _isLoaded;
    private bool _isLoading;
    private string _loadingMessage = "Reading prepared workspace catalogs…";
    private string? _loadError;
    private string _globalSearchText = "";
    private string _browserFilterText = "";
    private string _currentCategoryId = "monsters";
    private string _lastNonSearchCategory = "monsters";
    private string _currentSearchQuery = "";
    private bool _isSearchView;
    private bool _isBrowserBusy;
    private string _title = "Monsters";
    private string _subtitle = "";
    private string _countLabel = "";
    private string _browserEmptyMessage = "";
    private bool _favoritesOnly;
    private SortOption _selectedSort = AllSortOptions[0];
    private bool _showStageGrid = true;
    private IReadOnlyList<NavGroup> _navGroups = Array.Empty<NavGroup>();
    private IReadOnlyList<AssetItemViewModel> _browserItems = Array.Empty<AssetItemViewModel>();
    private IReadOnlyList<AssetItemViewModel> _selectedAssets = Array.Empty<AssetItemViewModel>();
    private IReadOnlyList<TabViewModel> _tabs = Array.Empty<TabViewModel>();
    private TabViewModel? _activeTab;
    private IReadOnlyList<TabSectionViewModel> _tabSections = Array.Empty<TabSectionViewModel>();
    private IReadOnlyList<DetailRow> _settingsRows = Array.Empty<DetailRow>();
    private AssetItemViewModel? _selectedAsset;
    private Bitmap? _previewBitmap;
    private PreviewLoadState _previewState = PreviewLoadState.None;
    private string _previewUnavailableMessage = "";
    private string _previewBadge = "";
    private string _previewNote = "";
    private bool _isSettingsView;
    private bool _initialTabApplied;
    private bool _hasWorkspace;
    private string _workspaceName = "";
    private string _workspaceChipDetail = "No workspace";
    private string _catalogSummary = "";
    private string _footerTitle = "No workspace loaded";
    private string _footerDetail = "Select a prepared workspace to begin.";
    private CancellationTokenSource? _queryCts;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _debounceCts;
    private CancellationTokenSource? _filterDebounceCts;
    private CancellationTokenSource? _savePrefsCts;
    private int _searchTotal;
    private long _tabBuildGeneration;

    public MainWindowViewModel(
        IAssetCatalogService catalogService,
        IThumbnailService thumbnails,
        PreferencesService preferencesService,
        AppPreferences preferences,
        WorkspaceLocation location,
        AppLaunchOptions options,
        Func<WorkspaceLocation, (IAssetCatalogService Catalog, IThumbnailService Thumbnails)>? workspaceServicesFactory = null)
    {
        _catalogService = catalogService;
        _thumbnails = thumbnails;
        _preferencesService = preferencesService;
        _preferences = preferences;
        _location = location;
        _options = options;
        _workspaceServicesFactory = workspaceServicesFactory;
        UiPerformance.Configure(_options.PerfDiagnosticsPath, _location.Root);

        _favoriteOrder = (preferences.FavoriteIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _favorites = new HashSet<string>(_favoriteOrder, StringComparer.OrdinalIgnoreCase);
        _recent = (preferences.RecentIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(32)
            .ToList();

        BackCommand = new RelayCommand(() => _ = GoBackAsync(), () => _historyIndex > 0);
        ForwardCommand = new RelayCommand(() => _ = GoForwardAsync(), () => _historyIndex >= 0 && _historyIndex < _history.Count - 1);
        SelectNavCommand = new RelayCommand(parameter =>
        {
            if (parameter is string id)
            {
                _ = SelectNavAsync(id);
            }
        });
        SelectTabCommand = new RelayCommand(parameter =>
        {
            if (parameter is TabViewModel tab)
            {
                SelectTab(tab);
            }
        });
        ToggleFavoriteCommand = new RelayCommand(() => _ = ToggleFavoriteAsync());
        OpenRelatedCommand = new RelayCommand(parameter =>
        {
            if (parameter is AssetItemViewModel asset)
            {
                _ = OpenRelatedAsync(asset);
            }
        });
        OpenDependencyCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel row && row.MemberPath.Contains('!'))
                DependencyActionRequested?.Invoke(this, new DependencyActionEventArgs(DependencyAction.OpenPreview, row));
            else if (parameter is FileDependencyRowViewModel { TargetRecord: not null } topLevel)
                _ = OpenDependencyAsync(topLevel.TargetRecord!);
        });
        RevealDependencyCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel { TargetRecord: { Type: ResourceType.InventoryFile } record })
                _ = NavigateToCategoryCoreAsync("all", record.Id, "", "", false, SelectedSort.Key, pushHistory: true, initial: false);
        });
        OpenDependencyUseCommand = new RelayCommand(parameter =>
        {
            if (parameter is DependencyAssetViewModel asset) _ = OpenRelatedAsync(GetOrCreateVm(asset.Record));
        });
        CopyDependencyPathCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel row)
                DependencyActionRequested?.Invoke(this, new DependencyActionEventArgs(DependencyAction.CopyPath, row));
        });
        ExportDependencyCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel row)
                DependencyActionRequested?.Invoke(this, new DependencyActionEventArgs(DependencyAction.Export, row));
        });
        ExportRawDependencyCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel row)
                DependencyActionRequested?.Invoke(this, new DependencyActionEventArgs(DependencyAction.ExportRaw, row));
        });
        ExportConvertedDependencyCommand = new RelayCommand(parameter =>
        {
            if (parameter is FileDependencyRowViewModel row)
                DependencyActionRequested?.Invoke(this, new DependencyActionEventArgs(DependencyAction.ExportConverted, row));
        });
        MarkFavoritesCommand = new RelayCommand(MarkSelectedAsFavorites, () => SelectedAssets.Count > 0);
        ClearSelectionCommand = new RelayCommand(RequestClearSelection, () => SelectedAssets.Count > 0);
        ClearFavoritesCommand = new RelayCommand(ClearFavorites);
        ClearRecentCommand = new RelayCommand(ClearRecent);
        RetryLoadCommand = new RelayCommand(() => _ = RetryLoadAsync());
        ShowSettingsCommand = new RelayCommand(() => _ = ShowSettingsAsync(pushHistory: true));
        ShowFilesTabCommand = new RelayCommand(ShowFilesTab);
        SetSortCommand = new RelayCommand(parameter =>
        {
            if (parameter is string key) SetSortByKey(key);
        });
        ClearGlobalSearchCommand = new RelayCommand(ClearGlobalSearch);

        HasWorkspace = _location.IsAvailable;
        WorkspaceName = _location.IsAvailable ? Path.GetFileName(_location.Root!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : "No workspace";
        WorkspaceChipDetail = _location.IsAvailable ? "Prepared workspace" : "Not connected";
        FooterTitle = _location.IsAvailable ? "Prepared workspace" : "No workspace loaded";
        FooterDetail = _location.IsAvailable ? _location.Root! : (_location.Error ?? "Select a workspace.");
        BuildNavGroups();
        UpdateNavCounts();
        UpdateSettingsView();
    }

    public event EventHandler? ClearSelectionRequested;
    public event EventHandler<DependencyActionEventArgs>? DependencyActionRequested;

    public PreferencesService PreferencesService => _preferencesService;
    public int MonsterGridColumns => Math.Clamp(_preferences.MonsterGridColumns, 2, 4);
    public int? InitialWindowWidth => _options.WindowWidth;
    public int? InitialWindowHeight => _options.WindowHeight;

    // ----- Commands -----
    public RelayCommand BackCommand { get; }
    public RelayCommand ForwardCommand { get; }
    public RelayCommand SelectNavCommand { get; }
    public RelayCommand SelectTabCommand { get; }
    public RelayCommand ToggleFavoriteCommand { get; }
    public RelayCommand OpenRelatedCommand { get; }
    public RelayCommand OpenDependencyCommand { get; }
    public RelayCommand RevealDependencyCommand { get; }
    public RelayCommand OpenDependencyUseCommand { get; }
    public RelayCommand CopyDependencyPathCommand { get; }
    public RelayCommand ExportDependencyCommand { get; }
    public RelayCommand ExportRawDependencyCommand { get; }
    public RelayCommand ExportConvertedDependencyCommand { get; }
    public RelayCommand MarkFavoritesCommand { get; }
    public RelayCommand ClearSelectionCommand { get; }
    public RelayCommand ClearFavoritesCommand { get; }
    public RelayCommand ClearRecentCommand { get; }
    public RelayCommand RetryLoadCommand { get; }
    public RelayCommand ShowSettingsCommand { get; }
    public RelayCommand ShowFilesTabCommand { get; }
    public RelayCommand SetSortCommand { get; }
    public RelayCommand ClearGlobalSearchCommand { get; }

    // ----- Top bar / navigation -----
    public IReadOnlyList<NavGroup> NavGroups
    {
        get => _navGroups;
        private set => SetProperty(ref _navGroups, value);
    }

    public bool HasWorkspace
    {
        get => _hasWorkspace;
        private set => SetProperty(ref _hasWorkspace, value);
    }

    public string WorkspaceName
    {
        get => _workspaceName;
        private set => SetProperty(ref _workspaceName, value);
    }

    public string WorkspaceChipDetail
    {
        get => _workspaceChipDetail;
        private set => SetProperty(ref _workspaceChipDetail, value);
    }

    public string CatalogSummary
    {
        get => _catalogSummary;
        private set => SetProperty(ref _catalogSummary, value);
    }

    public string FooterTitle
    {
        get => _footerTitle;
        private set => SetProperty(ref _footerTitle, value);
    }

    public string FooterDetail
    {
        get => _footerDetail;
        private set => SetProperty(ref _footerDetail, value);
    }

    public string GlobalSearchText
    {
        get => _globalSearchText;
        set
        {
            if (SetProperty(ref _globalSearchText, value ?? ""))
            {
                OnPropertyChanged(nameof(HasGlobalSearchText));
                if (!_suppressQueries && _isLoaded)
                {
                    QueueGlobalSearch(_globalSearchText);
                }
            }
        }
    }

    public bool HasGlobalSearchText => !string.IsNullOrEmpty(_globalSearchText);

    public bool BackEnabled => _historyIndex > 0;
    public bool ForwardEnabled => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    // ----- Loading / failure -----
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                RaiseWorkspaceVisibility();
            }
        }
    }

    public string LoadingMessage
    {
        get => _loadingMessage;
        private set => SetProperty(ref _loadingMessage, value);
    }

    public string? LoadError
    {
        get => _loadError;
        private set
        {
            if (SetProperty(ref _loadError, value))
            {
                OnPropertyChanged(nameof(HasLoadError));
                OnPropertyChanged(nameof(AttemptedPathDisplay));
                RaiseWorkspaceVisibility();
            }
        }
    }

    public bool HasLoadError => !string.IsNullOrEmpty(_loadError);

    public string AttemptedPathDisplay
    {
        get
        {
            var path = _catalog?.WorkspaceRoot ?? _location.Root ?? _location.AttemptedPath;
            if (string.IsNullOrWhiteSpace(path)) path = _options.WorkspacePath;
            return string.IsNullOrWhiteSpace(path) ? "No workspace path was given." : path;
        }
    }
    public string WorkspaceRoot => _catalog?.WorkspaceRoot ?? _location.Root ?? "";
    public bool IsModelsPage => string.Equals(_currentCategoryId, "models", StringComparison.OrdinalIgnoreCase);
    public bool IsMapsPage => string.Equals(_currentCategoryId, "maps", StringComparison.OrdinalIgnoreCase);
    public bool IsMonstersPage => string.Equals(_currentCategoryId, "monsters", StringComparison.OrdinalIgnoreCase);
    public bool IsModelWorkspacePage => IsModelsPage || IsMonstersPage;
    public bool ShowWorkspaceContent => !IsLoading && !HasLoadError && _isLoaded;
    public bool ShowBrowserControls => !IsLoading && !HasLoadError && _isLoaded && !IsSettingsView;
    public bool ShowDetailView => ShowWorkspaceContent && !IsSettingsView && HasSelectedAsset;
    public bool ShowSettingsView => ShowWorkspaceContent && IsSettingsView;
    public bool ShowEmptyWorkspace => ShowWorkspaceContent && !IsSettingsView && !HasSelectedAsset;

    // ----- Browser -----
    public string Title
    {
        get => _title;
        private set
        {
            if (SetProperty(ref _title, value)) OnPropertyChanged(nameof(BrowserSearchHint));
        }
    }

    internal bool IsSearchView => _isSearchView;
    internal string CurrentCategoryId => _isSearchView ? "search" : _currentCategoryId;

    public string BrowserSearchHint
    {
        get
        {
            if (IsSettingsView) return "Search";
            if (_isSearchView) return "Search results";
            var title = string.IsNullOrWhiteSpace(Title) ? "assets" : Title;
            return "Search " + title.ToLowerInvariant();
        }
    }

    public string Subtitle
    {
        get => _subtitle;
        private set => SetProperty(ref _subtitle, value);
    }

    public string CountLabel
    {
        get => _countLabel;
        private set => SetProperty(ref _countLabel, value);
    }

    public bool IsBrowserBusy
    {
        get => _isBrowserBusy;
        private set => SetProperty(ref _isBrowserBusy, value);
    }

    public string BrowserFilterText
    {
        get => _browserFilterText;
        set
        {
            if (SetProperty(ref _browserFilterText, value ?? ""))
            {
                if (!_suppressQueries && _isLoaded && !IsSettingsView)
                {
                    QueueFilterRefresh();
                }
            }
        }
    }

    public IReadOnlyList<SortOption> SortOptions => AllSortOptions;

    public bool ShowStageGrid
    {
        get => _showStageGrid;
        set => SetProperty(ref _showStageGrid, value);
    }

    public SortOption SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (value is not null && SetProperty(ref _selectedSort, value))
            {
                if (!_suppressQueries && _isLoaded && !IsLoading && !IsSettingsView)
                {
                    QueueFilterRefresh();
                }
            }
        }
    }

    public bool FavoritesOnly
    {
        get => _favoritesOnly;
        set
        {
            if (SetProperty(ref _favoritesOnly, value))
            {
                if (!_suppressQueries && _isLoaded && !IsLoading && !IsSettingsView)
                {
                    QueueFilterRefresh();
                }
            }
        }
    }

    public IReadOnlyList<AssetItemViewModel> BrowserItems
    {
        get => _browserItems;
        private set
        {
            if (SetProperty(ref _browserItems, value))
            {
                OnPropertyChanged(nameof(HasBrowserItems));
                OnPropertyChanged(nameof(IsBrowserEmpty));
            }
        }
    }

    public bool HasBrowserItems => BrowserItems.Count > 0;

    public bool IsBrowserEmpty
    {
        get
        {
            if (IsLoading || HasLoadError || IsBrowserBusy || IsSettingsView)
            {
                return false;
            }

            return BrowserItems.Count == 0;
        }
    }

    public string BrowserEmptyMessage
    {
        get => _browserEmptyMessage;
        private set
        {
            if (SetProperty(ref _browserEmptyMessage, value))
            {
                OnPropertyChanged(nameof(IsBrowserEmpty));
            }
        }
    }

    public IReadOnlyList<AssetItemViewModel> SelectedAssets
    {
        get => _selectedAssets;
        private set
        {
            if (SetProperty(ref _selectedAssets, value))
            {
                OnPropertyChanged(nameof(HasMultiSelection));
                OnPropertyChanged(nameof(MultiSelectionLabel));
                MarkFavoritesCommand.RaiseCanExecuteChanged();
                ClearSelectionCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasMultiSelection => SelectedAssets.Count > 1;
    public string MultiSelectionLabel => $"{SelectedAssets.Count} selected";

    // ----- Workspace -----
    public AssetItemViewModel? SelectedAsset
    {
        get => _selectedAsset;
        private set
        {
            if (!ReferenceEquals(_selectedAsset, value))
            {
                if (_selectedAsset is not null)
                {
                    _selectedAsset.PropertyChanged -= SelectedAssetOnPropertyChanged;
                    _selectedAsset.IsSelected = false;
                }

                _selectedAsset = value;
                if (_selectedAsset is not null)
                {
                    _selectedAsset.PropertyChanged += SelectedAssetOnPropertyChanged;
                    _selectedAsset.IsSelected = true;
                }

                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelectedAsset));
                OnPropertyChanged(nameof(SelectedAssetThumbnail));
                OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
                OnPropertyChanged(nameof(FavoriteGlyph));
                OnPropertyChanged(nameof(ShowViewportAnimationBar));
                RaiseWorkspaceVisibility();
            }
        }
    }

    public bool HasSelectedAsset => SelectedAsset is not null;
    public Bitmap? SelectedAssetThumbnail => SelectedAsset?.Thumbnail;
    public string FavoriteGlyph => SelectedAsset?.IsFavorite == true ? "★" : "☆";

    public bool IsSettingsView
    {
        get => _isSettingsView;
        private set
        {
            if (SetProperty(ref _isSettingsView, value))
            {
                RaiseWorkspaceVisibility();
            }
        }
    }

    public bool IsWorkspaceDetailVisible => ShowWorkspaceContent && !IsSettingsView && HasSelectedAsset;

    public PreviewLoadState PreviewState
    {
        get => _previewState;
        private set
        {
            if (SetProperty(ref _previewState, value))
            {
                OnPropertyChanged(nameof(IsPreviewLoading));
                OnPropertyChanged(nameof(IsPreviewReady));
                OnPropertyChanged(nameof(IsPreviewUnavailable));
                OnPropertyChanged(nameof(IsPreviewFailed));
                OnPropertyChanged(nameof(ShowViewportAnimationBar));
            }
        }
    }

    public bool IsPreviewLoading => PreviewState == PreviewLoadState.Loading;
    public bool IsPreviewReady => PreviewState == PreviewLoadState.Ready && _previewBitmap is not null;
    public bool IsPreviewUnavailable => PreviewState is PreviewLoadState.Unavailable or PreviewLoadState.None or PreviewLoadState.Failed;
    public bool IsPreviewFailed => PreviewState == PreviewLoadState.Failed;
    public bool ShowViewportAnimationBar => IsPreviewReady && SelectedAsset?.Record.Type == ResourceType.Monster;

    public Bitmap? PreviewBitmap
    {
        get => _previewBitmap;
        private set
        {
            if (SetProperty(ref _previewBitmap, value))
            {
                OnPropertyChanged(nameof(IsPreviewReady));
                OnPropertyChanged(nameof(ShowViewportAnimationBar));
            }
        }
    }

    public string PreviewUnavailableMessage
    {
        get => _previewUnavailableMessage;
        private set => SetProperty(ref _previewUnavailableMessage, value);
    }

    public string PreviewBadge
    {
        get => _previewBadge;
        private set => SetProperty(ref _previewBadge, value);
    }

    public string PreviewNote
    {
        get => _previewNote;
        private set
        {
            if (SetProperty(ref _previewNote, value))
            {
                OnPropertyChanged(nameof(HasPreviewNote));
            }
        }
    }

    public bool HasPreviewNote => !string.IsNullOrWhiteSpace(PreviewNote);

    public IReadOnlyList<TabViewModel> Tabs
    {
        get => _tabs;
        private set => SetProperty(ref _tabs, value);
    }

    public TabViewModel? ActiveTab
    {
        get => _activeTab;
        private set
        {
            if (SetProperty(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(IsPreviewTab));
                OnPropertyChanged(nameof(IsDetailTab));
                OnPropertyChanged(nameof(ShowPreviewCanvas));
                OnPropertyChanged(nameof(ShowModelBrowser));
                OnPropertyChanged(nameof(ShowMapBrowser));
                OnPropertyChanged(nameof(ShowMonsterWorkflow));
                OnPropertyChanged(nameof(ShowModelWorkspace));
                OnPropertyChanged(nameof(ShowDetailSections));
            }
        }
    }

    public bool IsPreviewTab => ActiveTab?.Kind == TabKind.Preview;
    public bool IsDetailTab => ActiveTab is not null && ActiveTab.Kind != TabKind.Preview;
    public bool ShowPreviewCanvas => IsPreviewTab && !IsModelsPage && !IsMapsPage && !IsMonstersPage;
    public bool ShowModelBrowser => IsModelsPage;
    public bool ShowMapBrowser => IsMapsPage;
    public bool ShowMonsterWorkflow => IsMonstersPage;
    public bool ShowModelWorkspace => IsModelsPage || (IsMonstersPage &&
        (IsPreviewTab || ActiveTab?.Kind == TabKind.RigAndBones || ActiveTab?.Kind == TabKind.Textures));
    public bool ShowDetailSections => IsDetailTab && !IsModelsPage && !IsMapsPage
        && !(IsMonstersPage && (ActiveTab?.Kind == TabKind.RigAndBones || ActiveTab?.Kind == TabKind.Textures));

    public IReadOnlyList<TabSectionViewModel> TabSections
    {
        get => _tabSections;
        private set
        {
            if (SetProperty(ref _tabSections, value))
            {
                OnPropertyChanged(nameof(HasTabSections));
            }
        }
    }

    public bool HasTabSections => TabSections.Count > 0;

    public IReadOnlyList<DetailRow> SettingsRows
    {
        get => _settingsRows;
        private set => SetProperty(ref _settingsRows, value);
    }

    public string PreferencesPath => _preferencesService.FilePath;
    public string? InitialModelContextName => _options.InitialModelContextName;

    // ----- Initialization and loading -----
    public async Task InitializeAsync()
    {
        var openClock = UiPerformance.StartClock();
        var openCold = UiPerformance.BeginCold("app|app|open");
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        if (!_location.IsAvailable)
        {
            LoadError = _location.Error ?? "No prepared workspace is selected.";
            FooterTitle = "No workspace loaded";
            FooterDetail = LoadError;
            OnPropertyChanged(nameof(AttemptedPathDisplay));
            WriteDiagnostics();
            UiPerformance.Record("App", "app", "page", "all", null, "open", UiPerformance.ElapsedMs(openClock),
                openCold, BrowserItems.Count, "unavailable", LoadError);
            return;
        }

        IsLoading = true;
        LoadingMessage = "Reading texture library, semantic index, inventory and font masks…";
        LoadError = null;
        FooterTitle = "Loading workspace…";
        FooterDetail = "Reading prepared catalogs…";
        try
        {
            _catalog = await _catalogService.LoadAsync(CancellationToken.None);
            _dependencyGroupsCache.Clear();
            _isLoaded = true;
            IsLoading = false;
            HasWorkspace = true;
            WorkspaceChipDetail = "Prepared workspace";
            WorkspaceName = Path.GetFileName(_catalog.WorkspaceRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _preferences.LastWorkspace = _catalog.WorkspaceRoot;
            QueueSavePrefs();
            UpdateNavCounts();
            UpdateSettingsView();
            UpdateFooter();

            var initialSearch = _options.InitialSearch;
            if (!string.IsNullOrWhiteSpace(initialSearch))
            {
                await ExecuteSearchCoreAsync(
                    initialSearch.Trim(),
                    _options.InitialSelectionId,
                    filter: "",
                    favoritesOnly: false,
                    sortKey: "default",
                    pushHistory: false,
                    setBusy: true,
                    initial: true);
            }
            else
            {
                var category = ChooseInitialCategory();
                await NavigateToCategoryCoreAsync(
                    category,
                    _options.InitialSelectionId,
                    searchText: "",
                    filterText: "",
                    favoritesOnly: false,
                    sortKey: SelectedSort.Key,
                    pushHistory: false,
                    initial: true);
            }

            _history.Clear();
            _historyIndex = 0;
            _history.Add(CaptureState());
            UpdateHistoryCommands();
            WriteDiagnostics();
            UiPerformance.Record("App", "app", "page", "all", null, "open", UiPerformance.ElapsedMs(openClock),
                openCold, BrowserItems.Count, "loaded", "InitializeAsync completed");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsLoading = false;
            HasWorkspace = false;
            WorkspaceChipDetail = "Unavailable";
            LoadError = "The prepared workspace could not be loaded: " + ex.Message;
            FooterTitle = "Workspace load failed";
            FooterDetail = ex.Message;
            WriteDiagnostics();
            UiPerformance.Record("App", "app", "page", "all", null, "open", UiPerformance.ElapsedMs(openClock),
                openCold, BrowserItems.Count, "failed", ex.Message);
        }
        catch (OperationCanceledException)
        {
            IsLoading = false;
        }
    }

    private async Task RetryLoadAsync()
    {
        var remembered = _catalog?.WorkspaceRoot ?? _preferences.LastWorkspace ?? _location.AttemptedPath;
        var location = WorkspaceDiscovery.Locate(_options.WorkspacePath, remembered);
        _location = location;
        UiPerformance.Configure(_options.PerfDiagnosticsPath, location.Root);
        if (location.IsAvailable && _workspaceServicesFactory is not null)
        {
            (_catalogService, _thumbnails) = _workspaceServicesFactory(location);
        }

        _initialized = false;
        _isLoaded = false;
        _catalog = null;
        _vmCache.Clear();
        LoadError = null;
        HasWorkspace = location.IsAvailable;
        OnPropertyChanged(nameof(AttemptedPathDisplay));
        await InitializeAsync();
    }

    private string ChooseInitialCategory()
    {
        if (_catalog is null)
        {
            return "monsters";
        }

        if (!string.IsNullOrWhiteSpace(_options.InitialSelectionId)
            && _catalog.RecordsById.TryGetValue(_options.InitialSelectionId, out var selected)
            && string.IsNullOrWhiteSpace(_options.InitialCategory))
        {
            var implied = CategoryForRecord(selected);
            if (!string.IsNullOrEmpty(implied) && _catalog.Categories.ContainsKey(implied))
            {
                return implied;
            }
        }

        var requested = _options.InitialCategory ?? _preferences.LastCategory ?? "monsters";
        return _catalog.Categories.ContainsKey(requested) && requested != "settings"
            ? requested
            : "monsters";
    }

    // ----- Navigation -----
    private void BuildNavGroups()
    {
        var library = new NavGroup
        {
            Title = "Library",
            Items = new List<NavNode>
            {
                Node("monsters", "Monsters", "Library", "IconPaw"),
                Node("characters", "Characters", "Library", "IconCharacter"),
                Node("equipment", "Equipment", "Library", "IconShield"),
                Node("items", "Items", "Library", "IconBag"),
                Node("maps", "Maps", "Library", "IconMap"),
                Node("skills", "Skills", "Library", "IconBolt"),
                Node("effects", "Effects", "Library", "IconSparkle")
            }
        };
        var resources = new NavGroup
        {
            Title = "Resources",
            Items = new List<NavNode>
            {
                Node("models", "Models", "Resources", "IconCube"),
                Node("animations", "Animations", "Resources", "IconPlayCircle"),
                Node("textures", "Textures", "Resources", "IconTexture"),
                Node("sprites", "Sprites", "Resources", "IconLayers"),
                Node("audio", "Audio", "Resources", "IconVolume"),
                Node("movies", "Movies", "Resources", "IconMovie"),
                Node("fonts", "Fonts", "Resources", "IconFont"),
                Node("text", "Text", "Resources", "IconText"),
                Node("scripts", "Scripts", "Resources", "IconCode"),
                Node("datatables", "Data tables", "Resources", "IconTable"),
                Node("all", "All files", "Resources", "IconFolder")
            }
        };
        var workspace = new NavGroup
        {
            Title = "Workspace",
            Items = new List<NavNode>
            {
                Node("favorites", "Favorites", "Workspace", "IconStar"),
                Node("recent", "Recent", "Workspace", "IconClock"),
                Node("settings", "Settings", "Workspace", "IconSettings")
            }
        };

        _allNavNodes.Clear();
        _allNavNodes.AddRange(library.Items);
        _allNavNodes.AddRange(resources.Items);
        _allNavNodes.AddRange(workspace.Items);
        NavGroups = new List<NavGroup> { library, resources, workspace };
    }

    private static NavNode Node(string id, string label, string group, string iconKey)
        => new() { Id = id, Label = label, Group = group, IconKey = iconKey };

    private void UpdateNavCounts()
    {
        foreach (var node in _allNavNodes)
        {
            if (node.Id == "settings")
            {
                node.CountText = "";
                continue;
            }

            if (_catalog is null)
            {
                node.CountText = IsLoading ? "…" : "";
                continue;
            }

            if (node.Id == "favorites")
            {
                node.CountText = _favoriteOrder.Count(_catalog.RecordsById.ContainsKey).ToString("N0");
            }
            else if (node.Id == "recent")
            {
                node.CountText = _recent.Count(_catalog.RecordsById.ContainsKey).ToString("N0");
            }
            else if (_catalog.Categories.TryGetValue(node.Id, out var category))
            {
                node.CountText = category.Records.Count.ToString("N0");
            }
            else
            {
                node.CountText = "0";
            }
        }
    }

    private void SetSelectedNav(string? id)
    {
        foreach (var node in _allNavNodes)
        {
            node.IsSelected = string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task SelectNavAsync(string id)
    {
        if (_catalog is null || !_isLoaded)
        {
            return;
        }

        if (string.Equals(id, "settings", StringComparison.OrdinalIgnoreCase))
        {
            await ShowSettingsAsync(pushHistory: true);
            return;
        }

        await NavigateToCategoryCoreAsync(
            id,
            targetId: null,
            searchText: "",
            filterText: "",
            favoritesOnly: false,
            sortKey: SelectedSort.Key,
            pushHistory: true,
            initial: false);
    }

    private void ClearGlobalSearch()
    {
        if (string.IsNullOrEmpty(_globalSearchText))
        {
            return;
        }

        _debounceCts?.Cancel();
        GlobalSearchText = "";
    }

    private void ShowFilesTab()
    {
        var tab = Tabs.FirstOrDefault(t => t.Kind == TabKind.Files) ?? Tabs.FirstOrDefault(t => t.Kind == TabKind.Preview);
        if (tab is not null) SelectTab(tab);
    }

    private void SetSortByKey(string key)
    {
        var sort = AllSortOptions.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase));
        if (sort is not null) SelectedSort = sort;
    }

    private async Task ShowSettingsAsync(bool pushHistory)
    {
        _queryCts?.Cancel();
        _isSearchView = false;
        _currentCategoryId = "settings";
        OnPropertyChanged(nameof(IsModelsPage));
        OnPropertyChanged(nameof(IsMapsPage));
        OnPropertyChanged(nameof(IsMonstersPage));
        OnPropertyChanged(nameof(IsModelWorkspacePage));
        OnPropertyChanged(nameof(ShowPreviewCanvas));
        OnPropertyChanged(nameof(ShowModelBrowser));
        OnPropertyChanged(nameof(ShowMapBrowser));
        OnPropertyChanged(nameof(ShowMonsterWorkflow));
        OnPropertyChanged(nameof(ShowModelWorkspace));
        OnPropertyChanged(nameof(ShowDetailSections));
        _suppressQueries = true;
        GlobalSearchText = "";
        BrowserFilterText = "";
        FavoritesOnly = false;
        _suppressQueries = false;
        SetSelectedNav("settings");
        IsSettingsView = true;
        IsBrowserBusy = false;
        BrowserItems = Array.Empty<AssetItemViewModel>();
        BrowserEmptyMessage = "Preferences apply to the whole workspace.";
        Title = "Settings";
        Subtitle = "Preferences and workspace status.";
        CountLabel = "";
        SelectedAssets = Array.Empty<AssetItemViewModel>();
        SelectedAsset = null;
        Tabs = Array.Empty<TabViewModel>();
        ActiveTab = null;
        TabSections = Array.Empty<TabSectionViewModel>();
        PreviewBitmap = null;
        PreviewState = PreviewLoadState.None;
        PreviewUnavailableMessage = "";
        PreviewBadge = "";
        PreviewNote = "";
        UpdateSettingsView();
        OnPropertyChanged(nameof(ShowBrowserControls));
        OnPropertyChanged(nameof(IsBrowserEmpty));
        OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
        if (pushHistory)
        {
            PushHistory();
        }

        await Task.CompletedTask;
    }

    private async Task NavigateToCategoryCoreAsync(
        string categoryId,
        string? targetId,
        string searchText,
        string filterText,
        bool favoritesOnly,
        string sortKey,
        bool pushHistory,
        bool initial)
    {
        var listClock = UiPerformance.StartClock();
        var listCold = UiPerformance.BeginCold("page|" + categoryId + "|list");
        if (_catalog is null || !_catalog.Categories.ContainsKey(categoryId) || categoryId == "settings")
        {
            return;
        }

        _queryCts?.Cancel();
        var cts = new CancellationTokenSource();
        _queryCts = cts;

        _isSearchView = false;
        _currentCategoryId = categoryId;
        OnPropertyChanged(nameof(IsModelsPage));
        OnPropertyChanged(nameof(IsMapsPage));
        OnPropertyChanged(nameof(IsMonstersPage));
        OnPropertyChanged(nameof(IsModelWorkspacePage));
        OnPropertyChanged(nameof(ShowPreviewCanvas));
        OnPropertyChanged(nameof(ShowModelBrowser));
        OnPropertyChanged(nameof(ShowMapBrowser));
        OnPropertyChanged(nameof(ShowMonsterWorkflow));
        OnPropertyChanged(nameof(ShowModelWorkspace));
        OnPropertyChanged(nameof(ShowDetailSections));
        _lastNonSearchCategory = categoryId;
        _currentSearchQuery = "";
        IsSettingsView = false;
        SetSelectedNav(categoryId);

        _suppressQueries = true;
        GlobalSearchText = searchText;
        BrowserFilterText = filterText;
        FavoritesOnly = favoritesOnly;
        var sort = AllSortOptions.FirstOrDefault(o => string.Equals(o.Key, sortKey, StringComparison.OrdinalIgnoreCase)) ?? AllSortOptions[0];
        _selectedSort = sort;
        OnPropertyChanged(nameof(SelectedSort));
        _suppressQueries = false;

        var category = _catalog.Categories[categoryId];
        Title = category.Title;
        Subtitle = category.Subtitle;
        IsBrowserBusy = true;
        BrowserEmptyMessage = "";
        var sourceRecords = ResolveCategoryRecords(categoryId);
        var favoritesSnapshot = new HashSet<string>(_favorites, StringComparer.OrdinalIgnoreCase);
        var filter = BrowserFilterText.Trim();
        var favoritesOnlyValue = FavoritesOnly;
        var sortKeyValue = SelectedSort.Key;

        QueryOutcome outcome;
        try
        {
            outcome = await Task.Run(
                () => BuildCategoryOutcome(sourceRecords, categoryId, filter, favoritesOnly: favoritesOnlyValue, favoritesSnapshot, sortKeyValue),
                cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        var items = outcome.Records.Select(GetOrCreateVm).ToList();
        BrowserItems = items;
        IsBrowserBusy = false;
        UiPerformance.Record(Title, categoryId, "page", categoryId, null, "list", UiPerformance.ElapsedMs(listClock),
            listCold, items.Count, items.Count == 0 ? "empty" : "ready", "Category list assigned");
        var filtering = favoritesOnlyValue || !string.IsNullOrEmpty(filter);
        CountLabel = filtering && outcome.Total != sourceRecords.Count
            ? $"{items.Count:N0} of {sourceRecords.Count:N0} resources"
            : Plural(sourceRecords.Count, "resource");
        BrowserEmptyMessage = category.EmptyMessage;
        if (items.Count == 0)
        {
            if (!string.IsNullOrEmpty(filter))
            {
                BrowserEmptyMessage = $"No resources in {category.Title} match “{filter}”.";
            }
            else if (favoritesOnlyValue)
            {
                BrowserEmptyMessage = "No favorites in this category yet. Select a resource and press Ctrl+D to add it.";
            }
        }

        AssetItemViewModel? chosen = null;
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            chosen = items.FirstOrDefault(item => string.Equals(item.Id, targetId, StringComparison.OrdinalIgnoreCase));
        }

        chosen ??= items.FirstOrDefault();
        await SelectAssetCoreAsync(chosen, addRecent: true, awaitPreview: initial, pushHistory: false);
        if (items.Count == 0)
        {
            ClearWorkspaceSelectionState(category.Title, category.EmptyMessage);
        }

        if (pushHistory)
        {
            PushHistory();
        }
    }

    private async Task ExecuteSearchCoreAsync(
        string query,
        string? targetId,
        string filter,
        bool favoritesOnly,
        string sortKey,
        bool pushHistory,
        bool setBusy,
        bool initial)
    {
        var listClock = UiPerformance.StartClock();
        var listCold = UiPerformance.BeginCold("page|search|list");
        if (_catalog is null)
        {
            return;
        }

        _queryCts?.Cancel();
        var cts = new CancellationTokenSource();
        _queryCts = cts;

        _isSearchView = true;
        _currentSearchQuery = query;
        IsSettingsView = false;
        SetSelectedNav(null);

        _suppressQueries = true;
        GlobalSearchText = query;
        BrowserFilterText = filter;
        FavoritesOnly = favoritesOnly;
        var sort = AllSortOptions.FirstOrDefault(o => string.Equals(o.Key, sortKey, StringComparison.OrdinalIgnoreCase)) ?? AllSortOptions[0];
        _selectedSort = sort;
        OnPropertyChanged(nameof(SelectedSort));
        _suppressQueries = false;

        Title = "Search results";
        Subtitle = $"“{query}” across monsters, equipment, items, textures, fonts and files.";
        IsBrowserBusy = setBusy;
        BrowserEmptyMessage = "";
        var filterValue = BrowserFilterText.Trim();
        var favoritesOnlyValue = FavoritesOnly;
        var favoritesSnapshot = new HashSet<string>(_favorites, StringComparer.OrdinalIgnoreCase);
        var searchPool = _catalog.SearchPool;

        QueryOutcome outcome;
        try
        {
            outcome = await Task.Run(
                () => BuildSearchOutcome(searchPool, query, filterValue, favoritesOnlyValue, favoritesSnapshot, sortKey),
                cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        _searchTotal = outcome.Total;
        var items = outcome.Records.Select(GetOrCreateVm).ToList();
        BrowserItems = items;
        IsBrowserBusy = false;
        UiPerformance.Record("Search", "search", "page", "file", null, "list", UiPerformance.ElapsedMs(listClock),
            listCold, items.Count, items.Count == 0 ? "empty" : "ready", "Search list assigned");
        CountLabel = outcome.Total > items.Count
            ? $"Showing {items.Count:N0} of {outcome.Total:N0} matches"
            : Plural(outcome.Total, "match", "matches");
        if (items.Count == 0)
        {
            BrowserEmptyMessage = $"No resources match “{query}”."
                + (favoritesOnlyValue ? " The favorites filter is on." : "")
                + (!string.IsNullOrEmpty(filterValue) ? $" The browser filter “{filterValue}” is also active." : "");
        }

        AssetItemViewModel? chosen = null;
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            chosen = items.FirstOrDefault(item => string.Equals(item.Id, targetId, StringComparison.OrdinalIgnoreCase));
        }

        chosen ??= items.FirstOrDefault();
        await SelectAssetCoreAsync(chosen, addRecent: true, awaitPreview: initial, pushHistory: false);
        if (items.Count == 0)
        {
            ClearWorkspaceSelectionState("Search results", BrowserEmptyMessage);
        }

        if (pushHistory)
        {
            PushHistory();
        }
    }

    private async void QueueGlobalSearch(string text)
    {
        try
        {
            _debounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;
            await Task.Delay(150, cts.Token);
            if (cts.IsCancellationRequested || !_isLoaded || _catalog is null)
            {
                return;
            }

            var query = text.Trim();
            if (query.Length == 0)
            {
                var fallback = _lastNonSearchCategory;
                if (!_catalog.Categories.ContainsKey(fallback) || fallback == "settings")
                {
                    fallback = "monsters";
                }

                await NavigateToCategoryCoreAsync(
                    fallback,
                    targetId: SelectedAsset?.Id,
                    searchText: "",
                    filterText: BrowserFilterText,
                    favoritesOnly: FavoritesOnly,
                    sortKey: SelectedSort.Key,
                    pushHistory: false,
                    initial: false);
            }
            else
            {
                await ExecuteSearchCoreAsync(
                    query,
                    targetId: SelectedAsset?.Id,
                    filter: BrowserFilterText,
                    favoritesOnly: FavoritesOnly,
                    sortKey: "default",
                    pushHistory: true,
                    setBusy: true,
                    initial: false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async void QueueFilterRefresh()
    {
        try
        {
            _filterDebounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _filterDebounceCts = cts;
            await Task.Delay(120, cts.Token);
            if (cts.IsCancellationRequested || !_isLoaded || _catalog is null || IsSettingsView)
            {
                return;
            }

            await RefreshCurrentViewAsync(preserveSelection: true, pushHistory: false, setBusy: true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RefreshCurrentViewAsync(bool preserveSelection, bool pushHistory, bool setBusy)
    {
        if (_catalog is null || IsSettingsView)
        {
            return;
        }

        var target = preserveSelection ? SelectedAsset?.Id : null;
        if (_isSearchView)
        {
            await ExecuteSearchCoreAsync(
                _currentSearchQuery,
                target,
                BrowserFilterText,
                FavoritesOnly,
                SelectedSort.Key,
                pushHistory,
                setBusy,
                initial: false);
        }
        else
        {
            await NavigateToCategoryCoreAsync(
                _currentCategoryId,
                target,
                searchText: "",
                filterText: BrowserFilterText,
                favoritesOnly: FavoritesOnly,
                sortKey: SelectedSort.Key,
                pushHistory: pushHistory,
                initial: false);
        }
    }

    private List<ResourceRecord> ResolveCategoryRecords(string categoryId)
    {
        if (_catalog is null)
        {
            return new List<ResourceRecord>();
        }

        if (categoryId == "favorites")
        {
            return _favoriteOrder
                .Select(id => _catalog.RecordsById.GetValueOrDefault(id))
                .Where(record => record is not null)
                .Cast<ResourceRecord>()
                .ToList();
        }

        if (categoryId == "recent")
        {
            return _recent
                .Select(id => _catalog.RecordsById.GetValueOrDefault(id))
                .Where(record => record is not null)
                .Cast<ResourceRecord>()
                .ToList();
        }

        return _catalog.Categories.TryGetValue(categoryId, out var category)
            ? category.Records
            : new List<ResourceRecord>();
    }

    private static QueryOutcome BuildCategoryOutcome(
        List<ResourceRecord> sourceRecords,
        string categoryId,
        string filter,
        bool favoritesOnly,
        HashSet<string> favorites,
        string sortKey)
    {
        IEnumerable<ResourceRecord> query = sourceRecords;
        if (favoritesOnly)
        {
            query = query.Where(r => favorites.Contains(r.Id));
        }

        if (!string.IsNullOrEmpty(filter))
        {
            query = query.Where(r => r.Matches(filter));
        }

        var filtered = query.ToList();
        var total = filtered.Count;
        var defaultOrder = sortKey == "default";
        if (defaultOrder)
        {
            if (categoryId is not ("favorites" or "recent"))
            {
                filtered = filtered
                    .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.Id, StringComparer.Ordinal)
                    .ToList();
            }
        }
        else
        {
            filtered = SortRecords(filtered, sortKey);
        }

        return new QueryOutcome(filtered, total);
    }

    private static QueryOutcome BuildSearchOutcome(
        List<ResourceRecord> searchPool,
        string searchQuery,
        string filter,
        bool favoritesOnly,
        HashSet<string> favorites,
        string sortKey)
    {
        IEnumerable<ResourceRecord> query = searchPool.Where(r => r.Matches(searchQuery));
        if (favoritesOnly)
        {
            query = query.Where(r => favorites.Contains(r.Id));
        }

        if (!string.IsNullOrEmpty(filter))
        {
            query = query.Where(r => r.Matches(filter));
        }

        var matched = query.ToList();
        var total = matched.Count;
        List<ResourceRecord> ordered = sortKey == "default"
            ? matched
                .OrderBy(r => Relevance(r, searchQuery))
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Id, StringComparer.Ordinal)
                .ToList()
            : SortRecords(matched, sortKey);

        const int displayLimit = 20000;
        return new QueryOutcome(ordered.Take(displayLimit).ToList(), total);
    }

    private static int Relevance(ResourceRecord record, string query)
    {
        if (string.Equals(record.Name, query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (record.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (record.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        if (record.Id.Contains(query, StringComparison.OrdinalIgnoreCase)) return 3;
        if (!string.IsNullOrEmpty(record.Source) && record.Source.Contains(query, StringComparison.OrdinalIgnoreCase)) return 4;
        return 5;
    }

    private static List<ResourceRecord> SortRecords(List<ResourceRecord> records, string sortKey)
    {
        return sortKey switch
        {
            "name_desc" => records.OrderByDescending(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id, StringComparer.Ordinal).ToList(),
            "category" => records.OrderBy(r => r.CategoryLabel, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id, StringComparer.Ordinal).ToList(),
            "size_desc" => records.OrderByDescending(r => r.ByteSize ?? (long)(r.Width ?? 0) * (r.Height ?? 0)).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => records.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id, StringComparer.Ordinal).ToList()
        };
    }

    private AssetItemViewModel GetOrCreateVm(ResourceRecord record)
    {
        if (_vmCache.TryGetValue(record, out var existing))
        {
            return existing;
        }

        var vm = new AssetItemViewModel(record, _thumbnails)
        {
            IsFavorite = _favorites.Contains(record.Id)
        };
        _vmCache[record] = vm;
        return vm;
    }

    private void ClearWorkspaceSelectionState(string emptyTitle, string emptyMessage)
    {
        SelectedAsset = null;
        Tabs = Array.Empty<TabViewModel>();
        ActiveTab = null;
        TabSections = Array.Empty<TabSectionViewModel>();
        PreviewBitmap = null;
        PreviewState = PreviewLoadState.Unavailable;
        PreviewUnavailableMessage = "";
        PreviewBadge = "";
        PreviewNote = "";
        BrowserEmptyMessage = emptyMessage;
        _ = emptyTitle;
        OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
    }

    // ----- Selection and preview -----
    public async Task UpdateSelectionAsync(AssetItemViewModel? primary, IReadOnlyList<AssetItemViewModel> selected)
    {
        var distinct = selected.Where(item => item is not null).Distinct().ToList();
        SelectedAssets = distinct;
        if (primary is null && distinct.Count > 0)
        {
            primary = distinct[^1];
        }

        if (!ReferenceEquals(primary, SelectedAsset))
        {
            await SelectAssetCoreAsync(primary, addRecent: true, awaitPreview: false, pushHistory: true);
        }
        else
        {
            OnPropertyChanged(nameof(MultiSelectionLabel));
        }
    }

    private async Task SelectAssetCoreAsync(AssetItemViewModel? asset, bool addRecent, bool awaitPreview, bool pushHistory)
    {
        var selectClock = UiPerformance.StartClock();
        var selectCold = UiPerformance.BeginCold("item|" + (asset?.Id ?? "none") + "|select");
        if (!ReferenceEquals(_selectedAsset, asset))
        {
            _previewCts?.Cancel();
        }

        SelectedAsset = asset;
        if (asset is null)
        {
            Tabs = Array.Empty<TabViewModel>();
            ActiveTab = null;
            TabSections = Array.Empty<TabSectionViewModel>();
            ClearPreview();
            OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
            OnPropertyChanged(nameof(HasSelectedAsset));
            return;
        }

        var record = asset.Record;
        if (addRecent)
        {
            TouchRecent(record.Id);
        }

        if (SelectedAssets.Count == 0 || (SelectedAssets.Count == 1 && ReferenceEquals(SelectedAssets[0], asset)))
        {
            SelectedAssets = new[] { asset };
        }

        UpdateTabs(record);
        UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "item", record.Type.ToString().ToLowerInvariant(),
            record.Extension, "select", UiPerformance.ElapsedMs(selectClock), selectCold, BrowserItems.Count,
            "selected", record.Name);
        var previewTask = LoadPreviewAsync(asset);
        if (awaitPreview)
        {
            await previewTask;
        }

        OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
        OnPropertyChanged(nameof(FavoriteGlyph));
        if (pushHistory)
        {
            PushHistory();
        }
    }

    private void SelectedAssetOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssetItemViewModel.IsFavorite))
        {
            OnPropertyChanged(nameof(FavoriteGlyph));
        }
        else if (e.PropertyName == nameof(AssetItemViewModel.Thumbnail))
        {
            OnPropertyChanged(nameof(SelectedAssetThumbnail));
        }
    }

    private void TouchRecent(string id)
    {
        _recent.RemoveAll(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase));
        _recent.Insert(0, id);
        if (_recent.Count > 32)
        {
            _recent.RemoveRange(32, _recent.Count - 32);
        }

        _preferences.RecentIds = new List<string>(_recent);
        UpdateNavCounts();
        QueueSavePrefs();
    }

    private async Task LoadPreviewAsync(AssetItemViewModel? asset)
    {
        var previewClock = UiPerformance.StartClock();
        var previewCold = UiPerformance.BeginCold("preview|" + (asset?.Id ?? "none") + "|preview");
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var cts = _previewCts;

        PreviewBitmap = null;
        PreviewUnavailableMessage = "";
        PreviewBadge = "";
        PreviewNote = "";

        if (asset is null)
        {
            PreviewState = PreviewLoadState.None;
            UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "preview", "file", null,
                "preview", UiPerformance.ElapsedMs(previewClock), previewCold, 0, "unavailable", "No selected item");
            return;
        }

        var record = asset.Record;
        PreviewBadge = BuildPreviewBadge(record);
        PreviewNote = record.PreviewNote ?? "";
        var previewPath = record.PreviewPath ?? record.ThumbnailPath;
        if (string.IsNullOrWhiteSpace(previewPath))
        {
            PreviewState = PreviewLoadState.Unavailable;
            PreviewUnavailableMessage = record.UnavailableMessage ?? "No preview is connected for this resource yet.";
            UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "preview", record.Type.ToString().ToLowerInvariant(),
                record.Extension, "preview", UiPerformance.ElapsedMs(previewClock), previewCold, 1, "unavailable", PreviewUnavailableMessage);
            return;
        }

        PreviewState = PreviewLoadState.Loading;
        try
        {
            ImageLoadResult result;
            if (record.IsComposedPreview && record.RelatedTextures.Count > 1)
            {
                result = await _thumbnails.LoadComposedPreviewAsync(record.RelatedTextures, cts.Token);
                if (cts.IsCancellationRequested) return;
                if (result.Image is null) result = await _thumbnails.LoadPreviewAsync(previewPath, cts.Token);
            }
            else
            {
                result = await _thumbnails.LoadPreviewAsync(previewPath, cts.Token);
            }
            if (cts.IsCancellationRequested)
            {
                return;
            }

            if (result.Image is not null)
            {
                PreviewBitmap = result.Image;
                PreviewState = PreviewLoadState.Ready;
            }
            else
            {
                PreviewState = result.Status == ImageLoadStatus.Failed ? PreviewLoadState.Failed : PreviewLoadState.Unavailable;
                PreviewUnavailableMessage = result.Status == ImageLoadStatus.Failed
                    ? "The preview image could not be decoded: " + (result.Message ?? "unknown error")
                    : (record.UnavailableMessage ?? "The cached preview image is not present in this workspace.");
            }
            UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "preview", record.Type.ToString().ToLowerInvariant(),
                record.Extension, "preview", UiPerformance.ElapsedMs(previewClock), previewCold, 1,
                PreviewState.ToString().ToLowerInvariant(), PreviewUnavailableMessage);
        }
        catch (OperationCanceledException)
        {
            UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "preview", record.Type.ToString().ToLowerInvariant(),
                record.Extension, "preview", UiPerformance.ElapsedMs(previewClock), previewCold, 1, "cancelled", "Preview load cancelled");
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested)
            {
                PreviewState = PreviewLoadState.Failed;
                PreviewUnavailableMessage = "The preview image could not be loaded: " + ex.Message;
                UiPerformance.Record(Title, _isSearchView ? "search" : _currentCategoryId, "preview", record.Type.ToString().ToLowerInvariant(),
                    record.Extension, "preview", UiPerformance.ElapsedMs(previewClock), previewCold, 1, "failed", ex.Message);
            }
        }
    }

    private void ClearPreview()
    {
        _previewCts?.Cancel();
        PreviewBitmap = null;
        PreviewState = PreviewLoadState.None;
        PreviewUnavailableMessage = "";
        PreviewBadge = "";
        PreviewNote = "";
    }

    private static string BuildPreviewBadge(ResourceRecord record)
    {
        var dimensions = record.DimensionsLabel;
        return record.Type switch
        {
            ResourceType.Monster => "MONSTER · " + (string.IsNullOrEmpty(dimensions) ? "CACHED TEXTURE" : $"{dimensions} CACHED TEXTURE"),
            ResourceType.Equipment => record.IsComposedPreview ? "EQUIPMENT · " + (string.IsNullOrEmpty(dimensions) ? "CACHED ICON" : $"{dimensions} CACHED ICON") : "EQUIPMENT · CACHED ICON PART",
            ResourceType.Item => record.IsComposedPreview ? "ITEM · " + (string.IsNullOrEmpty(dimensions) ? "CACHED ICON" : $"{dimensions} CACHED ICON") : "ITEM · CACHED ICON PART",
            ResourceType.Texture => "TEXTURE" + (string.IsNullOrEmpty(dimensions) ? "" : $" · {dimensions}"),
            ResourceType.Font => "FONT GLYPH" + (string.IsNullOrEmpty(dimensions) ? "" : $" · {dimensions} MASK"),
            ResourceType.Map => "MAP",
            _ => (record.TypeLabel ?? "FILE").ToUpperInvariant()
        };
    }

    // ----- Tabs -----
    private void UpdateTabs(ResourceRecord record)
    {
        TabKind[] kinds = record.Type switch
        {
            ResourceType.Monster => new[] { TabKind.Preview, TabKind.RigAndBones, TabKind.Textures, TabKind.Statistics, TabKind.Files },
            ResourceType.Equipment => new[] { TabKind.Preview, TabKind.Recipes, TabKind.Availability, TabKind.Variants, TabKind.Textures, TabKind.Statistics, TabKind.Files },
            ResourceType.Item => new[] { TabKind.Preview, TabKind.Recipes, TabKind.Availability, TabKind.Textures, TabKind.Statistics, TabKind.Files },
            ResourceType.Map => new[] { TabKind.Preview, TabKind.Files },
            ResourceType.Texture => new[] { TabKind.Preview, TabKind.Palette, TabKind.References, TabKind.Files },
            ResourceType.Font => new[] { TabKind.Preview, TabKind.Statistics, TabKind.Files },
            _ => new[] { TabKind.Preview, TabKind.Files }
        };

        var activeKind = _activeTab?.Kind ?? TabKind.Preview;
        if (!_initialTabApplied && !string.IsNullOrWhiteSpace(_options.InitialTab))
        {
            _initialTabApplied = true;
            if (Enum.TryParse<TabKind>(_options.InitialTab, true, out var requestedTab) && kinds.Contains(requestedTab))
            {
                activeKind = requestedTab;
            }
        }
        if (!kinds.Contains(activeKind))
        {
            activeKind = TabKind.Preview;
        }

        var tabs = kinds.Select(kind => new TabViewModel
        {
            Kind = kind,
            Label = TabLabel(kind),
            IsActive = kind == activeKind
        }).ToList();

        _tabs = tabs;
        OnPropertyChanged(nameof(Tabs));
        _activeTab = tabs.FirstOrDefault(tab => tab.IsActive) ?? tabs[0];
        OnPropertyChanged(nameof(ActiveTab));
        OnPropertyChanged(nameof(IsPreviewTab));
        OnPropertyChanged(nameof(IsDetailTab));
        OnPropertyChanged(nameof(ShowPreviewCanvas));
        OnPropertyChanged(nameof(ShowDetailSections));
        BuildTabSections();
    }

    private static string TabLabel(TabKind kind)
    {
        return kind switch
        {
            TabKind.Preview => "Preview",
            TabKind.RigAndBones => "Rig & Bones",
            TabKind.Textures => "Textures",
            TabKind.Statistics => "Statistics",
            TabKind.Files => "Files",
            TabKind.Variants => "Variants",
            TabKind.Palette => "Palette",
            TabKind.References => "References",
            TabKind.Recipes => "Recipes",
            TabKind.Availability => "Availability",
            _ => kind.ToString()
        };
    }

    private void SelectTab(TabViewModel tab)
    {
        var tabClock = UiPerformance.StartClock();
        var tabCold = UiPerformance.BeginCold("tab|" + tab.Kind + "|open");
        foreach (var item in Tabs)
        {
            item.IsActive = ReferenceEquals(item, tab);
        }

        ActiveTab = tab;
        _activeTab = tab;
        if (tab.Kind == TabKind.Files && SelectedAsset is { } selectedAsset)
        {
            var generation = Interlocked.Increment(ref _tabBuildGeneration);
            TabSections = Array.Empty<TabSectionViewModel>();
            _ = BuildFilesTabSectionsAsync(selectedAsset, tab, generation, tabClock, tabCold);
            return;
        }

        Interlocked.Increment(ref _tabBuildGeneration);
        BuildTabSections();
        var rows = TabSections.Sum(section => section.Rows.Count);
        UiPerformance.Record(Title, "tab:" + tab.Kind.ToString().ToLowerInvariant(), "tab", SelectedAsset?.Record.Type.ToString().ToLowerInvariant(),
            SelectedAsset?.Record.Extension, "open", UiPerformance.ElapsedMs(tabClock), tabCold, rows,
            "opened", tab.Label);
    }

    private async Task BuildFilesTabSectionsAsync(AssetItemViewModel selectedAsset, TabViewModel tab, long generation,
        Stopwatch? tabClock, bool tabCold)
    {
        try
        {
            var sections = await Task.Run(() => CreateTabSections(selectedAsset.Record, TabKind.Files));
            if (generation != Volatile.Read(ref _tabBuildGeneration)
                || !ReferenceEquals(SelectedAsset, selectedAsset)
                || !ReferenceEquals(ActiveTab, tab))
                return;

            TabSections = sections;
            var rows = sections.Sum(section => section.Rows.Count);
            UiPerformance.Record(Title, "tab:files", "tab", selectedAsset.Record.Type.ToString().ToLowerInvariant(),
                selectedAsset.Record.Extension, "open", UiPerformance.ElapsedMs(tabClock), tabCold, rows,
                "opened", tab.Label);
        }
        catch (Exception error)
        {
            if (generation != Volatile.Read(ref _tabBuildGeneration)
                || !ReferenceEquals(SelectedAsset, selectedAsset)
                || !ReferenceEquals(ActiveTab, tab))
                return;
            TabSections = new[]
            {
                new TabSectionViewModel
                {
                    Title = "Files",
                    EmptyMessage = "The file details could not be loaded: " + error.GetBaseException().Message
                }
            };
            UiPerformance.Record(Title, "tab:files", "tab", selectedAsset.Record.Type.ToString().ToLowerInvariant(),
                selectedAsset.Record.Extension, "open", UiPerformance.ElapsedMs(tabClock), tabCold, 0,
                "failed", error.GetBaseException().Message);
        }
    }

    private void BuildTabSections()
    {
        if (SelectedAsset is null || ActiveTab is null || ActiveTab.Kind == TabKind.Preview)
        {
            TabSections = Array.Empty<TabSectionViewModel>();
            return;
        }

        TabSections = CreateTabSections(SelectedAsset.Record, ActiveTab.Kind);
    }

    private List<TabSectionViewModel> CreateTabSections(ResourceRecord record, TabKind kind)
    {
        var sections = new List<TabSectionViewModel>();
        switch (kind)
        {
            case TabKind.RigAndBones:
                BuildAnimationsSection(record, sections);
                break;
            case TabKind.Variants:
                BuildVariantsSections(record, sections);
                break;
            case TabKind.Recipes:
                BuildRecipesSections(record, sections);
                break;
            case TabKind.Availability:
                BuildAvailabilitySections(record, sections);
                break;
            case TabKind.Textures:
                BuildTexturesSections(record, sections);
                break;
            case TabKind.Statistics:
                var statisticsRows = record.Statistics.ToList();
                AddRelationshipDetails(record, statisticsRows, "drop", "Drop relationship");
                AddRelationshipDetails(record, statisticsRows, "icon", "Icon relationship");
                AddRelationshipDetails(record, statisticsRows, "equipment", "Equipment relationship");
                sections.Add(new TabSectionViewModel
                {
                    Title = "Statistics",
                    Subtitle = "Verified facts from the semantic index, grouped by resource detail.",
                    Rows = statisticsRows,
                    StatisticGroups = record.StatisticsGroups.ToList(),
                    EmptyMessage = "No statistics are recorded for this resource."
                });
                break;
            case TabKind.Palette:
                BuildPaletteSection(record, sections);
                break;
            case TabKind.References:
                BuildReferencesSections(record, sections);
                break;
            case TabKind.Files:
                BuildFilesSections(record, sections);
                break;
        }

        return sections;
    }

    private void BuildAnimationsSection(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var animationRelations = record.Relations
            .Where(r => r.Role.Contains("animation", StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.Role + "|" + RelationshipTargetKey(r), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        var rows = animationRelations.Take(120)
            .Select(r => new DetailRow(PrettifyRole(r.Role), r.RelativePath + ConfidenceSuffix(r.Confidence)))
            .ToList();
        if (animationRelations.Count > 120)
        {
            rows.Add(new DetailRow("More", $"{animationRelations.Count - 120} more animation relationships are recorded in the semantic index."));
        }

        sections.Add(new TabSectionViewModel
        {
            Title = "Animation resources",
            Subtitle = "Animation clips recorded by the semantic index. Playback controls arrive with the shared animation state contract.",
            Rows = rows,
            EmptyMessage = "No animation resources are recorded for this entity."
        });
    }

    private static void AddRelationshipDetails(ResourceRecord record, List<DetailRow> rows, string role, string label)
    {
        rows.AddRange(GetRelationshipRows(record, role, label));
    }

    private static List<DetailRow> GetRelationshipRows(ResourceRecord record, string role, string label)
    {
        var relationships = record.Relations
            .Where(r => r.Role.Equals(role, StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.Role + "|" + RelationshipTargetKey(r), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First());
        var rows = new List<DetailRow>();
        foreach (var relation in relationships)
        {
            var target = string.IsNullOrWhiteSpace(relation.TargetEntityId)
                ? relation.RelativePath
                : relation.TargetEntityId;
            if (string.IsNullOrWhiteSpace(target)) continue;
            rows.Add(new DetailRow(label + ConfidenceSuffix(relation.Confidence), target));
        }
        return rows;
    }

    private static string ConfidenceSuffix(string? confidence)
        => string.IsNullOrWhiteSpace(confidence) ? "" : $" [{confidence}]";

    private static string RelationshipTargetKey(ResourceRelation relation)
        => !string.IsNullOrWhiteSpace(relation.ResourceId)
            ? relation.ResourceId
            : !string.IsNullOrWhiteSpace(relation.TargetEntityId)
                ? relation.TargetEntityId
                : relation.RelativePath;

    private static void BuildRecipesSections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var recipes = record.RecipesMade.Concat(record.RecipesUsed)
            .DistinctBy(recipe => recipe.Number)
            .OrderBy(recipe => recipe.Number)
            .ToList();
        if (recipes.Count == 0)
        {
            sections.Add(new TabSectionViewModel
            {
                Title = "Recipes",
                Subtitle = "Verified alchemy results and ingredient links from the item research index.",
                EmptyMessage = "No recipe link is recorded for this item."
            });
            return;
        }

        foreach (var recipe in recipes)
        {
            var rows = recipe.Ingredients
                .Select(ingredient => new DetailRow(
                    $"Ingredient · {ingredient.Name}",
                    $"ID {ingredient.ItemId} · quantity {ingredient.Quantity} · Verified"))
                .ToList();
            rows.Add(new DetailRow("Result", $"{recipe.ResultName} · ID {recipe.ResultItemId} · Verified"));
            rows.Add(new DetailRow("Success", recipe.SuccessDisplay + " · Verified"));
            sections.Add(new TabSectionViewModel
            {
                Title = $"Recipe #{recipe.Number}",
                Subtitle = record.RecipesMade.Any(itemRecipe => itemRecipe.Number == recipe.Number)
                    ? "Makes this item. Ingredient and result fields are Verified."
                    : "Uses this item as an ingredient. Ingredient and result fields are Verified.",
                Rows = rows
            });
        }
    }

    private static void BuildAvailabilitySections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var bookRows = record.RecipeBookPlacements
            .DistinctBy(book => (book.Book, book.RecipeNumber, book.File, book.Map, book.CaseNumber))
            .OrderBy(book => book.Book)
            .ThenBy(book => book.RecipeNumber)
            .Select(book => new DetailRow(
                $"Book #{book.Book} · Recipe #{book.RecipeNumber}",
                $"file {book.File} · map {book.Map} · case {book.CaseNumber} · Verified placement"))
            .ToList();
        sections.Add(new TabSectionViewModel
        {
            Title = "Recipe book placements",
            Subtitle = "The numeric index records book-to-recipe placement; book titles and physical locations are not inferred.",
            Rows = bookRows,
            EmptyMessage = "No recipe book placement is recorded for this item's recipes."
        });

        var shopRows = record.ShopPlacements
            .OrderBy(shop => shop.ShopNumber)
            .ThenBy(shop => shop.Slot)
            .Select(shop => new DetailRow(
                $"Shop #{shop.ShopNumber} · slot {shop.Slot}",
                $"rate {shop.Rate} · kind {shop.Kind} · Verified slot; location Unknown"))
            .ToList();
        sections.Add(new TabSectionViewModel
        {
            Title = "Shop slots",
            Subtitle = "Verified shop item slots. A shop number is not a proved map location.",
            Rows = shopRows,
            EmptyMessage = "No shop slot is recorded for this item."
        });
    }

    private void BuildVariantsSections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var rows = new List<DetailRow>();
        if (!string.IsNullOrWhiteSpace(record.SharedModelGroup))
        {
            rows.Add(new DetailRow("Shared model group", record.SharedModelGroup));
        }

        var modelRelations = record.Relations
            .Where(r => r.Role.Contains("model", StringComparison.OrdinalIgnoreCase)
                || r.Role.Contains("texture", StringComparison.OrdinalIgnoreCase)
                || r.Role.Contains("visual", StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.Role + "|" + r.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        rows.AddRange(modelRelations.Take(60).Select(r => new DetailRow(PrettifyRole(r.Role), r.RelativePath)));
        if (modelRelations.Count > 60)
        {
            rows.Add(new DetailRow("More", $"{modelRelations.Count - 60} more model or texture links are recorded."));
        }

        sections.Add(new TabSectionViewModel
        {
            Title = "Model and texture variants",
            Subtitle = "Variant links from the semantic index. 3D comparison awaits the GPU viewport contract.",
            Rows = rows,
            EmptyMessage = "No model variant links are recorded for this equipment item."
        });
    }

    private void BuildTexturesSections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var related = record.RelatedTextures.Select(GetOrCreateVm).ToList();
        sections.Add(new TabSectionViewModel
        {
            Title = "Mapped cached textures",
            Subtitle = record.Type == ResourceType.Texture
                ? "Cached textures related to this resource."
                : "Texture parts mapped from the existing thumbnail cache. Select one to open it in the texture category.",
            Related = related,
            EmptyMessage = "No cached texture parts are mapped to this resource yet."
        });

        var iconRows = GetRelationshipRows(record, "icon", "Icon resource");
        if (iconRows.Count > 0)
        {
            sections.Add(new TabSectionViewModel
            {
                Title = "Icon resource links",
                Subtitle = "Resource links recorded by the semantic index, with their recorded confidence.",
                Rows = iconRows
            });
        }
    }

    private void BuildPaletteSection(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var rows = new List<DetailRow>();
        AddIf(rows, "Palette", record.Palette);
        AddIf(rows, "Palette source", record.PaletteSource);
        AddIf(rows, "Layout", record.Layout);
        AddIf(rows, "Kind", record.AssetKind);
        AddIf(rows, "Language", record.Language);
        AddIf(rows, "Classification confidence", record.ClassificationConfidence);
        AddIf(rows, "Dimensions", record.DimensionsLabel);
        AddIf(rows, "Original ID", record.OriginalId);
        sections.Add(new TabSectionViewModel
        {
            Title = "Palette and layout",
            Subtitle = "Fields exported by the existing texture library.",
            Rows = rows,
            EmptyMessage = "No palette metadata is recorded for this texture."
        });
    }

    private void BuildReferencesSections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        var related = new List<AssetItemViewModel>();
        if (_catalog is not null && _catalog.ReferencesByRecordId.TryGetValue(record.Id, out var references))
        {
            related.AddRange(references.Select(GetOrCreateVm));
        }

        sections.Add(new TabSectionViewModel
        {
            Title = "Semantic references",
            Subtitle = "Entities that map to this cached texture in the current workspace.",
            Related = related,
            EmptyMessage = "No semantic entity references this texture in the current workspace."
        });

        var classification = new List<DetailRow>();
        AddIf(classification, "Library category", record.RawCategory);
        AddIf(classification, "Subcategory", record.Subcategory);
        AddIf(classification, "Tags", record.Tags);
        AddIf(classification, "Source", record.Source);
        sections.Add(new TabSectionViewModel
        {
            Title = "Classification",
            Rows = classification
        });
    }

    private void BuildFilesSections(ResourceRecord record, List<TabSectionViewModel> sections)
    {
        if (record.Type == ResourceType.Font)
        {
            var fontRows = new List<DetailRow>();
            AddIf(fontRows, "Resource identifier", record.Id);
            AddIf(fontRows, "Original identifier", record.OriginalId);
            AddIf(fontRows, "Manifest", record.Source);
            AddIf(fontRows, "Mask image", record.PreviewPath);
            AddIf(fontRows, "Status", record.Status);
            AddIf(fontRows, "Tags", record.Tags);
            sections.Add(new TabSectionViewModel { Title = "Identity and files", Rows = fontRows });
            return;
        }

        if (record.Type == ResourceType.Texture)
        {
            var rows = new List<DetailRow>();
            AddIf(rows, "Resource identifier", record.Id);
            AddIf(rows, "Original identifier", record.OriginalId);
            AddIf(rows, "Library image", record.PreviewPath);
            AddIf(rows, "Cached thumbnail", record.ThumbnailPath);
            AddIf(rows, "Source", record.Source);
            AddIf(rows, "Source path", record.SourcePath);
            AddIf(rows, "Layout", record.Layout);
            AddIf(rows, "Pixel hash", record.PixelHash);
            AddIf(rows, "Source SHA-256", record.SourceSha256);
            if (record.OccurrenceCount > 0)
            {
                rows.Add(new DetailRow("Occurrences", record.OccurrenceCount.ToString("N0")));
            }

            AddIf(rows, "Replacement readiness", record.ReplacementReadiness);
            AddIf(rows, "Tags", record.Tags);
            sections.Add(new TabSectionViewModel
            {
                Title = "Files and provenance",
                Subtitle = "Paths are relative to the prepared workspace.",
                Rows = rows
            });
            return;
        }

        if (record.Type is ResourceType.Monster or ResourceType.Equipment or ResourceType.Item)
        {
            var identity = new List<DetailRow>();
            AddIf(identity, "Resource identifier", record.Id);
            AddIf(identity, "Entity type", record.EntityType);
            AddIf(identity, "Shared model group", record.SharedModelGroup);
            AddIf(identity, "Display category", record.DisplayCategory);
            AddIf(identity, "Source", record.Source);
            sections.Add(new TabSectionViewModel { Title = "Identity", Rows = identity });
            var groups = BuildDependencyGroups(record);
            sections.Add(new TabSectionViewModel
            {
                Title = "Dependencies",
                Subtitle = "Verified members grouped by relationship. Size and offset appear only when the index records them; Used By links are exact.",
                Dependencies = groups,
                EmptyMessage = "No verified dependency links are recorded for this entity."
            });
            return;
        }

        var inventoryRows = new List<DetailRow>();
        AddIf(inventoryRows, "Resource identifier", record.Id);
        AddIf(inventoryRows, "Inventory ID", record.OriginalId);
        AddIf(inventoryRows, "Source", record.Source);
        AddIf(inventoryRows, "Extracted path", record.SourcePath);
        AddIf(inventoryRows, "Extension", record.Extension);
        AddIf(inventoryRows, "Status", record.Status);
        AddIf(inventoryRows, "Size", record.SizeLabel);
        AddIf(inventoryRows, "Parent archive", record.ParentId);
        AddIf(inventoryRows, "Signature", record.Signature);
        AddIf(inventoryRows, "SHA-256", record.SourceSha256);
        sections.Add(new TabSectionViewModel
        {
            Title = "Inventory record",
            Subtitle = "Values from TEXTURE_EXPORT/files.csv (universal inventory).",
            Rows = inventoryRows
        });
    }

    private List<FileDependencyGroupViewModel> BuildDependencyGroups(ResourceRecord owner)
    {
        var lazy = _dependencyGroupsCache.GetOrAdd(owner.Id,
            _ => new Lazy<List<FileDependencyGroupViewModel>>(() => BuildDependencyGroupsCore(owner),
                LazyThreadSafetyMode.ExecutionAndPublication));
        return lazy.Value;
    }

    private List<FileDependencyGroupViewModel> BuildDependencyGroupsCore(ResourceRecord owner)
    {
        var relations = owner.Relations
            .Where(relation => !string.IsNullOrWhiteSpace(relation.RelativePath)
                && string.Equals(relation.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(relation => relation.Role + "|" + relation.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (relations.Count == 0) return new List<FileDependencyGroupViewModel>();

        var grouped = relations.GroupBy(relation => DependencyGroupTitle(relation.Role))
            .OrderBy(group => DependencyGroupOrder(group.Key))
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        var result = new List<FileDependencyGroupViewModel>();
        var outerBytesByPath = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in grouped)
        {
            var rows = group.Select(relation =>
            {
                var normalized = NormalizeMemberPath(relation.RelativePath);
                var parts = normalized.Split('!', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var memberName = parts.Length == 0 ? relation.RelativePath : parts[^1];
                var container = parts.Length <= 1 ? "Workspace file" : string.Join(" → ", parts.Take(parts.Length - 1));
                var target = FindInventoryContainer(normalized);
                var physicalPath = GetPhysicalContainerPath(normalized);
                var nested = normalized.Contains('!');
                var size = nested
                    ? target?.ByteSize is { } containerBytes ? $"member size not indexed · container {FormatBytes(containerBytes)}" : "member size not indexed"
                    : target?.ByteSize is { } bytes ? FormatBytes(bytes) : "not indexed";
                var storedSize = nested ? "unavailable" : size;
                var decodedSize = nested ? "unavailable" : size;
                var compression = nested ? "unavailable" : "not nested";
                var decodeStatus = nested ? "unavailable" : "top-level file";
                if (nested && physicalPath is not null)
                {
#if WINDOWS
                    try
                    {
                        if (!outerBytesByPath.TryGetValue(physicalPath, out var outerBytes))
                        {
                            outerBytes = File.ReadAllBytes(physicalPath);
                            outerBytesByPath.Add(physicalPath, outerBytes);
                        }
                        var memberData = DqixArchiveMemberActions.ReadContainerRelation(outerBytes, 0, physicalPath, normalized);
                        if (!string.Equals(memberData.Layout, "unavailable", StringComparison.OrdinalIgnoreCase))
                        {
                            storedSize = FormatBytes(memberData.StoredLength);
                            size = storedSize;
                            decodedSize = memberData.DecodedBytes is { } decoded ? FormatBytes(decoded.Length) : "decode unavailable";
                            var parentPath = normalized[..normalized.LastIndexOf('!')];
                            var parentData = DqixArchiveMemberActions.ReadContainerRelation(outerBytes, 0, physicalPath, parentPath);
                            compression = string.Equals(parentData.Layout, "unavailable", StringComparison.OrdinalIgnoreCase)
                                || parentData.DecodedBytes is null || parentData.StoredBytes is null
                                ? "unavailable: " + parentData.Reason
                                : !string.Equals(parentData.StoredSha256, parentData.DecodedSha256, StringComparison.OrdinalIgnoreCase)
                                    ? "yes (stored and decoded bytes differ)" : "no (stored and decoded bytes match)";
                            decodeStatus = memberData.DecodedBytes is { Length: > 0 } ? "decoded" : "decode unavailable";
                        }
                        else decodeStatus = "unavailable: " + memberData.Reason;
                    }
                    catch (Exception ex) { decodeStatus = "unavailable: " + ex.GetBaseException().Message; }
#else
                    decodeStatus = "unavailable on this target: nested container decoding is still in the Windows adapter";
#endif
                }
                var usedBy = _catalog?.VerifiedRelationOwnersByPath.TryGetValue(normalized, out var relationOwners) == true
                    ? relationOwners
                    .Select(asset => new DependencyAssetViewModel { Id = asset.Id, Name = asset.Name, Record = asset })
                    .ToList()
                    : new List<DependencyAssetViewModel>();
                return new FileDependencyRowViewModel
                {
                    Name = memberName,
                    Type = Path.GetExtension(memberName).TrimStart('.').ToUpperInvariant() is { Length: > 0 } extension ? extension : PrettifyRole(relation.Role),
                    Role = relation.Role,
                    Size = size,
                    Container = container,
                    Offset = "not recorded",
                    MemberPath = relation.RelativePath,
                    Confidence = relation.Confidence ?? "verified",
                    TargetRecord = target,
                    PhysicalContainerPath = physicalPath,
                    StoredSize = storedSize,
                    DecodedSize = decodedSize,
                    ParentCompression = compression,
                    DecodeStatus = decodeStatus,
                    UsedBy = usedBy
                };
            }).ToList();
            if (rows.Count > 0) result.Add(new FileDependencyGroupViewModel { Title = group.Key, Rows = rows });
        }
        return result;
    }

    private ResourceRecord? FindInventoryContainer(string normalizedMemberPath)
    {
        var outer = normalizedMemberPath.Split('!', 2)[0];
        return _catalog?.InventoryRecordsByPath.TryGetValue(outer, out var record) == true ? record : null;
    }

    private string? GetPhysicalContainerPath(string normalizedMemberPath)
    {
        var root = _catalog?.WorkspaceRoot;
        if (string.IsNullOrWhiteSpace(root)) return null;
        var outer = normalizedMemberPath.Split('!', 2)[0].Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(root, outer));
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
    }

    private static string NormalizeMemberPath(string path) => (path ?? "").Replace('\\', '/').TrimStart('/');

    private static string FormatBytes(long bytes) => bytes < 1024 ? $"{bytes:N0} B" : bytes < 1024 * 1024
        ? $"{bytes / 1024.0:0.#} KB" : $"{bytes / (1024.0 * 1024.0):0.##} MB";

    private static string DependencyGroupTitle(string role)
    {
        var value = role ?? "";
        if (value.Contains("model-package", StringComparison.OrdinalIgnoreCase)) return "Model container";
        if (value.Contains("palette", StringComparison.OrdinalIgnoreCase)) return "Palettes";
        if (value.Contains("texture", StringComparison.OrdinalIgnoreCase)) return "Textures";
        if (value.Contains("animation", StringComparison.OrdinalIgnoreCase) || value.Contains("clip", StringComparison.OrdinalIgnoreCase)) return "Animations";
        if (value.Contains("model", StringComparison.OrdinalIgnoreCase)) return "Models";
        if (value.Contains("name-table", StringComparison.OrdinalIgnoreCase)) return "Names";
        if (value.Contains("list-table", StringComparison.OrdinalIgnoreCase)) return "Lists";
        if (value.Contains("gameplay", StringComparison.OrdinalIgnoreCase)) return "Gameplay data";
        return "Other members";
    }

    private static int DependencyGroupOrder(string title) => title switch
    {
        "Model container" => 0,
        "Models" => 1,
        "Textures" => 2,
        "Palettes" => 3,
        "Animations" => 4,
        _ => 5
    };

    private static void AddIf(List<DetailRow> rows, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            rows.Add(new DetailRow(label, value));
        }
    }

    private static string PrettifyRole(string role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return "Resource";
        }

        var text = role.Replace('-', ' ').Replace('_', ' ');
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    // ----- Related navigation -----
    private async Task OpenDependencyAsync(ResourceRecord record)
    {
        if (_catalog is null) return;
        var category = CategoryForRecord(record);
        if (string.IsNullOrEmpty(category) || !_catalog.Categories.ContainsKey(category)) category = "all";
        if (!_catalog.Categories.ContainsKey(category)) return;
        await NavigateToCategoryCoreAsync(category, record.Id, "", "", false, SelectedSort.Key, pushHistory: true, initial: false);
    }

    private async Task OpenRelatedAsync(AssetItemViewModel asset)
    {
        if (_catalog is null)
        {
            return;
        }

        var record = asset.Record;
        var category = CategoryForRecord(record);
        if (!string.IsNullOrEmpty(category) && _catalog.Categories.ContainsKey(category))
        {
            await NavigateToCategoryCoreAsync(
                category,
                targetId: record.Id,
                searchText: "",
                filterText: "",
                favoritesOnly: false,
                sortKey: SelectedSort.Key,
                pushHistory: true,
                initial: false);
        }
    }

    private string? CategoryForRecord(ResourceRecord record)
    {
        if (_catalog is null)
        {
            return null;
        }

        return record.Type switch
        {
            ResourceType.Monster => "monsters",
            ResourceType.Equipment => "equipment",
            ResourceType.Item => "items",
            ResourceType.Map => "maps",
            ResourceType.Texture => "textures",
            ResourceType.Font => "fonts",
            _ => record.Extension switch
            {
                ".nsbmd" => "models",
                ".nsbca" or ".nsbta" or ".nsbma" or ".nsbtp" => "animations",
                ".spr" => "sprites",
                ".mods" => "movies",
                ".nat" => "text",
                ".dat" => "datatables",
                ".sdat" or ".sadl" or ".sseq" or ".swav" or ".swar" or ".sbnk" or ".strm" => "audio",
                _ => "all"
            }
        };
    }

    // ----- Favorites and batch actions -----
    private async Task ToggleFavoriteAsync()
    {
        if (SelectedAsset is null)
        {
            return;
        }

        ToggleFavoriteCore(SelectedAsset);
        if (!_isSearchView && _currentCategoryId == "favorites")
        {
            await RefreshCurrentViewAsync(preserveSelection: false, pushHistory: false, setBusy: true);
        }

        OnPropertyChanged(nameof(FavoriteGlyph));
    }

    private void ToggleFavoriteCore(AssetItemViewModel asset)
    {
        if (_favorites.Contains(asset.Id))
        {
            _favorites.Remove(asset.Id);
            _favoriteOrder.RemoveAll(id => string.Equals(id, asset.Id, StringComparison.OrdinalIgnoreCase));
            asset.IsFavorite = false;
        }
        else
        {
            _favorites.Add(asset.Id);
            _favoriteOrder.Insert(0, asset.Id);
            asset.IsFavorite = true;
        }

        _preferences.FavoriteIds = new List<string>(_favoriteOrder);
        UpdateNavCounts();
        UpdateSettingsView();
        QueueSavePrefs();
    }

    private void MarkSelectedAsFavorites()
    {
        var changed = false;
        foreach (var asset in SelectedAssets)
        {
            if (_favorites.Add(asset.Id))
            {
                _favoriteOrder.Insert(0, asset.Id);
                asset.IsFavorite = true;
                changed = true;
            }
        }

        if (changed)
        {
            _preferences.FavoriteIds = new List<string>(_favoriteOrder);
            UpdateNavCounts();
            UpdateSettingsView();
            QueueSavePrefs();
            OnPropertyChanged(nameof(FavoriteGlyph));
        }
    }

    private void RequestClearSelection()
    {
        ClearSelectionRequested?.Invoke(this, EventArgs.Empty);
        SelectedAssets = SelectedAsset is not null ? new[] { SelectedAsset } : Array.Empty<AssetItemViewModel>();
    }

    private void ClearFavorites()
    {
        _favorites.Clear();
        _favoriteOrder.Clear();
        foreach (var vm in _vmCache.Values)
        {
            vm.IsFavorite = false;
        }

        _preferences.FavoriteIds = new List<string>();
        SavePrefsNow();
        UpdateNavCounts();
        UpdateSettingsView();
        OnPropertyChanged(nameof(FavoriteGlyph));
    }

    private void ClearRecent()
    {
        _recent.Clear();
        _preferences.RecentIds = new List<string>();
        SavePrefsNow();
        UpdateNavCounts();
        UpdateSettingsView();
    }

    // ----- Settings and footer -----
    private void UpdateSettingsView()
    {
        var rows = new List<DetailRow>();
        AddIf(rows, "Workspace folder", _catalog?.WorkspaceRoot ?? _location.Root ?? _location.Error);
        AddIf(rows, "Workspace source", _location.Source);
        if (_catalog is not null)
        {
            rows.Add(new DetailRow("Catalog loaded", $"{_catalog.TextureCount:N0} textures · {_catalog.SemanticEntityCount:N0} named entities · {_catalog.InventoryCount:N0} inventory files · {_catalog.FontCount:N0} font masks"));
            rows.Add(new DetailRow("Load timings (ms)", string.Join(" · ", _catalog.TimingsMs.Select(pair => $"{pair.Key} {pair.Value:0.#}"))));
            rows.Add(new DetailRow("Catalog source files", "TEXTURE_LIBRARY/assets.csv · SEMANTIC_INDEX/semantic-index.json · TEXTURE_EXPORT/files.csv · FONT_MASK_LIBRARY/manifest.json"));
            rows.Add(new DetailRow("Reference links", $"{_catalog.ReferencesByRecordId.Count:N0} textures with semantic references"));
            foreach (var warning in _catalog.Warnings)
            {
                rows.Add(new DetailRow("Workspace warning", warning));
            }
        }

        rows.Add(new DetailRow("Preferences file", _preferencesService.FilePath));
        rows.Add(new DetailRow("Thumbnail loading", "Existing PNG thumbnail caches · max 4 concurrent requests · LRU bitmap cache"));
        rows.Add(new DetailRow("Design status", "Concept match pass applied and in review. The original concept image is not in the workspace."));
        rows.Add(new DetailRow("Hidden future features", "Collections, Modified assets, Export queue, Import queue, model workspace and GPU viewport controls are hidden until implemented."));
        SettingsRows = rows;
    }

    private void UpdateFooter()
    {
        if (_catalog is null)
        {
            FooterTitle = HasWorkspace ? "Prepared workspace" : "No workspace loaded";
            FooterDetail = _location.Root ?? _location.Error ?? "";
            return;
        }

        FooterTitle = "Prepared workspace";
        FooterDetail = $"{_catalog.TextureCount:N0} textures · {_catalog.SemanticEntityCount:N0} named entities · {_catalog.InventoryCount:N0} files";
        CatalogSummary = FooterDetail;
    }

    private static string Plural(int count, string singular, string? plural = null)
    {
        return $"{count:N0} {(count == 1 ? singular : plural ?? singular + "s")}";
    }

    // ----- History -----
    private NavState CaptureState()
    {
        return new NavState(
            _isSearchView ? "search" : _currentCategoryId,
            _isSearchView ? _currentSearchQuery : "",
            SelectedAsset?.Id ?? "",
            BrowserFilterText,
            FavoritesOnly);
    }

    private void PushHistory()
    {
        if (_isRestoringState || !_isLoaded)
        {
            return;
        }

        var state = CaptureState();
        if (_historyIndex >= 0 && _historyIndex < _history.Count && _history[_historyIndex] == state)
        {
            return;
        }

        if (_historyIndex >= 0 && _historyIndex < _history.Count - 1)
        {
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        }

        _history.Add(state);
        if (_history.Count > 60)
        {
            _history.RemoveAt(0);
        }

        _historyIndex = _history.Count - 1;
        UpdateHistoryCommands();
    }

    private async Task GoBackAsync()
    {
        if (_historyIndex <= 0)
        {
            return;
        }

        _historyIndex--;
        await RestoreStateAsync(_history[_historyIndex]);
        UpdateHistoryCommands();
    }

    private async Task GoForwardAsync()
    {
        if (_historyIndex < 0 || _historyIndex >= _history.Count - 1)
        {
            return;
        }

        _historyIndex++;
        await RestoreStateAsync(_history[_historyIndex]);
        UpdateHistoryCommands();
    }

    private async Task RestoreStateAsync(NavState state)
    {
        _isRestoringState = true;
        try
        {
            if (state.CategoryId == "settings")
            {
                await ShowSettingsAsync(pushHistory: false);
            }
            else if (state.CategoryId == "search" && !string.IsNullOrWhiteSpace(state.SearchText))
            {
                await ExecuteSearchCoreAsync(
                    state.SearchText,
                    string.IsNullOrEmpty(state.AssetId) ? null : state.AssetId,
                    state.BrowserFilter,
                    state.FavoritesOnly,
                    "default",
                    pushHistory: false,
                    setBusy: true,
                    initial: false);
            }
            else
            {
                await NavigateToCategoryCoreAsync(
                    state.CategoryId,
                    string.IsNullOrEmpty(state.AssetId) ? null : state.AssetId,
                    searchText: "",
                    filterText: state.BrowserFilter,
                    favoritesOnly: state.FavoritesOnly,
                    sortKey: SelectedSort.Key,
                    pushHistory: false,
                    initial: false);
            }
        }
        finally
        {
            _isRestoringState = false;
        }
    }

    private void UpdateHistoryCommands()
    {
        OnPropertyChanged(nameof(BackEnabled));
        OnPropertyChanged(nameof(ForwardEnabled));
        BackCommand.RaiseCanExecuteChanged();
        ForwardCommand.RaiseCanExecuteChanged();
    }

    // ----- Preferences -----
    private void QueueSavePrefs()
    {
        try
        {
            _preferences.LastCategory = _isSearchView ? _lastNonSearchCategory : _currentCategoryId;
            _preferences.LastSelectedAssetId = SelectedAsset?.Id;
            if (_catalog is not null)
            {
                _preferences.LastWorkspace = _catalog.WorkspaceRoot;
            }

            _savePrefsCts?.Cancel();
            var cts = new CancellationTokenSource();
            _savePrefsCts = cts;
            _ = SavePrefsAfterDelayAsync(cts);
        }
        catch
        {
            // Preferences are best-effort.
        }
    }

    private async Task SavePrefsAfterDelayAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(400, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                _preferencesService.Save(_preferences);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SavePrefsNow()
    {
        try
        {
            _savePrefsCts?.Cancel();
            _preferences.LastCategory = _isSearchView ? _lastNonSearchCategory : _currentCategoryId;
            _preferences.LastSelectedAssetId = SelectedAsset?.Id;
            if (_catalog is not null)
            {
                _preferences.LastWorkspace = _catalog.WorkspaceRoot;
            }

            _preferences.FavoriteIds = new List<string>(_favoriteOrder);
            _preferences.RecentIds = new List<string>(_recent);
            _preferencesService.Save(_preferences);
        }
        catch
        {
            // Preferences are best-effort.
        }
    }

    public void FlushPreferences()
    {
        SavePrefsNow();
    }

    // ----- Diagnostics -----
    private void WriteDiagnostics()
    {
        if (string.IsNullOrWhiteSpace(_options.DiagnosticsPath))
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(_options.DiagnosticsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var payload = new
            {
                Kind = "dqix-avalonia-diagnostics",
                TimestampUtc = DateTime.UtcNow.ToString("O"),
                Workspace = _catalog?.WorkspaceRoot,
                AttemptedWorkspace = AttemptedPathDisplay,
                LoadError = _loadError,
                TimingsMs = _catalog?.TimingsMs,
                Counts = _catalog is null
                    ? null
                    : new
                    {
                        TextureCount = _catalog.TextureCount,
                        SemanticEntityCount = _catalog.SemanticEntityCount,
                        InventoryCount = _catalog.InventoryCount,
                        FontCount = _catalog.FontCount,
                        ItemCount = _catalog.ItemCount,
                        EquipmentCount = _catalog.EquipmentCount,
                        RecipeCount = _catalog.RecipeCount,
                        RecipeBookLinkCount = _catalog.RecipeBookLinkCount,
                        ShopSlotCount = _catalog.ShopSlotCount,
                        SearchPool = _catalog.SearchPool.Count,
                        Categories = _catalog.Categories.ToDictionary(p => p.Key, p => p.Value.Records.Count),
                        ReferenceRecords = _catalog.ReferencesByRecordId.Count
                    },
                Warnings = _catalog?.Warnings ?? new List<string>(),
                HasGlobalSearchText = HasGlobalSearchText,
                IsSearchView = _isSearchView,
                CurrentCategory = _currentCategoryId,
                BrowserItemCount = BrowserItems.Count,
                BrowserTotal = _searchTotal,
                SelectedAssetId = SelectedAsset?.Id,
                SelectedAssetName = SelectedAsset?.Name,
                SelectedAssetType = SelectedAsset?.Record.Type.ToString(),
                SelectedStatistics = SelectedAsset?.Record.Statistics,
                PreviewState = PreviewState.ToString(),
                PreviewPath = SelectedAsset?.Record.PreviewPath,
                PreviewNote = SelectedAsset?.Record.PreviewNote,
                ActiveTab = ActiveTab?.Label,
                TabCount = Tabs.Count,
                HistoryCount = _history.Count,
                Footer = FooterDetail,
                WarningsCount = _catalog?.Warnings.Count ?? 0
            };
            File.WriteAllText(_options.DiagnosticsPath, JsonSerializer.Serialize(payload, DiagnosticJson));
        }
        catch
        {
            // Diagnostics never disturb the UI.
        }
    }

    private void RaiseWorkspaceVisibility()
    {
        OnPropertyChanged(nameof(ShowWorkspaceContent));
        OnPropertyChanged(nameof(ShowBrowserControls));
        OnPropertyChanged(nameof(ShowDetailView));
        OnPropertyChanged(nameof(ShowSettingsView));
        OnPropertyChanged(nameof(ShowEmptyWorkspace));
        OnPropertyChanged(nameof(IsWorkspaceDetailVisible));
        OnPropertyChanged(nameof(IsBrowserEmpty));
    }

    public void UpdateLayoutPreferences(double navWidth, double browserWidth, bool navCollapsed, bool browserCollapsed)
    {
        _preferences.NavWidth = navWidth;
        _preferences.BrowserWidth = browserWidth;
        _preferences.NavCollapsed = navCollapsed;
        _preferences.BrowserCollapsed = browserCollapsed;
        QueueSavePrefs();
    }

    public void UpdateMonsterGridColumns(int columns)
    {
        _preferences.MonsterGridColumns = Math.Clamp(columns, 2, 4);
        OnPropertyChanged(nameof(MonsterGridColumns));
        QueueSavePrefs();
    }

    private sealed record QueryOutcome(List<ResourceRecord> Records, int Total);
    private sealed record NavState(string CategoryId, string SearchText, string AssetId, string BrowserFilter, bool FavoritesOnly);
}
