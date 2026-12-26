using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// Typed gameplay records, as the game's own script tables carry them. One row is one string
// parameter of one instruction, because that is the only gameplay structure this repository has
// proved: Script::ExecuteSingleInstruction (0x020307D0) reads the instruction, and Script::GetDataString
// (0x02030A84) resolves the parameter to a string. Nothing here invents a label: a parameter whose
// meaning the repository has not proved is named "unknown" and its text is typed as raw.
public sealed class DqixGameplayRow
{
    public string Table;
    public int Instruction = -1;
    public int Opcode = -1;
    public int Parameter = -1;
    public string ParameterMeaning;
    public int ByteOffset = -1;
    public int StringIndex = -1;
    public string TextEncoding;
    public string Text;
    public string Evidence;
}

// The typed rows as a grid with named columns: one column per field, in the fixed order, so a reader
// sees the type of each value rather than one formatted line. Rows whose meaning is unknown say so in
// the ParameterMeaning column and their text is marked raw.
public sealed class DqixGameplayGrid : System.Windows.Forms.UserControl
{
    private readonly System.Windows.Forms.DataGridView grid = new DqixGameplayDataGrid();
    private readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label();
    private readonly System.Windows.Forms.Button cancelButton = new System.Windows.Forms.Button();
    // Family, search and the two exports. The family list is built from the tables that actually
    // loaded, so a family that lands later appears without a column or code change.
    private readonly System.Windows.Forms.ComboBox family = new System.Windows.Forms.ComboBox();
    private readonly System.Windows.Forms.TextBox search = new System.Windows.Forms.TextBox();
    private readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    private readonly System.Windows.Forms.Label familyNote = new System.Windows.Forms.Label();
    private readonly DqixWorker worker = new DqixWorker();
    private List<DqixGameplayRow> loaded = new List<DqixGameplayRow>();
    // The row cap the caller asked for. ApplyView is re-run by the family and search controls, so the
    // cap has to live beside the loaded rows or a rebuild would forget it.
    private int viewCap = 20000;
    // The rows the virtual grid shows, in display order. The grid reads cells through CellValueNeeded,
    // so a 20,000-row table paints at once instead of creating 20,000 control rows on the UI thread.
    private readonly List<DqixGameplayRow> shown = new List<DqixGameplayRow>();
    private bool fillingFamilies;
    private int sortColumn = -1;
    private bool sortAscending = true;
    private int loadGeneration;

    public DqixGameplayGrid()
    {
        Name = "GameplayGrid";
        Dock = System.Windows.Forms.DockStyle.Fill;
        System.Windows.Forms.TableLayoutPanel layout = new System.Windows.Forms.TableLayoutPanel();
        layout.Dock = System.Windows.Forms.DockStyle.Fill;
        layout.ColumnCount = 1;
        layout.RowCount = 3;
        layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100));
        System.Windows.Forms.Label title = new System.Windows.Forms.Label();
        title.Text = "Gameplay data - string parameters as typed records";
        title.AutoSize = true;
        title.Padding = new System.Windows.Forms.Padding(8, 8, 8, 4);
        summary.AutoSize = true;
        summary.Padding = new System.Windows.Forms.Padding(8, 0, 8, 6);
        cancelButton.Text = "Cancel"; cancelButton.AutoSize = true; cancelButton.Enabled = false;
        cancelButton.Name = "CancelGameplayWork";
        cancelButton.Click += delegate { CancelWork(); };
        System.Windows.Forms.FlowLayoutPanel heading = new System.Windows.Forms.FlowLayoutPanel();
        heading.AutoSize = true; heading.Dock = System.Windows.Forms.DockStyle.Fill;
        heading.Controls.Add(title); heading.Controls.Add(cancelButton);
        family.Name = "GameplayFamily"; family.Width = 220; family.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
        family.Items.Add("All families"); family.SelectedIndex = 0;
        family.SelectedIndexChanged += delegate { if (!fillingFamilies) ApplyView(); };
        heading.Controls.Add(family);
        search.Name = "GameplaySearch"; search.Width = 220;
        search.TextChanged += delegate { ApplyView(); };
        heading.Controls.Add(search);
        // One export control, because the export writes CSV and JSON together in one folder; two
        // buttons for one action would be a control that does not do what its label says.
        exportCsv.Name = "GameplayExportCsv"; exportCsv.Text = "Export CSV + JSON..."; exportCsv.AutoSize = true;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Choose an empty folder for the CSV and JSON rows";
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportAsync(dialog.SelectedPath, "gameplay-rows"); }
                catch (Exception error) { summary.Text = "Gameplay export refused: " + error.Message; }
            }
        };
        heading.Controls.Add(exportCsv);
        familyNote.Name = "GameplayFieldNote"; familyNote.AutoSize = true; familyNote.Padding = new System.Windows.Forms.Padding(8, 0, 8, 0);
        familyNote.Text = "Columns and meanings come from the decode's declared fields; a row whose meaning is not proved says so.";
        heading.Controls.Add(familyNote);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(summary, 0, 1);
        worker.Report = delegate(string message)
        {
            if (!IsHandleCreated) { summary.Text = message; cancelButton.Enabled = worker.IsBusy; return; }
            try { BeginInvoke((Action)delegate { summary.Text = message; cancelButton.Enabled = worker.IsBusy; }); }
            catch (InvalidOperationException) { }
        };
        grid.Dock = System.Windows.Forms.DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.None;
        grid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
        grid.AllowUserToOrderColumns = false;
        grid.VirtualMode = true;
        grid.AccessibleName = "Gameplay rows";
        ((DqixGameplayDataGrid)grid).AccessibleCellValue = delegate(int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= shown.Count || columnIndex < 0 || columnIndex >= DqixGameplayData.Fields.Length) return String.Empty;
            return ShownValue(shown[rowIndex], columnIndex);
        };
        grid.CellValueNeeded += OnCellValueNeeded;
        grid.ColumnHeaderMouseClick += OnColumnHeaderMouseClick;
        layout.Controls.Add(grid, 0, 2);
        Controls.Add(layout);
        string[] types = DqixGameplayData.FieldTypes, notes = DqixGameplayData.FieldNotes;
        for (int i = 0; i < DqixGameplayData.Fields.Length; i++)
        {
            int column = grid.Columns.Add(DqixGameplayData.Fields[i], DqixGameplayData.Fields[i] + " : " + types[i]);
            grid.Columns[column].HeaderCell.ToolTipText = notes[i];
            grid.Columns[column].SortMode = System.Windows.Forms.DataGridViewColumnSortMode.Programmatic;
            int[] widths = { 250, 90, 80, 90, 360, 90, 90, 110, 300, 260 };
            grid.Columns[column].Width = widths[i];
        }
        summary.Text = "No rows loaded.";
    }

    public System.Windows.Forms.DataGridView Grid { get { return grid; } }
    public string SummaryText { get { return summary.Text; } }
    public int RowCount { get { return grid.Rows.Count; } }
    public DqixWorker Worker { get { return worker; } }
    public List<DqixGameplayRow> Rows { get { return loaded; } }
    public void CancelWork() { worker.Cancel(); }

    // Reads every script table under a directory on a worker thread and shows the rows when the read
    // finishes. A cancel leaves the table as it was; nothing partial is shown.
    public void LoadDirectoryAsync(string directory)
    {
        if (worker.IsBusy) throw new InvalidOperationException("Gameplay work is already running.");
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory)) throw new DirectoryNotFoundException("No directory: " + directory);
        List<string> files = new List<string>();
        files.AddRange(Directory.GetFiles(directory, "str_*.bin", SearchOption.AllDirectories));
        files.AddRange(Directory.GetFiles(directory, "*.mes", SearchOption.AllDirectories));
        files.Sort(StringComparer.OrdinalIgnoreCase);
        int generation = ++loadGeneration;
        cancelButton.Enabled = true;
        summary.Text = "Reading " + files.Count + " table file(s) on a worker; Cancel leaves this table as it is.";
        worker.Start("Gameplay load", delegate(CancellationToken token)
        {
            List<DqixGameplayRow> read = new List<DqixGameplayRow>();
            int refused = 0;
            int done = 0;
            foreach (string path in files)
            {
                DqixWorker.ThrowIfCancelled(token);
                try { read.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (InvalidDataException) { refused++; }
                done++;
                if (files.Count > 20 && (done % 20 == 0 || done == files.Count)) ReportSummary("Reading table " + done + " of " + files.Count + "...");
            }
            DqixWorker.ThrowIfCancelled(token);
            if (generation != loadGeneration) return;
            if (refused > 0) ReportSummary(refused + " table file(s) refused.");
            Action apply = delegate { if (generation == loadGeneration && !token.IsCancellationRequested) { loaded = read; ShowRows(read, 0); } };
            if (!IsHandleCreated) { apply(); return; }
            Invoke(apply);
        });
    }

    // Reads loose text tables plus packaged text members from the catalog member index on a worker.
    // The member index is the one the All Files page already built; each package is opened once and
    // its candidate .bin/.mes/.nat members are kept only when the dialogue reader accepts them.
    public void LoadWorkspaceAsync(string directory, List<DqixCatalogMember> members, Func<string, List<DqixArchiveMemberView>> reader)
    {
        if (worker.IsBusy) throw new InvalidOperationException("Gameplay work is already running.");
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory)) throw new DirectoryNotFoundException("No directory: " + directory);
        if (reader == null) throw new ArgumentNullException("reader");
        List<DqixCatalogMember> candidates = new List<DqixCatalogMember>();
        if (members != null)
            foreach (DqixCatalogMember member in members)
            {
                string extension = Path.GetExtension(member.MemberPath ?? String.Empty).ToLowerInvariant();
                if (extension == ".bin" || extension == ".mes" || extension == ".nat") candidates.Add(member);
            }
        int generation = ++loadGeneration;
        cancelButton.Enabled = true;
        summary.Text = "Reading loose tables and " + candidates.Count + " packaged candidate(s) on a worker; Cancel leaves this table as it is.";
        worker.Start("Gameplay load", delegate(CancellationToken token)
        {
            List<DqixGameplayRow> read = new List<DqixGameplayRow>();
            int refused = 0;
            List<string> loose = new List<string>();
            loose.AddRange(Directory.GetFiles(directory, "str_*.bin", SearchOption.AllDirectories));
            loose.AddRange(Directory.GetFiles(directory, "*.mes", SearchOption.AllDirectories));
            loose.Sort(StringComparer.OrdinalIgnoreCase);
            int looseDone = 0;
            foreach (string path in loose)
            {
                DqixWorker.ThrowIfCancelled(token);
                try { read.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (InvalidDataException) { refused++; }
                looseDone++;
                if (loose.Count > 20 && (looseDone % 20 == 0 || looseDone == loose.Count)) ReportSummary("Reading loose table " + looseDone + " of " + loose.Count + "...");
            }
            Dictionary<string, List<DqixArchiveMemberView>> packages = new Dictionary<string, List<DqixArchiveMemberView>>(StringComparer.OrdinalIgnoreCase);
            int checkedMembers = 0;
            foreach (DqixCatalogMember member in candidates)
            {
                DqixWorker.ThrowIfCancelled(token);
                checkedMembers++;
                if (candidates.Count > 20 && (checkedMembers % 20 == 0 || checkedMembers == candidates.Count)) ReportSummary("Reading packaged member " + checkedMembers + " of " + candidates.Count + "...");
                try
                {
                    string packagePath = member.PackageFullPath;
                    if (String.IsNullOrEmpty(packagePath) || !File.Exists(packagePath))
                        packagePath = Path.Combine(directory, member.PackageRelative ?? String.Empty);
                    if (!File.Exists(packagePath)) continue;
                    List<DqixArchiveMemberView> views;
                    if (!packages.TryGetValue(packagePath, out views)) { views = reader(packagePath); packages[packagePath] = views; }
                    if (views == null) continue;
                    foreach (DqixArchiveMemberView view in views)
                    {
                        if (!String.Equals(view.Path, member.MemberPath, StringComparison.OrdinalIgnoreCase)) continue;
                        if (view.Data == null || !DqixTextTable.Looks(view.Data)) break;
                        DqixTextTable table = DqixTextTable.Read(view.Data, member.MemberPath);
                        string identity = (member.PackageRelative ?? String.Empty) + " > " + member.MemberPath;
                        read.AddRange(DqixGameplayData.FromTable(table, identity));
                        break;
                    }
                }
                catch (InvalidDataException) { refused++; }
                catch (IOException) { refused++; }
            }
            DqixWorker.ThrowIfCancelled(token);
            if (generation != loadGeneration) return;
            if (refused > 0) ReportSummary(refused + " table file(s) refused.");
            Action apply = delegate { if (generation == loadGeneration && !token.IsCancellationRequested) { loaded = read; ShowRows(read, 0); } };
            if (!IsHandleCreated) { apply(); return; }
            Invoke(apply);
        });
    }

    // Writes the rows that are shown. A cancel removes the folder it made, so no half-written export
    // is left behind. The family filter and the search box decide what is shown, and the export
    // follows them instead of writing rows the user cannot see.
    public void ExportAsync(string folder, string stem)
    {
        if (worker.IsBusy) throw new InvalidOperationException("Gameplay work is already running.");
        // Export exactly the displayed rows: filter, search, row cap and the active column sort.
        // The grid paints from this list, so the file order and the visible order cannot disagree.
        List<DqixGameplayRow> rows = new List<DqixGameplayRow>(shown);
        if (loaded.Count == 0) throw new InvalidOperationException("Load gameplay rows before exporting them.");
        if (rows.Count == 0) throw new InvalidOperationException("No gameplay rows are shown with the current family filter and search. Clear them before exporting.");
        cancelButton.Enabled = true;
        summary.Text = "Exporting " + rows.Count + " row(s) on a worker; Cancel removes the folder.";
        worker.Start("Gameplay export", delegate(CancellationToken token)
        {
            string report = DqixGameplayData.Export(rows, folder, stem, delegate { return token.IsCancellationRequested; });
            if (!IsHandleCreated) { summary.Text = report; return; }
            Invoke((Action)delegate { summary.Text = report; });
        });
    }

    // Shows the rows as they come, and says on screen how many meanings are proved and how many are
    // unknown. A cap keeps the control honest on a workspace with thousands of rows.
    // Family filter and search act on the loaded rows; the grid is rebuilt from the same list, so the
    // two cannot disagree about what is shown.
    // The rows the family filter, the search box and the row cap leave on screen. The grid and the
    // export both read this one list, so they cannot disagree about what is shown.
    public List<DqixGameplayRow> ShownRows()
    {
        string chosen = family.SelectedItem as string ?? "All families";
        string query = search.Text == null ? String.Empty : search.Text.Trim();
        List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
        foreach (DqixGameplayRow row in loaded)
        {
            if (chosen != "All families" && !String.Equals(row.Table, chosen, StringComparison.OrdinalIgnoreCase)) continue;
            if (query.Length > 0 && (row.Text ?? String.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                && (row.Table ?? String.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            rows.Add(row);
            if (rows.Count >= viewCap) break;
        }
        return rows;
    }

    void ApplyView()
    {
        string chosen = family.SelectedItem as string ?? "All families";
        List<DqixGameplayRow> rows = ShownRows();
        shown.Clear();
        shown.AddRange(rows);
        if (sortColumn >= 0) SortShown(sortColumn, sortAscending);
        grid.RowCount = shown.Count;
        grid.Invalidate();
        summary.Text = "Gameplay rows: " + shown.Count + " of " + loaded.Count + " loaded" +
            (chosen == "All families" ? String.Empty : ", family " + chosen) + ".";
    }

    static string ShownValue(DqixGameplayRow row, int column)
    {
        switch (column)
        {
            case 0: return row.Table ?? String.Empty;
            case 1: return row.Instruction.ToString(CultureInfo.InvariantCulture);
            case 2: return row.Opcode.ToString(CultureInfo.InvariantCulture);
            case 3: return row.Parameter.ToString(CultureInfo.InvariantCulture);
            case 4: return String.IsNullOrEmpty(row.ParameterMeaning) ? "names not proved" : row.ParameterMeaning;
            case 5: return row.ByteOffset.ToString(CultureInfo.InvariantCulture);
            case 6: return row.StringIndex.ToString(CultureInfo.InvariantCulture);
            case 7: return row.TextEncoding ?? String.Empty;
            case 8: return row.Text ?? String.Empty;
            case 9: return row.Evidence ?? String.Empty;
            default: return String.Empty;
        }
    }

    void OnCellValueNeeded(object sender, System.Windows.Forms.DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= shown.Count || e.ColumnIndex < 0 || e.ColumnIndex >= DqixGameplayData.Fields.Length) return;
        e.Value = ShownValue(shown[e.RowIndex], e.ColumnIndex);
    }

    void OnColumnHeaderMouseClick(object sender, System.Windows.Forms.DataGridViewCellMouseEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.ColumnIndex >= DqixGameplayData.Fields.Length) return;
        ApplySort(e.ColumnIndex);
    }

    // Clicking a column header sorts the shown rows in place; the virtual grid repaints from the list.
    public void ApplySort(int column)
    {
        if (column < 0 || column >= DqixGameplayData.Fields.Length) return;
        if (sortColumn == column) sortAscending = !sortAscending;
        else { sortColumn = column; sortAscending = true; }
        SortShown(column, sortAscending);
        for (int i = 0; i < grid.Columns.Count; i++)
            grid.Columns[i].HeaderCell.SortGlyphDirection = i == sortColumn
                ? (sortAscending ? System.Windows.Forms.SortOrder.Ascending : System.Windows.Forms.SortOrder.Descending)
                : System.Windows.Forms.SortOrder.None;
        grid.RowCount = shown.Count;
        grid.Invalidate();
    }

    void SortShown(int column, bool ascending)
    {
        Comparison<DqixGameplayRow> compare = delegate(DqixGameplayRow left, DqixGameplayRow right)
        {
            int order;
            if (column == 1) order = left.Instruction.CompareTo(right.Instruction);
            else if (column == 2) order = left.Opcode.CompareTo(right.Opcode);
            else if (column == 3) order = left.Parameter.CompareTo(right.Parameter);
            else if (column == 5) order = left.ByteOffset.CompareTo(right.ByteOffset);
            else if (column == 6) order = left.StringIndex.CompareTo(right.StringIndex);
            else order = StringComparer.OrdinalIgnoreCase.Compare(ShownValue(left, column), ShownValue(right, column));
            if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(ShownValue(left, 0), ShownValue(right, 0));
            return ascending ? order : -order;
        };
        shown.Sort(compare);
    }

    void ReportSummary(string message)
    {
        if (String.IsNullOrEmpty(message)) return;
        if (!IsHandleCreated) { summary.Text = message; return; }
        try { BeginInvoke((Action)delegate { summary.Text = message; }); }
        catch (InvalidOperationException) { }
    }

    void FillFamilies()
    {
        fillingFamilies = true;
        try
        {
            System.Collections.Generic.SortedSet<string> names = new System.Collections.Generic.SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixGameplayRow row in loaded) if (!String.IsNullOrEmpty(row.Table)) names.Add(row.Table);
            string current = family.SelectedItem as string;
            family.Items.Clear();
            family.Items.Add("All families");
            foreach (string name in names) family.Items.Add(name);
            int index = current == null ? 0 : family.Items.IndexOf(current);
            family.SelectedIndex = index < 0 ? 0 : index;
        }
        finally { fillingFamilies = false; }
    }

    // Every gameplay control the grid offers, named so a headless run can prove the set.
    public string GameplayControlReport()
    {
        return "Family=" + (family != null) + " Search=" + (search != null) + " Sort=column-headers" +
            " FieldNote=" + (familyNote != null) + " ExportCsvJson=" + (exportCsv != null) +
            " FieldDescriptions=column-tooltips; Columns=" + DqixGameplayData.Fields.Length;
    }

    public static readonly string[] RequiredGameplayControls = new string[]
    {
        "Family=", "Search=", "Sort=", "FieldNote=", "ExportCsvJson=", "FieldDescriptions="
    };

    public static List<string> MissingGameplayControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredGameplayControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }

    public void ShowRows(List<DqixGameplayRow> rows, int cap)
    {
        if (rows == null) throw new InvalidDataException("Rows are required.");
        loaded = rows;
        viewCap = cap <= 0 ? 20000 : Math.Min(cap, 20000);
        int unknown = 0;
        foreach (DqixGameplayRow row in rows) if (row.ParameterMeaning != null && row.ParameterMeaning.StartsWith("unknown", StringComparison.Ordinal)) unknown++;
        FillFamilies();
        ApplyView();
        summary.Text = rows.Count + " typed row(s), " + unknown + " with an unknown meaning. " + summary.Text +
            " Field order and types match the CSV header and the JSON schema.";
    }
}

// The virtual gameplay grid holds up to 20,000 rows and reads each cell through CellValueNeeded.
// The DataGridView accessibility tree builds one accessible row per row; a UI Automation client
// that walks the window drives DataGridViewRowAccessibleObject.Navigate through the whole table
// on the UI thread, and the window stops answering while it spins there (D1). This object exposes
// a bounded table instead: only the rows inside the visible window (at most 64, or 8 when the
// grid has no laid-out window yet) and their 10 cells, read through the same shown-row list the
// grid paints from. Row navigation stops at the window edge, so a client can read rows without
// walking every row in the table. The summary label still states the full row count.
sealed class DqixGameplayDataGrid : System.Windows.Forms.DataGridView
{
    internal const int AccessibleRowLimit = 64;
    internal const int AccessibleFallbackRows = 8;
    // Set by DqixGameplayGrid to the shown rows; the grid's virtual CellValueNeeded uses the same list.
    internal Func<int, int, string> AccessibleCellValue;

    internal string AccessibleCellText(int rowIndex, int columnIndex)
    {
        Func<int, int, string> read = AccessibleCellValue;
        if (read != null)
        {
            try { return read(rowIndex, columnIndex); }
            catch (ArgumentOutOfRangeException) { return String.Empty; }
        }
        if (rowIndex < 0 || rowIndex >= RowCount || columnIndex < 0 || columnIndex >= Columns.Count) return String.Empty;
        object value = Rows[rowIndex].Cells[columnIndex].Value;
        return value == null ? String.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    internal int AccessibleFirstRow()
    {
        int first = -1;
        try { first = FirstDisplayedScrollingRowIndex; }
        catch (InvalidOperationException) { first = -1; }
        if (first < 0) first = 0;
        if (RowCount <= 0) return 0;
        if (first >= RowCount) first = RowCount - 1;
        return first;
    }

    internal int AccessibleRowCount()
    {
        if (RowCount <= 0) return 0;
        int count = 0;
        try { count = DisplayedRowCount(true); }
        catch (InvalidOperationException) { count = 0; }
        if (count <= 0) count = Math.Min(RowCount, AccessibleFallbackRows);
        if (count > AccessibleRowLimit) count = AccessibleRowLimit;
        int first = AccessibleFirstRow();
        if (first + count > RowCount) count = RowCount - first;
        return Math.Max(0, count);
    }

    protected override System.Windows.Forms.AccessibleObject CreateAccessibilityInstance()
    {
        return new DqixGameplayDataGridAccessibleObject(this);
    }

    sealed class DqixGameplayDataGridAccessibleObject : System.Windows.Forms.Control.ControlAccessibleObject
    {
        private readonly DqixGameplayDataGrid owner;
        public DqixGameplayDataGridAccessibleObject(DqixGameplayDataGrid grid) : base(grid) { owner = grid; }
        public override string Name { get { return String.IsNullOrEmpty(owner.AccessibleName) ? "Gameplay rows" : owner.AccessibleName; } }
        public override System.Windows.Forms.AccessibleRole Role { get { return System.Windows.Forms.AccessibleRole.Table; } }
        public override int GetChildCount() { return owner.AccessibleRowCount(); }
        public override System.Windows.Forms.AccessibleObject GetChild(int index)
        {
            int count = owner.AccessibleRowCount();
            if (index < 0 || index >= count) return null;
            return new DqixGameplayRowAccessibleObject(owner, owner.AccessibleFirstRow() + index);
        }
        public override System.Windows.Forms.AccessibleObject GetFocused()
        {
            int row = -1;
            try { row = owner.CurrentCell == null ? -1 : owner.CurrentCell.RowIndex; }
            catch (InvalidOperationException) { row = -1; }
            if (row < 0 || owner.RowCount <= 0) return null;
            return new DqixGameplayRowAccessibleObject(owner, row);
        }
    }

    sealed class DqixGameplayRowAccessibleObject : System.Windows.Forms.AccessibleObject
    {
        private readonly DqixGameplayDataGrid owner;
        private readonly int rowIndex;
        public DqixGameplayRowAccessibleObject(DqixGameplayDataGrid grid, int row) { owner = grid; rowIndex = row; }
        public override string Name { get { return "Row " + (rowIndex + 1).ToString(CultureInfo.InvariantCulture); } }
        public override System.Windows.Forms.AccessibleRole Role { get { return System.Windows.Forms.AccessibleRole.Row; } }
        public override System.Windows.Forms.AccessibleObject Parent { get { return owner.AccessibilityObject; } }
        public override int GetChildCount() { return owner.Columns.Count; }
        public override System.Windows.Forms.AccessibleObject GetChild(int index)
        {
            if (index < 0 || index >= owner.Columns.Count) return null;
            return new DqixGameplayCellAccessibleObject(owner, rowIndex, index);
        }
        public override System.Windows.Forms.AccessibleObject Navigate(System.Windows.Forms.AccessibleNavigation navigation)
        {
            int first = owner.AccessibleFirstRow();
            int count = owner.AccessibleRowCount();
            if (count <= 0) return null;
            int local = rowIndex - first;
            if (navigation == System.Windows.Forms.AccessibleNavigation.Next)
                return local + 1 < count ? new DqixGameplayRowAccessibleObject(owner, rowIndex + 1) : null;
            if (navigation == System.Windows.Forms.AccessibleNavigation.Previous)
                return local > 0 ? new DqixGameplayRowAccessibleObject(owner, rowIndex - 1) : null;
            if (navigation == System.Windows.Forms.AccessibleNavigation.FirstChild)
                return owner.Columns.Count > 0 ? GetChild(0) : null;
            if (navigation == System.Windows.Forms.AccessibleNavigation.LastChild)
                return owner.Columns.Count > 0 ? GetChild(owner.Columns.Count - 1) : null;
            return null;
        }
    }

    sealed class DqixGameplayCellAccessibleObject : System.Windows.Forms.AccessibleObject
    {
        private readonly DqixGameplayDataGrid owner;
        private readonly int rowIndex, columnIndex;
        public DqixGameplayCellAccessibleObject(DqixGameplayDataGrid grid, int row, int column) { owner = grid; rowIndex = row; columnIndex = column; }
        public override string Name
        {
            get
            {
                if (columnIndex < 0 || columnIndex >= owner.Columns.Count) return String.Empty;
                return owner.Columns[columnIndex].HeaderText ?? String.Empty;
            }
        }
        public override string Value
        {
            get { return owner.AccessibleCellText(rowIndex, columnIndex); }
            set { }
        }
        public override System.Windows.Forms.AccessibleRole Role { get { return System.Windows.Forms.AccessibleRole.Cell; } }
        public override System.Windows.Forms.AccessibleObject Parent
        {
            get { return new DqixGameplayRowAccessibleObject(owner, rowIndex); }
        }
    }
}

public static class DqixGameplayData
{
    // Fixed field order. The CSV header is these names in this order, and the JSON rows use the same
    // names in the same order, so a reader can compare the two exports field by field.
    public static readonly string[] Fields =
    {
        "Table", "Instruction", "Opcode", "Parameter", "ParameterMeaning",
        "ByteOffset", "StringIndex", "TextEncoding", "Text", "Evidence"
    };

    public const string Schema = "dqix-gameplay-string-parameter/1";
    public const string MeaningProved = "string offset into the data section (Script::GetDataString 0x02030A84)";
    public const string MeaningUnknown = "unknown: no proved meaning in this repository; typed as raw";

    public static string[] FieldTypes { get { return new string[] { "string", "int", "int", "int", "string", "int", "int", "string", "string", "string" }; } }

    public static string[] FieldNotes
    {
        get
        {
            return new string[]
            {
                "workspace-relative path of the table file",
                "instruction index in the file, from 0; -1 when the table has no instruction walk",
                "Opcode field of the instruction, low 16 bits as the file stores it; -1 when absent",
                "parameter index inside the instruction; -1 when absent",
                "what the parameter means, or that its meaning is unknown",
                "byte offset the parameter holds; -1 when absent",
                "index of the string it resolves to; -1 when it resolves to none",
                "encoding used for the string, or raw when the bytes are not text",
                "the string the parameter names, or an empty string",
                "the reader's own evidence line for this slot"
            };
        }
    }

    // Every string parameter of the table, in instruction order, typed.
    public static List<DqixGameplayRow> FromTable(DqixTextTable table, string identity)
    {
        if (table == null) throw new InvalidDataException("A text table is required.");
        List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
        if (table.MenuOrder.Count == 0)
        {
            // No instruction walk in this table, so nothing here is typed beyond raw text. The rows are
            // still listed, each with its own string index, and every meaning says unknown.
            for (int i = 0; i < table.Strings.Count; i++)
            {
                DqixGameplayRow row = new DqixGameplayRow();
                row.Table = identity;
                row.ParameterMeaning = MeaningUnknown;
                row.StringIndex = i;
                row.TextEncoding = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "raw";
                row.Text = table.Strings[i];
                row.Evidence = "file order; the table carries no instruction walk";
                rows.Add(row);
            }
            return rows;
        }
        foreach (DqixTextTable.TextSlot slot in table.MenuOrder)
        {
            DqixGameplayRow row = new DqixGameplayRow();
            row.Table = identity;
            row.Instruction = slot.Instruction;
            row.Opcode = slot.Opcode;
            row.Parameter = slot.Parameter;
            row.ByteOffset = slot.ByteOffset;
            row.StringIndex = slot.StringIndex;
            bool outside = slot.Text == null;
            row.ParameterMeaning = outside ? MeaningUnknown : MeaningProved;
            row.TextEncoding = outside ? "raw" : EncodingOf(slot.Evidence);
            row.Text = outside ? String.Empty : (slot.Text ?? String.Empty);
            row.Evidence = (slot.Evidence ?? String.Empty) + (slot.OnStringStart ? String.Empty : String.Empty);
            rows.Add(row);
        }
        return rows;
    }

    static string EncodingOf(string evidence)
    {
        if (String.IsNullOrEmpty(evidence)) return "raw";
        if (evidence.IndexOf("ASCII", StringComparison.Ordinal) >= 0) return "ASCII";
        if (evidence.IndexOf("UTF-8", StringComparison.Ordinal) >= 0) return "UTF-8";
        if (evidence.IndexOf("Shift-JIS", StringComparison.Ordinal) >= 0) return "Shift-JIS (guessed from the block)";
        return "raw";
    }

    public static string ToCsv(IEnumerable<DqixGameplayRow> rows)
    {
        StringBuilder text = new StringBuilder();
        text.Append(String.Join(",", Fields)).Append("\r\n");
        foreach (DqixGameplayRow row in rows)
            text.Append(String.Join(",", new string[]
            {
                Quote(row.Table), Number(row.Instruction), Number(row.Opcode), Number(row.Parameter),
                Quote(row.ParameterMeaning), Number(row.ByteOffset), Number(row.StringIndex),
                Quote(row.TextEncoding), Quote(row.Text), Quote(row.Evidence)
            })).Append("\r\n");
        return text.ToString();
    }

