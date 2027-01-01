using System;
using Dqix.Data;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Media3D;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
public sealed class DqixModelOptions
{
    public string Workspace, CacheDirectory;
    // Optional frozen helper/converter root for validation. Asset paths always remain under Workspace.
    // Null preserves the normal working-tree startup and verification behaviour.
    public string CodeDirectory;
    // The verified converter, already resolved by startup: beside the application, in the workspace
    // Runtime folder, or in the folder a single-file bundle extracted itself into. Null keeps the
    // source-tree rule (beside the code directory).
    public string ConverterPath;
    // Where the helper sources actually are for a single-file package: the workspace Runtime
    // folder that startup materialized. Null keeps the source-tree rule (beside the code directory).
    public string CodeFolder;
    public readonly List<string> PreviewProtectedDirectories = new List<string>();
    public readonly Dictionary<string, string> HelperHashes = new Dictionary<string, string>(StringComparer.Ordinal);
    // A single-file build has no helper sources beside it. The compiled app then binds its own build
    // identity instead: the module id, the assembly version and the runtime version. Startup fills this;
    // the counts below treat both dictionaries as one identity.
    public readonly Dictionary<string, string> CompiledIdentity = new Dictionary<string, string>(StringComparer.Ordinal);
}
// Identity for an animation member: the source path relative to the workspace, the
// container chain above it, and the member's native kind. The leaf name stays a display
// label only - two containers routinely hold a clip with the same file name, and naming a
// row after the leaf made those two clips one indistinguishable row.
//
// This sits beside the model index rather than beside DqixResourceIdentity because several
// suites compile the model helper set on its own, without the All Files helper.
public static class DqixAnimationIdentity
{
    public const string UnknownNative = "(none)";
    public static string Relative(string workspace, string inventoryPath)
    {
        if (String.IsNullOrEmpty(inventoryPath)) return "";
        string path = inventoryPath.Replace('/', '\\');
        if (!String.IsNullOrEmpty(workspace))
        {
            string root = Path.GetFullPath(workspace).TrimEnd('\\');
            if (path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) path = path.Substring(root.Length + 1);
            else if (String.Equals(path.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase)) path = "";
        }
        return path.TrimStart('\\');
    }
    // Container chain: the directory segments above the file, outermost first.
    public static string Ancestry(string relativePath)
    {
        if (String.IsNullOrEmpty(relativePath)) return "";
        int cut = relativePath.LastIndexOf('\\');
        return cut <= 0 ? "" : relativePath.Substring(0, cut);
    }
    public static DqixAnimationMember Create(string workspace, string inventoryPath, string localPath, string kind,
        string hash, long bytes, uint zoneMask, int zoneSlot)
    {
        DqixAnimationMember member = new DqixAnimationMember();
        member.Path = localPath;
        member.SHA256 = hash;
        member.Name = Path.GetFileName(inventoryPath);
        member.Identity = Relative(workspace, inventoryPath);
        member.Ancestry = Ancestry(member.Identity);
        member.NativeId = String.IsNullOrEmpty(kind) ? UnknownNative : kind;
        member.Bytes = bytes;
        member.Kind = kind;
        member.ZoneMask = zoneMask;
        member.ZoneSlot = zoneSlot;
        return member;
    }
    // Order by identity, never by leaf: the leaf is not unique.
    public static string SortKey(DqixAnimationMember member)
    {
        if (member == null) return "";
        return String.IsNullOrEmpty(member.Identity) ? member.Name : member.Identity;
    }
    public static int DuplicateLeafCount(IEnumerable<DqixAnimationMember> members)
    {
        if (members == null) return 0;
        int duplicates = 0;
        foreach (var group in members.Where(m => m != null).GroupBy(m => m.Name ?? "", StringComparer.Ordinal))
            if (group.Count() > 1) duplicates++;
        return duplicates;
    }
    public static string DescribeList(IEnumerable<DqixAnimationMember> members)
    {
        int count = members == null ? 0 : members.Count();
        return count + " animation member(s); " + DuplicateLeafCount(members) + " duplicated file name(s).";
    }
}
public sealed class DqixAnimationMember
{
    public string Path;      // local absolute source path
    public string SHA256;    // inventory hash, lowercase hex
    public string Name;      // leaf file name (display label only; not an identity)
    public string Identity;  // workspace-relative source path: the resource identity
    public string Ancestry;  // container chain above the file, '\\' separated
    public string NativeId;  // native clip kind (nsbca/nsbta/nsbma/nsbtp) or "(none)"
    public long Bytes;       // inventory byte length
    public string Kind;      // "nsbca" (skeletal), "nsbta" (material/UV SRT), or "nsbtp" (pattern)
    public uint ZoneMask;    // game flag mask for this clip kind (0x1 BCA0, 0x4 BTA0, 0x8 BTP0); 0 when unclassified
    public int ZoneSlot = -2; // game animation slot; -2 when unclassified (-1 is the real BCFG package slot)
    // Wrapped clips are replayed from their exact .mon source at load time, including cache hits.
    // SHA256/Bytes still identify the decoded animation, not the enclosing archive.
    public string SourceSHA256, WrapperChain, Source;
}
public sealed class DqixModelContext
{
    public string Id, Source, OriginalId, SourcePath, SourceSHA256, NativePath, NativeSHA256, WrapperChain, InventorySHA256;
    // True for a file the user opened from outside the library: its path is absolute and it is read
    // directly, with the same hash check, instead of through the library's workspace binding.
    public bool Loose;
    public string VerifiedSourceRelationship { get; internal set; }
    public string IndexError, LastDisposition = "Indexed; geometry not yet verified";
    // Cached catalog-group name for the Models filter; computed from catalog records or the
    // catalog's existing source rules, never from a new filename guess.
    public string CatalogGroup;
    public readonly List<DqixAnimationMember> Animations = new List<DqixAnimationMember>();          // BCA0 skeletal clips
    public readonly List<DqixAnimationMember> MaterialAnimations = new List<DqixAnimationMember>();   // BTA0 material/UV SRT
    public readonly List<DqixAnimationMember> ColourAnimations = new List<DqixAnimationMember>();     // BMA0 colour/material
    public readonly List<DqixAnimationMember> PatternAnimations = new List<DqixAnimationMember>();    // BTP0 pattern frames
    public int WithheldAnimations, WithheldModels;
    public int WithheldMaterialAnimations, WithheldColourAnimations, WithheldPatternAnimations;
    public string AnimationBinding, AnimationIndexWarning;
    internal readonly List<DqixCatalogRow> Records = new List<DqixCatalogRow>();
    public readonly HashSet<string> AssetIds = new HashSet<string>(StringComparer.Ordinal);
    public override string ToString()
    {
        string state = LastDisposition.StartsWith("Unavailable", StringComparison.Ordinal) ? "Preview unavailable" :
            LastDisposition.StartsWith("Verified", StringComparison.Ordinal) ? "Preview only" : "Not loaded";
        return Source + " [" + state + "]";
    }
}
public sealed class DqixModelIndex
{
    public readonly List<DqixModelContext> Contexts = new List<DqixModelContext>();
    // Pure animation libraries (containers holding BCA0 members but no BMD0 model). Exposed for the
    // opt-in cross-container (tentative) attachment path. Same-container libraries are already attached
    // to their model and are not listed here.
    public readonly List<DqixAnimationLibrary> AnimationLibraries = new List<DqixAnimationLibrary>();
    public int AdmittedOccurrenceRows, MetadataRowsResolved, InventoryRows;
    public string InventorySHA256;
}

public sealed class DqixAnimationLibrary
{
    public string Parent;   // container id
    public string Source;    // container source path (for display/provenance)
    public readonly List<DqixAnimationMember> Members = new List<DqixAnimationMember>();
    public int MemberCount { get { return Members.Count; } }
    public long TotalBytes { get { long t = 0; foreach (var m in Members) t += m.Bytes; return t; } }
}

// Phase 4 (basic): read-only BCFG (animation package script) name extractor. BCFG is the game's
// authoritative animation package (mask 0x10, slot -1, Object3D::LoadType0AnimationPackageFromBCFGScript).
// Full timing/looping decode is NOT performed; only the embedded clip names and count are extracted
// for diagnostic/pairing use. The binary layout: u32 at +0 (section count), u32 at +4 (name table offset),
// u32 at +8 (data size), u32 at +12 (clip count); clip names are null/0xFF-terminated ASCII at +nameTableOffset.
public static class DqixBcfgReader
{
    public static int ReadClipCount(byte[] b)
    {
        if (b == null || b.Length < 16) throw new InvalidDataException("BCFG too small.");
        int n = BitConverter.ToInt32(b, 12);
        if (n < 0 || n > 256) throw new InvalidDataException("BCFG clip count limit.");
        return n;
    }
    public static int ReadNameTableOffset(byte[] b)
    {
        if (b == null || b.Length < 16) throw new InvalidDataException("BCFG too small.");
        int o = BitConverter.ToInt32(b, 4);
        if (o < 0 || o >= b.Length) throw new InvalidDataException("BCFG name table offset out of range.");
        return o;
    }
    public static List<string> ReadClipNames(byte[] b)
    {
        if (b == null || b.Length < 16) throw new InvalidDataException("BCFG too small.");
        int offset = BitConverter.ToInt32(b, 4);
        int count = BitConverter.ToInt32(b, 12);
        if (offset < 0 || offset >= b.Length) throw new InvalidDataException("BCFG name table offset out of range.");
        if (count < 0 || count > 256) throw new InvalidDataException("BCFG clip count limit.");
        var names = new List<string>();
        int pos = offset;
        while (names.Count < count && pos < b.Length)
        {
            while (pos < b.Length && (b[pos] == 0 || b[pos] == 0xFF)) pos++;
            if (pos >= b.Length) break;
            int start = pos;
            while (pos < b.Length && b[pos] != 0 && b[pos] != 0xFF) pos++;
            if (pos > start)
            {
                string name = Encoding.ASCII.GetString(b, start, pos - start);
                if (name.Length > 0 && name.All(c => c >= 32 && c < 127)) names.Add(name);
            }
            while (pos < b.Length && (b[pos] == 0 || b[pos] == 0xFF)) pos++;
        }
        return names;
    }
}
// A single-model monster package may split idle/model data (.cchr) and battle motions (.cmot)
// across compressed sibling NARCs. Membership is proved by bytes in one .mon, not by stem matching.
public static class DqixMonsterAnimations
{
    public sealed class Package
    {
        public int Models;
        public readonly HashSet<string> ModelSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<DqixAnimationMember> Members = new List<DqixAnimationMember>();
    }
    static void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string Step(DqixAssetContainers.Member member)
    {
        return "|{\"Type\":\"NARC\",\"Index\":" + member.Index + ",\"Offset\":" + member.Offset + ",\"Length\":" + member.Length + "}";
    }
    static List<DqixAssetContainers.Member> Narc(byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Check(bytes.Length >= 16 && bytes.Length <= 16777216 && BitConverter.ToUInt16(bytes, 6) == 0x100,
            "Monster animation NARC version/size limit.");
        var members = DqixAssetContainers.ReadNarc(bytes);
        Check(members.Count <= 4096, "Monster animation NARC member limit.");
        // Use the production wrapper verifier as well as the structural reader (version, blocks, ranges).
        if (members.Count > 0) DqixModelResources.NarcMember(bytes, members[0].Index, members[0].Offset, members[0].Length);
        return members;
    }
    static byte[] Unwrap(byte[] bytes, ref string chain, CancellationToken token)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x10)
        {
            bytes = DqixModelResources.Lz10(bytes, token);
            chain += "|{\"Type\":\"LZ10\"}";
        }
        return bytes;
    }
    public static Package Read(byte[] source, string path, string sourceName, IEnumerable<string> archiveHashes, CancellationToken token)
    {
        Check(source != null && source.Length <= 16777216, "Monster package size limit.");
        var wanted = new HashSet<string>(archiveHashes, StringComparer.OrdinalIgnoreCase);
        Check(wanted.Count >= 1 && wanted.Count <= 16, "Monster character/motion archive count limit.");
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new Package();
        string sourceHash = DqixAssetContainers.Hash(source);
        long totalBytes = 0;
        foreach (var outer in Narc(source, token))
        {
            token.ThrowIfCancellationRequested();
            string archiveHash = DqixAssetContainers.Hash(outer.Data);
            if (!wanted.Contains(archiveHash)) continue; // .bact is not animation geometry and is never guessed/decompressed.
            Check(found.Add(archiveHash), "Ambiguous duplicate monster character/motion archive.");
            string chain = Step(outer);
            var archive = Unwrap(outer.Data, ref chain, token);
            totalBytes += archive.Length;
            Check(totalBytes <= 33554432, "Monster decoded animation package byte limit.");
            Check(DqixAssetContainers.Signature(archive) == "NARC", "Monster character/motion resource is not a NARC.");
            foreach (var inner in Narc(archive, token))
            {
                token.ThrowIfCancellationRequested();
                // BCFG's section count can also start with 0x10; it is not an LZ header.
                if (inner.Data.Length >= 20 && BitConverter.ToUInt32(inner.Data, 16) == 0x01010064) continue;
                string memberChain = chain + Step(inner);
                var payload = Unwrap(inner.Data, ref memberChain, token);
                totalBytes += payload.Length;
                Check(totalBytes <= 33554432, "Monster decoded animation package byte limit.");
                string signature = DqixAssetContainers.Signature(payload);
                if (signature == "BMD0")
                {
                    result.Models++;
                    result.ModelSources.Add(archiveHash + "|" + DqixAssetContainers.Hash(payload));
                    continue;
                }
                string kind = signature == "BCA0" ? "nsbca" : signature == "BTA0" ? "nsbta" :
                    signature == "BMA0" ? "nsbma" : signature == "BTP0" ? "nsbtp" : null;
                if (kind == null) continue;
                Check(payload.Length >= 16 && payload.Length <= 4194304 && result.Members.Count < 128,
                    "Monster animation member size/count limit.");
                uint mask; int slot;
                DqixModelResources.DqixZoneObjectResources.TryDescribeExtension(kind, out mask, out slot);
                result.Members.Add(new DqixAnimationMember {
                    Path = path, SourceSHA256 = sourceHash, WrapperChain = memberChain,
                    Source = sourceName + " > archive[" + outer.Index.ToString("D4") + "] > member[" + inner.Index.ToString("D4") + "]",
                    SHA256 = DqixAssetContainers.Hash(payload), Bytes = payload.Length, Kind = kind, ZoneMask = mask, ZoneSlot = slot,
                    Name = "archive-" + outer.Index.ToString("D4") + "-member-" + inner.Index.ToString("D4") + "." + kind
                });
            }
        }
        Check(found.SetEquals(wanted), "Monster motion archive is not an exact member of its indexed .mon package.");
        return result;
    }
}

// Opt-in diagnostics for one model-cache staging incident. Disabled unless the process supplies a
// trace path; logging, ACL inspection and filesystem watchers stay off in ordinary runs.
public static class DqixModelCacheTrace
{
    static readonly object Gate = new object();
    static readonly List<FileSystemWatcher> Watchers = new List<FileSystemWatcher>();
    static readonly HashSet<string> WatchedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static string TracePath { get { return Environment.GetEnvironmentVariable("DQIX_MODEL_CACHE_TRACE"); } }
    public static bool Enabled { get { return !String.IsNullOrEmpty(TracePath); } }
    static string Stamp() { return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + " pid=" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture); }
    public static void Log(string step, string path, string detail)
    {
        string output = TracePath;
        if (String.IsNullOrEmpty(output)) return;
        try { lock (Gate) File.AppendAllText(output, Stamp() + " step=" + step + " path=" + (path ?? "") + " " + (detail ?? "") + Environment.NewLine, Encoding.UTF8); }
        catch (Exception) { }
    }
    public static void Exception(string step, string path, string cache, string workspace, Exception error)
    {
        if (!Enabled) return;
        Log(step, path, "EXCEPTION_TYPE=" + (error == null ? "(null)" : error.GetType().FullName) +
            " HRESULT=" + (error == null ? "(null)" : "0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture)) +
            " MESSAGE=" + (error == null ? "(null)" : error.Message) + " STACK=" + (error == null ? "(null)" : error.ToString().Replace("\r", "\\r").Replace("\n", "\\n")));
        Snapshot("failure-state.staging", path, cache, workspace);
        string target = ExceptionPath(error == null ? null : error.Message);
        if (!String.IsNullOrEmpty(target) && !String.Equals(target, path, StringComparison.OrdinalIgnoreCase))
            Snapshot("failure-state.exception-target", target, cache, workspace);
    }
    static string ExceptionPath(string message)
    {
        if (String.IsNullOrEmpty(message)) return null;
        int start = message.IndexOf("file '", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += 6; int end = message.IndexOf('\'', start);
        return end > start ? message.Substring(start, end - start) : null;
    }
    public static void Around(string step, string path, string cache, string workspace, Action action)
    {
        Log(step + ".begin", path, "");
        try { action(); Log(step + ".ok", path, ""); }
        catch (Exception error) { Exception(step + ".failed", path, cache, workspace, error); throw; }
    }
    public static void MovePendingToCache(string source, string destination, string cache, string workspace, long pendingCreatedTicks)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            double ageMs = (Stopwatch.GetTimestamp() - pendingCreatedTicks) * 1000.0 / Stopwatch.Frequency;
            Log("promote-pending.move.begin", source, "call=Directory.Move(source,destination) destination=" + destination + " attempt=" + attempt.ToString(CultureInfo.InvariantCulture) + " pendingAgeMs=" + ageMs.ToString("0.###", CultureInfo.InvariantCulture));
            try
            {
                Directory.Move(source, destination);
                ageMs = (Stopwatch.GetTimestamp() - pendingCreatedTicks) * 1000.0 / Stopwatch.Frequency;
                Log("promote-pending.move.ok", destination, "call=Directory.Move(source,destination) source=" + source + " attempt=" + attempt.ToString(CultureInfo.InvariantCulture) + " pendingAgeMs=" + ageMs.ToString("0.###", CultureInfo.InvariantCulture));
                return;
            }
            catch (Exception error)
            {
                ageMs = (Stopwatch.GetTimestamp() - pendingCreatedTicks) * 1000.0 / Stopwatch.Frequency;
                Exception("promote-pending.move.failed", source, cache, workspace, error);
                Log("promote-pending.move.failure-timing", source, "call=Directory.Move(source,destination) destination=" + destination + " attempt=" + attempt.ToString(CultureInfo.InvariantCulture) + " pendingAgeMs=" + ageMs.ToString("0.###", CultureInfo.InvariantCulture));
                bool transientDenied = (error is IOException || error is UnauthorizedAccessException)
                    && (error.HResult == unchecked((int)0x80070005) || error.HResult == unchecked((int)0x80070020) || error.HResult == unchecked((int)0x80070021));
                if (!transientDenied || attempt == 2) throw;
                Log("promote-pending.move.retry", source, "call=Directory.Move(source,destination) delayMs=40 hresult=0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture));
                Thread.Sleep(40);
            }
        }
    }
    static bool Exists(string path) { try { return !String.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path)); } catch { return false; } }
    static string Attributes(string path)
    {
        try { return Directory.Exists(path) ? "directory " + File.GetAttributes(path).ToString() : File.Exists(path) ? "file " + File.GetAttributes(path).ToString() : "missing"; }
        catch (Exception error) { return "error " + error.GetType().FullName + " 0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture) + " " + error.Message; }
    }
    static string Icacls(string path)
    {
        if (String.IsNullOrEmpty(path)) return "(empty path)";
        try
        {
            var start = new ProcessStartInfo("icacls.exe", "\"" + path.Replace("\"", "") + "\"");
            start.UseShellExecute = false; start.CreateNoWindow = true; start.RedirectStandardOutput = true; start.RedirectStandardError = true;
            using (Process process = Process.Start(start))
            {
                string stdout = process.StandardOutput.ReadToEnd(), stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(5000)) { try { process.Kill(); } catch { } return "(icacls timed out)"; }
                return "exit=" + process.ExitCode.ToString(CultureInfo.InvariantCulture) + " stdout=" + stdout.Replace("\r", "\\r").Replace("\n", "\\n") + " stderr=" + stderr.Replace("\r", "\\r").Replace("\n", "\\n");
            }
        }
        catch (Exception error) { return "error " + error.GetType().FullName + " 0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture) + " " + error.Message; }
    }
    public static void Snapshot(string step, string path, string cache, string workspace)
    {
        if (!Enabled) return;
        string parent = String.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
        string cacheParent = String.IsNullOrEmpty(cache) ? null : Path.GetDirectoryName(cache);
        string cacheGrandparent = String.IsNullOrEmpty(cacheParent) ? null : Path.GetDirectoryName(cacheParent);
        string[] values = new string[] { path, parent, cache, cacheParent, cacheGrandparent, workspace, String.IsNullOrEmpty(workspace) ? null : Path.Combine(workspace, "VIEWER_USER_DATA") };
        foreach (string value in values.Distinct(StringComparer.OrdinalIgnoreCase))
            Log(step, value, "exists=" + Exists(value) + " attributes=" + Attributes(value));
        Log(step + ".icacls.cache", cache, Icacls(cache));
        Log(step + ".icacls.parent1", cacheParent, Icacls(cacheParent));
        Log(step + ".icacls.parent2", cacheGrandparent, Icacls(cacheGrandparent));
        Log(step + ".exact-kind", path, "file=" + File.Exists(path) + " directory=" + Directory.Exists(path));
    }
    public static void Watch(string path, string label, bool recursive)
    {
        if (!Enabled || String.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
        try
        {
            string full = Path.GetFullPath(path);
            lock (Gate) if (!WatchedPaths.Add(full)) return;
            var watcher = new FileSystemWatcher(path); watcher.IncludeSubdirectories = recursive;
            watcher.NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName | NotifyFilters.Attributes;
            watcher.InternalBufferSize = 32768;
            FileSystemEventHandler changed = delegate(object sender, FileSystemEventArgs args)
            {
                string target = args.FullPath ?? "";
                if (target.IndexOf("VIEWER_USER_DATA", StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf("model-cache", StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf("pending-", StringComparison.OrdinalIgnoreCase) >= 0)
                    Log("watch." + label + "." + args.ChangeType, target, "");
            };
            RenamedEventHandler renamed = delegate(object sender, RenamedEventArgs args)
            {
                string target = args.FullPath ?? "";
                if (target.IndexOf("VIEWER_USER_DATA", StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf("model-cache", StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf("pending-", StringComparison.OrdinalIgnoreCase) >= 0)
                    Log("watch." + label + ".Renamed", target, "old=" + (args.OldFullPath ?? ""));
            };
            watcher.Created += changed; watcher.Changed += changed; watcher.Deleted += changed; watcher.Renamed += renamed;
            watcher.Error += delegate(object sender, ErrorEventArgs args) { Exception("watch.error." + label, path, null, null, args.GetException()); };
            watcher.EnableRaisingEvents = true;
            lock (Gate) Watchers.Add(watcher);
            Log("watch.start." + label, path, "recursive=" + recursive);
        }
        catch (Exception error) { Exception("watch.start.failed." + label, path, null, null, error); }
    }
}

public sealed class DqixModelResult
{
    public DqixModelMesh Mesh;
    public string ContextId, CacheKey, CacheDirectory, Provenance, Disposition;
    public bool CacheHit;
    // Texture-bound parts only. A native material with no admitted texture binding is a separate flat-colour
    // part and is counted by FlatColorMaterials, never here, so existing coverage assertions stay truthful.
    public int TexturedMaterials;
    public int FlatColorMaterials;
        public int AttachedAnimations;
    // Staged same-container BCA inputs for which the converter emitted no clip (for example a
    // single-frame BCA apicula cannot represent). The model still loads; no clip is guessed.
    public int UnavailableAnimations;
    public string AnimationDisposition;
    // Set only when the native-first shared-core entry point falls back to Apicula for this resource.
    public string NativeFallbackReason;
    // Phase 2: cross-container (tentative) members attached, if any. Null/empty when none.
    public List<DqixAnimationMember> CrossContainerAnimations;
}

// One production texture binding resolved for export (OBJ/glTF). The pixels are the exact decoded
// texels the production binding chose and Address is the same native texture transform the preview
// applies. Null Pixels with FlatColor means a native flat material colour; null Pixels without
// FlatColor means no binding, and Reason names why.
public enum DqixExportAlphaMode { Opaque, Mask, Blend, Hidden }

// Shared export rule: the exported material's transparency must match the preview's alpha pass.
// Binary (0/255) texture alpha exports as glTF MASK cutout; partial alpha blends; fully opaque
// textures stay opaque; NativeAlpha 0 hides a drawable part unless every visible material in the
// model is hidden at rest (the preview's ignore-alpha fallback then draws it opaque). NativeAlpha
// 1..30 scales alpha only with real alpha evidence, as in DqixModelRasterizer.NativeOpacityEvidence.
public static class DqixExportMaterialAlpha
{
    public static void TextureStats(byte[] rgba, out bool anyAlpha, out bool partialAlpha, out bool zeroAlpha)
    {
        anyAlpha = partialAlpha = zeroAlpha = false;
        if (rgba == null) return;
        for (int i = 3; i < rgba.Length; i += 4)
        {
            int a = rgba[i];
            if (a >= 255) continue;
            anyAlpha = true;
            if (a == 0) zeroAlpha = true; else partialAlpha = true;
        }
    }

    public static void TextureFileStats(string path, out bool anyAlpha, out bool partialAlpha, out bool zeroAlpha)
    {
        anyAlpha = partialAlpha = zeroAlpha = false;
        try
        {
            DqixModelTexture texture = DqixModelTexture.FromFile(path);
            TextureStats(texture.Pixels, out anyAlpha, out partialAlpha, out zeroAlpha);
        }
        catch (Exception) { }
    }

    public static string Name(DqixExportAlphaMode mode)
    {
        if (mode == DqixExportAlphaMode.Mask) return "mask";
        if (mode == DqixExportAlphaMode.Blend) return "blend";
        if (mode == DqixExportAlphaMode.Hidden) return "hidden";
        return "opaque";
    }

    public static DqixExportAlphaMode Classify(bool missingTexture, bool flatColor, int nativeAlpha, bool alphaEvidence,
        bool anyAlpha, bool partialAlpha, bool zeroAlpha, bool allHiddenAtRest, out double factor)
    {
        factor = 1.0;
        if (missingTexture) return DqixExportAlphaMode.Opaque;
        if (nativeAlpha <= 0)
        {
            if (allHiddenAtRest) { factor = 1.0; return DqixExportAlphaMode.Opaque; }
            factor = 0.0; return DqixExportAlphaMode.Hidden;
        }
        if (flatColor)
        {
            if (alphaEvidence && nativeAlpha < 31) { factor = nativeAlpha / 31.0; return DqixExportAlphaMode.Blend; }
            return DqixExportAlphaMode.Opaque;
        }
        if (nativeAlpha < 31)
        {
            if (!alphaEvidence) return DqixExportAlphaMode.Opaque;
            factor = nativeAlpha / 31.0; return DqixExportAlphaMode.Blend;
        }
        if (!anyAlpha) return DqixExportAlphaMode.Opaque;
        if (partialAlpha) return DqixExportAlphaMode.Blend;
        if (zeroAlpha) return DqixExportAlphaMode.Mask;
        return DqixExportAlphaMode.Opaque;
    }
}

public sealed class DqixModelExportTexture : IDisposable
{
    public int Model = -1, Material = -1;
    public int BindingCandidateCount;
    public string MaterialName, TextureName, PaletteName, AssetId, Provenance, ContentSHA256, Reason, Disposition;
    public string ChosenBankIdentity;
    public bool Textured, Alpha, NativeTexture, FlatColor, DoubleSided;
    public int FlatR, FlatG, FlatB, NativeAlpha = 31;
    public int Width, Height;
    public DqixModelResources.Addressing Address;
    public Bitmap Pixels;
    public void Dispose() { if (Pixels != null) { Pixels.Dispose(); Pixels = null; } }
}

public sealed class DqixModelResources
{
    // Focused regression seam for the optional cache-directory timestamp. Null in every normal run.
    internal static Action<string> CacheTimestampForTest;
    public const string Version = "dqix-model-cache-13-proved-same-container-banks";
    public const string ConverterSHA256 = "b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8";
    public const string Limitations = "STATIC/REST DEFAULT with same-container skeletal clips and same-container material (BTA0) UV SRT / pattern (BTP0) frame animation: bind-neutral rest pose, geometric normals, diffuse lighting, two-sided surfaces. " +
        "Attached clips are same-container evidence only (including compressed character/battle-motion archives within one monster .mon package; apicula --all-animations for skeletal; native decode for material/pattern), sampled at source rate with smooth SRT interpolation by default for skeletal (stepped mode optional), not certified game-time assignment. " +
        "Cross-container attachment is available only as an opt-in, tentative path (user-selected library; not certified game-time assignment). " +
        "Pattern (BTP0) frame textures are extracted natively and swapped per frame; material (BTA0) UV SRT is applied per frame. " +
        "No DS lighting/alpha/culling equivalence, equipped-player assembly or replacement/export. Nonunit skin weights are normalized per vertex (up to 5 influences). " +
        "NSBMA (BMA0) colour/material animation decoded natively per frame. Nonunit skinning is unavailable.";
    public sealed class Metadata
    {
        public string SourceSHA256, DecodedRelativePath, DecodedSHA256, PaletteSHA256, PaletteDecodedRelativePath;
        public string TextureNameBytes, PaletteNameBytes, WrapperChain;
        public int TextureEntryIndex, PaletteEntryIndex, TextureBlockOffset, PixelOffset, PaletteOffset, Width, Height, DSFormat;
        public bool VerifiedRawMaterialContext;
        public int PaletteBlockOffset, ModelBlockOffset, ModelIndex, MaterialIndex;
        public DqixRawMaterialContext.Proof OriginalIndexProof;
    }
    public sealed class Addressing
    {
        public uint Parameters, Mask;
        // Verified native material colour words read from the same SHA256-checked native byte array:
        // +0x04 DIF_AMB (diffuse bits 0-14, default-vertex-color bit 15, ambient bits 16-30),
        // +0x08 SPE_EMI (specular bits 0-14, shininess bit 15, emission bits 16-30),
        // +0x0C POLYGON_ATTR (alpha bits 16-20, back-render bit 6, front-render bit 7).
        public uint DiffuseAmbient, SpecularEmission, PolygonAttr;
        public int Offset, Width, Height;
        // True when this textureless native material is resolved to its native diffuse colour instead of being
        // rejected. FlatR/FlatG/FlatB are the DS RGB555 diffuse channels expanded to 8-bit for display.
        public bool FlatColor;
        public int FlatR, FlatG, FlatB;
        // Exact native identity of the material this addressing was read from. Block/ModelInBlock mirror the
        // StaticMaterialBinding fields so addresses stay matched to the correct model even when several MDL0
        // blocks each restart their model index at zero.
        public int Block, ModelInBlock, Material;
        public string MaterialName, ModelName;
        public string ConverterMaterialName, ConverterModelName, UnsupportedReason;
        public byte[] MaterialNameBytes, ModelNameBytes;
        public int CallbackType, Flags, ScaleX = 4096, ScaleY = 4096, TranslateX, TranslateY;
        public double UMultiplier = 1, VMultiplier = 1, UOffset, VOffset;
        public bool TransformResolved;
        public bool RepeatS { get { return (Parameters & (1u << 16)) != 0; } }
        public bool RepeatT { get { return (Parameters & (1u << 17)) != 0; } }
        public bool MirrorS { get { return (Parameters & (1u << 18)) != 0; } }
        public bool MirrorT { get { return (Parameters & (1u << 19)) != 0; } }
        public int WrapS { get { return DqixModelRasterizer.WrapMode(RepeatS, MirrorS); } }
        public int WrapT { get { return DqixModelRasterizer.WrapMode(RepeatT, MirrorT); } }
        public string S { get { return WrapS == 33071 ? "clamp" : WrapS == 33648 ? "mirror" : "repeat"; } }
        public string T { get { return WrapT == 33071 ? "clamp" : WrapT == 33648 ? "mirror" : "repeat"; } }
    }
    public sealed class FileIdentity { public string Path, SHA256; public long Bytes; }
    public sealed class Receipt
    {
        public string Key, Version, NativeSHA256, ConverterSHA256, Provenance;
        public List<FileIdentity> Files = new List<FileIdentity>();
    }
    private sealed class Binding
    {
        public int Material, BindingCandidateCount;
        // Global ordinal of the native model within this resource (0 for single-model files). -1 when only
        // ordinal geometry exists and no native model ordinal could be proven.
        public int Model;
        public string ModelName;
        public string AssetId, PNGPath, PNGHash, Reason, TextureName, PaletteName, ChosenBankIdentity;
        // Set when the texels came from another archive in the build, found by unique name. The part
        // stays textured and the report says which bank supplied the pixels.
        public string ExternalBank;
        public bool Alpha;
        // A textureless material resolved to its native diffuse colour: FlatColor=true, Pixels=null and the
        // truthful native Reason is retained. NativeAlpha and DoubleSided record the native polygon attributes.
        public bool FlatColor, DoubleSided;
        // Set when the pixels came from the opened file's own TEX0, because no admitted library row exists for it.
        public bool NativeTexture;
        // Fallback binding provenance (own TEX0, sibling bank, area chain, unique-name fallback) and a hash
        // of the bound pixels, so the preview cache key changes when the bank content changes.
        public string TextureOrigin, TextureContentHash;
        public int FlatR, FlatG, FlatB, NativeAlpha = 31;
        public Addressing Address;
        public Bitmap Pixels;
    }
    sealed class GameRuleCache
    {
        public DqixNsbmdModel Resolved;
        public bool Attempted;
        public string Error;
    }
    // A same-container BMD0 identity: the container (Parent column) that holds the model member, its local path
    // and its inventory SHA256. Exactly one of these may match a context for same-container animation evidence.
    private sealed class AnimationCandidate { public string Parent, Path, SHA256; }
    private readonly DqixViewerLibrary library;
    private readonly DqixModelOptions options;
    private readonly string workspace, codeDirectory, cache, tool, codeIdentity;
    private bool privateCacheChecked;
    private string verifiedHelpers;
    public IEnumerable<string> PreviewProtectedDirectories
    {
        get { return new List<string>(library.PreviewProtectedDirectories) { workspace, codeDirectory, cache }; }
    }
    // DqixJsonSerializer caches reflection metadata internally; one sequential instance per thread is safe and avoids
    // rebuilding that metadata for every metadata/JSON field read. Thread-static keeps it non-concurrent (the class is
    // not documented thread-safe).
    [ThreadStatic] private static DqixJsonSerializer serializer;
    private static DqixJsonSerializer Serializer() { return serializer ?? (serializer = new DqixJsonSerializer { MaxJsonLength = 4194304, RecursionLimit = 32 }); }
    internal static void Check(bool condition, string error) { if (!condition) throw new InvalidDataException(error); }
    static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool HashText(string value) { return value != null && value.Length == 64 && value.All(c => Uri.IsHexDigit(c)); }
    // Memo of exact file hashes keyed by path and the file identity fields a normal write
    // changes (length and write/creation time). A changed file misses and is re-hashed. This
    // removes repeated full hashing of the same immutable inputs across one thumbnail/model
    // load (startup helpers, converter, inventory, receipt files, canonical PNGs) without
    // weakening any hash check: the identity is re-stat'ed before every reuse.
    private sealed class HashMemoEntry { public long Length, WriteTicks, CreateTicks; public string Hash; }
    private static readonly object HashMemoGate = new object();
    private static readonly Dictionary<string, HashMemoEntry> HashMemo = new Dictionary<string, HashMemoEntry>(StringComparer.OrdinalIgnoreCase);
    private const int HashMemoLimit = 4096;
    // A derived cache entry holds the converter output plus one PNG for each distinct pattern
    // frame key. et1350.nsbtp has 588 keys across 9 tracks, so the old 512-file receipt limit
    // (513 with receipt.json) refused a valid model. Keep a bounded but sufficient limit.
    private const int MaxCacheFiles = 2048;
    public static string Hash(string path, CancellationToken token)
    {
        DqixViewerStartup.NoLinks(path);
        return HashUnlinked(path, token);
    }
    // Same exact hash and identity memo, for a path that just passed LocalPath's reparse-point guard.
    private static string HashUnlinked(string path, CancellationToken token)
    {
        string full = Path.GetFullPath(path);
        FileInfo before = new FileInfo(full);
        bool present = before.Exists;
        long length = present ? before.Length : -1, write = present ? before.LastWriteTimeUtc.Ticks : 0, created = present ? before.CreationTimeUtc.Ticks : 0;
        if (present)
        {
            HashMemoEntry remembered;
            lock (HashMemoGate)
                if (HashMemo.TryGetValue(full, out remembered) && remembered.Length == length && remembered.WriteTicks == write && remembered.CreateTicks == created)
                    return remembered.Hash;
        }
        string result;
        using (var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = SHA256.Create())
        {
            byte[] buffer = new byte[65536]; int read;
            while ((read = file.Read(buffer, 0, buffer.Length)) != 0) { token.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, read, buffer, 0); }
            sha.TransformFinalBlock(buffer, 0, 0);
            result = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
        if (present)
        {
            // Remember only when the file did not change while it was read.
            FileInfo after = new FileInfo(full);
            if (after.Exists && after.Length == length && after.LastWriteTimeUtc.Ticks == write && after.CreationTimeUtc.Ticks == created)
            {
                lock (HashMemoGate)
                {
                    if (HashMemo.Count >= HashMemoLimit) HashMemo.Clear();
                    HashMemo[full] = new HashMemoEntry { Length = length, WriteTicks = write, CreateTicks = created, Hash = result };
                }
            }
        }
        return result;
    }
    static string HashBytes(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    static string Key(string text) { return HashBytes(Encoding.UTF8.GetBytes(text)); }
    static string OccurrenceIdentity(DqixModelContext context)
    {
        if (context == null || context.Records == null || context.Records.Count == 0) return "no-occurrences";
        var text = new StringBuilder();
        foreach (var row in context.Records)
        {
            DqixRow values = row.Resolve();
            foreach (var pair in values.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string value = pair.Value == null ? "" : Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                text.Append(pair.Key.Length).Append(':').Append(pair.Key)
                    .Append(value.Length).Append(':').Append(value);
            }
            text.Append("\n--row--\n");
        }
        return Key(text.ToString());
    }
    // The helper source a start recorded: the code directory first, so a source tree and a folder
    // build read exactly the file they read before, then the workspace Runtime folder that a
    // single-file package writes its sources into. LocalPath still refuses a link or an escape.
    public static string HelperFile(DqixModelOptions options, string codeDirectory, string name)
    {
        if (File.Exists(Path.Combine(Path.GetFullPath(codeDirectory), name))) return LocalPath(codeDirectory, name);
        // Source-tree runs bind the desktop project's single source under src\\DqixDesktop; a release
        // bundle or build output keeps the same loose name beside the executable and takes the branch above.
        string ported = Path.Combine("src", "DqixDesktop", name);
        if (File.Exists(Path.Combine(Path.GetFullPath(codeDirectory), ported))) return LocalPath(codeDirectory, ported);
        string sourceRoot = Path.Combine(Path.GetFullPath(codeDirectory), "src", "DqixDesktop");
        if (Directory.Exists(sourceRoot))
        {
            string basePath = Path.GetFullPath(codeDirectory).TrimEnd('\\');
            foreach (string candidate in Directory.GetFiles(sourceRoot, name, SearchOption.AllDirectories))
            {
                string relativeCandidate = candidate.Substring(basePath.Length + 1);
                string[] segments = relativeCandidate.Split('\\', '/');
                bool ignored = false;
                foreach (string segment in segments)
                    if (String.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase) || String.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase)) { ignored = true; break; }
                if (!ignored) return LocalPath(codeDirectory, relativeCandidate);
            }
        }
        if (options != null && !String.IsNullOrEmpty(options.CodeFolder) && File.Exists(Path.Combine(Path.GetFullPath(options.CodeFolder), name)))
            return LocalPath(options.CodeFolder, name);
        return LocalPath(codeDirectory, name);
    }
    public static string LocalPath(string root, string path)
    {
        Check(!String.IsNullOrEmpty(path) && !path.StartsWith("\\\\", StringComparison.Ordinal) && path.IndexOf('\0') < 0, "Only explicit local paths are allowed.");
        root = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
        Check(full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.IndexOf(':', 2) < 0, "Path escapes the workspace/cache or uses a stream.");
        DqixViewerStartup.NoLinks(full); return full;
    }
    // files.csv records the absolute path every row had when the build was prepared. A copied or
    // moved prepared build keeps those recorded paths (PreparedLocation relocates the checkpoint the
    // same way), so an absolute path outside this build is rebased onto it by the tail below the
    // build folder own name. Anything else still goes through LocalPath and is refused.
    public static string InventoryPath(string workspace, string recorded)
    {
        if (String.IsNullOrEmpty(recorded) || !Path.IsPathRooted(recorded)) return LocalPath(workspace, recorded);
        string root = Path.GetFullPath(workspace).TrimEnd('\\');
        string full = Path.GetFullPath(recorded);
        if (full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return LocalPath(workspace, full);
        string marker = "\\" + Path.GetFileName(root) + "\\";
        int at = full.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return LocalPath(workspace, recorded);
        return LocalPath(workspace, full.Substring(at + marker.Length));
    }
    // Per-operation memo of the palette-identity hash. LocalPath/NoLinks still run for every call site (only the file
    // read + SHA256 is reused). The explicit "changed during ..." re-hashes elsewhere are deliberately not memoized.
    private string PaletteHash(string relative, Dictionary<string, string> paletteHashes, CancellationToken token)
    {
        string full = LocalPath(workspace, relative), hash;
        if (!paletteHashes.TryGetValue(full, out hash)) paletteHashes[full] = hash = HashUnlinked(full, token);
        return hash;
    }
    static byte[] ReadBytes(string path, int maximum, CancellationToken token)
    {
        DqixViewerStartup.NoLinks(path);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Check(stream.Length > 0 && stream.Length <= maximum, "Resource byte limit: " + path);
            byte[] bytes = new byte[(int)stream.Length]; int used = 0;
            while (used < bytes.Length) { token.ThrowIfCancellationRequested(); int n = stream.Read(bytes, used, Math.Min(65536, bytes.Length - used)); Check(n > 0, "Truncated resource."); used += n; }
            return bytes;
        }
    }
    private void VerifyHelperCode(CancellationToken token)
    {
        // The helper sources are compiled into this process; re-verify them when the bound helper
        // map changes (a different startup or a test mutation), not on every thumbnail of one session.
        var signature = new StringBuilder();
        foreach (var entry in options.HelperHashes.OrderBy(e => e.Key, StringComparer.Ordinal))
            signature.Append(entry.Key).Append('=').Append(entry.Value.ToLowerInvariant()).Append('\n');
        string helpersKey = Key(signature.ToString());
        if (!Same(helpersKey, verifiedHelpers))
        {
            foreach (var entry in options.HelperHashes) Check(Same(Hash(HelperFile(options, codeDirectory, entry.Key), token), entry.Value), "Model helper changed; restart the viewer: " + entry.Key);
            verifiedHelpers = helpersKey;
        }
    }
    private void VerifyConverterCode(CancellationToken token)
    {
        Check(File.Exists(tool), "Apicula fallback is unavailable: the verified converter was not found at " + tool + ".");
        Check(Same(Hash(tool, token), ConverterSHA256), "Unsupported/changed Apicula executable; the verified 3d4e91e build is required.");
    }
    private void VerifyCode(CancellationToken token)
    {
        VerifyHelperCode(token);
        VerifyConverterCode(token);
    }
    public DqixModelResources(DqixViewerLibrary library, DqixModelOptions options)
    {
        if (library == null || options == null) throw new ArgumentNullException();
        this.library = library; this.options = options;
        workspace = Path.GetFullPath(options.Workspace).TrimEnd('\\');
        codeDirectory = String.IsNullOrEmpty(options.CodeDirectory) ? workspace : Path.GetFullPath(options.CodeDirectory).TrimEnd('\\');
        Check(!codeDirectory.StartsWith("\\\\", StringComparison.Ordinal) && codeDirectory.IndexOf(':', 2) < 0, "Code directory must be local.");
        DqixViewerStartup.NoLinks(codeDirectory);
        cache = LocalPath(workspace, options.CacheDirectory);
        tool = !String.IsNullOrEmpty(options.ConverterPath)
            ? Path.GetFullPath(options.ConverterPath)
            : LocalPath(codeDirectory, @"apicula-latest-windows\apicula.exe");
        Check(!tool.StartsWith("\\\\", StringComparison.Ordinal) && tool.IndexOf(':', 2) < 0, "The converter path must be a local file.");
        Check(options.HelperHashes.Count + options.CompiledIdentity.Count >= 4, "Model helpers are not startup-bound.");
        codeIdentity = Key(String.Join("\n", options.HelperHashes.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + ":" + e.Value.ToLowerInvariant())
            .Concat(options.CompiledIdentity.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + ":" + e.Value.ToLowerInvariant()))));
    }
    static string Identity(DqixModelContext c)
    {
        return Key(c.OriginalId + "\n" + c.Source + "\n" + c.SourcePath.ToLowerInvariant() + "\n" + c.SourceSHA256.ToLowerInvariant() +
            "\n" + c.NativePath.ToLowerInvariant() + "\n" + c.NativeSHA256.ToLowerInvariant() + "\n" + c.WrapperChain +
            "\n" + String.Join("\n", c.Animations.Select(m => m.SHA256.ToLowerInvariant() + " " + m.Name +
                (String.IsNullOrEmpty(m.WrapperChain) ? "" : " " + m.Path.ToLowerInvariant() + " " + m.SourceSHA256 + " " + m.WrapperChain))));
    }
    sealed class MonsterInventoryRow
    {
        public string Id, Parent, Source, Path, SHA256, Extension;
    }
    public DqixModelIndex BuildIndex(CancellationToken token, Action<string> progress)
    {
        VerifyHelperCode(token);
        var index = new DqixModelIndex();
        // The admitted-occurrence count and the source grouping are shared with the on-demand
        // Textures exclusion so "a 3D model source" is defined in exactly one place.
        var groups = OccurrenceGroups(library.OccurrenceRecords, token, delegate(int admitted) { index.AdmittedOccurrenceRows = admitted; });
        var contexts = new Dictionary<string, DqixModelContext>(StringComparer.Ordinal);
        foreach (var group in groups.Values)
        {
            token.ThrowIfCancellationRequested();
            var first = group[0];
            // One bounded provenance resolution per source group; never materialize catalog arrays.
            var full = first.Resolve(); index.MetadataRowsResolved++;
            try
            {
                var meta = Serializer().Deserialize<Metadata>(DqixViewerLibrary.Field(full, "ReplacementMetadata"));
                if (meta == null || String.IsNullOrEmpty(meta.DecodedRelativePath) || !meta.DecodedRelativePath.EndsWith(".nsbmd", StringComparison.OrdinalIgnoreCase)) continue;
                Check(HashText(meta.DecodedSHA256) && HashText(first.Field("SourceSHA256")), "Missing model identity hash.");
                var context = new DqixModelContext {
                    Source = first.Field("Source"), OriginalId = first.Field("OriginalId"),
                    SourcePath = InventoryPath(workspace, first.Field("SourcePath")), SourceSHA256 = first.Field("SourceSHA256"),
                    NativePath = LocalPath(workspace, meta.DecodedRelativePath), NativeSHA256 = meta.DecodedSHA256,
                    WrapperChain = meta.WrapperChain ?? ""
                };
                context.Id = Identity(context);
                Check(!contexts.ContainsKey(context.Id), "Duplicate native model context identity.");
                context.Records.AddRange(group);
                foreach (var row in group) context.AssetIds.Add(row.Field("AssetId"));
                if (group.Count > 512) context.IndexError = "Too many occurrence records for bounded material resolution.";
                contexts.Add(context.Id, context);
            }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                var context = new DqixModelContext { Id = Key("invalid\n" + first.Field("OriginalId") + "\n" + first.Field("Source")),
                    Source = first.Field("Source"), OriginalId = first.Field("OriginalId"), IndexError = error.Message, LastDisposition = "Unavailable metadata" };
                foreach (var row in group) context.AssetIds.Add(row.Field("AssetId"));
                if (!contexts.ContainsKey(context.Id)) contexts.Add(context.Id, context);
            }
            if (index.MetadataRowsResolved % 100 == 0 && progress != null) progress("Indexing admitted model contexts: " + contexts.Count);
            Check(contexts.Count <= 20000, "Model context index limit.");
        }
        string inventory = LocalPath(workspace, @"TEXTURE_EXPORT\files.csv");
        Check(new FileInfo(inventory).Length <= 268435456, "Native inventory size limit.");
        // Same-container animation evidence collected during the single inventory pass below: per-container BMD0
        // model counts and candidate rows, plus each container's ordered BCA0 (NSBCA) members with inventory bytes.
        var modelCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var candidates = new List<AnimationCandidate>();
        var animationMembers = new Dictionary<string, List<DqixAnimationMember>>(StringComparer.Ordinal);
        var animationBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        var materialMembers = new Dictionary<string, List<DqixAnimationMember>>(StringComparer.Ordinal);
        var materialBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        var colourMembers = new Dictionary<string, List<DqixAnimationMember>>(StringComparer.Ordinal);
        var colourBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        var patternMembers = new Dictionary<string, List<DqixAnimationMember>>(StringComparer.Ordinal);
        var patternBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        var monsterRows = new List<MonsterInventoryRow>();
        using (var stream = new FileStream(inventory, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = SHA256.Create())
        using (var hashing = new CryptoStream(stream, sha, CryptoStreamMode.Read))
        using (var reader = new StreamReader(hashing, Encoding.UTF8, true, 65536))
        {
            // Hash the inventory from the same bytes the CSV parser consumes instead of re-reading the
            // whole (potentially hundreds-of-MB) file a second time. Csv reads the reader to EOF, so the
            // digest covers every file byte exactly as Hash(inventory) did.
            var inventoryContexts = new List<DqixModelContext>();
            string[] headers = null; Dictionary<string, int> columns = null;
            foreach (var row in DqixViewerStartup.Csv(reader, token))
            {
                if (headers == null) { headers = row; columns = headers.Select((v, i) => new { v, i }).ToDictionary(x => x.v, x => x.i, StringComparer.Ordinal); continue; }
                Check(++index.InventoryRows <= 300000 && row.Length == headers.Length, "Native inventory bounds/schema.");
                string signature = row[columns["Signature"]];
                string inventorySource = row[columns["Source"]], extension = row[columns["Extension"]];
                if (inventorySource.StartsWith(@"data\pack_lv5\enemy.gp2 > ", StringComparison.Ordinal) &&
                    (extension == ".mon" || extension == ".cchr" || extension == ".cmot"))
                {
                    Check(monsterRows.Count < 10000 && HashText(row[columns["SHA256"]]), "Monster package inventory bounds/hash.");
                    monsterRows.Add(new MonsterInventoryRow { Id = row[columns["Id"]], Parent = row[columns["Parent"]],
                        Source = inventorySource, Extension = extension, Path = InventoryPath(workspace, row[columns["Path"]]), SHA256 = row[columns["SHA256"]] });
                }
                if (signature == "BMD0")
                {
                    var context = new DqixModelContext { OriginalId = "TEXTURE_EXPORT:" + row[columns["Id"]], Source = row[columns["Source"]],
                        SourcePath = InventoryPath(workspace, row[columns["Path"]]), SourceSHA256 = row[columns["SHA256"]],
                        NativePath = InventoryPath(workspace, row[columns["Path"]]), NativeSHA256 = row[columns["SHA256"]],
                        WrapperChain = "" };
                    Check(HashText(context.NativeSHA256), "Native inventory hash is invalid.");
                    context.Id = Identity(context);
                    if (!contexts.ContainsKey(context.Id)) contexts.Add(context.Id, context);
                    inventoryContexts.Add(context);
                    Check(contexts.Count <= 20000, "Model context index limit.");
                    Check(candidates.Count < 60000, "Native animation candidate index limit.");
                    string parent = row[columns["Parent"]];
                    int models; modelCounts.TryGetValue(parent, out models); modelCounts[parent] = models + 1;
                    candidates.Add(new AnimationCandidate { Parent = parent, Path = context.NativePath, SHA256 = context.NativeSHA256 });
                }
                else if (signature == "BCA0")
                {
                    string parent = row[columns["Parent"]];
                    string animationHash = row[columns["SHA256"]];
                    Check(HashText(animationHash), "Native animation inventory hash is invalid.");
                    long bytes;
                    Check(Int64.TryParse(row[columns["Bytes"]], NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes) && bytes >= 0,
                        "Native animation inventory byte length is invalid.");
                    List<DqixAnimationMember> members;
                    if (!animationMembers.TryGetValue(parent, out members))
                    {
                        Check(animationMembers.Count < 20000, "Same-container animation container limit.");
                        animationMembers.Add(parent, members = new List<DqixAnimationMember>());
                    }
                    Check(members.Count < 128, "Same-container animation member limit.");
                    long total; animationBytes.TryGetValue(parent, out total); total += bytes;
                    Check(total <= 33554432, "Same-container animation byte limit.");
                    animationBytes[parent] = total;
                    // BCA0 members are the game's nsbca (skeletal) animation kind: flag mask 0x1,
                    // slot 0 in the ZoneObjectResourceLoading table (data_020e6f48). Recorded as
                    // evidence on the member; attach/stage behaviour is unchanged.
                    uint zoneMask; int zoneSlot;
                    if (!DqixZoneObjectResources.TryDescribeExtension("nsbca", out zoneMask, out zoneSlot)) { zoneMask = 0; zoneSlot = -2; }
                    members.Add(DqixAnimationIdentity.Create(workspace, row[columns["Path"]], InventoryPath(workspace, row[columns["Path"]]),
                        "nsbca", animationHash.ToLowerInvariant(), bytes, zoneMask, zoneSlot));
                }
                else if (signature == "BTA0")
                {
                    string parent = row[columns["Parent"]];
                    string animationHash = row[columns["SHA256"]];
                    Check(HashText(animationHash), "Native material-animation inventory hash is invalid.");
                    long bytes;
                    Check(Int64.TryParse(row[columns["Bytes"]], NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes) && bytes >= 0,
                        "Native material-animation inventory byte length is invalid.");
                    List<DqixAnimationMember> members;
                    if (!materialMembers.TryGetValue(parent, out members))
                    {
                        Check(materialMembers.Count < 20000, "Same-container material-animation container limit.");
                        materialMembers.Add(parent, members = new List<DqixAnimationMember>());
                    }
                    Check(members.Count < 128, "Same-container material-animation member limit.");
                    long total; materialBytes.TryGetValue(parent, out total); total += bytes;
                    Check(total <= 33554432, "Same-container material-animation byte limit.");
                    materialBytes[parent] = total;
                    uint zoneMask; int zoneSlot;
                    if (!DqixZoneObjectResources.TryDescribeExtension("nsbta", out zoneMask, out zoneSlot)) { zoneMask = 0; zoneSlot = -2; }
                    members.Add(DqixAnimationIdentity.Create(workspace, row[columns["Path"]], InventoryPath(workspace, row[columns["Path"]]),
                        "nsbta", animationHash.ToLowerInvariant(), bytes, zoneMask, zoneSlot));
                }
                else if (signature == "BMA0")
                {
                    string parent = row[columns["Parent"]];
                    string animationHash = row[columns["SHA256"]];
                    Check(HashText(animationHash), "Native colour-animation inventory hash is invalid.");
                    long bytes;
                    Check(Int64.TryParse(row[columns["Bytes"]], NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes) && bytes >= 0,
                        "Native colour-animation inventory byte length is invalid.");
                    List<DqixAnimationMember> members;
                    if (!colourMembers.TryGetValue(parent, out members))
                    {
                        Check(colourMembers.Count < 20000, "Same-container colour-animation container limit.");
                        colourMembers.Add(parent, members = new List<DqixAnimationMember>());
                    }
                    Check(members.Count < 128, "Same-container colour-animation member limit.");
                    long total; colourBytes.TryGetValue(parent, out total); total += bytes;
                    Check(total <= 33554432, "Same-container colour-animation byte limit.");
                    colourBytes[parent] = total;
                    uint zoneMask; int zoneSlot;
                    if (!DqixZoneObjectResources.TryDescribeExtension("nsbma", out zoneMask, out zoneSlot)) { zoneMask = 0; zoneSlot = -2; }
                    members.Add(DqixAnimationIdentity.Create(workspace, row[columns["Path"]], InventoryPath(workspace, row[columns["Path"]]),
                        "nsbma", animationHash.ToLowerInvariant(), bytes, zoneMask, zoneSlot));
                }
                else if (signature == "BTP0")
                {
                    string parent = row[columns["Parent"]];
                    string animationHash = row[columns["SHA256"]];
                    Check(HashText(animationHash), "Native pattern-animation inventory hash is invalid.");
                    long bytes;
                    Check(Int64.TryParse(row[columns["Bytes"]], NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes) && bytes >= 0,
                        "Native pattern-animation inventory byte length is invalid.");
                    List<DqixAnimationMember> members;
                    if (!patternMembers.TryGetValue(parent, out members))
                    {
                        Check(patternMembers.Count < 20000, "Same-container pattern-animation container limit.");
                        patternMembers.Add(parent, members = new List<DqixAnimationMember>());
                    }
                    Check(members.Count < 128, "Same-container pattern-animation member limit.");
                    long total; patternBytes.TryGetValue(parent, out total); total += bytes;
                    Check(total <= 33554432, "Same-container pattern-animation byte limit.");
                    patternBytes[parent] = total;
                    uint zoneMask; int zoneSlot;
                    if (!DqixZoneObjectResources.TryDescribeExtension("nsbtp", out zoneMask, out zoneSlot)) { zoneMask = 0; zoneSlot = -2; }
                    members.Add(DqixAnimationIdentity.Create(workspace, row[columns["Path"]], InventoryPath(workspace, row[columns["Path"]]),
                        "nsbtp", animationHash.ToLowerInvariant(), bytes, zoneMask, zoneSlot));
                }
            }
            index.InventorySHA256 = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            foreach (var context in inventoryContexts) context.InventorySHA256 = index.InventorySHA256;
        }
        // Attach same-container animation evidence to every context (occurrence-derived and inventory-only alike)
        // before the index order/keys are finalized. A context attaches only when exactly one stored BMD0 candidate
        // matches its native hash and path and that container holds exactly one BMD0 row; otherwise it is withheld
        // (with the container's model count) or left at "none". Every context is re-keyed in place here; the
        // pre-attachment dictionary keys are never read again, so no re-dedupe happens afterwards.
        foreach (var context in contexts.Values)
        {
            AnimationCandidate match = null; int matches = 0;
            foreach (var candidate in candidates)
                if (Same(candidate.SHA256, context.NativeSHA256) && Same(candidate.Path, context.NativePath)) { match = candidate; matches++; }
            if (matches != 1) continue;
            List<DqixAnimationMember> members;
            if (!animationMembers.TryGetValue(match.Parent, out members) || members.Count == 0) continue;
            int models; modelCounts.TryGetValue(match.Parent, out models);
            long total = 0; foreach (var member in members) total += member.Bytes;
            if (models == 1 && members.Count <= 64 && total <= 16777216)
                foreach (var member in members.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal).ThenBy(m => m.SHA256, StringComparer.Ordinal))
                    context.Animations.Add(member);
            else
            {
                context.WithheldAnimations = members.Count; context.WithheldModels = models;
            }
            // Same-container material (BTA0/nsbta) and pattern (BTP0/nsbtp) animation evidence. Mirrors the
            // skeletal attach above: same container, exactly one model, <= 64 members, <= 16 MB total.
            // These are withheld (not attached) when the container does not qualify, so the preview never
            // guesses at a multi-model or oversized container. Phase 3 scope: same-container only.
            List<DqixAnimationMember> materialList;
            if (materialMembers.TryGetValue(match.Parent, out materialList) && materialList != null && materialList.Count > 0)
            {
                int mModels; modelCounts.TryGetValue(match.Parent, out mModels);
                long mTotal = 0; foreach (var mm in materialList) mTotal += mm.Bytes;
                if (mModels == 1 && materialList.Count <= 64 && mTotal <= 16777216)
                    foreach (var member in materialList.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal).ThenBy(m => m.SHA256, StringComparer.Ordinal))
                        context.MaterialAnimations.Add(member);
                else
                    context.WithheldMaterialAnimations = materialList.Count;
            }
            List<DqixAnimationMember> colourList;
            if (colourMembers.TryGetValue(match.Parent, out colourList) && colourList != null && colourList.Count > 0)
            {
                int cModels; modelCounts.TryGetValue(match.Parent, out cModels);
                long cTotal = 0; foreach (var cc in colourList) cTotal += cc.Bytes;
                if (cModels == 1 && colourList.Count <= 64 && cTotal <= 16777216)
                    foreach (var member in colourList.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal).ThenBy(m => m.SHA256, StringComparer.Ordinal))
                        context.ColourAnimations.Add(member);
                else
                    context.WithheldColourAnimations = colourList.Count;
            }
            List<DqixAnimationMember> patternList;
            if (patternMembers.TryGetValue(match.Parent, out patternList) && patternList != null && patternList.Count > 0)
            {
                int pModels; modelCounts.TryGetValue(match.Parent, out pModels);
                long pTotal = 0; foreach (var pp in patternList) pTotal += pp.Bytes;
                if (pModels == 1 && patternList.Count <= 64 && pTotal <= 16777216)
                    foreach (var member in patternList.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal).ThenBy(m => m.SHA256, StringComparer.Ordinal))
                        context.PatternAnimations.Add(member);
                else
                    context.WithheldPatternAnimations = patternList.Count;
            }
            int duplicateClipNames = DqixAnimationIdentity.DuplicateLeafCount(context.Animations);
            if (duplicateClipNames > 0)
                context.AnimationBinding = (context.AnimationBinding == null ? "" : context.AnimationBinding + " ") +
                    duplicateClipNames + " duplicated clip file name(s); clips are distinct by source path.";
            context.Id = Identity(context);
        }
        AttachMonsterAnimations(contexts.Values, monsterRows, index.InventorySHA256, token, progress);
        index.Contexts.AddRange(contexts.Values.OrderBy(c => c.Source, StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal));
        // Expose pure animation libraries (containers with BCA0 members but no BMD0 model) for the opt-in
        // cross-container (tentative) attachment path. Same-container libraries are already attached above.
        foreach (var kv in animationMembers)
        {
            int models; modelCounts.TryGetValue(kv.Key, out models);
            if (models != 0) continue;
            if (kv.Value == null || kv.Value.Count == 0) continue;
            var lib = new DqixAnimationLibrary { Parent = kv.Key };
            var cand = candidates.FirstOrDefault(c => c.Parent == kv.Key);
            if (cand != null) lib.Source = cand.Path;
            foreach (var m in kv.Value.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal).ThenBy(m => m.SHA256, StringComparer.Ordinal)) lib.Members.Add(m);
            index.AnimationLibraries.Add(lib);
        }
        index.AnimationLibraries.Sort((a, b) => StringComparer.Ordinal.Compare(a.Source ?? a.Parent, b.Source ?? b.Parent));
        token.ThrowIfCancellationRequested(); return index;
    }
    void AttachMonsterAnimations(IEnumerable<DqixModelContext> contexts, List<MonsterInventoryRow> rows, string inventoryHash,
        CancellationToken token, Action<string> progress)
    {
        var packages = rows.Where(r => r.Extension == ".mon").ToDictionary(r => r.Id, StringComparer.Ordinal);
        var sources = rows.Where(r => r.Extension == ".cchr" && packages.ContainsKey(r.Parent))
            .GroupBy(r => r.Path.ToLowerInvariant() + "|" + r.SHA256.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var decoded = new Dictionary<string, DqixMonsterAnimations.Package>(StringComparer.Ordinal);
        var failures = new Dictionary<string, string>(StringComparer.Ordinal);
        int examined = 0;
        foreach (var context in contexts)
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(context.SourcePath) || String.IsNullOrEmpty(context.SourceSHA256)) continue;
            MonsterInventoryRow[] matching;
            if (!sources.TryGetValue(context.SourcePath.ToLowerInvariant() + "|" + context.SourceSHA256.ToLowerInvariant(), out matching)) continue;
            if (matching.Length != 1) { context.AnimationIndexWarning = "Ambiguous monster character archive inventory; no battle animations attached."; continue; }
            var character = matching[0]; var package = packages[character.Parent];
            if (context.Source == null || !context.Source.StartsWith(character.Source + " > ", StringComparison.Ordinal)) continue;
            if (++examined % 100 == 0 && progress != null) progress("Indexing nested monster battle animations: " + examined);
            try
            {
                string failure;
                if (failures.TryGetValue(package.Id, out failure)) throw new InvalidDataException(failure);
                DqixMonsterAnimations.Package clips;
                if (!decoded.TryGetValue(package.Id, out clips))
                {
                    var bytes = ReadBytes(package.Path, 16777216, token);
                    Check(Same(HashBytes(bytes), package.SHA256), "Monster package source hash changed; rebuild the index.");
                    var archives = rows.Where(r => r.Parent == package.Id && (r.Extension == ".cchr" || r.Extension == ".cmot")).ToArray();
                    Check(archives.Count(r => r.Extension == ".cchr") == 1, "Ambiguous monster character archives; no battle animations attached.");
                    clips = DqixMonsterAnimations.Read(bytes, package.Path, package.Source, archives.Select(r => r.SHA256), token);
                    Check(Same(Hash(package.Path, token), package.SHA256), "Monster package changed during indexing.");
                    decoded.Add(package.Id, clips);
                }
                Check(clips.ModelSources.Contains(character.SHA256 + "|" + context.NativeSHA256), "Model is not a verified member of its monster character archive.");
                var skeletal = clips.Members.Where(m => m.Kind == "nsbca").ToArray();
                if (clips.Models != 1 || skeletal.Length > 64 || skeletal.Sum(m => m.Bytes) > 16777216)
                {
                    context.WithheldAnimations = skeletal.Length; context.WithheldModels = clips.Models;
                    context.AnimationIndexWarning = "Monster package has multiple models or exceeds animation bounds; assignment withheld.";
                    continue;
                }
                Check(context.Animations.Count == 0, "Monster animations already attached by another association.");
                foreach (var member in skeletal.OrderBy(DqixAnimationIdentity.SortKey, StringComparer.Ordinal)) context.Animations.Add(member);
                // Material clips can be action-specific. Without BCFG/BACT action mapping, applying all
                // of them globally would mix unrelated battle actions. Keep this attachment skeletal-only.
                context.WithheldMaterialAnimations = clips.Members.Count(m => m.Kind == "nsbta");
                context.WithheldColourAnimations = clips.Members.Count(m => m.Kind == "nsbma");
                context.WithheldPatternAnimations = clips.Members.Count(m => m.Kind == "nsbtp");
                context.AnimationBinding = "Verified nested same-.mon package: " + package.Source +
                    "; character and battle-motion members replayed from exact archive bytes; not certified battle-action assignment/timing. " +
                    "Action-specific material/colour/pattern assignments are withheld.";
                context.InventorySHA256 = inventoryHash;
                context.Id = Identity(context);
            }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                failures[package.Id] = error.Message;
                context.AnimationIndexWarning = "Monster battle animations unavailable: " + error.Message;
            }
        }
    }
    // Admitted occurrence rows grouped by source identity (OriginalId/Source/SourceSHA256/SourcePath).
    // The running admitted count is reported through the callback so callers that need the total do
    // not require a second pass. Kind is read from the compact projection only; nothing is resolved.
    // True when any path segment is .svn. A Subversion backup can carry a valid model signature, so
    // a reader check alone lets it into a page. The owner's rule: never shown as a resource, in any
    // family. It is tested here, at admission, so every page inherits it.
    internal static bool HasSourceControlSegment(string path)
    {
        if (String.IsNullOrEmpty(path)) return false;
        string[] segments = path.Split(new char[] { (char)47, System.IO.Path.DirectorySeparatorChar });
        foreach (string segment in segments)
            if (String.Equals(segment.Trim(), ".svn", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static Dictionary<string, List<DqixCatalogRow>> OccurrenceGroups(IEnumerable<DqixCatalogRow> occurrences, CancellationToken token, Action<int> admitted)
    {
        Check(occurrences != null, "Occurrence records are required.");
        var groups = new Dictionary<string, List<DqixCatalogRow>>(StringComparer.Ordinal);
        int count = 0;
        foreach (var row in occurrences)
        {
            token.ThrowIfCancellationRequested();
            if (row.Field("Kind") != "nitro-texture") continue;
            if (HasSourceControlSegment(row.Field("Source")) || HasSourceControlSegment(row.Field("SourcePath"))) continue;
            if (admitted == null) count++; else admitted(++count);
            string group = row.Field("OriginalId") + "\0" + row.Field("Source") + "\0" + row.Field("SourceSHA256") + "\0" + row.Field("SourcePath");
            List<DqixCatalogRow> records;
            if (!groups.TryGetValue(group, out records)) groups.Add(group, records = new List<DqixCatalogRow>());
            records.Add(row);
        }
        return groups;
    }
    // The index cache stores what BuildIndex derived and puts the catalog rows back afterwards, so it

    // needs the same grouping pass. That pass is one streaming read of the occurrence projection (about

    // 50 ms on the prepared workspace); the expensive work stays in the cache.

    public static Dictionary<string, List<DqixCatalogRow>> AdmittedGroups(IEnumerable<DqixCatalogRow> occurrences, CancellationToken token)

    {

        return OccurrenceGroups(occurrences, token, null);

    }

    public static Dictionary<string, List<DqixCatalogRow>> AdmittedGroups(IEnumerable<DqixCatalogRow> occurrences, CancellationToken token, string workspace)
    {
        var sourceGroups = OccurrenceGroups(occurrences, token, null);
        var result = new Dictionary<string, List<DqixCatalogRow>>(StringComparer.Ordinal);
        foreach (var sourceGroup in sourceGroups.Values)
        {
            token.ThrowIfCancellationRequested();
            DqixCatalogRow first = sourceGroup[0];
            string sourcePath = first.Field("SourcePath");
            // BuildIndex stores workspace-resolved paths even when the occurrence CSV records a
            // workspace-relative path. Normalize both forms with the same verified resolver.
            if (!String.IsNullOrEmpty(sourcePath) && !String.IsNullOrEmpty(workspace))
                sourcePath = InventoryPath(workspace, sourcePath);
            string key = first.Field("OriginalId") + "\0" + first.Field("Source") + "\0" + first.Field("SourceSHA256") + "\0" + sourcePath;
            List<DqixCatalogRow> existing;
            if (result.TryGetValue(key, out existing)) existing.AddRange(sourceGroup);
            else result.Add(key, new List<DqixCatalogRow>(sourceGroup));
        }
        return result;
    }

    // Add-DqixReplacementMetadata records the decoded resource behind every candidate. The Models
    // section treats a source group as a 3D model when that decoded member is an NSBMD. The same
    // bounded check - without the full Metadata parse, converter verification or native inventory -
    // decides the Textures exclusion set, so the two views cannot disagree about which sources are
    // models.
    static readonly Regex DecodedModelPath = new Regex("\"DecodedRelativePath\":\\s*\"[^\"]*\\.nsbmd\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static bool IsModelResource(DqixCatalogRow row) { return DecodedModelPath.IsMatch(row.Field("ReplacementMetadata")); }
    // Canonical asset IDs that an admitted source-bound 3D model contributes. It is derived on
    // demand for the Textures section's exclusion option and never runs during startup: one bounded
    // pass groups the admitted occurrence rows and only one representative row per source group is
    // resolved to read its recorded decoded path.
    public static HashSet<string> ModelAssetIds(IEnumerable<DqixCatalogRow> occurrences, CancellationToken token, Action<string> progress)
    {
        var groups = OccurrenceGroups(occurrences, token, null);
        var assets = new HashSet<string>(StringComparer.Ordinal);
        int inspected = 0;
        foreach (var group in groups.Values)
        {
            token.ThrowIfCancellationRequested();
            if (++inspected % 500 == 0 && progress != null) progress("Deriving images used by 3D models: " + inspected + " / " + groups.Count);
            if (!IsModelResource(group[0])) continue;
            foreach (var row in group) assets.Add(row.Field("AssetId"));
        }
        return assets;
    }
    static int U16(byte[] b, int o) { Check(o >= 0 && o <= b.Length - 2, "Native u16 bounds."); return BitConverter.ToUInt16(b, o); }
    static int U32(byte[] b, int o) { Check(o >= 0 && o <= b.Length - 4, "Native u32 bounds."); return checked((int)BitConverter.ToUInt32(b, o)); }
    public static byte[] Lz10(byte[] input, CancellationToken token)
    {
        Check(input.Length >= 4 && input[0] == 0x10, "Expected LZ10 wrapper.");
        int size = input[1] | input[2] << 8 | input[3] << 16; Check(size > 0 && size <= 16777216, "LZ10 output limit.");
        byte[] output = new byte[size]; int ip = 4, op = 0;
        while (op < size)
        {
            token.ThrowIfCancellationRequested(); Check(ip < input.Length, "LZ10 flags truncated."); int flags = input[ip++];
            for (int bit = 7; bit >= 0 && op < size; bit--)
                if ((flags & (1 << bit)) == 0) { Check(ip < input.Length, "LZ10 literal truncated."); output[op++] = input[ip++]; }
                else
                {
                    Check(ip + 1 < input.Length, "LZ10 backreference truncated.");
                    int a = input[ip++], b = input[ip++], length = (a >> 4) + 3, distance = ((a & 15) << 8 | b) + 1;
                    Check(distance <= op && length <= size - op, "LZ10 backreference bounds.");
                    for (int j = 0; j < length; j++) { output[op] = output[op - distance]; op++; }
                }
        }
        Check(input.Length - ip <= 3 && input.Skip(ip).All(x => x == 0), "Unsupported LZ10 trailing bytes.");
        return output;
    }
    public static byte[] NarcMember(byte[] bytes, int index, int expectedOffset, int expectedLength)
    {
        Check(bytes.Length >= 16 && Encoding.ASCII.GetString(bytes, 0, 4) == "NARC" && U16(bytes, 4) == 0xfffe &&
            U16(bytes, 6) == 0x100 && U32(bytes, 8) == bytes.Length, "Invalid NARC wrapper.");
        int cursor = U16(bytes, 12), count = U16(bytes, 14), fat = -1, image = -1;
        Check(cursor == 16 && count >= 2 && count <= 8, "NARC block bounds.");
        for (int i = 0; i < count; i++)
        {
            Check(cursor <= bytes.Length - 8, "NARC block header truncated."); int length = U32(bytes, cursor + 4);
            Check(length >= 8 && cursor <= bytes.Length - length, "NARC block length.");
            string kind = Encoding.ASCII.GetString(bytes, cursor, 4);
            if (kind == "BTAF") { Check(fat < 0 && length >= 12, "Duplicate/truncated NARC FAT."); fat = cursor; }
            if (kind == "GMIF") { Check(image < 0, "Duplicate NARC image."); image = cursor; }
            cursor += length;
        }
        Check(cursor == bytes.Length && fat >= 0 && image >= 0, "NARC blocks incomplete.");
        int members = U16(bytes, fat + 8);
        Check(index >= 0 && index < members && 12L + members * 8 <= U32(bytes, fat + 4), "NARC member index/table bounds.");
        int previousEnd = 0;
        for (int member = 0; member < members; member++)
        {
            int a = U32(bytes, fat + 12 + member * 8), z = U32(bytes, fat + 16 + member * 8);
            Check(a >= previousEnd && z >= a && z <= U32(bytes, image + 4) - 8, "Overlapping/out-of-bounds NARC member.");
            previousEnd = z;
        }
        int start = U32(bytes, fat + 12 + index * 8), end = U32(bytes, fat + 16 + index * 8), offset = checked(image + 8 + start);
        Check(end >= start && end <= U32(bytes, image + 4) - 8 && offset == expectedOffset && end - start == expectedLength,
            "NARC member identity/offset/length differs from its source context.");
        byte[] result = new byte[end - start]; Buffer.BlockCopy(bytes, offset, result, 0, result.Length); return result;
    }
    sealed class AnimationMemberCacheEntry
    {
        public long Length, WriteTicks, CreateTicks;
        public byte[] Bytes;
        public DateTime LastUseUtc;
    }
    readonly object animationMemberGate = new object();
    readonly Dictionary<string, AnimationMemberCacheEntry> animationMemberCache = new Dictionary<string, AnimationMemberCacheEntry>(StringComparer.OrdinalIgnoreCase);
    const int AnimationMemberCacheLimit = 128;
    // Tier 3: reuse exact verified archive-member bytes/decompression across thumbnail, preview and
    // export loads. The cache is keyed by path, wrapper chain and expected hashes, and every hit
    // re-stats the source file; a changed file is decoded and verified again. Only bytes whose
    // expected hash was checked are retained, so a changed or untrusted input is never reused.
    byte[] ReadAnimationMember(DqixAnimationMember member, CancellationToken token)
    {
        string path = LocalPath(workspace, member.Path);
        string cacheKey = path + "|" + (member.WrapperChain ?? "") + "|" + (member.SHA256 ?? "").ToLowerInvariant() + "|" + (member.SourceSHA256 ?? "").ToLowerInvariant();
        FileInfo before = new FileInfo(path);
        long length = before.Exists ? before.Length : -1, write = before.Exists ? before.LastWriteTimeUtc.Ticks : 0, created = before.Exists ? before.CreationTimeUtc.Ticks : 0;
        if (before.Exists)
        {
            lock (animationMemberGate)
            {
                AnimationMemberCacheEntry remembered;
                if (animationMemberCache.TryGetValue(cacheKey, out remembered) && remembered.Length == length && remembered.WriteTicks == write && remembered.CreateTicks == created)
                {
                    remembered.LastUseUtc = DateTime.UtcNow;
                    return remembered.Bytes;
                }
            }
        }
        byte[] result;
        if (String.IsNullOrEmpty(member.WrapperChain))
        {
            result = ReadBytes(path, 4194304, token);
        }
        else
        {
            Check(HashText(member.SourceSHA256), "Wrapped animation needs an exact source hash.");
            byte[] bytes = ReadBytes(path, 16777216, token);
            Check(Same(HashBytes(bytes), member.SourceSHA256), "Monster animation package changed; rebuild the index.");
            var steps = member.WrapperChain.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            Check(steps.Length > 0 && steps.Length <= 6, "Animation wrapper chain depth limit.");
            foreach (string step in steps)
            {
                token.ThrowIfCancellationRequested();
                var fields = Serializer().Deserialize<Dictionary<string, object>>(step); object kind;
                Check(fields.TryGetValue("Type", out kind), "Missing animation wrapper type.");
                if ((string)kind == "LZ10") bytes = Lz10(bytes, token);
                else if ((string)kind == "NARC") bytes = NarcMember(bytes, Convert.ToInt32(fields["Index"]), Convert.ToInt32(fields["Offset"]), Convert.ToInt32(fields["Length"]));
                else throw new InvalidDataException("Unsupported animation wrapper operation: " + kind);
            }
            Check(bytes.Length <= 4194304 && Same(Hash(path, token), member.SourceSHA256), "Monster animation source changed during wrapper replay.");
            result = bytes;
        }
        // Retain only bytes that match the indexed member hash and byte length. The caller still
        // performs its own length/hash check (and owns any rejection), but a tampered file is never
        // cached for reuse by a later request.
        if (HashText(member.SHA256) && result.LongLength == member.Bytes && Same(HashBytes(result), member.SHA256))
        {
            FileInfo after = new FileInfo(path);
            if (after.Exists && after.Length == length && after.LastWriteTimeUtc.Ticks == write && after.CreationTimeUtc.Ticks == created)
            {
                lock (animationMemberGate)
                {
                    if (animationMemberCache.Count >= AnimationMemberCacheLimit)
                    {
                        string oldestKey = null; DateTime oldest = DateTime.MaxValue;
                        foreach (var pair in animationMemberCache)
                            if (pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; }
                        if (oldestKey != null) animationMemberCache.Remove(oldestKey);
                    }
                    animationMemberCache[cacheKey] = new AnimationMemberCacheEntry { Length = length, WriteTicks = write, CreateTicks = created, Bytes = result, LastUseUtc = DateTime.UtcNow };
                }
            }
        }
        return result;
    }
    // A model opened from outside the library (a catalog member materialized to a temp folder) is copied
    // into the workspace, so every later read stays inside the guarded roots, and is then identified the
    // same way an indexed context is. The copy is the exact file the user opened and the library is not
    // touched. Clips and textures are not attached from the loose folder: an opened file previews its own
    // geometry, and its siblings are only linked when the catalog has them.
    public DqixModelContext RegisterLooseModel(string nativePath, CancellationToken token)
    {
        if (String.IsNullOrEmpty(nativePath)) throw new ArgumentNullException("nativePath");
        token.ThrowIfCancellationRequested();
        string full = Path.GetFullPath(nativePath);
        Check(!full.StartsWith("\\\\", StringComparison.Ordinal) && full.IndexOf('\0') < 0, "Only explicit local paths are allowed.");
        Check(File.Exists(full), "The opened model file is missing.");
        long length = new FileInfo(full).Length;
        Check(length > 0 && length <= 8388608, "The opened model file is empty or larger than 8 MB.");
        DqixModelContext context = new DqixModelContext();
        context.Source = "Opened file: " + Path.GetFileName(full);
        context.OriginalId = Path.GetFileName(full);
        context.NativePath = full;
        context.SourcePath = full;
        context.SourceSHA256 = Hash(full, token);
        context.NativeSHA256 = context.SourceSHA256;
        context.WrapperChain = String.Empty;
        context.Loose = true;
        context.AssetIds.Add(context.OriginalId);
        context.Id = Identity(context);
        context.LastDisposition = "Opened from the catalog; its own geometry, no library pick";
        return context;
    }
    sealed class VerifiedNativeCacheEntry
    {
        public string Source, Native, SourceSha, NativeSha;
        public long SourceLength, SourceWrite, SourceCreate, NativeLength, NativeWrite, NativeCreate;
        public byte[] Bytes;
        public string Relationship;
        public DateTime LastUseUtc;
    }
    readonly object verifiedNativeGate = new object();
    readonly Dictionary<string, VerifiedNativeCacheEntry> verifiedNativeCache = new Dictionary<string, VerifiedNativeCacheEntry>(StringComparer.Ordinal);
    const int VerifiedNativeCacheLimit = 64;
    // Tier 3: reuse one verified native/image payload across the thumbnail load, preview load and
    // exports of the same context. A hit re-stats source and native files first; any length or
    // timestamp change falls through to the full read, hash and wrapper relationship proof.
    bool TryGetVerifiedNative(string key, string source, string native, DqixModelContext context, out byte[] bytes, out string relationship)
    {
        bytes = null; relationship = null;
        if (!File.Exists(source) || !File.Exists(native)) return false;
        FileInfo sourceInfo = new FileInfo(source), nativeInfo = new FileInfo(native);
        lock (verifiedNativeGate)
        {
            VerifiedNativeCacheEntry entry;
            if (!verifiedNativeCache.TryGetValue(key, out entry)) return false;
            if (!String.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(entry.Native, native, StringComparison.OrdinalIgnoreCase) ||
                !Same(entry.SourceSha, context.SourceSHA256) || !Same(entry.NativeSha, context.NativeSHA256) ||
                entry.SourceLength != sourceInfo.Length || entry.SourceWrite != sourceInfo.LastWriteTimeUtc.Ticks || entry.SourceCreate != sourceInfo.CreationTimeUtc.Ticks ||
                entry.NativeLength != nativeInfo.Length || entry.NativeWrite != nativeInfo.LastWriteTimeUtc.Ticks || entry.NativeCreate != nativeInfo.CreationTimeUtc.Ticks)
            {
                verifiedNativeCache.Remove(key);
                return false;
            }
            entry.LastUseUtc = DateTime.UtcNow;
            bytes = entry.Bytes; relationship = entry.Relationship;
            return true;
        }
    }
    void RememberVerifiedNative(string key, string source, string native, DqixModelContext context, byte[] bytes, string relationship)
    {
        if (bytes == null || !File.Exists(source) || !File.Exists(native)) return;
        FileInfo sourceInfo = new FileInfo(source), nativeInfo = new FileInfo(native);
        lock (verifiedNativeGate)
        {
            if (verifiedNativeCache.Count >= VerifiedNativeCacheLimit && !verifiedNativeCache.ContainsKey(key))
            {
                string oldestKey = null; DateTime oldest = DateTime.MaxValue;
                foreach (var pair in verifiedNativeCache)
                    if (pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; }
                if (oldestKey != null) verifiedNativeCache.Remove(oldestKey);
            }
            verifiedNativeCache[key] = new VerifiedNativeCacheEntry
            {
                Source = source, Native = native, SourceSha = context.SourceSHA256, NativeSha = context.NativeSHA256,
                SourceLength = sourceInfo.Length, SourceWrite = sourceInfo.LastWriteTimeUtc.Ticks, SourceCreate = sourceInfo.CreationTimeUtc.Ticks,
                NativeLength = nativeInfo.Length, NativeWrite = nativeInfo.LastWriteTimeUtc.Ticks, NativeCreate = nativeInfo.CreationTimeUtc.Ticks,
                Bytes = bytes, Relationship = relationship, LastUseUtc = DateTime.UtcNow
            };
        }
    }
    private byte[] VerifyNative(DqixModelContext context, CancellationToken token)
    {
        if (context == null) throw new ArgumentNullException("context");
        context.VerifiedSourceRelationship = null;
        Check(String.IsNullOrEmpty(context.IndexError), context.IndexError ?? "Unavailable metadata.");
        if (context.Loose)
        {
            // A user-opened file is read where it lives. Nothing else about the context is library-bound:
            // no inventory hash, no wrapper chain and no clips, and the same source/native hash check runs.
            string opened = Path.GetFullPath(context.NativePath);
            Check(!opened.StartsWith("\\\\", StringComparison.Ordinal) && opened.IndexOf('\0') < 0, "Only explicit local paths are allowed.");
            Check(File.Exists(opened), "The opened model file is missing.");
            Check(HashText(context.SourceSHA256) && HashText(context.NativeSHA256), "The opened model needs exact source and native hashes.");
            string looseKey = "loose|" + workspace + "|" + context.Id + "|" + opened;
            byte[] remembered; string rememberedRelationship;
            if (TryGetVerifiedNative(looseKey, opened, opened, context, out remembered, out rememberedRelationship))
            {
                context.VerifiedSourceRelationship = rememberedRelationship;
                return remembered;
            }
            byte[] openedBytes = ReadBytes(opened, 8388608, token);
            Check(Same(HashBytes(openedBytes), context.NativeSHA256) && Same(context.SourceSHA256, context.NativeSHA256), "The opened model changed after it was read.");
            string looseRelationship = "Opened file read directly from its own path; no library binding.";
            context.VerifiedSourceRelationship = looseRelationship;
            RememberVerifiedNative(looseKey, opened, opened, context, openedBytes, looseRelationship);
            return openedBytes;
        }
        Check(HashText(context.SourceSHA256) && HashText(context.NativeSHA256) && Identity(context) == context.Id,
            "Model context identity changed; rebuild the index.");
        if (!String.IsNullOrEmpty(context.InventorySHA256))
            Check(Same(Hash(LocalPath(workspace, @"TEXTURE_EXPORT\files.csv"), token), context.InventorySHA256),
                "Native inventory changed; rebuild the index.");
        string source = LocalPath(workspace, context.SourcePath), native = LocalPath(workspace, context.NativePath);
        string nativeKey = "library|" + workspace + "|" + context.Id;
        byte[] cachedNative; string cachedRelationship;
        if (TryGetVerifiedNative(nativeKey, source, native, context, out cachedNative, out cachedRelationship))
        {
            context.VerifiedSourceRelationship = cachedRelationship;
            return cachedNative;
        }
        var original = ReadBytes(source, 33554432, token);
        // Decoded workspaces usually name the same file as original and native; read and hash it once.
        byte[] decoded = Same(source, native) ? original : ReadBytes(native, 8388608, token);
        string originalHash = HashBytes(original), decodedHash = Object.ReferenceEquals(original, decoded) ? originalHash : HashBytes(decoded);
        Check(Same(originalHash, context.SourceSHA256) && Same(decodedHash, context.NativeSHA256), "Native/original source hash changed; preview unavailable.");
        string relationship = "Byte-identical original/native BMD0 payload.";
        if (!Object.ReferenceEquals(original, decoded) && !original.SequenceEqual(decoded))
        {
            byte[] current;
            if (String.IsNullOrEmpty(context.WrapperChain))
            {
                Check(options.HelperHashes.ContainsKey("DqixAssetContainers.cs"), "NARC source proof helper is not startup-bound.");
                var match = DqixAssetContainers.FindUniqueNarcMember(original, decoded, token);
                current = NarcMember(original, match.Index, match.Offset, match.Length);
                relationship = String.Format(CultureInfo.InvariantCulture,
                    "Derived unique exact NARC member: index={0}; offset={1}; length={2}. Original WrapperChain unchanged.",
                    match.Index, match.Offset, match.Length);
            }
            else
            {
                current = original; var steps = context.WrapperChain.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                Check(steps.Length > 0 && steps.Length <= 6, "Wrapper chain depth limit.");
                foreach (string step in steps)
                {
                    token.ThrowIfCancellationRequested();
                    var fields = Serializer().Deserialize<Dictionary<string, object>>(step); object kind;
                    Check(fields.TryGetValue("Type", out kind), "Missing wrapper type.");
                    if ((string)kind == "LZ10") current = Lz10(current, token);
                    else if ((string)kind == "NARC") current = NarcMember(current, Convert.ToInt32(fields["Index"]), Convert.ToInt32(fields["Offset"]), Convert.ToInt32(fields["Length"]));
                    else throw new InvalidDataException("Unsupported verified wrapper operation: " + kind);
                }
                relationship = "Explicit wrapper chain verified by exact original/member bytes.";
            }
            Check(current.SequenceEqual(decoded), "Decoded model does not match the actual exact archive member.");
        }
        Check(decoded.Length >= 16 && Encoding.ASCII.GetString(decoded, 0, 4) == "BMD0", "Resource contains no native model header.");
        token.ThrowIfCancellationRequested();
        Check(Same(HashUnlinked(source, token), context.SourceSHA256) && Same(HashUnlinked(native, token), context.NativeSHA256),
            "Native/original source changed during relationship verification.");
        context.VerifiedSourceRelationship = relationship;
        RememberVerifiedNative(nativeKey, source, native, context, decoded, relationship);
        return decoded;
    }
    static string Name(byte[] bytes, int offset)
    {
        Check(offset >= 0 && offset <= bytes.Length - 16, "Native name bounds.");
        byte[] name = bytes.Skip(offset).Take(16).ToArray();
        return DqixTextureEvidence.DisplayName(name);
    }
    static string ConverterLabel(byte[] name)
    {
        Check(name != null && name.Length == 16, "Native converter label bounds.");
        int end = 16; while (end > 0 && name[end - 1] == 0) end--;
        if (end == 0) return "_";
        return new String(name.Take(end).Select(b => b >= 65 && b <= 90 || b >= 97 && b <= 122 ||
            b >= 48 && b <= 57 ? (char)b : '_').ToArray());
    }
    // DS textures and material channels store colour as RGB555. Expanding by v*255/31 (equivalently (v<<3)|(v>>2))
    // reproduces the full 0..255 range; assigning the raw 5-bit value renders near-black.
    static int Expand555(int value) { return (value << 3) | (value >> 2); }
    // Ordered (BlockOffset, ModelIndex) pairs: one global ordinal per native model, in the exact order the
    // material bindings enumerate them. Several MDL0 blocks may each restart their model index at zero, so the
    // pair (not the bare index) identifies a native model.
    static List<KeyValuePair<int, int>> NativeModels(List<DqixTextureEvidence.StaticMaterialBinding> bindings)
    {
        var models = new List<KeyValuePair<int, int>>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in bindings)
            if (seen.Add(binding.BlockOffset + "|" + binding.ModelIndex)) models.Add(new KeyValuePair<int, int>(binding.BlockOffset, binding.ModelIndex));
        return models;
    }
    static int NativeModelOrdinal(List<KeyValuePair<int, int>> models, int block, int model)
    {
        for (int i = 0; i < models.Count; i++) if (models[i].Key == block && models[i].Value == model) return i;
        return -1;
    }
    static string AddressKey(int block, int model, int material)
    {
        return block + "|" + model + "|" + material;
    }
    internal static List<Addressing> MaterialAddresses(byte[] bytes, List<DqixTextureEvidence.StaticMaterialBinding> bindings)
    {
        Check(bindings.Count > 0, "Native material bindings are unavailable.");
        // Coverage runs across every MDL0 block and every model in each block (retail files carry one model per
        // block; a single block may itself declare several models). Result order is block, model, material so a
        // single-model resource still indexes by material.
        var result = new List<Addressing>();
        foreach (var blockGroup in bindings.GroupBy(b => b.BlockOffset))
        {
            int block = blockGroup.Key, dictionary = block + 8, count = bytes[dictionary + 1], data = dictionary + 12 + count * 4 + 4;
            foreach (var modelGroup in blockGroup.GroupBy(b => b.ModelIndex))
            {
                int modelIndex = modelGroup.First().ModelIndex;
                Check(modelIndex >= 0 && modelIndex < count, "Native model index exceeds the models dictionary.");
                int model = checked(block + U32(bytes, data + modelIndex * 4)), end = checked(model + U32(bytes, model));
                int material = checked(model + U32(bytes, model + 8)), md = material + 4, n = bytes[md + 1], entries = md + 12 + n * 4 + 4;
                Check(n == modelGroup.Count(), "Native material count disagrees with the material dictionary.");
                foreach (var pair in modelGroup)
                {
                    int i = pair.MaterialIndex;
                    Check(i >= 0 && i < n, "Native material index exceeds the material dictionary.");
                    int offset = checked(material + U32(bytes, entries + i * 4));
                    Check(offset >= material && offset <= end - 44 && U16(bytes, offset + 2) >= 44, "Native material data bounds.");
                    var a = new Addressing { Offset = offset, MaterialName = DqixTextureEvidence.DisplayName(bytes.Skip(entries + n * 4 + i * 16).Take(16).ToArray()),
                        ModelName = DqixTextureEvidence.DisplayName(pair.ModelNameBytes),
                        MaterialNameBytes = bytes.Skip(entries + n * 4 + i * 16).Take(16).ToArray(),
                        ModelNameBytes = (byte[])pair.ModelNameBytes.Clone(), CallbackType = bytes[model + 22],
                        Block = block, ModelInBlock = modelIndex, Material = i,
                        DiffuseAmbient = BitConverter.ToUInt32(bytes, offset + 4),
                        SpecularEmission = BitConverter.ToUInt32(bytes, offset + 8),
                        PolygonAttr = BitConverter.ToUInt32(bytes, offset + 12),
                        Parameters = BitConverter.ToUInt32(bytes, offset + 20), Mask = BitConverter.ToUInt32(bytes, offset + 24),
                        Flags = U16(bytes, offset + 30), Width = U16(bytes, offset + 32), Height = U16(bytes, offset + 34) };
                    a.ConverterMaterialName = ConverterLabel(a.MaterialNameBytes); a.ConverterModelName = ConverterLabel(a.ModelNameBytes);
                    int size = U16(bytes, offset + 2), cursor = offset + 44;
                    // A textureless material (no texture-list reference) with zero native width/height and a zero
                    // TEXIMAGE_PARAM is a flat-coloured material: it carries a native diffuse colour and no texture,
                    // so it resolves to that colour rather than being marked unsupported. Every other material follows
                    // the original bounded texture path unchanged, and the Mask == 0xffffffff check still applies to all.
                    bool flat = pair.Reason == "material-has-no-texture-list-reference" &&
                        a.Width == 0 && a.Height == 0 && a.Parameters == 0;
                    try
                    {
                        Check(size <= end - offset, "Native material size/dimensions are unsupported.");
                        Check(flat || (a.Width > 0 && a.Height > 0 && a.Width <= 1024 && a.Height <= 1024),
                            "Native material size/dimensions are unsupported.");
                        Check(a.Mask == 0xffffffff, "Unresolved native material field24 semantics.");
                        if (flat)
                        {
                            a.FlatColor = true;
                            a.FlatR = Expand555((int)(a.DiffuseAmbient & 0x1f));
                            a.FlatG = Expand555((int)((a.DiffuseAmbient >> 5) & 0x1f));
                            a.FlatB = Expand555((int)((a.DiffuseAmbient >> 10) & 0x1f));
                        }
                        else
                        {
                            Check((a.Flags & 0x2000) == 0, "Explicit native 4x4 texture matrix is unsupported.");
                            if ((a.Flags & 1) != 0)
                            {
                                Check(a.CallbackType == 3, "Unproven native texture matrix callback type.");
                                if ((a.Flags & 2) == 0)
                                {
                                    Check(cursor <= offset + size - 8, "Truncated native texture scale.");
                                    a.ScaleX = BitConverter.ToInt32(bytes, cursor); a.ScaleY = BitConverter.ToInt32(bytes, cursor + 4); cursor += 8;
                                }
                                Check((a.Flags & 4) != 0, "Native texture rotation is not enabled in the bounded SRT proof.");
                                if ((a.Flags & 8) == 0)
                                {
                                    Check(cursor <= offset + size - 8, "Truncated native texture translation.");
                                    a.TranslateX = BitConverter.ToInt32(bytes, cursor); a.TranslateY = BitConverter.ToInt32(bytes, cursor + 4); cursor += 8;
                                }
                                Check(Math.Abs((long)a.ScaleX) <= 1048576 && Math.Abs((long)a.ScaleY) <= 1048576 &&
                                    Math.Abs((long)a.TranslateX) <= 1048576 && Math.Abs((long)a.TranslateY) <= 1048576, "Native SRT exceeds bounded static support.");
                            }
                        }
                    }
                    catch (InvalidDataException error) { a.UnsupportedReason = error.Message; }
                    result.Add(a);
                }
            }
        }
        return result;
    }
    public static void ResolveTextureTransform(Addressing mode, DqixTextureEvidence.Texture texture)
    {
        Check(mode != null && texture != null && String.IsNullOrEmpty(mode.UnsupportedReason), mode == null ?
            "Missing native material addressing." : mode.UnsupportedReason ?? "Missing native texture.");
        Check(mode.Width > 0 && mode.Height > 0 && mode.Width <= 1024 && mode.Height <= 1024 &&
            texture.Width > 0 && texture.Height > 0 && texture.Width <= 1024 && texture.Height <= 1024, "Native transform dimension bounds.");
        uint parameters = mode.Parameters | texture.Params;
        Check((parameters >> 30) < 2, "Normal/position generated native texture coordinates are unsupported.");
        bool extensions = (mode.Flags & 1) != 0;
        Check(!extensions || ((parameters >> 30) == 1 && mode.CallbackType == 3 && (mode.Flags & 4) != 0 &&
            (mode.Flags & 0x2000) == 0), "Native SRT requires proven type3 nonrotated TEXCOORD matrix mode.");
        double factorU = (double)mode.Width / texture.Width, factorV = (double)mode.Height / texture.Height;
        mode.UMultiplier = factorU; mode.VMultiplier = factorV; mode.UOffset = mode.VOffset = 0;
        if (extensions)
        {
            Check(texture.OriginalWidth > 0 && texture.OriginalHeight > 0 &&
                texture.OriginalWidth <= texture.Width && texture.OriginalHeight <= texture.Height, "Missing/invalid original TEX0 dimensions.");
            Check(((long)texture.OriginalWidth << 12) % mode.Width == 0 &&
                ((long)texture.OriginalHeight << 12) % mode.Height == 0, "Nonexact native link-scale division needs additional fixed-point evidence.");
            int linkX = (int)(((long)texture.OriginalWidth << 12) / mode.Width);
            int linkY = (int)(((long)texture.OriginalHeight << 12) / mode.Height);
            long translatedX = ((long)mode.TranslateX * mode.ScaleX) >> 12;
            long translatedY = (-(long)mode.TranslateY * mode.ScaleY) >> 12;
            long matrixX = -translatedX * mode.Width * 16;
            long matrixY = (4096L - mode.ScaleY - translatedY) * mode.Height * 16;
            Check(matrixX >= Int32.MinValue && matrixX <= Int32.MaxValue &&
                matrixY >= Int32.MinValue && matrixY <= Int32.MaxValue, "Native SRT matrix overflows bounded signed32 support.");
            matrixX = (matrixX * linkX) >> 12; matrixY = (matrixY * linkY) >> 12;
            long coefficientX = ((long)mode.ScaleX * linkX) >> 12;
            long coefficientY = ((long)mode.ScaleY * linkY) >> 12;
            Check(matrixX >= Int32.MinValue && matrixX <= Int32.MaxValue &&
                matrixY >= Int32.MinValue && matrixY <= Int32.MaxValue, "Linked native SRT matrix overflows signed32 support.");
            // Pinned converter bakes scale-only, but ignores combined SRT.
            bool converterBakedScale = (mode.Flags & 14) == 12;
            mode.UMultiplier = factorU * coefficientX / (converterBakedScale ? mode.ScaleX == 0 ? 1.0 : mode.ScaleX : 4096.0);
            mode.VMultiplier = factorV * coefficientY / (converterBakedScale ? mode.ScaleY == 0 ? 1.0 : mode.ScaleY : 4096.0);
            mode.UOffset = matrixX / (65536.0 * texture.Width);
            mode.VOffset = matrixY / (65536.0 * texture.Height);
        }
        mode.Parameters = parameters; mode.TransformResolved = true;
    }
    // Byte-exact 32bppArgb copy. `new Bitmap(source)` round-trips through GDI+'s premultiplied
    // compositing path, which zeroes the colour of fully transparent texels and rounds partial-alpha
    // texels by one step. SamplingAtlas samples these bytes directly, so the derived native-addressing
    // atlas must carry the admitted pixels unchanged rather than a compositing reconstruction of them.
    // Binds a material texture from another archive in the build, by unique exact name. The bank must
    // carry the texture once and its palette once; a name that two banks carry, or that no bank
    // carries, is refused with a reason, so nothing is guessed. The pixels are written into the
    // cache so the usual hash check applies, and the bank name stays on the binding as provenance.
    bool TryExternalTexture(Binding binding, DqixTextureEvidence.StaticMaterialBinding pair, CancellationToken token, out string verdict)
    {
        verdict = "";
        if (pair.TextureNameBytes == null || pair.TextureNameBytes.Length == 0) { verdict = "the material names no texture"; return false; }
        string wanted = DqixTextureEvidence.DisplayName(pair.TextureNameBytes).Trim();
        if (wanted.Length == 0) { verdict = "the material names an empty texture"; return false; }
        DqixNsbtxLibrary index = DqixNsbtxLibrary.Index(workspace);
        if (index == null) { verdict = "no prepared workspace to search"; return false; }
        string bankPath = index.BankFor(wanted);
        if (bankPath == null)
        {
            verdict = index.IsAmbiguous(wanted) ? "more than one archive carries " + wanted : "no archive carries " + wanted;
            return false;
        }
        token.ThrowIfCancellationRequested();
        DqixTextureEvidence.Resource bank;
        try { bank = DqixTextureEvidence.Read(bankPath); }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            verdict = "the archive " + Path.GetFileName(bankPath) + " did not read: " + error.Message;
            return false;
        }
        var textures = bank.Textures.Where(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, pair.TextureNameBytes)).ToArray();
        var palettes = pair.PaletteNameBytes == null
            ? new DqixTextureEvidence.Palette[0]
            : bank.Palettes.Where(p => DqixTextureEvidence.RawNameEquals(p.NameBytes, pair.PaletteNameBytes)).ToArray();
        if (textures.Length != 1 || palettes.Length > 1)
        {
            verdict = "the archive carries " + textures.Length + " texture(s) and " + palettes.Length + " palette(s) named that way";
            return false;
        }
        try
        {
            using (var decoded = DqixTextureEvidence.Decode(textures[0], palettes.Length == 1 ? palettes[0] : null))
            {
                if (decoded == null || decoded.Width <= 0) { verdict = "the texture did not decode"; return false; }
                string folder = Path.Combine(cache, "external");
                Directory.CreateDirectory(folder);
                string png = Path.Combine(folder, Key(wanted + "\n" + Path.GetFileName(bankPath)) + ".png");
                decoded.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                binding.PNGPath = png;
                binding.PNGHash = Hash(png, token);
                binding.Pixels = CopyPixels(decoded);
                binding.Alpha = HasTransparentPixel(decoded);
                binding.ExternalBank = Path.GetFileName(bankPath);
                token.ThrowIfCancellationRequested();
                return true;
            }
        }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            if (binding.Pixels != null) { binding.Pixels.Dispose(); binding.Pixels = null; }
            verdict = "the texture did not decode: " + error.Message;
            return false;
        }
    }

    // The first fallback after the exact admitted-row rule has no row: use only the game's own
    // binding evidence. Own TEX0 first (exact raw name and palette), then a sibling NSBTX, then the
    // proved area zone chain, then the gated build-wide identical-copy rule. Ambiguity, a missing
    // palette name and a refused transform give a verdict and leave the material untextured.
    static SameContainerArchiveSnapshot SameContainerArchive(string workspace, string source, string expectedNativeSHA256, CancellationToken token, out string memberName)
    {
        memberName = null;
        if (String.IsNullOrWhiteSpace(source)) return null;
        int separator = source.IndexOf('>');
        if (separator < 0) return null;
        string archiveRelative = source.Substring(0, separator).Trim().Replace('/', '\\');
        memberName = source.Substring(separator + 1).Trim();
        if (archiveRelative.Length == 0 || memberName.Length == 0) return null;
        string archivePath = LocalPath(workspace, Path.Combine("UNPACKED", "data", archiveRelative));
        DqixViewerStartup.NoLinks(archivePath);
        FileInfo info = new FileInfo(archivePath);
        Check(info.Exists && info.Length > 0 && info.Length <= 128L * 1024L * 1024L, "The model's source GP2 container is unavailable or exceeds the bounded size.");
        SameContainerArchiveSnapshot archiveSnapshot;
        lock (sameContainerArchiveGate)
        {
            SameContainerArchiveSnapshot snapshot;
            if (sameContainerArchives.TryGetValue(archivePath, out snapshot) && snapshot.Length == info.Length && snapshot.LastWriteTicks == info.LastWriteTimeUtc.Ticks)
                archiveSnapshot = snapshot;
            else
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes = ReadBytes(archivePath, 128 * 1024 * 1024, token);
                if (sameContainerArchives.Count >= 8) sameContainerArchives.Clear();
                archiveSnapshot = new SameContainerArchiveSnapshot { Length = info.Length, LastWriteTicks = info.LastWriteTimeUtc.Ticks, Archive = DqixGpcVerifier.Read(bytes) };
                sameContainerArchives[archivePath] = archiveSnapshot;
            }
        }
        string resolvedMemberName = memberName;
        DqixGpcVerifier.Member[] modelMembers = archiveSnapshot.Archive.Members.Where(m => String.Equals(m.Name, resolvedMemberName, StringComparison.Ordinal) && Same(m.SHA256, expectedNativeSHA256)).ToArray();
        if (modelMembers.Length != 1) return null;
        if (!archiveSnapshot.TextureBanksBuilt)
        {
            lock (sameContainerArchiveGate)
            {
                if (!archiveSnapshot.TextureBanksBuilt)
                {
                    archiveSnapshot.TextureBanks = new Dictionary<string, List<DqixGpcVerifier.Member>>(StringComparer.Ordinal);
                    foreach (DqixGpcVerifier.Member bank in archiveSnapshot.Archive.Members.Where(m => m.Name.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase)))
                    {
                        token.ThrowIfCancellationRequested();
                        string bankIdentity = source.Substring(0, source.IndexOf('>')).Trim() + "!" + bank.Name + "[index=" + bank.Index.ToString(CultureInfo.InvariantCulture) + ";sha256=" + bank.SHA256 + "]";
                        DqixNsbtxBankCache.Parsed parsed;
                        try { parsed = DqixNsbtxBankCache.ParsedFor(bank.Data, bankIdentity, bank.Data.Length); }
                        catch (Exception error) { if (error is OperationCanceledException) throw; continue; }
                        foreach (string name in parsed.Textures.Select(t => t.Name).Where(n => !String.IsNullOrEmpty(n)).Distinct(StringComparer.Ordinal))
                        {
                            List<DqixGpcVerifier.Member> members;
                            if (!archiveSnapshot.TextureBanks.TryGetValue(name, out members)) archiveSnapshot.TextureBanks[name] = members = new List<DqixGpcVerifier.Member>();
                            members.Add(bank);
                        }
                    }
                    archiveSnapshot.TextureBanksBuilt = true;
                }
            }
        }
        return archiveSnapshot;
    }

    static bool TrySameContainerTexture(string workspace, string source, string expectedNativeSHA256, Binding binding,
        DqixTextureEvidence.StaticMaterialBinding pair, DqixNsbmdModel probe, CancellationToken token, out string verdict)
    {
        verdict = "";
        if (pair.PaletteNameBytes == null)
        { verdict = "same-container rule requires the material's exact texture and palette names"; return false; }
        string textureName = DqixTextureEvidence.DisplayName(pair.TextureNameBytes);
        string paletteName = DqixTextureEvidence.DisplayName(pair.PaletteNameBytes);
        if (String.IsNullOrEmpty(textureName) || textureName.StartsWith("raw16:", StringComparison.Ordinal) ||
            String.IsNullOrEmpty(paletteName) || paletteName.StartsWith("raw16:", StringComparison.Ordinal))
        { verdict = "same-container rule requires printable exact texture and palette names"; return false; }
        string memberName;
        SameContainerArchiveSnapshot archiveSnapshot;
        try { archiveSnapshot = SameContainerArchive(workspace, source, expectedNativeSHA256, token, out memberName); }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            verdict = "the source GP2 container could not be read for same-container binding: " + error.Message;
            return false;
        }
        if (archiveSnapshot == null) { verdict = "the exact model member/hash was not proved in its source GP2 container"; return false; }
        int suffix = textureName.LastIndexOf('_');
        string textureStem = suffix > 0 && suffix < textureName.Length - 1 ? textureName.Substring(0, suffix) : textureName;
        var exactBanks = new List<KeyValuePair<DqixGpcVerifier.Member, DqixNsbtxBankCache.Parsed>>();
        List<DqixGpcVerifier.Member> banksForTexture;
        if (!archiveSnapshot.TextureBanks.TryGetValue(textureName, out banksForTexture)) banksForTexture = new List<DqixGpcVerifier.Member>();
        foreach (DqixGpcVerifier.Member bank in banksForTexture)
        {
            token.ThrowIfCancellationRequested();
            string bankIdentity = source.Substring(0, source.IndexOf('>')).Trim() + "!" + bank.Name + "[index=" + bank.Index.ToString(CultureInfo.InvariantCulture) + ";sha256=" + bank.SHA256 + "]";
            DqixNsbtxBankCache.Parsed parsed;
            try { parsed = DqixNsbtxBankCache.ParsedFor(bank.Data, bankIdentity, bank.Data.Length); }
            catch (Exception error) { if (error is OperationCanceledException) throw; continue; }
            int textureMatches = parsed.Textures.Count(t => String.Equals(t.Name, textureName, StringComparison.Ordinal));
            int paletteMatches = parsed.PaletteNames.Count(p => String.Equals(p, paletteName, StringComparison.Ordinal));
            if (textureMatches == 1 && paletteMatches == 1) exactBanks.Add(new KeyValuePair<DqixGpcVerifier.Member, DqixNsbtxBankCache.Parsed>(bank, parsed));
        }
        binding.BindingCandidateCount = exactBanks.Count;
        var stemBanks = exactBanks.Where(candidate => String.Equals(Path.GetFileNameWithoutExtension(candidate.Key.Name), textureStem, StringComparison.Ordinal)).ToArray();
        if (stemBanks.Length != 1)
        { verdict = "same-container exact texture/palette candidates=" + exactBanks.Count.ToString(CultureInfo.InvariantCulture) + "; matching bank stems=" + stemBanks.Length.ToString(CultureInfo.InvariantCulture) + "; exactly one stem match is required"; return false; }
        DqixGpcVerifier.Member chosenBank = stemBanks[0].Key;
        DqixNsbtxBankCache.Parsed chosenParsed = stemBanks[0].Value;
        string chosenIdentity = source.Substring(0, source.IndexOf('>')).Trim() + "!" + chosenBank.Name + "[index=" + chosenBank.Index.ToString(CultureInfo.InvariantCulture) + ";sha256=" + chosenBank.SHA256 + "]";
        binding.ChosenBankIdentity = chosenIdentity;
        DqixNsbmdTexture texture = chosenParsed.Find(textureName);
        int paletteIndex = -1;
        for (int i = 0; i < chosenParsed.PaletteNames.Count; i++)
            if (String.Equals(chosenParsed.PaletteNames[i], paletteName, StringComparison.Ordinal)) { paletteIndex = i; break; }
        if (texture == null || paletteIndex < 0) { verdict = "the unique stem-matching bank lost its exact texture/palette during decode"; return false; }
        byte[] rgba = DqixNsbtxBankCache.Decode(chosenParsed, texture, paletteIndex);
        if (rgba == null) { verdict = "the unique stem-matching bank did not decode pixels"; return false; }
        string provenance = "rule-chosen same-container GP2 bank; candidates=" + exactBanks.Count.ToString(CultureInfo.InvariantCulture) + "; chosen=" + chosenIdentity;
        DqixNsbmdTexture chosenTexture = DqixNsbtxBankCache.Copy(texture, rgba, paletteIndex, chosenParsed.Palettes.Count, chosenIdentity, provenance);
        chosenTexture.BindingCandidateCount = exactBanks.Count;
        chosenTexture.ChosenBankIdentity = chosenIdentity;
        probe.Textures.Add(chosenTexture);
        probe.Palettes.AddRange(chosenParsed.Palettes);
        probe.PaletteNames.AddRange(chosenParsed.PaletteNames);
        if (!AcceptGameRuleTexture(binding, pair, probe, chosenTexture, provenance, token, out verdict)) return false;
        binding.BindingCandidateCount = exactBanks.Count;
        binding.ChosenBankIdentity = chosenIdentity;
        return true;
    }

    static bool TryGameRuleTexture(string workspace, Binding binding, DqixTextureEvidence.StaticMaterialBinding pair,
        byte[] native, string nativePath, string source, string expectedNativeSHA256, DqixTextureEvidence.Resource ownResource,
        GameRuleCache cache, CancellationToken token, out string verdict)
    {
        verdict = "";
        if (pair == null || pair.TextureNameBytes == null || pair.TextureNameBytes.Length != 16 ||
            Array.IndexOf(pair.TextureNameBytes, (byte)0) == 0)
        { verdict = "the material names no texture"; return false; }
        string texName = DqixTextureEvidence.DisplayName(pair.TextureNameBytes);
        string palName = pair.PaletteNameBytes == null ? null : DqixTextureEvidence.DisplayName(pair.PaletteNameBytes);
        bool directColour = pair.PaletteNameBytes == null;
        DqixNsbmdModel probe = new DqixNsbmdModel();
        probe.ModelName = Path.GetFileNameWithoutExtension(nativePath);
        DqixNsbmdMaterial synthetic = new DqixNsbmdMaterial();
        synthetic.Name = "fallback"; synthetic.TextureName = texName; synthetic.PaletteName = palName;
        probe.Materials.Add(synthetic);
        token.ThrowIfCancellationRequested();

        // 1. Own TEX0 from the verified decoded native copy. Own texels are primary: when the
        // material names one, do not look in a bank.
        if (ownResource != null)
        {
            var ownTextures = ownResource.Textures.Where(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, pair.TextureNameBytes)).ToArray();
            if (ownTextures.Length > 1) { verdict = "the model TEX0 carries more than one texture with that raw name"; return false; }
            if (ownTextures.Length == 1)
            {
                DqixTextureEvidence.Texture ownTexture = ownTextures[0];
                var ownPalettes = directColour ? new DqixTextureEvidence.Palette[0] :
                    ownResource.Palettes.Where(p => DqixTextureEvidence.RawNameEquals(p.NameBytes, pair.PaletteNameBytes)).ToArray();
                if (ownPalettes.Length > 1) { verdict = "the model TEX0 carries more than one palette with that raw name"; return false; }
                if (directColour && ownTexture.Format != 7)
                { verdict = "the material names no palette but the model TEX0 texture is format " + ownTexture.Format; return false; }
                if (!directColour && ownPalettes.Length == 0)
                { verdict = "the model TEX0 texture has no matching palette"; return false; }
                if (ownTexture.Width <= 0 || ownTexture.Height <= 0 || ownTexture.Width > 1024 || ownTexture.Height > 1024)
                { verdict = "the model TEX0 texture dimensions are outside the preview limit"; return false; }
                Bitmap pixels = null;
                try
                {
                    using (var decoded = DqixTextureEvidence.Decode(ownTexture, directColour ? null : ownPalettes[0]))
                    {
                        if (decoded == null || decoded.Width != ownTexture.Width || decoded.Height != ownTexture.Height)
                        { verdict = "the model TEX0 texture did not decode"; return false; }
                        pixels = CopyPixels(decoded);
                    }
                    string hash = HashBitmap(pixels);
                    bool alpha = HasTransparentPixel(pixels);
                    ResolveTextureTransform(binding.Address, ownTexture);
                    binding.Pixels = pixels; pixels = null;
                    binding.Alpha = alpha; binding.NativeTexture = true;
                    binding.TextureOrigin = "the model's own TEX0";
                    binding.TextureContentHash = hash;
                    binding.Reason = "";
                    token.ThrowIfCancellationRequested();
                    return true;
                }
                catch (Exception error)
                {
                    if (error is OperationCanceledException) throw;
                    verdict = "the model TEX0 texture was refused: " + error.Message;
                    return false;
                }
                finally { if (pixels != null) pixels.Dispose(); }
            }
        }

        DqixNsbmdModel resolved = cache.Resolved;
        if (!cache.Attempted)
        {
            cache.Attempted = true;
            try { resolved = DqixNsbmd.Read(native, nativePath); cache.Resolved = resolved; }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                cache.Error = "the native model did not read for texture lookup: " + error.Message;
            }
        }
        if (resolved == null) { verdict = cache.Error ?? "the native model did not read for texture lookup"; return false; }
        probe.ModelName = resolved.ModelName;

        // A model with no own TEX0 can use a rule-chosen bank only when its exact source GP2 member,
        // exact texture/palette pair, and one unique texture-stem bank member all agree.
        int sourceSeparator = source == null ? -1 : source.IndexOf('>');
        string sourceContainerExtension = sourceSeparator > 0 ? Path.GetExtension(source.Substring(0, sourceSeparator).Trim()) : "";
        if (ownResource != null && ownResource.Textures.Count == 0 && String.Equals(sourceContainerExtension, ".gp2", StringComparison.OrdinalIgnoreCase))
        {
            string sameContainerVerdict;
            if (TrySameContainerTexture(workspace, source, expectedNativeSHA256, binding, pair, probe, token, out sameContainerVerdict)) return true;
            if (!String.IsNullOrEmpty(sameContainerVerdict)) verdict = sameContainerVerdict;
        }

        // Bank name lookup uses the parsed printable names; the model's own TEX0 above already
        // matched the exact raw 16 bytes, so a non-printable name that the model itself carries is
        // already bound.
        if (texName.StartsWith("raw16:", StringComparison.Ordinal))
        { verdict = "the texture name is not printable ASCII"; return false; }
        if (palName != null && palName.StartsWith("raw16:", StringComparison.Ordinal))
        { verdict = "the palette name is not printable ASCII"; return false; }
        if (texName.Trim().Length == 0) { verdict = "the material names an empty texture"; return false; }

        // 2. Game banks, in the same order as the export reader: sibling NSBTX file, proved area
        // zone chain, then the gated build-wide identical-copy rule. The one-material probe model
        // keeps this binding's exact texture and palette names.
        string directory = Path.GetDirectoryName(nativePath);
        if (!String.IsNullOrEmpty(directory) && Directory.Exists(directory))
        {
            string stem = Path.GetFileNameWithoutExtension(nativePath);
            string exact = Path.Combine(directory, stem + ".nsbtx");
            string sibling = File.Exists(exact) ? exact : null;
            if (sibling == null)
            {
                string[] candidates = Directory.GetFiles(directory, "*.nsbtx");
                if (candidates.Length == 1) sibling = candidates[0];
            }
            if (sibling != null)
            {
                try
                {
                    string origin = "sibling bank " + Path.GetFileName(sibling);
                    int added = DqixNsbtx.AttachNames(File.ReadAllBytes(sibling), probe, sibling,
                        new List<string> { texName }, origin, 0);
                    DqixNsbmdTexture siblingTexture = added > 0 ? probe.FindTexture(texName) : null;
                    if (siblingTexture != null)
                        return AcceptGameRuleTexture(binding, pair, probe, siblingTexture, origin, token, out verdict);
                    verdict = "the sibling bank " + Path.GetFileName(sibling) + " does not carry " + texName;
                }
                catch (Exception error)
                {
                    if (error is OperationCanceledException) throw;
                    verdict = "the sibling bank was refused: " + error.Message;
                }
            }
        }

        string zoneName = Path.GetFileNameWithoutExtension(nativePath);
        DqixZoneBankIndex zones = DqixZoneBankIndex.Index(workspace);
        bool provedChain = false;
        if (zones != null)
        {
            try
            {
                provedChain = zones.HasChain(probe, zoneName);
                int resolvedCount = zones.Attach(probe, zoneName, token);
                DqixNsbmdTexture zoneTexture = resolvedCount > 0 ? probe.FindTexture(texName) : null;
                if (zoneTexture != null)
                {
                    string origin = String.IsNullOrEmpty(zoneTexture.Provenance) ? "area bank chain" : zoneTexture.Provenance;
                    return AcceptGameRuleTexture(binding, pair, probe, zoneTexture, origin, token, out verdict);
                }
            }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                verdict = "the area bank chain was refused: " + error.Message;
            }
        }

        DqixNsbtxLibrary library = DqixNsbtxLibrary.Index(workspace);
        if (library != null)
        {
            try
            {
                int added = library.Attach(probe, token, provedChain);
                DqixNsbmdTexture libraryTexture = added > 0 ? probe.FindTexture(texName) : null;
                if (libraryTexture != null)
                {
                    string origin = String.IsNullOrEmpty(libraryTexture.Provenance) ? "unique-name fallback" : libraryTexture.Provenance;
                    return AcceptGameRuleTexture(binding, pair, probe, libraryTexture, origin, token, out verdict);
                }
                verdict = provedChain
                    ? "the proved area chain does not carry " + texName + "; a single copy in another bank is refused for this model"
                    : "no bank carries " + texName + " with identical copies only";
            }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                verdict = "the bank search was refused: " + error.Message;
            }
        }
        if (String.IsNullOrEmpty(verdict)) verdict = "no bank carries " + texName;
        return false;
    }

    static bool AcceptGameRuleTexture(Binding binding, DqixTextureEvidence.StaticMaterialBinding pair,
        DqixNsbmdModel probe, DqixNsbmdTexture texture, string origin, CancellationToken token, out string verdict)
    {
        verdict = "";
        if (texture == null || texture.Rgba == null || texture.Width <= 0 || texture.Height <= 0 ||
            texture.Width > 1024 || texture.Height > 1024 || texture.Rgba.Length != texture.Width * texture.Height * 4)
        { verdict = "the bank texture did not provide decodable pixels"; return false; }
        if (pair.PaletteNameBytes == null)
        {
            if (texture.Format != 7)
            { verdict = "the material names no palette but the bank texture is format " + texture.Format; return false; }
        }
        else
        {
            string palName = DqixTextureEvidence.DisplayName(pair.PaletteNameBytes);
            int wantedPalette = DqixNsbmd.PaletteIndexOf(probe, palName);
            if (wantedPalette < 0) { verdict = "the bank carries no palette named " + palName; return false; }
            if (texture.PaletteIndex != wantedPalette)
            { verdict = "the bank texture decodes with palette " + texture.PaletteIndex + " instead of palette " + wantedPalette; return false; }
        }
        Bitmap pixels = null;
        try
        {
            DqixTextureEvidence.Texture info = new DqixTextureEvidence.Texture();
            info.Name = texture.Name; info.Width = texture.Width; info.Height = texture.Height; info.Format = texture.Format;
            info.Params = texture.Parameters; info.OriginalWidth = texture.OriginalWidth; info.OriginalHeight = texture.OriginalHeight;
            ResolveTextureTransform(binding.Address, info);
            pixels = BitmapFromRgba(texture.Rgba, texture.Width, texture.Height);
            string hash = HashBitmap(pixels);
            bool alpha = HasTransparentPixel(pixels);
            token.ThrowIfCancellationRequested();
            binding.Pixels = pixels; pixels = null;
            binding.Alpha = alpha; binding.TextureOrigin = origin; binding.TextureContentHash = hash; binding.Reason = "";
            return true;
        }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            verdict = "the bank texture was refused: " + error.Message;
            return false;
        }
        finally { if (pixels != null) pixels.Dispose(); }
    }

    static Bitmap BitmapFromRgba(byte[] rgba, int width, int height)
    {
        if (rgba == null || width <= 0 || height <= 0 || rgba.Length != width * height * 4)
            throw new InvalidDataException("Decoded RGBA buffer does not match its texture dimensions.");
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var area = new Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] line = new byte[width * 4];
            for (int y = 0; y < height; y++)
            {
                int start = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    line[x * 4 + 0] = rgba[start + x * 4 + 2];
                    line[x * 4 + 1] = rgba[start + x * 4 + 1];
                    line[x * 4 + 2] = rgba[start + x * 4 + 0];
                    line[x * 4 + 3] = rgba[start + x * 4 + 3];
                }
                Marshal.Copy(line, 0, IntPtr.Add(data.Scan0, y * data.Stride), line.Length);
            }
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    static string HashBitmap(Bitmap bitmap)
    {
        using (var sha = SHA256.Create())
        {
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = bitmap.Width * 4; var line = new byte[bytes];
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, bytes);
                    sha.TransformBlock(line, 0, bytes, line, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
            finally { bitmap.UnlockBits(data); }
        }
    }

    static Bitmap CopyPixels(Bitmap source)
    {
        var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        var area = new Rectangle(0, 0, source.Width, source.Height);
        var from = source.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var target = copy.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] line = new byte[source.Width * 4];
                for (int y = 0; y < source.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(from.Scan0, y * from.Stride), line, 0, line.Length);
                    Marshal.Copy(line, 0, IntPtr.Add(target.Scan0, y * target.Stride), line.Length);
                }
            }
            finally { copy.UnlockBits(target); }
        }
        finally { source.UnlockBits(from); }
        return copy;
    }
    static bool EqualPixels(Bitmap first, Bitmap second, CancellationToken token)
    {
        if (first.Width != second.Width || first.Height != second.Height) return false;
        var area = new Rectangle(0, 0, first.Width, first.Height);
        var left = first.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var right = second.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = first.Width * 4; byte[] a = new byte[bytes], b = new byte[bytes];
                for (int y = 0; y < first.Height; y++)
                {
                    token.ThrowIfCancellationRequested();
                    Marshal.Copy(IntPtr.Add(left.Scan0, y * left.Stride), a, 0, bytes);
                    Marshal.Copy(IntPtr.Add(right.Scan0, y * right.Stride), b, 0, bytes);
                    for (int i = 0; i < bytes; i++) if (a[i] != b[i]) return false;
                }
                return true;
            }
            finally { second.UnlockBits(right); }
        }
        finally { first.UnlockBits(left); }
    }
    static bool HasTransparentPixel(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int bytes = bitmap.Width * 4; var line = new byte[bytes];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, bytes);
                for (int i = 3; i < bytes; i += 4) if (line[i] < 255) return true;
            }
            return false;
        }
        finally { bitmap.UnlockBits(data); }
    }
    // A DS direct-colour texture (format 7) stores its RGB555 colour in the texel itself, so it legitimately has
    // no palette: the admitted native row carries no palette source, relative path, hash or raw name, and the
    // material references the texture with no palette-list entry. Binding still anchors to the exact native
    // texture name/entry/offset/format below; the exactly-one-candidate rule is never relaxed.
    static bool DirectColourTexture(DqixTextureEvidence.StaticMaterialBinding pair, Metadata m)
    {
        return pair.PaletteNameBytes == null && m.DSFormat == 7 && String.IsNullOrEmpty(m.PaletteSHA256) &&
            String.IsNullOrEmpty(m.PaletteDecodedRelativePath) && String.IsNullOrEmpty(m.PaletteNameBytes);
    }
    // Production binding for exports that have no preview context: the exact same own-TEX0, sibling,
    // proved area chain and gated library rules ResolveBindings falls back to. No independent search.
    public static List<DqixModelExportTexture> ResolveGameRuleExportBindings(string nativePath, string workspace, CancellationToken token)
    {
        if (String.IsNullOrEmpty(nativePath)) throw new ArgumentException("A model path is required.");
        // A bare relative name has no directory part until it is resolved against the working folder.
        nativePath = Path.GetFullPath(nativePath);
        FileInfo info = new FileInfo(nativePath);
        if (!info.Exists) throw new FileNotFoundException("Model source is missing.", nativePath);
        if (info.Length <= 0 || info.Length > DqixNsbmd.MaxBytes)
            throw new InvalidDataException("Model size " + info.Length + " is outside the reader's limit.");
        byte[] native = File.ReadAllBytes(nativePath);
        List<DqixTextureEvidence.StaticMaterialBinding> nativePairs;
        try { nativePairs = DqixTextureEvidence.ReadStaticMaterialBindings(nativePath); }
        catch (InvalidDataException) { throw; }
        var models = NativeModels(nativePairs);
        List<Addressing> addresses;
        try { addresses = MaterialAddresses(native, nativePairs); }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            var failed = new List<DqixModelExportTexture>();
            foreach (var pair in nativePairs)
                failed.Add(new DqixModelExportTexture { Model = NativeModelOrdinal(models, pair.BlockOffset, pair.ModelIndex),
                    Material = pair.MaterialIndex, Reason = error.Message });
            return failed;
        }
        var addressLookup = new Dictionary<string, Addressing>(StringComparer.Ordinal);
        foreach (var address in addresses) addressLookup[AddressKey(address.Block, address.ModelInBlock, address.Material)] = address;
        DqixTextureEvidence.Resource resource;
        try { resource = DqixTextureEvidence.ReadRawNamesForInspection(nativePath); }
        catch (Exception rawError)
        {
            if (rawError is OperationCanceledException) throw;
            try { resource = DqixTextureEvidence.Read(nativePath); }
            catch (Exception error) { if (error is OperationCanceledException) throw; resource = null; }
        }
        var gameRuleCache = new GameRuleCache();
        var result = new List<DqixModelExportTexture>();
        try
        {
            foreach (var pair in nativePairs)
            {
                token.ThrowIfCancellationRequested();
                Addressing address;
                addressLookup.TryGetValue(AddressKey(pair.BlockOffset, pair.ModelIndex, pair.MaterialIndex), out address);
                var exported = new DqixModelExportTexture
                {
                    Model = NativeModelOrdinal(models, pair.BlockOffset, pair.ModelIndex),
                    Material = pair.MaterialIndex,
                    MaterialName = address == null || String.IsNullOrEmpty(address.MaterialName) ? "material" + pair.MaterialIndex : address.MaterialName,
                    TextureName = pair.TextureNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.TextureNameBytes),
                    PaletteName = pair.PaletteNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.PaletteNameBytes),
                    Address = address
                };
                result.Add(exported);
                if (address == null) { exported.Reason = "Missing native material addressing."; continue; }
                exported.NativeAlpha = (int)((address.PolygonAttr >> 16) & 0x1f);
                exported.DoubleSided = (address.PolygonAttr & (1u << 6)) != 0;
                if (!String.IsNullOrEmpty(address.UnsupportedReason)) { exported.Reason = address.UnsupportedReason; continue; }
                bool flat = pair.Reason == "material-has-no-texture-list-reference" && address.FlatColor;
                if (flat)
                {
                    exported.FlatColor = true; exported.FlatR = address.FlatR; exported.FlatG = address.FlatG; exported.FlatB = address.FlatB;
                    exported.Reason = pair.Reason; exported.Disposition = "native flat material colour (no texture)";
                    continue;
                }
                if (pair.Reason != "" && pair.Reason != "material-has-no-texture-list-reference" && pair.Reason != "material-has-no-palette-list-reference")
                { exported.Reason = pair.Reason; continue; }
                Binding binding = new Binding { Model = exported.Model, Material = exported.Material, ModelName = address.ModelName, Address = address,
                    NativeAlpha = exported.NativeAlpha, DoubleSided = exported.DoubleSided };
                string verdict;
                bool gameRuleBound = TryGameRuleTexture(workspace, binding, pair, native, nativePath, null, null, resource, gameRuleCache, token, out verdict);
                exported.BindingCandidateCount = binding.BindingCandidateCount;
                exported.ChosenBankIdentity = binding.ChosenBankIdentity;
                if (gameRuleBound)
                {
                    exported.Pixels = binding.Pixels; binding.Pixels = null;
                    exported.Textured = exported.Pixels != null;
                    exported.Alpha = binding.Alpha; exported.NativeTexture = binding.NativeTexture;
                    exported.Provenance = String.IsNullOrEmpty(binding.TextureOrigin) ? "model TEX0" : binding.TextureOrigin;
                    exported.ContentSHA256 = String.IsNullOrEmpty(binding.TextureContentHash) ? HashBitmap(exported.Pixels) : binding.TextureContentHash;
                    exported.Width = exported.Pixels.Width; exported.Height = exported.Pixels.Height;
                    exported.Reason = "";
                    exported.Disposition = "bound from " + exported.Provenance;
                }
                else exported.Reason = "Game-rule binding refused: " + verdict;
            }
            return result;
        }
        catch { foreach (var item in result) item.Dispose(); throw; }
    }

    static string DisplayBindingName(string encoded)
    {
        if (String.IsNullOrEmpty(encoded)) return "";
        try { return DqixTextureEvidence.DisplayName(Convert.FromBase64String(encoded)); }
        catch (FormatException) { return encoded; }
    }

    // Export binding from an already admitted preview context: exact admitted rows first, then the same
    // game-rule fallback, so the GUI export uses the identical production bindings the preview showed.
    // Phase 6 native thumbnail generator: read-only verification accessors. They reuse the
    // exact VerifyNative / ReadAnimationMember hash and wrapper rules without changing cache policy.
    public byte[] VerifiedNativeBytes(DqixModelContext context, CancellationToken token)
    {
        return VerifyNative(context, token);
    }
    public byte[] VerifiedAnimationMemberBytes(DqixAnimationMember member, CancellationToken token)
    {
        if (member == null) throw new ArgumentNullException("member");
        byte[] bytes = ReadAnimationMember(member, token);
        Check(member.Bytes <= 0 || bytes.LongLength == member.Bytes, "Animation member byte length differs from its source context: " + member.Name);
        Check(HashText(member.SHA256) && Same(HashBytes(bytes), member.SHA256), "Animation member SHA-256 differs from its source context: " + member.Name);
        return bytes;
    }
    public List<DqixModelExportTexture> ResolveExportBindings(DqixModelContext context, CancellationToken token)
    {
        if (context == null) throw new ArgumentNullException("context");
        byte[] native = VerifyNative(context, token);
        string nativePath = context.NativePath;
        if (String.IsNullOrEmpty(nativePath) || !File.Exists(nativePath)) nativePath = LocalPath(workspace, context.NativePath);
        List<Binding> bindings = ResolveBindings(context, native, nativePath, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), token);
        var result = new List<DqixModelExportTexture>();
        try
        {
            foreach (Binding binding in bindings)
            {
                token.ThrowIfCancellationRequested();
                if (binding.Model < 0 || binding.Material < 0) continue;
                var exported = new DqixModelExportTexture
                {
                    Model = binding.Model, Material = binding.Material,
                    MaterialName = binding.Address != null && !String.IsNullOrEmpty(binding.Address.MaterialName) ? binding.Address.MaterialName : "material" + binding.Material,
                    TextureName = DisplayBindingName(binding.TextureName),
                    PaletteName = DisplayBindingName(binding.PaletteName),
                    Address = binding.Address, NativeAlpha = binding.NativeAlpha, DoubleSided = binding.DoubleSided,
                    FlatColor = binding.FlatColor, FlatR = binding.FlatR, FlatG = binding.FlatG, FlatB = binding.FlatB,
                    AssetId = binding.AssetId, Alpha = binding.Alpha, NativeTexture = binding.NativeTexture,
                    BindingCandidateCount = binding.BindingCandidateCount, ChosenBankIdentity = binding.ChosenBankIdentity,
                    Reason = binding.Reason, Disposition = binding.FlatColor ? "native flat material colour (no texture)" : null
                };
                if (binding.Pixels != null)
                {
                    exported.Pixels = binding.Pixels; binding.Pixels = null;
                    exported.Textured = true;
                    exported.Provenance = !String.IsNullOrEmpty(binding.TextureOrigin) ? binding.TextureOrigin :
                        binding.NativeTexture ? "model TEX0" : "canonical asset " + (binding.AssetId ?? "");
                    string hash = !String.IsNullOrEmpty(binding.TextureContentHash) ? binding.TextureContentHash : HashBitmap(exported.Pixels);
                    exported.ContentSHA256 = hash;
                    exported.Width = exported.Pixels.Width; exported.Height = exported.Pixels.Height;
                    exported.Reason = "";
                    exported.Disposition = "bound from " + exported.Provenance;
                }
                result.Add(exported);
            }
            return result;
        }
        catch { foreach (var item in result) item.Dispose(); throw; }
    }

    // Tier 3: bounded shared decoded cache for verified texture pixels and resolved material
    // bindings. A cached binding list is reused only after every canonical PNG still matches its
    // recorded hash; snapped pixels are kept in a separate bounded decoded-pixel LRU. Callers get
    // fresh Bitmap copies they own, exactly like a fresh resolution.
    sealed class CachedBindingSnapshot
    {
        public int Material, Model, FlatR, FlatG, FlatB, NativeAlpha = 31;
        public string ModelName, AssetId, PNGPath, PNGHash, Reason, TextureName, PaletteName, ExternalBank;
        public string ChosenBankIdentity;
        public int BindingCandidateCount;
        public string TextureOrigin, TextureContentHash, PixelKey;
        public bool Alpha, FlatColor, DoubleSided, NativeTexture;
        public Addressing Address;
    }
    sealed class BindingListCacheEntry { public List<CachedBindingSnapshot> Bindings; public DateTime LastUseUtc; }
    sealed class DecodedPixelsCacheEntry { public Bitmap Image; public long Bytes; public DateTime LastUseUtc; }
    readonly object sharedDecodedCacheGate = new object();
    readonly Dictionary<string, BindingListCacheEntry> bindingListCache = new Dictionary<string, BindingListCacheEntry>(StringComparer.Ordinal);
    readonly Dictionary<string, DecodedPixelsCacheEntry> decodedPixelsCache = new Dictionary<string, DecodedPixelsCacheEntry>(StringComparer.Ordinal);
    const int BindingListCacheLimit = 64;
    const int DecodedPixelsCacheLimit = 256;
    const long DecodedPixelsMaxBytes = 64L * 1024L * 1024L;
    sealed class SameContainerArchiveSnapshot
    {
        public long Length, LastWriteTicks;
        public DqixGpcVerifier.Archive Archive;
        public bool TextureBanksBuilt;
        public Dictionary<string, List<DqixGpcVerifier.Member>> TextureBanks;
    }
    static readonly Dictionary<string, SameContainerArchiveSnapshot> sameContainerArchives = new Dictionary<string, SameContainerArchiveSnapshot>(StringComparer.OrdinalIgnoreCase);
    static readonly object sameContainerArchiveGate = new object();
    // Cached bindings must behave like fresh resolutions: callers own their Addressing and the
    // material animation (DqixModelSkin.ApplyMaterialAnimation) mutates it in place. Copy it both
    // into and out of the shared cache so one caller's animated UV transform cannot leak into the
    // next caller's static addressing.
    static Addressing CopyAddressing(Addressing source)
    {
        if (source == null) return null;
        return new Addressing
        {
            Parameters = source.Parameters, Mask = source.Mask,
            DiffuseAmbient = source.DiffuseAmbient, SpecularEmission = source.SpecularEmission, PolygonAttr = source.PolygonAttr,
            Offset = source.Offset, Width = source.Width, Height = source.Height,
            FlatColor = source.FlatColor, FlatR = source.FlatR, FlatG = source.FlatG, FlatB = source.FlatB,
            Block = source.Block, ModelInBlock = source.ModelInBlock, Material = source.Material,
            MaterialName = source.MaterialName, ModelName = source.ModelName,
            ConverterMaterialName = source.ConverterMaterialName, ConverterModelName = source.ConverterModelName,
            UnsupportedReason = source.UnsupportedReason,
            MaterialNameBytes = source.MaterialNameBytes == null ? null : (byte[])source.MaterialNameBytes.Clone(),
            ModelNameBytes = source.ModelNameBytes == null ? null : (byte[])source.ModelNameBytes.Clone(),
            CallbackType = source.CallbackType, Flags = source.Flags,
            ScaleX = source.ScaleX, ScaleY = source.ScaleY, TranslateX = source.TranslateX, TranslateY = source.TranslateY,
            UMultiplier = source.UMultiplier, VMultiplier = source.VMultiplier, UOffset = source.UOffset, VOffset = source.VOffset,
            TransformResolved = source.TransformResolved
        };
    }
    private List<Binding> ResolveBindings(DqixModelContext context, byte[] native, string copy, Dictionary<string, string> paletteHashes, CancellationToken token)
    {
        var canonicalIdentity = new StringBuilder();
        foreach (string id in context.AssetIds.OrderBy(value => value, StringComparer.Ordinal))
        {
            DqixViewerAsset asset;
            canonicalIdentity.Append(id).Append('|');
            if (library.ById.TryGetValue(id, out asset))
                canonicalIdentity.Append(asset.Path ?? "").Append('|').Append(asset.PixelHash ?? "");
            canonicalIdentity.Append('\n');
        }
        string bindingKey = workspace + "|" + context.Id + "|" + context.SourceSHA256 + "|" + context.NativeSHA256 + "|" +
            OccurrenceIdentity(context) + "|" + Key(canonicalIdentity.ToString()) + "|" +
            (library.Catalog == null ? "explicit-test-library" : library.Catalog.Fingerprint) + "|" + codeIdentity;
        List<Binding> remembered = TryHydrateBindings(bindingKey, token);
        if (remembered != null) return remembered;
        List<Binding> resolved = ResolveBindingsCore(context, native, copy, paletteHashes, token);
        RememberBindings(bindingKey, resolved);
        return resolved;
    }
    private List<Binding> TryHydrateBindings(string bindingKey, CancellationToken token)
    {
        lock (sharedDecodedCacheGate)
        {
            BindingListCacheEntry entry;
            if (!bindingListCache.TryGetValue(bindingKey, out entry)) return null;
            // A cached binding list is valid only while every canonical texture file still
            // matches the exact PNG hash recorded when its pixels were verified.
            foreach (CachedBindingSnapshot snapshot in entry.Bindings)
            {
                if (String.IsNullOrEmpty(snapshot.PNGPath) || String.IsNullOrEmpty(snapshot.PNGHash)) continue;
                try
                {
                    DqixViewerStartup.NoLinks(snapshot.PNGPath);
                    if (!File.Exists(snapshot.PNGPath) || !Same(HashUnlinked(snapshot.PNGPath, token), snapshot.PNGHash)) { bindingListCache.Remove(bindingKey); return null; }
                }
                catch (Exception) { bindingListCache.Remove(bindingKey); return null; }
            }
            var hydrated = new List<Binding>();
            try
            {
                foreach (CachedBindingSnapshot snapshot in entry.Bindings)
                {
                    Bitmap pixels = null;
                    if (!String.IsNullOrEmpty(snapshot.PixelKey))
                    {
                        DecodedPixelsCacheEntry decoded;
                        if (!decodedPixelsCache.TryGetValue(snapshot.PixelKey, out decoded)) { bindingListCache.Remove(bindingKey); return null; }
                        decoded.LastUseUtc = DateTime.UtcNow;
                        pixels = CopyPixels(decoded.Image);
                    }
                    hydrated.Add(new Binding
                    {
                        Material = snapshot.Material, Model = snapshot.Model, ModelName = snapshot.ModelName,
                        AssetId = snapshot.AssetId, PNGPath = snapshot.PNGPath, PNGHash = snapshot.PNGHash, Reason = snapshot.Reason,
                        TextureName = snapshot.TextureName, PaletteName = snapshot.PaletteName, ExternalBank = snapshot.ExternalBank,
                        BindingCandidateCount = snapshot.BindingCandidateCount, ChosenBankIdentity = snapshot.ChosenBankIdentity,
                        Alpha = snapshot.Alpha, FlatColor = snapshot.FlatColor, DoubleSided = snapshot.DoubleSided, NativeTexture = snapshot.NativeTexture,
                        TextureOrigin = snapshot.TextureOrigin, TextureContentHash = snapshot.TextureContentHash,
                        FlatR = snapshot.FlatR, FlatG = snapshot.FlatG, FlatB = snapshot.FlatB, NativeAlpha = snapshot.NativeAlpha,
                        Address = CopyAddressing(snapshot.Address), Pixels = pixels
                    });
                }
                entry.LastUseUtc = DateTime.UtcNow;
                return hydrated;
            }
            catch (Exception)
            {
                foreach (Binding binding in hydrated) if (binding.Pixels != null) binding.Pixels.Dispose();
                bindingListCache.Remove(bindingKey);
                return null;
            }
        }
    }
    private void RememberBindings(string bindingKey, List<Binding> bindings)
    {
        if (bindings == null) return;
        var snapshots = new List<CachedBindingSnapshot>(bindings.Count);
        lock (sharedDecodedCacheGate)
        {
            foreach (Binding binding in bindings)
            {
                string pixelKey = null;
                if (binding.Pixels != null)
                {
                    pixelKey = !String.IsNullOrEmpty(binding.PNGHash) ? "png|" + binding.PNGHash.ToLowerInvariant()
                        : !String.IsNullOrEmpty(binding.TextureContentHash) ? "pixels|" + binding.TextureContentHash.ToLowerInvariant()
                        : "pixels|" + HashBitmap(binding.Pixels);
                    if (!decodedPixelsCache.ContainsKey(pixelKey))
                    {
                        Bitmap copy = CopyPixels(binding.Pixels);
                        decodedPixelsCache[pixelKey] = new DecodedPixelsCacheEntry { Image = copy, Bytes = (long)copy.Width * copy.Height * 4L, LastUseUtc = DateTime.UtcNow };
                        long total = 0; foreach (var pair in decodedPixelsCache) total += pair.Value.Bytes;
                        while (decodedPixelsCache.Count > DecodedPixelsCacheLimit || total > DecodedPixelsMaxBytes)
                        {
                            string oldestKey = null; DateTime oldest = DateTime.MaxValue;
                            foreach (var pair in decodedPixelsCache)
                                if (pair.Key != pixelKey && pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; }
                            if (oldestKey == null) break;
                            total -= decodedPixelsCache[oldestKey].Bytes;
                            try { decodedPixelsCache[oldestKey].Image.Dispose(); } catch (Exception) { }
                            decodedPixelsCache.Remove(oldestKey);
                        }
                    }
                    else decodedPixelsCache[pixelKey].LastUseUtc = DateTime.UtcNow;
                }
                snapshots.Add(new CachedBindingSnapshot
                {
                    Material = binding.Material, Model = binding.Model, ModelName = binding.ModelName, AssetId = binding.AssetId,
                    PNGPath = binding.PNGPath, PNGHash = binding.PNGHash, Reason = binding.Reason, TextureName = binding.TextureName,
                    PaletteName = binding.PaletteName, ExternalBank = binding.ExternalBank, Alpha = binding.Alpha,
                    BindingCandidateCount = binding.BindingCandidateCount, ChosenBankIdentity = binding.ChosenBankIdentity,
                    FlatColor = binding.FlatColor, DoubleSided = binding.DoubleSided, NativeTexture = binding.NativeTexture,
                    TextureOrigin = binding.TextureOrigin, TextureContentHash = binding.TextureContentHash,
                    FlatR = binding.FlatR, FlatG = binding.FlatG, FlatB = binding.FlatB, NativeAlpha = binding.NativeAlpha,
                    Address = CopyAddressing(binding.Address), PixelKey = pixelKey
                });
            }
            if (bindingListCache.Count >= BindingListCacheLimit && !bindingListCache.ContainsKey(bindingKey))
            {
                string oldestKey = null; DateTime oldest = DateTime.MaxValue;
                foreach (var pair in bindingListCache)
                    if (pair.Value.LastUseUtc < oldest) { oldest = pair.Value.LastUseUtc; oldestKey = pair.Key; }
                if (oldestKey != null) bindingListCache.Remove(oldestKey);
            }
            bindingListCache[bindingKey] = new BindingListCacheEntry { Bindings = snapshots, LastUseUtc = DateTime.UtcNow };
        }
    }
    private List<Binding> ResolveBindingsCore(DqixModelContext context, byte[] native, string copy, Dictionary<string, string> paletteHashes, CancellationToken token)
    {
        var bindings = new List<Binding>();
        List<DqixTextureEvidence.StaticMaterialBinding> nativePairs;
        try { nativePairs = DqixTextureEvidence.ReadStaticMaterialBindings(copy); }
        catch (InvalidDataException error)
        {
            bindings.Add(new Binding { Model = -1, Material = -1, Reason = "Native material bindings unavailable: " + error.Message });
            return bindings;
        }
        var models = NativeModels(nativePairs);
        List<Addressing> addresses;
        try { addresses = MaterialAddresses(native, nativePairs); }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            foreach (var pair in nativePairs) bindings.Add(new Binding { Model = NativeModelOrdinal(models, pair.BlockOffset, pair.ModelIndex), Material = pair.MaterialIndex, Reason = error.Message });
            return bindings;
        }
        var addressLookup = new Dictionary<string, Addressing>(StringComparer.Ordinal);
        foreach (var address in addresses) addressLookup[AddressKey(address.Block, address.ModelInBlock, address.Material)] = address;
        DqixTextureEvidence.Resource resource;
        // Raw-name inspection accepts opaque 16-byte TEX0 names that the display-name reader refuses;
        // every binding below compares the exact raw bytes, so the display string is never needed. Fall
        // back to the display reader for any valid model whose TEX0 layout that stricter check does not admit.
        try { resource = DqixTextureEvidence.ReadRawNamesForInspection(copy); }
        catch (Exception rawError)
        {
            if (rawError is OperationCanceledException) throw;
            try { resource = DqixTextureEvidence.Read(copy); }
            catch (Exception error) { if (error is OperationCanceledException) throw; resource = null; }
        }
        var gameRuleCache = new GameRuleCache();
        var rows = new List<KeyValuePair<DqixRow, Metadata>>();
        foreach (var row in context.Records)
        {
            token.ThrowIfCancellationRequested();
            var full = row.Resolve();
            try { rows.Add(new KeyValuePair<DqixRow, Metadata>(full, Serializer().Deserialize<Metadata>(DqixViewerLibrary.Field(full, "ReplacementMetadata")))); }
            catch (Exception error) { if (error is OperationCanceledException) throw; }
        }
        try
        {
            foreach (var pair in nativePairs)
            {
                token.ThrowIfCancellationRequested();
                Addressing address;
                addressLookup.TryGetValue(AddressKey(pair.BlockOffset, pair.ModelIndex, pair.MaterialIndex), out address);
                var binding = new Binding { Model = NativeModelOrdinal(models, pair.BlockOffset, pair.ModelIndex), Material = pair.MaterialIndex,
                    ModelName = DqixTextureEvidence.DisplayName(pair.ModelNameBytes), Address = address,
                    TextureName = pair.TextureNameBytes == null ? "" : Convert.ToBase64String(pair.TextureNameBytes),
                    PaletteName = pair.PaletteNameBytes == null ? "" : Convert.ToBase64String(pair.PaletteNameBytes) };
                bindings.Add(binding);
                try
                {
                    // A material that references a texture but has no palette-list entry is not itself a rejection: a
                    // DS direct-colour (format 7) texture stores its colour in the texel and has no palette. Every
                    // other reason (conflicting index lists) still rejects before candidate selection, and the
                    // exactly-one admitted candidate rule below is unchanged.
                    bool flat = pair.Reason == "material-has-no-texture-list-reference" &&
                        address != null && address.FlatColor;
                    Check(pair.Reason == "" || pair.Reason == "material-has-no-palette-list-reference" || flat, pair.Reason);
                    Check(binding.Address != null, "Missing native material addressing.");
                    binding.NativeAlpha = (int)((binding.Address.PolygonAttr >> 16) & 0x1f);
                    binding.DoubleSided = (binding.Address.PolygonAttr & (1u << 6)) != 0;
                    Check(String.IsNullOrEmpty(binding.Address.UnsupportedReason), binding.Address.UnsupportedReason);
                    // A textureless material resolved to its native diffuse colour carries no pixels, no admitted
                    // source row and no texture transform, so candidate selection, texture decode and
                    // ResolveTextureTransform (all of which need width/height > 0) are skipped. The binding's Reason
                    // stays the truthful native reason.
                    if (flat)
                    {
                        binding.FlatColor = true;
                        binding.FlatR = binding.Address.FlatR; binding.FlatG = binding.Address.FlatG; binding.FlatB = binding.Address.FlatB;
                        binding.NativeAlpha = (int)((binding.Address.PolygonAttr >> 16) & 0x1f);
                        binding.DoubleSided = (binding.Address.PolygonAttr & (1u << 6)) != 0;
                        binding.Reason = pair.Reason;
                        continue;
                    }
                    // A model opened from outside the library has no admitted source row, so there is no
                    // library PNG to compare against. Its own TEX0 is the evidence: decode the exactly-one
                    // texture and palette the material names from the same hash-checked bytes, and bind those
                    // pixels. This is the file's own texture, not a guess and not a substitute.
                    if (context.Loose)
                    {
                        Check(resource != null, "The opened model's own TEX0 could not be read.");
                        bool directColour = pair.PaletteNameBytes == null;
                        var ownTextures = resource.Textures.Where(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, pair.TextureNameBytes)).ToArray();
                        var ownPalettes = resource.Palettes.Where(p => DqixTextureEvidence.RawNameEquals(p.NameBytes, pair.PaletteNameBytes)).ToArray();
                        Check(ownTextures.Length == 1 && ownPalettes.Length == (directColour ? 0 : 1), "Ambiguous native raw texture/palette names.");
                        DqixTextureEvidence.Texture ownTexture = ownTextures[0];
                        DqixTextureEvidence.Palette ownPalette = directColour ? null : ownPalettes[0];
                        Check(ownTexture.Width > 0 && ownTexture.Height > 0, "The opened model's own texture has no decodable size.");
                        ResolveTextureTransform(binding.Address, ownTexture);
                        using (var decoded = DqixTextureEvidence.Decode(ownTexture, ownPalette))
                        {
                            binding.Pixels = CopyPixels(decoded);
                            binding.Alpha = HasTransparentPixel(decoded);
                        }
                        binding.NativeTexture = true;
                        binding.Reason = "";
                        continue;
                    }
                    var candidates = rows.Where(row => {
                        var m = row.Value; if (m == null) return false;
                        if (DqixViewerLibrary.Field(row.Key, "OriginalId") != context.OriginalId ||
                            DqixViewerLibrary.Field(row.Key, "Source") != context.Source ||
                            !Same(DqixViewerLibrary.Field(row.Key, "SourceSHA256"), context.SourceSHA256) ||
                            !Same(InventoryPath(workspace, DqixViewerLibrary.Field(row.Key, "SourcePath")), context.SourcePath) ||
                            !Same(m.SourceSHA256, context.SourceSHA256) || !Same(m.DecodedSHA256, context.NativeSHA256)) return false;
                        // The palette must be pinned to a file in the model's own verified identity chain: either the
                        // original source (a byte-identical self-contained resource) or the decoded native member (a TEX0
                        // palette inside a model unwrapped from a NARC/LZ10 container, where the container is the source and
                        // the member is the native file). The palette decoding condition below independently hashes the
                        // palette's decoded bytes against the native member, so accepting the member hash here never admits
                        // an unrelated palette source; it only stops comparing a member hash to a container hash.
                        // A direct-colour row is admitted without a palette identity because it legitimately has none; the
                        // branch ADDS a candidate only when every palette field is empty, so it can never accept a row that
                        // the palette-identity condition above would reject for having a real palette, and it never removes
                        // a candidate the palette conditions already admitted.
                        bool directColour = DirectColourTexture(pair, m);
                        if (!(directColour || Same(m.PaletteSHA256, context.SourceSHA256) || Same(m.PaletteSHA256, context.NativeSHA256))) return false;
                        if ((m.WrapperChain ?? "") != context.WrapperChain) return false;
                        if (!Same(LocalPath(workspace, m.DecodedRelativePath), context.NativePath)) return false;
                        // Short-circuit so PaletteHash is never called on the empty/absent palette path (an empty path
                        // rejects in LocalPath), and an empty PaletteSHA256 can never satisfy Same(...) against a real hash.
                        if (!directColour && !Same(PaletteHash(m.PaletteDecodedRelativePath, paletteHashes, token), context.NativeSHA256)) return false;
                        if (m.TextureNameBytes != binding.TextureName || !(directColour || m.PaletteNameBytes == binding.PaletteName)) return false;
                        return true;
                    }).ToArray();
                    Check(candidates.Length == 1, candidates.Length == 0 ? "Missing same-source admitted native binding; external/unknown textures remain untextured." : "Ambiguous admitted native binding; no first-match fallback.");
                    var occurrence = candidates[0].Key; var metadata = candidates[0].Value;
                    bool paletteLess = DirectColourTexture(pair, metadata);
                    DqixTextureEvidence.Texture tex; DqixTextureEvidence.Palette pal;
                    if (metadata.VerifiedRawMaterialContext)
                    {
                        Check(options.HelperHashes.ContainsKey("DqixRawMaterialContext.cs") &&
                            options.HelperHashes.ContainsKey("DqixAssetContainers.cs") && options.HelperHashes.ContainsKey("DqixGpcVerifier.cs"),
                            "Raw material helpers are not startup-bound.");
                        Check(metadata.ModelBlockOffset == pair.BlockOffset && metadata.ModelIndex == pair.ModelIndex &&
                            metadata.MaterialIndex == pair.MaterialIndex, "Admitted raw material context differs.");
                        var exact = DqixTextureEvidence.ReadVerifiedRawMaterial(copy, context.NativeSHA256,
                            () => DqixRawMaterialContext.VerifyOriginalLeaf(workspace, metadata.OriginalIndexProof),
                            pair, metadata.TextureBlockOffset, metadata.TextureEntryIndex,
                            metadata.PaletteBlockOffset, metadata.PaletteEntryIndex);
                        tex = exact.Texture; pal = exact.Palette;
                    }
                    else
                    {
                        Check(resource != null, "Opaque TEX0 needs explicit original-source/raw-material admission.");
                        var textures = resource.Textures.Where(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, pair.TextureNameBytes)).ToArray();
                        var palettes = resource.Palettes.Where(p => DqixTextureEvidence.RawNameEquals(p.NameBytes, pair.PaletteNameBytes)).ToArray();
                        // A DS direct-colour (format 7) material references its texture with no palette-list entry and its
                        // admitted row carries no palette name, so exactly zero admitted palette entries match the absent
                        // raw name and the palette object stays null. Every other material still needs exactly one texture
                        // and one palette under the unchanged exactly-one raw-name rule.
                        Check(textures.Length == 1 && palettes.Length == (paletteLess ? 0 : 1), "Ambiguous native raw texture/palette names.");
                        tex = textures[0]; pal = paletteLess ? null : palettes[0];
                    }
                    Check(tex.EntryIndex == metadata.TextureEntryIndex &&
                        tex.BlockOffset == metadata.TextureBlockOffset && tex.DataOffset == metadata.PixelOffset &&
                        tex.Width == metadata.Width && tex.Height == metadata.Height && tex.Format == metadata.DSFormat &&
                        (pal == null || (pal.EntryIndex == metadata.PaletteEntryIndex && pal.DataOffset == metadata.PaletteOffset)),
                        "Native texture dimensions, entry, offset or format differs.");
                    ResolveTextureTransform(binding.Address, tex);
                    string id = DqixViewerLibrary.Field(occurrence, "AssetId"); DqixViewerAsset asset;
                    Check(library.ById.TryGetValue(id, out asset) && context.AssetIds.Contains(id), "Absent source-specific canonical association.");
                    binding.AssetId = id; binding.PNGPath = LocalPath(workspace, asset.Path); binding.PNGHash = HashUnlinked(binding.PNGPath, token);
                    using (var decoded = DqixTextureEvidence.Decode(tex, pal))
                    using (var admitted = library.ReadNative(asset))
                    {
                        Check(EqualPixels(decoded, admitted, token), "Exact native material pixels differ from admitted canonical pixels.");
                        binding.Pixels = CopyPixels(admitted);
                        binding.Alpha = HasTransparentPixel(admitted);
                    }
                    Check(Same(HashUnlinked(binding.PNGPath, token), binding.PNGHash), "Canonical PNG changed during binding.");
                }
                catch (Exception error)
                {
                    if (error is OperationCanceledException) throw;
                    if (binding.Pixels != null) { binding.Pixels.Dispose(); binding.Pixels = null; }
                    binding.Reason = error.Message;
                    // A model whose texels live in another archive is not missing data. Bind it from the
                    // build's texture archives when the name is unique there; a name that two banks
                    // carry is refused, and the original reason stands for whatever is left.
                    if (binding.Reason.StartsWith("Missing same-source admitted native binding", StringComparison.Ordinal))
                    {
                        string verdict;
                        if (TryGameRuleTexture(workspace, binding, pair, native, context.NativePath, context.Source, context.NativeSHA256, resource, gameRuleCache, token, out verdict))
                            binding.Reason = null;
                        else
                        {
                            string externalVerdict;
                            if (TryExternalTexture(binding, pair, token, out externalVerdict)) binding.Reason = null;
                            else binding.Reason += " Game-rule binding refused: " + verdict + " External binding refused: " + externalVerdict;
                        }
                    }
                }
            }
            return bindings;
        }
        catch { foreach (var b in bindings) if (b.Pixels != null) b.Pixels.Dispose(); throw; }
    }
    public static int AddressTexel(int value, int dimension, bool repeat, bool mirror)
    {
        Check(dimension > 0 && dimension <= 1024, "Texture dimension limit.");
        if (!repeat) return Math.Max(0, Math.Min(dimension - 1, value));
        int period = mirror ? dimension * 2 : dimension, n = ((value % period) + period) % period;
        return n < dimension ? n : period - 1 - n;
    }
    // The converter may legitimately emit fewer clips than staged (apicula refuses single-frame
    // BCA start_frame/end_frame). Emitted clips stay bound through the proved staging chain; a
    // converter that claims more clips than staged inputs is still refused.
    internal static int CheckAnimationAttachment(int emitted, int staged)
    {
        Check(emitted >= 0 && emitted <= staged,
            "Unavailable: converter attached more animations (" + emitted + ") than the " + staged + " staged same-container inputs.");
        return staged - emitted;
    }
    const string AtlasDomainLimit = "UV domain exceeds the bounded native-addressing atlas.";
    const string AtlasDimensionLimit = "Native sampling atlas dimension limit.";
    // Native texture sampling fallback: when the bounded sampling atlas cannot hold the transformed
    // UV domain, keep the native texture pixels and transformed native UVs and let the rasterizer apply
    // the same wrap/mirror/clamp flags that SamplingAtlas already used. Binding proof and the
    // missing-texture pink rule do not change.
    internal static Bitmap NativeSampling(DqixModelPart part, Bitmap image, Addressing mode)
    {
        Check(part.HasTextureCoordinates, "Native geometry has no texture coordinates; textured sampling is unavailable.");
        Check(mode != null && String.IsNullOrEmpty(mode.UnsupportedReason), "Unsupported native material transform.");
        var transformed = part.UV.Select(p => new System.Windows.Point(p.X * mode.UMultiplier + mode.UOffset,
            p.Y * mode.VMultiplier + mode.VOffset)).ToList();
        Check(transformed.All(p => !Double.IsNaN(p.X) && !Double.IsInfinity(p.X) && !Double.IsNaN(p.Y) &&
            !Double.IsInfinity(p.Y) && Math.Abs(p.X) <= 65536 && Math.Abs(p.Y) <= 65536), "Nonfinite/excessive transformed UV.");
        part.UV = transformed;
        part.TextureRepeatS = mode.RepeatS; part.TextureRepeatT = mode.RepeatT;
        part.TextureMirrorS = mode.MirrorS; part.TextureMirrorT = mode.MirrorT;
        return image;
    }
    // Try the bounded atlas first; only the two atlas-capacity limits fall back to native texture
    // addressing. Other atlas failures (missing UVs, unsupported transform, bad numbers) still refuse.
    internal static Bitmap PreviewTextureSampling(DqixModelPart part, Bitmap image, Addressing mode, CancellationToken token,
        bool materialize, out int fullWidth, out int fullHeight, out bool nativeSampling)
    {
        nativeSampling = false;
        part.TextureRepeatS = part.TextureRepeatT = part.TextureMirrorS = part.TextureMirrorT = false;
        try { return SamplingAtlas(part, image, mode, token, materialize, out fullWidth, out fullHeight); }
        catch (InvalidDataException error)
        {
            if (error.Message != AtlasDomainLimit && error.Message != AtlasDimensionLimit) throw;
            NativeSampling(part, image, mode);
            fullWidth = image.Width; fullHeight = image.Height;
            nativeSampling = true;
            return null;
        }
    }
    public static Bitmap SamplingAtlas(DqixModelPart part, Bitmap image, Addressing mode, CancellationToken token)
    {
        int width, height;
        return SamplingAtlas(part, image, mode, token, true, out width, out height);
    }
    // materialize=false keeps the exact UV rewrite and dimension/limit checks but skips building
    // the pixel atlas. A verified derived-cache hit already holds the texture PNG, so only the
    // transformed UVs and atlas dimensions are needed.
    internal static Bitmap SamplingAtlas(DqixModelPart part, Bitmap image, Addressing mode, CancellationToken token, bool materialize, out int fullWidth, out int fullHeight)
    {
        fullWidth = 0; fullHeight = 0;
        Check(part.HasTextureCoordinates, "Native geometry has no texture coordinates; textured sampling is unavailable.");
        Check(mode != null && String.IsNullOrEmpty(mode.UnsupportedReason), "Unsupported native material transform.");
        var transformed = part.UV.Select(p => new System.Windows.Point(p.X * mode.UMultiplier + mode.UOffset,
            p.Y * mode.VMultiplier + mode.VOffset)).ToList();
        Check(transformed.All(p => !Double.IsNaN(p.X) && !Double.IsInfinity(p.X) && !Double.IsNaN(p.Y) &&
            !Double.IsInfinity(p.Y) && Math.Abs(p.X) <= 1024 && Math.Abs(p.Y) <= 1024), "Nonfinite/excessive transformed UV.");
        var used = part.Indices.Select(i => transformed[i]).ToArray();
        int lowU = (int)Math.Floor(Math.Min(0, used.Min(p => p.X))), highU = (int)Math.Ceiling(Math.Max(1, used.Max(p => p.X)));
        int lowV = (int)Math.Floor(Math.Min(0, used.Min(p => p.Y))), highV = (int)Math.Ceiling(Math.Max(1, used.Max(p => p.Y)));
        Check(highU - lowU <= 32 && highV - lowV <= 32, AtlasDomainLimit);
        int w = image.Width, h = image.Height, width = (highU - lowU) * w + 2, height = (highV - lowV) * h + 2;
        Check(width <= 1024 && height <= 1024, AtlasDimensionLimit);
        fullWidth = width; fullHeight = height;
        if (!materialize)
        {
            part.UV = transformed.Select(p => new System.Windows.Point((p.X * w - lowU * w + 1) / width, (p.Y * h - lowV * h + 1) / height)).ToList();
            return null;
        }
        var output = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            var source = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(source.Scan0, y * source.Stride), pixels, y * w * 4, w * 4);
                var target = output.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var line = new byte[width * 4];
                    for (int y = 0; y < height; y++)
                    {
                        token.ThrowIfCancellationRequested();
                        int sy = AddressTexel(y + lowV * h - 1, h, mode.RepeatT, mode.MirrorT);
                        for (int x = 0; x < width; x++)
                        {
                            int s = (sy * w + AddressTexel(x + lowU * w - 1, w, mode.RepeatS, mode.MirrorS)) << 2, d = x << 2;
                            line[d] = pixels[s]; line[d + 1] = pixels[s + 1]; line[d + 2] = pixels[s + 2]; line[d + 3] = pixels[s + 3];
                        }
                        Marshal.Copy(line, 0, IntPtr.Add(target.Scan0, y * target.Stride), line.Length);
                    }
                }
                finally { output.UnlockBits(target); }
            }
            finally { image.UnlockBits(source); }
            part.UV = transformed.Select(p => new System.Windows.Point((p.X * w - lowU * w + 1) / width, (p.Y * h - lowV * h + 1) / height)).ToList();
            return output;
        }
        catch { output.Dispose(); throw; }
    }
    public static void ConvertBounded(string executable, string source, IList<string> extraInputs, string output, CancellationToken token, Action<string> progress)
    {
        Check(!Directory.Exists(output), "Conversion output must be fresh.");
        var arguments = new StringBuilder("convert \"" + source + "\"");
        if (extraInputs != null && extraInputs.Count > 0)
        {
            foreach (string extra in extraInputs) arguments.Append(" \"").Append(extra).Append('"');
            arguments.Append(" --all-animations");
        }
        arguments.Append(" -o \"").Append(output).Append('"');
        var stdout = new StringBuilder(); var stderr = new StringBuilder(); int exceeded = 0;
        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo(executable, arguments.ToString()) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(source)
            };
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (stdout) { if (stdout.Length + e.Data.Length > 65536) Interlocked.Exchange(ref exceeded, 1); else stdout.AppendLine(e.Data); } };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (stderr) { if (stderr.Length + e.Data.Length > 65536) Interlocked.Exchange(ref exceeded, 1); else stderr.AppendLine(e.Data); } };
            token.ThrowIfCancellationRequested();
            process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
            var timer = Stopwatch.StartNew(); string stopped = null;
            try
            {
                while (!process.WaitForExit(100))
                {
                    token.ThrowIfCancellationRequested();
                    Check(timer.ElapsedMilliseconds <= 20000, "Converter timeout (20 seconds).");
                    Check(Interlocked.CompareExchange(ref exceeded, 0, 0) == 0, "Converter output log limit.");
                    ValidateConversionOutput(output, false);
                }
                process.WaitForExit(); token.ThrowIfCancellationRequested();
                Check(exceeded == 0, "Converter output log limit."); ValidateConversionOutput(output, true);
                Check(process.ExitCode == 0, "Converter failed (" + process.ExitCode + "): " + stderr);
            }
            catch (Exception error) { stopped = error.Message; if (!process.HasExited) process.Kill(); process.WaitForExit(); throw; }
            finally
            {
                string parent = Path.GetDirectoryName(source);
                File.WriteAllText(Path.Combine(parent, "stdout.log"), stdout.ToString());
                File.WriteAllText(Path.Combine(parent, "stderr.log"), stderr.ToString());
                File.WriteAllText(Path.Combine(parent, "conversion.json"), Serializer().Serialize(new { exitCode = process.ExitCode, milliseconds = timer.ElapsedMilliseconds, stopped, input = source, timeoutMilliseconds = 20000, outputByteLimit = 16777216, logLimit = 65536 }));
            }
        }
    }
    static void ValidateConversionOutput(string directory, bool required)
    {
        if (!Directory.Exists(directory)) { Check(!required, "Converter produced no output directory."); return; }
        DqixViewerStartup.NoLinks(directory);
        Check(Directory.GetDirectories(directory).Length == 0, "Unexpected converter output subdirectories.");
        var files = Directory.GetFiles(directory); Check(files.Length <= 64, "Converter file count limit."); long size = 0;
        foreach (string file in files) { DqixViewerStartup.NoLinks(file); size += new FileInfo(file).Length; }
        Check(size <= 16777216, "Converter byte limit.");
    }
    // True when a derived-cache entry for this native model can serve a rest-pose thumbnail load.
    // This only decides whether a cold thumbnail may start its converter before binding resolution
    // finishes; a real hit still passes VerifyReceipt after the key is computed. The cache
    // accounting set is built once per resources instance and updated on every committed write
    // or eviction, so this never enumerates the cache directory on a per-resource miss.
    private bool ThumbnailConversionCached(string nativeHash)
    {
        lock (cacheGate)
        {
            EnsureCacheAccountingLocked();
            return restConversionNativeHashes.Contains(nativeHash);
        }
    }
    private void EnsureCacheAccountingLocked()
    {
        if (cacheAccountingInitialized) return;
        cacheAccountingInitialized = true;
        if (!Directory.Exists(cache)) return;
        try
        {
            foreach (string directory in Directory.GetDirectories(cache))
            {
                string name = Path.GetFileName(directory);
                if (!HashText(name)) continue;
                long bytes = 0;
                bool hasAnimation = false;
                try
                {
                    foreach (string file in CacheFiles(directory))
                    {
                        bytes += new FileInfo(file).Length;
                        if (Path.GetFileName(file).StartsWith("anim-", StringComparison.OrdinalIgnoreCase)) hasAnimation = true;
                    }
                }
                catch (Exception) { continue; }
                cacheEntryBytes[directory] = bytes;
                cacheAccountingTotalBytes += bytes;
                cacheAccountingTotalEntries++;
                string nativeHash = ReceiptNativeHash(directory);
                if (!String.IsNullOrEmpty(nativeHash))
                {
                    cacheEntryNativeHashes[directory] = nativeHash;
                    if (!hasAnimation) restConversionNativeHashes.Add(nativeHash);
                }
            }
        }
        catch (Exception) { }
        cacheAccountingLastScanUtc = DateTime.UtcNow;
    }
    string ReceiptNativeHash(string directory)
    {
        try
        {
            string receiptPath = Path.Combine(directory, "receipt.json");
            if (!File.Exists(receiptPath)) return null;
            Receipt receipt = Serializer().Deserialize<Receipt>(Encoding.UTF8.GetString(File.ReadAllBytes(receiptPath)));
            if (receipt == null || receipt.Version != Version || receipt.ConverterSHA256 != ConverterSHA256) return null;
            return String.IsNullOrEmpty(receipt.NativeSHA256) ? null : receipt.NativeSHA256.ToLowerInvariant();
        }
        catch (Exception) { return null; }
    }
    void RemoveCacheAccountingLocked(string directory)
    {
        long oldBytes;
        if (cacheEntryBytes.TryGetValue(directory, out oldBytes))
        {
            cacheEntryBytes.Remove(directory);
            cacheAccountingTotalBytes = Math.Max(0, cacheAccountingTotalBytes - oldBytes);
            cacheAccountingTotalEntries = Math.Max(0, cacheAccountingTotalEntries - 1);
        }
        string nativeHash;
        if (cacheEntryNativeHashes.TryGetValue(directory, out nativeHash))
        {
            cacheEntryNativeHashes.Remove(directory);
            bool stillRest = false;
            foreach (var pair in cacheEntryNativeHashes)
                if (Same(pair.Value, nativeHash) && restConversionNativeHashes.Contains(pair.Value) && cacheEntryBytes.ContainsKey(pair.Key)) { stillRest = true; break; }
            if (!stillRest) restConversionNativeHashes.Remove(nativeHash);
        }
    }
    void AddCacheAccountingLocked(string directory, long bytes, string nativeHash, bool restCompatible)
    {
        RemoveCacheAccountingLocked(directory);
        cacheEntryBytes[directory] = bytes;
        cacheAccountingTotalBytes += bytes;
        cacheAccountingTotalEntries++;
        if (!String.IsNullOrEmpty(nativeHash))
        {
            string lowered = nativeHash.ToLowerInvariant();
            cacheEntryNativeHashes[directory] = lowered;
            if (restCompatible) restConversionNativeHashes.Add(lowered);
        }
    }
    private void VerifyReceipt(string directory, string key, CancellationToken token)
    {
        string path = LocalPath(directory, "receipt.json");
        var receipt = Serializer().Deserialize<Receipt>(Encoding.UTF8.GetString(ReadBytes(path, 262144, token)));
        Check(receipt != null && receipt.Key == key && receipt.Version == Version && receipt.ConverterSHA256 == ConverterSHA256 && receipt.Files.Count <= MaxCacheFiles, "Cache receipt identity/version mismatch.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in receipt.Files)
        {
            string full = LocalPath(directory, file.Path); Check(names.Add(full), "Duplicate cache file.");
            Check(new FileInfo(full).Length == file.Bytes && Same(HashUnlinked(full, token), file.SHA256), "Derived model cache changed; use Rebuild to regenerate it.");
        }
        Check(CacheFiles(directory).Count == names.Count + 1, "Unexpected files in model cache.");
    }
    static void NoLinkFile(string path)
    {
        Check((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "Reparse-point path rejected: " + path);
    }
    static List<string> CacheFiles(string directory)
    {
        // The root and its ancestors are checked once here. Each descendant is then checked for
        // being a reparse point itself; walking every ancestor again for every file is the same
        // guard at O(depth) more calls per file.
        DqixViewerStartup.NoLinks(directory);
        var files = new List<string>();
        var directories = new Stack<KeyValuePair<string, int>>();
        directories.Push(new KeyValuePair<string, int>(directory, 0));
        long bytes = 0;
        while (directories.Count != 0)
        {
            var item = directories.Pop();
            foreach (string child in Directory.GetDirectories(item.Key))
            {
                NoLinkFile(child);
                Check(item.Value == 0 && Path.GetFileName(child) == "converted", "Unexpected derived-cache directory.");
                directories.Push(new KeyValuePair<string, int>(child, item.Value + 1));
            }
            foreach (string file in Directory.GetFiles(item.Key))
            {
                FileInfo info = new FileInfo(file);
                Check((info.Attributes & FileAttributes.ReparsePoint) == 0, "Reparse-point path rejected: " + file);
                files.Add(file); bytes += info.Length;
                Check(files.Count <= MaxCacheFiles + 1 && bytes <= 50331648, "Derived cache file/byte limit.");
            }
        }
        return files;
    }
    readonly object cacheGate = new object();
    readonly object cachePinGate = new object();
    readonly Dictionary<string, int> pinnedCacheDirectories = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTime> recentCacheDirectories = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    // Incremental derived-cache accounting, guarded by cacheGate. The cache root is scanned once
    // per resources instance (or when a test/workspace pre-populates entries before first use);
    // every committed write and eviction updates these counts, so ordinary cache misses never
    // enumerate the cache tree just to decide whether pruning is needed.
    readonly Dictionary<string, long> cacheEntryBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> cacheEntryNativeHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> restConversionNativeHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool cacheAccountingInitialized;
    long cacheAccountingTotalBytes;
    int cacheAccountingTotalEntries;
    DateTime cacheAccountingLastScanUtc;
    const int MaxCacheEntries = 48;
    const int CachePruneHighEntries = 64;
    const long MaxCacheTotalBytes = 402653184;
    const long CachePruneHighBytes = 469762048;
    static readonly TimeSpan RecentCacheGrace = TimeSpan.FromSeconds(30);
    static string NormalizeCacheDirectory(string directory)
    {
        if (String.IsNullOrEmpty(directory)) return null;
        try { return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch (Exception) { return null; }
    }
    public void PinCacheDirectory(string directory)
    {
        string full = NormalizeCacheDirectory(directory);
        if (full == null) return;
        lock (cachePinGate)
        {
            int count;
            pinnedCacheDirectories.TryGetValue(full, out count);
            pinnedCacheDirectories[full] = count + 1;
            recentCacheDirectories[full] = DateTime.UtcNow;
        }
    }
    public void UnpinCacheDirectory(string directory)
    {
        string full = NormalizeCacheDirectory(directory);
        if (full == null) return;
        lock (cachePinGate)
        {
            int count;
            if (!pinnedCacheDirectories.TryGetValue(full, out count)) return;
            if (count <= 1) pinnedCacheDirectories.Remove(full);
            else pinnedCacheDirectories[full] = count - 1;
        }
    }
    bool CacheDirectoryPinned(string directory)
    {
        string full = NormalizeCacheDirectory(directory);
        if (full == null) return false;
        lock (cachePinGate)
        {
            int count;
            return pinnedCacheDirectories.TryGetValue(full, out count) && count > 0;
        }
    }
    // Active and just-returned cache directories stay protected from pruning so a concurrent
    // thumbnail or preview load never loses its textures mid-render.
    void TouchCacheDirectory(string directory)
    {
        string full = NormalizeCacheDirectory(directory);
        if (full == null) return;
        lock (cachePinGate) recentCacheDirectories[full] = DateTime.UtcNow;
    }
    void SetCacheDirectoryTimestampBestEffort(string directory)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Action<string> injected = CacheTimestampForTest;
                if (injected == null) Directory.SetLastWriteTimeUtc(directory, DateTime.UtcNow);
                else injected(directory);
                DqixModelCacheTrace.Log("cache-entry-timestamp.ok", directory, "attempt=" + (attempt + 1).ToString(CultureInfo.InvariantCulture));
                return;
            }
            catch (Exception error)
            {
                bool sharingViolation = error.HResult == unchecked((int)0x80070020);
                if (sharingViolation && attempt < 2)
                {
                    DqixModelCacheTrace.Log("cache-entry-timestamp.retry", directory, "attempt=" + (attempt + 1).ToString(CultureInfo.InvariantCulture) + " hresult=0x80070020 message=" + error.Message);
                    Thread.Sleep(25 * (attempt + 1));
                    continue;
                }
                string message = "Best-effort model cache timestamp update failed for " + directory + " after " + (attempt + 1).ToString(CultureInfo.InvariantCulture) + " attempt(s): " + error;
                Trace.TraceWarning(message);
                DqixModelCacheTrace.Exception("cache-entry-timestamp.ignored", directory, cache, workspace, error);
                return;
            }
        }
    }
    bool CacheDirectoryProtected(string directory, DateTime now)
    {
        string full = NormalizeCacheDirectory(directory);
        if (full == null) return false;
        lock (cachePinGate)
        {
            int count;
            if (pinnedCacheDirectories.TryGetValue(full, out count) && count > 0) return true;
            DateTime touched;
            if (recentCacheDirectories.TryGetValue(full, out touched) && (now - touched) < RecentCacheGrace) return true;
            recentCacheDirectories.Remove(full);
            return false;
        }
    }
    // Prune only when the incremental accounting shows the cache is over budget. The old
    // implementation ran a recursive CacheFiles walk over every entry on every miss (58.22% of
    // cold row time in the Phase 1 baseline). This check is O(1) in the common under-budget case.
    private void PruneBeforeLoad()
    {
        lock (cacheGate)
        {
            EnsureCacheAccountingLocked();
            if (cacheAccountingTotalEntries <= CachePruneHighEntries && cacheAccountingTotalBytes <= CachePruneHighBytes) return;
        }
        Prune();
    }
    private void Prune()
    {
        // Pruning runs from cache-miss or post-write paths that can execute in parallel (prewarm,
        // tile thumbnails and the preview load). Serialize it and swallow entries that another
        // thread is using or has already removed; a prune must never fail a model load.
        try
        {
            lock (cacheGate)
            {
                EnsureCacheAccountingLocked();
                if (cacheAccountingTotalEntries <= MaxCacheEntries && cacheAccountingTotalBytes <= MaxCacheTotalBytes) return;
                if (!Directory.Exists(cache)) return;
                var entries = new DirectoryInfo(cache).GetDirectories().Where(d => HashText(d.Name)).OrderBy(d => d.LastWriteTimeUtc).ToList();
                // Reconcile sizes only for entries missing from the incremental map (for example
                // an entry copied into the workspace after this resources instance started).
                foreach (var entry in entries)
                {
                    long known;
                    if (cacheEntryBytes.TryGetValue(entry.FullName, out known)) continue;
                    try
                    {
                        long bytes = CacheFiles(entry.FullName).Sum(f => new FileInfo(f).Length);
                        cacheEntryBytes[entry.FullName] = bytes;
                        cacheAccountingTotalBytes += bytes;
                        cacheAccountingTotalEntries++;
                    }
                    catch (Exception) { }
                }
                DateTime now = DateTime.UtcNow;
                int guard = entries.Count + 1;
                while ((cacheAccountingTotalEntries > MaxCacheEntries || cacheAccountingTotalBytes > MaxCacheTotalBytes) && guard-- > 0)
                {
                    DirectoryInfo entry = null;
                    foreach (var candidate in entries)
                        if (!CacheDirectoryProtected(candidate.FullName, now)) { entry = candidate; break; }
                    if (entry == null) break;
                    entries.Remove(entry);
                    long size;
                    cacheEntryBytes.TryGetValue(entry.FullName, out size);
                    try
                    {
                        DqixViewerStartup.NoLinks(entry.FullName);
                        DqixModelCacheTrace.Log("delete-cache-entry.begin", entry.FullName, "caller=Prune cache=" + cache);
                        Directory.Delete(entry.FullName, true);
                        DqixModelCacheTrace.Log("delete-cache-entry.ok", entry.FullName, "caller=Prune cache=" + cache);
                        RemoveCacheAccountingLocked(entry.FullName);
                    }
                    catch (Exception error) { DqixModelCacheTrace.Exception("delete-cache-entry.failed", entry.FullName, cache, workspace, error); }
                }
                cacheAccountingLastScanUtc = DateTime.UtcNow;
            }
        }
        catch (Exception) { }
    }
    // Folds several converter geometries (one per native model) into a single scene. Each part keeps its own
    // positions/UV/indices, so no cross-model index rebasing is needed; only the (model, material) identity and
    // the aggregate reporting counters are combined. nativeNames[i] is the display name of global model i.
    static DqixModelMesh Merge(DqixModelMesh[] meshes, string[] nativeNames, out bool clipMismatch, CancellationToken token)
    {
        clipMismatch = false;
        int count = nativeNames.Length;
        var assigned = new bool[count];
        var map = new int[meshes.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1;
        // Prefer an exact converter/native model-name match; names are not globally unique, so ambiguity falls back.
        for (int i = 0; i < meshes.Length; i++)
        {
            var matched = Enumerable.Range(0, count).Where(g => !assigned[g] &&
                String.Equals(nativeNames[g], meshes[i].ModelName ?? "", StringComparison.Ordinal)).ToArray();
            if (matched.Length == 1) { map[i] = matched[0]; assigned[matched[0]] = true; }
        }
        int next = 0;
        for (int i = 0; i < meshes.Length; i++)
        {
            if (map[i] >= 0 || count == 0) continue;
            while (next < count && assigned[next]) next++;
            if (next < count) { map[i] = next; assigned[next] = true; }
        }
        var merged = new DqixModelMesh();
        for (int i = 0; i < meshes.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var mesh = meshes[i];
            merged.MaterialNames.AddRange(mesh.MaterialNames);
            foreach (var part in mesh.Parts) { part.ModelIndex = map[i]; part.ModelName = mesh.ModelName; merged.Parts.Add(part); }
            merged.Vertices += mesh.Vertices; merged.Polygons += mesh.Polygons; merged.Joints += mesh.Joints;
            merged.NonplanarQuads += mesh.NonplanarQuads; merged.ConcaveQuads += mesh.ConcaveQuads;
            merged.BindResidual = Math.Max(merged.BindResidual, mesh.BindResidual);
            merged.SourceNormals.AddRange(mesh.SourceNormals); merged.SourceColors.AddRange(mesh.SourceColors);
            if (!mesh.Bounds.IsEmpty) merged.Bounds.Union(mesh.Bounds);
            if (String.IsNullOrEmpty(merged.ModelName)) merged.ModelName = mesh.ModelName;
            else if (!String.IsNullOrEmpty(mesh.ModelName) && merged.ModelName != mesh.ModelName) merged.ModelName = merged.ModelName + " + " + mesh.ModelName;
        }
        // Clips may only be combined when every merged mesh has an identical clip signature (name and per-track
        // frame counts, in order). The merged scene keeps the first mesh's clips and records any disagreement. The
        // skeleton/pose fields live on the merged mesh only for a single-mesh scene, so a multi-geometry scene keeps
        // its clips but stays unposeable (InfluenceCount == null).
        if (meshes.Length > 0)
        {
            merged.Clips.AddRange(meshes[0].Clips);
            for (int i = 1; i < meshes.Length; i++)
                if (!SameClips(meshes[0].Clips, meshes[i].Clips)) { clipMismatch = true; break; }
            // Phase 3: material/pattern tracks are authored per container, not per model geometry, so every
            // merged mesh is expected to carry the same set. Keep the first mesh's tracks (mirroring clips).
            merged.MaterialTracks.AddRange(meshes[0].MaterialTracks);
            merged.PatternClips.AddRange(meshes[0].PatternClips);
        }
        if (meshes.Length == 1)
        {
            var only = meshes[0];
            merged.InstanceWorld = only.InstanceWorld;
            merged.BindPositions = only.BindPositions;
            merged.JointNames.AddRange(only.JointNames);
            merged.JointParent = only.JointParent;
            merged.JointHasMesh = only.JointHasMesh;
            merged.JointShapeCount = only.JointShapeCount;
            merged.JointRestLocal = only.JointRestLocal;
            merged.JointStaticAbove = only.JointStaticAbove;
            merged.JointInverseBind = only.JointInverseBind;
            merged.InfluenceCount = only.InfluenceCount;
            merged.InfluenceJoint = only.InfluenceJoint;
            merged.InfluenceWeight = only.InfluenceWeight;
        }
        return merged;
    }
    static bool SameClips(List<DqixModelClip> first, List<DqixModelClip> second)
    {
        if (first.Count != second.Count) return false;
        for (int i = 0; i < first.Count; i++)
        {
            if (!String.Equals(first[i].Name, second[i].Name, StringComparison.Ordinal) ||
                first[i].Tracks.Count != second[i].Tracks.Count) return false;
            for (int t = 0; t < first[i].Tracks.Count; t++)
                if (first[i].Tracks[t].Frames.Length != second[i].Tracks[t].Frames.Length) return false;
        }
        return true;
    }
    public DqixModelResult Load(DqixModelContext context, bool rebuild, CancellationToken token, Action<string> progress)
    {
        return LoadCore(context, rebuild, token, progress, true, null);
    }
    // Phase 2: opt-in cross-container (tentative) attachment. When crossContainerAnimations is non-empty, those
    // members are staged and converted alongside the same-container members; the result is marked tentative.
    public DqixModelResult Load(DqixModelContext context, bool rebuild, CancellationToken token, Action<string> progress, IList<DqixAnimationMember> crossContainerAnimations)
    {
        return LoadCore(context, rebuild, token, progress, true, crossContainerAnimations);
    }

    // Rest-pose thumbnails need verified geometry and textures, not animation
    // staging, conversion or parsing. Keep a distinct conversion-cache identity
    // so a later interactive preview still loads and validates its full clips.
    public DqixModelResult LoadThumbnail(DqixModelContext context, CancellationToken token, Action<string> progress)
    {
        return LoadCore(context, false, token, progress, false, null);
    }

    // Shared-core native-first entry point. A successful native result has the same DqixModelResult.Mesh
    // contract as Load(); unsupported geometry, binding or animation data falls back per resource to
    // the existing verified Apicula path. Native-only callers can use LoadNative() to inspect refusals.
    public DqixModelResult LoadNativeOrFallback(DqixModelContext context, bool rebuild, CancellationToken token, Action<string> progress)
    {
        try { return LoadNative(context, token, progress); }
        catch (OperationCanceledException) { throw; }
        catch (Exception nativeError)
        {
            if (progress != null) progress("Native resource path declined this model; using Apicula fallback: " + nativeError.Message);
            DqixModelResult result = LoadCore(context, rebuild, token, progress, true, null);
            result.NativeFallbackReason = nativeError.GetType().Name + ": " + nativeError.Message;
            return result;
        }
    }

    // Read one verified NSBMD and its verified same-container animation members without starting Apicula.
    // The returned mesh is directly consumable by DqixModelPreview/DqixModelRasterizer.
    public DqixModelResult LoadNative(DqixModelContext context, CancellationToken token, Action<string> progress)
    {
        return LoadNative(context, cache, token, progress);
    }

    public DqixModelResult LoadNative(DqixModelContext context, string outputCacheDirectory, CancellationToken token, Action<string> progress)
    {
        if (context == null) throw new ArgumentNullException("context");
        if (String.IsNullOrWhiteSpace(outputCacheDirectory)) throw new ArgumentException("A native output cache directory is required.", "outputCacheDirectory");
        VerifyHelperCode(token);
        token.ThrowIfCancellationRequested();
        if (progress != null) progress("Verifying native model and material identity...");
        byte[] native = VerifyNative(context, token);
        DqixNsbmdModel model = DqixNsbmd.ReadGeometry(native, context.NativePath);
        if (model == null || model.RenderDraws == null || model.RenderDraws.Count == 0)
            throw new InvalidDataException("Native NSBMD has no render-script draws.");
        List<DqixModelExportTexture> bindings = null;
        try
        {
            bindings = ResolveExportBindings(context, token);
            if (bindings == null || bindings.Count == 0) throw new InvalidDataException("Native resource has no verified material bindings.");
            int modelIndex = bindings.Any(b => b.Model == 0) ? 0 : bindings.Where(b => b.Model >= 0).Select(b => b.Model).DefaultIfEmpty(-1).First();
            if (modelIndex < 0) throw new InvalidDataException("Native resource has no proven model ordinal.");

            var decodedAnimations = new List<DqixNsbcaAnimation>();
            foreach (DqixAnimationMember member in context.Animations)
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes = VerifiedAnimationMemberBytes(member, token);
                decodedAnimations.AddRange(DqixNsbca.Read(bytes, member.Name));
            }
            var materialTracks = new List<DqixModelMaterialTrack>();
            foreach (DqixAnimationMember member in context.MaterialAnimations)
            {
                token.ThrowIfCancellationRequested();
                foreach (var track in DqixAreaScenes.ReadMaterialTracks(VerifiedAnimationMemberBytes(member, token), true))
                    materialTracks.Add(new DqixModelMaterialTrack { ClipName = track.ClipName, Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV });
            }
            foreach (DqixAnimationMember member in context.ColourAnimations)
            {
                token.ThrowIfCancellationRequested();
                foreach (var track in DqixAreaScenes.ReadMaterialTracks(VerifiedAnimationMemberBytes(member, token), false))
                    materialTracks.Add(new DqixModelMaterialTrack { ClipName = track.ClipName, Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV });
            }
            var patternClips = new List<DqixModelPatternClip>();
            foreach (DqixAnimationMember member in context.PatternAnimations)
            {
                token.ThrowIfCancellationRequested();
                foreach (var pattern in DqixAreaScenes.ReadPatterns(VerifiedAnimationMemberBytes(member, token)))
                {
                    var clip = new DqixModelPatternClip { Name = pattern.Name, Frames = pattern.Frames };
                    foreach (var sourceTrack in pattern.Tracks)
                    {
                        var track = new DqixModelPatternTrack { Material = sourceTrack.Material };
                        foreach (var sourceKey in sourceTrack.Keys)
                            track.Keys.Add(new DqixModelPatternKey { Frame = sourceKey.Frame, Texture = sourceKey.Texture, Palette = sourceKey.Palette });
                        clip.Tracks.Add(track);
                    }
                    patternClips.Add(clip);
                }
            }

            string key = Key(context.NativeSHA256 + "\n" + String.Join("\n", bindings.OrderBy(b => b.Model).ThenBy(b => b.Material)
                .Select(b => b.Model + ":" + b.Material + ":" + b.ContentSHA256 + ":" + (b.Address == null ? "" : b.Address.Parameters.ToString("X8", CultureInfo.InvariantCulture)))) +
                "\n" + String.Join("\n", context.Animations.Select(a => a.SHA256)) + "\n" + String.Join("\n", context.MaterialAnimations.Select(a => a.SHA256)) +
                "\n" + String.Join("\n", context.ColourAnimations.Select(a => a.SHA256)) + "\n" + String.Join("\n", context.PatternAnimations.Select(a => a.SHA256)));
            string outputRoot = Path.GetFullPath(outputCacheDirectory).TrimEnd('\\');
            Check(!outputRoot.StartsWith("\\\\", StringComparison.Ordinal) && outputRoot.IndexOf(':', 2) < 0,
                "Native output cache must be on a local drive.");
            DqixViewerStartup.PrivateDirectory(outputRoot);
            DqixViewerStartup.NoLinks(outputRoot);
            string destination = Path.Combine(outputRoot, "native-" + key);
            if (!Directory.Exists(destination)) Directory.CreateDirectory(destination);
            DqixViewerStartup.NoLinks(destination);
            var mesh = BuildNativeSharedMesh(model, modelIndex, bindings, decodedAnimations, materialTracks, patternClips, destination, token);
            token.ThrowIfCancellationRequested();
            TouchCacheDirectory(destination);
            int textured = mesh.Parts.Count(p => !p.HasFlatColor && !String.IsNullOrEmpty(p.TexturePath));
            int flat = mesh.Parts.Count(p => p.HasFlatColor);
            string disposition = "Native NSBMD geometry and verified native materials";
            return new DqixModelResult { Mesh = mesh, ContextId = context.Id, CacheKey = key, CacheDirectory = destination,
                CacheHit = false, AttachedAnimations = mesh.Clips.Count, UnavailableAnimations = 0,
                AnimationDisposition = "native NSBCA/BTA0/BMA0/BTP0 decode", TexturedMaterials = textured, FlatColorMaterials = flat,
                Provenance = "Verified native NSBMD " + context.NativeSHA256 + "; exact material relationships resolved from the model source context; Apicula was not invoked.",
                Disposition = disposition };
        }
        finally { if (bindings != null) foreach (DqixModelExportTexture binding in bindings) binding.Dispose(); }
    }

    DqixModelMesh BuildNativeSharedMesh(DqixNsbmdModel model, int modelIndex, List<DqixModelExportTexture> bindings,
        List<DqixNsbcaAnimation> animations, List<DqixModelMaterialTrack> materialTracks,
        List<DqixModelPatternClip> patternClips, string destination, CancellationToken token)
    {
        var bindingByMaterial = new Dictionary<int, DqixModelExportTexture>();
        foreach (DqixModelExportTexture binding in bindings)
            if (binding.Model == modelIndex && binding.Material >= 0)
            {
                if (bindingByMaterial.ContainsKey(binding.Material)) throw new InvalidDataException("Duplicate verified native binding for material " + binding.Material + ".");
                bindingByMaterial.Add(binding.Material, binding);
            }
        var materialByIndex = model.Materials.ToDictionary(m => m.Index);
        var shapeByIndex = model.Shapes.ToDictionary(s => s.Index);
        var referenced = new SortedSet<int>();
        foreach (DqixNsbmdDraw draw in model.RenderDraws)
        {
            token.ThrowIfCancellationRequested();
            DqixNsbmdShape shape; DqixNsbmdMaterial material; DqixModelExportTexture binding;
            if (!shapeByIndex.TryGetValue(draw.ShapeIndex, out shape) || !materialByIndex.TryGetValue(draw.MaterialIndex, out material))
                throw new InvalidDataException("Native render script references an unknown shape or material.");
            if (!bindingByMaterial.TryGetValue(draw.MaterialIndex, out binding) || binding == null || binding.Address == null)
                throw new InvalidDataException("Native material " + draw.MaterialIndex + " has no verified source binding.");
            if (!binding.FlatColor && (!binding.Textured || binding.Pixels == null || binding.Width <= 0 || binding.Height <= 0))
                throw new InvalidDataException("Native material " + draw.MaterialIndex + " has no decoded pixels.");
            if (!binding.FlatColor && shape.Texcoords.Count != shape.Positions.Count)
                throw new InvalidDataException("Native textured shape " + shape.Index + " has no UV set.");
            if (shape.Positions.Count == 0 || shape.Triangles.Count == 0 || shape.Triangles.Count % 3 != 0)
                throw new InvalidDataException("Native shape " + shape.Index + " has no valid triangles.");
            referenced.Add(shape.Index);
        }
        if (referenced.Count == 0) throw new InvalidDataException("Native model references no shape geometry.");
        DqixModelPose rest = null;
        if (model.Nodes.Count > 0) rest = DqixModelPoseBuilder.Build(model, new DqixNsbcaAnimation { Name = "rest", Frames = 1 }, 0);
        var restByShape = rest == null ? new Dictionary<int, DqixModelPoseShape>() : rest.Shapes.ToDictionary(s => s.ShapeIndex);
        var positionByShape = new Dictionary<int, List<float[]>>();
        var baseByShape = new Dictionary<int, int>();
        var allPositions = new List<Point3D>();
        foreach (int shapeIndex in referenced)
        {
            token.ThrowIfCancellationRequested();
            DqixNsbmdShape shape = shapeByIndex[shapeIndex];
            DqixModelPoseShape posed; List<float[]> positions;
            if (restByShape.TryGetValue(shapeIndex, out posed) && posed.Positions.Count == shape.Positions.Count) positions = posed.Positions;
            else positions = shape.Positions;
            baseByShape.Add(shapeIndex, allPositions.Count); positionByShape.Add(shapeIndex, positions);
            foreach (float[] p in positions) allPositions.Add(new Point3D(p[0], p[1], p[2]));
        }
        var mesh = new DqixModelMesh { ModelName = model.ModelName, Vertices = allPositions.Count, Joints = model.Nodes.Count };
        mesh.MaterialNames.AddRange(model.Materials.OrderBy(m => m.Index).Select(m => m.Name ?? ("material" + m.Index.ToString(CultureInfo.InvariantCulture))));
        mesh.Bounds = Rect3D.Empty;
        foreach (Point3D p in allPositions) mesh.Bounds.Union(p);
        foreach (DqixNsbmdNode node in model.Nodes.OrderBy(n => n.Index))
        {
            mesh.JointNames.Add(node.Name ?? ("node" + node.Index.ToString(CultureInfo.InvariantCulture)));
            mesh.JointParent = mesh.JointParent ?? new int[model.Nodes.Count]; mesh.JointParent[node.Index] = node.Parent;
        }
        var groups = new List<Tuple<int, bool, List<DqixNsbmdDraw>>>();
        var groupMap = new Dictionary<string, Tuple<int, bool, List<DqixNsbmdDraw>>>(StringComparer.Ordinal);
        foreach (DqixNsbmdDraw draw in model.RenderDraws)
        {
            string key = draw.MaterialIndex.ToString(CultureInfo.InvariantCulture) + "|" + (draw.Visible ? "1" : "0");
            Tuple<int, bool, List<DqixNsbmdDraw>> group;
            if (!groupMap.TryGetValue(key, out group)) { group = Tuple.Create(draw.MaterialIndex, !draw.Visible, new List<DqixNsbmdDraw>()); groupMap.Add(key, group); groups.Add(group); }
            group.Item3.Add(draw);
        }
        foreach (Tuple<int, bool, List<DqixNsbmdDraw>> group in groups)
        {
            token.ThrowIfCancellationRequested();
            DqixNsbmdMaterial material = materialByIndex[group.Item1]; DqixModelExportTexture binding = bindingByMaterial[group.Item1];
            var part = new DqixModelPart { MaterialIndex = group.Item1, ModelIndex = modelIndex, ModelName = model.ModelName,
                MaterialName = material.Name, MaterialTextureName = binding.TextureName, Address = binding.Address,
                HiddenByNodeVisibility = group.Item2, AssetId = binding.AssetId, HasAlpha = binding.Alpha,
                NativeAlpha = binding.NativeAlpha, BaseNativeAlpha = binding.NativeAlpha, DoubleSided = binding.DoubleSided };
            foreach (Point3D p in allPositions) part.Positions.Add(p);
            foreach (DqixNsbmdDraw draw in group.Item3)
            {
                DqixNsbmdShape shape = shapeByIndex[draw.ShapeIndex]; int baseIndex = baseByShape[shape.Index];
                foreach (int index in shape.Triangles)
                {
                    if (index < 0 || index >= shape.Positions.Count) throw new InvalidDataException("Native triangle index leaves its shape.");
                    part.Indices.Add(baseIndex + index);
                }
            }
            if (binding.FlatColor)
            {
                part.HasFlatColor = true; part.FlatR = binding.FlatR; part.FlatG = binding.FlatG; part.FlatB = binding.FlatB;
                part.Disposition = "native flat material colour (no texture)"; part.Reason = binding.Reason ?? "";
            }
            else
            {
                part.Disposition = "native verified material texture"; part.Reason = "";
                foreach (int shapeIndex in referenced)
                {
                    DqixNsbmdShape shape = shapeByIndex[shapeIndex];
                    for (int v = 0; v < shape.Positions.Count; v++)
                    {
                        float[] uv = v < shape.Texcoords.Count ? shape.Texcoords[v] : null;
                        part.UV.Add(uv == null || uv.Length < 2 ? new System.Windows.Point() : new System.Windows.Point(uv[0] / (double)binding.Width, uv[1] / (double)binding.Height));
                    }
                }
                int width, height; bool nativeSampling;
                using (Bitmap atlas = PreviewTextureSampling(part, binding.Pixels, binding.Address, token, true, out width, out height, out nativeSampling))
                {
                    string texturePath = WriteNativeTexture(nativeSampling ? binding.Pixels : atlas, destination, modelIndex, group.Item1, token);
                    part.TexturePath = texturePath; part.BaseTexturePath = texturePath;
                    part.TextureSHA256 = Hash(texturePath, token); part.BaseTextureSHA256 = part.TextureSHA256;
                    part.TextureRepeatS = nativeSampling && binding.Address != null && binding.Address.RepeatS;
                    part.TextureRepeatT = nativeSampling && binding.Address != null && binding.Address.RepeatT;
                    part.TextureMirrorS = nativeSampling && binding.Address != null && binding.Address.MirrorS;
                    part.TextureMirrorT = nativeSampling && binding.Address != null && binding.Address.MirrorT;
                }
            }
            mesh.Polygons += part.Indices.Count / 3; mesh.Parts.Add(part);
        }
        foreach (DqixNsbcaAnimation animation in animations)
        {
            token.ThrowIfCancellationRequested();
            if (animation == null || animation.Frames < 1 || animation.Frames > 3600) throw new InvalidDataException("Native skeletal clip frame count is outside [1, 3600].");
            var clip = new DqixModelClip { Name = animation.Name ?? "", Duration = Math.Max(0, animation.Frames - 1) / 30.0 };
            foreach (DqixNsbcaTrack sourceTrack in animation.Tracks)
            {
                if (sourceTrack.Target < 0 || sourceTrack.Target >= model.Nodes.Count) continue;
                DqixNsbmdNode node = model.Nodes[sourceTrack.Target];
                var times = new double[animation.Frames]; var frames = new Matrix3D[animation.Frames];
                for (int f = 0; f < animation.Frames; f++)
                {
                    times[f] = f / 30.0;
                    double[] rotation = node.Rotation.Select(v => (double)v).ToArray();
                    if (sourceTrack.HasRotation) { float[] animated = animation.RotationAt(f, sourceTrack.Index); if (animated != null) rotation = animated.Select(v => (double)v).ToArray(); }
                    double sx = sourceTrack.HasScale ? sourceTrack.ScaleX[f] : node.Scale[0];
                    double sy = sourceTrack.HasScale ? sourceTrack.ScaleY[f] : node.Scale[1];
                    double sz = sourceTrack.HasScale ? sourceTrack.ScaleZ[f] : node.Scale[2];
                    double tx = sourceTrack.HasTranslation ? sourceTrack.TranslationX[f] : node.Translation[0];
                    double ty = sourceTrack.HasTranslation ? sourceTrack.TranslationY[f] : node.Translation[1];
                    double tz = sourceTrack.HasTranslation ? sourceTrack.TranslationZ[f] : node.Translation[2];
                    frames[f] = new Matrix3D(sx * rotation[0], sx * rotation[1], sx * rotation[2], 0,
                        sy * rotation[3], sy * rotation[4], sy * rotation[5], 0, sz * rotation[6], sz * rotation[7], sz * rotation[8], 0,
                        tx, ty, tz, 1);
                }
                clip.Tracks.Add(new DqixModelJointTrack { Joint = sourceTrack.Target, Times = times, Frames = frames });
            }
            if (clip.Tracks.Count > 0) mesh.Clips.Add(clip);
        }
        mesh.MaterialTracks.AddRange(materialTracks); mesh.PatternClips.AddRange(patternClips);
        BuildNativeSkinArrays(mesh, model, referenced, baseByShape);
        if (mesh.Parts.Count == 0 || mesh.Triangles == 0) throw new InvalidDataException("Native conversion produced no drawable parts.");
        return mesh;
    }

    // Translate the NSBMD render-script skin expressions into the renderer's existing five-slot
    // influence contract. Unsupported expression shapes are rejected so LoadNativeOrFallback can
    // use the per-resource Apicula path instead of silently dropping a joint or matrix slot.
    static void BuildNativeSkinArrays(DqixModelMesh mesh, DqixNsbmdModel model, SortedSet<int> referenced,
        Dictionary<int, int> baseByShape)
    {
        if (model.Nodes.Count == 0 || model.Skins.Count == 0) return;
        if (model.Nodes.Any(n => n.Index < 0 || n.Index >= model.Nodes.Count) ||
            model.Nodes.Select(n => n.Index).Distinct().Count() != model.Nodes.Count)
            throw new InvalidDataException("Native skin node ordinals are not a dense renderer joint array.");

        int joints = model.Nodes.Count;
        mesh.JointParent = new int[joints]; mesh.JointRestLocal = new Matrix3D[joints];
        mesh.JointStaticAbove = new Matrix3D[joints]; mesh.JointInverseBind = Enumerable.Repeat(Matrix3D.Identity, joints).ToArray();
        var nodeByIndex = model.Nodes.ToDictionary(n => n.Index);
        for (int j = 0; j < joints; j++)
        {
            DqixNsbmdNode node = nodeByIndex[j];
            if (node.Parent < -1 || node.Parent >= joints)
                throw new InvalidDataException("Native skin joint " + j + " has invalid parent " + node.Parent + ".");
            // Retail stores the root as a self-parent (0 -> 0); the native pose reader treats any
            // non-earlier parent as a root. Mirror that established interpretation in the shared rig.
            mesh.JointParent[j] = node.Parent >= 0 && node.Parent < j ? node.Parent : -1;
            mesh.JointRestLocal[j] = NativeNodeRestMatrix(node);
            mesh.JointStaticAbove[j] = Matrix3D.Identity;
        }

        int vertices = mesh.Vertices;
        mesh.BindPositions = new Point3D[vertices]; mesh.InfluenceCount = new int[vertices];
        mesh.InfluenceJoint = new int[vertices * 5]; mesh.InfluenceWeight = new double[vertices * 5];
        var inverseVariants = new List<Tuple<int, float[], int>>();
        var cloneSources = new List<Tuple<int, int>>();
        var expressionByShape = new Dictionary<int, DqixSkinExpression>();
        foreach (DqixNsbmdSkin skin in model.Skins)
            if (!expressionByShape.ContainsKey(skin.MeshIndex)) expressionByShape.Add(skin.MeshIndex, skin.Expression);

        foreach (int shapeIndex in referenced)
        {
            DqixNsbmdShape shape = model.Shapes[shapeIndex];
            DqixSkinExpression shapeExpression;
            if (!expressionByShape.TryGetValue(shapeIndex, out shapeExpression) || shapeExpression == null)
                throw new InvalidDataException("Native skin has no render-script expression for shape " + shapeIndex + ".");
            int baseVertex = baseByShape[shapeIndex];
            for (int v = 0; v < shape.Positions.Count; v++)
            {
                DqixSkinExpression expression = shapeExpression;
                int slot = v < shape.VertexSlots.Count ? shape.VertexSlots[v] : -1;
                DqixSkinExpression restored;
                if (slot >= 0 && shape.Restored.TryGetValue(slot, out restored) && restored != null) expression = restored;
                float scale = ExtractNativeSkinScale(ref expression);
                if (expression == null || scale <= 0 || float.IsNaN(scale) || float.IsInfinity(scale))
                    throw new InvalidDataException("Native skin expression for shape " + shapeIndex + " vertex " + v + " has an unsupported scale.");
                float[] vertexScale = v < shape.VertexScales.Count ? shape.VertexScales[v] : null;
                float sx = scale * (vertexScale != null && vertexScale.Length > 0 ? vertexScale[0] : 1);
                float sy = scale * (vertexScale != null && vertexScale.Length > 1 ? vertexScale[1] : 1);
                float sz = scale * (vertexScale != null && vertexScale.Length > 2 ? vertexScale[2] : 1);
                float[] p = shape.Positions[v];
                mesh.BindPositions[baseVertex + v] = new Point3D(p[0] * sx, p[1] * sy, p[2] * sz);

                var terms = new List<Tuple<int, int, double>>();
                var bone = expression as DqixSkinBone;
                var blend = expression as DqixSkinBlend;
                if (bone != null) terms.Add(Tuple.Create(bone.Bone, -1, 1.0));
                else if (blend != null && blend.Terms != null && blend.Binds != null && blend.Weights != null &&
                    blend.Terms.Length == blend.Binds.Length && blend.Terms.Length == blend.Weights.Length && blend.Terms.Length > 0 && blend.Terms.Length <= 5)
                {
                    for (int k = 0; k < blend.Terms.Length; k++)
                    {
                        DqixSkinBone termBone = blend.Terms[k] as DqixSkinBone;
                        if (termBone == null) throw new InvalidDataException("Native nested skin blend is not representable by renderer influences.");
                        terms.Add(Tuple.Create(termBone.Bone, blend.Binds[k], (double)blend.Weights[k]));
                    }
                }
                else throw new InvalidDataException("Native skin expression for shape " + shapeIndex + " is not a direct bone or a flat five-term blend.");

                double total = terms.Sum(t => t.Item3);
                if (total <= 0 || double.IsNaN(total) || double.IsInfinity(total)) throw new InvalidDataException("Native skin weights are not positive and finite.");
                mesh.InfluenceCount[baseVertex + v] = terms.Count;
                for (int k = 0; k < terms.Count; k++)
                {
                    int sourceJoint = terms[k].Item1, bind = terms[k].Item2;
                    int joint = sourceJoint;
                    if (sourceJoint < 0 || sourceJoint >= joints) throw new InvalidDataException("Native skin references joint " + sourceJoint + " outside the model.");
                    if (bind >= 0)
                    {
                        if (bind >= model.InverseBinds.Count || model.InverseBinds[bind] == null)
                            throw new InvalidDataException("Native skin references missing inverse bind " + bind + ".");
                        joint = NativeSkinJointForBind(mesh, model, sourceJoint, bind, inverseVariants, cloneSources);
                    }
                    mesh.InfluenceJoint[(baseVertex + v) * 5 + k] = joint;
                    mesh.InfluenceWeight[(baseVertex + v) * 5 + k] = terms[k].Item3 / total;
                }
            }
        }
        mesh.JointHasMesh = new bool[mesh.Joints]; mesh.JointShapeCount = new int[mesh.Joints];
        foreach (DqixNsbmdDraw draw in model.RenderDraws)
            if (draw.NodeIndex >= 0 && draw.NodeIndex < joints) { mesh.JointHasMesh[draw.NodeIndex] = true; mesh.JointShapeCount[draw.NodeIndex]++; }
        foreach (Tuple<int, int> clone in cloneSources)
        {
            mesh.JointHasMesh[clone.Item2] = mesh.JointHasMesh[clone.Item1];
            mesh.JointShapeCount[clone.Item2] = mesh.JointShapeCount[clone.Item1];
        }
        // A matrix-variant slot has the same joint motion as its source bone. Duplicate the
        // source track so the unchanged renderer contract animates every proven bind variant.
        foreach (DqixModelClip clip in mesh.Clips)
            foreach (Tuple<int, int> clone in cloneSources)
            {
                DqixModelJointTrack sourceTrack = clip.Tracks.FirstOrDefault(t => t.Joint == clone.Item1);
                if (sourceTrack != null) clip.Tracks.Add(new DqixModelJointTrack { Joint = clone.Item2, Times = sourceTrack.Times, Frames = sourceTrack.Frames });
            }
        mesh.Joints = mesh.JointParent.Length;
    }

    static int NativeSkinJointForBind(DqixModelMesh mesh, DqixNsbmdModel model, int sourceJoint, int bind,
        List<Tuple<int, float[], int>> variants, List<Tuple<int, int>> cloneSources)
    {
        float[] values = model.InverseBinds[bind];
        if (IsNativeIdentityInverse(values)) return sourceJoint;
        foreach (Tuple<int, float[], int> variant in variants)
            if (variant.Item1 == sourceJoint && SameNativeInverse(variant.Item2, values)) return variant.Item3;

        int clone = mesh.JointParent.Length;
        Array.Resize(ref mesh.JointParent, clone + 1);
        Array.Resize(ref mesh.JointRestLocal, clone + 1);
        Array.Resize(ref mesh.JointStaticAbove, clone + 1);
        Array.Resize(ref mesh.JointInverseBind, clone + 1);
        mesh.JointParent[clone] = mesh.JointParent[sourceJoint];
        mesh.JointRestLocal[clone] = mesh.JointRestLocal[sourceJoint];
        mesh.JointStaticAbove[clone] = mesh.JointStaticAbove[sourceJoint];
        mesh.JointInverseBind[clone] = NativeInverseBindMatrix(values);
        string sourceName = sourceJoint < mesh.JointNames.Count ? mesh.JointNames[sourceJoint] : ("node" + sourceJoint.ToString(CultureInfo.InvariantCulture));
        mesh.JointNames.Add(sourceName + "#bind" + bind.ToString(CultureInfo.InvariantCulture));
        mesh.Joints = clone + 1;
        variants.Add(Tuple.Create(sourceJoint, values, clone));
        cloneSources.Add(Tuple.Create(sourceJoint, clone));
        return clone;
    }

    static float ExtractNativeSkinScale(ref DqixSkinExpression expression)
    {
        float scale = 1;
        while (expression is DqixSkinScaled)
        {
            DqixSkinScaled scaled = (DqixSkinScaled)expression;
            if (scaled.Inner == null || scaled.Scale <= 0 || float.IsNaN(scaled.Scale) || float.IsInfinity(scaled.Scale)) return -1;
            scale *= scaled.Scale; expression = scaled.Inner;
        }
        return scale;
    }

    static bool SameNativeInverse(float[] left, float[] right)
    {
        if (left == null || right == null) return left == right;
        if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    static bool IsNativeIdentityInverse(float[] values)
    {
        if (values == null || values.Length != 12) return false;
        for (int i = 0; i < values.Length; i++)
        {
            float expected = i == 0 || i == 4 || i == 8 ? 1 : 0;
            if (values[i] != expected) return false;
        }
        return true;
    }

    static Matrix3D NativeInverseBindMatrix(float[] values)
    {
        if (values == null || values.Length != 12) throw new InvalidDataException("Native inverse-bind matrix is not a 3x4 matrix.");
        // The NSBMD reader stores the 3x4 block column-major. DqixModelSkin uses WPF row-vector
        // matrices; transpose the linear block and retain the native translation vector.
        return new Matrix3D(values[0], values[3], values[6], 0, values[1], values[4], values[7], 0,
            values[2], values[5], values[8], 0, values[9], values[10], values[11], 1);
    }

    static Matrix3D NativeNodeRestMatrix(DqixNsbmdNode node)
    {
        float[] r = node.Rotation;
        double sx = node.Scale[0], sy = node.Scale[1], sz = node.Scale[2];
        return new Matrix3D(sx * r[0], sx * r[1], sx * r[2], 0,
            sy * r[3], sy * r[4], sy * r[5], 0,
            sz * r[6], sz * r[7], sz * r[8], 0,
            node.Translation[0], node.Translation[1], node.Translation[2], 1);
    }

    static string WriteNativeTexture(Bitmap bitmap, string destination, int model, int material, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using (var memory = new MemoryStream())
        {
            bitmap.Save(memory, ImageFormat.Png);
            byte[] png = memory.ToArray(); string hash = HashBytes(png);
            string path = Path.Combine(destination, "native-m" + model.ToString("D3", CultureInfo.InvariantCulture) + "-mat" + material.ToString("D3", CultureInfo.InvariantCulture) + "-" + hash + ".png");
            if (File.Exists(path)) { DqixViewerStartup.NoLinks(path); Check(Same(Hash(path, token), hash), "Cached native texture hash mismatch."); }
            else File.WriteAllBytes(path, png);
            return path;
        }
    }

    private DqixModelResult LoadCore(DqixModelContext context, bool rebuild, CancellationToken token, Action<string> progress, bool includeAnimations, IList<DqixAnimationMember> crossContainerAnimations)
    {
        if (context == null) throw new ArgumentNullException("context");
        var animations = includeAnimations ? context.Animations : new List<DqixAnimationMember>();
        var crossContainer = crossContainerAnimations == null ? new List<DqixAnimationMember>() : new List<DqixAnimationMember>(crossContainerAnimations);
        // Combined staging list: same-container first, then cross-container. The converter receives all of them.
        var allAnimations = new List<DqixAnimationMember>(); allAnimations.AddRange(animations); allAnimations.AddRange(crossContainer);
        VerifyCode(token);
        DqixModelCacheTrace.Watch(workspace, "workspace", false);
        DqixModelCacheTrace.Watch(Path.Combine(workspace, "VIEWER_USER_DATA"), "viewer-data", true);
        if (!privateCacheChecked || !Directory.Exists(cache))
        {
            DqixModelCacheTrace.Around("prepare-model-cache-root", cache, cache, workspace, delegate
            {
                if (!DqixViewerStartup.PrivateWorkspaceFolder(cache))
                    throw new DqixViewerStartup.PrivateRuleUnavailableException(cache, null);
            });
            privateCacheChecked = true;
        }
        if (progress != null) progress("Verifying exact native source/member identity...");
        byte[] native = VerifyNative(context, token);
        string pending = LocalPath(cache, "pending-" + Guid.NewGuid().ToString("N"));
        // Give each staging directory the same explicit private-folder rule as the cache root. Some
        // prepared workspaces do not reliably propagate the root's inherited rule to new children.
        DqixModelCacheTrace.Around("create-pending", pending, cache, workspace, delegate
        {
            if (!DqixViewerStartup.PrivateWorkspaceFolder(pending))
                throw new DqixViewerStartup.PrivateRuleUnavailableException(pending, null);
            DqixViewerStartup.NoLinks(pending);
        });
        long pendingCreatedTicks = Stopwatch.GetTimestamp();
        List<Binding> bindings = null;
        Task earlyConversion = null;
        CancellationTokenSource earlyCancel = null;
        string pinnedProcessing = null;
        try
        {
            string copy = Path.Combine(pending, "source.nsbmd");
            DqixModelCacheTrace.Around("write-source", copy, cache, workspace, delegate { File.WriteAllBytes(copy, native); });
            // Rest-pose thumbnails only need the native source for conversion. When no thumbnail-
            // compatible cache entry exists, start the verified converter while bindings are resolved;
            // the two read the same verified files and the conversion output does not depend on bindings.
            if (!rebuild && !includeAnimations && crossContainer.Count == 0 && !ThumbnailConversionCached(context.NativeSHA256))
            {
                earlyCancel = CancellationTokenSource.CreateLinkedTokenSource(token);
                string earlyOutput = Path.Combine(pending, "converted");
                CancellationToken earlyToken = earlyCancel.Token;
                earlyConversion = Task.Factory.StartNew(delegate { DqixModelCacheTrace.Around("convert-thumbnail", earlyOutput, cache, workspace, delegate { ConvertBounded(tool, copy, null, earlyOutput, earlyToken, null); }); },
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            // Verify every attached same-container animation member before any binding work, so a
            // tampered member rejects even on a cache hit. Streams are no longer written to the cache
            // staging folder here: material/colour/pattern tracks are decoded directly from these
            // verified bytes, and skeletal BCA files are staged only on a conversion miss. A cache hit
            // therefore performs no animation file staging at all.
            var extraInputs = new List<string>();
            long animationTotal = 0;
            var materialInputs = new List<byte[]>();
            long materialTotal = 0;
            for (int i = 0; i < context.MaterialAnimations.Count; i++)
            {
                var member = context.MaterialAnimations[i];
                byte[] memberBytes = ReadAnimationMember(member, token);
                Check(memberBytes.LongLength == member.Bytes && Same(HashBytes(memberBytes), member.SHA256),
                    "Same-container material animation member changed; rebuild the index: " + member.Name);
                materialTotal += memberBytes.LongLength;
                Check(materialTotal <= 16777216, "Same-container material animation staging byte limit.");
                materialInputs.Add(memberBytes);
            }
            var colourInputs = new List<byte[]>();
            long colourTotal = 0;
            for (int i = 0; i < context.ColourAnimations.Count; i++)
            {
                var member = context.ColourAnimations[i];
                byte[] memberBytes = ReadAnimationMember(member, token);
                Check(memberBytes.LongLength == member.Bytes && Same(HashBytes(memberBytes), member.SHA256),
                    "Same-container colour animation member changed; rebuild the index: " + member.Name);
                colourTotal += memberBytes.LongLength;
                Check(colourTotal <= 16777216, "Same-container colour animation staging byte limit.");
                colourInputs.Add(memberBytes);
            }
            var patternInputs = new List<byte[]>();
            long patternTotal = 0;
            for (int i = 0; i < context.PatternAnimations.Count; i++)
            {
                var member = context.PatternAnimations[i];
                byte[] memberBytes = ReadAnimationMember(member, token);
                Check(memberBytes.LongLength == member.Bytes && Same(HashBytes(memberBytes), member.SHA256),
                    "Same-container pattern animation member changed; rebuild the index: " + member.Name);
                patternTotal += memberBytes.LongLength;
                Check(patternTotal <= 16777216, "Same-container pattern animation staging byte limit.");
                patternInputs.Add(memberBytes);
            }
            var animationMemberBytes = new List<byte[]>();
            for (int i = 0; i < allAnimations.Count; i++)
            {
                var member = allAnimations[i];
                byte[] memberBytes = ReadAnimationMember(member, token);
                Check(memberBytes.LongLength == member.Bytes && Same(HashBytes(memberBytes), member.SHA256),
                    (i < animations.Count ? "Same-container" : "Cross-container") + " animation member changed; rebuild the index: " + member.Name);
                animationTotal += memberBytes.LongLength;
                Check(animationTotal <= 16777216, "Same-container animation staging byte limit.");
                animationMemberBytes.Add(memberBytes);
            }
            bindings = ResolveBindings(context, native, copy, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), token);
            string textureKey = String.Join("\n", bindings.Select(b => b.Material + ":" + b.AssetId + ":" + b.PNGHash + ":" + b.TextureName + ":" + b.PaletteName + ":" +
                (b.Address == null ? "" : b.Address.Parameters.ToString(CultureInfo.InvariantCulture)) + ":" + b.Reason + ":" +
                b.TextureContentHash + ":" + b.TextureOrigin));
            // The explicit attached-animation term keeps the cache key sensitive to the ordered member hashes even
            // though context.Id already covers them.
            string animationIdentity = allAnimations.Count.ToString(CultureInfo.InvariantCulture) + "\n" +
                String.Join("\n", allAnimations.Select(m => m.SHA256.ToLowerInvariant()));
            if (crossContainer.Count > 0) animationIdentity += "\ncross-container-tentative";
            if (!includeAnimations && context.Animations.Count > 0) animationIdentity += "\nrest-pose-only-v1";
            // Phase 3: material (BTA0) and pattern (BTP0) identity. Native (no converter), but the staged
            // bytes and decoded tracks must still key the cache so a tampered or changed member rebuilds.
            string materialIdentity = context.MaterialAnimations.Count.ToString(CultureInfo.InvariantCulture) + "\n" +
                String.Join("\n", context.MaterialAnimations.Select(m => m.SHA256.ToLowerInvariant()));
            string colourIdentity = context.ColourAnimations.Count.ToString(CultureInfo.InvariantCulture) + "\n" +
                String.Join("\n", context.ColourAnimations.Select(m => m.SHA256.ToLowerInvariant()));
            string patternIdentity = context.PatternAnimations.Count.ToString(CultureInfo.InvariantCulture) + "\n" +
                String.Join("\n", context.PatternAnimations.Select(m => m.SHA256.ToLowerInvariant()));
            animationIdentity += "\nmaterial:" + materialIdentity + "\ncolour:" + colourIdentity + "\npattern:" + patternIdentity;
            string key = Key(Version + "\n" + DqixModelGeometry.Version + "\n" + codeIdentity + "\n" + ConverterSHA256 + "\n" +
                (library.Catalog == null ? "explicit-test-library" : library.Catalog.Fingerprint) + "\n" + context.Id + "\n" +
                "occurrences:" + OccurrenceIdentity(context) + "\n" + animationIdentity + "\n" + context.SourceSHA256 + "\n" + context.NativeSHA256 + "\n" + textureKey);
            string destination = LocalPath(cache, key);
            using (var gate = new Mutex(false, @"Local\DQIXModel-" + Key(cache + key)))
            {
                bool held = false;
                try
                {
                    try { int signaled = WaitHandle.WaitAny(new WaitHandle[] { gate, token.WaitHandle }, 30000); Check(signaled != WaitHandle.WaitTimeout, "Model cache lock timeout."); held = signaled == 0; token.ThrowIfCancellationRequested(); }
                    catch (AbandonedMutexException) { held = true; }
                    token.ThrowIfCancellationRequested();
                    bool hit;
                    lock (cacheGate)
                    {
                        hit = Directory.Exists(destination) && !rebuild;
                        if (hit)
                        {
                            TouchCacheDirectory(destination);
                            PinCacheDirectory(destination);
                            pinnedProcessing = destination;
                        }
                    }
                    if (hit)
                    {
                        if (earlyConversion != null)
                        {
                            try { earlyCancel.Cancel(); } catch (Exception) { }
                            try { earlyConversion.Wait(10000); } catch (Exception) { }
                            try { earlyCancel.Dispose(); } catch (Exception) { }
                            earlyConversion = null; earlyCancel = null;
                        }
                        if (progress != null) progress("Verifying cached geometry and source-bound textures..."); VerifyReceipt(destination, key, token);
                    }
                    else
                    {
                        lock (cacheGate)
                        {
                            if (Directory.Exists(destination)) { DqixViewerStartup.NoLinks(destination); Directory.Delete(destination, true); }
                            RemoveCacheAccountingLocked(destination);
                        }
                        PruneBeforeLoad();
                        if (animationMemberBytes.Count > 0)
                        {
                            for (int i = 0; i < animationMemberBytes.Count; i++)
                            {
                                string staged = Path.Combine(pending, "anim-" + i + ".nsbca");
                                DqixModelCacheTrace.Around("write-animation", staged, cache, workspace, delegate { File.WriteAllBytes(staged, animationMemberBytes[i]); });
                                extraInputs.Add(staged);
                            }
                        }
                        if (earlyConversion != null)
                        {
                            try { earlyConversion.Wait(token); }
                            catch (AggregateException error)
                            {
                                var flat = error.Flatten();
                                if (flat.InnerExceptions.Count == 1) throw flat.InnerExceptions[0];
                                throw;
                            }
                            try { earlyCancel.Dispose(); } catch (Exception) { }
                            earlyConversion = null; earlyCancel = null;
                        }
                        else
                        {
                            if (progress != null) progress(extraInputs.Count == 0
                                ? "Converting one exact model (20-second limit; no animation inputs)..."
                                : "Converting one exact model with " + extraInputs.Count + " same-container animations (--all-animations; 20-second limit)...");
                            string convertedDirectory = Path.Combine(pending, "converted");
                            DqixModelCacheTrace.Around("convert-model", convertedDirectory, cache, workspace, delegate { ConvertBounded(tool, copy, extraInputs, convertedDirectory, token, progress); });
                        }
                    }
                    string root = hit ? destination : pending;
                    // Apicula writes one .dae per native model (multiple MDL0 blocks and/or several models inside
                    // one block each yield a geometry). Order on disk is not guaranteed, so map by name then ordinal.
                    var daes = Directory.GetFiles(Path.Combine(root, "converted"), "*.dae");
                    Check(daes.Length >= 1, "Unavailable: converter did not produce any geometry file.");
                    Array.Sort(daes, StringComparer.OrdinalIgnoreCase);
                    var nativeModels = bindings.Where(b => b.Model >= 0).Select(b => b.Model).Distinct().OrderBy(v => v).ToArray();
                    if (nativeModels.Length > 0)
                        Check(daes.Length == nativeModels.Length, "Unavailable: converter geometry count does not match the proven native model count.");
                    var nativeNames = new string[nativeModels.Length];
                    foreach (var binding in bindings) if (binding.Model >= 0 && nativeNames[binding.Model] == null) nativeNames[binding.Model] = binding.ModelName ?? "";
                    var meshes = new DqixModelMesh[daes.Length];
                    DqixNsbmdModel nativeScene = null;
                    try { nativeScene = DqixNsbmd.Read(native, context.NativePath); }
                    catch (Exception error) { if (error is OperationCanceledException) throw; }
                    for (int index = 0; index < daes.Length; index++)
                    {
                        meshes[index] = DqixModelGeometry.Read(daes[index], token);
                        if (nativeScene != null && nativeScene.RenderDraws.Count > 0 &&
                            String.Equals(nativeScene.ModelName ?? "", meshes[index].ModelName ?? "", StringComparison.Ordinal))
                        {
                            bool[] hidden = new bool[nativeScene.RenderDraws.Count];
                            int[] drawMaterials = new int[nativeScene.RenderDraws.Count];
                            int[] drawShapes = new int[nativeScene.RenderDraws.Count];
                            int[] drawNodes = new int[nativeScene.RenderDraws.Count];
                            for (int d = 0; d < nativeScene.RenderDraws.Count; d++)
                            {
                                DqixNsbmdDraw draw = nativeScene.RenderDraws[d];
                                hidden[d] = !draw.Visible;
                                drawMaterials[d] = draw.MaterialIndex;
                                drawShapes[d] = draw.ShapeIndex;
                                drawNodes[d] = draw.NodeIndex;
                            }
                            meshes[index] = DqixModelGeometry.Read(daes[index], token, hidden, drawMaterials, drawShapes, drawNodes);
                        }
                    }
                    // Node type evidence: count native render-script shapes attached to each node so the
                    // hierarchy can label a joint as a mesh node or a node only. No shape is guessed.
                    if (nativeScene != null && nativeScene.RenderDraws.Count > 0)
                    {
                        var nodeDraws = new Dictionary<int, int>();
                        foreach (DqixNsbmdDraw draw in nativeScene.RenderDraws)
                        {
                            if (draw.NodeIndex < 0 || draw.ShapeIndex < 0 || draw.ShapeIndex >= nativeScene.Shapes.Count) continue;
                            int count;
                            nodeDraws.TryGetValue(draw.NodeIndex, out count);
                            nodeDraws[draw.NodeIndex] = count + 1;
                        }
                        foreach (var parsed in meshes)
                        {
                            if (parsed.JointNames == null || parsed.JointNames.Count == 0) continue;
                            bool[] hasMesh = new bool[parsed.JointNames.Count];
                            int[] shapeCount = new int[parsed.JointNames.Count];
                            for (int j = 0; j < parsed.JointNames.Count; j++)
                            {
                                string jointName = parsed.JointNames[j] ?? "";
                                if (jointName.Length == 0) continue;
                                DqixNsbmdNode node = nativeScene.Nodes.FirstOrDefault(n => String.Equals(n.Name ?? "", jointName, StringComparison.OrdinalIgnoreCase));
                                int count;
                                if (node != null && nodeDraws.TryGetValue(node.Index, out count)) { shapeCount[j] = count; hasMesh[j] = count > 0; }
                            }
                            parsed.JointHasMesh = hasMesh; parsed.JointShapeCount = shapeCount;
                        }
                    }
                    // Phase 3: capture the native texture resource for pattern frame resolution.
                    DqixTextureEvidence.Resource nativeResource = null;
                    try { nativeResource = DqixTextureEvidence.Read(copy); } catch { }
                    if (nativeResource != null) foreach (var parsed in meshes) parsed.NativeResources.Add(nativeResource);
                    // Phase 3: native decode of material (BTA0) and pattern (BTP0) animation. These are not produced by
                    // apicula's DAE output, so they are decoded here from the staged native bytes using the verified
                    // DqixAreaScenes decoders. Each staged file yields one or more tracks/clips; they are attached to
                    // every parsed mesh (mirroring how clips are attached) and survive Merge via explicit copy below.
                    foreach (byte[] bytes in materialInputs)
                    {
                        foreach (var track in DqixAreaScenes.ReadMaterialTracks(bytes, true))
                        {
                            var mt = new DqixModelMaterialTrack { ClipName = track.ClipName, Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV };
                            foreach (var parsed in meshes) parsed.MaterialTracks.Add(mt);
                        }
                    }
                    foreach (byte[] bytes in colourInputs)
                    {
                        foreach (var track in DqixAreaScenes.ReadMaterialTracks(bytes, false))
                        {
                            var mt = new DqixModelMaterialTrack { ClipName = track.ClipName, Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV };
                            foreach (var parsed in meshes) parsed.MaterialTracks.Add(mt);
                        }
                    }
                    foreach (byte[] bytes in patternInputs)
                    {
                        foreach (var pat in DqixAreaScenes.ReadPatterns(bytes))
                        {
                            Func<DqixAreaScenes.PatternTrack, DqixAreaScenes.PatternKey, DqixModelPatternKey> resolve =
                                delegate (DqixAreaScenes.PatternTrack pt, DqixAreaScenes.PatternKey k)
                            {
                                // Resolve the native addressing for this material (from bindings) so UV SRT can be computed.
                                var addr = bindings.FirstOrDefault(b => String.Equals(b.Address != null ? b.Address.MaterialName : null, pt.Material, StringComparison.Ordinal));
                                DqixModelResources.Addressing address = addr == null ? null : addr.Address;
                                var patKey = new DqixModelPatternKey { Frame = k.Frame, Texture = k.Texture, Palette = k.Palette };
                                    // Resolve the native texture/palette donor and decode to a converted PNG in the cache.
                                    if (nativeResource != null && !String.IsNullOrEmpty(patKey.Texture))
                                    {
                                        try
                                        {
                                            var ts = nativeResource.Textures.Where(t2 => DqixTextureEvidence.DisplayName(t2.NameBytes) == patKey.Texture).ToArray();
                                            var ps = String.IsNullOrEmpty(patKey.Palette) ? new DqixTextureEvidence.Palette[0] :
                                                nativeResource.Palettes.Where(p => DqixTextureEvidence.DisplayName(p.NameBytes) == patKey.Palette).ToArray();
                                            if (ts.Length == 1)
                                            {
                                                DqixTextureEvidence.Texture tex = ts[0];
                                                DqixTextureEvidence.Palette pal = ps.Length == 1 ? ps[0] : null;
                                                // Clone the binding address before resolving so the base material transform
                                                // stored on the binding is not mutated by pattern-frame resolution.
                                                DqixModelResources.Addressing patternAddress = null;
                                                if (address != null)
                                                {
                                                    patternAddress = new DqixModelResources.Addressing();
                                                    patternAddress.Parameters = address.Parameters; patternAddress.Mask = address.Mask;
                                                    patternAddress.DiffuseAmbient = address.DiffuseAmbient; patternAddress.SpecularEmission = address.SpecularEmission; patternAddress.PolygonAttr = address.PolygonAttr;
                                                    patternAddress.Offset = address.Offset; patternAddress.Width = address.Width; patternAddress.Height = address.Height;
                                                    patternAddress.FlatColor = address.FlatColor; patternAddress.FlatR = address.FlatR; patternAddress.FlatG = address.FlatG; patternAddress.FlatB = address.FlatB;
                                                    patternAddress.Block = address.Block; patternAddress.ModelInBlock = address.ModelInBlock; patternAddress.Material = address.Material;
                                                    patternAddress.MaterialName = address.MaterialName; patternAddress.ModelName = address.ModelName;
                                                    patternAddress.ConverterMaterialName = address.ConverterMaterialName; patternAddress.ConverterModelName = address.ConverterModelName; patternAddress.UnsupportedReason = address.UnsupportedReason;
                                                    patternAddress.MaterialNameBytes = address.MaterialNameBytes; patternAddress.ModelNameBytes = address.ModelNameBytes;
                                                    patternAddress.CallbackType = address.CallbackType; patternAddress.Flags = address.Flags; patternAddress.ScaleX = address.ScaleX; patternAddress.ScaleY = address.ScaleY; patternAddress.TranslateX = address.TranslateX; patternAddress.TranslateY = address.TranslateY;
                                                    patternAddress.UMultiplier = address.UMultiplier; patternAddress.VMultiplier = address.VMultiplier; patternAddress.UOffset = address.UOffset; patternAddress.VOffset = address.VOffset;
                                                    patternAddress.TransformResolved = address.TransformResolved;
                                                    try { DqixModelResources.ResolveTextureTransform(patternAddress, tex); } catch { patternAddress = null; }
                                                }
                                                string fileName = "pattern-" + pat.Name + "-" + pt.Material + "-" + patKey.Frame + ".png";
                                                string path = null;
                                                // Cache hit: the verified cache destination already holds this exact frame PNG
                                                // (receipt-verified above). Reuse it instead of decoding and PNG-encoding every
                                                // pattern frame into pending on every load.
                                                if (hit)
                                                {
                                                    string cachedPath = Path.Combine(destination, fileName);
                                                    if (File.Exists(cachedPath)) path = cachedPath;
                                                }
                                                if (path == null)
                                                {
                                                    using (var decoded = DqixTextureEvidence.Decode(tex, pal))
                                                    {
                                                        path = Path.Combine(pending, fileName);
                                                        string savePath = path;
                                                        DqixModelCacheTrace.Around("write-pattern-texture", savePath, cache, workspace, delegate { decoded.Save(savePath, System.Drawing.Imaging.ImageFormat.Png); });
                                                    }
                                                }
                                                patKey.Path = path;
                                                patKey.TextureSHA256 = DqixModelResources.Hash(path, token);
                                                    // Compute transformed UV from the part's source UV using the resolved transform.
                                                    if (patternAddress != null && patternAddress.TransformResolved)
                                                    {
                                                        var mesh0 = meshes.Length > 0 ? meshes[0] : null;
                                                        var part = mesh0 == null ? null : mesh0.Parts.FirstOrDefault(p => String.Equals(p.MaterialName, pt.Material, StringComparison.Ordinal));
                                                        if (part != null)
                                                        {
                                                            if (part.SourceUV.Count == 0) { foreach (var u in part.UV) part.SourceUV.Add(u); }
                                                            if (part.SourceUV.Count == part.UV.Count)
                                                            {
                                                                patKey.UV = part.SourceUV.Select(p => new System.Windows.Point(
                                                                    p.X * patternAddress.UMultiplier + patternAddress.UOffset,
                                                                    p.Y * patternAddress.VMultiplier + patternAddress.VOffset)).ToList();
                                                            }
                                                        }
                                                    }
                                            }
                                        }
                                        catch { /* leave Path null; base texture retained */ }
                                    }
                                return patKey;
                            };
                            foreach (var parsed in meshes) DqixModelPatternAttach.Attach(parsed, new[] { pat }, resolve);
                        }
                    }
                    int expectedAnimationCount = allAnimations.Count;
                    if (expectedAnimationCount > 0)
                        foreach (var parsed in meshes)
                            CheckAnimationAttachment(parsed.Clips.Count, expectedAnimationCount);
                    bool clipMismatch;
                    var mesh = Merge(meshes, nativeNames, out clipMismatch, token);
                    if (nativeScene != null && daes.Length == 1 &&
                        String.Equals(nativeScene.ModelName ?? "", mesh.ModelName ?? "", StringComparison.Ordinal))
                    {
                        mesh.NativeVersion = nativeScene.Version;
                        mesh.NativeBounds = nativeScene.Bounds == null ? new float[0] : (float[])nativeScene.Bounds.Clone();
                        mesh.NativeUpScale = nativeScene.UpScale;
                        mesh.NativeVertexCount = nativeScene.VertexCount;
                        mesh.NativePolygonCount = nativeScene.PolygonCount;
                        mesh.NativeQuadCount = nativeScene.QuadCount;
                        mesh.NativeHasEmbeddedTextures = nativeScene.HasEmbeddedTextures;
                        mesh.NativeSiblingTexture = nativeScene.SiblingTexture ?? "";
                        mesh.NativePaletteNames = nativeScene.PaletteNames.ToArray();
                        mesh.NativePalettes = nativeScene.Palettes.Select(p => p == null ? new int[0] : (int[])p.Clone()).ToArray();
                        mesh.NativeTexelBlock = nativeScene.TexelBlock;
                        mesh.NativePaletteBound = nativeScene.PaletteBound;
                        mesh.NativePaletteConflict = nativeScene.PaletteConflict;
                        mesh.NativeProvenance = "DqixNsbmd.Read(" + (context.NativeSHA256 ?? "") + ")";
                    }
                    int unavailableClips = Math.Max(0, expectedAnimationCount - mesh.Clips.Count);
                    var details = new StringBuilder().AppendLine(Limitations).AppendLine()
                        .Append("Context: ").AppendLine(context.Id).Append("Source: ").AppendLine(context.Source)
                        .Append("Original: ").AppendLine(context.SourcePath).Append("Original SHA256: ").AppendLine(context.SourceSHA256)
                        .Append("Native member: ").AppendLine(context.NativePath).Append("Native SHA256: ").AppendLine(context.NativeSHA256)
                        .Append("Wrapper: ").AppendLine(context.WrapperChain)
                        .Append("Verified source relationship: ").AppendLine(context.VerifiedSourceRelationship)
                        .Append("Converter 3d4e91e SHA256: ").AppendLine(ConverterSHA256)
                        .Append("Geometry: ").Append(mesh.Vertices).Append(" vertices, ").Append(mesh.Triangles).Append(" triangles; ").Append(mesh.Joints)
                        .Append(" bind-neutral joints; residual ").Append(mesh.BindResidual.ToString("R", CultureInfo.InvariantCulture)).AppendLine()
                        .Append(mesh.NonplanarQuads).AppendLine(" nonplanar quads (including warped concave quads) use source-order fan triangulation as a preview approximation; not DS rasterization equivalence.");
                    if (!String.IsNullOrEmpty(context.AnimationBinding)) details.AppendLine(context.AnimationBinding);
                    if (!String.IsNullOrEmpty(context.AnimationIndexWarning)) details.AppendLine(context.AnimationIndexWarning);
                    if (allAnimations.Count > 0)
                    {
                        details.Append("Attached animations: ").Append(allAnimations.Count)
                            .Append(" member(s); ").Append(crossContainer.Count > 0 ? "CROSS-CONTAINER (tentative)" : "same-container evidence only")
                            .Append(", not certified game-time assignment.").AppendLine();
                        for (int i = 0; i < allAnimations.Count; i++)
                        {
                            details.Append("  anim-").Append(i).Append(".nsbca ").Append(allAnimations[i].Name)
                                .Append(" SHA256 ").AppendLine(allAnimations[i].SHA256.ToLowerInvariant());
                            if (!String.IsNullOrEmpty(allAnimations[i].WrapperChain))
                                details.Append("    ").AppendLine(allAnimations[i].Source).Append("    Package SHA256 ")
                                    .Append(allAnimations[i].SourceSHA256).Append("; wrapper ").AppendLine(allAnimations[i].WrapperChain);
                        }
                        foreach (var clip in mesh.Clips)
                        {
                            int frames = 0; foreach (var track in clip.Tracks) frames = Math.Max(frames, track.Times.Length);
                            details.Append("  clip '").Append(clip.Name).Append("': ").Append(frames).Append(" frames, ")
                                .Append(clip.Duration.ToString("R", CultureInfo.InvariantCulture)).Append(" s, ").Append(clip.Tracks.Count)
                                .AppendLine(" joint tracks; sampled at source rate (smooth SRT interpolation by default, stepped optional).");
                        }
                        if (unavailableClips > 0)
                            details.Append("Unavailable staged animations: ").Append(unavailableClips)
                                .AppendLine(" member(s) produced no converter clip (single-frame or zero-length BCA); no clip name, pose, or binding was guessed.");
                    }
                    else if (context.WithheldAnimations > 0)
                    {
                        details.Append("Withheld same-container animations: ").Append(context.WithheldAnimations)
                            .Append(" member(s); container holds ").Append(context.WithheldModels)
                            .AppendLine(" models; Phase 1 attaches only single-model containers.");
                    }
                    if (context.MaterialAnimations.Count > 0 || context.WithheldMaterialAnimations > 0)
                    {
                        details.Append("Same-container material (BTA0/nsbta) animations: ").Append(context.MaterialAnimations.Count).AppendLine(" member(s); texture SRT per frame, native decode.");
                        foreach (var m in context.MaterialAnimations) details.Append("  ").Append(m.Name).Append(" SHA256 ").AppendLine(m.SHA256.ToLowerInvariant());
                        if (context.WithheldMaterialAnimations > 0) details.Append("  withheld: ").Append(context.WithheldMaterialAnimations).AppendLine(" member(s).");
                    }
                    if (context.ColourAnimations.Count > 0 || context.WithheldColourAnimations > 0)
                    {
                        details.Append("Same-container colour (BMA0/nsbma) animations: ").Append(context.ColourAnimations.Count).AppendLine(" member(s); colour/material per frame, native decode.");
                        foreach (var m in context.ColourAnimations) details.Append("  ").Append(m.Name).Append(" SHA256 ").AppendLine(m.SHA256.ToLowerInvariant());
                        if (context.WithheldColourAnimations > 0) details.Append("  withheld: ").Append(context.WithheldColourAnimations).AppendLine(" member(s).");
                    }
                    if (context.PatternAnimations.Count > 0 || context.WithheldPatternAnimations > 0)
                    {
                        details.Append("Same-container pattern (BTP0/nsbtp) animations: ").Append(context.PatternAnimations.Count).AppendLine(" member(s); pattern frame swap, native decode.");
                        foreach (var m in context.PatternAnimations) details.Append("  ").Append(m.Name).Append(" SHA256 ").AppendLine(m.SHA256.ToLowerInvariant());
                        if (context.WithheldPatternAnimations > 0) details.Append("  withheld: ").Append(context.WithheldPatternAnimations).AppendLine(" member(s).");
                    }
                    int textured = 0, flatCount = 0; long pixels = 0;
                    foreach (var part in mesh.Parts)
                    {
                        token.ThrowIfCancellationRequested();
                        var found = bindings.Where(candidate => candidate.Model == part.ModelIndex && candidate.Material == part.MaterialIndex).ToArray();
                        Binding b = found.Length == 1 ? found[0] : null;
                        part.Reason = b == null ? String.Join("; ", bindings.Where(v => v.Model < 0).Select(v => v.Reason)
                            .DefaultIfEmpty("No unique native material context.")) : b.Reason;
                        if (b != null && !String.IsNullOrEmpty(b.ExternalBank))
                            details.Append("Model ").Append(part.ModelIndex).Append(" material ").Append(part.MaterialIndex).Append(" ").Append(part.MaterialName)
                                .Append(": texture from another archive, bound by unique name from ").Append(b.ExternalBank).AppendLine();
                        // The converter mesh supplies the positions, indices and UVs, so a native/converter material name
                        // mismatch means a colour or atlas could be attached to the wrong geometry. Textured parts already
                        // refuse to sample in that case (the reason blocks sampling below); flat parts must refuse the same way.
                        bool identityMismatch = b != null && b.Address != null &&
                            (b.Address.ConverterMaterialName != part.MaterialName || b.Address.ConverterModelName != part.ModelName);
                        // Phase 3: keep the native addressing on the part so material (BTA0) UV SRT can be applied per frame.
                        if (b != null) { part.Address = b.Address; part.MaterialTextureName = b.TextureName; }
                        if (nativeScene != null)
                        {
                            DqixNsbmdMaterial nm = nativeScene.Materials.FirstOrDefault(m => m.Index == part.MaterialIndex &&
                                String.Equals(m.Name ?? "", part.MaterialName ?? "", StringComparison.Ordinal));
                            if (nm == null) nm = nativeScene.Materials.FirstOrDefault(m => m.Index == part.MaterialIndex);
                            if (nm != null)
                            {
                                part.NativeDiffuseAmbient = nm.DiffuseAmbient;
                                part.NativeSpecularEmission = nm.SpecularEmission;
                                part.NativePolygonAttr = nm.PolygonAttr;
                                part.NativeTextureParameters = nm.TextureParameters;
                                part.NativeTextureMask = nm.TextureMask;
                                part.NativePaletteName = nm.PaletteName ?? "";
                                part.NativePaletteBase = nm.PaletteBase;
                            }
                            if (b != null)
                            {
                                if (nm == null)
                                {
                                    part.NativeDiffuseAmbient = b.Address.DiffuseAmbient;
                                    part.NativeSpecularEmission = b.Address.SpecularEmission;
                                    part.NativePolygonAttr = b.Address.PolygonAttr;
                                    part.NativeTextureParameters = b.Address.Parameters;
                                    part.NativeTextureMask = b.Address.Mask;
                                    part.NativePaletteName = b.PaletteName ?? "";
                                }
                                DqixNsbmdTexture nt = nativeScene.Textures.FirstOrDefault(t =>
                                    String.Equals(t.Name ?? "", b.TextureName ?? "", StringComparison.Ordinal));
                                if (nt == null && nm != null && nm.TextureIndex >= 0 && nm.TextureIndex < nativeScene.Textures.Count)
                                    nt = nativeScene.Textures[nm.TextureIndex];
                                if (nt != null)
                                {
                                    part.NativeTextureFormat = nt.Format;
                                    part.NativeTextureRawParameters = nt.Parameters;
                                    part.NativeTextureOriginalWidth = nt.OriginalWidth;
                                    part.NativeTextureOriginalHeight = nt.OriginalHeight;
                                    part.NativeTexturePaletteIndex = nt.PaletteIndex;
                                    part.NativeTexturePaletteCount = nt.PaletteCount;
                                    part.NativeTextureBank = !String.IsNullOrEmpty(nt.Bank) ? nt.Bank : (b.ExternalBank ?? "");
                                    part.NativeTextureProvenance = !String.IsNullOrEmpty(nt.Provenance) ? nt.Provenance : (b.TextureOrigin ?? "");
                                }
                                else
                                {
                                    part.NativeTextureBank = b.ExternalBank ?? "";
                                    part.NativeTextureProvenance = !String.IsNullOrEmpty(b.TextureOrigin) ? b.TextureOrigin : (b.Reason ?? "");
                                }
                            }
                        }
                        if (identityMismatch) part.Reason = "Native model/material name and converter index identity differ.";
                        // A textureless material resolved to its native diffuse colour renders as a flat base colour.
                        // It carries no texture, no UV dependency and no sampling, so it is settled here. The reason
                        // stays the truthful native reason. Native alpha/culling are recorded but not claimed as DS
                        // equivalents (see Limitations).
                        if (b != null && b.FlatColor && !identityMismatch)
                        {
                            part.HasFlatColor = true; part.FlatR = b.FlatR; part.FlatG = b.FlatG; part.FlatB = b.FlatB;
                            part.NativeAlpha = b.NativeAlpha; part.BaseNativeAlpha = b.NativeAlpha; part.DoubleSided = b.DoubleSided;
                            part.Reason = b.Reason;
                            part.Disposition = "native flat material colour (no texture)";
                            flatCount++;
                            details.Append("Model ").Append(part.ModelIndex).Append(" material ").Append(part.MaterialIndex).Append(" ").Append(part.MaterialName).Append(": ").AppendLine(part.Disposition)
                                .Append("  Native DIF_AMB @").Append(b.Address.Offset + 4).Append(" = 0x").Append(b.Address.DiffuseAmbient.ToString("X8"))
                                .Append("; diffuse RGB ").Append(part.FlatR).Append(",").Append(part.FlatG).Append(",").Append(part.FlatB)
                                .Append("; native alpha ").Append(part.NativeAlpha).Append("; native double-sided ").Append(part.DoubleSided).AppendLine()
                                .Append("  Native diffuse used as a flat base colour; no DS lighting/alpha/culling equivalence.");
                            continue;
                        }
                        if (!part.HasTextureCoordinates)
                        {
                            part.Reason = "Native geometry has no texture coordinates.";
                            part.Disposition = "explicit-untextured-no-uv";
                        }
                        if (b != null && b.Pixels != null && String.IsNullOrEmpty(part.Reason))
                        {
                            try
                            {
                                int atlasWidth, atlasHeight;
                                bool nativeSampling;
                                using (var atlas = PreviewTextureSampling(part, b.Pixels, b.Address, token, !hit, out atlasWidth, out atlasHeight, out nativeSampling))
                                {
                                    pixels += (long)atlasWidth * atlasHeight; Check(pixels <= 4194304, "Per-model sampling memory limit.");
                                    // Model ordinal is part of the name so two models that both declare material 0 cannot collide.
                                    string texture = Path.Combine(root, "material-" + part.ModelIndex + "-" + part.MaterialIndex + ".png");
                                    if (!hit) DqixModelCacheTrace.Around("write-material-texture", texture, cache, workspace, delegate { if (nativeSampling) b.Pixels.Save(texture, ImageFormat.Png); else atlas.Save(texture, ImageFormat.Png); });
                                    part.TextureSHA256 = Hash(texture, token); part.TexturePath = texture; part.BaseTexturePath = texture; part.BaseTextureSHA256 = part.TextureSHA256; part.AssetId = b.AssetId; part.HasAlpha = b.Alpha; part.NativeAlpha = b.NativeAlpha; part.BaseNativeAlpha = b.NativeAlpha; part.DoubleSided = b.DoubleSided;
                                    part.Disposition = (String.IsNullOrEmpty(b.TextureOrigin) ? "Verified native " : "Source-bound native ") +
                                        b.Address.S + " S / " + b.Address.T + " T" + (nativeSampling ? "; native texture addressing" : ""); textured++;
                                    details.Append("Model ").Append(part.ModelIndex).Append(" material ").Append(part.MaterialIndex).Append(" ").Append(part.MaterialName).Append(": ").AppendLine(part.Disposition)
                                        .Append("  Native parameter @").Append(b.Address.Offset + 20).Append(" = 0x").Append(b.Address.Parameters.ToString("X8"))
                                        .Append("; texture bytes ").Append(b.TextureName).Append("; palette bytes ").AppendLine(b.PaletteName)
                                        .Append(!String.IsNullOrEmpty(b.TextureOrigin) ? "  Bound from " + b.TextureOrigin +
                                                "; pixel content SHA256 " + b.TextureContentHash
                                                : b.NativeTexture ? "  Own TEX0 texture; the file's own pixels, no library row."
                                                : "  Canonical asset " + b.AssetId + "; PNG SHA256 " + b.PNGHash).AppendLine();
                                    }
                                }
                                catch (Exception error) { if (error is OperationCanceledException) throw; part.TexturePath = null; part.Reason = error.Message; part.Disposition = "unsupported-texture-sampling"; }
                        }
                        if (part.TexturePath == null) details.Append("Model ").Append(part.ModelIndex).Append(" material ").Append(part.MaterialIndex).Append(" ").Append(part.MaterialName).Append(": visibly untextured — ").AppendLine(part.Reason);
                    }
                    Check(Same(Hash(context.SourcePath, token), context.SourceSHA256) && Same(Hash(context.NativePath, token), context.NativeSHA256), "Source changed while generating preview.");
                    foreach (var member in allAnimations.Concat(context.MaterialAnimations).Concat(context.ColourAnimations).Concat(context.PatternAnimations)
                        .GroupBy(m => m.Path + "|" + (String.IsNullOrEmpty(m.WrapperChain) ? m.SHA256 : m.SourceSHA256)).Select(g => g.First()))
                        Check(Same(Hash(LocalPath(workspace, member.Path), token), String.IsNullOrEmpty(member.WrapperChain) ? member.SHA256 : member.SourceSHA256),
                            "Source-bound animation member changed while generating preview: " + member.Name);
                    foreach (var b in bindings) if (b.Pixels != null && !String.IsNullOrEmpty(b.PNGPath)) Check(Same(HashUnlinked(b.PNGPath, token), b.PNGHash), "Canonical texture changed while generating preview.");
                    if (!hit)
                    {
                        var receipt = new Receipt { Key = key, Version = Version, NativeSHA256 = context.NativeSHA256, ConverterSHA256 = ConverterSHA256, Provenance = details.ToString() };
                        long entryBytes = 0;
                        foreach (string file in CacheFiles(root))
                        {
                            long fileBytes = new FileInfo(file).Length;
                            entryBytes += fileBytes;
                            receipt.Files.Add(new FileIdentity { Path = file.Substring(root.Length + 1), Bytes = fileBytes, SHA256 = Hash(file, token) });
                        }
                        File.WriteAllText(Path.Combine(root, "receipt.json"), Serializer().Serialize(receipt));
                        token.ThrowIfCancellationRequested();
                        lock (cacheGate)
                        {
                            DqixModelCacheTrace.Log("promote-pending.begin", pending, "destination=" + destination);
                            DqixModelCacheTrace.MovePendingToCache(pending, destination, cache, workspace, pendingCreatedTicks);
                            DqixModelCacheTrace.Log("promote-pending.ok", destination, "from=" + pending);
                            AddCacheAccountingLocked(destination, entryBytes, context.NativeSHA256, animationMemberBytes.Count == 0);
                            TouchCacheDirectory(destination);
                            PinCacheDirectory(destination);
                            pinnedProcessing = destination;
                        }
                        foreach (var part in mesh.Parts) if (part.TexturePath != null) part.TexturePath = Path.Combine(destination, Path.GetFileName(part.TexturePath));
                        foreach (var part in mesh.Parts) if (part.BaseTexturePath != null) part.BaseTexturePath = Path.Combine(destination, Path.GetFileName(part.BaseTexturePath));
                    }
                    // Phase 3: rewrite resolved pattern-frame texture paths from pending to the cache destination.
                    // This must run on cache hits too, because pattern PNGs are always decoded into `pending` above
                    // and the cached mesh references the destination copy.
                    foreach (var pc in mesh.PatternClips)
                        foreach (var pt in pc.Tracks)
                            foreach (var k in pt.Keys)
                                if (!String.IsNullOrEmpty(k.Path)) k.Path = Path.Combine(destination, Path.GetFileName(k.Path));
                    // Defensive: ensure no derived texture path still points at the transient pending directory.
                    // Resolve TexturePath.
                    foreach (var part in mesh.Parts)
                        if (part.TexturePath != null)
                        {
                            bool isPending = part.TexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool missing = !File.Exists(part.TexturePath);
                            if (isPending || missing)
                            {
                                string fn = Path.GetFileName(part.TexturePath);
                                string cand = Path.Combine(destination, fn);
                                if (!File.Exists(cand) && File.Exists(part.TexturePath)) { try { File.Copy(part.TexturePath, cand, true); } catch { } }
                                if (!File.Exists(cand))
                                {
                                    try
                                    {
                                        var found = Directory.GetFiles(destination, fn, SearchOption.AllDirectories);
                                        if (found.Length > 0) cand = found[0];
                                    }
                                    catch { }
                                }
                                if (File.Exists(cand)) part.TexturePath = cand;
                                else part.TexturePath = null;
                            }
                        }
                    // Resolve BaseTexturePath (used by animation restore) with the same rules so it never retains a pending path.
                    foreach (var part in mesh.Parts)
                        if (part.BaseTexturePath != null)
                        {
                            bool isPending = part.BaseTexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool missing = !File.Exists(part.BaseTexturePath);
                            if (isPending || missing)
                            {
                                string fn = Path.GetFileName(part.BaseTexturePath);
                                string cand = Path.Combine(destination, fn);
                                if (!File.Exists(cand) && File.Exists(part.BaseTexturePath)) { try { File.Copy(part.BaseTexturePath, cand, true); } catch { } }
                                if (!File.Exists(cand))
                                {
                                    try
                                    {
                                        var found = Directory.GetFiles(destination, fn, SearchOption.AllDirectories);
                                        if (found.Length > 0) cand = found[0];
                                    }
                                    catch { }
                                }
                                if (File.Exists(cand)) part.BaseTexturePath = cand;
                                else
                                {
                                    // Fall back to the resolved TexturePath rather than leaving a pending/unresolvable path.
                                    if (part.TexturePath != null && part.TexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(part.TexturePath))
                                        part.BaseTexturePath = part.TexturePath;
                                    else part.BaseTexturePath = null;
                                }
                            }
                        }
                    // Final normalization: keep BaseTexturePath consistent with TexturePath when it is null.
                    foreach (var part in mesh.Parts)
                    {
                        if (part.BaseTexturePath == null && part.TexturePath != null &&
                            part.TexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(part.TexturePath))
                            part.BaseTexturePath = part.TexturePath;
                        if (part.TexturePath == null && part.BaseTexturePath != null &&
                            part.BaseTexturePath.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(part.BaseTexturePath))
                            part.TexturePath = part.BaseTexturePath;
                        if (part.BaseTextureSHA256 == null && part.TextureSHA256 != null) part.BaseTextureSHA256 = part.TextureSHA256;
                        if (part.BaseNativeAlpha < 0) part.BaseNativeAlpha = part.NativeAlpha;
                    }
                    foreach (var pc in mesh.PatternClips)
                        foreach (var pt in pc.Tracks)
                            foreach (var k in pt.Keys)
                                if (!String.IsNullOrEmpty(k.Path))
                                {
                                    bool isPending = k.Path.IndexOf("\\pending-", StringComparison.OrdinalIgnoreCase) >= 0;
                                    bool missing = !File.Exists(k.Path);
                                    if (isPending || missing)
                                    {
                                        string fn = Path.GetFileName(k.Path);
                                        string cand = Path.Combine(destination, fn);
                                        if (!File.Exists(cand) && File.Exists(k.Path)) { try { File.Copy(k.Path, cand, true); } catch { } }
                                        if (!File.Exists(cand))
                                        {
                                            try { var found = Directory.GetFiles(destination, fn, SearchOption.AllDirectories); if (found.Length > 0) cand = found[0]; } catch { }
                                        }
                                        if (File.Exists(cand)) k.Path = cand;
                                        else k.Path = null;
                                    }
                                }
                    string animationDisposition = !includeAnimations ? "not loaded: rest-pose thumbnail"
                        : crossContainer.Count > 0
                        ? "cross-container-tentative: " + allAnimations.Count + (allAnimations.Count == 1 ? " clip" : " clips")
                        : (animations.Count > 0 || context.MaterialAnimations.Count > 0 || context.ColourAnimations.Count > 0 || context.PatternAnimations.Count > 0)
                        ? (String.IsNullOrEmpty(context.AnimationBinding) ? "same-container-source-bound: " : "same-mon-package-source-bound: ") + allAnimations.Count + " skeletal, " + context.MaterialAnimations.Count + " material, " + context.ColourAnimations.Count + " colour, " + context.PatternAnimations.Count + " pattern"
                        : context.WithheldAnimations > 0 ? "withheld: container holds " + context.WithheldModels + " models" : "none";
                    if (clipMismatch) animationDisposition += "; animation merge mismatch";
                    if (unavailableClips > 0) animationDisposition += "; " + unavailableClips + " staged clip(s) unavailable (converter emitted no clip)";
                    SetCacheDirectoryTimestampBestEffort(destination);
                    token.ThrowIfCancellationRequested();
                    // TexturedMaterials counts texture-bound parts only; FlatColorMaterials counts textureless parts
                    // resolved to their native diffuse colour. Both are honest, separate counts. Never claims DS
                    // lighting/alpha/culling equivalence (see Limitations).
                    string disposition = textured == mesh.Parts.Count ? "Verified textured static approximation"
                        : flatCount == mesh.Parts.Count ? "Verified native flat material colour (no texture) static approximation"
                        : textured + flatCount == mesh.Parts.Count ? "Verified textured and native flat material colour (no texture) static approximation"
                        : "Geometry with explicit untextured materials";
                    if (!hit) PruneBeforeLoad();
                    return new DqixModelResult { Mesh = mesh, ContextId = context.Id, CacheKey = key, CacheDirectory = destination, CacheHit = hit,
                        AttachedAnimations = expectedAnimationCount, UnavailableAnimations = unavailableClips, AnimationDisposition = animationDisposition,
                        CrossContainerAnimations = crossContainer.Count > 0 ? crossContainer : null,
                        TexturedMaterials = textured, FlatColorMaterials = flatCount, Provenance = details.ToString(), Disposition = disposition };
                }
                finally { if (held) gate.ReleaseMutex(); }
            }
        }
        catch (Exception error)
        {
            DqixModelCacheTrace.Exception("load-failed", pending, cache, workspace, error);
            throw;
        }
        finally
        {
            if (pinnedProcessing != null) UnpinCacheDirectory(pinnedProcessing);
            if (earlyCancel != null) { try { earlyCancel.Cancel(); } catch (Exception) { } }
            if (earlyConversion != null) { try { earlyConversion.Wait(10000); } catch (Exception) { } }
            if (earlyCancel != null) { try { earlyCancel.Dispose(); } catch (Exception) { } }
            if (bindings != null) foreach (var b in bindings) if (b.Pixels != null) b.Pixels.Dispose();
            if (Directory.Exists(pending))
            {
                DqixModelCacheTrace.Log("delete-pending.begin", pending, "cache=" + cache);
                try { DqixViewerStartup.NoLinks(pending); Directory.Delete(pending, true); DqixModelCacheTrace.Log("delete-pending.ok", pending, "cache=" + cache); }
                catch (Exception error) { DqixModelCacheTrace.Exception("delete-pending.failed", pending, cache, workspace, error); if (!(error is IOException)) throw; }
            }
        }
    }
    // Zone scene element to model resource structure (dqix-decomp commit 0a5023cb,
    // include/World/BmdjScriptNode.h 8-40 and include/World/Zone3D.h 95-215).
    // BmdjSceneElement carries a BmdjElementResource union { polygons | Model3D* };
    // Zone3D types firstBMDJStruct_41c_ as BmdjScriptNode*, grottoTileMapData_420_ as
    // GrottoTileMapRecord*, plus ZoneSavedActorState and terrainElements_. Zone models share
    // textures through Model3D::ApplyTexturesFromModel / SetTEX0 and
    // Zone3D::ProcessNSBTXFile_0201445c. Headers are new at this pin (absent at the previous
    // pin); verified against the raw header text at decomp-matching. This block is typing and
    // per-association evidence only: it never approves blanket cross-model TEX0 use (see the
    // MainBranch "External texture attachment" limit: each runtime association still needs
    // specific evidence).
    public enum DqixBmdjElementKind { Unknown = 0, Polygons = 1, Model = 2 }
    public sealed class DqixZoneSceneLinkage
    {
        // USA field offsets from Zone3D.h static checks: node head 0x41c, grotto tile map 0x420,
        // terrain array 0x824. JPN shifts to 0x43c/0x844; only the USA values are recorded here.
        public const int ZoneNodeHeadOffsetUSA = 0x41c;
        public const int ZoneGrottoTileMapOffsetUSA = 0x420;
        public const int ZoneTerrainArrayOffsetUSA = 0x824;
        // sizeof checks from the headers: node 0x58 (elements @0x44, next @0x54),
        // element 0x70, script state 0x3c, grotto tile-map record 0x48, saved actor 0x18.
        public const int BmdjScriptNodeSize = 0x58;
        public const int BmdjScriptNodeElementsOffset = 0x44;
        public const int BmdjScriptNodeNextOffset = 0x54;
        public const int BmdjSceneElementSize = 0x70;
        public const int GrottoTileMapRecordSize = 0x48;
        public const int ZoneSavedActorStateSize = 0x18;
    }
    // Zone/overlay object resource naming and animation slot table (dqix-decomp commit
    // bde5d45becd39067f75b57466d9560b5826e0769, NewDevelopmentLeads #2-3:
    // src/Combat/Main/FormatFilenameAndSetExtension02014d18.cpp 8-17,
    // src/World/LoadZoneObjectResource.cpp 14-70, include/World/ZoneResourceInitialization.h,
    // include/World/ZoneObjectResourceLoading.h 9-29). Zone object records hold a resource
    // NAME, not a numeric id (Src02015134.id is a char* name pointer; func_02014a24 tests
    // name[3]=='A'): the filename is "ARC:/<name>.<ext>", with the model extension nsbmd and
    // the collision extension col2 resolved from the pinned USA ROM rodata at 0x020ef1de
    // ("ARC:/%s"), 0x020ef1e6 ("."), 0x020ef1e8 ("nsbmd") and 0x020ef1ee ("col2"); the same
    // rodata also carries ".ambl" and "%s.bats". Per-model animation resources are selected
    // by flag mask into fixed slots (ROM table data_020e6f48 at 0x020e6f48, entries[6] with
    // a mask==0 terminator): 0x1->slot 0 nsbca, 0x2->slot 1 nsbma, 0x4->slot 3 nsbta,
    // 0x8->slot 2 nsbtp, 0x10->slot -1 bcfg. The 0,1,3,2,-1 slot order is the game's and is
    // preserved exactly; slot -1 takes the BCFG package path
    // (Object3D::LoadType0AnimationPackageFromBCFGScript) while every other slot takes
    // Object3D::LoadType0AnimationFromPersistentMemory. Table/builder helpers and per-member
    // evidence only: they never stage, convert or attach files by themselves, and they never
    // approve an animation assignment beyond its container.
    public struct DqixZoneAnimationSlot
    {
        public uint Mask;
        public int Slot;
        public string Extension;
    }
    public sealed class DqixZoneAnimationRequest
    {
        public int Slot;
        public string Filename;
    }
    public static class DqixZoneObjectResources
    {
        public const string VirtualPrefix = "ARC:/";
        public static DqixZoneAnimationSlot[] Entries()
        {
            // Exact ROM order (data_020e6f48), terminator included: the game loop runs
            // `for (resource = entries; resource->mask != 0; resource++)`.
            return new DqixZoneAnimationSlot[]
            {
                new DqixZoneAnimationSlot { Mask = 0x1, Slot = 0, Extension = "nsbca" },
                new DqixZoneAnimationSlot { Mask = 0x2, Slot = 1, Extension = "nsbma" },
                new DqixZoneAnimationSlot { Mask = 0x4, Slot = 3, Extension = "nsbta" },
                new DqixZoneAnimationSlot { Mask = 0x8, Slot = 2, Extension = "nsbtp" },
                new DqixZoneAnimationSlot { Mask = 0x10, Slot = -1, Extension = "bcfg" },
                new DqixZoneAnimationSlot { Mask = 0x0, Slot = 0, Extension = "" }
            };
        }
        // Mirrors FormatFilenameAndSetExtension02014d18 exactly: sprintf(buffer, "ARC:/%s",
        // name), then strcpy(dot+1, ext) after the last dot, else strcat(buffer, ".", ext).
        // The name is a bare resource name (never a numeric id); separators are rejected so
        // the virtual ARC:/ path cannot escape its namespace.
        public static string ResourceFilename(string name, string extension)
        {
            if (String.IsNullOrEmpty(name)) throw new ArgumentException("Zone resource name is required.");
            if (name.IndexOfAny(new char[] { '/', '\\', ':' }) >= 0 || name.IndexOf("..", StringComparison.Ordinal) >= 0)
                throw new ArgumentException("Zone resource name must be a bare resource name.");
            foreach (char c in name) if (c < 0x20 || c == 0x7f) throw new ArgumentException("Zone resource name must be a bare resource name.");
            if (String.IsNullOrEmpty(extension)) throw new ArgumentException("Zone resource extension is required.");
            if (extension.IndexOfAny(new char[] { '/', '\\', ':', '.' }) >= 0)
                throw new ArgumentException("Zone resource extension must be bare (for example nsbmd).");
            string buffer = VirtualPrefix + name;
            int dot = buffer.LastIndexOf('.');
            if (dot >= 0) return buffer.Substring(0, dot + 1) + extension;
            return buffer + "." + extension;
        }
        // Mirrors the func_020151cc animation loop: table order, per-entry flag test against
        // the source pad[2] flag byte, one filename per selected entry. Slot -1 entries are
        // the BCFG package path; every other slot is a persistent-memory animation load.
        public static List<DqixZoneAnimationRequest> FilenamesForFlags(string name, int animationFlags)
        {
            var requests = new List<DqixZoneAnimationRequest>();
            foreach (DqixZoneAnimationSlot entry in Entries())
            {
                if (entry.Mask == 0) break;
                if ((entry.Mask & (uint)animationFlags) != 0)
                {
                    var request = new DqixZoneAnimationRequest();
                    request.Slot = entry.Slot;
                    request.Filename = ResourceFilename(name, entry.Extension);
                    requests.Add(request);
                }
            }
            return requests;
        }
        // Game-exact ordinal extension match (the ROM table holds fixed char[8] bytes; no
        // text normalization). Returns false with mask 0 / slot -2 for anything unlisted.
        public static bool TryDescribeExtension(string extension, out uint mask, out int slot)
        {
            foreach (DqixZoneAnimationSlot entry in Entries())
            {
                if (entry.Mask == 0) break;
                if (String.Equals(entry.Extension, extension, StringComparison.Ordinal)) { mask = entry.Mask; slot = entry.Slot; return true; }
            }
            mask = 0; slot = -2; return false;
        }
    }
    // One named shared-TEX0 association: host model material(s) render with a texture whose
    // TEX0 bytes live in a different (donor) model, as wired at runtime by
    // Model3D::ApplyTexturesFromModel (NSBXX_LinkTEX0ToMDL0 over the donor rawTEX_) or
    // Model3D::SetTEX0 / Zone3D::ProcessNSBTXFile_0201445c. Exactly one texture name per
    // association; a second shared texture needs a second association record.
    public sealed class DqixSharedTexAssociation
    {
        public string HostNativeSHA256, DonorNativeSHA256;
        public string TextureNameBytesBase64;
        public int HostBlockOffset, HostModelIndex, HostMaterialIndex;
    }
    static bool SharedTexHash(string value) { return value != null && value.Length == 64 && value.All(c => Uri.IsHexDigit(c)); }
    public static string DescribeSharedTexAssociation(DqixSharedTexAssociation association)
    {
        if (association == null) throw new ArgumentNullException("association");
        return "host=" + (association.HostNativeSHA256 ?? "") + " donor=" + (association.DonorNativeSHA256 ?? "") +
            " texture=" + (association.TextureNameBytesBase64 ?? "") +
            " material=" + association.HostBlockOffset + ":" + association.HostModelIndex + ":" + association.HostMaterialIndex;
    }
    // Per-association structural proof on already-staged native copies (same bounded files the
    // resolver stages). Proves: (a) both files are BMD0/NSBMD natives, (b) the host material at
    // the recorded (block, model, material) references the recorded 16-byte texture raw name,
    // (c) the donor TEX0 carries exactly one texture with that raw name. Pixel/canonical
    // admission still goes through the normal binding path; this never whitelists a donor model
    // for all of its textures or all hosts.
    public static void VerifySharedTexAssociation(DqixSharedTexAssociation association, string hostCopy, string donorCopy)
    {
        if (association == null) throw new ArgumentNullException("association");
        Check(SharedTexHash(association.HostNativeSHA256) && SharedTexHash(association.DonorNativeSHA256),
            "Shared TEX0 association needs exact host and donor native SHA256 identity.");
        Check(!String.Equals(association.HostNativeSHA256, association.DonorNativeSHA256, StringComparison.OrdinalIgnoreCase),
            "Shared TEX0 association needs distinct host and donor natives; identical files are self-contained, not shared.");
        byte[] name;
        try { name = Convert.FromBase64String(association.TextureNameBytesBase64 ?? ""); }
        catch { throw new InvalidDataException("Shared TEX0 association needs exactly sixteen texture raw-name bytes."); }
        Check(name.Length == 16, "Shared TEX0 association needs exactly sixteen texture raw-name bytes.");
        var hostBindings = DqixTextureEvidence.ReadStaticMaterialBindings(hostCopy);
        var host = hostBindings.FirstOrDefault(b => b.BlockOffset == association.HostBlockOffset &&
            b.ModelIndex == association.HostModelIndex && b.MaterialIndex == association.HostMaterialIndex);
        Check(host != null, "Shared TEX0 host material identity is not a native binding.");
        Check(DqixTextureEvidence.RawNameEquals(host.TextureNameBytes, name),
            "Shared TEX0 host material does not reference the associated texture raw name.");
        var donor = DqixTextureEvidence.Read(donorCopy);
        int matches = donor.Textures.Count(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, name));
        Check(matches == 1, matches == 0 ?
            "Donor TEX0 carries no texture with the associated raw name; external/unknown textures remain untextured." :
            "Ambiguous donor TEX0 raw texture name; no first-match fallback.");
    }
    // Monster model linkage (dqix-decomp commit bde5d45, NewDevelopmentLead #1:
    // include/Resource/MonsterDefinition.h 7-20,43-50; Overlay 14 modelName->GP2
    // loader via Object3D::LoadFromCCHROrCMOTArchive). Bestiary builds "%s.mon"
    // from modelName and loads it through data/pack_lv5/enemy.gp2 (GPC2, 601 .mon
    // members) then a NARC into BMD0+BCA0. Numeric monster ids are never mapped
    // here: pass the modelName stem (observed .mon stem charset is ASCII
    // alphanumerics/underscore). Mirrors Resolve-DqixMonsterModel in
    // Get-DqixMonsterModelEvidence.ps1; member-existence proof stays with the
    // GPC2 reader, not this pure filename constructor.
    public const string MonsterArchiveSelector = "data/pack_lv5/enemy.gp2";
    public const string MonsterMemberFormat = "{0}.mon";
    public static string ResolveMonsterModel(string modelName)
    {
        if (String.IsNullOrEmpty(modelName)) throw new ArgumentException("Monster model name is required.");
        foreach (char c in modelName)
        {
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok) throw new ArgumentException("ModelName must be ASCII alphanumerics/underscore (observed .mon stem charset).");
        }
        string member = string.Format(MonsterMemberFormat, modelName);
        return MonsterArchiveSelector + " > " + member;
    }
}
// Native Nitro animation formats, read into one exportable shape.
//
// The layouts follow the published structure recorded in
// docs/workbench/nitro-animation-format-notes.md: a 16-byte container header, one section,
// and a dictionary whose entries point at the animations (or, for MAT0, are the material
// records themselves). Every offset is bounds-checked before it is followed, and anything
// the literature leaves undecoded is reported as unsupported rather than guessed at. The
// three formats here are the ones apicula deliberately does not export (BTA, BTP) or does
// not read at all (BMA).
// Application-side adapter that puts the native clip readers on the browsing surface. The All
// Files panel holds delegates rather than calling this directly, so the panel still compiles on
// its own; this class is the wiring the viewer supplies.
public static class DqixAnimationClipActions
{
    public const int MaxClipBytes = 4194304;
    public static string KindOf(string path)
    {
        if (String.IsNullOrEmpty(path)) return null;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".nsbca") return "nsbca";
        if (extension == ".nsbtp") return "nsbtp";
        if (extension == ".nsbta") return "nsbta";
        if (extension == ".nsbma") return "nsbma";
        return null;
    }
    public static bool IsNativeClip(string path) { return KindOf(path) != null; }
    public static string KindOfSignature(string signature)
    {
        if (signature == "BCA0") return "nsbca";
        if (signature == "BTP0") return "nsbtp";
        if (signature == "BTA0") return "nsbta";
        if (signature == "BMA0") return "nsbma";
        return null;
    }

    static byte[] ReadBounded(string path)
    {
        FileInfo info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Clip source is missing.", path);
        if (info.Length < 0x18 || info.Length > MaxClipBytes) throw new InvalidDataException("Clip size limit: " + info.Length + " bytes.");
        byte[] bytes = new byte[info.Length];
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            int read = 0;
            while (read < bytes.Length)
            {
                int step = stream.Read(bytes, read, bytes.Length - read);
                if (step <= 0) throw new InvalidDataException("Clip source ended early.");
                read += step;
            }
        }
        return bytes;
    }
    public static DqixAnimationFormats.Clip Load(string path)
    {
        string kind = KindOf(path);
        if (kind == null) throw new InvalidDataException("Not a native animation clip: " + path);
        return DqixAnimationFormats.Read(kind, ReadBounded(path), path);
    }
    // Null when the file is not a clip, so a caller can tell "nothing to preview" from a failure.
    public static string Summary(string path)
    {
        string kind = KindOf(path);
        if (kind == null) return null;
        if (kind == "nsbca") return DqixNsbca.Describe(DqixNsbca.Read(ReadBounded(path), path));
        return DqixAnimationFormats.Describe(Load(path));
    }
    public static string Export(string path, string destination)
    {
        if (KindOf(path) == "nsbca")
        {
            DqixExportRules.RequireNewFile(destination, "clip JSON file name");
            byte[] text = Encoding.UTF8.GetBytes(DqixNsbca.ToJson(DqixNsbca.Read(ReadBounded(path), path)));
            File.WriteAllBytes(destination, text);
            using (SHA256 sha = SHA256.Create())
            {
                StringBuilder hash = new StringBuilder();
                foreach (byte value in sha.ComputeHash(text)) hash.Append(value.ToString("x2"));
                return hash.ToString();
            }
        }
        return DqixAnimationFormats.WriteJson(Load(path), destination);
    }
}
public static class DqixAnimationFormats
{
    public sealed class Channel
    {
        public string Target;          // material name the channel drives
        public string Name;            // textureIndex, uvTranslationU, diffuse, ...
        public bool Unsupported;       // true when no published parser decodes this channel
        public string Note;            // units, or why the values are absent
        public int Step = 1;           // BMA0 only: stored every Nth frame
        public int LastInterp;         // BMA0 only: last frame that is still interpolated
        public List<double> Values = new List<double>();
    }
    public sealed class Clip
    {
        public string Kind, Source;
        public int Frames, FrameRate = 60;
        public bool FramesDerived;     // true when the file carries no frame count we may trust
        public readonly List<Channel> Channels = new List<Channel>();
    }
    static void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string Stamp(byte[] bytes, int at)
    {
        Check(at >= 0 && at + 4 <= bytes.Length, "Animation stamp is out of range.");
        return ((char)bytes[at]).ToString() + ((char)bytes[at + 1]).ToString() + ((char)bytes[at + 2]).ToString() + ((char)bytes[at + 3]).ToString();
    }
    static int U16(byte[] bytes, int at)
    {
        Check(at >= 0 && at + 2 <= bytes.Length, "Animation read is out of range.");
        return bytes[at] | (bytes[at + 1] << 8);
    }
    static uint U32(byte[] bytes, int at)
    {
        Check(at >= 0 && at + 4 <= bytes.Length, "Animation read is out of range.");
        return (uint)(bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24));
    }
    static string Name(byte[] bytes, int at)
    {
        Check(at >= 0 && at + 16 <= bytes.Length, "Animation name is out of range.");
        int length = 0;
        while (length < 16 && bytes[at + length] != 0) length++;
        return Encoding.ASCII.GetString(bytes, at, length);
    }
    // Container invariants: stamp, byte order mark, version, declared size, header layout and
    // one section whose range lies inside the file. These catch a truncated or wrapped file
    // before any offset is followed.
    static void Section(byte[] bytes, string stamp, string sectionStamp, out int start, out int size)
    {
        Check(bytes != null && bytes.Length >= 0x18 && bytes.Length <= 16777216, stamp + ": file size limit.");
        Check(Stamp(bytes, 0) == stamp, stamp + ": stamp mismatch, found " + Stamp(bytes, 0) + ".");
        Check(U16(bytes, 4) == 0xFEFF, stamp + ": byte order mark missing.");
        Check(U16(bytes, 6) == 1, stamp + ": unsupported version.");
        Check(U32(bytes, 8) == (uint)bytes.Length, stamp + ": declared size does not match the file.");
        Check(U16(bytes, 0x0C) == 0x10 && U16(bytes, 0x0E) >= 1, stamp + ": header layout.");
        start = (int)U32(bytes, 0x10);
        Check(start >= 0x14 && start + 8 <= bytes.Length, stamp + ": section offset.");
        size = (int)U32(bytes, start + 4);
        Check(size >= 0x10 && start + size <= bytes.Length, stamp + ": section range.");
        Check(Stamp(bytes, start) == sectionStamp, stamp + ": expected section " + sectionStamp + ", found " + Stamp(bytes, start) + ".");
    }
    sealed class Dict
    {
        public int Count, EntrySize;
        public string[] Names;
        public uint[] Offsets;
        public byte[][] Data;
    }
    // Dictionary: dummy byte, count, size, tree offset, data offset, then at the data offset an
    // entry size and data-info size followed by the entries and their 16-byte names. The
    // Patricia tree is skipped, which is safe for reading.
    static Dict ReadDict(byte[] bytes, int start, int size, int offset, string what)
    {
        int at = start + offset;
        Check(offset >= 0 && offset + 0x0C <= size, what + ": dictionary offset.");
        int count = bytes[at + 1];
        int total = U16(bytes, at + 2);
        int data = U16(bytes, at + 6);
        Check(count >= 0 && count <= 128 && total >= 0x0C && offset + total <= size, what + ": dictionary size.");
        Check(data >= 0x0C && data + 4 <= total, what + ": dictionary data offset.");
        int info = at + data;
        int entrySize = U16(bytes, info);
        int infoSize = U16(bytes, info + 2);
        Check(entrySize >= 1 && entrySize <= 0x40 && infoSize >= 4 && data + infoSize <= total, what + ": dictionary entry size.");
        int entries = info + 4;
        int names = at + data + infoSize;
        Check(entries + count * entrySize <= start + size, what + ": dictionary entries.");
        Check(names + count * 16 <= start + size, what + ": dictionary names.");
        Dict dict = new Dict { Count = count, EntrySize = entrySize, Names = new string[count], Offsets = new uint[count], Data = new byte[count][] };
        for (int i = 0; i < count; i++)
        {
            dict.Offsets[i] = U32(bytes, entries + i * entrySize);
            dict.Data[i] = new byte[entrySize];
            Array.Copy(bytes, entries + i * entrySize, dict.Data[i], 0, entrySize);
            dict.Names[i] = Name(bytes, names + i * 16);
        }
        return dict;
    }
    static string[] Table(byte[] bytes, int at, int count, string what)
    {
        Check(count >= 0 && count <= 128 && at >= 0 && at + count * 16 <= bytes.Length, what + ": name table range.");
        string[] names = new string[count];
        for (int i = 0; i < count; i++) names[i] = Name(bytes, at + i * 16);
        return names;
    }
    static string Flags(int flags) { return "0x" + flags.ToString("X4", CultureInfo.InvariantCulture); }

    // NSBTP / BTP0: a per-material flipbook of texture and palette indices. Each keyframe holds
    // until the next one, so the exported channel is already expanded to one value per frame.
    public static Clip ReadBtp(byte[] bytes, string source)
    {
        int start, size;
        Section(bytes, "BTP0", "PAT0", out start, out size);
        Dict materials = ReadDict(bytes, start, size, 8, "BTP0");
        Check(materials.EntrySize == 4, "BTP0: dictionary entries are not offsets.");
        Clip clip = new Clip { Kind = "nsbtp", Source = source };
        for (int i = 0; i < materials.Count; i++)
        {
            int anim = start + (int)materials.Offsets[i];
            Check(anim >= start + 8 && anim + 0x0C <= start + size, "BTP0: animation range.");
            Check(Stamp(bytes, anim) == "M\0PT", "BTP0: pattern animation stamp is not M.0.PT.");
            int frames = U16(bytes, anim + 4);
            Check(frames >= 1 && frames <= 4096, "BTP0: frame count.");
            if (i == 0) clip.Frames = frames; else Check(frames == clip.Frames, "BTP0: clips disagree on frame count.");
            int textureCount = bytes[anim + 6];
            int paletteCount = bytes[anim + 7];
            string[] textureNames = Table(bytes, anim + U16(bytes, anim + 8), textureCount, "BTP0 texture");
            string[] paletteNames = Table(bytes, anim + U16(bytes, anim + 0x0A), paletteCount, "BTP0 palette");
            Dict tracks = ReadDict(bytes, start, size, (anim - start) + 0x0C, "BTP0 tracks");
            Check(tracks.EntrySize == 8, "BTP0: track entries are not 8-byte records.");
            for (int t = 0; t < tracks.Count; t++)
            {
                byte[] record = tracks.Data[t];
                int keys = (int)((uint)(record[0] | (record[1] << 8) | (record[2] << 16) | (record[3] << 24)));
                int keyAt = anim + (record[6] | (record[7] << 8));
                Check(keys >= 1 && keys <= 4096, "BTP0: keyframe count.");
                double[] texture = new double[frames];
                double[] palette = new double[frames];
                int last = -1;
                for (int k = 0; k < keys; k++)
                {
                    int key = keyAt + k * 4;
                    Check(key + 4 <= start + size, "BTP0: keyframe range.");
                    int frame = U16(bytes, key);
                    Check(frame > last && frame < frames, "BTP0: keyframes must ascend inside the clip.");
                    last = frame;
                    int textureIndex = bytes[key + 2];
                    int paletteIndex = bytes[key + 3];
                    Check(textureIndex < textureCount && paletteIndex < paletteCount, "BTP0: keyframe index is out of range.");
                    for (int f = frame; f < frames; f++) { texture[f] = textureIndex; palette[f] = paletteIndex; }
                }
                clip.Channels.Add(new Channel { Target = tracks.Names[t], Name = "textureIndex", Note = "texture names: " + String.Join(", ", textureNames), Values = new List<double>(texture) });
                clip.Channels.Add(new Channel { Target = tracks.Names[t], Name = "paletteIndex", Note = "palette names: " + String.Join(", ", paletteNames), Values = new List<double>(palette) });
            }
        }
        Check(clip.Channels.Count > 0, "BTP0: no pattern tracks.");
        return clip;
    }

    // NSBTA / BTA0: texture-coordinate animation. Channels 3 and 4 are U and V translation and
    // are the only ones any published parser decodes; channels 0-2 are reported unsupported
    // with their raw flag rather than being treated as zero.
    public static Clip ReadBta(byte[] bytes, string source)
    {
        int start, size;
        Section(bytes, "BTA0", "SRT0", out start, out size);
        Dict animations = ReadDict(bytes, start, size, 8, "BTA0");
        Check(animations.EntrySize == 4, "BTA0: dictionary entries are not offsets.");
        Clip clip = new Clip { Kind = "nsbta", Source = source };
        for (int i = 0; i < animations.Count; i++)
        {
            int anim = start + (int)animations.Offsets[i];
            Check(anim >= start + 8 && anim + 8 <= start + size, "BTA0: animation range.");
            Check(Stamp(bytes, anim) == "M\0AT", "BTA0: material animation stamp is not M.0.AT.");
            int frames = U16(bytes, anim + 4);
            Check(frames >= 1 && frames <= 4096, "BTA0: frame count.");
            if (i == 0) clip.Frames = frames; else Check(frames == clip.Frames, "BTA0: clips disagree on frame count.");
            Dict tracks = ReadDict(bytes, start, size, (anim - start) + 8, "BTA0 tracks");
            Check(tracks.EntrySize == 0x28, "BTA0: track entry size is not 0x28.");
            for (int t = 0; t < tracks.Count; t++)
            {
                byte[] record = tracks.Data[t];
                Check(tracks.EntrySize == 0x28, "BTA0: track entry size.");
                for (int c = 0; c < 5; c++)
                {
                    int at = c * 8;
                    int keys = record[at] | (record[at + 1] << 8);
                    int flags = record[at + 2] | (record[at + 3] << 8);
                    uint payload = (uint)(record[at + 4] | (record[at + 5] << 8) | (record[at + 6] << 16) | (record[at + 7] << 24));
                    Channel channel = new Channel { Target = tracks.Names[t] };
                    channel.Name = c == 3 ? "uvTranslationU" : c == 4 ? "uvTranslationV" : "uvChannel" + c.ToString(CultureInfo.InvariantCulture);
                    if (c < 3)
                    {
                        channel.Unsupported = true;
                        channel.Note = "texture scale/rotation is not decoded by any published parser (flag " + Flags(flags) + ")";
                        clip.Channels.Add(channel);
                        continue;
                    }
                    if (flags != 0x1000)
                    {
                        channel.Unsupported = true;
                        channel.Note = "constant texture coordinate is undecoded (flag " + Flags(flags) + ", payload 0x" + payload.ToString("X8", CultureInfo.InvariantCulture) + ")";
                        clip.Channels.Add(channel);
                        continue;
                    }
                    Check(keys == frames, "BTA0: sampled channel keyframe count does not match the clip.");
                    int data = anim + (int)payload;
                    Check(data >= start + 8 && data + frames * 2 <= start + size, "BTA0: sampled channel range (payload " + payload.ToString(CultureInfo.InvariantCulture) + ", frames " + frames.ToString(CultureInfo.InvariantCulture) + ", section " + size.ToString(CultureInfo.InvariantCulture) + ").");
                    channel.Note = "texture coordinate, fixed 1.10.5";
                    for (int f = 0; f < frames; f++) channel.Values.Add(U16(bytes, data + f * 2) / 32.0);
                    clip.Channels.Add(channel);
                }
            }
        }
        return clip;
    }

    // NSBMA / BMA0: material colour. The dictionary entries are the five info words themselves
    // (diffuse, ambient, emission, specular, polygon alpha), which is what the Nitro runtime
    // reads; GBATEK's page for this format is speculative. A constant channel sets bit 29 and
    // the value in the low 16 bits. A sampled channel keeps an offset in the low 16 bits, the
    // last interpolated frame in bits 16-28 and a step mask in bits 30-31. Stored samples are
    // exported as they are (no blending): the runtime blends between them, but its blend is a
    // per-field average whose result is not a stored sample, so guessing it would invent data.
    // NSBMA / BMA0: material colour. The section dictionary points at animations
    // ("M\\0AM"), and each animation carries its own dictionary whose entries are the five
    // info words (diffuse, ambient, emission, specular, polygon alpha) in the order the Nitro
    // runtime reads them; GBATEK's page for this format is speculative. A constant channel sets
    // bit 29 with the value in the low 16 bits. A sampled channel keeps an offset in the low 16
    // bits (relative to the animation), the last interpolated frame in bits 16-28 and a step
    // mask in bits 30-31. Stored samples are exported unblended.
    public static Clip ReadBma(byte[] bytes, string source, int frameHint)
    {
        int start, size;
        Section(bytes, "BMA0", "MAT0", out start, out size);
        Dict animations = ReadDict(bytes, start, size, 8, "BMA0");
        Check(animations.EntrySize == 4, "BMA0: dictionary entries are not offsets.");
        string[] names = { "diffuse", "ambient", "emission", "specular", "polygonAlpha" };
        Clip clip = new Clip { Kind = "nsbma", Source = source };
        for (int i = 0; i < animations.Count; i++)
        {
            int anim = start + (int)animations.Offsets[i];
            Check(anim >= start + 8 && anim + 8 <= start + size, "BMA0: animation range.");
            Check(Stamp(bytes, anim) == "M\0AM", "BMA0: material animation stamp is not M.0.AM.");
            int frames = U16(bytes, anim + 4);
            Check(frames >= 1 && frames <= 4096, "BMA0: frame count.");
            if (i == 0) clip.Frames = frameHint > 0 ? frameHint : frames;
            Dict materials = ReadDict(bytes, start, size, (anim - start) + 8, "BMA0 records");
            Check(materials.EntrySize == 0x14, "BMA0: dictionary entries are not material records.");
            for (int m = 0; m < materials.Count; m++)
            {
                byte[] record = materials.Data[m];
                for (int c = 0; c < 5; c++)
                {
                    uint info = (uint)(record[c * 4] | (record[c * 4 + 1] << 8) | (record[c * 4 + 2] << 16) | (record[c * 4 + 3] << 24));
                    Channel channel = new Channel { Target = materials.Names[m], Name = names[c] };
                    if ((info & 0x20000000u) != 0)
                    {
                        int value = (int)(info & 0xFFFFu);
                        channel.Note = c < 4 ? "constant BGR555 colour, expanded to RGB" : "constant polygon alpha";
                        channel.LastInterp = (int)((info >> 16) & 0x1FFFu);
                        if (c < 4) AddColour(channel, value); else channel.Values.Add(value & 0xFF);
                    }
                    else
                    {
                        int offset = (int)(info & 0xFFFFu);
                        int lastInterp = (int)((info >> 16) & 0x1FFFu);
                        int stepBits = (int)((info >> 30) & 3u);
                        int step = 1 << stepBits;
                        int count = lastInterp / step + 1;
                        Check(count >= 1 && count <= 4096, "BMA0: sampled channel count.");
                        // Relative to the resource (the MAT0 section), proven on real clips.
                        int data = start + offset;
                        int width = c < 4 ? 2 : 1;
                        Check(data >= start + 8 && data + count * width <= start + size, "BMA0: sampled channel range (offset " + offset.ToString(CultureInfo.InvariantCulture) + ", count " + count.ToString(CultureInfo.InvariantCulture) + ", section " + size.ToString(CultureInfo.InvariantCulture) + ").");
                        channel.Step = step;
                        channel.LastInterp = lastInterp;
                        channel.Note = (c < 4 ? "BGR555 samples expanded to RGB" : "polygon alpha samples") + ", every " + step.ToString(CultureInfo.InvariantCulture) + " frame(s), last interpolated frame " + lastInterp.ToString(CultureInfo.InvariantCulture);
                        for (int s = 0; s < count; s++)
                        {
                            int value = c < 4 ? U16(bytes, data + s * 2) : bytes[data + s];
                            if (c < 4) AddColour(channel, value); else channel.Values.Add(value);
                        }
                    }
                    clip.Channels.Add(channel);
                }
            }
        }
        return clip;
    }
    // BGR555 to RGB, three values per sample, so a consumer never has to know the packing.
    static void AddColour(Channel channel, int value)
    {
        channel.Values.Add((value & 0x1F) * 255 / 31);
        channel.Values.Add(((value >> 5) & 0x1F) * 255 / 31);
        channel.Values.Add(((value >> 10) & 0x1F) * 255 / 31);
    }

    public static Clip Read(string kind, byte[] bytes, string source)
    {
        if (kind == "nsbtp") return ReadBtp(bytes, source);
        if (kind == "nsbta") return ReadBta(bytes, source);
        if (kind == "nsbma") return ReadBma(bytes, source, 0);
        if (kind == "nsbca") return ReadNsbca(bytes, source);
        throw new InvalidDataException("No native reader for animation kind " + kind + ".");
    }
    // BCA0 is skeletal: one track per bone, and a rotation sample is an index into the animation's
    // pivot or basis matrix table, not an angle. The clip therefore carries the stored index and a flag
    // that says which table it indexes. No matrix is turned into an angle here, because the file holds
    // no angle to turn.
    public static Clip ReadNsbca(byte[] bytes, string source)
    {
        List<DqixNsbcaAnimation> animations = DqixNsbca.Read(bytes, source);
        Clip clip = new Clip { Kind = "nsbca", Source = source };
        int frames = 0;
        foreach (DqixNsbcaAnimation animation in animations) if (animation.Frames > frames) frames = animation.Frames;
        clip.Frames = frames;
        // The file stores a frame count and no rate. 60 Hz is the rate the rest of this codebase reads
        // the DS animation tables at, so the clip says 60 and FramesDerived stays false.
        clip.FrameRate = 60;
        foreach (DqixNsbcaAnimation animation in animations)
        {
            foreach (DqixNsbcaTrack track in animation.Tracks)
            {
                string target = "node" + track.Target;
                if (track.HasTranslation)
                {
                    AddCurve(clip, target, "translationX", track.TranslationX, "translation along X; the file's 1.3.12 fixed point divided by 4096");
                    AddCurve(clip, target, "translationY", track.TranslationY, "translation along Y; the file's 1.3.12 fixed point divided by 4096");
                    AddCurve(clip, target, "translationZ", track.TranslationZ, "translation along Z; the file's 1.3.12 fixed point divided by 4096");
                }
                if (track.HasScale)
                {
                    AddCurve(clip, target, "scaleX", track.ScaleX, "scale along X; the file's fixed point divided by 4096");
                    AddCurve(clip, target, "scaleY", track.ScaleY, "scale along Y; the file's fixed point divided by 4096");
                    AddCurve(clip, target, "scaleZ", track.ScaleZ, "scale along Z; the file's fixed point divided by 4096");
                }
                if (track.HasRotation)
                {
                    int pivotCount = animation.PivotMatrices.Count, basisCount = animation.BasisMatrices.Count;
                    bool outside = false;
                    for (int f = 0; f < track.RotationIndex.Length; f++)
                    {
                        int index = track.RotationIndex[f];
                        int available = track.RotationIsPivot[f] ? pivotCount : basisCount;
                        if (index < 0 || index >= available) outside = true;
                    }
                    Channel indexChannel = AddCurve(clip, target, "rotationIndex", ToDouble(track.RotationIndex), "index into the animation's matrix table; not an angle");
                    if (indexChannel != null && outside)
                    {
                        indexChannel.Unsupported = true;
                        indexChannel.Note = "a stored index leaves its matrix table; the value is kept and nothing is applied";
                    }
                    double[] pivot = new double[track.RotationIndex.Length];
                    for (int f = 0; f < pivot.Length; f++) pivot[f] = track.RotationIsPivot[f] ? 1 : 0;
                    AddCurve(clip, target, "rotationIsPivot", pivot, "1 = pivot matrix table, 0 = basis matrix table");
                }
            }
        }
        return clip;
    }
    static Channel AddCurve(Clip clip, string target, string name, double[] values, string note)
    {
        if (values == null) return null;
        Channel channel = new Channel { Target = target, Name = name, Note = note };
        foreach (double value in values) channel.Values.Add(value);
        clip.Channels.Add(channel);
        return channel;
    }
    static double[] ToDouble(int[] values)
    {
        if (values == null) return null;
        double[] result = new double[values.Length];
        for (int i = 0; i < values.Length; i++) result[i] = values[i];
        return result;
    }
    public static string Describe(Clip clip)
    {
        if (clip == null) return "no animation clip";
        int unsupported = clip.Channels.Count(c => c.Unsupported);
        return clip.Kind + " clip: " + clip.Frames.ToString(CultureInfo.InvariantCulture) + " frame(s) at " +
            clip.FrameRate.ToString(CultureInfo.InvariantCulture) + " Hz, " + clip.Channels.Count.ToString(CultureInfo.InvariantCulture) +
            " channel(s), " + unsupported.ToString(CultureInfo.InvariantCulture) + " undecoded" +
            (clip.FramesDerived ? ", length derived from the data" : "") + ".";
    }
    // Deterministic JSON: channels keep their file order, values keep full precision, and every
    // channel says whether it is decoded or merely recorded.
    public static string ToJson(Clip clip)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        StringBuilder json = new StringBuilder();
        json.Append("{\"kind\":\"").Append(Escape(clip.Kind)).Append("\",\"source\":\"").Append(Escape(clip.Source ?? ""));
        json.Append("\",\"frames\":").Append(clip.Frames.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"frameRate\":").Append(clip.FrameRate.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"framesDerived\":").Append(clip.FramesDerived ? "true" : "false");
        json.Append(",\"channels\":[");
        for (int i = 0; i < clip.Channels.Count; i++)
        {
            Channel channel = clip.Channels[i];
            if (i > 0) json.Append(",");
            json.Append("{\"target\":\"").Append(Escape(channel.Target ?? "")).Append("\",\"name\":\"").Append(Escape(channel.Name ?? ""));
            json.Append("\",\"unsupported\":").Append(channel.Unsupported ? "true" : "false");
            if (channel.Step != 1 || channel.LastInterp != 0)
            {
                json.Append(",\"step\":").Append(channel.Step.ToString(CultureInfo.InvariantCulture));
                json.Append(",\"lastInterp\":").Append(channel.LastInterp.ToString(CultureInfo.InvariantCulture));
            }
            json.Append(",\"note\":\"").Append(Escape(channel.Note ?? "")).Append("\",\"values\":[");
            for (int v = 0; v < channel.Values.Count; v++)
            {
                if (v > 0) json.Append(",");
                json.Append(channel.Values[v].ToString("0.####", CultureInfo.InvariantCulture));
            }
            json.Append("]}");
        }
        json.Append("]}");
        return json.ToString();
    }
    // Export the clip as JSON next to the user's other exports. Refuses an empty or existing
    // destination and reports the hash of exactly the bytes it wrote.
    public static string WriteJson(Clip clip, string path)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        Check(!String.IsNullOrEmpty(path) && Path.IsPathRooted(path), "Animation export needs a rooted destination.");
        DqixExportRules.RequireNewFile(path, "animation JSON file name");
        string directory = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        byte[] bytes = new UTF8Encoding(false).GetBytes(ToJson(clip) + "\n");
        File.WriteAllBytes(path, bytes);
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string Escape(string text)
    {
        StringBuilder escaped = new StringBuilder();
        foreach (char c in text)
        {
            if (c == '"' || c == '\\') escaped.Append('\\').Append(c);
            else if (c == '\n') escaped.Append("\\n");
            else if (c == '\r') escaped.Append("\\r");
            else if (c < 32) escaped.Append(' ');
            else escaped.Append(c);
        }
        return escaped.ToString();
    }
}
// Real DQIX assets are not loose files. A character, enemy or effect is a NARC package whose
// members are the animation, model and texture blocks the runtime loads, and those packages
// live inside GPC2 archives (data/data/pack_lv5/*.gp2) or sit on their own (data/data/chara/*.chr).
// Individual members can be LZ10-compressed again. This reader opens one such archive in memory,
// names its members where the package carries a name table, decodes per-member LZ10, and tells
// the browsing surface what is inside, so a real model and its texture can be reached from the
// image instead of staying sealed in the pack.
//
// Nothing here writes outside the destination the caller names, and every name is checked before
// it becomes a path: a name with a separator, a drive letter or a ".." segment refuses rather than
// being rewritten, because a rewritten name would silently mislabel the user's asset.
public sealed class DqixArchiveMember
{
    public int Index { get; private set; }
    public int Offset { get; private set; }
    public int Length { get; private set; }
    public string Name { get; private set; }
    public byte[] Data { get; private set; }
    public bool Decoded { get; private set; }
    public string Signature { get; private set; }
    public bool Named { get { return !String.IsNullOrEmpty(Name); } }
    public DqixArchiveMember(int index, int offset, int length, string name, byte[] data, bool decoded, string signature)
    {
        Index = index; Offset = offset; Length = length; Name = name; Data = data; Decoded = decoded; Signature = signature;
    }
}

public sealed class DqixArchiveView
{
    public const int MaxArchiveBytes = 67108864;
    public const int MaxMembers = 8192;
    public string Kind { get; set; }
    public string Source { get; private set; }
    public int Members { get { return members.Count; } }
    public int Models { get; private set; }
    public int Textures { get; private set; }
    public int Animations { get; private set; }
    public int NamedMembers { get; private set; }
    public int UndecodedMembers { get; private set; }
    readonly List<DqixArchiveMember> members = new List<DqixArchiveMember>();

    public List<DqixArchiveMember> MemberList { get { return members; } }

    DqixArchiveView(string kind, string source) { Kind = kind; Source = source; }

    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "NARC name table bounds."); return b[p] | b[p + 1] << 8; }
    static int U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "NARC name table bounds."); return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }

    // NARC carries its names in a BTNF block: a directory table whose entries name files, with
    // bit 0x80 marking a subdirectory and a length-prefixed Shift-JIS name for each entry. The
    // walk is bounded by depth, directory count and block size so a crafted package cannot run
    // it away.
    static Dictionary<int, string> ReadNames(byte[] b, int blockStart, int blockEnd)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        int dirs = U16(b, blockStart + 6);
        Need(dirs > 0 && dirs <= 4096, "NARC name directory count " + dirs + " is out of range.");
        WalkDirectory(b, blockStart, blockEnd, 0, dirs, "", names, new HashSet<int>(), 0);
        return names;
    }
    static void WalkDirectory(byte[] b, int start, int end, int id, int dirs, string prefix,
        Dictionary<int, string> names, HashSet<int> seen, int depth)
    {
        Need(depth <= 64, "NARC name directory depth " + depth + " exceeds 64.");
        Need(id >= 0 && id < dirs, "NARC name directory index " + id + " is outside " + dirs + ".");
        Need(seen.Add(id), "NARC name directory " + id + " is referenced twice.");
        int entry = start + id * 8;
        Need(entry >= start && entry <= end - 8, "NARC name directory " + id + " is outside its block.");
        int position = start + U32(b, entry), file = U16(b, entry + 4);
        Need(position >= start + dirs * 8 && position < end, "NARC name entry " + id + " starts at " + position + ", outside [" + (start + dirs * 8) + ", " + end + ").");
        while (true)
        {
            Need(position < end, "NARC name table ends before its terminator.");
            int tag = b[position++];
            if (tag == 0) return;
            int length = tag & 127;
            Need(length > 0 && position <= end - length, "NARC name at " + position + " claims " + length + " bytes past the block.");
            string name = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b, position, length);
            position += length;
            Need(name.IndexOf('\\') < 0 && name.IndexOf('/') < 0, "NARC member name \"" + name + "\" carries a path separator.");
            string relative = prefix + name;
            if ((tag & 128) != 0)
            {
                Need(position <= end - 2, "NARC subdirectory reference at " + position + " is truncated.");
                WalkDirectory(b, start, end, U16(b, position) - 0xF000, dirs, relative + "/", names, seen, depth + 1);
                position += 2;
            }
            else
            {
                Need(!names.ContainsKey(file), "NARC file id " + file + " is named twice.");
                names.Add(file++, relative);
            }
        }
    }

    // Opens one archive. NARC and GPC1/GPC2 are the two containers the image actually uses for
    // these assets; anything else refuses by signature so the caller can say what it saw.
    public static DqixArchiveView Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 16, "Archive is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxArchiveBytes, "Archive size " + bytes.Length + " exceeds " + MaxArchiveBytes + " bytes.");
        string signature = DqixAssetContainers.Signature(bytes);
        DqixArchiveView view;
        bool alreadyClassified = false;
        // Declared before the branches: this copy is compiled by Windows PowerShell 5.1, whose
        // Add-Type compiler has no inline out declarations (C# 7).
        List<DqixGraphics.PacEntry> pac = null;
        int entries = 0, header = 0;
        byte[] decoded = null;
        if (signature == "NARC")
        {
            view = FromNarc(bytes, source);
        }
        else if (signature == "GPC1" || signature == "GPC2")
        {
            view = FromGpc(bytes, source, signature);
        }
        else if (TryPac(bytes, out pac))
        {
            view = FromPac(bytes, source, pac);
        }
        else if (TryCountOffset(bytes, out entries, out header))
        {
            view = FromCountOffset(bytes, source, entries, header);
        }
        else if (TryPrefixed(bytes, out decoded))
        {
            // A 4-byte compression header in front of a GPC1/GPC2/NARC stream, measured on the two
            // effect .gp1 files. The decoded bytes are the container; the prefix is not a member.
            view = Read(decoded, source + " > decoded");
            view.Kind = "prefixed-" + view.Kind;
            alreadyClassified = true;
        }
        else
        {
            throw new InvalidDataException("Signature \"" + signature + "\" is not a NARC, GPC1/GPC2, count+offset or prefixed GPC1 archive.");
        }
        if (!alreadyClassified) view.Classify();
        return view;
    }

    // The Level-5 PAC record (80-byte header, CP932 name, 16-byte padded payload) is read by the
    // same rule the texture path uses. The .dat spell and battleaction files use this shape too, so
    // a .dat that is a PAC container opens here instead of being refused by its extension.
    static bool TryPac(byte[] b, out List<DqixGraphics.PacEntry> entries)
    {
        entries = null;
        if (b == null || b.Length < 160 || b.Length > MaxArchiveBytes) return false;
        try { entries = DqixGraphics.ReadPac(b); }
        catch (Exception) { entries = null; return false; }
        return entries.Count > 0;
    }

    static DqixArchiveView FromPac(byte[] b, string source, List<DqixGraphics.PacEntry> entries)
    {
        DqixArchiveView view = new DqixArchiveView("PAC", source);
        foreach (DqixGraphics.PacEntry entry in entries)
        {
            Need(entry.Data != null, "PAC member " + entry.Index + " has no data.");
            // A PAC member's own compression is decoded by Build, exactly as for a NARC member.
            view.members.Add(view.Build(entry.Index, entry.DataOffset, entry.Data.Length, entry.Name, entry.Data));
        }
        return view;
    }

    static DqixArchiveView FromNarc(byte[] bytes, string source)
    {
        DqixArchiveView view = new DqixArchiveView("NARC", source);
        List<DqixAssetContainers.Member> raw = DqixAssetContainers.ReadNarc(bytes);
        Need(raw.Count <= MaxMembers, "NARC member count " + raw.Count + " exceeds " + MaxMembers + ".");
        Dictionary<int, string> names = new Dictionary<int, string>();
        int cursor = U16(bytes, 12), blocks = U16(bytes, 14);
        for (int i = 0; i < blocks; i++)
        {
            Need(cursor <= bytes.Length - 8, "NARC block " + i + " at " + cursor + " is truncated.");
            int size = U32(bytes, cursor + 4);
            Need(size >= 8 && size <= bytes.Length - cursor, "NARC block " + i + " at " + cursor + " claims " + size + " bytes.");
            if (Encoding.ASCII.GetString(bytes, cursor, 4) == "BTNF")
            {
                int start = cursor + 8;
                Need(size >= 16, "NARC name block at " + cursor + " is " + size + " bytes, shorter than its header.");
                // A four-byte subtable offset marks an intentionally nameless NARC; keep the
                // members numbered rather than inventing names for them.
                if (U32(bytes, start) != 4) names = ReadNames(bytes, start, cursor + size);
            }
            cursor += size;
        }
        foreach (DqixAssetContainers.Member member in raw)
        {
            string name;
            if (!names.TryGetValue(member.Index, out name)) name = null;
            view.members.Add(view.Build(member.Index, member.Offset, member.Length, name, member.Data));
        }
        return view;
    }

    static DqixArchiveView FromGpc(byte[] bytes, string source, string signature)
    {
        DqixArchiveView view = new DqixArchiveView(signature, source);
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
        Need(archive.Members.Count <= MaxMembers, "GPC member count " + archive.Members.Count + " exceeds " + MaxMembers + ".");
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            Need(member.Data != null, "GPC member " + member.Index + " (\"" + member.Name + "\") decoded to nothing.");
            view.members.Add(view.Build(member.Index, member.Offset, member.Data.Length, member.Name, member.Data));
        }
        return view;
    }

    // A nameless container used by the five tdata_*.pac files: a 4-byte entry count, then that
    // many ascending 4-byte offsets that start at 4 + 4 x count. Every offset is inside the file.
    // This is a container, not a PAC: it has no name field and no 80-byte record.
    static bool TryCountOffset(byte[] b, out int entries, out int header)
    {
        entries = 0; header = 0;
        if (b == null || b.Length < 8) return false;
        long count = (uint)U32(b, 0);
        if (count < 1 || count > 4096) return false;
        header = 4 + (int)count * 4;
        if (header > b.Length) return false;
        int previous = header;
        for (int i = 0; i < count; i++)
        {
            int value = U32(b, 4 + i * 4);
            if (value < header || value > b.Length || value < previous) return false;
            previous = value;
        }
        entries = (int)count;
        return true;
    }

    static DqixArchiveView FromCountOffset(byte[] b, string source, int entries, int header)
    {
        DqixArchiveView view = new DqixArchiveView("count+offset", source);
        for (int i = 0; i < entries; i++)
        {
            int start = U32(b, 4 + i * 4);
            int end = i + 1 < entries ? U32(b, 4 + (i + 1) * 4) : b.Length;
            Need(end >= start && end <= b.Length, "Count+offset entry " + i + " has an invalid range.");
            byte[] data = new byte[end - start];
            Buffer.BlockCopy(b, start, data, 0, data.Length);
            view.members.Add(view.Build(i, start, data.Length, null, data));
        }
        return view;
    }

    // The measured 4-byte-prefix form: method in the low 3 bits, decoded length above, then a Level-5
    // compression stream whose decoded bytes start with GPC1, GPC2 or NARC.
    static bool TryPrefixed(byte[] b, out byte[] decoded)
    {
        decoded = null;
        if (b == null || b.Length < 8) return false;
        uint prefix = (uint)U32(b, 0);
        int method = (int)(prefix & 7);
        long length = prefix >> 3;
        if (method < 1 || method > 4 || length < 4 || length > MaxArchiveBytes) return false;
        try { decoded = DqixGpcVerifier.Decode(b).Data; }
        catch (InvalidDataException) { decoded = null; return false; }
        if (decoded == null || decoded.Length != length) { decoded = null; return false; }
        string inner = DqixAssetContainers.Signature(decoded);
        if (inner != "GPC1" && inner != "GPC2" && inner != "NARC") { decoded = null; return false; }
        return true;
    }

    DqixArchiveMember Build(int index, int offset, int length, string name, byte[] data)
    {
        Need(data != null && data.Length == length, "Member " + index + " length " + length + " does not match its data.");
        bool decoded = false;
        if (data.Length >= 4 && data[0] == 0x10)
        {
            // A compressed member that fails to decode is kept raw and counted, not hidden: the
            // summary says how many were not decoded, so nothing reads as a silent success.
            try { data = DqixAssetContainers.DecodeLz10(data); decoded = true; }
            catch (InvalidDataException) { UndecodedMembers++; }
        }
        string signature = data.Length >= 4 ? DqixAssetContainers.Signature(data) : String.Empty;
        return new DqixArchiveMember(index, offset, length, name, data, decoded, signature);
    }

    void Classify()
    {
        foreach (DqixArchiveMember member in members)
        {
            if (member.Named) NamedMembers++;
            if (member.Signature == "BMD0") Models++;
            else if (member.Signature == "BTX0") Textures++;
            else if (member.Signature == "BCA0" || member.Signature == "BTA0" || member.Signature == "BTP0" || member.Signature == "BMA0") Animations++;
        }
    }

    // The one-line description the panel shows. It names the container, the member count and what
    // classifiable payloads it holds, then the first model with its absolute offset, which is what
    // makes a failure reportable against the image.
    public string Describe()
    {
        string text = Kind + " archive: " + members.Count + " member(s), " + NamedMembers + " named"
            + ", " + Models + " model(s), " + Textures + " texture(s), " + Animations + " animation(s)";
        if (UndecodedMembers > 0) text += ", " + UndecodedMembers + " undecoded";
        foreach (DqixArchiveMember member in members)
        {
            if (member.Signature == "BMD0")
            {
                text += ". First model \"" + (member.Named ? member.Name : "#" + member.Index) + "\" at " + member.Offset
                    + " (0x" + member.Offset.ToString("X") + "), " + member.Length + " bytes";
                break;
            }
        }
        return text + ".";
    }

    // Writes the decoded members under the destination the caller chose, preserving the package's
    // own names. Returns the number written. A name that would leave the destination, collide with
    // another member or name a Windows device refuses the whole extraction rather than producing a
    // half-labelled tree.
    public int Extract(string destination)
    {
        Need(!String.IsNullOrEmpty(destination), "An extraction destination is required.");
        string root = Path.GetFullPath(destination);
        Directory.CreateDirectory(root);
        string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int written = 0;
        foreach (DqixArchiveMember member in members)
        {
            string name = member.Named ? member.Name : member.Index.ToString("D4") + ".bin";
            CheckName(name);
            string path = Path.GetFullPath(Path.Combine(root, name));
            Need(path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase), "Member \"" + name + "\" resolves outside the destination.");
            Need(used.Add(path), "Two members both resolve to \"" + name + "\".");
            Need(member.Data != null, "Member \"" + name + "\" has no data.");
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(member.Data, 0, member.Data.Length);
            written++;
        }
        return written;
    }

    static void CheckName(string name)
    {
        Need(!String.IsNullOrEmpty(name), "A member name is empty.");
        Need(name.IndexOf('\\') < 0 && name.IndexOf('/') < 0 && name.IndexOf(':') < 0, "Member name \"" + name + "\" carries a path separator or drive.");
        Need(name != "." && name != "..", "Member name \"" + name + "\" is a relative path.");
        Need(name.TrimEnd(' ', '.') == name, "Member name \"" + name + "\" ends in a space or dot.");
        string stem = name.Split('.')[0].ToUpperInvariant();
        Need(stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL", "Member name \"" + name + "\" is a reserved device name.");
    }
}

// Application-side adapter that puts the archive reader on the browsing surface, so the All Files
// panel can report what a selected pack holds and write its members without depending on this file.
public static class DqixArchiveActions
{
    public static string Summary(string path)
    {
        if (String.IsNullOrEmpty(path)) return null;
        FileInfo info = new FileInfo(path);
        if (!info.Exists) return null;
        if (info.Length > DqixArchiveView.MaxArchiveBytes) return null;
        if (info.Length == 0) return "0 byte(s) - empty file; there is nothing to describe or export.";
        byte[] bytes = new byte[info.Length];
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            int read = 0;
            while (read < bytes.Length)
            {
                int step = stream.Read(bytes, read, bytes.Length - read);
                if (step <= 0) throw new InvalidDataException("Archive read stopped at " + read + " of " + bytes.Length + " bytes.");
                read += step;
            }
        }
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature == "NARC" || signature == "GPC1" || signature == "GPC2")
        {
            try { return DqixArchiveView.Read(bytes, path).Describe(); }
            catch (InvalidDataException error) { return "archive refused: " + error.Message; }
        }
        // The All Files panel asks this one question for whatever is selected, so the loose-file
        // formats the tool understands answer here rather than leaving the row blank.
        if (signature == "MODS")
        {
            try { return DqixModsMovie.Read(bytes, path).Describe(); }
            catch (InvalidDataException error) { return "movie refused: " + error.Message; }
        }
        if (DqixTextTable.Looks(bytes))
        {
            try { return DqixTextTable.Read(bytes, path).Describe(); }
            catch (InvalidDataException error) { return "text refused: " + error.Message; }
        }
        // Nothing else is interpreted, but a row still has to say something true about the file:
        // its size, its four signature bytes, and that the bytes themselves are exportable.
        if (bytes.Length < 4) return bytes.Length + " byte(s) - too short to identify a container; the original bytes export unchanged.";
        string stamp = Encoding.ASCII.GetString(bytes, 0, 4);
        bool printable = stamp.Length == 4;
        // "????" is what the signature helper prints for bytes it cannot show; report those as hex.
        if (stamp.IndexOf('?') >= 0) printable = false;
        foreach (char c in stamp) if (c < 33 || c > 126) { printable = false; break; }
        string signatureText = printable ? "\"" + stamp + "\"" : "0x" + BitConverter.ToString(bytes, 0, 4).Replace("-", String.Empty).ToUpperInvariant();
        return info.Length + " byte(s), signature " + signatureText + " - no interpreter for this container; the original bytes export unchanged.";
    }
    // Original-form export for a single file whose family has no reader: bytes unchanged, name
    // validated, and an existing destination file is never overwritten.
    public static string ExportRaw(string path, string destination, byte[] bytes)
    {
        string name = Path.GetFileName(path);
        Need(!String.IsNullOrEmpty(name), "File \"" + path + "\" has no name to export under.");
        DqixExportRules.Name(name, "export file name");
        string directory = Path.GetFullPath(destination);
        // The file rule runs first, so a junction at the destination is refused before any folder is
        // created through it. The folder is then made for the file that passed.
        string target = DqixExportRules.RequireNewFile(Path.Combine(directory, name), "export file name");
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        using (FileStream stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            stream.Write(bytes, 0, bytes.Length);
        return "Wrote " + bytes.Length + " byte(s) of " + name + " unchanged to \"" + directory + "\" (no converter for this family).";
    }

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static string Export(string path, string destination)
    {
        if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(destination)) throw new ArgumentException("An archive path and destination are required.");
        byte[] bytes = File.ReadAllBytes(path);
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature != "NARC" && signature != "GPC1" && signature != "GPC2")
        {
            // Same entry point, different family: a movie or a text table exports through its own
            // reader so the panel does not need a second button for loose files.
            if (signature == "MODS") return DqixModsActions.Export(path, destination);
            if (DqixTextTable.Looks(bytes)) return DqixTextActions.Export(path, destination);
            // A family with no converter is still exportable in its original form, which is what
            // V1.0 promises for unknown formats: the bytes go out untouched, under their own name.
            return ExportRaw(path, destination, bytes);
        }
        DqixArchiveView view = DqixArchiveView.Read(bytes, path);
        int written = view.Extract(destination);
        return view.Describe() + " Wrote " + written + " member(s) to " + Path.GetFileName(destination.TrimEnd(Path.DirectorySeparatorChar)) + ".";
    }
}
// Native NSBMD (BMD0) model reading: dictionaries, nodes, shapes, GXFIFO primitive streams,
// materials with their texture/palette pairing, and the embedded or sibling NSBTX (BTX0) texels.
//
// Layout follows GBATEK's 3D-file pages, scurest/apicula's readers and the DSHack wiki, as
// recorded in docs/workbench/nitro-model-format-notes.md. The parts the literature disagrees on
// are handled the way retail files require and every refusal names the offset it refused, so a
// real file that contradicts this reader is reportable against the image instead of a bare guess.
//
// What this deliberately does not do: emulate the GPU. Values are decoded into plain vertex
// data so a model can be exported (OBJ + MTL + PNG) and rendered by someone else; polygon modes,
// fog and the hardware's culling rules are recorded as material fields, not applied.
public sealed class DqixNsbmdShape
{
    public int Index;
    public string Name;
    public int MaterialIndex = -1;
    public readonly List<float[]> Positions = new List<float[]>();
    public readonly List<float[]> Normals = new List<float[]>();
    public readonly List<float[]> Texcoords = new List<float[]>();
    // Parallel to Texcoords: the decoder initializes absent coordinates to (0,0) for geometry
    // consumers, but an evidence/overlay consumer must distinguish those defaults from a native 0x22 UV command.
    public readonly List<bool> TexcoordPresent = new List<bool>();
    public readonly List<float[]> Colors = new List<float[]>();
    public readonly List<int> Triangles = new List<int>();
    public int PrimitiveCount;
    // GPU MTX_RESTORE/MTX_SCALE inside a shape can switch a primitive to another render
    // matrix-stack slot. The slot expression is snapshotted by the render script draw, and the
    // per-vertex scales are applied after the slot matrix to match the preview geometry.
    public readonly HashSet<int> RestoreSlots = new HashSet<int>();
    public readonly Dictionary<int, DqixSkinExpression> Restored = new Dictionary<int, DqixSkinExpression>();
    public readonly List<int> VertexSlots = new List<int>();
    public readonly List<float[]> VertexScales = new List<float[]>();
}

// The render script's matrix algebra, kept as an expression so the pose can rebuild it from the
// clip: a bone's world matrix, that matrix scaled by the script's up/down scale, or a weighted
// blend of terms with inverse bind matrices (the NODEMIX case). Blends nest in real files.
public abstract class DqixSkinExpression
{
    public abstract double[] Evaluate(DqixNsbmdModel model, double[][] world);
    public abstract void CollectBinds(List<int> into);
    public abstract int Influences { get; }
    public abstract void Describe(StringBuilder text);
}

public sealed class DqixSkinBone : DqixSkinExpression
{
    public int Bone;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        if (Bone < 0 || Bone >= world.Length) return null;
        return world[Bone];
    }
    public override void CollectBinds(List<int> into) { }
    public override int Influences { get { return 1; } }
    public override void Describe(StringBuilder text) { text.Append("bone ").Append(Bone); }
}

public sealed class DqixSkinScaled : DqixSkinExpression
{
    public DqixSkinExpression Inner;
    public float Scale = 1;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        double[] inner = Inner == null ? null : Inner.Evaluate(model, world);
        if (inner == null || Scale <= 0) return null;
        double[] scaled = new double[12];
        for (int k = 0; k < 12; k++) scaled[k] = inner[k] * Scale;
        return scaled;
    }
    public override void CollectBinds(List<int> into) { if (Inner != null) Inner.CollectBinds(into); }
    public override int Influences { get { return Inner == null ? 0 : Inner.Influences; } }
    public override void Describe(StringBuilder text)
    {
        text.Append('(');
        if (Inner != null) Inner.Describe(text); else text.Append("none");
        text.Append(" x").Append(Scale.ToString("0.###", CultureInfo.InvariantCulture)).Append(')');
    }
}

public sealed class DqixSkinBlend : DqixSkinExpression
{
    public DqixSkinExpression[] Terms;
    public int[] Binds;
    public float[] Weights;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        double[] result = new double[12];
        double total = 0;
        for (int i = 0; i < Terms.Length; i++)
        {
            double[] left = Terms[i] == null ? null : Terms[i].Evaluate(model, world);
            int bind = Binds[i];
            if (left == null || bind < 0 || bind >= model.InverseBinds.Count) return null;
            float[] inverse = model.InverseBinds[bind];
            if (inverse == null) return null;
            double[] term = DqixNsbmdSkin.Multiply(left, inverse);
            if (term == null) return null;
            for (int k = 0; k < 12; k++) result[k] += term[k] * Weights[i];
            total += Weights[i];
        }
        if (total <= 0) return null;
        if (Math.Abs(total - 1) > 1e-6) for (int k = 0; k < 12; k++) result[k] /= total;
        return result;
    }
    public override void CollectBinds(List<int> into) { for (int i = 0; i < Binds.Length; i++) into.Add(Binds[i]); for (int i = 0; i < Terms.Length; i++) if (Terms[i] != null) Terms[i].CollectBinds(into); }
    public override int Influences { get { return Terms.Length; } }
    public override void Describe(StringBuilder text)
    {
        text.Append("blend of ").Append(Terms.Length);
        for (int i = 0; i < Terms.Length; i++)
        {
            text.Append(" [");
            if (Terms[i] != null) Terms[i].Describe(text);
            text.Append("/inv ").Append(Binds[i]).Append('=')
                .Append(Weights[i].ToString("0.###", CultureInfo.InvariantCulture)).Append(']');
        }
    }
}

// One mesh draw's bone binding as the render script computed it.
public sealed class DqixNsbmdSkin
{
    public int MeshIndex;
    public DqixSkinExpression Expression;
    public bool Mixed { get { return Expression is DqixSkinBlend; } }
    public int Influences { get { return Expression == null ? 0 : Expression.Influences; } }
    public DqixNsbmdSkin Copy()
    {
        DqixNsbmdSkin copy = new DqixNsbmdSkin();
        copy.MeshIndex = MeshIndex; copy.Expression = Expression;
        return copy;
    }
    public string Describe()
    {
        if (Expression == null) return "unbound";
        StringBuilder text = new StringBuilder();
        Expression.Describe(text);
        return text.ToString();
    }
    public void CollectBinds(List<int> into) { if (Expression != null) Expression.CollectBinds(into); }
    // A 3x4 world matrix times a 3x4 inverse bind matrix; both use a row-major 3x3 followed by a
    // translation, while the stored inverse bind is column-major, hence the [c * 3 + k] indexing.
    public static double[] Multiply(double[] left, float[] inverse)
    {
        double[] result = new double[12];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                double sum = 0;
                for (int k = 0; k < 3; k++) sum += left[r * 3 + k] * inverse[c * 3 + k];
                result[r * 3 + c] = sum;
            }
            double offset = left[9 + r];
            for (int k = 0; k < 3; k++) offset += left[r * 3 + k] * inverse[9 + k];
            result[9 + r] = offset;
        }
        return result;
    }
}

public sealed class DqixNsbmdMaterial
{
    public int Index;
    public string Name;
    public string TextureName;
    public string PaletteName;
    public uint DiffuseAmbient, SpecularEmission, PolygonAttr;
    public uint TextureParameters, TextureMask;
    // Palette base in the material record; it shifts the palette the texture indexes.
    public int PaletteBase;
    public int TextureIndex = -1;
}

public sealed class DqixNsbmdNode
{
    public int Index;
    public string Name;
    public int Parent = -1;
    public int Flags;
    public float[] Translation = new float[] { 0, 0, 0 };
    public float[] Scale = new float[] { 1, 1, 1 };
    public float[] Rotation = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
}

public sealed class DqixNsbmdTexture
{
    public int Index;
    public int BindingCandidateCount;
    public string Name;
    public int Format, Width, Height;
    public int DataOffset;
    public byte[] Rgba;
    // The palette the material asked for (PLTT_BASE) and how many the file offers. A texture with
    // several palettes is one image reused with different colours, so both are kept.
    public int PaletteIndex, PaletteCount;
    // Raw TEXIMAGE_PARAMS and original TEX0 dimensions of the dictionary entry, so a bank texture
    // resolved for the preview runs the same native transform rule as a canonical texture.
    public uint Parameters;
    public int OriginalWidth, OriginalHeight;
    // Provenance of the texels: the container that supplied this image, empty when the model's
    // own TEX0 carried it. Kept on the texture so a report can name the bank per name.
    public string Bank;
    public string ChosenBankIdentity;
    // The rule that chose those texels: "model TEX0", "sibling bank <file>", "area chain <BANK>"
    // or "unique-name fallback". The last one is a name search, not a proved binding, and the app
    // shows it as such.
    public string Provenance;
}

// One SBC shape draw in render-script order. MaterialIndex is the material bound by the last MAT
// command; NodeIndex and Visible come from the NODE command (0x02) that set the current node.
public sealed class DqixNsbmdDraw
{
    public int Ordinal, ShapeIndex, MaterialIndex = -1, NodeIndex = -1;
    public bool Visible = true;
}

public sealed class DqixNsbmdModel
{
    public string Source;
    public int Version;
    public string ModelName;
    public int VertexCount, PolygonCount, TriangleCount, QuadCount;
    public readonly List<DqixNsbmdNode> Nodes = new List<DqixNsbmdNode>();
    public readonly List<DqixNsbmdShape> Shapes = new List<DqixNsbmdShape>();
    public readonly List<DqixNsbmdDraw> RenderDraws = new List<DqixNsbmdDraw>();
    public readonly List<DqixNsbmdMaterial> Materials = new List<DqixNsbmdMaterial>();
    public readonly List<DqixNsbmdTexture> Textures = new List<DqixNsbmdTexture>();
    public readonly List<int[]> Palettes = new List<int[]>();
    // Palette names in the same order as Palettes: a material names the palette it wants, which is
    // how one set of texels carries several colour variants.
    public readonly List<string> PaletteNames = new List<string>();
    public int TexelBlock;
    // Materials that named a non-zero PLTT_BASE (a palette bind) and materials whose palette
    // disagreed with an earlier one for the same texture (first wins, counted, never guessed).
    public int PaletteBound, PaletteConflict;
    public bool HasEmbeddedTextures;
    // Set when the texels came from a sibling NSBTX instead of this file's own TEX0.
    public string SiblingTexture;
    // Skinning: one entry per mesh draw that the render script binds to bones, the inverse bind
    // matrices those draws reference, and how many influences the widest blend has.
    public readonly List<DqixNsbmdSkin> Skins = new List<DqixNsbmdSkin>();
    public readonly List<float[]> InverseBinds = new List<float[]>();
    public int InverseBindOffset, MaxInfluences;
    // Declared bounding box (x/y/z minimum and size, already multiplied by the model scale). A posed
    // mesh should land inside it; it is also what the preview camera frames.
    public readonly float[] Bounds = new float[6];
    public float UpScale = 1;
    public int MixedSkinCount, SingleSkinCount, UnskinnedShapeCount, SkinUnsupported, UnsupportedRenderCommands;
    // First reason a render script could not be resolved; diagnostic only, never used to guess.
    public string SkinFailure;
    public bool FullySkinned { get { return Shapes.Count > 0 && UnskinnedShapeCount == 0 && SkinUnsupported == 0; } }

    public string Describe()
    {
        string text = "BMD0: model \"" + ModelName + "\", " + Nodes.Count + " node(s), " + Shapes.Count + " shape(s)";
        int triangles = 0;
        foreach (DqixNsbmdShape shape in Shapes) triangles += shape.Triangles.Count / 3;
        text += ", " + triangles + " triangle(s), " + Materials.Count + " material(s), " + Textures.Count + " texture(s)";
        if (Textures.Count == 0) text += " (no texture section; bind a sibling NSBTX)";
        else if (!String.IsNullOrEmpty(SiblingTexture)) text += " (texels from sibling " + SiblingTexture + ")";
        if (Palettes.Count > 1) text += ", " + Palettes.Count + " palette(s)";
        if (PaletteBound > 0) text += ", " + PaletteBound + " material palette bind(s)";
        if (Skins.Count > 0 || SkinUnsupported > 0 || UnsupportedRenderCommands > 0)
        {
            text += "; " + Skins.Count + " mesh skin(s), " + MixedSkinCount + " mixed";
            if (MaxInfluences > 1) text += " up to " + MaxInfluences + " influence(s)";
            if (UnskinnedShapeCount > 0) text += ", " + UnskinnedShapeCount + " shape(s) without a draw";
            if (SkinUnsupported > 0) text += ", " + SkinUnsupported + " skin(s) the script could not resolve";
        }
        return text + ".";
    }

    public DqixNsbmdTexture FindTexture(string name)
    {
        if (String.IsNullOrEmpty(name)) return null;
        foreach (DqixNsbmdTexture texture in Textures) if (String.Equals(texture.Name, name, StringComparison.OrdinalIgnoreCase)) return texture;
        return null;
    }
}

// A standalone NSBTX (BTX0): the same TEX0 block a BMD0 can embed, in its own container. Map
// archives keep geometry and texels apart, so a model there has no texels of its own until the
// sibling file is read. The layout read here is the one the retail files show: magic, byte-order
// marker, version, file size, header size at 0x0C, section count at 0x0E, section offsets at 0x10.
public sealed class DqixNsbtx
{
    public const int MaxBytes = 16777216;
    public string Source;
    public int Version, Size, TexOffset, SectionCount;

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static DqixNsbtx Read(byte[] bytes, string source)
    {
        // 734 texture banks sit inside an LZ10 wrapper. Unpack first, then read the BTX0 with the same
        // code a plain file uses; a wrapper that will not unpack keeps a named refusal.
        if (bytes != null && bytes.Length > 0 && bytes[0] == 0x10)
        {
            try { bytes = DqixLzDecompressor.Decompress(bytes); }
            catch (InvalidDataException error) { throw new InvalidDataException("Packed texture bank could not be unpacked: " + error.Message + " (" + source + ")."); }
        }
        Need(bytes != null && bytes.Length >= 0x14, "NSBTX is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "NSBTX size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        string stamp = Encoding.ASCII.GetString(bytes, 0, 4);
        Need(stamp == "BTX0", "Signature \"" + stamp + "\" is not BTX0.");
        int order = bytes[4] | bytes[5] << 8;
        Need(order == 0xFEFF, "NSBTX byte-order marker is " + order.ToString("X4") + ", expected FEFF.");
        DqixNsbtx texture = new DqixNsbtx();
        texture.Source = source;
        texture.Version = (bytes[6] | bytes[7] << 8);
        texture.Size = bytes[8] | bytes[9] << 8 | bytes[10] << 16 | bytes[11] << 24;
        Need(texture.Size >= 0x14 && texture.Size <= bytes.Length, "NSBTX declares " + texture.Size + " bytes inside a " + bytes.Length + "-byte file.");
        texture.SectionCount = bytes[0x0E] | bytes[0x0F] << 8;
        Need(texture.SectionCount > 0 && texture.SectionCount <= 16, "NSBTX declares " + texture.SectionCount + " sections.");
        texture.TexOffset = -1;
        for (int i = 0; i < texture.SectionCount; i++)
        {
            int at = 0x10 + i * 4;
            Need(at + 4 <= bytes.Length, "NSBTX section offset " + i + " is outside the file.");
            int offset = bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24;
            Need(offset >= 0 && offset <= bytes.Length - 8, "NSBTX section " + i + " at " + offset + " is outside the file.");
            if (Encoding.ASCII.GetString(bytes, offset, 4) == "TEX0" && texture.TexOffset < 0) texture.TexOffset = offset;
        }
        Need(texture.TexOffset >= 0, "NSBTX declares no TEX0 section.");
        return texture;
    }

    // Attaching appends this container's textures to the model and decodes them with the palettes
    // its own materials name, so the palette rule is the same one a BMD0's TEX0 uses.
    // Merge path: decode the sibling against the model's own materials, then take only the
    // textures the model does not already have. Existing texels keep their decoded RGBA, so a
    // palette index that referred to the model's own palettes is never re-read under a new list.
    public static int AttachMissing(byte[] bytes, DqixNsbmdModel model, string source)
    {
        Need(model != null, "A model is required to attach textures to.");
        DqixNsbtx texture = Read(bytes, source);
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        carrier.Materials.AddRange(model.Materials);
        DqixNsbmd.ReadTex0(bytes, texture.TexOffset, carrier, source);
        int added = 0;
        foreach (DqixNsbmdTexture candidate in carrier.Textures)
        {
            if (model.FindTexture(candidate.Name) != null) continue;
            candidate.Bank = source;
            if (String.IsNullOrEmpty(candidate.Provenance)) candidate.Provenance = "sibling bank " + Path.GetFileName(source == null ? "" : source);
            model.Textures.Add(candidate);
            added++;
        }
        foreach (int[] palette in carrier.Palettes) model.Palettes.Add(palette);
        foreach (string name in carrier.PaletteNames) model.PaletteNames.Add(name);
        return added;
    }

    // The name rule, exactly: attach only the textures the caller names, and only when the bank
    // carries that exact name and its texels decode. A bank can carry hundreds of other textures;
    // taking them all lets a material resolve against a name no rule chose, which is a guess.
    public static int AttachNames(byte[] bytes, DqixNsbmdModel model, string source, List<string> names)
    {
        return AttachNames(bytes, model, source, names, null, 0);
    }

    // provenance names the rule that chose this bank, so a report can tell a proved area-chain
    // binding from the unique-name fallback. stamp identifies the bank's bytes; 0 reads it from the
    // file when the source is a path.
    public static int AttachNames(byte[] bytes, DqixNsbmdModel model, string source, List<string> names, string provenance, long stamp)
    {
        Need(model != null, "A model is required to attach textures to.");
        Need(names != null && names.Count > 0, "At least one texture name is required.");
        long identity = stamp != 0 ? stamp : DqixNsbtxBankCache.StampOf(source);
        if (identity == 0) identity = bytes == null ? 0 : bytes.Length;
        DqixNsbtxBankCache.Parsed parsed = DqixNsbtxBankCache.ParsedFor(bytes, source, identity);
        // The palette a name is decoded with comes from this model's own material names, so the decoded
        // texels are keyed by that palette and two models with different palettes never share them.
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        carrier.Materials.AddRange(model.Materials);
        carrier.Palettes.AddRange(parsed.Palettes);
        carrier.PaletteNames.AddRange(parsed.PaletteNames);
        string label = String.IsNullOrEmpty(provenance) ? "bank " + Path.GetFileNameWithoutExtension(source == null ? "" : source) : provenance;
        int added = 0;
        foreach (string name in names)
        {
            DqixNsbmdTexture template = parsed.Find(name);
            if (template == null) continue;
            if (model.FindTexture(name) != null) continue;
            int paletteIndex = DqixNsbmd.PaletteFor(carrier, template);
            byte[] rgba = DqixNsbtxBankCache.Decode(parsed, template, paletteIndex);
            if (rgba == null) continue;
            model.Textures.Add(DqixNsbtxBankCache.Copy(template, rgba, paletteIndex, parsed.Palettes.Count, source, label));
            added++;
        }
        if (added == 0) return 0;
        foreach (int[] palette in parsed.Palettes) model.Palettes.Add(palette);
        foreach (string paletteName in parsed.PaletteNames) model.PaletteNames.Add(paletteName);
        return added;
    }

    public static int Attach(byte[] bytes, DqixNsbmdModel model, string source)
    {
        Need(model != null, "A model is required to attach textures to.");
        DqixNsbtx texture = Read(bytes, source);
        int before = model.Textures.Count;
        DqixNsbmd.ReadTex0(bytes, texture.TexOffset, model, source);
        for (int i = before; i < model.Textures.Count; i++)
        {
            model.Textures[i].Bank = source;
            if (String.IsNullOrEmpty(model.Textures[i].Provenance)) model.Textures[i].Provenance = "sibling bank " + Path.GetFileName(source == null ? "" : source);
        }
        return model.Textures.Count - before;
    }
}

/// Decoded texture tables, bounded and keyed by content identity. A census asks the same bank for the
// same names thousands of times, and every request used to unpack, parse and decode the whole bank
// again. The cache keeps a parsed bank (names, sizes, palettes, texels undecoded) and each texture
// decoded under the palette its model names, so a repeated (bank, name, palette) costs a copy and not
// a decode. Both tables are bounded, stamped by the bank's length and write time, and held under one
// lock so a preview can read while a census runs.
public static class DqixNsbtxBankCache
{
    public const int MaxParsed = 16;
    public const int MaxDecoded = 4096;
    public const long MaxDecodedBytes = 192L * 1024 * 1024;
    public const int MaxFiles = 64;
    public const long MaxFileBytes = 128L * 1024 * 1024;
    static readonly object Gate = new object();
    static readonly Dictionary<string, Parsed> parsedBanks = new Dictionary<string, Parsed>(StringComparer.Ordinal);
    static readonly LinkedList<string> parsedOrder = new LinkedList<string>();
    static readonly Dictionary<string, byte[]> decoded = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    static readonly LinkedList<string> decodedOrder = new LinkedList<string>();
    static readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    static readonly Dictionary<string, long> fileStamps = new Dictionary<string, long>(StringComparer.Ordinal);
    static readonly LinkedList<string> fileOrder = new LinkedList<string>();
    static long decodedBytes, fileBytes;
    public static int Hits, Misses, Evictions, FileHits, FileMisses, FileEvictions;
    // A measurement switch, so the cost of the cache can be compared with the plain decode on the same
    // tree. It never changes the result, only whether the entry is kept.
    public static readonly bool Disabled = Environment.GetEnvironmentVariable("DQIX_NO_BANK_CACHE") == "1";

    // One bank parsed but not decoded: the TEX0 dictionary of the bank, its palettes, and the bytes the
    // texels point into.
    public sealed class Parsed
    {
        public string Key, Source;
        public byte[] Bytes;
        public readonly List<DqixNsbmdTexture> Textures = new List<DqixNsbmdTexture>();
        public readonly List<int[]> Palettes = new List<int[]>();
        public readonly List<string> PaletteNames = new List<string>();
        public DqixNsbmdTexture Find(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            foreach (DqixNsbmdTexture texture in Textures)
                if (String.Equals(texture.Name, name, StringComparison.OrdinalIgnoreCase)) return texture;
            return null;
        }
    }

    // The identity of a bank file: length and write time. A path that does not exist (an area member) has
    // no stamp of its own, so its caller passes the archive's stamp instead.
    public static long StampOf(string path)
    {
        if (String.IsNullOrEmpty(path)) return 0;
        try
        {
            FileInfo info = new FileInfo(path);
            return info.Exists ? info.Length ^ info.LastWriteTimeUtc.Ticks : 0;
        }
        catch (IOException) { return 0; }
    }

    static byte[] Unwrap(byte[] bytes)
    {
        if (bytes != null && bytes.Length > 0 && bytes[0] == 0x10)
        {
            try { return DqixAssetContainers.DecodeLz10(bytes); }
            catch (InvalidDataException) { return null; }
        }
        return bytes;
    }

    public static Parsed ParsedFor(byte[] bytes, string source, long stamp)
    {
        string key = (source == null ? "" : source) + "|" + stamp.ToString(CultureInfo.InvariantCulture);
        lock (Gate)
        {
            Parsed cached;
            if (parsedBanks.TryGetValue(key, out cached))
            {
                parsedOrder.Remove(key); parsedOrder.AddLast(key);
                return cached;
            }
        }
        byte[] content = Unwrap(bytes);
        if (content == null) throw new InvalidDataException("Packed bank " + source + " could not be unpacked.");
        DqixNsbtx texture = DqixNsbtx.Read(content, source);
        DqixNsbmdModel carrier = new DqixNsbmdModel();
        DqixNsbmd.ReadTex0(content, texture.TexOffset, carrier, source, false);
        Parsed parsed = new Parsed { Key = key, Source = source, Bytes = content };
        parsed.Textures.AddRange(carrier.Textures);
        parsed.Palettes.AddRange(carrier.Palettes);
        parsed.PaletteNames.AddRange(carrier.PaletteNames);
        if (!Disabled)
        {
            lock (Gate)
            {
                if (!parsedBanks.ContainsKey(key)) parsedOrder.AddLast(key);
                parsedBanks[key] = parsed;
                while (parsedOrder.Count > MaxParsed)
                {
                    string oldest = parsedOrder.First.Value;
                    parsedOrder.RemoveFirst();
                    parsedBanks.Remove(oldest);
                }
            }
        }
        return parsed;
    }

    // The texels of one name under one palette. The key is the bank, the name and the palette index, so
    // two models that ask for the same picture share the decode and two palettes never share it.
    public static byte[] Decode(Parsed parsed, DqixNsbmdTexture texture, int paletteIndex)
    {
        string key = parsed.Key + "|" + texture.Name + "#" + paletteIndex.ToString(CultureInfo.InvariantCulture);
        lock (Gate)
        {
            byte[] cached;
            if (decoded.TryGetValue(key, out cached)) { Hits++; decodedOrder.Remove(key); decodedOrder.AddLast(key); return cached; }
            Misses++;
        }
        byte[] rgba = DqixNsbmd.DecodeTexels(parsed.Bytes, texture, parsed.Palettes, 0, paletteIndex);
        if (rgba == null) return null;
        if (!Disabled)
        {
            lock (Gate)
            {
                if (!decoded.ContainsKey(key)) decodedOrder.AddLast(key);
                byte[] prior;
                if (decoded.TryGetValue(key, out prior) && prior != null) decodedBytes -= prior.Length;
                decoded[key] = rgba;
                decodedBytes += rgba.Length;
                while (decodedOrder.Count > 1 && (decoded.Count > MaxDecoded || decodedBytes > MaxDecodedBytes))
                {
                    string oldest = decodedOrder.First.Value;
                    decodedOrder.RemoveFirst();
                    byte[] removed;
                    if (decoded.TryGetValue(oldest, out removed)) { decodedBytes -= removed.Length; decoded.Remove(oldest); Evictions++; }
                }
            }
        }
        return rgba;
    }

    // A texture cloned for one model: the decoded texels are shared read-only, while the bank and the
    // rule that chose it belong to this model.
    public static DqixNsbmdTexture Copy(DqixNsbmdTexture texture, byte[] rgba, int paletteIndex, int paletteCount, string bank, string provenance)
    {
        DqixNsbmdTexture copy = new DqixNsbmdTexture();
        copy.Index = texture.Index; copy.Name = texture.Name; copy.Format = texture.Format;
        copy.Width = texture.Width; copy.Height = texture.Height; copy.DataOffset = texture.DataOffset;
        copy.Parameters = texture.Parameters; copy.OriginalWidth = texture.OriginalWidth; copy.OriginalHeight = texture.OriginalHeight;
        copy.Rgba = rgba; copy.PaletteIndex = paletteIndex; copy.PaletteCount = paletteCount;
        copy.Bank = bank; copy.Provenance = provenance;
        return copy;
    }

    // Raw bytes of a bank file, kept while its stamp matches. The unique-name rule used to read the
    // same bank once per model; a census asks it thousands of times.
    public static byte[] ReadAllBytes(string path)
    {
        if (String.IsNullOrEmpty(path)) return null;
        long stamp = StampOf(path);
        if (stamp == 0) return null;
        lock (Gate)
        {
            byte[] cached;
            long known;
            if (files.TryGetValue(path, out cached) && fileStamps.TryGetValue(path, out known) && known == stamp)
            {
                FileHits++;
                fileOrder.Remove(path); fileOrder.AddLast(path);
                return cached;
            }
        }
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (IOException) { return null; }
        lock (Gate)
        {
            FileMisses++;
            if (!files.ContainsKey(path)) fileOrder.AddLast(path);
            byte[] prior;
            if (files.TryGetValue(path, out prior) && prior != null) fileBytes -= prior.Length;
            files[path] = bytes; fileStamps[path] = stamp; fileBytes += bytes.Length;
            while (fileOrder.Count > 1 && (files.Count > MaxFiles || fileBytes > MaxFileBytes))
            {
                string oldest = fileOrder.First.Value;
                fileOrder.RemoveFirst();
                byte[] removed;
                if (files.TryGetValue(oldest, out removed)) { fileBytes -= removed.Length; files.Remove(oldest); fileStamps.Remove(oldest); FileEvictions++; }
            }
        }
        return bytes;
    }
}
// A model that names a texture it does not carry usually is not missing data: the texels sit in
// another NSBTX in the same prepared build. This index binds a name only when every bank that carries
// it holds byte-identical bank data, so the copies are one texture and no picture can be chosen
// wrongly. Two banks whose data differs is a refusal, never a pick. Measured on the USA retail build,
// 4,498 of 4,510 such models name only textures that some archive holds.
public sealed class DqixNsbtxLibrary
{
    public const int MaxBanks = 20000;
    static readonly object Gate = new object();
    static readonly Dictionary<string, DqixNsbtxLibrary> Cache = new Dictionary<string, DqixNsbtxLibrary>(StringComparer.OrdinalIgnoreCase);
    public string Root;
    public int Banks, Names, Ambiguous;
    // Names carried by more than one bank whose data is byte-identical, and the copies they hold.
    public int IdenticalNames, IdenticalCopies;
    sealed class Copy { public string Path, Hash; }
    readonly Dictionary<string, List<Copy>> carriers = new Dictionary<string, List<Copy>>(StringComparer.OrdinalIgnoreCase);

    public string BankFor(string name)
    {
        List<Copy> copies = Copies(name);
        if (copies == null || copies.Count == 0) return null;
        string hash = copies[0].Hash;
        foreach (Copy copy in copies) if (!String.Equals(copy.Hash, hash, StringComparison.Ordinal)) return null;
        return copies[0].Path;
    }

    // How many banks carry this name with byte-identical data; 0 when the name is unknown or the copies
    // differ. The owner counts identical copies as one texture and labels the count.
    public int IdenticalCount(string name)
    {
        List<Copy> copies = Copies(name);
        if (copies == null || copies.Count == 0) return 0;
        string hash = copies[0].Hash;
        foreach (Copy copy in copies) if (!String.Equals(copy.Hash, hash, StringComparison.Ordinal)) return 0;
        return copies.Count;
    }

    List<Copy> Copies(string name)
    {
        if (String.IsNullOrEmpty(name)) return null;
        List<Copy> copies;
        return carriers.TryGetValue(name.Trim(), out copies) ? copies : null;
    }

    // Byte identity of one texture: its stored texel bytes, its format and size, and the palettes the
    // bank stores. Two banks whose copy of a name hashes the same here hold the same data, so the owner's
    // rule counts them as one texture; a hash that differs is a refusal, never a pick.
    public static string TextureStamp(byte[] b, DqixNsbmdTexture texture, List<int[]> palettes)
    {
        if (b == null || texture == null) return null;
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        using (MemoryStream buffer = new MemoryStream())
        {
            buffer.Write(BitConverter.GetBytes(texture.Format), 0, 4);
            buffer.Write(BitConverter.GetBytes(texture.Width), 0, 4);
            buffer.Write(BitConverter.GetBytes(texture.Height), 0, 4);
            int pixels = texture.Width * texture.Height;
            int length = texture.Format == 2 ? (pixels + 3) / 4
                : texture.Format == 3 ? (pixels + 1) / 2
                : (texture.Format == 6 || texture.Format == 7) ? pixels * 2
                : pixels;
            if (length > 0 && texture.DataOffset >= 0 && texture.DataOffset + length <= b.Length) buffer.Write(b, texture.DataOffset, length);
            if (palettes != null) foreach (int[] palette in palettes) if (palette != null) foreach (int colour in palette) buffer.Write(BitConverter.GetBytes(colour), 0, 4);
            buffer.Position = 0;
            return BitConverter.ToString(sha.ComputeHash(buffer)).Replace("-", "");
        }
    }

    // A path relative to a root, without Path.GetRelativePath, which the gate's .NET Framework compile
    // does not have. The root prefix is stripped when it matches; otherwise the full path is used, so a
    // file outside the root still gets a stable name instead of an exception.
    static string RelativeTo(string root, string file)
    {
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string whole = Path.GetFullPath(file);
        if (whole.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) whole = whole.Substring(prefix.Length);
        return whole.Replace(Path.DirectorySeparatorChar, (char)47);
    }

    // A recursive *.pattern walk that stops at a reparse point and skips what it cannot read. It does
    // the same work as EnumerationOptions did, without that .NET Core type, because the gate compiles
    // this file under .NET Framework. Order is not promised: both callers sort after the walk.
    static IEnumerable<string> WalkFiles(string root, string pattern, System.Threading.CancellationToken token)
    {
        if (!Directory.Exists(root)) yield break;
        Stack<string> pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            if (token.IsCancellationRequested) yield break;
            string folder = pending.Pop();
            string[] files = null;
            try { files = Directory.GetFiles(folder, pattern); }
            catch (Exception) { files = null; }
            if (files != null)
                foreach (string file in files)
                {
                    bool linked = false;
                    try { linked = (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0; }
                    catch (Exception) { linked = true; }
                    if (!linked) yield return file;
                }
            string[] folders = null;
            try { folders = Directory.GetDirectories(folder); }
            catch (Exception) { folders = null; }
            if (folders == null) continue;
            foreach (string child in folders)
            {
                bool linked = false;
                try { linked = (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0; }
                catch (Exception) { linked = true; }
                if (!linked) pending.Push(child);
            }
        }
    }

    // The build's own bank record. The texture stage receipt lists every loose .nsbtx with its
    // size and SHA-256 (2,226 records on the prepared workspace), so a warm start reads that record
    // instead of walking the build to learn what it already says. A workspace without the receipt
    // falls back to the walk.
    static string BankRecordFingerprint(string full, System.Threading.CancellationToken token)
    {
        string receipt = FindStageTextures(full);
        if (receipt == null) return "walk\n" + BankFingerprint(full, token);
        token.ThrowIfCancellationRequested();
        byte[] bytes = File.ReadAllBytes(receipt);
        string relative = RelativeTo(full, receipt).ToLowerInvariant();
        return Digest(System.Text.Encoding.UTF8.GetBytes("banks 3\nstage-textures\t" + relative + "\t" + new FileInfo(receipt).Length + "\t" + new FileInfo(receipt).LastWriteTimeUtc.Ticks + "\t" + Digest(bytes)));
    }

    // The texture stage receipt, at a computed place: <workspace>/<rom>/<build>/stage-textures.json.
    // Bounded directory reads only, never a file walk. If several builds are present the newest
    // record wins, because that is the build preparation last wrote.
    static string FindStageTextures(string full)
    {
        List<string> roots = new List<string>();
        roots.Add(full);
        try { roots.AddRange(Directory.GetDirectories(full)); } catch (Exception) { }
        string best = null;
        DateTime newest = DateTime.MinValue;
        foreach (string first in roots)
        {
            List<string> candidates = new List<string>();
            candidates.Add(Path.Combine(first, "stage-textures.json"));
            string[] seconds = null;
            try { seconds = Directory.GetDirectories(first); } catch (Exception) { seconds = null; }
            if (seconds != null) foreach (string second in seconds) candidates.Add(Path.Combine(second, "stage-textures.json"));
            foreach (string candidate in candidates)
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    DateTime time = File.GetLastWriteTimeUtc(candidate);
                    if (best == null || time > newest) { best = candidate; newest = time; }
                }
                catch (Exception) { }
            }
        }
        return best;
    }

    // A fingerprint of the bank list: every bank's path relative to the build and its size, in a
    // stable order, hashed. Three figures (count, bytes, newest time) can match after a rebuild that
    // changed which banks are there; this cannot.
    static string BankFingerprint(string full, System.Threading.CancellationToken token)
    {
        List<string> lines = new List<string>();
        foreach (string file in WalkFiles(full, "*.nsbtx", token))
        {
            token.ThrowIfCancellationRequested();
            string relative = RelativeTo(full, file).ToLowerInvariant();
            lines.Add(relative + "\t" + new FileInfo(file).Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        lines.Sort(StringComparer.Ordinal);
        return Digest(System.Text.Encoding.UTF8.GetBytes(String.Join("\n", lines.ToArray())));
    }

    static string BankCacheFile(string full, string fingerprint)
    {
        string key = Digest(System.Text.Encoding.UTF8.GetBytes("banks 3\n" + full.ToLowerInvariant() + "\n" + fingerprint));
        return Path.Combine(full, "Cache", "BankIndex", key + ".txt");
    }

    static string Digest(byte[] bytes)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static DqixNsbtxLibrary BankCacheRead(string path, string fingerprint, string full)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string[] lines = File.ReadAllLines(path, new System.Text.UTF8Encoding(false));
            if (lines.Length < 4 || lines[0] != "dqix-bank-index 2") return null;
            if (!String.Equals(lines[1], "key " + fingerprint, StringComparison.Ordinal)) return null;
            int footer = lines.Length - 1;
            if (!lines[footer].StartsWith("sha256 ", StringComparison.Ordinal)) return null;
            string body = String.Join("\n", lines, 0, footer);
            if (!String.Equals(Digest(System.Text.Encoding.UTF8.GetBytes(body)), lines[footer].Substring(7), StringComparison.Ordinal)) return null;
            DqixNsbtxLibrary library = new DqixNsbtxLibrary();
            library.Root = full;
            List<string> hashes = new List<string>();
            for (int i = 3; i < footer; i++)
            {
                string line = lines[i];
                if (line.StartsWith("hash ", StringComparison.Ordinal))
                {
                    string[] entry = line.Split(' ');
                    if (entry.Length != 3) continue;
                    int slot = Int32.Parse(entry[1], System.Globalization.CultureInfo.InvariantCulture);
                    while (hashes.Count <= slot) hashes.Add("");
                    hashes[slot] = entry[2];
                    continue;
                }
                if (line.StartsWith("stat ", StringComparison.Ordinal))
                {
                    string[] counters = line.Split(' ');
                    if (counters.Length == 6)
                    {
                        library.Names = Int32.Parse(counters[1], System.Globalization.CultureInfo.InvariantCulture);
                        library.Banks = Int32.Parse(counters[2], System.Globalization.CultureInfo.InvariantCulture);
                        library.IdenticalNames = Int32.Parse(counters[3], System.Globalization.CultureInfo.InvariantCulture);
                        library.IdenticalCopies = Int32.Parse(counters[4], System.Globalization.CultureInfo.InvariantCulture);
                        library.Ambiguous = Int32.Parse(counters[5], System.Globalization.CultureInfo.InvariantCulture);
                    }
                    continue;
                }
                string[] parts = line.Split('\t');
                if (parts.Length != 3) continue;
                string hash = parts[2];
                if (hash.StartsWith("#", StringComparison.Ordinal))
                {
                    int slot;
                    if (!Int32.TryParse(hash.Substring(1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out slot) || slot < 0 || slot >= hashes.Count) continue;
                    hash = hashes[slot];
                }
                string copyPath = Path.IsPathRooted(parts[0]) ? parts[0] : Path.Combine(full, parts[0].Replace('/', Path.DirectorySeparatorChar));
                List<Copy> list;
                if (!library.carriers.TryGetValue(parts[1], out list)) { list = new List<Copy>(); library.carriers[parts[1]] = list; }
                list.Add(new Copy { Path = copyPath, Hash = hash });
            }
            library.Names = library.carriers.Count;
            return library;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (FormatException) { return null; }
    }

    static void BankCacheWrite(string path, DqixNsbtxLibrary library, string fingerprint)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append("dqix-bank-index 2").Append('\n');
        text.Append("key ").Append(fingerprint).Append('\n');
        text.Append("build -").Append('\n');
        List<string> names = new List<string>(library.carriers.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        // Each distinct texture hash is written once and a row names it by number. Paths are relative
        // to the root, so the file does not repeat the workspace prefix on every row.
        Dictionary<string, int> slots = new Dictionary<string, int>(StringComparer.Ordinal);
        List<string> unique = new List<string>();
        foreach (string name in names)
            foreach (Copy copy in library.carriers[name])
            {
                if (slots.ContainsKey(copy.Hash)) continue;
                slots[copy.Hash] = unique.Count;
                unique.Add(copy.Hash);
            }
        for (int slot = 0; slot < unique.Count; slot++)
            text.Append("hash ").Append(slot.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(unique[slot]).Append('\n');
        string root = Path.GetFullPath(library.Root).TrimEnd(Path.DirectorySeparatorChar);
        foreach (string name in names)
            foreach (Copy copy in library.carriers[name])
                text.Append(RelativeTo(root, copy.Path)).Append('\t').Append(name).Append("\t#").Append(slots[copy.Hash].ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        text.Append("stat ").Append(library.Names.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(' ').Append(library.Banks.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(' ').Append(library.IdenticalNames.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(' ').Append(library.IdenticalCopies.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(' ').Append(library.Ambiguous.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string body = text.ToString();
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(pending, body + "\nsha256 " + Digest(System.Text.Encoding.UTF8.GetBytes(body)) + "\n", new System.Text.UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(pending, path);
    }
    // Rebuild index for the bank cache: drops the in-memory table and every cached index file a
    // workspace holds, so the next model or export reads the banks again from the build folder.
    public static int Forget(string workspace)
    {
        if (String.IsNullOrEmpty(workspace)) return 0;
        int removed = 0;
        lock (Gate)
        {
            Cache.Clear();
            string directory = Path.Combine(Path.GetFullPath(workspace).TrimEnd('\\'), "Cache", "BankIndex");
            if (Directory.Exists(directory))
                foreach (string file in Directory.GetFiles(directory, "*.txt"))
                    try { File.Delete(file); removed++; } catch (Exception) { }
        }
        return removed;
    }

    public bool IsAmbiguous(string name)
    {
        List<Copy> copies = Copies(name);
        if (copies == null || copies.Count == 0) return false;
        string hash = copies[0].Hash;
        foreach (Copy copy in copies) if (!String.Equals(copy.Hash, hash, StringComparison.Ordinal)) return true;
        return false;
    }

    // Scans the prepared build once per root and keeps the name table. The scan reads the TEX0 name
    // dictionary of each bank and does not decode texels, so it is cheap and cannot fail a caller.
    // How many times the index is asked for and how often the cached one answers. One model preview must
    // ask once and hit after that; the stack that named the hang showed the scan running under a binding.
    public static int IndexCalls, IndexHits;

    public static DqixNsbtxLibrary Index(string root)
    {
        return Index(root, Progress, Token);
    }

    // The report and stop the caller gave the export. The first call in a process reads every bank
    // in the build (measured: 81.7 s on the prepared workspace), and it is reached from
    // ReadWithTextures, not from the material loop, so the token has to live here to be seen.
    public static Action<string> Progress;
    public static System.Threading.CancellationToken Token;

    public static DqixNsbtxLibrary Index(string root, Action<string> progress, System.Threading.CancellationToken token)
    {
        IndexCalls++;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
        string full = Path.GetFullPath(root).TrimEnd('\\');
        lock (Gate)
        {
            DqixNsbtxLibrary cached;
            if (Cache.TryGetValue(full, out cached)) { IndexHits++; return cached; }
            DqixNsbtxLibrary library = new DqixNsbtxLibrary();
            library.Root = full;
            // The bank list is the whole cost of this call: 2,226 banks over 13,164 files, 40 s measured.
            // It is saved in the build folder under a key that follows the bank list, so a rebuild that
            // changes one bank cannot read an old file. A damaged, older or foreign file is ignored and
            // the list is rebuilt, never trusted.
            string fingerprint = BankRecordFingerprint(full, token);
            string cachePath = BankCacheFile(full, fingerprint);
            DqixNsbtxLibrary saved = BankCacheRead(cachePath, fingerprint, full);
            if (saved != null)
            {
                Cache[full] = saved;
                // A cache that answered must say so: the user can change a bank without a new stage
                // record, and this notice is the difference between a slow rebuild and a silent
                // wrong export. The model page carries the Rebuild index button for this cache.
                if (progress != null) progress("texture library: cached index built " + File.GetLastWriteTime(cachePath).ToString("yyyy-MM-dd HH:mm") + " (" + saved.Banks + " banks); Rebuild index after changing bank files");
                return saved;
            }
            // The walk itself is the first long wait (16 s before the first bank was read), so the
            // token is checked while the list is still being found and the count is reported as it
            // grows. GetFiles would put both the stop and the count behind the whole walk.
            List<string> found = new List<string>();
            foreach (string file in WalkFiles(full, "*.nsbtx", token))
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                found.Add(file);
                if (progress != null && found.Count % 200 == 0) progress("texture library: " + found.Count + " bank(s) found");
            }
            string[] files = found.ToArray();
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            int read = 0;
            foreach (string file in files)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                if (library.Banks >= MaxBanks) break;
                DqixNsbmdModel carrier = new DqixNsbmdModel();
                try
                {
                    byte[] bytes = File.ReadAllBytes(file);
                    DqixNsbtx bank = DqixNsbtx.Read(bytes, file);
                    byte[] content = bytes;
                    if (bytes.Length > 0 && bytes[0] == 0x10) content = DqixAssetContainers.DecodeLz10(bytes);
                    DqixNsbmd.ReadTex0(content, bank.TexOffset, carrier, file, false);
                    library.Banks++;
                    read++;
                    if (progress != null && read % 50 == 0) progress("texture library: " + read + " of " + files.Length + " bank(s) read");
                    foreach (DqixNsbmdTexture texture in carrier.Textures)
                    {
                        if (String.IsNullOrEmpty(texture.Name)) continue;
                        string key = texture.Name.Trim();
                        if (key.Length == 0) continue;
                        List<Copy> list;
                        if (!library.carriers.TryGetValue(key, out list)) { list = new List<Copy>(); library.carriers[key] = list; library.Names++; }
                        if (!list.Exists(c => String.Equals(c.Path, file, StringComparison.OrdinalIgnoreCase)))
                            list.Add(new Copy { Path = file, Hash = TextureStamp(content, texture, carrier.Palettes) });
                    }
                }
                catch (IOException) { continue; }
                catch (InvalidDataException) { continue; }
            }
            // Candidate banks are every bank the build holds, loose files and area archive members alike,
            // because the owner's rule counts identical copies wherever they live. The scan costs about
            // 70 s of the census because every area archive has to be opened and unwrapped.
            string mapRoot = null;
            try { mapRoot = DqixZoneBankIndex.MapRootOf(root); }
            catch (Exception) { mapRoot = null; }
            if (!String.IsNullOrEmpty(mapRoot) && Directory.Exists(mapRoot))
            {
                string[] archives = Directory.GetFiles(mapRoot, "*.ambl", SearchOption.AllDirectories);
                Array.Sort(archives, StringComparer.OrdinalIgnoreCase);
                foreach (string archivePath in archives)
                {
                    DqixAreaScenes.Archive archive;
                    try { archive = DqixAreaScenes.ReadArchive(archivePath, System.Threading.CancellationToken.None); }
                    catch (IOException) { continue; }
                    catch (InvalidDataException) { continue; }
                    string owner = Path.GetFileNameWithoutExtension(archivePath);
                    foreach (KeyValuePair<string, DqixAreaScenes.Member> member in archive.Members)
                    {
                        if (!member.Key.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase)) continue;
                        library.AddBank(owner + "/" + member.Key, member.Value.Data);
                    }
                }
            }
            foreach (KeyValuePair<string, List<Copy>> pair in library.carriers)
            {
                string hash = pair.Value[0].Hash;
                bool same = true;
                foreach (Copy copy in pair.Value) if (!String.Equals(copy.Hash, hash, StringComparison.Ordinal)) { same = false; break; }
                if (same) { if (pair.Value.Count > 1) { library.IdenticalNames++; library.IdenticalCopies += pair.Value.Count; } }
                else library.Ambiguous++;
            }
            try { BankCacheWrite(cachePath, library, fingerprint); }
            catch (Exception error) { if (error is OperationCanceledException) throw; }
            Cache[full] = library;
            return library;
        }
    }

    // Adds one bank to the name table. A bank inside an area archive goes through the same parse as a
    // loose bank, so the two are compared on the data they hold, not on where they are stored.
    public bool AddBank(string source, byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return false;
        byte[] content = bytes;
        if (bytes[0] == 0x10)
        {
            try { content = DqixAssetContainers.DecodeLz10(bytes); }
            catch (InvalidDataException) { return false; }
        }
        try
        {
            DqixNsbmdModel carrier = new DqixNsbmdModel();
            DqixNsbtx bank = DqixNsbtx.Read(content, source);
            DqixNsbmd.ReadTex0(content, bank.TexOffset, carrier, source, false);
            foreach (DqixNsbmdTexture texture in carrier.Textures)
            {
                if (String.IsNullOrEmpty(texture.Name)) continue;
                string key = texture.Name.Trim();
                if (key.Length == 0) continue;
                string stamp = TextureStamp(content, texture, carrier.Palettes);
                lock (Gate)
                {
                    List<Copy> list;
                    if (!carriers.TryGetValue(key, out list)) { list = new List<Copy>(); carriers[key] = list; Names++; }
                    if (!list.Exists(c => String.Equals(c.Path, source, StringComparison.OrdinalIgnoreCase)))
                        list.Add(new Copy { Path = source, Hash = stamp });
                }
            }
            return true;
        }
        catch (InvalidDataException) { return false; }
    }

    public int Attach(DqixNsbmdModel model) { return Attach(model, System.Threading.CancellationToken.None, false); }

    public int Attach(DqixNsbmdModel model, System.Threading.CancellationToken token) { return Attach(model, token, false); }

    // The unique-name fallback. A name binds when every bank that carries it holds byte-identical data.
    // identicalOnly is used when the model has a proved zone chain: then only a name with two or more
    // identical copies may still bind, because a single copy elsewhere would be a second opinion.
    public int Attach(DqixNsbmdModel model, System.Threading.CancellationToken token, bool identicalOnly)
    {
        if (model == null) return 0;
        List<string> wanted = new List<string>();
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (String.IsNullOrEmpty(material.TextureName)) continue;
            if (model.FindTexture(material.TextureName) != null || wanted.Contains(material.TextureName)) continue;
            wanted.Add(material.TextureName);
        }
        if (wanted.Count == 0) return 0;
        var perBank = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in wanted)
        {
            int copies = IdenticalCount(name);
            if (copies == 0) continue;
            if (identicalOnly && copies < 2) continue;
            string path = BankFor(name);
            if (path == null) continue;
            string label = copies > 1 ? "unique-name fallback (" + copies + " identical banks)" : "unique-name fallback";
            string key = path + "|" + label;
            List<string> list;
            if (!perBank.TryGetValue(key, out list)) { list = new List<string>(); perBank[key] = list; labels[key] = label; }
            list.Add(name);
        }
        int resolved = 0;
        foreach (KeyValuePair<string, List<string>> bank in perBank)
        {
            token.ThrowIfCancellationRequested();
            int split = bank.Key.LastIndexOf('|');
            string path = split > 0 ? bank.Key.Substring(0, split) : bank.Key;
            try
            {
                byte[] bytes = DqixNsbtxBankCache.ReadAllBytes(path);
                if (bytes != null && DqixNsbtx.AttachNames(bytes, model, path, bank.Value, labels[bank.Key], 0) > 0) model.HasEmbeddedTextures = true;
            }
            catch (IOException) { continue; }
            catch (InvalidDataException) { continue; }
            foreach (string name in bank.Value)
            {
                DqixNsbmdTexture texture = model.FindTexture(name);
                if (texture != null && texture.Rgba != null) resolved++;
            }
        }
        return resolved;
    }
}
// The area loader is the game's own rule for which texels a placed model draws. Two independent
// facts link a model to an area: the BMDJ 0x6c record that places it, and membership of the area's
// model archive. From that area the game builds a zone chain of every bank the AMBL stores, in archive
// index order, and the last bank loaded is the head. Attach walks that chain. The record's mask is an
// animation retarget selector and never chooses texels.
public sealed class DqixZoneBankIndex
{
    public sealed class Binding
    {
        public string Area, Record, Bank, Rule, Note;
        public int Mask, Candidates, RecordOffset = -1, RecordLength = -1;
    }
    public const int MaxAreas = 4096;
    static readonly object Gate = new object();
    static readonly Dictionary<string, DqixZoneBankIndex> Cache = new Dictionary<string, DqixZoneBankIndex>(StringComparer.OrdinalIgnoreCase);
    public string Root;
    public int Areas, Pairs, Declarations, Resolved, Several, Absent;
    // Models whose texels came from the area's zone chain (VIS-01), split by which fact named the area:
    // the placement record or the model archive membership. AreaConflict counts models the chain
    // refused because two pieces of evidence named different areas.
    public int ChainBound, ChainFromRecord, ChainFromMembership, AreaConflict;
    readonly Dictionary<string, string> memberAreas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> memberShared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public int MemberKnown { get { return memberAreas.Count; } }
    public int MemberSharedCount { get { return memberShared.Count; } }
    readonly Dictionary<string, Binding> bound = new Dictionary<string, Binding>(StringComparer.OrdinalIgnoreCase);
    // The banks each area stores, in the archive index order the loader walks. The loader prepends each
    // texture set to the zone chain, so the last one it loads is the first one a later model sees.
    readonly Dictionary<string, List<string>> areaLoadOrder = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    // The AMBL each area's chain comes from. O00a/O00b share O00.ambl, so area + ".ambl" is not a path.
    readonly Dictionary<string, string> areaAmblPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]> areaBankBytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Binding> refused = new Dictionary<string, Binding>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]> banks = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    // Area archives parsed once, kept while the file's stamp matches. A census asks for many banks of
    // the same area, and one re-read per bank was the measured VIS-01 cost. Bounded and thread-safe
    // so a preview can ask while a census runs.
    readonly Dictionary<string, DqixAreaScenes.Archive> areaArchives = new Dictionary<string, DqixAreaScenes.Archive>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, long> areaArchiveStamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> areaArchiveOrder = new List<string>();
    readonly object bankGate = new object();
    public int ArchiveReads, ArchiveHits, ArchiveEvictions;
    public const int MaxArchives = 32;

    public Binding BindingFor(string modelName)
    {
        if (String.IsNullOrEmpty(modelName)) return null;
        Binding binding;
        return bound.TryGetValue(modelName.Trim(), out binding) ? binding : null;
    }

    // The refusal record, so a caller can print the cause and the candidate count instead of a guess.
    public Binding RefusalFor(string modelName)
    {
        if (String.IsNullOrEmpty(modelName)) return null;
        Binding binding;
        return refused.TryGetValue(modelName.Trim(), out binding) ? binding : null;
    }

    public byte[] BankBytes(Binding binding) { return binding == null ? null : BankBytes(binding.Bank); }

    public byte[] BankBytes(string bank)
    {
        if (String.IsNullOrEmpty(bank)) return null;
        byte[] cached;
        return banks.TryGetValue(bank, out cached) ? cached : null;
    }

    // A depth-limited folder search that stops at a reparse point. Each level is one directory read,
    // nothing goes deeper than maxDepth, and this needs no EnumerationOptions, which the gate's .NET
    // Framework compile does not have.
    static IEnumerable<string> WalkDirectories(string root, string pattern, int maxDepth)
    {
        if (!Directory.Exists(root)) yield break;
        List<string> level = new List<string>();
        level.Add(root);
        for (int depth = 0; depth < maxDepth && level.Count > 0; depth++)
        {
            List<string> next = new List<string>();
            foreach (string folder in level)
            {
                string[] children = null;
                try { children = Directory.GetDirectories(folder, pattern); }
                catch (Exception error) { if (error is OperationCanceledException) throw; children = null; }
                if (children != null)
                    foreach (string child in children)
                    {
                        bool linked = false;
                        try { linked = (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0; }
                        catch (Exception) { linked = true; }
                        if (!linked) yield return child;
                    }
                string[] deeper = null;
                try { deeper = Directory.GetDirectories(folder); }
                catch (Exception error) { if (error is OperationCanceledException) throw; deeper = null; }
                if (deeper != null) next.AddRange(deeper);
            }
            level = next;
        }
    }

    // Where the map folder is. A path is computed, not searched: the known places are tested in
    // order, and only a build that keeps its maps somewhere else pays for a short, depth-limited
    // search. The old version walked the whole workspace (17.1 s, measured, before anything else
    // started, so a cancel could not be seen and no progress could be reported).
    public static string MapRootOf(string root)
    {
        if (String.IsNullOrEmpty(root)) return null;
        string text = Path.GetFullPath(root);
        foreach (string candidate in MapRootCandidates(text))
            if (HasAreas(candidate)) return candidate;
        List<string> maps = new List<string>();
        try
        {
            foreach (string dir in WalkDirectories(text, "map", 3))
                if (HasAreas(dir)) maps.Add(dir);
        }
        catch (Exception error) { if (error is OperationCanceledException) throw; }
        maps.Sort(StringComparer.OrdinalIgnoreCase);
        return maps.Count == 0 ? null : maps[0];
    }

    // The places a prepared build can keep its maps, cheapest first. Each is one directory test.
    static IEnumerable<string> MapRootCandidates(string text)
    {
        yield return Path.Combine(text, "data", "data", "map");
        yield return Path.Combine(text, "UNPACKED", "data", "data", "map");
        string[] top;
        try { top = Directory.GetDirectories(text); }
        catch (Exception error) { if (error is OperationCanceledException) throw; top = new string[0]; }
        Array.Sort(top, StringComparer.OrdinalIgnoreCase);
        foreach (string folder in top)
        {
            yield return Path.Combine(folder, "data", "data", "map");
            yield return Path.Combine(folder, "UNPACKED", "data", "data", "map");
            yield return Path.Combine(folder, "data", "data", "map", "map");
        }
    }

    static bool HasAreas(string folder)
    {
        try { return Directory.Exists(folder) && Directory.GetFiles(folder, "*.ambl", SearchOption.TopDirectoryOnly).Length > 0; }
        catch (Exception error) { if (error is OperationCanceledException) throw; return false; }
    }

    public static DqixZoneBankIndex Index(string root)
    {
        return Index(root, Progress, Token);
    }

    // The report and stop the caller gave the export. The area walk reads every AMBL/AMDJ pair in
    // the build (measured: 20.4 s before the first bank was read), so the token has to be checked
    // inside it, not after it.
    public static Action<string> Progress;
    public static System.Threading.CancellationToken Token;

    public static DqixZoneBankIndex Index(string root, Action<string> progress, System.Threading.CancellationToken token)
    {
        if (String.IsNullOrEmpty(root)) return null;
        string full = Path.GetFullPath(root);
        lock (Gate)
        {
            DqixZoneBankIndex cached;
            if (Cache.TryGetValue(full, out cached)) return cached;
            string mapRoot = MapRootOf(full);
            if (mapRoot == null || !Directory.Exists(mapRoot)) return null;
            DqixZoneBankIndex index = new DqixZoneBankIndex();
            index.Root = mapRoot;
            index.Scan(mapRoot, progress, token);
            Cache[full] = index;
            return index;
        }
    }

    void Scan(string mapRoot, Action<string> progress, System.Threading.CancellationToken token)
    {
        string[] files = Directory.GetFiles(mapRoot, "*.ambl", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.Ordinal);
        int seen = 0;
        foreach (string amblPath in files)
        {
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            seen++;
            if (progress != null && seen % 16 == 0) progress("area index: " + seen + " of " + files.Length + " archive(s)");
            if (Areas >= MaxAreas) break;
            Areas++;
            string area = Path.GetFileNameWithoutExtension(amblPath);
            string amdjPath = Path.ChangeExtension(amblPath, ".amdj");
            if (!File.Exists(amdjPath)) continue;
            ScanArea(mapRoot, area, amblPath, amdjPath);
        }
        // O00 and O01 keep two scene variants (O00a, O00b, O01a, O01b) beside one AMBL, so a
        // variant has no same-stem AMBL. ResolveAmblPath accepts the shared archive only when
        // its BMBL 0x65 group names that variant, so this is association, not a guess.
        string[] variants = Directory.GetFiles(mapRoot, "*.amdj", SearchOption.TopDirectoryOnly);
        Array.Sort(variants, StringComparer.Ordinal);
        foreach (string amdjPath in variants)
        {
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            if (Areas >= MaxAreas) break;
            string area = Path.GetFileNameWithoutExtension(amdjPath);
            if (File.Exists(Path.ChangeExtension(amdjPath, ".ambl"))) continue;
            string amblPath;
            try { amblPath = DqixAreaScenes.ResolveAmblPath(mapRoot, area, System.Threading.CancellationToken.None); }
            catch (InvalidDataException) { continue; }
            if (String.IsNullOrEmpty(amblPath) || !File.Exists(amblPath)) continue;
            Areas++;
            ScanArea(mapRoot, area, amblPath, amdjPath);
        }
    }

    void ScanArea(string mapRoot, string area, string amblPath, string amdjPath)
    {
            try
            {
                DqixAreaScenes.Archive ambl = DqixAreaScenes.ReadArchive(amblPath, System.Threading.CancellationToken.None);
                DqixAreaScenes.Archive amdj = DqixAreaScenes.ReadArchive(amdjPath, System.Threading.CancellationToken.None);
                DqixAreaModelManifest.Result result = DqixAreaModelManifest.Analyze(ambl, amdj, System.Threading.CancellationToken.None);
                Pairs++;
                var namesByScript = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (DqixAreaModelManifest.ScriptRecord script in result.Scripts) namesByScript[script.Name] = script.Names;
                foreach (DqixAreaModelManifest.Declaration declaration in result.Declarations)
                {
                    if (declaration.Kind != "model" || String.IsNullOrEmpty(declaration.Name)) continue;
                    Declarations++;
                    string rule = declaration.Mask == 0 ? "zone" : "record";
                    var candidates = new List<string>();
                    if (declaration.Unavailable != null) { Record(declaration, area, rule, null, declaration.Unavailable); continue; }
                    if (declaration.Mask == 0)
                    {
                        foreach (DqixAreaModelManifest.BankRecord bank in result.Banks) if (!candidates.Contains(bank.Name)) candidates.Add(bank.Name);
                    }
                    else
                    {
                        List<string> names;
                        namesByScript.TryGetValue(declaration.Script == null ? "" : declaration.Script, out names);
                        string broken = null;
                        for (int n = 0; n < 8 && broken == null; n++)
                        {
                            if ((declaration.Mask & (1 << n)) == 0) continue;
                            if (names == null || n >= names.Count) { broken = "mask bit has no BMDJ name"; break; }
                            var matches = result.Banks.FindAll(b => b.Name.Contains(names[n]));
                            if (matches.Count == 0) { broken = "no stored bank matches " + names[n]; break; }
                            if (matches.Count > 1) { broken = "several stored banks match " + names[n]; break; }
                            if (!candidates.Contains(matches[0].Name)) candidates.Add(matches[0].Name);
                        }
                        if (broken != null) { Record(declaration, area, rule, null, broken); continue; }
                    }
                    Record(declaration, area, rule, candidates, null);
                }
                foreach (DqixAreaModelManifest.BankRecord bank in result.Banks)
                    if (!banks.ContainsKey(bank.Name) && ambl.Members.ContainsKey(bank.Name + ".nsbtx"))
                        banks[bank.Name] = ambl.Members[bank.Name + ".nsbtx"].Data;
                // The loader reads the AMBL members by archive index and loads each .nsbtx as a texture
                // set, so that order is data, not a guess. See docs/specs/model-texture-binding.md.
                var stored = new List<DqixAreaScenes.Member>();
                foreach (KeyValuePair<string, DqixAreaScenes.Member> member in ambl.Members)
                    if (member.Key.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase)) stored.Add(member.Value);
                stored.Sort(delegate(DqixAreaScenes.Member left, DqixAreaScenes.Member right) { return left.Index.CompareTo(right.Index); });
                var orderList = new List<string>();
                foreach (DqixAreaScenes.Member member in stored)
                {
                    string bankName = member.Name == null ? null : Path.GetFileNameWithoutExtension(member.Name);
                    if (!String.IsNullOrEmpty(bankName)) orderList.Add(bankName);
                }
                areaLoadOrder[area] = orderList;
                areaAmblPath[area] = amblPath;
                // A model file that sits inside an area's model archive belongs to that area by
                // container membership. Two areas that hold the same name are refused, not ranked.
                foreach (KeyValuePair<string, DqixAreaScenes.Member> member in amdj.Members)
                {
                    if (!member.Key.EndsWith(".nsbmd", StringComparison.OrdinalIgnoreCase)) continue;
                    string modelName = Path.GetFileNameWithoutExtension(member.Key);
                    if (String.IsNullOrEmpty(modelName)) continue;
                    string known;
                    if (memberAreas.TryGetValue(modelName, out known))
                    {
                        if (!String.Equals(known, area, StringComparison.OrdinalIgnoreCase)) memberShared.Add(modelName);
                        continue;
                    }
                    memberAreas[modelName] = area;
                }
            }
            catch (IOException) { }
            catch (NotSupportedException) { }
            catch (InvalidDataException) { }
    }

    void Record(DqixAreaModelManifest.Declaration declaration, string area, string rule, List<string> candidates, string note)
    {
        Binding binding = new Binding();
        binding.Area = area;
        binding.Record = declaration.Key.ToString();
        binding.Rule = rule;
        binding.Mask = declaration.Mask;
        binding.Note = note;
        if (declaration.Model != null) { binding.RecordOffset = declaration.Model.Offset; binding.RecordLength = declaration.Model.StoredLength; }
        string name = declaration.Name.Trim();
        if (note == null && candidates != null && candidates.Count == 1)
        {
            binding.Bank = candidates[0];
            Binding existing;
            if (bound.TryGetValue(name, out existing))
            {
                if (String.Equals(existing.Bank, binding.Bank, StringComparison.Ordinal)) return;
                bound.Remove(name);
                existing.Bank = null;
                existing.Candidates = 2;
                existing.Note = "two areas name different banks";
                refused[name] = existing;
                return;
            }
            if (refused.ContainsKey(name)) return;
            bound[name] = binding;
            Resolved++;
            return;
        }
        binding.Candidates = candidates == null ? 0 : candidates.Count;
        if (note == null) note = candidates != null && candidates.Count > 1 ? "several candidate banks: " + candidates.Count : "no stored bank in the area";
        binding.Note = note;
        binding.Bank = null;
        if (bound.ContainsKey(name)) return;
        Binding prior;
        if (refused.TryGetValue(name, out prior))
        {
            if (binding.Candidates > prior.Candidates) { prior.Candidates = binding.Candidates; prior.Area = binding.Area; prior.Record = binding.Record; prior.Note = binding.Note; }
            return;
        }
        if (note.StartsWith("several")) Several++; else Absent++;
        refused[name] = binding;
    }

    // VIS-01: the game selects texels by the zone chain, not by the BMDJ record. The AMBL loads every
    // bank it stores in archive index order and prepends each to the chain, so the last loaded bank is
    // the head; a placed model asks the head first and the first bank that carries a name keeps it.
    // The 0x6c mask names the chain node whose model data gets the animation retarget; it selects no
    // texels. A name the model's own TEX0 already carries is never replaced.
    public int Attach(DqixNsbmdModel model, string modelName)
    {
        return Attach(model, modelName, System.Threading.CancellationToken.None);
    }

    public int Attach(DqixNsbmdModel model, string modelName, System.Threading.CancellationToken token)
    {
        if (model == null) return 0;
        token.ThrowIfCancellationRequested();
        var wanted = new List<string>();
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (String.IsNullOrEmpty(material.TextureName)) continue;
            if (model.FindTexture(material.TextureName) != null || wanted.Contains(material.TextureName)) continue;
            wanted.Add(material.TextureName);
        }
        if (wanted.Count == 0) return 0;
        string area = ChainAreaFor(model, modelName);
        if (area == null) return 0;
        int added = AttachAreaBanks(model, area, wanted, token);
        if (added > 0)
        {
            ChainBound++;
            if (HasRecordArea(model, modelName)) ChainFromRecord++; else ChainFromMembership++;
        }
        int resolved = 0;
        foreach (string name in wanted)
        {
            DqixNsbmdTexture texture = model.FindTexture(name);
            if (texture != null && texture.Rgba != null) resolved++;
        }
        return resolved;
    }

    bool HasRecordArea(DqixNsbmdModel model, string modelName)
    {
        foreach (string name in LabelsOf(model, modelName)) if (RecordAreaOf(name) != null) return true;
        return false;
    }

    // Where the model's texels come from: the area whose zone chain the game builds around it. Two
    // labels are tried, the file stem and then the BMD0 name, because a prepared copy is often stored
    // as decoded.nsbmd. Two areas that disagree are refused, not ranked.
    public string ChainAreaFor(DqixNsbmdModel model, string modelName)
    {
        string area = null;
        foreach (string name in LabelsOf(model, modelName))
        {
            string candidate = ChainAreaFor(name);
            if (candidate == null) continue;
            if (area == null) area = candidate;
            else if (!String.Equals(area, candidate, StringComparison.OrdinalIgnoreCase)) { AreaConflict++; return null; }
        }
        return area;
    }

    // The area a label belongs to. The record that places the model and the archive that stores its
    // file are independent evidence; when both name an area and the areas differ, this returns null.
    // A label stored in two archives with no record is refused for the same reason.
    public string ChainAreaFor(string modelName)
    {
        if (String.IsNullOrEmpty(modelName)) return null;
        string name = modelName.Trim();
        string recordArea = RecordAreaOf(name);
        string memberArea;
        bool shared = memberShared.Contains(name);
        memberAreas.TryGetValue(name, out memberArea);
        if (recordArea != null)
        {
            if (!shared && memberArea != null && !String.Equals(memberArea, recordArea, StringComparison.OrdinalIgnoreCase)) return null;
            return recordArea;
        }
        return shared ? null : memberArea;
    }

    string RecordAreaOf(string modelName)
    {
        if (String.IsNullOrEmpty(modelName)) return null;
        Binding binding;
        if (bound.TryGetValue(modelName.Trim(), out binding) && !String.IsNullOrEmpty(binding.Area)) return binding.Area;
        if (refused.TryGetValue(modelName.Trim(), out binding) && !String.IsNullOrEmpty(binding.Area)) return binding.Area;
        return null;
    }

    static List<string> LabelsOf(DqixNsbmdModel model, string modelName)
    {
        var labels = new List<string>();
        if (!String.IsNullOrEmpty(modelName)) labels.Add(modelName.Trim());
        if (model != null && !String.IsNullOrEmpty(model.ModelName) && !labels.Contains(model.ModelName.Trim())) labels.Add(model.ModelName.Trim());
        return labels;
    }

    // True when the game gives this model a zone chain: a placement record or a model archive that
    // names one area. A conflict between two areas is not a proved chain, so it returns false and the
    // unique-name fallback may still serve the model. This is the gate the fallback checks.
    public bool HasChain(DqixNsbmdModel model, string modelName)
    {
        string area = null;
        foreach (string name in LabelsOf(model, modelName))
        {
            string candidate = ChainAreaFor(name);
            if (candidate == null) continue;
            if (area == null) area = candidate;
            else if (!String.Equals(area, candidate, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return area != null;
    }

    // Animation retargeting only: the 0x6c mask names the chain node whose model data the loaded clips
    // are applied to. It never selects texels; Attach walks the chain instead.
    public Binding RetargetFor(string modelName) { return BindingFor(modelName); }

    // The banks an area loads, in archive index order (the order the loader walks).
    public List<string> LoadOrder(string area)
    {
        List<string> order;
        if (String.IsNullOrEmpty(area) || !areaLoadOrder.TryGetValue(area, out order)) return new List<string>();
        return new List<string>(order);
    }

    // What supplied the texels, read back from each attached texture's own bank stamp. This is
    // provenance, not a selection.
    public static string BankSourceOf(DqixNsbmdModel model)
    {
        if (model == null) return null;
        var names = new List<string>();
        foreach (DqixNsbmdTexture texture in model.Textures)
        {
            if (String.IsNullOrEmpty(texture.Bank)) continue;
            string name = Path.GetFileNameWithoutExtension(texture.Bank);
            if (name.Length > 0 && !names.Contains(name)) names.Add(name);
        }
        if (names.Count == 0) return null;
        return "area bank " + names[0] + (names.Count > 1 ? " (+" + (names.Count - 1) + " more)" : "");
    }

    int AttachAreaBanks(DqixNsbmdModel model, string areaName, List<string> wanted)
    {
        return AttachAreaBanks(model, areaName, wanted, System.Threading.CancellationToken.None);
    }

    int AttachAreaBanks(DqixNsbmdModel model, string areaName, List<string> wanted, System.Threading.CancellationToken token)
    {
        List<string> order;
        if (!areaLoadOrder.TryGetValue(areaName, out order) || order.Count == 0) return 0;
        var missing = new List<string>();
        foreach (string name in wanted) if (model.FindTexture(name) == null) missing.Add(name);
        if (missing.Count == 0) return 0;
        int added = 0;
        long stamp = AreaArchiveStamp(areaName);
        for (int i = order.Count - 1; i >= 0 && missing.Count > 0; i--)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = AreaBankBytes(areaName, order[i]);
            if (bytes == null) continue;
            try
            {
                added += DqixNsbtx.AttachNames(bytes, model, order[i], missing, "area chain " + order[i], stamp);
                model.HasEmbeddedTextures = model.HasEmbeddedTextures || added > 0;
            }
            catch (InvalidDataException) { continue; }
            missing.Clear();
            foreach (string name in wanted) if (model.FindTexture(name) == null) missing.Add(name);
        }
        return added;
    }

    // Reads one bank out of the area archive on demand, so the index holds no bank bytes for areas
    // that never need them. The parsed archive is kept while its file stamp matches.
    byte[] AreaBankBytes(string area, string bank)
    {
        string key = area + "|" + bank;
        lock (bankGate)
        {
            byte[] cached;
            if (areaBankBytes.TryGetValue(key, out cached)) return cached;
        }
        byte[] bytes = null;
        DqixAreaScenes.Archive archive = AreaArchive(area);
        if (archive != null)
        {
            DqixAreaScenes.Member member;
            if (archive.Members.TryGetValue(bank + ".nsbtx", out member)) bytes = member.Data;
        }
        lock (bankGate) areaBankBytes[key] = bytes;
        return bytes;
    }

    string AreaAmblPath(string area)
    {
        string path;
        if (!areaAmblPath.TryGetValue(area, out path)) path = Path.Combine(Root, area + ".ambl");
        return path;
    }

    long AreaArchiveStamp(string area)
    {
        try
        {
            FileInfo info = new FileInfo(AreaAmblPath(area));
            return info.Exists ? info.Length ^ info.LastWriteTimeUtc.Ticks : 0;
        }
        catch (IOException) { return 0; }
    }

    DqixAreaScenes.Archive AreaArchive(string area)
    {
        long stamp = AreaArchiveStamp(area);
        if (stamp == 0) return null;
        lock (bankGate)
        {
            DqixAreaScenes.Archive cached;
            long known;
            if (areaArchives.TryGetValue(area, out cached) && areaArchiveStamps.TryGetValue(area, out known) && known == stamp)
            {
                ArchiveHits++;
                return cached;
            }
        }
        DqixAreaScenes.Archive archive;
        try { archive = DqixAreaScenes.ReadArchive(AreaAmblPath(area), System.Threading.CancellationToken.None); }
        catch (IOException) { return null; }
        catch (InvalidDataException) { return null; }
        lock (bankGate)
        {
            ArchiveReads++;
            if (!areaArchives.ContainsKey(area)) areaArchiveOrder.Add(area);
            areaArchives[area] = archive;
            areaArchiveStamps[area] = stamp;
            // A new stamp drops the bank bytes read from the old archive too, so no stale texels remain.
            List<string> stale = new List<string>();
            foreach (string key in areaBankBytes.Keys) if (key.StartsWith(area + "|", StringComparison.OrdinalIgnoreCase)) stale.Add(key);
            foreach (string key in stale) areaBankBytes.Remove(key);
            while (areaArchiveOrder.Count > MaxArchives)
            {
                string oldest = areaArchiveOrder[0];
                areaArchiveOrder.RemoveAt(0);
                areaArchives.Remove(oldest);
                areaArchiveStamps.Remove(oldest);
                ArchiveEvictions++;
            }
        }
        return archive;
    }
}

// Material, texture and cell animation for a preview: the game changes what a material samples, not the
// texel bytes. A pattern track names the texture for a frame, which is a name selection. A UV track is a
// sampling transform, so it is applied only when the wrap mode is known; until then the values are shown
// with a line that says the transform needs a wrap rule.
public static class DqixModelMaterialAnimation
{
    public sealed class FrameState
    {
        public string Family, Material, Texture, Rule;
        public int Frame;
        public bool Applied;
        // SRT0 channel order: 0 scale S, 1 scale T, 2 rotation (a packed sin/cos word), 3 translate S,
        // 4 translate T. Reading channel 2 as an offset is what made a rotation flag look like a huge
        // offset. A value that still carries a metadata flag bit is reported as unknown, never as a value.
        public int UScale = 4096, VScale = 4096, RotationSin, RotationCos = 4096, UOffset, VOffset, Alpha = 32767;
        public bool Rotated { get { return RotationSin != 0 || RotationCos != 4096; } }
    }

    // A negative fixed-point value has its top bits set, so the flag test must look at positive words
    // only. A positive word at 0x10000000 or above is a metadata flag, not a sampled value.
    static bool FlagWord(int value) { return value > 0 && (value & unchecked((int)0xF0000000)) != 0; }

    public static bool IsFlagWord(int value) { return FlagWord(value); }

    // A BTP0 pattern track: per frame, the texture and palette names the material switches to.
    public static FrameState PatternFrame(DqixAreaScenes.Pattern pattern, DqixAreaScenes.PatternTrack track, int frame)
    {
        if (pattern == null || track == null) return null;
        int at = ((frame % pattern.Frames) + pattern.Frames) % pattern.Frames;
        DqixAreaScenes.PatternKey key = track.Sample(at);
        FrameState state = new FrameState();
        state.Family = "BTP0"; state.Material = track.Material; state.Frame = at;
        state.Texture = key == null ? null : key.Texture;
        state.Applied = state.Texture != null;
        state.Rule = state.Applied ? "texture name selected by the pattern key" : "no pattern key at this frame";
        return state;
    }

    // A BTA0 (UV) or BMA0 (colour) track. The raw channel values are always reported. The UV transform is
    // only marked applied when the material's wrap mode is known, which this reader does not decode yet.
    public static FrameState MaterialFrame(DqixAreaScenes.MaterialTrack track, int frame, bool wrapKnown)
    {
        if (track == null) return null;
        int at = ((frame % track.Frames) + track.Frames) % track.Frames;
        FrameState state = new FrameState();
        state.Family = track.UV ? "BTA0" : "BMA0"; state.Material = track.Material; state.Frame = at;
        if (track.UV)
        {
            if (track.Channels.Length > 0 && track.Channels[0] != null) state.UScale = track.Channels[0][at];
            if (track.Channels.Length > 1 && track.Channels[1] != null) state.VScale = track.Channels[1][at];
            if (track.Channels.Length > 2 && track.Channels[2] != null)
            {
                // SRT0 rotation packs sin in the low 16 bits and cos in the high 16 bits, each 4096 = 1.0,
                // the same decode DqixModelRaster.ApplyMaterialAnimation uses. 0x10000000 is therefore sin 0,
                // cos 1.0: no rotation. It is a value, not a flag.
                int rotation = track.Channels[2][at];
                int sinRaw = rotation & 0xFFFF; if (sinRaw >= 0x8000) sinRaw -= 0x10000;
                int cosRaw = (rotation >> 16) & 0xFFFF; if (cosRaw >= 0x8000) cosRaw -= 0x10000;
                state.RotationSin = sinRaw;
                state.RotationCos = cosRaw;
            }
            if (track.Channels.Length > 3 && track.Channels[3] != null) state.UOffset = track.Channels[3][at];
            if (track.Channels.Length > 4 && track.Channels[4] != null) state.VOffset = track.Channels[4][at];
            state.Applied = wrapKnown;
            state.Rule = wrapKnown
                ? "UV transform applied on the sampled image, texels unchanged"
                : "the transform needs a wrap rule: the wrap mode is not decoded from the material record, so nothing is applied";
        }
        else
        {
            if (track.Channels.Length > 4 && track.Channels[4] != null) state.Alpha = track.Channels[4][at];
            state.Applied = true;
            state.Rule = "colour channel sampled; no texel change";
        }
        return state;
    }
}

public static class DqixNsbmd
{
    public const int MaxBytes = 16777216;
    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    static int U8(byte[] b, int p) { Need(p >= 0 && p < b.Length, "Read past " + b.Length + " bytes at " + p + "."); return b[p]; }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "Read past " + b.Length + " bytes at " + p + " (2-byte field)."); return b[p] | b[p + 1] << 8; }
    static int S16(byte[] b, int p) { return (short)U16(b, p); }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "Read past " + b.Length + " bytes at " + p + " (4-byte field)."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static string Ascii(byte[] b, int p, int width)
    {
        Need(p >= 0 && p <= b.Length - width, "Name field at " + p + " runs past " + b.Length + " bytes.");
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < width; i++)
        {
            byte value = b[p + i];
            if (value == 0) break;
            text.Append(value >= 32 && value < 127 ? (char)value : '?');
        }
        return text.ToString();
    }
    static float Fix(int value, int integerBits, int fractionBits)
    {
        return (float)(value / (double)(1 << fractionBits));
    }
    static float Fix32(int value) { return (float)(value / 4096.0); }

    // The Nitro dictionary (info_block): revision, count, a Patricia tree, one data section, and a
    // 16-byte name per entry. Offsets are relative to the dictionary's own base, which differs per
    // dictionary, so the base is passed in and used for every offset followed.
    public sealed class Dictionary
    {
        public int Base, Count, EntriesAt, NamesAt, EntrySize;
        public byte[] Bytes;
        public string[] Names;
        public uint[] Offsets;
    }

    static Dictionary ReadDictionary(byte[] b, int baseOffset, string what)
    {
        Dictionary dict = new Dictionary();
        dict.Base = baseOffset; dict.Bytes = b;
        Need(baseOffset >= 0 && baseOffset <= b.Length - 16, what + " dictionary at " + baseOffset + " leaves no header inside " + b.Length + " bytes.");
        dict.Count = U8(b, baseOffset + 1);
        Need(dict.Count > 0 && dict.Count <= 256, what + " dictionary at " + baseOffset + " declares " + dict.Count + " entries.");
        int tree = baseOffset + 0x0C;
        dict.EntrySize = U16(b, tree + 4 * dict.Count);
        Need(dict.EntrySize >= 2 && dict.EntrySize <= 64, what + " dictionary at " + baseOffset + " declares " + dict.EntrySize + "-byte entries.");
        dict.EntriesAt = tree + 4 * dict.Count + 4;
        Need(dict.EntriesAt + dict.EntrySize * dict.Count <= b.Length, what + " dictionary entry table ends past " + b.Length + " bytes.");
        dict.NamesAt = dict.EntriesAt + dict.EntrySize * dict.Count;
        dict.Offsets = new uint[dict.Count];
        dict.Names = new string[dict.Count];
        for (int i = 0; i < dict.Count; i++)
        {
            // Offset dictionaries store a u32 pointer per entry; texture and palette dictionaries
            // store their fixed-size records inline, so the entry itself is the record.
            dict.Offsets[i] = dict.EntrySize == 4 ? U32(b, dict.EntriesAt + i * dict.EntrySize) : 0;
            dict.Names[i] = Ascii(b, dict.NamesAt + i * 16, 16);
        }
        return dict;
    }

    // A model's file often carries no texels and its textures live in a sibling NSBTX (a map
    // archive stores B01M0500 geometry next to B01M05T1.nsbtx). Reading the model through this
    // entry point binds that sibling when it is unambiguous, and says nothing when it is not.
    // Public so a caller (and a test) can ask what the model still cannot draw.
    public static int MissingTextureCount(DqixNsbmdModel model)
    {
        int missing = 0;
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (String.IsNullOrEmpty(material.TextureName)) continue;
            if (model.FindTexture(material.TextureName) == null) missing++;
        }
        return missing;
    }

    public static DqixNsbmdModel ReadWithTextures(string path, string libraryRoot = null)
    {
        return ReadWithTextures(path, libraryRoot, System.Threading.CancellationToken.None);
    }

    public static DqixNsbmdModel ReadWithTextures(string path, string libraryRoot, System.Threading.CancellationToken token)
    {
        Need(!string.IsNullOrEmpty(path), "A model path is required.");
        token.ThrowIfCancellationRequested();
        byte[] bytes = File.ReadAllBytes(path);
        DqixNsbmdModel model = Read(bytes, path);
        AttachSiblingTextures(model, path, libraryRoot, token);
        return model;
    }

    // Bind the texels of a sibling NSBTX when the model's own TEX0 has none. The stem match is the
    // convention the archives use (name.nsbmd next to name.nsbtx); a single .nsbtx in the folder is
    // accepted only when no stem match exists, and anything else is left unbound rather than guessed.
    public static string AttachSiblingTextures(DqixNsbmdModel model, string path)
    {
        return AttachSiblingTextures(model, path, null);
    }

    // With a library root, a model whose folder holds no matching bank is bound by exact name from
    // the build-wide index instead of being left without texels. The folder rules stay first, so a
    // caller that passes no root keeps the sibling-only behaviour.
    public static string AttachSiblingTextures(DqixNsbmdModel model, string path, string libraryRoot)
    {
        return AttachSiblingTextures(model, path, libraryRoot, System.Threading.CancellationToken.None);
    }

    public static string AttachSiblingTextures(DqixNsbmdModel model, string path, string libraryRoot, System.Threading.CancellationToken token)
    {
        if (model == null || String.IsNullOrEmpty(path)) return null;
        // A bare relative name has no directory part until it is resolved against the working folder.
        path = Path.GetFullPath(path);
        token.ThrowIfCancellationRequested();
        // Presence of any texel is not the question: 242 retail models carry a TEX0 and still name
        // textures they do not embed. Resolve by name, and only give up when nothing is missing.
        if (model.Textures.Count > 0 && MissingTextureCount(model) == 0) return null;
        string directory = Path.GetDirectoryName(path);
        string chosen = null;
        if (!String.IsNullOrEmpty(directory) && Directory.Exists(directory))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            string exact = Path.Combine(directory, stem + ".nsbtx");
            chosen = File.Exists(exact) ? exact : null;
            if (chosen == null)
            {
                string[] candidates = Directory.GetFiles(directory, "*.nsbtx");
                if (candidates.Length == 1) chosen = candidates[0];
            }
        }
        if (chosen != null)
        {
            byte[] bytes = File.ReadAllBytes(chosen);
            int added = model.Textures.Count == 0
                ? DqixNsbtx.Attach(bytes, model, chosen)
                : DqixNsbtx.AttachMissing(bytes, model, chosen);
            if (added > 0)
            {
                model.SiblingTexture = Path.GetFileName(chosen);
                model.HasEmbeddedTextures = true;
            }
        }
        if (MissingTextureCount(model) == 0) return model.SiblingTexture;
        string zoneName = Path.GetFileNameWithoutExtension(path);
        DqixZoneBankIndex zones = DqixZoneBankIndex.Index(libraryRoot);
        // The game's own chain is a proved binding. When it exists for this model, the build-wide name
        // search must not run: it is a fallback for models the game does not place, not a second opinion.
        bool provedChain = zones != null && zones.HasChain(model, zoneName);
        if (zones != null && zones.Attach(model, zoneName, token) > 0)
        {
            string source = DqixZoneBankIndex.BankSourceOf(model);
            model.SiblingTexture = String.IsNullOrEmpty(source) ? "area bank chain" : source;
            if (MissingTextureCount(model) == 0) return model.SiblingTexture;
        }
        // A proved chain normally stops the name search. The one exception the owner allows: a name that
        // two or more banks carry with byte-identical data cannot pick a wrong picture, so it may bind and
        // is labelled with the copy count. A single copy elsewhere is still refused under a proved chain.
        DqixNsbtxLibrary library = DqixNsbtxLibrary.Index(libraryRoot);
        if (library == null || library.Attach(model, token, provedChain) <= 0) return model.SiblingTexture;
        if (String.IsNullOrEmpty(model.SiblingTexture)) model.SiblingTexture = "unique-name fallback";
        return model.SiblingTexture;
    }

    public static DqixNsbmdModel Read(byte[] bytes, string source)
    {
        return ReadCore(bytes, source, true);
    }

    // Reads model, node, shape, material, and SBC draw state without decoding TEX0. Used when the
    // loader only needs the render-script visibility state for a preview that already has textures.
    public static DqixNsbmdModel ReadGeometry(byte[] bytes, string source)
    {
        return ReadCore(bytes, source, false);
    }

    static DqixNsbmdModel ReadCore(byte[] bytes, string source, bool loadTextures)
    {
        Need(bytes != null, "Model bytes are null.");
        Need(bytes.Length >= 0x14 && bytes.Length <= MaxBytes, "Model size " + (bytes == null ? 0 : bytes.Length) + " is outside [20, " + MaxBytes + "].");
        string stamp = Encoding.ASCII.GetString(bytes, 0, 4);
        Need(stamp == "BMD0", "Signature \"" + stamp + "\" is not BMD0.");
        Need(U16(bytes, 4) == 0xFEFF, "Byte order mark at 4 is 0x" + U16(bytes, 4).ToString("X4") + ", expected 0xFEFF.");
        DqixNsbmdModel model = new DqixNsbmdModel();
        model.Source = source;
        model.Version = U16(bytes, 6);
        int headerSize = U16(bytes, 0x0C), sections = U16(bytes, 0x0E);
        Need(headerSize >= 0x10, "Header size " + headerSize + " at 12 is below 16.");
        Need(sections >= 1 && sections <= 2, "Section count " + sections + " at 14 is outside [1, 2].");
        int table = headerSize;
        Need(table + 4 * sections <= bytes.Length, "Section table at " + table + " runs past " + bytes.Length + " bytes.");
        int mdl = -1, tex = -1;
        for (int i = 0; i < sections; i++)
        {
            int offset = (int)U32(bytes, table + i * 4);
            Need(offset >= 0 && offset <= bytes.Length - 8, "Section " + i + " offset " + offset + " is outside the file.");
            string sectionStamp = Encoding.ASCII.GetString(bytes, offset, 4);
            if (sectionStamp == "MDL0") { Need(mdl < 0, "Duplicate MDL0 section at " + offset + "."); mdl = offset; }
            else if (sectionStamp == "TEX0") { Need(tex < 0, "Duplicate TEX0 section at " + offset + "."); tex = offset; }
            else throw new InvalidDataException("Section " + i + " at " + offset + " is \"" + sectionStamp + "\", not MDL0/TEX0.");
        }
        Need(mdl >= 0, "No MDL0 section in a BMD0 container.");
        ReadMdl(bytes, mdl, model);
        if (tex >= 0 && loadTextures)
        {
            model.HasEmbeddedTextures = true;
            ReadTex0(bytes, tex, model, source);
            foreach (DqixNsbmdTexture texture in model.Textures) texture.Provenance = "model TEX0";
        }
        return model;
    }

    static void ReadMdl(byte[] b, int mdl, DqixNsbmdModel model)
    {
        int size = (int)U32(b, mdl + 4);
        Need(size >= 0x18 && mdl + size <= b.Length, "MDL0 at " + mdl + " declares " + size + " bytes, past " + b.Length + ".");
        Dictionary models = ReadDictionary(b, mdl + 8, "MDL0");
        int modelOffset = (int)models.Offsets[0];
        Need(modelOffset >= 0 && mdl + modelOffset <= b.Length - 0x50, "Model 0 offset " + modelOffset + " from MDL0 " + mdl + " leaves no model header.");
        model.ModelName = models.Names[0];
        int m = mdl + modelOffset;
        int renderCommands = (int)U32(b, m + 0x04);
        int materialList = (int)U32(b, m + 0x08);
        int shapeDict = (int)U32(b, m + 0x0C);
        int nodeCount = U8(b, m + 0x17), materialCount = U8(b, m + 0x18), shapeCount = U8(b, m + 0x19);
        model.UpScale = Fix32((int)U32(b, m + 0x1C));
        for (int i = 0; i < 6; i++) model.Bounds[i] = Fix(S16(b, m + 0x2C + 2 * i), 3, 12) * model.UpScale;
        model.VertexCount = U16(b, m + 0x24);
        model.PolygonCount = U16(b, m + 0x26);
        model.TriangleCount = U16(b, m + 0x28);
        model.QuadCount = U16(b, m + 0x2A);
        Dictionary nodes = nodeCount > 0 ? ReadDictionary(b, m + 0x40, "Node") : null;
        if (nodes != null)
        {
            Need(nodes.Count == nodeCount, "Node dictionary at " + (m + 0x40) + " holds " + nodes.Count + " entries, model declares " + nodeCount + ".");
            int start = m + 0x40;
            for (int i = 0; i < nodes.Count; i++)
            {
                int at = start + (int)nodes.Offsets[i];
                DqixNsbmdNode node = new DqixNsbmdNode();
                node.Index = i; node.Name = nodes.Names[i];
                node.Flags = U16(b, at);
                int cursor = at + 4;
                if ((node.Flags & 1) == 0)
                {
                    node.Translation = new float[] { Fix32((int)U32(b, cursor)), Fix32((int)U32(b, cursor + 4)), Fix32((int)U32(b, cursor + 8)) };
                    cursor += 12;
                }
                if ((node.Flags & 2) == 0)
                {
                    if ((node.Flags & 8) != 0)
                    {
                        // Pivot rotation: bits 4-7 select one of nine sparse matrices, bits 8-10
                        // negate its 1, c and d entries, and two fx16 values give a and b.
                        int select = (node.Flags >> 4) & 15;
                        int neg = (node.Flags >> 8) & 15;
                        Need(select <= 8, "Pivot rotation form " + select + " at node " + i + " is unsupported.");
                        float a = Fix(S16(b, cursor), 0, 12);
                        float pv = Fix(S16(b, cursor + 2), 0, 12);
                        float o = (neg & 1) == 0 ? 1f : -1f;
                        float c = (neg & 2) == 0 ? pv : -pv;
                        float d = (neg & 4) == 0 ? a : -a;
                        switch (select)
                        {
                            case 0: node.Rotation = new float[] { o, 0, 0, 0, a, c, 0, pv, d }; break;
                            case 1: node.Rotation = new float[] { 0, a, c, o, 0, 0, 0, pv, d }; break;
                            case 2: node.Rotation = new float[] { 0, a, c, 0, pv, d, o, 0, 0 }; break;
                            case 3: node.Rotation = new float[] { 0, o, 0, a, 0, c, pv, 0, d }; break;
                            case 4: node.Rotation = new float[] { a, 0, c, 0, o, 0, pv, 0, d }; break;
                            case 5: node.Rotation = new float[] { a, 0, c, pv, 0, d, 0, o, 0 }; break;
                            case 6: node.Rotation = new float[] { 0, 0, o, a, c, 0, pv, d, 0 }; break;
                            case 7: node.Rotation = new float[] { a, c, 0, 0, 0, o, pv, d, 0 }; break;
                            default: node.Rotation = new float[] { a, c, 0, pv, d, 0, 0, 0, o }; break;
                        }
                        cursor += 4;
                    }
                    else
                    {
                        float m0 = Fix(S16(b, at + 2), 0, 12);
                        float[] rest = new float[8];
                        for (int k = 0; k < 8; k++) rest[k] = Fix(S16(b, cursor + k * 2), 0, 12);
                        // m0..m8 are stored column-major; export them row-major.
                        node.Rotation = new float[] { m0, rest[2], rest[5], rest[0], rest[3], rest[6], rest[1], rest[4], rest[7] };
                        cursor += 16;
                    }
                }
                if ((node.Flags & 4) == 0)
                {
                    node.Scale = new float[] { Fix32((int)U32(b, cursor)), Fix32((int)U32(b, cursor + 4)), Fix32((int)U32(b, cursor + 8)) };
                }
                model.Nodes.Add(node);
            }
        }
        model.InverseBindOffset = (int)U32(b, m + 0x10);
        int modelSize = (int)U32(b, m);
        ReadShapes(b, m, shapeDict, shapeCount, model);
        ReadMaterials(b, m, materialList, materialCount, model);
        if (renderCommands > 0)
        {
            Need(renderCommands > 0 && m + renderCommands < b.Length, "Render commands at " + (m + renderCommands) + " leave the file.");
            int limit = modelSize > 0 && m + modelSize <= b.Length ? m + modelSize : b.Length;
            ReadRenderCommands(b, m, m + renderCommands, limit, model);
            List<int> binds = new List<int>();
            foreach (DqixNsbmdSkin skin in model.Skins) skin.CollectBinds(binds);
            foreach (DqixNsbmdShape restoredShape in model.Shapes)
                foreach (DqixSkinExpression restored in restoredShape.Restored.Values)
                    if (restored != null) restored.CollectBinds(binds);
            foreach (int index in binds) EnsureInverseBind(b, m, model, index);
            int skinned = 0;
            foreach (DqixNsbmdShape shape in model.Shapes) if (model.Skins.Exists(delegate(DqixNsbmdSkin skin) { return skin.MeshIndex == shape.Index; })) skinned++;
            model.UnskinnedShapeCount = model.Shapes.Count - skinned;
        }
    }

    static void ReadShapes(byte[] b, int m, int shapeDictOffset, int shapeCount, DqixNsbmdModel model)
    {
        if (shapeCount == 0) return;
        Dictionary shapes = ReadDictionary(b, m + shapeDictOffset, "Shape");
        Need(shapes.Count == shapeCount, "Shape dictionary at " + (m + shapeDictOffset) + " holds " + shapes.Count + " entries, model declares " + shapeCount + ".");
        int start = m + shapeDictOffset;
        for (int i = 0; i < shapes.Count; i++)
        {
            int at = start + (int)shapes.Offsets[i];
            int recordSize = U16(b, at + 2);
            Need(recordSize >= 0x10, "Shape " + i + " record at " + at + " declares " + recordSize + " bytes.");
            int commands = (int)U32(b, at + 8), commandBytes = (int)U32(b, at + 0x0C);
            Need(commands > 0 && commandBytes > 0, "Shape " + i + " has no command list (offset " + commands + ", size " + commandBytes + ").");
            int list = at + commands;
            Need(list >= 0 && list <= b.Length - commandBytes, "Shape " + i + " command list at " + list + " claims " + commandBytes + " bytes past " + b.Length + ".");
            DqixNsbmdShape shape = new DqixNsbmdShape();
            shape.Index = i; shape.Name = shapes.Names[i];
            ReadPrimitives(b, list, commandBytes, shape);
            model.Shapes.Add(shape);
        }
    }

    // The GXFIFO packing the retail files use: one word of four opcodes, then each opcode's
    // parameters in opcode order, four bytes each, with no per-command padding.
    static int CommandParameterCount(int opcode)
    {
        switch (opcode)
        {
            case 0x00: return 0;
            case 0x14: return 1;
            case 0x1B: return 3;
            case 0x40: return 1;
            case 0x41: return 0;
            case 0x20: return 1;
            case 0x21: return 1;
            case 0x22: return 1;
            case 0x23: return 2;
            case 0x24: return 1;
            case 0x25: case 0x26: case 0x27: return 1;
            case 0x28: return 1;
            default: return -1;
        }
    }

    static void ReadPrimitives(byte[] b, int list, int length, DqixNsbmdShape shape)
    {
        int end = list + length;
        int position = list;
        float[] vertex = new float[] { 0, 0, 0 };
        float[] normal = null;
        float[] uv = null;
        float[] colour = null;
        int gpuSlot = -1;
        float[] gpuScale = new float[] { 1, 1, 1 };
        List<int> run = new List<int>();
        int primitive = -1;
        int highest = 0;
        while (position < end)
        {
            Need(position + 4 <= end, "Shape command group at " + position + " has no four opcode bytes inside its " + length + "-byte list.");
            int[] opcodes = new int[] { b[position], b[position + 1], b[position + 2], b[position + 3] };
            position += 4;
            foreach (int opcode in opcodes)
            {
                int count = CommandParameterCount(opcode);
                Need(count >= 0, "Shape command 0x" + opcode.ToString("X2") + " at " + (position - 4) + " is not a shape opcode.");
                Need(position + count * 4 <= end, "Shape command 0x" + opcode.ToString("X2") + " at " + position + " needs " + count + " parameter(s) past the list end " + end + ".");
                switch (opcode)
                {
                    case 0x14:
                    {
                        gpuSlot = (int)(U32(b, position) & 31);
                        shape.RestoreSlots.Add(gpuSlot);
                        gpuScale = new float[] { 1, 1, 1 };
                        break;
                    }
                    case 0x1B:
                    {
                        gpuScale = new float[] {
                            gpuScale[0] * Fix32((int)U32(b, position)),
                            gpuScale[1] * Fix32((int)U32(b, position + 4)),
                            gpuScale[2] * Fix32((int)U32(b, position + 8)) };
                        break;
                    }
                    case 0x40:
                        primitive = (int)(U32(b, position) & 3);
                        break;
                    case 0x41:
                        EmitRun(shape, run, primitive);
                        run.Clear();
                        primitive = -1;
                        break;
                    case 0x23:
                    {
                        vertex = new float[] { Fix(S16(b, position), 3, 12), Fix(S16(b, position + 2), 3, 12), Fix(S16(b, position + 4), 3, 12) };
                        break;
                    }
                    case 0x24:
                    {
                        uint p = U32(b, position);
                        vertex = new float[] { Fix10((int)(p & 1023)), Fix10((int)((p >> 10) & 1023)), Fix10((int)((p >> 20) & 1023)) };
                        break;
                    }
                    case 0x25: case 0x26: case 0x27:
                    {
                        float x = Fix(S16(b, position), 3, 12), y = Fix(S16(b, position + 2), 3, 12);
                        if (opcode == 0x25) vertex = new float[] { x, y, vertex[2] };
                        else if (opcode == 0x26) vertex = new float[] { x, vertex[1], y };
                        else vertex = new float[] { vertex[0], x, y };
                        break;
                    }
                    case 0x28:
                    {
                        uint p = U32(b, position);
                        vertex = new float[] {
                            vertex[0] + Fix((int)(p & 1023), 0, 9) / 8,
                            vertex[1] + Fix((int)((p >> 10) & 1023), 0, 9) / 8,
                            vertex[2] + Fix((int)((p >> 20) & 1023), 0, 9) / 8 };
                        break;
                    }
                    case 0x21:
                    {
                        uint p = U32(b, position);
                        normal = new float[] { Fix9((int)(p & 1023)), Fix9((int)((p >> 10) & 1023)), Fix9((int)((p >> 20) & 1023)) };
                        break;
                    }
                    case 0x22:
                    {
                        uint p = U32(b, position);
                        uv = new float[] { ((short)(p & 0xFFFF)) / 16.0f, ((short)((p >> 16) & 0xFFFF)) / 16.0f };
                        break;
                    }
                    case 0x20:
                    {
                        uint p = U32(b, position);
                        colour = new float[] { (p & 31) / 31.0f, ((p >> 5) & 31) / 31.0f, ((p >> 10) & 31) / 31.0f };
                        break;
                    }
                }
                if (opcode == 0x23 || opcode == 0x24 || opcode == 0x25 || opcode == 0x26 || opcode == 0x27 || opcode == 0x28)
                {
                    shape.Positions.Add(new float[] { vertex[0], vertex[1], vertex[2] });
                    shape.Normals.Add(normal == null ? new float[] { 0, 1, 0 } : normal);
                    shape.Texcoords.Add(uv == null ? new float[] { 0, 0 } : uv);
                    shape.TexcoordPresent.Add(uv != null);
                    shape.Colors.Add(colour == null ? new float[] { 1, 1, 1 } : colour);
                    shape.VertexSlots.Add(gpuSlot);
                    shape.VertexScales.Add(new float[] { gpuScale[0], gpuScale[1], gpuScale[2] });
                    run.Add(highest++);
                }
                position += count * 4;
            }
        }
        if (run.Count > 0) EmitRun(shape, run, primitive);
        Need(shape.Positions.Count == highest, "Shape vertex bookkeeping is inconsistent (" + shape.Positions.Count + " stored, " + highest + " emitted).");
    }

    static float Fix9(int value) { int v = value & 1023; if ((v & 512) != 0) v -= 1024; return Fix(v, 0, 9); }
    static float Fix10(int value) { int v = value & 1023; if ((v & 512) != 0) v -= 1024; return Fix(v, 3, 6); }

    // The four primitive types and their index patterns, as the GPU builds them. A strip swaps the
    // winding of every odd triangle, and a quad strip advances by two vertices per quad.
    static void EmitRun(DqixNsbmdShape shape, List<int> run, int primitive)
    {
        if (run.Count < 3 || primitive < 0) return;
        shape.PrimitiveCount++;
        if (primitive == 0)
        {
            for (int i = 0; i + 2 < run.Count; i += 3) { shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]); }
        }
        else if (primitive == 1)
        {
            for (int i = 0; i + 3 < run.Count; i += 4)
            {
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]);
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 2]); shape.Triangles.Add(run[i + 3]);
            }
        }
        else if (primitive == 2)
        {
            for (int i = 0; i + 2 < run.Count; i++)
            {
                if ((i & 1) == 0) { shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]); }
                else { shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 2]); }
            }
        }
        else
        {
            for (int i = 0; i + 3 < run.Count; i += 2)
            {
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 3]);
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 3]); shape.Triangles.Add(run[i + 2]);
            }
        }
    }

    static void ReadMaterials(byte[] b, int m, int materialListOffset, int materialCount, DqixNsbmdModel model)
    {
        if (materialCount == 0 || materialListOffset == 0) return;
        int list = m + materialListOffset;
        Dictionary materials = ReadDictionary(b, list + 4, "Material");
        Need(materials.Count == materialCount, "Material dictionary at " + (list + 4) + " holds " + materials.Count + " entries, model declares " + materialCount + ".");
        int start = list + 4;
        for (int i = 0; i < materials.Count; i++)
        {
            int at = list + (int)materials.Offsets[i];
            DqixNsbmdMaterial material = new DqixNsbmdMaterial();
            material.Index = i; material.Name = materials.Names[i];
            int recordSize = U16(b, at + 2);
            Need(recordSize >= 0x2C, "Material " + i + " at " + at + " declares " + recordSize + " bytes, below the 0x2C base.");
            Need(at + recordSize <= b.Length, "Material " + i + " at " + at + " runs past " + b.Length + " bytes.");
            material.DiffuseAmbient = U32(b, at + 0x04);
            material.SpecularEmission = U32(b, at + 0x08);
            material.PolygonAttr = U32(b, at + 0x0C);
            material.TextureParameters = U32(b, at + 0x14);
            material.TextureMask = U32(b, at + 0x18);
            material.PaletteBase = U16(b, at + 0x1C);
            model.Materials.Add(material);
        }
        // The pairing dictionaries are inverted: each texture or palette name lists the material
        // indices that use it. Names live here, not in the material record.
        int texturePairing = U16(b, list);
        int palettePairing = U16(b, list + 2);
        if (texturePairing != 0) Pair(b, list, texturePairing, model, true);
        if (palettePairing != 0) Pair(b, list, palettePairing, model, false);
    }

    static void Pair(byte[] b, int list, int dictionaryOffset, DqixNsbmdModel model, bool texture)
    {
        Need(dictionaryOffset >= 0 && list + dictionaryOffset <= b.Length - 8, "Pairing dictionary offset " + dictionaryOffset + " is outside the file.");
        int at = list + dictionaryOffset;
        int count = U8(b, at + 1);
        // A zero-entry pairing dictionary is a legal Nitro dictionary, not damage: it means the
        // materials take no texture (or palette) name. Four flat-coloured models here carry 16
        // bytes at this offset, and the next structure starts exactly 16 bytes later. The block
        // must still hold the fixed part, and a non-zero count that does not fit the block stays
        // suspect: a wrong pass there would be worse than a named refusal.
        if (count == 0)
        {
            Need(U16(b, at + 2) >= 16, "Pairing dictionary at " + at + " declares 0 entries and " + U16(b, at + 2) + " bytes.");
            return;
        }
        Need(count <= 256, "Pairing dictionary at " + at + " declares " + count + " entries.");
        Dictionary dictionary = ReadDictionary(b, at, "Pairing");
        Need(dictionary.Count == count, "Pairing dictionary at " + at + " disagrees with its own count.");
        int entriesAt = dictionary.EntriesAt;
        int namesAt = dictionary.NamesAt;
        for (int i = 0; i < count; i++)
        {
            int entry = entriesAt + i * dictionary.EntrySize;
            int listOffset = U16(b, entry);
            int indices = U8(b, entry + 2);
            string name = Ascii(b, namesAt + i * 16, 16);
            for (int k = 0; k < indices; k++)
            {
                int indexPosition = list + listOffset + k;
                Need(indexPosition < b.Length, "Pairing index at " + indexPosition + " is outside " + b.Length + " bytes.");
                int material = b[indexPosition];
                Need(material < model.Materials.Count, "Pairing lists material " + material + " but the model has " + model.Materials.Count + ".");
                if (texture) model.Materials[material].TextureName = name;
                else model.Materials[material].PaletteName = name;
            }
        }
    }

    // SBC (the render command list) is where the runtime draws: bind a material, draw a shape. The
    // pairing it establishes is the only place shape-to-material is recorded, so the export uses it.
    // The render script is what binds geometry to bones: 0x06 composes a bone's local-to-world
    // matrix and can load/store a matrix stack slot, 0x09 blends several of those with inverse bind
    // matrices (the NODEMIX case), and 0x05 draws a mesh with whatever matrix is current. Recording
    // the symbols instead of the file's rest numbers lets a posed frame rebuild the same matrix from
    // the clip. A command this reader does not know stops the walk and is counted, never guessed.
    static void ReadRenderCommands(byte[] b, int m, int at, int limit, DqixNsbmdModel model)
    {
        int cursor = at, material = -1, guard = 0;
        int currentNode = -1;
        bool currentNodeVisible = true;
        int up = (int)U32(b, m + 0x1C), down = (int)U32(b, m + 0x20);
        DqixNsbmdSkin current = null;
        DqixNsbmdSkin[] stack = new DqixNsbmdSkin[256];
        // The runtime hands the script a matrix stack already filled with every bone's matrix, so a
        // skin command can name a slot by bone index without the script ever storing one. Retail
        // blends do exactly that (slots 10 and 12 for inverse binds 10 and 12 in one model here).
        for (int i = 0; i < stack.Length && i < model.Nodes.Count; i++)
            stack[i] = new DqixNsbmdSkin { Expression = new DqixSkinBone { Bone = i } };
        while (cursor < limit && guard++ < 65536)
        {
            int opcode = U8(b, cursor++);
            int command = opcode & 31;
            if (command == 1) break;
            if (command == 0) continue;
            if (command == 4) { material = U8(b, cursor); cursor += 1; }
            else if (command == 5)
            {
                int shape = U8(b, cursor); cursor += 1;
                DqixNsbmdDraw draw = new DqixNsbmdDraw();
                draw.Ordinal = model.RenderDraws.Count; draw.ShapeIndex = shape; draw.MaterialIndex = material;
                draw.NodeIndex = currentNode; draw.Visible = currentNodeVisible;
                model.RenderDraws.Add(draw);
                if (shape < model.Shapes.Count && material >= 0 && material < model.Materials.Count) model.Shapes[shape].MaterialIndex = material;
                if (shape < model.Shapes.Count)
                {
                    DqixNsbmdShape drawn = model.Shapes[shape];
                    foreach (int slot in drawn.RestoreSlots)
                        drawn.Restored[slot] = slot >= 0 && slot < stack.Length && stack[slot] != null ? stack[slot].Expression : null;
                }
                if (current != null && shape < model.Shapes.Count)
                {
                    DqixNsbmdSkin skin = current.Copy(); skin.MeshIndex = shape; model.Skins.Add(skin);
                }
            }
            else if (command == 2)
            {
                // NODE command: lower bit 1 displays the node and its shapes; 0 suppresses drawing
                // the shapes on this node. Children stay independent; parent transforms are kept.
                Need(cursor + 2 <= limit, "Render script node command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int node = U8(b, cursor);
                int visibility = U8(b, cursor + 1);
                cursor += 2;
                currentNode = node;
                currentNodeVisible = (visibility & 1) != 0;
            }
            else if (command == 3)
            {
                int slot = U8(b, cursor); cursor += 1;
                Need(slot < stack.Length, "Render script loads matrix stack slot " + slot + " of " + stack.Length + ".");
                current = stack[slot];
            }
            else if (command == 6)
            {
                Need(cursor + 3 <= limit, "Render script bone command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int bone = U8(b, cursor), parent = U8(b, cursor + 1);
                cursor += 3;
                // The two optional slots are stored before they are loaded, which the retail scripts
                // prove: 0x66 on bone 12 names slot 14 first (its result) and slot 2 second (the
                // parent matrix to multiply), and a later skin command reads slot 14 expecting
                // bone 12's matrix there. Reading them in the other order left slot 14 empty.
                int storeSlot = -1;
                if ((opcode & 0x40) != 0 && (opcode & 0x20) != 0) { storeSlot = U8(b, cursor); cursor += 2; }
                else if ((opcode & 0x20) != 0) { storeSlot = U8(b, cursor); cursor += 1; }
                else if ((opcode & 0x40) != 0) cursor += 1;
                current = new DqixNsbmdSkin();
                current.Expression = new DqixSkinBone { Bone = bone };
                if (storeSlot >= 0)
                {
                    Need(storeSlot < stack.Length, "Render script stores matrix stack slot " + storeSlot + " of " + stack.Length + ".");
                    stack[storeSlot] = current;
                }
                if (bone < model.Nodes.Count && parent < model.Nodes.Count) model.Nodes[bone].Parent = parent;
            }
            else if (command == 7) cursor += (opcode & 0x40) != 0 ? 2 : 1;
            else if (command == 8) cursor += 1;
            else if (command == 9)
            {
                Need(cursor + 2 <= limit, "Render script skin command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int store = U8(b, cursor), terms = U8(b, cursor + 1);
                cursor += 2;
                Need(cursor + terms * 3 <= limit, "Render script skin command declares " + terms + " term(s) past the script end " + limit + ".");
                bool usable = terms >= 1 && terms <= 16;
                DqixSkinExpression[] parts = new DqixSkinExpression[terms];
                int[] binds = new int[terms];
                float[] weights = new float[terms];
                for (int i = 0; i < terms; i++)
                {
                    int slot = U8(b, cursor), bind = U8(b, cursor + 1), weight = U8(b, cursor + 2);
                    cursor += 3;
                    DqixNsbmdSkin term = slot < stack.Length ? stack[slot] : null;
                    if (term == null || term.Expression == null)
                    {
                        usable = false;
                        if (model.SkinFailure == null) model.SkinFailure = "skin at " + (cursor - 3) + ": matrix slot " + slot + " is empty (terms " + terms + ", bones " + model.Nodes.Count + ")";
                    }
                    else { parts[i] = term.Expression; binds[i] = bind; weights[i] = weight / 256f; }
                }
                if (!usable) { model.SkinUnsupported++; current = null; }
                else
                {
                    DqixSkinBlend blend = new DqixSkinBlend();
                    blend.Terms = parts; blend.Binds = binds; blend.Weights = weights;
                    model.MaxInfluences = Math.Max(model.MaxInfluences, terms);
                    current = new DqixNsbmdSkin();
                    current.Expression = blend;
                }
                if (store < stack.Length) stack[store] = current;
            }
            else if (command == 0x0B)
            {
                if (current != null && current.Expression != null)
                {
                    DqixNsbmdSkin scaled = current.Copy();
                    scaled.Expression = new DqixSkinScaled { Inner = current.Expression, Scale = (opcode == 0x2B ? down : up) / 4096f };
                    current = scaled;
                }
            }
            else if (command == 0x0C || command == 0x0D) cursor += 2;
            else { model.UnsupportedRenderCommands++; break; }
        }
        foreach (DqixNsbmdSkin skin in model.Skins) if (skin.Mixed) model.MixedSkinCount++; else model.SingleSkinCount++;
    }

    // An inverse bind matrix is 12 num(1.19.12) words in column-major order for a 3x4 block (the
    // fourth row of the 4x4 is (0 0 0 1) and is not stored). Only the indices a render script
    // actually references are read, so an unknown record count costs nothing.
    static void EnsureInverseBind(byte[] b, int m, DqixNsbmdModel model, int index)
    {
        Need(index >= 0 && index < 256, "Inverse bind index " + index + " is outside [0, 256].");
        while (model.InverseBinds.Count <= index) model.InverseBinds.Add(null);
        if (model.InverseBinds[index] != null) return;
        Need(model.InverseBindOffset > 0, "A render script references inverse bind matrix " + index + " but the model declares none.");
        int at = m + model.InverseBindOffset + index * 84;
        Need(at >= 0 && at + 48 <= b.Length, "Inverse bind matrix " + index + " at " + at + " leaves " + b.Length + " bytes.");
        float[] values = new float[12];
        for (int i = 0; i < 12; i++) values[i] = unchecked((int)U32(b, at + 4 * i)) / 4096f;
        model.InverseBinds[index] = values;
    }

    // TEX0: dictionaries of textures and palettes plus the texel block they index. This decodes
    // every format the DS hardware has, including the 4x4 compressed one, into RGBA so an export
    // carries the texels instead of a pointer into the ROM.
    public static void ReadTex0(byte[] b, int tex, DqixNsbmdModel model, string source)
    {
        ReadTex0(b, tex, model, source, true);
    }

    // decode false reads the dictionary and the palettes but leaves the texels undecoded, which is what a
    // bank cache wants: the same bank is decoded once per (name, palette) and not per model.
    public static void ReadTex0(byte[] b, int tex, DqixNsbmdModel model, string source, bool decode)
    {
        List<DqixNsbmdTexture> textures = model.Textures;
        int size = (int)U32(b, tex + 4);
        Need(size >= 0x3C && tex + size <= b.Length, "TEX0 at " + tex + " declares " + size + " bytes, past " + b.Length + ".");
        int dictionaryOffset = U16(b, tex + 0x0E);
        int texelBlock = (int)U32(b, tex + 0x14);
        int paletteBlock = (int)U32(b, tex + 0x38);
        int paletteDictionaryOffset = (int)U32(b, tex + 0x34);
        Need(dictionaryOffset > 0 && tex + dictionaryOffset <= b.Length - 8, "Texture dictionary offset " + dictionaryOffset + " at " + (tex + 0x0E) + " is outside the file.");
        Dictionary dictionary = ReadDictionary(b, tex + dictionaryOffset, "Texture");
        List<string> paletteNames = new List<string>();
        List<int[]> paletteEntries = ReadPalettes(b, tex, paletteBlock, paletteDictionaryOffset, paletteNames);
        model.Palettes.Clear();
        model.Palettes.AddRange(paletteEntries);
        model.PaletteNames.Clear();
        model.PaletteNames.AddRange(paletteNames);
        model.TexelBlock = tex + paletteBlock;
        Need(dictionary.EntrySize == 8, "Texture dictionary at " + (tex + dictionaryOffset) + " declares " + dictionary.EntrySize + "-byte entries, expected the 8-byte record.");
        for (int i = 0; i < dictionary.Count; i++)
        {
            int record = dictionary.EntriesAt + i * dictionary.EntrySize;
            uint parameters = U32(b, record);
            DqixNsbmdTexture texture = new DqixNsbmdTexture();
            texture.Index = i; texture.Name = dictionary.Names[i];
            texture.Parameters = parameters;
            uint originalSize = U32(b, record + 4);
            texture.OriginalWidth = (int)(originalSize & 2047);
            texture.OriginalHeight = (int)((originalSize >> 11) & 2047);
            texture.Format = (int)((parameters >> 26) & 7);
            texture.Width = 8 << (int)((parameters >> 20) & 7);
            texture.Height = 8 << (int)((parameters >> 23) & 7);
            int offset = (int)((parameters & 0xFFFF) << 3);
            texture.DataOffset = tex + texelBlock + offset;
            Need(texture.DataOffset >= 0 && texture.DataOffset <= b.Length, "Texture \"" + texture.Name + "\" data offset " + texture.DataOffset + " is outside the file.");
            // A texture names no palette of its own: the material that binds it does, through
            // PLTT_BASE. Decode with that palette so the export carries the colours the game
            // shows, and keep the index so a caller can repaint for a different material.
            texture.PaletteCount = paletteEntries.Count;
            texture.PaletteIndex = PaletteFor(model, texture);
            if (decode) texture.Rgba = DecodeTexels(b, texture, paletteEntries, tex + paletteBlock, texture.PaletteIndex);
            textures.Add(texture);
        }
    }

    // Which palette a texture is decoded with. The material pairing dictionary names both the
    // texture and the palette, and that name is the binding: one texel block plus several palettes
    // is how the game ships colour variants. PLTT_BASE is not the selector here - it is a VRAM
    // palette slot and is zero on all 15,362 retail materials measured - so it is reported, not used.
    // The palette a name refers to, or -1. Kept public so the rule can be held to a test without
    // rebuilding a whole TEX0 container.
    public static int PaletteIndexOf(DqixNsbmdModel model, string paletteName)
    {
        if (model == null || String.IsNullOrEmpty(paletteName)) return -1;
        for (int i = 0; i < model.PaletteNames.Count; i++)
            if (String.Equals(model.PaletteNames[i], paletteName, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public static int PaletteFor(DqixNsbmdModel model, DqixNsbmdTexture texture)
    {
        int chosen = 0, chosenByName = -1;
        bool named = false;
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (!String.Equals(material.TextureName, texture.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (String.IsNullOrEmpty(material.PaletteName)) continue;
            int index = PaletteIndexOf(model, material.PaletteName);
            if (index < 0) { model.PaletteConflict++; continue; }
            named = true;
            if (chosenByName < 0) { chosen = index; chosenByName = index; }
            else if (index != chosen) model.PaletteConflict++;
        }
        if (named && chosen > 0) model.PaletteBound++;
        texture.PaletteIndex = chosen;
        return chosen;
    }

    // Repaint one texture with another palette from the same TEX0, without reparsing the model.
    public static byte[] DecodeTexture(byte[] bytes, DqixNsbmdModel model, int textureIndex, int paletteIndex)
    {
        Need(model != null && textureIndex >= 0 && textureIndex < model.Textures.Count, "Texture " + textureIndex + " is outside the model's " + (model == null ? 0 : model.Textures.Count) + ".");
        Need(paletteIndex >= 0, "Palette index " + paletteIndex + " is negative.");
        Need(paletteIndex < model.Palettes.Count, "Palette index " + paletteIndex + " is outside the " + model.Palettes.Count + " palettes.");
        return DecodeTexels(bytes, model.Textures[textureIndex], model.Palettes, model.TexelBlock, paletteIndex);
    }

    static List<int[]> ReadPalettes(byte[] b, int tex, int paletteBlock, int dictionaryOffset, List<string> names)
    {
        List<int[]> palettes = new List<int[]>();
        if (dictionaryOffset == 0) return palettes;
        Need(dictionaryOffset > 0 && tex + dictionaryOffset <= b.Length - 8, "Palette dictionary offset " + dictionaryOffset + " is outside the file.");
        Dictionary dictionary = ReadDictionary(b, tex + dictionaryOffset, "Palette");
        Need(dictionary.EntrySize == 4, "Palette dictionary at " + (tex + dictionaryOffset) + " declares " + dictionary.EntrySize + "-byte entries, expected the 4-byte record.");
        Need(paletteBlock >= 0, "Palette data offset " + paletteBlock + " is outside the file.");
        for (int i = 0; i < dictionary.Count; i++)
        {
            // Palette dictionary record offsets are in 8-byte units from the TEX0 palette data
            // block (TEX0+0x38), not from the TEX0 header; e.g. d_h030a.nsbtx has its first
            // palette record 0 with the palette block at TEX0+0x890.
            int record = dictionary.EntriesAt + i * dictionary.EntrySize;
            int offset = paletteBlock + (U16(b, record) << 3);
            int[] entries = new int[256];
            for (int k = 0; k < 256; k++)
            {
                int at = tex + offset + k * 2;
                if (at > b.Length - 2) break;
                int value = U16(b, at);
                entries[k] = ((value & 31) << 3) << 16 | ((value >> 5 & 31) << 3) << 8 | ((value >> 10 & 31) << 3) | (value == 0 ? 0 : unchecked((int)0xFF000000));
            }
            palettes.Add(entries);
            names.Add(dictionary.Names[i]);
        }
        return palettes;
    }

    public static byte[] DecodeTexels(byte[] b, DqixNsbmdTexture texture, List<int[]> palettes, int texelBlock, int paletteIndex)
    {
        int width = texture.Width, height = texture.Height;
        byte[] rgba = new byte[width * height * 4];
        int[] palette = palettes.Count == 0 ? null : palettes[Math.Max(0, Math.Min(paletteIndex, palettes.Count - 1))];
        int cursor = texture.DataOffset;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = 0, texelAlpha = -1;
                switch (texture.Format)
                {
                    case 2:
                    {
                        int at = cursor + (y * width + x) / 4;
                        Need(at < b.Length, "PLTT4 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = (b[at] >> (2 * (x & 3))) & 3;
                        break;
                    }
                    case 3:
                    {
                        int at = cursor + (y * width + x) / 2;
                        Need(at < b.Length, "PLTT16 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = (b[at] >> (4 * (x & 1))) & 15;
                        break;
                    }
                    case 4:
                    {
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "PLTT256 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = b[at];
                        break;
                    }
                    case 1:
                    {
                        // A3I5: five palette bits and a 3-bit alpha the hardware expands as a*4 + a/2.
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "A3I5 texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = b[at];
                        index = value & 31;
                        int a3 = (value >> 5) & 7;
                        texelAlpha = a3 * 4 + a3 / 2;
                        break;
                    }
                    case 6:
                    {
                        // A5I3: three palette bits and a 5-bit alpha.
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "A5I3 texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = b[at];
                        index = value & 7;
                        texelAlpha = ((value >> 3) & 31) * 255 / 31;
                        break;
                    }
                    case 7:
                    {
                        int at = cursor + (y * width + x) * 2;
                        Need(at <= b.Length - 2, "DIRECT texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = U16(b, at);
                        index = -1;
                        rgba[(y * width + x) * 4 + 0] = (byte)((value & 31) << 3);
                        rgba[(y * width + x) * 4 + 1] = (byte)((value >> 5 & 31) << 3);
                        rgba[(y * width + x) * 4 + 2] = (byte)((value >> 10 & 31) << 3);
                        rgba[(y * width + x) * 4 + 3] = (byte)((value & 0x8000) != 0 ? 255 : 0);
                        continue;
                    }
                    case 5:
                    {
                        int block = (width / 4) * (y / 4) + (x / 4);
                        int texelWord = cursor + block * 4;
                        int indexWord = texelBlock + block * 2;
                        Need(texelWord <= b.Length - 4 && indexWord <= b.Length - 2, "Compressed texel block " + block + " at " + texelWord + "/" + indexWord + " is outside " + b.Length + " bytes.");
                        uint word = (uint)(b[texelWord] | b[texelWord + 1] << 8 | b[texelWord + 2] << 16 | b[texelWord + 3] << 24);
                        int bits = (int)((word >> (2 * (4 * (y & 3) + (x & 3)))) & 3);
                        int info = U16(b, indexWord);
                        int mode = (info >> 14) & 3;
                        int baseIndex = (info & 0x3FFF) * 2;
                        int c0 = Palette(palette, baseIndex), c1 = Palette(palette, baseIndex + 1);
                        if (mode == 0)
                        {
                            // Mode 0 texel 3 is the transparent slot the hardware blends away.
                            if (bits == 3) continue;
                            int only = bits == 0 ? c0 : bits == 1 ? c1 : Palette(palette, baseIndex + 2);
                            rgba[(y * width + x) * 4 + 0] = (byte)((only >> 16) & 255);
                            rgba[(y * width + x) * 4 + 1] = (byte)((only >> 8) & 255);
                            rgba[(y * width + x) * 4 + 2] = (byte)(only & 255);
                            rgba[(y * width + x) * 4 + 3] = (byte)((only >> 24) & 255);
                            continue;
                        }
                        int colour;
                        if (bits == 0) colour = c0;
                        else if (mode == 1) colour = bits == 1 ? c1 : Blend(c0, c1, 3, 5);
                        else if (mode == 2) colour = bits == 1 ? c1 : bits == 2 ? Palette(palette, baseIndex + 2) : Palette(palette, baseIndex + 3);
                        else colour = bits == 1 ? c1 : Blend(c0, c1, bits == 2 ? 5 : 3, bits == 2 ? 3 : 5);
                        rgba[(y * width + x) * 4 + 0] = (byte)((colour >> 16) & 255);
                        rgba[(y * width + x) * 4 + 1] = (byte)((colour >> 8) & 255);
                        rgba[(y * width + x) * 4 + 2] = (byte)(colour & 255);
                        rgba[(y * width + x) * 4 + 3] = (byte)((colour >> 24) & 255);
                        continue;
                    }
                    default:
                        throw new InvalidDataException("Texture \"" + texture.Name + "\" uses format " + texture.Format + ", which is not decoded (A3I5/A5I3 land with the material pass).");
                }
                int entry = palette != null && index < palette.Length ? palette[index] : 0;
                rgba[(y * width + x) * 4 + 0] = (byte)((entry >> 16) & 255);
                rgba[(y * width + x) * 4 + 1] = (byte)((entry >> 8) & 255);
                rgba[(y * width + x) * 4 + 2] = (byte)(entry & 255);
                rgba[(y * width + x) * 4 + 3] = (byte)(texelAlpha >= 0 ? texelAlpha : (index == 0 ? 0 : 255));
            }
        }
        return rgba;
    }

    static int Palette(int[] palette, int index)
    {
        Need(palette != null, "A compressed texel needs a palette but TEX0 declares none.");
        Need(index >= 0 && index < palette.Length, "Palette index " + index + " is outside the " + palette.Length + " decoded entries.");
        return palette[index];
    }
    static int Blend(int a, int b, int wa, int wb)
    {
        int r = (((a >> 16) & 255) * wa + ((b >> 16) & 255) * wb) / (wa + wb);
        int g = (((a >> 8) & 255) * wa + ((b >> 8) & 255) * wb) / (wa + wb);
        int bl = ((a & 255) * wa + (b & 255) * wb) / (wa + wb);
        return unchecked((int)0xFF000000) | r << 16 | g << 8 | bl;
    }
}
// Export of a natively-read model: Wavefront OBJ with its MTL and the decoded texels as PNG, so a
// real DQIX model opens in any 3D viewer with its texture bound, plus a skeleton sidecar the OBJ
// format cannot carry. This is the tool's own output; apicula is not in this path.
public static class DqixNsbmdExport
{
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class MaterialState
    {
        public DqixNsbmdMaterial Material;
        public DqixModelExportTexture Binding;
        public string ObjName, Status = "untextured", Reason = "", TextureFile, TextureSha, TextureContentSha, BindingOrigin;
        public int TextureWidth, TextureHeight, FlatR, FlatG, FlatB;
        public bool Alpha, FlatColor, DoubleSided, TextureAnyAlpha, TexturePartialAlpha, TextureZeroAlpha;
        public DqixExportAlphaMode AlphaMode;
        public double AlphaFactor = 1.0;
        public int NativeAlpha = 31;
        public readonly Dictionary<int, List<System.Windows.Point>> UVs = new Dictionary<int, List<System.Windows.Point>>();
    }

    public static string Export(string sourcePath, string destinationDirectory, string libraryRoot = null)
    {
        return Export(sourcePath, destinationDirectory, libraryRoot, null, CancellationToken.None);
    }

    public static string Export(string sourcePath, string destinationDirectory, string libraryRoot, IList<DqixModelExportTexture> suppliedBindings)
    {
        return Export(sourcePath, destinationDirectory, libraryRoot, suppliedBindings, CancellationToken.None);
    }

    // Self-contained OBJ/MTL/PNG bundle. Texture pixels and native UV addressing come from the
    // production model binding system (ResolveGameRuleExportBindings or the preview context's exact
    // bindings); no independent name search is done here. Geometry is exported in the same rest-pose
    // space and UV atlas convention as the preview: render-script bone matrices, scale up/down, and
    // SamplingAtlas native transform/repeat/mirror handling.
    public static string Export(string sourcePath, string destinationDirectory, string libraryRoot, IList<DqixModelExportTexture> suppliedBindings, CancellationToken token)
    {
        Need(!String.IsNullOrEmpty(sourcePath), "A model path is required.");
        Need(!String.IsNullOrEmpty(destinationDirectory), "A destination directory is required.");
        FileInfo info = new FileInfo(sourcePath);
        Need(info.Exists, "Model source is missing: " + sourcePath + ".");
        Need(info.Length > 0 && info.Length <= DqixNsbmd.MaxBytes, "Model size " + info.Length + " is outside the reader's limit.");
        byte[] bytes = File.ReadAllBytes(sourcePath);
        DqixNsbmdModel model = DqixNsbmd.Read(bytes, sourcePath);
        DqixExportRules.RequireNewFolder(destinationDirectory);
        Directory.CreateDirectory(destinationDirectory);
        string stem = Path.GetFileNameWithoutExtension(sourcePath);
        if (String.IsNullOrEmpty(stem)) stem = "model";
        string objPath = Path.Combine(destinationDirectory, stem + ".obj");
        string mtlPath = Path.Combine(destinationDirectory, stem + ".mtl");
        string skeletonPath = Path.Combine(destinationDirectory, stem + ".skeleton.json");
        string manifestPath = Path.Combine(destinationDirectory, stem + ".bundle.json");

        List<DqixModelExportTexture> owned = null;
        IList<DqixModelExportTexture> bindings = suppliedBindings;
        bool compatibilityFallback = false;
        string compatibilityReason = null;
        List<DqixNsbmdTexture> compatibilityTextures = null;
        if (bindings == null)
        {
            try { owned = DqixModelResources.ResolveGameRuleExportBindings(sourcePath, libraryRoot, token); }
            catch (InvalidDataException productionError)
            {
                if (!DqixGltfExport.IsCompatibilityEvidenceError(productionError.Message)) throw;
                compatibilityFallback = true;
                compatibilityReason = productionError.Message;
                DqixNsbmdModel legacy = DqixNsbmd.ReadWithTextures(sourcePath, libraryRoot, token);
                compatibilityTextures = legacy.Textures;
                owned = DqixGltfExport.CompatibilityBindings(sourcePath, libraryRoot, token);
            }
            bindings = owned;
        }
        try
        {
            int targetModel = 0; bool hasModelZero = false;
            if (bindings != null) foreach (var b in bindings) if (b.Model == 0) { hasModelZero = true; break; }
            if (!hasModelZero && bindings != null) foreach (var b in bindings) if (b.Model >= 0) { targetModel = b.Model; break; }

            var states = new List<MaterialState>();
            var usedMaterialNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < model.Materials.Count; i++)
            {
                DqixNsbmdMaterial material = model.Materials[i];
                var state = new MaterialState { Material = material };
                string baseName = MaterialName(material);
                state.ObjName = UniqueName(baseName, usedMaterialNames);
                state.NativeAlpha = (int)((material.PolygonAttr >> 16) & 31);
                state.DoubleSided = (material.PolygonAttr & (1u << 6)) != 0;
                DqixModelExportTexture binding = null;
                if (bindings != null)
                    foreach (var candidate in bindings)
                        if (candidate.Model == targetModel && candidate.Material == i) { binding = candidate; break; }
                state.Binding = binding;
                if (binding != null)
                {
                    state.NativeAlpha = binding.NativeAlpha;
                    state.DoubleSided = binding.DoubleSided;
                    state.BindingOrigin = binding.Provenance;
                    state.TextureContentSha = binding.ContentSHA256;
                }
                if (binding == null)
                {
                    state.Reason = String.IsNullOrEmpty(material.TextureName) ? "material names no texture" :
                        "No production texture binding row for this material.";
                }
                else if (binding.FlatColor)
                {
                    state.Status = "flat-color"; state.FlatColor = true;
                    state.FlatR = binding.FlatR; state.FlatG = binding.FlatG; state.FlatB = binding.FlatB;
                    state.Reason = binding.Reason ?? "";
                }
                else if (!binding.Textured || binding.Pixels == null || binding.Address == null)
                {
                    state.Reason = String.IsNullOrEmpty(binding.Reason) ?
                        (binding.Address == null ? "Missing native material addressing." : "The production binding returned no pixels.") : binding.Reason;
                }
                states.Add(state);
            }

            // One atlas per material, created with the exact production SamplingAtlas routine. The
            // texels are the production-bound pixels; the UVs are the preview's native-addressed UVs.
            var usedTextureStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var atlasByHash = new Dictionary<string, string>(StringComparer.Ordinal);
            var texturesWritten = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            int pngCount = 0;
            var warnings = new List<string>();
            foreach (MaterialState state in states)
            {
                token.ThrowIfCancellationRequested();
                DqixModelExportTexture binding = state.Binding;
                if (binding == null || binding.FlatColor || !binding.Textured || binding.Pixels == null || binding.Address == null) continue;
                var group = new List<DqixNsbmdShape>();
                foreach (DqixNsbmdShape shape in model.Shapes)
                    if (shape.MaterialIndex == state.Material.Index && shape.Positions.Count > 0 && shape.Texcoords.Count == shape.Positions.Count) group.Add(shape);
                if (group.Count == 0) { state.Reason = "geometry has no texture coordinates"; continue; }
                try
                {
                    var part = new DqixModelPart();
                    var offsets = new Dictionary<int,int>();
                    int indexBase = 0;
                    foreach (DqixNsbmdShape shape in group)
                    {
                        offsets[shape.Index] = part.UV.Count;
                        foreach (float[] ignored in shape.Positions) part.Positions.Add(new Point3D());
                        foreach (float[] uv in shape.Texcoords)
                            part.UV.Add(new System.Windows.Point((double)uv[0] / binding.Width, (double)uv[1] / binding.Height));
                        foreach (int index in shape.Triangles) part.Indices.Add(indexBase + index);
                        indexBase += shape.Positions.Count;
                    }
                    using (Bitmap atlas = DqixModelResources.SamplingAtlas(part, binding.Pixels, binding.Address, token))
                    {
                        byte[] rgba = BitmapRgba(atlas);
                        DqixExportMaterialAlpha.TextureStats(rgba, out state.TextureAnyAlpha, out state.TexturePartialAlpha, out state.TextureZeroAlpha);
                        string atlasHash = Sha256Bytes(rgba);
                        string file;
                        if (!atlasByHash.TryGetValue(atlasHash, out file))
                        {
                            string candidate = SafeFileStem(String.IsNullOrEmpty(state.Material.TextureName) ? binding.TextureName : state.Material.TextureName);
                            string chosen = candidate; int suffix = 2;
                            while (usedTextureStems.Contains(chosen)) chosen = candidate + "_" + suffix++;
                            usedTextureStems.Add(chosen);
                            file = chosen + ".png";
                            string path = Path.Combine(destinationDirectory, file);
                            WritePng(path, rgba, atlas.Width, atlas.Height);
                            atlasByHash[atlasHash] = file;
                            texturesWritten[file] = Sha256File(path);
                            pngCount++;
                        }
                        state.Status = "textured";
                        state.Reason = "";
                        state.TextureFile = file;
                        state.TextureSha = texturesWritten[file];
                        state.TextureWidth = atlas.Width; state.TextureHeight = atlas.Height;
                        state.Alpha = binding.Alpha || state.TextureAnyAlpha;
                        foreach (DqixNsbmdShape shape in group)
                        {
                            int start = offsets[shape.Index];
                            var uvs = new List<System.Windows.Point>(shape.Positions.Count);
                            for (int k = 0; k < shape.Positions.Count; k++) uvs.Add(part.UV[start + k]);
                            state.UVs[shape.Index] = uvs;
                        }
                    }
                }
                catch (Exception error)
                {
                    if (error is OperationCanceledException) throw;
                    state.Status = "untextured";
                    state.Reason = "Native texture addressing refused: " + error.Message;
                }
            }

            if (compatibilityTextures != null)
            {
                foreach (DqixNsbmdTexture texture in compatibilityTextures)
                {
                    if (texture == null || texture.Rgba == null || texture.Width <= 0 || texture.Height <= 0) continue;
                    string legacyStem = SafeFileStem(texture.Name);
                    if (usedTextureStems.Contains(legacyStem)) continue;
                    usedTextureStems.Add(legacyStem);
                    string legacyFile = legacyStem + ".png";
                    WritePng(Path.Combine(destinationDirectory, legacyFile), texture.Rgba, texture.Width, texture.Height);
                    texturesWritten[legacyFile] = Sha256File(Path.Combine(destinationDirectory, legacyFile));
                    pngCount++;
                    warnings.Add("Compatibility layout: model texture " + legacyFile + " is carried in the bundle but no material names it.");
                }
            }
            if (compatibilityFallback)
                warnings.Add("Production material-binding evidence was unavailable (" + compatibilityReason + "); the existing shared fallback rule supplied the bindings.");

            // Rest-pose geometry: the same node world matrices and render-script skin expressions the
            // preview/DAE conversion executes, including model scale up/down.
            double[][] world = RestWorld(model);
            int triangleTotal = 0, vertexTotal = 0;
            foreach (DqixNsbmdShape shape in model.Shapes) { triangleTotal += shape.Triangles.Count / 3; vertexTotal += shape.Positions.Count; }

            bool objAllHiddenAtRest = false;
            {
                bool anyHidden = false, anyVisible = false;
                foreach (MaterialState s in states)
                {
                    bool hasShape = false;
                    foreach (DqixNsbmdShape shape in model.Shapes)
                        if (shape.MaterialIndex == s.Material.Index && shape.Positions.Count > 0 && shape.Triangles.Count >= 3) { hasShape = true; break; }
                    if (!hasShape) continue;
                    bool drawable = s.TextureFile != null || s.FlatColor;
                    if (!drawable) { anyVisible = true; continue; }
                    if (s.NativeAlpha == 0) anyHidden = true; else anyVisible = true;
                }
                objAllHiddenAtRest = anyHidden && !anyVisible;
            }
            foreach (MaterialState state in states)
            {
                bool stateTextured = state.TextureFile != null;
                bool stateFlat = state.FlatColor;
                bool stateMissing = !stateTextured && !stateFlat;
                bool stateEvidence = stateTextured && ((state.Binding != null && state.Binding.Alpha) || state.TextureAnyAlpha);
                state.AlphaMode = DqixExportMaterialAlpha.Classify(stateMissing, stateFlat, state.NativeAlpha, stateEvidence,
                    state.TextureAnyAlpha, state.TexturePartialAlpha, state.TextureZeroAlpha, objAllHiddenAtRest, out state.AlphaFactor);
                state.Alpha = state.AlphaMode != DqixExportAlphaMode.Opaque;
            }

            StringBuilder mtl = new StringBuilder();
            foreach (MaterialState state in states)
            {
                DqixNsbmdMaterial material = state.Material;
                mtl.Append("newmtl ").Append(state.ObjName).Append("\r\n");
                if (state.FlatColor)
                {
                    mtl.Append("Kd ").Append(Num(state.FlatR / 255.0)).Append(' ').Append(Num(state.FlatG / 255.0)).Append(' ').Append(Num(state.FlatB / 255.0)).Append("\r\n");
                    mtl.Append("Ka ").Append(Num(state.FlatR / 255.0)).Append(' ').Append(Num(state.FlatG / 255.0)).Append(' ').Append(Num(state.FlatB / 255.0)).Append("\r\n");
                }
                else
                {
                    mtl.Append("Kd ").Append(Num(Channel(material.DiffuseAmbient, 0))).Append(' ')
                        .Append(Num(Channel(material.DiffuseAmbient, 5))).Append(' ')
                        .Append(Num(Channel(material.DiffuseAmbient, 10))).Append("\r\n");
                    mtl.Append("Ka ").Append(Num(Channel(material.DiffuseAmbient, 16))).Append(' ')
                        .Append(Num(Channel(material.DiffuseAmbient, 21))).Append(' ')
                        .Append(Num(Channel(material.DiffuseAmbient, 26))).Append("\r\n");
                }
                mtl.Append("Ks ").Append(Num(Channel(material.SpecularEmission, 0))).Append(' ')
                    .Append(Num(Channel(material.SpecularEmission, 5))).Append(' ')
                    .Append(Num(Channel(material.SpecularEmission, 10))).Append("\r\n");
                mtl.Append("Ke ").Append(Num(Channel(material.SpecularEmission, 16))).Append(' ')
                    .Append(Num(Channel(material.SpecularEmission, 21))).Append(' ')
                    .Append(Num(Channel(material.SpecularEmission, 26))).Append("\r\n");
                // Opacity factor matches the preview's alpha mode: opaque 1, blended NativeAlpha/31 or
                // hidden 0. Texture alpha is carried by map_d for MASK/BLEND materials.
                mtl.Append("d ").Append(state.AlphaFactor.ToString("0.000000", Inv)).Append("\r\n");
                mtl.Append("illum 2\r\n");
                if (!String.IsNullOrEmpty(state.TextureFile))
                {
                    mtl.Append("map_Kd ").Append(state.TextureFile).Append("\r\n");
                    if (state.Alpha) mtl.Append("map_d ").Append(state.TextureFile).Append("\r\n");
                }
                mtl.Append("# native polygon attr ").Append(Hex(material.PolygonAttr)).Append("; native alpha ").Append(state.NativeAlpha)
                    .Append("; native double-sided ").Append(state.DoubleSided ? "true" : "false")
                    .Append("; status ").Append(state.Status).Append("\r\n");
                if (state.Status == "untextured" && !String.IsNullOrEmpty(state.Reason))
                    mtl.Append("# untextured: ").Append(state.Reason.Replace("\r", " ").Replace("\n", " ")).Append("\r\n");
                mtl.Append("\r\n");
            }

            StringBuilder obj = new StringBuilder();
            obj.Append("# DQIX model exported by the DQIX asset explorer from ").Append(Path.GetFileName(sourcePath)).Append("\r\n");
            obj.Append("# ").Append(model.Describe()).Append("\r\n");
            obj.Append("mtllib ").Append(stem).Append(".mtl\r\n");
            int baseVertex = 1, baseVt = 1, baseVn = 1;
            var usedObjectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixNsbmdShape shape in model.Shapes)
            {
                obj.Append("o ").Append(UniqueName(ObjName(shape), usedObjectNames)).Append("\r\n");
                MaterialState state = shape.MaterialIndex >= 0 && shape.MaterialIndex < states.Count ? states[shape.MaterialIndex] : null;
                if (state != null) obj.Append("usemtl ").Append(state.ObjName).Append("\r\n");
                double[] matrix = ShapeMatrix(model, world, shape, warnings);
                var matrixCache = new Dictionary<int, double[]> { { -1, matrix } };
                for (int v = 0; v < shape.Positions.Count; v++)
                {
                    int slot = v < shape.VertexSlots.Count ? shape.VertexSlots[v] : -1;
                    double[] vertexMatrix;
                    if (!matrixCache.TryGetValue(slot, out vertexMatrix))
                    {
                        DqixSkinExpression restored = null;
                        if (slot >= 0 && !shape.Restored.TryGetValue(slot, out restored)) restored = null;
                        vertexMatrix = restored != null ? EvaluatePreviewSkin(model, restored, world) : null;
                        if (vertexMatrix == null)
                        {
                            if (slot >= 0) warnings.Add("Shape " + shape.Index + " restored matrix slot " + slot + " has no skin expression; used the shape matrix.");
                            vertexMatrix = matrix;
                        }
                        matrixCache[slot] = vertexMatrix;
                    }
                    float[] scale = v < shape.VertexScales.Count ? shape.VertexScales[v] : null;
                    double[] m = ScalePreviewMatrix(vertexMatrix, scale);
                    float[] position = shape.Positions[v];
                    obj.Append("v ").Append(Num(m[0] * position[0] + m[1] * position[1] + m[2] * position[2] + m[9])).Append(' ')
                        .Append(Num(m[3] * position[0] + m[4] * position[1] + m[5] * position[2] + m[10])).Append(' ')
                        .Append(Num(m[6] * position[0] + m[7] * position[1] + m[8] * position[2] + m[11])).Append("\r\n");
                }
                List<System.Windows.Point> uvs = null;
                if (state != null && state.Status == "textured") state.UVs.TryGetValue(shape.Index, out uvs);
                bool useUv = uvs != null && uvs.Count == shape.Positions.Count;
                if (useUv)
                    foreach (System.Windows.Point uv in uvs)
                        obj.Append("vt ").Append(Num(uv.X)).Append(' ').Append(Num(1.0 - uv.Y)).Append("\r\n");
                bool useNormal = shape.Normals.Count == shape.Positions.Count;
                if (useNormal)
                {
                    for (int v = 0; v < shape.Normals.Count; v++)
                    {
                        float[] normal = shape.Normals[v];
                        int slot = v < shape.VertexSlots.Count ? shape.VertexSlots[v] : -1;
                        double[] vm = matrixCache.ContainsKey(slot) ? matrixCache[slot] : matrix;
                        float[] scale = v < shape.VertexScales.Count ? shape.VertexScales[v] : null;
                        double[] nm = ScalePreviewMatrix(vm, scale);
                        double nx = nm[0] * normal[0] + nm[1] * normal[1] + nm[2] * normal[2];
                        double ny = nm[3] * normal[0] + nm[4] * normal[1] + nm[5] * normal[2];
                        double nz = nm[6] * normal[0] + nm[7] * normal[1] + nm[8] * normal[2];
                        double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                        if (length > 1e-12) { nx /= length; ny /= length; nz /= length; } else { nx = 0; ny = 1; nz = 0; }
                        obj.Append("vn ").Append(Num(nx)).Append(' ').Append(Num(ny)).Append(' ').Append(Num(nz)).Append("\r\n");
                    }
                }
                for (int i = 0; i + 2 < shape.Triangles.Count; i += 3)
                {
                    obj.Append("f");
                    for (int k = 0; k < 3; k++)
                    {
                        int local = shape.Triangles[i + k];
                        obj.Append(' ').Append(baseVertex + local);
                        if (useUv || useNormal)
                        {
                            obj.Append('/');
                            if (useUv) obj.Append(baseVt + local);
                            obj.Append('/');
                            if (useNormal) obj.Append(baseVn + local);
                        }
                    }
                    obj.Append("\r\n");
                }
                baseVertex += shape.Positions.Count;
                if (useUv) baseVt += shape.Positions.Count;
                if (useNormal) baseVn += shape.Positions.Count;
            }
            File.WriteAllText(objPath, obj.ToString());
            File.WriteAllText(mtlPath, mtl.ToString());
            int skeletonNodes = 0;
            if (model.Nodes.Count > 0)
            {
                File.WriteAllText(skeletonPath, SkeletonJson(model));
                skeletonNodes = model.Nodes.Count;
            }
            WriteManifest(manifestPath, sourcePath, stem, libraryRoot, model, states, texturesWritten, warnings, triangleTotal, vertexTotal, skeletonNodes);
            return "exported " + Path.GetFileName(objPath) + ": " + triangleTotal + " triangle(s), " + model.Materials.Count
                + " material(s), " + pngCount + " texture PNG(s), " + skeletonNodes + " skeleton node(s).";
        }
        finally
        {
            if (owned != null) foreach (var item in owned) item.Dispose();
        }
    }

    internal static double[][] RestWorld(DqixNsbmdModel model)
    {
        int count = model.Nodes.Count;
        var world = new double[count][];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            double[] rotation = new double[9];
            for (int k = 0; k < 9 && node.Rotation != null && k < node.Rotation.Length; k++) rotation[k] = node.Rotation[k];
            double[] scale = new double[] { node.Scale[0], node.Scale[1], node.Scale[2] };
            double[] position = new double[] { node.Translation[0], node.Translation[1], node.Translation[2] };
            double[] matrix = new double[12];
            int parent = node.Parent;
            if (parent >= 0 && parent < count && parent < i && world[parent] != null)
            {
                double[] parentWorld = world[parent];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        double sum = 0;
                        for (int k = 0; k < 3; k++) sum += parentWorld[r * 3 + k] * rotation[k * 3 + c] * scale[c];
                        matrix[r * 3 + c] = sum;
                    }
                for (int r = 0; r < 3; r++)
                {
                    double offset = parentWorld[9 + r];
                    for (int c = 0; c < 3; c++) offset += parentWorld[r * 3 + c] * position[c];
                    matrix[9 + r] = offset;
                }
            }
            else
            {
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++) matrix[r * 3 + c] = rotation[r * 3 + c] * scale[c];
                matrix[9] = position[0]; matrix[10] = position[1]; matrix[11] = position[2];
            }
            world[i] = matrix;
        }
        return world;
    }

    internal static double[] ShapeMatrix(DqixNsbmdModel model, double[][] world, DqixNsbmdShape shape, List<string> warnings)
    {
        DqixNsbmdSkin skin = null;
        foreach (DqixNsbmdSkin candidate in model.Skins) if (candidate.MeshIndex == shape.Index) { skin = candidate; break; }
        double[] matrix = skin != null && skin.Expression != null ? EvaluatePreviewSkin(model, skin.Expression, world) : null;
        if (matrix != null) return matrix;
        warnings.Add("Shape " + shape.Index + " has no render-script skin expression; exported in identity space.");
        return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
    }

    // The preview geometry comes from the converter's COLLADA output: a render-script scale (x32)
    // scales the vertex positions, while the node hierarchy translation stays in node units. Keep
    // that exact rest-space contract for the OBJ without changing the shared pose expression.
    internal static double[] EvaluatePreviewSkin(DqixNsbmdModel model, DqixSkinExpression expression, double[][] world)
    {
        if (expression == null) return null;
        var bone = expression as DqixSkinBone;
        if (bone != null) return bone.Bone >= 0 && bone.Bone < world.Length ? world[bone.Bone] : null;
        var scaled = expression as DqixSkinScaled;
        if (scaled != null)
        {
            double[] inner = EvaluatePreviewSkin(model, scaled.Inner, world);
            if (inner == null || scaled.Scale <= 0) return null;
            double[] result = (double[])inner.Clone();
            for (int k = 0; k < 9; k++) result[k] *= scaled.Scale;
            return result;
        }
        var blend = expression as DqixSkinBlend;
        if (blend != null)
        {
            double[] result = new double[12]; double total = 0;
            for (int i = 0; i < blend.Terms.Length; i++)
            {
                double[] left = EvaluatePreviewSkin(model, blend.Terms[i], world);
                int bind = blend.Binds[i];
                if (left == null || bind < 0 || bind >= model.InverseBinds.Count) return null;
                float[] inverse = model.InverseBinds[bind];
                if (inverse == null) return null;
                double[] term = DqixNsbmdSkin.Multiply(left, inverse);
                if (term == null) return null;
                for (int k = 0; k < 12; k++) result[k] += term[k] * blend.Weights[i];
                total += blend.Weights[i];
            }
            if (total <= 0) return null;
            if (Math.Abs(total - 1) > 1e-6) for (int k = 0; k < 12; k++) result[k] /= total;
            return result;
        }
        return expression.Evaluate(model, world);
    }

    // GPU MTX_SCALE multiplies the columns of the current 3x3 linear block after the slot matrix;
    // the translation stays as the slot matrix wrote it. OBJ and glTF share this exact rule.
    internal static double[] ScalePreviewMatrix(double[] matrix, float[] scale)
    {
        if (matrix == null) return null;
        if (scale == null || (scale[0] == 1 && scale[1] == 1 && scale[2] == 1)) return matrix;
        double[] result = (double[])matrix.Clone();
        result[0] *= scale[0]; result[3] *= scale[0]; result[6] *= scale[0];
        result[1] *= scale[1]; result[4] *= scale[1]; result[7] *= scale[1];
        result[2] *= scale[2]; result[5] *= scale[2]; result[8] *= scale[2];
        return result;
    }

    static void WriteManifest(string path, string sourcePath, string stem, string libraryRoot, DqixNsbmdModel model,
        List<MaterialState> states, Dictionary<string,string> textures, List<string> warnings,
        int triangles, int vertices, int skeletonNodes)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\n  \"format\": \"dqix-obj-bundle/1\",\n");
        json.Append("  \"source\": ").Append(JsonText(Path.GetFileName(sourcePath)));
        json.Append(",\n  \"sourceSha256\": \"").Append(Sha256File(sourcePath)).Append("\"");
        json.Append(",\n  \"model\": ").Append(JsonText(model.ModelName));
        json.Append(",\n  \"workspace\": ").Append(JsonText(libraryRoot ?? ""));
        json.Append(",\n  \"obj\": ").Append(JsonText(stem + ".obj"));
        json.Append(",\n  \"mtl\": ").Append(JsonText(stem + ".mtl"));
        json.Append(",\n  \"skeleton\": ").Append(model.Nodes.Count > 0 ? JsonText(stem + ".skeleton.json") : "null");
        json.Append(",\n  \"geometry\": {\"vertices\": ").Append(vertices).Append(", \"triangles\": ").Append(triangles)
            .Append(", \"shapes\": ").Append(model.Shapes.Count).Append(", \"skeletonNodes\": ").Append(skeletonNodes).Append("},\n");
        json.Append("  \"materials\": [\n");
        for (int i = 0; i < states.Count; i++)
        {
            MaterialState s = states[i];
            if (i > 0) json.Append(",\n");
            json.Append("    {\"index\": ").Append(s.Material.Index)
                .Append(", \"name\": ").Append(JsonText(s.Material.Name ?? ""))
                .Append(", \"objMaterial\": ").Append(JsonText(s.ObjName))
                .Append(", \"textureName\": ").Append(JsonText(s.Material.TextureName ?? ""))
                .Append(", \"paletteName\": ").Append(JsonText(s.Material.PaletteName ?? ""))
                .Append(", \"status\": ").Append(JsonText(s.Status))
                .Append(", \"reason\": ").Append(JsonText(s.Reason ?? ""))
                .Append(", \"bindingOrigin\": ").Append(JsonText(s.BindingOrigin ?? ""))
                .Append(", \"textureContentSha256\": ").Append(JsonText(s.TextureContentSha ?? ""))
                .Append(", \"textureFile\": ").Append(s.TextureFile == null ? "null" : JsonText(s.TextureFile))
                .Append(", \"textureSha256\": ").Append(s.TextureSha == null ? "null" : JsonText(s.TextureSha))
                .Append(", \"textureWidth\": ").Append(s.TextureWidth).Append(", \"textureHeight\": ").Append(s.TextureHeight)
                .Append(", \"alpha\": ").Append(s.Alpha ? "true" : "false")
                .Append(", \"alphaMode\": \"").Append(DqixExportMaterialAlpha.Name(s.AlphaMode)).Append("\"")
                .Append(", \"alphaFactor\": ").Append(s.AlphaFactor.ToString("0.######", Inv))
                .Append(", \"nativeAlpha\": ").Append(s.NativeAlpha)
                .Append(", \"nativeDoubleSided\": ").Append(s.DoubleSided ? "true" : "false")
                .Append(", \"flatColor\": ").Append(s.FlatColor ? "[" + s.FlatR + "," + s.FlatG + "," + s.FlatB + "]" : "null")
                .Append(", \"polygonAttr\": \"").Append(Hex(s.Material.PolygonAttr)).Append("\"}")
                ;
        }
        json.Append("\n  ],\n  \"textures\": [\n");
        int t = 0;
        foreach (var pair in textures.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (t++ > 0) json.Append(",\n");
            string filePath = Path.Combine(Path.GetDirectoryName(path), pair.Key);
            json.Append("    {\"file\": ").Append(JsonText(pair.Key))
                .Append(", \"sha256\": ").Append(JsonText(pair.Value))
                .Append(", \"bytes\": ").Append(new FileInfo(filePath).Length).Append("}");
        }
        json.Append("\n  ],\n  \"warnings\": [");
        for (int i = 0; i < warnings.Count; i++) { if (i > 0) json.Append(", "); json.Append(JsonText(warnings[i])); }
        json.Append("]\n}\n");
        File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
    }

    static string JsonText(string value)
    {
        StringBuilder text = new StringBuilder("\"");
        foreach (char c in value ?? "")
        {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c == '\n') text.Append("\\n");
            else if (c == '\r') text.Append("\\r");
            else if (c == '\t') text.Append("\\t");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", Inv));
            else text.Append(c);
        }
        return text.Append('"').ToString();
    }

    static string Num(double value) { return value.ToString("G9", Inv); }
    static string Hex(uint value) { return "0x" + value.ToString("X8", Inv); }

    static string UniqueName(string wanted, HashSet<string> used)
    {
        string baseName = String.IsNullOrEmpty(wanted) ? "material" : wanted;
        string name = baseName; int suffix = 2;
        while (used.Contains(name)) name = baseName + "_" + suffix++;
        used.Add(name);
        return name;
    }

    static string MaterialName(DqixNsbmdMaterial material)
    {
        string name = String.IsNullOrEmpty(material.Name) ? "material" + material.Index : material.Name;
        StringBuilder safe = new StringBuilder();
        foreach (char c in name) safe.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
        string clean = safe.ToString().Trim('.', ' ');
        return clean.Length == 0 ? "material" + material.Index : clean;
    }
    static string ObjName(DqixNsbmdShape shape)
    {
        string name = String.IsNullOrEmpty(shape.Name) ? "shape" + shape.Index : shape.Name;
        StringBuilder safe = new StringBuilder();
        foreach (char c in name) safe.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
        string clean = safe.ToString().Trim('.', ' ');
        return clean.Length == 0 ? "shape" + shape.Index : clean;
    }
    static string SafeFileStem(string name)
    {
        if (String.IsNullOrEmpty(name)) return "texture";
        string source = name.Replace('/', '_').Replace('\\', '_');
        string stemSource = Path.GetFileNameWithoutExtension(source);
        if (String.IsNullOrEmpty(stemSource)) stemSource = source;
        StringBuilder safe = new StringBuilder();
        foreach (char c in stemSource)
            safe.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
        string clean = safe.ToString().Trim('.', ' ');
        if (clean.Length == 0) return "texture";
        if (clean.Length > 80) clean = clean.Substring(0, 80);
        return clean;
    }
    static float Channel(uint value, int shift) { return ((value >> shift) & 31) / 31.0f; }

    public static byte[] BitmapRgba(Bitmap bitmap)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bitmap.Width * 4;
            byte[] bgra = new byte[stride];
            byte[] rgba = new byte[stride * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bgra, 0, stride);
                int at = y * stride;
                for (int x = 0; x < bitmap.Width; x++)
                {
                    rgba[at + x * 4] = bgra[x * 4 + 2];
                    rgba[at + x * 4 + 1] = bgra[x * 4 + 1];
                    rgba[at + x * 4 + 2] = bgra[x * 4];
                    rgba[at + x * 4 + 3] = bgra[x * 4 + 3];
                }
            }
            return rgba;
        }
        finally { bitmap.UnlockBits(data); }
    }
    public static string Sha256Bytes(byte[] bytes)
    {
        using (var sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }
    static string Sha256File(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    // Encodes one RGBA image to PNG bytes. The external-file glTF/OBJ bundles and the embedded GLB
    // images all use this one encoder, so the same texels produce the same PNG payload.
    public static byte[] PngBytes(byte[] rgba, int width, int height)
    {
        Need(rgba != null && width > 0 && height > 0 && rgba.Length == width * height * 4, "Texture image " + width + "x" + height + " does not match its " + (rgba == null ? 0 : rgba.Length) + " RGBA bytes.");
        using (Bitmap bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;
                    Color colour = Color.FromArgb(rgba[at + 3], rgba[at], rgba[at + 1], rgba[at + 2]);
                    bitmap.SetPixel(x, y, colour);
                }
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream())
            {
                bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                return stream.ToArray();
            }
        }
    }

    public static void WritePng(string path, byte[] rgba, int width, int height)
    {
        File.WriteAllBytes(path, PngBytes(rgba, width, height));
    }

    // The OBJ format has no skeleton, so the node list is written beside it: name, parent index and
    // the rest transform the file actually carries, which is what a rig would need to rebuild.
    public static string SkeletonJson(DqixNsbmdModel model)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\"model\":\"").Append(model.ModelName.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\",\"nodes\":[");
        for (int i = 0; i < model.Nodes.Count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            if (i > 0) json.Append(",");
            json.Append("{\"index\":").Append(node.Index)
                .Append(",\"name\":\"").Append(node.Name.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"')
                .Append(",\"parent\":").Append(node.Parent)
                .Append(",\"translation\":[").Append(node.Translation[0].ToString("R", Inv)).Append(",").Append(node.Translation[1].ToString("R", Inv)).Append(",").Append(node.Translation[2].ToString("R", Inv)).Append(']')
                .Append(",\"rotation\":[").Append(node.Rotation[0].ToString("R", Inv)).Append(",").Append(node.Rotation[1].ToString("R", Inv)).Append(",").Append(node.Rotation[2].ToString("R", Inv)).Append(",")
                .Append(node.Rotation[3].ToString("R", Inv)).Append(",").Append(node.Rotation[4].ToString("R", Inv)).Append(",").Append(node.Rotation[5].ToString("R", Inv)).Append(",")
                .Append(node.Rotation[6].ToString("R", Inv)).Append(",").Append(node.Rotation[7].ToString("R", Inv)).Append(",").Append(node.Rotation[8].ToString("R", Inv)).Append(']')
                .Append(",\"scale\":[").Append(node.Scale[0].ToString("R", Inv)).Append(",").Append(node.Scale[1].ToString("R", Inv)).Append(",").Append(node.Scale[2].ToString("R", Inv)).Append("]}");
        }
        return json.Append("]}").ToString();
    }
}

// The model panel's own clip surface: the animations attached to the selected model, listed by
// source path so two clips with the same file name stay distinct, with the decoded channel summary
// for the selected one and an export of that clip as JSON. Providers are delegates for the same
// reason the All Files panel uses them: this control must not depend on the readers' wiring.
public sealed class DqixModelClipPanel : System.Windows.Forms.Panel
{
    readonly System.Windows.Forms.ListBox clips = new System.Windows.Forms.ListBox();
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label();
    readonly System.Windows.Forms.Button export = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.NumericUpDown frameSpinner = new System.Windows.Forms.NumericUpDown();
    readonly System.Windows.Forms.Label pose = new System.Windows.Forms.Label();
    readonly System.Windows.Forms.Button exportPose = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label();
    readonly System.Windows.Forms.PictureBox poseImage = new System.Windows.Forms.PictureBox();
    readonly List<DqixAnimationMember> members = new List<DqixAnimationMember>();

    public Func<DqixAnimationMember, string> ClipSummaryProvider;
    public Func<DqixAnimationMember, string, string> ClipExporter;
    // Skeletal pose: the model the selected clip is posed onto, the pose line for the chosen frame,
    // and the export of the posed skeleton. All three are delegates so this control stays readable
    // without the readers being wired in.
    public Func<DqixAnimationMember, int, string> PoseSummaryProvider;
    public Func<DqixAnimationMember, int, string, string> PoseExporter;
    // The posed mesh itself: the renderer is a delegate for the same reason the other providers are,
    // and the picture box simply hides when no renderer is wired in or the model has no skinned shape.
    public Func<DqixAnimationMember, int, int, int, System.Drawing.Bitmap> PoseRenderProvider;
    public string ModelPath;

    public DqixModelClipPanel()
    {
        Dock = System.Windows.Forms.DockStyle.Bottom;
        Name = "ModelClipPanel";
        AccessibleName = "Model animations";
        Height = 220;
        MinimumSize = new System.Drawing.Size(0, 180);
        AutoScroll = false;

        summary.Dock = System.Windows.Forms.DockStyle.Fill;
        summary.AutoSize = true;
        summary.AutoEllipsis = true;
        summary.Name = "ClipSummary";
        summary.Text = "Select a clip to see its decoded channels.";

        clips.Dock = System.Windows.Forms.DockStyle.Fill;
        clips.IntegralHeight = false;
        clips.Name = "ModelClips";
        clips.AccessibleName = "Model clips";

        export.Text = "Export clip JSON";
        export.Name = "ExportClip";
        export.AccessibleName = "Export clip JSON";
        export.Dock = System.Windows.Forms.DockStyle.Fill;
        export.Margin = new System.Windows.Forms.Padding(3);
        export.AutoSize = true;
        export.Click += delegate { ExportSelectedClip(); };
        export.Enabled = false;
        clips.SelectedIndexChanged += delegate { DescribeSelected(); };

        status.Dock = System.Windows.Forms.DockStyle.Fill;
        status.AutoSize = true;
        status.AutoEllipsis = true;
        status.Name = "ClipStatus";
        status.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        status.Text = "No model clips loaded.";

        frameSpinner.Minimum = 0; frameSpinner.Maximum = 0; frameSpinner.Width = 64;
        frameSpinner.Name = "PoseFrame";
        frameSpinner.Margin = new System.Windows.Forms.Padding(3, 4, 3, 3);
        frameSpinner.ValueChanged += delegate { RefreshPose(); };
        exportPose.Text = "Export pose";
        exportPose.AutoSize = true; exportPose.Name = "ExportPose";
        exportPose.AccessibleName = "Export posed skeleton";
        exportPose.Margin = new System.Windows.Forms.Padding(3);
        exportPose.Click += delegate { ExportSelectedPose(); };
        exportPose.Enabled = false;
        pose.Dock = System.Windows.Forms.DockStyle.Fill;
        pose.AutoSize = true;
        pose.AutoEllipsis = true;
        pose.Name = "PoseText";
        pose.UseMnemonic = false;
        pose.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        pose.Text = "Select a skeletal clip and a frame to pose it on the model.";
        System.Windows.Forms.FlowLayoutPanel poseRow = new System.Windows.Forms.FlowLayoutPanel();
        poseRow.Dock = System.Windows.Forms.DockStyle.Fill;
        poseRow.Name = "PoseControls";
        poseRow.WrapContents = false;
        poseRow.Controls.Add(new System.Windows.Forms.Label { Text = "Frame", AutoSize = true, Margin = new System.Windows.Forms.Padding(3, 8, 3, 3) });
        poseRow.Controls.Add(frameSpinner);
        poseRow.Controls.Add(exportPose);
        poseImage.Dock = System.Windows.Forms.DockStyle.Fill;
        poseImage.BackColor = System.Drawing.Color.FromArgb(28, 32, 42);
        poseImage.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
        poseImage.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
        poseImage.Name = "PoseMesh";
        poseImage.Visible = false;

        // Two columns use the full panel width instead of stacking every child vertically:
        // clips and clip export on the left; frame selector, posed mesh and pose line on the
        // right; the summary and status share the full width above and below.
        System.Windows.Forms.TableLayoutPanel root = new System.Windows.Forms.TableLayoutPanel
        {
            Dock = System.Windows.Forms.DockStyle.Fill,
            Name = "ClipPanelLayout",
            ColumnCount = 2,
            RowCount = 3,
            Padding = new System.Windows.Forms.Padding(4),
            AutoScroll = false
        };
        root.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50));
        root.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50));
        root.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        root.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100));
        root.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        root.Controls.Add(summary, 0, 0);
        root.SetColumnSpan(summary, 2);

        System.Windows.Forms.TableLayoutPanel left = new System.Windows.Forms.TableLayoutPanel
        {
            Dock = System.Windows.Forms.DockStyle.Fill,
            Name = "ClipListLayout",
            ColumnCount = 1,
            RowCount = 2,
            Margin = new System.Windows.Forms.Padding(0, 0, 3, 0)
        };
        left.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100));
        left.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100));
        left.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        left.Controls.Add(clips, 0, 0);
        left.Controls.Add(export, 0, 1);
        root.Controls.Add(left, 0, 1);

        System.Windows.Forms.TableLayoutPanel right = new System.Windows.Forms.TableLayoutPanel
        {
            Dock = System.Windows.Forms.DockStyle.Fill,
            Name = "ClipPoseLayout",
            ColumnCount = 1,
            RowCount = 3,
            Margin = new System.Windows.Forms.Padding(3, 0, 0, 0)
        };
        right.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100));
        right.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        right.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100));
        right.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        right.Controls.Add(poseRow, 0, 0);
        right.Controls.Add(poseImage, 0, 1);
        right.Controls.Add(pose, 0, 2);
        root.Controls.Add(right, 1, 1);

        root.Controls.Add(status, 0, 2);
        root.SetColumnSpan(status, 2);
        Controls.Add(root);
    }

    // True when every visible child lies within its parent's client rectangle, so the panel
    // has no clipped button or field at its current size.
    public bool ControlsFit()
    {
        PerformLayout();
        return VisibleControlsFit(this);
    }
    static bool VisibleControlsFit(System.Windows.Forms.Control parent)
    {
        foreach (System.Windows.Forms.Control child in parent.Controls)
        {
            if (!child.Visible) continue;
            if (child.Left < 0 || child.Top < 0 || child.Right > parent.ClientSize.Width || child.Bottom > parent.ClientSize.Height) return false;
            if (!VisibleControlsFit(child)) return false;
        }
        return true;
    }

    public string StatusText { get { return status.Text; } }
    public string PoseText { get { return pose.Text; } }
    public int FrameValue { get { return (int)frameSpinner.Value; } }
    public string SummaryText { get { return summary.Text; } }
    public int ClipCount { get { return members.Count; } }

    // Members are ordered by source path, so the list is stable across loads and a duplicate leaf
    // name is never the only thing telling two clips apart.
    public void Load(IEnumerable<DqixAnimationMember> animationMembers)
    {
        members.Clear(); clips.Items.Clear(); ClearPoseImage(); summary.Text = "Select a clip to see its decoded channels.";
        if (animationMembers != null)
        {
            List<DqixAnimationMember> ordered = new List<DqixAnimationMember>();
            foreach (DqixAnimationMember member in animationMembers) if (member != null) ordered.Add(member);
            ordered.Sort(delegate (DqixAnimationMember left, DqixAnimationMember right) { return StringComparer.Ordinal.Compare(left.Identity, right.Identity); });
            members.AddRange(ordered);
        }
        foreach (DqixAnimationMember member in members) clips.Items.Add(member.Identity + " - " + member.Kind);
        if (members.Count == 0) { export.Enabled = false; exportPose.Enabled = false; status.Text = "This model has no attached clips."; return; }
        status.Text = members.Count + " clip(s) attached to this model, listed by source path.";
        clips.SelectedIndex = 0;
        DescribeSelected();
    }

    public string SelectedClipPath
    {
        get { return clips.SelectedIndex < 0 || clips.SelectedIndex >= members.Count ? null : members[clips.SelectedIndex].Identity; }
    }

    void DescribeSelected()
    {
        DqixAnimationMember member = Selected;
        export.Enabled = member != null;
        exportPose.Enabled = member != null && String.Equals(member.Kind, "nsbca", StringComparison.OrdinalIgnoreCase);
        if (member == null) { summary.Text = "Select a clip to see its decoded channels."; return; }
        string text;
        if (ClipSummaryProvider == null) text = "Decoded channel preview is unavailable in this build.";
        else
        {
            try { text = ClipSummaryProvider(member); }
            catch (Exception error) { text = "clip preview refused: " + error.Message; }
        }
        try
        {
            DqixNsbcaAnimation animation = DqixModelPoseActions.LoadClip(member);
            frameSpinner.Maximum = Math.Max(0, animation.Frames - 1);
            frameSpinner.Value = Math.Min(frameSpinner.Value, frameSpinner.Maximum);
        }
        catch (Exception) { frameSpinner.Maximum = 0; frameSpinner.Value = 0; }
        summary.Text = member.Identity + " - " + (String.IsNullOrEmpty(text) ? "not a native clip." : text);
        RefreshPose();
    }

    // The pose line is what proves the chosen clip does something: it names the frame, the number of
    // bound tracks and the largest joint displacement the clip produces on this model.
    void RefreshPose()
    {
        DqixAnimationMember member = Selected;
        if (member == null) { pose.Text = "Select a skeletal clip and a frame to pose it on the model."; return; }
        if (!String.Equals(member.Kind, "nsbca", StringComparison.OrdinalIgnoreCase))
        {
            pose.Text = "Pose preview needs a skeletal (nsbca) clip; " + member.Kind + " drives materials or textures instead.";
            return;
        }
        if (String.IsNullOrEmpty(ModelPath)) { pose.Text = "No model is selected to pose onto."; return; }
        if (PoseSummaryProvider == null) { pose.Text = "Pose preview is unavailable in this build."; return; }
        try { pose.Text = PoseSummaryProvider(member, (int)frameSpinner.Value); }
        catch (Exception error) { pose.Text = "pose refused: " + error.Message; }
        RenderPoseImage(member);
    }

    public bool PoseImageVisible { get { return poseImage.Visible; } }

    // The mesh preview is the difference between a bone-only pose and a posed model: the vertices are
    // the ones the skinning equation produced for this frame, rendered by the same rasterizer the
    // prepared model view uses. Bound to 320x150 so a large model cannot stall the panel.
    void RenderPoseImage(DqixAnimationMember member)
    {
        if (PoseRenderProvider == null || member == null || !String.Equals(member.Kind, "nsbca", StringComparison.OrdinalIgnoreCase) || String.IsNullOrEmpty(ModelPath))
        {
            ClearPoseImage();
            return;
        }
        try
        {
            System.Drawing.Bitmap bitmap = PoseRenderProvider(member, (int)frameSpinner.Value, 320, 150);
            System.Drawing.Bitmap previous = poseImage.Image as System.Drawing.Bitmap;
            poseImage.Image = bitmap;
            poseImage.Visible = true;
            poseImage.AccessibleDescription = "Posed mesh at frame " + (int)frameSpinner.Value;
            if (previous != null && !ReferenceEquals(previous, bitmap)) previous.Dispose();
        }
        catch (Exception error)
        {
            ClearPoseImage();
            pose.Text = (pose.Text ?? "") + " Mesh preview: " + error.Message;
        }
    }
    void ClearPoseImage()
    {
        System.Drawing.Bitmap previous = poseImage.Image as System.Drawing.Bitmap;
        poseImage.Image = null; poseImage.Visible = false;
        if (previous != null) previous.Dispose();
    }

    public void SelectFrame(int frame)
    {
        if (frame < frameSpinner.Minimum) frame = (int)frameSpinner.Minimum;
        if (frame > frameSpinner.Maximum) frame = (int)frameSpinner.Maximum;
        frameSpinner.Value = frame;
        RefreshPose();
    }

    public string ExportSelectedPoseTo(string destinationDirectory)
    {
        DqixAnimationMember member = Selected;
        if (member == null) { status.Text = "Select a clip before exporting a pose."; return null; }
        if (!String.Equals(member.Kind, "nsbca", StringComparison.OrdinalIgnoreCase)) { status.Text = member.Identity + " is not a skeletal clip."; return null; }
        if (String.IsNullOrEmpty(destinationDirectory)) throw new ArgumentException("A destination directory is required.", "destinationDirectory");
        if (PoseExporter == null) { status.Text = "Pose export is unavailable in this build."; return null; }
        string summary;
        try { summary = PoseExporter(member, (int)frameSpinner.Value, destinationDirectory); }
        catch (Exception error) { status.Text = member.Identity + " - pose export refused: " + error.Message; return null; }
        status.Text = member.Identity + " - " + summary;
        return summary;
    }

    public string ExportSelectedPose()
    {
        DqixAnimationMember member = Selected;
        if (member == null) { status.Text = "Select a clip before exporting a pose."; return null; }
        using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
        {
            dialog.Description = "Export the posed skeleton into this folder";
            if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return null;
            return ExportSelectedPoseTo(dialog.SelectedPath);
        }
    }

    DqixAnimationMember Selected { get { return clips.SelectedIndex < 0 || clips.SelectedIndex >= members.Count ? null : members[clips.SelectedIndex]; } }

    public void SelectClip(string relativePath)
    {
        for (int i = 0; i < members.Count; i++)
            if (String.Equals(members[i].Identity, relativePath, StringComparison.Ordinal))
            {
                clips.SelectedIndex = i;
                DescribeSelected();
                return;
            }
        throw new ArgumentOutOfRangeException("relativePath", "No clip with source path \"" + relativePath + "\".");
    }

    // Export the selected clip as JSON. Refuses with a reason in the status line rather than throwing,
    // so the panel never blanks the Models tab.
    public string ExportSelectedClipTo(string destinationPath)
    {
        DqixAnimationMember member = Selected;
        if (member == null) { status.Text = "Select a clip before exporting."; return null; }
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        if (ClipExporter == null) { status.Text = "Clip export is unavailable in this build."; return null; }
        string hash;
        try { hash = ClipExporter(member, destinationPath); }
        catch (Exception error) { status.Text = member.Identity + " - clip export refused: " + error.Message; return null; }
        status.Text = member.Identity + " - exported clip JSON SHA256 " + hash + ".";
        return hash;
    }

    public string ExportSelectedClip()
    {
        DqixAnimationMember member = Selected;
        if (member == null) { status.Text = "Select a clip before exporting."; return null; }
        using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
        {
            dialog.Title = "Export this model clip as JSON";
            dialog.FileName = Path.GetFileName(member.Path) + ".json";
            dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
            if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return null;
            return ExportSelectedClipTo(dialog.FileName);
        }
    }
}

// Wires the model-panel clip surface to the native clip readers and the animation identity.
public static class DqixModelClipActions
{
    public static string Summary(DqixAnimationMember member)
    {
        if (member == null) return null;
        string kind = DqixAnimationClipActions.KindOf(member.Path);
        if (kind == null) return null;
        byte[] bytes = File.ReadAllBytes(member.Path);
        if (bytes.Length > DqixAnimationClipActions.MaxClipBytes) throw new InvalidDataException("Clip size " + bytes.Length + " exceeds the limit.");
        var clip = DqixAnimationFormats.Read(kind, bytes, member.Path);
        return DqixAnimationFormats.Describe(clip);
    }
    public static string Export(DqixAnimationMember member, string destination)
    {
        if (member == null) throw new ArgumentException("A clip member is required.");
        string kind = DqixAnimationClipActions.KindOf(member.Path);
        if (kind == null) throw new InvalidDataException("Source path \"" + member.Path + "\" is not a native clip.");
        byte[] bytes = File.ReadAllBytes(member.Path);
        var clip = DqixAnimationFormats.Read(kind, bytes, member.Path);
        var exists = new FileInfo(destination).Exists;
        if (exists) throw new IOException("Destination already exists.");
        return DqixAnimationFormats.WriteJson(clip, destination);
    }
}
// NSBCA / BCA0: skeletal animation. This reader was written against the layout the retail files
// actually use, and the numbers below were confirmed on a real clip before any code depended on
// them: the container is BCA0 with one JNT0 section, the section dictionary points at "J\0AC"
// animations, and each animation is frame count (u16), track count (u16), one unused word, the
// pivot and basis matrix offsets, then one u16 track offset per track. A track carries a flags word,
// a dummy byte and a target bone index, then up to seven curves: three translation, one rotation,
// three scale. Each curve is constant (its value follows inline) or sampled (a start/end frame, a
// width and a rate, then an offset to samples that is relative to the animation, not the section).
// Rotation is neither angles nor a quaternion here: every rotation sample is an index into the
// animation's pivot matrices (6 bytes: a 1.3.12 cos/sin pair arranged by form) or basis matrices
// (5 u16 packing six 13-bit 1.0.12 values). Both are expanded into plain row-major 3x3 matrices.
//
// Deliberate limits, stated rather than hidden: frames between samples keep the previous sample.
// The Nitro runtime interpolates, but its interpolant is not published, and inventing a blend would
// put values into an export that no byte in the file contains. The second word of every scale
// sample is carried but unused (its meaning is not established). Tracks are bound to bones by
// target index only; a track whose index leaves the model keeps its data and is not applied.
public sealed class DqixNsbcaTrack
{
    public int Index, Target, Flags;
    public bool HasTranslation, HasRotation, HasScale;
    public bool ConstantTranslation, ConstantRotation, ConstantScale;
    public double[] TranslationX, TranslationY, TranslationZ;
    public int[] RotationIndex;
    public bool[] RotationIsPivot;
    public double[] ScaleX, ScaleY, ScaleZ;
    public string TargetName;
}
public sealed class DqixNsbcaAnimation
{
    public string Source, Name;
    public int Frames, DeclaredTracks, UnknownHeader;
    // Mirrors apicula's CurveInfo check (start_frame < end_frame): one invalid sampled curve
    // makes the converter drop the whole animation, so the clip list must drop it too.
    public bool ConverterRejected;
    public string ConverterRejectReason = "";
    public readonly List<DqixNsbcaTrack> Tracks = new List<DqixNsbcaTrack>();
    public readonly List<float[]> PivotMatrices = new List<float[]>();
    public readonly List<float[]> BasisMatrices = new List<float[]>();
    public string Describe()
    {
        int translated = 0, rotated = 0, scaled = 0, sampled = 0;
        foreach (DqixNsbcaTrack track in Tracks)
        {
            if (track.HasTranslation) translated++;
            if (track.HasRotation) rotated++;
            if (track.HasScale) scaled++;
            if (!track.ConstantTranslation || !track.ConstantRotation || !track.ConstantScale) sampled++;
        }
        return "BCA0: skeletal clip \"" + Name + "\", " + Frames + " frame(s), " + Tracks.Count + " track(s) (" +
            translated + " translated, " + rotated + " rotated, " + scaled + " scaled, " + sampled + " sampled), " +
            PivotMatrices.Count + " pivot matrix(es), " + BasisMatrices.Count + " basis matrix(es).";
    }
    public float[] RotationAt(int frame, int trackIndex)
    {
        DqixNsbcaTrack track = Tracks[trackIndex];
        if (!track.HasRotation) return null;
        int index = track.RotationIndex[frame];
        if (track.RotationIsPivot[frame]) return index >= 0 && index < PivotMatrices.Count ? PivotMatrices[index] : null;
        return index >= 0 && index < BasisMatrices.Count ? BasisMatrices[index] : null;
    }
}
public static class DqixNsbca
{
    public const int MaxBytes = 16777216;
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U8(byte[] b, int p) { Need(p >= 0 && p < b.Length, "BCA0 read past " + b.Length + " bytes at " + p + "."); return b[p]; }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "BCA0 read past " + b.Length + " bytes at " + p + " (2-byte field)."); return b[p] | b[p + 1] << 8; }
    static int S16(byte[] b, int p) { return (short)U16(b, p); }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "BCA0 read past " + b.Length + " bytes at " + p + " (4-byte field)."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static int S32(byte[] b, int p) { return (int)U32(b, p); }
    static string Stamp(byte[] b, int p) { Need(p >= 0 && p + 4 <= b.Length, "BCA0 stamp out of range."); return ((char)b[p]).ToString() + ((char)b[p + 1]).ToString() + ((char)b[p + 2]).ToString() + ((char)b[p + 3]).ToString(); }
    static string Ascii(byte[] b, int p, int width)
    {
        Need(p >= 0 && p + width <= b.Length, "BCA0 name field out of range.");
        int length = 0;
        while (length < width && b[p + length] != 0) length++;
        return Encoding.ASCII.GetString(b, p, length);
    }
    static double[] Fill(int frames, double value) { double[] values = new double[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static int[] FillInt(int frames, int value) { int[] values = new int[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static bool[] FillBool(int frames, bool value) { bool[] values = new bool[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static void Range(byte[] b, int start, int size, int anim, int offset, int bytes, string what)
    {
        int at = anim + offset;
        Need(offset >= 0 && at >= start && at + bytes <= start + size, "BCA0 " + what + " samples at " + offset + " (" + bytes + " bytes) leave the section.");
    }
    public static List<DqixNsbcaAnimation> Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x18 && bytes.Length <= MaxBytes, "BCA0: size " + (bytes == null ? 0 : bytes.Length) + " is outside the reader's limit.");
        Need(Stamp(bytes, 0) == "BCA0", "BCA0: stamp is \"" + Stamp(bytes, 0) + "\", not BCA0.");
        Need(U16(bytes, 4) == 0xFEFF, "BCA0: byte order mark is missing.");
        Need(U32(bytes, 8) == (uint)bytes.Length, "BCA0: declared size " + U32(bytes, 8) + " does not match " + bytes.Length + ".");
        int start = (int)U32(bytes, 0x10);
        Need(start >= 0x14 && start + 8 <= bytes.Length, "BCA0: section offset " + start + ".");
        Need(Stamp(bytes, start) == "JNT0", "BCA0: expected section JNT0, found \"" + Stamp(bytes, start) + "\".");
        int size = (int)U32(bytes, start + 4);
        Need(size >= 0x10 && start + size <= bytes.Length, "BCA0: section size " + size + ".");
        int entrySize; int[] offsets; string[] names;
        int count = Dictionary(bytes, start, size, 8, out entrySize, out offsets, out names);
        Need(entrySize == 4, "BCA0: animation dictionary entries are " + entrySize + " bytes, not offsets.");
        Need(count >= 1, "BCA0: the JNT0 section names no animations.");
        List<DqixNsbcaAnimation> animations = new List<DqixNsbcaAnimation>();
        for (int i = 0; i < count; i++) animations.Add(ReadAnimation(bytes, start, size, offsets[i], names[i], source));
        return animations;
    }
    static int Dictionary(byte[] b, int start, int size, int offset, out int entrySize, out int[] offsets, out string[] names)
    {
        int at = start + offset;
        Need(offset >= 0 && offset + 0x0C <= size, "BCA0: dictionary offset " + offset + " outside the section.");
        int count = b[at + 1];
        int total = U16(b, at + 2);
        int data = U16(b, at + 6);
        Need(total >= 0x0C && offset + total <= size, "BCA0: dictionary size " + total + " outside the section.");
        Need(data >= 0x0C && data + 4 <= total, "BCA0: dictionary data offset " + data + ".");
        int info = at + data;
        entrySize = U16(b, info);
        int infoSize = U16(b, info + 2);
        Need(entrySize >= 1 && entrySize <= 0x40 && infoSize >= 4 && data + infoSize <= total, "BCA0: dictionary entry size " + entrySize + ".");
        int entries = info + 4;
        int nameAt = at + data + infoSize;
        Need(entries + count * entrySize <= start + size, "BCA0: dictionary entries leave the section.");
        Need(nameAt + count * 16 <= start + size, "BCA0: dictionary names leave the section.");
        offsets = new int[count];
        names = new string[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = entrySize == 4 ? (int)U32(b, entries + i * entrySize) : 0;
            names[i] = Ascii(b, nameAt + i * 16, 16);
        }
        return count;
    }
    static void Matrices(byte[] b, int start, int size, int anim, int pivotAt, int basisAt, int pivotCount, int basisCount, DqixNsbcaAnimation animation)
    {
        Need(pivotAt >= 0 && pivotAt <= basisAt && anim + basisAt <= start + size, "BCA0: matrix blocks (" + pivotAt + ", " + basisAt + ") leave the section.");
        // The pivot table is padded to a 4-byte boundary, so its size is not a clean multiple of six.
        // The number of entries that are actually referenced is exact; that is what gets read.
        int pivots = pivotCount;
        Need(anim + pivotAt + pivots * 6 <= start + size && pivotAt + pivots * 6 <= basisAt, "BCA0: " + pivots + " pivot matrix(es) at " + pivotAt + " overrun their table.");
        for (int i = 0; i < pivots; i++)
        {
            int at = anim + pivotAt + i * 6;
            int flags = U16(b, at);
            double a = S16(b, at + 2) / 4096.0;
            double sigma = S16(b, at + 4) / 4096.0;
            double one = (flags & 0x10) != 0 ? -1 : 1;
            // Decomp ground truth (NSBXX.h PivotMatrix, GetMatrixFromIndex): c is -/+b (sigma), d is -/+a.
            double c = (flags & 0x20) != 0 ? -sigma : sigma;
            double d = (flags & 0x40) != 0 ? -a : a;
            float[] m = new float[9];
            switch (flags & 0xF)
            {
                case 0: m[0] = (float)one; m[4] = (float)a; m[5] = (float)c; m[7] = (float)sigma; m[8] = (float)d; break;
                case 1: m[1] = (float)a; m[2] = (float)c; m[3] = (float)one; m[7] = (float)sigma; m[8] = (float)d; break;
                case 2: m[1] = (float)a; m[2] = (float)c; m[4] = (float)sigma; m[5] = (float)d; m[6] = (float)one; break;
                case 3: m[1] = (float)one; m[3] = (float)a; m[5] = (float)c; m[6] = (float)sigma; m[8] = (float)d; break;
                case 4: m[0] = (float)a; m[2] = (float)c; m[4] = (float)one; m[6] = (float)sigma; m[8] = (float)d; break;
                case 5: m[0] = (float)a; m[2] = (float)c; m[3] = (float)sigma; m[5] = (float)d; m[4] = (float)one; break;
                case 6: m[2] = (float)one; m[3] = (float)a; m[4] = (float)c; m[6] = (float)sigma; m[7] = (float)d; break;
                case 7: m[0] = (float)a; m[1] = (float)c; m[5] = (float)one; m[6] = (float)sigma; m[7] = (float)d; break;
                default: m[0] = (float)a; m[1] = (float)c; m[3] = (float)sigma; m[4] = (float)d; m[8] = (float)one; break;
            }
            animation.PivotMatrices.Add(m);
        }
        int bases = basisCount;
        Need(basisAt >= 0 && anim + basisAt + bases * 10 <= start + size, "BCA0: " + bases + " basis matrix(es) at " + basisAt + " leave the section.");
        for (int i = 0; i < bases; i++)
        {
            int at = anim + basisAt + i * 10;
            // Basis entries are five signed 16-bit words holding 13-bit 1.0.12 values (decomp
            // GetMatrixFromIndex / NSBXX.h BasisMatrix: int16_t data[5]). Rows 0 and 1 come from
            // data[0..4]; entry [1][2] packs five low bits; row 2 is the cross product of rows 0 and 1.
            int[] d = new int[5];
            for (int k = 0; k < 5; k++) d[k] = S16(b, at + k * 2);
            int[] raw = new int[6];
            long run = 0;
            run = run << 3 | (uint)(d[4] & 7);
            for (int k = 0; k < 5; k++)
            {
                raw[k] = d[k] >> 3;
                if (k < 4) run = run << 3 | (uint)(d[k] & 7);
            }
            raw[5] = (short)(run << 3) >> 3;
            double[] m = new double[9];
            for (int k = 0; k < 6; k++) m[k] = raw[k] / 4096.0;
            m[6] = m[1] * m[5] - m[2] * m[4];
            m[7] = m[2] * m[3] - m[0] * m[5];
            m[8] = m[0] * m[4] - m[1] * m[3];
            animation.BasisMatrices.Add(new float[] { (float)m[0], (float)m[3], (float)m[6], (float)m[1], (float)m[4], (float)m[7], (float)m[2], (float)m[5], (float)m[8] });
        }
    }
    static DqixNsbcaAnimation ReadAnimation(byte[] b, int start, int size, int offset, string name, string source)
    {
        int anim = start + offset;
        Need(offset >= 0 && anim + 0x14 <= start + size, "BCA0: animation \"" + name + "\" offset " + offset + " leaves the section.");
        Need(Stamp(b, anim) == "J\0AC", "BCA0: animation \"" + name + "\" stamp is not J.AC.");
        DqixNsbcaAnimation animation = new DqixNsbcaAnimation();
        animation.Source = source; animation.Name = name;
        animation.Frames = U16(b, anim + 4);
        animation.DeclaredTracks = U16(b, anim + 6);
        animation.UnknownHeader = S32(b, anim + 8);
        Need(animation.Frames >= 1 && animation.Frames <= 4096, "BCA0: animation \"" + name + "\" declares " + animation.Frames + " frames.");
        Need(animation.DeclaredTracks >= 1 && animation.DeclaredTracks <= 256, "BCA0: animation \"" + name + "\" declares " + animation.DeclaredTracks + " tracks.");
        int pivotAt = (int)U32(b, anim + 0x0C), basisAt = (int)U32(b, anim + 0x10);
        int[] trackAt = new int[animation.DeclaredTracks];
        for (int i = 0; i < animation.DeclaredTracks; i++)
        {
            trackAt[i] = U16(b, anim + 0x14 + i * 2);
            Need(trackAt[i] >= 0x14 + animation.DeclaredTracks * 2 && anim + trackAt[i] + 4 <= start + size,
                "BCA0: track " + i + " offset " + trackAt[i] + " leaves the animation.");
        }
        int usedPivot = 0, usedBasis = 0;
        for (int i = 0; i < animation.DeclaredTracks; i++)
        {
            DqixNsbcaTrack track = ReadTrack(b, start, size, anim, trackAt[i], i, animation);
            animation.Tracks.Add(track);
            if (!track.HasRotation) continue;
            for (int f = 0; f < track.RotationIndex.Length; f++)
            {
                if (track.RotationIsPivot[f]) { if (track.RotationIndex[f] + 1 > usedPivot) usedPivot = track.RotationIndex[f] + 1; }
                else if (track.RotationIndex[f] + 1 > usedBasis) usedBasis = track.RotationIndex[f] + 1;
            }
        }
        Matrices(b, start, size, anim, pivotAt, basisAt, usedPivot, usedBasis, animation);
        return animation;
    }
    static DqixNsbcaTrack ReadTrack(byte[] b, int start, int size, int anim, int offset, int index, DqixNsbcaAnimation animation)
    {
        int at = anim + offset;
        DqixNsbcaTrack track = new DqixNsbcaTrack();
        track.Index = index;
        track.Flags = U16(b, at);
        track.Target = U8(b, at + 3);
        int flags = track.Flags;
        int cursor = at + 4;
        int frames = animation.Frames;
        if ((flags & 1) != 0) return track;
        track.HasTranslation = ((flags >> 1) & 3) == 0;
        track.ConstantTranslation = (flags & 0x08) != 0 && (flags & 0x10) != 0 && (flags & 0x20) != 0;
        track.HasRotation = ((flags >> 6) & 3) == 0;
        track.ConstantRotation = (flags & 0x100) != 0;
        track.HasScale = ((flags >> 9) & 3) == 0;
        track.ConstantScale = (flags & 0x0800) != 0 && (flags & 0x1000) != 0 && (flags & 0x2000) != 0;
        if (track.HasTranslation)
        {
            track.TranslationX = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x08) != 0, false, "translation X", animation);
            track.TranslationY = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x10) != 0, false, "translation Y", animation);
            track.TranslationZ = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x20) != 0, false, "translation Z", animation);
            if (track.TranslationX == null || track.TranslationY == null || track.TranslationZ == null) track.HasTranslation = false;
        }
        if (track.HasRotation)
        {
            if ((flags & 0x100) != 0)
            {
                int matrix = U16(b, cursor); cursor += 4;
                track.RotationIndex = FillInt(frames, matrix & 0x7FFF);
                track.RotationIsPivot = FillBool(frames, (matrix & 0x8000) != 0);
            }
            else
            {
                RotationCurve(b, start, size, anim, ref cursor, animation, out track.RotationIndex, out track.RotationIsPivot);
                if (track.RotationIndex == null) track.HasRotation = false;
            }
        }
        if (track.HasScale)
        {
            track.ScaleX = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x0800) != 0, true, "scale X", animation);
            track.ScaleY = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x1000) != 0, true, "scale Y", animation);
            track.ScaleZ = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x2000) != 0, true, "scale Z", animation);
            if (track.ScaleX == null || track.ScaleY == null || track.ScaleZ == null) track.HasScale = false;
        }
        return track;
    }
    static double[] Axis(byte[] b, int start, int size, int anim, ref int cursor, int frames, bool constant, bool scale, string what, DqixNsbcaAnimation animation)
    {
        if (constant)
        {
            double value = S32(b, cursor) / 4096.0;
            cursor += scale ? 8 : 4;
            return Fill(frames, value);
        }
        int frameInfo = S32(b, cursor); cursor += 4;
        int offset = S32(b, cursor); cursor += 4;
        int begin = frameInfo & 0xFFFF;
        int end = (frameInfo >> 16) & 0xFFF;
        int width = (frameInfo >> 28) & 3;
        int rate = 1 << ((frameInfo >> 30) & 3);
        if (begin >= end)
        {
            if (animation != null && !animation.ConverterRejected)
            {
                animation.ConverterRejected = true;
                animation.ConverterRejectReason = "sampled " + what + " curve has start_frame " + begin + " >= end_frame " + end + " (apicula rejects the animation)";
            }
            return null;
        }
        Need(end <= frames, "BCA0: " + what + " curve range " + begin + ".." + end + " leaves " + frames + " frames.");
        int count = (end - begin + rate - 1) / rate;
        int sampleBytes = scale ? (width == 0 ? 8 : 4) : (width == 0 ? 4 : 2);
        Range(b, start, size, anim, offset, count * sampleBytes, what);
        double[] values = new double[frames];
        for (int i = 0; i < count; i++)
        {
            double value = width == 0 ? S32(b, anim + offset + i * sampleBytes) / 4096.0 : S16(b, anim + offset + i * sampleBytes) / 4096.0;
            int from = begin + i * rate;
            int to = Math.Min(frames, from + rate);
            for (int f = from; f < to; f++) values[f] = value;
        }
        for (int f = 0; f < begin && f < frames; f++) values[f] = values[begin];
        for (int f = end; f < frames; f++) values[f] = values[end - 1];
        return values;
    }
    static void RotationCurve(byte[] b, int start, int size, int anim, ref int cursor, DqixNsbcaAnimation animation, out int[] indices, out bool[] pivot)
    {
        int frameInfo = S32(b, cursor); cursor += 4;
        int offset = S32(b, cursor); cursor += 4;
        int begin = frameInfo & 0xFFFF;
        int end = (frameInfo >> 16) & 0xFFF;
        int rate = 1 << ((frameInfo >> 30) & 3);
        if (begin >= end)
        {
            if (!animation.ConverterRejected)
            {
                animation.ConverterRejected = true;
                animation.ConverterRejectReason = "sampled rotation curve has start_frame " + begin + " >= end_frame " + end + " (apicula rejects the animation)";
            }
            indices = null; pivot = null; return;
        }
        Need(end <= animation.Frames, "BCA0: rotation curve range " + begin + ".." + end + " leaves " + animation.Frames + " frames.");
        int count = (end - begin + rate - 1) / rate;
        Range(b, start, size, anim, offset, count * 2, "rotation");
        indices = new int[animation.Frames];
        pivot = new bool[animation.Frames];
        for (int i = 0; i < count; i++)
        {
            int value = U16(b, anim + offset + i * 2);
            int from = begin + i * rate;
            int to = Math.Min(animation.Frames, from + rate);
            for (int f = from; f < to; f++) { indices[f] = value & 0x7FFF; pivot[f] = (value & 0x8000) != 0; }
        }
        for (int f = 0; f < begin && f < animation.Frames; f++) { indices[f] = indices[begin]; pivot[f] = pivot[begin]; }
        for (int f = end; f < animation.Frames; f++) { indices[f] = indices[end - 1]; pivot[f] = pivot[end - 1]; }
    }
    public static string Describe(List<DqixNsbcaAnimation> animations)
    {
        if (animations == null || animations.Count == 0) return "BCA0: no animations.";
        if (animations.Count == 1) return animations[0].Describe();
        int frames = 0, tracks = 0;
        foreach (DqixNsbcaAnimation animation in animations) { frames += animation.Frames; tracks += animation.Tracks.Count; }
        return "BCA0: " + animations.Count + " skeletal clip(s), " + frames + " frame(s) in total, " + tracks + " track(s); first is \"" + animations[0].Name + "\".";
    }
    static string Array(double[] values)
    {
        StringBuilder text = new StringBuilder("[");
        for (int i = 0; i < values.Length; i++) { if (i > 0) text.Append(","); text.Append(values[i].ToString("0.#########", CultureInfo.InvariantCulture)); }
        return text.Append(']').ToString();
    }
    static string Escape(string value) { return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
    public static string ToJson(List<DqixNsbcaAnimation> animations)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\"kind\":\"nsbca\",\"animations\":[");
        for (int a = 0; a < animations.Count; a++)
        {
            DqixNsbcaAnimation animation = animations[a];
            if (a > 0) json.Append(",");
            json.Append("{\"name\":\"").Append(Escape(animation.Name)).Append("\",\"frames\":").Append(animation.Frames)
                .Append(",\"pivotMatrices\":").Append(animation.PivotMatrices.Count)
                .Append(",\"basisMatrices\":").Append(animation.BasisMatrices.Count)
                .Append(",\"tracks\":[");
            for (int t = 0; t < animation.Tracks.Count; t++)
            {
                DqixNsbcaTrack track = animation.Tracks[t];
                if (t > 0) json.Append(",");
                json.Append("{\"index\":").Append(track.Index).Append(",\"target\":").Append(track.Target)
                    .Append(",\"flags\":").Append(track.Flags)
                    .Append(",\"translation\":").Append(track.HasTranslation ? "true" : "false")
                    .Append(",\"rotation\":").Append(track.HasRotation ? "true" : "false")
                    .Append(",\"scale\":").Append(track.HasScale ? "true" : "false");
                if (track.HasTranslation)
                    json.Append(",\"translationX\":").Append(Array(track.TranslationX))
                        .Append(",\"translationY\":").Append(Array(track.TranslationY))
                        .Append(",\"translationZ\":").Append(Array(track.TranslationZ));
                if (track.HasScale)
                    json.Append(",\"scaleX\":").Append(Array(track.ScaleX)).Append(",\"scaleY\":").Append(Array(track.ScaleY)).Append(",\"scaleZ\":").Append(Array(track.ScaleZ));
                if (track.HasRotation)
                {
                    json.Append(",\"rotationPerFrame\":[");
                    for (int f = 0; f < animation.Frames; f++)
                    {
                        if (f > 0) json.Append(",");
                        float[] m = animation.RotationAt(f, t);
                        json.Append('[');
                        if (m == null) json.Append("null");
                        else for (int k = 0; k < 9; k++) { if (k > 0) json.Append(","); json.Append(m[k].ToString("0.#########", CultureInfo.InvariantCulture)); }
                        json.Append(']');
                    }
                    json.Append(']');
                }
                json.Append('}');
            }
            json.Append("]}");
        }
        return json.Append("]}").ToString();
    }
}
// Applying a clip to a model. A track drives one bone by index, so the pose is a pure function of
// the clip's frame and the model's rest transforms: bone local transform = track translation,
// rotation and scale where the clip has them, the model's own rest values where it does not. World
// transforms compose parent-first, with parent scale applied to the child's local translation, and
// a joint's position is the translation of its world transform.
//
// What this does NOT do: it does not deform the mesh. DQIX binds shape vertices to bones through
// node weights (SBC/NODEMIX) that this reader only partly parses, so vertex skinning is not applied
// and is not claimed. What moves here is the skeleton the clip actually animates, which is enough
// to show that a chosen clip does something measurable and to export it for a real rig.
public sealed class DqixModelPoseShape
{
    public int ShapeIndex;
    public string Name;
    public string Skin;
    public readonly List<float[]> Positions = new List<float[]>();
    public readonly List<int> Triangles = new List<int>();
}

public sealed class DqixModelPose
{
    public string ModelName, ClipName, Source;
    public int Frame, Frames, AppliedTracks, UnboundTracks;
    public readonly List<string> NodeNames = new List<string>();
    public readonly List<int> Parents = new List<int>();
    public readonly List<float[]> Positions = new List<float[]>();
    // The same frame applied to the mesh: one entry per shape the render script binds to bones.
    public readonly List<DqixModelPoseShape> Shapes = new List<DqixModelPoseShape>();
    public int PosedVertices, PosedTriangles;
    public float MaxMotion, MaxVertexMotion;
    public string MostMovedNode, MostMovedShape;
    public string Describe()
    {
        string text = "BCA0 pose \"" + ClipName + "\" at frame " + Frame + "/" + Frames + ": " + AppliedTracks + " track(s) bound to bones";
        if (UnboundTracks > 0) text += ", " + UnboundTracks + " outside the model";
        text += "; " + NodeNames.Count + " joint(s) positioned";
        if (Shapes.Count > 0)
        {
            text += "; mesh skinned: " + PosedVertices + " vertex/vertices and " + PosedTriangles + " triangle(s) in " + Shapes.Count + " shape(s)";
            if (MaxVertexMotion > 0 && MostMovedShape != null)
                text += ", \"" + MostMovedShape + "\" moves " + MaxVertexMotion.ToString("0.###", CultureInfo.InvariantCulture) + " unit(s)";
        }
        if (MaxMotion > 0 && MostMovedNode != null)
            text += ", \"" + MostMovedNode + "\" moves " + MaxMotion.ToString("0.###", CultureInfo.InvariantCulture) + " unit(s) from frame 0";
        return text + ".";
    }
}
public static class DqixModelPoseBuilder
{
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    // Rotation is row-major 3x3; scale is per-axis; the transform maps x to R*(S*x) + t.
    static double[] Multiply(double[] left, double[] right)
    {
        double[] product = new double[9];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                product[r * 3 + c] = left[r * 3] * right[c] + left[r * 3 + 1] * right[3 + c] + left[r * 3 + 2] * right[6 + c];
        return product;
    }
    static double[] Apply(double[] rotation, double[] scale, double[] vector)
    {
        double[] scaled = new double[] { scale[0] * vector[0], scale[1] * vector[1], scale[2] * vector[2] };
        return new double[]
        {
            rotation[0] * scaled[0] + rotation[1] * scaled[1] + rotation[2] * scaled[2],
            rotation[3] * scaled[0] + rotation[4] * scaled[1] + rotation[5] * scaled[2],
            rotation[6] * scaled[0] + rotation[7] * scaled[1] + rotation[8] * scaled[2]
        };
    }
    static double[] Rest(DqixNsbmdNode node) { double[] m = new double[9]; for (int i = 0; i < 9; i++) m[i] = node.Rotation[i]; return m; }
    public static DqixModelPose Build(DqixNsbmdModel model, DqixNsbcaAnimation animation, int frame)
    {
        Need(model != null, "A parsed model is required for a pose.");
        Need(animation != null, "A parsed clip is required for a pose.");
        Need(model.Nodes.Count > 0, "Model \"" + model.ModelName + "\" has no bones to pose.");
        int at = frame;
        if (at < 0) at = 0;
        if (at >= animation.Frames) at = animation.Frames - 1;
        DqixModelPose pose = new DqixModelPose();
        pose.ModelName = model.ModelName; pose.ClipName = animation.Name; pose.Source = animation.Source;
        pose.Frame = at; pose.Frames = animation.Frames;
        DqixNsbcaTrack[] tracks = new DqixNsbcaTrack[model.Nodes.Count];
        foreach (DqixNsbcaTrack track in animation.Tracks)
        {
            if (track.Target >= 0 && track.Target < tracks.Length)
            {
                if (tracks[track.Target] == null) { tracks[track.Target] = track; pose.AppliedTracks++; }
            }
            else pose.UnboundTracks++;
        }
        int count = model.Nodes.Count;
        double[][] worldRotation = new double[count][];
        double[][] worldScale = new double[count][];
        double[][] worldPosition = new double[count][];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            Need(node.Index == i, "Node " + i + " reports index " + node.Index + "; the pose needs the file's own node order.");
            double[] rotation = Rest(node);
            double[] scale = new double[] { node.Scale[0], node.Scale[1], node.Scale[2] };
            double[] position = new double[] { node.Translation[0], node.Translation[1], node.Translation[2] };
            DqixNsbcaTrack track = tracks[i];
            if (track != null)
            {
                track.TargetName = node.Name;
                if (track.HasTranslation)
                    position = new double[] { track.TranslationX[at], track.TranslationY[at], track.TranslationZ[at] };
                if (track.HasRotation)
                {
                    float[] matrix = animation.RotationAt(at, track.Index);
                    if (matrix != null) { rotation = new double[9]; for (int k = 0; k < 9; k++) rotation[k] = matrix[k]; }
                }
                if (track.HasScale) scale = new double[] { track.ScaleX[at], track.ScaleY[at], track.ScaleZ[at] };
            }
            if (node.Parent >= 0 && node.Parent < count && node.Parent < i)
            {
                int parent = node.Parent;
                worldRotation[i] = Multiply(worldRotation[parent], rotation);
                worldScale[i] = new double[] { worldScale[parent][0] * scale[0], worldScale[parent][1] * scale[1], worldScale[parent][2] * scale[2] };
                double[] offset = Apply(worldRotation[parent], worldScale[parent], position);
                worldPosition[i] = new double[] { offset[0] + worldPosition[parent][0], offset[1] + worldPosition[parent][1], offset[2] + worldPosition[parent][2] };
            }
            else
            {
                worldRotation[i] = rotation;
                worldScale[i] = scale;
                worldPosition[i] = position;
            }
            pose.NodeNames.Add(node.Name);
            pose.Parents.Add(node.Parent);
            pose.Positions.Add(new float[] { (float)worldPosition[i][0], (float)worldPosition[i][1], (float)worldPosition[i][2] });
        }
        // The world transform of a node maps its own local space to world space: rotation*scale in
        // the upper 3x3 and the world position in the last column.
        double[][] world = new double[count][];
        for (int i = 0; i < count; i++)
        {
            double[] matrix = new double[12];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++) matrix[r * 3 + c] = worldRotation[i][r * 3 + c] * worldScale[i][c];
            matrix[9] = worldPosition[i][0]; matrix[10] = worldPosition[i][1]; matrix[11] = worldPosition[i][2];
            world[i] = matrix;
        }
        SkinShapes(model, pose, world);
        return pose;
    }
    // Fractional-frame overload used by the native thumbnail generator: the converter path samples
    // DAE joint matrices with smooth row-scaled decomposition and shortest-arc slerp (DqixModelSkin),
    // so the native pose uses the exact same interpolation between NSBCA frames.
    public static DqixModelPose Build(DqixNsbmdModel model, DqixNsbcaAnimation animation, double frame)
    {
        Need(model != null, "A parsed model is required for a pose.");
        Need(animation != null, "A parsed clip is required for a pose.");
        Need(model.Nodes.Count > 0, "Model \"" + model.ModelName + "\" has no bones to pose.");
        int frames = animation.Frames < 1 ? 1 : animation.Frames;
        double at = frame;
        if (double.IsNaN(at) || double.IsInfinity(at) || at < 0) at = 0;
        if (at > frames - 1) at = frames - 1;
        int k = (int)Math.Floor(at);
        if (k < 0) k = 0;
        if (k > frames - 1) k = frames - 1;
        double u = at - k;
        if (k >= frames - 1 || !(u > 0)) u = 0;
        int k1 = u > 0 ? k + 1 : k;
        DqixModelPose pose = new DqixModelPose();
        pose.ModelName = model.ModelName; pose.ClipName = animation.Name; pose.Source = animation.Source;
        pose.Frame = k; pose.Frames = frames;
        DqixNsbcaTrack[] tracks = new DqixNsbcaTrack[model.Nodes.Count];
        foreach (DqixNsbcaTrack track in animation.Tracks)
        {
            if (track.Target >= 0 && track.Target < tracks.Length)
            {
                if (tracks[track.Target] == null) { tracks[track.Target] = track; pose.AppliedTracks++; }
            }
            else pose.UnboundTracks++;
        }
        int count = model.Nodes.Count;
        Matrix3D[] nodeWorld = new Matrix3D[count];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            Need(node.Index == i, "Node " + i + " reports index " + node.Index + "; the pose needs the file's own node order.");
            DqixNsbcaTrack track = tracks[i];
            if (track != null) track.TargetName = node.Name;
            Matrix3D local = NodeLocalMatrix(node, track, animation, k);
            if (u > 0)
                local = DqixModelSkin.InterpolateSmooth(local, NodeLocalMatrix(node, track, animation, k1), u);
            if (node.Parent >= 0 && node.Parent < count && node.Parent < i) local.Append(nodeWorld[node.Parent]);
            nodeWorld[i] = local;
            pose.NodeNames.Add(node.Name);
            pose.Parents.Add(node.Parent);
            pose.Positions.Add(new float[] { (float)local.OffsetX, (float)local.OffsetY, (float)local.OffsetZ });
        }
        double[][] world = new double[count][];
        for (int i = 0; i < count; i++) world[i] = WorldFromMatrix(nodeWorld[i]);
        SkinShapes(model, pose, world);
        return pose;
    }
    static Matrix3D NodeLocalMatrix(DqixNsbmdNode node, DqixNsbcaTrack track, DqixNsbcaAnimation animation, int at)
    {
        double[] rotation = Rest(node);
        double[] scale = new double[] { node.Scale[0], node.Scale[1], node.Scale[2] };
        double[] position = new double[] { node.Translation[0], node.Translation[1], node.Translation[2] };
        if (track != null)
        {
            if (track.HasTranslation && track.TranslationX != null && at < track.TranslationX.Length)
                position = new double[] { track.TranslationX[at], track.TranslationY[at], track.TranslationZ[at] };
            if (track.HasRotation && animation != null)
            {
                float[] matrix = animation.RotationAt(at, track.Index);
                if (matrix != null) { rotation = new double[9]; for (int q = 0; q < 9; q++) rotation[q] = matrix[q]; }
            }
            if (track.HasScale && track.ScaleX != null && at < track.ScaleX.Length)
                scale = new double[] { track.ScaleX[at], track.ScaleY[at], track.ScaleZ[at] };
        }
        double l0 = rotation[0] * scale[0], l1 = rotation[1] * scale[1], l2 = rotation[2] * scale[2];
        double l3 = rotation[3] * scale[0], l4 = rotation[4] * scale[1], l5 = rotation[5] * scale[2];
        double l6 = rotation[6] * scale[0], l7 = rotation[7] * scale[1], l8 = rotation[8] * scale[2];
        // Row-vector WPF matrix matching DqixModelGeometry.Matrix (rows are the transposed linear block).
        return new Matrix3D(l0, l3, l6, 0, l1, l4, l7, 0, l2, l5, l8, 0, position[0], position[1], position[2], 1);
    }
    static double[] WorldFromMatrix(Matrix3D m)
    {
        return new double[]
        {
            m.M11, m.M21, m.M31, m.M12, m.M22, m.M32, m.M13, m.M23, m.M33,
            m.OffsetX, m.OffsetY, m.OffsetZ
        };
    }
    // The skinning equation the render script describes. A single-bone mesh is drawn with that
    // bone's world matrix (its vertices are stored in bone space); a blended mesh is the weighted
    // sum of each bone's world matrix times that bone's inverse bind matrix (column-major 3x4).
    // Vertices are the stored position under that matrix. A shape the script never draws keeps no
    // posed copy: its storage space is unknown, and guessing one would be worse than reporting it.
    static void SkinShapes(DqixNsbmdModel model, DqixModelPose pose, double[][] world)
    {
        foreach (DqixNsbmdShape shape in model.Shapes)
        {
            DqixNsbmdSkin skin = null;
            foreach (DqixNsbmdSkin candidate in model.Skins) if (candidate.MeshIndex == shape.Index) { skin = candidate; break; }
            if (skin == null || skin.Expression == null || shape.Positions.Count == 0) continue;
            double[] matrix = SkinMatrix(model, skin, world);
            if (matrix == null) continue;
            DqixModelPoseShape posed = new DqixModelPoseShape();
            posed.ShapeIndex = shape.Index; posed.Name = shape.Name; posed.Skin = skin.Describe();
            // Match the converter/OBJ preview geometry exactly: per-vertex restored matrix slots
            // and GPU scale are applied after the skin expression (see export vertices).
            var matrixCache = new Dictionary<int, double[]> { { -1, matrix } };
            for (int v = 0; v < shape.Positions.Count; v++)
            {
                int slot = v < shape.VertexSlots.Count ? shape.VertexSlots[v] : -1;
                double[] vertexMatrix;
                if (!matrixCache.TryGetValue(slot, out vertexMatrix))
                {
                    DqixSkinExpression restored = null;
                    if (slot >= 0 && !shape.Restored.TryGetValue(slot, out restored)) restored = null;
                    vertexMatrix = restored != null ? DqixNsbmdExport.EvaluatePreviewSkin(model, restored, world) : null;
                    if (vertexMatrix == null) vertexMatrix = matrix;
                    matrixCache[slot] = vertexMatrix;
                }
                float[] scale = v < shape.VertexScales.Count ? shape.VertexScales[v] : null;
                double[] m = DqixNsbmdExport.ScalePreviewMatrix(vertexMatrix, scale);
                float[] position = shape.Positions[v];
                double x = position[0], y = position[1], z = position[2];
                posed.Positions.Add(new float[]
                {
                    (float)(m[0] * x + m[1] * y + m[2] * z + m[9]),
                    (float)(m[3] * x + m[4] * y + m[5] * z + m[10]),
                    (float)(m[6] * x + m[7] * y + m[8] * z + m[11])
                });
            }
            posed.Triangles.AddRange(shape.Triangles);
            pose.Shapes.Add(posed);
            pose.PosedVertices += posed.Positions.Count;
            pose.PosedTriangles += posed.Triangles.Count / 3;
        }
    }
    // Preview geometry contract: a render-script scale (x32) scales the linear 3x3 block
    // while the node hierarchy translation stays in node units (EvaluatePreviewSkin).
    static double[] SkinMatrix(DqixNsbmdModel model, DqixNsbmdSkin skin, double[][] world)
    {
        return skin.Expression == null ? null : DqixNsbmdExport.EvaluatePreviewSkin(model, skin.Expression, world);
    }
    // One frame's motion against frame 0: what an export of that frame actually shows. The clip-wide
    // maximum is a different question, and reading it here made a frame-0 export claim motion it does
    // not have and a moved frame report zero.
    public static void MeasureAgainst(DqixModelPose baseline, DqixModelPose pose)
    {
        if (baseline == null || pose == null) return;
        pose.MaxMotion = 0; pose.MaxVertexMotion = 0; pose.MostMovedNode = null; pose.MostMovedShape = null;
        for (int i = 0; i < baseline.Positions.Count && i < pose.Positions.Count; i++)
        {
            double dx = pose.Positions[i][0] - baseline.Positions[i][0];
            double dy = pose.Positions[i][1] - baseline.Positions[i][1];
            double dz = pose.Positions[i][2] - baseline.Positions[i][2];
            float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (distance > pose.MaxMotion) { pose.MaxMotion = distance; pose.MostMovedNode = pose.NodeNames[i]; }
        }
        for (int s = 0; s < baseline.Shapes.Count && s < pose.Shapes.Count; s++)
        {
            DqixModelPoseShape before = baseline.Shapes[s], after = pose.Shapes[s];
            for (int v = 0; v < before.Positions.Count && v < after.Positions.Count; v++)
            {
                double dx = after.Positions[v][0] - before.Positions[v][0];
                double dy = after.Positions[v][1] - before.Positions[v][1];
                double dz = after.Positions[v][2] - before.Positions[v][2];
                float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distance > pose.MaxVertexMotion) { pose.MaxVertexMotion = distance; pose.MostMovedShape = before.Name; }
            }
        }
    }
    // Motion is measured against frame 0 across the clip so a caller can say whether a clip actually
    // moves anything, instead of only naming it. At most 32 frames are sampled.
    public static DqixModelPose Motion(DqixNsbmdModel model, DqixNsbcaAnimation animation)
    {
        DqixModelPose first = Build(model, animation, 0);
        DqixModelPose last = first;
        int step = Math.Max(1, animation.Frames / 32);
        for (int frame = step; frame < animation.Frames; frame += step)
        {
            DqixModelPose sample = Build(model, animation, frame);
            for (int i = 0; i < first.Positions.Count && i < sample.Positions.Count; i++)
            {
                double dx = sample.Positions[i][0] - first.Positions[i][0];
                double dy = sample.Positions[i][1] - first.Positions[i][1];
                double dz = sample.Positions[i][2] - first.Positions[i][2];
                float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distance > first.MaxMotion) { first.MaxMotion = distance; first.MostMovedNode = first.NodeNames[i]; }
            }
            if (first.PosedVertices > 0 && first.PosedVertices <= 40000)
            {
                for (int s = 0; s < first.Shapes.Count && s < sample.Shapes.Count; s++)
                {
                    DqixModelPoseShape before = first.Shapes[s], after = sample.Shapes[s];
                    for (int v = 0; v < before.Positions.Count && v < after.Positions.Count; v++)
                    {
                        double dx = after.Positions[v][0] - before.Positions[v][0];
                        double dy = after.Positions[v][1] - before.Positions[v][1];
                        double dz = after.Positions[v][2] - before.Positions[v][2];
                        float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (distance > first.MaxVertexMotion) { first.MaxVertexMotion = distance; first.MostMovedShape = before.Name; }
                    }
                }
            }
            last = sample;
        }
        return first;
    }
}
// Panel-side adapter: pose one attached clip onto one model file and export the posed skeleton as an
// OBJ (joints and bone lines at the chosen frame) plus a JSON of per-frame world joint positions.
public static class DqixModelPoseActions
{
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string Stem(string path) { string name = Path.GetFileNameWithoutExtension(path); return String.IsNullOrEmpty(name) ? "model" : name; }
    public static DqixNsbcaAnimation LoadClip(DqixAnimationMember clip)
    {
        Need(clip != null, "A clip member is required.");
        Need(String.Equals(clip.Kind, "nsbca", StringComparison.OrdinalIgnoreCase), "Clip \"" + clip.Name + "\" is " + clip.Kind + ", which is not a skeletal clip.");
        byte[] bytes = File.ReadAllBytes(clip.Path);
        Need(bytes.Length <= DqixNsbca.MaxBytes, "Clip size " + bytes.Length + " exceeds the limit.");
        List<DqixNsbcaAnimation> animations = DqixNsbca.Read(bytes, clip.Path);
        Need(animations.Count >= 1, "Clip \"" + clip.Name + "\" holds no animation.");
        return animations[0];
    }
    // A small software render of the posed mesh, for the Models tab: the same rasterizer the prepared
    // model view uses, fed the vertices the skinning equation produced for this frame instead of a
    // converted file. Off-screen and bounded, so it can be drawn in a panel without a GPU.
    public static System.Drawing.Bitmap RenderBitmap(DqixAnimationMember clip, string modelPath, int frame, int width, int height)
    {
        Need(!String.IsNullOrEmpty(modelPath), "A model path is required before a native pose can be rendered.");
        DqixNsbcaAnimation animation = LoadClip(clip);
        DqixNsbmdModel model = DqixNsbmd.ReadWithTextures(modelPath);
        DqixModelPose pose = DqixModelPoseBuilder.Build(model, animation, frame);
        Need(pose.Shapes.Count > 0, "Clip \"" + animation.Name + "\" poses no mesh on model \"" + model.ModelName + "\" ("
            + model.UnskinnedShapeCount + " shape(s) have no draw instruction).");
        List<DqixModelPart> parts = new List<DqixModelPart>();
        double minX = Double.MaxValue, minY = Double.MaxValue, minZ = Double.MaxValue;
        double maxX = Double.MinValue, maxY = Double.MinValue, maxZ = Double.MinValue;
        foreach (DqixModelPoseShape shape in pose.Shapes)
        {
            DqixModelPart part = new DqixModelPart();
            part.ModelName = model.ModelName;
            part.MaterialName = "shape" + shape.ShapeIndex;
            part.Disposition = "native-pose";
            part.HasFlatColor = true;
            part.NativeAlpha = 31;
            part.FlatR = 90 + (shape.ShapeIndex * 61) % 140;
            part.FlatG = 120 + (shape.ShapeIndex * 97) % 110;
            part.FlatB = 150 + (shape.ShapeIndex * 37) % 100;
            foreach (float[] position in shape.Positions)
            {
                part.Positions.Add(new Point3D(position[0], position[1], position[2]));
                minX = Math.Min(minX, position[0]); minY = Math.Min(minY, position[1]); minZ = Math.Min(minZ, position[2]);
                maxX = Math.Max(maxX, position[0]); maxY = Math.Max(maxY, position[1]); maxZ = Math.Max(maxZ, position[2]);
            }
            part.Indices.AddRange(shape.Triangles);
            if (part.Indices.Count >= 3) parts.Add(part);
        }
        Need(parts.Count > 0, "The posed mesh has no triangles to render.");
        double radius = Math.Max(0.5, Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)) * 0.5);
        DqixModelCamera camera = new DqixModelCamera();
        camera.Center = new Point3D((minX + maxX) / 2, (minY + maxY) / 2, (minZ + maxZ) / 2);
        camera.Radius = radius;
        camera.Distance = radius * 2.8;
        camera.Yaw = 0.6; camera.Pitch = 0.2;
        int w = Math.Max(64, Math.Min(512, width)), h = Math.Max(64, Math.Min(512, height));
        DqixModelFrame target = new DqixModelFrame(w, h, 28, 32, 42);
        DqixModelRasterizer.Render(target, camera, parts, null, new DqixModelRasterOptions { DrawTextured = false, TwoSided = false, HonorDoubleSided = true }, System.Threading.CancellationToken.None);
        return target.ToBitmap();
    }

    public static string Summary(DqixAnimationMember clip, string modelPath, int frame)
    {
        DqixNsbcaAnimation animation = LoadClip(clip);
        DqixNsbmdModel model = DqixNsbmd.ReadWithTextures(modelPath);
        DqixModelPose pose = DqixModelPoseBuilder.Motion(model, animation);
        pose.Frame = Math.Max(0, Math.Min(frame, animation.Frames - 1));
        return animation.Describe() + " " + pose.Describe();
    }
    public static string Export(DqixAnimationMember clip, string modelPath, int frame, string destinationDirectory)
    {
        Need(!String.IsNullOrEmpty(destinationDirectory), "A destination directory is required.");
        DqixNsbcaAnimation animation = LoadClip(clip);
        DqixNsbmdModel model = DqixNsbmd.ReadWithTextures(modelPath);
        DqixModelPose pose = DqixModelPoseBuilder.Build(model, animation, frame);
        // The export states how far the clip moves this model, so a reader can tell an animated
        // clip from a static one without loading the JSON.
        DqixModelPose baseline = pose.Frame == 0 ? null : DqixModelPoseBuilder.Build(model, animation, 0);
        if (baseline != null) DqixModelPoseBuilder.MeasureAgainst(baseline, pose);
        Directory.CreateDirectory(destinationDirectory);
        string stem = Stem(modelPath) + "." + Stem(clip.Name) + ".f" + pose.Frame;
        string objPath = Path.Combine(destinationDirectory, stem + ".pose.obj");
        string jsonPath = Path.Combine(destinationDirectory, stem + ".pose.json");
        Need(!File.Exists(objPath) && !File.Exists(jsonPath), "Pose export refuses to overwrite " + stem + ".");
        StringBuilder obj = new StringBuilder();
        obj.Append("# DQIX posed skeleton from ").Append(Path.GetFileName(modelPath)).Append(" and ").Append(clip.Name).Append("\r\n");
        obj.Append("# ").Append(pose.Describe()).Append("\r\n");
        for (int i = 0; i < pose.Positions.Count; i++)
            obj.Append("v ").Append(pose.Positions[i][0].ToString("0.####", CultureInfo.InvariantCulture)).Append(' ')
                .Append(pose.Positions[i][1].ToString("0.####", CultureInfo.InvariantCulture)).Append(' ')
                .Append(pose.Positions[i][2].ToString("0.####", CultureInfo.InvariantCulture)).Append("\r\n");
        for (int i = 0; i < pose.Parents.Count; i++)
            if (pose.Parents[i] >= 0) obj.Append("l ").Append(pose.Parents[i] + 1).Append(' ').Append(i + 1).Append("\r\n");
        int start = pose.Positions.Count;
        foreach (DqixModelPoseShape shape in pose.Shapes)
        {
            obj.Append("g ").Append(shape.Name).Append("\r\n");
            foreach (float[] position in shape.Positions)
                obj.Append("v ").Append(position[0].ToString("0.####", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(position[1].ToString("0.####", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(position[2].ToString("0.####", CultureInfo.InvariantCulture)).Append("\r\n");
            for (int t = 0; t + 2 < shape.Triangles.Count; t += 3)
                obj.Append("f ").Append(start + shape.Triangles[t] + 1).Append(' ').Append(start + shape.Triangles[t + 1] + 1)
                    .Append(' ').Append(start + shape.Triangles[t + 2] + 1).Append("\r\n");
            start += shape.Positions.Count;
        }
        File.WriteAllText(objPath, obj.ToString());
        File.WriteAllText(jsonPath, PoseJson(model, animation, pose));
        return "exported " + Path.GetFileName(objPath) + ": " + pose.Positions.Count + " joint(s), " + pose.AppliedTracks
            + " bound track(s), max motion " + pose.MaxMotion.ToString("0.###", CultureInfo.InvariantCulture) + " unit(s), "
            + pose.PosedVertices + " skinned vertex/vertices and " + pose.PosedTriangles + " triangle(s), max vertex motion "
            + pose.MaxVertexMotion.ToString("0.###", CultureInfo.InvariantCulture) + " unit(s).";
    }
    static string PoseJson(DqixNsbmdModel model, DqixNsbcaAnimation animation, DqixModelPose pose)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\"model\":\"").Append(Escape(model.ModelName)).Append("\",\"clip\":\"").Append(Escape(animation.Name))
            .Append("\",\"frames\":").Append(animation.Frames).Append(",\"frame\":").Append(pose.Frame)
            .Append(",\"posedVertices\":").Append(pose.PosedVertices).Append(",\"posedTriangles\":").Append(pose.PosedTriangles)
            .Append(",\"posedVertexMotion\":").Append(pose.MaxVertexMotion.ToString("0.####", CultureInfo.InvariantCulture))
            .Append(",\"sampledFrames\":[");
        int step = Math.Max(1, animation.Frames / 32);
        int written = 0;
        for (int frame = 0; frame < animation.Frames; frame += step)
        {
            DqixModelPose sample = DqixModelPoseBuilder.Build(model, animation, frame);
            if (written > 0) json.Append(",");
            json.Append("{\"frame\":").Append(frame).Append(",\"joints\":[");
            for (int i = 0; i < sample.Positions.Count; i++)
            {
                if (i > 0) json.Append(",");
                json.Append('[').Append(sample.Positions[i][0].ToString("0.####", CultureInfo.InvariantCulture)).Append(",")
                    .Append(sample.Positions[i][1].ToString("0.####", CultureInfo.InvariantCulture)).Append(",")
                    .Append(sample.Positions[i][2].ToString("0.####", CultureInfo.InvariantCulture)).Append(']');
            }
            json.Append("]}");
            written++;
        }
        json.Append("],\"nodes\":[");
        for (int i = 0; i < pose.NodeNames.Count; i++)
        {
            if (i > 0) json.Append(",");
            json.Append("{\"index\":").Append(i).Append(",\"name\":\"").Append(Escape(pose.NodeNames[i]))
                .Append("\",\"parent\":").Append(pose.Parents[i]).Append('}');
        }
        return json.Append("]}").ToString();
    }
    static string Escape(string value) { return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
}
// A text resource: the string tables the menu and message packs ship one per language
// (str_dc_en.bin, str_da10_fr.bin, ...). Measured on 35 of them: a 16-byte header of four u32 -
// record count, the byte offset of the string block, that block's size, and how many strings it
// holds - followed by the string block itself, NUL-terminated UTF-8/ASCII in this ROM's languages.
// The command records before the block are not interpreted: they are what binds a string to a slot,
// and this reader exposes the text, not the binding.
public sealed class DqixTextTable
{
    public const int MaxBytes = 8388608;
    public string Source;
    public int RecordCount, BlobOffset, BlobSize, DeclaredStrings;
    public readonly List<string> Strings = new List<string>();
    // One line per string: the encoding used for it, and whether the table proved it or the
    // reader guessed it from the block. A record is never labelled ASCII just because it parsed.
    public readonly List<string> RecordEncodings = new List<string>();
    public string EncodingName;
    // Menu order: one entry per string parameter, in instruction order. The rule is the game's own
    // Script reader: Script::ExecuteSingleInstruction 0x020307D0 and Script::GetDataString 0x02030A84.
    public sealed class TextSlot
    {
        public int Instruction, Opcode, Parameter, ParameterOffset, ByteOffset, StringIndex;
        public string Text, Evidence;
        public bool OnStringStart;
    }
    public readonly List<TextSlot> MenuOrder = new List<TextSlot>();
    public int InstructionCount, InstructionEnd, InstructionPadding;
    public bool InstructionsLand;
    // A table whose own header says there is no string block: instructions only, no strings. That is
    // a real table (bm_dama_txt.bin and 325 like it), not a broken one.
    public bool InstructionsOnly;
    // Bytes after the string block: 0-15 of 0xFF. Not part of the table.
    public int TailBytes;
    // The <...> markup found in the strings, in first-seen order with occurrence counts. Tokens are
    // game data: listed and counted here, never stripped, translated or re-encoded.
    public readonly List<string> Tokens = new List<string>();
    public readonly List<int> TokenCounts = new List<int>();
    public readonly List<string> UnknownTokens = new List<string>();
    public int TokenOccurrences, ConditionalTokens, UnbalancedConditionals;
    public bool ConditionalsBalanced = true;

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int I32(byte[] b, int p) { return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }

    // Header-only acceptance, so a caller with the first 0x20 bytes can route a file without
    // parsing it. The block's first byte must not be 0: it is the start of the first string. The
    // old rule demanded printable ASCII there and dropped 33 real tables whose first string is
    // Japanese (the presetdt_* files); a high byte is a proven encoding case, not a rejection.
    public static bool Looks(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 0x20 || bytes.Length > MaxBytes) return false;
        int records = I32(bytes, 0), blob = I32(bytes, 4), size = I32(bytes, 8), strings = I32(bytes, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (blob < 0x10 || blob > bytes.Length) return false;
        if (size < 0) return false;
        if (blob == bytes.Length) return size == 0 && strings == 0;
        if (size <= 0 || blob + size > bytes.Length) return false;
        if (strings <= 0 || strings > 65536) return false;
        return bytes[blob] != 0;
    }

    public static DqixTextTable Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x20, "Text table is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "Text table size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        DqixTextTable table = new DqixTextTable();
        table.Source = source;
        table.RecordCount = I32(bytes, 0);
        table.BlobOffset = I32(bytes, 4);
        table.BlobSize = I32(bytes, 8);
        table.DeclaredStrings = I32(bytes, 0xC);
        Need(table.RecordCount > 0 && table.RecordCount <= 65536, "not a text table: record count " + table.RecordCount + " is outside 1..65536.");
        Need(table.BlobOffset >= 0x10 && table.BlobOffset <= bytes.Length, "Text string block offset " + table.BlobOffset + " is outside the file.");
        if (table.BlobOffset == bytes.Length)
        {
            // Rule 4: no room for a block. The text for these instructions sits on another screen
            // (the same asset folder holds bm_dama_txt.bin and bm_dama_wnd.bin), so this is an
            // instruction table with zero strings, not a broken file.
            Need(table.BlobSize == 0 && table.DeclaredStrings == 0,
                "Text table has no room for a block but names " + table.BlobSize + " byte(s) and " + table.DeclaredStrings + " string(s).");
            table.InstructionsOnly = true;
            table.EncodingName = "none (no string block)";
            table.ReadInstructions(bytes, new byte[0]);
            return table;
        }
        Need(table.BlobSize > 0 && table.BlobOffset + table.BlobSize <= bytes.Length,
            "Text string block of " + table.BlobSize + " byte(s) at " + table.BlobOffset + " runs past " + bytes.Length + " bytes.");
        Need(table.DeclaredStrings <= 65536, "Text table declares " + table.DeclaredStrings + " string(s).");

        byte[] raw = new byte[table.BlobSize];
        Array.Copy(bytes, table.BlobOffset, raw, 0, table.BlobSize);
        bool highBytes = false;
        foreach (byte value in raw) if (value >= 0x80) { highBytes = true; break; }
        Encoding encoding;
        if (!highBytes) { encoding = Encoding.ASCII; table.EncodingName = "ASCII"; }
        else
        {
            try { new UTF8Encoding(false, true).GetString(raw); encoding = Encoding.UTF8; table.EncodingName = "UTF-8"; }
            catch (DecoderFallbackException) { encoding = Encoding.GetEncoding(932); table.EncodingName = "Shift-JIS"; }
        }
        int start = 0;
        for (int i = 0; i <= raw.Length; i++)
        {
            if (i < raw.Length && raw[i] != 0) continue;
            if (i > start)
            {
                table.Strings.Add(encoding.GetString(raw, start, i - start));
                bool high = false;
                for (int b = start; b < i; b++) if (raw[b] >= 0x80) { high = true; break; }
                table.RecordEncodings.Add(RecordEncoding(encoding, table.EncodingName, high));
            }
            else if (i < raw.Length)
            {
                table.Strings.Add(String.Empty);
                table.RecordEncodings.Add("empty");
            }
            start = i + 1;
        }
        while (table.Strings.Count > 0 && String.IsNullOrEmpty(table.Strings[table.Strings.Count - 1]))
        {
            table.Strings.RemoveAt(table.Strings.Count - 1);
            if (table.RecordEncodings.Count > 0) table.RecordEncodings.RemoveAt(table.RecordEncodings.Count - 1);
        }
        Need(table.Strings.Count == table.DeclaredStrings,
            "Text table declares " + table.DeclaredStrings + " string(s) but its block holds " + table.Strings.Count + ".");
        table.TailBytes = bytes.Length - (table.BlobOffset + table.BlobSize);
        table.ReadTokens();
        table.ReadInstructions(bytes, raw);
        return table;
    }

    // The instruction walk, exactly as src/Resource/Script.cpp defines it: a 3-byte prefix
    // (uint16 opcode, uint8 numParams), 2 bits of type per parameter, parameters at
    // align4(3 + ceil(2*numParams/8)), each 4 bytes, the next instruction at
    // align4(prefix + paramsOffset + 4*numParams). A string parameter's value is a byte offset into
    // the data section; -1 is the shared empty string.
    void ReadInstructions(byte[] bytes, byte[] raw)
    {
        List<int> starts = new List<int>();
        int walk = 0;
        for (int i = 0; i < Strings.Count && walk <= raw.Length; i++)
        {
            starts.Add(walk);
            walk += Strings[i].Length + 1;
        }
        int offset = 0x10, count = 0;
        for (int n = 0; n < RecordCount; n++)
        {
            if (offset + 3 > BlobOffset) break;
            int opcode = bytes[offset] | (bytes[offset + 1] << 8);
            int parameters = bytes[offset + 2];
            if (parameters > 128) break;
            int typeBytes = (2 * parameters) / 8 + ((2 * parameters) % 8 > 0 ? 1 : 0);
            int total = typeBytes + 3;
            int paramsOffset = total + (4 - (total % 4)) % 4;
            if (offset + paramsOffset + 4 * parameters > bytes.Length) break;
            for (int p = 0; p < parameters; p++)
            {
                int bits = (bytes[offset + 3 + p / 4] >> (2 * (p % 4))) & 3;
                if (bits != 0) continue;
                int value = I32(bytes, offset + paramsOffset + 4 * p);
                TextSlot slot = new TextSlot();
                slot.Instruction = n; slot.Opcode = opcode; slot.Parameter = p;
                slot.ParameterOffset = paramsOffset + 4 * p; slot.ByteOffset = value;
                if (value == -1) { slot.Text = String.Empty; slot.Evidence = "shared empty string (-1)"; }
                else if (value < 0 || value >= BlobSize) { slot.Text = null; slot.Evidence = "offset outside the data section"; }
                else
                {
                    int index = starts.IndexOf(value);
                    slot.OnStringStart = index >= 0;
                    if (index < 0) for (int k = 0; k < starts.Count; k++) if (starts[k] <= value) index = k;
                    slot.StringIndex = index;
                    slot.Text = index >= 0 && index < Strings.Count ? Strings[index] : String.Empty;
                    slot.Evidence = (slot.OnStringStart ? "string start" : "inside a string (permitted)")
                        + ((index >= 0 && index < RecordEncodings.Count) ? "; " + RecordEncodings[index] : String.Empty);
                }
                MenuOrder.Add(slot);
            }
            int extra = paramsOffset + 4 * parameters;
            offset += extra + (4 - (extra % 4)) % 4;
            count++;
        }
        InstructionCount = count;
        InstructionEnd = offset;
        InstructionPadding = Math.Max(0, BlobOffset - offset);
        InstructionsLand = offset <= BlobOffset && InstructionPadding <= 16;
        // Rule 8: a walk that does not land cannot be trusted to order the strings, so the menu order
        // is suppressed and the export falls back to file order. Nothing is lost: the strings stay.
        if (!InstructionsLand) MenuOrder.Clear();
    }

    // The markup. A token is a '<' ... '>' run of 1-20 characters from [A-Za-z0-9_,:]; the corpus
    // carries authored typos (<ELsE_NOT_MALE>, <CAP>), so an unfamiliar token is reported as
    // unknown and never rejected. Conditional blocks nest and must balance, and v1 must not choose
    // a branch: the branch is party state at run time, so both branches stay in place.
    const string GlyphNames = "ss oe x G O LG";
    const string StreamControl = "PAGE END CLOSE PAD_WAIT_NOCUR PAD_WAIT WIN_ON WIN_OFF SHAKE snow EXC CEN CEN_ON CEN_OFF";
    const string Substitutions = "HERO LEADER ACTOR TARGET ADDRESSEE LUIDA RIKKA BANK N_TURN R_TURN TURN_P END_R_TURN ADD DAMA";
    const string NounForms = "Cap cap CAP QES RENKIN SGL_I_NAME PLR_I_NAME DEF_ART_SGL_I_NAME INDEF_ART_SGL_I_NAME";

    static bool TokenChar(char c)
    {
        return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == ',' || c == ':';
    }

    static bool WordIn(string list, string word)
    {
        foreach (string item in list.Split(' ')) if (String.Equals(item, word, StringComparison.Ordinal)) return true;
        return false;
    }

    // Case-sensitive vocabulary check: a token written in different case is a different token, and
    // is how the authored typos are found.
    static bool KnownToken(string token)
    {
        string body = token.Substring(1, token.Length - 2);
        if (body.Length == 0) return false;
        bool digits = true;
        foreach (char c in body) if (c < '0' || c > '9') { digits = false; break; }
        if (digits) return true;
        if (body[0] == ':' || body[0] == ',') return true;
        if (WordIn(GlyphNames, body) || WordIn(StreamControl, body) || WordIn(Substitutions, body) || WordIn(NounForms, body)) return true;
        if (body.StartsWith("val_", StringComparison.Ordinal) || body.StartsWith("str_", StringComparison.Ordinal)) return true;
        if (body.StartsWith("IF_", StringComparison.Ordinal) || body.StartsWith("ELSE_", StringComparison.Ordinal)
            || body.StartsWith("ENDIF_", StringComparison.Ordinal)) return true;
        return false;
    }

    // Case-insensitive on purpose: a mistyped branch keyword still opens or closes a branch, so the
    // balance check keeps working while the vocabulary check reports the typo.
    static bool IsConditional(string token)
    {
        string body = token.Substring(1, token.Length - 2).ToUpperInvariant();
        return body.StartsWith("IF_", StringComparison.Ordinal) || body.StartsWith("ELSE_", StringComparison.Ordinal)
            || body.StartsWith("ENDIF_", StringComparison.Ordinal) || body.StartsWith("END_IF_", StringComparison.Ordinal);
    }

    void CountToken(string token)
    {
        int at = Tokens.IndexOf(token);
        if (at < 0) { Tokens.Add(token); TokenCounts.Add(1); }
        else TokenCounts[at] = TokenCounts[at] + 1;
    }

    void ReadTokens()
    {
        int depth = 0;
        foreach (string value in Strings)
        {
            if (String.IsNullOrEmpty(value)) continue;
            int at = 0;
            while (at < value.Length)
            {
                int open = value.IndexOf('<', at);
                if (open < 0) break;
                int close = -1;
                for (int i = open + 1; i < value.Length && i - open <= 20; i++)
                {
                    if (value[i] == '>') { close = i; break; }
                    if (!TokenChar(value[i])) break;
                }
                if (close < 0) { at = open + 1; continue; }
                string token = value.Substring(open, close - open + 1);
                CountToken(token);
                TokenOccurrences++;
                if (IsConditional(token))
                {
                    ConditionalTokens++;
                    string body = token.Substring(1, token.Length - 2).ToUpperInvariant();
                    if (body.StartsWith("IF_", StringComparison.Ordinal)) depth++;
                    else if (body.StartsWith("ELSE_", StringComparison.Ordinal)) { if (depth == 0) UnbalancedConditionals++; }
                    else { if (depth == 0) UnbalancedConditionals++; else depth--; }
                }
                if (!KnownToken(token) && !UnknownTokens.Contains(token)) UnknownTokens.Add(token);
                at = close + 1;
            }
        }
        if (depth != 0) UnbalancedConditionals += depth;
        ConditionalsBalanced = UnbalancedConditionals == 0;
    }
    // Evidence, not assumption: pure ASCII bytes are proven; a strict UTF-8 decode is proven; the
    // Shift-JIS fallback is a guess (the block could be another high-byte encoding), so it says so.
    static string RecordEncoding(Encoding encoding, string tableEncoding, bool highBytes)
    {
        if (!highBytes) return "ASCII (proven)";
        if (tableEncoding == "UTF-8") return "UTF-8 (proven)";
        return tableEncoding + " (guessed from the block)";
    }

    public string Describe()
    {
        if (InstructionsOnly)
            return "Text: no string block, " + RecordCount + " instruction(s), " + InstructionCount + " walked; the text for them sits elsewhere.";
        return "Text: " + Strings.Count + " string(s), " + BlobSize + " byte(s) in the block, " + RecordCount
            + " instruction(s), " + EncodingName + "; menu order from Script::ExecuteSingleInstruction (0x020307D0)"
            + " and Script::GetDataString (0x02030A84): " + MenuOrder.Count + " string parameter(s)"
            + "; " + Tokens.Count + " token(s) in " + TokenOccurrences + " place(s), " + ConditionalTokens + " conditional"
            + (ConditionalsBalanced ? String.Empty : " (" + UnbalancedConditionals + " unbalanced)")
            + ", unknown: " + (UnknownTokens.Count == 0 ? "none" : String.Join(" ", UnknownTokens.ToArray())) + ".";
    }
}

public static class DqixTextActions
{
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static string Summary(string path)
    {
        Need(!String.IsNullOrEmpty(path) && File.Exists(path), "Text file \"" + path + "\" does not exist.");
        return DqixTextTable.Read(File.ReadAllBytes(path), path).Describe();
    }

    // Converted export: UTF-8 lines, a JSON array and the table CSV, plus the original bytes untouched.
    public static string Export(string path, string destination)
    {
        Need(!String.IsNullOrEmpty(destination), "A destination directory is required.");
        string full = Path.GetFullPath(destination);
        DqixExportRules.RequireNewFolder(full);
        DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(path), path);
        return WriteTable(table, Path.GetFileNameWithoutExtension(path), full);
    }

    // The same export from a table already parsed in memory. A package member has no file path of
    // its own, so the caller supplies the output stem; the destination rules are identical.
    public static string ExportTable(DqixTextTable table, string stem, string destination)
    {
        Need(table != null, "A parsed text table is required.");
        Need(!String.IsNullOrEmpty(stem), "An export file stem is required.");
        Need(!String.IsNullOrEmpty(destination), "A destination directory is required.");
        string full = Path.GetFullPath(destination);
        DqixExportRules.RequireNewFolder(full);
        return WriteTable(table, stem, full);
    }

    static string WriteTable(DqixTextTable table, string stem, string full)
    {
        Directory.CreateDirectory(full);
        StringBuilder text = new StringBuilder();
        foreach (DqixTextTable.TextSlot slot in table.MenuOrder)
            text.Append("#").Append(slot.Instruction).Append(" opcode ").Append(slot.Opcode).Append(" p").Append(slot.Parameter)
                .Append(" @").Append(slot.ByteOffset).Append("\t").Append(slot.Text).Append("\r\n");
        if (table.MenuOrder.Count == 0) foreach (string line in table.Strings) text.Append(line).Append("\r\n");
        File.WriteAllText(Path.Combine(full, stem + ".txt"), text.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(full, stem + ".json"), DqixTextRecords.Json(table), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(full, stem + ".csv"), DqixTextRecords.Csv(table), new UTF8Encoding(false));
        int written = table.MenuOrder.Count > 0 ? table.MenuOrder.Count : table.Strings.Count;
        return "Wrote " + written + " string(s) in " + (table.MenuOrder.Count > 0 ? "menu order" : "file order") + " as UTF-8 text, JSON and CSV to \"" + full + "\"."
            + (table.InstructionsOnly ? " No string block: the table holds " + table.RecordCount + " instruction(s) only." : String.Empty);
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4"));
            else text.Append(c);
        }
        return text.ToString();
    }
}

// A MODS movie: the Nintendo DS "Mobiclip" container. The header layout below is the published
// one (Mobiclip Formats documentation; PlayMobic and Gericom's MobiclipDecoder read the same
// fields that this file set was measured against): magic "MODSN3\n", a u16 codec at 0x06, frame
// count at 0x08, width/height at 0x0C/0x10, fps at 0x14 divided by 0x1000000, audio fields at
// 0x18..0x1C, the largest frame and the audio-info offset at 0x20/0x24, the keyframe table at
// 0x28 with its count at 0x2C, "HE" at 0x30, then frame chunks from 0x34. Each chunk word is
// (payload size << 14) | audio block count, which walks all seven retail files to the exact byte
// where the keyframe table starts.
//
// The pictures inside those chunks are a Mobiclip bitstream (H.264-like: custom VLCs, 8x8 IDCT,
// halfpel motion compensation, YCgCo on DS). This reader demuxes the container and the frame
// table; it does not decode pictures, so a MODS file is described and exported as chunks and a
// frame table, never as frames.
public sealed class DqixModsMovie
{
    public const int MaxBytes = 67108864;
    public string Source;
    public int VideoCodec, FrameCount, Width, Height, AudioCodec, Channels, SampleRate;
    public int LargestFrame, AudioInfoOffset, KeyTableOffset, KeyFrameCount;
    public float Fps;
    // Per-frame payload offset and size, in file order.
    public readonly List<int> FrameOffsets = new List<int>();
    public readonly List<int> FrameSizes = new List<int>();
    public readonly List<int> FrameAudioBlocks = new List<int>();
    // Keyframe table: frame index and the byte offset its chunk starts at.
    public readonly List<int> KeyFrames = new List<int>();
    public readonly List<int> KeyOffsets = new List<int>();

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static int I32(byte[] b, int p) { return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }
    static int I16(byte[] b, int p) { return b[p] | b[p + 1] << 8; }

    public static DqixModsMovie Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x38, "MODS is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "MODS size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        Need(Encoding.ASCII.GetString(bytes, 0, 4) == "MODS" && bytes[4] == (byte)'N' && bytes[5] >= (byte)'2' && bytes[5] <= (byte)'3',
            "Signature is not a MODS N2/N3 container.");
        Need(bytes[0x30] == (byte)'H' && bytes[0x31] == (byte)'E', "MODS header is missing its HE marker at 0x30.");
        DqixModsMovie movie = new DqixModsMovie();
        movie.Source = source;
        movie.VideoCodec = I16(bytes, 0x06);
        movie.FrameCount = I32(bytes, 0x08);
        movie.Width = I32(bytes, 0x0C);
        movie.Height = I32(bytes, 0x10);
        movie.Fps = I32(bytes, 0x14) / 16777216f;
        movie.AudioCodec = I16(bytes, 0x18);
        movie.Channels = I16(bytes, 0x1A);
        movie.SampleRate = I32(bytes, 0x1C);
        movie.LargestFrame = I32(bytes, 0x20);
        movie.AudioInfoOffset = I32(bytes, 0x24);
        movie.KeyTableOffset = I32(bytes, 0x28);
        movie.KeyFrameCount = I32(bytes, 0x2C);
        Need(movie.FrameCount > 0 && movie.FrameCount <= 1000000, "MODS declares " + movie.FrameCount + " frame(s).");
        Need(movie.Width > 0 && movie.Width <= 1024 && movie.Height > 0 && movie.Height <= 1024,
            "MODS declares " + movie.Width + "x" + movie.Height + ".");
        Need(movie.KeyTableOffset > 0x34 && movie.KeyTableOffset <= bytes.Length, "MODS keyframe table offset " + movie.KeyTableOffset + " is outside the file.");
        int end = bytes.Length;
        if (movie.AudioInfoOffset > 0x34 && movie.AudioInfoOffset < end) end = movie.AudioInfoOffset;
        if (movie.KeyTableOffset < end) end = movie.KeyTableOffset;

        int cursor = 0x34;
        while (cursor + 4 <= end && movie.FrameOffsets.Count < movie.FrameCount)
        {
            int word = I32(bytes, cursor);
            int size = (int)((uint)word >> 14);
            int audio = word & 0x3FFF;
            Need(size > 0, "MODS frame " + movie.FrameOffsets.Count + " at " + cursor + " declares " + size + " payload byte(s).");
            Need(cursor + 4 + size <= end, "MODS frame " + movie.FrameOffsets.Count + " at " + cursor + " runs past the frame data end " + end + ".");
            movie.FrameOffsets.Add(cursor + 4);
            movie.FrameSizes.Add(size);
            movie.FrameAudioBlocks.Add(audio);
            cursor += 4 + size;
        }
        Need(movie.FrameOffsets.Count == movie.FrameCount,
            "MODS frame walk found " + movie.FrameOffsets.Count + " chunk(s) but the header declares " + movie.FrameCount + ".");
        Need(cursor == end, "MODS frame chunks end at " + cursor + " but the frame data ends at " + end + ".");

        Need(movie.KeyFrameCount >= 0 && movie.KeyFrameCount <= movie.FrameCount + 1, "MODS declares " + movie.KeyFrameCount + " keyframe(s).");
        Need((long)movie.KeyTableOffset + 8L * movie.KeyFrameCount <= bytes.Length,
            "MODS keyframe table of " + movie.KeyFrameCount + " entries runs past " + bytes.Length + " bytes.");
        for (int i = 0; i < movie.KeyFrameCount; i++)
        {
            int at = movie.KeyTableOffset + i * 8;
            int frame = I32(bytes, at), offset = I32(bytes, at + 4);
            Need(frame >= 0 && frame <= movie.FrameCount, "MODS keyframe " + i + " names frame " + frame + ".");
            Need(offset >= 0x34 && offset < movie.KeyTableOffset, "MODS keyframe " + i + " offset " + offset + " is outside the frame data.");
            movie.KeyFrames.Add(frame);
            movie.KeyOffsets.Add(offset);
        }
        return movie;
    }

    public static string AudioCodecName(int code)
    {
        if (code == 0) return "none";
        if (code == 1) return "SX codebook";
        if (code == 2) return "FastAudio";
        if (code == 3) return "IMA-ADPCM";
        if (code == 4) return "PCM16";
        return "unknown (" + code + ")";
    }

    public string Describe()
    {
        StringBuilder text = new StringBuilder();
        text.Append("MODS: ").Append(FrameCount).Append(" frame(s), ").Append(Width).Append('x').Append(Height)
            .Append(" at ").Append(Fps.ToString("0.###", CultureInfo.InvariantCulture)).Append(" fps, video codec ").Append(VideoCodec)
            .Append(", ").Append(KeyFrameCount).Append(" keyframe(s)");
        text.Append(", audio ").Append(AudioCodecName(AudioCodec));
        if (AudioCodec != 0) text.Append(' ').Append(Channels).Append(" channel(s) at ").Append(SampleRate).Append(" Hz");
        text.Append("; Mobiclip picture decoding is not implemented, so frames are demuxed and exported but not previewed.");
        return text.ToString();
    }
}

public static class DqixModsActions
{
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static string Summary(string path)
    {
        Need(!String.IsNullOrEmpty(path) && File.Exists(path), "Movie file \"" + path + "\" does not exist.");
        return DqixModsMovie.Read(File.ReadAllBytes(path), path).Describe();
    }

    // Writes the frame table as JSON and each keyframe-to-keyframe span as a native slice. Nothing
    // is written until the destination is known to be new, and no pixel data is produced.
    public static string Export(string path, string destination)
    {
        Need(!String.IsNullOrEmpty(destination), "A destination directory is required.");
        string full = Path.GetFullPath(destination);
        DqixExportRules.RequireNewFolder(full);
        DqixModsMovie movie = DqixModsMovie.Read(File.ReadAllBytes(path), path);
        Directory.CreateDirectory(full);
        string stem = Path.GetFileNameWithoutExtension(path);
        StringBuilder json = new StringBuilder();
        json.Append("{\"source\":\"").Append(stem.Replace("\\", "\\\\").Replace("\"", "\\\""))
            .Append("\",\"videoCodec\":").Append(movie.VideoCodec)
            .Append(",\"frames\":").Append(movie.FrameCount)
            .Append(",\"width\":").Append(movie.Width).Append(",\"height\":").Append(movie.Height)
            .Append(",\"fps\":").Append(movie.Fps.ToString("0.###", CultureInfo.InvariantCulture))
            .Append(",\"audioCodec\":\"").Append(DqixModsMovie.AudioCodecName(movie.AudioCodec)).Append("\"")
            .Append(",\"pixelDecoding\":\"not implemented (Mobiclip)\"")
            .Append(",\"frameTable\":[");
        for (int i = 0; i < movie.FrameOffsets.Count; i++)
        {
            if (i > 0) json.Append(",");
            json.Append("{\"frame\":").Append(i).Append(",\"offset\":").Append(movie.FrameOffsets[i])
                .Append(",\"size\":").Append(movie.FrameSizes[i]).Append(",\"audioBlocks\":").Append(movie.FrameAudioBlocks[i]).Append('}');
        }
        json.Append("],\"keyFrames\":[");
        for (int i = 0; i < movie.KeyFrames.Count; i++)
        {
            if (i > 0) json.Append(",");
            json.Append("{\"frame\":").Append(movie.KeyFrames[i]).Append(",\"offset\":").Append(movie.KeyOffsets[i]).Append('}');
        }
        json.Append("]}");
        File.WriteAllText(Path.Combine(full, stem + ".frame-table.json"), json.ToString());

        int written = 0;
        int frameDataEnd = movie.FrameOffsets.Count > 0
            ? movie.FrameOffsets[movie.FrameOffsets.Count - 1] + movie.FrameSizes[movie.FrameSizes.Count - 1]
            : movie.KeyTableOffset;
        for (int i = 0; i < movie.KeyFrames.Count; i++)
        {
            int start = movie.KeyOffsets[i];
            int stop = i + 1 < movie.KeyFrames.Count ? movie.KeyOffsets[i + 1] : frameDataEnd;
            if (stop <= start || stop > frameDataEnd) continue;
            string name = stem + ".gop-" + i.ToString("0000") + ".mobiclip";
            File.WriteAllBytes(Path.Combine(full, name), Slice(File.ReadAllBytes(path), start, stop - start));
            written++;
        }
        return "Wrote " + written + " GOP slice(s) and the frame table for " + movie.FrameCount + " frame(s) to \"" + full + "\" (no pixel decoding).";
    }

    static byte[] Slice(byte[] source, int offset, int length)
    {
        byte[] slice = new byte[length];
        Array.Copy(source, offset, slice, 0, length);
        return slice;
    }
}

// One member of a package, flattened into the hierarchy a browser can show. Three states are kept
// distinct on purpose: what the file stores (StoredLength), what the reader decompressed
// (DecodedLength, Decompressed), and what a format reader could interpret (Description). A member
// whose bytes are an archive is expanded one level, prefixed with its own name, so a GPC2 pack ->
// NARC package -> animation member chain is one tree instead of three files on disk.
public sealed class DqixArchiveEntry
{
    public string Path;
    public int Depth;
    public string Signature;
    public int StoredLength;
    public int DecodedLength;
    public bool Decompressed;
    public bool IsArchive;
    public byte[] Data;
    public string Description;
}

public static class DqixArchiveTree
{
    public const int MaxDepth = 3;
    public const int MaxEntries = 20000;

    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public static List<DqixArchiveEntry> Read(byte[] bytes, string source)
    {
        return Read(bytes, source, true);
    }

    internal static List<DqixArchiveEntry> Read(byte[] bytes, string source, bool describeMembers)
    {
        Need(bytes != null && bytes.Length >= 16, "Archive \"" + source + "\" has no header (" + (bytes == null ? 0 : bytes.Length) + " bytes).");
        DqixArchiveView view = DqixArchiveView.Read(bytes, source);
        List<DqixArchiveEntry> entries = new List<DqixArchiveEntry>();
        Expand(view, "", 0, entries, describeMembers);
        return entries;
    }

    static void Expand(DqixArchiveView view, string prefix, int depth, List<DqixArchiveEntry> entries, bool describeMembers)
    {
        foreach (DqixArchiveMember member in view.MemberList)
        {
            string name = member.Named ? member.Name : "#" + member.Index;
            DqixArchiveEntry entry = new DqixArchiveEntry();
            entry.Path = prefix + name;
            entry.Depth = depth;
            entry.Signature = member.Signature;
            entry.StoredLength = member.Length;
            entry.DecodedLength = member.Data.Length;
            entry.Decompressed = member.Decoded;
            entry.Data = member.Data;
            entry.IsArchive = IsArchive(member.Signature);
            if (describeMembers) entry.Description = Describe(member, entry.Path);
            Need(entries.Count < MaxEntries, "Archive \"" + view.Source + "\" expands past " + MaxEntries + " entries.");
            entries.Add(entry);
            if (!entry.IsArchive || depth + 1 >= MaxDepth) continue;
            DqixArchiveView nested;
            try { nested = DqixArchiveView.Read(member.Data, entry.Path); }
            catch (InvalidDataException error)
            {
                // A member that looks like an archive but does not open is kept as a leaf and says
                // why, so an unreadable package never disappears from the tree.
                if (describeMembers) entry.Description += " Nested archive refused: " + error.Message;
                continue;
            }
            Expand(nested, entry.Path + "/", depth + 1, entries, describeMembers);
        }
    }

    static bool IsArchive(string signature)
    {
        return signature == "NARC" || signature == "GPC1" || signature == "GPC2";
    }

    // The interpretation line: stored and decompressed sizes always, then whatever the format
    // reader could make of the bytes. A reader that refuses contributes its message, not silence.
    static string Describe(DqixArchiveMember member, string path)
    {
        string state = member.Length == member.Data.Length ? member.Length + " bytes stored"
            : member.Length + " bytes stored, " + member.Data.Length + " decoded";
        if (member.Decoded) state += " (LZ10)";
        if (member.Signature == "BMD0")
        {
            try { return state + "; " + DqixNsbmd.Read(member.Data, path).Describe(); }
            catch (InvalidDataException error) { return state + "; model refused: " + error.Message; }
        }
        string kind = DqixAnimationClipActions.KindOfSignature(member.Signature);
        if (kind != null)
        {
            if (kind == "nsbca")
            {
                try { return state + "; " + DqixNsbca.Describe(DqixNsbca.Read(member.Data, path)); }
                catch (InvalidDataException error) { return state + "; clip refused: " + error.Message; }
            }
            try { return state + "; " + DqixAnimationFormats.Describe(DqixAnimationFormats.Read(kind, member.Data, path)); }
            catch (InvalidDataException error) { return state + "; clip refused: " + error.Message; }
        }
        if (member.Signature == "BTX0")
        {
            try
            {
                DqixNsbmdModel carrier = new DqixNsbmdModel();
                int textures = DqixNsbtx.Attach(member.Data, carrier, path);
                return state + "; BTX0: " + textures + " texture(s), " + carrier.Palettes.Count + " palette(s)";
            }
            catch (InvalidDataException error) { return state + "; texture set refused: " + error.Message; }
        }
        if (path != null && path.EndsWith(".bmbl", StringComparison.OrdinalIgnoreCase))
            return state + "; BMBL map block: layout not interpreted, bytes exportable as a member";
        if (DqixTextTable.Looks(member.Data))
        {
            try { return state + "; " + DqixTextTable.Read(member.Data, path).Describe(); }
            catch (InvalidDataException error) { return state + "; text refused: " + error.Message; }
        }
        if (member.Signature == "MODS")
        {
            try { return state + "; " + DqixModsMovie.Read(member.Data, path).Describe(); }
            catch (InvalidDataException error) { return state + "; movie refused: " + error.Message; }
        }
        if (IsArchive(member.Signature)) return state + "; nested archive";
        return state;
    }

    // Writes exactly one member, without extracting the package around it. The member name is
    // checked before it becomes a path and an existing destination is never overwritten.
    public static string ExportMember(byte[] archiveBytes, string source, string memberPath, string destination)
    {
        Need(!String.IsNullOrEmpty(destination), "A destination path is required.");
        List<DqixArchiveEntry> entries = Read(archiveBytes, source);
        DqixArchiveEntry found = null;
        foreach (DqixArchiveEntry entry in entries) if (String.Equals(entry.Path, memberPath, StringComparison.Ordinal)) { found = entry; break; }
        Need(found != null, "Archive \"" + source + "\" has no member \"" + memberPath + "\".");
        Need(found.Data != null && found.Data.Length > 0, "Member \"" + memberPath + "\" has no bytes.");
        string name = Path.GetFileName(memberPath);
        Need(!String.IsNullOrEmpty(name), "Member \"" + memberPath + "\" has no file name.");
        CheckName(name);
        string path = DqixExportRules.RequireNewFile(destination, "member file name");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            stream.Write(found.Data, 0, found.Data.Length);
        return (GetHash(found.Data));
    }

    static string GetHash(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            StringBuilder text = new StringBuilder();
            foreach (byte value in hash) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }

    public static void CheckName(string name)
    {
        Need(!String.IsNullOrEmpty(name), "A member name is empty.");
        Need(name.IndexOf('\\') < 0 && name.IndexOf('/') < 0 && name.IndexOf(':') < 0, "Member name \"" + name + "\" carries a path separator or drive.");
        Need(name != "." && name != "..", "Member name \"" + name + "\" is a relative path.");
        Need(name.TrimEnd(' ', '.') == name, "Member name \"" + name + "\" ends in a space or dot.");
        string stem = name.Split('.')[0].ToUpperInvariant();
        Need(stem != "CON" && stem != "PRN" && stem != "AUX" && stem != "NUL", "Member name \"" + name + "\" is a reserved device name.");
    }
}

// Application adapter for the browser: the members of one package, and the export of exactly one
// of them. The panel holds views rather than readers so it still compiles on its own.
public static class DqixArchiveMemberActions
{
    // Read-only relation API used by Files consumers that need source facts and bytes together.
    // The relation path is the exact SEMANTIC_INDEX RelativePath (for example
    // UNPACKED/data/data/prm/mon_data.gp2!mon_data_it.nat); this method resolves the outer FAT file
    // and every nested member through the existing ROM and container readers.
    public static DqixRelationMemberData ReadRelationFromRom(string romPath, string semanticRelativePath)
    {
        return DqixNestedMemberDataReader.ReadRelationFromRom(romPath, semanticRelativePath);
    }

    public static List<DqixRelationMemberData> ReadRelationsFromRom(string romPath, IEnumerable<string> semanticRelativePaths)
    {
        return DqixNestedMemberDataReader.ReadRelationsFromRom(romPath, semanticRelativePaths);
    }

    public static DqixRelationMemberData ReadContainerRelation(byte[] sourceBytes, long sourceOffset,
        string sourceName, string semanticRelativePath)
    {
        return DqixNestedMemberDataReader.ReadContainerRelation(sourceBytes, sourceOffset, sourceName, semanticRelativePath);
    }

    public static List<DqixArchiveMemberView> Members(string archivePath)
    {
        return ReadMembers(archivePath, true);
    }

    // The member index needs paths and decoded lengths. Keep its traversal and
    // validation shared with the preview reader without interpreting payloads for display.
    public static List<DqixArchiveMemberView> ListMembers(string archivePath)
    {
        return ReadMembers(archivePath, false);
    }

    static List<DqixArchiveMemberView> ReadMembers(string archivePath, bool describeMembers)
    {
        if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath)) return null;
        byte[] bytes = File.ReadAllBytes(archivePath);
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature != "NARC" && signature != "GPC1" && signature != "GPC2") return null;
        List<DqixArchiveMemberView> views = new List<DqixArchiveMemberView>();
        foreach (DqixArchiveEntry entry in DqixArchiveTree.Read(bytes, archivePath, describeMembers))
        {
            DqixArchiveMemberView view = new DqixArchiveMemberView();
            view.Path = entry.Path;
            view.Description = entry.Description;
            view.Data = entry.Data;
            views.Add(view);
        }
        return views;
    }

    public static string Export(string archivePath, DqixArchiveMemberView member, string destination)
    {
        if (member == null) throw new ArgumentException("A member is required.");
        if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath)) throw new FileNotFoundException("Archive source is missing.", archivePath);
        byte[] bytes = File.ReadAllBytes(archivePath);
        return DqixArchiveTree.ExportMember(bytes, archivePath, member.Path, destination);
    }
}

// Structured record export for the text tables: the columns the reader actually decoded, plus the
// encoding evidence per record. The field that would bind a string to a menu slot is not decoded,
// so it is absent rather than invented.
public static class DqixTextRecords
{
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    // One row per string parameter, in menu order. The instruction index, opcode and parameter index
    // come from Script::ExecuteSingleInstruction (0x020307D0); the value is a byte offset into the
    // data section, resolved through Script::GetDataString (0x02030A84).
    public static string Csv(DqixTextTable table)
    {
        Need(table != null, "A parsed text table is required.");
        StringBuilder text = new StringBuilder();
        text.Append("table,recordIndex,instruction,opcode,parameter,stringIndex,byteOffset,encoding,evidence,text\r\n");
        string tableName = Path.GetFileName(table.Source ?? String.Empty);
        if (table.MenuOrder.Count > 0)
        {
            foreach (DqixTextTable.TextSlot slot in table.MenuOrder)
            {
                text.Append(CsvCell(tableName)).Append(",").Append(table.RecordCount).Append(",")
                    .Append(slot.Instruction).Append(",").Append(slot.Opcode).Append(",").Append(slot.Parameter).Append(",")
                    .Append(slot.StringIndex).Append(",").Append(slot.ByteOffset).Append(",")
                    .Append(CsvCell(EncodingOf(table, slot.StringIndex))).Append(",")
                    .Append(CsvCell(slot.Evidence ?? "unknown")).Append(",").Append(CsvCell(slot.Text)).Append("\r\n");
            }
            return text.ToString();
        }
        for (int i = 0; i < table.Strings.Count; i++)
        {
            string evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown";
            text.Append(CsvCell(tableName)).Append(",").Append(table.RecordCount).Append(",-1,-1,-1,").Append(i)
                .Append(",-1,").Append(CsvCell(EncodingOf(table, i))).Append(",").Append(CsvCell(evidence)).Append(",")
                .Append(CsvCell(table.Strings[i])).Append("\r\n");
        }
        return text.ToString();
    }

    static string EncodingOf(DqixTextTable table, int index)
    {
        string evidence = index >= 0 && index < table.RecordEncodings.Count ? table.RecordEncodings[index] : "unknown";
        if (evidence.StartsWith("ASCII", StringComparison.Ordinal)) return "ASCII";
        if (evidence.StartsWith("UTF-8", StringComparison.Ordinal)) return "UTF-8";
        if (evidence.StartsWith("empty", StringComparison.Ordinal)) return "empty";
        return table.EncodingName ?? "unknown";
    }

    public static string Json(DqixTextTable table)
    {
        Need(table != null, "A parsed text table is required.");
        int inside = 0;
        foreach (DqixTextTable.TextSlot slot in table.MenuOrder) if (!slot.OnStringStart) inside++;
        StringBuilder json = new StringBuilder();
        json.Append("{\"table\":\"").Append(Escape(Path.GetFileName(table.Source ?? String.Empty)))
            .Append("\",\"encoding\":\"").Append(Escape(table.EncodingName ?? "unknown"))
            .Append("\",\"declaredStrings\":").Append(table.DeclaredStrings)
            .Append(",\"records\":").Append(table.RecordCount)
            .Append(",\"slotBinding\":{\"rule\":\"Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84\"")
            .Append(",\"parameter\":\"a string parameter is a byte offset into the data section; -1 is the shared empty string\"")
            .Append(",\"stringParameters\":").Append(table.MenuOrder.Count)
            .Append(",\"insideStringParameters\":").Append(inside)
            .Append(",\"insideStringNote\":\"point inside a string rather than at its start, which the format permits\"")
            .Append(",\"order\":\"menu\"}")
            .Append(",\"strings\":[");
        if (table.MenuOrder.Count == 0)
        {
            for (int i = 0; i < table.Strings.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("{\"instruction\":-1,\"opcode\":-1,\"parameter\":-1,\"stringIndex\":").Append(i)
                    .Append(",\"byteOffset\":-1,\"evidence\":\"")
                    .Append(Escape(i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown"))
                    .Append("\",\"text\":\"").Append(Escape(table.Strings[i])).Append("\"}");
            }
        }
        for (int i = 0; i < table.MenuOrder.Count; i++)
        {
            DqixTextTable.TextSlot slot = table.MenuOrder[i];
            if (i > 0) json.Append(",");
            json.Append("{\"instruction\":").Append(slot.Instruction).Append(",\"opcode\":").Append(slot.Opcode)
                .Append(",\"parameter\":").Append(slot.Parameter).Append(",\"stringIndex\":").Append(slot.StringIndex)
                .Append(",\"byteOffset\":").Append(slot.ByteOffset)
                .Append(",\"evidence\":\"").Append(Escape(slot.Evidence ?? "unknown"))
                .Append("\",\"text\":\"").Append(Escape(slot.Text)).Append("\"}");
        }
        json.Append("]}");
        return json.ToString();
    }
    static string CsvCell(string value)
    {
        if (value == null) return String.Empty;
        bool quote = value.IndexOf(',') >= 0 || value.IndexOf('"') >= 0 || value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0;
        return quote ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4"));
            else text.Append(c);
        }
        return text.ToString();
    }
}

// glTF 2.0 export for a rigged NSBMD model and an optional NSBCA clip. Nodes carry the rest
// transforms the file declares, the skin carries one inverse bind matrix per node (the inverse of
// that node's rest world matrix), and POSITION/NORMAL are baked in the same preview rest-pose
// space as the OBJ export: render-script skin expressions, preview scale, per-vertex GPU
// MTX_RESTORE slots and MTX_SCALE vectors. JOINTS_0/WEIGHTS_0 come from each vertex's effective
// expression (its restored slot when present, otherwise the shape's skin blend), so rest-pose
// skinning is identity and the geometry matches the app preview. Animation samplers stay the
// clip's per-frame samples with the clip's own frame rate. A channel the reader could not decode,
// or one whose target leaves the node list, is counted and left out: nothing is invented to fill a gap.
// VIS-04: same-container material animation. A model's NSBTA (BTA0/UV SRT tracks) and NSBTP
// (BTP0/pattern frames) live in the archive the model came from, so a clip binds when it sits in the
// model's own folder: that is the container the game loads the model from, the same membership rule the
// texture chain uses. glTF 2.0 has no portable UV-SRT animation channel, so the clip is written beside
// the glTF as a frame table: the raw channel values and the decoded rotation are proved data, and the
// transform is not applied to the glTF's texture coordinates.
public static class DqixMaterialAnimation
{
    public const int MaxBytes = 4194304, MaxClips = 64, MaxFrames = 4096;

    public sealed class Track
    {
        public string Source, Material;
        public int Frames;
        public int[][] Channels;
        public bool UV, Bound;
    }

    public sealed class PatternKey
    {
        public int Frame;
        public string Texture, Palette;
        public bool Resolved;
        // The PNG written for this key beside the glTF, so a viewer can flip the pattern frames.
        public string Image;
    }

    public sealed class PatternTrack
    {
        public string Source, Material;
        public int Frames;
        public bool Bound;
        public readonly List<PatternKey> Keys = new List<PatternKey>();
    }

    public sealed class Clip
    {
        public readonly List<Track> Tracks = new List<Track>();
        public readonly List<PatternTrack> Patterns = new List<PatternTrack>();
        public readonly List<string> Refused = new List<string>();
        public int Frames, Keys;
    }

    // A BTA0/BTP0 track names a material, so the track binds when that material name is in the model's
    // material dictionary. A name that is not there is kept but marked unbound: the record proves the
    // target name, not that this model has that material.
    static bool Names(DqixNsbmdModel model, string name)
    {
        if (String.IsNullOrEmpty(name)) return false;
        foreach (DqixNsbmdMaterial material in model.Materials)
            if (String.Equals(material.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // A pattern key names a texture and a palette. The model carries the texels when that name is in its
    // own TEX0, which is what a preview needs; the export says so per key instead of guessing at a file.
    static bool Carries(DqixNsbmdModel model, string name)
    {
        return model != null && !String.IsNullOrEmpty(name) && model.FindTexture(name.Trim()) != null;
    }

    // Reads every NSBTA and NSBTP beside the model. A file that does not decode is refused by name and
    // never guessed at; a clip whose material name matches no material of the model is kept but marked
    // unbound, because the name proves which material it targets and nothing else.
    public static Clip Scan(string modelPath, DqixNsbmdModel model)
    {
        Clip clip = new Clip();
        string folder = Path.GetDirectoryName(Path.GetFullPath(modelPath));
        if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return clip;
        foreach (string path in Directory.GetFiles(folder, "*.nsbta"))
        {
            if (clip.Tracks.Count >= MaxClips) break;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new InvalidDataException("NSBTA size " + bytes.Length + " is outside the reader's limit.");
                foreach (DqixAreaScenes.MaterialTrack track in DqixAreaScenes.ReadMaterialTracks(bytes, true))
                {
                    if (clip.Tracks.Count >= MaxClips) break;
                    if (track.Frames <= 0 || track.Frames > MaxFrames) throw new InvalidDataException("NSBTA track declares " + track.Frames + " frames.");
                    clip.Tracks.Add(new Track
                    {
                        Source = Path.GetFileName(path), Material = track.Material, Frames = track.Frames,
                        Channels = track.Channels, UV = track.UV, Bound = Names(model, track.Material)
                    });
                    clip.Frames += track.Frames;
                }
            }
            catch (InvalidDataException) { clip.Refused.Add(Path.GetFileName(path)); }
            catch (IOException) { clip.Refused.Add(Path.GetFileName(path)); }
        }
        foreach (string path in Directory.GetFiles(folder, "*.nsbtp"))
        {
            if (clip.Patterns.Count >= MaxClips) break;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new InvalidDataException("NSBTP size " + bytes.Length + " is outside the reader's limit.");
                foreach (DqixAreaScenes.Pattern pattern in DqixAreaScenes.ReadPatterns(bytes))
                {
                    if (pattern.Frames <= 0 || pattern.Frames > MaxFrames) throw new InvalidDataException("NSBTP pattern declares " + pattern.Frames + " frames.");
                    foreach (DqixAreaScenes.PatternTrack source in pattern.Tracks)
                    {
                        if (clip.Patterns.Count >= MaxClips) break;
                        PatternTrack track = new PatternTrack
                        {
                            Source = Path.GetFileName(path), Material = source.Material, Frames = pattern.Frames,
                            Bound = Names(model, source.Material)
                        };
                        foreach (DqixAreaScenes.PatternKey key in source.Keys)
                        {
                            track.Keys.Add(new PatternKey { Frame = key.Frame, Texture = key.Texture, Palette = key.Palette, Resolved = Carries(model, key.Texture) });
                            clip.Keys++;
                        }
                        clip.Patterns.Add(track);
                    }
                }
            }
            catch (InvalidDataException) { clip.Refused.Add(Path.GetFileName(path)); }
            catch (IOException) { clip.Refused.Add(Path.GetFileName(path)); }
        }
        return clip;
    }

    // Writes one PNG per pattern key the model carries, so the flipbook can be looked at without the app.
    public static int ResolveImages(Clip clip, DqixNsbmdModel model, string imageDirectory)
    {
        if (clip == null || model == null || clip.Patterns.Count == 0) return 0;
        Directory.CreateDirectory(imageDirectory);
        int written = 0;
        foreach (PatternTrack track in clip.Patterns)
            foreach (PatternKey key in track.Keys)
            {
                if (!key.Resolved || String.IsNullOrEmpty(key.Texture)) continue;
                DqixNsbmdTexture texture = model.FindTexture(key.Texture.Trim());
                if (texture == null || texture.Rgba == null) { key.Resolved = false; continue; }
                string file = "pattern_" + key.Texture.Trim() + ".png";
                DqixNsbmdExport.WritePng(Path.Combine(imageDirectory, file), texture.Rgba, texture.Width, texture.Height);
                key.Image = "images/" + file;
                written++;
            }
        return written;
    }

    public static bool Any(Clip clip)
    {
        return clip != null && (clip.Tracks.Count > 0 || clip.Patterns.Count > 0 || clip.Refused.Count > 0);
    }

    static void Numbers(StringBuilder text, int[] values)
    {
        text.Append('[');
        if (values != null) for (int i = 0; i < values.Length; i++) { if (i > 0) text.Append(','); text.Append(values[i].ToString(CultureInfo.InvariantCulture)); }
        text.Append(']');
    }

    static void Text(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (char c in value ?? "") text.Append(c == '"' || c == '\\' ? "\\" + c : c.ToString());
        text.Append('"');
    }

    // Writes the frame table beside the glTF. Returns the path, or null when the model carries no clip.
    public static string Write(Clip clip, string directory, string stem)
    {
        if (!Any(clip)) return null;
        string path = Path.Combine(directory, stem + ".materials.json");
        StringBuilder text = new StringBuilder();
        text.Append("{\n  \"model\": "); Text(text, stem);
        text.Append(",\n  \"rule\": \"a clip binds when it sits in the model's own folder, the container the game loads the model from\",\n");
        text.Append("  \"proved\": [\"track material name, frame count and every channel value are the stored BTA0/BTP0 values\", \"rotation is sin in the low 16 bits and cos in the high 16 bits, 4096 = 1.0\"],\n");
        text.Append("  \"raw\": [\"the UV transform is not applied to the glTF: glTF 2.0 has no portable UV-SRT animation channel, so a viewer shows the rest UVs\"],\n");
        text.Append("  \"materialTracks\": [");
        for (int t = 0; t < clip.Tracks.Count; t++)
        {
            Track track = clip.Tracks[t];
            if (t > 0) text.Append(',');
            text.Append("\n    {\"source\": "); Text(text, track.Source);
            text.Append(", \"material\": "); Text(text, track.Material);
            text.Append(", \"frames\": ").Append(track.Frames.ToString(CultureInfo.InvariantCulture));
            text.Append(", \"bound\": ").Append(track.Bound ? "true" : "false");
            text.Append(", \"uv\": ").Append(track.UV ? "true" : "false");
            text.Append(", \"scaleX\": "); Numbers(text, track.Channels.Length > 0 ? track.Channels[0] : null);
            text.Append(", \"scaleY\": "); Numbers(text, track.Channels.Length > 1 ? track.Channels[1] : null);
            text.Append(", \"translateX\": "); Numbers(text, track.Channels.Length > 3 ? track.Channels[3] : null);
            text.Append(", \"translateY\": "); Numbers(text, track.Channels.Length > 4 ? track.Channels[4] : null);
            text.Append(", \"rotationSin\": [");
            int[] rotation = track.Channels.Length > 2 ? track.Channels[2] : null;
            for (int f = 0; rotation != null && f < rotation.Length; f++)
            {
                if (f > 0) text.Append(',');
                int sinRaw = rotation[f] & 0xFFFF; if (sinRaw >= 0x8000) sinRaw -= 0x10000;
                text.Append(sinRaw.ToString(CultureInfo.InvariantCulture));
            }
            text.Append("], \"rotationCos\": [");
            for (int f = 0; rotation != null && f < rotation.Length; f++)
            {
                if (f > 0) text.Append(',');
                int cosRaw = (rotation[f] >> 16) & 0xFFFF; if (cosRaw >= 0x8000) cosRaw -= 0x10000;
                text.Append(cosRaw.ToString(CultureInfo.InvariantCulture));
            }
            text.Append("]}");
        }
        text.Append("],\n  \"patternTracks\": [");
        for (int t = 0; t < clip.Patterns.Count; t++)
        {
            PatternTrack track = clip.Patterns[t];
            if (t > 0) text.Append(',');
            text.Append("\n    {\"source\": "); Text(text, track.Source);
            text.Append(", \"material\": "); Text(text, track.Material);
            text.Append(", \"frames\": ").Append(track.Frames.ToString(CultureInfo.InvariantCulture));
            text.Append(", \"bound\": ").Append(track.Bound ? "true" : "false");
            text.Append(", \"keys\": [");
            for (int k = 0; k < track.Keys.Count; k++)
            {
                if (k > 0) text.Append(',');
                PatternKey key = track.Keys[k];
                text.Append("{\"frame\": ").Append(key.Frame.ToString(CultureInfo.InvariantCulture));
                text.Append(", \"texture\": "); Text(text, key.Texture);
                text.Append(", \"palette\": "); Text(text, key.Palette);
                text.Append(", \"resolved\": ").Append(key.Resolved ? "true" : "false");
                if (!String.IsNullOrEmpty(key.Image)) { text.Append(", \"image\": "); Text(text, key.Image); }
                text.Append('}');
            }
            text.Append("]}");
        }
        text.Append("],\n  \"refused\": [");
        for (int i = 0; i < clip.Refused.Count; i++) { if (i > 0) text.Append(", "); Text(text, clip.Refused[i]); }
        text.Append("]\n}\n");
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        return path;
    }
}

public static class DqixGltfExport
{
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public sealed class Result
    {
        public string GltfPath, BinPath, GlbPath, Summary, ManifestPath;
        public int Nodes, Meshes, Skins, Joints, Shapes, Vertices, Triangles, AnimationChannels, SkippedChannels, Animations, Frames, SubstitutedIbms;
        public int Images, Materials, TexturedMeshes, UntexturedMeshes;
        public int ValidatedImages, ValidatedMaterials, ValidatedTextures;
        public bool Meshless;
        public long GltfBytes, BinBytes, GlbBytes;
        public readonly List<MaterialOutcome> MaterialOutcomes = new List<MaterialOutcome>();
        public readonly List<string> Warnings = new List<string>();
        public string MaterialClipPath;
        public int MaterialTracks, BoundMaterialTracks, PatternTracks, MaterialFrames, PatternKeys, RefusedMaterialClips, PatternImages;
        public int TexturedMaterials { get { int n = 0; foreach (MaterialOutcome outcome in MaterialOutcomes) if (outcome.Textured) n++; return n; } }
    }

    public sealed class MaterialOutcome
    {
        public int MaterialIndex;
        public string Material, TextureName, Provenance, Reason;
        public int Width, Height;
        public bool Textured;
    }

    public sealed class ImageFile
    {
        public string Name, Uri, ExternalBank;
        public byte[] Rgba;
        public int Width, Height;
    }

    // The model options of the running workspace. The workspace is passed to the production binding
    // rules; the glTF writer has no name search of its own.
    public static DqixModelOptions Options;

    public static string Summary(Result result)
    {
        if (result == null) return "no glTF export";
        return (String.IsNullOrEmpty(result.GlbPath) ? "glTF 2.0: " : "GLB 2.0: ") + result.Nodes + " node(s), " + result.Meshes + " mesh(es), " + result.Skins + " skin(s), "
            + result.Joints + " joint(s), " + result.Vertices + " vertex(es), " + result.Triangles + " triangle(s), "
            + result.Animations + " animation(s) with " + result.AnimationChannels + " channel(s)"
            + (result.SkippedChannels > 0 ? " (" + result.SkippedChannels + " channel(s) skipped as undecodable or off-skeleton)" : String.Empty)
            + (result.SubstitutedIbms > 0 ? " (" + result.SubstitutedIbms + " singular rest matrix took the identity)" : String.Empty)
            + ", " + result.Images + " image(s) and " + result.Materials + " material(s), "
            + result.TexturedMeshes + " of " + result.Meshes + " mesh(es) textured, " + result.UntexturedMeshes + " untextured"
            + (String.IsNullOrEmpty(result.GlbPath)
                ? ", " + result.GltfBytes + " byte(s) of JSON and " + result.BinBytes + " byte(s) of binary."
                : ", " + result.GlbBytes + " byte(s) of GLB.")
            + (result.Meshless ? " The model holds no mesh; the file exports its node tree only." : String.Empty);
    }

    public static Result Export(string modelPath, string clipPath, string destinationDirectory)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, null, null, System.Threading.CancellationToken.None, false);
    }

    // GUI export path: the caller supplies the exact production bindings the preview resolved for its
    // admitted context, so the exported textures and native UV transforms are the preview's own.
    public static Result Export(string modelPath, string clipPath, string destinationDirectory, IList<DqixModelExportTexture> suppliedBindings)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, suppliedBindings, null, System.Threading.CancellationToken.None, false);
    }

    public static Result Export(string modelPath, string clipPath, string destinationDirectory, Action<string> progress, System.Threading.CancellationToken token)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, null, progress, token, false);
    }

    // Self-contained binary glTF 2.0: one .glb file holds the JSON document, the binary buffer and
    // every PNG image, plus a small manifest beside it. Material assignments, UVs, node hierarchy,
    // skin, weights and animations are the same build as the external-file glTF export.
    public static Result ExportGlb(string modelPath, string clipPath, string destinationDirectory)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, null, null, System.Threading.CancellationToken.None, true);
    }

    public static Result ExportGlb(string modelPath, string clipPath, string destinationDirectory, IList<DqixModelExportTexture> suppliedBindings)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, suppliedBindings, null, System.Threading.CancellationToken.None, true);
    }

    public static Result ExportGlb(string modelPath, string clipPath, string destinationDirectory, Action<string> progress, System.Threading.CancellationToken token)
    {
        return ExportCore(modelPath, clipPath, destinationDirectory, null, progress, token, true);
    }

    static Result ExportCore(string modelPath, string clipPath, string destinationDirectory,
        IList<DqixModelExportTexture> suppliedBindings, Action<string> progress, System.Threading.CancellationToken token, bool glb)
    {
        DqixNsbtxLibrary.Progress = progress;
        DqixNsbtxLibrary.Token = token;
        DqixZoneBankIndex.Progress = progress;
        DqixZoneBankIndex.Token = token;
        if (token.IsCancellationRequested) throw new OperationCanceledException(token);
        Need(!String.IsNullOrEmpty(modelPath) && File.Exists(modelPath), "Model \"" + modelPath + "\" does not exist.");
        Need(!String.IsNullOrEmpty(destinationDirectory), "A destination directory is required.");
        string full = Path.GetFullPath(destinationDirectory);
        DqixExportRules.RequireNewFolder(full);
        FileInfo info = new FileInfo(modelPath);
        Need(info.Length > 0 && info.Length <= DqixNsbmd.MaxBytes, "Model size " + info.Length + " is outside the reader's limit.");
        byte[] native = File.ReadAllBytes(modelPath);
        DqixNsbmdModel model = DqixNsbmd.Read(native, modelPath);
        Need(model.Nodes.Count > 0, "Model \"" + modelPath + "\" declares no nodes, so it is not rigged.");

        List<DqixNsbcaAnimation> animations = new List<DqixNsbcaAnimation>();
        if (!String.IsNullOrEmpty(clipPath))
        {
            Need(File.Exists(clipPath), "Clip \"" + clipPath + "\" does not exist.");
            FileInfo clipInfo = new FileInfo(clipPath);
            Need(clipInfo.Length > 0 && clipInfo.Length <= DqixNsbca.MaxBytes, "Clip size " + clipInfo.Length + " is outside the reader's limit.");
            animations.AddRange(DqixNsbca.Read(File.ReadAllBytes(clipPath), clipPath));
        }

        List<DqixModelExportTexture> owned = null;
        try
        {
            IList<DqixModelExportTexture> bindings = suppliedBindings;
            bool compatibilityFallback = false;
            string compatibilityReason = null;
            if (bindings == null)
            {
                string libraryRoot = Options != null ? Options.Workspace : null;
                try { owned = DqixModelResources.ResolveGameRuleExportBindings(modelPath, libraryRoot, token); }
                catch (InvalidDataException productionError)
                {
                    if (!IsCompatibilityEvidenceError(productionError.Message)) throw;
                    compatibilityFallback = true;
                    compatibilityReason = productionError.Message;
                    owned = CompatibilityBindings(modelPath, libraryRoot, token);
                }
                bindings = owned;
            }
            Builder builder = new Builder(model, bindings ?? new List<DqixModelExportTexture>());
            Result result = builder.Build(animations, token);
            List<string> errors = builder.Validate();
            if (errors.Count > 0) throw new InvalidDataException("glTF validation failed: " + String.Join("; ", errors.ToArray()));
            Directory.CreateDirectory(full);
            if (!glb && builder.Images.Count > 0)
            {
                string imageDirectory = Path.Combine(full, "images");
                Directory.CreateDirectory(imageDirectory);
                foreach (ImageFile image in builder.Images)
                {
                    string imagePath = Path.Combine(imageDirectory, Path.GetFileName(image.Uri));
                    DqixNsbmdExport.WritePng(imagePath, image.Rgba, image.Width, image.Height);
                    byte[] header = new byte[8];
                    using (FileStream stream = File.OpenRead(imagePath))
                    {
                        Need(stream.Read(header, 0, 8) == 8, "glTF image " + image.Uri + " was not written as a PNG.");
                    }
                    Need(header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                        && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
                        "glTF image " + image.Uri + " has no PNG signature.");
                    Need(new FileInfo(imagePath).Length > 8, "glTF image " + image.Uri + " is empty.");
                }
            }
            if (glb && builder.Images.Count > 0)
            {
                foreach (ImageFile image in builder.Images)
                {
                    byte[] png = DqixNsbmdExport.PngBytes(image.Rgba, image.Width, image.Height);
                    Need(png.Length > 8 && png[0] == 0x89 && png[1] == 0x50 && png[2] == 0x4E && png[3] == 0x47
                        && png[4] == 0x0D && png[5] == 0x0A && png[6] == 0x1A && png[7] == 0x0A,
                        "GLB image " + image.Name + " has no PNG signature.");
                }
            }
            result.Images = builder.Images.Count;
            result.Materials = builder.MaterialCount;
            result.TexturedMeshes = builder.TexturedMeshes;
            result.UntexturedMeshes = builder.UntexturedMeshes;
            result.Warnings.AddRange(builder.Warnings);
            if (compatibilityFallback)
                result.Warnings.Add("Production material-binding evidence was unavailable (" + compatibilityReason + "); the existing ReadWithTextures rule supplied the bindings.");
            string stem = SafeStem(Path.GetFileNameWithoutExtension(modelPath));
            if (!glb)
            {
                string gltfPath = Path.Combine(full, stem + ".gltf");
                string binPath = Path.Combine(full, stem + ".bin");
                byte[] binary = builder.Buffer();
                File.WriteAllBytes(binPath, binary);
                string json = builder.Json(Path.GetFileName(binPath), binary.Length);
                File.WriteAllText(gltfPath, json, new UTF8Encoding(false));
                result.GltfPath = gltfPath; result.BinPath = binPath;
                result.GltfBytes = new FileInfo(gltfPath).Length; result.BinBytes = binary.Length;
                result.ValidatedImages = builder.Images.Count;
                result.ValidatedMaterials = builder.MaterialCount;
                result.ValidatedTextures = builder.TextureCount;
                result.ManifestPath = WriteManifest(full, stem, modelPath, native, gltfPath, binPath, builder.Images, result.MaterialOutcomes, result.Warnings);
            }
            else
            {
                string glbPath = Path.Combine(full, stem + ".glb");
                byte[] glbBytes = builder.Glb();
                Need(glbBytes.Length >= 20 && glbBytes[0] == (byte)'g' && glbBytes[1] == (byte)'l' && glbBytes[2] == (byte)'T' && glbBytes[3] == (byte)'F',
                    "GLB output has no glTF header.");
                File.WriteAllBytes(glbPath, glbBytes);
                result.GlbPath = glbPath;
                result.GlbBytes = glbBytes.Length;
                result.ValidatedImages = builder.Images.Count;
                result.ValidatedMaterials = builder.MaterialCount;
                result.ValidatedTextures = builder.TextureCount;
                result.ManifestPath = WriteGlbManifest(full, stem, modelPath, native, glbPath, builder.Images, result.MaterialOutcomes, result.Warnings);
            }
            result.Summary = Summary(result);

            DqixMaterialAnimation.Clip materialAnimation = DqixMaterialAnimation.Scan(modelPath, model);
            result.PatternImages = DqixMaterialAnimation.ResolveImages(materialAnimation, model, Path.Combine(full, "images"));
            result.MaterialClipPath = DqixMaterialAnimation.Write(materialAnimation, full, stem);
            result.MaterialTracks = materialAnimation.Tracks.Count;
            result.PatternTracks = materialAnimation.Patterns.Count;
            result.MaterialFrames = materialAnimation.Frames;
            result.PatternKeys = materialAnimation.Keys;
            result.RefusedMaterialClips = materialAnimation.Refused.Count;
            foreach (DqixMaterialAnimation.Track track in materialAnimation.Tracks) if (track.Bound) result.BoundMaterialTracks++;
            return result;
        }
        finally
        {
            if (owned != null) foreach (var item in owned) item.Dispose();
        }
    }

    public static bool IsCompatibilityEvidenceError(string message)
    {
        if (String.IsNullOrEmpty(message)) return false;
        return message.IndexOf("Unsupported ", StringComparison.Ordinal) >= 0
            || message.IndexOf("material dictionary", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("pairing dictionary", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("Material binding range", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Compatibility path for a native model whose layout the production static material-binding
    // evidence parser does not admit (the synthetic gate fixture is one). It reuses the existing
    // shared ReadWithTextures rule; it never runs for a model with production evidence.
    public static List<DqixModelExportTexture> CompatibilityBindings(string modelPath, string workspace, CancellationToken token)
    {
        DqixNsbmdModel model = DqixNsbmd.ReadWithTextures(modelPath, workspace, token);
        var list = new List<DqixModelExportTexture>();
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            var exported = new DqixModelExportTexture { Model = 0, Material = material.Index, MaterialName = material.Name ?? "", TextureName = material.TextureName ?? "", PaletteName = material.PaletteName ?? "" };
            list.Add(exported);
            exported.NativeAlpha = (int)((material.PolygonAttr >> 16) & 31);
            exported.DoubleSided = (material.PolygonAttr & (1u << 6)) != 0;
            if (String.IsNullOrEmpty(material.TextureName)) { exported.Reason = "material names no texture"; continue; }
            DqixNsbmdTexture texture = model.FindTexture(material.TextureName);
            if (texture == null || texture.Rgba == null || texture.Width <= 0 || texture.Height <= 0)
            {
                exported.Reason = "no image the shared ReadWithTextures rule proves";
                continue;
            }
            try
            {
                var addressing = new DqixModelResources.Addressing { Width = texture.Width, Height = texture.Height, Parameters = texture.Parameters };
                DqixTextureEvidence.Texture info = new DqixTextureEvidence.Texture();
                info.Name = texture.Name; info.Width = texture.Width; info.Height = texture.Height; info.Format = texture.Format;
                info.Params = texture.Parameters; info.OriginalWidth = texture.OriginalWidth; info.OriginalHeight = texture.OriginalHeight;
                DqixModelResources.ResolveTextureTransform(addressing, info);
                Bitmap pixels = BitmapFromRgba(texture.Rgba, texture.Width, texture.Height);
                string hash = DqixNsbmdExport.Sha256Bytes(texture.Rgba);
                bool alpha = false;
                for (int i = 3; i < texture.Rgba.Length; i += 4) if (texture.Rgba[i] != 255) { alpha = true; break; }
                exported.Pixels = pixels;
                exported.Address = addressing;
                exported.Textured = true;
                exported.Alpha = alpha;
                exported.NativeTexture = String.IsNullOrEmpty(texture.Bank) && String.IsNullOrEmpty(texture.Provenance);
                exported.Provenance = !String.IsNullOrEmpty(texture.Provenance) ? texture.Provenance : (exported.NativeTexture ? "the model's own TEX0" : "unique-name fallback");
                exported.ContentSHA256 = hash;
                exported.Width = texture.Width; exported.Height = texture.Height;
                exported.Reason = "";
            }
            catch (Exception error)
            {
                if (error is OperationCanceledException) throw;
                exported.Reason = "the shared texture fallback was refused: " + error.Message;
            }
        }
        return list;
    }

    static Bitmap BitmapFromRgba(byte[] rgba, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 4;
                bitmap.SetPixel(x, y, Color.FromArgb(rgba[at + 3], rgba[at], rgba[at + 1], rgba[at + 2]));
            }
        return bitmap;
    }

    static string WriteManifest(string full, string stem, string modelPath, byte[] native,
        string gltfPath, string binPath, IList<ImageFile> images, IList<MaterialOutcome> outcomes, IList<string> warnings)
    {
        string path = Path.Combine(full, stem + ".bundle.json");
        StringBuilder json = new StringBuilder();
        json.Append("{\n  \"format\": \"dqix-gltf-bundle/1\",\n");
        json.Append("  \"source\": \"").Append(Escape(Path.GetFileName(modelPath))).Append("\",\n");
        json.Append("  \"sourceSha256\": \"").Append(Sha256(native)).Append("\",\n");
        json.Append("  \"gltf\": \"").Append(Escape(Path.GetFileName(gltfPath))).Append("\",\n");
        json.Append("  \"gltfSha256\": \"").Append(Sha256File(gltfPath)).Append("\",\n");
        json.Append("  \"bin\": \"").Append(Escape(Path.GetFileName(binPath))).Append("\",\n");
        json.Append("  \"binSha256\": \"").Append(Sha256File(binPath)).Append("\",\n");
        json.Append("  \"images\": [\n");
        for (int i = 0; i < images.Count; i++)
        {
            if (i > 0) json.Append(",\n");
            ImageFile image = images[i];
            string imagePath = Path.Combine(full, image.Uri.Replace('/', Path.DirectorySeparatorChar));
            json.Append("    {\"uri\": \"").Append(Escape(image.Uri)).Append("\", \"name\": \"").Append(Escape(image.Name))
                .Append("\", \"width\": ").Append(image.Width).Append(", \"height\": ").Append(image.Height)
                .Append(", \"sha256\": \"").Append(Sha256File(imagePath)).Append("\", \"bytes\": ").Append(new FileInfo(imagePath).Length).Append("}");
        }
        json.Append("\n  ],\n  \"materials\": [\n");
        for (int i = 0; i < outcomes.Count; i++)
        {
            if (i > 0) json.Append(",\n");
            MaterialOutcome o = outcomes[i];
            json.Append("    {\"index\": ").Append(o.MaterialIndex)
                .Append(", \"name\": \"").Append(Escape(o.Material ?? "")).Append("\"")
                .Append(", \"textureName\": \"").Append(Escape(o.TextureName ?? "")).Append("\"")
                .Append(", \"status\": \"").Append(o.Textured ? "textured" : "untextured").Append("\"")
                .Append(", \"reason\": \"").Append(Escape(o.Reason ?? "")).Append("\"")
                .Append(", \"provenance\": \"").Append(Escape(o.Provenance ?? "")).Append("\"")
                .Append(", \"width\": ").Append(o.Width).Append(", \"height\": ").Append(o.Height).Append("}");
        }
        json.Append("\n  ],\n  \"warnings\": [");
        for (int i = 0; i < warnings.Count; i++) { if (i > 0) json.Append(", "); json.Append("\"").Append(Escape(warnings[i])).Append("\""); }
        json.Append("]\n}\n");
        File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
        return path;
    }

    static string WriteGlbManifest(string full, string stem, string modelPath, byte[] native,
        string glbPath, IList<ImageFile> images, IList<MaterialOutcome> outcomes, IList<string> warnings)
    {
        string path = Path.Combine(full, stem + ".bundle.json");
        StringBuilder json = new StringBuilder();
        json.Append("{\n  \"format\": \"dqix-glb-bundle/1\",\n");
        json.Append("  \"source\": \"").Append(Escape(Path.GetFileName(modelPath))).Append("\",\n");
        json.Append("  \"sourceSha256\": \"").Append(Sha256(native)).Append("\",\n");
        json.Append("  \"glb\": \"").Append(Escape(Path.GetFileName(glbPath))).Append("\",\n");
        json.Append("  \"glbSha256\": \"").Append(Sha256File(glbPath)).Append("\",\n");
        json.Append("  \"images\": [\n");
        for (int i = 0; i < images.Count; i++)
        {
            if (i > 0) json.Append(",\n");
            ImageFile image = images[i];
            byte[] png = DqixNsbmdExport.PngBytes(image.Rgba, image.Width, image.Height);
            json.Append("    {\"name\": \"").Append(Escape(image.Name))
                .Append("\", \"embedded\": true, \"width\": ").Append(image.Width).Append(", \"height\": ").Append(image.Height)
                .Append(", \"sha256\": \"").Append(Sha256(png)).Append("\", \"bytes\": ").Append(png.Length).Append("}");
        }
        json.Append("\n  ],\n  \"materials\": [\n");
        for (int i = 0; i < outcomes.Count; i++)
        {
            if (i > 0) json.Append(",\n");
            MaterialOutcome o = outcomes[i];
            json.Append("    {\"index\": ").Append(o.MaterialIndex)
                .Append(", \"name\": \"").Append(Escape(o.Material ?? "")).Append("\"")
                .Append(", \"textureName\": \"").Append(Escape(o.TextureName ?? "")).Append("\"")
                .Append(", \"status\": \"").Append(o.Textured ? "textured" : "untextured").Append("\"")
                .Append(", \"reason\": \"").Append(Escape(o.Reason ?? "")).Append("\"")
                .Append(", \"provenance\": \"").Append(Escape(o.Provenance ?? "")).Append("\"")
                .Append(", \"width\": ").Append(o.Width).Append(", \"height\": ").Append(o.Height).Append("}");
        }
        json.Append("\n  ],\n  \"warnings\": [");
        for (int i = 0; i < warnings.Count; i++) { if (i > 0) json.Append(", "); json.Append("\"").Append(Escape(warnings[i])).Append("\""); }
        json.Append("]\n}\n");
        File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
        return path;
    }

    static string Sha256(byte[] bytes)
    {
        using (var sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }
    static string Sha256File(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder(64);
            foreach (byte b in hash) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string Escape(string value)
    {
        if (value == null) return String.Empty;
        StringBuilder text = new StringBuilder();
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4"));
            else text.Append(c);
        }
        return text.ToString();
    }

    static string SafeStem(string name)
    {
        if (String.IsNullOrEmpty(name)) return "texture";
        string source = name.Replace('/', '_').Replace('\\', '_');
        string cleanSource = Path.GetFileNameWithoutExtension(source);
        if (String.IsNullOrEmpty(cleanSource)) cleanSource = source;
        StringBuilder text = new StringBuilder();
        foreach (char c in cleanSource) text.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
        string clean = text.ToString().Trim('.', ' ');
        if (clean.Length == 0) return "texture";
        if (clean.Length > 80) clean = clean.Substring(0, 80);
        return clean;
    }

    sealed class Builder
    {
        readonly DqixNsbmdModel model;
        readonly double[][] world;
        readonly double[][] previewWorld;
        readonly IList<DqixModelExportTexture> bindings;
        readonly int targetModel;
        readonly List<byte[]> blobs = new List<byte[]>();
        readonly List<string> accessors = new List<string>();
        readonly List<string> bufferViews = new List<string>();
        readonly List<int> parent = new List<int>();
        readonly List<string> meshNodesJson = new List<string>();
        readonly List<int> meshNodeParent = new List<int>();
        readonly List<string> materialsJson = new List<string>();
        readonly List<string> texturesJson = new List<string>();
        readonly List<int> textureSources = new List<int>();
        readonly List<int> materialTextureIndices = new List<int>();
        readonly List<MaterialOutcome> outcomes = new List<MaterialOutcome>();
        readonly Dictionary<int, int> materialCache = new Dictionary<int, int>();
        readonly HashSet<int> materialHasTexture = new HashSet<int>();
        readonly Dictionary<string, int> imageCache = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly HashSet<string> usedImageStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, MaterialTexture> textures = new Dictionary<int, MaterialTexture>();
        public readonly List<ImageFile> Images = new List<ImageFile>();
        public readonly List<string> Warnings = new List<string>();
        readonly List<string> meshes = new List<string>();
        readonly List<string> animationsJson = new List<string>();
        readonly List<string> nodesJson = new List<string>();
        readonly List<string> skinsJson = new List<string>();
        public int TexturedMeshes, UntexturedMeshes, ExternalTextures;
        public int MaterialCount { get { return materialsJson.Count; } }
        public int TextureCount { get { return texturesJson.Count; } }
        int offset, vertices, triangles, skippedChannels, frameTotal;
        int channels;
        static int singularRest;

        sealed class MaterialTexture
        {
            public DqixModelExportTexture Binding;
            public string TextureName, Provenance, ContentSha, AtlasHash;
            public byte[] Rgba;
            public int Width, Height;
            public bool Alpha, AtlasAnyAlpha, AtlasPartialAlpha, AtlasZeroAlpha;
            public readonly Dictionary<int, List<float[]>> UVs = new Dictionary<int, List<float[]>>();
        }
        bool allHiddenAtRest;

        public Builder(DqixNsbmdModel model, IList<DqixModelExportTexture> bindings)
        {
            this.model = model;
            this.bindings = bindings ?? new List<DqixModelExportTexture>();
            targetModel = -1;
            foreach (var b in this.bindings) if (b.Model == 0) { targetModel = 0; break; }
            if (targetModel < 0) foreach (var b in this.bindings) if (b.Model >= 0) { targetModel = b.Model; break; }
            if (targetModel < 0) targetModel = 0;
            world = new double[model.Nodes.Count][];
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                double[] local = Local(model.Nodes[i]);
                int p = model.Nodes[i].Parent;
                world[i] = p >= 0 && p < model.Nodes.Count && world[p] != null ? Multiply(world[p], local) : local;
            }
            previewWorld = DqixNsbmdExport.RestWorld(model);
        }

        static double[] Local(DqixNsbmdNode node)
        {
            double[] rotation = new double[9];
            float[] source = node.Rotation;
            for (int i = 0; i < 9 && source != null && i < source.Length; i++) rotation[i] = source[i];
            double[] matrix = new double[16];
            matrix[0] = rotation[0] * node.Scale[0]; matrix[1] = rotation[3] * node.Scale[0]; matrix[2] = rotation[6] * node.Scale[0];
            matrix[4] = rotation[1] * node.Scale[1]; matrix[5] = rotation[4] * node.Scale[1]; matrix[6] = rotation[7] * node.Scale[1];
            matrix[8] = rotation[2] * node.Scale[2]; matrix[9] = rotation[5] * node.Scale[2]; matrix[10] = rotation[8] * node.Scale[2];
            matrix[12] = node.Translation[0]; matrix[13] = node.Translation[1]; matrix[14] = node.Translation[2];
            matrix[15] = 1;
            return matrix;
        }

        static double[] Multiply(double[] a, double[] b)
        {
            double[] result = new double[16];
            for (int column = 0; column < 4; column++)
                for (int row = 0; row < 4; row++)
                {
                    double sum = 0;
                    for (int k = 0; k < 4; k++) sum += a[k * 4 + row] * b[column * 4 + k];
                    result[column * 4 + row] = sum;
                }
            return result;
        }

        static double[] Invert(double[] m)
        {
            double[] inv = new double[16];
            inv[0] = m[5] * m[10] * m[15] - m[5] * m[11] * m[14] - m[9] * m[6] * m[15] + m[9] * m[7] * m[14] + m[13] * m[6] * m[11] - m[13] * m[7] * m[10];
            inv[4] = -m[4] * m[10] * m[15] + m[4] * m[11] * m[14] + m[8] * m[6] * m[15] - m[8] * m[7] * m[14] - m[12] * m[6] * m[11] + m[12] * m[7] * m[10];
            inv[8] = m[4] * m[9] * m[15] - m[4] * m[11] * m[13] - m[8] * m[5] * m[15] + m[8] * m[7] * m[13] + m[12] * m[5] * m[11] - m[12] * m[7] * m[9];
            inv[12] = -m[4] * m[9] * m[14] + m[4] * m[10] * m[13] + m[8] * m[5] * m[14] - m[8] * m[6] * m[13] - m[12] * m[5] * m[10] + m[12] * m[6] * m[9];
            inv[1] = -m[1] * m[10] * m[15] + m[1] * m[11] * m[14] + m[9] * m[2] * m[15] - m[9] * m[3] * m[14] - m[13] * m[2] * m[11] + m[13] * m[3] * m[10];
            inv[5] = m[0] * m[10] * m[15] - m[0] * m[11] * m[14] - m[8] * m[2] * m[15] + m[8] * m[3] * m[14] + m[12] * m[2] * m[11] - m[12] * m[3] * m[10];
            inv[9] = -m[0] * m[9] * m[15] + m[0] * m[11] * m[13] + m[8] * m[1] * m[15] - m[8] * m[3] * m[13] - m[12] * m[1] * m[11] + m[12] * m[3] * m[9];
            inv[13] = m[0] * m[9] * m[14] - m[0] * m[10] * m[13] - m[8] * m[1] * m[14] + m[8] * m[2] * m[13] + m[12] * m[1] * m[10] - m[12] * m[2] * m[9];
            inv[2] = m[1] * m[6] * m[15] - m[1] * m[7] * m[14] - m[5] * m[2] * m[15] + m[5] * m[3] * m[14] + m[13] * m[2] * m[7] - m[13] * m[3] * m[6];
            inv[6] = -m[0] * m[6] * m[15] + m[0] * m[7] * m[14] + m[4] * m[2] * m[15] - m[4] * m[3] * m[14] - m[12] * m[2] * m[7] + m[12] * m[3] * m[6];
            inv[10] = m[0] * m[5] * m[15] - m[0] * m[7] * m[13] - m[4] * m[1] * m[15] + m[4] * m[3] * m[13] + m[12] * m[1] * m[7] - m[12] * m[3] * m[5];
            inv[14] = -m[0] * m[5] * m[14] + m[0] * m[6] * m[13] + m[4] * m[1] * m[14] - m[4] * m[2] * m[13] - m[12] * m[1] * m[6] + m[12] * m[2] * m[5];
            inv[3] = -m[1] * m[6] * m[11] + m[1] * m[7] * m[10] + m[5] * m[2] * m[11] - m[5] * m[3] * m[10] - m[9] * m[2] * m[7] + m[9] * m[3] * m[6];
            inv[7] = m[0] * m[6] * m[11] - m[0] * m[7] * m[10] - m[4] * m[2] * m[11] + m[4] * m[3] * m[10] + m[8] * m[2] * m[7] - m[8] * m[3] * m[6];
            inv[11] = -m[0] * m[5] * m[11] + m[0] * m[7] * m[9] + m[4] * m[1] * m[11] - m[4] * m[3] * m[9] - m[8] * m[1] * m[7] + m[8] * m[3] * m[5];
            inv[15] = m[0] * m[5] * m[10] - m[0] * m[6] * m[9] - m[4] * m[1] * m[10] + m[4] * m[2] * m[9] + m[8] * m[1] * m[6] - m[8] * m[2] * m[5];
            double det = m[0] * inv[0] + m[1] * inv[4] + m[2] * inv[8] + m[3] * inv[12];
            if (Math.Abs(det) <= 1e-9) { singularRest++; return new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }; }
            for (int i = 0; i < 16; i++) inv[i] /= det;
            return inv;
        }

        void PrepareMaterials(CancellationToken token)
        {
            for (int mi = 0; mi < model.Materials.Count; mi++)
            {
                token.ThrowIfCancellationRequested();
                DqixNsbmdMaterial material = model.Materials[mi];
                MaterialOutcome outcome = new MaterialOutcome();
                outcome.MaterialIndex = mi;
                outcome.Material = material.Name;
                outcome.TextureName = material.TextureName;
                outcomes.Add(outcome);
                DqixModelExportTexture binding = null;
                foreach (var candidate in bindings)
                    if (candidate.Model == targetModel && candidate.Material == mi) { binding = candidate; break; }
                if (String.IsNullOrEmpty(material.TextureName)) { outcome.Reason = "material names no texture"; continue; }
                if (binding == null) { outcome.Reason = "No production texture binding row for this material."; continue; }
                if (binding.FlatColor)
                {
                    outcome.Reason = String.IsNullOrEmpty(binding.Reason) ? "native flat material colour (no texture)" : binding.Reason;
                    continue;
                }
                if (!binding.Textured || binding.Pixels == null || binding.Address == null)
                {
                    outcome.Reason = String.IsNullOrEmpty(binding.Reason) ?
                        (binding.Address == null ? "Missing native material addressing." : "The production binding returned no pixels.") : binding.Reason;
                    continue;
                }
                var group = new List<DqixNsbmdShape>();
                foreach (DqixNsbmdShape shape in model.Shapes)
                    if (shape.MaterialIndex == mi && shape.Positions.Count > 0 && shape.Texcoords.Count == shape.Positions.Count) group.Add(shape);
                if (group.Count == 0) { outcome.Reason = "no drawn shape carries texture coordinates"; continue; }
                try
                {
                    var part = new DqixModelPart();
                    var offsets = new Dictionary<int, int>();
                    int indexBase = 0;
                    foreach (DqixNsbmdShape shape in group)
                    {
                        offsets[shape.Index] = part.UV.Count;
                        foreach (float[] ignored in shape.Positions) part.Positions.Add(new Point3D());
                        foreach (float[] uv in shape.Texcoords)
                            part.UV.Add(new System.Windows.Point((double)uv[0] / binding.Width, (double)uv[1] / binding.Height));
                        foreach (int index in shape.Triangles) part.Indices.Add(indexBase + index);
                        indexBase += shape.Positions.Count;
                    }
                    using (Bitmap atlas = DqixModelResources.SamplingAtlas(part, binding.Pixels, binding.Address, token))
                    {
                        MaterialTexture prepared = new MaterialTexture();
                        prepared.Binding = binding;
                        prepared.TextureName = String.IsNullOrEmpty(material.TextureName) ? binding.TextureName : material.TextureName;
                        prepared.Provenance = binding.Provenance ?? "";
                        prepared.ContentSha = binding.ContentSHA256 ?? "";
                        prepared.Rgba = DqixNsbmdExport.BitmapRgba(atlas);
                        prepared.Width = atlas.Width; prepared.Height = atlas.Height;
                        DqixExportMaterialAlpha.TextureStats(prepared.Rgba, out prepared.AtlasAnyAlpha, out prepared.AtlasPartialAlpha, out prepared.AtlasZeroAlpha);
                        prepared.Alpha = binding.Alpha || prepared.AtlasAnyAlpha;
                        prepared.AtlasHash = Sha256(prepared.Rgba);
                        foreach (DqixNsbmdShape shape in group)
                        {
                            int start = offsets[shape.Index];
                            var uvs = new List<float[]>(shape.Positions.Count);
                            for (int k = 0; k < shape.Positions.Count; k++)
                            {
                                System.Windows.Point uv = part.UV[start + k];
                                uvs.Add(new float[] { (float)uv.X, (float)uv.Y });
                            }
                            prepared.UVs[shape.Index] = uvs;
                        }
                        textures[mi] = prepared;
                        outcome.Textured = true;
                        outcome.Width = atlas.Width; outcome.Height = atlas.Height;
                        outcome.Provenance = prepared.Provenance;
                    }
                }
                catch (Exception error)
                {
                    if (error is OperationCanceledException) throw;
                    outcome.Reason = "Native texture addressing refused: " + error.Message;
                }
            }
        }

        void ComputeAllHiddenAtRest()
        {
            bool anyHidden = false, anyVisible = false;
            for (int mi = 0; mi < model.Materials.Count; mi++)
            {
                DqixNsbmdMaterial material = model.Materials[mi];
                DqixModelExportTexture binding = null;
                foreach (var candidate in bindings)
                    if (candidate.Model == targetModel && candidate.Material == mi) { binding = candidate; break; }
                bool hasShape = false;
                foreach (DqixNsbmdShape shape in model.Shapes)
                    if (shape.MaterialIndex == mi && shape.Positions.Count > 0 && shape.Triangles.Count >= 3) { hasShape = true; break; }
                if (!hasShape) continue;
                bool drawable = binding != null && (binding.FlatColor || (!String.IsNullOrEmpty(material.TextureName) && binding.Textured && binding.Pixels != null && binding.Address != null));
                if (!drawable) { anyVisible = true; continue; }
                int nativeAlpha = binding.NativeAlpha;
                if (nativeAlpha == 0) anyHidden = true; else anyVisible = true;
            }
            allHiddenAtRest = anyHidden && !anyVisible;
        }

        static string AlphaModeName(DqixExportAlphaMode mode)
        {
            if (mode == DqixExportAlphaMode.Mask) return "MASK";
            if (mode == DqixExportAlphaMode.Blend || mode == DqixExportAlphaMode.Hidden) return "BLEND";
            return "OPAQUE";
        }

        void AppendGlTFAlpha(StringBuilder text, DqixExportAlphaMode mode, double factor)
        {
            if (mode == DqixExportAlphaMode.Mask) text.Append(",\"alphaMode\":\"MASK\",\"alphaCutoff\":0.5");
            else if (mode == DqixExportAlphaMode.Blend || mode == DqixExportAlphaMode.Hidden) text.Append(",\"alphaMode\":\"BLEND\"");
        }

        public Result Build(List<DqixNsbcaAnimation> animations, CancellationToken token)
        {
            PrepareMaterials(token);
            ComputeAllHiddenAtRest();
            Result result = new Result();
            result.Joints = model.Nodes.Count;
            result.Skins = 1;
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                int p = model.Nodes[i].Parent;
                parent.Add(p >= 0 && p < model.Nodes.Count && p != i ? p : -1);
            }
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                int cursor = i, steps = 0;
                while (cursor >= 0 && parent[cursor] >= 0 && steps <= model.Nodes.Count) { cursor = parent[cursor]; steps++; }
                if (steps > model.Nodes.Count) parent[i] = -1;
            }
            List<double[]> inverse = new List<double[]>();
            for (int i = 0; i < model.Nodes.Count; i++) inverse.Add(Invert(world[i]));
            int ibmAccessor = AddAccessor("MAT4", inverse.Count, 5126, false, "", MatrixBlob(inverse), "inverse bind matrices");
            string skin = "{\"name\":\"DQIX skin\",\"joints\":[" + Join(0, model.Nodes.Count) + "],\"inverseBindMatrices\":" + ibmAccessor + ",\"skeleton\":0}";
            skinsJson.Add(skin);

            Dictionary<int, int> meshByShape = new Dictionary<int, int>();
            for (int s = 0; s < model.Shapes.Count; s++)
            {
                token.ThrowIfCancellationRequested();
                DqixNsbmdShape shape = model.Shapes[s];
                if (shape.Positions.Count == 0 || shape.Triangles.Count < 3) continue;
                DqixSkinExpression baseExpression = SkinExpressionFor(s);
                Dictionary<int, double> weights = WeightsForExpression(baseExpression);
                // A model without an SBC skin (or with an empty blend expression) is rigid: bind its
                // vertices to the root joint, which is what the preview renders, instead of refusing
                // the whole export. A model with no nodes at all still cannot produce a valid skin.
                if (weights.Count == 0 && model.Nodes.Count > 0) weights[0] = 1.0;
                if (weights.Count == 0) throw new InvalidDataException("Shape " + s + " has no usable skin blend or root node, so JOINTS_0 cannot be written.");
                meshes.Add(MeshJson(shape, baseExpression, weights, s));
                meshByShape[s] = meshes.Count - 1;
                vertices += shape.Positions.Count;
                triangles += shape.Triangles.Count / 3;
            }
            Need(meshes.Count > 0 || model.Shapes.Count == 0, "No shape of \"" + model.ModelName + "\" could be written as a mesh.");
            foreach (MaterialOutcome outcome in outcomes) result.MaterialOutcomes.Add(outcome);

            foreach (KeyValuePair<int, int> written in meshByShape)
            {
                int bone = BoneForShape(written.Key);
                if (bone < 0 || bone >= model.Nodes.Count) bone = model.Nodes.Count > 0 ? 0 : -1;
                meshNodeParent.Add(bone);
                meshNodesJson.Add("{\"name\":\"mesh_" + written.Key.ToString(Inv) + "\",\"mesh\":" + written.Value.ToString(Inv) + ",\"skin\":0}");
            }
            for (int i = 0; i < model.Nodes.Count; i++) nodesJson.Add(NodeJson(i));
            result.Nodes = model.Nodes.Count + meshNodesJson.Count;
            int animationIndex = 0;
            foreach (DqixNsbcaAnimation animation in animations)
            {
                string animationJson = AnimationJson(animation, animationIndex);
                if (animationJson != null) animationsJson.Add(animationJson);
                animationIndex++;
            }
            result.Animations = animationsJson.Count;
            result.AnimationChannels = channels;
            result.SkippedChannels = skippedChannels;
            result.SubstitutedIbms = singularRest;
            result.Frames = frameTotal;
            result.Meshes = meshes.Count;
            if (meshes.Count == 0) { skinsJson.Clear(); result.Skins = 0; result.Meshless = true; }
            result.Shapes = meshes.Count;
            result.Vertices = vertices;
            result.Triangles = triangles;
            return result;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Images.Count != texturesJson.Count) errors.Add("image/texture count mismatch " + Images.Count + " != " + texturesJson.Count);
            if (Images.Count != textureSources.Count) errors.Add("image/source count mismatch");
            var uris = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Images.Count; i++)
            {
                ImageFile image = Images[i];
                if (image == null || image.Width <= 0 || image.Height <= 0 || image.Rgba == null || image.Rgba.Length != image.Width * image.Height * 4)
                    errors.Add("image " + i + " has invalid RGBA pixels");
                else if (String.IsNullOrEmpty(image.Uri) || !image.Uri.StartsWith("images/", StringComparison.Ordinal) || !image.Uri.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    errors.Add("image " + i + " has an invalid relative URI");
                else if (!uris.Add(image.Uri)) errors.Add("duplicate image URI " + image.Uri);
                if (String.IsNullOrEmpty(image.Name) || !names.Add(image.Name)) errors.Add("image " + i + " has a missing or duplicate name");
            }
            for (int i = 0; i < textureSources.Count; i++)
                if (textureSources[i] < 0 || textureSources[i] >= Images.Count) errors.Add("texture " + i + " references a missing image");
            for (int i = 0; i < materialTextureIndices.Count; i++)
                if (materialTextureIndices[i] >= TextureCount) errors.Add("material " + i + " references a missing texture");
            return errors;
        }

        DqixSkinExpression SkinExpressionFor(int shapeIndex)
        {
            DqixNsbmdSkin skin = null;
            foreach (DqixNsbmdSkin candidate in model.Skins)
                if (candidate.MeshIndex == shapeIndex) { skin = candidate; break; }
            if (skin == null) foreach (DqixNsbmdSkin candidate in model.Skins) if (candidate != null) { skin = candidate; break; }
            return skin != null ? skin.Expression : null;
        }

        Dictionary<int, double> WeightsForExpression(DqixSkinExpression expression)
        {
            Dictionary<int, double> result = new Dictionary<int, double>();
            if (expression == null) return result;
            Collect(expression, 1.0, result);
            if (result.Count == 0) return result;
            List<KeyValuePair<int, double>> ordered = new List<KeyValuePair<int, double>>(result);
            ordered.Sort(delegate(KeyValuePair<int, double> a, KeyValuePair<int, double> b) { return b.Value.CompareTo(a.Value); });
            result.Clear();
            double total = 0;
            for (int i = 0; i < ordered.Count && i < 4; i++)
            {
                if (ordered[i].Value <= 0) continue;
                result[ordered[i].Key] = ordered[i].Value;
                total += ordered[i].Value;
            }
            if (total <= 0) return result;
            foreach (int key in new List<int>(result.Keys)) result[key] /= total;
            return result;
        }

        void Collect(DqixSkinExpression expression, double weight, Dictionary<int, double> into)
        {
            DqixSkinBone bone = expression as DqixSkinBone;
            if (bone != null)
            {
                if (bone.Bone < 0 || bone.Bone >= model.Nodes.Count) { skippedChannels++; return; }
                into[bone.Bone] = (into.ContainsKey(bone.Bone) ? into[bone.Bone] : 0) + weight;
                return;
            }
            DqixSkinScaled scaled = expression as DqixSkinScaled;
            if (scaled != null) { Collect(scaled.Inner, weight, into); return; }
            DqixSkinBlend blend = expression as DqixSkinBlend;
            if (blend == null || blend.Terms == null) return;
            for (int i = 0; i < blend.Terms.Length; i++)
            {
                double member = weight * (blend.Weights != null && i < blend.Weights.Length ? blend.Weights[i] : 0);
                if (blend.Terms[i] != null) Collect(blend.Terms[i], member, into);
            }
        }

        string NodeJson(int index)
        {
            DqixNsbmdNode node = model.Nodes[index];
            StringBuilder json = new StringBuilder();
            json.Append("{\"name\":\"").Append(Escape(String.IsNullOrEmpty(node.Name) ? "node" + index.ToString(Inv) : node.Name)).Append('"');
            json.Append(",\"translation\":[").Append(F(node.Translation[0])).Append(",").Append(F(node.Translation[1])).Append(",").Append(F(node.Translation[2])).Append(']');
            double[] quaternion = Quaternion(node.Rotation);
            json.Append(",\"rotation\":[").Append(F((float)quaternion[0])).Append(",").Append(F((float)quaternion[1])).Append(",")
                .Append(F((float)quaternion[2])).Append(",").Append(F((float)quaternion[3])).Append(']');
            json.Append(",\"scale\":[").Append(F(node.Scale[0])).Append(",").Append(F(node.Scale[1])).Append(",").Append(F(node.Scale[2])).Append(']');
            List<int> children = new List<int>();
            for (int i = 0; i < model.Nodes.Count; i++) if (parent[i] == index) children.Add(i);
            for (int k = 0; k < meshNodeParent.Count; k++) if (meshNodeParent[k] == index) children.Add(model.Nodes.Count + k);
            if (children.Count > 0) json.Append(",\"children\":[").Append(String.Join(",", children.ConvertAll(c => c.ToString(Inv)).ToArray())).Append(']');
            json.Append('}');
            return json.ToString();
        }

        static double[] Quaternion(float[] m)
        {
            double trace = m[0] + m[4] + m[8];
            double x, y, z, w;
            if (trace > 0)
            {
                double s = Math.Sqrt(trace + 1.0) * 2;
                w = 0.25 * s; x = (m[7] - m[5]) / s; y = (m[2] - m[6]) / s; z = (m[3] - m[1]) / s;
            }
            else if (m[0] > m[4] && m[0] > m[8])
            {
                double s = Math.Sqrt(1.0 + m[0] - m[4] - m[8]) * 2;
                w = (m[7] - m[5]) / s; x = 0.25 * s; y = (m[1] + m[3]) / s; z = (m[2] + m[6]) / s;
            }
            else if (m[4] > m[8])
            {
                double s = Math.Sqrt(1.0 + m[4] - m[0] - m[8]) * 2;
                w = (m[2] - m[6]) / s; x = (m[1] + m[3]) / s; y = 0.25 * s; z = (m[5] + m[7]) / s;
            }
            else
            {
                double s = Math.Sqrt(1.0 + m[8] - m[0] - m[4]) * 2;
                w = (m[3] - m[1]) / s; x = (m[2] + m[6]) / s; y = (m[5] + m[7]) / s; z = 0.25 * s;
            }
            double length = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (length < 1e-9) return new double[] { 0, 0, 0, 1 };
            return new double[] { x / length, y / length, z / length, w / length };
        }

        string MeshJson(DqixNsbmdShape shape, DqixSkinExpression baseExpression, Dictionary<int, double> baseWeights, int shapeIndex)
        {
            List<float[]> positions = shape.Positions;
            int count = positions.Count;
            double[] min = new double[] { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] max = new double[] { double.MinValue, double.MinValue, double.MinValue };
            byte[] positionBlob = new byte[count * 12];
            byte[] normalBlob = shape.Normals.Count == count ? new byte[count * 12] : null;
            byte[] jointBlob = new byte[count * 8];
            byte[] weightBlob = new byte[count * 16];
            double[] shapeMatrix = DqixNsbmdExport.ShapeMatrix(model, previewWorld, shape, Warnings);
            var matrixCache = new Dictionary<int, double[]> { { -1, shapeMatrix } };
            var weightCache = new Dictionary<int, Dictionary<int, double>> { { -1, baseWeights } };
            for (int i = 0; i < count; i++)
            {
                int slot = i < shape.VertexSlots.Count ? shape.VertexSlots[i] : -1;
                double[] vertexMatrix;
                Dictionary<int, double> weights;
                if (!matrixCache.TryGetValue(slot, out vertexMatrix))
                {
                    DqixSkinExpression restored = null;
                    if (slot >= 0) shape.Restored.TryGetValue(slot, out restored);
                    double[] restoredMatrix = restored != null ? DqixNsbmdExport.EvaluatePreviewSkin(model, restored, previewWorld) : null;
                    Dictionary<int, double> restoredWeights = restoredMatrix != null ? WeightsForExpression(restored) : null;
                    if (restoredMatrix == null || restoredWeights == null || restoredWeights.Count == 0)
                    {
                        if (slot >= 0) Warnings.Add("Shape " + shape.Index + " restored matrix slot " + slot + " has no skin expression; used the shape matrix.");
                        vertexMatrix = shapeMatrix;
                        weights = baseWeights;
                    }
                    else
                    {
                        vertexMatrix = restoredMatrix;
                        weights = restoredWeights;
                    }
                    matrixCache[slot] = vertexMatrix;
                    weightCache[slot] = weights;
                }
                else weights = weightCache[slot];
                float[] scale = i < shape.VertexScales.Count ? shape.VertexScales[i] : null;
                double[] m = DqixNsbmdExport.ScalePreviewMatrix(vertexMatrix, scale);
                float[] p = positions[i];
                double px = m[0] * p[0] + m[1] * p[1] + m[2] * p[2] + m[9];
                double py = m[3] * p[0] + m[4] * p[1] + m[5] * p[2] + m[10];
                double pz = m[6] * p[0] + m[7] * p[1] + m[8] * p[2] + m[11];
                Array.Copy(BitConverter.GetBytes((float)px), 0, positionBlob, i * 12, 4);
                Array.Copy(BitConverter.GetBytes((float)py), 0, positionBlob, i * 12 + 4, 4);
                Array.Copy(BitConverter.GetBytes((float)pz), 0, positionBlob, i * 12 + 8, 4);
                min[0] = Math.Min(min[0], px); min[1] = Math.Min(min[1], py); min[2] = Math.Min(min[2], pz);
                max[0] = Math.Max(max[0], px); max[1] = Math.Max(max[1], py); max[2] = Math.Max(max[2], pz);
                if (normalBlob != null)
                {
                    float[] normal = shape.Normals[i];
                    double nx = m[0] * normal[0] + m[1] * normal[1] + m[2] * normal[2];
                    double ny = m[3] * normal[0] + m[4] * normal[1] + m[5] * normal[2];
                    double nz = m[6] * normal[0] + m[7] * normal[1] + m[8] * normal[2];
                    double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (length > 1e-12) { nx /= length; ny /= length; nz /= length; } else { nx = 0; ny = 1; nz = 0; }
                    Array.Copy(BitConverter.GetBytes((float)nx), 0, normalBlob, i * 12, 4);
                    Array.Copy(BitConverter.GetBytes((float)ny), 0, normalBlob, i * 12 + 4, 4);
                    Array.Copy(BitConverter.GetBytes((float)nz), 0, normalBlob, i * 12 + 8, 4);
                }
                List<int> joints = new List<int>(weights.Keys);
                joints.Sort();
                for (int c = 0; c < 4; c++)
                {
                    int joint = c < joints.Count ? joints[c] : 0;
                    double weight = c < joints.Count ? weights[joints[c]] : 0;
                    Need(joint >= 0 && joint < model.Nodes.Count, "Joint index " + joint + " is outside the node list.");
                    Array.Copy(BitConverter.GetBytes((ushort)joint), 0, jointBlob, i * 8 + c * 2, 2);
                    Array.Copy(BitConverter.GetBytes((float)weight), 0, weightBlob, i * 16 + c * 4, 4);
                }
            }
            int positionAccessor = AddAccessor("VEC3", count, 5126, false, "\"min\":[" + F((float)min[0]) + "," + F((float)min[1]) + "," + F((float)min[2])
                + "],\"max\":[" + F((float)max[0]) + "," + F((float)max[1]) + "," + F((float)max[2]) + "]", positionBlob, "positions");
            string attributes = "\"POSITION\":" + positionAccessor;
            if (normalBlob != null)
                attributes += ",\"NORMAL\":" + AddAccessor("VEC3", count, 5126, true, "", normalBlob, "normals");
            bool textured;
            int material = MaterialFor(shape, out textured);
            if (textured)
            {
                MaterialTexture prepared = textures[shape.MaterialIndex];
                List<float[]> uvValues = prepared.UVs[shape.Index];
                byte[] uvs = new byte[count * 8];
                for (int i = 0; i < count; i++)
                {
                    // SamplingAtlas UVs use the preview's top-left texture origin, which is the glTF
                    // convention, so V is written directly (no OpenGL-style flip).
                    Array.Copy(BitConverter.GetBytes(uvValues[i][0]), 0, uvs, i * 8, 4);
                    Array.Copy(BitConverter.GetBytes(uvValues[i][1]), 0, uvs, i * 8 + 4, 4);
                }
                attributes += ",\"TEXCOORD_0\":" + AddAccessor("VEC2", count, 5126, true, "", uvs, "texture coordinates");
            }
            attributes += ",\"JOINTS_0\":" + AddAccessor("VEC4", count, 5123, false, "", jointBlob, "joint indices");
            attributes += ",\"WEIGHTS_0\":" + AddAccessor("VEC4", count, 5126, false, "", weightBlob, "skin weights");

            int target = shape.Triangles.Count;
            byte[] indexBlob = new byte[target * 4];
            for (int i = 0; i < target; i++)
            {
                int index = shape.Triangles[i];
                Need(index >= 0 && index < count, "Shape " + shapeIndex + " triangle index " + index + " is outside " + count + " vertices.");
                Array.Copy(BitConverter.GetBytes((uint)index), 0, indexBlob, i * 4, 4);
            }
            int indexAccessor = AddAccessor("SCALAR", target, 5125, false, "", indexBlob, "indices");
            if (textured) TexturedMeshes++; else UntexturedMeshes++;
            StringBuilder json = new StringBuilder();
            json.Append("{\"name\":\"").Append(Escape(String.IsNullOrEmpty(shape.Name) ? "shape" + shapeIndex.ToString(Inv) : shape.Name)).Append('"');
            json.Append(",\"primitives\":[{\"attributes\":{").Append(attributes).Append("},\"indices\":").Append(indexAccessor);
            if (material >= 0) json.Append(",\"material\":").Append(material.ToString(Inv));
            json.Append(",\"mode\":4}]}");
            return json.ToString();
        }

        int BoneForShape(int shapeIndex)
        {
            foreach (DqixNsbmdSkin skin in model.Skins)
            {
                if (skin.MeshIndex != shapeIndex) continue;
                DqixSkinBone direct = skin.Expression as DqixSkinBone;
                if (direct != null) return direct.Bone;
                List<int> binds = new List<int>();
                skin.CollectBinds(binds);
                if (binds.Count > 0) return binds[0];
            }
            return -1;
        }

        int MaterialFor(DqixNsbmdShape shape, out bool textured)
        {
            textured = false;
            int index = shape.MaterialIndex;
            if (index < 0 || index >= model.Materials.Count) return -1;
            int cached;
            if (materialCache.TryGetValue(index, out cached)) { textured = materialHasTexture.Contains(index); return cached; }
            MaterialTexture prepared = null;
            bool hasTexture = shape.Texcoords.Count == shape.Positions.Count && textures.TryGetValue(index, out prepared) && prepared.UVs.ContainsKey(shape.Index);
            DqixNsbmdMaterial material = model.Materials[index];
            if (hasTexture)
            {
                string textureName = !String.IsNullOrEmpty(material.TextureName) ? material.TextureName : (prepared.Binding != null ? prepared.Binding.TextureName : "");
                string baseStem = SafeStem(textureName);
                string cacheKey = baseStem + "|" + prepared.AtlasHash;
                int image;
                if (!imageCache.TryGetValue(cacheKey, out image))
                {
                    image = Images.Count;
                    string stem = baseStem; int suffix = 2;
                    while (usedImageStems.Contains(stem)) stem = baseStem + "_" + suffix++;
                    usedImageStems.Add(stem);
                    Images.Add(new ImageFile
                    {
                        Name = stem,
                        Uri = "images/" + stem + ".png",
                        Rgba = prepared.Rgba,
                        Width = prepared.Width,
                        Height = prepared.Height,
                        ExternalBank = prepared.Binding != null && !prepared.Binding.NativeTexture ? prepared.Provenance : null
                    });
                    imageCache.Add(cacheKey, image);
                    texturesJson.Add("{\"sampler\":0,\"source\":" + image.ToString(Inv) + "}");
                    textureSources.Add(image);
                    if (!String.IsNullOrEmpty(Images[image].ExternalBank)) ExternalTextures++;
                }
                int nativeAlpha = prepared.Binding != null ? prepared.Binding.NativeAlpha : (int)((material.PolygonAttr >> 16) & 31);
                double alphaFactor;
                DqixExportAlphaMode alphaMode = DqixExportMaterialAlpha.Classify(false, false, nativeAlpha, prepared.Alpha,
                    prepared.AtlasAnyAlpha, prepared.AtlasPartialAlpha, prepared.AtlasZeroAlpha, allHiddenAtRest, out alphaFactor);
                StringBuilder text = new StringBuilder();
                text.Append("{\"name\":\"").Append(Escape(String.IsNullOrEmpty(material.Name) ? "material" + index.ToString(Inv) : material.Name)).Append('"');
                text.Append(",\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":").Append(image.ToString(Inv)).Append("},\"metallicFactor\":0,\"roughnessFactor\":1");
                if ((alphaMode == DqixExportAlphaMode.Blend || alphaMode == DqixExportAlphaMode.Hidden) && alphaFactor < 0.999999)
                    text.Append(",\"baseColorFactor\":[1,1,1,").Append(D(alphaFactor)).Append("]");
                text.Append("}");
                text.Append(",\"doubleSided\":true");
                AppendGlTFAlpha(text, alphaMode, alphaFactor);
                text.Append(",\"extras\":{\"textureName\":\"").Append(Escape(textureName))
                    .Append("\",\"provenance\":\"").Append(Escape(prepared.Provenance))
                    .Append("\",\"textureContentSha256\":\"").Append(Escape(prepared.ContentSha))
                    .Append("\",\"nativeAlpha\":").Append(prepared.Binding != null ? prepared.Binding.NativeAlpha : 31)
                    .Append(",\"nativeDoubleSided\":").Append(prepared.Binding != null && prepared.Binding.DoubleSided ? "true" : "false")
                    .Append("}}");
                int written = materialsJson.Count;
                materialsJson.Add(text.ToString());
                materialTextureIndices.Add(image);
                materialCache.Add(index, written);
                materialHasTexture.Add(index);
                textured = true;
                return written;
            }
            // Untextured and flat-colour materials keep their name and native diffuse colour instead
            // of being dropped. No texture is substituted for a refusal.
            DqixModelExportTexture binding = null;
            foreach (var candidate in bindings)
                if (candidate.Model == targetModel && candidate.Material == index) { binding = candidate; break; }
            MaterialOutcome outcome = index < outcomes.Count ? outcomes[index] : null;
            double red, green, blue;
            if (binding != null && binding.FlatColor)
            {
                red = binding.FlatR / 255.0; green = binding.FlatG / 255.0; blue = binding.FlatB / 255.0;
            }
            else
            {
                red = Channel(material.DiffuseAmbient, 0); green = Channel(material.DiffuseAmbient, 5); blue = Channel(material.DiffuseAmbient, 10);
            }
            int fallbackNativeAlpha = binding != null ? binding.NativeAlpha : (int)((material.PolygonAttr >> 16) & 31);
            bool nativeDoubleSided = binding != null ? binding.DoubleSided : (material.PolygonAttr & (1u << 6)) != 0;
            bool flatColor = binding != null && binding.FlatColor;
            double fallbackFactor;
            DqixExportAlphaMode fallbackMode = DqixExportMaterialAlpha.Classify(!flatColor, flatColor, fallbackNativeAlpha, false,
                false, false, false, allHiddenAtRest, out fallbackFactor);
            StringBuilder fallback = new StringBuilder();
            fallback.Append("{\"name\":\"").Append(Escape(String.IsNullOrEmpty(material.Name) ? "material" + index.ToString(Inv) : material.Name)).Append('"');
            fallback.Append(",\"pbrMetallicRoughness\":{\"baseColorFactor\":[").Append(D(red)).Append(',').Append(D(green)).Append(',').Append(D(blue)).Append(',').Append(D(fallbackFactor)).Append("],\"metallicFactor\":0,\"roughnessFactor\":1}");
            fallback.Append(",\"doubleSided\":true");
            AppendGlTFAlpha(fallback, fallbackMode, fallbackFactor);
            fallback.Append(",\"extras\":{\"textureName\":\"").Append(Escape(material.TextureName ?? ""))
                .Append("\",\"provenance\":\"").Append(Escape(binding != null ? (binding.Provenance ?? "") : ""))
                .Append("\",\"textureContentSha256\":\"").Append(Escape(binding != null ? (binding.ContentSHA256 ?? "") : ""))
                .Append("\",\"status\":\"untextured\",\"reason\":\"").Append(Escape(outcome != null ? (outcome.Reason ?? "") : ""))
                .Append("\",\"nativeAlpha\":").Append(fallbackNativeAlpha)
                .Append(",\"nativeDoubleSided\":").Append(nativeDoubleSided ? "true" : "false")
                .Append("}}");
            int fallbackIndex = materialsJson.Count;
            materialsJson.Add(fallback.ToString());
            materialTextureIndices.Add(-1);
            materialCache.Add(index, fallbackIndex);
            return fallbackIndex;
        }

        string AnimationJson(DqixNsbcaAnimation animation, int index)
        {
            List<string> samplers = new List<string>();
            List<string> channelsOut = new List<string>();
            int frames = animation.Frames;
            if (frames <= 0) return null;
            double rate = 30.0;
            for (int t = 0; t < animation.Tracks.Count; t++)
            {
                DqixNsbcaTrack track = animation.Tracks[t];
                int node = track.Target;
                if (node < 0 || node >= model.Nodes.Count) { skippedChannels++; continue; }
                byte[] times = new byte[frames * 4];
                for (int f = 0; f < frames; f++) Array.Copy(BitConverter.GetBytes((float)(f / rate)), 0, times, f * 4, 4);
                int timesAccessor = -1;
                if (track.HasTranslation)
                {
                    byte[] values = new byte[frames * 12];
                    for (int f = 0; f < frames; f++)
                    {
                        Array.Copy(BitConverter.GetBytes((float)track.TranslationX[f]), 0, values, f * 12, 4);
                        Array.Copy(BitConverter.GetBytes((float)track.TranslationY[f]), 0, values, f * 12 + 4, 4);
                        Array.Copy(BitConverter.GetBytes((float)track.TranslationZ[f]), 0, values, f * 12 + 8, 4);
                    }
                    if (timesAccessor < 0) timesAccessor = AddAccessor("SCALAR", frames, 5126, true, "", times, "times");
                    int accessor = AddAccessor("VEC3", frames, 5126, true, "", values, "translations");
                    channelsOut.Add(ChannelJson(samplers, timesAccessor, accessor, node, "translation"));
                    channels++;
                }
                if (track.HasRotation)
                {
                    byte[] values = new byte[frames * 16];
                    bool complete = true;
                    for (int f = 0; f < frames; f++)
                    {
                        float[] rotation = animation.RotationAt(f, t);
                        if (rotation == null || rotation.Length < 9) { complete = false; break; }
                        double[] quaternion = Quaternion(rotation);
                        Array.Copy(BitConverter.GetBytes((float)quaternion[0]), 0, values, f * 16, 4);
                        Array.Copy(BitConverter.GetBytes((float)quaternion[1]), 0, values, f * 16 + 4, 4);
                        Array.Copy(BitConverter.GetBytes((float)quaternion[2]), 0, values, f * 16 + 8, 4);
                        Array.Copy(BitConverter.GetBytes((float)quaternion[3]), 0, values, f * 16 + 12, 4);
                    }
                    if (!complete) { skippedChannels++; }
                    else
                    {
                        if (timesAccessor < 0) timesAccessor = AddAccessor("SCALAR", frames, 5126, true, "", times, "times");
                        int accessor = AddAccessor("VEC4", frames, 5126, true, "", values, "rotations");
                        channelsOut.Add(ChannelJson(samplers, timesAccessor, accessor, node, "rotation"));
                        channels++;
                    }
                }
                if (track.HasScale)
                {
                    byte[] values = new byte[frames * 12];
                    for (int f = 0; f < frames; f++)
                    {
                        Array.Copy(BitConverter.GetBytes((float)track.ScaleX[f]), 0, values, f * 12, 4);
                        Array.Copy(BitConverter.GetBytes((float)track.ScaleY[f]), 0, values, f * 12 + 4, 4);
                        Array.Copy(BitConverter.GetBytes((float)track.ScaleZ[f]), 0, values, f * 12 + 8, 4);
                    }
                    if (timesAccessor < 0) timesAccessor = AddAccessor("SCALAR", frames, 5126, true, "", times, "times");
                    int accessor = AddAccessor("VEC3", frames, 5126, true, "", values, "scales");
                    channelsOut.Add(ChannelJson(samplers, timesAccessor, accessor, node, "scale"));
                    channels++;
                }
            }
            frameTotal += frames;
            if (channelsOut.Count == 0) return null;
            StringBuilder json = new StringBuilder();
            json.Append("{\"name\":\"").Append(Escape(String.IsNullOrEmpty(animation.Name) ? "clip" + index.ToString(Inv) : animation.Name)).Append('"');
            json.Append(",\"samplers\":[").Append(String.Join(",", samplers.ToArray())).Append(']');
            json.Append(",\"channels\":[").Append(String.Join(",", channelsOut.ToArray())).Append("]}");
            return json.ToString();
        }

        static string ChannelJson(List<string> samplers, int times, int values, int node, string path)
        {
            samplers.Add("{\"input\":" + times + ",\"output\":" + values + ",\"interpolation\":\"STEP\"}");
            return "{\"sampler\":" + (samplers.Count - 1).ToString(Inv) + ",\"target\":{\"node\":" + node.ToString(Inv) + ",\"path\":\"" + path + "\"}}";
        }

        int AddAccessor(string type, int count, int componentType, bool normalized, string extra, byte[] data, string name)
        {
            blobs.Add(data);
            int view = bufferViews.Count;
            bufferViews.Add("{\"buffer\":0,\"byteOffset\":" + offset.ToString(Inv) + ",\"byteLength\":" + data.Length.ToString(Inv)
                + ",\"name\":\"" + Escape(name) + "\"}");
            offset += data.Length;
            accessors.Add("{\"bufferView\":" + view.ToString(Inv) + ",\"componentType\":" + componentType.ToString(Inv)
                + ",\"count\":" + count.ToString(Inv) + ",\"type\":\"" + type + "\"" + (normalized ? ",\"normalized\":true" : String.Empty)
                + (String.IsNullOrEmpty(extra) ? String.Empty : "," + extra) + "}");
            return accessors.Count - 1;
        }

        byte[] MatrixBlob(List<double[]> matrices)
        {
            byte[] data = new byte[matrices.Count * 64];
            for (int i = 0; i < matrices.Count; i++)
                for (int c = 0; c < 16; c++) Array.Copy(BitConverter.GetBytes((float)matrices[i][c]), 0, data, i * 64 + c * 4, 4);
            return data;
        }

        public byte[] Buffer()
        {
            byte[] data = new byte[offset];
            int at = 0;
            foreach (byte[] blob in blobs) { Array.Copy(blob, 0, data, at, blob.Length); at += blob.Length; }
            return data;
        }

        public string Json(string binName, int binLength)
        {
            List<string> imageEntries = new List<string>();
            for (int i = 0; i < Images.Count; i++)
                imageEntries.Add("{\"name\":\"" + Escape(Images[i].Name) + "\",\"uri\":\"" + Escape(Images[i].Uri) + "\"}");
            return JsonCore(binName, binLength, bufferViews, imageEntries);
        }

        // One binary glTF 2.0 file: JSON chunk, BIN chunk. The buffer holds every accessor blob and
        // then each PNG at a 4-byte aligned offset; images target those buffer views directly.
        public byte[] Glb()
        {
            byte[] baseBuffer = Buffer();
            using (MemoryStream bin = new MemoryStream())
            {
                bin.Write(baseBuffer, 0, baseBuffer.Length);
                List<string> views = new List<string>(bufferViews);
                List<string> imageEntries = new List<string>();
                for (int i = 0; i < Images.Count; i++)
                {
                    while ((bin.Length & 3) != 0) bin.WriteByte(0);
                    int at = (int)bin.Length;
                    byte[] png = DqixNsbmdExport.PngBytes(Images[i].Rgba, Images[i].Width, Images[i].Height);
                    bin.Write(png, 0, png.Length);
                    views.Add("{\"buffer\":0,\"byteOffset\":" + at.ToString(Inv) + ",\"byteLength\":" + png.Length.ToString(Inv)
                        + ",\"name\":\"image " + i.ToString(Inv) + "\"}");
                    imageEntries.Add("{\"name\":\"" + Escape(Images[i].Name) + "\",\"mimeType\":\"image/png\",\"bufferView\":" + (views.Count - 1).ToString(Inv) + "}");
                }
                byte[] unpadded = bin.ToArray();
                int paddedLength = (unpadded.Length + 3) & ~3;
                byte[] binChunk = new byte[paddedLength];
                Array.Copy(unpadded, 0, binChunk, 0, unpadded.Length);
                string jsonText = JsonCore(null, unpadded.Length, views, imageEntries);
                byte[] jsonBytes = new UTF8Encoding(false).GetBytes(jsonText);
                int jsonPadded = (jsonBytes.Length + 3) & ~3;
                int total = 12 + 8 + jsonPadded + 8 + binChunk.Length;
                byte[] glb = new byte[total];
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)0x46546C67), 0, glb, 0, 4);
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)2), 0, glb, 4, 4);
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)total), 0, glb, 8, 4);
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)jsonPadded), 0, glb, 12, 4);
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)0x4E4F534A), 0, glb, 16, 4);
                Array.Copy(jsonBytes, 0, glb, 20, jsonBytes.Length);
                for (int i = 20 + jsonBytes.Length; i < 20 + jsonPadded; i++) glb[i] = 0x20;
                int binHeader = 20 + jsonPadded;
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)binChunk.Length), 0, glb, binHeader, 4);
                System.Buffer.BlockCopy(BitConverter.GetBytes((uint)0x004E4942), 0, glb, binHeader + 4, 4);
                Array.Copy(binChunk, 0, glb, binHeader + 8, binChunk.Length);
                return glb;
            }
        }

        string JsonCore(string binUri, int binLength, IList<string> views, IList<string> imageEntries)
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"asset\":{\"version\":\"2.0\",\"generator\":\"DQIX asset explorer, native NSBMD/NSBCA reader\"");
            if (meshes.Count == 0) json.Append(",\"extras\":{\"meshless\":true,\"note\":\"This model holds no mesh; the file exports its node tree only.\"}");
            json.Append('}');
            StringBuilder roots = new StringBuilder();
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                if (parent[i] >= 0) continue;
                if (roots.Length > 0) roots.Append(',');
                roots.Append(i.ToString(Inv));
            }
            for (int k = 0; k < meshNodeParent.Count; k++)
            {
                if (meshNodeParent[k] >= 0) continue;
                if (roots.Length > 0) roots.Append(',');
                roots.Append((model.Nodes.Count + k).ToString(Inv));
            }
            if (roots.Length == 0) roots.Append('0');
            json.Append(",\"scene\":0,\"scenes\":[{\"name\":\"").Append(Escape(model.ModelName ?? "scene")).Append("\",\"nodes\":[").Append(roots.ToString()).Append("]}]");
            List<string> allNodes = new List<string>(nodesJson);
            allNodes.AddRange(meshNodesJson);
            json.Append(",\"nodes\":[").Append(String.Join(",", allNodes.ToArray())).Append(']');
            json.Append(",\"meshes\":[").Append(String.Join(",", meshes.ToArray())).Append(']');
            json.Append(",\"skins\":[").Append(String.Join(",", skinsJson.ToArray())).Append(']');
            if (animationsJson.Count > 0) json.Append(",\"animations\":[").Append(String.Join(",", animationsJson.ToArray())).Append(']');
            json.Append(",\"materials\":[");
            json.Append(materialsJson.Count > 0
                ? String.Join(",", materialsJson.ToArray())
                : "{\"name\":\"DQIX model\",\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"roughnessFactor\":1}}");
            json.Append(']');
            if (Images.Count > 0)
            {
                json.Append(",\"textures\":[").Append(String.Join(",", texturesJson.ToArray())).Append(']');
                json.Append(",\"samplers\":[{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":10497,\"wrapT\":10497}]");
                json.Append(",\"images\":[").Append(String.Join(",", new List<string>(imageEntries).ToArray())).Append(']');
            }
            json.Append(",\"buffers\":[{");
            if (!String.IsNullOrEmpty(binUri)) json.Append("\"uri\":\"").Append(Escape(binUri)).Append("\",");
            json.Append("\"byteLength\":").Append(binLength.ToString(Inv)).Append("}]");
            json.Append(",\"bufferViews\":[").Append(String.Join(",", new List<string>(views).ToArray())).Append(']');
            json.Append(",\"accessors\":[").Append(String.Join(",", accessors.ToArray())).Append("]}");
            return json.ToString();
        }

        static string Join(int start, int count)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < count; i++) { if (i > 0) text.Append(","); text.Append((start + i).ToString(Inv)); }
            return text.ToString();
        }
        static string F(float value) { return ((double)value).ToString("R", Inv); }
        static string D(double value) { return value.ToString("R", Inv); }
        static double Channel(uint value, int shift) { return ((value >> shift) & 31) / 31.0; }
        static string Escape(string value)
        {
            if (value == null) return String.Empty;
            StringBuilder text = new StringBuilder();
            foreach (char c in value)
            {
                if (c == '\\') text.Append("\\\\");
                else if (c == '"') text.Append("\\\"");
                else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4"));
                else text.Append(c);
            }
            return text.ToString();
        }
    }
}

// The one place a model's BTP0 pattern clip is attached to a mesh. Both the preview panel and any headless
// capture call this: the caller supplies a resolver for what only it can do (the panel decodes each frame
// texture from the native archive and hashes it; a headless run maps names to extracted PNGs), and this
// method builds the clip, its tracks and its keys.
public static class DqixModelPatternAttach
{
    public static DqixModelPatternKey Key(int frame, string texture, string palette, string path, string sha256, IList<System.Windows.Point> uv)
    {
        var key = new DqixModelPatternKey { Frame = frame, Texture = texture, Palette = palette };
        if (path != null) key.Path = path;
        if (sha256 != null) key.TextureSHA256 = sha256;
        if (uv != null && uv.Count > 0) { key.UV.Clear(); foreach (var p in uv) key.UV.Add(p); }
        return key;
    }

    // resolve receives the track and one key and returns the key to store. It may return null to keep a key
    // with no frame texture, which falls back to the base texture.
    public static int Attach(DqixModelMesh mesh, IList<DqixAreaScenes.Pattern> patterns, Func<DqixAreaScenes.PatternTrack, DqixAreaScenes.PatternKey, DqixModelPatternKey> resolve)
    {
        if (mesh == null || patterns == null) return 0;
        int tracks = 0;
        foreach (DqixAreaScenes.Pattern pat in patterns)
        {
            var clip = new DqixModelPatternClip { Name = pat.Name, Frames = pat.Frames };
            foreach (DqixAreaScenes.PatternTrack pt in pat.Tracks)
            {
                var track = new DqixModelPatternTrack { Material = pt.Material };
                foreach (DqixAreaScenes.PatternKey k in pt.Keys)
                {
                    DqixModelPatternKey key = resolve == null ? Key(k.Frame, k.Texture, k.Palette, null, null, null) : resolve(pt, k);
                    if (key != null) track.Keys.Add(key);
                }
                clip.Tracks.Add(track); tracks++;
            }
            mesh.PatternClips.Add(clip);
        }
        return tracks;
    }
}
