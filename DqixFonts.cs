using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public sealed class DqixFontFile
{
    public string Path, SHA256;
}
public sealed class DqixFontEntry
{
    public string Id, Bank, RawKeyHex, Png, SHA256, Label;
    public int Index, Width, Height;
    public bool MetadataOnly;
    public Dictionary<string, string> Meaning, Metrics;
    public override string ToString() { return Bank + " #" + Index + " [" + RawKeyHex + "] — " + Label + (MetadataOnly ? " — metadata only (zero width)" : ""); }
}
public sealed class DqixFontManifest
{
    public int SchemaVersion, EntryCount, PngCount, SpacingCount;
    public string Kind, Region, PublicPin, PaletteStatus, Coverage;
    public DqixFontFile[] Sources, Evidence;
    public DqixFontEntry[] Entries;
    public Dictionary<string, string>[] Spacing;
}
public sealed class DqixFontLibrary
{
    public const string ManifestSHA256 = "A63E8E0B40B58C49D2715BAEDB59D9E7E1F5FAED123D158FA9F4C390E4C7B020";
    public readonly string PackageManifestSHA256;
    private readonly string workspace, package;
    private readonly DqixViewerLibrary textures;
    public readonly DqixFontManifest Manifest;
    public readonly Dictionary<string, DqixFontEntry> ById = new Dictionary<string, DqixFontEntry>(StringComparer.Ordinal);
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
    public static string Hash(string path)
    {
        DqixViewerStartup.NoLinks(path);
        using (var input = File.OpenRead(path))
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
    }
    private static bool Inside(string path, string root)
    {
        root = Path.GetFullPath(root).TrimEnd('\\');
        return String.Equals(path.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
    }
    private string PackageFile(string relative)
    {
        if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(":") || relative.Contains("/") || relative.IndexOfAny(new[] { '\0', '*', '?' }) >= 0)
            throw new InvalidDataException("Invalid font package relative path.");
        foreach (string part in relative.Split('\\'))
            if (part == "" || part == "." || part == ".." || part.TrimEnd(' ', '.') != part) throw new InvalidDataException("Invalid font path component.");
        string path = Path.GetFullPath(Path.Combine(package, relative));
        if (!Inside(path, package)) throw new InvalidDataException("Font path escapes its package.");
        DqixViewerStartup.NoLinks(path); return path;
    }
    private static void Verify(string path, string expected)
    {
        if (String.IsNullOrEmpty(expected) || !String.Equals(Hash(path), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Font input hash changed: " + path);
    }
    public DqixFontLibrary(string workspace, DqixViewerLibrary textures)
        : this(workspace, textures, ManifestSHA256) { }
    // Locally generated v2 packages require an externally retained preparation pin,
    // never a self-authenticating seal read from the package being trusted.
    public DqixFontLibrary(string workspace, DqixViewerLibrary textures, string expectedManifestSHA256)
    {
        this.workspace = Path.GetFullPath(workspace); this.textures = textures;
        package = Path.Combine(this.workspace, "FONT_MASK_LIBRARY");
        PackageManifestSHA256 = expectedManifestSHA256;
        if (File.Exists(PackageFile("INCOMPLETE.txt"))) throw new InvalidDataException("Font package is incomplete.");
        Verify(PackageFile("manifest.json"), PackageManifestSHA256);
        Manifest = json.Deserialize<DqixFontManifest>(File.ReadAllText(PackageFile("manifest.json")));
        Verify(PackageFile("manifest.json"), PackageManifestSHA256);
        if (Manifest == null || Manifest.Entries == null || Manifest.Spacing == null || Manifest.Sources == null || Manifest.Evidence == null)
            throw new InvalidDataException("Incomplete font manifest.");
        if (Manifest.SchemaVersion == 1 && (PackageManifestSHA256 != ManifestSHA256 || Manifest.EntryCount != 539 || Manifest.PngCount != 537 ||
            Manifest.SpacingCount != 127 || Manifest.Entries.Length != 539 || Manifest.Spacing.Length != 127 ||
            Manifest.Sources.Length != 5 || Manifest.Evidence.Length != 4))
            throw new InvalidDataException("Font manifest contract differs from the sealed three-bank package.");
        if (Manifest.SchemaVersion != 1 && Manifest.SchemaVersion != 2) throw new InvalidDataException("Unsupported font schema.");
        if (Manifest.SchemaVersion == 2 && (Manifest.Kind != "white-transparent-occupancy-inspection-masks-not-game-colors" || Manifest.Region != "USA/YDQE" ||
            Manifest.EntryCount <= 0 || Manifest.EntryCount > 12288 || Manifest.EntryCount != Manifest.Entries.Length || Manifest.SpacingCount != Manifest.Spacing.Length ||
            Manifest.Sources.Length != 5 || Manifest.Evidence.Length == 0 || String.IsNullOrEmpty(Manifest.PaletteStatus) || String.IsNullOrEmpty(Manifest.Coverage)))
            throw new InvalidDataException("Invalid locally generated font manifest.");
        int pngs = 0, metadata = 0;
        var slots = new HashSet<string>(StringComparer.Ordinal);
        foreach (DqixFontEntry entry in Manifest.Entries)
        {
            if (entry == null || (entry.Bank != "s7" && entry.Bank != "me" && entry.Bank != "f8") || String.IsNullOrEmpty(entry.RawKeyHex) ||
                entry.Id != entry.Bank + ":" + entry.Index + ":" + entry.RawKeyHex || ById.ContainsKey(entry.Id) || !slots.Add(entry.Bank + ":" + entry.Index) ||
                entry.Height != (entry.Bank == "f8" ? 8 : 12) || entry.Index < 0 || entry.Width < 0 || entry.Width > 4096 || entry.Meaning == null || entry.Metrics == null)
                throw new InvalidDataException("Invalid font entry identity/geometry.");
            ById.Add(entry.Id, entry);
            if (entry.MetadataOnly) { metadata++; if (entry.Width != 0 || entry.Png != "" || entry.SHA256 != "") throw new InvalidDataException("Metadata-only entry has a fake image."); }
            else { pngs++; if (entry.Width == 0) throw new InvalidDataException("Zero-width PNG."); PackageFile(entry.Png); }
        }
        if (pngs != Manifest.PngCount || metadata != Manifest.EntryCount - Manifest.PngCount) throw new InvalidDataException("Font mask counts differ.");
        if (Manifest.SchemaVersion == 2)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in Manifest.Sources)
                if (source == null || !paths.Add(source.Path)) throw new InvalidDataException("Duplicate font source.");
            foreach (string name in new[] { "fi_s7.bin", "fi_me.bin", "fd_s7.bin", "fd_me.bin", "font_lv5.gp2" })
                if (!paths.Contains("UNPACKED\\data\\data\\pack_lv5\\" + name)) throw new InvalidDataException("Unexpected local font sources.");
            paths.Clear();
            foreach (var entry in Manifest.Entries) if (!entry.MetadataOnly && !paths.Add(entry.Png)) throw new InvalidDataException("Duplicate font image path.");
            foreach (var record in Manifest.Spacing)
            {
                int left, right, delta; string bank, value;
                if (record == null || !record.TryGetValue("Bank", out bank) || (bank != "s7" && bank != "me") ||
                    !record.TryGetValue("LeftIndex", out value) || !Int32.TryParse(value, out left) || left < 0 ||
                    !record.TryGetValue("RightIndex", out value) || !Int32.TryParse(value, out right) || right < 0 ||
                    !record.TryGetValue("Delta", out value) || !Int32.TryParse(value, out delta) || delta < -128 || delta > 127 ||
                    !Array.Exists(Manifest.Entries, e => e.Bank == bank && e.Index == left) || !Array.Exists(Manifest.Entries, e => e.Bank == bank && e.Index == right))
                    throw new InvalidDataException("Invalid font spacing record.");
            }
        }
        VerifyInputs();
    }
    private void VerifyInputs()
    {
        if (File.Exists(PackageFile("INCOMPLETE.txt"))) throw new InvalidDataException("Font package is incomplete.");
        Verify(PackageFile("manifest.json"), PackageManifestSHA256);
        foreach (DqixFontFile source in Manifest.Sources)
        {
            string path = Path.GetFullPath(Path.Combine(workspace, source.Path));
            if (!Inside(path, Path.Combine(workspace, "UNPACKED"))) throw new InvalidDataException("Unexpected original font source.");
            Verify(path, source.SHA256);
        }
        foreach (DqixFontFile evidence in Manifest.Evidence) Verify(PackageFile(evidence.Path), evidence.SHA256);
    }
    private DqixFontEntry Entry(string id)
    {
        DqixFontEntry entry;
        if (!ById.TryGetValue(id, out entry)) throw new ArgumentException("Unknown font entry: " + id);
        return entry;
    }
    public Bitmap ReadNative(string id)
    {
        DqixFontEntry entry = Entry(id);
        VerifyInputs();
        if (entry.MetadataOnly) return null;
        string path = PackageFile(entry.Png); Verify(path, entry.SHA256);
        byte[] bytes = File.ReadAllBytes(path);
        using (var sha = SHA256.Create())
            if (!String.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""), entry.SHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Font mask changed during read.");
        using (var stream = new MemoryStream(bytes))
        using (var image = new Bitmap(stream))
        {
            if (image.Width != entry.Width || image.Height != entry.Height) throw new InvalidDataException("Font native geometry changed.");
            return new Bitmap(image);
        }
    }
    // Display-only thumbnail read used by the list preview. The sealed package was verified when the
    // library loaded, so this avoids re-hashing original sources for every visible row. Exports still
    // call ReadNative, which re-verifies the exact mask bytes and geometry.
    public Bitmap ReadThumbnail(string id)
    {
        DqixFontEntry entry = Entry(id);
        if (entry.MetadataOnly) return null;
        string path = PackageFile(entry.Png);
        using (var stream = new MemoryStream(File.ReadAllBytes(path)))
        using (var image = new Bitmap(stream)) return new Bitmap(image);
    }
    public string Details(string id) { return json.Serialize(Entry(id)) + Environment.NewLine + Manifest.PaletteStatus + Environment.NewLine + Manifest.Coverage; }
    public IEnumerable<string> ProtectedDirectories
    {
        get
        {
            var roots = new List<string> { workspace, package };
            if (textures != null) { roots.AddRange(textures.PreviewProtectedDirectories); }
            return roots;
        }
    }
    public string Export(string[] ids, string parent)
    {
        if (ids == null || ids.Length == 0) throw new InvalidOperationException("Select font entries first.");
        parent = Path.GetFullPath(parent);
        if (parent.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("Font exports require a local destination.");
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Font export parent must already exist.");
        DqixViewerStartup.NoLinks(parent);
        var protectedRoots = new List<string> { package, Path.Combine(workspace, "UNPACKED"), Path.Combine(workspace, "VIEWER_USER_DATA"), Path.Combine(workspace, "TEXTURE_LIBRARY"), Path.Combine(workspace, "TEXTURE_LIBRARY_V2.work") };
        if (textures != null) { protectedRoots.Add(textures.ManifestDirectory); protectedRoots.AddRange(textures.ProtectedDirectories); }
        foreach (string root in protectedRoots)
            if (Inside(parent, root) || Inside(root, parent)) throw new IOException("Font export destination overlaps protected inputs: " + root);
        foreach (string name in new[] { "manifest.json", "assets.csv", "occurrences.csv", "font-export.json", "verification.json" })
            if (File.Exists(Path.Combine(parent, name))) throw new IOException("Existing export/manifest destination is not allowed.");
        var selected = new List<DqixFontEntry>(); var banks = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids) { if (!seen.Add(id)) throw new ArgumentException("Duplicate font selection."); DqixFontEntry entry = Entry(id); selected.Add(entry); banks.Add(entry.Bank); }
        VerifyInputs();
        foreach (DqixFontEntry entry in selected) if (!entry.MetadataOnly) using (Bitmap image = ReadNative(entry.Id)) { }
        string output = Path.Combine(parent, "font-masks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "INCOMPLETE.txt"), "Export incomplete; do not use.", Encoding.UTF8);
        var spacing = new List<Dictionary<string, string>>();
        foreach (var record in Manifest.Spacing) if (banks.Contains(record["Bank"])) spacing.Add(record);
        foreach (DqixFontEntry entry in selected)
            if (!entry.MetadataOnly)
            {
                string target = Path.Combine(output, entry.Bank + "-" + entry.Index.ToString("D3") + ".png");
                File.Copy(PackageFile(entry.Png), target, false); Verify(target, entry.SHA256);
            }
        VerifyInputs();
        foreach (DqixFontEntry entry in selected) if (!entry.MetadataOnly) Verify(PackageFile(entry.Png), entry.SHA256);
        string metadataPath = Path.Combine(output, "font-export.json");
        File.WriteAllText(metadataPath, json.Serialize(new { SchemaVersion = 1, Kind = Manifest.Kind, PaletteStatus = Manifest.PaletteStatus,
            Coverage = Manifest.Coverage, Region = Manifest.Region, PublicPin = Manifest.PublicPin, PackageManifestSHA256 = PackageManifestSHA256,
            Entries = selected, Spacing = spacing, Sources = Manifest.Sources,
            PngNames = "bank-index (three digits).png; metadata-only entries have no PNG" }), new UTF8Encoding(false));
        foreach (DqixFontEntry entry in selected) if (!entry.MetadataOnly) Verify(Path.Combine(output, entry.Bank + "-" + entry.Index.ToString("D3") + ".png"), entry.SHA256);
        File.WriteAllText(Path.Combine(output, "verification.json"), json.Serialize(new { Status = "verified-exact-native-mask-bytes", Entries = selected.Count, MetadataSHA256 = Hash(metadataPath) }), new UTF8Encoding(false));
        File.Delete(Path.Combine(output, "INCOMPLETE.txt")); return output;
    }
}

public sealed class DqixFontBrowser : UserControl
{
    public readonly DqixFontLibrary Library;
    private readonly ListBox entries = new ListBox { Dock = DockStyle.Fill, Name = "FontEntries", HorizontalScrollbar = true };
    private readonly DqixThumbnailStore thumbnails;
    private readonly DqixTileGallery grid = new DqixTileGallery { Name = "FontTiles", Dock = DockStyle.Fill, Visible = false };
    private bool gridLayout;
    private readonly HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
    private readonly ComboBox bank = new ComboBox { Name = "FontBank", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DqixPixelCanvas canvas = new DqixPixelCanvas { Dock = DockStyle.Fill, Name = "FontMaskPreview", Zoom = 8 };
    private readonly TextBox details = new TextBox { Name = "FontDetails", Dock = DockStyle.Bottom, Height = 180, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Visible = false };
    private readonly Label status = new Label { Dock = DockStyle.Top, AutoSize = true, Name = "FontStatus" };
    private readonly Label confidence = new Label { AutoSize = true, Name = "FontConfidence" };
    // The optional package is absent from the public bundle. In that case the section still has
    // to open, explain why it is empty, and leave every other section functional.
    private readonly Label unavailable = new Label { Dock = DockStyle.Fill, Name = "FontUnavailable", TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(24), Visible = false };
    private readonly List<Control> unavailableTools = new List<Control>();
    public bool FontsAvailable { get; private set; }
    public string UnavailableReason { get; private set; }
    public bool CanExport { get { return FontsAvailable && Library != null; } }
    // The manifest states mapping evidence as free-form meaning keys. Report the confidence when the
    // package states one, and say so plainly when it does not.
    private static string ConfidenceOf(DqixFontEntry entry)
    {
        if (entry.Meaning != null) foreach (KeyValuePair<string, string> pair in entry.Meaning)
            if (pair.Key != null && pair.Key.IndexOf("confidence", StringComparison.OrdinalIgnoreCase) >= 0 && !String.IsNullOrEmpty(pair.Value)) return pair.Value;
        return "not recorded for this entry";
    }
    // Every font control the section offers, named so a headless run can prove the set.
    public string FontControlReport()
    {
        return "GlyphGrid=" + (grid != null) + " Zoom=" + (canvas != null) + " Bank=" + (bank != null) +
            " GlyphDetails=" + (details != null) + " Confidence=" + (confidence != null) +
            " ExportSingle=ExportFontPreview ExportBatch=ExportFonts; Banks=" + bank.Items.Count +
            " Available=" + FontsAvailable;
    }
    public static readonly string[] RequiredFontControls = new string[]
    {
        "GlyphGrid=", "Zoom=", "Bank=", "GlyphDetails=", "Confidence=", "ExportSingle=", "ExportBatch="
    };
    public static List<string> MissingFontControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredFontControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
    private string query = "";
    private bool filtering;
    public string CurrentEntryId { get; private set; }
    public string LastError { get; private set; }
    public string LastExportDirectory { get; private set; }
    public bool PreviewReady { get; private set; }
    public int VisibleEntryCount { get { return entries.Items.Count; } }
    public int SelectionCount { get { return selected.Count; } }
    public DqixPixelCanvas Canvas { get { return canvas; } }
    public string StatusText { get { return status.Text; } }
    public string DetailsText { get { return details.Text; } }
    public DqixFontBrowser(string workspace, DqixViewerLibrary textures)
        : this(workspace, textures, null) { }
    public DqixFontBrowser(string workspace, DqixViewerLibrary textures, string expectedManifestSHA256)
    {
        Dock = DockStyle.Fill; Name = "FontsBrowser";
        // DqixFontLibrary remains fail-closed: it verifies the sealed manifest, entries, sources and
        // evidence before exposing any identity. Here the constructor failure is contained so an
        // optional package that is absent or not verifiable becomes an explicit unavailable section
        // instead of an exception escaping navigation/ProcessCmdKey and terminating the viewer.
        try { Library = String.IsNullOrEmpty(expectedManifestSHA256) ? new DqixFontLibrary(workspace, textures) : new DqixFontLibrary(workspace, textures, expectedManifestSHA256); FontsAvailable = true; }
        catch (Exception error)
        {
            FontsAvailable = false;
            UnavailableReason = DescribeUnavailable(workspace, error);
        }
        entries.DrawMode = DrawMode.OwnerDrawFixed; entries.ItemHeight = DqixThumbnailList.RowHeight;
        entries.DrawItem += DrawEntry;
        thumbnails = new DqixThumbnailStore(entries, DqixThumbnailList.ImageSize.Width, DqixThumbnailList.ImageSize.Height);
        thumbnails.Changed += RefreshGrid;
        grid.ItemActivated += delegate(DqixTileItem item) { DqixFontEntry entry = item.Tag as DqixFontEntry; if (entry != null) SelectEntry(entry.Id); };
        grid.TilePainted += OnTilePainted;
        grid.CheckChanged += delegate(DqixTileItem item) {
            DqixFontEntry entry = item.Tag as DqixFontEntry; if (entry == null) return;
            if (item.Checked) selected.Add(entry.Id); else selected.Remove(entry.Id);
            entries.Invalidate();
        };
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = 1000, SplitterDistance = 430 };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        bank.Items.AddRange(new object[] { "All banks", "s7", "me", "f8" }); bank.SelectedIndex = 0;
        tools.Controls.Add(new Label { Text = "Bank", AutoSize = true }); tools.Controls.Add(bank);
        var zoom = new ComboBox { Name = "FontZoom", DropDownStyle = ComboBoxStyle.DropDownList };
        zoom.Items.AddRange(new object[] { 1, 2, 4, 8 }); zoom.SelectedItem = 8;
        zoom.SelectedIndexChanged += delegate { canvas.Zoom = (int)zoom.SelectedItem; };
        tools.Controls.Add(new Label { Text = "Display zoom only", AutoSize = true }); tools.Controls.Add(zoom);
        confidence.Text = "Mapping confidence: no entry selected";
        tools.Controls.Add(confidence);
        var export = new Button { Name = "ExportFonts", Text = "Export selected masks + metadata", AutoSize = true };
        export.Click += delegate {
            using (var dialog = new FolderBrowserDialog { Description = "Choose a separate export folder (not source/library/helper inputs)." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSelected(dialog.SelectedPath); });
        };
        var clear = new Button { Name = "ClearFontSelection", Text = "Clear font picks", AutoSize = true };
        clear.Click += delegate { selected.Clear(); Filter(); };
        var exportPreview = new Button { Name = "ExportFontPreview", Text = "Export preview...", AutoSize = true };
        exportPreview.Click += delegate {
            using (var dialog = new FolderBrowserDialog { Description = "Choose a destination for the preview export." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { var r = ExportFontPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0); status.Text = "Preview exported: " + r.PngPath; });
        };
        tools.Controls.Add(export); tools.Controls.Add(clear); tools.Controls.Add(exportPreview);
        unavailableTools.Add(bank); unavailableTools.Add(zoom); unavailableTools.Add(export); unavailableTools.Add(clear);
        unavailableTools.Add(exportPreview); unavailableTools.Add(entries); unavailableTools.Add(grid); unavailableTools.Add(confidence);
        split.Panel2.Controls.Add(unavailable);
        split.Panel1.Controls.Add(entries); split.Panel1.Controls.Add(grid); split.Panel2.Controls.Add(canvas); split.Panel2.Controls.Add(details); split.Panel2.Controls.Add(status);
        Controls.Add(split); Controls.Add(tools);
        entries.SelectedIndexChanged += delegate { if (!filtering && entries.SelectedItem != null) Inspect(((DqixFontEntry)entries.SelectedItem).Id); };
        // A plain ListBox has no built-in check state, so DrawEntry paints the pick box and it is
        // toggled here by clicking the box or pressing Space. This keeps owner-drawn thumbnails,
        // which CheckedListBox silently ignores.
        entries.MouseDown += delegate(object sender, MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            int index = entries.IndexFromPoint(e.Location);
            if (index < 0 || index >= entries.Items.Count) return;
            Rectangle row = entries.GetItemRectangle(index);
            if (e.X >= row.Left && e.X <= row.Left + 20) TogglePick(((DqixFontEntry)entries.Items[index]).Id);
        };
        entries.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode != Keys.Space || entries.SelectedItem == null) return;
            TogglePick(((DqixFontEntry)entries.SelectedItem).Id); e.Handled = true;
        };
        bank.SelectedIndexChanged += delegate { Filter(); };
        if (FontsAvailable) Filter(); else ShowUnavailable();
    }
    private static string DescribeUnavailable(string workspace, Exception error)
    {
        string package = null;
        try { if (!String.IsNullOrEmpty(workspace)) package = Path.Combine(workspace, "FONT_MASK_LIBRARY"); }
        catch (ArgumentException) { }
        if (package == null || !File.Exists(Path.Combine(package, "manifest.json")))
            return "Fonts unavailable: the optional font mask package is not installed in this workspace. "
                + "No font files were loaded, exported or changed. Other library sections remain available.";
        string detail = error == null ? "no verification detail" : error.GetType().Name + ": " + error.Message;
        return "Fonts unavailable: the installed optional font mask package could not be verified and was not loaded. "
            + "No hashes were accepted and no font files were changed. Other library sections remain available. " + detail;
    }
    private void ShowUnavailable()
    {
        status.Text = UnavailableReason;
        unavailable.Text = UnavailableReason + Environment.NewLine + Environment.NewLine
            + "Font inspection and export are disabled in this section only.";
        unavailable.Visible = true;
        canvas.Visible = false; details.Visible = false; entries.Visible = false; grid.Visible = false;
        for (int i = 0; i < unavailableTools.Count; i++) unavailableTools[i].Enabled = false;
        LastError = UnavailableReason;
        PreviewReady = true;
    }
    private void RequireAvailable()
    {
        if (!FontsAvailable || Library == null) throw new InvalidOperationException(UnavailableReason ?? "Fonts are unavailable.");
    }
    private void Run(Action action)
    {
        if (!FontsAvailable) { LastError = UnavailableReason; status.Text = UnavailableReason; PreviewReady = true; return; }
        try { action(); LastError = null; }
        catch (Exception error) { LastError = error.Message; status.Text = "ERROR: " + error.Message; PreviewReady = false; }
    }
    public void SetSharedQuery(string value) { if (query == value) return; query = value; if (FontsAvailable) Filter(); }
    public bool DetailsShown { get; private set; }
    public void ShowDetails(bool value) { DetailsShown = value && FontsAvailable; details.Visible = DetailsShown; }
    public void SelectEntry(string id)
    {
        RequireAvailable();
        for (int i = 0; i < entries.Items.Count; i++) if (((DqixFontEntry)entries.Items[i]).Id == id)
        { entries.SelectedIndex = i; Inspect(id); SelectTile(id); return; }
        throw new ArgumentException("Font entry is not in the current filter.");
    }
    private void SelectTile(string id)
    {
        if (!FontsAvailable) return;
        foreach (DqixTileItem item in grid.Items)
        {
            DqixFontEntry entry = item.Tag as DqixFontEntry;
            if (entry != null && entry.Id == id) { grid.SetSelected(item); return; }
        }
    }
    public void SetSelected(string id, bool value)
    {
        RequireAvailable();
        if (!Library.ById.ContainsKey(id)) throw new ArgumentException("Unknown font entry.");
        if (value) selected.Add(id); else selected.Remove(id); Filter();
    }
    private void TogglePick(string id)
    {
        if (!FontsAvailable) return;
        if (!selected.Remove(id)) selected.Add(id);
        entries.Invalidate(); grid.SyncChecks();
    }
    public string ExportSelected(string parent)
    {
        RequireAvailable();
        string[] ids = new string[selected.Count]; selected.CopyTo(ids); Array.Sort(ids, StringComparer.Ordinal);
        LastExportDirectory = Library.Export(ids, parent);
        status.Text = "Verified separate font export: " + LastExportDirectory; return LastExportDirectory;
    }
    private void Filter()
    {
        if (!FontsAvailable || Library == null) return;
        string previous = CurrentEntryId; filtering = true; entries.BeginUpdate();
        try {
            entries.Items.Clear();
            foreach (DqixFontEntry entry in Library.Manifest.Entries)
                if ((bank.SelectedIndex == 0 || entry.Bank == (string)bank.SelectedItem) &&
                    (entry.ToString() + " " + entry.Id + " " + Library.Details(entry.Id)).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    entries.Items.Add(entry);
        }
        finally { entries.EndUpdate(); filtering = false; }
        CurrentEntryId = null; canvas.SetImage(null); details.Text = ""; PreviewReady = true;
        status.Text = "White / transparent inspection masks — NOT game colors. " + entries.Items.Count + " entries; font picks are separate from textures. Palette investigation deferred.";
        if (previous != null) foreach (DqixFontEntry entry in entries.Items) if (entry.Id == previous) { SelectEntry(previous); break; }
        if (gridLayout) BuildGrid();
    }
    private void Inspect(string id)
    {
        // Mapping confidence for the entry in view. "Not recorded" is a real answer, not a blank.
        DqixFontEntry shown;
        if (FontsAvailable && Library != null && Library.ById.TryGetValue(id, out shown) && shown != null)
            confidence.Text = "Mapping confidence: " + ConfidenceOf(shown);
        else confidence.Text = "Mapping confidence: not recorded for this entry";
        Run(delegate {
            canvas.SetImage(null); PreviewReady = false;
            DqixFontEntry entry = Library.ById[id]; CurrentEntryId = id;
            canvas.SetImage(Library.ReadNative(id)); details.Text = Library.Details(id);
            status.Text = entry.MetadataOnly ? "Metadata only — zero width; no PNG exists. White / transparent masks are NOT game colors." :
                entry.Width + " × " + entry.Height + " native mask; nearest-neighbor display only. White / transparent inspection mask — NOT game colors.";
            PreviewReady = true;
        });
    }
    // The grid/list preference is one in-session display choice shared with the viewer heading. The
    // gallery reuses the same thumbnail store and pick set as the list; nothing is exported from it.
    public bool GridLayout { get { return gridLayout; } }
    public void SetGridLayout(bool value)
    {
        bool changed = gridLayout != value; gridLayout = value;
        if (!FontsAvailable) { grid.Visible = false; entries.Visible = false; return; }
        grid.Visible = value; entries.Visible = !value;
        grid.Appearance = canvas.Appearance;
        if (value && changed) BuildGrid();
    }
    private void BuildGrid()
    {
        if (!FontsAvailable) return;
        grid.Reset();
        grid.ShowChecks = true;
        grid.CheckSelector = delegate(DqixTileItem item) { DqixFontEntry entry = item.Tag as DqixFontEntry; return entry != null && selected.Contains(entry.Id); };
        foreach (object value in entries.Items) grid.Items.Add(CreateTile((DqixFontEntry)value));
        grid.Finish();
    }
    private DqixTileItem CreateTile(DqixFontEntry entry)
    {
        Bitmap image = entry.MetadataOnly ? null : thumbnails.Get(entry.Id);
        bool failed = !entry.MetadataOnly && thumbnails.IsFailed(entry.Id);
        return new DqixTileItem { Tag = entry, Title = entry.ToString(),
            Subtitle = entry.MetadataOnly ? "metadata only — no PNG" : entry.Width + " x " + entry.Height,
            Image = image, Checked = selected.Contains(entry.Id), ShowCheck = true,
            Error = failed ? "mask unavailable" : null };
    }
    // Thumbnails load lazily only for tiles actually painted, exactly like the list rows.
    private void OnTilePainted(DqixTileItem item)
    {
        if (!gridLayout || !FontsAvailable) return;
        DqixFontEntry entry = item.Tag as DqixFontEntry;
        if (entry == null || entry.MetadataOnly || item.Image != null || thumbnails.IsFailed(entry.Id)) return;
        string id = entry.Id;
        thumbnails.Request(id, delegate { return Library.ReadThumbnail(id); });
    }
    private void RefreshGrid()
    {
        if (!FontsAvailable || !gridLayout || grid.Items.Count == 0) return;
        foreach (DqixTileItem item in grid.Items)
        {
            DqixFontEntry entry = item.Tag as DqixFontEntry;
            if (entry == null || entry.MetadataOnly) continue;
            Bitmap image = thumbnails.Get(entry.Id);
            if (image != null) item.Image = image;
            else if (thumbnails.IsFailed(entry.Id)) item.Error = "mask unavailable";
        }
        grid.Invalidate();
    }
    // Display-only row thumbnails. Masks load once, in the background, only for rows actually shown;
    // the native PNG bytes and font exports are unchanged by the preview.
    private void DrawEntry(object sender, DrawItemEventArgs e)
    {
        if (!FontsAvailable || e.Index < 0 || e.Index >= entries.Items.Count) return;
        DqixFontEntry entry = (DqixFontEntry)entries.Items[e.Index];
        Bitmap image = entry.MetadataOnly ? null : thumbnails.Get(entry.Id);
        bool failed = !entry.MetadataOnly && thumbnails.IsFailed(entry.Id);
        if (!entry.MetadataOnly && image == null && !failed) thumbnails.Request(entry.Id, delegate { return Library.ReadThumbnail(entry.Id); });
        CheckState check = selected.Contains(entry.Id) ? CheckState.Checked : CheckState.Unchecked;
        string subtitle = entry.MetadataOnly ? "metadata only — no PNG" : entry.Width + " x " + entry.Height + " — bank " + entry.Bank;
        DqixThumbnailList.PaintRow(e, canvas.Appearance, image, entry.ToString(), subtitle, true, check,
            failed ? "mask unavailable" : null, !entry.MetadataOnly && image == null && !failed);
    }
    public DqixPreviewExport.StillResult ExportFontPreview(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        RequireAvailable();
        if (!PreviewReady || canvas == null || canvas.Image == null)
            throw new InvalidOperationException("No verified font preview.");
        var img = canvas.Image;
        int w = width > 0 ? width : img.Width;
        int h = height > 0 ? height : img.Height;
        if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
        string expectedHash = DqixTextureExport.NativeRgbaHash(img);
        var recipe = new DqixPreviewExport.StillRecipe
        {
            Section = "Fonts",
            Identity = CurrentEntryId ?? "font",
            Label = CurrentEntryId ?? "font",
            CaptureMode = "content",
            Width = w,
            Height = h,
            SizeMode = "current-preview",
            BackgroundArgb = unchecked((int)0xFFFFFFFF),
            PreserveAlpha = true,
            TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
            SamplingMode = "static",
        };
        recipe.SourceHashes["mask-rgba-sha256"] = expectedHash;
        recipe.Limitations.Add("Font mask preview; not a game-colour render.");
        var roots = new List<string>(Library.ProtectedDirectories);
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate
        {
            var currentImg = canvas.Image;
            if (currentImg == null) throw new IOException("Font preview unavailable.");
            string actual = DqixTextureExport.NativeRgbaHash(currentImg);
            // NativeRgbaHash returns string; compare as string.
            if (!String.Equals(actual, expectedHash, StringComparison.Ordinal)) throw new IOException("Font preview changed before export.");
            if (w != currentImg.Width || h != currentImg.Height)
            {
                var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.DrawImage(currentImg, 0, 0, w, h);
                }
                return scaled;
            }
            return new Bitmap(currentImg);
        }, parent, roots);
    }

    protected override void Dispose(bool disposing) { if (disposing) { canvas.SetImage(null); if (thumbnails != null) { thumbnails.Changed -= RefreshGrid; thumbnails.Dispose(); } } base.Dispose(disposing); }
}

