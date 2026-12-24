using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Bounded diagnostic Player Preview surface. It intentionally has no decoder,
// automatic slot inference, or renderer implementation.
public sealed class DqixPlayerPreviewBrowser : UserControl
{
    private readonly TextBox indexPath = new TextBox();
    private readonly TextBox query = new TextBox();
    private readonly ListBox rows = new ListBox();
    private readonly Label status = new Label();
    private readonly Label camera = new Label();
    private readonly ComboBox animation = new ComboBox();
    private readonly PictureBox canvas = new PictureBox();
    private readonly Panel stage0Host = new Panel();
    private readonly RowStyle stage0Row = new RowStyle(SizeType.Absolute, 0);
    private bool dragging;
    private Point lastMouse;
    private DqixEquipmentInventoryModel inventory;
    private readonly DqixPlayerPreviewSession session = new DqixPlayerPreviewSession();
    private DqixPlayerPreviewRenderService renderService;

    public DqixPlayerPreviewBrowser()
    {
        Name = "PlayerPreviewBrowser";
        Dock = DockStyle.Fill;
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(stage0Row);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        FlowLayoutPanel source = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        source.Controls.Add(new Label { Text = "Inventory index", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        indexPath.Width = 360; indexPath.Name = "InventoryIndexPath"; source.Controls.Add(indexPath);
        Button load = new Button { Text = "Load", AutoSize = true, Name = "LoadInventory" };
        load.Click += delegate { LoadIndexFromDialog(); }; source.Controls.Add(load);
        layout.Controls.Add(source, 0, 0); layout.SetColumnSpan(source, 2);

        FlowLayoutPanel filter = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filter.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        query.Width = 220; query.Name = "InventorySearch"; query.TextChanged += delegate { ApplyFilter(); }; filter.Controls.Add(query);
        layout.Controls.Add(filter, 0, 1); layout.SetColumnSpan(filter, 2);

        rows.Dock = DockStyle.Fill; rows.Name = "EquipmentRows"; rows.HorizontalScrollbar = true;
        rows.SelectedIndexChanged += delegate { SelectCurrent(); };
        layout.Controls.Add(rows, 0, 2);

        TableLayoutPanel preview = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        preview.RowStyles.Add(new RowStyle(SizeType.AutoSize)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview.Controls.Add(new Label { Text = "Diagnostic Player Preview", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        preview.Controls.Add(new Label { Text = "Explicit hash-bound mesh renderer. Only controlled proven samples are selectable.", AutoSize = true }, 0, 1);
        canvas.Dock = DockStyle.Fill; canvas.SizeMode = PictureBoxSizeMode.Zoom; canvas.BackColor = Color.FromArgb(28, 32, 42); canvas.Name = "PlayerPreviewCanvas"; preview.Controls.Add(canvas, 0, 2);
        canvas.TabStop = true;
        canvas.MouseDown += delegate(object sender, MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            canvas.Focus(); dragging = true; lastMouse = e.Location; canvas.Capture = true;
        };
        canvas.MouseMove += delegate(object sender, MouseEventArgs e) {
            if (!dragging) return;
            session.Camera.Orbit((e.X - lastMouse.X) * 0.01, (e.Y - lastMouse.Y) * 0.01);
            lastMouse = e.Location; UpdateCamera();
        };
        canvas.MouseUp += delegate { dragging = false; canvas.Capture = false; };
        canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) dragging = false; };
        canvas.MouseWheel += delegate(object sender, MouseEventArgs e) { session.Camera.Zoom(e.Delta > 0 ? -0.1 : 0.1); UpdateCamera(); };
        canvas.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Left) { session.Camera.Orbit(-0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { session.Camera.Orbit(0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { session.Camera.Orbit(0, -0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { session.Camera.Orbit(0, 0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) { session.Camera.Zoom(-0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) { session.Camera.Zoom(0.1); e.Handled = true; }
            if (e.Handled) UpdateCamera();
        };
        FlowLayoutPanel cameraTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        Button left = new Button { Text = "Rotate left", AutoSize = true }; left.Click += delegate { session.Camera.Orbit(-15, 0); UpdateCamera(); };
        Button right = new Button { Text = "Rotate right", AutoSize = true }; right.Click += delegate { session.Camera.Orbit(15, 0); UpdateCamera(); };
        Button zoomIn = new Button { Text = "Zoom +", AutoSize = true }; zoomIn.Click += delegate { session.Camera.Zoom(-0.1); UpdateCamera(); };
        Button zoomOut = new Button { Text = "Zoom -", AutoSize = true }; zoomOut.Click += delegate { session.Camera.Zoom(0.1); UpdateCamera(); };
        camera.AutoSize = true; camera.Name = "CameraState"; cameraTools.Controls.Add(left); cameraTools.Controls.Add(right); cameraTools.Controls.Add(zoomIn); cameraTools.Controls.Add(zoomOut); cameraTools.Controls.Add(camera);
        preview.Controls.Add(cameraTools, 0, 3);
        FlowLayoutPanel animationTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        animationTools.Controls.Add(new Label { Text = "Animation", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        animation.DropDownStyle = ComboBoxStyle.DropDownList; animation.Name = "PlayerAnimation"; animation.Items.Add("stand (runtime candidate)"); animation.Items.Add("run (runtime candidate)"); animation.SelectedIndex = 0; animationTools.Controls.Add(animation);
        Button png = new Button { Name = "RequestPlayerPreviewPng", Text = "Request PNG", AutoSize = true }; png.Click += delegate { RequestCapture("png"); };
        Button gif = new Button { Name = "RequestPlayerPreviewGif", Text = "Request GIF", AutoSize = true }; gif.Click += delegate { RequestCapture("gif"); };
        Button render = new Button { Text = "Render rest pose", AutoSize = true }; render.Click += delegate { RenderRestPose(); };
        animationTools.Controls.Add(png); animationTools.Controls.Add(gif); animationTools.Controls.Add(render); preview.Controls.Add(animationTools, 0, 4);
        layout.Controls.Add(preview, 1, 2);

        stage0Host.Name = "Stage0Host"; stage0Host.Dock = DockStyle.Fill; stage0Host.Visible = false;
        layout.Controls.Add(stage0Host, 0, 3); layout.SetColumnSpan(stage0Host, 2);
        status.Text = "No inventory index loaded."; status.AutoSize = true; status.Name = "PlayerPreviewStatus"; layout.Controls.Add(status, 0, 4); layout.SetColumnSpan(status, 2);
        Controls.Add(layout);
        UpdateCamera();
    }

    // Stage 0 assembled preview is created by the viewer and docked into this host;
    // the browser keeps working without it when only the diagnostic preview is used.
    public void SetStage0Panel(Control panel)
    {
        stage0Host.Controls.Clear();
        if (panel != null)
        {
            panel.Dock = DockStyle.Fill;
            stage0Host.Controls.Add(panel);
        }
        stage0Host.Visible = panel != null;
        stage0Row.Height = panel == null ? 0 : 460;
    }

    public void SetMeshProvider(IDqixPlayerPreviewMeshProvider provider)
    {
        renderService = provider == null ? null : new DqixPlayerPreviewRenderService(provider);
        if (renderService == null) status.Text = "Mesh provider cleared; rendering unavailable.";
        else if (inventory == null) status.Text = "Hash-bound mesh provider connected; inventory index is not loaded.";
        else status.Text = "Hash-bound mesh provider connected; inventory loaded: " + inventory.Rows.Count + " rows.";
    }

    public bool TryLoadIndex(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path))
        {
            status.Text = "Inventory index not found: " + (path ?? "(empty path)");
            return false;
        }
        try
        {
            indexPath.Text = path;
            inventory = DqixEquipmentInventoryJson.Load(path);
            PromoteControlledRuntimeSamples();
            ApplyFilter();
            status.Text = "Loaded workspace inventory: " + inventory.Rows.Count + " rows; unknown/candidate rows retained.";
            return true;
        }
        catch (Exception ex)
        {
            inventory = null; rows.Items.Clear(); status.Text = "Workspace inventory rejected: " + ex.Message; return false;
        }
    }

    private void LoadIndexFromDialog()
    {
        using (OpenFileDialog dialog = new OpenFileDialog { Filter = "Equipment index (*.json)|*.json|All files (*.*)|*.*" })
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            try { indexPath.Text = dialog.FileName; inventory = DqixEquipmentInventoryJson.Load(dialog.FileName); ApplyFilter(); status.Text = "Loaded " + inventory.Rows.Count + " rows; unknown/candidate rows retained."; }
            catch (Exception ex) { status.Text = "Inventory rejected: " + ex.Message; inventory = null; rows.Items.Clear(); }
        }
    }

    private void ApplyFilter()
    {
        rows.Items.Clear();
        if (inventory == null) return;
        inventory.SetFilter(new DqixEquipmentInventoryFilter { Query = query.Text ?? "" });
        foreach (var row in inventory.VisibleRows) rows.Items.Add(row);
    }

    // These are the two narrow runtime-proven rigid samples. Promotion is
    // in-memory UI state only and requires the exact observed member hash and
    // generated resource path; no filename-only or archive-order inference.
    private void PromoteControlledRuntimeSamples()
    {
        if (inventory == null) return;
        foreach (DqixEquipmentInventoryRow row in inventory.Rows)
        {
            if (String.Equals(row.ResourcePath, "p_w024.nsbmd", StringComparison.OrdinalIgnoreCase) &&
                String.Equals(row.SourceHash, "d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c", StringComparison.OrdinalIgnoreCase))
            {
                row.Slot = "weapon"; row.SlotStatus = "proven-controlled-runtime";
                row.ThreeDStatus = "3d-compatible"; row.Compatibility = "yes";
                row.Detail = "Controlled Rusty Sword runtime load/draw evidence; attachment bone remains unresolved.";
            }
            else if (String.Equals(row.ResourcePath, "p_s009.nsbmd", StringComparison.OrdinalIgnoreCase) &&
                String.Equals(row.SourceHash, "0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6", StringComparison.OrdinalIgnoreCase))
            {
                row.Slot = "shield"; row.SlotStatus = "proven-controlled-runtime";
                row.ThreeDStatus = "3d-compatible"; row.Compatibility = "yes";
                row.Detail = "Controlled Rusty Shield runtime load/draw evidence; attachment bone remains unresolved.";
            }
        }
    }

    private void SelectCurrent()
    {
        DqixEquipmentInventoryRow row = rows.SelectedItem as DqixEquipmentInventoryRow;
        if (row == null) return;
        if (!session.Select(row)) status.Text = row.DisplayName + " rejected: not proven 3D-compatible.";
        else
        {
            status.Text = row.DisplayName + " selected; controlled rigid mesh ready. Native attachment/skeleton semantics remain unresolved.";
        }
    }

    private void UpdateCamera()
    {
        camera.Text = string.Format("Yaw {0:0.0}  Pitch {1:0.0}  Distance {2:0.00}", session.Camera.Yaw, session.Camera.Pitch, session.Camera.Distance);
        if (renderService != null && session.Selected.Count > 0) RenderRestPose();
    }

    private void RequestCapture(string format)
    {
        try
        {
            session.CreateCapture(format, 256, 192, 30);
            if (String.Equals(format, "png", StringComparison.OrdinalIgnoreCase))
            {
                if (renderService == null) { status.Text = "PNG blocked: no hash-bound mesh provider is configured."; return; }
                using (Bitmap rendered = renderService.Render(session, "", 256, 192, System.Threading.CancellationToken.None))
                using (SaveFileDialog dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = "player-preview.png" })
                {
                    if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                    rendered.Save(dialog.FileName, System.Drawing.Imaging.ImageFormat.Png);
                    status.Text = "PNG exported: " + dialog.FileName;
                }
                return;
            }
            status.Text = format.ToUpperInvariant() + " request accepted by contract; animation sampler is pending.";
        }
        catch (Exception ex) { status.Text = format.ToUpperInvariant() + " blocked: " + ex.Message; }
    }

    private void RenderRestPose()
    {
        if (renderService == null) { status.Text = "Render blocked: no hash-bound mesh provider is configured."; return; }
        try
        {
            Bitmap next = renderService.Render(session, "", 256, 192, System.Threading.CancellationToken.None);
            Image old = canvas.Image; canvas.Image = next; if (old != null) old.Dispose();
            status.Text = "Rest pose rendered from explicitly selected compatible parts.";
        }
        catch (Exception ex) { status.Text = "Rest pose rejected: " + ex.Message; }
    }
}
