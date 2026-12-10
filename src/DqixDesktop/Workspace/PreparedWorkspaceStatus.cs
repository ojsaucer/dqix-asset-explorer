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
            CheckpointLocator.Located located;
            try { located = CheckpointLocator.Find(data); }
            catch (Exception error) { status.Reason = error.Message; return status; }
            if (located == null) { status.Reason = "No prepared checkpoint was found under this data workspace."; return status; }

            status.Checkpoint = located.Checkpoint;
            status.Pointer = located.Pointer;
            status.Scope = located.RomScope;
            Dictionary<string, object> checkpoint = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(located.Checkpoint)) as Dictionary<string, object>;
            if (checkpoint == null) { status.Reason = "The prepared checkpoint is not a JSON object."; return status; }
            status.ManifestDirectory = Text(checkpoint, "ManifestDirectory");
            status.RomSHA256 = Text(checkpoint, "RomSHA256");
            string recorded = Text(checkpoint, "DataWorkspace");
            status.RecordedDataWorkspace = recorded;

            bool manifests = !String.IsNullOrEmpty(status.ManifestDirectory) && Directory.Exists(status.ManifestDirectory);
            bool manifestsHere = manifests && WorkspaceLocator.IsInside(status.ManifestDirectory, data);
            if (!manifests)
            {
                status.Status = "Disconnected";
                status.Reason = "The checkpoint names a manifest directory that is not present.";
                return status;
            }
            if (!manifestsHere)
            {
                status.Status = "Disconnected";
                status.Reason = "The recorded manifest directory is outside this data workspace.";
                return status;
            }
            // The window opens the workspace because the checkpoint and its manifests are here. The
            // pointer only records where they were, so it is reported, not required.
            status.Status = "Current";
            status.PointerState = DescribePointer(located);
            status.Reason = "The checkpoint and its manifests are inside this data workspace, so the viewer opens it.";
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
