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
    // family needs its own header (a .bin table, a container under an unlisted extension) is
    // classified once, while loading, and the answer is kept here.
    public string Family;
    // True when the name rule cannot prove the family and no head has been read yet. A list row shows
    // this as "unresolved" instead of guessing a family from the extension.
    public bool Unresolved;
    // How the family was decided: name, cache, head magic, head table, head no table.
    public string FamilyEvidence;
    public long WriteTicks;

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
        // DirectoryInfo.EnumerateFiles fills size, time and attributes from the directory read itself. The
        // old loop asked for the same facts twice per file with File.GetAttributes and new FileInfo(path),
        // which is two extra system calls for 129,369 files and was most of the walk.
        System.Collections.Generic.IEnumerable<FileSystemInfo> found;
        try { found = new DirectoryInfo(full).EnumerateFiles("*", SearchOption.AllDirectories); }
        catch (DirectoryNotFoundException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (FileSystemInfo info in found)
        {
            FileInfo file = info as FileInfo;
            if (file == null) continue;
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            string path = file.FullName;
            // The tool's own head cache lives inside the workspace and must not appear as a resource,
            // or the list would grow by one file each time a family is resolved.
            string relativeCheck = path.Substring(full.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (relativeCheck.StartsWith("cache" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            DqixAllFileEntry entry = new DqixAllFileEntry();
            entry.FullPath = path;
            entry.Identity = DqixResourceIdentity.Relative(full, path);
            entry.RelativePath = entry.Identity;
            entry.Ancestry = DqixResourceIdentity.Ancestry(entry.RelativePath);
            entry.NativeId = String.Empty;
            entry.Length = file.Length;
            entry.WriteTicks = file.LastWriteTimeUtc.Ticks;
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

    // A bounded slice read from a resource at a known byte offset: the buffer holds only
    // the requested bytes, and every row label is the true resource-relative offset.
    public static string RenderHexSlice(byte[] bytes, long byteOffset)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (byteOffset < 0) throw new ArgumentOutOfRangeException("byteOffset");
        if (bytes.Length == 0) return EmptyFileText;
        return RenderRows(bytes, 0, bytes.Length, byteOffset);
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
    // The ancestry path of the selected file: ROM, then each container on the way down, then the
    // file itself. Every step above the file is clickable and searches for its own prefix.
    private readonly FlowLayoutPanel ancestry = new FlowLayoutPanel();
    private readonly TextBox hex = new TextBox();
    private readonly Label status = new Label();
    private readonly Button export = new Button();
    // The catalog keeps every entry and shows a filtered view, so a search never loses the
    // identity of a row that the filter hid.
    private readonly List<DqixAllFileEntry> allEntries = new List<DqixAllFileEntry>();
    private readonly TextBox searchBox = new TextBox();
    private readonly ComboBox familyFilter = new ComboBox();
    private string duplicateLeafNote = String.Empty;
    // Leftover copies are not listed; the footer says how many the build holds and what they are.
    private string leftoverNote = String.Empty;
    // Archive members are indexed once per workspace and merged into the same search, so a
    // model or texture name inside a package is findable from the catalog box.
    private readonly List<DqixCatalogMember> memberIndex = new List<DqixCatalogMember>();
    private readonly List<DqixCatalogMember> memberMatches = new List<DqixCatalogMember>();
    private volatile bool memberIndexBuilding;
    private volatile bool memberBuildCancelled;
    private bool catalogLoadPending;
    private string pendingMemberIndexRoot;
    private string memberIndexStatus = String.Empty;
    private string memberIndexDetail = String.Empty;
    private readonly List<DqixCatalogFailure> memberFailures = new List<DqixCatalogFailure>();
    private int memberPageIndex;
    private bool memberRowsShownHits;
    private readonly List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
    private readonly int hexByteLimit;
    private readonly TextBox offsetBox = new TextBox();
    private readonly TextBox lengthBox = new TextBox();
    private readonly Button goToOffset = new Button();
    private readonly Button extractSelected = new Button();
    private readonly ListBox memberRows = new ListBox();
    private readonly Button exportMember = new Button();
    private readonly Button exportMemberPng = new Button();
    private readonly Button exportArchiveZip = new Button();
    private readonly List<DqixArchiveMemberView> archiveMembers = new List<DqixArchiveMemberView>();
    // Movie preview and MP4 export go through the external FFmpeg binary; see DqixMovieTools.
    private readonly Button playMovie = new Button();
    private readonly Button exportMp4 = new Button();
    // The MP4 conversion runs on the shared worker, so a long movie does not hold the window and the
    // Cancel button can stop the converter with the token the worker hands it.
    private readonly Button cancelMovie = new Button();
    private readonly DqixWorker movieExport = new DqixWorker();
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
            int index = MatchIndexForRow(memberRows.SelectedIndex);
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
        exportMemberPng.Text = "Export member PNG..."; exportMemberPng.AutoSize = true; exportMemberPng.Name = "ExportArchiveMemberPng";
        exportMemberPng.Click += delegate { ExportSelectedArchiveMemberPng(null); };
        exportArchiveZip.Text = "Export package ZIP..."; exportArchiveZip.AutoSize = true; exportArchiveZip.Name = "ExportArchiveZip";
        exportArchiveZip.Click += delegate { ExportSelectedArchiveZipDialog(); };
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
        cancelMovie.Text = "Cancel MP4"; cancelMovie.AutoSize = true; cancelMovie.Name = "CancelMovieExport"; cancelMovie.Enabled = false;
        cancelMovie.AccessibleDescription = "Stop the MP4 conversion that is running; the part file is deleted.";
        cancelMovie.Click += delegate { CancelMovieExport(); };
        movieExport.Report = delegate(string message)
        {
            if (!IsHandleCreated) { status.Text = message; cancelMovie.Enabled = movieExport.IsBusy; exportMp4.Enabled = !movieExport.IsBusy; return; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    status.Text = message;
                    cancelMovie.Enabled = movieExport.IsBusy;
                    exportMp4.Enabled = !movieExport.IsBusy && currentIndex >= 0 && currentIndex < entries.Count && DqixMovieTools.IsMovie(entries[currentIndex].FullPath) && DqixMovieTools.MissingReason == null;
                });
            }
            catch (InvalidOperationException) { }
        };
        actions.Controls.Add(playMovie); actions.Controls.Add(exportMp4); actions.Controls.Add(cancelMovie);
        moviePlayer.Dock = DockStyle.Fill;
        layout.Controls.Add(moviePlayer, 0, 3);
        actions.Controls.Add(export); actions.Controls.Add(extractSelected); actions.Controls.Add(exportMember); actions.Controls.Add(exportMemberPng); actions.Controls.Add(exportArchive); actions.Controls.Add(exportArchiveZip); actions.Controls.Add(exportClip); actions.Controls.Add(loadCatalog);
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
        // A new row directly under the header holds the ancestry path. Every control below it moves
        // down one row, so nothing is rebuilt and no height is lost from the catalog or the hex view.
        layout.RowCount = 7;
        layout.RowStyles.Insert(1, new RowStyle(SizeType.AutoSize));
        foreach (Control child in layout.Controls) if (layout.GetRow(child) >= 1) layout.SetRow(child, layout.GetRow(child) + 1);
        ancestry.Name = "ArchiveAncestry"; ancestry.AutoSize = true; ancestry.WrapContents = true;
        ancestry.Dock = DockStyle.Fill; ancestry.Padding = new Padding(2, 0, 2, 2);
        layout.Controls.Add(ancestry, 0, 1);
        Controls.Add(layout);
        Controls.Add(status);
    }

    // Rebuilds the clickable path for one file. The last step is the file and is not a link, so the
    // path says where the file sits and offers a way back up, never a way into itself.
    public void ShowAncestry(DqixAllFileEntry entry)
    {
        ancestry.SuspendLayout();
        try
        {
            while (ancestry.Controls.Count > 0) ancestry.Controls[0].Dispose();
            AddAncestryStep("ROM", "", true);
            string relative = entry == null || entry.RelativePath == null ? String.Empty : entry.RelativePath.Replace('\\', '/');
            string[] parts = relative.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder prefix = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (prefix.Length > 0) prefix.Append('/');
                prefix.Append(parts[i]);
                AddAncestryStep(parts[i], prefix.ToString(), i < parts.Length - 1);
            }
            if (entry != null)
                ancestry.Controls.Add(new Label
                {
                    Text = "| " + DqixResourceIdentity.Native(entry.NativeId) + " | " + entry.Length + " B | sha256 " + SelectedSha256(entry.FullPath),
                    AutoSize = true, ForeColor = Color.White, Margin = new Padding(12, 4, 0, 0), Name = "ArchivedFileIdentity"
                });
        }
        finally { ancestry.ResumeLayout(); }
    }

    void AddAncestryStep(string text, string prefix, bool clickable)
    {
        if (ancestry.Controls.Count > 0)
            ancestry.Controls.Add(new Label { Text = ">", AutoSize = true, ForeColor = Color.Gainsboro, Margin = new Padding(4, 4, 4, 0) });
        LinkLabel step = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 4, 0, 0), Name = "AncestryStep" + ancestry.Controls.Count.ToString(CultureInfo.InvariantCulture) };
        if (clickable)
            step.LinkClicked += delegate { searchBox.Text = prefix; ApplyFilter(); rows.Focus(); };
        else
            step.LinkBehavior = LinkBehavior.NeverUnderline;
        ancestry.Controls.Add(step);
    }

    // SHA-256 of the selected file only, streamed and bounded: a huge member is named by size instead
    // of read whole, so a selection never stalls the window on a multi-gigabyte file.
    static string SelectedSha256(string path)
    {
        if (String.IsNullOrEmpty(path)) return "(none)";
        try
        {
            FileInfo info = new FileInfo(path);
            if (!info.Exists) return "(missing)";
            if (info.Length > 33554432L) return "(not hashed: " + info.Length + " B above the 32 MB display limit)";
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.SequentialScan))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", String.Empty).ToLowerInvariant();
        }
        catch (Exception error) { return "(not hashed: " + error.Message + ")"; }
    }

    // Every archive and file control the banner offers, named so a headless run can prove the set.
    public string ArchiveControlReport()
    {
        return "AncestryPath=" + (ancestry != null && ancestry.Controls.Count >= 0) +
            " MemberRows=" + (memberRows != null) + " Search=" + (searchBox != null) +
            " FamilyFilter=" + (familyFilter != null) + " Paging=" + (pageNext != null) +
            " RawHex=" + (hex != null) + " ByteRange=" + (goToOffset != null) +
            " ExtractSelected=" + (extractSelected != null) + " ExportRaw=" + (export != null) +
            " ExportMember=" + (exportMember != null) + " ExportMemberPng=" + (exportMemberPng != null) +
            " ExportArchiveZip=" + (exportArchiveZip != null) +
            " MoviePlay=" + (playMovie != null) + " MovieExport=" + (exportMp4 != null) +
            " MovieSeek=absent(reason: DqixMoviePlayer exposes no position and no volume)";
    }

    public static readonly string[] RequiredArchiveControls = new string[]
    {
        "AncestryPath=", "MemberRows=", "Search=", "FamilyFilter=", "Paging=", "RawHex=", "ByteRange=",
                    "ExtractSelected=", "ExportRaw=", "ExportMember=", "ExportMemberPng=", "ExportArchiveZip=", "MoviePlay=", "MovieExport="
    };

    public static List<string> MissingArchiveControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredArchiveControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }

    public int EntryCount { get { return entries.Count; } }
    // The same notification a mouse click raises: the list reports a new SelectedIndex. A probe on a
    // shown window uses this, so it drives the click path and not the programmatic one.
    public string ClickRow(int row)
    {
        if (row < 0 || row >= rows.Items.Count) throw new ArgumentOutOfRangeException("row");
        rows.SelectedIndex = row;
        ResolveSelected();
        return SelectedRelativePath;
    }

    // The first unresolved entries in the whole catalog, so a probe resolves real head cases and not
    // whichever names happen to sit on page one.
    // Unresolved .bin, .mes and .dat entries first: those are the files whose family needs the head, so
    // a sample of them shows proved labels instead of unknown ones.
    public List<DqixAllFileEntry> FirstUnresolvedTables(int count)
    {
        List<DqixAllFileEntry> picked = new List<DqixAllFileEntry>();
        foreach (DqixAllFileEntry entry in entries)
        {
            if (!entry.Unresolved) continue;
            string lower = entry.RelativePath.ToLowerInvariant();
            if (!lower.EndsWith(".bin") && !lower.EndsWith(".mes") && !lower.EndsWith(".dat")) continue;
            picked.Add(entry);
            if (picked.Count >= count) break;
        }
        return picked;
    }

    public List<DqixAllFileEntry> FirstUnresolved(int count)
    {
        List<DqixAllFileEntry> picked = new List<DqixAllFileEntry>();
        foreach (DqixAllFileEntry entry in entries)
        {
            if (!entry.Unresolved) continue;
            picked.Add(entry);
            if (picked.Count >= count) break;
        }
        return picked;
    }

    // The entry behind one row of the current page, so a probe can name what it resolved.
    public DqixAllFileEntry PageEntry(int index)
    {
        if (index < 0 || index >= rows.Items.Count) return null;
        return rows.Items[index] as DqixAllFileEntry;
    }

    // Selection is where a head-based family is proved and written to the workspace cache. The name
    // family stays on every row, so a selection cannot fail because its head is inconvenient.
    public string ResolveSelected()
    {
        DqixAllFileEntry entry = entries.Count == 0 || rows.SelectedIndex < 0 || rows.SelectedIndex >= rows.Items.Count
            ? null : rows.Items[rows.SelectedIndex] as DqixAllFileEntry;
        if (entry == null) return null;
        string evidence = DqixResourceCatalog.Resolve(entry);
        status.Text = entry.RelativePath + " | family " + entry.Family + " | " + evidence;
        rows.Invalidate();
        return evidence;
    }

    // A whole family asked for on purpose: a background job with a progress line and the existing
    // Cancel button, writing the same cache. Never on the load path.
    public void ResolveFamilyAsync(string family)
    {
        if (loader.IsBusy) throw new InvalidOperationException("A catalog job is already running.");
        List<DqixAllFileEntry> todo = new List<DqixAllFileEntry>();
        foreach (DqixAllFileEntry entry in entries)
            if (entry.Unresolved && (String.IsNullOrEmpty(family) || String.Equals(entry.Family, family, StringComparison.OrdinalIgnoreCase))) todo.Add(entry);
        if (todo.Count == 0) { status.Text = "No unresolved files for that family."; return; }
        status.Text = "Resolving " + todo.Count + " head(s) in the background; Cancel stops it.";
        cancelLoad.Enabled = true;
        loader.Report = delegate(string message) { status.Text = message; };
        loader.Start("Catalog head pass", delegate(CancellationToken token)
        {
            int done = 0;
            foreach (DqixAllFileEntry entry in todo)
            {
                DqixWorker.ThrowIfCancelled(token);
                DqixResourceCatalog.Resolve(entry);
                if (++done % 64 == 0) loader.Report("Resolved " + done + " of " + todo.Count + " head(s).");
            }
            if (DqixHeadCache.Shared != null) DqixHeadCache.Shared.Flush();
            loader.Report("Resolved " + done + " head(s), kept in the workspace cache.");
        });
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
            if (memberRowsShownHits) return null;
            int index = MemberRowIndex;
            return index < 0 || index >= archiveMembers.Count ? null : archiveMembers[index].Path;
        }
    }
    public string SelectedArchiveMemberDescription
    {
        get
        {
            if (memberRowsShownHits) return null;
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
        // Search hits are rows of other packages. Reading archiveMembers[index] here showed - and
        // exported - a member the opened package does not hold, under the clicked row's own name.
        if (memberRowsShownHits)
        {
            int match = MatchIndexForRow(index);
            hex.Text = String.Empty;
            if (match < 0 || match >= memberMatches.Count) { status.Text = String.Empty; return; }
            DqixCatalogMember hit = memberMatches[match];
            status.Text = hit.PackageRelative + "!" + hit.MemberPath
                + " - this is a member inside a package, not a row of the opened package. Open it to read its bytes.";
            return;
        }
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
        if (memberRowsShownHits) throw new InvalidOperationException("The member list shows search hits from every package. Choose the hit to open its package first.");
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
        if (memberRowsShownHits)
        {
            status.Text = "Export refused: the member list shows search hits, so a row is not a member of the opened package. Choose the hit to open its package, then export its member.";
            return null;
        }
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
    // Exports the selected texture-member row as a PNG made from the same binding and renderer as
    // the preview panel. The raw member export above is unchanged; a refusal names its reason.
    public string ExportSelectedArchiveMemberPng(string destinationPath)
    {
        if (memberRowsShownHits)
        {
            status.Text = "Export refused: the member list shows search hits, so a row is not a member of the opened package. Choose the hit to open its package, then export its member.";
            return null;
        }
        int index = MemberRowIndex;
        if (index < 0 || index >= archiveMembers.Count) { status.Text = "Select a package member before exporting."; return null; }
        DqixArchiveMemberView member = archiveMembers[index];
        if (currentIndex < 0 || currentIndex >= entries.Count) { status.Text = "Select a file before exporting."; return null; }
        if (String.IsNullOrEmpty(destinationPath))
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export one package member as PNG";
                dialog.Filter = "PNG image (*.png)|*.png";
                dialog.FileName = DqixTextureMember.SafeStem(member.Path) + ".png";
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                destinationPath = dialog.FileName;
            }
        }
        List<DqixTextureMemberSource> sources = new List<DqixTextureMemberSource>();
        foreach (DqixArchiveMemberView source in archiveMembers)
            if (source != null && source.Data != null) sources.Add(new DqixTextureMemberSource(source.Path, source.Data));
        DqixTextureMemberPreview preview = DqixTextureMember.Read(member.Data, member.Path, sources);
        try
        {
            if (!preview.Ok) { status.Text = member.Path + " - PNG export refused: " + preview.Describe(); return null; }
            string hash = DqixTextureMember.ExportPng(preview, destinationPath);
            status.Text = member.Path + " - exported PNG " + preview.Width + "x" + preview.Height + " SHA256 " + hash + ".";
            return hash;
        }
        catch (Exception error) { status.Text = member.Path + " - PNG export refused: " + error.Message; return null; }
        finally { preview.Dispose(); }
    }

    void ExportSelectedArchiveZipDialog()
    {
        if (currentIndex < 0 || currentIndex >= entries.Count) { status.Text = "Select a file before exporting."; return; }
        DqixAllFileEntry entry = entries[currentIndex];
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export package as ZIP (members and manifest)";
            dialog.Filter = "ZIP archive (*.zip)|*.zip";
            dialog.FileName = DqixPackageZip.SafeStem(Path.GetFileName(entry.FullPath)) + ".zip";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ExportSelectedArchiveZip(dialog.FileName);
        }
    }

    public string ExportSelectedArchiveZip(string destinationPath)
    {
        if (currentIndex < 0 || currentIndex >= entries.Count)
        {
            status.Text = "Select a file before exporting.";
            return null;
        }
        if (String.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
        DqixAllFileEntry entry = entries[currentIndex];
        try
        {
            byte[] bytes = File.ReadAllBytes(entry.FullPath);
            DqixPackageZipSource source = new DqixPackageZipSource();
            source.OriginalPath = entry.RelativePath;
            DqixPackageZipResult result = DqixPackageZip.ReadAndWrite(bytes, Path.GetFileName(entry.FullPath), entry.FullPath, source, destinationPath);
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - wrote package ZIP " + Path.GetFileName(destinationPath)
                + " (" + result.MemberCount + " member file(s), SHA256 " + result.ZipSHA256 + ").";
            return result.ZipSHA256;
        }
        catch (Exception error)
        {
            status.Text = DqixResourceIdentity.Describe(entry.RelativePath, entry.NativeId) + " - package ZIP export refused: " + error.Message;
            return null;
        }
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
        // One code path with the worker load, so the stage table describes the load the section does.
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        List<DqixAllFileEntry> loaded = DqixCatalogLoad.Build(root, null);
        long buildMs = watch.ElapsedMilliseconds;
        ApplyEntries(loaded);
        long applyMs = watch.ElapsedMilliseconds - buildMs;
        StageTable = DqixCatalogLoad.LastStageTable + "; tree and list fill " + applyMs + " ms; load total " + watch.ElapsedMilliseconds + " ms";
    }

    // The stages of the last synchronous load on this browser, in ms. Empty until a load runs.
    public string StageTable = "not run";

    // Starts the same load on a worker thread. The list changes only when the walk finishes: a cancel
    // leaves the rows that were already shown, and the status line says so.
    public void LoadFromRootAsync(string root)
    {
        if (loader.IsBusy) throw new InvalidOperationException("A catalog load is already running.");
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException("No prepared workspace directory: " + root);
        loadingRoot = root;
        catalogLoadPending = true;
        pendingMemberIndexRoot = null;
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
            Action apply = delegate
            {
                catalogLoadPending = false;
                ApplyEntries(loaded);
                // The scan just produced this complete snapshot. A member-index request that arrived
                // while the scan was running now builds or loads from that snapshot, never from the
                // empty list that existed before the scan finished.
                string pending = pendingMemberIndexRoot;
                pendingMemberIndexRoot = null;
                if (!String.IsNullOrEmpty(pending)) LoadMemberIndexFromSnapshot(pending, loaded);
            };
            if (!IsHandleCreated) { apply(); return; }
            Invoke(apply);
        });
    }

    public void CancelLoad()
    {
        catalogLoadPending = false;
        pendingMemberIndexRoot = null;
        loader.Cancel();
    }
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
        int leftovers = DqixCatalogLoad.LastLeftoverCount;
        leftoverNote = leftovers > 0 ? " " + leftovers + " source-control leftover(s) are not listed: copies the source-control tool left behind, not game files." : String.Empty;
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
public const int MemberPageSize = 500;
public int MemberIndexCount { get { return memberIndex.Count; } }
public string MemberIndexStatus { get { return memberIndexStatus; } }
// The 400-row cap is gone: every match is kept and the list pages over them, so a search can never
// silently hide a member that exists.
public bool MemberSearchLimited { get { return false; } }
public int MemberMatchCount { get { return memberMatches.Count; } }
public int MemberPageIndex { get { return memberPageIndex; } }
public int MemberPageCount { get { return DqixCatalogPaging.Count(memberMatches.Count, MemberPageSize); } }
public string MemberPageText { get { return DqixCatalogPaging.Describe(memberPageIndex, memberMatches.Count, MemberPageSize); } }
public int MemberIndexFailureCount { get { return memberFailures.Count; } }
public string MemberIndexDetail { get { return memberIndexDetail; } }
public bool MemberIndexBuildCancelled { get { return memberBuildCancelled; } }
public bool MemberIndexBuilding { get { return memberIndexBuilding; } }
public string MemberIndexPendingRoot { get { return pendingMemberIndexRoot ?? ""; } }
public List<DqixCatalogMember> MemberIndexSnapshot() { return new List<DqixCatalogMember>(memberIndex); }
public List<DqixCatalogFailure> MemberIndexFailures() { return new List<DqixCatalogFailure>(memberFailures); }
public string MemberIndexFailureSummary()
{
    if (memberFailures.Count == 0) return "no archive refused";
    StringBuilder text = new StringBuilder();
    text.Append(memberFailures.Count).Append(" archive(s) refused");
    int shown = 0;
    foreach (DqixCatalogFailure failure in memberFailures)
    {
        text.Append(shown == 0 ? ": " : "; ").Append(failure.Describe());
        if (++shown >= 5) break;
    }
    return text.ToString();
}