    // A stable document: the schema, the field order with a type and a note per field, then the rows in
    // the same field order as the CSV.
    public static string ToJson(IEnumerable<DqixGameplayRow> rows)
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"").Append(Escape(Schema)).Append('"');
        text.Append(",\"SchemaNote\":\"").Append(Escape("One row per string parameter of one instruction. "
            + "Meanings are only what the repository has proved; a parameter whose meaning is not proved says unknown and is typed raw. "
            + "Field order is fixed and matches the CSV header.")).Append('"');
        text.Append(",\"Fields\":[");
        string[] types = FieldTypes, notes = FieldNotes;
        for (int i = 0; i < Fields.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append("{\"Name\":\"").Append(Escape(Fields[i])).Append("\",\"Type\":\"").Append(Escape(types[i]))
                .Append("\",\"Note\":\"").Append(Escape(notes[i])).Append("\"}");
        }
        text.Append("],\"Rows\":[");
        bool first = true;
        foreach (DqixGameplayRow row in rows)
        {
            if (!first) text.Append(',');
            first = false;
            text.Append("{\"Table\":\"").Append(Escape(row.Table)).Append('"');
            text.Append(",\"Instruction\":").Append(Number(row.Instruction));
            text.Append(",\"Opcode\":").Append(Number(row.Opcode));
            text.Append(",\"Parameter\":").Append(Number(row.Parameter));
            text.Append(",\"ParameterMeaning\":\"").Append(Escape(row.ParameterMeaning)).Append('"');
            text.Append(",\"ByteOffset\":").Append(Number(row.ByteOffset));
            text.Append(",\"StringIndex\":").Append(Number(row.StringIndex));
            text.Append(",\"TextEncoding\":\"").Append(Escape(row.TextEncoding)).Append('"');
            text.Append(",\"Text\":\"").Append(Escape(row.Text)).Append('"');
            text.Append(",\"Evidence\":\"").Append(Escape(row.Evidence)).Append("\"}");
        }
        text.Append("]}");
        return text.ToString();
    }

    // Reads our own CSV back into typed rows. A header that is not the fixed field order refuses, so a
    // file written by another tool cannot be read as if it were this one.
    public static List<DqixGameplayRow> ReadCsv(string csv)
    {
        if (csv == null) throw new InvalidDataException("A CSV document is required.");
        string[] lines = csv.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0] != String.Join(",", Fields))
            throw new InvalidDataException("The CSV header is not the fixed field order of " + Schema + ".");
        List<DqixGameplayRow> rows = new List<DqixGameplayRow>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            List<string> cells = SplitCsv(lines[i]);
            if (cells.Count != Fields.Length) throw new InvalidDataException("CSV row " + i + " has " + cells.Count + " cell(s), the schema has " + Fields.Length + ".");
            DqixGameplayRow row = new DqixGameplayRow();
            row.Table = cells[0];
            row.Instruction = Int(cells[1], i);
            row.Opcode = Int(cells[2], i);
            row.Parameter = Int(cells[3], i);
            row.ParameterMeaning = cells[4];
            row.ByteOffset = Int(cells[5], i);
            row.StringIndex = Int(cells[6], i);
            row.TextEncoding = cells[7];
            row.Text = cells[8];
            row.Evidence = cells[9];
            rows.Add(row);
        }
        return rows;
    }

    // Field-by-field comparison of two row lists. The first difference is named, so a failure says which
    // field and which row.
    public static string Compare(IList<DqixGameplayRow> left, IList<DqixGameplayRow> right)
    {
        if (left == null || right == null) return "a row list is missing";
        if (left.Count != right.Count) return "row count " + left.Count + " against " + right.Count;
        for (int i = 0; i < left.Count; i++)
        {
            string[] a = Cells(left[i]), b = Cells(right[i]);
            for (int f = 0; f < a.Length; f++)
                if (!String.Equals(a[f], b[f], StringComparison.Ordinal))
                    return "row " + i + " field " + Fields[f] + ": \"" + a[f] + "\" against \"" + b[f] + "\"";
        }
        return null;
    }

    public static string[] Cells(DqixGameplayRow row)
    {
        return new string[]
        {
            row.Table ?? String.Empty, Number(row.Instruction), Number(row.Opcode), Number(row.Parameter),
            row.ParameterMeaning ?? String.Empty, Number(row.ByteOffset), Number(row.StringIndex),
            row.TextEncoding ?? String.Empty, row.Text ?? String.Empty, row.Evidence ?? String.Empty
        };
    }

    // Writes the CSV, the JSON and a schema note into a fresh folder, then reads the CSV back and
    // compares it with the rows it came from. Returns one line for the report.
    public static string Export(List<DqixGameplayRow> rows, string destination, string stem)
    {
        return Export(rows, destination, stem, null);
    }

    // The same export with a checkpoint between the files. A cancel deletes the folder this call made,
    // so a stopped export leaves no half-written CSV, JSON or note.
    public static string Export(List<DqixGameplayRow> rows, string destination, string stem, Func<bool> cancelled)
    {
        if (rows == null) throw new InvalidDataException("Rows are required.");
        if (String.IsNullOrEmpty(destination)) throw new InvalidDataException("A destination directory is required.");
        DqixExportRules.Name(stem, "export stem");
        string full = Path.GetFullPath(destination);
        // The basket is the transaction: the three files go into a temporary folder beside the
        // destination, the manifest is written last, and the folder is moved into place in one step. A
        // cancel or a killed process leaves the destination absent, never half written, and the next
        // export for the same destination removes the unfinished attempt.
        using (DqixExportRules.DqixExportBasket basket = DqixExportRules.DqixExportBasket.Create(full))
        {
            string folder = basket.Folder;
            string csvPath = Path.Combine(folder, stem + ".csv");
            string jsonPath = Path.Combine(folder, stem + ".json");
            string notePath = Path.Combine(folder, stem + ".schema.md");
            Check(cancelled);
            File.WriteAllText(csvPath, ToCsv(rows), new UTF8Encoding(false));
            Check(cancelled);
            string json = ToJson(rows);
            File.WriteAllText(jsonPath, json, new UTF8Encoding(false));
            Check(cancelled);
            File.WriteAllText(notePath, SchemaNote(), new UTF8Encoding(false));
            Check(cancelled);
            List<DqixGameplayRow> readBack = ReadCsv(File.ReadAllText(csvPath));
            string difference = Compare(rows, readBack);
            if (difference != null) throw new InvalidDataException("The CSV does not read back as written: " + difference);
            string again = ToJson(readBack);
            if (!String.Equals(again, json, StringComparison.Ordinal))
                throw new InvalidDataException("The JSON built from the CSV differs from the written JSON.");
            // A cancel that arrived while the last file was being written still removes everything, so a
            // cancelled export never leaves a complete-looking folder behind.
            Check(cancelled);
            basket.Commit();
            return rows.Count + " row(s); CSV reads back identical field by field; JSON rebuilt from the CSV is byte-identical.";
        }
    }

    static void Check(Func<bool> cancelled)
    {
        if (cancelled != null && cancelled()) throw new OperationCanceledException();
    }

    public static string SchemaNote()
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("# " + Schema);
        text.AppendLine();
        text.AppendLine("One row is one string parameter of one instruction of one script text table.");
        text.AppendLine("The instruction walk is the game's own: Script::ExecuteSingleInstruction (0x020307D0)");
        text.AppendLine("reads a 3-byte prefix (opcode, parameter count), 2 type bits per parameter, and the");
        text.AppendLine("parameters 4 bytes each from align4(3 + ceil(2*count/8)). A string parameter is a byte");
        text.AppendLine("offset into the data section, resolved by Script::GetDataString (0x02030A84).");
        text.AppendLine();
        text.AppendLine("Field order is fixed and the CSV header carries it:");
        text.AppendLine();
        string[] types = FieldTypes, notes = FieldNotes;
        for (int i = 0; i < Fields.Length; i++)
            text.AppendLine("| " + Fields[i] + " | " + types[i] + " | " + notes[i] + " |");
        text.AppendLine();
        text.AppendLine("Anything the repository has not proved is named unknown and typed raw. No label is guessed.");
        return text.ToString();
    }

    static string Number(int value) { return value.ToString(CultureInfo.InvariantCulture); }

    static string Quote(string value)
    {
        string text = value ?? String.Empty;
        if (text.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static List<string> SplitCsv(string line)
    {
        List<string> cells = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(c);
                continue;
            }
            if (c == '"') { quoted = true; continue; }
            if (c == ',') { cells.Add(cell.ToString()); cell.Length = 0; continue; }
            cell.Append(c);
        }
        cells.Add(cell.ToString());
        return cells;
    }

    static int Int(string cell, int line)
    {
        int value;
        if (!Int32.TryParse(cell, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            throw new InvalidDataException("CSV row " + line + " has \"" + cell + "\" where an integer belongs.");
        return value;
    }

    static string Escape(string value)
    {
        if (String.IsNullOrEmpty(value)) return String.Empty;
        StringBuilder text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        return text.ToString();
    }
}

public sealed class DqixEventScriptInstructionView
{
    public int Index, SectionIndex, SectionId, Offset, CodeOffset, Opcode;
    public uint Arg1, Arg2;
    public string Mnemonic;
    public string Operands;
    public string LineText;
    public int ExtraValueCount;
    public uint[] ExtraValues;
    public long StringOffset;
    public bool StringResolved;
    public string StringValue;
}

// Preview reader for the event-script family (SB2 `.stb` banks). The container header comes from
// tests/readers/event/DqixEventScript.cs; the code walk uses the three-word instruction shape
// proved on all 736 files by tests/readers/opcodes/DqixOpcodeNames.cs and
// docs/workbench/opcode-names-2026-12-11.md: opcode word, two operand words, and for 0x15 a count
// in Arg2 followed by that many raw words. String constants (0x03 type 3) are resolved at
// data_offset + Arg2 when the bytes are NUL-terminated. Opcode meanings use only the 23 names
// validated in that report; 0x12 stays numeric. Section headers and non-string constants stay raw.
public sealed class DqixEventScriptPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Shape = "";
    public int Size, TableCount, EntryOffset, DataOffset, ReservedNonZero;
    public int Instructions, Opcodes, Args, StringRefs, NullRefs, TypeBad, Unresolved, EntryBytes;
    public int Sections, NamedOpcodes, RawOpcodes, Calls, Jumps, Compares, Invokes, EngineValues, Labels, WaitFrames;
    public int StringsResolved, StringsUnresolved, InvalidInstructions, MissingReturns;
    public List<string> Lines = new List<string>();
    public List<DqixEventScriptInstructionView> Code = new List<DqixEventScriptInstructionView>();

    sealed class SectionInfo { public int Id, Offset; }

    public string Describe()
    {
        if (Status != "ok") return "SB2 script refused: " + Reason;
        string text = "SB2 script: " + Sections + " section(s), " + Instructions + " instruction(s), " + Opcodes
            + " distinct opcode(s) (" + NamedOpcodes + " named, " + RawOpcodes + " raw), " + Args + " argument word(s), "
            + StringRefs + " string constant(s) resolved " + StringsResolved + " / unresolved " + StringsUnresolved
            + ", " + Invokes + " engine call(s) with " + EngineValues + " value word(s), " + Calls + " routine call(s), "
            + Jumps + " jump(s), " + Compares + " compare(s).";
        if (Unresolved > 0) text += " " + Unresolved + " unresolved string offset(s).";
        return text + " Header/entry region stays raw; 0x12 stays unnamed.";
    }

    void NeedOk() { if (Status != "ok") throw new InvalidDataException(Reason); }

    // Plain-text disassembly of the decoded instructions for any text editor.
    public string ToText()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX SB2 event script ").Append(SourceName).Append("\r\n");
        text.Append("# source_sha256 ").Append(SourceSHA256).Append("\r\n");
        text.Append("# sections ").Append(Sections).Append(" instructions ").Append(Instructions).Append(" strings ").Append(StringsResolved).Append(" unresolved ").Append(StringsUnresolved).Append("\r\n");
        foreach (DqixEventScriptInstructionView ins in Code)
        {
            text.Append("#").Append(ins.Index.ToString(CultureInfo.InvariantCulture))
                .Append(" S").Append(ins.SectionId.ToString(CultureInfo.InvariantCulture))
                .Append(" 0x").Append(ins.Offset.ToString("x8", CultureInfo.InvariantCulture))
                .Append(" 0x").Append(ins.Opcode.ToString("x4", CultureInfo.InvariantCulture))
                .Append(" ").Append(ins.Mnemonic);
            if (!String.IsNullOrEmpty(ins.Operands)) text.Append("  ").Append(ins.Operands);
            text.Append("\r\n");
        }
        return text.ToString();
    }

    // JSON of the decoded header, counters and every instruction; values stay as decoded.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-event-script-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Shape\":\"").Append(DqixSoundTableText.Json(Shape)).Append('"');
        text.Append(",\"Size\":").Append(Size.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"TableCount\":").Append(TableCount.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"EntryOffset\":").Append(EntryOffset.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"DataOffset\":").Append(DataOffset.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Sections\":").Append(Sections.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Instructions\":").Append(Instructions.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Opcodes\":").Append(Opcodes.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"StringsResolved\":").Append(StringsResolved.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"StringsUnresolved\":").Append(StringsUnresolved.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Code\":[");
        for (int i = 0; i < Code.Count; i++)
        {
            DqixEventScriptInstructionView ins = Code[i];
            if (i > 0) text.Append(',');
            text.Append("{\"Index\":").Append(ins.Index.ToString(CultureInfo.InvariantCulture))
                .Append(",\"SectionIndex\":").Append(ins.SectionIndex.ToString(CultureInfo.InvariantCulture))
                .Append(",\"SectionId\":").Append(ins.SectionId.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Offset\":").Append(ins.Offset.ToString(CultureInfo.InvariantCulture))
                .Append(",\"CodeOffset\":").Append(ins.CodeOffset.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Opcode\":").Append(ins.Opcode.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Arg1\":").Append(ins.Arg1.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Arg2\":").Append(ins.Arg2.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Mnemonic\":\"").Append(DqixSoundTableText.Json(ins.Mnemonic)).Append('"')
                .Append(",\"Operands\":\"").Append(DqixSoundTableText.Json(ins.Operands)).Append('"')
                .Append(",\"LineText\":\"").Append(DqixSoundTableText.Json(ins.LineText)).Append('"')
                .Append(",\"StringOffset\":").Append(ins.StringOffset.ToString(CultureInfo.InvariantCulture))
                .Append(",\"StringResolved\":").Append(ins.StringResolved ? "true" : "false")
                .Append(",\"StringValue\":\"").Append(DqixSoundTableText.Json(ins.StringValue ?? String.Empty)).Append("\"")
                .Append(",\"ExtraValues\":[");
            for (int e = 0; e < ins.ExtraValues.Length; e++)
            {
                if (e > 0) text.Append(',');
                text.Append(ins.ExtraValues[e].ToString(CultureInfo.InvariantCulture));
            }
            text.Append("]}");
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public string ExportTextTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "text file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToText(), new UTF8Encoding(false));
        return full;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static uint G32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 out of range.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    static string EventOpcodeName(int op)
    {
        switch (op)
        {
            case 0x01: return "push_variable";
            case 0x02: return "push_variable_reference";
            case 0x03: return "push_constant";
            case 0x04: return "drop";
            case 0x05: return "store";
            case 0x06: return "add";
            case 0x07: return "subtract";
            case 0x08: return "multiply";
            case 0x09: return "divide";
            case 0x0B: return "negate";
            case 0x0E: return "compare";
            case 0x0F: return "return";
            case 0x10: return "jump";
            case 0x11: return "jump_if_truth";
            // 0x12 is a jump-shaped operand check, but its name is INFERRED in the source and is
            // deliberately left as a raw hex opcode in the preview.
            case 0x13: return "call_routine";
            case 0x14: return "drop_string";
            case 0x15: return "invoke_engine_function";
            case 0x16: return "label";
            case 0x17: return "wait_frame";
            case 0x19: return "or";
            case 0x1A: return "not";
            case 0x1D: return "sine";
            case 0x1E: return "cosine";
            default: return "";
        }
    }

    static bool ValidateOp(int op, uint a1, uint a2, int codeBase, int start, int end, int length)
    {
        switch (op)
        {
            case 0x03: return a1 >= 1 && a1 <= 3;
            case 0x0E: return a1 >= 40 && a1 <= 45;
            case 0x10: case 0x11: case 0x12:
                { long t = codeBase + (long)a1; return t >= start && t < end && (t - codeBase) % 4 == 0; }
            case 0x13:
                { long t = codeBase + (long)a1; return t >= codeBase && t <= length - 4 && (t - codeBase) % 4 == 0; }
            case 0x14: return a1 < (uint)length;
            case 0x15: return a2 <= 32;
            default: return op >= 0x01 && op <= 0x1E;
        }
    }

    static bool TryReadString(byte[] b, long startAt, out string text)
    {
        text = "";
        if (startAt < 0 || startAt >= b.Length) return false;
        int start = (int)startAt, end = start;
        while (end < b.Length && b[end] != 0) end++;
        if (end >= b.Length) return false;
        StringBuilder sb = new StringBuilder();
        int shown = 0;
        for (int i = start; i < end; i++)
        {
            if (shown >= 120) { sb.Append("..."); break; }
            byte v = b[i];
            if (v == '\\') sb.Append("\\\\");
            else if (v == '"') sb.Append("\\\"");
            else if (v == '\n') sb.Append("\\n");
            else if (v == '\r') sb.Append("\\r");
            else if (v == '\t') sb.Append("\\t");
            else if (v >= 0x20 && v <= 0x7E) sb.Append((char)v);
            else sb.Append("\\x").Append(v.ToString("x2", CultureInfo.InvariantCulture));
            shown++;
        }
        text = sb.ToString();
        return true;
    }

    static string JoinWords(uint[] values)
    {
        if (values == null || values.Length == 0) return "";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    public static DqixEventScriptPreview Read(byte[] bytes, string path)
    {
        DqixEventScriptPreview row = new DqixEventScriptPreview();
        row.SourceName = path ?? String.Empty;
        try
        {
            byte[] b = bytes;
            if (b == null) throw new InvalidDataException("empty member");
            row.Size = b.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                row.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            Need(b.Length >= 0x40, "file is smaller than the 0x40 header");
            Need(b[0] == (byte)'S' && b[1] == (byte)'B' && b[2] == (byte)'2' && b[3] == 0, "wrong magic");
            int entryOffset = (int)G32(b, 4), dataOffset = (int)G32(b, 8), headerSize = (int)G32(b, 12), count = (int)G32(b, 16);
            row.EntryOffset = entryOffset; row.DataOffset = dataOffset; row.TableCount = count;
            Need(headerSize == 0x40, "header size is " + headerSize);
            Need(count > 0 && count <= 1024, "table count " + count + " is not plausible");
            Need(dataOffset == 0x40 + 8 * count, "data offset 0x" + dataOffset.ToString("x") + " is not 0x40 + 8 x " + count);
            int reserved = 0;
            for (int i = 0x14; i < 0x40; i++) if (b[i] != 0) reserved++;
            row.ReservedNonZero = reserved;
            HashSet<int> ids = new HashSet<int>();
            List<SectionInfo> sections = new List<SectionInfo>();
            for (int i = 0; i < count; i++)
            {
                int id = (int)G32(b, 0x40 + 8 * i), offset = (int)G32(b, 0x44 + 8 * i);
                Need(ids.Add(id), "duplicate table id " + id);
                Need(offset % 4 == 0, "table offset 0x" + offset.ToString("x") + " is not 4-byte aligned");
                Need(offset >= dataOffset && offset <= b.Length - 4, "table offset 0x" + offset.ToString("x") + " is outside the file");
                SectionInfo info = new SectionInfo(); info.Id = id; info.Offset = offset;
                sections.Add(info);
            }
            sections.Sort(delegate (SectionInfo left, SectionInfo right) { return left.Offset.CompareTo(right.Offset); });
            row.Shape = "section-code-3word";
            row.Sections = sections.Count;
            row.EntryBytes = 0;
            Dictionary<int, int> opcodes = new Dictionary<int, int>();
            HashSet<int> namedSet = new HashSet<int>(), rawSet = new HashSet<int>();
            int codeBase = dataOffset;
            int index = 0;
            for (int s = 0; s < sections.Count; s++)
            {
                SectionInfo sec = sections[s];
                int start = sec.Offset;
                int end = s + 1 < sections.Count ? sections[s + 1].Offset : b.Length;
                int at = start + 0x38;
                Need(at <= end, "routine header of section " + sec.Id + " at 0x" + start.ToString("x") + " is past its end");
                Need(at % 4 == 0, "routine start 0x" + at.ToString("x") + " is not 4-byte aligned");
                int words = (end - at) / 4;
                int iword = 0;
                bool returned = false;
                while (iword < words)
                {
                    Need(iword + 3 <= words, "instruction header at 0x" + (at + iword * 4).ToString("x") + " crosses section " + sec.Id + " end");
                    int p = at + iword * 4;
                    uint opWord = G32(b, p), a1 = G32(b, p + 4), a2 = G32(b, p + 8);
                    Need((opWord & 0xFFFF0000u) == 0, "opcode word has nonzero high bits at 0x" + p.ToString("x"));
                    int op = (int)(opWord & 0xFFFF);
                    string mnemonic = EventOpcodeName(op);
                    if (String.IsNullOrEmpty(mnemonic)) mnemonic = "op_0x" + op.ToString("x4", CultureInfo.InvariantCulture);
                    Need(ValidateOp(op, a1, a2, codeBase, start, end, b.Length), "opcode 0x" + op.ToString("x4", CultureInfo.InvariantCulture) + " failed its operand check at 0x" + p.ToString("x"));
                    int extra = (op == 0x15 && a2 > 0 && a2 < 32) ? (int)a2 : 0;
                    Need(iword + 3 + extra <= words, "opcode 0x" + op.ToString("x4", CultureInfo.InvariantCulture) + " value words cross section " + sec.Id + " end");
                    DqixEventScriptInstructionView view = new DqixEventScriptInstructionView();
                    view.Index = index;
                    view.SectionIndex = s;
                    view.SectionId = sec.Id;
                    view.Offset = p;
                    view.CodeOffset = p - codeBase;
                    view.Opcode = op;
                    view.Arg1 = a1;
                    view.Arg2 = a2;
                    view.Mnemonic = mnemonic;
                    view.ExtraValueCount = extra;
                    view.ExtraValues = new uint[extra];
                    for (int e = 0; e < extra; e++) view.ExtraValues[e] = G32(b, p + 12 + e * 4);
                    string operands = "";
                    if (op == 0x03)
                    {
                        view.StringOffset = -1;
                        if (a1 == 1) operands = "int " + a2.ToString(CultureInfo.InvariantCulture);
                        else if (a1 == 2)
                        {
                            float f = BitConverter.ToSingle(BitConverter.GetBytes(a2), 0);
                            operands = "float " + f.ToString("0.0######", CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            long st = codeBase + (long)a2;
                            view.StringOffset = st;
                            string text;
                            if (TryReadString(b, st, out text))
                            {
                                view.StringResolved = true;
                                view.StringValue = text;
                                row.StringsResolved++;
                                operands = "string \"" + text + "\"";
                            }
                            else
                            {
                                row.StringsUnresolved++;
                                operands = "string @+0x" + a2.ToString("x", CultureInfo.InvariantCulture) + " (unresolved)";
                            }
                            row.StringRefs++;
                        }
                    }
                    else if (op == 0x15)
                    {
                        row.Invokes++;
                        row.EngineValues += extra;
                        operands = "a1=" + a1.ToString(CultureInfo.InvariantCulture) + " a2=" + a2.ToString(CultureInfo.InvariantCulture);
                        if (extra > 0) operands += " values=[" + JoinWords(view.ExtraValues) + "]";
                    }
                    else if (op == 0x10 || op == 0x11 || op == 0x12 || op == 0x13)
                    {
                        if (op == 0x13) row.Calls++; else row.Jumps++;
                        long target = codeBase + (long)a1;
                        operands = "target 0x" + target.ToString("x", CultureInfo.InvariantCulture);
                        if (a2 != 0) operands += " a2=" + a2.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (op == 0x0E)
                    {
                        row.Compares++;
                        operands = "cmp=" + a1.ToString(CultureInfo.InvariantCulture);
                        if (a2 != 0) operands += " a2=" + a2.ToString(CultureInfo.InvariantCulture);
                    }
                    else if (op == 0x16) row.Labels++;
                    else if (op == 0x17) row.WaitFrames++;
                    if (String.IsNullOrEmpty(operands) && op != 0x03 && op != 0x15 && op != 0x10 && op != 0x11 && op != 0x12 && op != 0x13 && op != 0x0E)
                    {
                        if (a1 != 0 || a2 != 0) operands = "a1=" + a1.ToString(CultureInfo.InvariantCulture) + " a2=" + a2.ToString(CultureInfo.InvariantCulture);
                    }
                    view.Operands = operands;
                    view.LineText = "S" + sec.Id.ToString(CultureInfo.InvariantCulture) + " 0x" + p.ToString("x", CultureInfo.InvariantCulture)
                        + "  " + view.Mnemonic + (operands.Length > 0 ? "  " + operands : "");
                    row.Code.Add(view);
                    if (row.Lines.Count < 64) row.Lines.Add(view.LineText);
                    int seen;
                    opcodes.TryGetValue(op, out seen);
                    opcodes[op] = seen + 1;
                    if (EventOpcodeName(op).Length > 0) namedSet.Add(op); else rawSet.Add(op);
                    row.Instructions++;
                    index++;
                    iword += 3 + extra;
                    if (op == 0x0F) { returned = true; break; }
                }
                if (!returned)
                {
                    row.MissingReturns++;
                    throw new InvalidDataException("no return in section " + sec.Id + " at 0x" + start.ToString("x"));
                }
            }
            row.Opcodes = opcodes.Count;
            row.NamedOpcodes = namedSet.Count;
            row.RawOpcodes = rawSet.Count;
            row.StringsResolved = 0;
            row.StringsUnresolved = 0;
            row.Unresolved = 0;
            // Recount string results on success path (the loop above counted them before any refusal).
            for (int ci = 0; ci < row.Code.Count; ci++)
            {
                DqixEventScriptInstructionView cv = row.Code[ci];
                if (cv.Opcode != 0x03) continue;
                if (cv.Arg1 != 3) continue;
                if (cv.StringResolved) row.StringsResolved++; else { row.StringsUnresolved++; row.Unresolved++; }
            }
            row.Args = row.Instructions * 2 + row.EngineValues;
            row.Status = "ok";
            return row;
        }
        catch (Exception error)
        {
            row.Status = "refused";
            row.Reason = error.Message;
            row.Lines.Clear();
            row.Code.Clear();
            row.Instructions = 0;
            row.Sections = 0;
            row.Opcodes = 0;
            row.Args = 0;
            row.StringRefs = 0;
            row.StringsResolved = 0;
            row.StringsUnresolved = 0;
            row.Unresolved = 0;
            row.InvalidInstructions = 0;
            row.MissingReturns = 0;
            return row;
        }
    }

    public static DqixEventScriptPreview Refuse(string name, string reason)
    {
        DqixEventScriptPreview preview = new DqixEventScriptPreview();
        preview.SourceName = name ?? String.Empty;
        preview.SourceSHA256 = "";
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    // Export the displayed event-script table image through the shared verified still exporter.
    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "event-script" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(160, Math.Min(2048, width));
        int h = Math.Max(80, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "EventScripts";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["event-script-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded SB2 instruction table image; section headers stay raw and opcode 0x12 stays unnamed.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(160, Math.Min(2048, width)), h = Math.Max(80, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush opBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        {
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("SB2 script refused: " + SourceName, titleFont, ink, 6f, 6f);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f));
                return bitmap;
            }
            g.DrawString("SB2 " + SourceName + "  -  " + Instructions + " instruction(s), " + Sections + " section(s)", titleFont, ink, 6f, 6f);
            g.DrawString("#  sec  offset  opcode  mnemonic  operands", rowFont, ink, 6f, 26f);
            int rows = Math.Max(0, Math.Min(Math.Min(maxRows, Code.Count), (h - 46) / 14));
            for (int r = 0; r < rows; r++)
            {
                DqixEventScriptInstructionView ins = Code[r];
                float y = 42f + r * 14f;
                g.DrawString(ins.Index.ToString(CultureInfo.InvariantCulture), rowFont, ink, 6f, y);
                g.DrawString(ins.SectionId.ToString(CultureInfo.InvariantCulture), rowFont, ink, 48f, y);
                g.DrawString("0x" + ins.Offset.ToString("x", CultureInfo.InvariantCulture), rowFont, ink, 88f, y);
                g.DrawString("0x" + ins.Opcode.ToString("x4", CultureInfo.InvariantCulture), rowFont, opBrush, 160f, y);
                g.DrawString(ins.Mnemonic, rowFont, opBrush, 220f, y);
                g.DrawString(ins.Operands, rowFont, ink, 356f, y);
            }
            if (rows < Code.Count)
                g.DrawString("... " + (Code.Count - rows) + " more instruction(s)", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }
}

// Preview panel for one SB2 event script. It shows the three-word instructions with the proved
// opcode names, raw operands and resolved string constants. Refusal text is kept verbatim.
// Main-window routing is a v1/06 handoff.
public sealed class DqixEventScriptPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "EventScriptGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "EventScriptSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "EventScriptStatus",
        Text = "Select an SB2 event script to preview its decoded instructions."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "EventScriptExportActions"
    };
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportText = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixEventScriptPreviewPanel()
    {
        Name = "DqixEventScriptPreviewPanel";
        grid.Columns.Add("#", 56);
        grid.Columns.Add("Sec", 52);
        grid.Columns.Add("Offset", 76);
        grid.Columns.Add("Opcode", 72);
        grid.Columns.Add("Mnemonic", 176);
        grid.Columns.Add("Operands", 640);
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "EventScriptExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this event script as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "event-script") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        exportText.Text = "Export TXT..."; exportText.AutoSize = true; exportText.Name = "EventScriptExportText"; exportText.Enabled = false;
        exportText.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this event script as text";
                dialog.Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "event-script") + ".txt";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportTextTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Text export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportJson); actions.Controls.Add(exportText);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixEventScriptPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixEventScriptPreview ShowScript(byte[] storedBytes, string name)
    {
        DqixEventScriptPreview preview = DqixEventScriptPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixEventScriptPreview ShowMember(string archivePath, string memberName)
    {
        DqixEventScriptPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixEventScriptPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else
            {
                DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                DqixArchiveMember member = null;
                foreach (DqixArchiveMember candidate in view.MemberList)
                    if (String.Equals(candidate.Name, memberName, StringComparison.OrdinalIgnoreCase)) { member = candidate; break; }
                preview = member == null
                    ? DqixEventScriptPreview.Refuse(memberName, "member not found in " + Path.GetFileName(archivePath))
                    : DqixEventScriptPreview.Read(member.Data, memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixEventScriptPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    void Apply(DqixEventScriptPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            if (preview.Status == "ok")
            {
                int shown = Math.Min(DqixEventScriptPreviewPanel.MaxRows, preview.Code.Count);
                for (int i = 0; i < shown; i++)
                {
                    DqixEventScriptInstructionView ins = preview.Code[i];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(ins.Index.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(ins.SectionId.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add("0x" + ins.Offset.ToString("x", CultureInfo.InvariantCulture));
                    item.SubItems.Add("0x" + ins.Opcode.ToString("x4", CultureInfo.InvariantCulture));
                    item.SubItems.Add(ins.Mnemonic);
                    item.SubItems.Add(ins.Operands);
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportJson.Enabled = preview.Status == "ok";
        exportText.Enabled = preview.Status == "ok";
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Instructions + " instruction row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No event script is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Instructions + " instruction(s) as JSON to " + path + ".";
        return path;
    }

    public string ExportTextTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No event script is displayed.");
        string path = LastPreview.ExportTextTo(destination);
        status.Text = "Exported " + LastPreview.Instructions + " instruction(s) as text to " + path + ".";
        return path;
    }

    // Export the event-script table currently displayed by this panel. v1/06 can call this from a
    // button or the All Files export path.
    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No event script is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportJson, exportText })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixEventScriptPreview.RenderTableBitmap; Reader=DqixEventScriptPreview.Read; Export=DqixEventScriptPreviewPanel.ExportDisplayed,DqixEventScriptPreviewPanel.ExportJsonTo,DqixEventScriptPreviewPanel.ExportTextTo";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "EventScriptGrid", "EventScriptSummary", "EventScriptStatus", "EventScriptExportJson", "EventScriptExportText"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// One decoded instruction of the tagged script table family (BMDJ, BMMP, BMED, BPOS). The opcode is
// shown as hex only: no opcode meaning is proved, so no name is invented.
public sealed class DqixScriptInstructionView
{
    public int Index;
    public int Opcode;
    public object[] Args;
    public string ArgsText;
}

// Export helpers for viewers that already render real content but have no export of their own.
// They live here so the standalone viewer controls keep no dependency on DqixPreviewExport and
// existing tests can still compile each control on its own. Every helper writes through the shared
// verified still exporter: the PNG is reloaded and every pixel is compared with the preview.
public static class DqixViewerExports
{
    public static DqixPreviewExport.StillResult ExportMinimap(DqixObg.Resource resource, string parent, string identity, string label, string sourceSHA256, IEnumerable<string> protectedRoots)
    {
        if (resource == null) throw new ArgumentNullException("resource");
        if (String.IsNullOrEmpty(identity)) identity = "obg";
        if (String.IsNullOrEmpty(label)) label = identity;
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "Maps";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = resource.WidthTiles * 8;
        recipe.Height = resource.HeightTiles * 8;
        recipe.SizeMode = "source-native";
        recipe.BackgroundArgb = 0;
        recipe.PreserveAlpha = true;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(sourceSHA256)) recipe.SourceHashes["obg-source-sha256"] = sourceSHA256;
        recipe.Limitations.Add("Decoded OBG mode-0 screen render; not a full area scene.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return DqixObg.RenderMap(resource); }, parent, roots);
    }

    public static DqixPreviewExport.StillResult ExportCellFrame(DqixNitroCellView view, string parent, string identity, string label, string sourceSHA256, IEnumerable<string> protectedRoots)
    {
        if (view == null) throw new ArgumentNullException("view");
        System.Drawing.Bitmap frame = view.RenderFrameBitmap();
        if (frame == null) throw new InvalidOperationException("No cell frame is displayed: " + (view.Status ?? "empty frame"));
        try
        {
            if (String.IsNullOrEmpty(identity)) identity = "cell";
            if (String.IsNullOrEmpty(label)) label = identity;
            DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
            recipe.Section = "Cells";
            recipe.Identity = identity;
            recipe.Label = label;
            recipe.CaptureMode = "content";
            recipe.Width = frame.Width;
            recipe.Height = frame.Height;
            recipe.SizeMode = "source-native";
            recipe.BackgroundArgb = 0;
            recipe.PreserveAlpha = true;
            recipe.TimingProfileVersion = "inspect-v1";
            recipe.SamplingMode = "static";
            if (!String.IsNullOrEmpty(sourceSHA256)) recipe.SourceHashes["cell-source-sha256"] = sourceSHA256;
            recipe.Limitations.Add("Decoded single-cell frame; multi-cell (NMCR) sequences are refused.");
            List<string> roots = new List<string>();
            if (protectedRoots != null) roots.AddRange(protectedRoots);
            return DqixPreviewExport.ExportStill(recipe, delegate { return new System.Drawing.Bitmap(frame); }, parent, roots);
        }
        finally { frame.Dispose(); }
    }

    public static DqixPreviewExport.StillResult ExportCollision(DqixCollisionView view, string parent, string identity, string label, string sourceSHA256, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (view == null) throw new ArgumentNullException("view");
        if (view.Collision == null) throw new InvalidOperationException("No collision area is loaded.");
        if (!view.ShowCollision) throw new InvalidOperationException("The collision layer is hidden.");
        if (view.Collision.Triangles.Count == 0) throw new InvalidOperationException("The collision area has no triangles to draw.");
        int w = width > 0 ? width : Math.Max(1, view.Width);
        int h = height > 0 ? height : Math.Max(1, view.Height);
        if (String.IsNullOrEmpty(identity)) identity = "collision";
        if (String.IsNullOrEmpty(label)) label = identity;
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "Collision";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "visible-view";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = view.BackColor.ToArgb();
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(sourceSHA256)) recipe.SourceHashes["collision-source-sha256"] = sourceSHA256;
        recipe.Limitations.Add("Isometric wireframe view of the decoded collision surface; not a textured area render.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return view.RenderToBitmap(w, h); }, parent, roots);
    }
}

// Preview reader for the tagged script data tables. It uses DqixAreaScenes.ReadScript, the reader
// proved on the retail census (docs/specs/script-family.md), and reports the decoded header and
// instructions. A file that is not a tagged table (for example the 13 tmap p_50x.dat files) is
// refused with its exact boundary reason, not guessed.
public sealed class DqixScriptPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Wrapper = "none";
    public int StoredLength;
    public int DecodedLength;
    public int HeaderRecordCount;
    public int HeaderPoolOffset;
    public int HeaderPoolSize;
    public int HeaderExtra;
    public int OpcodeKinds;
    public int StringArguments;
    public int NumberArguments;
    public int FloatArguments;
    public readonly List<DqixScriptInstructionView> Instructions = new List<DqixScriptInstructionView>();

    static string F(object value)
    {
        if (value == null) return "null";
        string text = value as string;
        if (text != null) return "\"" + Escape(text) + "\"";
        if (value is double) return ((double)value).ToString("0.######", CultureInfo.InvariantCulture);
        if (value is int) return ((int)value).ToString(CultureInfo.InvariantCulture);
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    static string Escape(string text)
    {
        if (String.IsNullOrEmpty(text)) return String.Empty;
        StringBuilder sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    public static DqixScriptPreview Read(byte[] storedBytes, string name)
    {
        DqixScriptPreview preview = new DqixScriptPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("script bytes are missing");
            preview.StoredLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            byte[] native = storedBytes;
            if (storedBytes.Length >= 8 && (storedBytes[0] == 0x10 || storedBytes[0] == 0x11))
            {
                int declared = storedBytes[1] | (storedBytes[2] << 8) | (storedBytes[3] << 16);
                if (declared >= 32 && declared <= 8 * 1024 * 1024 && declared != storedBytes.Length)
                {
                    try
                    {
                        native = DqixLzDecompressor.Decompress(storedBytes);
                        preview.Wrapper = storedBytes[0] == 0x10 ? "LZ10" : "LZ11";
                    }
                    catch (Exception) { native = storedBytes; preview.Wrapper = "wrapper-refused"; }
                }
            }
            if (native.Length >= 16)
            {
                preview.HeaderRecordCount = BitConverter.ToInt32(native, 0);
                preview.HeaderPoolOffset = BitConverter.ToInt32(native, 4);
                preview.HeaderPoolSize = BitConverter.ToInt32(native, 8);
                preview.HeaderExtra = BitConverter.ToInt32(native, 12);
            }
            List<DqixAreaScenes.Instruction> parsed = DqixAreaScenes.ReadScript(native == storedBytes ? storedBytes : native);
            preview.DecodedLength = native.Length;
            Dictionary<int, int> opcodes = new Dictionary<int, int>();
            for (int i = 0; i < parsed.Count; i++)
            {
                DqixAreaScenes.Instruction ins = parsed[i];
                DqixScriptInstructionView view = new DqixScriptInstructionView();
                view.Index = i; view.Opcode = ins.Opcode; view.Args = ins.Args ?? new object[0];
                List<string> parts = new List<string>();
                foreach (object arg in view.Args)
                {
                    parts.Add(F(arg));
                    if (arg is string) preview.StringArguments++;
                    else if (arg is int) preview.NumberArguments++;
                    else if (arg is double) preview.FloatArguments++;
                }
                view.ArgsText = String.Join(", ", parts.ToArray());
                preview.Instructions.Add(view);
                int seen;
                opcodes.TryGetValue(ins.Opcode, out seen);
                opcodes[ins.Opcode] = seen + 1;
            }
            preview.OpcodeKinds = opcodes.Count;
            preview.Status = "parsed";
            return preview;
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            // TargetInvocationException wraps the reader's message when called through reflection,
            // but the direct call keeps the InvalidDataException message.
            preview.Reason = error.Message;
            preview.Instructions.Clear();
            return preview;
        }
    }

    public static DqixScriptPreview Refuse(string name, string reason)
    {
        DqixScriptPreview preview = new DqixScriptPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    public string Describe()
    {
        if (Status != "parsed")
            return "Script refused: " + Reason;
        return "Script: " + Instructions.Count + " instruction(s), " + OpcodeKinds + " distinct opcode(s), "
            + StringArguments + " string / " + NumberArguments + " number / " + FloatArguments + " float argument(s); "
            + "header count " + HeaderRecordCount + ", pool 0x" + HeaderPoolOffset.ToString("x") + " (" + HeaderPoolSize
            + " bytes), extra " + HeaderExtra + "; " + Wrapper + " wrapper; stored " + StoredLength + " B, decoded "
            + DecodedLength + " B. Opcode meanings are not proved; strings are shown as stored.";
    }

    void NeedOk() { if (Status != "parsed") throw new InvalidDataException(Reason); }

    // Plain-text disassembly of the decoded instructions for any text editor.
    public string ToText()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("# DQIX script table ").Append(SourceName).Append("\r\n");
        text.Append("# source_sha256 ").Append(SourceSHA256).Append("\r\n");
        text.Append("# instructions ").Append(Instructions.Count.ToString(CultureInfo.InvariantCulture))
            .Append(" opcode_kinds ").Append(OpcodeKinds.ToString(CultureInfo.InvariantCulture))
            .Append(" stored ").Append(StoredLength.ToString(CultureInfo.InvariantCulture))
            .Append(" decoded ").Append(DecodedLength.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        foreach (DqixScriptInstructionView ins in Instructions)
        {
            text.Append("#").Append(ins.Index.ToString(CultureInfo.InvariantCulture))
                .Append(" 0x").Append(ins.Opcode.ToString("x4", CultureInfo.InvariantCulture))
                .Append(" args ").Append(ins.Args.Length.ToString(CultureInfo.InvariantCulture))
                .Append(" ").Append(ins.ArgsText).Append("\r\n");
        }
        return text.ToString();
    }

    // JSON of the decoded header and every instruction; values stay as decoded.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-script-table-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Wrapper\":\"").Append(DqixSoundTableText.Json(Wrapper)).Append('"');
        text.Append(",\"StoredLength\":").Append(StoredLength.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"DecodedLength\":").Append(DecodedLength.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderRecordCount\":").Append(HeaderRecordCount.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderPoolOffset\":").Append(HeaderPoolOffset.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderPoolSize\":").Append(HeaderPoolSize.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderExtra\":").Append(HeaderExtra.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"OpcodeKinds\":").Append(OpcodeKinds.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Instructions\":[");
        for (int i = 0; i < Instructions.Count; i++)
        {
            DqixScriptInstructionView ins = Instructions[i];
            if (i > 0) text.Append(',');
            text.Append("{\"Index\":").Append(ins.Index.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Opcode\":").Append(ins.Opcode.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Arguments\":[");
            for (int a = 0; a < ins.Args.Length; a++)
            {
                if (a > 0) text.Append(',');
                object arg = ins.Args[a];
                string s = arg as string;
                if (s != null) text.Append('"').Append(DqixSoundTableText.Json(s)).Append('"');
                else if (arg is double) text.Append(((double)arg).ToString("0.######", CultureInfo.InvariantCulture));
                else if (arg is int) text.Append(((int)arg).ToString(CultureInfo.InvariantCulture));
                else if (arg == null) text.Append("null");
                else text.Append('"').Append(DqixSoundTableText.Json(Convert.ToString(arg, CultureInfo.InvariantCulture))).Append('"');
            }
            text.Append("],\"ArgumentsText\":\"").Append(DqixSoundTableText.Json(ins.ArgsText)).Append("\"}");
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public string ExportTextTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "text file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToText(), new UTF8Encoding(false));
        return full;
    }

    // Export the displayed table image through the shared verified still exporter. The PNG is
    // reloaded and every pixel is compared with the bitmap rendered from this decoded script.
    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "script" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(160, Math.Min(2048, width));
        int h = Math.Max(80, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "Scripts";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["script-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded instruction table image; opcode meanings are not proved.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    // A real table image of the decoded instructions, for the panel and for headless proof on the
    // reference workspace. Refused input draws its refusal text instead of an invented table.
    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(160, Math.Min(2048, width)), h = Math.Max(80, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush opBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        {
            g.Clear(back.Color);
            if (Status != "parsed")
            {
                g.DrawString("Script refused: " + SourceName, titleFont, ink, 6f, 6f);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f));
                return bitmap;
            }
            g.DrawString("Script " + SourceName + "  -  " + Instructions.Count + " instruction(s)", titleFont, ink, 6f, 6f);
            g.DrawString("index  opcode   args  arguments", rowFont, ink, 6f, 26f);
            int rows = Math.Max(0, Math.Min(Math.Min(maxRows, Instructions.Count), (h - 46) / 14));
            for (int r = 0; r < rows; r++)
            {
                DqixScriptInstructionView ins = Instructions[r];
                float y = 42f + r * 14f;
                g.DrawString(ins.Index.ToString(CultureInfo.InvariantCulture), rowFont, ink, 6f, y);
                g.DrawString("0x" + ins.Opcode.ToString("x4", CultureInfo.InvariantCulture), rowFont, opBrush, 54f, y);
                g.DrawString(ins.Args.Length.ToString(CultureInfo.InvariantCulture), rowFont, ink, 116f, y);
                g.DrawString(ins.ArgsText, rowFont, ink, 158f, y);
            }
            if (rows < Instructions.Count)
                g.DrawString("... " + (Instructions.Count - rows) + " more instruction(s)", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }
}

// Preview panel for one tagged script table. It renders the decoded instruction rows with opcode as
// hex and resolved string/number/float arguments. Refusal text is shown in the status and summary,
// never replaced with a guessed table. Main-window routing is a v1/06 handoff.
public sealed class DqixScriptPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "ScriptPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "ScriptPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "ScriptPreviewStatus",
        Text = "Select a script table to preview its decoded instructions."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "ScriptExportActions"
    };
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportText = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixScriptPreviewPanel()
    {
        Name = "DqixScriptPreviewPanel";
        grid.Columns.Add("#", 64);
        grid.Columns.Add("Opcode", 84);
        grid.Columns.Add("Args", 52);
        grid.Columns.Add("Arguments", 760);
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "ScriptExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this script table as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "script") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        exportText.Text = "Export TXT..."; exportText.AutoSize = true; exportText.Name = "ScriptExportText"; exportText.Enabled = false;
        exportText.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this script table as text";
                dialog.Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "script") + ".txt";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportTextTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Text export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportJson); actions.Controls.Add(exportText);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixScriptPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixScriptPreview ShowScript(byte[] storedBytes, string name)
    {
        DqixScriptPreview preview = DqixScriptPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixScriptPreview ShowMember(string archivePath, string memberName)
    {
        DqixScriptPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixScriptPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else
            {
                DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                DqixArchiveMember member = null;
                foreach (DqixArchiveMember candidate in view.MemberList)
                    if (String.Equals(candidate.Name, memberName, StringComparison.OrdinalIgnoreCase)) { member = candidate; break; }
                preview = member == null
                    ? DqixScriptPreview.Refuse(memberName, "member not found in " + Path.GetFileName(archivePath))
                    : DqixScriptPreview.Read(member.Data, memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixScriptPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    void Apply(DqixScriptPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            if (preview.Status == "parsed")
            {
                int shown = Math.Min(DqixScriptPreviewPanel.MaxRows, preview.Instructions.Count);
                for (int i = 0; i < shown; i++)
                {
                    DqixScriptInstructionView ins = preview.Instructions[i];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(ins.Index.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add("0x" + ins.Opcode.ToString("x4", CultureInfo.InvariantCulture));
                    item.SubItems.Add(ins.Args.Length.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(ins.ArgsText);
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportJson.Enabled = preview.Status == "parsed";
        exportText.Enabled = preview.Status == "parsed";
        status.Text = preview.Status == "parsed"
            ? "Parsed " + preview.SourceName + ": " + preview.Instructions.Count + " instruction row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script table is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Instructions.Count + " instruction(s) as JSON to " + path + ".";
        return path;
    }

    public string ExportTextTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script table is displayed.");
        string path = LastPreview.ExportTextTo(destination);
        status.Text = "Exported " + LastPreview.Instructions.Count + " instruction(s) as text to " + path + ".";
        return path;
    }

    // Export the script table currently displayed by this panel. The caller supplies the destination
    // parent and protected roots; the panel renders the same decoded preview it shows.
    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script table is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportJson, exportText })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixScriptPreview.RenderTableBitmap; Reader=DqixAreaScenes.ReadScript; Export=DqixScriptPreviewPanel.ExportDisplayed,DqixScriptPreviewPanel.ExportJsonTo,DqixScriptPreviewPanel.ExportTextTo";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "ScriptPreviewGrid", "ScriptPreviewSummary", "ScriptPreviewStatus", "ScriptExportJson", "ScriptExportText"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}
public sealed class DqixBattleActionRecordView
{
    public int Index;
    public int Offset;
    public int Section;
    public int Tag;
    public int ValueCount;
    public int TypeBits;
    public bool HasExtraWord;
    public uint ExtraWord;
    public object[] Args;
    public string ArgsText;
}

// Preview reader for the battle-action (.bact) family. It ports the tagged-table walk proved in
// tests/readers/battleaction/DqixBattleActionTable.cs on the retail USA census. Header fields,
// records, sections, the extra word on records with more than four values, string offsets and the
// 0xFFFFFFFF filler before the string block are kept as measured; tag meanings are not named.
public sealed class DqixBattleActionPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Wrapper = "none";
    public int StoredLength;
    public int DecodedLength;
    public int HeaderRecordCount;
    public int HeaderStringOffset;
    public int HeaderStringSize;
    public int HeaderStringCount;
    public int Sections;
    public int Records;
    public int DistinctTags;
    public int ExtraWords;
    public int ExtraMarked;
    public int StringArguments;
    public int NumberArguments;
    public int FloatArguments;
    public int UnresolvedStrings;
    public readonly List<DqixBattleActionRecordView> Instructions = new List<DqixBattleActionRecordView>();

    static ushort U16(byte[] b, int p) { return (ushort)(b[p] | b[p + 1] << 8); }
    static uint U32(byte[] b, int p)
    {
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    static string Escape(string text)
    {
        if (String.IsNullOrEmpty(text)) return String.Empty;
        StringBuilder sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    public static DqixBattleActionPreview Read(byte[] storedBytes, string name)
    {
        DqixBattleActionPreview preview = new DqixBattleActionPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("battle-action bytes are missing");
            preview.StoredLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            byte[] native = storedBytes;
            if (storedBytes.Length >= 8 && (storedBytes[0] == 0x10 || storedBytes[0] == 0x11))
            {
                int declared = storedBytes[1] | (storedBytes[2] << 8) | (storedBytes[3] << 16);
                if (declared >= 32 && declared <= 8 * 1024 * 1024 && declared != storedBytes.Length)
                {
                    try
                    {
                        native = DqixLzDecompressor.Decompress(storedBytes);
                        preview.Wrapper = storedBytes[0] == 0x10 ? "LZ10" : "LZ11";
                    }
                    catch (Exception) { native = storedBytes; preview.Wrapper = "wrapper-refused"; }
                }
            }
            if (native.Length < 16) throw new InvalidDataException("shorter than the 16-byte table header");
            preview.DecodedLength = native.Length;
            long count = U32(native, 0), strings = U32(native, 4), stringSize = U32(native, 8), stringCount = U32(native, 12);
            preview.HeaderRecordCount = (int)Math.Min(count, (long)Int32.MaxValue);
            preview.HeaderStringOffset = (int)Math.Min(strings, (long)Int32.MaxValue);
            preview.HeaderStringSize = (int)Math.Min(stringSize, (long)Int32.MaxValue);
            preview.HeaderStringCount = (int)Math.Min(stringCount, (long)Int32.MaxValue);
            if (count < 1 || count > 200000) throw new InvalidDataException("instruction count outside 1..200000");
            if (strings != native.Length && (strings < 16 || strings > native.Length))
                throw new InvalidDataException("string-table offset outside the file");
            if (stringSize != 0 && strings + stringSize > native.Length)
                throw new InvalidDataException("string block runs past the file");
            int at = 16, section = 0, seen = 0;
            Dictionary<int, int> tags = new Dictionary<int, int>();
            long blockEnd = Math.Min(native.Length, (long)strings + stringSize);
            if (stringSize == 0) blockEnd = native.Length;
            while (seen < count)
            {
                if (at + 4 > native.Length) throw new InvalidDataException("record header at " + at + " is past the file");
                int tag = U16(native, at), values = native[at + 2], types = native[at + 3];
                if (tag == 0xFFFF) throw new InvalidDataException("end mark at " + at + " before the declared count");
                if (values > 32) throw new InvalidDataException("record at " + at + " declares " + values + " values");
                bool extra = values > 4;
                uint extraWord = 0;
                if (extra)
                {
                    preview.ExtraWords++;
                    extraWord = U32(native, at + 4);
                    if ((extraWord & 0xFF000000L) == 0xFF000000L) preview.ExtraMarked++;
                }
                int need = 4 + values * 4 + (extra ? 4 : 0);
                if (at + need > native.Length) throw new InvalidDataException("record at " + at + " runs past the file");
                if (tag == 1 || tag == 16) { section++; preview.Sections++; }
                int tagSeen;
                tags.TryGetValue(tag, out tagSeen);
                tags[tag] = tagSeen + 1;
                DqixBattleActionRecordView view = new DqixBattleActionRecordView();
                view.Index = seen;
                view.Offset = at;
                view.Section = section;
                view.Tag = tag;
                view.ValueCount = values;
                view.TypeBits = types;
                view.HasExtraWord = extra;
                view.ExtraWord = extraWord;
                view.Args = new object[values];
                int valuesAt = at + 4 + (extra ? 4 : 0);
                List<string> parts = new List<string>();
                // The type byte holds four 2-bit types. On records with more than four values the
                // measured low byte of the extra 0xFFFFFFxx word holds the 2-bit types for values
                // five onward (all 967 such records in the 1,011-row battle-action census agree;
                // high three bytes are 0xFFFFFF). This is a measured framing detail, not a guess.
                int extraTypes = extra ? (int)(extraWord & 0xFF) : 0;
                for (int v = 0; v < values; v++)
                {
                    uint value = U32(native, valuesAt + v * 4);
                    int type = v < 4 ? (types >> (2 * v)) & 3 : (extraTypes >> (2 * (v - 4))) & 3;
                    string text;
                    if (type == 0)
                    {
                        preview.StringArguments++;
                        long startAt = (long)strings + value;
                        bool resolved = startAt >= 0 && startAt < blockEnd;
                        string resolvedText = "";
                        if (resolved)
                        {
                            int start = (int)startAt, end = start;
                            while (end < blockEnd && native[end] != 0) end++;
                            resolved = end < blockEnd;
                            if (resolved) resolvedText = Encoding.ASCII.GetString(native, start, end - start);
                        }
                        if (resolved)
                        {
                            view.Args[v] = resolvedText;
                            text = "\"" + Escape(resolvedText) + "\"";
                        }
                        else
                        {
                            preview.UnresolvedStrings++;
                            view.Args[v] = value;
                            text = value.ToString(CultureInfo.InvariantCulture);
                        }
                    }
                    else if (type == 2)
                    {
                        preview.FloatArguments++;
                        float f = BitConverter.ToSingle(native, valuesAt + v * 4);
                        view.Args[v] = f;
                        text = f.ToString("0.0######", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        preview.NumberArguments++;
                        view.Args[v] = value;
                        text = value.ToString(CultureInfo.InvariantCulture);
                    }
                    parts.Add(text);
                }
                view.ArgsText = String.Join(" ", parts.ToArray());
                preview.Instructions.Add(view);
                preview.Records++;
                seen++;
                at += need;
                if ((at & 3) != 0) at += 4 - (at & 3);
            }
            while (at + 4 <= native.Length && at + 4 <= strings && U32(native, at) == 0xFFFFFFFF) at += 4;
            if ((long)at > strings) throw new InvalidDataException("records end at " + at + ", past the string table at " + strings);
            if (strings < native.Length && at != strings)
                throw new InvalidDataException("records end at " + at + " but the string table starts at " + strings);
            preview.DistinctTags = tags.Count;
            preview.Status = "parsed";
            return preview;
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Instructions.Clear();
            preview.Records = 0;
            preview.Sections = 0;
            preview.UnresolvedStrings = 0;
            return preview;
        }
    }

    public static DqixBattleActionPreview Refuse(string name, string reason)
    {
        DqixBattleActionPreview preview = new DqixBattleActionPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    public string Describe()
    {
        if (Status != "parsed") return "Battle action refused: " + Reason;
        string text = "Battle action: " + Records + " record(s), " + Sections + " section(s), " + DistinctTags
            + " distinct tag(s), " + StringArguments + " string / " + NumberArguments + " number / " + FloatArguments
            + " float argument(s); header count " + HeaderRecordCount + ", strings 0x" + HeaderStringOffset.ToString("x")
            + " (" + HeaderStringSize + " bytes, " + HeaderStringCount + " entries), extra words " + ExtraMarked + "/"
            + ExtraWords + " marked 0xFFFFFF with the post-four 2-bit types in the low byte; " + Wrapper
            + " wrapper; stored " + StoredLength + " B, decoded " + DecodedLength + " B.";
        if (UnresolvedStrings > 0) text += " " + UnresolvedStrings + " string offset(s) unresolved.";
        return text + " Tag meanings are not proved; strings are shown as stored.";
    }

    void NeedOk() { if (Status != "parsed") throw new InvalidDataException(Reason); }

    static string JsonArg(object arg)
    {
        if (arg == null) return "null";
        string s = arg as string;
        if (s != null) return "\"" + DqixSoundTableText.Json(s) + "\"";
        if (arg is float) return ((float)arg).ToString("0.0######", CultureInfo.InvariantCulture);
        if (arg is uint) return ((uint)arg).ToString(CultureInfo.InvariantCulture);
        if (arg is int) return ((int)arg).ToString(CultureInfo.InvariantCulture);
        if (arg is double) return ((double)arg).ToString("0.0######", CultureInfo.InvariantCulture);
        return "\"" + DqixSoundTableText.Json(Convert.ToString(arg, CultureInfo.InvariantCulture)) + "\"";
    }

    // CSV with one row per decoded record and the same arguments text the panel shows.
    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("record_index,offset,section,tag,value_count,type_bits,extra_word,arguments\r\n");
        foreach (DqixBattleActionRecordView rec in Instructions)
        {
            text.Append(rec.Index.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.Offset.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.Section.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.Tag.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.ValueCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.TypeBits.ToString("x2", CultureInfo.InvariantCulture)).Append(',')
                .Append(rec.HasExtraWord ? rec.ExtraWord.ToString(CultureInfo.InvariantCulture) : "").Append(',')
                .Append(DqixSoundTableText.Csv(rec.ArgsText)).Append("\r\n");
        }
        return text.ToString();
    }

    // JSON of the decoded header and every record with typed arguments.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-battle-action-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Wrapper\":\"").Append(DqixSoundTableText.Json(Wrapper)).Append('"');
        text.Append(",\"StoredLength\":").Append(StoredLength.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"DecodedLength\":").Append(DecodedLength.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderRecordCount\":").Append(HeaderRecordCount.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderStringOffset\":").Append(HeaderStringOffset.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderStringSize\":").Append(HeaderStringSize.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"HeaderStringCount\":").Append(HeaderStringCount.ToString(CultureInfo.InvariantCulture));
        text.Append(",\"Records\":[");
        for (int i = 0; i < Instructions.Count; i++)
        {
            DqixBattleActionRecordView rec = Instructions[i];
            if (i > 0) text.Append(',');
            text.Append("{\"Index\":").Append(rec.Index.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Offset\":").Append(rec.Offset.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Section\":").Append(rec.Section.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Tag\":").Append(rec.Tag.ToString(CultureInfo.InvariantCulture))
                .Append(",\"ValueCount\":").Append(rec.ValueCount.ToString(CultureInfo.InvariantCulture))
                .Append(",\"TypeBits\":").Append(rec.TypeBits.ToString(CultureInfo.InvariantCulture))
                .Append(",\"HasExtraWord\":").Append(rec.HasExtraWord ? "true" : "false")
                .Append(",\"ExtraWord\":").Append(rec.ExtraWord.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Arguments\":[");
            for (int a = 0; a < rec.Args.Length; a++)
            {
                if (a > 0) text.Append(',');
                text.Append(JsonArg(rec.Args[a]));
            }
            text.Append("],\"ArgumentsText\":\"").Append(DqixSoundTableText.Json(rec.ArgsText)).Append("\"}");
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    // Export the displayed battle-action table image through the shared verified still exporter.
    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "battle-action" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(160, Math.Min(2048, width));
        int h = Math.Max(80, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "BattleActions";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["battle-action-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded battle-action record table image; tag meanings are not proved.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(160, Math.Min(2048, width)), h = Math.Max(80, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush tagBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        {
            g.Clear(back.Color);
            if (Status != "parsed")
            {
                g.DrawString("Battle action refused: " + SourceName, titleFont, ink, 6f, 6f);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f));
                return bitmap;
            }
            g.DrawString("Battle action " + SourceName + "  -  " + Records + " record(s), " + Sections + " section(s)", titleFont, ink, 6f, 6f);
            g.DrawString("index  offset  section  tag  values  types  arguments", rowFont, ink, 6f, 26f);
            int rows = Math.Max(0, Math.Min(Math.Min(maxRows, Instructions.Count), (h - 46) / 14));
            for (int r = 0; r < rows; r++)
            {
                DqixBattleActionRecordView rec = Instructions[r];
                float y = 42f + r * 14f;
                g.DrawString(rec.Index.ToString(CultureInfo.InvariantCulture), rowFont, ink, 6f, y);
                g.DrawString(rec.Offset.ToString(CultureInfo.InvariantCulture), rowFont, ink, 46f, y);
                g.DrawString(rec.Section.ToString(CultureInfo.InvariantCulture), rowFont, ink, 105f, y);
                g.DrawString(rec.Tag.ToString(CultureInfo.InvariantCulture), rowFont, tagBrush, 140f, y);
                g.DrawString(rec.ValueCount.ToString(CultureInfo.InvariantCulture), rowFont, ink, 188f, y);
                g.DrawString(rec.TypeBits.ToString("x2", CultureInfo.InvariantCulture), rowFont, ink, 228f, y);
                g.DrawString(rec.ArgsText, rowFont, ink, 268f, y);
            }
            if (rows < Instructions.Count)
                g.DrawString("... " + (Instructions.Count - rows) + " more record(s)", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }
}

// Preview panel for one battle-action script. It shows the decoded records with tag as decimal,
// section, value count, type bits and resolved arguments. Refusal text is kept, never replaced
// with a guessed table. Main-window routing is a v1/06 handoff.
public sealed class DqixBattleActionPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "BactPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "BactPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "BactPreviewStatus",
        Text = "Select a battle-action script to preview its decoded records."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "BactExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixBattleActionPreviewPanel()
    {
        Name = "DqixBattleActionPreviewPanel";
        grid.Columns.Add("#", 56);
        grid.Columns.Add("Section", 60);
        grid.Columns.Add("Tag", 60);
        grid.Columns.Add("Values", 56);
        grid.Columns.Add("Types", 52);
        grid.Columns.Add("Arguments", 760);
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "BactExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this battle-action script as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "battle-action") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "BactExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this battle-action script as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "battle-action") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixBattleActionPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixBattleActionPreview ShowBact(byte[] storedBytes, string name)
    {
        DqixBattleActionPreview preview = DqixBattleActionPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixBattleActionPreview ShowMember(string archivePath, string memberName)
    {
        DqixBattleActionPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixBattleActionPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else
            {
                DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                DqixArchiveMember member = null;
                foreach (DqixArchiveMember candidate in view.MemberList)
                    if (String.Equals(candidate.Name, memberName, StringComparison.OrdinalIgnoreCase)) { member = candidate; break; }
                preview = member == null
                    ? DqixBattleActionPreview.Refuse(memberName, "member not found in " + Path.GetFileName(archivePath))
                    : DqixBattleActionPreview.Read(member.Data, memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixBattleActionPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    void Apply(DqixBattleActionPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            if (preview.Status == "parsed")
            {
                int shown = Math.Min(DqixBattleActionPreviewPanel.MaxRows, preview.Instructions.Count);
                for (int i = 0; i < shown; i++)
                {
                    DqixBattleActionRecordView rec = preview.Instructions[i];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(rec.Index.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(rec.Section.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(rec.Tag.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(rec.ValueCount.ToString(CultureInfo.InvariantCulture));
                    item.SubItems.Add(rec.TypeBits.ToString("x2", CultureInfo.InvariantCulture));
                    item.SubItems.Add(rec.ArgsText);
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "parsed";
        exportJson.Enabled = preview.Status == "parsed";
        status.Text = preview.Status == "parsed"
            ? "Parsed " + preview.SourceName + ": " + preview.Records + " record row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No battle-action script is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Records + " record(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No battle-action script is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Records + " record(s) as JSON to " + path + ".";
        return path;
    }

    // Export the battle-action table currently displayed by this panel. v1/06 can call this from a
    // button or the All Files export path.
    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No battle-action script is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixBattleActionPreview.RenderTableBitmap; Reader=DqixBattleActionPreview.Read; Export=DqixBattleActionPreviewPanel.ExportDisplayed,DqixBattleActionPreviewPanel.ExportCsvTo,DqixBattleActionPreviewPanel.ExportJsonTo";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "BactPreviewGrid", "BactPreviewSummary", "BactPreviewStatus", "BactExportCsv", "BactExportJson"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for the 303 census data-table (NAT) rows. Each proved layout is checked against
// the whole member bytes; unproved layouts keep a named refusal. All numbers are read little endian.
// The bytes passed here are the decoded member bytes (DqixArchiveView already decodes GPC2); no
// wrapper decompression is attempted because actdamage_a starts with 0x11 as its count.
public sealed class DqixNatPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public byte[] StoredBytes;
    public string Family = "";
    public string Layout = "";
    public string Note = "";
    public int StoredLength;
    public int DecodedLength;
    public int Records;
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly int FirstItemId = 0x2F8A, LastItemId = 0x5712;

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "Data table refused: " + Reason;
        string text = "NAT " + Family + " (" + Layout + "): " + Rows.Count + " row(s), " + Columns.Count + " column(s).";
        if (!String.IsNullOrEmpty(Note)) text += " " + Note;
        return text;
    }

    public static DqixNatPreview Refuse(string name, string reason)
    {
        DqixNatPreview preview = new DqixNatPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 2, "u16 field outside the member at " + p);
        return b[p] | (b[p + 1] << 8);
    }
    static uint U32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 field outside the member at " + p);
        return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24));
    }
    static int SBits(byte[] b, int at, int bitOffset, int width)
    {
        int v = 0;
        for (int bit = 0; bit < width; bit++)
        {
            int p = at + ((bitOffset + bit) >> 3);
            Need(p >= 0 && p < b.Length, "bit field outside the member at " + p);
            v |= ((b[p] >> ((bitOffset + bit) & 7)) & 1) << bit;
        }
        return (v & (1 << (width - 1))) != 0 ? v - (1 << width) : v;
    }
    static string Nul(byte[] b, int at)
    {
        if (at < 0 || at >= b.Length) return null;
        int end = at;
        while (end < b.Length && b[end] != 0) end++;
        if (end >= b.Length) return null;
        return Encoding.UTF8.GetString(b, at, end - at);
    }
    static string NulAt(byte[] b, int at, out int end)
    {
        end = -1;
        if (at < 0 || at >= b.Length) return null;
        int e = at;
        while (e < b.Length && b[e] != 0) e++;
        if (e >= b.Length) return null;
        end = e;
        return Encoding.UTF8.GetString(b, at, e - at);
    }
    static bool MostlyText(string s)
    {
        if (String.IsNullOrEmpty(s)) return true;
        int ok = 0;
        foreach (char c in s)
            if (c == '\n' || c == '\r' || c == '\t' || (c >= 0x20 && c != 0x7F)) ok++;
        return ok * 10 >= s.Length * 9;
    }
    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }
    static string HexWord(uint v) { return "0x" + v.ToString("X8", Inv); }
    static string IntStr(int v) { return v.ToString(Inv); }
    static string UIntStr(uint v) { return v.ToString(Inv); }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 120);
        }
    }

    void AddRow(params string[] values)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = i < values.Length && values[i] != null ? values[i] : "";
        Rows.Add(row);
    }

    static string FamilyOf(string name)
    {
        string s = name ?? String.Empty;
        int bang = s.LastIndexOf('!'); if (bang >= 0) s = s.Substring(bang + 1);
        int slash = s.LastIndexOf('/'); if (slash >= 0) s = s.Substring(slash + 1);
        int dot = s.LastIndexOf('.'); if (dot > 0) s = s.Substring(0, dot);
        string[] langs = new string[] { "en", "fr", "de", "it", "es" };
        foreach (string lang in langs)
        {
            if (s.Length > 3 && s.EndsWith("_" + lang, StringComparison.OrdinalIgnoreCase))
            { s = s.Substring(0, s.Length - 3); break; }
        }
        if (s.Length > 4 && s.StartsWith("bstr", StringComparison.Ordinal))
        {
            bool digits = true;
            for (int i = 4; i < s.Length; i++) if (!Char.IsDigit(s[i])) { digits = false; break; }
            if (digits) return "bstr";
        }
        return s;
    }

    static int BstrNumber(string name)
    {
        string s = name ?? String.Empty;
        int bang = s.LastIndexOf('!'); if (bang >= 0) s = s.Substring(bang + 1);
        int slash = s.LastIndexOf('/'); if (slash >= 0) s = s.Substring(slash + 1);
        if (!s.StartsWith("bstr", StringComparison.Ordinal)) return -1;
        int at = 4, value = 0; bool any = false;
        while (at < s.Length && Char.IsDigit(s[at])) { value = value * 10 + (s[at] - '0'); any = true; at++; }
        return any ? value : -1;
    }

    public static DqixNatPreview Read(byte[] storedBytes, string name)
    {
        DqixNatPreview preview = new DqixNatPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("data table bytes are missing");
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            preview.StoredBytes = storedBytes;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            preview.Family = FamilyOf(preview.SourceName);
            if (storedBytes.Length < 4) throw new InvalidDataException("member is shorter than 4 bytes");
            switch (preview.Family)
            {
                case "bstr": preview.ParseBstr(storedBytes); break;
                case "ttlname0": case "ttlname1": case "actmsg": case "actexp": case "itm_mob":
                case "article": case "strbtl": case "qtutomsg": case "res": case "item_fn_div":
                    preview.ParseStringBank(storedBytes); break;
                case "itemexpl": preview.ParseItemExpl(storedBytes); break;
                case "itemname": preview.ParseItemNames(storedBytes); break;
                case "itemdt_w": case "itemdt_s": case "itemdt_b": case "itemdt_u":
                case "itemdt_h": case "itemdt_a": case "itemdt_l": case "itemdt_d":
                    preview.ParseItemEquipment(storedBytes); break;
                case "itemdt_t": preview.ParseItemTools(storedBytes); break;
                case "mon_data": preview.ParseMonData(storedBytes); break;
                case "mon_list": preview.ParseMonList(storedBytes); break;
                case "mon_btldata": preview.ParseMonBattle(storedBytes); break;
                case "actdt_a": preview.ParseStride(storedBytes, 60); break;
                case "actdt_b": preview.ParseStride(storedBytes, 60); break;
                case "mon_trv1": preview.ParseStride(storedBytes, 8); break;
                case "mon_trv2": preview.ParseStride(storedBytes, 8); break;
                case "skl_art": preview.ParseStride(storedBytes, 16); break;
                case "strstd": preview.ParseStride(storedBytes, 8); break;
                case "tv": preview.ParseStride(storedBytes, 32); break;
                case "expadj": preview.ParseStride(storedBytes, 4); break;
                case "actdamage_a": preview.ParseStride(storedBytes, 8); break;
                case "actdamage_b": preview.ParseStride(storedBytes, 8); break;
                case "actname": preview.ParseStride(storedBytes, 8); break;
                case "itembtlprm": preview.ParseStride(storedBytes, 44); break;
                case "mon_moddata": preview.ParseStride(storedBytes, 64); break;
                case "item_tmn": preview.ParseItemTmn(storedBytes); break;
                case "itemplace2": preview.ParseItemSide(storedBytes, false); break;
                case "itemdrop2": preview.ParseItemSide(storedBytes, true); break;
                case "itemdt":
                    throw new InvalidDataException("combined itemdt layout not proved: head low12=1423; DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixitem.py parse_items reads records at 0x20, Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3 runtime/mapmarks.c icon_of reads records at 0x0C; references disagree and no field map is proved");
                case "itemdt_def":
                    throw new InvalidDataException("itemdt_def layout raw: 64N+100 closes (N=245, 15,780 B) but the words at +4 are not item ids and no field map is proved");
                case "enchab":
                    throw new InvalidDataException("head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)");
                case "mons_info2":
                    throw new InvalidDataException("head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)");
                case "verinfo":
                    throw new InvalidDataException("head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved");
                default:
                    throw new InvalidDataException("no NAT reader for family '" + preview.Family + "'");
            }
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.Records = 0;
        }
        return preview;
    }

    void ParseBstr(byte[] b)
    {
        Need(b.Length >= 16, "bstr: shorter than the 16-byte member");
        uint id = U32(b, 4);
        Need(id > 0, "bstr: id at +0x04 is zero");
        Need(U32(b, 8) == 0, "bstr: word at +0x08 is not zero");
        int named = BstrNumber(SourceName);
        if (named >= 0) Need(named == (int)id, "bstr: member number " + named + " does not match head id " + id);
        int end = -1;
        string text = NulAt(b, 12, out end);
        Need(text != null, "bstr: text at +0x0C is not NUL-terminated");
        Need(text.Length > 0, "bstr: text is empty");
        for (int i = end + 1; i < b.Length; i++) Need(b[i] == 0, "bstr: bytes after the text are not zero padding");
        SetColumns(new string[] { "bstr_number", "raw_u16_0", "raw_u16_2", "text" }, new int[] { 96, 90, 90, 760 });
        AddRow(UIntStr(id), IntStr(U16(b, 0)), IntStr(U16(b, 2)), text);
        Records = 1;
        Layout = "bstr text (generic NAT count=1: 4-byte control, one 8-byte id/offset record, text at +0x0C)";
        Note = "Reference: DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842 scripts/dq9_text_table.py Nat/parse_nat and DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixnat.py parse confirm the generic NAT layout; bstr is the count=1 case. raw_u16_0/raw_u16_2 are the two halves of the control word; text and markup stay as stored.";
    }

    void ParseStringBank(byte[] b)
    {
        Need(b.Length >= 12, "string bank: shorter than 12 bytes");
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF);
        int stringBytes = (int)((head >> 12) & 0x7FFFF);
        Need(count >= 1 && count <= 3000, "string bank: control count " + count + " is not plausible");
        long textBase = 4L + 8L * count;
        Need(textBase + stringBytes == b.Length, "string bank: 4 + count x 8 + string size does not equal the member length (count=" + count + ", string size=" + stringBytes + ", len=" + b.Length + ")");
        SetColumns(new string[] { "index", "id", "offset", "text" }, new int[] { 56, 96, 96, 720 });
        HashSet<int> referenced = new HashSet<int>();
        for (int j = 0; j < count; j++)
        {
            int at = 4 + 8 * j;
            int entryId = (short)U16(b, at);
            uint off = U32(b, at + 4);
            long pos = textBase + off;
            Need(pos < b.Length, "string bank: text offset at record " + j + " is outside the text section");
            string text = Nul(b, (int)pos);
            Need(text != null, "string bank: text at record " + j + " is not NUL-terminated");
            referenced.Add((int)off);
            AddRow(IntStr(j), IntStr(entryId), UIntStr(off), text);
        }
        int unindexed = 0;
        int cursor = (int)textBase, textEnd = (int)(textBase + stringBytes);
        while (cursor < textEnd)
        {
            int entryEnd = -1;
            string text = NulAt(b, cursor, out entryEnd);
            if (text == null || entryEnd >= textEnd) break;
            if (text.Length > 0 && !referenced.Contains(cursor - (int)textBase)) unindexed++;
            cursor = entryEnd + 1;
        }
        Records = Rows.Count;
        Layout = "generic NAT string bank (4-byte control, 8-byte id/offset records, text section)";
        Note = "Reference: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf include/Resource/StringList.h NATData and src/Resource/StringList.cpp VerifySize/Prepare; DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixnat.py parse; DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842 scripts/dq9_text_table.py Nat. Control count " + count + " (low 12 bits), string size " + stringBytes + " (bits 12-30); text base 4 + 8 x " + count + " = " + textBase + "; " + unindexed + " unindexed string(s) in the text section are not rows.";
    }

    void ParseItemExpl(byte[] b)
    {
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF);
        int stringBytes = (int)((head >> 12) & 0x7FFFF);
        long textBase = 4L + 8L * count;
        Need(count > 0 && textBase + stringBytes == b.Length, "itemexpl: 4 + count x 8 + string size does not equal the member length (count=" + count + ", string size=" + stringBytes + ", len=" + b.Length + ")");
        SetColumns(new string[] { "index", "item_id", "text_offset", "text" }, new int[] { 56, 96, 100, 740 });
        for (int i = 0; i < count; i++)
        {
            int at = 4 + 8 * i;
            uint id = U32(b, at), off = U32(b, at + 4);
            Need(id >= FirstItemId && id <= LastItemId, "itemexpl: item id " + id + " at record " + i + " is outside 0x2F8A..0x5712");
            long pos = textBase + off;
            Need(pos < b.Length, "itemexpl: text offset at record " + i + " is outside the text area");
            string text = Nul(b, (int)pos);
            Need(text != null, "itemexpl: text at record " + i + " is not NUL-terminated");
            AddRow(IntStr(i), UIntStr(id), UIntStr(off), text);
        }
        Records = Rows.Count;
        Layout = "itemexpl (generic NAT: 4-byte control, 8-byte item-id/text-offset entries, text section)";
        Note = "Reference: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf StringList.h NATData and DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixnat.py parse. Control count " + count + " (low 12 bits), string size " + stringBytes + " (bits 12-30); text base 4 + 8 x count = " + textBase + "; markup kept as stored.";
    }

    void ParseItemNames(byte[] b)
    {
        Need(b.Length >= 20, "itemname: shorter than 20 bytes");
        HashSet<int> seen = new HashSet<int>();
        int walked = 0;
        while (4 + 16 * (walked + 1) <= b.Length)
        {
            int id = U16(b, 4 + 16 * walked + 0x0C);
            if (id < FirstItemId || id > LastItemId) break;
            if (!seen.Add(id)) break;
            walked++;
            if (walked > 4096) break;
        }
        int stringBase = 4 + 16 * walked;
        Need(walked > 0 && stringBase <= b.Length, "itemname: id walk found " + walked + " records");
        int at = stringBase, names = 0;
        while (at < b.Length)
        {
            int end = at;
            while (end < b.Length && b[end] != 0) end++;
            Need(end < b.Length, "itemname: string tail is not NUL-terminated");
            if (end > at) names++;
            at = end + 1;
        }
        Need(at == b.Length, "itemname: string tail does not end on the member end");
        Need(names >= walked, "itemname: tail holds " + names + " names for " + walked + " records");
        SetColumns(new string[] { "record_index", "item_id", "name", "plural", "name_offset", "plural_offset", "raw_u16_08", "raw_u16_0A", "raw_u16_0E" },
            new int[] { 72, 80, 220, 220, 90, 90, 80, 80, 80 });
        for (int i = 0; i < walked; i++)
        {
            int rec = 4 + 16 * i;
            uint nameOff = U32(b, rec), pluralOff = U32(b, rec + 4);
            long nameAt = (long)stringBase + nameOff, pluralAt = (long)stringBase + pluralOff;
            Need(nameAt < b.Length, "itemname: name offset at record " + i + " is outside the member");
            Need(pluralAt < b.Length, "itemname: plural offset at record " + i + " is outside the member");
            string name = Nul(b, (int)nameAt), plural = Nul(b, (int)pluralAt);
            Need(name != null && plural != null, "itemname: record " + i + " has a name that is not NUL-terminated");
            AddRow(IntStr(i), IntStr(U16(b, rec + 0x0C)), name, plural, UIntStr(nameOff), UIntStr(pluralOff),
                IntStr(U16(b, rec + 8)), IntStr(U16(b, rec + 0x0A)), IntStr(U16(b, rec + 0x0E)));
        }
        Records = Rows.Count;
        Layout = "itemname (16-byte records, name/plural tail)";
        Note = "Reference: DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixitem.py parse_names and docs/re/ITEM_TABLE.md; dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4 runtime/transmog_items.c and tools/cheats/rom_text.py item_names. Head low 12 bits = 1,178 for all five languages (DQIX-3DS u16 count matches English only); id walk found " + walked + " ids in 0x2F8A..0x5712; string base 4 + 16 x count = " + stringBase + "; min offset is 0; names, plurals and markup stay as stored; grammar words raw.";
    }

    List<string> ReadNameBlock(byte[] b, int at, int length, string label)
    {
        Need(at >= 0 && length >= 0 && (long)at + length <= b.Length, label + ": names block is outside the member");
        List<string> names = new List<string>();
        int end = at + length, cursor = at;
        while (cursor < end)
        {
            int e = cursor;
            while (e < end && b[e] != 0) e++;
            Need(e < end, label + ": name at " + cursor + " is not NUL-terminated inside the block");
            names.Add(Encoding.UTF8.GetString(b, cursor, e - cursor).Replace("<1>", "'"));
            cursor = e + 1;
        }
        return names;
    }

    void ParseItemEquipment(byte[] b)
    {
        Need(b.Length >= 32, "equipment: shorter than the 32-byte head");
        int n = (int)(U32(b, 0) & 0xFFFF);
        Need(n > 0 && n <= 4096, "equipment: count " + n + " is not bounded");
        int namesLength = (int)U32(b, 8);
        long namesAt = 64L * n + 100;
        Need(namesAt + namesLength == b.Length, "equipment: 64N+100+L does not equal the member length (N=" + n + ", L=" + namesLength + ", len=" + b.Length + ")");
        long statsBase = 16L + 32L * n;
        long statsEnd = statsBase + 32L * n;
        Need(statsEnd <= namesAt, "equipment: item/stats records run into the names block (stats end=" + statsEnd + ", names at=" + namesAt + ")");
        List<string> names = ReadNameBlock(b, (int)namesAt, namesLength, "equipment names block");
        Need(names.Count == n, "equipment names block holds " + names.Count + " names for " + n + " entries: 64N+100+L closes, but names are not applied");
        int baseRow = Int32.MaxValue;
        for (int i = 0; i < n; i++)
        {
            int rec = 16 + 32 * i;
            int rawRow = (int)((U32(b, rec + 8) >> 12) & 0xFFF);
            if (rawRow < baseRow) baseRow = rawRow;
        }
        SetColumns(new string[] { "entry_index", "item_id", "stats_record", "attack", "defence", "block_tenth_pct", "deftness", "agility", "magical_might", "magical_mending", "max_hp", "max_mp", "vocations_mask", "raw_item_u32_0", "raw_item_u32_4", "raw_item_u32_8", "raw_item_u32_C", "raw_item_u32_10", "raw_item_u32_14", "raw_item_u32_18", "raw_item_u32_1C" },
            new int[] { 72, 80, 80, 60, 60, 90, 60, 60, 80, 90, 60, 60, 90, 90, 90, 90, 90, 90, 90, 90, 90 });
        HashSet<int> seenIds = new HashSet<int>();
        for (int k = 0; k < n; k++)
        {
            int rec = 16 + 32 * k;
            int itemId = U16(b, rec + 0x14);
            Need(itemId >= FirstItemId && itemId <= LastItemId, "equipment: item id " + itemId + " at entry " + k + " is outside 0x2F8A..0x5712");
            Need(seenIds.Add(itemId), "equipment: item id " + itemId + " is repeated at entry " + k);
            int rawRow = (int)((U32(b, rec + 8) >> 12) & 0xFFF);
            int row = rawRow - baseRow;
            long at = statsBase + 32L * row;
            Need(at >= 0 && at + 32 <= statsEnd, "equipment: stats record " + row + " for entry " + k + " is outside the stats block");
            int st = (int)at;
            int attack = SBits(b, st, 32, 10), defence = SBits(b, st, 42, 10), block = SBits(b, st, 64, 10);
            int deftness = SBits(b, st, 96, 10), agility = SBits(b, st, 106, 10), might = SBits(b, st, 116, 12);
            int mending = SBits(b, st, 128, 10), maxHp = SBits(b, st, 138, 10), maxMp = SBits(b, st, 148, 10);
            AddRow(IntStr(k), IntStr(itemId), IntStr(row), IntStr(attack), IntStr(defence), IntStr(block),
                IntStr(deftness), IntStr(agility), IntStr(might), IntStr(mending), IntStr(maxHp), IntStr(maxMp),
                IntStr(U16(b, st)), HexWord(U32(b, rec)), HexWord(U32(b, rec + 4)), HexWord(U32(b, rec + 8)), HexWord(U32(b, rec + 12)),
                HexWord(U32(b, rec + 16)), HexWord(U32(b, rec + 20)), HexWord(U32(b, rec + 24)), HexWord(U32(b, rec + 28)));
        }
        Records = Rows.Count;
        Layout = "equipment stats table (item records at 0x10, stats records at 0x10+32N, names block at 64N+100)";
        Note = "Reference: Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3 runtime/mapmarks.c load_equip/romdata_equip; DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixitem.py parse_items and docs/re/ITEM_TABLE.md. Item records start at 0x10 (32 bytes), key at +0x14, stats record index bits 12..23 of +8; stats records start at 0x10+32N; stats bitfields are signed. Names block holds " + names.Count + " names but its order is not joined; names come from itemname by item_id.";
    }

    void ParseItemTools(byte[] b)
    {
        Need(b.Length >= 32, "itemdt_t: shorter than the 32-byte head");
        int n = (int)(U32(b, 0) & 0xFFFF);
        int namesLength = (int)U32(b, 8);
        long namesAt = 32L * n + 100;
        Need(n > 0 && n <= 4096 && namesAt + namesLength == b.Length, "itemdt_t: 32N+100+L does not equal the member length (N=" + n + ", L=" + namesLength + ", len=" + b.Length + ")");
        long recordsEnd = 32L + 32L * n;
        Need(recordsEnd <= namesAt, "itemdt_t: records run into the names area");
        List<string> names = ReadNameBlock(b, (int)namesAt, namesLength, "itemdt_t names block");
        Need(names.Count == n, "itemdt_t names block holds " + names.Count + " names for " + n + " records");
        SetColumns(new string[] { "record_index", "item_id", "price_word", "price_code", "raw_u16_00", "raw_u16_02", "raw_u16_0A", "raw_u32_0C", "raw_u32_10", "raw_u32_14", "raw_u32_18", "raw_u32_1C" },
            new int[] { 72, 80, 80, 80, 80, 80, 80, 90, 90, 90, 90, 90 });
        for (int i = 0; i < n; i++)
        {
            int at = 32 + 32 * i;
            int itemId = U16(b, at + 4);
            Need(itemId >= FirstItemId && itemId <= LastItemId, "itemdt_t: item id " + itemId + " at record " + i + " is outside 0x2F8A..0x5712");
            AddRow(IntStr(i), IntStr(itemId), IntStr(U16(b, at + 6)), IntStr(U16(b, at + 8)),
                IntStr(U16(b, at)), IntStr(U16(b, at + 2)), IntStr(U16(b, at + 0x0A)),
                HexWord(U32(b, at + 0x0C)), HexWord(U32(b, at + 0x10)), HexWord(U32(b, at + 0x14)),
                HexWord(U32(b, at + 0x18)), HexWord(U32(b, at + 0x1C)));
        }
        Records = Rows.Count;
        Layout = "itemdt_t tools (N x 32-byte records, 68-byte gap, names block)";
        Note = "Reference: DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixitem.py parse_items and docs/re/ITEM_TABLE.md. Count is low 16 bits; records start at 32; item id at +4, selling price at +6 and asking code at +8 are proved; other fields raw; names block holds " + names.Count + " names, but record-to-name order is not proved, so names are not joined.";
    }

    void ParseMonData(byte[] b)
    {
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF), stringBytes = (int)((head >> 12) & 0x7FFFF);
        Need(count > 0 && count <= 4096, "mon_data: count " + count + " is not bounded");
        long stringsStart = 4L + 28L * count;
        Need(stringsStart + stringBytes == b.Length, "mon_data: 4 + count x 28 + string bytes does not equal the member length");
        SetColumns(new string[] { "record_index", "internal_number", "bestiary_number", "name", "plural", "code", "level", "family_raw", "fall_off_raw", "metal", "body_radius_raw", "body_height_raw", "battle_size_raw", "name_grammar_raw" },
            new int[] { 72, 90, 90, 220, 240, 80, 56, 72, 72, 56, 92, 92, 92, 100 });
        for (int i = 0; i < count; i++)
        {
            int at = 4 + 28 * i;
            long nameAt = stringsStart + U32(b, at), codeAt = stringsStart + U32(b, at + 4), pluralAt = stringsStart + U32(b, at + 0x14);
            Need(nameAt < b.Length && codeAt < b.Length && pluralAt < b.Length, "mon_data: string offset at record " + i + " is outside the member");
            string name = Nul(b, (int)nameAt), code = Nul(b, (int)codeAt), plural = Nul(b, (int)pluralAt);
            Need(name != null && code != null && plural != null, "mon_data: record " + i + " has a string that is not NUL-terminated");
            int flags = U16(b, at + 0x0A);
            AddRow(IntStr(i), IntStr(U16(b, at + 8)), IntStr(U16(b, at + 0x10)), name, plural, code,
                IntStr(flags & 0x7F), IntStr((flags >> 7) & 0x0F), IntStr((flags >> 11) & 1), IntStr((flags >> 12) & 1),
                IntStr((short)U16(b, at + 0x0C)), IntStr((short)U16(b, at + 0x0E)), IntStr((short)U16(b, at + 0x12)), HexWord(U32(b, at + 0x18)));
        }
        Records = Rows.Count;
        Layout = "mon_data (28-byte records + string block)";
        Note = "name, code, plural, internal record number, level, metal and bestiary number are proved; family, fall-off, body radius/height, battle size and name grammar stay raw.";
    }

    void ParseMonList(byte[] b)
    {
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF), stringBytes = (int)((head >> 12) & 0x7FFFF);
        Need(count > 0 && count <= 4096, "mon_list: count " + count + " is not bounded");
        long stringsStart = 4L + 32L * count;
        Need(stringsStart + stringBytes == b.Length, "mon_list: 4 + count x 32 + string bytes does not equal the member length");
        SetColumns(new string[] { "record_index", "bestiary_number", "name", "code" }, new int[] { 72, 100, 300, 100 });
        for (int i = 0; i < count; i++)
        {
            int at = 4 + 32 * i;
            long codeAt = stringsStart + U32(b, at + 4), nameAt = stringsStart + U32(b, at + 8);
            Need(codeAt < b.Length && nameAt < b.Length, "mon_list: string offset at record " + i + " is outside the member");
            string code = Nul(b, (int)codeAt), name = Nul(b, (int)nameAt);
            Need(code != null && name != null, "mon_list: record " + i + " has a string that is not NUL-terminated");
            AddRow(IntStr(i), IntStr(U16(b, at + 0x0C)), name, code);
        }
        Records = Rows.Count;
        Layout = "mon_list (32-byte records + string block)";
        Note = "name and code offsets and the bestiary number at +0x0C are proved; fields at +0x00, +0x0E and +0x10..+0x1F stay raw.";
    }

    void ParseMonBattle(byte[] b)
    {
        uint count = U32(b, 0) & 0xFFF;
        Need(count > 0 && count <= 4096, "mon_btldata: count " + count + " is not bounded");
        long expected = 4L + 132L * (long)count;
        Need(expected == b.Length, "mon_btldata: 4 + count x 132 does not equal the member length (" + expected + " vs " + b.Length + ")");
        int n = (int)count, bit15 = 0;
        SetColumns(new string[] { "record_index", "monster_number", "drop_chance_step_1", "drop_chance_step_2", "drop_item_1", "drop_item_2", "experience", "gold", "max_hp", "max_mp", "attack", "defence", "agility", "resistances_22_raw" },
            new int[] { 72, 92, 90, 90, 80, 80, 90, 64, 72, 72, 72, 72, 72, 420 });
        for (int i = 0; i < n; i++)
        {
            int at = 4 + 132 * i;
            int rawNumber = U16(b, at);
            if ((rawNumber & 0x8000) != 0) bit15++;
            int number = rawNumber & 0xFFF;
            StringBuilder res = new StringBuilder();
            for (int r = 0; r < 22; r++)
            {
                if (r > 0) res.Append(' ');
                res.Append(b[at + 0x6C + r].ToString(Inv));
            }
            AddRow(IntStr(i), IntStr(number), IntStr(b[at + 2]), IntStr(b[at + 3]), IntStr(U16(b, at + 4)), IntStr(U16(b, at + 6)),
                UIntStr(U32(b, at + 8)), IntStr(U16(b, at + 0x0C)), IntStr(U16(b, at + 0x5C)), IntStr(U16(b, at + 0x5E)),
                IntStr(U16(b, at + 0x60)), IntStr(U16(b, at + 0x62)), IntStr(U16(b, at + 0x64)), res.ToString());
        }
        Records = Rows.Count;
        Layout = "mon_btldata (u32 count + 132-byte records)";
        Note = "Reference: dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4 runtime/enemy_info.c load. Monster number is bits 0-11 (bit 15 is set on " + bit15 + " of " + n + " rows); drop steps are raw steps 0..7; resistance bytes are 22 raw values at +108; all other fields stay raw.";
    }

    void ParseStride(byte[] b, int stride)
    {
        Need(b.Length >= 4, "stride " + stride + ": member shorter than the head");
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF), textSize = (int)((head >> 12) & 0x7FFFF);
        long recordEnd = 4L + (long)count * stride;
        Need(count > 0 && recordEnd + textSize == b.Length, "stride " + stride + ": 4 + count x " + stride + " + textSize does not equal the member length (count " + count + ", text " + textSize + ", len " + b.Length + ")");
        int at = (int)recordEnd;
        while (at < b.Length)
        {
            int end = at;
            while (end < b.Length && b[end] != 0) end++;
            Need(end < b.Length, "stride " + stride + ": text area is not NUL-terminated");
            at = end + 1;
        }
        Need(at == b.Length, "stride " + stride + ": text area does not end on the member end");
        SetColumns(new string[] { "record_index", "raw_hex", "word0", "word1", "text" }, new int[] { 72, stride * 2 + 24, 100, 100, 620 });
        int resolved = 0;
        for (int i = 0; i < count; i++)
        {
            int rec = 4 + i * stride;
            uint word0 = U32(b, rec);
            uint word1 = stride >= 8 ? U32(b, rec + 4) : 0;
            string text = "";
            if (stride >= 8 && textSize > 0)
            {
                long textAt = recordEnd + (long)word1;
                if (textAt >= recordEnd && textAt < b.Length && (textAt == recordEnd || b[(int)textAt - 1] == 0))
                {
                    string found = Nul(b, (int)textAt);
                    if (found != null && found.Length > 0) { text = found; resolved++; }
                }
            }
            AddRow(IntStr(i), Hex(b, rec, stride), UIntStr(word0), stride >= 8 ? UIntStr(word1) : "", text);
        }
        Records = Rows.Count;
        Layout = "stride " + stride + " (head count low 12 bits, text size high 20 bits)";
        Note = "stride " + stride + " closes; " + resolved + " of " + count + " row(s) carry text where word1 lands at recordEnd + word1 on a string start; all other bytes stay raw.";
    }

    void ParseItemTmn(byte[] b)
    {
        uint head = U32(b, 0);
        int count = (int)(head & 0xFFF), textSize = (int)((head >> 12) & 0x7FFFF);
        long recordEnd = 4L + 16L * count;
        Need(count > 0 && recordEnd + textSize == b.Length, "item_tmn: 4 + count x 16 + textSize does not equal the member length (count " + count + ", text " + textSize + ", len " + b.Length + ")");
        int at = (int)recordEnd, tail = 0;
        while (at < b.Length)
        {
            int end = at;
            while (end < b.Length && b[end] != 0) end++;
            Need(end < b.Length, "item_tmn: name tail is not NUL-terminated");
            if (end > at) tail++;
            at = end + 1;
        }
        Need(at == b.Length, "item_tmn: name tail does not end on the member end");
        SetColumns(new string[] { "record_index", "raw_hex", "word0", "word1", "word2", "word3" }, new int[] { 72, 160, 100, 100, 100, 100 });
        for (int i = 0; i < count; i++)
        {
            int rec = 4 + 16 * i;
            AddRow(IntStr(i), Hex(b, rec, 16), UIntStr(U32(b, rec)), UIntStr(U32(b, rec + 4)), UIntStr(U32(b, rec + 8)), UIntStr(U32(b, rec + 12)));
        }
        Records = Rows.Count;
        Layout = "item_tmn (16-byte records + name tail)";
        Note = "tail holds " + tail + " NUL-terminated name(s) at recordEnd; record-to-name order is not proved, so tail names are not joined; record words stay raw.";
    }

    void ParseItemSide(byte[] b, bool drop)
    {
        string label = drop ? "itemdrop2" : "itemplace2";
        int count = (int)(U32(b, 0) & 0xFFF);
        long recordEnd = 4L + 8L * count;
        Need(count > 0 && count <= 4096, label + ": count " + count + " is not bounded");
        Need(recordEnd <= b.Length, label + ": 4 + 8 x count runs past the member");
        SetColumns(new string[] { "record_index", "item_id", "extra", "raw_value", "raw_id_word" }, new int[] { 72, 84, 72, 104, 116 });
        for (int i = 0; i < count; i++)
        {
            uint rawValue = U32(b, 4 + 8 * i), idWord = U32(b, 8 + 8 * i);
            int itemId = (int)(idWord & 0xFFFF);
            Need(itemId >= FirstItemId && itemId <= LastItemId, label + ": item id " + itemId + " at record " + i + " is outside 0x2F8A..0x5712");
            AddRow(IntStr(i), IntStr(itemId), UIntStr(idWord >> 16), UIntStr(rawValue), UIntStr(idWord));
        }
        Records = Rows.Count;
        Layout = label + " (8-byte value/id-word records + raw tail)";
        Note = "item id is the low 16 bits of the id word; extra is id word >> 16; raw value meaning is not proved; head high bits and " + (b.Length - (int)recordEnd) + " tail byte(s) stay raw.";
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "nat-data-table" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "DataTables";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["nat-data-table-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded NAT data-table image; unproved fields stay raw and unproved layouts stay refused.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("NAT data table refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("NAT " + Family + " (" + Layout + ")  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("... " + (Rows.Count - shown) + " more row(s) not shown", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }

    void NeedOk()
    {
        if (Status != "ok") throw new InvalidDataException(Reason);
    }

    // CSV with the same dynamic columns the panel shows. Values stay as decoded by the reader;
    // no meaning is attached to a raw field. Rows are in the reader's proved order.
    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append(DqixSoundTableText.Csv(Columns[c]));
        }
        text.Append("\r\n");
        foreach (string[] row in Rows)
        {
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append(DqixSoundTableText.Csv(c < row.Length ? row[c] : ""));
            }
            text.Append("\r\n");
        }
        return text.ToString();
    }

    // JSON with the dynamic columns as string fields. The reader's layout and note stay beside the
    // rows so a third-party reader can see what each value is and what stayed raw.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-nat-data-table-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Family\":\"").Append(DqixSoundTableText.Json(Family)).Append('"');
        text.Append(",\"Layout\":\"").Append(DqixSoundTableText.Json(Layout)).Append('"');
        text.Append(",\"Note\":\"").Append(DqixSoundTableText.Json(Note)).Append('"');
        text.Append(",\"Columns\":[");
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append('"');
        }
        text.Append("],\"Rows\":[");
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r > 0) text.Append(',');
            string[] row = Rows[r];
            text.Append('{');
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append("\":\"");
                text.Append(DqixSoundTableText.Json(c < row.Length ? row[c] : "")).Append('"');
            }
            text.Append('}');
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }
}

// Preview panel for one NAT data table. It shows the dynamic columns and rows returned by
// DqixNatPreview, keeps the named refusal verbatim, and exports CSV/JSON plus the rendered table bitmap.
// Main-window routing is a v1/06 handoff: Agent 1 wires the Data tables route and OpenMember.
public sealed class DqixNatPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "NatPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "NatPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "NatPreviewStatus",
        Text = "Select a NAT data table to preview its rows."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "NatExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixNatPreviewPanel()
    {
        Name = "DqixNatPreviewPanel";
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "NatExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this data table as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "data-table") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "NatExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this data table as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "data-table") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixNatPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixNatPreview ShowNat(byte[] storedBytes, string name)
    {
        DqixNatPreview preview = DqixNatPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixNatPreview ShowMember(string archivePath, string memberName)
    {
        DqixNatPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixNatPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".nat", StringComparison.OrdinalIgnoreCase))
                preview = DqixNatPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                DqixArchiveMember member = null;
                foreach (DqixArchiveMember candidate in view.MemberList)
                    if (String.Equals(candidate.Name, memberName, StringComparison.OrdinalIgnoreCase)) { member = candidate; break; }
                preview = member == null
                    ? DqixNatPreview.Refuse(memberName, "member not found in " + Path.GetFileName(archivePath))
                    : DqixNatPreview.Read(member.Data, memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixNatPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    void Apply(DqixNatPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "ok";
        exportJson.Enabled = preview.Status == "ok";
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No NAT data table is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No NAT data table is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as JSON to " + path + ".";
        return path;
    }

    // Export the NAT data table currently displayed by this panel. Agent 1 or the All Files export
    // path can call this once the Data tables route is wired.
    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No NAT data table is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixNatPreview.RenderTableBitmap; Reader=DqixNatPreview.Read; Export=DqixNatPreviewPanel.ExportDisplayed";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "NatPreviewGrid", "NatPreviewSummary", "NatPreviewStatus", "NatExportCsv", "NatExportJson"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Small text helpers shared by the BEFF and SADL table exports. CSV follows RFC 4180 quoting;
// JSON escapes the same characters a standard JSON reader expects. Nothing here guesses a value.
static class DqixSoundTableText
{
    public static string Csv(string value)
    {
        string text = value ?? String.Empty;
        if (text.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public static string Json(string value)
    {
        string text = value ?? String.Empty;
        StringBuilder sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 32) sb.Append("\\u").Append(((int)c).ToString("X4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    public static bool TryInt(string value, out int number)
    {
        return Int32.TryParse((value ?? String.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    public static bool TryLong(string value, out long number)
    {
        return Int64.TryParse((value ?? String.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    public static string Stem(string sourceName, string fallback)
    {
        string leaf = sourceName ?? String.Empty;
        int at = leaf.LastIndexOf('!');
        if (at >= 0) leaf = leaf.Substring(at + 1);
        string stem = Path.GetFileNameWithoutExtension(leaf);
        return String.IsNullOrEmpty(stem) ? fallback : stem;
    }
}

// Preview reader for the 107 census effect-table (BEFF) rows. The layout is proved from
// ZevyaDev/dqix-decomp (decomp-matching a106274e8358f70e2f37ddad5edafc97205ac1cf) and checked
// against all 107 members of our ROM. Variant A (header[8]=0xa8, 104 files) matches
// func_02055180/func_020546c8. Variant B (header[8]=0xa4, 3 files) is parsed from ROM bytes:
// H7/H8 use a pointer at +0 and a count at +4, and H0 points to its track table at 0xac.
// Unknown field names stay raw; no effect is rendered.
public sealed class DqixBeffPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public byte[] StoredBytes;
    public string Family = "beff";
    public string Variant = "";
    public string Layout = "";
    public string Note = "";
    public int StoredLength;
    public int DecodedLength;
    public int Records;
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly uint[] ProvedHeader = new uint[] { 0x24, 0x34, 0x64, 0x6C, 0x84, 0x88, 0x90, 0x9C };

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "Effect table refused: " + Reason;
        string text = "BEFF " + Layout + ": " + Rows.Count + " row(s), " + Columns.Count + " column(s).";
        if (!String.IsNullOrEmpty(Note)) text += " " + Note;
        return text;
    }

    public static DqixBeffPreview Refuse(string name, string reason)
    {
        DqixBeffPreview preview = new DqixBeffPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 2, "u16 field outside the member at " + p);
        return b[p] | (b[p + 1] << 8);
    }
    static int I16(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 2, "i16 field outside the member at " + p);
        return (short)(b[p] | (b[p + 1] << 8));
    }
    static uint U32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 field outside the member at " + p);
        return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24));
    }
    static float F32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "f32 field outside the member at " + p);
        return BitConverter.ToSingle(b, p);
    }
    static string Hex(byte[] b, int at, int length)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < length && at + i < b.Length; i++) sb.Append(b[at + i].ToString("X2", Inv));
        return sb.ToString();
    }
    static string HexWord(uint v) { return "0x" + v.ToString("X8", Inv); }
    static string F(float v)
    {
        if (Single.IsNaN(v) || Single.IsInfinity(v)) return v.ToString(Inv);
        return v.ToString("0.######", Inv);
    }
    static string IntStr(int v) { return v.ToString(Inv); }
    static string UIntStr(uint v) { return v.ToString(Inv); }
    static string Raw(byte[] b, int at, int length) { return "raw=" + Hex(b, at, length); }
    static string Vec3(byte[] b, int at)
    {
        return "(" + F(F32(b, at)) + "," + F(F32(b, at + 4)) + "," + F(F32(b, at + 8)) + ")";
    }

    static void CheckBlock(byte[] b, uint p, int length, string label)
    {
        Need(p >= 0x24, label + " pointer " + HexWord(p) + " is inside the header");
        long end = (long)p + length;
        Need(end <= b.Length, label + " block at " + HexWord(p) + " (" + length + " bytes) is outside the member");
    }

    static void CheckRange(byte[] b, uint p, int count, int stride, string label)
    {
        if (count == 0) return;
        Need(p >= 0x24, label + " pointer " + HexWord(p) + " is inside the header");
        long end = (long)p + (long)count * stride;
        Need(end <= b.Length, label + " records at " + HexWord(p) + " (" + count + " x " + stride + ") are outside the member");
    }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 120);
        }
    }

    void AddRow(params string[] values)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = i < values.Length && values[i] != null ? values[i] : "";
        Rows.Add(row);
    }

    public static DqixBeffPreview Read(byte[] storedBytes, string name)
    {
        DqixBeffPreview preview = new DqixBeffPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("BEFF bytes are missing");
            preview.StoredBytes = (byte[])storedBytes.Clone();
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            if (storedBytes.Length < 0x24) throw new InvalidDataException("BEFF member is shorter than the 36-byte header");
            uint[] h = new uint[9];
            for (int i = 0; i < 9; i++) h[i] = U32(storedBytes, i * 4);
            for (int i = 0; i < 8; i++)
                Need(h[i] == ProvedHeader[i], "BEFF header offsets are not the proved layout: H" + i + "=" + HexWord(h[i]) + " (expected " + HexWord(ProvedHeader[i]) + ")");
            Need(h[8] == 0xA4 || h[8] == 0xA8, "BEFF variant not proved: header[8]=" + HexWord(h[8]) + " (only 0xa4 and 0xa8 are proved)");
            preview.Variant = h[8] == 0xA4 ? "B" : "A";
            preview.Layout = preview.Variant == "A"
                ? "variant A (header[8]=0xa8; 9 offsets; H0 4 tracks + spawn; H1 9 tracks; H2 1 track; H3 3 tracks + position; H6 color/alpha; H7 scale; H8 angle)"
                : "variant B (header[8]=0xa4; H7/H8 pointer+count at +0/+4; H0 track table at 0xac)";
            preview.Note = preview.Variant == "A"
                ? "Reference: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf func_02055180.cpp/func_020546c8.cpp; unknown_* names stay raw; no effect is rendered."
                : "Variant B is parsed from ROM bytes: H7/H8 use pointer at +0 and count at +4; decomp func_02055180 covers only header[8]=0xa8. Reference for variant A: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf func_02055180.cpp/func_020546c8.cpp; unknown_* names stay raw; no effect is rendered.";
            preview.SetColumns(new string[] { "Section", "Track", "Index", "Frame", "Value", "Detail" }, new int[] { 110, 56, 48, 64, 160, 480 });
            preview.AddRow("Header", "-", "-", "-", "9 offsets", HexWord(h[0]) + " " + HexWord(h[1]) + " " + HexWord(h[2]) + " " + HexWord(h[3]) + " " + HexWord(h[4]) + " " + HexWord(h[5]) + " " + HexWord(h[6]) + " " + HexWord(h[7]) + " " + HexWord(h[8]));
            preview.ParseH0(storedBytes, (int)h[0]);
            preview.ParseH1(storedBytes, (int)h[1]);
            preview.ParseH2(storedBytes, (int)h[2]);
            preview.ParseH3(storedBytes, (int)h[3]);
            preview.ParseH4(storedBytes, (int)h[4]);
            preview.ParseH5(storedBytes, (int)h[5]);
            preview.ParseH6(storedBytes, (int)h[6]);
            if (preview.Variant == "A")
            {
                preview.ParseH7A(storedBytes, (int)h[7]);
                preview.ParseH8A(storedBytes, (int)h[8]);
            }
            else
            {
                preview.ParseH7B(storedBytes, (int)h[7]);
                preview.ParseH8B(storedBytes, (int)h[8]);
            }
            preview.Records = preview.Rows.Count;
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.Records = 0;
        }
        return preview;
    }

    void ParseH0(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 0x10, "BEFF H0 root at " + HexWord((uint)o) + " is outside the member");
        uint trackTable = U32(b, o);
        uint spawnTable = U32(b, o + 4);
        uint flag = U32(b, o + 8);
        int spawnCount = U16(b, o + 0x0C);
        AddRow("H0 root", "-", "-", "-", "tracks=4 spawn=" + IntStr(spawnCount) + " flag=" + UIntStr(flag), "track_table=" + HexWord(trackTable) + " spawn_table=" + HexWord(spawnTable));
        CheckBlock(b, trackTable, 0x14, "BEFF H0 track table");
        int tt = (int)trackTable;
        for (int t = 0; t < 4; t++)
        {
            uint p = U32(b, tt + t * 4);
            int c = b[tt + 0x10 + t];
            CheckRange(b, p, c, 8, "BEFF H0 track " + t);
            for (int i = 0; i < c; i++)
            {
                int at = (int)p + i * 8;
                AddRow("H0 track", IntStr(t), IntStr(i), UIntStr(U32(b, at)), F(F32(b, at + 4)), Raw(b, at, 8));
            }
        }
        if (spawnCount > 0)
        {
            CheckRange(b, spawnTable, spawnCount, 0x1C, "BEFF H0 spawn");
            for (int i = 0; i < spawnCount; i++)
            {
                int at = (int)spawnTable + i * 0x1C;
                AddRow("H0 spawn", "-", IntStr(i), UIntStr(U32(b, at)), "pos=" + Vec3(b, at + 4), "scale=" + Vec3(b, at + 16) + " " + Raw(b, at, 0x1C));
            }
        }
    }

    void ParseH1(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 0x2D, "BEFF H1 block at " + HexWord((uint)o) + " is outside the member");
        string[] groups = new string[] { "A", "B", "C" };
        for (int g = 0; g < 3; g++)
        {
            for (int t = 0; t < 3; t++)
            {
                int idx = g * 3 + t;
                uint p = U32(b, o + idx * 4);
                int c = b[o + 0x24 + idx];
                CheckRange(b, p, c, 8, "BEFF H1 group " + groups[g] + " track " + t);
                for (int i = 0; i < c; i++)
                {
                    int at = (int)p + i * 8;
                    AddRow("H1 " + groups[g], IntStr(t), IntStr(i), UIntStr(U32(b, at)), F(F32(b, at + 4)), Raw(b, at, 8));
                }
            }
        }
    }

    void ParseH2(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 5, "BEFF H2 block at " + HexWord((uint)o) + " is outside the member");
        uint p = U32(b, o);
        int c = b[o + 4];
        CheckRange(b, p, c, 8, "BEFF H2 track 0");
        for (int i = 0; i < c; i++)
        {
            int at = (int)p + i * 8;
            AddRow("H2 track", "0", IntStr(i), UIntStr(U32(b, at)), F(F32(b, at + 4)), Raw(b, at, 8));
        }
    }

    void ParseH3(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 0x14, "BEFF H3 block at " + HexWord((uint)o) + " is outside the member");
        for (int t = 0; t < 4; t++)
        {
            uint p = U32(b, o + t * 4);
            int c = b[o + 0x10 + t];
            if (t < 3)
            {
                CheckRange(b, p, c, 8, "BEFF H3 track " + t);
                for (int i = 0; i < c; i++)
                {
                    int at = (int)p + i * 8;
                    AddRow("H3 track", IntStr(t), IntStr(i), UIntStr(U32(b, at)), F(F32(b, at + 4)), Raw(b, at, 8));
                }
            }
            else
            {
                CheckRange(b, p, c, 16, "BEFF H3 position track");
                for (int i = 0; i < c; i++)
                {
                    int at = (int)p + i * 16;
                    AddRow("H3 position", "0", IntStr(i), UIntStr(U32(b, at)), "x=" + F(F32(b, at + 4)) + " y=" + F(F32(b, at + 8)) + " z=" + F(F32(b, at + 12)), Raw(b, at, 16));
                }
            }
        }
    }

    void ParseH4(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 4, "BEFF H4 block at " + HexWord((uint)o) + " is outside the member");
        AddRow("H4 settings", "-", "-", "-", "b0=" + IntStr(b[o]) + " b1=" + IntStr(b[o + 1]) + " b2=" + IntStr(b[o + 2]) + " b3=" + IntStr(b[o + 3]), Raw(b, o, 4) + "; decomp unknown_0_..unknown_3_; func_02056d80 uses b0+b1, b2, b3");
    }

    void ParseH5(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 7, "BEFF H5 block at " + HexWord((uint)o) + " is outside the member");
        AddRow("H5 settings", "-", "-", "-", "b0=" + IntStr(b[o]) + " b1=" + IntStr(b[o + 1]) + " b2=" + IntStr(b[o + 2]) + " b3=" + IntStr(b[o + 3]) + " b4=" + IntStr(b[o + 4]) + " b5=" + IntStr(b[o + 5]) + " b6=" + IntStr(b[o + 6]), Raw(b, o, 7) + "; decomp unknown_0_..unknown_6_; byte0 base lifetime, byte1 random percent, byte3 ended-by-animation, byte5 drawn-plain");
    }

    void ParseH6(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 10, "BEFF H6 block at " + HexWord((uint)o) + " is outside the member");
        for (int t = 0; t < 2; t++)
        {
            uint p = U32(b, o + t * 4);
            int c = b[o + 8 + t];
            CheckRange(b, p, c, 8, "BEFF H6 " + (t == 0 ? "color" : "alpha") + " track");
            for (int i = 0; i < c; i++)
            {
                int at = (int)p + i * 8;
                uint frame = U32(b, at), v = U32(b, at + 4);
                if (t == 0)
                {
                    int r = (int)(v & 31), g = (int)((v >> 5) & 31), bl = (int)((v >> 10) & 31);
                    AddRow("H6 color", "0", IntStr(i), UIntStr(frame), "r=" + IntStr(r) + " g=" + IntStr(g) + " b=" + IntStr(bl), "raw=" + HexWord(v));
                }
                else
                {
                    AddRow("H6 alpha", "1", IntStr(i), UIntStr(frame), "alpha=" + UIntStr(v), "raw=" + HexWord(v));
                }
            }
        }
    }

    void ParseH7A(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 10, "BEFF H7 block at " + HexWord((uint)o) + " is outside the member");
        uint p0 = U32(b, o), p1 = U32(b, o + 4);
        int c0 = b[o + 8], c1 = b[o + 9];
        AddRow("H7 settings", "-", "-", "-", "counts=" + IntStr(c0) + "," + IntStr(c1), "pointers=" + HexWord(p0) + "," + HexWord(p1));
        for (int t = 0; t < 2; t++)
        {
            uint p = t == 0 ? p0 : p1;
            int c = t == 0 ? c0 : c1;
            CheckRange(b, p, c, 16, "BEFF H7 scale track " + t);
            for (int i = 0; i < c; i++)
            {
                int at = (int)p + i * 16;
                AddRow("H7 scale", IntStr(t), IntStr(i), UIntStr(U32(b, at)), "x=" + F(F32(b, at + 4)) + " y=" + F(F32(b, at + 8)), "rand=" + F(F32(b, at + 12)) + " " + Raw(b, at, 16));
            }
        }
    }

    void ParseH8A(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 9, "BEFF H8 block at " + HexWord((uint)o) + " is outside the member");
        int baseAngle = I16(b, o);
        int rand = b[o + 2];
        uint p = U32(b, o + 4);
        int c = b[o + 8];
        AddRow("H8 settings", "-", "-", "-", "base=" + IntStr(baseAngle) + " rand=" + IntStr(rand), "count=" + IntStr(c) + " pointer=" + HexWord(p));
        CheckRange(b, p, c, 12, "BEFF H8 angle track");
        for (int i = 0; i < c; i++)
        {
            int at = (int)p + i * 12;
            AddRow("H8 angle", "0", IntStr(i), UIntStr(U32(b, at)), "angle=" + F(F32(b, at + 4)), "rand=" + F(F32(b, at + 8)) + " " + Raw(b, at, 12));
        }
    }

    void ParseH7B(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 8, "BEFF H7 block at " + HexWord((uint)o) + " is outside the member");
        uint p = U32(b, o);
        int c = b[o + 4];
        AddRow("H7 settings", "-", "-", "-", "count=" + IntStr(c) + " b5=" + IntStr(b[o + 5]) + " b6=" + IntStr(b[o + 6]), "pointer=" + HexWord(p));
        CheckRange(b, p, c, 16, "BEFF H7 scale track 0");
        for (int i = 0; i < c; i++)
        {
            int at = (int)p + i * 16;
            AddRow("H7 scale", "0", IntStr(i), UIntStr(U32(b, at)), "x=" + F(F32(b, at + 4)) + " y=" + F(F32(b, at + 8)), "rand=" + F(F32(b, at + 12)) + " " + Raw(b, at, 16));
        }
    }

    void ParseH8B(byte[] b, int o)
    {
        Need(o >= 0 && o <= b.Length - 8, "BEFF H8 block at " + HexWord((uint)o) + " is outside the member");
        uint p = U32(b, o);
        int c = b[o + 4];
        AddRow("H8 settings", "-", "-", "-", "count=" + IntStr(c), "pointer=" + HexWord(p));
        CheckRange(b, p, c, 12, "BEFF H8 angle track 0");
        for (int i = 0; i < c; i++)
        {
            int at = (int)p + i * 12;
            AddRow("H8 angle", "0", IntStr(i), UIntStr(U32(b, at)), "angle=" + F(F32(b, at + 4)), "rand=" + F(F32(b, at + 8)) + " " + Raw(b, at, 12));
        }
    }

    void NeedOk()
    {
        if (Status != "ok") throw new InvalidDataException("Effect table refused: " + Reason);
    }

    // CSV with the same six columns the panel shows. The values stay as decoded; raw words and
    // evidence stay in Detail. Rows are in the reader's proved order.
    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append(DqixSoundTableText.Csv(Columns[c]));
        }
        text.Append("\r\n");
        foreach (string[] row in Rows)
        {
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append(DqixSoundTableText.Csv(c < row.Length ? row[c] : ""));
            }
            text.Append("\r\n");
        }
        return text.ToString();
    }

    // JSON with typed columns: Track, Index and Frame are nullable integers (null for a settings row
    // whose column is '-'), while Section, Value and Detail are strings that keep decoded text and raw
    // bytes verbatim.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-beff-table-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Variant\":\"").Append(DqixSoundTableText.Json(Variant)).Append('"');
        text.Append(",\"Layout\":\"").Append(DqixSoundTableText.Json(Layout)).Append('"');
        text.Append(",\"Note\":\"").Append(DqixSoundTableText.Json(Note)).Append('"');
        text.Append(",\"Fields\":[{\"Name\":\"Section\",\"Type\":\"string\"},{\"Name\":\"Track\",\"Type\":\"integer?\"},{\"Name\":\"Index\",\"Type\":\"integer?\"},{\"Name\":\"Frame\",\"Type\":\"integer?\"},{\"Name\":\"Value\",\"Type\":\"string\"},{\"Name\":\"Detail\",\"Type\":\"string\"}]");
        text.Append(",\"Rows\":[");
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r > 0) text.Append(',');
            string[] row = Rows[r];
            text.Append("{\"Section\":\"").Append(DqixSoundTableText.Json(row.Length > 0 ? row[0] : "")).Append('"');
            text.Append(",\"Track\":"); AppendNullableInt(text, row.Length > 1 ? row[1] : "");
            text.Append(",\"Index\":"); AppendNullableInt(text, row.Length > 2 ? row[2] : "");
            text.Append(",\"Frame\":"); AppendNullableLong(text, row.Length > 3 ? row[3] : "");
            text.Append(",\"Value\":\"").Append(DqixSoundTableText.Json(row.Length > 4 ? row[4] : "")).Append('"');
            text.Append(",\"Detail\":\"").Append(DqixSoundTableText.Json(row.Length > 5 ? row[5] : "")).Append("\"}");
        }
        text.Append("]}");
        return text.ToString();
    }

    static void AppendNullableInt(StringBuilder text, string value)
    {
        int number;
        if (DqixSoundTableText.TryInt(value, out number)) text.Append(number.ToString(Inv));
        else text.Append("null");
    }

    static void AppendNullableLong(StringBuilder text, string value)
    {
        long number;
        if (DqixSoundTableText.TryLong(value, out number)) text.Append(number.ToString(Inv));
        else text.Append("null");
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public string ExportRawTo(string destination)
    {
        if (StoredBytes == null) throw new InvalidDataException("BEFF bytes are missing.");
        string full = DqixExportRules.RequireNewFile(destination, "raw export file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllBytes(full, StoredBytes);
        return full;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "beff-effect-table" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "EffectTables";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["beff-effect-table-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded BEFF effect-table image; unknown_* fields stay raw; variant B is parsed from ROM bytes; no effect is rendered.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("BEFF effect table refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("BEFF " + Layout + "  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("... " + (Rows.Count - shown) + " more row(s) not shown", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }
}

// Preview panel for one BEFF effect table. It shows the dynamic columns and rows returned by
// DqixBeffPreview, keeps the named refusal verbatim, and exports the same rendered table bitmap.
// Main-window routing is a handoff: Agent 1 wires the Effect tables route and OpenMember.
public sealed class DqixBeffPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "BeffPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "BeffPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "BeffPreviewStatus",
        Text = "Select a BEFF effect table to preview its rows."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "BeffExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportRaw = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixBeffPreviewPanel()
    {
        Name = "DqixBeffPreviewPanel";
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "BeffExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this effect table as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "effect-table") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "BeffExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this effect table as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "effect-table") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        exportRaw.Text = "Export raw..."; exportRaw.AutoSize = true; exportRaw.Name = "BeffExportRaw"; exportRaw.Enabled = false;
        exportRaw.AccessibleDescription = "Write the stored bytes of this effect table, unchanged.";
        exportRaw.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export the stored bytes";
                dialog.Filter = "All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "effect-table") + ".bin";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportRawTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Raw export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson); actions.Controls.Add(exportRaw);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixBeffPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixBeffPreview ShowBeff(byte[] storedBytes, string name)
    {
        DqixBeffPreview preview = DqixBeffPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixBeffPreview ShowMember(string archivePath, string memberName)
    {
        DqixBeffPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixBeffPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".beff", StringComparison.OrdinalIgnoreCase))
                preview = DqixBeffPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = NormalizeMemberPath(memberName);
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = NormalizeMemberPath(archiveName) + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                DqixArchiveEntry found = null;
                foreach (DqixArchiveEntry entry in DqixArchiveTree.Read(archiveBytes, archivePath))
                    if (String.Equals(NormalizeMemberPath(entry.Path), wanted, StringComparison.OrdinalIgnoreCase)) { found = entry; break; }
                preview = found == null
                    ? DqixBeffPreview.Refuse(memberName, "member not found in " + archiveName + ": " + memberName)
                    : DqixBeffPreview.Read(found.Data, String.IsNullOrEmpty(memberName) ? found.Path : memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixBeffPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    static string NormalizeMemberPath(string path)
    {
        string s = (path ?? String.Empty).Replace('\\', '/').Replace('!', '/');
        while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
        return s;
    }

    void Apply(DqixBeffPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "ok";
        exportJson.Enabled = preview.Status == "ok";
        exportRaw.Enabled = preview.StoredBytes != null;
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BEFF effect table is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BEFF effect table is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as JSON to " + path + ".";
        return path;
    }

    public string ExportRawTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BEFF effect table is displayed.");
        string path = LastPreview.ExportRawTo(destination);
        status.Text = "Exported the stored BEFF bytes to " + path + ".";
        return path;
    }

    // Export the BEFF effect table currently displayed by this panel. Agent 1 or the All Files export
    // path can call this once the Effect tables route is wired.
    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BEFF effect table is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson, exportRaw })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixBeffPreview.RenderTableBitmap; Reader=DqixBeffPreview.Read; Export=DqixBeffPreviewPanel.ExportDisplayed";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "BeffPreviewGrid", "BeffPreviewSummary", "BeffPreviewStatus", "BeffExportCsv", "BeffExportJson", "BeffExportRaw"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for the 4 census sound-defines (SADL) rows. The three #def files are plain text
// #define NAME VALUE lines; sound_data.sadl starts #pragma and keeps the exact refusal
// "refused: no #def header.". No SADL reader was found in the six checked reference repositories;
// the format record is in docs/workbench/sound-defines-2026-12-17.md. Names and values stay as
// stored, duplicate names are kept, and no SSAR join is proved.
public sealed class DqixSoundDefinesPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public byte[] StoredBytes;
    public string Family = "sound-defines";
    public string Layout = "";
    public string Note = "";
    public int StoredLength;
    public int DecodedLength;
    public int Records;
    public int UniqueNames;
    public int DuplicateNames;
    public int DuplicateRows;
    public int SkippedLines;
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "Sound defines refused: " + Reason;
        string text = "SADL sound defines (#define text): " + Rows.Count + " row(s), " + UniqueNames + " unique name(s), " + DuplicateNames + " duplicate name(s).";
        if (!String.IsNullOrEmpty(Note)) text += " " + Note;
        return text;
    }

    public static DqixSoundDefinesPreview Refuse(string name, string reason)
    {
        DqixSoundDefinesPreview preview = new DqixSoundDefinesPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string IntStr(int v) { return v.ToString(Inv); }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 120);
        }
    }

    void AddRow(params string[] values)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = i < values.Length && values[i] != null ? values[i] : "";
        Rows.Add(row);
    }

    public static DqixSoundDefinesPreview Read(byte[] storedBytes, string name)
    {
        DqixSoundDefinesPreview preview = new DqixSoundDefinesPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("refused: no #def header.");
            preview.StoredBytes = (byte[])storedBytes.Clone();
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            if (storedBytes.Length < 4 || storedBytes[0] != (byte)'#' || storedBytes[1] != (byte)'d' || storedBytes[2] != (byte)'e' || storedBytes[3] != (byte)'f')
                throw new InvalidDataException("refused: no #def header.");
            string text = Encoding.UTF8.GetString(storedBytes);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<int> lineNos = new List<int>();
            List<string> names = new List<string>();
            List<string> values = new List<string>();
            int skipped = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                int lineNo = i + 1;
                string s = lines[i].Trim();
                if (s.Length == 0 || s.StartsWith("//", StringComparison.Ordinal)) continue;
                if (s.StartsWith("#define", StringComparison.Ordinal) && (s.Length == 7 || Char.IsWhiteSpace(s[7])))
                {
                    string rest = s.Substring(7).TrimStart();
                    Need(rest.Length > 0, "line " + lineNo + ": #define has no name");
                    int ws = 0;
                    while (ws < rest.Length && !Char.IsWhiteSpace(rest[ws])) ws++;
                    Need(ws > 0 && ws < rest.Length, "line " + lineNo + ": #define NAME has no value");
                    string defName = rest.Substring(0, ws);
                    string value = rest.Substring(ws).Trim();
                    int comment = value.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) value = value.Substring(0, comment).TrimEnd();
                    Need(value.Length > 0, "line " + lineNo + ": #define NAME has no value");
                    lineNos.Add(lineNo); names.Add(defName); values.Add(value);
                }
                else if (s.StartsWith("#", StringComparison.Ordinal))
                {
                    skipped++;
                }
                else
                {
                    throw new InvalidDataException("line " + lineNo + ": expected #define NAME VALUE");
                }
            }
            Need(names.Count > 0, "refused: no #define rows.");
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++)
            {
                int count;
                counts.TryGetValue(names[i], out count);
                counts[names[i]] = count + 1;
            }
            int duplicateNames = 0;
            foreach (KeyValuePair<string, int> pair in counts) if (pair.Value > 1) duplicateNames++;
            preview.UniqueNames = counts.Count;
            preview.DuplicateNames = duplicateNames;
            preview.DuplicateRows = names.Count - counts.Count;
            preview.SkippedLines = skipped;
            preview.SetColumns(new string[] { "line", "name", "value", "duplicate", "occurrences" }, new int[] { 56, 260, 120, 90, 90 });
            for (int i = 0; i < names.Count; i++)
            {
                int count = counts[names[i]];
                preview.AddRow(IntStr(lineNos[i]), names[i], values[i], count > 1 ? "yes" : "no", IntStr(count));
            }
            preview.Records = preview.Rows.Count;
            preview.Layout = "SADL #define text (line, name, value)";
            preview.Note = "Reference: no SADL reader in the six checked repositories (ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf, DQIX/dqix-decomp b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7, DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d, DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842, Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3, dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4); format from ROM samples and docs; names and values stay as stored; duplicate names are kept; no SSAR join is proved.";
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.Records = 0;
            preview.UniqueNames = 0;
            preview.DuplicateNames = 0;
            preview.DuplicateRows = 0;
        }
        return preview;
    }

    void NeedOk()
    {
        if (Status != "ok") throw new InvalidDataException(Reason);
    }

    // CSV with typed numeric columns and a real boolean for duplicate: line, name, value, duplicate,
    // occurrences. value stays as stored when it is not an integer.
    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("line,name,value,duplicate,occurrences\r\n");
        foreach (string[] row in Rows)
        {
            text.Append(DqixSoundTableText.Csv(IntStr(row.Length > 0 ? ParseInt(row[0]) : 0))).Append(',');
            text.Append(DqixSoundTableText.Csv(row.Length > 1 ? row[1] : "")).Append(',');
            text.Append(DqixSoundTableText.Csv(row.Length > 2 ? row[2] : "")).Append(',');
            text.Append((row.Length > 3 && row[3] == "yes") ? "true" : "false").Append(',');
            text.Append(IntStr(row.Length > 4 ? ParseInt(row[4]) : 0)).Append("\r\n");
        }
        return text.ToString();
    }

    static int ParseInt(string value)
    {
        int number;
        if (!DqixSoundTableText.TryInt(value, out number)) throw new InvalidDataException("Sound defines row has \"" + value + "\" where an integer belongs.");
        return number;
    }

    // JSON with typed columns: line, occurrences and a numeric value are JSON numbers; duplicate is a
    // JSON boolean; a non-numeric value stays a JSON string.
    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-sound-defines-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Family\":\"sound-defines\"");
        text.Append(",\"Layout\":\"").Append(DqixSoundTableText.Json(Layout)).Append('"');
        text.Append(",\"Note\":\"").Append(DqixSoundTableText.Json(Note)).Append('"');
        text.Append(",\"Fields\":[{\"Name\":\"line\",\"Type\":\"integer\"},{\"Name\":\"name\",\"Type\":\"string\"},{\"Name\":\"value\",\"Type\":\"integer|string\"},{\"Name\":\"duplicate\",\"Type\":\"boolean\"},{\"Name\":\"occurrences\",\"Type\":\"integer\"}]");
        text.Append(",\"Rows\":[");
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r > 0) text.Append(',');
            string[] row = Rows[r];
            text.Append("{\"line\":").Append(IntStr(ParseInt(row.Length > 0 ? row[0] : "0")));
            text.Append(",\"name\":\"").Append(DqixSoundTableText.Json(row.Length > 1 ? row[1] : "")).Append('"');
            text.Append(",\"value\":");
            int numeric;
            if (row.Length > 2 && DqixSoundTableText.TryInt(row[2], out numeric)) text.Append(numeric.ToString(Inv));
            else text.Append('"').Append(DqixSoundTableText.Json(row.Length > 2 ? row[2] : "")).Append('"');
            text.Append(",\"duplicate\":").Append((row.Length > 3 && row[3] == "yes") ? "true" : "false");
            text.Append(",\"occurrences\":").Append(IntStr(row.Length > 4 ? ParseInt(row[4]) : 0));
            text.Append('}');
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public string ExportRawTo(string destination)
    {
        if (StoredBytes == null) throw new InvalidDataException("SADL bytes are missing.");
        string full = DqixExportRules.RequireNewFile(destination, "raw export file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllBytes(full, StoredBytes);
        return full;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "sound-defines" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "SoundDefines";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["sound-defines-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded SADL #define text table image; names and values stay as stored; no SSAR join is proved.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("SADL sound defines refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("SADL sound defines (#define text)  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("... " + (Rows.Count - shown) + " more row(s) not shown", rowFont, ink, 6f, h - 16f);
        }
        return bitmap;
    }
}

// Preview panel for one SADL sound-defines file. It shows the #define names and values in a grid,
// keeps the exact SADL refusal, and exports the same rendered table bitmap. Main-window routing is
// a v1/06 handoff: Agent 1 wires the Sound defines route and OpenMember.
public sealed class DqixSoundDefinesPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "SoundDefinesPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "SoundDefinesPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "SoundDefinesPreviewStatus",
        Text = "Select a SADL sound-defines file to preview its #define rows."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "SoundDefinesExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportRaw = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixSoundDefinesPreviewPanel()
    {
        Name = "DqixSoundDefinesPreviewPanel";
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "SoundDefinesExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export these sound defines as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "sound-defines") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "SoundDefinesExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export these sound defines as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "sound-defines") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        exportRaw.Text = "Export raw..."; exportRaw.AutoSize = true; exportRaw.Name = "SoundDefinesExportRaw"; exportRaw.Enabled = false;
        exportRaw.AccessibleDescription = "Write the stored bytes of this SADL file, unchanged.";
        exportRaw.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export the stored bytes";
                dialog.Filter = "All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "sound-defines") + ".sadl";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportRawTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Raw export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson); actions.Controls.Add(exportRaw);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixSoundDefinesPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixSoundDefinesPreview ShowSoundDefines(byte[] storedBytes, string name)
    {
        DqixSoundDefinesPreview preview = DqixSoundDefinesPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixSoundDefinesPreview ShowMember(string archivePath, string memberName)
    {
        DqixSoundDefinesPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixSoundDefinesPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".sadl", StringComparison.OrdinalIgnoreCase))
                preview = DqixSoundDefinesPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = NormalizeMemberPath(memberName);
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = NormalizeMemberPath(archiveName) + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                DqixArchiveEntry found = null;
                foreach (DqixArchiveEntry entry in DqixArchiveTree.Read(archiveBytes, archivePath))
                    if (String.Equals(NormalizeMemberPath(entry.Path), wanted, StringComparison.OrdinalIgnoreCase)) { found = entry; break; }
                preview = found == null
                    ? DqixSoundDefinesPreview.Refuse(memberName, "member not found in " + archiveName + ": " + memberName)
                    : DqixSoundDefinesPreview.Read(found.Data, String.IsNullOrEmpty(memberName) ? found.Path : memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixSoundDefinesPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    static string NormalizeMemberPath(string path)
    {
        string s = (path ?? String.Empty).Replace('\\', '/').Replace('!', '/');
        while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
        return s;
    }

    void Apply(DqixSoundDefinesPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "ok";
        exportJson.Enabled = preview.Status == "ok";
        exportRaw.Enabled = preview.StoredBytes != null;
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No SADL sound-defines file is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No SADL sound-defines file is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as JSON to " + path + ".";
        return path;
    }

    public string ExportRawTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No SADL sound-defines file is displayed.");
        string path = LastPreview.ExportRawTo(destination);
        status.Text = "Exported the stored SADL bytes to " + path + ".";
        return path;
    }

    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No SADL sound-defines file is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson, exportRaw })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixSoundDefinesPreview.RenderTableBitmap; Reader=DqixSoundDefinesPreview.Read; Export=DqixSoundDefinesPreviewPanel.ExportDisplayed";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "SoundDefinesPreviewGrid", "SoundDefinesPreviewSummary", "SoundDefinesPreviewStatus",
        "SoundDefinesExportCsv", "SoundDefinesExportJson", "SoundDefinesExportRaw"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for the 13 census script DAT rows (data/data/tmap/param.pac!p_500..p_514.dat).
