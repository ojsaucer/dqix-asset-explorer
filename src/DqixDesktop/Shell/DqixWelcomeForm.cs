using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Dqix.Preparation;

namespace Dqix.Working
{
    /// <summary>
    /// The first screen a new user sees. It offers three actions and nothing else: open a ROM, open a
    /// workspace made earlier, or read the short guide. It speaks in plain words, so a reader who has
    /// never heard of a container, a texture bank or a hex value can still get to a prepared workspace.
    /// The ROM is only ever read; that sentence stands on the screen, not in a log.
    /// </summary>
    public sealed class DqixWelcomeForm : Form
    {
        readonly string sourceRoot;
        readonly string workspaceRoot;
        readonly Button openRom = new Button();
        readonly Button openWorkspace = new Button();
        readonly Button help = new Button();
        readonly Button quit = new Button();
        readonly Label status = new Label();
        readonly Label storage = new Label();
        readonly TextBox guide = new TextBox();

        /// <summary>The workspace the user chose, or null when they closed the screen.</summary>
        public string ChosenWorkspace { get; private set; }

        /// <summary>True when this screen prepared a workspace and it is ready to open.</summary>
        public bool Prepared { get; private set; }

        public DqixWelcomeForm(string sourceRoot, string workspaceRoot)
        {
            this.sourceRoot = sourceRoot;
            this.workspaceRoot = workspaceRoot;
            Text = "DQIX Asset Explorer";
            Width = 780; Height = 560;
            MinimumSize = new Size(680, 500);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Font;

            Label title = new Label
            {
                Dock = DockStyle.Top, Height = 48, Padding = new Padding(16, 16, 16, 0),
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                Text = "Dragon Quest IX Asset Explorer"
            };
            Label intro = new Label
            {
                Dock = DockStyle.Top, Height = 52, Padding = new Padding(16, 4, 16, 0),
                Text = "Look at the pictures, models, maps, music and text inside your own copy of the game, " +
                       "and save them as ordinary files. Your game file is only read. It is never changed."
            };

            openRom.Text = "Open a Dragon Quest IX ROM";
            openRom.Height = 44;
            openRom.Dock = DockStyle.Top;
            openRom.AccessibleDescription = "Choose your own Dragon Quest IX card image and prepare it once.";
            openRom.Click += delegate { OpenRom(); };

            openWorkspace.Text = "Open an existing workspace";
            openWorkspace.Height = 44;
            openWorkspace.Dock = DockStyle.Top;
            openWorkspace.AccessibleDescription = "Open a workspace this program made earlier.";
            openWorkspace.Click += delegate { OpenExisting(); };

            help.Text = "Help and getting started";
            help.Height = 36;
            help.Dock = DockStyle.Top;
            help.Click += delegate { ToggleGuide(); };

            TableLayoutPanel actions = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = 140, ColumnCount = 1, Padding = new Padding(16, 8, 16, 0)
            };
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            actions.Controls.Add(openRom, 0, 0);
            actions.Controls.Add(openWorkspace, 0, 1);
            actions.Controls.Add(help, 0, 2);

            // The space under the three actions says what the explorer holds. It is a list of things, not
            // a list of formats, so a new reader knows what to expect before a 30-minute preparation.
            Label what = new Label
            {
                Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 0),
                Text = "What you will be able to see, once the workspace is ready:" + Environment.NewLine + Environment.NewLine +
                       "  -  Characters, monsters and their colours" + Environment.NewLine +
                       "  -  Every picture in the game, and each map you can stand on" + Environment.NewLine +
                       "  -  Music, sounds and the short films" + Environment.NewLine +
                       "  -  The words the game shows, as readable tables" + Environment.NewLine + Environment.NewLine +
                       "Each one has its own page, a view, and a button to save what you see."
            };

            guide.Multiline = true;
            guide.ReadOnly = true;
            guide.ScrollBars = ScrollBars.Vertical;
            guide.Dock = DockStyle.Fill;
            guide.Visible = false;
            guide.AccessibleName = "Getting started";
            guide.Text = GuideText(workspaceRoot);

            storage.Dock = DockStyle.Bottom;
            storage.Height = 42;
            storage.Padding = new Padding(16, 4, 16, 0);
            storage.Text = StorageText(workspaceRoot);

