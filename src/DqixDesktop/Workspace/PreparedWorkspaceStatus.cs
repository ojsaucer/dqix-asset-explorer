using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>
    /// What the source repair dialog shows, read only. It names the prepared pointer, the checkpoint it
    /// resolves to, and whether that checkpoint still points at this data workspace. It writes nothing:
    /// the viewer already opens a moved workspace, so no repair has to run to use it.
    /// </summary>
    public sealed class PreparedWorkspaceStatus
    {
        public string Status;
        public string Reason;
        public string Scope;
        public string Pointer;
        public string Checkpoint;
        public string DataWorkspace;
        public string PointerState;
        public string RecordedDataWorkspace;
        public string ManifestDirectory;
        public string RomSHA256;

        public string Summary()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Prepared workspace: " + Status);
            text.AppendLine("Reason: " + Reason);
            if (!String.IsNullOrEmpty(Scope)) text.AppendLine("ROM scope: " + Scope);
            text.AppendLine("Data workspace: " + DataWorkspace);
            if (!String.IsNullOrEmpty(RecordedDataWorkspace)) text.AppendLine("Recorded data workspace: " + RecordedDataWorkspace);
            if (!String.IsNullOrEmpty(PointerState)) text.AppendLine("Prepared pointer: " + PointerState);
            if (!String.IsNullOrEmpty(Checkpoint)) text.AppendLine("Checkpoint: " + Checkpoint);
            if (!String.IsNullOrEmpty(ManifestDirectory)) text.AppendLine("Manifest directory: " + ManifestDirectory);
            if (!String.IsNullOrEmpty(RomSHA256)) text.AppendLine("ROM SHA256: " + RomSHA256);
            return text.ToString();
        }

        public static PreparedWorkspaceStatus Plan(string workspace)
        {
            PreparedWorkspaceStatus status = new PreparedWorkspaceStatus { Status = "Invalid" };
            if (String.IsNullOrEmpty(workspace)) { status.Reason = "No data workspace was supplied."; return status; }
            string data = Path.GetFullPath(workspace);
            status.DataWorkspace = data;
            // The same path rule startup and repair use: a moved build is current here, and a build with
            // a missing or changed manifest is damaged, not silently read from elsewhere.
            PreparedLocation place = PreparedLocation.Locate(data);
            status.Checkpoint = place.Checkpoint;
            status.Scope = place.Build;
            status.ManifestDirectory = place.Manifests;
            status.RecordedDataWorkspace = place.RecordedData;
            if (String.IsNullOrEmpty(place.Checkpoint))
            {
                status.Status = "Invalid";
                status.Reason = place.Reason;
                return status;
            }
            try
            {
                Dictionary<string, object> checkpoint = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(place.Checkpoint)) as Dictionary<string, object>;
                status.RomSHA256 = Text(checkpoint, "RomSHA256");
            }
            catch (Exception error) { status.Reason = error.Message; }
            CheckpointLocator.Located located = null;
            try { located = CheckpointLocator.Find(data); } catch (Exception) { }
            if (located != null) { status.Pointer = located.Pointer; status.PointerState = DescribePointer(located); }

            if (place.State == "current") status.Status = "Current";
            else if (place.State == "relocated") status.Status = "Relocated";
            else status.Status = place.State == "damaged" ? "Damaged" : "Invalid";
            status.Reason = place.Reason;
            if (place.Problems.Count > 0) status.Reason += " (" + String.Join("; ", place.Problems) + ")";
            return status;
        }

        // "current" when the pointer resolves, "stale" when it is present but does not, and
        // "not written" when the workspace has none (this build writes none).
        static string DescribePointer(CheckpointLocator.Located located)
        {
            if (!String.IsNullOrEmpty(located.Pointer)) return "current";
            if (!String.IsNullOrEmpty(located.RomScope) && File.Exists(Path.Combine(located.RomScope, CheckpointLocator.PointerName))) return "stale";
            return "not written";
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
    }
}
