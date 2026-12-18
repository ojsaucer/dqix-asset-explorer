using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// Port of Add-DqixReplacementMetadata.ps1: it adds portable, content-verified source identities and
    /// native replacement metadata to the context rows, writes the collector review rows plus one row for
    /// every mapping it could not prove, and a summary. Mapping never claims encoding support: every
    /// EncodingVerified stays false and the summary always says Complete=false.
    /// </summary>
    public static class MetadataStage
    {
        public const string OutputDirectoryName = "TEXTURE_METADATA";
        public const string CandidateRelative = "TEXTURE_CONTEXT\\candidates.csv";
        public const string ReviewRelative = "TEXTURE_CONTEXT\\review.csv";
        const string BlockedPrefix = "Replacement mapping blocked: ";
        const string SpriteLayout = "frame=(\\d+); part=(\\d+)";

        public sealed class Summary
        {
            public int CandidateOccurrences, MappedReadOnly, MappingBlocked;
            public string OutputDirectory;
        }

        // The candidate rows plus the six columns this stage appends, in the order Add-Member adds them.
        static readonly string[] Added = new string[]
        {
            "StableSourceKey", "SourceRelativePath", "SourceSHA256", "ArchiveChain", "ReplacementMetadata", "ReplacementReadiness"
        };

        static readonly string[] BlockedColumns = new string[] { "Source", "SourcePath", "OriginalId", "Reason" };

        sealed class Cache
        {
            public readonly Dictionary<string, string> Hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, DqixTextureEvidence.Resource> Resources = new Dictionary<string, DqixTextureEvidence.Resource>(StringComparer.Ordinal);
            public readonly Dictionary<string, DqixGraphics.Sprite> Sprites = new Dictionary<string, DqixGraphics.Sprite>(StringComparer.Ordinal);
            public readonly Dictionary<string, DqixGraphics.Tiles> Tiles = new Dictionary<string, DqixGraphics.Tiles>(StringComparer.Ordinal);
            public readonly Dictionary<string, DqixObg.Resource> Obgs = new Dictionary<string, DqixObg.Resource>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> Signatures = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public static Summary Run(string dataDirectory, string outputDirectory, Action<string> log, CancellationToken token)
        {
            string data = DqixPreparationFiles.LocalPath(dataDirectory).TrimEnd('\\');
            string input = Path.Combine(data, "TEXTURE_CONTEXT");
            string manifest = Path.Combine(input, "candidates.csv");
            if (!File.Exists(manifest)) throw new InvalidDataException("Metadata candidate manifest missing: " + manifest);
            string reviewPath = Path.Combine(input, "review.csv");
            if (!File.Exists(reviewPath)) throw new InvalidDataException("Metadata candidate review missing: " + reviewPath);
            string output = Path.GetFullPath(outputDirectory);
            // The script refuses an output folder that already exists, so a run never reuses or mixes one.
            if (Directory.Exists(output) || File.Exists(output))
                throw new InvalidDataException("Choose a fresh metadata directory: " + output);

            Dictionary<string, DqixRow> inventory = Inventory(data);
            Dictionary<string, DqixRow> bySourcePath = new Dictionary<string, DqixRow>(StringComparer.Ordinal);
            foreach (DqixRow record in inventory.Values)
                if (record.Has("Extension")) bySourcePath[record.Get("Path") ?? ""] = record;
            Dictionary<string, string[]> recovery = RecoveryResources(data);

            List<string[]> reviewTable = CandidateStage.ReadCsv(reviewPath);
            string[] reviewHeader = reviewTable.Count > 0 ? reviewTable[0] : BlockedColumns;
            List<DqixRow> reviews = new List<DqixRow>();

            List<string[]> table = CandidateStage.ReadCsv(manifest);
            if (table.Count == 0) throw new InvalidDataException("Metadata candidate manifest has no header: " + manifest);
            string[] header = table[0];
            // Resolve stored paths (new relative or old absolute) against the build for internal reads;
            // the output rows are written back relative to the build folder.
            List<int> rowPathColumns = new List<int>();
            for (int c = 0; c < header.Length; c++)
                if (header[c] == "ImagePath" || header[c] == "SourcePath" || header[c] == "PalettePath" || header[c] == "DecodedSourcePath") rowPathColumns.Add(c);
            for (int i = 1; i < table.Count; i++)
                foreach (int c in rowPathColumns)
                    if (c < table[i].Length && !String.IsNullOrEmpty(table[i][c])) table[i][c] = PreparationPaths.Resolve(data, table[i][c]);
            foreach (string[] reviewRow in reviewTable.Skip(1))
                for (int c = 0; c < reviewHeader.Length; c++)
                    if ((reviewHeader[c] == "SourcePath" || reviewHeader[c] == "ImagePath" || reviewHeader[c] == "PalettePath" || reviewHeader[c] == "DecodedSourcePath") &&
                        c < reviewRow.Length && !String.IsNullOrEmpty(reviewRow[c])) reviewRow[c] = PreparationPaths.Resolve(data, reviewRow[c]);
            for (int i = 1; i < reviewTable.Count; i++) reviews.Add(LibraryStage.RowOf(reviewTable[i], reviewHeader));
            List<string> columns = new List<string>(header);
            columns.AddRange(Added);

            Cache cache = new Cache();
            DqixRow[] rows = new DqixRow[table.Count - 1];
            string[] readinesses = new string[table.Count - 1];
            List<DqixRow>[] blockedReviews = new List<DqixRow>[table.Count - 1];
            int mapped = 0, blocked = 0;
            // Rows are independent metadata mappings. Decode, hash and build each row in parallel;
            // the blocked-review rows are merged in row order afterwards so saved output is identical.
            System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
            parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            parallelOptions.CancellationToken = token;
            System.Threading.Tasks.Parallel.For(1, table.Count, parallelOptions, delegate(int index)
            {
                token.ThrowIfCancellationRequested();
                DqixRow row = LibraryStage.RowOf(table[index], header);
                string source = row.Get("Source");
                string sourcePath = row.Get("SourcePath");
                string sourceKey = DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(source ?? ""));
                string relative = Relative(data, sourcePath ?? "");
                string sourceHash = Hash(cache, sourcePath ?? "");
                string[] chain = SplitChain(source);

                OrderedDictionary metadata = Ordered(
                    "SchemaVersion", 1,
                    "Source", source,
                    "SourceSHA256", sourceHash,
                    "Kind", row.Get("Kind"),
                    "OriginalArchiveMembers", new List<object>(chain),
                    "ArchiveMemberIndicesVerified", false,
                    "StableTargetKey", DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(
                        (source ?? "") + "|" + (row.Get("SourceTexture") ?? "") + "|" + (row.Get("Palette") ?? "") + "|" +
                        (row.Get("Kind") ?? "") + "|" + (row.Get("Layout") ?? ""))),
                    "SharedPaletteMustNotBeGloballyReplaced", true,
                    "PaletteSource", row.Get("PaletteSource"),
                    "PaletteRelativePath", "",
                    "PaletteSHA256", "",
                    "ApprovedImageRelativePath", Relative(data, row.Get("ImagePath") ?? ""),
                    "NativeLayout", row.Get("Layout"),
                    // The script strips this workspace's own prefix, so the value stays portable.
                    "Bindings", (row.Get("Bindings") ?? "").Replace(data + "\\", ""),
                    "EncodingVerified", false);

                string readiness = "MappedReadOnly";
                List<DqixRow> rowBlocked = new List<DqixRow>();
                try
                {
                    string palettePath = row.Get("PalettePath");
                    if (!String.IsNullOrEmpty(palettePath))
                    {
                        metadata["PaletteRelativePath"] = Relative(data, palettePath);
                        metadata["PaletteSHA256"] = Hash(cache, palettePath);
                    }
                    string decoded = sourcePath ?? "";
                    string originId = row.Get("OriginalId") ?? "";
                    if (originId.Contains(":alias:"))
                    {
                        originId = originId.Substring(originId.IndexOf(":alias:", StringComparison.Ordinal) + 7);
                        DqixRow canonical;
                        if (!inventory.TryGetValue(originId, out canonical))
                            throw new InvalidDataException("Archive alias canonical member metadata unavailable.");
                        decoded = canonical.Get("Path") ?? "";
                        metadata["ArchiveAliasOf"] = canonical.Get("Source");
                    }
                    string declared = row.Get("DecodedSourcePath");
                    string[] recovered;
                    if (!String.IsNullOrEmpty(declared)) decoded = declared;
                    else if (recovery.TryGetValue(originId, out recovered) && !String.IsNullOrEmpty(recovered[0])) decoded = recovered[0];
                    else
                    {
                        DqixRow record;
                        if (originId.StartsWith("TEXTURE_EXPORT:", StringComparison.Ordinal) && inventory.TryGetValue(originId, out record))
                        {
                            string extension = record.Get("Extension") ?? "";
                            if (String.Equals(record.Get("Status"), "unresolved", StringComparison.OrdinalIgnoreCase) &&
                                (extension == ".nsbmd" || extension == ".nsbtx" || extension == ".nsbtp"))
                            {
                                decoded = Path.Combine(data, "TEXTURE_COMPRESSED", record.Get("Parent") ?? "",
                                    (record.Get("Id") ?? "") + extension);
                                metadata["Compression"] = "LZ10";
                            }
                        }
                    }
                    metadata["DecodedRelativePath"] = Relative(data, decoded);
                    metadata["DecodedSHA256"] = Hash(cache, decoded);
                    if (recovery.TryGetValue(originId, out recovered))
                    {
                        if (!String.IsNullOrEmpty(recovered[1])) metadata["WrapperChain"] = recovered[1];
                        if (!String.IsNullOrEmpty(recovered[2])) originId = recovered[2];
                    }

                    List<object> ancestors = new List<object>();
                    HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
                    string ancestorId = originId;
                    DqixRow ancestor;
                    while (inventory.TryGetValue(ancestorId, out ancestor))
                    {
                        if (!visited.Add(ancestorId)) throw new InvalidDataException("Archive ancestry cycle in source inventory.");
                        ancestors.Add(Ordered(
                            "Source", ancestor.Get("Source"),
                            "RelativePath", Relative(data, ancestor.Get("Path") ?? ""),
                            "SHA256", Hash(cache, ancestor.Get("Path") ?? ""),
                            "ArchiveIndexVerified", false));
                        string parent = ancestor.Get("Parent");
                        if (String.IsNullOrEmpty(parent)) break;
                        ancestorId = ancestorId.Substring(0, ancestorId.IndexOf(':')) + ":" + parent;
                    }
                    metadata["AncestorResources"] = ancestors;

                    string kind = row.Get("Kind");
                    if (kind == "nitro-texture") NitroTexture(data, row, metadata, cache, bySourcePath, inventory, decoded);
                    else if (kind == "sprite-part") SpritePart(row, metadata, cache, decoded);
                    else if (kind == "obg-tile") ObgTile(row, metadata, cache, decoded, sourceHash);
                    else if (kind == "native-tile-sheet") TileSheet(data, row, metadata, cache, decoded);
                    else throw new InvalidDataException("Unsupported native image kind.");
                }
                catch (Exception failure)
                {
                    // A blocker is data, not a crash: the row keeps its metadata, says why it stopped and
                    // adds one review row. This is how the script reports an unproven mapping.
                    readiness = "MappingBlocked";
                    metadata["MappingBlocker"] = failure.Message;
                    rowBlocked.Add(Blocked(row, failure.Message));
                }

                row.Add("StableSourceKey", sourceKey);
                row.Add("SourceRelativePath", relative);
                row.Add("SourceSHA256", sourceHash);
                row.Add("ArchiveChain", LibraryStage.CompressedJson(new List<object>(chain)));
                row.Add("ReplacementMetadata", LibraryStage.CompressedJson(metadata));
                row.Add("ReplacementReadiness", readiness);
                rows[index - 1] = row;
                readinesses[index - 1] = readiness;
                blockedReviews[index - 1] = rowBlocked;
            });
            for (int index = 0; index < rows.Length; index++)
            {
                if (readinesses[index] == "MappingBlocked") { blocked++; if (blockedReviews[index].Count > 0) reviews.AddRange(blockedReviews[index]); }
                else mapped++;
            }

            Directory.CreateDirectory(output);
            List<DqixRow> recordRows = new List<DqixRow>();
            foreach (DqixRow row in rows) recordRows.Add(RelativeRow(row, data));
            List<DqixRow> reviewRows = new List<DqixRow>();
            foreach (DqixRow row in reviews) reviewRows.Add(RelativeRow(row, data));
            LibraryStage.WriteCsv(Path.Combine(output, "candidates.csv"), recordRows, columns.ToArray());
            LibraryStage.WriteCsv(Path.Combine(output, "review.csv"), reviewRows, reviewHeader);
            OrderedDictionary summary = Ordered(
                "CandidateOccurrences", rows.Length,
                "MappedReadOnly", mapped,
                "MappingBlocked", blocked,
                "EncodingVerified", false,
                "ArchiveReassemblyVerified", false,
                "Complete", false);
            // ConvertTo-Json then Set-Content: indented, BOM, and one trailing newline.
            LibraryStage.WriteText(Path.Combine(output, "summary.json"), LibraryStage.PsJson(summary, true) + "\r\n", true);

            return new Summary
            {
                CandidateOccurrences = rows.Length,
                MappedReadOnly = mapped,
                MappingBlocked = blocked,
                OutputDirectory = output
            };
        }

        // ---- kinds ------------------------------------------------------------------------------

        static void NitroTexture(string data, DqixRow row, OrderedDictionary metadata, Cache cache,
            Dictionary<string, DqixRow> bySourcePath, Dictionary<string, DqixRow> inventory, string decoded)
        {
            DqixTextureEvidence.Resource resource = Resource(cache, decoded);
            DqixTextureEvidence.Texture texture = null;
            int matches = 0;
            foreach (DqixTextureEvidence.Texture entry in resource.Textures)
                if (String.Equals(entry.Name, row.Get("SourceTexture"), StringComparison.Ordinal)) { texture = entry; matches++; }
            if (matches != 1) throw new InvalidDataException("Texture name does not uniquely identify an entry; exact entry identity is required.");
            metadata["TextureEntryIndex"] = texture.EntryIndex;
            metadata["TextureNameBytes"] = Convert.ToBase64String(texture.NameBytes);
            metadata["TextureBlockOffset"] = texture.BlockOffset;
            metadata["PixelOffset"] = texture.DataOffset;
            metadata["PixelLength"] = texture.Data.Length;
            metadata["ExtraOffset"] = texture.ExtraOffset;
            metadata["ExtraLength"] = texture.Extra.Length;
            metadata["DSFormat"] = texture.Format;
            metadata["TextureParameters"] = unchecked((int)texture.Params);
            metadata["Width"] = texture.Width;
            metadata["Height"] = texture.Height;
            metadata["ColorZeroTransparent"] = (texture.Params & (1u << 29)) != 0;
            if (texture.Format == 7) return;

            string palettePath = row.Get("PalettePath") ?? "";
            DqixRow declared;
            if (bySourcePath.TryGetValue(palettePath, out declared))
            {
                string extension = declared.Get("Extension") ?? "";
                if ((extension == ".nsbmd" || extension == ".nsbtx") &&
                    String.Equals(declared.Get("Status"), "unresolved", StringComparison.OrdinalIgnoreCase))
                    palettePath = Path.Combine(data, "TEXTURE_COMPRESSED", declared.Get("Parent") ?? "",
                        (declared.Get("Id") ?? "") + extension);
            }
            if (inventory.ContainsKey(row.Get("OriginalId") ?? "") && palettePath == row.Get("SourcePath")) palettePath = decoded;
            string paletteExtension = Path.GetExtension(palettePath);
            if ((paletteExtension != ".nsbmd" && paletteExtension != ".nsbtx") ||
                (Signature(cache, palettePath) != "BMD0" && Signature(cache, palettePath) != "BTX0"))
            {
                if (String.Equals(row.Get("PaletteSource"), row.Get("Source"), StringComparison.Ordinal)) palettePath = decoded;
                else throw new InvalidDataException("Palette needs its exact decoded-resource mapping.");
            }

            DqixTextureEvidence.Resource paletteResource = Resource(cache, palettePath);
            DqixTextureEvidence.Palette palette = null;
            matches = 0;
            foreach (DqixTextureEvidence.Palette entry in paletteResource.Palettes)
                if (String.Equals(entry.Name, row.Get("Palette"), StringComparison.Ordinal)) { palette = entry; matches++; }
            if (matches != 1) throw new InvalidDataException("Palette name does not uniquely identify a native entry.");
            metadata["PaletteDecodedRelativePath"] = Relative(data, palettePath);
            metadata["PaletteEntryIndex"] = palette.EntryIndex;
            metadata["PaletteNameBytes"] = Convert.ToBase64String(palette.NameBytes);
            metadata["PaletteOffset"] = palette.DataOffset;
        }

        static void SpritePart(DqixRow row, OrderedDictionary metadata, Cache cache, string decoded)
        {
            Match match = Regex.Match(row.Get("Layout") ?? "", SpriteLayout, RegexOptions.CultureInvariant);
            if (!match.Success) throw new InvalidDataException("Native sprite frame/part indices missing.");
            int frame = Int(match.Groups[1].Value), part = Int(match.Groups[2].Value);
            DqixGraphics.Sprite sprite;
            lock (cache.Sprites) { if (cache.Sprites.TryGetValue(decoded, out sprite)) sprite = cache.Sprites[decoded]; else sprite = null; }
            if (sprite == null)
            {
                sprite = DqixGraphics.ReadSprite(File.ReadAllBytes(decoded));
                lock (cache.Sprites) { if (!cache.Sprites.ContainsKey(decoded)) cache.Sprites[decoded] = sprite; else sprite = cache.Sprites[decoded]; }
            }
            DqixGraphics.Part selected = sprite.Frames[frame].Parts[part];
            metadata["FrameIndex"] = frame;
            metadata["PartIndex"] = part;
            metadata["Bits"] = sprite.Bits;
            metadata["PixelOffset"] = selected.PixelOffset;
            metadata["PixelLength"] = selected.Pixels.Length;
            metadata["Width"] = selected.Width;
            metadata["Height"] = selected.Height;
            metadata["PaletteOffset"] = sprite.PaletteOffset + 4;
            metadata["PaletteColorCount"] = sprite.Palette.Length;
            metadata["PixelOrder"] = "row-major-low-nibble-first";
        }

        static void ObgTile(DqixRow row, OrderedDictionary metadata, Cache cache, string decoded, string sourceHash)
        {
            DqixObg.Resource native;
            lock (cache.Obgs) { cache.Obgs.TryGetValue(decoded, out native); }
            if (native == null)
            {
                native = DqixObg.Read(File.ReadAllBytes(decoded));
                lock (cache.Obgs) { if (!cache.Obgs.ContainsKey(decoded)) cache.Obgs[decoded] = native; else native = cache.Obgs[decoded]; }
            }
            Dictionary<string, object> binding = ParseObject(row.Get("Bindings"));
            int tileIndex;
            if (!Int32.TryParse(Text(binding, "TileIndex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out tileIndex))
                throw new InvalidDataException("OBG native tile index must be an integer.");
            if (Int(binding, "SchemaVersion") != 1 ||
                Text(binding, "Kind") != "obg-native-tile" ||
                !String.Equals(Text(binding, "SourceSHA256"), sourceHash, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(row.Get("PalettePath"), decoded, StringComparison.OrdinalIgnoreCase) ||
                row.Get("Palette") != "embedded:0" ||
                tileIndex < 0 || tileIndex >= native.TileCount)
                throw new InvalidDataException("OBG native tile binding differs from verified source.");
            string expectedName = Path.GetFileNameWithoutExtension(decoded) + "_tile" + tileIndex.ToString("D4", CultureInfo.InvariantCulture);
            string expectedLayout = "native 8x8; tile=" + tileIndex.ToString(CultureInfo.InvariantCulture) +
                "; bits=4; pixelOffset=" + (40 + 32 * tileIndex).ToString(CultureInfo.InvariantCulture);
            if (row.Get("SourceTexture") != expectedName || row.Get("Layout") != expectedLayout)
                throw new InvalidDataException("OBG native tile binding differs from candidate name/layout.");
            DqixObg.VerifyTileImage(native, tileIndex, row.Get("ImagePath") ?? "");
            metadata["TileIndex"] = tileIndex;
            metadata["PixelOffset"] = 40 + 32 * tileIndex;
            metadata["PixelLength"] = 32;
            metadata["Width"] = 8;
            metadata["Height"] = 8;
            metadata["Bits"] = 4;
            metadata["PaletteOffset"] = 8;
            metadata["PaletteLength"] = 32;
            metadata["PaletteColorCount"] = 16;
            byte[] paletteData = new byte[32];
            byte[] source = File.ReadAllBytes(decoded);
            Array.Copy(source, 8, paletteData, 0, 32);
            metadata["PaletteDataSHA256"] = DqixAssetContainers.Hash(paletteData);
            metadata["ScreenOffset"] = native.ScreenOffset;
            metadata["ScreenLength"] = native.Entries.Length * 2;
            metadata["ScreenWidth"] = native.WidthTiles * 8;
            metadata["ScreenHeight"] = native.HeightTiles * 8;
            metadata["HeaderByte3"] = (int)native.HeaderByte3;
            metadata["ColorZeroTransparent"] = true;
            metadata["PixelOrder"] = "8x8-tile-row-major-low-nibble-first";
            metadata["AssembledPreviewIsReplacementAsset"] = false;
        }

        static void TileSheet(string data, DqixRow row, OrderedDictionary metadata, Cache cache, string decoded)
        {
            DqixGraphics.Tiles native;
            lock (cache.Tiles) { cache.Tiles.TryGetValue(decoded, out native); }
            if (native == null)
            {
                byte[] bytes = File.ReadAllBytes(decoded);
                native = DqixAssetContainers.Signature(bytes) == "RGCN" ? DqixGraphics.ReadNcgr(bytes) : DqixGraphics.ReadTiles(bytes);
                lock (cache.Tiles) { if (!cache.Tiles.ContainsKey(decoded)) cache.Tiles[decoded] = native; else native = cache.Tiles[decoded]; }
            }
            metadata["PixelOffset"] = native.PixelOffset;
            metadata["PixelLength"] = native.Pixels.Length;
            metadata["Bits"] = native.Bits;
            metadata["Linear"] = native.Linear;
            metadata["Width"] = native.Width * 8;
            metadata["Height"] = native.Height * 8;
            metadata["PaletteBank"] = row.Get("Palette");
            metadata["PixelOrder"] = native.Linear ? "linear" : "8x8-tile-row-major-low-nibble-first";
            if (row.Get("Palette") != "per-tile:screen-evidenced") return;

            // With StrictMode a missing or unreadable binding is a refusal, never a silent pass.
            Dictionary<string, object> binding = ParseObject(row.Get("Bindings"));
            if (binding == null) throw new InvalidDataException("Invalid native tile-palette provenance.");
            List<object> declaredScreens = List(binding, "Screens");
            if (Int(binding, "SchemaVersion") != 1 || Text(binding, "Kind") != "native-tile-palette-map" ||
                declaredScreens == null || declaredScreens.Count == 0)
                throw new InvalidDataException("Invalid native tile-palette provenance.");

            List<DqixGraphics.Screen> screens = new List<DqixGraphics.Screen>();
            List<object> screenMappings = new List<object>();
            foreach (object item in declaredScreens)
            {
                Dictionary<string, object> screen = item as Dictionary<string, object>;
                if (screen == null) throw new InvalidDataException("Referenced native tilemap changed.");
                string screenPath = PreparationPaths.Resolve(data, Text(screen, "SourcePath") ?? "");
                string declaredHash = Text(screen, "SHA256") ?? "";
                if (!String.Equals(Hash(cache, screenPath), declaredHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Referenced native tilemap changed.");
                screens.Add(DqixGraphics.ReadScreen(File.ReadAllBytes(screenPath)));
                // The script builds this with @{}, and Windows PowerShell writes its three keys in this
                // fixed order, so the shard stays byte-identical.
                OrderedDictionary mapping = new OrderedDictionary();
                mapping["SHA256"] = declaredHash;
                mapping["Source"] = Text(screen, "Source");
                mapping["RelativePath"] = Relative(data, screenPath);
                screenMappings.Add(mapping);
            }
            int[] resolvedBanks = DqixGraphics.ResolveTileBanks(native, screens.ToArray());
            int[] declaredBanks = Ints(binding, "TileBanks");
            if (declaredBanks == null || String.Join(",", resolvedBanks) != String.Join(",", declaredBanks))
                throw new InvalidDataException("Native tile bank-map differs from verified screen references.");
            ushort[] palette = DqixGraphics.ReadPalette(File.ReadAllBytes(row.Get("PalettePath") ?? ""));
            using (Bitmap image = DqixGraphics.RenderTiles(native, palette, resolvedBanks)) { }
            metadata["TilePaletteBanks"] = resolvedBanks;
            metadata["PaletteIndependentTransparentBankSentinel"] = -1;
            metadata["ScreenReferences"] = screenMappings;
            metadata["PaletteOffset"] = 12;
            metadata["PaletteColorCount"] = palette.Length;
        }

        // ---- inputs and helpers ----------------------------------------------------------------

        static Dictionary<string, DqixRow> Inventory(string data)
        {
            Dictionary<string, DqixRow> inventory = new Dictionary<string, DqixRow>(StringComparer.Ordinal);
            foreach (string export in new string[] { "TEXTURE_EXPORT", "TEXTURE_EFFECTS", "TEXTURE_2D" })
            {
                string files = Path.Combine(data, export, "files.csv");
                if (!File.Exists(files))
                {
                    if (export == "TEXTURE_EFFECTS") continue;
                    throw new InvalidDataException("Cannot find path '" + files + "' because it does not exist.");
                }
                List<string[]> table = CandidateStage.ReadCsv(files);
                if (table.Count == 0) continue;
                string[] header = table[0];
                for (int i = 1; i < table.Count; i++)
                {
                    DqixRow record = LibraryStage.RowOf(table[i], header);
                    if (record.Has("Path")) record["Path"] = PreparationPaths.Resolve(data, record.Get("Path") ?? "");
                    inventory[export + ":" + (record.Get("Id") ?? "")] = record;
                }
            }
            return inventory;
        }

        static string Relative(string root, string path)
        {
            string full = PreparationPaths.Resolve(root, path);
            if (!full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Source lies outside the portable workspace root: " + full);
            return full.Substring(root.TrimEnd('\\').Length + 1);
        }

        static Dictionary<string, string[]> RecoveryResources(string data)
        {
            Dictionary<string, string[]> result = new Dictionary<string, string[]>(StringComparer.Ordinal);
            string path = Path.Combine(data, "TEXTURE_WRAPPED", "resources.csv");
            if (!File.Exists(path)) return result;
            List<string[]> table = CandidateStage.ReadCsv(path);
            if (table.Count == 0) return result;
            string[] header = table[0];
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < header.Length; c++) if (!index.ContainsKey(header[c])) index[header[c]] = c;
            int keyCol, decodedCol, chainCol, rootCol;
            if (!index.TryGetValue("Key", out keyCol) || !index.TryGetValue("Decoded", out decodedCol)) return result;
            index.TryGetValue("WrapperChain", out chainCol);
            index.TryGetValue("RootOriginalId", out rootCol);
            for (int i = 1; i < table.Count; i++)
            {
                string[] row = table[i];
                if (keyCol >= row.Length || String.IsNullOrEmpty(row[keyCol])) continue;
                string decoded = decodedCol < row.Length ? row[decodedCol] : "";
                if (!String.IsNullOrEmpty(decoded)) decoded = PreparationPaths.Resolve(data, decoded);
                string chain = chainCol >= 0 && chainCol < row.Length ? row[chainCol] : "";
                string rootId = rootCol >= 0 && rootCol < row.Length ? row[rootCol] : "";
                result[row[keyCol]] = new string[] { decoded, chain, rootId };
            }
            return result;
        }

        static DqixRow RelativeRow(DqixRow source, string data)
        {
            DqixRow copy = source.Copy();
            foreach (string name in new string[] { "ImagePath", "SourcePath", "PalettePath", "DecodedSourcePath" })
                if (copy.Has(name) && !String.IsNullOrEmpty(copy.Get(name)))
                    copy[name] = PreparationPaths.Relative(data, copy.Get(name));
            return copy;
        }

        static string Signature(Cache cache, string path)
        {
            string signature;
            lock (cache.Signatures) { if (cache.Signatures.TryGetValue(path, out signature)) return signature; }
            signature = DqixAssetContainers.Signature(File.ReadAllBytes(path));
            lock (cache.Signatures)
            {
                // A failed TryGetValue clears an out string to null, so read into a separate local;
                // reusing signature here cached null for every palette and rejected shared palettes.
                string existing;
                if (cache.Signatures.TryGetValue(path, out existing)) return existing;
                cache.Signatures[path] = signature;
                return signature;
            }
        }

        static string Hash(Cache cache, string path)
        {
            string hash;
            lock (cache.Hashes) { if (cache.Hashes.TryGetValue(path, out hash)) return hash; }
            hash = DqixAssetContainers.Hash(File.ReadAllBytes(path));
            lock (cache.Hashes)
            {
                string existing;
                if (cache.Hashes.TryGetValue(path, out existing)) return existing;
                cache.Hashes[path] = hash;
                return hash;
            }
        }

        static DqixTextureEvidence.Resource Resource(Cache cache, string path)
        {
            DqixTextureEvidence.Resource resource;
            lock (cache.Resources) { if (cache.Resources.TryGetValue(path, out resource)) return resource; }
            resource = DqixTextureEvidence.Read(path);
            lock (cache.Resources)
            {
                DqixTextureEvidence.Resource existing;
                if (cache.Resources.TryGetValue(path, out existing)) return existing;
                cache.Resources[path] = resource;
                return resource;
            }
        }

        static string[] SplitChain(string source)
        {
            return (source ?? "").Split(new string[] { " > " }, StringSplitOptions.None);
        }

        static DqixRow Blocked(DqixRow row, string message)
        {
            DqixRow record = new DqixRow();
            record.Add("Source", row.Get("Source"));
            record.Add("SourcePath", row.Get("SourcePath"));
            record.Add("OriginalId", row.Get("OriginalId"));
            record.Add("Reason", BlockedPrefix + message);
            return record;
        }

        static OrderedDictionary Ordered(params object[] pairs)
        {
            OrderedDictionary map = new OrderedDictionary();
            for (int i = 0; i + 1 < pairs.Length; i += 2) map[pairs[i]] = pairs[i + 1];
            return map;
        }

        static int Int(string text)
        {
            int value;
            if (!Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException("Native index is not an integer: " + text);
            return value;
        }

        // ConvertFrom-Json shapes: objects become dictionaries, arrays become lists.
        static Dictionary<string, object> ParseObject(string json)
        {
            if (String.IsNullOrEmpty(json)) return null;
            try { return new DqixJsonSerializer().DeserializeObject(json) as Dictionary<string, object>; }
            catch (Exception) { return null; }
        }

        static object Value(Dictionary<string, object> map, string name)
        {
            if (map == null) return null;
            object value;
            if (map.TryGetValue(name, out value)) return value;
            foreach (KeyValuePair<string, object> pair in map)
                if (String.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        static string Text(Dictionary<string, object> map, string name)
        {
            object value = Value(map, name);
            return value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        static int Int(Dictionary<string, object> map, string name)
        {
            object value = Value(map, name);
            if (value == null) throw new InvalidDataException("Native binding field is missing: " + name);
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        static List<object> List(Dictionary<string, object> map, string name)
        {
            object value = Value(map, name);
            List<object> list = value as List<object>;
            if (list != null) return list;
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return null;
            list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }

        static int[] Ints(Dictionary<string, object> map, string name)
        {
            List<object> items = List(map, name);
            if (items == null) return null;
            int[] values = new int[items.Count];
            for (int i = 0; i < items.Count; i++) values[i] = Convert.ToInt32(items[i], CultureInfo.InvariantCulture);
            return values;
        }
    }
}
