using System;
using System.Collections.Generic;
using System.Text;

// Research workflow UI-model layer (Wave 3 U2).
// Depends on DqixResearchStore (compile DqixResearchStore.cs alongside this file).
// C# 5 / .NET Framework compatible; no UI or main-form edits.

public class DqixResearchWorkflow
{
    public DqixResearchStore Store;
    public string CurrentAssetId = "";
    public string CurrentQuery = "";
    public string PreviewContext = "";
    public string CurrentView = "Explore";

    public NavigationHistory History = new NavigationHistory();
    public ProposalEditorModel ProposalEditor = new ProposalEditorModel();
    public ImportConflictDialogModel ConflictDialog = new ImportConflictDialogModel();
    public RelationshipNavigator Relationships = new RelationshipNavigator();
    public EvidenceView Evidence = new EvidenceView();
    public ReviewView Reviews = new ReviewView();

    public static DqixResearchWorkflow Create(DqixResearchStore store)
    {
        var w = new DqixResearchWorkflow();
        w.Store = store;
        w.ProposalEditor.Store = store;
        return w;
    }

    // ---------- navigation entry ----------
    public class NavigationEntry
    {
        public string Query = "";
        public string SelectedAssetId = "";
        public string SelectedRelationshipId = "";
        public string PreviewContext = "";
        public string View = "Explore";
        public DateTime Timestamp = DateTime.UtcNow;
        public Dictionary<string, string> Extra = new Dictionary<string, string>(StringComparer.Ordinal);

        public NavigationEntry Clone()
        {
            var c = new NavigationEntry();
            c.Query = Query;
            c.SelectedAssetId = SelectedAssetId;
            c.SelectedRelationshipId = SelectedRelationshipId;
            c.PreviewContext = PreviewContext;
            c.View = View;
            c.Timestamp = Timestamp;
            foreach (var kv in Extra) c.Extra[kv.Key] = kv.Value;
            return c;
        }
    }

    // ---------- navigation history ----------
    public class NavigationHistory
    {
        private List<NavigationEntry> entries = new List<NavigationEntry>();
        private int index = -1;

        public int Count { get { return entries.Count; } }
        public int CurrentIndex { get { return index; } }
        public NavigationEntry Current
        {
            get
            {
                if (index < 0 || index >= entries.Count) return null;
                return entries[index];
            }
        }
        public bool CanBack { get { return index > 0; } }
        public bool CanForward { get { return index >= 0 && index < entries.Count - 1; } }

        public void Push(NavigationEntry entry)
        {
            if (entry == null) throw new ArgumentNullException("entry");
            if (index < entries.Count - 1)
                entries.RemoveRange(index + 1, entries.Count - index - 1);
            entries.Add(entry.Clone());
            index = entries.Count - 1;
        }

        public NavigationEntry Back()
        {
            if (!CanBack) return Current;
            index--;
            return Current;
        }

        public NavigationEntry Forward()
        {
            if (!CanForward) return Current;
            index++;
            return Current;
        }

        public void GoBack() { Back(); }
        public void GoForward() { Forward(); }

        public void Clear() { entries.Clear(); index = -1; }

        public List<NavigationEntry> Snapshot()
        {
            var list = new List<NavigationEntry>();
            foreach (var e in entries) list.Add(e.Clone());
            return list;
        }

        public NavigationEntry PushContext(string query, string selectedAssetId, string previewContext, string view)
        {
            var e = new NavigationEntry();
            e.Query = query == null ? "" : query;
            e.SelectedAssetId = selectedAssetId == null ? "" : selectedAssetId;
            e.PreviewContext = previewContext == null ? "" : previewContext;
            e.View = view == null ? "Explore" : view;
            Push(e);
            return Current;
        }
    }

    // ---------- proposal editor model ----------
    public class ProposalEditorModel
    {
        public enum Stage { SelectAsset, InspectReferences, ProposeName, Review, Export }

        public Stage CurrentStage = Stage.SelectAsset;
        public DqixResearchStore Store;

        public string AssetId = "";
        public string AssetName = "";   // asset identity (distinct from code name)
        public string CodeName = "";    // code/decomp name (distinct from asset name)

        public List<DqixResearchStore.Relationship> References = new List<DqixResearchStore.Relationship>();
        public List<DqixResearchStore.CodeReference> SourcePins = new List<DqixResearchStore.CodeReference>();

