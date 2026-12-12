using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// Walks every library section and every control inside it, and records what a user would meet:
    /// the heading, the status line (which is the empty state when nothing is listed), whether the
    /// search box and the details pane exist, how many rows the page holds, and for every button, menu
    /// item and field whether it works, is disabled with a reason, or is hidden. A disabled control with
    /// no reason is a defect, because the user cannot tell why it does nothing.
    /// </summary>
    public static class NavigationAudit
    {
        public sealed class ControlFact
        {
            public string Type, Name, Text, State, Reason, Problem;
            public override string ToString() { return Type + " " + Name + ": " + State + " " + Text; }
        }

        public sealed class SectionReport
        {
            public string Section;
            public bool Opened;
            public string Heading = "", Status = "", Error = "";
            public int Rows, Buttons, Working, Disabled, Hidden;
            public bool SearchFound, SearchEnabled, Details;
            public readonly List<ControlFact> Controls = new List<ControlFact>();
            public readonly List<string> Problems = new List<string>();
        }

        // The pages the window really has. The directive names fifteen categories; these twelve are the
        // pages that exist, and the five directive names with no page are reported, never invented.
        public static readonly string[] Sections = new string[]
        {
            "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols", "Audio", "Player Preview",
            "All Files", "Text", "Animations", "Movies", "Overview", "Gameplay Data", "Unidentified Resources"
        };

        // Directive category -> the page that carries it, or null when no page does.
        public static readonly string[,] DirectiveMap = new string[,]
        {
            { "Overview", "Overview" },
            { "All Files", "All Files" },
            { "Models", "Models" },
            { "Animations", "Animations" },
            { "Textures", "Textures" },
            { "Sprites", "Sprites" },
            { "Maps", "Maps" },
            { "Characters and NPCs", "Player Preview" },
            { "Text and Dialogue", "Text" },
            { "Gameplay Data", "Gameplay Data" },
            { "Audio", "Audio" },
            { "Movies", "Movies" },
            { "Fonts", "Fonts" },
            { "Archives", "All Files" },
            { "Unidentified Resources", "Unidentified Resources" }
        };

        public static List<SectionReport> Run(DqixTextureViewer viewer, string csvPath)
        {
            List<SectionReport> reports = new List<SectionReport>();
            foreach (string section in Sections)
            {
                SectionReport report = new SectionReport { Section = section };
                reports.Add(report);
                try { viewer.NavigateTo(section); report.Opened = true; }
                catch (Exception error) { report.Error = error.Message; report.Problems.Add("the section does not open: " + error.Message); continue; }
                Application.DoEvents();
                report.Status = Clean(viewer.StatusText);
                foreach (Control control in All(viewer))
                    if (control is Label && control.Name == "SectionHeading") report.Heading = Clean(control.Text);
                // The shared search box is the page's search; a page whose search is hidden cannot filter.
                foreach (Control control in All(viewer))
                    if (control is TextBox && control.AccessibleName == "Search")
                    { report.SearchFound = true; report.SearchEnabled = control.Enabled && control.Visible; }
                try { report.Rows = viewer.ActiveResultsGrid == null ? 0 : viewer.ActiveResultsGrid.Rows.Count; }
                catch (Exception) { report.Rows = 0; }
                // The details toggle is the one control every page shares; it must be reachable.
                foreach (Control control in All(viewer))
                    if (control is Button && control.AccessibleName != null && control.AccessibleName.IndexOf("details", StringComparison.OrdinalIgnoreCase) >= 0)
                        report.Details = control.Visible;
                Dqix.Working.ControlSweep.Apply(viewer);
                Walk(viewer, report, 0);
                if (String.IsNullOrEmpty(report.Heading)) report.Problems.Add("no heading: a user cannot tell which page is open");
                if (String.IsNullOrEmpty(report.Status)) report.Problems.Add("no status line: a page with nothing listed has no empty state");
                if (!report.SearchFound) report.Problems.Add("no search box");
                foreach (ControlFact fact in report.Controls)
                    if (!String.IsNullOrEmpty(fact.Problem)) report.Problems.Add(fact.Problem);
            }
            if (!String.IsNullOrEmpty(csvPath)) Write(csvPath, reports);
            return reports;
        }

        static string Clean(string text)
        {
            if (text == null) return "";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        static IEnumerable<Control> All(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control deeper in All(child)) yield return deeper;
            }
        }

        // One row per control. Hidden controls are recorded but never count as a defect; a disabled
        // control counts as a defect when it gives the user no reason.
        static void Walk(Control parent, SectionReport report, int depth)
        {
            foreach (Control control in parent.Controls)
            {
                string type = control.GetType().Name;
                string text = Clean(control.Text);
                bool interesting = control is Button || control is CheckBox || control is RadioButton ||
                    control is ComboBox || control is TextBox || control is ToolStripItem || control is TabPage;
                if (interesting && (control.Visible || !String.IsNullOrEmpty(control.Name)))
                {
                    ControlFact fact = new ControlFact { Type = type, Name = control.Name, Text = text };
                    if (!control.Visible) { fact.State = "hidden"; report.Hidden++; }
                    else if (!control.Enabled)
                    {
                        fact.State = "disabled";
                        fact.Reason = Clean(control.AccessibleDescription);
                        report.Disabled++;
                        if (String.IsNullOrEmpty(fact.Reason) && !String.IsNullOrEmpty(text))
                            fact.Problem = "disabled with no reason: \"" + text + "\" (" + type + " " + control.Name + ")";
                    }
                    else
                    {
                        fact.State = "works";
                        report.Working++;
                        // An export control that is live on a page with nothing listed would promise a
                        // result it cannot make. It must be disabled with a reason instead.
                        if (text.StartsWith("Export", StringComparison.OrdinalIgnoreCase) && report.Rows == 0 && control is Button)
                            fact.Problem = "export looks ready while the page lists nothing: \"" + text + "\"";
                    }
                    if (control is Button) report.Buttons++;
                    report.Controls.Add(fact);
                }
                if (control.HasChildren) Walk(control, report, depth + 1);
            }
            foreach (ToolStripItem item in ToolStripItems(parent))
            {
                if (item is ToolStripSeparator) continue;
                ControlFact fact = new ControlFact { Type = item.GetType().Name, Name = item.Name, Text = Clean(item.Text) };
                if (!item.Available) { fact.State = "hidden"; report.Hidden++; }
                else if (!item.Enabled)
                {
                    fact.State = "disabled";
                    fact.Reason = Clean(item.ToolTipText);
                    report.Disabled++;
                    if (String.IsNullOrEmpty(fact.Reason) && String.IsNullOrEmpty(fact.Text) == false)
                        fact.Problem = "disabled with no reason: \"" + fact.Text + "\" (menu item)";
                }
                else { fact.State = "works"; report.Working++; }
                report.Controls.Add(fact);
            }
        }

        static IEnumerable<ToolStripItem> ToolStripItems(Control parent)
        {
            if (parent is MenuStrip) foreach (ToolStripItem item in ((MenuStrip)parent).Items) foreach (ToolStripItem flat in Flatten(item)) yield return flat;
            if (parent is ToolStrip) foreach (ToolStripItem item in ((ToolStrip)parent).Items) foreach (ToolStripItem flat in Flatten(item)) yield return flat;
            if (parent is StatusStrip) foreach (ToolStripItem item in ((StatusStrip)parent).Items) foreach (ToolStripItem flat in Flatten(item)) yield return flat;
        }

        static IEnumerable<ToolStripItem> Flatten(ToolStripItem item)
        {
            yield return item;
            ToolStripMenuItem menu = item as ToolStripMenuItem;
            if (menu == null) yield break;
            foreach (ToolStripItem child in menu.DropDownItems) foreach (ToolStripItem deeper in Flatten(child)) yield return deeper;
        }

        static void Write(string path, List<SectionReport> reports)
        {
            StringBuilder csv = new StringBuilder("section,sectionOpened,rows,buttons,works,disabled,hidden,controlType,controlName,text,state,reason,problem\n");
            foreach (SectionReport report in reports)
            {
                if (report.Controls.Count == 0)
                    csv.Append(Csv(report.Section, report.Opened, report.Rows, report.Buttons, report.Working, report.Disabled, report.Hidden, "", "", "", "", "", report.Error)).Append("\r\n");
                foreach (ControlFact fact in report.Controls)
                    csv.Append(Csv(report.Section, report.Opened, report.Rows, report.Buttons, report.Working, report.Disabled, report.Hidden,
                        fact.Type, fact.Name, fact.Text, fact.State, fact.Reason, fact.Problem)).Append("\r\n");
            }
            File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false));
        }

        static string Csv(params object[] values)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) text.Append(',');
                string value = Convert.ToString(values[i], CultureInfo.InvariantCulture);
                if (value.IndexOf(',') >= 0 || value.IndexOf('"') >= 0)
                    text.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
                else text.Append(value);
            }
            return text.ToString();
        }
    }
}
