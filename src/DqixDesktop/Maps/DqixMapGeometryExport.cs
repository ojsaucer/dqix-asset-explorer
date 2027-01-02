using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media.Media3D;
using Point = System.Windows.Point;

// Writes the geometry a map actually has, so another tool can open it: the placed scene models as
// one OBJ, the map's collision models as a second OBJ, and a JSON record of the map id, the two
// source archives with their hashes, and the counts and bounds of what was written.
// Nothing is guessed: a part without geometry is not written, and the record says how many scene
// resources, placements and collision resources the decode found.
public static class DqixMapGeometryExport
{
    public const string Kind = "dqix-map-geometry-1";
    public const int SchemaVersion = 1;

    public sealed class Result
    {
        public string MapId, Directory, ModelPath, CollisionPath, ReportPath;
        public string ModelMtlPath, ImageDirectory, GltfPath, BinPath, SceneReportPath;
        public int ModelParts, ModelVertices, ModelTriangles, CollisionParts, CollisionVertices, CollisionTriangles;
        public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public string AmblPath, AmdjPath, AmblSHA256, AmdjSHA256;
        public int Instances, Resources, CollisionResources, MissingResources, OmittedPlacements;
        public int TimeOfDay, ImageCount, SceneNodes, SceneMeshes, SceneMaterials, SceneImages, SceneMissingComponents, SceneMissingMarkers, SceneCollisionNodes;
    }

    public const string SceneKind = "dqix-map-scene-1";

    sealed class GltfNode
    {
        public string Name, Extras;
        public readonly List<int> Children = new List<int>();
        public int Mesh = -1;
        public Point3D Translation;
        public Vector3D Scale = new Vector3D(1, 1, 1);
        public bool HasScale;
    }
    sealed class GltfPrimitive
    {
        public int Material, Positions, Normals = -1, UVs = -1, Indices, VertexCount, IndexCount;
        public Point3D Min, Max;
    }
    sealed class GltfMesh
    {
        public string Name;
        public readonly List<GltfPrimitive> Primitives = new List<GltfPrimitive>();
    }

    /// <summary>Exports one map. The destination must not already hold the same files.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token)
    {
        return Export(options, mapId, destinationDirectory, token, true);
    }

    /// <summary>Exports one map, with or without the collision layer the Maps panel toggles.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision)
    {
        return Export(options, mapId, destinationDirectory, token, includeCollision, DqixAreaScenes.ExportTextureChoices(mapId));
    }

    /// <summary>Exports one map at an explicit day phase (0..3), or the deterministic headless default when timeOfDay is null.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, int? timeOfDay)
    {
        return Export(options, mapId, destinationDirectory, token, includeCollision, timeOfDay, DqixAreaScenes.ExportTextureChoices(mapId));
    }

    /// <summary>Exports one map with explicit chosen versions for differing-copy textures.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, IDictionary<string, string> textureChoices)
    {
        return Export(options, mapId, destinationDirectory, token, includeCollision, null, textureChoices);
    }

