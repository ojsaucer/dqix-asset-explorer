using System.Security.Cryptography;
using System.Text.Json;
using Dqix.Export;

string output = args.Length > 0 ? Path.GetFullPath(args[0]) : throw new ArgumentException("Pass evidence directory.");
if (Directory.Exists(output)) Directory.Delete(output, true);
Directory.CreateDirectory(output);
var request = new DqixMonsterExportPackage.Request
{
    EntityId = "monster:test-synthetic",
    DisplayName = "Synthetic monster",
    AppVersion = "0.8.0",
    CheckpointIdentity = "checkpoint/viewer-checkpoint.json#sha256=verified-fixture"
};
request.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:model:synthetic",
    Role = "model",
    RelativePath = "synthetic.nsbmd",
    Confidence = "verified",
    Bytes = new byte[] { 0x42, 0x4D, 0x44, 0x30, 0x11, 0x22 }
});
request.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:animation:stand",
    Role = "skeletal-animation",
    RelativePath = "stand.nsbca",
    Confidence = "verified",
    Bytes = new byte[] { 0x42, 0x43, 0x41, 0x30, 0x33 }
});
request.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:texture:first",
    Role = "texture",
    RelativePath = "tex/Shared.bin",
    Confidence = "verified",
    Bytes = new byte[] { 1, 2, 3, 4 }
});
request.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:texture:second",
    Role = "texture",
    RelativePath = "other/Shared.bin",
    Confidence = "verified",
    Bytes = new byte[] { 5, 6, 7, 8 }
});
request.Relationships.Add(new DqixMonsterExportPackage.Relationship
{
    Type = "monster-has-animation", SourceResourceId = "resource:model:synthetic", TargetResourceId = "resource:animation:stand",
    Confidence = "verified", Evidence = "synthetic verified fixture"
});
request.Relationships.Add(new DqixMonsterExportPackage.Relationship
{
    Type = "unproven-link-must-not-ship", SourceResourceId = "resource:model:synthetic", TargetResourceId = "guess",
    Confidence = "inferred", Evidence = "not verified"
});

// Minimal valid GLB: JSON chunk plus empty BIN chunk. The package test verifies its framing and JSON scene object.
byte[] glb = MakeGlb("{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[]}],\"nodes\":[]}");
request.Artifacts.Add(Artifact("model", "model/monster.glb", glb));
request.Artifacts.Add(Artifact("texture", "textures/shared-a.png", new byte[] { 0x89, 0x50, 0x4e, 0x47, 1 }));
request.Artifacts.Add(Artifact("skeleton", "model/skeleton.json", System.Text.Encoding.UTF8.GetBytes("{\"joints\":[]}")));
request.Artifacts.Add(Artifact("statistics", "statistics/monster.json", System.Text.Encoding.UTF8.GetBytes("{\"level\":15}")));
request.Artifacts.Add(Artifact("uv-layout", "uv/texture-a.png", new byte[] { 0x89, 0x50, 0x4e, 0x47, 2 }));
request.Artifacts.Add(Artifact("uv-data", "uv/triangles.csv", System.Text.Encoding.UTF8.GetBytes("modelId,textureIdentity,minU,maxU,minV,maxV\r\n")));
request.Artifacts.Add(Artifact("palette-swatches", "palettes/shared.png", new byte[] { 0x89, 0x50, 0x4e, 0x47, 3 }));
request.Artifacts.Add(Artifact("palette-data", "palettes/shared.txt", System.Text.Encoding.UTF8.GetBytes("palette\tshared\r\nentry\trgb555\r\n0\t0x001F\r\n")));
var result = DqixMonsterExportPackage.Export(request, Path.Combine(output, "synthetic-monster"), CancellationToken.None);