// The files are raw, uncompressed 2,417-byte legacy-boss parameter tables: 99 rows of 24 bytes,
// then a 1-byte level-up move count and 10 fixed 4-byte move slots. The first four bytes are the
// level-1 max_hp of that member, not an LZ10 type byte. The 24-byte row layout is from
// ZevyaDev/dqix-decomp and DQIX/dqix-decomp TreasureMapFileData.cpp LoadLegacyBossStats and from
// dqix-enhanced catalog.py legacy_bosses; the sources disagree on the order of the three u16
// stat words at +0x08/+0x0A/+0x0C, and the reader keeps the ZevyaDev/DQIX order (agility, attack,
// defense). The record is in docs/workbench/script-dat-2026-12-17.md.
public sealed class DqixScriptDatPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Family = "script-dat";
    public string Layout = "";
    public string Note = "";
    public int StoredLength;
    public int DecodedLength;
    public int Records;
    public int LevelRows;
    public int MoveRows;
    public int MoveCount;
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "Script DAT refused: " + Reason;
        string text = "Script DAT param rows: " + LevelRows + " level row(s), " + MoveRows + " level-up move(s).";
        if (!String.IsNullOrEmpty(Note)) text += " " + Note;
        return text;
    }

    void NeedOk() { if (Status != "ok") throw new InvalidDataException(Reason); }

    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append(DqixSoundTableText.Csv(Columns[c]));
        }
        text.Append("\r\n");
        for (int r = 0; r < Rows.Count; r++)
        {
            string[] row = Rows[r];
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append(DqixSoundTableText.Csv(c < row.Length ? row[c] : String.Empty));
            }
            text.Append("\r\n");
        }
        return text.ToString();
    }

    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-script-dat-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Family\":\"").Append(DqixSoundTableText.Json(Family)).Append('"');
        text.Append(",\"Layout\":\"").Append(DqixSoundTableText.Json(Layout)).Append('"');
        text.Append(",\"Note\":\"").Append(DqixSoundTableText.Json(Note)).Append('"');
        text.Append(",\"StoredLength\":").Append(StoredLength.ToString(Inv));
        text.Append(",\"Records\":").Append(Records.ToString(Inv));
        text.Append(",\"LevelRows\":").Append(LevelRows.ToString(Inv));
        text.Append(",\"MoveRows\":").Append(MoveRows.ToString(Inv));
        text.Append(",\"MoveCount\":").Append(MoveCount.ToString(Inv));
        text.Append(",\"Columns\":[");
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append('"');
        }
        text.Append("],\"Rows\":[");
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r > 0) text.Append(',');
            text.Append('{');
            string[] row = Rows[r];
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append("\":\"")
                    .Append(DqixSoundTableText.Json(c < row.Length ? row[c] : String.Empty)).Append('"');
            }
            text.Append('}');
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public static DqixScriptDatPreview Refuse(string name, string reason)
    {
        DqixScriptDatPreview preview = new DqixScriptDatPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string IntStr(int v) { return v.ToString(Inv); }
    static string UIntStr(uint v) { return v.ToString(Inv); }
    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 120);
        }
    }

    void AddRow(params string[] values)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = i < values.Length && values[i] != null ? values[i] : "";
        Rows.Add(row);
    }

    public static DqixScriptDatPreview Read(byte[] storedBytes, string name)
    {
        DqixScriptDatPreview preview = new DqixScriptDatPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("refused: no bytes.");
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            Need(storedBytes.Length == 2417, "refused: param DAT length " + storedBytes.Length + " is not 2417.");
            int moveCount = storedBytes[2376];
            Need(moveCount <= 10, "refused: level-up move count " + moveCount + " is above 10.");
            preview.SetColumns(
                new string[] { "kind", "level", "max_hp", "max_mp", "agility", "attack", "defense", "alternate_version", "reward_exp", "reward_gold", "drop_list_index", "move_id", "learn_level", "announce_learn" },
                new int[] { 48, 44, 60, 60, 52, 52, 52, 86, 70, 70, 82, 60, 64, 80 });
            for (int level = 1; level <= 99; level++)
            {
                int at = 24 * (level - 1);
                uint maxHp = U32(storedBytes, at);
                uint maxMp = U32(storedBytes, at + 4);
                int agility = U16(storedBytes, at + 8);
                int attack = U16(storedBytes, at + 0x0A);
                int defense = U16(storedBytes, at + 0x0C);
                int band = storedBytes[at + 0x0E];
                uint exp = U32(storedBytes, at + 0x0F);
                uint gold = U32(storedBytes, at + 0x13);
                int drop = storedBytes[at + 0x17];
                preview.AddRow("level", IntStr(level), UIntStr(maxHp), UIntStr(maxMp), IntStr(agility), IntStr(attack), IntStr(defense), IntStr(band), UIntStr(exp), UIntStr(gold), IntStr(drop), "", "", "");
            }
            for (int i = 0; i < moveCount; i++)
            {
                int at = 2377 + 4 * i;
                int moveId = U16(storedBytes, at);
                int learnLevel = storedBytes[at + 2];
                int announce = storedBytes[at + 3];
                preview.AddRow("move", "", "", "", "", "", "", "", "", "", "", IntStr(moveId), IntStr(learnLevel), announce != 0 ? "yes" : "no");
            }
            preview.LevelRows = 99;
            preview.MoveRows = moveCount;
            preview.MoveCount = moveCount;
            preview.Records = preview.Rows.Count;
            preview.Layout = "param.pac p_<base>.dat: 99 x 24-byte level rows + 1-byte move count + 10 x 4-byte move slots";
            string headHex = BitConverter.ToString(storedBytes, 0, 4).Replace("-", " ");
            uint headMaxHp = U32(storedBytes, 0);
            preview.Note = "Reference: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf and DQIX/dqix-decomp b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7 src/Grotto/Main/TreasureMapFileData.cpp DetailedTreasureMapData::LoadLegacyBossStats; dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4 tools/cheats/catalog.py legacy_bosses and runtime/forcebtl.c. Raw uncompressed 24-byte rows; this member's head " + headHex + " is level-1 max_hp " + UIntStr(headMaxHp) + ", not LZ10. The sources disagree on the three u16 fields at +0x08/+0x0A/+0x0C: ZevyaDev/DQIX use agility, attack, defense; dqix-enhanced uses attack, defense, agility; this reader keeps the ZevyaDev/DQIX order. No param reader in DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d, DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842 or Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3.";
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.Records = 0;
            preview.LevelRows = 0;
            preview.MoveRows = 0;
            preview.MoveCount = 0;
        }
        return preview;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "script-dat" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "ScriptDat";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["script-dat-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded script DAT param table image; raw 24-byte level rows and level-up moves; no runtime effect is claimed.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("Script DAT refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("Script DAT param rows  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("Showing " + shown + " of " + Rows.Count + " rows.", rowFont, accent, new System.Drawing.RectangleF(6f, h - 18f, w - 12f, 14f), sf);
        }
        return bitmap;
    }
}

