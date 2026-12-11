using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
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
    // Identity is the workspace-relative full source path, never the leaf name:
    // two files called data.bin in different containers are different resources.
    public string Identity;
    // Ancestry is the container chain above the file, '>' separated, so a member
    // extracted from an archive keeps where it came from.
    public string Ancestry;
    // NativeId is set only when the caller knows the container's own identifier;
    // empty means unknown, not zero.
    public string NativeId;
    // Family as the catalog classified it. Empty means the name rule alone was used; a file whose
    // family needs its own header (a .bin dialogue table) is classified once, while loading.
    public string Family;

    public override string ToString()
    {
        return RelativePath + "  (" + Length + " bytes)";
    }
}

// Identity for a resource in the prepared workspace: the full source path relative
// to its root, the container ancestry that led to it, and the native identifier
// when one is known. Leaf names are display labels and are never used as identity.
public static class DqixResourceIdentity
{
    public const string UnknownNative = "(none)";

    public static string Relative(string root, string fullPath)
    {
        string full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string path = Path.GetFullPath(fullPath);
        if (!path.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Resource is outside the workspace root: " + path);
        return path.Substring(full.Length + 1);
    }

    // The container chain above the file, '>' separated, empty at the root. An
    // archive member arrives with its parent already describing the archive.
    public static string Ancestry(string relativePath)
    {
        if (String.IsNullOrEmpty(relativePath)) return String.Empty;
        string directory = Path.GetDirectoryName(relativePath);
        if (String.IsNullOrEmpty(directory)) return String.Empty;
        string[] parts = directory.Split(new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        return String.Join(">", parts);
    }

    public static string Native(string nativeId)
    {
        return String.IsNullOrEmpty(nativeId) ? UnknownNative : nativeId;
    }

    // One line for the status bar and the receipts: what it is, where it sits and
    // which native identifier it carries.
    public static string Describe(string relativePath, string nativeId)
    {
        string ancestry = Ancestry(relativePath);
        return relativePath + " | ancestry: " + (ancestry.Length == 0 ? "(root)" : ancestry) + " | native: " + Native(nativeId);
    }

    // Leaf collisions are what identity by file name gets wrong, so they are
    // counted rather than assumed away.
    public static int DuplicateLeafCount(System.Collections.IEnumerable entries)
    {
        Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixAllFileEntry entry in entries)
        {
            string leaf = Path.GetFileName(entry.RelativePath);
            if (!seen.ContainsKey(leaf)) seen.Add(leaf, 0);
            seen[leaf] = seen[leaf] + 1;
        }
        int duplicates = 0;
        foreach (int count in seen.Values) if (count > 1) duplicates++;
        return duplicates;
    }
}

public static class DqixAllFiles
{
    public const int BytesPerRow = 16;
    public const string EmptyFileText = "(empty file)";

    // Every regular file under the prepared workspace root, ordered by relative
    // path so the listing is stable between runs on the same input. The walk itself
    // is lazy: EnumerateFiles yields a path at a time instead of materialising the
    // whole tree first, and a reparse point is skipped rather than followed, so a
    // junction cannot pull files from outside the workspace into the listing.
    public static List<DqixAllFileEntry> Enumerate(string root)
    {
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        foreach (DqixAllFileEntry entry in EnumerateLazy(root)) entries.Add(entry);
        entries.Sort(delegate (DqixAllFileEntry left, DqixAllFileEntry right) { return StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath); });
        return entries;
    }