// Raised on the UI thread when the member index is ready, from cache or from a fresh build, so
// views that list members can fill themselves without polling.
public event Action MemberIndexReady;
// A member hit the user chose: the owning panel opens it, so no second pick is needed.
public event Action<DqixCatalogMember> MemberActivated;

// Stops the member index build at the next package. The rows already on screen stay, and the status
// line says the build was cancelled instead of showing an empty index.
public void CancelMemberIndex()
{
    memberBuildCancelled = true;
    memberIndexStatus = "Member index: cancel requested; the list is unchanged.";
}

// The page of member hits the list shows, without dropping any match. GoToMemberPage, the two step
// methods and a click all land here, so the header and the rows always agree.
public void GoToMemberPage(int page)
{
    memberPageIndex = DqixCatalogPaging.Clamp(page, memberMatches.Count, MemberPageSize);
    ShowMemberHits();
}

public void NextMemberPage() { GoToMemberPage(memberPageIndex + 1); }
public void PreviousMemberPage() { GoToMemberPage(memberPageIndex - 1); }

// The identity of every match on the page, in list order, so a test can read the page without the
// window.
public string[] MemberPageIdentities
{
    get
    {
        int start = DqixCatalogPaging.Start(memberPageIndex, memberMatches.Count, MemberPageSize);
        int length = DqixCatalogPaging.Length(memberPageIndex, memberMatches.Count, MemberPageSize);
        string[] found = new string[length];
        for (int i = 0; i < length; i++) found[i] = memberMatches[start + i].Identity;
        return found;
    }
}

// A row in the member list is a position on the page, so the match it stands for is the page start
// plus the row. Without this, page two would activate a row from page one.
int MatchIndexForRow(int row)
{
    if (row < 0) return -1;
    return DqixCatalogPaging.Start(memberPageIndex, memberMatches.Count, MemberPageSize) + row;
}

void ShowMemberHits()
{
    if (memberMatches.Count == 0)
    {
        if (memberRowsShownHits)
        {
            memberRowsShownHits = false;
            memberRows.BeginUpdate();
            memberRows.Items.Clear();
            memberRows.EndUpdate();
            LoadArchiveMembers();
        }
        return;
    }
    memberPageIndex = DqixCatalogPaging.Clamp(memberPageIndex, memberMatches.Count, MemberPageSize);
    int start = DqixCatalogPaging.Start(memberPageIndex, memberMatches.Count, MemberPageSize);
    int length = DqixCatalogPaging.Length(memberPageIndex, memberMatches.Count, MemberPageSize);
    memberRows.BeginUpdate();
    memberRows.Items.Clear();
    for (int i = 0; i < length; i++)
    {
        DqixCatalogMember member = memberMatches[start + i];
        memberRows.Items.Add(member.PackageRelative + "!" + member.MemberPath);
    }
    memberRows.EndUpdate();
    memberRowsShownHits = true;
}

// Load the cached member index for this workspace, or build it once on a worker thread. The cache is
// validated against the workspace's own preparation identity, a fingerprint of the package inventory,
// the cache format and the reader schema. A cache that fails any of those is refused by name and
// rebuilt; it is never trusted and never silently reused.
public void LoadMemberIndex(string root)
{
    memberFailures.Clear();
    memberBuildCancelled = false;
    if (String.IsNullOrEmpty(root) || MemberIndexReader == null) { memberIndexStatus = "Member index unavailable: no archive reader attached."; return; }
    if (catalogLoadPending)
    {
        // The asynchronous scan has not published its complete snapshot yet. Asking for the index
        // now must not count zero packages or trust/save an empty cache; the scan completion runs
        // this request against the completed snapshot instead.
        pendingMemberIndexRoot = root;
        memberIndexStatus = "Member index: waiting for the catalog scan to finish before reading or saving any cache.";
        return;
    }
    LoadMemberIndexFromSnapshot(root, new List<DqixAllFileEntry>(allEntries));
}

