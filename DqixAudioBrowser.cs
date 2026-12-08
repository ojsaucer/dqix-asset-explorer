using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Bounded Audio surface: metadata for native formats and approved PCM WAV play/stop only.
public sealed class DqixAudioBrowser : UserControl
{
    private sealed class Entry
    {
        public string Path;
        public DqixAudioInventory Inventory;
        public override string ToString()
        {
            return System.IO.Path.GetFileName(Path) + " [" + Inventory.Signature + ":" + Inventory.PreviewStatus + "]";
        }
    }

    private readonly ListBox rows = new ListBox();
    private readonly Label status = new Label();
    private readonly Button play = new Button();
    private readonly Button stop = new Button();
    private readonly DqixAudioPreviewSession session = new DqixAudioPreviewSession();
    private readonly List<Entry> entries = new List<Entry>();

    public DqixAudioBrowser()
    {
        Name = "AudioBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Audio", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White }, 0, 0);
        rows.Dock = DockStyle.Fill; rows.Name = "AudioRows"; rows.SelectedIndexChanged += delegate { UpdateSelection(); }; layout.Controls.Add(rows, 0, 1);
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        play.Text = "Play WAV"; play.AutoSize = true; play.Name = "PlayAudioWav"; play.Click += delegate { PlaySelected(); };
        stop.Text = "Stop"; stop.AutoSize = true; stop.Name = "StopAudio"; stop.Click += delegate { session.Stop(); status.Text = "Audio stopped."; };
        actions.Controls.Add(play); actions.Controls.Add(stop); layout.Controls.Add(actions, 0, 2);
        status.Text = "No audio inventory attached."; status.AutoSize = true; status.Name = "AudioStatus"; status.ForeColor = Color.White; layout.Controls.Add(status, 0, 3);
        Controls.Add(layout);
    }

    public int EntryCount { get { return entries.Count; } }

    public void LoadFromDirectory(string directory)
    {
        entries.Clear(); rows.Items.Clear();
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            status.Text = "Audio unavailable: no prepared sound directory."; return;
        }
        string[] extensions = { "*.sdat", "*.strm", "*.swav", "*.swar", "*.sseq", "*.ssar", "*.ssbr", "*.sbnk", "*.wav" };
        foreach (string extension in extensions)
            foreach (string path in Directory.GetFiles(directory, extension, SearchOption.AllDirectories)) AddFile(path);
        status.Text = entries.Count == 0 ? "Audio inventory empty." : "Audio metadata loaded: " + entries.Count + " rows. Native formats are unavailable without an approved decoder.";
    }

    private void AddFile(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string signature = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        if (bytes.Length >= 4) signature = System.Text.Encoding.ASCII.GetString(bytes, 0, 4);
        DqixAudioInventory item = DqixAudioInventory.Create(path, DqixModelResources.Hash(path, System.Threading.CancellationToken.None), signature, signature);
        if (String.Equals(signature, "WAV", StringComparison.OrdinalIgnoreCase) || String.Equals(signature, "RIFF", StringComparison.OrdinalIgnoreCase))
        {
            DqixAudioPreviewResult result = DqixAudioPreviewSession.ValidatePcmWav(bytes);
            item.PreviewStatus = result.Success ? DqixAudioPreviewStatus.Playable : DqixAudioPreviewStatus.Unsupported;
            item.ReasonCode = result.Success ? "none" : result.ReasonCode;
            item.Detail = result.Success ? "Bounded PCM WAV playback." : result.Detail;
        }
        else
        {
            item.PreviewStatus = DqixAudioPreviewStatus.MetadataOnly;
            item.ReasonCode = "metadata-only";
            item.Detail = "Native audio format recognized; playback requires an approved decoder.";
        }
        item.Provenance = "prepared-workspace-file"; item.Confidence = "measured";
        Entry entry = new Entry { Path = path, Inventory = item }; entries.Add(entry); rows.Items.Add(entry);
    }

    private void UpdateSelection()
    {
        Entry entry = rows.SelectedItem as Entry;
        if (entry == null) { play.Enabled = false; return; }
        bool wav = entry.Inventory.PreviewStatus == DqixAudioPreviewStatus.Playable;
        play.Enabled = wav;
        status.Text = wav ? "PCM WAV ready: " + Path.GetFileName(entry.Path) : Path.GetFileName(entry.Path) + ": " + entry.Inventory.Detail;
    }

    private void PlaySelected()
    {
        Entry entry = rows.SelectedItem as Entry;
        if (entry == null || entry.Inventory.PreviewStatus != DqixAudioPreviewStatus.Playable) { status.Text = "Native audio playback unavailable; only validated PCM WAV is supported."; return; }
        DqixAudioPreviewResult result = session.PlayWav(File.ReadAllBytes(entry.Path));
        status.Text = result.Success ? "Playing PCM WAV: " + Path.GetFileName(entry.Path) : "WAV playback failed: " + result.Detail;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) session.Dispose();
        base.Dispose(disposing);
    }
}