        public string ProposedName = "";
        public string Author = "";
        public string ProposalId = "";
        public string Rationale = "";
        public string ClaimState = "Hypothesis";
        public DqixResearchStore.CodeReference CodeReference;
        public string Uncertainty = "hypothesis";
        public bool Stale = false;

        // Upstream-acceptance distinction: Reviewed = locally reviewed, never implied upstream.
        public bool IsLocallyReviewed = false;
        public bool IsUpstreamAccepted = false;
        public string UpstreamStatus = "NotAcceptedUpstream";

        public string BuildValidationStatus = "NotValidated";
        public string BuildValidationScope;

        public List<DqixResearchStore.ReviewEvent> Reviews = new List<DqixResearchStore.ReviewEvent>();

        public string ParentType = "Asset";
        public int? Offset;
        public DqixResearchStore.BitRange BitRange;
        public bool HasBitRange = false;

        public bool CanAdvance()
        {
            switch (CurrentStage)
            {
                case Stage.SelectAsset: return !string.IsNullOrEmpty(AssetId);
                case Stage.InspectReferences: return true;
                case Stage.ProposeName: return !string.IsNullOrEmpty(ProposedName) && CodeReference != null;
                case Stage.Review: return IsLocallyReviewed || (Reviews != null && Reviews.Count > 0);
                case Stage.Export: return true;
                default: return false;
            }
        }

        public void NextStage() { if (CurrentStage < Stage.Export) CurrentStage++; }
        public void PreviousStage() { if (CurrentStage > Stage.SelectAsset) CurrentStage--; }

        public void Reset()
        {
            CurrentStage = Stage.SelectAsset;
            AssetId = ""; AssetName = ""; CodeName = "";
            References.Clear(); SourcePins.Clear();
            ProposedName = ""; ProposalId = ""; Rationale = ""; ClaimState = "Hypothesis";
            CodeReference = null; Uncertainty = "hypothesis"; Stale = false;
            IsLocallyReviewed = false; IsUpstreamAccepted = false; UpstreamStatus = "NotAcceptedUpstream";
            BuildValidationStatus = "NotValidated"; BuildValidationScope = null;
            Reviews.Clear(); Offset = null; HasBitRange = false;
        }

        public void SelectAsset(string assetId, string assetName, string codeName, DqixResearchStore store)
        {
            if (store != null) Store = store;
            AssetId = assetId == null ? "" : assetId;
            AssetName = assetName == null ? "" : assetName;
            CodeName = codeName == null ? "" : codeName;
            References.Clear(); SourcePins.Clear();
            ProposedName = ""; ProposalId = ""; Rationale = ""; CodeReference = null;
            ClaimState = "Hypothesis"; Uncertainty = "hypothesis"; Stale = false;
            IsLocallyReviewed = false; IsUpstreamAccepted = false; UpstreamStatus = "NotAcceptedUpstream";
            Reviews.Clear();
            CurrentStage = Stage.SelectAsset;
        }

        public void InspectReferences(DqixResearchStore store)
        {
            if (store != null) Store = store;
            References.Clear(); SourcePins.Clear();
            if (Store == null || string.IsNullOrEmpty(AssetId)) return;
            foreach (var r in Store.relationships)
            {
                if (string.Equals(r.from, AssetId, StringComparison.Ordinal) ||
                    string.Equals(r.to, AssetId, StringComparison.Ordinal))
                {
                    References.Add(r);
                    if (r.sourcePin != null) SourcePins.Add(r.sourcePin);
                }
            }
            CurrentStage = Stage.InspectReferences;
        }

        public bool ProposeName(string proposedName, string rationale, DqixResearchStore.CodeReference pin, string uncertainty)
        {
            if (string.IsNullOrWhiteSpace(proposedName) || string.IsNullOrWhiteSpace(rationale) || string.IsNullOrWhiteSpace(Author) || string.IsNullOrEmpty(AssetId) || Store == null) return false;
            try { DqixResearchStore.ValidateCodeReference(pin); } catch { return false; }
            string id="proposal:"+Guid.NewGuid().ToString("N"), now=DqixResearchStore.Now();
            var stored=new DqixResearchStore.FieldProposal { id=id,entityId=AssetId,parentType=ParentType,offset=Offset,bitRange=HasBitRange?BitRange:null,proposedName=proposedName,rationale=rationale,author=Author,createdAt=now,updatedAt=now,referenceProvenance="user-claim",codeReference=pin };
            try { DqixResearchStore.AddProposal(Store,stored); } catch { return false; }
            ProposalId=id;
            ProposedName = proposedName;
            Rationale = rationale == null ? "" : rationale;
            CodeReference = pin;
            Uncertainty = "hypothesis";
            Stale = false;
            CurrentStage = Stage.ProposeName;
            return true;
        }