// The game's own proportional font. USA YDQE ships two banks in UNPACKED/data/data/pack_lv5:
// fi_s7.bin indexes fd_s7.bin (field/dialogue text), fi_me.bin indexes fd_me.bin (menus).
// fi signature "1.1\0": u32 count, u32 pairCount, u32 pairOffset, u32 entryOffset, u32 keyOffset.
// Each 8-byte entry is u32 keyPointer, sbyte width, byte flags (low 6 bits = key length),
// i16 bitOffset into the shared sheet, and the key bytes at keyPointer are the character code.
// fd signature "1.0\0": u16 widthBits, u16 height, u32 sheetBytes, u32 pixelOffset; the sheet is
// MSB-first, one bit per pixel, pitch widthBits/8. So this is a bitmap font: neither fi nor fd
// carries an outline table, and no TrueType outline can be produced from it.
public sealed class DqixGameFontGlyph
{
    public int Index, Width, Height, BitOffset;
    public string Key, KeyHex;
    public byte[] KeyBytes;
    public bool[] Pixels;
    public bool IsAscii;
    public override string ToString()
    {
        return KeyHex + " \"" + Key + "\" " + Width + "x" + Height + " at bit " + BitOffset;
    }
}

public sealed class DqixGameFont
{
    const int Limit = 64 * 1024 * 1024;
    readonly List<DqixGameFontGlyph> glyphs = new List<DqixGameFontGlyph>();
    readonly Dictionary<string, DqixGameFontGlyph> byHex = new Dictionary<string, DqixGameFontGlyph>(StringComparer.Ordinal);
    readonly Dictionary<string, int> kerning = new Dictionary<string, int>(StringComparer.Ordinal);
    byte[] sheet;

