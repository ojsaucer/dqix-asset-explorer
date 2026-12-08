using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

// P1-03: one surface for every file in the prepared workspace, with a
// byte-faithful hex view and a raw export that copies native bytes unchanged.
// The panel is read-only with respect to the workspace: enumeration and hex
// rendering never open a source file for writing, and export writes only to the
// destination the user names.
public sealed class DqixAllFileEntry
{
    public string RelativePath;
    public string FullPath;
    public long Length;

    public override string ToString()
    {
        return RelativePath + "  (" + Length + " bytes)";
    }
}

public static class DqixAllFiles
{
    public const int BytesPerRow = 16;
    public const string EmptyFileText = "(empty file)";

    // Every regular file under the prepared workspace root, ordered by relative
    // path so the listing is stable between runs on the same input.
    public static List<DqixAllFileEntry> Enumerate(string root)
    {
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return entries;
        string full = Path.GetFullPath(root);
        List<string> paths = new List<string>(Directory.GetFiles(full, "*", SearchOption.AllDirectories));
        paths.Sort(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            DqixAllFileEntry entry = new DqixAllFileEntry();
            entry.FullPath = path;
            entry.RelativePath = path.Substring(full.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            entry.Length = new FileInfo(path).Length;
            entries.Add(entry);
        }
        return entries;
    }

    public static string RenderHex(byte[] bytes)
    {
        return RenderHex(bytes, 0);
    }

    // Canonical hex dump: eight offset digits, sixteen byte pairs, then the
    // printable rendering of the same sixteen bytes with '.' for control codes.
    // maxBytes of zero or less renders the whole buffer.
    public static string RenderHex(byte[] bytes, int maxBytes)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (bytes.Length == 0) return EmptyFileText;
        int limit = bytes.Length;
        if (maxBytes > 0 && maxBytes < limit) limit = maxBytes;
        return RenderRows(bytes, 0, limit);
    }

