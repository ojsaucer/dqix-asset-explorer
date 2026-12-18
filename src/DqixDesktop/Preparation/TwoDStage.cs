using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// The 2d stage body, ported from Export-Dqix2D.ps1. Same inputs, same record ids, same record
    /// pairing, same PNG layout, same CSV columns and the same summary, so the pipeline keeps one
    /// description of this stage. Nothing here invents a screen composition: a screen is exported as
    /// one layer, and an ambiguous palette or tileset is reported, never guessed.
    /// </summary>
    public static class TwoDStage
    {
        public const string ManifestRelative = @"TEXTURE_EXPORT\files.csv";
        public const string OutputDirectoryName = "TEXTURE_2D";

        static readonly string[] FileColumns = new string[]
        {
            "Id", "OriginalId", "Parent", "Source", "Path", "UpstreamStatus", "Member", "Group", "Depth",
            "Signature", "Family", "Kind", "Status", "Detail"
        };

        static readonly string[] IssueColumns = new string[]
        {
            "Id", "OriginalId", "Parent", "Source", "Path", "Kind", "Status", "Detail"
        };

        static readonly string[] ImageColumns = new string[]
        {
            "Id", "OriginalId", "Source", "InputPath", "Path", "Kind", "Frame", "PaletteBank", "Width",
            "Height", "PaletteId", "PaletteSource", "TilesId", "TilesSource", "Pairing"
        };

        static readonly string[] Known2DExtensions = new string[]
        {
            ".spr", ".pac", ".bncg", ".bncl", ".bnsc", ".ncgr", ".nclr", ".nscr", ".ncg", ".ncl", ".nsc"
        };

        static readonly string[] Known2DSignatures = new string[] { "CHAR", "PALT", "SCRN", "RGCN", "RLCN", "RCSN" };

        static readonly string[] SkippedUpstreamStatuses = new string[] { "archive-extracted", "duplicate-archive", "nitro-input" };

        /// <summary>The pipeline entry: reads the exported file list and writes TEXTURE_2D beside it.</summary>
        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            return Run(dataDirectory, null, null, log, token);
        }

        /// <summary>
        /// The same stage with a separate output directory, so a caller can build into a temporary
        /// folder and move it into place only when the whole stage succeeded. declaredOutput is the
        /// path written into summary.json: the folder the stage will occupy once it is moved, so the
        /// record names the build, not the temporary folder.
        /// </summary>
        public static string Run(string dataDirectory, string outputDirectory, string declaredOutput, Action<string> log, CancellationToken token)
        {
            string data = Path.GetFullPath(dataDirectory);
            string manifest = Path.Combine(data, ManifestRelative);
            if (!File.Exists(manifest)) throw new InvalidDataException("The 2d stage needs " + ManifestRelative + " from the textures stage.");
            string output = String.IsNullOrEmpty(outputDirectory) ? Path.Combine(data, OutputDirectoryName) : Path.GetFullPath(outputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("2d output must be a fresh directory: " + output);
            Summary summary = RunManifest(manifest, output, String.IsNullOrEmpty(declaredOutput) ? output : Path.GetFullPath(declaredOutput), 16, 512, log, token);
            return summary.InventoriedFiles.ToString(CultureInfo.InvariantCulture) + " files, " +
                summary.PngCount.ToString(CultureInfo.InvariantCulture) + " PNGs, " +
                summary.Failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                summary.Unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved";
        }

        sealed class Record
        {
            public string Id, OriginalId, Parent, Source, Path, UpstreamStatus, Member, Group, Family, Kind, Status, Detail, Signature;
            public int Depth;
            public object Data;
            public bool Paired;
        }

        sealed class IssueRow
        {
            public string Id, OriginalId, Parent, Source, Path, Kind, Status, Detail;
        }

        public sealed class Summary
        {
            public int InputCount, InventoriedFiles, PngCount, StaticFrames, TileSheets, ScreenLayers;
            public int Failed, Unresolved, SkippedUpstream, SkippedMetadata;
            public string OutputDirectory;
        }

        sealed class Context
        {
            public string Output, BasePath, Data, DeclaredOutput;
            public int MaxPacDepth;
            public long MaxInputBytes;
            public List<Record> Files = new List<Record>();
            public List<Dictionary<string, object>> Images = new List<Dictionary<string, object>>();
            public List<IssueRow> Issues = new List<IssueRow>();
            public Queue<Record> Queue = new Queue<Record>();
            public int Counter;
        }

        public static Summary RunManifest(string manifestPath, string outputDirectory, int maxPacDepth, int maxInputMiB, Action<string> log, CancellationToken token)
        {
            return RunManifest(manifestPath, outputDirectory, outputDirectory, maxPacDepth, maxInputMiB, log, token);
        }

        public static Summary RunManifest(string manifestPath, string outputDirectory, string declaredOutput, int maxPacDepth, int maxInputMiB, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            string manifest = Path.GetFullPath(manifestPath);
            string output = Path.GetFullPath(outputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Output must be a fresh directory: " + output);
            string manifestFolder = Path.GetDirectoryName(manifest);
            string dataRoot = manifestFolder == null ? manifestFolder : Path.GetDirectoryName(manifestFolder);
            if (String.IsNullOrEmpty(dataRoot)) dataRoot = manifestFolder;
            Context context = new Context
            {
                Output = output,
                BasePath = manifestFolder,
                Data = dataRoot,
                DeclaredOutput = String.IsNullOrEmpty(declaredOutput) ? output : Path.GetFullPath(declaredOutput),
                MaxPacDepth = maxPacDepth,
                MaxInputBytes = (long)maxInputMiB * 1024L * 1024L
            };

            List<string[]> rows = ReadCsv(manifest);
            if (rows.Count == 0) throw new InvalidDataException("Manifest is empty: " + manifest);
            string[] header = rows[0];
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) if (!index.ContainsKey(header[i])) index[header[i]] = i;
            foreach (string column in new string[] { "Path", "Source", "Id", "Status" })
                if (!index.ContainsKey(column)) throw new InvalidDataException("Manifest is missing required column: " + column);
            int signatureIndex;
            index.TryGetValue("Signature", out signatureIndex);

            Directory.CreateDirectory(output);
            log("DQIX 2D: inventorying " + (rows.Count - 1).ToString(CultureInfo.InvariantCulture) + " inputs; output " + output);

            for (int row = 1; row < rows.Count; row++)
            {
                token.ThrowIfCancellationRequested();
                string path = Cell(rows[row], index, "Path");
                string source = Cell(rows[row], index, "Source");
                string originalId = Cell(rows[row], index, "Id");
                string upstream = Cell(rows[row], index, "Status");
                string declared = signatureIndex >= 0 ? Cell(rows[row], index, "Signature") : "";
                try
                {
                    path = PreparationPaths.Resolve(context.Data, path);
                    string group = "dir:" + (Path.GetDirectoryName(path) ?? "").ToLowerInvariant();
                    Record record = NewRecord(context, path, source, originalId, upstream, "", group, Path.GetFileName(path), 0, declared);
                    context.Queue.Enqueue(record);
                }
                catch (Exception exception)
                {
                    Record record = NewRecord(context, path, source, originalId, upstream, "", "", "", 0, "");
                    Issue(context, record, "failed", exception.Message);
                }
                if (context.Files.Count % 500 == 0)
                    log("DQIX 2D: inventoried " + context.Files.Count.ToString(CultureInfo.InvariantCulture) + "/" + (rows.Count - 1).ToString(CultureInfo.InvariantCulture) + " inputs");
            }

            log("DQIX 2D: processing " + context.Queue.Count.ToString(CultureInfo.InvariantCulture) + " queued inputs");
            int processed = 0;
            System.Threading.Tasks.ParallelOptions parallelOptions = new System.Threading.Tasks.ParallelOptions();
            parallelOptions.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            while (context.Queue.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                // Read magic/bytes for the next few queue entries in parallel; processing and
                // record creation stay in queue order so ids, files and issues are unchanged.
                int take = Math.Min(32, context.Queue.Count);
                Record[] batch = new Record[take];
                Prepared2D[] preparedRecords = new Prepared2D[take];
                for (int b = 0; b < take; b++) batch[b] = context.Queue.Dequeue();
                System.Threading.Tasks.Parallel.For(0, take, parallelOptions, delegate(int b)
                {
                    token.ThrowIfCancellationRequested();
                    preparedRecords[b] = Prepare2D(context, batch[b]);
                });
                for (int b = 0; b < take; b++)
                {
                token.ThrowIfCancellationRequested();
                Record record = batch[b];
                try { Process(context, record, preparedRecords[b], log); }
                catch (Exception exception) { Issue(context, record, "failed", exception.Message); }
                finally
                {
                    processed++;
                    if (processed % 500 == 0)
                        log("DQIX 2D: processed " + processed.ToString(CultureInfo.InvariantCulture) + " files, " +
                            context.Queue.Count.ToString(CultureInfo.InvariantCulture) + " queued, " +
                            context.Images.Count.ToString(CultureInfo.InvariantCulture) + " PNGs, " +
                            context.Issues.Count.ToString(CultureInfo.InvariantCulture) + " issues");
                }
                }
            }

            List<List<Record>> groups = GroupDecoded(context);
            log("DQIX 2D: pairing/rendering " + groups.Count.ToString(CultureInfo.InvariantCulture) + " graphics groups");
            int renderedGroups = 0;
            foreach (List<Record> group in groups)
            {
                token.ThrowIfCancellationRequested();
                RenderGroup(context, group);
                renderedGroups++;
                if (renderedGroups % 500 == 0)
                    log("DQIX 2D: rendered " + renderedGroups.ToString(CultureInfo.InvariantCulture) + "/" + groups.Count.ToString(CultureInfo.InvariantCulture) +
                        " groups, " + context.Images.Count.ToString(CultureInfo.InvariantCulture) + " PNGs");
            }

            WriteReport(context, "files.csv", context.Files, FileColumns);
            WriteReport(context, "images.csv", context.Images, ImageColumns);
            List<IssueRow> failed = new List<IssueRow>();
            List<IssueRow> unresolved = new List<IssueRow>();
            foreach (IssueRow issue in context.Issues) { if (issue.Status == "failed") failed.Add(issue); else unresolved.Add(issue); }
            WriteReport(context, "failed.csv", failed, IssueColumns);
            WriteReport(context, "unresolved.csv", unresolved, IssueColumns);
            // A staged body writes into a temporary folder and is moved into place afterwards, so the
            // records must name the folder the stage will occupy. Otherwise every path in them points at
            // a temporary folder that does not exist once the move has happened.
            if (!String.IsNullOrEmpty(declaredOutput) && !String.Equals(Path.GetFullPath(declaredOutput), output, StringComparison.OrdinalIgnoreCase))
                RewriteRecordedRoot(context.Output, output, Path.GetFullPath(declaredOutput), new string[] { "files.csv", "images.csv", "failed.csv", "unresolved.csv" });

            Summary summary = new Summary
            {
                InputCount = rows.Count - 1,
                InventoriedFiles = context.Files.Count,
                PngCount = context.Images.Count,
                StaticFrames = CountImages(context, "sprite-frame"),
                TileSheets = CountImages(context, "raw-tiles"),
                ScreenLayers = CountImages(context, "screen-layer"),
                Failed = failed.Count,
                Unresolved = unresolved.Count,
                SkippedUpstream = CountStatus(context, "skipped-upstream"),
                SkippedMetadata = CountStatus(context, "skipped-metadata"),
                OutputDirectory = String.IsNullOrEmpty(declaredOutput) ? output : Path.GetFullPath(declaredOutput)
            };
            WriteSummary(context, summary);
            log("DQIX 2D: finished " + context.Files.Count.ToString(CultureInfo.InvariantCulture) + " files, " +
                summary.PngCount.ToString(CultureInfo.InvariantCulture) + " PNGs, " +
                summary.Failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                summary.Unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved (including " +
                summary.SkippedUpstream.ToString(CultureInfo.InvariantCulture) + " upstream and " +
                summary.SkippedMetadata.ToString(CultureInfo.InvariantCulture) + " metadata skips); Complete=false");
            return summary;
        }

        sealed class Prepared2D
        {
            public bool Svn, SkippedUpstream, Supported;
            public string Magic;
            public byte[] Bytes;
            public Exception MagicError, BytesError;
        }

        static Prepared2D Prepare2D(Context context, Record record)
        {
            Prepared2D prepared = new Prepared2D();
            string formatName = FormatName(record.Member);
            string extension = Path.GetExtension(formatName).ToLowerInvariant();
            string metadataPaths = String.Join("|", new string[] { record.Path, record.Source, record.Member }).Replace('/', '\\');
            if (System.Text.RegularExpressions.Regex.IsMatch(metadataPaths, @"(?:^|[\\:|])\.svn\\prop-base(?:\\|$)"))
            {
                prepared.Svn = true;
                return prepared;
            }
            bool known2D = Array.IndexOf(Known2DExtensions, extension) >= 0 || Array.IndexOf(Known2DSignatures, record.Signature) >= 0;
            if (!known2D && Array.IndexOf(SkippedUpstreamStatuses, record.UpstreamStatus) >= 0)
            {
                prepared.SkippedUpstream = true;
                return prepared;
            }
            try { prepared.Magic = ReadMagic(record.Path); }
            catch (Exception failure) { prepared.MagicError = failure; return prepared; }
            prepared.Supported = extension == ".spr" ||
                (extension == ".pac" && prepared.Magic != "NARC") ||
                Array.IndexOf(Known2DSignatures, prepared.Magic) >= 0;
            if (prepared.Supported)
            {
                try { prepared.Bytes = ReadBytes(record.Path, context.MaxInputBytes); }
                catch (Exception failure) { prepared.BytesError = failure; }
            }
            return prepared;
        }

        static void Process(Context context, Record record, Prepared2D prepared, Action<string> log)
        {
            string formatName = FormatName(record.Member);
            string extension = Path.GetExtension(formatName).ToLowerInvariant();
            if (prepared.Svn)
            {
                record.Kind = "SVN-metadata";
                Issue(context, record, "skipped-metadata", "No payload read: .svn\\prop-base stores Subversion property metadata, not the graphics named by its .svn-base filename.");
                return;
            }
            if (prepared.SkippedUpstream)
            {
                record.Kind = extension;
                Issue(context, record, "skipped-upstream", "No payload read: upstream status '" + record.UpstreamStatus +
                    "' identifies an already handled archive or Nitro input outside this pass; retained as inventory, not claimed rendered.");
                return;
            }
            if (prepared.MagicError != null) throw prepared.MagicError;
            string magic = prepared.Magic;
            record.Signature = magic;
            if (!prepared.Supported) { }
            else if (prepared.BytesError != null) throw prepared.BytesError;
            byte[] bytes = prepared.Supported ? prepared.Bytes : null;

            if (extension == ".spr")
            {
                record.Kind = "SPR";
                DqixGraphics.Sprite sprite = DqixGraphics.ReadSprite(bytes);
                for (int frame = 0; frame < sprite.Frames.Count; frame++)
                    SaveImage(context, record, DqixGraphics.RenderFrame(sprite, frame), "frame_" + frame.ToString("d4", CultureInfo.InvariantCulture),
                        "sprite-frame", null, null, frame.ToString(CultureInfo.InvariantCulture), "", "embedded-palette");
                record.Status = "exported";
                record.Detail = sprite.Frames.Count.ToString(CultureInfo.InvariantCulture) + " static frames; version " +
                    sprite.Version.ToString(CultureInfo.InvariantCulture) + ", " + sprite.Bits.ToString(CultureInfo.InvariantCulture) + "bpp; " +
                    sprite.TrailingBytes.ToString(CultureInfo.InvariantCulture) + " trailing bytes.";
                if (sprite.TrailingBytes > 0)
                    Issue(context, record, "partial", "Trailing SPR animation metadata is not decoded; all static frames exported.");
            }
            else if (magic == "CHAR") { record.Kind = "CHAR"; record.Data = DqixGraphics.ReadTiles(bytes); record.Status = "decoded"; }
            else if (magic == "PALT") { record.Kind = "PALT"; record.Data = DqixGraphics.ReadPalette(bytes); record.Status = "decoded"; }
            else if (magic == "SCRN") { record.Kind = "SCRN"; record.Data = DqixGraphics.ReadScreen(bytes); record.Status = "decoded"; }
            else if (magic == "RGCN") { record.Kind = "NCGR"; record.Family = "Nitro"; record.Data = DqixGraphics.ReadNcgr(bytes); record.Status = "decoded"; }
            else if (magic == "RLCN") { record.Kind = "NCLR"; record.Family = "Nitro"; record.Data = DqixGraphics.ReadNclr(bytes); record.Status = "decoded"; }
            else if (magic == "RCSN") { record.Kind = "NSCR"; record.Family = "Nitro"; record.Data = DqixGraphics.ReadNscr(bytes); record.Status = "decoded"; }
            else if (extension == ".pac" && magic != "NARC")
            {
                record.Kind = "PAC";
                if (record.Depth >= context.MaxPacDepth) throw new InvalidDataException("PAC recursion exceeds MaxPacDepth=" + context.MaxPacDepth.ToString(CultureInfo.InvariantCulture) + ".");
                if (System.Text.RegularExpressions.Regex.IsMatch(formatName, "^tdata_[^.]+\\.pac$"))
                {
                    Issue(context, record, "unresolved", "tdata language PAC format is not the supported named-entry chain.");
                    return;
                }
                List<DqixGraphics.PacEntry> entries = DqixGraphics.ReadPac(bytes);
                int entryIndex = 0;
                foreach (DqixGraphics.PacEntry entry in entries)
                {
                    string entryRoot = Path.Combine(Path.Combine(Path.Combine(context.Output, "pac"), record.Id), "entry_" + entryIndex.ToString("d5", CultureInfo.InvariantCulture));
                    string target = Path.Combine(entryRoot, entry.Name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (FileStream stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write)) stream.Write(entry.Data, 0, entry.Data.Length);
                    string memberDirectory = Path.GetDirectoryName(entry.Name) ?? "";
                    Record child = NewRecord(context, target, record.Source + "::" + entry.Name, record.OriginalId, "pac-member", record.Id,
                        "pac:" + record.Id + ":" + memberDirectory.ToLowerInvariant(), entry.Name, record.Depth + 1, "");
                    context.Queue.Enqueue(child);
                    entryIndex++;
                }
                record.Status = "extracted";
                record.Detail = entries.Count.ToString(CultureInfo.InvariantCulture) + " members; extraction does not imply all members were rendered.";
            }
            else
            {
                record.Kind = magic == "NARC" ? "NARC" : extension == ".lia" ? "LIA" : extension;
                Issue(context, record, "unresolved", "Not decoded by this pass (includes NCER/NANR cell/animation composition, NARC, layouts, unknown and non-image data); consult upstream provenance.");
            }
        }

        static List<List<Record>> GroupDecoded(Context context)
        {
            List<List<Record>> groups = new List<List<Record>>();
            Dictionary<string, List<Record>> seen = new Dictionary<string, List<Record>>(StringComparer.Ordinal);
            foreach (Record record in context.Files)
            {
                if (record.Data == null) continue;
                if (Array.IndexOf(new string[] { "CHAR", "PALT", "SCRN", "NCGR", "NCLR", "NSCR" }, record.Kind) < 0) continue;
                string key = record.Group + "\u0000" + record.Family;
                List<Record> group;
                if (!seen.TryGetValue(key, out group))
                {
                    group = new List<Record>();
                    seen[key] = group;
                    groups.Add(group);
                }
                group.Add(record);
            }
            return groups;
        }

        static void RenderGroup(Context context, List<Record> group)
        {
            List<Record> tilesets = new List<Record>();
            List<Record> palettes = new List<Record>();
            List<Record> screens = new List<Record>();
            foreach (Record record in group)
            {
                if (record.Kind == "CHAR" || record.Kind == "NCGR") tilesets.Add(record);
                else if (record.Kind == "PALT" || record.Kind == "NCLR") palettes.Add(record);
                else if (record.Kind == "SCRN" || record.Kind == "NSCR") screens.Add(record);
            }

            foreach (Record tiles in tilesets)
            {
                Pair pair = ChoosePair(context, tiles, palettes, "palette");
                if (pair == null) continue;
                Record palette = pair.Record;
                try
                {
                    int[] bankIds;
                    if (palette.Kind == "NCLR")
                    {
                        bankIds = ((DqixGraphics.NitroPalette)palette.Data).Banks;
                    }
                    else
                    {
                        DqixGraphics.Tiles tileData = (DqixGraphics.Tiles)tiles.Data;
                        ushort[] paletteData = (ushort[])palette.Data;
                        int banks = tileData.Bits == 4 ? paletteData.Length / 16 : 1;
                        if (tileData.Bits == 4 && paletteData.Length % 16 != 0) throw new InvalidDataException("Partial 4bpp palette bank is not supported.");
                        bankIds = PowerShellRange(0, banks - 1);
                    }
                    foreach (int bank in bankIds)
                    {
                        DqixGraphics.Tiles tileData = (DqixGraphics.Tiles)tiles.Data;
                        Bitmap bitmap = palette.Kind == "NCLR"
                            ? DqixGraphics.RenderTiles(tileData, (DqixGraphics.NitroPalette)palette.Data, bank)
                            : DqixGraphics.RenderTiles(tileData, (ushort[])palette.Data, bank);
                        SaveImage(context, tiles, bitmap, "tiles_bank_" + bank.ToString("d2", CultureInfo.InvariantCulture), "raw-tiles", palette, tiles, "", bank.ToString(CultureInfo.InvariantCulture), pair.Method);
                    }
                    palette.Paired = true;
                    tiles.Status = "exported";
                    tiles.Detail = bankIds.Length.ToString(CultureInfo.InvariantCulture) + " raw tile palette variants. These are tile sheets, not cell/layout composition.";
                    if (tiles.Kind == "NCGR")
                    {
                        DqixGraphics.Tiles tileData = (DqixGraphics.Tiles)tiles.Data;
                        tiles.Detail += " " + tileData.Bits.ToString(CultureInfo.InvariantCulture) + "bpp; linear=" +
                            (tileData.Linear ? "True" : "False") + "; displayOnlyDimensions=" + (tileData.DisplayDimensions ? "True" : "False") +
                            "; OBJ mapping=" + MappingName(tileData.Mapping) + ".";
                        if (tileData.VramTransfer) Issue(context, tiles, "partial", "NCGR VRAM-transfer data exported raw; transfer/cell animation is not composed.");
                    }
                    if (screens.Count == 0) Issue(context, tiles, "partial", "No screen mapping in group; raw tile sheets only.");
                }
                catch (Exception exception) { Issue(context, tiles, "failed", exception.Message); }
            }

            foreach (Record screen in screens)
            {
                Pair tilePair = ChoosePair(context, screen, tilesets, "tileset");
                if (tilePair == null) continue;
                Pair palettePair = ChoosePair(context, screen, palettes, "palette");
                if (palettePair == null) continue;
                Record tiles = tilePair.Record;
                Record palette = palettePair.Record;
                try
                {
                    DqixGraphics.Tiles tileData = (DqixGraphics.Tiles)tiles.Data;
                    DqixGraphics.Screen screenData = (DqixGraphics.Screen)screen.Data;
                    Bitmap bitmap = palette.Kind == "NCLR"
                        ? DqixGraphics.RenderScreen(tileData, (DqixGraphics.NitroPalette)palette.Data, screenData)
                        : DqixGraphics.RenderScreen(tileData, (ushort[])palette.Data, screenData);
                    // The script passes the pairing label as the bank for a screen layer; keep the column the same.
                    SaveImage(context, screen, bitmap, "screen", "screen-layer", palette, tiles, "", "per-entry", tilePair.Method + ";" + palettePair.Method);
                    screen.Status = "exported";
                    screen.Detail = "Individual screen layer; .lia positioning and game-screen composition are not decoded.";
                    palette.Paired = true;
                    tiles.Paired = true;
                }
                catch (Exception exception) { Issue(context, screen, "failed", exception.Message); }
            }

            foreach (Record palette in palettes)
            {
                if (palette.Paired) { palette.Status = "used"; palette.Detail = "Palette used by one or more exported images."; }
                else Issue(context, palette, "unresolved", "Palette has no successfully rendered pairing.");
            }
            foreach (Record tiles in tilesets)
            {
                if (screens.Count > 0 && !tiles.Paired && tiles.Status == "exported")
                    Issue(context, tiles, "partial", "No successfully paired screen mapping; raw tile sheets only.");
            }
        }

        sealed class Pair
        {
            public Record Record;
            public string Method;
        }

        static Pair ChoosePair(Context context, Record record, List<Record> candidates, string kind)
        {
            string stem = Path.GetFileNameWithoutExtension(FormatName(record.Member));
            List<Record> exact = new List<Record>();
            foreach (Record candidate in candidates)
                if (Path.GetFileNameWithoutExtension(FormatName(candidate.Member)) == stem) exact.Add(candidate);
            if (exact.Count == 1) return new Pair { Record = exact[0], Method = "exact-basename" };
            if (exact.Count == 0 && candidates.Count == 1) return new Pair { Record = candidates[0], Method = "unique-in-group" };
            List<string> ids = new List<string>();
            foreach (Record candidate in candidates) ids.Add(candidate.Id + ":" + candidate.Member);
            Issue(context, record, "unresolved", "Missing or ambiguous " + kind + " pairing. Candidates: [" + String.Join("; ", ids) + "]");
            return null;
        }

        static void SaveImage(Context context, Record record, Bitmap bitmap, string name, string kind, Record palette, Record tiles, string frame, string bank, string pairing)
        {
            string folder = Path.Combine(Path.Combine(context.Output, "png"), record.Id);
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, name + ".png");
            try
            {
                if (File.Exists(target)) throw new InvalidDataException("Refusing PNG overwrite: " + target);
                bitmap.Save(target, ImageFormat.Png);
                Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.Ordinal);
                row["Id"] = record.Id;
                row["OriginalId"] = record.OriginalId;
                row["Source"] = record.Source;
                row["InputPath"] = record.Path;
                row["Path"] = target;
                row["Kind"] = kind;
                row["Frame"] = frame ?? "";
                row["PaletteBank"] = bank;
                row["Width"] = bitmap.Width;
                row["Height"] = bitmap.Height;
                row["PaletteId"] = palette != null ? palette.Id : "";
                row["PaletteSource"] = palette != null ? palette.Source : "";
                row["TilesId"] = tiles != null ? tiles.Id : "";
                row["TilesSource"] = tiles != null ? tiles.Source : "";
                row["Pairing"] = pairing;
                context.Images.Add(row);
            }
            finally { bitmap.Dispose(); }
        }

        static Record NewRecord(Context context, string path, string source, string originalId, string upstream, string parent, string group, string member, int depth, string signature)
        {
            context.Counter++;
            Record record = new Record
            {
                Id = "d" + context.Counter.ToString("d7", CultureInfo.InvariantCulture),
                OriginalId = originalId,
                Parent = parent,
                Source = source,
                Path = path,
                UpstreamStatus = upstream,
                Member = member,
                Group = group,
                Depth = depth,
                Kind = "",
                Status = "pending",
                Detail = "",
                Signature = signature,
                Family = "DQIX",
                Data = null,
                Paired = false
            };
            context.Files.Add(record);
            return record;
        }

        static void Issue(Context context, Record record, string status, string reason)
        {
            context.Issues.Add(new IssueRow
            {
                Id = record.Id,
                OriginalId = record.OriginalId,
                Parent = record.Parent,
                Source = record.Source,
                Path = record.Path,
                Kind = record.Kind,
                Status = status,
                Detail = reason
            });
            if (record.Status != "failed") record.Status = status;
            record.Detail = (record.Detail + " " + reason).Trim();
        }

        static byte[] ReadBytes(string path, long maxInputBytes)
        {
            FileInfo item = new FileInfo(path);
            if (!item.Exists) throw new FileNotFoundException("Input path is not a file: " + path);
            if (item.Length > maxInputBytes) throw new InvalidDataException("Input exceeds MaxInputMiB.");
            return File.ReadAllBytes(path);
        }

        static string ReadMagic(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] header = new byte[4];
                int count = 0;
                while (count < 4)
                {
                    int read = stream.Read(header, count, 4 - count);
                    if (read == 0) break;
                    count += read;
                }
                if (count == 4) return Encoding.ASCII.GetString(header);
                return "";
            }
        }

        static string FormatName(string member)
        {
            return System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(member), "(?i)\\.svn-base$", "");
        }

        static string MappingName(uint mapping)
        {
            return mapping.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>PowerShell's `a..b` range: it counts down when b is less than a, including 0..-1.</summary>
        static int[] PowerShellRange(int from, int to)
        {
            List<int> values = new List<int>();
            if (to >= from) for (int i = from; i <= to; i++) values.Add(i);
            else for (int i = from; i >= to; i--) values.Add(i);
            return values.ToArray();
        }

        static int CountImages(Context context, string kind)
        {
            int count = 0;
            foreach (Dictionary<string, object> row in context.Images)
                if (Convert.ToString(row["Kind"], CultureInfo.InvariantCulture) == kind) count++;
            return count;
        }

        static int CountStatus(Context context, string status)
        {
            int count = 0;
            foreach (Record record in context.Files) if (record.Status == status) count++;
            return count;
        }

        static string Cell(string[] row, Dictionary<string, int> index, string column)
        {
            int position;
            if (!index.TryGetValue(column, out position) || position >= row.Length) return "";
            return row[position];
        }

        static void WriteReport(Context context, string name, IEnumerable<Record> rows, string[] columns)
        {
            List<string> lines = new List<string>();
            lines.Add(HeaderLine(columns));
            foreach (Record record in rows) lines.Add(RecordLine(context, record, columns));
            File.WriteAllText(Path.Combine(context.Output, name), JoinLines(lines), new UTF8Encoding(true));
        }

        static void WriteReport(Context context, string name, IEnumerable<Dictionary<string, object>> rows, string[] columns)
        {
            List<string> lines = new List<string>();
            lines.Add(HeaderLine(columns));
            foreach (Dictionary<string, object> row in rows)
            {
                List<string> values = new List<string>();
                foreach (string column in columns)
                {
                    object value;
                    row.TryGetValue(column, out value);
                    string text = value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);
                    if (column == "InputPath" || column == "Path")
                    {
                        if (!String.IsNullOrEmpty(context.DeclaredOutput) && text.StartsWith(context.Output + "\\", StringComparison.OrdinalIgnoreCase))
                            text = Path.Combine(context.DeclaredOutput, text.Substring(context.Output.Length + 1));
                        text = PreparationPaths.Relative(context.Data, text);
                    }
                    values.Add(text);
                }
                lines.Add(RowLine(values));
            }
            File.WriteAllText(Path.Combine(context.Output, name), JoinLines(lines), new UTF8Encoding(true));
        }

        static void WriteReport(Context context, string name, IEnumerable<IssueRow> rows, string[] columns)
        {
            List<string> lines = new List<string>();
            lines.Add(HeaderLine(columns));
            foreach (IssueRow issue in rows)
            {
                List<string> values = new List<string>();
                foreach (string column in columns)
                {
                    switch (column)
                    {
                        case "Id": values.Add(issue.Id); break;
                        case "OriginalId": values.Add(issue.OriginalId); break;
                        case "Parent": values.Add(issue.Parent); break;
                        case "Source": values.Add(issue.Source); break;
                        case "Path": values.Add(PreparationPaths.Relative(context.Data, issue.Path)); break;
                        case "Kind": values.Add(issue.Kind); break;
                        case "Status": values.Add(issue.Status); break;
                        case "Detail": values.Add(issue.Detail); break;
                        default: values.Add(""); break;
                    }
                }
                lines.Add(RowLine(values));
            }
            File.WriteAllText(Path.Combine(context.Output, name), JoinLines(lines), new UTF8Encoding(true));
        }

        static string RecordLine(Context context, Record record, string[] columns)
        {
            List<string> values = new List<string>();
            foreach (string column in columns)
            {
                switch (column)
                {
                    case "Id": values.Add(record.Id); break;
                    case "OriginalId": values.Add(record.OriginalId); break;
                    case "Parent": values.Add(record.Parent); break;
                    case "Source": values.Add(record.Source); break;
                    case "Path": values.Add(PreparationPaths.Relative(context.Data, record.Path)); break;
                    case "UpstreamStatus": values.Add(record.UpstreamStatus); break;
                    case "Member": values.Add(record.Member); break;
                    case "Group": values.Add(record.Group); break;
                    case "Depth": values.Add(record.Depth.ToString(CultureInfo.InvariantCulture)); break;
                    case "Signature": values.Add(record.Signature); break;
                    case "Family": values.Add(record.Family); break;
                    case "Kind": values.Add(record.Kind); break;
                    case "Status": values.Add(record.Status); break;
                    case "Detail": values.Add(record.Detail); break;
                    default: values.Add(""); break;
                }
            }
            return RowLine(values);
        }

        static string HeaderLine(string[] columns) { return RowLine(new List<string>(columns)); }

        static string RowLine(List<string> values)
        {
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) line.Append(',');
                line.Append('"');
                line.Append((values[i] ?? "").Replace("\"", "\"\""));
                line.Append('"');
            }
            return line.ToString();
        }

        static string JoinLines(List<string> lines)
        {
            StringBuilder text = new StringBuilder();
            foreach (string line in lines) text.Append(line).Append("\r\n");
            return text.ToString();
        }

        /// <summary>The summary the script writes: PowerShell 5.1 ConvertTo-Json -Depth 5 shape, byte for byte.</summary>
        static void WriteSummary(Context context, Summary summary)
        {
            string[] limitations = new string[]
            {
                "SPR animation metadata is not decoded; local version-3 4bpp and version-4 8bpp static frames are supported.",
                "Nitro NCGR/NCLR raw textures and NSCR layers are supported; NCER/NANR cells, animations, VRAM transfers and tdata PAC are not composed.",
                "NCGR tiled 1D display dimensions are not sprite geometry; linear NCGR without a reliable pitch is rejected. Unknown Nitro variants and missing PCMP banks are explicit failures.",
                "Ambiguous palettes/tilesets are reported, never guessed; grouping is directory or PAC-member directory.",
                "Screen layers and raw tiles are not complete game-screen compositions; .lia positioning is undecoded.",
                "Unknown, non-image and upstream-handled formats remain explicitly unresolved in this pass."
            };
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n");
            text.Append("    \"Complete\":  false,\r\n");
            text.Append("    \"InputCount\":  ").Append(summary.InputCount.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"InventoriedFiles\":  ").Append(summary.InventoriedFiles.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"PngCount\":  ").Append(summary.PngCount.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"StaticFrames\":  ").Append(summary.StaticFrames.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"TileSheets\":  ").Append(summary.TileSheets.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"ScreenLayers\":  ").Append(summary.ScreenLayers.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"Failed\":  ").Append(summary.Failed.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"Unresolved\":  ").Append(summary.Unresolved.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"SkippedUpstream\":  ").Append(summary.SkippedUpstream.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"SkippedMetadata\":  ").Append(summary.SkippedMetadata.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"OutputDirectory\":  \"").Append(JsonEscape(PreparationPaths.Relative(context.Data, summary.OutputDirectory))).Append("\",\r\n");
            text.Append("    \"Limitations\":  [\r\n");
            for (int i = 0; i < limitations.Length; i++)
            {
                text.Append("                        \"").Append(JsonEscape(limitations[i])).Append('"');
                text.Append(i == limitations.Length - 1 ? "\r\n" : ",\r\n");
            }
            text.Append("                    ]\r\n");
            text.Append("}\r\n");
            File.WriteAllText(Path.Combine(context.Output, "summary.json"), text.ToString(), new UTF8Encoding(true));
        }

        /// <summary>Replaces the temporary folder in a record's text with the folder the stage will occupy.</summary>
        static void RewriteRecordedRoot(string folder, string built, string declared, string[] names)
        {
            foreach (string name in names)
            {
                string path = Path.Combine(folder, name);
                if (!File.Exists(path)) continue;
                string text = File.ReadAllText(path);
                if (text.IndexOf(built, StringComparison.Ordinal) < 0) continue;
                File.WriteAllText(path, text.Replace(built, declared), new UTF8Encoding(true));
            }
        }

        static string JsonEscape(string value)
        {
            StringBuilder text = new StringBuilder(value.Length + 8);
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (character < ' ') text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(character);
                        break;
                }
            }
            return text.ToString();
        }

        /// <summary>Import-Csv: quoted fields, doubled quotes, CRLF rows, UTF8 with or without a BOM.</summary>
        static List<string[]> ReadCsv(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            List<string[]> rows = new List<string[]>();
            List<string> fields = new List<string>();
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char character = text[i];
                if (quoted)
                {
                    if (character == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else quoted = false;
                    }
                    else field.Append(character);
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                if (character == ',') { fields.Add(field.ToString()); field.Length = 0; continue; }
                if (character == '\r') { continue; }
                if (character == '\n')
                {
                    fields.Add(field.ToString());
                    field.Length = 0;
                    rows.Add(fields.ToArray());
                    fields.Clear();
                    continue;
                }
                field.Append(character);
            }
            if (field.Length > 0 || fields.Count > 0)
            {
                fields.Add(field.ToString());
                rows.Add(fields.ToArray());
            }
            if (rows.Count > 0 && rows[0].Length > 0 && rows[0][0].Length == 0) rows.RemoveAt(0);
            return rows;
        }
    }
}
