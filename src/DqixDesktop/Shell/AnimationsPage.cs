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
    /// Animations page: every native animation clip in the prepared workspace, its decoded summary,
    /// and a clip JSON export. The reading and the export go through the same
    /// DqixAnimationClipActions the Models tab and All Files use, so one reader serves every page.
    /// A file that is not a clip is named as a failure, never skipped silently.
    /// </summary>
    public sealed class AnimationsPage : UserControl
    {
        // A prepared workspace holds 16,567 animation files. The list is capped so the page opens
        // without walking the whole tree; the cap is shown, never hidden.
        public const int MaxClips = 6000;
        static readonly string[] Extensions = { ".nsbca", ".nsbta", ".nsbtp", ".nsbma" };

        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Name = "AnimationList" };
        readonly TextBox details = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White
        };
        readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft };
        readonly Button export = new Button { Text = "Export clip JSON...", AutoSize = true, Enabled = false, Name = "ExportAnimationClip" };
        readonly Button reload = new Button { Text = "Rescan", AutoSize = true, Name = "RescanAnimations" };
        readonly ComboBox filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Name = "AnimationKindFilter" };
        readonly List<ClipRow> rows = new List<ClipRow>();
        CancellationTokenSource loadCancellation;
        string workspace;
        bool loaded;

        sealed class ClipRow
        {
            public string Path;
            public string Kind;
            public override string ToString()
            {
                return Kind + "  " + System.IO.Path.GetFileName(Path) + "   " + System.IO.Path.GetDirectoryName(Path);
            }
        }

        public AnimationsPage()
        {
            Name = "AnimationsPage";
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

            SplitContainer split = new DqixThemedSplit { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(details);
            // A splitter distance larger than the control throws during layout, so it is set when the
            // page really has a width.
            split.SizeChanged += delegate
            {
                try { if (split.Width > 700) split.SplitterDistance = Math.Min(520, split.Width - 200); }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            };
            Controls.Add(split);
            Controls.Add(tools);
            Controls.Add(status);

            list.SelectedIndexChanged += delegate { ShowSelected(); };
            export.Click += delegate { Guarded(ExportSelected); };
            reload.Click += delegate { loaded = false; EnsureLoaded(); };
            status.Text = "Animations: open this page from the navigation to scan the prepared workspace.";
        }

        // The controls this page offers, named so a headless run can prove the set.
        public string ControlReport()
        {
            List<string> names = new List<string>();
            if (!String.IsNullOrEmpty(list.Name)) names.Add(list.Name);
            if (!String.IsNullOrEmpty(details.Name)) names.Add(details.Name);
            foreach (Control control in new Control[] { export, reload, filter, status })
                if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; ExportedBy=DqixAnimationClipActions";
        }
        public static readonly string[] RequiredControls = new string[]
        {
            "AnimationList", "ExportAnimationClip", "RescanAnimations", "AnimationKindFilter"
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

        /// <summary>Scans once, when the page is first shown, on a worker.</summary>
        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
            if (loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
            loadCancellation = new CancellationTokenSource();
            CancellationToken token = loadCancellation.Token;
            status.Text = "Animations: scanning " + workspace + " on a worker...";
            Task.Run(delegate { return Scan(workspace, token); }, token).ContinueWith(delegate(Task<ScanResult> task)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        rows.Clear();
                        bool capped = false;
                        if (task.Status == TaskStatus.RanToCompletion) { rows.AddRange(task.Result.Rows); capped = task.Result.Capped; }
                        FillList();
                        status.Text = task.Status == TaskStatus.RanToCompletion
                            ? Describe(rows) + (capped ? " The scan stopped at the cap; narrow it with the kind filter." : "")
                            : "Animations: the scan did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // A prepared workspace holds hundreds of thousands of files. The scan stays inside the ROM's
        // own unpacked tree and stops at a time and a file cap, both stated in the status line.
        sealed class ScanResult
        {
            public List<ClipRow> Rows = new List<ClipRow>();
            public bool Capped;
        }

        ScanResult Scan(string root, CancellationToken token)
        {
            ScanResult result = new ScanResult();
            List<ClipRow> found = result.Rows;
            string tree = Path.Combine(root, "UNPACKED");
            if (Directory.Exists(tree)) root = tree;
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            EnumerationOptions options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 12
            };
            foreach (string path in Directory.EnumerateFiles(root, "*", options))
            {
                if (token.IsCancellationRequested) break;
                if (found.Count >= MaxClips || DateTime.UtcNow > deadline) { result.Capped = true; break; }
                string kind = DqixAnimationClipActions.KindOf(path);
                if (kind == null) continue;
                found.Add(new ClipRow { Path = path, Kind = kind });
            }
            return result;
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

        void FillList()
        {
            string kind = filter.SelectedIndex <= 0 ? null : Extensions[filter.SelectedIndex - 1].TrimStart('.');
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (ClipRow row in rows)
                {
                    if (kind != null && row.Kind != kind) continue;
                    list.Items.Add(row);
                }
            }
            finally { list.EndUpdate(); }
            if (list.Items.Count > 0 && list.SelectedIndex < 0) list.SelectedIndex = 0;
            else if (list.Items.Count == 0) { details.Text = ""; export.Enabled = false; }
        }

        void ShowSelected()
        {
            ClipRow row = list.SelectedItem as ClipRow;
            if (row == null) { export.Enabled = false; return; }
            export.Enabled = true;
            try
            {
                string summary = DqixAnimationClipActions.Summary(row.Path);
                details.Text = row.Path + Environment.NewLine + Environment.NewLine
                    + (summary ?? "No reader for this clip kind.") + Environment.NewLine + Environment.NewLine
                    + "File bytes: " + new FileInfo(row.Path).Length;
                status.Text = "Animations: " + row.Kind + " read from " + row.Path;
            }
            catch (Exception error)
            {
                details.Text = row.Path + Environment.NewLine + Environment.NewLine + "Not readable: " + error.Message;
                status.Text = "Animations: this clip was refused: " + error.Message;
            }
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
            if (disposing && loadCancellation != null) { loadCancellation.Cancel(); loadCancellation.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
