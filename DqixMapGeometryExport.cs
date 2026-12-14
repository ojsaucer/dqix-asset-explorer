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
        public int ModelParts, ModelVertices, ModelTriangles, CollisionParts, CollisionVertices, CollisionTriangles;
        public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public string AmblPath, AmdjPath, AmblSHA256, AmdjSHA256;
        public int Instances, Resources, CollisionResources, MissingResources, OmittedPlacements;
        public int TimeOfDay;
    }

    /// <summary>Exports one map. The destination must not already hold the same files.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token)
    {
        return Export(options, mapId, destinationDirectory, token, true);
    }

    /// <summary>Exports one map, with or without the collision layer the Maps panel toggles.</summary>
    public static Result Export(DqixModelOptions options, string mapId, string destinationDirectory, CancellationToken token, bool includeCollision)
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
        using (DqixAreaScenes.Scene scene = DqixAreaScenes.Load(options, mapId, token, null))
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

            // A scene hides whole groups for some day phases. Take the first phase that draws
            // geometry, and record which one, so the counts can be reproduced.
            List<DqixModelPart> placed = null;
            for (int timeOfDay = 0; timeOfDay < 4 && placed == null; timeOfDay++)
            {
                List<DqixModelPart> candidate = scene.Evaluate(timeOfDay, 0);
                foreach (DqixModelPart part in candidate)
                    if (part != null && part.Positions != null && part.Positions.Count > 0 && part.Indices != null && part.Indices.Count >= 3) { placed = candidate; result.TimeOfDay = timeOfDay; break; }
            }
            if (placed == null)
                throw new InvalidDataException("The map decoded no visible model geometry in any day phase (" + scene.States.Count +
                    " state(s), inst=" + scene.Instances + ", flags=" + String.Join(",", scene.States.Take(4).Select(s => s.Flags.ToString(CultureInfo.InvariantCulture))) + ").");
            WriteObj(result.ModelPath, placed, token, false, out result.ModelParts, out result.ModelVertices, out result.ModelTriangles, out result.MinX, out result.MinY, out result.MinZ, out result.MaxX, out result.MaxY, out result.MaxZ);
            double cMinX, cMinY, cMinZ, cMaxX, cMaxY, cMaxZ;
            // The collision layer is the area's own .col2 resources, read by DqixCollision. The toggle
            // turns that layer off; the file then says so and never repeats the model geometry.
            if (includeCollision)
                WriteCollisionObj(result.CollisionPath, Path.GetDirectoryName(scene.AmblPath), mapId, token,
                    out result.CollisionParts, out result.CollisionVertices, out result.CollisionTriangles,
                    out cMinX, out cMinY, out cMinZ, out cMaxX, out cMaxY, out cMaxZ);
            else
                WriteObj(result.CollisionPath, new List<DqixModelPart>(), token, true,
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

    static bool ValidName(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 64) return false;
        foreach (char c in value) if (!Char.IsLetterOrDigit(c) && c != '_' && c != '-') return false;
        return true;
    }

    static void WriteObj(string path, List<DqixModelPart> parts, CancellationToken token, bool allowEmpty,
        out int writtenParts, out int vertices, out int triangles, out double minX, out double minY, out double minZ, out double maxX, out double maxY, out double maxZ)
    {
        writtenParts = 0; vertices = 0; triangles = 0;
        minX = minY = minZ = 0; maxX = maxY = maxZ = 0;
        bool any = false;
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX map geometry. Positions are the decoded scene positions; no unit or axis change is applied.\r\n");
        int offset = 0;
        foreach (DqixModelPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            if (part == null || part.Positions == null || part.Positions.Count == 0 || part.Indices == null || part.Indices.Count < 3) continue;
            int count = part.Positions.Count - part.Positions.Count % 1;
            text.Append("o ").Append(Safe(part.ModelName)).Append('_').Append(writtenParts.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (Point3D p in part.Positions)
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
            if (uv) foreach (Point t in part.UV) text.Append("vt ").Append(N(t.X)).Append(' ').Append(N(1 - t.Y)).Append("\r\n");
            for (int i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                int a = part.Indices[i], b = part.Indices[i + 1], c = part.Indices[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count) continue;
                text.Append("f ");
                text.Append(Index(offset + a, uv)).Append(' ').Append(Index(offset + b, uv)).Append(' ').Append(Index(offset + c, uv)).Append("\r\n");
                triangles++;
            }
            offset += count;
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

    // One OBJ for every .col2 member of the area's .amdj archive. Each member becomes its own object
    // group, and the vertices are the reader's world-space triangles, so the file carries real
    // collision geometry from the same archive that names it.
    static void WriteCollisionObj(string path, string folder, string mapId, CancellationToken token,
        out int writtenParts, out int vertices, out int triangles, out double minX, out double minY, out double minZ,
        out double maxX, out double maxY, out double maxZ)
    {
        writtenParts = 0; vertices = 0; triangles = 0;
        minX = minY = minZ = Double.MaxValue; maxX = maxY = maxZ = Double.MinValue;
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX area collision surface, read from the area's .col2 members.\r\n");
        text.Append("# Units follow DqixCollision.Unit: vertex * 2^shift / 4096.\r\n");
        if (!String.IsNullOrEmpty(folder) && !String.IsNullOrEmpty(mapId))
        {
            string amdj = Path.Combine(folder, mapId + ".amdj");
            if (!File.Exists(amdj)) amdj = Path.Combine(folder, mapId + ".AMDJ");
            if (File.Exists(amdj))
            {
                DqixArchiveView archive = DqixArchiveView.Read(File.ReadAllBytes(amdj), amdj);
                foreach (DqixArchiveMember member in archive.MemberList)
                {
                    token.ThrowIfCancellationRequested();
                    string name = member.Name ?? "";
                    if (name.IndexOf(".col2", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    DqixCollision collision;
                    try { collision = DqixCollision.Read(member.Data, amdj + " > " + name); }
                    catch (InvalidDataException) { continue; }
                    if (collision.Triangles.Count == 0) continue;
                    text.Append("o ").Append(Safe(Path.GetFileNameWithoutExtension(name))).Append("\r\n");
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
                        double x = triangle.World[i * 3], y = triangle.World[i * 3 + 1], z = triangle.World[i * 3 + 2];
                        text.Append("v ").Append(N(x)).Append(' ').Append(N(y)).Append(' ').Append(N(z)).Append("\r\n");
                        if (x < minX) minX = x; if (y < minY) minY = y; if (z < minZ) minZ = z;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y; if (z > maxZ) maxZ = z;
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
            }
        }
        if (writtenParts == 0)
        {
            minX = minY = minZ = maxX = maxY = maxZ = 0;
            text.Append("# This area holds no readable .col2 collision surface.\r\n");
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false, true));
    }

    static string Index(int zeroBased, bool withTexture)
    {
        string value = (zeroBased + 1).ToString(CultureInfo.InvariantCulture);
        return withTexture ? value + "/" + value : value;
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
        Section(json, "Model", r.ModelPath, r.ModelParts, r.ModelVertices, r.ModelTriangles, r.MinX, r.MinY, r.MinZ, r.MaxX, r.MaxY, r.MaxZ);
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
    {
        json.Append("  \"").Append(name).Append("\": {\r\n");
        json.Append("    \"File\": \"").Append(Escape(Path.GetFileName(path))).Append("\",\r\n");
        json.Append("    \"Parts\": ").Append(parts.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Vertices\": ").Append(vertices.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Triangles\": ").Append(triangles.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
        json.Append("    \"Bounds\": { \"MinX\": ").Append(N(minX)).Append(", \"MinY\": ").Append(N(minY)).Append(", \"MinZ\": ").Append(N(minZ))
            .Append(", \"MaxX\": ").Append(N(maxX)).Append(", \"MaxY\": ").Append(N(maxY)).Append(", \"MaxZ\": ").Append(N(maxZ)).Append(" }\r\n");
        json.Append("  }");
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