    // Byte-range view for go-to-offset and range selection. Rows begin at the
    // requested byte and each row carries its true file offset, so a range never
    // claims an alignment it does not have. A length of zero takes the rest.
    public static string RenderHexRange(byte[] bytes, long offset, int length)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (offset < 0 || offset > bytes.Length) throw new ArgumentOutOfRangeException("offset");
        if (offset == bytes.Length) return EmptyFileText;
        int start = (int)offset;
        int available = bytes.Length - start;
        int take = length > 0 ? Math.Min(length, available) : available;
        return RenderRows(bytes, start, take);
    }

    private static string RenderRows(byte[] bytes, int start, int take)
    {
        StringBuilder text = new StringBuilder();
        for (int cursor = start; cursor - start < take; cursor += BytesPerRow)
        {
            if (text.Length > 0) text.Append("\r\n");
            text.Append(cursor.ToString("X8"));
            text.Append("  ");
            int count = Math.Min(BytesPerRow, take - (cursor - start));
            for (int index = 0; index < BytesPerRow; index++)
            {
                if (index < count) text.Append(bytes[cursor + index].ToString("X2"));
                else text.Append("  ");
                if (index < BytesPerRow - 1) text.Append(' ');
            }
            text.Append("  |");
            for (int index = 0; index < count; index++)
            {
                byte value = bytes[cursor + index];
                text.Append(value >= 32 && value < 127 ? (char)value : '.');
            }
            text.Append('|');
        }
        return text.ToString();
    }

    public static string ReadHex(string path, int maxBytes)
    {
        return RenderHex(File.ReadAllBytes(path), maxBytes);
    }

    public static string Sha256(byte[] bytes)
    {
        using (SHA256 hash = SHA256.Create())
        {
            byte[] digest = hash.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("X2"));
            return text.ToString();
        }
    }

    // Copies native bytes unchanged. An existing destination is refused rather
    // than overwritten, so a raw export cannot silently replace earlier output.
    public static string ExportRaw(string sourcePath, string destinationPath)
    {
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        string destination = Path.GetFullPath(destinationPath);
        string source = Path.GetFullPath(sourcePath);
        if (String.Equals(destination, source, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Raw export cannot overwrite its own source.");
        if (File.Exists(destination))
            throw new InvalidOperationException("Raw export refused: destination already exists.");
        byte[] bytes = File.ReadAllBytes(source);
        string directory = Path.GetDirectoryName(destination);
        if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        File.WriteAllBytes(destination, bytes);
        return Sha256(bytes);
    }

    public static string ReadHexRange(string path, long offset, int length)
    {
        return RenderHexRange(File.ReadAllBytes(path), offset, length);
    }

    public const int DefaultBatchLimit = 500;

    // Batch extraction keeps relative paths, refuses to write inside the source
    // tree, refuses to overwrite anything, and stops above the file limit. It
    // returns manifest lines of "<SHA256>  <relative path>  <bytes>" so a batch
    // stays verifiable after the fact.
    public static List<string> ExportBatch(System.Collections.IEnumerable requested, string sourceRoot, string destinationRoot, int maxFiles)
    {
        if (requested == null) throw new ArgumentNullException("requested");
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        foreach (object item in requested)
        {
            DqixAllFileEntry entry = item as DqixAllFileEntry;
            if (entry == null) throw new ArgumentException("Every batch entry must be an All Files entry.", "requested");
            entries.Add(entry);
        }
        if (String.IsNullOrEmpty(destinationRoot)) throw new ArgumentException("A destination root is required.", "destinationRoot");
        int limit = maxFiles > 0 ? maxFiles : DefaultBatchLimit;
        if (entries.Count > limit) throw new InvalidOperationException("Batch refused: " + entries.Count + " files exceeds the limit of " + limit + ".");
        if (entries.Count == 0) return new List<string>();
        string source = Path.GetFullPath(sourceRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string destination = Path.GetFullPath(destinationRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (String.Equals(destination, source, StringComparison.OrdinalIgnoreCase)
            || destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Batch refused: the destination is inside the source workspace.");
        List<string> manifest = new List<string>();
        foreach (DqixAllFileEntry entry in entries)
        {
            string target = Path.Combine(destination, entry.RelativePath);
            if (File.Exists(target)) throw new InvalidOperationException("Batch refused: destination already exists for " + entry.RelativePath + ".");
        }
        foreach (DqixAllFileEntry entry in entries)
        {
            string target = Path.Combine(destination, entry.RelativePath);
            string directory = Path.GetDirectoryName(target);
            if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
            byte[] bytes = File.ReadAllBytes(entry.FullPath);
            File.WriteAllBytes(target, bytes);
            manifest.Add(Sha256(bytes) + "  " + entry.RelativePath.Replace(Path.DirectorySeparatorChar, '/') + "  " + bytes.Length);
        }
        return manifest;
    }

    public static void WriteManifest(System.Collections.IEnumerable manifest, string path)
    {
        if (manifest == null || String.IsNullOrEmpty(path)) throw new ArgumentNullException("manifest");
        List<string> lines = new List<string>();
        foreach (object line in manifest) lines.Add(Convert.ToString(line));
        string directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
    }
}

public sealed class DqixAllFilesBrowser : UserControl
{
    private readonly ListBox rows = new ListBox();
    private readonly TextBox hex = new TextBox();
    private readonly Label status = new Label();
    private readonly Button export = new Button();
    private readonly List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
    private readonly int hexByteLimit;
    private readonly TextBox offsetBox = new TextBox();
    private readonly TextBox lengthBox = new TextBox();
    private readonly Button goToOffset = new Button();
    private readonly Button extractSelected = new Button();
    private int currentIndex = -1;

    public DqixAllFilesBrowser() : this(4096) { }

    public DqixAllFilesBrowser(int hexPreviewBytes)
    {
        hexByteLimit = hexPreviewBytes > 0 ? hexPreviewBytes : 4096;
        Name = "AllFilesBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "All Files", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White }, 0, 0);
        rows.Dock = DockStyle.Fill; rows.Name = "AllFileRows"; rows.SelectionMode = SelectionMode.MultiExtended;
        rows.SelectedIndexChanged += delegate { UpdateSelection(); };
        layout.Controls.Add(rows, 0, 1);
        hex.Dock = DockStyle.Fill; hex.Multiline = true; hex.ReadOnly = true; hex.ScrollBars = ScrollBars.Both;
        hex.WordWrap = false; hex.Font = new Font(FontFamily.GenericMonospace, 9f); hex.Name = "AllFileHex";
        layout.Controls.Add(hex, 0, 2);
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        export.Text = "Export raw"; export.AutoSize = true; export.Name = "ExportRawFile";
        export.Click += delegate { ExportSelected(); };
        offsetBox.Name = "AllFileOffset"; offsetBox.Width = 90; offsetBox.Text = "0";
        lengthBox.Name = "AllFileLength"; lengthBox.Width = 70; lengthBox.Text = "256";
        goToOffset.Text = "Show bytes"; goToOffset.AutoSize = true; goToOffset.Name = "ShowByteRange";
        goToOffset.Click += delegate { ShowRequestedRange(); };
        extractSelected.Text = "Extract selected"; extractSelected.AutoSize = true; extractSelected.Name = "ExtractSelectedFiles";
        extractSelected.Click += delegate { ExtractSelected(); };
        Button loadCatalog = new Button();
        loadCatalog.Text = "Load catalog"; loadCatalog.AutoSize = true; loadCatalog.Name = "LoadCatalog";
        loadCatalog.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose the manifest directory that holds assets.csv";
                if (dialog.ShowDialog(this) == DialogResult.OK) LoadCatalog(dialog.SelectedPath);
            }
        };
        actions.Controls.Add(offsetBox); actions.Controls.Add(lengthBox); actions.Controls.Add(goToOffset);
        actions.Controls.Add(export); actions.Controls.Add(extractSelected); actions.Controls.Add(loadCatalog);
        layout.Controls.Add(actions, 0, 3);
        status.Text = "No prepared workspace attached."; status.AutoSize = true; status.Name = "AllFileStatus"; status.ForeColor = Color.White;
        Controls.Add(layout);
        Controls.Add(status);
    }

    public int EntryCount { get { return entries.Count; } }
    public string SelectedRelativePath { get { return currentIndex < 0 || currentIndex >= entries.Count ? null : entries[currentIndex].RelativePath; } }
    public string HexText { get { return hex.Text; } }
    public string StatusText { get { return status.Text; } }

    // Exposed so a test can drive selection without a real click.
    // The selected row is tracked here as well as in the ListBox: a control that
    // has no window yet can refuse a programmatic SelectedIndex, and the hex view
    // must follow the selection the caller asked for either way.
    public void SelectIndex(int index)
    {
        if (index < 0 || index >= entries.Count) throw new ArgumentOutOfRangeException("index");
        currentIndex = index;
        try { rows.SelectedIndex = index; } catch (ArgumentOutOfRangeException) { }
        UpdateSelection();
    }

    public void LoadFromRoot(string root)
    {
        entries.Clear(); rows.Items.Clear(); hex.Text = String.Empty;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            status.Text = "All Files unavailable: no prepared workspace directory.";
            return;
        }
        entries.AddRange(DqixAllFiles.Enumerate(root));
        foreach (DqixAllFileEntry entry in entries) rows.Items.Add(entry);
        status.Text = entries.Count == 0
            ? "All Files is empty."
            : "All Files: " + entries.Count + " files. Native bytes only; export copies them unchanged.";
    }

    private void UpdateSelection()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count) return;
        DqixAllFileEntry entry = entries[currentIndex];
        try
        {
            hex.Text = DqixAllFiles.ReadHex(entry.FullPath, hexByteLimit);
            status.Text = entry.RelativePath + " - " + entry.Length + " bytes"
                + (entry.Length > hexByteLimit ? " (hex preview limited to " + hexByteLimit + " bytes)" : String.Empty);
        }
        catch (Exception error)
        {
            hex.Text = String.Empty;
            status.Text = "Hex view failed: " + error.Message;
        }
    }

    public string ExportSelected()
    {
        if (rows.SelectedIndex < 0)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[rows.SelectedIndex];
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export raw bytes";
            dialog.FileName = Path.GetFileName(entry.FullPath);
            dialog.Filter = "All files (*.*)|*.*";
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            return ExportSelectedTo(dialog.FileName);
        }
    }

    // Go-to-offset and range selection both land here, so the buttons and the
    // test drive the same rendering path.
    public void ShowByteRange(long offset, int length)
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before asking for bytes.";
            return;
        }
        DqixAllFileEntry entry = entries[currentIndex];
        try
        {
            hex.Text = DqixAllFiles.ReadHexRange(entry.FullPath, offset, length);
            status.Text = entry.RelativePath + " - bytes " + offset + ".." + (length > 0 ? offset + length : entry.Length) + " of " + entry.Length;
        }
        catch (Exception error)
        {
            hex.Text = String.Empty;
            status.Text = "Byte range refused: " + error.Message;
        }
    }

    private void ShowRequestedRange()
    {
        long offset;
        int length;
        if (!Int64.TryParse(offsetBox.Text.Trim(), out offset))
        {
            status.Text = "Byte offset must be a whole number.";
            return;
        }
        if (!Int32.TryParse(lengthBox.Text.Trim(), out length)) length = 0;
        ShowByteRange(offset, length);
    }

    // Catalog assets join the listing, so an entry reachable only through
    // assets.csv is still visible and exportable. A declared path that is missing
    // is counted and named in the status line instead of being dropped.
    public DqixCatalogAsset[] LoadCatalog(string manifestDirectory)
    {
        List<DqixCatalogAsset> assets;
        try
        {
            assets = DqixCatalogInventory.ReadAssets(manifestDirectory);
        }
        catch (Exception error)
        {
            status.Text = "Catalog not loaded: " + error.Message;
            return new DqixCatalogAsset[0];
        }
        Dictionary<string, DqixAllFileEntry> listed = new Dictionary<string, DqixAllFileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixAllFileEntry entry in entries) listed[entry.FullPath] = entry;
        List<DqixCatalogAsset> missing = new List<DqixCatalogAsset>();
        int added = 0;
        foreach (DqixCatalogAsset asset in assets)
        {
            if (!asset.Exists)
            {
                missing.Add(asset);
                continue;
            }
            if (listed.ContainsKey(asset.ResolvedPath)) continue;
            DqixAllFileEntry addedEntry = new DqixAllFileEntry();
            addedEntry.FullPath = asset.ResolvedPath;
            addedEntry.RelativePath = asset.DeclaredPath;
            addedEntry.Length = new FileInfo(asset.ResolvedPath).Length;
            entries.Add(addedEntry);
            listed[asset.ResolvedPath] = addedEntry;
            rows.Items.Add(addedEntry.ToString());
            added++;
        }
        status.Text = DqixCatalogInventory.Describe(assets) + " " + added + " added to the list, " + missing.Count + " missing.";
        return missing.ToArray();
    }

    public void SelectIndexes(int[] indexes)
    {
        rows.ClearSelected();
        if (indexes == null) return;
        foreach (int index in indexes)
        {
            if (index < 0 || index >= entries.Count) throw new ArgumentOutOfRangeException("indexes");
            rows.SetSelected(index, true);
        }
        if (rows.SelectedIndex >= 0) currentIndex = rows.SelectedIndex;
        UpdateSelection();
    }

    // Batch extraction writes the selected files and a manifest of their hashes;
    // the button asks for a folder first, and tests call the same method.
    public List<string> ExtractSelectedTo(string destinationRoot, int maxFiles)
    {
        List<DqixAllFileEntry> selected = new List<DqixAllFileEntry>();
        foreach (int index in rows.SelectedIndices)
        {
            if (index >= 0 && index < entries.Count) selected.Add(entries[index]);
        }
        if (selected.Count == 0 && currentIndex >= 0 && currentIndex < entries.Count) selected.Add(entries[currentIndex]);
        if (selected.Count == 0)
        {
            status.Text = "Select one or more files before extracting.";
            return null;
        }
        try
        {
            string source = entries.Count > 0 ? Path.GetDirectoryName(entries[0].FullPath) : null;
            List<string> manifest = DqixAllFiles.ExportBatch(selected, FindWorkspaceRoot(), destinationRoot, maxFiles);
            DqixAllFiles.WriteManifest(manifest, Path.Combine(destinationRoot, "manifest.sha256"));
            status.Text = "Extracted " + selected.Count + " file(s) with manifest.sha256.";
            return manifest;
        }
        catch (Exception error)
        {
            status.Text = "Batch extract refused: " + error.Message;
            return null;
        }
    }

    private string FindWorkspaceRoot()
    {
        if (entries.Count == 0) return null;
        string relative = entries[0].RelativePath;
        string full = entries[0].FullPath;
        return full.Substring(0, full.Length - relative.Length).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private void ExtractSelected()
    {
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose where the selected files and manifest.sha256 are written";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ExtractSelectedTo(dialog.SelectedPath, DqixAllFiles.DefaultBatchLimit);
        }
    }

    // Separated from the dialog so a test can drive the same path it uses.
    public string ExportSelectedTo(string destinationPath)
    {
        if (rows.SelectedIndex < 0)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[rows.SelectedIndex];
        try
        {
            string hash = DqixAllFiles.ExportRaw(entry.FullPath, destinationPath);
            status.Text = "Exported " + entry.RelativePath + " to " + Path.GetFileName(destinationPath) + " (SHA256 " + hash + ")";
            return hash;
        }
        catch (Exception error)
        {
            status.Text = "Raw export refused: " + error.Message;
            return null;
        }
    }
}

