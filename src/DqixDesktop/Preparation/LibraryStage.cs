using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// Port of Build-DqixTextureLibrary.ps1: exact-pixel deduplicated copies of the approved candidate
    /// PNGs, canonical asset and occurrence manifests, review rows, the summary, the gallery and its
    /// local provenance shards. It also performs the two manifest copies the preparation stage made after
    /// the script: the candidates it read and the map index from the maps stage.
    /// </summary>
    public static class LibraryStage
    {
        public const string OutputDirectoryName = "TEXTURE_LIBRARY";
        public const string CandidateRelative = "TEXTURE_METADATA\\candidates.csv";
        public const string ReviewRelative = "TEXTURE_METADATA\\review.csv";
        public const string MapIndexRelative = "TEXTURE_MAPS\\obg-sources.csv";

        static readonly string[] Required = new string[]
        {
            "ImagePath", "Source", "SourcePath", "SourceTexture", "Palette", "Evidence", "Kind", "Category",
            "Language", "OriginalId"
        };

        static readonly string[] Optional = new string[]
        {
            "Layout", "PaletteSource", "PalettePath", "Bindings", "ClassificationEvidence",
            "ClassificationConfidence", "StableSourceKey", "SourceRelativePath", "SourceSHA256", "ArchiveChain",
            "ReplacementMetadata", "Subcategory", "LanguageEvidence", "ReplacementReadiness",
            "SourceContextCategory", "SourceContextSubcategory", "SourceContextEvidence",
            "SourceContextConfidence", "ContextRefinementRule", "ContextRefinementReason"
        };

        static readonly string[] Categories = new string[]
        {
            "UI", "Items_Equipment", "Characters", "Monsters", "Environments", "Effects", "Unclassified"
        };

        static readonly string[] AssetExtras = new string[]
        {
            "NamespaceId", "AssetId", "PixelHash", "Path", "ThumbnailPath", "Width", "Height", "Tags", "OccurrenceCount"
        };

        static readonly string[] OccurrenceExtras = new string[]
        {
            "NamespaceId", "AssetId", "CanonicalPath", "DevelopmentCopy"
        };

        static readonly string[] ReviewExtras = new string[]
        {
            "NamespaceId", "Reason", "Detail", "OriginalReview"
        };

        public sealed class Summary
        {
            public int CandidateCount, CanonicalAssets, Occurrences, ReviewRows;
            public int VerifiedCopies, CopyFailures, InvalidImages, LanguageExcluded, NonEnglishSpriteParts;
            public int DevelopmentOnly, DevelopmentAliases, RuntimeAdmitted, CollectorReview;
            public string OutputDirectory;
        }

        sealed class Counts
        {
            public int LanguageExcluded, DevelopmentOnly, InvalidImages, CopyFailures, VerifiedCopies, RuntimeAdmitted, DevelopmentAliases, NonEnglishSpriteParts;
        }

        sealed class RowResult
        {
            public bool Failed;
            public string Error = "";
            public string PixelHash = "";
            public string ThumbError = "";
            public int Width, Height;
            public byte[] Thumbnail;
        }

        public static Summary Run(string dataDirectory, string outputDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            string data = DqixPreparationFiles.LocalPath(dataDirectory);
            string manifest = Path.Combine(data, CandidateRelative);
            if (!File.Exists(manifest)) throw new InvalidDataException("Library candidate manifest missing: " + manifest);
            string reviewPath = Path.Combine(data, ReviewRelative);
            string output = DqixExportRules.RequireLocal(Path.GetFullPath(outputDirectory), "library output folder");
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Output must be a fresh directory: " + output);

            // Import-Csv: the header names every column; a row is read by name.
            List<string[]> candidateRows = CandidateStage.ReadCsv(manifest);
            string[] header = candidateRows.Count > 0 ? candidateRows[0] : FullColumns();
            List<string[]> rows = candidateRows.Count > 0 ? candidateRows.GetRange(1, candidateRows.Count - 1) : new List<string[]>();
            List<string> fileColumns = new List<string>(header);
            if (rows.Count > 0)
            {
                foreach (string column in Required)
                    if (!fileColumns.Contains(column)) throw new InvalidDataException("Candidate CSV missing column: " + column);
            }
            List<string[]> upstream = new List<string[]>();
            string[] reviewHeader = FullColumns();
            if (File.Exists(reviewPath))
            {
                List<string[]> reviewRows = CandidateStage.ReadCsv(reviewPath);
                if (reviewRows.Count > 0)
                {
                    reviewHeader = reviewRows[0];
                    upstream = reviewRows.GetRange(1, reviewRows.Count - 1);
                }
            }

            List<DqixRow> assets = new List<DqixRow>();
            List<DqixRow> occurrences = new List<DqixRow>();
            List<DqixRow> reviews = new List<DqixRow>();
            Dictionary<string, List<DqixRow>> groups = new Dictionary<string, List<DqixRow>>(StringComparer.Ordinal);
            HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
            Counts counts = new Counts();

            DqixTextureRecord[] preparedReviews = DqixTextureCatalog.Prepare(RowsOf(upstream, reviewHeader));
            for (int i = 0; i < upstream.Count; i++)
                Review(reviews, preparedReviews[i], "collector-review", Field(upstream[i], reviewHeader, "Reason"),
                    CompressedJson(RowOf(upstream[i], reviewHeader)));

            DqixTextureRecord[] prepared = DqixTextureCatalog.Prepare(RowsOf(rows, header));
            Directory.CreateDirectory(output);
            foreach (string category in Categories) Directory.CreateDirectory(Path.Combine(output, "textures\\" + category));
            Directory.CreateDirectory(Path.Combine(output, "thumbnails"));

            int[] order = DqixTextureCatalog.OrderPrepared(prepared);
            using (DqixStageResourceSession session = DqixStageResourceSession.Open("library", data))
            {
                // Discovery: one resource per candidate row whose image the stage would decode. Hashing
                // the image bytes is the input fingerprint; the row's current fields stay in assembly.
                int[] rowDescriptor = new int[prepared.Length];
                for (int i = 0; i < rowDescriptor.Length; i++) rowDescriptor[i] = -1;
                List<DqixResourceDescriptor> descriptors = new List<DqixResourceDescriptor>();
                Dictionary<string, string> fileHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, long> fileLengths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> identities = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < prepared.Length; i++)
                {
                    DqixTextureRecord row = prepared[i];
                    string language = row.Language;
                    bool spritePart = String.Equals(row.Kind, "sprite-part", StringComparison.OrdinalIgnoreCase);
                    bool readableLanguage = String.Equals(language, "English", StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(language, "Neutral", StringComparison.OrdinalIgnoreCase);
                    if (!readableLanguage && !spritePart) continue;
                    string image = ResolveCandidateImage(data, manifest, row.ImagePath);
                    string hash;
                    long bytes;
                    if (!fileHashes.TryGetValue(image ?? "", out hash))
                    {
                        if (!String.IsNullOrEmpty(image) && File.Exists(image))
                        {
                            hash = DqixStageResourceSession.HashFile(image);
                            bytes = new FileInfo(image).Length;
                        }
                        else
                        {
                            hash = DqixStageResourceSession.CanonicalHash("");
                            bytes = 0;
                        }
                        fileHashes[image ?? ""] = hash;
                        fileLengths[image ?? ""] = bytes;
                    }
                    bytes = fileLengths[image ?? ""];
                    string relative = session.RelativePath(image);
                    string chain = RecordValue(row, "Source") + "|" + RecordValue(row, "OriginalId") + "|" + (row.SourcePath ?? "");
                    DqixResourceDescriptor descriptor = session.Describe("texture", relative, chain, hash, bytes);
                    int suffix = 0;
                    while (!identities.Add(descriptor.Identity))
                    {
                        suffix++;
                        descriptor = session.Describe("texture", relative, chain + "|" + suffix.ToString(CultureInfo.InvariantCulture), hash, bytes);
                    }
                    descriptors.Add(descriptor);
                    rowDescriptor[i] = descriptors.Count - 1;
                }
                session.Plan(descriptors.ToArray());

                RowResult[] results = new RowResult[prepared.Length];
                List<int> misses = new List<int>();
                for (int i = 0; i < prepared.Length; i++)
                {
                    if (rowDescriptor[i] < 0) continue;
                    DqixResourceDescriptor descriptor = descriptors[rowDescriptor[i]];
                    DqixResourceRecord cached;
                    if (session.TryReuse(descriptor.Identity, out cached))
                    {
                        RowResult reused = new RowResult();
                        if (String.Equals(cached.Status, "refused", StringComparison.Ordinal))
                        {
                            reused.Failed = true;
                            reused.Error = cached.Reason ?? "";
                        }
                        else
                        {
                            reused.PixelHash = FieldOf(cached, "PixelHash");
                            reused.Width = IntOf(FieldOf(cached, "Width"));
                            reused.Height = IntOf(FieldOf(cached, "Height"));
                            reused.ThumbError = FieldOf(cached, "ThumbError");
                            if (String.IsNullOrEmpty(reused.ThumbError) && cached.Artifacts.Count > 0)
                                reused.Thumbnail = session.ReadReusedArtifact(cached, "thumbnail.png");
                        }
                        results[i] = reused;
                    }
                    else misses.Add(i);
                }
                System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
                parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
                System.Threading.Tasks.Parallel.For(0, misses.Count, parallelOptions, delegate(int slot)
                {
                    token.ThrowIfCancellationRequested();
                    int i = misses[slot];
                    DqixTextureRecord row = prepared[i];
                    RowResult fresh = new RowResult();
                    try
                    {
                        string image = ResolveCandidateImage(data, manifest, row.ImagePath);
                        DqixTexturePixels pixels = DqixTextureCatalog.Read(image);
                        fresh.PixelHash = pixels.Hash;
                        fresh.Width = pixels.Width;
                        fresh.Height = pixels.Height;
                        try { fresh.Thumbnail = DqixTextureCatalog.ThumbnailBytes(pixels, 160); }
                        catch (Exception failure) { fresh.ThumbError = failure.Message; }
                    }
                    catch (Exception failure)
                    {
                        fresh.Failed = true;
                        fresh.Error = failure.Message;
                    }
                    results[i] = fresh;
                });
                for (int slot = 0; slot < misses.Count; slot++)
                {
                    int i = misses[slot];
                    DqixResourceDescriptor descriptor = descriptors[rowDescriptor[i]];
                    RowResult fresh = results[i];
                    if (fresh.Failed)
                    {
                        session.RecordRefused(descriptor, fresh.Error);
                        continue;
                    }
                    DqixResourceOutput outputRecord = new DqixResourceOutput();
                    outputRecord.Fields["PixelHash"] = fresh.PixelHash;
                    outputRecord.Fields["Width"] = fresh.Width.ToString(CultureInfo.InvariantCulture);
                    outputRecord.Fields["Height"] = fresh.Height.ToString(CultureInfo.InvariantCulture);
                    if (!String.IsNullOrEmpty(fresh.ThumbError)) outputRecord.Fields["ThumbError"] = fresh.ThumbError;
                    Dictionary<string, byte[]> artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                    if (fresh.Thumbnail != null)
                    {
                        artifacts["thumbnail.png"] = fresh.Thumbnail;
                        DqixResourceArtifact artifact = new DqixResourceArtifact();
                        artifact.Path = "thumbnail.png";
                        outputRecord.Artifacts.Add(artifact);
                    }
                    session.RecordOutput(descriptor, outputRecord, artifacts);
                }

                for (int pos = 0; pos < order.Length; pos++)
                {
                token.ThrowIfCancellationRequested();
                int index = order[pos];
                DqixTextureRecord row = prepared[index];
                string language = row.Language;
                // A sprite part in French, Spanish, German or Italian is an applicable resource. The candidates
                // stage already dropped the ones whose bytes equal the English member's bytes.
                bool spritePart = String.Equals(row.Kind, "sprite-part", StringComparison.OrdinalIgnoreCase);
                bool readableLanguage = String.Equals(language, "English", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(language, "Neutral", StringComparison.OrdinalIgnoreCase);
                if (!readableLanguage && !spritePart)
                {
                    counts.LanguageExcluded++;
                    string reason = String.Equals(language, "Unknown", StringComparison.OrdinalIgnoreCase) || String.IsNullOrEmpty(language)
                        ? "language-unknown-review" : "non-English-excluded";
                    Review(reviews, row, reason, "", "");
                    continue;
                }
                if (!readableLanguage) counts.NonEnglishSpriteParts++;
                string image = ResolveCandidateImage(data, manifest, row.ImagePath);
                RowResult result = results[index];
                if (result == null || result.Failed)
                {
                    counts.InvalidImages++;
                    Review(reviews, row, "image-read-failed", result == null ? "Image was not processed." : result.Error, "");
                    continue;
                }
                string hash = result.PixelHash;
                DqixRow canonical = null;
                List<DqixRow> samePixels;
                if (groups.TryGetValue(hash, out samePixels) && samePixels.Count > 0) canonical = samePixels[0];
                bool development = row.Development;
                if (development && canonical == null)
                {
                    counts.DevelopmentOnly++;
                    Review(reviews, row, "development-only-excluded", "", "");
                    continue;
                }
                string resolvedCategory = row.ResolvedCategory;
                if (canonical == null)
                {
                    string stem = row.SourceTexture;
                    if (String.IsNullOrEmpty(stem)) stem = Path.GetFileNameWithoutExtension(row.SourcePath ?? "");
                    if (String.IsNullOrEmpty(stem)) stem = Path.GetFileNameWithoutExtension(image);
                    stem = DqixTextureCatalog.SafeStem(stem ?? "");
                    string name = stem + "_" + hash.Substring(0, 16);
                    int collision = 0;
                    while (usedNames.Contains(name)) { collision++; name = stem + "_" + hash + "_" + collision.ToString(CultureInfo.InvariantCulture); }
                    usedNames.Add(name);
                    string relative = "textures/" + resolvedCategory + "/" + name + ".png";
                    string thumbnail = "thumbnails/" + name + ".png";
                    string destination = Path.Combine(output, relative.Replace('/', '\\'));
                    string thumbnailDestination = Path.Combine(output, thumbnail.Replace('/', '\\'));
                    try
                    {
                        File.Copy(image, destination, true);
                        if (!FilesEqual(image, destination)) throw new InvalidDataException("Copied PNG pixels do not equal the approved candidate.");
                        if (!String.IsNullOrEmpty(result.ThumbError)) throw new InvalidDataException(result.ThumbError);
                        if (result.Thumbnail == null) throw new InvalidDataException("Thumbnail bytes are missing for the candidate image.");
                        File.WriteAllBytes(thumbnailDestination, result.Thumbnail);
                    }
                    catch (Exception failure)
                    {
                        counts.CopyFailures++;
                        Review(reviews, row, "copy-integrity-failed", failure.Message, "");
                        foreach (string failedPath in new string[] { destination, thumbnailDestination })
                            if (File.Exists(failedPath)) File.Delete(failedPath);
                        usedNames.Remove(name);
                        continue;
                    }
                    counts.VerifiedCopies++;
                    DqixRow record = Provenance(row);
                    record.Add("AssetId", name);
                    record.Add("PixelHash", hash);
                    record.Add("Path", relative);
                    record.Add("ThumbnailPath", thumbnail);
                    record.Add("Width", result.Width);
                    record.Add("Height", result.Height);
                    record.Add("Category", resolvedCategory);
                    record.Add("Tags", resolvedCategory);
                    record.Add("OccurrenceCount", 0);
                    canonical = record;
                    assets.Add(canonical);
                    if (!groups.ContainsKey(hash)) groups.Add(hash, new List<DqixRow>());
                    groups[hash].Add(canonical);
                    if (resolvedCategory == "Unclassified") Review(reviews, row, "classification-unresolved", "", "");
                }

                DqixRow occurrence = Provenance(row);
                occurrence.Add("AssetId", canonical.Get("AssetId"));
                occurrence.Add("CanonicalPath", canonical.Get("Path"));
                occurrence.Add("Category", resolvedCategory);
                occurrence.Add("DevelopmentCopy", development);
                occurrences.Add(occurrence);
                canonical.Add("OccurrenceCount", Convert.ToInt32(canonical.Value("OccurrenceCount"), CultureInfo.InvariantCulture) + 1);
                string[] tags = canonical.Get("Tags").Split(';');
                if (Array.IndexOf(tags, resolvedCategory) < 0)
                {
                    List<string> extended = new List<string>(tags);
                    extended.Add(resolvedCategory);
                    List<string> kept = new List<string>();
                    foreach (string category in Categories) if (extended.Contains(category)) kept.Add(category);
                    canonical.Add("Tags", String.Join(";", kept));
                }
                if (development) counts.DevelopmentAliases++; else counts.RuntimeAdmitted++;
                }

                session.Commit(token);
                if (session.Result != null)
                    log("Library resource store: " + session.Result.Processed.Count.ToString(CultureInfo.InvariantCulture) + " processed, " +
                        session.Result.Reused.Count.ToString(CultureInfo.InvariantCulture) + " reused");
            }

            int fullResolutionPngs = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(output, "textures"), "*.png", SearchOption.AllDirectories)) fullResolutionPngs++;
            if (fullResolutionPngs != assets.Count || counts.VerifiedCopies != assets.Count)
                throw new InvalidDataException("Full-resolution PNG count does not match verified canonical assets: " +
                    fullResolutionPngs.ToString(CultureInfo.InvariantCulture) + " / " + assets.Count.ToString(CultureInfo.InvariantCulture));

            RelativizePaths(assets, data);
            RelativizePaths(occurrences, data);
            RelativizePaths(reviews, data);
            string[] assetColumns = Columns(AssetExtras);
            string[] occurrenceColumns = Columns(OccurrenceExtras);
            string[] reviewColumns = Columns(ReviewExtras);
            WriteCsv(Path.Combine(output, "assets.csv"), assets, assetColumns);
            WriteCsv(Path.Combine(output, "occurrences.csv"), occurrences, occurrenceColumns);
            WriteCsv(Path.Combine(output, "review.csv"), reviews, reviewColumns);
            WriteText(Path.Combine(output, "assets.json"), PsJson(assets, true));
            WriteText(Path.Combine(output, "occurrences.json"), PsJson(occurrences, true));
            WriteText(Path.Combine(output, "review.json"), PsJson(reviews, true));

            List<KeyValuePair<string, object>> summary = new List<KeyValuePair<string, object>>();
            summary.Add(Pair("SchemaVersion", 2));
            summary.Add(Pair("Complete", false));
            summary.Add(Pair("ArtifactValidated", false));
            summary.Add(Pair("CoverageAudited", false));
            summary.Add(Pair("FullyExported", false));
            summary.Add(Pair("CandidateCount", rows.Count));
            summary.Add(Pair("CanonicalAssets", assets.Count));
            summary.Add(Pair("Occurrences", occurrences.Count));
            summary.Add(Pair("ExactDuplicatesMerged", occurrences.Count - assets.Count));
            summary.Add(Pair("RuntimeAdmitted", counts.RuntimeAdmitted));
            summary.Add(Pair("DevelopmentAliases", counts.DevelopmentAliases));
            summary.Add(Pair("LanguageExcluded", counts.LanguageExcluded));
            summary.Add(Pair("NonEnglishSpriteParts", counts.NonEnglishSpriteParts));
            summary.Add(Pair("DevelopmentOnlyExcluded", counts.DevelopmentOnly));
            summary.Add(Pair("InvalidImages", counts.InvalidImages));
            summary.Add(Pair("CollectorReview", upstream.Count));
            summary.Add(Pair("ReviewRows", reviews.Count));
            summary.Add(Pair("CopyFailures", counts.CopyFailures));
            summary.Add(Pair("VerifiedCopies", counts.VerifiedCopies));
            summary.Add(Pair("FullResolutionPngs", fullResolutionPngs));
            List<KeyValuePair<string, object>> categoryCounts = new List<KeyValuePair<string, object>>();
            foreach (string category in Categories)
            {
                int count = 0;
                foreach (DqixRow asset in assets) if (String.Equals(asset.Get("Category"), category, StringComparison.Ordinal)) count++;
                categoryCounts.Add(Pair(category, count));
            }
            summary.Add(Pair("Categories", categoryCounts));
            WriteText(Path.Combine(output, "summary.json"), PsJson(summary, true));

            DqixGalleryBundle bundle = DqixTextureCatalog.Gallery(assets.ToArray(), occurrences.ToArray(), reviews.ToArray());
            string catalog = ScriptJson(bundle.Index);
            Directory.CreateDirectory(Path.Combine(output, "details"));
            for (int i = 0; i < bundle.Shards.Count; i++)
                WriteText(Path.Combine(output, "details\\assets-" + i.ToString("D4", CultureInfo.InvariantCulture) + ".js"),
                    "window.dqixDetails(" + i.ToString(CultureInfo.InvariantCulture) + "," + ScriptJson(bundle.Shards[i]) + ");");
            for (int i = 0; i < bundle.ReviewShards.Count; i++)
                WriteText(Path.Combine(output, "details\\review-" + i.ToString("D4", CultureInfo.InvariantCulture) + ".js"),
                    "window.dqixReview(" + i.ToString(CultureInfo.InvariantCulture) + "," + ScriptJson(bundle.ReviewShards[i]) + ");");
            List<KeyValuePair<string, object>> details = new List<KeyValuePair<string, object>>();
            details.Add(Pair("SchemaVersion", 2));
            details.Add(Pair("AssetShardCount", bundle.Shards.Count));
            details.Add(Pair("AssetsPerShard", 100));
            details.Add(Pair("ReviewShardCount", bundle.ReviewShards.Count));
            details.Add(Pair("ReviewRowsPerShard", 500));
            WriteText(Path.Combine(output, "details\\manifest.json"), PsJson(details, true));
            WriteText(Path.Combine(output, "gallery.html"), LibraryText.GalleryHtml.Replace("__CATALOG__", catalog));
            WriteText(Path.Combine(output, "reports.html"), LibraryText.ReportsHtml.Replace("__REVIEW_SHARDS__",
                bundle.ReviewShards.Count.ToString(CultureInfo.InvariantCulture)));
            WriteText(Path.Combine(output, "README.md"), LibraryText.ReadmeMarkdown);

            // The preparation stage keeps its own inputs beside the library for the checkpoint.
            File.Copy(manifest, Path.Combine(output, "candidates.csv"), true);
            string mapIndex = Path.Combine(data, MapIndexRelative);
            if (!File.Exists(mapIndex)) throw new InvalidDataException("Library map index missing: " + mapIndex);
            File.Copy(mapIndex, Path.Combine(output, "obg-sources.csv"), true);

            if (counts.CopyFailures > 0 || counts.InvalidImages > 0)
                throw new InvalidDataException("Library image validation/copy failed; check the review report and use a shorter workspace path if needed.");
            log("DQIX library: " + assets.Count.ToString(CultureInfo.InvariantCulture) + " assets, " +
                occurrences.Count.ToString(CultureInfo.InvariantCulture) + " occurrences, " +
                reviews.Count.ToString(CultureInfo.InvariantCulture) + " review rows; " + output);
            return new Summary
            {
                CandidateCount = rows.Count,
                CanonicalAssets = assets.Count,
                Occurrences = occurrences.Count,
                ReviewRows = reviews.Count,
                VerifiedCopies = counts.VerifiedCopies,
                CopyFailures = counts.CopyFailures,
                InvalidImages = counts.InvalidImages,
                LanguageExcluded = counts.LanguageExcluded,
                NonEnglishSpriteParts = counts.NonEnglishSpriteParts,
                DevelopmentOnly = counts.DevelopmentOnly,
                DevelopmentAliases = counts.DevelopmentAliases,
                RuntimeAdmitted = counts.RuntimeAdmitted,
                CollectorReview = upstream.Count,
                OutputDirectory = output
            };
        }

        static string RecordValue(DqixTextureRecord record, string name)
        {
            OrderedDictionary values = record.Provenance();
            return values.Contains(name) && values[name] != null ? Convert.ToString(values[name], CultureInfo.InvariantCulture) : "";
        }

        static string FieldOf(DqixResourceRecord record, string name)
        {
            string value;
            return record.Fields.TryGetValue(name, out value) ? (value ?? "") : "";
        }

        static int IntOf(string text)
        {
            int value;
            return Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        static string ResolveCandidateImage(string data, string manifest, string image)
        {
            if (String.IsNullOrEmpty(image)) return image;
            if (Path.IsPathRooted(image)) return PreparationPaths.Resolve(data, image);
            string underBuild = PreparationPaths.Resolve(data, image);
            if (File.Exists(underBuild)) return underBuild;
            string underManifest = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest), image.Replace('/', '\\')));
            return File.Exists(underManifest) ? underManifest : underBuild;
        }

        static void RelativizePaths(List<DqixRow> rows, string data)
        {
            foreach (DqixRow row in rows)
                foreach (string name in new string[] { "ImagePath", "SourcePath", "PalettePath", "DecodedSourcePath" })
                    if (row.Has(name) && !String.IsNullOrEmpty(row.Get(name)))
                        row[name] = PreparationPaths.Relative(data, row.Get(name));
        }

        static bool FilesEqual(string left, string right)
        {
            FileInfo leftInfo = new FileInfo(left), rightInfo = new FileInfo(right);
            if (!leftInfo.Exists || !rightInfo.Exists || leftInfo.Length != rightInfo.Length) return false;
            using (FileStream a = new FileStream(left, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            using (FileStream b = new FileStream(right, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            {
                byte[] leftBuffer = new byte[65536], rightBuffer = new byte[65536];
                while (true)
                {
                    int leftRead = a.Read(leftBuffer, 0, leftBuffer.Length);
                    int rightRead = b.Read(rightBuffer, 0, rightBuffer.Length);
                    if (leftRead != rightRead) return false;
                    if (leftRead == 0) return true;
                    for (int i = 0; i < leftRead; i++) if (leftBuffer[i] != rightBuffer[i]) return false;
                }
            }
        }

        static string[] FullColumns()
        {
            List<string> columns = new List<string>(Required);
            columns.AddRange(Optional);
            return columns.ToArray();
        }

        static string[] Columns(string[] extras)
        {
            List<string> columns = new List<string>(FullColumns());
            columns.AddRange(extras);
            return columns.ToArray();
        }

        static DqixRow[] RowsOf(List<string[]> rows, string[] header)
        {
            DqixRow[] result = new DqixRow[rows.Count];
            for (int i = 0; i < rows.Count; i++) result[i] = RowOf(rows[i], header);
            return result;
        }

        internal static DqixRow RowOf(string[] values, string[] header)
        {
            DqixRow row = new DqixRow();
            for (int i = 0; i < header.Length; i++) row.Add(header[i], i < values.Length ? values[i] : "");
            return row;
        }

        static string Field(string[] values, string[] header, string name)
        {
            for (int i = 0; i < header.Length; i++) if (String.Equals(header[i], name, StringComparison.OrdinalIgnoreCase)) return i < values.Length ? values[i] : "";
            return "";
        }

        static DqixRow Provenance(DqixTextureRecord record)
        {
            DqixRow row = new DqixRow();
            foreach (DictionaryEntry entry in record.Provenance())
                row.Add(Convert.ToString(entry.Key, CultureInfo.InvariantCulture), entry.Value);
            return row;
        }

        static void Review(List<DqixRow> reviews, DqixTextureRecord record, string reason, string detail, string original)
        {
            DqixRow row = Provenance(record);
            row.Add("Reason", reason);
            row.Add("Detail", detail ?? "");
            row.Add("OriginalReview", original ?? "");
            reviews.Add(row);
        }

        // ---- CSV: PowerShell Export-Csv, then a BOM-less header for an empty set ----

        internal static void WriteCsv(string path, List<DqixRow> records, string[] columns)
        {
            if (records.Count == 0)
            {
                WriteText(path, "\"" + String.Join("\",\"", columns) + "\"\r\n", false);
                return;
            }
            StringBuilder text = new StringBuilder();
            text.Append(Line(columns));
            foreach (DqixRow record in records)
            {
                string[] values = new string[columns.Length];
                for (int i = 0; i < columns.Length; i++) values[i] = Csv(record.Value(columns[i]));
                text.Append(Line(values));
            }
            WriteText(path, text.ToString(), true);
        }

        static string Line(string[] values)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append('"').Append((values[i] ?? "").Replace("\"", "\"\"")).Append('"');
            }
            return text.Append("\r\n").ToString();
        }

        static string Csv(object value)
        {
            if (value == null) return "";
            if (value is bool) return (bool)value ? "True" : "False";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        internal static void WriteText(string path, string text, bool bom)
        {
            File.WriteAllText(path, text, new UTF8Encoding(bom));
        }

        static void WriteText(string path, string text) { WriteText(path, text, false); }

        // ---- JSON: the Windows PowerShell 5.1 ConvertTo-Json layout ----

        internal static string PsJson(object value, bool indented)
        {
            StringBuilder text = new StringBuilder();
            if (!indented) { Compressed(text, value); return text.ToString(); }
            if (value is List<DqixRow>) { IndentedArray(text, (IEnumerable)value, 4); return text.ToString(); }
            text.Append("{\r\n");
            WriteMembers(text, Members(value), 4);
            text.Append('}');
            return text.ToString();
        }

        internal static string CompressedJson(object value)
        {
            StringBuilder text = new StringBuilder();
            Compressed(text, value);
            return text.ToString();
        }

        static string ScriptJson(object value)
        {
            return CompressedJson(value).Replace("&", "\\u0026").Replace("<", "\\u003c").Replace(">", "\\u003e")
                .Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
        }

        static void Indented(StringBuilder text, object value, int memberIndent, bool root)
        {
            List<KeyValuePair<string, object>> map = Members(value);
            if (map != null) { WriteMembers(text, map, root ? 4 : memberIndent); return; }
            IndentedArray(text, value as IEnumerable, memberIndent);
        }

        static void IndentedArray(StringBuilder text, IEnumerable items, int itemIndent)
        {
            text.Append("[\r\n");
            int count = 0, written = 0;
            foreach (object item in items) count++;
            if (count == 0) text.Append("\r\n");
            foreach (object item in items)
            {
                List<KeyValuePair<string, object>> map = Members(item);
                if (map != null)
                {
                    text.Append(' ', itemIndent).Append("{\r\n");
                    WriteMembers(text, map, itemIndent + 4);
                    text.Append(' ', itemIndent).Append('}');
                }
                else text.Append(' ', itemIndent).Append(Scalar(item));
                written++;
                if (written < count) text.Append(',');
                text.Append("\r\n");
            }
            text.Append(' ', Math.Max(0, itemIndent - 4)).Append(']');
        }

        static void WriteMembers(StringBuilder text, List<KeyValuePair<string, object>> members, int indent)
        {
            for (int i = 0; i < members.Count; i++)
            {
                KeyValuePair<string, object> member = members[i];
                text.Append(' ', indent).Append('"').Append(Escape(member.Key)).Append("\":  ");
                int childIndent = indent + 9 + member.Key.Length;
                List<KeyValuePair<string, object>> map = Members(member.Value);
                if (map != null)
                {
                    text.Append("{\r\n");
                    WriteMembers(text, map, childIndent);
                    text.Append(' ', childIndent - 4).Append('}');
                }
                else
                {
                    IEnumerable items = member.Value as IEnumerable;
                    if (items != null && !(member.Value is string))
                    {
                        text.Append("[\r\n");
                        int count = 0, written = 0;
                        foreach (object item in items) count++;
                        if (count == 0) text.Append("\r\n");
                        foreach (object item in items)
                        {
                            List<KeyValuePair<string, object>> itemMap = Members(item);
                            if (itemMap != null)
                            {
                                text.Append(' ', childIndent).Append("{\r\n");
                                WriteMembers(text, itemMap, childIndent + 4);
                                text.Append(' ', childIndent).Append('}');
                            }
                            else text.Append(' ', childIndent).Append(Scalar(item));
                            written++;
                            if (written < count) text.Append(',');
                            text.Append("\r\n");
                        }
                        text.Append(' ', childIndent - 4).Append(']');
                    }
                    else text.Append(Scalar(member.Value));
                }
                if (i + 1 < members.Count) text.Append(',');
                text.Append("\r\n");
            }
        }

        static void Compressed(StringBuilder text, object value)
        {
            List<KeyValuePair<string, object>> map = Members(value);
            if (map != null)
            {
                text.Append('{');
                for (int i = 0; i < map.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    text.Append('"').Append(Escape(map[i].Key)).Append("\":");
                    Compressed(text, map[i].Value);
                }
                text.Append('}');
                return;
            }
            IEnumerable items = value as IEnumerable;
            if (items != null && !(value is string))
            {
                text.Append('[');
                bool first = true;
                foreach (object item in items)
                {
                    if (!first) text.Append(',');
                    Compressed(text, item);
                    first = false;
                }
                text.Append(']');
                return;
            }
            text.Append(Scalar(value));
        }

        static List<KeyValuePair<string, object>> Members(object value)
        {
            List<KeyValuePair<string, object>> pairs = value as List<KeyValuePair<string, object>>;
            if (pairs != null) return pairs;
            DqixRow row = value as DqixRow;
            if (row != null)
            {
                List<KeyValuePair<string, object>> members = new List<KeyValuePair<string, object>>();
                foreach (KeyValuePair<string, object> pair in row) members.Add(pair);
                return members;
            }
            OrderedDictionary ordered = value as OrderedDictionary;
            if (ordered != null)
            {
                List<KeyValuePair<string, object>> members = new List<KeyValuePair<string, object>>();
                foreach (DictionaryEntry entry in ordered) members.Add(Pair(Convert.ToString(entry.Key, CultureInfo.InvariantCulture), entry.Value));
                return members;
            }
            return null;
        }

        static string Scalar(object value)
        {
            if (value == null) return "null";
            if (value is bool) return (bool)value ? "true" : "false";
            if (value is int) return ((int)value).ToString(CultureInfo.InvariantCulture);
            if (value is long) return ((long)value).ToString(CultureInfo.InvariantCulture);
            if (value is uint) return ((uint)value).ToString(CultureInfo.InvariantCulture);
            if (value is byte) return ((byte)value).ToString(CultureInfo.InvariantCulture);
            if (value is short) return ((short)value).ToString(CultureInfo.InvariantCulture);
            if (value is ushort) return ((ushort)value).ToString(CultureInfo.InvariantCulture);
            if (value is double) return ((double)value).ToString("R", CultureInfo.InvariantCulture);
            if (value is float) return ((float)value).ToString("R", CultureInfo.InvariantCulture);
            return "\"" + Escape(Convert.ToString(value, CultureInfo.InvariantCulture)) + "\"";
        }

        static string Escape(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            StringBuilder text = new StringBuilder(value.Length + 8);
            foreach (char character in value)
            {
                switch (character)
                {
                    case '\\': text.Append("\\\\"); break;
                    case '"': text.Append("\\\""); break;
                    case '\b': text.Append("\\b"); break;
                    case '\f': text.Append("\\f"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    // PowerShell 5.1 keeps an HTML-safe JSON body: these four are always escaped.
                    case '&': text.Append("\\u0026"); break;
                    case '\'': text.Append("\\u0027"); break;
                    case '<': text.Append("\\u003c"); break;
                    case '>': text.Append("\\u003e"); break;
                    default:
                        // PowerShell 5.1 escapes control characters only; other text stays literal.
                        if (character < ' ')
                            text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(character);
                        break;
                }
            }
            return text.ToString();
        }

        static KeyValuePair<string, object> Pair(string name, object value)
        {
            return new KeyValuePair<string, object>(name, value);
        }
    }
}