using var manifest = JsonDocument.Parse(File.ReadAllBytes(result.ManifestPath));
var root = manifest.RootElement;
Assert(root.GetProperty("status").GetString() == "complete", "complete manifest");
Assert(root.GetProperty("appVersion").GetString() == "0.8.0", "application version");
Assert(root.GetProperty("sourceCheckpoint").GetString()!.Contains("viewer-checkpoint.json"), "checkpoint identity");
Assert(root.GetProperty("relationships").GetArrayLength() == 1, "only verified relationships included");
Assert(root.GetProperty("unverifiedRelationshipsOmitted").GetInt32() == 1, "omitted unverified relationships are counted");
foreach (var resource in root.GetProperty("resources").EnumerateArray())
{
    var path = Path.Combine(result.Directory, resource.GetProperty("storedFile").GetString()!.Replace('/', Path.DirectorySeparatorChar));
    Assert(new FileInfo(path).Length > 0, "stored original exists and is non-empty: " + resource.GetProperty("resourceId").GetString());
    Assert(Hash(File.ReadAllBytes(path)) == resource.GetProperty("sha256").GetString(), "stored original hash maps to resource ID");
    Assert(!string.IsNullOrWhiteSpace(resource.GetProperty("originalMemberPath").GetString()), "original member path retained");
}
var storedPaths = root.GetProperty("resources").EnumerateArray().Select(row => row.GetProperty("storedFile").GetString()).ToArray();
Assert(storedPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == storedPaths.Length, "same-stem originals have collision-safe names");
foreach (var role in new[] { "uv-layout", "uv-data", "palette-swatches", "palette-data" })
    Assert(root.GetProperty("artifacts").EnumerateArray().Any(item => item.GetProperty("role").GetString() == role), role + " is written and mapped in manifest");
foreach (var artifact in root.GetProperty("artifacts").EnumerateArray())
{
    var path = Path.Combine(result.Directory, artifact.GetProperty("file").GetString()!.Replace('/', Path.DirectorySeparatorChar));
    Assert(new FileInfo(path).Length > 0, "artifact exists and is non-empty: " + artifact.GetProperty("role").GetString());
    Assert(artifact.GetProperty("sourceResourceIds").GetArrayLength() > 0, "artifact maps to original resource identity");
}
var glbPath = Path.Combine(result.Directory, "model", "monster.glb");
var glbBytes = File.ReadAllBytes(glbPath);
Assert(glbBytes.Length >= 20 && System.Text.Encoding.ASCII.GetString(glbBytes, 0, 4) == "glTF", "GLB magic");
Assert(BitConverter.ToUInt32(glbBytes, 8) == glbBytes.Length, "GLB total length");
Assert(System.Text.Encoding.UTF8.GetString(glbBytes, 20, checked((int)BitConverter.ToUInt32(glbBytes, 12))).Contains("\"version\":\"2.0\""), "GLB JSON chunk is glTF 2.0");

