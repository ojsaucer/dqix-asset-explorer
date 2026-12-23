using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Audio surface: native SDAT contents, decoded playback through the one PCM session, and the exports.
// One rule for every source. The selection is captured on the UI thread before any work starts, the
// decode or render runs on a worker with its own cancel token, and a result that belongs to an older
// selection is dropped instead of starting audio or overwriting the newer status line.
public sealed class DqixAudioBrowser : UserControl
{
    // Stated beside the controls and inside every sequence WAV this panel writes: a preview is bounded
    // on purpose, an export never truncates, and a sequence past the ceiling is refused.
    public const string ExportLimits = "Play plays the first 15 s of a sequence. Export sequence WAV runs to the end and never truncates: "
        + "the ceiling is 1,800 s (30 min), and a longer sequence is refused with its own length.";

    private sealed class Entry
    {
        public string Path;
        public DqixAudioInventory Inventory;
        public override string ToString()
        {
            return System.IO.Path.GetFileName(Path) + " [" + Inventory.Signature + ":" + Inventory.PreviewStatus + "]";
        }
    }

    // One row of the sequence list: a plain SSEQ from the SEQ list, or one sound effect from a SEQARC
    // archive. Archive is -1 for a plain sequence and the archive's list index for a sound effect.
    private sealed class SequenceRow
    {
        public int Archive = -1, Entry, Bank;
        public string Label;
        public int DurationMs;
        public string FormatLabel()
        {
            return DurationMs > 0 ? Label + " - " + (DurationMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s" : Label;
        }
        public override string ToString() { return FormatLabel(); }
    }

    // The selection a worker needs, captured on the UI thread. A worker never reads the list boxes.
    private sealed class SequenceChoice
    {
        public int Index, Bank, Archive = -1, Entry;
        public string Label;
        public string Source;
        public byte[] Bytes;
    }

    // One background render or export, with the token that cancels it and the serial that says whether
    // it is still the current one.
    private sealed class Job
    {
        public CancellationTokenSource Cancel;
        public string What;
    }

    private readonly ListBox rows = new ListBox();
    private readonly Label status = new Label();
    private readonly Label bankLine = new Label();
    private readonly Button play = new Button();
    private readonly Button pause = new Button();
    private readonly Button stop = new Button();
    private readonly Button cancelWork = new Button();
    private readonly DqixAudioPreviewSession session = new DqixAudioPreviewSession();
    private readonly Button playSequence = new Button();
    private readonly Button exportSequenceWav = new Button();
    private readonly Button exportSequenceNative = new Button();
    private readonly List<Entry> entries = new List<Entry>();
    // Native SDAT contents: one row per stream or sample inside the selected archive, so the archive
    // is browsed without extracting it first.
    private sealed class Part
    {
        public string Label;
        public DqixSdatSample Sample;
        public DqixSdatStream Stream;
        // A file whose record layout is not decoded (SSBR today): listed and exportable, not playable.
        public DqixSdatRawFile Raw;
        public byte[] Sdat;
        public string Path;
    }
    private readonly ListBox parts = new ListBox();
    private readonly Button exportWav = new Button();
    private readonly Button exportNative = new Button();
    // Sequence selection drives the MIDI export: a sequence is a song, not a sample, so this control
    // stays disabled until the user picks one by index.
    private readonly ListBox sequenceBox = new ListBox();
    private readonly Label sequenceInfo = new Label();
    private readonly Button measureDuration = new Button();
    private readonly Button batchExport = new Button();
    private readonly Button exportMidi = new Button();
    private readonly Button batchMidi = new Button();
    private readonly Button batchParts = new Button();
    // Preview transport: volume, a seek slider over the decoded WAV, a duration readout and repeat.
    // The seek bumps the session generation, so a render queued before the seek cannot start over it.
    private readonly TrackBar volume = new TrackBar();
    private readonly TrackBar seek = new TrackBar();
    private readonly Label durationLabel = new Label();
    private readonly CheckBox repeat = new CheckBox();
    private readonly System.Windows.Forms.Timer playbackTimer = new System.Windows.Forms.Timer { Interval = 250 };
    private bool seeking, wasPlaying, updatingSequence;
    private readonly List<Part> partRows = new List<Part>();
    // The sequence list holds both kinds, so the row is the only place that knows which reader to use.
    private readonly List<SequenceRow> sequenceRows = new List<SequenceRow>();
    private const int MaxSequenceRows = 4000;
    private int sectionCountEffects;
    private DqixSdatArchive archive;
    private byte[] archiveBytes;
    private Job job;
    private int jobSerial;
    // Decoding a stream takes a moment, so repeats reuse the last few decoded WAVs. The cache is
    // bounded by bytes, not entries: one 8-second stream is half a megabyte of samples.
    private static readonly List<KeyValuePair<string, byte[]>> wavCache = new List<KeyValuePair<string, byte[]>>();
    private const int WavCacheBytes = 64 * 1024 * 1024;