    /// <summary>Exports one map with explicit chosen versions for differing-copy textures and an explicit day phase.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, int? timeOfDay, IDictionary<string, string> textureChoices)
    {
        if (options == null) throw new ArgumentNullException("options");
        if (!ValidName(mapId)) throw new ArgumentException("A map id is required, for example B01M0001.");
        if (String.IsNullOrEmpty(destinationDirectory)) throw new ArgumentException("A destination folder is required.");
        string destination = Path.GetFullPath(destinationDirectory);
        // The shared rule runs before anything is created, so a protected location is refused with the
        // containment message instead of a folder-creation error.
        DqixExportRules.RequireNewFolder(destination);
        Directory.CreateDirectory(destination);

        Result result = new Result { MapId = mapId, Directory = destination };
        result.ModelPath = Path.Combine(destination, mapId + ".model.obj");
        result.CollisionPath = Path.Combine(destination, mapId + ".collision.obj");
        result.ReportPath = Path.Combine(destination, mapId + ".map.json");
        // One destination, no silent overwrite: the same rule every exporter uses.
        foreach (string path in new[] { result.ModelPath, result.CollisionPath, result.ReportPath })
            DqixExportRules.RequireNewFile(path, "map geometry file name");

        // A stop or a failure must not leave a partial OBJ or JSON behind. The folder is fresh, so the
        // whole of it is removed. Replayed from v1/01 c47e517.
        try
        {
        using (DqixAreaScenes.Scene scene = DqixAreaScenes.Load(options, mapId, token, null, textureChoices))
        {
            result.AmblPath = scene.AmblPath;
            result.AmblSHA256 = scene.AmblSHA256;
            result.AmdjPath = scene.AmdjPath;
            result.AmdjSHA256 = scene.AmdjSHA256;
            result.Instances = scene.Instances;
            result.Resources = scene.Resources;
            result.CollisionResources = scene.CollisionResources;
            result.MissingResources = scene.MissingResources;
            result.OmittedPlacements = scene.OmittedPlacements;

            int usedPhase;
            List<DqixModelPart> placed = SelectPlaced(scene, timeOfDay, out usedPhase);
            result.TimeOfDay = usedPhase;
            string modelMtl; int modelImages;
            Dictionary<DqixModelPart, string> materialNames = WriteObjMaterials(destination, mapId, scene, placed, token, out modelMtl, out modelImages);
            result.ModelMtlPath = modelMtl; result.ImageDirectory = Path.Combine(destination, "images"); result.ImageCount = modelImages;
            WriteObj(result.ModelPath, placed, token, false, Path.GetFileName(modelMtl), materialNames, out result.ModelParts, out result.ModelVertices, out result.ModelTriangles, out result.MinX, out result.MinY, out result.MinZ, out result.MaxX, out result.MaxY, out result.MaxZ);
            double cMinX, cMinY, cMinZ, cMaxX, cMaxY, cMaxZ;
            // The collision layer is the area's own .col2 resources, read by DqixCollision and placed
            // with the DqixAreaScenes collision hierarchy (docs/specs/map-extent.md). The toggle
            // turns that layer off; the file then says so and never repeats the model geometry.
            WriteCollisionObj(result.CollisionPath, scene, includeCollision, token,
                out result.CollisionParts, out result.CollisionVertices, out result.CollisionTriangles,
                out cMinX, out cMinY, out cMinZ, out cMaxX, out cMaxY, out cMaxZ);
            string json = Report(result, cMinX, cMinY, cMinZ, cMaxX, cMaxY, cMaxZ);
            using (FileStream stream = new FileStream(result.ReportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(json);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
        return result;
        }
        catch (Exception)
        {
            try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Exports one map as a self-contained glTF 2.0 scene with textures, missing markers and a JSON report.</summary>
    public static Result ExportScene(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token)
    {
        return ExportScene(options, mapId, destinationDirectory, token, true);
    }

    /// <summary>Exports one map scene, with or without the collision layer the Maps panel toggles.</summary>
    public static Result ExportScene(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision)
    {
        return ExportScene(options, mapId, destinationDirectory, token, includeCollision, DqixAreaScenes.ExportTextureChoices(mapId));
    }

    /// <summary>Exports one map scene at an explicit day phase (0..3), or the deterministic headless default when timeOfDay is null.</summary>
    public static Result ExportScene(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, int? timeOfDay)
    {
        return ExportScene(options, mapId, destinationDirectory, token, includeCollision, timeOfDay, DqixAreaScenes.ExportTextureChoices(mapId));
    }

    /// <summary>Exports one map scene with explicit chosen versions for differing-copy textures.</summary>
    public static Result ExportScene(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, IDictionary<string, string> textureChoices)
    {
        return ExportScene(options, mapId, destinationDirectory, token, includeCollision, null, textureChoices);
    }

    /// <summary>Exports one map scene with explicit chosen versions for differing-copy textures and an explicit day phase.</summary>
    public static Result ExportScene(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision, int? timeOfDay, IDictionary<string, string> textureChoices)
    {
        if (options == null) throw new ArgumentNullException("options");
        if (!ValidName(mapId)) throw new ArgumentException("A map id is required, for example B01M0001.");
        if (String.IsNullOrEmpty(destinationDirectory)) throw new ArgumentException("A destination folder is required.");
        string destination = Path.GetFullPath(destinationDirectory);
        DqixExportRules.RequireNewFolder(destination);
        Directory.CreateDirectory(destination);
        Result result = new Result { MapId = mapId, Directory = destination };
        result.GltfPath = Path.Combine(destination, mapId + ".gltf");
        result.BinPath = Path.Combine(destination, mapId + ".bin");
        result.SceneReportPath = Path.Combine(destination, mapId + ".scene.json");
        foreach (string path in new[] { result.GltfPath, result.BinPath, result.SceneReportPath })
            DqixExportRules.RequireNewFile(path, "map scene file name");
        try
        {
        using (DqixAreaScenes.Scene scene = DqixAreaScenes.Load(options, mapId, token, null, textureChoices))
        {
            result.AmblPath = scene.AmblPath; result.AmblSHA256 = scene.AmblSHA256;
            result.AmdjPath = scene.AmdjPath; result.AmdjSHA256 = scene.AmdjSHA256;
            result.Instances = scene.Instances; result.Resources = scene.Resources;
            result.CollisionResources = scene.CollisionResources; result.MissingResources = scene.MissingResources;
            result.OmittedPlacements = scene.OmittedPlacements;
            int usedPhase;
            List<DqixModelPart> placed = SelectPlaced(scene, timeOfDay, out usedPhase);
            result.TimeOfDay = usedPhase;
            SceneWriter writer = new SceneWriter(scene, mapId, destination, includeCollision, token, result, placed);
            writer.Write();
        }
        return result;
        }
        catch (Exception)
        {
            try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    sealed class MissingEntry
    {
        public string Kind, Name, Detail, Model, Material, Texture;
        public int PlacementKey = -1;
        public bool Marker;
        public Point3D WorldPosition;
    }

    sealed class SceneWriter
    {
        readonly DqixAreaScenes.Scene scene; readonly string mapId, destination, imagesDir, gltfName, binName;
        readonly bool includeCollision; readonly CancellationToken token; readonly Result result; readonly List<DqixModelPart> placed;
        readonly List<GltfNode> nodes = new List<GltfNode>();
        readonly List<GltfMesh> meshes = new List<GltfMesh>();
        readonly MemoryStream buffer = new MemoryStream();
        readonly List<string> views = new List<string>();
        readonly List<string> accessors = new List<string>();
        readonly List<string> materials = new List<string>();
        readonly Dictionary<string, int> materialByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<string> images = new List<string>();
        readonly Dictionary<string, int> imageByHash = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> alphaStatsByPath = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<string> samplers = new List<string>();
        readonly Dictionary<string, int> samplerByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<string> textures = new List<string>();
        readonly Dictionary<string, int> textureByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<DqixModelPart, DqixAreaScenes.PartState> stateByPart = new Dictionary<DqixModelPart, DqixAreaScenes.PartState>();
        readonly Dictionary<long, int> placementNodeByScope = new Dictionary<long, int>();
        readonly Dictionary<DqixAreaScenes.PlacementInfo, List<DqixAreaScenes.PartState>> visibleByPlacement = new Dictionary<DqixAreaScenes.PlacementInfo, List<DqixAreaScenes.PartState>>();
        readonly Dictionary<long, int> meshByResource = new Dictionary<long, int>();
        readonly Dictionary<string, int> collisionMeshByMember = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<MissingEntry> missingEntries = new List<MissingEntry>();
        readonly List<string> reportCollisions = new List<string>();
        readonly List<string> reportTextureSources = new List<string>();
        double markerRadius = 0.5;

        public SceneWriter(DqixAreaScenes.Scene scene, string mapId, string destination, bool includeCollision, CancellationToken token, Result result, List<DqixModelPart> placed)
        {
            this.scene = scene; this.mapId = mapId; this.destination = destination; this.includeCollision = includeCollision;
            this.token = token; this.result = result; this.placed = placed;
            this.imagesDir = Path.Combine(destination, "images");
            this.gltfName = mapId + ".gltf"; this.binName = mapId + ".bin";
        }

        static long ScopeKey(int scriptIndex, int key) { return ((long)scriptIndex << 32) | (uint)key; }

        public void Write()
        {
            foreach (var state in scene.States) if (state.Part != null && !stateByPart.ContainsKey(state.Part)) stateByPart[state.Part] = state;
            foreach (var part in placed)
            {
                DqixAreaScenes.PartState state;
                if (part == null || !stateByPart.TryGetValue(part, out state) || state.Placement == null) continue;
                List<DqixAreaScenes.PartState> list;
                if (!visibleByPlacement.TryGetValue(state.Placement, out list)) { list = new List<DqixAreaScenes.PartState>(); visibleByPlacement[state.Placement] = list; }
                list.Add(state);
            }
            bool anyModel = false;
            double minX = 0, minY = 0, minZ = 0, maxX = 0, maxY = 0, maxZ = 0;
            foreach (var part in placed)
            {
                if (part == null || part.Positions == null) continue;
                foreach (System.Numerics.Vector3 p in part.Positions)
                {
                    if (!anyModel) { minX = maxX = p.X; minY = maxY = p.Y; minZ = maxZ = p.Z; anyModel = true; }
                    else { if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X; if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y; if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z; }
                }
            }
            result.MinX = minX; result.MinY = minY; result.MinZ = minZ; result.MaxX = maxX; result.MaxY = maxY; result.MaxZ = maxZ;
            int modelParts = 0, modelVertices = 0, modelTriangles = 0;
            foreach (var part in placed)
            {
                if (part == null || part.Positions == null || part.Indices == null || part.Indices.Count < 3) continue;
                modelParts++; modelVertices += part.Positions.Count; modelTriangles += part.Indices.Count / 3;
            }
            result.ModelParts = modelParts; result.ModelVertices = modelVertices; result.ModelTriangles = modelTriangles;
            double diagonal = anyModel ? Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY) + (maxZ - minZ) * (maxZ - minZ)) : 1.0;
            markerRadius = Math.Max(0.15, Math.Min(2.0, diagonal * 0.01));

            GltfNode root = new GltfNode { Name = "area_" + Safe(mapId), Extras = "{\"kind\":\"area\",\"mapId\":\"" + Escape(mapId) + "\",\"timeOfDay\":" + result.TimeOfDay.ToString(CultureInfo.InvariantCulture) + "}" };
            int rootIndex = AddNode(root);
            var groupNode = new Dictionary<int, int>();
            foreach (var g in scene.Groups)
            {
                GltfNode gn = new GltfNode { Name = "group_" + Safe(g.Name), Translation = new Point3D(g.Position.X, g.Position.Y, g.Position.Z), Extras = "{\"kind\":\"group\",\"groupIndex\":" + g.Index.ToString(CultureInfo.InvariantCulture) + ",\"name\":\"" + Escape(g.Name) + "\"}" };
                int gi = AddNode(gn); groupNode[g.Index] = gi; root.Children.Add(gi);
            }
            foreach (var p in scene.Placements)
            {
                string baseName = String.IsNullOrEmpty(p.ResourceName) ? (String.IsNullOrEmpty(p.InstanceName) ? "resource_" + p.ResourceKey : p.InstanceName) : p.ResourceName;
                GltfNode pn = new GltfNode { Name = "p" + p.Key.ToString(CultureInfo.InvariantCulture) + "_" + Safe(baseName), Translation = new Point3D(p.Position.X, p.Position.Y, p.Position.Z), Scale = p.Scale, HasScale = !(p.Scale.X == 1 && p.Scale.Y == 1 && p.Scale.Z == 1) };
                bool vis = p.Visible && visibleByPlacement.ContainsKey(p);
                pn.Extras = "{\"kind\":\"placement\",\"key\":" + p.Key.ToString(CultureInfo.InvariantCulture) + ",\"resourceKey\":" + p.ResourceKey.ToString(CultureInfo.InvariantCulture) + ",\"parentKey\":" + p.ParentKey.ToString(CultureInfo.InvariantCulture) + ",\"instanceName\":\"" + Escape(p.InstanceName ?? "") + "\",\"resourceName\":\"" + Escape(p.ResourceName ?? "") + "\",\"placementKind\":\"" + p.Kind + "\",\"flags\":" + p.Flags.ToString(CultureInfo.InvariantCulture) + ",\"visibleAtTimeOfDay\":" + (vis ? "true" : "false") + ",\"rotationUnsupported\":" + (p.RotationUnsupported ? "true" : "false") + "}";
                placementNodeByScope[ScopeKey(p.ScriptIndex, p.Key)] = AddNode(pn);
            }
            foreach (var p in scene.Placements)
            {
                int idx = placementNodeByScope[ScopeKey(p.ScriptIndex, p.Key)]; int parentNode;
                if (p.ParentKey >= 0 && placementNodeByScope.TryGetValue(ScopeKey(p.ScriptIndex, p.ParentKey), out parentNode)) { }
                else if (!groupNode.TryGetValue(p.GroupIndex, out parentNode)) parentNode = rootIndex;
                nodes[parentNode].Children.Add(idx);
            }
            foreach (var p in scene.Placements)
            {
                List<DqixAreaScenes.PartState> states;
                if (!visibleByPlacement.TryGetValue(p, out states) || states.Count == 0) continue;
                int meshIndex; long resourceScope = ScopeKey(p.ScriptIndex, p.ResourceKey);
                if (!meshByResource.TryGetValue(resourceScope, out meshIndex))
                {
                    meshIndex = BuildModelMesh(p.ResourceKey, states);
                    meshByResource[resourceScope] = meshIndex;
                }
                if (meshIndex >= 0) nodes[placementNodeByScope[ScopeKey(p.ScriptIndex, p.Key)]].Mesh = meshIndex;
            }
            foreach (var m in scene.Missing) AddMissing(m.Kind, m.Name, m.Detail, m.Model, m.Material, m.Texture, m.PlacementKey, m.HasWorld ? m.WorldPosition : new Point3D(0, 0, 0), m.Marker);

            int collisionGroup = AddNode(new GltfNode { Name = "Collision", Extras = "{\"kind\":\"collisionGroup\",\"included\":" + (includeCollision ? "true" : "false") + "}" });
            root.Children.Add(collisionGroup);
            bool anyCollision = false;
            double cMinX = 0, cMinY = 0, cMinZ = 0, cMaxX = 0, cMaxY = 0, cMaxZ = 0;
            if (includeCollision)
            {
                var colMembers = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                if (!String.IsNullOrEmpty(scene.AmdjPath) && File.Exists(scene.AmdjPath))
                {
                    DqixArchiveView archive = DqixArchiveView.Read(File.ReadAllBytes(scene.AmdjPath), scene.AmdjPath);
                    foreach (DqixArchiveMember member in archive.MemberList)
                    {
                        string name = member.Name ?? "";
                        if (name.IndexOf(".col2", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        colMembers[name] = member.Data;
                    }
                }
                var usedMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var info in scene.Collisions)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] data;
                    if (!colMembers.TryGetValue(info.MemberName, out data))
                    {
                        AddMissing("missing-collision", info.Name, "Collision member " + info.MemberName + " is not present in the area archive.", info.Name, info.MemberName, null, info.PlacementKey, OriginOf(info.World), true); continue;
                    }
                    DqixCollision collision;
                    try { collision = DqixCollision.Read(data, scene.AmdjPath + " > " + info.MemberName); }
                    catch (InvalidDataException error)
                    { AddMissing("collision-unreadable", info.Name, "Collision member " + info.MemberName + " could not be read: " + error.Message, info.Name, info.MemberName, null, info.PlacementKey, OriginOf(info.World), true); continue; }
                    usedMembers.Add(info.MemberName);
                    int cmesh;
                    if (!collisionMeshByMember.TryGetValue(info.MemberName, out cmesh))
                    {
                        cmesh = BuildCollisionMesh(collision, info.MemberName);
                        collisionMeshByMember[info.MemberName] = cmesh;
                    }
                    int tris = AccumulateCollision(collision, info.World, ref anyCollision, ref cMinX, ref cMinY, ref cMinZ, ref cMaxX, ref cMaxY, ref cMaxZ);
                    if (cmesh < 0) continue;
                    int pnode; long cScope = ScopeKey(info.ScriptIndex, info.PlacementKey);
                    if (info.Unplaced)
                    {
                        GltfNode un = new GltfNode { Name = "collision_unplaced_" + Safe(info.Name), Mesh = cmesh, Extras = "{\"kind\":\"collisionUnplaced\",\"resource\":\"" + Escape(info.Name) + "\",\"member\":\"" + Escape(info.MemberName) + "\",\"group\":\"" + Escape(info.Group ?? "") + "\",\"note\":\"no 0x6F instance; written at origin without a guessed position\"}" };
                        int ui = AddNode(un); nodes[collisionGroup].Children.Add(ui);
                    }
                    else if (info.DirectPlacement)
                    {
                        if (placementNodeByScope.TryGetValue(cScope, out pnode)) nodes[pnode].Mesh = cmesh;
                        else
                        {
                            GltfNode cn = new GltfNode { Name = "collision_" + Safe(info.Name), Mesh = cmesh };
                            int ci = AddNode(cn); nodes[collisionGroup].Children.Add(ci);
                        }
                    }
                    else if (placementNodeByScope.TryGetValue(cScope, out pnode))
                    {
                        GltfNode cn = new GltfNode { Name = "collision_" + Safe(info.Name), Mesh = cmesh, Extras = "{\"kind\":\"collisionInstance\",\"resource\":\"" + Escape(info.Name) + "\",\"member\":\"" + Escape(info.MemberName) + "\",\"parentKey\":" + info.PlacementKey.ToString(CultureInfo.InvariantCulture) + ",\"rule\":\"M-stem instance name\"}" };
                        int ci = AddNode(cn); nodes[pnode].Children.Add(ci);
                    }
                    result.SceneCollisionNodes++; result.CollisionParts++; result.CollisionTriangles += tris; result.CollisionVertices += tris * 3;
                    Point3D wp = OriginOf(info.World);
                    reportCollisions.Add("{\"Resource\":\"" + Escape(info.Name) + "\",\"Member\":\"" + Escape(info.MemberName) + "\",\"Group\":\"" + Escape(info.Group ?? "") + "\",\"PlacementKey\":" + info.PlacementKey.ToString(CultureInfo.InvariantCulture) + ",\"DirectPlacement\":" + (info.DirectPlacement ? "true" : "false") + ",\"Unplaced\":" + (info.Unplaced ? "true" : "false") + ",\"Unreferenced\":false,\"Triangles\":" + tris.ToString(CultureInfo.InvariantCulture) + ",\"WorldOrigin\":[" + Num(wp.X) + "," + Num(wp.Y) + "," + Num(wp.Z) + "]}");
                }
                var memberNames = new List<string>(colMembers.Keys); memberNames.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string memberName in memberNames)
                {
                    if (usedMembers.Contains(memberName)) continue;
                    DqixCollision collision;
                    try { collision = DqixCollision.Read(colMembers[memberName], scene.AmdjPath + " > " + memberName); } catch (InvalidDataException) { continue; }
                    int cmesh = BuildCollisionMesh(collision, memberName);
                    if (cmesh < 0) continue;
                    int tris = AccumulateCollision(collision, Matrix3D.Identity, ref anyCollision, ref cMinX, ref cMinY, ref cMinZ, ref cMaxX, ref cMaxY, ref cMaxZ);
                    GltfNode un = new GltfNode { Name = "collision_unreferenced_" + Safe(Path.GetFileNameWithoutExtension(memberName)), Mesh = cmesh, Extras = "{\"kind\":\"collisionUnreferenced\",\"member\":\"" + Escape(memberName) + "\",\"note\":\"stored .col2 member with no BMDJ collision record; written at local origin, no position guessed\"}" };
                    int ui = AddNode(un); nodes[collisionGroup].Children.Add(ui);
                    result.SceneCollisionNodes++; result.CollisionParts++; result.CollisionTriangles += tris; result.CollisionVertices += tris * 3;
                    reportCollisions.Add("{\"Resource\":\"\",\"Member\":\"" + Escape(memberName) + "\",\"Group\":\"\",\"PlacementKey\":-1,\"DirectPlacement\":false,\"Unplaced\":true,\"Unreferenced\":true,\"Triangles\":" + tris.ToString(CultureInfo.InvariantCulture) + ",\"WorldOrigin\":[0,0,0]}");
                }
            }
            else AddMissing("collision-disabled", "collision-layer", "Collision export was disabled for this scene; " + scene.CollisionResources.ToString(CultureInfo.InvariantCulture) + " declared collision resource(s) and " + scene.Collisions.Count.ToString(CultureInfo.InvariantCulture) + " instance(s) are not included in the glTF. Enable the collision layer to include them.", null, null, null, -1, new Point3D(0, 0, 0), false);

            int markerCount = 0; int markerMesh = -1;
            foreach (var m in missingEntries) if (m.Marker) markerCount++;
            if (markerCount > 0)
            {
                GltfNode mg = new GltfNode { Name = "Missing", Extras = "{\"kind\":\"missingGroup\",\"count\":" + markerCount.ToString(CultureInfo.InvariantCulture) + "}" };
                int mgIndex = AddNode(mg); root.Children.Add(mgIndex);
                int markerMaterial = AddFixedMaterial("missing_marker", "{\"name\":\"missing_marker\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[1,0.1,0.8,1],\"metallicFactor\":0,\"roughnessFactor\":1},\"emissiveFactor\":[0.6,0,0.4],\"doubleSided\":true}");
                markerMesh = BuildMarkerMesh(markerMaterial);
                var usedNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var m in missingEntries)
                {
                    if (!m.Marker) continue;
                    string baseName = "MISSING_" + Safe(m.Kind) + "_" + Safe(String.IsNullOrEmpty(m.Name) ? "unnamed" : m.Name) + (m.PlacementKey >= 0 ? "_p" + m.PlacementKey.ToString(CultureInfo.InvariantCulture) : "");
                    string nodeName = baseName; int suffix = 1;
                    while (!usedNames.Add(nodeName)) nodeName = baseName + "_" + (suffix++).ToString(CultureInfo.InvariantCulture);
                    GltfNode mn = new GltfNode { Name = nodeName, Mesh = markerMesh, Translation = m.WorldPosition, Scale = new Vector3D(markerRadius, markerRadius, markerRadius), HasScale = true };
                    mn.Extras = "{\"kind\":\"missingMarker\",\"missingKind\":\"" + Escape(m.Kind) + "\",\"name\":\"" + Escape(m.Name ?? "") + "\",\"detail\":\"" + Escape(m.Detail ?? "") + "\",\"model\":\"" + Escape(m.Model ?? "") + "\",\"material\":\"" + Escape(m.Material ?? "") + "\",\"texture\":\"" + Escape(m.Texture ?? "") + "\",\"placementKey\":" + m.PlacementKey.ToString(CultureInfo.InvariantCulture) + "}";
                    int mi = AddNode(mn); nodes[mgIndex].Children.Add(mi);
                }
            }
            var texSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var state in scene.States)
            {
                if (state.Placement == null || state.Rest == null) continue;
                string key = (state.Part.ModelName ?? "") + "|" + (state.Part.MaterialName ?? "") + "|" + state.Rest.Path;
                if (!texSeen.Add(key)) continue;
                reportTextureSources.Add("{\"Model\":\"" + Escape(state.Part.ModelName ?? "") + "\",\"Material\":\"" + Escape(state.Part.MaterialName ?? "") + "\",\"Texture\":\"" + Escape(state.Rest.TextureName ?? "") + "\",\"Palette\":\"" + Escape(state.Rest.PaletteName ?? "") + "\",\"TextureSource\":\"" + Escape(state.Rest.TextureSource ?? "") + "\",\"PaletteSource\":\"" + Escape(state.Rest.PaletteSource ?? "") + "\"}");
            }

            while (buffer.Length % 4 != 0) buffer.WriteByte(0);
            byte[] bin = buffer.ToArray(); if (bin.Length == 0) bin = new byte[4];
            File.WriteAllBytes(Path.Combine(destination, binName), bin);
            result.SceneNodes = nodes.Count; result.SceneMeshes = meshes.Count; result.SceneMaterials = materials.Count; result.SceneImages = images.Count;
            result.SceneMissingComponents = missingEntries.Count; result.SceneMissingMarkers = markerCount;
            File.WriteAllText(Path.Combine(destination, gltfName), BuildGltfJson(rootIndex, bin.Length), new UTF8Encoding(false, true));
            File.WriteAllText(result.SceneReportPath, BuildReportJson(anyCollision, cMinX, cMinY, cMinZ, cMaxX, cMaxY, cMaxZ, markerCount), new UTF8Encoding(false, true));
        }

        void AddMissing(string kind, string name, string detail, string model, string material, string texture, int placementKey, Point3D world, bool marker)
        {
            missingEntries.Add(new MissingEntry { Kind = kind, Name = name ?? "", Detail = detail ?? "", Model = model ?? "", Material = material ?? "", Texture = texture ?? "", PlacementKey = placementKey, WorldPosition = world, Marker = marker });
        }

        int AddNode(GltfNode node) { nodes.Add(node); return nodes.Count - 1; }

        static Point3D OriginOf(Matrix3D world) { return world.Transform(new Point3D(0, 0, 0)); }

        static void PutFloat(byte[] data, int offset, float value)
        { byte[] bytes = BitConverter.GetBytes(value); Buffer.BlockCopy(bytes, 0, data, offset, 4); }

        static void PutUInt(byte[] data, int offset, uint value)
        { data[offset] = (byte)(value & 255); data[offset + 1] = (byte)((value >> 8) & 255); data[offset + 2] = (byte)((value >> 16) & 255); data[offset + 3] = (byte)((value >> 24) & 255); }

        static string F(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }

        int AddView(byte[] data, int target, out int byteOffset)
        {
            while (buffer.Length % 4 != 0) buffer.WriteByte(0);
            byteOffset = (int)buffer.Length;
            buffer.Write(data, 0, data.Length);
            int view = views.Count;
            views.Add("{\"buffer\":0,\"byteOffset\":" + byteOffset.ToString(CultureInfo.InvariantCulture) + ",\"byteLength\":" + data.Length.ToString(CultureInfo.InvariantCulture) + (target != 0 ? ",\"target\":" + target.ToString(CultureInfo.InvariantCulture) : "") + "}");
            return view;
        }

        int AddPositions(List<System.Numerics.Vector3> positions, out Point3D min, out Point3D max)
        {
            int count = positions.Count;
            byte[] data = new byte[count * 12];
            float minX = Single.MaxValue, minY = Single.MaxValue, minZ = Single.MaxValue, maxX = Single.MinValue, maxY = Single.MinValue, maxZ = Single.MinValue;
            for (int i = 0; i < count; i++)
            {
                System.Numerics.Vector3 p = positions[i];
                if (Double.IsNaN(p.X) || Double.IsNaN(p.Y) || Double.IsNaN(p.Z) || Double.IsInfinity(p.X) || Double.IsInfinity(p.Y) || Double.IsInfinity(p.Z)) throw new InvalidDataException("A scene position is not finite.");
                float x = (float)p.X, y = (float)p.Y, z = (float)p.Z;
                PutFloat(data, i * 12, x); PutFloat(data, i * 12 + 4, y); PutFloat(data, i * 12 + 8, z);
                if (x < minX) minX = x; if (y < minY) minY = y; if (z < minZ) minZ = z;
                if (x > maxX) maxX = x; if (y > maxY) maxY = y; if (z > maxZ) maxZ = z;
            }
            min = new Point3D(minX, minY, minZ); max = new Point3D(maxX, maxY, maxZ);
            int offset; int view = AddView(data, 34962, out offset);
            int acc = accessors.Count;
            accessors.Add("{\"bufferView\":" + view.ToString(CultureInfo.InvariantCulture) + ",\"componentType\":5126,\"count\":" + count.ToString(CultureInfo.InvariantCulture) + ",\"type\":\"VEC3\",\"min\":[" + F(minX) + "," + F(minY) + "," + F(minZ) + "],\"max\":[" + F(maxX) + "," + F(maxY) + "," + F(maxZ) + "]}");
            return acc;
        }

        int AddNormals(List<System.Numerics.Vector3> normals)
        {
            int count = normals.Count; byte[] data = new byte[count * 12];
            for (int i = 0; i < count; i++)
            {
                System.Numerics.Vector3 n = normals[i]; double len = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                float x, y, z;
                if (len < 1e-9 || Double.IsNaN(len) || Double.IsInfinity(len)) { x = 0; y = 1; z = 0; }
                else { x = (float)(n.X / len); y = (float)(n.Y / len); z = (float)(n.Z / len); }
                PutFloat(data, i * 12, x); PutFloat(data, i * 12 + 4, y); PutFloat(data, i * 12 + 8, z);
            }
            int offset; int view = AddView(data, 34962, out offset);
            int acc = accessors.Count;
            accessors.Add("{\"bufferView\":" + view.ToString(CultureInfo.InvariantCulture) + ",\"componentType\":5126,\"count\":" + count.ToString(CultureInfo.InvariantCulture) + ",\"type\":\"VEC3\"}");
            return acc;
        }

        int AddUVs(List<System.Numerics.Vector2> uvs)
        {
            int count = uvs.Count; byte[] data = new byte[count * 8];
            for (int i = 0; i < count; i++)
            {
                System.Numerics.Vector2 p = uvs[i];
                if (Double.IsNaN(p.X) || Double.IsNaN(p.Y) || Double.IsInfinity(p.X) || Double.IsInfinity(p.Y)) throw new InvalidDataException("A scene UV is not finite.");
                PutFloat(data, i * 8, (float)p.X); PutFloat(data, i * 8 + 4, (float)p.Y);
            }
            int offset; int view = AddView(data, 34962, out offset);
            int acc = accessors.Count;
            accessors.Add("{\"bufferView\":" + view.ToString(CultureInfo.InvariantCulture) + ",\"componentType\":5126,\"count\":" + count.ToString(CultureInfo.InvariantCulture) + ",\"type\":\"VEC2\"}");
            return acc;
        }

        int AddIndices(IList<int> indices, int count)
        {
            byte[] data = new byte[count * 4];
            for (int i = 0; i < count; i++) PutUInt(data, i * 4, (uint)indices[i]);
            int offset; int view = AddView(data, 34963, out offset);
            int acc = accessors.Count;
            accessors.Add("{\"bufferView\":" + view.ToString(CultureInfo.InvariantCulture) + ",\"componentType\":5125,\"count\":" + count.ToString(CultureInfo.InvariantCulture) + ",\"type\":\"SCALAR\"}");
            return acc;
        }

        int GetSampler(int wrapS, int wrapT)
        {
            string key = wrapS.ToString(CultureInfo.InvariantCulture) + ":" + wrapT.ToString(CultureInfo.InvariantCulture); int index;
            if (!samplerByKey.TryGetValue(key, out index))
            {
                index = samplers.Count; samplerByKey[key] = index;
                samplers.Add("{\"magFilter\":9728,\"minFilter\":9728,\"wrapS\":" + wrapS.ToString(CultureInfo.InvariantCulture) + ",\"wrapT\":" + wrapT.ToString(CultureInfo.InvariantCulture) + "}");
            }
            return index;
        }

        int GetTexture(int image, int sampler)
        {
            string key = image.ToString(CultureInfo.InvariantCulture) + ":" + sampler.ToString(CultureInfo.InvariantCulture); int index;
            if (!textureByKey.TryGetValue(key, out index))
            {
                index = textures.Count; textureByKey[key] = index;
                textures.Add("{\"sampler\":" + sampler.ToString(CultureInfo.InvariantCulture) + ",\"source\":" + image.ToString(CultureInfo.InvariantCulture) + "}");
            }
            return index;
        }

        int AddFixedMaterial(string key, string json)
        {
            int existing; if (materialByKey.TryGetValue(key, out existing)) return existing;
            int index = materials.Count; materials.Add(json); materialByKey[key] = index; return index;
        }

        string TextureStatsFor(string path, string hash)
        {
            string stats;
            if (alphaStatsByPath.TryGetValue(path, out stats)) return stats;
            bool any, partial, zero;
            DqixExportMaterialAlpha.TextureFileStats(path, out any, out partial, out zero);
            stats = (any ? "1" : "0") + (partial ? "1" : "0") + (zero ? "1" : "0");
            alphaStatsByPath[path] = stats;
            return stats;
        }

        int BuildMaterial(DqixAreaScenes.PartState state)
        {
            DqixModelPart part = state.Part;
            string baseName = Safe(part.ModelName) + "_" + Safe(part.MaterialName);
            string ds = part.DoubleSided ? "true" : "false";
            bool flatColor = part.HasFlatColor;
            bool hasTexture = !flatColor && state.Rest != null && part.TexturePath != null && File.Exists(part.TexturePath);
            bool missingTexture = !flatColor && !hasTexture;
            bool anyAlpha = false, partialAlpha = false, zeroAlpha = false;
            string hash = null;
            if (hasTexture)
            {
                byte[] pngBytes = File.ReadAllBytes(part.TexturePath);
                using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(pngBytes)).Replace("-", "");
                string stats = TextureStatsFor(part.TexturePath, hash);
                anyAlpha = stats[0] == '1'; partialAlpha = stats[1] == '1'; zeroAlpha = stats[2] == '1';
            }
            bool evidence = part.HasAlpha || part.NativeAlpha < 31;
            double factor;
            DqixExportAlphaMode mode = DqixExportMaterialAlpha.Classify(missingTexture, flatColor, part.NativeAlpha, evidence,
                anyAlpha, partialAlpha, zeroAlpha, false, out factor);
            string alphaMode = mode == DqixExportAlphaMode.Mask ? "MASK" : (mode == DqixExportAlphaMode.Blend || mode == DqixExportAlphaMode.Hidden ? "BLEND" : "OPAQUE");
            string factorText = factor.ToString("0.######", CultureInfo.InvariantCulture);
            string alphaCutoff = mode == DqixExportAlphaMode.Mask ? ",\"alphaCutoff\":0.5" : "";
            if (flatColor)
            {
                string key = "flat|" + baseName + "|" + part.FlatR + "," + part.FlatG + "," + part.FlatB + "|" + alphaMode + "|" + factorText + "|" + ds;
                int existing; if (materialByKey.TryGetValue(key, out existing)) return existing;
                string json = "{\"name\":\"" + Escape(baseName) + "\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[" + Ratio(part.FlatR) + "," + Ratio(part.FlatG) + "," + Ratio(part.FlatB) + "," + factorText + "],\"metallicFactor\":0,\"roughnessFactor\":1},\"alphaMode\":\"" + alphaMode + "\"" + alphaCutoff + ",\"doubleSided\":" + ds + "}";
                int index = materials.Count; materials.Add(json); materialByKey[key] = index; return index;
            }
            if (hasTexture)
            {
                byte[] png = File.ReadAllBytes(part.TexturePath);
                int wrapS = DqixModelRasterizer.WrapMode(state.Address.RepeatS, state.Address.MirrorS);
                int wrapT = DqixModelRasterizer.WrapMode(state.Address.RepeatT, state.Address.MirrorT);
                int sampler = GetSampler(wrapS, wrapT);
                string materialKey = "tex|" + baseName + "|" + hash + "|" + sampler.ToString(CultureInfo.InvariantCulture) + "|" + alphaMode + "|" + factorText + "|" + ds;
                int existing; if (materialByKey.TryGetValue(materialKey, out existing)) return existing;
                int image;
                if (!imageByHash.TryGetValue(hash, out image))
                {
                    Directory.CreateDirectory(imagesDir);
                    string fileName = baseName + ".png"; int suffix = 1;
                    while (File.Exists(Path.Combine(imagesDir, fileName))) fileName = baseName + "_" + (suffix++).ToString(CultureInfo.InvariantCulture) + ".png";
                    File.WriteAllBytes(Path.Combine(imagesDir, fileName), png);
                    image = images.Count;
                    images.Add("{\"uri\":\"images/" + Escape(fileName) + "\",\"name\":\"" + Escape(Path.GetFileNameWithoutExtension(fileName)) + "\"}");
                    imageByHash[hash] = image;
                }
                int texture = GetTexture(image, sampler);
                string json = "{\"name\":\"" + Escape(baseName) + "\",\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":" + texture.ToString(CultureInfo.InvariantCulture) + "},\"baseColorFactor\":[1,1,1," + factorText + "],\"metallicFactor\":0,\"roughnessFactor\":1},\"alphaMode\":\"" + alphaMode + "\"" + alphaCutoff + ",\"doubleSided\":" + ds + "}";
                int index = materials.Count; materials.Add(json); materialByKey[materialKey] = index; return index;
            }
            string missingKey = "missing|" + baseName + "|" + (state.MissingTexture ?? "") + "|" + ds;
            int missingExisting; if (materialByKey.TryGetValue(missingKey, out missingExisting)) return missingExisting;
            string missingJson = "{\"name\":\"MISSING_TEXTURE_" + Escape(baseName) + "\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[1,0,1,1],\"metallicFactor\":0,\"roughnessFactor\":1},\"emissiveFactor\":[0.35,0,0.35],\"alphaMode\":\"OPAQUE\",\"doubleSided\":true}";
            int missingIndex = materials.Count; materials.Add(missingJson); materialByKey[missingKey] = missingIndex; return missingIndex;
        }

