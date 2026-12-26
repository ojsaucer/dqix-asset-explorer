using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Windows.Media.Media3D;
using System.Xml.Linq;

// Converter-manifest member registry for Stage 0. It reads the same per-member converter
// rows the explicit mesh provider uses, keeps the member hash and native NSBMD member path
// next to the converted DAE path, and falls back to manifest-relative paths when the
// absolute outputDirectory recorded by the converter pass is not present on this machine.
public sealed class DqixPlayerStage0Sources
{
    public sealed class Member
    {
        public string Archive = "";
        public string ArchiveSHA256 = "";
        public string MemberName = "";
        public string MemberSHA256 = "";
        public string DaePath = "";
        public string NativePath = "";
    }

    public readonly Dictionary<string, Member> Members = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> ManifestPaths = new List<string>();
    public string WeaponPositionPath = "";

    public static DqixPlayerStage0Sources Load(IList<string> manifestPaths, string weaponPositionPath)
    {
        DqixPlayerStage0Sources sources = new DqixPlayerStage0Sources();
        sources.WeaponPositionPath = weaponPositionPath ?? "";
        JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        if (manifestPaths == null) return sources;
        foreach (string manifestPath in manifestPaths)
        {
            if (String.IsNullOrEmpty(manifestPath) || !File.Exists(manifestPath)) continue;
            object parsed = serializer.DeserializeObject(File.ReadAllText(manifestPath));
            object[] rows = null;
            Dictionary<string, object> root = parsed as Dictionary<string, object>;
            if (root != null)
            {
                object raw;
                if (!root.TryGetValue("rows", out raw) || !(raw is object[])) throw new InvalidDataException("Mesh manifest rows are missing: " + manifestPath);
                rows = (object[])raw;
            }
            else rows = parsed as object[];
            if (rows == null) throw new InvalidDataException("Mesh manifest is neither an object nor an array: " + manifestPath);
            string manifestDir = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
            bool addedAny = false;
            foreach (object item in rows)
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null) continue;
                string memberName = Value(row, "memberName");
                if (memberName.Length == 0) memberName = Value(row, "member");
                string memberHash = Value(row, "memberSHA256");
                if (memberHash.Length == 0) memberHash = Value(row, "sourceMemberSHA256");
                if (memberName.Length == 0 || memberHash.Length == 0) continue;
                // The viewer passes the full v2 manifests first; the first row for a member wins.
                if (sources.Members.ContainsKey(memberName)) continue;
                string archive = Value(row, "archive");
                string archiveHash = Value(row, "archiveSHA256");
                string prefix = archiveHash.Length >= 16 ? archiveHash.Substring(0, 16) : "";
                string stem = Path.GetFileNameWithoutExtension(memberName);
                string outputDir = Value(row, "outputDirectory");
                string dae = outputDir.Length == 0 ? "" : Path.Combine(outputDir, stem + ".dae");
                if (dae.Length == 0 || !File.Exists(dae))
                {
                    string local = prefix.Length == 0 ? "" : Path.Combine(manifestDir, "dae", prefix + "-" + stem, stem + ".dae");
                    if (local.Length > 0 && File.Exists(local)) dae = local;
                    else if (dae.Length == 0)
                    {
                        string flat = Path.Combine(manifestDir, stem + ".dae");
                        if (File.Exists(flat)) dae = flat;
                    }
                }
                string native = "";
                if (prefix.Length > 0)
                {
                    string localMember = Path.Combine(manifestDir, "members", prefix + "-" + memberName);
                    if (File.Exists(localMember)) native = localMember;
                }
                if (native.Length == 0)
                {
                    string sourcePath = Value(row, "sourcePath");
                    if (sourcePath.Length > 0 && File.Exists(sourcePath)) native = sourcePath;
                }
                DqixPlayerStage0Sources.Member member = new DqixPlayerStage0Sources.Member
                {
                    Archive = archive,
                    ArchiveSHA256 = archiveHash,
                    MemberName = memberName,
                    MemberSHA256 = memberHash,
                    DaePath = dae,
                    NativePath = native
                };
                sources.Members[memberName] = member;
                addedAny = true;
            }
            if (addedAny || rows.Length == 0) sources.ManifestPaths.Add(manifestPath);
        }
        return sources;
    }

    static string Value(Dictionary<string, object> row, string key)
    {
        object value;
        return row.TryGetValue(key, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
    }

    public Member Require(string memberName)
    {
        Member member;
        if (String.IsNullOrEmpty(memberName) || !Members.TryGetValue(memberName, out member))
            throw new InvalidOperationException("Stage 0 member " + (memberName ?? "(none)") + " is not in the loaded converter manifests.");
        return member;
    }

    public DqixExplicitMeshProvider CreateProvider()
    {
        DqixExplicitMeshProvider provider = new DqixExplicitMeshProvider();
        foreach (Member member in Members.Values)
        {
            if (String.IsNullOrEmpty(member.DaePath) || !File.Exists(member.DaePath)) continue;
            provider.RegisterResource(member.MemberName, member.MemberSHA256, member.DaePath);
        }
        return provider;
    }

    public DqixModelMesh Resolve(DqixExplicitMeshProvider provider, string memberName, CancellationToken token)
    {
        if (provider == null) throw new ArgumentNullException("provider");
        Member member = Require(memberName);
        if (String.IsNullOrEmpty(member.DaePath) || !File.Exists(member.DaePath))
            throw new FileNotFoundException("Stage 0 converted DAE is missing for " + memberName + ".", member.DaePath ?? "");
        DqixEquipmentInventoryRow row = new DqixEquipmentInventoryRow
        {
            RowId = "stage0:" + member.MemberName,
            ResourcePath = member.MemberName,
            SourceHash = member.MemberSHA256,
            Compatibility = "yes",
            ThreeDStatus = "3d-compatible",
            Slot = "stage0"
        };
        DqixModelMesh mesh = provider.Resolve(row, token);
        if (mesh == null || mesh.Parts == null || mesh.Parts.Count == 0)
            throw new InvalidDataException("Stage 0 member " + memberName + " resolved no geometry.");
        BindDeclaredCoLocatedTextures(mesh, member.DaePath);
        return mesh;
    }

    public byte[] ReadVerifiedNative(string memberName)
    {
        Member member = Require(memberName);
        if (String.IsNullOrEmpty(member.NativePath) || !File.Exists(member.NativePath))
            throw new FileNotFoundException("Stage 0 native NSBMD member is missing for " + memberName + ".", member.NativePath ?? "");
        byte[] bytes = File.ReadAllBytes(member.NativePath);
        string actual = DqixWeaponPositionTable.Sha256Hex(bytes);
        if (!String.Equals(actual, member.MemberSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native member " + memberName + " SHA-256 " + actual + " does not match manifest hash " + member.MemberSHA256 + ".");
        return bytes;
    }

    // The explicit provider binds a PNG named after the material. The converter also writes a
    // PNG named after the declared image when that differs, e.g. chara_pc body material
    // p_a090_00 names the shared arms texture p_a000_00.png. Bind only the image filename the
    // DAE itself declares for that material; never guess from directory contents.
    public static void BindDeclaredCoLocatedTextures(DqixModelMesh mesh, string daePath)
    {
        if (mesh == null || mesh.Parts == null || String.IsNullOrEmpty(daePath) || !File.Exists(daePath)) return;
        bool missing = false;
        foreach (DqixModelPart part in mesh.Parts) if (String.IsNullOrEmpty(part.TexturePath)) { missing = true; break; }
        if (!missing) return;
        XNamespace ns = "http://www.collada.org/2005/11/COLLADASchema";
        XDocument doc;
        try { doc = XDocument.Load(daePath); } catch (Exception) { return; }
        XElement imageLibrary = doc.Root == null ? null : doc.Root.Element(ns + "library_images");
        XElement effectLibrary = doc.Root == null ? null : doc.Root.Element(ns + "library_effects");
        XElement materialLibrary = doc.Root == null ? null : doc.Root.Element(ns + "library_materials");
        if (imageLibrary == null || effectLibrary == null || materialLibrary == null) return;
        Dictionary<string, string> images = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement image in imageLibrary.Elements(ns + "image"))
        {
            string id = image.Attribute("id") == null ? "" : image.Attribute("id").Value;
            XElement init = image.Element(ns + "init_from");
            if (id.Length > 0 && init != null) images[id] = init.Value.Trim();
        }
        Dictionary<string, string> effects = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement effect in effectLibrary.Elements(ns + "effect"))
        {
            string id = effect.Attribute("id") == null ? "" : effect.Attribute("id").Value;
            if (id.Length == 0) continue;
            foreach (XElement surface in effect.Descendants(ns + "surface"))
            {
                XElement init = surface.Element(ns + "init_from");
                if (init != null && init.Value.Trim().Length > 0) { effects[id] = init.Value.Trim(); break; }
            }
        }
        Dictionary<string, string> materials = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement material in materialLibrary.Elements(ns + "material"))
        {
            string name = material.Attribute("name") == null ? "" : material.Attribute("name").Value;
            XElement instance = material.Element(ns + "instance_effect");
            string url = instance == null || instance.Attribute("url") == null ? "" : instance.Attribute("url").Value;
            if (name.Length > 0 && url.StartsWith("#", StringComparison.Ordinal)) materials[name] = url.Substring(1);
        }
        string directory = Path.GetDirectoryName(Path.GetFullPath(daePath));
        foreach (DqixModelPart part in mesh.Parts)
        {
            if (!String.IsNullOrEmpty(part.TexturePath)) continue;
            string effectId, imageId, fileName;
            if (!materials.TryGetValue(part.MaterialName ?? "", out effectId)) continue;
            if (!effects.TryGetValue(effectId, out imageId)) continue;
            if (!images.TryGetValue(imageId, out fileName)) continue;
            if (String.IsNullOrEmpty(fileName) || fileName != Path.GetFileName(fileName) || fileName.IndexOfAny(new char[] { '/', '\\', ':', '%' }) >= 0) continue;
            string texturePath = Path.Combine(directory, fileName);
            if (!File.Exists(texturePath)) continue;
            part.TexturePath = texturePath;
            part.BaseTexturePath = texturePath;
            string hash = DqixWeaponPositionTable.Sha256Hex(File.ReadAllBytes(texturePath));
            part.TextureSHA256 = hash;
            part.BaseTextureSHA256 = hash;
            part.Disposition = "stage0-declared-texture";
            part.Reason = "Co-located PNG named by the DAE material's declared image source; SHA-256 recorded.";
        }
    }
}

