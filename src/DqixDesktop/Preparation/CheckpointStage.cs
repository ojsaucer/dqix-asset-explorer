using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// Port of New-DqixRomCheckpoint.ps1: it validates the prepared library manifests and writes
    /// checkpoint/viewer-checkpoint.json with Status=validated and ArtifactValidated=true. The integrity
    /// body is the reachable part of Assert-DqixCatalogIntegrity (asset checks, occurrence checks, pixel
    /// checks), the OBG source-index checks, the resource package binding and its confirmation. The
    /// output bytes follow the script's ConvertTo-Json layout so the two can be compared directly.
    /// </summary>
    public static class CheckpointStage
    {
        public const string OutputDirectoryName = "checkpoint";
        public const string CheckpointName = "viewer-checkpoint.json";
        public const string IncompleteMarker = "INCOMPLETE.txt";
        public const string IncompleteText = "Checkpoint write in progress.";
        public const string LibraryDirectoryName = "TEXTURE_LIBRARY";

        const int ExpectedMapSources = 268;

        static readonly string[] RequiredManifests = new string[]
        {
            "assets.csv", "occurrences.csv", "candidates.csv", "review.csv", "summary.json"
        };

        // The script captures the hashes into a plain PowerShell hashtable. Its enumeration order is a
        // function of the bucket count, so the two reachable key sets are recorded here as measured:
        // six keys when obg-sources.csv exists, five when it does not.
        static readonly string[] InputOrderWithMaps = new string[]
        {
            "occurrences.csv", "review.csv", "summary.json", "obg-sources.csv", "assets.csv", "candidates.csv"
        };
        static readonly string[] InputOrderWithoutMaps = new string[]
        {
            "assets.csv", "occurrences.csv", "review.csv", "summary.json", "candidates.csv"
        };
        static readonly string[] ManifestOrder = new string[]
        {
            "assets.csv", "occurrences.csv", "candidates.csv", "review.csv", "summary.json", "obg-sources.csv"
        };

        static readonly string[] AssetKinds = new string[] { "nitro-texture", "sprite-part", "native-tile-sheet", "obg-tile" };
        static readonly string[] Languages = new string[] { "English", "Neutral" };

        /// <summary>
        /// A sprite part in French, Spanish, German or Italian is an applicable resource; the library stage
        /// keeps it and the candidates stage already dropped the parts whose bytes equal the English one's.
        /// </summary>
        static bool LanguageAccepted(string language, string kind)
        {
            return Array.IndexOf(Languages, language) >= 0 || String.Equals(kind, "sprite-part", StringComparison.Ordinal);
        }

        static readonly Regex PixelHash = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
        static readonly Regex SourceHash = new Regex("^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant);
        static readonly Regex IntegerText = new Regex("^[0-9]+$", RegexOptions.CultureInvariant);
        static readonly Regex DrivePath = new Regex("^[A-Za-z]:[\\\\/]", RegexOptions.CultureInvariant);
        static readonly Regex UnsafeSegmentChars = new Regex("[:<>\"|?*\\x00-\\x1f]", RegexOptions.CultureInvariant);
        static readonly Regex DeviceName = new Regex(
            "^(?i:CON|PRN|AUX|NUL|CONIN\\$|CONOUT\\$|COM[1-9\u00b9\u00b2\u00b3]|LPT[1-9\u00b9\u00b2\u00b3]) *(?:\\..*)?$",
            RegexOptions.CultureInvariant);

        public sealed class Summary
        {
            public int Assets;
            public int Occurrences;
            public int Manifests;
            public string CheckpointPath;
        }

        sealed class AssetEntry
        {
            public string Path;
            public string PixelHash;
            public int Width, Height;
            public int OccurrenceCount;
            public int Count;
        }

        /// <summary>The stage body: validate <paramref name="buildDirectory"/> and write a fresh output folder.</summary>
        public static Summary Run(string buildDirectory, string outputDirectory, string romSha256, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            string data = DqixPreparationFiles.LocalPath(buildDirectory);
            string manifests = DqixPreparationFiles.LocalPath(Path.Combine(data, LibraryDirectoryName));
            if (!Directory.Exists(manifests)) throw new InvalidDataException("Library manifest directory missing: " + manifests);
            // The pipeline passes the prepared data root as the source root; a map index needs it.
            string source = data;
            if (!Inside(manifests, source)) throw new InvalidDataException("Manifest directory escapes source root.");
            if (!String.IsNullOrEmpty(romSha256) && !SourceHash.IsMatch(romSha256)) throw new InvalidDataException("Invalid ROM SHA256.");
            if (String.IsNullOrEmpty(romSha256)) romSha256 = "";
            string output = AssertFreshOutput(outputDirectory, manifests);

            Dictionary<string, string> inputs = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] inputNames = new string[] { "assets.csv", "occurrences.csv", "candidates.csv", "review.csv", "summary.json", "obg-sources.csv" };
            string[] inputPaths = new string[inputNames.Length];
            string[] inputHashes = new string[inputNames.Length];
            for (int n = 0; n < inputNames.Length; n++)
            {
                string path = Path.Combine(manifests, inputNames[n]);
                if (File.Exists(path)) inputPaths[n] = path;
            }
            HashPaths(inputPaths, inputHashes, token);
            for (int n = 0; n < inputNames.Length; n++)
                if (inputPaths[n] != null) inputs[inputNames[n]] = inputHashes[n];
            foreach (string required in RequiredManifests)
                if (!inputs.ContainsKey(required)) throw new InvalidDataException("Required catalog manifest missing: " + required);

            Integrity integrity = AssertCatalogIntegrity(manifests, source, token);

            string mapIndex = Path.Combine(manifests, "obg-sources.csv");
            if (File.Exists(mapIndex)) AssertMapIndex(mapIndex, source, token);

            List<KeyValuePair<string, string>> manifestList = new List<KeyValuePair<string, string>>();
            string[] manifestPaths = new string[ManifestOrder.Length];
            string[] manifestHashes = new string[ManifestOrder.Length];
            bool[] manifestPresent = new bool[ManifestOrder.Length];
            for (int m = 0; m < ManifestOrder.Length; m++)
            {
                string name = ManifestOrder[m];
                if (!inputs.ContainsKey(name)) continue;
                string path = Path.Combine(manifests, name);
                // The captured set is frozen. A manifest that disappears after capture must fail
                // closed instead of being silently omitted from the checkpoint.
                if (!File.Exists(path)) throw new InvalidDataException("Manifest disappeared during validation: " + name);
                manifestPresent[m] = true;
                manifestPaths[m] = path;
            }
            HashPaths(manifestPaths, manifestHashes, token);
            for (int m = 0; m < ManifestOrder.Length; m++)
            {
                string name = ManifestOrder[m];
                if (inputs.ContainsKey(name))
                {
                    if (!String.Equals(manifestHashes[m], inputs[name], StringComparison.Ordinal))
                        throw new InvalidDataException("Manifest changed during validation.");
                    manifestList.Add(new KeyValuePair<string, string>(name, inputs[name]));
                }
                else if (File.Exists(Path.Combine(manifests, name)))
                {
                    throw new InvalidDataException("Manifest appeared during validation: " + name);
                }
            }
            if (manifestList.Count != inputs.Count) throw new InvalidDataException("Manifest set changed during validation.");

            List<KeyValuePair<string, object>> checkpoint = new List<KeyValuePair<string, object>>();
            checkpoint.Add(Pair("SchemaVersion", 1));
            checkpoint.Add(Pair("Status", "validated"));
            checkpoint.Add(Pair("ArtifactValidated", true));
            checkpoint.Add(Pair("CoverageAudited", false));
            checkpoint.Add(Pair("FullyExported", false));
            checkpoint.Add(Pair("PublicationPerformed", false));
            checkpoint.Add(Pair("ManifestDirectory", PreparationPaths.Relative(data, manifests)));
            checkpoint.Add(Pair("DataWorkspace", PreparationPaths.Relative(data, source)));
            checkpoint.Add(Pair("RomSHA256", romSha256));
            checkpoint.Add(Pair("CanonicalAssets", integrity.Assets));
            checkpoint.Add(Pair("Occurrences", integrity.Occurrences));
            checkpoint.Add(Pair("PreservedBaselineAssets", 0));
            checkpoint.Add(Pair("PreservedBaselineOccurrences", 0));

            List<KeyValuePair<string, object>> orderedInputs = new List<KeyValuePair<string, object>>();
            string[] order = inputs.ContainsKey("obg-sources.csv") ? InputOrderWithMaps : InputOrderWithoutMaps;
            foreach (string name in order)
            {
                string hash;
                if (inputs.TryGetValue(name, out hash)) orderedInputs.Add(Pair(name, hash));
            }
            checkpoint.Add(Pair("Inputs", orderedInputs));

            List<object> manifestsNode = new List<object>();
            foreach (KeyValuePair<string, string> entry in manifestList)
            {
                List<KeyValuePair<string, object>> row = new List<KeyValuePair<string, object>>();
                row.Add(Pair("Name", entry.Key));
                row.Add(Pair("SHA256", entry.Value));
                manifestsNode.Add(row);
            }
            checkpoint.Add(Pair("Manifests", manifestsNode));

            // The preparation pipeline always requests the resource package binding.
            checkpoint.Add(Pair("ResourcePackages", NewResourcePackageBinding(source, romSha256, token)));

            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, IncompleteMarker), IncompleteText + "\r\n", new UTF8Encoding(true));
            string text = PsJson(checkpoint);
            string checkpointPath = Path.Combine(output, CheckpointName);
            File.WriteAllText(checkpointPath, text, new UTF8Encoding(true));
            File.Delete(Path.Combine(output, IncompleteMarker));
            log("Wrote checkpoint: " + checkpointPath + " (assets=" + Text(integrity.Assets) + ", occurrences=" + Text(integrity.Occurrences) + ")");
            return new Summary
            {
                Assets = integrity.Assets,
                Occurrences = integrity.Occurrences,
                Manifests = manifestList.Count,
                CheckpointPath = checkpointPath
            };
        }

        sealed class Integrity
        {
            public int Assets, Occurrences, NativeImages;
        }

        sealed class AssetRowCheck
        {
            public Exception Failure;
            public string Id, Path, PixelHash;
            public DqixTexturePixels Pixels;
            public int Width, Height, OccurrenceCount;
        }

        sealed class OccurrenceRowCheck
        {
            public Exception Failure;
            public AssetEntry Entry;
        }

        static void HashPaths(string[] paths, string[] hashes, CancellationToken token)
        {
            if (paths.Length == 0) return;
            System.Threading.Tasks.ParallelOptions options = new System.Threading.Tasks.ParallelOptions();
            options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            System.Threading.Tasks.Parallel.For(0, paths.Length, options, delegate(int index)
            {
                token.ThrowIfCancellationRequested();
                if (paths[index] != null) hashes[index] = DqixPreparationFiles.Hash(paths[index], token);
            });
        }

        static string CachedFileHash(Dictionary<string, string> hashes, object gate, string path, CancellationToken token)
        {
            string actual;
            lock (gate) if (hashes.TryGetValue(path, out actual)) return actual;
            string computed = DqixPreparationFiles.Hash(path, token);
            lock (gate)
            {
                if (hashes.TryGetValue(path, out actual)) return actual;
                hashes.Add(path, computed);
                return computed;
            }
        }

        /// <summary>
        /// The reachable part of Assert-DqixCatalogIntegrity: every canonical asset row and every
        /// occurrence row, including the pixel identity and the native source fingerprint. The rows
        /// are decoded and hashed in parallel; the checks and error reports still run in row order.
        /// </summary>
        static Integrity AssertCatalogIntegrity(string manifests, string source, CancellationToken token)
        {
            List<string[]> assets = CandidateStage.ReadCsv(Path.Combine(manifests, "assets.csv"));
            List<string[]> occurrences = CandidateStage.ReadCsv(Path.Combine(manifests, "occurrences.csv"));
            int assetCount = Math.Max(0, assets.Count - 1), occurrenceCount = Math.Max(0, occurrences.Count - 1);
            if (assetCount == 0 || occurrenceCount == 0) throw new InvalidDataException("A validated catalog must contain assets and occurrences.");

            Dictionary<string, int> assetIndex = Index(assets[0]);
            Dictionary<string, int> occurrenceIndex = Index(occurrences[0]);
            Dictionary<string, AssetEntry> byId = new Dictionary<string, AssetEntry>(StringComparer.Ordinal);
            HashSet<string> pixelHashes = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> sourceHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            object hashGate = new object();

            AssetRowCheck[] assetChecks = new AssetRowCheck[assetCount];
            System.Threading.Tasks.ParallelOptions options = new System.Threading.Tasks.ParallelOptions();
            options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            System.Threading.Tasks.Parallel.For(1, assets.Count, options, delegate(int i)
            {
                token.ThrowIfCancellationRequested();
                AssetRowCheck check = new AssetRowCheck();
                assetChecks[i - 1] = check;
                try
                {
                    string[] row = assets[i];
                    string id = Cell(row, assetIndex, "AssetId");
                    string pixelHash = Cell(row, assetIndex, "PixelHash");
                    check.Id = id;
                    if (String.IsNullOrEmpty(id) || pixelHash == null || !PixelHash.IsMatch(pixelHash) ||
                        !LanguageAccepted(Cell(row, assetIndex, "Language"), Cell(row, assetIndex, "Kind")) ||
                        Array.IndexOf(AssetKinds, Cell(row, assetIndex, "Kind")) < 0 ||
                        String.IsNullOrEmpty(Cell(row, assetIndex, "Source")) ||
                        String.IsNullOrEmpty(Cell(row, assetIndex, "SourcePath")) ||
                        String.IsNullOrEmpty(Cell(row, assetIndex, "OriginalId")) ||
                        String.IsNullOrEmpty(Cell(row, assetIndex, "Evidence")) ||
                        String.IsNullOrEmpty(Cell(row, assetIndex, "Layout")))
                        throw new InvalidDataException("Invalid or duplicate canonical asset/provenance.");
                    string path = CanonicalPath(manifests, Cell(row, assetIndex, "Path"));
                    DqixTexturePixels pixels = DqixTextureCatalog.Read(path);
                    if (!String.Equals(pixels.Hash, pixelHash, StringComparison.Ordinal) ||
                        pixels.Width != Integer(row, assetIndex, "Width") ||
                        pixels.Height != Integer(row, assetIndex, "Height"))
                        throw new InvalidDataException("Canonical pixel identity/dimensions or deduplication differs.");
                    DqixTextureCatalog.Read(CanonicalPath(manifests, Cell(row, assetIndex, "ThumbnailPath")));
                    VerifySource(row, assetIndex, source, sourceHashes, hashGate, token);
                    check.Id = id;
                    check.Path = path;
                    check.PixelHash = pixels.Hash;
                    check.Pixels = pixels;
                    check.Width = pixels.Width;
                    check.Height = pixels.Height;
                    check.OccurrenceCount = Integer(row, assetIndex, "OccurrenceCount");
                }
                catch (Exception failure) { check.Failure = failure; }
            });

            for (int i = 0; i < assetChecks.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                AssetRowCheck check = assetChecks[i];
                if (check.Id != null && byId.ContainsKey(check.Id))
                    throw new InvalidDataException("Invalid or duplicate canonical asset/provenance.");
                if (check.Failure != null) throw check.Failure;
                if (!pixelHashes.Add(check.PixelHash))
                    throw new InvalidDataException("Canonical pixel identity/dimensions or deduplication differs.");
                byId.Add(check.Id, new AssetEntry
                {
                    Path = check.Path,
                    PixelHash = check.PixelHash,
                    Width = check.Width,
                    Height = check.Height,
                    OccurrenceCount = check.OccurrenceCount
                });
            }

            OccurrenceRowCheck[] occurrenceChecks = new OccurrenceRowCheck[occurrenceCount];
            System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<DqixTexturePixels>> images =
                new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<DqixTexturePixels>>(StringComparer.OrdinalIgnoreCase);
            System.Threading.Tasks.Parallel.For(1, occurrences.Count, options, delegate(int i)
            {
                token.ThrowIfCancellationRequested();
                OccurrenceRowCheck check = new OccurrenceRowCheck();
                occurrenceChecks[i - 1] = check;
                try
                {
                    string[] row = occurrences[i];
                    string id = Cell(row, occurrenceIndex, "AssetId");
                    AssetEntry entry;
                    if (String.IsNullOrEmpty(id) || !byId.TryGetValue(id, out entry))
                        throw new InvalidDataException("Occurrence has no canonical asset.");
                    if (!String.Equals(CanonicalPath(manifests, Cell(row, occurrenceIndex, "CanonicalPath")), entry.Path, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Occurrence canonical path differs.");
                    if (String.IsNullOrEmpty(Cell(row, occurrenceIndex, "Source")) ||
                        String.IsNullOrEmpty(Cell(row, occurrenceIndex, "OriginalId")) ||
                        String.IsNullOrEmpty(Cell(row, occurrenceIndex, "Evidence")) ||
                        String.IsNullOrEmpty(Cell(row, occurrenceIndex, "Layout")))
                        throw new InvalidDataException("Occurrence lacks native provenance.");
                    string native = NativePath(source, Cell(row, occurrenceIndex, "ImagePath"));
                    VerifySource(row, occurrenceIndex, source, sourceHashes, hashGate, token);
                    DqixTexturePixels pixels = images.GetOrAdd(native, delegate(string path)
                    {
                        return new Lazy<DqixTexturePixels>(delegate { return DqixTextureCatalog.Read(path); }, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
                    }).Value;
                    if (!String.Equals(pixels.Hash, entry.PixelHash, StringComparison.Ordinal) ||
                        pixels.Width != entry.Width || pixels.Height != entry.Height)
                        throw new InvalidDataException("Occurrence native pixels differ from canonical asset.");
                    check.Entry = entry;
                }
                catch (Exception failure) { check.Failure = failure; }
            });

            for (int i = 0; i < occurrenceChecks.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                OccurrenceRowCheck check = occurrenceChecks[i];
                if (check.Failure != null) throw check.Failure;
                check.Entry.Count++;
            }

            foreach (AssetEntry entry in byId.Values)
                if (entry.Count < 1 || entry.Count != entry.OccurrenceCount)
                    throw new InvalidDataException("Canonical occurrence count differs.");

            return new Integrity { Assets = assetCount, Occurrences = occurrenceCount, NativeImages = images.Count };
        }

        static string CanonicalPath(string manifests, string relative)
        {
            if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Canonical paths must be relative.");
            string full = DqixPreparationFiles.LocalPath(Path.Combine(manifests, relative));
            if (!Inside(full, manifests) || String.Equals(full, manifests, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Canonical path escapes manifests.");
            return full;
        }

        static string NativePath(string source, string path)
        {
            if (String.IsNullOrEmpty(path)) throw new InvalidDataException("Missing native input: ");
            string full = PreparationPaths.Resolve(source, path);
            if (!Inside(full, source)) throw new InvalidDataException("Native input escapes source root.");
            if (!File.Exists(full)) throw new InvalidDataException("Missing native input: " + full);
            return full;
        }

        static void VerifySource(string[] row, Dictionary<string, int> index, string source, Dictionary<string, string> hashes, object gate, CancellationToken token)
        {
            string expected = Cell(row, index, "SourceSHA256");
            if (expected == null || !SourceHash.IsMatch(expected)) throw new InvalidDataException("Missing native source fingerprint.");
            string path = NativePath(source, Cell(row, index, "SourcePath"));
            string actual = CachedFileHash(hashes, gate, path, token);
            if (!String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Native source hash differs from its catalog identity.");
        }

        /// <summary>Port of the OBG index block: 268 rows, unique identities, contained paths, native layout.</summary>
        static void AssertMapIndex(string mapIndex, string source, CancellationToken token)
        {
            List<string[]> rows = CandidateStage.ReadCsv(mapIndex);
            int count = Math.Max(0, rows.Count - 1);
            if (count != ExpectedMapSources) throw new InvalidDataException("OBG index must contain 268-source inventory rows.");
            Dictionary<string, int> index = Index(rows[0]);
            bool hasId = index.ContainsKey("Id"), hasOriginalId = index.ContainsKey("OriginalId");
            bool hasPalette = index.ContainsKey("PaletteOffset"), hasPixel = index.ContainsKey("PixelOffset"), hasScreen = index.ContainsKey("ScreenOffset");
            HashSet<string> sources = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> originalIds = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                string[] row = rows[i];
                string identity = Cell(row, index, "Source");
                if (String.IsNullOrWhiteSpace(identity) || !sources.Add(identity))
                    throw new InvalidDataException("OBG index has missing or duplicate Source identities.");
                if (hasId) RequireUnique(ids, Cell(row, index, "Id"), "OBG index has missing or duplicate Id identities.");
                if (hasOriginalId) RequireUnique(originalIds, Cell(row, index, "OriginalId"), "OBG index has missing or duplicate OriginalId identities.");

                string mapPath = Cell(row, index, "SourcePath");
                if (String.IsNullOrEmpty(mapPath)) throw new InvalidDataException("OBG index row has no SourcePath.");
                string path;
                if (Path.IsPathRooted(mapPath))
                {
                    // Only fully qualified local drive paths: drive-relative and root-relative
                    // spellings depend on the process folder and are not the recorded contract.
                    if (!DrivePath.IsMatch(mapPath)) throw new InvalidDataException("Legacy OBG SourcePath must be a fully qualified local drive path.");
                    string pathRoot = Path.GetPathRoot(mapPath);
                    if (!SafeRelativePath(mapPath.Substring(pathRoot.Length)))
                        throw new InvalidDataException("Legacy OBG SourcePath contains unsafe path segments.");
                    path = PreparationPaths.Resolve(source, mapPath);
                    if (!Inside(path, source)) throw new InvalidDataException("Legacy absolute OBG source escapes the prepared data workspace.");
                    ManagedRelativePath(path, source, "Legacy OBG SourcePath");
                }
                else
                {
                    path = ResolveSafeRelativePath(source, mapPath, "OBG SourcePath");
                }
                if (!paths.Add(path)) throw new InvalidDataException("OBG index contains duplicate resolved source paths.");
                string expected = Cell(row, index, "SourceSHA256");
                if (!File.Exists(path) || expected == null || !SourceHash.IsMatch(expected))
                    throw new InvalidDataException("OBG index source identity is invalid or changed.");
                byte[] bytes = File.ReadAllBytes(path);
                if (!String.Equals(Sha256Hex(bytes), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("OBG index source identity is invalid or changed.");
                DqixObg.Resource native = DqixObg.Read(bytes);
                foreach (string field in new string[] { "Width", "Height", "TileCount" })
                {
                    string text = Cell(row, index, field);
                    if (text == null || !IntegerText.IsMatch(text))
                        throw new InvalidDataException("OBG index native layout fields must be integers.");
                }
                if (native.WidthTiles * 8 != Integer(row, index, "Width") ||
                    native.HeightTiles * 8 != Integer(row, index, "Height") ||
                    native.TileCount != Integer(row, index, "TileCount"))
                    throw new InvalidDataException("OBG index native layout changed.");
                if (hasPalette && !OffsetMatches(row, index, "PaletteOffset", native.PaletteOffset)) throw new InvalidDataException("OBG index native layout offsets changed.");
                if (hasPixel && !OffsetMatches(row, index, "PixelOffset", native.PixelOffset)) throw new InvalidDataException("OBG index native layout offsets changed.");
                if (hasScreen && !OffsetMatches(row, index, "ScreenOffset", native.ScreenOffset)) throw new InvalidDataException("OBG index native layout offsets changed.");
            }
        }

        static void RequireUnique(HashSet<string> seen, string value, string message)
        {
            if (String.IsNullOrWhiteSpace(value) || !seen.Add(value)) throw new InvalidDataException(message);
        }

        static bool OffsetMatches(string[] row, Dictionary<string, int> index, string field, int native)
        {
            string text = Cell(row, index, field);
            return text != null && IntegerText.IsMatch(text) && Integer(row, index, field) == native;
        }

        // ---- resource package binding (port of New-DqixResourcePackageBinding) ----

        // Canonical text shared with Get-DqixResourcePackageFingerprint in DqixResourcePackages.ps1.
        // It binds each package manifest digest, each stage receipt pin (which covers the stage
        // identity, dependencies and output file hashes), and the extraction receipt pin. Global
        // build labels from the receipts are not part of this digest.
        static string BindingFingerprint(string romSha256, string extractionPin, Dictionary<string, string> packageLines)
        {
            string text = "dqix-resource-packages-1\n" + romSha256.ToLowerInvariant() + "\n" + extractionPin.ToLowerInvariant() + "\n" +
                packageLines["fonts"] + "\n" + packageLines["symbols"];
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        static List<KeyValuePair<string, object>> NewResourcePackageBinding(string dataWorkspace, string romSha256, CancellationToken token)
        {
            string root = DqixPreparationFiles.LocalPath(dataWorkspace);
            List<object> packages = new List<object>();
            Dictionary<string, string> packageLines = new Dictionary<string, string>(StringComparer.Ordinal);
            string[][] specs = new string[][]
            {
                new string[] { "fonts", "FONT_MASK_LIBRARY" },
                new string[] { "symbols", "SYMBOL_LIBRARY_ROM" }
            };
            foreach (string[] spec in specs)
            {
                token.ThrowIfCancellationRequested();
                string receiptName = "stage-" + spec[0] + ".json";
                string receiptPath = DqixPreparationFiles.LocalPath(Path.Combine(root, receiptName));
                string manifestPath = DqixPreparationFiles.LocalPath(Path.Combine(root, spec[1] + "\\manifest.json"));
                string manifestHash = DqixPreparationFiles.Hash(manifestPath, token);
                string receiptPin = DqixPreparationFiles.ReceiptPin(receiptPath, token);
                packageLines[spec[0]] = spec[0] + ":" + spec[1] + ":" + manifestHash.ToLowerInvariant() + ":" + receiptPin.ToLowerInvariant();
                List<KeyValuePair<string, object>> package = new List<KeyValuePair<string, object>>();
                package.Add(Pair("Kind", spec[0]));
                package.Add(Pair("Directory", spec[1]));
                package.Add(Pair("ManifestSHA256", manifestHash));
                package.Add(Pair("Receipt", receiptName));
                package.Add(Pair("ReceiptSHA256", receiptPin));
                packages.Add(package);
            }
            string extractionPath = DqixPreparationFiles.LocalPath(Path.Combine(root, "stage-extraction.json"));
            string extractionPin = DqixPreparationFiles.ReceiptPin(extractionPath, token);
            string fingerprint = BindingFingerprint(romSha256, extractionPin, packageLines);
            List<KeyValuePair<string, object>> binding = new List<KeyValuePair<string, object>>();
            binding.Add(Pair("SchemaVersion", 1));
            binding.Add(Pair("Kind", "dqix-rom-resource-packages"));
            binding.Add(Pair("RomSHA256", romSha256));
            binding.Add(Pair("Fingerprint", fingerprint));
            binding.Add(Pair("Packages", packages));
            binding.Add(Pair("ExtractionReceiptSHA256", extractionPin));
            ConfirmResourcePackages(root, romSha256, binding, token);
            return binding;
        }

        // ---- resource package confirmation (port of Confirm-DqixResourcePackages) ----

        static void ConfirmResourcePackages(string root, string romSha256, List<KeyValuePair<string, object>> binding, CancellationToken token)
        {
            List<object> packages = ArrayNode(binding, "Packages");
            if (romSha256 == null || !SourceHash.IsMatch(romSha256) ||
                Number(binding, "SchemaVersion") != 1 || !String.Equals(Text(binding, "Kind"), "dqix-rom-resource-packages", StringComparison.Ordinal) ||
                !String.Equals(Text(binding, "RomSHA256"), romSha256, StringComparison.Ordinal) ||
                Text(binding, "Fingerprint") == null || !SourceHash.IsMatch(Text(binding, "Fingerprint")) ||
                packages.Count != 2)
                throw new InvalidDataException("Invalid ROM resource package binding.");
            string fingerprint = Text(binding, "Fingerprint");
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            string extractionPath = DqixPreparationFiles.LocalPath(Path.Combine(root, "stage-extraction.json"));
            string extractionPin = Text(binding, "ExtractionReceiptSHA256");
            if (extractionPin == null || !SourceHash.IsMatch(extractionPin) ||
                !DqixPreparationFiles.ReceiptPinMatches(extractionPath, extractionPin, token))
                throw new InvalidDataException("Extraction receipt differs from resource checkpoint pin.");
            Dictionary<string, object> extraction = ReadObject(extractionPath);
            string extractionFingerprint = Value(extraction, "Fingerprint");
            if (Number(extraction, "SchemaVersion") != 1 || !String.Equals(Value(extraction, "Stage"), "extraction", StringComparison.Ordinal) ||
                !String.Equals(Value(extraction, "RomSHA256"), romSha256, StringComparison.Ordinal) ||
                extractionFingerprint == null || !SourceHash.IsMatch(extractionFingerprint))
                throw new InvalidDataException("Resource extraction receipt identity differs.");
            Dictionary<string, object> fontsReceipt = ReadObject(DqixPreparationFiles.LocalPath(Path.Combine(root, "stage-fonts.json")));
            Dictionary<string, object> symbolsReceipt = ReadObject(DqixPreparationFiles.LocalPath(Path.Combine(root, "stage-symbols.json")));
            string extractionStageKey = Value(extraction, "StageKey");
            if (extractionStageKey == null || !SourceHash.IsMatch(extractionStageKey))
                throw new InvalidDataException("Resource extraction receipt stage key is invalid.");
            foreach (Dictionary<string, object> receipt in new Dictionary<string, object>[] { fontsReceipt, symbolsReceipt })
            {
                string ownKey = Value(receipt, "StageKey");
                if (ownKey == null || !SourceHash.IsMatch(ownKey))
                    throw new InvalidDataException("Resource stage key is invalid.");
                object upstreamValue;
                Dictionary<string, object> upstream = receipt.TryGetValue("UpstreamKeys", out upstreamValue) ? upstreamValue as Dictionary<string, object> : null;
                string upstreamKey = upstream != null ? Value(upstream, "extraction") : null;
                if (upstreamKey == null || !SourceHash.IsMatch(upstreamKey) || !String.Equals(upstreamKey, extractionStageKey, StringComparison.Ordinal))
                    throw new InvalidDataException("Resource extraction receipt stage key differs from the resource stages.");
            }
            Dictionary<string, string> originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (object item in ArrayField(extraction, "Files"))
            {
                token.ThrowIfCancellationRequested();
                Dictionary<string, object> file = item as Dictionary<string, object>;
                if (file == null) throw new InvalidDataException("Invalid/duplicate extraction source record.");
                string path = Value(file, "Path"), hash = Value(file, "SHA256");
                if (!SafeRelativePath(path) || path == null || !path.StartsWith("UNPACKED\\", StringComparison.Ordinal) ||
                    hash == null || !SourceHash.IsMatch(hash) || originals.ContainsKey(path))
                    throw new InvalidDataException("Invalid/duplicate extraction source record.");
                originals.Add(path, hash);
            }
            Dictionary<string, string> packageLines = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (object item in packages)
            {
                token.ThrowIfCancellationRequested();
                List<KeyValuePair<string, object>> package = item as List<KeyValuePair<string, object>>;
                if (package == null) throw new InvalidDataException("Invalid resource package identity/pin.");
                string kind = Text(package, "Kind");
                string directory;
                if (String.Equals(kind, "fonts", StringComparison.Ordinal)) directory = "FONT_MASK_LIBRARY";
                else if (String.Equals(kind, "symbols", StringComparison.Ordinal)) directory = "SYMBOL_LIBRARY_ROM";
                else throw new InvalidDataException("Unknown resource package kind.");
                string manifestPin = Text(package, "ManifestSHA256"), receiptPin = Text(package, "ReceiptSHA256");
                if (!seen.Add(kind) || !String.Equals(Text(package, "Directory"), directory, StringComparison.Ordinal) ||
                    !String.Equals(Text(package, "Receipt"), "stage-" + kind + ".json", StringComparison.Ordinal) ||
                    manifestPin == null || !SourceHash.IsMatch(manifestPin) ||
                    receiptPin == null || !SourceHash.IsMatch(receiptPin))
                    throw new InvalidDataException("Invalid resource package identity/pin.");
                string receiptPath = DqixPreparationFiles.LocalPath(Path.Combine(root, Text(package, "Receipt")));
                if (!DqixPreparationFiles.ReceiptPinMatches(receiptPath, receiptPin, token))
                    throw new InvalidDataException("Resource stage receipt hash changed.");
                Dictionary<string, object> receipt = ReadObject(receiptPath);
                List<object> files = ArrayField(receipt, "Files");
                string receiptFingerprint = Value(receipt, "Fingerprint");
                if (Number(receipt, "SchemaVersion") != 1 || !String.Equals(Value(receipt, "Stage"), kind, StringComparison.Ordinal) ||
                    !String.Equals(Value(receipt, "RomSHA256"), romSha256, StringComparison.Ordinal) ||
                    receiptFingerprint == null || !SourceHash.IsMatch(receiptFingerprint) || files.Count == 0)
                    throw new InvalidDataException("Resource stage receipt identity differs from checkpoint.");
                string target = DqixPreparationFiles.LocalPath(Path.Combine(root, directory));
                if (File.Exists(Path.Combine(target, "INCOMPLETE.txt"))) throw new InvalidDataException("Resource package is incomplete.");
                string[] paths = new string[files.Count];
                string[] hashes = new string[files.Count];
                for (int i = 0; i < files.Count; i++)
                {
                    Dictionary<string, object> file = files[i] as Dictionary<string, object>;
                    if (file == null) throw new InvalidDataException("Resource stage receipt identity differs from checkpoint.");
                    paths[i] = Value(file, "Path");
                    hashes[i] = Value(file, "SHA256");
                }
                DqixPreparationFiles.Verify(target, root, paths, hashes, token);
                string manifestPath = DqixPreparationFiles.LocalPath(Path.Combine(target, "manifest.json"));
                string manifestHash = DqixPreparationFiles.Hash(manifestPath, token);
                if (!String.Equals(manifestHash, manifestPin, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Resource manifest differs from checkpoint pin.");
                Dictionary<string, object> manifest = ReadObject(manifestPath);
                List<object> sources = ArrayField(manifest, "Sources");
                if (sources.Count == 0) throw new InvalidDataException("Resource package has no bound sources.");
                foreach (object entry in sources)
                {
                    token.ThrowIfCancellationRequested();
                    Dictionary<string, object> resourceSource = entry as Dictionary<string, object>;
                    if (resourceSource == null) throw new InvalidDataException("Unsafe resource source path/hash.");
                    string path = Value(resourceSource, "Path"), hash = Value(resourceSource, "SHA256");
                    if (!SafeRelativePath(path) || hash == null || !SourceHash.IsMatch(hash))
                        throw new InvalidDataException("Unsafe resource source path/hash.");
                    string sourcePath = ResolveSafeRelativePath(root, path, "Resource source");
                    if (path != null && path.StartsWith("UNPACKED\\", StringComparison.Ordinal))
                    {
                        string original;
                        if (!originals.TryGetValue(path, out original) || !String.Equals(original, hash, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Resource source differs from original ROM extraction receipt.");
                    }
                    if (!String.Equals(DqixPreparationFiles.Hash(sourcePath, token), hash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("ROM resource source hash changed.");
                }
                if (!DqixPreparationFiles.ReceiptPinMatches(receiptPath, receiptPin, token) ||
                    !String.Equals(DqixPreparationFiles.Hash(manifestPath, token), manifestPin, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Resource binding changed during verification.");
                string canonicalReceiptPin = DqixPreparationFiles.ReceiptPin(receiptPath, token);
                packageLines[kind] = kind + ":" + directory + ":" + manifestHash.ToLowerInvariant() + ":" + canonicalReceiptPin.ToLowerInvariant();
            }
            if (!DqixPreparationFiles.ReceiptPinMatches(extractionPath, extractionPin, token))
                throw new InvalidDataException("Extraction receipt changed during resource verification.");
            string canonicalExtractionPin = DqixPreparationFiles.ReceiptPin(extractionPath, token);
            string expectedFingerprint = BindingFingerprint(romSha256, canonicalExtractionPin, packageLines);
            if (!String.Equals(fingerprint, expectedFingerprint, StringComparison.Ordinal))
            {
                // Older checkpoints bound the shared receipt Fingerprint label instead of the output
                // digest. Accept them only while both resource receipts still name that same label;
                // all stage keys, receipt pins, manifests, sources and outputs above are verified.
                if (!String.Equals(Value(fontsReceipt, "Fingerprint"), fingerprint, StringComparison.Ordinal) ||
                    !String.Equals(Value(symbolsReceipt, "Fingerprint"), fingerprint, StringComparison.Ordinal))
                    throw new InvalidDataException("Resource package binding fingerprint differs.");
            }
        }

        // ---- path guards, kept as guards ----

        static string AssertFreshOutput(string path, string protectedRoot)
        {
            string full = DqixPreparationFiles.LocalPath(path);
            if (full.TrimEnd('\\').Length <= 3 || Directory.Exists(full) || File.Exists(full))
                throw new InvalidDataException("Output must be a fresh dedicated directory: " + full);
            string root = DqixPreparationFiles.LocalPath(protectedRoot);
            if (Inside(full, root) || Inside(root, full)) throw new InvalidDataException("Output overlaps protected inputs: " + root);
            return full;
        }

        static bool Inside(string path, string root)
        {
            string trimmed = Path.GetFullPath(root).TrimEnd('\\');
            string full = Path.GetFullPath(path).TrimEnd('\\');
            return full.Equals(trimmed, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(trimmed + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static bool SafeRelativePath(string relativePath)
        {
            if (String.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return false;
            if (relativePath.StartsWith("\\\\", StringComparison.Ordinal) || Regex.IsMatch(relativePath, "^[A-Za-z]:")) return false;
            foreach (string segment in relativePath.Split(new char[] { '\\', '/' }))
            {
                if (segment.Length == 0 || segment == "." || segment == "..") return false;
                if (UnsafeSegmentChars.IsMatch(segment)) return false;
                if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal)) return false;
                if (DeviceName.IsMatch(segment)) return false;
            }
            return true;
        }

        static string ManagedRelativePath(string path, string root, string label)
        {
            string full = DqixPreparationFiles.LocalPath(path);
            string rootPath = DqixPreparationFiles.LocalPath(root);
            if (!Inside(full, rootPath)) throw new InvalidDataException(label + " is outside its managed root.");
            string basePath = rootPath.TrimEnd('\\');
            if (full.Equals(basePath, StringComparison.OrdinalIgnoreCase)) return "";
            string relative = full.Substring(basePath.Length).TrimStart('\\');
            if (!SafeRelativePath(relative)) throw new InvalidDataException(label + " is not representable as a safe relative path.");
            return relative;
        }

        static string ResolveSafeRelativePath(string root, string relativePath, string label)
        {
            if (!SafeRelativePath(relativePath)) throw new InvalidDataException(label + " must be a safe relative path.");
            string rootPath = DqixPreparationFiles.LocalPath(root);
            string resolved = DqixPreparationFiles.LocalPath(Path.Combine(rootPath, relativePath.Replace('/', '\\')));
            if (!Inside(resolved, rootPath) || resolved.Equals(rootPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(label + " escapes its managed root.");
            return resolved;
        }

        // ---- CSV and JSON helpers ----

        static Dictionary<string, int> Index(string[] header)
        {
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) if (!index.ContainsKey(header[i])) index[header[i]] = i;
            return index;
        }

        static string Cell(string[] row, Dictionary<string, int> index, string name)
        {
            int position;
            if (!index.TryGetValue(name, out position)) throw new InvalidDataException("Catalog column missing: " + name);
            return position < row.Length ? row[position] : "";
        }

        static int Integer(string[] row, Dictionary<string, int> index, string name)
        {
            int value;
            if (!Int32.TryParse(Cell(row, index, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException("Catalog integer column is not a number: " + name);
            return value;
        }

        static Dictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path)) throw new InvalidDataException("Required stage record missing: " + path);
            Dictionary<string, object> root = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("Stage record is not a JSON object: " + path);
            return root;
        }

        static string Value(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static double Number(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null) return 0;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }

        static List<object> ArrayField(Dictionary<string, object> row, string name)
        {
            object value;
            if (row.TryGetValue(name, out value))
            {
                object[] items = value as object[];
                if (items != null) return new List<object>(items);
                System.Collections.IEnumerable sequence = value as System.Collections.IEnumerable;
                if (sequence != null && !(value is string))
                {
                    List<object> list = new List<object>();
                    foreach (object item in sequence) list.Add(item);
                    return list;
                }
            }
            return new List<object>();
        }

        static string Text(List<KeyValuePair<string, object>> node, string name)
        {
            foreach (KeyValuePair<string, object> pair in node)
                if (pair.Key == name) return pair.Value as string;
            return null;
        }

        static double Number(List<KeyValuePair<string, object>> node, string name)
        {
            foreach (KeyValuePair<string, object> pair in node)
                if (pair.Key == name) return Convert.ToDouble(pair.Value, CultureInfo.InvariantCulture);
            return 0;
        }

        static List<object> ArrayNode(List<KeyValuePair<string, object>> node, string name)
        {
            foreach (KeyValuePair<string, object> pair in node)
            {
                List<object> list = pair.Value as List<object>;
                if (pair.Key == name && list != null) return list;
            }
            return new List<object>();
        }

        static KeyValuePair<string, object> Pair(string name, object value)
        {
            return new KeyValuePair<string, object>(name, value);
        }

        static string Text(int value) { return value.ToString(CultureInfo.InvariantCulture); }

        static string Sha256Hex(byte[] bytes)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                StringBuilder text = new StringBuilder(64);
                foreach (byte value in sha.ComputeHash(bytes)) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        /// <summary>
        /// Windows PowerShell 5.1 ConvertTo-Json layout: four spaces at the root, a nested container
        /// indented by the parent indent plus nine plus the property-name length, and each closing
        /// bracket four spaces to the left of its members.
        /// </summary>
        static string PsJson(List<KeyValuePair<string, object>> root)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n");
            WriteMembers(text, root, 4);
            text.Append("}\r\n");
            return text.ToString();
        }

        static void WriteMembers(StringBuilder text, List<KeyValuePair<string, object>> members, int indent)
        {
            for (int i = 0; i < members.Count; i++)
            {
                KeyValuePair<string, object> member = members[i];
                text.Append(' ', indent).Append('"').Append(Escape(member.Key)).Append("\":  ");
                WriteValue(text, member.Value, indent + 9 + member.Key.Length);
                if (i + 1 < members.Count) text.Append(',');
                text.Append("\r\n");
            }
        }

        static void WriteValue(StringBuilder text, object value, int memberIndent)
        {
            List<KeyValuePair<string, object>> map = value as List<KeyValuePair<string, object>>;
            if (map != null)
            {
                text.Append("{\r\n");
                WriteMembers(text, map, memberIndent);
                text.Append(' ', memberIndent - 4).Append('}');
                return;
            }
            List<object> items = value as List<object>;
            if (items != null)
            {
                text.Append("[\r\n");
                if (items.Count == 0) text.Append("\r\n");
                for (int i = 0; i < items.Count; i++)
                {
                    List<KeyValuePair<string, object>> item = items[i] as List<KeyValuePair<string, object>>;
                    if (item != null)
                    {
                        text.Append(' ', memberIndent).Append("{\r\n");
                        WriteMembers(text, item, memberIndent + 4);
                        text.Append(' ', memberIndent).Append('}');
                    }
                    else text.Append(' ', memberIndent).Append(Scalar(items[i]));
                    if (i + 1 < items.Count) text.Append(',');
                    text.Append("\r\n");
                }
                text.Append(' ', memberIndent - 4).Append(']');
                return;
            }
            text.Append(Scalar(value));
        }

        static string Scalar(object value)
        {
            if (value == null) return "null";
            if (value is bool) return (bool)value ? "true" : "false";
            if (value is int) return ((int)value).ToString(CultureInfo.InvariantCulture);
            if (value is long) return ((long)value).ToString(CultureInfo.InvariantCulture);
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
    }
}
