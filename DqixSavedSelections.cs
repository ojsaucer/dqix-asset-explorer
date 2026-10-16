using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// <summary>
/// Private, versioned selection storage. Names are exact, case-sensitive Unicode
/// strings (no normalization); IDs and names are returned in ordinal order.
/// Load validates the entire group before returning, and never edits UI picks.
/// The directory is dedicated to this service, not a manifest or native tree.
/// </summary>
public sealed class DqixSavedSelections
{
    private const int MaxBytes = 8 * 1024 * 1024, MaxAssets = 100000;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Regex Hash = new Regex("\\A[0-9a-fA-F]{64}\\z");
    private static readonly Regex FileName = new Regex("\\A([0-9a-f]{64})(?:\\.([0-9a-f]{32})\\.bak)?\\.json\\z");
    private readonly string directory;
    private readonly HashSet<string> protectedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> canonical = new Dictionary<string, Entry>(StringComparer.Ordinal);
    public string SelectionDirectory { get { return directory; } }

    private sealed class Entry
    {
        public string Id, PixelHash;
        public int Width, Height;
    }
    private sealed class Group
    {
        public string Name;
        public List<Entry> Assets = new List<Entry>();
    }

    public DqixSavedSelections(DqixViewerLibrary library, string directory)
        : this(library, directory, System.Threading.CancellationToken.None) { }

    public DqixSavedSelections(DqixViewerLibrary library, string directory, System.Threading.CancellationToken cancellation)
    {
        if (library == null) throw new ArgumentNullException("library");
        if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Saved-selection directory is empty.", "directory");
        this.directory = Path.GetFullPath(directory).TrimEnd('\\');
        if (this.directory.Length < 3 || this.directory.StartsWith("\\\\", StringComparison.Ordinal))
            throw new IOException("Saved selections require a dedicated local directory.");
        Protect(library.ManifestDirectory);
        foreach (DqixViewerAsset item in library.Items)
        {
            cancellation.ThrowIfCancellationRequested();
            ValidateText(item.Id, "canonical ID", 256);
            string hash = item.PixelHash;
            if (!Hash.IsMatch(hash) || item.Width <= 0 || item.Height <= 0)
                throw new InvalidDataException("Invalid canonical identity: " + item.Id);
            canonical.Add(item.Id, new Entry { Id = item.Id, PixelHash = hash, Width = item.Width, Height = item.Height });
        }
        foreach (string root in library.ProtectedDirectories) Protect(root);
        // Snapshot all trusted roots, including native sibling trees not in this cohort.
        for (string p = Path.GetFullPath(library.ManifestDirectory); !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            string name = Path.GetFileName(p);
            if (ProtectedName(name)) protectedRoots.Add(p);
            if (Inside(this.directory, p))
            {
                string relative = this.directory.Substring(p.TrimEnd('\\').Length).TrimStart('\\');
                foreach (string part in relative.Split('\\'))
                    if (ProtectedName(part)) throw new IOException("Saved-selection directory is inside a protected native/library tree.");
            }
        }
        CheckDirectory();
        Directory.CreateDirectory(this.directory);
        CheckDirectory();
    }