// Locates the player preview inputs in the workspace the rest of the app already uses. The
// prepared build is found from the workspace root (including the older <root>/<rom-hash>/b-*/
// layout) before any ancestor or application folder is consulted. Converter-manifest evidence is
// used when present; otherwise the panel converts the pinned archive members with the bundled
// Apicula converter and caches the result under the viewer data folder.
public sealed class DqixPlayerStage0Workspace
{
    public string WorkspaceRoot = "";
    public string BuildDirectory = "";
    public string DataDirectory = "";
    public string WeaponPositionPath = "";
    public string PdArchive = "";
    public string PcArchive = "";
    public string MpArchive = "";
    public string InventoryIndexPath = "";
    public string ConverterPath = "";
    public string CacheRoot = "";
    public readonly List<string> ManifestPaths = new List<string>();
    public readonly List<string> LookedIn = new List<string>();
    public readonly List<string> Missing = new List<string>();
    public string Mode = "";

    static readonly string[] EvidenceManifestFolders = { "player-model-samples-full-v2", "player-model-samples-full-pd-v2" };

    public bool HasManifests { get { return ManifestPaths.Count > 0; } }
    public bool HasArchives { get { return !String.IsNullOrEmpty(PdArchive) && !String.IsNullOrEmpty(PcArchive) && !String.IsNullOrEmpty(WeaponPositionPath); } }
    public bool HasConverter { get { return !String.IsNullOrEmpty(ConverterPath) && File.Exists(ConverterPath); } }
    public bool Ready { get { return Missing.Count == 0 && (HasManifests || (HasArchives && HasConverter)); } }

    public static List<string> RequiredMemberNames()
    {
        List<string> names = new List<string>();
        foreach (string rigId in DqixPlayerStage0Catalog.RigIds())
        {
            DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
            foreach (string member in set.BaseMembers()) AddUnique(names, member);
            AddUnique(names, set.WeaponMember);
            if (!String.IsNullOrEmpty(set.ShieldMember)) AddUnique(names, set.ShieldMember);
            AddUnique(names, set.RigSourceMember);
            foreach (string member in DqixPlayerStage1Catalog.HeadMembers(rigId)) AddUnique(names, member);
            foreach (string member in DqixPlayerStage1Catalog.HatMembers(rigId)) AddUnique(names, member);
        }
        return names;
    }

    public static DqixPlayerStage0Workspace Resolve(IEnumerable<string> roots, string converterPath, string cacheRoot)
    {
        DqixPlayerStage0Workspace result = new DqixPlayerStage0Workspace();
        result.ConverterPath = String.IsNullOrEmpty(converterPath) ? "" : converterPath;
        result.CacheRoot = String.IsNullOrEmpty(cacheRoot) ? "" : cacheRoot;
        List<string> given = new List<string>();
        if (roots != null) foreach (string root in roots) AddUnique(given, SafeFull(root));
        if (given.Count > 0) result.WorkspaceRoot = given[0];

        // The workspace root and its own DQIX_DATA child come first. Ancestors and the application
        // folder are fallbacks only, so a sibling working tree cannot override the opened workspace.
        List<string> primary = new List<string>();
        foreach (string root in given)
        {
            AddUnique(primary, root);
            AddUnique(primary, Path.Combine(root, "DQIX_DATA"));
        }
        List<string> secondary = new List<string>();
        foreach (string root in given)
        {
            string cursor = root;
            for (int depth = 0; depth < 6 && !String.IsNullOrEmpty(cursor); depth++)
            {
                string parent = Path.GetDirectoryName(cursor);
                if (String.IsNullOrEmpty(parent) || String.Equals(parent, cursor, StringComparison.OrdinalIgnoreCase)) break;
                AddUnique(secondary, parent);
                AddUnique(secondary, Path.Combine(parent, "DQIX_DATA"));
                cursor = parent;
            }
        }
        List<string> candidates = new List<string>();
        foreach (string item in primary) AddUnique(candidates, item);
        foreach (string item in secondary) AddUnique(candidates, item);

        foreach (string candidate in candidates)
        {
            if (!Directory.Exists(candidate)) continue;
            AddEvidence(Path.Combine(candidate, "evidence"), result);
        }

        List<string> preferredData = new List<string>();
        foreach (string candidate in candidates)
        {
            if (!Directory.Exists(candidate)) continue;
            ReadPreparedWorkspace(candidate, preferredData);
        }
        // A ROM-scope folder keeps prepared-workspace.json one level down (<root>/<romhash>/).
        foreach (string candidate in primary)
        {
            if (!Directory.Exists(candidate)) continue;
            string[] children;
            try { children = Directory.GetDirectories(candidate); }
            catch (Exception) { continue; }
            Array.Sort(children, StringComparer.OrdinalIgnoreCase);
            int seen = 0;
            foreach (string child in children)
            {
                if (seen++ >= 32) break;
                ReadPreparedWorkspace(child, preferredData);
            }
        }
        List<string> dataDirectories = new List<string>();
        foreach (string preferred in preferredData)
        {
            // prepared-workspace.json records the build folder; the archives live under its
            // UNPACKED/data/data child. Accept either form.
            AddDataDirectory(dataDirectories, preferred);
            AddDataDirectory(dataDirectories, Path.Combine(preferred, Path.Combine("UNPACKED", Path.Combine("data", "data"))));
        }
        List<string> scanned = new List<string>();
        foreach (string candidate in primary) CollectDataDirectories(candidate, 2, scanned);
        // Ancestors only contribute their own data roots, never unrelated sibling folders.
        foreach (string candidate in secondary) CollectDataDirectories(candidate, 0, scanned);
        foreach (string scannedDir in scanned) AddUnique(dataDirectories, scannedDir);
        // Build-local evidence is a fallback for workspaces whose converter manifests live
        // beside the build instead of beside the workspace root. Only real data or build
        // folders qualify, so an unrelated folder that happens to hold an evidence bundle
        // cannot supply manifests for the opened workspace.
        foreach (string dataDir in dataDirectories)
        {
            if (!Directory.Exists(Path.Combine(dataDir, "pack_lv5")) && !Directory.Exists(Path.Combine(dataDir, "bin")) && !Directory.Exists(Path.Combine(dataDir, "UNPACKED"))) continue;
            AddEvidence(Path.Combine(BuildDirectoryOf(dataDir), "evidence"), result);
        }
        AddUnique(result.LookedIn, primary.Count > 0 ? primary[0] : "");
        foreach (string dataDir in dataDirectories)
        {
            if (!Directory.Exists(Path.Combine(dataDir, "pack_lv5")) && !File.Exists(Path.Combine(dataDir, Path.Combine("bin", "wpnpos.bin")))) continue;
            AddUnique(result.LookedIn, dataDir);
            AddUnique(result.LookedIn, Path.Combine(dataDir, "pack_lv5"));
            AddUnique(result.LookedIn, Path.Combine(dataDir, "bin"));
        }
        foreach (string candidate in primary) AddUnique(result.LookedIn, candidate);
        if (result.LookedIn.Count == 0)
            foreach (string candidate in candidates) AddUnique(result.LookedIn, candidate);

        string chosen = "";
        foreach (string dataDir in dataDirectories)
            if (HasFile(dataDir, "pack_lv5", "chara_pd.gp2") && HasFile(dataDir, "pack_lv5", "chara_pc.gp2") && HasFile(dataDir, "bin", "wpnpos.bin")) { chosen = dataDir; break; }
        if (chosen.Length == 0)
            foreach (string dataDir in dataDirectories)
                if (HasFile(dataDir, "pack_lv5", "chara_pd.gp2")) { chosen = dataDir; break; }
        if (chosen.Length > 0)
        {
            result.DataDirectory = chosen;
            result.BuildDirectory = BuildDirectoryOf(chosen);
            result.WeaponPositionPath = Path.Combine(chosen, Path.Combine("bin", "wpnpos.bin"));
            result.PdArchive = Path.Combine(chosen, Path.Combine("pack_lv5", "chara_pd.gp2"));
            result.PcArchive = Path.Combine(chosen, Path.Combine("pack_lv5", "chara_pc.gp2"));
            string mp = Path.Combine(chosen, Path.Combine("pack_lv5", "chara_mp.gp2"));
            result.MpArchive = File.Exists(mp) ? mp : "";
            if (!File.Exists(result.PdArchive)) result.Missing.Add("chara_pd.gp2");
            if (!File.Exists(result.PcArchive)) result.Missing.Add("chara_pc.gp2");
            if (!File.Exists(result.WeaponPositionPath)) result.Missing.Add("wpnpos.bin");
        }
        else
        {
            result.Missing.Add("chara_pd.gp2");
            result.Missing.Add("chara_pc.gp2");
            result.Missing.Add("wpnpos.bin");
        }
        return result;
    }

    public string DescribeMissing()
    {
        string files = Missing.Count == 0 ? "the prepared player inputs" : String.Join(", ", Missing.ToArray());
        string verb = Missing.Count == 1 ? " was" : " were";
        return "Player preview unavailable: " + files + verb + " not found in the prepared workspace. Looked in: " + LookedInText() + ". No inventory index is needed.";
    }

    public string DescribeNoConverter(string manifestError)
    {
        string reason = String.IsNullOrEmpty(manifestError)
            ? "the converter manifests (evidence/player-model-samples-full-v2/manifest.json and evidence/player-model-samples-full-pd-v2/manifest.json) were not found, and the Apicula converter (apicula.exe) is not available"
            : "the converter manifests were found but could not be used, and the Apicula converter (apicula.exe) is not available";
        return "Player preview unavailable: " + reason + ". Looked in: " + LookedInText() + ". No inventory index is needed.";
    }

    public string DescribeUnavailable(string manifestError, string converterError)
    {
        string detail = !String.IsNullOrEmpty(converterError) ? converterError : (!String.IsNullOrEmpty(manifestError) ? manifestError : "the assembled player inputs could not be loaded");
        return "Player preview unavailable: " + detail + " Looked in: " + LookedInText() + ". No inventory index is needed.";
    }

    public string LookedInText()
    {
        if (LookedIn.Count == 0) return "(no workspace folder)";
        int take = Math.Min(LookedIn.Count, 10);
        string text = String.Join("; ", LookedIn.GetRange(0, take).ToArray());
        if (LookedIn.Count > take) text += "; ... (" + LookedIn.Count + " folders checked)";
        return text;
    }

    static void AddEvidence(string evidence, DqixPlayerStage0Workspace result)
    {
        if (String.IsNullOrEmpty(evidence)) return;
        string index = Path.Combine(evidence, Path.Combine("index", "equipment-inventory-index.json"));
        if (result.InventoryIndexPath.Length == 0 && File.Exists(index)) result.InventoryIndexPath = index;
        foreach (string folder in EvidenceManifestFolders)
        {
            string manifest = Path.Combine(evidence, Path.Combine(folder, "manifest.json"));
            if (File.Exists(manifest) && !result.ManifestPaths.Contains(manifest)) result.ManifestPaths.Add(manifest);
        }
    }

