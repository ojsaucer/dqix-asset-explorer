using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dqix.Preparation
{
    /// <summary>
    /// The first-run window: choose the workspace and a ROM, see what the app will do, then open a
    /// prepared workspace or prepare with progress and Cancel. Stages that this build cannot run are
    /// shown as script-only and are not started, so the result is never presented as a finished
    /// workspace.
    /// </summary>
    public sealed class RomPicker : Form
    {
        readonly TextBox workspaceBox = new TextBox();
        readonly Button workspaceBrowse = new Button();
        readonly Button start = new Button();
        readonly TextBox pathBox = new TextBox();
        readonly Button browse = new Button();
        readonly Button prepare = new Button();
        readonly Button close = new Button();
        readonly Label status = new Label();
        readonly ListBox stages = new ListBox();
        readonly string sourceRoot;
        string workspaceRoot;
        string workspaceNote = "";
        string romNote = "";
        bool workspaceReady;
        bool workspacePrepared;
        bool romReady;
        CancellationTokenSource cancel;

        public string PreparedBuildDirectory { get; private set; }
        /// <summary>The ROM path the user chose in this picker or typed in its ROM field.</summary>
        public string RomPath { get { return (pathBox.Text ?? "").Trim(); } }
        public string PreparedWorkspace { get; private set; }
        public bool StartExisting { get; private set; }

        public string WorkspacePath
        {
            get { return workspaceBox.Text.Trim(); }
        }

        public RomPicker(string sourceRoot, string workspaceRoot)
        {
            this.sourceRoot = sourceRoot;
            this.workspaceRoot = workspaceRoot ?? "";
            Text = "DQIX Asset Explorer - prepare a workspace";
            Width = 720; Height = 474; StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(620, 414);

            Label intro = new Label
            {
                Name = "Introduction", Dock = DockStyle.Top, AutoSize = false, Height = 92,
                Padding = new Padding(10, 8, 10, 8), TextAlign = ContentAlignment.TopLeft,
                Text = "Choose your Dragon Quest IX (USA, YDQE) ROM and a workspace folder with at least 5 GB free. The ROM is only read. Data is written to the workspace, never beside the program."
            };
            TableLayoutPanel pick = new TableLayoutPanel { Dock = DockStyle.Top, Height = 68, ColumnCount = 3, RowCount = 2, Padding = new Padding(10, 0, 10, 0) };
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pick.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pick.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            workspaceBox.Dock = DockStyle.Fill;
            workspaceBox.Name = "WorkspacePathBox";
            workspaceBox.AccessibleName = "Workspace path";
            workspaceBox.Text = this.workspaceRoot;
            // A path typed or pasted in has to be read as well as one chosen with Browse, so the
            // prepared-workspace state and the action buttons follow the field.
            workspaceBox.TextChanged += delegate { InspectWorkspace(); };
            workspaceBrowse.Text = "Browse..."; workspaceBrowse.AutoSize = true;
            workspaceBrowse.Name = "WorkspaceBrowse";
            workspaceBrowse.AccessibleName = "Browse for workspace";
            workspaceBrowse.Click += delegate { BrowseWorkspace(); };
            start.Text = "Start"; start.AutoSize = true; start.Enabled = false;
            start.Name = "StartWorkspace";
            start.AccessibleName = "Start prepared workspace";
            start.Click += delegate { StartPrepared(); };

            pathBox.Dock = DockStyle.Fill;
            pathBox.Name = "RomPathBox";
            pathBox.AccessibleName = "ROM path";
            // A path typed or pasted in has to be read as well as one chosen with Browse, so Prepare
            // turns on and the title line shows which ROM was found.
            pathBox.TextChanged += delegate { Inspect(pathBox.Text); };
            browse.Text = "Browse..."; browse.AutoSize = true;
            browse.Name = "RomBrowse";
            browse.AccessibleName = "Browse for ROM";
            browse.Click += delegate { Browse(); };
            prepare.Text = "Prepare"; prepare.AutoSize = true; prepare.Enabled = false;
            prepare.Name = "Prepare";
            prepare.Click += delegate { StartPreparation(); };
            pick.Controls.Add(workspaceBox, 0, 0); pick.Controls.Add(workspaceBrowse, 1, 0); pick.Controls.Add(start, 2, 0);
            pick.Controls.Add(pathBox, 0, 1); pick.Controls.Add(browse, 1, 1); pick.Controls.Add(prepare, 2, 1);

            stages.Dock = DockStyle.Fill;
            stages.Name = "StageResults";
            stages.AccessibleName = "Preparation stages";
            stages.IntegralHeight = false;

            close.Text = "Close"; close.Dock = DockStyle.Bottom; close.Height = 32;
            close.Click += delegate { if (cancel != null) cancel.Cancel(); Close(); };
            status.Name = "Status";
            status.Dock = DockStyle.Bottom; status.Height = 56; status.Padding = new Padding(10, 4, 10, 0);

            Controls.Add(stages);
            Controls.Add(status);
            Controls.Add(close);
            Controls.Add(pick);
            Controls.Add(intro);

            PerformLayout();

            Inspect(pathBox.Text);
        }

        void BrowseWorkspace()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose the folder DQIX Asset Explorer keeps its data in.";
                if (Directory.Exists(WorkspacePath)) dialog.SelectedPath = WorkspacePath;
                if (dialog.ShowDialog(this) != DialogResult.OK || String.IsNullOrEmpty(dialog.SelectedPath)) return;
                workspaceBox.Text = dialog.SelectedPath;
            }
        }

        void Browse()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose your Dragon Quest IX (USA) ROM";
                dialog.Filter = "Nintendo DS ROM (*.nds)|*.nds|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                pathBox.Text = dialog.FileName;
                Inspect(dialog.FileName);
            }
        }

        void InspectWorkspace()
        {
            RefreshWorkspace();
        }

        void Inspect(string path)
        {
            romReady = false;
            try
            {
                if (String.IsNullOrWhiteSpace(path))
                {
                    romNote = "No ROM selected.";
                }
                else
                {
                    DqixRomIdentity rom = DqixRomImport.Read(path);
                    if (!rom.Supported)
                    {
                        romNote = rom.Reason;
                    }
                    else
                    {
                        romNote = rom.Title + " (" + rom.GameCode + "), " + (rom.Bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB, SHA-256 " + rom.SHA256.Substring(0, 16) + "...";
                        romReady = true;
                    }
                }
            }
            catch (Exception failure)
            {
                romNote = failure.Message;
            }
            RefreshWorkspace();
        }

        void RefreshWorkspace()
        {
            string workspace = WorkspacePath;
            workspaceReady = false;
            workspacePrepared = false;
            if (String.IsNullOrEmpty(workspace))
            {
                workspaceNote = "Choose a workspace folder.";
            }
            else
            {
                try
                {
                    if (!Directory.Exists(workspace))
                        throw new DirectoryNotFoundException("The workspace folder is not there: " + workspace);
                    Dqix.Working.WorkspaceLocator.AssertPreparationWorkspace(workspace, sourceRoot, romReady ? pathBox.Text : null);
                    workspaceReady = true;
                    Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(workspace);
                    if (located != null && !String.IsNullOrEmpty(located.Checkpoint))
                    {
                        workspacePrepared = true;
                        workspaceNote = "Prepared workspace found: " + workspace + " (Start opens it).";
                    }
                    else
                    {
                        workspaceNote = "Workspace: " + workspace;
                    }
                }
                catch (Exception failure)
                {
                    workspaceNote = failure.Message;
                }
            }
            UpdateActions();
            ShowStatus();
        }

        void UpdateActions()
        {
            prepare.Enabled = workspaceReady && romReady && cancel == null;
            start.Enabled = workspaceReady && workspacePrepared && cancel == null;
        }

        void ShowStatus()
        {
            status.Text = workspaceNote + (String.IsNullOrEmpty(romNote) ? "" : Environment.NewLine + romNote);
        }

        void StartPrepared()
        {
            if (cancel != null) return;
            string workspace = WorkspacePath;
            if (String.IsNullOrEmpty(workspace)) return;
            try
            {
                if (!Directory.Exists(workspace))
                    throw new DirectoryNotFoundException("The workspace folder is not there: " + workspace);
                Dqix.Working.WorkspaceLocator.AssertPreparationWorkspace(workspace, sourceRoot, romReady ? pathBox.Text : null);
                Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(workspace);
                if (located == null || String.IsNullOrEmpty(located.Checkpoint))
                {
                    RefreshWorkspace();
                    status.Text = "No prepared workspace was found in " + workspace + ".";
                    return;
                }
            }
            catch (Exception failure)
            {
                status.Text = failure.Message;
                return;
            }
            workspaceRoot = workspace;
            StartExisting = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        void StartPreparation()
        {
            if (cancel != null) return;
            string workspace = WorkspacePath;
            if (String.IsNullOrEmpty(workspace))
            {
                status.Text = "Choose a workspace folder first.";
                return;
            }
            string romPath = pathBox.Text;
            try
            {
                if (!Directory.Exists(workspace))
                    throw new DirectoryNotFoundException("The workspace folder is not there: " + workspace);
                Dqix.Working.WorkspaceLocator.AssertPreparationWorkspace(workspace, sourceRoot, romPath);
                // Preparation reads the runtime folder from the configured workspace, so point it at
                // the folder chosen in this window before the run starts.
                Dqix.Working.DqixRuntimeLayout.Configure(workspace);
            }
            catch (Exception failure)
            {
                status.Text = "Preparation stopped: " + failure.Message;
                return;
            }
            workspaceRoot = workspace;
            cancel = new CancellationTokenSource();
            workspaceBox.Enabled = false; workspaceBrowse.Enabled = false;
            pathBox.Enabled = false; browse.Enabled = false;
            UpdateActions();
            stages.Items.Clear();
            status.Text = "Preparing. The ROM is read only; nothing is written beside the program.";
            CancellationToken token = cancel.Token;
            Action<string> progress = delegate(string message)
            {
                if (IsDisposed) return;
                BeginInvoke((Action)delegate
                {
                    status.Text = message;
                    UpdateStageProgress(message);
                });
            };
            Task.Run(delegate
            {
                PreparationRun run = PrepareService.Run(sourceRoot, romPath, workspace, token, progress);
                BeginInvoke((Action)delegate { ShowRun(run); });
            }).ContinueWith(delegate(Task task)
            {
                if (task.IsFaulted && !IsDisposed)
                {
                    Exception failure = task.Exception.GetBaseException();
                    BeginInvoke((Action)delegate
                    {
                        workspaceBox.Enabled = true; workspaceBrowse.Enabled = true;
                        pathBox.Enabled = true; browse.Enabled = true;
                        status.Text = "Preparation stopped: " + failure.Message;
                        cancel = null;
                        UpdateActions();
                    });
                }
            }, TaskScheduler.Default);
        }

        void ShowRun(PreparationRun run)
        {
            stages.Items.Clear();
            foreach (StageOutcome outcome in run.Stages)
            {
                string line = outcome.Name + ": " + outcome.Status;
                if (outcome.Milliseconds > 0) line += " (" + (outcome.Milliseconds / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s)";
                stages.Items.Add(line);
            }
            PreparedBuildDirectory = run.BuildDirectory;
            PreparedWorkspace = workspaceRoot;
            workspaceBox.Enabled = true; workspaceBrowse.Enabled = true;
            pathBox.Enabled = true; browse.Enabled = true;
            cancel = null;
            UpdateActions();
            if (run.Complete)
            {
                // A finished preparation is the whole first launch: hand back to the start path, which
                // finds the new checkpoint and opens the viewer.
                status.Text = "Preparation complete. Opening the viewer on " + run.BuildDirectory;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            status.Text = "Stopped cleanly after the stages this build can run. The remaining stages are script-only, so this folder still holds INCOMPLETE.txt and will not open as a workspace.";
        }

        void UpdateStageProgress(string message)
        {
            if (String.IsNullOrWhiteSpace(message)) return;
            string stage = null;
            string state = null;
            const string preparing = "Preparing: ";
            const string completed = "Completed stage: ";
            const string reused = "Reused completed stage: ";
            if (message.StartsWith(preparing, StringComparison.Ordinal))
            {
                stage = message.Substring(preparing.Length).Trim();
                state = "running";
            }
            else if (message.StartsWith(completed, StringComparison.Ordinal))
            {
                stage = message.Substring(completed.Length).Split(' ')[0];
                state = "completed";
            }
            else if (message.StartsWith(reused, StringComparison.Ordinal))
            {
                stage = message.Substring(reused.Length).Split(' ')[0];
                state = "reused";
            }
            if (String.IsNullOrWhiteSpace(stage)) return;

            string line = stage + ": " + state;
            for (int index = 0; index < stages.Items.Count; index++)
            {
                string existing = Convert.ToString(stages.Items[index], CultureInfo.InvariantCulture) ?? "";
                if (!existing.StartsWith(stage + ": ", StringComparison.Ordinal)) continue;
                stages.Items[index] = line;
                return;
            }
            stages.Items.Add(line);
        }
    }
}