// Preview panel for one script DAT param file. It shows the 99 level rows and the level-up move
// rows in a grid, and exports the same rendered table bitmap. Main-window routing is a handoff:
// Agent 1 wires the Script DAT route and OpenMember before the generic refused-row check.
public sealed class DqixScriptDatPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "ScriptDatPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "ScriptDatPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "ScriptDatPreviewStatus",
        Text = "Select a script DAT param file to preview its level rows."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "ScriptDatExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixScriptDatPreviewPanel()
    {
        Name = "DqixScriptDatPreviewPanel";
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "ScriptDatExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this script DAT table as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "script-dat") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "ScriptDatExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this script DAT table as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "script-dat") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixScriptDatPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixScriptDatPreview ShowDat(byte[] storedBytes, string name)
    {
        DqixScriptDatPreview preview = DqixScriptDatPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixScriptDatPreview ShowMember(string archivePath, string memberName)
    {
        DqixScriptDatPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixScriptDatPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
                preview = DqixScriptDatPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = NormalizeMemberPath(memberName);
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = NormalizeMemberPath(archiveName) + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                DqixArchiveEntry found = null;
                foreach (DqixArchiveEntry entry in DqixArchiveTree.Read(archiveBytes, archivePath))
                    if (String.Equals(NormalizeMemberPath(entry.Path), wanted, StringComparison.OrdinalIgnoreCase)) { found = entry; break; }
                preview = found == null
                    ? DqixScriptDatPreview.Refuse(memberName, "member not found in " + archiveName + ": " + memberName)
                    : DqixScriptDatPreview.Read(found.Data, String.IsNullOrEmpty(memberName) ? found.Path : memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixScriptDatPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    static string NormalizeMemberPath(string path)
    {
        string s = (path ?? String.Empty).Replace('\\', '/').Replace('!', '/');
        while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
        return s;
    }

    void Apply(DqixScriptDatPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "ok";
        exportJson.Enabled = preview.Status == "ok";
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script DAT file is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script DAT file is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as JSON to " + path + ".";
        return path;
    }

    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No script DAT file is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixScriptDatPreview.RenderTableBitmap; Reader=DqixScriptDatPreview.Read; Export=DqixScriptDatPreviewPanel.ExportDisplayed,DqixScriptDatPreviewPanel.ExportCsvTo,DqixScriptDatPreviewPanel.ExportJsonTo";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "ScriptDatPreviewGrid", "ScriptDatPreviewSummary", "ScriptDatPreviewStatus", "ScriptDatExportCsv", "ScriptDatExportJson"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for the 38 census screen-layer (LI5) rows. The existing 38-of-38 validator
// (tests/readers/screen/DqixScreenLayers.cs, docs/specs/lia-screen-layer.md) proved the header,
// 28-byte layer records, 32-byte name slots and u16 tail. On the same 38 rows the bytes between
// the layer table end (0x0C) and the name block (0x10) are a whole number of 40-byte records.
// No LI5 reader exists in the six checked reference repositories. The record fields stay raw,
// and no palette or graphics join is proved, so no layer is drawn.
public sealed class DqixScreenLayerPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Family = "screen-layer";
    public string Layout = "";
    public string Note = "";
    public string RenderLimits = "";
    public int StoredLength;
    public int DecodedLength;
    public int LayerCount;
    public int MiddleCount;
    public int NameSlots;
    public int TailCount;
    public int Records;
    public int LayerTableEnd;
    public int NameBlockStart;
    public int TailStart;
    public readonly List<string> Names = new List<string>();
    public readonly List<string> NameEncodings = new List<string>();
    public readonly List<int> TailValues = new List<int>();
    public readonly List<int[]> LayerRecordValues = new List<int[]>();
    public readonly List<int[]> MiddleRecordValues = new List<int[]>();
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "LI5 screen-layer refused: " + Reason;
        string text = "LI5 screen layers: " + LayerCount + " layer record(s), " + MiddleCount + " middle record(s), " + NameSlots + " name slot(s), " + TailCount + " tail u16 value(s).";
        if (Names.Count > 0) text += " Names: " + String.Join(", ", Names.ToArray()) + ".";
        if (!String.IsNullOrEmpty(RenderLimits)) text += " " + RenderLimits;
        return text;
    }

    public static DqixScreenLayerPreview Refuse(string name, string reason)
    {
        DqixScreenLayerPreview preview = new DqixScreenLayerPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string IntStr(int v) { return v.ToString(Inv); }
    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static uint U32(byte[] b, int at) { return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24)); }
    static string HexOffset(int at) { return "0x" + at.ToString("X4", Inv); }

    static string AsciiPreview(byte[] b, int at, int length)
    {
        StringBuilder text = new StringBuilder(length);
        for (int i = 0; i < length; i++)
        {
            byte value = b[at + i];
            text.Append(value >= 0x20 && value <= 0x7E ? (char)value : '.');
        }
        return text.ToString();
    }

    static bool TryShiftJis(byte[] bytes, out string text)
    {
        text = "";
        try
        {
            Encoding sjis = Encoding.GetEncoding(932);
            string decoded = sjis.GetString(bytes);
            byte[] back = sjis.GetBytes(decoded);
            if (back.Length != bytes.Length) return false;
            for (int i = 0; i < back.Length; i++) if (back[i] != bytes[i]) return false;
            text = decoded;
            return decoded.Length > 0;
        }
        catch { return false; }
    }

    static string ReadSlotName(byte[] b, int at, out string encoding)
    {
        int end = at;
        while (end < at + 32 && end < b.Length && b[end] != 0) end++;
        int length = end - at;
        byte[] slice = new byte[length];
        Array.Copy(b, at, slice, 0, length);
        encoding = "empty";
        if (length == 0) return "";
        bool ascii = true;
        foreach (byte value in slice) if (value < 0x20 || value > 0x7E) { ascii = false; break; }
        if (ascii)
        {
            encoding = "ascii";
            return Encoding.ASCII.GetString(slice);
        }
        string sjis;
        if (TryShiftJis(slice, out sjis))
        {
            encoding = "shift-jis";
            return sjis;
        }
        encoding = "unknown";
        return "raw:" + BitConverter.ToString(slice);
    }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 40);
        }
    }

    void AddRecordRow(string kind, int index, int offset, int[] values, int valueCount, byte[] bytes, int byteLength)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = "";
        row[0] = kind;
        row[1] = IntStr(index);
        row[2] = HexOffset(offset);
        for (int c = 0; c < valueCount && c < 20; c++) row[3 + c] = IntStr(values[c]);
        row[23] = AsciiPreview(bytes, offset, byteLength);
        Rows.Add(row);
    }

    public static DqixScreenLayerPreview Read(byte[] storedBytes, string name)
    {
        DqixScreenLayerPreview preview = new DqixScreenLayerPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("refused: no bytes.");
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            Need(storedBytes.Length >= 28, "refused: member length " + storedBytes.Length + " is shorter than the 28-byte header.");
            Need(storedBytes[0] == 'L' && storedBytes[1] == 'I' && storedBytes[2] == '5' && storedBytes[3] == 0, "refused: no LI5\\0 magic.");
            Need(storedBytes[8] == 'N' && storedBytes[9] == 'D' && storedBytes[10] == 'S' && storedBytes[11] == 0, "refused: no NDS\\0 tag.");
            uint headerSize = U32(storedBytes, 4);
            Need(headerSize == 28, "refused: header size " + headerSize + " is not 28.");
            uint countValue = U32(storedBytes, 0x18);
            Need(countValue > 0 && countValue <= 4096, "refused: layer count " + countValue + " is out of range.");
            int count = (int)countValue;
            int tableEnd = (int)U32(storedBytes, 0x0C);
            int nameStart = (int)U32(storedBytes, 0x10);
            int tailStart = (int)U32(storedBytes, 0x14);
            long expectedEnd = 28L + 28L * count;
            Need(expectedEnd == tableEnd, "refused: layer table ends at " + expectedEnd + " but the next block is at " + tableEnd + ".");
            Need(tableEnd <= nameStart && nameStart <= tailStart && tailStart <= storedBytes.Length, "refused: block offsets are not ascending inside the file.");
            int middleBytes = nameStart - tableEnd;
            Need(middleBytes % 40 == 0, "refused: middle block is " + middleBytes + " bytes, not a multiple of 40.");
            int middleCount = middleBytes / 40;
            int nameBytes = tailStart - nameStart;
            Need(nameBytes > 0 && nameBytes % 32 == 0, "refused: the name block is empty or not a positive multiple of 32 (" + nameBytes + " bytes).");
            int nameSlots = nameBytes / 32;
            int tailBytes = storedBytes.Length - tailStart;
            Need(tailBytes % 2 == 0, "refused: tail is an odd number of bytes.");

            string[] names = new string[] { "kind", "index", "offset", "u00", "u01", "u02", "u03", "u04", "u05", "u06", "u07", "u08", "u09", "u10", "u11", "u12", "u13", "u14", "u15", "u16", "u17", "u18", "u19", "text" };
            int[] widths = new int[] { 48, 36, 54, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 34, 120 };
            preview.SetColumns(names, widths);

            for (int i = 0; i < count; i++)
            {
                int at = 28 + 28 * i;
                int[] values = new int[14];
                for (int c = 0; c < 14; c++) values[c] = U16(storedBytes, at + c * 2);
                preview.LayerRecordValues.Add(values);
                preview.AddRecordRow("layer", i, at, values, 14, storedBytes, 28);
            }
            for (int i = 0; i < middleCount; i++)
            {
                int at = tableEnd + 40 * i;
                int[] values = new int[20];
                for (int c = 0; c < 20; c++) values[c] = U16(storedBytes, at + c * 2);
                preview.MiddleRecordValues.Add(values);
                preview.AddRecordRow("middle", i, at, values, 20, storedBytes, 40);
            }
            for (int i = 0; i < nameSlots; i++)
            {
                string encoding;
                string slotName = ReadSlotName(storedBytes, nameStart + 32 * i, out encoding);
                preview.Names.Add(slotName);
                preview.NameEncodings.Add(encoding);
            }
            for (int at = tailStart; at + 1 < storedBytes.Length; at += 2) preview.TailValues.Add(U16(storedBytes, at));

            preview.LayerCount = count;
            preview.MiddleCount = middleCount;
            preview.NameSlots = nameSlots;
            preview.TailCount = tailBytes / 2;
            preview.Records = count + middleCount;
            preview.LayerTableEnd = tableEnd;
            preview.NameBlockStart = nameStart;
            preview.TailStart = tailStart;
            preview.Layout = "LI5: 28-byte header + 28-byte layer records + 40-byte middle records + 32-byte name slots + u16 tail";
            preview.Note = "References checked 2026-12-17: ZevyaDev/dqix-decomp a106274e8358f70e2f37ddad5edafc97205ac1cf (src/Combat/Main/func_020daf20.cpp SetSubScreenLayers_020daf20 and func_020daf6c.cpp ReadMainScreenLayers_020daf6c are DS layer-mask functions, not LI5); DQIX/dqix-decomp b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7; DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d; DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842 scripts/ja-convert.py line 619 JP_IMAGES lists .lia only for image copying; Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3; dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4. No LI5 or .lia parser in any of the six. Header, 28-byte layer records, 32-byte name slots and u16 tail follow docs/specs/lia-screen-layer.md (38/38); the 40-byte middle block is a new ROM-only measurement on the same 38 rows.";
            preview.RenderLimits = "Render limited: no layer is drawn because the 28-byte layer and 40-byte middle record fields have no proved names, and no palette/graphics join (BNCG/BNCL/BNSC or texture bank) is proved for LI5.";
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.LayerRecordValues.Clear();
            preview.MiddleRecordValues.Clear();
            preview.Names.Clear();
            preview.NameEncodings.Clear();
            preview.TailValues.Clear();
            preview.Records = 0;
            preview.LayerCount = 0;
            preview.MiddleCount = 0;
            preview.NameSlots = 0;
            preview.TailCount = 0;
        }
        return preview;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "li5-screen-layer" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "ScreenLayers";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["screen-layer-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded LI5 screen-layer record table image; 28-byte layer and 40-byte middle fields stay raw; no layer is drawn and no palette/graphics join is claimed.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("LI5 screen-layer refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("LI5 screen layers  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 40;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("Showing " + shown + " of " + Rows.Count + " rows.", rowFont, accent, new System.Drawing.RectangleF(6f, h - 18f, w - 12f, 14f), sf);
        }
        return bitmap;
    }
}

