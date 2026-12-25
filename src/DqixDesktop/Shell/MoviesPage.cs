using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// Movies page: every MODS movie in the prepared workspace, its container description, the in-app
    /// player, and the MP4 export. The player and the exporter are the same DqixMoviePlayer and
    /// DqixMovieTools the headless proof uses, so the page cannot claim a picture the tool did not make.
    /// A missing FFmpeg is named, never worked around.
    /// </summary>
    public sealed class MoviesPage : UserControl
    {
        public const int MaxMovies = 2000;
        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Name = "MovieList" };
        readonly TextBox details = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White, Name = "MovieDetails"
        };
        readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft, Name = "MovieStatus" };
        readonly DqixMoviePlayer player = new DqixMoviePlayer { Dock = DockStyle.Fill, Name = "MoviePlayer" };
        readonly Button play = new Button { Text = "Play", AutoSize = true, Enabled = false, Name = "PlayMovie" };
        readonly Button pause = new Button { Text = "Pause", AutoSize = true, Enabled = false, Name = "PauseMovie" };
        readonly Button stop = new Button { Text = "Stop", AutoSize = true, Enabled = false, Name = "StopMovie" };
        readonly TrackBar seekBar = new TrackBar { Minimum = 0, Maximum = 1000, TickStyle = TickStyle.None, Width = 160, Height = 24, AutoSize = false, Enabled = false, Name = "MovieSeek" };
        readonly Label positionLabel = new Label { Text = "0.0 s / 0.0 s", AutoSize = true, Margin = new Padding(4, 8, 4, 2), Name = "MoviePosition" };
        bool seeking;
        readonly Button export = new Button { Text = "Export MP4...", AutoSize = true, Enabled = false, Name = "ExportMovieMp4" };
        readonly Button reload = new Button { Text = "Rescan", AutoSize = true, Name = "RescanMovies" };
        readonly Label exportSizeLabel = new Label { Name = "MovieExportSizeLabel", Text = "Export", AutoSize = true, Margin = new Padding(8, 8, 2, 4) };
        readonly ComboBox exportSizeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 86, Name = "MovieExportSize" };
        readonly Label scaleLabel = new Label { Text = "Preview", AutoSize = true, Margin = new Padding(8, 8, 2, 4) };
        readonly ComboBox scaleMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, Name = "MovieScaleMode" };
        readonly System.Windows.Forms.Timer frameTimer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly List<string> rows = new List<string>();
        readonly Panel stage;
        readonly Splitter stageSplitter;
        MovieListing listing;
        CancellationTokenSource loadCancellation;
        int loadGeneration;
        string workspace;
        string layoutDirectory;
        int stageWidth = DefaultStageWidth;
        bool applyingStageWidth;
        bool loaded;
        string pendingSelection;
        bool pendingSelectionByPath;
        public const int MinStageWidth = 160;
        public const int MinListWidth = 240;
        public const int DefaultStageWidth = 340;

        public MoviesPage()
        {
            Name = "MoviesPage";
            // A tab page does not size a child that is not docked: without this the page stayed at
            // its 150x150 default, the 340 px stage squeezed the list to a negative width, and the
            // auto-selected first movie was the only one the person could see named.
            Dock = DockStyle.Fill;
            FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, WrapContents = false };
            tools.Controls.Add(play);
            tools.Controls.Add(pause);
            tools.Controls.Add(stop);
            tools.Controls.Add(seekBar);
            tools.Controls.Add(positionLabel);
            tools.Controls.Add(export);
            tools.Controls.Add(exportSizeLabel);
            tools.Controls.Add(exportSizeBox);
            tools.Controls.Add(reload);
            tools.Controls.Add(scaleLabel);
            tools.Controls.Add(scaleMode);
            exportSizeBox.Items.AddRange(new object[] { "256x192", "768x576" });
            exportSizeBox.SelectedIndex = 0;
            scaleMode.Items.AddRange(new object[] { "Fit", "Fill", "1:1" });
            scaleMode.SelectedIndex = 0;
            scaleMode.SelectedIndexChanged += delegate
            {
                player.PreviewScale = scaleMode.SelectedIndex == 1 ? DqixMoviePreviewScale.Fill
                    : scaleMode.SelectedIndex == 2 ? DqixMoviePreviewScale.OneToOne : DqixMoviePreviewScale.Fit;
            };

            SplitContainer split = new DqixThemedSplit { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(details);
            // The splitter of a horizontal split cannot start larger than the control it lays out, so it
            // is set once the page has a size. A second splitter here painted a splitter into a zero-size
            // panel and threw a GDI+ error during layout, so the stage is a plain docked panel.
            split.SizeChanged += delegate
            {
                try { if (split.Height > 240) split.SplitterDistance = Math.Min(220, split.Height - 120); }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            };
            Controls.Add(split);
            // The stage is a docked panel beside a real splitter. The splitter clamps the stage to a
            // usable width and leaves the list a usable width too; the width is remembered below.
            stageSplitter = new Splitter
            {
                Dock = DockStyle.Right, Width = 6, MinSize = MinStageWidth, MinExtra = MinListWidth,
                Name = "MovieStageSplitter"
            };
            Controls.Add(stageSplitter);
            stage = new Panel { Dock = DockStyle.Right, Width = DefaultStageWidth, Padding = new Padding(4), Name = "MovieStage" };
            stage.Controls.Add(player);
            Controls.Add(stage);
            Controls.Add(tools);
            Controls.Add(status);
            stageSplitter.SplitterMoved += delegate { stageWidth = stage.Width; SaveStageWidth(); };
            SizeChanged += delegate { ApplyStageWidth(stageWidth, false); };

            list.SelectedIndexChanged += delegate { ShowSelected(); };
            play.Click += delegate { Guarded(PlaySelected); };
            pause.Click += delegate
            {
                if (player.Paused) { player.Resume(); pause.Text = "Pause"; }
                else { player.Pause(); pause.Text = "Resume"; }
                status.Text = "Movies: " + player.StatusText;
            };
            stop.Click += delegate { PlayStop(); };
            seekBar.Scroll += delegate
            {
                if (seeking || !player.HasMovie || player.DurationSeconds <= 0) return;
                seeking = true;
                try { player.Seek(seekBar.Value / 1000.0 * player.DurationSeconds); }
                catch (Exception error) { status.Text = "Movies: seek refused: " + error.Message; }
                finally { seeking = false; }
            };
            export.Click += delegate { Guarded(ExportSelected); };
            reload.Click += delegate { loaded = false; EnsureLoaded(); };
            frameTimer.Tick += delegate
            {
                double total = player.DurationSeconds, position = player.PositionSeconds;
                positionLabel.Text = position.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s / "
                    + total.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
                if (!seeking && total > 0)
                {
                    seeking = true;
                    try { seekBar.Value = (int)Math.Max(0, Math.Min(1000, position / total * 1000)); }
                    finally { seeking = false; }
                }
                if (!player.Playing) { frameTimer.Stop(); stop.Enabled = false; pause.Enabled = false; status.Text = "Movies: playback ended. Frames shown " + player.FramesShown + "."; return; }
                status.Text = "Movies: " + (player.Paused ? "paused" : "playing") + ", " + player.FramesShown + " frame(s) shown.";
            };
            status.Text = "Movies: open this page from the navigation to scan the prepared workspace.";
        }

        // The controls this page offers, named so a headless run can prove the set and a missing one
        // fails by name instead of leaving a gap nobody sees.
        /// <summary>
        /// What this build can do with a movie, in one plain sentence, or null when it can play one.
        /// The page prints it, and a headless run can read it, so a build without its decoder is named
        /// instead of leaving a panel that silently does nothing.
        /// </summary>
        public string DecoderState { get; private set; }

        public string ControlReport()
        {
            List<string> names = new List<string>();
            if (!String.IsNullOrEmpty(list.Name)) names.Add(list.Name);
            if (!String.IsNullOrEmpty(details.Name)) names.Add(details.Name);
            if (!String.IsNullOrEmpty(player.Name)) names.Add(player.Name);
            foreach (Button button in new Button[] { play, pause, stop, export, reload })
                if (!String.IsNullOrEmpty(button.Name)) names.Add(button.Name);
            if (!String.IsNullOrEmpty(seekBar.Name)) names.Add(seekBar.Name);
            if (!String.IsNullOrEmpty(positionLabel.Name)) names.Add(positionLabel.Name);
            if (!String.IsNullOrEmpty(exportSizeBox.Name)) names.Add(exportSizeBox.Name);
            if (!String.IsNullOrEmpty(scaleMode.Name)) names.Add(scaleMode.Name);
            if (!String.IsNullOrEmpty(stageSplitter.Name)) names.Add(stageSplitter.Name);
            if (!String.IsNullOrEmpty(status.Name)) names.Add(status.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; Player=" + (player != null) + " Exporter=" + (DqixMovieTools.Probe() != null)
                + "; Decoder=" + (DecoderState == null ? "usable" : "unusable");
        }
        public static readonly string[] RequiredControls = new string[]
        {
            "MovieList", "MovieDetails", "MoviePlayer", "PlayMovie", "PauseMovie", "StopMovie",
            "MovieSeek", "MoviePosition",
            "ExportMovieMp4", "MovieExportSize", "RescanMovies", "MovieScaleMode", "MovieStageSplitter", "MovieStatus"
        };
        public static List<string> MissingControls(string report)
        {
            List<string> missing = new List<string>();
            foreach (string token in RequiredControls)
                if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
            return missing;
        }

        /// <summary>The folder the shell keeps display state in, or null when there is none.</summary>
        public string LayoutDirectory
        {
            get { return layoutDirectory; }
            set { layoutDirectory = value; LoadStageWidth(); }
        }

        /// <summary>The stage width in pixels. A set is clamped to the usable range and remembered.</summary>
        public int StageWidth
        {
            get { return stage == null ? stageWidth : stage.Width; }
            set { ApplyStageWidth(value, true); }
        }

        void ApplyStageWidth(int width, bool save)
        {
            if (applyingStageWidth) return;
            // Before the page has room for both panes, keep the requested width; the first real
            // layout applies it. This also stops the 150 px UserControl default from pinning the
            // stage to its minimum before the page is placed in its tab.
            int needed = MinStageWidth + MinListWidth + (stageSplitter == null ? 0 : stageSplitter.Width);
            if (ClientSize.Width < needed)
            {
                stageWidth = Math.Max(MinStageWidth, width);
                if (save) SaveStageWidth();
                return;
            }
            int available = ClientSize.Width - MinListWidth - (stageSplitter == null ? 0 : stageSplitter.Width);
            int maximum = Math.Max(MinStageWidth, available);
            int clamped = Math.Max(MinStageWidth, Math.Min(width, maximum));
            stageWidth = clamped;
            if (stage == null) return;
            applyingStageWidth = true;
            try { if (stage.Width != clamped) stage.Width = clamped; }
            finally { applyingStageWidth = false; }
            if (save) SaveStageWidth();
        }

        void LoadStageWidth()
        {
            if (String.IsNullOrEmpty(layoutDirectory)) return;
            try
            {
                string path = Path.Combine(layoutDirectory, "movies-stage-width.txt");
                if (!File.Exists(path)) return;
                int width;
                if (Int32.TryParse(File.ReadAllText(path).Trim(), out width))
                {
                    stageWidth = Math.Max(MinStageWidth, width);
                    if (ClientSize.Width > 0) ApplyStageWidth(stageWidth, false);
                }
            }
            catch (Exception) { }
        }

        void SaveStageWidth()
        {
            if (String.IsNullOrEmpty(layoutDirectory)) return;
            try
            {
                Directory.CreateDirectory(layoutDirectory);
                File.WriteAllText(Path.Combine(layoutDirectory, "movies-stage-width.txt"), stageWidth.ToString());
            }
            catch (Exception) { }
        }

        public void SetWorkspace(string root)
        {
            workspace = root;
            loaded = false;
            loadGeneration++;
            if (loadCancellation != null) { try { loadCancellation.Cancel(); } catch (ObjectDisposedException) { } }
        }

        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
            // Asked before the scan, so a build without its decoder says so at once and not only when a
            // person presses Play.
            DecoderState = DqixMovieTools.PlainReason;
            if (loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
            loadCancellation = new CancellationTokenSource();
            CancellationToken token = loadCancellation.Token;
            int generation = ++loadGeneration;
            status.Text = "Movies: reading the build catalog of " + workspace + " on a worker...";
            Task.Run(delegate { return Scan(workspace, token); }, token).ContinueWith(delegate(Task<MovieListing> task)
            {
                if (IsDisposed || generation != loadGeneration) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        // An older catalog read must never replace the rows of a newer workspace or scan.
                        if (IsDisposed || generation != loadGeneration) return;
                        rows.Clear();
                        listing = null;
                        if (task.Status == TaskStatus.RanToCompletion)
                        {
                            listing = task.Result;
                            rows.AddRange(listing.Rows);
                        }
                        list.BeginUpdate();
                        try { list.Items.Clear(); foreach (string row in rows) list.Items.Add(row); }
                        finally { list.EndUpdate(); }
                        if (!TrySelectPending() && list.Items.Count > 0) list.SelectedIndex = 0;
                        status.Text = task.Status == TaskStatus.RanToCompletion
                            ? listing.Summary
                            : "Movies: the catalog read did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                        if (DecoderState != null) status.Text = "Movies: " + DecoderState;
                        if (rows.Count > 0) ShowSelected();
                        else { details.Text = listing == null ? (DecoderState ?? "") : listing.Detail(); }
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // Select a movie by file name, from All Files or a caller. The catalog read is asynchronous,
        // so a request made before it lands is remembered and applied when the list fills.
        public bool SelectMovie(string fileName)
        {
            return QueueSelection(fileName, false);
        }

        // Select a movie by its source path, as the universal inventory stores it
        // (for example data/data/movie/xenlon_OP_A.mods). The catalog keeps an absolute Path and a
        // relative Source; the match accepts either spelling and only falls back to the leaf name.
        public bool SelectMoviePath(string path)
        {
            return QueueSelection(path, true);
        }

        bool QueueSelection(string wanted, bool byPath)
        {
            if (String.IsNullOrEmpty(wanted)) return false;
            pendingSelection = wanted;
            pendingSelectionByPath = byPath;
            if (listing != null)
            {
                if (TrySelectPending()) return true;
                pendingSelection = null;
                pendingSelectionByPath = false;
                return false;
            }
            EnsureLoaded();
            if (listing != null)
            {
                if (TrySelectPending()) return true;
                pendingSelection = null;
                pendingSelectionByPath = false;
                return false;
            }
            return false;
        }

        public bool HasPendingSelection { get { return !String.IsNullOrEmpty(pendingSelection); } }

        static string NormalizePathText(string value)
        {
            char separator = Path.DirectorySeparatorChar;
            return (value ?? "").Replace('/', separator).Trim().TrimStart(separator);
        }

        static int MatchMovie(DqixMovieResource movie, string wanted, bool byPath)
        {
            if (movie == null) return 0;
            string requested = NormalizePathText(wanted);
            if (requested.Length == 0) return 0;
            char separator = Path.DirectorySeparatorChar;
            string full = NormalizePathText(movie.Path);
            string source = NormalizePathText(movie.Source);
            string leaf = Path.GetFileName(requested);
            if (!byPath)
                return String.Equals(Path.GetFileName(full), leaf, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            if (full.Length > 0 && String.Equals(full, requested, StringComparison.OrdinalIgnoreCase)) return 2;
            if (source.Length > 0 && String.Equals(source, requested, StringComparison.OrdinalIgnoreCase)) return 2;
            string relative = requested;
            string doubleData = "data" + separator + "data" + separator;
            if (relative.StartsWith(doubleData, StringComparison.OrdinalIgnoreCase)) relative = relative.Substring(5);
            if (source.Length > 0 && String.Equals(source, relative, StringComparison.OrdinalIgnoreCase)) return 2;
            if (full.Length > 0 && full.EndsWith(separator + requested, StringComparison.OrdinalIgnoreCase)) return 2;
            if (full.Length > 0 && full.EndsWith(separator + relative, StringComparison.OrdinalIgnoreCase)) return 2;
            return String.Equals(Path.GetFileName(full), leaf, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        bool TrySelectPending()
        {
            if (String.IsNullOrEmpty(pendingSelection) || listing == null) return false;
            bool byPath = pendingSelectionByPath;
            string wanted = pendingSelection;
            int fallback = -1;
            for (int i = 0; i < listing.Movies.Count; i++)
            {
                int match = MatchMovie(listing.Movies[i], wanted, byPath);
                if (match == 2) { SelectMovieIndex(i); return true; }
                if (match == 1 && fallback < 0) fallback = i;
            }
            if (fallback >= 0) { SelectMovieIndex(fallback); return true; }
            return false;
        }

        void SelectMovieIndex(int index)
        {
            if (index < 0 || index >= list.Items.Count) return;
            if (list.SelectedIndex == index) ShowSelected();
            else list.SelectedIndex = index;
            pendingSelection = null;
            pendingSelectionByPath = false;
        }

        // The list comes from the build catalog through MovieListing, which reads it with the same
        // DqixMovieCensus the headless movie proof uses. No folder is searched for .mods files here: a
        // movie the catalog does not name is not shown and not added, and a catalog row whose file is
        // missing is a named difference on the page.
        MovieListing Scan(string root, CancellationToken token)
        {
            return MovieListing.Read(root, MaxMovies, token);
        }

        // The movie the row under the cursor names, or null when nothing is selected.
        DqixMovieResource Selected()
        {
            int index = list.SelectedIndex;
            if (listing == null || index < 0 || index >= listing.Movies.Count) return null;
            return listing.Movies[index];
        }

        void ShowSelected()
        {
            DqixMovieResource movie = Selected();
            // A movie can be described without a decoder, so Play and Export are what a missing decoder
            // turns off. The reason is printed with the description, never left implicit.
            bool canUse = DecoderState == null;
            play.Enabled = canUse && movie != null;
            export.Enabled = canUse && movie != null;
            stop.Enabled = movie != null;
            pause.Enabled = false;
            pause.Text = "Pause";
            seekBar.Enabled = false;
            seeking = true;
            try { seekBar.Value = 0; } finally { seeking = false; }
            positionLabel.Text = "0.0 s / 0.0 s";
            if (movie == null) { details.Text = listing == null ? (DecoderState ?? "") : listing.Detail(); return; }
            string path = movie.Path;
            try
            {
                details.Text = path + Environment.NewLine
                    + "Catalog row " + (movie.Id ?? "no id") + ", source " + (movie.Source ?? "no source")
                    + ", from " + listing.Catalog + Environment.NewLine + Environment.NewLine + DqixMovieTools.Describe(path)
                    + (listing.Differences.Count == 0 ? "" : Environment.NewLine + Environment.NewLine + listing.Detail())
                    + (DecoderState == null ? "" : Environment.NewLine + Environment.NewLine + DecoderState);
                status.Text = "Movies: selected " + Path.GetFileName(path);
            }
            catch (Exception error)
            {
                details.Text = path + Environment.NewLine + Environment.NewLine + "Not readable: " + error.Message;
                status.Text = "Movies: this container was refused: " + error.Message;
            }
        }

        void PlaySelected()
        {
            DqixMovieResource selected = Selected();
            string path = selected == null ? null : selected.Path;
            if (path == null) { status.Text = "Movies: select a movie first."; return; }
            string message = player.Play(path);
            if (!player.Playing) { status.Text = "Movies: the player refused: " + message; return; }
            stop.Enabled = true;
            pause.Enabled = true;
            pause.Text = "Pause";
            seekBar.Enabled = player.DurationSeconds > 0;
            seeking = true;
            try { seekBar.Value = 0; } finally { seeking = false; }
            positionLabel.Text = "0.0 s / " + player.DurationSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
            frameTimer.Start();
            status.Text = "Movies: playing " + Path.GetFileName(path) + ".";
        }

        void PlayStop()
        {
            player.Stop();
            frameTimer.Stop();
            stop.Enabled = list.SelectedItem != null;
            pause.Enabled = false;
            pause.Text = "Pause";
            status.Text = "Movies: stopped after " + player.FramesShown + " frame(s).";
        }

        void ExportSelected()
        {
            DqixMovieResource selected = Selected();
            string path = selected == null ? null : selected.Path;
            if (path == null) { status.Text = "Movies: select a movie first."; return; }
            DqixMovieExportSize size = exportSizeBox.SelectedIndex == 1 ? DqixMovieExportSize.Large : DqixMovieExportSize.Native;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export the movie as MP4 (" + exportSizeBox.Text + ")";
                dialog.Filter = "MP4 (*.mp4)|*.mp4|All files (*.*)|*.*";
                dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".mp4";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string result = DqixMovieTools.ExportMp4(path, dialog.FileName, size);
                FileInfo written = new FileInfo(dialog.FileName);
                status.Text = written.Exists
                    ? "Movies: exported " + written.Length + " bytes to " + dialog.FileName + ". " + result
                    : "Movies: the export was refused: " + result;
            }
        }

        void Guarded(Action action)
        {
            try { action(); }
            catch (Exception error) { status.Text = "Movies: " + error.Message; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frameTimer.Stop();
                frameTimer.Dispose();
                if (loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
                player.Stop();
            }
            base.Dispose(disposing);
        }
    }
}