    static void ReadPreparedWorkspace(string folder, List<string> dataDirectories)
    {
        string file = Path.Combine(folder, "prepared-workspace.json");
        if (!File.Exists(file)) return;
        try
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            Dictionary<string, object> root = serializer.DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
            if (root == null) return;
            string data = Value(root, "DataWorkspace");
            if (data.Length > 0 && Directory.Exists(data)) AddDataDirectory(dataDirectories, data);
            string relative = Value(root, "DataWorkspaceRelative");
            if (relative.Length > 0)
            {
                string rom = Value(root, "RomSHA256");
                string romPrefix = rom.Length >= 16 ? rom.Substring(0, 16) : "";
                if (romPrefix.Length > 0) AddDataDirectory(dataDirectories, Path.Combine(Path.Combine(folder, romPrefix), relative));
                AddDataDirectory(dataDirectories, Path.Combine(folder, relative));
            }
        }
        catch (Exception) { }
    }

    static void CollectDataDirectories(string root, int depth, List<string> dataDirectories)
    {
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        AddDataDirectory(dataDirectories, root);
        AddDataDirectory(dataDirectories, Path.Combine(root, Path.Combine("UNPACKED", Path.Combine("data", "data"))));
        if (depth <= 0) return;
        string[] children;
        try { children = Directory.GetDirectories(root); }
        catch (Exception) { return; }
        Array.Sort(children, StringComparer.OrdinalIgnoreCase);
        int seen = 0;
        foreach (string child in children)
        {
            if (seen++ >= 128) break;
            AddDataDirectory(dataDirectories, child);
            AddDataDirectory(dataDirectories, Path.Combine(child, Path.Combine("UNPACKED", Path.Combine("data", "data"))));
            if (depth > 1) CollectDataDirectories(child, depth - 1, dataDirectories);
        }
    }

    static void AddDataDirectory(List<string> dataDirectories, string directory)
    {
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
        AddUnique(dataDirectories, Path.GetFullPath(directory));
    }

    static string BuildDirectoryOf(string dataDirectory)
    {
        try
        {
            string full = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string data = Path.GetFileName(full);
            string parent = Path.GetDirectoryName(full);
            if (String.Equals(data, "data", StringComparison.OrdinalIgnoreCase) && parent != null && String.Equals(Path.GetFileName(parent), "data", StringComparison.OrdinalIgnoreCase))
            {
                string unpacked = Path.GetDirectoryName(parent);
                if (unpacked != null && String.Equals(Path.GetFileName(unpacked), "UNPACKED", StringComparison.OrdinalIgnoreCase))
                {
                    string build = Path.GetDirectoryName(unpacked);
                    if (!String.IsNullOrEmpty(build)) return build;
                }
            }
            return full;
        }
        catch (Exception) { return dataDirectory ?? ""; }
    }

    static bool HasFile(string directory, string subfolder, string leaf)
    {
        if (String.IsNullOrEmpty(directory)) return false;
        return File.Exists(Path.Combine(directory, Path.Combine(subfolder, leaf)));
    }

    static string Value(Dictionary<string, object> row, string key)
    {
        object value;
        return row.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
    }

    static string SafeFull(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) return "";
        try
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            // Never leave a bare drive such as "C:" trimmed to "C:", which Path APIs would
            // resolve against the current directory instead of the drive root.
            if (!String.IsNullOrEmpty(root) && trimmed.Length < root.Length) trimmed = root;
            return trimmed;
        }
        catch (Exception) { return ""; }
    }

    static void AddUnique(List<string> list, string value)
    {
        if (String.IsNullOrEmpty(value)) return;
        foreach (string existing in list) if (String.Equals(existing, value, StringComparison.OrdinalIgnoreCase)) return;
        list.Add(value);
    }
}

// Converts the pinned player archive members with the bundled Apicula converter when a prepared
// workspace has no converter-manifest evidence bundle (for example a workspace made by an earlier
// build). The output is cached under VIEWER_USER_DATA/player-preview so later opens are instant,
// and a manifest in the same schema as the evidence bundle feeds the existing Stage 0 loader.
public static class DqixPlayerStage0RuntimeConverter
{
    public const string ManifestFileName = "player-preview-manifest.json";
    public const string StampFileName = "conversion-stamp.json";
    public const string Provenance = "runtime-converter";

    sealed class MemberRequest
    {
        public string RigId = "";
        public string ArchivePath = "";
        public string ArchiveSHA256 = "";
        public string MemberName = "";
        public byte[] ArchiveBytes;
        public string ConverterPath = "";
    }

    sealed class ManifestRow
    {
        public string ArchivePath = "";
        public string ArchiveSHA256 = "";
        public string MemberName = "";
        public string MemberSHA256 = "";
        public long MemberBytes;
        public string NativePath = "";
        public string OutputDirectory = "";
    }

    public static string EnsureManifest(DqixPlayerStage0Workspace workspace, out string error)
    {
        error = "";
        if (workspace == null) { error = "no resolved workspace was supplied"; return null; }
        if (!workspace.HasArchives) { error = "the prepared archives or wpnpos.bin were not found"; return null; }
        if (!workspace.HasConverter) { error = "the Apicula converter (apicula.exe) was not found"; return null; }
        if (String.IsNullOrEmpty(workspace.CacheRoot)) { error = "no viewer data folder is available for the converted cache"; return null; }
        try
        {
            string cacheDir = Path.Combine(workspace.CacheRoot, "player-preview");
            Directory.CreateDirectory(cacheDir);
            byte[] pdBytes = File.ReadAllBytes(workspace.PdArchive);
            byte[] pcBytes = File.ReadAllBytes(workspace.PcArchive);
            string pdSha = DqixWeaponPositionTable.Sha256Hex(pdBytes);
            string pcSha = DqixWeaponPositionTable.Sha256Hex(pcBytes);
            List<MemberRequest> requests = new List<MemberRequest>();
            foreach (string rigId in DqixPlayerStage0Catalog.RigIds())
            {
                bool pd = String.Equals(rigId, DqixPlayerStage0Catalog.RigPd, StringComparison.OrdinalIgnoreCase);
                DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
                List<string> members = new List<string>();
                foreach (string member in set.BaseMembers()) if (!members.Contains(member)) members.Add(member);
                if (!members.Contains(set.WeaponMember)) members.Add(set.WeaponMember);
                if (!String.IsNullOrEmpty(set.ShieldMember) && !members.Contains(set.ShieldMember)) members.Add(set.ShieldMember);
                if (!members.Contains(set.RigSourceMember)) members.Add(set.RigSourceMember);
                foreach (string member in DqixPlayerStage1Catalog.HeadMembers(rigId)) if (!members.Contains(member)) members.Add(member);
                foreach (string member in DqixPlayerStage1Catalog.HatMembers(rigId)) if (!members.Contains(member)) members.Add(member);
                foreach (string member in members)
                {
                    MemberRequest request = new MemberRequest();
                    request.RigId = rigId;
                    request.ArchivePath = pd ? workspace.PdArchive : workspace.PcArchive;
                    request.ArchiveSHA256 = pd ? pdSha : pcSha;
                    request.ArchiveBytes = pd ? pdBytes : pcBytes;
                    request.MemberName = member;
                    request.ConverterPath = workspace.ConverterPath;
                    requests.Add(request);
                }
            }
            List<ManifestRow> rows = new List<ManifestRow>();
            List<string> failures = new List<string>();
            object gate = new object();
            ParallelOptions parallel = new ParallelOptions();
            parallel.MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount));
            Parallel.ForEach(requests, parallel, delegate(MemberRequest request)
            {
                try
                {
                    ManifestRow row = EnsureMember(request, cacheDir);
                    lock (gate) rows.Add(row);
                }
                catch (Exception ex)
                {
                    lock (gate) failures.Add(request.MemberName + " (" + ex.Message + ")");
                }
            });
            if (failures.Count > 0)
            {
                failures.Sort(StringComparer.OrdinalIgnoreCase);
                error = "the converter failed for " + String.Join(", ", failures.ToArray());
                return null;
            }
            rows.Sort(delegate(ManifestRow left, ManifestRow right) { return String.CompareOrdinal(left.MemberName, right.MemberName); });
            List<object> jsonRows = new List<object>();
            foreach (ManifestRow row in rows)
            {
                Dictionary<string, object> json = new Dictionary<string, object>();
                json["schemaVersion"] = 1;
                json["archive"] = Path.GetFileName(row.ArchivePath);
                json["archiveSHA256"] = row.ArchiveSHA256;
                json["memberName"] = row.MemberName;
                json["memberSHA256"] = row.MemberSHA256;
                json["memberBytes"] = row.MemberBytes;
                json["sourcePath"] = row.NativePath;
                json["outputDirectory"] = row.OutputDirectory;
                json["status"] = "converted";
                json["error"] = "";
                json["semanticStatus"] = "unknown";
                json["skeletonStatus"] = "unknown";
                json["provenance"] = Provenance;
                jsonRows.Add(json);
            }
            string manifestPath = Path.Combine(cacheDir, ManifestFileName);
            string part = manifestPath + ".part";
            File.WriteAllText(part, new JavaScriptSerializer().Serialize(jsonRows));
            if (File.Exists(manifestPath)) File.Delete(manifestPath);
            File.Move(part, manifestPath);
            return manifestPath;
        }
        catch (Exception ex)
        {
            error = "the converter could not prepare the player models: " + ex.Message;
            return null;
        }
    }

    static ManifestRow EnsureMember(MemberRequest request, string cacheDir)
    {
        int size = 0;
        byte[] memberBytes = DqixGp2Extractor.ExtractFileFromGp2(request.ArchiveBytes, request.MemberName, out size);
        if (memberBytes == null || memberBytes.Length == 0 || memberBytes.Length != size)
            throw new InvalidDataException("the archive did not extract the member");
        string memberHash = DqixWeaponPositionTable.Sha256Hex(memberBytes);
        string stem = Path.GetFileNameWithoutExtension(request.MemberName);
        string prefix = request.ArchiveSHA256.Length >= 16 ? request.ArchiveSHA256.Substring(0, 16) : request.ArchiveSHA256;
        string finalDir = Path.Combine(Path.Combine(cacheDir, prefix), stem);
        string daePath = Path.Combine(finalDir, stem + ".dae");
        string nativePath = Path.Combine(finalDir, request.MemberName);
        string stampPath = Path.Combine(finalDir, StampFileName);
        if (File.Exists(daePath) && File.Exists(nativePath) && StampMatches(stampPath, memberHash, request.ArchiveSHA256))
            return Row(request, memberHash, memberBytes.Length, nativePath, finalDir);

        string work = Path.Combine(cacheDir, ".work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string source = Path.Combine(work, request.MemberName);
            File.WriteAllBytes(source, memberBytes);
            string converted = Path.Combine(work, "converted");
            DqixModelResources.ConvertBounded(request.ConverterPath, source, null, converted, CancellationToken.None, null);
            if (!File.Exists(Path.Combine(converted, stem + ".dae")))
                throw new InvalidDataException("the converter wrote no geometry file");
            if (Directory.Exists(finalDir)) Directory.Delete(finalDir, true);
            string parentDir = Path.GetDirectoryName(finalDir);
            if (!String.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);
            Directory.Move(converted, finalDir);
            File.Move(source, nativePath);
            Dictionary<string, object> stamp = new Dictionary<string, object>();
            stamp["memberSHA256"] = memberHash;
            stamp["archiveSHA256"] = request.ArchiveSHA256;
            stamp["provenance"] = Provenance;
            File.WriteAllText(stampPath, new JavaScriptSerializer().Serialize(stamp));
            return Row(request, memberHash, memberBytes.Length, nativePath, finalDir);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); }
            catch (Exception) { }
        }
    }

    static ManifestRow Row(MemberRequest request, string memberHash, long memberBytes, string nativePath, string outputDirectory)
    {
        ManifestRow row = new ManifestRow();
        row.ArchivePath = request.ArchivePath;
        row.ArchiveSHA256 = request.ArchiveSHA256;
        row.MemberName = request.MemberName;
        row.MemberSHA256 = memberHash;
        row.MemberBytes = memberBytes;
        row.NativePath = nativePath;
        row.OutputDirectory = outputDirectory;
        return row;
    }

    static bool StampMatches(string stampPath, string memberHash, string archiveSha)
    {
        if (!File.Exists(stampPath)) return false;
        try
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
            Dictionary<string, object> stamp = serializer.DeserializeObject(File.ReadAllText(stampPath)) as Dictionary<string, object>;
            if (stamp == null) return false;
            object member, archive;
            if (!stamp.TryGetValue("memberSHA256", out member) || member == null) return false;
            if (!stamp.TryGetValue("archiveSHA256", out archive) || archive == null) return false;
            return String.Equals(Convert.ToString(member), memberHash, StringComparison.OrdinalIgnoreCase)
                && String.Equals(Convert.ToString(archive), archiveSha, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }
}

