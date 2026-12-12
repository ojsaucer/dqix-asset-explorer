using System;
using Dqix.Data;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public sealed class DqixTextureExportResult
{
    public string OutputDirectory { get; internal set; }
    public int AssetCount { get; internal set; }
    public int OccurrenceCount { get; internal set; }
}

public static class DqixTextureExport
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    public static string NativeRgbaHash(Bitmap image)
    {
        byte[] bytes = new byte[checked(image.Width * image.Height * 4)];
        int p = 0;
        for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++)
        {
            Color color = image.GetPixel(x, y);
            bytes[p++] = color.R; bytes[p++] = color.G; bytes[p++] = color.B; bytes[p++] = color.A;
        }
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    // The source-bound caller supplies a freshly composed native bitmap, never a display screenshot.
    internal static string ExportAssembled(Bitmap image, Dictionary<string, object> composition,
        DqixRow[] occurrences, DqixRow[] completeProtectionScope, string manifestDirectory,
        string workspace, string outputParent, Action verifyInputs)
    {
        if (image == null || verifyInputs == null) throw new ArgumentNullException("Native image and input verifier are required.");
        string directory = Path.GetFullPath(manifestDirectory), root = Path.GetFullPath(workspace), parent = Path.GetFullPath(outputParent);
        if (parent.StartsWith("\\\\") || Inside(root, parent)) throw new IOException("Assembled export overlaps workspace/helpers or is not a local destination.");
        foreach (string name in new[] { "UNPACKED", "FONT_MASK_LIBRARY", "TEXTURE_LIBRARY", "TEXTURE_LIBRARY_V2.work", "VIEWER_USER_DATA" })
        {
            string protectedRoot = Path.Combine(root, name);
            if (Inside(parent, protectedRoot) || Inside(protectedRoot, parent)) throw new IOException("Assembled export overlaps protected inputs/owner state.");
        }
        var work = new Dictionary<string, int>(); work["ProtectedDirectoryChecks"] = 0;
        Protect(parent, directory, new DqixRow[][] { occurrences, completeProtectionScope }, null, work);
        if (File.Exists(Path.Combine(parent, "assembled-export.json")) || File.Exists(Path.Combine(parent, "INCOMPLETE.txt")))
            throw new IOException("Assembled export requires a separate destination, not an existing export.");
        foreach (string file in Directory.GetFiles(parent))
            if (String.Equals(Path.GetExtension(file), ".cs", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetExtension(file), ".ps1", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetExtension(file), ".nds", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Assembled export destination contains protected helpers/original ROM.");
        var identities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixRow row in occurrences) Source(Row(row), directory, identities, null);
        verifyInputs();
        string rgba = NativeRgbaHash(image);
        string output = Path.Combine(parent, "assembled-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(output);
        string marker = Path.Combine(output, "INCOMPLETE.txt"); File.WriteAllText(marker, "Assembled export incomplete; do not use.");
        string png = Path.Combine(output, "current.png");
        image.Save(png, ImageFormat.Png);
        using (var reloaded = new Bitmap(png))
            if (reloaded.Width != image.Width || reloaded.Height != image.Height || NativeRgbaHash(reloaded) != rgba)
                throw new InvalidDataException("Assembled PNG native dimensions/RGBA changed.");
        foreach (var pair in identities) CheckHash(pair.Key, pair.Value, "Trusted source");
        verifyInputs();
        var report = new Dictionary<string, object> {
            { "SchemaVersion", 1 }, { "Kind", "source-bound-native-assembled-png" }, { "Composition", composition },
            { "OutputPng", "current.png" }, { "Width", image.Width }, { "Height", image.Height },
            { "RgbaSHA256", rgba }, { "PngSHA256", Hash(png) }, { "NativeReplacementReady", false },
            { "DisplayBackgroundIncluded", false }, { "DisplayZoomIncluded", false }
        };
        var rows = new List<Dictionary<string, string>>(); foreach (DqixRow row in occurrences) rows.Add(Row(row));
        report["SourceOccurrences"] = rows;
        string metadata = Path.Combine(output, "assembled-export.json"); WriteJson(metadata, report);
        WriteJson(Path.Combine(output, "verification.json"), new Dictionary<string, object> {
            { "Status", "verified-native-assembled-png-and-bound-source-metadata" }, { "Pngs", 1 },
            { "MetadataSHA256", Hash(metadata) }, { "PngSHA256", Hash(png) }, { "SourceHashes", identities }
        });
        verifyInputs(); File.Delete(marker); return output;
    }

    private static string Full(string path, string directory)
    {
        return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(directory, path));
    }

    private static bool Inside(string path, string root)
    {
        root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return String.Equals(path.TrimEnd('\\', '/'), root, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void NoLinks(string path)
    {
        for (string p = path; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if ((Directory.Exists(p) || File.Exists(p)) &&
                (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse-point paths are not allowed for exact-copy export: " + p);
    }

    private static Dictionary<string, string> Row(DqixRow row)
    {
        if (row == null) throw new ArgumentException("Manifest contains a null row.");
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object> pair in row)
            result.Add(pair.Key, pair.Value == null ? "" : Text(pair.Value));
        return result;
    }

    private static string Field(DqixRow row, string field)
    {
        if (row == null) throw new ArgumentException("Manifest contains a null row.");
        object value = row.Value(field);
        if (value == null) return "";
        return value as string ?? Text(value);
    }

    // The text PowerShell produced for a value: invariant culture, "True" for booleans.
    private static string Text(object value)
    {
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static string Field(Dictionary<string, string> row, string field)
    {
        string value;
        return row.TryGetValue(field, out value) ? value : "";
    }

    private static string Hash(string path, Func<bool> requested = null)
    {
        using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] buffer = new byte[65536];
            int count;
            while ((count = file.Read(buffer, 0, buffer.Length)) != 0)
            {
                Cancel(requested);
                sha.TransformBlock(buffer, 0, count, buffer, 0);
            }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
    }

    private static void CheckHash(string path, string expected, string label, Func<bool> requested = null)
    {
        if (!File.Exists(path)) throw new FileNotFoundException(label + " is missing: " + path, path);
        NoLinks(path);
        if (!String.Equals(Hash(path, requested), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(label + " changed or is stale: " + path);
    }

    private static void Cancel(Func<bool> requested)
    {
        if (requested != null && requested()) throw new OperationCanceledException("Texture selection export cancelled.");
    }

    private static void Pixels(Dictionary<string, string> row, DqixTexturePixels pixels, bool required)
    {
        int width, height;
        string hash = Field(row, "PixelHash");
        if ((required || Field(row, "Width") != "") &&
            (!Int32.TryParse(Field(row, "Width"), out width) || width != pixels.Width))
            throw new InvalidDataException("Stale decoded width for asset " + Field(row, "AssetId"));
        if ((required || Field(row, "Height") != "") &&
            (!Int32.TryParse(Field(row, "Height"), out height) || height != pixels.Height))
            throw new InvalidDataException("Stale decoded height for asset " + Field(row, "AssetId"));
        if ((required || hash != "") && !String.Equals(hash, pixels.Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Stale decoded pixel hash for asset " + Field(row, "AssetId"));
    }

    private static void Source(Dictionary<string, string> row, string directory, Dictionary<string, string> identities,
        Func<bool> requested)
    {
        string path = Field(row, "SourcePath"), expected = Field(row, "SourceSHA256");
        if (path == "")
        {
            if (expected != "") throw new InvalidDataException("SourceSHA256 has no SourcePath for " + Field(row, "AssetId"));
            return;
        }
        path = Full(path, directory);
        string actual;
        // Validate every row's expected identity against one snapshot per source;
        // the final rehash detects changes since that snapshot.
        if (!identities.TryGetValue(path, out actual))
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Trusted source is missing: " + path, path);
            NoLinks(path);
            actual = Hash(path, requested);
            identities.Add(path, actual);
        }
        if (expected != "" && !String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Trusted source changed or is stale: " + path);
    }

    private static void Protect(string parent, string directory, DqixRow[][] batches,
        Func<bool> requested, Dictionary<string, int> work)
    {
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Output parent must be an existing directory: " + parent);
        NoLinks(parent);
        if (File.Exists(Path.Combine(parent, "export-report.json")) ||
            File.Exists(Path.Combine(parent, "verification.json")) ||
            File.Exists(Path.Combine(parent, "assets.csv")) ||
            File.Exists(Path.Combine(parent, "occurrences.csv")))
            throw new IOException("Output parent is an existing export or protected manifest destination: " + parent);
        if (Inside(parent, directory)) throw new IOException("Output parent is inside the trusted manifest/library directory.");
        HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ancestors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> pathRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string[] fields = { "SourcePath", "ImagePath", "Path", "CanonicalPath", "PalettePath" };
        foreach (DqixRow[] rows in batches)
        foreach (DqixRow row in rows)
        {
            Cancel(requested);
            foreach (string field in fields)
            {
                string value = Field(row, field);
                if (value == "") continue;
                string protectedRoot;
                if (!pathRoots.TryGetValue(value, out protectedRoot))
                {
                    protectedRoot = Path.GetDirectoryName(Full(value, directory));
                    pathRoots.Add(value, protectedRoot);
                }
                if (!roots.Add(protectedRoot)) continue;
                work["ProtectedDirectoryChecks"]++;
                if (Inside(parent, protectedRoot))
                    throw new IOException("Output parent is inside a protected source/library directory: " + protectedRoot);
                // Protect the complete texture tree, not just the selected category.
                for (string p = protectedRoot; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
                {
                    Cancel(requested);
                    if (!ancestors.Add(p)) break;
                    string name = Path.GetFileName(p);
                    if (name.Equals("textures", StringComparison.OrdinalIgnoreCase))
                    {
                        string library = Path.GetDirectoryName(p);
                        if (Inside(parent, library)) throw new IOException("Output parent is inside a protected texture library: " + library);
                    }
                    if (name.StartsWith("TEXTURE_", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("UNPACKED", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("native", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("sources", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("library", StringComparison.OrdinalIgnoreCase))
                        if (Inside(parent, p)) throw new IOException("Output parent is inside a protected native/source/library directory: " + p);
                }
            }
        }
        // Also protect sibling native trees that are not represented in this selection.
        for (string p = directory; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            Cancel(requested);
            string candidate = parent;
            if (!Inside(candidate, p)) continue;
            string relative = candidate.Substring(p.TrimEnd('\\', '/').Length).TrimStart('\\', '/');
            string first = relative.Split('\\', '/')[0];
            if (first.StartsWith("TEXTURE_", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("UNPACKED", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("native", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("sources", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("library", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Output parent is inside a protected native/source/library tree: " + parent);
        }
    }

    private static string Quote(string value)
    {
        StringBuilder b = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }

    private static string Json(object value, Func<bool> requested = null)
    {
        if (value == null) return "null";
        if (value is string) return Quote((string)value);
        if (value is bool) return (bool)value ? "true" : "false";
        IDictionary dictionary = value as IDictionary;
        StringBuilder b = new StringBuilder();
        if (dictionary != null)
        {
            b.Append('{');
            foreach (DictionaryEntry pair in dictionary)
            {
                Cancel(requested);
                if (b.Length > 1) b.Append(',');
                b.Append(Quote((string)pair.Key)).Append(':').Append(Json(pair.Value, requested));
            }
            return b.Append('}').ToString();
        }
        IEnumerable sequence = value as IEnumerable;
        if (sequence != null)
        {
            b.Append('[');
            foreach (object item in sequence) { Cancel(requested); if (b.Length > 1) b.Append(','); b.Append(Json(item, requested)); }
            return b.Append(']').ToString();
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static void WriteJson(string path, object value, Func<bool> requested = null)
    {
        File.WriteAllText(path, Json(value, requested) + Environment.NewLine, Utf8);
    }

    private static void WriteRows(string directory, string name, List<Dictionary<string, string>> rows, Func<bool> requested)
    {
        List<string> columns = new List<string>();
        HashSet<string> seenColumns = new HashSet<string>(StringComparer.Ordinal);
        foreach (Dictionary<string, string> row in rows)
        {
            Cancel(requested);
            foreach (string column in row.Keys) if (seenColumns.Add(column)) columns.Add(column);
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, name + ".csv"), false, Utf8))
        {
            writer.WriteLine(CsvLine(columns));
            foreach (Dictionary<string, string> row in rows)
            {
                Cancel(requested);
                List<string> values = new List<string>();
                foreach (string column in columns) values.Add(Field(row, column));
                writer.WriteLine(CsvLine(values));
            }
        }
        WriteJson(Path.Combine(directory, name + ".json"), rows, requested);
    }

    private static string CsvLine(List<string> values)
    {
        List<string> escaped = new List<string>();
        foreach (string value in values) escaped.Add("\"" + value.Replace("\"", "\"\"") + "\"");
        return String.Join(",", escaped.ToArray());
    }

    public static DqixTextureExportResult Export(DqixRow[] assets, DqixRow[] occurrences,
        string manifestDirectory, string[] selectedAssetIds, string outputParent,
        Action<int, int, string> progress, Func<bool> cancellationRequested)
    {
        return ExportCore(assets, occurrences, manifestDirectory, selectedAssetIds, outputParent, progress, cancellationRequested, null);
    }

    public static DqixTextureExportResult ExportScoped(DqixRow[] assets, DqixRow[] occurrences,
        string manifestDirectory, string[] selectedAssetIds, string outputParent,
        Action<int, int, string> progress, Func<bool> cancellationRequested, DqixRow[] completeProtectionScope)
    {
        if (completeProtectionScope == null) throw new ArgumentNullException("completeProtectionScope");
        return ExportCore(assets, occurrences, manifestDirectory, selectedAssetIds, outputParent, progress, cancellationRequested, completeProtectionScope);
    }

    private static DqixTextureExportResult ExportCore(DqixRow[] assets, DqixRow[] occurrences,
        string manifestDirectory, string[] selectedAssetIds, string outputParent,
        Action<int, int, string> progress, Func<bool> cancellationRequested, DqixRow[] protection)
    {
        if (assets == null || occurrences == null || selectedAssetIds == null)
            throw new ArgumentNullException("Manifest arrays and selectedAssetIds must not be null.");
        if (String.IsNullOrWhiteSpace(manifestDirectory) || String.IsNullOrWhiteSpace(outputParent))
            throw new ArgumentException("Manifest directory and output parent are required.");
        string directory = Path.GetFullPath(manifestDirectory), parent = Path.GetFullPath(outputParent);
        Dictionary<string, int> work = new Dictionary<string, int>();
        work["ProtectedDirectoryChecks"] = 0;
        work["OccurrenceIndexRows"] = 0;
        work["SelectedOccurrenceRows"] = 0;
        work["SourceValidationHashes"] = 0;
        work["SourceVerificationHashes"] = 0;
        work["AssetRowsMaterialized"] = 0;
        work["OccurrenceRowsMaterialized"] = 0;
        Protect(parent, directory, protection == null ? new DqixRow[][] { assets, occurrences } :
            new DqixRow[][] { assets, occurrences, protection }, cancellationRequested, work);
        string output = Path.Combine(parent, "DqixTextureSelection_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) +
            "_" + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        Directory.CreateDirectory(output);
        string reportPath = Path.Combine(output, "export-report.json");
        using (FileStream reservation = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        Dictionary<string, object> report = new Dictionary<string, object>();
        report["Completed"] = false;
        report["Status"] = "incomplete";
        report["OutputDirectory"] = output;
        Dictionary<string, string> inputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        report["ManifestSHA256"] = inputs;
        report["Work"] = work;
        WriteJson(reportPath, report);
        try
        {
            foreach (string name in new string[] { "assets.csv", "occurrences.csv" })
            {
                Cancel(cancellationRequested);
                string path = Path.Combine(directory, name);
                NoLinks(path);
                inputs[name] = Hash(path, cancellationRequested);
            }
            WriteJson(reportPath, report);
            Cancel(cancellationRequested);
            Dictionary<string, DqixRow> byId = new Dictionary<string, DqixRow>(StringComparer.Ordinal);
            foreach (DqixRow row in assets)
            {
                Cancel(cancellationRequested);
                string id = Field(row, "AssetId");
                if (id == "" || byId.ContainsKey(id)) throw new InvalidDataException("Empty or duplicate manifest AssetId: " + id);
                byId.Add(id, row);
            }
            HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in selectedAssetIds)
            {
                Cancel(cancellationRequested);
                if (String.IsNullOrWhiteSpace(id) || !byId.ContainsKey(id))
                    throw new ArgumentException("Unknown or invalid selected AssetId: " + (id ?? "<null>"));
                selected.Add(id);
            }
            if (selected.Count == 0) throw new ArgumentException("Select at least one AssetId.");
            Dictionary<string, List<Dictionary<string, string>>> occurrencesById =
                new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
            foreach (DqixRow row in occurrences)
            {
                Cancel(cancellationRequested);
                string id = Field(row, "AssetId");
                if (id == "" || !byId.ContainsKey(id))
                    throw new InvalidDataException("Unknown or empty occurrence AssetId: " + id);
                work["OccurrenceIndexRows"]++;
                if (!selected.Contains(id)) continue;
                List<Dictionary<string, string>> list;
                if (!occurrencesById.TryGetValue(id, out list))
                {
                    list = new List<Dictionary<string, string>>();
                    occurrencesById.Add(id, list);
                }
                list.Add(Row(row));
                work["OccurrenceRowsMaterialized"]++;
            }
            List<string> ids = new List<string>(selected);
            ids.Sort(StringComparer.Ordinal);
            List<Dictionary<string, string>> exportedAssets = new List<Dictionary<string, string>>();
            List<Dictionary<string, string>> exportedOccurrences = new List<Dictionary<string, string>>();
            Dictionary<string, string> sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> pngInputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> pngOutputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, object>> verification = new List<Dictionary<string, object>>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(Path.Combine(output, "textures"));
            foreach (string id in ids)
            {
                Cancel(cancellationRequested);
                Dictionary<string, string> asset = Row(byId[id]);
                work["AssetRowsMaterialized"]++;
                List<Dictionary<string, string>> assetOccurrences;
                if (!occurrencesById.TryGetValue(id, out assetOccurrences) || assetOccurrences.Count == 0)
                    throw new InvalidDataException("Selected asset has no source occurrences: " + id);
                int expectedCount;
                string manifestCount = Field(asset, "OccurrenceCount");
                if (manifestCount != "" && (!Int32.TryParse(manifestCount, out expectedCount) ||
                    expectedCount != assetOccurrences.Count))
                    throw new InvalidDataException("Stale occurrence count for selected asset: " + id);
                string original = Field(asset, "Path");
                if (original == "") original = Field(asset, "CanonicalPath");
                if (original == "") throw new InvalidDataException("Asset has no canonical PNG path: " + id);
                original = Full(original, directory);
                if (!String.Equals(Path.GetExtension(original), ".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Canonical asset is not a PNG: " + id);
                if (!File.Exists(original)) throw new FileNotFoundException("Canonical PNG is missing: " + original, original);
                NoLinks(original);
                Source(asset, directory, sources, cancellationRequested);
                DqixTexturePixels pixels = DqixTextureCatalog.Read(original);
                Pixels(asset, pixels, true);
                string bytes = Hash(original, cancellationRequested);
                pngInputs[original] = bytes;
                string stem = DqixTextureCatalog.SafeStem(Field(asset, "Category")) + "_" +
                    DqixTextureCatalog.SafeStem(id) + "_" + DqixTextureCatalog.SafeStem(Field(asset, "SourceTexture"));
                string filename = stem + ".png";
                int suffix = 1;
                while (!names.Add(filename)) filename = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture) + ".png";
                string portable = "textures/" + filename, destination = Path.Combine(output, "textures", filename);
                File.Copy(original, destination, false);
                CheckHash(destination, bytes, "Copied PNG bytes", cancellationRequested);
                pngOutputs.Add(destination, bytes);
                DqixTexturePixels copied = DqixTextureCatalog.Read(destination);
                Pixels(asset, copied, true);
                if (!DqixTextureCatalog.Equal(pixels, copied)) throw new InvalidDataException("Copied PNG pixels differ: " + id);
                Dictionary<string, string> exported = new Dictionary<string, string>(asset, StringComparer.Ordinal);
                exported["Path"] = portable;
                exported["CanonicalPath"] = portable;
                exportedAssets.Add(exported);
                int count = 0;
                foreach (Dictionary<string, string> occurrence in assetOccurrences)
                {
                    Cancel(cancellationRequested);
                    work["SelectedOccurrenceRows"]++;
                    Source(occurrence, directory, sources, cancellationRequested);
                    Pixels(occurrence, pixels, false);
                    Dictionary<string, string> copy = new Dictionary<string, string>(occurrence, StringComparer.Ordinal);
                    copy["CanonicalPath"] = portable;
                    if (copy.ContainsKey("Path")) copy["Path"] = portable;
                    exportedOccurrences.Add(copy);
                    count++;
                }
                if (count == 0) throw new InvalidDataException("Selected asset has no source occurrences: " + id);
                exported["OccurrenceCount"] = count.ToString(CultureInfo.InvariantCulture);
                Dictionary<string, object> proof = new Dictionary<string, object>();
                proof["AssetId"] = id; proof["CanonicalPath"] = portable;
                proof["PNG_SHA256"] = bytes; proof["PixelHash"] = copied.Hash;
                proof["Width"] = copied.Width; proof["Height"] = copied.Height;
                proof["OccurrenceCount"] = count;
                verification.Add(proof);
                if (progress != null) progress(exportedAssets.Count, ids.Count, id);
            }
            work["SourceValidationHashes"] = sources.Count;
            WriteRows(output, "assets", exportedAssets, cancellationRequested);
            WriteRows(output, "occurrences", exportedOccurrences, cancellationRequested);
            Cancel(cancellationRequested);
            foreach (KeyValuePair<string, string> pair in sources)
            {
                Cancel(cancellationRequested);
                CheckHash(pair.Key, pair.Value, "Trusted source", cancellationRequested);
                work["SourceVerificationHashes"]++;
            }
            foreach (KeyValuePair<string, string> pair in pngInputs)
            {
                Cancel(cancellationRequested);
                CheckHash(pair.Key, pair.Value, "Canonical PNG", cancellationRequested);
            }
            foreach (KeyValuePair<string, string> pair in pngOutputs)
            {
                Cancel(cancellationRequested);
                CheckHash(pair.Key, pair.Value, "Export PNG", cancellationRequested);
            }
            foreach (KeyValuePair<string, string> pair in inputs)
            {
                Cancel(cancellationRequested);
                CheckHash(Path.Combine(directory, pair.Key), pair.Value, "Trusted manifest", cancellationRequested);
            }
            Cancel(cancellationRequested);
            report["AssetCount"] = exportedAssets.Count;
            report["OccurrenceCount"] = exportedOccurrences.Count;
            report["SourceSHA256"] = sources;
            report["Verification"] = verification;
            report["Completed"] = true;
            report["Status"] = "completed";
            WriteJson(Path.Combine(output, "verification.json"), report, cancellationRequested);
            WriteJson(reportPath, report, cancellationRequested);
            return new DqixTextureExportResult { OutputDirectory = output, AssetCount = exportedAssets.Count,
                OccurrenceCount = exportedOccurrences.Count };
        }
        catch (Exception error)
        {
            // A stopped or failed export must not leave partial data behind. The report stays as the
            // record of the attempt; every other file in this folder is this attempt's output.
            if (Directory.Exists(output))
            {
                foreach (string file in Directory.GetFiles(output, "*", SearchOption.AllDirectories))
                    if (!String.Equals(file, reportPath, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
                DeleteEmptyFolders(output);
            }
            report["Completed"] = false;
            report["Status"] = error is OperationCanceledException ? "cancelled" : "failed";
            report["Error"] = error.GetType().FullName + ": " + error.Message;
            WriteJson(reportPath, report);
            string verificationPath = Path.Combine(output, "verification.json");
            if (File.Exists(verificationPath)) WriteJson(verificationPath, report);
            throw;
        }
    }

    // Empty folders are not data, but a stop must leave the folder as tidy as a completed run.
    // The output folder itself stays, because the report lives in it.
    static void DeleteEmptyFolders(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (string child in Directory.GetDirectories(folder))
        {
            DeleteEmptyFolders(child);
            if (Directory.GetFileSystemEntries(child).Length == 0) Directory.Delete(child);
        }
    }
}

// P2-01: one derivation for sprite preview identities. This lives beside the
// export surface because that is the surface a preview identity must never
// reach: a frame or clip identity names a composition of a source, never a
// native asset, so it cannot stand in for the asset identity it came from.
public static class DqixSpriteIdentity
{
    public const string FrameMarker = ":frame:";

    public static string Frame(string source, int frameIndex)
    {
        if (String.IsNullOrEmpty(source)) throw new ArgumentException("A sprite source name is required.", "source");
        if (frameIndex < 0) throw new ArgumentOutOfRangeException("frameIndex");
        return source + FrameMarker + frameIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string Clip(string source, string clipName)
    {
        if (String.IsNullOrEmpty(source)) throw new ArgumentException("A sprite source name is required.", "source");
        if (String.IsNullOrEmpty(clipName)) throw new ArgumentException("A sprite clip name is required.", "clipName");
        return source + ":" + clipName;
    }

    public static bool IsFrame(string identity)
    {
        if (String.IsNullOrEmpty(identity)) return false;
        int marker = identity.LastIndexOf(FrameMarker, StringComparison.Ordinal);
        if (marker <= 0) return false;
        string tail = identity.Substring(marker + FrameMarker.Length);
        if (tail.Length == 0) return false;
        foreach (char character in tail) if (character < '0' || character > '9') return false;
        return true;
    }

    // The source a frame identity was built from. Only the frame marker is
    // unambiguous on its own: a source name may itself contain a separator, so a
    // clip identity is resolved against the source it names instead of guessed.
    public static string Parent(string identity)
    {
        if (String.IsNullOrEmpty(identity)) throw new ArgumentException("An identity is required.", "identity");
        if (IsFrame(identity)) return identity.Substring(0, identity.LastIndexOf(FrameMarker, StringComparison.Ordinal));
        return identity;
    }

    // The source a preview identity belongs to, given the source to check against.
    // Returns null when the identity names something else entirely.
    public static string ParentOf(string identity, string source)
    {
        if (String.IsNullOrEmpty(identity)) throw new ArgumentException("An identity is required.", "identity");
        if (String.IsNullOrEmpty(source)) throw new ArgumentException("A sprite source name is required.", "source");
        if (String.Equals(identity, source, StringComparison.Ordinal)) return source;
        if (identity.StartsWith(source + ":", StringComparison.Ordinal)) return source;
        return null;
    }
}
