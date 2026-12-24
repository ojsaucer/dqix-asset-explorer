using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dqix.Data;

/// <summary>
/// The application shell's remembered layout: pane sizes, the display theme's companion choices
/// (grid or list, details open), the section and per-section searches, and the chosen asset.
///
/// It is display state only. It never names a native file, a manifest, an export or a pick, so a
/// stale or corrupt file can only put the window back to its default layout; it can never change
/// native bytes, selections or exports. The theme itself stays in the existing viewer-preferences
/// store, so this file is a separate, additive record beside it.
///
/// Loading and saving are best effort. An unreadable, unsafe or overlong file is ignored and the
/// defaults are used. A save writes a temporary file and publishes it, so an interrupted write
/// leaves the previous layout in place.
/// </summary>
public sealed class DqixShellLayout
{
    public const int SchemaVersionNumber = 1;
    public const string FileNameOnly = "shell-layout.json";
    private const int MaxBytes = 32 * 1024;

    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    // Window. The default is the size this application has always opened at.
    public int WindowWidth = 1350;
    public int WindowHeight = 850;
    public bool Maximized;

    // Panes. Zero means "use the measured default", so an older file cannot pin a pane to nothing.
    public int NavWidth = 150;
    public int BrowserSplitWidth;
    public int MapSplitHeight;

    // Display choices that belong to the shell rather than to one panel.
    public bool GridLayout;
    public int ModelThumbnailSize;
    public bool DetailsOpen;

    // Where the user was, and what they were looking at.
    public string Section = "All Files";
    public string AssetId = "";
    public readonly Dictionary<string, string> Queries = new Dictionary<string, string>(StringComparer.Ordinal);

    public bool NavCollapsed;
    public bool InspectorCollapsed;
    public bool PreviewExpanded;

    public string LastError { get; private set; }

