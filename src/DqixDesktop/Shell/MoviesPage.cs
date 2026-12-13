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
        readonly Button stop = new Button { Text = "Stop", AutoSize = true, Enabled = false, Name = "StopMovie" };
        readonly Button export = new Button { Text = "Export MP4...", AutoSize = true, Enabled = false, Name = "ExportMovieMp4" };
        readonly Button reload = new Button { Text = "Rescan", AutoSize = true, Name = "RescanMovies" };
        readonly System.Windows.Forms.Timer frameTimer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly List<string> rows = new List<string>();
        CancellationTokenSource loadCancellation;
        string workspace;
        bool loaded;

        public MoviesPage()
        {
            Name = "MoviesPage";
            FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, WrapContents = false };
            tools.Controls.Add(play);
            tools.Controls.Add(stop);
            tools.Controls.Add(export);
            tools.Controls.Add(reload);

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
            Panel stage = new Panel { Dock = DockStyle.Right, Width = 340, Padding = new Padding(4) };
            stage.Controls.Add(player);
            Controls.Add(stage);
            Controls.Add(tools);
            Controls.Add(status);

            list.SelectedIndexChanged += delegate { ShowSelected(); };
            play.Click += delegate { Guarded(PlaySelected); };
            stop.Click += delegate { PlayStop(); };
            export.Click += delegate { Guarded(ExportSelected); };
            reload.Click += delegate { loaded = false; EnsureLoaded(); };
            frameTimer.Tick += delegate
            {
                if (!player.Playing) { frameTimer.Stop(); stop.Enabled = false; status.Text = "Movies: playback ended. Frames shown " + player.FramesShown + "."; return; }
                status.Text = "Movies: playing, " + player.FramesShown + " frame(s) shown.";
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
            foreach (Button button in new Button[] { play, stop, export, reload })
                if (!String.IsNullOrEmpty(button.Name)) names.Add(button.Name);
            if (!String.IsNullOrEmpty(status.Name)) names.Add(status.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; Player=" + (player != null) + " Exporter=" + (DqixMovieTools.Probe() != null)
                + "; Decoder=" + (DecoderState == null ? "usable" : "unusable");
        }
        public static readonly string[] RequiredControls = new string[]
        {
            "MovieList", "MovieDetails", "MoviePlayer", "PlayMovie", "StopMovie",
            "ExportMovieMp4", "RescanMovies", "MovieStatus"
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
            status.Text = "Movies: scanning " + workspace + " on a worker...";
            Task.Run(delegate { return Scan(workspace, token); }, token).ContinueWith(delegate(Task<List<string>> task)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        rows.Clear();
                        if (task.Status == TaskStatus.RanToCompletion) rows.AddRange(task.Result);
                        list.BeginUpdate();
                        try { list.Items.Clear(); foreach (string path in rows) list.Items.Add(path); }
                        finally { list.EndUpdate(); }
                        if (list.Items.Count > 0) list.SelectedIndex = 0;
                        status.Text = task.Status == TaskStatus.RanToCompletion
                            ? (rows.Count == 0 ? "Movies: no .mods movie sits in this workspace." : "Movies: " + rows.Count + " movie file(s) found.")
                            : "Movies: the scan did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                        if (DecoderState != null) status.Text = "Movies: " + DecoderState;
                        if (rows.Count > 0) ShowSelected();
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        List<string> Scan(string root, CancellationToken token)
        {
            List<string> found = new List<string>();
            string tree = Path.Combine(root, "UNPACKED");
            if (Directory.Exists(tree)) root = tree;
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            EnumerationOptions options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 12
            };
            foreach (string path in Directory.EnumerateFiles(root, "*.mods", options))
            {
                if (token.IsCancellationRequested) break;
                if (found.Count >= MaxMovies || DateTime.UtcNow > deadline) break;
                if (DqixMovieTools.IsMovie(path)) found.Add(path);
            }
            return found;
        }

        void ShowSelected()
        {
            string path = list.SelectedItem as string;
            // A movie can be described without a decoder, so Play and Export are what a missing decoder
            // turns off. The reason is printed with the description, never left implicit.
            bool canUse = DecoderState == null;
            play.Enabled = canUse && path != null;
            export.Enabled = canUse && path != null;
            stop.Enabled = path != null;
            if (path == null) { details.Text = DecoderState == null ? "" : DecoderState; return; }
            try
            {
                details.Text = path + Environment.NewLine + Environment.NewLine + DqixMovieTools.Describe(path)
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
            string path = list.SelectedItem as string;
            if (path == null) { status.Text = "Movies: select a movie first."; return; }
            string message = player.Play(path);
            if (!player.Playing) { status.Text = "Movies: the player refused: " + message; return; }
            stop.Enabled = true;
            frameTimer.Start();
            status.Text = "Movies: playing " + Path.GetFileName(path) + ".";
        }

        void PlayStop()
        {
            player.Stop();
            frameTimer.Stop();
            stop.Enabled = list.SelectedItem != null;
            status.Text = "Movies: stopped after " + player.FramesShown + " frame(s).";
        }

        void ExportSelected()
        {
            string path = list.SelectedItem as string;
            if (path == null) { status.Text = "Movies: select a movie first."; return; }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export the movie as MP4";
                dialog.Filter = "MP4 (*.mp4)|*.mp4|All files (*.*)|*.*";
                dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".mp4";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string result = DqixMovieTools.ExportMp4(path, dialog.FileName);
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
