using System;

using System.Collections.Generic;

using System.Diagnostics;

using System.Drawing;

using System.Drawing.Drawing2D;

using System.Drawing.Imaging;

using System.Globalization;

using System.IO;

using System.Linq;
using System.Runtime.InteropServices;

using System.Text;

using System.Threading;
using Dqix.ModelSession;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Forms.Integration;

using System.Windows.Media;

using System.Windows.Media.Imaging;

using System.Windows.Media.Media3D;

using Forms = System.Windows.Forms;

using Color = System.Windows.Media.Color;



// Catalog-derived model groups for the Models-tab Filter by control. Categories come from the
// catalog's Category/SourceContextCategory fields and the same source rules used to infer them;
// event models use the existing catalog event_lv5 and btarc CHR source families. A model with no
// admitted catalog row and no source-rule match appears under Unclassified.
public static class DqixModelCatalogGroups
{
    public const string All = "All";
    public const string Effects = "Effects";
    public const string Characters = "Characters";
    public const string Monsters = "Monsters";
    public const string Event = "Event";
    public const string Maps = "Maps / environments";
    public const string UI = "UI";
    public const string Items = "Items & equipment";
    public const string Unclassified = "Unclassified";
    public static readonly string[] Names = { All, Effects, Characters, Monsters, Event, Maps, UI, Items, Unclassified };
    static readonly System.Text.RegularExpressions.Regex EventSource = new System.Text.RegularExpressions.Regex(
        @"^data/(?:event_lv5/|bin/btarc\.nsarc\s*>\s*.*\.chr)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.Compiled);

    static string ForCategory(string category)
    {
        if (String.Equals(category, "Effects", StringComparison.OrdinalIgnoreCase)) return Effects;
        if (String.Equals(category, "Characters", StringComparison.OrdinalIgnoreCase)) return Characters;
        if (String.Equals(category, "Monsters", StringComparison.OrdinalIgnoreCase)) return Monsters;
        if (String.Equals(category, "Environments", StringComparison.OrdinalIgnoreCase)) return Maps;
        if (String.Equals(category, "UI", StringComparison.OrdinalIgnoreCase)) return UI;
        if (String.Equals(category, "Items_Equipment", StringComparison.OrdinalIgnoreCase)) return Items;
        return Unclassified;
    }
    static bool IsEventFamily(DqixCatalogRow row)
    {
        if (row == null) return false;
        string sub = row.Field("SourceContextSubcategory");
        if (String.IsNullOrEmpty(sub)) sub = row.Field("Subcategory");
        return String.Equals(sub, "Event-lv5 CHR model resource family", StringComparison.OrdinalIgnoreCase) ||
            String.Equals(sub, "Battle-archive CHR model resources", StringComparison.OrdinalIgnoreCase);
    }
    public static string GroupOf(DqixModelContext context)
    {
        if (context == null) return Unclassified;
        if (!String.IsNullOrEmpty(context.CatalogGroup)) return context.CatalogGroup;
        string group = null;
        if (context.Records != null)
        {
            foreach (DqixCatalogRow row in context.Records)
            {
                if (IsEventFamily(row)) { group = Event; break; }
                if (group != null && group != Unclassified) continue;
                string category = ForCategory(row.Field("Category"));
                if (category == Unclassified) category = ForCategory(row.Field("SourceContextCategory"));
                if (category != Unclassified) group = category;
            }
        }
        if (group == null || group == Unclassified)
        {
            string source = (context.Source ?? "").Replace('\\', '/');
            if (EventSource.IsMatch(source)) group = Event;
            else
            {
                string hint = DqixTextureCatalog.CategoryHintFromSource(context.Source);
                group = ForCategory(hint);
            }
        }
        context.CatalogGroup = group ?? Unclassified;
        return context.CatalogGroup;
    }
}

// Thumbnail tile size steps for the Models-tab browser. Small is the existing 112x132 tile.
// The image area of the largest step stays at or under the 256 px thumbnail renderer bound,
// so every step asks the cache for a tile at its exact needed size instead of upscaling one.
public static class DqixModelThumbnailSizes
{
    public const int Small = 0, Medium = 1, Large = 2, ExtraLarge = 3;
    public static readonly string[] Names = { "Small", "Medium", "Large", "Extra large" };
    static readonly System.Drawing.Size[] Tiles =
    {
        new System.Drawing.Size(112, 132), new System.Drawing.Size(144, 170),
        new System.Drawing.Size(184, 214), new System.Drawing.Size(232, 264)
    };
    public static int Clamp(int index) { return Math.Max(0, Math.Min(Tiles.Length - 1, index)); }
    public static System.Drawing.Size TileSize(int index) { return Tiles[Clamp(index)]; }
}

// Constructed only when the user opens the 3D tab. WPF is created only for a verified model.

public sealed class DqixModelBrowser : Forms.UserControl

{

    // The Nintendo DS renders 3D at 256x192. The preview always renders at that native resolution

    // and is upscaled with nearest-neighbour for display, so the preview screen is the authentic DS

    // screen rather than a higher-resolution re-render.

    public const int ScreenWidth = 256, ScreenHeight = 192;

    readonly DqixModelResources resources;

    readonly DqixViewerLibrary library;

    readonly DqixModelOptions options;

    readonly Forms.ListBox choices = new Forms.ListBox();
    readonly Forms.ToolTip contextReasonToolTip = new Forms.ToolTip();

    readonly Forms.TextBox query = new Forms.TextBox(), provenance = new Forms.TextBox();

    readonly Forms.CheckBox selectedOnly = new Forms.CheckBox();
    readonly Forms.ComboBox groupFilter = new Forms.ComboBox();
    readonly Forms.ComboBox thumbnailSizeBox = new Forms.ComboBox();
    bool settingThumbnailSize;
    readonly Forms.CheckBox animationsPanelToggle = new Forms.CheckBox();

    readonly Forms.CheckBox dsScreenToggle = new Forms.CheckBox();
    readonly Forms.CheckBox lightingToggle = new Forms.CheckBox();
    readonly Forms.CheckBox wireframeToggle = new Forms.CheckBox();
    readonly Forms.CheckBox skeletonToggle = new Forms.CheckBox();
    readonly Forms.CheckBox texturesToggle = new Forms.CheckBox();
    readonly Forms.CheckBox boundsToggle = new Forms.CheckBox();
    readonly Forms.TreeView partTree = new Forms.TreeView();
    sealed class ModelTreeTag { public int Part = -1, Joint = -1; public bool Group; }
    static readonly object treeStateGate = new object();
    static readonly Dictionary<string, Dictionary<string, bool>> treeExpansion = new Dictionary<string, Dictionary<string, bool>>(StringComparer.Ordinal);
    string treeStateKey = "";
    readonly Forms.TrackBar animationScrub = new Forms.TrackBar();
    readonly Forms.Label noClipsLabel = new Forms.Label();
    readonly Forms.Label noMatchLabel = new Forms.Label();
    readonly Forms.Button clearSearch = new Forms.Button();
    Forms.TableLayoutPanel noMatchPanel;
    readonly Forms.TextBox meshInfo = new Forms.TextBox();
    readonly Forms.TrackBar lightAngle = new Forms.TrackBar();
    readonly Forms.Label lightAngleLabel = new Forms.Label();
    readonly Forms.Label stateLabel = new Forms.Label();
        bool changingPart, settingLightAngle;
    double lightAngleDegrees;
    DqixViewerTheme browserTheme = DqixViewerTheme.Light;
    readonly List<DqixModelButton> themeButtons = new List<DqixModelButton>();
    readonly List<Forms.Control> themePanels = new List<Forms.Control>();
    readonly List<Forms.Control> themeSeparators = new List<Forms.Control>();
    readonly List<Forms.Label> themeMutedLabels = new List<Forms.Label>();
    readonly List<Forms.CheckBox> themeChecks = new List<Forms.CheckBox>();
    readonly List<Forms.Panel> groupPanels = new List<Forms.Panel>();
    Forms.Panel stageHost, statusHost;
    Forms.TableLayoutPanel meshPanel;
    bool lastLoadFailed, lastLoadCancelled;
    // A middle-button drag, or a Shift plus left-button drag, moves the model in the view plane
    // instead of orbiting it.
    bool panning;
    double mouseDownX, mouseDownY;
    bool mouseMoved;

    readonly Forms.Label status = new Forms.Label();

    readonly Forms.Panel canvas = new Forms.Panel();

    readonly Forms.FlowLayoutPanel detailTools = new Forms.FlowLayoutPanel();

    readonly Forms.RowStyle detailRow = new Forms.RowStyle(Forms.SizeType.Absolute, 185);

    readonly Forms.Button load = new Forms.Button(), rebuild = new Forms.Button(), cancel = new Forms.Button();

    readonly Forms.Timer searchTimer = new Forms.Timer();

    // Animation strip. The default view selects the first animation clip in the list (Jay

    // 2026-12-27); the rest pose is the default only when the model has no clip.

    const string RestClipLabel = "Rest pose (no clip)";

    const double MinAnimationSpeed = 0.5, MaxAnimationSpeed = 8.0;
    const long AnimationPoseCacheLimitBytes = 96L * 1024L * 1024L;

    sealed class CachedClipPose
    {
        public double SampleRate;
        public System.Numerics.Vector3[][][] Positions;
        public System.Numerics.Vector3[][][] Normals;
    }

    DqixModelMesh cachedAnimationMesh;
    CachedClipPose[] cachedAnimationClips;

    static readonly DqixModelClip[] NoClips = new DqixModelClip[0];

    readonly Forms.ComboBox clipBox = new Forms.ComboBox();

        readonly DqixModelButton playAnimation = new DqixModelButton(), stopAnimation = new DqixModelButton(), resetBindPose = new DqixModelButton(), normalAnimation = new DqixModelButton(), fasterAnimation = new DqixModelButton(), fastestAnimation = new DqixModelButton(), quickestAnimation = new DqixModelButton(), advancedAnimationToggle = new DqixModelButton();
    readonly DqixModelButton stepBackAnimation = new DqixModelButton(), stepForwardAnimation = new DqixModelButton();
    readonly Forms.CheckBox loopToggle = new Forms.CheckBox();
    bool loopAnimation = true;
    readonly Forms.FlowLayoutPanel animationTools = new Forms.FlowLayoutPanel();

    readonly Forms.NumericUpDown animationFrame = new Forms.NumericUpDown();

    readonly Forms.Label animationSpeed = new Forms.Label(), animationDetails = new Forms.Label(), animationSampleRate = new Forms.Label(), animationFrameLabel = new Forms.Label();

    readonly Forms.CheckBox smoothMotionToggle = new Forms.CheckBox();

    readonly Forms.CheckBox materialAnimationToggle = new Forms.CheckBox();

    readonly Forms.CheckBox ambientTintToggle = new Forms.CheckBox();

    readonly Forms.Label patternFrameIndicator = new Forms.Label();

    // Phase 2 (opt-in, tentative): cross-container attachment.

    readonly Forms.CheckBox crossContainerToggle = new Forms.CheckBox();

    readonly Forms.ComboBox libraryBox = new Forms.ComboBox();

    readonly Forms.Button attachLibraryButton = new Forms.Button();

    readonly Forms.FlowLayoutPanel animationStrip = new Forms.FlowLayoutPanel();

    readonly Forms.FlowLayoutPanel advancedAnimationPanel = new Forms.FlowLayoutPanel();

    readonly Forms.FlowLayoutPanel advancedAnimationTools = new Forms.FlowLayoutPanel();

    bool layingOutAdvancedAnimation;

    // Playback pump: a background thread wakes on a high-resolution waitable timer at display
    // slots and posts at most one frame callback to the UI thread at a time, so the UI thread
    // still runs input and timers between frames and the message queue cannot fill up.
    sealed class PlaybackPumpSession
    {
        public int Generation;
        public int Pending;
        public volatile bool Cancelled;
        public Thread Thread;
        public Action Callback;
    }
    PlaybackPumpSession pumpSession;
    int pumpGeneration;
    string pinnedCacheDirectory;

    string statusBase = "";

    bool changingClip, animating, smoothMotion = true, materialAnimation = true, crossContainerAttached, ambientTintEnabled = false;

    List<DqixAnimationMember> crossContainerAnimations;

    int clipIndex = -1;

    int lastMaterialFrame = -1;
    DqixModelMesh patternIndicatorMesh;

    double clipTime, animationSpeedFactor = 1.0;

    // Wall-clock playback state (shared inspection profile). clipTime is the source

    // position; the monotonic clock maps wall time to source time so timer

    // jitter never defines animation time. Re-anchored on pause/resume, seek,

    // speed change, clip change and tab suspension.

    readonly Stopwatch playbackClock = new Stopwatch();
    // Work time of the last presented software frame, and a notification after each presentation
    // so timing measurements can observe real frame cadence without reading pixels.
    readonly Stopwatch frameWorkClock = new Stopwatch();
    public event Action<double> FramePresented;
    // The model frame is reused after the callback returns; external presenters must copy its pixels.
    public event Action<DqixModelFrame, string, string> FrameRendered;

    double anchorSourceSeconds, anchorMultiplier = 1.0;

    int lastQuantizedFrame = -1;

    System.Numerics.Vector3[][] restPositions;

    CancellationTokenSource cancellation;

    int version, activeWorkers;
    readonly List<KeyValuePair<int, Action>> pendingUi = new List<KeyValuePair<int, Action>>();

    bool changing, disposed, indexing, active;

    // M2 common browsing: owner-draw list rows plus a shared tile gallery share one

    // interaction (stable identity, display label, thumbnail request, preview

    // description, capability flags). Row/tile sizing reuses the existing shared

    // constants (52px rows / 44px images, 112x132 tiles); nothing is stretched.

    // Thumbnails are rest-pose, neutral-background derivatives; a click still opens

    // the full interactive preview. No animated grid tiles.

    readonly DqixTileGallery modelGrid = new DqixTileGallery { Name = "ModelTiles", Dock = Forms.DockStyle.Fill, Visible = false };

    // Phase 4 shared thumbnail scheduler cutover. One application-wide scheduler and
    // canonical master cache serve every viewer for this workspace. Requests are
    // deduplicated by master key in the scheduler, submitted and cancelled in order on
    // one background pump, and completed results are batched onto the UI thread.
    sealed class ThumbEntry
    {
        public string Id, Key;
        public DqixModelContext Context;
        public DqixThumbnailIdentity Identity;
        public int Width, Height, Generation;
        public int PriorityValue;
        public int PlanSerial;
        public readonly object Gate = new object();
        public bool Interactive, Prewarm, Done, Cancelled;
    }

    sealed class PrewarmItem
    {
        public DqixModelContext Context;
        public DqixThumbnailPriority Priority;
    }

    const int PrewarmWindow = 16;
    const int MaxPrefetchRequests = 8;
    DqixThumbnailSchedulerLease thumbnailLease;
    DqixModelBrowserThumbnailGenerator thumbnailGenerator;
    readonly Dictionary<string, ThumbEntry> thumbEntries = new Dictionary<string, ThumbEntry>(StringComparer.Ordinal);
    readonly Dictionary<string, Bitmap> displayThumbs = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
    readonly HashSet<string> displayErrors = new HashSet<string>(StringComparer.Ordinal);
    HashSet<string> pageContextIds = new HashSet<string>(StringComparer.Ordinal);
    readonly Queue<Action> thumbOps = new Queue<Action>();
    int thumbOpsPumping, thumbOpsClosed;
    readonly object thumbnailUiGate = new object();
    readonly List<Action> thumbnailUiActions = new List<Action>();
    int thumbnailUiScheduled;
    List<PrewarmItem> prewarmPlan;
    int prewarmPlanIndex, prewarmWindowOutstanding, prewarmPlanSerial;
    long thumbRequestCounter;
    int interactiveThumbBusy, prewarmOutstanding, prewarmExamined, prewarmGenerated, prewarmTotal, prewarmSkipped;
    internal volatile Func<string, int, int, CancellationToken, Bitmap> prewarmRenderer;

    DqixThumbnailScheduler ThumbScheduler { get { DqixThumbnailSchedulerLease lease = thumbnailLease; return lease == null ? null : lease.Scheduler; } }
    DqixThumbnailCache ThumbCache { get { DqixThumbnailSchedulerLease lease = thumbnailLease; return lease == null ? null : lease.Cache; } }

    static string ThumbKey(string contextId, int width, int height)
    {
        return (contextId ?? "") + "|" + width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture);
    }

    DqixThumbnailIdentity ThumbnailIdentity(DqixModelContext context, int width, int height)
    {
        return DqixThumbnailIdentity.Display(context, new DqixThumbnailPoseChoice(), DqixThumbnailRenderOptions.CanonicalMaster(), width, height);
    }

    public System.Drawing.Size ThumbnailRequestSize
    {
        get { return modelGridLayout ? modelGrid.ImageArea : DqixThumbnailList.ImageSize; }
    }

    // True when this context already has a cached master or display thumbnail for the
    // current layout, without running the generator. Used by diagnostics and tests.
    public bool HasThumbnail(string contextId)
    {
        if (thumbnailLease == null || String.IsNullOrEmpty(contextId)) return false;
        System.Drawing.Size size = ThumbnailRequestSize;
        if (displayThumbs.ContainsKey(ThumbKey(contextId, size.Width, size.Height))) return true;
        DqixModelContext context = null;
        if (index != null) foreach (DqixModelContext candidate in index.Contexts) if (candidate != null && candidate.Id == contextId) { context = candidate; break; }
        if (context == null || !String.IsNullOrEmpty(context.IndexError)) return false;
        try
        {
            DqixThumbnailLookup lookup = thumbnailLease.Cache.Lookup(ThumbnailIdentity(context, size.Width, size.Height), CancellationToken.None);
            bool found = lookup != null && lookup.Found;
            if (lookup != null && lookup.Image != null) { try { lookup.Image.Dispose(); } catch (Exception) { } }
            return found;
        }
        catch (Exception) { return false; }
    }

    void EnqueueThumbOp(Action operation)
    {
        bool pump = false;
        lock (thumbOps)
        {
            if (thumbOpsClosed != 0) return;
            thumbOps.Enqueue(operation);
            if (thumbOpsPumping == 0) { thumbOpsPumping = 1; pump = true; }
        }
        if (pump) ThreadPool.QueueUserWorkItem(delegate { ThumbnailOpsPump(); });
    }

    // Serializes scheduler submissions, reprioritizations and cancellations in the
    // order the UI requested them so a cancel can never race its own submission.
    void ThumbnailOpsPump()
    {
        while (true)
        {
            Action operation = null;
            lock (thumbOps)
            {
                if (thumbOps.Count > 0) operation = thumbOps.Dequeue();
                else { thumbOpsPumping = 0; Monitor.PulseAll(thumbOps); return; }
            }
            try { operation(); }
            catch (Exception error) { Trace.TraceError("Model thumbnail request: " + error.Message); }
        }
    }

    bool ThumbOpsQuiescent
    {
        get { lock (thumbOps) return thumbOps.Count == 0 && thumbOpsPumping == 0; }
    }

    void QueueThumbnailUi(Action action)
    {
        if (action == null) return;
        bool schedule = false;
        lock (thumbnailUiGate)
        {
            if (disposed) { action = null; }
            if (action != null)
            {
                thumbnailUiActions.Add(action);
                if (thumbnailUiScheduled == 0) { thumbnailUiScheduled = 1; schedule = true; }
            }
        }
        if (schedule) ScheduleThumbnailFlush();
    }

    void ScheduleThumbnailFlush()
    {
        if (disposed || IsDisposed) return;
        lock (thumbnailUiGate) { if (thumbnailUiActions.Count == 0) { thumbnailUiScheduled = 0; return; } }
        try
        {
            if (!IsHandleCreated) return; // OnHandleCreated schedules the pending flush
            BeginInvoke(new Action(FlushThumbnailUi));
        }
        catch (InvalidOperationException) { lock (thumbnailUiGate) { thumbnailUiScheduled = 0; } }
    }

    // One UI callback drains every completion that arrived since the last frame and
    // repaints the list and grid once.
    void FlushThumbnailUi()
    {
        if (disposed || IsDisposed) return;
        List<Action> actions;
        lock (thumbnailUiGate)
        {
            thumbnailUiScheduled = 0;
            if (thumbnailUiActions.Count == 0) return;
            actions = new List<Action>(thumbnailUiActions);
            thumbnailUiActions.Clear();
        }
        foreach (Action action in actions)
        {
            try { action(); }
            catch (Exception error) { Trace.TraceError("Model thumbnail UI update: " + error.Message); }
        }
        RefreshGridTiles();
    }

    ThumbEntry CreateThumbEntry(DqixModelContext context, int width, int height, DqixThumbnailPriority priority, bool interactive, bool prewarm, int planSerial)
    {
        DqixThumbnailScheduler scheduler = ThumbScheduler;
        if (scheduler == null) return null;
        DqixThumbnailIdentity identity;
        try { identity = ThumbnailIdentity(context, width, height); }
        catch (Exception) { return null; }
        ThumbEntry entry = new ThumbEntry();
        entry.Id = "model-" + Interlocked.Increment(ref thumbRequestCounter).ToString(CultureInfo.InvariantCulture);
        entry.Key = ThumbKey(context.Id, width, height);
        entry.Context = context;
        entry.Identity = identity;
        entry.Width = width; entry.Height = height;
        entry.Generation = filterVersion;
        entry.PriorityValue = (int)priority;
        entry.Interactive = interactive;
        entry.Prewarm = prewarm;
        entry.PlanSerial = planSerial;
        thumbEntries[entry.Key] = entry;
        if (interactive) Interlocked.Increment(ref interactiveThumbBusy);
        if (prewarm) Interlocked.Increment(ref prewarmOutstanding);
        DqixModelContext capturedContext = context;
        ThumbEntry captured = entry;
        DqixThumbnailIdentity capturedIdentity = identity;
        int capturedPriority = (int)priority;
        EnqueueThumbOp(delegate
        {
            lock (captured.Gate) { if (captured.Cancelled) return; }
            DqixThumbnailScheduler active = ThumbScheduler;
            if (active == null) return;
            DqixThumbnailRequest request = new DqixThumbnailRequest();
            request.RequestId = captured.Id;
            request.Context = capturedContext;
            request.Identity = capturedIdentity;
            request.Priority = (DqixThumbnailPriority)capturedPriority;
            request.Completed = delegate(DqixThumbnailResult result) { OnThumbCompleted(captured, result); };
            active.Request(request);
        });
        return entry;
    }

    void ReprioritizeThumbEntry(ThumbEntry entry, DqixThumbnailPriority priority)
    {
        bool promote = false;
        lock (entry.Gate)
        {
            if (entry.Done || entry.Cancelled) return;
            if ((int)priority > entry.PriorityValue) { entry.PriorityValue = (int)priority; promote = true; }
        }
        if (!promote) return;
        ThumbEntry captured = entry;
        int capturedPriority = (int)priority;
        EnqueueThumbOp(delegate
        {
            DqixThumbnailScheduler active = ThumbScheduler;
            if (active != null) active.Reprioritize(captured.Id, (DqixThumbnailPriority)capturedPriority);
        });
    }

    void EnsureThumbnail(DqixModelContext context, int width, int height, DqixThumbnailPriority priority)
    {
        if (disposed || shutdownStarted || schedulingPaused || !active || thumbnailLease == null) return;
        if (context == null || String.IsNullOrEmpty(context.Id) || !String.IsNullOrEmpty(context.IndexError)) return;
        string key = ThumbKey(context.Id, width, height);
        if (displayThumbs.ContainsKey(key) || displayErrors.Contains(key)) return;
        ThumbEntry existing;
        if (thumbEntries.TryGetValue(key, out existing))
        {
            ReprioritizeThumbEntry(existing, priority);
            return;
        }
        CreateThumbEntry(context, width, height, priority, true, false, 0);
    }

    void EnsurePrefetch(DqixModelContext context, int width, int height)
    {
        if (disposed || shutdownStarted || schedulingPaused || !active || thumbnailLease == null) return;
        if (context == null || String.IsNullOrEmpty(context.Id) || !String.IsNullOrEmpty(context.IndexError)) return;
        string key = ThumbKey(context.Id, width, height);
        if (displayThumbs.ContainsKey(key) || displayErrors.Contains(key) || thumbEntries.ContainsKey(key)) return;
        int prefetching = 0;
        foreach (ThumbEntry entry in thumbEntries.Values)
        {
            lock (entry.Gate)
            {
                if (!entry.Done && !entry.Cancelled && entry.Interactive && entry.PriorityValue == (int)DqixThumbnailPriority.Prefetch) prefetching++;
            }
        }
        if (prefetching >= MaxPrefetchRequests) return;
        CreateThumbEntry(context, width, height, DqixThumbnailPriority.Prefetch, true, false, 0);
    }

    void OnThumbCompleted(ThumbEntry entry, DqixThumbnailResult result)
    {
        bool cancelled = false, interactive = false, prewarm = false;
        lock (entry.Gate)
        {
            if (entry.Done) cancelled = true;
            else
            {
                entry.Done = true;
                cancelled = entry.Cancelled;
                interactive = entry.Interactive;
                prewarm = entry.Prewarm;
            }
        }
        if (cancelled)
        {
            if (result != null && result.Image != null) { try { result.Image.Dispose(); } catch (Exception) { } }
            return;
        }
        if (interactive) Interlocked.Decrement(ref interactiveThumbBusy);
        if (prewarm)
        {
            Interlocked.Decrement(ref prewarmOutstanding);
            Interlocked.Increment(ref prewarmExamined);
            bool unavailable = result == null || result.Status == DqixThumbnailStatus.Unavailable || result.Status == DqixThumbnailStatus.Failed;
            if (unavailable) Interlocked.Increment(ref prewarmSkipped);
            else if (result.Status == DqixThumbnailStatus.Ready && !result.FromMasterCache) Interlocked.Increment(ref prewarmGenerated);
        }
        ThumbEntry capturedEntry = entry;
        DqixThumbnailResult capturedResult = result;
        QueueThumbnailUi(delegate { CompleteThumbRequest(capturedEntry, capturedResult); });
    }

    void CompleteThumbRequest(ThumbEntry entry, DqixThumbnailResult result)
    {
        bool cancelled;
        lock (entry.Gate) cancelled = entry.Cancelled;
        if (cancelled || disposed)
        {
            if (result != null && result.Image != null) { try { result.Image.Dispose(); } catch (Exception) { } }
            return;
        }
        ThumbEntry current;
        if (thumbEntries.TryGetValue(entry.Key, out current) && Object.ReferenceEquals(current, entry)) thumbEntries.Remove(entry.Key);
        System.Drawing.Size size = ThumbnailRequestSize;
        bool currentView = !shutdownStarted && entry.Generation == filterVersion && entry.Width == size.Width && entry.Height == size.Height;
        if (result != null && result.Status == DqixThumbnailStatus.Ready && result.Image != null)
        {
            if (currentView && pageContextIds.Contains(entry.Context.Id))
            {
                Bitmap previous;
                if (displayThumbs.TryGetValue(entry.Key, out previous) && !Object.ReferenceEquals(previous, result.Image)) { try { previous.Dispose(); } catch (Exception) { } }
                displayThumbs[entry.Key] = result.Image;
                displayErrors.Remove(entry.Key);
            }
            else { try { result.Image.Dispose(); } catch (Exception) { } }
        }
        else if (result != null && (result.Status == DqixThumbnailStatus.Unavailable || result.Status == DqixThumbnailStatus.Failed))
        {
            if (currentView && pageContextIds.Contains(entry.Context.Id))
            {
                displayErrors.Add(entry.Key);
                Bitmap stale;
                if (displayThumbs.TryGetValue(entry.Key, out stale)) { displayThumbs.Remove(entry.Key); try { stale.Dispose(); } catch (Exception) { } }
            }
        }
        if (entry.Prewarm && prewarmPlan != null && entry.PlanSerial == prewarmPlanSerial)
        {
            if (prewarmWindowOutstanding > 0) prewarmWindowOutstanding--;
            FeedPrewarm();
        }
    }

    void CancelThumbEntry(ThumbEntry entry)
    {
        if (entry == null) return;
        bool cancelledNow = false, interactive = false, prewarm = false;
        lock (entry.Gate)
        {
            if (!entry.Done)
            {
                entry.Done = true;
                entry.Cancelled = true;
                cancelledNow = true;
            }
            interactive = entry.Interactive;
            prewarm = entry.Prewarm;
        }
        ThumbEntry current;
        if (thumbEntries.TryGetValue(entry.Key, out current) && Object.ReferenceEquals(current, entry)) thumbEntries.Remove(entry.Key);
        if (!cancelledNow) return;
        if (interactive) Interlocked.Decrement(ref interactiveThumbBusy);
        if (prewarm) Interlocked.Decrement(ref prewarmOutstanding);
        string id = entry.Id;
        EnqueueThumbOp(delegate
        {
            DqixThumbnailScheduler active = ThumbScheduler;
            if (active != null) active.Cancel(id);
        });
    }

    void CancelAllThumbs(bool interactive, bool prewarm)
    {
        foreach (ThumbEntry entry in new List<ThumbEntry>(thumbEntries.Values))
        {
            bool match;
            lock (entry.Gate) match = (interactive && entry.Interactive) || (prewarm && entry.Prewarm);
            if (match) CancelThumbEntry(entry);
        }
    }

    void ClearDisplayThumbnails()
    {
        if (modelGrid != null)
        {
            foreach (DqixTileItem item in modelGrid.Items) item.Image = null;
        }
        foreach (Bitmap image in displayThumbs.Values) { try { image.Dispose(); } catch (Exception) { } }
        displayThumbs.Clear();
        displayErrors.Clear();
        if (modelGrid != null && !modelGrid.IsDisposed) { try { modelGrid.Invalidate(); } catch (Exception) { } }
        if (choices != null && !choices.IsDisposed) { try { choices.Invalidate(); } catch (Exception) { } }
    }

    // Scrolling demotes the previous viewport's queued visible requests to bounded
    // prefetch; the rows and tiles that paint next are promoted back to Visible.
    void DemoteVisibleThumbs()
    {
        DqixModelContext selected = choices.SelectedItem as DqixModelContext;
        string selectedId = selected == null ? null : selected.Id;
        List<ThumbEntry> demote = new List<ThumbEntry>();
        foreach (ThumbEntry entry in thumbEntries.Values)
        {
            lock (entry.Gate)
            {
                if (entry.Done || entry.Cancelled || !entry.Interactive) continue;
                if (entry.PriorityValue != (int)DqixThumbnailPriority.Visible) continue;
                if (selectedId != null && entry.Context != null && entry.Context.Id == selectedId) continue;
                entry.PriorityValue = (int)DqixThumbnailPriority.Prefetch;
            }
            demote.Add(entry);
        }
        foreach (ThumbEntry entry in demote)
        {
            ThumbEntry captured = entry;
            EnqueueThumbOp(delegate
            {
                DqixThumbnailScheduler active = ThumbScheduler;
                if (active != null) active.Reprioritize(captured.Id, DqixThumbnailPriority.Prefetch);
            });
        }
    }

    bool schedulingPaused, shutdownStarted;
    int fittedLayoutHeight = -1;
    Action fitStageSplitAction;
    Forms.TableLayoutPanel optionsLayout;

    public void PauseScheduling() { schedulingPaused = true; searchTimer.Stop(); StopPrewarm(); }

    public void ResumeScheduling() { if (!shutdownStarted) { schedulingPaused = false; EnsurePrewarm(); } }

    // Reversible close preflight: cancel thumbnail and prewarm work, but keep the
    // preview, shared cache/master store and research state. ResumeScheduling restores work.
    public void BeginCloseDrain()
    {
        if (shutdownStarted) return;
        PauseScheduling();
        StopPrewarm();
        CancelAllThumbs(true, true);
        ClearDisplayThumbnails();
        if (modelGridLayout) BuildGrid(pendingGridSelect);
        if (choices != null && !choices.IsDisposed) choices.Invalidate();
    }

    public bool IsQuiescent { get { return ActiveWorkers == 0 && !PrewarmRunning && ThumbOpsQuiescent; } }

    public void BeginShutdown()
    {
        if (shutdownStarted) return;
        shutdownStarted = true; PauseScheduling();
        DqixTileGallery.DetachImagesOnOwningThread(modelGrid);
        CancelPending();
        StopPrewarm();
        CancelAllThumbs(true, true);
    }


    public bool WaitForShutdown(int millisecondsTimeout)

    {

        if (millisecondsTimeout < 0) throw new ArgumentOutOfRangeException("millisecondsTimeout");

        BeginShutdown();

        Stopwatch clock = Stopwatch.StartNew();

        while (!IsQuiescent)

        {

            if (clock.ElapsedMilliseconds >= millisecondsTimeout) return false;

            Thread.Sleep(5);

        }

        return true;

    }

    DqixModelIndex equipmentThumbnailIndex;
    readonly object equipmentThumbnailGate = new object();

    readonly DqixBrowserMetrics thumbMetrics = new DqixBrowserMetrics();

    DqixPreviewAppearance previewAppearance = new DqixPreviewAppearance();

    bool modelGridLayout;
    int thumbnailSizeIndex;

    int filterVersion;

    public const int PageSize = 100;

    int modelPage, matchingContextCount;

    public int PageIndex { get { return modelPage; } }

    public int MatchingContextCount { get { return matchingContextCount; } }

    public int PageCount { get { return Math.Max(1, (matchingContextCount + PageSize - 1) / PageSize); } }

    public event Action PageChanged;

    string pendingGridSelect;

    DqixModelIndex index;
    bool indexFailed;

    ElementHost host;

    System.Windows.Controls.Grid wpf;

    Viewport3D viewport;

    PerspectiveCamera camera;

    readonly DqixModelPreviewSession session = new DqixModelPreviewSession();
    DqixModelLoadRequest activeSessionLoad;
    Point3D center
    {
        get { DqixModelSessionVector3 value = session.Camera.Center; return new Point3D(value.X, value.Y, value.Z); }
        set { session.Camera.Center = new DqixModelSessionVector3(value.X, value.Y, value.Z); }
    }
    Point3D homeCenter
    {
        get { DqixModelSessionVector3 value = session.Camera.HomeCenter; return new Point3D(value.X, value.Y, value.Z); }
        set { session.Camera.SetHomeBounds(new DqixModelSessionVector3(value.X, value.Y, value.Z), homeRadius); }
    }
    double radius { get { return session.Camera.Radius; } set { session.Camera.Radius = value; } }
    double homeRadius { get { return session.Camera.HomeRadius; } set { session.Camera.SetHomeBounds(session.Camera.HomeCenter, value); } }
    double distance { get { return session.Camera.Distance; } set { session.Camera.Distance = value; } }
    double yaw { get { return session.Camera.Yaw; } set { session.Camera.Yaw = value; } }
    double pitch { get { return session.Camera.Pitch; } set { session.Camera.Pitch = value; } }
    double lastFitAspect { get { return session.Camera.LastFitAspect; } set { session.Camera.LastFitAspect = value; } }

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

    static double displayRefreshHz;

    static double DisplayRefreshHz()

    {

        if (displayRefreshHz > 0) return displayRefreshHz;

        double hz = DqixPreviewTiming.DisplayTargetHz;

        try { hz = QueryDisplayRefreshHz(); } catch (Exception) { }

        displayRefreshHz = DqixPreviewTiming.NormalizeDisplayRefreshHz(hz);

        return displayRefreshHz;

    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]

    struct DqixDevMode

    {

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;

        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;

        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;

        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;

        public short dmLogPixels;

        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;

        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;

    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]

    static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DqixDevMode devMode);

    static int QueryDisplayRefreshHz()

    {

        DqixDevMode mode = new DqixDevMode();

        mode.dmSize = (short)Marshal.SizeOf(typeof(DqixDevMode));

        if (EnumDisplaySettings(null, -1, ref mode) && mode.dmDisplayFrequency > 1) return mode.dmDisplayFrequency;

        return 60;

    }

    [DllImport("winmm.dll")]

    static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]

    static extern uint timeEndPeriod(uint period);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]

    static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]

    static extern IntPtr CreateWaitableTimer(IntPtr attributes, bool manualReset, string name);

    [DllImport("kernel32.dll", SetLastError = true)]

    static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr completion, IntPtr argument, bool resume);

    [DllImport("kernel32.dll", SetLastError = true)]

    static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]

    static extern bool CloseHandle(IntPtr handle);

    DqixGpuViewport gpuViewport;
    bool gpuModeChecked, gpuRequested;
    string gpuLastError;
    string lastRenderBackend = "", lastRenderBackendReason = "";
    readonly DqixModelRasterOptions raster = new DqixModelRasterOptions { TwoSided = false, HonorDoubleSided = true, FallbackTwoSidedWhenBlank = true, FallbackIgnoreAlphaWhenBlank = true };
    readonly Dqix.Rendering.DqixPreviewSession previewSession = new Dqix.Rendering.DqixPreviewSession();
    public Dqix.Rendering.IModelPreviewSession PreviewSession { get { return previewSession; } }
    bool gridFloorEnabled;
    System.Numerics.Vector3 gridFloorPoint;
    System.Numerics.Vector3 gridFloorUp = System.Numerics.Vector3.UnitY;
    double gridLineScale = 1;

    readonly Dictionary<string, DqixModelTexture> textureByPath = new Dictionary<string, DqixModelTexture>(StringComparer.OrdinalIgnoreCase);
    // Blank-model fallbacks (Jay 2026-12-23), set once per loaded model by ApplyBlankRestFallbacks.
    // A model that shows pixels at rest keeps its rest view and the canonical camera.
    const double TurnedFallbackYaw = 0.0;
    double restFallbackClipTime = double.NaN;   // >= 0 while the rest view shows the first clip pose
    double turnedFallbackYaw = double.NaN;      // the yaw the camera had to turn to; Reset returns here

    bool legacyWpf, dsScreen = DefaultDsScreen;
    int externalRenderWidth, externalRenderHeight;

    Forms.PictureBox surface;

    bool syncingSurface;

    DqixModelFrame frame;

    // Reusable rasterisation target. Re-allocated only when the render dimensions change, so playback

    // does not allocate a fresh pixel buffer (and trigger GC) on every frame.

    DqixModelFrame renderFrame;

    // Reused one-part target for clip alpha fallback; resized only when the viewport changes.
    DqixModelFrame clipPartFrame;
    readonly List<DqixModelPart> clipPartScratch = new List<DqixModelPart>(1);

    Bitmap surfaceBitmap;
    byte[] surfacePixels;
    System.Runtime.InteropServices.GCHandle surfacePixelsHandle;
    byte[] surfaceBackground;
    int surfaceBackgroundKey = -1;
    bool surfaceNeedsBackground = true;
    int[] surfaceScaleX;
    int surfaceScaleKey = -1;
    int lastPlaybackUiTick = -1;

    public string SelectedAssetId { get; private set; }

    public bool IndexReady { get { return index != null; } }
    public bool IndexFailed { get { return indexFailed; } }

    public DqixModelResources Resources { get { return resources; } }

    public event Action IndexReadyChanged;

    // Raised when the selected model context changes (including to nothing), so a clip panel beside

    // the browser can reload the animations that belong to the model the user is looking at.

    public event Action SelectionChanged;

    // Raised after the viewport or an external hierarchy changes the active joint.
    public event Action<int> JointSelectionChanged;

    // Raised when the optional bottom animations panel checkbox changes.
    public event Action AnimationsPanelChanged;

    // Raised on the UI thread when a model and its clip have finished loading, so a view that

    // depends on the loaded model can refresh its own controls.

    public event Action ModelLoaded;

    // Where the model list came from, so the status line and the self-test can say it plainly.

    public string IndexSource { get; private set; }

    public double IndexSeconds { get; private set; }

    public string IndexNote { get; private set; }

    public string IndexCachePath { get; private set; }

    public int IndexCount { get { return index == null ? 0 : index.Contexts.Count; } }

    public DqixModelIndex Index { get { return index; } }

    public DqixModelPreviewSession Session { get { return session; } }

    public DqixModelResult CurrentResult { get; private set; }

    public DqixModelContext CurrentContext { get; private set; }
    // Absolute source path to context id, so opening the same member twice reuses one context.
    private readonly Dictionary<string, string> openedPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string LastError { get; private set; }

    string lastTextureError;

    public bool IsBusy { get; private set; }

    public int ActiveWorkers

    {

        get

        {

            int count = Interlocked.CompareExchange(ref activeWorkers, 0, 0);

            count += Volatile.Read(ref interactiveThumbBusy);

            return count;

        }

    }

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
    public bool NoMatchVisible { get { return noMatchPanel != null && noMatchPanel.Visible; } }
    public string NoMatchText { get { return noMatchLabel.Text ?? ""; } }
    public bool HasClearSearch { get { return noMatchPanel != null && noMatchPanel.Visible && clearSearch.Parent != null; } }

    // Renderer-neutral introspection so the validation harness no longer reflects WPF internals.

    public Point3D CameraPosition { get { return DqixModelWindowsGeometry.ToPoint3D(BuildCamera().Position); } }

    // Current camera (centre, distance, radius, yaw, pitch) for headless checks and zoom maths.
    public DqixModelCamera CurrentCamera { get { return BuildCamera(); } }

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

            if (!legacyWpf && CurrentResult != null) RefitDistance();

        }

    }

    /// <summary>Uses an externally owned viewport's device-pixel dimensions for the next frame.</summary>
    public void SetExternalRenderSize(int width, int height)
    {
        if (width < 0 || height < 0) throw new ArgumentOutOfRangeException("Viewport dimensions cannot be negative.");
        if (width == 0 || height == 0) return;
        width = Math.Min(8192, width);
        height = Math.Min(8192, height);
        if (externalRenderWidth == width && externalRenderHeight == height) return;
        externalRenderWidth = width;
        externalRenderHeight = height;
        if (!legacyWpf && CurrentResult != null) RenderSoftwareFrame(CurrentResult);
    }

    // Display-only state forwarded to area windows opened from this browser. The browser's own

    // controls are themed by the viewer; this only carries the current mode outward.

        public bool DarkMode
    {
        get { return browserTheme.IsDark; }
        set { ApplyBrowserTheme(DqixViewerTheme.For(value)); }
    }

    // Applies the viewer palette to the controls the generic theme walk does not paint: the
    // painted buttons with their selected state, the hierarchy tree, the inspection and status
    // boxes and the muted group labels. The preview stage keeps its dark surface in both themes.
    public void ApplyBrowserTheme(DqixViewerTheme theme)
    {
        if (theme == null) theme = DqixViewerTheme.Light;
        browserTheme = theme;
        bool dark = theme.IsDark;
        System.Drawing.Color muted = dark ? System.Drawing.Color.FromArgb(178, 184, 196) : System.Drawing.SystemColors.GrayText;
        System.Drawing.Color previewSurface = System.Drawing.Color.FromArgb(28, 32, 42);
        foreach (DqixModelButton button in themeButtons) button.UseTheme(theme);
        foreach (Forms.Control panel in themePanels) { panel.BackColor = theme.Window; panel.ForeColor = theme.Text; }
        foreach (Forms.Control sep in themeSeparators) sep.BackColor = theme.Border;
        foreach (Forms.Panel group in groupPanels) { group.BackColor = theme.Window; group.Invalidate(); }
        foreach (Forms.Label label in themeMutedLabels) label.ForeColor = muted;
        foreach (Forms.CheckBox check in themeChecks) { check.BackColor = System.Drawing.Color.Transparent; check.ForeColor = theme.Text; }
        // The preview-only hierarchy tree, inspection box and status strip sit directly under the
        // dark preview stage, so they keep the preview palette in both themes instead of showing
        // bright white blocks beside it.
        System.Drawing.Color previewField = System.Drawing.Color.FromArgb(38, 41, 47);
        System.Drawing.Color previewText = System.Drawing.Color.FromArgb(230, 232, 236);
        System.Drawing.Color previewLine = System.Drawing.Color.FromArgb(80, 86, 96);
        if (partTree != null) { partTree.BackColor = previewField; partTree.ForeColor = previewText; partTree.LineColor = previewLine; }
        if (meshPanel != null) meshPanel.BackColor = previewField;
        if (meshInfo != null) { meshInfo.BackColor = previewField; meshInfo.ForeColor = previewText; }
        if (provenance != null) { provenance.BackColor = theme.Field; provenance.ForeColor = theme.Text; }
        if (statusHost != null) { statusHost.BackColor = previewField; statusHost.Invalidate(); }
        if (status != null) { status.BackColor = previewField; status.ForeColor = previewText; }
        if (canvas != null) canvas.BackColor = previewSurface;
        if (stageHost != null) stageHost.BackColor = previewSurface;
        if (stateLabel != null) { stateLabel.BackColor = previewSurface; stateLabel.ForeColor = System.Drawing.Color.White; }
        if (surface != null) surface.BackColor = System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        Invalidate(true);
        UpdateAnimationControls();
        UpdateActionControls();
    }

    public DqixAreaBrowser CreateAreaBrowser()

    {

        var browser = new DqixAreaBrowser(options);

        browser.DarkMode = DarkMode;

        return browser;

    }

        void AddViewToggle(Forms.FlowLayoutPanel tools, Forms.CheckBox box, string text, string name, EventHandler action)
    {
        box.Text = text; box.Name = name; box.AccessibleName = text; box.AutoSize = true; box.Margin = new Forms.Padding(8, 3, 8, 1);
        box.CheckedChanged += delegate { if (box.Checked) action(box, EventArgs.Empty); else action(box, EventArgs.Empty); };
        themeChecks.Add(box);
        tools.Controls.Add(box);
    }

    // Shading of the model: off is the unlit look the preview shipped with.
    public bool Lighting
    {
        get { return raster.Lighting; }
        set { raster.Lighting = value; if (lightingToggle.Checked != value) lightingToggle.Checked = value; Rerender(); }
    }

    // Triangle edges instead of filled triangles. The texture is not sampled in this mode.
    public bool Wireframe
    {
        get { return raster.Wireframe; }
        set { raster.Wireframe = value; if (wireframeToggle.Checked != value) wireframeToggle.Checked = value; Rerender(); }
    }

    // Rest-pose skeleton drawn over the model from the mesh's own bind positions and joint parents.
    // The joint positions come from the file; nothing is inferred.
    public bool Skeleton
    {
        get { return skeletonToggle.Checked; }
        set
        {
            if (skeletonToggle.Checked != value) skeletonToggle.Checked = value;
            BuildOverlay(CurrentResult);
            Rerender();
        }
    }

    // Texture/material display toggle. Off draws flat colours only; the verified associations are
    // unchanged and the export still uses them.
    public bool Textures
    {
        get { return raster.DrawTextured; }
        set { raster.DrawTextured = value; if (texturesToggle.Checked != value) texturesToggle.Checked = value; Rerender(); }
    }

    // Opt-in transparent GPU grid and fragment clipping plane for the current model preview.
    public bool GridFloorEnabled
    {
        get { return gridFloorEnabled; }
        set { if (gridFloorEnabled == value) return; gridFloorEnabled = value; Rerender(); }
    }

    public void SetGridFloorPlane(System.Numerics.Vector3 point, System.Numerics.Vector3 up, double lineScale)
    {
        if (float.IsNaN(point.X) || float.IsInfinity(point.X) || float.IsNaN(point.Y) || float.IsInfinity(point.Y)
            || float.IsNaN(point.Z) || float.IsInfinity(point.Z)) throw new ArgumentOutOfRangeException("point");
        float upLengthSquared = up.LengthSquared();
        if (upLengthSquared < 1e-12f || float.IsNaN(upLengthSquared) || float.IsInfinity(upLengthSquared))
            throw new ArgumentOutOfRangeException("up");
        if (lineScale <= 0 || Double.IsNaN(lineScale) || Double.IsInfinity(lineScale)) throw new ArgumentOutOfRangeException("lineScale");
        gridFloorPoint = point;
        gridFloorUp = System.Numerics.Vector3.Normalize(up);
        gridLineScale = lineScale;
        if (gpuViewport != null) gpuViewport.SetGridFloor(gridFloorEnabled, gridFloorPoint, gridFloorUp, gridLineScale);
        if (gridFloorEnabled) Rerender();
    }
    // Bounding-box overlay, drawn from the mesh's own bounds.
    public bool ShowBounds
    {
        get { return boundsToggle.Checked; }
        set { if (boundsToggle.Checked != value) boundsToggle.Checked = value; BuildOverlay(CurrentResult); Rerender(); }
    }
    // Light direction around the model, in degrees. 0 is the original (-1,-2,-3) direction.
    public double LightAngle
    {
        get { return lightAngleDegrees; }
        set
        {
            lightAngleDegrees = ((value % 360) + 360) % 360;
            double radians = lightAngleDegrees * Math.PI / 180.0;
            double x = -1, z = -3;
            raster.LightDirection = new System.Numerics.Vector3((float)(x * Math.Cos(radians) - z * Math.Sin(radians)), -2f, (float)(x * Math.Sin(radians) + z * Math.Cos(radians)));
            int rounded = (int)Math.Round(lightAngleDegrees);
            settingLightAngle = true;
            try { if (lightAngle.Value != rounded) lightAngle.Value = rounded; }
            finally { settingLightAngle = false; }
            lightAngleLabel.Text = "Light " + rounded.ToString(CultureInfo.InvariantCulture) + " deg";
            Rerender();
        }
    }
    int selectedPartIndex = -1, selectedJointIndex = -1;
    public int SelectedPartIndex { get { return selectedPartIndex; } private set { selectedPartIndex = value; } }
    public int SelectedJointIndex { get { return selectedJointIndex; } }
    public void SelectPart(int index)
    {
        if (CurrentResult == null || CurrentResult.Mesh == null || index < 0 || index >= CurrentResult.Mesh.Parts.Count)
        {
            SelectedPartIndex = -1;
            raster.HighlightPart = -1;
            index = -1;
        }
        else
        {
            SelectedPartIndex = index;
            raster.HighlightPart = index;
        }
        selectedJointIndex = -1;
        Action<int> jointChanged = JointSelectionChanged; if (jointChanged != null) jointChanged(-1);
        SyncTreeSelection(index >= 0 ? "part:" + index : "none");
        if (meshInfo != null && CurrentResult != null && CurrentResult.Mesh != null)
            meshInfo.Text = BuildInspectionText(CurrentResult, SelectedPartIndex, selectedJointIndex);
        BuildOverlay(CurrentResult);
        Rerender();
    }
    public void SelectJoint(int index)
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || mesh.JointParent == null || index < 0 || index >= mesh.JointParent.Length)
        {
            selectedJointIndex = -1;
            index = -1;
        }
        else selectedJointIndex = index;
        Action<int> jointChanged = JointSelectionChanged; if (jointChanged != null) jointChanged(index);
        SelectedPartIndex = -1;
        raster.HighlightPart = -1;
        SyncTreeSelection(index >= 0 ? "node:" + index : "none");
        if (meshInfo != null && mesh != null)
            meshInfo.Text = BuildInspectionText(CurrentResult, SelectedPartIndex, selectedJointIndex);
        BuildOverlay(CurrentResult);
        Rerender();
    }

    /// <summary>Selects the closest projected joint marker when a viewport click lands within the supplied radius.</summary>
    public bool SelectJointAt(double normalizedX, double normalizedY, double viewportWidth, double viewportHeight, double radiusPixels)
    {
        if (CurrentResult == null || CurrentResult.Mesh == null || !DqixModelSkin.Supported(CurrentResult.Mesh)
            || viewportWidth <= 0 || viewportHeight <= 0 || normalizedX < 0 || normalizedX > 1 || normalizedY < 0 || normalizedY > 1)
        {
            SelectJoint(-1);
            return false;
        }
        DqixModelMesh mesh = CurrentResult.Mesh;
        int poseClip = clipIndex;
        double poseTime = clipTime;
        System.Numerics.Vector3[] joints = DqixModelSkin.JointWorldPositions(mesh, poseClip, poseTime, smoothMotion);
        // Keep the picker bounded by the current mesh even if a future pose provider returns
        // extra cached positions. A click with no valid marker clears the previous selection.
        int jointCount = Math.Min(joints.Length, mesh.JointParent.Length);
        if (jointCount <= 0) { SelectJoint(-1); return false; }
        DqixModelCamera view = BuildCamera();
        Point3D eye = DqixModelWindowsGeometry.ToPoint3D(view.Position);
        Vector3D forward = DqixModelWindowsGeometry.ToPoint3D(view.Center) - eye;
        if (forward.LengthSquared < 1e-18) return false;
        forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        double aspect = viewportWidth / viewportHeight;
        double tanHalf = Math.Tan(view.FieldOfView * Math.PI / 360.0);
        double clickX = normalizedX * viewportWidth, clickY = normalizedY * viewportHeight;
        double best = Math.Max(1.0, radiusPixels) * Math.Max(1.0, radiusPixels);
        var screenX = new double[jointCount];
        var screenY = new double[jointCount];
        var visible = new bool[jointCount];
        int selected = -1;
        for (int joint = 0; joint < jointCount; joint++)
        {
            Vector3D delta = DqixModelWindowsGeometry.ToPoint3D(joints[joint]) - eye;
            double depth = Vector3D.DotProduct(delta, forward);
            if (!(depth > view.Near)) continue;
            double ndcX = Vector3D.DotProduct(delta, right) / (depth * tanHalf * aspect);
            double ndcY = Vector3D.DotProduct(delta, up) / (depth * tanHalf);
            double x = (ndcX + 1.0) * 0.5 * viewportWidth;
            double y = (1.0 - ndcY) * 0.5 * viewportHeight;
            screenX[joint] = x;
            screenY[joint] = y;
            visible[joint] = true;
            double dx = x - clickX, dy = y - clickY, distanceSquared = dx * dx + dy * dy;
            if (distanceSquared < best) { best = distanceSquared; selected = joint; }
        }
        // Bone segments are selectable as well as the small joint crosses. The nearest endpoint
        // owns a segment hit; overlapping projected markers retain deterministic ordinal order.
        for (int child = 0; child < jointCount; child++)
        {
            int parent = mesh.JointParent[child];
            if (parent < 0 || parent >= jointCount || parent == child || !visible[parent] || !visible[child]) continue;
            double ax = screenX[parent], ay = screenY[parent];
            double vx = screenX[child] - ax, vy = screenY[child] - ay;
            double lengthSquared = vx * vx + vy * vy;
            if (lengthSquared < 1e-12) continue;
            double t = ((clickX - ax) * vx + (clickY - ay) * vy) / lengthSquared;
            t = Math.Max(0, Math.Min(1, t));
            double dx = clickX - (ax + vx * t), dy = clickY - (ay + vy * t);
            double distanceSquared = dx * dx + dy * dy;
            if (distanceSquared < best) { best = distanceSquared; selected = t < 0.5 ? parent : child; }
        }
        if (selected < 0) { SelectJoint(-1); return false; }
        SelectJoint(selected);
        return true;
    }
    static string SelectedJointReportFor(DqixModelResult result, int index)
    {
        if (result == null || result.Mesh == null) return "No model loaded.";
        DqixModelMesh mesh = result.Mesh;
        if (index < 0 || mesh.BindPositions == null || index >= mesh.BindPositions.Length || mesh.BindPositions[index] == null) return "No node selected.";
        string name = mesh.JointNames != null && index < mesh.JointNames.Count ? mesh.JointNames[index] : "";
        int parent = mesh.JointParent != null && index < mesh.JointParent.Length ? mesh.JointParent[index] : -1;
        System.Numerics.Vector3 p = mesh.BindPositions[index];
        return "Node " + index + (String.IsNullOrEmpty(name) ? "" : " (" + name + ")")
            + " type " + (JointHasMesh(mesh, index) ? "mesh node" : "node")
            + " parent " + JointParentLabel(mesh, parent)
            + " at (" + p.X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + p.Y.ToString("0.###", CultureInfo.InvariantCulture) + ", " + p.Z.ToString("0.###", CultureInfo.InvariantCulture) + ")";
    }
    public string SelectedJointReport() { return SelectedJointReportFor(CurrentResult, selectedJointIndex); }
    void TreeSelectionChanged()
    {
        if (changingPart || disposed) return;
        Forms.TreeNode node = partTree.SelectedNode;
        ModelTreeTag tag = node == null ? null : node.Tag as ModelTreeTag;
        if (tag != null && tag.Joint >= 0) { SelectJoint(tag.Joint); return; }
        if (tag != null && tag.Part >= 0) { SelectPart(tag.Part); return; }
        // No selection row or a group row: clear the highlight without moving the selected row.
        SelectedPartIndex = -1;
        raster.HighlightPart = -1;
        selectedJointIndex = -1;
        if (meshInfo != null && CurrentResult != null && CurrentResult.Mesh != null)
            meshInfo.Text = BuildInspectionText(CurrentResult, -1, -1);
        BuildOverlay(CurrentResult);
        Rerender();
    }
    void SyncTreeSelection(string name)
    {
        if (partTree == null || partTree.IsDisposed) return;
        Forms.TreeNode node = FindTreeNode(partTree.Nodes, name);
        if (node == null || ReferenceEquals(partTree.SelectedNode, node)) return;
        changingPart = true;
        try { partTree.SelectedNode = node; }
        finally { changingPart = false; }
    }
    static Forms.TreeNode FindTreeNode(Forms.TreeNodeCollection nodes, string name)
    {
        if (nodes == null || String.IsNullOrEmpty(name)) return null;
        foreach (Forms.TreeNode node in nodes)
        {
            if (node.Name == name) return node;
            Forms.TreeNode found = FindTreeNode(node.Nodes, name);
            if (found != null) return found;
        }
        return null;
    }
    public void SelectPartAt(int x, int y) { int hit = HitPartAt(x, y); if (hit >= 0) SelectPart(hit); else SelectPart(-1); }
    public int HitPartAt(int x, int y)
    {
        if (CurrentResult == null || CurrentResult.Mesh == null) return -1;
        double ndcX, ndcY, aspect;
        if (!TryScreenToNdc(x, y, out ndcX, out ndcY, out aspect)) return -1;
        return DqixModelPicker.Pick(CurrentResult.Mesh.Parts, BuildCamera(), ndcX, ndcY, aspect, raster.TwoSided);
    }
    // Maps a surface pixel to normalised view coordinates with the same DS-screen letterbox
    // rule the picker uses, so the wheel zoom anchors on the part the cursor is over.
    bool TryScreenToNdc(int x, int y, out double ndcX, out double ndcY, out double aspect)
    {
        ndcX = 0; ndcY = 0; aspect = 1;
        if (legacyWpf || surface == null) return false;
        int width = surface.ClientSize.Width, height = surface.ClientSize.Height;
        if (width <= 0 || height <= 0) return false;
        double nx, ny;
        if (dsScreen)
        {
            int fitScale = Math.Min(width / ScreenWidth, height / ScreenHeight);
            int drawWidth, drawHeight;
            if (fitScale >= 1) { drawWidth = ScreenWidth * fitScale; drawHeight = ScreenHeight * fitScale; }
            else
            {
                double fit = Math.Min(width / (double)ScreenWidth, height / (double)ScreenHeight);
                drawWidth = Math.Max(1, Math.Min(width, (int)Math.Floor(ScreenWidth * fit)));
                drawHeight = Math.Max(1, Math.Min(height, (int)Math.Floor(ScreenHeight * fit)));
            }
            int left = (width - drawWidth) / 2, top = (height - drawHeight) / 2;
            if (x < left || y < top || x >= left + drawWidth || y >= top + drawHeight) return false;
            nx = (x - left) / (double)drawWidth;
            ny = (y - top) / (double)drawHeight;
            aspect = ScreenWidth / (double)ScreenHeight;
        }
        else
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return false;
            nx = x / (double)width; ny = y / (double)height;
            aspect = width / (double)Math.Max(1, height);
        }
        ndcX = nx * 2.0 - 1.0;
        ndcY = 1.0 - ny * 2.0;
        return true;
    }
    void BuildOverlay(DqixModelResult result)
    {
        raster.OverlayLines.Clear();
        raster.BoundsLines.Clear();
        raster.MarkerLines.Clear();
        raster.OverlayR = 238; raster.OverlayG = 242; raster.OverlayB = 247;
        raster.MarkerR = 82; raster.MarkerG = 198; raster.MarkerB = 154;
        if (result == null || result.Mesh == null) return;
        DqixModelMesh mesh = result.Mesh;
        System.Numerics.Vector3[] jointPositions = null;
        bool needsJoints = skeletonToggle.Checked || selectedJointIndex >= 0;
        if (needsJoints && DqixModelSkin.Supported(mesh) && mesh.JointParent != null)
        {
            int poseClip = clipIndex;
            double poseTime = clipTime;
            if (poseClip < 0 && !double.IsNaN(restFallbackClipTime) && mesh.Clips != null && mesh.Clips.Count > 0)
            {
                poseClip = 0;
                poseTime = restFallbackClipTime;
            }
            jointPositions = DqixModelSkin.JointWorldPositions(mesh, poseClip, poseTime, smoothMotion);
        }
        if (skeletonToggle.Checked && jointPositions != null && mesh.JointParent != null)
        {
            int count = Math.Min(jointPositions.Length, mesh.JointParent.Length);
            double jointMark = Math.Max(radius > 0 ? radius : 1.0, 0.01) * 0.025;
            for (int joint = 0; joint < count; joint++)
            {
                int parent = mesh.JointParent[joint];
                System.Numerics.Vector3 p = jointPositions[joint];
                if (parent >= 0 && parent < count && parent != joint)
                    raster.OverlayLines.Add(new System.Numerics.Vector3[] { jointPositions[parent], p });
                raster.OverlayLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X - (float)jointMark, p.Y, p.Z), new System.Numerics.Vector3(p.X + (float)jointMark, p.Y, p.Z) });
                raster.OverlayLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X, p.Y - (float)jointMark, p.Z), new System.Numerics.Vector3(p.X, p.Y + (float)jointMark, p.Z) });
                raster.OverlayLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X, p.Y, p.Z - (float)jointMark), new System.Numerics.Vector3(p.X, p.Y, p.Z + (float)jointMark) });
            }
        }
        if (boundsToggle.Checked)
        {
            DqixModelBounds3 b = mesh.Bounds;
            if (!b.IsEmpty && b.SizeX > 0 && b.SizeY > 0 && b.SizeZ > 0)
            {
                System.Numerics.Vector3[] corners = new System.Numerics.Vector3[8];
                for (int i = 0; i < 8; i++)
                    corners[i] = new System.Numerics.Vector3((float)(b.X + ((i & 1) != 0 ? b.SizeX : 0)), (float)(b.Y + ((i & 2) != 0 ? b.SizeY : 0)), (float)(b.Z + ((i & 4) != 0 ? b.SizeZ : 0)));
                int[,] edges = new int[,] { {0,1},{2,3},{4,5},{6,7},{0,2},{1,3},{4,6},{5,7},{0,4},{1,5},{2,6},{3,7} };
                for (int e = 0; e < edges.GetLength(0); e++)
                    raster.BoundsLines.Add(new System.Numerics.Vector3[] { corners[edges[e, 0]], corners[edges[e, 1]] });
            }
        }
        if (selectedJointIndex >= 0 && jointPositions != null && selectedJointIndex < jointPositions.Length)
        {
            System.Numerics.Vector3 p = jointPositions[selectedJointIndex];
            double length = Math.Max(radius > 0 ? radius : 1.0, 0.01) * 0.11;
            raster.MarkerLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X - (float)length, p.Y, p.Z), new System.Numerics.Vector3(p.X + (float)length, p.Y, p.Z) });
            raster.MarkerLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X, p.Y - (float)length, p.Z), new System.Numerics.Vector3(p.X, p.Y + (float)length, p.Z) });
            raster.MarkerLines.Add(new System.Numerics.Vector3[] { new System.Numerics.Vector3(p.X, p.Y, p.Z - (float)length), new System.Numerics.Vector3(p.X, p.Y, p.Z + (float)length) });
        }
    }
    static string BoundsReportFor(DqixModelResult result)
    {
        if (result == null || result.Mesh == null) return "No model loaded.";
        DqixModelBounds3 b = result.Mesh.Bounds;
        if (b.IsEmpty) return "Bounds: empty (no vertices).";
        return "Bounds min (" + b.X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + b.Y.ToString("0.###", CultureInfo.InvariantCulture) + ", " + b.Z.ToString("0.###", CultureInfo.InvariantCulture)
            + ") max (" + (b.X + b.SizeX).ToString("0.###", CultureInfo.InvariantCulture) + ", " + (b.Y + b.SizeY).ToString("0.###", CultureInfo.InvariantCulture) + ", " + (b.Z + b.SizeZ).ToString("0.###", CultureInfo.InvariantCulture)
            + ") size " + b.SizeX.ToString("0.###", CultureInfo.InvariantCulture) + " x " + b.SizeY.ToString("0.###", CultureInfo.InvariantCulture) + " x " + b.SizeZ.ToString("0.###", CultureInfo.InvariantCulture) + " units";
    }
    public string BoundsReport() { return BoundsReportFor(CurrentResult); }
    static string MeshReportFor(DqixModelResult result)
    {
        if (result == null || result.Mesh == null) return "No model loaded.";
        DqixModelMesh mesh = result.Mesh;
        StringBuilder text = new StringBuilder();
        text.AppendLine("Model: " + (mesh.ModelName ?? "(unnamed)"));
        text.AppendLine("Parts: " + mesh.Parts.Count + " | Triangles: " + mesh.Triangles + " | Vertices: " + mesh.Vertices + " | Joints: " + mesh.Joints);
        text.AppendLine(BoundsReportFor(result));
        if (mesh.Parts.Count == 0 && mesh.JointParent != null && mesh.JointParent.Length > 0)
            text.AppendLine("Node-only rig: no mesh parts (skeleton only).");
        for (int i = 0; i < mesh.Parts.Count; i++)
        {
            DqixModelPart part = mesh.Parts[i];
            text.AppendLine("Part " + i + ": material " + (part.MaterialName ?? "(none)") + " index " + part.MaterialIndex
                + " | " + (part.Indices.Count / 3) + " tri | " + (part.HasTextureCoordinates ? "UV" : "no UV")
                + " | " + (part.HasFlatColor ? "flat RGB " + part.FlatR + "," + part.FlatG + "," + part.FlatB : "no flat colour")
                + " | " + (part.HasAlpha ? "alpha" : "opaque") + (part.DoubleSided ? " | double-sided" : ""));
        }
        return text.ToString();
    }
    public string MeshReport() { return MeshReportFor(CurrentResult); }
    static string MaterialReportFor(DqixModelResult result)
    {
        if (result == null || result.Mesh == null) return "No model loaded.";
        DqixModelMesh mesh = result.Mesh;
        StringBuilder text = new StringBuilder();
        text.AppendLine("Materials: " + mesh.MaterialNames.Count + " declared; " + mesh.Parts.Count + " part(s)");
        for (int i = 0; i < mesh.Parts.Count; i++)
        {
            DqixModelPart part = mesh.Parts[i];
            text.AppendLine("Part " + i + " material " + (part.MaterialName ?? "(none)") + " (#" + part.MaterialIndex + ")");
            text.AppendLine("  disposition: " + (part.Disposition ?? "(none)") + " | reason: " + (part.Reason ?? "(none)"));
            text.AppendLine("  material names texture: " + (String.IsNullOrEmpty(part.MaterialTextureName) ? "(none)" : part.MaterialTextureName));
            if (part.TexturePath != null)
            {
                text.AppendLine("  texture: " + Path.GetFileName(part.TexturePath) + (String.IsNullOrEmpty(part.MaterialTextureName) ? "" : " (resolved for material texture " + part.MaterialTextureName + ")"));
                text.AppendLine("  texture SHA-256: " + (part.TextureSHA256 ?? "(none)"));
                text.AppendLine("  texture path: " + part.TexturePath);
                try
                {
                    if (File.Exists(part.TexturePath))
                    {
                        using (Bitmap image = new Bitmap(part.TexturePath))
                            text.AppendLine("  texture size: " + image.Width + " x " + image.Height + " px");
                    }
                }
                catch (Exception error) { text.AppendLine("  texture size unavailable: " + error.Message); }
            }
            else text.AppendLine("  texture: none" + (part.HasFlatColor ? " (native flat material colour; no substitute texture drawn)" : " - no resolved texture; no substitute texture drawn"));
            if (part.PatternTexture != null) text.AppendLine("  pattern texture: " + part.PatternTexture);
            if (part.AssetId != null) text.AppendLine("  asset id: " + part.AssetId);
        }
        return text.ToString();
    }
    public string MaterialReport() { return MaterialReportFor(CurrentResult); }
    static string SelectedPartReportFor(DqixModelResult result, int index)
    {
        if (result == null || result.Mesh == null) return "No model loaded.";
        if (index < 0 || index >= result.Mesh.Parts.Count) return "No part selected.";
        DqixModelPart part = result.Mesh.Parts[index];
        return "Part " + index + " material " + (part.MaterialName ?? "(none)") + " (#" + part.MaterialIndex + ")"
            + " | " + (part.Indices.Count / 3) + " tri | " + (part.HasTextureCoordinates ? "UV" : "no UV")
            + " | " + (part.Disposition ?? "(none)")
            + (part.TexturePath == null ? " | no resolved texture; no substitute texture drawn" : " | texture " + Path.GetFileName(part.TexturePath) + " SHA-256 " + (part.TextureSHA256 ?? "(none)"));
    }
    public string SelectedPartReport() { return SelectedPartReportFor(CurrentResult, SelectedPartIndex); }
    static string BuildInspectionText(DqixModelResult result, int selected)
    {
        return BuildInspectionText(result, selected, -1);
    }
    static string BuildInspectionText(DqixModelResult result, int selected, int selectedJoint)
    {
        StringBuilder text = new StringBuilder();
        text.Append(MeshReportFor(result));
        text.AppendLine();
        text.Append(MaterialReportFor(result));
        if (selected >= 0) { text.AppendLine(); text.AppendLine("Selected: " + SelectedPartReportFor(result, selected)); }
        if (selectedJoint >= 0) { text.AppendLine(); text.AppendLine("Selected: " + SelectedJointReportFor(result, selectedJoint)); }
        return text.ToString();
    }
    static string JointName(DqixModelMesh mesh, int index)
    {
        if (mesh == null || mesh.JointNames == null || index < 0 || index >= mesh.JointNames.Count) return "";
        return mesh.JointNames[index] ?? "";
    }
    static bool JointHasMesh(DqixModelMesh mesh, int index)
    {
        return mesh != null && mesh.JointHasMesh != null && index >= 0 && index < mesh.JointHasMesh.Length && mesh.JointHasMesh[index];
    }
    static int JointShapeCount(DqixModelMesh mesh, int index)
    {
        if (mesh == null || mesh.JointShapeCount == null || index < 0 || index >= mesh.JointShapeCount.Length) return 0;
        return mesh.JointShapeCount[index];
    }
    static string JointParentLabel(DqixModelMesh mesh, int parent)
    {
        int count = mesh == null || mesh.JointParent == null ? 0 : mesh.JointParent.Length;
        if (parent < 0 || parent >= count) return "none (root)";
        string name = JointName(mesh, parent);
        return (String.IsNullOrEmpty(name) ? "(unnamed)" : name) + " (#" + parent + ")";
    }
    void PopulateInspection(DqixModelResult result)
    {
        PopulateTree(result);
        SelectedPartIndex = -1;
        selectedJointIndex = -1;
        Action<int> jointChanged = JointSelectionChanged; if (jointChanged != null) jointChanged(-1);
        raster.HighlightPart = -1;
        BuildOverlay(result);
        meshInfo.Text = result == null || result.Mesh == null ? "No model loaded." : BuildInspectionText(result, SelectedPartIndex, selectedJointIndex);
    }
    string CurrentTreeKey(DqixModelResult result)
    {
        if (CurrentContext != null && !String.IsNullOrEmpty(CurrentContext.Id)) return CurrentContext.Id;
        DqixModelContext selected = choices.SelectedItem as DqixModelContext;
        if (selected != null && !String.IsNullOrEmpty(selected.Id)) return selected.Id;
        if (result != null && result.Mesh != null) return (result.Mesh.ModelName ?? "") + "|" + result.Mesh.Parts.Count + "|" + result.Mesh.Joints;
        return "";
    }
    void PopulateTree(DqixModelResult result)
    {
        treeStateKey = CurrentTreeKey(result);
        changingPart = true;
        try
        {
            partTree.BeginUpdate();
            partTree.Nodes.Clear();
            var noSelection = new Forms.TreeNode("No selection") { Name = "none", Tag = new ModelTreeTag() };
            partTree.Nodes.Add(noSelection);
            if (result != null && result.Mesh != null)
            {
                DqixModelMesh mesh = result.Mesh;
                int jointCount = mesh.JointParent == null ? 0 : mesh.JointParent.Length;
                bool nodeOnly = mesh.Parts.Count == 0 && jointCount > 0;
                var root = new Forms.TreeNode("Model: " + (mesh.ModelName ?? "(unnamed)") + (nodeOnly ? " (node-only rig, no mesh)" : "")) { Name = "root", Tag = new ModelTreeTag { Group = true } };
                var parts = new Forms.TreeNode("Parts (" + mesh.Parts.Count + ")" + (nodeOnly ? " - node-only rig, no mesh" : "")) { Name = "group:parts", Tag = new ModelTreeTag { Group = true } };
                root.Nodes.Add(parts);
                // Deterministic part ordering: source part ordinal. Group by model only when the
                // resource really contains more than one model, preserving first-seen model order.
                var modelNames = new List<string>();
                foreach (var part in mesh.Parts)
                {
                    string model = part == null ? "" : (part.ModelName ?? "");
                    if (!modelNames.Contains(model)) modelNames.Add(model);
                }
                bool grouped = modelNames.Count > 1;
                var modelGroups = new Dictionary<string, Forms.TreeNode>(StringComparer.Ordinal);
                if (grouped)
                {
                    for (int m = 0; m < modelNames.Count; m++)
                    {
                        string label = String.IsNullOrEmpty(modelNames[m]) ? "(unnamed)" : modelNames[m];
                        var group = new Forms.TreeNode("Model " + label) { Name = "group:model:" + m, Tag = new ModelTreeTag { Group = true } };
                        parts.Nodes.Add(group);
                        modelGroups[modelNames[m]] = group;
                    }
                }
                for (int i = 0; i < mesh.Parts.Count; i++)
                {
                    DqixModelPart part = mesh.Parts[i];
                    if (part == null) continue;
                    string label = "Part " + i + ": " + (part.MaterialName ?? "(none)") + " - " + (part.Indices == null ? 0 : part.Indices.Count / 3) + " tri"
                        + (part.HasAlpha ? " [alpha]" : "") + (part.DoubleSided ? " [double-sided]" : "");
                    var leaf = new Forms.TreeNode(label) { Name = "part:" + i, Tag = new ModelTreeTag { Part = i } };
                    string model = part.ModelName ?? "";
                    if (grouped && modelGroups.ContainsKey(model)) modelGroups[model].Nodes.Add(leaf); else parts.Nodes.Add(leaf);
                }
                // Skeleton nodes in parent-before-child order; names, parent and node type come from
                // the verified skin and native render-script draws.
                var nodes = new Forms.TreeNode("Nodes (" + jointCount + ")" + (nodeOnly ? " - node-only rig, no mesh" : "")) { Name = "group:nodes", Tag = new ModelTreeTag { Group = true } };
                root.Nodes.Add(nodes);
                if (jointCount > 0)
                {
                    var jointNodes = new Forms.TreeNode[jointCount];
                    for (int j = 0; j < jointCount; j++)
                    {
                        string name = JointName(mesh, j);
                        int parent = mesh.JointParent != null && j < mesh.JointParent.Length ? mesh.JointParent[j] : -1;
                        string type = JointHasMesh(mesh, j) ? "mesh: " + JointShapeCount(mesh, j) + " shape(s)" : "node";
                        string label = "Node " + j + (String.IsNullOrEmpty(name) ? "" : ": " + name) + " [" + type + "] parent: " + JointParentLabel(mesh, parent);
                        jointNodes[j] = new Forms.TreeNode(label) { Name = "node:" + j, Tag = new ModelTreeTag { Joint = j } };
                    }
                    var attached = new bool[jointCount];
                    for (int j = 0; j < jointCount; j++)
                    {
                        int parent = mesh.JointParent[j];
                        if (parent >= 0 && parent < jointCount && parent != j && !CreatesJointCycle(mesh.JointParent, j, parent))
                        {
                            jointNodes[parent].Nodes.Add(jointNodes[j]);
                            attached[j] = true;
                        }
                    }
                    for (int j = 0; j < jointCount; j++) if (!attached[j]) nodes.Nodes.Add(jointNodes[j]);
                }
                partTree.Nodes.Add(root);
                ApplyTreeExpansionTree(root);
            }
            partTree.SelectedNode = noSelection;
            partTree.EndUpdate();
        }
        finally { changingPart = false; }
    }
    static bool CreatesJointCycle(int[] parents, int child, int parent)
    {
        int guard = 0, cursor = parent;
        while (cursor >= 0 && cursor < parents.Length && guard++ <= parents.Length)
        {
            if (cursor == child) return true;
            cursor = parents[cursor];
        }
        return guard > parents.Length;
    }
    void ApplyTreeExpansionTree(Forms.TreeNode node)
    {
        if (node == null) return;
        ApplyTreeExpansion(node, true);
        foreach (Forms.TreeNode child in node.Nodes) ApplyTreeExpansionTree(child);
    }
    void ApplyTreeExpansion(Forms.TreeNode node, bool defaultExpanded)
    {
        if (node == null || node.Nodes.Count == 0) return;
        bool expanded = defaultExpanded;
        if (node.Name != null && treeStateKey.Length > 0)
        {
            lock (treeStateGate)
            {
                Dictionary<string, bool> state;
                bool saved;
                if (treeExpansion.TryGetValue(treeStateKey, out state) && state != null && state.TryGetValue(node.Name, out saved)) expanded = saved;
            }
        }
        if (expanded) node.Expand(); else node.Collapse();
    }
    void RememberTreeExpansion(Forms.TreeNode node, bool expanded)
    {
        if (node == null || node.Name == null || node.Nodes.Count == 0 || treeStateKey.Length == 0) return;
        lock (treeStateGate)
        {
            Dictionary<string, bool> state;
            if (!treeExpansion.TryGetValue(treeStateKey, out state)) treeExpansion[treeStateKey] = state = new Dictionary<string, bool>(StringComparer.Ordinal);
            state[node.Name] = expanded;
            if (treeExpansion.Count > 64)
            {
                var first = treeExpansion.Keys.FirstOrDefault(k => k != treeStateKey);
                if (first != null) treeExpansion.Remove(first);
            }
        }
    }

    // Moves the camera centre in the view plane. dx and dy are pixels of drag.
    public void Pan(double dx, double dy)
    {
        if (CurrentResult == null) return;
        DqixModelCamera camera = BuildCamera();
        Vector3D forward = DqixModelWindowsGeometry.ToPoint3D(camera.Center) - DqixModelWindowsGeometry.ToPoint3D(camera.Position);
        if (forward.LengthSquared < 1e-18) return;
        forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) return;
        right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward);
        up.Normalize();
        double scale = distance * 0.0015;
        center = new Point3D(
            center.X - (right.X * dx - up.X * dy) * scale,
            center.Y - (right.Y * dx - up.Y * dy) * scale,
            center.Z - (right.Z * dx - up.Z * dy) * scale);
        UpdateCamera();
    }

    // Every control this viewer offers, with the live state, so a headless run can prove the set
    // without a visible window.
    public string ControlReport()
    {
        return "orbit=drag pan=middle-or-shift-drag zoom=wheel-and-buttons" +
            " fit=" + (Controls.Find("FitModel", true).Length > 0) +
            " reset=" + (Controls.Find("ResetModel", true).Length > 0) +
            " lighting=" + Lighting + " wireframe=" + Wireframe + " skeleton=" + Skeleton +
            " textures=" + Textures + " bounds=" + ShowBounds + " light-angle=" + ((int)Math.Round(LightAngle)).ToString(CultureInfo.InvariantCulture) +
            " mesh-selection=" + (Controls.Find("ModelParts", true).Length > 0) +
            " hierarchy=" + (Controls.Find("ModelInspectionText", true).Length > 0) +
            " material-inspection=" + (Controls.Find("ModelInspectionText", true).Length > 0) +
            " bounds-info=" + (BoundsReport().Length > 0) +
            " loading-state=" + (Controls.Find("ModelState", true).Length > 0) +
            " error-state=" + (Controls.Find("ModelState", true).Length > 0);
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "orbit", "pan", "zoom", "fit", "reset", "lighting", "wireframe", "skeleton",
        "textures", "bounds", "light-angle", "mesh-selection", "hierarchy", "material-inspection",
        "bounds-info", "loading-state", "error-state"
    };

    public static System.Collections.Generic.List<string> MissingControls(string report)
    {
        System.Collections.Generic.List<string> missing = new System.Collections.Generic.List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }

    void Rerender()

    {

        if (!legacyWpf && CurrentResult != null) RenderSoftwareFrame(CurrentResult);

    }

    public DqixModelBrowser(DqixViewerLibrary library, DqixModelOptions options)

    {

        this.options = options;
        if (options != null) DqixEmptyGeometryLabelCatalog.SetSourceRoot(options.CodeDirectory);

        legacyWpf = UseLegacyWpfRenderer;

        raster.Sampling = DefaultSampling;

        previewSession.SetBackgroundColor(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        previewSession.SetProjection((Dqix.Rendering.RenderProjectionMode)(int)raster.ProjectionMode, raster.OrthographicSize);
        previewSession.SetModelBounds(System.Numerics.Vector3.Zero, 1f);
        previewSession.SetCameraState((float)yaw, (float)pitch, 2f);
        previewSession.Changed += PreviewSessionChanged;

        raster.Supersample = DefaultSupersample;

        raster.HonorDoubleSided = true; raster.TwoSided = false;
        previewSession.SetBackgroundColor(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        previewSession.SetProjection(raster.ProjectionMode, raster.OrthographicSize);
        previewSession.SetModelBounds(System.Numerics.Vector3.Zero, 1f);
        previewSession.SetCameraState((float)yaw, (float)pitch, 2f);
        previewSession.Changed += PreviewSessionChanged;

        resources = new DqixModelResources(library, options);

        this.library = library;

        Dock = Forms.DockStyle.Fill; Name = "ModelBrowser";

        // The controls live in a scrollable lower panel. The stage above them takes every pixel
        // that is left, so the viewport grows with the window instead of collapsing to a strip.
        var layout = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 6 };
        optionsLayout = layout;
        layout.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(detailRow);

                var pickButtons = new DqixModelButtonGroup();
        var transportButtons = new DqixModelButtonGroup();
        var speedButtons = new DqixModelButtonGroup();

        // Browsing filters live inside the model browser pane, at its top above the list or tile
        // grid: the catalog group filter and the thumbnail tile size. They are not duplicated
        // anywhere else in the viewer.
        var browserFilterBar = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Top, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, WrapContents = true, Name = "ModelBrowserFilters", Padding = new Forms.Padding(4, 2, 4, 2), Margin = new Forms.Padding(0) };
        themePanels.Add(browserFilterBar);
        browserFilterBar.Controls.Add(MutedLabel("Filter by", 4, 4, 2, 1));
        groupFilter.Name = "ModelGroupFilter"; groupFilter.DropDownStyle = Forms.ComboBoxStyle.DropDownList; groupFilter.Width = 120; groupFilter.Margin = new Forms.Padding(2, 2, 8, 1);
        groupFilter.AccessibleName = "Filter by model group";
        groupFilter.AccessibleDescription = "All, or a catalog category group; Event uses the catalog event_lv5 and btarc CHR source families. Models with no catalog category appear under Unclassified.";
        foreach (string groupName in DqixModelCatalogGroups.Names) groupFilter.Items.Add(groupName);
        groupFilter.SelectedIndex = 0;
        browserFilterBar.Controls.Add(groupFilter);
        browserFilterBar.Controls.Add(MutedLabel("Thumbnail size", 8, 4, 2, 1));
        thumbnailSizeBox.Name = "ModelThumbnailSize"; thumbnailSizeBox.DropDownStyle = Forms.ComboBoxStyle.DropDownList; thumbnailSizeBox.Width = 110; thumbnailSizeBox.Margin = new Forms.Padding(2, 2, 8, 1);
        thumbnailSizeBox.AccessibleName = "Thumbnail size";
        thumbnailSizeBox.AccessibleDescription = "Size of the thumbnail tiles in the model grid: Small, Medium, Large or Extra large. Applies to the grid layout.";
        foreach (string sizeName in DqixModelThumbnailSizes.Names) thumbnailSizeBox.Items.Add(sizeName);
        thumbnailSizeBox.SelectedIndex = 0;
        browserFilterBar.Controls.Add(thumbnailSizeBox);

        // Model picking group: search, catalogue filters and the file actions. Every action button
        // in the group takes the same size from the widest label, at any display scale.
        var filters = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, WrapContents = true, Name = "ModelFilters", Padding = new Forms.Padding(4, 1, 4, 1), Margin = new Forms.Padding(0) };
        themePanels.Add(filters);
        filters.Controls.Add(MutedLabel("Source", 4, 4, 2, 1));
        query.Width = 110; query.Name = "ModelSearch"; query.Margin = new Forms.Padding(2, 2, 8, 1); filters.Controls.Add(query);

        animationsPanelToggle.Text = "Animations panel"; animationsPanelToggle.Name = "ModelAnimationsPanel"; animationsPanelToggle.Checked = false;
        animationsPanelToggle.AutoSize = true; animationsPanelToggle.Margin = new Forms.Padding(4, 3, 8, 1); animationsPanelToggle.AccessibleName = "Show animations panel";
        animationsPanelToggle.AccessibleDescription = "Shows or hides the optional model animations panel at the bottom of the Models tab.";
        animationsPanelToggle.CheckedChanged += delegate { if (disposed) return; Action changed = AnimationsPanelChanged; if (changed != null) changed(); };
        themeChecks.Add(animationsPanelToggle);
        filters.Controls.Add(animationsPanelToggle);

        selectedOnly.Text = "Selected image only"; selectedOnly.AccessibleName = "Models using the inspected image"; selectedOnly.Checked = true; selectedOnly.AutoSize = true; selectedOnly.Name = "SelectedModelContexts"; selectedOnly.Margin = new Forms.Padding(4, 3, 8, 1);
        themeChecks.Add(selectedOnly);
        filters.Controls.Add(selectedOnly);

        // Jay 2026-12-24: the "All models" button is gone. Every model viewer stays reachable
        // through All Files; "Selected image only" still clears its own filter when unchecked.
        DqixModelButton refreshModels = ModelButton(pickButtons, "Refresh", "RefreshModels", DqixModelButtonKind.Secondary, delegate { StartIndex(); });
        refreshModels.AccessibleName = "Refresh model list"; filters.Controls.Add(refreshModels);
        DqixModelButton rebuildIndexButton = ModelButton(pickButtons, "Rebuild index", "RebuildModelIndex", DqixModelButtonKind.Quiet, delegate { RebuildIndex(); });
        rebuildIndexButton.AccessibleName = "Rebuild model index"; filters.Controls.Add(rebuildIndexButton);
        DqixModelButton areasButton = ModelButton(pickButtons, "Areas...", "BrowseAreaScenes", DqixModelButtonKind.Secondary, delegate {
            try { var browser = CreateAreaBrowser(); browser.Show(FindForm()); }
            catch (Exception error) { SetStatus("Area preview unavailable: " + error.Message); }
        });
        areasButton.AccessibleName = "Areas and scenes"; filters.Controls.Add(areasButton);
        // Retry and Cancel sit with the loading actions and are enabled only while they apply:
        // Retry after a failed load, Cancel while a load or index is running.
        load = ModelButton(pickButtons, "Retry", "LoadModel", DqixModelButtonKind.Quiet, delegate { StartPreview(false); });
        load.AccessibleName = "Retry model"; load.Enabled = false; filters.Controls.Add(load);
        cancel = ModelButton(pickButtons, "Cancel", "CancelModel", DqixModelButtonKind.Quiet, delegate { CancelPending(); });
        cancel.Enabled = false; filters.Controls.Add(cancel);
        rebuild = ModelButton(pickButtons, "Rebuild cache", "RebuildModel", DqixModelButtonKind.Quiet, delegate { StartPreview(true); });
        rebuild.AccessibleName = "Rebuild derived cache"; rebuild.Enabled = false; filters.Controls.Add(rebuild);

        var monsterBox = new Forms.TextBox { Width = 90, Name = "MonsterModelName", AccessibleName = "Monster model name", Margin = new Forms.Padding(2, 2, 6, 1) };
        monsterBox.AccessibleDescription = "Bestiary modelName stem (ASCII letters/digits/underscore); resolves to data/pack_lv5/enemy.gp2 > <name>.mon. Numeric monster ids are not mapped.";
        filters.Controls.Add(MutedLabel("Monster", 6, 4, 2, 1));
        filters.Controls.Add(monsterBox);
        DqixModelButton findMonsterButton = ModelButton(pickButtons, "Find", "FindMonsterModel", DqixModelButtonKind.Secondary, delegate {
            try
            {
                string stem = monsterBox.Text == null ? "" : monsterBox.Text.Trim();
                string resolved = DqixModelResources.ResolveMonsterModel(stem);
                string member = stem + ".mon";
                selectedOnly.Checked = false;
                query.Text = member;
                SetStatus("Monster model: " + resolved + ". Filter set to " + member + "; member existence is proven by the GPC2 reader, not by this name.");
                Filter();
            }
            catch (Exception ex) { SetStatus("Monster lookup rejected: " + ex.Message); }
        });
        findMonsterButton.AccessibleName = "Find monster model"; filters.Controls.Add(findMonsterButton);

        // Animation transport: clip picker, Play, Stop, Rest pose, speed choices and Advanced.
        animationStrip.Dock = Forms.DockStyle.Fill; animationStrip.AutoSize = true; animationStrip.AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink;
        animationStrip.FlowDirection = Forms.FlowDirection.TopDown; animationStrip.WrapContents = false; animationStrip.Margin = new Forms.Padding(0); animationStrip.Padding = new Forms.Padding(0, 0, 0, 2);
        themePanels.Add(animationStrip);

        // The tools row is sized from its own preferred height on every resize, so a forced width
        // can never fight AutoSize and leave children at stale positions (the overlapping labels).
        animationTools.AutoSize = false; animationTools.WrapContents = true; animationTools.Margin = new Forms.Padding(0); animationTools.Padding = new Forms.Padding(2, 0, 2, 0);
        animationTools.BackColor = System.Drawing.Color.Transparent;

        animationTools.Controls.Add(MutedLabel("Anim", 3, 4, 3, 1));
        clipBox.Width = 140; clipBox.DropDownWidth = 300; clipBox.DropDownStyle = Forms.ComboBoxStyle.DropDownList; clipBox.Name = "AnimationClip"; clipBox.AccessibleName = "Animation clip";
        clipBox.Margin = new Forms.Padding(2, 2, 6, 2);
        clipBox.AccessibleDescription = "Source-bound NSBCA clips, including nested monster idle and battle-motion archives; smooth SRT sampling (stepped mode optional). The first animation clip is the default; Rest pose is the default only when the model has no clip.";
        animationTools.Controls.Add(clipBox);

        noClipsLabel.Text = "No animation clips loaded."; noClipsLabel.Name = "AnimationNoClips"; noClipsLabel.AutoSize = true;
        noClipsLabel.Margin = new Forms.Padding(3, 8, 3, 3); noClipsLabel.Visible = false;
        themeMutedLabels.Add(noClipsLabel);
        animationTools.Controls.Add(noClipsLabel);

        playAnimation = ModelButton(transportButtons, "Play", "PlayAnimation", DqixModelButtonKind.Primary, null);
        stopAnimation = ModelButton(transportButtons, "Stop", "StopAnimation", DqixModelButtonKind.Secondary, null);
        stopAnimation.AccessibleName = "Stop animation at the first frame";
        resetBindPose = ModelButton(transportButtons, "Rest pose", "ResetBindPose", DqixModelButtonKind.Secondary, null);
        resetBindPose.AccessibleName = "Reset to bind pose";
        advancedAnimationToggle = ModelButton(transportButtons, "Advanced", "AdvancedAnimation", DqixModelButtonKind.Secondary, null);
        advancedAnimationToggle.AccessibleName = "Show advanced animation options";
        foreach (DqixModelButton b in transportButtons.Buttons) animationTools.Controls.Add(b);

        // Speed choices are one segmented group: equal width, and the active choice is filled.
        // The 1x choice is the new Normal (the speed inspect-v2 called 0.5x); pressing it again
        // steps down to 0.5x, which the readout shows.
        normalAnimation = ModelButton(speedButtons, "1x", "NormalAnimation", DqixModelButtonKind.Choice, null);
        normalAnimation.AccessibleName = "Normal speed (1x); press again for 0.5x";
        fasterAnimation = ModelButton(speedButtons, "2x", "FasterAnimation", DqixModelButtonKind.Choice, null);
        fasterAnimation.AccessibleName = "2x speed";
        fastestAnimation = ModelButton(speedButtons, "4x", "FastestAnimation", DqixModelButtonKind.Choice, null);
        fastestAnimation.AccessibleName = "4x speed";
        quickestAnimation = ModelButton(speedButtons, "8x", "QuickestAnimation", DqixModelButtonKind.Choice, null);
        quickestAnimation.AccessibleName = "8x speed";
        foreach (DqixModelButton b in speedButtons.Buttons) { b.Margin = new Forms.Padding(1, 2, 1, 2); animationTools.Controls.Add(b); }

        animationSpeed.AutoSize = true; animationSpeed.Margin = new Forms.Padding(3, 8, 3, 4); animationSpeed.Name = "AnimationSpeed"; animationSpeed.Text = "1x";
        animationSpeed.AccessibleName = "Current animation speed";
        themeMutedLabels.Add(animationSpeed);
        animationTools.Controls.Add(animationSpeed);

        animationScrub.Minimum = 0; animationScrub.Maximum = 0; animationScrub.TickFrequency = 1; animationScrub.SmallChange = 1; animationScrub.LargeChange = 1;
        animationScrub.AutoSize = false; animationScrub.Width = 76; animationScrub.Height = 24; animationScrub.Name = "AnimationScrub"; animationScrub.AccessibleName = "Scrub animation frame"; animationScrub.Margin = new Forms.Padding(8, 2, 3, 2); animationTools.Controls.Add(animationScrub);

        animationFrameLabel.Text = "Frame -"; animationFrameLabel.AutoSize = true; animationFrameLabel.Name = "AnimationFrameLabel"; animationFrameLabel.AccessibleName = "Current animation frame"; animationFrameLabel.Margin = new Forms.Padding(3, 8, 3, 4);
        themeMutedLabels.Add(animationFrameLabel); animationTools.Controls.Add(animationFrameLabel);

        stepBackAnimation = ModelButton(null, "Prev", "StepBackAnimation", DqixModelButtonKind.Secondary, null);
        stepBackAnimation.AccessibleName = "Step to previous frame"; stepBackAnimation.Margin = new Forms.Padding(1, 2, 1, 2); animationTools.Controls.Add(stepBackAnimation);
        stepForwardAnimation = ModelButton(null, "Next", "StepForwardAnimation", DqixModelButtonKind.Secondary, null);
        stepForwardAnimation.AccessibleName = "Step to next frame"; stepForwardAnimation.Margin = new Forms.Padding(1, 2, 1, 2); animationTools.Controls.Add(stepForwardAnimation);

        loopToggle.Text = "Loop"; loopToggle.Name = "LoopAnimation"; loopToggle.AccessibleName = "Loop animation"; loopToggle.Checked = loopAnimation;
        loopToggle.AutoSize = true; loopToggle.Margin = new Forms.Padding(4, 7, 2, 3);
        loopToggle.CheckedChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { Loop = loopToggle.Checked; }); };
        themeChecks.Add(loopToggle); animationTools.Controls.Add(loopToggle);

        animationStrip.Controls.Add(animationTools);

        advancedAnimationPanel.AutoSize = false; advancedAnimationPanel.Visible = false; advancedAnimationPanel.Margin = new Forms.Padding(0);
        animationStrip.Name = "ModelAnimationStrip";
        advancedAnimationPanel.Name = "AnimationAdvancedPanel";
        advancedAnimationPanel.FlowDirection = Forms.FlowDirection.TopDown; advancedAnimationPanel.WrapContents = false;
        advancedAnimationPanel.Padding = new Forms.Padding(4, 3, 4, 4);
        advancedAnimationPanel.BackColor = System.Drawing.Color.Transparent;

        advancedAnimationTools.AutoSize = false; advancedAnimationTools.WrapContents = true; advancedAnimationTools.Margin = new Forms.Padding(0);
        advancedAnimationTools.BackColor = System.Drawing.Color.Transparent;

        advancedAnimationTools.Controls.Add(MutedLabel("Source frame (starts at 0)", 3, 8, 3, 3));
        animationFrame.Minimum = 0; animationFrame.Width = 70; animationFrame.Name = "AnimationFrame"; animationFrame.Margin = new Forms.Padding(2, 4, 4, 2); advancedAnimationTools.Controls.Add(animationFrame);
        animationSampleRate.AutoSize = true; animationSampleRate.Margin = new Forms.Padding(12, 8, 3, 4); animationSampleRate.Name = "AnimationSampleRate"; themeMutedLabels.Add(animationSampleRate); advancedAnimationTools.Controls.Add(animationSampleRate);

        smoothMotionToggle.Text = "Smooth motion"; smoothMotionToggle.Name = "SmoothMotion"; smoothMotionToggle.AccessibleName = "Smooth motion";
        smoothMotionToggle.Checked = smoothMotion; smoothMotionToggle.AutoSize = true; smoothMotionToggle.Margin = new Forms.Padding(12, 7, 3, 3);
        smoothMotionToggle.CheckedChanged += delegate { if (changing) return; SmoothMotion = smoothMotionToggle.Checked; };
        themeChecks.Add(smoothMotionToggle);
        advancedAnimationTools.Controls.Add(smoothMotionToggle);

        materialAnimationToggle.Text = "Material animation"; materialAnimationToggle.Name = "MaterialAnimation"; materialAnimationToggle.AccessibleName = "Material animation";
        materialAnimationToggle.Checked = materialAnimation; materialAnimationToggle.AutoSize = true; materialAnimationToggle.Margin = new Forms.Padding(12, 7, 3, 3);
        materialAnimationToggle.CheckedChanged += delegate { if (changing) return; MaterialAnimation = materialAnimationToggle.Checked; };
        themeChecks.Add(materialAnimationToggle);
        advancedAnimationTools.Controls.Add(materialAnimationToggle);

        ambientTintToggle.Text = "Ambient/specular tint"; ambientTintToggle.Name = "AmbientTint"; ambientTintToggle.AccessibleName = "Ambient/specular tint";
        ambientTintToggle.Checked = true; ambientTintToggle.AutoSize = true; ambientTintToggle.Margin = new Forms.Padding(12, 7, 3, 3);
        ambientTintToggle.CheckedChanged += delegate { if (changing) return; SetAmbientTint(ambientTintToggle.Checked); };
        themeChecks.Add(ambientTintToggle);
        advancedAnimationTools.Controls.Add(ambientTintToggle);

        patternFrameIndicator.Text = "Pattern frame: -"; patternFrameIndicator.Name = "PatternFrameIndicator"; patternFrameIndicator.AutoSize = true; patternFrameIndicator.Margin = new Forms.Padding(12, 8, 3, 4);
        themeMutedLabels.Add(patternFrameIndicator);
        advancedAnimationTools.Controls.Add(patternFrameIndicator);

        // Phase 2 (opt-in, tentative): cross-container attachment.
        crossContainerToggle.Text = "Cross-container (tentative)"; crossContainerToggle.Name = "CrossContainer"; crossContainerToggle.AccessibleName = "Cross-container (tentative)";
        crossContainerToggle.AutoSize = true; crossContainerToggle.Margin = new Forms.Padding(12, 7, 3, 3);
        crossContainerToggle.CheckedChanged += delegate { if (changing) return; ToggleCrossContainer(crossContainerToggle.Checked); };
        themeChecks.Add(crossContainerToggle);
        advancedAnimationTools.Controls.Add(crossContainerToggle);

        libraryBox.Width = 220; libraryBox.DropDownStyle = Forms.ComboBoxStyle.DropDownList; libraryBox.Name = "AnimationLibrary"; libraryBox.AccessibleName = "Animation library"; libraryBox.Margin = new Forms.Padding(2, 4, 6, 2);
        libraryBox.Enabled = false; advancedAnimationTools.Controls.Add(libraryBox);
        attachLibraryButton.Text = "Attach library"; attachLibraryButton.Name = "AttachLibrary"; attachLibraryButton.Enabled = false;
        attachLibraryButton.AutoSize = true; attachLibraryButton.Margin = new Forms.Padding(2, 4, 3, 2);
        attachLibraryButton.Click += delegate { if (changing) return; GuardAnimation(delegate { AttachCrossContainerLibrary(); }); };
        advancedAnimationTools.Controls.Add(attachLibraryButton);

        advancedAnimationPanel.Controls.Add(advancedAnimationTools);
        animationDetails.AutoSize = true; animationDetails.MaximumSize = new System.Drawing.Size(950, 0); animationDetails.Name = "AnimationDetails";
        animationDetails.Margin = new Forms.Padding(2, 2, 2, 2);
        themeMutedLabels.Add(animationDetails);
        advancedAnimationPanel.Controls.Add(animationDetails);
        animationStrip.SizeChanged += delegate { LayoutAnimationStrip(); };
        advancedAnimationPanel.SizeChanged += delegate { LayoutAnimationStrip(); };
        animationDetails.SizeChanged += delegate { LayoutAnimationStrip(); };
        // A child label that changes text can wrap the tools onto one more row without changing the
        // strip size. The tools panel has AutoSize off, so follow the wrapped layout here.
        advancedAnimationTools.Layout += delegate {
            if (disposed || layingOutAdvancedAnimation || advancedAnimationTools.Parent == null) return;
            int wantedHeight = advancedAnimationTools.GetPreferredSize(new System.Drawing.Size(advancedAnimationTools.Width, 0)).Height;
            if (advancedAnimationTools.Height != wantedHeight) LayoutAnimationStrip();
        };

        animationStrip.Enabled = true;
        layout.Controls.Add(filters, 0, 0);
        layout.Controls.Add(animationStrip, 0, 1);choices.Dock = Forms.DockStyle.Fill; choices.Name = "ModelSource"; choices.HorizontalScrollbar = true; choices.IntegralHeight = false;

        choices.AccessibleName = "Model files";

        choices.AccessibleDescription = "Model files. List and grid layouts show the same entries; thumbnails show the first animation clip's visible frame (rest pose only when the model has no clip) and a click opens the full preview.";

        // Shared list styling: 52px owner-draw rows with 44px thumbnails, exactly like

        // the Maps/Fonts/Symbols sections. Plain-text rendering is unchanged.

        choices.DrawMode = Forms.DrawMode.OwnerDrawFixed; choices.ItemHeight = DqixThumbnailList.RowHeight;

        choices.DrawItem += DrawChoice;
        choices.MouseMove += delegate(object sender, Forms.MouseEventArgs e)
        {
            int at = choices.IndexFromPoint(e.Location);
            DqixModelContext context = at >= 0 && at < choices.Items.Count ? choices.Items[at] as DqixModelContext : null;
            DqixEmptyGeometryLabel reason = DqixEmptyGeometryLabelCatalog.FindForContext(context);
            contextReasonToolTip.SetToolTip(choices, reason == null ? "" : reason.Tooltip);
        };
        choices.MouseLeave += delegate { contextReasonToolTip.SetToolTip(choices, ""); };

        modelGrid.Appearance = previewAppearance;

        modelGrid.ItemActivated += delegate(DqixTileItem item) {

            DqixModelContext context = item == null ? null : item.Tag as DqixModelContext;

            if (context != null) { pendingGridSelect = context.Id; choices.SelectedItem = context; }

        };

        modelGrid.TilePainted += OnTilePainted;
        modelGrid.MouseMove += delegate(object sender, Forms.MouseEventArgs e)
        {
            DqixTileItem tile = modelGrid.ItemAt(e.Location);
            DqixModelContext context = tile == null ? null : tile.Tag as DqixModelContext;
            DqixEmptyGeometryLabel reason = DqixEmptyGeometryLabelCatalog.FindForContext(context);
            contextReasonToolTip.SetToolTip(modelGrid, reason == null ? "" : reason.Tooltip);
        };
        modelGrid.MouseLeave += delegate { contextReasonToolTip.SetToolTip(modelGrid, ""); };

        modelGrid.PageRequested += delegate(int direction) { ChangePage(direction); };

        choices.KeyDown += delegate(object sender, Forms.KeyEventArgs e) {

            if (e.KeyCode != Forms.Keys.Left && e.KeyCode != Forms.Keys.Right) return;

            ChangePage(e.KeyCode == Forms.Keys.Left ? -1 : 1);

            e.Handled = true; e.SuppressKeyPress = true;

        };

        modelGrid.AccessibleName = "Model tiles";

        modelGrid.AccessibleDescription = "Model files as a grid of thumbnails showing the first animation clip's visible frame (rest pose only when the model has no clip). Same entries and selection as the list.";

        try
        {
            string thumbnailWorkspace = options != null && !String.IsNullOrEmpty(options.Workspace) ? options.Workspace : null;
            if (thumbnailWorkspace != null)
            {
                thumbnailGenerator = new DqixModelBrowserThumbnailGenerator(this, resources);
                thumbnailLease = DqixThumbnailSchedulerHost.Acquire(thumbnailWorkspace, thumbnailGenerator, DqixThumbnailScheduler.ConfiguredMaxWorkers());
            }
        }
        catch (Exception error)
        {
            Trace.TraceError("Model thumbnail scheduler: " + error.Message);
            thumbnailLease = null;
            thumbnailGenerator = null;
        }

        canvas.Dock = Forms.DockStyle.Fill; canvas.BackColor = System.Drawing.Color.FromArgb(28, 32, 42);
                stageHost = new Forms.Panel { Dock = Forms.DockStyle.Fill, Name = "ModelStage", AutoScroll = false, BackColor = System.Drawing.Color.FromArgb(28, 32, 42) };
        var stage = stageHost;
        stage.Controls.Add(canvas);
        stateLabel.Dock = Forms.DockStyle.Fill; stateLabel.Name = "ModelState"; stateLabel.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        stateLabel.BackColor = System.Drawing.Color.FromArgb(28, 32, 42); stateLabel.ForeColor = System.Drawing.Color.White;
        stateLabel.Font = new System.Drawing.Font("Segoe UI", 11f); stateLabel.Visible = false;
        stage.Controls.Add(stateLabel);

                var viewButtons = new DqixModelButtonGroup();
        var tools = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, WrapContents = true, Name = "ModelTools", Margin = new Forms.Padding(0), Padding = new Forms.Padding(4, 1, 4, 1) };
        themePanels.Add(tools);

        // View group: Fit, Reset, Rotate, zoom and the light angle. One button size for the group.
        var viewGroup = GroupPanel("ModelViewGroup", false);
        viewGroup.Controls.Add(ModelButton(viewButtons, "Fit", "FitModel", DqixModelButtonKind.Secondary, delegate { Fit(); }));
        viewGroup.Controls.Add(ModelButton(viewButtons, "Reset", "ResetModel", DqixModelButtonKind.Secondary, delegate { ResetCamera(); }));

        dsScreenToggle.Text = "DS screen"; dsScreenToggle.Name = "DsScreenToggle"; dsScreenToggle.AccessibleName = "Authentic DS screen (256x192)";
        dsScreenToggle.Checked = dsScreen; dsScreenToggle.AutoSize = true; dsScreenToggle.Margin = new Forms.Padding(8, 3, 8, 1);
        dsScreenToggle.CheckedChanged += delegate { if (changing) return; DsScreen = dsScreenToggle.Checked; };
        themeChecks.Add(dsScreenToggle);
        viewGroup.Controls.Add(dsScreenToggle);

        AddViewToggle(viewGroup, lightingToggle, "Lighting", "ModelLighting", delegate { Lighting = lightingToggle.Checked; });
        AddViewToggle(viewGroup, wireframeToggle, "Wireframe", "ModelWireframe", delegate { Wireframe = wireframeToggle.Checked; });
        AddViewToggle(viewGroup, skeletonToggle, "Skeleton", "ModelSkeleton", delegate { Skeleton = skeletonToggle.Checked; });
        texturesToggle.Checked = raster.DrawTextured;
        AddViewToggle(viewGroup, texturesToggle, "Textures", "ModelTextures", delegate { Textures = texturesToggle.Checked; });
        boundsToggle.Checked = false;
        AddViewToggle(viewGroup, boundsToggle, "Bounds", "ModelBounds", delegate { ShowBounds = boundsToggle.Checked; });
        lightAngleLabel.Text = "Light 0 deg"; lightAngleLabel.Name = "ModelLightAngleLabel"; lightAngleLabel.AutoSize = true; lightAngleLabel.Margin = new Forms.Padding(8, 3, 2, 2);
        themeMutedLabels.Add(lightAngleLabel);
        lightAngle.Minimum = 0; lightAngle.Maximum = 360; lightAngle.TickFrequency = 45; lightAngle.Value = 0; lightAngle.AutoSize = false; lightAngle.Width = 100; lightAngle.Height = 26; lightAngle.Name = "ModelLightAngle"; lightAngle.AccessibleName = "Light angle"; lightAngle.Margin = new Forms.Padding(2, 2, 4, 1);
        lightAngle.ValueChanged += delegate { if (changing || settingLightAngle) return; LightAngle = lightAngle.Value; };
        viewGroup.Controls.Add(lightAngleLabel); viewGroup.Controls.Add(lightAngle);

        var rotate = ModelButton(viewButtons, "Rotate", "RotateModel", DqixModelButtonKind.Secondary, delegate { Orbit(-0.3, 0); }); rotate.AccessibleName = "Rotate left";
        var zoomIn = ModelButton(viewButtons, "+", "ZoomModelIn", DqixModelButtonKind.Secondary, delegate { Zoom(0.85); }); zoomIn.AccessibleName = "Zoom in";
        var zoomOut = ModelButton(viewButtons, "-", "ZoomModelOut", DqixModelButtonKind.Secondary, delegate { Zoom(1.15); }); zoomOut.AccessibleName = "Zoom out";
        viewGroup.Controls.Add(rotate); viewGroup.Controls.Add(zoomIn); viewGroup.Controls.Add(zoomOut);
        tools.Controls.Add(viewGroup);

        // Every model export lives under the top toolbar's context-aware Export button. The
        // animated GIF button stays in the controls panel hidden, like the other pages' export
        // buttons, so the top menu can invoke its existing handler, dialog and default name.
        // The separate preview export button is removed because the menu owns that action.
        var exportAnimated = ModelButton(null, "Export GIF...", "ExportAnimatedGif", DqixModelButtonKind.Quiet, delegate {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "Choose a destination for the animated export." })
                if (dialog.ShowDialog(this) == Forms.DialogResult.OK) { try { var r = ExportAnimatedPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 256, 192, 30); SetStatus("Animated exported: " + r.FilePath + " (" + r.FrameCount + " frames)"); } catch (Exception error) { SetStatus("Animated export unavailable: " + error.Message); } }
        });
        exportAnimated.AccessibleName = "Export animated GIF";
        exportAnimated.Visible = false;
        tools.Controls.Add(exportAnimated);

        // The status line gets its own dark strip so it sits with the preview surface, not as a
        // bright bar under the controls.
        status.AutoSize = false; status.AutoEllipsis = true; status.Name = "ModelStatus"; status.Dock = Forms.DockStyle.Fill; status.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        status.Margin = new Forms.Padding(0);
        statusHost = new Forms.Panel { Name = "ModelStatusHost", Dock = Forms.DockStyle.Fill, Height = 28, Margin = new Forms.Padding(0), Padding = new Forms.Padding(10, 3, 10, 3) };
        statusHost.Paint += delegate(object sender, Forms.PaintEventArgs e)
        {
            using (var pen = new System.Drawing.Pen(browserTheme.Border))
            {
                e.Graphics.DrawLine(pen, 0, 0, statusHost.Width, 0);
                e.Graphics.DrawLine(pen, 0, statusHost.Height - 1, statusHost.Width, statusHost.Height - 1);
            }
        };
        statusHost.Controls.Add(status);
        SetStatus("Indexing is on demand. Derived 3D previews are never native picks or replacement/export assets.");

        // The status strip row stays AutoSize so its height follows the strip at every DPI scale.
        layout.Controls.Add(tools, 0, 2); layout.Controls.Add(statusHost, 0, 3);
        meshPanel = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = false, ColumnCount = 2, RowCount = 1, Name = "ModelInspection", Height = 92, Margin = new Forms.Padding(4, 2, 4, 2), Padding = new Forms.Padding(0) };
        meshPanel.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Absolute, 210));
        meshPanel.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        meshPanel.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 100));
        partTree.Dock = Forms.DockStyle.Fill; partTree.Name = "ModelParts"; partTree.AccessibleName = "Model hierarchy: parts and skeleton nodes";
        partTree.AccessibleDescription = "Parts and skeleton nodes in stable order. Select a row to highlight it in the view, or click the model to select its row.";
        partTree.HideSelection = false; partTree.ShowLines = true; partTree.ShowRootLines = true; partTree.BorderStyle = Forms.BorderStyle.None; partTree.Margin = new Forms.Padding(0, 0, 4, 0);
        partTree.AfterSelect += delegate { TreeSelectionChanged(); };
        partTree.AfterExpand += delegate(object sender, Forms.TreeViewEventArgs e) { if (changingPart || disposed) return; RememberTreeExpansion(e.Node, true); };
        partTree.AfterCollapse += delegate(object sender, Forms.TreeViewEventArgs e) { if (changingPart || disposed) return; RememberTreeExpansion(e.Node, false); };
        meshInfo.Dock = Forms.DockStyle.Fill; meshInfo.Multiline = true; meshInfo.ReadOnly = true; meshInfo.ScrollBars = Forms.ScrollBars.Both; meshInfo.WordWrap = false;
        meshInfo.Name = "ModelInspectionText"; meshInfo.Font = new Font(System.Drawing.FontFamily.GenericMonospace, 8); meshInfo.Text = "No model loaded."; meshInfo.BorderStyle = Forms.BorderStyle.None;
        meshPanel.Controls.Add(partTree, 0, 0); meshPanel.Controls.Add(meshInfo, 1, 0);
        layout.Controls.Add(meshPanel, 0, 4);

        provenance.Multiline = true; provenance.ReadOnly = true; provenance.ScrollBars = Forms.ScrollBars.Both; provenance.WordWrap = false;
        provenance.Dock = Forms.DockStyle.Fill; provenance.Name = "ModelProvenance"; provenance.Font = new Font(System.Drawing.FontFamily.GenericMonospace, 8); provenance.BorderStyle = Forms.BorderStyle.None; provenance.Height = 150;
        detailTools.Dock = Forms.DockStyle.Top; detailTools.AutoSize = true; detailTools.Controls.Add(rebuild);
        var details = new Forms.Panel { Dock = Forms.DockStyle.Fill, Height = 185, AutoSize = true, Padding = new Forms.Padding(4, 0, 4, 4) };
        details.Controls.Add(provenance); details.Controls.Add(detailTools);layout.Controls.Add(details, 0, 5);

        var controls = new Forms.Panel { Dock = Forms.DockStyle.Fill, Name = "ModelControls", AutoScroll = true };
        controls.Controls.Add(layout);
        var stageSplit = new Forms.SplitContainer { Dock = Forms.DockStyle.Fill, Orientation = Forms.Orientation.Horizontal, Name = "ModelStageSplit", SplitterWidth = 6, Panel1MinSize = 120, Panel2MinSize = 120 };
        stageSplit.Panel1.AutoScroll = false;
        stageSplit.Panel2.AutoScroll = false;
        stageSplit.Panel1.Controls.Add(stage);
        stageSplit.Panel2.Controls.Add(controls);
        bool stageSplitSized = false;
        int stageSplitLastSet = -1;
        Action fitStageSplit = delegate
        {
            if (stageSplit.Height <= 0) return;
            int minimum = stageSplit.Panel1MinSize + stageSplit.SplitterWidth + stageSplit.Panel2MinSize;
            if (stageSplit.Height <= minimum) return;
            int maximum = stageSplit.Height - stageSplit.Panel2MinSize - stageSplit.SplitterWidth;
            // Give the preview more height on large windows, but reserve the measured controls
            // layout height at compact sizes so ModelControls does not need a vertical scrollbar.
            // This keeps the deterministic startup selection independent from splitter sizing.
            int controlsNeeded = Math.Max(1, layout.Height);
            int fitMaximum = Math.Max(stageSplit.Panel1MinSize, stageSplit.Height - stageSplit.SplitterWidth - controlsNeeded);
            int preferred = Math.Max(stageSplit.Panel1MinSize, Math.Min(maximum, (int)(stageSplit.Height * 0.64)));
            try
            {
                int distance = stageSplit.SplitterDistance;
                if (!stageSplitSized)
                {
                    stageSplitSized = true;
                    distance = preferred;
                }
                else if (stageSplitLastSet >= 0 && distance != stageSplitLastSet)
                {
                    // The user moved the splitter; keep that choice when it still fits.
                    distance = Math.Max(stageSplit.Panel1MinSize, Math.Min(maximum, distance));
                }
                else
                {
                    distance = preferred;
                }
                if (distance > fitMaximum) distance = fitMaximum;
                if (stageSplit.SplitterDistance != distance) stageSplit.SplitterDistance = distance;
                stageSplitLastSet = stageSplit.SplitterDistance;
                fittedLayoutHeight = layout.Height;
            }
            catch (InvalidOperationException) { }
            catch (ArgumentOutOfRangeException) { }
        };
        fitStageSplitAction = fitStageSplit;
        stageSplit.SizeChanged += delegate { fitStageSplit(); };
        // Selection updates change the options content while a load is in progress. Re-fitting
        // the stage splitter on each transient height change resized and repainted the whole
        // browser; fit once when the selection finishes and the layout height is final.
        layout.SizeChanged += delegate { if (!IsBusy && layout.Height != fittedLayoutHeight) fitStageSplit(); };
        controls.SizeChanged += delegate { fitStageSplit(); };
        var split = new Forms.SplitContainer { Width = 900, Dock = Forms.DockStyle.Fill, SplitterDistance = 260 };
        var browserListHost = new Forms.Panel { Dock = Forms.DockStyle.Fill, Name = "ModelListHost" };
        noMatchLabel.Name = "ModelNoMatch"; noMatchLabel.AutoSize = true; noMatchLabel.MaximumSize = new System.Drawing.Size(720, 0); noMatchLabel.Anchor = Forms.AnchorStyles.None; noMatchLabel.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        themeMutedLabels.Add(noMatchLabel);
        clearSearch.Name = "ModelClearSearch"; clearSearch.Text = "Clear search"; clearSearch.AutoSize = true; clearSearch.AccessibleName = "Clear model search"; clearSearch.Anchor = Forms.AnchorStyles.None;
        clearSearch.Click += delegate { SetSharedQuery(""); };
        noMatchPanel = new Forms.TableLayoutPanel { Name = "ModelNoMatchPanel", Dock = Forms.DockStyle.Fill, Visible = false, ColumnCount = 1, RowCount = 2 };
        noMatchPanel.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        noMatchPanel.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 50));
        noMatchPanel.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        noMatchPanel.Controls.Add(noMatchLabel, 0, 0); noMatchPanel.Controls.Add(clearSearch, 0, 1);
        browserListHost.Controls.Add(choices); browserListHost.Controls.Add(modelGrid); browserListHost.Controls.Add(noMatchPanel);
        split.Panel1.Controls.Add(browserListHost); split.Panel1.Controls.Add(browserFilterBar); split.Panel2.Controls.Add(stageSplit); Controls.Add(split);

        searchTimer.Interval = 200; searchTimer.Tick += delegate { searchTimer.Stop(); Filter(); };

        query.TextChanged += delegate {

            if (changing) return;

            if (!indexing) CancelPending(); searchTimer.Stop(); searchTimer.Start();

            if (QueryChanged != null) QueryChanged(query.Text);

        };

        selectedOnly.CheckedChanged += delegate { if (changing) return; if (!indexing) CancelPending(); Filter(); };

        groupFilter.SelectedIndexChanged += delegate { if (changing || disposed) return; if (!indexing) CancelPending(); Filter(); };
        thumbnailSizeBox.SelectedIndexChanged += delegate { if (settingThumbnailSize || disposed) return; SetThumbnailSize(thumbnailSizeBox.SelectedIndex); };

        choices.SelectedIndexChanged += delegate

        {

            if (changing) return;

            PreviewSelection();

        };

        choices.MouseWheel += delegate(object sender, Forms.MouseEventArgs e) { if (!disposed) DemoteVisibleThumbs(); };
        choices.KeyDown += delegate(object sender, Forms.KeyEventArgs e) { if (!disposed && (e.KeyCode == Forms.Keys.Up || e.KeyCode == Forms.Keys.Down || e.KeyCode == Forms.Keys.PageUp || e.KeyCode == Forms.Keys.PageDown)) DemoteVisibleThumbs(); };
        modelGrid.Scroll += delegate { if (!disposed) DemoteVisibleThumbs(); };

        changingClip = true;

        try { clipBox.Items.Add(RestClipLabel); clipBox.SelectedIndex = 0; }

        finally { changingClip = false; }

                clipBox.SelectedIndexChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { SelectClipIndex(clipBox.SelectedIndex - 1); }); };
        playAnimation.Click += delegate { GuardAnimation(delegate { if (animating) PauseAnimation(); else StartAnimation(); }); };
        stopAnimation.Click += delegate { GuardAnimation(delegate { StopAnimation(); }); };
        resetBindPose.Click += delegate { GuardAnimation(delegate { ResetBindPose(); }); };
        advancedAnimationToggle.Click += delegate { GuardAnimation(ToggleAdvancedAnimation); };
        normalAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(animationSpeedFactor == 1.0 ? MinAnimationSpeed : 1.0); }); };
        fasterAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(2.0); }); };
        fastestAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(4.0); }); };
        quickestAnimation.Click += delegate { GuardAnimation(delegate { SetAnimationSpeed(8.0); }); };

        libraryBox.SelectedIndexChanged += delegate { if (changing || disposed) return; attachLibraryButton.Enabled = crossContainerToggle.Checked && libraryBox.SelectedIndex >= 0; };

                animationScrub.ValueChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { ShowAnimationFrame(animationScrub.Value); }); };
        stepBackAnimation.Click += delegate { GuardAnimation(delegate { StepAnimation(-1); }); };
        stepForwardAnimation.Click += delegate { GuardAnimation(delegate { StepAnimation(1); }); };

        animationFrame.ValueChanged += delegate { if (changingClip || disposed) return; GuardAnimation(delegate { ShowAnimationFrame((int)animationFrame.Value); }); };

        UpdateAnimationControls();

    }

        DqixModelButton ModelButton(DqixModelButtonGroup group, string text, string name, DqixModelButtonKind kind, EventHandler action)
    {
        var button = new DqixModelButton { Text = text, Name = name, AccessibleName = text, Kind = kind };
        if (action != null) button.Click += action;
        if (group != null) group.Add(button);
        themeButtons.Add(button);
        return button;
    }

    // Kept for any caller that only needs a standard action button: secondary look, own size.
    DqixModelButton Button(string text, string name, EventHandler action)
    {
        return ModelButton(null, text, name, DqixModelButtonKind.Secondary, action);
    }

    Forms.Label MutedLabel(string text, int left, int top, int right, int bottom)
    {
        var label = new Forms.Label { Text = text, AutoSize = true, Margin = new Forms.Padding(left, top, right, bottom) };
        themeMutedLabels.Add(label);
        return label;
    }

    // A job group: its own flow panel with space before it and, for every group after the first,
    // a thin separator line in the theme border colour.
    Forms.FlowLayoutPanel GroupPanel(string name, bool separator)
    {
        var group = new Forms.FlowLayoutPanel { Name = name, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, WrapContents = true,
            Margin = new Forms.Padding(separator ? 14 : 0, 0, 4, 0), Padding = new Forms.Padding(0), FlowDirection = Forms.FlowDirection.LeftToRight };
        if (separator)
            group.Paint += delegate(object sender, Forms.PaintEventArgs e)
            {
                using (var pen = new System.Drawing.Pen(browserTheme.Border)) e.Graphics.DrawLine(pen, 2, 6, 2, Math.Max(8, group.Height - 7));
            };
        groupPanels.Add(group);
        return group;
    }// Every status write goes through here so the animation suffix can be appended without disturbing

    // the existing base sentences. With no clips the suffix is empty and status is byte-identical.

    void SetStatus(string text)

    {

        statusBase = text;

        string shown = text + AnimationStatusSuffix();

        if (!String.Equals(status.Text, shown, StringComparison.Ordinal)) status.Text = shown;

    }

    // UI event handlers must never let an exception escape.

    void GuardAnimation(Action action)

    {

        try { action(); }

        catch (Exception error) { LastError = error.Message; SetStatus("Animation error: " + error.Message); }

    }

    void Ui(int request, Action action)

    {

        if (disposed || IsDisposed) return;

        if (!IsHandleCreated)
        {
            // Keep the completion so a slow load cannot be lost while the control is being parented.
            lock (pendingUi) pendingUi.Add(new KeyValuePair<int, Action>(request, action));
            return;
        }

        try { BeginInvoke(new Action(delegate { if (!disposed && !IsDisposed && request == version) action(); })); }

        catch (InvalidOperationException)
        {
            lock (pendingUi) pendingUi.Add(new KeyValuePair<int, Action>(request, action));
        }

    }

    protected override void OnHandleCreated(EventArgs e)

    {

        base.OnHandleCreated(e);

        KeyValuePair<int, Action>[] queued;

        ScheduleThumbnailFlush();

        lock (pendingUi) { if (pendingUi.Count == 0) return; queued = pendingUi.ToArray(); pendingUi.Clear(); }

        foreach (var item in queued)

        {

            int request = item.Key; Action action = item.Value;

            try { BeginInvoke(new Action(delegate { if (!disposed && !IsDisposed && request == version) action(); })); }

            catch (InvalidOperationException) { }

        }

    }

    void ClearScene(bool keepAnimationLayout = false)

    {

        PinCurrentModelCache(null);
        CurrentResult = null; CurrentContext = null; provenance.Clear();
        if (partTree != null)
        {
            changingPart = true;
            try
            {
                partTree.Nodes.Clear();
                var none = new Forms.TreeNode("No selection") { Name = "none", Tag = new ModelTreeTag() };
                partTree.Nodes.Add(none);
                partTree.SelectedNode = none;
            }
            finally { changingPart = false; }
        }
        if (meshInfo != null) meshInfo.Text = "No model loaded.";
        if (stateLabel != null) stateLabel.Visible = false;
        raster.OverlayLines.Clear(); raster.BoundsLines.Clear(); raster.MarkerLines.Clear(); raster.HighlightPart = -1; SelectedPartIndex = -1; selectedJointIndex = -1;
        Action<int> jointChanged = JointSelectionChanged; if (jointChanged != null) jointChanged(-1);
                ReleaseRenderBitmaps();

        if (surface != null) surface.Image = null;

                if (viewport != null) viewport.Children.Clear();

        if (keepAnimationLayout) ResetAnimationForSelection();

        else ResetAnimationState();

    }

    // A selection transition keeps the animation strip's layout in place until the new model

    // arrives; only the list contents and enabled state change, so the options panel does not

    // reflow between two loaded models.

    void ResetAnimationForSelection()
    {
        StopAnimationTimer();
        clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1; lastMaterialFrame = -1; restPositions = null; restFallbackClipTime = double.NaN; turnedFallbackYaw = double.NaN;
        if (disposed || IsDisposed) return;
        changingClip = true;
        try
        {
            clipBox.BeginUpdate();
            clipBox.Items.Clear();
            clipBox.Items.Add(RestClipLabel);
            clipBox.SelectedIndex = 0;
            clipBox.EndUpdate();
            animationFrame.Minimum = 0; animationFrame.Maximum = 0;
            if (animationFrame.Value != 0) animationFrame.Value = 0;
            animationScrub.Minimum = 0; animationScrub.Maximum = 0;
            if (animationScrub.Value != 0) animationScrub.Value = 0;
        }
                finally { changingClip = false; }
        if (advancedAnimationPanel.Visible) SetAdvancedAnimationVisible(false);
        // Clear the Play/Pause state and the recovery actions at once, so the transport never keeps
        // the previous model's "Pause" label or Retry button while the new model loads.
        lastLoadFailed = false; lastLoadCancelled = false;
        UpdateAnimationControls();
    }

    public void CancelPending() { CancelPending(false); }

    void CancelPending(bool keepAnimationLayout)

    {

        bool wasBusy = IsBusy;
        version++;

        StopPrewarm();

        if (cancellation != null) { try { cancellation.Cancel(); } catch (ObjectDisposedException) { } cancellation = null; }

                IsBusy = false; indexing = false; cancel.Enabled = false; LastError = null;
        // A cancel of a running load leaves Retry available for the selected row (no auto retry).
        lastLoadFailed = false; lastLoadCancelled = wasBusy && choices.SelectedItem != null;
        ClearScene(keepAnimationLayout);
        UpdateActionControls();

        SetStatus("Cancelled/selection changed. No stale model is displayed.");

    }

    public void Suspend()

    {

        active = false; searchTimer.Stop(); FreezePlaybackTime(); StopAnimationTimer(); UpdateAnimationControls();

        // Pause the inactive section: drop queued-but-unstarted thumbnails so background work

        // stops, but keep ready bitmaps, the disk cache and the loaded preview for resume.

        StopPrewarm(); CancelAllThumbs(true, false);

        if (IsBusy) CancelPending();

    }

    public void SetSelectedAsset(string id)

    {

        if (SelectedAssetId == id) return;

        SelectedAssetId = id;

        if (selectedOnly.Checked) { if (!indexing) CancelPending(); Filter(); }

    }

    public void UseSelectedTextureOnly(bool value) { selectedOnly.Checked = value; }

    public string GroupFilter
    {
        get { return groupFilter.SelectedItem == null ? DqixModelCatalogGroups.All : Convert.ToString(groupFilter.SelectedItem, CultureInfo.InvariantCulture); }
        set
        {
            string target = value ?? DqixModelCatalogGroups.All;
            int index = Array.FindIndex(DqixModelCatalogGroups.Names, n => String.Equals(n, target, StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new ArgumentException("Unknown model filter group: " + target, "value");
            if (groupFilter.SelectedIndex != index) groupFilter.SelectedIndex = index;
        }
    }

    public bool ShowAnimationsPanel
    {
        get { return animationsPanelToggle.Checked; }
        set { if (animationsPanelToggle.Checked != value) animationsPanelToggle.Checked = value; }
    }

    // Set by Avalonia when it owns the clip picker and transport controls.
    public bool UseExternalAnimationControls { get; set; }

    public void Activate(string selectedAsset)

    {

        active = true;

        SetSelectedAsset(selectedAsset);

        if (index == null && !IsBusy) StartIndex();

        else if (index != null && !IsBusy && CurrentResult == null) PreviewSelection();

        EnsurePrewarm();

    }

    // The saved index is an artefact: deleting it by hand, or pressing this, only costs one rebuild.

    public void RebuildIndex()

    {

        if (disposed) return;

        try { DqixNsbtxLibrary.Forget(options == null ? null : options.Workspace); } catch (Exception) { }
        try { DqixModelIndexCache.Delete(options); }

        catch (Exception error) { LastError = error.Message; }

        StartIndex();

    }

    public void StartIndex()

    {

        if (schedulingPaused || shutdownStarted || disposed) return;

        CancelPending(); index = null; indexFailed = false; session.BeginIndexLoad(); Filter();

        int request = version; var source = new CancellationTokenSource(); cancellation = source;

                IsBusy = true; indexing = true; UpdateActionControls();
        SetStatus("Loading - discovering model files. No models are being converted yet.");

        Interlocked.Increment(ref activeWorkers);

        ThreadPool.QueueUserWorkItem(delegate

        {

            try

            {

                DqixModelIndexCache.Note note;

                var ready = DqixModelIndexCache.Open(resources, library, options, source.Token,

                    message => Ui(request, delegate { SetStatus(message); }), out note);

                Ui(request, delegate {

                    // Publish readiness only with the UI completion and its notification. A worker
                    // must not make IndexReady true before host callbacks can observe that state.
                    index = ready; session.CompleteIndexLoad(true); IsBusy = false; indexing = false; cancel.Enabled = false; UpdateActionControls(); Filter();

                    IndexSource = note.FromCache ? "cache" : "rebuilt"; IndexSeconds = note.Seconds;

                    IndexCachePath = note.CachePath; IndexNote = note.Detail; SetStatus(note.Detail);

                    if (IndexReadyChanged != null) IndexReadyChanged();

                });

            }

                        catch (OperationCanceledException) { Ui(request, delegate { IsBusy = false; indexing = false; UpdateActionControls(); SetStatus("Model indexing cancelled."); }); }

            catch (Exception error) { Ui(request, delegate { session.CompleteIndexLoad(false); IsBusy = false; indexing = false; indexFailed = true; UpdateActionControls(); LastError = error.Message; SetStatus("Preview unavailable: model list could not load. " + error.Message); if (IndexReadyChanged != null) IndexReadyChanged(); }); }

            finally { source.Dispose(); Interlocked.Decrement(ref activeWorkers); }

        });

    }

    void Filter(string contextId = null)

    {

        FilterPage(contextId, true);

    }

    public bool ChangePage(int direction)

    {

        int target = modelPage + Math.Sign(direction);

        if (target < 0 || target >= PageCount || target == modelPage) return false;

        modelPage = target;

        FilterPage(null, false);

        return true;

    }

    void FilterPage(string contextId, bool resetPage)

    {

        if (disposed) return;

        string keepId = contextId;

        DqixModelContext kept = choices.SelectedItem as DqixModelContext;

        if (keepId == null && kept != null) keepId = kept.Id;

        if (keepId == null) keepId = pendingGridSelect;

        filterVersion++;
        StopPrewarm(); CancelAllThumbs(true, false); ClearDisplayThumbnails();


        int generation = filterVersion;

        string text = query.Text.Trim();
        string group = GroupFilter;

        Stopwatch filterClock = Stopwatch.StartNew();

        var filtered = index == null ? new List<DqixModelContext>() : index.Contexts.Where(context =>

            (group == DqixModelCatalogGroups.All || String.Equals(DqixModelCatalogGroups.GroupOf(context), group, StringComparison.Ordinal)) &&

            (!selectedOnly.Checked || SelectedAssetId != null && context.AssetIds.Contains(SelectedAssetId)) &&

            (text == "" || context.Source.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || context.OriginalId.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

        matchingContextCount = filtered.Count;
        string trimmedQuery = query.Text.Trim();
        bool noMatch = index != null && matchingContextCount == 0 && trimmedQuery.Length > 0;
        if (noMatch)
        {
            noMatchLabel.Text = "No models match \"" + trimmedQuery + "\". Clear search to show all " + index.Contexts.Count.ToString("N0", CultureInfo.InvariantCulture) + " models.";
            noMatchPanel.Visible = true;
            noMatchPanel.BringToFront();
        }
        else noMatchPanel.Visible = false;

        if (resetPage) modelPage = 0;

        if (contextId != null)

        {

            int target = filtered.FindIndex(c => c.Id == contextId);

            if (target >= 0) modelPage = target / PageSize;

        }

        modelPage = Math.Max(0, Math.Min(modelPage, PageCount - 1));

        // A new filter/search makes queued-but-unstarted thumbnails stale: drop them so the

        // bounded worker serves the new page first. In-flight work runs to its keyed completion

        // and repaint guards keep it off this page. The loaded preview is untouched.



        changing = true;

        int top = 0;

        try { top = Math.Max(0, choices.TopIndex); }

        catch (Exception) { top = 0; }

        try

        {

            choices.BeginUpdate(); choices.Items.Clear();

            foreach (var context in filtered.Skip(modelPage * PageSize).Take(PageSize))

                choices.Items.Add(context);

            choices.SelectedIndex = choices.Items.Count == 0 ? -1 : 0;

            if (keepId != null)

                foreach (DqixModelContext context in choices.Items)

                    if (context.Id == keepId) { choices.SelectedItem = context; break; }

            if (contextId != null)

                foreach (DqixModelContext context in choices.Items)

                    if (context.Id == contextId) { choices.SelectedItem = context; break; }

            try

            {

                int selected = Math.Max(0, choices.SelectedIndex);

                choices.TopIndex = Math.Max(0, Math.Min(Math.Max(0, choices.Items.Count - 1), choices.SelectedIndex >= 0 ? Math.Min(top, selected) : top));

            }

            catch (Exception) { }

            choices.EndUpdate();

        }

        finally { changing = false; }
        pageContextIds = new HashSet<string>(choices.Items.OfType<DqixModelContext>().Where(c => c != null).Select(c => c.Id), StringComparer.Ordinal);
        DqixModelContext current = choices.SelectedItem as DqixModelContext;


        if (current != null) pendingGridSelect = current.Id;

        if (modelGridLayout) BuildGrid(pendingGridSelect);

        if (generation != filterVersion) return;

        LastModelFilterMilliseconds = filterClock.Elapsed.TotalMilliseconds;
        thumbMetrics.RecordHeartbeat(filterClock.Elapsed.TotalMilliseconds);

                UpdateActionControls();
        if (index != null)

        {

            int verified = index.Contexts.Count(c => c.LastDisposition.StartsWith("Verified", StringComparison.Ordinal));

            int unavailable = index.Contexts.Count(c => c.LastDisposition.StartsWith("Unavailable", StringComparison.Ordinal));

            SetStatus(matchingContextCount + " matching / " + index.Contexts.Count + " model files | page " + (modelPage + 1) + " of " + PageCount + ". Requested previews: " +

                verified + " with all textures, " + unavailable + " unavailable. Unopened files are not verified previews. Selecting a file starts its preview.");

        }

        if (PageChanged != null) PageChanged();

        if (!indexing)
        {
            PreviewSelection();
            if (active && index != null) RestartPrewarm();
        }

    }

    // ---- M2 common browsing: list/grid parity (section 2 rules 3-7, section 3) ----

    public DqixPreviewAppearance PreviewAppearance

    {

        get { return previewAppearance; }

        set

        {

            if (value == null) throw new ArgumentNullException("value");

            previewAppearance = value;

            if (modelGrid != null) modelGrid.Appearance = value;

            if (!disposed && !IsDisposed) Invalidate(true);

        }

    }

    public bool GridLayout { get { return modelGridLayout; } }

    // Thumbnail tile size choice for the grid. The store is rebuilt at the new tile image area,
    // so the renderer and disk cache are asked for a tile at that exact size; Small keeps the old
    // 102x102 tile area and never renders larger tiles. The selection survives layout toggles.
    public event Action ThumbnailSizeChanged;
    public int ThumbnailSizeIndex { get { return thumbnailSizeIndex; } set { SetThumbnailSize(value); } }
    public System.Drawing.Size ThumbnailTileSize { get { return new System.Drawing.Size(modelGrid.TileWidth, modelGrid.TileHeight); } }
    public int ThumbnailSizeCount { get { return DqixModelThumbnailSizes.Names.Length; } }
    public static string[] ThumbnailSizeNames { get { return (string[])DqixModelThumbnailSizes.Names.Clone(); } }

    void SetThumbnailSize(int value)
    {
        int size = DqixModelThumbnailSizes.Clamp(value);
        if (thumbnailSizeBox.SelectedIndex != size)
        {
            settingThumbnailSize = true;
            try { thumbnailSizeBox.SelectedIndex = size; } finally { settingThumbnailSize = false; }
        }
        bool changed = size != thumbnailSizeIndex;
        thumbnailSizeIndex = size;
        System.Drawing.Size tile = DqixModelThumbnailSizes.TileSize(size);
        if (modelGrid.TileWidth != tile.Width) modelGrid.TileWidth = tile.Width;
        if (modelGrid.TileHeight != tile.Height) modelGrid.TileHeight = tile.Height;
        if (!changed) return;
        StopPrewarm();
        CancelAllThumbs(true, false);
        ClearDisplayThumbnails();
        if (modelGridLayout)

        {
            DqixModelContext keep = choices.SelectedItem as DqixModelContext;
            if (keep == null && pendingGridSelect != null && index != null)
                keep = index.Contexts.FirstOrDefault(c => c.Id == pendingGridSelect);
            BuildGrid(keep == null ? null : keep.Id);
        }
        if (active) RestartPrewarm();
        Action changedHandler = ThumbnailSizeChanged;
        if (changedHandler != null) changedHandler();
    }

    // Toggling layout preserves the selected source/context, query, filters and the

    // loaded preview; only the presentation switches. Scroll position is restored

    // to the selected entry.

    public void SetGridLayout(bool value)

    {

        DqixModelContext keep = choices.SelectedItem as DqixModelContext;

        if (keep == null && pendingGridSelect != null && index != null)

            keep = index.Contexts.FirstOrDefault(c => c.Id == pendingGridSelect);

        int top = 0;

        try { top = Math.Max(0, choices.TopIndex); }

        catch (Exception) { top = 0; }

        modelGridLayout = value;

        choices.Visible = !value;

        modelGrid.Visible = value;

        modelGrid.Appearance = previewAppearance;
        StopPrewarm();
        CancelAllThumbs(true, false);
        ClearDisplayThumbnails();
        if (value) BuildGrid(keep == null ? null : keep.Id);


        else if (keep != null)

        {

            changing = true;

            try { choices.SelectedItem = keep; }

            finally { changing = false; }

            try { choices.TopIndex = Math.Max(0, Math.Min(Math.Max(0, choices.Items.Count - 1), top)); }

            catch (Exception) { }

        }

        if (keep != null) pendingGridSelect = keep.Id;

        if (active) RestartPrewarm();

    }

    // Per-item capabilities are determined per selected item/context, not just by tab.

    // Verified geometry with a loaded result is Ready; verified-but-unopened is PreviewOnly;

    // explicit-untextured geometry stays PreviewOnly with the untextured flag (never an

    // unrelated fallback image); rejections are Unavailable/MetadataOnly with reasons.

    DqixBrowserItemDescriptor Describe(DqixModelContext context)

    {

        DqixBrowserItemDescriptor item = new DqixBrowserItemDescriptor();

        if (context == null) return item;

        item.Identity = context.Id ?? "";

        item.Label = context.Source ?? "";

        string state = context.LastDisposition ?? "";

        bool loaded = CurrentContext != null && CurrentResult != null && CurrentContext.Id == context.Id;

        DqixAssetCapability modelCapability = DqixAssetCapabilityAdapter.FromStatus(

            context.Id ?? "", context.SourceSHA256 ?? "", "model", "NSBMD", state,

            context.IndexError ?? context.LastDisposition ?? "", "runtime-status", "inferred");

        if (state.StartsWith("Verified", StringComparison.Ordinal) ||

            state.StartsWith("Geometry with explicit untextured", StringComparison.Ordinal))

        {

            modelCapability.PreviewStatus = DqixAssetPreviewStatus.Viewable;

            modelCapability.ReasonCode = DqixAssetCapabilityReasonCodes.None;

            modelCapability.PreviewStatusText = "viewable";

        }

        item.AssetCapability = modelCapability;

        if (state.StartsWith("Unavailable", StringComparison.Ordinal))

        {

            item.State = DqixBrowserItemState.Unavailable;

            item.UnavailableReason = state;

            item.Subtitle = "preview unavailable";

            item.Capabilities = DqixBrowserCapability.MetadataOnly;

        }

        else if (state.StartsWith("Verified", StringComparison.Ordinal))

        {

            item.State = loaded ? DqixBrowserItemState.Ready : DqixBrowserItemState.PreviewOnly;

            item.Subtitle = loaded ? "ready" : "preview only";

            // Pure native flat-colour geometry has no texture by construction (honest diffuse

            // colour, never pink); mixed textured/flat scenes stay plain preview-only.

            if (state.StartsWith("Verified native flat", StringComparison.Ordinal))

            {

                item.Subtitle = "explicitly untextured";

                item.ExplicitlyUntextured = true;

            }

            item.Capabilities = DqixBrowserCapability.StillImage | DqixBrowserCapability.TimedPreview | DqixBrowserCapability.InterpolatedSampling;

        }

        else if (state.StartsWith("Geometry with explicit untextured", StringComparison.Ordinal))

        {

            item.State = loaded ? DqixBrowserItemState.Ready : DqixBrowserItemState.PreviewOnly;

            item.Subtitle = "explicitly untextured";

            item.ExplicitlyUntextured = true;

            item.Capabilities = DqixBrowserCapability.StillImage | DqixBrowserCapability.TimedPreview | DqixBrowserCapability.InterpolatedSampling;

        }

        else if (!String.IsNullOrEmpty(context.IndexError))

        {

            item.State = DqixBrowserItemState.MetadataOnly;

            item.Subtitle = "metadata only";

            item.UnavailableReason = context.IndexError;

            item.Capabilities = DqixBrowserCapability.MetadataOnly;

        }

        else

        {

            item.State = DqixBrowserItemState.Loading;

            item.Subtitle = "not loaded";

            item.Capabilities = DqixBrowserCapability.StillImage;

        }

        item.Detail = context.OriginalId ?? "";
        DqixEmptyGeometryLabelCatalog.ApplyForContext(context, item);

        return item;

    }

    private void DrawChoice(object sender, Forms.DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= choices.Items.Count) return;
        DqixModelContext context = choices.Items[e.Index] as DqixModelContext;
        if (context == null) return;
        DqixBrowserItemDescriptor described = Describe(context);
        System.Drawing.Size thumbSize = DqixThumbnailList.ImageSize;
        string key = ThumbKey(context.Id, thumbSize.Width, thumbSize.Height);
        Bitmap image = null;
        bool failed = false;
        bool rejected = !String.IsNullOrEmpty(context.IndexError);
        if (!rejected)
        {
            if (!displayThumbs.TryGetValue(key, out image)) image = null;
            failed = displayErrors.Contains(key);
            if (image == null && !failed && !schedulingPaused && !disposed && !shutdownStarted)
            {
                bool selectedRow = Object.ReferenceEquals(choices.SelectedItem, context);
                if (selectedRow) EnsureThumbnail(context, thumbSize.Width, thumbSize.Height, DqixThumbnailPriority.Selected);
                else
                {
                    EnsureThumbnail(context, thumbSize.Width, thumbSize.Height, DqixThumbnailPriority.Visible);
                    for (int ahead = 1; ahead <= 3 && e.Index + ahead < choices.Items.Count; ahead++)
                    {
                        DqixModelContext neighbor = choices.Items[e.Index + ahead] as DqixModelContext;
                        if (neighbor != null) EnsurePrefetch(neighbor, thumbSize.Width, thumbSize.Height);
                    }
                }
            }
        }
        string subtitle = described.Subtitle;
        string error = !String.IsNullOrEmpty(described.UnavailableReason)
            ? described.UnavailableReason : failed ? "preview unavailable" : null;
        DqixThumbnailList.PaintRow(e, previewAppearance, image, context.Source, subtitle,
            false, Forms.CheckState.Unchecked, error, image == null && !failed);
    }

    private void BuildGrid(string keepId)
    {
        modelGrid.Reset();
        modelGrid.ShowChecks = false;
        modelGrid.ShowSubtitles = false;
        foreach (object value in choices.Items) modelGrid.Items.Add(CreateTile((DqixModelContext)value));
        modelGrid.Finish();
        // Request on visible-tile paint only; prefetch stays bounded to nearby tiles.
        if (keepId != null) SelectTile(keepId);
        else if (pendingGridSelect != null) SelectTile(pendingGridSelect);
    }

    private DqixTileItem CreateTile(DqixModelContext context)
    {
        System.Drawing.Size area = modelGrid.ImageArea;
        string key = ThumbKey(context.Id, area.Width, area.Height);
        Bitmap image = null;
        bool failed = false;
        if (String.IsNullOrEmpty(context.IndexError))
        {
            if (!displayThumbs.TryGetValue(key, out image)) image = null;
            failed = displayErrors.Contains(key);
        }
        DqixBrowserItemDescriptor described = Describe(context);
        return new DqixTileItem
        {
            Tag = context, Title = context.Source,
            Subtitle = described.Subtitle, Image = image, ShowCheck = false,
            ShowSubtitle = DqixEmptyGeometryLabelCatalog.FindForContext(context) != null,
            Error = !String.IsNullOrEmpty(described.UnavailableReason)
                ? described.UnavailableReason : failed ? "preview unavailable" : null
        };
    }

    // Thumbnails load lazily only for tiles actually painted, exactly like the list rows.
    private void OnTilePainted(DqixTileItem item)
    {
        if (!modelGridLayout || disposed || shutdownStarted || schedulingPaused) return;
        DqixModelContext context = item == null ? null : item.Tag as DqixModelContext;
        if (context == null || !String.IsNullOrEmpty(context.IndexError)) return;
        System.Drawing.Size area = modelGrid.ImageArea;
        string key = ThumbKey(context.Id, area.Width, area.Height);
        if (item.Image != null || displayThumbs.ContainsKey(key) || displayErrors.Contains(key)) return;
        bool selectedTile = Object.ReferenceEquals(item, modelGrid.SelectedItem);
        if (selectedTile) EnsureThumbnail(context, area.Width, area.Height, DqixThumbnailPriority.Selected);
        else
        {
            EnsureThumbnail(context, area.Width, area.Height, DqixThumbnailPriority.Visible);
            int index = modelGrid.Items.IndexOf(item);
            for (int ahead = 1; ahead <= 4 && index >= 0 && index + ahead < modelGrid.Items.Count; ahead++)
            {
                DqixModelContext neighbor = modelGrid.Items[index + ahead].Tag as DqixModelContext;
                if (neighbor != null) EnsurePrefetch(neighbor, area.Width, area.Height);
            }
        }
    }

    // Batched UI apply: one repaint per drained completion batch.
    private void RefreshGridTiles()
    {
        if (disposed || IsDisposed) return;
        Stopwatch refreshClock = Stopwatch.StartNew();
        System.Drawing.Size size = ThumbnailRequestSize;
        if (modelGridLayout && modelGrid != null && modelGrid.Items.Count > 0)
        {
            foreach (DqixTileItem item in modelGrid.Items)
            {
                DqixModelContext context = item.Tag as DqixModelContext;
                if (context == null) continue;
                string key = ThumbKey(context.Id, size.Width, size.Height);
                Bitmap image;
                if (displayThumbs.TryGetValue(key, out image)) { item.Image = image; item.Error = null; }
                else
                {
                    item.Image = null;
                    if (displayErrors.Contains(key)) item.Error = "preview unavailable";
                }
            }
            if (!IsDisposed) { try { modelGrid.Invalidate(); } catch (Exception) { } }
        }
        if (choices != null && !choices.IsDisposed) { try { choices.Invalidate(); } catch (Exception) { } }
        thumbMetrics.RecordHeartbeat(refreshClock.Elapsed.TotalMilliseconds);
    }

    private void SelectTile(string identity)
    {
        if (String.IsNullOrEmpty(identity)) return;
        foreach (DqixTileItem item in modelGrid.Items)
        {
            DqixModelContext context = item.Tag as DqixModelContext;
            if (context != null && context.Id == identity)
            {
                modelGrid.SetSelected(item);
                if (!disposed && !shutdownStarted && !schedulingPaused)
                {
                    System.Drawing.Size area = modelGrid.ImageArea;
                    EnsureThumbnail(context, area.Width, area.Height, DqixThumbnailPriority.Selected);
                }
                return;
            }
        }
    }

    // ---- Background thumbnail prewarm through the shared scheduler ----
    // Plan order: visible page rows, then the rest of the current filter, both at
    // Background, then unvisited indexed assets during idle time. A bounded window of
    // requests is kept in the scheduler; each completion feeds the next item.
    public bool PrewarmRunning { get { return Volatile.Read(ref prewarmOutstanding) > 0; } }
    public int PrewarmExamined { get { return Volatile.Read(ref prewarmExamined); } }
    public int PrewarmGenerated { get { return Volatile.Read(ref prewarmGenerated); } }
    public int PrewarmSkipped { get { return Volatile.Read(ref prewarmSkipped); } }
    public int PrewarmTotal { get { return Volatile.Read(ref prewarmTotal); } }

    void StopPrewarm()
    {
        prewarmPlan = null;
        prewarmPlanIndex = 0;
        prewarmWindowOutstanding = 0;
        prewarmPlanSerial++;
        foreach (ThumbEntry entry in new List<ThumbEntry>(thumbEntries.Values))
        {
            bool prewarmOnly = false, shared = false;
            lock (entry.Gate)
            {
                if (entry.Done || !entry.Prewarm) continue;
                if (entry.Interactive) { entry.Prewarm = false; shared = true; }
                else prewarmOnly = true;
            }
            if (shared) Interlocked.Decrement(ref prewarmOutstanding);
            else if (prewarmOnly) CancelThumbEntry(entry);
        }
    }

    void EnsurePrewarm()
    {
        if (disposed || shutdownStarted || schedulingPaused || !active) return;
        if (thumbnailLease == null || (prewarmRenderer == null && resources == null)) return;
        if (IsBusy || Volatile.Read(ref activeWorkers) > 0) return;
        if (prewarmPlan != null) { FeedPrewarm(); return; }
        if (index == null) return;
        DqixModelContext[] page = choices.Items.OfType<DqixModelContext>().Where(c => c != null).ToArray();
        string text = query.Text.Trim(), group = GroupFilter;
        bool selectedOnlyFilter = selectedOnly.Checked; string assetId = SelectedAssetId;
        List<PrewarmItem> plan = new List<PrewarmItem>(index.Contexts.Count);
        HashSet<string> planned = new HashSet<string>(StringComparer.Ordinal);
        foreach (DqixModelContext context in page)
        {
            if (context == null || String.IsNullOrEmpty(context.Id) || !String.IsNullOrEmpty(context.IndexError) || !planned.Add(context.Id)) continue;
            PrewarmItem item = new PrewarmItem(); item.Context = context; item.Priority = DqixThumbnailPriority.Background; plan.Add(item);
        }
        foreach (DqixModelContext context in index.Contexts)
        {
            if (context == null || String.IsNullOrEmpty(context.Id) || !String.IsNullOrEmpty(context.IndexError) || planned.Contains(context.Id)) continue;
            bool matches = (group == DqixModelCatalogGroups.All || String.Equals(DqixModelCatalogGroups.GroupOf(context), group, StringComparison.Ordinal)) &&
                (!selectedOnlyFilter || (assetId != null && context.AssetIds.Contains(assetId))) &&
                (text == "" || context.Source.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || context.OriginalId.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
            if (!matches) continue;
            planned.Add(context.Id);
            PrewarmItem item = new PrewarmItem(); item.Context = context; item.Priority = DqixThumbnailPriority.Background; plan.Add(item);
        }
        foreach (DqixModelContext context in index.Contexts)
        {
            if (context == null || String.IsNullOrEmpty(context.Id) || !String.IsNullOrEmpty(context.IndexError) || !planned.Add(context.Id)) continue;
            PrewarmItem item = new PrewarmItem(); item.Context = context; item.Priority = DqixThumbnailPriority.Idle; plan.Add(item);
        }
        if (plan.Count == 0) return;
        prewarmPlanSerial++;
        prewarmPlan = plan;
        prewarmPlanIndex = 0;
        prewarmWindowOutstanding = 0;
        Interlocked.Exchange(ref prewarmTotal, plan.Count);
        Interlocked.Exchange(ref prewarmExamined, 0);
        Interlocked.Exchange(ref prewarmGenerated, 0);
        Interlocked.Exchange(ref prewarmSkipped, 0);
        FeedPrewarm();
    }

    void FeedPrewarm()
    {
        if (disposed || shutdownStarted || schedulingPaused || IsBusy || Volatile.Read(ref activeWorkers) > 0) return;
        if (prewarmPlan == null || thumbnailLease == null) return;
        System.Drawing.Size size = ThumbnailRequestSize;
        while (prewarmWindowOutstanding < PrewarmWindow && prewarmPlanIndex < prewarmPlan.Count)
        {
            PrewarmItem item = prewarmPlan[prewarmPlanIndex++];
            DqixModelContext context = item.Context;
            if (context == null || !String.IsNullOrEmpty(context.IndexError)) continue;
            string key = ThumbKey(context.Id, size.Width, size.Height);
            if (displayThumbs.ContainsKey(key) || displayErrors.Contains(key))
            {
                Interlocked.Increment(ref prewarmExamined);
                continue;
            }
            ThumbEntry existing;
            if (thumbEntries.TryGetValue(key, out existing))
            {
                bool attached = false, finished = false;
                lock (existing.Gate)
                {
                    if (existing.Done || existing.Cancelled) finished = true;
                    else if (!existing.Prewarm) { existing.Prewarm = true; existing.PlanSerial = prewarmPlanSerial; attached = true; }
                    else finished = true;
                }
                if (attached)
                {
                    Interlocked.Increment(ref prewarmOutstanding);
                    prewarmWindowOutstanding++;
                }
                else if (finished) Interlocked.Increment(ref prewarmExamined);
                continue;
            }
            ThumbEntry entry = CreateThumbEntry(context, size.Width, size.Height, item.Priority, false, true, prewarmPlanSerial);
            if (entry == null)
            {
                Interlocked.Increment(ref prewarmExamined);
                Interlocked.Increment(ref prewarmSkipped);
                continue;
            }
            prewarmWindowOutstanding++;
        }
    }

    public void RestartPrewarm()
    {
        if (disposed || shutdownStarted || schedulingPaused || !active) return;
        StopPrewarm();
        EnsurePrewarm();
    }

    private Bitmap RenderModelThumbnail(DqixModelContext context, int maxWidth, int maxHeight, int generation, CancellationToken token)
    {
        return RenderModelThumbnailCore(context, maxWidth, maxHeight, generation, true, token);
    }

    // Bump when the visual thumbnail recipe or raster fallbacks change so cached blanks rebuild.
    public const string ThumbnailRasterVersion = "dqix-model-raster-12";

    // Thumbnail raster options use the same face and alpha rules as the main preview: single-sided
    // parts cull back faces, double-sided parts render both faces, and real alpha stays in use.
    // Both fallbacks run per model only when the normal render leaves zero visible pixels.
    public static DqixModelRasterOptions ThumbnailRasterOptions()
    {
        return ThumbnailRasterOptions(256, 256);
    }

    // Existing model thumbnail path for other tabs (Equipment & Items). The caller runs this on a
    // thumbnail worker; the method resolves one model context from the same saved model index,
    // loads its mesh and renders through RenderModelThumbnailCore with the shared disk/memory
    // thumbnail cache. It never opens a second renderer and it does not touch UI state.
    public Bitmap TryRenderResourceThumbnail(string source, string originalId, int maxWidth, int maxHeight, CancellationToken token, out string cause)
    {
        cause = "";
        if (disposed || resources == null) { cause = "The model viewer is not ready."; return null; }
        try
        {
            DqixModelIndex current = index;
            if (current == null)
            {
                lock (equipmentThumbnailGate)
                {
                    current = index;
                    if (current == null && equipmentThumbnailIndex == null && options != null && !String.IsNullOrEmpty(options.Workspace))
                    {
                        DqixModelIndexCache.Note note;
                        equipmentThumbnailIndex = DqixModelIndexCache.Open(resources, library, options, token, null, out note);
                    }
                    if (current == null) current = equipmentThumbnailIndex;
                }
            }
            if (current == null) { cause = "The model index is not available."; return null; }
            DqixModelContext context = null;
            string wanted = NormalizeModelSource(source);
            foreach (DqixModelContext candidate in current.Contexts)
            {
                if (candidate == null) continue;
                if (!String.IsNullOrEmpty(originalId) && String.Equals(candidate.OriginalId, originalId, StringComparison.Ordinal)) { context = candidate; break; }
                if (wanted.Length > 0 && String.Equals(NormalizeModelSource(candidate.Source), wanted, StringComparison.OrdinalIgnoreCase)) { context = candidate; break; }
            }
            if (context == null) { cause = "No model index entry matches " + (String.IsNullOrEmpty(source) ? "this resource" : source) + "."; return null; }
            if (!String.IsNullOrEmpty(context.IndexError)) { cause = context.IndexError; return null; }
            Bitmap bitmap = RenderModelThumbnailCore(context, Math.Max(1, Math.Min(256, maxWidth)), Math.Max(1, Math.Min(256, maxHeight)), 0, false, token);
            if (bitmap == null) cause = "The model thumbnail could not be rendered for this row.";
            return bitmap;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) { cause = error.Message; return null; }
    }

    static string NormalizeModelSource(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        string text = value.Replace('/', '\\').Trim();
        int arrow = text.IndexOf('>');
        if (arrow >= 0)
            text = text.Substring(0, arrow).Trim() + " > " + text.Substring(arrow + 1).Trim();
        return text;
    }

    // The 44x44 list image point-samples a small raster; thin or large models can fall between
    // samples and come out blank. Render that small image at 6x (264x264, about the same
    // resolution as the 256x192 full preview) and box-downsample it instead. Larger grid tiles
    // keep their existing 1x cost.
    public static DqixModelRasterOptions ThumbnailRasterOptions(int maxWidth, int maxHeight)
    {
        return new DqixModelRasterOptions
        {
            Sampling = DqixModelSampling.Nearest, TwoSided = false, HonorDoubleSided = true,
            FallbackTwoSidedWhenBlank = true, FallbackIgnoreAlphaWhenBlank = true, FallbackTurnedYawWhenBlank = true, TurnedYaw = DqixModelThumbnailRecipe.TurnedYaw,
            Supersample = maxWidth <= 64 && maxHeight <= 64 ? 6 : 1,
            BackgroundR = DqixModelThumbnailRecipe.NeutralR,
            BackgroundG = DqixModelThumbnailRecipe.NeutralG,
            BackgroundB = DqixModelThumbnailRecipe.NeutralB
        };
    }

    // Pose selection and rendering moved to DqixThumbnailGenerator (Phase 2); this legacy path
    // keeps its cache and revalidates pixels through the same shared pose rule.
    private Bitmap RenderModelThumbnailCore(DqixModelContext context, int maxWidth, int maxHeight, int generation, bool pageBound, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context == null || resources == null) return null;
        if (!String.IsNullOrEmpty(context.IndexError)) return null;
        if (disposed || (pageBound && generation != filterVersion)) throw new OperationCanceledException("Thumbnail page changed.");
        maxWidth = Math.Max(1, Math.Min(256, maxWidth));
        maxHeight = Math.Max(1, Math.Min(256, maxHeight));
        DqixThumbnailScheduler scheduler = ThumbScheduler;
        if (scheduler == null) return null;
        Stopwatch clock = Stopwatch.StartNew();
        DqixThumbnailIdentity identity;
        try { identity = ThumbnailIdentity(context, maxWidth, maxHeight); }
        catch (Exception) { return null; }
        DqixThumbnailResult result = null;
        DqixThumbnailSubscription subscription = null;
        using (ManualResetEventSlim done = new ManualResetEventSlim(false))
        {
            try
            {
                DqixThumbnailRequest request = new DqixThumbnailRequest();
                request.RequestId = "sync-" + context.Id + "-" + maxWidth.ToString(CultureInfo.InvariantCulture) + "x" + maxHeight.ToString(CultureInfo.InvariantCulture) + "-" + Interlocked.Increment(ref thumbRequestCounter).ToString(CultureInfo.InvariantCulture);
                request.Context = context;
                request.Identity = identity;
                request.Priority = DqixThumbnailPriority.Selected;
                subscription = scheduler.Subscribe(request);
                Action<DqixThumbnailResult> changed = delegate(DqixThumbnailResult value)
                {
                    result = value;
                    try { done.Set(); } catch (ObjectDisposedException) { }
                };
                subscription.Changed += changed;
                DqixThumbnailResult immediate = subscription.Result;
                if (immediate != null) result = immediate;
                while (result == null)
                {
                    if (token.IsCancellationRequested || disposed || (pageBound && generation != filterVersion))
                    {
                        subscription.Cancel();
                        throw new OperationCanceledException("Thumbnail page changed.");
                    }
                    if (done.Wait(25))
                    {
                        if (result == null) result = subscription.Result;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (result != null && result.Image != null) { try { result.Image.Dispose(); } catch (Exception) { } }
                throw;
            }
            catch (Exception error)
            {
                Trace.TraceError("Model thumbnail " + context.Source + ": " + error.Message);
                if (result != null && result.Image != null) { try { result.Image.Dispose(); } catch (Exception) { } }
                return null;
            }
            finally
            {
                if (subscription != null) { try { subscription.Dispose(); } catch (Exception) { } }
            }
        }
        if (result != null && result.Status == DqixThumbnailStatus.Ready && result.Image != null)
        {
            if (result.FromMasterCache) thumbMetrics.RecordWarm(clock.Elapsed.TotalMilliseconds);
            else thumbMetrics.RecordCold(clock.Elapsed.TotalMilliseconds);
            return result.Image;
        }
        if (result != null && result.Image != null) { try { result.Image.Dispose(); } catch (Exception) { } }
        return null;
    }

    public string ThumbnailMetrics()

    {

        long bytes = thumbnailLease == null ? 0 : thumbnailLease.Cache.MasterDiskBytes;

        return thumbMetrics.Summarize(bytes);

    }

    void PreviewSelection()

    {

        if (choices.SelectedItem == null) { CancelPending(); SetStatus("No model selected. No model preview is displayed."); return; }

                if (active) StartPreview(false);

        else UpdateActionControls();
    }

    public void SelectContext(string contextId)

    {

        Stopwatch selectionClock = Stopwatch.StartNew();

        ClearCurrentModelAnimationCache();

        if (index == null) throw new InvalidOperationException("Wait for model index.");

        var selected = index.Contexts.Single(c => c.Id == contextId);

        bool queryChanged = query.Text != "";

        changing = true;

        try { selectedOnly.Checked = false; groupFilter.SelectedIndex = 0; query.Clear(); searchTimer.Stop(); }

        finally { changing = false; }

        if (queryChanged && QueryChanged != null) QueryChanged(query.Text);

        Filter(selected.Id);

        LastModelSelectionMilliseconds = selectionClock.Elapsed.TotalMilliseconds;

    }

    // A file opened from the catalog (a package member or a loose model) gets a context of its own, so
    // the Models panel shows it with no second pick. It is not added to the texture library and it
    // claims no verified texture binding: textures and clips come from the file and its siblings only.
    // A file opened from the catalog (a package member or a loose model) gets a context of its own, so
    // the Models panel shows it with no second pick. The copy lives inside the workspace under
    // VIEWER_USER_DATA\opened and is identified like any other context, so the normal verification runs.
    public string OpenLooseModel(string nativePath)
    {
        if (String.IsNullOrEmpty(nativePath) || !File.Exists(nativePath)) throw new FileNotFoundException("Model file not found.", nativePath);
        if (index == null) throw new InvalidOperationException("Wait for model index.");
        string key = Path.GetFullPath(nativePath);
        string known;
        if (openedPaths.TryGetValue(key, out known))
        {
            foreach (DqixModelContext existing in index.Contexts)
            {
                if (!String.Equals(existing.Id, known, StringComparison.Ordinal)) continue;
                SelectContext(known);
                if (!active) StartPreview(false);
                return known;
            }
        }
        DqixModelContext context = resources.RegisterLooseModel(nativePath, CancellationToken.None);
        index.Contexts.Add(context);
        openedPaths[key] = context.Id;
        SelectContext(context.Id);
        if (!active) StartPreview(false);
        return context.Id;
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

        if (schedulingPaused || shutdownStarted || disposed) return;

        var selected = choices.SelectedItem as DqixModelContext;

        if (selected == null) throw new InvalidOperationException("Choose an explicit model source.");

        activeSessionLoad = session.RequestModel(selected.Id);

        CancelPending(true); int request = version; var source = new CancellationTokenSource(); cancellation = source;

                IsBusy = true;
        lastLoadFailed = false; lastLoadCancelled = false;
        lastTextureError = null;
        UpdateActionControls();

        SetStatus("Loading - checking one model file and its original textures...");
        if (stateLabel != null) { stateLabel.Text = "Loading model..." + (String.IsNullOrEmpty(selected.Source) ? "" : "\n" + selected.Source); stateLabel.Visible = true; stateLabel.BringToFront(); }

        Interlocked.Increment(ref activeWorkers);

        long modelQueuedTicks = Stopwatch.GetTimestamp();

        ThreadPool.QueueUserWorkItem(delegate

        {

            double workerQueueWaitMilliseconds = (Stopwatch.GetTimestamp() - modelQueuedTicks) * 1000.0 / Stopwatch.Frequency;

            try

            {

                Stopwatch modelLoadWatch = Stopwatch.StartNew();
                var result = resources.Load(selected, forceRebuild, source.Token, message => Ui(request, delegate { SetStatus(message); }), crossContainerAttached ? crossContainerAnimations : null);
                modelLoadWatch.Stop();
                long modelLoadDispatchTicks = Stopwatch.GetTimestamp();

                Ui(request, delegate

                {

                    LastModelLoadWorkMilliseconds = modelLoadWatch.Elapsed.TotalMilliseconds;
                    LastModelLoadUiDispatchMilliseconds = (Stopwatch.GetTimestamp() - modelLoadDispatchTicks) * 1000.0 / Stopwatch.Frequency;
                    LastModelWorkerQueueWaitMilliseconds = workerQueueWaitMilliseconds;

                    try

                    {

                        materialAnimation = result.Mesh.MaterialTracks.Count > 0 || result.Mesh.PatternClips.Count > 0;

                        if (materialAnimationToggle.Checked != materialAnimation) materialAnimationToggle.Checked = materialAnimation;

                        Present(result); CurrentContext = selected; CurrentResult = result; selected.LastDisposition = result.Disposition;
                        if (activeSessionLoad != null)
                        {
                            session.CompleteModelLoad(selected.Id, activeSessionLoad.Generation,
                                new DqixModelSessionScene
                                {
                                    ContextId = selected.Id,
                                    BoundsCenter = new DqixModelSessionVector3(homeCenter.X, homeCenter.Y, homeCenter.Z),
                                    BoundsRadius = homeRadius,
                                    PartCount = result.Mesh == null || result.Mesh.Parts == null ? 0 : result.Mesh.Parts.Count
                                });
                        }

                        Action changed = SelectionChanged;

                        if (changed != null) changed();

                        PrepareAnimation();
                        // The initial fit in PresentSoftware runs before CurrentResult is set and
                        // therefore permits the blank-frame alpha fallback. Refit after the
                        // default clip pose is selected so only pixels that the active clip really
                        // draws determine the initial camera.
                        if (!legacyWpf) FitVisibleRasterContent(result);

                        UpdatePatternFrameIndicator(true);

                        provenance.Text = result.Provenance; LastError = lastTextureError;

                         bool emptyGeometry = result.Mesh.Parts == null || result.Mesh.Parts.Count == 0 || result.Mesh.Triangles == 0;
                         if (emptyGeometry)
                             SetStatus("Preview empty - this model has no drawable triangles. " +
                                 (lastTextureError == null ? "" : "Texture load: " + lastTextureError + " ") +
                                 (String.IsNullOrEmpty(selected.AnimationIndexWarning) ? "" : selected.AnimationIndexWarning + " ") +
                                 "Inspection lists its materials and limits; exports use original data. See Details.");
                         else
                         SetStatus((result.TexturedMaterials + result.FlatColorMaterials < result.Mesh.Parts.Count ? "Some textures unavailable - pink surfaces have no verified original texture. " : "Preview only - ") +

                             (lastTextureError == null ? "" : "Texture load: " + lastTextureError + " ") +

                             (String.IsNullOrEmpty(selected.AnimationIndexWarning) ? "" : selected.AnimationIndexWarning + " ") +

                             (result.Mesh.NonplanarQuads > 0 ? "Nonplanar surfaces use approximate triangulation. " : "") +

                             "Drag to rotate, scroll to zoom. Static approximation; exports use original PNGs. See Details for verification and limitations.");

                    }

                    catch (Exception error) { ClearScene(); LastError = error.Message; SetStatus("Preview unavailable: " + error.Message); if (stateLabel != null) { stateLabel.Text = "Preview unavailable: " + error.Message; stateLabel.Visible = true; stateLabel.BringToFront(); } selected.LastDisposition = "Unavailable renderer"; }

                                        IsBusy = false; cancel.Enabled = false; UpdateActionControls();

                    if (!disposed && fitStageSplitAction != null && optionsLayout != null && optionsLayout.Height != fittedLayoutHeight) fitStageSplitAction();

                    EnsurePrewarm();

                    { Action loadedHandler = ModelLoaded; if (loadedHandler != null) loadedHandler(); }

                });

            }

                        catch (OperationCanceledException) { Ui(request, delegate { IsBusy = false; cancel.Enabled = false; UpdateActionControls(); if (stateLabel != null) stateLabel.Visible = false; SetStatus("Model preview cancelled."); EnsurePrewarm(); }); }

            catch (Exception error)

            {

                Ui(request, delegate

                {

                    ClearScene(); selected.LastDisposition = "Unavailable: " + error.Message; LastError = error.Message;
                    if (activeSessionLoad != null) session.CompleteModelLoad(selected.Id, activeSessionLoad.Generation, false);
                    if (stateLabel != null) { stateLabel.Text = "Preview unavailable: " + error.Message; stateLabel.Visible = true; stateLabel.BringToFront(); }

                    SetStatus("Preview unavailable — " + error.Message);

                    provenance.Text = selected.Source + Environment.NewLine + selected.SourcePath + Environment.NewLine +

                        "Native identity: " + selected.NativeSHA256 + Environment.NewLine + error.Message + Environment.NewLine + DqixModelResources.Limitations;

                    IsBusy = false; cancel.Enabled = false; lastLoadFailed = true; lastLoadCancelled = false; UpdateActionControls();
                    if (!disposed && fitStageSplitAction != null && optionsLayout != null && optionsLayout.Height != fittedLayoutHeight) fitStageSplitAction();
                    EnsurePrewarm();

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

        wpf.MouseWheel += delegate(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            double width = wpf.ActualWidth, height = wpf.ActualHeight;
            if (!(width > 0) || !(height > 0)) { Zoom(e.Delta > 0 ? 0.85 : 1.15); return; }
            System.Windows.Point p = e.GetPosition(wpf);
            ZoomAtNdc(e.Delta > 0 ? 0.85 : 1.15, (p.X / width) * 2.0 - 1.0, 1.0 - (p.Y / height) * 2.0, width / Math.Max(1.0, height));
        };

    }

    void EnsureSoftwareRenderer()

    {

        if (surface != null) return;

        surface = new Forms.PictureBox { Dock = Forms.DockStyle.None, Anchor = Forms.AnchorStyles.Top | Forms.AnchorStyles.Left, AutoSize = false, BorderStyle = Forms.BorderStyle.None, Name = "ModelSurface", SizeMode = Forms.PictureBoxSizeMode.Normal,

            BackColor = System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB) };

        surface.MouseDown += delegate(object sender, Forms.MouseEventArgs e)

        {

            dragging = true;

            mouseDownX = e.X; mouseDownY = e.Y; mouseMoved = false;

            panning = e.Button == Forms.MouseButtons.Middle ||
                (e.Button == Forms.MouseButtons.Left && (Forms.Control.ModifierKeys & Forms.Keys.Shift) == Forms.Keys.Shift);

            lastMouse = new System.Windows.Point(e.X, e.Y); surface.Capture = true;

        };

        surface.MouseUp += delegate(object sender, Forms.MouseEventArgs e)

        {

            bool click = dragging && !mouseMoved && !panning && e.Button == Forms.MouseButtons.Left;

            dragging = false; panning = false; surface.Capture = false;

            if (click) { try { SelectPartAt(e.X, e.Y); } catch (Exception error) { LastError = error.Message; } }

        };

        surface.MouseMove += delegate(object sender, Forms.MouseEventArgs e)

        {

            if (!dragging) return;

            if (Math.Abs(e.X - mouseDownX) + Math.Abs(e.Y - mouseDownY) > 3) mouseMoved = true;

            double dx = e.X - lastMouse.X, dy = e.Y - lastMouse.Y;

            if (panning) Pan(dx, dy); else Orbit(dx * 0.01, dy * 0.01);

            lastMouse = new System.Windows.Point(e.X, e.Y);

        };

        surface.MouseWheel += delegate(object sender, Forms.MouseEventArgs e) { ZoomAt(e.Delta > 0 ? 0.85 : 1.15, e.X, e.Y); };

        surface.Resize += delegate { if (!syncingSurface) RelayoutSurface(); };
        // The software viewport sits directly in the stage, above the canvas, so the stage's Layout
        // event can size it on every window resize, splitter move and maximize.
        if (!legacyWpf && host != null) host.Visible = false;
        Forms.Control viewportParent = canvas.Parent ?? canvas;
        viewportParent.Controls.Add(surface);
        surface.BringToFront();
        surface.Bounds = viewportParent.ClientRectangle;
        // Size the viewport after the stage has laid out its children. Doing it on Resize was too
        // early: the layout engine then put the viewport back to its old bounds.
        viewportParent.Layout += delegate
        {
            if (surface == null || surface.Parent != viewportParent) return;
            System.Drawing.Rectangle area = viewportParent.ClientRectangle;
            if (surface.Bounds != area)
            {
                syncingSurface = true;
                surface.Bounds = area;
                syncingSurface = false;
                RelayoutSurface();
            }
        };

    }

    void PreviewSessionChanged(object sender, EventArgs e)
    {
        Dqix.Rendering.DqixPreviewSession session = previewSession;
        Dqix.Rendering.RenderFrameOptions sessionOptions = session.RenderOptions;
        raster.BackgroundR = sessionOptions.BackgroundR;
        raster.BackgroundG = sessionOptions.BackgroundG;
        raster.BackgroundB = sessionOptions.BackgroundB;
        raster.ProjectionMode = (DqixModelProjectionMode)(int)session.ProjectionMode;
        raster.OrthographicSize = session.OrthographicSize;
        center = new Point3D(session.ModelCenter.X, session.ModelCenter.Y, session.ModelCenter.Z);
        radius = session.ModelRadius;
        // Keep the browser's double-precision camera values when the session reports only the
        // expected float conversion noise. Meaningful external camera changes still become the
        // browser state, while a reset to pitch 0.15 remains 0.15 instead of 0.150000006.
        if (Math.Abs(yaw - session.Yaw) > 0.000001) yaw = session.Yaw;
        if (Math.Abs(pitch - session.Pitch) > 0.000001) pitch = session.Pitch;
        if (Math.Abs(distance - session.Distance) > 0.000001) distance = session.Distance;
        if (surface != null)
        {
            surface.BackColor = System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            surfaceBackgroundKey = -1; surfaceNeedsBackground = true;
        }
        if (CurrentResult != null) UpdateCamera();
    }

    static System.Numerics.Vector3 ToRenderVector(Point3D p)
    {
        return new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z);
    }

    DqixModelCamera BuildCamera()

    {

        previewSession.SynchronizeCameraState((float)yaw, (float)pitch, (float)Math.Max(0.000001, distance));
        return new DqixModelCamera { Center = DqixModelWindowsGeometry.ToVector3(center), Radius = radius, Distance = distance, Yaw = yaw, Pitch = pitch, FieldOfView = session.Camera.FieldOfView, NearFactor = session.Camera.NearFactor, FarFactor = session.Camera.FarFactor };

    }

    void PreviewSessionChanged(object sender, EventArgs e)
    {
        Dqix.Rendering.RenderFrameOptions sessionOptions = previewSession.RenderOptions;
        raster.BackgroundR = sessionOptions.BackgroundR;
        raster.BackgroundG = sessionOptions.BackgroundG;
        raster.BackgroundB = sessionOptions.BackgroundB;
        raster.ProjectionMode = previewSession.ProjectionMode;
        raster.OrthographicSize = previewSession.OrthographicSize;
        center = new Point3D(previewSession.ModelCenter.X, previewSession.ModelCenter.Y, previewSession.ModelCenter.Z);
        radius = previewSession.ModelRadius;
        yaw = previewSession.Yaw;
        pitch = previewSession.Pitch;
        distance = previewSession.Distance;
        if (surface != null)
        {
            surface.BackColor = System.Drawing.Color.FromArgb(raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            surfaceBackgroundKey = -1;
            surfaceNeedsBackground = true;
        }
        if (CurrentResult != null) UpdateCamera();
    }

    static System.Numerics.Vector3 ToRenderVector(Point3D point)
    {
        return new System.Numerics.Vector3((float)point.X, (float)point.Y, (float)point.Z);
    }

    double Aspect()

    {

        if (legacyWpf) return host == null ? 1 : Math.Max(0.1, host.Width / (double)Math.Max(1, host.Height));

        if (externalRenderWidth > 0 && externalRenderHeight > 0) return Math.Max(0.1, externalRenderWidth / (double)externalRenderHeight);

        if (dsScreen || surface == null || surface.ClientSize.Width <= 0 || surface.ClientSize.Height <= 0) return ScreenWidth / (double)ScreenHeight;

        return Math.Max(0.1, surface.ClientSize.Width / (double)Math.Max(1, surface.ClientSize.Height));

    }

    void PinCurrentModelCache(DqixModelResult result)
    {
        string next = result == null ? null : result.CacheDirectory;
        if (String.Equals(pinnedCacheDirectory, next, StringComparison.OrdinalIgnoreCase)) return;
        if (resources != null && !String.IsNullOrEmpty(pinnedCacheDirectory)) resources.UnpinCacheDirectory(pinnedCacheDirectory);
        pinnedCacheDirectory = next;
        if (resources != null && !String.IsNullOrEmpty(next)) resources.PinCacheDirectory(next);
    }
    DqixModelTexture PartTexture(DqixModelPart part)
    {
        if (part == null || !part.HasTextureCoordinates) return null;
        // Only the texture this material resolved is drawn. If its current path is missing or
        // unreadable, return null so the rasterizer shows the missing-texture marker; never
        // substitute the rest/base texture for a different material frame.
        DqixModelTexture texture = LoadPartTexture(part, part.TexturePath, false);
        if (texture != null) DqixModelWindowsGeometry.ApplyAddressing(texture, part);
        return texture;
    }
    DqixModelTexture LoadPartTexture(DqixModelPart part, string path, bool isBase)
    {
        if (String.IsNullOrEmpty(path)) return null;
        if (path.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0) return null;
        DqixModelTexture texture;
        if (textureByPath.TryGetValue(path, out texture)) return texture;
        if (!System.IO.File.Exists(path)) return null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                DqixViewerStartup.NoLinks(path);
                string recorded = isBase ? part.BaseTextureSHA256 : part.TextureSHA256;
                if (!String.IsNullOrEmpty(recorded))
                {
                    bool hashOk = true;
                    try { hashOk = DqixModelResources.Hash(path, CancellationToken.None) == recorded; }
                    catch { hashOk = false; }
                    if (!hashOk)
                    {
                        // Derived cache file differs from recorded hash: trust the file and refresh the hash.
                        try
                        {
                            string fresh = DqixModelResources.Hash(path, CancellationToken.None);
                            if (isBase) part.BaseTextureSHA256 = fresh; else part.TextureSHA256 = fresh;
                        }
                        catch { }
                    }
                }
                texture = DqixModelWindowsGeometry.LoadTexture(path);
                textureByPath[path] = texture;
                lastTextureError = null;
                return texture;
            }
            catch (IOException ex) { lastTextureError = ex.Message; if (attempt == 2) return null; System.Threading.Thread.Sleep(1); }
            catch (UnauthorizedAccessException ex) { lastTextureError = ex.Message; if (attempt == 2) return null; System.Threading.Thread.Sleep(1); }
            catch (Exception ex) { lastTextureError = ex.GetType().Name + ": " + ex.Message; return null; }
        }
        return null;
    }

    void RelayoutSurface()

    {

        if (surface == null) return;

        if (surface.ClientSize.Width <= 0 || surface.ClientSize.Height <= 0) return;

        RefitForViewportChange();

        if (CurrentResult != null) RenderSoftwareFrame(CurrentResult);

    }

    // Active clips keep real alpha on every part that produces visible pixels.
    // A blank alpha part gets an isolated ignore-alpha retry, so it cannot disable real alpha on neighboring parts.
    int RenderCurrent(DqixModelFrame target, DqixModelCamera camera, IList<DqixModelPart> parts)
    {
        bool clipActive = clipIndex >= 0 && CurrentResult != null && CurrentResult.Mesh != null
            && clipIndex < CurrentResult.Mesh.Clips.Count;
        if (!clipActive)
            return DqixModelRasterizer.Render(target, camera, parts, PartTexture, raster, CancellationToken.None);

        bool savedIgnoreAlpha = raster.FallbackIgnoreAlphaWhenBlank;
        raster.FallbackIgnoreAlphaWhenBlank = false;
        try
        {
            int submitted = DqixModelRasterizer.Render(target, camera, parts, PartTexture, raster, CancellationToken.None);
            RenderClipPartAlphaFallbacks(target, camera, parts);
            return submitted;
        }
        finally { raster.FallbackIgnoreAlphaWhenBlank = savedIgnoreAlpha; }
    }

    void RenderClipPartAlphaFallbacks(DqixModelFrame target, DqixModelCamera camera, IList<DqixModelPart> parts)
    {
        if (target == null || parts == null || parts.Count == 0) return;
        if (clipPartFrame == null || clipPartFrame.Width != target.Width || clipPartFrame.Height != target.Height
            || clipPartFrame.TransparentOutput != target.TransparentOutput)
        {
            clipPartFrame = target.TransparentOutput
                ? new DqixModelFrame(target.Width, target.Height)
                : new DqixModelFrame(target.Width, target.Height, target.BackgroundR, target.BackgroundG, target.BackgroundB);
        }

        clipPartScratch.Clear();
        foreach (DqixModelPart part in parts)
        {
            if (part == null || part.HiddenByNodeVisibility || part.Indices == null || part.Positions == null) continue;
            DqixModelTexture texture = PartTexture(part);
            // Opaque parts cannot become visible by ignoring alpha. Check parts with proven texture,
            // material, or native polygon alpha evidence only.
            if (!part.HasAlpha && part.NativeAlpha == 31 && (texture == null || !texture.HasAlphaEvidence)) continue;

            clipPartScratch.Clear();
            clipPartScratch.Add(part);
            raster.FallbackIgnoreAlphaWhenBlank = false;
            DqixModelRasterizer.Render(clipPartFrame, camera, clipPartScratch, PartTexture, raster, CancellationToken.None);
            if (clipPartFrame.HasVisibleGeometry) continue;

            raster.FallbackIgnoreAlphaWhenBlank = true;
            try
            {
                DqixModelRasterizer.Render(clipPartFrame, camera, clipPartScratch, PartTexture, raster, CancellationToken.None);
            }
            finally { raster.FallbackIgnoreAlphaWhenBlank = false; }
            if (!clipPartFrame.HasVisibleGeometry) continue;

            float[] destinationDepth = target.Depth;
            float[] fallbackDepth = clipPartFrame.Depth;
            byte[] destinationPixels = target.Pixels;
            byte[] fallbackPixels = clipPartFrame.Pixels;
            bool copied = false;
            for (int pixel = 0; pixel < fallbackDepth.Length; pixel++)
            {
                float depth = fallbackDepth[pixel];
                if (!(depth > destinationDepth[pixel])) continue;
                int offset = pixel * 4;
                bool background = target.TransparentOutput
                    ? destinationPixels[offset + 3] == 0
                    : destinationPixels[offset] == target.BackgroundB
                        && destinationPixels[offset + 1] == target.BackgroundG
                        && destinationPixels[offset + 2] == target.BackgroundR;
                if (!background) continue;
                destinationPixels[offset] = fallbackPixels[offset];
                destinationPixels[offset + 1] = fallbackPixels[offset + 1];
                destinationPixels[offset + 2] = fallbackPixels[offset + 2];
                destinationPixels[offset + 3] = fallbackPixels[offset + 3];
                destinationDepth[pixel] = depth;
                copied = true;
            }
            if (copied) target.HasVisibleGeometry = true;
        }
        raster.FallbackIgnoreAlphaWhenBlank = false;
    }

    bool GpuRenderingRequested(out string reason) { return GpuRenderingRequestedForMesh(out reason, CurrentResult == null ? null : CurrentResult.Mesh); }

    bool GpuRenderingRequestedForMesh(out string reason, DqixModelMesh mesh)
    {
        if (gpuModeChecked) { reason = "measurement override"; return gpuRequested; }
        string source;
        Dqix.Rendering.RenderBackendKind requested = Dqix.Rendering.RenderBackendSelector.Resolve(null, out source);
        if (requested == Dqix.Rendering.RenderBackendKind.OpenGL || requested == Dqix.Rendering.RenderBackendKind.Software)
        {
            reason = source + " override";
            return requested == Dqix.Rendering.RenderBackendKind.OpenGL;
        }

        if (mesh != null && mesh.Parts != null && mesh.Parts.Count > 0 && mesh.Triangles > 0)
        {
            reason = (animating ? "GPU selected: animated model preview (" : "GPU selected: model preview (")
                + mesh.Triangles + " triangles, " + mesh.Parts.Count + " parts)";
            return true;
        }
        reason = mesh == null || mesh.Parts == null ? "software selected: no decoded model"
            : "software selected: model has no drawable triangles (" + mesh.Triangles + " triangles, " + mesh.Parts.Count + " parts)";
        return false;
    }

    // Which renderer the last frame used, and why. "software (default)" unless DQIX_RENDER_BACKEND
    // asks for opengl; a GPU failure falls back to the software renderer and says so here.
    public string GpuStatus
    {
        get
        {
            string reason;
            bool requestGpu = GpuRenderingRequested(out reason);
            if (gpuViewport == null) return requestGpu ? "OpenGL selected; not initialized: " + reason : reason;
            string status = gpuViewport.Status;
            status += !String.IsNullOrEmpty(lastRenderBackend) ? " | " + lastRenderBackend + " drew: " + lastRenderBackendReason : " | selected: " + reason;
            if (!string.IsNullOrEmpty(gpuLastError)) status += " | last error: " + gpuLastError;
            return status;
        }
    }

    public double LastModelLoadWorkMilliseconds { get; private set; }
    public double LastModelLoadUiDispatchMilliseconds { get; private set; }
    public double LastModelSelectionMilliseconds { get; private set; }
    public double LastModelFilterMilliseconds { get; private set; }
    public double LastModelWorkerQueueWaitMilliseconds { get; private set; }
    public double LastSoftwareRasterMilliseconds { get; private set; }
    public double LastGpuPipelineMilliseconds { get; private set; }
    public double LastSurfaceConversionMilliseconds { get; private set; }
    public double LastSurfacePresentationMilliseconds { get; private set; }
    public double LastGpuContextCreateMilliseconds { get; private set; }
    public double LastGpuShaderCompileLinkMilliseconds { get; private set; }
    public double LastGpuSceneBuildMilliseconds { get; private set; }
    public double LastGpuSceneUpdateMilliseconds { get; private set; }
    public double LastGpuTextureUploadMilliseconds { get; private set; }
    public double LastGpuGeometryUploadMilliseconds { get; private set; }
    public double LastGpuFrameSetupMilliseconds { get; private set; }
    public double LastGpuDrawMilliseconds { get; private set; }
    public double LastGpuReadbackMilliseconds { get; private set; }
    public double LastGpuReadbackCopyMilliseconds { get; private set; }
    public double LastGpuPixelCopyMilliseconds { get; private set; }
    internal bool LastAnimationPoseUsedCache { get; private set; }

    void RenderSoftwareFrame(DqixModelResult result)
    {
        if (surface == null || result == null) return;
        session.Invalidate();
        bool sessionViewportReady = (externalRenderWidth > 0 && externalRenderHeight > 0) || dsScreen
            || (surface.ClientSize.Width > 0 && surface.ClientSize.Height > 0);
        if (session.DecideRender(sessionViewportReady) != DqixModelRenderDecision.Render) return;
        // Rebuild rig lines from the exact pose and instance transform used for this frame.
        BuildOverlay(result);
        Action<DqixModelFrame, string, string> rendered = FrameRendered;
        bool legacySurfaceRequested = surface.IsHandleCreated && surface.Visible;
        if (rendered == null && !legacySurfaceRequested) return;
        int width, height;
        if (externalRenderWidth > 0 && externalRenderHeight > 0)
        {
            width = externalRenderWidth; height = externalRenderHeight;
        }
        else if (dsScreen)
        {
            // Render at the DS native resolution, then upscale only for display.
            if (frame == null) frame = new DqixModelFrame(ScreenWidth, ScreenHeight, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            width = frame.Width; height = frame.Height;
        }
        else
        {
            // Full surface resolution, for a bigger/easier view.
            width = surface.ClientSize.Width; height = surface.ClientSize.Height;
            if (width <= 0 || height <= 0) return;
        }
        if (renderFrame == null || renderFrame.Width != width || renderFrame.Height != height)
            renderFrame = new DqixModelFrame(width, height, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
        bool gpuRendered = false;
        LastSoftwareRasterMilliseconds = 0.0;
        LastGpuPipelineMilliseconds = 0.0;
        string backendSelectionReason;
        bool requestGpu = GpuRenderingRequestedForMesh(out backendSelectionReason, result.Mesh);
        if (requestGpu)
        {
            if (gpuViewport == null) gpuViewport = new DqixGpuViewport();
            gpuViewport.RestFallbackClipTime = restFallbackClipTime;
            gpuViewport.SetGridFloor(gridFloorEnabled, gridFloorPoint, gridFloorUp, gridLineScale);
            int gpuTriangles = 0;
            Stopwatch gpuWatch = Stopwatch.StartNew();
            try
            {
                gpuRendered = gpuViewport.TryRender(result.Mesh, clipIndex, clipTime, smoothMotion, BuildCamera(), raster, PartTexture, renderFrame, out gpuTriangles);
            }
            catch (Exception ex) { gpuLastError = ex.Message; gpuRendered = false; }
            gpuWatch.Stop();
            LastGpuPipelineMilliseconds = gpuWatch.Elapsed.TotalMilliseconds;
            LastGpuContextCreateMilliseconds = gpuViewport.LastContextCreateMilliseconds;
            LastGpuShaderCompileLinkMilliseconds = gpuViewport.LastShaderCompileLinkMilliseconds;
            LastGpuSceneBuildMilliseconds = gpuViewport.LastSceneBuildMilliseconds;
            LastGpuSceneUpdateMilliseconds = gpuViewport.LastSceneUpdateMilliseconds;
            LastGpuTextureUploadMilliseconds = gpuViewport.LastTextureUploadMilliseconds;
            LastGpuGeometryUploadMilliseconds = gpuViewport.LastGeometryUploadMilliseconds;
            LastGpuFrameSetupMilliseconds = gpuViewport.LastFrameSetupMilliseconds;
            LastGpuDrawMilliseconds = gpuViewport.LastDrawMilliseconds;
            LastGpuReadbackMilliseconds = gpuViewport.LastReadbackMilliseconds;
            LastGpuReadbackCopyMilliseconds = gpuViewport.LastReadbackCopyMilliseconds;
            LastGpuPixelCopyMilliseconds = gpuViewport.LastGpuPixelCopyMilliseconds;
            if (gpuRendered) { LastRenderedTriangles = gpuTriangles; gpuLastError = null; }
        }
        if (gpuRendered)
        {
            DqixModelRasterizer.DrawOverlays(renderFrame, BuildCamera(), raster);
            RecordRenderBackend("GPU", backendSelectionReason);
        }
        else
        {
            // Software reference path (always the default and the fallback). Render resets the reused
            // frame's colour and depth before each attempt, so no clear is needed here.
            Stopwatch softwareWatch = Stopwatch.StartNew();
            LastRenderedTriangles = RenderCurrent(renderFrame, BuildCamera(), result.Mesh.Parts);
            softwareWatch.Stop();
            LastSoftwareRasterMilliseconds = softwareWatch.Elapsed.TotalMilliseconds;
            string softwareReason = requestGpu
                ? "GPU init/draw failed; software fallback: " + (gpuViewport == null ? "no GPU viewport" : (!String.IsNullOrEmpty(gpuViewport.FailureReason) ? gpuViewport.FailureReason : gpuViewport.FallbackReason))
                : backendSelectionReason;
            RecordRenderBackend("software", softwareReason);
        }
        session.MarkFrameRendered();
        if (rendered != null)
        {
            try { rendered(renderFrame, lastRenderBackend, lastRenderBackendReason); }
            catch (Exception error) { System.Diagnostics.Trace.WriteLine("DQIX external model frame presentation failed: " + error.Message); }
        }
        if (!legacySurfaceRequested) return;
        Stopwatch conversionWatch = Stopwatch.StartNew();
        Bitmap bitmap = RenderFrameToSurface(renderFrame);
        conversionWatch.Stop();
        LastSurfaceConversionMilliseconds = conversionWatch.Elapsed.TotalMilliseconds;
        Stopwatch presentationWatch = Stopwatch.StartNew();
        Bitmap previous = surfaceBitmap; surfaceBitmap = bitmap;
        if (!ReferenceEquals(surface.Image, bitmap)) surface.Image = bitmap; else surface.Invalidate();
        if (previous != null && !ReferenceEquals(previous, bitmap)) previous.Dispose();
        // Paint the completed frame now so a later tick cannot coalesce two renders into one paint.
        if (surface.IsHandleCreated && surface.Visible) surface.Update();
        presentationWatch.Stop();
        LastSurfacePresentationMilliseconds = presentationWatch.Elapsed.TotalMilliseconds;
    }
    void RecordRenderBackend(string backendName, string reason)
    {
        string normalized = reason ?? "";
        if (!String.Equals(lastRenderBackend, backendName, StringComparison.Ordinal) || !String.Equals(lastRenderBackendReason, normalized, StringComparison.Ordinal))
            System.Diagnostics.Trace.WriteLine("DQIX preview renderer: " + backendName + " drew; " + normalized);
        lastRenderBackend = backendName;
        lastRenderBackendReason = normalized;
    }

    // Nearest-neighbour scaling, centred. Preserve crisp integer enlargement at normal sizes,

    // but allow a nearest-neighbour downscale when a narrow/small viewport is below 256x192;

    // forcing scale >= 1 clipped the fixed DS frame at split/minimized sizes.

    // Playback reuses the target bitmap, the native staging bitmap and the Graphics objects so

    // no frame allocates bitmaps or triggers a GC pause.

    Bitmap RenderFrameToSurface(DqixModelFrame native)

    {

        int width = surface.ClientSize.Width, height = surface.ClientSize.Height;

        if (width <= 0 || height <= 0) { width = native.Width; height = native.Height; }

        double fitScale = Math.Min(width / (double)native.Width, height / (double)native.Height);

        int integerScale = Math.Min(width / native.Width, height / native.Height);

        int drawWidth, drawHeight;

        if (integerScale >= 1)

        {

            drawWidth = native.Width * integerScale;

            drawHeight = native.Height * integerScale;

        }

        else

        {

            drawWidth = Math.Max(1, Math.Min(width, (int)Math.Floor(native.Width * fitScale)));

            drawHeight = Math.Max(1, Math.Max(1, Math.Min(height, (int)Math.Floor(native.Height * fitScale))));

        }

        if (surfaceBitmap == null || surfaceBitmap.Width != width || surfaceBitmap.Height != height)

        {

            if (surface != null && surfaceBitmap != null && ReferenceEquals(surface.Image, surfaceBitmap)) surface.Image = null;

            if (surfaceBitmap != null) { surfaceBitmap.Dispose(); surfaceBitmap = null; }

            if (surfacePixelsHandle.IsAllocated) surfacePixelsHandle.Free();

            surfacePixels = new byte[width * height * 4];

            surfacePixelsHandle = System.Runtime.InteropServices.GCHandle.Alloc(surfacePixels, System.Runtime.InteropServices.GCHandleType.Pinned);

            // The bitmap wraps the pinned managed buffer, so frames are written directly without LockBits.

            surfaceBitmap = new Bitmap(width, height, width * 4, System.Drawing.Imaging.PixelFormat.Format32bppArgb, surfacePixelsHandle.AddrOfPinnedObject());

            surfaceNeedsBackground = true;

            surfaceBackgroundKey = -1;

            surfaceScaleX = null;

            surfaceScaleKey = -1;

        }

        byte[] dst = surfacePixels;

        byte[] src = native.Pixels;

        int nw = native.Width, nh = native.Height;

        if (nw == width && nh == height)

        {

            Buffer.BlockCopy(src, 0, dst, 0, dst.Length);

        }

        else

        {

            int bgKey = (raster.BackgroundR << 16) | (raster.BackgroundG << 8) | raster.BackgroundB;

            if (surfaceBackground == null || surfaceBackground.Length != dst.Length || surfaceBackgroundKey != bgKey)

            {

                byte bgB = (byte)raster.BackgroundB, bgG = (byte)raster.BackgroundG, bgR = (byte)raster.BackgroundR;

                surfaceBackground = new byte[dst.Length];

                for (int i = 0; i < surfaceBackground.Length; i += 4) { surfaceBackground[i] = bgB; surfaceBackground[i + 1] = bgG; surfaceBackground[i + 2] = bgR; surfaceBackground[i + 3] = 255; }

                surfaceBackgroundKey = bgKey;

                surfaceNeedsBackground = true;

            }

            // The scaled image covers the same rectangle every frame and is fully opaque, so the

            // background only needs copying when the size or background colour changes.

            if (surfaceNeedsBackground) { Buffer.BlockCopy(surfaceBackground, 0, dst, 0, dst.Length); surfaceNeedsBackground = false; }

            int scaleKey = (nw * 397) ^ (nh * 7919) ^ (drawWidth * 31) ^ drawHeight;

            if (surfaceScaleX == null || surfaceScaleX.Length != drawWidth || surfaceScaleKey != scaleKey)

            {

                surfaceScaleX = new int[drawWidth];

                for (int dx = 0; dx < drawWidth; dx++)

                {

                    int sx = integerScale >= 1 ? dx / integerScale : (int)((dx + 0.5) * nw / drawWidth);

                    surfaceScaleX[dx] = sx >= nw ? nw - 1 : sx;

                }

                surfaceScaleKey = scaleKey;

            }

            int[] scaleX = surfaceScaleX;

            int destX = (width - drawWidth) / 2, destY = (height - drawHeight) / 2;

            for (int dy = 0; dy < drawHeight; dy++)

            {

                int sy = integerScale >= 1 ? dy / integerScale : (int)((dy + 0.5) * nh / drawHeight);

                if (sy >= nh) sy = nh - 1;

                int srcRow = sy * nw * 4;

                int dstRow = ((destY + dy) * width + destX) * 4;

                for (int dx = 0; dx < drawWidth; dx++)

                {

                    int si = srcRow + scaleX[dx] * 4;

                    int di = dstRow + dx * 4;

                    dst[di] = src[si]; dst[di + 1] = src[si + 1]; dst[di + 2] = src[si + 2]; dst[di + 3] = 255;

                }

            }

        }

        return surfaceBitmap;

    }

    void ReleaseRenderBitmaps()

    {

        surfacePixels = null;
        surfaceBackground = null;
        surfaceBackgroundKey = -1;
        surfaceNeedsBackground = true;
        surfaceScaleX = null;
        surfaceScaleKey = -1;
        if (surfaceBitmap != null)

        {

            if (surface != null && ReferenceEquals(surface.Image, surfaceBitmap)) surface.Image = null;

            surfaceBitmap.Dispose(); surfaceBitmap = null;

        }

        if (surfacePixelsHandle.IsAllocated) surfacePixelsHandle.Free();

    }

    void Present(DqixModelResult result)
    {
        PinCurrentModelCache(result);

        System.Numerics.Vector3 framedCenter; double framedRadius;

        DqixModelCameraBounds.Fit(result.Mesh, out framedCenter, out framedRadius);

        center = homeCenter = DqixModelWindowsGeometry.ToPoint3D(framedCenter);

        radius = homeRadius = framedRadius;

        LastRenderedTriangles = result.Mesh.Triangles;
        PopulateInspection(result);
        bool empty = result.Mesh.Parts == null || result.Mesh.Parts.Count == 0 || result.Mesh.Triangles == 0;
        if (stateLabel != null)
        {
            stateLabel.Visible = empty;
            if (empty) { stateLabel.Text = "No drawable geometry in this model."; stateLabel.BringToFront(); }
        }

        if (legacyWpf) { PresentLegacy(result); return; }

        try { PresentSoftware(result); }

        catch (Exception)

        {

            // A software-renderer fault must never blank the Models tab; fall back to the retained WPF path.

            legacyWpf = true;

            if (surface != null) { if (surface.Parent != null) surface.Parent.Controls.Remove(surface); surface.Dispose(); surface = null; }
            if (host != null) host.Visible = true;

            PresentLegacy(result);

        }

    }

    void PresentLegacy(DqixModelResult result)

    {

        EnsureLegacyRenderer(); viewport.Children.Clear();

        var group = new Model3DGroup();

        // Unlit: no lights, materials are emissive so geometry shows at full brightness.

        // Opaque before alpha is only a display aid; general DS transparency sorting is not claimed.

        foreach (var part in result.Mesh.Parts.OrderBy(p => p.HasAlpha))

        {

            var mesh = new MeshGeometry3D { Positions = new Point3DCollection(part.Positions.Select(DqixModelWindowsGeometry.ToPoint3D)),

                TriangleIndices = new Int32Collection(part.Indices),

                TextureCoordinates = part.HasTextureCoordinates ? new PointCollection(part.UV.Select(DqixModelWindowsGeometry.ToPoint)) : new PointCollection() };

            System.Windows.Media.Brush brush = part.HasFlatColor

                ? new SolidColorBrush(Color.FromRgb((byte)part.FlatR, (byte)part.FlatG, (byte)part.FlatB))

                : new SolidColorBrush(Color.FromRgb(230, 65, 175));

            if (part.HasTextureCoordinates && part.TexturePath != null && part.TexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(part.TexturePath))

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

            var material = new EmissiveMaterial(brush);

            group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = part.DoubleSided ? material : null });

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

        textureByPath.Clear();

        // The rest view shows the loaded base texture, UVs and colour. Material and pattern

        // animation is applied only while a clip frame is shown, so a pattern swap or a faded colour

        // frame cannot greet a freshly selected model as a missing or invisible texture.

        if (result.Mesh != null) DqixModelSkin.RestoreMaterialBase(result.Mesh);

        foreach (var part in result.Mesh.Parts)

        {

            if (!part.HasTextureCoordinates || part.TexturePath == null) continue;

            try { DqixViewerStartup.NoLinks(part.TexturePath); }

            catch { /* ignore transient lock */ }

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

            DqixModelCamera view = BuildCamera();
            camera.NearPlaneDistance = view.Near; camera.FarPlaneDistance = view.Far;

        }

        else if (CurrentResult != null && frame != null) RenderSoftwareFrame(CurrentResult);

    }

    public void Orbit(double horizontal, double vertical) { session.Camera.Orbit(horizontal, vertical); UpdateCamera(); }

    // Wheel and +/- buttons zoom about the selected part when there is one, else the view centre.
    public void Zoom(double factor)
    {
        if (!(radius > 0)) return;
        DqixModelCamera cam = BuildCamera();
        cam.ZoomAround(SelectedAnchor(cam.Center), factor);
        center = DqixModelWindowsGeometry.ToPoint3D(cam.Center); distance = cam.Distance;
        UpdateCamera();
    }

    // Wheel zoom about the surface pixel under the cursor: the picked point, else the view ray.
    public void ZoomAt(double factor, int surfaceX, int surfaceY)
    {
        if (!(radius > 0)) return;
        double ndcX, ndcY, aspect;
        if (!TryScreenToNdc(surfaceX, surfaceY, out ndcX, out ndcY, out aspect)) { Zoom(factor); return; }
        ZoomAtNdc(factor, ndcX, ndcY, aspect);
    }

    // Zooms about the normalised view position given. DqixModelPicker returns the point under it,
    // so the part the cursor is over keeps its place on screen while the view moves closer.
    public void ZoomAtNdc(double factor, double ndcX, double ndcY, double aspect)
    {
        if (!(radius > 0)) return;
        DqixModelCamera cam = BuildCamera();
        System.Numerics.Vector3 anchor;
        int hit = DqixModelPicker.PickPoint(CurrentResult == null || CurrentResult.Mesh == null ? null : CurrentResult.Mesh.Parts,
            cam, ndcX, ndcY, aspect, raster.TwoSided, out anchor);
        if (hit < 0 || Double.IsNaN(anchor.X) || Double.IsInfinity(anchor.X)) anchor = DqixModelWindowsGeometry.ToVector3(CursorPlanePoint(cam, ndcX, ndcY, aspect));
        cam.ZoomAround(anchor, factor);
        center = DqixModelWindowsGeometry.ToPoint3D(cam.Center); distance = cam.Distance;
        UpdateCamera();
    }

    // Centre of the selected part in the current pose, the anchor for the zoom buttons.
    System.Numerics.Vector3 SelectedAnchor(System.Numerics.Vector3 fallback)
    {
        if (SelectedPartIndex < 0 || CurrentResult == null || CurrentResult.Mesh == null) return fallback;
        if (SelectedPartIndex >= CurrentResult.Mesh.Parts.Count) return fallback;
        DqixModelPart part = CurrentResult.Mesh.Parts[SelectedPartIndex];
        if (part == null || part.Positions == null || part.Positions.Count == 0) return fallback;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (System.Numerics.Vector3 p in part.Positions)
        {
            if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
            if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
        }
        System.Numerics.Vector3 centre = new System.Numerics.Vector3((float)((minX + maxX) * 0.5), (float)((minY + maxY) * 0.5), (float)((minZ + maxZ) * 0.5));
        return Double.IsNaN(centre.X) || Double.IsInfinity(centre.X) ? fallback : centre;
    }

    // A point on the view ray under the cursor at the target plane, used when the cursor is not
    // over model geometry. Every point on that ray keeps its screen pixel when the eye moves along it.
    static Point3D CursorPlanePoint(DqixModelCamera cam, double ndcX, double ndcY, double aspect)
    {
        if (!(aspect > 0) || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) aspect = 1;
        Point3D eye = DqixModelWindowsGeometry.ToPoint3D(cam.Position);
        Vector3D forward = DqixModelWindowsGeometry.ToPoint3D(cam.Center) - eye;
        if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, -1); else forward.Normalize();
        Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
        if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
        Vector3D up = Vector3D.CrossProduct(right, forward); up.Normalize();
        double tanHalf = Math.Tan(cam.FieldOfView * Math.PI / 180.0 / 2.0);
        Vector3D direction = forward + right * (ndcX * aspect * tanHalf) + up * (ndcY * tanHalf);
        return new Point3D(eye.X + direction.X * cam.Distance, eye.Y + direction.Y * cam.Distance, eye.Z + direction.Z * cam.Distance);
    }

    // Fit returns to the whole model (centre and radius) at the current view angle and fits the
    // distance to the viewport aspect.
    public void Fit()
    {
        if (homeRadius > 0) { center = homeCenter; radius = homeRadius; }
        if (radius > 0 && !Double.IsNaN(radius) && !Double.IsInfinity(radius))
        {
            previewSession.SetModelBounds(ToRenderVector(center), (float)radius);
            previewSession.SetCameraState((float)yaw, (float)pitch, (float)Math.Max(0.000001, distance));
            double aspect = Aspect();
            if (previewSession.Fit((float)aspect)) lastFitAspect = aspect;
            else { session.Camera.Fit(aspect, true); UpdateCamera(); }
        }
        if (!legacyWpf && CurrentResult != null) FitVisibleRasterContent(CurrentResult);
    }

    // Texture alpha can make a large, valid polygon contribute only a few visible pixels. Fit
    // those pixels after the geometric fit so transparent atlas regions do not leave a tiny model
    // in the stage. The existing rasterizer remains the source of the image.
    void FitVisibleRasterContent(DqixModelResult result)
    {
        if (surface == null || result == null || result.Mesh == null) return;
        for (int pass = 0; pass < 4; pass++)
        {
            RenderSoftwareFrame(result);
            DqixModelFrame rendered = renderFrame;
            if (rendered == null) return;
            byte[] pixels = rendered.Pixels;
            int minX = rendered.Width, minY = rendered.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < rendered.Height; y++)
            {
                int offset = y * rendered.Width * 4;
                for (int x = 0; x < rendered.Width; x++, offset += 4)
                {
                    int difference = Math.Abs(pixels[offset] - raster.BackgroundB)
                        + Math.Abs(pixels[offset + 1] - raster.BackgroundG)
                        + Math.Abs(pixels[offset + 2] - raster.BackgroundR);
                    if (difference <= 9) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            int visibleWidth = maxX - minX + 1, visibleHeight = maxY - minY + 1;
            if (visibleWidth <= 0 || visibleHeight <= 0) return;
            var currentCamera = BuildCamera();
            Vector3D forward = DqixModelWindowsGeometry.ToPoint3D(currentCamera.Center) - DqixModelWindowsGeometry.ToPoint3D(currentCamera.Position);
            if (forward.LengthSquared < 1e-18) forward = new Vector3D(0, 0, -1); else forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 1, 0));
            if (right.LengthSquared < 1e-18) right = new Vector3D(1, 0, 0); else right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);
            if (up.LengthSquared > 1e-18) up.Normalize();
            double aspect = rendered.Width / (double)rendered.Height;
            double tanHalf = Math.Tan(currentCamera.FieldOfView * Math.PI / 360.0);
            double ndcX = ((minX + maxX + 1.0) / rendered.Width) - 1.0;
            double ndcY = 1.0 - ((minY + maxY + 1.0) / rendered.Height);
            double shiftX = ndcX * aspect * tanHalf * distance;
            double shiftY = ndcY * tanHalf * distance;
            center = new Point3D(
                center.X + right.X * shiftX + up.X * shiftY,
                center.Y + right.Y * shiftX + up.Y * shiftY,
                center.Z + right.Z * shiftX + up.Z * shiftY);
            // The visible-pixel correction adjusts the working view centre. Keep the reset
            // anchor at the model's stable home centre so repeated Fit/Reset calls do not
            // accumulate that correction or inherit a pan/zoom-adjusted centre.
            double scale = Math.Min(
                rendered.Width * 0.84 / visibleWidth,
                rendered.Height * 0.84 / visibleHeight);
            if (scale > 0.90 && scale < 1.10) return;
            scale = Math.Max(0.25, Math.Min(4.0, scale));
            double nextDistance = DqixModelCamera.ClampDistance(distance / scale, radius);
            if (!(nextDistance > 0) || Math.Abs(nextDistance - distance) < Math.Max(1e-6, distance * 0.01)) return;
            distance = nextDistance;
        }

        RenderSoftwareFrame(result);
    }

    // Distance-only fit for view changes (DS-screen toggle, viewport resize): the user's centre
    // and radius stay as they are.
    void RefitDistance()
    {
        if (radius <= 0) return;
        double aspect = Aspect();
        if (aspect <= 0 || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) return;
        distance = FitDistance(aspect); lastFitAspect = aspect; UpdateCamera();
    }

    double FitDistance(double aspect)

    {

        if (aspect <= 0 || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) aspect = 1;

        return Dqix.Rendering.PreviewCameraMath.FitDistance(radius, aspect);

    }

    // Window/splitter resize changes the camera's aspect, not the model. Re-fit by the ratio of

    // the old and new fit distances so the whole model stays visible; a user zoom is kept as the

    // same relative factor. DS-screen mode has a fixed 256x192 aspect, so this is a no-op there.

    void RefitForViewportChange()

    {

        if (legacyWpf || radius <= 0) return;
        session.Camera.RefitForAspect(Aspect());
        UpdateCamera();

    }

    public void ResetCamera()
    {
        double resetYaw = Double.IsNaN(turnedFallbackYaw) ? 0.5 : turnedFallbackYaw;
        session.ResetCamera(Aspect(), resetYaw);
        UpdateCamera();
        if (!legacyWpf && CurrentResult != null) FitVisibleRasterContent(CurrentResult);
    }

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

        LastRenderedTriangles = RenderCurrent(target, BuildCamera(), CurrentResult.Mesh.Parts);

        DqixModelResources.Check(LastRenderedTriangles >= 0, "Embedded render failed.");

        using (var bitmap = DqixModelWindowsGeometry.ToBitmap(target)) bitmap.Save(path, ImageFormat.Png);

        return path;

    }



    private IEnumerable<string> PreviewRoots(IEnumerable<string> additional)

    {

        var roots = new List<string>(resources.PreviewProtectedDirectories);

        if (additional != null) roots.AddRange(additional);

        return roots;

    }

    // M3: render the current preview (rest or selected animated frame) to a user destination.

    public DqixPreviewExport.StillResult ExportPreview(string parent, IEnumerable<string> protectedRoots, int width, int height)

    {

        if (CurrentResult == null) throw new InvalidOperationException("No verified embedded preview.");

        DqixModelResources.Check(width > 0 && height > 0 && width <= 4096 && height <= 4096, "Capture dimensions unavailable.");

        var recipe = new DqixPreviewExport.StillRecipe

        {

            Section = "Models",

            Identity = CurrentResult.ContextId,

            Label = CurrentResult.ContextId,

            CaptureMode = "content",

            Width = width,

            Height = height,

            SizeMode = "custom",

            BackgroundArgb = unchecked((int)((uint)0xFF000000 | (uint)((raster.BackgroundR & 0xFF) << 16) | (uint)((raster.BackgroundG & 0xFF) << 8) | (uint)(raster.BackgroundB & 0xFF))),

            PreserveAlpha = true,

            TimingProfileVersion = DqixPreviewTiming.ProfileVersion,

            SamplingMode = clipIndex >= 0 ? "source-step" : "static",

        };

        recipe.SourceHashes["model"] = CurrentResult.CacheKey;

        if (CurrentResult.Mesh != null) recipe.Limitations.Add("Derived render: not native export.");

        return DqixPreviewExport.ExportStill(recipe, delegate

        {

            var target = new DqixModelFrame(width, height); // transparent background for preview content

            LastRenderedTriangles = RenderCurrent(target, BuildCamera(), CurrentResult.Mesh.Parts);

            return DqixModelWindowsGeometry.ToBitmap(target);

        }, parent, PreviewRoots(protectedRoots));

    }



    // M4: export an animated GIF of the selected clip.

    public DqixAnimatedExport.AnimatedResult ExportAnimatedPreview(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps)

    {

        if (CurrentResult == null) throw new InvalidOperationException("No verified embedded preview.");

        if (clipIndex < 0 || clipIndex >= CurrentResult.Mesh.Clips.Count) throw new InvalidOperationException("Select an animation clip before exporting an animated preview.");

        if (fps <= 0) fps = 30;

        if (width <= 0) width = 256;

        if (height <= 0) height = 192;

        var clip = CurrentResult.Mesh.Clips[clipIndex];

        int frames = (int)Math.Ceiling(clip.Duration * fps);

        if (frames < 1) frames = 1;

        if (frames > 3600) throw new ArgumentException("Animated export frame count exceeds 3600.");

        DqixModelResources.Check(width > 0 && height > 0 && width <= 4096 && height <= 4096, "Capture dimensions unavailable.");

        var recipe = new DqixAnimatedExport.AnimatedRecipe

        {

            Section = "Models",

            Identity = CurrentResult.ContextId + ":" + clip.Name,

            Label = clip.Name,

            Width = width,

            Height = height,

            FramesPerSecond = fps,

            FrameCount = frames,

            SamplingMode = SmoothMotion ? "smooth" : "source-step",

            TimingProfileVersion = DqixPreviewTiming.ProfileVersion,

        };

        recipe.SourceHashes["model"] = CurrentResult.CacheKey;

        recipe.Limitations.Add("Derived render; approximate timing; not native export.");

        // Freeze current state.

        int savedClip = clipIndex;

        double savedTime = clipTime;

        bool savedAnimating = animating;

        if (animating) PauseAnimation();

        try

        {

            return DqixAnimatedExport.ExportGif(recipe, delegate(int i)

            {

                // Capture on a normalized timeline so the requested clip endpoints are

                // deterministic and independent of the chosen output FPS.

                double normalized = DqixPlayerAnimationSampler.NormalizedTime(0.0, 1.0, i, frames);

                double seconds = DqixPlayerAnimationSampler.ClipSeconds(clip, normalized);

                DqixModelSkin.Pose(CurrentResult.Mesh, savedClip, seconds, SmoothMotion);

                if (materialAnimation && (CurrentResult.Mesh.MaterialTracks.Count > 0 || CurrentResult.Mesh.PatternClips.Count > 0))

                {

                    int frame = (int)(seconds * DqixModelSkin.SampleRate(clip));

                    DqixModelSkin.ApplyMaterialAnimation(CurrentResult.Mesh, clip.Name, Math.Max(0, frame));

                }

                var target = new DqixModelFrame(width, height);

                LastRenderedTriangles = DqixModelRasterizer.Render(target, BuildCamera(), CurrentResult.Mesh.Parts, PartTexture, raster, CancellationToken.None);

                return DqixModelWindowsGeometry.ToBitmap(target);

            }, parent, PreviewRoots(protectedRoots));

        }

        finally

        {

            // Restore pose.

            DqixModelSkin.Pose(CurrentResult.Mesh, savedClip, savedTime, SmoothMotion);

            if (materialAnimation && (CurrentResult.Mesh.MaterialTracks.Count > 0 || CurrentResult.Mesh.PatternClips.Count > 0))

            {

                int frame = (int)(savedTime * DqixModelSkin.SampleRate(clip));

                DqixModelSkin.ApplyMaterialAnimation(CurrentResult.Mesh, clip.Name, Math.Max(0, frame));

            }

            clipTime = savedTime;

            lastQuantizedFrame = CurrentFrame(CurrentResult.Mesh);

            animating = savedAnimating;

            if (savedAnimating) { ReanchorPlaybackClock(); StartAnimationPump(); }

            UpdateAnimationControls();

            if (!legacyWpf) RenderSoftwareFrame(CurrentResult);

        }

    }

    string CaptureLegacy(string path, int width, int height)

    {

        if (viewport == null) throw new InvalidOperationException("No verified embedded preview.");

        wpf.UpdateLayout();

        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(wpf);

        var pixels = new byte[width * height * 4]; image.CopyPixels(pixels, width * 4, 0);

        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));

        using (var stream = File.Create(path)) encoder.Save(stream);

        return path;

    }

    // ---- Animation strip (section 5) ----

    // glTF 2.0 export of the loaded model and the chosen clip. It needs the native model file and the

    // clip's native bytes, so it is offered only when both were read from the workspace.

    public bool CanExportGltf

    {

        get

        {

            return CurrentResult != null && CurrentContext != null && !String.IsNullOrEmpty(CurrentContext.NativePath)

                && File.Exists(CurrentContext.NativePath);

        }

    }



    public string GltfUnavailableReason

    {

        get

        {

            if (CurrentResult == null) return "Load a model before exporting glTF.";

            if (CurrentContext == null || String.IsNullOrEmpty(CurrentContext.NativePath)) return "The model has no native file to export.";

            return File.Exists(CurrentContext.NativePath) ? null : "The native model file is gone: " + CurrentContext.NativePath;

        }

    }



    // The clip is the one chosen in the clip list; the rest pose exports the skin and nodes alone.

    string SelectedClipPath()
    {
        if (clipIndex >= 0 && CurrentContext != null && clipIndex < CurrentContext.Animations.Count)
            return CurrentContext.Animations[clipIndex].Path;
        return null;
    }

    public DqixGltfExport.Result ExportGltf(string destinationDirectory)

    {

        if (!CanExportGltf) throw new InvalidOperationException(GltfUnavailableReason ?? "Export glTF is not available.");
        DqixGltfExport.Result result = null;
        IList<DqixModelExportTexture> bindings = resources.ResolveExportBindings(CurrentContext, CancellationToken.None);
        try { result = DqixGltfExport.Export(CurrentContext.NativePath, SelectedClipPath(), destinationDirectory, bindings); }
        finally { foreach (DqixModelExportTexture binding in bindings) binding.Dispose(); }

        SetStatus(result.Summary);

        return result;

    }

    // Self-contained binary glTF 2.0 with the same clip selection and production texture bindings.
    public DqixGltfExport.Result ExportGlb(string destinationDirectory)
    {
        if (!CanExportGltf) throw new InvalidOperationException(GltfUnavailableReason ?? "Export GLB is not available.");
        DqixGltfExport.Result result = null;
        IList<DqixModelExportTexture> bindings = resources.ResolveExportBindings(CurrentContext, CancellationToken.None);
        try { result = DqixGltfExport.ExportGlb(CurrentContext.NativePath, SelectedClipPath(), destinationDirectory, bindings); }
        finally { foreach (DqixModelExportTexture binding in bindings) binding.Dispose(); }
        SetStatus(result.Summary);
        return result;
    }

    // Textured OBJ bundle (.obj, .mtl, PNG textures, manifest and skeleton sidecar) using the exact
    // production bindings the preview resolved, so the saved materials match the on-screen model.
    public string ExportObj(string destinationDirectory)
    {
        if (!CanExportGltf) throw new InvalidOperationException(GltfUnavailableReason ?? "Export OBJ is not available.");
        string summary = null;
        IList<DqixModelExportTexture> bindings = resources.ResolveExportBindings(CurrentContext, CancellationToken.None);
        try { summary = DqixNsbmdExport.Export(CurrentContext.NativePath, destinationDirectory, null, bindings, CancellationToken.None); }
        finally { foreach (DqixModelExportTexture binding in bindings) binding.Dispose(); }
        SetStatus(summary);
        return summary;
    }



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


    // User playback multiplier u in the shared inspection profile (Normal = 1 = quarter source speed).

    public double AnimationMultiplier { get { return animationSpeedFactor; } }

    public void SetAnimationMultiplier(double value) { SetAnimationSpeed(value); }

    public string TimingProfileVersion { get { return DqixPreviewTiming.ProfileVersion; } }

    // Effective inspection rate beside the untouched authored source rate.

    public double EffectiveInspectionRate

    {

        get

        {

            var mesh = CurrentResult == null ? null : CurrentResult.Mesh;

            if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) return 0;

            return DqixPreviewTiming.ModelEffectiveRate(DqixModelSkin.SampleRate(mesh.Clips[clipIndex]), animationSpeedFactor);

        }

    }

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

    public bool MaterialAnimation

    {

        get { return materialAnimation; }

        set

        {

            if (materialAnimation == value) return;

            materialAnimation = value;

            if (materialAnimationToggle.Checked != value) materialAnimationToggle.Checked = value;

            if (CurrentResult != null)

            {

                var mesh = CurrentResult.Mesh;

                if (mesh != null && (mesh.MaterialTracks.Count > 0 || mesh.PatternClips.Count > 0))

                {

                    int frame = 0;

                    if (clipIndex >= 0 && clipIndex < mesh.Clips.Count)

                    {

                        var clip = mesh.Clips[clipIndex];

                        int frames = DqixModelSkin.Frames(clip);

                        double rate = DqixModelSkin.SampleRate(clip);

                        if (rate > 0) frame = (int)(clipTime * rate);

                        if (frames > 0) frame = Math.Max(0, Math.Min(frames - 1, frame));

                    }

                    if (materialAnimation && clipIndex >= 0) { DqixModelSkin.ApplyMaterialAnimation(mesh, mesh.Clips[clipIndex].Name, frame); lastMaterialFrame = frame; }

                    else { DqixModelSkin.RestoreMaterialBase(mesh); lastMaterialFrame = -1; }

                    UpdatePatternFrameIndicator(true);

                    if (!legacyWpf) RenderSoftwareFrame(CurrentResult);

                }

            }

        }

    }

    void SetAmbientTint(bool enabled)

    {

        ambientTintEnabled = enabled;

        if (CurrentResult == null || CurrentResult.Mesh == null) return;

        foreach (var part in CurrentResult.Mesh.Parts) part.ApplyAmbient = enabled;

        if (materialAnimation && (CurrentResult.Mesh.MaterialTracks.Count > 0 || CurrentResult.Mesh.PatternClips.Count > 0))

        {

            int frame = 0;

            if (clipIndex >= 0 && clipIndex < CurrentResult.Mesh.Clips.Count)

            {

                var clip = CurrentResult.Mesh.Clips[clipIndex];

                int frames = DqixModelSkin.Frames(clip);

                double rate = DqixModelSkin.SampleRate(clip);

                if (rate > 0) frame = (int)(AnimationTime * rate);

                if (frames > 0) frame = Math.Max(0, Math.Min(frames - 1, frame));

            }

            if (clipIndex >= 0) { DqixModelSkin.ApplyMaterialAnimation(CurrentResult.Mesh, CurrentResult.Mesh.Clips[clipIndex].Name, frame); lastMaterialFrame = frame; }

            else { DqixModelSkin.RestoreMaterialBase(CurrentResult.Mesh); lastMaterialFrame = -1; }

        }

        if (!legacyWpf) RenderSoftwareFrame(CurrentResult);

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



    // Phase 2: opt-in cross-container (tentative) attachment.

    void ToggleCrossContainer(bool enabled)

    {

        crossContainerAttached = false;

        crossContainerAnimations = null;

        libraryBox.Enabled = enabled && libraryBox.Items.Count > 0;

        attachLibraryButton.Enabled = enabled && libraryBox.SelectedIndex >= 0;

        if (!enabled) { libraryBox.SelectedIndex = -1; }

        SetStatus(enabled ? "Cross-container (tentative): select a library and click Attach." : statusBase);

    }



    void AttachCrossContainerLibrary()

    {

        if (index == null || libraryBox.SelectedIndex < 0 || libraryBox.SelectedIndex >= index.AnimationLibraries.Count) return;

        var library = index.AnimationLibraries[libraryBox.SelectedIndex];

        crossContainerAnimations = new List<DqixAnimationMember>(library.Members);

        crossContainerAttached = true;

        if (CurrentContext != null) StartPreview(true);

    }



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

        FreezePlaybackTime();

        SnapPausedTimeToShownFrame();

        StopAnimationTimer();

        var pausedMesh = CurrentResult == null ? null : CurrentResult.Mesh;

        if (pausedMesh != null && clipIndex >= 0 && clipIndex < pausedMesh.Clips.Count) SyncFrameStepper(CurrentFrame(pausedMesh), DqixModelSkin.Frames(pausedMesh.Clips[clipIndex]));

        UpdateAnimationControls();

        SetStatus(statusBase);

    }

    // Stop playback and return to the first frame of the selected clip (keeps the clip selected).
    public void StopAnimation()
    {
        FreezePlaybackTime();
        StopAnimationTimer();
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count)
        {
            UpdateAnimationControls(); SetStatus(statusBase); return;
        }
        clipTime = 0; lastQuantizedFrame = 0;
        if (Poseable(mesh)) { ApplyPose(clipIndex, 0); lastQuantizedFrame = CurrentFrame(mesh); }
        else { RestoreDisplayedRestPose(mesh); RenderPose(); }
        SyncFrameStepper(0, DqixModelSkin.Frames(mesh.Clips[clipIndex]));
        UpdateAnimationControls();
        SetStatus(statusBase);
    }

    // Return to the bind/rest pose and clear the selected clip.
    public void ResetBindPose() { ClearClip(); }

    public void ScrubAnimation(int frame) { ShowAnimationFrame(frame); }

    // Step one source frame back or forward. Stepping stops playback and reports the same
    // frame to the timeline scrubber, the numeric stepper and AnimationFrame.
    public void StepAnimation(int delta)
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) return;
        int frames = DqixModelSkin.Frames(mesh.Clips[clipIndex]);
        if (frames <= 1) { ShowAnimationFrame(0); return; }
        int target = Math.Max(0, Math.Min(frames - 1, CurrentFrame(mesh) + delta));
        ShowAnimationFrame(target);
    }

    public bool Loop
    {
        get { return loopAnimation; }
        set
        {
            if (loopAnimation == value) return;
            loopAnimation = value;
            if (loopToggle.Checked != value) loopToggle.Checked = value;
            UpdateAnimationControls();
        }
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

        bool wasAnimating = animating;

        if (wasAnimating) FreezePlaybackTime();

        double priorTime = clipTime;

        StopAnimationPump();

        playbackClock.Stop();

        try

        {

            DqixModelSkin.Pose(mesh, priorIndex, seconds, smoothMotion);

            if (materialAnimation && (mesh.MaterialTracks.Count > 0 || mesh.PatternClips.Count > 0))

            {

                int frame = (int)(seconds * DqixModelSkin.SampleRate(mesh.Clips[priorIndex]));

                DqixModelSkin.ApplyMaterialAnimation(mesh, mesh.Clips[priorIndex].Name, Math.Max(0, frame));

            }

            if (!legacyWpf) RenderSoftwareFrame(CurrentResult);

            return CaptureFrame(fileName, width, height);

        }

        finally

        {

            DqixModelSkin.Pose(mesh, priorIndex, priorTime, smoothMotion);

            if (materialAnimation && (mesh.MaterialTracks.Count > 0 || mesh.PatternClips.Count > 0))

            {

                int frame = (int)(priorTime * DqixModelSkin.SampleRate(mesh.Clips[priorIndex]));

                DqixModelSkin.ApplyMaterialAnimation(mesh, mesh.Clips[priorIndex].Name, Math.Max(0, frame));

            }

            clipTime = priorTime;

            lastQuantizedFrame = CurrentFrame(mesh);

            lastMaterialFrame = -1;

            if (!legacyWpf) RenderSoftwareFrame(CurrentResult);

            animating = wasAnimating;

            if (wasAnimating) { ReanchorPlaybackClock(); StartAnimationPump(); }

            UpdateAnimationControls();

        }

    }

    static int QuantizeFrame(double time, double rate, int frames)

    {

        return DqixPreviewTiming.ModelQuantizeFrame(time, rate, frames);

    }

    // Keeps the picker's playback duration in step with the selected speed without touching
    // the selection or the open dropdown state.
    void RefreshClipLabels(DqixModelMesh mesh)
    {
        if (mesh == null || clipBox.Items.Count != mesh.Clips.Count + 1) return;
        bool prior = changingClip;
        changingClip = true;
        try
        {
            for (int i = 0; i < mesh.Clips.Count; i++)
            {
                string label = ClipLabel(mesh.Clips[i], animationSpeedFactor);
                if (!string.Equals(clipBox.Items[i + 1] as string, label, StringComparison.Ordinal)) clipBox.Items[i + 1] = label;
            }
        }
        finally { changingClip = prior; }
    }

    static string DurationText(double seconds) { return seconds.ToString("0.###", CultureInfo.InvariantCulture); }

    static string NumberText(double value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }

        static string ClipLabel(DqixModelClip clip, double multiplier)
    {
        return clip.Name + " (" + DqixModelSkin.Frames(clip) + " frames, " + DurationText(clip.Duration) + " s source, " +
            DurationText(DqixPreviewTiming.ModelPlaybackDuration(clip.Duration, multiplier)) + " s at " + NumberText(multiplier) + "x)";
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

        StopAnimationPump();

        playbackClock.Stop();

                animating = false;
        lastPlaybackUiTick = -1;

    }

    void StopAnimationPump()
    {
        PlaybackPumpSession session = pumpSession;
        pumpSession = null;
        pumpGeneration++;
        if (session == null) return;
        session.Cancelled = true;
        // The pump waits on a high-resolution timer and exits as soon as it observes
        // Cancelled. Do not Join here: clip changes call this on the UI thread, and a
        // timed join stalls input and frame presentation while the old pump winds down.
        // Its generation is already invalid, so any callback it posted cannot render.
    }
    // Playback frames render on the UI thread, so posted work and timers keep running between
    // frames. WinForms Timer cannot tick faster than the ~15.6 ms WM_TIMER period even with
    // timeBeginPeriod(1), so a high-resolution waitable timer on a background pump thread wakes
    // at display slots and posts a single pending frame callback. The pending flag drops slots
    // while the UI thread is busy instead of queuing frames or locking message processing.
    void StartAnimationPump()
    {
        if (disposed || IsDisposed) return;
        StopAnimationPump();
        double hz = DisplayRefreshHz();
        int generation = ++pumpGeneration;
        PlaybackPumpSession session = new PlaybackPumpSession();
        session.Generation = generation;
        session.Callback = delegate { OnPlaybackPumpFrame(session); };
        pumpSession = session;
        Thread thread = new Thread(delegate() { RunAnimationPump(session, hz); });
        thread.IsBackground = true;
        thread.Name = "DqixModelPlaybackPump";
        thread.Priority = ThreadPriority.AboveNormal;
        session.Thread = thread;
        thread.Start();
    }
    void OnPlaybackPumpFrame(PlaybackPumpSession session)
    {
        try
        {
            if (session.Generation != pumpGeneration || disposed || IsDisposed || !animating) return;
            frameWorkClock.Restart();
            GuardAnimation(AdvanceAnimation);
            double workMilliseconds = frameWorkClock.Elapsed.TotalMilliseconds;
            Action<double> presented = FramePresented;
            if (presented != null) { try { presented(workMilliseconds); } catch (Exception) { } }
        }
        finally { Interlocked.Exchange(ref session.Pending, 0); }
    }
    static bool WaitPump(IntPtr timer, double milliseconds, PlaybackPumpSession session)
    {
        if (timer == IntPtr.Zero)
        {
            Stopwatch wait = Stopwatch.StartNew();
            while (!session.Cancelled && wait.Elapsed.TotalMilliseconds < milliseconds)
            {
                double left = milliseconds - wait.Elapsed.TotalMilliseconds;
                if (left <= 0) break;
                Thread.Sleep((int)Math.Max(1.0, Math.Min(5.0, left)));
            }
            return !session.Cancelled;
        }
        long due = -Math.Max(1L, (long)Math.Round(milliseconds * 10000.0));
        if (!SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) return false;
        while (!session.Cancelled)
        {
            uint rc = WaitForSingleObject(timer, 20);
            if (rc == 0) return true;
            if (rc != 0x102) return false;
        }
        return false;
    }
    void RunAnimationPump(PlaybackPumpSession session, double hz)
    {
        IntPtr timer = IntPtr.Zero;
        bool raisedPeriod = false;
        try
        {
            if (hz < 1.0) hz = DisplayRefreshHz();
            if (hz < 1.0) hz = 60.0;
            // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION (0x2), TIMER_ALL_ACCESS (0x1F0003).
            timer = CreateWaitableTimerEx(IntPtr.Zero, null, 0x00000002u, 0x001F0003u);
            if (timer == IntPtr.Zero)
            {
                timer = CreateWaitableTimer(IntPtr.Zero, false, null);
                if (timer != IntPtr.Zero) { timeBeginPeriod(1); raisedPeriod = true; }
            }
            Stopwatch clock = Stopwatch.StartNew();
            long slot = 0;
            while (!session.Cancelled && !disposed)
            {
                slot++;
                double wait = (slot / hz) * 1000.0 - clock.Elapsed.TotalMilliseconds;
                if (wait < -50.0)
                {
                    // UI was busy for several slots: re-align to the grid at now so playback resumes
                    // on the next display slot instead of catching up in a burst.
                    slot = (long)Math.Ceiling(clock.Elapsed.TotalSeconds * hz);
                    wait = (slot / hz) * 1000.0 - clock.Elapsed.TotalMilliseconds;
                }
                if (wait > 0 && !WaitPump(timer, wait, session)) break;
                if (session.Cancelled || disposed) break;
                if (Interlocked.CompareExchange(ref session.Pending, 1, 0) != 0) continue;
                try
                {
                    // The control may not have its handle yet when playback starts; keep the pump
                    // alive and begin posting frames once the handle exists.
                    if (!IsHandleCreated) { Interlocked.Exchange(ref session.Pending, 0); continue; }
                    BeginInvoke(session.Callback);
                }
                catch (Exception) { Interlocked.Exchange(ref session.Pending, 0); break; }
            }
        }
        catch (Exception) { }
        finally
        {
            if (timer != IntPtr.Zero) CloseHandle(timer);
            if (raisedPeriod) { try { timeEndPeriod(1); } catch (Exception) { } }
        }
    }

    // Anchors the monotonic clock at the current source position. Every

    // pause/resume, seek, speed, clip and tab-suspend path goes through a

    // freeze or a fresh anchor so stalled ticks never accumulate drift.

    void ReanchorPlaybackClock()

    {

        anchorSourceSeconds = clipTime;

        anchorMultiplier = animationSpeedFactor;

        playbackClock.Reset();

        playbackClock.Start();

    }

    double CurrentPlaybackSourceSeconds()

    {

        if (!animating || !playbackClock.IsRunning) return clipTime;

        return DqixPreviewTiming.ModelSourceSeconds(anchorSourceSeconds, playbackClock.Elapsed.TotalSeconds, animationSpeedFactor);

    }

    // A pause holds the frame that is on the screen. Freezing the clock between two timer ticks can
    // land past the last rendered frame, so the pose would move on pause and the stop time would
    // depend on when the click arrived. Snap the source time back to the frame already drawn.
    void SnapPausedTimeToShownFrame()
    {
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count || lastQuantizedFrame < 0) return;
        double rate = DqixModelSkin.SampleRate(mesh.Clips[clipIndex]);
        if (rate > 0) clipTime = lastQuantizedFrame / rate;
    }

    void FreezePlaybackTime()

    {

        if (animating && playbackClock.IsRunning) clipTime = CurrentPlaybackSourceSeconds();

        playbackClock.Stop();

    }

    void RenderPose()

    {

        if (legacyWpf || CurrentResult == null) return;

        RenderSoftwareFrame(CurrentResult);

    }

    void UpdatePatternFrameIndicator(bool force)

    {

        try

        {

            var mesh = CurrentResult == null ? null : CurrentResult.Mesh;

            if (mesh == null) { patternIndicatorMesh = null; if (patternFrameIndicator.Text != "Pattern frame: -") patternFrameIndicator.Text = "Pattern frame: -"; return; }

            if (!force && ReferenceEquals(mesh, patternIndicatorMesh)) return;
            patternIndicatorMesh = mesh;
            string names = "";
            foreach (var part in mesh.Parts)
            {
                string name = part == null ? null : part.PatternTexture;
                if (String.IsNullOrEmpty(name)) continue;
                if (names.Length == 0) names = name;
                else if (("," + names + ",").IndexOf("," + name + ",", StringComparison.Ordinal) < 0) names += ", " + name;
            }
            string text = names.Length == 0 ? "Pattern frame: (none)" : "Pattern frame: " + names;
            if (patternFrameIndicator.Text != text) patternFrameIndicator.Text = text;

        }

        catch { patternFrameIndicator.Text = "Pattern frame: ?"; }

    }

    /// <summary>Precomputes discrete poses for the currently loaded model, within a bounded cache.</summary>
    public bool PreloadCurrentModelAnimations(out int preparedClipCount, out long cachedBytes, out string reason)
    {
        preparedClipCount = 0;
        cachedBytes = 0;
        reason = "";
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        ClearCurrentModelAnimationCache();
        if (mesh == null || mesh.Clips == null || mesh.Clips.Count == 0)
        {
            reason = "The current model has no clips to preload.";
            return false;
        }
        if (!Poseable(mesh) || mesh.Parts == null || mesh.Parts.Count == 0)
        {
            reason = "The current model does not have a supported skeletal pose.";
            return false;
        }

        var originalPositions = new System.Numerics.Vector3[mesh.Parts.Count][];
        var originalNormals = new System.Numerics.Vector3[mesh.Parts.Count][];
        long bytesPerFrame = 0;
        for (int p = 0; p < mesh.Parts.Count; p++)
        {
            var part = mesh.Parts[p];
            if (part == null) continue;
            int positions = part.Positions == null ? 0 : part.Positions.Count;
            int normals = part.Normals == null ? 0 : part.Normals.Count;
            bytesPerFrame += (long)positions * 24L + (long)normals * 24L;
            originalPositions[p] = part.Positions == null ? null : part.Positions.ToArray();
            originalNormals[p] = part.Normals == null ? null : part.Normals.ToArray();
        }
        if (bytesPerFrame <= 0)
        {
            reason = "The current model has no poseable part vertices.";
            return false;
        }

        var prepared = new CachedClipPose[mesh.Clips.Count];
        var skipped = new List<string>();
        long usedBytes = 0;
        try
        {
            for (int clipIndex = 0; clipIndex < mesh.Clips.Count; clipIndex++)
            {
                var clip = mesh.Clips[clipIndex];
                int frames = Math.Max(1, DqixModelSkin.Frames(clip));
                long clipBytes;
                try { clipBytes = checked(bytesPerFrame * frames + (long)mesh.Parts.Count * frames * 64L + frames * 64L); }
                catch (OverflowException) { clipBytes = long.MaxValue; }
                if (clipBytes > AnimationPoseCacheLimitBytes - usedBytes)
                {
                    skipped.Add(clip.Name ?? ("clip " + clipIndex.ToString(CultureInfo.InvariantCulture)));
                    continue;
                }

                var cached = new CachedClipPose
                {
                    SampleRate = DqixModelSkin.SampleRate(clip),
                    Positions = new System.Numerics.Vector3[frames][][],
                    Normals = new System.Numerics.Vector3[frames][][]
                };
                for (int frame = 0; frame < frames; frame++)
                {
                    double seconds = cached.SampleRate > 0 ? frame / cached.SampleRate : 0;
                    DqixModelSkin.Pose(mesh, clipIndex, seconds, smoothMotion);
                    var framePositions = new System.Numerics.Vector3[mesh.Parts.Count][];
                    var frameNormals = new System.Numerics.Vector3[mesh.Parts.Count][];
                    for (int p = 0; p < mesh.Parts.Count; p++)
                    {
                        var part = mesh.Parts[p];
                        if (part == null) continue;
                        framePositions[p] = part.Positions == null ? null : part.Positions.ToArray();
                        frameNormals[p] = part.Normals == null ? null : part.Normals.ToArray();
                    }
                    cached.Positions[frame] = framePositions;
                    cached.Normals[frame] = frameNormals;
                }
                prepared[clipIndex] = cached;
                usedBytes += clipBytes;
                preparedClipCount++;
            }
        }
        catch (Exception error)
        {
            reason = "Animation pose cache stopped safely: " + error.Message;
        }
        finally
        {
            for (int p = 0; p < mesh.Parts.Count; p++)
            {
                var part = mesh.Parts[p];
                if (part == null) continue;
                if (originalPositions[p] != null && part.Positions != null && part.Positions.Count == originalPositions[p].Length)
                    for (int v = 0; v < originalPositions[p].Length; v++) part.Positions[v] = originalPositions[p][v];
                if (originalNormals[p] != null && part.Normals != null && part.Normals.Count == originalNormals[p].Length)
                    for (int v = 0; v < originalNormals[p].Length; v++) part.Normals[v] = originalNormals[p][v];
            }
        }

        if (preparedClipCount == 0)
        {
            if (reason.Length == 0) reason = "No clip fit within the 96 MiB animation pose cache limit.";
            return false;
        }
        cachedAnimationMesh = mesh;
        cachedAnimationClips = prepared;
        cachedBytes = usedBytes;
        if (skipped.Count > 0)
        {
            reason = "Prepared " + preparedClipCount.ToString(CultureInfo.InvariantCulture) + " of " + mesh.Clips.Count.ToString(CultureInfo.InvariantCulture)
                + " clips within the 96 MiB limit; not cached: " + String.Join(", ", skipped) + ". Uncached clips retain normal pose evaluation.";
        }
        else if (reason.Length == 0)
        {
            reason = "Prepared every clip within the 96 MiB animation pose cache limit.";
        }
        return true;
    }

    void ClearCurrentModelAnimationCache()
    {
        cachedAnimationMesh = null;
        cachedAnimationClips = null;
    }

    bool TryApplyCachedAnimationPose(DqixModelMesh mesh, int index, double seconds)
    {
        if (!ReferenceEquals(mesh, cachedAnimationMesh) || cachedAnimationClips == null
            || index < 0 || index >= cachedAnimationClips.Length) return false;
        var clip = cachedAnimationClips[index];
        if (clip == null || clip.Positions == null || clip.Positions.Length == 0) return false;
        int frame = 0;
        if (clip.SampleRate > 0)
        {
            frame = QuantizeFrame(seconds, clip.SampleRate, clip.Positions.Length);
            // Stepped playback holds the same authored frame for the whole interval. Smooth
            // playback only reuses a cached pose at an authored sample time; fractional times
            // keep the existing interpolation path unchanged.
            if (smoothMotion && Math.Abs(seconds - frame / clip.SampleRate) > 1e-7) return false;
        }
        if (frame < 0 || frame >= clip.Positions.Length) return false;
        var positions = clip.Positions[frame];
        var normals = clip.Normals[frame];
        for (int p = 0; p < mesh.Parts.Count && p < positions.Length; p++)
        {
            var part = mesh.Parts[p];
            var savedPositions = positions[p];
            if (part != null && savedPositions != null && part.Positions != null && part.Positions.Count == savedPositions.Length)
                for (int v = 0; v < savedPositions.Length; v++) part.Positions[v] = savedPositions[v];
            var savedNormals = normals[p];
            if (part != null && savedNormals != null && part.Normals != null && part.Normals.Count == savedNormals.Length)
                for (int v = 0; v < savedNormals.Length; v++) part.Normals[v] = savedNormals[v];
        }
        return true;
    }

    void ApplyPose(int index, double seconds)

    {

        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;

        if (mesh == null) return;

        bool patternChanged = index < 0;
        LastAnimationPoseUsedCache = false;

        if (index < 0) RestoreDisplayedRestPose(mesh); else

        {

            LastAnimationPoseUsedCache = TryApplyCachedAnimationPose(mesh, index, seconds);
            if (!LastAnimationPoseUsedCache)
                DqixModelSkin.Pose(mesh, index, seconds, smoothMotion);

            // Phase 3: apply same-container material (BTA0) UV SRT / colour animation per frame,

            // and pattern (BTP0) frame swap (texture + UV) when a native frame texture resolved.

            if (materialAnimation && (mesh.MaterialTracks.Count > 0 || mesh.PatternClips.Count > 0))

            {

                int frame = 0;

                if (index >= 0 && index < mesh.Clips.Count)

                {

                    var clip = mesh.Clips[index];

                    int frames = DqixModelSkin.Frames(clip);

                    double rate = DqixModelSkin.SampleRate(clip);

                    if (rate > 0) frame = (int)(seconds * rate);

                    if (frames > 0) frame = Math.Max(0, Math.Min(frames - 1, frame));

                }

                if (frame != lastMaterialFrame)

                {

                    DqixModelSkin.ApplyMaterialAnimation(mesh, mesh.Clips[index].Name, frame);

                    lastMaterialFrame = frame;

                    patternChanged = true;

                }

            }

        }

        UpdatePatternFrameIndicator(patternChanged);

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

        if (mesh == null) return "";

        if (mesh.Clips.Count == 0) return CurrentResult.UnavailableAnimations > 0 ? " " + CurrentResult.UnavailableAnimations + " staged clip(s) unavailable (converter emitted no clip)." : "";

        string binding = crossContainerAttached ? "mixed-source (cross-container tentative)" :

            CurrentContext != null && !String.IsNullOrEmpty(CurrentContext.AnimationBinding) ? "same-monster-package" : "same-container";

                string text = " " + mesh.Clips.Count + " " + binding + " clips (" + (smoothMotion ? "smooth" : "stepped") +
            " at inspection rate, Normal = quarter source speed; " + DqixPreviewTiming.ProfileVersion + " approximate timing).";

        if (CurrentResult.UnavailableAnimations > 0) text += " " + CurrentResult.UnavailableAnimations + " staged clip(s) unavailable (converter emitted no clip).";

        if (!Poseable(mesh)) return text + " Pose playback is unavailable for this scene; showing the rest pose.";

        if (clipIndex < 0 || clipIndex >= mesh.Clips.Count) return text;

        var clip = mesh.Clips[clipIndex];

        int frames = DqixModelSkin.Frames(clip);

        // While playing, the status text does not carry the frame number: a label text change repaints
        // the status strip (about 6 ms), and the frame stepper already shows the live frame.

        return text + (animating ? " Playing '" + clip.Name + "'." : " Showing '" + clip.Name + "' (frame " + CurrentFrame(mesh) + "/" + frames + ").");

    }

    void CaptureRestPose(DqixModelMesh mesh)

    {

        if (mesh == null || mesh.Parts == null) { restPositions = null; return; }

        restPositions = new System.Numerics.Vector3[mesh.Parts.Count][];

        for (int i = 0; i < mesh.Parts.Count; i++)

        {

            var positions = mesh.Parts[i] == null ? null : mesh.Parts[i].Positions;

            if (positions == null) { restPositions[i] = new System.Numerics.Vector3[0]; continue; }

            var copy = new System.Numerics.Vector3[positions.Count];

            for (int j = 0; j < positions.Count; j++) copy[j] = positions[j];

            restPositions[i] = copy;

        }

    }

    // Blank-model fallbacks (Jay 2026-12-23). They run once after a model loads, while it is still
    // at rest, and only when the rest render shows no visible pixels. Fallback 1: a collapsed rest
    // shape (model 1237) shows the first clip pose instead, framed on the posed outline; with no
    // clip the rest result stays. Fallback 2: an edge-on shape (model 4790) turns the camera to
    // the fallback yaw when that view shows pixels. A model that already shows pixels is untouched.
    void ApplyBlankRestFallbacks(DqixModelMesh mesh)
    {
        if (legacyWpf || mesh == null || CurrentResult == null || renderFrame == null || renderFrame.HasVisibleGeometry) return;
        if (Poseable(mesh) && mesh.Clips.Count > 0)
        {
            double seconds = DqixModelSkin.FirstClipFallbackTime(mesh);
            DqixModelSkin.Pose(mesh, 0, seconds, smoothMotion);
            RenderSoftwareFrame(CurrentResult);
            if (renderFrame.HasVisibleGeometry)
            {
                restFallbackClipTime = seconds;
                System.Numerics.Vector3 posedCenter; double posedRadius;
                DqixModelCameraBounds.Fit(mesh, out posedCenter, out posedRadius);
                homeCenter = DqixModelWindowsGeometry.ToPoint3D(posedCenter); homeRadius = posedRadius; Fit();
                return;
            }
            RestoreRestPose(mesh);
            RenderSoftwareFrame(CurrentResult);
        }
        if (!renderFrame.HasVisibleGeometry && Math.Abs(yaw - TurnedFallbackYaw) > 1e-9
            && DqixModelRasterizer.EdgeOnView(renderFrame, BuildCamera(), mesh.Parts))
        {
            // Edge-on only (model 4790): the canonical outline is a line. The turned view must show
            // pixels with real alpha: the ignore-alpha retry keeps its place at the canonical view
            // and never drives the turn, so alpha-0 data (invisible by design) stays as it is.
            double savedYaw = yaw;
            bool savedIgnoreAlpha = raster.FallbackIgnoreAlphaWhenBlank;
            yaw = TurnedFallbackYaw;
            raster.FallbackIgnoreAlphaWhenBlank = false;
            RenderSoftwareFrame(CurrentResult);
            raster.FallbackIgnoreAlphaWhenBlank = savedIgnoreAlpha;
            if (renderFrame.HasVisibleGeometry) { turnedFallbackYaw = yaw; return; }
            yaw = savedYaw;
            RenderSoftwareFrame(CurrentResult);
        }
    }

    // Returns the mesh to the rest view. When a blank-rest model shows the first clip pose as its
    // fallback view, that pose is applied again instead of the collapsed rest shape.
    void RestoreDisplayedRestPose(DqixModelMesh mesh)
    {
        RestoreRestPose(mesh);
        if (!double.IsNaN(restFallbackClipTime) && mesh != null && mesh.Clips != null && mesh.Clips.Count > 0 && Poseable(mesh))
            DqixModelSkin.Pose(mesh, 0, restFallbackClipTime, smoothMotion);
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

        DqixModelSkin.RestoreMaterialBase(mesh);

        lastMaterialFrame = -1;

    }

    // The Advanced tab has to fit the strip width: the stack of advanced fields wraps to the
    // width, and the details text wraps to the same width. A FlowLayoutPanel grows its height
    // with the wrapped children once its width is fixed, so the strip height tracks them.
        // Sizes the transport row and the advanced panel from the strip width. Both flow panels have
    // AutoSize off and take their height from GetPreferredSize at this width, so a resize can wrap
    // the rows without any control keeping a stale position or overlapping its neighbour.
    void LayoutAnimationStrip()
    {
        if (disposed || IsDisposed || layingOutAdvancedAnimation) return;
        layingOutAdvancedAnimation = true;
        try
        {
            int width = Math.Max(120, animationStrip.ClientSize.Width);
            int inner = Math.Max(80, width - animationStrip.Padding.Horizontal);
            if (animationTools.Width != inner) animationTools.Width = inner;
            int toolsHeight = animationTools.GetPreferredSize(new System.Drawing.Size(inner, 0)).Height;
            if (animationTools.Height != toolsHeight) animationTools.Height = toolsHeight;
            if (advancedAnimationPanel.Parent == animationStrip)
            {
                int toolsWidth = Math.Max(80, inner - advancedAnimationPanel.Padding.Horizontal);
                if (advancedAnimationTools.Width != toolsWidth) advancedAnimationTools.Width = toolsWidth;
                int advancedToolsHeight = advancedAnimationTools.GetPreferredSize(new System.Drawing.Size(toolsWidth, 0)).Height;
                if (advancedAnimationTools.Height != advancedToolsHeight) advancedAnimationTools.Height = advancedToolsHeight;
                System.Drawing.Size detailsMax = new System.Drawing.Size(toolsWidth, 0);
                if (animationDetails.MaximumSize != detailsMax) animationDetails.MaximumSize = detailsMax;
                int detailsHeight = animationDetails.GetPreferredSize(new System.Drawing.Size(toolsWidth, 0)).Height;
                int panelHeight = advancedAnimationPanel.Padding.Vertical + advancedAnimationTools.Margin.Vertical + advancedToolsHeight + animationDetails.Margin.Vertical + detailsHeight;
                if (advancedAnimationPanel.Width != inner) advancedAnimationPanel.Width = inner;
                if (advancedAnimationPanel.Height != panelHeight) advancedAnimationPanel.Height = panelHeight;
            }
            animationStrip.PerformLayout();
            Forms.Control parent = animationStrip.Parent;
            if (parent != null) parent.PerformLayout();
        }
        finally { layingOutAdvancedAnimation = false; }
    }

    void LayoutAdvancedAnimationPanel()
    {
        LayoutAnimationStrip();
    }

    void SetAdvancedAnimationVisible(bool visible)
    {
        bool inStrip = advancedAnimationPanel.Parent == animationStrip;
        if (inStrip == visible) return;
        advancedAnimationPanel.Visible = visible;
        if (visible)
        {
            animationStrip.Controls.Add(advancedAnimationPanel);
            animationStrip.Controls.SetChildIndex(advancedAnimationPanel, animationStrip.Controls.Count - 1);
        }
        else animationStrip.Controls.Remove(advancedAnimationPanel);
        advancedAnimationToggle.Text = visible ? "Hide" : "Advanced";
        advancedAnimationToggle.AccessibleName = visible ? "Hide advanced animation options" : "Show advanced animation options";
        advancedAnimationToggle.SetSelected(visible);
        LayoutAnimationStrip();
        animationStrip.PerformLayout();
        if (animationStrip.Parent != null) animationStrip.Parent.PerformLayout();
    }

    void ToggleAdvancedAnimation()
    {
        SetAdvancedAnimationVisible(!advancedAnimationPanel.Visible);
    }void SetAnimationSpeed(double value)

    {

        value = DqixPreviewTiming.ClampUserMultiplier(value);

        if (animating) FreezePlaybackTime();

        animationSpeedFactor = value;

        if (animating) ReanchorPlaybackClock();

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

                // Single-frame and still clips are accepted: Play holds frame 0 instead of refusing, and
        // the transport returns to the stopped state because no frame can advance.
        if (frames <= 1 || rate == 0)
        {
            StopAnimationTimer();
            clipTime = 0;
            if (Poseable(mesh)) { ApplyPose(clipIndex, 0); lastQuantizedFrame = CurrentFrame(mesh); }
            else lastQuantizedFrame = 0;
            SyncFrameStepper(0, frames);
            UpdateAnimationControls();
            SetStatus(statusBase);
            return;
        }
        lastQuantizedFrame = CurrentFrame(mesh);
        animating = true;
        lastPlaybackUiTick = -1;
        ReanchorPlaybackClock();

        StartAnimationPump();

        UpdateAnimationControls();

        SetStatus(statusBase);

    }

    void AdvanceAnimation()

    {

        if (!animating) return;

        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;

        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count) { StopAnimationTimer(); UpdateAnimationControls(); return; }

        var clip = mesh.Clips[clipIndex];

        int frames = DqixModelSkin.Frames(clip);

        double rate = DqixModelSkin.SampleRate(clip);

        if (frames <= 1 || rate == 0) return;

        clipTime = CurrentPlaybackSourceSeconds();

        if (clip.Duration > 0 && !loopAnimation && clipTime >= clip.Duration)
        {
            clipTime = clip.Duration;
            int last = Math.Max(0, frames - 1);
            lastQuantizedFrame = last;
            ApplyPose(clipIndex, clipTime);
            StopAnimationTimer();
            SyncFrameStepper(last, frames);
            UpdateAnimationControls();
            SetStatus(statusBase);
            return;
        }
        if (clip.Duration > 0) clipTime = DqixPreviewTiming.ModelWrapTime(clipTime, clip.Duration);

        // Keep the anchor beside the playhead so elapsed time stays small and

        // loop wraps stay exact across long inspection sessions.

        ReanchorPlaybackClock();

        int frame = DqixPreviewTiming.ModelQuantizeFrame(clipTime, rate, frames);

        bool frameChanged = frame != lastQuantizedFrame;

                // Smooth mode poses at the fractional source time on every display tick. Stepped mode
        // only draws when the source frame changes. Both use the same source-time speed, so
        // smooth changes the display density only, never the clip speed. Both update the
        // stepper and status only when the integer source frame changes, so smooth ticks do
        // not touch the options UI.

        if (!smoothMotion && !frameChanged) return;

        lastQuantizedFrame = frame;

        ApplyPose(clipIndex, clipTime);

        // The status label repaints the whole strip on a text change (about 6 ms here) and the
        // stepper layout costs about 1 ms. While playing, refresh the stepper at most 10 times per
        // second; the status text has no frame number while playing, so it does not repaint every
        // frame. Pause, stop, seek and clip changes refresh both immediately.
        if (frameChanged || !smoothMotion)

        {

            int nowTick = Environment.TickCount;
            if (lastPlaybackUiTick < 0 || unchecked(nowTick - lastPlaybackUiTick) >= 100)
            {
                lastPlaybackUiTick = nowTick;
                SyncFrameStepper(frame, frames);
                SetStatus(statusBase);
            }
        }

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

        clipIndex = index; clipTime = 0; lastQuantizedFrame = -1; lastMaterialFrame = -1;

        if (index >= 0 && Poseable(mesh)) { ApplyPose(index, 0); lastQuantizedFrame = CurrentFrame(mesh); }

        else { RestoreDisplayedRestPose(mesh); UpdatePatternFrameIndicator(true); RenderPose(); lastQuantizedFrame = 0; }

        SyncComboSelection(index);

        SyncFrameStepper(index < 0 ? 0 : CurrentFrame(mesh), index < 0 ? 0 : DqixModelSkin.Frames(mesh.Clips[index]));

        UpdateAnimationControls();

        SetStatus(statusBase);

    }

    void SyncComboSelection(int index)

    {

        if (disposed || IsDisposed || UseExternalAnimationControls) return;

        int target = index + 1;

        if (clipBox.SelectedIndex == target) return;

        changingClip = true;

        try { if (target >= 0 && target < clipBox.Items.Count) clipBox.SelectedIndex = target; }

        finally { changingClip = false; }

    }

    void SyncFrameStepper(int frame, int frames)

    {

        if (disposed || IsDisposed || UseExternalAnimationControls) return;

        if (frame < 0) frame = 0;

        changingClip = true;

        try

        {

            int maximum = frames > 0 ? frames - 1 : 0;

            if (animationFrame.Maximum != maximum) animationFrame.Maximum = maximum;

            if (animationFrame.Value != frame) animationFrame.Value = frame;

                        if (animationScrub.Maximum != maximum) animationScrub.Maximum = maximum;
            if (animationScrub.Value != frame) animationScrub.Value = frame;
            string label = frames > 0 ? "Frame " + frame + " / " + maximum : "Frame -";
            if (animationFrameLabel.Text != label) animationFrameLabel.Text = label;

        }

        finally { changingClip = false; }

    }

    void UpdateAnimationDetails(DqixModelMesh mesh)

    {

        if (disposed || IsDisposed) return;

        if (mesh == null || clipIndex < 0 || clipIndex >= mesh.Clips.Count)

        {

            animationDetails.Text = ""; animationSampleRate.Text = "";

            LayoutAdvancedAnimationPanel();

            return;

        }

        var clip = mesh.Clips[clipIndex];

        double sourceRate = DqixModelSkin.SampleRate(clip);

                animationDetails.Text = "Clip '" + clip.Name + "': " + DqixModelSkin.Frames(clip) + " frames, " + DurationText(clip.Duration) +
            " s source (" + DurationText(DqixPreviewTiming.ModelPlaybackDuration(clip.Duration, animationSpeedFactor)) +
            " s at " + NumberText(animationSpeedFactor) + "x), " + clip.Tracks.Count + " joint track(s). " + (smoothMotion ? "Smooth-sampled" : "Step-sampled") +
            " at inspection rate " + NumberText(DqixPreviewTiming.ModelEffectiveRate(sourceRate, animationSpeedFactor)) +
            "/s (source " + NumberText(sourceRate) + "/s, user " + NumberText(animationSpeedFactor) +
            "x, Normal = quarter source speed); " + DqixPreviewTiming.ProfileVersion +
            " approximate timing, not certified game-time assignment.";

        animationSampleRate.Text = "Source rate " + NumberText(sourceRate) + "/s; inspection " +

            NumberText(DqixPreviewTiming.ModelEffectiveRate(sourceRate, animationSpeedFactor)) + "/s";

        LayoutAdvancedAnimationPanel();

    }

        static bool SpeedMatches(double factor, double choice) { return Math.Abs(factor - choice) < 1e-9; }

    void UpdateAnimationControls()
    {
        // Avalonia supplies its own animation controls and listens to FrameRendered.
        // Skip the hidden legacy WinForms panel's layout and control refreshes on that path.
        if (disposed || IsDisposed || UseExternalAnimationControls) return;
        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;
        bool hasClips = mesh != null && mesh.Clips.Count > 0;
        bool poseable = hasClips && Poseable(mesh);
        bool clipSelected = poseable && clipIndex >= 0;
        bool hasMaterialAnimation = mesh != null && (mesh.MaterialTracks.Count > 0 || mesh.PatternClips.Count > 0);
        animationStrip.Enabled = mesh != null || !IsBusy;
        clipBox.Visible = hasClips;
        noClipsLabel.Visible = !hasClips;
        noClipsLabel.Text = mesh == null ? "No animation clips loaded." : CurrentResult.UnavailableAnimations > 0 ? "No playable clips; " + CurrentResult.UnavailableAnimations + " staged clip(s) unavailable (converter emitted no clip)." : "No animation clips for this model.";
        // Play shows Pause only while playback is running, and Stop is enabled only when there is a
        // frame or a running clip to return from.
        playAnimation.Enabled = clipSelected;
        playAnimation.Text = animating ? "Pause" : "Play";
        playAnimation.SetSelected(animating);
        stopAnimation.Enabled = clipSelected && (animating || clipTime > 0);
        resetBindPose.Enabled = hasClips && clipIndex >= 0;
        animationScrub.Enabled = clipSelected;
        stepBackAnimation.Enabled = clipSelected;
        stepForwardAnimation.Enabled = clipSelected;
        loopToggle.Enabled = clipSelected;
        if (!clipSelected)
        {
            changingClip = true;
            try { animationScrub.Minimum = 0; animationScrub.Maximum = 0; animationScrub.Value = 0; }
            finally { changingClip = false; }
            if (animationFrameLabel.Text != "Frame -") animationFrameLabel.Text = "Frame -";
        }
        else
        {
            int currentFrame = CurrentFrame(mesh);
            int lastFrame = Math.Max(0, DqixModelSkin.Frames(mesh.Clips[clipIndex]) - 1);
            string frameLabel = "Frame " + currentFrame + " / " + lastFrame;
            if (animationFrameLabel.Text != frameLabel) animationFrameLabel.Text = frameLabel;
        }
        // Speed choices: the active one (matching the factor playback really uses) is filled; a
        // non-standard factor such as 0.5x is shown in the readout beside them.
        normalAnimation.Enabled = clipSelected;
        fasterAnimation.Enabled = clipSelected;
        fastestAnimation.Enabled = clipSelected;
        quickestAnimation.Enabled = clipSelected;
        normalAnimation.SetSelected(clipSelected && SpeedMatches(animationSpeedFactor, 1.0));
        fasterAnimation.SetSelected(clipSelected && SpeedMatches(animationSpeedFactor, 2.0));
        fastestAnimation.SetSelected(clipSelected && SpeedMatches(animationSpeedFactor, 4.0));
        quickestAnimation.SetSelected(clipSelected && SpeedMatches(animationSpeedFactor, 8.0));
        bool standardSpeed = SpeedMatches(animationSpeedFactor, 1.0) || SpeedMatches(animationSpeedFactor, 2.0) || SpeedMatches(animationSpeedFactor, 4.0) || SpeedMatches(animationSpeedFactor, 8.0);
        animationSpeed.Text = NumberText(animationSpeedFactor) + "x";
        animationSpeed.Visible = clipSelected && !standardSpeed;
        animationFrame.Enabled = clipSelected;
        smoothMotionToggle.Enabled = clipSelected;
        RefreshClipLabels(mesh);
        UpdateActionControls();
        UpdateAnimationDetails(mesh);
    }

    // Retry, Cancel and the advanced actions are enabled only when they apply to the current state.
    void UpdateActionControls()
    {
        if (disposed || IsDisposed) return;
        bool selected = choices.SelectedItem != null;
        bool hasMesh = CurrentResult != null && CurrentResult.Mesh != null;
        bool hasClips = hasMesh && CurrentResult.Mesh.Clips.Count > 0;
        bool trackable = hasMesh && (CurrentResult.Mesh.MaterialTracks.Count > 0 || CurrentResult.Mesh.PatternClips.Count > 0);
        bool failed = (lastLoadFailed || lastLoadCancelled) && selected;
        if (load != null) load.Enabled = failed && !IsBusy;
        if (cancel != null) cancel.Enabled = IsBusy;
        if (rebuild != null) rebuild.Enabled = selected && !IsBusy;
        if (animationStrip != null) animationStrip.Enabled = !IsBusy || hasMesh;
        if (advancedAnimationToggle != null) advancedAnimationToggle.Enabled = !IsBusy && (hasClips || trackable);
        if (clipBox != null) clipBox.Enabled = !IsBusy && hasClips;
        if (materialAnimationToggle != null) materialAnimationToggle.Enabled = !IsBusy && trackable;
        if (ambientTintToggle != null) ambientTintToggle.Enabled = !IsBusy && trackable;
        if (crossContainerToggle != null) crossContainerToggle.Enabled = !IsBusy && hasClips;
        if (libraryBox != null) libraryBox.Enabled = !IsBusy && crossContainerToggle.Checked && libraryBox.Items.Count > 0;
        if (attachLibraryButton != null) attachLibraryButton.Enabled = !IsBusy && crossContainerToggle.Checked && libraryBox.SelectedIndex >= 0;
    }void PrepareAnimation()

    {

        StopAnimationTimer();

        clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1; lastMaterialFrame = -1; restPositions = null; restFallbackClipTime = double.NaN; turnedFallbackYaw = double.NaN;

        var mesh = CurrentResult == null ? null : CurrentResult.Mesh;

        if (mesh != null) { CaptureRestPose(mesh); DqixModelSkin.RestoreMaterialBase(mesh); ApplyBlankRestFallbacks(mesh); }

        if (disposed || IsDisposed) return;

        int initialClip = DqixModelSkin.DefaultClipIndex(mesh);
        changingClip = true;

        try

        {

            clipBox.BeginUpdate();

            clipBox.Items.Clear();

            clipBox.Items.Add(RestClipLabel);
            if (mesh != null) foreach (var clip in mesh.Clips) clipBox.Items.Add(ClipLabel(clip, animationSpeedFactor));

            clipBox.SelectedIndex = initialClip >= 0 ? initialClip + 1 : 0;

            clipBox.EndUpdate();

            animationFrame.Minimum = 0; animationFrame.Maximum = 0; animationFrame.Value = 0;

            animationScrub.Minimum = 0; animationScrub.Maximum = 0; animationScrub.Value = 0;

            // Phase 2: populate the cross-container library list (pure animation libraries only).

            libraryBox.BeginUpdate(); libraryBox.Items.Clear();

            if (index != null) foreach (var lib in index.AnimationLibraries)

                libraryBox.Items.Add((lib.Source ?? lib.Parent) + " (" + lib.MemberCount + " clip" + (lib.MemberCount == 1 ? "" : "s") + ")");

            libraryBox.EndUpdate();

            crossContainerToggle.Checked = crossContainerAttached;

            libraryBox.Enabled = crossContainerToggle.Checked && libraryBox.Items.Count > 0;

            attachLibraryButton.Enabled = crossContainerToggle.Checked && libraryBox.SelectedIndex >= 0;

        }

        finally { changingClip = false; }

        SetAdvancedAnimationVisible(false);

        // Jay 2026-12-27: the viewer's default is the first animation clip in the list; rest pose
        // is used only when the model has no clip. When the clip's first frame draws no visible
        // pixel with real transparency, show the halfway frame instead (effect-frame rule).
        if (mesh != null && mesh.Clips != null && mesh.Clips.Count > 0)
        {
            SelectClipIndex(initialClip);
            if (renderFrame != null && !renderFrame.HasVisibleGeometry)
            {
                int frames = DqixModelSkin.Frames(mesh.Clips[initialClip]);
                if (frames > 1)
                {
                    int halfwayFrame = (frames - 1) / 2;
                    if (halfwayFrame > 0) ShowAnimationFrame(halfwayFrame);
                }
            }
        }
        else
        {
            // User playback speed and loop choice survive a model/rig switch and reload.
            UpdateAnimationControls();
        }
    }

    void ResetAnimationState()

    {

        StopAnimationTimer();

        clipIndex = -1; clipTime = 0; lastQuantizedFrame = -1; lastMaterialFrame = -1; restPositions = null; restFallbackClipTime = double.NaN; turnedFallbackYaw = double.NaN;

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

            animationScrub.Minimum = 0; animationScrub.Maximum = 0; animationScrub.Value = 0;

        }

        finally { changingClip = false; }

        SetAdvancedAnimationVisible(false);

        // Keep the user's speed and loop choice across a workspace reload.
        UpdateAnimationControls();

    }

    protected override void Dispose(bool disposing)

    {

        if (disposing && !disposed && gpuViewport != null && !gpuViewport.IsCurrentThreadOwner)

            throw new InvalidOperationException("Model browser GPU viewport must be disposed on the thread that created its WGL context.");

        if (disposing && !disposed)

        {

            if (!WaitForShutdown(250))

                throw new InvalidOperationException("Model browser shutdown incomplete: workers are still running. Resources retained; retry after drain.");

            try { FlushThumbnailUi(); } catch (Exception) { }
            StopPrewarm();
            CancelAllThumbs(true, true);
            Stopwatch drainClock = Stopwatch.StartNew();
            while (!ThumbOpsQuiescent && drainClock.ElapsedMilliseconds < 500) Thread.Sleep(2);
            try { FlushThumbnailUi(); } catch (Exception) { }
            ClearDisplayThumbnails();
            DqixThumbnailSchedulerLease lease = thumbnailLease;
            thumbnailLease = null;
            if (thumbnailGenerator != null) thumbnailGenerator.DetachBrowser();
            if (lease != null)
            {
                try { lease.Release(); }
                catch (Exception error) { Trace.TraceError("Model thumbnail scheduler release: " + error.Message); }
            }
            lock (thumbOps) { thumbOpsClosed = 1; thumbOps.Clear(); thumbOpsPumping = 0; }
            lock (equipmentThumbnailGate) { equipmentThumbnailIndex = null; }

            disposed = true; CancelPending(); searchTimer.Dispose(); contextReasonToolTip.Dispose();

            StopAnimationPump(); PinCurrentModelCache(null); restPositions = null;

            if (gpuViewport != null)
            {
                gpuViewport.Dispose();
                gpuViewport = null;
            }

            if (wpf != null) wpf.ReleaseMouseCapture();

            if (viewport != null) viewport.Children.Clear();

            if (host != null) { host.Child = null; host.Dispose(); host = null; }

            ReleaseRenderBitmaps();

            if (surface != null) { surface.Dispose(); surface = null; }

            textureByPath.Clear(); frame = null;

            CurrentResult = null; index = null;

        }

        base.Dispose(disposing);

    }

}

// Browser-side adapter for the shared thumbnail generator. It carries the test-only
// synthetic renderer hook (prewarmRenderer) when one is set, and otherwise calls the
// canonical generator (native path when it lands, converter fallback now).
public sealed class DqixModelBrowserThumbnailGenerator : IDqixThumbnailGenerator, IDisposable
{
    DqixModelBrowser owner;
    readonly DqixThumbnailGenerator inner;
    volatile bool detached;

    public DqixModelBrowserThumbnailGenerator(DqixModelBrowser owner, DqixModelResources resources)
    {
        this.owner = owner;
        inner = new DqixThumbnailGenerator(resources);
    }

    public string Name { get { return inner.Name; } }
    public string Version { get { return inner.Version; } }

    public void DetachBrowser() { detached = true; owner = null; }

    public DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token)
    {
        DqixModelBrowser browser = detached ? null : owner;
        Func<string, int, int, CancellationToken, Bitmap> hook = browser == null ? null : browser.prewarmRenderer;
        if (hook == null) return inner.GenerateMaster(request, token);
        return SyntheticMaster(request, hook, token);
    }

    static DqixThumbnailGenerateResult SyntheticMaster(DqixThumbnailRequest request, Func<string, int, int, CancellationToken, Bitmap> hook, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Stopwatch clock = Stopwatch.StartNew();
        DqixThumbnailGenerateResult generated = new DqixThumbnailGenerateResult();
        generated.Generator = DqixThumbnailGeneratorKind.Converter;
        generated.GeneratorVersion = DqixModelResources.ConverterSHA256;
        generated.FallbackReason = DqixThumbnailFallbackReason.NativeDisabled;
        generated.FallbackDetail = "Synthetic model thumbnail renderer.";
        generated.ResolvedPose = new DqixThumbnailResolvedPose();
        generated.ResolvedPose.PoseKind = "rest"; generated.ResolvedPose.ClipRule = "none";
        Bitmap source = null;
        try
        {
            source = hook(request.Context == null ? "" : request.Context.Id, 256, 256, token);
            if (source == null)
            {
                generated.Success = false;
                generated.FailureReason = "EmptyGeometry";
                generated.FailureDetail = "The synthetic renderer returned no image.";
                generated.ElapsedMs = clock.Elapsed.TotalMilliseconds;
                return generated;
            }
            Bitmap master = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(master))
            {
                graphics.Clear(System.Drawing.Color.FromArgb(255, 28, 32, 42));
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(source, new Rectangle(0, 0, master.Width, master.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
                }
            }
            generated.Success = true;
            generated.Visible = true;
            generated.Image = master;
            generated.ElapsedMs = clock.Elapsed.TotalMilliseconds;
            return generated;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            generated.Success = false;
            generated.FailureReason = "ConverterFailed";
            generated.FailureDetail = error.Message ?? "";
            generated.ElapsedMs = clock.Elapsed.TotalMilliseconds;
            return generated;
        }
        finally { if (source != null) { try { source.Dispose(); } catch (Exception) { } } }
    }

    public void Dispose()
    {
        owner = null;
        try { inner.Dispose(); } catch (Exception) { }
    }
}


// Saves the model index a workspace produced, so a launch reads a file instead of rebuilding the list.

// The cache is a build artefact, never a source of truth. It is checked against the workspace path and

// against every model file it was built from (relative path, byte length, last write time), it carries

// its own SHA-256, and any doubt means a rebuild. Catalog rows are never stored in it: they are put

// back from the live catalog, so a cached entry cannot show a row that a rebuild would not produce.

public static class DqixModelIndexCache

{

    const string Header = "dqix-model-index 3";

    const string Footer = "sha256 ";

    static readonly System.Text.UTF8Encoding Utf8 = new System.Text.UTF8Encoding(false);

    // What a load did, so the status line and the self-test can say it with the real time.

    public sealed class Note

    {

        public bool FromCache;

        public double Seconds;

        public string CachePath, Detail;

        public int Contexts;

    }

    // Inside the prepared workspace, so no run writes to AppData or the system TEMP folder. One file
    // per workspace root path: a different workspace cannot find, read or overwrite this one.

    public static string Folder(DqixModelOptions options)

    {

        return Path.Combine(Path.GetFullPath(options.Workspace).TrimEnd('\\'), "Cache", "ModelIndex");

    }

    public static string PathFor(DqixModelOptions options)

    {

        string workspace = Path.GetFullPath(options.Workspace).TrimEnd('\\').ToLowerInvariant();

        return Path.Combine(Folder(options), Digest(System.Text.Encoding.UTF8.GetBytes(workspace)) + ".idx");

    }

    public static void Delete(DqixModelOptions options)

    {

        if (options == null) return;

        string path = PathFor(options);

        if (File.Exists(path)) File.Delete(path);

    }

    // Returns the saved index when it is provably current, otherwise builds one and saves it. The

    // returned index is the same object either way, so callers cannot tell a cache hit from a rebuild

    // except through Note.

    public static DqixModelIndex Open(DqixModelResources resources, DqixViewerLibrary library, DqixModelOptions options,

        CancellationToken token, Action<string> progress, out Note note)

    {

        var clock = Stopwatch.StartNew();

        note = new Note { CachePath = PathFor(options) };

        string reason = "";

        string catalogIdentity = CatalogIdentityFor(library, options.Workspace, token);

        DqixModelIndex cached = null;

        try { cached = Read(note.CachePath, options, library, catalogIdentity, token, out reason); }

        catch (OperationCanceledException) { throw; }

        catch (Exception error) { reason = error.Message; cached = null; }

        if (cached != null)

        {

            note.FromCache = true; note.Seconds = clock.Elapsed.TotalSeconds; note.Contexts = cached.Contexts.Count;

            note.Detail = "Model list ready: " + Count(note.Contexts) + " from the saved index in " + Seconds(note.Seconds) + ".";

            return cached;

        }

        if (progress != null) progress(reason.Length > 0 ? "Building the model list (" + reason + ")." : "Building the model list.");

        DqixModelIndex index = resources.BuildIndex(token, progress);

        KeepBackedContexts(index, options.Workspace);

        note.FromCache = false; note.Seconds = clock.Elapsed.TotalSeconds; note.Contexts = index.Contexts.Count;

        string saved = " and saved";

        try { Write(note.CachePath, options, index, catalogIdentity); }

        catch (Exception error) { saved = "; the list could not be saved (" + error.Message + ")"; }

        note.Detail = "Model list ready: " + Count(note.Contexts) + ", index rebuilt in " + Seconds(note.Seconds) + saved + ".";

        return index;

    }

    static string Count(int contexts) { return contexts.ToString(CultureInfo.InvariantCulture) + " context(s)"; }

    static string Seconds(double value) { return value.ToString("0.0", CultureInfo.InvariantCulture) + " s"; }

    static string Digest(byte[] bytes)

    {

        using (var sha = System.Security.Cryptography.SHA256.Create())

            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();

    }

    // A path as the catalog states it: relative to the workspace when it is inside it.

    static string Relative(string workspace, string path)

    {

        if (String.IsNullOrEmpty(path)) return "";

        string root = Path.GetFullPath(workspace).TrimEnd('\\');

        string full = Path.GetFullPath(path);

        return full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length + 1) : full;

    }

    static string Full(string workspace, string relative)

    {

        string root = Path.GetFullPath(workspace).TrimEnd('\\');

        return Path.IsPathRooted(relative) ? relative : Path.Combine(root, relative);

    }

    // Occurrence groups key their source by a normalized full SourcePath. Write and read the saved

    // index in that same form; a relative path in an older cache still resolves through Full.

    static string FullPath(string workspace, string path)

    {

        if (String.IsNullOrEmpty(path)) return "";

        return Path.GetFullPath(Full(workspace, path));

    }

    // A catalog context is loadable only when it names a native file inside this workspace
    // and carries the native identity used to verify that file. Keep this rule identical for
    // newly built and cached indexes so an unbacked catalog row never reaches a loader.
    static bool HasNativeFileBacking(DqixModelContext context, string workspace)
    {
        if (context == null || String.IsNullOrEmpty(context.NativeSHA256) || String.IsNullOrEmpty(context.NativePath)) return false;
        try
        {
            string root = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(context.NativePath);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
            return File.Exists(full);
        }
        catch (Exception) { return false; }
    }

    static int KeepBackedContexts(DqixModelIndex index, string workspace)
    {
        int before = index.Contexts.Count;
        index.Contexts.RemoveAll(delegate(DqixModelContext context) { return !HasNativeFileBacking(context, workspace); });
        return before - index.Contexts.Count;
    }
    // A field that can hold any text: a tab would break the column, a newline the line.

    static string Esc(string value)

    {

        if (value == null) return "";

        return value.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r");

    }

    static string Unesc(string value)

    {

        if (String.IsNullOrEmpty(value)) return "";

        var text = new System.Text.StringBuilder(value.Length);

        for (int i = 0; i < value.Length; i++)

        {

            char c = value[i];

            if (c != '\\' || i + 1 >= value.Length) { text.Append(c); continue; }

            char next = value[++i];

            if (next == 't') text.Append('\t');

            else if (next == 'n') text.Append('\n');

            else if (next == 'r') text.Append('\r');

            else text.Append(next);

        }

        return text.ToString();

    }

    static string Number(long value) { return value.ToString(CultureInfo.InvariantCulture); }

    static string Flag(bool value) { return value ? "1" : "0"; }

    // Bind a saved model index to the exact occurrence catalog identity. The verified startup
    // catalog supplies a content hash that is independent of the workspace's absolute location.
    // In-memory test libraries derive the same identity from the fields BuildIndex consumes.
    public static string CatalogIdentityFor(DqixViewerLibrary library, string workspace, CancellationToken token)
    {
        if (library == null) throw new ArgumentNullException("library");
        if (library.Catalog != null && library.Catalog.Inputs != null)
        {
            DqixStartupInput[] inputs = library.Catalog.Inputs.Where(input =>
                String.Equals(Path.GetFileName(input.Path), "occurrences.csv", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (inputs.Length != 1 || String.IsNullOrEmpty(inputs[0].SHA256))
                throw new InvalidDataException("The verified catalog does not identify one occurrences.csv input.");
            return "occurrences-sha256:" + inputs[0].SHA256.ToLowerInvariant();
        }

        var groups = DqixModelResources.AdmittedGroups(library.OccurrenceRecords, token, workspace);
        var canonical = new System.Text.StringBuilder();
        foreach (var pair in groups.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            DqixCatalogRow first = pair.Value[0];
            string relativeSource = DqixAnimationIdentity.Relative(workspace, DqixModelResources.InventoryPath(workspace, first.Field("SourcePath")));
            canonical.Append(first.Field("OriginalId")).Append('\0').Append(first.Field("Source")).Append('\0')
                .Append(first.Field("SourceSHA256")).Append('\0').Append(relativeSource).Append('\n')
                .Append(first.Field("ReplacementMetadata")).Append('\n');
            foreach (string asset in pair.Value.Select(row => row.Field("AssetId")).OrderBy(value => value, StringComparer.Ordinal))
                canonical.Append(asset).Append('\n');
            canonical.Append("--group--\n");
        }
        return "occurrences-derived-sha256:" + Digest(Utf8.GetBytes(canonical.ToString()));
    }

    static void Write(string path, DqixModelOptions options, DqixModelIndex index, string catalogIdentity)

    {

        var text = new System.Text.StringBuilder();

        text.Append(Header).Append('\n');

        text.Append("workspace\t").Append(Esc(Path.GetFullPath(options.Workspace).TrimEnd('\\'))).Append('\n');

        text.Append("count\t").Append(Number(index.AdmittedOccurrenceRows)).Append('\t').Append(Number(index.MetadataRowsResolved))

            .Append('\t').Append(Number(index.InventoryRows)).Append('\n');

        text.Append("inventory\t").Append(Esc(index.InventorySHA256 ?? "")).Append('\n');

        text.Append("catalog\t").Append(Esc(catalogIdentity)).Append('\n');

        // The files this list was built from: every model source and decoded member, plus the inventory

        // the rows came from. Their relative path, length and write time are the whole invalidation key.

        var files = new List<string>();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var context in index.Contexts)

        {

            AddFile(files, seen, options.Workspace, context.SourcePath);

            AddFile(files, seen, options.Workspace, context.NativePath);

        }

        AddFile(files, seen, options.Workspace, Path.Combine(options.Workspace, @"TEXTURE_EXPORT\files.csv"));

        files.Sort(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)

        {

            string full = Full(options.Workspace, file);

            if (!File.Exists(full))

            {

                text.Append("missing\t").Append(Esc(file)).Append('\n');

                continue;

            }

            var info = new FileInfo(full);

            text.Append("file\t").Append(Esc(file)).Append('\t').Append(Number(info.Length))

                .Append('\t').Append(Number(info.LastWriteTimeUtc.Ticks)).Append('\n');

        }

        foreach (var library in index.AnimationLibraries)

        {

            text.Append("lib\t").Append(Esc(library.Parent)).Append('\t').Append(Esc(library.Source)).Append('\n');

            foreach (var member in library.Members) text.Append("cl\t").Append(Member(member)).Append('\n');

        }

        foreach (var context in index.Contexts)

        {

            text.Append("ctx\t").Append(Esc(context.Id)).Append('\t').Append(Esc(context.Source)).Append('\t')

                .Append(Esc(context.OriginalId)).Append('\t').Append(Esc(FullPath(options.Workspace, context.SourcePath))).Append('\t')

                .Append(Esc(context.SourceSHA256)).Append('\t').Append(Esc(Relative(options.Workspace, context.NativePath))).Append('\t')

                .Append(Esc(context.NativeSHA256)).Append('\t').Append(Esc(context.WrapperChain)).Append('\t')

                .Append(Esc(context.InventorySHA256)).Append('\t').Append(Esc(context.IndexError)).Append('\t')

                .Append(Esc(context.LastDisposition)).Append('\t').Append(Flag(context.Loose)).Append('\t')

                .Append(Number(context.WithheldAnimations)).Append('\t').Append(Number(context.WithheldModels)).Append('\t')

                .Append(Number(context.WithheldMaterialAnimations)).Append('\t').Append(Number(context.WithheldColourAnimations)).Append('\t')

                .Append(Number(context.WithheldPatternAnimations)).Append('\t').Append(Esc(context.AnimationBinding)).Append('\t')

                .Append(Esc(context.AnimationIndexWarning)).Append('\t').Append(Esc(context.VerifiedSourceRelationship)).Append('\t')

                .Append(context.Records.Count > 0 ? "1" : "0").Append('\n');

            foreach (var asset in context.AssetIds) text.Append("asset\t").Append(Esc(asset)).Append('\n');

            foreach (var member in context.Animations) text.Append("anim\tbca\t").Append(Member(member)).Append('\n');

            foreach (var member in context.MaterialAnimations) text.Append("anim\tbta\t").Append(Member(member)).Append('\n');

            foreach (var member in context.ColourAnimations) text.Append("anim\tbma\t").Append(Member(member)).Append('\n');

            foreach (var member in context.PatternAnimations) text.Append("anim\tbtp\t").Append(Member(member)).Append('\n');

        }

        string body = text.ToString();

        string final = body + Footer + Digest(Utf8.GetBytes(body)) + "\n";

        Directory.CreateDirectory(Path.GetDirectoryName(path));

        string temporary = path + ".tmp";

        File.WriteAllText(temporary, final, Utf8);

        if (File.Exists(path)) File.Delete(path);

        File.Move(temporary, path);

    }

    static void AddFile(List<string> files, HashSet<string> seen, string workspace, string path)

    {

        if (String.IsNullOrEmpty(path)) return;

        string relative = Relative(workspace, path);

        if (seen.Add(relative)) files.Add(relative);

    }

    static string Member(DqixAnimationMember member)

    {

        return Esc(member.Path) + "\t" + Esc(member.SHA256) + "\t" + Esc(member.Name) + "\t" + Esc(member.Identity) + "\t" +

            Esc(member.Ancestry) + "\t" + Esc(member.NativeId) + "\t" + Number(member.Bytes) + "\t" + Esc(member.Kind) + "\t" +

            Number(member.ZoneMask) + "\t" + Number(member.ZoneSlot) + "\t" + Esc(member.SourceSHA256) + "\t" +

            Esc(member.WrapperChain) + "\t" + Esc(member.Source);

    }

    static DqixAnimationMember ReadMember(string[] cells, int start)

    {

        var member = new DqixAnimationMember();

        member.Path = Unesc(cells[start]); member.SHA256 = Unesc(cells[start + 1]); member.Name = Unesc(cells[start + 2]);

        member.Identity = Unesc(cells[start + 3]); member.Ancestry = Unesc(cells[start + 4]); member.NativeId = Unesc(cells[start + 5]);

        member.Bytes = Int64.Parse(Unesc(cells[start + 6]), CultureInfo.InvariantCulture);

        member.Kind = Unesc(cells[start + 7]);

        member.ZoneMask = UInt32.Parse(Unesc(cells[start + 8]), CultureInfo.InvariantCulture);

        member.ZoneSlot = Int32.Parse(Unesc(cells[start + 9]), CultureInfo.InvariantCulture);

        member.SourceSHA256 = Unesc(cells[start + 10]); member.WrapperChain = Unesc(cells[start + 11]); member.Source = Unesc(cells[start + 12]);

        return member;

    }

    // Returns the saved index only when every check passes; otherwise null and a short reason why.

    static DqixModelIndex Read(string path, DqixModelOptions options, DqixViewerLibrary library, string catalogIdentity, CancellationToken token, out string reason)

    {

        reason = "";

        if (!File.Exists(path)) { reason = "no saved index"; return null; }

        // The file ends with the footer line and one newline, so the newline is dropped before the
        // last line is read. Without this the footer always looked empty and every run rebuilt the
        // whole model list: the 33-39 s stall the self-test measured twice.
        string text = File.ReadAllText(path, Utf8).TrimEnd('\n');

        int cut = text.LastIndexOf('\n');

        if (cut < 0 || !text.Substring(cut + 1).StartsWith(Footer, StringComparison.Ordinal)) { reason = "the saved index is incomplete"; return null; }

        string body = text.Substring(0, cut + 1);

        string expected = text.Substring(cut + 1 + Footer.Length).Trim();

        if (!String.Equals(expected, Digest(Utf8.GetBytes(body)), StringComparison.OrdinalIgnoreCase)) { reason = "the saved index failed its checksum"; return null; }

        string[] lines = body.Split(new string[] { "\n" }, StringSplitOptions.RemoveEmptyEntries);

        if (lines.Length < 5 || lines[0] != Header) { reason = "the saved index is not a current model index"; return null; }

        string[] head = lines[1].Split('\t');

        if (head.Length != 2 || head[0] != "workspace") { reason = "the saved index has no workspace"; return null; }

        if (!String.Equals(Unesc(head[1]), Path.GetFullPath(options.Workspace).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))

        { reason = "the saved index belongs to another workspace"; return null; }

        var index = new DqixModelIndex();

        var files = new List<string[]>();

        var missingFiles = new List<string>();

        var libraries = new List<DqixAnimationLibrary>();

        DqixAnimationLibrary currentLibrary = null;

        DqixModelContext current = null;

        bool currentHadRecords = false;

        var hadRecords = new List<bool>();

        string savedCatalogIdentity = null;

        index.Contexts.Clear();

        for (int i = 2; i < lines.Length; i++)

        {

            token.ThrowIfCancellationRequested();

            string[] cells = lines[i].Split('\t');

            if (cells[0] == "count" && cells.Length == 4)

            {

                index.AdmittedOccurrenceRows = Int32.Parse(cells[1], CultureInfo.InvariantCulture);

                index.MetadataRowsResolved = Int32.Parse(cells[2], CultureInfo.InvariantCulture);

                index.InventoryRows = Int32.Parse(cells[3], CultureInfo.InvariantCulture);

            }

            else if (cells[0] == "inventory" && cells.Length == 2) index.InventorySHA256 = Unesc(cells[1]);

            else if (cells[0] == "catalog" && cells.Length == 2) savedCatalogIdentity = Unesc(cells[1]);

            else if (cells[0] == "file" && cells.Length == 4) files.Add(cells);

            else if (cells[0] == "missing" && cells.Length == 2) missingFiles.Add(Unesc(cells[1]));

            else if (cells[0] == "lib" && cells.Length == 3)

            {

                currentLibrary = new DqixAnimationLibrary { Parent = Unesc(cells[1]), Source = Unesc(cells[2]) };

                libraries.Add(currentLibrary); current = null;

            }

            else if (cells[0] == "cl" && cells.Length == 14 && currentLibrary != null) currentLibrary.Members.Add(ReadMember(cells, 1));

            else if (cells[0] == "ctx" && cells.Length == 22)

            {

                current = new DqixModelContext

                {

                    Id = Unesc(cells[1]), Source = Unesc(cells[2]), OriginalId = Unesc(cells[3]),

                    SourcePath = Full(options.Workspace, Unesc(cells[4])), SourceSHA256 = Unesc(cells[5]),

                    NativePath = Full(options.Workspace, Unesc(cells[6])), NativeSHA256 = Unesc(cells[7]),

                    WrapperChain = Unesc(cells[8]), InventorySHA256 = Unesc(cells[9]), IndexError = Unesc(cells[10]),

                    LastDisposition = Unesc(cells[11]), Loose = Unesc(cells[12]) == "1",

                    WithheldAnimations = Int32.Parse(Unesc(cells[13]), CultureInfo.InvariantCulture),

                    WithheldModels = Int32.Parse(Unesc(cells[14]), CultureInfo.InvariantCulture),

                    WithheldMaterialAnimations = Int32.Parse(Unesc(cells[15]), CultureInfo.InvariantCulture),

                    WithheldColourAnimations = Int32.Parse(Unesc(cells[16]), CultureInfo.InvariantCulture),

                    WithheldPatternAnimations = Int32.Parse(Unesc(cells[17]), CultureInfo.InvariantCulture),

                    AnimationBinding = Unesc(cells[18]), AnimationIndexWarning = Unesc(cells[19])

                };

                current.VerifiedSourceRelationship = Unesc(cells[20]);

                currentHadRecords = Unesc(cells[21]) == "1";

                index.Contexts.Add(current);

                hadRecords.Add(currentHadRecords);

                currentLibrary = null;

            }

            else if (cells[0] == "asset" && cells.Length == 2 && current != null) current.AssetIds.Add(Unesc(cells[1]));

            else if (cells[0] == "anim" && cells.Length == 15 && current != null)

            {

                DqixAnimationMember member = ReadMember(cells, 2);

                if (cells[1] == "bca") current.Animations.Add(member);

                else if (cells[1] == "bta") current.MaterialAnimations.Add(member);

                else if (cells[1] == "bma") current.ColourAnimations.Add(member);

                else if (cells[1] == "btp") current.PatternAnimations.Add(member);

            }

            else { reason = "the saved index has a line this build does not understand"; return null; }

        }

        index.AnimationLibraries.AddRange(libraries);

        if (String.IsNullOrEmpty(savedCatalogIdentity) || !String.Equals(savedCatalogIdentity, catalogIdentity, StringComparison.Ordinal))
        { reason = "the occurrence catalog changed since the saved index"; return null; }

        // Older indexes can contain catalog rows whose decode never produced a native file.
        // Drop those rows before catalog reattachment; keep the record flags aligned by object.
        var recordsByContext = new Dictionary<DqixModelContext, bool>();
        for (int i = 0; i < index.Contexts.Count; i++) recordsByContext[index.Contexts[i]] = hadRecords[i];
        int staleContexts = KeepBackedContexts(index, options.Workspace);
        if (staleContexts > 0) { reason = "the saved index contains contexts without native file backing"; return null; }
        hadRecords.Clear();
        foreach (DqixModelContext context in index.Contexts) hadRecords.Add(recordsByContext[context]);
        // Every file it was built from must still be the same file.

        foreach (var entry in files)

        {

            string name = Unesc(entry[1]);

            string full = Full(options.Workspace, name);

            var info = new FileInfo(full);

            if (!info.Exists) { reason = "a model file it was built from is gone: " + name; return null; }

            if (info.Length != Int64.Parse(entry[2], CultureInfo.InvariantCulture) ||

                info.LastWriteTimeUtc.Ticks != Int64.Parse(entry[3], CultureInfo.InvariantCulture))

            { reason = "a model file it was built from changed: " + name; return null; }

        }

        // A moved or partial prepared workspace can have indexed paths whose output file is
        // currently absent. Reuse is safe while it stays absent; rebuild if it later appears.
        foreach (string name in missingFiles)

        {

            string full = Full(options.Workspace, name);

            if (File.Exists(full)) { reason = "a model file recorded as missing is now present: " + name; return null; }

        }

        // The rows come from the live catalog, so a context can only appear with the rows a rebuild gives it.

        Dictionary<string, List<DqixCatalogRow>> groups = DqixModelResources.AdmittedGroups(library.OccurrenceRecords, token, options.Workspace);

        for (int i = 0; i < index.Contexts.Count; i++)

        {

            if (!hadRecords[i]) continue;

            var context = index.Contexts[i];

            string key = context.OriginalId + "\0" + context.Source + "\0" + context.SourceSHA256 + "\0" + DqixModelResources.InventoryPath(options.Workspace, context.SourcePath);

            List<DqixCatalogRow> rows;

            if (!groups.TryGetValue(key, out rows)) { reason = "the catalog no longer matches the saved index"; return null; }

            context.Records.AddRange(rows);

        }

        return index;

    }

}

// A job group of model-viewer buttons. Every button in one group takes the same size, measured
// from the widest label with the current font, so the size follows DPI and font changes instead
// of being pinned once at construction.
public sealed class DqixModelButtonGroup
{
    public readonly List<DqixModelButton> Buttons = new List<DqixModelButton>();
    public void Add(DqixModelButton button) { if (button == null) return; button.Group = this; Buttons.Add(button); }
    public int PreferredWidth()
    {
        int width = 0;
        foreach (DqixModelButton button in Buttons) if (button != null) width = Math.Max(width, button.TextWidth());
        return width;
    }
}

public enum DqixModelButtonKind { Primary, Secondary, Quiet, Choice }

// Flat painted model-viewer button. It draws from the viewer palette in both themes and shows its
// selected/on state as a filled background instead of one shade of grey. AutoSize stays on with a
// preferred size that the group shares, so no button clips or overlaps its neighbour at any scale.
public sealed class DqixModelButton : Forms.Button
{
    public DqixModelButtonKind Kind = DqixModelButtonKind.Secondary;
    public DqixModelButtonGroup Group;
    public bool Selected;
    DqixViewerTheme theme = DqixViewerTheme.Light;
    bool hovered, pressed;

    public DqixModelButton()
    {
        SetStyle(Forms.ControlStyles.UserPaint | Forms.ControlStyles.AllPaintingInWmPaint | Forms.ControlStyles.OptimizedDoubleBuffer | Forms.ControlStyles.ResizeRedraw, true);
        FlatStyle = Forms.FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        AutoSize = true;
        AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink;
        AutoEllipsis = false;
        UseMnemonic = false;
        TextAlign = ContentAlignment.MiddleCenter;
        Margin = new Forms.Padding(2, 2, 2, 2);
        TabStop = false;
    }

    public void UseTheme(DqixViewerTheme value) { theme = value ?? DqixViewerTheme.Light; Invalidate(); }

    public void SetSelected(bool value) { if (Selected == value) return; Selected = value; Invalidate(); }

    internal int TextWidth()
    {
        System.Drawing.Size measured = Forms.TextRenderer.MeasureText(Text ?? "", Font, new System.Drawing.Size(4096, 4096), Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix);
        return measured.Width + 20;
    }

    public override System.Drawing.Size GetPreferredSize(System.Drawing.Size proposedSize)
    {
        System.Drawing.Size measured = Forms.TextRenderer.MeasureText(Text ?? "", Font, new System.Drawing.Size(4096, 4096), Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix);
        int width = measured.Width + 20;
        if (Group != null) width = Math.Max(width, Group.PreferredWidth());
        int height = Math.Max(28, measured.Height + 11);
        return new System.Drawing.Size(width, height);
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (Parent != null) Parent.PerformLayout(); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(Forms.MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(Forms.MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool dark = theme.IsDark;
        System.Drawing.Color surface = theme.ControlSurface, window = theme.Window, text = theme.Text;
        System.Drawing.Color hover = theme.Hover, pressedColor = theme.Pressed, border = theme.Border;
        System.Drawing.Color muted = dark ? System.Drawing.Color.FromArgb(178, 184, 196) : System.Drawing.SystemColors.GrayText;
        System.Drawing.Color accentFill = theme.SelectionBack, accentText = theme.SelectionText;
        // Only the selected/on state is filled: the play button fills while it shows Pause, a speed
        // choice fills only when it matches the factor playback uses, and Advanced fills while open.
        bool filled = Selected;
        System.Drawing.Color back, fore, outline;
        if (!Enabled)
        {
            back = Kind == DqixModelButtonKind.Quiet ? window : surface;
            fore = muted;
            outline = Kind == DqixModelButtonKind.Quiet ? window : border;
        }
        else if (filled)
        {
            back = accentFill; fore = accentText; outline = theme.Accent;
        }
        else if (Kind == DqixModelButtonKind.Quiet)
        {
            back = window; fore = muted; outline = window;
        }
        else
        {
            back = surface; fore = text; outline = border;
        }
        if (Enabled && hovered)
        {
            if (filled) back = dark ? System.Drawing.Color.FromArgb(78, 114, 164) : System.Drawing.SystemColors.Highlight;
            else if (Kind == DqixModelButtonKind.Quiet) { back = hover; fore = text; }
            else back = hover;
        }
        if (Enabled && pressed) back = pressedColor;
        Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var brush = new SolidBrush(back)) g.FillRectangle(brush, 0, 0, Width, Height);
        if (outline != back) using (var pen = new System.Drawing.Pen(outline)) g.DrawRectangle(pen, box);
        Forms.TextRenderer.DrawText(g, Text, Font, box, fore,
            Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix | Forms.TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) Forms.ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(box, -2, -2), fore, back);
    }
}

// ---------------------------------------------------------------------------------------------
// GPU viewport bridge: existing verified DqixModelMesh -> rendering contract -> OpenGL backend.
// Selected only when DQIX_RENDER_BACKEND=opengl (RenderBackendSelector). Software stays the
// default. Any failure (no GL context, shader, upload, or a frame the GPU draws blank where the
// software path has a blank-model fallback) returns false and the caller renders that frame with
// the software path, so no model disappears and the viewer never crashes on a missing GL driver.
// GPU skeletal skinning uses the shared RenderSkeleton/RenderPose contract: vertex positions stay
// the raw bind positions and every frame uploads bone matrices to the backend.
// Material/pattern (BTA0/BTP0) animation is not run on the GPU viewport yet; those meshes stay on
// the software path, which owns the measured material-animation rules.
// ---------------------------------------------------------------------------------------------
public sealed class DqixGpuViewport : IDisposable
{
    Dqix.Rendering.OpenGL.OpenGLRenderBackend backend;
    int ownerThreadId;
    bool disposed;
    bool initTried, failed;
    string failureReason = "";
    string fallbackReason = "";
    DqixModelMesh sceneMesh;
    Dqix.Rendering.RenderScene scene;
    Dqix.Rendering.RenderCamera camera;
    Dqix.Rendering.RenderFrameOptions options;
    Dqix.Rendering.RenderPose pose;
    float[] poseFloats;
    System.Numerics.Matrix4x4[] poseMatrices;
    int jointCount;
    bool sceneSkinned, sceneRestDraw;
    long restDrawFingerprint;
    bool lastFrameBlank;
    bool materialAnimated;
    bool lastUsedIgnoreAlphaFallback, lastUsedNativeOpacityFallback, lastUsedTwoSidedFallback, lastUsedTurnedYawFallback;
    int lastRenderAttempts;
    public double LastContextCreateMilliseconds { get; private set; }
    public double LastShaderCompileLinkMilliseconds { get; private set; }
    public double LastSceneBuildMilliseconds { get; private set; }
    public double LastSceneUpdateMilliseconds { get; private set; }
    public double LastTextureUploadMilliseconds { get; private set; }
    public double LastGeometryUploadMilliseconds { get; private set; }
    public double LastFrameSetupMilliseconds { get; private set; }
    public double LastDrawMilliseconds { get; private set; }
    public double LastReadbackMilliseconds { get; private set; }
    public double LastReadbackCopyMilliseconds { get; private set; }
    public double LastGpuPixelCopyMilliseconds { get; private set; }
    readonly System.Collections.Generic.Dictionary<DqixModelTexture, byte[]> rgbaCache = new System.Collections.Generic.Dictionary<DqixModelTexture, byte[]>();
    readonly System.Collections.Generic.Dictionary<string, int> textureByKey = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);
    readonly System.Collections.Generic.List<DqixModelPart> partSources = new System.Collections.Generic.List<DqixModelPart>();
    readonly System.Collections.Generic.List<BuildPart> partInfos = new System.Collections.Generic.List<BuildPart>();
    readonly System.Collections.Generic.List<BuildPart> materialSources = new System.Collections.Generic.List<BuildPart>();
    // Software rest fallback shows the first clip pose while clipIndex stays -1; the GPU renders
    // that pose through the skeletal skinning path so it matches DqixModelSkin.Pose.
    public double RestFallbackClipTime = double.NaN;
    bool gridFloorEnabled;
    System.Numerics.Vector3 gridFloorPoint;
    System.Numerics.Vector3 gridFloorUp = System.Numerics.Vector3.UnitY;
    float gridLineScale = 1f;
    public void SetGridFloor(bool enabled, System.Numerics.Vector3 point, System.Numerics.Vector3 up, double lineScale)
    {
        gridFloorEnabled = enabled;
        gridFloorPoint = point;
        gridFloorUp = System.Numerics.Vector3.Normalize(up);
        gridLineScale = (float)Math.Max(0.001, lineScale);
    }
    public bool LastFrameBlank { get { return lastFrameBlank; } }
    public bool LastUsedIgnoreAlphaFallback { get { return lastUsedIgnoreAlphaFallback; } }
    public bool LastUsedNativeOpacityFallback { get { return lastUsedNativeOpacityFallback; } }
    public bool LastUsedTwoSidedFallback { get { return lastUsedTwoSidedFallback; } }
    public bool LastUsedTurnedYawFallback { get { return lastUsedTurnedYawFallback; } }
    public int LastRenderAttempts { get { return lastRenderAttempts; } }

    internal bool IsCurrentThreadOwner
    {
        get
        {
            int owner = Volatile.Read(ref ownerThreadId);
            return owner == 0 || owner == Thread.CurrentThread.ManagedThreadId;
        }
    }

    void VerifyOwnerThread()
    {
        int current = Thread.CurrentThread.ManagedThreadId;
        int owner = Interlocked.CompareExchange(ref ownerThreadId, current, 0);
        if (owner == 0) owner = current;
        if (owner != current)
            throw new InvalidOperationException("GPU model viewport must be rendered and disposed on the thread that owns its WGL context.");
    }

    public string Status
    {
        get
        {
            if (failed) return "software (fallback: " + failureReason + ")";
            if (backend == null) return "opengl (not initialized)";
            if (!String.IsNullOrEmpty(fallbackReason)) return "opengl: " + backend.DescribeDevice() + " (software fallback: " + fallbackReason + ")";
            if (materialAnimated) return "opengl: " + backend.DescribeDevice() + " (CPU material evaluation + incremental scene update; skeletal skinning on GPU)";
            return "opengl: " + backend.DescribeDevice();
        }
    }
    public string FailureReason { get { return failureReason; } }
    public string FallbackReason { get { return fallbackReason; } }
    public bool Failed { get { return failed; } }

    bool EnsureBackend()
    {
        if (backend != null) return true;
        if (initTried) return false;
        initTried = true;
        try
        {
            var created = new Dqix.Rendering.OpenGL.OpenGLRenderBackend();
            created.Initialize();
            backend = created;
            LastContextCreateMilliseconds = created.LastContextCreateMilliseconds;
            LastShaderCompileLinkMilliseconds = created.LastShaderCompileLinkMilliseconds;
            camera = new Dqix.Rendering.RenderCamera();
            options = new Dqix.Rendering.RenderFrameOptions();
            pose = new Dqix.Rendering.RenderPose();
            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            failed = true;
            try { if (backend != null) backend.Dispose(); } catch (Exception) { }
            backend = null;
            return false;
        }
    }

    static System.Numerics.Matrix4x4 ToMatrix4(Matrix3D m)
    {
        System.Numerics.Matrix4x4 r = System.Numerics.Matrix4x4.Identity;
        r.M11 = (float)m.M11; r.M12 = (float)m.M12; r.M13 = (float)m.M13; r.M14 = 0f;
        r.M21 = (float)m.M21; r.M22 = (float)m.M22; r.M23 = (float)m.M23; r.M24 = 0f;
        r.M31 = (float)m.M31; r.M32 = (float)m.M32; r.M33 = (float)m.M33; r.M34 = 0f;
        r.M41 = (float)m.OffsetX; r.M42 = (float)m.OffsetY; r.M43 = (float)m.OffsetZ; r.M44 = 1f;
        return r;
    }

    static System.Numerics.Vector3 ToVector3(Point3D p) { return new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z); }
    static System.Numerics.Vector3 ToVector3(Vector3D v) { return new System.Numerics.Vector3((float)v.X, (float)v.Y, (float)v.Z); }
    static System.Numerics.Vector3 ToVector3(System.Numerics.Vector3 v) { return v; }
    static System.Numerics.Matrix4x4 ToMatrix4(System.Numerics.Matrix4x4 m) { return m; }

    sealed class BuildPart
    {
        public DqixModelPart Part;
        public List<System.Numerics.Vector3> SourcePositions;
        public List<System.Numerics.Vector3> SourceNormals;
        public List<System.Numerics.Vector2> SourceUV;
        public List<int> SourceIndices;
        public DqixModelTexture Texture;
        public bool Flat, Missing, AnyAlpha, PartialAlpha, ZeroAlpha, Evidence;
        public float R, G, B;
        public string TextureKey = "";
        public int TextureId = -1;
    }

    public bool TryRender(DqixModelMesh mesh, int clipIndex, double clipTime, bool smooth, DqixModelCamera view,
        DqixModelRasterOptions raster, Func<DqixModelPart, DqixModelTexture> resolve, DqixModelFrame target, out int triangles)
    {
        VerifyOwnerThread();
        if (disposed) throw new ObjectDisposedException("DqixGpuViewport");
        try { return TryRenderCore(mesh, clipIndex, clipTime, smooth, view, raster, resolve, target, false, out triangles); }
        finally { if (backend != null) backend.ReleaseCurrent(); }
    }

    public bool TryRenderStaticParts(DqixModelMesh mesh, DqixModelCamera view, DqixModelRasterOptions raster,
        Func<DqixModelPart, DqixModelTexture> resolve, DqixModelFrame target, out int triangles)
    {
        VerifyOwnerThread();
        if (disposed) throw new ObjectDisposedException("DqixGpuViewport");
        try { return TryRenderCore(mesh, -1, 0.0, false, view, raster, resolve, target, true, out triangles); }
        finally { if (backend != null) try { backend.ReleaseCurrent(); } catch (Exception) { } }
    }

    bool TryRenderCore(DqixModelMesh mesh, int clipIndex, double clipTime, bool smooth, DqixModelCamera view,
        DqixModelRasterOptions raster, Func<DqixModelPart, DqixModelTexture> resolve, DqixModelFrame target,
        bool forceSceneUpdate, out int triangles)
    {
        triangles = 0;
        if (mesh == null || mesh.Parts == null || mesh.Parts.Count == 0 || target == null) return false;
        LastContextCreateMilliseconds = 0.0;
        LastShaderCompileLinkMilliseconds = 0.0;
        LastSceneBuildMilliseconds = 0.0;
        LastSceneUpdateMilliseconds = 0.0;
        LastTextureUploadMilliseconds = 0.0;
        LastGeometryUploadMilliseconds = 0.0;
        LastFrameSetupMilliseconds = 0.0;
        LastDrawMilliseconds = 0.0;
        LastReadbackMilliseconds = 0.0;
        LastReadbackCopyMilliseconds = 0.0;
        LastGpuPixelCopyMilliseconds = 0.0;
        fallbackReason = "";
        if (!EnsureBackend()) return false;
        bool staticPartsOnly = forceSceneUpdate;
        if (staticPartsOnly && (scene == null || !ReferenceEquals(sceneMesh, mesh) || StaticSceneMatches(mesh, resolve)))
            forceSceneUpdate = false;
        // Meshes with BTA0/BMA0/BTP0 tracks: the preview has already evaluated this frame's
        // material/UV/pattern state (DqixModelSkin.ApplyMaterialAnimation) before calling the
        // renderer. The bridge updates only the changed material, UV and texture state in place
        // (IRenderSceneUpdateBackend); geometry buffers and unchanged textures stay on the GPU.
        // Skeletal skinning stays on the GPU. This is CPU material evaluation, not GPU material animation.
        materialAnimated = forceSceneUpdate || (mesh.MaterialTracks != null && mesh.MaterialTracks.Count > 0) || (mesh.PatternClips != null && mesh.PatternClips.Count > 0);
        // Rest view with no clip and no first-clip fallback yet: software draws mesh.Parts raw
        // part.Positions (which can be a collapsed rest shape that only shows pixels after the
        // preview applies the first-clip pose). Skin using the bind pose here made the collapsed
        // rest shape look visible on GPU, so ApplyBlankRestFallbacks never ran. Build a
        // non-skinned rest scene from the same raw positions instead; active clips and the
        // first-clip fallback still use the skinned GPU scene.
        // Static map parts are non-skinned and frame 0 is the fixed evaluated state. They use
        // the resident static scene path and must not hash every rest position on every redraw.
        bool restDraw = !staticPartsOnly && clipIndex < 0 && double.IsNaN(RestFallbackClipTime);
        if (!EnsureScene(mesh, resolve, restDraw)) return false;
        if (materialAnimated)
        {
            Stopwatch sceneUpdateWatch = Stopwatch.StartNew();
            if (UpdateAnimatedScene(mesh, resolve))
            {
                try { backend.UpdateScene(scene); }
                catch (Exception ex)
                {
                    failureReason = ex.Message; failed = true; sceneMesh = null; scene = null;
                    try { backend.Dispose(); } catch (Exception) { }
                    backend = null;
                    return false;
                }
            }
            else
            {
                // Structure changed (part/vertex/index counts): rebuild and upload once.
                sceneMesh = null; scene = null;
                if (!EnsureScene(mesh, resolve, restDraw)) return false;
            }
            sceneUpdateWatch.Stop();
            LastSceneUpdateMilliseconds = sceneUpdateWatch.Elapsed.TotalMilliseconds;
        }
        else LastSceneUpdateMilliseconds = 0.0;

        float aspect = target.Height > 0 ? target.Width / (float)target.Height : 4f / 3f;
        camera.Position = new System.Numerics.Vector3((float)view.Position.X, (float)view.Position.Y, (float)view.Position.Z);
        camera.Target = new System.Numerics.Vector3((float)view.Center.X, (float)view.Center.Y, (float)view.Center.Z);
        camera.Up = System.Numerics.Vector3.UnitY;
        camera.FieldOfViewYDegrees = (float)view.FieldOfView;
        camera.Near = (float)Math.Max(1e-5, view.Near);
        camera.Far = (float)Math.Max(view.Near + 1e-4, view.Far);
        camera.Aspect = aspect;
        camera.ProjectionMode = raster.ProjectionMode;
        camera.OrthographicSize = raster.OrthographicSize;

        Dqix.Rendering.RenderPose framePose = null;
        if (sceneSkinned && jointCount > 0)
        {
            if (poseMatrices == null || poseMatrices.Length != jointCount)
            {
                poseMatrices = new System.Numerics.Matrix4x4[jointCount];
                poseFloats = new float[jointCount * 16];
            }
            int poseClip = clipIndex;
            double poseTime = clipTime;
            if (poseClip < 0 && !double.IsNaN(RestFallbackClipTime) && mesh.Clips != null && mesh.Clips.Count > 0)
            {
                poseClip = 0;
                poseTime = RestFallbackClipTime;
            }
            if (poseClip >= 0 && mesh.Clips != null && poseClip < mesh.Clips.Count
                && DqixModelSkin.SkinMatricesToFloats(mesh, poseClip, poseTime, smooth, poseFloats))
            {
                for (int j = 0; j < jointCount; j++)
                {
                    int o = j * 16;
                    System.Numerics.Matrix4x4 m = new System.Numerics.Matrix4x4();
                    m.M11 = poseFloats[o]; m.M12 = poseFloats[o + 1]; m.M13 = poseFloats[o + 2]; m.M14 = poseFloats[o + 3];
                    m.M21 = poseFloats[o + 4]; m.M22 = poseFloats[o + 5]; m.M23 = poseFloats[o + 6]; m.M24 = poseFloats[o + 7];
                    m.M31 = poseFloats[o + 8]; m.M32 = poseFloats[o + 9]; m.M33 = poseFloats[o + 10]; m.M34 = poseFloats[o + 11];
                    m.M41 = poseFloats[o + 12]; m.M42 = poseFloats[o + 13]; m.M43 = poseFloats[o + 14]; m.M44 = poseFloats[o + 15];
                    poseMatrices[j] = m;
                }
            }
            else
            {
                // Rest view (no clip selected): the software rest frame shows the bind pose in the
                // mesh instance world, which is the raw bind position with the instance matrix.
                System.Numerics.Matrix4x4 instance = ToMatrix4(mesh.InstanceWorld);
                for (int j = 0; j < jointCount; j++) poseMatrices[j] = instance;
            }
            pose.SkinMatrices = poseMatrices;
            framePose = pose;
        }

        options.Width = target.Width;
        options.Height = target.Height;
        options.ReadbackTargetBgra = target.Pixels;
        options.BackgroundR = (byte)raster.BackgroundR;
        options.BackgroundG = (byte)raster.BackgroundG;
        options.BackgroundB = (byte)raster.BackgroundB;
        options.DrawTextured = raster.DrawTextured;
        options.Lighting = raster.Lighting;
        options.LightDirection = new System.Numerics.Vector3((float)raster.LightDirection.X, (float)raster.LightDirection.Y, (float)raster.LightDirection.Z);
        options.Ambient = (float)raster.Ambient;
        options.FillDirection = new System.Numerics.Vector3((float)raster.FillDirection.X, (float)raster.FillDirection.Y, (float)raster.FillDirection.Z);
        options.Fill = (float)raster.Fill;
        options.HighlightPart = raster.HighlightPart;
        options.HighlightColor = new System.Numerics.Vector3(raster.HighlightR / 255f, raster.HighlightG / 255f, raster.HighlightB / 255f);
        options.Wireframe = raster.Wireframe;
        options.HonorDoubleSided = raster.HonorDoubleSided;
        options.AlphaBlending = true;
        // Match DqixModelRasterizer.RenderChain inside the backend. The preview keeps ownership of
        // the edge-on camera turn (ApplyBlankRestFallbacks changes yaw and calls back into the GPU),
        // so TurnedYawWhenBlank stays false here. Active clips keep the ignore-alpha suppression
        // from RenderCurrent: a part hidden by alpha 0 during playback stays hidden.
        bool activeClip = clipIndex >= 0 && mesh.Clips != null && clipIndex < mesh.Clips.Count;
        options.FallbackTwoSidedWhenBlank = raster.FallbackTwoSidedWhenBlank;
        options.FallbackIgnoreAlphaWhenBlank = raster.FallbackIgnoreAlphaWhenBlank && !activeClip;
        options.FallbackTurnedYawWhenBlank = false;
        options.TurnedYaw = raster.TurnedYaw;
        options.GridFloorEnabled = gridFloorEnabled;
        options.GridFloorPoint = gridFloorPoint;
        options.GridFloorUp = gridFloorUp;
        options.GridLineScale = gridLineScale;

        Dqix.Rendering.RenderFrameResult frame = backend.RenderFrame(camera, options, framePose);
        LastFrameSetupMilliseconds = frame.FrameSetupMilliseconds;
        LastDrawMilliseconds = frame.DrawMilliseconds;
        LastReadbackMilliseconds = frame.ReadbackMilliseconds;
        LastReadbackCopyMilliseconds = frame.ReadbackCopyMilliseconds;
        if (!ReferenceEquals(frame.PixelsBgra, target.Pixels)) return false;
        LastGpuPixelCopyMilliseconds = 0.0;
        lastFrameBlank = !frame.HasVisibleGeometry;
        lastUsedIgnoreAlphaFallback = frame.UsedIgnoreAlphaFallback;
        lastUsedNativeOpacityFallback = frame.UsedNativeOpacityDisabledFallback;
        lastUsedTwoSidedFallback = frame.UsedTwoSidedFallback;
        lastUsedTurnedYawFallback = frame.UsedTurnedYawFallback;
        lastRenderAttempts = frame.RenderAttempts;
        // A frame that is still blank after the GPU fallback chain is returned as a blank GPU
        // frame (not a software fallback): the preview's blank-rest logic then tries the first
        // clip pose or the turned camera and re-enters the GPU path with that state.
        target.HasVisibleGeometry = frame.HasVisibleGeometry;
        target.UsedTurnedYawFallback = false;
        triangles = frame.Triangles;
        return true;
    }

    long RestDrawFingerprint(DqixModelMesh mesh)
    {
        long hash = 1469598103934665603L;
        if (mesh != null && mesh.Parts != null)
        {
            for (int p = 0; p < mesh.Parts.Count; p++)
            {
                DqixModelPart part = mesh.Parts[p];
                if (part == null || part.Positions == null) continue;
                for (int i = 0; i < part.Positions.Count; i++)
                {
                    System.Numerics.Vector3 point = part.Positions[i];
                    hash ^= BitConverter.SingleToInt32Bits(point.X); hash *= 1099511628211L;
                    hash ^= BitConverter.SingleToInt32Bits(point.Y); hash *= 1099511628211L;
                    hash ^= BitConverter.SingleToInt32Bits(point.Z); hash *= 1099511628211L;
                }
            }
        }
        return hash;
    }

    bool EnsureScene(DqixModelMesh mesh, Func<DqixModelPart, DqixModelTexture> resolve, bool restDraw)
    {
        long fingerprint = restDraw ? RestDrawFingerprint(mesh) : 0L;
        if (backend.HasScene && ReferenceEquals(sceneMesh, mesh) && scene != null && sceneRestDraw == restDraw
            && (!restDraw || fingerprint == restDrawFingerprint)) return true;
        try
        {
            if (!ReferenceEquals(sceneMesh, mesh) || sceneRestDraw != restDraw) rgbaCache.Clear();
            Stopwatch sceneBuildWatch = Stopwatch.StartNew();
            scene = BuildScene(mesh, resolve, restDraw);
            sceneBuildWatch.Stop();
            LastSceneBuildMilliseconds = sceneBuildWatch.Elapsed.TotalMilliseconds;
            Dqix.Rendering.RenderUploadStats upload = backend.UploadScene(scene);
            LastTextureUploadMilliseconds = upload.TextureUploadMilliseconds;
            LastGeometryUploadMilliseconds = upload.GeometryUploadMilliseconds;
            sceneMesh = mesh;
            sceneRestDraw = restDraw;
            restDrawFingerprint = fingerprint;
            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            failed = true;
            sceneMesh = null;
            scene = null;
            try { backend.Dispose(); } catch (Exception) { }
            backend = null;
            return false;
        }
    }

    static string TextureKeyForPart(DqixModelPart part)
    {
        return (part.TexturePath ?? "") + "|" + (part.TextureRepeatS ? "s1" : "s0") + (part.TextureRepeatT ? "t1" : "t0")
            + (part.TextureMirrorS ? "ms1" : "ms0") + (part.TextureMirrorT ? "mt1" : "mt0");
    }

    // Mirrors DqixModelRasterizer.RenderCore alpha classification (not the export-only Classify),
    // so the GPU preview frame matches the software preview frame.
    static void ClassifyPreview(BuildPart info, DqixModelPart part,
        out Dqix.Rendering.RenderAlphaMode alphaMode, out int intrinsicMode, out bool applyNativeOpacity, out int nativeAlpha,
        out string disposition, out float r, out float g, out float b, out float a)
    {
        int na = Math.Max(0, Math.Min(31, part.NativeAlpha));
        bool drawable = !info.Missing && (info.Flat || info.Texture != null);
        bool nativeOpacity = drawable && na >= 1 && na <= 30 && info.Evidence;
        int mode;
        if (info.Missing) mode = 0;
        else if (drawable && na == 0) mode = 3;
        else mode = (part.HasAlpha || nativeOpacity) ? 2 : 0;
        alphaMode = (Dqix.Rendering.RenderAlphaMode)mode;
        intrinsicMode = (info.Missing ? false : part.HasAlpha) ? 2 : 0;
        applyNativeOpacity = nativeOpacity;
        nativeAlpha = na;
        if (info.Missing) { r = 1f; g = 0f; b = 1f; a = 1f; disposition = "missing-texture"; }
        else if (info.Flat) { r = info.R; g = info.G; b = info.B; a = mode == 3 ? 0f : (nativeOpacity ? na / 31f : 1f); disposition = "flat-color"; }
        else { r = 1f; g = 1f; b = 1f; a = mode == 3 ? 0f : (nativeOpacity ? na / 31f : 1f); disposition = "textured"; }
    }

    int ResolveTextureId(DqixModelPart part, DqixModelTexture tex, List<Dqix.Rendering.RenderTexture> textures)
    {
        string key = TextureKeyForPart(part);
        int textureId;
        if (textureByKey.TryGetValue(key, out textureId)) return textureId;
        byte[] rgba;
        if (!rgbaCache.TryGetValue(tex, out rgba) || rgba == null || rgba.Length != tex.Width * tex.Height * 4)
        {
            byte[] bgra = tex.Pixels;
            int bytes = tex.Width * tex.Height * 4;
            rgba = new byte[bytes];
            for (int i = 0; i < bytes; i += 4)
            {
                rgba[i] = bgra[i + 2]; rgba[i + 1] = bgra[i + 1]; rgba[i + 2] = bgra[i]; rgba[i + 3] = bgra[i + 3];
            }
            rgbaCache[tex] = rgba;
        }
        var rt = new Dqix.Rendering.RenderTexture();
        rt.Name = System.IO.Path.GetFileName(part.TexturePath ?? "");
        rt.Width = tex.Width; rt.Height = tex.Height; rt.PixelsRgba = rgba;
        rt.RepeatS = part.TextureRepeatS; rt.RepeatT = part.TextureRepeatT;
        rt.MirrorS = part.TextureMirrorS; rt.MirrorT = part.TextureMirrorT;
        rt.Sha256 = part.TextureSHA256 ?? "";
        rt.Format = part.NativeTextureFormat;
        rt.Parameters = part.NativeTextureRawParameters;
        rt.OriginalWidth = part.NativeTextureOriginalWidth;
        rt.OriginalHeight = part.NativeTextureOriginalHeight;
        rt.PaletteIndex = part.NativeTexturePaletteIndex;
        rt.PaletteCount = part.NativeTexturePaletteCount;
        rt.Bank = part.NativeTextureBank ?? "";
        rt.Provenance = part.NativeTextureProvenance ?? "";
        textureId = textures.Count;
        textures.Add(rt);
        textureByKey[key] = textureId;
        return textureId;
    }

    Dqix.Rendering.RenderScene BuildScene(DqixModelMesh mesh, Func<DqixModelPart, DqixModelTexture> resolve, bool restDraw)
    {
        var result = new Dqix.Rendering.RenderScene();
        result.Name = mesh.ModelName ?? "";
        System.Numerics.Vector3 boundsCenter; double boundsRadius;
        DqixModelCameraBounds.Fit(mesh, out boundsCenter, out boundsRadius);
        result.BoundsCenter = ToVector3(boundsCenter);
        result.BoundsRadius = (float)boundsRadius;
        // Optional native scene data (Agent 1 contract gaps); defaults mean not provided.
        result.DeclaredBounds = mesh.NativeBounds ?? new float[0];
        result.UpScale = mesh.NativeUpScale;
        result.NativeVersion = mesh.NativeVersion;
        result.NativeVertexCount = mesh.NativeVertexCount;
        result.NativePolygonCount = mesh.NativePolygonCount;
        result.NativeQuadCount = mesh.NativeQuadCount;
        result.HasEmbeddedTextures = mesh.NativeHasEmbeddedTextures;
        result.SiblingTexture = mesh.NativeSiblingTexture ?? "";
        result.PaletteNames = mesh.NativePaletteNames ?? new string[0];
        result.Palettes = mesh.NativePalettes ?? new int[0][];
        result.TexelBlock = mesh.NativeTexelBlock;
        result.PaletteBound = mesh.NativePaletteBound;
        result.PaletteConflict = mesh.NativePaletteConflict;
        result.Provenance = mesh.NativeProvenance ?? "";
        var materials = new System.Collections.Generic.List<Dqix.Rendering.RenderMaterial>();
        var materialByKey = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);
        var textures = new System.Collections.Generic.List<Dqix.Rendering.RenderTexture>();
        textureByKey.Clear(); partSources.Clear(); partInfos.Clear(); materialSources.Clear();
        var parts = new System.Collections.Generic.List<BuildPart>();
        for (int pi = 0; pi < mesh.Parts.Count; pi++)
        {
            DqixModelPart part = mesh.Parts[pi];
            if (part == null || part.Positions == null || part.Indices == null || part.Indices.Count < 3) continue;
            var info = new BuildPart();
            info.Part = part;
            info.SourcePositions = part.Positions;
            info.SourceNormals = part.Normals;
            info.SourceUV = part.UV;
            info.SourceIndices = part.Indices;
            if (part.HasFlatColor)
            {
                info.Flat = true;
                info.R = part.FlatR / 255f; info.G = part.FlatG / 255f; info.B = part.FlatB / 255f;
            }
            else
            {
                DqixModelTexture tex = null;
                if (!String.IsNullOrEmpty(part.TexturePath) && resolve != null)
                {
                    try { tex = resolve(part); } catch (Exception) { tex = null; }
                }
                if (tex != null && tex.Width > 0 && tex.Height > 0 && tex.Pixels != null && tex.Pixels.Length >= tex.Width * tex.Height * 4)
                {
                    info.Texture = tex;
                    bool any, partial, zero;
                    DqixExportMaterialAlpha.TextureStats(tex.Pixels, out any, out partial, out zero);
                    info.AnyAlpha = any; info.PartialAlpha = partial; info.ZeroAlpha = zero;
                    info.Evidence = part.HasAlpha || tex.HasAlphaEvidence;
                }
                else info.Missing = true;
            }
            parts.Add(info);
        }
        bool skinned = !restDraw && mesh.Clips != null && mesh.Clips.Count > 0 ? DqixModelSkin.Supported(mesh) : false;
        bool skinUsable = skinned && mesh.JointParent != null && mesh.JointParent.Length > 0 && mesh.BindPositions != null
            && mesh.InfluenceCount != null && mesh.InfluenceJoint != null && mesh.InfluenceWeight != null;
        // Only enable GPU skinning when every drawable part carries the full shared bind vertex set.
        if (skinUsable)
        {
            for (int pi = 0; pi < parts.Count; pi++)
            {
                DqixModelPart p = parts[pi].Part;
                if (p.Positions.Count != mesh.BindPositions.Length || p.Normals != null && p.Normals.Count != 0 && p.Normals.Count != mesh.BindPositions.Length) { skinUsable = false; break; }
            }
        }
        jointCount = skinUsable ? mesh.JointParent.Length : 0;
        sceneSkinned = skinUsable;

        for (int pi = 0; pi < parts.Count; pi++)
        {
            BuildPart info = parts[pi];
            DqixModelPart part = info.Part;
            Dqix.Rendering.RenderAlphaMode alphaMode;
            int alphaModeInt = 0, intrinsicMode;
            bool applyNativeOpacity;
            int nativeAlpha;
            string disposition;
            float r, g, b, a;
            ClassifyPreview(info, part, out alphaMode, out intrinsicMode, out applyNativeOpacity, out nativeAlpha, out disposition, out r, out g, out b, out a);
            alphaModeInt = (int)alphaMode;
            int textureId = -1;
            info.TextureKey = TextureKeyForPart(part);
            if (!info.Missing && !info.Flat)
            {
                textureId = ResolveTextureId(part, info.Texture, textures);
                info.TextureId = textureId;
            }
            string materialKey = (part.MaterialName ?? "") + "|" + textureId.ToString() + "|" + r.ToString("R") + "," + g.ToString("R") + "," + b.ToString("R") + "," + a.ToString("R")
                + "|" + alphaModeInt.ToString() + "|" + (part.DoubleSided ? "ds" : "ss") +
                "|" + (part.ApplyMaterial ? "am1" : "am0") + "," + part.MaterialR + "," + part.MaterialG + "," + part.MaterialB +
                "|" + (part.ApplyAmbient ? "aa1" : "aa0") + "," + part.AmbientR + "," + part.AmbientG + "," + part.AmbientB +
                "," + part.EmissionR + "," + part.EmissionG + "," + part.EmissionB +
                "," + part.SpecularR + "," + part.SpecularG + "," + part.SpecularB +
                "|" + nativeAlpha + "|" + (applyNativeOpacity ? "no1" : "no0") + "|" + intrinsicMode.ToString() +
                "|" + part.NativeDiffuseAmbient + "," + part.NativeSpecularEmission + "," + part.NativePolygonAttr +
                "," + part.NativeTextureParameters + "," + part.NativeTextureMask + "|" + (part.NativePaletteName ?? "") + "," + part.NativePaletteBase;
            int materialIndex;
            if (!materialByKey.TryGetValue(materialKey, out materialIndex))
            {
                var material = new Dqix.Rendering.RenderMaterial();
                material.Name = part.MaterialName ?? ("material-" + materials.Count.ToString());
                material.SourceMaterialName = part.MaterialName ?? "";
                material.Texture = textureId;
                material.DiffuseColor = new System.Numerics.Vector4(r, g, b, a);
                material.AlphaMode = alphaMode;
                material.AlphaCutoff = 0.5f;
                material.Disposition = disposition;
                material.DoubleSided = part.DoubleSided;
                material.ApplyMaterial = part.ApplyMaterial;
                material.MaterialR = part.MaterialR; material.MaterialG = part.MaterialG; material.MaterialB = part.MaterialB;
                material.ApplyAmbient = part.ApplyAmbient;
                material.AmbientR = part.AmbientR; material.AmbientG = part.AmbientG; material.AmbientB = part.AmbientB;
                material.EmissionR = part.EmissionR; material.EmissionG = part.EmissionG; material.EmissionB = part.EmissionB;
                material.SpecularR = part.SpecularR; material.SpecularG = part.SpecularG; material.SpecularB = part.SpecularB;
                material.NativeAlpha = nativeAlpha; material.ApplyNativeOpacity = applyNativeOpacity;
                material.IntrinsicAlphaMode = (Dqix.Rendering.RenderAlphaMode)intrinsicMode;
                material.DiffuseAmbient = part.NativeDiffuseAmbient; material.SpecularEmission = part.NativeSpecularEmission;
                material.PolygonAttr = part.NativePolygonAttr; material.TextureParameters = part.NativeTextureParameters;
                material.TextureMask = part.NativeTextureMask;
                material.PaletteName = part.NativePaletteName ?? ""; material.PaletteBase = part.NativePaletteBase;
                materialIndex = materials.Count;
                materials.Add(material);
                materialSources.Add(info);
                materialByKey[materialKey] = materialIndex;
            }

            int vertexCount = part.Positions.Count;
            bool hasUv = part.UV != null && part.UV.Count == vertexCount;
            bool hasNormals = part.Normals != null && part.Normals.Count == vertexCount;
            var rp = new Dqix.Rendering.RenderPart();
            rp.Name = (part.MaterialName ?? "part") + "#" + pi.ToString();
            rp.ModelName = part.ModelName ?? "";
            rp.Material = materialIndex;
            rp.DoubleSided = part.DoubleSided;
            rp.Visible = !part.HiddenByNodeVisibility;
            rp.NativeOpacity = Math.Max(0, Math.Min(31, part.NativeAlpha)) / 31f;
            rp.NativeDrawOrdinal = part.NativeDrawOrdinal;
            rp.NativeShapeIndex = part.NativeShapeIndex;
            rp.NativeNodeIndex = part.NativeNodeIndex;
            rp.NativeMaterialIndex = part.NativeMaterialIndex;
            rp.NativeDrawOrdinals = part.NativeDrawOrdinals ?? new int[0];
            rp.NativeShapeIndices = part.NativeShapeIndices ?? new int[0];
            rp.NativeNodeIndices = part.NativeNodeIndices ?? new int[0];
            rp.Vertices = new Dqix.Rendering.RenderVertex[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                Dqix.Rendering.RenderVertex v = new Dqix.Rendering.RenderVertex();
                if (skinUsable) v.Position = ToVector3(mesh.BindPositions[i]);
                else v.Position = ToVector3(part.Positions[i]);
                if (hasNormals) v.Normal = ToVector3(part.Normals[i]);
                if (hasUv) v.Uv = part.UV[i];
                v.Color = new System.Numerics.Vector4(1f, 1f, 1f, 1f);
                rp.Vertices[i] = v;
            }
            if (skinUsable)
            {
                // Carry all five loader influences (already normalized), matching software Pose().
                int[] joints = new int[vertexCount * 5];
                float[] weights = new float[vertexCount * 5];
                for (int i = 0; i < vertexCount; i++)
                {
                    int influences = Math.Min(5, mesh.InfluenceCount[i]);
                    int offset = i * 5;
                    for (int k = 0; k < 5; k++)
                    {
                        if (k < influences)
                        {
                            int joint = mesh.InfluenceJoint[offset + k];
                            double w = mesh.InfluenceWeight[offset + k];
                            joints[i * 5 + k] = (joint >= 0 && joint < jointCount && w > 0) ? joint : 0;
                            weights[i * 5 + k] = (joint >= 0 && joint < jointCount && w > 0) ? (float)w : 0f;
                        }
                        else { joints[i * 5 + k] = 0; weights[i * 5 + k] = 0f; }
                    }
                }
                rp.SkinJointIndices = joints;
                rp.SkinWeights = weights;
            }
            int used = 0;
            int[] indices = new int[part.Indices.Count];
            for (int i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                int ia = part.Indices[i], ib = part.Indices[i + 1], ic = part.Indices[i + 2];
                if (ia < 0 || ib < 0 || ic < 0 || ia >= vertexCount || ib >= vertexCount || ic >= vertexCount) continue;
                indices[used++] = ia; indices[used++] = ib; indices[used++] = ic;
            }
            if (used == 0) continue;
            if (used != indices.Length) Array.Resize(ref indices, used);
            rp.Indices = indices;
            result.Parts.Add(rp);
            partSources.Add(part);
            partInfos.Add(info);
        }
        result.Materials = materials;
        result.Textures = textures;
        if (skinUsable)
        {
            var skeleton = new Dqix.Rendering.RenderSkeleton();
            int joints = jointCount;
            skeleton.JointNames = new string[joints];
            for (int j = 0; j < joints; j++) skeleton.JointNames[j] = (mesh.JointNames != null && j < mesh.JointNames.Count) ? (mesh.JointNames[j] ?? "") : "";
            skeleton.Parent = new int[joints];
            skeleton.InverseBind = new System.Numerics.Matrix4x4[joints];
            skeleton.RestLocal = new System.Numerics.Matrix4x4[joints];
            for (int j = 0; j < joints; j++)
            {
                skeleton.Parent[j] = mesh.JointParent[j];
                skeleton.InverseBind[j] = ToMatrix4(mesh.JointInverseBind[j]);
                System.Numerics.Matrix4x4 local = mesh.JointRestLocal[j];
                if (mesh.JointParent[j] < 0 && mesh.JointStaticAbove != null && j < mesh.JointStaticAbove.Length) local = System.Numerics.Matrix4x4.Multiply(local, mesh.JointStaticAbove[j]);
                skeleton.RestLocal[j] = ToMatrix4(local);
            }
            result.Skeleton = skeleton;
        }
        if (mesh.Clips != null)
        {
            for (int i = 0; i < mesh.Clips.Count; i++)
            {
                var clip = new Dqix.Rendering.RenderAnimationClip();
                clip.Name = mesh.Clips[i].Name ?? "";
                clip.DurationSeconds = mesh.Clips[i].Duration;
                clip.Frames = DqixModelSkin.Frames(mesh.Clips[i]);
                clip.Kind = "skeletal";
                result.Animations.Add(clip);
            }
        }
        return result;
    }

    void RefreshPartTexture(BuildPart info, DqixModelPart part, Func<DqixModelPart, DqixModelTexture> resolve,
        List<Dqix.Rendering.RenderTexture> textures)
    {
        DqixModelTexture tex = null;
        if (!String.IsNullOrEmpty(part.TexturePath) && resolve != null)
        {
            try { tex = resolve(part); } catch (Exception) { tex = null; }
        }
        if (tex != null && tex.Width > 0 && tex.Height > 0 && tex.Pixels != null && tex.Pixels.Length >= tex.Width * tex.Height * 4)
        {
            if (!ReferenceEquals(tex, info.Texture))
            {
                bool any, partial, zero;
                DqixExportMaterialAlpha.TextureStats(tex.Pixels, out any, out partial, out zero);
                info.Texture = tex;
                info.AnyAlpha = any; info.PartialAlpha = partial; info.ZeroAlpha = zero;
            }
            info.Missing = false;
            info.Evidence = part.HasAlpha || tex.HasAlphaEvidence;
            string key = TextureKeyForPart(part);
            if (key != info.TextureKey || info.TextureId < 0 || info.TextureId >= textures.Count)
            {
                info.TextureKey = key;
                info.TextureId = ResolveTextureId(part, tex, textures);
            }
        }
        else
        {
            info.Missing = true; info.Texture = null; info.TextureId = -1; info.TextureKey = "";
        }
    }

    // In-place update of the evaluated material/UV/pattern state written by
    // DqixModelSkin.ApplyMaterialAnimation. Only changed UVs and materials reach the backend's
    // incremental update; static vertex/index buffers and unchanged textures are kept.
    bool UpdateAnimatedScene(DqixModelMesh mesh, Func<DqixModelPart, DqixModelTexture> resolve)
    {
        if (scene == null || !ReferenceEquals(sceneMesh, mesh)) return false;
        if (scene.Parts.Count != partSources.Count || scene.Materials.Count != materialSources.Count) return false;
        for (int i = 0; i < scene.Parts.Count; i++)
        {
            DqixModelPart part = partSources[i];
            BuildPart info = partInfos[i];
            Dqix.Rendering.RenderPart rp = scene.Parts[i];
            if (part == null || !mesh.Parts.Contains(part) || info == null || rp == null || rp.Vertices == null || part.Positions == null) return false;
            if (part.Positions.Count != rp.Vertices.Length) return false;
            if (!info.Flat) RefreshPartTexture(info, part, resolve, scene.Textures);
            rp.NativeOpacity = Math.Max(0, Math.Min(31, part.NativeAlpha)) / 31f;
            if (!sceneSkinned)
                for (int k = 0; k < rp.Vertices.Length; k++) rp.Vertices[k].Position = ToVector3(part.Positions[k]);
            if (part.UV != null && part.UV.Count == rp.Vertices.Length)
            {
                for (int k = 0; k < rp.Vertices.Length; k++)
                {
                    rp.Vertices[k].Uv = part.UV[k];
                }
            }
        }
        for (int mi = 0; mi < scene.Materials.Count; mi++)
        {
            BuildPart info = materialSources[mi];
            Dqix.Rendering.RenderMaterial m = scene.Materials[mi];
            if (info == null || info.Part == null || m == null) return false;
            DqixModelPart part = info.Part;
            Dqix.Rendering.RenderAlphaMode alphaMode;
            int intrinsicMode;
            bool applyNativeOpacity;
            int nativeAlpha;
            string disposition;
            float r, g, b, a;
            ClassifyPreview(info, part, out alphaMode, out intrinsicMode, out applyNativeOpacity, out nativeAlpha, out disposition, out r, out g, out b, out a);
            m.Texture = info.TextureId;
            m.DiffuseColor = new System.Numerics.Vector4(r, g, b, a);
            m.AlphaMode = alphaMode;
            m.Disposition = disposition;
            m.DoubleSided = part.DoubleSided;
            m.ApplyMaterial = part.ApplyMaterial;
            m.MaterialR = part.MaterialR; m.MaterialG = part.MaterialG; m.MaterialB = part.MaterialB;
            m.ApplyAmbient = part.ApplyAmbient;
            m.AmbientR = part.AmbientR; m.AmbientG = part.AmbientG; m.AmbientB = part.AmbientB;
            m.EmissionR = part.EmissionR; m.EmissionG = part.EmissionG; m.EmissionB = part.EmissionB;
            m.SpecularR = part.SpecularR; m.SpecularG = part.SpecularG; m.SpecularB = part.SpecularB;
            m.NativeAlpha = nativeAlpha; m.ApplyNativeOpacity = applyNativeOpacity;
            m.IntrinsicAlphaMode = (Dqix.Rendering.RenderAlphaMode)intrinsicMode;
            m.DiffuseAmbient = part.NativeDiffuseAmbient; m.SpecularEmission = part.NativeSpecularEmission;
            m.PolygonAttr = part.NativePolygonAttr; m.TextureParameters = part.NativeTextureParameters;
            m.TextureMask = part.NativeTextureMask;
            m.PaletteName = part.NativePaletteName ?? ""; m.PaletteBase = part.NativePaletteBase;
        }
        return true;
    }

    bool StaticSceneMatches(DqixModelMesh mesh, Func<DqixModelPart, DqixModelTexture> resolve)
    {
        // Map previews evaluate frame zero and keep their geometry collections resident. A new
        // geometry, UV or index collection means the source changed; scalar material/visibility
        // and texture-key checks below catch the state that map phase selection can change.
        // Avoid walking every vertex just to prove the unchanged static scene still matches.
        if (scene == null || !ReferenceEquals(sceneMesh, mesh) || mesh == null || mesh.Parts == null
            || mesh.Parts.Count != partSources.Count || scene.Parts.Count != partSources.Count || partInfos.Count != partSources.Count) return false;
        for (int i = 0; i < partSources.Count; i++)
        {
            DqixModelPart part = mesh.Parts[i];
            DqixModelPart uploaded = partSources[i];
            BuildPart info = partInfos[i];
            Dqix.Rendering.RenderPart rp = scene.Parts[i];
            if (part == null || !ReferenceEquals(part, uploaded) || info == null || rp == null || rp.Vertices == null || rp.Indices == null
                || part.Positions == null || part.Indices == null || !ReferenceEquals(part.Positions, info.SourcePositions)
                || !ReferenceEquals(part.Normals, info.SourceNormals) || !ReferenceEquals(part.UV, info.SourceUV)
                || !ReferenceEquals(part.Indices, info.SourceIndices) || part.Positions.Count != rp.Vertices.Length
                || part.Indices.Count != rp.Indices.Length || rp.Material < 0 || rp.Material >= scene.Materials.Count
                || info.Flat != part.HasFlatColor || (info.Flat && (info.R != part.FlatR / 255f || info.G != part.FlatG / 255f || info.B != part.FlatB / 255f))
                || !String.Equals(info.TextureKey, TextureKeyForPart(part), StringComparison.Ordinal)
                || rp.Visible != !part.HiddenByNodeVisibility || rp.DoubleSided != part.DoubleSided
                || Math.Abs(rp.NativeOpacity - Math.Max(0, Math.Min(31, part.NativeAlpha)) / 31f) > 1e-6f) return false;
            Dqix.Rendering.RenderMaterial material = scene.Materials[rp.Material];
            Dqix.Rendering.RenderAlphaMode alphaMode;
            int intrinsicMode, nativeAlpha;
            bool applyNativeOpacity;
            string disposition;
            float r, g, b, a;
            ClassifyPreview(info, part, out alphaMode, out intrinsicMode, out applyNativeOpacity, out nativeAlpha, out disposition, out r, out g, out b, out a);
            if (material.Texture != info.TextureId || material.AlphaMode != alphaMode || material.DoubleSided != part.DoubleSided
                || material.ApplyMaterial != part.ApplyMaterial || material.MaterialR != part.MaterialR || material.MaterialG != part.MaterialG || material.MaterialB != part.MaterialB
                || material.ApplyAmbient != part.ApplyAmbient || material.AmbientR != part.AmbientR || material.AmbientG != part.AmbientG || material.AmbientB != part.AmbientB
                || material.EmissionR != part.EmissionR || material.EmissionG != part.EmissionG || material.EmissionB != part.EmissionB
                || material.SpecularR != part.SpecularR || material.SpecularG != part.SpecularG || material.SpecularB != part.SpecularB
                || material.NativeAlpha != nativeAlpha || material.ApplyNativeOpacity != applyNativeOpacity
                || material.Disposition != disposition || material.DiffuseColor != new System.Numerics.Vector4(r, g, b, a)) return false;
        }
        return true;
    }

    public void Dispose()
    {
        if (disposed) return;
        VerifyOwnerThread();
        disposed = true;
        var current = backend;
        backend = null;
        if (current != null) current.Dispose();
        scene = null;
        sceneMesh = null;
        rgbaCache.Clear();
        textureByKey.Clear(); partSources.Clear(); partInfos.Clear(); materialSources.Clear();
        materialAnimated = false;
    }
}