void LoadMemberIndexFromSnapshot(string root, List<DqixAllFileEntry> snapshot)
{
    memberFailures.Clear();
    if (snapshot == null) snapshot = new List<DqixAllFileEntry>();
    int packages = DqixWorkspaceIdentity.PackageCount(snapshot);
    string fingerprint = DqixWorkspaceIdentity.PackageFingerprint(snapshot);
    DqixWorkspaceIdentity identity = DqixWorkspaceIdentity.Capture(root);
    DqixIndexRequirements wanted = DqixIndexRequirements.For(identity.Id, fingerprint, packages);
    memberIndexDetail = identity.Describe() + "; " + DqixCatalogSchema.Describe();
    if (packages <= 0)
    {
        // A zero-package catalog cannot prove an empty member index. Do not read or write a cache
        // for it; the completed snapshot decides when the catalog really holds no packages.
        memberIndex.Clear();
        memberFailures.Clear();
        memberIndexStatus = "Member index: no packages in the completed catalog scan; no cache was read or saved.";
        RebuildFamilyChoices();
        ApplyFilter();
        if (MemberIndexReady != null) MemberIndexReady();
        return;
    }
    string cache = DqixMemberIndex.CachePath(root);
    DqixMemberIndexResult cached = DqixMemberIndex.Load(cache, wanted);
    if (!cached.Refused)
    {
        memberIndex.Clear();
        memberIndex.AddRange(cached.Members);
        memberFailures.AddRange(cached.Failures);
        memberIndexStatus = "Member index: " + memberIndex.Count + " member(s) from " + packages + " package(s), read from the cache"
            + (memberFailures.Count > 0 ? "; " + MemberIndexFailureSummary() : "") + ".";
        RebuildFamilyChoices();
        ApplyFilter();
        if (MemberIndexReady != null) MemberIndexReady();
        return;
    }
    if (memberIndexBuilding) return;
    memberIndexBuilding = true;
    memberIndexStatus = "Member index: " + cached.Detail + "; rebuilding from " + packages + " package(s)...";
    List<DqixAllFileEntry> snapshotCopy = new List<DqixAllFileEntry>(snapshot);
    System.Threading.ThreadPool.QueueUserWorkItem(delegate
    {
        List<DqixCatalogMember> built = new List<DqixCatalogMember>();
        List<DqixCatalogFailure> failed = new List<DqixCatalogFailure>();
        string error = null;
        bool cancelled = false;
        try
        {
            foreach (DqixAllFileEntry entry in snapshotCopy)
            {
                if (memberBuildCancelled) { cancelled = true; break; }
                if (DqixResourceCatalog.FamilyOf(entry) != "package") continue;
                try
                {
                    List<DqixArchiveMemberView> members = MemberIndexReader(entry.FullPath);
                    if (members == null)
                    {
                        failed.Add(new DqixCatalogFailure { PackageRelative = entry.RelativePath, Reason = "the reader returned no member list" });
                        continue;
                    }
                    foreach (DqixArchiveMemberView member in members)
                        built.Add(new DqixCatalogMember
                        {
                            PackageRelative = entry.RelativePath,
                            PackageFullPath = entry.FullPath,
                            MemberPath = member.Path,
                            Family = DqixResourceCatalog.FamilyOf(member.Path),
                            Length = member.Data == null ? 0 : member.Data.Length
                        });
                }
                catch (Exception failure) { failed.Add(new DqixCatalogFailure { PackageRelative = entry.RelativePath, Reason = failure.Message }); }
            }
            if (!cancelled)
            {
                string writeError = DqixMemberIndex.Save(cache, wanted, built, failed);
                if (writeError != null) error = writeError;
            }
        }
        catch (Exception failure) { error = failure.Message; }
        Action finish = delegate
        {
            memberIndexBuilding = false;
            try
            {
            if (cancelled)
            {
                memberIndexStatus = "Member index: cancelled after " + built.Count + " member(s); the list is unchanged.";
                return;
            }
            memberIndex.Clear();
            memberIndex.AddRange(built);
            memberFailures.Clear();
            memberFailures.AddRange(failed);
            memberIndexStatus = "Member index: " + memberIndex.Count + " member(s) from " + packages + " package(s)"
                + (memberFailures.Count > 0 ? "; " + MemberIndexFailureSummary() : "")
                + (error == null ? ", cached beside the build." : "; cache not written: " + error);
            RebuildFamilyChoices();
            ApplyFilter();

            if (MemberIndexReady != null) MemberIndexReady();
}catch (Exception) { }
        };
        try
        {
            if (!IsHandleCreated) { finish(); return; }
            BeginInvoke(finish);
        }
        catch (InvalidOperationException) { finish(); }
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


    // The family list offers every family the catalog can filter on: those of the standalone files and
    // those of the archive members, so filtering by family reaches both kinds of row.
    void RebuildFamilyChoices()
    {
        string previous = FamilyFilter;
        List<string> families = DqixResourceCatalog.FamiliesPresent(allEntries);
        foreach (DqixCatalogMember member in memberIndex)
        {
            string family = member.Family == null ? DqixResourceCatalog.FamilyOf(member.MemberPath) : member.Family;
            if (!families.Contains(family)) families.Add(family);
        }
        families.Sort(StringComparer.Ordinal);
        familyFilter.Items.Clear();
        familyFilter.Items.Add(DqixResourceCatalog.AllFamilies);
        foreach (string family in families) familyFilter.Items.Add(family);
        int index = 0;
        if (!String.IsNullOrEmpty(previous))
            for (int i = 0; i < familyFilter.Items.Count; i++)
                if (String.Equals(Convert.ToString(familyFilter.Items[i]), previous, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
        familyFilter.SelectedIndex = index;
    }

    // Search is a case-insensitive substring over the relative path; the family filter is an exact
    // match. Both narrow the view and the member hit list, never the identity behind a row. A family
    // filter applies to members with or without a search, so choosing "model" reaches the models inside
    // packages as well as the loose ones.
    public void ApplyFilter()
    {
        string query = searchBox.Text == null ? String.Empty : searchBox.Text.Trim();
        string family = FamilyFilter;
        bool familyOn = !String.IsNullOrEmpty(family) && family != DqixResourceCatalog.AllFamilies;
        entries.Clear();
        foreach (DqixAllFileEntry entry in allEntries)
        {
            if (query.Length > 0 && (entry.RelativePath == null || entry.RelativePath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)) continue;
            if (familyOn && !String.Equals(DqixResourceCatalog.FamilyOf(entry), family, StringComparison.OrdinalIgnoreCase)) continue;
            entries.Add(entry);
        }
        pageIndex = 0;
        ShowPage();
        currentIndex = -1;
        if (allEntries.Count == 0) { status.Text = "All Files is empty."; return; }
        bool filtered = query.Length > 0 || familyOn;
        // Every match is kept. The list pages over them, so a search that matches ten thousand members
        // reports ten thousand and shows the first page, instead of stopping at a silent cap.
        memberMatches.Clear();
        memberPageIndex = 0;
        if ((query.Length > 0 || familyOn) && memberIndex.Count > 0)
        {
            foreach (DqixCatalogMember member in memberIndex)
            {
                if (member.MemberPath == null) continue;
                if (query.Length > 0
                    && member.MemberPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && (member.PackageRelative == null || member.PackageRelative.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                if (familyOn)
                {
                    string memberFamily = member.Family == null ? DqixResourceCatalog.FamilyOf(member.MemberPath) : member.Family;
                    if (!String.Equals(memberFamily, family, StringComparison.OrdinalIgnoreCase)) continue;
                }
                memberMatches.Add(member);
            }
        }
        // The member list is rebuilt on every filter change. Rows from an earlier query must not survive
        // a search that found nothing, and when neither a search nor a family filter is active the list
        // goes back to the selected package's own members.
        ShowMemberHits();
        status.Text = "Catalog: " + entries.Count + " of " + allEntries.Count + " file(s)"
            + (filtered ? " matching" : String.Empty) + " - " + DqixResourceCatalog.Summarize(entries)
            + (memberMatches.Count > 0 ? "; " + memberMatches.Count + " member(s) inside packages"
                + (MemberPageCount > 1 ? " (page " + (memberPageIndex + 1) + " of " + MemberPageCount + ", " + MemberPageText + ")" : String.Empty) : String.Empty)
            + (memberFailures.Count > 0 ? "; " + memberFailures.Count + " archive(s) refused" : String.Empty)
            + duplicateLeafNote + leftoverNote;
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
            ShowAncestry(entry);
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
        exportMp4.Enabled = ready && !movieExport.IsBusy;
        cancelMovie.Enabled = movieExport.IsBusy;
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
        if (movieExport.IsBusy) { status.Text = "An MP4 conversion is already running; press Cancel MP4 first."; return; }
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export this movie as MP4";
            dialog.Filter = "MP4 (*.mp4)|*.mp4";
            dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".mp4";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            StartMovieExport(path, dialog.FileName);
        }
    }

    // The conversion itself. The destination is checked before the worker starts, and the converter
    // writes a part file in the temp folder, so a cancel leaves no MP4 that could look finished.
    public void StartMovieExport(string moviePath, string destination)
    {
        if (movieExport.IsBusy) throw new InvalidOperationException("An MP4 conversion is already running.");
        try { DqixExportRules.RequireNewFile(destination, "MP4 file name"); }
        catch (Exception error) { status.Text = "Movie export refused: " + error.Message; return; }
        string movie = moviePath;
        string target = Path.GetFullPath(destination);
        exportMp4.Enabled = false;
        cancelMovie.Enabled = true;
        movieExport.Start("Export " + Path.GetFileName(movie) + " to MP4", delegate(CancellationToken cancel)
        {
            DqixMovieTools.ExportMp4(movie, target, cancel);
        });
    }

    public void CancelMovieExport()
    {
        if (!movieExport.IsBusy) { status.Text = "No MP4 conversion is running."; return; }
        movieExport.Cancel();
    }

    public bool MovieExportBusy { get { return movieExport.IsBusy; } }

    // A conversion or a preview still running is stopped and waited for here, so closing the window
    // leaves no FFmpeg child and no half-written part file behind.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            movieExport.Cancel();
            movieExport.Wait(5000);
            moviePlayer.Stop();
        }
        base.Dispose(disposing);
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
public static partial class DqixResourceCatalog
{
    public const string AllFamilies = "All families";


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

// ===== Per-resource capability records (V1.0 closeout, catalog and coverage) =====
// The report this replaces asked one question per family and gave one answer for every file in it:
// "fully supported" once three sample files had exported. That is wrong in method, because it never
// says how many files were proved, and it never says which ones. This model keeps one record per
// resource and reports nine capabilities apart from each other. The family is never the unit of the
// claim: the file is. A family claim is shown only as a proof size ("proved on 205 of 13,114").

// The nine names the report carries, in the order the owner asked for them. The first five are
// cumulative (an exportable file is also previewable, decoded, identified and discovered); the last
// four are exclusive, so every resource sits in exactly one of them.
public static class DqixCapabilityName
{
    public const string Discovered = "discovered";
    public const string Identified = "identified";
    public const string StructurallyDecoded = "structurally-decoded";
    public const string MeaningfullyPreviewable = "meaningfully-previewable";
    public const string StandardFormatExportable = "standard-format-exportable";
    public const string PartiallySupported = "partially-supported";
    public const string RawOnly = "raw-only";
    public const string Refused = "refused";
    public const string Unidentified = "unidentified";

    public static readonly string[] Cumulative = { Discovered, Identified, StructurallyDecoded, MeaningfullyPreviewable, StandardFormatExportable };
    public static readonly string[] Exclusive = { StandardFormatExportable, PartiallySupported, RawOnly, Refused, Unidentified };
    public static readonly string[] All = { Discovered, Identified, StructurallyDecoded, MeaningfullyPreviewable, StandardFormatExportable, PartiallySupported, RawOnly, Refused, Unidentified };

    public static string Definition(string capability)
    {
        switch (capability)
        {
            case Discovered: return "The file is in the ROM resource population and the catalog lists it.";
            case Identified: return "A family is named from the file's own bytes or its archive context, not from the extension alone.";
            case StructurallyDecoded: return "This file's own container or record structure was parsed and validated, and the result is recorded.";
            case MeaningfullyPreviewable: return "The panel shows the content as more than hexadecimal: typed rows, tiles, strings, a mesh or a frame.";
            case StandardFormatExportable: return "The file can be written out in a standard format: PNG, OBJ, glTF, CSV, JSON, WAV, MP4, UTF-8 or a native container.";
            case PartiallySupported: return "Some part of this file is decoded and at least one named part is not, or no part of it is decoded yet.";
            case RawOnly: return "The bytes are listed, hex-viewed and extracted unchanged, and nothing in them is interpreted.";
            case Refused: return "A reader was tried on this file and refused it, and the reason is recorded.";
            default: return "No family was named for this file, so only its bytes are known.";
        }
    }
}

// One resource's record. Every flag is a separate fact about this one file, so a count of any flag is
// a count of files, not of families.
public sealed class DqixResourceCapability
{
    public string Identity = "";          // workspace-relative source path, and for a member the chain
    public string Family = "unknown";
    public string Signature = "(empty)";  // first four bytes as four characters or as hex
    public string Extension = "";
    public long Bytes;
    public string Ancestry = "";          // directory or container chain; empty at the root
    public string NativeId = DqixResourceIdentity.UnknownNative;

    public bool Identified;
    public bool StructurallyDecoded;
    public bool MeaningfullyPreviewable;
    public bool StandardFormatExportable;
    public bool Refused;

    // The exclusive bucket this file sits in, and why.
    public string Resolution = DqixCapabilityName.Unidentified;
    public string Reason = "";
    public string Evidence = "";
    // How the export claim for this file is backed: a direct per-file proof, a family code-path proof
    // with its own count, or nothing.
    public string ExportProof = "none";
    public string StructureCheck = "not attempted";
    // The class that reads this family, and the one line that reader returned for this file. ReadBy is
    // empty when no reader exists in the tree, which is what keeps a raw-only grade honest.
    public string ReadBy = "";
    public string ReaderNote = "";
    public bool HasReader;

    public bool Discovered { get { return Identity.Length > 0; } }

    public bool Has(string capability)
    {
        switch (capability)
        {
            case DqixCapabilityName.Discovered: return Discovered;
            case DqixCapabilityName.Identified: return Identified;
            case DqixCapabilityName.StructurallyDecoded: return StructurallyDecoded;
            case DqixCapabilityName.MeaningfullyPreviewable: return MeaningfullyPreviewable;
            case DqixCapabilityName.StandardFormatExportable: return StandardFormatExportable;
            case DqixCapabilityName.PartiallySupported: return Resolution == DqixCapabilityName.PartiallySupported;
            case DqixCapabilityName.RawOnly: return Resolution == DqixCapabilityName.RawOnly;
            case DqixCapabilityName.Refused: return Resolution == DqixCapabilityName.Refused;
            case DqixCapabilityName.Unidentified: return Resolution == DqixCapabilityName.Unidentified;
            default: return false;
        }
    }

    // A member's identity is "package!member" and its ancestry is the container chain above it, so
    // identical bytes inside two archives stay two resources.
    public string Describe()
    {
        return Identity + " | family: " + Family + " | " + Resolution + " | " + Reason;
    }
}

// Structural checks, kept apart from every reader: they validate the container that a reader would
// walk (magic, declared size, section or block table, declared record counts) and never decode
// content. A file that passes is one a reader can start on. A file that fails is reported as refused
// with the failing rule, instead of being counted as decoded. "unchecked" means no invariant is
// known for that family, so the family's proof count decides and the row says so.
public static class DqixStructureCheck
{
    public const int HeadBytes = 64;
    // Bytes actually read from disk for head checks, so the cost per file is a number and not a guess.
    public static long HeadBytesRead;
    public const string Ok = "ok";
    public const string Unchecked = "unchecked";
    public const string RefusedPrefix = "refused: ";
    // The file on disk is the packed form of its family: the wrapper header is checked, and the
    // family reader decompresses it. That is not the same as decoding the payload here.
    public const string WrappedPrefix = "wrapped: ";
    // The file on disk is packed, and its payload header was checked inside the wrapper: the payload
    // starts with the family magic and its own size word equals the wrapper size. That is a decode of
    // the header, not a guess, and the exporter reads the payload with the same rule.
    public const string DecodedPrefix = "decoded: ";

    public static byte[] ReadHead(string path)
    {
        if (String.IsNullOrEmpty(path)) return new byte[0];
        try
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] head = new byte[HeadBytes];
                int read = 0;
                while (read < head.Length)
                {
                    int step = stream.Read(head, read, head.Length - read);
                    if (step <= 0) break;
                    read += step;
                }
                HeadBytesRead += read;
                if (read == head.Length) return head;
                byte[] shorter = new byte[read];
                Array.Copy(head, shorter, read);
                return shorter;
            }
        }
        catch (IOException) { return new byte[0]; }
        catch (UnauthorizedAccessException) { return new byte[0]; }
    }

    public static string Signature(byte[] head)
    {
        if (head == null || head.Length == 0) return "(empty)";
        int length = head.Length < 4 ? head.Length : 4;
        bool printable = true;
        for (int i = 0; i < length; i++) if (head[i] < 0x20 || head[i] > 0x7E) { printable = false; break; }
        if (printable)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < length; i++) text.Append((char)head[i]);
            return text.ToString();
        }
        StringBuilder hex = new StringBuilder("0x");
        for (int i = 0; i < length; i++) hex.Append(head[i].ToString("X2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }

    static bool Magic(byte[] head, string text)
    {
        if (head == null || head.Length < text.Length) return false;
        for (int i = 0; i < text.Length; i++) if (head[i] != (byte)text[i]) return false;
        return true;
    }

    static int U16(byte[] head, int at) { if (head == null || at + 1 >= head.Length) return -1; return head[at] | head[at + 1] << 8; }
    static long U32(byte[] head, int at)
    {
        if (head == null || at + 3 >= head.Length) return -1;
        return (long)(uint)(head[at] | head[at + 1] << 8 | head[at + 2] << 16 | head[at + 3] << 24);
    }

    // A Nitro NNS container: magic, a byte-order mark, the declared size, the header size and the
    // section table. The three rules the codebase's own readers (DqixNsbmd, DqixNsbtx, DqixNsbca) walk.
    static string Nns(byte[] head, long length)
    {
        if (head == null || head.Length < 0x14) return RefusedPrefix + "shorter than a Nitro header (16 bytes).";
        // A packed member keeps the LZ10 wrapper: type 0x10, then the decoded size in three bytes, and
        // the G3D header starts at 4. The declared size inside the header is the decoded size, so it is
        // compared with that, never with the packed length on disk.
        int at = 0;
        long expected = length;
        if (head[0] == 0x10 && head.Length >= 0x18)
        {
            long decoded = (long)(head[1] | head[2] << 8 | head[3] << 16);
            if (decoded <= 0) return RefusedPrefix + "declared decoded size " + decoded + " is not a positive size.";
            if (decoded > 0x10000000) return RefusedPrefix + "declared decoded size " + decoded + " is larger than any G3D member.";
            if (decoded <= length) return RefusedPrefix + "declared decoded size " + decoded + " does not exceed the packed length " + length + ".";
            return WrappedPrefix + "LZ10 wrapper, " + decoded + " bytes decoded from " + length + " on disk.";
        }
        if (head.Length < at + 0x14) return RefusedPrefix + "shorter than a Nitro header (16 bytes).";
        // NNS G3D files (NSBMD, NSBTX, NSBCA) store the mark as FF FE, the same bytes a NARC uses.
        bool bigMark = head[at + 4] == 0xFF && head[at + 5] == 0xFE;
        bool littleMark = head[at + 4] == 0xFE && head[at + 5] == 0xFF;
        if (!bigMark && !littleMark) return RefusedPrefix + "no byte-order mark at " + (at + 4) + ".";
        int headerSize = U16(head, at + 0x0C);
        int sections = U16(head, at + 0x0E);
        long size = U32(head, at + 0x08);
        if (headerSize < 0x10) return RefusedPrefix + "declared header size " + headerSize + " is below 16.";
        if (sections <= 0 || sections > 8) return RefusedPrefix + "declared section count " + sections + " is outside 1..8.";
        if (size != expected) return RefusedPrefix + "declared size " + size + " differs from " + (at == 0 ? "the file length " : "the decoded size ") + expected + ".";
        if (at + 0x10 + sections * 4 > head.Length) return RefusedPrefix + "the section table runs past the bytes read.";
        for (int i = 0; i < sections; i++)
        {
            long offset = U32(head, at + 0x10 + i * 4);
            if (offset < 0 || offset >= expected) return RefusedPrefix + "section " + i + " starts at " + offset + ", outside the file.";
        }
        return Ok;
    }
    // A packed texture: the first byte names the compression (0x10 LZ10, 0x11 LZ11), bytes 1..3 give the
    // decoded size, the payload at 4 starts with BTX0, and the BTX0 size word at 12 repeats the decoded
    // size. Both numbers must agree with each other and the decoded size must exceed the packed length.
    // A packed G3D container: the wrapper names the compression, and the payload header is checked inside
    // it against the family magic the caller asks for. A compressed first group hides that header, so the
    // file keeps the plain wrapper verdict and the family run is what proves its payload.
    static string NnsOrPacked(byte[] head, long length, string magic)
    {
        string plain = Nns(head, length);
        if (plain == Ok) return Ok;
        string packed = PackedNns(head, length, magic);
        if (packed.StartsWith(DecodedPrefix, StringComparison.Ordinal)) return packed;
        // A packed refusal only replaces the plain verdict when the first byte names a compression,
        // so a short or plain file keeps the message its own header gives.
        bool compressed = head != null && head.Length >= 1 && (head[0] == 0x10 || head[0] == 0x11);
        if (compressed && packed.StartsWith(RefusedPrefix, StringComparison.Ordinal)) return packed;
        return plain;
    }

    static string PackedNns(byte[] head, long length, string magic)
    {
        if (head == null || head.Length < 0x18) return RefusedPrefix + "shorter than a packed header (24 bytes).";
        if (head[0] != 0x10 && head[0] != 0x11)
            return RefusedPrefix + "neither BTX0 nor an LZ10/LZ11 container: first byte 0x" + head[0].ToString("X2", CultureInfo.InvariantCulture) + ".";
        long decoded = (long)(head[1] | head[2] << 8 | head[3] << 16);
        if (decoded <= length) return RefusedPrefix + "declared decoded size " + decoded + " does not exceed the packed length " + length + ".";
        // The stream opens with two all-literal groups (a 0x00 flag byte, then 8 literal bytes), so the
        // first 16 payload bytes sit in the head at 5..12 and 14..21: BTX0 at 5..8, the byte-order mark
        // at 9..10, the version at 11..12, the size word at 14..17, the header size at 18..19 and the
        // section count at 20..21. A compressed flag byte means the header is not readable here, so
        // the file keeps the plain wrapper verdict.
        if (head[4] != 0x00 || head[13] != 0x00)
            return WrappedPrefix + "LZ" + (head[0] == 0x10 ? "10" : "11") + " wrapper, " + decoded + " bytes decoded from " + length + " on disk.";
        for (int i = 0; i < 4; i++)
            if (head[5 + i] != (byte)magic[i]) return RefusedPrefix + "the payload at 5 is not " + magic + ".";
        long inner = U32(head, 14);
        if (inner != decoded) return RefusedPrefix + "the " + magic + " inside declares " + inner + " bytes, the wrapper " + decoded + ".";
        int headerSize = U16(head, 18);
        int sections = U16(head, 20);
        if (headerSize < 0x10) return RefusedPrefix + "the " + magic + " header size " + headerSize + " is below 16.";
        if (sections <= 0 || sections > 8) return RefusedPrefix + "the " + magic + " section count " + sections + " is outside 1..8.";
        return DecodedPrefix + "LZ" + (head[0] == 0x10 ? "10" : "11") + " wrapper, " + decoded + " bytes of " + magic + " from " + length + " on disk; its own size word at 14 repeats the wrapper size.";
    }

    // A package: NARC stores its own size at 0x08 and its file count at 0x0E. GPC1/GPC2 carry a count
    // and a table. An LZ10-wrapped container is accepted as a wrapper and says so.
    static string Package(byte[] head, long length)
    {
        if (Magic(head, "NARC"))
        {
            long size = U32(head, 0x08);
            int count = U16(head, 0x0E);
            if (size != length) return RefusedPrefix + "declared size " + size + " differs from the file length " + length + ".";
            if (count < 0) return RefusedPrefix + "the member count is not readable.";
            return Ok;
        }
        if (Magic(head, "GPC1") || Magic(head, "GPC2"))
        {
            if (length < 0x20) return RefusedPrefix + "shorter than a GPC header (32 bytes).";
            return Ok;
        }
        if (head != null && head.Length > 0 && head[0] == 0x10)
            return Ok; // LZ10 wrapper: the archive reader decompresses the payload.
        return RefusedPrefix + "no NARC or GPC1/GPC2 magic.";
    }

    // Nitro cell and cell animation: the four-character tags are stored reversed, every numeric field
    // is little-endian, the size word equals the file length, the header is 16 bytes and three blocks
    // tile the file. The rule the research pass proved on 246 of 246 files.
    static string NitroCell(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return RefusedPrefix + "shorter than the 16-byte header.";
        bool cell = Magic(head, "RECN"), animation = Magic(head, "RNAN");
        if (!cell && !animation) return RefusedPrefix + "no RECN or RNAN tag.";
        long size = U32(head, 0x08);
        int headerSize = U16(head, 0x0C);
        int blocks = U16(head, 0x0E);
        if (size != length) return RefusedPrefix + "declared size " + size + " differs from the file length " + length + ".";
        if (headerSize != 0x10) return RefusedPrefix + "declared header size " + headerSize + " is not 16.";
        if (blocks != 3) return RefusedPrefix + "declared block count " + blocks + " is not 3.";
        return Ok;
    }

    // A minimap tile grid: an 8-byte header, the tile count at +4, a 32-byte palette and 32 bytes per
    // tile from offset 40, then 2-byte screen entries. The layout validated on 268 of 268 files. Only
    // the declared length relation is checked; no tile is decoded here.
    static string Minimap(byte[] head, long length)
    {
        if (head == null || head.Length < 8) return RefusedPrefix + "shorter than the 8-byte header.";
        long tiles = U32(head, 0x04);
        if (tiles < 1 || tiles > 1024) return RefusedPrefix + "tile count " + tiles + " is outside 1..1024.";
        long afterTiles = 40 + tiles * 32;
        if (afterTiles > length) return RefusedPrefix + "the declared tiles need " + afterTiles + " bytes of " + length + ".";
        if ((length - afterTiles) % 2 != 0) return RefusedPrefix + "the screen entries are not a whole number of 2-byte pairs.";
        return Ok;
    }

    // An LZ10 stream: the type byte, the 24-bit decoded size and a decoded size that can hold the
    // payload header the reader expects. The stream itself is not walked here.
    static string Lz10(byte[] head, long length, int minimumDecoded)
    {
        if (head == null || head.Length < 4) return RefusedPrefix + "shorter than the 4-byte LZ10 header.";
        if (head[0] != 0x10) return RefusedPrefix + "type byte " + head[0].ToString("X2", CultureInfo.InvariantCulture) + " is not LZ10.";
        long decoded = (long)(head[1] << 16 | head[2] << 8 | head[3]);
        if (decoded < minimumDecoded) return RefusedPrefix + "declared decoded size " + decoded + " is below the " + minimumDecoded + "-byte payload header.";
        return Ok;
    }

    // A Mobiclip container: magic, a frame count, a picture size and a keyframe table inside the file.
    static string Movie(byte[] head, long length)
    {
        if (!Magic(head, "MODS")) return RefusedPrefix + "no MODS magic.";
        long frames = U32(head, 0x08);
        long width = U32(head, 0x0C);
        long height = U32(head, 0x10);
        long table = U32(head, 0x28);
        if (frames <= 0) return RefusedPrefix + "the frame count is zero.";
        if (width <= 0 || height <= 0) return RefusedPrefix + "the picture size is zero.";
        if (table <= 0 || table >= length) return RefusedPrefix + "the keyframe table starts at " + table + ", outside the file.";
        return Ok;
    }

    public static string Check(string family, string relativePath, byte[] head, long length)
    {
        switch (family)
        {
            case "texture":
                return NnsOrPacked(head, length, "BTX0");
            case "model":
                return NnsOrPacked(head, length, "BMD0");
            case "animation":
                return Nns(head, length);
            case "package":
                return Package(head, length);
            case "cell":
            case "cell-animation":
                return NitroCell(head, length);
            case "minimap":
                if (Magic(head, "NARC")) return Package(head, length);
                return Minimap(head, length);
            case "collision":
                return Lz10(head, length, 60);
            case "script":
                if (Magic(head, "NARC")) return Package(head, length);
                return Lz10(head, length, 16);
            case "event-script":
                return Magic(head, "SB2") ? Ok : RefusedPrefix + "no SB2 00 header.";
            case "screen-layer":
                return Magic(head, "LI5") ? Ok : RefusedPrefix + "no LI5 00 header.";
            case "sound-defines":
                return Magic(head, "#def") ? Ok : RefusedPrefix + "no #def header.";
            case "audio":
                return Magic(head, "SDAT") ? Ok : RefusedPrefix + "no SDAT magic.";
            case "movie":
                return Movie(head, length);
            default:
                return Unchecked;
        }
    }
}

// What the recorded runs proved for one family. The counts are the runs' own numbers, not estimates.
// -1 means the run proved the path but recorded no file count, which the report prints as such.
// One file the family run refuses, with the cause it reports. Kept as an exact identity, never as a
// count, so a refusal can only describe the file it names.
public sealed class DqixNamedRefusal
{
    public string Identity;   // workspace-relative path, as the report writes it
    public string Cause;      // the reader's own message, without the refusal prefix
    public DqixNamedRefusal(string identity, string cause) { Identity = identity ?? ""; Cause = cause ?? ""; }
}
public sealed class DqixFamilyProof
{
    public string Family = "unknown";
    public int FilesProved;      // files the run structurally read
    public int PreviewProved;    // files the run showed as content
    public int ExportProved;     // files the run wrote in a standard format
    public string StructureNote = "";
    public string PreviewNote = "";
    public string ExportNote = "";
    public string Evidence = "";
    public string Missing = "";  // the named parts of the format that are not decoded
    public string Reader = "";    // the class that reads this family, or "" when none exists
    // A refusal the family run names file by file, with its cause. Such a file counts towards the
    // family coverage and is never previewable or exportable, so the refused column stays visible.
    public readonly List<DqixNamedRefusal> Refusals = new List<DqixNamedRefusal>();

    public DqixNamedRefusal RefusalFor(string identity)
    {
        if (String.IsNullOrEmpty(identity)) return null;
        string path = identity.Replace((char)92, (char)47);
        foreach (DqixNamedRefusal refusal in Refusals)
            if (refusal != null && path.EndsWith(refusal.Identity, StringComparison.OrdinalIgnoreCase)) return refusal;
        return null;
    }

    // The number of files a claim covers: the proved files plus the refusals the run names. A proof
    // that records no file count covers nothing.
    public int Covered { get { return FilesProved < 0 ? -1 : FilesProved + Refusals.Count; } }

    // A family is covered when every file is either proved or named-refused.
    public bool Covers(int familyTotal)
    {
        if (FilesProved < 0 || familyTotal <= 0) return false;
        return FilesProved >= familyTotal || (Refusals.Count > 0 && FilesProved + Refusals.Count >= familyTotal);
    }

    public DqixFamilyProof(string family, int filesProved, int previewProved, int exportProved, string structureNote, string previewNote, string exportNote, string evidence, string missing)
    {
        Family = family; FilesProved = filesProved; PreviewProved = previewProved; ExportProved = exportProved;
        StructureNote = structureNote; PreviewNote = previewNote; ExportNote = exportNote;
        Evidence = evidence; Missing = missing;
    }

    public string DescribeProof(int familyTotal)
    {
        StringBuilder text = new StringBuilder();
        text.Append(FilesProved < 0 ? "structure proved, file count not recorded" : FilesProved >= familyTotal ? "structure proved on all " + familyTotal + " file(s)" : "structure proved on " + FilesProved + " of " + familyTotal + " file(s)");
        text.Append("; ");
        text.Append(PreviewProved == 0 ? "no preview proved" : PreviewProved < 0 ? "preview proved, file count not recorded" : "preview proved on " + PreviewProved + " of " + familyTotal);
        text.Append("; ");
        text.Append(ExportProved == 0 ? "no standard-format export proved" : ExportProved < 0 ? "standard-format export proved, file count not recorded" : "standard-format export proved on " + ExportProved + " of " + familyTotal);
        if (Refusals.Count > 0) text.Append(", ").Append(Refusals.Count).Append(" named-refused");
        return text.ToString();
    }
}

// The evidence table: one row per family, with the run behind each claim. Nothing here is a guess. A
// family with no row is reported as raw-only, and a family whose proof count is smaller than its file
// count reports the difference in its own column instead of hiding it inside "fully supported".
public sealed class DqixCapabilityLedger
{
    private readonly Dictionary<string, DqixFamilyProof> proofs = new Dictionary<string, DqixFamilyProof>(StringComparer.OrdinalIgnoreCase);

    // The reader each family goes through, in this tree. A family with no entry has no reader, and its
    // files are raw-only: no class is named that does not exist.
    static readonly Dictionary<string, string> ReaderByFamily = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "texture", "DqixNsbtx" },
        { "texture-member", "DqixTextureCatalog" },
        { "sprite", "DqixSpritePreview" },
        { "model", "DqixModelResources" },
        { "animation", "DqixAnimationFormats" },
        { "text", "DqixTextTable" },
        { "font", "DqixFontLibrary" },
        { "map", "DqixMapGeometryExport" },
        { "movie", "DqixMovieTools" },
        { "package", "DqixAssetContainers.ReadNarc" },
        { "audio", "DqixAudioInventory" },
        { "cell", "DqixNitroResource" },
        { "cell-animation", "DqixNitroResource" }
    };

    public DqixCapabilityLedger Add(DqixFamilyProof proof)
    {
        if (proof != null)
        {
            string reader;
            if (ReaderByFamily.TryGetValue(proof.Family, out reader)) proof.Reader = reader;
            proofs[proof.Family] = proof;
        }
        return this;
    }

    public DqixFamilyProof For(string family)
    {
        DqixFamilyProof proof;
        return proofs.TryGetValue(family ?? "unknown", out proof) ? proof : null;
    }

    public List<DqixFamilyProof> All()
    {
        List<DqixFamilyProof> list = new List<DqixFamilyProof>(proofs.Values);
        list.Sort(delegate (DqixFamilyProof left, DqixFamilyProof right) { return StringComparer.Ordinal.Compare(left.Family, right.Family); });
        return list;
    }

    public List<string> Families()
    {
        List<string> list = new List<string>();
        foreach (DqixFamilyProof proof in All()) list.Add(proof.Family);
        return list;
    }

    // The verified classifications of the research branch (commit f665036) with the counts its own
    // pass recorded, plus the earlier release receipts for the families that were already read.
    public static DqixCapabilityLedger CreateDefault()
    {
        DqixCapabilityLedger ledger = new DqixCapabilityLedger();
        // The full-family run of 2026-12-11: every .nsbtx file of the prepared workspace, read by the
        // NSBTX container, decoded with its own palettes, and written as one PNG per texture. 734 of
        // them are LZ10 containers: the first byte names the compression and the payload is the same BTX0.
        ledger.Add(new DqixFamilyProof("texture", 2226, 2226, 2226,
            "2,226 of 2,226 .nsbtx files read; 46,146 textures decoded; 0 refusals.",
            "Every texture decoded with the palette its own container lists.",
            "PNG, one file per texture, 46,146 files. The container bytes export as the original .nsbtx.",
            "docs/workbench/per-resource-capability.md (texture run, 2026-12-11), DqixNsbtx.Read, DqixLzDecompressor", "734 files are LZ10 containers; the payload is the same BTX0 and it is decompressed, not approximated."));
        ledger.Add(new DqixFamilyProof("texture-member", -1, -1, -1,
            "Every member the tool decoded was written under TEXTURE_2D and read by the library stage.",
            "The 2D tile view renders the member.",
            "PNG through the texture library stage.",
            "docs/workbench/catalog-notes.md, DqixTextureCatalog", "cell composition (NCER/NANR) is not applied, so a member is shown alone."));
        // 2026-12-11 read all 1,526 .spr files and wrote 4,592 frame PNGs. The 2026-12-14 run
        // previewed 1,441 and refused 37 wide version-4 sprites; 48 were not previewed in that run.
        ledger.Add(new DqixFamilyProof("sprite", 1526, 1441, 1441,
            "1,526 of 1,526 .spr files read on 2026-12-11; 4,592 frames rendered. 2026-12-14 run: 1,441 previewed, 37 wide version-4 refused; 48 not previewed in that run.",
            "1,441 previewed on 2026-12-14; 37 wide version-4 sprites refused; no preview claim on the other 48 in that run.",
            "PNG, one file per frame, 4,592 files on 2026-12-11; the 2026-12-14 preview run wrote no export.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, docs/workbench/per-resource-capability.md (sprite runs 2026-12-11 and 2026-12-14), DqixSpritePreview, DqixSpriteLayoutApproval",
            "37 wide version-4 sprites refused on 2026-12-14; the approval is limited to 60 file hashes; no current all-row preview run."));
        // The full-family run of 2026-12-11: every .nsbmd of the population through DqixGltfExport, with
        // the workspace model options set. 4,321 packed models are unpacked first, from the first byte.
        DqixFamilyProof modelProof = new DqixFamilyProof("model", 13108, 13108, 13108,
            "13,108 of 13,114 models read and exported as glTF 2.0; 9,679 with a texture image (7,936 from the model, sibling and name rules, 2,823 more from the area load record), 12,948 with a mesh and 160 as a node tree only; the 3,429 without an image declare no material.",
            "Every mesh-bearing model carries a skin, a joint list and JOINTS_0 on every primitive; a shape-less model says it holds no mesh.",
            "glTF 2.0 plus its binary buffer, and one PNG per bound image; 13,108 folders written.",
            "docs/workbench/per-resource-capability.md (model run, 2026-12-11), docs/specs/model-texture-binding.md, DqixGltfExport", "the scaled-bone skins that refused 8,738 files now bind; the 6 named-refused files cannot reach a preview or export claim.");
        // The six files the model run refuses, named by path and cause. They count towards the family
        // coverage, never towards its preview or export claim, and the family line prints the causes.
        foreach (string[] refusal in new string[][] {
            new string[] { "a002149/files/s203s.nsbmd", "pairing dictionary at 280 declares 0 entries" },
            new string[] { "a002151/files/s204s.nsbmd", "pairing dictionary at 280 declares 0 entries" },
            new string[] { "a005656/files/F26M9900.nsbmd", "pairing dictionary at 244 declares 0 entries" },
            new string[] { "a030328/decoded.nsbmd", "pairing dictionary at 244 declares 0 entries" },
            new string[] { "a005708/files/F54M9999.nsbmd", "pairing dictionary at 300 declares 0 entries" },
            new string[] { "a030773/decoded.nsbmd", "pairing dictionary at 300 declares 0 entries" } })
            modelProof.Refusals.Add(new DqixNamedRefusal(refusal[0], refusal[1]));
        ledger.Add(modelProof);
        ledger.Add(new DqixFamilyProof("animation", 5148, 4822, 3,
            "5,148 of 5,148 BCA0 clips inside packages parsed, 0 failures.",
            "4,822 clips posed onto a paired model.",
            "JSON clip for BCA0/BMA0/BTA0/BTP0, proved on 3 real files.",
            "docs/workbench/feature-status.md (skeletal animation run), DqixNsbca", "frames between samples hold the previous sample; shape vertices follow SBC skinning."));
        ledger.Add(new DqixFamilyProof("text", 23214, 0, 0,
            "23,214 of 24,009 text files decoded; 795 refused.",
            "No family-wide preview run. Gameplay grid shows 6,451 typed rows from loose tables with 0 refused; package text members are absent from the grid.",
            "No family-wide export run recorded.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, docs/workbench/viewer-coverage-matrix-2026-12-16.csv, DqixTextTable, -GameplayProbe",
            "795 refused; no family preview run; Gameplay grid excludes package text members; per-row inventory join missing."));
        ledger.Add(new DqixFamilyProof("package", 4480, 4480, 27,
            "4,480 packages opened once each, 74,511 members listed.",
            "The member list and the per-member hex view.",
            "One member byte for byte, proved on 27 real packages and 2,311 members.",
            "docs/workbench/catalog-notes.md (member index), Test-DqixPackageMemberExtract.ps1", "a package that fails to open is reported as refused and its members stay absent."));
        ledger.Add(new DqixFamilyProof("map", 3, 3, 3,
            "Three real map ids read (.ambl + .amdj).",
            "Scene placement and day phase on those three.",
            "OBJ model, OBJ collision and a JSON report on those three.",
            "docs/workbench/whole-rom-coverage.md (-FamilyProbe map, 2026-12-10), DqixMapGeometryExport", "the BMBL block is an area script, not geometry; the collision surface is the area .col2, which is not exported."));
        ledger.Add(new DqixFamilyProof("font", 3, 3, 3,
            "The sealed three-bank package bound with its reviewed pin.",
            "Glyph sheet of the three banks.",
            "One PNG per glyph, proved on s7, me and f8.",
            "docs/workbench/whole-rom-coverage.md (-FamilyProbe font, 2026-12-10), DqixFontLibrary", "this prepared build's font pin drifted after its checkpoint, so font export is refused until the stage re-runs."));
        ledger.Add(new DqixFamilyProof("movie", 6, 6, 3,
            "All six .mods containers read: header, frame table and keyframes.",
            "The built-in player, on the frames the decoder returns.",
            "MP4 proved on 3 of 6 files at 256x192 through the pinned FFmpeg.",
            "docs/workbench/whole-rom-coverage.md (-FamilyProbe movie, 2026-12-10), DqixMovieTools", "the Mobiclip bitstream is decoded by the bundled converter, not by this code."));
        ledger.Add(new DqixFamilyProof("audio", 3, 3, 1,
            "All three SDAT archives read: INFO, FAT, SWAR, STRM.",
            "2,101 samples and 3 streams decoded, 3,489.6 s of audio.",
            "WAV sequence and WAV sample proved on bgm.sdat; MIDI for a sequence.",
            "docs/workbench/feature-status.md (native audio run), DqixAudioInventory", "SSAR sequence archives are not decoded; 17 of 8,809 notes name no resolvable instrument."));
        ledger.Add(new DqixFamilyProof("cell", 138, 3, 3,
            "138 of 138 .ncer files decode their cell table and 6-byte object records: 2,493 cells; 5 obj_quest files hold an empty cell 0 (object count 0), which draws nothing and is not a skip.",
            "Cell view hosted in the Sprites panel (DqixNitroCellView). Fresh -FamilyProbe cell -Limit 3 proved 3 banks with 18 frame PNGs SHA-256; 1 bank refused (0 NANR).",
            "The same probe wrote one PNG per frame, a strip and a JSON record for 3 banks; no panel export.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, docs/workbench/per-resource-capability.md (Cell animation), -FamilyProbe cell 2026-12-16, Test-DqixNitroCell.ps1",
            "Only 3 of 138 banks are frame-proven; multi-cell sequences are named and not drawn; a package with one NCER, one NCGR, one NCLR and 0 NANR draws a static cell 0 without timing (29 such packages attempted headlessly: 19 draw a cell 0 picture, 5 report an empty cell 0, 5 refuse because cell 0 holds affine objects the raster does not draw); 5 packages with two complete sets remain a named single-pairing refusal."));
        ledger.Add(new DqixFamilyProof("cell-animation", 108, 3, 3,
            "108 of 108 .nanr files decode: 122 sequences, 643 frames, no zero duration and no frame naming a cell its bank lacks.",
            "Cell view hosted in the Sprites panel (DqixNitroCellView). Fresh -FamilyProbe cell -Limit 3 proved 3 banks x 6 frames with PNG SHA-256.",
            "The same probe wrote 18 frame PNGs, strips and 3 .cell-animation.json records.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, docs/workbench/per-resource-capability.md (Cell animation, 2026-12-11), -FamilyProbe cell 2026-12-16, Test-DqixNitroCell.ps1",
            "Only 3 banks are frame-proven; frame durations are the file's own 60 Hz ticks, not a measured rate."));
        ledger.Add(new DqixFamilyProof("minimap", 268, 268, 0,
            "268 of 268 .obg files validate to the DqixObg layout with no slack; fresh 2026-12-16 probe read and RenderMap on 268 of 268, 0 failed.",
            "Fresh probe rendered 268 of 268 OBG sources; 261 distinct PNG SHA-256; Maps section selfcheck PASS.",
            "Derived preview only; no native export target; the probe wrote PNGs for its own hash check.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, research/unidentified/08-minimap.md, DqixObg.Read+RenderMap",
            "The .MBK/.MAP coding is not found, so those three files stay raw-only; preview is derived, not a native export target."));
        ledger.Add(new DqixFamilyProof("minimap-manifest", 0, 0, 0,
            "No structural check.",
            "No preview.",
            "No export.",
            "research/unidentified/08-minimap.md", "refuted as a raster; the coded manifest's names are split by control bytes."));
        ledger.Add(new DqixFamilyProof("collision", 1178, 1, 0,
            "1,178 of 1,178 .col2 files validated; 109,122 triangles and 158,412 cells (Test-DqixCollision PASS 48, 2026-12-16).",
            "DqixCollisionView rendered C01A0000 to a 12,838 B view PNG and a 13,103 B hover PNG; hosted as the collision layer in the Maps 3D area view.",
            "No per-file collision export recorded; the 3D area geometry export can include the area .col2 OBJ.",
            "docs/workbench/viewer-coverage-audit-2026-12-16.md, Test-DqixCollision.ps1 PASS 48 (2026-12-16), DqixCollision, DqixCollisionView",
            "Only C01A0000 has a rendered view PNG; no per-file preview on all 1,178; sections 2-4 and the 4-byte tail of each record are not decoded; 651 degenerate triangles carry a zero normal."));
        ledger.Add(new DqixFamilyProof("script", 0, 0, 0,
            "Only the LZ10 wrapper is validated here.", "No preview.", "No export.",
            "research/unidentified/02-script-container.md", "the opcode table is documented but has not been run over the payloads."));
        ledger.Add(new DqixFamilyProof("event-script", 0, 0, 0,
            "Only the SB2 header is checked.", "No preview.", "No export.",
            "research/unidentified/04-event-scene.md", "the block layout fails the offset-table test on 0 of 736 files."));
        ledger.Add(new DqixFamilyProof("battle-action", 0, 0, 0,
            "No structural check.", "No preview.", "No export.",
            "research/unidentified/03-battle-action.md", "the record layer is not decoded; the script framing fails on 0 of 930 files."));
        ledger.Add(new DqixFamilyProof("data-table", 0, 0, 0,
            "No structural check.", "No preview.", "No export.",
            "research/unidentified/09-data-tables.md", "no single record layout: the itemdt 0x3c/0x20 shape fits 3 of 303 files."));
        ledger.Add(new DqixFamilyProof("effect-table", 0, 0, 0,
            "No structural check.", "No preview.", "No export.",
            "research/unidentified/10-screen-layer-and-effect.md", "unexplained: 0x24 is a table size, and the nine sections are not read."));
        ledger.Add(new DqixFamilyProof("screen-layer", 0, 0, 0,
            "Only the LI5 header is checked.", "No preview.", "No export.",
            "research/unidentified/10-screen-layer-and-effect.md", "the body is not decoded."));
        ledger.Add(new DqixFamilyProof("sound-defines", 0, 0, 0,
            "Only the #def header is checked.", "No preview.", "No export.",
            "research/unidentified/13-small-containers.md", "plain text, readable, with no dedicated view."));
        ledger.Add(new DqixFamilyProof("sequence", 0, 0, 0,
            "No structural check.", "No preview.", "No export.",
            "docs/workbench/feature-status.md", "SSEQ and SSAR are counted and listed only."));
        return ledger;
    }
}

// The per-resource report. Every count here is a count of files, and every total reconciles: the five
// exclusive buckets add up to the population, and each cumulative capability is a subset of the one
// before it. Unreconciled() returns the broken invariants, so a caller can refuse to publish a report
// that does not add up instead of trusting it.
public sealed class DqixCapabilityReport
{
    public List<DqixResourceCapability> Rows = new List<DqixResourceCapability>();
    // Files the population rule leaves out, tallied by why they were left out. These are never mixed
    // into the resource counts.
    public Dictionary<string, int> Excluded = new Dictionary<string, int>(StringComparer.Ordinal);
    public List<string> ExcludedFiles = new List<string>();

    public void Add(DqixResourceCapability row)
    {
        if (row != null) Rows.Add(row);
    }

    public void Exclude(string relativePath, string kind)
    {
        string key = String.IsNullOrEmpty(kind) ? "other" : kind;
        if (Excluded.ContainsKey(key)) Excluded[key]++; else Excluded[key] = 1;
        if (ExcludedFiles.Count < 5000 && !String.IsNullOrEmpty(relativePath)) ExcludedFiles.Add(key + "\t" + relativePath.Replace((char)92, '/'));
    }

    public int Total { get { return Rows.Count; } }

    public int Count(string capability)
    {
        int count = 0;
        foreach (DqixResourceCapability row in Rows) if (row.Has(capability)) count++;
        return count;
    }

    public Dictionary<string, int> Counts()
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string capability in DqixCapabilityName.All) counts[capability] = Count(capability);
        return counts;
    }

    // The files that back one claim, up to a limit; limit 0 takes all of them.
    public List<string> Files(string capability, int limit)
    {
        List<string> found = new List<string>();
        foreach (DqixResourceCapability row in Rows)
        {
            if (!row.Has(capability)) continue;
            found.Add(row.Identity);
            if (limit > 0 && found.Count >= limit) break;
        }
        return found;
    }

    public Dictionary<string, int> Families()
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (DqixResourceCapability row in Rows)
        {
            string family = row.Family ?? "unknown";
            if (counts.ContainsKey(family)) counts[family]++; else counts[family] = 1;
        }
        return counts;
    }

    // One line per family: files, then each capability and bucket counted inside that family. The
    // proof size for the family is printed beside it, so a family proved on three samples reads as
    // three, not as the family count.
    public List<string> FamilySummary(DqixCapabilityLedger ledger)
    {
        Dictionary<string, int[]> table = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (DqixResourceCapability row in Rows)
        {
            string family = row.Family ?? "unknown";
            int[] counts;
            if (!table.TryGetValue(family, out counts)) { counts = new int[DqixCapabilityName.All.Length]; table[family] = counts; }
            for (int i = 0; i < DqixCapabilityName.All.Length; i++) if (row.Has(DqixCapabilityName.All[i])) counts[i]++;
        }
        List<string> lines = new List<string>();
        List<string> families = new List<string>(table.Keys);
        families.Sort(StringComparer.Ordinal);
        foreach (string family in families)
        {
            int[] counts = table[family];
            StringBuilder line = new StringBuilder();
            line.Append(family);
            for (int i = 0; i < counts.Length; i++) line.Append(' ').Append(DqixCapabilityName.All[i]).Append('=').Append(counts[i]);
            DqixFamilyProof proof = ledger == null ? null : ledger.For(family);
            int withReader = 0, preview = 0, standardExport = 0, rawOnly = 0;
            foreach (DqixResourceCapability row in Rows)
            {
                if ((row.Family ?? "unknown") != family) continue;
                if (row.HasReader) withReader++;
                if (row.MeaningfullyPreviewable) preview++;
                if (row.StandardFormatExportable) standardExport++;
                if (row.Resolution == DqixCapabilityName.RawOnly) rawOnly++;
            }
            line.Append(" | reader=").Append(withReader).Append(" preview=").Append(preview)
                .Append(" standard-export=").Append(standardExport).Append(" raw-only=").Append(rawOnly);
            // The four questions the owner asks of a family. Original export means the resource bytes as
            // they are stored, which the extract action writes for every discovered file.
            line.Append(" | complete: discoverable=").Append(counts[0] > 0 ? "yes" : "no")
                .Append(" interpretable=").Append(withReader > 0 ? "yes" : "no")
                .Append(" previewable=").Append(preview > 0 ? "yes" : "no")
                .Append(" original-export=yes")
                .Append(" standard-export=").Append(standardExport > 0 ? "yes" : "no");
            line.Append(" | proof: ").Append(proof == null ? "none recorded" : proof.DescribeProof(counts[0]));
            // The refused column, with one cause count per named refusal, so a family line never
            // reports coverage without saying which files it refuses and why.
            if (proof != null && proof.Refusals.Count > 0)
            {
                Dictionary<string, int> causes = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (DqixNamedRefusal refusal in proof.Refusals)
                {
                    string cause = refusal.Cause == null || refusal.Cause.Length == 0 ? "(no cause recorded)" : refusal.Cause;
                    if (causes.ContainsKey(cause)) causes[cause]++; else causes[cause] = 1;
                }
                List<string> keys = new List<string>(causes.Keys);
                keys.Sort(StringComparer.Ordinal);
                StringBuilder refusedLine = new StringBuilder(" | named-refused=" + proof.Refusals.Count + ": ");
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) refusedLine.Append("; ");
                    refusedLine.Append(causes[keys[i]]).Append(" x ").Append(keys[i]);
                }
                line.Append(refusedLine.ToString());
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    public List<string> Unreconciled()
    {
        List<string> problems = new List<string>();
        int total = Total;
        int identified = 0, decoded = 0, previewable = 0, exportable = 0;
        int buckets = 0;
        foreach (DqixResourceCapability row in Rows)
        {
            if (!row.Discovered) problems.Add("a row has no identity");
            if (row.Identified) identified++;
            if (row.StructurallyDecoded) decoded++;
            if (row.MeaningfullyPreviewable) previewable++;
            if (row.StandardFormatExportable) exportable++;
            int hit = 0;
            foreach (string bucket in DqixCapabilityName.Exclusive) if (row.Has(bucket)) hit++;
            if (hit != 1)
            {
                if (problems.Count < 20) problems.Add(row.Identity + " sits in " + hit + " exclusive bucket(s)");
            }
            if (row.StandardFormatExportable && !row.MeaningfullyPreviewable && problems.Count < 20) problems.Add(row.Identity + " is exportable without a preview claim");
            if (row.MeaningfullyPreviewable && !row.StructurallyDecoded && problems.Count < 20) problems.Add(row.Identity + " is previewable without a structure claim");
            if (row.StructurallyDecoded && !row.Identified && problems.Count < 20) problems.Add(row.Identity + " is decoded without an identified family");
            if (row.Refused && row.StandardFormatExportable && problems.Count < 20) problems.Add(row.Identity + " is refused and exportable");
        }
        foreach (string bucket in DqixCapabilityName.Exclusive) buckets += Count(bucket);
        if (buckets != total) problems.Add("the exclusive buckets hold " + buckets + " file(s) against a population of " + total);
        if (identified > total || decoded > identified || previewable > decoded || exportable > previewable)
            problems.Add("a cumulative capability holds more files than the capability it depends on");
        if (Count(DqixCapabilityName.Discovered) != total) problems.Add("not every file is counted as discovered");
        return problems;
    }

    // One line for a status bar or a console: every count, then the reconciliation.
    public string Describe()
    {
        StringBuilder text = new StringBuilder();
        text.Append(Total).Append(" resource(s)");
        foreach (string capability in DqixCapabilityName.All) text.Append(", ").Append(capability).Append(' ').Append(Count(capability));
        List<string> problems = Unreconciled();
        text.Append(problems.Count == 0 ? "; counts reconcile" : "; counts do NOT reconcile: " + String.Join("; ", problems.ToArray()));
        return text.ToString();
    }

    static string Cell(string value)
    {
        string cell = value ?? String.Empty;
        if (cell.IndexOfAny(new char[] { ',', '"', '\r', '\n', '\t' }) >= 0) return "\"" + cell.Replace("\"", "\"\"") + "\"";
        return cell;
    }

    static string Line(params string[] cells)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < cells.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(Cell(cells[i]));
        }
        return text.ToString();
    }

    // The machine-readable form: one line per capability with its count and defnition, one line per
    // capability with backing files, one line per exclusive bucket, one line per family, then one line
    // per resource so the CSV is also the per-resource record.
    public string ToCsv(int backingLimit)
    {
        StringBuilder text = new StringBuilder();
        text.Append("Kind,Capability,Family,Identity,Count,Detail,Evidence\r\n");
        foreach (string capability in DqixCapabilityName.All)
            text.Append(Line("capability", capability, "", "", Count(capability).ToString(CultureInfo.InvariantCulture), DqixCapabilityName.Definition(capability), "")).Append("\r\n");
        foreach (string capability in DqixCapabilityName.All)
        {
            List<string> files = Files(capability, backingLimit);
            foreach (string identity in files)
                text.Append(Line("backing", capability, "", identity, "1", "Names a file that carries this capability.", "")).Append("\r\n");
        }
        foreach (KeyValuePair<string, int> pair in Excluded)
            text.Append(Line("excluded", pair.Key, "", "", pair.Value.ToString(CultureInfo.InvariantCulture), "Left out of the resource population.", "")).Append("\r\n");
        foreach (DqixResourceCapability row in Rows)
        {
            text.Append(Line("resource", row.Resolution, row.Family, row.Identity, row.Bytes.ToString(CultureInfo.InvariantCulture), row.Reason, row.Evidence)).Append("\r\n");
            // An unidentified file goes to the research owner with what is known: four bytes, the exact
            // length and the whole path.
            if (row.Resolution == DqixCapabilityName.Unidentified)
                text.Append(Line("unidentified", "unidentified", row.Family, row.Identity, row.Bytes.ToString(CultureInfo.InvariantCulture),
                    "signature " + row.Signature + ", " + row.Bytes + " byte(s), extension " + (row.Extension.Length == 0 ? "(none)" : row.Extension), row.Ancestry)).Append("\r\n");
        }
        return text.ToString();
    }
}

