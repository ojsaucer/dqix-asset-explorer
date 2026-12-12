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
        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Name = "MovieList", AccessibleName = "Movies in this workspace" };
        readonly TextBox details = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White
        };
        readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft, Name = "MovieStatus" };
        readonly DqixMoviePlayer player = new DqixMoviePlayer { Dock = DockStyle.Fill };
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

            SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 220 };
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(details);
            Controls.Add(split);
            SplitContainer stage = new SplitContainer { Dock = DockStyle.Right, Orientation = Orientation.Vertical, SplitterDistance = 320, Width = 340 };
            stage.Panel1.Controls.Add(player);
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

        public void SetWorkspace(string root)
        {
            workspace = root;
            loaded = false;
        }

        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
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
            play.Enabled = stop.Enabled = export.Enabled = path != null;
            if (path == null) { details.Text = ""; return; }
            try
            {
                details.Text = path + Environment.NewLine + Environment.NewLine + DqixMovieTools.Describe(path);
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
            stop.Enabled = false;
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