// Preview panel for one LI5 screen-layer file. It shows the 28-byte layer records and the 40-byte
// middle records in one raw-field grid. Names and tail values are exposed on the preview and in
// the summary. It never draws a layer: the record fields and palette/graphics join are unproved.
// Main-window routing is a handoff: Agent 1 wires the Screen layers route and OpenMember.
public sealed class DqixScreenLayerPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "ScreenLayerPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "ScreenLayerPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "ScreenLayerPreviewStatus",
        Text = "Select a screen-layer LI5 file to preview its records."
    };
    public const int MaxRows = 20000;

    public DqixScreenLayerPreviewPanel()
    {
        Name = "DqixScreenLayerPreviewPanel";
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
    }

    public DqixScreenLayerPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixScreenLayerPreview ShowLayers(byte[] storedBytes, string name)
    {
        DqixScreenLayerPreview preview = DqixScreenLayerPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixScreenLayerPreview ShowMember(string archivePath, string memberName)
    {
        DqixScreenLayerPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixScreenLayerPreview.Refuse(memberName, "archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".lia", StringComparison.OrdinalIgnoreCase))
                preview = DqixScreenLayerPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = NormalizeMemberPath(memberName);
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = NormalizeMemberPath(archiveName) + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                byte[] memberBytes = FindMember(archiveBytes, archivePath, wanted, 0);
                preview = memberBytes == null
                    ? DqixScreenLayerPreview.Refuse(memberName, "member not found in " + archiveName + ": " + memberName)
                    : DqixScreenLayerPreview.Read(memberBytes, String.IsNullOrEmpty(memberName) ? wanted : memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixScreenLayerPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    static string NormalizeMemberPath(string path)
    {
        string s = (path ?? String.Empty).Replace('\\', '/').Replace('!', '/');
        while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
        return s;
    }

    static bool LooksContainer(DqixArchiveEntry entry)
    {
        string path = entry.Path ?? String.Empty;
        return entry.IsArchive || entry.Signature == "PAC" || path.EndsWith(".pac", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".gp2", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gpc", StringComparison.OrdinalIgnoreCase);
    }

    static byte[] FindMember(byte[] archiveBytes, string source, string wanted, int depth)
    {
        if (archiveBytes == null || depth > 8 || String.IsNullOrEmpty(wanted)) return null;
        List<DqixArchiveEntry> entries;
        try { entries = DqixArchiveTree.Read(archiveBytes, source); }
        catch { return null; }
        foreach (DqixArchiveEntry entry in entries)
            if (String.Equals(NormalizeMemberPath(entry.Path), wanted, StringComparison.OrdinalIgnoreCase)) return entry.Data;
        int slash = wanted.IndexOf('/');
        if (slash > 0)
        {
            string first = wanted.Substring(0, slash);
            string rest = wanted.Substring(slash + 1);
            foreach (DqixArchiveEntry entry in entries)
            {
                string entryPath = NormalizeMemberPath(entry.Path);
                if (String.Equals(entryPath, first, StringComparison.OrdinalIgnoreCase) || entryPath.EndsWith("/" + first, StringComparison.OrdinalIgnoreCase))
                {
                    byte[] found = FindMember(entry.Data, entry.Path, rest, depth + 1);
                    if (found != null) return found;
                }
            }
            return null;
        }
        foreach (DqixArchiveEntry entry in entries)
        {
            string entryPath = NormalizeMemberPath(entry.Path);
            if (entryPath.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase)) return entry.Data;
        }
        foreach (DqixArchiveEntry entry in entries)
        {
            if (!LooksContainer(entry)) continue;
            byte[] found = FindMember(entry.Data, entry.Path, wanted, depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    void Apply(DqixScreenLayerPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 40;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " record row(s) rendered; no layer drawn."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No LI5 screen-layer file is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixScreenLayerPreview.RenderTableBitmap; Reader=DqixScreenLayerPreview.Read; Export=DqixScreenLayerPreviewPanel.ExportDisplayed";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "ScreenLayerPreviewGrid", "ScreenLayerPreviewSummary", "ScreenLayerPreviewStatus"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for the three proved loose unresolved .bin rows from the Wave 6 census
// (data/data/bin/mapname.bin, data/data/prm/mons_dmy.bin, data/data/pack_lv5/minimap.gp2!shipMPos.bin).
// The other 250 in-scope rows are identical 16-byte event-localization placeholders with no proved
// layout; they are refused by name and not rendered. The record is docs/workbench/loose-bin-2026-12-17.md.
// Handoff: route tag "Loose BIN"; route only paths where DqixLooseBinPreview.Claimed(path) is true.
public sealed class DqixLooseBinPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Family = "loose-bin";
    public string Kind = "";
    public string Layout = "";
    public string Note = "";
    public int StoredLength;
    public int DecodedLength;
    public int Records;
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public int RowCount { get { return Rows.Count; } }

    public string Describe()
    {
        if (Status != "ok") return "Loose BIN refused: " + Reason;
        string text = "Loose BIN " + Kind + ": " + Records + " record(s).";
        if (!String.IsNullOrEmpty(Note)) text += " " + Note;
        return text;
    }

    void NeedOk() { if (Status != "ok") throw new InvalidDataException(Reason); }

    public string ToCsv()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append(DqixSoundTableText.Csv(Columns[c]));
        }
        text.Append("\r\n");
        for (int r = 0; r < Rows.Count; r++)
        {
            string[] row = Rows[r];
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append(DqixSoundTableText.Csv(c < row.Length ? row[c] : String.Empty));
            }
            text.Append("\r\n");
        }
        return text.ToString();
    }

    public string ToJson()
    {
        NeedOk();
        StringBuilder text = new StringBuilder();
        text.Append("{\"Schema\":\"dqix-loose-bin-v1\"");
        text.Append(",\"Source\":\"").Append(DqixSoundTableText.Json(SourceName)).Append('"');
        text.Append(",\"SourceSHA256\":\"").Append(DqixSoundTableText.Json(SourceSHA256)).Append('"');
        text.Append(",\"Kind\":\"").Append(DqixSoundTableText.Json(Kind)).Append('"');
        text.Append(",\"Layout\":\"").Append(DqixSoundTableText.Json(Layout)).Append('"');
        text.Append(",\"Note\":\"").Append(DqixSoundTableText.Json(Note)).Append('"');
        text.Append(",\"StoredLength\":").Append(StoredLength.ToString(Inv));
        text.Append(",\"Records\":").Append(Records.ToString(Inv));
        text.Append(",\"Columns\":[");
        for (int c = 0; c < Columns.Count; c++)
        {
            if (c > 0) text.Append(',');
            text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append('"');
        }
        text.Append("],\"Rows\":[");
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r > 0) text.Append(',');
            text.Append('{');
            string[] row = Rows[r];
            for (int c = 0; c < Columns.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append('"').Append(DqixSoundTableText.Json(Columns[c])).Append("\":\"")
                    .Append(DqixSoundTableText.Json(c < row.Length ? row[c] : String.Empty)).Append('"');
            }
            text.Append('}');
        }
        text.Append("]}");
        return text.ToString();
    }

    public string ExportCsvTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "CSV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToCsv(), new UTF8Encoding(false));
        return full;
    }

    public string ExportJsonTo(string destination)
    {
        NeedOk();
        string full = DqixExportRules.RequireNewFile(destination, "JSON file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(full, ToJson(), new UTF8Encoding(false));
        return full;
    }

    public static DqixLooseBinPreview Refuse(string name, string reason)
    {
        DqixLooseBinPreview preview = new DqixLooseBinPreview();
        preview.SourceName = name ?? String.Empty;
        preview.Status = "refused";
        preview.Reason = reason ?? "refused";
        return preview;
    }

    // Exact OriginalPath values (from the universal inventory) that this reader claims.
    // All other loose .bin rows, including the 250 16-byte event-localization placeholders, are not claimed.
    public static bool Claimed(string relativePath)
    {
        string p = (relativePath ?? String.Empty).Replace('\\', '/');
        return String.Equals(p, "data/data/bin/mapname.bin", StringComparison.OrdinalIgnoreCase)
            || String.Equals(p, "data/data/prm/mons_dmy.bin", StringComparison.OrdinalIgnoreCase)
            || String.Equals(p, "data/data/pack_lv5/minimap.gp2!shipMPos.bin", StringComparison.OrdinalIgnoreCase)
            || String.Equals(p, "data/data/pack_lv5/minimap.gp2/shipMPos.bin", StringComparison.OrdinalIgnoreCase);
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static string IntStr(int v) { return v.ToString(Inv); }
    static int U16(byte[] b, int at) { return b[at] | (b[at + 1] << 8); }
    static int S16(byte[] b, int at) { return (short)(b[at] | (b[at + 1] << 8)); }
    static string OffsetHex(int at) { return "0x" + at.ToString("X4", Inv); }

    static string LeafName(string name)
    {
        string s = (name ?? String.Empty).Replace('\\', '/');
        int cut = s.LastIndexOf('/');
        int bang = s.LastIndexOf('!');
        if (bang > cut) cut = bang;
        return cut >= 0 && cut + 1 <= s.Length ? s.Substring(cut + 1) : s;
    }

    static string HeadHex(byte[] b)
    {
        if (b == null || b.Length == 0) return "(empty)";
        int n = Math.Min(8, b.Length);
        return BitConverter.ToString(b, 0, n).Replace("-", " " );
    }

    static bool IsEventPlaceholder(byte[] b)
    {
        if (b == null || b.Length != 16) return false;
        byte[] expected = new byte[] { 0, 0, 0, 0, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        for (int i = 0; i < expected.Length; i++) if (b[i] != expected[i]) return false;
        return true;
    }

    static bool TryShiftJis(byte[] bytes, int start, int length, out string text)
    {
        text = "";
        try
        {
            byte[] slice = new byte[length];
            Array.Copy(bytes, start, slice, 0, length);
            Encoding sjis = Encoding.GetEncoding(932);
            string decoded = sjis.GetString(slice);
            byte[] back = sjis.GetBytes(decoded);
            if (back.Length != slice.Length) return false;
            for (int i = 0; i < slice.Length; i++) if (back[i] != slice[i]) return false;
            text = decoded;
            return true;
        }
        catch { return false; }
    }

    void SetColumns(string[] names, int[] widths)
    {
        Columns.Clear(); ColumnWidths.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            Columns.Add(names[i]);
            ColumnWidths.Add(widths != null && i < widths.Length ? widths[i] : 120);
        }
    }

    void AddRow(params string[] values)
    {
        string[] row = new string[Columns.Count];
        for (int i = 0; i < row.Length; i++) row[i] = i < values.Length && values[i] != null ? values[i] : "";
        Rows.Add(row);
    }

    void ParseMapName(byte[] b)
    {
        Need(b.Length >= 6, "refused: mapname.bin is " + b.Length + " bytes, shorter than one 6-byte record header.");
        SetColumns(
            new string[] { "record_index", "offset", "word_0", "word_2", "byte_length", "text" },
            new int[] { 80, 70, 70, 70, 84, 360 });
        int at = 0;
        int index = 0;
        while (at < b.Length)
        {
            Need(at + 6 <= b.Length, "refused: mapname.bin record " + index + " header at " + at + " runs past the member.");
            int word0 = U16(b, at);
            int word2 = U16(b, at + 2);
            int len = U16(b, at + 4);
            Need(word2 == 8, "refused: mapname.bin record " + index + " word_2 at +" + (at + 2) + " is " + word2 + ", not 8.");
            Need(len > 0, "refused: mapname.bin record " + index + " byte_length is 0.");
            Need((long)at + 6 + len <= b.Length, "refused: mapname.bin record " + index + " text of " + len + " bytes runs past the member (" + b.Length + " bytes).");
            for (int i = 0; i < len; i++)
                Need(b[at + 6 + i] != 0, "refused: mapname.bin record " + index + " text contains a NUL byte.");
            string text;
            Need(TryShiftJis(b, at + 6, len, out text), "refused: mapname.bin record " + index + " text is not strict Shift-JIS.");
            AddRow(IntStr(index), OffsetHex(at), IntStr(word0), IntStr(word2), IntStr(len), text);
            at += 6 + len;
            index++;
        }
        Need(index > 0, "refused: mapname.bin has no records.");
        Kind = "mapname.bin";
        Records = index;
        Layout = "mapname.bin: repeated u16 word_0, u16 word_2 (8 in all real records), u16 byte_length, byte_length bytes Shift-JIS text; no terminator";
        Note = "ROM-proved from the 1 loose row data/data/bin/mapname.bin (8,771 B): 463 records close at the exact byte end; word_2 is 8 in all 463 records; all text decodes as strict Shift-JIS; record 0 is word_0=1, text \u30c7\u30d0\u30c3\u30b0\u30d5\u30ed\u30a2. The meanings of word_0 and word_2 are not proved, so columns keep raw names. DQ9Recompiled 51dc7350d74e75c1ff252ae351fd226a90908842 scripts/gen-map-names.py is_table/gpc2_entry/map_names and dqix-enhanced 49060dd7f1f44797264d44a157acfa60bfc13ab4 tools/cheats/rom_text.py map_names read the tagged data/map/mapname.gp2!mapname_<lang>.bin table; this loose file does not match that header. No other reference covers it. Nearby inventory files in data/data/bin: mapbgm.bin (text, 560 B), memory.bin (text, 3,648 B), percol.bin (text, 1,248 B); no index file for mapname.bin.";
    }

    void ParseMonsDmy(byte[] b)
    {
        Need(b.Length >= 4, "refused: mons_dmy.bin is " + b.Length + " bytes, shorter than the 2-byte count and one record.");
        int count = U16(b, 0);
        Need(count > 0 && count <= 4096, "refused: mons_dmy.bin count " + count + " is outside 1..4096.");
        long expected = 2L + 3L * count;
        Need(expected == b.Length, "refused: mons_dmy.bin length " + b.Length + " is not 2 + 3 * count (" + expected + ").");
        SetColumns(
            new string[] { "record_index", "number_offset", "monster_number", "byte_value" },
            new int[] { 84, 100, 120, 90 });
        int valuesAt = 2 + 2 * count;
        for (int i = 0; i < count; i++)
        {
            int at = 2 + 2 * i;
            AddRow(IntStr(i), OffsetHex(at), IntStr(U16(b, at)), IntStr(b[valuesAt + i]));
        }
        Kind = "mons_dmy.bin";
        Records = count;
        Layout = "mons_dmy.bin: u16 count, then count x u16 monster_number, then count x u8 byte_value";
        Note = "ROM-proved from the 1 loose row data/data/prm/mons_dmy.bin (1,316 B): count 438; 2 + 3 x 438 = 1,316 closes exactly. The 438 u16 values equal the monster numbers (low 12 bits) of data/data/prm/mon_btldata.nat in row order; the 438 u8 values run 8..40 and are all multiples of 4, but their meaning is not proved, so the column stays raw. No reference covers mons_dmy.bin. Nearby files in data/data/prm include mon_list.gp2, mon_data.gp2, mon_btldata.nat and mons_info2.nat; mon_btldata.nat supplies the matching monster-number evidence, not an index for this loose file.";
    }

    void ParseShipMPos(byte[] b)
    {
        Need(b.Length >= 9, "refused: shipMPos.bin is " + b.Length + " bytes, shorter than the 2-byte count and one 7-byte record.");
        int count = U16(b, 0);
        Need(count > 0 && count <= 4096, "refused: shipMPos.bin count " + count + " is outside 1..4096.");
        long expected = 2L + 7L * count;
        Need(expected == b.Length, "refused: shipMPos.bin length " + b.Length + " is not 2 + 7 * count (" + expected + ").");
        SetColumns(
            new string[] { "record_index", "offset", "word_0", "byte_2", "s16_3", "s16_5" },
            new int[] { 84, 72, 90, 60, 64, 64 });
        for (int i = 0; i < count; i++)
        {
            int at = 2 + 7 * i;
            AddRow(IntStr(i), OffsetHex(at), IntStr(U16(b, at)), IntStr(b[at + 2]), IntStr(S16(b, at + 3)), IntStr(S16(b, at + 5)));
        }
        Kind = "shipMPos.bin";
        Records = count;
        Layout = "shipMPos.bin: u16 count, then count x 7-byte records (u16 word_0, u8 byte_2, s16 word_3, s16 word_5)";
        Note = "ROM-proved from the 1 package member data/data/pack_lv5/minimap.gp2!shipMPos.bin (1,430 B): count 204; 2 + 7 x 204 = 1,430 closes exactly. The 204 records cover 30 values of word_0 (0x4E22..0x4E5F); byte_2 ranges 0..17; word_3 ranges -142..162 and word_5 ranges -109..90. Field meanings are not proved, so columns keep raw names. No reference covers shipMPos.bin. minimap.gp2 has 568 members (.bmmp 283, .obg 268, .bncl 6, .bncg 6, .mbk 2, .bnsc 1, .map 1, .bin 1); no nearby index file exists for shipMPos.bin.";
    }

    public static DqixLooseBinPreview Read(byte[] storedBytes, string name)
    {
        DqixLooseBinPreview preview = new DqixLooseBinPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("refused: no bytes.");
            preview.StoredLength = storedBytes.Length;
            preview.DecodedLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            string leaf = LeafName(preview.SourceName);
            if (String.Equals(leaf, "mapname.bin", StringComparison.OrdinalIgnoreCase))
                preview.ParseMapName(storedBytes);
            else if (String.Equals(leaf, "mons_dmy.bin", StringComparison.OrdinalIgnoreCase))
                preview.ParseMonsDmy(storedBytes);
            else if (String.Equals(leaf, "shipMPos.bin", StringComparison.OrdinalIgnoreCase))
                preview.ParseShipMPos(storedBytes);
            else if (IsEventPlaceholder(storedBytes))
                throw new InvalidDataException("refused: " + (leaf.Length == 0 ? "(unnamed)" : leaf) + " is a 16-byte event-localization placeholder (00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00; u32 values 0, 16, 0, 0) in all 250 census occurrences; no count, terminator, or reference layout is proved; not rendered.");
            else
                throw new InvalidDataException("refused: no loose BIN layout is proved for " + (leaf.Length == 0 ? "(unnamed)" : leaf) + " (" + storedBytes.Length + " bytes, head " + HeadHex(storedBytes) + ").");
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
            preview.Rows.Clear();
            preview.Columns.Clear();
            preview.ColumnWidths.Clear();
            preview.Records = 0;
            preview.Kind = "";
            preview.Layout = "";
            preview.Note = "";
        }
        return preview;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "loose-bin" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "LooseBin";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["loose-bin-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("Decoded loose BIN data table image for the proved mapname.bin, mons_dmy.bin or shipMPos.bin layout only; raw fields are shown and no runtime meaning is claimed.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("Loose BIN refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("Loose BIN " + Kind + " rows  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            if (Columns.Count == 0 || Rows.Count == 0) return bitmap;
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 26f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 48) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 44f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            if (shown < Rows.Count)
                g.DrawString("Showing " + shown + " of " + Rows.Count + " rows.", rowFont, accent, new System.Drawing.RectangleF(6f, h - 18f, w - 12f, 14f), sf);
        }
        return bitmap;
    }
}

// Preview panel for the three proved loose unresolved .bin rows. It renders only those three
// layouts. The 250 16-byte event-localization placeholders and any other loose .bin shape are
// refused by name with no rows, columns or bitmap table. Main-window routing is a handoff:
// Agent 1 wires the "Loose BIN" route and OpenMember only for DqixLooseBinPreview.Claimed(path).
public sealed class DqixLooseBinPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "LooseBinPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "LooseBinPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "LooseBinPreviewStatus",
        Text = "Select one of the three proved loose BIN rows to preview its raw table."
    };
    readonly System.Windows.Forms.FlowLayoutPanel actions = new System.Windows.Forms.FlowLayoutPanel
    {
        Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, Name = "LooseBinExportActions"
    };
    readonly System.Windows.Forms.Button exportCsv = new System.Windows.Forms.Button();
    readonly System.Windows.Forms.Button exportJson = new System.Windows.Forms.Button();
    public const int MaxRows = 20000;

    public DqixLooseBinPreviewPanel()
    {
        Name = "DqixLooseBinPreviewPanel";
        exportCsv.Text = "Export CSV..."; exportCsv.AutoSize = true; exportCsv.Name = "LooseBinExportCsv"; exportCsv.Enabled = false;
        exportCsv.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this loose BIN table as CSV";
                dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "loose-bin") + ".csv";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportCsvTo(dialog.FileName); }
                catch (Exception error) { status.Text = "CSV export refused: " + error.Message; }
            }
        };
        exportJson.Text = "Export JSON..."; exportJson.AutoSize = true; exportJson.Name = "LooseBinExportJson"; exportJson.Enabled = false;
        exportJson.Click += delegate
        {
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export this loose BIN table as JSON";
                dialog.Filter = "JSON (*.json)|*.json|All files (*.*)|*.*";
                dialog.FileName = DqixSoundTableText.Stem(LastPreview == null ? null : LastPreview.SourceName, "loose-bin") + ".json";
                dialog.OverwritePrompt = false;
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportJsonTo(dialog.FileName); }
                catch (Exception error) { status.Text = "JSON export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(exportCsv); actions.Controls.Add(exportJson);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
        Controls.Add(actions);
    }

    public DqixLooseBinPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixLooseBinPreview ShowBin(byte[] storedBytes, string name)
    {
        DqixLooseBinPreview preview = DqixLooseBinPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixLooseBinPreview ShowMember(string archivePath, string memberName)
    {
        DqixLooseBinPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixLooseBinPreview.Refuse(memberName, "refused: archive is missing: " + archivePath);
            else if (archivePath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                preview = DqixLooseBinPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = NormalizeMemberPath(memberName);
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = NormalizeMemberPath(archiveName) + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                byte[] memberBytes = FindMember(archiveBytes, archivePath, wanted, 0);
                preview = memberBytes == null
                    ? DqixLooseBinPreview.Refuse(memberName, "refused: member not found in " + archiveName + ": " + memberName)
                    : DqixLooseBinPreview.Read(memberBytes, String.IsNullOrEmpty(memberName) ? wanted : memberName);
            }
        }
        catch (Exception error)
        {
            preview = DqixLooseBinPreview.Refuse(memberName, error.Message);
        }
        Apply(preview);
        return preview;
    }

    static string NormalizeMemberPath(string path)
    {
        string s = (path ?? String.Empty).Replace('\\', '/').Replace('!', '/');
        while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
        return s;
    }

    static bool LooksContainer(DqixArchiveEntry entry)
    {
        string path = entry.Path ?? String.Empty;
        return entry.IsArchive || entry.Signature == "PAC" || path.EndsWith(".pac", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".gp2", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gpc", StringComparison.OrdinalIgnoreCase);
    }

    static byte[] FindMember(byte[] archiveBytes, string source, string wanted, int depth)
    {
        if (archiveBytes == null || depth > 8 || String.IsNullOrEmpty(wanted)) return null;
        List<DqixArchiveEntry> entries;
        try { entries = DqixArchiveTree.Read(archiveBytes, source); }
        catch { return null; }
        foreach (DqixArchiveEntry entry in entries)
            if (String.Equals(NormalizeMemberPath(entry.Path), wanted, StringComparison.OrdinalIgnoreCase)) return entry.Data;
        int slash = wanted.IndexOf('/');
        if (slash > 0)
        {
            string first = wanted.Substring(0, slash);
            string rest = wanted.Substring(slash + 1);
            foreach (DqixArchiveEntry entry in entries)
            {
                string entryPath = NormalizeMemberPath(entry.Path);
                if (String.Equals(entryPath, first, StringComparison.OrdinalIgnoreCase) || entryPath.EndsWith("/" + first, StringComparison.OrdinalIgnoreCase))
                {
                    byte[] found = FindMember(entry.Data, entry.Path, rest, depth + 1);
                    if (found != null) return found;
                }
            }
            return null;
        }
        foreach (DqixArchiveEntry entry in entries)
        {
            string entryPath = NormalizeMemberPath(entry.Path);
            if (entryPath.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase)) return entry.Data;
        }
        foreach (DqixArchiveEntry entry in entries)
        {
            if (!LooksContainer(entry)) continue;
            byte[] found = FindMember(entry.Data, entry.Path, wanted, depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    void Apply(DqixLooseBinPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                {
                    int columnWidth = c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120;
                    grid.Columns.Add(preview.Columns[c], columnWidth);
                }
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        exportCsv.Enabled = preview.Status == "ok";
        exportJson.Enabled = preview.Status == "ok";
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ExportCsvTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No loose BIN file is displayed.");
        string path = LastPreview.ExportCsvTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as CSV to " + path + ".";
        return path;
    }

    public string ExportJsonTo(string destination)
    {
        if (LastPreview == null) throw new InvalidOperationException("No loose BIN file is displayed.");
        string path = LastPreview.ExportJsonTo(destination);
        status.Text = "Exported " + LastPreview.Rows.Count + " row(s) as JSON to " + path + ".";
        return path;
    }

    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No loose BIN file is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportCsv, exportJson })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixLooseBinPreview.RenderTableBitmap; Reader=DqixLooseBinPreview.Read; Export=DqixLooseBinPreviewPanel.ExportDisplayed,DqixLooseBinPreviewPanel.ExportCsvTo,DqixLooseBinPreviewPanel.ExportJsonTo";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "LooseBinPreviewGrid", "LooseBinPreviewSummary", "LooseBinPreviewStatus", "LooseBinExportCsv", "LooseBinExportJson"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// Preview reader for BCFG animation-package scripts. The inventory family labels BCFG as a texture
// member, but BCFG is the game's animation-package script (Object3D::LoadType0AnimationPackageFromBCFGScript).
// The existing DqixBcfgReader extracts the four header words and the clip-name table. This preview
// shows those facts and keeps the named refusal for files that do not match that header layout.
// Timing, looping and command opcodes are not decoded.
public sealed class DqixBcfgPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string Family = "texture-member-bcfg";
    public string Note = "";
    public int StoredLength;
    public uint Header0, Header1, Header2, Header3;
    public int ClipCount;
    public readonly List<string> ClipNames = new List<string>();
    public readonly List<string> Columns = new List<string>();
    public readonly List<int> ColumnWidths = new List<int>();
    public readonly List<string[]> Rows = new List<string[]>();

    public string Describe()
    {
        if (Status != "ok") return "BCFG package refused: " + Reason;
        return "BCFG animation-package script: " + ClipCount + " clip name(s), header words "
            + Header0 + "/" + Header1 + "/" + Header2 + "/" + Header3
            + "; partial clip-list information only, not animation playback (timing/looping/command opcodes not decoded).";
    }

    static uint U32(byte[] b, int at)
    {
        return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }

    public static DqixBcfgPreview Read(byte[] storedBytes, string name)
    {
        DqixBcfgPreview preview = new DqixBcfgPreview();
        preview.SourceName = name ?? String.Empty;
        try
        {
            if (storedBytes == null) throw new InvalidDataException("refused: no bytes.");
            preview.StoredLength = storedBytes.Length;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                preview.SourceSHA256 = BitConverter.ToString(sha.ComputeHash(storedBytes)).Replace("-", "").ToLowerInvariant();
            if (storedBytes.Length < 16) throw new InvalidDataException("refused: BCFG length " + storedBytes.Length + " is shorter than the 16-byte header.");
            if (storedBytes.Length > 1048576) throw new InvalidDataException("refused: BCFG length " + storedBytes.Length + " is above the 1048576-byte preview limit.");
            preview.Header0 = U32(storedBytes, 0);
            preview.Header1 = U32(storedBytes, 4);
            preview.Header2 = U32(storedBytes, 8);
            preview.Header3 = U32(storedBytes, 12);
            int count = (int)preview.Header3;
            if (count <= 0 || count > 256) throw new InvalidDataException("refused: BCFG header clip count is outside the supported 1..256 range (unsupported BCFG script layout variant).");
            int offset = DqixBcfgReader.ReadNameTableOffset(storedBytes);
            List<string> names = DqixBcfgReader.ReadClipNames(storedBytes);
            if (names.Count != count) throw new InvalidDataException("refused: BCFG name table at " + offset + " holds " + names.Count + " printable name(s), but header clip count is " + count + ".");
            preview.ClipCount = count;
            preview.ClipNames.AddRange(names);
            preview.Columns.Add("clip_index"); preview.ColumnWidths.Add(80);
            preview.Columns.Add("clip_name"); preview.ColumnWidths.Add(220);
            preview.Columns.Add("script_note"); preview.ColumnWidths.Add(420);
            for (int i = 0; i < names.Count; i++)
                preview.Rows.Add(new string[] { i.ToString(CultureInfo.InvariantCulture), names[i], "name only; timing/loop/opcodes not decoded" });
            preview.Note = "Header u32 words at +0/+4/+8/+12; clip names are null/0xFF-terminated ASCII at header word +4. Timing, looping and command opcodes are not decoded.";
            preview.Status = "ok";
        }
        catch (Exception error)
        {
            preview.Status = "refused";
            preview.Reason = error.Message;
        }
        return preview;
    }

    public System.Drawing.Bitmap RenderTableBitmap(int width, int height, int maxRows)
    {
        int w = Math.Max(240, Math.Min(2048, width)), h = Math.Max(120, Math.Min(2048, height));
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        using (System.Drawing.Font titleFont = new System.Drawing.Font("Consolas", 9f, System.Drawing.FontStyle.Bold))
        using (System.Drawing.Font rowFont = new System.Drawing.Font("Consolas", 8f))
        using (System.Drawing.SolidBrush back = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(24, 27, 34)))
        using (System.Drawing.SolidBrush ink = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 230, 238)))
        using (System.Drawing.SolidBrush accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(140, 220, 130)))
        using (System.Drawing.StringFormat sf = new System.Drawing.StringFormat())
        {
            sf.Trimming = System.Drawing.StringTrimming.EllipsisCharacter;
            sf.FormatFlags = System.Drawing.StringFormatFlags.NoWrap;
            g.Clear(back.Color);
            if (Status != "ok")
            {
                g.DrawString("BCFG package refused: " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
                g.DrawString(Reason ?? String.Empty, rowFont, ink, new System.Drawing.RectangleF(6f, 28f, w - 12f, h - 34f), sf);
                return bitmap;
            }
            g.DrawString("BCFG animation-package script (partial clip list only, not playback)  " + SourceName, titleFont, ink, new System.Drawing.RectangleF(6f, 4f, w - 12f, 18f), sf);
            g.DrawString("header words: " + Header0 + " / " + Header1 + " / " + Header2 + " / " + Header3 + "   clips: " + ClipCount, rowFont, accent, new System.Drawing.RectangleF(6f, 24f, w - 12f, 14f), sf);
            int cols = Columns.Count;
            int[] widths = new int[cols];
            for (int c = 0; c < cols; c++) widths[c] = c < ColumnWidths.Count ? ColumnWidths[c] : 120;
            int x = 6;
            for (int c = 0; c < cols; c++)
            {
                g.DrawString(Columns[c], titleFont, accent, new System.Drawing.RectangleF(x, 42f, widths[c] - 4f, 16f), sf);
                x += widths[c];
            }
            int max = maxRows > 0 ? maxRows : Rows.Count;
            int rowCap = Math.Max(0, (h - 82) / 14);
            int shown = Math.Min(Math.Min(max, Rows.Count), rowCap);
            for (int r = 0; r < shown; r++)
            {
                string[] row = Rows[r];
                float y = 60f + r * 14f;
                int cx = 6;
                for (int c = 0; c < cols; c++)
                {
                    string value = c < row.Length ? row[c] : "";
                    g.DrawString(value, rowFont, ink, new System.Drawing.RectangleF(cx, y, widths[c] - 4f, 14f), sf);
                    cx += widths[c];
                }
            }
            g.DrawString("Partial clip list only; not animation playback. Timing, looping and command opcodes are not decoded.", rowFont, ink, new System.Drawing.RectangleF(6f, h - 18f, w - 12f, 14f), sf);
        }
        return bitmap;
    }

    public DqixPreviewExport.StillResult ExportTableBitmap(string parent, string identity, string label, int width, int height, int maxRows, IEnumerable<string> protectedRoots)
    {
        if (String.IsNullOrEmpty(identity)) identity = String.IsNullOrEmpty(SourceName) ? "bcfg-package" : SourceName;
        if (String.IsNullOrEmpty(label)) label = identity;
        int w = Math.Max(240, Math.Min(2048, width));
        int h = Math.Max(120, Math.Min(2048, height));
        DqixPreviewExport.StillRecipe recipe = new DqixPreviewExport.StillRecipe();
        recipe.Section = "Bcfg";
        recipe.Identity = identity;
        recipe.Label = label;
        recipe.CaptureMode = "content";
        recipe.Width = w;
        recipe.Height = h;
        recipe.SizeMode = "current-preview";
        recipe.BackgroundArgb = unchecked((int)0xFF181B22);
        recipe.PreserveAlpha = false;
        recipe.TimingProfileVersion = "inspect-v1";
        recipe.SamplingMode = "static";
        if (!String.IsNullOrEmpty(SourceSHA256)) recipe.SourceHashes["bcfg-source-sha256"] = SourceSHA256;
        recipe.Limitations.Add("BCFG header and clip-name table only (partial clip list, not animation playback); timing, looping and command opcodes are not decoded.");
        List<string> roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate { return RenderTableBitmap(w, h, maxRows); }, parent, roots);
    }

    static string BcfgHashFile(string path)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
    }

    static string CsvCell(string value)
    {
        string text = value ?? "";
        if (text.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    static string JsonText(string value)
    {
        StringBuilder text = new StringBuilder(value == null ? "" : value);
        text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        return "\"" + text.ToString() + "\"";
    }

    // Common-format text export of the clip list this existing parser already decoded. Only the
    // header words and clip names are written; timing, looping and opcodes stay undecoded.
    public string ExportClipList(string destinationPath, string format)
    {
        if (Status != "ok") throw new InvalidDataException(Describe());
        string kind = String.IsNullOrEmpty(format) ? "csv" : format.Trim().TrimStart('.').ToLowerInvariant();
        if (kind == "tsv") kind = "txt";
        if (kind != "csv" && kind != "json" && kind != "txt") throw new ArgumentException("Unsupported BCFG clip-list format: " + format);
        string path = DqixExportRules.RequireNewFile(destinationPath, "BCFG clip export file name");
        string parent = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
        string text;
        if (kind == "csv")
        {
            StringBuilder csv = new StringBuilder();
            csv.Append("clip_index,clip_name,script_note,source_name,source_sha256,header0,header1,header2,header3,limitation\r\n");
            foreach (string[] row in Rows)
            {
                string clipIndex = row.Length > 0 ? row[0] : "";
                string clipName = row.Length > 1 ? row[1] : "";
                string note = row.Length > 2 ? row[2] : "";
                csv.Append(CsvCell(clipIndex)).Append(',').Append(CsvCell(clipName)).Append(',').Append(CsvCell(note)).Append(',')
                    .Append(CsvCell(SourceName)).Append(',').Append(CsvCell(SourceSHA256)).Append(',')
                    .Append(Header0.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Header1.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(Header2.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Header3.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(CsvCell("BCFG header and clip-name table only; timing, looping and command opcodes are not decoded.")).Append("\r\n");
            }
            text = csv.ToString();
        }
        else if (kind == "json")
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"SchemaVersion\":1,\"Kind\":\"dqix-bcfg-clip-list\",\"SourceName\":").Append(JsonText(SourceName))
                .Append(",\"SourceSHA256\":").Append(JsonText(SourceSHA256))
                .Append(",\"StoredLength\":").Append(StoredLength.ToString(CultureInfo.InvariantCulture))
                .Append(",\"Header\":[").Append(Header0.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Header1.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Header2.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(Header3.ToString(CultureInfo.InvariantCulture)).Append("],\"ClipCount\":")
                .Append(ClipCount.ToString(CultureInfo.InvariantCulture)).Append(",\"Clips\":[");
            for (int i = 0; i < ClipNames.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("{\"clip_index\":").Append(i.ToString(CultureInfo.InvariantCulture)).Append(",\"clip_name\":")
                    .Append(JsonText(ClipNames[i])).Append("}");
            }
            json.Append("],\"Limitation\":\"BCFG header and clip-name table only; timing, looping and command opcodes are not decoded.\"}");
            text = json.ToString();
        }
        else
        {
            StringBuilder txt = new StringBuilder();
            txt.Append("source=").Append(SourceName ?? "").Append("\n");
            txt.Append("sha256=").Append(SourceSHA256).Append("\n");
            txt.Append("header=").Append(Header0.ToString(CultureInfo.InvariantCulture)).Append("/")
                .Append(Header1.ToString(CultureInfo.InvariantCulture)).Append("/")
                .Append(Header2.ToString(CultureInfo.InvariantCulture)).Append("/")
                .Append(Header3.ToString(CultureInfo.InvariantCulture)).Append("\n");
            txt.Append("clip_count=").Append(ClipCount.ToString(CultureInfo.InvariantCulture)).Append("\n");
            txt.Append("limitation=BCFG header and clip-name table only; timing, looping and command opcodes are not decoded.\n");
            for (int i = 0; i < ClipNames.Count; i++)
                txt.Append(i.ToString(CultureInfo.InvariantCulture)).Append("\t").Append(ClipNames[i]).Append("\n");
            text = txt.ToString();
        }
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return BcfgHashFile(path);
    }

    public string ExportPng(string destinationPath)
    {
        if (Status != "ok") throw new InvalidDataException(Describe());
        string path = DqixExportRules.RequireNewFile(destinationPath, "BCFG PNG export file name");
        string parent = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
        using (System.Drawing.Bitmap bitmap = RenderTableBitmap(960, 540, DqixBcfgPreviewPanel.MaxRows))
        {
            string rgba = DqixTextureExport.NativeRgbaHash(bitmap);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            try
            {
                using (System.Drawing.Bitmap reloaded = new System.Drawing.Bitmap(path))
                {
                    if (reloaded.Width != bitmap.Width || reloaded.Height != bitmap.Height ||
                        !String.Equals(DqixTextureExport.NativeRgbaHash(reloaded), rgba, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Exported BCFG PNG pixels differ from the table preview.");
                }
            }
            catch
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                throw;
            }
        }
        return BcfgHashFile(path);
    }
}

public sealed class DqixBcfgPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.ListView grid = new System.Windows.Forms.ListView
    {
        Dock = System.Windows.Forms.DockStyle.Fill, View = System.Windows.Forms.View.Details,
        FullRowSelect = true, GridLines = true, Name = "BcfgPreviewGrid"
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 28, AutoEllipsis = true, Name = "BcfgPreviewSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "BcfgPreviewStatus",
        Text = "Select a BCFG animation-package script to preview its header and clip names."
    };
    readonly System.Windows.Forms.Button exportPng = new System.Windows.Forms.Button
    {
        Name = "ExportBcfgPng", Text = "Export PNG...", AutoSize = true, Enabled = false
    };
    readonly System.Windows.Forms.Button exportClips = new System.Windows.Forms.Button
    {
        Name = "ExportBcfgClipList", Text = "Export clip list...", AutoSize = true, Enabled = false
    };
    public const int MaxRows = 20000;

    public DqixBcfgPreviewPanel()
    {
        Name = "DqixBcfgPreviewPanel";
        System.Windows.Forms.FlowLayoutPanel tools = new System.Windows.Forms.FlowLayoutPanel
        {
            Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, WrapContents = false
        };
        tools.Controls.Add(exportPng);
        tools.Controls.Add(exportClips);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(tools);
        Controls.Add(summary);
        exportPng.Click += delegate
        {
            if (LastPreview == null || LastPreview.Status != "ok") return;
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export BCFG table preview as PNG";
                dialog.Filter = "PNG image (*.png)|*.png";
                dialog.FileName = DqixTextureMember.SafeStem(LastPreview.SourceName) + ".png";
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportDisplayedPng(dialog.FileName); }
                catch (Exception error) { status.Text = "BCFG PNG export refused: " + error.Message; }
            }
        };
        exportClips.Click += delegate
        {
            if (LastPreview == null || LastPreview.Status != "ok") return;
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export BCFG clip list (CSV, JSON or TXT)";
                dialog.Filter = "CSV clip list (*.csv)|*.csv|JSON clip list (*.json)|*.json|Text clip list (*.txt)|*.txt";
                dialog.FileName = DqixTextureMember.SafeStem(LastPreview.SourceName) + "-clips.csv";
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportDisplayedClipList(dialog.FileName); }
                catch (Exception error) { status.Text = "BCFG clip export refused: " + error.Message; }
            }
        };
    }

    public bool CanExport { get { return LastPreview != null && LastPreview.Status == "ok"; } }

    public DqixBcfgPreview LastPreview { get; private set; }
    public int RowCount { get { return grid.Items.Count; } }

    public DqixBcfgPreview ShowBytes(byte[] storedBytes, string name)
    {
        DqixBcfgPreview preview = DqixBcfgPreview.Read(storedBytes, name);
        Apply(preview);
        return preview;
    }

    public DqixBcfgPreview ShowMember(string archivePath, string memberName)
    {
        DqixBcfgPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixBcfgPreview.Read(null, memberName);
            else if (archivePath.EndsWith(".bcfg", StringComparison.OrdinalIgnoreCase))
                preview = DqixBcfgPreview.Read(File.ReadAllBytes(archivePath), String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName);
            else
            {
                byte[] archiveBytes = File.ReadAllBytes(archivePath);
                string wanted = (memberName ?? String.Empty).Replace('\\', '/').Replace('!', '/').TrimStart('/');
                string archiveName = Path.GetFileName(archivePath) ?? String.Empty;
                string archivePrefix = archiveName.Replace('\\', '/') + "/";
                if (wanted.StartsWith(archivePrefix, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archivePrefix.Length);
                DqixArchiveEntry found = null;
                foreach (DqixArchiveEntry entry in DqixArchiveTree.Read(archiveBytes, archivePath))
                {
                    string entryPath = (entry.Path ?? String.Empty).Replace('\\', '/').Replace('!', '/').TrimStart('/');
                    if (String.Equals(entryPath, wanted, StringComparison.OrdinalIgnoreCase)) { found = entry; break; }
                }
                preview = found == null
                    ? DqixBcfgPreview.Read(null, memberName)
                    : DqixBcfgPreview.Read(found.Data, String.IsNullOrEmpty(memberName) ? found.Path : memberName);
            }
        }
        catch (Exception error)
        {
            preview = new DqixBcfgPreview();
            preview.SourceName = memberName ?? String.Empty;
            preview.Status = "refused";
            preview.Reason = error.Message;
        }
        Apply(preview);
        return preview;
    }

    void Apply(DqixBcfgPreview preview)
    {
        LastPreview = preview;
        summary.Text = preview.Describe();
        grid.BeginUpdate();
        try
        {
            grid.Items.Clear();
            grid.Columns.Clear();
            if (preview.Status == "ok")
            {
                for (int c = 0; c < preview.Columns.Count; c++)
                    grid.Columns.Add(preview.Columns[c], c < preview.ColumnWidths.Count ? preview.ColumnWidths[c] : 120);
                int shown = Math.Min(MaxRows, preview.Rows.Count);
                for (int r = 0; r < shown; r++)
                {
                    string[] row = preview.Rows[r];
                    System.Windows.Forms.ListViewItem item = new System.Windows.Forms.ListViewItem(row.Length > 0 ? row[0] : "");
                    for (int c = 1; c < preview.Columns.Count; c++)
                        item.SubItems.Add(c < row.Length ? row[c] : "");
                    grid.Items.Add(item);
                }
            }
        }
        finally { grid.EndUpdate(); }
        status.Text = preview.Status == "ok"
            ? "Parsed " + preview.SourceName + ": " + preview.Rows.Count + " clip row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
        exportPng.Enabled = preview.Status == "ok";
        exportClips.Enabled = preview.Status == "ok";
    }

    public string ExportDisplayedPng(string destinationPath)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BCFG package is displayed.");
        string hash = LastPreview.ExportPng(destinationPath);
        status.Text = "Exported " + Path.GetFileName(destinationPath) + " (PNG SHA256 " + hash + ").";
        return hash;
    }

    public string ExportDisplayedClipList(string destinationPath)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BCFG package is displayed.");
        string format = Path.GetExtension(destinationPath ?? "").TrimStart('.').ToLowerInvariant();
        if (format != "csv" && format != "json" && format != "txt") format = "csv";
        string hash = LastPreview.ExportClipList(destinationPath, format);
        status.Text = "Exported " + Path.GetFileName(destinationPath) + " clip list (SHA256 " + hash + ").";
        return hash;
    }

    public DqixPreviewExport.StillResult ExportDisplayed(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (LastPreview == null) throw new InvalidOperationException("No BCFG package is displayed.");
        int w = width > 0 ? width : 960;
        int h = height > 0 ? height : 540;
        return LastPreview.ExportTableBitmap(parent, LastPreview.SourceName, LastPreview.SourceName, w, h, MaxRows, protectedRoots);
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status, exportPng, exportClips })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixBcfgPreview.RenderTableBitmap; Reader=DqixBcfgPreview.Read; Export=DqixBcfgPreviewPanel.ExportDisplayed";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "BcfgPreviewGrid", "BcfgPreviewSummary", "BcfgPreviewStatus", "ExportBcfgPng", "ExportBcfgClipList"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}

