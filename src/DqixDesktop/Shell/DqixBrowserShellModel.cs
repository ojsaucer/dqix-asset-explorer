using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

// U1: Shared browsing shell model/adapter layer (testable, no WinForms).
// Integrator-owned wiring into DqixTextureViewer.cs is documented at the end
// of this file; this module only owns model/state logic.

public enum DqixBrowserShellMode
{
    Explore = 0,
    Research = 1
}

public enum DqixBrowserShellStatus
{
    Ready = 0,
    Loading = 1,
    Empty = 2,
    Error = 3,
    Unavailable = 4
}

// BrowserEntry model: stable identity + display/capability/unavailable/recipe/relationships.
public sealed class DqixBrowserEntry
{
    private string id = "";
    private string displayLabel = "";
    private DqixBrowserCapability capabilityFlags = DqixBrowserCapability.None;
    private string[] capabilities = new string[0];
    private string[] relationships = new string[0];

    public DqixBrowserEntry() { }

    public string Id { get { return id; } set { id = value ?? ""; } }
    public string StableId { get { return id; } set { id = value ?? ""; } }
    public string Identity { get { return id; } set { id = value ?? ""; } }

    public string DisplayLabel { get { return displayLabel; } set { displayLabel = value ?? ""; } }
    public string Label { get { return displayLabel; } set { displayLabel = value ?? ""; } }

    public DqixBrowserCapability CapabilityFlags
    {
        get { return capabilityFlags; }
        set { capabilityFlags = value; capabilities = CapabilityNames(value); }
    }
    public string[] Capabilities
    {
        get { return capabilities; }
        set { capabilities = (value == null) ? new string[0] : value; capabilityFlags = CapabilityFlagsFromNames(capabilities); }
    }
    public string[] CapabilityNamesList { get { return capabilities; } set { Capabilities = value; } }

    public string UnavailableReason { get; set; }
    // Object-typed for compatibility with legacy partial helper compilations;
    // the viewer stores a DqixAssetCapability instance here.
    public object AssetCapability { get; set; }
    public string PreviewRecipe { get; set; }
    public DqixBrowserItemState State { get; set; }
    public bool ExplicitlyUntextured { get; set; }

    public string[] Relationships
    {
        get { return relationships; }
        set { relationships = (value == null) ? new string[0] : value; }
    }
    public string[] RelationshipIds
    {
        get { return relationships; }
        set { relationships = (value == null) ? new string[0] : value; }
    }
    public string[] Edges
    {
        get { return relationships; }
        set { relationships = (value == null) ? new string[0] : value; }
    }

    public static string[] CapabilityNames(DqixBrowserCapability flags)
    {
        var names = new List<string>();
        foreach (DqixBrowserCapability value in Enum.GetValues(typeof(DqixBrowserCapability)))
        {
            if (value == DqixBrowserCapability.None) continue;
            if ((flags & value) == value) names.Add(value.ToString());
        }
        return names.ToArray();
    }

    public static DqixBrowserCapability CapabilityFlagsFromNames(IEnumerable names)
    {
        DqixBrowserCapability result = DqixBrowserCapability.None;
        if (names == null) return result;
        foreach (object item in names)
        {
            if (item == null) continue;
            string text = Convert.ToString(item);
            DqixBrowserCapability parsed;
            if (Enum.TryParse(text, true, out parsed)) result |= parsed;
        }
        return result;
    }

    public static DqixBrowserEntry FromDescriptor(DqixBrowserItemDescriptor descriptor)
    {
        var entry = new DqixBrowserEntry();
        if (descriptor == null) return entry;
        entry.Id = descriptor.Identity;
        entry.DisplayLabel = descriptor.Label;
        entry.CapabilityFlags = descriptor.Capabilities;
        entry.UnavailableReason = descriptor.UnavailableReason;
        entry.AssetCapability = descriptor.AssetCapability;
        entry.State = descriptor.State;
        entry.ExplicitlyUntextured = descriptor.ExplicitlyUntextured;
        return entry;
    }

    public DqixBrowserItemDescriptor ToDescriptor()
    {
        var descriptor = new DqixBrowserItemDescriptor();
        descriptor.Identity = id;
        descriptor.Label = displayLabel;
        descriptor.Capabilities = capabilityFlags;
        descriptor.UnavailableReason = UnavailableReason;
        descriptor.AssetCapability = AssetCapability;
        descriptor.State = State;
        descriptor.ExplicitlyUntextured = ExplicitlyUntextured;
        return descriptor;
    }
}

