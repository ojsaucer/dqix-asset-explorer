using System;
using System.Text.Json.Serialization;
using System.Web.Script.Serialization;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.Serialization.Json;
using System.Xml;

public class DqixResearchStore
{
    public const string ImplementationVersion="dqix-research-2";
    public const int SchemaVersion=2, ChangeSetSchemaVersion=1, MaxDepth=32, MaxStringLength=4096, MaxRecords=10000;
    public const long MaxPackageBytes=1024*1024;
    public static readonly string[] ValidClaimStates={"Hypothesis","Supported","Reviewed","Rejected","Superseded"};
    public static readonly string[] ValidUncertainty={"hypothesis","supported","verified"};
    public static readonly string[] ValidRelationshipKinds={"containment","reference","loading","texture-provision","observation"};
    public const string EntityFields="id,type,label";
    public const string RelationshipFields="id,from,to,kind,provenance,uncertainty,sourcePin,stale";
    public const string ClaimFields="id,entityId,state,author,reviewer,rationale,createdAt,updatedAt,reviewedAt,history,buildValidationStatus,buildValidationScope,sourcePin,stale";
    public const string ProposalFields="id,entityId,parentType,offset,bitRange,proposedName,rationale,author,createdAt,updatedAt,referenceProvenance,claimState,codeReference,buildValidationStatus,buildValidationScope,stale,history";
    public const string ReviewFields="id,recordId,reviewer,action,rationale,timestamp";
    public List<Entity> entities=new List<Entity>();
    public List<Relationship> relationships=new List<Relationship>();
    public List<Claim> claims=new List<Claim>();
    public List<FieldProposal> proposals=new List<FieldProposal>();
    public List<ReviewEvent> reviews=new List<ReviewEvent>();
    public int changeSetSchemaVersion=1;
    public List<object> changeSets=new List<object>();
    public bool metadataOnly=true, noGameBytes=true;
    [JsonIgnore] public int LoadedSchemaVersion=SchemaVersion;
    [JsonIgnore] public bool IsReadOnly { get { return LoadedSchemaVersion!=SchemaVersion; } }
    string legacyJson,exportedAt;
    public class Entity { public string id,type,label; }
    public class CodeReference { public string repository,commit,region,module,address,symbol,contentFingerprint; }
    public class BitRange { public int start,length; }
    public class Relationship { public string id,from,to,kind,provenance,uncertainty; public CodeReference sourcePin; public bool stale; }
    public class Claim {
        public string id,entityId,author,reviewer,rationale,createdAt,updatedAt,reviewedAt;
        public string state="Hypothesis",buildValidationStatus="NotValidated",buildValidationScope;
        public CodeReference sourcePin; public bool stale; public List<ReviewEvent> history=new List<ReviewEvent>();
    }
    public class FieldProposal {
        public string id,entityId,parentType,proposedName,rationale,author,createdAt,updatedAt,referenceProvenance;
        public int? offset; public BitRange bitRange; public string claimState="Hypothesis",buildValidationStatus="NotValidated",buildValidationScope;
        public CodeReference codeReference; public bool stale; public List<ReviewEvent> history=new List<ReviewEvent>();
    }
    public class ReviewEvent { public string id,recordId,reviewer,action,rationale,timestamp; }
    public class Conflict { public string recordId,recordType,reason; public object existing,incoming; }
    public class ImportOptions { public long maxSizeBytes=MaxPackageBytes; public int maxDepth=MaxDepth; public string allowedRoot; public bool requireMetadataOnly=true; }
    public class ImportPreview {
        public bool valid=true; public List<string> errors=new List<string>(),warnings=new List<string>(),duplicateIds=new List<string>();
        public List<Conflict> conflicts=new List<Conflict>(); public int recordCount,depth;
    }
    public class ImportResult {
        public bool valid=true; public List<string> errors=new List<string>(); public List<Conflict> conflicts=new List<Conflict>();
        public int addedClaims,addedProposals,addedReviews,addedRelationships,addedEntities,skippedDuplicates;
    }
    public static DqixResearchStore Create(){return new DqixResearchStore();}
    public static DqixResearchStore New(){return Create();}
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=(int)MaxPackageBytes,RecursionLimit=MaxDepth};}
    static void Require(bool value,string message){if(!value)throw new InvalidDataException(message);}
    public static bool ContainsString(string[] list,string value){foreach(string item in list)if(item==value)return true;return false;}
    public static bool IsValidClaimState(string s){return ContainsString(ValidClaimStates,s);}
    public static string Now(){return DateTimeOffset.UtcNow.ToString("o",CultureInfo.InvariantCulture);}
    static bool Timestamp(string s){DateTimeOffset t;return s!=null && DateTimeOffset.TryParseExact(s,"o",CultureInfo.InvariantCulture,DateTimeStyles.None,out t);}
    static void Id(string id){Require(id!=null && Regex.IsMatch(id,@"^[A-Za-z0-9][A-Za-z0-9:._/@+|=\-]{0,255}$"),"Invalid record identity.");}
    static void Text(string s,string name){Require(!String.IsNullOrWhiteSpace(s) && s.Length<=MaxStringLength,name+" is required/bounded.");}
    public static void ValidateCodeReference(CodeReference pin){
        Require(pin!=null,"Source pin is required.");
        Require(pin.repository!=null && Regex.IsMatch(pin.repository,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,99}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z"),"Pin repository must be owner/repository.");
        Require(pin.commit!=null && Regex.IsMatch(pin.commit,@"\A[0-9a-fA-F]{40}\z"),"Pin commit must be a full 40-hex revision.");
        Require(ContainsString(new[]{"USA","EUR","JPN"},pin.region),"Invalid pin region.");
        Require(pin.module!=null && Regex.IsMatch(pin.module,@"\A(arm9|arm7|overlay_[0-9]{1,3}|ov[0-9]{3}|autoload_[0-9]{1,3})\z"),"Invalid pin module.");
        Require(pin.address!=null && Regex.IsMatch(pin.address,@"\A0x[0-9a-fA-F]{8}\z"),"Pin address must be 0x plus eight hex digits.");
        Require(pin.contentFingerprint==null || Regex.IsMatch(pin.contentFingerprint,@"\A[0-9a-fA-F]{64}\z"),"Invalid content fingerprint.");
    }
    public static int ComputeJsonDepth(string json){int depth=0,max=0;bool text=false,escape=false;foreach(char c in json??""){if(text){if(escape)escape=false;else if(c=='\\')escape=true;else if(c=='"')text=false;}else if(c=='"')text=true;else if(c=='{'||c=='['){depth++;max=Math.Max(max,depth);}else if(c=='}'||c==']')depth--;}return max;}
    static Dictionary<string,object> StrictObject(string json,ImportOptions options){
        Require(json!=null && Encoding.UTF8.GetByteCount(json)<=Math.Min(MaxPackageBytes,options.maxSizeBytes),"Package exceeds size limit or is empty.");
        Require(ComputeJsonDepth(json)<=Math.Min(MaxDepth,options.maxDepth),"Package exceeds depth limit.");
        var members=new Dictionary<int,HashSet<string>>();
        using(var reader=JsonReaderWriterFactory.CreateJsonReader(new UTF8Encoding(false,true).GetBytes(json),new XmlDictionaryReaderQuotas{MaxDepth=MaxDepth,MaxStringContentLength=(int)MaxPackageBytes,MaxArrayLength=(int)MaxPackageBytes,MaxNameTableCharCount=(int)MaxPackageBytes,MaxBytesPerRead=4096})){
            while(reader.Read())if(reader.NodeType==XmlNodeType.Element){HashSet<string> parent;if(members.TryGetValue(reader.Depth-1,out parent))Require(parent.Add(reader.LocalName),"Duplicate JSON member.");if(reader.GetAttribute("type")=="object"&&!reader.IsEmptyElement)members[reader.Depth]=new HashSet<string>(StringComparer.Ordinal);}else if(reader.NodeType==XmlNodeType.EndElement)members.Remove(reader.Depth);
        }
        var obj=Serializer().DeserializeObject(json) as Dictionary<string,object>;Require(obj!=null,"Object root required.");return obj;
    }
    static void Keys(Dictionary<string,object> obj,string allowed){foreach(string key in obj.Keys)Require((","+allowed+",").Contains(","+key+","),"Unknown field retained for explicit read-only review, not flattened: "+key);}
    static void Shapes(object value,string key,int depth){
        Require(depth<=MaxDepth,"Depth bound exceeded.");
        var s=value as string;if(s!=null){Require(s.Length<=MaxStringLength,"String bound exceeded.");return;}
        var obj=value as Dictionary<string,object>;if(obj!=null){foreach(var kv in obj)Shapes(kv.Value,kv.Key,depth+1);return;}
        var list=value as IList;if(list!=null)foreach(object item in list)Shapes(item,key,depth+1);
    }
    static void ShapeRecords(Dictionary<string,object> root,string collection,string fields){
        object raw;Require(root.TryGetValue(collection,out raw)&&raw is IList,collection+" must be an array.");
        foreach(object item in (IList)raw){var record=item as Dictionary<string,object>;Require(record!=null,"Record must be an object.");Keys(record,fields);
            if((int)root["schemaVersion"]==2)foreach(string field in fields.Split(','))Require(record.ContainsKey(field),"Missing "+collection+" field: "+field);
            foreach(var kv in record){
                if(kv.Key=="offset")Require(kv.Value==null || kv.Value is int,"Offset must be integer/null.");
                else if(kv.Key=="stale")Require(kv.Value is bool,"stale must be boolean.");
                else if(kv.Key=="sourcePin"||kv.Key=="codeReference"){
                    var pin=kv.Value as Dictionary<string,object>;Require(pin!=null,"Typed source pin required.");Keys(pin,"repository,commit,region,module,address,symbol,contentFingerprint");foreach(object v in pin.Values)Require(v==null||v is string,"Pin fields must be strings.");
                }else if(kv.Key=="history"){
                    Require(kv.Value is IList,"History must be an array.");foreach(object h in (IList)kv.Value){var history=h as Dictionary<string,object>;Require(history!=null,"History event must be an object.");Keys(history,"id,recordId,reviewer,action,rationale,timestamp");foreach(object v in history.Values)Require(v==null||v is string,"History fields must be strings.");}
                }else if(kv.Key=="bitRange"){
                    if(kv.Value!=null){var bits=kv.Value as Dictionary<string,object>;Require(bits!=null,"Bit range must be object/null.");Keys(bits,"start,length");Require(bits.ContainsKey("start")&&bits.ContainsKey("length")&&bits["start"] is int&&bits["length"] is int,"Bit range integers required.");}
                }else Require(kv.Value==null||kv.Value is string,"Record field must be a string: "+kv.Key);
            }
        }
    }
    static DqixResearchStore ValidateBoundary(string json,ImportOptions options){
        options=options??new ImportOptions();var root=StrictObject(json,options);Shapes(root,"root",0);
        Keys(root,"schemaVersion,exportedAt,metadataOnly,noGameBytes,changeSetSchemaVersion,changeSets,entities,relationships,claims,proposals,reviews");
        object version;Require(root.TryGetValue("schemaVersion",out version)&&version is int&&((int)version==1||(int)version==2),"Unsupported research schema; original must be retained, not overwritten.");
        Require(root.ContainsKey("metadataOnly")&&root["metadataOnly"] is bool&&(bool)root["metadataOnly"]&&root.ContainsKey("noGameBytes")&&root["noGameBytes"] is bool&&(bool)root["noGameBytes"],"Metadata-only/no-game-bytes flags must be true.");
        Require(root.ContainsKey("changeSetSchemaVersion")&&root["changeSetSchemaVersion"] is int&&(int)root["changeSetSchemaVersion"]==1,"Unsupported change-set schema.");
        Require(root.ContainsKey("changeSets")&&root["changeSets"] is IList&&((IList)root["changeSets"]).Count==0,"Change sets/game data are not supported.");
        if(root.ContainsKey("exportedAt"))Require(root["exportedAt"] is string&&Timestamp((string)root["exportedAt"]),"Invalid export timestamp.");
        ShapeRecords(root,"entities",EntityFields);ShapeRecords(root,"relationships",RelationshipFields);
        ShapeRecords(root,"claims",ClaimFields);
        ShapeRecords(root,"proposals",ProposalFields);
        ShapeRecords(root,"reviews",ReviewFields);
        var store=Serializer().Deserialize<DqixResearchStore>(json);store.LoadedSchemaVersion=(int)version;store.exportedAt=root.ContainsKey("exportedAt")?(string)root["exportedAt"]:null;
        if(store.IsReadOnly)store.legacyJson=json;
        var ids=new HashSet<string>(StringComparer.Ordinal);int count=0;
        foreach(var group in store.Groups())foreach(object record in group.Value){count++;string id=RecordId(record);Id(id);Require(ids.Add(id),"Duplicate record ID: "+id);}
        Require(count<=MaxRecords,"Too many records.");
        var entities=new HashSet<string>(StringComparer.Ordinal);foreach(var e in store.entities){entities.Add(e.id);Text(e.type,"Entity type");Text(e.label,"Entity label");if(!store.IsReadOnly)Require(ContainsString(new[]{"asset","code","context","structure"},e.type),"Unknown entity type.");}
        foreach(var r in store.relationships){Require(entities.Contains(r.from)&&entities.Contains(r.to),"Relationship endpoints must reference entities.");Require(ContainsString(ValidRelationshipKinds,r.kind),"Invalid relationship kind.");Text(r.provenance,"Relationship provenance");Require(ContainsString(ValidUncertainty,r.uncertainty),"Invalid uncertainty.");ValidateCodeReference(r.sourcePin);if(!store.IsReadOnly){Require(r.uncertainty!="verified","Verified proof adapter is not implemented; metadata cannot certify proof.");if(r.provenance=="user-claim")Require(r.uncertainty=="hypothesis","Manual references must remain hypotheses.");}}
        foreach(var c in store.claims){ValidateCodeReference(c.sourcePin);Require(IsValidClaimState(c.state),"Invalid claim state.");Text(c.author,"Claim author");Text(c.rationale,"Claim rationale");Require(Timestamp(c.createdAt)&&Timestamp(c.updatedAt),"Claim timestamps required.");if(c.reviewedAt!=null)Require(Timestamp(c.reviewedAt),"Invalid reviewed timestamp.");if(!store.IsReadOnly)Require(entities.Contains(c.entityId),"Claim entity must exist.");Build(c.buildValidationStatus,c.buildValidationScope);}
        foreach(var p in store.proposals){ValidateCodeReference(p.codeReference);Require(IsValidClaimState(p.claimState),"Invalid proposal state.");Text(p.parentType,"Parent type");Text(p.proposedName,"Proposed name");Text(p.rationale,"Proposal rationale");Require(!p.offset.HasValue||p.offset>=0,"Negative offset.");if(p.bitRange!=null)Require(p.offset.HasValue&&p.bitRange.start>=0&&p.bitRange.start<64&&p.bitRange.length>0&&p.bitRange.length<=64&&p.bitRange.start+p.bitRange.length<=64,"Invalid bit range.");Build(p.buildValidationStatus,p.buildValidationScope);if(!store.IsReadOnly){Require(entities.Contains(p.entityId),"Proposal asset entity must exist.");Text(p.author,"Proposal author");Require(Timestamp(p.createdAt)&&Timestamp(p.updatedAt),"Proposal timestamps required.");Require(p.referenceProvenance=="user-claim","Only explicitly user-claimed hypothesis references are writable in this slice.");}}
        var reviews=new Dictionary<string,ReviewEvent>(StringComparer.Ordinal);foreach(var r in store.reviews){ValidateReview(r);Require(FindClaim(store,r.recordId)!=null||FindProposal(store,r.recordId)!=null,"Review must link a claim/proposal, not an asset.");reviews.Add(r.id,r);}
        foreach(var c in store.claims)History(c.id,c.history,reviews);
        foreach(var p in store.proposals)History(p.id,p.history,reviews);
        if(!store.IsReadOnly){
            foreach(var p in store.proposals){Require(store.entities.Exists(e=>e.id==p.entityId&&e.type=="asset"),"Proposal must target an asset entity.");if(p.claimState=="Reviewed")CurrentReview(p.history,p.updatedAt);}
            foreach(var c in store.claims)if(c.state=="Reviewed"){Text(c.reviewer,"Claim reviewer");Require(Timestamp(c.reviewedAt),"Reviewed claim timestamp required.");CurrentReview(c.history,c.updatedAt);Require(c.history.Exists(r=>r.action=="reviewed"&&r.reviewer==c.reviewer&&r.timestamp==c.reviewedAt),"Claim reviewer/time must match its persisted review.");}
        }
        return store;
    }
    static void Build(string status,string scope){Require(ContainsString(new[]{"NotValidated","Passed","Failed"},status),"Invalid build status.");if(status!="NotValidated")Text(scope,"Build validation scope");}
    static void ValidateReview(ReviewEvent r){Id(r.id);Text(r.reviewer,"Reviewer");Text(r.rationale,"Review rationale");Require(Timestamp(r.timestamp),"Review timestamp required.");Require(ContainsString(new[]{"reviewed","rejected","superseded","comment"},r.action),"Invalid review action.");}
    static void History(string id,List<ReviewEvent> history,Dictionary<string,ReviewEvent> reviews){Require(history!=null,"History array required.");var seen=new HashSet<string>();foreach(var r in history){ReviewEvent canonical;Require(r!=null&&seen.Add(r.id)&&reviews.TryGetValue(r.id,out canonical),"History must reference unique persisted review events.");canonical=reviews[r.id];Require(r.recordId==id&&RecordEqual(r,canonical),"History differs from persisted linked review.");}}
    static void CurrentReview(List<ReviewEvent> history,string updated){bool found=false;foreach(var r in history)if(r.action=="reviewed"&&DateTimeOffset.Parse(r.timestamp,CultureInfo.InvariantCulture)>=DateTimeOffset.Parse(updated,CultureInfo.InvariantCulture))found=true;Require(found,"Reviewed state requires a linked review of the current revision; edits must reset state.");}
    public static void ValidateJson(string json){ValidateBoundary(json,null);}
    public static void ValidateWritableJson(string json){Require(!ValidateBoundary(json,null).IsReadOnly,"Legacy research is read-only; no implicit migration.");}
    public static DqixResearchStore FromJson(string json){return ValidateBoundary(json,null);}
    public static DqixResearchStore Parse(string json){return FromJson(json);}

    // Schema migration (v1 -> v2). Planning is read-only and never invents data: a v1
    // package is Migratable only when the package with root schemaVersion changed to 2
    // already passes the full v2 boundary, including the writable semantic checks.
    // Apply is the only writer and is never implicit; import/open keep v1 read-only.
    public class MigrationIssue { public string collection,recordId,field; public int index; }
    public class MigrationPlan {
        public string status,error;
        public int? currentVersion,targetVersion;
        public List<MigrationIssue> missingFields=new List<MigrationIssue>();
        public List<string> missingRootFields=new List<string>();
        internal string promotedJson;
    }
    public class MigrationResult {
        public string status,error,targetPath,backupPath;
        public bool applied,restored;
        public List<string> backups=new List<string>(),writes=new List<string>();
        public MigrationPlan plan;
    }
    static readonly string[] MigrationCollections={"entities","relationships","claims","proposals","reviews"};
    static readonly string[] MigrationRootFields={"metadataOnly","noGameBytes","changeSetSchemaVersion","changeSets","entities","relationships","claims","proposals","reviews"};
    static string MigrationFields(string collection){switch(collection){case "entities":return EntityFields;case "relationships":return RelationshipFields;case "claims":return ClaimFields;case "proposals":return ProposalFields;default:return ReviewFields;}}
    static string PackagePath(string path){
        Require(!String.IsNullOrWhiteSpace(path),"A local package path is required.");
        string full=Path.GetFullPath(path);
        Require(!full.StartsWith("\\\\",StringComparison.Ordinal)&&full.IndexOf(':',2)<0,"Normal local package path required.");
        for(string p=Path.GetDirectoryName(full);p!=null;p=Path.GetDirectoryName(p)){
            if(!Directory.Exists(p))continue;
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Reparse-point package path rejected: "+p);
            if(File.Exists(Path.Combine(p,"project.json"))||File.Exists(Path.Combine(p,"project.json.dqix-journal.json")))Require(full.StartsWith(Path.Combine(p,"outputs").TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"Package belongs to a recognized project; only the lease-bound project writer may write it, except under outputs: "+p);
        }
        return full;
    }
    static byte[] ReadPackageBytes(string path){var info=new FileInfo(path);Require(info.Exists,"Package not found: "+path);Require(info.Length<=MaxPackageBytes,"Package exceeds size limit.");return File.ReadAllBytes(path);}
    static string ReadPackage(string path){return new UTF8Encoding(false,true).GetString(ReadPackageBytes(path));}
    // Generation-independent shape of a v1 package: parse/size/depth ran in StrictObject,
    // unknown fields and wrong shapes/types are malformed (Invalid). Missing v2 fields are
    // tolerated here and reported by CollectMissingFields when promotion fails (Blocked).
    static void ValidateMigrationShape(Dictionary<string,object> root){
        Keys(root,"schemaVersion,exportedAt,metadataOnly,noGameBytes,changeSetSchemaVersion,changeSets,entities,relationships,claims,proposals,reviews");
        Shapes(root,"root",0);
        var ids=new HashSet<string>(StringComparer.Ordinal);int count=0;
        foreach(string collection in MigrationCollections){
            object raw;
            if(root.TryGetValue(collection,out raw))ShapeRecords(root,collection,MigrationFields(collection));
            if(!(raw is IList))continue;
            foreach(object item in (IList)raw){count++;var record=(Dictionary<string,object>)item;string id=record.ContainsKey("id")?record["id"] as string:null;if(id!=null){Id(id);Require(ids.Add(id),"Duplicate record ID: "+id);}}
        }
        Require(count<=MaxRecords,"Too many records.");
    }
    static void CollectMissingFields(Dictionary<string,object> root,MigrationPlan plan){
        plan.missingRootFields.Clear();foreach(string field in MigrationRootFields)if(!root.ContainsKey(field))plan.missingRootFields.Add(field);
        plan.missingFields.Clear();
        foreach(string collection in MigrationCollections){
            object raw;if(!root.TryGetValue(collection,out raw)||!(raw is IList))continue;
            string[] required=MigrationFields(collection).Split(',');int index=0;
            foreach(object item in (IList)raw){
                var record=item as Dictionary<string,object>;
                if(record!=null){string id=record.ContainsKey("id")?record["id"] as string:null;foreach(string field in required)if(!record.ContainsKey(field))plan.missingFields.Add(new MigrationIssue{collection=collection,recordId=id,index=index,field=field});}
                index++;
            }
        }
    }
    public static MigrationPlan PlanMigration(string json){
        var plan=new MigrationPlan();
        try{
            var options=new ImportOptions();var root=StrictObject(json,options);
            object rawVersion;bool present=root.TryGetValue("schemaVersion",out rawVersion);
            if(!present||!(rawVersion is int)){plan.status="Unsupported";plan.error="Unsupported research schema version: "+(present?Serializer().Serialize(rawVersion):"missing")+". Only schema 1 can be migrated; schema 2 is current.";return plan;}
            int version=(int)rawVersion;plan.currentVersion=version;plan.targetVersion=SchemaVersion;
            if(version==SchemaVersion){try{ValidateBoundary(json,options);plan.status="Current";}catch(Exception e){plan.status="Invalid";plan.error=e.Message;}return plan;}
            if(version!=1){plan.status="Unsupported";plan.error="Unsupported research schema version: "+version+". Only schema 1 can be migrated; schema 2 is current.";return plan;}
            try{ValidateMigrationShape(root);}catch(Exception e){plan.status="Invalid";plan.error=e.Message;return plan;}
            string promoted;
            try{root["schemaVersion"]=SchemaVersion;promoted=Serializer().Serialize(root);}catch(Exception e){plan.status="Blocked";plan.error="Promotion serialization failed: "+e.Message;CollectMissingFields(root,plan);return plan;}
            try{ValidateBoundary(promoted,new ImportOptions());plan.status="Migratable";plan.promotedJson=promoted;}
            catch(Exception e){plan.status="Blocked";plan.error=e.Message;CollectMissingFields(root,plan);}
            return plan;
        }catch(Exception e){plan.status="Invalid";plan.error=e.Message;return plan;}
    }
    public static MigrationPlan PlanMigrationFile(string path){try{return PlanMigration(ReadPackage(PackagePath(path)));}catch(Exception e){return new MigrationPlan{status="Invalid",error=e.Message};}}
    static bool ByteEqual(byte[] a,byte[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    static string CreateMigrationBackup(string target,byte[] original){
        string stamp=DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ",CultureInfo.InvariantCulture);Exception last=null;
        for(int attempt=0;attempt<8;attempt++){
            string candidate=target+".bak-"+stamp+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
            if(File.Exists(candidate))continue;
            try{
                using(var stream=new FileStream(candidate,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(original,0,original.Length);stream.Flush(true);}
                Require(ByteEqual(File.ReadAllBytes(candidate),original),"Backup verification failed: "+candidate);
                return candidate;
            }catch(Exception e){last=e;try{if(File.Exists(candidate))File.Delete(candidate);}catch{}}
        }
        throw new IOException("Could not create a unique verified backup beside "+target+"."+(last==null?"":" Last error: "+last.Message));
    }
    static bool RollbackMigration(string backup,string target,byte[] original,byte[] promoted,out string note){
        byte[] current=File.Exists(target)?File.ReadAllBytes(target):null;
        if(ByteEqual(current,original)){note="Original bytes were already intact; no rollback copy was needed.";return true;}
        if(current==null||ByteEqual(current,promoted)){
            File.Copy(backup,target,true);
            Require(ByteEqual(File.ReadAllBytes(target),original),"Restore verification failed: "+target);
            note="Original bytes verified/restored from the retained backup.";return true;
        }
        note="Concurrent writer detected; backup retained at "+backup+"; target left untouched.";return false;
    }
    static FileStream MigrationGate(string target){return new FileStream(target+".dqix-write-lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
    static void Fault(Action<string> fault,string stage){if(fault!=null)fault(stage);}
    public static MigrationResult ApplyMigrationFile(string path){return ApplyMigrationFile(path,null);}
    public static MigrationResult ApplyMigrationFile(string path,Action<string> fault){
        var result=new MigrationResult();
        try{
            string full=PackagePath(path);result.targetPath=full;
            byte[] original=ReadPackageBytes(full);string json=new UTF8Encoding(false,true).GetString(original);
            var plan=PlanMigration(json);result.plan=plan;result.status=plan.status;result.error=plan.error;
            if(plan.status!="Migratable")return result;
            byte[] promoted=new UTF8Encoding(false,true).GetBytes(plan.promotedJson);
            try{ValidateBoundary(plan.promotedJson,new ImportOptions());}catch(Exception e){result.status="Invalid";result.error="Promoted JSON failed validation before writing: "+e.Message;return result;}
            FileStream gate;
            try{gate=MigrationGate(full);}catch(Exception e){result.status="ApplyFailed";result.error="Package is locked by another writer or unavailable for writing; no backup or write performed: "+e.Message;return result;}
            using(gate){
                Fault(fault,"before-backup");
                string backup;
                try{backup=CreateMigrationBackup(full,original);}catch(Exception e){result.status="ApplyFailed";result.error="Backup failed before any write; original retained: "+e.Message;return result;}
                result.backupPath=backup;result.backups.Add(backup);
                string temp=null;bool touched=false;
                try{
                    temp=full+"."+Guid.NewGuid().ToString("N")+".tmp";
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(promoted,0,promoted.Length);stream.Flush(true);}
                    Require(ByteEqual(File.ReadAllBytes(full),original),"Package bytes changed after planning; refusing to overwrite.");
                    Fault(fault,"before-replace");
                    Require(ByteEqual(File.ReadAllBytes(full),original),"Package bytes changed before replace; refusing to overwrite.");
                    touched=true;File.Replace(temp,full,backup);temp=null; // ReplaceFile renames the old target to the retained backup instead of deleting it, avoiding ERROR_UNABLE_TO_REMOVE_REPLACED.
                    Fault(fault,"after-replace");
                    byte[] written=File.ReadAllBytes(full);Require(ByteEqual(written,promoted),"Promoted bytes differ from the validated promotion.");
                    string writtenJson=new UTF8Encoding(false,true).GetString(written);
                    var verified=FromJson(writtenJson);Require(!verified.IsReadOnly&&verified.LoadedSchemaVersion==SchemaVersion,"Post-write file is not a writable schema 2 package.");
                    var after=PlanMigration(writtenJson);Require(after.status=="Current","Post-write re-validation returned "+after.status+": "+after.error);
                    result.status="Migrated";result.applied=true;result.writes.Add(full);
                    return result;
                }catch(Exception e){
                    string note="Package was not modified.";
                    if(temp!=null){try{if(File.Exists(temp))File.Delete(temp);}catch{}}
                    if(touched){try{result.restored=RollbackMigration(backup,full,original,promoted,out note);}catch(Exception r){note="Rollback failed: "+r.Message;}}
                    result.status="ApplyFailed";result.error=e.Message+" "+note;
                    return result;
                }
            }
        }catch(Exception e){result.status="Invalid";result.error=e.Message;return result;}
    }
    public static ImportPreview PreviewImport(string json,ImportOptions options){var p=new ImportPreview();try{var s=ValidateBoundary(json,options);foreach(var g in s.Groups())p.recordCount+=g.Value.Count;p.depth=ComputeJsonDepth(json);if(s.IsReadOnly)p.warnings.Add("Schema 1 is retained read-only; automatic import/overwrite is disabled.");}catch(Exception e){p.valid=false;p.errors.Add(e.Message);}return p;}
    public static ImportPreview PreviewImport(string json){return PreviewImport(json,null);}
    public static ImportPreview PreviewImportFile(string path,ImportOptions options){try{Require(new FileInfo(path).Length<=Math.Min(MaxPackageBytes,(options??new ImportOptions()).maxSizeBytes),"Package exceeds size limit.");return PreviewImport(File.ReadAllText(path,new UTF8Encoding(false,true)),options);}catch(Exception e){return new ImportPreview{valid=false,errors=new List<string>{e.Message}};}}
    public static ImportPreview PreviewImportFile(string path){return PreviewImportFile(path,null);}
    public static bool TestPackage(string json,ImportOptions options){return PreviewImport(json,options).valid;}
    public static bool TestPackageFile(string path,ImportOptions options){return PreviewImportFile(path,options).valid;}
    public static bool ValidatePackage(string json,ImportOptions options){return TestPackage(json,options);}
    public static bool ValidatePackageFile(string path,ImportOptions options){return TestPackageFile(path,options);}
    public static ImportPreview PreviewImportPackage(string json){return PreviewImport(json);}
    public static ImportPreview PreviewImportPackage(string json,ImportOptions options){return PreviewImport(json,options);}
    Dictionary<string,IList> Groups(){return new Dictionary<string,IList>{{"Entity",entities},{"Relationship",relationships},{"Claim",claims},{"FieldProposal",proposals},{"ReviewEvent",reviews}};}
    static string RecordId(object record){Require(record!=null,"Null record.");return (string)record.GetType().GetField("id").GetValue(record);}
    static object Find(IList list,string id){foreach(object item in list)if(RecordId(item)==id)return item;return null;}
    static string Canonical(object value){var d=value as Dictionary<string,object>;if(d!=null){var keys=new List<string>(d.Keys);keys.Sort(StringComparer.Ordinal);var b=new StringBuilder("{");foreach(string k in keys)b.Append(Serializer().Serialize(k)).Append(':').Append(Canonical(d[k])).Append(',');return b.Append('}').ToString();}var a=value as IList;if(a!=null){var b=new StringBuilder("[");foreach(object v in a)b.Append(Canonical(v)).Append(',');return b.Append(']').ToString();}return Serializer().Serialize(value);}
    public static bool RecordEqual(object a,object b){return Canonical(Serializer().DeserializeObject(Serializer().Serialize(a)))==Canonical(Serializer().DeserializeObject(Serializer().Serialize(b)));}
    public static List<Conflict> DetectConflicts(DqixResearchStore existing,DqixResearchStore incoming){var result=new List<Conflict>();var groups=existing.Groups();var types=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var g in groups)foreach(object r in g.Value)types[RecordId(r)]=g.Key;foreach(var g in incoming.Groups())foreach(object r in g.Value){string oldType;Require(!types.TryGetValue(RecordId(r),out oldType)||oldType==g.Key,"Record ID cannot change type during import: "+RecordId(r));object old=Find(groups[g.Key],RecordId(r));if(old!=null&&!RecordEqual(old,r))result.Add(new Conflict{recordId=RecordId(r),recordType=g.Key,existing=old,incoming=r,reason="Semantic fields differ; explicit choice required"});}return result;}
    public static string ConflictKey(string type,string id){return type+":"+id;}
    public static ImportResult ApplyImportResolved(DqixResearchStore target,string json,Dictionary<string,bool> incomingChoices){
        var result=new ImportResult();try{
            Require(!target.IsReadOnly,"Legacy target is read-only.");var staged=FromJson(ExportJson(target));var incoming=FromJson(json);Require(!incoming.IsReadOnly,"Legacy package requires explicit read-only review; no automatic migration.");
            result.conflicts=DetectConflicts(staged,incoming);foreach(var c in result.conflicts)Require(incomingChoices!=null&&incomingChoices.ContainsKey(ConflictKey(c.recordType,c.recordId)),"Unresolved import conflict: "+c.recordId);
            var groups=staged.Groups();foreach(var g in incoming.Groups())foreach(object record in g.Value){string id=RecordId(record);var old=Find(groups[g.Key],id);if(old!=null){if(RecordEqual(old,record)){result.skippedDuplicates++;continue;}if(!incomingChoices[ConflictKey(g.Key,id)]){result.skippedDuplicates++;continue;}groups[g.Key].Remove(old);}groups[g.Key].Add(record);if(g.Key=="Claim")result.addedClaims++;else if(g.Key=="FieldProposal")result.addedProposals++;else if(g.Key=="ReviewEvent")result.addedReviews++;else if(g.Key=="Relationship")result.addedRelationships++;else result.addedEntities++;}
            ValidateWritableJson(ExportJson(staged));Replace(target,staged);
        }catch(Exception e){result.valid=false;result.errors.Add(e.Message);}return result;
    }
    public static ImportResult ApplyImport(DqixResearchStore target,string json,ImportOptions options,bool overwriteConflicts){try{var preview=PreviewImport(json,options);if(!preview.valid)return new ImportResult{valid=false,errors=preview.errors};var incoming=FromJson(json);var choices=new Dictionary<string,bool>();if(overwriteConflicts)foreach(var c in DetectConflicts(target,incoming))choices[ConflictKey(c.recordType,c.recordId)]=true;return ApplyImportResolved(target,json,choices);}catch(Exception e){return new ImportResult{valid=false,errors=new List<string>{e.Message}};}}
    public static ImportResult ApplyImport(DqixResearchStore target,string json){return ApplyImport(target,json,null,false);}
    public static ImportResult ApplyImport(DqixResearchStore target,string json,bool overwrite){return ApplyImport(target,json,null,overwrite);}
    public ImportResult ApplyImport(string json){return ApplyImport(this,json);}
    internal static void Replace(DqixResearchStore target,DqixResearchStore source){Require(!target.IsReadOnly&&!source.IsReadOnly,"Read-only research cannot be replaced.");target.entities=source.entities;target.relationships=source.relationships;target.claims=source.claims;target.proposals=source.proposals;target.reviews=source.reviews;target.metadataOnly=source.metadataOnly;target.noGameBytes=source.noGameBytes;target.exportedAt=source.exportedAt;}
    static bool Add(DqixResearchStore target,string group,object record){Require(!target.IsReadOnly,"Legacy research is read-only.");var staged=FromJson(ExportJson(target));var list=staged.Groups()[group];Require(Find(list,RecordId(record))==null,"Duplicate "+group+" id.");list.Add(Serializer().Deserialize(Serializer().Serialize(record),record.GetType()));ValidateWritableJson(ExportJson(staged));Replace(target,staged);return true;}
    public static bool AddEntity(DqixResearchStore s,Entity e){return Add(s,"Entity",e);} public bool AddEntity(Entity e){return AddEntity(this,e);}
    public static bool AddRelationship(DqixResearchStore s,Relationship r){return Add(s,"Relationship",r);} public bool AddRelationship(Relationship r){return AddRelationship(this,r);}
    public static bool AddClaim(DqixResearchStore s,Claim c){return Add(s,"Claim",c);} public bool AddClaim(Claim c){return AddClaim(this,c);}
    public static bool AddProposal(DqixResearchStore s,FieldProposal p){return Add(s,"FieldProposal",p);} public bool AddProposal(FieldProposal p){return AddProposal(this,p);}
    public static bool AddReview(DqixResearchStore s,ReviewEvent r){return Add(s,"ReviewEvent",r);} public bool AddReview(ReviewEvent r){return AddReview(this,r);}
    public static Claim FindClaim(DqixResearchStore s,string id){return (Claim)Find(s.claims,id);} public static FieldProposal FindProposal(DqixResearchStore s,string id){return (FieldProposal)Find(s.proposals,id);} public static ReviewEvent FindReview(DqixResearchStore s,string id){return (ReviewEvent)Find(s.reviews,id);}
    public bool HasClaim(string id){return FindClaim(this,id)!=null;}public bool HasProposal(string id){return FindProposal(this,id)!=null;}public bool HasReview(string id){return FindReview(this,id)!=null;}
    public static bool IsDuplicateClaim(DqixResearchStore s,string id){return s.HasClaim(id);}public static bool IsDuplicateProposal(DqixResearchStore s,string id){return s.HasProposal(id);}public static bool IsDuplicateReview(DqixResearchStore s,string id){return s.HasReview(id);}
    public static bool TryAddClaim(DqixResearchStore s,Claim c){if(s.HasClaim(c.id))return false;return AddClaim(s,c);}public static bool TryAddProposal(DqixResearchStore s,FieldProposal p){if(s.HasProposal(p.id))return false;return AddProposal(s,p);}public static bool TryAddReview(DqixResearchStore s,ReviewEvent r){if(s.HasReview(r.id))return false;return AddReview(s,r);}
    public static bool SourcePinChanged(CodeReference a,CodeReference b){return !RecordEqual(a,b);}public static bool IsStale(CodeReference a,CodeReference b){return SourcePinChanged(a,b);}
    public static void MarkStale(DqixResearchStore s,CodeReference current){Require(!s.IsReadOnly,"Legacy store is read-only.");foreach(var c in s.claims)if(SourcePinChanged(c.sourcePin,current))c.stale=true;foreach(var p in s.proposals)if(SourcePinChanged(p.codeReference,current))p.stale=true;foreach(var r in s.relationships)if(SourcePinChanged(r.sourcePin,current))r.stale=true;}
    public void MarkStale(CodeReference p){MarkStale(this,p);}public static void MarkStaleReferences(DqixResearchStore s,CodeReference p){MarkStale(s,p);}public static void UpdateStale(DqixResearchStore s,CodeReference p){MarkStale(s,p);}
    public static Dictionary<string,object> ToDictionary(DqixResearchStore s){if(s.IsReadOnly)return StrictObject(s.legacyJson,new ImportOptions());var root=new Dictionary<string,object>{{"schemaVersion",SchemaVersion},{"metadataOnly",s.metadataOnly},{"noGameBytes",s.noGameBytes},{"changeSetSchemaVersion",s.changeSetSchemaVersion},{"changeSets",s.changeSets},{"entities",s.entities},{"relationships",s.relationships},{"claims",s.claims},{"proposals",s.proposals},{"reviews",s.reviews}};if(s.exportedAt!=null)root.Add("exportedAt",s.exportedAt);return root;}
    // JavaScriptSerializer's reflection field order for plain objects is not stable
    // between calls on .NET Framework, so two exports of the same store could differ
    // only in JSON key order. The import guard compares raw JSON and would refuse a
    // valid import as changed research. Convert every object to an ordered dictionary
    // in declaration (metadata token) order before serializing, so ExportJson is
    // byte-stable for an unchanged store.
    static object Plain(object value){
        if(value==null)return null;
        var map=value as IDictionary<string,object>;
        if(map!=null){var copy=new Dictionary<string,object>();foreach(var pair in map)copy[pair.Key]=Plain(pair.Value);return copy;}
        var list=value as IList;
        if(list!=null){var copy=new List<object>();foreach(var item in list)copy.Add(Plain(item));return copy;}
        var type=value.GetType();
        if(type.IsPrimitive||value is string||value is decimal)return value;
        var fields=type.GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance);
        Array.Sort(fields,delegate(System.Reflection.FieldInfo left,System.Reflection.FieldInfo right){return left.MetadataToken.CompareTo(right.MetadataToken);});
        var result=new Dictionary<string,object>();
        foreach(var field in fields)result[field.Name]=Plain(field.GetValue(value));
        return result;
    }
    public static string ExportJson(DqixResearchStore s){return ExportJson(s,null);}public static string ExportJson(DqixResearchStore s,string path){string json=s.IsReadOnly?s.legacyJson:Serializer().Serialize(Plain(ToDictionary(s)));ValidateJson(json);if(String.IsNullOrEmpty(path))return json;WriteExport(path,json);return path;}
    public static void ValidateExportPath(string path){
        string full=Path.GetFullPath(path);Require(!full.StartsWith("\\\\",StringComparison.Ordinal)&&full.IndexOf(':',2)<0,"Normal local export path required.");
        for(string p=Path.GetDirectoryName(full);p!=null;p=Path.GetDirectoryName(p)){
            if(Directory.Exists(p)){Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Export reparse path rejected.");if(File.Exists(Path.Combine(p,"project.json"))||File.Exists(Path.Combine(p,"project.json.dqix-journal.json")))Require(full.StartsWith(Path.Combine(p,"outputs").TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"Project exports belong in outputs; exports must never write durable research.");}
        }
    }
    static void WriteExport(string path,string text){ValidateExportPath(path);path=DqixExportRules.RequireNewFile(path,"research export file name");using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] bytes=new UTF8Encoding(false,true).GetBytes(text);stream.Write(bytes,0,bytes.Length);stream.Flush(true);}}
    static void MarkdownLiteral(StringBuilder b,string value){foreach(string line in (value??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n'))b.AppendLine("    "+line);}
    public static string ExportMarkdown(DqixResearchStore s){return ExportMarkdown(s,null);}
    public static string ExportMarkdown(DqixResearchStore s,string path){
        string json=ExportJson(s);var b=new StringBuilder("# DQIX research metadata\r\n\r\nNo game bytes. Reviewed means local review, not upstream acceptance. References are claims, not independently verified proof.\r\n");
        foreach(var p in s.proposals){b.AppendLine("\r\n## Proposal\r\n");MarkdownLiteral(b,"ID: "+p.id+" | Asset: "+p.entityId+" | Name: "+p.proposedName+" | Author: "+p.author+" | State: "+p.claimState+" | Build: "+p.buildValidationStatus);MarkdownLiteral(b,p.rationale);MarkdownLiteral(b,"Reference ("+p.referenceProvenance+"): "+p.codeReference.repository+"@"+p.codeReference.commit+" "+p.codeReference.region+" "+p.codeReference.module+" "+p.codeReference.address);}
        b.AppendLine("\r\n## Local reviews\r\n");foreach(var r in s.reviews)MarkdownLiteral(b,r.id+" -> "+r.recordId+" by "+r.reviewer+" at "+r.timestamp+": "+r.rationale);
        b.AppendLine("\r\n## Complete metadata (literal JSON)\r\n");MarkdownLiteral(b,json);
        string md=b.ToString();if(String.IsNullOrEmpty(path))return md;WriteExport(path,md);return path;
    }
    public static bool IsSafeLink(string value){Uri uri;return Uri.TryCreate(value,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&String.IsNullOrEmpty(uri.UserInfo);}
    public static bool IsContainedPath(string path,string root){try{if(Path.IsPathRooted(path))return false;foreach(string part in path.Replace('/','\\').Split('\\'))if(part=="..")return false;return Path.GetFullPath(Path.Combine(root,path)).StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}catch{return false;}}
    public static List<Conflict> FindConflicts(DqixResearchStore a,DqixResearchStore b){return DetectConflicts(a,b);}public static List<Conflict> GetConflicts(DqixResearchStore a,DqixResearchStore b){return DetectConflicts(a,b);}
    public static bool PersistClaim(DqixResearchStore s,Claim c){return AddClaim(s,c);}public static bool SaveClaim(DqixResearchStore s,Claim c){return AddClaim(s,c);}public static bool RecordClaim(DqixResearchStore s,Claim c){return AddClaim(s,c);}
    public static bool PersistProposal(DqixResearchStore s,FieldProposal p){return AddProposal(s,p);}public static bool SaveProposal(DqixResearchStore s,FieldProposal p){return AddProposal(s,p);}public static bool RecordProposal(DqixResearchStore s,FieldProposal p){return AddProposal(s,p);}
    public static bool PersistReview(DqixResearchStore s,ReviewEvent r){return AddReview(s,r);}public static bool SaveReview(DqixResearchStore s,ReviewEvent r){return AddReview(s,r);}public static bool RecordReview(DqixResearchStore s,ReviewEvent r){return AddReview(s,r);}
}