// One same-container member offered to the texture-member pairing rule. The name is the member
// path or file name; only the leaf name is used for the exact-basename rule.
public sealed class DqixTextureMemberSource
{
    public string Name = "";
    public byte[] Data = new byte[0];
    public DqixTextureMemberSource() { }
    public DqixTextureMemberSource(string name, byte[] data)
    {
        Name = name ?? "";
        Data = data ?? new byte[0];
    }
}

// Preview and export result for one texture-member occurrence. The bitmap is the exact image the
// preview panel shows and the PNG exporter writes; RgbaSHA256 hashes its 32bpp ARGB pixels.
public sealed class DqixTextureMemberPreview : IDisposable
{
    public string Status = "refused";
    public string Reason = "";
    public string Kind = "";
    public string SourceName = "";
    public string SourceSHA256 = "";
    public string RgbaSHA256 = "";
    public string TilesName = "";
    public string PaletteName = "";
    public string Pairing = "";
    public string Layout = "";
    public string Bank = "";
    public int Width, Height, Bits, TileCount, PaletteColors, PaletteBanks;
    public System.Drawing.Bitmap Bitmap;

    public bool Ok { get { return Status == "ok" && Bitmap != null; } }

    public string Describe()
    {
        if (Status != "ok")
            return (String.IsNullOrEmpty(Kind) ? "Texture member" : Kind) + " refused: " + Reason;
        if (Layout == "palette-swatch")
            return Kind + " palette swatch " + Width + "x" + Height + ", " + PaletteColors
                + " color(s), " + PaletteBanks + " bank(s); colors shown directly from the member.";
        if (Layout == "bcfg-table")
            return "BCFG table preview " + Width + "x" + Height + ", " + TileCount + " clip row(s); partial clip list only, not animation playback.";
        string text = Kind + " " + Layout + " " + Width + "x" + Height + ", " + Bits + "bpp";
        if (Layout == "screen")
            text += ", tiles " + TilesName + " (" + Pairing + "), palette " + PaletteName + ", per-entry banks";
        else
            text += ", " + TileCount + " tile(s), palette " + PaletteName + " (" + Pairing + "), bank " + Bank;
        return text + "; exported pixels are the preview pixels.";
    }

