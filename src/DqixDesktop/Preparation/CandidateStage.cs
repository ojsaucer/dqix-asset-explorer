using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// Port of the 2D half of Get-DqixTextureCandidates.ps1: sprite parts, native tile sheets, the
    /// duplicate-archive alias rows, and the three report files. The Nitro half (apicula contexts and
    /// texture/palette pairing) is a second slice, so this entry point stays out of the pipeline until
    /// that slice lands.
    /// </summary>
    public static class CandidateStage
    {
        public sealed class Summary
        {
            public int CandidateOccurrences, ReviewItems, NitroContexts, Images;
            public string OutputDirectory;
        }

        internal sealed class Candidate
        {
            public string ImagePath, Source, SourcePath, SourceTexture, Palette, Evidence, Kind, Category, Language,
                OriginalId, Layout, PaletteSource, PalettePath, Bindings, DecodedSourcePath, WrapperChain;
        }

        internal sealed class ReviewRow
        {
            public string Source, SourcePath, OriginalId, Reason;
        }

        internal sealed class TwoFile
        {
            public string Key, Source, Path, Kind, Decoded, Context, Status, Canonical, Id, Parent, Extension;
            public bool IsNitro;
        }

        sealed class ImageRow
        {
            public string Id, Source, Path, Kind, PaletteId, PaletteBank, Pairing, TilesId;
        }

        sealed class RowGroup
        {
            public string Name;
            public List<ImageRow> Images = new List<ImageRow>();
        }

        sealed class Approval
        {
            public string Source, SourceSHA256, PixelOrder, Evidence;
        }

        static readonly string[] CandidateColumns = new string[]
        {
            "ImagePath", "Source", "SourcePath", "SourceTexture", "Palette", "Evidence", "Kind", "Category",
            "Language", "OriginalId", "Layout", "PaletteSource", "PalettePath", "Bindings", "DecodedSourcePath",
            "WrapperChain"
        };

        static readonly string[] ReviewColumns = new string[] { "Source", "SourcePath", "OriginalId", "Reason" };

        static readonly Regex LanguageTag = new Regex(@"(?i)(?:_|-)(en|de|fr|es|it|jp|ja)(?=[_.\\ >-]|$)", RegexOptions.CultureInvariant);
        static readonly Regex TextWord = new Regex(@"(?i)(?:^|[\\ >_])(font|message|mes|word|text|label)(?:[\\ >_.-]|$)", RegexOptions.CultureInvariant);
        // The separator before a member inside an archive is " > ", so the rule must catch both forms.
        static readonly Regex SvmAnywhere = new Regex(@"(?:[\\/]| > )\.svn[\\/]", RegexOptions.CultureInvariant);
        static readonly Regex SpriteLanguageSuffix = new Regex("(?i)_(de|es|fr|it)(?=\\.spr$)", RegexOptions.CultureInvariant);
        static readonly Regex Hex64 = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

        /// <summary>Runs only the 2D passes. Used for the slice parity check and the stage tests.</summary>
        public static Summary RunTwoDimensional(string buildDirectory, string sourceRoot, string outputDirectory, Action<string> log, CancellationToken token)
        {
            return RunCore(buildDirectory, sourceRoot, outputDirectory, false, log, token, null);
        }

        /// <summary>
        /// The whole stage: Nitro contexts first, then the 2D passes, then the alias rows. When the body
        /// builds in a staging folder that is moved into place afterwards, imagePathRoot names the folder
        /// the images end up in, so the rows never point at a temporary folder.
        /// </summary>
        public static Summary RunFull(string buildDirectory, string sourceRoot, string outputDirectory, Action<string> log, CancellationToken token, string imagePathRoot = null)
        {
            return RunCore(buildDirectory, sourceRoot, outputDirectory, true, log, token, imagePathRoot);
        }

        static Summary RunCore(string buildDirectory, string sourceRoot, string outputDirectory, bool nitro, Action<string> log, CancellationToken token, string imagePathRoot)
        {
            if (log == null) log = delegate(string message) { };
            string data = Path.GetFullPath(buildDirectory);
            string twoRoot = Path.Combine(data, "TEXTURE_2D");
            string twoNamespace = Path.GetFileName(twoRoot);
            string output = Path.GetFullPath(outputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Choose a new candidate directory: " + output);
            Directory.CreateDirectory(Path.Combine(output, "images"));
            Directory.CreateDirectory(Path.Combine(output, "logs"));

            Dictionary<string, Approval> approvals = ReadSpriteLayoutEvidence(
                Dqix.Working.DqixBundledSources.ContractFile(Path.GetFullPath(sourceRoot), "dqix-sprite-layout-evidence.json"), data, token);

            List<Candidate> candidates = new List<Candidate>();
            List<ReviewRow> review = new List<ReviewRow>();
            List<TwoFile> allRecords = new List<TwoFile>();
            // files.csv rows keep the export identity; the 2D passes name them with the 2D namespace.
            Dictionary<string, TwoFile> exportFiles = new Dictionary<string, TwoFile>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, TwoFile> twoFiles = new Dictionary<string, TwoFile>(StringComparer.OrdinalIgnoreCase);
            // Sprite records by source identity, for the byte-identity check against the English member.
            Dictionary<string, TwoFile> spriteSources = new Dictionary<string, TwoFile>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> ambiguousSpriteSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, TwoFile> sources = new Dictionary<string, TwoFile>(StringComparer.Ordinal);
            Dictionary<string, TwoFile> byPath = new Dictionary<string, TwoFile>(StringComparer.OrdinalIgnoreCase);
            List<string[]> filesRows = ReadCsv(Path.Combine(twoRoot, "files.csv"));
            List<string[]> imageRows = ReadCsv(Path.Combine(twoRoot, "images.csv"));
            Dictionary<string, int> fileIndex = Index(filesRows[0]);
            Dictionary<string, int> imageIndex = Index(imageRows[0]);

            for (int i = 1; i < filesRows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                string[] row = filesRows[i];
                TwoFile record = new TwoFile
                {
                    Key = "TEXTURE_EXPORT:" + Cell(row, fileIndex, "Id"),
                    Source = Cell(row, fileIndex, "Source"),
                    Path = PreparationPaths.Resolve(data, Cell(row, fileIndex, "Path")),
                    Kind = Cell(row, fileIndex, "Kind"),
                    Decoded = PreparationPaths.Resolve(data, Cell(row, fileIndex, "Path")),
                    Context = "TEXTURE_EXPORT:" + Cell(row, fileIndex, "Parent"),
                    Status = Cell(row, fileIndex, "Status"),
                    Canonical = "TEXTURE_EXPORT:" + Cell(row, fileIndex, "CanonicalId"),
                    Id = Cell(row, fileIndex, "Id"),
                    Parent = Cell(row, fileIndex, "Parent"),
                    Extension = Cell(row, fileIndex, "Extension")
                };
                allRecords.Add(record);
                sources[record.Key] = record;
                byPath[record.Path] = record;
                exportFiles[Cell(row, fileIndex, "Id")] = record;
                TwoFile two = new TwoFile { Key = twoNamespace + ":" + Cell(row, fileIndex, "Id"), Source = record.Source, Path = record.Path, Kind = record.Kind };
                twoFiles[Cell(row, fileIndex, "Id")] = two;
                if (String.Equals(two.Kind, "SPR", StringComparison.OrdinalIgnoreCase))
                {
                    // A source that names two records cannot prove which member is the English peer, so the
                    // byte-identity check never uses it and the row is admitted.
                    if (spriteSources.ContainsKey(two.Source)) { spriteSources.Remove(two.Source); ambiguousSpriteSources.Add(two.Source); }
                    else if (!ambiguousSpriteSources.Contains(two.Source)) spriteSources[two.Source] = two;
                }
            }
            // The Nitro half reads the export manifest: those rows carry the archive extension and the
            // decoded copy of an unresolved resource.
            List<TwoFile> exportRecords = new List<TwoFile>();
            List<string[]> exportRows = ReadCsv(Path.Combine(data, "TEXTURE_EXPORT\\files.csv"));
            Dictionary<string, int> exportIndex = Index(exportRows[0]);
            for (int i = 1; i < exportRows.Count; i++)
            {
                string[] row = exportRows[i];
                TwoFile record = new TwoFile
                {
                    Key = "TEXTURE_EXPORT:" + Cell(row, exportIndex, "Id"),
                    Source = Cell(row, exportIndex, "Source"),
                    Path = PreparationPaths.Resolve(data, Cell(row, exportIndex, "Path")),
                    Kind = Cell(row, exportIndex, "Kind"),
                    Decoded = PreparationPaths.Resolve(data, Cell(row, exportIndex, "Path")),
                    Context = "TEXTURE_EXPORT:" + Cell(row, exportIndex, "Parent"),
                    Status = Cell(row, exportIndex, "Status"),
                    Canonical = "TEXTURE_EXPORT:" + Cell(row, exportIndex, "CanonicalId"),
                    Id = Cell(row, exportIndex, "Id"),
                    Parent = Cell(row, exportIndex, "Parent"),
                    Extension = Cell(row, exportIndex, "Extension")
                };
                exportRecords.Add(record);
                sources[record.Key] = record;
                byPath[record.Path] = record;
            }
            // The effects export is optional; when it exists its rows join the same record set.
            string effectsManifest = Path.Combine(data, "TEXTURE_EFFECTS\\files.csv");
            if (File.Exists(effectsManifest))
            {
                List<string[]> effectsRows = ReadCsv(effectsManifest);
                Dictionary<string, int> effectsIndex = Index(effectsRows[0]);
                for (int i = 1; i < effectsRows.Count; i++)
                {
                    string[] row = effectsRows[i];
                    TwoFile record = new TwoFile
                    {
                        Key = "TEXTURE_EFFECTS:" + Cell(row, effectsIndex, "Id"),
                        Source = "data\\effect\\" + Cell(row, effectsIndex, "Source"),
                        Path = PreparationPaths.Resolve(data, Cell(row, effectsIndex, "Path")),
                        Kind = Cell(row, effectsIndex, "Kind"),
                        Decoded = PreparationPaths.Resolve(data, Cell(row, effectsIndex, "Path")),
                        Context = "TEXTURE_EFFECTS:" + Cell(row, effectsIndex, "Parent"),
                        Status = Cell(row, effectsIndex, "Status"),
                        Canonical = "TEXTURE_EFFECTS:" + Cell(row, effectsIndex, "CanonicalId"),
                        Id = Cell(row, effectsIndex, "Id"),
                        Parent = Cell(row, effectsIndex, "Parent"),
                        Extension = Cell(row, effectsIndex, "Extension")
                    };
                    exportRecords.Add(record);
                    sources[record.Key] = record;
                    byPath[record.Path] = record;
                }
            }
            int sequence = 0;
            int nitroContexts = 0;
            if (nitro) nitroContexts = CandidateNitro.Run(data, sourceRoot, output, exportRecords, sources, byPath, candidates, review, ref sequence, log, token);

            List<ImageRow> images = new List<ImageRow>();
            for (int i = 1; i < imageRows.Count; i++)
            {
                string[] row = imageRows[i];
                images.Add(new ImageRow
                {
                    Id = Cell(row, imageIndex, "Id"),
                    Source = Cell(row, imageIndex, "Source"),
                    Path = PreparationPaths.Resolve(data, Cell(row, imageIndex, "Path")),
                    Kind = Cell(row, imageIndex, "Kind"),
                    PaletteId = Cell(row, imageIndex, "PaletteId"),
                    PaletteBank = Cell(row, imageIndex, "PaletteBank"),
                    Pairing = Cell(row, imageIndex, "Pairing"),
                    TilesId = Cell(row, imageIndex, "TilesId")
                });
            }

            // Failed sprites join the sprite list after the parsed groups, as the script does.
            List<RowGroup> spriteGroups = Groups(images, "sprite-frame");
            for (int i = 1; i < filesRows.Count; i++)
            {
                string[] row = filesRows[i];
                if (Cell(row, fileIndex, "Kind") != "SPR" || Cell(row, fileIndex, "Status") != "failed") continue;
                RowGroup failed = new RowGroup { Name = Cell(row, fileIndex, "Id") };
                failed.Images.Add(new ImageRow { Id = failed.Name, Source = Cell(row, fileIndex, "Source"), Path = PreparationPaths.Resolve(data, Cell(row, fileIndex, "Path")) });
                spriteGroups.Add(failed);
            }

            List<ImageRow> screens = new List<ImageRow>();
            foreach (ImageRow image in images) if (image.Kind == "screen-layer") screens.Add(image);

            using (DqixStageResourceSession session = DqixStageResourceSession.Open("candidates", data))
            {
                Dictionary<string, string> fileHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                List<DqixResourceDescriptor> resources = new List<DqixResourceDescriptor>();
                List<SpriteWork> spriteWork = new List<SpriteWork>();
                List<TileWork> tileWork = new List<TileWork>();
                foreach (RowGroup group in spriteGroups)
                {
                    SpriteWork work = new SpriteWork { Group = group };
                    TwoFile record;
                    if (group.Name != null && twoFiles.TryGetValue(group.Name, out record))
                    {
                        work.Record = record;
                        if (SvmAnywhere.IsMatch(record.Source)) work.SkipReview = "Development copy excluded from primary runtime candidates.";
                        else
                        {
                            string languageReview;
                            if (!SpriteAdmitted(record, spriteSources, token, out languageReview)) work.SkipReview = languageReview;
                            else
                            {
                                string relative = session.RelativePath(record.Path);
                                string content = DqixStageResourceSession.CanonicalHash("candidate-sprite-1\n" + (record.Source ?? "") + "\n" +
                                    (record.Kind ?? "") + "\n" + relative + "\n" + FileHashCached(fileHashes, record.Path));
                                work.Descriptor = session.Describe("preview", relative, "sprite|" + (record.Source ?? ""), content, FileLength(record.Path));
                                resources.Add(work.Descriptor);
                            }
                        }
                    }
                    spriteWork.Add(work);
                }
                List<RowGroup> tileGroups = Groups(images, "raw-tiles");
                foreach (RowGroup group in tileGroups)
                {
                    TileWork work = new TileWork { Group = group };
                    TwoFile record;
                    if (group.Name != null && twoFiles.TryGetValue(group.Name, out record))
                    {
                        work.Record = record;
                        if (SvmAnywhere.IsMatch(record.Source)) work.SkipReview = "Development copy excluded.";
                        else
                        {
                            string relative = session.RelativePath(record.Path);
                            string paletteKey = "";
                            ImageRow first = group.Images[0];
                            TwoFile paletteRecord;
                            if (twoFiles.TryGetValue(first.PaletteId, out paletteRecord))
                            {
                                paletteKey = (paletteRecord.Source ?? "") + "|" + session.RelativePath(paletteRecord.Path) + "|" +
                                    FileHashCached(fileHashes, paletteRecord.Path);
                            }
                            StringBuilder content = new StringBuilder();
                            content.Append("candidate-tile-1\n").Append(record.Source ?? "").Append('\n').Append(record.Kind ?? "").Append('\n')
                                .Append(relative).Append('\n').Append(FileHashCached(fileHashes, record.Path)).Append('\n').Append(paletteKey).Append('\n');
                            foreach (ImageRow option in group.Images)
                            {
                                content.Append("option:").Append(option.PaletteBank).Append('|').Append(option.Pairing).Append('|').Append(option.Kind);
                                TwoFile optionPalette;
                                if (twoFiles.TryGetValue(option.PaletteId, out optionPalette))
                                    content.Append('|').Append(optionPalette.Source).Append('|').Append(session.RelativePath(optionPalette.Path));
                                TwoFile optionTiles;
                                if (twoFiles.TryGetValue(option.TilesId, out optionTiles))
                                    content.Append('|').Append(optionTiles.Source).Append('|').Append(session.RelativePath(optionTiles.Path));
                                // The rendered option PNG is read when an evidenced single bank uses it.
                                // Its bytes are part of this resource's input, not just its path.
                                content.Append('|').Append(FileHashCached(fileHashes, option.Path));
                                content.Append('\n');
                            }
                            foreach (ImageRow use in ScreenUses(screens, group.Name, first.PaletteId))
                            {
                                TwoFile screenRecord;
                                if (!twoFiles.TryGetValue(use.Id, out screenRecord)) { content.Append("screen-missing\n"); continue; }
                                if (!TextLanguageOk(screenRecord.Source)) continue;
                                content.Append("screen:").Append(screenRecord.Source).Append('|').Append(screenRecord.Kind).Append('|')
                                    .Append(session.RelativePath(screenRecord.Path)).Append('|').Append(FileHashCached(fileHashes, screenRecord.Path)).Append('\n');
                            }
                            string contentHash = DqixStageResourceSession.CanonicalHash(content.ToString());
                            string chain = "tile|" + (record.Source ?? "") + "|" + (paletteRecord == null ? "" : (paletteRecord.Source ?? "") + "|" + session.RelativePath(paletteRecord.Path));
                            work.Descriptor = session.Describe("preview", relative, chain, contentHash, FileLength(record.Path));
                            resources.Add(work.Descriptor);
                        }
                    }
                    tileWork.Add(work);
                }

                session.Plan(resources.ToArray());

                foreach (SpriteWork work in spriteWork)
                {
                    token.ThrowIfCancellationRequested();
                    if (work.Record == null) continue;
                    if (work.SkipReview != null) { review.Add(ReviewOf(work.Record, work.SkipReview)); continue; }
                    Outcome outcome;
                    DqixResourceRecord cached;
                    if (session.TryReuse(work.Descriptor.Identity, out cached)) outcome = DecodeOutcome(cached, session);
                    else
                    {
                        outcome = ProcessSpriteGroup(work.Record, approvals, token);
                        RecordOutcome(session, data, work.Descriptor, outcome);
                    }
                    EmitOutcome(outcome, candidates, ref sequence, output, review);
                }

                foreach (TileWork work in tileWork)
                {
                    token.ThrowIfCancellationRequested();
                    if (work.Record == null) continue;
                    if (work.SkipReview != null) { review.Add(ReviewOf(work.Record, work.SkipReview)); continue; }
                    Outcome outcome;
                    DqixResourceRecord cached;
                    if (session.TryReuse(work.Descriptor.Identity, out cached)) outcome = DecodeOutcome(cached, session);
                    else
                    {
                        outcome = ProcessTileGroup(data, work.Group, work.Record, twoFiles, screens, token);
                        RecordOutcome(session, data, work.Descriptor, outcome);
                    }
                    EmitOutcome(outcome, candidates, ref sequence, output, review);
                }

                DqixResourceRunResult run = session.Commit(token);
                if (run != null) log("Candidates resource store: " + Text(run.Processed.Count) + " processed, " + Text(run.Reused.Count) + " reused");
            }

            // Exact duplicate archives take alias rows that point at the same image bytes.
            List<Candidate> baseCandidates = new List<Candidate>(candidates);
            List<string> canonicalSources = new List<string>();
            List<TwoFile> duplicates = new List<TwoFile>();
            foreach (TwoFile record in exportRecords)
            {
                if (record.Status != "duplicate-archive") continue;
                TwoFile canonical;
                if (!sources.TryGetValue(record.Canonical ?? "", out canonical)) continue;
                duplicates.Add(record);
                canonicalSources.Add(canonical.Source);
            }
            Dictionary<string, List<Candidate>> aliases = ArchiveAliasIndex(baseCandidates, canonicalSources);
            foreach (TwoFile duplicate in duplicates)
            {
                TwoFile canonical = sources[duplicate.Canonical];
                List<Candidate> matches;
                if (!aliases.TryGetValue(canonical.Source, out matches)) continue;
                foreach (Candidate candidate in matches)
                {
                    Candidate alias = new Candidate
                    {
                        ImagePath = candidate.ImagePath,
                        Source = duplicate.Source + candidate.Source.Substring(canonical.Source.Length),
                        SourcePath = duplicate.Path,
                        SourceTexture = candidate.SourceTexture,
                        Palette = candidate.Palette,
                        Evidence = candidate.Evidence + "; byte-identical-archive-alias",
                        Kind = candidate.Kind,
                        OriginalId = duplicate.Key + ":alias:" + candidate.OriginalId,
                        Layout = candidate.Layout,
                        PaletteSource = candidate.PaletteSource,
                        PalettePath = candidate.PalettePath,
                        Bindings = candidate.Bindings,
                        DecodedSourcePath = candidate.DecodedSourcePath,
                        WrapperChain = candidate.WrapperChain
                    };
                    alias.Language = GetLanguage(alias.Source);
                    alias.Category = GetCategory(alias.Source);
                    candidates.Add(alias);
                }
            }

            // The script writes its rows straight into TEXTURE_CANDIDATES. A staged body builds beside
            // the build folder, so its rows must name the destination instead of the temporary folder.
            if (!String.IsNullOrEmpty(imagePathRoot))
            {
                string destination = Path.GetFullPath(imagePathRoot);
                foreach (Candidate candidate in candidates)
                    if (candidate.ImagePath != null && candidate.ImagePath.StartsWith(output + "\\", StringComparison.OrdinalIgnoreCase))
                        candidate.ImagePath = Path.Combine(destination, candidate.ImagePath.Substring(output.Length + 1));
            }
            WriteCsv(Path.Combine(output, "candidates.csv"), CandidateColumns, candidates.Count == 0 ? null : CandidateLines(candidates, data, output, imagePathRoot));
            WriteCsv(Path.Combine(output, "review.csv"), ReviewColumns, review.Count == 0 ? null : ReviewLines(review, data));
            WriteSummary(Path.Combine(output, "summary.json"), candidates.Count, review.Count, nitroContexts, sequence);
            log("DQIX candidates: " + Text(candidates.Count) + " rows, " + Text(review.Count) + " review, " + Text(sequence) + " images; " + output);
            return new Summary { CandidateOccurrences = candidates.Count, ReviewItems = review.Count, NitroContexts = nitroContexts, Images = sequence, OutputDirectory = output };
        }

        sealed class SpriteWork
        {
            public RowGroup Group;
            public TwoFile Record;
            public string SkipReview;
            public DqixResourceDescriptor Descriptor;
        }

        sealed class TileWork
        {
            public RowGroup Group;
            public TwoFile Record;
            public string SkipReview;
            public DqixResourceDescriptor Descriptor;
        }

        sealed class OutcomeImage
        {
            public string ArtifactName, SourceTexture, Palette, Evidence, Kind, Layout, PaletteSource, PalettePath, Bindings, OriginalId, SourcePath, Source, DecodedSourcePath;
            public byte[] Data;
        }

        sealed class Outcome
        {
            public List<OutcomeImage> Images = new List<OutcomeImage>();
            public List<ReviewRow> Reviews = new List<ReviewRow>();
        }

        static string FileHashCached(Dictionary<string, string> cache, string path)
        {
            string key = path ?? "";
            string hash;
            if (cache.TryGetValue(key, out hash)) return hash;
            hash = File.Exists(key) ? DqixStageResourceSession.HashFile(key) : DqixStageResourceSession.CanonicalHash("missing:" + key);
            cache[key] = hash;
            return hash;
        }

        static long FileLength(string path)
        {
            return File.Exists(path) ? new FileInfo(path).Length : 0;
        }

        static Outcome ProcessSpriteGroup(TwoFile record, Dictionary<string, Approval> approvals, CancellationToken token)
        {
            Outcome outcome = new Outcome();
            try
            {
                byte[] spriteBytes = Call("ReadAllBytes", 1, delegate { return File.ReadAllBytes(record.Path); });
                DqixGraphics.Sprite sprite = Call("ReadSprite", 1, delegate { return DqixGraphics.ReadSprite(spriteBytes); });
                Approval approval = GetApproval(approvals, record.Source, record.Path, token);
                for (int f = 0; f < sprite.Frames.Count; f++)
                {
                    for (int p = 0; p < sprite.Frames[f].Parts.Count; p++)
                    {
                        DqixGraphics.Part part = sprite.Frames[f].Parts[p];
                        if (sprite.Version == 4 && (part.Width > 128 || part.Height > 128) && approval == null)
                        {
                            outcome.Reviews.Add(ReviewOf(record, "Wide v4 SPR part frame=" + Text(f) + " part=" + Text(p) +
                                " is structurally parsed, but its asset-specific row-major upload path is unverified; excluded from the primary library."));
                            continue;
                        }
                        Bitmap bitmap = Call("SpritePart", 5, delegate { return DqixTextureEvidence.SpritePart(part.Width, part.Height, sprite.Bits, part.Pixels, sprite.Palette); });
                        string name = Path.GetFileNameWithoutExtension(record.Path) + string.Format(CultureInfo.InvariantCulture, "_f{0:D3}_part{1:D2}", f, p);
                        string evidence = "embedded-sprite-part-palette";
                        if (approval != null) evidence += "; " + approval.Evidence + "; source SHA256=" + approval.SourceSHA256;
                        AddOutcomeImage(outcome, record, bitmap, name, "embedded", evidence, "sprite-part",
                            "row-major; frame=" + Text(f) + "; part=" + Text(p) + "; x=" + Text(part.X) + "; y=" + Text(part.Y) +
                            "; bits=" + Text(sprite.Bits) + "; paletteOffset=" + Text(sprite.PaletteOffset), record, "");
                    }
                }
            }
            catch (Exception failure)
            {
                outcome.Reviews.Add(ReviewOf(record, "Sprite part decode failed: " + failure.Message));
            }
            return outcome;
        }

        static Outcome ProcessTileGroup(string data, RowGroup group, TwoFile record, Dictionary<string, TwoFile> twoFiles, List<ImageRow> screens, CancellationToken token)
        {
            Outcome outcome = new Outcome();
            ImageRow first = group.Images[0];
            try
            {
                byte[] bytes = Call("ReadAllBytes", 1, delegate { return File.ReadAllBytes(record.Path); });
                DqixGraphics.Tiles tiles = record.Kind == "NCGR"
                    ? Call("ReadNcgr", 1, delegate { return DqixGraphics.ReadNcgr(bytes); })
                    : Call("ReadTiles", 1, delegate { return DqixGraphics.ReadTiles(bytes); });
                if (tiles.DisplayDimensions) { outcome.Reviews.Add(ReviewOf(record, "Tile sheet uses inferred display geometry, not a native layout.")); return outcome; }
                if (tiles.VramTransfer) { outcome.Reviews.Add(ReviewOf(record, "VRAM transfer texture layout needs a runtime mapping.")); return outcome; }
                TwoFile paletteRecord = twoFiles[first.PaletteId];
                byte[] paletteBytes = Call("ReadAllBytes", 1, delegate { return File.ReadAllBytes(paletteRecord.Path); });
                int bankCount = paletteRecord.Kind == "NCLR"
                    ? Call("ReadNclr", 1, delegate { return DqixGraphics.ReadNclr(paletteBytes); }).Banks.Length
                    : Call("ReadPalette", 1, delegate { return DqixGraphics.ReadPalette(paletteBytes); }).Length / (1 << tiles.Bits);
                List<ImageRow> uses = ScreenUses(screens, group.Name, first.PaletteId);
                ImageRow chosen = null;
                string evidence = "";
                if (bankCount == 1 && first.Pairing == "exact-basename")
                {
                    chosen = first;
                    evidence = "exact-source-basename-single-palette";
                }
                else
                {
                    Dictionary<int, int> banks = new Dictionary<int, int>();
                    foreach (ImageRow use in uses)
                    {
                        TwoFile screenRecord = twoFiles[use.Id];
                        if (!TextLanguageOk(screenRecord.Source)) continue;
                        byte[] screenBytes = Call("ReadAllBytes", 1, delegate { return File.ReadAllBytes(screenRecord.Path); });
                        DqixGraphics.Screen screen = ReadScreen(screenRecord.Kind, screenBytes);
                        foreach (ushort entry in screen.Entries)
                        {
                            int tile = entry & 1023;
                            int bank = tiles.Bits == 8 && screen.ColorMode == 1 ? 0 : (entry >> 12) & 15;
                            int existing;
                            if (banks.TryGetValue(tile, out existing) && existing != bank)
                                throw new InvalidDataException("Source tile is used with multiple genuine banks; no single source-sheet palette assignment.");
                            banks[tile] = bank;
                        }
                    }
                    List<int> uniqueBanks = new List<int>(new HashSet<int>(banks.Values));
                    uniqueBanks.Sort();
                    if (banks.Count == tiles.Count && uniqueBanks.Count == 1)
                    {
                        foreach (ImageRow option in group.Images)
                        {
                            int optionBank;
                            if (Int32.TryParse(option.PaletteBank, NumberStyles.Integer, CultureInfo.InvariantCulture, out optionBank) && optionBank == uniqueBanks[0])
                            {
                                chosen = option;
                                break;
                            }
                        }
                        evidence = "screen-references-all-source-tiles-single-bank";
                    }
                }
                if (chosen == null && paletteRecord.Kind == "PALT")
                {
                    List<DqixGraphics.Screen> nativeScreens = new List<DqixGraphics.Screen>();
                    List<string[]> screenEvidence = new List<string[]>();
                    foreach (ImageRow use in uses)
                    {
                        TwoFile screenRecord = twoFiles[use.Id];
                        if (!TextLanguageOk(screenRecord.Source)) continue;
                        byte[] screenBytes = Call("ReadAllBytes", 1, delegate { return File.ReadAllBytes(screenRecord.Path); });
                        DqixGraphics.Screen screen = ReadScreen(screenRecord.Kind, screenBytes);
                        nativeScreens.Add(screen);
                        screenEvidence.Add(new string[] { screenRecord.Source, PreparationPaths.Relative(data, screenRecord.Path), DqixPreparationFiles.Hash(screenRecord.Path, token) });
                    }
                    if (nativeScreens.Count > 0)
                    {
                        DqixGraphics.Screen[] screenArray = nativeScreens.ToArray();
                        int[] tileBanks = Call("ResolveTileBanks", 2, delegate { return DqixGraphics.ResolveTileBanks(tiles, screenArray); });
                        ushort[] palette = Call("ReadPalette", 1, delegate { return DqixGraphics.ReadPalette(paletteBytes); });
                        Bitmap bitmap = Call("RenderTiles", 3, delegate { return DqixGraphics.RenderTiles(tiles, palette, tileBanks); });
                        string bindings = TileBindingJson(tileBanks, screenEvidence);
                        AddOutcomeImage(outcome, record, bitmap, Path.GetFileNameWithoutExtension(record.Path), "per-tile:screen-evidenced",
                            "screen-evidenced-native-tile-banks; -1 denotes proven all-zero transparent unreferenced tiles, not a guessed bank",
                            "native-tile-sheet",
                            "native " + Text(tiles.Width * 8) + "x" + Text(tiles.Height * 8) + "; bits=" + Text(tiles.Bits) + "; linear=" + Bool(tiles.Linear),
                            paletteRecord, bindings);
                        return outcome;
                    }
                }
                if (chosen == null)
                {
                    outcome.Reviews.Add(ReviewOf(record, "No evidenced palette for every tile in the native sheet; blanket bank variants excluded."));
                    return outcome;
                }
                using (Bitmap variant = Call(".ctor", 1, delegate { return new Bitmap(chosen.Path); }))
                {
                    AddOutcomeImage(outcome, record, variant, Path.GetFileNameWithoutExtension(record.Path), "bank:" + chosen.PaletteBank,
                        evidence, "native-tile-sheet",
                        "native " + Text(tiles.Width * 8) + "x" + Text(tiles.Height * 8) + "; bits=" + Text(tiles.Bits) + "; linear=" + Bool(tiles.Linear),
                        paletteRecord, "");
                }
            }
            catch (Exception failure)
            {
                outcome.Reviews.Add(ReviewOf(record, "Tile-sheet eligibility failed: " + failure.Message));
            }
            return outcome;
        }

        static void AddOutcomeImage(Outcome outcome, TwoFile record, Bitmap bitmap, string name, string palette,
            string evidence, string kind, string layout, TwoFile paletteRecord, string bindings)
        {
            byte[] png;
            try
            {
                using (MemoryStream stream = new MemoryStream())
                {
                    bitmap.Save(stream, ImageFormat.Png);
                    png = stream.ToArray();
                }
            }
            finally { bitmap.Dispose(); }
            OutcomeImage image = new OutcomeImage
            {
                ArtifactName = "image-" + outcome.Images.Count.ToString(CultureInfo.InvariantCulture) + ".png",
                Data = png,
                SourceTexture = name,
                Palette = palette,
                Evidence = evidence,
                Kind = kind,
                Layout = layout,
                PaletteSource = paletteRecord == null ? "" : paletteRecord.Source,
                PalettePath = paletteRecord == null ? "" : paletteRecord.Path,
                Bindings = bindings,
                OriginalId = record.Key,
                SourcePath = record.Path,
                Source = record.Source,
                DecodedSourcePath = record.Path
            };
            outcome.Images.Add(image);
        }

        static string B64(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }
        static string UnB64(string value) { return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? "")); }

        // Stored paths are build-relative so the candidates store manifest and index do not depend
        // on the workspace location. DecodeOutcome and the CSV writers accept both forms.
        static string EncodeOutcome(Outcome outcome, string data)
        {
            StringBuilder text = new StringBuilder();
            foreach (OutcomeImage image in outcome.Images)
            {
                text.Append("I|").Append(image.ArtifactName)
                    .Append('|').Append(B64(image.SourceTexture)).Append('|').Append(B64(image.Palette)).Append('|').Append(B64(image.Evidence))
                    .Append('|').Append(B64(image.Kind)).Append('|').Append(B64(image.Layout)).Append('|').Append(B64(image.PaletteSource))
                    .Append('|').Append(B64(PreparationPaths.Relative(data, image.PalettePath))).Append('|').Append(B64(image.Bindings)).Append('|').Append(B64(image.OriginalId))
                    .Append('|').Append(B64(PreparationPaths.Relative(data, image.SourcePath))).Append('|').Append(B64(image.Source)).Append('|').Append(B64(PreparationPaths.Relative(data, image.DecodedSourcePath))).Append('\n');
            }
            foreach (ReviewRow row in outcome.Reviews)
                text.Append("R|").Append(B64(row.Source)).Append('|').Append(B64(PreparationPaths.Relative(data, row.SourcePath))).Append('|').Append(B64(row.OriginalId)).Append('|').Append(B64(row.Reason)).Append('\n');
            return text.ToString();
        }

        static Outcome DecodeOutcome(DqixResourceRecord record, DqixStageResourceSession session)
        {
            Outcome outcome = new Outcome();
            string encoded;
            record.Fields.TryGetValue("Outcome", out encoded);
            if (String.IsNullOrEmpty(encoded)) throw new InvalidDataException("Cached candidate resource has no outcome: " + record.Identity);
            foreach (string line in encoded.Split('\n'))
            {
                if (line.Length == 0) continue;
                string[] parts = line.Split('|');
                if (parts[0] == "I" && parts.Length == 14)
                {
                    OutcomeImage image = new OutcomeImage
                    {
                        ArtifactName = parts[1],
                        SourceTexture = UnB64(parts[2]),
                        Palette = UnB64(parts[3]),
                        Evidence = UnB64(parts[4]),
                        Kind = UnB64(parts[5]),
                        Layout = UnB64(parts[6]),
                        PaletteSource = UnB64(parts[7]),
                        PalettePath = UnB64(parts[8]),
                        Bindings = UnB64(parts[9]),
                        OriginalId = UnB64(parts[10]),
                        SourcePath = UnB64(parts[11]),
                        Source = UnB64(parts[12]),
                        DecodedSourcePath = UnB64(parts[13])
                    };
                    image.Data = session.ReadReusedArtifact(record, image.ArtifactName);
                    outcome.Images.Add(image);
                }
                else if (parts[0] == "R" && parts.Length == 5)
                {
                    outcome.Reviews.Add(new ReviewRow { Source = UnB64(parts[1]), SourcePath = UnB64(parts[2]), OriginalId = UnB64(parts[3]), Reason = UnB64(parts[4]) });
                }
                else throw new InvalidDataException("Cached candidate resource outcome is malformed: " + record.Identity);
            }
            return outcome;
        }

        static void RecordOutcome(DqixStageResourceSession session, string data, DqixResourceDescriptor descriptor, Outcome outcome)
        {
            Dictionary<string, byte[]> artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (OutcomeImage image in outcome.Images) artifacts[image.ArtifactName] = image.Data;
            DqixResourceOutput output = new DqixResourceOutput();
            output.Status = "ok";
            output.Fields["Outcome"] = EncodeOutcome(outcome, data);
            session.RecordOutput(descriptor, output, artifacts);
        }

        static void EmitOutcome(Outcome outcome, List<Candidate> candidates, ref int sequence, string output, List<ReviewRow> review)
        {
            foreach (ReviewRow row in outcome.Reviews) review.Add(row);
            foreach (OutcomeImage image in outcome.Images)
            {
                sequence++;
                string path = Path.Combine(Path.Combine(output, "images"), "i" + sequence.ToString("D7", CultureInfo.InvariantCulture) + ".png");
                File.WriteAllBytes(path, image.Data);
                candidates.Add(new Candidate
                {
                    ImagePath = path,
                    Source = image.Source,
                    SourcePath = image.SourcePath,
                    SourceTexture = image.SourceTexture,
                    Palette = image.Palette,
                    Evidence = image.Evidence,
                    Kind = image.Kind,
                    Category = GetCategory(image.Source),
                    Language = GetLanguage(image.Source),
                    OriginalId = image.OriginalId,
                    Layout = image.Layout,
                    PaletteSource = image.PaletteSource,
                    PalettePath = image.PalettePath,
                    Bindings = image.Bindings,
                    DecodedSourcePath = image.DecodedSourcePath,
                    WrapperChain = ""
                });
            }
        }

        static Dictionary<string, List<Candidate>> ArchiveAliasIndex(List<Candidate> candidates, List<string> canonicalSources)
        {
            HashSet<string> wanted = new HashSet<string>(canonicalSources, StringComparer.Ordinal);
            Dictionary<string, List<Candidate>> index = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
            foreach (Candidate candidate in candidates)
            {
                int end = candidate.Source.IndexOf(" > ", StringComparison.Ordinal);
                while (end >= 0)
                {
                    string ancestor = candidate.Source.Substring(0, end);
                    if (wanted.Contains(ancestor))
                    {
                        List<Candidate> list;
                        if (!index.TryGetValue(ancestor, out list)) { list = new List<Candidate>(); index[ancestor] = list; }
                        list.Add(candidate);
                    }
                    end = candidate.Source.IndexOf(" > ", end + 3, StringComparison.Ordinal);
                }
            }
            return index;
        }

        static List<ImageRow> ScreenUses(List<ImageRow> screens, string tilesId, string paletteId)
        {
            List<ImageRow> uses = new List<ImageRow>();
            foreach (ImageRow screen in screens)
                if (screen.TilesId == tilesId && screen.PaletteId == paletteId) uses.Add(screen);
            return uses;
        }

        static List<RowGroup> Groups(List<ImageRow> images, string kind)
        {
            List<RowGroup> groups = new List<RowGroup>();
            Dictionary<string, RowGroup> byId = new Dictionary<string, RowGroup>(StringComparer.Ordinal);
            foreach (ImageRow image in images)
            {
                if (image.Kind != kind) continue;
                RowGroup group;
                if (!byId.TryGetValue(image.Id, out group)) { group = new RowGroup { Name = image.Id }; byId[image.Id] = group; groups.Add(group); }
                group.Images.Add(image);
            }
            groups.Sort(delegate(RowGroup left, RowGroup right) { return StringComparer.CurrentCulture.Compare(left.Name, right.Name); });
            return groups;
        }

        internal static void AddImage(List<Candidate> candidates, string output, TwoFile record, Bitmap bitmap, string name, string palette,
            string evidence, string kind, string layout, TwoFile paletteRecord, string bindings, ref int sequence)
        {
            sequence++;
            string path = Path.Combine(Path.Combine(output, "images"), "i" + sequence.ToString("D7", CultureInfo.InvariantCulture) + ".png");
            try { bitmap.Save(path, ImageFormat.Png); }
            finally { bitmap.Dispose(); }
            candidates.Add(new Candidate
            {
                ImagePath = path,
                Source = record.Source,
                SourcePath = record.Path,
                SourceTexture = name,
                Palette = palette,
                Evidence = evidence,
                Kind = kind,
                Category = GetCategory(record.Source),
                Language = GetLanguage(record.Source),
                OriginalId = record.Key,
                Layout = layout,
                PaletteSource = paletteRecord == null ? "" : paletteRecord.Source,
                PalettePath = paletteRecord == null ? "" : paletteRecord.Path,
                Bindings = bindings,
                DecodedSourcePath = record.Path,
                WrapperChain = ""
            });
        }

        internal static ReviewRow ReviewOf(TwoFile record, string reason)
        {
            return new ReviewRow { Source = record.Source, SourcePath = record.Path, OriginalId = record.Key, Reason = reason };
        }

        static string GetLanguage(string source)
        {
            List<string> found = new List<string>();
            foreach (Match match in LanguageTag.Matches(source))
            {
                string code = match.Groups[1].Value.ToLowerInvariant();
                if (!found.Contains(code)) found.Add(code);
            }
            if (found.Count > 1) return "Unknown";
            if (found.Count == 1) return found[0] == "en" ? "English" : found[0];
            if (TextWord.IsMatch(source)) return "Unknown";
            return "Neutral";
        }

        static bool TextLanguageOk(string source)
        {
            string language = GetLanguage(source);
            return language == "English" || language == "Neutral";
        }

        /// <summary>
        /// The ROM ships the sprite family in French, Spanish, German and Italian, so those parts are
        /// applicable resources. A non-English sprite part is admitted unless its bytes equal the English
        /// member's bytes with the same name; a byte-identical part adds no content and is named in the
        /// review as a duplicate by content identity. Everything that is not one of those four languages
        /// keeps the English-or-neutral rule.
        /// </summary>
        static bool SpriteAdmitted(TwoFile record, Dictionary<string, TwoFile> spriteSources, CancellationToken token, out string reason)
        {
            reason = "";
            if (TextLanguageOk(record.Source)) return true;
            string language = GetLanguage(record.Source);
            if (language != "de" && language != "es" && language != "fr" && language != "it")
            {
                reason = "Non-English or uncertain text language.";
                return false;
            }
            string peerSource = SpriteLanguageSuffix.Replace(record.Source, "_en");
            TwoFile peer;
            if (String.Equals(peerSource, record.Source, StringComparison.Ordinal) || !spriteSources.TryGetValue(peerSource, out peer)) return true;
            if (!File.Exists(record.Path) || !File.Exists(peer.Path)) return true;
            if (!String.Equals(DqixPreparationFiles.Hash(record.Path, token), DqixPreparationFiles.Hash(peer.Path, token), StringComparison.OrdinalIgnoreCase)) return true;
            reason = "Byte-identical to the English member " + peerSource + "; skipped as a duplicate by content identity, not by language.";
            return false;
        }

        static string GetCategory(string source)
        {
            if (Regex.IsMatch(source, @"(?i)\\enemy\\|\\enemy\.gp2")) return "Monsters";
            if (Regex.IsMatch(source, @"(?i)\\map\\|\\tmap\\|\\minimap\.gp2")) return "Environments";
            if (Regex.IsMatch(source, @"(?i)\\effect\\|\\skill\\")) return "Effects";
            if (Regex.IsMatch(source, @"(?i)\\menu\\")) return "UI";
            if (Regex.IsMatch(source, @"(?i)\\chara\\|\\chara_sub\\|\\chara_(mp|pc|pd)\.gp2")) return "Characters";
            if (Regex.IsMatch(source, @"(?i)(?:^|[\\ >])(?:bg_|obj_|arrow[0-9]|cursor|window)")) return "UI";
            return "Unclassified";
        }

        static Dictionary<string, Approval> ReadSpriteLayoutEvidence(string path, string workspaceRoot, CancellationToken token)
        {
            Dictionary<string, Approval> result = new Dictionary<string, Approval>(StringComparer.Ordinal);
            if (!File.Exists(path)) return result;
            Dictionary<string, object> evidence = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            object resources, approvals, schema;
            if (evidence == null || !evidence.TryGetValue("SchemaVersion", out schema) || Convert.ToInt32(schema, CultureInfo.InvariantCulture) != 1 ||
                !evidence.TryGetValue("RuntimeResources", out resources) || !evidence.TryGetValue("Approvals", out approvals))
                throw new InvalidDataException("Invalid sprite-layout evidence schema.");
            foreach (object item in AsList(resources))
            {
                Dictionary<string, object> resource = item as Dictionary<string, object>;
                object relative, sha;
                if (resource == null || !resource.TryGetValue("RelativePath", out relative) || !resource.TryGetValue("SHA256", out sha)) throw new InvalidDataException("Invalid sprite-layout runtime evidence record.");
                string relativePath = Convert.ToString(relative, CultureInfo.InvariantCulture);
                string expected = Convert.ToString(sha, CultureInfo.InvariantCulture);
                if (String.IsNullOrEmpty(relativePath) || !Hex64.IsMatch(expected ?? "")) throw new InvalidDataException("Invalid sprite-layout runtime evidence record.");
                string full = Path.GetFullPath(Path.Combine(workspaceRoot, relativePath));
                if (!full.StartsWith(workspaceRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Sprite-layout runtime evidence lies outside the workspace.");
                if (!File.Exists(full)) throw new InvalidDataException("Sprite-layout runtime evidence resource is missing: " + relativePath);
                if (!String.Equals(DqixPreparationFiles.Hash(full, token), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Sprite-layout runtime evidence changed or lies outside the workspace.");
            }
            foreach (object item in AsList(approvals))
            {
                Dictionary<string, object> approval = item as Dictionary<string, object>;
                object source, sha, order, note;
                if (approval == null || !approval.TryGetValue("Source", out source) || !approval.TryGetValue("SourceSHA256", out sha) ||
                    !approval.TryGetValue("PixelOrder", out order) || !approval.TryGetValue("Evidence", out note))
                    throw new InvalidDataException("Invalid or duplicate sprite-layout approval.");
                Approval record = new Approval
                {
                    Source = Convert.ToString(source, CultureInfo.InvariantCulture),
                    SourceSHA256 = Convert.ToString(sha, CultureInfo.InvariantCulture),
                    PixelOrder = Convert.ToString(order, CultureInfo.InvariantCulture),
                    Evidence = Convert.ToString(note, CultureInfo.InvariantCulture)
                };
                if (String.IsNullOrEmpty(record.Source) || !Hex64.IsMatch(record.SourceSHA256 ?? "") || record.PixelOrder != "row-major" ||
                    String.IsNullOrEmpty(record.Evidence) || result.ContainsKey(record.Source))
                    throw new InvalidDataException("Invalid or duplicate sprite-layout approval.");
                result.Add(record.Source, record);
            }
            return result;
        }

        static Approval GetApproval(Dictionary<string, Approval> approvals, string source, string sourcePath, CancellationToken token)
        {
            Approval approval;
            if (!approvals.TryGetValue(source, out approval)) return null;
            if (!String.Equals(DqixPreparationFiles.Hash(sourcePath, token), approval.SourceSHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Reviewed sprite-layout source bytes changed: " + source);
            return approval;
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }

        // PowerShell's ConvertTo-Json -Compress order for this hashtable: Screens, SchemaVersion, TileBanks.
        static string TileBindingJson(int[] tileBanks, List<string[]> screens)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\"Screens\":[");
            for (int i = 0; i < screens.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append("{\"SHA256\":\"").Append(JsonText(screens[i][2]))
                    .Append("\",\"Source\":\"").Append(JsonText(screens[i][0]))
                    .Append("\",\"SourcePath\":\"").Append(JsonText(screens[i][1])).Append("\"}");
            }
            text.Append("],\"SchemaVersion\":1,\"TileBanks\":[");
            for (int i = 0; i < tileBanks.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(tileBanks[i].ToString(CultureInfo.InvariantCulture));
            }
            text.Append("],\"Kind\":\"native-tile-palette-map\"}");
            return text.ToString();
        }

        /// <summary>PowerShell's JSON text escaping: quotes, backslashes, and the HTML-sensitive characters.</summary>
        static string JsonText(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            StringBuilder text = new StringBuilder(value.Length + 8);
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\b': text.Append("\\b"); break;
                    case '\f': text.Append("\\f"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    case '<': text.Append("\\u003c"); break;
                    case '>': text.Append("\\u003e"); break;
                    case '&': text.Append("\\u0026"); break;
                    case '\'': text.Append("\\u0027"); break;
                    default:
                        // Other characters travel as they are; the file is UTF-8, as PowerShell writes it.
                        if (character < 32) text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(character);
                        break;
                }
            }
            return text.ToString();
        }

        static string RelativeCandidatePath(string data, string output, string declaredRoot, string value)
        {
            if (String.IsNullOrEmpty(value)) return value ?? "";
            if (!String.IsNullOrEmpty(declaredRoot) && value.StartsWith(output + "\\", StringComparison.OrdinalIgnoreCase))
                value = Path.Combine(Path.GetFullPath(declaredRoot), value.Substring(output.Length + 1));
            return PreparationPaths.Relative(data, value);
        }

        static List<string> CandidateLines(List<Candidate> rows, string data, string output, string declaredRoot)
        {
            List<string> lines = new List<string>();
            foreach (Candidate row in rows)
                lines.Add(RowLine(new string[] {
                    RelativeCandidatePath(data, output, declaredRoot, row.ImagePath), row.Source,
                    PreparationPaths.Relative(data, row.SourcePath), row.SourceTexture, row.Palette, row.Evidence, row.Kind,
                    row.Category, row.Language, row.OriginalId, row.Layout, row.PaletteSource,
                    PreparationPaths.Relative(data, row.PalettePath), row.Bindings,
                    PreparationPaths.Relative(data, row.DecodedSourcePath), row.WrapperChain }));
            return lines;
        }

        static List<string> ReviewLines(List<ReviewRow> rows, string data)
        {
            List<string> lines = new List<string>();
            foreach (ReviewRow row in rows)
                lines.Add(RowLine(new string[] { row.Source, PreparationPaths.Relative(data, row.SourcePath), row.OriginalId, row.Reason }));
            return lines;
        }

        static void WriteCsv(string path, string[] columns, List<string> lines)
        {
            StringBuilder text = new StringBuilder();
            text.Append(RowLine(columns));
            if (lines != null) foreach (string line in lines) text.Append(line);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        static string RowLine(string[] values)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append('"').Append((values[i] ?? "").Replace("\"", "\"\"")).Append('"');
            }
            return text.Append("\r\n").ToString();
        }

        // PowerShell's ConvertTo-Json layout for this ordered dictionary, including an empty array.
        static void WriteSummary(string path, int candidates, int review, int nitroContexts, int images)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n");
            text.Append("    \"CandidateOccurrences\":  ").Append(Text(candidates)).Append(",\r\n");
            text.Append("    \"ReviewItems\":  ").Append(Text(review)).Append(",\r\n");
            text.Append("    \"NitroContexts\":  ").Append(Text(nitroContexts)).Append(",\r\n");
            text.Append("    \"Sample\":  false,\r\n");
            text.Append("    \"Images\":  ").Append(Text(images)).Append(",\r\n");
            text.Append("    \"CompleteGameCoverageClaimed\":  false,\r\n");
            text.Append("    \"SourceArchives\":  [\r\n\r\n                       ]\r\n");
            text.Append("}\r\n");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        static DqixGraphics.Screen ReadScreen(string kind, byte[] bytes)
        {
            return kind == "NSCR"
                ? Call("ReadNscr", 1, delegate { return DqixGraphics.ReadNscr(bytes); })
                : Call("ReadScreen", 1, delegate { return DqixGraphics.ReadScreen(bytes); });
        }

        /// <summary>
        /// A method call from PowerShell reports its failure as "Exception calling ...", and those
        /// messages reach review.csv, so the same text is produced here.
        /// </summary>
        static T Call<T>(string method, int arguments, Func<T> body)
        {
            try { return body(); }
            catch (Exception failure)
            {
                throw new InvalidDataException("Exception calling \"" + method + "\" with \"" + Text(arguments) + "\" argument(s): \"" + failure.Message + "\"");
            }
        }

        static string Bool(bool value) { return value ? "True" : "False"; }

        internal static string Text(int value) { return value.ToString(CultureInfo.InvariantCulture); }

        /// <summary>
        /// The text PowerShell puts in Exception.Message for a failed .NET method call. It reaches
        /// review.csv, so a failure must read the same as the script's.
        /// </summary>
        internal static string PowerShellCall(string method, int arguments, Exception failure)
        {
            return "Exception calling \"" + method + "\" with \"" + Text(arguments) + "\" argument(s): \"" + failure.Message + "\"";
        }

        static Dictionary<string, int> Index(string[] header)
        {
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) if (!index.ContainsKey(header[i])) index[header[i]] = i;
            return index;
        }

        static string Cell(string[] row, Dictionary<string, int> index, string column)
        {
            int position;
            if (index == null || !index.TryGetValue(column, out position) || position >= row.Length) return "";
            return row[position];
        }

        /// <summary>Reads the CSV the 2D stage wrote: quoted fields, doubled quotes, CRLF line ends.</summary>
        public static List<string[]> ReadCsv(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            List<string[]> rows = new List<string[]>();
            List<string> fields = new List<string>();
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            int length = text.Length;
            for (int i = 0; i < length; i++)
            {
                char character = text[i];
                if (quoted)
                {
                    if (character == '"')
                    {
                        if (i + 1 < length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else quoted = false;
                    }
                    else field.Append(character);
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                if (character == ',') { fields.Add(field.ToString()); field.Length = 0; continue; }
                if (character == '\r' || character == '\n')
                {
                    if (character == '\r' && i + 1 < length && text[i + 1] == '\n') i++;
                    fields.Add(field.ToString());
                    field.Length = 0;
                    if (!(fields.Count == 1 && fields[0].Length == 0)) rows.Add(fields.ToArray());
                    fields.Clear();
                    continue;
                }
                field.Append(character);
            }
            if (field.Length > 0 || fields.Count > 0)
            {
                fields.Add(field.ToString());
                if (!(fields.Count == 1 && fields[0].Length == 0)) rows.Add(fields.ToArray());
            }
            return rows;
        }
    }
}
