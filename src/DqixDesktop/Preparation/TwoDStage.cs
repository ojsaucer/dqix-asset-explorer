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

            List<RowInput> inputs = new List<RowInput>();
            Dictionary<string, List<RowInput>> groupMap = new Dictionary<string, List<RowInput>>(StringComparer.Ordinal);
            List<List<RowInput>> groupedRows = new List<List<RowInput>>();
            List<string> groupKeys = new List<string>();
            for (int row = 1; row < rows.Count; row++)
            {
                token.ThrowIfCancellationRequested();
                RowInput input = new RowInput();
                input.Index = row - 1;
                input.Path = Cell(rows[row], index, "Path");
                input.Source = Cell(rows[row], index, "Source");
                input.OriginalId = Cell(rows[row], index, "Id");
                input.Upstream = Cell(rows[row], index, "Status");
                input.Declared = signatureIndex >= 0 ? Cell(rows[row], index, "Signature") : "";
                try
                {
                    input.ResolvedPath = PreparationPaths.Resolve(context.Data, input.Path);
                    string directory = Path.GetDirectoryName(input.ResolvedPath) ?? "";
                    // Group names are recorded in files.csv, so they use the workspace-relative folder.
                    input.GroupKey = "dir:" + PreparationPaths.Relative(context.Data, directory).ToLowerInvariant();
                    input.GroupDirectory = directory;
                }
                catch (Exception exception)
                {
                    input.ResolveError = exception.Message;
                    string rawDirectory = "";
                    try { rawDirectory = Path.GetDirectoryName(input.Path) ?? ""; } catch { rawDirectory = ""; }
                    input.GroupKey = "raw:" + rawDirectory.ToLowerInvariant();
                    input.GroupDirectory = rawDirectory;
                }
                List<RowInput> members;
                if (!groupMap.TryGetValue(input.GroupKey, out members))
                {
                    members = new List<RowInput>();
                    groupMap[input.GroupKey] = members;
                    groupedRows.Add(members);
                    groupKeys.Add(input.GroupKey);
                }
                input.GroupIndex = members.Count;
                members.Add(input);
                inputs.Add(input);
            }

            using (DqixStageResourceSession session = DqixStageResourceSession.Open("2d", context.Data))
            {
                List<GroupResult> groupResults = new List<GroupResult>();
                List<DqixResourceDescriptor> descriptors = new List<DqixResourceDescriptor>();
                for (int g = 0; g < groupedRows.Count; g++)
                {
                    GroupResult gr = new GroupResult();
                    gr.Key = groupKeys[g];
                    gr.Rows = groupedRows[g];
                    string relativeDirectory = "";
                    if (!String.IsNullOrEmpty(gr.Rows[0].GroupDirectory)) relativeDirectory = session.RelativePath(gr.Rows[0].GroupDirectory);
                    if (String.IsNullOrEmpty(relativeDirectory)) relativeDirectory = ".";
                    string chain = gr.Rows[0].ResolveError != null ? "2d-raw-group" : "2d-dir-group";
                    StringBuilder fingerprint = new StringBuilder();
                    fingerprint.Append("dqix-2d-group-1\n").Append(maxPacDepth.ToString(CultureInfo.InvariantCulture)).Append("\n")
                        .Append(maxInputMiB.ToString(CultureInfo.InvariantCulture)).Append("\n");
                    foreach (RowInput input in gr.Rows)
                    {
                        fingerprint.Append(Base64(input.Path)).Append('\t').Append(Base64(input.Source)).Append('\t')
                            .Append(Base64(input.OriginalId)).Append('\t').Append(Base64(input.Upstream)).Append('\t')
                            .Append(Base64(input.Declared)).Append('\t');
                        if (input.ResolveError != null)
                            fingerprint.Append("resolve-error:").Append(Base64(input.ResolveError));
                        else
                        {
                            string relativeInput = PreparationPaths.Relative(context.Data, input.ResolvedPath);
                            try
                            {
                                if (File.Exists(input.ResolvedPath))
                                    fingerprint.Append("file:").Append(relativeInput).Append(':').Append(new FileInfo(input.ResolvedPath).Length.ToString(CultureInfo.InvariantCulture))
                                        .Append(':').Append(DqixStageResourceSession.HashFile(input.ResolvedPath));
                                else
                                    fingerprint.Append("missing:").Append(relativeInput);
                            }
                            catch (Exception hashError)
                            {
                                fingerprint.Append("hash-error:").Append(Base64(hashError.Message)).Append(':').Append(relativeInput);
                            }
                        }
                        fingerprint.Append('\n');
                    }
                    string contentHash = DqixStageResourceSession.CanonicalHash(fingerprint.ToString());
                    gr.Descriptor = session.Describe("texture", relativeDirectory, chain, contentHash, fingerprint.Length);
                    descriptors.Add(gr.Descriptor);
                    groupResults.Add(gr);
                }

                session.Plan(descriptors.ToArray());
                int processedResources = 0;
                foreach (GroupResult gr in groupResults)
                {
                    token.ThrowIfCancellationRequested();
                    DqixResourceRecord oldRecord;
                    if (session.TryReuse(gr.Descriptor.Identity, out oldRecord))
                    {
                        byte[] metaBytes = session.ReadReusedArtifact(oldRecord, "meta.txt");
                        gr.Meta = GroupMeta.Parse(Encoding.UTF8.GetString(metaBytes));
                        gr.OldRecord = oldRecord;
                        gr.Reused = true;
                    }
                    else
                    {
                        gr.Meta = ProcessGroup(context.Data, context.BasePath, gr.Rows, maxPacDepth, maxInputMiB, log, token);
                        byte[] metaBytes = new UTF8Encoding(false).GetBytes(gr.Meta.Serialize());
                        gr.Artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                        gr.Artifacts["meta.txt"] = metaBytes;
                        DqixResourceOutput resourceOutput = new DqixResourceOutput();
                        resourceOutput.Status = "ok";
                        foreach (string key in gr.Meta.Artifacts)
                            gr.Artifacts[key] = File.ReadAllBytes(Path.Combine(gr.Meta.TempFolder, key.Replace('/', Path.DirectorySeparatorChar)));
                        if (!String.IsNullOrEmpty(gr.Meta.TempFolder) && Directory.Exists(gr.Meta.TempFolder))
                            Directory.Delete(gr.Meta.TempFolder, true);
                        session.RecordOutput(gr.Descriptor, resourceOutput, gr.Artifacts);
                        processedResources++;
                    }
                }

                Summary summary = AssembleOutput(context, inputs, groupResults, session, rows.Count - 1, output, declaredOutput, token);
                session.Commit(token);
                if (session.Result != null)
                    log("2d resource store: " + session.Result.Processed.Count.ToString(CultureInfo.InvariantCulture) + " processed, " + session.Result.Reused.Count.ToString(CultureInfo.InvariantCulture) + " reused");
                log("DQIX 2D: finished " + context.Files.Count.ToString(CultureInfo.InvariantCulture) + " files, " +
                    summary.PngCount.ToString(CultureInfo.InvariantCulture) + " PNGs, " +
                    summary.Failed.ToString(CultureInfo.InvariantCulture) + " failed, " +
                    summary.Unresolved.ToString(CultureInfo.InvariantCulture) + " unresolved (including " +
                    summary.SkippedUpstream.ToString(CultureInfo.InvariantCulture) + " upstream and " +
                    summary.SkippedMetadata.ToString(CultureInfo.InvariantCulture) + " metadata skips); Complete=false");
                return summary;
            }
        }

        sealed class RowInput
        {
            public int Index, GroupIndex;
            public string Path, Source, OriginalId, Upstream, Declared;
            public string ResolvedPath, ResolveError, GroupKey, GroupDirectory;
        }

        sealed class GroupResult
        {
            public string Key;
            public List<RowInput> Rows;
            public DqixResourceDescriptor Descriptor;
            public GroupMeta Meta;
            public DqixResourceRecord OldRecord;
            public Dictionary<string, byte[]> Artifacts;
            public bool Reused;
            public Dictionary<string, Node> NodeByLocal = new Dictionary<string, Node>(StringComparer.Ordinal);
        }

        sealed class Node
        {
            public int Order;
            public string GlobalId;
            public GroupResult Group;
            public RecMeta Meta;
            public Node ParentNode;
            public Record Record;
        }

        sealed class RecMeta
        {
            public string LocalId = "", ParentLocal = "", Mode = "D", OriginalId = "", Source = "", Path = "",
                Upstream = "", Member = "", Group = "", Signature = "", Family = "", Kind = "", Status = "", Detail = "";
            public int Depth;
        }

        sealed class ImgMeta
        {
            public string Owner = "", Kind = "", Frame = "", PaletteBank = "", Width = "", Height = "",
                PaletteId = "", PaletteSource = "", TilesId = "", TilesSource = "", Pairing = "", ArtifactKey = "";
        }

        sealed class IssueMeta
        {
            public string Owner = "", Kind = "", Status = "", Detail = "";
        }

        sealed class RenderMeta
        {
            public string FirstLocalId = "";
            public List<ImgMeta> Images = new List<ImgMeta>();
            public List<IssueMeta> Issues = new List<IssueMeta>();
        }

        sealed class GroupMeta
        {
            public string TempFolder = "";
            public List<RecMeta> Records = new List<RecMeta>();
            public List<IssueMeta> InventoryIssues = new List<IssueMeta>();
            public List<IssueMeta> ProcessIssues = new List<IssueMeta>();
            public List<ImgMeta> ProcessImages = new List<ImgMeta>();
            public List<RenderMeta> Renders = new List<RenderMeta>();
            public List<string> Artifacts = new List<string>();

            static string E(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }
            static string D(string value) { return Encoding.UTF8.GetString(Convert.FromBase64String(value ?? "")); }

            public string Serialize()
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("V\t1\n");
                List<string> sortedArtifacts = new List<string>(Artifacts);
                sortedArtifacts.Sort(StringComparer.Ordinal);
                foreach (string key in sortedArtifacts) sb.Append("A\t").Append(E(key)).Append('\n');
                foreach (RecMeta r in Records)
                {
                    sb.Append("REC\t").Append(r.LocalId).Append('\t').Append(r.ParentLocal).Append('\t').Append(r.Mode).Append('\t')
                        .Append(E(r.OriginalId)).Append('\t').Append(E(r.Source)).Append('\t').Append(E(r.Path)).Append('\t')
                        .Append(E(r.Upstream)).Append('\t').Append(E(r.Member)).Append('\t').Append(E(r.Group)).Append('\t')
                        .Append(r.Depth.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(E(r.Signature)).Append('\t')
                        .Append(E(r.Family)).Append('\t').Append(E(r.Kind)).Append('\t').Append(E(r.Status)).Append('\t')
                        .Append(E(r.Detail)).Append('\n');
                }
                foreach (IssueMeta issue in InventoryIssues) AppendIssue(sb, "II", issue);
                foreach (IssueMeta issue in ProcessIssues) AppendIssue(sb, "PI", issue);
                foreach (ImgMeta image in ProcessImages) AppendImage(sb, "PIMG", image);
                foreach (RenderMeta render in Renders)
                {
                    sb.Append("RG\t").Append(render.FirstLocalId).Append('\n');
                    foreach (ImgMeta image in render.Images) AppendImage(sb, "RIMG", image);
                    foreach (IssueMeta issue in render.Issues) AppendIssue(sb, "RI", issue);
                }
                return sb.ToString();
            }

            static void AppendIssue(StringBuilder sb, string tag, IssueMeta issue)
            {
                sb.Append(tag).Append('\t').Append(issue.Owner).Append('\t').Append(E(issue.Kind)).Append('\t')
                    .Append(E(issue.Status)).Append('\t').Append(E(issue.Detail)).Append('\n');
            }

            static void AppendImage(StringBuilder sb, string tag, ImgMeta image)
            {
                sb.Append(tag).Append('\t').Append(image.Owner).Append('\t').Append(E(image.Kind)).Append('\t')
                    .Append(E(image.Frame)).Append('\t').Append(E(image.PaletteBank)).Append('\t').Append(image.Width).Append('\t')
                    .Append(image.Height).Append('\t').Append(E(image.PaletteId)).Append('\t').Append(E(image.PaletteSource)).Append('\t')
                    .Append(E(image.TilesId)).Append('\t').Append(E(image.TilesSource)).Append('\t').Append(E(image.Pairing)).Append('\t')
                    .Append(E(image.ArtifactKey)).Append('\n');
            }

            public static GroupMeta Parse(string text)
            {
                GroupMeta meta = new GroupMeta();
                RenderMeta current = null;
                foreach (string line in (text ?? "").Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] p = line.Split('\t');
                    if (p.Length == 0) continue;
                    if (p[0] == "A") meta.Artifacts.Add(D(p[1]));
                    else if (p[0] == "REC")
                    {
                        RecMeta r = new RecMeta();
                        r.LocalId = p[1]; r.ParentLocal = p[2]; r.Mode = p[3]; r.OriginalId = D(p[4]); r.Source = D(p[5]);
                        r.Path = D(p[6]); r.Upstream = D(p[7]); r.Member = D(p[8]); r.Group = D(p[9]);
                        r.Depth = Int32.Parse(p[10], CultureInfo.InvariantCulture); r.Signature = D(p[11]); r.Family = D(p[12]);
                        r.Kind = D(p[13]); r.Status = D(p[14]); r.Detail = D(p[15]);
                        meta.Records.Add(r);
                    }
                    else if (p[0] == "II" || p[0] == "PI" || p[0] == "RI")
                    {
                        IssueMeta issue = new IssueMeta();
                        issue.Owner = p[1]; issue.Kind = D(p[2]); issue.Status = D(p[3]); issue.Detail = D(p[4]);
                        if (p[0] == "II") meta.InventoryIssues.Add(issue);
                        else if (p[0] == "PI") meta.ProcessIssues.Add(issue);
                        else if (current != null) current.Issues.Add(issue);
                    }
                    else if (p[0] == "PIMG" || p[0] == "RIMG")
                    {
                        ImgMeta image = new ImgMeta();
                        image.Owner = p[1]; image.Kind = D(p[2]); image.Frame = D(p[3]); image.PaletteBank = D(p[4]);
                        image.Width = p[5]; image.Height = p[6]; image.PaletteId = D(p[7]); image.PaletteSource = D(p[8]);
                        image.TilesId = D(p[9]); image.TilesSource = D(p[10]); image.Pairing = D(p[11]); image.ArtifactKey = D(p[12]);
                        if (p[0] == "PIMG") meta.ProcessImages.Add(image);
                        else if (current != null) current.Images.Add(image);
                    }
                    else if (p[0] == "RG")
                    {
                        current = new RenderMeta();
                        current.FirstLocalId = p[1];
                        meta.Renders.Add(current);
                    }
                }
                return meta;
            }
        }

        static string Base64(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }

        static ImgMeta CaptureImage(Dictionary<string, object> row, string tempFolder)
        {
            ImgMeta image = new ImgMeta();
            image.Owner = Convert.ToString(row["Id"], CultureInfo.InvariantCulture);
            image.Kind = Convert.ToString(row["Kind"], CultureInfo.InvariantCulture);
            image.Frame = Convert.ToString(row["Frame"], CultureInfo.InvariantCulture);
            image.PaletteBank = Convert.ToString(row["PaletteBank"], CultureInfo.InvariantCulture);
            image.Width = Convert.ToString(row["Width"], CultureInfo.InvariantCulture);
            image.Height = Convert.ToString(row["Height"], CultureInfo.InvariantCulture);
            image.PaletteId = Convert.ToString(row["PaletteId"], CultureInfo.InvariantCulture);
            image.PaletteSource = Convert.ToString(row["PaletteSource"], CultureInfo.InvariantCulture);
            image.TilesId = Convert.ToString(row["TilesId"], CultureInfo.InvariantCulture);
            image.TilesSource = Convert.ToString(row["TilesSource"], CultureInfo.InvariantCulture);
            image.Pairing = Convert.ToString(row["Pairing"], CultureInfo.InvariantCulture);
            string path = Convert.ToString(row["Path"], CultureInfo.InvariantCulture);
            if (!String.IsNullOrEmpty(path) && path.StartsWith(tempFolder + "\\", StringComparison.OrdinalIgnoreCase))
                path = path.Substring(tempFolder.Length + 1);
            image.ArtifactKey = path.Replace('\\', '/');
            return image;
        }

        static IssueMeta CaptureIssue(IssueRow issue)
        {
            IssueMeta meta = new IssueMeta();
            meta.Owner = issue.Id; meta.Kind = issue.Kind; meta.Status = issue.Status; meta.Detail = issue.Detail;
            return meta;
        }

        static GroupMeta ProcessGroup(string dataRoot, string manifestFolder, List<RowInput> rows, int maxPacDepth, int maxInputMiB, Action<string> log, CancellationToken token)
        {
            string temp = Path.Combine(Path.GetTempPath(), "dqix-2d-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Context c = new Context();
                c.Output = temp;
                c.BasePath = manifestFolder;
                c.Data = dataRoot;
                c.DeclaredOutput = temp;
                c.MaxPacDepth = maxPacDepth;
                c.MaxInputBytes = (long)maxInputMiB * 1024L * 1024L;
                List<bool> resolved = new List<bool>();
                foreach (RowInput input in rows)
                {
                    token.ThrowIfCancellationRequested();
                    if (input.ResolveError == null)
                    {
                        string path = PreparationPaths.Resolve(c.Data, input.Path);
                        string group = "dir:" + PreparationPaths.Relative(dataRoot, Path.GetDirectoryName(path) ?? "").ToLowerInvariant();
                        Record record = NewRecord(c, path, input.Source, input.OriginalId, input.Upstream, "", group, Path.GetFileName(path), 0, input.Declared);
                        c.Queue.Enqueue(record);
                        resolved.Add(true);
                    }
                    else
                    {
                        Record record = NewRecord(c, input.Path, input.Source, input.OriginalId, input.Upstream, "", "", "", 0, "");
                        Issue(c, record, "failed", input.ResolveError);
                        resolved.Add(false);
                    }
                }
                GroupMeta meta = new GroupMeta();
                meta.TempFolder = temp;
                int inventoryIssueCount = c.Issues.Count;
                for (int i = 0; i < inventoryIssueCount; i++) meta.InventoryIssues.Add(CaptureIssue(c.Issues[i]));

                while (c.Queue.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    Record record = c.Queue.Dequeue();
                    Prepared2D prepared = Prepare2D(c, record);
                    try { Process(c, record, prepared, log); }
                    catch (Exception exception) { Issue(c, record, "failed", exception.Message); }
                }
                int processIssueStart = inventoryIssueCount;
                for (int i = processIssueStart; i < c.Issues.Count; i++) meta.ProcessIssues.Add(CaptureIssue(c.Issues[i]));
                for (int i = 0; i < c.Images.Count; i++) meta.ProcessImages.Add(CaptureImage(c.Images[i], temp));

                List<List<Record>> groups = GroupDecoded(c);
                foreach (List<Record> group in groups)
                {
                    token.ThrowIfCancellationRequested();
                    int imageStart = c.Images.Count;
                    int issueStart = c.Issues.Count;
                    RenderGroup(c, group);
                    RenderMeta render = new RenderMeta();
                    render.FirstLocalId = group[0].Id;
                    for (int i = imageStart; i < c.Images.Count; i++) render.Images.Add(CaptureImage(c.Images[i], temp));
                    for (int i = issueStart; i < c.Issues.Count; i++) render.Issues.Add(CaptureIssue(c.Issues[i]));
                    meta.Renders.Add(render);
                }

                for (int i = 0; i < c.Files.Count; i++)
                {
                    Record record = c.Files[i];
                    RecMeta r = new RecMeta();
                    r.LocalId = record.Id;
                    r.ParentLocal = record.Parent ?? "";
                    if (i < rows.Count)
                    {
                        if (resolved[i])
                        {
                            r.Mode = "D";
                            r.Path = PreparationPaths.Relative(dataRoot, record.Path);
                        }
                        else
                        {
                            r.Mode = "R";
                            r.Path = record.Path ?? "";
                        }
                    }
                    else
                    {
                        r.Mode = "G";
                        string path = record.Path ?? "";
                        if (path.StartsWith(temp + "\\", StringComparison.OrdinalIgnoreCase)) path = path.Substring(temp.Length + 1);
                        r.Path = path;
                    }
                    r.OriginalId = record.OriginalId ?? ""; r.Source = record.Source ?? ""; r.Upstream = record.UpstreamStatus ?? "";
                    r.Member = record.Member ?? ""; r.Group = record.Group ?? ""; r.Depth = record.Depth; r.Signature = record.Signature ?? "";
                    r.Family = record.Family ?? ""; r.Kind = record.Kind ?? ""; r.Status = record.Status ?? ""; r.Detail = record.Detail ?? "";
                    meta.Records.Add(r);
                }
                List<string> files = new List<string>(Directory.GetFiles(temp, "*", SearchOption.AllDirectories));
                List<string> keys = new List<string>();
                foreach (string file in files) keys.Add(file.Substring(temp.Length + 1).Replace('\\', '/'));
                keys.Sort(StringComparer.Ordinal);
                meta.Artifacts.AddRange(keys);
                return meta;
            }
            catch
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
                throw;
            }
        }

        static byte[] GroupArtifact(GroupResult gr, DqixStageResourceSession session, string key)
        {
            if (gr.Reused) return session.ReadReusedArtifact(gr.OldRecord, key);
            byte[] bytes;
            if (!gr.Artifacts.TryGetValue(key, out bytes)) throw new InvalidDataException("Group artifact missing: " + key);
            return bytes;
        }

        static string MapLocalId(GroupResult gr, string localId)
        {
            if (String.IsNullOrEmpty(localId)) return "";
            Node node;
            if (gr.NodeByLocal.TryGetValue(localId, out node)) return node.GlobalId;
            return localId;
        }

        static string MapArtifactKey(GroupResult gr, string key)
        {
            string[] parts = (key ?? "").Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                Node node;
                if (gr.NodeByLocal.TryGetValue(parts[i], out node)) parts[i] = node.GlobalId;
            }
            return String.Join("/", parts);
        }

        static Record BuildRecord(Context context, Node node)
        {
            RecMeta m = node.Meta;
            Record record = new Record();
            record.Id = node.GlobalId;
            record.OriginalId = m.OriginalId;
            record.Parent = node.ParentNode == null ? "" : node.ParentNode.GlobalId;
            record.Source = m.Source;
            if (m.Mode == "D") record.Path = PreparationPaths.Resolve(context.Data, m.Path);
            else if (m.Mode == "R") record.Path = m.Path;
            else
            {
                string rel = m.Path;
                if (node.ParentNode != null)
                {
                    string token = "\\" + m.ParentLocal + "\\";
                    int at = rel.IndexOf(token, StringComparison.Ordinal);
                    if (at >= 0) rel = rel.Substring(0, at) + "\\" + node.ParentNode.GlobalId + "\\" + rel.Substring(at + token.Length);
                }
                record.Path = Path.Combine(context.Output, rel.Replace('/', '\\'));
            }
            record.UpstreamStatus = m.Upstream;
            record.Member = m.Member;
            string group = m.Group;
            if (node.ParentNode != null && !String.IsNullOrEmpty(m.ParentLocal))
            {
                string token = "pac:" + m.ParentLocal + ":";
                if (group.StartsWith(token, StringComparison.Ordinal)) group = "pac:" + node.ParentNode.GlobalId + ":" + group.Substring(token.Length);
            }
            record.Group = group;
            record.Depth = m.Depth;
            record.Kind = m.Kind;
            record.Status = m.Status;
            record.Detail = m.Detail;
            record.Signature = m.Signature;
            record.Family = m.Family;
            record.Data = null;
            return record;
        }

        static void AddImageRow(Context context, GroupResult gr, ImgMeta image)
        {
            Node owner;
            if (!gr.NodeByLocal.TryGetValue(image.Owner, out owner)) throw new InvalidDataException("Image owner record is missing: " + image.Owner);
            Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.Ordinal);
            row["Id"] = owner.GlobalId;
            row["OriginalId"] = owner.Record.OriginalId;
            row["Source"] = owner.Record.Source;
            row["InputPath"] = owner.Record.Path;
            row["Path"] = Path.Combine(context.Output, MapArtifactKey(gr, image.ArtifactKey).Replace('/', '\\'));
            row["Kind"] = image.Kind;
            row["Frame"] = image.Frame;
            row["PaletteBank"] = image.PaletteBank;
            row["Width"] = Int32.Parse(image.Width, CultureInfo.InvariantCulture);
            row["Height"] = Int32.Parse(image.Height, CultureInfo.InvariantCulture);
            row["PaletteId"] = MapLocalId(gr, image.PaletteId);
            row["PaletteSource"] = image.PaletteSource;
            row["TilesId"] = MapLocalId(gr, image.TilesId);
            row["TilesSource"] = image.TilesSource;
            row["Pairing"] = image.Pairing;
            context.Images.Add(row);
        }

        static void AddIssueRow(Context context, GroupResult gr, IssueMeta issue)
        {
            Node owner;
            if (!gr.NodeByLocal.TryGetValue(issue.Owner, out owner)) throw new InvalidDataException("Issue owner record is missing: " + issue.Owner);
            IssueRow row = new IssueRow();
            row.Id = owner.GlobalId;
            row.OriginalId = owner.Record.OriginalId;
            row.Parent = owner.Record.Parent;
            row.Source = owner.Record.Source;
            row.Path = owner.Record.Path;
            row.Kind = issue.Kind;
            row.Status = issue.Status;
            row.Detail = issue.Detail;
            context.Issues.Add(row);
        }

        static Summary AssembleOutput(Context context, List<RowInput> inputs, List<GroupResult> groupResults, DqixStageResourceSession session, int inputCount, string output, string declaredOutput, CancellationToken token)
        {
            Dictionary<string, GroupResult> byKey = new Dictionary<string, GroupResult>(StringComparer.Ordinal);
            foreach (GroupResult gr in groupResults) byKey[gr.Key] = gr;
            List<Node> nodes = new List<Node>();
            foreach (RowInput input in inputs)
            {
                GroupResult gr = byKey[input.GroupKey];
                RecMeta rm = gr.Meta.Records[input.GroupIndex];
                Node node = new Node();
                node.Group = gr; node.Meta = rm; node.Order = nodes.Count;
                node.GlobalId = "d" + (nodes.Count + 1).ToString("D7", CultureInfo.InvariantCulture);
                nodes.Add(node);
                gr.NodeByLocal[rm.LocalId] = node;
            }
            Dictionary<GroupResult, Dictionary<string, List<RecMeta>>> children = new Dictionary<GroupResult, Dictionary<string, List<RecMeta>>>();
            foreach (GroupResult gr in groupResults)
            {
                Dictionary<string, List<RecMeta>> map = new Dictionary<string, List<RecMeta>>(StringComparer.Ordinal);
                foreach (RecMeta rm in gr.Meta.Records)
                {
                    if (rm.Mode != "G" || String.IsNullOrEmpty(rm.ParentLocal)) continue;
                    List<RecMeta> list;
                    if (!map.TryGetValue(rm.ParentLocal, out list)) { list = new List<RecMeta>(); map[rm.ParentLocal] = list; }
                    list.Add(rm);
                }
                children[gr] = map;
            }
            int seed = nodes.Count;
            for (int i = 0; i < nodes.Count; i++)
            {
                Node parent = nodes[i];
                Dictionary<string, List<RecMeta>> map;
                if (!children.TryGetValue(parent.Group, out map)) continue;
                List<RecMeta> list;
                if (!map.TryGetValue(parent.Meta.LocalId, out list)) continue;
                foreach (RecMeta childMeta in list)
                {
                    Node child = new Node();
                    child.Group = parent.Group; child.Meta = childMeta; child.ParentNode = parent; child.Order = nodes.Count;
                    child.GlobalId = "d" + (nodes.Count + 1).ToString("D7", CultureInfo.InvariantCulture);
                    nodes.Add(child);
                    parent.Group.NodeByLocal[childMeta.LocalId] = child;
                }
            }
            foreach (Node node in nodes) node.Record = BuildRecord(context, node);
            foreach (Node node in nodes) context.Files.Add(node.Record);

            foreach (GroupResult gr in groupResults)
            {
                token.ThrowIfCancellationRequested();
                foreach (string key in gr.Meta.Artifacts)
                {
                    string mapped = MapArtifactKey(gr, key);
                    string destination = Path.Combine(context.Output, mapped.Replace('/', '\\'));
                    string directory = Path.GetDirectoryName(destination);
                    if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    File.WriteAllBytes(destination, GroupArtifact(gr, session, key));
                }
            }

            Dictionary<GroupResult, Dictionary<string, List<ImgMeta>>> processImages = new Dictionary<GroupResult, Dictionary<string, List<ImgMeta>>>();
            Dictionary<GroupResult, Dictionary<string, List<IssueMeta>>> processIssues = new Dictionary<GroupResult, Dictionary<string, List<IssueMeta>>>();
            Dictionary<GroupResult, Dictionary<string, List<IssueMeta>>> inventoryIssues = new Dictionary<GroupResult, Dictionary<string, List<IssueMeta>>>();
            foreach (GroupResult gr in groupResults)
            {
                Dictionary<string, List<ImgMeta>> pi = new Dictionary<string, List<ImgMeta>>(StringComparer.Ordinal);
                foreach (ImgMeta image in gr.Meta.ProcessImages)
                {
                    List<ImgMeta> list;
                    if (!pi.TryGetValue(image.Owner, out list)) { list = new List<ImgMeta>(); pi[image.Owner] = list; }
                    list.Add(image);
                }
                processImages[gr] = pi;
                Dictionary<string, List<IssueMeta>> ip = new Dictionary<string, List<IssueMeta>>(StringComparer.Ordinal);
                foreach (IssueMeta issue in gr.Meta.ProcessIssues)
                {
                    List<IssueMeta> list;
                    if (!ip.TryGetValue(issue.Owner, out list)) { list = new List<IssueMeta>(); ip[issue.Owner] = list; }
                    list.Add(issue);
                }
                processIssues[gr] = ip;
                Dictionary<string, List<IssueMeta>> ii = new Dictionary<string, List<IssueMeta>>(StringComparer.Ordinal);
                foreach (IssueMeta issue in gr.Meta.InventoryIssues)
                {
                    List<IssueMeta> list;
                    if (!ii.TryGetValue(issue.Owner, out list)) { list = new List<IssueMeta>(); ii[issue.Owner] = list; }
                    list.Add(issue);
                }
                inventoryIssues[gr] = ii;
            }
            foreach (Node node in nodes)
            {
                List<ImgMeta> imgs;
                if (processImages[node.Group].TryGetValue(node.Meta.LocalId, out imgs))
                    foreach (ImgMeta image in imgs) AddImageRow(context, node.Group, image);
            }
            List<RenderEntry> renders = new List<RenderEntry>();
            foreach (GroupResult gr in groupResults)
            {
                foreach (RenderMeta render in gr.Meta.Renders)
                {
                    Node first;
                    if (!gr.NodeByLocal.TryGetValue(render.FirstLocalId, out first)) throw new InvalidDataException("Render group first record is missing: " + render.FirstLocalId);
                    RenderEntry entry = new RenderEntry(); entry.Group = gr; entry.Render = render; entry.First = first;
                    renders.Add(entry);
                }
            }
            renders.Sort(delegate(RenderEntry a, RenderEntry b) { return a.First.Order.CompareTo(b.First.Order); });
            foreach (RenderEntry entry in renders)
                foreach (ImgMeta image in entry.Render.Images) AddImageRow(context, entry.Group, image);

            for (int i = 0; i < seed; i++)
            {
                Node node = nodes[i];
                List<IssueMeta> list;
                if (inventoryIssues[node.Group].TryGetValue(node.Meta.LocalId, out list))
                    foreach (IssueMeta issue in list) AddIssueRow(context, node.Group, issue);
            }
            foreach (Node node in nodes)
            {
                List<IssueMeta> list;
                if (processIssues[node.Group].TryGetValue(node.Meta.LocalId, out list))
                    foreach (IssueMeta issue in list) AddIssueRow(context, node.Group, issue);
            }
            foreach (RenderEntry entry in renders)
                foreach (IssueMeta issue in entry.Render.Issues) AddIssueRow(context, entry.Group, issue);

            WriteReport(context, "files.csv", context.Files, FileColumns);
            WriteReport(context, "images.csv", context.Images, ImageColumns);
            List<IssueRow> failed = new List<IssueRow>();
            List<IssueRow> unresolved = new List<IssueRow>();
            foreach (IssueRow issue in context.Issues) { if (issue.Status == "failed") failed.Add(issue); else unresolved.Add(issue); }
            WriteReport(context, "failed.csv", failed, IssueColumns);
            WriteReport(context, "unresolved.csv", unresolved, IssueColumns);
            if (!String.IsNullOrEmpty(declaredOutput) && !String.Equals(Path.GetFullPath(declaredOutput), output, StringComparison.OrdinalIgnoreCase))
                RewriteRecordedRoot(context.Output, output, Path.GetFullPath(declaredOutput), new string[] { "files.csv", "images.csv", "failed.csv", "unresolved.csv" });
            Summary summary = new Summary
            {
                InputCount = inputCount,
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
            return summary;
        }

        sealed class RenderEntry
        {
            public GroupResult Group;
            public RenderMeta Render;
            public Node First;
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
                        case "Path": values.Add(ReportPath(context, issue.Path)); break;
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
                    case "Path": values.Add(ReportPath(context, record.Path)); break;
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

        /// <summary>
        /// A path written to a report: the staged working folder is replaced by the folder the stage
        /// will occupy, so no random staging name is persisted, then made build-relative.
        /// </summary>
        static string ReportPath(Context context, string path)
        {
            string text = path ?? "";
            if (!String.IsNullOrEmpty(context.Output) && !String.IsNullOrEmpty(context.DeclaredOutput) &&
                (String.Equals(text, context.Output, StringComparison.OrdinalIgnoreCase) ||
                 text.StartsWith(context.Output + "\\", StringComparison.OrdinalIgnoreCase)))
                text = Path.Combine(context.DeclaredOutput, text.Substring(context.Output.Length).TrimStart('\\'));
            return PreparationPaths.Relative(context.Data, text);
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