// The classifier: one file in, one record out. It reads the file's head once, names the family from the
// bytes first and the name second, checks the container, and then applies the family's recorded proof.
// The proof grants a family-wide claim only where the run it comes from covers every file of that
// family; otherwise the file is reported as partially supported and the count says so.
public sealed class DqixCapabilityProbe
{
    private readonly DqixCapabilityLedger ledger;
    public DqixCapabilityProbe(DqixCapabilityLedger ledger) { this.ledger = ledger ?? DqixCapabilityLedger.CreateDefault(); }

    public DqixCapabilityLedger Ledger { get { return ledger; } }

    public DqixResourceCapability Inspect(string relativePath, string fullPath, long length)
    {
        DqixResourceCapability row = new DqixResourceCapability();
        row.Identity = (relativePath ?? String.Empty).Replace((char)92, '/');
        row.Ancestry = DqixResourceIdentity.Ancestry(relativePath).Replace((char)92, '/');
        row.Bytes = length;
        row.Extension = Path.GetExtension((relativePath ?? String.Empty).ToLowerInvariant());
        byte[] head = DqixStructureCheck.ReadHead(fullPath);
        row.Signature = DqixStructureCheck.Signature(head);
        row.Family = DqixResourceCatalog.FamilyOf(relativePath, head, length);
        // The Nitro cell and dialogue table readers are the authority on their families, so the probe
        // asks them instead of repeating their rules. Every other family keeps the head-level check.
        if (row.Family == "cell" || row.Family == "cell-animation") row.StructureCheck = NitroReader(fullPath, row);
        else if (row.Family == "text") row.StructureCheck = TextReader(fullPath, row);
        else row.StructureCheck = DqixStructureCheck.Check(row.Family, relativePath, head, length);
        row.Identified = row.Family != "unknown";
        return row;
    }