// Defect 1: repeated resourceId + role must keep every resource with deterministic ordinal paths.
var duplicateRequest = new DqixMonsterExportPackage.Request
{
    EntityId = "monster:duplicate-role", DisplayName = "Duplicate role", AppVersion = "0.8.0", CheckpointIdentity = "fixture"
};
duplicateRequest.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:model:synthetic", Role = "model", RelativePath = "body.nsbmd", Confidence = "verified",
    Bytes = new byte[] { 0x42, 0x4D, 0x44, 0x30, 0x01 }
});
foreach (var bytes in new[] { new byte[] { 1, 2, 3 }, new byte[] { 4, 5, 6 }, new byte[] { 7, 8, 9 } })
duplicateRequest.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "fat:6451!13!1!1", Role = "embedded-texture",
    RelativePath = "UNPACKED/data/data/pack_lv5/enemy.gp2!b104a.mon!b104a.cchr!b104a.nsbmd", Confidence = "verified", Bytes = bytes
});
var duplicateGlb = MakeGlb("{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[]}],\"nodes\":[]}");
duplicateRequest.Artifacts.Add(Artifact("model", "model/monster.glb", duplicateGlb));
duplicateRequest.Artifacts.Add(Artifact("skeleton", "model/skeleton.json", System.Text.Encoding.UTF8.GetBytes("{\"joints\":[]}")));
duplicateRequest.Artifacts.Add(Artifact("statistics", "statistics/monster.json", System.Text.Encoding.UTF8.GetBytes("{\"level\":15}")));
var duplicateA = DqixMonsterExportPackage.Export(duplicateRequest, Path.Combine(output, "duplicate-role-a"), CancellationToken.None);
var duplicateB = DqixMonsterExportPackage.Export(duplicateRequest, Path.Combine(output, "duplicate-role-b"), CancellationToken.None);
string[] DuplicateStoredFiles(string manifestPath)
{
    using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
    return manifest.RootElement.GetProperty("resources").EnumerateArray()
        .Select(row => row.GetProperty("storedFile").GetString()!).OrderBy(path => path, StringComparer.Ordinal).ToArray();
}
using (var duplicateManifest = JsonDocument.Parse(File.ReadAllBytes(duplicateA.ManifestPath)))
{
    var duplicateRows = duplicateManifest.RootElement.GetProperty("resources").EnumerateArray().ToArray();
    var embeddedRows = duplicateRows.Where(row => row.GetProperty("role").GetString() == "embedded-texture").ToArray();
    Assert(embeddedRows.Length == 3, "all repeated same-id same-role resources are kept");
    var expectedNames = new[]
    {
        "originals/embedded-texture/enemy.gp2!b104a.mon!b104a.cchr!b104a-3181ae4167-1.nsbmd",
        "originals/embedded-texture/enemy.gp2!b104a.mon!b104a.cchr!b104a-3181ae4167-2.nsbmd",
        "originals/embedded-texture/enemy.gp2!b104a.mon!b104a.cchr!b104a-3181ae4167-3.nsbmd"
    };
    Assert(embeddedRows.Select(row => row.GetProperty("storedFile").GetString()).OrderBy(path => path, StringComparer.Ordinal).SequenceEqual(expectedNames),
        "same-id same-role resources receive deterministic ordinal package paths");
    Assert(embeddedRows.All(row => row.TryGetProperty("memberOrdinal", out _) && row.TryGetProperty("resourceIndex", out _)),
        "manifest rows carry a resource index and member ordinal");
    Assert(embeddedRows.Select(row => row.GetProperty("memberOrdinal").GetInt32()).OrderBy(value => value).SequenceEqual(new[] { 1, 2, 3 }),
        "repeated resources have distinct member ordinals");
    foreach (var row in embeddedRows)
    {
        var path = Path.Combine(duplicateA.Directory, row.GetProperty("storedFile").GetString()!.Replace('/', Path.DirectorySeparatorChar));
        Assert(File.Exists(path) && new FileInfo(path).Length > 0, "repeated resource file exists: " + row.GetProperty("storedFile").GetString());
        Assert(Hash(File.ReadAllBytes(path)) == row.GetProperty("sha256").GetString(), "repeated resource hash matches manifest: " + row.GetProperty("storedFile").GetString());
    }
    Assert(embeddedRows.Select(row => row.GetProperty("sha256").GetString()).Distinct().Count() == 3, "all repeated resource byte streams are kept");
}
Assert(DuplicateStoredFiles(duplicateA.ManifestPath).SequenceEqual(DuplicateStoredFiles(duplicateB.ManifestPath)),
    "same duplicate input produces the same package names on a second run");

