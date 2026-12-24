using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Threading;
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

// Stage 0 assembled player preview surface. It shows a traced base body from the chosen
// rig's archive on a plain solid background, with the Rusty Sword attached in the hand or
// on the back. It never opens a dialog on load and never starts the app window by itself.
public sealed class DqixPlayerStage0Panel : UserControl
{
    public const int DefaultWidth = 420;
    public const int DefaultHeight = 420;
    // Same RGB as the other Asset Explorer viewers (DqixPlayerPreviewRenderAdapter's default background).
    public const int BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;

    readonly PictureBox canvas = new PictureBox();
    readonly ComboBox rigChoice = new ComboBox();
    readonly ComboBox weaponChoice = new ComboBox();
    readonly Label status = new Label();
    readonly Label camera = new Label();
    readonly DqixPlayerPreviewCamera viewCamera = new DqixPlayerPreviewCamera();
    bool dragging;
    Point lastMouse;
    bool suppressChange;
    DqixPlayerStage0Sources sources;
    DqixWeaponPositionTable weaponPositions;
    DqixExplicitMeshProvider provider;
    DqixPlayerStage1Composition lastStage1Composition;
    DqixPlayerStage1Assets stage1;
    Bitmap lastBitmap;
    int pairCount;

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
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        FlowLayoutPanel heading = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        heading.Controls.Add(new Label { Text = "Stage 1 assembled preview (chara_pd / chara_pc)", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 3, 12, 3) });
        heading.Controls.Add(new Label { Text = "Traced base + head parts (face, hair) on a plain background; chara_pd defaults to its own standing idle clip, chara_pc stays in rest pose; Rusty Sword in the hand or on the back from wpnpos.bin.", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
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
        Button render = new Button { Text = "Render", AutoSize = true, Name = "Stage0Render" };
        render.Click += delegate { RenderStage0(); };
        tools.Controls.Add(render);
        Button left = new Button { Text = "Rotate left", AutoSize = true, Name = "Stage0RotateLeft" };
        left.Click += delegate { viewCamera.Orbit(-0.26, 0); UpdateCameraLabel(); RenderStage0(); };
        Button right = new Button { Text = "Rotate right", AutoSize = true, Name = "Stage0RotateRight" };
        right.Click += delegate { viewCamera.Orbit(0.26, 0); UpdateCameraLabel(); RenderStage0(); };
        Button zoomIn = new Button { Text = "Zoom +", AutoSize = true, Name = "Stage0ZoomIn" };
        zoomIn.Click += delegate { viewCamera.Zoom(-0.1); UpdateCameraLabel(); RenderStage0(); };
        Button zoomOut = new Button { Text = "Zoom -", AutoSize = true, Name = "Stage0ZoomOut" };
        zoomOut.Click += delegate { viewCamera.Zoom(0.1); UpdateCameraLabel(); RenderStage0(); };
        camera.AutoSize = true; camera.Name = "Stage0CameraState";
        tools.Controls.Add(left); tools.Controls.Add(right); tools.Controls.Add(zoomIn); tools.Controls.Add(zoomOut); tools.Controls.Add(camera);
        layout.Controls.Add(tools, 0, 1);

        canvas.Dock = DockStyle.Fill; canvas.SizeMode = PictureBoxSizeMode.Zoom; canvas.BackColor = Color.FromArgb(BackgroundR, BackgroundG, BackgroundB);
        canvas.Name = "Stage0Canvas"; canvas.TabStop = true; canvas.BorderStyle = BorderStyle.FixedSingle;
        canvas.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; canvas.Focus(); dragging = true; lastMouse = e.Location; canvas.Capture = true; };
        canvas.MouseMove += delegate(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            viewCamera.Orbit((e.X - lastMouse.X) * 0.01, (e.Y - lastMouse.Y) * 0.01);
            lastMouse = e.Location; UpdateCameraLabel(); RenderStage0();
        };
        canvas.MouseUp += delegate { dragging = false; canvas.Capture = false; };
        canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) dragging = false; };
        canvas.MouseWheel += delegate(object sender, MouseEventArgs e) { viewCamera.Zoom(e.Delta > 0 ? -0.1 : 0.1); UpdateCameraLabel(); RenderStage0(); };
        canvas.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { viewCamera.Orbit(-0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { viewCamera.Orbit(0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { viewCamera.Orbit(0, -0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { viewCamera.Orbit(0, 0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) { viewCamera.Zoom(-0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) { viewCamera.Zoom(0.1); e.Handled = true; }
            if (e.Handled) { UpdateCameraLabel(); RenderStage0(); }
        };
        layout.Controls.Add(canvas, 0, 2);

        status.Name = "Stage0Status"; status.AutoSize = true; status.MaximumSize = new Size(1000, 0);
        status.Text = "Stage 1 not configured: open the Player Preview tab in a prepared workspace to load wpnpos.bin, the converter manifests and the chara_pd/chara_pc archives.";
        layout.Controls.Add(status, 0, 3);
        Controls.Add(layout);
        UpdateCameraLabel();
    }

    public string Stage0StatusText { get { return status.Text; } }
    public DqixPlayerStage1Composition LastComposition { get { return lastStage1Composition; } }
    public DqixPlayerStage1Assets Stage1Assets { get { return stage1; } }
    public int PairCount { get { return pairCount; } }
    public bool Configured { get { return provider != null && weaponPositions != null && stage1 != null; } }

    void UpdateCameraLabel()
    {
        camera.Text = string.Format(CultureInfo.InvariantCulture, "Yaw {0:0.0}  Pitch {1:0.0}  Distance {2:0.00}",
            viewCamera.Yaw * 180.0 / Math.PI, viewCamera.Pitch * 180.0 / Math.PI, viewCamera.Distance);
    }

    public bool Configure(IList<string> manifestPaths, string weaponPositionPath)
    {
        return Configure(manifestPaths, weaponPositionPath, null, null);
    }

    public bool Configure(IList<string> manifestPaths, string weaponPositionPath, string pdArchivePath, string pcArchivePath)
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
                RequirePresent(loaded, set.RigSourceMember, missing);
                foreach (string headMember in DqixPlayerStage1Catalog.HeadMembers(rigId)) RequirePresent(loaded, headMember, missing);
                DqixPlayerStage0Sources.Member rigMember = loaded.Require(set.RigSourceMember);
                if (String.IsNullOrEmpty(rigMember.NativePath) || !File.Exists(rigMember.NativePath)) missing.Add(set.RigSourceMember + " native NSBMD member");
            }
            string pdArchive = ResolveArchivePath(pdArchivePath, weaponPositionPath, "chara_pd.gp2");
            string pcArchive = ResolveArchivePath(pcArchivePath, weaponPositionPath, "chara_pc.gp2");
            if (String.IsNullOrEmpty(pdArchive)) missing.Add("chara_pd.gp2 archive");
            if (String.IsNullOrEmpty(pcArchive)) missing.Add("chara_pc.gp2 archive");
            if (missing.Count > 0) throw new InvalidOperationException("missing evidence: " + String.Join(", ", missing.ToArray()));
            DqixPlayerStage0Sources.Member pdRow = loaded.Require(DqixPlayerStage0Catalog.PdBody);
            DqixPlayerStage0Sources.Member pcRow = loaded.Require(DqixPlayerStage0Catalog.PcBody);
            DqixPlayerStage1Assets assets = DqixPlayerStage1Assets.Load(pdArchive, pcArchive, pdRow.ArchiveSHA256, pcRow.ArchiveSHA256);
            DqixExplicitMeshProvider nextProvider = loaded.CreateProvider();
            List<string> pdMembers = new List<string>(), pcMembers = new List<string>();
            foreach (string member in loaded.Members.Keys)
            {
                if (member.StartsWith("d_", StringComparison.OrdinalIgnoreCase)) pdMembers.Add(member);
                else if (member.StartsWith("p_", StringComparison.OrdinalIgnoreCase)) pcMembers.Add(member);
            }
            pairCount = DqixPlayerStage0Pairs.MapExactPairs(pdMembers, pcMembers).Count;
            sources = loaded; weaponPositions = table; provider = nextProvider; stage1 = assets;
            lastStage1Composition = null;
            RenderStage0();
            return true;
        }
        catch (Exception ex)
        {
            sources = null; weaponPositions = null; provider = null; stage1 = null; lastStage1Composition = null; pairCount = 0;
            status.Text = "Stage 1 not available: " + ex.Message;
            return false;
        }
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
        RenderStage0();
    }

    // Headless selection helper (0 = chara_pd / In hand, 1 = alternates).
    public void SetSelection(int rigIndex, int weaponIndex)
    {
        suppressChange = true;
        try
        {
            if (rigIndex >= 0 && rigIndex < rigChoice.Items.Count) rigChoice.SelectedIndex = rigIndex;
            if (weaponIndex >= 0 && weaponIndex < weaponChoice.Items.Count) weaponChoice.SelectedIndex = weaponIndex;
        }
        finally { suppressChange = false; }
        if (Configured) RenderStage0();
    }

    public bool RenderStage0()
    {
        Bitmap bitmap = null;
        if (!RenderStage0Bitmap(DefaultWidth, DefaultHeight, out bitmap)) return false;
        Image old = canvas.Image;
        lastBitmap = bitmap;
        canvas.Image = bitmap;
        if (old != null && !ReferenceEquals(old, bitmap)) old.Dispose();
        return true;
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
        if (!Configured) { status.Text = "Stage 1 not available: no verified wpnpos.bin, converter manifests and chara_pd/chara_pc archives are configured."; return false; }
        try
        {
            string rigId = rigChoice.SelectedIndex == 1 ? DqixPlayerStage0Catalog.RigPc : DqixPlayerStage0Catalog.RigPd;
            string placement = weaponChoice.SelectedIndex == 1 ? DqixPlayerStage0Catalog.PlacementBack : DqixPlayerStage0Catalog.PlacementHand;
            DqixPlayerStage0Set set = DqixPlayerStage0Catalog.CreateSet(rigId);
            CancellationToken token = CancellationToken.None;
            List<string> baseNames = set.BaseMembers();
            List<DqixModelMesh> baseMeshes = new List<DqixModelMesh>();
            foreach (string member in baseNames) baseMeshes.Add(sources.Resolve(provider, member, token));
            List<DqixPlayerStage1Part> headCatalog = DqixPlayerStage1Catalog.HeadParts(rigId);
            List<DqixModelMesh> headMeshes = new List<DqixModelMesh>();
            foreach (DqixPlayerStage1Part part in headCatalog)
            {
                DqixModelMesh headMesh = sources.Resolve(provider, part.Member, token);
                if (String.Equals(part.Role, DqixPlayerStage1Catalog.RoleHair, StringComparison.Ordinal))
                    DqixPlayerStage1HairTextureLoader.Bind(headMesh, stage1.HairFor(rigId));
                headMeshes.Add(headMesh);
            }
            DqixModelMesh weaponMesh = sources.Resolve(provider, set.WeaponMember, token);
            byte[] nativeBytes = sources.ReadVerifiedNative(set.RigSourceMember);
            DqixPlayerStage0Sources.Member rigMember = sources.Require(set.RigSourceMember);
            DqixNsbmdModel rigModel = DqixNsbmd.Read(nativeBytes, rigMember.NativePath);
            DqixNativeBoneRig rig = DqixNativeBoneRig.FromModel(rigModel);
            DqixPlayerStage1Pose pose = new DqixPlayerStage1Pose();
            pose.RigId = rigId;
            pose.Mode = DqixPlayerStage1Catalog.PoseMode(rigId);
            pose.Note = DqixPlayerStage1Catalog.PoseNote(rigId);
            Matrix3D[] boneWorlds = null;
            if (pose.Mode == "Idle")
            {
                DqixNsbcaAnimation idle = stage1.IdleClip;
                int frame = DqixPlayerStage1Catalog.DefaultIdleFrame;
                pose.ClipMember = DqixPlayerStage1Catalog.PdIdleClipMember;
                pose.ClipName = DqixPlayerStage1Catalog.IdleClipName;
                pose.Frame = frame; pose.Frames = stage1.IdleFrames;
                pose.Evidence = stage1.IdleEvidence;
                boneWorlds = DqixPlayerStage1Animator.NativeWorlds(rigModel, idle, frame);
                for (int i = 0; i < baseNames.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    DqixPlayerStage0Sources.Member member = sources.Require(baseNames[i]);
                    string[] jointNames = DqixPlayerStage1Dae.JointNativeNames(member.DaePath, baseMeshes[i].JointParent.Length);
                    DqixPlayerStage1Animator.PoseDae(baseMeshes[i], jointNames, rigModel, idle, frame);
                }
            }
            else
            {
                pose.ClipMember = ""; pose.ClipName = ""; pose.Frame = 0; pose.Frames = 0;
                pose.Evidence = stage1.PcEvidence;
            }
            DqixPlayerStage0Attachment attachment = DqixPlayerStage0Attachments.Resolve(rigId, placement, weaponPositions);
            DqixNativeBone attachmentBone = rig.Require(attachment.BoneName);
            DqixNativeBone headBone = rig.Require(DqixPlayerStage1Catalog.BoneHead);
            Matrix3D attachmentBoneWorld = boneWorlds != null ? boneWorlds[attachmentBone.Index] : attachmentBone.World;
            Matrix3D headWorld = boneWorlds != null ? boneWorlds[headBone.Index] : headBone.World;
            DqixPlayerStage1Composition composition = DqixPlayerStage1Composer.Build(baseMeshes, headMeshes, weaponMesh, headWorld, attachment, attachmentBoneWorld, pose, token);
            List<DqixPlayerPreviewRenderPart> inputs = new List<DqixPlayerPreviewRenderPart>();
            inputs.Add(new DqixPlayerPreviewRenderPart
            {
                PartId = "stage1:" + rigId,
                Mesh = composition.Mesh,
                Binding = new DqixPlayerPreviewPartBinding { PartId = "stage1:" + rigId, MaterialBinding = "stage1" }
            });
            bitmap = DqixPlayerPreviewRenderAdapter.RenderRestPose(inputs, viewCamera, width, height, BackgroundR, BackgroundG, BackgroundB, token);
            lastStage1Composition = composition;
            int baseParts = 0, headParts = 0;
            foreach (DqixModelMesh mesh in baseMeshes) baseParts += mesh.Parts.Count;
            foreach (DqixModelMesh mesh in headMeshes) headParts += mesh.Parts.Count;
            List<string> headLabels = new List<string>();
            foreach (DqixPlayerStage1Part headPart in headCatalog) headLabels.Add(headPart.Role.ToLowerInvariant() + " " + headPart.Member);
            string headText = String.Join(" + ", headLabels.ToArray());
            DqixPlayerStage1HairTexture hair = stage1.HairFor(rigId);
            string poseText = pose.Mode == "Idle"
                ? String.Format(CultureInfo.InvariantCulture, "Idle {0} \"{1}\" frame {2}/{3}", pose.ClipMember, pose.ClipName, pose.Frame, pose.Frames)
                : "Rest pose (chara_pc.gp2 carries " + stage1.PcClips + " NSBCA, " + stage1.PcBcfgs + " BCFG)";
            status.Text = String.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | {2} -> bone {3} at ({4:0.00}, {5:0.00}, {6:0.00}) | base {7} ({8} parts) + head {9} ({10} parts, bone {11}) + sword {12} ({13} parts) | {14} | bg RGB {15},{16},{17} | wpnpos.bin sha256 {18}...{19} | exact d_<->p_ pairs in manifests: {20} | {21} | {22}",
                set.DisplayName, poseText, placement, composition.BoneName, composition.WeaponOrigin.X, composition.WeaponOrigin.Y, composition.WeaponOrigin.Z,
                String.Join(" + ", baseNames.ToArray()), baseParts, headText, headParts, DqixPlayerStage1Catalog.BoneHead, set.WeaponMember, composition.WeaponPartCount,
                hair.Evidence, BackgroundR, BackgroundG, BackgroundB,
                DqixWeaponPositionTable.ExpectedSha256.Substring(0, 8), DqixWeaponPositionTable.ExpectedSha256.Substring(56), pairCount, composition.Evidence, pose.Note);
            return true;
        }
        catch (Exception ex)
        {
            status.Text = "Stage 1 render rejected: " + ex.Message;
            return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (lastBitmap != null) { lastBitmap.Dispose(); lastBitmap = null; }
            Image image = canvas.Image; canvas.Image = null; if (image != null) image.Dispose();
        }
        base.Dispose(disposing);
    }
}