    static string NitroReader(string fullPath, DqixResourceCapability row)
    {
        try
        {
            if (String.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return DqixStructureCheck.RefusedPrefix + "the file is not there.";
            DqixNitroResource resource = DqixNitroResource.Read(File.ReadAllBytes(fullPath), fullPath);
            row.ReaderNote = resource.Summary();
            return DqixStructureCheck.Ok;
        }
        catch (InvalidDataException error) { return DqixStructureCheck.RefusedPrefix + error.Message; }
        catch (IOException error) { return DqixStructureCheck.RefusedPrefix + "read failed: " + error.Message; }
        catch (UnauthorizedAccessException error) { return DqixStructureCheck.RefusedPrefix + "read failed: " + error.Message; }
        // A reader that throws anything else is a refusal for this file, never a dead run.
        catch (Exception error) { return DqixStructureCheck.RefusedPrefix + "reader failed: " + error.Message; }
    }

    static string TextReader(string fullPath, DqixResourceCapability row)
    {
        try
        {
            if (String.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return DqixStructureCheck.RefusedPrefix + "the file is not there.";
            DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(fullPath), fullPath);
            row.ReaderNote = table.RecordCount + " record(s), " + table.Strings.Count + " string(s), " + table.ConditionalTokens + " conditional token(s)";
            return DqixStructureCheck.Ok;
        }
        catch (InvalidDataException error) { return DqixStructureCheck.RefusedPrefix + error.Message; }
        catch (IOException error) { return DqixStructureCheck.RefusedPrefix + "read failed: " + error.Message; }
        catch (UnauthorizedAccessException error) { return DqixStructureCheck.RefusedPrefix + "read failed: " + error.Message; }
        // A reader that throws anything else is a refusal for this file, never a dead run.
        catch (Exception error) { return DqixStructureCheck.RefusedPrefix + "reader failed: " + error.Message; }
    }

    // The settlement pass: family totals first, then each row, because a proof can only be compared
    // with the number of files that family really holds.
    public void Settle(DqixCapabilityReport report)
    {
        if (report == null) return;
        Dictionary<string, int> totals = report.Families();
        foreach (DqixResourceCapability row in report.Rows) Settle(row, totals);
    }

    public void Settle(DqixResourceCapability row, Dictionary<string, int> totals)
    {
        int total = 0;
        if (totals != null && row.Family != null) totals.TryGetValue(row.Family, out total);
        if (total <= 0) total = 1;
        DqixFamilyProof proof = ledger.For(row.Family);
        DqixNamedRefusal named = proof == null ? null : proof.RefusalFor(row.Identity);
        bool refused = named != null || (row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.RefusedPrefix, StringComparison.Ordinal));
        bool wrapped = row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.WrappedPrefix, StringComparison.Ordinal);
        bool checkedOk = row.StructureCheck == DqixStructureCheck.Ok;
        bool wholeFamily = proof != null && proof.Covers(total);
        bool payloadChecked = row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.DecodedPrefix, StringComparison.Ordinal);
        // A packed file whose first group hides the payload header keeps the wrapper verdict. When the
        // family run decoded every file of the family, that run covers this file: the wrapper is proved
        // from its own bytes, and the run read that exact file.
        bool decoded = !refused && (checkedOk || payloadChecked || (row.StructureCheck == DqixStructureCheck.Unchecked && wholeFamily)
            || (wrapped && wholeFamily));
        bool readerExists = proof != null && (proof.FilesProved != 0 || proof.PreviewProved != 0 || proof.ExportProved != 0);
        // A per-file claim is a family-wide claim: the code path alone is not enough. A -1 count means
        // the receipt has no number, so it covers nothing, and a count smaller than the family leaves
        // the file partially supported with the count named in its reason.
        // A named refusal is part of the coverage, never of the preview claim: the refused file is
        // left out, and the rest of the family reaches the claim only if every other file is proved.
        bool previewCovered = proof != null && (proof.PreviewProved < 0 ? wholeFamily : proof.PreviewProved + proof.Refusals.Count >= total);
        bool previewable = decoded && previewCovered;
        bool exportCovered = proof != null && (proof.ExportProved < 0 ? previewCovered : proof.ExportProved + proof.Refusals.Count >= total);
        bool exportable = previewable && exportCovered;

        row.Identified = row.Identified || (proof != null && row.Family != "unknown");
        row.ReadBy = proof == null ? String.Empty : (proof.Reader ?? String.Empty);
        row.HasReader = row.ReadBy.Length > 0;
        row.StructurallyDecoded = decoded;
        row.MeaningfullyPreviewable = previewable;
        row.StandardFormatExportable = exportable;
        row.Refused = refused;
        if (exportable)
        {
            row.ExportProof = proof.ExportProved < 0 ? "family proof, no file count recorded"
                : proof.ExportProved >= total ? "proved on this family's every file (" + proof.ExportProved + ")"
                : "family code path proved on " + proof.ExportProved + " of " + total + " file(s)";
        }
        row.Evidence = proof == null ? "no recorded proof for this family" : proof.Evidence;
        row.Reason = ReasonFor(row, proof, total, wholeFamily);
        if (refused) row.Resolution = DqixCapabilityName.Refused;
        else if (exportable) row.Resolution = DqixCapabilityName.StandardFormatExportable;
        else if (decoded || wrapped || (row.Identified && readerExists)) row.Resolution = DqixCapabilityName.PartiallySupported;
        else if (row.Identified) row.Resolution = DqixCapabilityName.RawOnly;
        else row.Resolution = DqixCapabilityName.Unidentified;
    }

    static string ReasonFor(DqixResourceCapability row, DqixFamilyProof proof, int total, bool wholeFamily)
    {
        DqixNamedRefusal namedRefusal = proof == null ? null : proof.RefusalFor(row.Identity);
        if (namedRefusal != null) return "refused by the family reader - " + namedRefusal.Cause;
        if (row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.RefusedPrefix, StringComparison.Ordinal))
            return "refused by its own container check - " + row.StructureCheck.Substring(DqixStructureCheck.RefusedPrefix.Length);
        if (row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.WrappedPrefix, StringComparison.Ordinal))
            return "stored packed - " + row.StructureCheck.Substring(DqixStructureCheck.WrappedPrefix.Length) + "; " + (proof == null ? "no reader is recorded for it" : proof.DescribeProof(total));
        if (row.StructureCheck != null && row.StructureCheck.StartsWith(DqixStructureCheck.DecodedPrefix, StringComparison.Ordinal))
            return row.StructureCheck.Substring(DqixStructureCheck.DecodedPrefix.Length) + "; " + (proof == null ? "no reader is recorded for it" : proof.DescribeProof(total));
        if (proof == null) return "family " + row.Family + " read as bytes only; no reader is recorded for it";
        StringBuilder text = new StringBuilder();
        text.Append(proof.DescribeProof(total));
        if (!String.IsNullOrEmpty(proof.Missing)) text.Append("; not decoded: ").Append(proof.Missing);
        return text.ToString();
    }

    // Walks the prepared workspace once, applies the population rule, and returns the report. Nothing
    // is written: this is the read-only pass the coverage report is built from.
    public DqixCapabilityReport Run(string root)
    {
        DqixCapabilityReport report = new DqixCapabilityReport();
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return report;
        foreach (DqixAllFileEntry entry in DqixAllFiles.EnumerateLazy(root))
        {
            string leftover = DqixCatalogPopulation.LeftoverOf(entry.RelativePath);
            if (leftover != null) { report.Exclude(entry.RelativePath, leftover); continue; }
            if (!DqixCatalogPopulation.IsResource(entry.RelativePath)) { report.Exclude(entry.RelativePath, "not-a-resource"); continue; }
            report.Add(Inspect(entry.RelativePath, entry.FullPath, entry.Length));
        }
        Settle(report);
        return report;
    }
}