        int BuildModelMesh(int resourceKey, List<DqixAreaScenes.PartState> states)
        {
            GltfMesh mesh = new GltfMesh();
            mesh.Name = "model_" + Safe(states.Count > 0 && !String.IsNullOrEmpty(states[0].Placement.ResourceName) ? states[0].Placement.ResourceName : "resource_" + resourceKey);
            foreach (var state in states)
            {
                token.ThrowIfCancellationRequested();
                DqixModelPart local = state.SourcePart;
                if (local == null || local.Positions == null || local.Positions.Count == 0 || local.Indices == null || local.Indices.Count < 3) continue;
                var indices = new List<int>();
                for (int i = 0; i + 2 < local.Indices.Count; i += 3)
                {
                    int a = local.Indices[i], b = local.Indices[i + 1], c = local.Indices[i + 2];
                    if (a < 0 || b < 0 || c < 0 || a >= local.Positions.Count || b >= local.Positions.Count || c >= local.Positions.Count) continue;
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }
                if (indices.Count < 3) continue;
                GltfPrimitive prim = new GltfPrimitive();
                prim.VertexCount = local.Positions.Count; prim.IndexCount = indices.Count;
                prim.Positions = AddPositions(local.Positions, out prim.Min, out prim.Max);
                if (local.Normals != null && local.Normals.Count == local.Positions.Count) prim.Normals = AddNormals(local.Normals);
                List<System.Numerics.Vector2> uv = state.Part.UV;
                if (uv != null && uv.Count == local.Positions.Count) prim.UVs = AddUVs(uv);
                prim.Indices = AddIndices(indices, indices.Count);
                prim.Material = BuildMaterial(state);
                mesh.Primitives.Add(prim);
            }
            if (mesh.Primitives.Count == 0) return -1;
            meshes.Add(mesh); return meshes.Count - 1;
        }

