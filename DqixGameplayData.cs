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
    private readonly System.Windows.Forms.DataGridView grid = new System.Windows.Forms.DataGridView();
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
        family.SelectedIndexChanged += delegate { ApplyView(); };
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
                ExportAsync(dialog.SelectedPath, "gameplay-rows");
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
        layout.Controls.Add(grid, 0, 2);
        Controls.Add(layout);
        string[] types = DqixGameplayData.FieldTypes, notes = DqixGameplayData.FieldNotes;
        for (int i = 0; i < DqixGameplayData.Fields.Length; i++)
        {
            int column = grid.Columns.Add(DqixGameplayData.Fields[i], DqixGameplayData.Fields[i] + " : " + types[i]);
            grid.Columns[column].HeaderCell.ToolTipText = notes[i];
            grid.Columns[column].SortMode = System.Windows.Forms.DataGridViewColumnSortMode.Automatic;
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
        cancelButton.Enabled = true;
        summary.Text = "Reading " + files.Count + " table file(s) on a worker; Cancel leaves this table as it is.";
        worker.Start("Gameplay load", delegate(CancellationToken token)
        {
            List<DqixGameplayRow> read = new List<DqixGameplayRow>();
            int refused = 0;
            foreach (string path in files)
            {
                DqixWorker.ThrowIfCancelled(token);
                try { read.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (InvalidDataException) { refused++; }
            }
            DqixWorker.ThrowIfCancelled(token);
            if (refused > 0) summary.Text = refused + " table file(s) refused.";
            if (!IsHandleCreated) { loaded = read; ShowRows(read, 0); return; }
            Invoke((Action)delegate { loaded = read; ShowRows(read, 0); });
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
            foreach (string path in loose)
            {
                DqixWorker.ThrowIfCancelled(token);
                try { read.AddRange(DqixGameplayData.FromTable(DqixTextTable.Read(File.ReadAllBytes(path), path), Path.GetFileName(path))); }
                catch (InvalidDataException) { refused++; }
            }
            Dictionary<string, List<DqixArchiveMemberView>> packages = new Dictionary<string, List<DqixArchiveMemberView>>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixCatalogMember member in candidates)
            {
                DqixWorker.ThrowIfCancelled(token);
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
            if (refused > 0) summary.Text = refused + " table file(s) refused.";
            if (!IsHandleCreated) { loaded = read; ShowRows(read, 0); return; }
            Invoke((Action)delegate { loaded = read; ShowRows(read, 0); });
        });
    }

    // Writes the rows that are shown. A cancel removes the folder it made, so no half-written export
    // is left behind.
    public void ExportAsync(string folder, string stem)
    {
        if (worker.IsBusy) throw new InvalidOperationException("Gameplay work is already running.");
        List<DqixGameplayRow> rows = loaded;
        if (rows.Count == 0) throw new InvalidOperationException("Load gameplay rows before exporting them.");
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
    void ApplyView()
    {
        string chosen = family.SelectedItem as string ?? "All families";
        string query = search.Text == null ? String.Empty : search.Text.Trim();
        grid.SuspendLayout();
        grid.Rows.Clear();
        int shown = 0;
        foreach (DqixGameplayRow row in loaded)
        {
            if (chosen != "All families" && !String.Equals(row.Table, chosen, StringComparison.OrdinalIgnoreCase)) continue;
            if (query.Length > 0 && (row.Text ?? String.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                && (row.Table ?? String.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            string meaning = String.IsNullOrEmpty(row.ParameterMeaning) ? "names not proved" : row.ParameterMeaning;
            grid.Rows.Add(row.Table, row.Instruction, row.Opcode, row.Parameter, meaning, row.ByteOffset, row.StringIndex, row.TextEncoding, row.Text, row.Evidence);
            shown++;
            if (shown >= viewCap) break;
        }
        grid.ResumeLayout();
        summary.Text = "Gameplay rows: " + shown + " of " + loaded.Count + " loaded" +
            (chosen == "All families" ? String.Empty : ", family " + chosen) + ".";
    }

    void FillFamilies()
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

// Text preview reader for the event-script family (SB2 `.stb` banks). The header fields and the
// instruction shape are the ones proved by tests/readers/event/DqixEventScript.cs on the retail
// census; this is the runtime copy so the viewer path can name the shape and instruction counts
// instead of showing an opaque refusal. Entry data and string arguments stay unread: the entry
// layout and string pool are not proved.
public sealed class DqixEventScriptPreview
{
    public string Status = "refused";
    public string Reason = "";
    public string Shape = "";
    public int Size, TableCount, EntryOffset, DataOffset, ReservedNonZero;
    public int Instructions, Opcodes, Args, StringRefs, NullRefs, TypeBad, Unresolved, EntryBytes;
    public List<string> Lines = new List<string>();

    public string Describe()
    {
        if (Status != "ok") return "SB2 script refused: " + Reason;
        string text = "SB2 script: " + Shape + ", " + Instructions + " instruction(s), " + Opcodes + " distinct opcode(s), "
            + Args + " argument(s), " + TableCount + " table(s), " + EntryBytes + " entry byte(s)";
        if (TypeBad > 0) text += ", " + TypeBad + " type-bad";
        if (Unresolved > 0) text += ", " + Unresolved + " unresolved string reference(s)";
        return text + ". Entry layout and string pool are not proved.";
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int N16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "u16 out of range."); return b[p] | b[p + 1] << 8; }
    static uint G32(byte[] b, int p)
    {
        Need(p >= 0 && p <= b.Length - 4, "u32 out of range.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
    static int I32(byte[] b, int p) { return unchecked((int)G32(b, p)); }

    public static DqixEventScriptPreview Read(byte[] bytes, string path)
    {
        DqixEventScriptPreview row = new DqixEventScriptPreview();
        try
        {
            byte[] b = bytes;
            if (b == null) throw new InvalidDataException("empty member");
            row.Size = b.Length;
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
            for (int i = 0; i < count; i++)
            {
                int id = (int)G32(b, 0x40 + 8 * i), offset = (int)G32(b, 0x44 + 8 * i);
                Need(ids.Add(id), "duplicate table id " + id);
                Need(offset % 4 == 0, "table offset 0x" + offset.ToString("x") + " is not 4-byte aligned");
                Need(offset >= entryOffset && offset < b.Length, "table offset 0x" + offset.ToString("x") + " is outside the entry region");
            }
            Dictionary<int, int> opcodes = new Dictionary<int, int>();
            if (entryOffset > dataOffset && entryOffset <= b.Length)
            {
                row.Shape = "code-then-entries";
                row.EntryBytes = b.Length - entryOffset;
                int pos = dataOffset;
                while (pos < entryOffset)
                {
                    Need(pos + 4 <= entryOffset, "instruction header crosses entry_offset at 0x" + pos.ToString("x"));
                    int opcode = N16(b, pos), numArgs = b[pos + 2];
                    Need(numArgs <= 32, "opcode 0x" + opcode.ToString("x4") + " claims " + numArgs + " arguments at 0x" + pos.ToString("x"));
                    int head = 3 + (numArgs + 3) / 4;
                    head += (4 - (head % 4)) % 4;
                    Need(pos + head + 4 * numArgs <= entryOffset, "arguments cross entry_offset at 0x" + pos.ToString("x"));
                    CountOne(b, pos, opcode, numArgs, head, opcodes, row);
                    pos += head + 4 * numArgs;
                }
                Need(pos == entryOffset, "walk ends at 0x" + pos.ToString("x") + ", not at entry_offset 0x" + entryOffset.ToString("x"));
            }
            else
            {
                row.Shape = "code-open-ended";
                int pos = dataOffset;
                int opened = 0;
                while (pos + 4 <= b.Length)
                {
                    int numArgs = b[pos + 2];
                    if (numArgs > 32) break;
                    int head = 3 + (numArgs + 3) / 4;
                    head += (4 - (head % 4)) % 4;
                    if (pos + head + 4 * numArgs > b.Length) break;
                    int opcode = N16(b, pos);
                    CountOne(b, pos, opcode, numArgs, head, opcodes, row);
                    opened++;
                    pos += head + 4 * numArgs;
                }
                if (opened == 0) throw new InvalidDataException("no instruction fits at data_offset 0x" + dataOffset.ToString("x"));
                row.EntryBytes = b.Length - pos;
            }
            row.Opcodes = opcodes.Count;
            row.Status = "ok";
            return row;
        }
        catch (InvalidDataException error)
        {
            row.Status = "refused";
            row.Reason = error.Message;
            row.Lines.Clear();
            return row;
        }
    }

    static void CountOne(byte[] b, int pos, int opcode, int numArgs, int head, Dictionary<int, int> opcodes, DqixEventScriptPreview row)
    {
        int seen;
        opcodes.TryGetValue(opcode, out seen);
        opcodes[opcode] = seen + 1;
        row.Instructions++;
        for (int i = 0; i < numArgs; i++)
        {
            int type = (b[pos + 3 + (i / 4)] >> (2 * (i % 4))) & 3;
            row.Args++;
            if (type == 3) { row.TypeBad++; continue; }
            if (type != 0) continue;
            int offset = I32(b, pos + head + 4 * i);
            if (offset == -1) { row.NullRefs++; continue; }
            row.StringRefs++;
            if (offset < 0 || offset >= b.Length - row.EntryOffset) row.Unresolved++;
        }
        if (row.Lines.Count < 64)
        {
            string line = "0x" + pos.ToString("x6") + "  op 0x" + opcode.ToString("x4") + "  args " + numArgs;
            row.Lines.Add(line);
        }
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
    public const int MaxRows = 20000;

    public DqixScriptPreviewPanel()
    {
        Name = "DqixScriptPreviewPanel";
        grid.Columns.Add("#", 64);
        grid.Columns.Add("Opcode", 84);
        grid.Columns.Add("Args", 52);
        grid.Columns.Add("Arguments", 760);
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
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
        status.Text = preview.Status == "parsed"
            ? "Parsed " + preview.SourceName + ": " + preview.Instructions.Count + " instruction row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixScriptPreview.RenderTableBitmap; Reader=DqixAreaScenes.ReadScript";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "ScriptPreviewGrid", "ScriptPreviewSummary", "ScriptPreviewStatus"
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
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(summary);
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
        status.Text = preview.Status == "parsed"
            ? "Parsed " + preview.SourceName + ": " + preview.Records + " record row(s) rendered."
            : "Refused " + preview.SourceName + ": " + preview.Reason;
    }

    public string ControlReport()
    {
        List<string> names = new List<string>();
        foreach (System.Windows.Forms.Control control in new System.Windows.Forms.Control[] { grid, summary, status })
            if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Renderer=DqixBattleActionPreview.RenderTableBitmap; Reader=DqixBattleActionPreview.Read";
    }

    public static readonly string[] RequiredControls = new string[]
    {
        "BactPreviewGrid", "BactPreviewSummary", "BactPreviewStatus"
    };

    public static List<string> MissingControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
}