// Nested alias removed: DqixBrowserEntry is sealed; use DqixBrowserEntry directly.

public sealed class DqixBrowserShellLeftPane
{
    public List<string> AssetTypes = new List<string>();
    public List<string> Contexts = new List<string>();
    public List<string> Collections = new List<string>();
    public List<string> Queues = new List<string>();

    public string SelectedAssetType = "";
    public string SelectedContext = "";
    public string SelectedCollection = "";
    public string SelectedQueue = "";

    // Convenience aliases for entry lists.
    public List<DqixBrowserEntry> AssetTypeEntries = new List<DqixBrowserEntry>();
    public List<DqixBrowserEntry> ContextEntries = new List<DqixBrowserEntry>();
    public List<DqixBrowserEntry> CollectionEntries = new List<DqixBrowserEntry>();
    public List<DqixBrowserEntry> QueueEntries = new List<DqixBrowserEntry>();
}

public sealed class DqixBrowserShellCenterPane
{
    public List<DqixBrowserEntry> Results = new List<DqixBrowserEntry>();
    public DqixBrowserEntry Preview;
    public string PreviewIdentity = "";
    public string PreviewContext = "";
    public string SelectedIdentity = "";
    public string LoadedPreviewIdentity = "";
    public int Page;
    public int ScrollIndex = -1;

    public string PreviewContextIdentity
    {
        get { return string.IsNullOrEmpty(PreviewContext) ? PreviewIdentity : PreviewContext; }
        set { PreviewContext = value; PreviewIdentity = value; }
    }
}

public sealed class DqixBrowserShellRightPane
{
    public DqixBrowserEntry Identity;
    public List<string> Relationships = new List<string>();
    public List<string> CodeReferences = new List<string>();
    public List<string> CodeRefs
    {
        get { return CodeReferences; }
        set { CodeReferences = (value == null) ? new List<string>() : value; }
    }
    public List<string> Evidence = new List<string>();
    public List<string> Notes = new List<string>();
    public Dictionary<string, string> Technical = new Dictionary<string, string>(StringComparer.Ordinal);

    public DqixBrowserEntry IdentityEntry
    {
        get { return Identity; }
        set { Identity = value; }
    }
}

public sealed partial class DqixBrowserShellModel
{
    private DqixBrowserShellMode mode = DqixBrowserShellMode.Explore;
    private DqixBrowserShellStatus status = DqixBrowserShellStatus.Ready;
    private int generation;

    public DqixBrowserShellModel()
    {
        LeftPane = new DqixBrowserShellLeftPane();
        CenterPane = new DqixBrowserShellCenterPane();
        RightPane = new DqixBrowserShellRightPane();
    }

    public static DqixBrowserShellModel Create() { return new DqixBrowserShellModel(); }
    public static DqixBrowserShellModel New() { return new DqixBrowserShellModel(); }

    public DqixBrowserShellMode Mode
    {
        get { return mode; }
        set { mode = value; }
    }
    public DqixBrowserShellMode ShellMode
    {
        get { return mode; }
        set { mode = value; }
    }
    public bool IsExploreMode { get { return mode == DqixBrowserShellMode.Explore; } }
    public bool IsResearchMode { get { return mode == DqixBrowserShellMode.Research; } }
    public bool ResearchMode { get { return IsResearchMode; } set { Mode = value ? DqixBrowserShellMode.Research : DqixBrowserShellMode.Explore; } }
    public bool ExploreMode { get { return IsExploreMode; } set { Mode = value ? DqixBrowserShellMode.Explore : DqixBrowserShellMode.Research; } }

    public void SetMode(DqixBrowserShellMode newMode) { mode = newMode; }
    public void SetMode(string value)
    {
        if (string.IsNullOrEmpty(value)) return;
        DqixBrowserShellMode parsed;
        if (Enum.TryParse(value, true, out parsed)) mode = parsed;
    }
    public void ToggleMode()
    {
        mode = (mode == DqixBrowserShellMode.Explore) ? DqixBrowserShellMode.Research : DqixBrowserShellMode.Explore;
    }
    public void SwitchMode() { ToggleMode(); }
    public void SwitchMode(DqixBrowserShellMode newMode) { SetMode(newMode); }