        int BuildMarkerMesh(int material)
        {
            var positions = new List<System.Numerics.Vector3> { new System.Numerics.Vector3(1, 0, 0), new System.Numerics.Vector3(-1, 0, 0), new System.Numerics.Vector3(0, 1, 0), new System.Numerics.Vector3(0, -1, 0), new System.Numerics.Vector3(0, 0, 1), new System.Numerics.Vector3(0, 0, -1) };
            var indices = new List<int> { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            GltfMesh mesh = new GltfMesh { Name = "missing_marker_octahedron" };
            GltfPrimitive prim = new GltfPrimitive { VertexCount = positions.Count, IndexCount = indices.Count, Material = material };
            prim.Positions = AddPositions(positions, out prim.Min, out prim.Max);
            prim.Indices = AddIndices(indices, indices.Count);
            mesh.Primitives.Add(prim);
            meshes.Add(mesh); return meshes.Count - 1;
        }

        int BuildCollisionMesh(DqixCollision collision, string memberName)
        {
            var positions = new List<System.Numerics.Vector3>();
            foreach (DqixCollisionTriangle triangle in collision.Triangles)
            {
                bool finite = true;
                for (int i = 0; i < 9; i++) if (Double.IsNaN(triangle.World[i]) || Double.IsInfinity(triangle.World[i])) finite = false;
                if (!finite) continue;
                for (int i = 0; i < 3; i++) positions.Add(new System.Numerics.Vector3((float)triangle.World[i * 3], (float)triangle.World[i * 3 + 1], (float)triangle.World[i * 3 + 2]));
            }
            if (positions.Count < 3) return -1;
            var indices = new List<int>(); for (int i = 0; i < positions.Count; i++) indices.Add(i);
            int material = AddFixedMaterial("collision_surface", "{\"name\":\"collision_surface\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.1,0.75,1,0.55],\"metallicFactor\":0,\"roughnessFactor\":1},\"alphaMode\":\"BLEND\",\"doubleSided\":true}");
            GltfMesh mesh = new GltfMesh { Name = "collision_" + Safe(memberName) };
            GltfPrimitive prim = new GltfPrimitive { VertexCount = positions.Count, IndexCount = indices.Count, Material = material };
            prim.Positions = AddPositions(positions, out prim.Min, out prim.Max);
            prim.Indices = AddIndices(indices, indices.Count);
            mesh.Primitives.Add(prim);
            meshes.Add(mesh); return meshes.Count - 1;
        }

        int AccumulateCollision(DqixCollision collision, Matrix3D world, ref bool any, ref double minX, ref double minY, ref double minZ, ref double maxX, ref double maxY, ref double maxZ)
        {
            int written = 0;
            foreach (DqixCollisionTriangle triangle in collision.Triangles)
            {
                bool finite = true;
                for (int i = 0; i < 9; i++) if (Double.IsNaN(triangle.World[i]) || Double.IsInfinity(triangle.World[i])) finite = false;
                if (!finite) continue;
                for (int i = 0; i < 3; i++)
                {
                    Point3D p = world.Transform(new Point3D(triangle.World[i * 3], triangle.World[i * 3 + 1], triangle.World[i * 3 + 2]));
                    if (!any) { minX = maxX = p.X; minY = maxY = p.Y; minZ = maxZ = p.Z; any = true; }
                    else { if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X; if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y; if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z; }
                }
                written++;
            }
            return written;
        }

        string BuildGltfJson(int rootIndex, int binLength)
        {
            StringBuilder j = new StringBuilder();
            j.Append("{\n");
            j.Append("  \"asset\":{\"version\":\"2.0\",\"generator\":\"DQIXAssetExplorer DqixMapGeometryExport scene export\"},\n");
            j.Append("  \"scene\":0,\n");
            j.Append("  \"scenes\":[{\"name\":\"").Append(Escape("area_" + mapId)).Append("\",\"nodes\":[").Append(rootIndex.ToString(CultureInfo.InvariantCulture)).Append("]}],\n");
            j.Append("  \"nodes\":[\n");
            for (int i = 0; i < nodes.Count; i++)
            {
                GltfNode n = nodes[i];
                j.Append("    {\"name\":\"").Append(Escape(n.Name)).Append('"');
                if (n.Translation.X != 0 || n.Translation.Y != 0 || n.Translation.Z != 0) j.Append(",\"translation\":[").Append(Num(n.Translation.X)).Append(',').Append(Num(n.Translation.Y)).Append(',').Append(Num(n.Translation.Z)).Append(']');
                if (n.HasScale) j.Append(",\"scale\":[").Append(Num(n.Scale.X)).Append(',').Append(Num(n.Scale.Y)).Append(',').Append(Num(n.Scale.Z)).Append(']');
                if (n.Mesh >= 0) j.Append(",\"mesh\":").Append(n.Mesh.ToString(CultureInfo.InvariantCulture));
                if (n.Children.Count > 0)
                {
                    j.Append(",\"children\":[");
                    for (int c = 0; c < n.Children.Count; c++) { if (c > 0) j.Append(','); j.Append(n.Children[c].ToString(CultureInfo.InvariantCulture)); }
                    j.Append(']');
                }
                if (!String.IsNullOrEmpty(n.Extras)) j.Append(",\"extras\":").Append(n.Extras);
                j.Append(i + 1 < nodes.Count ? "},\n" : "}\n");
            }
            j.Append("  ],\n  \"meshes\":[\n");
            for (int m = 0; m < meshes.Count; m++)
            {
                GltfMesh mesh = meshes[m];
                j.Append("    {\"name\":\"").Append(Escape(mesh.Name)).Append("\",\"primitives\":[\n");
                for (int p = 0; p < mesh.Primitives.Count; p++)
                {
                    GltfPrimitive prim = mesh.Primitives[p];
                    j.Append("      {\"attributes\":{\"POSITION\":").Append(prim.Positions.ToString(CultureInfo.InvariantCulture));
                    if (prim.Normals >= 0) j.Append(",\"NORMAL\":").Append(prim.Normals.ToString(CultureInfo.InvariantCulture));
                    if (prim.UVs >= 0) j.Append(",\"TEXCOORD_0\":").Append(prim.UVs.ToString(CultureInfo.InvariantCulture));
                    j.Append("},\"indices\":").Append(prim.Indices.ToString(CultureInfo.InvariantCulture)).Append(",\"material\":").Append(prim.Material.ToString(CultureInfo.InvariantCulture)).Append(",\"mode\":4}");
                    j.Append(p + 1 < mesh.Primitives.Count ? ",\n" : "\n");
                }
                j.Append("    ]}");
                j.Append(m + 1 < meshes.Count ? ",\n" : "\n");
            }
            j.Append("  ],\n  \"materials\":[\n");
            for (int i = 0; i < materials.Count; i++) { j.Append("    ").Append(materials[i]); j.Append(i + 1 < materials.Count ? ",\n" : "\n"); }
            j.Append("  ],\n  \"accessors\":[\n");
            for (int i = 0; i < accessors.Count; i++) { j.Append("    ").Append(accessors[i]); j.Append(i + 1 < accessors.Count ? ",\n" : "\n"); }
            j.Append("  ],\n  \"bufferViews\":[\n");
            for (int i = 0; i < views.Count; i++) { j.Append("    ").Append(views[i]); j.Append(i + 1 < views.Count ? ",\n" : "\n"); }
            j.Append("  ],\n  \"buffers\":[{\"uri\":\"").Append(Escape(binName)).Append("\",\"byteLength\":").Append(binLength.ToString(CultureInfo.InvariantCulture)).Append("}]");
            AppendStringArray(j, "textures", textures);
            AppendStringArray(j, "images", images);
            AppendStringArray(j, "samplers", samplers);
            j.Append("\n}\n");
            return j.ToString();
        }

        static void AppendStringArray(StringBuilder j, string name, List<string> items)
        {
            if (items == null || items.Count == 0) return;
            j.Append(",\n  \"").Append(name).Append("\":[\n");
            for (int i = 0; i < items.Count; i++) { j.Append("    ").Append(items[i]); j.Append(i + 1 < items.Count ? ",\n" : "\n"); }
            j.Append("  ]");
        }

        string BuildReportJson(bool anyCollision, double cMinX, double cMinY, double cMinZ, double cMaxX, double cMaxY, double cMaxZ, int markerCount)
        {
            StringBuilder j = new StringBuilder();
            j.Append("{\r\n");
            j.Append("  \"SchemaVersion\": 1,\r\n");
            j.Append("  \"Kind\": \"").Append(SceneKind).Append("\",\r\n");
            j.Append("  \"MapId\": \"").Append(Escape(mapId)).Append("\",\r\n");
            j.Append("  \"TimeOfDay\": ").Append(result.TimeOfDay.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            j.Append("  \"CollisionIncluded\": ").Append(includeCollision ? "true" : "false").Append(",\r\n");
            j.Append("  \"Gltf\": { \"File\": \"").Append(Escape(gltfName)).Append("\", \"Buffer\": \"").Append(Escape(binName)).Append("\", \"Nodes\": ").Append(nodes.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Meshes\": ").Append(meshes.Count.ToString(CultureInfo.InvariantCulture)).Append(", \"Materials\": ").Append(materials.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Images\": ").Append(images.Count.ToString(CultureInfo.InvariantCulture)).Append(", \"Textures\": ").Append(textures.Count.ToString(CultureInfo.InvariantCulture)).Append(" },\r\n");
            j.Append("  \"SourceArchives\": [\r\n");
            Archive(j, result.AmblPath, result.AmblSHA256); j.Append(",\r\n"); Archive(j, result.AmdjPath, result.AmdjSHA256); j.Append("\r\n  ],\r\n");
            j.Append("  \"Bounds\": {\r\n");
            j.Append("    \"Model\": { \"MinX\": ").Append(N(result.MinX)).Append(", \"MinY\": ").Append(N(result.MinY)).Append(", \"MinZ\": ").Append(N(result.MinZ)).Append(", \"MaxX\": ").Append(N(result.MaxX)).Append(", \"MaxY\": ").Append(N(result.MaxY)).Append(", \"MaxZ\": ").Append(N(result.MaxZ)).Append(" },\r\n");
            j.Append("    \"Collision\": { \"Empty\": ").Append(anyCollision ? "false" : "true").Append(", \"MinX\": ").Append(N(anyCollision ? cMinX : 0)).Append(", \"MinY\": ").Append(N(anyCollision ? cMinY : 0)).Append(", \"MinZ\": ").Append(N(anyCollision ? cMinZ : 0)).Append(", \"MaxX\": ").Append(N(anyCollision ? cMaxX : 0)).Append(", \"MaxY\": ").Append(N(anyCollision ? cMaxY : 0)).Append(", \"MaxZ\": ").Append(N(anyCollision ? cMaxZ : 0)).Append(" }\r\n  },\r\n");
            j.Append("  \"Counts\": { \"Groups\": ").Append(scene.Groups.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Placements\": ").Append(scene.Placements.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"OmittedRotations\": ").Append(scene.OmittedPlacements.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Instances\": ").Append(result.Instances.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Resources\": ").Append(result.Resources.ToString(CultureInfo.InvariantCulture))
                .Append(", \"ModelParts\": ").Append(result.ModelParts.ToString(CultureInfo.InvariantCulture))
                .Append(", \"ModelVertices\": ").Append(result.ModelVertices.ToString(CultureInfo.InvariantCulture))
                .Append(", \"ModelTriangles\": ").Append(result.ModelTriangles.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionResources\": ").Append(result.CollisionResources.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionMembers\": ").Append(collisionMeshByMember.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionNodes\": ").Append(result.SceneCollisionNodes.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionParts\": ").Append(result.CollisionParts.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionVertices\": ").Append(result.CollisionVertices.ToString(CultureInfo.InvariantCulture))
                .Append(", \"CollisionTriangles\": ").Append(result.CollisionTriangles.ToString(CultureInfo.InvariantCulture))
                .Append(", \"MissingComponents\": ").Append(missingEntries.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"MissingMarkers\": ").Append(markerCount.ToString(CultureInfo.InvariantCulture))
                .Append(", \"MissingResources\": ").Append(result.MissingResources.ToString(CultureInfo.InvariantCulture))
                .Append(", \"OmittedPlacements\": ").Append(result.OmittedPlacements.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Nodes\": ").Append(nodes.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Meshes\": ").Append(meshes.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Materials\": ").Append(materials.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Images\": ").Append(images.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Textures\": ").Append(textures.Count.ToString(CultureInfo.InvariantCulture))
                .Append(", \"Triangles\": ").Append(result.ModelTriangles.ToString(CultureInfo.InvariantCulture)).Append(" },\r\n");
            j.Append("  \"Groups\": [\r\n");
            for (int i = 0; i < scene.Groups.Count; i++)
            {
                var g = scene.Groups[i];
                j.Append("    { \"Name\": \"").Append(Escape(g.Name)).Append("\", \"X\": ").Append(N(g.Position.X)).Append(", \"Y\": ").Append(N(g.Position.Y)).Append(", \"Z\": ").Append(N(g.Position.Z)).Append(" }").Append(i + 1 < scene.Groups.Count ? ",\r\n" : "\r\n");
            }
            j.Append("  ],\r\n  \"Missing\": [\r\n");
            for (int i = 0; i < missingEntries.Count; i++)
            {
                MissingEntry m = missingEntries[i];
                j.Append("    { \"Kind\": \"").Append(Escape(m.Kind)).Append("\", \"Name\": \"").Append(Escape(m.Name)).Append("\", \"Model\": \"").Append(Escape(m.Model)).Append("\", \"Material\": \"").Append(Escape(m.Material)).Append("\", \"Texture\": \"").Append(Escape(m.Texture)).Append("\", \"PlacementKey\": ").Append(m.PlacementKey.ToString(CultureInfo.InvariantCulture)).Append(", \"Marker\": ").Append(m.Marker ? "true" : "false").Append(", \"World\": [").Append(N(m.WorldPosition.X)).Append(", ").Append(N(m.WorldPosition.Y)).Append(", ").Append(N(m.WorldPosition.Z)).Append("], \"Detail\": \"").Append(Escape(m.Detail)).Append("\" }").Append(i + 1 < missingEntries.Count ? ",\r\n" : "\r\n");
            }
            j.Append("  ],\r\n  \"Collisions\": [\r\n");
            for (int i = 0; i < reportCollisions.Count; i++) j.Append("    ").Append(reportCollisions[i]).Append(i + 1 < reportCollisions.Count ? ",\r\n" : "\r\n");
            j.Append("  ],\r\n  \"TextureSources\": [\r\n");
            for (int i = 0; i < reportTextureSources.Count; i++) j.Append("    ").Append(reportTextureSources[i]).Append(i + 1 < reportTextureSources.Count ? ",\r\n" : "\r\n");
            j.Append("  ],\r\n  \"Notes\": [\r\n");
            j.Append("    \"Assembled environment from the area's .ambl/.amdj: root node area_<id> -> group_<BMBL 0x65 group> -> placement node p<key>_<resource> (local translation/scale from BMDJ 0x6F; parent chain preserved) -> model mesh + placed collision.\",\r\n");
            j.Append("    \"Textures use the verified zone-chain donor order: the model's own TEX0, then the area's stored .nsbtx banks in reverse archive index order (first donor carrying the stored name wins). TextureSources names the donor for every model/material.\",\r\n");
            j.Append("    \"Scene is evaluated at frame 0 of the exported day phase (the explicit selection, or the first day phase that draws geometry for the headless default); placement nodes hidden at that time of day are present with extras.visibleAtTimeOfDay=false. Skeletal, pattern, UV and material tracks are sampled at frame 0.\",\r\n");
            j.Append("    \"Nonzero placement rotations are not applied (convention not proven); those placements are omitted and named with a Missing marker using declared translation only. BCFG package/event state is not evaluated.\",\r\n");
            j.Append("    \"Collision .col2 members are local model space and are placed by the 0x6F collision instance or the M-stem instance-name rule (docs/specs/map-extent.md). Unplaced or unreferenced collision is written explicitly at the origin with no guessed position.\",\r\n");
            j.Append("    \"Missing markers are magenta octahedrons under the Missing group, radius ").Append(N(markerRadius)).Append(" scene units (1% of model bounds diagonal, clamped 0.15 to 2.0). Missing textures use a magenta MISSING_TEXTURE_ material.\"\r\n");
            j.Append("  ]\r\n}\r\n");
            return j.ToString();
        }
    }

    // Chooses the day phase explicitly when requested (0..3) or picks the first phase that draws
    // model geometry for a headless default. The phase used is returned to the caller and recorded
    // in the Result/report, so a headless build and a UI selection can never silently disagree.
    internal static List<DqixModelPart> SelectPlaced(DqixAreaScenes.Scene scene, int? requestedTimeOfDay, out int usedPhase)
    {
        if (requestedTimeOfDay.HasValue)
        {
            int phase = requestedTimeOfDay.Value;
            if (phase < 0 || phase > 3) throw new ArgumentOutOfRangeException("timeOfDay", "Day phase must be 0, 1, 2 or 3.");
            List<DqixModelPart> candidate = scene.Evaluate(phase, 0);
            bool visible = false;
            foreach (DqixModelPart part in candidate)
                if (part != null && part.Positions != null && part.Positions.Count > 0 && part.Indices != null && part.Indices.Count >= 3) { visible = true; break; }
            if (!visible) throw new InvalidDataException("The map decoded no visible model geometry at day phase " + phase.ToString(CultureInfo.InvariantCulture) + ".");
            usedPhase = phase;
            return candidate;
        }
        for (int phase = 0; phase < 4; phase++)
        {
            List<DqixModelPart> candidate = scene.Evaluate(phase, 0);
            foreach (DqixModelPart part in candidate)
                if (part != null && part.Positions != null && part.Positions.Count > 0 && part.Indices != null && part.Indices.Count >= 3) { usedPhase = phase; return candidate; }
        }
        throw new InvalidDataException("The map decoded no visible model geometry in any day phase (" + scene.States.Count +
            " state(s), inst=" + scene.Instances + ", flags=" + String.Join(",", scene.States.Take(4).Select(s => s.Flags.ToString(CultureInfo.InvariantCulture))) + ").");
    }

    static bool ValidName(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 64) return false;
        foreach (char c in value) if (!Char.IsLetterOrDigit(c) && c != '_' && c != '-') return false;
        return true;
    }

