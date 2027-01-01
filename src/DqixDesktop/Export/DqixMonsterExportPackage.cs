using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
            var resourceCounts = request.Resources.GroupBy(r => (r.ResourceId, r.Role)).ToDictionary(g => g.Key, g => g.Count());
            var orderedResources = request.Resources.Select((resource, index) => new { Resource = resource, Index = index })
                .OrderBy(x => x.Resource.ResourceId, StringComparer.Ordinal)
                .ThenBy(x => x.Resource.Role, StringComparer.Ordinal)
                .ThenBy(x => x.Resource.RelativePath, StringComparer.Ordinal)
                .ThenBy(x => Hash(x.Resource.Bytes), StringComparer.Ordinal)
                .ThenBy(x => x.Index)
                .Select(x => x.Resource).ToList();
            var resourceOrdinals = new Dictionary<(string ResourceId, string Role), int>();
            int resourceIndex = 0;
            foreach (StoredResource resource in orderedResources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                resourceIndex++;
                var key = (resource.ResourceId, resource.Role);
                int memberOrdinal = resourceOrdinals.TryGetValue(key, out var used) ? used + 1 : 1;
                resourceOrdinals[key] = memberOrdinal;
                string suffix = resourceCounts[key] > 1 ? "-" + memberOrdinal.ToString(CultureInfo.InvariantCulture) : "";
                string leaf = SafeLeaf(Path.GetFileName(resource.RelativePath));
                if (leaf.Length == 0) leaf = SafeLeaf(resource.Role) + ".bin";
                string name = Path.GetFileNameWithoutExtension(leaf) + "-" + HashText(resource.ResourceId).Substring(0, 10) + suffix + Path.GetExtension(leaf);
                string packagePath = "originals/" + SafeLeaf(resource.Role) + "/" + name;
                if (!outputPaths.Add(packagePath)) throw new InvalidDataException("Two resources resolved to the same package path: " + packagePath);
                WriteBytes(stage, packagePath, resource.Bytes);
                string hash = Hash(resource.Bytes);
                total += resource.Bytes.Length;
                resourceRows.Add(new { resourceId = resource.ResourceId, resourceIndex, memberOrdinal, role = resource.Role,
                    originalMemberPath = resource.RelativePath, confidence = resource.Confidence, storedBytes = resource.Bytes.Length,
                    sha256 = hash, storedFile = packagePath });
                progress?.Report("Copied original " + resource.ResourceId);
            }
            var artifactRows = new List<object>();
            var artifactEntries = request.Artifacts.OrderBy(a => a.Path, StringComparer.Ordinal)
                .Select(artifact => new { Artifact = artifact, PackagePath = SafeRelative(artifact.Path) }).ToList();
            var bufferPaths = artifactEntries.Where(entry => String.Equals(entry.Artifact.Role, "model-buffer", StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.PackagePath).ToList();
            var texturePaths = artifactEntries.Where(entry => String.Equals(entry.Artifact.Role, "texture", StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.PackagePath).ToList();
            foreach (var entry in artifactEntries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Artifact artifact = entry.Artifact;
                string packagePath = entry.PackagePath;
                if (!outputPaths.Add(packagePath)) throw new InvalidDataException("Two artifacts resolved to the same package path: " + packagePath);
                byte[] bytes = artifact.Bytes;
                if (String.Equals(artifact.Role, "model", StringComparison.OrdinalIgnoreCase) && packagePath.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
                    bytes = RewriteGltfUris(bytes, packagePath, bufferPaths, texturePaths);
                WriteBytes(stage, packagePath, bytes);
                total += bytes.Length;
                artifactRows.Add(new { role = artifact.Role, file = packagePath, bytes = bytes.Length,
                    sha256 = Hash(bytes), sourceResourceIds = artifact.SourceResourceIds });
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
                layout = new { originals = "originals/<role>/<name>-<resource-id-hash>[-<member-ordinal>].<ext>", artifacts = "stable role-based paths", manifest = "manifest.json" },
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

    static byte[] RewriteGltfUris(byte[] gltfBytes, string packageGltfPath, List<string> bufferPaths, List<string> texturePaths)
    {
        JsonNode node;
        try { node = JsonNode.Parse(gltfBytes); }
        catch (JsonException error) { throw new InvalidDataException("The glTF artifact is not valid JSON: " + error.Message); }
        if (node is not JsonObject root) throw new InvalidDataException("The glTF artifact root must be a JSON object.");
        if (root["buffers"] is JsonArray buffers)
        {
            var externalBuffers = buffers.OfType<JsonObject>()
                .Where(buffer => buffer["uri"] is JsonValue uriValue && uriValue.TryGetValue<string>(out var uri) && !String.IsNullOrWhiteSpace(uri) && !uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (externalBuffers.Count > 0)
            {
                if (bufferPaths.Count == 1)
                    foreach (var buffer in externalBuffers) buffer["uri"] = PackageRelativeUri(packageGltfPath, bufferPaths[0]);
                else if (bufferPaths.Count == buffers.Count)
                {
                    for (int i = 0; i < buffers.Count; i++)
                    {
                        if (buffers[i] is not JsonObject buffer || buffer["uri"] is not JsonValue uriValue || !uriValue.TryGetValue<string>(out var uri) || String.IsNullOrWhiteSpace(uri)) continue;
                        buffer["uri"] = PackageRelativeUri(packageGltfPath, bufferPaths[i]);
                    }
                }
                else
                    throw new InvalidDataException("The glTF names " + externalBuffers.Count + " external buffer(s), but the package has " + bufferPaths.Count + " model-buffer artifact(s).");
            }
        }
        if (root["images"] is JsonArray images)
        {
            foreach (var imageNode in images)
            {
                if (imageNode is not JsonObject image) continue;
                if (image["uri"] is not JsonValue uriValue || !uriValue.TryGetValue<string>(out var uri) || String.IsNullOrWhiteSpace(uri)) continue;
                if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                string cleanUri = uri.Replace('\\', '/');
                string originalName = cleanUri.Substring(cleanUri.LastIndexOf('/') + 1);
                string originalStem = Path.GetFileNameWithoutExtension(originalName);
                string originalExtension = Path.GetExtension(originalName);
                var matches = texturePaths.Where(path => MatchesPackagedTexture(path, originalStem, originalExtension)).ToArray();
                if (matches.Length != 1)
                    throw new InvalidDataException("The glTF image URI \"" + uri + "\" resolved " + matches.Length + " packaged texture artifact(s).");
                image["uri"] = PackageRelativeUri(packageGltfPath, matches[0]);
            }
        }
        return Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    static bool MatchesPackagedTexture(string packagePath, string originalStem, string originalExtension)
    {
        string fileName = packagePath.Substring(packagePath.LastIndexOf('/') + 1);
        if (!fileName.EndsWith(originalExtension, StringComparison.OrdinalIgnoreCase)) return false;
        string stem = fileName.Substring(0, fileName.Length - originalExtension.Length);
        string prefix = originalStem + "-";
        if (!stem.StartsWith(prefix, StringComparison.Ordinal)) return false;
        string hash = stem.Substring(prefix.Length);
        return hash.Length == 10 && hash.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
    }

    static string PackageRelativeUri(string packageGltfPath, string packageTargetPath)
    {
        string[] fromParts = packageGltfPath.Split('/');
        string[] fromDirectory = fromParts.Take(fromParts.Length - 1).ToArray();
        string[] targetParts = packageTargetPath.Split('/');
        int common = 0;
        while (common < fromDirectory.Length && common < targetParts.Length - 1
            && String.Equals(fromDirectory[common], targetParts[common], StringComparison.OrdinalIgnoreCase))
            common++;
        var relative = new List<string>();
        for (int i = common; i < fromDirectory.Length; i++) relative.Add("..");
        for (int i = common; i < targetParts.Length; i++) relative.Add(targetParts[i]);
        return String.Join("/", relative);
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