    // Panes (and aliases).
    public DqixBrowserShellLeftPane LeftPane { get; private set; }
    public DqixBrowserShellLeftPane Left { get { return LeftPane; } }
    public DqixBrowserShellCenterPane CenterPane { get; private set; }
    public DqixBrowserShellCenterPane Center { get { return CenterPane; } }
    public DqixBrowserShellRightPane RightPane { get; private set; }
    public DqixBrowserShellRightPane Right { get { return RightPane; } }

    // Global shell state (preserved across mode switches by staying on this instance).
    private string query = "";
    public string Query { get { return query; } set { query = value ?? ""; } }
    public string SearchQuery { get { return query; } set { query = value ?? ""; } }
    public string Filter { get; set; }
    public string Sort { get; set; }
    public bool GridLayout { get; set; }

    public string SelectedIdentity
    {
        get { return CenterPane.SelectedIdentity; }
        set { CenterPane.SelectedIdentity = value ?? ""; }
    }
    public string LoadedPreviewIdentity
    {
        get { return CenterPane.LoadedPreviewIdentity; }
        set { CenterPane.LoadedPreviewIdentity = value ?? ""; }
    }
    public string PreviewContext
    {
        get { return CenterPane.PreviewContext; }
        set { CenterPane.PreviewContext = value ?? ""; CenterPane.PreviewIdentity = CenterPane.PreviewContext; }
    }

    // Loading/empty/error/unavailable.
    public DqixBrowserShellStatus Status
    {
        get { return status; }
        set { status = value; }
    }
    public DqixBrowserShellStatus State
    {
        get { return status; }
        set { status = value; }
    }
    public DqixBrowserShellStatus ViewState
    {
        get { return status; }
        set { status = value; }
    }
    public string LastError { get; set; }
    public bool IsLoading { get { return status == DqixBrowserShellStatus.Loading; } }
    public bool IsEmpty { get { return status == DqixBrowserShellStatus.Empty; } }
    public bool HasError { get { return status == DqixBrowserShellStatus.Error; } }
    public bool IsUnavailable { get { return status == DqixBrowserShellStatus.Unavailable; } }
    public bool IsReady { get { return status == DqixBrowserShellStatus.Ready; } }

    public void SetStatus(DqixBrowserShellStatus newStatus, string error)
    {
        status = newStatus;
        LastError = error;
    }
    public void SetLoading() { status = DqixBrowserShellStatus.Loading; }
    public void SetEmpty() { status = DqixBrowserShellStatus.Empty; }
    public void SetError(string error) { status = DqixBrowserShellStatus.Error; LastError = error; }
    public void SetUnavailable(string reason) { status = DqixBrowserShellStatus.Unavailable; LastError = reason; }
    public void SetReady() { status = DqixBrowserShellStatus.Ready; }

    // Generation guard for stale background results.
    public int Generation { get { return generation; } }
    public int CurrentGeneration { get { return generation; } }
    public int NextGeneration() { return ++generation; }
    public int BeginBackgroundOperation() { return NextGeneration(); }
    public int BeginBackgroundWork() { return NextGeneration(); }
    public bool IsStale(int candidate) { return candidate != generation; }
    public bool AcceptResult(int candidate) { return candidate == generation; }
    public bool IsCurrentGeneration(int candidate) { return candidate == generation; }
    public bool RejectStale(int candidate) { return candidate != generation; }

    // Preview pause.
    private bool previewsPaused;
    public bool PreviewsPaused { get { return previewsPaused; } }
    public void PauseInactivePreviews() { previewsPaused = true; }
    public void ResumePreviews() { previewsPaused = false; }
    public void PausePreviews() { PauseInactivePreviews(); }
    public void SetPreviewsActive(bool active)
    {
        if (active) ResumePreviews(); else PauseInactivePreviews();
    }

    // Progressive disclosure.
    public static readonly string[] TechnicalFields = new string[]
    {
        "Address", "Hash", "SourceSha", "NativeSha", "Provenance", "CodeReference",
        "SourcePin", "Uncertainty", "Relationships", "Evidence", "Notes",
        "UnavailableReason", "PreviewRecipe", "Identity", "Technical"
    };

    public bool ShowTechnicalFields { get { return mode == DqixBrowserShellMode.Research; } }
    public bool TechnicalFieldsVisible { get { return ShowTechnicalFields; } }

