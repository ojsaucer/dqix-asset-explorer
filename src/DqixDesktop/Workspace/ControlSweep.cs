using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// A greyed control with no reason is a dead end: the user cannot tell what to do to make it work.
    /// This sweep runs after the shell updates its state and gives every disabled control one plain
    /// sentence that says what it is waiting for. The reasons are per control name where the reason is
    /// known, and one honest sentence otherwise: the control is not available on what is chosen now.
    /// </summary>
    public static class ControlSweep
    {
        // Control name -> the sentence a user sees when it is grey. Kept short and free of format names.
        static readonly Dictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ExportSymbols", "Choose a battle screen record first." },
            { "ExportSymbolPreview", "A preview has to be built before it can be saved." },
            { "ExportCurrentSymbolPng", "Choose a battle screen record first." },
            { "PickUnresolvedSymbolMetadata", "Every record here already has a colour set." },
            { "ClearSymbols", "Nothing is picked yet." },
            { "ExportAnimationClip", "Choose a clip first." },
            { "PlayAudioSequence", "Choose a music sequence first." },
            { "StopAudio", "Nothing is playing." },
            { "CancelModel", "Nothing is running." },
            { "CancelAudio", "Nothing is running." },
            { "CatalogFirstPage", "This is already the first page." },
            { "CatalogPreviousPage", "This is already the first page." },
            { "CatalogNextPage", "This is already the last page." },
            { "CatalogLastPage", "This is already the last page." },
            { "Export", "Choose something on the page first." },
            { "ExportPng", "Choose a picture first." },
            { "ExportModel", "Choose a model first." },
            { "ExportMap", "Choose a map first." },
            { "ExportWav", "Choose a sound first." },
            { "ExportMp4", "Choose a film first." },
            { "ExportCsv", "Choose a table first." },
            { "Play", "Choose a clip first." },
            { "Pause", "Nothing is playing." },
            { "SaveSelection", "Nothing is selected yet." }
        };

        static readonly string Fallback = "Not available on what is chosen now. Change the choice on this page.";

        // One pass over the live controls. A disabled control keeps a reason it already has.
        public static int Apply(Control root)
        {
            if (root == null) return 0;
            int explained = 0;
            foreach (Control control in Walk(root))
            {
                if (control.Visible && !control.Enabled && (control is Button || control is ComboBox || control is CheckBox || control is TextBox))
                {
                    string reason = ReasonFor(control);
                    if (!String.IsNullOrEmpty(reason))
                    {
                        control.AccessibleDescription = reason;
                        explained++;
                    }
                }
            }
            return explained;
        }

        public static string ReasonFor(Control control)
        {
            if (control == null) return null;
            if (!String.IsNullOrEmpty(control.AccessibleDescription)) return control.AccessibleDescription;
            string reason;
            if (!String.IsNullOrEmpty(control.Name) && Reasons.TryGetValue(control.Name, out reason)) return reason;
            string text = control.Text ?? "";
            if (text.StartsWith("Export", StringComparison.OrdinalIgnoreCase)) return "Choose something on the page first.";
            if (text.Equals("Play", StringComparison.OrdinalIgnoreCase)) return "Choose something first.";
            if (text.Equals("Stop", StringComparison.OrdinalIgnoreCase)) return "Nothing is playing.";
            return Fallback;
        }

        static IEnumerable<Control> Walk(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control deeper in Walk(child)) yield return deeper;
            }
        }
    }
}
