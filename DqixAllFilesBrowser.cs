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
        StringBuilder text = new StringBuilder();
        for (int offset = 0; offset < limit; offset += BytesPerRow)
        {
            if (text.Length > 0) text.Append("\r\n");
            text.Append(offset.ToString("X8"));
            text.Append("  ");
            int count = Math.Min(BytesPerRow, limit - offset);
            for (int index = 0; index < BytesPerRow; index++)
            {
                if (index < count) text.Append(bytes[offset + index].ToString("X2"));
                else text.Append("  ");
                if (index < BytesPerRow - 1) text.Append(' ');
            }
            text.Append("  |");
            for (int index = 0; index < count; index++)
            {
                byte value = bytes[offset + index];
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
}

public sealed class DqixAllFilesBrowser : UserControl
{
    private readonly ListBox rows = new ListBox();
    private readonly TextBox hex = new TextBox();
    private readonly Label status = new Label();
    private readonly Button export = new Button();
    private readonly List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
    private readonly int hexByteLimit;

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
        rows.Dock = DockStyle.Fill; rows.Name = "AllFileRows";
        rows.SelectedIndexChanged += delegate { UpdateSelection(); };
        layout.Controls.Add(rows, 0, 1);
        hex.Dock = DockStyle.Fill; hex.Multiline = true; hex.ReadOnly = true; hex.ScrollBars = ScrollBars.Both;
        hex.WordWrap = false; hex.Font = new Font(FontFamily.GenericMonospace, 9f); hex.Name = "AllFileHex";
        layout.Controls.Add(hex, 0, 2);
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        export.Text = "Export raw"; export.AutoSize = true; export.Name = "ExportRawFile";
        export.Click += delegate { ExportSelected(); };
        actions.Controls.Add(export);
        layout.Controls.Add(actions, 0, 3);
        status.Text = "No prepared workspace attached."; status.AutoSize = true; status.Name = "AllFileStatus"; status.ForeColor = Color.White;
        Controls.Add(layout);
        Controls.Add(status);
    }

    public int EntryCount { get { return entries.Count; } }
    public string SelectedRelativePath { get { return rows.SelectedIndex < 0 ? null : entries[rows.SelectedIndex].RelativePath; } }
    public string HexText { get { return hex.Text; } }
    public string StatusText { get { return status.Text; } }

    // Exposed so a test can drive selection without a real click.
    public void SelectIndex(int index)
    {
        if (index < 0 || index >= entries.Count) throw new ArgumentOutOfRangeException("index");
        rows.SelectedIndex = index;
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
        if (rows.SelectedIndex < 0) return;
        DqixAllFileEntry entry = entries[rows.SelectedIndex];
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
