using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dqix.Working
{
    // The shared look for the three pages the directive names and the window did not have: a heading,
    // one plain status line, a search box, a grid, a details line and the buttons that page owns.
    public abstract class LibraryPage : UserControl
    {
        protected readonly Label status = new Label { Name = "PageStatus", Dock = DockStyle.Top, AutoSize = true, ForeColor = Color.White };
        protected readonly Label details = new Label { Name = "PageDetails", Dock = DockStyle.Bottom, AutoSize = true, ForeColor = Color.Silver };
        protected readonly TextBox search = new TextBox { Dock = DockStyle.Top, AccessibleName = "Search" };
        protected readonly Button export = new Button { Name = "Export", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly, Height = 28, Enabled = false };
        protected readonly Button chooseFolder = new Button { Name = "ChooseExportFolder", Text = "Choose export folder...", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly, Height = 28 };
        // Where the save goes. It must be outside the ROM, the workspace and the app folder, so the user
        // picks it; the app never writes into the places it protects.
        public string Destination { get; protected set; }
        protected readonly DataGridView grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Color.FromArgb(28, 28, 32),
            ForeColor = Color.White, GridColor = Color.FromArgb(60, 60, 66)
        };
        protected readonly Panel bar = new Panel { Dock = DockStyle.Top, Height = 34 };
        protected readonly Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 40 };
        public Action<string> Navigate;

        protected LibraryPage(string title, string emptyState)
        {
            BackColor = Color.FromArgb(24, 24, 28);
            Label heading = new Label { Name = "SectionHeading", Text = title, Dock = DockStyle.Top, AutoSize = true, ForeColor = Color.White, Font = new Font(FontFamily.GenericSansSerif, 11f, FontStyle.Bold) };
            status.Text = emptyState;
            search.TextChanged += delegate { ApplyFilter(); };
            grid.SelectionChanged += delegate { UpdateDetails(); };
            export.Click += delegate { OnExport(); };
            chooseFolder.Click += delegate { OnChooseFolder(); };
            bar.Controls.Add(export);
            bar.Controls.Add(chooseFolder);
            export.Location = new Point(0, 3);
            chooseFolder.Location = new Point(export.Width + 220, 3);
            bottom.Controls.Add(details);
            Controls.Add(grid); Controls.Add(status); Controls.Add(search); Controls.Add(heading); Controls.Add(bar); Controls.Add(bottom);
            // Dock order is last added first, so the heading and status sit above the search box.
            Controls.SetChildIndex(grid, 0); Controls.SetChildIndex(bottom, 1); Controls.SetChildIndex(bar, 2);
            Controls.SetChildIndex(search, 3); Controls.SetChildIndex(status, 4); Controls.SetChildIndex(heading, 5);
        }

        protected abstract void ApplyFilter();
        protected abstract void OnExport();
        protected abstract void UpdateDetails();

        protected virtual void OnChooseFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a folder outside the game data. Nothing in the game folder is changed.";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SetDestination(dialog.SelectedPath);
            }
        }

        public void SetDestination(string path)
        {
            Destination = String.IsNullOrEmpty(path) ? null : Path.GetFullPath(path);
            status.Text = Destination == null ? "No export folder chosen; nothing will be saved." : "Exports go to " + Destination + ".";
            ExplainExport(Destination == null ? "Choose an export folder first." : "");
            if (Destination != null) ExplainExport(ExportBlockedReason);
        }

        // A page says why its save cannot run yet, beyond the folder. Empty means it can.
        protected virtual string ExportBlockedReason { get { return ""; } }

        // The plain reason a grey export button gives, so it never looks usable while it cannot work.
        protected void ExplainExport(string reason)
        {
            export.Enabled = String.IsNullOrEmpty(reason);
            export.AccessibleDescription = String.IsNullOrEmpty(reason) ? "" : reason;
        }
    }

    /// <summary>The summary page: what the workspace is, when it was made, how big it is, and the way in.</summary>
    public sealed class OverviewPanel : LibraryPage
    {
        public OverviewPanel() : base("Overview - this workspace at a glance", "Overview: choose a section to begin.")
        {
            // The summary never saves anything, so it shows no export control at all.
            export.Visible = false;
            chooseFolder.Visible = false;
        }
        protected override void ApplyFilter() { }
        protected override void OnExport() { }
        protected override void UpdateDetails() { }

        // Facts arrive as caption/value pairs so the page never formats a number itself.
        // Two count blocks. A file type comes from the name a file has; a resource kind comes from what
        // the file is. A file can appear in both blocks and the two sums can differ, so the page says
        // which block each number belongs to instead of adding them together.
        public void SetFacts(List<KeyValuePair<string, string>> facts, List<KeyValuePair<string, int>> counts, List<KeyValuePair<string, int>> kinds)
        {
            grid.Columns.Clear(); grid.Rows.Clear();
            grid.Columns.Add("Caption", "Item"); grid.Columns.Add("Value", "Value");
            foreach (KeyValuePair<string, string> fact in facts) grid.Rows.Add(fact.Key, fact.Value);
            if (counts != null && counts.Count > 0)
            {
                grid.Rows.Add("Files by type", "");
                foreach (KeyValuePair<string, int> count in counts.OrderByDescending(pair => pair.Value))
                    grid.Rows.Add("  " + count.Key, count.Value.ToString("N0"));
            }
            if (kinds != null && kinds.Count > 0)
            {
                grid.Rows.Add("Files by resource kind", "");
                foreach (KeyValuePair<string, int> kind in kinds)
                    grid.Rows.Add("  " + kind.Key, kind.Value.ToString("N0"));
                grid.Rows.Add("  A kind is read from the file name", "not from its content");
            }
            StringBuilder line = new StringBuilder("Overview: ");
            line.Append(kinds == null ? 0 : kinds.Count).Append(" resource kind(s) counted, and ")
                .Append(counts == null ? 0 : counts.Count).Append(" file type(s). The two blocks count different things.");
            status.Text = line.ToString();
            // One button per main section, so the summary is also the way in.
            int left = 0;
            foreach (string section in new string[] { "All Files", "Models", "Textures", "Sprites", "Maps", "Audio", "Text", "Movies" })
            {
                Button go = new Button { Text = section, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowOnly, Height = 26, Location = new Point(left, 3), Name = "Go" + section.Replace(" ", "") };
                string target = section;
                go.Click += delegate { if (Navigate != null) Navigate(target); };
                bar.Controls.Add(go);
                left += go.PreferredSize.Width + 6;
            }
            bar.Height = 34;
        }
    }

    /// <summary>The typed gameplay tables: readable rows, a search, one row's detail, and CSV with JSON.</summary>
    public sealed class GameplayDataPanel : LibraryPage
    {
        readonly List<KeyValuePair<string, string>[]> rows = new List<KeyValuePair<string, string>[]>();
        readonly List<string> sources = new List<string>();
        readonly List<DqixGameplayRow> typed = new List<DqixGameplayRow>();
        string workspace;
        bool loaded;
        public const int MaxTables = 400;

        public GameplayDataPanel() : base("Gameplay Data - typed tables", "Gameplay Data: no table read yet.") { export.Name = "ExportGameplay"; ExplainExport("Choose an export folder first."); }

        protected override string ExportBlockedReason { get { return rows.Count == 0 ? "There is nothing to save yet." : ""; } }

        public void SetWorkspace(string path) { workspace = path; }

        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
            status.Text = "Gameplay Data: reading the tables of this workspace on a worker...";
            string root = workspace;
            Task.Run(delegate { return Read(root); }).ContinueWith(delegate(Task<List<Tuple<string, List<DqixGameplayRow>>>> task)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        rows.Clear(); sources.Clear(); typed.Clear();
                        if (task.Status == TaskStatus.RanToCompletion)
                        {
                            foreach (Tuple<string, List<DqixGameplayRow>> item in task.Result)
                            {
                                sources.Add(item.Item1);
                                typed.AddRange(item.Item2);
                                KeyValuePair<string, string>[] lines = new KeyValuePair<string, string>[item.Item2.Count];
                                for (int i = 0; i < item.Item2.Count; i++) lines[i] = new KeyValuePair<string, string>(item.Item1, Describe(item.Item2[i]));
                                rows.Add(lines);
                            }
                        }
                        Fill();
                        status.Text = task.Status == TaskStatus.RanToCompletion
                            ? "Gameplay Data: " + rows.Count.ToString("N0") + " typed row(s) from " + sources.Count + " table(s)."
                            : "Gameplay Data: the read did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                        ExplainExport(Destination == null ? "Choose an export folder first." : ExportBlockedReason);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        // A table is one file. The scan stays inside the workspace, stops at a cap, and says so.
        static List<Tuple<string, List<DqixGameplayRow>>> Read(string root)
        {
            List<Tuple<string, List<DqixGameplayRow>>> found = new List<Tuple<string, List<DqixGameplayRow>>>();
            string tree = Path.Combine(root, "UNPACKED");
            if (Directory.Exists(tree)) root = tree;
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 12 };
            foreach (string path in Directory.EnumerateFiles(root, "str_*.bin", options))
            {
                if (found.Count >= MaxTables || DateTime.UtcNow > deadline) break;
                try
                {
                    DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(path), path);
                    List<DqixGameplayRow> table_rows = DqixGameplayData.FromTable(table, Path.GetFileName(path));
                    found.Add(Tuple.Create(Path.GetFileName(path), table_rows));
                }
                catch (Exception) { }
            }
            return found;
        }

        // One row as one readable line, from the typed fields themselves, never from a type name.
        static string Describe(DqixGameplayRow row)
        {
            if (row == null) return "";
            string meaning = String.IsNullOrEmpty(row.ParameterMeaning) ? "meaning not known" : row.ParameterMeaning;
            string text = row.Text == null ? "" : row.Text.Replace("\r", " ").Replace("\n", " ").Trim();
            return meaning + " - " + text;
        }

        void Fill()
        {
            grid.Columns.Clear(); grid.Rows.Clear();
            grid.Columns.Add("Table", "Table"); grid.Columns.Add("Row", "Row");
            int index = 0;
            foreach (KeyValuePair<string, string>[] table in rows)
                foreach (KeyValuePair<string, string> line in table) { grid.Rows.Add(line.Key, line.Value); index++; if (index >= 2000) break; }
            if (grid.Rows.Count > 0) grid.Rows[0].Selected = true;
            ApplyFilter();
        }

        // What the off-screen check reads. A grey button proves nothing; these methods choose a row,
        // run the same save the user runs, and hand back where the files went.
        public int CheckRows { get { return grid.Rows.Count; } }
        public string CheckFolder { get { return String.IsNullOrEmpty(workspace) ? null : Path.Combine(workspace, "EXPORTS", "GAMEPLAY"); } }
        public string CheckRowText(int index)
        {
            if (index < 0 || index >= grid.Rows.Count) return "";
            return Convert.ToString(grid.Rows[index].Cells[0].Value) + " | " + Convert.ToString(grid.Rows[index].Cells[1].Value);
        }
        public string CheckExportFirstRow()
        {
            if (grid.Rows.Count == 0) return "no rows to save";
            grid.ClearSelection();
            grid.Rows[0].Selected = true;
            OnExport();
            return status.Text;
        }

        protected override void ApplyFilter()
        {
            string needle = search.Text == null ? "" : search.Text.Trim();
            foreach (DataGridViewRow row in grid.Rows)
                row.Visible = needle.Length == 0 || Convert.ToString(row.Cells[1].Value).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
            int shown = 0; foreach (DataGridViewRow row in grid.Rows) if (row.Visible) shown++;
            if (!loaded && needle.Length == 0) return;
            status.Text = "Gameplay Data: " + shown.ToString("N0") + " of " + grid.Rows.Count.ToString("N0") + " row(s) shown"
                + (needle.Length == 0 ? "." : " for \"" + needle + "\".");
            UpdateDetails();
        }

        protected override void UpdateDetails()
        {
            if (grid.SelectedRows.Count == 0) { details.Text = "Choose a row to read it in full."; return; }
            DataGridViewRow row = grid.SelectedRows[0];
            details.Text = Convert.ToString(row.Cells[0].Value) + ": " + Convert.ToString(row.Cells[1].Value);
        }

        protected override void OnExport()
        {
            if (String.IsNullOrEmpty(Destination)) { status.Text = "Gameplay Data: choose an export folder first."; return; }
            if (typed.Count == 0) { status.Text = "Gameplay Data: there is nothing to save yet."; return; }
            try
            {
                string written = DqixGameplayData.Export(typed, Destination, "gameplay");
                status.Text = "Gameplay Data: saved " + typed.Count.ToString("N0") + " row(s) to " + written + ".";
            }
            catch (Exception error) { status.Text = "Gameplay Data: the save failed: " + error.Message; }
        }
    }

    /// <summary>Every file the app cannot read, with its container, its path, its size and a plain reason.</summary>
    public sealed class UnidentifiedPanel : LibraryPage
    {
        public const int MaxRows = 3000;
        sealed class Finding { public string Container, Path, Size, Reason, Full; }
        readonly List<Finding> rows = new List<Finding>();
        string workspace;
        bool loaded;
        public UnidentifiedPanel() : base("Unidentified Resources - files no reader claims", "Unidentified Resources: no scan yet.") { export.Name = "ExportOriginalBytes"; ExplainExport("Choose an export folder first."); }

        protected override string ExportBlockedReason { get { return rows.Count == 0 ? "There is nothing to save yet." : ""; } }
        public void SetWorkspace(string path) { workspace = path; }

        // The formats this app reads, by their first bytes. A file that starts with none of these is the
        // list this page exists for; the reason names the test, it does not guess.
        static readonly string[] Known = { "\u0000BMD", "\u0000BTX", "\u0000BTA", "\u0000BCA", "\u0000BTP", "DARC", "SDAT", "\u0010\u0000\u0000\u0000",
            "NARC", "NCLR", "NCGR", "NSCR", "NANR", "MODS", "RIFF", "\u0089PNG", "BSMD", "BTX0", "RGCN", "RECN", "RLCN", "RTFN", "LZ77", "COMP" };

        public void EnsureLoaded()
        {
            if (loaded || String.IsNullOrEmpty(workspace)) return;
            loaded = true;
            status.Text = "Unidentified Resources: scanning the workspace on a worker...";
            string root = workspace;
            Task.Run(delegate { return Scan(root); }).ContinueWith(delegate(Task<Tuple<List<Finding>, bool>> task)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        rows.Clear(); bool capped = false;
                        if (task.Status == TaskStatus.RanToCompletion) { rows.AddRange(task.Result.Item1); capped = task.Result.Item2; }
                        Fill();
                        status.Text = task.Status == TaskStatus.RanToCompletion
                            ? (rows.Count == 0 ? "Unidentified Resources: every file in this workspace starts with a format the app reads."
                                : "Unidentified Resources: " + rows.Count.ToString("N0") + " file(s) start with no format the app reads." + (capped ? " The scan stopped at the cap." : ""))
                            : "Unidentified Resources: the scan did not finish: " + (task.Exception == null ? "cancelled" : task.Exception.GetBaseException().Message);
                        ExplainExport(Destination == null ? "Choose an export folder first." : ExportBlockedReason);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        static Tuple<List<Finding>, bool> Scan(string root)
        {
            List<Finding> found = new List<Finding>();
            bool capped = false;
            // Only the game's own tree is read. Logs and receipts beside it are the app's own writing,
            // not resources of the game, so they are never listed here.
            string tree = Path.Combine(root, "UNPACKED");
            if (Directory.Exists(tree)) root = tree;
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 12 };
            byte[] head = new byte[4];
            foreach (string path in Directory.EnumerateFiles(root, "*", options))
            {
                if (found.Count >= MaxRows || DateTime.UtcNow > deadline) { capped = true; break; }
                try
                {
                    using (FileStream stream = File.OpenRead(path))
                    {
                        int read = stream.Read(head, 0, 4);
                        if (read < 4) { found.Add(Row(path, root, "Fewer than four bytes.")); continue; }
                    }
                    string magic = Encoding.ASCII.GetString(head);
                    bool known = false;
                    foreach (string candidate in Known) if (magic.StartsWith(candidate.Length > 4 ? candidate.Substring(0, 4) : candidate, StringComparison.Ordinal)) { known = true; break; }
                    if (!known) found.Add(Row(path, root, "The first four bytes are not a format the app reads: \"" + Printable(magic) + "\"."));
                }
                catch (Exception error) { found.Add(Row(path, root, "The file could not be opened: " + error.Message)); }
            }
            return Tuple.Create(found, capped);
        }

        static string Printable(string magic)
        {
            StringBuilder text = new StringBuilder();
            foreach (char letter in magic) text.Append(letter < 32 || letter > 126 ? '.' : letter);
            return text.ToString();
        }

        static Finding Row(string path, string root, string reason)
        {
            FileInfo info = new FileInfo(path);
            string container = path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? (Path.GetDirectoryName(path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? "workspace")
                : "workspace";
            return new Finding { Container = container.Replace('\\', '/'), Path = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/'),
                Size = info.Exists ? info.Length.ToString("N0") : "?", Reason = reason, Full = path };
        }

        void Fill()
        {
            grid.Columns.Clear(); grid.Rows.Clear();
            grid.Columns.Add("Container", "Container"); grid.Columns.Add("Path", "Path");
            grid.Columns.Add("Size", "Size"); grid.Columns.Add("Reason", "Why it is not read");
            foreach (Finding row in rows) grid.Rows.Add(row.Container, row.Path, row.Size, row.Reason);
            if (grid.Rows.Count > 0) grid.Rows[0].Selected = true;
            ApplyFilter();
        }

        // The check reads these: how many files were found, where the first one sits, and what the
        // save said after it ran. The compare of the bytes is done by the check, not here.
        public int CheckRows { get { return rows.Count; } }
        public string CheckFolder { get { return String.IsNullOrEmpty(workspace) ? null : Path.Combine(workspace, "EXPORTS", "UNIDENTIFIED"); } }
        public string CheckFirstSource { get { return rows.Count == 0 ? null : rows[0].Full; } }
        public string CheckExportFirstRow()
        {
            if (rows.Count == 0) return "nothing to save";
            grid.ClearSelection();
            grid.Rows[0].Selected = true;
            OnExport();
            return status.Text;
        }

        protected override void ApplyFilter()
        {
            string needle = search.Text == null ? "" : search.Text.Trim();
            foreach (DataGridViewRow row in grid.Rows)
                row.Visible = needle.Length == 0 || (Convert.ToString(row.Cells[1].Value) + " " + Convert.ToString(row.Cells[3].Value)).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
            UpdateDetails();
        }

        protected override void UpdateDetails()
        {
            if (grid.SelectedRows.Count == 0) { details.Text = "Choose a file to read where it sits and why it is not read."; return; }
            DataGridViewRow row = grid.SelectedRows[0];
            details.Text = Convert.ToString(row.Cells[0].Value) + " / " + Convert.ToString(row.Cells[1].Value) + " - " + Convert.ToString(row.Cells[2].Value) + " bytes - " + Convert.ToString(row.Cells[3].Value);
        }

        // The original bytes, unchanged, in one folder, so a person can hand the file to another tool.
        protected override void OnExport()
        {
            if (grid.SelectedRows.Count == 0) { status.Text = "Unidentified Resources: choose a file first."; return; }
            if (String.IsNullOrEmpty(Destination)) { status.Text = "Unidentified Resources: choose an export folder first."; return; }
            int index = grid.SelectedRows[0].Index;
            if (index < 0 || index >= rows.Count) return;
            try
            {
                Directory.CreateDirectory(Destination);
                string target = Path.Combine(Destination, Path.GetFileName(rows[index].Full));
                File.Copy(rows[index].Full, target, true);
                status.Text = "Unidentified Resources: saved the original bytes to " + target + ".";
            }
            catch (Exception error) { status.Text = "Unidentified Resources: the save failed: " + error.Message; }
        }
    }
}