// The population rule, in one place so the catalog, the report and the probe cannot disagree. A path
// is a ROM resource when it sits under a population root and is not the tool's own output. Two kinds of
// non-resource are named apart: source-control leftovers shipped inside the game's archives, and this
// tool's own indexes and receipts which live in a population root but are not the ROM's.
public static class DqixCatalogPopulation
{
    public const int RuleVersion = 4;
    public const string SourceControl = "source-control-leftover";
    public const string ToolOutput = "tool-output";
    public const string NotAResource = "not-a-resource";

    private static readonly string[] Roots = { "UNPACKED", "TEXTURE_2D", "TEXTURE_EXPORT", "TEXTURE_LIBRARY", "SYMBOL_LIBRARY_ROM", "TEXTURE_METADATA", "TEXTURE_CONTEXT", "FONT_MASK_LIBRARY" };
    private static readonly string[] Inventories = { "files.csv", "images.csv", "failed.csv", "members.tsv" };

    public static string Normalize(string relativePath)
    {
        return (relativePath ?? String.Empty).Replace((char)92, '/').TrimStart('/');
    }

    // Null when the path is a candidate resource; otherwise the reason it is left out. Source control
    // leftovers are reported as their own kind, because they are inside the game's own archives and
    // the owner asked to see them apart from the tool's output.
    public static string LeftoverOf(string relativePath)
    {
        string path = Normalize(relativePath);
        if (path.Length == 0) return NotAResource;
        string lower = path.ToLowerInvariant();
        string leaf = lower.Substring(lower.LastIndexOf('/') + 1);
        string[] segments = lower.Split('/');
        for (int i = 0; i < segments.Length - 1; i++)
            if (segments[i] == ".svn" || segments[i] == ".git" || segments[i] == "cvs") return SourceControl;
        if (leaf == "entries" && segments.Length > 1 && segments[segments.Length - 2] == ".svn") return SourceControl;
        if (leaf.Length > 0 && leaf.StartsWith("assets", StringComparison.Ordinal)
            && (leaf.EndsWith(".csv", StringComparison.Ordinal) || leaf.EndsWith(".json", StringComparison.Ordinal) || leaf.EndsWith(".js", StringComparison.Ordinal))) return ToolOutput;
        if (leaf.StartsWith("catalog-members-", StringComparison.Ordinal) || leaf.EndsWith(".tmp", StringComparison.Ordinal)) return ToolOutput;
        foreach (string inventory in Inventories) if (leaf == inventory) return ToolOutput;
        // The ROM holds no JSON and no CSV: inside a population root both are this tool's own receipts,
        // preview reports and export manifests.
        if (leaf.EndsWith(".json", StringComparison.Ordinal) || leaf.EndsWith(".csv", StringComparison.Ordinal)) return ToolOutput;
        // The other shapes this tool writes into a workspace: symbol research pages, palette dumps and
        // the lock files a reader leaves behind.
        string[] own = { ".js", ".html", ".htm", ".md", ".lock", ".rgb555", ".txt" };
        foreach (string extension in own) if (leaf.EndsWith(extension, StringComparison.Ordinal)) return ToolOutput;
        return null;
    }

    public static bool IsResource(string relativePath)
    {
        string path = Normalize(relativePath);
        if (path.Length == 0) return false;
        if (LeftoverOf(path) != null) return false;
        string lower = path.ToLowerInvariant();
        if (lower.EndsWith(".png", StringComparison.Ordinal) || lower.EndsWith(".log", StringComparison.Ordinal)) return false;
        string[] segments = lower.Split('/');
        if (segments.Length < 2) return false;
        for (int i = 0; i < segments.Length - 1; i++)
            foreach (string root in Roots)
                if (segments[i] == root.ToLowerInvariant()) return true;
        return false;
    }
}

// The identity a persistent index is validated against. A build carries its own identity file, so the
// index records which build it was built from and a cache from another build is refused rather than
// trusted. A build with no identity file is "unsigned": the cache still carries a fingerprint of the
// package inventory, which is what a stale index gets wrong first.
public sealed class DqixWorkspaceIdentity
{
    public string Root = "";
    public string RomSha256 = "";
    public string Build = "";
    public string DataFingerprint = "";

    public bool Signed { get { return RomSha256.Length == 64; } }

    public string Id
    {
        get
        {
            if (Signed) return RomSha256 + ":" + (Build.Length == 0 ? "no-build-name" : Build);
            return "unsigned:" + (Root ?? String.Empty).Replace((char)92, '/').ToLowerInvariant();
        }
    }

    public string Describe()
    {
        return Signed ? "build " + (Build.Length == 0 ? "(unnamed)" : Build) + ", ROM " + RomSha256.Substring(0, 12) + "..." : "no preparation identity beside " + Root;
    }

