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
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Assert(bool passed, string name) { if (!passed) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }
sealed class CancelAfterProgress(CancellationTokenSource source) : IProgress<string>
{
    private bool _cancelled;
    public void Report(string value) { if (!_cancelled) { _cancelled = true; source.Cancel(); } }
}