        public void MarkStale(DqixResearchStore.CodeReference currentPin)
        {
            if (CodeReference != null && DqixResearchStore.SourcePinChanged(CodeReference, currentPin))
                Stale = true;
            foreach (var r in References)
            {
                if (r.sourcePin != null && DqixResearchStore.SourcePinChanged(r.sourcePin, currentPin))
                    r.stale = true;
            }
        }

        public void MarkReviewed(string reviewer, string rationale)
        {
            if (Store == null || DqixResearchStore.FindProposal(Store,ProposalId)==null || String.IsNullOrWhiteSpace(reviewer) || String.IsNullOrWhiteSpace(rationale)) throw new InvalidOperationException("Select a stored proposal and provide reviewer/rationale.");
            var draft=DqixResearchStore.FromJson(DqixResearchStore.ExportJson(Store));
            var rev = new DqixResearchStore.ReviewEvent();
            rev.id = "review:" + Guid.NewGuid().ToString("N");
            rev.recordId = ProposalId;
            rev.reviewer = reviewer == null ? "" : reviewer;
            rev.action = "reviewed";
            rev.rationale = rationale == null ? "" : rationale;
            rev.timestamp = DateTime.UtcNow.ToString("o");
            draft.reviews.Add(rev);
            var p=DqixResearchStore.FindProposal(draft,ProposalId);p.history.Add(rev);p.claimState="Reviewed";p.updatedAt=rev.timestamp;
            DqixResearchStore.ValidateWritableJson(DqixResearchStore.ExportJson(draft));DqixResearchStore.Replace(Store,draft);
            Reviews.Add(rev);
            ClaimState = "Reviewed";
            IsLocallyReviewed = true;
            IsUpstreamAccepted = false;
            UpstreamStatus = "ReviewedLocallyNotAcceptedUpstream";
            CurrentStage = Stage.Review;
        }

        public void AddReview(DqixResearchStore.ReviewEvent review, string newState)
        {
            if (review != null) Reviews.Add(review);
            if (!string.IsNullOrEmpty(newState) && DqixResearchStore.IsValidClaimState(newState))
                ClaimState = newState;
            if (string.Equals(ClaimState, "Reviewed", StringComparison.Ordinal))
            {
                IsLocallyReviewed = true;
                IsUpstreamAccepted = false;
                UpstreamStatus = "ReviewedLocallyNotAcceptedUpstream";
            }
        }

        public DqixResearchStore.FieldProposal ToFieldProposal(string id)
        {
            if (!String.IsNullOrEmpty(ProposalId)) {
                if (!String.IsNullOrEmpty(id) && id!=ProposalId) throw new InvalidOperationException("A created proposal cannot be silently assigned another ID.");
                return DqixResearchStore.FindProposal(Store,ProposalId);
            }
            var p = new DqixResearchStore.FieldProposal();
            p.id = string.IsNullOrEmpty(id) ? ("proposal:" + Guid.NewGuid().ToString("N")) : id;
            p.parentType = string.IsNullOrEmpty(ParentType) ? "Asset" : ParentType;
            p.offset = Offset;
            if (HasBitRange) p.bitRange = BitRange;
            p.proposedName = ProposedName;
            p.rationale = Rationale;
            p.claimState = ClaimState;
            p.codeReference = CodeReference;
            p.buildValidationStatus = BuildValidationStatus;
            p.buildValidationScope = BuildValidationScope;
            p.stale = Stale;
            p.entityId=AssetId;p.author=Author;p.createdAt=p.updatedAt=DqixResearchStore.Now();p.referenceProvenance="user-claim";
            return p;
        }

        public DqixResearchStore.Claim ToClaim(string id)
        {
            var c = new DqixResearchStore.Claim();
            c.id = string.IsNullOrEmpty(id) ? ("claim:" + Guid.NewGuid().ToString("N")) : id;
            c.state = ClaimState;
            c.rationale = Rationale;
            c.sourcePin = CodeReference;
            c.stale = Stale;
            c.buildValidationStatus = BuildValidationStatus;
            c.buildValidationScope = BuildValidationScope;
            c.author = Author;c.entityId=AssetId;c.createdAt=c.updatedAt=DqixResearchStore.Now();c.state="Hypothesis";
            return c;
        }