    /// <summary>Opens the layout file in the given directory; a missing file gives the defaults.</summary>
    public static DqixShellLayout Open(string directory)
    {
        DqixShellLayout layout = new DqixShellLayout();
        if (String.IsNullOrWhiteSpace(directory)) { layout.LastError = "No layout directory was supplied."; return layout; }
        string path;
        try { path = Path.Combine(Path.GetFullPath(directory), FileNameOnly); }
        catch (Exception error) { layout.LastError = error.Message; return layout; }
        if (!File.Exists(path)) return layout;
        try
        {
            NoLinks(path);
            byte[] bytes;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length <= 0 || stream.Length > MaxBytes) throw new InvalidDataException("The shell layout file is empty or overlong.");
                bytes = new byte[(int)stream.Length];
                int offset = 0, read;
                while (offset < bytes.Length && (read = stream.Read(bytes, offset, bytes.Length - offset)) != 0) offset += read;
                if (offset != bytes.Length) throw new EndOfStreamException("The shell layout file changed while it was read.");
            }
            DqixJsonSerializer serializer = new DqixJsonSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 6 };
            Dictionary<string, object> row = serializer.DeserializeObject(Utf8.GetString(bytes)) as Dictionary<string, object>;
            if (row == null) throw new InvalidDataException("The shell layout file is not a JSON object.");
            object version;
            if (!row.TryGetValue("SchemaVersion", out version) || !(version is int) || (int)version != SchemaVersionNumber)
                throw new InvalidDataException("The shell layout schema is not supported.");
            layout.WindowWidth = Number(row, "WindowWidth", layout.WindowWidth);
            layout.WindowHeight = Number(row, "WindowHeight", layout.WindowHeight);
            layout.Maximized = Flag(row, "Maximized", false);
            layout.NavWidth = Number(row, "NavWidth", layout.NavWidth);
            layout.BrowserSplitWidth = Number(row, "BrowserSplitWidth", 0);
            layout.MapSplitHeight = Number(row, "MapSplitHeight", 0);
            layout.GridLayout = Flag(row, "GridLayout", false);
            layout.ModelThumbnailSize = Math.Max(0, Math.Min(3, Number(row, "ModelThumbnailSize", 0)));
            layout.DetailsOpen = Flag(row, "DetailsOpen", false);
            layout.NavCollapsed = Flag(row, "NavCollapsed", false);
            layout.InspectorCollapsed = Flag(row, "InspectorCollapsed", false);
            layout.PreviewExpanded = Flag(row, "PreviewExpanded", false);
            layout.Section = Text(row, "Section", layout.Section);
            layout.AssetId = Text(row, "AssetId", "");
            object queries;
            if (row.TryGetValue("Queries", out queries))
            {
                Dictionary<string, object> saved = queries as Dictionary<string, object>;
                if (saved != null)
                    foreach (KeyValuePair<string, object> entry in saved)
                        if (entry.Value != null) layout.Queries[entry.Key] = Convert.ToString(entry.Value, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception error)
        {
            // Fail closed: the window opens with its default layout, and the status area reports why.
            layout = new DqixShellLayout { LastError = error.Message };
        }
        return layout;
    }

    /// <summary>Writes the layout beside the theme preference. Returns false and keeps the old file on failure.</summary>
    public bool Save(string directory)
    {
        if (String.IsNullOrWhiteSpace(directory)) { LastError = "No layout directory was supplied."; return false; }
        string path = Path.Combine(Path.GetFullPath(directory), FileNameOnly);
        string pending = Path.Combine(Path.GetDirectoryName(path), "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            NoLinks(path);
            byte[] bytes = Utf8.GetBytes(Serialise());
            if (bytes.Length > MaxBytes) throw new InvalidDataException("The shell layout is overlong.");
            using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            Publish(pending, path);
            LastError = null;
            return true;
        }
        catch (Exception error)
        {
            LastError = error.Message;
            return false;
        }
        finally
        {
            try { if (File.Exists(pending)) File.Delete(pending); } catch (Exception) { }
        }
    }

    private string Serialise()
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"SchemaVersion\":").Append(SchemaVersionNumber.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"WindowWidth\":").Append(Math.Max(0, WindowWidth).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"WindowHeight\":").Append(Math.Max(0, WindowHeight).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Maximized\":").Append(Maximized ? "true" : "false");
        text.Append(",\"NavWidth\":").Append(Math.Max(0, NavWidth).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"BrowserSplitWidth\":").Append(Math.Max(0, BrowserSplitWidth).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"MapSplitHeight\":").Append(Math.Max(0, MapSplitHeight).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"GridLayout\":").Append(GridLayout ? "true" : "false");
        text.Append(",\"ModelThumbnailSize\":").Append(Math.Max(0, Math.Min(3, ModelThumbnailSize)).ToString(CultureInfo.InvariantCulture));
        text.Append(",\"DetailsOpen\":").Append(DetailsOpen ? "true" : "false");
        text.Append(",\"NavCollapsed\":").Append(NavCollapsed ? "true" : "false");
        text.Append(",\"InspectorCollapsed\":").Append(InspectorCollapsed ? "true" : "false");
        text.Append(",\"PreviewExpanded\":").Append(PreviewExpanded ? "true" : "false");
        text.Append(",\"Section\":").Append(Quote(Section));
        text.Append(",\"AssetId\":").Append(Quote(AssetId));
        text.Append(",\"Queries\":{");
        bool first = true;
        foreach (KeyValuePair<string, string> entry in Queries)
        {
            if (String.IsNullOrEmpty(entry.Value)) continue;
            if (!first) text.Append(',');
            text.Append(Quote(entry.Key)).Append(':').Append(Quote(entry.Value));
            first = false;
        }
        text.Append("}}");
        return text.ToString();
    }

    // A JSON string literal. The layout holds section names, searches and one asset id: no path,
    // so escaping is all this needs and no serializer can widen the surface.
    private static string Quote(string value)
    {
        StringBuilder text = new StringBuilder("\"");
        foreach (char character in value ?? "")
        {
            switch (character)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (character < ' ') text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(character);
                    break;
            }
        }
        return text.Append('"').ToString();
    }

    private static int Number(Dictionary<string, object> row, string name, int fallback)
    {
        object value;
        int number;
        if (row.TryGetValue(name, out value) && value is int) return (int)value;
        if (value != null && Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return number;
        return fallback;
    }

    private static bool Flag(Dictionary<string, object> row, string name, bool fallback)
    {
        object value;
        if (!row.TryGetValue(name, out value) || value == null) return fallback;
        if (value is bool) return (bool)value;
        bool flag;
        return Boolean.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out flag) ? flag : fallback;
    }

    private static string Text(Dictionary<string, object> row, string name, string fallback)
    {
        object value;
        if (!row.TryGetValue(name, out value) || value == null) return fallback;
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static void NoLinks(string path)
    {
        for (string current = Path.GetFullPath(path); !String.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("The shell layout cannot be stored through a reparse point: " + current); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    // Same publish rule as the theme store: a scanner holding the destination must not lose the
    // layout or the previous file.
    private static void Publish(string pending, string path)
    {
        for (int attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Replace(pending, path, null); else File.Move(pending, path);
                return;
            }
            catch (IOException) { if (attempt == 10) break; }
            catch (UnauthorizedAccessException) { if (attempt == 10) break; }
            System.Threading.Thread.Sleep(25 * attempt);
        }
        if (File.Exists(path)) File.Delete(path);
        File.Move(pending, path);
    }
}
