using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// The Source repair and reconnect dialog, in C# so the release needs no script. It shows the
    /// prepared pointer status and the project source status, and never writes: the viewer opens a moved
    /// workspace by itself, and project sources are connected or cleared in the Research tab, which owns
    /// the project lease.
    /// </summary>
    public sealed class SourceRepairDialog : Form
    {
        readonly string workspace;
        readonly string projectDirectory;
        readonly Label readyLabel = new Label();
        readonly Label projectLabel = new Label();

        public SourceRepairDialog(string workspace, string projectDirectory)
        {
            this.workspace = workspace;
            this.projectDirectory = projectDirectory;
            Name = "DqixSourceRepairForm";
            Text = "DQIX source repair and reconnect";
            Width = 900;
            Height = 620;
            MinimumSize = new Size(720, 460);
            StartPosition = FormStartPosition.CenterScreen;

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoScroll = true;
            flow.Padding = new Padding(12);

            Label caption = new Label();
            caption.Text = "Prepared workspace plan and status. Read-only: nothing is copied, rebuilt or deleted here, and no ROM preparation runs in this window.";
            caption.AutoSize = true;
            caption.MaximumSize = new Size(850, 0);

            readyLabel.Name = "SourceRepairReady";
            readyLabel.AutoSize = true;
            readyLabel.MaximumSize = new Size(850, 0);
            readyLabel.BorderStyle = BorderStyle.FixedSingle;
            readyLabel.Padding = new Padding(6);

            FlowLayoutPanel planButtons = new FlowLayoutPanel();
            planButtons.AutoSize = true;
            planButtons.WrapContents = false;
            Button recheck = NewButton("Recheck", "Recheck");
            recheck.Click += delegate { RefreshStatus(); };
            planButtons.Controls.Add(recheck);
            // A moved build keeps its checkpoint paths pointing at the old folder. This button rewrites
            // those two paths after hashing every manifest; it writes nothing for a valid build.
            Button repair = NewButton("RepairPaths", "Repair moved paths");
            repair.Click += delegate { RunRepair(); };
            planButtons.Controls.Add(repair);

            Label projectCaption = new Label();
            projectCaption.Text = "Project source status. Connect or clear a project's stored source in the Research tab: that tab owns the project lease, so this dialog only reports it.";
            projectCaption.AutoSize = true;
            projectCaption.MaximumSize = new Size(850, 0);

            projectLabel.Name = "ProjectSourceStatus";
            projectLabel.AutoSize = true;
            projectLabel.MaximumSize = new Size(850, 0);
            projectLabel.BorderStyle = BorderStyle.FixedSingle;
            projectLabel.Padding = new Padding(6);

            FlowLayoutPanel projectButtons = new FlowLayoutPanel();
            projectButtons.AutoSize = true;
            projectButtons.WrapContents = false;
            Button close = NewButton("Close", "Close");
            close.Click += delegate { Close(); };
            projectButtons.Controls.Add(close);

            flow.Controls.Add(caption);
            flow.Controls.Add(readyLabel);
            flow.Controls.Add(planButtons);
            flow.Controls.Add(projectCaption);
            flow.Controls.Add(projectLabel);
            flow.Controls.Add(projectButtons);
            Controls.Add(flow);

            RefreshStatus();
        }

        static Button NewButton(string name, string text)
        {
            Button button = new Button();
            button.Name = name;
            button.Text = text;
            button.AccessibleName = text;
            button.AutoSize = true;
            button.Margin = new Padding(4);
            return button;
        }

        /// <summary>Runs the repair for this workspace and shows what it did. Returns the result.</summary>
        public WorkspaceRepair.Result RunRepair()
        {
            WorkspaceRepair.Result result;
            try { result = WorkspaceRepair.Repair(workspace); }
            catch (Exception error) { result = new WorkspaceRepair.Result { State = "invalid", Action = "refused", Reason = error.Message }; }
            RefreshStatus();
            if (result.Action != "none")
                readyLabel.Text += "\r\n\r\nRepair: " + result.State + " -> " + result.Action + "\r\n" + result.Reason +
                    (String.IsNullOrEmpty(result.ReceiptPath) ? "" : "\r\nReceipt: " + result.ReceiptPath);
            return result;
        }

        void RefreshStatus()
        {
            try
            {
                PreparedWorkspaceStatus status = PreparedWorkspaceStatus.Plan(workspace);
                readyLabel.Text = status.Summary().Replace("\r\n", "\n").TrimEnd();
            }
            catch (Exception error)
            {
                readyLabel.Text = "Prepared workspace: unavailable - " + error.Message;
            }
            projectLabel.Text = ProjectText();
        }

        string ProjectText()
        {
            if (String.IsNullOrEmpty(projectDirectory))
                return "No project selected. Open a research project in the viewer; its stored source is shown and changed in the Research tab.";
            string text = "Project: " + projectDirectory + "\r\n\r\nProject source changes happen in the viewer's Research tab while the project is open; this dialog holds no project lease and does not offer them.";
            string stored = Path.Combine(projectDirectory, "dqix-project.json");
            if (File.Exists(stored)) text += "\r\n\r\nProject file: " + stored;
            return text;
        }
    }
}
