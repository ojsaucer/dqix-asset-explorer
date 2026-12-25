using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Player Preview surface. The assembled chara_pd / chara_pc viewer (the Stage 0/1/2 panel the
// viewer docks into Stage0Host) is the landing view. The old controlled-samples diagnostic
// browser stays available only behind an unchecked toggle, off by default, and never shows a
// manual inventory-index request in front of the user.
public sealed class DqixPlayerPreviewBrowser : UserControl
{
    private readonly TextBox query = new TextBox();
    private readonly ListBox rows = new ListBox();
    private readonly Label status = new Label();
    private readonly Label camera = new Label();
    private readonly ComboBox animation = new ComboBox();
    private readonly PictureBox canvas = new PictureBox();
    private readonly Panel stage0Host = new Panel();
    private readonly Panel diagnosticPanel = new Panel();
    private readonly CheckBox showDiagnostic = new CheckBox();
    private bool suppressDiagnosticToggle;
    private bool diagnosticVisible;
    private bool dragging, panning;
    private Point lastMouse;
    private DqixEquipmentInventoryModel inventory;
    private readonly DqixPlayerPreviewSession session = new DqixPlayerPreviewSession();
    private DqixPlayerPreviewRenderService renderService;

    public DqixPlayerPreviewBrowser()
    {
        Name = "PlayerPreviewBrowser";
        Dock = DockStyle.Fill;

        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        FlowLayoutPanel header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        header.Controls.Add(new Label { Text = "Player Preview - assembled chara_pd / chara_pc", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 5, 16, 3), Name = "PlayerPreviewHeading" });
        showDiagnostic.Text = "Show diagnostic preview";
        showDiagnostic.Name = "ShowDiagnosticPreview";
        showDiagnostic.AutoSize = true;
        showDiagnostic.Checked = false;
        showDiagnostic.Margin = new Padding(3, 5, 3, 3);
        showDiagnostic.AccessibleName = "Show the old diagnostic player preview";
        showDiagnostic.CheckedChanged += delegate { if (!suppressDiagnosticToggle) SetDiagnosticVisible(showDiagnostic.Checked); };
        header.Controls.Add(showDiagnostic);
        layout.Controls.Add(header, 0, 0);

        Panel host = new Panel { Dock = DockStyle.Fill, Name = "PlayerPreviewHost" };
        stage0Host.Name = "Stage0Host"; stage0Host.Dock = DockStyle.Fill; stage0Host.Visible = false;
        diagnosticPanel.Name = "DiagnosticPreviewPanel"; diagnosticPanel.Dock = DockStyle.Fill; diagnosticPanel.Visible = false;

        TableLayoutPanel diagnostic = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Name = "DiagnosticLayout" };
        diagnostic.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        diagnostic.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        diagnostic.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        diagnostic.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        diagnostic.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        diagnostic.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        FlowLayoutPanel filter = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        filter.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        query.Width = 220; query.Name = "InventorySearch"; query.TextChanged += delegate { ApplyFilter(); }; filter.Controls.Add(query);
        diagnostic.Controls.Add(filter, 0, 0); diagnostic.SetColumnSpan(filter, 2);

        rows.Dock = DockStyle.Fill; rows.Name = "EquipmentRows"; rows.HorizontalScrollbar = true;
        rows.SelectedIndexChanged += delegate { SelectCurrent(); };
        diagnostic.Controls.Add(rows, 0, 1);

        TableLayoutPanel preview = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        preview.RowStyles.Add(new RowStyle(SizeType.AutoSize)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize)); preview.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview.Controls.Add(new Label { Text = "Diagnostic Player Preview", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        preview.Controls.Add(new Label { Text = "Explicit hash-bound mesh renderer. Only controlled proven samples are selectable.", AutoSize = true }, 0, 1);
        canvas.Dock = DockStyle.Fill; canvas.SizeMode = PictureBoxSizeMode.Zoom; canvas.BackColor = Color.FromArgb(28, 32, 42); canvas.Name = "PlayerPreviewCanvas"; preview.Controls.Add(canvas, 0, 2);
        canvas.TabStop = true;
        canvas.MouseDown += delegate(object sender, MouseEventArgs e) {
            canvas.Focus();
            if (e.Button == MouseButtons.Left) dragging = true;
            else if (e.Button == MouseButtons.Right) panning = true;
            else return;
            lastMouse = e.Location; canvas.Capture = true;
        };
        canvas.MouseMove += delegate(object sender, MouseEventArgs e) {
            if (!dragging && !panning) return;
            if (dragging) session.Camera.Orbit((e.X - lastMouse.X) * 0.01, (e.Y - lastMouse.Y) * 0.01);
            else session.Camera.Pan(e.X - lastMouse.X, e.Y - lastMouse.Y);
            lastMouse = e.Location; UpdateCamera();
        };
        canvas.MouseUp += delegate { dragging = false; panning = false; canvas.Capture = false; };
        canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) { dragging = false; panning = false; } };
        canvas.MouseWheel += delegate(object sender, MouseEventArgs e) { session.Camera.ZoomBy(e.Delta > 0 ? 0.85 : 1.0 / 0.85); UpdateCamera(); };
        canvas.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Left) { session.Camera.Orbit(-0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { session.Camera.Orbit(0.1, 0); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { session.Camera.Orbit(0, -0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { session.Camera.Orbit(0, 0.1); e.Handled = true; }
            else if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) { session.Camera.ZoomBy(0.85); e.Handled = true; }
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) { session.Camera.ZoomBy(1.0 / 0.85); e.Handled = true; }
            if (e.Handled) UpdateCamera();
        };
        FlowLayoutPanel cameraTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        Button left = new Button { Text = "Rotate left", AutoSize = true }; left.Click += delegate { session.Camera.Orbit(-15, 0); UpdateCamera(); };
        Button right = new Button { Text = "Rotate right", AutoSize = true }; right.Click += delegate { session.Camera.Orbit(15, 0); UpdateCamera(); };
        Button zoomIn = new Button { Text = "Zoom +", AutoSize = true }; zoomIn.Click += delegate { session.Camera.ZoomBy(0.85); UpdateCamera(); };
        Button zoomOut = new Button { Text = "Zoom -", AutoSize = true }; zoomOut.Click += delegate { session.Camera.ZoomBy(1.0 / 0.85); UpdateCamera(); };
        Button resetView = new Button { Text = "Reset view", Name = "PlayerPreviewResetView", AutoSize = true }; resetView.AccessibleName = "Reset camera to the default view"; resetView.Click += delegate { session.Camera.Reset(); UpdateCamera(); };
        camera.AutoSize = true; camera.Name = "CameraState"; cameraTools.Controls.Add(left); cameraTools.Controls.Add(right); cameraTools.Controls.Add(zoomIn); cameraTools.Controls.Add(zoomOut); cameraTools.Controls.Add(resetView); cameraTools.Controls.Add(camera);
        preview.Controls.Add(cameraTools, 0, 3);
        FlowLayoutPanel animationTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        animationTools.Controls.Add(new Label { Text = "Animation", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        animation.DropDownStyle = ComboBoxStyle.DropDownList; animation.Name = "PlayerAnimation"; animation.Items.Add("stand (runtime candidate)"); animation.Items.Add("run (runtime candidate)"); animation.SelectedIndex = 0; animationTools.Controls.Add(animation);
        Button png = new Button { Name = "RequestPlayerPreviewPng", Text = "Request PNG", AutoSize = true }; png.Click += delegate { RequestCapture("png"); };
        Button gif = new Button { Name = "RequestPlayerPreviewGif", Text = "Request GIF", AutoSize = true }; gif.Click += delegate { RequestCapture("gif"); };
        Button render = new Button { Text = "Render rest pose", AutoSize = true }; render.Click += delegate { RenderRestPose(); };
        animationTools.Controls.Add(png); animationTools.Controls.Add(gif); animationTools.Controls.Add(render); preview.Controls.Add(animationTools, 0, 4);
        diagnostic.Controls.Add(preview, 1, 1);

        status.Text = "No inventory index loaded."; status.AutoSize = true; status.Name = "PlayerPreviewStatus"; diagnostic.Controls.Add(status, 0, 3); diagnostic.SetColumnSpan(status, 2);
        diagnosticPanel.Controls.Add(diagnostic);

        host.Controls.Add(diagnosticPanel);
        host.Controls.Add(stage0Host);
        layout.Controls.Add(host, 0, 1);
        Controls.Add(layout);
        UpdateCamera();
    }

    // Stage 0 assembled preview is created by the viewer and docked into this host as the main view.
    public void SetStage0Panel(Control panel)
    {
        stage0Host.Controls.Clear();
        if (panel != null)
        {
            panel.Dock = DockStyle.Fill;
            stage0Host.Controls.Add(panel);
        }
        UpdateViewVisibility();
    }

    // True when the assembled preview is the visible landing view (not the diagnostic panel).
    public bool Stage0Visible { get { return stage0Host.Controls.Count > 0 && !diagnosticVisible; } }
    public bool DiagnosticVisible { get { return diagnosticVisible; } }

    // Optional diagnostic view, off by default. It is never the landing view and the user never
    // needs it to see the assembled player or to load an inventory index.
    public void SetDiagnosticVisible(bool visible)
    {
        if (diagnosticVisible == visible && showDiagnostic.Checked == visible) return;
        diagnosticVisible = visible;
        suppressDiagnosticToggle = true;
        try { showDiagnostic.Checked = visible; }
        finally { suppressDiagnosticToggle = false; }
        UpdateViewVisibility();
    }

    private void UpdateViewVisibility()
    {
        bool hasStage = stage0Host.Controls.Count > 0;
        stage0Host.Visible = hasStage && !diagnosticVisible;
        diagnosticPanel.Visible = diagnosticVisible;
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