    public static DqixWorkspaceIdentity Capture(string root)
    {
        DqixWorkspaceIdentity identity = new DqixWorkspaceIdentity();
        if (String.IsNullOrEmpty(root)) return identity;
        identity.Root = Path.GetFullPath(root);
        string probe = identity.Root;
        for (int up = 0; up < 3 && !String.IsNullOrEmpty(probe); up++)
        {
            string path = Path.Combine(probe, "preparation-identity.json");
            if (File.Exists(path))
            {
                try
                {
                    string text = File.ReadAllText(path);
                    identity.RomSha256 = Match(text, "RomSHA256");
                    identity.DataFingerprint = Match(text, "DataFingerprint");
                    identity.Build = Match(text, "Build");
                    return identity;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            probe = Path.GetDirectoryName(probe);
        }
        return identity;
    }

    // The identity file is read without an engine: find the key, then the colon, then the quoted
    // value. A missing key is empty, never an exception.
    static string Match(string text, string name)
    {
        string key = "\"" + name + "\"";
        int at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return String.Empty;
        at = text.IndexOf(':', at + key.Length);
        if (at < 0) return String.Empty;
        at = text.IndexOf('"', at);
        if (at < 0) return String.Empty;
        int end = text.IndexOf('"', at + 1);
        if (end < 0) return String.Empty;
        return text.Substring(at + 1, end - at - 1);
    }

    // A fingerprint of the package inventory: every package path and size, sorted, hashed. This is what
    // a member index is keyed on, so adding or replacing a package refuses the old index.
    public static string PackageFingerprint(System.Collections.IEnumerable entries)
    {
        List<string> lines = new List<string>();
        if (entries != null)
        {
            foreach (DqixAllFileEntry entry in entries)
            {
                if (entry == null) continue;
                if (DqixResourceCatalog.FamilyOf(entry) != "package") continue;
                lines.Add(DqixCatalogPopulation.Normalize(entry.RelativePath).ToLowerInvariant() + "|" + entry.Length.ToString(CultureInfo.InvariantCulture));
            }
        }
        lines.Sort(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder();
        foreach (string line in lines) text.Append(line).Append('\n');
        return DqixAllFiles.Sha256(Encoding.UTF8.GetBytes(text.ToString())).ToLowerInvariant();
    }

    public static int PackageCount(System.Collections.IEnumerable entries)
    {
        int count = 0;
        if (entries != null) foreach (DqixAllFileEntry entry in entries) if (entry != null && DqixResourceCatalog.FamilyOf(entry) == "package") count++;
        return count;
    }
}

// The header-only acceptance rules for a dialogue or label table, so the catalog can route a .bin from
// its first bytes without parsing the whole file. These are the rules the reader enforces; the reader
// stays the authority. Research/unidentified/01-scenario-dialogue.md: 22,736 of 23,555 .bin files pass
// the record walk with align4 padding, and 325 carry instructions with no string block.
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

    // The instruction-only table: records walk to the end of the file and there is no string block.
    public static bool InstructionOnly(byte[] head, long length)
    {
        if (head == null || head.Length < 0x10) return false;
        int records = I32(head, 0), blob = I32(head, 4), size = I32(head, 8), strings = I32(head, 0xC);
        if (records <= 0 || records > 65536) return false;
        if (size != 0 || strings != 0) return false;
        return blob > 0 && blob == length;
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

    public static bool IsTable(byte[] head, long length)
    {
        return Matches(head, length) || InstructionOnly(head, length);
    }
}

// One archive member as the catalog indexes it: the package that holds it, the member path, the family
// and the decoded size. Its identity keeps every container it came through, so identical bytes inside
// two archives stay two resources, and a member of a nested archive keeps the whole chain.
public sealed class DqixCatalogMember
{
    public string PackageRelative;
    public string PackageFullPath;
    // The member path inside the package. A nested archive is expanded by the reader, so this may
    // itself hold a chain, for example "inner.narc!p_x.nsbmd".
    public string MemberPath;
    public string Family;
    public int Length;

    public string Identity { get { return (PackageRelative ?? String.Empty) + "!" + (MemberPath ?? String.Empty); } }

    public string Leaf
    {
        get
        {
            string path = MemberPath ?? String.Empty;
            int at = path.LastIndexOf('!');
            return at < 0 ? path : path.Substring(at + 1);
        }
    }

    // The container chain above the member: the package's own directories, the package, then every
    // archive the member passed through, '>' separated. This is what makes it reproducible where the
    // member came from after the workspace is closed.
    public string Ancestry
    {
        get
        {
            List<string> chain = new List<string>();
            if (!String.IsNullOrEmpty(PackageRelative))
            {
                string above = DqixResourceIdentity.Ancestry(PackageRelative);
                if (above.Length > 0) chain.Add(above.Replace((char)92, '/'));
                chain.Add(PackageRelative.Replace((char)92, '/'));
            }
            string[] steps = (MemberPath ?? String.Empty).Split('!');
            for (int i = 0; i < steps.Length - 1; i++) chain.Add(steps[i]);
            return String.Join(">", chain.ToArray());
        }
    }

    public string Describe()
    {
        return Identity + " | ancestry: " + (Ancestry.Length == 0 ? "(root)" : Ancestry) + " | family: " + (Family ?? "unknown");
    }
}

// Version stamps for every durable index, and for every reader whose output shape an index depends on.
// A cache is refused when any stamp differs, so a reader change can never be served from an old index.
public static class DqixCatalogSchema
{
    public const int MemberIndex = 2;      // the cache file format
    public const int Reader = 3;           // the member reader's output shape
    public const int PopulationRule = DqixCatalogPopulation.RuleVersion;
    public const int Capability = 2;       // the per-resource capability record

    public static string Describe()
    {
        return "member-index " + MemberIndex + ", reader " + Reader + ", population rule " + PopulationRule + ", capability record " + Capability;
    }
}

// Everything a member index is validated against before one row is trusted: the cache format, the
// reader's schema, the population rule, the workspace's own identity and the package inventory.
public sealed class DqixIndexRequirements
{
    public int Schema = DqixCatalogSchema.MemberIndex;
    public int Reader = DqixCatalogSchema.Reader;
    public int PopulationRule = DqixCatalogSchema.PopulationRule;
    public string WorkspaceId = "unsigned";
    public string PackageFingerprint = "";
    public int PackageCount;

    public static DqixIndexRequirements For(string workspaceId, string packageFingerprint, int packages)
    {
        DqixIndexRequirements wanted = new DqixIndexRequirements();
        wanted.WorkspaceId = String.IsNullOrEmpty(workspaceId) ? "unsigned" : workspaceId;
        wanted.PackageFingerprint = packageFingerprint ?? String.Empty;
        wanted.PackageCount = packages;
        return wanted;
    }

    // The compatibility form: the package count alone. It still refuses a cache from another build's
    // package count, and the panel never uses it.
    public static DqixIndexRequirements Legacy(int packages)
    {
        DqixIndexRequirements wanted = For("unsigned", String.Empty, packages);
        return wanted;
    }

    public string Header(int members, int failures)
    {
        return DqixMemberIndex.Magic + "\t" + Schema + "\t" + Reader + "\t" + PopulationRule + "\t"
            + WorkspaceId + "\t" + PackageFingerprint + "\t" + PackageCount + "\t" + members + "\t" + failures;
    }
}

// One archive the member index could not open. A refused archive is named with its reason instead of
// disappearing from the index, so a package whose reader failed is counted as a failure and not as an
// archive with no members.
public sealed class DqixCatalogFailure
{
    public string PackageRelative = "";
    public string Reason = "";
    public string Describe() { return PackageRelative + ": " + Reason; }
}

public sealed class DqixMemberIndexResult
{
    public List<DqixCatalogMember> Members;
    public List<DqixCatalogFailure> Failures = new List<DqixCatalogFailure>();
    public bool FromCache;
    public string Detail = "";
    public bool Refused { get { return Members == null; } }
}

// The member index cache: tab-separated text beside the prepared data. The header carries the cache
// format, the reader schema, the population rule, the workspace identity, the package fingerprint and
// the package count, so a cache built from another build, another workspace or another reader is
// refused and rebuilt instead of trusted.
public static class DqixMemberIndex
{
    public const string Magic = "DQIX-MEMBERS";
    public const int Version = DqixCatalogSchema.MemberIndex;
    private const char Tab = (char)9;
    private const char NewLine = (char)10;

    public static string CachePath(string workspaceRoot)
    {
        if (String.IsNullOrEmpty(workspaceRoot)) throw new ArgumentException("A workspace root is required.", "workspaceRoot");
        return Path.Combine(workspaceRoot, "catalog-members-" + Version + ".tsv");
    }

    static string Short(string value)
    {
        if (String.IsNullOrEmpty(value)) return "(empty)";
        return value.Length <= 16 ? value : value.Substring(0, 16) + "...";
    }

    // Null when a load would be trusted; otherwise one line saying why the cache is refused. Every
    // field is compared, so a stale index is named rather than used.
    public static string Explain(string path, DqixIndexRequirements wanted)
    {
        if (wanted == null) return "no index requirements were supplied";
        if (!File.Exists(path)) return "no member index at " + Path.GetFileName(path);
        string[] rows;
        try { rows = File.ReadAllLines(path); }
        catch (IOException error) { return "unreadable: " + error.Message; }
        catch (UnauthorizedAccessException error) { return "unreadable: " + error.Message; }
        if (rows.Length == 0) return "empty member index";
        string[] header = rows[0].Split(Tab);
        if (header.Length < 9 || header[0] != Magic) return "not a member index";
        if (header[1] != wanted.Schema.ToString()) return "schema " + header[1] + " against " + wanted.Schema;
        if (header[2] != wanted.Reader.ToString()) return "reader schema " + header[2] + " against " + wanted.Reader;
        if (header[3] != wanted.PopulationRule.ToString()) return "population rule " + header[3] + " against " + wanted.PopulationRule;
        if (header[4] != wanted.WorkspaceId) return "workspace identity " + Short(header[4]) + " against " + Short(wanted.WorkspaceId);
        if (wanted.PackageFingerprint.Length > 0 && header[5] != wanted.PackageFingerprint) return "package fingerprint " + Short(header[5]) + " against " + Short(wanted.PackageFingerprint);
        if (header[6] != wanted.PackageCount.ToString(CultureInfo.InvariantCulture)) return "package count " + header[6] + " against " + wanted.PackageCount.ToString(CultureInfo.InvariantCulture);
        int promisedMembersField, promisedFailuresField;
        if (!Int32.TryParse(header[7], out promisedMembersField) || promisedMembersField < 0) return "member count field (7) is not a valid count: " + Short(header[7]);
        if (!Int32.TryParse(header[8], out promisedFailuresField) || promisedFailuresField < 0) return "refusal count field (8) is not a valid count: " + Short(header[8]);
        return null;
    }
    public static DqixMemberIndexResult Load(string path, DqixIndexRequirements wanted)
    {
        DqixMemberIndexResult result = new DqixMemberIndexResult();
        string refusal = Explain(path, wanted);
        if (refusal != null) { result.Detail = refusal; return result; }
        try
        {
            string[] rows = File.ReadAllLines(path);
            string[] head = rows[0].Split(Tab);
            int promisedMembers = Int32.Parse(head[7], CultureInfo.InvariantCulture);
            int promisedFailures = Int32.Parse(head[8], CultureInfo.InvariantCulture);
            int seenMembers = 0, seenFailures = 0;
            List<DqixCatalogMember> found = new List<DqixCatalogMember>(rows.Length - 1);
            for (int i = 1; i < rows.Length; i++)
            {
                if (rows[i].Length == 0) continue;
                string[] parts = rows[i].Split(Tab);
                if (parts[0] == "R")
                {
                    seenFailures++;
                    if (parts.Length >= 3) result.Failures.Add(new DqixCatalogFailure { PackageRelative = parts[1], Reason = parts[2] });
                    continue;
                }
                if (parts.Length < 6) { result.Detail = "row " + (i + 1) + " is short"; return result; }
                int length;
                if (!Int32.TryParse(parts[4], out length)) { result.Detail = "row " + (i + 1) + " has no size"; return result; }
                DqixCatalogMember member = new DqixCatalogMember();
                member.PackageRelative = parts[1];
                member.MemberPath = parts[2];
                member.Family = parts[3];
                member.Length = length;
                // The stored ancestry must be the one the identity derives, or the index was written
                // by a reader whose nesting differs and is not trusted.
                if (parts[5].Length > 0 && parts[5] != member.Ancestry) { result.Detail = "row " + (i + 1) + " ancestry differs from its identity"; return result; }
                found.Add(member);
                seenMembers++;
            }
            if (seenMembers != promisedMembers)
            {
                result.Detail = "member count field (7) promises " + promisedMembers.ToString(CultureInfo.InvariantCulture) + " row(s) but the cache holds " + seenMembers.ToString(CultureInfo.InvariantCulture);
                result.Failures.Clear();
                return result;
            }
            if (seenFailures != promisedFailures)
            {
                result.Detail = "refusal count field (8) promises " + promisedFailures.ToString(CultureInfo.InvariantCulture) + " row(s) but the cache holds " + seenFailures.ToString(CultureInfo.InvariantCulture);
                result.Failures.Clear();
                return result;
            }
            result.Members = found;
            result.FromCache = true;
            return result;
        }
        catch (IOException error) { result.Detail = "unreadable: " + error.Message; return result; }
        catch (UnauthorizedAccessException error) { result.Detail = "unreadable: " + error.Message; return result; }
    }

    static string Clean(string value)
    {
        return (value ?? String.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }

    // Null on success, else why the cache could not be written. A miss never fails the catalog. Failed
    // archives are written beside the members as their own rows, so a refusal survives a restart.
    public static string Save(string path, DqixIndexRequirements wanted, List<DqixCatalogMember> members, List<DqixCatalogFailure> failures)
    {
        if (wanted == null) return "no index requirements were supplied";
        try
        {
            List<DqixCatalogMember> rows = members == null ? new List<DqixCatalogMember>() : members;
            List<DqixCatalogFailure> failed = failures == null ? new List<DqixCatalogFailure>() : failures;
            StringBuilder text = new StringBuilder();
            text.Append(wanted.Header(rows.Count, failed.Count)).Append(NewLine);
            foreach (DqixCatalogMember member in rows)
                text.Append("M").Append(Tab).Append(Clean(member.PackageRelative)).Append(Tab).Append(Clean(member.MemberPath)).Append(Tab)
                    .Append(Clean(member.Family)).Append(Tab).Append(member.Length).Append(Tab).Append(Clean(member.Ancestry)).Append(NewLine);
            foreach (DqixCatalogFailure failure in failed)
                text.Append("R").Append(Tab).Append(Clean(failure.PackageRelative)).Append(Tab).Append(Clean(failure.Reason)).Append(NewLine);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, text.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
            return null;
        }
        catch (Exception error) { return error.Message; }
    }

    // The package-count form, kept so a caller that only knows the package count can still round-trip a
    // cache. The panel always supplies the full requirements.
    public static List<DqixCatalogMember> Load(string path, int expectedPackages)
    {
        DqixMemberIndexResult result = Load(path, DqixIndexRequirements.Legacy(expectedPackages));
        return result.Members;
    }

    public static string Save(string path, int packages, List<DqixCatalogMember> members)
    {
        return Save(path, DqixIndexRequirements.Legacy(packages), members, null);
    }
}
// The family map, in two layers. The name layer costs no disk I/O. The content layer reads the head
// once and lets the bytes decide, so a format the repository already reads is never called unknown
// just because its extension is not listed - the method mistake the coverage report made.
public static class DqixFamilyMap
{
    // The extension alone, without lowering the whole path: 129,369 paths of about eighty characters
    // each made that a fresh string per entry.
    private static readonly char[] Separators = new char[] { '/', '\\' };
    public static string ExtensionOf(string relativePath)
    {
        string path = relativePath ?? String.Empty;
        int dot = path.LastIndexOf('.');
        if (dot < 0) return String.Empty;
        int separator = path.LastIndexOfAny(Separators);
        return dot > separator ? path.Substring(dot) : String.Empty;
    }

    public static string ByName(string relativePath)
    {
        string name = relativePath ?? String.Empty;
        string extension = ExtensionOf(name).ToLowerInvariant();
        if (extension == ".mods") return "movie";
        if (extension == ".nsbtx" || extension == ".btx" || extension == ".btx0") return "texture";
        if (extension == ".nsbmd" || extension == ".bmd") return "model";
        if (extension == ".nsbca" || extension == ".nsbtp" || extension == ".nsbma" || extension == ".nsbta") return "animation";
        if (extension == ".sseq") return "sequence";
        if (extension == ".sdat" || extension == ".swar" || extension == ".strm") return "audio";
        if (IsArchiveExtension(extension)) return "package";
        if (extension == ".ambl" || extension == ".amdj" || extension == ".bmbl" || extension == ".mapt") return "map";
        string leaf = name;
        int leafCut = leaf.LastIndexOfAny(new char[] { '/', '\\', '!' });
        if (leafCut >= 0) leaf = leaf.Substring(leafCut + 1);
        if (extension == ".nftr" || leaf.IndexOf("font", StringComparison.OrdinalIgnoreCase) >= 0) return "font";
        if (leaf.IndexOf("str_", StringComparison.OrdinalIgnoreCase) >= 0 || extension == ".mes") return "text";
        if (extension == ".bncg" || extension == ".bncl" || extension == ".bnsc" || extension == ".nclr"
            || extension == ".ncgr" || extension == ".bcfg" || extension == ".cchr") return "texture-member";
        if (extension == ".spr") return "sprite";
        // The verified classifications of research/unidentified (commit f665036).
        if (extension == ".ncer") return "cell";
        if (extension == ".nanr") return "cell-animation";
        if (extension == ".obg") return "minimap";
        if (extension == ".mbk" || extension == ".map") return "minimap-manifest";
        if (extension == ".col2") return "collision";
        if (extension == ".bmdj" || extension == ".bmmp" || extension == ".bmed" || extension == ".bpos" || extension == ".dat") return "script";
        if (extension == ".stb") return "event-script";
        if (extension == ".bact") return "battle-action";
        if (extension == ".nat") return "data-table";
        if (extension == ".lia") return "screen-layer";
        if (extension == ".beff") return "effect-table";
        if (extension == ".sadl") return "sound-defines";
        return "unknown";
    }

    // Containers the research pass named by their member names or their magic. The existing archive
    // reader opens them, so they route there instead of staying unknown. .cmot is LZ10-wrapped and the
    // reader reports that itself; nothing here decompresses.
    public static bool IsArchiveExtension(string extension)
    {
        return extension == ".chr" || extension == ".gp2" || extension == ".gp1" || extension == ".pac" || extension == ".narc"
            || extension == ".bat" || extension == ".bats" || extension == ".mon" || extension == ".cmot"
            || extension == ".npc" || extension == ".mse" || extension == ".cmed" || extension == ".nsarc";
    }

    // Content beats the name: a magic the repository already reads names the family. Null means the
    // bytes say nothing that overrides the name.
    public static string ByContent(byte[] head)
    {
        if (head == null || head.Length < 4) return null;
        int a = head[0], b = head[1], c = head[2], d = head[3];
        if (a == 'N') { if (b == 'A' && c == 'R' && d == 'C') return "package"; }
        if (a == 'G') { if (b == 'P' && c == 'C' && (d == '1' || d == '2')) return "package"; }
        if (a == 'B')
        {
            if (b == 'T' && c == 'X' && d == '0') return "texture";
            if (b == 'M' && c == 'D' && d == '0') return "model";
            if (b == 'C' && c == 'A' && d == '0') return "animation";
            if (b == 'T' && c == 'P' && d == '0') return "animation";
            if (b == 'M' && c == 'A' && d == '0') return "animation";
            if (b == 'T' && c == 'A' && d == '0') return "animation";
        }
        if (a == 'R') { if (b == 'E' && c == 'C' && d == 'N') return "cell"; }
        if (a == 'R') { if (b == 'N' && c == 'A' && d == 'N') return "cell-animation"; }
        if (a == 'M' && b == 'O' && c == 'D' && d == 'S') return "movie";
        if (a == 'S' && b == 'D' && c == 'A' && d == 'T') return "audio";
        if (a == 'L' && b == 'I' && c == '5' && d == 0) return "screen-layer";
        if (a == 'S' && b == 'B' && c == '2' && d == 0) return "event-script";
        if (a == 0x23 && b == 0x64 && c == 0x65 && d == 0x66) return "sound-defines"; // #def
        return null;
    }
}

// The catalog's family rule, in two layers. The name layer costs no disk I/O, so filtering tens of
// thousands of rows stays instant. The content layer reads a head once and lets the bytes decide,
// which is what names a .col2, a .ncer or a .bin table instead of counting it as unknown.
public static partial class DqixResourceCatalog
{
    public static string FamilyOf(string relativePath)
    {
        return DqixFamilyMap.ByName(relativePath);
    }

    public static string FamilyOf(string relativePath, byte[] head)
    {
        return FamilyOf(relativePath, head, -1);
    }

    public static string FamilyOf(string relativePath, byte[] head, long length)
    {
        string byContent = DqixFamilyMap.ByContent(head);
        if (byContent != null) return byContent;
        string extension = Path.GetExtension((relativePath ?? String.Empty).ToLowerInvariant());
        if (extension == ".bin" || extension == ".mes" || extension == ".dat")
        {
            IsTableCalls++;
            return DqixTextTableHead.IsTable(head, length) ? "text" : FamilyOf(relativePath);
        }
        return FamilyOf(relativePath);
    }

    // A .bin, .mes or .dat has no name rule to find it, and an unknown file has no family at all: those
    // three kinds pay one head read, once, on the worker. Every other family is name-only.
    // Measurement only: how many head reads the classify rule pays for, per extension, and their cost.
    public static long HeadReads, HeadReadMs;
    // Per-entry work counts, so the second pass can be described by what it does and how often.
    public static long ClassifyEntries, NameRuleCalls, ExtensionStrings, IsTableCalls, DictionaryInserts;
    // Timer per block inside Classify. Timestamps cost a few nanoseconds each, and the totals are
    // reported so a block can be named instead of guessed.
    public static long BlockNameTicks, BlockExtensionTicks, BlockHeadTicks, BlockTableTicks;
    static string Ms(long ticks) { return ((long)(ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency)).ToString(); }
    public static readonly System.Collections.Generic.Dictionary<string, long> HeadReadsByExtension =
        new System.Collections.Generic.Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    public static void ResetHeadCounters()
    {
        HeadReads = 0; HeadReadMs = 0; HeadReadsByExtension.Clear();
        ClassifyEntries = 0; NameRuleCalls = 0; ExtensionStrings = 0; IsTableCalls = 0; DictionaryInserts = 0;
        BlockNameTicks = 0; BlockExtensionTicks = 0; BlockHeadTicks = 0; BlockTableTicks = 0;
    }
    public static string HeadReadTable()
    {
        System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, long>> rows =
            new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, long>>(HeadReadsByExtension);
        rows.Sort(delegate(System.Collections.Generic.KeyValuePair<string, long> left, System.Collections.Generic.KeyValuePair<string, long> right) { return right.Value.CompareTo(left.Value); });
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append("head reads ").Append(HeadReads).Append(" costing ").Append(HeadReadMs).Append(" ms by extension:");
        for (int i = 0; i < rows.Count && i < 8; i++) text.Append(" ").Append(String.IsNullOrEmpty(rows[i].Key) ? "(none)" : rows[i].Key).Append("=").Append(rows[i].Value).Append(";");
        return text.ToString();
    }

    // Extensions no content rule can ever name: the magic list in ByContent holds Nintendo DS formats
    // only, so a head read on these returns null and costs time for nothing. Measured before the rule
    // existed: 74,580 head reads, 49,162 of them PNG, log, JS or JSON files. Skipping them cannot change
    // a family, because the read could never have returned one.
    // Most extensions are already lowercase, so the lower copy is one string per entry saved.
    private static bool IsLower(string text)
    {
        for (int i = 0; i < text.Length; i++) if (text[i] >= 'A' && text[i] <= 'Z') return false;
        return true;
    }

    public static bool CannotBeNamedByContent(string extension)
    {
        return extension == ".png" || extension == ".log" || extension == ".js" || extension == ".json"
            || extension == ".svn-base" || extension == ".txt" || extension == ".xml" || extension == ".csv"
            || extension == ".md" || extension == ".jpg" || extension == ".bmp" || extension == ".gif";
    }

    public static string ClassifyWorkTable()
    {
        return "per entry: name rule calls " + NameRuleCalls + ", extension strings made " + ExtensionStrings +
            ", head reads " + HeadReads + ", table tests " + IsTableCalls + ", dictionary inserts " + DictionaryInserts +
            "; blocks ms: name " + Ms(BlockNameTicks) + ", extension " + Ms(BlockExtensionTicks) +
            ", head read " + Ms(BlockHeadTicks) + ", table test " + Ms(BlockTableTicks);
    }

    // The load path: names only, no asset file is opened. An ambiguous file keeps its name family and
    // is marked unresolved, so the list never shows a guess as a fact.
    public static void ClassifyName(DqixAllFileEntry entry)
    {
        if (entry == null) return;
        ClassifyEntries++;
        NameRuleCalls++;
        entry.Family = FamilyOf(entry.RelativePath);
        string rawExtension = DqixFamilyMap.ExtensionOf(entry.RelativePath);
        string extension = rawExtension.Length == 0 ? rawExtension : rawExtension.ToLowerInvariant();
        entry.Unresolved = entry.Family == "unknown" || extension == ".bin" || extension == ".mes" || extension == ".dat";
        entry.FamilyEvidence = entry.Unresolved ? "unresolved: name cannot prove it" : "name";
    }

    // Selection and preview: resolve the head, print how it was decided, and keep the answer in the
    // workspace cache. This is the only place an asset file is opened.
    public static string Resolve(DqixAllFileEntry entry)
    {
        if (entry == null) return "none";
        string nameFamily = FamilyOf(entry.RelativePath);
        string rawExtension = DqixFamilyMap.ExtensionOf(entry.RelativePath);
        string extension = rawExtension.Length == 0 ? rawExtension : rawExtension.ToLowerInvariant();
        bool ambiguous = nameFamily == "unknown" || extension == ".bin" || extension == ".mes" || extension == ".dat";
        if (!ambiguous)
        {
            entry.Family = nameFamily; entry.Unresolved = false; entry.FamilyEvidence = "name";
            return entry.FamilyEvidence;
        }
        string cachedFamily, cachedEvidence;
        if (DqixHeadCache.Shared != null && DqixHeadCache.Shared.TryGet(entry.RelativePath, entry.Length, entry.WriteTicks, out cachedFamily, out cachedEvidence))
        {
            entry.Family = cachedFamily; entry.Unresolved = false; entry.FamilyEvidence = "cached: " + cachedEvidence;
            return entry.FamilyEvidence;
        }
        byte[] head = DqixStructureCheck.ReadHead(entry.FullPath);
        HeadReads++;
        if (head.Length == 0)
        {
            entry.Family = nameFamily; entry.Unresolved = true; entry.FamilyEvidence = "head unreadable";
            return entry.FamilyEvidence;
        }
        string byContent = DqixFamilyMap.ByContent(head);
        string family = byContent;
        string evidence;
        if (byContent != null) evidence = "head magic " + DqixStructureCheck.Signature(head);
        else if (extension == ".bin" || extension == ".mes" || extension == ".dat")
        {
            bool table = DqixTextTableHead.IsTable(head, entry.Length);
            family = table ? "text" : nameFamily;
            evidence = table ? "head table" : "head no table";
        }
        else { family = nameFamily; evidence = "head no rule"; }
        entry.Family = family; entry.Unresolved = family == "unknown"; entry.FamilyEvidence = evidence;
        if (DqixHeadCache.Shared != null) DqixHeadCache.Shared.Put(entry.RelativePath, entry.Length, entry.WriteTicks, family, evidence);
        return evidence;
    }

    public static void Classify(DqixAllFileEntry entry)
    {
        if (entry == null) return;
        ClassifyEntries++;
        NameRuleCalls++;
        long nameStart = System.Diagnostics.Stopwatch.GetTimestamp();
        entry.Family = FamilyOf(entry.RelativePath);
        BlockNameTicks += System.Diagnostics.Stopwatch.GetTimestamp() - nameStart;
        long extensionStart = System.Diagnostics.Stopwatch.GetTimestamp();
        // The extension alone, not a lowered copy of the whole path: that copy was one allocation per
        // entry and 129,369 of them per load.
        string raw = DqixFamilyMap.ExtensionOf(entry.RelativePath);
        ExtensionStrings += raw.Length > 0 ? 1 : 0;
        string extension = IsLower(raw) ? raw : raw.ToLowerInvariant();
        bool ambiguous = entry.Family == "unknown" || extension == ".bin" || extension == ".mes" || extension == ".dat";
        BlockExtensionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - extensionStart;
        if (!ambiguous || CannotBeNamedByContent(extension)) return;
        if (String.IsNullOrEmpty(entry.FullPath)) return;
        long headStart = System.Diagnostics.Stopwatch.GetTimestamp();
        byte[] head = DqixStructureCheck.ReadHead(entry.FullPath);
        long readTicks = System.Diagnostics.Stopwatch.GetTimestamp() - headStart;
        BlockHeadTicks += readTicks;
        long spent = (long)(readTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        HeadReads++; HeadReadMs += spent;
        long count;
        HeadReadsByExtension.TryGetValue(extension, out count);
        HeadReadsByExtension[extension] = count + 1;
        DictionaryInserts++;
        if (head.Length == 0) return;
        long tableStart = System.Diagnostics.Stopwatch.GetTimestamp();
        entry.Family = FamilyOf(entry.RelativePath, head, entry.Length);
        BlockTableTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tableStart;
    }

    public static string FamilyOf(DqixAllFileEntry entry)
    {
        if (entry == null) return "unknown";
        return String.IsNullOrEmpty(entry.Family) ? FamilyOf(entry.RelativePath) : entry.Family;
    }
}

/// <summary>
/// The reviewed approval for the wide version-4 sprite layout. It covers 60 files and nothing else.
/// </summary>
/// <remarks>
/// Evidence: each file's part table names part 0 at (0,0) with width 8&lt;&lt;5 = 256 and height 8&lt;&lt;4 = 128,
/// part 1 at (0,128) with 256x64, the two parts stack to the frame's own 256x192 height, and 32,768 + 16,384
/// pixel bytes = 49,152 = 256 x 192 x 1 byte fill the space before the 256-colour palette exactly; the record
/// at the offset a 128-wide part would put it at is no part record at all (Y = 10,536).
/// 
/// The 60 files, all under TEXTURE_EXPORT/assets/a006350 to a006361, folder export/:
///   dqa_01_de.spr, dqa_01_en.spr, dqa_01_es.spr, dqa_01_fr.spr, dqa_01_it.spr
///   dqa_02_de.spr, dqa_02_en.spr, dqa_02_es.spr, dqa_02_fr.spr, dqa_02_it.spr
///   dqa_03_de.spr, dqa_03_en.spr, dqa_03_es.spr, dqa_03_fr.spr, dqa_03_it.spr
///   dqa_04_de.spr, dqa_04_en.spr, dqa_04_es.spr, dqa_04_fr.spr, dqa_04_it.spr
///   dqa_05_de.spr, dqa_05_en.spr, dqa_05_es.spr, dqa_05_fr.spr, dqa_05_it.spr
///   dqa_06_de.spr, dqa_06_en.spr, dqa_06_es.spr, dqa_06_fr.spr, dqa_06_it.spr
///   dqa_07_de.spr, dqa_07_en.spr, dqa_07_es.spr, dqa_07_fr.spr, dqa_07_it.spr
///   dqa_08_de.spr, dqa_08_en.spr, dqa_08_es.spr, dqa_08_fr.spr, dqa_08_it.spr
///   dqa_09_de.spr, dqa_09_en.spr, dqa_09_es.spr, dqa_09_fr.spr, dqa_09_it.spr
///   dqa_10_de.spr, dqa_10_en.spr, dqa_10_es.spr, dqa_10_fr.spr, dqa_10_it.spr
///   dqa_11_de.spr, dqa_11_en.spr, dqa_11_es.spr, dqa_11_fr.spr, dqa_11_it.spr
///   dqa_12_de.spr, dqa_12_en.spr, dqa_12_es.spr, dqa_12_fr.spr, dqa_12_it.spr
/// 
/// Any other file with a wide part stays refused: its hash is not in this set.
/// </remarks>
public static class DqixSpriteLayoutApproval
{
    private static readonly HashSet<string> ApprovedHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "126caf634337627ba7b1fbf361d2faba05f3b8ae2cefa546fb3d2abd03dad5dc",
        "13b2a21d2ec03d330981698fc4c0439ae0376fdade505729fbf739a0c222aa0d",
        "18dd7c2c971423db8d5eb6b655fe6a1c7dcdf805ce83e42b0ae04d6a8a06e428",
        "1a8bb9a5ad638ec392b211cc57f25fc9459ef29ec3edfe5d5337ca0b171811aa",
        "1bb2859b2401154b07890a00fb10c57055d80bfe5471592d9b653aa4a34ca908",
        "1df2f39383cabf325157e707e77e217703d75334d7f180345069477f1d71ab61",
        "1fd016f693e836d731dda6093c3905dd7e0cc25795bf8ff7d534a4308a23dc06",
        "2c8f050695287fd36fc09e2c18c2ff0ae068a9d135a17b0759290ca3dfcd6bc5",
        "2d474b2986865624d2d155d39cdf4220801792d53f774be542fc4c3804a95081",
        "2f3ee2234f115cfa5e574f70f99d57e7dc11b3b9179ded6f930a65434e62302e",
        "34993098f01c456b1fa401c8a33e743c87f22e144ca88ee338d4df7569aa31a4",
        "36e9df402ea2075b3d17d7888b665e8676703320b5adb856ba5bef471a28d02d",
        "3bf77eee9abcb0ffaf6e374656dedbe89dacf75a583149407f366f9b37f4baf4",
        "50608cabac6f56fd671f8cd55d566340d5c764e91437b782146ffa97ebfa8dbc",
        "51e0aa3a503859a5bcdfbbc97e33eb31a3c23af28fb498a021bc1dbab0de52ac",
        "529d233695cae5e25dcd47fc290550eee87e0d3637850870bd818837f63fa426",
        "53cd4b719eac4c88ed8771c31c5c1ae6857e57d4d917c48460a1004cb7a6ec73",
        "54f2c7d86dd1166a2374a062d78f40ceaea35ad1c967faba625cdac963b17731",
        "5502a0ba1d700c4592b29dc46dce01087e2d06b845202b44c764258b3c914f75",
        "671a7eefe3b884f8a19caa2e294737ab9f4ff27e8a18455ef33c466933c7d2f1",
        "6a0ec6fca4763d77c095abb48ba5f9f2e1613f8354627e00395b3990ee702924",
        "6a3b6c6c80af33767ce4e48c09422b2cc9271bd8f90b26293f079af132acc098",
        "6df4b74575f340587463a6f5335b276891baebb27f71dbe479c593841ac5f29a",
        "757b7bef32c0eec72cea4a8ec28c7081b7f7a239d57cbd0d649826d6471661de",
        "78e60bb1efa64f312eb9035fc455dde29f0e1d02c464086c1654c5e8373fb26c",
        "797a60ab9b20e41faca2676260efaea1e94c5a98e7f7d4156ecc5c283dabeeb6",
        "79aa0a444daa49f7b125ce582a9120c65fef9b1bf61c73400a7e5783743ee413",
        "7f623a42f01c752e6eb937493f20ab4288ae7db776e84c549d0e862c6b3df60e",
        "80f7fdb5d6a04c8d2cfe50eeffc1ea0a44ffb829fbb50a89cfa325f3434be0e8",
        "86a3136b2e951363f131af386acfa49e72aa5919f844dc8e8caf33c359a96969",
        "86b630f098185a2cf101b568578501b8b2b5d4189909be4cea24caf0f5ebe63a",
        "93c3ccf1b68ed78500eb972db17bbb4d5a9f33bc8fee408d9faa4055005b51de",
        "941f4f0a7571968b6cb374d5253028fbcf4712b73292f67f99df18abfbe15cb4",
        "98938f5ae6b286d673fd3fe6272b10ccb946730436c725d51edec76cfffb3fe2",
        "a6525f976a6fa0da0aceb74f99ab4d904d08794abfbee7087c185ce0cbef1784",
        "ad14736fed002e3c686f70670d5c12573c5a1f1936f0a4af8556858e3687a7d2",
        "b21df15a45957b13ebcb5445c194824ee73ec5cafa63e6d23928af7539f8acba",
        "bb309564249a8e9cadb9ad02199cb09440844938723831661620f71cd6209f05",
        "c69ab6d28df2b1185a9ccbb36e1726b1065c90630e0402b91334e4b632ca50c2",
        "c7193e89ff0b69473883a1d68af7728b571f2fcb66c8186605f53ab75fda9be5",
        "ca10a4202ed328073ec34dd177ad8606bb08438cc7c6d4cd8b9d23af3a6a39dd",
        "caef10b1c0dee0b035c68484224f49f4e13073df9850e244ee8422dfa1e41e04",
        "d40b7115a454adc2a2dd2965b6c29117ee2839a631499d51efd562ea12bab2a8",
        "ed575a1b56c40260213addde17e5d160780b2be1dd7fdb593ce541e2e6d2d59c",
        "ee23c9409196c32d46cf133bb3fb7b3f13d432e952c887c1afee368c8201c1c9",
        "f13c635f2f96f19b3dcbe974c15a93d9c5218d45b3281c0b9b19211e128a4199",
        "f292e0c6d8150fe736d2992295f3af2081f473f39f66a7e05bb41c7f5cca957e",
        "f8d07d64f6a3d9ed18c717d9e736423bf66b7ed9f2b29ef05bc5e9bd3e9a9435",
        "fb7d08ed793ecdf10c6a9e9d13eac5e6c29071df3338a4c22bbd2bb9fb9d6a2a",
    };

    /// <summary>How many distinct files the approval covers. 49 hashes cover the 60 paths.</summary>
    public static int Count { get { return ApprovedHashes.Count; } }

    /// <summary>True only for the 60 reviewed quiz sprites, matched on the SHA-256 of the whole file.</summary>
    public static bool Approves(string sha256)
    {
        return !String.IsNullOrEmpty(sha256) && ApprovedHashes.Contains(sha256);
    }
}