// P1-03: a catalog entry is part of "every file". The paths assets.csv declares
// are reconciled against the workspace so an asset reachable only through the
// catalog still appears in the list, and a declared path that is missing is
// reported rather than hidden.
public sealed class DqixCatalogAsset
{
    public string AssetId;
    public string DeclaredPath;
    public string PixelHash;
    public string ResolvedPath;
    public bool Exists;
}

public static class DqixCatalogInventory
{
    // RFC 4180: quoted fields may hold commas and doubled quotes; CRLF and LF
    // both end a record.
    public static List<string[]> ReadCsv(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Catalog file not found: " + path, path);
        string text = File.ReadAllText(path);
        List<string[]> rows = new List<string[]>();
        List<string> row = new List<string>();
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        for (int index = 0; index < text.Length; index++)
        {
            char current = text[index];
            if (quoted)
            {
                if (current == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"') { field.Append('"'); index++; }
                    else quoted = false;
                }
                else field.Append(current);
                continue;
            }
            if (current == '"') { quoted = true; continue; }
            if (current == ',') { row.Add(field.ToString()); field.Length = 0; continue; }
            if (current == '\r') continue;
            if (current == '\n') { row.Add(field.ToString()); field.Length = 0; rows.Add(row.ToArray()); row.Clear(); continue; }
            field.Append(current);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }

    public static List<DqixCatalogAsset> ReadAssets(string manifestDirectory)
    {
        if (String.IsNullOrEmpty(manifestDirectory)) throw new ArgumentNullException("manifestDirectory");
        List<string[]> rows = ReadCsv(Path.Combine(manifestDirectory, "assets.csv"));
        List<DqixCatalogAsset> assets = new List<DqixCatalogAsset>();
        if (rows.Count == 0) return assets;
        Dictionary<string, int> positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < rows[0].Length; index++)
        {
            string trimmed = rows[0][index].Trim();
            if (trimmed.Length > 0 && !positions.ContainsKey(trimmed)) positions.Add(trimmed, index);
        }
        for (int rowIndex = 1; rowIndex < rows.Count; rowIndex++)
        {
            string[] cells = rows[rowIndex];
            if (cells.Length == 1 && cells[0].Length == 0) continue;
            DqixCatalogAsset asset = new DqixCatalogAsset();
            asset.AssetId = Cell(cells, positions, "AssetId");
            asset.DeclaredPath = Cell(cells, positions, "Path");
            asset.PixelHash = Cell(cells, positions, "PixelHash");
            if (asset.DeclaredPath.Length > 0)
            {
                string resolved = Path.IsPathRooted(asset.DeclaredPath) ? asset.DeclaredPath : Path.Combine(manifestDirectory, asset.DeclaredPath);
                asset.ResolvedPath = Path.GetFullPath(resolved);
                asset.Exists = File.Exists(asset.ResolvedPath);
            }
            assets.Add(asset);
        }
        return assets;
    }

