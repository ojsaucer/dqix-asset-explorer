using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Dqix.Working;

// Headless probe for the three viewer fixes. It is compiled into a temporary harness that
// references the built desktop assembly, so it runs the real DqixTextureViewer code with no
// ROM and no visible window (the form is parked off screen).
public static class DqixViewerFixProbe
{
    static int passed, failed;

    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { passed++; Console.WriteLine("PASS|" + name + "|" + detail); }
        else { failed++; Console.WriteLine("FAIL|" + name + "|" + detail); }
    }

    static void Pump(int milliseconds)
    {
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            Thread.Sleep(10);
        } while (watch.ElapsedMilliseconds < milliseconds);
    }

    static bool PumpUntil(Func<bool> ready, int timeoutMilliseconds)
    {
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (ready()) return true;
            Thread.Sleep(10);
        } while (watch.ElapsedMilliseconds < timeoutMilliseconds);
        Application.DoEvents();
        return ready();
    }

    public static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "";
        string root = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "dqix-viewer-probe");
        try
        {
            Directory.CreateDirectory(root);
            if (mode == "layout") RunLayout(root);
            else if (mode == "cell") RunCell(root);
            else if (mode == "back") RunBack(root);
            else if (mode == "pairing") RunPairing(root);
            else Check("probe mode is known", false, mode);
        }
        catch (Exception error)
        {
            Check("probe ran without an exception", false, error.GetType().Name + ": " + error.Message);
        }
        Console.WriteLine("COUNT|" + passed + "|" + failed);
        return failed == 0 ? 0 : 1;
    }

    // ---- shared fixture builders -------------------------------------------------------------

    sealed class ByteList
    {
        readonly List<byte> bytes = new List<byte>();
        public int Count { get { return bytes.Count; } }
        public void U8(int value) { bytes.Add((byte)value); }
        public void U16(int value) { bytes.Add((byte)(value & 0xFF)); bytes.Add((byte)((value >> 8) & 0xFF)); }
        public void U32(long value)
        {
            bytes.Add((byte)(value & 0xFF)); bytes.Add((byte)((value >> 8) & 0xFF));
            bytes.Add((byte)((value >> 16) & 0xFF)); bytes.Add((byte)((value >> 24) & 0xFF));
        }
        public void I32(int value) { U32((uint)value); }
        public void Ascii(string text) { bytes.AddRange(Encoding.ASCII.GetBytes(text)); }
        public void Add(byte[] data) { bytes.AddRange(data); }
        public byte[] ToArray() { return bytes.ToArray(); }
    }

    static byte[] NitroHeader(string literalMagic, int fileSize, int blockCount)
    {
        ByteList b = new ByteList();
        b.Ascii(literalMagic);
        b.U16(0xFEFF); b.U16(0x0100);
        b.U32(fileSize); b.U16(16); b.U16(blockCount);
        return b.ToArray();
    }

    static byte[] BuildNsbca()
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        int section = 0x14;
        writer.Write(Encoding.ASCII.GetBytes("BCA0")); writer.Write((ushort)0xFEFF);
        writer.Write((ushort)0); writer.Write((uint)0); writer.Write((uint)0); writer.Write((uint)section);
        writer.Write(Encoding.ASCII.GetBytes("JNT0")); writer.Write((uint)0);
        byte[] name = new byte[16]; Array.Copy(Encoding.ASCII.GetBytes("idle"), name, 4);
        int dictionary = 0x10 + 4 + 16;
        writer.Write((byte)0); writer.Write((byte)1);
        writer.Write((ushort)dictionary); writer.Write((ushort)0);
        writer.Write((ushort)0x0C); writer.Write((uint)0);
        writer.Write((ushort)4); writer.Write((ushort)8);
        writer.Write((uint)(8 + dictionary));
        writer.Write(name);
        int trackOffset = 0x14 + 2;
        int pivots = 1;
        int pivotOffset = trackOffset + 44;
        int basisOffset = pivotOffset + 6 * pivots;
        writer.Write(Encoding.ASCII.GetBytes("J")); writer.Write((byte)0); writer.Write(Encoding.ASCII.GetBytes("AC"));
        writer.Write((ushort)8); writer.Write((ushort)1); writer.Write((int)0);
        writer.Write((uint)pivotOffset); writer.Write((uint)basisOffset); writer.Write((ushort)trackOffset);
        writer.Write((ushort)0x3938); writer.Write((byte)0); writer.Write((byte)3);
        for (int i = 0; i < 3; i++) writer.Write((int)6144);
        writer.Write((ushort)(0x8000)); writer.Write((ushort)0);
        for (int i = 0; i < 3; i++) { writer.Write((int)8192); writer.Write((int)0); }
        writer.Write((ushort)0); writer.Write((short)4096); writer.Write((short)0);
        writer.Flush();
        byte[] bytes = stream.ToArray();
        writer.Dispose(); stream.Dispose();
        Array.Copy(BitConverter.GetBytes((uint)bytes.Length), 0, bytes, 8, 4);
        Array.Copy(BitConverter.GetBytes((uint)(bytes.Length - section)), 0, bytes, section + 4, 4);
        return bytes;
    }

    static byte[] BuildNcer()
    {
        ByteList cebk = new ByteList();
        cebk.U16(2); cebk.U16(0); cebk.U32(24); cebk.U32(0); cebk.U32(0); cebk.U32(0); cebk.U32(0);
        for (int i = 0; i < 2; i++) { cebk.U16(1); cebk.U8(0); cebk.U8(0); cebk.U32(i * 6); }
        for (int i = 0; i < 12; i++) cebk.U8(0);
        ByteList blocks = new ByteList();
        blocks.Ascii("KBEC"); blocks.U32(8 + cebk.Count); blocks.Add(cebk.ToArray());
        blocks.Ascii("LBAL"); blocks.U32(8 + 4 + 11); blocks.U32(0); blocks.Ascii("CellAnime0"); blocks.U8(0);
        blocks.Ascii("TXEU"); blocks.U32(12); blocks.U32(0);
        ByteList all = new ByteList();
        all.Add(NitroHeader("RECN", 16 + blocks.Count, 3));
        all.Add(blocks.ToArray());
        return all.ToArray();
    }

    static byte[] BuildNcgr()
    {
        ByteList rahc = new ByteList();
        rahc.U16(1); rahc.U16(1); rahc.U32(3); rahc.U32(0x10); rahc.U32(0); rahc.U32(32); rahc.U32(24);
        byte[] pixels = new byte[32];
        pixels[0] = 1;
        rahc.Add(pixels);
        ByteList blocks = new ByteList();
        blocks.Ascii("RAHC"); blocks.U32(8 + rahc.Count); blocks.Add(rahc.ToArray());
        ByteList all = new ByteList();
        all.Add(NitroHeader("RGCN", 16 + blocks.Count, 1));
        all.Add(blocks.ToArray());
        return all.ToArray();
    }

    static byte[] BuildNclr()
    {
        ByteList ttlp = new ByteList();
        ttlp.U32(3); ttlp.U32(0); ttlp.U32(32); ttlp.U32(16);
        ttlp.U16(0); ttlp.U16(0x001F);
        for (int i = 2; i < 16; i++) ttlp.U16(0);
        ByteList blocks = new ByteList();
        blocks.Ascii("TTLP"); blocks.U32(8 + ttlp.Count); blocks.Add(ttlp.ToArray());
        ByteList all = new ByteList();
        all.Add(NitroHeader("RLCN", 16 + blocks.Count, 1));
        all.Add(blocks.ToArray());
        return all.ToArray();
    }

    static byte[] BuildNanr(int[] cellIndices, int duration, int loopMode)
    {
        int frameCount = cellIndices.Length;
        int arrayC = 40 + 8 * frameCount;
        ByteList abnk = new ByteList();
        abnk.U16(1); abnk.U16(frameCount); abnk.U32(24); abnk.U32(40); abnk.U32(arrayC);
        // Array A begins at body+24, so eight reserved bytes separate the 16-byte header from it.
        for (int i = 0; i < 8; i++) abnk.U8(0);
        abnk.U32(frameCount); abnk.U16(0); abnk.U16(1); abnk.U32(loopMode); abnk.U32(0);
        for (int i = 0; i < frameCount; i++)
        {
            abnk.U32(i * 2); abnk.U16(duration); abnk.U16(0xBEEF);
        }
        for (int i = 0; i < frameCount; i++) abnk.U16(cellIndices[i]);
        ByteList blocks = new ByteList();
        blocks.Ascii("KNBA"); blocks.U32(8 + abnk.Count); blocks.Add(abnk.ToArray());
        blocks.Ascii("LBAL"); blocks.U32(8 + 4 + 11); blocks.U32(0); blocks.Ascii("CellAnime0"); blocks.U8(0);
        blocks.Ascii("TXEU"); blocks.U32(12); blocks.U32(0);
        ByteList all = new ByteList();
        all.Add(NitroHeader("RNAN", 16 + blocks.Count, 3));
        all.Add(blocks.ToArray());
        return all.ToArray();
    }

    static void WriteFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, bytes);
    }

    static DqixTextureViewer CreateViewer(string workspace)
    {
        Directory.CreateDirectory(workspace);
        Directory.CreateDirectory(Path.Combine(workspace, "manifest"));
        DqixModelOptions options = new DqixModelOptions { Workspace = workspace };
        DqixViewerLibrary library = new DqixViewerLibrary(new Dqix.Data.DqixRow[0], new Dqix.Data.DqixRow[0],
            Path.Combine(workspace, "manifest"), new string[0]);
        library.ModelOptions = options;
        DqixTextureViewer viewer = new DqixTextureViewer(library, Path.Combine(workspace, "selections"));
        viewer.SuppressErrorDialogs = true;
        viewer.StartPosition = FormStartPosition.Manual;
        viewer.Location = new Point(-20000, -20000);
        viewer.Show();
        Application.DoEvents();
        return viewer;
    }

    static void CloseViewer(DqixTextureViewer viewer)
    {
        if (viewer == null) return;
        try { if (!viewer.IsDisposed) viewer.Close(); } catch (Exception) { }
        try { if (!viewer.IsDisposed) viewer.Dispose(); } catch (Exception) { }
        Application.DoEvents();
    }

    static object PrivateField(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(target);
    }

    static long PictureChecksum(Bitmap image)
    {
        if (image == null) return 0;
        long sum = 0;
        for (int y = 0; y < image.Height; y += 5)
            for (int x = 0; x < image.Width; x += 5)
                sum = unchecked(sum * 31 + image.GetPixel(x, y).ToArgb());
        return sum;
    }

    // ---- 1. Animations viewer layout --------------------------------------------------------

    static void RunLayout(string root)
    {
        string workspace = Path.Combine(root, "layout-ws");
        WriteFile(Path.Combine(workspace, "UNPACKED", "data", "anim", "test.nsbca"), BuildNsbca());
        DqixTextureViewer viewer = null;
        try
        {
            viewer = CreateViewer(workspace);
            viewer.NavigateTo("Animations");
            AnimationsPage page = viewer.AnimationsBrowser;
            Check("Animations browser is constructed", page != null, page == null ? "null" : page.Name);
            if (page == null) return;
            ListBox list = page.Controls.Find("AnimationList", true)[0] as ListBox;
            PictureBox preview = page.Controls.Find("AnimationFramePreview", true)[0] as PictureBox;
            Label previewStatus = page.Controls.Find("AnimationPreviewStatus", true)[0] as Label;
            NumericUpDown frameNumber = page.Controls.Find("AnimationFrameNumber", true)[0] as NumericUpDown;
            SplitContainer split = page.Controls.Find("AnimationsSplit", true)[0] as SplitContainer;
            TabPage tab = page.Parent as TabPage;

            bool scanned = PumpUntil(() => list != null && list.Items.Count > 0 && list.SelectedIndex == 0, 8000);
            Check("synthetic animation clip is scanned and selected", scanned, list == null ? "no list" : "items=" + list.Items.Count);
            bool drawn = PumpUntil(() => preview != null && preview.Image != null && previewStatus != null && previewStatus.Text.Contains("channel-graph"), 5000);
            Check("clip frame draws before resize", drawn, preview == null || previewStatus == null ? "no preview" :
                (preview.Image == null ? "no image: " + previewStatus.Text : previewStatus.Text));
            Check("Animations page docks to fill its tab", page.Dock == DockStyle.Fill && tab != null && tab.Name == "AnimationsTab",
                "Dock=" + page.Dock + " tab=" + (tab == null ? "null" : tab.Name));

            int[] widths = new int[] { 1920, 1366, 1350, 980 };
            int[] heights = new int[] { 1080, 768, 850, 650 };
            for (int i = 0; i < widths.Length; i++)
            {
                string label = widths[i] + "x" + heights[i];
                viewer.WindowState = FormWindowState.Normal;
                viewer.Size = new Size(widths[i], heights[i]);
                Pump(250);
                viewer.PerformLayout(); page.PerformLayout(); if (split != null) split.PerformLayout();
                Application.DoEvents();

                bool fills = page.Left == 0 && page.Top == 0 && page.Width == tab.ClientSize.Width && page.Height == tab.ClientSize.Height;
                Check("page fills the Animations tab at " + label, fills,
                    "page=" + page.Bounds + " tabClient=" + tab.ClientSize);
                bool splitFills = split != null && split.Dock == DockStyle.Fill && split.Left == 0 &&
                    split.Width == page.ClientSize.Width && split.Height >= page.ClientSize.Height - 90 &&
                    split.Top >= 30 && split.Bottom <= page.ClientSize.Height - 40;
                Check("split fills the page at " + label, splitFills,
                    split == null ? "no split" : "split=" + split.Bounds + " pageClient=" + page.ClientSize);
                bool panesUsable = split != null && split.Panel1MinSize == 180 && split.Panel2MinSize == 240 &&
                    split.SplitterDistance != 50 && split.Panel1.Width >= 180 && split.Panel2.Width >= 240 &&
                    split.Panel1.Width + split.SplitterWidth + split.Panel2.Width <= split.Width + 1;
                Check("splitter and panes stay usable at " + label, panesUsable,
                    split == null ? "no split" : "distance=" + split.SplitterDistance + " p1=" + split.Panel1.Width +
                    " p2=" + split.Panel2.Width + " split=" + split.Width);
                bool previewFills = preview != null && preview.Width >= split.Panel2.Width - 40 && preview.Height >= 140 &&
                    preview.Parent != null && preview.Right <= preview.Parent.ClientSize.Width + 1 &&
                    preview.Bottom <= preview.Parent.ClientSize.Height + 1 &&
                    preview.SizeMode == PictureBoxSizeMode.Zoom;
                Check("preview fills its pane at " + label, previewFills,
                    preview == null ? "no preview" : "preview=" + preview.Bounds + " parent=" + (preview.Parent == null ? "null" : preview.Parent.ClientSize.ToString()));
                bool imageOk = preview != null && preview.Image != null && preview.Image.Width == 240 && preview.Image.Height == 180 &&
                    previewStatus != null && previewStatus.Text.Contains("of 8");
                Check("frame preview redraws after resize at " + label, imageOk,
                    previewStatus == null ? "no status" : previewStatus.Text);
            }

            // A frame change after the resizes must still redraw through the same preview control.
            long before = preview != null && preview.Image != null ? PictureChecksum((Bitmap)preview.Image) : 0;
            if (frameNumber != null) frameNumber.Value = 6;
            bool frameChanged = PumpUntil(() => previewStatus != null && previewStatus.Text.Contains("frame 6") && preview.Image != null, 4000);
            long after = preview != null && preview.Image != null ? PictureChecksum((Bitmap)preview.Image) : 0;
            Check("frame change after resize redraws the preview", frameChanged && before != after && preview.Image.Width == 240,
                previewStatus == null ? "no status" : previewStatus.Text + " checksum " + before + " -> " + after);

            // Playback transport: play/pause, stepping, timeline scrubbing and looping.
            Button play = page.Controls.Find("PlayAnimation", true)[0] as Button;
            Button stepBack = page.Controls.Find("StepAnimationBack", true)[0] as Button;
            Button stepForward = page.Controls.Find("StepAnimationForward", true)[0] as Button;
            CheckBox loopBox = page.Controls.Find("LoopAnimation", true)[0] as CheckBox;
            TrackBar timeline = page.Controls.Find("AnimationTimeline", true)[0] as TrackBar;
            bool transportPresent = play != null && stepBack != null && stepForward != null && loopBox != null && timeline != null;
            Check("animation transport controls are present", transportPresent,
                transportPresent ? "play/step/loop/timeline" : "a control is missing");
            if (transportPresent)
            {
                Check("animation transport starts enabled for a multi-frame clip", play.Enabled && stepBack.Enabled && stepForward.Enabled &&
                    timeline.Enabled && timeline.Maximum == 7 && loopBox.Checked,
                    "play=" + play.Enabled + " timeline=" + timeline.Maximum + " loop=" + loopBox.Checked);
                frameNumber.Value = 0; Pump(80);
                play.PerformClick();
                bool advanced = PumpUntil(() => frameNumber.Value > 0 && play.Text == "Pause", 3000);
                play.PerformClick(); Pump(80);
                int pausedAt = (int)frameNumber.Value;
                Pump(200);
                bool paused = play.Text == "Play" && frameNumber.Value == pausedAt;
                Check("play advances frames and pause holds the frame", advanced && paused,
                    "advanced=" + advanced + " text=" + play.Text + " frame=" + frameNumber.Value + " pausedAt=" + pausedAt);
                stepForward.PerformClick(); Pump(80);
                int stepped = (int)frameNumber.Value;
                stepBack.PerformClick(); Pump(80);
                Check("step forward and back move one frame", stepped == Math.Min(7, pausedAt + 1) && frameNumber.Value == pausedAt,
                    "pausedAt=" + pausedAt + " stepped=" + stepped + " back=" + frameNumber.Value);
                timeline.Value = 4; Pump(120);
                Check("timeline scrubbing selects the frame", frameNumber.Value == 4 && previewStatus.Text.Contains("frame 4"),
                    "frame=" + frameNumber.Value + " status=" + previewStatus.Text);
                loopBox.Checked = true;
                timeline.Value = 6; Pump(120);
                play.PerformClick();
                bool wrapped = PumpUntil(() => frameNumber.Value == 0 && play.Text == "Pause", 3000);
                play.PerformClick(); Pump(80);
                Check("loop wraps from the last frame to the first", wrapped && frameNumber.Value < 7,
                    "frame=" + frameNumber.Value + " text=" + play.Text);
                loopBox.Checked = false;
                timeline.Value = 6; Pump(120);
                play.PerformClick();
                bool stopped = PumpUntil(() => frameNumber.Value == 7 && play.Text == "Play", 3000);
                Check("loop off stops playback at the last frame", stopped, "frame=" + frameNumber.Value + " text=" + play.Text);
                loopBox.Checked = true;
                frameNumber.Value = 6;
                PumpUntil(() => previewStatus.Text.Contains("frame 6"), 2000);
            }

            // 150% display scaling simulation at Jay's 1350x850 window, like the app's own layout run.
            viewer.Size = new Size(1350, 850);
            Pump(200);
            viewer.Scale(new SizeF(1.5f, 1.5f));
            Application.DoEvents();
            Pump(350);
            viewer.PerformLayout(); page.PerformLayout(); if (split != null) split.PerformLayout();
            bool scaledFill = page.Dock == DockStyle.Fill && page.Width == tab.ClientSize.Width && page.Height == tab.ClientSize.Height &&
                split != null && split.Panel1.Width >= 180 && split.Panel2.Width >= 240 && preview != null && preview.Width >= 140 && preview.Height >= 100 &&
                preview.Image != null && previewStatus != null && previewStatus.Text.Contains("frame 6");
            Check("Animations layout holds at 150% display scale simulation", scaledFill,
                "page=" + page.Bounds + " tab=" + tab.ClientSize + " preview=" + (preview == null ? "null" : preview.Bounds.ToString()));
            try
            {
                viewer.Scale(new SizeF(1f / 1.5f, 1f / 1.5f));
                Application.DoEvents();
                Pump(200);
                viewer.Size = new Size(1350, 850);
                Pump(150);
            }
            catch (Exception) { }
        }
        finally { CloseViewer(viewer); }
    }

    // ---- 1b. Animation model pairing --------------------------------------------------------

    static void RunPairing(string root)
    {
        string baseDir = Path.Combine(root, "pair");
        string clip = Path.Combine(baseDir, "renamed", "unit.nsbca");
        string reason;
        string found = DqixAnimationFramePreview.FindVerifiedModel(clip, out reason);
        Check("verified pairing finds a compatible model with a different file name",
            found != null && Path.GetFileName(found) == "unrelated-model.nsbmd" && reason.Contains("verified"),
            "found=" + (found ?? "null") + " reason=" + reason);
        DqixAnimationFramePreview preview = DqixAnimationFramePreview.Render(clip, 0, 240, 180);
        Check("verified pairing renders the posed model",
            preview.Mode == "posed-model" && preview.Pairing != null && preview.Pairing.StartsWith("verified") && preview.Image != null,
            "mode=" + preview.Mode + " pairing=" + preview.Pairing);
        if (preview.Image != null) preview.Image.Dispose();
        string description = DqixAnimationFramePreview.DescribePairing(clip);
        Check("pairing description names the verified model", description.Contains("verified unrelated-model.nsbmd"), description);

        string ambiguousClip = Path.Combine(baseDir, "ambiguous", "unit.nsbca");
        string ambiguous = DqixAnimationFramePreview.FindVerifiedModel(ambiguousClip, out reason);
        Check("two compatible models are refused as ambiguous", ambiguous == null && reason.Contains("ambiguous"),
            "found=" + (ambiguous ?? "null") + " reason=" + reason);
        DqixAnimationFramePreview ambiguousPreview = DqixAnimationFramePreview.Render(ambiguousClip, 0, 240, 180);
        Check("ambiguous pairing falls back to the channel graph, not model playback",
            ambiguousPreview.Mode == "channel-graph" && ambiguousPreview.Pairing != null && ambiguousPreview.Pairing.Contains("ambiguous"),
            "mode=" + ambiguousPreview.Mode + " pairing=" + ambiguousPreview.Pairing);
        if (ambiguousPreview.Image != null) ambiguousPreview.Image.Dispose();

        string noneClip = Path.Combine(baseDir, "none", "unit.nsbca");
        string none = DqixAnimationFramePreview.FindVerifiedModel(noneClip, out reason);
        Check("a clip with no sibling model is not paired", none == null && reason.Contains("no sibling"),
            "found=" + (none ?? "null") + " reason=" + reason);

        string badClip = Path.Combine(baseDir, "incompatible", "unit.nsbca");
        string bad = DqixAnimationFramePreview.FindVerifiedModel(badClip, out reason);
        Check("an unreadable sibling model is rejected, not paired", bad == null && reason.Contains("no verified compatible"),
            "found=" + (bad ?? "null") + " reason=" + reason);
    }

    // ---- 2. Cell animation playback ---------------------------------------------------------

    static void RunCell(string root)
    {
        string workspace = Path.Combine(root, "cell-ws");
        string folder = Path.Combine(workspace, "UNPACKED", "data", "data", "ani");
        Directory.CreateDirectory(folder);
        WriteFile(Path.Combine(folder, "testcell.NCER"), BuildNcer());
        WriteFile(Path.Combine(folder, "testcell.NCGR"), BuildNcgr());
        WriteFile(Path.Combine(folder, "testcell.NCLR"), BuildNclr());
        // 30 ticks per frame (about half a second at 60 Hz) keeps every frame observable even when
        // the event pump is slow, so the loop test does not depend on polling speed.
        WriteFile(Path.Combine(folder, "testcell.NANR"), BuildNanr(new int[] { 0, 1, 0 }, 30, 2));
        DqixTextureViewer viewer = null;
        DqixNitroCellView cellView = null;
        try
        {
            viewer = CreateViewer(workspace);
            viewer.NavigateTo("Sprites");
            Pump(200);
            ComboBox bank = viewer.Controls.Find("CellBank", true)[0] as ComboBox;
            Button play = viewer.Controls.Find("CellPlay", true)[0] as Button;
            Button slower = viewer.Controls.Find("CellSlower", true)[0] as Button;
            Button faster = viewer.Controls.Find("CellFaster", true)[0] as Button;
            Button normal = viewer.Controls.Find("CellNormal", true)[0] as Button;
            Label speedLabel = viewer.Controls.Find("CellSpeed", true)[0] as Label;
            Button previous = viewer.Controls.Find("CellFramePrevious", true)[0] as Button;
            Button next = viewer.Controls.Find("CellFrameNext", true)[0] as Button;
            NumericUpDown frameBox = viewer.Controls.Find("CellFrame", true)[0] as NumericUpDown;
            NumericUpDown rate = viewer.Controls.Find("PreviewUpdateRate", true)[0] as NumericUpDown;
            bool controlsPresent = bank != null && play != null && slower != null && faster != null && normal != null &&
                speedLabel != null && previous != null && next != null && frameBox != null && rate != null;
            Check("cell playback controls are present", controlsPresent, controlsPresent ? "play/step/speed" : "a control is missing");
            if (!controlsPresent) return;

            MethodInfo loadBanks = typeof(DqixTextureViewer).GetMethod("LoadCellBanks", BindingFlags.Instance | BindingFlags.NonPublic);
            loadBanks.Invoke(viewer, null);
            bool banks = PumpUntil(() => bank.Items.Count > 0, 8000);
            Check("synthetic cell bank is listed", banks, "banks=" + bank.Items.Count);
            if (!banks) return;
            bank.SelectedIndex = 0;
            bool bound = PumpUntil(() => viewer.CellFrameIndex == 0 && play.Enabled &&
                viewer.Controls.Find("NitroCellPicture", true).Length > 0, 8000);
            Control[] pictureControls = viewer.Controls.Find("NitroCellPicture", true);
            cellView = pictureControls.Length > 0 ? pictureControls[0] as DqixNitroCellView : null;
            Check("cell bank binds its sequence and frame 0", bound && cellView != null && cellView.FrameIndex == 0 &&
                cellView.Status.Contains("Frame 0 of 3"), cellView == null ? "no cell view" : cellView.Status);
            if (cellView == null) return;
            Check("cell controls start in the main viewer's Normal state", play.Text == "Play" && play.Enabled &&
                speedLabel.Text == "1x" && rate.Value == 60 && faster.Enabled && slower.Enabled && normal.Enabled,
                "play=" + play.Text + " speed=" + speedLabel.Text + " rate=" + rate.Value);

            next.PerformClick(); Pump(60);
            bool forward = cellView.FrameIndex == 1 && frameBox.Value == 1 && cellView.Status.Contains("Frame 1 of 3");
            Check("step forward draws the next cell frame", forward, cellView.Status + " box=" + frameBox.Value);
            previous.PerformClick(); Pump(60);
            bool backward = cellView.FrameIndex == 0 && frameBox.Value == 0 && !previous.Enabled && next.Enabled;
            Check("step back draws the previous cell frame", backward, cellView.Status + " box=" + frameBox.Value);

            faster.PerformClick(); Pump(30);
            bool fastOk = rate.Value == 120 && speedLabel.Text == "2x";
            Check("Faster cell control sets 120 ticks/s and 2x", fastOk, "rate=" + rate.Value + " label=" + speedLabel.Text);
            slower.PerformClick(); Pump(30);
            slower.PerformClick(); Pump(30);
            faster.PerformClick(); Pump(30);
            bool minOk = rate.Value == 60 && speedLabel.Text == "1x" && faster.Enabled && slower.Enabled;
            Check("Slower/Faster halves and doubles the shared rate coherently", minOk, "rate=" + rate.Value + " label=" + speedLabel.Text);
            slower.PerformClick(); Pump(30); slower.PerformClick(); Pump(30); slower.PerformClick(); Pump(30);
            bool clockOk = rate.Value == 15 && speedLabel.Text == "0.25x" && !slower.Enabled && faster.Enabled;
            Check("Slower reaches the 15 ticks/s floor and disables itself", clockOk, "rate=" + rate.Value + " label=" + speedLabel.Text + " slower=" + slower.Enabled);
            normal.PerformClick(); Pump(30);
            bool normalOk = rate.Value == 60 && speedLabel.Text == "1x" && faster.Enabled && slower.Enabled;
            Check("Normal cell control returns to 60 ticks/s and 1x", normalOk, "rate=" + rate.Value + " label=" + speedLabel.Text);

            List<int> playbackFrames = new List<int>();
            frameBox.ValueChanged += delegate { playbackFrames.Add((int)frameBox.Value); };
            play.PerformClick();
            Check("Play starts cell playback and changes the button to Pause", viewer.IsCellPlaybackPlaying && play.Text == "Pause",
                "playing=" + viewer.IsCellPlaybackPlaying + " text=" + play.Text);
            Stopwatch watch = Stopwatch.StartNew();
            bool sawOne = false, sawTwo = false, sawWrap = false;
            while (watch.ElapsedMilliseconds < 8000)
            {
                Application.DoEvents();
                sawOne = playbackFrames.Contains(1);
                sawTwo = playbackFrames.Contains(2);
                sawWrap = false;
                for (int n = 0; n + 1 < playbackFrames.Count; n++)
                    if (playbackFrames[n] == 2 && playbackFrames[n + 1] == 0) sawWrap = true;
                if (sawOne && sawTwo && sawWrap) break;
                Thread.Sleep(10);
            }
            string playbackTrace = String.Join(",", playbackFrames.ConvertAll(delegate(int v) { return v.ToString(); }).ToArray());
            Check("Playback advances through all frames and loops in repeat mode", sawOne && sawTwo && sawWrap,
                "seen 1=" + sawOne + " 2=" + sawTwo + " wrap=" + sawWrap + " frame=" + viewer.CellFrameIndex +
                " playing=" + viewer.IsCellPlaybackPlaying + " error=" + (viewer.LastError ?? "none") + " text=" + play.Text +
                " frames=" + playbackTrace);

            play.PerformClick(); Pump(40);
            int pausedFrame = viewer.CellFrameIndex;
            Pump(250);
            bool pausedOk = !viewer.IsCellPlaybackPlaying && play.Text == "Play" && viewer.CellFrameIndex == pausedFrame;
            Check("Pause stops cell playback on the current frame", pausedOk,
                "playing=" + viewer.IsCellPlaybackPlaying + " text=" + play.Text + " frame=" + pausedFrame + " -> " + viewer.CellFrameIndex);

            play.PerformClick(); Pump(60);
            bool resumed = viewer.IsCellPlaybackPlaying && play.Text == "Pause";
            viewer.NavigateTo("Textures"); Pump(80);
            int leftFrame = viewer.CellFrameIndex;
            Pump(220);
            bool leftStops = resumed && !viewer.IsCellPlaybackPlaying && play.Text == "Play" && viewer.CellFrameIndex == leftFrame && viewer.ActiveSection == "Textures";
            Check("Leaving the Sprites view stops cell playback", leftStops,
                "resumed=" + resumed + " playing=" + viewer.IsCellPlaybackPlaying + " section=" + viewer.ActiveSection);

            viewer.NavigateTo("Sprites"); Pump(120);
            play.PerformClick(); Pump(60);
            bool playingAgain = viewer.IsCellPlaybackPlaying;
            TabControl tabs = viewer.Controls.Find("InspectorTabs", true)[0] as TabControl;
            TabPage texturesTab = tabs == null || tabs.TabPages.Count < 1 ? null : tabs.TabPages[0];
            if (texturesTab != null) tabs.SelectedTab = texturesTab;
            Pump(80);
            int switchedFrame = viewer.CellFrameIndex;
            Pump(180);
            bool tabStops = playingAgain && texturesTab != null && tabs.SelectedTab == texturesTab &&
                !viewer.IsCellPlaybackPlaying && play.Text == "Play" && viewer.CellFrameIndex == switchedFrame;
            Check("Switching away from the Sprites tab stops cell playback", tabStops,
                "playingAgain=" + playingAgain + " playing=" + viewer.IsCellPlaybackPlaying + " text=" + play.Text);

            TabPage spritesTab = tabs == null || tabs.TabPages.Count < 2 ? null : tabs.TabPages[1];
            if (spritesTab != null) tabs.SelectedTab = spritesTab;
            Pump(60);
            play.PerformClick(); Pump(60);
            bool playingBeforeClose = viewer.IsCellPlaybackPlaying;
            CloseViewer(viewer);
            Pump(160);
            bool released = !viewer.IsCellPlaybackPlaying && viewer.IsDisposed && cellView.IsDisposed &&
                Equals(PrivateField(viewer, "cellAnimationDisposed"), true);
            Check("Closing stops playback and releases the timer and cell view", playingBeforeClose && released,
                "playingBefore=" + playingBeforeClose + " disposed=" + viewer.IsDisposed + " cellView=" + cellView.IsDisposed +
                " timerDisposed=" + PrivateField(viewer, "cellAnimationDisposed"));
            viewer = null;
        }
        finally { CloseViewer(viewer); }
    }

    // ---- 3. Inspector back to All Files ------------------------------------------------------

    static string InventoryRowJson(string name, string id, string path, string format, string category, string status)
    {
        StringBuilder text = new StringBuilder();
        text.Append("{");
        text.Append("\"OriginalFilename\":\"").Append(name).Append("\",");
        text.Append("\"ResourceId\":\"").Append(id).Append("\",");
        text.Append("\"SourceContainer\":\"demo.pack\",");
        text.Append("\"OriginalPath\":\"").Append(path).Append("\",");
        text.Append("\"Offset\":0,\"CompressedSize\":4,\"DecompressedSize\":4,");
        text.Append("\"DetectedFormat\":\"").Append(format).Append("\",");
        text.Append("\"DetectionConfidence\":\"high\",");
        text.Append("\"ResourceCategory\":\"").Append(category).Append("\",");
        text.Append("\"ParentResourceId\":\"\",\"ChildCount\":0,");
        text.Append("\"ExtractionAvailability\":\"on-demand\",");
        text.Append("\"ParsingStatus\":\"ok\",");
        text.Append("\"IdentificationStatus\":\"").Append(status).Append("\",");
        text.Append("\"WorkspacePath\":\"\",\"Size\":4,\"SHA256\":\"\",\"Signature\":\"\",");
        text.Append("\"ParseMessage\":\"\",\"DuplicateOf\":\"\",\"Depth\":0,\"Layer\":\"\",\"Note\":\"\"}");
        return text.ToString();
    }

    static void RunBack(string root)
    {
        string workspace = Path.Combine(root, "back-ws");
        WriteFile(Path.Combine(workspace, "UNPACKED", "data", "script", "row_script.bmdj"), new byte[] { 1, 2, 3, 4 });
        WriteFile(Path.Combine(workspace, "UNPACKED", "data", "tables", "row_table.nat"), new byte[] { 5, 6, 7, 8 });
        StringBuilder json = new StringBuilder();
        json.Append("{\"SchemaVersion\":1,\"Kind\":\"dqix-universal-resource-inventory\",\"Entries\":[");
        const int total = 602;
        for (int i = 0; i < total; i++)
        {
            if (i > 0) json.Append(",");
            if (i == 505)
                json.Append(InventoryRowJson("row_script.bmdj", "row:script", "data/script/row_script.bmdj", "BMDJ", "script", "named"));
            else if (i == 506)
                json.Append(InventoryRowJson("row_table.nat", "row:table", "data/tables/row_table.nat", "NAT", "data-table", "named"));
            else
            {
                string number = (i < 506 ? i : i - 2).ToString("0000");
                json.Append(InventoryRowJson("row_filler_" + number + ".bin", "row:filler:" + number,
                    "data/filler/row_filler_" + number + ".bin", "BIN", "unknown", "unknown"));
            }
        }
        json.Append("]}");
        string inventoryDir = Path.Combine(workspace, "UNIVERSAL_INVENTORY");
        Directory.CreateDirectory(inventoryDir);
        File.WriteAllText(Path.Combine(inventoryDir, "universal-inventory.json"), json.ToString(), new UTF8Encoding(false));

        DqixTextureViewer viewer = null;
        try
        {
            viewer = CreateViewer(workspace);
            AllFilesPage page = viewer.AllFilesBrowser;
            Check("All Files browser is constructed", page != null, page == null ? "null" : page.Name);
            if (page == null) return;
            if (!page.IsLoaded && !page.IsLoading) page.EnsureLoaded();
            bool loaded = PumpUntil(() => page.IsLoaded, 10000);
            Check("synthetic inventory loads all 602 rows", loaded && page.TotalCount == 602,
                "loaded=" + loaded + " total=" + page.TotalCount + " status=" + page.StatusText);
            if (!loaded) return;
            Check("All Files starts on its tab with no back action", viewer.CanReturnToAllFiles == false, "canBack=" + viewer.CanReturnToAllFiles);

            page.SearchText = "row_";
            page.SetContainer("demo.pack");
            Pump(60);
            page.GoToPage(1);
            Pump(40);
            bool stateSet = page.PageIndex == 1 && page.SearchText == "row_" && page.ContainerFilterValue == "demo.pack" &&
                page.VisibleCount == 602 && page.CurrentPageRows().Length == 102;
            Check("browse state is set on page 2 with search and filter", stateSet,
                "page=" + page.PageIndex + " search=" + page.SearchText + " container=" + page.ContainerFilterValue +
                " visible=" + page.VisibleCount + " rows=" + page.CurrentPageRows().Length);
            bool selectedScript = page.SelectRowById("row:script");
            Pump(40);
            int scriptIndex = page.CurrentPageRows().Length;
            Check("script row is selected on page 2", selectedScript && page.PageIndex == 1 && page.CurrentRow != null &&
                page.CurrentRow.ResourceId == "row:script" && page.SelectedRows().Count >= 1,
                page.CurrentRow == null ? "no row" : page.CurrentRow.ResourceId);

            Button back = viewer.Controls.Find("BackToAllFiles", true)[0] as Button;
            TabControl tabs = viewer.Controls.Find("InspectorTabs", true)[0] as TabControl;
            Button openViewer = page.Controls.Find("OpenInViewer", true)[0] as Button;
            Check("Back to All Files control exists", back != null && openViewer != null && tabs != null,
                back == null ? "no back button" : back.Text);
            if (back == null || tabs == null || openViewer == null) return;
            Check("Back action is hidden while All Files is shown", !back.Visible && !viewer.CanReturnToAllFiles, "visible=" + back.Visible);

            openViewer.PerformClick();
            Pump(80);
            bool scriptOpen = tabs.SelectedTab != null && tabs.SelectedTab.Name == "ScriptTab" &&
                viewer.ScriptPreviewPanel != null && viewer.ScriptPreviewPanel.LastPreview != null &&
                page.LastOpenMessage.StartsWith("Scripts:");
            Check("script row opens in the Scripts inspector", scriptOpen,
                "tab=" + (tabs.SelectedTab == null ? "null" : tabs.SelectedTab.Name) + " message=" + page.LastOpenMessage);
            Check("Back to All Files is visible and clear in the Scripts inspector",
                back.Visible && viewer.CanReturnToAllFiles && back.Text == "Back to All Files" && back.AccessibleName == "Back to All Files",
                "visible=" + back.Visible + " text=" + back.Text);
            int scriptPage = page.PageIndex; string scriptSearch = page.SearchText; string scriptFilter = page.ContainerFilterValue;
            string scriptRowId = page.CurrentRow == null ? "" : page.CurrentRow.ResourceId;
            int scriptRowIndex = page.CurrentPageRows().Length;

            back.PerformClick();
            Pump(80);
            bool scriptBack = tabs.SelectedTab != null && tabs.SelectedTab.Name == "AllFilesTab" && !back.Visible && !viewer.CanReturnToAllFiles;
            bool scriptState = page.PageIndex == scriptPage && page.SearchText == scriptSearch && page.ContainerFilterValue == scriptFilter &&
                page.CurrentRow != null && page.CurrentRow.ResourceId == scriptRowId && page.CurrentPageRows().Length == scriptRowIndex &&
                page.SelectedRows().Count >= 1;
            Check("Back returns from the Scripts inspector to All Files", scriptBack,
                "tab=" + (tabs.SelectedTab == null ? "null" : tabs.SelectedTab.Name) + " visible=" + back.Visible);
            Check("Back keeps page, search, filter and selection after Scripts", scriptState,
                "page=" + page.PageIndex + " search=" + page.SearchText + " filter=" + page.ContainerFilterValue +
                " row=" + (page.CurrentRow == null ? "null" : page.CurrentRow.ResourceId));

            bool selectedTable = page.SelectRowById("row:table");
            Pump(40);
            Check("table row is selected on page 2", selectedTable && page.PageIndex == 1 && page.CurrentRow != null &&
                page.CurrentRow.ResourceId == "row:table", page.CurrentRow == null ? "no row" : page.CurrentRow.ResourceId);
            openViewer.PerformClick();
            Pump(80);
            bool tableOpen = tabs.SelectedTab != null && tabs.SelectedTab.Name == "DataTableTab" &&
                viewer.NatPreviewPanel != null && viewer.NatPreviewPanel.LastPreview != null &&
                page.LastOpenMessage.StartsWith("Data tables:");
            Check("table row opens in the Data tables inspector", tableOpen,
                "tab=" + (tabs.SelectedTab == null ? "null" : tabs.SelectedTab.Name) + " message=" + page.LastOpenMessage);
            Check("Back to All Files is visible in the Data tables inspector", back.Visible && viewer.CanReturnToAllFiles,
                "visible=" + back.Visible);
            back.PerformClick();
            Pump(80);
            bool tableBack = tabs.SelectedTab != null && tabs.SelectedTab.Name == "AllFilesTab" && !back.Visible &&
                page.PageIndex == 1 && page.SearchText == "row_" && page.ContainerFilterValue == "demo.pack" &&
                page.CurrentRow != null && page.CurrentRow.ResourceId == "row:table" && page.SelectedRows().Count >= 1;
            Check("Back returns from the Data tables inspector and keeps browse state", tableBack,
                "tab=" + (tabs.SelectedTab == null ? "null" : tabs.SelectedTab.Name) + " page=" + page.PageIndex +
                " row=" + (page.CurrentRow == null ? "null" : page.CurrentRow.ResourceId));

            page.SelectRowById("row:script");
            Pump(40);
            openViewer.PerformClick();
            Pump(80);
            bool reopened = tabs.SelectedTab != null && tabs.SelectedTab.Name == "ScriptTab" && back.Visible;
            viewer.NavigateTo("All Files");
            Pump(80);
            bool navBack = reopened && tabs.SelectedTab != null && tabs.SelectedTab.Name == "AllFilesTab" && !back.Visible &&
                page.PageIndex == 1 && page.SearchText == "row_" && page.ContainerFilterValue == "demo.pack" &&
                page.CurrentRow != null && page.CurrentRow.ResourceId == "row:script" && page.SelectedRows().Count >= 1;
            Check("All Files navigation also returns from the inspector with state kept", navBack,
                "reopened=" + reopened + " tab=" + (tabs.SelectedTab == null ? "null" : tabs.SelectedTab.Name) +
                " page=" + page.PageIndex + " row=" + (page.CurrentRow == null ? "null" : page.CurrentRow.ResourceId));
        }
        finally { CloseViewer(viewer); }
    }
}
