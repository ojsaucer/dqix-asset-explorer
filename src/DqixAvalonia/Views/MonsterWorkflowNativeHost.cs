using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Dqix.Working;

namespace DqixAvalonia.Views;

/// <summary>Hosts the existing verified monster page and model renderer as one Avalonia workflow.</summary>
public sealed class MonsterWorkflowNativeHost : NativeControlHost
{
    private readonly MonsterWorkflowPanel _panel;
    private IntPtr _nativeHandle;

    public MonsterWorkflowNativeHost(DqixModelBrowser browser, string workspace)
    {
        _panel = new MonsterWorkflowPanel(browser, workspace);
        ClipToBounds = true;
    }

    public string MonsterStatus => _panel.MonsterStatus;
    public string SelectedMonsterName => _panel.SelectedMonsterName;
    public string SelectedModelCode => _panel.SelectedModelCode;
    public int RenderedPartCount => _panel.RenderedPartCount;
    public int RenderedTriangleCount => _panel.RenderedTriangleCount;
    public long FirstFrameMilliseconds => _panel.FirstFrameMilliseconds;
    public DqixMonsterPage MonsterPage => _panel.MonsterPage;
    public DqixModelBrowser ModelBrowser => _panel.ModelBrowser;

    public void ShowMonsterProfile(bool value) => _panel.ShowMonsterProfile(value);

    public void DisposeWorkflow() => _panel.Dispose();

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _panel.CreateControl();
        var handle = _panel.Handle;
        if (parent.Handle != IntPtr.Zero) SetParent(handle, parent.Handle);
        _nativeHandle = handle;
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
        _panel.Size = new System.Drawing.Size(width, height);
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

    private sealed class MonsterWorkflowPanel : System.Windows.Forms.UserControl
    {
        private readonly System.Windows.Forms.SplitContainer _split;
        private readonly System.Windows.Forms.Timer _selectionTimer;
        private string _lastEntityId = "";
        private string _pendingEntityId = "";
        private string _selectedContextId = "";
        private string _pendingClipName = "";
        private System.Diagnostics.Stopwatch? _firstFrameWatch;
        private long _firstFrameMilliseconds;

        public DqixMonsterPage MonsterPage { get; }
        public DqixModelBrowser ModelBrowser { get; }
        public string MonsterStatus => MonsterPage.StatusText;
        public string SelectedMonsterName => MonsterPage.Index?.EntityLabel(
            MonsterPage.SelectedEntity, MonsterPage.Language, DqixSemanticNameMode.InGame) ?? "";
        public string SelectedModelCode => MonsterPage.SelectedEntity?.FindResourceByRole("model")?.RelativePath ?? "";
        public int RenderedPartCount => ModelBrowser.CurrentResult?.Mesh?.Parts.Count ?? 0;
        public int RenderedTriangleCount => ModelBrowser.SceneTriangleCount;
        public long FirstFrameMilliseconds => _firstFrameMilliseconds;

        public MonsterWorkflowPanel(DqixModelBrowser browser, string workspace)
        {
            ModelBrowser = browser;
            MonsterPage = new DqixMonsterPage { Dock = System.Windows.Forms.DockStyle.Fill };
            MonsterPage.NameDisplayMode = DqixSemanticNameMode.InGame;
            MonsterPage.Language = "en";
            MonsterPage.OpenResourceHandler = OpenRelatedResource;
            MonsterPage.LoadForWorkspace(workspace);
            ModelBrowser.UseSelectedTextureOnly(false);
            ModelBrowser.ShowAnimationsPanel = true;
            ModelBrowser.ModelLoaded += OnModelLoaded;
            ModelBrowser.IndexReadyChanged += OnIndexReady;

            _split = new System.Windows.Forms.SplitContainer
            {
                Dock = System.Windows.Forms.DockStyle.Fill,
                Orientation = System.Windows.Forms.Orientation.Vertical,
                SplitterWidth = 6,
                Panel1MinSize = 330,
                Panel2MinSize = 360,
                SplitterDistance = 430,
                Name = "MonsterWorkflowSplit"
            };
            _split.Panel1.Controls.Add(MonsterPage);
            ModelBrowser.Dock = System.Windows.Forms.DockStyle.Fill;
            _split.Panel2.Controls.Add(ModelBrowser);
            Controls.Add(_split);
            Name = "MonsterWorkflow";
            Dock = System.Windows.Forms.DockStyle.Fill;

            _selectionTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _selectionTimer.Tick += (_, _) => SyncSelectedMonster();
            _selectionTimer.Start();
            ModelBrowser.StartIndex();
        }

        public void ShowMonsterProfile(bool value)
        {
            if (IsDisposed) return;
            _split.Panel1Collapsed = !value;
            if (value && _split.Width > 760)
                _split.SplitterDistance = Math.Clamp((int)(_split.Width * 0.43), _split.Panel1MinSize, _split.Width - _split.Panel2MinSize);
        }