    private static bool ProtectedName(string name)
    {
        return (name.StartsWith("TEXTURE_", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".work", StringComparison.OrdinalIgnoreCase)) ||
            name.Equals("UNPACKED", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("native", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("sources", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("library", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("manifests", StringComparison.OrdinalIgnoreCase);
    }

    private void Protect(string root)
    {
        root = Path.GetFullPath(root).TrimEnd('\\');
        protectedRoots.Add(root);
        for (string p = root; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            string name = Path.GetFileName(p);
            if (ProtectedName(name)) protectedRoots.Add(p);
            if (name.Equals("textures", StringComparison.OrdinalIgnoreCase))
                protectedRoots.Add(Path.GetDirectoryName(p));
        }
    }

    private static bool Inside(string path, string root)
    {
        return path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static void NoLinks(string path)
    {
        for (string p = path; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(p); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse-point paths are not allowed for saved selections: " + p);
        }
    }

    private void CheckDirectory()
    {
        NoLinks(directory);
        foreach (string root in protectedRoots)
            if (Inside(directory, root) || Inside(root, directory))
                throw new IOException("Saved-selection directory overlaps a protected source/library/manifest tree: " + root);
        for (string p = directory; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            foreach (string name in new string[] { "assets.csv", "occurrences.csv", "verification.json", "export-report.json" })
                if (File.Exists(Path.Combine(p, name)))
                    throw new IOException("Saved selections cannot be stored inside a verified manifest/export directory: " + p);
    }

    private FileStream Lock()
    {
        CheckDirectory();
        string path = Path.Combine(directory, ".saved-selections.lock");
        NoLinks(path);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("Saved-selection store is busy, unavailable, or locked by another operation: " + directory, ex); }
    }

    private static void ValidateText(string value, string label, int maximum)
    {
        if (String.IsNullOrWhiteSpace(value) || value.Length > maximum || value != value.Trim())
            throw new ArgumentException("Invalid " + label + ": use 1-" + maximum + " characters without surrounding whitespace.");
        for (int i = 0; i < value.Length; i++)
        {
            if (Char.IsControl(value[i])) throw new ArgumentException("Invalid " + label + ": control characters are not allowed.");
            if (Char.IsHighSurrogate(value[i]))
            {
                if (++i >= value.Length || !Char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid Unicode in " + label + ".");
            }
            else if (Char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid Unicode in " + label + ".");
        }
    }

    private static string NameHash(string name)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(name))).Replace("-", "").ToLowerInvariant();
    }

    private string GroupPath(string name) { return Path.Combine(directory, NameHash(name) + ".json"); }

    private static JavaScriptSerializer Serializer()
    {
        return new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 12 };
    }

    private static string Encode(Group group)
    {
        JavaScriptSerializer serializer = Serializer();
        StringBuilder b = new StringBuilder("{\"SchemaVersion\":1,\"Name\":").Append(serializer.Serialize(group.Name)).Append(",\"Assets\":[");
        for (int i = 0; i < group.Assets.Count; i++)
        {
            Entry e = group.Assets[i];
            if (i != 0) b.Append(',');
            b.Append("{\"AssetId\":").Append(serializer.Serialize(e.Id))
                .Append(",\"PixelHash\":").Append(serializer.Serialize(e.PixelHash))
                .Append(",\"Width\":").Append(e.Width.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"Height\":").Append(e.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('}');
        }
        return b.Append("]}").ToString();
    }

    private static Dictionary<string, object> Object(object value, params string[] keys)
    {
        Dictionary<string, object> obj = value as Dictionary<string, object>;
        if (obj == null || obj.Count != keys.Length) throw new InvalidDataException("Invalid saved-selection object schema.");
        foreach (string key in keys)
            if (!obj.ContainsKey(key)) throw new InvalidDataException("Missing saved-selection field: " + key);
        return obj;
    }

    private Group Read(string path)
    {
        NoLinks(path);
        try
        {
            byte[] bytes;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length == 0 || stream.Length > MaxBytes) throw new InvalidDataException("Saved-selection file is empty or overlong.");
                bytes = new byte[(int)stream.Length];
                int offset = 0, n;
                while (offset < bytes.Length && (n = stream.Read(bytes, offset, bytes.Length - offset)) != 0) offset += n;
                if (offset != bytes.Length) throw new EndOfStreamException("Saved-selection file changed during reading.");
            }
            string text = Utf8.GetString(bytes);
            Dictionary<string, object> obj = Object(Serializer().DeserializeObject(text), "SchemaVersion", "Name", "Assets");
            if (!(obj["SchemaVersion"] is int) || (int)obj["SchemaVersion"] != 1)
                throw new InvalidDataException("Unsupported saved-selection schema version.");
            Group group = new Group { Name = obj["Name"] as string };
            ValidateText(group.Name, "saved-selection name", 256);
            Match filename = FileName.Match(Path.GetFileName(path));
            if (!filename.Success || filename.Groups[1].Value != NameHash(group.Name))
                throw new InvalidDataException("Saved-selection filename does not match its exact display name.");
            object[] entries = obj["Assets"] as object[];
            if (entries == null || entries.Length == 0 || entries.Length > MaxAssets)
                throw new InvalidDataException("Saved selection has an invalid asset count.");
            string previous = null;
            foreach (object value in entries)
            {
                Dictionary<string, object> item = Object(value, "AssetId", "PixelHash", "Width", "Height");
                Entry entry = new Entry { Id = item["AssetId"] as string, PixelHash = item["PixelHash"] as string };
                ValidateText(entry.Id, "asset ID", 256);
                if (entry.PixelHash == null || !Hash.IsMatch(entry.PixelHash) ||
                    !(item["Width"] is int) || !(item["Height"] is int))
                    throw new InvalidDataException("Invalid saved asset hash or dimensions.");
                entry.Width = (int)item["Width"]; entry.Height = (int)item["Height"];
                if (entry.Width <= 0 || entry.Height <= 0 || (previous != null && StringComparer.Ordinal.Compare(previous, entry.Id) >= 0))
                    throw new InvalidDataException("Saved asset dimensions or canonical ordering/deduplication are invalid.");
                previous = entry.Id; group.Assets.Add(entry);
            }
            // Only our canonical JSON is accepted: this also rejects duplicate keys,
            // trailing content, ambiguous numbers and silently ignored parser fields.
            if (text != Encode(group)) throw new InvalidDataException("Saved-selection JSON is not canonical or contains ambiguous/corrupt data.");
            return group;
        }
        catch (Exception ex)
        {
            if (ex is IOException) throw;
            throw new InvalidDataException("Malformed saved selection '" + path + "': " + ex.Message, ex);
        }
    }

    private Dictionary<string, Group> Scan()
    {
        Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.Ordinal);
        foreach (string path in Directory.GetFileSystemEntries(directory))
        {
            NoLinks(path);
            string file = Path.GetFileName(path);
            if (file == ".saved-selections.lock") continue;
            Match match = FileName.Match(file);
            if (!match.Success || Directory.Exists(path)) throw new InvalidDataException("Unexpected file in dedicated saved-selection store: " + path);
            Group group = Read(path);
            if (!match.Groups[2].Success) groups.Add(group.Name, group);
        }
        return groups;
    }

    public string[] Names()
    {
        using (Lock())
        {
            Dictionary<string, Group> groups = Scan();
            string[] names = new string[groups.Count]; groups.Keys.CopyTo(names, 0);
            Array.Sort(names, StringComparer.Ordinal); return names;
        }
    }

    public void Save(string name, string[] assetIds, bool overwrite)
    {
        ValidateText(name, "saved-selection name", 256);
        if (assetIds == null || assetIds.Length == 0 || assetIds.Length > MaxAssets)
            throw new ArgumentException("Save requires 1-" + MaxAssets + " canonical asset IDs.", "assetIds");
        Group group = new Group { Name = name };
        SortedSet<string> ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string id in assetIds)
        {
            ValidateText(id, "asset ID", 256);
            Entry entry;
            if (!canonical.TryGetValue(id, out entry)) throw new InvalidDataException("Unknown canonical asset ID: " + id);
            ids.Add(id);
        }
        foreach (string id in ids) group.Assets.Add(canonical[id]);
        byte[] bytes = Utf8.GetBytes(Encode(group));
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Saved selection exceeds the size limit.");
        using (Lock())
        {
            Dictionary<string, Group> groups = Scan();
            string target = GroupPath(name);
            bool exists = groups.ContainsKey(name);
            if (exists && !overwrite) throw new IOException("Saved selection already exists; explicit overwrite approval is required: " + name);
            string pending = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
            try
            {
                NoLinks(target);
                using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                CheckDirectory(); NoLinks(target); NoLinks(pending);
                if (exists)
                {
                    string backup = Path.Combine(directory, NameHash(name) + "." + Guid.NewGuid().ToString("N") + ".bak.json");
                    // Never fall back to delete-and-move: failed atomic replacement
                    // leaves the old group intact and propagates to the caller.
                    File.Replace(pending, target, backup);
                }
                else File.Move(pending, target);
            }
            finally
            {
                // Only remove the uniquely owned staging file, never other groups.
                NoLinks(pending);
                if (File.Exists(pending)) File.Delete(pending);
            }
        }
    }

    public string[] Load(string name)
    {
        ValidateText(name, "saved-selection name", 256);
        using (Lock())
        {
            Group group;
            if (!Scan().TryGetValue(name, out group)) throw new FileNotFoundException("Saved selection does not exist: " + name, GroupPath(name));
            string[] ids = new string[group.Assets.Count];
            for (int i = 0; i < group.Assets.Count; i++)
            {
                Entry saved = group.Assets[i], current;
                if (!canonical.TryGetValue(saved.Id, out current))
                    throw new InvalidDataException("Saved selection references a missing canonical ID: " + saved.Id);
                if (saved.PixelHash != current.PixelHash || saved.Width != current.Width || saved.Height != current.Height)
                    throw new InvalidDataException("Saved selection references a stale canonical identity: " + saved.Id);
                ids[i] = saved.Id;
            }
            return ids;
        }
    }
}