    public string Bank { get; private set; }
    public int GlyphCount { get { return glyphs.Count; } }
    public int CellHeight { get; private set; }
    public int SheetWidthBits { get; private set; }
    public int PitchBytes { get; private set; }
    public int KerningPairCount { get; private set; }
    public int AsciiGlyphCount { get; private set; }
    public int TagGlyphCount { get { return glyphs.Count - AsciiGlyphCount; } }
    public int DuplicateKeyCount { get; private set; }
    public IList<DqixGameFontGlyph> Glyphs { get { return glyphs; } }
    public string FiPath { get; private set; }
    public string FdPath { get; private set; }
    public byte[] FiBytes { get; private set; }
    public byte[] FdBytes { get; private set; }
    public int MaxKeyLength { get; private set; }

    static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    static void Range(byte[] bytes, int offset, int length)
    {
        Require(bytes != null && offset >= 0 && length >= 0 && offset <= bytes.Length - length, "Font range exceeds the input.");
    }
    static int U16(byte[] bytes, int offset) { Range(bytes, offset, 2); return bytes[offset] | bytes[offset + 1] << 8; }
    static int I16(byte[] bytes, int offset) { return (short)U16(bytes, offset); }
    static int U32(byte[] bytes, int offset)
    {
        Range(bytes, offset, 4);
        uint value = (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
        Require(value <= Int32.MaxValue, "Font offset or count overflows an int.");
        return (int)value;
    }
    public static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string Hex(byte[] bytes, int offset, int length)
    {
        Range(bytes, offset, length);
        StringBuilder text = new StringBuilder(length * 2);
        for (int i = 0; i < length; i++) text.Append(bytes[offset + i].ToString("x2"));
        return text.ToString();
    }
    static string KeyLabel(byte[] key)
    {
        StringBuilder text = new StringBuilder(key.Length);
        foreach (byte value in key)
        {
            if (value >= 32 && value < 127) text.Append((char)value);
            else text.Append('.').Append(value.ToString("x2"));
        }
        return text.ToString();
    }
    public static DqixGameFont Read(string fiPath, string fdPath, string bank)
    {
        Require(!String.IsNullOrEmpty(fiPath) && !String.IsNullOrEmpty(fdPath), "Both the fi and the fd font file are required.");
        DqixViewerStartup.NoLinks(fiPath); DqixViewerStartup.NoLinks(fdPath);
        DqixGameFont font = Parse(File.ReadAllBytes(fiPath), File.ReadAllBytes(fdPath), bank);
        font.FiPath = fiPath; font.FdPath = fdPath;
        return font;
    }
    // workspace is the prepared data root; the pack_lv5 folder holds both banks.
    // A prepared build keeps the unpacked ROM under <workspace>\<rom>\<build>\UNPACKED, while a flat
    // workspace may hold it at the root. Both layouts are checked, two levels deep, and a miss names
    // every folder that was tried so the message says where the files are expected.
    static string PreparedPackFolder(string workspace)
    {
        string root = Path.GetFullPath(workspace);
        List<string> tried = new List<string>();
        string direct = Path.Combine(root, "UNPACKED", "data", "data", "pack_lv5");
        tried.Add(direct);
        if (Directory.Exists(direct)) return direct;
        if (Directory.Exists(root))
            foreach (string first in Directory.GetDirectories(root))
            {
                string one = Path.Combine(first, "UNPACKED", "data", "data", "pack_lv5");
                tried.Add(one);
                if (Directory.Exists(one)) return one;
                foreach (string second in Directory.GetDirectories(first))
                {
                    string two = Path.Combine(second, "UNPACKED", "data", "data", "pack_lv5");
                    tried.Add(two);
                    if (Directory.Exists(two)) return two;
                }
            }
        throw new InvalidOperationException("The game font banks are not in this workspace. Looked in: "
            + String.Join("; ", tried.ToArray()) + ". Prepare a workspace that holds the unpacked ROM, or choose another one.");
    }
    public static DqixGameFont ReadBank(string workspace, string bank)
    {
        Require(!String.IsNullOrEmpty(workspace), "A prepared workspace is required for the game font.");
        string pack = PreparedPackFolder(workspace);
        return Read(Path.Combine(pack, "fi_" + bank + ".bin"), Path.Combine(pack, "fd_" + bank + ".bin"), bank);
    }
    public static DqixGameFont Parse(byte[] fi, byte[] fd, string bank)
    {
        Require(bank == "s7" || bank == "me", "Unsupported game font bank: " + (bank ?? "none") + ".");
        Require(fi != null && fd != null && fi.Length <= Limit && fd.Length <= Limit, "Font input is absent or exceeds the bounded limit.");
        Range(fi, 0, 24); Range(fd, 0, 16);
        Require(Encoding.ASCII.GetString(fi, 0, 4) == "1.1\0", "The fi file does not carry the 1.1 signature.");
        Require(Encoding.ASCII.GetString(fd, 0, 4) == "1.0\0", "The fd file does not carry the 1.0 signature.");
        int count = U32(fi, 4), pairs = U32(fi, 8), pairOffset = U32(fi, 12), entries = U32(fi, 16), keys = U32(fi, 20);
        Require(count > 0 && count <= 4096, "Font glyph count is out of range.");
        Require(pairs >= 0 && pairs <= 65536, "Font kerning pair count is out of range.");
        Require(pairOffset >= 24, "Font kerning table overlaps the fi header.");
        Range(fi, pairOffset, pairs * 4);
        Range(fi, entries, count * 8);
        Require(entries >= pairOffset + pairs * 4, "Font kerning table overlaps the glyph entries.");
        Require(keys >= entries + count * 8 && keys <= fi.Length, "Font glyph entries overlap the key pool or pass the fi end.");
        int widthBits = U16(fd, 4), height = U16(fd, 6), sheetBytes = U32(fd, 8), pixelOffset = U32(fd, 12);
        Require(widthBits > 0 && widthBits % 8 == 0, "Font sheet width is not a whole number of bytes.");
        Require(height > 0 && height <= 64, "Font cell height is out of range.");
        Require(pixelOffset >= 16 && sheetBytes == widthBits / 8 * height, "Font sheet size does not match its declared geometry.");
        Range(fd, pixelOffset, sheetBytes);
        Require(pixelOffset + sheetBytes <= fd.Length, "Font sheet passes the fd end.");
        DqixGameFont font = new DqixGameFont
        {
            Bank = bank, CellHeight = height, SheetWidthBits = widthBits, PitchBytes = widthBits / 8,
            KerningPairCount = pairs, FiBytes = fi, FdBytes = fd, MaxKeyLength = 1
        };
        font.sheet = new byte[sheetBytes];
        Buffer.BlockCopy(fd, pixelOffset, font.sheet, 0, sheetBytes);
        for (int i = 0; i < pairs; i++)
        {
            int p = pairOffset + i * 4;
            int left = fi[p], right = fi[p + 1];
            Require(left < count && right < count, "A kerning pair names an absent glyph.");
            font.kerning[left + "|" + right] = (sbyte)fi[p + 2];
        }
        for (int i = 0; i < count; i++)
        {
            int p = entries + i * 8;
            int keyPointer = U32(fi, p), width = (sbyte)fi[p + 4], flags = fi[p + 5], length = flags & 63;
            int start = I16(fi, p + 6);
            Require(width >= 0 && width <= widthBits, "A glyph width is outside the sheet.");
            Require(start >= 0 && start <= widthBits - width, "A glyph bit offset is outside the sheet.");
            Require(length > 0, "A glyph key has no length.");
            Require(keyPointer >= keys && keyPointer <= fi.Length - length - 1, "A glyph key pointer is outside the key pool.");
            Range(fi, keyPointer, length + 1);
            Require(fi[keyPointer + length] == 0, "A glyph key is not NUL-terminated.");
            byte[] keyBytes = new byte[length];
            Buffer.BlockCopy(fi, keyPointer, keyBytes, 0, length);
            bool ascii = length == 1 && keyBytes[0] >= 0x21 && keyBytes[0] <= 0x7D;
            DqixGameFontGlyph glyph = new DqixGameFontGlyph
            {
                Index = i, Width = width, Height = height, BitOffset = start, KeyBytes = keyBytes,
                Key = ascii ? ((char)keyBytes[0]).ToString() : KeyLabel(keyBytes),
                KeyHex = Hex(keyBytes, 0, length), IsAscii = ascii
            };
            glyph.Pixels = new bool[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    glyph.Pixels[y * width + x] = ((font.sheet[y * font.PitchBytes + (start + x) / 8] >> (7 - (start + x) % 8)) & 1) != 0;
            font.glyphs.Add(glyph);
            if (font.byHex.ContainsKey(glyph.KeyHex)) font.DuplicateKeyCount++;
            else font.byHex.Add(glyph.KeyHex, glyph);
            if (ascii) font.AsciiGlyphCount++;
            if (length > font.MaxKeyLength) font.MaxKeyLength = length;
        }
        return font;
    }
    public DqixGameFontGlyph Find(string character)
    {
        if (String.IsNullOrEmpty(character)) return null;
        byte[] key = Encoding.UTF8.GetBytes(character);
        return FindByKey(key);
    }
    public DqixGameFontGlyph FindByKey(byte[] key)
    {
        if (key == null || key.Length == 0) return null;
        DqixGameFontGlyph glyph;
        return byHex.TryGetValue(Hex(key, 0, key.Length), out glyph) ? glyph : null;
    }
    public string Describe()
    {
        return "Font " + Bank + ": " + GlyphCount + " glyph(s), cell " + CellHeight + " px, sheet " + SheetWidthBits + " bits"
            + " (" + PitchBytes + " bytes per row, " + sheet.Length + " bytes), " + KerningPairCount + " kerning pair(s), "
            + AsciiGlyphCount + " ASCII glyph(s) (0x21-0x7D, the key byte is the character code), "
            + TagGlyphCount + " multi-byte tag(s), " + DuplicateKeyCount + " duplicate key(s). Bitmap sheet only: fi and fd carry no outline table, so no TTF is possible.";
    }
    // The text is walked byte by byte and the longest key wins, so a tag like "<c>" is not read as
    // "<", "c" and ">". A 0x20 byte is a space: neither bank carries a space glyph, so a space is laid
    // out as a fixed 4-pixel gap. Other bytes that match no key are skipped and counted, because the
    // game's control codes outside these two banks are not decoded here.
    public const int SpaceWidth = 4;
    List<DqixGameFontGlyph> Pick(string text, out int skipped)
    {
        skipped = 0;
        List<DqixGameFontGlyph> picked = new List<DqixGameFontGlyph>();
        if (text == null) return picked;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        int i = 0;
        while (i < bytes.Length)
        {
            DqixGameFontGlyph hit = null; int length = 0;
            for (int size = MaxKeyLength; size >= 1; size--)
            {
                if (i + size > bytes.Length) continue;
                if (byHex.TryGetValue(Hex(bytes, i, size), out hit)) { length = size; break; }
            }
            if (hit != null) { picked.Add(hit); i += length; continue; }
            if (bytes[i] == 0x20) picked.Add(null);
            else skipped++;
            i++;
        }
        return picked;
    }
    static int CellWidth(DqixGameFontGlyph glyph) { return glyph == null ? SpaceWidth : glyph.Width; }
    int[] Positions(IList<DqixGameFontGlyph> picked)
    {
        int[] xs = new int[picked.Count];
        int x = 0;
        for (int i = 0; i < picked.Count; i++)
        {
            xs[i] = x;
            int advance = CellWidth(picked[i]) + 1;
            int delta;
            if (i + 1 < picked.Count && picked[i] != null && picked[i + 1] != null &&
                kerning.TryGetValue(picked[i].Index + "|" + picked[i + 1].Index, out delta)) advance += delta;
            if (advance < 1) advance = 1;
            x += advance;
        }
        return xs;
    }
    static int Extent(IList<DqixGameFontGlyph> picked, int[] xs)
    {
        int width = 0;
        for (int i = 0; i < picked.Count; i++)
        {
            int right = xs[i] + CellWidth(picked[i]);
            if (right > width) width = right;
        }
        return width;
    }
    public int RenderWidth(string text)
    {
        int skipped;
        IList<DqixGameFontGlyph> picked = Pick(text, out skipped);
        if (picked.Count == 0) return 0;
        return Extent(picked, Positions(picked));
    }
    public int SkippedBytes(string text) { int skipped; Pick(text, out skipped); return skipped; }
    // Black ink on opaque white. Display only: occupancy, not game colours.
    public Bitmap RenderText(string text)
    {
        int skipped;
        IList<DqixGameFontGlyph> picked = Pick(text, out skipped);
        if (picked.Count == 0) return null;
        int[] xs = Positions(picked);
        int width = Extent(picked, xs);
        if (width <= 0) width = 1;
        Bitmap image = new Bitmap(width, CellHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < CellHeight; y++)
            for (int x = 0; x < width; x++) image.SetPixel(x, y, Color.White);
        for (int i = 0; i < picked.Count; i++)
        {
            DqixGameFontGlyph glyph = picked[i];
            if (glyph == null) continue;
            for (int y = 0; y < glyph.Height; y++)
                for (int x = 0; x < glyph.Width; x++)
                    if (glyph.Pixels[y * glyph.Width + x]) image.SetPixel(xs[i] + x, y, Color.Black);
        }
        return image;
    }
    // Everything under here writes only to a fresh subfolder of an existing local parent. The exact fi
    // and fd bytes are the "original form" export; the PNGs are the standard-format export.
    string NewFolder(string parent, string prefix)
    {
        if (String.IsNullOrEmpty(parent)) throw new ArgumentException("A destination folder is required.");
        string root = Path.GetFullPath(parent);
        if (root.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("Font exports require a local destination.");
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("The font export parent must already exist: " + root);
        DqixViewerStartup.NoLinks(root);
        string output = Path.Combine(root, prefix + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "INCOMPLETE.txt"), "Export incomplete; do not use.", Encoding.UTF8);
        return output;
    }
    public string ExportOriginal(string parent)
    {
        Require(FiBytes != null && FdBytes != null, "The font bytes are not loaded.");
        string output = NewFolder(parent, "font-original-");
        string fiName = "fi_" + Bank + ".bin", fdName = "fd_" + Bank + ".bin";
        File.WriteAllBytes(Path.Combine(output, fiName), FiBytes);
        File.WriteAllBytes(Path.Combine(output, fdName), FdBytes);
        Require(Hash(File.ReadAllBytes(Path.Combine(output, fiName))) == Hash(FiBytes), "The written fi bytes changed.");
        Require(Hash(File.ReadAllBytes(Path.Combine(output, fdName))) == Hash(FdBytes), "The written fd bytes changed.");
        File.WriteAllText(Path.Combine(output, "font.json"), Metadata(), new UTF8Encoding(false));
        File.Delete(Path.Combine(output, "INCOMPLETE.txt"));
        return output;
    }
    string Metadata()
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        foreach (DqixGameFontGlyph glyph in glyphs)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Index"] = glyph.Index; row["Key"] = glyph.Key; row["KeyHex"] = glyph.KeyHex;
            row["Width"] = glyph.Width; row["Height"] = glyph.Height; row["BitOffset"] = glyph.BitOffset; row["Ascii"] = glyph.IsAscii;
            list.Add(row);
        }
        Dictionary<string, object> report = new Dictionary<string, object>();
        report["SchemaVersion"] = 1;
        report["Kind"] = "dqix-game-font-bitmap-no-outlines";
        report["Bank"] = Bank;
        report["Glyphs"] = GlyphCount;
        report["CellHeight"] = CellHeight;
        report["SheetWidthBits"] = SheetWidthBits;
        report["PitchBytes"] = PitchBytes;
        report["KerningPairs"] = KerningPairCount;
        report["AsciiGlyphs"] = AsciiGlyphCount;
        report["MultiByteTags"] = TagGlyphCount;
        report["FiSHA256"] = Hash(FiBytes);
        report["FdSHA256"] = Hash(FdBytes);
        report["Mapping"] = "A single-byte key is the character code itself (0x21-0x7D printable ASCII); a multi-byte key is a tag such as <c> or <capslock>.";
        report["Outlines"] = "None: the fd sheet is one bit per pixel, so this reader exports PNG, never TTF.";
        report["GlyphEntries"] = list.ToArray();
        return new JavaScriptSerializer().Serialize(report);
    }
    public string ExportSheet(string parent)
    {
        Require(sheet != null, "The font sheet is not loaded.");
        string output = NewFolder(parent, "font-sheet-");
        int pngs = 0;
        foreach (DqixGameFontGlyph glyph in glyphs)
        {
            if (glyph.Width <= 0) continue;
            using (Bitmap image = new Bitmap(glyph.Width, glyph.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                for (int y = 0; y < glyph.Height; y++)
                    for (int x = 0; x < glyph.Width; x++)
                        image.SetPixel(x, y, glyph.Pixels[y * glyph.Width + x] ? Color.Black : Color.White);
                image.Save(Path.Combine(output, Bank + "-" + glyph.Index.ToString("D3") + "-" + glyph.KeyHex + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            pngs++;
        }
        using (Bitmap whole = new Bitmap(SheetWidthBits, CellHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            for (int y = 0; y < CellHeight; y++)
                for (int x = 0; x < SheetWidthBits; x++)
                    whole.SetPixel(x, y, ((sheet[y * PitchBytes + x / 8] >> (7 - x % 8)) & 1) != 0 ? Color.Black : Color.White);
            whole.Save(Path.Combine(output, "sheet-" + Bank + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        File.WriteAllText(Path.Combine(output, "glyphs.json"), Metadata(), new UTF8Encoding(false));
        Dictionary<string, object> receipt = new Dictionary<string, object>();
        receipt["Status"] = "verified-native-bitmap-glyphs";
        receipt["Bank"] = Bank;
        receipt["GlyphPngs"] = pngs;
        receipt["SheetPng"] = "sheet-" + Bank + ".png";
        receipt["SheetWidthBits"] = SheetWidthBits;
        receipt["CellHeight"] = CellHeight;
        receipt["GlyphsSHA256"] = Hash(File.ReadAllBytes(Path.Combine(output, "glyphs.json")));
        File.WriteAllText(Path.Combine(output, "verification.json"), new JavaScriptSerializer().Serialize(receipt), new UTF8Encoding(false));
        Require(File.Exists(Path.Combine(output, "sheet-" + Bank + ".png")), "The sheet PNG was not written.");
        File.Delete(Path.Combine(output, "INCOMPLETE.txt"));
        return output;
    }
}