// Stage 0 assembled player preview surface. It shows a traced base body from the chosen
// rig's archive on a plain solid background, with the Rusty Sword attached in the hand or
// on the back. It never opens a dialog on load and never starts the app window by itself.
public sealed class DqixPlayerStage0Panel : UserControl
{
    public const int DefaultWidth = 420;
    public const int DefaultHeight = 420;
    // Same RGB as the other Asset Explorer viewers (DqixPlayerPreviewRenderAdapter's default background).
    public const int BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;

    sealed class RigRenderCache
    {
        public List<string> BaseNames = new List<string>();
        public List<DqixModelMesh> BaseMeshes = new List<DqixModelMesh>();
        public List<string[]> BaseJointNames = new List<string[]>();
        public List<DqixPlayerStage1Part> HeadCatalog = new List<DqixPlayerStage1Part>();
        public List<DqixModelMesh> HeadMeshes = new List<DqixModelMesh>();
        public DqixPlayerStage1Part HatPart;
        public DqixModelMesh HatMesh;
        public DqixModelMesh WeaponMesh;
        public DqixModelMesh ShieldMesh;
        public DqixNsbmdModel RigModel;
        public DqixNativeBoneRig Rig;
    }

    readonly PictureBox canvas = new PictureBox();
    readonly ComboBox rigChoice = new ComboBox();
    readonly ComboBox weaponChoice = new ComboBox();
    readonly CheckBox hatCheck = new CheckBox();
    readonly ComboBox clipChoice = new ComboBox();
    readonly Button playButton = new Button();
    readonly CheckBox smoothMotionCheck = new CheckBox();
    readonly ComboBox speedChoice = new ComboBox();
    readonly Panel statusHolder = new Panel();
    readonly Label status = new Label();
    readonly Label camera = new Label();
    readonly DqixPlayerPreviewCamera viewCamera = new DqixPlayerPreviewCamera();
    readonly System.Windows.Forms.Timer playbackTimer = new System.Windows.Forms.Timer();
    readonly Stopwatch playbackClock = new Stopwatch();
    readonly Dictionary<string, RigRenderCache> rigCaches = new Dictionary<string, RigRenderCache>(StringComparer.Ordinal);
    readonly Dictionary<string, string> selectedClipByRig = new Dictionary<string, string>(StringComparer.Ordinal);
    bool dragging, panning;
    Point lastMouse;
    bool suppressChange;
    bool suppressClipChange;
    bool suppressPlaybackChange;
    bool suppressHatChange;
    bool hatEnabled;
    bool playing;
    bool smoothMotion = true;
    double playbackSpeed = 1.0;
    double anchorSourceSeconds;
    double clipTimeSeconds;
    int lastDrawnFrame = -1;
    string activeRigId = DqixPlayerStage0Catalog.RigPd;
    DqixPlayerStage2Clip currentClip;
    DqixPlayerStage2Clip[] clipChoices = new DqixPlayerStage2Clip[0];
    DqixPlayerStage0Sources sources;
    DqixWeaponPositionTable weaponPositions;
    DqixExplicitMeshProvider provider;
    DqixPlayerStage1Composition lastStage1Composition;
    DqixPlayerStage1Assets stage1;
    Bitmap lastBitmap;
    int pairCount;
    string failureReason = "";
    string statusNotice = "";
    DqixPlayerStage0Workspace resolvedWorkspace;
    string resolvedMode = "";

