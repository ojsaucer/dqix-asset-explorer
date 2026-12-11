using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// Opens every library section in a constructed window and reports it. This is the same evidence
    /// the ROM-free suites collect, and it needs no visible window.
    /// </summary>
    public static class SectionCheck
    {
        // The window's own list, not a copy of it: a section added to the window is proved here, and a
        // list that fell out of step could not be written down twice.
        public static string[] Sections { get { return DqixTextureViewer.SectionNames; } }

        public sealed class Result
        {
            public string Section;
            public bool Opened;
            public string Error;
        }

        public static List<Result> Run(DqixTextureViewer viewer)
        {
            List<Result> results = new List<Result>();
            foreach (string section in Sections)
            {
                Result result = new Result { Section = section };
                try
                {
                    viewer.NavigateTo(section);
                    Application.DoEvents();
                    result.Opened = true;
                    // A media section must not only open: its own page must be the selected tab, or the
                    // name would open some other panel and call it done.
                    if (section == "Animations")
                    {
                        TabPage page = viewer.AnimationsBrowser == null ? null : viewer.AnimationsBrowser.Parent as TabPage;
                        result.Opened = page != null && page.Name == "AnimationsTab";
                        if (!result.Opened) result.Error = "the Animations page is not in its tab";
                    }
                    if (section == "Movies")
                    {
                        TabPage page = viewer.MoviesBrowser == null ? null : viewer.MoviesBrowser.Parent as TabPage;
                        result.Opened = page != null && page.Name == "MoviesTab";
                        if (!result.Opened) result.Error = "the Movies page is not in its tab";
                    }
                }
                catch (Exception failure)
                {
                    result.Error = failure.ToString();
                }
                results.Add(result);
            }
            // The model viewer's controls are part of its contract. A section that opens without them is
            // not the viewer the directive asks for, and this check needs no visible window.
            Result controls = new Result { Section = "Models controls" };
            try
            {
                if (viewer.ModelBrowser == null) throw new InvalidOperationException("The Models section did not construct the model browser.");
                string report = viewer.ModelBrowser.ControlReport();
                controls.Opened = DqixModelBrowser.MissingControls(report).Count == 0;
                if (!controls.Opened) controls.Error = "Missing: " + String.Join(", ", DqixModelBrowser.MissingControls(report).ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                controls.Error = failure.ToString();
            }
            results.Add(controls);
            // The texture and sprite viewer keeps the same rule: a control that disappears breaks the
            // check, and the report names what is there instead of claiming what is not.
            Result textureControls = new Result { Section = "Textures controls" };
            try
            {
                string report = viewer.TextureControlReport();
                System.Collections.Generic.List<string> missing = DqixTextureViewer.MissingTextureControls(report);
                textureControls.Opened = missing.Count == 0;
                if (!textureControls.Opened) textureControls.Error = "Missing: " + String.Join(", ", missing.ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                textureControls.Error = failure.ToString();
            }
            // The archive and file viewer: its ancestry path is the only way to the members, so a
            // missing control there costs the most resources.
            Result archiveControls = new Result { Section = "Archive controls" };
            try
            {
                if (viewer.AllFilesBrowser == null) throw new InvalidOperationException("The All Files section did not construct the browser.");
                string report = viewer.AllFilesBrowser.ArchiveControlReport();
                System.Collections.Generic.List<string> missing = DqixAllFilesBrowser.MissingArchiveControls(report);
                archiveControls.Opened = missing.Count == 0;
                if (!archiveControls.Opened) archiveControls.Error = "Missing: " + String.Join(", ", missing.ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                archiveControls.Error = failure.ToString();
            }
            // The audio and movie viewers: transport, volume, seek, duration, repeat and every visible
            // export, with the generation guard that refuses a stale render.
            Result audioControls = new Result { Section = "Audio controls" };
            try
            {
                if (viewer.AudioBrowser == null) throw new InvalidOperationException("The Audio section did not construct the browser.");
                string report = viewer.AudioBrowser.AudioControlReport();
                System.Collections.Generic.List<string> missing = DqixAudioBrowser.MissingAudioControls(report);
                audioControls.Opened = missing.Count == 0;
                if (!audioControls.Opened) audioControls.Error = "Missing: " + String.Join(", ", missing.ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                audioControls.Error = failure.ToString();
            }
            results.Add(audioControls);            results.Add(archiveControls);
            // The dialogue viewer: search, sort, filter, language, the field line and both exports.
            Result textControls = new Result { Section = "Dialogue controls" };
            try
            {
                if (viewer.TextBrowser == null) throw new InvalidOperationException("The Text section did not construct the browser.");
                string report = viewer.TextBrowser.TextControlReport();
                System.Collections.Generic.List<string> missing = DqixTextBrowser.MissingTextControls(report);
                textControls.Opened = missing.Count == 0;
                if (!textControls.Opened) textControls.Error = "Missing: " + String.Join(", ", missing.ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                textControls.Error = failure.ToString();
            }
            results.Add(textControls);
            // The gameplay grid: family, search, column sort, field note and the combined export.
            Result gameplayControls = new Result { Section = "Gameplay controls" };
            try
            {
                if (viewer.GameplayGrid == null) throw new InvalidOperationException("The Gameplay entry did not construct the grid.");
                string report = viewer.GameplayGrid.GameplayControlReport();
                System.Collections.Generic.List<string> missing = DqixGameplayGrid.MissingGameplayControls(report);
                gameplayControls.Opened = missing.Count == 0;
                if (!gameplayControls.Opened) gameplayControls.Error = "Missing: " + String.Join(", ", missing.ToArray()) + " in " + report;
            }
            catch (Exception failure)
            {
                gameplayControls.Error = failure.ToString();
            }
            results.Add(gameplayControls);
            // The font viewer: glyph grid, zoom, bank, glyph details, mapping confidence, and the
            // single and batch exports. The section opens even when the optional package is absent,
            // and then the controls report themselves as unavailable rather than missing.
            Result fontControls = new Result { Section = "Font controls" };
            try
            {
                if (viewer.FontBrowser == null) throw new InvalidOperationException("The Fonts section did not construct the browser.");
                string fontReport = viewer.FontBrowser.FontControlReport();
                System.Collections.Generic.List<string> fontMissing = DqixFontBrowser.MissingFontControls(fontReport);
                fontControls.Opened = fontMissing.Count == 0;
                if (!fontControls.Opened) fontControls.Error = "Missing: " + String.Join(", ", fontMissing.ToArray()) + " in " + fontReport;
            }
            catch (Exception failure)
            {
                fontControls.Error = failure.ToString();
            }
            results.Add(fontControls);            results.Add(textureControls);
            return results;
        }
    }
}