// Defect 2: packaged glTF must rewrite every buffer and image URI to files present in the package.
byte[] pngA = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
byte[] pngB = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 4, 5, 6 };
string textureA = "textures/b010a_02-" + Hash(pngA).Substring(0, 10) + ".png";
string textureB = "textures/b010a_03-" + Hash(pngB).Substring(0, 10) + ".png";
string gltfText = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[]}],\"nodes\":[],\"images\":[{\"name\":\"b010a_02\",\"uri\":\"images/b010a_02.png\"},{\"name\":\"b010a_03\",\"uri\":\"images/b010a_03.png\"}],\"buffers\":[{\"uri\":\"b010a.bin\",\"byteLength\":4}]}";
var gltfRequest = new DqixMonsterExportPackage.Request
{
    EntityId = "monster:gltf-uris", DisplayName = "glTF URI fixture", AppVersion = "0.8.0", CheckpointIdentity = "fixture"
};
gltfRequest.Resources.Add(new DqixMonsterExportPackage.StoredResource
{
    ResourceId = "resource:model:synthetic", Role = "model", RelativePath = "body.nsbmd", Confidence = "verified",
    Bytes = new byte[] { 0x42, 0x4D, 0x44, 0x30, 0x01 }
});
gltfRequest.Artifacts.Add(Artifact("model", "model/monster.gltf", System.Text.Encoding.UTF8.GetBytes(gltfText)));
gltfRequest.Artifacts.Add(Artifact("model-buffer", "model/monster.bin", new byte[] { 1, 2, 3, 4 }));
gltfRequest.Artifacts.Add(Artifact("texture", textureA, pngA));
gltfRequest.Artifacts.Add(Artifact("texture", textureB, pngB));
gltfRequest.Artifacts.Add(Artifact("uv-layout", "uv/b010a_02-" + Hash(pngA).Substring(0, 10) + ".png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 9 }));
gltfRequest.Artifacts.Add(Artifact("skeleton", "model/skeleton.json", System.Text.Encoding.UTF8.GetBytes("{\"joints\":[]}")));
gltfRequest.Artifacts.Add(Artifact("statistics", "statistics/monster.json", System.Text.Encoding.UTF8.GetBytes("{\"level\":15}")));
var gltfResult = DqixMonsterExportPackage.Export(gltfRequest, Path.Combine(output, "gltf-uri-package"), CancellationToken.None);
var packagedGltfPath = Path.Combine(gltfResult.Directory, "model", "monster.gltf");
byte[] packagedGltfBytes = File.ReadAllBytes(packagedGltfPath);
using (var gltfManifest = JsonDocument.Parse(File.ReadAllBytes(gltfResult.ManifestPath)))
{
    var modelRow = gltfManifest.RootElement.GetProperty("artifacts").EnumerateArray()
        .Single(row => row.GetProperty("role").GetString() == "model");
    Assert(modelRow.GetProperty("bytes").GetInt64() == packagedGltfBytes.Length, "manifest glTF byte count matches rewritten file");
    Assert(modelRow.GetProperty("sha256").GetString() == Hash(packagedGltfBytes), "manifest glTF hash matches rewritten file");
}
using (var gltfDoc = JsonDocument.Parse(packagedGltfBytes))
{
    var bufferUri = gltfDoc.RootElement.GetProperty("buffers")[0].GetProperty("uri").GetString()!;
    var resolvedBuffer = ResolvePackageReference(gltfResult.Directory, "model/monster.gltf", bufferUri);
    Assert(PathsEqual(resolvedBuffer, Path.Combine(gltfResult.Directory, "model", "monster.bin")), "glTF buffer URI resolves to packaged model/monster.bin");
    Assert(File.Exists(resolvedBuffer) && new FileInfo(resolvedBuffer).Length > 0, "glTF buffer URI names an existing non-empty package file");
    var imageUris = gltfDoc.RootElement.GetProperty("images").EnumerateArray().Select(image => image.GetProperty("uri").GetString()!).ToArray();
    Assert(imageUris.Length == 2, "both glTF images are present");
    var resolvedImages = imageUris.Select(uri => ResolvePackageReference(gltfResult.Directory, "model/monster.gltf", uri)).ToArray();
    var expectedImages = new[] { textureA, textureB }.Select(path => Path.Combine(gltfResult.Directory, path.Replace('/', Path.DirectorySeparatorChar))).ToArray();
    Assert(expectedImages.All(expected => resolvedImages.Any(actual => PathsEqual(actual, expected))), "each glTF image URI resolves to its packaged textures/<name>-<hash>.png file");
    foreach (var resolved in resolvedImages)
    {
        Assert(resolved.StartsWith(Path.GetFullPath(gltfResult.Directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "glTF image URI stays inside package: " + resolved);
        Assert(File.Exists(resolved) && new FileInfo(resolved).Length > 0, "glTF image URI names an existing non-empty package file: " + resolved);
    }
}

var refused = new DqixMonsterExportPackage.Request
{
    EntityId = "monster:missing", DisplayName = "Missing fixture", CheckpointIdentity = "fixture", AppVersion = "0.8.0"
};
refused.Resources.Add(request.Resources[0]);
refused.Artifacts.Add(request.Artifacts[0]);
refused.Artifacts.Add(request.Artifacts[1]);
refused.Artifacts.Add(request.Artifacts[3]);
var refusalPath = Path.Combine(output, "refused-package");
try
{
    DqixMonsterExportPackage.Export(refused, refusalPath, CancellationToken.None);
    throw new Exception("missing skeleton part was not refused");
}
catch (InvalidDataException error)
{
    Assert(error.Message.Contains("skeleton", StringComparison.OrdinalIgnoreCase), "missing part refused with reason");
    Assert(!Directory.Exists(refusalPath), "refusal leaves no complete-looking destination");
}

var batchPath = Path.Combine(output, "batch-three");
var batch = await DqixMonsterExportPackage.ExportBatchAsync(new[]
{
    new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:good-a", DisplayName = "Good A" },
    new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:bad", DisplayName = "Bad" },
    new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:good-b", DisplayName = "Good B" }
}, batchPath, (entry, _) => entry.EntityId == "monster:bad"
    ? Task.FromException<DqixMonsterExportPackage.Request>(new InvalidDataException("No verified model resource."))
    : Task.FromResult(CloneRequest(request, entry.EntityId, entry.DisplayName)), CancellationToken.None);
using (var batchIndex = JsonDocument.Parse(File.ReadAllBytes(batch.IndexPath)))
{
    var indexRoot = batchIndex.RootElement;
    Assert(indexRoot.GetProperty("status").GetString() == "complete", "batch index published only after completion");
    Assert(indexRoot.GetProperty("packageCount").GetInt32() == 2 && indexRoot.GetProperty("skippedCount").GetInt32() == 1, "three-asset batch counts two packages and one skip");
    Assert(indexRoot.GetProperty("skipped")[0].GetProperty("reason").GetString() == "No verified model resource.", "batch skip keeps refusal reason");
    foreach (var package in indexRoot.GetProperty("packages").EnumerateArray())
    {
        var packageEntity = package.GetProperty("entityId").GetString()!;
        var packageFolder = Path.Combine(batchPath, package.GetProperty("directory").GetString()!);
        var relativeManifest = package.GetProperty("manifest").GetString()!;
        Assert(File.Exists(Path.Combine(batchPath, relativeManifest.Replace('/', Path.DirectorySeparatorChar))), "batch index manifest path resolves");
        Assert(File.Exists(Path.Combine(packageFolder, "manifest.json")), "successful package has its own manifest");
        using var packageManifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(packageFolder, "manifest.json")));
        Assert(packageManifest.RootElement.GetProperty("entityId").GetString() == packageEntity, "batch index identity matches its package manifest");
    }
}

var asyncBatchPath = Path.Combine(output, "batch-async-three");
var asyncBatch = await DqixMonsterExportPackage.ExportBatchAsync(new[]
{
    new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:async-a", DisplayName = "Async A" },
    new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:async-b", DisplayName = "Async B" }
}, asyncBatchPath, (entry, _) => Task.FromResult(CloneRequest(request, entry.EntityId, entry.DisplayName)), CancellationToken.None);
using (var asyncIndex = JsonDocument.Parse(File.ReadAllBytes(asyncBatch.IndexPath)))
    Assert(asyncIndex.RootElement.GetProperty("packageCount").GetInt32() == 2, "background batch path writes both successful packages");

var cancelledBatchPath = Path.Combine(output, "cancelled-batch");
using (var batchCancellation = new CancellationTokenSource())
{
    try
    {
        await DqixMonsterExportPackage.ExportBatchAsync(new[]
        {
            new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:cancel-a", DisplayName = "Cancel A" },
            new DqixMonsterExportPackage.BatchEntry { EntityId = "monster:cancel-b", DisplayName = "Cancel B" }
        }, cancelledBatchPath, (entry, _) => Task.FromResult(CloneRequest(request, entry.EntityId, entry.DisplayName)),
            batchCancellation.Token, new CancelOnCopyProgress(batchCancellation));
        throw new Exception("mid-batch cancellation did not stop");
    }
    catch (OperationCanceledException)
    {
        Assert(!Directory.Exists(cancelledBatchPath), "cancelled batch publishes no partial packages or false index");
    }
}

var cancelledPath = Path.Combine(output, "cancelled-package");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        DqixMonsterExportPackage.Export(request, cancelledPath, cancelled.Token);
        throw new Exception("pre-cancelled export did not stop");
    }
    catch (OperationCanceledException)
    {
        Assert(!Directory.Exists(cancelledPath), "cancelled export leaves no complete-looking destination");
    }
}
var midCancelledPath = Path.Combine(output, "mid-cancelled-package");
using (var midCancelled = new CancellationTokenSource())
{
    try
    {
        DqixMonsterExportPackage.Export(request, midCancelledPath, midCancelled.Token, new CancelAfterProgress(midCancelled));
        throw new Exception("mid-export cancellation did not stop");
    }
    catch (OperationCanceledException)
    {
        Assert(!Directory.Exists(midCancelledPath), "mid-export cancellation removes the partial stage");
    }
}

