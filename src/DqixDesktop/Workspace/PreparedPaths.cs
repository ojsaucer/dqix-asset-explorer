using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>
    /// One rule for the paths a prepared build records. The checkpoint stores absolute paths, so a build
    /// that was copied or moved still names the folder it was made in. The rule: keep a recorded path when
    /// it is there, otherwise take the same last folder name beside the checkpoint's own build folder.
    /// Every reader uses this class, so startup, the repair dialog and the map export agree.
    /// </summary>
    public sealed class PreparedLocation
    {
        public string Workspace;
        public string Checkpoint;
        public string Build;
        public string Manifests;
        public string Data;
        public string RecordedManifests;
        public string RecordedData;
        public string State;
        public string Reason;
        public List<string> Problems = new List<string>();

        public bool Relocated { get { return State == "relocated"; } }

        public static PreparedLocation Locate(string workspace)
        {
            PreparedLocation found = new PreparedLocation { State = "invalid", Reason = "" };
            if (String.IsNullOrEmpty(workspace)) { found.Reason = "No data workspace was supplied."; return found; }
            found.Workspace = Path.GetFullPath(workspace);
            CheckpointLocator.Scan scan;
            try { scan = CheckpointLocator.ScanWorkspace(found.Workspace); }
            catch (Exception error) { found.Reason = error.Message; return found; }
            // The scan refuses a build that did not finish; its own words are what the reader needs.
            if (scan.Located == null) { found.Reason = scan.Reason; return found; }
            return Locate(found.Workspace, scan.Located.Checkpoint);
        }

        public static PreparedLocation Locate(string workspace, string checkpointPath)
        {
            return Locate(workspace, checkpointPath, true);
        }

        /// <summary>
        /// Locates the build paths. Startup passes verifyManifestHashes=false because
        /// DqixViewerStartup.Load verifies every manifest against the same checkpoint pins in its
        /// hash pass while holding the files open; the two checks were the same bytes hashed twice.
        /// </summary>
        public static PreparedLocation Locate(string workspace, string checkpointPath, bool verifyManifestHashes)
        {
            PreparedLocation found = new PreparedLocation { Workspace = Path.GetFullPath(workspace), Checkpoint = Path.GetFullPath(checkpointPath), State = "invalid" };
            found.Build = Path.GetDirectoryName(Path.GetDirectoryName(found.Checkpoint));
            Dictionary<string, object> checkpoint;
            try { checkpoint = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(found.Checkpoint)) as Dictionary<string, object>; }
            catch (Exception error) { found.Reason = "The prepared checkpoint cannot be read: " + error.Message; return found; }
            if (checkpoint == null) { found.Reason = "The prepared checkpoint is not a JSON object."; return found; }

            found.RecordedManifests = Text(checkpoint, "ManifestDirectory");
            found.RecordedData = Text(checkpoint, "DataWorkspace");
            if (String.IsNullOrEmpty(found.RecordedManifests)) { found.Reason = "The checkpoint names no manifest directory."; return found; }
            // New checkpoints store paths relative to the build folder; older ones store absolute paths.
            string recordedManifests = ResolveRecorded(found.Build, found.RecordedManifests);
            string recordedData = ResolveRecorded(found.Build, found.RecordedData);

            // A build owns its folders. The recorded path counts only while it is inside this build;
            // otherwise the same folder name beside the checkpoint is the build's own data. Without this
            // order a copied build would quietly read the manifests of the folder it was copied from.
            bool recordedInsideBuild = WorkspaceLocator.IsInside(recordedManifests, found.Build);
            if (recordedInsideBuild && Directory.Exists(recordedManifests)) found.Manifests = Path.GetFullPath(recordedManifests);
            else
            {
                string beside = Path.Combine(found.Build, Path.GetFileName(recordedManifests.TrimEnd('\\', '/')));
                if (Directory.Exists(beside)) found.Manifests = Path.GetFullPath(beside);
            }
            // The folder a moved build reads must be its own. Falling back to the recorded old location
            // would read another build's data and report it as this one's, so it is not done.
            if (!String.IsNullOrEmpty(found.Manifests) && !WorkspaceLocator.IsInside(found.Manifests, found.Build))
            {
                found.Manifests = null;
                found.State = "damaged";
                found.Reason = "The manifest folder is not part of this build. A moved build must carry its own prepared data.";
                return found;
            }
            if (String.IsNullOrEmpty(found.Manifests))
            {
                found.State = "damaged";
                found.Reason = "The manifest folder the checkpoint names is not there, and it is not beside the build either.";
                return found;
            }

            if (!String.IsNullOrEmpty(recordedData) && WorkspaceLocator.IsInside(recordedData, found.Build) && Directory.Exists(recordedData))
                found.Data = Path.GetFullPath(recordedData);
            else found.Data = found.Build;

            bool sameManifests = String.Equals(found.Manifests.TrimEnd('\\', '/'), Path.GetFullPath(recordedManifests).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            bool sameData = String.Equals(found.Data.TrimEnd('\\', '/'), (recordedData.Length == 0 ? found.Build : Path.GetFullPath(recordedData)).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            bool inside = WorkspaceLocator.IsInside(found.Manifests, found.Workspace);
            if (!inside && !WorkspaceLocator.IsInside(found.Manifests, found.Data))
            {
                found.State = "damaged";
                found.Reason = "The resolved manifest folder is outside this data workspace.";
                return found;
            }

            if (sameManifests && sameData) { found.State = "current"; found.Reason = "The checkpoint paths point at this build."; }
            else { found.State = "relocated"; found.Reason = "The build was moved: its checkpoint paths point elsewhere, and the folders are here."; }

            // Every manifest the checkpoint names must be here and keep its recorded hash. Repair may
            // rewrite paths; it may never stand in for a missing or changed manifest.
            List<KeyValuePair<string, string>> present = new List<KeyValuePair<string, string>>();
            List<string> hashedNames = new List<string>();
            foreach (Dictionary<string, object> entry in Entries(checkpoint, "Manifests"))
            {
                string name = Text(entry, "Name");
                string hash = Text(entry, "SHA256");
                if (String.IsNullOrEmpty(name)) continue;
                string path = Path.Combine(found.Manifests, name);
                if (!File.Exists(path)) { found.Problems.Add("missing manifest: " + name); continue; }
                if (verifyManifestHashes && !String.IsNullOrEmpty(hash))
                {
                    present.Add(new KeyValuePair<string, string>(name, path));
                    hashedNames.Add(hash.ToLowerInvariant());
                }
            }
            if (present.Count > 0)
            {
                string[] actual = new string[present.Count];
                if (present.Count >= 2)
                {
                    System.Threading.Tasks.ParallelOptions options = new System.Threading.Tasks.ParallelOptions();
                    options.MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount);
                    System.Threading.Tasks.Parallel.For(0, present.Count, options, delegate(int i)
                    {
                        actual[i] = StartupService.Identity(present[i].Value).SHA256;
                    });
                }
                else actual[0] = StartupService.Identity(present[0].Value).SHA256;
                for (int i = 0; i < present.Count; i++)
                    if (!String.Equals(actual[i], hashedNames[i], StringComparison.Ordinal))
                        found.Problems.Add("manifest hash differs: " + present[i].Key);
            }
            if (found.Problems.Count > 0) { found.State = "damaged"; found.Reason = "A manifest is missing or does not match the checkpoint."; }
            return found;
        }

        static string ResolveRecorded(string build, string recorded)
        {
            if (String.IsNullOrEmpty(recorded)) return recorded;
            if (Path.IsPathRooted(recorded)) return recorded;
            return Path.GetFullPath(Path.Combine(build, recorded.Replace('/', '\\')));
        }

        static IEnumerable<Dictionary<string, object>> Entries(Dictionary<string, object> checkpoint, string name)
        {
            object value;
            if (!checkpoint.TryGetValue(name, out value)) yield break;
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) yield break;
            foreach (object item in items)
            {
                Dictionary<string, object> entry = item as Dictionary<string, object>;
                if (entry != null) yield return entry;
            }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }
    }
}
