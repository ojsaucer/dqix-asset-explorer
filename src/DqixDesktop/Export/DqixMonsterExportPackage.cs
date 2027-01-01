using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Dqix.Export;

/// <summary>Transactional, collision-safe writer for a monster's converted files and verified stored resources.</summary>
public static class DqixMonsterExportPackage
{
    public sealed class StoredResource
    {
        public string ResourceId = "", Role = "", RelativePath = "", Confidence = "";
        public byte[] Bytes = Array.Empty<byte>();
    }
    public sealed class Artifact
    {
        public string Path = "", Role = "";
        public byte[] Bytes = Array.Empty<byte>();
        public readonly List<string> SourceResourceIds = new();
    }
    public sealed class Relationship
    {
        public string Type = "", SourceResourceId = "", TargetResourceId = "", Confidence = "", Evidence = "";
    }
    public sealed class Request
    {
        public string EntityId = "", DisplayName = "", AppVersion = "", CheckpointIdentity = "";
        public readonly List<StoredResource> Resources = new();
        public readonly List<Artifact> Artifacts = new();
        public readonly List<Relationship> Relationships = new();
    }
    public sealed class Result
    {
        public string Directory = "", ManifestPath = "";
        public int ResourceFiles, ArtifactFiles;
        public long Bytes;
    }
    public sealed class BatchEntry
    {
        public string EntityId = "", DisplayName = "", RefusalReason = "";
        public Request Package;
    }
    public delegate Task<Request> BatchRequestFactory(BatchEntry entry, CancellationToken cancellationToken);
    public sealed class BatchResult
    {
        public string Directory = "", IndexPath = "";
        public int Exported, Skipped;
    }