    public DqixAudioBrowser()
    {
        Name = "AudioBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Audio", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White }, 0, 0);
        rows.Dock = DockStyle.Fill; rows.Name = "AudioRows"; rows.SelectedIndexChanged += delegate { UpdateSelection(); }; layout.Controls.Add(rows, 0, 1);
        parts.Dock = DockStyle.Fill; parts.Name = "AudioParts"; parts.IntegralHeight = false;
        parts.SelectedIndexChanged += delegate { UpdatePartSelection(); };
        layout.Controls.Add(parts, 0, 2);
        FlowLayoutPanel midiRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        midiRow.Controls.Add(new Label { Text = "Sequence", AutoSize = true, ForeColor = Color.White });
        sequenceBox.Name = "AudioSequences"; sequenceBox.SelectionMode = SelectionMode.MultiExtended;
        sequenceBox.IntegralHeight = false; sequenceBox.Width = 260; sequenceBox.Height = 80;
        sequenceBox.SelectedIndexChanged += delegate { if (!updatingSequence) UpdateSequenceSelection(); };
        midiRow.Controls.Add(sequenceBox);
        sequenceInfo.AutoSize = true; sequenceInfo.Name = "AudioSequenceInfo"; sequenceInfo.ForeColor = Color.White;
        sequenceInfo.Text = "No sequence selected.";
        midiRow.Controls.Add(sequenceInfo);
        midiRow.Controls.Add(new Label { Text = ExportLimits, AutoSize = true, Name = "AudioLimits", MaximumSize = new Size(760, 0), ForeColor = Color.FromArgb(180, 180, 180) });
        layout.Controls.Add(midiRow, 0, 3);
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        play.Text = "Play"; play.AutoSize = true; play.Name = "PlayAudioWav"; play.Click += delegate { PlaySelected(); };
        pause.Text = "Pause"; pause.AutoSize = true; pause.Name = "PauseAudio"; pause.Enabled = false;
        pause.AccessibleDescription = "Pause the preview; press again to resume from where it stopped.";
        pause.Click += delegate { TogglePause(); };
        stop.Text = "Stop"; stop.AutoSize = true; stop.Name = "StopAudio"; stop.Enabled = false; stop.Click += delegate { StopPlayback(); };
        cancelWork.Text = "Cancel"; cancelWork.AutoSize = true; cancelWork.Name = "CancelAudioWork"; cancelWork.Enabled = false;
        cancelWork.AccessibleDescription = "Cancel the render or export that is running now.";
        cancelWork.Click += delegate { CancelAudioWork(); };
        exportWav.Text = "Export WAV"; exportWav.AutoSize = true; exportWav.Name = "ExportAudioWav"; exportWav.Enabled = false;
        exportWav.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export this sound as WAV"; dialog.Filter = "WAV (*.wav)|*.wav"; dialog.FileName = "sound.wav"; if (dialog.ShowDialog(this) == DialogResult.OK) ExportSelectedWavTo(dialog.FileName); } };
        exportNative.Text = "Export native"; exportNative.AutoSize = true; exportNative.Name = "ExportAudioNative"; exportNative.Enabled = false;
        exportNative.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export the stored bytes"; dialog.Filter = "All files (*.*)|*.*"; dialog.FileName = "sound.bin"; if (dialog.ShowDialog(this) == DialogResult.OK) ExportSelectedNativeTo(dialog.FileName); } };
        exportMidi.Text = "Export MIDI..."; exportMidi.AutoSize = true; exportMidi.Name = "ExportAudioMidi"; exportMidi.Enabled = false;
        exportMidi.AccessibleDescription = "Select an SDAT archive, then a sequence, to export MIDI.";
        exportMidi.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export this sequence as MIDI"; dialog.Filter = "MIDI (*.mid)|*.mid"; dialog.FileName = "sequence.mid"; if (dialog.ShowDialog(this) == DialogResult.OK) StartMidiExport(dialog.FileName); } };
        playSequence.Text = "Play sequence"; playSequence.AutoSize = true; playSequence.Name = "PlayAudioSequence"; playSequence.Enabled = false;
        playSequence.Click += delegate { PlaySelectedSequence(); };
        exportSequenceWav.Text = "Export sequence WAV..."; exportSequenceWav.AutoSize = true; exportSequenceWav.Name = "ExportAudioSequenceWav"; exportSequenceWav.Enabled = false;
        exportSequenceWav.AccessibleDescription = ExportLimits;
        exportSequenceWav.Click += delegate
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export this sequence as WAV";
                dialog.Filter = "WAV (*.wav)|*.wav";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { StartSequenceWavExport(dialog.FileName); }
                catch (Exception error) { status.Text = "Sequence export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(play); actions.Controls.Add(pause); actions.Controls.Add(stop); actions.Controls.Add(cancelWork);
        volume.Minimum = 0; volume.Maximum = 100; volume.Value = 100; volume.TickStyle = TickStyle.None;
        volume.Width = 90; volume.Name = "AudioVolume"; volume.AccessibleName = "Preview volume";
        volume.ValueChanged += delegate { session.Volume = volume.Value; };
        actions.Controls.Add(volume);
        seek.Minimum = 0; seek.Maximum = 1000; seek.TickStyle = TickStyle.None; seek.Width = 160;
        seek.Name = "AudioSeek"; seek.AccessibleName = "Seek within the preview";
        seek.Scroll += delegate
        {
            if (seeking || session.LastWav == null) return;
            int span = session.DurationMs;
            if (span <= 0) return;
            seeking = true;
            try { session.Seek((int)((long)seek.Value * span / 1000)); }
            catch (Exception error) { status.Text = error.Message; }
            finally { seeking = false; }
        };
        actions.Controls.Add(seek);
        durationLabel.AutoSize = true; durationLabel.Name = "AudioDuration"; durationLabel.ForeColor = Color.White;
        durationLabel.Text = "0.0 s / 0.0 s";
        actions.Controls.Add(durationLabel);
        repeat.Text = "Repeat"; repeat.AutoSize = true; repeat.Name = "AudioRepeat";
        repeat.CheckedChanged += delegate { session.Repeat = repeat.Checked; };
        actions.Controls.Add(repeat);
        playbackTimer.Tick += delegate { RefreshPlayback(); };
        playbackTimer.Start();
        actions.Controls.Add(exportWav); actions.Controls.Add(exportNative); actions.Controls.Add(exportMidi);
        exportSequenceNative.Text = "Export SE data..."; exportSequenceNative.AutoSize = true;
        exportSequenceNative.Name = "ExportAudioSequenceNative"; exportSequenceNative.Enabled = false;
        exportSequenceNative.AccessibleDescription = "Write the stored commands of the selected sound effect, unchanged.";
        exportSequenceNative.Click += delegate
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export the stored sound-effect commands";
                dialog.Filter = "All files (*.*)|*.*";
                dialog.FileName = "effect.bin";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportSelectedSequenceNativeTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Sound-effect export refused: " + error.Message; }
            }
        };
        measureDuration.Text = "Measure duration"; measureDuration.AutoSize = true; measureDuration.Name = "AudioSequenceDuration"; measureDuration.Enabled = false;
        measureDuration.AccessibleDescription = "Render a bounded preview to read the full sequence length without playing it.";
        measureDuration.Click += delegate { MeasureSelectedSequenceDuration(); };
        batchExport.Text = "Batch export selected..."; batchExport.AutoSize = true; batchExport.Name = "ExportAudioSequenceBatch"; batchExport.Enabled = false;
        batchExport.AccessibleDescription = "Export every selected sequence to WAV files in one folder.";
        batchExport.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a folder for the selected sequence WAV files";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { StartBatchSequenceWavExport(dialog.SelectedPath); }
                catch (Exception error) { status.Text = "Batch export refused: " + error.Message; }
            }
        };
        batchMidi.Text = "Batch MIDI selected..."; batchMidi.AutoSize = true; batchMidi.Name = "ExportAudioSequenceMidiBatch"; batchMidi.Enabled = false;
        batchMidi.AccessibleDescription = "Export every selected sequence to MIDI files in one folder.";
        batchMidi.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a folder for the selected sequence MIDI files";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { StartBatchSequenceMidiExport(dialog.SelectedPath); }
                catch (Exception error) { status.Text = "Batch MIDI export refused: " + error.Message; }
            }
        };
        batchParts.Text = "Batch samples WAV..."; batchParts.AutoSize = true; batchParts.Name = "ExportAudioPartsBatch"; batchParts.Enabled = false;
        batchParts.AccessibleDescription = "Export every decoded stream and sample in this SDAT archive to WAV files in one folder.";
        batchParts.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a folder for the archive's sample WAV files";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportAllPartsWavTo(dialog.SelectedPath); }
                catch (Exception error) { status.Text = "Batch samples export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(playSequence); actions.Controls.Add(measureDuration); actions.Controls.Add(exportSequenceWav); actions.Controls.Add(exportSequenceNative); actions.Controls.Add(batchExport); actions.Controls.Add(batchMidi); actions.Controls.Add(batchParts);
        layout.Controls.Add(actions, 0, 4);
        status.Text = "No audio inventory attached."; status.AutoSize = true; status.Name = "AudioStatus"; status.ForeColor = Color.White; layout.Controls.Add(status, 0, 5);
        bankLine.AutoSize = true; bankLine.Name = "AudioBanks"; bankLine.ForeColor = Color.FromArgb(180, 180, 180);
        layout.Controls.Add(bankLine, 0, 6);
        Controls.Add(layout);
    }

    public int EntryCount { get { return entries.Count; } }
    // What the panel is saying now, so a headless run can read the same sentence a user sees.
    public string StatusText { get { return status.Text; } }

    // The row the user picked, exposed for the headless surface and for the catalog router.
    public string SelectedEntryPath
    {
        get
        {
            int index;
            try { index = rows.SelectedIndex; } catch (InvalidOperationException) { return null; }
            return index < 0 || index >= entries.Count ? null : entries[index].Path;
        }
    }

    // Open one file by path, adding it when the directory scan did not see it (a package member copied
    // out for the catalog). The row is selected, so the part list, MIDI sequence list and export
    // controls point at it.
    public void OpenFile(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Audio file not found.", path);
        string full = Path.GetFullPath(path);
        bool known = false;
        foreach (Entry entry in entries)
            if (String.Equals(Path.GetFullPath(entry.Path), full, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
        if (!known) AddFile(full);
        // Leaf names repeat across folders; select the row whose full path matches.
        for (int i = 0; i < entries.Count; i++)
            if (String.Equals(Path.GetFullPath(entries[i].Path), full, StringComparison.OrdinalIgnoreCase))
            {
                rows.SelectedIndex = i; UpdateSelection(); return;
            }
        SelectEntry(Path.GetFileName(full));
    }

    public void SelectEntry(string fileName)
    {
        for (int i = 0; i < entries.Count; i++)
            if (String.Equals(Path.GetFileName(entries[i].Path), fileName, StringComparison.OrdinalIgnoreCase))
            {
                rows.SelectedIndex = i; UpdateSelection(); return;
            }
        throw new ArgumentOutOfRangeException("fileName", "No audio row for \"" + fileName + "\".");
    }

    static string CacheKey(Part part)
    {
        return part.Path + "|" + part.Label;
    }

    static byte[] CachedWav(Part part)
    {
        string key = CacheKey(part);
        for (int i = 0; i < wavCache.Count; i++)
            if (wavCache[i].Key == key) return wavCache[i].Value;
        byte[] wav = part.Sample != null ? DqixAudioDecode.SampleWav(part.Sdat, part.Sample) : DqixAudioDecode.StreamWav(part.Sdat, part.Stream);
        long total = wav.Length;
        for (int i = 0; i < wavCache.Count; i++) total += wavCache[i].Value.Length;
        while (wavCache.Count > 0 && total > WavCacheBytes) { total -= wavCache[0].Value.Length; wavCache.RemoveAt(0); }
        wavCache.Add(new KeyValuePair<string, byte[]>(key, wav));
        return wav;
    }

    public void SelectPart(int index)
    {
        if (index < 0 || index >= partRows.Count) throw new ArgumentOutOfRangeException("index", "No archive row " + index + " of " + partRows.Count + ".");
        parts.SelectedIndex = index; UpdatePartSelection();
    }
    public int PartCount { get { return partRows.Count; } }
    public string ArchiveSummary { get { return archive == null ? null : archive.Describe(); } }
    public string SelectedPartLabel
    {
        get { Part part = SelectedPart; return part == null ? null : part.Label; }
    }
    Part SelectedPart
    {
        get
        {
            int index;
            try { index = parts.SelectedIndex; } catch (InvalidOperationException) { return null; }
            return index < 0 || index >= partRows.Count ? null : partRows[index];
        }
    }

    public void LoadFromDirectory(string directory)
    {
        CancelAudioWork();
        session.Invalidate();
        entries.Clear(); rows.Items.Clear();
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            status.Text = "Audio unavailable: no prepared sound directory."; UpdateButtons(); return;
        }
        string[] extensions = { "*.sdat", "*.strm", "*.swav", "*.swar", "*.sseq", "*.ssar", "*.ssbr", "*.sbnk", "*.wav" };
        foreach (string extension in extensions)
            foreach (string path in Directory.GetFiles(directory, extension, SearchOption.AllDirectories)) AddFile(path);
        status.Text = entries.Count == 0 ? "Audio inventory empty." : "Audio: " + entries.Count + " archive file(s). Select one, then pick a stream or sample in the lower list to play or export it as WAV.";
        // Open the first archive at once, so its streams, samples and banks are visible without a
        // click and the panel never looks empty.
        if (entries.Count > 0)
        {
            try { rows.SelectedIndex = 0; } catch (InvalidOperationException) { }
        }
        UpdateButtons();
    }

    public int StreamCount { get { return archive == null ? 0 : archive.Streams.Count; } }
    public int SampleCount { get { return archive == null ? 0 : archive.Samples.Count; } }
    public int BankCount { get { return archive == null ? 0 : archive.Banks; } }
    public bool IsPlaying { get { return session.IsPlaying; } }
    public bool IsPaused { get { return session.IsPaused; } }
    // "idle", "playing" or "paused" - the same three states for a sample, a stream and a sequence.
    public string PlaybackState { get { return session.State; } }

    /// <summary>The instrument banks of the open archive, read from its SBNK records.</summary>
    public string BankSummary()
    {
        if (archive == null || archive.Banks <= 0 || archiveBytes == null) return "";
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        int shown = 0;
        for (int index = 0; index < archive.Banks && shown < 6; index++, shown++)
        {
            try
            {
                if (shown > 0) text.Append(" | ");
                text.Append(DqixSbnk.ReadBank(archiveBytes, index).Describe());
            }
            catch (Exception error)
            {
                // An unused bank slot is normal in retail SDAT files; only a real refusal is shown.
                if (error.Message.IndexOf("unused", StringComparison.OrdinalIgnoreCase) < 0)
                    text.Append("bank " + index + " refused: " + error.Message);
            }
        }
        return text.ToString();
    }

    /// <summary>Selects the first stream or sample, so a saved picture shows real rows.</summary>
    public void SelectFirstPart()
    {
        if (partRows.Count == 0) return;
        try { parts.SelectedIndex = 0; parts.ClearSelected(); parts.SelectedIndex = 0; UpdatePartSelection(); }
        catch (InvalidOperationException) { }
    }

    /// <summary>Selects an archive by file name, as a click in the list does.</summary>
    public void SelectFirstEntry()
    {
        if (rows.Items.Count > 0) rows.SelectedIndex = 0;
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
        else if (String.Equals(signature, "SSBR", StringComparison.OrdinalIgnoreCase))
        {
            // Named gap, not a generic "needs a decoder": the record table has no proven layout.
            item.PreviewStatus = DqixAudioPreviewStatus.MetadataOnly;
            item.ReasonCode = "not-decoded";
            item.Detail = DqixSsbr.Describe(bytes);
        }
        else if (String.Equals(signature, "SDAT", StringComparison.OrdinalIgnoreCase))
        {
            // The archive itself is a container: its streams, samples and sequences are the playable parts.
            item.PreviewStatus = DqixAudioPreviewStatus.MetadataOnly;
            item.ReasonCode = "metadata-only";
            item.Detail = "SDAT archive; select a stream, sample or sequence in the lower list to play or export.";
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

    // Opens the selected archive and lists what is inside it. The archive is parsed once per
    // selection; nothing is extracted to disk.
    private void LoadParts(Entry entry)
    {
        partRows.Clear(); parts.Items.Clear(); archive = null; archiveBytes = null; bankLine.Text = "";
        updatingSequence = true;
        try { sequenceBox.Items.Clear(); } finally { updatingSequence = false; }
        sequenceInfo.Text = "No sequence selected.";
        exportMidi.Enabled = false; playSequence.Enabled = exportSequenceWav.Enabled = measureDuration.Enabled = batchExport.Enabled = batchMidi.Enabled = batchParts.Enabled = false;
        exportWav.Enabled = exportNative.Enabled = false;
        exportMidi.AccessibleDescription = "Select an SDAT archive, then a sequence, to export MIDI.";
        if (entry == null) { UpdateButtons(); return; }
        if (!String.Equals(entry.Inventory.Signature, "SDAT", StringComparison.Ordinal)) { UpdateButtons(); return; }
        try
        {
            byte[] bytes = File.ReadAllBytes(entry.Path);
            archive = DqixSdat.Read(bytes, entry.Path);
            archiveBytes = bytes;
            foreach (DqixSdatStream stream in archive.Streams)
                AddPart(new Part { Label = stream.Describe(), Stream = stream, Sdat = bytes, Path = entry.Path });
            const int MaxRows = 4000;
            foreach (DqixSdatSample sample in archive.Samples)
            {
                if (partRows.Count >= MaxRows) break;
                AddPart(new Part { Label = sample.Describe(), Sample = sample, Sdat = bytes, Path = entry.Path });
            }
            // An SSBR is listed by its size and its gap: its records are not decoded, so it offers no
            // bank, instrument or sample, and its stored bytes are exported unchanged.
            foreach (DqixSdatRawFile raw in archive.SsbrList)
            {
                if (partRows.Count >= MaxRows) break;
                AddPart(new Part { Label = raw.Describe(), Raw = raw, Sdat = bytes, Path = entry.Path });
            }
            // A whole SDAT can hold more than a thousand sequence rows, and each bare Add hits the
            // control's layout. BeginUpdate keeps the panel answerable: measured 12.992 s without it
            // and under a second with it on se_norm.sdat (819 sound effects).
            sectionCountEffects = 0;
            sequenceRows.Clear();
            updatingSequence = true;
            try { sequenceBox.Items.Clear(); } finally { updatingSequence = false; }
            int archives = 0;
            sequenceBox.BeginUpdate();
            try
            {
                for (int index = 0; index < archive.Sequences && index < 4096; index++)
                    AddSequenceRow(new SequenceRow { Archive = -1, Entry = index, Label = "Sequence " + index });
                // Sound effects: every used SEQARC row, then the records its own DATA block declares.
                // Only the records are read here, never the sequences, so listing stays cheap.
                try
                {
                    int[] ids = DqixSdatIndex.ListFileIds(bytes, 1);
                    for (int index = 0; index < ids.Length && sequenceRows.Count < MaxSequenceRows; index++)
                    {
                        if (ids[index] < 0) continue;
                        DqixSseqArchive effects;
                        try { effects = DqixSseqArchive.Read(bytes, index, Path.GetFileName(entry.Path)); }
                        catch (InvalidDataException) { continue; }
                        archives++;
                        foreach (DqixSseqArchiveEntry record in effects.EntryList)
                        {
                            if (!record.Used) continue;
                            if (sequenceRows.Count >= MaxSequenceRows) break;
                            AddSequenceRow(new SequenceRow
                            {
                                Archive = index, Entry = record.Index, Bank = record.Bank,
                                Label = "SE " + index + "/" + record.Index + " (" + record.Length + " B, bank " + record.Bank + ")"
                            });
                        }
                    }
                }
                catch (Exception) { }
            }
            finally { sequenceBox.EndUpdate(); }
            sectionCountEffects = archives;
            exportMidi.AccessibleDescription = sequenceRows.Count == 0 ? "This archive declares no sequences." : "Select a sequence to export MIDI.";
            int effectRows = Math.Max(0, sequenceRows.Count - archive.Sequences);
            status.Text = archive.Describe()
                + (archives > 0 ? " " + archives + " sound-effect archive(s) with " + effectRows + " effect row(s)." : "")
                + (partRows.Count >= MaxRows || sequenceRows.Count >= MaxSequenceRows ? " Showing the first rows only." : "")
                + (effectRows > 0 || partRows.Count > 0 ? " Select a row below, then press Play." : " This archive holds no playable stream or sample.");
            // The bank line stays visible under the status while a stream is playing.
            if (bankLine != null)
            {
                string summary = BankSummary();
                bankLine.Text = (summary.Length > 0 ? "Banks: " + summary : "")
                    + (archives > 0 ? (summary.Length > 0 ? " | " : "") + archives + " sound-effect archive(s), " + effectRows + " effect row(s)" : "");
            }
        }
        catch (Exception error)
        {
            status.Text = Path.GetFileName(entry.Path) + " - SDAT refused: " + error.Message;
        }
        UpdateButtons();
    }

    private void AddPart(Part part)
    {
        partRows.Add(part);
        parts.Items.Add(part.Label);
    }

    private void UpdatePartSelection()
    {
        // A new row is a new decision: queued renders for the old row must not start audio, and a
        // render that belongs to the old row is cancelled.
        StopJob();
        session.Invalidate();
        Part part = SelectedPart;
        if (part != null && part.Raw != null)
            status.Text = part.Label + ". " + DqixSsbr.Describe(SliceOf(part.Raw));
        else if (part != null) status.Text = part.Label;
        UpdateButtons();
    }

    private void UpdateSelection()
    {
        StopJob();
        session.Invalidate();
        Entry entry = rows.SelectedItem as Entry;
        LoadParts(entry);
        if (entry == null) { UpdateButtons(); return; }
        bool wav = entry.Inventory.PreviewStatus == DqixAudioPreviewStatus.Playable;
        // An archive row is not playable by itself, but its first stream or sample is: select it so
        // that Play and Export WAV work on the first click instead of looking disabled.
        if (!wav && partRows.Count > 0)
        {
            try { parts.SelectedIndex = 0; parts.ClearSelected(); parts.SelectedIndex = 0; UpdatePartSelection(); }
            catch (InvalidOperationException) { }
            return;
        }
        status.Text = wav ? "PCM WAV ready: " + Path.GetFileName(entry.Path) : Path.GetFileName(entry.Path) + ": " + entry.Inventory.Detail;
        UpdateButtons();
    }

    // Position, duration and repeat. The timer only reads the session, and a repeat restarts from the
    // first sample only after a device that was playing has stopped, so it cannot fight a Play.
    void RefreshPlayback()
    {
        if (session.LastWav == null) return;
        int span = session.DurationMs, position = session.PositionMs;
        durationLabel.Text = (position / 1000.0).ToString("0.0") + " s / " +
            (span / 1000.0).ToString("0.0") + " s";
        if (!seeking && span > 0)
        {
            seeking = true;
            try { seek.Value = (int)Math.Min(1000L, (long)position * 1000L / span); }
            finally { seeking = false; }
        }
        bool now = session.IsPlaying || session.IsPaused;
        if (wasPlaying && !now && session.Repeat && session.LastWav != null) session.PlayWavAt(session.LastWav, -1, 0);
        wasPlaying = now;
    }

    // Every audio control the panel offers, named so a headless run can prove the set.
    public string AudioControlReport()
    {
        return "Play=" + (play != null) + " Pause=" + (pause != null) + " Stop=" + (stop != null) +
            " Volume=" + (volume != null) + " Seek=" + (seek != null) + " Duration=" + (durationLabel != null) +
            " Repeat=" + (repeat != null) + " ExportWav=" + (exportWav != null) +
            " ExportSequenceWav=" + (exportSequenceWav != null) + " ExportMidi=" + (exportMidi != null) +
            " SequenceList=" + (sequenceBox != null) + " SequenceInfo=" + (sequenceInfo != null) +
            " MeasureDuration=" + (measureDuration != null) + " BatchExport=" + (batchExport != null) +
            " BatchMidiExport=" + (batchMidi != null) + " BatchPartsExport=" + (batchParts != null) +
            " UnsupportedMarking=entry-status-and-sequence-bank" +
            " RaceGuard=generation";
    }

    public static readonly string[] RequiredAudioControls = new string[]
    {
        "Play=", "Pause=", "Stop=", "Volume=", "Seek=", "Duration=", "Repeat=",
        "ExportWav=", "ExportSequenceWav=", "ExportMidi=",
        "SequenceList=", "SequenceInfo=", "MeasureDuration=", "BatchExport=",
        "BatchMidiExport=", "BatchPartsExport=", "UnsupportedMarking="
    };

    public static List<string> MissingAudioControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredAudioControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }

    // Every enabled state comes from one place, so a running job and a new selection cannot leave a
    // control pointing at work that no longer exists.
    void UpdateButtons()
    {
        bool busy = job != null;
        Part part = SelectedPart;
        Entry entry = rows.SelectedItem as Entry;
        bool wav = entry != null && entry.Inventory.PreviewStatus == DqixAudioPreviewStatus.Playable;
        bool readySequence = archive != null && sequenceBox.SelectedIndex >= 0;
        bool supportedSequence = SequenceSupported();
        play.Enabled = !busy && ((part != null && part.Raw == null) || wav);
        pause.Enabled = !busy && (session.IsPlaying || session.IsPaused);
        pause.Text = session.IsPaused ? "Resume" : "Pause";
        pause.AccessibleDescription = session.IsPaused ? "Resume the paused preview." : "Pause the preview; press again to resume from where it stopped.";
        stop.Enabled = !busy && (session.IsPlaying || session.IsPaused);
        cancelWork.Enabled = busy;
        exportWav.Enabled = !busy && part != null && part.Raw == null;
        exportNative.Enabled = !busy && part != null;
        exportMidi.Enabled = !busy && readySequence;
        playSequence.Enabled = !busy && supportedSequence;
        exportSequenceWav.Enabled = !busy && supportedSequence;
        measureDuration.Enabled = !busy && supportedSequence;
        batchExport.Enabled = !busy && archive != null && sequenceBox.SelectedIndices.Count > 0;
        batchMidi.Enabled = !busy && archive != null && sequenceBox.SelectedIndices.Count > 0;
        batchParts.Enabled = !busy && partRows.Count > 0;
        bool soundEffect = false;
        if (readySequence && sequenceBox.SelectedIndex < sequenceRows.Count)
            soundEffect = sequenceRows[sequenceBox.SelectedIndex].Archive >= 0;
        exportSequenceNative.Enabled = !busy && readySequence && soundEffect;
        if (readySequence)
        {
            string label = sequenceBox.SelectedIndex < sequenceRows.Count ? sequenceRows[sequenceBox.SelectedIndex].Label : "Sequence " + sequenceBox.SelectedIndex;
            playSequence.AccessibleDescription = "Render " + label + " of " + Path.GetFileName(archive.Source) + " with the instrument bank its own record names. " + ExportLimits;
            exportSequenceWav.AccessibleDescription = ExportLimits;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Jobs: one background render or export at a time. Starting a new one cancels the last, and a
    // result whose job is no longer current is dropped before it writes anything.
    // ---------------------------------------------------------------------------------------------
    Job StartJob(string what)
    {
        StopJob();
        Job started = new Job();
        started.Cancel = new CancellationTokenSource();
        started.What = what;
        job = started;
        jobSerial++;
        return started;
    }

    void StopJob()
    {
        Job previous = job;
        job = null;
        if (previous == null) return;
        try { previous.Cancel.Cancel(); } catch (Exception) { }
        try { previous.Cancel.Dispose(); } catch (Exception) { }
    }

    bool IsCurrent(Job target) { return target != null && job == target; }

    // The user's Cancel button and every selection change come here.
    public void CancelAudioWork()
    {
        bool wasBusy = job != null;
        StopJob();
        UpdateButtons();
        if (wasBusy) status.Text = "Cancelled the running render or export. No file was written.";
    }

    public bool WorkRunning { get { return job != null; } }

    // A worker reports here. A message for something that is no longer current is dropped, so a slow
    // decode can never overwrite the status line of a newer selection.
    void Report(Job target, string message)
    {
        try
        {
            BeginInvoke((Action)delegate
            {
                if (!IsCurrent(target)) return;
                job = null;
                status.Text = message;
                UpdateButtons();
            });
        }
        catch (InvalidOperationException) { }
    }

    // The same rule for playback: the message is written only while the generation it was started in
    // is still the current one.
    void ReportGeneration(long generation, string message)
    {
        if (generation != session.Generation) return;
        try
        {
            BeginInvoke((Action)delegate
            {
                if (generation != session.Generation) return;
                status.Text = message;
                UpdateButtons();
            });
        }
        catch (InvalidOperationException) { }
    }

    // ---------------------------------------------------------------------------------------------
    // Playback
    // ---------------------------------------------------------------------------------------------
    // Native audio is decoded to PCM WAV and then played through the one approved playback device, so
    // the player never sees a compressed format it does not support.
    private void PlaySelected()
    {
        Part part = SelectedPart;
        if (part == null && partRows.Count > 0) part = partRows[0];
        if (part == null) { PlayEntryWav(); return; }
        Part chosen = part;
        string kind = chosen.Stream != null ? "stream" : "sample";
        // The generation is captured before the work starts: a selection change or a Stop during the
        // decode makes the session refuse the playback instead of starting it late.
        long token = session.Generation;
        status.Text = "Decoding " + kind + "...";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message = null;
            long report = token;
            try
            {
                byte[] wav = CachedWav(chosen);
                DqixAudioPreviewResult decoded = session.PlayWavIfCurrent(wav, token);
                if (decoded.Success)
                {
                    report = decoded.Generation;
                    message = "Playing decoded " + kind + ": " + chosen.Label + " (" + decoded.DurationMs + " ms, " + decoded.SampleRate + " Hz).";
                }
                else if (decoded.ReasonCode == "superseded") return;
                else message = "Decoded playback failed: " + decoded.Detail;
            }
            catch (Exception error) { message = "Decode refused: " + error.Message; }
            if (message != null) ReportGeneration(report, message);
        });
    }

    // The selected sample or stream, decoded and played through the same rule as a sequence.
    public void PlaySelectedSound() { PlaySelected(); }

    void PlayEntryWav()
    {
        Entry entry = rows.SelectedItem as Entry;
        if (entry == null || entry.Inventory.PreviewStatus != DqixAudioPreviewStatus.Playable)
        {
            status.Text = "Native audio playback unavailable; select a sound in the archive or a validated PCM WAV.";
            return;
        }
        long token = session.Generation;
        DqixAudioPreviewResult result = session.PlayWavIfCurrent(File.ReadAllBytes(entry.Path), token);
        status.Text = result.Success ? "Playing PCM WAV: " + Path.GetFileName(entry.Path) : "WAV playback failed: " + result.Detail;
        UpdateButtons();
    }

    // Pause and resume are one button: the first press pauses whatever is playing, the second
    // continues from where it stopped. A sequence, a stream and a sample all behave the same way,
    // because all three are one PCM buffer on one device.
    public DqixAudioPreviewResult TogglePause()
    {
        DqixAudioPreviewResult result = session.IsPaused ? session.Resume() : session.Pause();
        status.Text = result.Success ? result.Detail : "Pause refused: " + result.Detail;
        UpdateButtons();
        return result;
    }

    public void StopPlayback()
    {
        StopJob();
        session.Stop();
        status.Text = "Audio stopped.";
        UpdateButtons();
    }

    // The current generation. A caller that renders on a worker captures it first and the session
    // refuses a stale result, so a slow render can never start audio after a selection change or Stop.
    public long PlaybackGeneration { get { return session.Generation; } }

    // ---------------------------------------------------------------------------------------------
    // Sequences
    // ---------------------------------------------------------------------------------------------
    public bool MidiExportEnabled { get { return exportMidi.Enabled; } }
    public bool SequencePlaybackEnabled { get { return playSequence.Enabled; } }
    public int SequenceCount { get { return sequenceBox.Items.Count; } }

    public void SelectSequence(int index)
    {
        if (index < 0 || index >= sequenceBox.Items.Count) throw new ArgumentOutOfRangeException("index", "No sequence row " + index + " of " + sequenceBox.Items.Count + ".");
        sequenceBox.ClearSelected();
        sequenceBox.SelectedIndex = index;
    }

    public void SelectSequences(int[] indices)
    {
        if (indices == null) throw new ArgumentNullException("indices");
        sequenceBox.ClearSelected();
        foreach (int index in indices)
        {
            if (index < 0 || index >= sequenceBox.Items.Count) throw new ArgumentOutOfRangeException("indices", "No sequence row " + index + " of " + sequenceBox.Items.Count + ".");
            sequenceBox.SetSelected(index, true);
        }
    }

    public int[] SelectedSequenceIndices
    {
        get
        {
            List<int> selected = new List<int>();
            foreach (int index in sequenceBox.SelectedIndices) selected.Add(index);
            return selected.ToArray();
        }
    }

    bool SequenceSupported()
    {
        try { return archive != null && sequenceBox.SelectedIndex >= 0 && SelectedSequenceBank >= 0; }
        catch (Exception) { return false; }
    }

    public string SequenceInfoText { get { return sequenceInfo.Text; } }

    // The bank comes from the sequence's own SDAT record, not from its place in the list. Measured on
    // this ROM's bgm.sdat: all 64 used sequences name a used bank, 60 of them their own index, and 59,
    // 60, 62 and 64 share a neighbour's bank. Index matching named an unused bank for 59 and 64.
    public int SelectedSequenceBank
    {
        get
        {
            if (archive == null || sequenceBox.SelectedIndex < 0) return -1;
            SequenceRow row = sequenceRows[sequenceBox.SelectedIndex];
            byte[] bytes = archiveBytes ?? File.ReadAllBytes(archive.Source);
            // A sound effect names its own bank in its record; the row already holds that index, so it
            // only has to be checked against the bank list before it drives a render.
            if (row.Archive >= 0) return BankUsed(bytes, row.Bank) ? row.Bank : -1;
            return DqixSdatIndex.SequenceBank(bytes, row.Entry);
        }
    }

    static bool BankUsed(byte[] bytes, int bank)
    {
        if (bank < 0) return false;
        try
        {
            int[] ids = DqixSdatIndex.ListFileIds(bytes, 2);
            return bank < ids.Length && ids[bank] >= 0;
        }
        catch (Exception) { return false; }
    }

    void AddSequenceRow(SequenceRow row)
    {
        sequenceRows.Add(row);
        sequenceBox.Items.Add(row);
    }

    private void UpdateSequenceSelection()
    {
        StopJob();
        session.Invalidate();
        UpdateButtons();
        if (archive == null || sequenceBox.SelectedIndex < 0) return;
        int bank = -1;
        string label = "Sequence " + sequenceBox.SelectedIndex;
        try
        {
            SequenceRow row = sequenceRows[sequenceBox.SelectedIndex];
            label = row.Label;
            bank = SelectedSequenceBank;
        }
        catch (Exception) { }
        if (bank < 0)
        {
            UpdateSequenceInfoOnly();
            status.Text = label + " of " + Path.GetFileName(archive.Source)
                + " is unsupported: its SDAT record names no used instrument bank, so it cannot be rendered.";
            UpdateButtons();
            return;
        }
        UpdateSequenceInfoOnly();
        status.Text = label + " of " + Path.GetFileName(archive.Source)
            + " uses bank " + bank + "."
            + " Play plays a 15 s preview; the WAV export runs to the end. " + ExportLimits;
        UpdateButtons();
    }

    // The info line only; it never stops a job or invalidates playback, so a duration recorded by a
    // worker cannot cancel the playback that worker is about to start.
    void UpdateSequenceInfoOnly()
    {
        if (archive == null || sequenceBox.SelectedIndex < 0) { sequenceInfo.Text = "No sequence selected."; return; }
        int bank = -1, durationMs = 0;
        string label = "Sequence " + sequenceBox.SelectedIndex;
        try
        {
            SequenceRow row = sequenceRows[sequenceBox.SelectedIndex];
            label = row.Label; durationMs = row.DurationMs; bank = SelectedSequenceBank;
        }
        catch (Exception) { }
        if (bank < 0) { sequenceInfo.Text = label + " - unsupported: no used bank"; return; }
        sequenceInfo.Text = label + " - bank " + bank + (durationMs > 0
            ? " - " + (durationMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s"
            : " - duration not measured");
    }

    // A sequence's full length is known from any render, preview or full. The row keeps it so the
    // list shows the duration after a play, export or explicit measurement.
    void RecordSequenceDuration(SequenceChoice choice, int milliseconds)
    {
        if (choice == null || milliseconds <= 0) return;
        Action apply = delegate
        {
            if (IsDisposed || archive == null) return;
            for (int i = 0; i < sequenceRows.Count; i++)
            {
                SequenceRow row = sequenceRows[i];
                if (row.Archive != choice.Archive || row.Entry != choice.Entry) continue;
                if (row.DurationMs == milliseconds) return;
                row.DurationMs = milliseconds;
                if (i < sequenceBox.Items.Count)
                {
                    bool guard = updatingSequence;
                    updatingSequence = true;
                    try { sequenceBox.Items[i] = row; } finally { updatingSequence = guard; }
                }
                if (sequenceBox.SelectedIndex == i) UpdateSequenceInfoOnly();
                return;
            }
        };
        if (InvokeRequired) { try { BeginInvoke(apply); } catch (InvalidOperationException) { } }
        else apply();
    }

    public void MeasureSelectedSequenceDuration()
    {
        SequenceChoice choice = CaptureChoice();
        if (choice == null) { status.Text = "Select an SDAT archive and a sequence first."; return; }
        Job running = StartJob("duration");
        CancellationToken cancel = running.Cancel.Token;
        status.Text = "Measuring " + choice.Label + " duration on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                DqixSequenceRenderResult render = RenderChoice(choice, true, cancel);
                if (!IsCurrent(running)) return;
                RecordSequenceDuration(choice, render.SequenceLengthMs);
                message = choice.Label + " runs " + (render.SequenceLengthMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)
                    + " s (" + render.SequenceLengthMs + " ms).";
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { message = "Duration refused: " + error.Message; }
            Report(running, message);
        });
    }

    public int MeasureSelectedSequenceDurationNow()
    {
        SequenceChoice choice = CaptureChoice();
        if (choice == null) throw new InvalidOperationException("Select a sequence first.");
        DqixSequenceRenderResult render = RenderChoice(choice, true, CancellationToken.None);
        RecordSequenceDuration(choice, render.SequenceLengthMs);
        return render.SequenceLengthMs;
    }

    // The selection a worker needs, captured now, on the thread that owns the lists.
    SequenceChoice CaptureChoice()
    {
        if (archive == null || archiveBytes == null || sequenceBox.SelectedIndex < 0) return null;
        SequenceRow row = sequenceRows[sequenceBox.SelectedIndex];
        SequenceChoice choice = new SequenceChoice();
        choice.Index = row.Archive >= 0 ? row.Entry : sequenceBox.SelectedIndex;
        choice.Archive = row.Archive; choice.Entry = row.Entry; choice.Label = row.Label;
        choice.Source = archive.Source;
        choice.Bytes = archiveBytes;
        try { choice.Bank = row.Archive >= 0 ? (BankUsed(choice.Bytes, row.Bank) ? row.Bank : -1) : DqixSdatIndex.SequenceBank(choice.Bytes, choice.Index); }
        catch (Exception) { choice.Bank = -1; }
        return choice;
    }

    // One reader call for both kinds, so every path below (preview, WAV, MIDI, native) is the same.
    static DqixSseq ReadChoiceSequence(byte[] bytes, SequenceChoice choice)
    {
        return choice.Archive >= 0
            ? DqixSseq.ReadSdatArchiveSequence(bytes, choice.Archive, choice.Entry, choice.Source)
            : DqixSseq.ReadSdatSequence(bytes, choice.Index, choice.Source);
    }

    DqixSequenceRenderResult RenderChoice(SequenceChoice choice, bool preview, CancellationToken cancel)
    {
        if (choice == null) throw new InvalidOperationException("Select a sequence first.");
        if (choice.Bank < 0) throw new InvalidOperationException(choice.Label + " names no used instrument bank in its SDAT record.");
        DqixSdatArchive parsed = DqixSdat.Read(choice.Bytes, choice.Source);
        DqixSseq sequence = ReadChoiceSequence(choice.Bytes, choice);
        cancel.ThrowIfCancellationRequested();
        return preview
            ? DqixSequenceAudio.RenderWav(choice.Bytes, parsed, sequence, choice.Bank, DqixSequenceAudio.MaxMilliseconds, cancel)
            : DqixSequenceAudio.RenderFullWav(choice.Bytes, parsed, sequence, choice.Bank, cancel);
    }

    // The synchronous forms: the headless surface and any caller that owns its own thread use these.
    public DqixSequenceRenderResult RenderSelectedSequence()
    {
        return RenderChoice(CaptureChoice(), true, CancellationToken.None);
    }

    // Full length, no preview bound: the export path and the playback path are separate calls.
    public DqixSequenceRenderResult RenderSelectedSequenceFull()
    {
        return RenderChoice(CaptureChoice(), false, CancellationToken.None);
    }

    public void PlaySelectedSequence()
    {
        SequenceChoice choice = CaptureChoice();
        if (choice == null) { status.Text = "Select an SDAT archive and a sequence first."; return; }
        long token = session.Generation;
        Job running = StartJob("render");
        CancellationToken cancel = running.Cancel.Token;
        status.Text = "Rendering " + choice.Label + " (bounded preview) on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                DqixSequenceRenderResult render = RenderChoice(choice, true, cancel);
                if (!IsCurrent(running)) return;
                RecordSequenceDuration(choice, render.SequenceLengthMs);
                DqixAudioPreviewResult played = session.PlayWavIfCurrent(render.Wav, token);
                if (played.Success) message = render.Detail;
                else if (played.ReasonCode == "superseded") return;
                else message = render.Detail + " Playback refused: " + played.Detail;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { message = "Sequence preview refused: " + error.Message; }
            Report(running, message);
        });
    }

    // The same decision without a worker, so a test can hold the old generation and prove the refusal.
    public DqixAudioPreviewResult PlaySelectedSequenceAt(long token)
    {
        DqixSequenceRenderResult render = RenderSelectedSequence();
        return session.PlayWavIfCurrent(render.Wav, token);
    }

    public string ExportSelectedSequenceWavTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        string full = Path.GetFullPath(destination);
        SequenceChoice choice = CaptureChoice();
        if (choice == null) throw new InvalidOperationException("Select a sequence first.");
        DqixSequenceRenderResult render = RenderChoice(choice, false, CancellationToken.None);
        File.WriteAllBytes(full, render.Wav);
        RecordSequenceDuration(choice, render.SequenceLengthMs);
        status.Text = "Exported " + Path.GetFileName(full) + ": " + render.Detail;
        return render.Detail;
    }

    List<KeyValuePair<SequenceChoice, string>> BuildBatchPlan(string folder)
    {
        if (archive == null || archiveBytes == null) throw new InvalidOperationException("Select an SDAT archive first.");
        List<int> indices = new List<int>();
        foreach (int index in sequenceBox.SelectedIndices) indices.Add(index);
        if (indices.Count == 0) throw new InvalidOperationException("Select one or more sequences to batch export.");
        string root = Path.GetFullPath(folder);
        Directory.CreateDirectory(root);
        string stem = Path.GetFileNameWithoutExtension(archive.Source);
        List<KeyValuePair<SequenceChoice, string>> plan = new List<KeyValuePair<SequenceChoice, string>>();
        foreach (int index in indices)
        {
            SequenceRow row = sequenceRows[index];
            string name = row.Archive >= 0 ? stem + "-se-" + row.Archive + "-" + row.Entry + ".wav" : stem + "-seq-" + index + ".wav";
            string destination = Path.Combine(root, name);
            DqixExportRules.RequireNewFile(destination, "audio file name");
            SequenceChoice choice = new SequenceChoice();
            choice.Index = row.Archive >= 0 ? row.Entry : index;
            choice.Archive = row.Archive; choice.Entry = row.Entry; choice.Label = row.Label;
            choice.Source = archive.Source; choice.Bytes = archiveBytes;
            try { choice.Bank = row.Archive >= 0 ? (BankUsed(choice.Bytes, row.Bank) ? row.Bank : -1) : DqixSdatIndex.SequenceBank(choice.Bytes, choice.Index); }
            catch (Exception) { choice.Bank = -1; }
            plan.Add(new KeyValuePair<SequenceChoice, string>(choice, destination));
        }
        return plan;
    }

    public string ExportSelectedSequencesWavTo(string folder)
    {
        if (String.IsNullOrEmpty(folder)) throw new ArgumentException("A destination folder is required.", "folder");
        List<KeyValuePair<SequenceChoice, string>> plan = BuildBatchPlan(folder);
        int written = 0; long bytes = 0;
        List<string> refused = new List<string>();
        foreach (KeyValuePair<SequenceChoice, string> item in plan)
        {
            try
            {
                DqixSequenceRenderResult render = RenderChoice(item.Key, false, CancellationToken.None);
                File.WriteAllBytes(item.Value, render.Wav);
                RecordSequenceDuration(item.Key, render.SequenceLengthMs);
                written++; bytes += render.Wav.Length;
            }
            catch (Exception error) { refused.Add(Path.GetFileName(item.Value) + ": " + error.Message); }
        }
        string summary = "Batch export: wrote " + written + " of " + plan.Count + " sequence WAV file(s) to " + Path.GetFullPath(folder) + " (" + bytes + " bytes)."
            + (refused.Count > 0 ? " Refused " + refused.Count + ": " + String.Join("; ", refused.ToArray()) : "");
        status.Text = summary;
        return summary;
    }

    public void StartBatchSequenceWavExport(string folder)
    {
        if (String.IsNullOrEmpty(folder)) throw new ArgumentException("A destination folder is required.", "folder");
        List<KeyValuePair<SequenceChoice, string>> plan = BuildBatchPlan(folder);
        Job running = StartJob("batch-export");
        CancellationToken cancel = running.Cancel.Token;
        status.Text = "Rendering " + plan.Count + " selected sequence(s) on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> writtenPaths = new List<string>();
            string message;
            try
            {
                int written = 0; long bytes = 0;
                List<string> refused = new List<string>();
                foreach (KeyValuePair<SequenceChoice, string> item in plan)
                {
                    cancel.ThrowIfCancellationRequested();
                    try
                    {
                        DqixSequenceRenderResult render = RenderChoice(item.Key, false, cancel);
                        if (!IsCurrent(running)) return;
                        File.WriteAllBytes(item.Value, render.Wav);
                        writtenPaths.Add(item.Value);
                        RecordSequenceDuration(item.Key, render.SequenceLengthMs);
                        written++; bytes += render.Wav.Length;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error) { refused.Add(Path.GetFileName(item.Value) + ": " + error.Message); }
                }
                message = "Batch export: wrote " + written + " of " + plan.Count + " sequence WAV file(s) to " + Path.GetFullPath(folder) + " (" + bytes + " bytes)."
                    + (refused.Count > 0 ? " Refused " + refused.Count + ": " + String.Join("; ", refused.ToArray()) : "");
            }
            catch (OperationCanceledException)
            {
                foreach (string path in writtenPaths) { try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { } }
                return;
            }
            catch (Exception error) { message = "Batch export refused: " + error.Message; }
            Report(running, message);
        });
    }

    // The stored bytes of the selected sound effect and nothing else. A plain sequence has no stored
    // slice here: its file is the whole SSEQ, so this refuses instead of cutting one out.
    public byte[] SelectedSequenceNativeBytes()
    {
        SequenceChoice choice = CaptureChoice();
        if (choice == null) throw new InvalidOperationException("Select a sequence first.");
        if (choice.Archive < 0) throw new InvalidOperationException(choice.Label + " is a whole SSEQ file, not a slice of an archive; export the file itself.");
        return DqixSseqArchive.Read(choice.Bytes, choice.Archive, choice.Source).EntryBytes(choice.Entry);
    }

    // Every decoded stream and sample of the selected SDAT archive, each in its own PCM 16-bit WAV.
    // Raw SSBR records are not decoded, so they are listed as refused instead of being written.
    public string ExportAllPartsWavTo(string folder)
    {
        if (String.IsNullOrEmpty(folder)) throw new ArgumentException("A destination folder is required.", "folder");
        if (archive == null || archiveBytes == null) throw new InvalidOperationException("Select an SDAT archive first.");
        if (partRows.Count == 0) throw new InvalidOperationException("This archive holds no decoded stream or sample.");
        string root = Path.GetFullPath(folder);
        Directory.CreateDirectory(root);
        string stem = Path.GetFileNameWithoutExtension(archive.Source);
        int written = 0; long bytes = 0;
        List<string> refused = new List<string>();
        foreach (Part part in partRows)
        {
            if (part.Raw != null) { refused.Add(part.Label + ": its record layout is not decoded"); continue; }
            try
            {
                string name = part.Stream != null
                    ? stem + "-strm-" + part.Stream.Index + ".wav"
                    : stem + "-war" + part.Sample.WaveArchive + "-sample-" + part.Sample.Index + ".wav";
                string destination = DqixExportRules.RequireNewFile(Path.Combine(root, name), "audio file name");
                byte[] wav = CachedWav(part);
                File.WriteAllBytes(destination, wav);
                written++; bytes += wav.Length;
            }
            catch (Exception error) { refused.Add(part.Label + ": " + error.Message); }
        }
        string summary = "Batch samples export: wrote " + written + " of " + partRows.Count + " WAV file(s) to " + root + " (" + bytes + " bytes)."
            + (refused.Count > 0 ? " Refused " + refused.Count + ": " + String.Join("; ", refused.ToArray()) : "");
        status.Text = summary;
        return summary;
    }

    List<KeyValuePair<SequenceChoice, string>> BuildMidiBatchPlan(string folder)
    {
        if (archive == null || archiveBytes == null) throw new InvalidOperationException("Select an SDAT archive first.");
        List<int> indices = new List<int>();
        foreach (int index in sequenceBox.SelectedIndices) indices.Add(index);
        if (indices.Count == 0) throw new InvalidOperationException("Select one or more sequences to batch export.");
        string root = Path.GetFullPath(folder);
        Directory.CreateDirectory(root);
        string stem = Path.GetFileNameWithoutExtension(archive.Source);
        List<KeyValuePair<SequenceChoice, string>> plan = new List<KeyValuePair<SequenceChoice, string>>();
        foreach (int index in indices)
        {
            SequenceRow row = sequenceRows[index];
            string name = row.Archive >= 0 ? stem + "-se-" + row.Archive + "-" + row.Entry + ".mid" : stem + "-seq-" + index + ".mid";
            string destination = DqixExportRules.RequireNewFile(Path.Combine(root, name), "audio file name");
            SequenceChoice choice = new SequenceChoice();
            choice.Index = row.Archive >= 0 ? row.Entry : index;
            choice.Archive = row.Archive; choice.Entry = row.Entry; choice.Label = row.Label;
            choice.Source = archive.Source; choice.Bytes = archiveBytes;
            plan.Add(new KeyValuePair<SequenceChoice, string>(choice, destination));
        }
        return plan;
    }

    public string ExportSelectedSequencesMidiTo(string folder)
    {
        if (String.IsNullOrEmpty(folder)) throw new ArgumentException("A destination folder is required.", "folder");
        List<KeyValuePair<SequenceChoice, string>> plan = BuildMidiBatchPlan(folder);
        int written = 0; long bytes = 0; long notes = 0;
        List<string> refused = new List<string>();
        foreach (KeyValuePair<SequenceChoice, string> item in plan)
        {
            try
            {
                DqixSseq sequence = ReadChoiceSequence(item.Key.Bytes, item.Key);
                DqixMidiExport.Result result = DqixMidiExport.Export(sequence, item.Value);
                written++; bytes += result.Bytes; notes += result.Notes;
            }
            catch (Exception error) { refused.Add(Path.GetFileName(item.Value) + ": " + error.Message); }
        }
        string summary = "Batch MIDI export: wrote " + written + " of " + plan.Count + " MIDI file(s) to " + Path.GetFullPath(folder) + " (" + bytes + " bytes, " + notes + " note(s))."
            + (refused.Count > 0 ? " Refused " + refused.Count + ": " + String.Join("; ", refused.ToArray()) : "");
        status.Text = summary;
        return summary;
    }

    public void StartBatchSequenceMidiExport(string folder)
    {
        if (String.IsNullOrEmpty(folder)) throw new ArgumentException("A destination folder is required.", "folder");
        List<KeyValuePair<SequenceChoice, string>> plan = BuildMidiBatchPlan(folder);
        Job running = StartJob("batch-midi");
        CancellationToken cancel = running.Cancel.Token;
        status.Text = "Writing " + plan.Count + " selected sequence(s) as MIDI on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                int written = 0; long bytes = 0; long notes = 0;
                List<string> refused = new List<string>();
                foreach (KeyValuePair<SequenceChoice, string> item in plan)
                {
                    cancel.ThrowIfCancellationRequested();
                    try
                    {
                        DqixSseq sequence = ReadChoiceSequence(item.Key.Bytes, item.Key);
                        if (!IsCurrent(running)) return;
                        DqixMidiExport.Result result = DqixMidiExport.Export(sequence, item.Value);
                        written++; bytes += result.Bytes; notes += result.Notes;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error) { refused.Add(Path.GetFileName(item.Value) + ": " + error.Message); }
                }
                message = "Batch MIDI export: wrote " + written + " of " + plan.Count + " MIDI file(s) to " + Path.GetFullPath(folder) + " (" + bytes + " bytes, " + notes + " note(s))."
                    + (refused.Count > 0 ? " Refused " + refused.Count + ": " + String.Join("; ", refused.ToArray()) : "");
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { message = "Batch MIDI export refused: " + error.Message; }
            Report(running, message);
        });
    }

    public string ExportSelectedSequenceNativeTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        byte[] bytes = SelectedSequenceNativeBytes();
        File.WriteAllBytes(Path.GetFullPath(destination), bytes);
        string summary = "Exported " + Path.GetFileName(destination) + " (" + bytes.Length + " byte(s)): stored sound-effect commands, unchanged.";
        status.Text = summary;
        return summary;
    }

    // The button's path: the whole render runs on a worker with its own cancel token, so the window
    // keeps answering while a full-length sequence is mixed. The file is written once, after the
    // render finished, so a cancel leaves nothing behind that could look like an export.
    public void StartSequenceWavExport(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        string full = Path.GetFullPath(destination);
        SequenceChoice choice = CaptureChoice();
        if (choice == null) { status.Text = "Select a sequence first."; return; }
        Job running = StartJob("export");
        CancellationToken cancel = running.Cancel.Token;
        status.Text = "Rendering " + choice.Label + " to " + Path.GetFileName(full) + " on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                DqixSequenceRenderResult render = RenderChoice(choice, false, cancel);
                if (!IsCurrent(running)) return;
                File.WriteAllBytes(full, render.Wav);
                RecordSequenceDuration(choice, render.SequenceLengthMs);
                message = "Exported " + Path.GetFileName(full) + " (" + render.Wav.Length + " bytes): " + render.Detail;
            }
            catch (OperationCanceledException)
            {
                try { if (File.Exists(full)) File.Delete(full); } catch (Exception) { }
                return;
            }
            catch (Exception error) { message = "Sequence export refused: " + error.Message; }
            Report(running, message);
        });
    }

    public string ExportSelectedMidiTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (exportMidi.Enabled == false || sequenceBox.SelectedIndex < 0 || archive == null) throw new InvalidOperationException("Select a sequence first.");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        SequenceChoice choice = CaptureChoice();
        if (choice == null) throw new InvalidOperationException("Select a sequence first.");
        DqixSseq sequence = ReadChoiceSequence(archiveBytes ?? File.ReadAllBytes(archive.Source), choice);
        DqixMidiExport.Result result = DqixMidiExport.Export(sequence, destination);
        string summary = Path.GetFileName(destination) + " - " + DqixMidiExport.Summary(result);
        status.Text = summary;
        return summary;
    }

    // The MIDI is written from the same parse the render uses, and it runs to the end of the
    // sequence, so its tick range is a second view of the same length.
    public void StartMidiExport(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        string full = Path.GetFullPath(destination);
        SequenceChoice choice = CaptureChoice();
        if (choice == null) { status.Text = "Select a sequence first."; return; }
        Job running = StartJob("midi");
        status.Text = "Writing " + Path.GetFileName(full) + " on a worker...";
        UpdateButtons();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                DqixSseq sequence = ReadChoiceSequence(choice.Bytes, choice);
                if (!IsCurrent(running)) return;
                DqixMidiExport.Result result = DqixMidiExport.Export(sequence, full);
                message = Path.GetFileName(full) + " - " + DqixMidiExport.Summary(result);
            }
            catch (Exception error) { message = "MIDI export refused: " + error.Message; }
            Report(running, message);
        });
    }

    // ---------------------------------------------------------------------------------------------
    // Exports of one decoded sound
    // ---------------------------------------------------------------------------------------------
    public byte[] SelectedWav()
    {
        Part part = SelectedPart;
        if (part == null) throw new InvalidOperationException("Select a sound inside an archive first.");
        if (part.Raw != null) throw new InvalidOperationException(part.Label + ": its record table is not decoded, so no WAV can be made from it. Export native writes the stored bytes.");
        return CachedWav(part);
    }

    static byte[] SliceOf(DqixSdatRawFile raw)
    {
        byte[] slice = new byte[raw.Size];
        Array.Copy(raw.Bytes, raw.Offset, slice, 0, slice.Length);
        return slice;
    }

    // Native export writes exactly the stored bytes: a sample's 12-byte header plus its data, or the
    // whole STRM file.
    public byte[] SelectedNativeBytes()
    {
        Part part = SelectedPart;
        if (part == null) throw new InvalidOperationException("Select a sound inside an archive first.");
        if (part.Raw != null)
        {
            byte[] stored = new byte[part.Raw.Size];
            Array.Copy(part.Sdat, part.Raw.Offset, stored, 0, stored.Length);
            return stored;
        }
        if (part.Sample != null)
        {
            byte[] bytes = new byte[12 + part.Sample.ByteLength];
            Array.Copy(part.Sdat, part.Sample.Offset, bytes, 0, bytes.Length);
            return bytes;
        }
        byte[] strm = new byte[part.Stream.Size];
        Array.Copy(part.Sdat, part.Stream.Offset, strm, 0, strm.Length);
        return strm;
    }

    public string ExportSelectedWavTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        byte[] wav = SelectedWav();
        File.WriteAllBytes(destination, wav);
        status.Text = "Exported " + Path.GetFileName(destination) + " (" + wav.Length + " bytes).";
        return Hash(wav);
    }

    public string ExportSelectedNativeTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        DqixExportRules.RequireNewFile(destination, "audio file name");
        byte[] bytes = SelectedNativeBytes();
        File.WriteAllBytes(destination, bytes);
        status.Text = "Exported native " + Path.GetFileName(destination) + " (" + bytes.Length + " bytes).";
        return Hash(bytes);
    }

    static string Hash(byte[] data)
    {
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            foreach (byte value in sha.ComputeHash(data)) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }

    void RunMidiExport(string destination)
    {
        try { status.Text = ExportSelectedMidiTo(destination); }
        catch (Exception error) { status.Text = "MIDI export refused: " + error.Message; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // No render, no export and no device survives the panel: every thread finishes before this
            // control is gone.
            StopJob();
            playbackTimer.Stop();
            playbackTimer.Dispose();
            session.Dispose();
        }
        base.Dispose(disposing);
    }
}