    public static IEnumerable<DqixAllFileEntry> EnumerateLazy(string root)
    {
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) yield break;
        string full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (string path in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
            DqixAllFileEntry entry = new DqixAllFileEntry();
            entry.FullPath = path;
            entry.Identity = DqixResourceIdentity.Relative(full, path);
            entry.RelativePath = entry.Identity;
            entry.Ancestry = DqixResourceIdentity.Ancestry(entry.RelativePath);
            entry.NativeId = String.Empty;
            entry.Length = new FileInfo(path).Length;
            yield return entry;
        }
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
        return RenderRows(bytes, start, take, start);
    }

    // labelBase is the true file offset of bytes[start], so a buffer that begins at
    // a requested offset still prints the offsets the file actually has.
    private static string RenderRows(byte[] bytes, int start, int take, long labelBase)
    {
        StringBuilder text = new StringBuilder();
        for (int cursor = start; cursor - start < take; cursor += BytesPerRow)
        {
            if (text.Length > 0) text.Append("\r\n");
            text.Append((labelBase + (cursor - start)).ToString("X8"));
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

    // Bounded read: only the bytes the view will show are read from disk, so a
    // multi-gigabyte member opens as fast as a small one and never has to fit in
    // memory. A length of zero or less takes everything up to the limit.
    public static byte[] ReadRange(string path, long offset, int length)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
        {
            long size = stream.Length;
            if (offset < 0 || offset > size) throw new ArgumentOutOfRangeException("offset");
            long available = size - offset;
            long wanted = length > 0 ? Math.Min(length, available) : available;
            if (wanted > Int32.MaxValue) wanted = Int32.MaxValue;
            byte[] buffer = new byte[(int)wanted];
            stream.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < buffer.Length)
            {
                int chunk = stream.Read(buffer, read, buffer.Length - read);
                if (chunk <= 0) break;
                read += chunk;
            }
            if (read == buffer.Length) return buffer;
            byte[] shorter = new byte[read];
            Array.Copy(buffer, shorter, read);
            return shorter;
        }
    }

    public static string ReadHex(string path, int maxBytes)
    {
        return RenderHex(ReadRange(path, 0, maxBytes), maxBytes);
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

    public const int CopyBuffer = 1048576;

    private static bool IsInside(string path, string root)
    {
        string trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return String.Equals(path, trimmed, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(trimmed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    // Copies native bytes unchanged, streaming through a bounded buffer and hashing
    // as it goes, so an export of a very large member never has to be held in
    // memory. An existing destination is refused rather than overwritten.
    public static string CopyVerified(string sourcePath, string destinationPath)
    {
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        string destination = Path.GetFullPath(destinationPath);
        string source = Path.GetFullPath(sourcePath);
        if (String.Equals(destination, source, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Raw export cannot overwrite its own source.");
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Raw export refused: the source is a reparse point.");
        DqixExportRules.RequireNewFile(destination, "export file name");
        string directory = Path.GetDirectoryName(destination);
        if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        byte[] buffer = new byte[CopyBuffer];
        string hash;
        using (SHA256 sha = SHA256.Create())
        using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBuffer, FileOptions.SequentialScan))
        using (FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBuffer))
        {
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                sha.TransformBlock(buffer, 0, read, null, 0);
                output.Write(buffer, 0, read);
            }
            sha.TransformFinalBlock(buffer, 0, 0);
            StringBuilder text = new StringBuilder(sha.Hash.Length * 2);
            foreach (byte value in sha.Hash) text.Append(value.ToString("X2"));
            hash = text.ToString();
        }
        return hash;
    }

    // Guarded form used by the browser: the source must live inside the workspace
    // root it came from, and the destination must stay outside that root, so an
    // export can neither read across a boundary nor write back into the prepared
    // workspace it is inspecting.
    public static string ExportRaw(string sourcePath, string sourceRoot, string destinationPath)
    {
        if (String.IsNullOrEmpty(sourceRoot)) throw new ArgumentException("A source root is required.", "sourceRoot");
        string root = Path.GetFullPath(sourceRoot);
        string source = Path.GetFullPath(sourcePath);
        if (!IsInside(source, root))
            throw new InvalidOperationException("Raw export refused: the source is outside the workspace root.");
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        string destination = Path.GetFullPath(destinationPath);
        if (IsInside(destination, root))
            throw new InvalidOperationException("Raw export refused: the destination is inside the prepared workspace.");
        return CopyVerified(source, destination);
    }

    public static string ExportRaw(string sourcePath, string destinationPath)
    {
        return CopyVerified(sourcePath, destinationPath);
    }

    public static string ReadHexRange(string path, long offset, int length)
    {
        byte[] bytes = ReadRange(path, offset, length);
        if (bytes.Length == 0) return EmptyFileText;
        return RenderRows(bytes, 0, bytes.Length, offset);
    }

    public const int DefaultBatchLimit = 500;

    // Batch extraction keeps relative paths, refuses to write inside the source
    // tree, refuses to overwrite anything, and stops above the file limit. It
    // returns manifest lines of "<SHA256>  <relative path>  <bytes>" so a batch
    // stays verifiable after the fact.
    public static List<string> ExportBatch(System.Collections.IEnumerable requested, string sourceRoot, string destinationRoot, int maxFiles)
    {
        return ExportBatch(requested, sourceRoot, destinationRoot, maxFiles, false);
    }

    // includeIdentity adds the resource identity as a fourth manifest column, so a
    // batch records where each file came from rather than only its leaf path.
    public static List<string> ExportBatch(System.Collections.IEnumerable requested, string sourceRoot, string destinationRoot, int maxFiles, bool includeIdentity)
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
            // The relative path is the identity, so a rooted path, a parent segment
            // or an escaping full path is refused before anything is written.
            if (String.IsNullOrEmpty(entry.RelativePath) || Path.IsPathRooted(entry.RelativePath))
                throw new InvalidOperationException("Batch refused: a relative path is required.");
            string[] segments = entry.RelativePath.Split(new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string segment in segments)
            {
                if (segment == ".." || segment == ".")
                    throw new InvalidOperationException("Batch refused: a relative path may not step outside the workspace: " + entry.RelativePath);
            }
            if (!IsInside(Path.GetFullPath(entry.FullPath), source))
                throw new InvalidOperationException("Batch refused: the source is outside the workspace root: " + entry.RelativePath);
            string target = Path.Combine(destination, entry.RelativePath);
            if (!IsInside(Path.GetFullPath(target), destination))
                throw new InvalidOperationException("Batch refused: the target escapes the destination root: " + entry.RelativePath);
            if (File.Exists(target)) throw new InvalidOperationException("Batch refused: destination already exists for " + entry.RelativePath + ".");
        }
        foreach (DqixAllFileEntry entry in entries)
        {
            string target = Path.Combine(destination, entry.RelativePath);
            string hash = CopyVerified(entry.FullPath, target);
            string line = hash + "  " + entry.RelativePath.Replace(Path.DirectorySeparatorChar, '/') + "  " + new FileInfo(target).Length;
            if (includeIdentity)
            {
                string identity = String.IsNullOrEmpty(entry.Identity) ? entry.RelativePath.Replace(Path.DirectorySeparatorChar, '/') : entry.Identity.Replace(Path.DirectorySeparatorChar, '/');
                line = line + "  " + identity;
            }
            manifest.Add(line);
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

// One member of a package as the browser shows it: the path inside the package, the
// interpretation line, and the decoded bytes for the hex view and for export.
public sealed class DqixArchiveMemberView
{
    public string Path;
    public string Description;
    public byte[] Data;
}

// Paging math for the catalog, apart from the window so it can be checked without one. The retail
// image holds 154,147 files; one list box filled with all of them is slow to fill and impossible to
// scan, so the list shows one page at a time over the one filtered list.
public static class DqixCatalogPaging
{
    public const int DefaultPageSize = 500;

    public static int Count(int total, int pageSize)
    {
        int size = pageSize > 0 ? pageSize : DefaultPageSize;
        if (total <= 0) return 1;
        return (total + size - 1) / size;
    }

    public static int Clamp(int page, int total, int pageSize)
    {
        int pages = Count(total, pageSize);
        if (page < 0) return 0;
        return page >= pages ? pages - 1 : page;
    }

    public static int Start(int page, int total, int pageSize)
    {
        int size = pageSize > 0 ? pageSize : DefaultPageSize;
        return Clamp(page, total, pageSize) * size;
    }

    public static int Length(int page, int total, int pageSize)
    {
        int size = pageSize > 0 ? pageSize : DefaultPageSize;
        int remaining = total - Start(page, total, pageSize);
        if (remaining <= 0) return 0;
        return remaining < size ? remaining : size;
    }

    public static string Describe(int page, int total, int pageSize)
    {
        if (total <= 0) return "no rows";
        int start = Start(page, total, pageSize), length = Length(page, total, pageSize);
        return (start + 1).ToString(CultureInfo.InvariantCulture) + "-" + (start + length).ToString(CultureInfo.InvariantCulture)
            + " of " + total.ToString(CultureInfo.InvariantCulture);
    }
}

public sealed class DqixAllFilesBrowser : UserControl
{
    private readonly ListBox rows = new ListBox();
    private readonly TextBox hex = new TextBox();
    private readonly Label status = new Label();
    private readonly Button export = new Button();
    // The catalog keeps every entry and shows a filtered view, so a search never loses the
    // identity of a row that the filter hid.
    private readonly List<DqixAllFileEntry> allEntries = new List<DqixAllFileEntry>();
    private readonly TextBox searchBox = new TextBox();
    private readonly ComboBox familyFilter = new ComboBox();
    private string duplicateLeafNote = String.Empty;
    // Archive members are indexed once per workspace and merged into the same search, so a
    // model or texture name inside a package is findable from the catalog box.
    private readonly List<DqixCatalogMember> memberIndex = new List<DqixCatalogMember>();
    private readonly List<DqixCatalogMember> memberMatches = new List<DqixCatalogMember>();
    private volatile bool memberIndexBuilding;
    private string memberIndexStatus = String.Empty;
    private bool memberLimitHit;
    private bool memberRowsShownHits;
    private readonly List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
    private readonly int hexByteLimit;
    private readonly TextBox offsetBox = new TextBox();
    private readonly TextBox lengthBox = new TextBox();
    private readonly Button goToOffset = new Button();
    private readonly Button extractSelected = new Button();
    private readonly ListBox memberRows = new ListBox();
    private readonly Button exportMember = new Button();
    private readonly List<DqixArchiveMemberView> archiveMembers = new List<DqixArchiveMemberView>();
    // Movie preview and MP4 export go through the external FFmpeg binary; see DqixMovieTools.
    private readonly Button playMovie = new Button();
    private readonly Button exportMp4 = new Button();
    private readonly DqixMoviePlayer moviePlayer = new DqixMoviePlayer();
    // The dialogue and label table page: one row per record slot and one per unreferenced string,
    // with every <...> token left exactly as the ROM stores it.
    private readonly Panel textHost = new Panel();
    private readonly DataGridView textGrid = new DataGridView();
    private readonly Label textSummary = new Label();
    private readonly Button exportTextTable = new Button();
    private TableLayoutPanel pageLayout;
    private DqixTextTable shownTable;
    private string shownTablePath;
    public string TextTableSummary { get { return textSummary.Text; } }
    public int TextTableRowCount { get { return textGrid.Rows.Count; } }
    public bool TextTableVisible { get { return textHost.Visible; } }
    private int currentIndex = -1;
    private int pageIndex;
    private readonly Label pageLabel = new Label();
    private readonly Button pageFirst = new Button();
    private readonly Button pagePrevious = new Button();
    private readonly Button pageNext = new Button();
    private readonly Button pageLast = new Button();
    // The catalog load runs on its own thread when a caller asks for it, so a 27-second walk does not
    // hold the window. The button and the status line belong to the same worker.
    private readonly DqixWorker loader = new DqixWorker();
    private readonly Button cancelLoad = new Button();
    private string loadingRoot;
    public DqixAllFilesBrowser() : this(4096) { }

    public DqixAllFilesBrowser(int hexPreviewBytes)
    {
        hexByteLimit = hexPreviewBytes > 0 ? hexPreviewBytes : 4096;
        Name = "AllFilesBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        pageLayout = layout;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        header.Controls.Add(new Label { Text = "All Files", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White, Margin = new Padding(0, 6, 14, 0) });
        searchBox.Name = "CatalogSearch"; searchBox.Width = 200; searchBox.Text = String.Empty;
        Label searchLabel = new Label { Text = "Search", AutoSize = true, ForeColor = Color.White, Margin = new Padding(0, 6, 4, 0) };
        familyFilter.Name = "CatalogFamily"; familyFilter.DropDownStyle = ComboBoxStyle.DropDownList; familyFilter.Width = 140;
        header.Controls.Add(searchLabel); header.Controls.Add(searchBox); header.Controls.Add(familyFilter);
        pageFirst.Text = "|<"; pageFirst.AutoSize = true; pageFirst.Name = "CatalogFirstPage";
        pagePrevious.Text = "<"; pagePrevious.AutoSize = true; pagePrevious.Name = "CatalogPreviousPage";
        pageNext.Text = ">"; pageNext.AutoSize = true; pageNext.Name = "CatalogNextPage";
        pageLast.Text = ">|"; pageLast.AutoSize = true; pageLast.Name = "CatalogLastPage";
        pageLabel.Name = "CatalogPage"; pageLabel.AutoSize = true; pageLabel.ForeColor = Color.White;
        pageLabel.Margin = new Padding(6, 6, 6, 0);
        pageFirst.Click += delegate { FirstPage(); };
        pagePrevious.Click += delegate { PreviousPage(); };
        pageNext.Click += delegate { NextPage(); };
        pageLast.Click += delegate { LastPage(); };
        header.Controls.Add(pageFirst); header.Controls.Add(pagePrevious); header.Controls.Add(pageLabel);
        header.Controls.Add(pageNext); header.Controls.Add(pageLast);
        layout.Controls.Add(header, 0, 0);
        rows.Dock = DockStyle.Fill; rows.Name = "AllFileRows"; rows.SelectionMode = SelectionMode.MultiExtended;
        // A click selects a row, and the hex view must follow the row under the cursor. Before this
        // line the handler only called UpdateSelection(), which reads currentIndex, and only a
        // programmatic SelectIndex ever set that, so a real click changed nothing on screen.
        rows.SelectedIndexChanged += delegate
        {
            // Only a window reports a real selection change. Without a handle the list defers the
            // notification to a message loop that a headless test never runs, and the late event
            // would overwrite the row a caller selected. A shown control is the click path.
            if (!rows.IsHandleCreated) return;
            // The row holds the entry itself, so the catalog index is found by object, not by
            // arithmetic on a row number that a page or a filter can shift.
            DqixAllFileEntry chosen = rows.SelectedItem as DqixAllFileEntry;
            int at = chosen == null ? -1 : entries.IndexOf(chosen);
            if (at >= 0) currentIndex = at;
            UpdateSelection();
        };
        layout.Controls.Add(rows, 0, 1);
        hex.Dock = DockStyle.Fill; hex.Multiline = true; hex.ReadOnly = true; hex.ScrollBars = ScrollBars.Both;
        hex.WordWrap = false; hex.Font = new Font(FontFamily.GenericMonospace, 9f); hex.Name = "AllFileHex";
        TableLayoutPanel content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        memberRows.Dock = DockStyle.Fill; memberRows.Name = "ArchiveMemberRows";
        memberRows.SelectedIndexChanged += delegate { UpdateMemberSelection(); };
        // A double click on a member hit opens it: the hit's package is selected and the member row
        // is highlighted, which is the panel that understands an archive member. Until this handler
        // existed the hits could be searched but not chosen at all.
        memberRows.DoubleClick += delegate
        {
            if (!memberRowsShownHits) return;
            int index = memberRows.SelectedIndex;
            if (index >= 0 && index < memberMatches.Count) ActivateMember(index);
        };
        content.Controls.Add(memberRows, 0, 0);
        content.Controls.Add(hex, 1, 0);
        layout.Controls.Add(content, 0, 2);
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
        cancelLoad.Text = "Cancel load"; cancelLoad.AutoSize = true; cancelLoad.Name = "CancelCatalogLoad";
        cancelLoad.Enabled = false; cancelLoad.AccessibleDescription = "Stop the catalog load that is running.";
        cancelLoad.Click += delegate { CancelLoad(); };
        actions.Controls.Add(offsetBox); actions.Controls.Add(lengthBox); actions.Controls.Add(goToOffset);
        actions.Controls.Add(cancelLoad);
        exportMember.Text = "Export member"; exportMember.AutoSize = true; exportMember.Name = "ExportArchiveMember";
        exportMember.Click += delegate { ExportSelectedArchiveMember(null); };
        // Whole-package export (and the movie/text/raw routes) had no button: ExportSelectedArchive
        // existed but nothing on screen called it. This is the control for that path.
        Button exportArchive = new Button();
        exportArchive.Text = "Export archive..."; exportArchive.AutoSize = true; exportArchive.Name = "ExportWholeArchive";
                exportArchive.Click += delegate { ExportSelectedArchive(); };
        // Clip JSON export existed with no control, the same gap the archive export had.
        Button exportClip = new Button();
        exportClip.Text = "Export clip JSON..."; exportClip.AutoSize = true; exportClip.Name = "ExportClipJson";
        exportClip.Click += delegate { ExportSelectedClip(); };
        playMovie.Text = "Play movie"; playMovie.AutoSize = true; playMovie.Name = "PlayMovie"; playMovie.Enabled = false;
        playMovie.AccessibleDescription = "Select a .mods movie to play it.";
        playMovie.Click += delegate { PlaySelectedMovie(); };
        exportMp4.Text = "Export MP4..."; exportMp4.AutoSize = true; exportMp4.Name = "ExportMovieMp4"; exportMp4.Enabled = false;
        exportMp4.AccessibleDescription = "Select a .mods movie to export it as MP4.";
        exportMp4.Click += delegate { ExportSelectedMovieMp4(); };
        actions.Controls.Add(playMovie); actions.Controls.Add(exportMp4);
        moviePlayer.Dock = DockStyle.Fill;
        layout.Controls.Add(moviePlayer, 0, 3);
        actions.Controls.Add(export); actions.Controls.Add(extractSelected); actions.Controls.Add(exportMember); actions.Controls.Add(exportArchive); actions.Controls.Add(exportClip); actions.Controls.Add(loadCatalog);
        layout.Controls.Add(actions, 0, 4);
        // The text table page. It takes no height until the selected file is a table, so the hex view
        // and the catalog keep their room.
        layout.RowCount = 6;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        textHost.Name = "DialogueTableHost"; textHost.Dock = DockStyle.Fill; textHost.Visible = false;
        textGrid.Name = "DialogueTableRows"; textGrid.Dock = DockStyle.Fill;
        textGrid.ReadOnly = true; textGrid.AllowUserToAddRows = false; textGrid.RowHeadersVisible = false;
        textGrid.AllowUserToResizeRows = false; textGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        textGrid.Columns.Add("record", "record");
        textGrid.Columns.Add("opcode", "opcode");
        textGrid.Columns.Add("parameter", "parameter");
        textGrid.Columns.Add("offset", "byte offset");
        textGrid.Columns.Add("evidence", "evidence");
        textGrid.Columns.Add("text", "text (tokens kept)");
        textGrid.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        textSummary.Name = "DialogueTableSummary"; textSummary.AutoSize = true; textSummary.ForeColor = Color.White;
        exportTextTable.Name = "ExportDialogueTable"; exportTextTable.Text = "Export UTF-8 + JSON + CSV";
        exportTextTable.AutoSize = true;
        exportTextTable.Click += delegate { ExportTextTableDialog(); };
        FlowLayoutPanel textBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        textBar.Controls.Add(textSummary); textBar.Controls.Add(exportTextTable);
        TableLayoutPanel textLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        textLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        textLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        textLayout.Controls.Add(textBar, 0, 0);
        textLayout.Controls.Add(textGrid, 0, 1);
        textHost.Controls.Add(textLayout);
        layout.Controls.Add(textHost, 0, 5);
        status.Text = "No prepared workspace attached."; status.AutoSize = true; status.Name = "AllFileStatus"; status.ForeColor = Color.White;
        searchBox.TextChanged += delegate { ApplyFilter(); };
        familyFilter.SelectedIndexChanged += delegate { ApplyFilter(); };
        Controls.Add(layout);
        Controls.Add(status);
    }

    public int EntryCount { get { return entries.Count; } }
    // The same notification a mouse click raises: the list reports a new SelectedIndex. A probe on a
    // shown window uses this, so it drives the click path and not the programmatic one.
    public string ClickRow(int row)
    {
        if (row < 0 || row >= rows.Items.Count) throw new ArgumentOutOfRangeException("row");
        rows.SelectedIndex = row;
        return SelectedRelativePath;
    }

    public int PageSize { get { return DqixCatalogPaging.DefaultPageSize; } }
    public int PageIndex { get { return pageIndex; } }
    public int PageCount { get { return DqixCatalogPaging.Count(entries.Count, PageSize); } }
    public int RowsOnPage { get { return rows.Items.Count; } }
    public string PageText { get { return pageLabel.Text; } }

    // The rows the list holds right now, so a test can say two pages differ without the window.
    public string[] PageIdentities
    {
        get
        {
            string[] paths = new string[rows.Items.Count];
            for (int i = 0; i < rows.Items.Count; i++) paths[i] = ((DqixAllFileEntry)rows.Items[i]).RelativePath;
            return paths;
        }
    }

    // One page of the filtered list. Every filtered entry stays in entries, so a row's identity does
    // not depend on which page shows it.
    private void ShowPage()
    {
        pageIndex = DqixCatalogPaging.Clamp(pageIndex, entries.Count, PageSize);
        int start = DqixCatalogPaging.Start(pageIndex, entries.Count, PageSize);
        int length = DqixCatalogPaging.Length(pageIndex, entries.Count, PageSize);
        rows.BeginUpdate();
        rows.Items.Clear();
        for (int i = 0; i < length; i++) rows.Items.Add(entries[start + i]);
        rows.EndUpdate();
        pageLabel.Text = DqixCatalogPaging.Describe(pageIndex, entries.Count, PageSize)
            + " (page " + (pageIndex + 1).ToString(CultureInfo.InvariantCulture) + " of " + PageCount.ToString(CultureInfo.InvariantCulture) + ")";
        pageFirst.Enabled = pageIndex > 0;
        pagePrevious.Enabled = pageIndex > 0;
        pageNext.Enabled = pageIndex + 1 < PageCount;
        pageLast.Enabled = pageIndex + 1 < PageCount;
    }

    public void GoToPage(int page)
    {
        pageIndex = DqixCatalogPaging.Clamp(page, entries.Count, PageSize);
        ShowPage();
    }

    public void FirstPage() { GoToPage(0); }
    public void LastPage() { GoToPage(PageCount - 1); }
    public void NextPage() { GoToPage(pageIndex + 1); }
    public void PreviousPage() { GoToPage(pageIndex - 1); }

    // Navigation by identity: show the page that holds this resource and select it. The match is the
    // full relative path, never the leaf name, so two files with one name stay apart. A path the
    // catalog does not hold is refused, not silently ignored.
    public void Reveal(string relativePath)
    {
        if (String.IsNullOrEmpty(relativePath)) throw new ArgumentException("A resource identity is required.", "relativePath");
        int found = IndexOfIdentity(relativePath);
        if (found < 0)
        {
            // Only a filter may hide a row. When the catalog does not hold the identity at all, the
            // request is refused with the view untouched, so a mistyped path cannot clear a filter.
            bool held = false;
            foreach (DqixAllFileEntry entry in allEntries)
                if (String.Equals(entry.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase)) { held = true; break; }
            if (!held) throw new ArgumentException("No catalog resource has the identity \"" + relativePath + "\".", "relativePath");
            searchBox.Text = String.Empty;
            SetFamily(DqixResourceCatalog.AllFamilies);
            found = IndexOfIdentity(relativePath);
        }
        if (found < 0) throw new ArgumentException("No catalog resource has the identity \"" + relativePath + "\".", "relativePath");
        SelectIndex(found);
    }

    private int IndexOfIdentity(string relativePath)
    {
        for (int i = 0; i < entries.Count; i++)
            if (String.Equals(entries[i].RelativePath, relativePath, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    // The identity of every filtered row, in list order. A test and another panel both ask this, so
    // the order the list shows is readable without the window.
    public string[] Identities
    {
        get
        {
            string[] paths = new string[entries.Count];
            for (int i = 0; i < entries.Count; i++) paths[i] = entries[i].RelativePath;
            return paths;
        }
    }
    public string SelectedRelativePath { get { return currentIndex < 0 || currentIndex >= entries.Count ? null : entries[currentIndex].RelativePath; } }
    public string HexText { get { return hex.Text; } }
    public string StatusText { get { return status.Text; } }
    // A native clip preview and export are supplied by the application, so this control keeps
    // compiling on its own: the panel renders the summary and exports through the same paths the
    // application wires in, instead of depending on the animation readers directly.
    public Func<string, string> ClipSummaryProvider;
    public Func<string, string, string> ClipExporter;

    // Archive browsing is supplied the same way: the panel holds the two delegates and the
    // application answers them with the real archive reader, so this control keeps compiling alone.
    public Func<string, string> ArchiveSummaryProvider;
    public Func<string, string, string> ArchiveExporter;
    // Member-level browsing: the members of the selected package, and the export of one of them.
    public Func<string, List<DqixArchiveMemberView>> ArchiveMemberProvider;
    public Func<string, DqixArchiveMemberView, string, string> ArchiveMemberExporter;

    // What the selected file holds, when it is a package the application can open.
    public string SelectedArchiveSummary
    {
        get { return currentIndex < 0 || currentIndex >= entries.Count ? null : DescribeArchive(entries[currentIndex].FullPath); }
    }
    string DescribeArchive(string path)
    {
        if (ArchiveSummaryProvider == null) return null;
        try { return ArchiveSummaryProvider(path); }
        catch (Exception error) { return "archive preview refused: " + error.Message; }
    }
    // Write the selected package's members under a chosen directory. Refuses when the file is not
    // a package, when no exporter is wired in, or when the export itself refuses.
    public string ExportSelectedArchiveTo(string destinationPath)
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[currentIndex];
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        if (ArchiveExporter == null)
        {
            status.Text = "Archive export is unavailable in this build.";
            return null;
        }
        string summary = DescribeArchive(entry.FullPath);
        if (String.IsNullOrEmpty(summary) || summary.StartsWith("archive preview refused", StringComparison.Ordinal))
        {
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " is not an archive"
                + (String.IsNullOrEmpty(summary) ? "." : ": " + summary);
            return null;
        }
        string result;
        try { result = ArchiveExporter(entry.FullPath, destinationPath); }
        catch (Exception error)
        {
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - archive export refused: " + error.Message;
            return null;
        }
        status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - " + result;
        return result;
    }
    public int ArchiveMemberCount { get { return archiveMembers.Count; } }
    public string SelectedArchiveMemberPath
    {
        get
        {
            int index = MemberRowIndex;
            return index < 0 || index >= archiveMembers.Count ? null : archiveMembers[index].Path;
        }
    }
    public string SelectedArchiveMemberDescription
    {
        get
        {
            int index = MemberRowIndex;
            return index < 0 || index >= archiveMembers.Count ? null : archiveMembers[index].Description;
        }
    }
    int MemberRowIndex
    {
        get
        {
            try { return memberRows.SelectedIndex; }
            catch (InvalidOperationException) { return -1; }
        }
    }
    // Selecting a member shows that member's own bytes and interpretation, so the browser can open
    // one resource inside a package without the package being extracted first.
    void UpdateMemberSelection()
    {
        int index = MemberRowIndex;
        if (index < 0 || index >= archiveMembers.Count) return;
        DqixArchiveMemberView member = archiveMembers[index];
        try
        {
            hex.Text = member.Data == null ? String.Empty : DqixAllFiles.RenderHex(member.Data, hexByteLimit);
            status.Text = member.Path + " - " + member.Description;
        }
        catch (Exception error)
        {
            hex.Text = String.Empty;
            status.Text = "Member preview failed: " + error.Message;
        }
    }
    void LoadArchiveMembers()
    {
        archiveMembers.Clear(); memberRows.Items.Clear();
        if (currentIndex < 0 || currentIndex >= entries.Count) return;
        DqixAllFileEntry entry = entries[currentIndex];
        if (ArchiveMemberProvider == null) return;
        List<DqixArchiveMemberView> members;
        try { members = ArchiveMemberProvider(entry.FullPath); }
        catch (Exception error) { status.Text += " Member list refused: " + error.Message; return; }
        if (members == null || members.Count == 0) return;
        archiveMembers.AddRange(members);
        foreach (DqixArchiveMemberView member in archiveMembers)
            memberRows.Items.Add(new string(' ', member.Path.Split('/').Length - 1) + member.Path);
        try { memberRows.SelectedIndex = 0; } catch (InvalidOperationException) { }
        status.Text += " " + archiveMembers.Count + " member(s) inside; select one to preview or export it.";
    }
    public void SelectArchiveMember(string path)
    {
        for (int i = 0; i < archiveMembers.Count; i++)
            if (String.Equals(archiveMembers[i].Path, path, StringComparison.Ordinal))
            {
                memberRows.SelectedIndex = i;
                UpdateMemberSelection();
                return;
            }
        throw new ArgumentOutOfRangeException("path", "No member with path \"" + path + "\".");
    }
    // Exports exactly one member. When destinationPath is null the caller supplies it; a refusal is
    // reported in the status line so the panel never throws at a click.
    public string ExportSelectedArchiveMember(string destinationPath)
    {
        int index = MemberRowIndex;
        if (index < 0 || index >= archiveMembers.Count) { status.Text = "Select a package member before exporting."; return null; }
        DqixArchiveMemberView member = archiveMembers[index];
        if (currentIndex < 0 || currentIndex >= entries.Count) { status.Text = "Select a file before exporting."; return null; }
        DqixAllFileEntry entry = entries[currentIndex];
        if (ArchiveMemberExporter == null) { status.Text = "Member export is unavailable in this build."; return null; }
        if (String.IsNullOrEmpty(destinationPath))
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export one package member";
                dialog.FileName = Path.GetFileName(member.Path);
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                destinationPath = dialog.FileName;
            }
        }
        string hash;
        try { hash = ArchiveMemberExporter(entry.FullPath, member, destinationPath); }
        catch (Exception error) { status.Text = member.Path + " - member export refused: " + error.Message; return null; }
        status.Text = member.Path + " - exported " + member.Description + " SHA256 " + hash + ".";
        return hash;
    }
    public string ExportSelectedArchive()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[currentIndex];
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose a directory for this package's members";
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            return ExportSelectedArchiveTo(dialog.SelectedPath);
        }
    }

    // Exposed so a test can drive selection without a real click.
    // The selected row is tracked here as well as in the ListBox: a control that
    // has no window yet can refuse a programmatic SelectedIndex, and the hex view
    // must follow the selection the caller asked for either way.
    public void SelectIndex(int index)
    {
        if (index < 0 || index >= entries.Count) throw new ArgumentOutOfRangeException("index");
        int wanted = DqixCatalogPaging.Clamp(index / PageSize, entries.Count, PageSize);
        if (wanted != pageIndex) GoToPage(wanted);
        try { rows.SelectedItem = entries[index]; } catch (ArgumentException) { }
        currentIndex = index;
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
        List<DqixAllFileEntry> loaded = DqixAllFiles.Enumerate(root);
        foreach (DqixAllFileEntry entry in loaded) DqixResourceCatalog.Classify(entry);
        ApplyEntries(loaded);
    }

    // Starts the same load on a worker thread. The list changes only when the walk finishes: a cancel
    // leaves the rows that were already shown, and the status line says so.
    public void LoadFromRootAsync(string root)
    {
        if (loader.IsBusy) throw new InvalidOperationException("A catalog load is already running.");
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException("No prepared workspace directory: " + root);
        loadingRoot = root;
        status.Text = "Loading the catalog on a worker; the Cancel button stops it.";
        cancelLoad.Enabled = true;
        loader.Report = delegate(string message)
        {
            string shown = message;
            if (loader.CancelRequested) shown = "Catalog load cancelled; the list is unchanged.";
            if (!IsHandleCreated) { status.Text = shown; cancelLoad.Enabled = loader.IsBusy; return; }
            try { BeginInvoke((Action)delegate { status.Text = shown; cancelLoad.Enabled = loader.IsBusy; }); }
            catch (InvalidOperationException) { }
        };
        loader.Start("Catalog load", delegate(CancellationToken token)
        {
            List<DqixAllFileEntry> loaded = DqixCatalogLoad.Build(loadingRoot, delegate { return token.IsCancellationRequested; });
            DqixWorker.ThrowIfCancelled(token);
            if (!IsHandleCreated) { ApplyEntries(loaded); return; }
            Invoke((Action)delegate { ApplyEntries(loaded); });
        });
    }

    public void CancelLoad() { loader.Cancel(); }
    public DqixWorker Loader { get { return loader; } }
    public bool LoadIsBusy { get { return loader.IsBusy; } }

    // Puts a finished list on screen. Everything that reads the catalog goes through here, so the
    // filtered list, the family choices and the page header always agree.
    public void ApplyEntries(List<DqixAllFileEntry> loaded)
    {
        if (loaded == null) throw new ArgumentNullException("loaded");
        allEntries.Clear(); allEntries.AddRange(loaded);
        int duplicateLeaves = DqixResourceIdentity.DuplicateLeafCount(allEntries);
        duplicateLeafNote = duplicateLeaves > 0 ? " " + duplicateLeaves + " duplicated file name(s) are distinct resources by full source path." : String.Empty;
        if (allEntries.Count == 0)
        {
            entries.Clear(); rows.Items.Clear();
            status.Text = "All Files is empty.";
            return;
        }
        RebuildFamilyChoices();
        ApplyFilter();
    }

    // What the catalog holds, independent of the filter currently shown.
    public string CatalogSummary { get { return DqixResourceCatalog.Summarize(allEntries); } }
    public int CatalogCount { get { return allEntries.Count; } }
    public int VisibleCount { get { return entries.Count; } }
    public string SearchText { get { return searchBox.Text; } set { searchBox.Text = value ?? String.Empty; } }
    public string FamilyFilter { get { return familyFilter.SelectedItem == null ? null : Convert.ToString(familyFilter.SelectedItem); } }
    public string[] FamilyChoices
    {
        get
        {
            List<string> families = new List<string>();
            foreach (object item in familyFilter.Items) families.Add(Convert.ToString(item));
            return families.ToArray();
        }
    }
    // Setting the family re-runs the filter, so a caller and a click behave the same way.
    public void SetFamily(string family)
    {
        string wanted = String.IsNullOrEmpty(family) ? DqixResourceCatalog.AllFamilies : family;
        int index = -1;
        for (int i = 0; i < familyFilter.Items.Count; i++)
            if (String.Equals(Convert.ToString(familyFilter.Items[i]), wanted, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        if (index < 0) throw new ArgumentException("Unknown family filter: " + wanted, "family");
        if (familyFilter.SelectedIndex == index) ApplyFilter(); else familyFilter.SelectedIndex = index;
    }
// Supplied by the host: the members of one package, from the same reader the member list uses.
public Func<string, List<DqixArchiveMemberView>> MemberIndexReader;
public int MemberIndexCount { get { return memberIndex.Count; } }
public string MemberIndexStatus { get { return memberIndexStatus; } }
public bool MemberSearchLimited { get { return memberLimitHit; } }
public List<DqixCatalogMember> MemberIndexSnapshot() { return new List<DqixCatalogMember>(memberIndex); }

// Raised on the UI thread when the member index is ready, from cache or from a fresh build, so
// views that list members can fill themselves without polling.
public event Action MemberIndexReady;
// A member hit the user chose: the owning panel opens it, so no second pick is needed.
public event Action<DqixCatalogMember> MemberActivated;

// Load the cached member index for this workspace, or build it once on a worker thread. The cache
// sits beside the prepared data and records the package count it was built from, so a cache from
// another build is refused instead of trusted.
public void LoadMemberIndex(string root)
{
    if (String.IsNullOrEmpty(root) || MemberIndexReader == null) { memberIndexStatus = "Member index unavailable: no archive reader attached."; return; }
    string cache = DqixMemberIndex.CachePath(root);
    int packages = 0;
    foreach (DqixAllFileEntry entry in allEntries) if (DqixResourceCatalog.FamilyOf(entry.RelativePath) == "package") packages++;
    List<DqixCatalogMember> cached = DqixMemberIndex.Load(cache, packages);
    if (cached != null)
    {
        memberIndex.Clear(); memberIndex.AddRange(cached);
        memberIndexStatus = "Member index: " + memberIndex.Count + " member(s) from " + packages + " package(s), cached.";
        ApplyFilter();
        if (MemberIndexReady != null) MemberIndexReady();
        return;
    }
    if (memberIndexBuilding) return;
    memberIndexBuilding = true;
    memberIndexStatus = "Member index: building from " + packages + " package(s)...";
    List<DqixAllFileEntry> snapshot = new List<DqixAllFileEntry>(allEntries);
    System.Threading.ThreadPool.QueueUserWorkItem(delegate
    {
        List<DqixCatalogMember> built = new List<DqixCatalogMember>();
        string error = null;
        try
        {
            foreach (DqixAllFileEntry entry in snapshot)
            {
                if (DqixResourceCatalog.FamilyOf(entry.RelativePath) != "package") continue;
                try
                {
                    List<DqixArchiveMemberView> members = MemberIndexReader(entry.FullPath);
                    if (members == null) continue;
                    foreach (DqixArchiveMemberView member in members)
                        built.Add(new DqixCatalogMember { PackageRelative = entry.RelativePath, PackageFullPath = entry.FullPath, MemberPath = member.Path, Family = DqixResourceCatalog.FamilyOf(member.Path), Length = member.Data == null ? 0 : member.Data.Length });
                }
                catch (Exception) { }
            }
            string writeError = DqixMemberIndex.Save(cache, packages, built);
            if (writeError != null) error = writeError;
        }
        catch (Exception failure) { error = failure.Message; }
        try
        {
            BeginInvoke((Action)delegate
            {
                memberIndexBuilding = false;
                memberIndex.Clear(); memberIndex.AddRange(built);
                memberIndexStatus = "Member index: " + memberIndex.Count + " member(s) from " + packages + " package(s)" + (error == null ? ", cached beside the build." : "; cache not written: " + error);
                ApplyFilter();
                if (MemberIndexReady != null) MemberIndexReady();
            });
        }
        catch (InvalidOperationException) { memberIndexBuilding = false; }
    });
}

// Choosing a member hit: the package is selected, and every attached panel is told which member to
// open. The return value is the identity, or null when the package is not in the current view.
public string ActivateMember(int index)
{
    if (index < 0 || index >= memberMatches.Count) throw new ArgumentOutOfRangeException("index");
    DqixCatalogMember member = memberMatches[index];
    string identity = SelectMemberMatch(index);
    Action<DqixCatalogMember> handler = MemberActivated;
    if (handler != null) handler(member);
    return identity;
}

// A member hit is shown with its package path; choosing it selects that package so the member
// list, hex view and export controls all point at the right container.
public string SelectMemberMatch(int index)
{
    if (index < 0 || index >= memberMatches.Count) throw new ArgumentOutOfRangeException("index");
    DqixCatalogMember hit = memberMatches[index];
        // The package may be hidden by the search that found the member: widen the view first, and
        // say so, because the user's search text is gone after this call.
        string widened = String.Empty;
        if (searchBox.Text.Length > 0) { searchBox.Text = String.Empty; widened = " (search cleared to show the package)"; }
        if (FamilyFilter != null && FamilyFilter != DqixResourceCatalog.AllFamilies) { SetFamily(DqixResourceCatalog.AllFamilies); widened = " (family filter cleared to show the package)"; }
    for (int i = 0; i < entries.Count; i++)
    {
        if (!String.Equals(entries[i].RelativePath, hit.PackageRelative, StringComparison.OrdinalIgnoreCase)) continue;
        rows.SelectedIndex = i;
        UpdateSelection();
        for (int m = 0; m < archiveMembers.Count; m++)
        {
            if (!String.Equals(archiveMembers[m].Path, hit.MemberPath, StringComparison.OrdinalIgnoreCase)) continue;
            try { memberRows.SelectedIndex = m; UpdateMemberSelection(); } catch (InvalidOperationException) { }
            break;
        }
        status.Text += " - " + hit.PackageRelative + "!" + hit.MemberPath + " selected in its package" + widened;
        return hit.PackageRelative + "!" + hit.MemberPath;
    }
    status.Text = hit.PackageRelative + "! " + hit.MemberPath + " - the package is not in the current filter.";
    return null;
}


    void RebuildFamilyChoices()
    {
        familyFilter.Items.Clear();
        familyFilter.Items.Add(DqixResourceCatalog.AllFamilies);
        foreach (string family in DqixResourceCatalog.FamiliesPresent(allEntries)) familyFilter.Items.Add(family);
        familyFilter.SelectedIndex = 0;
    }
    // Search is a case-insensitive substring over the relative path; the family filter is an
    // exact match. Both only narrow the view, never the identity behind a row.
    public void ApplyFilter()
    {
        string query = searchBox.Text == null ? String.Empty : searchBox.Text.Trim();
        string family = FamilyFilter;
        entries.Clear();
        foreach (DqixAllFileEntry entry in allEntries)
        {
            if (query.Length > 0 && (entry.RelativePath == null || entry.RelativePath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)) continue;
            if (!String.IsNullOrEmpty(family) && family != DqixResourceCatalog.AllFamilies
                && !String.Equals(DqixResourceCatalog.FamilyOf(entry), family, StringComparison.OrdinalIgnoreCase)) continue;
            entries.Add(entry);
        }
        pageIndex = 0;
        ShowPage();
        currentIndex = -1;
        if (allEntries.Count == 0) { status.Text = "All Files is empty."; return; }
bool filtered = query.Length > 0 || (!String.IsNullOrEmpty(family) && family != DqixResourceCatalog.AllFamilies);
memberMatches.Clear();
memberLimitHit = false;
if (query.Length > 0 && memberIndex.Count > 0)
{
    const int Limit = 400;
    foreach (DqixCatalogMember member in memberIndex)
    {
        if (memberMatches.Count >= Limit) { memberLimitHit = true; break; }
        if (member.MemberPath == null) continue;
        if (member.MemberPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
            && member.PackageRelative.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
        if (!String.IsNullOrEmpty(family) && family != DqixResourceCatalog.AllFamilies
            && !String.Equals(member.Family, family, StringComparison.OrdinalIgnoreCase)) continue;
        memberMatches.Add(member);
    }
}
// The member list is rebuilt on every filter change. Rows from an earlier query must not survive
// a search that found nothing, and when no search is active the list goes back to the selected
// package's own members instead of holding an empty list.
if (memberMatches.Count > 0)
{
    memberRows.BeginUpdate();
    memberRows.Items.Clear();
    foreach (DqixCatalogMember member in memberMatches) memberRows.Items.Add(member.PackageRelative + "!" + member.MemberPath);
    memberRows.EndUpdate();
    memberRowsShownHits = true;
}
else if (memberRowsShownHits)
{
    memberRowsShownHits = false;
    memberRows.BeginUpdate();
    memberRows.Items.Clear();
    memberRows.EndUpdate();
    LoadArchiveMembers();
}
status.Text = "Catalog: " + entries.Count + " of " + allEntries.Count + " file(s)"
    + (filtered ? " matching" : String.Empty) + " - " + DqixResourceCatalog.Summarize(entries)
    + (memberMatches.Count > 0 ? "; " + memberMatches.Count + " member(s) inside packages"
        + (memberLimitHit ? " (first 400, more exist)" : String.Empty) : String.Empty)
    + duplicateLeafNote;
    }

    private void UpdateSelection()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count) return;
        DqixAllFileEntry entry = entries[currentIndex];
        try
        {
            hex.Text = DqixAllFiles.ReadHex(entry.FullPath, hexByteLimit);
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - " + entry.Length + " bytes"
                + (entry.Length > hexByteLimit ? " (hex preview limited to " + hexByteLimit + " bytes, streamed)" : String.Empty);
            string clipSummary = DescribeClip(entry.FullPath);
            if (!String.IsNullOrEmpty(clipSummary)) status.Text += " - " + clipSummary;
            string archiveSummary = DescribeArchive(entry.FullPath);
            if (!String.IsNullOrEmpty(archiveSummary)) status.Text += " - " + archiveSummary;
            LoadArchiveMembers();
            UpdateMovieControls(entry.FullPath);
            UpdateTextTable(entry);
        }
        catch (Exception error)
        {
            hex.Text = String.Empty;
            status.Text = "Hex view failed: " + error.Message;
        }
    }

    // The dialogue and label table page: the reader's records and strings, with every <...> token
    // visible. A conditional branch token is shown in a different colour, and both branches stay:
    // v1 must not choose a branch, because the branch is party state at run time.
    void UpdateTextTable(DqixAllFileEntry entry)
    {
        shownTable = null; shownTablePath = null;
        textGrid.Rows.Clear();
        textSummary.Text = String.Empty;
        if (entry == null) { HideTextTable(); return; }
        string family = DqixResourceCatalog.FamilyOf(entry);
        if (family != "text") { HideTextTable(); return; }
        try
        {
            DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(entry.FullPath), entry.FullPath);
            shownTable = table; shownTablePath = entry.FullPath;
            List<int> referenced = new List<int>();
            foreach (DqixTextTable.TextSlot slot in table.MenuOrder)
            {
                referenced.Add(slot.StringIndex);
                AddTextRow(slot.Instruction, slot.Opcode, "p" + slot.Parameter, slot.ByteOffset.ToString(), slot.Evidence, slot.Text);
            }
            for (int i = 0; i < table.Strings.Count; i++)
            {
                if (referenced.Contains(i)) continue;
                string evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown";
                AddTextRow(-1, -1, String.Empty, "-1", evidence + "; file order", table.Strings[i]);
            }
            textSummary.Text = table.RecordCount + " record(s), " + table.Strings.Count + " string(s), "
                + table.Tokens.Count + " token(s) (" + table.TokenOccurrences + " place(s), " + table.ConditionalTokens + " conditional"
                + (table.ConditionalsBalanced ? String.Empty : ", " + table.UnbalancedConditionals + " unbalanced") + "), unknown: "
                + (table.UnknownTokens.Count == 0 ? "none" : String.Join(" ", table.UnknownTokens.ToArray()))
                + (table.InstructionsLand ? String.Empty : "; instruction walk does not land, file order")
                + (table.InstructionsOnly ? "; no string block" : String.Empty);
            textHost.Visible = true;
            if (pageLayout != null && pageLayout.RowStyles.Count > 5) pageLayout.RowStyles[5].Height = 190;
        }
        catch (Exception error)
        {
            HideTextTable();
            status.Text += " - text table refused: " + error.Message;
        }
    }

    void HideTextTable()
    {
        shownTable = null; shownTablePath = null;
        textGrid.Rows.Clear();
        textSummary.Text = String.Empty;
        textHost.Visible = false;
        if (pageLayout != null && pageLayout.RowStyles.Count > 5) pageLayout.RowStyles[5].Height = 0;
    }

    void AddTextRow(int instruction, int opcode, string parameter, string offset, string evidence, string text)
    {
        string value = text ?? String.Empty;
        int index = textGrid.Rows.Add(instruction < 0 ? String.Empty : instruction.ToString(),
            opcode < 0 ? String.Empty : opcode.ToString(), parameter, offset, evidence ?? String.Empty, value);
        if (HasConditional(value)) textGrid.Rows[index].Cells[5].Style.ForeColor = Color.FromArgb(255, 196, 0);
    }

    // Any branch keyword, typos included, marks the row: the token is shown, not interpreted.
    static bool HasConditional(string text)
    {
        if (String.IsNullOrEmpty(text)) return false;
        string upper = text.ToUpperInvariant();
        return upper.IndexOf("<IF_", StringComparison.Ordinal) >= 0 || upper.IndexOf("<ELSE_", StringComparison.Ordinal) >= 0
            || upper.IndexOf("<ENDIF_", StringComparison.Ordinal) >= 0 || upper.IndexOf("<END_IF_", StringComparison.Ordinal) >= 0;
    }

    void ExportTextTableDialog()
    {
        if (shownTable == null || shownTablePath == null) { status.Text = "Select a text table first."; return; }
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose a new folder for this table's UTF-8 text, JSON and CSV";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ExportTextTable(dialog.SelectedPath);
        }
    }

    // The click path and a test call the same method, so the button never does more than the reader.
    public string ExportTextTable(string destination)
    {
        if (shownTable == null || shownTablePath == null) return "Select a text table first.";
        try { status.Text = DqixTextActions.Export(shownTablePath, destination); }
        catch (Exception error) { status.Text = "Text export refused: " + error.Message; }
        return status.Text;
    }

    // The movie controls answer for a .mods row only, and say why they are disabled otherwise.
    void UpdateMovieControls(string path)
    {
        bool movie = DqixMovieTools.IsMovie(path);
        string reason = DqixMovieTools.MissingReason;
        bool ready = movie && reason == null;
        playMovie.Enabled = ready;
        exportMp4.Enabled = ready;
        playMovie.AccessibleDescription = ready ? "Play " + Path.GetFileName(path) + "." : (movie ? reason : "Select a .mods movie to play it.");
        exportMp4.AccessibleDescription = ready ? "Export " + Path.GetFileName(path) + " as MP4." : (movie ? reason : "Select a .mods movie to export it as MP4.");
        if (movie && reason != null) status.Text += " - " + reason;
        if (!movie) moviePlayer.Stop();
    }

    public void PlaySelectedMovie()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count) return;
        string path = entries[currentIndex].FullPath;
        if (!DqixMovieTools.IsMovie(path)) return;
        status.Text = moviePlayer.Play(path);
    }

    public void ExportSelectedMovieMp4()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count) return;
        string path = entries[currentIndex].FullPath;
        if (!DqixMovieTools.IsMovie(path)) return;
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export this movie as MP4";
            dialog.Filter = "MP4 (*.mp4)|*.mp4";
            dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".mp4";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try { status.Text = DqixMovieTools.ExportMp4(path, dialog.FileName); }
            catch (Exception error) { status.Text = "Movie export refused: " + error.Message; }
        }
    }

    public bool MovieControlsEnabled { get { return playMovie.Enabled && exportMp4.Enabled; } }
    public string MovieControlReason { get { return exportMp4.AccessibleDescription; } }
    public string PlayMovieTo() { PlaySelectedMovie(); return status.Text; }
    public string ExportMovieMp4To(string destination) { return DqixMovieTools.ExportMp4(entries[currentIndex].FullPath, destination); }

    // The decoded summary of the selected file, or null when it is not a native clip.
    public string SelectedClipSummary
    {
        get { return currentIndex < 0 || currentIndex >= entries.Count ? null : DescribeClip(entries[currentIndex].FullPath); }
    }
    string DescribeClip(string path)
    {
        if (ClipSummaryProvider == null) return null;
        try { return ClipSummaryProvider(path); }
        catch (Exception error) { return "clip preview refused: " + error.Message; }
    }
    // Export the selected native clip as JSON through the application exporter. Refuses when the
    // selection is not a clip, when no exporter is wired in, or when the export itself refuses.
    public string ExportSelectedClipTo(string destinationPath)
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[currentIndex];
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        if (ClipExporter == null)
        {
            status.Text = "Clip export is unavailable in this build.";
            return null;
        }
        string summary = DescribeClip(entry.FullPath);
        if (String.IsNullOrEmpty(summary) || summary.StartsWith("clip preview refused", StringComparison.Ordinal))
        {
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " is not a native clip"
                + (String.IsNullOrEmpty(summary) ? "." : ": " + summary);
            return null;
        }
        string hash;
        try { hash = ClipExporter(entry.FullPath, destinationPath); }
        catch (Exception error)
        {
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - clip export refused: " + error.Message;
            return null;
        }
        status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - " + summary + " Exported JSON SHA256 " + hash + ".";
        return hash;
    }
    public string ExportSelectedClip()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        DqixAllFileEntry entry = entries[currentIndex];
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export native clip as JSON";
            dialog.FileName = Path.GetFileName(entry.FullPath) + ".json";
            dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            return ExportSelectedClipTo(dialog.FileName);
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
        // The catalog joins the one list the filter reads. Appending a row to the list box here put
        // the entry past the filter and at an index the rows and the entries did not agree on.
        Dictionary<string, DqixAllFileEntry> listed = new Dictionary<string, DqixAllFileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixAllFileEntry entry in allEntries) listed[entry.FullPath] = entry;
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
            allEntries.Add(addedEntry);
            listed[asset.ResolvedPath] = addedEntry;
            added++;
        }
        if (added > 0) ApplyFilter();
        status.Text = DqixCatalogInventory.Describe(assets) + " " + added + " added to the list, " + missing.Count + " missing.";
        return missing.ToArray();
    }

    public void SelectIndexes(int[] indexes)
    {
        rows.ClearSelected();
        if (indexes == null) return;
        int show = -1;
        foreach (int index in indexes)
        {
            if (index < 0 || index >= entries.Count) throw new ArgumentOutOfRangeException("indexes");
            if (show < 0) show = index;
        }
        if (show < 0) return;
        int wanted = DqixCatalogPaging.Clamp(show / PageSize, entries.Count, PageSize);
        if (wanted != pageIndex) GoToPage(wanted);
        foreach (int index in indexes)
        {
            int row = index - DqixCatalogPaging.Start(pageIndex, entries.Count, PageSize);
            if (row >= 0 && row < rows.Items.Count) rows.SetSelected(row, true);
        }
        currentIndex = show;
        UpdateSelection();
    }

    // Batch extraction writes the selected files and a manifest of their hashes;
    // the button asks for a folder first, and tests call the same method.
    public List<string> ExtractSelectedTo(string destinationRoot, int maxFiles)
    {
        List<DqixAllFileEntry> selected = new List<DqixAllFileEntry>();
        foreach (object item in rows.SelectedItems)
        {
            DqixAllFileEntry chosen = item as DqixAllFileEntry;
            if (chosen != null && entries.Contains(chosen)) selected.Add(chosen);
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
            string hash = DqixAllFiles.ExportRaw(entry.FullPath, FindWorkspaceRoot(), destinationPath);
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

// The universal resource catalog: one row per prepared file, classified by the identity a reader
// would use, with the capability level the family actually reaches. Classification is extension-
// and name-based on purpose - it costs no disk I/O, so filtering tens of thousands of rows is
// instant and cannot block the window.
public static class DqixResourceCatalog
{
    public const string AllFamilies = "All families";

    public static string FamilyOf(string relativePath)
    {
        string name = (relativePath ?? String.Empty).ToLowerInvariant();
        string extension = Path.GetExtension(name);
        if (extension == ".mods") return "movie";
        if (extension == ".nsbtx" || extension == ".btx" || extension == ".btx0") return "texture";
        if (extension == ".nsbmd" || extension == ".bmd") return "model";
        if (extension == ".nsbca" || extension == ".nsbtp" || extension == ".nsbma" || extension == ".nsbta") return "animation";
        if (extension == ".sseq") return "sequence";
        if (extension == ".sdat" || extension == ".swar" || extension == ".strm") return "audio";
        if (extension == ".chr" || extension == ".gp2" || extension == ".pac" || extension == ".narc" || extension == ".bats") return "package";
        if (extension == ".ambl" || extension == ".amdj" || extension == ".bmbl" || extension == ".mapt") return "map";
        // Nitro cells and their cell animations. The reader validates and lists them; the tile array
        // and the animation arrays are not decoded, so they sit with the sprite family, not above it.
        if (extension == ".ncer" || extension == ".nanr") return "sprite";
        if (extension == ".nftr" || name.IndexOf("font", StringComparison.Ordinal) >= 0) return "font";
        if (name.IndexOf("str_", StringComparison.Ordinal) >= 0 || extension == ".mes") return "text";
        return "unknown";
    }

    // Content routing: a .bin is a dialogue or label table only when its own header says so. The
    // rules are the ones DqixTextTable.Read enforces, applied to the first 0x20 bytes, so this
    // never guesses a family from a name that does not carry one.
    public static string FamilyOf(string relativePath, byte[] head)
    {
        string byName = FamilyOf(relativePath);
        if (byName == "text") return byName;
        string extension = Path.GetExtension((relativePath ?? String.Empty).ToLowerInvariant());
        if (extension != ".bin" && extension != ".mes") return byName;
        return DqixTextTableHead.Matches(head) ? "text" : byName;
    }

    // An entry carries its classified family when the loader set one.
    public static string FamilyOf(DqixAllFileEntry entry)
    {
        if (entry == null) return "unknown";
        return String.IsNullOrEmpty(entry.Family) ? FamilyOf(entry.RelativePath) : entry.Family;
    }

    // Reads at most 0x20 bytes, and only for .bin and .mes, so a catalog walk of a prepared
    // workspace pays a header read for the text candidates alone.
    public static void Classify(DqixAllFileEntry entry)
    {
        if (entry == null) return;
        entry.Family = FamilyOf(entry.RelativePath);
        if (entry.Family == "text") return;
        string extension = Path.GetExtension((entry.RelativePath ?? String.Empty).ToLowerInvariant());
        if (extension != ".bin" && extension != ".mes") return;
        if (String.IsNullOrEmpty(entry.FullPath)) return;
        try
        {
            byte[] head = new byte[0x20];
            using (FileStream stream = File.OpenRead(entry.FullPath))
            {
                int read = 0;
                while (read < head.Length)
                {
                    int step = stream.Read(head, read, head.Length - read);
                    if (step <= 0) return;
                    read += step;
                }
            }
            entry.Family = FamilyOf(entry.RelativePath, head);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Levels follow the owner's definition: discovered, bytes, structure, preview, standard export.
    public static int LevelOf(string family)
    {
        switch (family)
        {
            case "texture": return 5;
            case "audio": return 5;
            case "package": return 4;
            case "model": return 4;
            case "animation": return 4;
            case "movie": return 3;
            case "map": return 3;
            case "text": return 3;
            case "sequence": return 3;
            case "font": return 2;
            default: return 2;
        }
    }

    public static string LevelName(int level)
    {
        switch (level)
        {
            case 1: return "discovered";
            case 2: return "bytes";
            case 3: return "structure";
            case 4: return "preview";
            default: return "standard export";
        }
    }

    public static List<string> FamiliesPresent(System.Collections.IEnumerable entries)
    {
        List<string> found = new List<string>();
        if (entries == null) return found;
        foreach (DqixAllFileEntry entry in entries)
        {
            string family = FamilyOf(entry);
            if (!found.Contains(family)) found.Add(family);
        }
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    public static string Summarize(System.Collections.IEnumerable entries)
    {
        if (entries == null) return "0 file(s)";
        Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int total = 0;
        foreach (DqixAllFileEntry entry in entries)
        {
            total++;
            string family = FamilyOf(entry);
            if (counts.ContainsKey(family)) counts[family]++; else counts[family] = 1;
        }
        if (total == 0) return "0 file(s)";
        List<string> parts = new List<string>();
        foreach (KeyValuePair<string, int> pair in counts) parts.Add(pair.Key + " " + pair.Value);
        parts.Sort(StringComparer.Ordinal);
        return total + " file(s) in " + counts.Count + " family(ies): " + String.Join(", ", parts.ToArray());
    }
}

// The header-only acceptance rules for a dialogue or label table, so the catalog can route a .bin
// from its first 0x20 bytes without parsing the whole file. These are the same rules
// DqixTextTable.Read enforces; the reader stays the authority.
public static class DqixTextTableHead
{
    static int I32(byte[] b, int p) { return b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24; }

    public static bool Matches(byte[] head)
    {
        if (head == null || head.Length < 0x20) return false;
        if (head[0] == 0x4E && head[1] == 0x41 && head[2] == 0x52 && head[3] == 0x43) return false; // NARC: hand off
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (blob < 0x10) return false;
        if (size < 0) return false;
        if (size > 0 && strings <= 0) return false;
        if (blob < head.Length && head[blob] == 0) return false; // the block starts with a string
        return true;
    }

    // With the real file length the block bounds are checked too, exactly as the reader checks them.
    public static bool Matches(byte[] head, long length)
    {
        if (!Matches(head)) return false;
        int blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (blob > length) return false;
                    if (blob == length) return size == 0 && strings == 0;
            if (size <= 0 || blob + size > length) return false;
            if (strings > 65536) return false;
            return true;
        }
    }


// One archive member as the catalog indexes it: the package that holds it, the member path, the
// family and the decoded size. The package path is the row context that finds it again.
public sealed class DqixCatalogMember
{
    public string PackageRelative;
    public string PackageFullPath;
    public string MemberPath;
    public string Family;
    public int Length;
}

// The member index cache: tab-separated text beside the prepared data, with the package count in
// the header, so a cache built from another build is refused instead of trusted.
public static class DqixMemberIndex
{
    public const string Magic = "DQIX-MEMBERS";
    public const int Version = 1;
    private const char Tab = (char)9;
    private const char NewLine = (char)10;

    public static string CachePath(string workspaceRoot)
    {
        if (String.IsNullOrEmpty(workspaceRoot)) throw new ArgumentException("A workspace root is required.", "workspaceRoot");
        return Path.Combine(workspaceRoot, "catalog-members-" + Version + ".tsv");
    }

    public static List<DqixCatalogMember> Load(string path, int expectedPackages)
    {
        if (!File.Exists(path)) return null;
        try
        {
            string[] rows = File.ReadAllLines(path);
            if (rows.Length == 0) return null;
            string[] header = rows[0].Split(Tab);
            if (header.Length < 3 || header[0] != Magic || header[1] != Version.ToString() || header[2] != expectedPackages.ToString()) return null;
            List<DqixCatalogMember> found = new List<DqixCatalogMember>(rows.Length - 1);
            for (int i = 1; i < rows.Length; i++)
            {
                if (rows[i].Length == 0) continue;
                string[] parts = rows[i].Split(Tab);
                if (parts.Length < 4) return null;
                int length;
                if (!Int32.TryParse(parts[3], out length)) return null;
                found.Add(new DqixCatalogMember { PackageRelative = parts[0], MemberPath = parts[1], Family = parts[2], Length = length });
            }
            return found;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // Null on success, else why the cache could not be written. A miss never fails the catalog.
    public static string Save(string path, int packages, List<DqixCatalogMember> members)
    {
        try
        {
            StringBuilder text = new StringBuilder();
            text.Append(Magic).Append(Tab).Append(Version).Append(Tab).Append(packages).Append(NewLine);
            foreach (DqixCatalogMember member in members)
                text.Append(member.PackageRelative).Append(Tab).Append(member.MemberPath).Append(Tab).Append(member.Family).Append(Tab).Append(member.Length).Append(NewLine);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, text.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
            return null;
        }
        catch (Exception error) { return error.Message; }
    }
}
