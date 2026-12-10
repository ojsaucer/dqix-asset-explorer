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
    /// The first-run window: pick a ROM, see what the app will do, then prepare with progress and
    /// Cancel. Stages that this build cannot run are shown as script-only and are not started, so the
    /// result is never presented as a finished workspace.
    /// </summary>
    public sealed class RomPicker : Form
    {
        readonly TextBox pathBox = new TextBox();
        readonly Button browse = new Button();
        readonly Button prepare = new Button();
        readonly Button close = new Button();
        readonly Label status = new Label();
        readonly ListBox stages = new ListBox();
        readonly string sourceRoot;
        readonly string workspaceRoot;
        CancellationTokenSource cancel;

        public string PreparedBuildDirectory { get; private set; }

        public RomPicker(string sourceRoot, string workspaceRoot)
        {
            this.sourceRoot = sourceRoot;
            this.workspaceRoot = workspaceRoot;
            Text = "DQIX Asset Explorer - prepare a workspace";
            Width = 720; Height = 420; StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(620, 360);

            Label intro = new Label
            {
                Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 8, 10, 0),
                Text = "Choose your own Dragon Quest IX (USA) ROM. The ROM is only read. Data is written to the workspace below, never beside the program."
            };
            TableLayoutPanel pick = new TableLayoutPanel { Dock = DockStyle.Top, Height = 34, ColumnCount = 3, Padding = new Padding(10, 0, 10, 0) };
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathBox.Dock = DockStyle.Fill;
            pathBox.AccessibleName = "ROM path";
            // A path typed or pasted in has to be read as well as one chosen with Browse, so Prepare
            // turns on and the title line shows which ROM was found.
            pathBox.TextChanged += delegate { Inspect(pathBox.Text); };
            browse.Text = "Browse..."; browse.AutoSize = true;
            browse.Click += delegate { Browse(); };
            prepare.Text = "Prepare"; prepare.AutoSize = true; prepare.Enabled = false;
            prepare.Click += delegate { StartPreparation(); };
            pick.Controls.Add(pathBox, 0, 0); pick.Controls.Add(browse, 1, 0); pick.Controls.Add(prepare, 2, 0);

            stages.Dock = DockStyle.Fill;
            stages.Name = "StageResults";
            stages.AccessibleName = "Preparation stages";
            stages.IntegralHeight = false;

            close.Text = "Close"; close.Dock = DockStyle.Bottom; close.Height = 32;
            close.Click += delegate { cancel?.Cancel(); Close(); };
            status.Dock = DockStyle.Bottom; status.Height = 46; status.Padding = new Padding(10, 4, 10, 0);
            status.Text = "No ROM selected. The workspace is " + workspaceRoot;

            Controls.Add(stages);
            Controls.Add(status);
            Controls.Add(close);
            Controls.Add(pick);
            Controls.Add(intro);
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

        void Inspect(string path)
        {
            try
            {
                DqixRomIdentity rom = DqixRomImport.Read(path);
                if (!rom.Supported)
                {
                    prepare.Enabled = false;
                    status.Text = rom.Reason;
                    return;
                }
                status.Text = rom.Title + " (" + rom.GameCode + "), " + (rom.Bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB, SHA-256 " + rom.SHA256.Substring(0, 16) + "...";
                prepare.Enabled = true;
            }
            catch (Exception failure)
            {
                prepare.Enabled = false;
                status.Text = failure.Message;
            }
        }

        void StartPreparation()
        {
            if (cancel != null) return;
            string romPath = pathBox.Text;
            cancel = new CancellationTokenSource();
            prepare.Enabled = false;
            stages.Items.Clear();
            status.Text = "Preparing. The ROM is read only; nothing is written beside the program.";
            CancellationToken token = cancel.Token;
            Action<string> progress = delegate(string message)
            {
                if (IsDisposed) return;
                BeginInvoke((Action)delegate { status.Text = message; });
            };
            Task.Run(delegate
            {
                PreparationRun run = PrepareService.Run(sourceRoot, romPath, workspaceRoot, token, progress);
                BeginInvoke((Action)delegate { ShowRun(run); });
            }).ContinueWith(delegate(Task task)
            {
                if (task.IsFaulted && !IsDisposed)
                {
                    Exception failure = task.Exception.GetBaseException();
                    BeginInvoke((Action)delegate { status.Text = "Preparation stopped: " + failure.Message; prepare.Enabled = true; cancel = null; });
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
            prepare.Enabled = true;
            cancel = null;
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
    }
}