        public string AcceptanceSummary()
        {
            if (IsUpstreamAccepted) return "Accepted upstream";
            if (IsLocallyReviewed) return "Reviewed locally (not accepted upstream)";
            return ClaimState + " (not accepted upstream)";
        }

        public string DescribeSourcePin()
        {
            if (CodeReference == null) return "(no source pin)";
            return CodeReference.repository + "@" + CodeReference.commit + " " +
                   CodeReference.module + " " + CodeReference.address +
                   " [" + Uncertainty + "]" + (Stale ? " (stale)" : "");
        }
    }

    // ---------- relationship navigator ----------
    public class RelationshipNavigator
    {
        public string CurrentEntityId = "";
        public List<DqixResearchStore.Relationship> Outgoing = new List<DqixResearchStore.Relationship>();
        public List<DqixResearchStore.Relationship> Incoming = new List<DqixResearchStore.Relationship>();
        public List<string> Visited = new List<string>();

        public void Load(DqixResearchStore store, string entityId)
        {
            CurrentEntityId = entityId == null ? "" : entityId;
            Outgoing.Clear();
            Incoming.Clear();
            if (store == null) return;
            foreach (var r in store.relationships)
            {
                if (string.Equals(r.from, CurrentEntityId, StringComparison.Ordinal)) Outgoing.Add(r);
                if (string.Equals(r.to, CurrentEntityId, StringComparison.Ordinal)) Incoming.Add(r);
            }
            if (!string.IsNullOrEmpty(CurrentEntityId) && !Visited.Contains(CurrentEntityId))
                Visited.Add(CurrentEntityId);
        }

        public List<DqixResearchStore.Relationship> Neighbors(DqixResearchStore store, string entityId, string kindFilter)
        {
            var result = new List<DqixResearchStore.Relationship>();
            if (store == null) return result;
            foreach (var r in store.relationships)
            {
                if (!string.Equals(r.from, entityId, StringComparison.Ordinal) &&
                    !string.Equals(r.to, entityId, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(kindFilter) &&
                    !string.Equals(r.kind, kindFilter, StringComparison.Ordinal)) continue;
                result.Add(r);
            }
            return result;
        }

        public bool NavigateTo(DqixResearchStore store, string entityId)
        {
            if (string.IsNullOrEmpty(entityId)) return false;
            Load(store, entityId);
            return true;
        }

        public List<string> RelatedEntityIds(DqixResearchStore store, string entityId)
        {
            var ids = new List<string>();
            if (store == null) return ids;
            foreach (var r in store.relationships)
            {
                if (string.Equals(r.from, entityId, StringComparison.Ordinal) && !ids.Contains(r.to)) ids.Add(r.to);
                if (string.Equals(r.to, entityId, StringComparison.Ordinal) && !ids.Contains(r.from)) ids.Add(r.from);
            }
            return ids;
        }
    }

    // ---------- evidence view ----------
    public class EvidenceView
    {
        public string AssetId = "";
        public List<DqixResearchStore.Relationship> Edges = new List<DqixResearchStore.Relationship>();
        public List<DqixResearchStore.Claim> Claims = new List<DqixResearchStore.Claim>();
        public string FilterUncertainty = "";
        public string FilterKind = "";
        public bool ShowStaleOnly = false;

        public void Load(DqixResearchStore store, string assetId)
        {
            AssetId = assetId == null ? "" : assetId;
            Edges.Clear(); Claims.Clear();
            if (store == null) return;
            foreach (var r in store.relationships)
            {
                if (string.IsNullOrEmpty(AssetId) ||
                    string.Equals(r.from, AssetId, StringComparison.Ordinal) ||
                    string.Equals(r.to, AssetId, StringComparison.Ordinal))
                    Edges.Add(r);
            }
            foreach (var c in store.claims) Claims.Add(c);
        }