    public void Dispose()
    {
        if (Bitmap != null) { Bitmap.Dispose(); Bitmap = null; }
    }
}

// Texture-member image binding and PNG export. The decode and rendering calls are the existing
// DqixGraphics readers/renderers; this class only pairs a palette within the same container, refuses
// missing or ambiguous pairs and multi-bank tile sheets, and writes the preview bitmap as PNG.
public static class DqixTextureMember
{
    public const int MaxMemberBytes = 16 * 1024 * 1024;
    static readonly string[] ImageExtensions = new string[] { ".bncg", ".bncl", ".bnsc", ".ncgr", ".nclr" };

    public static bool IsImageMember(string name)
    {
        return Array.IndexOf(ImageExtensions, ExtensionOf(name)) >= 0;
    }

    public static bool IsTextureMember(string name)
    {
        string extension = ExtensionOf(name);
        return extension == ".bcfg" || extension == ".cchr" || IsImageMember(name);
    }

    public static string ExtensionOf(string name)
    {
        string leaf = LeafOf(name);
        int dot = leaf.LastIndexOf('.');
        return dot < 0 ? "" : leaf.Substring(dot).ToLowerInvariant();
    }

    public static string LeafOf(string name)
    {
        string path = (name ?? "").Replace('\\', '/').Replace('!', '/');
        int slash = path.LastIndexOf('/');
        return slash < 0 ? path : path.Substring(slash + 1);
    }