    public DqixPlayerStage0Panel()
    {
        Name = "PlayerStage0Panel";
        Dock = DockStyle.Fill;
        MinimumSize = new Size(0, 360);
        viewCamera.Yaw = 0.5; viewCamera.Pitch = 0.15; viewCamera.Distance = 1.0;

        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(6) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));

        FlowLayoutPanel heading = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        heading.Controls.Add(new Label { Text = "Stage 2 assembled preview (chara_pd / chara_pc)", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 3, 12, 3) });
        heading.Controls.Add(new Label { Text = "Traced base + face/hair on a plain background; both rigs open on a looping idle clip; Rusty Sword uses wpnpos.bin or native weaponR, and Rusty Shield mounts on the native left-hand bone.", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        layout.Controls.Add(heading, 0, 0);

        FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        tools.Controls.Add(new Label { Text = "Rig", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        rigChoice.DropDownStyle = ComboBoxStyle.DropDownList; rigChoice.Name = "Stage0Rig"; rigChoice.Width = 240;
        rigChoice.Items.Add("chara_pd (standing / menu rig)");
        rigChoice.Items.Add("chara_pc (walking rig)");
        rigChoice.SelectedIndex = 0;
        rigChoice.SelectedIndexChanged += delegate { if (!suppressChange) OnSelectionChanged(); };
        tools.Controls.Add(rigChoice);
        tools.Controls.Add(new Label { Text = "Sword", AutoSize = true, Margin = new Padding(10, 7, 3, 3) });
        weaponChoice.DropDownStyle = ComboBoxStyle.DropDownList; weaponChoice.Name = "Stage0WeaponPosition"; weaponChoice.Width = 110;
        weaponChoice.Items.Add("In hand");
        weaponChoice.Items.Add("On back");
        weaponChoice.SelectedIndex = 0;
        weaponChoice.SelectedIndexChanged += delegate { if (!suppressChange) OnSelectionChanged(); };
        tools.Controls.Add(weaponChoice);
        hatCheck.Text = "Hat"; hatCheck.Name = "Stage0Hat"; hatCheck.AutoSize = true; hatCheck.Checked = false;
        hatCheck.Margin = new Padding(8, 7, 3, 3);
        hatCheck.AccessibleName = "Show the traced hat d_m304 / p_m304; hair is hidden when the hat is on";
        hatCheck.CheckedChanged += delegate { if (!suppressHatChange) SetHat(hatCheck.Checked); };
        tools.Controls.Add(hatCheck);
        tools.Controls.Add(new Label { Text = "Clip", AutoSize = true, Margin = new Padding(10, 7, 3, 3) });
        clipChoice.DropDownStyle = ComboBoxStyle.DropDownList; clipChoice.Name = "Stage0Clip"; clipChoice.Width = 430;
        clipChoice.SelectedIndexChanged += delegate { if (!suppressClipChange) OnClipChoiceChanged(); };
        tools.Controls.Add(clipChoice);
        playButton.Text = "Pause"; playButton.AutoSize = true; playButton.Name = "Stage0PlayPause"; playButton.Enabled = false;
        playButton.Click += delegate { SetPlaying(!playing); };
        tools.Controls.Add(playButton);
        smoothMotionCheck.Text = "Smooth motion"; smoothMotionCheck.Name = "Stage0SmoothMotion"; smoothMotionCheck.AutoSize = true;
        smoothMotionCheck.Checked = true; smoothMotionCheck.Enabled = false; smoothMotionCheck.Margin = new Padding(8, 7, 3, 3);
        smoothMotionCheck.CheckedChanged += delegate { if (!suppressPlaybackChange) SetSmoothMotion(smoothMotionCheck.Checked); };
        tools.Controls.Add(smoothMotionCheck);
        tools.Controls.Add(new Label { Text = "Speed", AutoSize = true, Margin = new Padding(10, 7, 3, 3) });
        speedChoice.DropDownStyle = ComboBoxStyle.DropDownList; speedChoice.Name = "Stage0Speed"; speedChoice.Width = 70;
        speedChoice.Items.Add("0.5x"); speedChoice.Items.Add("1x"); speedChoice.Items.Add("2x"); speedChoice.Items.Add("4x"); speedChoice.Items.Add("8x");
        speedChoice.SelectedIndex = 1; speedChoice.Enabled = false;
        speedChoice.SelectedIndexChanged += delegate { if (!suppressPlaybackChange) OnSpeedChoiceChanged(); };
        tools.Controls.Add(speedChoice);
        Button render = new Button { Text = "Render", AutoSize = true, Name = "Stage0Render" };
        render.Click += delegate { RenderStage0(); };
        tools.Controls.Add(render);
        Button left = new Button { Text = "Rotate left", AutoSize = true, Name = "Stage0RotateLeft" };
        left.Click += delegate { viewCamera.Orbit(-0.26, 0); UpdateCameraLabel(); RenderStage0(); };
        Button right = new Button { Text = "Rotate right", AutoSize = true, Name = "Stage0RotateRight" };
        right.Click += delegate { viewCamera.Orbit(0.26, 0); UpdateCameraLabel(); RenderStage0(); };
        Button zoomIn = new Button { Text = "Zoom +", AutoSize = true, Name = "Stage0ZoomIn" };
        zoomIn.Click += delegate { viewCamera.ZoomBy(0.85); UpdateCameraLabel(); RenderStage0(); };
        Button zoomOut = new Button { Text = "Zoom -", AutoSize = true, Name = "Stage0ZoomOut" };
        zoomOut.Click += delegate { viewCamera.ZoomBy(1.0 / 0.85); UpdateCameraLabel(); RenderStage0(); };
        Button resetView = new Button { Text = "Reset view", AutoSize = true, Name = "Stage0ResetView" };
        resetView.AccessibleName = "Reset camera to the default view";
        resetView.Click += delegate { viewCamera.Reset(); UpdateCameraLabel(); RenderStage0(); };
        camera.AutoSize = true; camera.Name = "Stage0CameraState";
        tools.Controls.Add(left); tools.Controls.Add(right); tools.Controls.Add(zoomIn); tools.Controls.Add(zoomOut); tools.Controls.Add(resetView); tools.Controls.Add(camera);
        layout.Controls.Add(tools, 0, 1);
        layout.Resize += delegate
        {
            int width = Math.Max(200, layout.ClientSize.Width - 12);
            if (heading.MaximumSize.Width != width) heading.MaximumSize = new Size(width, 0);
            if (tools.MaximumSize.Width != width) tools.MaximumSize = new Size(width, 0);
        };

        canvas.Dock = DockStyle.Fill; canvas.SizeMode = PictureBoxSizeMode.Zoom; canvas.BackColor = Color.FromArgb(BackgroundR, BackgroundG, BackgroundB);
        canvas.Name = "Stage0Canvas"; canvas.TabStop = true; canvas.BorderStyle = BorderStyle.FixedSingle;
        canvas.MouseDown += delegate(object sender, MouseEventArgs e)
        {
            canvas.Focus();
            if (e.Button == MouseButtons.Left) dragging = true;
            else if (e.Button == MouseButtons.Right) panning = true;
            else return;
            lastMouse = e.Location; canvas.Capture = true;
        };
        canvas.MouseMove += delegate(object sender, MouseEventArgs e)
        {
            if (!dragging && !panning) return;
            if (dragging) viewCamera.Orbit((e.X - lastMouse.X) * 0.01, (e.Y - lastMouse.Y) * 0.01);
            else viewCamera.Pan(e.X - lastMouse.X, e.Y - lastMouse.Y);
            lastMouse = e.Location; UpdateCameraLabel(); RenderStage0();
        };
        canvas.MouseUp += delegate { dragging = false; panning = false; canvas.Capture = false; };
        canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) { dragging = false; panning = false; } };
        canvas.MouseWheel += delegate(object sender, MouseEventArgs e) { viewCamera.ZoomBy(e.Delta > 0 ? 0.85 : 1.0 / 0.85); UpdateCameraLabel(); RenderStage0(); };
        canvas.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { viewCamera.Orbit(-0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { viewCamera.Orbit(0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { viewCamera.Orbit(0, -0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { viewCamera.Orbit(0, 0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) { viewCamera.ZoomBy(0.85); e.Handled = true; }
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) { viewCamera.ZoomBy(1.0 / 0.85); e.Handled = true; }
            if (e.Handled) { UpdateCameraLabel(); RenderStage0(); }
        };
        layout.Controls.Add(canvas, 0, 2);

        statusHolder.Name = "Stage0StatusHolder"; statusHolder.Dock = DockStyle.Fill; statusHolder.AutoScroll = true;
        statusHolder.Margin = new Padding(3);
        status.Name = "Stage0Status"; status.AutoSize = true; status.MaximumSize = new Size(1000, 0); status.Location = new Point(0, 0);
        status.Text = "Player preview is waiting for the prepared workspace inputs.";
        statusHolder.Controls.Add(status);
        statusHolder.Resize += delegate
        {
            int width = Math.Max(120, statusHolder.ClientSize.Width - 22);
            if (status.MaximumSize.Width != width) status.MaximumSize = new Size(width, 0);
        };
        layout.Controls.Add(statusHolder, 0, 3);
        Controls.Add(layout);
        playbackTimer.Interval = 16;
        playbackTimer.Tick += delegate { OnPlaybackTick(); };
        UpdateCameraLabel();
    }

    void SetRejectedStatus(string message)
    {
        statusNotice = message ?? "";
        status.Text = statusNotice;
    }

    public string Stage0StatusText { get { return status.Text; } }
    public DqixPlayerStage1Composition LastComposition { get { return lastStage1Composition; } }
    public DqixPlayerStage1Assets Stage1Assets { get { return stage1; } }
    public DqixPlayerStage2Clip SelectedClip { get { return currentClip; } }
    public int PairCount { get { return pairCount; } }
    public bool Configured { get { return provider != null && weaponPositions != null && stage1 != null; } }
    public DqixPlayerStage0Workspace ResolvedWorkspace { get { return resolvedWorkspace; } }
    public string ResolvedInputMode { get { return resolvedMode; } }
    public string ConfigureFailure { get { return failureReason; } }
    public bool PlaybackPlaying { get { return playing; } }
    public bool SmoothMotionEnabled { get { return smoothMotion; } }
    public double PlaybackSpeed { get { return playbackSpeed; } }
    public double PlaybackTimeSeconds { get { return clipTimeSeconds; } }
    public bool HatEnabled { get { return hatEnabled; } }
    public int PlaybackFrame { get { return currentClip == null ? 0 : DqixPlayerStage2Playback.FrameIndex(currentClip, clipTimeSeconds); } }
    public List<DqixPlayerStage2Clip> Stage2Clips
    {
        get { return stage1 == null ? new List<DqixPlayerStage2Clip>() : stage1.ClipsFor(CurrentRigId()); }
    }

    string CurrentRigId()
    {
        return rigChoice.SelectedIndex == 1 ? DqixPlayerStage0Catalog.RigPc : DqixPlayerStage0Catalog.RigPd;
    }

    void UpdateCameraLabel()
    {
        camera.Text = string.Format(CultureInfo.InvariantCulture, "Yaw {0:0.0}  Pitch {1:0.0}  Distance {2:0.00}",
            viewCamera.Yaw * 180.0 / Math.PI, viewCamera.Pitch * 180.0 / Math.PI, viewCamera.Distance);
    }

    public bool Configure(IList<string> manifestPaths, string weaponPositionPath)
    {
        return Configure(manifestPaths, weaponPositionPath, null, null, null);
    }

    public bool ConfigureFromWorkspace(DqixPlayerStage0Workspace workspace)
    {
        resolvedWorkspace = workspace;
        resolvedMode = "";
        if (workspace == null)
        {
            FailConfiguration("Player preview unavailable: no prepared workspace was found. Open a prepared DQIX workspace; no inventory index is needed.");
            return false;
        }
        if (workspace.Missing.Count > 0)
        {
            FailConfiguration(workspace.DescribeMissing());
            return false;
        }
        string manifestError = "";
        if (workspace.HasManifests && workspace.HasArchives)
        {
            List<string> manifests = new List<string>();
            foreach (string path in workspace.ManifestPaths) if (!String.IsNullOrEmpty(path) && File.Exists(path)) manifests.Add(path);
            if (manifests.Count > 0)
            {
                if (Configure(manifests, workspace.WeaponPositionPath, workspace.PdArchive, workspace.PcArchive, workspace.MpArchive))
                {
                    resolvedWorkspace = workspace; resolvedMode = "manifests";
                    return true;
                }
                manifestError = failureReason;
            }
        }
        if (workspace.HasArchives)
        {
            if (!workspace.HasConverter)
            {
                FailConfiguration(workspace.DescribeNoConverter(manifestError));
                resolvedWorkspace = workspace;
                return false;
            }
            string converterError = "";
            string runtimeManifest = DqixPlayerStage0RuntimeConverter.EnsureManifest(workspace, out converterError);
            if (!String.IsNullOrEmpty(runtimeManifest) && Configure(new List<string> { runtimeManifest }, workspace.WeaponPositionPath, workspace.PdArchive, workspace.PcArchive, workspace.MpArchive))
            {
                resolvedWorkspace = workspace; resolvedMode = "runtime-converted";
                return true;
            }
            if (!String.IsNullOrEmpty(runtimeManifest) && converterError.Length == 0) converterError = failureReason;
            FailConfiguration(workspace.DescribeUnavailable(manifestError, converterError));
            resolvedWorkspace = workspace;
            return false;
        }
        FailConfiguration(workspace.DescribeMissing());
        return false;
    }

    void FailConfiguration(string message)
    {
        playbackTimer.Stop();
        sources = null; weaponPositions = null; provider = null; stage1 = null; lastStage1Composition = null; currentClip = null; pairCount = 0;
        rigCaches.Clear(); selectedClipByRig.Clear(); clipChoices = new DqixPlayerStage2Clip[0];
        suppressClipChange = true; try { clipChoice.Items.Clear(); clipChoice.SelectedIndex = -1; } finally { suppressClipChange = false; }
        playing = false; playbackClock.Reset();
        EnableClipControls(false); UpdatePlayButton();
        failureReason = message ?? ""; statusNotice = ""; status.Text = failureReason;
    }

    public bool Configure(IList<string> manifestPaths, string weaponPositionPath, string pdArchivePath, string pcArchivePath, string charaMpArchivePath = null)
    {
        try
        {
            DqixPlayerStage0Sources loaded = DqixPlayerStage0Sources.Load(manifestPaths, weaponPositionPath);
            DqixWeaponPositionTable table = DqixWeaponPositionTable.LoadVerified(weaponPositionPath, DqixWeaponPositionTable.ExpectedSha256);
            List<string> missing = new List<string>();
            foreach (string rigId in DqixPlayerStage0Catalog.RigIds())
            {
                DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
                foreach (string member in set.BaseMembers()) RequirePresent(loaded, member, missing);
                RequirePresent(loaded, set.WeaponMember, missing);
                if (!String.IsNullOrEmpty(set.ShieldMember)) RequirePresent(loaded, set.ShieldMember, missing);
                RequirePresent(loaded, set.RigSourceMember, missing);
                foreach (string headMember in DqixPlayerStage1Catalog.HeadMembers(rigId)) RequirePresent(loaded, headMember, missing);
                foreach (string hatMember in DqixPlayerStage1Catalog.HatMembers(rigId)) RequirePresent(loaded, hatMember, missing);
                DqixPlayerStage0Sources.Member rigMember = loaded.Require(set.RigSourceMember);
                if (String.IsNullOrEmpty(rigMember.NativePath) || !File.Exists(rigMember.NativePath)) missing.Add(set.RigSourceMember + " native NSBMD member");
            }
            string pdArchive = ResolveArchivePath(pdArchivePath, weaponPositionPath, "chara_pd.gp2");
            string pcArchive = ResolveArchivePath(pcArchivePath, weaponPositionPath, "chara_pc.gp2");
            string mpArchive = ResolveArchivePath(charaMpArchivePath, weaponPositionPath, "chara_mp.gp2");
            if (String.IsNullOrEmpty(mpArchive) && !String.IsNullOrEmpty(pcArchive))
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(pcArchive));
                    string mpCandidate = String.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, "chara_mp.gp2");
                    if (mpCandidate.Length > 0 && File.Exists(mpCandidate)) mpArchive = mpCandidate;
                }
                catch (Exception) { }
            }
            if (String.IsNullOrEmpty(pdArchive)) missing.Add("chara_pd.gp2 archive");
            if (String.IsNullOrEmpty(pcArchive)) missing.Add("chara_pc.gp2 archive");
            if (missing.Count > 0) throw new InvalidOperationException("missing evidence: " + String.Join(", ", missing.ToArray()));
            DqixPlayerStage0Sources.Member pdRow = loaded.Require(DqixPlayerStage0Catalog.PdBody);
            DqixPlayerStage0Sources.Member pcRow = loaded.Require(DqixPlayerStage0Catalog.PcBody);
            DqixPlayerStage1Assets assets = DqixPlayerStage1Assets.Load(pdArchive, pcArchive, pdRow.ArchiveSHA256, pcRow.ArchiveSHA256, mpArchive, null);
            DqixExplicitMeshProvider nextProvider = loaded.CreateProvider();
            List<string> pdMembers = new List<string>(), pcMembers = new List<string>();
            foreach (string member in loaded.Members.Keys)
            {
                if (member.StartsWith("d_", StringComparison.OrdinalIgnoreCase)) pdMembers.Add(member);
                else if (member.StartsWith("p_", StringComparison.OrdinalIgnoreCase)) pcMembers.Add(member);
            }
            pairCount = DqixPlayerStage0Pairs.MapExactPairs(pdMembers, pcMembers).Count;
            sources = loaded; weaponPositions = table; provider = nextProvider; stage1 = assets;
            lastStage1Composition = null; currentClip = null; rigCaches.Clear(); selectedClipByRig.Clear(); statusNotice = "";
            suppressPlaybackChange = true;
            try
            {
                smoothMotion = true; smoothMotionCheck.Checked = true;
                playbackSpeed = 1.0; speedChoice.SelectedIndex = 1;
            }
            finally { suppressPlaybackChange = false; }
            playing = true; clipTimeSeconds = 0; anchorSourceSeconds = 0; playbackClock.Reset(); lastDrawnFrame = -1;
            activeRigId = CurrentRigId();
            PopulateClipChoices(activeRigId, null);
            DqixPlayerStage2Clip initialClip = SelectedChoice();
            if (initialClip != null) ValidateAndSetClip(initialClip);
            EnableClipControls(clipChoices.Length > 0);
            UpdatePlayButton();
            UpdatePlaybackTimer();
            failureReason = "";
            resolvedMode = "manifests";
            RenderStage0();
            return true;
        }
        catch (Exception ex)
        {
            FailConfiguration("Stage 2 not available: " + ex.Message);
            resolvedWorkspace = null;
            resolvedMode = "";
            return false;
        }
    }

    void EnableClipControls(bool enabled)
    {
        clipChoice.Enabled = enabled; playButton.Enabled = enabled; smoothMotionCheck.Enabled = enabled; speedChoice.Enabled = enabled;
    }

    void PopulateClipChoices(string rigId, string preferredName)
    {
        List<DqixPlayerStage2Clip> clips = stage1 == null ? new List<DqixPlayerStage2Clip>() : stage1.ClipsFor(rigId);
        clipChoices = clips.ToArray();
        string wanted = preferredName;
        if (String.IsNullOrEmpty(wanted)) wanted = DqixPlayerStage2Catalog.DefaultClipName(rigId);
        int select = -1;
        suppressClipChange = true;
        try
        {
            clipChoice.Items.Clear();
            for (int i = 0; i < clipChoices.Length; i++)
            {
                clipChoice.Items.Add(clipChoices[i].PickerLabel);
                if (select < 0 && (String.Equals(clipChoices[i].Name, wanted, StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(clipChoices[i].ClipMember, wanted, StringComparison.OrdinalIgnoreCase)))
                    select = i;
            }
            if (select < 0 && clipChoices.Length > 0) select = 0;
            clipChoice.SelectedIndex = select;
        }
        finally { suppressClipChange = false; }
    }

    DqixPlayerStage2Clip SelectedChoice()
    {
        int index = clipChoice.SelectedIndex;
        if (index < 0 || index >= clipChoices.Length) return null;
        return clipChoices[index];
    }

    bool ValidateAndSetClip(DqixPlayerStage2Clip clip)
    {
        if (clip == null)
        {
            SetRejectedStatus("Clip rejected (" + activeRigId + "): no clip is available for this rig.");
            return false;
        }
        if (!DqixPlayerStage2Playback.ClipBelongsToRig(clip, activeRigId))
        {
            SetRejectedStatus("Clip rejected (" + activeRigId + "): clip \"" + clip.Name + "\" belongs to " + (clip.RigId ?? "no rig") + ".");
            return false;
        }
        try
        {
            RigRenderCache cache = EnsureRigCache(activeRigId);
            DqixPlayerStage2Catalog.ValidateClipForRig(clip, activeRigId, cache.RigModel.Nodes.Count);
            currentClip = clip;
            selectedClipByRig[activeRigId] = clip.Name;
            statusNotice = "";
            return true;
        }
        catch (Exception ex)
        {
            SetRejectedStatus("Clip rejected (" + activeRigId + "): " + ex.Message);
            return false;
        }
    }

    void RevertClipChoice(DqixPlayerStage2Clip previous)
    {
        suppressClipChange = true;
        try
        {
            int index = -1;
            if (previous != null)
                for (int i = 0; i < clipChoices.Length; i++) if (ReferenceEquals(clipChoices[i], previous)) { index = i; break; }
            clipChoice.SelectedIndex = index;
        }
        finally { suppressClipChange = false; }
    }

    RigRenderCache EnsureRigCache(string rigId)
    {
        RigRenderCache cached;
        if (rigCaches.TryGetValue(rigId, out cached)) return cached;
        DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
        CancellationToken token = CancellationToken.None;
        RigRenderCache cache = new RigRenderCache();
        foreach (string memberName in set.BaseMembers())
        {
            token.ThrowIfCancellationRequested();
            DqixModelMesh mesh = sources.Resolve(provider, memberName, token);
            DqixPlayerStage0Sources.Member member = sources.Require(memberName);
            string[] jointNames = DqixPlayerStage1Dae.JointNativeNames(member.DaePath, mesh.JointParent.Length);
            cache.BaseNames.Add(memberName); cache.BaseMeshes.Add(mesh); cache.BaseJointNames.Add(jointNames);
        }
        cache.HeadCatalog = DqixPlayerStage1Catalog.HeadParts(rigId);
        foreach (DqixPlayerStage1Part part in cache.HeadCatalog)
        {
            token.ThrowIfCancellationRequested();
            DqixModelMesh headMesh = sources.Resolve(provider, part.Member, token);
            if (String.Equals(part.Role, DqixPlayerStage1Catalog.RoleHair, StringComparison.Ordinal))
                DqixPlayerStage1HairTextureLoader.Bind(headMesh, stage1.HairFor(rigId));
            cache.HeadMeshes.Add(headMesh);
        }
        cache.HatPart = DqixPlayerStage1Catalog.HatPart(rigId);
        cache.HatMesh = sources.Resolve(provider, cache.HatPart.Member, token);
        cache.WeaponMesh = sources.Resolve(provider, set.WeaponMember, token);
        if (!String.IsNullOrEmpty(set.ShieldMember)) cache.ShieldMesh = sources.Resolve(provider, set.ShieldMember, token);
        byte[] nativeBytes = sources.ReadVerifiedNative(set.RigSourceMember);
        DqixPlayerStage0Sources.Member rigMember = sources.Require(set.RigSourceMember);
        cache.RigModel = DqixNsbmd.Read(nativeBytes, rigMember.NativePath);
        cache.Rig = DqixNativeBoneRig.FromModel(cache.RigModel);
        rigCaches[rigId] = cache;
        return cache;
    }

    static string ResolveArchivePath(string given, string weaponPositionPath, string fileName)
    {
        if (!String.IsNullOrEmpty(given) && File.Exists(given)) return given;
        if (String.IsNullOrEmpty(weaponPositionPath)) return "";
        try
        {
            string full = Path.GetFullPath(weaponPositionPath);
            string bin = Path.GetDirectoryName(full);
            string data = bin == null ? null : Path.GetDirectoryName(bin);
            if (String.IsNullOrEmpty(data)) return "";
            string candidate = Path.Combine(Path.Combine(data, "pack_lv5"), fileName);
            return File.Exists(candidate) ? candidate : "";
        }
        catch (Exception) { return ""; }
    }

    static void RequirePresent(DqixPlayerStage0Sources loaded, string memberName, List<string> missing)
    {
        DqixPlayerStage0Sources.Member member;
        if (!loaded.Members.TryGetValue(memberName ?? "", out member)) { missing.Add(memberName); return; }
        if (String.IsNullOrEmpty(member.DaePath) || !File.Exists(member.DaePath)) missing.Add(memberName + " converted DAE");
    }

    void OnSelectionChanged()
    {
        if (!Configured) return;
        string rig = CurrentRigId();
        if (!String.Equals(rig, activeRigId, StringComparison.Ordinal) || currentClip == null)
        {
            ActivateRig(true);
            return;
        }
        RenderStage0();
    }

    void ActivateRig(bool render)
    {
        activeRigId = CurrentRigId();
        string preferred;
        selectedClipByRig.TryGetValue(activeRigId, out preferred);
        PopulateClipChoices(activeRigId, preferred);
        currentClip = null;
        clipTimeSeconds = 0; anchorSourceSeconds = 0; playbackClock.Reset(); lastDrawnFrame = -1;
        DqixPlayerStage2Clip candidate = SelectedChoice();
        if (candidate == null || !ValidateAndSetClip(candidate))
        {
            // No clip from this rig is usable: stop playback and clear the old pose instead of freezing it.
            if (candidate == null) SetRejectedStatus("Clip rejected (" + activeRigId + "): no clip is available for this rig.");
            playing = false;
            ClearCanvasImage();
            UpdatePlayButton();
            UpdatePlaybackTimer();
            return;
        }
        UpdatePlayButton(); UpdatePlaybackTimer();
        if (render) RenderStage0();
    }

    void OnClipChoiceChanged()
    {
        if (!Configured) return;
        DqixPlayerStage2Clip candidate = SelectedChoice();
        if (candidate == null) return;
        DqixPlayerStage2Clip previous = currentClip;
        if (!ValidateAndSetClip(candidate)) { RevertClipChoice(previous); return; }
        clipTimeSeconds = 0; anchorSourceSeconds = 0; playbackClock.Reset(); lastDrawnFrame = -1;
        UpdatePlaybackTimer();
        RenderStage0();
    }

    void OnSpeedChoiceChanged()
    {
        double value = 1.0;
        switch (speedChoice.SelectedIndex)
        {
            case 0: value = 0.5; break;
            case 1: value = 1.0; break;
            case 2: value = 2.0; break;
            case 3: value = 4.0; break;
            case 4: value = 8.0; break;
        }
        SetPlaybackSpeed(value);
    }

    void FreezePlaybackTime()
    {
        if (playing && playbackClock.IsRunning)
        {
            double seconds = CurrentSourceSeconds();
            if (currentClip != null && currentClip.DurationSeconds > 0) seconds = DqixPreviewTiming.ModelWrapTime(seconds, currentClip.DurationSeconds);
            clipTimeSeconds = seconds;
        }
        anchorSourceSeconds = clipTimeSeconds;
        playbackClock.Reset();
    }

    double CurrentSourceSeconds()
    {
        if (!playing || !playbackClock.IsRunning) return clipTimeSeconds;
        return DqixPreviewTiming.ModelSourceSeconds(anchorSourceSeconds, playbackClock.Elapsed.TotalSeconds, playbackSpeed);
    }

    void ReanchorPlaybackClock()
    {
        if (playing)
        {
            anchorSourceSeconds = clipTimeSeconds;
            playbackClock.Restart();
        }
        else playbackClock.Reset();
    }

    void UpdatePlaybackTimer()
    {
        bool clipMatchesRig = DqixPlayerStage2Playback.ClipBelongsToRig(currentClip, activeRigId);
        bool shouldRun = playing && Configured && currentClip != null && IsHandleCreated && Visible && !IsDisposed && !Disposing
            && clipMatchesRig;
        if (shouldRun)
        {
            // A rig or clip switch resets the clock; anchor it again even when the timer stayed on.
            if (DqixPlayerStage2Playback.NeedsClockReanchor(playbackTimer.Enabled, playbackClock.IsRunning, playing, clipMatchesRig))
                ReanchorPlaybackClock();
            if (!playbackTimer.Enabled) playbackTimer.Start();
        }
        else
        {
            if (playbackTimer.Enabled) playbackTimer.Stop();
            if (playbackClock.IsRunning)
            {
                double seconds = CurrentSourceSeconds();
                if (currentClip != null && currentClip.DurationSeconds > 0) seconds = DqixPreviewTiming.ModelWrapTime(seconds, currentClip.DurationSeconds);
                clipTimeSeconds = currentClip == null ? 0 : seconds;
                anchorSourceSeconds = clipTimeSeconds;
                playbackClock.Reset();
            }
        }
    }

    void OnPlaybackTick()
    {
        if (!Configured || !playing || currentClip == null) return;
        string rigId = CurrentRigId();
        if (!String.Equals(rigId, activeRigId, StringComparison.Ordinal) || !DqixPlayerStage2Playback.ClipBelongsToRig(currentClip, rigId))
        {
            // The rig changed under a running clip: reselect this rig's own clip before drawing again.
            ActivateRig(true);
            return;
        }
        double seconds = CurrentSourceSeconds();
        if (currentClip.DurationSeconds > 0) seconds = DqixPreviewTiming.ModelWrapTime(seconds, currentClip.DurationSeconds);
        clipTimeSeconds = seconds;
        int frame = DqixPlayerStage2Playback.FrameIndex(currentClip, seconds);
        bool changed = frame != lastDrawnFrame;
        if (!smoothMotion && !changed)
        {
            if (!playbackClock.IsRunning) { anchorSourceSeconds = clipTimeSeconds; playbackClock.Restart(); }
            return;
        }
        Bitmap bitmap;
        if (!RenderStage0Bitmap(DefaultWidth, DefaultHeight, out bitmap))
        {
            playing = false;
            ClearCanvasImage();
            UpdatePlayButton();
            UpdatePlaybackTimer();
            return;
        }
        ShowBitmap(bitmap);
        lastDrawnFrame = frame;
        anchorSourceSeconds = clipTimeSeconds;
        playbackClock.Restart();
    }

    void UpdatePlayButton() { playButton.Text = playing ? "Pause" : "Play"; }

    public void SetPlaying(bool value)
    {
        if (!Configured || currentClip == null) { playing = false; UpdatePlayButton(); UpdatePlaybackTimer(); return; }
        if (value == playing) { UpdatePlayButton(); return; }
        if (value)
        {
            if (currentClip.DurationSeconds > 0) clipTimeSeconds = DqixPreviewTiming.ModelWrapTime(clipTimeSeconds, currentClip.DurationSeconds);
            playing = true; lastDrawnFrame = -1;
            ReanchorPlaybackClock();
        }
        else
        {
            double seconds = CurrentSourceSeconds();
            if (currentClip.DurationSeconds > 0) seconds = DqixPreviewTiming.ModelWrapTime(seconds, currentClip.DurationSeconds);
            playing = false; clipTimeSeconds = seconds; anchorSourceSeconds = seconds; playbackClock.Reset();
        }
        UpdatePlayButton();
        UpdatePlaybackTimer();
        RenderStage0();
    }

    public void SetPlaybackSpeed(double multiplier)
    {
        double value = DqixPreviewTiming.ClampUserMultiplier(multiplier);
        if (playing) FreezePlaybackTime();
        playbackSpeed = value;
        suppressPlaybackChange = true;
        try
        {
            int index = 1;
            if (Math.Abs(value - 0.5) < 1e-9) index = 0;
            else if (Math.Abs(value - 2.0) < 1e-9) index = 2;
            else if (Math.Abs(value - 4.0) < 1e-9) index = 3;
            else if (Math.Abs(value - 8.0) < 1e-9) index = 4;
            speedChoice.SelectedIndex = index;
        }
        finally { suppressPlaybackChange = false; }
        if (playing) ReanchorPlaybackClock();
        if (Configured && currentClip != null) RenderStage0();
    }

    public void SetHat(bool value)
    {
        if (hatEnabled == value)
        {
            if (hatCheck.Checked != value) { suppressHatChange = true; try { hatCheck.Checked = value; } finally { suppressHatChange = false; } }
            return;
        }
        hatEnabled = value;
        suppressHatChange = true;
        try { hatCheck.Checked = value; }
        finally { suppressHatChange = false; }
        if (Configured && currentClip != null) RenderStage0();
    }

    public void SetSmoothMotion(bool value)
    {
        if (smoothMotion == value) return;
        if (playing) FreezePlaybackTime();
        smoothMotion = value;
        suppressPlaybackChange = true;
        try { smoothMotionCheck.Checked = value; }
        finally { suppressPlaybackChange = false; }
        if (playing) ReanchorPlaybackClock();
        lastDrawnFrame = -1;
        if (Configured && currentClip != null) RenderStage0();
    }

    // Headless selection helper (0 = chara_pd / In hand, 1 = alternates).
    public void SetSelection(int rigIndex, int weaponIndex)
    {
        string before = activeRigId;
        suppressChange = true;
        try
        {
            if (rigIndex >= 0 && rigIndex < rigChoice.Items.Count) rigChoice.SelectedIndex = rigIndex;
            if (weaponIndex >= 0 && weaponIndex < weaponChoice.Items.Count) weaponChoice.SelectedIndex = weaponIndex;
        }
        finally { suppressChange = false; }
        if (!Configured) return;
        string after = CurrentRigId();
        if (!String.Equals(after, before, StringComparison.Ordinal) || currentClip == null) ActivateRig(true);
        else RenderStage0();
    }

    public bool SetClipByName(string clipName)
    {
        if (!Configured)
        {
            statusNotice = "";
            status.Text = String.IsNullOrEmpty(failureReason) ? "Player preview is not configured: open the Player Preview tab from a prepared workspace." : failureReason;
            return false;
        }
        DqixPlayerStage2Clip clip = stage1.FindClip(activeRigId, clipName);
        if (clip == null)
        {
            SetRejectedStatus("Clip rejected (" + activeRigId + "): \"" + (clipName ?? "") + "\" is not in the " + activeRigId + " clip catalog.");
            return false;
        }
        int index = -1;
        for (int i = 0; i < clipChoices.Length; i++) if (ReferenceEquals(clipChoices[i], clip)) { index = i; break; }
        if (index < 0) { SetRejectedStatus("Clip rejected (" + activeRigId + "): \"" + (clipName ?? "") + "\" is not in the current clip picker."); return false; }
        suppressClipChange = true;
        try { clipChoice.SelectedIndex = index; }
        finally { suppressClipChange = false; }
        DqixPlayerStage2Clip previous = currentClip;
        if (!ValidateAndSetClip(clip)) { RevertClipChoice(previous); return false; }
        clipTimeSeconds = 0; anchorSourceSeconds = 0; playbackClock.Reset(); lastDrawnFrame = -1;
        UpdatePlaybackTimer();
        return RenderStage0();
    }

    public bool SetClipFrame(int frame)
    {
        if (!Configured || currentClip == null) return false;
        int clamped = frame;
        if (clamped < 0) clamped = 0;
        if (clamped >= currentClip.Frames) clamped = currentClip.Frames - 1;
        double relative = (clamped - currentClip.LoopStartFrame) / DqixPlayerStage1Animator.FrameRate;
        if (relative < 0) relative = 0;
        if (currentClip.DurationSeconds > 0) relative = DqixPreviewTiming.ModelWrapTime(relative, currentClip.DurationSeconds);
        else relative = 0;
        clipTimeSeconds = relative; anchorSourceSeconds = relative; playbackClock.Reset(); lastDrawnFrame = clamped;
        UpdatePlaybackTimer();
        return RenderStage0();
    }

    // Deterministic playback step for headless checks: advances by wall seconds with the
    // model viewer's inspect-v3 timing scale and loops at the clip's span, then renders.
    public bool AdvanceStage0Playback(double wallSeconds)
    {
        if (!Configured || currentClip == null) return false;
        double next = DqixPlayerStage2Playback.AdvanceWallTime(clipTimeSeconds, wallSeconds, playbackSpeed, currentClip.DurationSeconds);
        clipTimeSeconds = next; anchorSourceSeconds = next;
        if (playing && IsHandleCreated && Visible) playbackClock.Restart(); else playbackClock.Reset();
        lastDrawnFrame = DqixPlayerStage2Playback.FrameIndex(currentClip, next);
        return RenderStage0();
    }

    public bool RenderStage0()
    {
        Bitmap bitmap = null;
        if (!RenderStage0Bitmap(DefaultWidth, DefaultHeight, out bitmap)) return false;
        ShowBitmap(bitmap);
        return true;
    }

    void ShowBitmap(Bitmap bitmap)
    {
        Image old = canvas.Image;
        lastBitmap = bitmap;
        canvas.Image = bitmap;
        if (old != null && !ReferenceEquals(old, bitmap)) old.Dispose();
    }

    void ClearCanvasImage()
    {
        Image old = canvas.Image;
        canvas.Image = null;
        if (lastBitmap != null && !ReferenceEquals(lastBitmap, old)) lastBitmap.Dispose();
        lastBitmap = null;
        if (old != null) old.Dispose();
    }

    public bool RenderStage0ToFile(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A PNG output path is required.", "path");
        Bitmap bitmap;
        if (!RenderStage0Bitmap(512, 512, out bitmap)) return false;
        using (bitmap)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            bitmap.Save(path, ImageFormat.Png);
        }
        return true;
    }

    bool RenderStage0Bitmap(int width, int height, out Bitmap bitmap)
    {
        bitmap = null;
        if (!Configured)
        {
            status.Text = String.IsNullOrEmpty(failureReason) ? "Player preview is not configured: open the Player Preview tab from a prepared workspace." : failureReason;
            return false;
        }
        try
        {
            string rigId = CurrentRigId();
            if (!String.Equals(rigId, activeRigId, StringComparison.Ordinal) || !DqixPlayerStage2Playback.ClipBelongsToRig(currentClip, rigId))
            {
                // Pick the clip for the rig now shown; an old-rig clip must never be posed on it.
                ActivateRig(false);
                rigId = CurrentRigId();
            }
            string placement = weaponChoice.SelectedIndex == 1 ? DqixPlayerStage0Catalog.PlacementBack : DqixPlayerStage0Catalog.PlacementHand;
            DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
            DqixPlayerStage2Clip clip = currentClip;
            if (clip == null) { SetRejectedStatus("Stage 2 render rejected: no compatible clip is selected for " + rigId + "."); return false; }
            if (!DqixPlayerStage2Playback.ClipBelongsToRig(clip, rigId)) { SetRejectedStatus("Stage 2 render rejected: clip \"" + clip.Name + "\" belongs to " + (clip.RigId ?? "no rig") + ", not " + rigId + "."); return false; }
            RigRenderCache cache = EnsureRigCache(rigId);
            DqixPlayerStage2Catalog.ValidateClipForRig(clip, rigId, cache.RigModel.Nodes.Count);
            double absoluteFrame = DqixPlayerStage2Playback.AbsoluteFramePosition(clip, clipTimeSeconds);
            CancellationToken token = CancellationToken.None;
            for (int i = 0; i < cache.BaseMeshes.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                DqixPlayerStage1Animator.PoseDaeSampled(cache.BaseMeshes[i], cache.BaseJointNames[i], cache.RigModel, clip.Clip, absoluteFrame, smoothMotion);
            }
            Matrix3D[] boneWorlds = DqixPlayerStage1Animator.NativeWorldsAt(cache.RigModel, clip.Clip, absoluteFrame, smoothMotion);
            DqixPlayerStage1Pose pose = new DqixPlayerStage1Pose();
            pose.RigId = rigId;
            pose.Mode = String.Equals(clip.Name, DqixPlayerStage2Catalog.DefaultClipName(rigId), StringComparison.OrdinalIgnoreCase) ? "Idle" : "Clip";
            pose.ClipMember = clip.MemberLabel;
            pose.ClipName = clip.Name;
            int frame = DqixPlayerStage2Playback.FrameIndex(clip, clipTimeSeconds);
            pose.Frame = frame; pose.Frames = clip.Frames;
            pose.TimeSeconds = clipTimeSeconds; pose.SmoothMotion = smoothMotion; pose.PlaybackSpeed = playbackSpeed; pose.Playing = playing;
            pose.ProofStatus = clip.ProofStatus;
            pose.Note = clip.ProofNote;
            pose.Evidence = clip.Evidence;
            DqixPlayerStage0Attachment attachment = DqixPlayerStage0Attachments.Resolve(rigId, placement, weaponPositions);
            DqixNativeBone attachmentBone = cache.Rig.Require(attachment.BoneName);
            DqixNativeBone headBone = cache.Rig.Require(DqixPlayerStage1Catalog.BoneHead);
            Matrix3D attachmentBoneWorld = boneWorlds[attachmentBone.Index];
            Matrix3D headWorld = boneWorlds[headBone.Index];
            DqixPlayerStage0Attachment shieldAttachment = null;
            Matrix3D shieldBoneWorld = Matrix3D.Identity;
            if (cache.ShieldMesh != null)
            {
                shieldAttachment = DqixPlayerStage0Attachments.ResolveShield(rigId);
                shieldBoneWorld = boneWorlds[cache.Rig.Require(shieldAttachment.BoneName).Index];
            }
            List<DqixModelMesh> shownHeadMeshes = new List<DqixModelMesh>();
            List<string> headLabels = new List<string>();
            shownHeadMeshes.Add(cache.HeadMeshes[0]);
            headLabels.Add(cache.HeadCatalog[0].Role.ToLowerInvariant() + " " + cache.HeadCatalog[0].Member);
            if (hatEnabled)
            {
                shownHeadMeshes.Add(cache.HatMesh);
                headLabels.Add("hat " + cache.HatPart.Member + " (hair hidden)");
            }
            else
            {
                shownHeadMeshes.Add(cache.HeadMeshes[1]);
                headLabels.Add(cache.HeadCatalog[1].Role.ToLowerInvariant() + " " + cache.HeadCatalog[1].Member);
            }
            int headParts = 0;
            foreach (DqixModelMesh mesh in shownHeadMeshes) headParts += mesh.Parts.Count;
            string headText = String.Join(" + ", headLabels.ToArray());
            DqixPlayerStage1Composition composition = DqixPlayerStage1Composer.Build(cache.BaseMeshes, shownHeadMeshes, cache.WeaponMesh, headWorld, attachment, attachmentBoneWorld, pose, cache.ShieldMesh, shieldBoneWorld, token);
            if (shieldAttachment != null)
            {
                composition.ShieldBoneName = shieldAttachment.BoneName;
                composition.ShieldEvidence = shieldAttachment.Evidence;
            }
            List<DqixPlayerPreviewRenderPart> inputs = new List<DqixPlayerPreviewRenderPart>();
            inputs.Add(new DqixPlayerPreviewRenderPart
            {
                PartId = "stage2:" + rigId,
                Mesh = composition.Mesh,
                Binding = new DqixPlayerPreviewPartBinding { PartId = "stage2:" + rigId, MaterialBinding = "stage2" }
            });
            bitmap = DqixPlayerPreviewRenderAdapter.RenderRestPose(inputs, viewCamera, width, height, BackgroundR, BackgroundG, BackgroundB, token);
            lastStage1Composition = composition;
            lastDrawnFrame = frame;
            int baseParts = 0;
            foreach (DqixModelMesh mesh in cache.BaseMeshes) baseParts += mesh.Parts.Count;
            DqixPlayerStage1HairTexture hair = stage1.HairFor(rigId);
            string poseText = String.Format(CultureInfo.InvariantCulture,
                "{0} {1} \"{2}\" [{3}] frame {4}/{5} ({6:0.###} s source, {7}, {8:0.##}x, {9}) loop start frame {10}",
                pose.Mode, clip.MemberLabel, clip.Name, clip.ProofStatus, frame, clip.Frames, clipTimeSeconds,
                smoothMotion ? "Smooth" : "Stepped", playbackSpeed, playing ? "Playing" : "Paused", clip.LoopStartFrame);
            string archiveText = rigId == DqixPlayerStage0Catalog.RigPc
                ? String.Format(CultureInfo.InvariantCulture, "{0} NSBCA in {1} nested pack(s), {2} BCFG; {3}", stage1.PcClips, stage1.PcNestedPacks, stage1.PcBcfgs, stage1.CharaMpLoaded ? "chara_mp.gp2 loaded" : "chara_mp.gp2 absent: nested fallback")
                : String.Format(CultureInfo.InvariantCulture, "{0} NSBCA, {1} BCFG", stage1.PdClips, stage1.PdBcfgs);
            if (!String.IsNullOrEmpty(statusNotice))
            {
                status.Text = statusNotice;
            }
            else
            {
                status.Text = String.Format(CultureInfo.InvariantCulture,
                    "{0} | {1} | {2} -> bone {3} at ({4:0.00}, {5:0.00}, {6:0.00}) | base {7} ({8} parts) + head {9} ({10} parts, bone {11}) + sword {12} ({13} parts) + shield {14} ({15} parts, bone {16} at ({17:0.00}, {18:0.00}, {19:0.00})) | {20} | bg RGB {21},{22},{23} | wpnpos.bin sha256 {24}...{25} | exact d_<->p_ pairs in manifests: {26} | {27} | {28} | {29} | {30} | {31} | shield: {32} | hat: {33}",
                    set.DisplayName, poseText, placement, composition.BoneName, composition.WeaponOrigin.X, composition.WeaponOrigin.Y, composition.WeaponOrigin.Z,
                    String.Join(" + ", cache.BaseNames.ToArray()), baseParts, headText, headParts, DqixPlayerStage1Catalog.BoneHead, set.WeaponMember, composition.WeaponPartCount,
                    set.ShieldMember, composition.ShieldPartCount, composition.ShieldBoneName, composition.ShieldOrigin.X, composition.ShieldOrigin.Y, composition.ShieldOrigin.Z,
                    hair.Evidence, BackgroundR, BackgroundG, BackgroundB,
                    DqixWeaponPositionTable.ExpectedSha256.Substring(0, 8), DqixWeaponPositionTable.ExpectedSha256.Substring(56), pairCount,
                    composition.Evidence, clip.ProofNote, clip.Evidence, archiveText,
                    rigId == DqixPlayerStage0Catalog.RigPc ? stage1.PcEvidence : stage1.IdleEvidence, composition.ShieldEvidence,
                    hatEnabled ? "on (" + cache.HatPart.Member + ", hair hidden)" : "off (default; hair shown)");
            }
            return true;
        }
        catch (Exception ex)
        {
            SetRejectedStatus("Stage 2 render rejected: " + ex.Message);
            return false;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdatePlaybackTimer();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdatePlaybackTimer();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            playbackTimer.Stop(); playbackTimer.Dispose();
            Image image = canvas.Image; canvas.Image = null;
            if (lastBitmap != null && !ReferenceEquals(lastBitmap, image)) lastBitmap.Dispose();
            lastBitmap = null;
            if (image != null) image.Dispose();
        }
        base.Dispose(disposing);
    }
}