Console.WriteLine($"MONSTER-PACKAGE|PASS|resources={result.ResourceFiles}|artifacts={result.ArtifactFiles}|bytes={result.Bytes}|manifest={result.ManifestPath}");

static byte[] MakeGlb(string json)
{
    byte[] jsonBytes = System.Text.Encoding.UTF8.GetBytes(json);
    int padded = (jsonBytes.Length + 3) & ~3;
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write(System.Text.Encoding.ASCII.GetBytes("glTF")); writer.Write(2u); writer.Write((uint)(12 + 8 + padded));
    writer.Write((uint)padded); writer.Write(0x4E4F534Au); writer.Write(jsonBytes); for (int i = jsonBytes.Length; i < padded; i++) writer.Write((byte)0x20);
    return stream.ToArray();
}
static DqixMonsterExportPackage.Artifact Artifact(string role, string path, byte[] bytes)
{
    var artifact = new DqixMonsterExportPackage.Artifact { Role = role, Path = path, Bytes = bytes };
    artifact.SourceResourceIds.Add("resource:model:synthetic");
    return artifact;
}

static DqixMonsterExportPackage.Request CloneRequest(DqixMonsterExportPackage.Request source, string entityId, string displayName)
{
    var clone = new DqixMonsterExportPackage.Request
    {
        EntityId = entityId,
        DisplayName = displayName,
        AppVersion = source.AppVersion,
        CheckpointIdentity = source.CheckpointIdentity
    };
    foreach (var resource in source.Resources)
        clone.Resources.Add(new DqixMonsterExportPackage.StoredResource { ResourceId = resource.ResourceId, Role = resource.Role,
            RelativePath = resource.RelativePath, Confidence = resource.Confidence, Bytes = resource.Bytes.ToArray() });
    foreach (var artifact in source.Artifacts)
    {
        var copied = Artifact(artifact.Role, artifact.Path, artifact.Bytes.ToArray());
        copied.SourceResourceIds.AddRange(artifact.SourceResourceIds);
        clone.Artifacts.Add(copied);
    }
    foreach (var relationship in source.Relationships)
        clone.Relationships.Add(new DqixMonsterExportPackage.Relationship { Type = relationship.Type,
            SourceResourceId = relationship.SourceResourceId, TargetResourceId = relationship.TargetResourceId,
            Confidence = relationship.Confidence, Evidence = relationship.Evidence });
    return clone;
}
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Assert(bool passed, string name) { if (!passed) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
static string ResolvePackageReference(string packageRoot, string modelRelativePath, string uri)
{
    string modelDirectory = Path.GetDirectoryName(Path.Combine(packageRoot, modelRelativePath.Replace('/', Path.DirectorySeparatorChar)))!;
    return Path.GetFullPath(Path.Combine(modelDirectory, uri.Replace('/', Path.DirectorySeparatorChar)));
}
static bool PathsEqual(string left, string right) => String.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
sealed class CancelAfterProgress(CancellationTokenSource source) : IProgress<string>
{
    private bool _cancelled;
    public void Report(string value) { if (!_cancelled) { _cancelled = true; source.Cancel(); } }
}
sealed class CancelOnCopyProgress(CancellationTokenSource source) : IProgress<string>
{
    private bool _cancelled;
    public void Report(string value) { if (!_cancelled && value.StartsWith("Copied original", StringComparison.Ordinal)) { _cancelled = true; source.Cancel(); } }
}