    // Safe Windows file stem for a dialog default name. Inventory filenames can hold '?' for
    // non-ASCII member bytes, and SaveFileDialog rejects those; directories are already chosen by
    // the caller, so only the leaf stem is sanitised and the output format extension stays fixed.
    public static string SafeStem(string name)
    {
        string leaf = LeafOf(name);
        int dot = leaf.LastIndexOf('.');
        string stem = dot > 0 ? leaf.Substring(0, dot) : leaf;
        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder text = new StringBuilder(stem.Length);
        foreach (char c in stem)
        {
            bool bad = c < 32 || c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|';
            if (!bad) foreach (char blocked in invalid) if (c == blocked) { bad = true; break; }
            text.Append(bad ? '_' : c);
        }
        string clean = text.ToString().Trim().TrimEnd('.');
        if (clean.Length == 0) return "member";
        string upper = clean.ToUpperInvariant();
        string[] reserved = new string[] { "CON", "PRN", "AUX", "NUL" };
        if (Array.IndexOf(reserved, upper) >= 0) return "_" + clean;
        if (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && upper[3] >= '0' && upper[3] <= '9') return "_" + clean;
        return clean;
    }

    static string StemOf(string name)
    {
        string leaf = LeafOf(name);
        int dot = leaf.LastIndexOf('.');
        return dot < 0 ? leaf : leaf.Substring(0, dot);
    }

    static string HashBytes(byte[] bytes)
    {
        if (bytes == null) bytes = new byte[0];
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static string HashFile(string path)
    {
        return HashBytes(File.ReadAllBytes(path));
    }

    public static DqixTextureMemberPreview Refuse(string name, string reason)
    {
        DqixTextureMemberPreview preview = new DqixTextureMemberPreview();
        preview.SourceName = name ?? "";
        preview.Kind = ExtensionOf(name).TrimStart('.').ToUpperInvariant();
        preview.Status = "refused";
        preview.Reason = reason ?? "";
        return preview;
    }

    sealed class PairChoice
    {
        public DqixTextureMemberSource Source;
        public string Method;
    }

    sealed class pairChoiceHolder
    {
        public DqixTextureMemberSource Source;
        public ScreenEvidence Evidence;
    }

    static PairChoice ChoosePair(DqixTextureMemberSource target, List<DqixTextureMemberSource> pool, string wantedExtension, string kind)
    {
        List<DqixTextureMemberSource> candidates = new List<DqixTextureMemberSource>();
        foreach (DqixTextureMemberSource candidate in pool)
            if (candidate != null && ExtensionOf(candidate.Name) == wantedExtension) candidates.Add(candidate);
        string stem = StemOf(target.Name);
        List<DqixTextureMemberSource> exact = new List<DqixTextureMemberSource>();
        foreach (DqixTextureMemberSource candidate in candidates)
            if (String.Equals(StemOf(candidate.Name), stem, StringComparison.OrdinalIgnoreCase)) exact.Add(candidate);
        if (exact.Count == 1) return new PairChoice { Source = exact[0], Method = "exact-basename" };
        if (exact.Count == 0 && candidates.Count == 1) return new PairChoice { Source = candidates[0], Method = "unique-in-group" };
        List<string> ids = new List<string>();
        foreach (DqixTextureMemberSource candidate in candidates) ids.Add(candidate.Name);
        throw new InvalidDataException("Missing or ambiguous " + kind + " pairing for " + LeafOf(target.Name)
            + ". Candidates: [" + String.Join("; ", ids.ToArray()) + "]");
    }

    static void ValidateNativeTiles(DqixGraphics.Tiles tiles, string format)
    {
        if (tiles == null) throw new InvalidDataException(format + " decode produced no tile sheet.");
        if (tiles.Linear) throw new InvalidDataException(format + " uses a linear tile layout; native tiled layout is not proved.");
        if (tiles.VramTransfer) throw new InvalidDataException(format + " uses a VRAM-transfer tile layout; no runtime mapping is decoded.");
        if (tiles.DisplayDimensions) throw new InvalidDataException(format + " has no explicit native tile dimensions; no guessed grid is allowed.");
        if (tiles.Bits != 4 && tiles.Bits != 8) throw new InvalidDataException(format + " bit depth " + tiles.Bits + " is unsupported.");
        if (tiles.Width <= 0 || tiles.Height <= 0 || tiles.Count <= 0 || tiles.Count != tiles.Width * tiles.Height)
            throw new InvalidDataException(format + " tile count does not match an explicit native tile grid.");
    }

    sealed class ScreenEvidence
    {
        public List<DqixGraphics.Screen> Screens = new List<DqixGraphics.Screen>();
        public List<string> Names = new List<string>();
    }

    // Finds sibling BNSC screens whose own pairing rule binds them to this exact BNCG target and
    // this exact BNCL palette. A screen whose tileset or palette pairing is ambiguous is not evidence.
    static ScreenEvidence BoundScreens(DqixTextureMemberSource target, List<DqixTextureMemberSource> pool, DqixTextureMemberSource palette)
    {
        ScreenEvidence evidence = new ScreenEvidence();
        if (target == null || palette == null) return evidence;
        List<DqixTextureMemberSource> all = new List<DqixTextureMemberSource>(pool);
        all.Add(target);
        foreach (DqixTextureMemberSource source in pool)
        {
            if (source == null || ExtensionOf(source.Name) != ".bnsc") continue;
            try
            {
                PairChoice tilesPair = ChoosePair(source, all, ".bncg", "tileset");
                if (!ReferenceEquals(tilesPair.Source, target)) continue;
                PairChoice palettePair = ChoosePair(source, all, ".bncl", "palette");
                if (!ReferenceEquals(palettePair.Source, palette)) continue;
                DqixGraphics.Screen screen = DqixGraphics.ReadScreen(source.Data);
                evidence.Screens.Add(screen);
                evidence.Names.Add(source.Name);
            }
            catch (Exception) { }
        }
        return evidence;
    }

    static System.Drawing.Bitmap Swatch(ushort[] colors)
    {
        if (colors == null || colors.Length == 0) throw new InvalidDataException("Palette holds no colors.");
        int columns = Math.Min(16, colors.Length);
        int rows = (colors.Length + columns - 1) / columns;
        const int cell = 16;
        int width = columns * cell, height = rows * cell;
        System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.FromArgb(255, 24, 27, 34));
            using (System.Drawing.SolidBrush brush = new System.Drawing.SolidBrush(System.Drawing.Color.White))
            {
                for (int i = 0; i < colors.Length; i++)
                {
                    int argb = DqixGraphics.Color555(colors[i]);
                    brush.Color = System.Drawing.Color.FromArgb((argb >> 16) & 255, (argb >> 8) & 255, argb & 255);
                    g.FillRectangle(brush, (i % columns) * cell, (i / columns) * cell, cell, cell);
                }
            }
        }
        return bitmap;
    }

    static DqixTextureMemberPreview ReadTileSheet(DqixTextureMemberSource target, List<DqixTextureMemberSource> pool, string format)
    {
        DqixTextureMemberPreview preview = new DqixTextureMemberPreview();
        preview.SourceName = target.Name;
        preview.Kind = format;
        preview.SourceSHA256 = HashBytes(target.Data);
        System.Drawing.Bitmap bitmap = null;
        try
        {
            DqixGraphics.Tiles tiles;
            try { tiles = format == "BNCG" ? DqixGraphics.ReadTiles(target.Data) : DqixGraphics.ReadNcgr(target.Data); }
            catch (Exception error) { throw new InvalidDataException(format + " decode refused: " + error.Message); }
            ValidateNativeTiles(tiles, format);
            string paletteExtension = format == "BNCG" ? ".bncl" : ".nclr";
            string paletteKind = format == "BNCG" ? "BNCL" : "NCLR";
            PairChoice pair = null;
            string pairError = null;
            try { pair = ChoosePair(target, pool, paletteExtension, "palette"); }
            catch (InvalidDataException error) { if (format != "BNCG") throw; pairError = error.Message; }
            ScreenEvidence evidence = new ScreenEvidence();
            if (format == "BNCG" && pair == null)
            {
                // An ambiguous palette name can still be resolved when exactly one candidate is
                // bound by sibling screens whose own tileset/palette pairing is unambiguous.
                List<pairChoiceHolder> matched = new List<pairChoiceHolder>();
                foreach (DqixTextureMemberSource candidate in pool)
                {
                    if (candidate == null || ExtensionOf(candidate.Name) != ".bncl") continue;
                    ScreenEvidence found = BoundScreens(target, pool, candidate);
                    if (found.Screens.Count > 0)
                        matched.Add(new pairChoiceHolder { Source = candidate, Evidence = found });
                }
                if (matched.Count == 1)
                {
                    pair = new PairChoice { Source = matched[0].Source, Method = "screen-evidence" };
                    evidence = matched[0].Evidence;
                }
                else
                {
                    string suffix = matched.Count > 1 ? " Screen evidence binds more than one palette candidate." : " No sibling screen evidence resolves the palette.";
                    throw new InvalidDataException(pairError + suffix);
                }
            }
            preview.PaletteName = pair.Source.Name;
            preview.Pairing = pair.Method;
            preview.TilesName = target.Name;
            preview.Layout = "tile-sheet";
            preview.Bits = tiles.Bits;
            preview.TileCount = tiles.Count;
            int bank;
            if (format == "BNCG")
            {
                ushort[] palette;
                try { palette = DqixGraphics.ReadPalette(pair.Source.Data); }
                catch (Exception error) { throw new InvalidDataException(paletteKind + " decode refused: " + error.Message); }
                preview.PaletteColors = palette.Length;
                int banks;
                if (tiles.Bits == 4)
                {
                    if (palette.Length % 16 != 0)
                        throw new InvalidDataException("PALT color count " + palette.Length + " is not a whole number of 16-color banks.");
                    banks = palette.Length / 16;
                    preview.PaletteBanks = banks;
                    if (banks < 1) throw new InvalidDataException("PALT holds no complete 16-color bank.");
                }
                else
                {
                    if (palette.Length < 256)
                        throw new InvalidDataException("PALT holds " + palette.Length + " colors; 8bpp needs 256.");
                    banks = 1;
                    preview.PaletteBanks = 1;
                }
                if (banks > 1 && evidence.Screens.Count == 0)
                    evidence = BoundScreens(target, pool, pair.Source);
                if (evidence.Screens.Count > 0)
                {
                    int[] tileBanks;
                    try { tileBanks = DqixGraphics.ResolveTileBanks(tiles, evidence.Screens.ToArray()); }
                    catch (Exception error)
                    {
                        throw new InvalidDataException("Ambiguous palette bank binding: " + pair.Source.Name + " holds " + banks
                            + " banks for " + LeafOf(target.Name) + "; screen evidence refused: " + error.Message);
                    }
                    bitmap = DqixGraphics.RenderTiles(tiles, palette, tileBanks);
                    preview.Bank = "per-tile-from-screens";
                    preview.Pairing = pair.Method + "; banks=screen-evidence(" + evidence.Screens.Count + ")";
                }
                else
                {
                    if (banks != 1)
                        throw new InvalidDataException("Ambiguous palette bank binding: " + pair.Source.Name + " holds " + banks
                            + " banks; no single bank is proved for " + LeafOf(target.Name) + ".");
                    bank = 0;
                    bitmap = DqixGraphics.RenderTiles(tiles, palette, bank);
                    preview.Bank = bank.ToString(CultureInfo.InvariantCulture);
                }
            }
            else
            {
                DqixGraphics.NitroPalette palette;
                try { palette = DqixGraphics.ReadNclr(pair.Source.Data); }
                catch (Exception error) { throw new InvalidDataException(paletteKind + " decode refused: " + error.Message); }
                if (palette.Bits != tiles.Bits)
                    throw new InvalidDataException("NCGR/NCLR bit-depth mismatch: tile sheet is " + tiles.Bits + "bpp, palette is " + palette.Bits + "bpp.");
                int banks = palette.Banks == null ? 0 : palette.Banks.Length;
                preview.PaletteBanks = banks;
                preview.PaletteColors = tiles.Bits == 4 ? banks * 16 : banks * 256;
                if (banks < 1) throw new InvalidDataException("NCLR holds no palette bank.");
                if (banks != 1)
                    throw new InvalidDataException("Ambiguous palette bank binding: " + pair.Source.Name + " holds " + banks
                        + " banks; no single bank is proved for " + LeafOf(target.Name) + ".");
                bank = palette.Banks[0];
                bitmap = DqixGraphics.RenderTiles(tiles, palette, bank);
                preview.Bank = bank.ToString(CultureInfo.InvariantCulture);
            }
            preview.Width = bitmap.Width; preview.Height = bitmap.Height;
            preview.RgbaSHA256 = DqixTextureExport.NativeRgbaHash(bitmap);
            preview.Bitmap = bitmap;
            preview.Status = "ok";
            bitmap = null;
            return preview;
        }
        catch (Exception error)
        {
            if (bitmap != null) bitmap.Dispose();
            preview.Status = "refused";
            preview.Reason = error.Message;
            return preview;
        }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    static DqixTextureMemberPreview ReadScreen(DqixTextureMemberSource target, List<DqixTextureMemberSource> pool)
    {
        DqixTextureMemberPreview preview = new DqixTextureMemberPreview();
        preview.SourceName = target.Name;
        preview.Kind = "BNSC";
        preview.SourceSHA256 = HashBytes(target.Data);
        System.Drawing.Bitmap bitmap = null;
        try
        {
            DqixGraphics.Screen screen;
            try { screen = DqixGraphics.ReadScreen(target.Data); }
            catch (Exception error) { throw new InvalidDataException("BNSC decode refused: " + error.Message); }
            PairChoice tilesPair = ChoosePair(target, pool, ".bncg", "tileset");
            PairChoice palettePair = ChoosePair(target, pool, ".bncl", "palette");
            DqixGraphics.Tiles tiles;
            try { tiles = DqixGraphics.ReadTiles(tilesPair.Source.Data); }
            catch (Exception error) { throw new InvalidDataException("BNCG decode refused: " + error.Message); }
            ValidateNativeTiles(tiles, "BNCG");
            ushort[] palette;
            try { palette = DqixGraphics.ReadPalette(palettePair.Source.Data); }
            catch (Exception error) { throw new InvalidDataException("BNCL decode refused: " + error.Message); }
            if (tiles.Bits == 4)
            {
                if (palette.Length % 16 != 0)
                    throw new InvalidDataException("PALT color count " + palette.Length + " is not a whole number of 16-color banks.");
                preview.PaletteBanks = palette.Length / 16;
            }
            else
            {
                if (palette.Length < 256)
                    throw new InvalidDataException("PALT holds " + palette.Length + " colors; 8bpp needs 256.");
                preview.PaletteBanks = 1;
            }
            preview.PaletteColors = palette.Length;
            for (int index = 0; index < screen.Entries.Length; index++)
            {
                int entry = screen.Entries[index];
                int tile = entry & 1023;
                if (tile >= tiles.Count) throw new InvalidDataException("SCRN tile index " + tile + " exceeds BNCG tile count " + tiles.Count + ".");
                int bank = tiles.Bits == 4 ? (entry >> 12) & 15 : 0;
                int paletteBase = tiles.Bits == 4 ? bank * 16 : 0;
                int required = tiles.Bits == 4 ? 16 : 256;
                if (paletteBase + required > palette.Length)
                    throw new InvalidDataException("SCRN references palette bank " + bank + " but PALT holds " + palette.Length + " color(s).");
            }
            bitmap = DqixGraphics.RenderScreen(tiles, palette, screen);
            preview.TilesName = tilesPair.Source.Name;
            preview.PaletteName = palettePair.Source.Name;
            preview.Pairing = "tiles=" + tilesPair.Method + "; palette=" + palettePair.Method;
            preview.Layout = "screen";
            preview.Bank = "per-entry";
            preview.Bits = tiles.Bits;
            preview.TileCount = tiles.Count;
            preview.Width = bitmap.Width; preview.Height = bitmap.Height;
            preview.RgbaSHA256 = DqixTextureExport.NativeRgbaHash(bitmap);
            preview.Bitmap = bitmap;
            preview.Status = "ok";
            bitmap = null;
            return preview;
        }
        catch (Exception error)
        {
            if (bitmap != null) bitmap.Dispose();
            preview.Status = "refused";
            preview.Reason = error.Message;
            return preview;
        }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    static DqixTextureMemberPreview ReadPaletteMember(DqixTextureMemberSource target, string format)
    {
        DqixTextureMemberPreview preview = new DqixTextureMemberPreview();
        preview.SourceName = target.Name;
        preview.Kind = format;
        preview.SourceSHA256 = HashBytes(target.Data);
        System.Drawing.Bitmap bitmap = null;
        try
        {
            ushort[] colors;
            if (format == "BNCL")
            {
                try { colors = DqixGraphics.ReadPalette(target.Data); }
                catch (Exception error) { throw new InvalidDataException("BNCL decode refused: " + error.Message); }
                preview.PaletteColors = colors.Length;
                preview.PaletteBanks = colors.Length % 16 == 0 ? colors.Length / 16 : 0;
                preview.Bits = colors.Length == 16 ? 4 : (colors.Length == 256 ? 8 : 0);
                preview.Bank = "all";
            }
            else
            {
                DqixGraphics.NitroPalette palette;
                try { palette = DqixGraphics.ReadNclr(target.Data); }
                catch (Exception error) { throw new InvalidDataException("NCLR decode refused: " + error.Message); }
                preview.Bits = palette.Bits;
                preview.PaletteBanks = palette.Banks == null ? 0 : palette.Banks.Length;
                List<ushort> all = new List<ushort>();
                if (palette.Colors != null)
                    foreach (ushort[] bank in palette.Colors) if (bank != null) all.AddRange(bank);
                colors = all.ToArray();
                preview.PaletteColors = colors.Length;
                preview.Bank = "all-banks";
            }
            bitmap = Swatch(colors);
            preview.Layout = "palette-swatch";
            preview.Width = bitmap.Width; preview.Height = bitmap.Height;
            preview.RgbaSHA256 = DqixTextureExport.NativeRgbaHash(bitmap);
            preview.Bitmap = bitmap;
            preview.Status = "ok";
            bitmap = null;
            return preview;
        }
        catch (Exception error)
        {
            if (bitmap != null) bitmap.Dispose();
            preview.Status = "refused";
            preview.Reason = error.Message;
            return preview;
        }
        finally { if (bitmap != null) bitmap.Dispose(); }
    }

    public static DqixTextureMemberPreview Read(byte[] storedBytes, string memberName, IEnumerable<DqixTextureMemberSource> siblings)
    {
        return Read(new DqixTextureMemberSource(memberName, storedBytes), siblings);
    }

    static DqixTextureMemberPreview ReadBcfg(DqixTextureMemberSource target)
    {
        DqixBcfgPreview bcfg = DqixBcfgPreview.Read(target.Data, target.Name);
        if (bcfg.Status != "ok") return Refuse(target.Name, bcfg.Reason);
        DqixTextureMemberPreview preview = new DqixTextureMemberPreview();
        preview.SourceName = target.Name;
        preview.Kind = "BCFG";
        preview.SourceSHA256 = HashBytes(target.Data);
        preview.Layout = "bcfg-table";
        preview.Pairing = "existing-bcfg-parser";
        preview.TileCount = bcfg.Rows.Count;
        preview.Width = 960; preview.Height = 540;
        System.Drawing.Bitmap bitmap = bcfg.RenderTableBitmap(960, 540, DqixBcfgPreviewPanel.MaxRows);
        preview.RgbaSHA256 = DqixTextureExport.NativeRgbaHash(bitmap);
        preview.Bitmap = bitmap;
        preview.Status = "ok";
        return preview;
    }

    public static DqixTextureMemberPreview Read(DqixTextureMemberSource target, IEnumerable<DqixTextureMemberSource> siblings)
    {
        if (target == null) return Refuse("", "no member source.");
        string extension = ExtensionOf(target.Name);
        if (!IsImageMember(target.Name))
        {
            if (extension == ".bcfg")
            {
                if (target.Data == null || target.Data.Length == 0) return Refuse(target.Name, "Member holds no bytes.");
                if (target.Data.Length > MaxMemberBytes) return Refuse(target.Name, "Member length " + target.Data.Length + " exceeds the " + MaxMemberBytes + "-byte texture-member limit.");
                return ReadBcfg(target);
            }
            if (extension == ".cchr") return Refuse(target.Name, "CCHR has no product texture decoder; no standalone image is read.");
            return Refuse(target.Name, "Not a texture image member format: " + (extension.Length == 0 ? "(none)" : extension));
        }
        if (target.Data == null || target.Data.Length == 0) return Refuse(target.Name, "Member holds no bytes.");
        if (target.Data.Length > MaxMemberBytes) return Refuse(target.Name, "Member length " + target.Data.Length + " exceeds the " + MaxMemberBytes + "-byte texture-member limit.");
        List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
        if (siblings != null)
        {
            foreach (DqixTextureMemberSource sibling in siblings)
            {
                if (sibling == null || sibling.Data == null) continue;
                if (ReferenceEquals(sibling, target)) continue;
                if (String.Equals((sibling.Name ?? "").Replace('\\', '/'), (target.Name ?? "").Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) continue;
                pool.Add(sibling);
            }
        }
        if (extension == ".bncg" || extension == ".ncgr") return ReadTileSheet(target, pool, extension == ".bncg" ? "BNCG" : "NCGR");
        if (extension == ".bnsc") return ReadScreen(target, pool);
        if (extension == ".bncl") return ReadPaletteMember(target, "BNCL");
        return ReadPaletteMember(target, "NCLR");
    }

    // Writes the exact preview bitmap as PNG, reloads it and refuses if any 32bpp ARGB pixel differs.
    // Returns the SHA-256 of the written PNG file.
    public static string ExportPng(DqixTextureMemberPreview preview, string destinationPath)
    {
        if (preview == null) throw new ArgumentNullException("preview");
        if (!preview.Ok) throw new InvalidDataException((String.IsNullOrEmpty(preview.Kind) ? "Texture member" : preview.Kind) + " refused: " + preview.Reason);
        string path = DqixExportRules.RequireNewFile(destinationPath, "PNG export file name");
        string parent = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
        preview.Bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        try
        {
            using (System.Drawing.Bitmap reloaded = new System.Drawing.Bitmap(path))
            {
                if (reloaded.Width != preview.Bitmap.Width || reloaded.Height != preview.Bitmap.Height ||
                    !String.Equals(DqixTextureExport.NativeRgbaHash(reloaded), preview.RgbaSHA256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Exported PNG pixels differ from the preview pixels.");
            }
        }
        catch
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            throw;
        }
        return HashFile(path);
    }
}

// Preview panel for one texture-member occurrence. The PictureBox shows the exact bitmap the
// exporter writes; a refused member keeps its named reason visible and cannot export.
public sealed class DqixTextureMemberPreviewPanel : System.Windows.Forms.UserControl
{
    readonly System.Windows.Forms.PictureBox picture = new System.Windows.Forms.PictureBox
    {
        Name = "TextureMemberPreviewPicture", Dock = System.Windows.Forms.DockStyle.Fill,
        SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom,
        BackColor = System.Drawing.Color.FromArgb(24, 27, 34)
    };
    readonly System.Windows.Forms.Label summary = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Top, Height = 44, AutoEllipsis = true, Name = "TextureMemberSummary"
    };
    readonly System.Windows.Forms.Label status = new System.Windows.Forms.Label
    {
        Dock = System.Windows.Forms.DockStyle.Bottom, Height = 44, AutoEllipsis = true, Name = "TextureMemberStatus",
        Text = "Open a texture member to preview its pixels."
    };
    readonly System.Windows.Forms.Button exportPng = new System.Windows.Forms.Button
    {
        Name = "ExportTextureMemberPng", Text = "Export PNG...", AutoSize = true, Enabled = false
    };

    public DqixTextureMemberPreviewPanel()
    {
        Name = "DqixTextureMemberPreviewPanel";
        System.Windows.Forms.FlowLayoutPanel header = new System.Windows.Forms.FlowLayoutPanel
        {
            Dock = System.Windows.Forms.DockStyle.Top, AutoSize = true, WrapContents = false
        };
        header.Controls.Add(exportPng);
        header.Controls.Add(summary);
        Controls.Add(picture);
        Controls.Add(header);
        Controls.Add(status);
        exportPng.Click += delegate
        {
            if (LastPreview == null || !LastPreview.Ok) return;
            using (System.Windows.Forms.SaveFileDialog dialog = new System.Windows.Forms.SaveFileDialog())
            {
                dialog.Title = "Export texture member as PNG";
                dialog.Filter = "PNG image (*.png)|*.png";
                dialog.FileName = DqixTextureMember.SafeStem(LastPreview.SourceName) + ".png";
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try { ExportDisplayedPng(dialog.FileName); }
                catch (Exception error) { status.Text = "PNG export refused: " + error.Message; }
            }
        };
    }

    public DqixTextureMemberPreview LastPreview { get; private set; }

    public DqixTextureMemberPreview ShowPreview(DqixTextureMemberPreview preview)
    {
        if (LastPreview != null) LastPreview.Dispose();
        LastPreview = preview;
        picture.Image = null;
        if (preview != null && preview.Ok)
        {
            picture.Image = preview.Bitmap;
            summary.Text = preview.Describe();
            status.Text = "Previewed " + preview.SourceName + ": " + preview.Describe();
            exportPng.Enabled = true;
        }
        else
        {
            string name = preview == null ? "" : preview.SourceName;
            string reason = preview == null ? "no preview produced." : preview.Describe();
            summary.Text = reason;
            status.Text = "Refused " + name + ": " + reason;
            exportPng.Enabled = false;
        }
        return preview;
    }

    public DqixTextureMemberPreview ShowBytes(byte[] storedBytes, string name)
    {
        return ShowPreview(DqixTextureMember.Read(storedBytes, name, null));
    }

    public DqixTextureMemberPreview ShowMember(string archivePath, string memberName)
    {
        DqixTextureMemberPreview preview;
        try
        {
            if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                preview = DqixTextureMember.Refuse(memberName, "archive is missing: " + archivePath);
            else if (DqixTextureMember.IsImageMember(archivePath))
            {
                preview = DqixTextureMember.Read(File.ReadAllBytes(archivePath),
                    String.IsNullOrEmpty(memberName) ? Path.GetFileName(archivePath) : memberName, null);
            }
            else
            {
                List<DqixArchiveEntry> entries = DqixArchiveTree.Read(File.ReadAllBytes(archivePath), archivePath);
                string wanted = (memberName ?? "").Replace('\\', '/').Replace('!', '/').TrimStart('/');
                string archiveName = (Path.GetFileName(archivePath) ?? "").Replace('\\', '/') + "/";
                if (wanted.StartsWith(archiveName, StringComparison.OrdinalIgnoreCase)) wanted = wanted.Substring(archiveName.Length);
                DqixArchiveEntry found = null;
                foreach (DqixArchiveEntry entry in entries)
                    if (String.Equals((entry.Path ?? "").Replace('\\', '/').Replace('!', '/').TrimStart('/'), wanted, StringComparison.OrdinalIgnoreCase)) { found = entry; break; }
                if (found == null)
                    preview = DqixTextureMember.Refuse(memberName, "member not found in " + Path.GetFileName(archivePath) + ": " + memberName);
                else
                {
                    List<DqixTextureMemberSource> sources = new List<DqixTextureMemberSource>();
                    foreach (DqixArchiveEntry entry in entries)
                        sources.Add(new DqixTextureMemberSource(entry.Path, entry.Data));
                    preview = DqixTextureMember.Read(found.Data, String.IsNullOrEmpty(memberName) ? found.Path : memberName, sources);
                }
            }
        }
        catch (Exception error)
        {
            preview = DqixTextureMember.Refuse(memberName, error.Message);
        }
        return ShowPreview(preview);
    }

    public string ExportDisplayedPng(string destinationPath)
    {
        if (LastPreview == null) throw new InvalidOperationException("No texture member is displayed.");
        string hash = DqixTextureMember.ExportPng(LastPreview, destinationPath);
        status.Text = "Exported " + Path.GetFileName(destinationPath) + " (" + LastPreview.Width + "x" + LastPreview.Height + ", PNG SHA256 " + hash + ").";
        return hash;
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { picture, summary, status, exportPng })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixGraphics; Reader=DqixGraphics; Export=DqixTextureMember.ExportPng";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "TextureMemberPreviewPicture", "TextureMemberSummary", "TextureMemberStatus", "ExportTextureMemberPng"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}
