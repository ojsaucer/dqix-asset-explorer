using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Forms = System.Windows.Forms;
using Color = System.Windows.Media.Color;

// Constructed only when the user opens the 3D tab. WPF is created only for a verified model.
public sealed class DqixModelBrowser : Forms.UserControl
{
    // The Nintendo DS renders 3D at 256x192. The preview always renders at that native resolution
    // and is upscaled with nearest-neighbour for display, so the preview screen is the authentic DS
    // screen rather than a higher-resolution re-render.
    public const int ScreenWidth = 256, ScreenHeight = 192;
    readonly DqixModelResources resources;
    readonly DqixModelOptions options;
    readonly Forms.ListBox choices = new Forms.ListBox();
    readonly Forms.TextBox query = new Forms.TextBox(), provenance = new Forms.TextBox();
    readonly Forms.CheckBox selectedOnly = new Forms.CheckBox();
    readonly Forms.CheckBox dsScreenToggle = new Forms.CheckBox();
    readonly Forms.Label status = new Forms.Label();
    readonly Forms.Panel canvas = new Forms.Panel();
    readonly Forms.FlowLayoutPanel detailTools = new Forms.FlowLayoutPanel();
    readonly Forms.RowStyle detailRow = new Forms.RowStyle(Forms.SizeType.Absolute, 185);
    readonly Forms.Button load = new Forms.Button(), rebuild = new Forms.Button(), cancel = new Forms.Button();
    readonly Forms.Timer searchTimer = new Forms.Timer();
    // Animation strip. The default view (no clip selected) is the same static render as before; the
    // skeletal pose is only evaluated when a clip is actually selected.
    const string RestClipLabel = "Rest pose (no clip)";
    const double MinAnimationSpeed = 0.25, MaxAnimationSpeed = 4.0;
    static readonly DqixModelClip[] NoClips = new DqixModelClip[0];
    readonly Forms.ComboBox clipBox = new Forms.ComboBox();
    readonly Forms.Button playAnimation = new Forms.Button(), slowerAnimation = new Forms.Button(), normalAnimation = new Forms.Button(), fasterAnimation = new Forms.Button(), advancedAnimationToggle = new Forms.Button();
    readonly Forms.NumericUpDown animationFrame = new Forms.NumericUpDown();
    readonly Forms.Label animationSpeed = new Forms.Label(), animationDetails = new Forms.Label(), animationSampleRate = new Forms.Label();
    readonly Forms.CheckBox smoothMotionToggle = new Forms.CheckBox();
    readonly Forms.TableLayoutPanel animationStrip = new Forms.TableLayoutPanel();
    readonly Forms.TableLayoutPanel advancedAnimationPanel = new Forms.TableLayoutPanel();
    readonly Forms.Timer animationTimer = new Forms.Timer();
    string statusBase = "";
    bool changingClip, animating, smoothMotion = true;
    int clipIndex = -1;
    double clipTime, animationSpeedFactor = 1.0;
    int lastQuantizedFrame = -1;
    Point3D[][] restPositions;
    CancellationTokenSource cancellation;
    int version, activeWorkers;
    bool changing, disposed, indexing, active;
    DqixModelIndex index;
    ElementHost host;
    System.Windows.Controls.Grid wpf;
    Viewport3D viewport;
    PerspectiveCamera camera;
    Point3D center;
    double radius, distance, yaw = 0.5, pitch = 0.15;
    System.Windows.Point lastMouse;
    bool dragging;
    // Software rasterizer path (default). The retained WPF 3D path stays behind an explicit debug flag
    // for one release: set the DQIX_MODEL_LEGACY_WPF environment variable to 1 before launching.
    public static bool UseLegacyWpfRenderer = Environment.GetEnvironmentVariable("DQIX_MODEL_LEGACY_WPF") == "1";
    // Texture sampling and edge anti-aliasing are explicit and opt-in, so captures stay deterministic
    // by default: nearest point sampling (DS hardware) and no anti-aliasing. Texture UVs are always
    // perspective-correct. Compare with DQIX_MODEL_SAMPLING=bilinear and DQIX_MODEL_SSAA=2..4.
    public static DqixModelSampling DefaultSampling = ParseSampling(Environment.GetEnvironmentVariable("DQIX_MODEL_SAMPLING"));
    public static int DefaultSupersample = ParseSupersample(Environment.GetEnvironmentVariable("DQIX_MODEL_SSAA"));
    // The preview renders at the DS's native 256x192 screen by default. Set DQIX_MODEL_DS_SCREEN=0, or
    // clear the "DS screen" checkbox in the viewer, to render at the full surface resolution instead.
    public static bool DefaultDsScreen = Environment.GetEnvironmentVariable("DQIX_MODEL_DS_SCREEN") != "0";
    static DqixModelSampling ParseSampling(string value)
    {
        return string.Equals(value, "bilinear", StringComparison.OrdinalIgnoreCase) ? DqixModelSampling.Bilinear : DqixModelSampling.Nearest;
    }
    static int ParseSupersample(string value)
    {
        int factor;
        if (int.TryParse(value, out factor) && factor >= 1 && factor <= 4) return factor;
        return 1;
    }
    readonly DqixModelRasterOptions raster = new DqixModelRasterOptions();
    readonly Dictionary<int, DqixModelTexture> partTextures = new Dictionary<int, DqixModelTexture>();
    bool legacyWpf, dsScreen = DefaultDsScreen;
    Forms.PictureBox surface;
    DqixModelFrame frame;
    Bitmap surfaceBitmap;
    public string SelectedAssetId { get; private set; }
    public bool IndexReady { get { return index != null; } }
    public int IndexCount { get { return index == null ? 0 : index.Contexts.Count; } }
    public DqixModelIndex Index { get { return index; } }
    public DqixModelResult CurrentResult { get; private set; }
    public DqixModelContext CurrentContext { get; private set; }
    public string LastError { get; private set; }
    public bool IsBusy { get; private set; }
    public int ActiveWorkers { get { return Interlocked.CompareExchange(ref activeWorkers, 0, 0); } }
    public int Generation { get { return version; } }
    public string StatusText { get { return status.Text; } }
    public string ProvenanceText { get { return provenance.Text; } }
    public int VisibleContextCount { get { return choices.Items.Count; } }
    public string Query { get { return query.Text; } }
    public event Action<string> QueryChanged;
    public void UseSharedSearch()
    {
        query.Visible = false; query.Parent.Controls[0].Visible = false;
        ShowDetails(false);
    }
    public void SetSharedQuery(string value)
    {
        if (query.Text == value) return;
        query.Text = value; searchTimer.Stop(); Filter();
    }
    public void ShowDetails(bool value) { provenance.Visible = detailTools.Visible = value; detailRow.Height = value ? 185 : 0; }
    // Renderer-neutral introspection so the validation harness no longer reflects WPF internals.
    public Point3D CameraPosition { get { return BuildCamera().Position; } }
    public string RendererName { get { return legacyWpf ? "wpf" : "software"; } }
    public int SceneMaterialCount { get { return CurrentResult == null ? 0 : CurrentResult.Mesh.Parts.Count; } }
    public int SceneTriangleCount { get { return LastRenderedTriangles; } }
    public int LastRenderedTriangles { get; private set; }
    // Explicit sampler/AA controls. Changing one re-renders the current frame in place. UVs are
    // always perspective-correct, so there is no interpolation mode to switch.
    public DqixModelSampling Sampling
    {
        get { return raster.Sampling; }
        set { raster.Sampling = value; Rerender(); }
    }
    public int Supersample
    {
        get { return raster.Supersample; }
        set { raster.Supersample = Math.Max(1, Math.Min(4, value)); Rerender(); }
    }
    // Show the authentic 256x192 DS screen (default). Clear it to render at the full surface
    // resolution for a bigger, easier-to-inspect view.
    public bool DsScreen
    {
        get { return dsScreen; }
        set
        {
            if (dsScreen == value) return;
            dsScreen = value;
            if (dsScreenToggle.Checked != value) dsScreenToggle.Checked = value;
            if (!legacyWpf && CurrentResult != null) Fit();
        }
    }
    void Rerender()
    {
        if (!legacyWpf && CurrentResult != null) RenderSoftwareFrame(CurrentResult);
    }
    public DqixModelBrowser(DqixViewerLibrary library, DqixModelOptions options)
    {
        this.options = options;
        legacyWpf = UseLegacyWpfRenderer;
        raster.Sampling = DefaultSampling;
        raster.Supersample = DefaultSupersample;
        resources = new DqixModelResources(library, options);
        Dock = Forms.DockStyle.Fill; Name = "ModelBrowser";
        var layout = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        layout.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 70));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(detailRow);
        var filters = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, WrapContents = true };
        filters.Controls.Add(new Forms.Label { Text = "Model source", AutoSize = true, Margin = new Forms.Padding(3, 7, 3, 3) });
        query.Width = 220; query.Name = "ModelSearch"; filters.Controls.Add(query);
        selectedOnly.Text = "Models using the inspected image"; selectedOnly.Checked = true; selectedOnly.AutoSize = true; selectedOnly.Name = "SelectedModelContexts"; filters.Controls.Add(selectedOnly);
        var all = Button("All model files", "AllModels", delegate { selectedOnly.Checked = false; }); filters.Controls.Add(all);
        var refresh = Button("Refresh model list", "RefreshModels", delegate { StartIndex(); }); filters.Controls.Add(refresh);
        layout.Controls.Add(filters, 0, 0);
        animationStrip.Dock = Forms.DockStyle.Fill; animationStrip.AutoSize = true; animationStrip.ColumnCount = 1; animationStrip.RowCount = 2;
        animationStrip.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        animationStrip.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        animationStrip.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        var animationTools = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, WrapContents = true };
        animationTools.Controls.Add(new Forms.Label { Text = "Animation", AutoSize = true, Margin = new Forms.Padding(3, 7, 3, 3) });
        clipBox.Width = 260; clipBox.DropDownStyle = Forms.ComboBoxStyle.DropDownList; clipBox.Name = "AnimationClip"; clipBox.AccessibleName = "Animation clip";
        clipBox.AccessibleDescription = "Same-container NSBCA clips; smooth SRT sampling at the measured source rate (stepped mode optional). Rest is the default.";
        animationTools.Controls.Add(clipBox);
        playAnimation.Text = "Play"; playAnimation.Name = "PlayAnimation"; playAnimation.AutoSize = true; animationTools.Controls.Add(playAnimation);
        slowerAnimation.Text = "Slower"; slowerAnimation.Name = "SlowerAnimation"; slowerAnimation.AutoSize = true; animationTools.Controls.Add(slowerAnimation);
        normalAnimation.Text = "Normal"; normalAnimation.Name = "NormalAnimation"; normalAnimation.AutoSize = true; animationTools.Controls.Add(normalAnimation);
        fasterAnimation.Text = "Faster"; fasterAnimation.Name = "FasterAnimation"; fasterAnimation.AutoSize = true; animationTools.Controls.Add(fasterAnimation);
        animationSpeed.AutoSize = true; animationSpeed.Margin = new Forms.Padding(4, 8, 4, 4); animationSpeed.Name = "AnimationSpeed"; animationSpeed.Text = "1x"; animationTools.Controls.Add(animationSpeed);
        advancedAnimationToggle.Text = "Advanced..."; advancedAnimationToggle.Name = "AdvancedAnimation"; advancedAnimationToggle.AutoSize = true; animationTools.Controls.Add(advancedAnimationToggle);
        animationStrip.Controls.Add(animationTools, 0, 0);
        advancedAnimationPanel.Dock = Forms.DockStyle.Fill; advancedAnimationPanel.AutoSize = true; advancedAnimationPanel.Visible = false;
        advancedAnimationPanel.Name = "AnimationAdvancedPanel"; advancedAnimationPanel.ColumnCount = 1; advancedAnimationPanel.RowCount = 2;
        advancedAnimationPanel.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        advancedAnimationPanel.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        advancedAnimationPanel.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        var advancedAnimationTools = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true };
        advancedAnimationTools.Controls.Add(new Forms.Label { Text = "Source frame (starts at 0)", AutoSize = true, Margin = new Forms.Padding(3, 7, 3, 3) });
        animationFrame.Minimum = 0; animationFrame.Width = 70; animationFrame.Name = "AnimationFrame"; advancedAnimationTools.Controls.Add(animationFrame);
        animationSampleRate.AutoSize = true; animationSampleRate.Margin = new Forms.Padding(12, 8, 3, 4); animationSampleRate.Name = "AnimationSampleRate"; advancedAnimationTools.Controls.Add(animationSampleRate);
        smoothMotionToggle.Text = "Smooth motion"; smoothMotionToggle.Name = "SmoothMotion"; smoothMotionToggle.AccessibleName = "Smooth motion";
        smoothMotionToggle.Checked = smoothMotion; smoothMotionToggle.AutoSize = true; smoothMotionToggle.Margin = new Forms.Padding(12, 7, 3, 3);
        smoothMotionToggle.CheckedChanged += delegate { if (changing) return; SmoothMotion = smoothMotionToggle.Checked; };
        advancedAnimationTools.Controls.Add(smoothMotionToggle);
        advancedAnimationPanel.Controls.Add(advancedAnimationTools, 0, 0);
        animationDetails.AutoSize = true; animationDetails.MaximumSize = new System.Drawing.Size(950, 0); animationDetails.Name = "AnimationDetails";
        advancedAnimationPanel.Controls.Add(animationDetails, 0, 1);
        animationStrip.Controls.Add(advancedAnimationPanel, 0, 1);
        animationStrip.Enabled = false;
        layout.Controls.Add(animationStrip, 0, 1);
        choices.Dock = Forms.DockStyle.Fill; choices.Name = "ModelSource"; choices.HorizontalScrollbar = true; choices.IntegralHeight = false;
        choices.AccessibleName = "Model files";
        canvas.Dock = Forms.DockStyle.Fill; canvas.BackColor = System.Drawing.Color.FromArgb(28, 32, 42); layout.Controls.Add(canvas, 0, 2);
        var tools = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, WrapContents = true };
        load.Text = "Retry model"; load.Name = "LoadModel"; load.AutoSize = true; load.Enabled = false; load.Click += delegate { StartPreview(false); };
        rebuild.Text = "Rebuild derived cache"; rebuild.Name = "RebuildModel"; rebuild.AutoSize = true; rebuild.Enabled = false; rebuild.Click += delegate { StartPreview(true); };
        cancel.Text = "Cancel"; cancel.Name = "CancelModel"; cancel.AutoSize = true; cancel.Enabled = false; cancel.Click += delegate { CancelPending(); };
        tools.Controls.Add(load); tools.Controls.Add(cancel);
        tools.Controls.Add(Button("Fit", "FitModel", delegate { Fit(); }));
        tools.Controls.Add(Button("Reset", "ResetModel", delegate { ResetCamera(); }));
        dsScreenToggle.Text = "DS screen (256x192)"; dsScreenToggle.Name = "DsScreenToggle"; dsScreenToggle.AccessibleName = "Authentic DS screen";
        dsScreenToggle.Checked = dsScreen; dsScreenToggle.AutoSize = true;
        dsScreenToggle.CheckedChanged += delegate { if (changing) return; DsScreen = dsScreenToggle.Checked; };
        tools.Controls.Add(dsScreenToggle);
        tools.Controls.Add(Button("Rotate left", "RotateModel", delegate { Orbit(-0.3, 0); }));
        tools.Controls.Add(Button("+", "ZoomModelIn", delegate { Zoom(0.85); }));
        tools.Controls.Add(Button("-", "ZoomModelOut", delegate { Zoom(1.15); }));
        status.AutoSize = true; status.MaximumSize = new System.Drawing.Size(950, 0); SetStatus("Indexing is on demand. Derived 3D previews are never native picks or replacement/export assets.");
        tools.SetFlowBreak(tools.Controls[tools.Controls.Count - 1], true); tools.Controls.Add(status); layout.Controls.Add(tools, 0, 3);
        provenance.Multiline = true; provenance.ReadOnly = true; provenance.ScrollBars = Forms.ScrollBars.Both; provenance.WordWrap = false;
        provenance.Dock = Forms.DockStyle.Fill; provenance.Name = "ModelProvenance"; provenance.Font = new Font(System.Drawing.FontFamily.GenericMonospace, 8); provenance.Height = 150;
        detailTools.Dock = Forms.DockStyle.Top; detailTools.AutoSize = true; detailTools.Controls.Add(rebuild);
        var details = new Forms.Panel { Dock = Forms.DockStyle.Fill, Height = 185, AutoSize = true };
        details.Controls.Add(provenance); details.Controls.Add(detailTools);
        layout.Controls.Add(details, 0, 4);
        var split = new Forms.SplitContainer { Width = 900, Dock = Forms.DockStyle.Fill, SplitterDistance = 300 };
        split.Panel1.Controls.Add(choices); split.Panel2.Controls.Add(layout); Controls.Add(split);
        searchTimer.Interval = 200; searchTimer.Tick += delegate { searchTimer.Stop(); Filter(); };
        query.TextChanged += delegate {
            if (changing) return;
            if (!indexing) CancelPending(); searchTimer.Stop(); searchTimer.Start();
            if (QueryChanged != null) QueryChanged(query.Text);
        };
        selectedOnly.CheckedChanged += delegate { if (changing) return; if (!indexing) CancelPending(); Filter(); };
        choices.SelectedIndexChanged += delegate
        {
            if (changing) return;
            PreviewSelection();
        };
        changingClip = true;
        try { clipBox.Items.Add(RestClipLabel); clipBox.SelectedIndex = 0; }
        finally { changingClip = false; }
        clipBox.SelectedIndexChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { SelectClipIndex(clipBox.SelectedIndex - 1); }); };
        playAnimation.Click += delegate { GuardAnimation(delegate { if (animating) PauseAnimation(); else StartAnimation(); }); };
        slowerAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(animationSpeedFactor * 0.5); }); };
        normalAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(1.0); }); };
        fasterAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(animationSpeedFactor * 2); }); };
        advancedAnimationToggle.Click += delegate { GuardAnimation(ToggleAdvancedAnimation); };
        animationFrame.ValueChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { ShowAnimationFrame((int)animationFrame.Value); }); };
        animationTimer.Interval = 33; animationTimer.Tick += delegate { GuardAnimation(AdvanceAnimation); };
    }
    static Forms.Button Button(string text, string name, EventHandler action)
    {
        var button = new Forms.Button { Text = text, Name = name, AutoSize = true }; button.Click += action; return button;
    }
    // Every status write goes through here so the animation suffix can be appended without disturbing
    // the existing base sentences. With no clips the suffix is empty and status is byte-identical.
    void SetStatus(string text)
    {
        statusBase = text;
        status.Text = text + AnimationStatusSuffix();
    }
    // UI event handlers must never let an exception escape.
    void GuardAnimation(Action action)
    {
        try { action(); }
        catch (Exception error) { LastError = error.Message; SetStatus("Animation error: " + error.Message); }
    }
    void Ui(int request, Action action)
    {
        if (disposed || IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(delegate { if (!disposed && !IsDisposed && request == version) action(); })); }
        catch (InvalidOperationException) { }
    }
    void ClearScene()
    {
        CurrentResult = null; CurrentContext = null; provenance.Clear();
        if (viewport != null) viewport.Children.Clear();
        ResetAnimationState();
    }
    public void CancelPending()
    {
        version++;
        if (cancellation != null) { try { cancellation.Cancel(); } catch (ObjectDisposedException) { } cancellation = null; }
        IsBusy = false; indexing = false; cancel.Enabled = false; LastError = null; ClearScene();
        load.Enabled = rebuild.Enabled = !disposed && choices.SelectedItem != null;
        SetStatus("Cancelled/selection changed. No stale model is displayed.");
    }
    public void Suspend()
    {
        active = false; searchTimer.Stop(); StopAnimationTimer(); UpdateAnimationControls();
        if (IsBusy) CancelPending();
    }
    public void SetSelectedAsset(string id)
    {
        if (SelectedAssetId == id) return;
        SelectedAssetId = id;
        if (selectedOnly.Checked) { if (!indexing) CancelPending(); Filter(); }
    }
    public void UseSelectedTextureOnly(bool value) { selectedOnly.Checked = value; }
    public void Activate(string selectedAsset)
    {
        active = true;
        SetSelectedAsset(selectedAsset);
        if (index == null && !IsBusy) StartIndex();
        else if (index != null && !IsBusy && CurrentResult == null) PreviewSelection();
    }
    public void StartIndex()
    {
        CancelPending(); index = null; Filter();
        int request = version; var source = new CancellationTokenSource(); cancellation = source;
        IsBusy = true; indexing = true; cancel.Enabled = true; load.Enabled = rebuild.Enabled = false;
        SetStatus("Loading - discovering model files. No models are being converted yet.");
        Interlocked.Increment(ref activeWorkers);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                var ready = resources.BuildIndex(source.Token, message => Ui(request, delegate { SetStatus(message); }));
                Ui(request, delegate { index = ready; IsBusy = false; indexing = false; cancel.Enabled = false; Filter(); });
            }
            catch (OperationCanceledException) { Ui(request, delegate { IsBusy = false; indexing = false; cancel.Enabled = false; SetStatus("Model indexing cancelled."); }); }
            catch (Exception error) { Ui(request, delegate { IsBusy = false; indexing = false; cancel.Enabled = false; LastError = error.Message; SetStatus("Preview unavailable: model list could not load. " + error.Message); }); }
            finally { source.Dispose(); Interlocked.Decrement(ref activeWorkers); }
        });
    }
    void Filter(string contextId = null)
    {
        if (disposed) return;
        string text = query.Text.Trim();
        changing = true;
        try
        {
            choices.BeginUpdate(); choices.Items.Clear();
            if (index != null)
                foreach (var context in index.Contexts)
                    if ((!selectedOnly.Checked || SelectedAssetId != null && context.AssetIds.Contains(SelectedAssetId)) &&
                        (text == "" || context.Source.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || context.OriginalId.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0))
                        choices.Items.Add(context);
            choices.SelectedIndex = choices.Items.Count == 0 ? -1 : 0;
            if (contextId != null)
                foreach (DqixModelContext context in choices.Items)
                    if (context.Id == contextId) { choices.SelectedItem = context; break; }
            choices.EndUpdate();
        }
        finally { changing = false; }
        load.Enabled = rebuild.Enabled = choices.SelectedItem != null && !IsBusy;
        if (index != null)
        {
            int verified = index.Contexts.Count(c => c.LastDisposition.StartsWith("Verified", StringComparison.Ordinal));
            int unavailable = index.Contexts.Count(c => c.LastDisposition.StartsWith("Unavailable", StringComparison.Ordinal));
            SetStatus(choices.Items.Count + " visible / " + index.Contexts.Count + " model files. Requested previews: " +
                verified + " with all textures, " + unavailable + " unavailable. Unopened files are not verified previews. Selecting a file starts its preview.");
        }
        if (!indexing) PreviewSelection();
    }
    void PreviewSelection()
    {
        if (choices.SelectedItem == null) { CancelPending(); SetStatus("No model selected. No model preview is displayed."); return; }
        if (active) StartPreview(false);
        else load.Enabled = rebuild.Enabled = !IsBusy;
    }
    public void SelectContext(string contextId)
    {
        if (index == null) throw new InvalidOperationException("Wait for model index.");
        var selected = index.Contexts.Single(c => c.Id == contextId);
        bool queryChanged = query.Text != "";
        changing = true;
        try { selectedOnly.Checked = false; query.Clear(); searchTimer.Stop(); }
        finally { changing = false; }
        if (queryChanged && QueryChanged != null) QueryChanged(query.Text);
        Filter(selected.Id);
    }
    public void PreviewOriginalId(string originalId)
    {
        if (index == null) throw new InvalidOperationException("Wait for model index.");
        var matches = index.Contexts.Where(c => c.OriginalId == originalId).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Model source identity is absent or ambiguous; choose its explicit context.");
        SelectContext(matches[0].Id);
        if (!active) StartPreview(false);
    }
    public void StartPreview(bool forceRebuild)
    {
        var selected = choices.SelectedItem as DqixModelContext;
        if (selected == null) throw new InvalidOperationException("Choose an explicit model source.");
        CancelPending(); int request = version; var source = new CancellationTokenSource(); cancellation = source;
        IsBusy = true; cancel.Enabled = true; load.Enabled = rebuild.Enabled = false;
        SetStatus("Loading - checking one model file and its original textures...");
        Interlocked.Increment(ref activeWorkers);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                var result = resources.Load(selected, forceRebuild, source.Token, message => Ui(request, delegate { SetStatus(message); }));
                Ui(request, delegate
                {
                    try
                    {
                        Present(result); CurrentContext = selected; CurrentResult = result; selected.LastDisposition = result.Disposition;
                        PrepareAnimation();
                        provenance.Text = result.Provenance; LastError = null;
                        SetStatus((result.TexturedMaterials + result.FlatColorMaterials < result.Mesh.Parts.Count ? "Some textures unavailable - pink surfaces have no verified original texture. " : "Preview only - ") +
                            "Drag to rotate, scroll to zoom. Static approximation; exports use original PNGs. See Details for verification and limitations.");
                    }
                    catch (Exception error) { ClearScene(); LastError = error.Message; SetStatus("Preview unavailable: " + error.Message); selected.LastDisposition = "Unavailable renderer"; }
                    IsBusy = false; cancel.Enabled = false; load.Enabled = rebuild.Enabled = true;
                });
            }
            catch (OperationCanceledException) { Ui(request, delegate { IsBusy = false; cancel.Enabled = false; load.Enabled = rebuild.Enabled = true; SetStatus("Model preview cancelled."); }); }
            catch (Exception error)
            {
                Ui(request, delegate
                {
                    ClearScene(); selected.LastDisposition = "Unavailable: " + error.Message; LastError = error.Message;
                    SetStatus("Preview unavailable — " + error.Message);
                    provenance.Text = selected.Source + Environment.NewLine + selected.SourcePath + Environment.NewLine +
                        "Native identity: " + selected.NativeSHA256 + Environment.NewLine + error.Message + Environment.NewLine + DqixModelResources.Limitations;
                    IsBusy = false; cancel.Enabled = false; load.Enabled = rebuild.Enabled = true;
                });
            }
            finally { source.Dispose(); Interlocked.Decrement(ref activeWorkers); }
        });
    }
    void EnsureLegacyRenderer()
    {
        if (host != null) return;
        host = new ElementHost { Dock = Forms.DockStyle.Fill, Name = "ModelElementHost" };
        wpf = new System.Windows.Controls.Grid { Background = new SolidColorBrush(Color.FromRgb(28, 32, 42)) };
        viewport = new Viewport3D(); wpf.Children.Add(viewport); host.Child = wpf; canvas.Controls.Add(host);
        camera = new PerspectiveCamera { FieldOfView = 45 }; viewport.Camera = camera;
        wpf.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e) { dragging = true; lastMouse = e.GetPosition(wpf); wpf.CaptureMouse(); };
        wpf.MouseLeftButtonUp += delegate { dragging = false; wpf.ReleaseMouseCapture(); };
        wpf.MouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!dragging) return;
            var p = e.GetPosition(wpf); Orbit((p.X - lastMouse.X) * 0.01, (p.Y - lastMouse.Y) * 0.01); lastMouse = p;
        };
        wpf.MouseWheel += delegate(object sender, System.Windows.Input.MouseWheelEventArgs e) { Zoom(e.Delta > 0 ? 0.85 : 1.15); };
    }
    void EnsureSoftwareRenderer()
    {
        if (surface != null) return;
        surface = new Forms.PictureBox { Dock = Forms.DockStyle.Fill, Name = "ModelSurface", SizeMode = Forms.PictureBoxSizeMode.Normal,
            BackColor = System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB) };
        surface.MouseDown += delegate(object sender, Forms.MouseEventArgs e) { dragging = true; lastMouse = new System.Windows.Point(e.X, e.Y); surface.Capture = true; };
        surface.MouseUp += delegate { dragging = false; surface.Capture = false; };
        surface.MouseMove += delegate(object sender, Forms.MouseEventArgs e)
        {
            if (!dragging) return;
            Orbit((e.X - lastMouse.X) * 0.01, (e.Y - lastMouse.Y) * 0.01); lastMouse = new System.Windows.Point(e.X, e.Y);
        };
        surface.MouseWheel += delegate(object sender, Forms.MouseEventArgs e) { Zoom(e.Delta > 0 ? 0.85 : 1.15); };
        surface.Resize += delegate { RelayoutSurface(); };
        canvas.Controls.Add(surface);
    }
    DqixModelCamera BuildCamera()
    {
        return new DqixModelCamera { Center = center, Radius = radius, Distance = distance, Yaw = yaw, Pitch = pitch };
    }
    double Aspect()
    {
        if (legacyWpf) return host == null ? 1 : Math.Max(0.1, host.Width / (double)Math.Max(1, host.Height));
        if (dsScreen || surface == null || surface.ClientSize.Width <= 0 || surface.ClientSize.Height <= 0) return ScreenWidth / (double)ScreenHeight;
        return Math.Max(0.1, surface.ClientSize.Width / (double)Math.Max(1, surface.ClientSize.Height));
    }
    DqixModelTexture PartTexture(DqixModelPart part)
    {
        DqixModelTexture texture;
        return partTextures.TryGetValue(part.MaterialIndex, out texture) ? texture : null;
    }
    void RelayoutSurface()
    {
        if (surface == null) return;
        if (surface.ClientSize.Width <= 0 || surface.ClientSize.Height <= 0) return;
        if (CurrentResult != null) RenderSoftwareFrame(CurrentResult);
    }
    void RenderSoftwareFrame(DqixModelResult result)
    {
        if (surface == null || result == null) return;
        Bitmap bitmap;
        if (dsScreen)
        {
            // Render at the DS native resolution, then upscale only for display.
            if (frame == null) frame = new DqixModelFrame(ScreenWidth, ScreenHeight, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            var native = new DqixModelFrame(frame.Width, frame.Height, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            LastRenderedTriangles = DqixModelRasterizer.Render(native, BuildCamera(), result.Mesh.Parts, PartTexture, raster, CancellationToken.None);
            bitmap = Upscale(native);
        }
        else
        {
            // Full surface resolution, for a bigger/easier view.
            int width = surface.ClientSize.Width, height = surface.ClientSize.Height;
            if (width <= 0 || height <= 0) return;
            var full = new DqixModelFrame(width, height, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            LastRenderedTriangles = DqixModelRasterizer.Render(full, BuildCamera(), result.Mesh.Parts, PartTexture, raster, CancellationToken.None);
            bitmap = full.ToBitmap();
        }
        Bitmap previous = surfaceBitmap; surfaceBitmap = bitmap; surface.Image = bitmap;
        if (previous != null) previous.Dispose();
    }
    // Nearest-neighbour integer upscale, centred, so the displayed pixels stay square and chunky like
    // the DS panel. No filtering is introduced between the rendered frame and the screen.
    Bitmap Upscale(DqixModelFrame native)
    {
        int width = surface.ClientSize.Width, height = surface.ClientSize.Height;
        if (width <= 0 || height <= 0) { width = native.Width; height = native.Height; }
        int scale = Math.Max(1, Math.Min(width / native.Width, height / native.Height));
        int drawWidth = native.Width * scale, drawHeight = native.Height * scale;
        var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB));
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.SmoothingMode = SmoothingMode.None;
            using (var source = native.ToBitmap())
                graphics.DrawImage(source, new System.Drawing.Rectangle((width - drawWidth) / 2, (height - drawHeight) / 2, drawWidth, drawHeight),
                    0, 0, native.Width, native.Height, GraphicsUnit.Pixel);
        }
        return bitmap;
    }
    void Present(DqixModelResult result)
    {
        var bounds = result.Mesh.Bounds;
        center = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        radius = Math.Max(0.01, new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ).Length / 2);
        LastRenderedTriangles = result.Mesh.Triangles;
        if (legacyWpf) { PresentLegacy(result); return; }
        try { PresentSoftware(result); }
        catch (Exception)
        {
            // A software-renderer fault must never blank the Models tab; fall back to the retained WPF path.
            legacyWpf = true;
            if (surface != null) { canvas.Controls.Remove(surface); surface.Dispose(); surface = null; }
            PresentLegacy(result);
        }
    }
    void PresentLegacy(DqixModelResult result)
    {
        EnsureLegacyRenderer(); viewport.Children.Clear();
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(150, 150, 150)));
        group.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-1, -2, -3)));
        // Opaque before alpha is only a display aid; general DS transparency sorting is not claimed.
        foreach (var part in result.Mesh.Parts.OrderBy(p => p.HasAlpha))
        {
            var mesh = new MeshGeometry3D { Positions = new Point3DCollection(part.Positions),
                TriangleIndices = new Int32Collection(part.Indices),
                TextureCoordinates = part.HasTextureCoordinates ? new PointCollection(part.UV) : new PointCollection() };
            System.Windows.Media.Brush brush = part.HasFlatColor
                ? new SolidColorBrush(Color.FromRgb((byte)part.FlatR, (byte)part.FlatG, (byte)part.FlatB))
                : new SolidColorBrush(Color.FromRgb(230, 65, 175));
            if (part.HasTextureCoordinates && part.TexturePath != null)
            {
                DqixViewerStartup.NoLinks(part.TexturePath);
                DqixModelResources.Check(DqixModelResources.Hash(part.TexturePath, CancellationToken.None) == part.TextureSHA256, "Derived texture changed before display.");
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                using (var stream = new FileStream(part.TexturePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                { image.StreamSource = stream; image.EndInit(); }
                image.Freeze();
                brush = new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1),
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect(0, 0, 1, 1), Stretch = Stretch.Fill, TileMode = TileMode.None };
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
            }
            var material = new DiffuseMaterial(brush);
            group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
        }
        viewport.Children.Add(new ModelVisual3D { Content = group });
        while (wpf.Children.Count > 1) wpf.Children.RemoveAt(1);
        wpf.Children.Add(new TextBlock { Text = "Preview only - static model. Pink = unavailable original texture.\nExports use original PNGs; limitations and exact bindings are in Details.",
            Foreground = System.Windows.Media.Brushes.White, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8),
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
        LastRenderedTriangles = result.Mesh.Triangles; ResetCamera();
    }
    void PresentSoftware(DqixModelResult result)
    {
        EnsureSoftwareRenderer();
        if (frame == null) frame = new DqixModelFrame(ScreenWidth, ScreenHeight, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        partTextures.Clear();
        foreach (var part in result.Mesh.Parts)
        {
            if (!part.HasTextureCoordinates || part.TexturePath == null) continue;
            DqixViewerStartup.NoLinks(part.TexturePath);
            DqixModelResources.Check(DqixModelResources.Hash(part.TexturePath, CancellationToken.None) == part.TextureSHA256, "Derived texture changed before display.");
            partTextures[part.MaterialIndex] = DqixModelTexture.FromFile(part.TexturePath);
        }
        Fit();
        RenderSoftwareFrame(result);
    }
    void UpdateCamera()
    {
        if (radius <= 0) return;
        if (legacyWpf)
        {
            if (camera == null) return;
            var offset = new Vector3D(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch)) * distance;
            camera.Position = center + offset; camera.LookDirection = -offset; camera.UpDirection = new Vector3D(0, 1, 0);
            camera.NearPlaneDistance = radius * 0.01; camera.FarPlaneDistance = radius * 100;
        }
        else if (CurrentResult != null && frame != null) RenderSoftwareFrame(CurrentResult);
    }
    public void Orbit(double horizontal, double vertical) { yaw += horizontal; pitch = Math.Max(-1.4, Math.Min(1.4, pitch + vertical)); UpdateCamera(); }
    public void Zoom(double factor) { if (radius <= 0) return; distance = Math.Max(radius * 1.1, Math.Min(radius * 20, distance * factor)); UpdateCamera(); }
    public void Fit()
    {
        if (radius <= 0) return;
        double aspect = Aspect();
        distance = radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, aspect))) * 1.1; UpdateCamera();
    }
    public void ResetCamera() { yaw = 0.5; pitch = 0.15; Fit(); }
    public string CapturePreview(string fileName)
    {
        int width, height;
        if (legacyWpf) { width = wpf == null ? 0 : (int)wpf.ActualWidth; height = wpf == null ? 0 : (int)wpf.ActualHeight; }
        else if (dsScreen) { width = ScreenWidth; height = ScreenHeight; }
        else { width = surface == null ? 0 : surface.ClientSize.Width; height = surface == null ? 0 : surface.ClientSize.Height; }
        DqixModelResources.Check(width > 0 && height > 0 && width <= 4096 && height <= 4096, "Capture dimensions unavailable.");
        return CaptureFrame(fileName, width, height);
    }
    public string CaptureFrame(string fileName, int width, int height)
    {
        if (CurrentResult == null) throw new InvalidOperationException("No verified embedded preview.");
        DqixModelResources.Check(fileName == Path.GetFileName(fileName) && fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase), "Capture requires a PNG basename.");
        DqixModelResources.Check(width > 0 && height > 0 && width <= 4096 && height <= 4096, "Capture dimensions unavailable.");
        string directory = DqixModelResources.LocalPath(options.Workspace, Path.Combine(options.CacheDirectory, "captures"));
        DqixViewerStartup.PrivateDirectory(directory);
        string path = DqixModelResources.LocalPath(directory, fileName);
        if (legacyWpf) return CaptureLegacy(path, width, height);
        var target = new DqixModelFrame(width, height, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        LastRenderedTriangles = DqixModelRasterizer.Render(target, BuildCamera(), CurrentResult.Mesh.Parts, PartTexture, raster, CancellationToken.None);
        var pixels = target.Pixels; int foreground = 0;
        for (int i = Math.Min(80, height) * width * 4; i < pixels.Length; i += 4)
            if (pixels[i] != (byte)raster.BackgroundB || pixels[i + 1] != (byte)raster.BackgroundG || pixels[i + 2] != (byte)raster.BackgroundR) foreground++;
        DqixModelResources.Check(foreground > 100, "Embedded render has no meaningful geometry foreground.");
        using (var bitmap = target.ToBitmap()) bitmap.Save(path, ImageFormat.Png);
        return path;
    }
    string CaptureLegacy(string path, int width, int height)
    {
        if (viewport == null) throw new InvalidOperationException("No verified embedded preview.");
        wpf.UpdateLayout();
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(wpf);
        var pixels = new byte[width * height * 4]; image.CopyPixels(pixels, width * 4, 0); int foreground = 0;
        for (int i = Math.Min(80, height) * width * 4; i < pixels.Length; i += 4)
            if (pixels[i] != 42 || pixels[i + 1] != 32 || pixels[i + 2] != 28) foreground++;
        DqixModelResources.Check(foreground > 100, "Embedded render has no meaningful geometry foreground.");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(path)) encoder.Save(stream);
        return path;
    }
    // ---- Animation strip (section 5) ----
    public IReadOnlyList<DqixModelClip> Clips
    {
        get
        {
            var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
            return mesh == null ? NoClips : (IReadOnlyList<DqixModelClip>)mesh.Clips;
        }
    }
    public double AnimationTime { get { return clipIndex < 0 ? 0.0 : clipTime; } }
    public int AnimationFrame
    {
        get
        {
            var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
            if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) return 0;
            var clip = mesh.Clips[clipIndex];
            int frames = DqixModelSkin.Frames(clip);
            double rate = DqixModelSkin.SampleRate(clip);
            if (frames <= 1 || rate == 0) return 0;
            return QuantizeFrame(clipTime, rate, frames);
        }
    }
    public bool IsAnimating { get { return animating; } }
    // Smooth sampling interpolates between the clip's linear source keys; cleared, it reproduces the
    // raw step samples. Display-side only: changing it never alters clip selection, the current time
    // or playback state, and the static (no clip) path never evaluates a pose.
    public bool SmoothMotion
    {
        get { return smoothMotion; }
        set
        {
            if (smoothMotion == value) return;
            smoothMotion = value;
            if (smoothMotionToggle.Checked != value) smoothMotionToggle.Checked = value;
            ReposeSmoothMotion();
        }
    }
    public bool SelectClip(string name)
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || name == null) return false;
        for (int i = 0; i < mesh.Clips.Count; i++)
            if (string.Equals(mesh.Clips[i].Name, name, StringComparison.Ordinal))
            {
                SelectClipIndex(i);
                return true;
            }
        return false;
    }
    public void ClearClip() { SelectClipIndex(-1); }
    public void PlayAnimation(string name)
    {
        // Resuming the clip that is already selected must not rewind it; only a different clip is
        // selected (which starts that clip at its own zero).
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        bool selected = mesh != null && clipIndex >= 0 && clipIndex < mesh.Clips.Count &&
            string.Equals(mesh.Clips[clipIndex].Name, name, StringComparison.Ordinal);
        if (!selected && !SelectClip(name)) throw new InvalidDataException("No such animation clip: " + name);
        StartAnimation();
    }
    public void PauseAnimation()
    {
        StopAnimationTimer();
        UpdateAnimationControls();
        SetStatus(statusBase);
    }
    public void ShowAnimationFrame(int frame)
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count)
            throw new InvalidOperationException("Select an animation clip before showing a frame.");
        var clip = mesh.Clips[clipIndex];
        int frames = DqixModelSkin.Frames(clip);
        DqixModelResources.Check(frame >= 0 && frame < frames, "Animation frame bound.");
        double rate = DqixModelSkin.SampleRate(clip);
        StopAnimationTimer();
        clipTime = rate > 0 ? frame / rate : 0;
        if (Poseable(mesh)) ApplyPose(clipIndex, clipTime);
        lastQuantizedFrame = frames <= 1 || rate == 0 ? 0 : frame;
        SyncFrameStepper(frame, frames);
        UpdateAnimationControls();
        SetStatus(statusBase);
    }
    public string CaptureFrameAt(string fileName, int width, int height, double seconds)
    {
        DqixModelResources.Check(CurrentResult != null, "No verified embedded preview.");
        DqixModelResources.Check(clipIndex >= 0, "Select an animation clip before capturing a clip frame.");
        DqixModelResources.Check(!double.IsNaN(seconds) && !double.IsInfinity(seconds) && seconds >= 0, "Animation capture time bound.");
        var mesh = CurrentResult.Mesh;
        DqixModelResources.Check(DqixModelSkin.Supported(mesh), "Skeletal pose is unavailable for this scene.");
        int priorIndex = clipIndex;
        double priorTime = clipTime;
        bool wasAnimating = animating;
        animationTimer.Stop();
        try
        {
            DqixModelSkin.Pose(mesh, priorIndex, seconds, smoothMotion);
            if (!legacyWpf) RenderSoftwareFrame(CurrentResult);
            return CaptureFrame(fileName, width, height);
        }
        finally
        {
            DqixModelSkin.Pose(mesh, priorIndex, priorTime, smoothMotion);
            lastQuantizedFrame = CurrentFrame(mesh);
            if (!legacyWpf) RenderSoftwareFrame(CurrentResult);
            animating = wasAnimating;
            if (wasAnimating) animationTimer.Start();
            UpdateAnimationControls();
        }
    }
    static int QuantizeFrame(double time, double rate, int frames)
    {
        int frame = (int)Math.Floor(time * rate + 1e-6);
        if (frame < 0) return 0;
        return frame > frames - 1 ? frames - 1 : frame;
    }
    static string DurationText(double seconds) { return seconds.ToString("0.###", CultureInfo.InvariantCulture); }
    static string NumberText(double value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }
    static string ClipLabel(DqixModelClip clip)
    {
        return clip.Name + " (" + DqixModelSkin.Frames(clip) + " frames, " + DurationText(clip.Duration) + " s)";
    }
    bool Poseable(DqixModelMesh mesh) { return mesh != null && !legacyWpf && DqixModelSkin.Supported(mesh); }
    int CurrentFrame(DqixModelMesh mesh)
    {
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) return 0;
        var clip = mesh.Clips[clipIndex];
        int frames = DqixModelSkin.Frames(clip);
        double rate = DqixModelSkin.SampleRate(clip);
        if (frames <= 1 || rate == 0) return 0;
        return QuantizeFrame(clipTime, rate, frames);
    }
    void StopAnimationTimer()
    {
        try { animationTimer.Stop(); } catch (ObjectDisposedException) { }
        animating = false;
    }
    void RenderPose()
    {
        if (legacyWpf || CurrentResult == null) return;
        RenderSoftwareFrame(CurrentResult);
    }
    void ApplyPose(int index, double seconds)
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null) return;
        if (index < 0) RestoreRestPose(mesh); else DqixModelSkin.Pose(mesh, index, seconds, smoothMotion);
        RenderPose();
    }
    // Re-evaluates the frame that is already shown after the sampling mode changes, without touching
    // clipIndex, clipTime or the timer. At rest (or with no clip) there is no pose to rebuild.
    void ReposeSmoothMotion()
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || disposed || IsDisposed) return;
        if (clipIndex >= 0 && clipIndex < mesh.Clips.Count && Poseable(mesh)) ApplyPose(clipIndex, clipTime);
        UpdateAnimationDetails(mesh);
        SetStatus(statusBase);
    }
    string AnimationStatusSuffix()
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || mesh.Clips.Count == 0) return "";
        string text = " " + mesh.Clips.Count + " same-container clips (" + (smoothMotion ? "smooth" : "stepped") + " at source rate; approximate timing).";
        if (!Poseable(mesh)) return text + " Pose playback is unavailable for this scene; showing the rest pose.";
        if (clipIndex < 0 || clipIndex >= mesh.Clips.Count) return text;
        var clip = mesh.Clips[clipIndex];
        int frames = DqixModelSkin.Frames(clip);
        return text + (animating ? " Playing '" : " Showing '") + clip.Name + "' (frame " + CurrentFrame(mesh) + "/" + frames + ").";
    }
    void CaptureRestPose(DqixModelMesh mesh)
    {
        if (mesh == null || mesh.Parts == null) { restPositions = null; return; }
        restPositions = new Point3D[mesh.Parts.Count][];
        for (int i = 0; i < mesh.Parts.Count; i++)
        {
            var positions = mesh.Parts[i] == null ? null : mesh.Parts[i].Positions;
            if (positions == null) { restPositions[i] = new Point3D[0]; continue; }
            var copy = new Point3D[positions.Count];
            for (int j = 0; j < positions.Count; j++) copy[j] = positions[j];
            restPositions[i] = copy;
        }
    }
    void RestoreRestPose(DqixModelMesh mesh)
    {
        if (mesh == null || mesh.Parts == null || restPositions == null) return;
        int parts = Math.Min(mesh.Parts.Count, restPositions.Length);
        for (int i = 0; i < parts; i++)
        {
            var positions = mesh.Parts[i] == null ? null : mesh.Parts[i].Positions;
            var saved = restPositions[i];
            if (positions == null || saved == null) continue;
            int length = Math.Min(positions.Count, saved.Length);
            for (int j = 0; j < length; j++) positions[j] = saved[j];
        }
    }
    void ToggleAdvancedAnimation()
    {
        advancedAnimationPanel.Visible = !advancedAnimationPanel.Visible;
        advancedAnimationToggle.Text = advancedAnimationPanel.Visible ? "Hide advanced" : "Advanced...";
    }
    void SetAnimationSpeed(double value)
    {
        if (value < MinAnimationSpeed) value = MinAnimationSpeed;
        if (value > MaxAnimationSpeed) value = MaxAnimationSpeed;
        animationSpeedFactor = value;
        UpdateAnimationControls();
        SetStatus(statusBase);
    }
    void StartAnimation()
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || !Poseable(mesh)) { UpdateAnimationControls(); return; }
        var clip = mesh.Clips[clipIndex];
        int frames = DqixModelSkin.Frames(clip);
        double rate = DqixModelSkin.SampleRate(clip);
        if (frames <= 1 || rate == 0) { UpdateAnimationControls(); SetStatus(statusBase); return; }
        lastQuantizedFrame = CurrentFrame(mesh);
        animating = true;
        animationTimer.Start();
        UpdateAnimationControls();
        SetStatus(statusBase);
    }
    void AdvanceAnimation()
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) { StopAnimationTimer(); UpdateAnimationControls(); return; }
        var clip = mesh.Clips[clipIndex];
        int frames = DqixModelSkin.Frames(clip);
        double rate = DqixModelSkin.SampleRate(clip);
        if (frames <= 1 || rate == 0) return;
        clipTime += animationSpeedFactor * 0.033;
        if (clip.Duration > 0) clipTime %= clip.Duration;
        int frame = QuantizeFrame(clipTime, rate, frames);
        if (frame == lastQuantizedFrame) return;
        lastQuantizedFrame = frame;
        ApplyPose(clipIndex, clipTime);
        SyncFrameStepper(frame, frames);
        SetStatus(statusBase);
    }
    void SelectClipIndex(int index)
    {
        StopAnimationTimer();
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null)
        {
            clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1;
            UpdateAnimationControls(); SetStatus(statusBase); return;
        }
        if (index < 0) index = -1;
        else if (index >= mesh.Clips.Count) index = mesh.Clips.Count - 1;
        clipIndex = index; clipTime = 0; lastQuantizedFrame = -1;
        if (index >= 0 && Poseable(mesh)) { ApplyPose(index, 0); lastQuantizedFrame = CurrentFrame(mesh); }
        else { RestoreRestPose(mesh); RenderPose(); lastQuantizedFrame = 0; }
        SyncComboSelection(index);
        SyncFrameStepper(index < 0 ? 0 : CurrentFrame(mesh), index < 0 ? 0 : DqixModelSkin.Frames(mesh.Clips[index]));
        UpdateAnimationControls();
        SetStatus(statusBase);
    }
    void SyncComboSelection(int index)
    {
        if (disposed || IsDisposed) return;
        int target = index + 1;
        if (clipBox.SelectedIndex == target) return;
        changingClip = true;
        try { if (target >= 0 && target < clipBox.Items.Count) clipBox.SelectedIndex = target; }
        finally { changingClip = false; }
    }
    void SyncFrameStepper(int frame, int frames)
    {
        if (disposed || IsDisposed) return;
        if (frame < 0) frame = 0;
        changingClip = true;
        try
        {
            animationFrame.Maximum = frames > 0 ? frames - 1 : 0;
            if (animationFrame.Value != frame) animationFrame.Value = frame;
        }
        finally { changingClip = false; }
    }
    void UpdateAnimationDetails(DqixModelMesh mesh)
    {
        if (disposed || IsDisposed) return;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count)
        {
            animationDetails.Text = ""; animationSampleRate.Text = "";
            return;
        }
        var clip = mesh.Clips[clipIndex];
        animationDetails.Text = "Clip '" + clip.Name + "': " + DqixModelSkin.Frames(clip) + " frames, " + DurationText(clip.Duration) +
            " s, " + clip.Tracks.Count + " joint track(s). " + (smoothMotion ? "Smooth-sampled" : "Step-sampled") +
            " at the measured source rate; approximate timing, not certified game-time assignment.";
        animationSampleRate.Text = "Source rate " + NumberText(DqixModelSkin.SampleRate(clip)) + "/s";
    }
    void UpdateAnimationControls()
    {
        if (disposed || IsDisposed) return;
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        bool hasClips = mesh != null && mesh.Clips.Count > 0;
        bool poseable = hasClips && Poseable(mesh);
        animationStrip.Enabled = hasClips;
        clipBox.Enabled = hasClips;
        playAnimation.Enabled = poseable;
        playAnimation.Text = animating ? "Pause" : "Play";
        slowerAnimation.Enabled = poseable && animationSpeedFactor > MinAnimationSpeed;
        fasterAnimation.Enabled = poseable && animationSpeedFactor < MaxAnimationSpeed;
        normalAnimation.Enabled = poseable;
        animationFrame.Enabled = poseable && clipIndex >= 0;
        animationSpeed.Text = NumberText(animationSpeedFactor) + "x";
        UpdateAnimationDetails(mesh);
    }
    void PrepareAnimation()
    {
        StopAnimationTimer();
        clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1; restPositions = null;
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh != null) CaptureRestPose(mesh);
        if (disposed || IsDisposed) return;
        changingClip = true;
        try
        {
            clipBox.BeginUpdate();
            clipBox.Items.Clear();
            clipBox.Items.Add(RestClipLabel);
            if (mesh != null) foreach (var clip in mesh.Clips) clipBox.Items.Add(ClipLabel(clip));
            clipBox.SelectedIndex = 0;
            clipBox.EndUpdate();
            animationFrame.Minimum = 0; animationFrame.Maximum = 0; animationFrame.Value = 0;
        }
        finally { changingClip = false; }
        advancedAnimationPanel.Visible = false;
        advancedAnimationToggle.Text = "Advanced...";
        animationSpeedFactor = 1.0;
        UpdateAnimationControls();
    }
    void ResetAnimationState()
    {
        StopAnimationTimer();
        clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1; restPositions = null;
        if (disposed || IsDisposed) return;
        changingClip = true;
        try
        {
            clipBox.BeginUpdate();
            clipBox.Items.Clear();
            clipBox.Items.Add(RestClipLabel);
            clipBox.SelectedIndex = 0;
            clipBox.EndUpdate();
            animationFrame.Minimum = 0; animationFrame.Maximum = 0; animationFrame.Value = 0;
        }
        finally { changingClip = false; }
        advancedAnimationPanel.Visible = false;
        advancedAnimationToggle.Text = "Advanced...";
        animationSpeedFactor = 1.0;
        UpdateAnimationControls();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true; CancelPending(); searchTimer.Dispose();
            animationTimer.Stop(); animationTimer.Dispose(); restPositions = null;
            if (wpf != null) wpf.ReleaseMouseCapture();
            if (viewport != null) viewport.Children.Clear();
            if (host != null) { host.Child = null; host.Dispose(); host = null; }
            if (surfaceBitmap != null) { surfaceBitmap.Dispose(); surfaceBitmap = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            partTextures.Clear(); frame = null;
            CurrentResult = null; index = null;
        }
        base.Dispose(disposing);
    }
}