    static void WriteObj(string path, List<DqixModelPart> parts, CancellationToken token, bool allowEmpty,
        string mtlFileName, Dictionary<DqixModelPart, string> materialNames,
        out int writtenParts, out int vertices, out int triangles, out double minX, out double minY, out double minZ, out double maxX, out double maxY, out double maxZ)
    {
        writtenParts = 0; vertices = 0; triangles = 0;
        minX = minY = minZ = 0; maxX = maxY = maxZ = 0;
        bool any = false;
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX map geometry. Positions are the decoded scene positions; no unit or axis change is applied.\r\n");
        if (!String.IsNullOrEmpty(mtlFileName)) text.Append("mtllib ").Append(mtlFileName).Append("\r\n");
        // OBJ vertex and texture-coordinate index lists are separate; a part without UVs does
        // not add vt entries, so the face writer keeps one base counter for each list.
        int baseVertex = 0, baseVt = 0;
        foreach (DqixModelPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            if (part == null || part.Positions == null || part.Positions.Count == 0 || part.Indices == null || part.Indices.Count < 3) continue;
            int count = part.Positions.Count;
            text.Append("o ").Append(Safe(part.ModelName)).Append('_').Append(writtenParts.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            string materialName; if (materialNames != null && part != null && materialNames.TryGetValue(part, out materialName)) text.Append("usemtl ").Append(materialName).Append("\r\n");
            foreach (System.Numerics.Vector3 p in part.Positions)
            {
                text.Append("v ").Append(N(p.X)).Append(' ').Append(N(p.Y)).Append(' ').Append(N(p.Z)).Append("\r\n");
                if (!any) { minX = maxX = p.X; minY = maxY = p.Y; minZ = maxZ = p.Z; any = true; }
                else
                {
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                    if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                }
            }
            bool uv = part.UV != null && part.UV.Count == count;
            if (uv) foreach (System.Numerics.Vector2 t in part.UV) text.Append("vt ").Append(N(t.X)).Append(' ').Append(N(1 - t.Y)).Append("\r\n");
            for (int i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                int a = part.Indices[i], b = part.Indices[i + 1], c = part.Indices[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count) continue;
                text.Append("f ");
                text.Append(Index(baseVertex + a, baseVt + a, uv)).Append(' ').Append(Index(baseVertex + b, baseVt + b, uv)).Append(' ').Append(Index(baseVertex + c, baseVt + c, uv)).Append("\r\n");
                triangles++;
            }
            baseVertex += count;
            if (uv) baseVt += count;
            vertices += count;
            writtenParts++;
        }
        if (writtenParts == 0)
        {
            if (!allowEmpty) throw new InvalidDataException("The map decoded no geometry to write (" + parts.Count + " part(s)).");
            text.Append("# The collision layer is off in the Maps panel, or the area holds no .col2 file.\r\n");
            text.Append("# No model geometry is written here in either case.\r\n");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false, true));
    }

