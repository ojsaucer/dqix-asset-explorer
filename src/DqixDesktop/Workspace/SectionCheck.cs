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
        public static readonly string[] Sections = new string[]
        {
            "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols",
            "Audio", "Player Preview", "All Files", "Text", "Animations", "Movies"
        };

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
            return results;
        }
    }
}