        public List<DqixResearchStore.Relationship> FilteredEdges()
        {
            var result = new List<DqixResearchStore.Relationship>();
            foreach (var r in Edges)
            {
                if (!string.IsNullOrEmpty(FilterUncertainty) &&
                    !string.Equals(r.uncertainty, FilterUncertainty, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(FilterKind) &&
                    !string.Equals(r.kind, FilterKind, StringComparison.Ordinal)) continue;
                if (ShowStaleOnly && !r.stale) continue;
                result.Add(r);
            }
            return result;
        }

        public string Summarize()
        {
            int stale = 0;
            foreach (var r in Edges) if (r.stale) stale++;
            return "edges=" + Edges.Count + " stale=" + stale + " claims=" + Claims.Count;
        }
    }

    // ---------- review view ----------
    public class ReviewView
    {
        public List<DqixResearchStore.Claim> Claims = new List<DqixResearchStore.Claim>();
        public List<DqixResearchStore.FieldProposal> Proposals = new List<DqixResearchStore.FieldProposal>();
        public List<DqixResearchStore.ReviewEvent> Reviews = new List<DqixResearchStore.ReviewEvent>();

        public void Load(DqixResearchStore store)
        {
            Claims.Clear(); Proposals.Clear(); Reviews.Clear();
            if (store == null) return;
            foreach (var c in store.claims) Claims.Add(c);
            foreach (var p in store.proposals) Proposals.Add(p);
            foreach (var r in store.reviews) Reviews.Add(r);
        }

        public List<DqixResearchStore.Claim> ClaimsByState(string state)
        {
            var result = new List<DqixResearchStore.Claim>();
            foreach (var c in Claims)
                if (string.Equals(c.state, state, StringComparison.Ordinal)) result.Add(c);
            return result;
        }

        public List<DqixResearchStore.FieldProposal> ProposalsByState(string state)
        {
            var result = new List<DqixResearchStore.FieldProposal>();
            foreach (var p in Proposals)
                if (string.Equals(p.claimState, state, StringComparison.Ordinal)) result.Add(p);
            return result;
        }

        public Dictionary<string, int> StateCounts()
        {
            var dict = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in Claims)
            {
                int v;
                if (!dict.TryGetValue(c.state, out v)) v = 0;
                dict[c.state] = v + 1;
            }
            return dict;
        }

        public string UpstreamAcceptanceLabel(DqixResearchStore.Claim claim)
        {
            if (claim == null) return "";
            if (string.Equals(claim.state, "Reviewed", StringComparison.Ordinal))
                return "Reviewed locally (not accepted upstream)";
            return claim.state;
        }
    }

    // ---------- import conflict dialog model ----------
    public enum ConflictResolution { Unresolved, KeepExisting, ReplaceWithIncoming, Skip }

    public class ImportConflictDialogModel
    {
        public List<DqixResearchStore.Conflict> Conflicts = new List<DqixResearchStore.Conflict>();
        public Dictionary<string, ConflictResolution> Resolutions =
            new Dictionary<string, ConflictResolution>(StringComparer.Ordinal);
        public List<string> Errors = new List<string>();

        public bool HasConflicts { get { return Conflicts != null && Conflicts.Count > 0; } }

        private string Key(string recordId, string recordType)
        {
            return (recordType == null ? "" : recordType) + ":" + (recordId == null ? "" : recordId);
        }

        private DqixResearchStore.Conflict FindConflict(string recordId, string recordType)
        {
            foreach (var c in Conflicts)
                if (string.Equals(c.recordId, recordId, StringComparison.Ordinal) &&
                    string.Equals(c.recordType, recordType, StringComparison.Ordinal)) return c;
            return null;
        }

        public void Load(DqixResearchStore existing, DqixResearchStore incoming)
        {
            Conflicts.Clear();
            Resolutions.Clear();
            Errors.Clear();
            if (existing == null || incoming == null)
            {
                Errors.Add("existing and incoming stores are required");
                return;
            }
            var detected = DqixResearchStore.DetectConflicts(existing, incoming);
            foreach (var c in detected) Conflicts.Add(c);
            foreach (var c in Conflicts)
                Resolutions[Key(c.recordId, c.recordType)] = ConflictResolution.Unresolved;
        }

        public void SetResolution(string recordId, string recordType, ConflictResolution resolution)
        {
            Resolutions[Key(recordId, recordType)] = resolution;
        }

        public ConflictResolution GetResolution(string recordId, string recordType)
        {
            ConflictResolution r;
            if (Resolutions.TryGetValue(Key(recordId, recordType), out r)) return r;
            return ConflictResolution.Unresolved;
        }

