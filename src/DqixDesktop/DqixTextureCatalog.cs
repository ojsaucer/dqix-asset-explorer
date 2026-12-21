using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Dqix.Data;
using System.Globalization;
using System.Text.RegularExpressions;

public sealed class DqixTextureRecord
{
    internal string[] Values;
    public string Key;
    public bool Development;
    public string Language { get { return Values[8]; } }
    public string Kind { get { return Values[6]; } }
    public string ImagePath { get { return Values[0]; } }
    public string SourcePath { get { return Values[2]; } }
    public string SourceTexture { get { return Values[3]; } }
    public string ResolvedCategory;

    public OrderedDictionary Provenance()
    {
        OrderedDictionary record = new OrderedDictionary();
        for (int i = 0; i < DqixTextureCatalog.Columns.Length; i++)
            record.Add(DqixTextureCatalog.Columns[i], Values[i]);
        string id = Values[9];
        record.Add("NamespaceId", id.Contains(":") ? id : Values[1] + ":" + id);
        return record;
    }
}

public sealed class DqixTexturePixelCache
{
    private sealed class Entry { public string Path; public DqixTexturePixels Pixels; }
    private readonly Dictionary<string, LinkedListNode<Entry>> entries =
        new Dictionary<string, LinkedListNode<Entry>>(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> recent = new LinkedList<Entry>();
    private readonly long maximum;
    private long bytes;
    public DqixTexturePixelCache(long maximumBytes) { maximum = maximumBytes; }
    public DqixTexturePixels Get(string path)
    {
        LinkedListNode<Entry> node;
        if (entries.TryGetValue(path, out node))
        {
            recent.Remove(node); recent.AddFirst(node);
            return node.Value.Pixels;
        }
        DqixTexturePixels pixels = DqixTextureCatalog.Read(path);
        Store(path, pixels);
        return pixels;
    }
    public void Store(string path, DqixTexturePixels pixels)
    {
        LinkedListNode<Entry> prior;
        if (entries.TryGetValue(path, out prior))
        {
            bytes -= prior.Value.Pixels.Rgba.LongLength;
            recent.Remove(prior); entries.Remove(path);
        }
        if (pixels.Rgba.LongLength > maximum) return;
        while (bytes + pixels.Rgba.LongLength > maximum && recent.Last != null)
        {
            Entry last = recent.Last.Value;
            bytes -= last.Pixels.Rgba.LongLength;
            entries.Remove(last.Path); recent.RemoveLast();
        }
        Entry entry = new Entry { Path = path, Pixels = pixels };
        entries.Add(path, recent.AddFirst(entry)); bytes += pixels.Rgba.LongLength;
    }
}

public sealed class DqixTexturePixels
{
    public int Width;
    public int Height;
    public byte[] Rgba;
    public string Hash;
}

public static class DqixTextureCatalog
{
    internal static readonly string[] Columns = {
        "ImagePath","Source","SourcePath","SourceTexture","Palette","Evidence","Kind","Category",
        "Language","OriginalId","Layout","PaletteSource","PalettePath","Bindings",
        "ClassificationEvidence","ClassificationConfidence","StableSourceKey","SourceRelativePath",
        "SourceSHA256","ArchiveChain","ReplacementMetadata","Subcategory","LanguageEvidence","ReplacementReadiness",
        "SourceContextCategory","SourceContextSubcategory","SourceContextEvidence","SourceContextConfidence",
        "ContextRefinementRule","ContextRefinementReason"
    };
    private static readonly int[] KeyColumns = { 1,2,3,9,4,6,7,5,10,11,12,13,14,15,0 };
    private static readonly Regex DevelopmentPattern = new Regex(
        @"(^|[\\/])\.svn([\\/]|$)|\.svn-base($|[\\/])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly string[] Categories = {
        "UI","Items_Equipment","Characters","Monsters","Environments","Effects","Unclassified"
    };
    private static readonly Regex[] CategoryPatterns = {
        new Regex(@"(^|/)(enemy)(/|_|\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new Regex(@"(^|/)(tmap|map)(/|_|\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new Regex(@"(^|/)(effect|skill)(/|_|\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new Regex(@"(^|/)(menu)(/|_|\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new Regex(@"(^|/)(chara)(/|_|\.|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)
    };
    private static readonly string[] InferredCategories = { "Monsters","Environments","Effects","UI","Characters" };

    public static DqixTextureRecord[] Prepare(DqixRow[] rows)
    {
        DqixTextureRecord[] result = new DqixTextureRecord[rows.Length];
        for (int r = 0; r < rows.Length; r++)
        {
            string[] values = new string[Columns.Length];
            for (int c = 0; c < Columns.Length; c++)
                values[c] = Text(rows[r].Value(Columns[c]));
            bool development = DevelopmentPattern.IsMatch(values[2] + "\\" + values[1]);
            StringBuilder key = new StringBuilder();
            key.Append(development ? '1' : '0').Append('\0');
            key.Append(String.Equals(values[8], "English", StringComparison.OrdinalIgnoreCase) ? '0' : '1');
            foreach (int c in KeyColumns) key.Append('\0').Append(values[c]);
            // Portable metadata breaks otherwise identical ties without changing canonical preference.
            for (int c = 16; c < Columns.Length; c++) key.Append('\0').Append(values[c]);
            string category = "Unclassified";
            if (Array.IndexOf(Categories, values[7]) >= 0) category = values[7];
            else
            {
                string path = values[2].Replace('\\', '/');
                for (int i = 0; i < CategoryPatterns.Length; i++)
                    if (CategoryPatterns[i].IsMatch(path)) { category = InferredCategories[i]; break; }
            }
            result[r] = new DqixTextureRecord { Values = values, Key = key.ToString(),
                Development = development, ResolvedCategory = category };
        }
        return result;
    }

    // The catalog's existing path rules, exposed for model filtering so a model without an
    // admitted catalog row still uses the same source-folder categories instead of a new guess.
    public static string CategoryHintFromSource(string source)
    {
        if (String.IsNullOrEmpty(source)) return "Unclassified";
        string path = source.Replace('\\', '/');
        for (int i = 0; i < CategoryPatterns.Length; i++)
            if (CategoryPatterns[i].IsMatch(path)) return InferredCategories[i];
        return "Unclassified";
    }

    public static int[] OrderPrepared(DqixTextureRecord[] records)
    {
        string[] keys = new string[records.Length];
        for (int i = 0; i < keys.Length; i++) keys[i] = records[i].Key;
        return Order(keys);
    }

    private static string Field(DqixRow row, string name)
    {
        return Text(row.Value(name));
    }

    // Was LanguagePrimitives.ConvertTo<string>: invariant text of a cell, empty when absent.
    private static string Text(object value)
    {
        return value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static string ReviewKey(DqixRow row)
    {
        return Field(row, "Source") + "\0" + Field(row, "SourcePath") + "\0" +
            Field(row, "OriginalId") + "\0" + Field(row, "SourceTexture") + "\0" + Field(row, "Palette");
    }

    private static string[] Sorted(HashSet<string> values)
    {
        string[] result = new string[values.Count]; values.CopyTo(result);
        Array.Sort(result, StringComparer.Ordinal); return result;
    }

    public static DqixGalleryBundle Gallery(DqixRow[] assets, DqixRow[] occurrences, DqixRow[] reviews)
    {
        DqixGalleryBundle bundle = new DqixGalleryBundle();
        Dictionary<string, List<DqixRow>> refs = new Dictionary<string, List<DqixRow>>(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> reasons = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        HashSet<string> sourceSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (DqixRow row in occurrences)
        {
            string id = Field(row, "AssetId");
            if (!refs.ContainsKey(id)) refs.Add(id, new List<DqixRow>());
            refs[id].Add(row); sourceSet.Add(Field(row, "Source"));
        }
        foreach (DqixRow row in reviews)
        {
            string key = ReviewKey(row);
            if (!reasons.ContainsKey(key)) reasons.Add(key, new HashSet<string>(StringComparer.Ordinal));
            reasons[key].Add(Field(row, "Reason"));
        }
        string[] sources = Sorted(sourceSet);
        Dictionary<string, int> sourceIds = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < sources.Length; i++) sourceIds.Add(sources[i], i);
        List<OrderedDictionary> cards = new List<OrderedDictionary>();
        Dictionary<string, int> keywordIds = new Dictionary<string, int>(StringComparer.Ordinal);
        List<string> keywordTable = new List<string>();
        for (int i = 0; i < assets.Length; i++)
        {
            DqixRow asset = assets[i];
            string id = Field(asset, "AssetId");
            List<DqixRow> rows;
            if (!refs.TryGetValue(id, out rows)) rows = new List<DqixRow>();
            int shard = i / 100;
            if (bundle.Shards.Count <= shard) bundle.Shards.Add(new OrderedDictionary());
            OrderedDictionary detail = new OrderedDictionary();
            detail.Add("Asset", asset); detail.Add("Occurrences", rows.ToArray());
            bundle.Shards[shard].Add(id, detail);
            HashSet<string> keywords = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> subcategories = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> readiness = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> reviewReasons = new HashSet<string>(StringComparer.Ordinal);
            HashSet<int> ids = new HashSet<int>();
            HashSet<string> tags = new HashSet<string>(Field(asset, "Tags").Split(';'), StringComparer.Ordinal);
            foreach (DqixRow row in rows)
            {
                ids.Add(sourceIds[Field(row, "Source")]);
                string subcategory = Field(row, "Subcategory"), ready = Field(row, "ReplacementReadiness");
                if (subcategory.Length != 0) subcategories.Add(subcategory);
                string sourceSubcategory = Field(row, "SourceContextSubcategory");
                if (sourceSubcategory.Length != 0) subcategories.Add(sourceSubcategory);
                string sourceCategory = Field(row, "SourceContextCategory");
                if (Array.IndexOf(Categories, sourceCategory) >= 0) tags.Add(sourceCategory);
                if (ready.Length != 0) readiness.Add(ready);
                HashSet<string> linked;
                if (reasons.TryGetValue(ReviewKey(row), out linked)) reviewReasons.UnionWith(linked);
                foreach (string column in Columns)
                {
                    // Native mapping JSON stays in on-demand provenance, not the startup search index.
                    if (column == "ImagePath" || column == "ReplacementMetadata" || column == "LanguageEvidence") continue;
                    string value = Field(row, column).ToLowerInvariant();
                    if (value.Length != 0) keywords.Add(value);
                }
                keywords.Add(Field(row, "NamespaceId").ToLowerInvariant());
            }
            int[] distinctIds = new int[ids.Count]; ids.CopyTo(distinctIds); Array.Sort(distinctIds);
            string[] distinctKeywords = Sorted(keywords);
            int[] terms = new int[distinctKeywords.Length];
            for (int k = 0; k < distinctKeywords.Length; k++)
            {
                int term;
                if (!keywordIds.TryGetValue(distinctKeywords[k], out term))
                {
                    term = keywordTable.Count;
                    keywordIds.Add(distinctKeywords[k], term); keywordTable.Add(distinctKeywords[k]);
                }
                terms[k] = term;
            }
            OrderedDictionary card = new OrderedDictionary();
            foreach (string column in new string[] { "AssetId","Path","ThumbnailPath","SourceTexture","OriginalId","Width","Height","OccurrenceCount" })
                card.Add(column, asset.Value(column));
            tags.Remove("");
            card.Add("Tags", String.Join(";", Sorted(tags)));
            card.Add("Sources", distinctIds); card.Add("Subcategories", Sorted(subcategories));
            card.Add("Readiness", Sorted(readiness)); card.Add("ReviewReasons", Sorted(reviewReasons));
            card.Add("Keywords", terms); card.Add("Shard", shard);
            cards.Add(card);
        }
        OrderedDictionary index = new OrderedDictionary();
        index.Add("SchemaVersion", 2); index.Add("Sources", sources); index.Add("Keywords", keywordTable.ToArray());
        index.Add("Assets", cards.ToArray());
        bundle.Index = index;
        for (int i = 0; i < reviews.Length; i += 500)
        {
            int count = Math.Min(500, reviews.Length - i);
            DqixRow[] chunk = new DqixRow[count]; Array.Copy(reviews, i, chunk, 0, count);
            bundle.ReviewShards.Add(chunk);
        }
        return bundle;
    }

    public static DqixTexturePixels Read(string path)
    {
        using (Bitmap bitmap = new Bitmap(path))
        {
            int width = bitmap.Width, height = bitmap.Height;
            byte[] rgba = new byte[checked(width * height * 4)];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[checked(width * 4)];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < width; x++)
                    {
                        int offset = (y * width + x) * 4, source = x * 4;
                        rgba[offset] = row[source + 2];
                        rgba[offset + 1] = row[source + 1];
                        rgba[offset + 2] = row[source];
                        rgba[offset + 3] = row[source + 3];
                    }

                }
            }
            finally { bitmap.UnlockBits(data); }
            byte[] dimensions = new byte[8];
            for (int i = 0; i < 4; i++)
            {
                dimensions[i] = (byte)(width >> (8 * i));
                dimensions[i + 4] = (byte)(height >> (8 * i));
            }
            string hash;
            using (SHA256 sha = SHA256.Create())
            {
                sha.TransformBlock(dimensions, 0, dimensions.Length, dimensions, 0);
                sha.TransformFinalBlock(rgba, 0, rgba.Length);
                hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
            return new DqixTexturePixels { Width = width, Height = height, Rgba = rgba, Hash = hash };
        }
    }

    public static bool Equal(DqixTexturePixels left, DqixTexturePixels right)
    {
        if (left.Width != right.Width || left.Height != right.Height ||
            left.Rgba.Length != right.Rgba.Length) return false;
        for (int i = 0; i < left.Rgba.Length; i++)
            if (left.Rgba[i] != right.Rgba[i]) return false;
        return true;
    }

    public static int[] Order(string[] keys)
    {
        int[] indices = new int[keys.Length];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        Array.Sort(indices, delegate(int a, int b)
        {
            int result = StringComparer.Ordinal.Compare(keys[a], keys[b]);
            return result == 0 ? a.CompareTo(b) : result;
        });
        return indices;
    }

    public static string SafeStem(string name)
    {
        StringBuilder result = new StringBuilder();
        foreach (char c in name)
            result.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                (c >= '0' && c <= '9') || c == '_' || c == '-' ? c : '_');
        string stem = result.ToString().Trim('_');
        if (stem.Length == 0) stem = "texture";
        if (stem.Length > 80) stem = stem.Substring(0, 80);
        return stem;
    }

    static Bitmap ScaleThumbnail(Bitmap source, int maximum)
    {
        double scale = Math.Min(1.0, (double)maximum / Math.Max(source.Width, source.Height));
        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
        Bitmap thumbnail = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            using (Graphics graphics = Graphics.FromImage(thumbnail))
            {
                graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                graphics.DrawImage(source, new Rectangle(0, 0, width, height),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            return thumbnail;
        }
        catch { thumbnail.Dispose(); throw; }
    }

    static Bitmap BitmapFromPixels(DqixTexturePixels pixels)
    {
        Bitmap bitmap = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, pixels.Width, pixels.Height),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = checked(pixels.Width * 4);
            byte[] row = new byte[rowBytes];
            for (int y = 0; y < pixels.Height; y++)
            {
                int offset = y * rowBytes;
                for (int x = 0; x < pixels.Width; x++)
                {
                    int source = offset + x * 4, target = x * 4;
                    row[target] = pixels.Rgba[source + 2];
                    row[target + 1] = pixels.Rgba[source + 1];
                    row[target + 2] = pixels.Rgba[source];
                    row[target + 3] = pixels.Rgba[source + 3];
                }
                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
            }
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    public static void Thumbnail(string input, string output, int maximum)
    {
        using (Bitmap source = new Bitmap(input))
        using (Bitmap thumbnail = ScaleThumbnail(source, maximum))
            thumbnail.Save(output, ImageFormat.Png);
    }

    /// <summary>Same thumbnail as Thumbnail(path), made from already decoded pixels.</summary>
    public static byte[] ThumbnailBytes(DqixTexturePixels pixels, int maximum)
    {
        using (Bitmap source = BitmapFromPixels(pixels))
        using (Bitmap thumbnail = ScaleThumbnail(source, maximum))
        using (MemoryStream stream = new MemoryStream())
        {
            thumbnail.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }
}

public sealed class DqixGalleryBundle
{
    public OrderedDictionary Index;
    public readonly List<OrderedDictionary> Shards = new List<OrderedDictionary>();
    public readonly List<DqixRow[]> ReviewShards = new List<DqixRow[]>();
}
