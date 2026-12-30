using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dqix.Working;
using DqixAvalonia.Controls;

namespace DqixAvalonia.Views;

/// <summary>Connects the verified monster page and the existing renderer to an Avalonia frame viewport.</summary>
public sealed class MonsterWorkflowNativeHost : UserControl
{
    private readonly DqixMonsterPage _monsterPage;
    private readonly DqixModelBrowser _modelBrowser;
    private readonly ModelViewport _modelViewport;
    private readonly WinFormsNativeControlHost _monsterPageHost;
    private readonly ModelBrowserNativeControlHost _modelBrowserHost;
    private readonly System.Windows.Forms.Timer _selectionTimer;
    private string _lastEntityId = "";
    private string _pendingEntityId = "";
    private string _selectedContextId = "";
    private string _pendingClipName = "";
    private System.Diagnostics.Stopwatch? _firstFrameWatch;
    private long _firstFrameMilliseconds;
    private bool _workflowDisposed;

    public string MonsterStatus => _monsterPage.StatusText;
    public string SelectedMonsterName => _monsterPage.Index?.EntityLabel(
        _monsterPage.SelectedEntity, _monsterPage.Language, DqixSemanticNameMode.InGame) ?? "";
    public string SelectedModelCode => _monsterPage.SelectedEntity?.FindResourceByRole("model")?.RelativePath ?? "";
    public int RenderedPartCount => _modelBrowser.CurrentResult?.Mesh?.Parts.Count ?? 0;
    public int RenderedTriangleCount => _modelBrowser.SceneTriangleCount;
    public long FirstFrameMilliseconds => _firstFrameMilliseconds;

    /// <summary>When true, show the renderer's native preview stage instead of the Avalonia pixel viewport.</summary>
    public bool UseNativePreviewFallback
    {
        get => _modelBrowserHost.UseNativeStage;
        set
        {
            _modelBrowserHost.UseNativeStage = value;
            _modelViewport.IsVisible = !value;
        }
    }

    public MonsterWorkflowNativeHost(DqixModelBrowser browser, string workspace)
    {
        _modelBrowser = browser ?? throw new ArgumentNullException(nameof(browser));
        _monsterPage = new DqixMonsterPage
        {
            Dock = System.Windows.Forms.DockStyle.Fill,
            NameDisplayMode = DqixSemanticNameMode.InGame,
            Language = "en"
        };
        _monsterPage.OpenResourceHandler = OpenRelatedResource;
        _monsterPage.LoadForWorkspace(workspace);

        _modelBrowser.UseSelectedTextureOnly(false);
        _modelBrowser.ShowAnimationsPanel = true;
        _modelBrowser.ModelLoaded += OnModelLoaded;
        _modelBrowser.IndexReadyChanged += OnIndexReady;
        _modelBrowser.FrameRendered += OnFrameRendered;

        _modelViewport = new ModelViewport { ClipToBounds = true, MinWidth = 160, MinHeight = 160 };
        _monsterPageHost = new WinFormsNativeControlHost(_monsterPage);
        _modelBrowserHost = new ModelBrowserNativeControlHost(_modelBrowser);

        var browserArea = new Grid { ColumnDefinitions = new ColumnDefinitions("*,340") };
        browserArea.Children.Add(_modelViewport);
        Grid.SetColumn(_modelViewport, 0);
        browserArea.Children.Add(_modelBrowserHost);
        Grid.SetColumn(_modelBrowserHost, 1);

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("340,*") };
        layout.Children.Add(_monsterPageHost);
        Grid.SetColumn(_monsterPageHost, 0);
        layout.Children.Add(browserArea);
        Grid.SetColumn(browserArea, 1);
        Content = layout;
        ClipToBounds = true;

