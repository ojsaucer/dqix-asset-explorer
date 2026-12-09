using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

public static class DqixPortableProject
{
    public const string ImplementationVersion = "dqix-project-storage-3";
    public const int SchemaVersion = 1;
    const string ManifestName = "dqix-backup-manifest.json";
    public sealed class ProjectInfo
    {
        public string Directory, ProjectId, DisplayName, Json;
        public int SchemaVersion;
        public string[] PendingRecovery;
        public bool WriteAllowed { get { return PendingRecovery.Length == 0; } }
    }
    static string Safe(string path) { return DqixDurableJson.SafePath(path); }
    static Dictionary<string, object> ParseProject(string json)
    {
        var p = DqixDurableJson.Parse(json); DqixDurableJson.Version(p, "project");
        Guid id;
        if (!Guid.TryParseExact(DqixDurableJson.Text(p, "projectId"), "N", out id)) throw new InvalidDataException("projectId must be a stable GUID in N format.");
        object value;
        if (!p.TryGetValue("displayName", out value) || !(value is string)) throw new InvalidDataException("displayName must be a string.");
        foreach (string field in new string[] { "createdAt", "updatedAt" })
        {
            DateTimeOffset date;
            if (!DateTimeOffset.TryParseExact(DqixDurableJson.Text(p, field), "o", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                throw new InvalidDataException("Invalid project timestamp: " + field);
        }
        if (!p.TryGetValue("portableRootRelative", out value) || !(value is bool) || !(bool)value) throw new InvalidDataException("portableRootRelative must be true.");
        // romSource is optional in v1: absent and null both mean "no source".
        if (p.TryGetValue("romSource", out value) && value != null)
        {
            if (!(value is Dictionary<string, object>)) throw new InvalidDataException("Invalid project field: romSource");
            ValidateRomSource((Dictionary<string, object>)value);
        }
        if (!p.TryGetValue("decompReference", out value) || (value != null && !(value is Dictionary<string, object>))) throw new InvalidDataException("Invalid/missing project field: decompReference");
        return p; // Unknown fields are retained by dictionary serialization.
    }
    // Shape-only strict romSource validation. Reparse/containment is environment
    // state and is enforced wherever a project directory is known (OpenProject,
    // status, set/reconnect) through ResolveProjectRelativePath.
    static void ValidateRomSource(Dictionary<string, object> source)
    {
        foreach (string key in source.Keys)
            if (key != "kind" && key != "relativePath" && key != "fullHash" && key != "sizeBytes" && key != "connected")
                throw new InvalidDataException("Unknown romSource field: " + key);
        string kind = DqixDurableJson.Text(source, "kind");
        if (kind != "external-link" && kind != "owned-copy") throw new InvalidDataException("romSource.kind must be external-link or owned-copy.");
        ValidateRelativePathShape(DqixDurableJson.Text(source, "relativePath"), "romSource.relativePath");
        if (!DqixDurableJson.IsHash(DqixDurableJson.Text(source, "fullHash"))) throw new InvalidDataException("romSource.fullHash must be lowercase 64-hex SHA256.");
        object size;
        if (!source.TryGetValue("sizeBytes", out size) || (!(size is int) && !(size is long)) || Convert.ToInt64(size, CultureInfo.InvariantCulture) < 0) throw new InvalidDataException("romSource.sizeBytes must be a non-negative integer.");
        object connected;
        if (!source.TryGetValue("connected", out connected) || !(connected is bool)) throw new InvalidDataException("romSource.connected must be boolean.");
    }
    // Shared static path rules: rooted/UNC/drive/device syntax, '.'/'..'/empty
    // segments, ':' segments, trailing dot/space and reserved device names are
    // rejected. Reparse escapes are rejected at resolution time by SafePath.
    public static string ValidateRelativePathShape(string relativePath, string field)
    {
        if (String.IsNullOrWhiteSpace(relativePath)) throw new InvalidDataException(field + " must be a non-empty relative path.");
        if (relativePath.IndexOf('\0') >= 0) throw new InvalidDataException(field + " must not contain NUL.");
        if (relativePath.StartsWith("\\\\", StringComparison.Ordinal) || relativePath.StartsWith("//", StringComparison.Ordinal) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException(field + " must not be rooted/absolute: " + relativePath);
        foreach (string part in relativePath.Split(new char[] { '\\', '/' }))
        {
            if (part.Length == 0 || part == "." || part == "..") throw new InvalidDataException(field + " has an empty/traversal segment: " + relativePath);
            if (part.IndexOf(':') >= 0) throw new InvalidDataException(field + " must not contain drive/stream syntax: " + part);
            if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)) throw new InvalidDataException(field + " has a trailing dot/space alias: " + part);
            string device = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (device == "CON" || device == "PRN" || device == "AUX" || device == "NUL" || (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)) && device[3] >= '0' && device[3] <= '9'))
                throw new InvalidDataException(field + " uses a reserved device name: " + part);
        }
        return relativePath;
    }
    // Resolves a stored project-relative path: shape rules first, then the shared
    // traversal/containment/reparse rules in DqixDurableJson.Relative.
    public static string ResolveProjectRelativePath(string projectDirectory, string relativePath)
    {
        ValidateRelativePathShape(relativePath, "romSource.relativePath");
        return DqixDurableJson.Relative(projectDirectory, relativePath);
    }
    static Dictionary<string, object> ParseProject(string json, string directory)
    {
        var p = ParseProject(json);
        object value;
        if (p.TryGetValue("romSource", out value) && value != null)
            ResolveProjectRelativePath(directory, (string)((Dictionary<string, object>)value)["relativePath"]);
        return p;
    }
    public static void ValidateProjectJson(string json) { ParseProject(json); }
    public static ProjectInfo OpenProject(string directory)
    {
        directory = Safe(directory);
        string projectPath=Path.Combine(directory,"project.json");
        if(!File.Exists(projectPath) && File.Exists(Safe(projectPath+".dqix-journal.json")))throw new IOException("Project manifest has a pending JSON transaction; inspect/recover before open: "+projectPath+".dqix-journal.json");
        string json = DqixDurableJson.ReadText(projectPath);
        var p = ParseProject(json, directory);
        foreach (string child in new string[] { "research", "generated", "outputs" })
            if (!System.IO.Directory.Exists(Safe(Path.Combine(directory, child)))) throw new InvalidDataException("Incomplete project: missing " + child);
        var pending = new List<string>();
        ScanPending(directory, pending);
        pending.AddRange(FindRestoreRecovery(directory));
        return new ProjectInfo { Directory=directory, ProjectId=(string)p["projectId"], DisplayName=(string)p["displayName"], Json=json, SchemaVersion=1, PendingRecovery=pending.ToArray() };
    }
    static void ScanPending(string directory, List<string> result)
    {
        Safe(directory);
        foreach (string file in System.IO.Directory.GetFiles(directory))
            if (file.EndsWith(".dqix-journal.json", StringComparison.OrdinalIgnoreCase)) result.Add(Safe(file));
        foreach (string child in System.IO.Directory.GetDirectories(directory)) ScanPending(child, result);
    }
    public static string ReadProjectSchemaVersion(string directory) { return OpenProject(directory).SchemaVersion.ToString(CultureInfo.InvariantCulture); }
    public static string CreatePortableRoot(string path)
    {
        string root = Safe(path);
        // Validate existing versioned root metadata before creating any directories.
        foreach (string name in new string[] { "mode.json", "settings.json" })
            if (File.Exists(Path.Combine(root, name))) DqixDurableJson.Version(DqixDurableJson.Parse(DqixDurableJson.ReadText(Path.Combine(root, name))), name);
        System.IO.Directory.CreateDirectory(root);
        foreach (string child in new string[] { "app", "reference-index", "projects", "diagnostics" }) System.IO.Directory.CreateDirectory(Safe(Path.Combine(root, child)));
        if (!File.Exists(Path.Combine(root, "mode.json"))) DqixDurableJson.WriteNew(Path.Combine(root, "mode.json"), "{\"portable\":true,\"schemaVersion\":1}");
        if (!File.Exists(Path.Combine(root, "settings.json"))) DqixDurableJson.WriteNew(Path.Combine(root, "settings.json"), "{\"schemaVersion\":1}");
        return root;
    }
    public static bool IsWritable(string path)
    {
        string probe = null;
        try { probe = Safe(Path.Combine(path, ".dqix-write-test-" + Guid.NewGuid().ToString("N"))); DqixDurableJson.WriteNew(probe, "probe"); File.Delete(probe); return true; }
        catch { return false; }
    }
    public static long FreeSpaceBytes(string path)
    { try { return new DriveInfo(Path.GetPathRoot(Safe(path))).AvailableFreeSpace; } catch { return -1; } }
    public static string CreateProject(string root, string displayName)
    {
        string id = Guid.NewGuid().ToString("N"), directory = Safe(Path.Combine(root, "projects", id));
        if (System.IO.Directory.Exists(directory)) throw new IOException("Project destination exists.");
        System.IO.Directory.CreateDirectory(directory);
        foreach (string child in new string[] { "research", "generated", "outputs" }) System.IO.Directory.CreateDirectory(Path.Combine(directory, child));
        string now = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        var p = new Dictionary<string, object> { {"schemaVersion",1},{"projectId",id},{"displayName",displayName ?? ""},{"createdAt",now},{"updatedAt",now},{"portableRootRelative",true},{"romSource",null},{"decompReference",null} };
        string json = DqixDurableJson.Serialize(p); ValidateProjectJson(json); DqixDurableJson.WriteNew(Path.Combine(directory, "project.json"), json);
        return id;
    }
    public static string ResolveRelative(string root, string relativePath) { return DqixDurableJson.Relative(root, relativePath); }
    public static bool ValidateRomSourceHash(string expected, string actual)
    { return !String.IsNullOrEmpty(expected) && !String.IsNullOrEmpty(actual) && String.Equals(expected, actual, StringComparison.OrdinalIgnoreCase); }

    // Read-only source status. Never trusts the persisted "connected" flag, the
    // file name or extension, or the size alone: identity is the full SHA256.
    public sealed class ProjectSourceStatus
    {
        public bool Connected;
        // True only for an in-memory external reconnect accepted by the open
        // research session. Never serialized; project.json has no such field.
        public bool SessionOnly;
        public string Reason, Message, ProjectDirectory, Kind, RelativePath, ResolvedPath, ExpectedHash, ActualHash;
        public long ExpectedBytes = -1, ActualBytes = -1;
    }
    // Session-only reconnect outcome. SessionPath lives in memory; callers persist
    // an inside-project source through SetProjectRomSource, never through reconnect.
    public sealed class ProjectReconnectResult
    {
        public bool Accepted;
        public string Reason, Message, ProjectDirectory, StoredRelativePath, SessionPath, ExpectedHash, ActualHash;
        public long ExpectedBytes = -1, ActualBytes = -1;
        public bool InsideProject;
    }
    static void HashFile(string path, out string hash, out long bytes)
    {
        hash = null; bytes = -1;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            // Length and digest come from the same handle so a replaced same-size
            // file cannot present inconsistent metadata in one evaluation.
            bytes = stream.Length;
            hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
    public static ProjectSourceStatus GetProjectSourceStatus(string projectDirectory)
    {
        projectDirectory = Safe(projectDirectory);
        string json = DqixDurableJson.ReadText(Path.Combine(projectDirectory, "project.json"));
        var p = ParseProject(json);
        var status = new ProjectSourceStatus { ProjectDirectory = projectDirectory, Connected = false, Reason = "no-source", Message = "Project has no ROM source recorded." };
        object value;
        if (!p.TryGetValue("romSource", out value) || value == null) return status;
        var source = (Dictionary<string, object>)value;
        status.Kind = (string)source["kind"];
        status.RelativePath = (string)source["relativePath"];
        status.ExpectedHash = (string)source["fullHash"];
        status.ExpectedBytes = Convert.ToInt64(source["sizeBytes"], CultureInfo.InvariantCulture);
        try { status.ResolvedPath = ResolveProjectRelativePath(projectDirectory, status.RelativePath); }
        catch (Exception error) { status.Reason = "unsafe-path"; status.Message = "Source path is unsafe/escaping: " + error.Message; return status; }
        string actualHash = null; long actualBytes = -1;
        try { HashFile(status.ResolvedPath, out actualHash, out actualBytes); }
        catch (FileNotFoundException) { status.Reason = "missing"; status.Message = "Source file is missing: " + status.RelativePath; return status; }
        catch (DirectoryNotFoundException) { status.Reason = "missing"; status.Message = "Source file is missing: " + status.RelativePath; return status; }
        catch (IOException) { status.Reason = "unreadable"; status.Message = "Source file could not be read (locked or unavailable)."; return status; }
        catch (UnauthorizedAccessException) { status.Reason = "unreadable"; status.Message = "Source file could not be read (denied or locked)."; return status; }
        status.ActualHash = actualHash; status.ActualBytes = actualBytes;
        if (actualBytes != status.ExpectedBytes) { status.Reason = "size-mismatch"; status.Message = "Source size differs from the stored identity."; return status; }
        if (!String.Equals(actualHash, status.ExpectedHash, StringComparison.Ordinal)) { status.Reason = "hash-mismatch"; status.Message = "Source full SHA256 differs from the stored identity."; return status; }
        status.Connected = true; status.Reason = "connected"; status.Message = "Source matches the stored full-hash identity.";
        return status;
    }
    // Verifies the file against the caller-supplied identity and only then persists
    // through the existing transactional save. Nothing is written on any mismatch.
    public static void SetProjectRomSource(ProjectLease lease, string kind, string relativePath, string fullHash, long sizeBytes)
    {
        if (lease == null) throw new ArgumentNullException("lease");
        lease.EnsureOwnership();
        ProjectInfo project = OpenProject(lease.ProjectDirectory);
        if (!project.WriteAllowed) throw new IOException("Project has pending recovery records; setting a source is blocked.");
        if (kind != "external-link" && kind != "owned-copy") throw new InvalidDataException("romSource.kind must be external-link or owned-copy.");
        if (!DqixDurableJson.IsHash(fullHash)) throw new InvalidDataException("romSource.fullHash must be lowercase 64-hex SHA256.");
        if (sizeBytes < 0) throw new InvalidDataException("romSource.sizeBytes must be a non-negative integer.");
        string resolved = ResolveProjectRelativePath(project.Directory, relativePath);
        if (!DqixDurableJson.Inside(resolved, project.Directory)) throw new InvalidDataException("romSource.relativePath must stay inside the project directory.");
        if (!File.Exists(resolved)) throw new FileNotFoundException("ROM source file not found: " + relativePath);
        string actualHash = null; long actualBytes = -1;
        HashFile(resolved, out actualHash, out actualBytes);
        if (actualBytes != sizeBytes) throw new InvalidDataException("ROM source size differs from the supplied identity; no write performed.");
        if (!String.Equals(actualHash, fullHash, StringComparison.Ordinal)) throw new InvalidDataException("ROM source full hash differs from the supplied identity; no write performed.");
        var p = DqixDurableJson.Parse(project.Json);
        p["romSource"] = new Dictionary<string, object> { {"kind", kind}, {"relativePath", relativePath}, {"fullHash", fullHash}, {"sizeBytes", sizeBytes}, {"connected", true} };
        p["updatedAt"] = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        SaveProject(lease, DqixDurableJson.Serialize(p), null, false);
    }
    public static void ClearProjectRomSource(ProjectLease lease)
    {
        if (lease == null) throw new ArgumentNullException("lease");
        lease.EnsureOwnership();
        ProjectInfo project = OpenProject(lease.ProjectDirectory);
        if (!project.WriteAllowed) throw new IOException("Project has pending recovery records; clearing a source is blocked.");
        var p = DqixDurableJson.Parse(project.Json);
        p["romSource"] = null;
        p["updatedAt"] = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        SaveProject(lease, DqixDurableJson.Serialize(p), null, false);
    }
    // Resolves a caller-supplied file reparse-safely and accepts it only when its
    // full SHA256 and length equal the stored identity. Persists nothing: an
    // out-of-project path can never become a project-relative field.
    public static ProjectReconnectResult ReconnectProjectRomSource(string projectDirectory, string explicitPath)
    {
        projectDirectory = Safe(projectDirectory);
        string json = DqixDurableJson.ReadText(Path.Combine(projectDirectory, "project.json"));
        var p = ParseProject(json);
        var result = new ProjectReconnectResult { ProjectDirectory = projectDirectory, Accepted = false };
        object value;
        if (!p.TryGetValue("romSource", out value) || value == null) { result.Reason = "no-source"; result.Message = "Project has no stored ROM source identity to reconnect."; return result; }
        var source = (Dictionary<string, object>)value;
        result.StoredRelativePath = (string)source["relativePath"];
        result.ExpectedHash = (string)source["fullHash"];
        result.ExpectedBytes = Convert.ToInt64(source["sizeBytes"], CultureInfo.InvariantCulture);
        if (String.IsNullOrWhiteSpace(explicitPath) || !Path.IsPathRooted(explicitPath)) { result.Reason = "unsafe-path"; result.Message = "Explicit source path must be an absolute local path (never CWD-dependent)."; return result; }
        string resolved = null;
        try { resolved = Safe(explicitPath); }
        catch (Exception error) { result.Reason = "unsafe-path"; result.Message = "Explicit source path is unsafe: " + error.Message; return result; }
        string actualHash = null; long actualBytes = -1;
        try { HashFile(resolved, out actualHash, out actualBytes); }
        catch (FileNotFoundException) { result.Reason = "missing"; result.Message = "Explicit source file is missing."; return result; }
        catch (DirectoryNotFoundException) { result.Reason = "missing"; result.Message = "Explicit source file is missing."; return result; }
        catch (IOException) { result.Reason = "unreadable"; result.Message = "Explicit source file could not be read (locked or unavailable)."; return result; }
        catch (UnauthorizedAccessException) { result.Reason = "unreadable"; result.Message = "Explicit source file could not be read (denied or locked)."; return result; }
        result.ActualHash = actualHash; result.ActualBytes = actualBytes;
        result.InsideProject = DqixDurableJson.Inside(resolved, projectDirectory);
        if (actualBytes != result.ExpectedBytes) { result.Reason = "size-mismatch"; result.Message = "Explicit source size differs from the stored identity."; return result; }
        if (!String.Equals(actualHash, result.ExpectedHash, StringComparison.Ordinal)) { result.Reason = "hash-mismatch"; result.Message = "Explicit source full SHA256 differs from the stored identity."; return result; }
        result.Accepted = true; result.Reason = "connected"; result.SessionPath = resolved;
        result.Message = result.InsideProject ? "Reconnected to the project-relative source for this session only." : "Reconnected to an external source for this session only; no path persisted.";
        return result;
    }
    public static ProjectReconnectResult ReconnectProjectRomSource(ProjectLease lease, string explicitPath)
    {
        if (lease == null) throw new ArgumentNullException("lease");
        lease.EnsureOwnership();
        return ReconnectProjectRomSource(lease.ProjectDirectory, explicitPath);
    }

    // The external gate remains stable while a restore renames the project.
    // A gate file's existence is never used as proof that a writer is alive.
    static string GatePath(string directory)
    {
        directory = Safe(directory).TrimEnd('\\');
        string parent = Path.GetDirectoryName(directory);
        if (String.IsNullOrEmpty(parent)) throw new IOException("Project must have a parent directory.");
        return Safe(Path.Combine(parent, ".dqix-project-" + Path.GetFileName(directory) + ".guard"));
    }
    public sealed class ProjectLease : IDisposable
    {
        FileStream gate, record;
        readonly string expected;
        public readonly string ProjectDirectory, LockPath, Token, ProjectId;
        internal ProjectLease(string directory, string id, FileStream gate, FileStream record, string token, string expected)
        { ProjectDirectory=directory; ProjectId=id; LockPath=Path.Combine(directory,"project.lock"); this.gate=gate; this.record=record; Token=token; this.expected=expected; }
        public void EnsureOwnership()
        {
            if (gate == null || record == null) throw new IOException("Project lease is not active.");
            record.Position=0; byte[] bytes=new byte[record.Length]; int offset=0, count;
            while (offset < bytes.Length && (count=record.Read(bytes,offset,bytes.Length-offset)) > 0) offset+=count;
            if (System.Text.Encoding.UTF8.GetString(bytes) != expected) throw new IOException("Project lock ownership changed; record is retained.");
        }
        public void Release(string token)
        {
            if (token != Token) throw new IOException("Cannot release another owner's project lock.");
            EnsureOwnership(); CloseRecord(); gate.Dispose(); gate=null;
        }
        internal void CloseRecord() { if (record != null) { record.Dispose(); record=null; } }
        public void Dispose()
        {
            if (gate == null) return;
            // The record is kernel-protected against write/delete while owned.
            // DeleteOnClose removes precisely this file, not a newly opened path.
            try { if (record != null) EnsureOwnership(); }
            finally { CloseRecord(); gate.Dispose(); gate=null; }
        }
    }
    public static ProjectLease AcquireLock(string directory) { return AcquireLock(directory, false); }
    public static ProjectLease AcquireLock(string directory, bool recoverStale)
    {
        ProjectInfo project=OpenProject(directory); directory=project.Directory;
        var gate=new FileStream(GatePath(directory),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        FileStream record=null;
        try
        {
            string path=Safe(Path.Combine(directory,"project.lock"));
            if (File.Exists(path))
            {
                if (!recoverStale) throw new IOException("Existing project lock requires explicit stale-owner inspection/recovery.");
                var old=DqixDurableJson.Parse(DqixDurableJson.ReadText(path)); DqixDurableJson.Version(old,"lock");
                if (DqixDurableJson.Text(old,"kind")!="dqix-project-lock" || DqixDurableJson.Text(old,"projectId")!=project.ProjectId || DqixDurableJson.Text(old,"machine")!=Environment.MachineName) throw new IOException("Unknown lock ownership; retained without removal.");
                Guid oldToken; if (!Guid.TryParseExact(DqixDurableJson.Text(old,"token"),"N",out oldToken)) throw new IOException("Corrupt lock token; retained.");
                object pid; DateTimeOffset start;
                if (!old.TryGetValue("processId",out pid) || !(pid is int) || (int)pid<=0 || !DateTimeOffset.TryParseExact(DqixDurableJson.Text(old,"processStartUtc"),"o",CultureInfo.InvariantCulture,DateTimeStyles.None,out start)) throw new IOException("Corrupt lock owner; retained.");
                Process owner=null;
                try { owner=Process.GetProcessById((int)pid); }
                catch (ArgumentException) { }
                if (owner!=null)
                {
                    using(owner) {
                        // Inability to inspect a live PID is not proof of staleness.
                        if (owner.StartTime.ToUniversalTime().Ticks==start.UtcDateTime.Ticks) throw new IOException("Project is locked by a live process.");
                    }
                }
                File.Move(path,Safe(path+".stale-"+Guid.NewGuid().ToString("N")));
            }
            string token=Guid.NewGuid().ToString("N");
            var current=new Dictionary<string,object> { {"schemaVersion",1},{"kind","dqix-project-lock"},{"projectId",project.ProjectId},{"token",token},{"machine",Environment.MachineName},{"processId",Process.GetCurrentProcess().Id},{"processStartUtc",new DateTimeOffset(Process.GetCurrentProcess().StartTime.ToUniversalTime()).ToString("o",CultureInfo.InvariantCulture)} };
            string text=DqixDurableJson.Serialize(current);
            record=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,4096,FileOptions.DeleteOnClose);
            byte[] bytes=System.Text.Encoding.UTF8.GetBytes(text); record.Write(bytes,0,bytes.Length); record.Flush(true);
            return new ProjectLease(directory,project.ProjectId,gate,record,token,text);
        }
        catch { if(record!=null)record.Dispose(); gate.Dispose(); throw; }
    }
    public static string SaveProject(string directory, string json)
    {
        directory=Safe(directory);
        var candidate=ParseProject(json,directory); ProjectInfo current=OpenProject(directory);
        if(!current.WriteAllowed || (string)candidate["projectId"]!=current.ProjectId)throw new InvalidDataException("Project has pending recovery or a different identity; no writes performed.");
        using(var lease=AcquireLock(directory)) return SaveProject(lease,json,null,false);
    }
    public static string SaveProject(ProjectLease lease, string json, Action<string> fault, bool journaledRename)
    {
        lease.EnsureOwnership(); ProjectInfo project=OpenProject(lease.ProjectDirectory);
        if (!project.WriteAllowed) throw new IOException("Project has pending recovery records; saving is blocked.");
        Action<string> validate=delegate(string value) { var p=ParseProject(value,project.Directory); if ((string)p["projectId"]!=lease.ProjectId) throw new InvalidDataException("Project identity cannot change on save."); };
        return DqixDurableJson.Write(Path.Combine(project.Directory,"project.json"),json,validate,fault,journaledRename);
    }
    public static string WriteResearchJson(ProjectLease lease, string relativePath, string json, Action<string> validate, Action<string> fault, bool journaledRename)
    {
        lease.EnsureOwnership(); ProjectInfo p=OpenProject(lease.ProjectDirectory);
        if(!p.WriteAllowed)throw new IOException("Project has pending recovery; research save is blocked.");
        string path=ResolveRelative(p.Directory,relativePath);
        if(!DqixDurableJson.Inside(path,Path.Combine(p.Directory,"research")))throw new IOException("Research JSON must remain inside project research directory.");
        return DqixDurableJson.Write(path,json,validate,fault,journaledRename);
    }
    public static DqixDurableJson.RecoveryInfo RecoverResearchJson(ProjectLease lease, string relativePath, Action<string> validate)
    {
        lease.EnsureOwnership(); string path=ResolveRelative(lease.ProjectDirectory,relativePath);
        if(!DqixDurableJson.Inside(path,Path.Combine(lease.ProjectDirectory,"research")))throw new IOException("Research recovery must remain inside project research directory.");
        return DqixDurableJson.Recover(path,validate);
    }
    public static ProjectInfo RecoverProjectManifest(string directory)
    {
        directory=Safe(directory); string path=Path.Combine(directory,"project.json");
        var initial=DqixDurableJson.Inspect(path);
        if(initial==null)return OpenProject(directory);
        if(initial.State=="Ambiguous" || initial.State=="UncommittedCreate")throw new IOException("No unambiguous recognized project manifest to recover; retain all evidence.");
        Action<string> validate=delegate(string value){ ParseProject(value,directory); };
        validate(DqixDurableJson.ReadText(File.Exists(path)?path:initial.Previous));
        foreach(string child in new string[]{"research","generated","outputs"})if(!System.IO.Directory.Exists(Safe(Path.Combine(directory,child))))throw new IOException("Incomplete project layout; recovery evidence retained.");
        using(var gate=new FileStream(GatePath(directory),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            if(File.Exists(Safe(Path.Combine(directory,"project.lock"))))throw new IOException("Project lock ownership is unresolved; manifest recovery is blocked.");
            DqixDurableJson.Recover(path,validate); return OpenProject(directory);
        }
    }

    static bool Skip(string relative)
    { return relative==ManifestName || relative=="project.lock"; }
    static void Walk(string root, string directory, List<Dictionary<string,object>> files, List<string> directories)
    {
        Safe(directory);
        foreach(string file in System.IO.Directory.GetFiles(directory))
        {
            string full=Safe(file), relative=full.Substring(root.TrimEnd('\\').Length+1);
            if(Skip(relative))continue;
            files.Add(new Dictionary<string,object>{{"path",relative},{"bytes",new FileInfo(full).Length},{"sha256",DqixDurableJson.Hash(full)}});
            if(files.Count>100000)throw new IOException("Snapshot file count exceeds bound.");
        }
        foreach(string child in System.IO.Directory.GetDirectories(directory))
        { string full=Safe(child); directories.Add(full.Substring(root.TrimEnd('\\').Length+1)); Walk(root,full,files,directories); }
    }
    static Dictionary<string,object> Inventory(string root, string projectId)
    {
        root=Safe(root).TrimEnd('\\'); var files=new List<Dictionary<string,object>>(); var directories=new List<string>(); Walk(root,root,files,directories);
        files.Sort(delegate(Dictionary<string,object>a,Dictionary<string,object>b){return StringComparer.Ordinal.Compare((string)a["path"],(string)b["path"]);}); directories.Sort(StringComparer.Ordinal);
        return new Dictionary<string,object>{{"schemaVersion",1},{"kind","dqix-project-snapshot"},{"projectId",projectId},{"files",files},{"directories",directories}};
    }
    static string TreeHash(string root, string projectId) { return DqixDurableJson.HashText(DqixDurableJson.Serialize(Inventory(root,projectId))); }
    public static string[] FindRestoreRecovery(string targetDirectory)
    {
        targetDirectory=Safe(targetDirectory).TrimEnd('\\'); string parent=Path.GetDirectoryName(targetDirectory);
        if(parent==null || !System.IO.Directory.Exists(parent))return new string[0];
        var result=new List<string>();
        foreach(string path in System.IO.Directory.GetFiles(parent,Path.GetFileName(targetDirectory)+".restore-*.json"))result.Add(Safe(path));
        result.Sort(StringComparer.Ordinal); return result.ToArray();
    }
    static string ValidateSnapshot(string directory)
    {
        ProjectInfo project=OpenProject(directory);
        if(!project.WriteAllowed)throw new IOException("Snapshot contains pending transactions.");
        string manifest=Path.Combine(project.Directory,ManifestName);
        var m=DqixDurableJson.Parse(DqixDurableJson.ReadText(manifest)); DqixDurableJson.Version(m,"snapshot");
        if(DqixDurableJson.Text(m,"kind")!="dqix-project-snapshot" || DqixDurableJson.Text(m,"projectId")!=project.ProjectId)throw new InvalidDataException("Snapshot identity differs.");
        // Comparing normalized actual output enforces exact files, directories,
        // hashes, sizes and relative paths, including missing/extra members.
        var actualManifest=Inventory(directory,project.ProjectId);
        string actual=DqixDurableJson.Serialize(actualManifest);
        // Dictionary key order is not a JSON contract; compare fields structurally.
        if(!ManifestEquals(m,actualManifest))throw new InvalidDataException("Snapshot checksum/file/directory manifest differs.");
        return DqixDurableJson.HashText(actual);
    }
    static bool ManifestEquals(Dictionary<string,object> a, Dictionary<string,object> b)
    {
        var files=a.ContainsKey("files") ? a["files"] as IList : null; var dirs=a.ContainsKey("directories") ? a["directories"] as IList : null;
        var actualFiles=(List<Dictionary<string,object>>)b["files"]; var actualDirs=(List<string>)b["directories"];
        if(files==null || dirs==null || files.Count!=actualFiles.Count || dirs.Count!=actualDirs.Count)return false;
        var byPath=new Dictionary<string,Dictionary<string,object>>(StringComparer.Ordinal);
        foreach(object item in files) { var f=item as Dictionary<string,object>; if(f==null)return false; string path=DqixDurableJson.Text(f,"path"); if(byPath.ContainsKey(path))return false; byPath.Add(path,f); }
        foreach(var f in actualFiles) {
            Dictionary<string,object> saved;
            if(!byPath.TryGetValue((string)f["path"],out saved) || DqixDurableJson.Text(saved,"sha256")!=(string)f["sha256"] || !saved.ContainsKey("bytes") || (!(saved["bytes"] is int) && !(saved["bytes"] is long)) || Convert.ToInt64(saved["bytes"],CultureInfo.InvariantCulture)<0 || Convert.ToInt64(saved["bytes"],CultureInfo.InvariantCulture)!=(long)f["bytes"])return false;
        }
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(object d in dirs)if(!(d is string) || !seen.Add((string)d))return false;
        foreach(string d in actualDirs)if(!seen.Contains(d))return false;
        return true;
    }
    static void CopyTree(string source, string target)
    { CopyTree(source,target,true); }
    static void CopyTree(string source, string target, bool root)
    {
        Safe(source); System.IO.Directory.CreateDirectory(Safe(target));
        foreach(string f in System.IO.Directory.GetFiles(source)) if(!root || (Path.GetFileName(f)!="project.lock" && Path.GetFileName(f)!=ManifestName)) DqixDurableJson.CopyNew(f,Path.Combine(target,Path.GetFileName(f)));
        foreach(string d in System.IO.Directory.GetDirectories(source))CopyTree(Safe(d),Path.Combine(target,Path.GetFileName(d)),false);
    }
    static void NoOverlap(string a, string b)
    { if(DqixDurableJson.Inside(a,b) || DqixDurableJson.Inside(b,a))throw new IOException("Project/snapshot paths must not overlap or nest."); }
    public static string BackupProject(string directory, string backupRoot)
    { return BackupProject(directory,backupRoot,null); }
    public static string BackupProject(string directory, string backupRoot, Action<string> fault)
    {
        ProjectInfo p=OpenProject(directory); backupRoot=Safe(backupRoot); NoOverlap(p.Directory,backupRoot);
        if(!p.WriteAllowed)throw new IOException("Resolve pending project recovery before backup.");
        using(var lease=AcquireLock(directory))
        {
            var manifest=Inventory(p.Directory,p.ProjectId); string before=DqixDurableJson.HashText(DqixDurableJson.Serialize(manifest));
            System.IO.Directory.CreateDirectory(backupRoot);
            string id=Guid.NewGuid().ToString("N"), stage=Path.Combine(backupRoot,".snapshot-"+id+".partial"), final=Path.Combine(backupRoot,p.ProjectId+"-"+id);
            if(System.IO.Directory.Exists(stage) || File.Exists(stage) || System.IO.Directory.Exists(final) || File.Exists(final))throw new IOException("Snapshot paths must be fresh.");
            DqixDurableJson.Fault(fault,"before-backup-copy"); CopyTree(p.Directory,stage); DqixDurableJson.Fault(fault,"after-backup-copy");
            DqixDurableJson.WriteNew(Path.Combine(stage,ManifestName),DqixDurableJson.Serialize(manifest));
            if(ValidateSnapshot(stage)!=before || TreeHash(p.Directory,p.ProjectId)!=before)throw new IOException("Project changed during snapshot; partial snapshot retained.");
            DqixDurableJson.Fault(fault,"before-backup-publish"); System.IO.Directory.Move(Safe(stage),Safe(final)); DqixDurableJson.Fault(fault,"after-backup-publish");
            return final;
        }
    }
    public sealed class RestoreInfo
    { public string Target, Journal, Stage, Previous, TransactionId, ProjectId, OldHash, NewHash, State; }
    public static void RestoreProject(string backupDir, string targetDir) { RestoreProject(backupDir,targetDir,null); }
    public static RestoreInfo RestoreProject(string backupDir, string targetDir, Action<string> fault)
    {
        backupDir=Safe(backupDir); targetDir=Safe(targetDir).TrimEnd('\\'); NoOverlap(backupDir,targetDir);
        string newHash=ValidateSnapshot(backupDir); ProjectInfo source=OpenProject(backupDir);
        if(FindRestoreRecovery(targetDir).Length!=0)throw new IOException("Unresolved restore already exists; inspect/recover it before starting another restore.");
        ProjectInfo old=System.IO.Directory.Exists(targetDir)?OpenProject(targetDir):null;
        if(old!=null && (!old.WriteAllowed || old.ProjectId!=source.ProjectId))throw new IOException("Restore target must be the same recognized project without pending recovery.");
        string parent=Path.GetDirectoryName(targetDir); if(!System.IO.Directory.Exists(parent))throw new IOException("Restore parent must exist.");
        // Existing targets acquire the same external writer gate as every save.
        ProjectLease lease=old==null?null:AcquireLock(targetDir); FileStream freshGate=null;
        try
        {
            if(lease==null)freshGate=new FileStream(GatePath(targetDir),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            else if(lease.ProjectId!=source.ProjectId)throw new IOException("Restore target identity changed before ownership was acquired.");
            if(FindRestoreRecovery(targetDir).Length!=0)throw new IOException("Another restore needs recovery.");
            string id=Guid.NewGuid().ToString("N"), leaf=Path.GetFileName(targetDir);
            var info=new RestoreInfo { Target=targetDir,Journal=targetDir+".restore-"+id+".json",Stage=targetDir+".stage-"+id,Previous=targetDir+".previous-"+id,TransactionId=id,ProjectId=source.ProjectId,OldHash=old==null?null:TreeHash(targetDir,old.ProjectId),NewHash=newHash };
            if(System.IO.Directory.Exists(info.Stage) || File.Exists(info.Stage) || System.IO.Directory.Exists(info.Previous) || File.Exists(info.Previous))throw new IOException("Restore staging paths must be fresh.");
            var j=new Dictionary<string,object>{{"schemaVersion",1},{"kind","dqix-project-restore"},{"transactionId",id},{"targetName",leaf},{"projectId",source.ProjectId},{"oldHash",info.OldHash},{"newHash",newHash}};
            DqixDurableJson.Fault(fault,"before-restore-journal"); DqixDurableJson.WriteNew(info.Journal,DqixDurableJson.Serialize(j));
            try
            {
                DqixDurableJson.Fault(fault,"after-restore-journal"); DqixDurableJson.Fault(fault,"before-restore-copy"); CopyTree(backupDir,info.Stage);
                DqixDurableJson.CopyNew(Path.Combine(backupDir,ManifestName),Path.Combine(info.Stage,ManifestName));
                if(ValidateSnapshot(info.Stage)!=newHash)throw new IOException("Staged snapshot changed.");
                DqixDurableJson.Fault(fault,"after-restore-copy");
                if(lease!=null) { lease.EnsureOwnership(); lease.CloseRecord(); }
                if(old!=null) { if(TreeHash(targetDir,old.ProjectId)!=info.OldHash)throw new IOException("Restore target changed."); DqixDurableJson.Fault(fault,"before-target-retain"); System.IO.Directory.Move(Safe(targetDir),Safe(info.Previous)); DqixDurableJson.Fault(fault,"after-target-retain"); }
                DqixDurableJson.Fault(fault,"before-stage-install"); System.IO.Directory.Move(Safe(info.Stage),Safe(targetDir)); DqixDurableJson.Fault(fault,"after-stage-install");
                if(TreeHash(targetDir,source.ProjectId)!=newHash)throw new IOException("Installed snapshot changed.");
                DqixDurableJson.Fault(fault,"before-restore-complete"); File.Move(Safe(info.Journal),Safe(info.Journal+".resolved")); DqixDurableJson.Fault(fault,"after-restore-complete");
                info.State="CommittedNew"; return info; // Previous project deliberately retained.
            }
            catch(Exception error)
            {
                error.Data["RecoveryJournal"]=info.Journal; error.Data["PreviousProject"]=info.Previous;
                if(old!=null && !System.IO.Directory.Exists(targetDir) && System.IO.Directory.Exists(info.Previous))
                {
                    try { DqixDurableJson.Fault(fault,"before-rollback"); if(TreeHash(info.Previous,old.ProjectId)!=info.OldHash)throw new IOException("Retained original changed."); System.IO.Directory.Move(Safe(info.Previous),Safe(targetDir)); DqixDurableJson.Fault(fault,"after-rollback"); }
                    catch(Exception rollback) { error.Data["RollbackError"]=rollback.ToString(); }
                }
                throw; // No recursive deletion, even when rollback itself fails.
            }
        }
        finally { if(lease!=null)lease.Dispose(); if(freshGate!=null)freshGate.Dispose(); }
    }
    public static RestoreInfo InspectRestore(string journalPath)
    {
        journalPath=Safe(journalPath); var j=DqixDurableJson.Parse(DqixDurableJson.ReadText(journalPath)); DqixDurableJson.Version(j,"restore");
        string id=DqixDurableJson.Text(j,"transactionId"), name=DqixDurableJson.Text(j,"targetName"); Guid guid;
        if(DqixDurableJson.Text(j,"kind")!="dqix-project-restore" || !Guid.TryParseExact(id,"N",out guid) || guid.ToString("N")!=id || Path.GetFileName(name)!=name || name=="." || name=="..")throw new InvalidDataException("Invalid restore journal identity.");
        string target=Safe(Path.Combine(Path.GetDirectoryName(journalPath),name));
        if(!String.Equals(journalPath,target+".restore-"+id+".json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Restore journal path differs.");
        string projectId=DqixDurableJson.Text(j,"projectId"), newHash=DqixDurableJson.Text(j,"newHash"), oldHash=j.ContainsKey("oldHash")?j["oldHash"] as string:null;
        if(!Guid.TryParseExact(projectId,"N",out guid) || !j.ContainsKey("oldHash") || (j["oldHash"]!=null && oldHash==null) || !DqixDurableJson.IsHash(newHash) || (oldHash!=null&&!DqixDurableJson.IsHash(oldHash)))throw new InvalidDataException("Invalid restore journal hashes.");
        var info=new RestoreInfo { Target=target,Journal=journalPath,Stage=Safe(target+".stage-"+id),Previous=Safe(target+".previous-"+id),TransactionId=id,ProjectId=projectId,NewHash=newHash,OldHash=oldHash,State="Ambiguous" };
        if(System.IO.Directory.Exists(target)) { string hash=TreeHash(target,projectId); if(hash==oldHash)info.State="OriginalIntact"; else if(hash==newHash)info.State="CommittedNew"; }
        else if(oldHash!=null && System.IO.Directory.Exists(info.Previous) && TreeHash(info.Previous,projectId)==oldHash)info.State="OriginalRetained";
        else if(oldHash==null)info.State="UncommittedCreate";
        if(info.State=="CommittedNew" && oldHash!=null && (!System.IO.Directory.Exists(info.Previous) || TreeHash(info.Previous,projectId)!=oldHash))info.State="Ambiguous";
        return info;
    }
    public static RestoreInfo RecoverRestore(string journalPath)
    { return RecoverRestore(journalPath,null); }
    public static RestoreInfo RecoverRestore(string journalPath, Action<string> fault)
    {
        RestoreInfo initial=InspectRestore(journalPath);
        using(var gate=new FileStream(GatePath(initial.Target),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            RestoreInfo info=InspectRestore(journalPath);
            if(info.State=="Ambiguous")throw new IOException("Ambiguous restore; retain all directories and journal. Nothing replaced.");
            if(info.State=="OriginalRetained")
            { OpenProject(info.Previous); DqixDurableJson.Fault(fault,"before-recovery-rename"); System.IO.Directory.Move(Safe(info.Previous),Safe(info.Target)); DqixDurableJson.Fault(fault,"after-recovery-rename"); }
            if(System.IO.Directory.Exists(info.Target))OpenProject(info.Target);
            DqixDurableJson.Fault(fault,"before-recovery-complete"); File.Move(Safe(info.Journal),Safe(info.Journal+".resolved")); DqixDurableJson.Fault(fault,"after-recovery-complete");
            return info;
        }
    }
}