    public static Result Export(Request request, string destination, CancellationToken cancellationToken,
        IProgress<string> progress = null)
    {
        Validate(request);
        if (String.IsNullOrWhiteSpace(destination)) throw new ArgumentException("Choose a destination folder.", "destination");
        string final = Path.GetFullPath(destination);
        if (Directory.Exists(final) || File.Exists(final)) throw new IOException("The destination already exists; choose a new folder.");
        string parent = Path.GetDirectoryName(final);
        if (String.IsNullOrEmpty(parent)) throw new IOException("The destination must have a parent folder.");
        Directory.CreateDirectory(parent);
        string stage = final + ".partial-" + Guid.NewGuid().ToString("N");
        long total = 0;
        var outputPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Directory.CreateDirectory(stage);
            var resourceRows = new List<object>();
            foreach (StoredResource resource in request.Resources.OrderBy(r => r.ResourceId, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string leaf = SafeLeaf(Path.GetFileName(resource.RelativePath));
                if (leaf.Length == 0) leaf = SafeLeaf(resource.Role) + ".bin";
                string name = Path.GetFileNameWithoutExtension(leaf) + "-" + HashText(resource.ResourceId).Substring(0, 10) + Path.GetExtension(leaf);
                string packagePath = "originals/" + SafeLeaf(resource.Role) + "/" + name;
                if (!outputPaths.Add(packagePath)) throw new InvalidDataException("Two resources resolved to the same package path: " + packagePath);
                WriteBytes(stage, packagePath, resource.Bytes);
                string hash = Hash(resource.Bytes);
                total += resource.Bytes.Length;
                resourceRows.Add(new { resourceId = resource.ResourceId, role = resource.Role, originalMemberPath = resource.RelativePath,
                    confidence = resource.Confidence, storedBytes = resource.Bytes.Length, sha256 = hash, storedFile = packagePath });
                progress?.Report("Copied original " + resource.ResourceId);
            }
            var artifactRows = new List<object>();
            foreach (Artifact artifact in request.Artifacts.OrderBy(a => a.Path, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string packagePath = SafeRelative(artifact.Path);
                if (!outputPaths.Add(packagePath)) throw new InvalidDataException("Two artifacts resolved to the same package path: " + packagePath);
                WriteBytes(stage, packagePath, artifact.Bytes);
                total += artifact.Bytes.Length;
                artifactRows.Add(new { role = artifact.Role, file = packagePath, bytes = artifact.Bytes.Length,
                    sha256 = Hash(artifact.Bytes), sourceResourceIds = artifact.SourceResourceIds });
                progress?.Report("Wrote " + artifact.Role);
            }
            var relationshipRows = request.Relationships
                .Where(r => String.Equals(r.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.SourceResourceId, StringComparer.Ordinal).ThenBy(r => r.TargetResourceId, StringComparer.Ordinal)
                .Select(r => new { type = r.Type, sourceResourceId = r.SourceResourceId, targetResourceId = r.TargetResourceId, confidence = r.Confidence, evidence = r.Evidence }).ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            string manifest = JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                status = "complete",
                entityId = request.EntityId,
                displayName = request.DisplayName,
                appVersion = request.AppVersion,
                sourceCheckpoint = request.CheckpointIdentity,
                layout = new { originals = "originals/<role>/<name>-<resource-id-hash>.<ext>", artifacts = "stable role-based paths", manifest = "manifest.json" },
                resources = resourceRows,
                artifacts = artifactRows,
                unverifiedRelationshipsOmitted = request.Relationships.Count(r => !String.Equals(r.Confidence, "verified", StringComparison.OrdinalIgnoreCase)),
                relationships = relationshipRows
            }, new JsonSerializerOptions { WriteIndented = true });
            string manifestPath = Path.Combine(stage, "manifest.json");
            File.WriteAllText(manifestPath, manifest, new UTF8Encoding(false));
            if (new FileInfo(manifestPath).Length == 0) throw new IOException("Manifest write produced an empty file.");
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stage, final);
            progress?.Report("Package complete");
            return new Result { Directory = final, ManifestPath = Path.Combine(final, "manifest.json"), ResourceFiles = resourceRows.Count,
                ArtifactFiles = artifactRows.Count, Bytes = total };
        }
        catch
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            throw;
        }
    }

    /// <summary>Writes an all-or-nothing batch directory using Export for every successful asset.</summary>
    public static BatchResult ExportBatch(IEnumerable<BatchEntry> entries, string destination, CancellationToken cancellationToken,
        IProgress<string> progress = null)
    {
        if (entries == null) throw new ArgumentNullException("entries");
        List<BatchEntry> selected = entries.ToList();
        if (selected.Count == 0) throw new InvalidDataException("Select at least one monster.");
        if (String.IsNullOrWhiteSpace(destination)) throw new ArgumentException("Choose a batch destination folder.", "destination");
        string final = Path.GetFullPath(destination);
        if (Directory.Exists(final) || File.Exists(final)) throw new IOException("The batch destination already exists; choose a new folder.");
        string parent = Path.GetDirectoryName(final);
        if (String.IsNullOrEmpty(parent)) throw new IOException("The batch destination must have a parent folder.");
        Directory.CreateDirectory(parent);
        string stage = final + ".partial-" + Guid.NewGuid().ToString("N");
        var packages = new List<object>();
        var skipped = new List<object>();
        try
        {
            Directory.CreateDirectory(stage);
            for (int i = 0; i < selected.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BatchEntry entry = selected[i];
                string folder = SafeLeaf(Path.GetFileNameWithoutExtension(entry.DisplayName)) + "-" + HashText(entry.EntityId).Substring(0, 10);
                progress?.Report("Preparing " + entry.DisplayName + " (" + (i + 1).ToString(CultureInfo.InvariantCulture) + "/" + selected.Count.ToString(CultureInfo.InvariantCulture) + ")");
                if (!String.IsNullOrWhiteSpace(entry.RefusalReason) || entry.Package == null)
                {
                    string reason = String.IsNullOrWhiteSpace(entry.RefusalReason) ? "No package request was prepared." : entry.RefusalReason;
                    skipped.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName, reason = reason });
                    continue;
                }
                try
                {
                    Result package = Export(entry.Package, Path.Combine(stage, folder), cancellationToken, progress);
                    packages.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName,
                        directory = folder, manifest = folder + "/manifest.json", resourceFiles = package.ResourceFiles,
                        artifactFiles = package.ArtifactFiles, bytes = package.Bytes });
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) when (error is InvalidDataException || error is FileNotFoundException || error is ArgumentException || error is NotSupportedException)
                {
                    skipped.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName, reason = error.GetBaseException().Message });
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            string indexText = JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                status = "complete",
                packageCount = packages.Count,
                skippedCount = skipped.Count,
                packages = packages,
                skipped = skipped
            }, new JsonSerializerOptions { WriteIndented = true });
            string indexPath = Path.Combine(stage, "index.json");
            File.WriteAllText(indexPath, indexText, new UTF8Encoding(false));
            if (new FileInfo(indexPath).Length == 0) throw new IOException("Batch index write produced an empty file.");
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stage, final);
            progress?.Report("Batch complete");
            return new BatchResult { Directory = final, IndexPath = Path.Combine(final, "index.json"), Exported = packages.Count, Skipped = skipped.Count };
        }
        catch
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            throw;
        }
    }

    /// <summary>Builds one model at a time, writes each package off-thread, then atomically publishes the batch index.</summary>
    public static async Task<BatchResult> ExportBatchAsync(IEnumerable<BatchEntry> entries, string destination,
        BatchRequestFactory requestFactory, CancellationToken cancellationToken, IProgress<string> progress = null)
    {
        if (entries == null) throw new ArgumentNullException("entries");
        if (requestFactory == null) throw new ArgumentNullException("requestFactory");
        List<BatchEntry> selected = entries.ToList();
        if (selected.Count == 0) throw new InvalidDataException("Select at least one monster.");
        if (String.IsNullOrWhiteSpace(destination)) throw new ArgumentException("Choose a batch destination folder.", "destination");
        string final = Path.GetFullPath(destination);
        if (Directory.Exists(final) || File.Exists(final)) throw new IOException("The batch destination already exists; choose a new folder.");
        string parent = Path.GetDirectoryName(final);
        if (String.IsNullOrEmpty(parent)) throw new IOException("The batch destination must have a parent folder.");
        Directory.CreateDirectory(parent);
        string stage = final + ".partial-" + Guid.NewGuid().ToString("N");
        var packages = new List<object>();
        var skipped = new List<object>();
        try
        {
            Directory.CreateDirectory(stage);
            for (int i = 0; i < selected.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BatchEntry entry = selected[i];
                string folder = SafeLeaf(Path.GetFileNameWithoutExtension(entry.DisplayName)) + "-" + HashText(entry.EntityId).Substring(0, 10);
                progress?.Report("Loading " + entry.DisplayName + " (" + (i + 1).ToString(CultureInfo.InvariantCulture) + "/" + selected.Count.ToString(CultureInfo.InvariantCulture) + ")");
                Request request;
                try { request = await requestFactory(entry, cancellationToken); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) when (error is InvalidDataException || error is FileNotFoundException || error is ArgumentException || error is NotSupportedException)
                {
                    skipped.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName, reason = error.GetBaseException().Message });
                    continue;
                }
                try
                {
                    Result package = await Task.Run(() => Export(request, Path.Combine(stage, folder), cancellationToken, progress), cancellationToken);
                    packages.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName,
                        directory = folder, manifest = folder + "/manifest.json", resourceFiles = package.ResourceFiles,
                        artifactFiles = package.ArtifactFiles, bytes = package.Bytes });
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) when (error is InvalidDataException || error is FileNotFoundException || error is ArgumentException || error is NotSupportedException)
                {
                    skipped.Add(new { entityId = entry.EntityId, displayName = entry.DisplayName, reason = error.GetBaseException().Message });
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            string indexText = JsonSerializer.Serialize(new { schemaVersion = 1, status = "complete", packageCount = packages.Count,
                skippedCount = skipped.Count, packages = packages, skipped = skipped }, new JsonSerializerOptions { WriteIndented = true });
            string indexPath = Path.Combine(stage, "index.json");
            File.WriteAllText(indexPath, indexText, new UTF8Encoding(false));
            if (new FileInfo(indexPath).Length == 0) throw new IOException("Batch index write produced an empty file.");
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(stage, final);
            progress?.Report("Batch complete");
            return new BatchResult { Directory = final, IndexPath = Path.Combine(final, "index.json"), Exported = packages.Count, Skipped = skipped.Count };
        }
        catch
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            throw;
        }
    }

    static void Validate(Request request)
    {
        if (request == null) throw new ArgumentNullException("request");
        if (String.IsNullOrWhiteSpace(request.EntityId)) throw new InvalidDataException("Monster identity is missing.");
        if (String.IsNullOrWhiteSpace(request.CheckpointIdentity)) throw new InvalidDataException("Source checkpoint identity is missing.");
        if (request.Resources.Count == 0) throw new InvalidDataException("No verified stored resources were supplied; refusing an incomplete package.");
        foreach (StoredResource resource in request.Resources)
        {
            if (String.IsNullOrWhiteSpace(resource.ResourceId) || String.IsNullOrWhiteSpace(resource.RelativePath))
                throw new InvalidDataException("A stored resource is missing its original ID or member path.");
            if (!String.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Resource " + resource.ResourceId + " is not verified.");
            if (resource.Bytes == null || resource.Bytes.Length == 0)
                throw new InvalidDataException("Resource " + resource.ResourceId + " has no stored bytes; refusing a partial package.");
        }
        foreach (Artifact artifact in request.Artifacts)
        {
            if (String.IsNullOrWhiteSpace(artifact.Role) || artifact.Bytes == null || artifact.Bytes.Length == 0)
                throw new InvalidDataException("A required converted artifact is missing or empty.");
            if (artifact.SourceResourceIds.Count == 0 || artifact.SourceResourceIds.Any(String.IsNullOrWhiteSpace))
                throw new InvalidDataException("Artifact " + artifact.Role + " has no original resource identity mapping.");
            SafeRelative(artifact.Path);
        }
        if (!request.Artifacts.Any(a => String.Equals(a.Role, "model", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The converted model is missing.");
        if (!request.Artifacts.Any(a => String.Equals(a.Role, "skeleton", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The skeleton export is missing.");
        if (!request.Artifacts.Any(a => String.Equals(a.Role, "statistics", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The statistics export is missing.");
    }

    static void WriteBytes(string root, string relative, byte[] bytes)
    {
        string safe = SafeRelative(relative);
        string full = Path.GetFullPath(Path.Combine(root, safe.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Package path escapes the staging folder.");
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllBytes(full, bytes);
        if (new FileInfo(full).Length == 0) throw new IOException("Refusing to keep a zero-byte package file: " + safe);
    }
    static string SafeRelative(string path)
    {
        string value = (path ?? "").Replace('\\', '/').Trim('/');
        if (value.Length == 0 || value.Split('/').Any(part => part == ".." || part == "." || part.Length == 0))
            throw new InvalidDataException("Package paths must be non-empty relative paths.");
        return String.Join("/", value.Split('/').Select(SafeLeaf));
    }
    static string SafeLeaf(string value)
    {
        if (String.IsNullOrWhiteSpace(value)) return "resource";
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c).ToArray()).Trim('.');
    }
    static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    static string HashText(string text) { return Hash(Encoding.UTF8.GetBytes(text ?? "")); }
}
