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
    private readonly Label bankLine = new Label();
    private readonly Button play = new Button();
    private readonly Button stop = new Button();
    private readonly DqixAudioPreviewSession session = new DqixAudioPreviewSession();
    private readonly Button playSequence = new Button();
    private readonly Button exportSequenceWav = new Button();
    private readonly List<Entry> entries = new List<Entry>();
    // Native SDAT contents: one row per stream or sample inside the selected archive, so the archive
    // is browsed without extracting it first.
    private sealed class Part
    {
        public string Label;
        public DqixSdatSample Sample;
        public DqixSdatStream Stream;
        public byte[] Sdat;
        public string Path;
    }
    private readonly ListBox parts = new ListBox();
    private readonly Button exportWav = new Button();
    private readonly Button exportNative = new Button();
    // Sequence selection drives the MIDI export: a sequence is a song, not a sample, so this control
    // stays disabled until the user picks one by index.
    private readonly ComboBox sequenceBox = new ComboBox();
    private readonly Button exportMidi = new Button();
    private readonly List<Part> partRows = new List<Part>();
    private DqixSdatArchive archive;
    // Decoding a stream takes a moment, so repeats reuse the last few decoded WAVs. The cache is
    // bounded by bytes, not entries: one 8-second stream is half a megabyte of samples.
    private static readonly List<KeyValuePair<string, byte[]>> wavCache = new List<KeyValuePair<string, byte[]>>();
    private const int WavCacheBytes = 64 * 1024 * 1024;

    public DqixAudioBrowser()
    {
        Name = "AudioBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Audio", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White }, 0, 0);
        rows.Dock = DockStyle.Fill; rows.Name = "AudioRows"; rows.SelectedIndexChanged += delegate { UpdateSelection(); }; layout.Controls.Add(rows, 0, 1);
        parts.Dock = DockStyle.Fill; parts.Name = "AudioParts"; parts.IntegralHeight = false;
        parts.SelectedIndexChanged += delegate { UpdatePartSelection(); };
        layout.Controls.Add(parts, 0, 2);
        layout.RowCount = 6;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        play.Text = "Play WAV"; play.AutoSize = true; play.Name = "PlayAudioWav"; play.Click += delegate { PlaySelected(); };
        stop.Text = "Stop"; stop.AutoSize = true; stop.Name = "StopAudio"; stop.Click += delegate { StopPlayback(); };
        exportWav.Text = "Export WAV"; exportWav.AutoSize = true; exportWav.Name = "ExportAudioWav"; exportWav.Enabled = false;
        exportWav.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export this sound as WAV"; dialog.Filter = "WAV (*.wav)|*.wav"; dialog.FileName = "sound.wav"; if (dialog.ShowDialog(this) == DialogResult.OK) ExportSelectedWavTo(dialog.FileName); } };
        exportNative.Text = "Export native"; exportNative.AutoSize = true; exportNative.Name = "ExportAudioNative"; exportNative.Enabled = false;
        exportNative.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export the stored bytes"; dialog.Filter = "All files (*.*)|*.*"; dialog.FileName = "sound.bin"; if (dialog.ShowDialog(this) == DialogResult.OK) ExportSelectedNativeTo(dialog.FileName); } };
        sequenceBox.Name = "AudioSequences"; sequenceBox.DropDownStyle = ComboBoxStyle.DropDownList; sequenceBox.Width = 110;
        sequenceBox.SelectedIndexChanged += delegate { UpdateSequenceSelection(); };
        exportMidi.Text = "Export MIDI..."; exportMidi.AutoSize = true; exportMidi.Name = "ExportAudioMidi"; exportMidi.Enabled = false;
        exportMidi.AccessibleDescription = "Select an SDAT archive, then a sequence, to export MIDI.";
        exportMidi.Click += delegate { using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Title = "Export this sequence as MIDI"; dialog.Filter = "MIDI (*.mid)|*.mid"; dialog.FileName = "sequence.mid"; if (dialog.ShowDialog(this) == DialogResult.OK) RunMidiExport(dialog.FileName); } };
        playSequence.Text = "Play sequence"; playSequence.AutoSize = true; playSequence.Name = "PlayAudioSequence"; playSequence.Enabled = false;
        playSequence.Click += delegate { PlaySelectedSequence(); };
        exportSequenceWav.Text = "Export sequence WAV..."; exportSequenceWav.AutoSize = true; exportSequenceWav.Name = "ExportAudioSequenceWav"; exportSequenceWav.Enabled = false;
        exportSequenceWav.Click += delegate
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export this sequence as WAV"; dialog.Filter = "WAV (*.wav)|*.wav";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportSelectedSequenceWavTo(dialog.FileName); }
                catch (Exception error) { status.Text = "Sequence export refused: " + error.Message; }
            }
        };
        actions.Controls.Add(play); actions.Controls.Add(stop); actions.Controls.Add(exportWav); actions.Controls.Add(exportNative); actions.Controls.Add(exportMidi);
        actions.Controls.Add(playSequence); actions.Controls.Add(exportSequenceWav); layout.Controls.Add(actions, 0, 4);
        FlowLayoutPanel midiRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        midiRow.Controls.Add(new Label { Text = "Sequence", AutoSize = true, ForeColor = Color.White });
        midiRow.Controls.Add(sequenceBox);
        layout.Controls.Add(midiRow, 0, 3);
        status.Text = "No audio inventory attached."; status.AutoSize = true; status.Name = "AudioStatus"; status.ForeColor = Color.White; layout.Controls.Add(status, 0, 5);
        bankLine.AutoSize = true; bankLine.Name = "AudioBanks"; bankLine.ForeColor = Color.FromArgb(180, 180, 180);
        layout.Controls.Add(bankLine, 0, 6); layout.RowCount = 7; layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
    }

    public int EntryCount { get { return entries.Count; } }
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
    // Selection is exposed for the headless surface: the panel's list boxes are private.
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
        entries.Clear(); rows.Items.Clear();
        if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            status.Text = "Audio unavailable: no prepared sound directory."; return;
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
    }

    public int StreamCount { get { return archive == null ? 0 : archive.Streams.Count; } }
    public int SampleCount { get { return archive == null ? 0 : archive.Samples.Count; } }
    public int BankCount { get { return archive == null ? 0 : archive.Banks; } }
    public bool IsPlaying { get { return session.IsPlaying; } }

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

    byte[] archiveBytes;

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
        exportWav.Enabled = false; exportNative.Enabled = false;
        sequenceBox.Items.Clear(); exportMidi.Enabled = false; playSequence.Enabled = exportSequenceWav.Enabled = false;
        exportMidi.AccessibleDescription = "Select an SDAT archive, then a sequence, to export MIDI.";
        if (entry == null) return;
        if (!String.Equals(entry.Inventory.Signature, "SDAT", StringComparison.Ordinal)) return;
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
            for (int index = 0; index < archive.Sequences && index < 4096; index++) sequenceBox.Items.Add("Sequence " + index);
            exportMidi.AccessibleDescription = archive.Sequences == 0 ? "This archive declares no sequences." : "Select a sequence to export MIDI.";
            status.Text = archive.Describe() + (partRows.Count >= MaxRows ? " Showing the first " + MaxRows + " rows." : "")
                + (partRows.Count > 0 ? " Select a row below, then press Play WAV." : " This archive holds no playable stream or sample.")
                ;
            // The bank line stays visible under the status while a stream is playing.
            if (bankLine != null) bankLine.Text = BankSummary().Length > 0 ? "Banks: " + BankSummary() : "";
        }
        catch (Exception error)
        {
            status.Text = Path.GetFileName(entry.Path) + " - SDAT refused: " + error.Message;
        }
    }
    private void AddPart(Part part)
    {
        partRows.Add(part);
        parts.Items.Add(part.Label);
    }
    private void UpdatePartSelection()
    {
        // A new row is a new decision: queued renders for the old row must not start audio.
        session.Invalidate();
        Part part = SelectedPart;
        bool ready = part != null;
        exportWav.Enabled = ready; exportNative.Enabled = ready;
        play.Enabled = ready || (rows.SelectedItem is Entry && ((Entry)rows.SelectedItem).Inventory.PreviewStatus == DqixAudioPreviewStatus.Playable);
        if (ready) status.Text = part.Label;
    }
    private void UpdateSelection()
    {
        session.Invalidate();
        Entry entry = rows.SelectedItem as Entry;
        LoadParts(entry);
        if (entry == null) { play.Enabled = false; return; }
        bool wav = entry.Inventory.PreviewStatus == DqixAudioPreviewStatus.Playable;
        // An archive row is not playable by itself, but its first stream or sample is: select it so
        // that Play WAV and Export WAV work on the first click instead of looking disabled.
        if (!wav && partRows.Count > 0)
        {
            try { parts.SelectedIndex = 0; parts.ClearSelected(); parts.SelectedIndex = 0; UpdatePartSelection(); }
            catch (InvalidOperationException) { }
            return;
        }
        play.Enabled = wav;
        status.Text = wav ? "PCM WAV ready: " + Path.GetFileName(entry.Path) : Path.GetFileName(entry.Path) + ": " + entry.Inventory.Detail;
    }

    // Native audio is decoded to PCM WAV and then played through the approved playback slice, so the
    // player never sees a compressed format it does not support.
    private void PlaySelected()
    {
        Part part = SelectedPart;
        if (part != null)
        {
            status.Text = "Decoding " + (part.Stream != null ? "stream" : "sample") + "...";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string message;
                try
                {
                    DqixAudioPreviewResult decoded = session.PlayWav(CachedWav(part));
                    message = decoded.Success ? "Playing decoded " + (part.Stream != null ? "stream" : "sample") + ": " + part.Label : "Decoded playback failed: " + decoded.Detail;
                }
                catch (Exception error) { message = "Decode refused: " + error.Message; }
                try { BeginInvoke((Action)delegate { status.Text = message; }); } catch (InvalidOperationException) { }
            });
            return;
        }
        if (part == null && partRows.Count > 0) { part = partRows[0]; }
        if (part != null)
        {
            Part first = part;
            status.Text = "Decoding " + (first.Stream != null ? "stream" : "sample") + "...";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string message;
                try
                {
                    DqixAudioPreviewResult decoded = session.PlayWav(CachedWav(first));
                    message = decoded.Success ? "Playing decoded " + (first.Stream != null ? "stream" : "sample") + ": " + first.Label : "Decoded playback failed: " + decoded.Detail;
                }
                catch (Exception error) { message = "Decode refused: " + error.Message; }
                try { BeginInvoke((Action)delegate { status.Text = message; }); } catch (InvalidOperationException) { }
            });
            return;
        }
        Entry entry = rows.SelectedItem as Entry;
        if (entry == null || entry.Inventory.PreviewStatus != DqixAudioPreviewStatus.Playable) { status.Text = "Native audio playback unavailable; select a sound in the archive or a validated PCM WAV."; return; }
        DqixAudioPreviewResult result = session.PlayWav(File.ReadAllBytes(entry.Path));
        status.Text = result.Success ? "Playing PCM WAV: " + Path.GetFileName(entry.Path) : "WAV playback failed: " + result.Detail;
    }

    public byte[] SelectedWav()
    {
        Part part = SelectedPart;
        if (part == null) throw new InvalidOperationException("Select a sound inside an archive first.");
        return CachedWav(part);
    }
    // Native export writes exactly the stored bytes: a sample's 12-byte header plus its data, or the
    // whole STRM file. The destination is refused when it already exists.
    public byte[] SelectedNativeBytes()
    {
        Part part = SelectedPart;
        if (part == null) throw new InvalidOperationException("Select a sound inside an archive first.");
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
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
        byte[] wav = SelectedWav();
        File.WriteAllBytes(destination, wav);
        status.Text = "Exported " + Path.GetFileName(destination) + " (" + wav.Length + " bytes).";
        return Hash(wav);
    }
    public bool MidiExportEnabled { get { return exportMidi.Enabled; } }
    // Sequenced playback (R5): the selected sequence is rendered offline with the bank of the same
    // index (or bank 0 when the archive has fewer banks) and played through the same PCM path as a
    // sample. The preview is one pass through each track; the SSEQ reader steps over loops.
    public bool SequencePlaybackEnabled { get { return playSequence.Enabled; } }
    // The bank comes from the sequence's own SDAT record, not from its place in the list. Measured on
    // this ROM's bgm.sdat: all 64 used sequences name a used bank, 60 of them their own index, and 59,
    // 60, 62 and 64 share a neighbour's bank. Index matching named an unused bank for 59 and 64.
    public int SelectedSequenceBank
    {
        get
        {
            if (archive == null || sequenceBox.SelectedIndex < 0) return -1;
            return DqixSdatIndex.SequenceBank(File.ReadAllBytes(archive.Source), sequenceBox.SelectedIndex);
        }
    }
    public DqixSequenceRenderResult RenderSelectedSequence()
    {
        return RenderSequence(true);
    }
    // Full length, no preview cap: the export path and the playback path are separate calls.
    public DqixSequenceRenderResult RenderSelectedSequenceFull()
    {
        return RenderSequence(false);
    }
    DqixSequenceRenderResult RenderSequence(bool preview)
    {
        if (archive == null || sequenceBox.SelectedIndex < 0) throw new InvalidOperationException("Select a sequence first.");
        int index = sequenceBox.SelectedIndex;
        byte[] bytes = File.ReadAllBytes(archive.Source);
        DqixSdatArchive parsed = DqixSdat.Read(bytes, archive.Source);
        DqixSseq sequence = DqixSseq.ReadSdatSequence(bytes, index, archive.Source);
        int bank = DqixSdatIndex.SequenceBank(bytes, index);
        if (bank < 0) throw new InvalidOperationException("Sequence " + index + " names no used instrument bank in its SDAT record.");
        return preview
            ? DqixSequenceAudio.RenderWav(bytes, parsed, sequence, bank, DqixSequenceAudio.MaxMilliseconds)
            : DqixSequenceAudio.RenderFullWav(bytes, parsed, sequence, bank);
    }
    // The current generation. A caller that renders on a worker captures it first and the session
    // refuses a stale result, so a slow render can never start audio after a selection change or Stop.
    public long PlaybackGeneration { get { return session.Generation; } }
    public void StopPlayback()
    {
        session.Stop(); status.Text = "Audio stopped.";
    }
    public void PlaySelectedSequence()
    {
        Entry entry = rows.SelectedItem as Entry;
        int index = sequenceBox.SelectedIndex;
        if (entry == null || index < 0) { status.Text = "Select an SDAT archive and a sequence first."; return; }
        long token = session.Generation;
        status.Text = "Rendering sequence " + index + " (bounded preview)...";
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string message;
            try
            {
                DqixSequenceRenderResult render = RenderSelectedSequence();
                DqixAudioPreviewResult played = session.PlayWavIfCurrent(render.Wav, token);
                message = played.Success ? render.Detail
                    : played.ReasonCode == "superseded" ? "Sequence preview dropped: the selection changed or Stop was pressed."
                    : render.Detail + " Playback refused: " + played.Detail;
            }
            catch (Exception error) { message = "Sequence preview refused: " + error.Message; }
            try { BeginInvoke((Action)delegate { status.Text = message; }); } catch (InvalidOperationException) { }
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
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
        DqixSequenceRenderResult render = RenderSelectedSequenceFull();
        File.WriteAllBytes(destination, render.Wav);
        status.Text = "Exported " + Path.GetFileName(destination) + ": " + render.Detail;
        return render.Detail;
    }
    public int SequenceCount { get { return sequenceBox.Items.Count; } }
    public void SelectSequence(int index)
    {
        if (index < 0 || index >= sequenceBox.Items.Count) throw new ArgumentOutOfRangeException("index", "No sequence row " + index + " of " + sequenceBox.Items.Count + ".");
        sequenceBox.SelectedIndex = index;
    }
    private void UpdateSequenceSelection()
    {
        session.Invalidate();
        bool ready = archive != null && sequenceBox.SelectedIndex >= 0;
        exportMidi.Enabled = ready;
        playSequence.Enabled = exportSequenceWav.Enabled = ready;
        playSequence.AccessibleDescription = exportSequenceWav.AccessibleDescription = ready
            ? "Render sequence " + sequenceBox.SelectedIndex + " of " + Path.GetFileName(archive.Source) + " with the matching instrument bank."
            : (archive == null ? "Select an SDAT archive, then a sequence, to play it." : "Select a sequence to play it.");
        exportMidi.AccessibleDescription = ready
            ? "Export sequence " + sequenceBox.SelectedIndex + " of " + Path.GetFileName(archive.Source) + " as a MIDI file."
            : (archive == null ? "Select an SDAT archive, then a sequence, to export MIDI." : "Select a sequence to export MIDI.");
        if (ready) status.Text = "Sequence " + sequenceBox.SelectedIndex + " of " + Path.GetFileName(archive.Source) + " ready to export as MIDI.";
    }
    private void RunMidiExport(string destination)
    {
        try { status.Text = ExportSelectedMidiTo(destination); }
        catch (Exception error) { status.Text = "MIDI export refused: " + error.Message; }
    }
    // The destination must be new: the writer refuses an existing file and the panel reports why.
    public string ExportSelectedMidiTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (exportMidi.Enabled == false || sequenceBox.SelectedIndex < 0 || archive == null) throw new InvalidOperationException("Select a sequence first.");
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
        int index = sequenceBox.SelectedIndex;
        string source = Path.GetFileName(archive.Source);
        DqixSseq sequence = DqixSseq.ReadSdatSequence(File.ReadAllBytes(archive.Source), index, source);
        DqixMidiExport.Result result = DqixMidiExport.Export(sequence, destination);
        string summary = Path.GetFileName(destination) + " - " + DqixMidiExport.Summary(result);
        status.Text = summary;
        return summary;
    }
    public string ExportSelectedNativeTo(string destination)
    {
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination path is required.", "destination");
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) session.Dispose();
        base.Dispose(disposing);
    }
}