        _selectionTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _selectionTimer.Tick += (_, _) => SyncSelectedMonster();
        _selectionTimer.Start();
        _modelBrowser.StartIndex();
    }

    public void ShowMonsterProfile(bool value)
    {
        if (Content is not Grid layout) return;
        layout.ColumnDefinitions[0].Width = value ? new GridLength(340) : new GridLength(0);
        layout.ColumnDefinitions[0].MinWidth = value ? 300 : 0;
        _monsterPageHost.IsVisible = value;
    }

    public void DisposeWorkflow()
    {
        if (_workflowDisposed) return;
        _workflowDisposed = true;
        _selectionTimer.Stop();
        _selectionTimer.Dispose();
        _modelBrowser.ModelLoaded -= OnModelLoaded;
        _modelBrowser.IndexReadyChanged -= OnIndexReady;
        _modelBrowser.FrameRendered -= OnFrameRendered;
        _monsterPage.Dispose();
        _modelBrowser.Dispose();
    }

    private void SyncSelectedMonster()
    {
        var entity = _monsterPage.SelectedEntity;
        var entityId = entity?.EntityId ?? "";
        if (StringComparer.Ordinal.Equals(entityId, _lastEntityId)) return;
        _lastEntityId = entityId;
        _pendingEntityId = entityId;
        _pendingClipName = "";
        _firstFrameMilliseconds = 0;
        if (entity is not null && _modelBrowser.IndexReady) SelectVerifiedMonsterModel(entity);
    }

    private void OnIndexReady()
    {
        var entity = _monsterPage.SelectedEntity;
        if (entity is not null && StringComparer.Ordinal.Equals(_pendingEntityId, entity.EntityId))
            SelectVerifiedMonsterModel(entity);
    }

    private void SelectVerifiedMonsterModel(DqixSemanticEntity entity)
    {
        if (!StringComparer.Ordinal.Equals(_pendingEntityId, entity.EntityId)) return;
        var resource = entity.FindResourceByRole("model");
        if (resource is null)
        {
            _monsterPage.SetSemanticStatus("Selected monster has no verified model resource.");
            return;
        }

        var expected = Normalize(resource.RelativePath);
        var expectedHash = EvidenceSha256(resource.EvidenceRecord);
        var matches = _modelBrowser.Index.Contexts
            .Where(context => ContextPathMatches(context.Source, expected)
                || ContextPathMatches(context.SourcePath, expected)
                || ContextPathMatches(context.NativePath, expected)
                || (expectedHash.Length == 64 && StringComparer.OrdinalIgnoreCase.Equals(context.NativeSHA256, expectedHash))
                || context.AssetIds.Contains(resource.ResourceId)
                || StringComparer.Ordinal.Equals(context.OriginalId, resource.ResourceId))
            .ToArray();
        if (matches.Length != 1)
        {
            _monsterPage.SetSemanticStatus(matches.Length == 0
                ? "Verified model resource was not found in the renderer index: " + resource.RelativePath
                : "Verified model resource has multiple renderer contexts; selection was not guessed: " + resource.RelativePath);
            return;
        }

        if (StringComparer.Ordinal.Equals(_selectedContextId, matches[0].Id))
        {
            ApplyPendingClip();
            return;
        }
        _selectedContextId = matches[0].Id;
        _firstFrameWatch = System.Diagnostics.Stopwatch.StartNew();
        _modelBrowser.SelectContext(matches[0].Id);
    }

    private void OnModelLoaded()
    {
        if (_firstFrameWatch is not null && _firstFrameMilliseconds == 0)
        {
            _firstFrameWatch.Stop();
            _firstFrameMilliseconds = _firstFrameWatch.ElapsedMilliseconds;
            _firstFrameWatch = null;
        }
        ApplyPendingClip();
    }

    private void OnFrameRendered(DqixModelFrame frame, string backend, string reason)
    {
        if (frame is null) return;
        if (Dispatcher.UIThread.CheckAccess())
        {
            _modelViewport.PresentFrame(frame.Width, frame.Height, frame.Pixels, backend, reason);
            return;
        }

        // The browser reuses its frame buffer. Copy before posting to Avalonia if dispatchers differ.
        var copy = frame.Pixels.ToArray();
        var width = frame.Width;
        var height = frame.Height;
        Dispatcher.UIThread.Post(() => _modelViewport.PresentFrame(width, height, copy, backend, reason));
    }

    private void ApplyPendingClip()
    {
        if (String.IsNullOrWhiteSpace(_pendingClipName)) return;
        var clips = _modelBrowser.Clips.Where(clip => StringComparer.OrdinalIgnoreCase.Equals(
            Path.GetFileNameWithoutExtension(clip.Name), _pendingClipName)).ToArray();
        if (clips.Length == 1) _modelBrowser.SelectClip(clips[0].Name);
        else _monsterPage.SetSemanticStatus(clips.Length == 0
            ? "The related verified animation is not available in this model's clip list: " + _pendingClipName
            : "The related animation name is ambiguous in the clip list: " + _pendingClipName);
        _pendingClipName = "";
    }

    private string OpenRelatedResource(string resourceId)
    {
        var entity = _monsterPage.SelectedEntity;
        var resource = entity?.FindResourceById(resourceId);
        if (entity is null || resource is null) return "Selected relationship is not present in the verified monster index.";
        if (entity.FindResourceByRole("model") is null)
            return "This monster has no verified model context to open the related resource.";

        _pendingEntityId = entity.EntityId;
        _pendingClipName = StringComparer.OrdinalIgnoreCase.Equals(_monsterPage.SelectedRelated?.Kind, "animation")
            ? Path.GetFileNameWithoutExtension(resource.RelativePath)
            : "";
        if (StringComparer.OrdinalIgnoreCase.Equals(_monsterPage.SelectedRelated?.Kind, "texture"))
        {
            _modelBrowser.Textures = true;
            _modelBrowser.SelectPart(0);
        }

        SelectVerifiedMonsterModel(entity);
        return "Opened verified related " + (_monsterPage.SelectedRelated?.Kind ?? "resource") + ": " + resource.RelativePath;
    }

    private static string EvidenceSha256(string? record)
    {
        if (String.IsNullOrWhiteSpace(record)) return "";
        foreach (var segment in record.Split(';'))
            if (segment.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
                return segment.Substring("sha256=".Length).Trim();
        return "";
    }

    private static bool ContextPathMatches(string? contextPath, string expected)
    {
        if (String.IsNullOrWhiteSpace(contextPath) || String.IsNullOrWhiteSpace(expected)) return false;
        var normalized = Normalize(contextPath);
        return StringComparer.OrdinalIgnoreCase.Equals(normalized, expected)
            || normalized.EndsWith("/" + expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value) => (value ?? "").Replace('\\', '/').TrimStart('/');

    private sealed class ModelBrowserNativeControlHost : WinFormsNativeControlHost
    {
        private readonly DqixModelBrowser _browser;
        private System.Windows.Forms.SplitContainer? _stageSplit;

        public ModelBrowserNativeControlHost(DqixModelBrowser browser) : base(browser)
        {
            _browser = browser;
        }

        public bool UseNativeStage
        {
            get => _stageSplit is not null && !_stageSplit.Panel1Collapsed;
            set
            {
                if (_stageSplit is not null) _stageSplit.Panel1Collapsed = !value;
            }
        }

        protected override void OnNativeControlCreated()
        {
            _stageSplit = _browser.Controls.Find("ModelStageSplit", true).OfType<System.Windows.Forms.SplitContainer>().FirstOrDefault();
            if (_stageSplit is not null) _stageSplit.Panel1Collapsed = true;
        }
    }
}

internal class WinFormsNativeControlHost : NativeControlHost
{
    private readonly System.Windows.Forms.Control _control;
    private IntPtr _nativeHandle;

    public WinFormsNativeControlHost(System.Windows.Forms.Control control)
    {
        _control = control;
        ClipToBounds = true;
    }

    protected virtual void OnNativeControlCreated() { }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _control.CreateControl();
        var handle = _control.Handle;
        if (parent.Handle != IntPtr.Zero) SetParent(handle, parent.Handle);
        _nativeHandle = handle;
        OnNativeControlCreated();
        return new PlatformHandle(handle, "HWND");
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var arranged = base.ArrangeOverride(finalSize);
        if (_nativeHandle == IntPtr.Zero) return arranged;
        var topLevel = TopLevel.GetTopLevel(this);
        var origin = topLevel is null ? null : this.TranslatePoint(new Point(0, 0), topLevel);
        if (origin is null) return arranged;
        var scale = topLevel?.RenderScaling ?? 1.0;
        var x = (int)Math.Round(origin.Value.X * scale);
        var y = (int)Math.Round(origin.Value.Y * scale);
        var width = Math.Max(1, (int)Math.Round(arranged.Width * scale));
        var height = Math.Max(1, (int)Math.Round(arranged.Height * scale));
        _control.Size = new System.Drawing.Size(width, height);
        SetWindowPos(_nativeHandle, IntPtr.Zero, x, y, width, height, SwpNoZOrder | SwpNoActivate);
        return arranged;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (control.Handle != IntPtr.Zero) SetParent(control.Handle, IntPtr.Zero);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