    private static string Cell(string[] cells, Dictionary<string, int> positions, string name)
    {
        int index;
        if (!positions.TryGetValue(name, out index) || index >= cells.Length) return String.Empty;
        return cells[index];
    }

    public static int PresentCount(System.Collections.IEnumerable assets)
    {
        int count = 0;
        foreach (DqixCatalogAsset asset in assets) if (asset.Exists) count++;
        return count;
    }

    public static int MissingCount(System.Collections.IEnumerable assets)
    {
        int count = 0;
        foreach (DqixCatalogAsset asset in assets) if (!asset.Exists) count++;
        return count;
    }

    public static int DuplicatePathCount(System.Collections.IEnumerable assets)
    {
        Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixCatalogAsset asset in assets)
        {
            if (String.IsNullOrEmpty(asset.DeclaredPath)) continue;
            if (!seen.ContainsKey(asset.DeclaredPath)) seen.Add(asset.DeclaredPath, 0);
            seen[asset.DeclaredPath] = seen[asset.DeclaredPath] + 1;
        }
        int duplicates = 0;
        foreach (int count in seen.Values) if (count > 1) duplicates++;
        return duplicates;
    }

    // One line, so the panel can report the catalog without a dialog.
    public static string Describe(System.Collections.IEnumerable assets)
    {
        int total = 0;
        foreach (object ignored in assets) total++;
        return total + " catalog assets: " + PresentCount(assets) + " present, " + MissingCount(assets) + " missing, "
            + DuplicatePathCount(assets) + " duplicated path(s).";
    }
}
