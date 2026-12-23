using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// Owns a project lease for its entire lifetime. Exposes no borrowed storage lease.
public sealed class DqixResearchSession : IDisposable
{
    DqixPortableProject.ProjectLease lease;
    string savedJson;
    // Session-only external source path. It is retained in memory, re-verified on
    // every status read, and never serialized into project.json.
    string sessionSourcePath;
    public string ProjectDirectory { get; private set; }
    // The held lease is exposed read-only so an in-process host (the research panel)
    // can use the existing project source APIs without acquiring a second,
    // cross-process lease. Null after Dispose; callers must not release it.
    public DqixPortableProject.ProjectLease Lease { get { return lease; } }
    public bool HasSessionSource { get { return !String.IsNullOrEmpty(sessionSourcePath); } }
    public string SessionSourcePath { get { return sessionSourcePath; } }
    // Accepts only a verified external reconnect for this same project. Stored in
    // memory only; no file or journal is written.
    public void SetSessionSource(DqixPortableProject.ProjectReconnectResult result)
    {
        if(lease==null)throw new ObjectDisposedException("Research session");
        lease.EnsureOwnership();
        if(result==null||!result.Accepted||result.InsideProject||String.IsNullOrWhiteSpace(result.SessionPath))return;
        if(!String.Equals(result.ProjectDirectory,ProjectDirectory,StringComparison.OrdinalIgnoreCase))return;
        sessionSourcePath=result.SessionPath;
    }
    public void ClearSessionSource(){sessionSourcePath=null;}
    public DqixPortableProject.ProjectSourceStatus GetProjectSourceStatus()
    {
        if(lease==null)throw new ObjectDisposedException("Research session");
        lease.EnsureOwnership();
        var stored=DqixPortableProject.GetProjectSourceStatus(ProjectDirectory);
        if(stored.Connected){ClearSessionSource();return stored;}
        if(!HasSessionSource)return stored;
        // Truthful per-status verification: a previously accepted external file may
        // have moved, changed or disappeared since it was accepted.
        var result=DqixPortableProject.ReconnectProjectRomSource(ProjectDirectory,SessionSourcePath);
        if(result.Accepted)
        {
            stored.Connected=true;stored.Reason="connected";stored.SessionOnly=true;
            stored.ResolvedPath=result.SessionPath;stored.ActualHash=result.ActualHash;stored.ActualBytes=result.ActualBytes;
            stored.Message="Connected to an external source for this session only; the path is not persisted and is forgotten when the project closes.";
            return stored;
        }
        string reason=String.IsNullOrEmpty(result.Reason)?"unavailable":result.Reason;
        ClearSessionSource();
        stored.Message=stored.Message+" Session-only external source no longer verifies ("+reason+"): "+(result.Message??"")+" The session source was cleared; nothing was written.";
        return stored;
    }
    public DqixResearchStore Store { get; private set; }
    public string RawResearch { get; private set; }
    public string ReadOnlyReason { get; private set; }
    public bool PendingRecovery { get; private set; }
    public bool IsReadOnly { get { return !String.IsNullOrEmpty(ReadOnlyReason); } }
    public string SelectedAssetId { get; private set; }
    public string SelectedAssetLabel { get; private set; }
    public bool Dirty { get { return !IsReadOnly && savedJson!=DqixResearchStore.ExportJson(Store); } }
    public string ResearchPath { get { return Path.Combine(ProjectDirectory,"research","research.json"); } }
    DqixResearchSession() { }
    // The longest artifact the durable writer creates beside a target is the resolved
    // journal: target + ".dqix-journal.json" (19) + ".resolved-" (10) + a 32-hex
    // transaction id (32) = 61 characters. The 60-character reserve let a 199-character
    // target pass this check and then fail with an opaque path error while writing the
    // retained journal, so the reserve now matches the real suffix.
    const int TransactionJournalReserve = DqixDurableJson.JournalSuffixReserve;
    static void TransactionPathBudget(string path){if(DqixDurableJson.SafePath(path).Length+TransactionJournalReserve>=260)throw new IOException("Project path is too long for retained transaction journals on this host. Use a shorter portable root; no transaction was started.");}
    public static DqixResearchSession Create(string portableRoot,string name)
    {
        TransactionPathBudget(Path.Combine(portableRoot,"projects",new string('0',32),"research","history",new string('0',32)+"b.json"));
        DqixPortableProject.CreatePortableRoot(portableRoot);
        string id=DqixPortableProject.CreateProject(portableRoot,name);
        return Open(Path.Combine(portableRoot,"projects",id));
    }
    public static DqixResearchSession Open(string directory)
    {
        var session=new DqixResearchSession();
        session.lease=DqixPortableProject.AcquireLock(directory);
        session.ProjectDirectory=session.lease.ProjectDirectory;
        try { session.Reload(); return session; }
        catch { session.Dispose(); throw; }
    }
    void Reload()
    {
        lease.EnsureOwnership(); ClearSessionSource(); ReadOnlyReason=null; RawResearch=null;
        PendingRecovery=!DqixPortableProject.OpenProject(ProjectDirectory).WriteAllowed;
        Store=DqixResearchStore.Create();
        if(File.Exists(ResearchPath))
        {
            if(new FileInfo(ResearchPath).Length>DqixResearchStore.MaxPackageBytes)ReadOnlyReason="Research exceeds bounded reader size. Original file retained; no overwrite allowed.";
            else
            {
                RawResearch=DqixDurableJson.ReadText(ResearchPath);
                try { Store=DqixResearchStore.FromJson(RawResearch); if(Store.IsReadOnly)ReadOnlyReason="Legacy research retained read-only. No automatic migration or overwrite."; }
                catch(Exception error) { ReadOnlyReason="Research cannot be edited: "+error.Message+" Original bytes remain at "+ResearchPath; }
            }
        }
        savedJson=IsReadOnly?null:DqixResearchStore.ExportJson(Store);
    }
    void Writable()
    {
        if(lease==null)throw new ObjectDisposedException("Research session");
        lease.EnsureOwnership();
        if(IsReadOnly)throw new IOException(ReadOnlyReason);
        PendingRecovery=!DqixPortableProject.OpenProject(ProjectDirectory).WriteAllowed;
        if(PendingRecovery)throw new IOException("Pending recovery blocks edits/save. Recover explicitly; no files were overwritten.");
    }
    public void SelectAsset(string id,string label)
    { SelectedAssetId=id??"";SelectedAssetLabel=label??""; }
    void Update(Action<DqixResearchStore> action)
    { Writable();var draft=DqixResearchStore.FromJson(DqixResearchStore.ExportJson(Store));action(draft);DqixResearchStore.ValidateWritableJson(DqixResearchStore.ExportJson(draft));DqixResearchStore.Replace(Store,draft); }
    static void Required(string text,string name){if(String.IsNullOrWhiteSpace(text))throw new ArgumentException(name+" is required.");}
    static void Entity(DqixResearchStore store,string id,string type,string label)
    { foreach(var e in store.entities)if(e.id==id){if(e.type!=type)throw new InvalidDataException("Selected identity has a different entity type.");return;}store.entities.Add(new DqixResearchStore.Entity{id=id,type=type,label=label}); }
    public string Propose(string name,string rationale,string author,DqixResearchStore.CodeReference manualPin)
    {
        Required(SelectedAssetId,"Selected asset");Required(SelectedAssetLabel,"Asset label");Required(name,"Proposed name");Required(rationale,"Rationale");Required(author,"Author");
        DqixResearchStore.ValidateCodeReference(manualPin);
        manualPin=new JavaScriptSerializer().Deserialize<DqixResearchStore.CodeReference>(new JavaScriptSerializer().Serialize(manualPin));
        string id="proposal:"+Guid.NewGuid().ToString("N");
        Update(delegate(DqixResearchStore draft){
            Entity(draft,SelectedAssetId,"asset",SelectedAssetLabel);
            string codeId="code:"+DqixDurableJson.HashText(manualPin.repository.ToLowerInvariant()+"\0"+manualPin.commit.ToLowerInvariant()+"\0"+manualPin.region+"\0"+manualPin.module+"\0"+manualPin.address.ToLowerInvariant());
            Entity(draft,codeId,"code",manualPin.repository+"@"+manualPin.commit+" "+manualPin.module+" "+manualPin.address);
            string edgeId="relationship:"+DqixDurableJson.HashText(SelectedAssetId+"\0"+codeId+"\0user-claim");
            bool exists=false;foreach(var r in draft.relationships)if(r.id==edgeId)exists=true;
            if(!exists)draft.relationships.Add(new DqixResearchStore.Relationship{id=edgeId,from=SelectedAssetId,to=codeId,kind="reference",provenance="user-claim",uncertainty="hypothesis",sourcePin=manualPin});
            string now=DqixResearchStore.Now();
            draft.proposals.Add(new DqixResearchStore.FieldProposal{id=id,entityId=SelectedAssetId,parentType="Asset",proposedName=name,rationale=rationale,author=author,createdAt=now,updatedAt=now,referenceProvenance="user-claim",codeReference=manualPin});
        });return id;
    }
    public void EditProposal(string id,string name,string rationale)
    {
        Required(name,"Proposed name");Required(rationale,"Rationale");
        Update(delegate(DqixResearchStore draft){var p=DqixResearchStore.FindProposal(draft,id);if(p==null)throw new ArgumentException("Select a stored proposal.");p.proposedName=name;p.rationale=rationale;p.updatedAt=DqixResearchStore.Now();p.claimState="Hypothesis";});
    }
    public string Review(string recordId,string reviewer,string rationale)
    {
        Required(reviewer,"Reviewer");Required(rationale,"Review rationale");string id="review:"+Guid.NewGuid().ToString("N");
        Update(delegate(DqixResearchStore draft){
            var p=DqixResearchStore.FindProposal(draft,recordId);var c=DqixResearchStore.FindClaim(draft,recordId);
            if(p==null&&c==null)throw new ArgumentException("Review must target a stored proposal or claim.");
            string now=DqixResearchStore.Now();var r=new DqixResearchStore.ReviewEvent{id=id,recordId=recordId,reviewer=reviewer,action="reviewed",rationale=rationale,timestamp=now};draft.reviews.Add(r);
            if(p!=null){p.history.Add(r);p.claimState="Reviewed";p.updatedAt=now;}
            if(c!=null){c.history.Add(r);c.state="Reviewed";c.reviewer=reviewer;c.reviewedAt=now;c.updatedAt=now;}
        });return id;
    }
    public void Save(){Save(null,false);}
    public void Save(Action<string> fault,bool journaledRename)
    {
        Writable();TransactionPathBudget(ResearchPath);string json=DqixResearchStore.ExportJson(Store);
        try { DqixPortableProject.WriteResearchJson(lease,"research\\research.json",json,DqixResearchStore.ValidateWritableJson,fault,journaledRename);savedJson=json;RawResearch=json; }
        finally { try{PendingRecovery=!DqixPortableProject.OpenProject(ProjectDirectory).WriteAllowed;}catch{PendingRecovery=true;} }
    }
    // Caller must explicitly confirm that recovery reload discards unsaved memory.
    public void RecoverAndReload()
    {
        lease.EnsureOwnership();
        var project=DqixPortableProject.OpenProject(ProjectDirectory);
        foreach(string pending in project.PendingRecovery){
            bool main=String.Equals(pending,ResearchPath+".dqix-journal.json",StringComparison.OrdinalIgnoreCase);
            bool archive=DqixDurableJson.Inside(pending,Path.Combine(ProjectDirectory,"research","history"))&&pending.EndsWith(".dqix-journal.json",StringComparison.Ordinal);
            if(!main&&!archive)throw new IOException("Other project recovery is pending; use project recovery tooling without deleting evidence.");
        }
        foreach(string pending in project.PendingRecovery){string target=pending.Substring(0,pending.Length-".dqix-journal.json".Length);string relative=target.Substring(ProjectDirectory.TrimEnd('\\').Length+1);DqixPortableProject.RecoverResearchJson(lease,relative,DqixResearchStore.ValidateWritableJson);}
        Reload();
    }
    public sealed class ImportDraft
    {
        internal string json,basis;
        public DqixResearchStore.ImportPreview Preview;
        public List<DqixResearchStore.Conflict> Conflicts;
    }
    public ImportDraft PreviewImport(string json)
    {
        Writable();var preview=DqixResearchStore.PreviewImport(json);
        var draft=new ImportDraft{json=json,basis=DqixResearchStore.ExportJson(Store),Preview=preview,Conflicts=new List<DqixResearchStore.Conflict>()};
        if(preview.valid){var incoming=DqixResearchStore.FromJson(json);if(incoming.IsReadOnly){preview.valid=false;preview.errors.Add("Legacy metadata is read-only; explicit migration is not implemented.");}else try{draft.Conflicts=DqixResearchStore.DetectConflicts(Store,incoming);}catch(Exception e){preview.valid=false;preview.errors.Add(e.Message);}}
        return draft;
    }
    public DqixResearchStore.ImportResult ApplyImport(ImportDraft draft,Dictionary<string,bool> incomingChoices)
    {
        Writable();if(draft==null||!draft.Preview.valid)throw new InvalidDataException("Preview a valid package first.");
        if(draft.basis!=DqixResearchStore.ExportJson(Store))throw new IOException("Research changed since preview; preview the import again.");
        var candidate=DqixResearchStore.FromJson(DqixResearchStore.ExportJson(Store));
        var result=DqixResearchStore.ApplyImportResolved(candidate,draft.json,incomingChoices);
        if(!result.valid)return result;
        if(DqixResearchStore.ExportJson(candidate)==draft.basis)return result;
        string archive=Path.Combine(ProjectDirectory,"research","history");
        string stem=Guid.NewGuid().ToString("N");
        TransactionPathBudget(Path.Combine(archive,stem+"b.json"));TransactionPathBudget(Path.Combine(archive,stem+"i.json"));
        Directory.CreateDirectory(DqixDurableJson.SafePath(archive));
        try{
            DqixPortableProject.WriteResearchJson(lease,"research\\history\\"+stem+"b.json",draft.basis,DqixResearchStore.ValidateWritableJson,null,false);
            DqixPortableProject.WriteResearchJson(lease,"research\\history\\"+stem+"i.json",draft.json,DqixResearchStore.ValidateWritableJson,null,false);
            DqixResearchStore.Replace(Store,candidate);return result;
        }finally{try{PendingRecovery=!DqixPortableProject.OpenProject(ProjectDirectory).WriteAllowed;}catch{PendingRecovery=true;}}
    }
    public string ExportReport(string jsonPath)
    {
        lease.EnsureOwnership();if(IsReadOnly)throw new IOException("Use explicit original-file review/copy for unsupported research; report export cannot flatten it.");
        jsonPath=DqixDurableJson.SafePath(jsonPath);string markdown=Path.ChangeExtension(jsonPath,".md");
        DqixResearchStore.ValidateExportPath(jsonPath);DqixResearchStore.ValidateExportPath(markdown);
        if(DqixDurableJson.Inside(jsonPath,Path.Combine(ProjectDirectory,"research"))||DqixDurableJson.Inside(markdown,Path.Combine(ProjectDirectory,"research")))throw new IOException("Export cannot overwrite durable project research; choose outputs or another report directory.");
        if(File.Exists(jsonPath)||File.Exists(markdown))throw new IOException("Export pair already exists; choose a new report name. Nothing was overwritten.");
        // Validate both before any export writes. Partial export pairs are harmless
        // collaboration artifacts, never authoritative project saves.
        string json=DqixResearchStore.ExportJson(Store), md=DqixResearchStore.ExportMarkdown(Store);
        DqixDurableJson.WriteNew(jsonPath,json);DqixDurableJson.WriteNew(markdown,md);return jsonPath;
    }
    public void Dispose(){ClearSessionSource();if(lease!=null){lease.Dispose();lease=null;}}
}