    public static bool IsTechnicalField(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string lower = name.Trim().ToLowerInvariant();
        foreach (string field in TechnicalFields)
        {
            if (string.Equals(field, name, StringComparison.OrdinalIgnoreCase)) return true;
            if (lower.Contains("address") || lower.Contains("hash") || lower.Contains("provenance") ||
                lower.Contains("sourcepin") || lower.Contains("uncertainty")) return true;
        }
        return false;
    }

    public bool IsFieldVisible(string name)
    {
        if (!IsTechnicalField(name)) return true;
        return ShowTechnicalFields;
    }

    public string[] VisibleFields(string[] allFields)
    {
        if (allFields == null) return new string[0];
        var visible = new List<string>();
        foreach (string field in allFields)
            if (IsFieldVisible(field)) visible.Add(field);
        return visible.ToArray();
    }

    public string[] HiddenFieldsInExplore(string[] allFields)
    {
        if (allFields == null) return new string[0];
        var hidden = new List<string>();
        foreach (string field in allFields)
            if (IsTechnicalField(field) && !ShowTechnicalFields) hidden.Add(field);
        return hidden.ToArray();
    }

    // Label truncation helper for high-DPI / long labels.
    public static string TruncateLabel(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (maxLength < 0) maxLength = 0;
        if (text.Length <= maxLength) return text;
        if (maxLength <= 3) return text.Substring(0, Math.Min(maxLength, text.Length));
        return text.Substring(0, maxLength - 3) + "...";
    }

    public static string Truncate(string text, int maxLength)
    {
        return TruncateLabel(text, maxLength);
    }

    public static string TruncateLabelForDisplay(string text, int maxLength)
    {
        return TruncateLabel(text, maxLength);
    }

    // State preservation helper: returns a shallow copy of scalar state.
    public DqixBrowserShellModel Clone()
    {
        var clone = new DqixBrowserShellModel();
        clone.mode = mode;
        clone.status = status;
        clone.generation = generation;
        clone.previewsPaused = previewsPaused;
        clone.query = query;
        clone.Filter = Filter;
        clone.Sort = Sort;
        clone.GridLayout = GridLayout;
        clone.LastError = LastError;
        clone.LeftPane = LeftPane;
        clone.CenterPane = CenterPane;
        clone.RightPane = RightPane;
        return clone;
    }

    public Dictionary<string, object> ToDictionary()
    {
        var d = new Dictionary<string, object>();
        d["Mode"] = mode.ToString();
        d["Status"] = status.ToString();
        d["Query"] = query;
        d["Filter"] = Filter;
        d["Sort"] = Sort;
        d["GridLayout"] = GridLayout;
        d["SelectedIdentity"] = SelectedIdentity;
        d["LoadedPreviewIdentity"] = LoadedPreviewIdentity;
        d["PreviewContext"] = PreviewContext;
        d["Generation"] = generation;
        d["PreviewsPaused"] = previewsPaused;
        return d;
    }
}

/*
Integration instructions for wiring into DqixTextureViewer.cs (integrator-owned):

1. Add a field to the viewer form:
       private DqixBrowserShellModel browserShell = DqixBrowserShellModel.Create();

2. On mode toggle (Explore/Research), call browserShell.SetMode(...) or browserShell.ToggleMode().
   Query, SelectedIdentity, LoadedPreviewIdentity and PreviewContext remain on the
   same model instance, so state is preserved automatically.

3. Populate browserShell.LeftPane.AssetTypes/Contexts/Collections/Queues from the
   existing library/adapters. Use DqixBrowserEntry.FromDescriptor(adapter.Describe(i))
   for each result row before assigning to browserShell.CenterPane.Results.

4. Keep search/filter/layout/export controls bound to browserShell.Query/Filter/Sort/
   GridLayout so they stay consistent across modes.

5. For background thumbnail/result work, capture int token = browserShell.BeginBackgroundOperation()
   and discard results where browserShell.IsStale(token) is true.

6. On tab suspend/deactivation, call browserShell.PauseInactivePreviews() and resume
   with browserShell.ResumePreviews() on activation.

7. Use browserShell.Status / SetLoading/SetEmpty/SetError/SetUnavailable/SetReady to
   drive loading/empty/error/unavailable UI states.

8. For long labels, use DqixBrowserShellModel.TruncateLabel(text, maxLength).
*/
