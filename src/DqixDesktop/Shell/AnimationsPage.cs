using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dqix.Working
{
    // A frame preview for one native clip. Skeletal clips pose on a sibling model with the existing
    // software pose renderer; every clip kind has a decoded-channel frame graph as a fallback or
    // preview. The caller is told which mode produced the bitmap.
    public sealed class DqixAnimationFramePreview
    {
        public Bitmap Image;
        public string Mode;
        public string Detail;
        public string Kind;
        public string ClipPath;
                public int Frame;
        public int Frames;
        public string Pairing;
        // Pair a skeletal clip with a sibling model only when the clip's tracks bind to the model's
        // nodes and pose its skinned mesh. File names are never used to choose a model.
        public static string FindVerifiedModel(string clipPath, out string reason)
        {
            reason = "no sibling .nsbmd model";
            string directory = Path.GetDirectoryName(clipPath);
            if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return null;
            string[] models = Directory.GetFiles(directory, "*.nsbmd", SearchOption.TopDirectoryOnly);
            if (models.Length == 0) return null;
            DqixNsbcaAnimation animation;
            try
            {
                List<DqixNsbcaAnimation> animations = DqixNsbca.Read(File.ReadAllBytes(clipPath), clipPath);
                if (animations.Count == 0) { reason = "clip holds no animation"; return null; }
                animation = animations[0];
            }
            catch (Exception error) { reason = "clip could not be read for pairing: " + error.Message; return null; }
            List<string> compatible = new List<string>();
            List<string> rejected = new List<string>();
            foreach (string modelPath in models)
            {
                try
                {
                    DqixNsbmdModel model = DqixNsbmd.ReadWithTextures(modelPath);
                    if (model.Nodes.Count == 0) { rejected.Add(Path.GetFileName(modelPath) + ": no bones"); continue; }
                    DqixModelPose pose = DqixModelPoseBuilder.Build(model, animation, 0);
                    if (pose.AppliedTracks <= 0) { rejected.Add(Path.GetFileName(modelPath) + ": no track binds to its nodes"); continue; }
                    if (pose.Shapes.Count == 0 || pose.PosedVertices == 0) { rejected.Add(Path.GetFileName(modelPath) + ": clip poses no mesh"); continue; }
                    compatible.Add(modelPath);
                }
                catch (Exception error) { rejected.Add(Path.GetFileName(modelPath) + ": " + error.Message); }
            }
            if (compatible.Count == 1)
            {
                reason = "verified: tracks bind to model nodes and pose its mesh";
                return compatible[0];
            }
            if (compatible.Count > 1)
            {
                reason = compatible.Count + " compatible .nsbmd models; ambiguous, no pairing chosen";
                return null;
            }
            reason = "no verified compatible .nsbmd model (" + String.Join("; ", rejected.ToArray()) + ")";
            return null;
        }
        public static string DescribePairing(string clipPath)
        {
            string kind = DqixAnimationClipActions.KindOf(clipPath);
            if (kind != "nsbca")
                return "Model pairing: not applicable (" + (kind ?? "unknown") + " is not a skeletal clip); preview shows the decoded channel graph, not model playback.";
            string reason;
            string model = FindVerifiedModel(clipPath, out reason);
            if (model != null) return "Model pairing: verified " + Path.GetFileName(model) + " (" + reason + ").";
            return "Model pairing: none - " + reason + ". Preview shows the decoded channel graph, not model playback.";
        }

        public static DqixAnimationFramePreview Render(string clipPath, int frame, int width, int height)
        {
            if (String.IsNullOrEmpty(clipPath) || !File.Exists(clipPath)) throw new FileNotFoundException("Clip source is missing.", clipPath);
            string kind = DqixAnimationClipActions.KindOf(clipPath);
            if (kind == null) throw new InvalidDataException("Not a native animation clip: " + clipPath);
            int w = Math.Max(64, Math.Min(512, width)), h = Math.Max(64, Math.Min(512, height));
            DqixAnimationFormats.Clip clip = DqixAnimationClipActions.Load(clipPath);
            int frames = Math.Max(1, clip.Frames);
            int f = Math.Max(0, Math.Min(frame, frames - 1));
            string fallback = null;
            string pairing = "not a skeletal clip";
            if (kind == "nsbca")
            {
                string reason;
                string model = FindVerifiedModel(clipPath, out reason);
                if (model == null) fallback = reason;
                else
                {
                    try
                    {
                        DqixAnimationMember member = new DqixAnimationMember();
                        member.Path = clipPath;
                        member.Name = Path.GetFileName(clipPath);
                        member.Kind = kind;
                        member.Source = clipPath;
                        member.Bytes = new FileInfo(clipPath).Length;
                        Bitmap posed = DqixModelPoseActions.RenderBitmap(member, model, f, w, h);
                        return new DqixAnimationFramePreview { Image = posed, Mode = "posed-model", Detail = "posed on " + Path.GetFileName(model),
                            Pairing = "verified " + Path.GetFileName(model) + " (" + reason + ")",
                            Kind = kind, ClipPath = clipPath, Frame = f, Frames = frames };
                    }
                    catch (Exception error) { fallback = "mesh pose unavailable: " + error.Message; }
                }
                pairing = fallback;
            }
            Bitmap graph = RenderChannelGraph(clip, kind, f, frames, w, h);
            int channels = clip.Channels.Count;
            return new DqixAnimationFramePreview { Image = graph, Mode = "channel-graph",
                Detail = (fallback == null ? "decoded channel values" : fallback + "; decoded channel values") + ", " + channels + " channel(s)",
                Pairing = pairing, Kind = kind, ClipPath = clipPath, Frame = f, Frames = frames };
        }

        static Bitmap RenderChannelGraph(DqixAnimationFormats.Clip clip, string kind, int frame, int frames, int width, int height)
        {
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (Font titleFont = new Font("Consolas", 8f, FontStyle.Bold))
            using (Font rowFont = new Font("Consolas", 7f))
            using (SolidBrush back = new SolidBrush(Color.FromArgb(24, 27, 34)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(225, 230, 238)))
            using (Pen framePen = new Pen(Color.FromArgb(220, 90, 80), 1f))
            {
                g.Clear(back.Color);
                g.DrawString(kind + " frame " + frame + " / " + (frames - 1), titleFont, text, 4f, 3f);
                int top = 20, left = 92, right = width - 6, bottom = height - 6;
                g.DrawLine(framePen, left, top, left, bottom);
                g.DrawLine(framePen, right, top, right, bottom);
                if (frames > 1 && frame >= 0)
                {
                    float x = left + (right - left) * frame / (float)(frames - 1);
                    g.DrawLine(framePen, x, top, x, bottom);
                }
                List<DqixAnimationFormats.Channel> usable = new List<DqixAnimationFormats.Channel>();
                foreach (DqixAnimationFormats.Channel channel in clip.Channels)
                    if (channel.Values.Count > 0) usable.Add(channel);
                if (usable.Count == 0)
                {
                    g.DrawString("no decoded channel values", rowFont, text, left + 4f, top + 6f);
                    return bitmap;
                }
                int maxRows = Math.Max(1, (bottom - top) / 12);
                int rows = Math.Min(maxRows, usable.Count);
                Color[] palette = new Color[] {
                    Color.FromArgb(120, 190, 255), Color.FromArgb(140, 220, 130), Color.FromArgb(255, 190, 90),
                    Color.FromArgb(240, 130, 150), Color.FromArgb(180, 150, 255), Color.FromArgb(90, 210, 210),
                    Color.FromArgb(230, 220, 120), Color.FromArgb(200, 160, 120)
                };
                for (int r = 0; r < rows; r++)
                {
                    DqixAnimationFormats.Channel channel = usable[r];
                    double minimum = Double.MaxValue, maximum = Double.MinValue;
                    foreach (double value in channel.Values) { if (value < minimum) minimum = value; if (value > maximum) maximum = value; }
                    if (maximum <= minimum) maximum = minimum + 1;
                    int y0 = top + 2 + r * 12, y1 = y0 + 9;
                    string label = (channel.Target ?? String.Empty) + "." + (channel.Name ?? String.Empty);
                    if (label.Length > 20) label = label.Substring(0, 20);
                    g.DrawString(label, rowFont, text, 2f, y0 - 1);
                    using (Pen pen = new Pen(palette[r % palette.Length], 1.5f))
                    {
                        if (channel.Values.Count == 1)
                        {
                            float y = y1 - (float)((channel.Values[0] - minimum) / (maximum - minimum)) * (y1 - y0);
                            g.DrawLine(pen, left, y, right, y);
                        }
                        else
                        {
                            PointF previous = new PointF(left, y1);
                            for (int i = 0; i < channel.Values.Count; i++)
                            {
                                float x = left + (right - left) * i / (float)(channel.Values.Count - 1);
                                float y = y1 - (float)((channel.Values[i] - minimum) / (maximum - minimum)) * (y1 - y0);
                                PointF point = new PointF(x, y);
                                if (i > 0) g.DrawLine(pen, previous, point);
                                previous = point;
                            }
                        }
                    }
                }
            }
            return bitmap;
        }
    }

    // Export one displayed animation frame as a real PNG or JPEG file. The file is written through
    // DqixExportRules (no overwrite, no protected destination), then reloaded: PNG pixels must equal
    // the preview exactly; JPEG must decode at the same size with a bounded mean error.
    public static class DqixAnimationFrameExport
    {
        public sealed class Result
        {
            public string Path;
            public string Format;
            public string SHA256;
            public long Bytes;
            public int Width;
            public int Height;
            public bool Verified;
            public double MeanAbsoluteError;
        }

        public static Result Export(string clipPath, int frame, int width, int height, string destinationPath, string format)
        {
            if (String.IsNullOrEmpty(clipPath) || !File.Exists(clipPath)) throw new FileNotFoundException("Clip source is missing.", clipPath);
            DqixAnimationFramePreview preview = DqixAnimationFramePreview.Render(clipPath, frame, width, height);
            try { return ExportBitmap(preview.Image, clipPath, preview.Frame, destinationPath, format); }
            finally { if (preview.Image != null) preview.Image.Dispose(); }
        }

        public static Result ExportBitmap(Bitmap image, string identity, int frame, string destinationPath, string format)
        {
            if (image == null) throw new InvalidOperationException("No animation frame is displayed.");
            string kind = String.IsNullOrEmpty(format) ? "png" : format.Trim().TrimStart('.').ToLowerInvariant();
            if (kind == "jpeg") kind = "jpg";
            if (kind != "png" && kind != "jpg") throw new ArgumentException("Animation frame format must be PNG or JPEG.");
            string full = DqixExportRules.RequireNewFile(destinationPath, "animation frame file name");
            string directory = Path.GetDirectoryName(full);
            if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
            int w = image.Width, h = image.Height;
            if (kind == "png")
            {
                using (Bitmap copy = new Bitmap(image))
                    copy.Save(full, ImageFormat.Png);
            }
            else
            {
                using (Bitmap flat = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(flat))
                    {
                        g.Clear(Color.FromArgb(24, 27, 34));
                        g.DrawImage(image, 0, 0, w, h);
                    }
                    ImageCodecInfo codec = null;
                    foreach (ImageCodecInfo candidate in ImageCodecInfo.GetImageEncoders())
                        if (candidate.FormatID == ImageFormat.Jpeg.Guid) { codec = candidate; break; }
                    EncoderParameters parameters = new EncoderParameters(1);
                    parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 100L);
                    if (codec != null) flat.Save(full, codec, parameters);
                    else flat.Save(full, ImageFormat.Jpeg);
                }
            }
            double meanError = 0;
            using (Bitmap reloaded = new Bitmap(full))
            {
                if (reloaded.Width != w || reloaded.Height != h)
                    throw new IOException("Animation frame reload dimension mismatch.");
                if (kind == "png")
                {
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                            if (reloaded.GetPixel(x, y).ToArgb() != image.GetPixel(x, y).ToArgb())
                                throw new IOException("Animation frame PNG reload pixel mismatch at " + x + "," + y + ".");
                }
                else
                {
                    double total = 0;
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            Color expected = image.GetPixel(x, y);
                            Color actual = reloaded.GetPixel(x, y);
                            total += Math.Abs(expected.R - actual.R) + Math.Abs(expected.G - actual.G) + Math.Abs(expected.B - actual.B);
                        }
                    meanError = total / (w * h * 3.0);
                    if (meanError > 4.0) throw new IOException("Animation frame JPEG reload differs from the preview (mean error " + meanError.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ").");
                }
            }
            string hash;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (FileStream stream = File.OpenRead(full))
            {
                byte[] digest = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest) text.Append(value.ToString("x2"));
                hash = text.ToString();
            }
            Result result = new Result();
            result.Path = full;
            result.Format = kind;
            result.SHA256 = hash;
            result.Bytes = new FileInfo(full).Length;
            result.Width = w;
            result.Height = h;
            result.Verified = true;
            result.MeanAbsoluteError = meanError;
            return result;
        }
    }

    /// <summary>
    /// Animations page: every native animation clip in the prepared workspace, its decoded summary,
    /// a rendered frame preview (posed model when a sibling model exists, otherwise the decoded
    /// channel graph), and a clip JSON export. The reading and the export go through the same
    /// DqixAnimationClipActions the Models tab and All Files use, so one reader serves every page.
    /// A file that is not a clip is named as a failure, never skipped silently.
    /// </summary>
    public sealed class AnimationsPage : UserControl
    {
        // A prepared workspace holds 16,551 extracted clip files. The list is capped so a runaway
        // tree cannot fill it; the cap is shown, never hidden.
        public const int MaxClips = 20000;
        static readonly string[] Extensions = { ".nsbca", ".nsbta", ".nsbtp", ".nsbma" };

        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Name = "AnimationList" };
        readonly TextBox details = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White
        };
        readonly PictureBox framePreview = new PictureBox
        {
            Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(24, 27, 34),
            BorderStyle = BorderStyle.FixedSingle, Name = "AnimationFramePreview"
        };
        readonly NumericUpDown frameNumber = new NumericUpDown { Minimum = 0, Maximum = 0, Width = 64, Name = "AnimationFrameNumber", Enabled = false };
        readonly Label previewStatus = new Label
        {
            AutoSize = false, AutoEllipsis = true, Height = 20, Width = 240,
            Name = "AnimationPreviewStatus", Margin = new Padding(8, 4, 2, 2), Text = "Select a clip to preview its frame."
        };
        readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft };
        readonly Button export = new Button { Text = "Export clip JSON...", AutoSize = true, Enabled = false, Name = "ExportAnimationClip" };
        readonly Button reload = new Button { Text = "Rescan", AutoSize = true, Name = "RescanAnimations" };
        readonly ComboBox filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Name = "AnimationKindFilter" };
        readonly Button playPause = new Button { Text = "Play", AutoSize = true, Enabled = false, Name = "PlayAnimation" };
        readonly Button stepBack = new Button { Text = "Step -", AutoSize = true, Enabled = false, Name = "StepAnimationBack" };
        readonly Button stepForward = new Button { Text = "Step +", AutoSize = true, Enabled = false, Name = "StepAnimationForward" };
        readonly CheckBox loop = new CheckBox { Text = "Loop", AutoSize = true, Checked = true, Name = "LoopAnimation", Margin = new Padding(6, 7, 4, 2) };
        readonly TrackBar timeline = new TrackBar { Minimum = 0, Maximum = 0, TickStyle = TickStyle.None, Width = 180, Height = 24, AutoSize = false, Enabled = false, Name = "AnimationTimeline" };
        readonly System.Windows.Forms.Timer playbackTimer = new System.Windows.Forms.Timer { Interval = 50 };
        // Rows are added to the list in small timer batches and the preview is read/render on a worker:
        // a scan can hold thousands of clips, and a single add loop or a synchronous clip read froze
        // the window for several seconds when the scan finished (QA Q4-3P-03).
        readonly System.Windows.Forms.Timer fillTimer = new System.Windows.Forms.Timer { Interval = 1 };
        readonly List<ClipRow> fillQueue = new List<ClipRow>();
        int fillIndex;
        Action fillDone;
        bool fillingList, listComplete;
        int previewGeneration;
        const int FillBatchSize = 80;
        bool playing;
        readonly List<ClipRow> rows = new List<ClipRow>();
        CancellationTokenSource loadCancellation;
        int loadGeneration;
        string workspace;
        bool loaded;
        bool scanComplete;
        bool updatingFrame;
        string pendingClipName, pendingClipHash, pendingClipDisplay;
        public event Action<string> ClipOpened;
        public string SelectedClipPath
        {
            get { ClipRow row = list.SelectedItem as ClipRow; return row == null ? null : row.Path; }
        }

        sealed class ClipRow
        {
            public string Path;
            public string Kind;
            public override string ToString()
            {
                return Kind + "  " + System.IO.Path.GetFileName(Path) + "   " + System.IO.Path.GetDirectoryName(Path);
            }
        }

        int lastArrangedDistance = -1;

        public AnimationsPage()
        {
            Name = "AnimationsPage";
            // A UserControl keeps the 150x150 default unless it fills its tab, so the page stayed in
            // one corner of the Animations tab and the preview never got usable width or height.
            Dock = DockStyle.Fill;
            AutoScroll = false;
            filter.Items.Add("(all kinds)");
            filter.Items.Add("nsbca - skeletal");
            filter.Items.Add("nsbta - UV translation");
            filter.Items.Add("nsbtp - pattern");
            filter.Items.Add("nsbma - material");
            filter.SelectedIndex = 0;
            filter.SelectedIndexChanged += delegate { FillList(); };

            FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, WrapContents = false };
            tools.Controls.Add(new Label { Text = "Kind", AutoSize = true, Margin = new Padding(6, 10, 4, 4) });
            tools.Controls.Add(filter);
            tools.Controls.Add(reload);
            tools.Controls.Add(export);
            tools.Margin = new Padding(6);

            SplitContainer split = new DqixThemedSplit { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, Name = "AnimationsSplit", SplitterWidth = 6 };
            split.Panel1.Controls.Add(list);
            TableLayoutPanel previewHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Name = "AnimationPreviewHost" };
            // The single column is a percentage so a long status line cannot make the preview wider
            // than the pane; the preview takes the height the page has left and the details box keeps
            // a bounded bottom row.
            previewHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            previewHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            previewHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
            TableLayoutPanel previewBox = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            previewBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            previewBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            previewBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            previewBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FlowLayoutPanel transportRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Name = "AnimationTransportRow" };
            transportRow.Controls.Add(playPause);
            transportRow.Controls.Add(stepBack);
            transportRow.Controls.Add(stepForward);
            transportRow.Controls.Add(loop);
            transportRow.Controls.Add(timeline);
            FlowLayoutPanel frameRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            frameRow.Controls.Add(new Label { Text = "Frame", AutoSize = true, Margin = new Padding(4, 6, 3, 2) });
            frameRow.Controls.Add(frameNumber);
            frameRow.Controls.Add(previewStatus);
            previewBox.Controls.Add(transportRow, 0, 0);
            previewBox.Controls.Add(frameRow, 0, 1);
            previewBox.Controls.Add(framePreview, 0, 2);
            // The status label ellipsizes into the width the frame row has, instead of forcing the
            // table column wider than its parent at small window sizes.
            previewBox.SizeChanged += delegate
            {
                int room = previewBox.ClientSize.Width - 160;
                previewStatus.Width = Math.Max(40, room);
            };
            previewHost.Controls.Add(previewBox, 0, 0);
            previewHost.Controls.Add(details, 0, 1);
            split.Panel2.Controls.Add(previewHost);
            // A splitter distance larger than the control throws during layout, so it is set when the
            // page really has a width. Floors keep both panes readable and the distance is clamped to
            // the space that exists at every window size, not only above 700 px.
            EventHandler arrangeSplit = delegate { ArrangeAnimationSplit(split); };
            split.SizeChanged += arrangeSplit;
            split.HandleCreated += arrangeSplit;
            Controls.Add(split);
            Controls.Add(tools);
            Controls.Add(status);

            list.SelectedIndexChanged += delegate { ShowSelected(); };
            frameNumber.ValueChanged += delegate { if (!updatingFrame) RefreshPreview(); };
            playPause.Click += delegate { if (playing) StopPlayback(); else StartPlayback(); };
            stepBack.Click += delegate { StepFrame(-1); };
            stepForward.Click += delegate { StepFrame(1); };
            timeline.ValueChanged += delegate
            {
                if (updatingFrame) return;
                int value = timeline.Value;
                if (frameNumber.Value != value) frameNumber.Value = value;
            };
            playbackTimer.Tick += delegate { AdvanceFrame(); };
            fillTimer.Tick += delegate { FillListStep(); };
            export.Click += delegate { Guarded(ExportSelected); };
            reload.Click += delegate { loaded = false; EnsureLoaded(); };
            status.Text = "Animations: open this page from the navigation to scan the prepared workspace.";
        }

        void ArrangeAnimationSplit(SplitContainer split)
        {
            if (split == null || split.IsDisposed) return;
            int width = split.Width;
            if (width <= 0) return;
            const int firstMin = 180, secondMin = 240;
            int bar = Math.Max(1, split.SplitterWidth);
            try
            {
                if (width < firstMin + secondMin + bar)
                {
                    // Too narrow for both floors: let the split use the space it has instead of
                    // refusing the layout from a floor larger than the control.
                    if (split.Panel1MinSize != 0) split.Panel1MinSize = 0;
                    if (split.Panel2MinSize != 0) split.Panel2MinSize = 0;
                    return;
                }
                if (split.Panel1MinSize != firstMin) split.Panel1MinSize = firstMin;
                if (split.Panel2MinSize != secondMin) split.Panel2MinSize = secondMin;
                int max = width - secondMin - bar;
                // While the list is still where this code put it, keep the list at its share of the
                // window; a distance the user dragged is kept and only clamped to the floors.
                bool movedByUser = lastArrangedDistance >= 0 && split.SplitterDistance != lastArrangedDistance;
                int desired = movedByUser ? split.SplitterDistance : Math.Min(520, Math.Max(220, (int)(width * 0.4)));
                if (desired < firstMin) desired = firstMin;
                if (desired > max) desired = max;
                if (split.SplitterDistance != desired) split.SplitterDistance = desired;
                lastArrangedDistance = split.SplitterDistance;
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
        }

        // The controls this page offers, named so a headless run can prove the set.
        public string ControlReport()
        {
            List<string> names = new List<string>();
            if (!String.IsNullOrEmpty(list.Name)) names.Add(list.Name);
            if (!String.IsNullOrEmpty(details.Name)) names.Add(details.Name);
            foreach (Control control in new Control[] { export, reload, filter, status, framePreview, frameNumber, previewStatus, playPause, stepBack, stepForward, loop, timeline })
                if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; ExportedBy=DqixAnimationClipActions; Preview=posed-model-or-channel-graph";
        }
        public static readonly string[] RequiredControls = new string[]
        {
            "AnimationList", "ExportAnimationClip", "RescanAnimations", "AnimationKindFilter",
            "AnimationFramePreview", "AnimationFrameNumber", "AnimationPreviewStatus",
            "PlayAnimation", "StepAnimationBack", "StepAnimationForward", "LoopAnimation", "AnimationTimeline"
        };
        public static List<string> MissingControls(string report)
        {
            List<string> missing = new List<string>();
            foreach (string token in RequiredControls)
                if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
            return missing;
        }

        public void SetWorkspace(string root)
        {
            workspace = root;
            loaded = false;
            loadGeneration++;
            if (loadCancellation != null) { try { loadCancellation.Cancel(); } catch (ObjectDisposedException) { } }
            scanComplete = false;
            pendingClipName = pendingClipHash = pendingClipDisplay = null;
        }

        // Opens one native clip by its row file name and optional SHA-256. The full scan stays
        // asynchronous; a request that arrives during the scan is applied when the scan finishes.
        public string SelectClip(DqixInventoryRow row, string display)
        {
            if (row == null) return "Animations: no row selected.";
            string name = row.OriginalFilename ?? "";
            display = String.IsNullOrEmpty(display) ? name : display;
            if (String.IsNullOrEmpty(name)) return "Animations: the row has no clip file name.";
            string hash = (row.SHA256 ?? "").Trim().ToLowerInvariant();
            if (!scanComplete)
            {
                pendingClipName = name; pendingClipHash = hash; pendingClipDisplay = display;
                EnsureLoaded();
                return "Animations: loading the clip catalog for " + display + "...";
            }
            return SelectClipNow(name, hash, display);
        }

        string SelectClipNow(string name, string hash, string display)
        {
            string error;
            ClipRow chosen = FindClip(name, hash, out error);
            if (chosen == null) return error;
            if (filter.SelectedIndex != 0) filter.SelectedIndex = 0;
            // With every kind shown the list order is the row order, so the index is known before the
            // batched fill reaches that row; finish the fill at once only when this explicit request
            // arrives while the list is still filling.
            int index = rows.IndexOf(chosen);
            if (!listComplete) FinishFillNow();
            if (index < 0 || index >= list.Items.Count) return "Animations: " + display + " is not in the current clip list.";
            if (list.SelectedIndex != index) list.SelectedIndex = index;
            else ShowSelected();
            return "Animations: " + display + " - " + previewStatus.Text;
        }

        ClipRow FindClip(string name, string hash, out string error)
        {
            error = null;
            List<ClipRow> candidates = rows.Where(delegate(ClipRow row)
            {
                return String.Equals(System.IO.Path.GetFileName(row.Path), name, StringComparison.OrdinalIgnoreCase);
            }).ToList();
            if (candidates.Count == 0)
            {
                error = "Animations: no extracted clip named " + name + " is in this workspace.";
                return null;
            }
            if (!String.IsNullOrEmpty(hash))
            {
                List<ClipRow> matched = new List<ClipRow>();
                foreach (ClipRow candidate in candidates)
                {
                    try
                    {
                        if (String.Equals(HashFile(candidate.Path), hash, StringComparison.OrdinalIgnoreCase)) matched.Add(candidate);
                    }
                    catch (Exception) { }
                }
                if (matched.Count == 1) return matched[0];
                if (matched.Count > 1)
                {
                    error = "Animations: more than one extracted clip matches " + name + " and its SHA-256; cannot choose one.";
                    return null;
                }
                error = "Animations: no extracted clip named " + name + " matches the row SHA-256.";
                return null;
            }
            if (candidates.Count == 1) return candidates[0];
            error = "Animations: more than one extracted clip is named " + name + "; the row has no SHA-256 to choose one.";
            return null;
        }

        static string HashFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                System.Text.StringBuilder text = new System.Text.StringBuilder(hash.Length * 2);
                foreach (byte value in hash) text.Append(value.ToString("x2"));
                return text.ToString();
            }
        }

        void ApplyPendingSelection()
        {
            if (pendingClipName == null) return;
            string name = pendingClipName, hash = pendingClipHash, display = pendingClipDisplay;
            pendingClipName = pendingClipHash = pendingClipDisplay = null;
            string message = SelectClipNow(name, hash, display);
            if (ClipOpened != null) ClipOpened(message);
        }

        /// <summary>Scans once, when the page is first shown, on a worker.</summary>
        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
            scanComplete = false;
            if (loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
            loadCancellation = new CancellationTokenSource();
            CancellationToken token = loadCancellation.Token;
            int generation = ++loadGeneration;
            status.Text = "Animations: scanning " + workspace + " on a worker...";
            Task.Run(delegate { return Scan(workspace, token); }, token).ContinueWith(delegate(Task<ScanResult> task)
            {
                if (IsDisposed || generation != loadGeneration) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        // An older scan that finishes late must never replace the current workspace or scan.
                        if (IsDisposed || generation != loadGeneration) return;
                        using (DqixViewerTrace.Begin("animations.complete"))
                        {
                        rows.Clear();
                        bool capped = false;
                        bool finished = task.Status == TaskStatus.RanToCompletion;
                        if (finished) { rows.AddRange(task.Result.Rows); capped = task.Result.Capped; }
                        status.Text = finished
                            ? Describe(rows) + (capped ? " The scan stopped at the cap; narrow it with the kind filter." : "")
                            : "Animations: the scan did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                        fillDone = delegate
                        {
                            scanComplete = true;
                            if (pendingClipName != null)
                            {
                                if (finished) ApplyPendingSelection();
                                else
                                {
                                    string display = pendingClipDisplay;
                                    pendingClipName = pendingClipHash = pendingClipDisplay = null;
                                    string message = "Animations: " + display + " refused: the animation scan did not finish.";
                                    if (ClipOpened != null) ClipOpened(message);
                                }
                            }
                        };
                        FillList();
                        }
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // The extracted asset tree holds every native clip the preparation extracted (16,551 files
        // on the reference build); UNPACKED holds loose files when an extraction has none. The scan
        // stays inside those roots and stops at a time and a file cap, both stated in the status line.
        sealed class ScanResult
        {
            public List<ClipRow> Rows = new List<ClipRow>();
            public bool Capped;
        }

        ScanResult Scan(string root, CancellationToken token)
        {
            ScanResult result = new ScanResult();
            List<ClipRow> found = result.Rows;
            string extracted = Path.Combine(Path.Combine(root, "TEXTURE_EXPORT"), "assets");
            string unpacked = Path.Combine(root, "UNPACKED");
            string scanRoot = Directory.Exists(extracted) ? extracted : (Directory.Exists(unpacked) ? unpacked : root);
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in EnumerateFilesSafe(scanRoot, token))
            {
                if (token.IsCancellationRequested) break;
                string kind = DqixAnimationClipActions.KindOf(path);
                if (kind == null) continue;
                if (!seen.Add(path)) continue;
                if (found.Count >= MaxClips || DateTime.UtcNow > deadline) { result.Capped = true; break; }
                found.Add(new ClipRow { Path = path, Kind = kind });
            }
            found.Sort(delegate(ClipRow a, ClipRow b) { return StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path); });
            return result;
        }

        // Iterative walk that skips reparse points and unreadable folders; works on .NET Framework
        // (PowerShell 5.1 helper compilation) and .NET 10.
        static IEnumerable<string> EnumerateFilesSafe(string root, CancellationToken token)
        {
            Stack<string> pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                if (token.IsCancellationRequested) yield break;
                string directory = pending.Pop();
                string[] files;
                try { files = Directory.GetFiles(directory); }
                catch (Exception) { continue; }
                foreach (string file in files) yield return file;
                string[] children;
                try { children = Directory.GetDirectories(directory); }
                catch (Exception) { continue; }
                foreach (string child in children)
                {
                    try { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue; }
                    catch (Exception) { continue; }
                    pending.Push(child);
                }
            }
        }

        static string Describe(List<ClipRow> list)
        {
            if (list.Count == 0) return "Animations: no native clip (.nsbca, .nsbta, .nsbtp, .nsbma) sits in this workspace.";
            int skeletal = list.Count(r => r.Kind == "nsbca");
            string text = "Animations: " + list.Count + " clip file(s): " + skeletal + " skeletal, "
                + list.Count(r => r.Kind == "nsbta") + " UV translation, " + list.Count(r => r.Kind == "nsbtp")
                + " pattern, " + list.Count(r => r.Kind == "nsbma") + " material.";
            if (list.Count >= MaxClips) text += " The list stops at " + MaxClips + " files; use the kind filter.";
            return text;
        }

        // Fills the list from the current rows. A small list is added in one step; a large one is
        // added in timer batches so the window keeps pumping messages while thousands of rows arrive.
        void FillList()
        {
            previewGeneration++;
            string kind = filter.SelectedIndex <= 0 ? null : Extensions[filter.SelectedIndex - 1].TrimStart('.');
            fillTimer.Stop();
            fillQueue.Clear();
            fillIndex = 0;
            listComplete = false;
            foreach (ClipRow row in rows)
                if (kind == null || row.Kind == kind) fillQueue.Add(row);
            list.BeginUpdate();
            try { list.Items.Clear(); } finally { list.EndUpdate(); }
            if (fillQueue.Count == 0)
            {
                fillingList = false;
                listComplete = true;
                details.Text = ""; export.Enabled = false; ClearPreview();
                previewStatus.Text = "Select a clip to preview its frame.";
                Action emptyDone = fillDone;
                fillDone = null;
                if (emptyDone != null) emptyDone();
                return;
            }
            fillingList = fillQueue.Count > FillBatchSize;
            if (fillingList) fillTimer.Start();
            else FillListStep();
        }

        void FillListStep()
        {
            int end = Math.Min(fillQueue.Count, fillIndex + FillBatchSize);
            using (DqixViewerTrace.Begin("animations.fill-add"))
            {
                list.BeginUpdate();
                try { for (; fillIndex < end; fillIndex++) list.Items.Add(fillQueue[fillIndex]); }
                finally { list.EndUpdate(); }
            }
            if (fillIndex < fillQueue.Count) return;
            CompleteFill();
        }

        // Explicit selections finish a running batched fill at once instead of waiting on timer ticks.
        void FinishFillNow()
        {
            fillTimer.Stop();
            if (fillIndex < fillQueue.Count)
            {
                using (DqixViewerTrace.Begin("animations.fill-add"))
                {
                    list.BeginUpdate();
                    try { for (; fillIndex < fillQueue.Count; fillIndex++) list.Items.Add(fillQueue[fillIndex]); }
                    finally { list.EndUpdate(); }
                }
            }
            CompleteFill();
        }

        void CompleteFill()
        {
            fillTimer.Stop();
            fillingList = false;
            listComplete = true;
            fillQueue.Clear();
            fillIndex = 0;
            Action done = fillDone;
            fillDone = null;
            if (list.Items.Count > 0 && list.SelectedIndex < 0)
            {
                using (DqixViewerTrace.Begin("animations.fill-select")) { list.SelectedIndex = 0; }
            }
            if (done != null) done();
        }

        sealed class SelectionOutcome
        {
            public string DetailsText, StatusText, PreviewError;
            public DqixAnimationFramePreview Preview;
        }

        // A clip read parses the clip and its sibling models more than once (summary, pairing, frame
        // render). It runs off the UI thread so selecting a row, and the automatic selection of the
        // first row once a scan finishes, never freezes the window.
        static SelectionOutcome ComputeSelection(string path, string kind)
        {
            SelectionOutcome result = new SelectionOutcome();
            try
            {
                string summary = DqixAnimationClipActions.Summary(path);
                string pairing = DqixAnimationFramePreview.DescribePairing(path);
                string unsupported = "";
                try
                {
                    DqixAnimationFormats.Clip clip = DqixAnimationClipActions.Load(path);
                    List<string> notes = new List<string>();
                    foreach (DqixAnimationFormats.Channel channel in clip.Channels)
                        if (channel.Unsupported) notes.Add(channel.Target + "." + channel.Name + ": " + channel.Note);
                    if (notes.Count > 0)
                        unsupported = Environment.NewLine + Environment.NewLine + "Unsupported channels (" + notes.Count + "): " + String.Join("; ", notes.ToArray());
                }
                catch (Exception) { }
                result.DetailsText = path + Environment.NewLine + Environment.NewLine
                    + (summary ?? "No reader for this clip kind.") + Environment.NewLine + Environment.NewLine
                    + pairing + unsupported + Environment.NewLine + Environment.NewLine
                    + "File bytes: " + new FileInfo(path).Length;
                result.StatusText = "Animations: " + kind + " read from " + path;
            }
            catch (Exception error)
            {
                result.DetailsText = path + Environment.NewLine + Environment.NewLine + "Not readable: " + error.Message;
                result.StatusText = "Animations: this clip was refused: " + error.Message;
            }
            try { result.Preview = DqixAnimationFramePreview.Render(path, 0, 240, 180); }
            catch (Exception error) { result.PreviewError = error.Message; }
            return result;
        }

        void ShowSelected()
        {
            ClipRow row = list.SelectedItem as ClipRow;
            int generation = ++previewGeneration;
            if (row == null)
            {
                export.Enabled = false;
                ClearPreview();
                previewStatus.Text = "Select a clip to preview its frame.";
                return;
            }
            export.Enabled = true;
            StopPlayback();
            updatingFrame = true;
            try
            {
                frameNumber.Maximum = 0; frameNumber.Value = 0; frameNumber.Enabled = false;
                timeline.Maximum = 0; timeline.Value = 0; timeline.Enabled = false;
                playPause.Enabled = false; stepBack.Enabled = false; stepForward.Enabled = false;
            }
            finally { updatingFrame = false; }
            string path = row.Path, kind = row.Kind;
            details.Text = path + Environment.NewLine + Environment.NewLine + "Reading the clip on a worker...";
            previewStatus.Text = "Reading the clip on a worker...";
            Task.Run(delegate { return ComputeSelection(path, kind); }).ContinueWith(delegate(Task<SelectionOutcome> task)
            {
                if (IsDisposed) return;
                SelectionOutcome outcome = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                string failure = task.Exception == null ? "the clip read did not finish" : task.Exception.GetBaseException().Message;
                try { BeginInvoke((Action)delegate { ApplySelection(generation, path, outcome, failure); }); }
                catch (InvalidOperationException) { }
            });
        }

        void ApplySelection(int generation, string path, SelectionOutcome outcome, string failure)
        {
            ClipRow selected = list.SelectedItem as ClipRow;
            if (generation != previewGeneration || selected == null || !String.Equals(selected.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                if (outcome != null && outcome.Preview != null && outcome.Preview.Image != null) outcome.Preview.Image.Dispose();
                return;
            }
            if (outcome == null)
            {
                details.Text = path + Environment.NewLine + Environment.NewLine + "Not readable: " + failure;
                status.Text = "Animations: this clip was refused: " + failure;
                ClearPreview();
                previewStatus.Text = "Preview refused: " + failure;
                return;
            }
            details.Text = outcome.DetailsText;
            status.Text = outcome.StatusText;
            if (outcome.Preview == null)
            {
                ClearPreview();
                previewStatus.Text = "Preview refused: " + (outcome.PreviewError ?? "the preview render did not finish");
                return;
            }
            ApplyPreviewImage(outcome.Preview);
        }

        public DqixAnimationFramePreview RenderPreviewAt(int frame, int width, int height)
        {
            ClipRow row = list.SelectedItem as ClipRow;
            if (row == null) throw new InvalidOperationException("Select a clip first.");
            return DqixAnimationFramePreview.Render(row.Path, frame, width, height);
        }

        void RefreshPreview()
        {
            ClipRow row = list.SelectedItem as ClipRow;
            int generation = ++previewGeneration;
            if (row == null) { ClearPreview(); return; }
            string path = row.Path;
            int frame = (int)frameNumber.Value;
            Task.Run(delegate { return DqixAnimationFramePreview.Render(path, frame, 240, 180); }).ContinueWith(delegate(Task<DqixAnimationFramePreview> task)
            {
                if (IsDisposed) return;
                DqixAnimationFramePreview preview = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                string error = task.Exception == null ? "the preview render did not finish" : task.Exception.GetBaseException().Message;
                try { BeginInvoke((Action)delegate { ApplyPreview(generation, path, preview, error); }); }
                catch (InvalidOperationException) { }
            });
        }

        void ApplyPreview(int generation, string path, DqixAnimationFramePreview preview, string error)
        {
            ClipRow selected = list.SelectedItem as ClipRow;
            if (generation != previewGeneration || selected == null || !String.Equals(selected.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                if (preview != null && preview.Image != null) preview.Image.Dispose();
                return;
            }
            if (preview == null)
            {
                ClearPreview();
                previewStatus.Text = "Preview refused: " + error;
                return;
            }
            ApplyPreviewImage(preview);
        }

        void ApplyPreviewImage(DqixAnimationFramePreview preview)
        {
            Bitmap old = framePreview.Image as Bitmap;
            framePreview.Image = preview.Image;
            if (old != null) old.Dispose();
            updatingFrame = true;
            try
            {
                int max = Math.Max(0, preview.Frames - 1);
                frameNumber.Maximum = max;
                if (frameNumber.Value > frameNumber.Maximum) frameNumber.Value = preview.Frame;
                timeline.Maximum = max;
                timeline.Value = Math.Max(0, Math.Min(max, preview.Frame));
            }
            finally { updatingFrame = false; }
            bool multi = preview.Frames > 1;
            frameNumber.Enabled = multi;
            timeline.Enabled = multi;
            playPause.Enabled = multi;
            stepBack.Enabled = multi;
            stepForward.Enabled = multi;
            if (!multi) StopPlayback();
            previewStatus.Text = preview.Kind + " frame " + preview.Frame + " of " + preview.Frames + " - "
                + preview.Mode + (preview.Mode == "channel-graph" ? " (not model playback; " : " (") + preview.Detail + ")";
        }

        void ClearPreview()
        {
            StopPlayback();
            Bitmap old = framePreview.Image as Bitmap;
            framePreview.Image = null;
            if (old != null) old.Dispose();
            frameNumber.Enabled = false;
            timeline.Enabled = false;
            playPause.Enabled = false;
            stepBack.Enabled = false;
            stepForward.Enabled = false;
            updatingFrame = true;
            try { timeline.Maximum = 0; timeline.Value = 0; } finally { updatingFrame = false; }
        }
        void StartPlayback()
        {
            ClipRow row = list.SelectedItem as ClipRow;
            if (row == null || frameNumber.Maximum <= 0) return;
            if (frameNumber.Value >= frameNumber.Maximum) frameNumber.Value = 0;
            playing = true;
            playPause.Text = "Pause";
            playbackTimer.Start();
        }
        void StopPlayback()
        {
            if (playbackTimer.Enabled) playbackTimer.Stop();
            if (playing || playPause.Text != "Play") { playing = false; playPause.Text = "Play"; }
        }
        void StepFrame(int delta)
        {
            StopPlayback();
            int max = (int)frameNumber.Maximum;
            if (max <= 0) return;
            int next = Math.Max(0, Math.Min(max, (int)frameNumber.Value + delta));
            if (next == frameNumber.Value) return;
            frameNumber.Value = next;
        }
        void AdvanceFrame()
        {
            if (!playing) return;
            int max = (int)frameNumber.Maximum;
            if (max <= 0) { StopPlayback(); return; }
            int next = (int)frameNumber.Value + 1;
            if (next > max)
            {
                if (!loop.Checked) { StopPlayback(); return; }
                next = 0;
            }
            updatingFrame = true;
            try { frameNumber.Value = next; } finally { updatingFrame = false; }
            RefreshPreview();
        }

        // Export the frame currently shown in the preview as PNG or JPEG. v1/06 can call this from a
        // button or the All Files export path; it writes one verified file and returns its record.
        public DqixAnimationFrameExport.Result ExportDisplayedFrame(string destinationPath, string format)
        {
            ClipRow row = list.SelectedItem as ClipRow;
            if (row == null) throw new InvalidOperationException("Select a clip first.");
            if (framePreview.Image == null) throw new InvalidOperationException("No animation frame is displayed.");
            using (Bitmap copy = new Bitmap(framePreview.Image))
                return DqixAnimationFrameExport.ExportBitmap(copy, row.Path, (int)frameNumber.Value, destinationPath, format);
        }

        void ExportSelected()
        {
            ClipRow row = list.SelectedItem as ClipRow;
            if (row == null) { status.Text = "Animations: select a clip first."; return; }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export the decoded clip as JSON";
                dialog.Filter = "Clip JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = System.IO.Path.GetFileNameWithoutExtension(row.Path) + ".clip.json";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string hash = DqixAnimationClipActions.Export(row.Path, dialog.FileName);
                    long bytes = new FileInfo(dialog.FileName).Length;
                    status.Text = "Animations: wrote " + dialog.FileName + " (" + bytes + " bytes, SHA-256 " + hash + ").";
                }
                catch (Exception error)
                {
                    status.Text = "Animations: the export was refused: " + error.Message;
                }
            }
        }

        void Guarded(Action action)
        {
            try { action(); }
            catch (Exception error) { status.Text = "Animations: " + error.Message; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
                ClearPreview();
                playbackTimer.Stop();
                playbackTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