        private void SyncSelectedMonster()
        {
            var entity = MonsterPage.SelectedEntity;
            var entityId = entity?.EntityId ?? "";
            if (StringComparer.Ordinal.Equals(entityId, _lastEntityId)) return;
            _lastEntityId = entityId;
            _pendingEntityId = entityId;
            _pendingClipName = "";
            _firstFrameMilliseconds = 0;
            if (entity is null) return;
            if (ModelBrowser.IndexReady) SelectVerifiedMonsterModel(entity);
        }

        private void OnIndexReady()
        {
            var entity = MonsterPage.SelectedEntity;
            if (entity is not null && StringComparer.Ordinal.Equals(_pendingEntityId, entity.EntityId))
                SelectVerifiedMonsterModel(entity);
        }

        private void SelectVerifiedMonsterModel(DqixSemanticEntity entity)
        {
            if (entity is null || !StringComparer.Ordinal.Equals(_pendingEntityId, entity.EntityId)) return;
            var resource = entity.FindResourceByRole("model");
            if (resource is null)
            {
                MonsterPage.SetSemanticStatus("Selected monster has no verified model resource.");
                return;
            }

            var expected = Normalize(resource.RelativePath);
            var expectedHash = EvidenceSha256(resource.EvidenceRecord);
            var matches = ModelBrowser.Index.Contexts
                .Where(context => ContextPathMatches(context.Source, expected)
                    || ContextPathMatches(context.SourcePath, expected)
                    || ContextPathMatches(context.NativePath, expected)
                    || (expectedHash.Length == 64 && StringComparer.OrdinalIgnoreCase.Equals(context.NativeSHA256, expectedHash))
                    || context.AssetIds.Contains(resource.ResourceId)
                    || StringComparer.Ordinal.Equals(context.OriginalId, resource.ResourceId))
                .ToArray();
            if (matches.Length != 1)
            {
                MonsterPage.SetSemanticStatus(matches.Length == 0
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
            ModelBrowser.SelectContext(matches[0].Id);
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

        private void ApplyPendingClip()
        {
            if (String.IsNullOrWhiteSpace(_pendingClipName)) return;
            var clips = ModelBrowser.Clips.Where(clip => StringComparer.OrdinalIgnoreCase.Equals(
                Path.GetFileNameWithoutExtension(clip.Name), _pendingClipName)).ToArray();
            if (clips.Length == 1) ModelBrowser.SelectClip(clips[0].Name);
            else MonsterPage.SetSemanticStatus(clips.Length == 0
                ? "The related verified animation is not available in this model's clip list: " + _pendingClipName
                : "The related animation name is ambiguous in the clip list: " + _pendingClipName);
            _pendingClipName = "";
        }

        private string OpenRelatedResource(string resourceId)
        {
            var entity = MonsterPage.SelectedEntity;
            var resource = entity?.FindResourceById(resourceId);
            if (entity is null || resource is null) return "Selected relationship is not present in the verified monster index.";
            var model = entity.FindResourceByRole("model");
            if (model is null) return "This monster has no verified model context to open the related resource.";
            _pendingEntityId = entity.EntityId;
            _pendingClipName = StringComparer.OrdinalIgnoreCase.Equals(MonsterPage.SelectedRelated?.Kind, "animation")
                ? Path.GetFileNameWithoutExtension(resource.RelativePath)
                : "";
            if (StringComparer.OrdinalIgnoreCase.Equals(MonsterPage.SelectedRelated?.Kind, "texture"))
            {
                ModelBrowser.Textures = true;
                ModelBrowser.SelectPart(0);
            }

            SelectVerifiedMonsterModel(entity);
            return "Opened verified related " + (MonsterPage.SelectedRelated?.Kind ?? "resource") + ": " + resource.RelativePath;
        }

        private static bool ContextPathMatches(string? contextPath, string expected)
        {
            if (String.IsNullOrWhiteSpace(contextPath) || String.IsNullOrWhiteSpace(expected)) return false;
            var normalized = Normalize(contextPath);
            return StringComparer.OrdinalIgnoreCase.Equals(normalized, expected)
                || normalized.EndsWith("/" + expected, StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string? value)
        {
            return (value ?? "").Replace('\\', '/').TrimStart('/');
        }

        private static string EvidenceSha256(string? record)
        {
            if (String.IsNullOrWhiteSpace(record)) return "";
            foreach (var segment in record.Split(';'))
                if (segment.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
                    return segment.Substring("sha256=".Length).Trim();
            return "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _selectionTimer.Stop();
                _selectionTimer.Dispose();
                ModelBrowser.ModelLoaded -= OnModelLoaded;
                ModelBrowser.IndexReadyChanged -= OnIndexReady;
            }
            base.Dispose(disposing);
        }
    }
}