    // One OBJ for every placed collision instance of the area's .col2 members. The .col2 mesh is
    // local model space; each instance is transformed by its DqixAreaScenes collision world matrix
    // (the 0x6F placement that references the collision record, or the matching M-stem instance).
    static void WriteCollisionObj(string path, DqixAreaScenes.Scene scene, bool includeCollision, CancellationToken token,
        out int writtenParts, out int vertices, out int triangles, out double minX, out double minY, out double minZ,
        out double maxX, out double maxY, out double maxZ)
    {
        writtenParts = 0; vertices = 0; triangles = 0;
        minX = minY = minZ = Double.MaxValue; maxX = maxY = maxZ = Double.MinValue;
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX area collision surface, read from the area's .col2 members.\r\n");
        text.Append("# Vertices are placed by the DqixAreaScenes collision hierarchy (docs/specs/map-extent.md).\r\n");
        if (!includeCollision)
        {
            text.Append("# The collision layer is off (map geometry export toggle). No collision geometry is written.\r\n");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false, true));
            minX = minY = minZ = maxX = maxY = maxZ = 0; return;
        }
        var members = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (!String.IsNullOrEmpty(scene.AmdjPath) && File.Exists(scene.AmdjPath))
        {
            DqixArchiveView archive = DqixArchiveView.Read(File.ReadAllBytes(scene.AmdjPath), scene.AmdjPath);
            foreach (DqixArchiveMember member in archive.MemberList)
            {
                string name = member.Name ?? "";
                if (name.IndexOf(".col2", StringComparison.OrdinalIgnoreCase) < 0) continue;
                members[name] = member.Data;
            }
        }
        bool any = false;
        foreach (DqixAreaScenes.CollisionInfo info in scene.Collisions)
        {
            token.ThrowIfCancellationRequested();
            byte[] data; if (!members.TryGetValue(info.MemberName, out data)) continue;
            DqixCollision collision;
            try { collision = DqixCollision.Read(data, scene.AmdjPath + " > " + info.MemberName); }
            catch (InvalidDataException) { continue; }
            if (collision.Triangles.Count == 0) continue;
            if (!String.IsNullOrEmpty(info.Group)) text.Append("g ").Append(Safe(info.Group)).Append("\r\n");
            text.Append("o ").Append(Safe(info.Name)).Append("_p").Append(info.PlacementKey.ToString(CultureInfo.InvariantCulture)).Append(info.Unplaced ? "_unplaced" : "").Append("\r\n");
            int start = vertices;
            int written = 0;
            foreach (DqixCollisionTriangle triangle in collision.Triangles)
            {
                token.ThrowIfCancellationRequested();
                bool finite = true;
                for (int i = 0; i < 9; i++) if (Double.IsNaN(triangle.World[i]) || Double.IsInfinity(triangle.World[i])) finite = false;
                if (!finite) continue;
                for (int i = 0; i < 3; i++)
                {
                    Point3D world = info.World.Transform(new Point3D(triangle.World[i * 3], triangle.World[i * 3 + 1], triangle.World[i * 3 + 2]));
                    text.Append("v ").Append(N(world.X)).Append(' ').Append(N(world.Y)).Append(' ').Append(N(world.Z)).Append("\r\n");
                    if (!any) { minX = maxX = world.X; minY = maxY = world.Y; minZ = maxZ = world.Z; any = true; }
                    else
                    {
                        if (world.X < minX) minX = world.X; if (world.X > maxX) maxX = world.X;
                        if (world.Y < minY) minY = world.Y; if (world.Y > maxY) maxY = world.Y;
                        if (world.Z < minZ) minZ = world.Z; if (world.Z > maxZ) maxZ = world.Z;
                    }
                }
                vertices += 3;
                written++;
            }
            for (int t = 0; t < written; t++)
            {
                int b = start + t * 3 + 1;
                text.Append("f ").Append(b.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append((b + 1).ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append((b + 2).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }
            triangles += written;
            if (written > 0) writtenParts++;
        }
        if (writtenParts == 0)
        {
            minX = minY = minZ = maxX = maxY = maxZ = 0;
            text.Append("# This area holds no placed readable .col2 collision surface.\r\n");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false, true));
    }

    // Writes <mapId>.model.mtl and images/*.png for the placed OBJ. Textures are the exact PNGs the
    // scene preview bound (verified zone-chain donor order); flat colours and missing-texture parts
    // become Kd-only materials (missing textures are magenta, matching the glTF scene exporter).
    static Dictionary<DqixModelPart, string> WriteObjMaterials(string destination, string mapId, DqixAreaScenes.Scene scene,
        List<DqixModelPart> parts, CancellationToken token, out string mtlPath, out int imageCount)
    {
        var stateByPart = new Dictionary<DqixModelPart, DqixAreaScenes.PartState>();
        foreach (var state in scene.States) if (state.Part != null && !stateByPart.ContainsKey(state.Part)) stateByPart[state.Part] = state;
        var names = new Dictionary<DqixModelPart, string>();
        var byKey = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var imageNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var alphaStats = new Dictionary<string, string>(StringComparer.Ordinal);
        var definitions = new List<string>();
        string imageDir = Path.Combine(destination, "images"); bool madeImageDir = false;
        imageCount = 0;
        foreach (DqixModelPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            if (part == null) continue;
            DqixAreaScenes.PartState state; stateByPart.TryGetValue(part, out state);
            string baseName = Safe(part.ModelName) + "_" + Safe(part.MaterialName);
            DqixAreaScenes.MaterialFrame rest = state == null ? null : state.Rest;
            string mapLine = null; string kindKey;
            bool flatColor = part.HasFlatColor;
            bool hasTexture = !flatColor && rest != null && part.TexturePath != null && File.Exists(part.TexturePath);
            bool missingTexture = !flatColor && !hasTexture;
            bool anyAlpha = false, partialAlpha = false, zeroAlpha = false;
            if (flatColor) kindKey = "flat|" + part.FlatR + "," + part.FlatG + "," + part.FlatB;
            else if (hasTexture)
            {
                byte[] png = File.ReadAllBytes(part.TexturePath);
                string hash; using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "");
                kindKey = "tex|" + hash;
                string stats;
                if (!alphaStats.TryGetValue(hash, out stats))
                {
                    DqixExportMaterialAlpha.TextureFileStats(part.TexturePath, out anyAlpha, out partialAlpha, out zeroAlpha);
                    stats = (anyAlpha ? "1" : "0") + (partialAlpha ? "1" : "0") + (zeroAlpha ? "1" : "0");
                    alphaStats[hash] = stats;
                }
                else { anyAlpha = stats[0] == '1'; partialAlpha = stats[1] == '1'; zeroAlpha = stats[2] == '1'; }
                string fileName;
                if (!imageNames.TryGetValue(hash, out fileName))
                {
                    if (!madeImageDir) { Directory.CreateDirectory(imageDir); madeImageDir = true; }
                    string stem = baseName; fileName = stem + ".png"; int suffix = 1;
                    while (File.Exists(Path.Combine(imageDir, fileName))) fileName = stem + "_" + (suffix++).ToString(CultureInfo.InvariantCulture) + ".png";
                    File.WriteAllBytes(Path.Combine(imageDir, fileName), png);
                    imageNames[hash] = fileName; imageCount++;
                }
                mapLine = "images/" + fileName;
            }
            else kindKey = "missing|" + (state == null || state.MissingTexture == null ? "" : state.MissingTexture);
            bool evidence = part.HasAlpha || part.NativeAlpha < 31;
            double factor;
            DqixExportAlphaMode mode = DqixExportMaterialAlpha.Classify(missingTexture, flatColor, part.NativeAlpha, evidence,
                anyAlpha, partialAlpha, zeroAlpha, false, out factor);
            string factorText = factor.ToString("0.######", CultureInfo.InvariantCulture);
            bool mapD = hasTexture && (mode == DqixExportAlphaMode.Mask || (mode == DqixExportAlphaMode.Blend && factor > 0 && (partialAlpha || zeroAlpha)));
            string key = baseName + "|" + kindKey + "|" + mode + "|" + factorText + "|" + (mapD ? "mapd" : "");
            string mtlName;
            if (!byKey.TryGetValue(key, out mtlName))
            {
                mtlName = baseName; int n = 1;
                while (used.Contains(mtlName)) mtlName = baseName + "_" + (n++).ToString(CultureInfo.InvariantCulture);
                used.Add(mtlName); byKey[key] = mtlName;
                StringBuilder def = new StringBuilder();
                def.Append("newmtl ").Append(mtlName).Append("\r\nKa 0.2 0.2 0.2\r\n");
                if (flatColor) def.Append("Kd ").Append(Ratio(part.FlatR)).Append(' ').Append(Ratio(part.FlatG)).Append(' ').Append(Ratio(part.FlatB)).Append("\r\n");
                else if (mapLine != null) def.Append("Kd 1 1 1\r\nmap_Kd ").Append(mapLine).Append("\r\n");
                else def.Append("Kd 1 0 1\r\n");
                if (mode != DqixExportAlphaMode.Opaque) def.Append("d ").Append(factorText).Append("\r\n");
                if (mapD && mapLine != null) def.Append("map_d ").Append(mapLine).Append("\r\n");
                def.Append("illum 1\r\n");
                definitions.Add(def.ToString());
            }
            names[part] = mtlName;
        }
        mtlPath = Path.Combine(destination, mapId + ".model.mtl");
        StringBuilder mtl = new StringBuilder();
        mtl.Append("# DQIX map geometry materials. Images are the scene preview's bound textures.\r\n");
        foreach (string def in definitions) mtl.Append(def).Append("\r\n");
        File.WriteAllText(mtlPath, mtl.ToString(), new UTF8Encoding(false, true));
        return names;
    }

    static string Index(int zeroBasedVertex, int zeroBasedVt, bool withTexture)
    {
        string value = (zeroBasedVertex + 1).ToString(CultureInfo.InvariantCulture);
        return withTexture ? value + "/" + (zeroBasedVt + 1).ToString(CultureInfo.InvariantCulture) : value;
    }

    static string N(double value)
    {
        if (Double.IsNaN(value) || Double.IsInfinity(value)) throw new InvalidDataException("A geometry value is not finite.");
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    static string Safe(string value)
    {
        if (String.IsNullOrEmpty(value)) return "part";
        StringBuilder text = new StringBuilder();
        foreach (char c in value) text.Append(Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' ? c : '_');
        return text.ToString();
    }

    static string Report(Result r, double cMinX, double cMinY, double cMinZ, double cMaxX, double cMaxY, double cMaxZ)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\r\n");
        json.Append("  \"SchemaVersion\": ").Append(SchemaVersion.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("  \"Kind\": \"").Append(Kind).Append("\",\r\n");
        json.Append("  \"MapId\": \"").Append(r.MapId).Append("\",\r\n");
        json.Append("  \"GeometryScope\": \"").Append(r.CollisionTriangles > 0 ? "model-and-collision" : "model-only").Append("\",\r\n");
        json.Append("  \"CollisionDecoded\": ").Append(r.CollisionTriangles > 0 ? "true" : "false").Append(",\r\n");
        json.Append("  \"Note\": \"Model geometry is the placed scene models decoded from the .ambl and .amdj. The collision layer is the area's own .col2 resources, read as 28-byte triangle records by DqixCollision and written as a second OBJ. The Maps panel toggle turns that layer off; the file then says so.\",\r\n");
        json.Append("  \"TimeOfDay\": ").Append(r.TimeOfDay.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("  \"SourceArchives\": [\r\n");
        Archive(json, r.AmblPath, r.AmblSHA256);
        json.Append(",\r\n");
        Archive(json, r.AmdjPath, r.AmdjSHA256);
        json.Append("\r\n  ],\r\n");
        Section(json, "Model", r.ModelPath, r.ModelParts, r.ModelVertices, r.ModelTriangles, r.MinX, r.MinY, r.MinZ, r.MaxX, r.MaxY, r.MaxZ, Path.GetFileName(r.ModelMtlPath), r.ImageCount);
        json.Append(",\r\n");
        Section(json, "Collision", r.CollisionPath, r.CollisionParts, r.CollisionVertices, r.CollisionTriangles, cMinX, cMinY, cMinZ, cMaxX, cMaxY, cMaxZ);
        json.Append(",\r\n");
        json.Append("  \"Counts\": { \"Instances\": ").Append(r.Instances.ToString(CultureInfo.InvariantCulture))
            .Append(", \"Resources\": ").Append(r.Resources.ToString(CultureInfo.InvariantCulture))
            .Append(", \"CollisionResources\": ").Append(r.CollisionResources.ToString(CultureInfo.InvariantCulture))
            .Append(", \"MissingResources\": ").Append(r.MissingResources.ToString(CultureInfo.InvariantCulture))
            .Append(", \"OmittedPlacements\": ").Append(r.OmittedPlacements.ToString(CultureInfo.InvariantCulture)).Append(" }\r\n");
        json.Append("}\r\n");
        return json.ToString();
    }

    static void Archive(StringBuilder json, string path, string hash)
    {
        json.Append("    { \"Path\": \"").Append(Escape(path)).Append("\", \"SHA256\": \"").Append(hash).Append("\" }");
    }

    static void Section(StringBuilder json, string name, string path, int parts, int vertices, int triangles,
        double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
    { Section(json, name, path, parts, vertices, triangles, minX, minY, minZ, maxX, maxY, maxZ, null, -1); }
    static void Section(StringBuilder json, string name, string path, int parts, int vertices, int triangles,
        double minX, double minY, double minZ, double maxX, double maxY, double maxZ, string materialFile, int images)
    {
        json.Append("  \"").Append(name).Append("\": {\r\n");
        json.Append("    \"File\": \"").Append(Escape(Path.GetFileName(path))).Append("\",\r\n");
        if (!String.IsNullOrEmpty(materialFile)) json.Append("    \"MaterialFile\": \"").Append(Escape(materialFile)).Append("\",\r\n    \"Images\": ").Append(images.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Parts\": ").Append(parts.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Vertices\": ").Append(vertices.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Triangles\": ").Append(triangles.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Bounds\": { \"MinX\": ").Append(N(minX)).Append(", \"MinY\": ").Append(N(minY)).Append(", \"MinZ\": ").Append(N(minZ))
            .Append(", \"MaxX\": ").Append(N(maxX)).Append(", \"MaxY\": ").Append(N(maxY)).Append(", \"MaxZ\": ").Append(N(maxZ)).Append(" }\r\n");
        json.Append("  }");
    }

    static string Ratio(double value)
    {
        double r = value / 255.0; if (r < 0) r = 0; if (r > 1) r = 1;
        return r.ToString("0.######", CultureInfo.InvariantCulture);
    }

    static string Alpha(DqixModelPart part)
    {
        double a = part.NativeAlpha >= 31 ? 1.0 : Math.Max(0.0, Math.Min(1.0, part.NativeAlpha / 31.0));
        return a.ToString("0.######", CultureInfo.InvariantCulture);
    }

    static string Num(double value)
    {
        if (Double.IsNaN(value) || Double.IsInfinity(value)) throw new InvalidDataException("A scene value is not finite.");
        return value.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    static string Escape(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        StringBuilder text = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            if (c == '\\') text.Append("\\\\");
            else if (c == '"') text.Append("\\\"");
            else if (c < 32) text.Append(' ');
            else text.Append(c);
        }
        return text.ToString();
    }
}