        public List<DqixResearchStore.Conflict> UnresolvedConflicts()
        {
            var list = new List<DqixResearchStore.Conflict>();
            foreach (var c in Conflicts)
                if (GetResolution(c.recordId, c.recordType) == ConflictResolution.Unresolved)
                    list.Add(c);
            return list;
        }

        public DqixResearchStore.ImportResult Apply(DqixResearchStore target, DqixResearchStore incoming, DqixResearchStore.ImportOptions options)
        {
            string json=DqixResearchStore.ExportJson(incoming);
            var preview=DqixResearchStore.PreviewImport(json,options);
            if(!preview.valid)return new DqixResearchStore.ImportResult{valid=false,errors=preview.errors};
            var choices=new Dictionary<string,bool>(StringComparer.Ordinal);
            // Recompute conflicts at application time; stale dialog entries do
            // not grant permission to overwrite records added since preview.
            foreach(var c in DqixResearchStore.DetectConflicts(target,incoming)){
                var resolution=GetResolution(c.recordId,c.recordType);
                if(resolution!=ConflictResolution.Unresolved)choices[DqixResearchStore.ConflictKey(c.recordType,c.recordId)]=resolution==ConflictResolution.ReplaceWithIncoming;
            }
            return DqixResearchStore.ApplyImportResolved(target,json,choices);
        }
    }

    // ---------- stale reference helpers ----------
    public static class StaleReferences
    {
        public static bool IsStale(DqixResearchStore.CodeReference recordPin, DqixResearchStore.CodeReference currentPin)
        {
            return DqixResearchStore.IsStale(recordPin, currentPin);
        }

        public static List<DqixResearchStore.Claim> FindStaleClaims(DqixResearchStore store, DqixResearchStore.CodeReference currentPin)
        {
            var result = new List<DqixResearchStore.Claim>();
            if (store == null) return result;
            foreach (var c in store.claims)
                if (DqixResearchStore.IsStale(c.sourcePin, currentPin)) result.Add(c);
            return result;
        }

        public static List<DqixResearchStore.FieldProposal> FindStaleProposals(DqixResearchStore store, DqixResearchStore.CodeReference currentPin)
        {
            var result = new List<DqixResearchStore.FieldProposal>();
            if (store == null) return result;
            foreach (var p in store.proposals)
                if (DqixResearchStore.IsStale(p.codeReference, currentPin)) result.Add(p);
            return result;
        }

        public static List<DqixResearchStore.Relationship> FindStaleRelationships(DqixResearchStore store, DqixResearchStore.CodeReference currentPin)
        {
            var result = new List<DqixResearchStore.Relationship>();
            if (store == null) return result;
            foreach (var r in store.relationships)
                if (DqixResearchStore.IsStale(r.sourcePin, currentPin)) result.Add(r);
            return result;
        }

        public static void MarkAll(DqixResearchStore store, DqixResearchStore.CodeReference currentPin)
        {
            DqixResearchStore.MarkStale(store, currentPin);
        }
    }

    // ---------- upstream acceptance distinction ----------
    public static class UpstreamAcceptance
    {
        public static bool IsLocallyReviewed(DqixResearchStore.Claim claim)
        {
            return claim != null && string.Equals(claim.state, "Reviewed", StringComparison.Ordinal);
        }

        // Reviewed means locally reviewed, not accepted upstream (contract default).
        public static bool IsUpstreamAccepted(DqixResearchStore.Claim claim) { return false; }

        public static string Label(DqixResearchStore.Claim claim)
        {
            if (claim == null) return "";
            if (string.Equals(claim.state, "Reviewed", StringComparison.Ordinal))
                return "Reviewed locally (not accepted upstream)";
            return claim.state + " (not accepted upstream)";
        }

        public static string ProposalLabel(DqixResearchStore.FieldProposal proposal)
        {
            if (proposal == null) return "";
            if (string.Equals(proposal.claimState, "Reviewed", StringComparison.Ordinal))
                return "Reviewed locally (not accepted upstream)";
            return proposal.claimState + " (not accepted upstream)";
        }
    }

    // ---------- asset/code name distinction ----------
    public class AssetCodeNamePair
    {
        public string AssetName = "";
        public string CodeName = "";
        public bool AreDistinct
        {
            get { return !string.Equals(AssetName, CodeName, StringComparison.Ordinal); }
        }
    }
}