            status.Dock = DockStyle.Bottom;
            status.Height = 34;
            status.Padding = new Padding(16, 6, 16, 0);
            status.Text = "Start with the first button. Preparation takes a while and runs once.";

            quit.Text = "Close";
            quit.Dock = DockStyle.Bottom;
            quit.Height = 36;
            quit.Click += delegate { Close(); };

            Controls.Add(what);
            Controls.Add(guide);
            Controls.Add(actions);
            Controls.Add(intro);
            Controls.Add(title);
            Controls.Add(storage);
            Controls.Add(status);
            Controls.Add(quit);
        }

        // The short guide. It tells the reader what to expect and what to do when a step fails, in the
        // order the steps happen, with no format names.
        static string GuideText(string workspace)
        {
            return
                "Getting started" + Environment.NewLine + Environment.NewLine +
                "1. Press \"Open a Dragon Quest IX ROM\" and choose the game file you own. " +
                "It usually ends in .nds and is about 128 MB." + Environment.NewLine + Environment.NewLine +
                "2. The program reads the file and says if it can use it. It shows the game name and the size. " +
                "If the name does not match the game, the program explains why and lets you choose another file." + Environment.NewLine + Environment.NewLine +
                "3. The program copies what it needs into a workspace folder. " +
                "It says how much free space it needs before it starts. " + workspace + Environment.NewLine + Environment.NewLine +
                "4. Preparation takes 20 to 40 minutes the first time. The window shows the current step, " +
                "how long it has been running, and a Cancel button. Cancel leaves the workspace safe; " +
                "run it again when you are ready." + Environment.NewLine + Environment.NewLine +
                "5. When preparation ends, the explorer opens. Use the list on the left to choose a kind of thing: " +
                "models, textures, maps, music, text and more. Each page has its own view and its own export buttons." + Environment.NewLine + Environment.NewLine +
                "If a step fails: read the last line of the window. It says which step stopped and what to do first. " +
                "The usual causes are a full disk, a game file from another region, or a workspace folder you cannot write to. " +
                "Fix that cause, then choose the ROM again. Nothing is written beside the program.";
        }

        // The storage figure is an estimate, and the label says so. It uses the free space of the drive the
        // workspace is on, so a user learns about a full disk before a 30-minute run, not after it.
        static string StorageText(string workspace)
        {
            string estimate = "Preparation needs about 3 to 5 GB of free space.";
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(workspace));
                if (String.IsNullOrEmpty(root)) return estimate;
                DriveInfo drive = new DriveInfo(root);
                if (!drive.IsReady) return estimate;
                double free = drive.AvailableFreeSpace / (1024.0 * 1024 * 1024);
                return estimate + " This drive has " + free.ToString("0.0", CultureInfo.InvariantCulture) + " GB free.";
            }
            catch (Exception) { return estimate; }
        }

        void ToggleGuide()
        {
            guide.Visible = !guide.Visible;
            status.Text = guide.Visible ? "The guide is open. Press the button again to close it." : "The guide is closed.";
        }

        void OpenRom()
        {
            string rom;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose your Dragon Quest IX ROM";
                dialog.Filter = "Game file (*.nds)|*.nds|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                rom = dialog.FileName;
            }
            // The compatibility check is the picker's own: it reads the file, names the game, and refuses
            // a file it cannot use in plain words. This screen only reports the outcome.
            using (RomPicker picker = new RomPicker(sourceRoot, workspaceRoot))
            {
                picker.Preselect(rom);
                picker.ShowDialog(this);
                if (String.IsNullOrEmpty(picker.PreparedBuildDirectory)) return;
                Prepared = true;
                ChosenWorkspace = workspaceRoot;
                status.Text = "The workspace is ready. Opening the explorer...";
                Close();
            }
        }

        void OpenExisting()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose the workspace folder this program made earlier.";
                dialog.SelectedPath = workspaceRoot;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string chosen = dialog.SelectedPath;
                CheckpointLocator.Located located = CheckpointLocator.Find(chosen);
                if (located == null || String.IsNullOrEmpty(located.Checkpoint))
                {
                    status.Text = "That folder has no finished workspace. Choose a ROM instead, or pick the folder that has a prepared build.";
                    return;
                }
                ChosenWorkspace = chosen;
                Prepared = false;
                status.Text = "Workspace found. Opening the explorer...";
                Close();
            }
        }
    }
}
