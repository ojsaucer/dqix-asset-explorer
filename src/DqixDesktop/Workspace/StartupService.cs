using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Dqix.Data;

namespace Dqix.Working
{
    /// <summary>Everything startup validated, ready for the window.</summary>
    public sealed class StartupResult : IDisposable
    {
        public string Workspace;
        public string CheckpointPath;
        public string ManifestDirectory;
        public string CacheDirectory;
        public string CacheState;
        public string RomSHA256;
        public DqixStartupCatalog Catalog;
        public DqixViewerLibrary Library;
        public DqixRow[] Maps;
        public DqixSavedSelections Selections;

        public long AssetRows { get { return Catalog == null ? 0 : Catalog.ResolvedRows; } }

        public void Dispose()
        {
            if (Catalog != null) { Catalog.Dispose(); Catalog = null; }
        }
    }

    /// <summary>
    /// The startup checks the launcher script made, in C#: read the checkpoint, bind its paths to the
    /// data root, verify every catalog input by hash through DqixViewerStartup.Load, then build the
    /// library the window uses.
    /// </summary>
    public static class StartupService
    {
        public const string CatalogSchema = "dqix-startup-v2-exact-rfc4180";

        public static StartupResult Open(string workspace, string checkpointPath, string cacheDirectory, CancellationToken token, Action<string> progress)
        {
            if (progress == null) progress = delegate(string message) { };
            string data = Path.GetFullPath(workspace);
            if (String.IsNullOrEmpty(checkpointPath)) throw new ArgumentNullException("checkpointPath");
            checkpointPath = Path.GetFullPath(checkpointPath);
            progress("Reading the prepared checkpoint");

            Dictionary<string, object> checkpoint = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(checkpointPath)) as Dictionary<string, object>;
            if (checkpoint == null) throw new InvalidDataException("Prepared workspace checkpoint is not a JSON object: " + checkpointPath);

            // One rule for recorded paths: the recorded folder when it is there, otherwise the same folder
            // name beside this build. A moved workspace therefore opens, and a build whose manifests are
            // gone is refused instead of being read from somewhere else.
            PreparedLocation place = PreparedLocation.Locate(data, checkpointPath);
            if (String.IsNullOrEmpty(place.Manifests) || place.State == "damaged")
                throw new InvalidDataException("The prepared checkpoint does not name a readable manifest directory: " + place.Reason);
            string manifests = place.Manifests;
            if (place.Problems.Count > 0)
                throw new InvalidDataException("A catalog manifest named by the checkpoint is missing or changed: " + place.Problems[0]);

            string romSha256 = Text(checkpoint, "RomSHA256");
            string recorded = place.Data;
            if (!String.IsNullOrEmpty(romSha256) && !System.Text.RegularExpressions.Regex.IsMatch(romSha256, "^[a-f0-9]{64}$"))
                throw new InvalidDataException("The checkpoint does not carry a full ROM SHA256.");

            List<DqixStartupInput> inputs = new List<DqixStartupInput>();
            object manifestsValue;
            if (checkpoint.TryGetValue("Manifests", out manifestsValue))
            {
                foreach (object item in AsList(manifestsValue))
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry == null) continue;
                    string name = Text(entry, "Name"), hash = Text(entry, "SHA256");
                    if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(hash)) continue;
                    if (Path.GetFileName(name) != name) throw new InvalidDataException("Invalid checkpoint manifest filename.");
                    string path = Path.Combine(manifests, name);
                    if (!File.Exists(path)) throw new FileNotFoundException("A catalog manifest named by the checkpoint is missing.", path);
                    DqixStartupInput input = new DqixStartupInput();
                    input.Path = path;
                    input.SHA256 = hash.ToLowerInvariant();
                    input.Csv = name == "assets.csv" || name == "occurrences.csv" || name == "obg-sources.csv";
                    inputs.Add(input);
                }
            }
            if (inputs.Count == 0) throw new InvalidDataException("The prepared checkpoint lists no catalog inputs.");
            inputs.Add(Identity(checkpointPath));

            string cache = Path.GetFullPath(String.IsNullOrEmpty(cacheDirectory) ? Path.Combine(data, "startup-cache") : cacheDirectory);
            progress("Verifying catalog inputs");
            DqixStartupCatalog catalog = DqixViewerStartup.Load(manifests, cache, CatalogSchema, inputs.ToArray(), token, progress);

            progress("Checking canonical associations");
            DqixViewerLibrary library = new DqixViewerLibrary(catalog, manifests, new string[0]);

            // Model and preview options the launcher sets: the workspace the previews read from, the
            // folder they write caches to, and the code folder that holds the tools.
            string dataWorkspace = String.IsNullOrEmpty(recorded) ? data : recorded;
            if (place.Relocated) progress("Build moved: paths resolved beside the checkpoint");
            DqixModelOptions modelOptions = new DqixModelOptions();
            modelOptions.Workspace = dataWorkspace;
            modelOptions.CodeDirectory = AppDomain.CurrentDomain.BaseDirectory;
            // The preview cache stays inside the data workspace, as the launcher sets it. The
            // workspace guard refuses a cache elsewhere, and that refusal is kept.
            modelOptions.CacheDirectory = Path.Combine(dataWorkspace, "VIEWER_USER_DATA", "model-cache");
            if (!String.IsNullOrEmpty(cacheDirectory)) modelOptions.PreviewProtectedDirectories.Add(Path.GetFullPath(cache));
            // The launcher bound the model code by hashing the loose helper .cs files. A compiled app
            // has none, so the same guarantee is bound to the files it does have: the application
            // binary and its three companion files. A changed build still invalidates the model cache.
            foreach (string name in new string[] { "DQIXAssetExplorer.exe", "DQIXAssetExplorer.dll", "DQIXAssetExplorer.deps.json", "DQIXAssetExplorer.runtimeconfig.json" })
            {
                string file = Path.Combine(modelOptions.CodeDirectory, name);
                if (!File.Exists(file)) continue;
                modelOptions.HelperHashes.Add(name, StartupService.Identity(file).SHA256);
            }
            // The area and model decoders also bind the loose helper sources they were built from. They
            // are part of the release, so their hashes bind the map and model previews to the same files.
            foreach (string name in new string[] { "DqixAreaScenes.cs", "DqixMapGeometryExport.cs", "DqixExportRules.cs", "DqixModelResources.cs", "DqixModelGeometry.cs", "DqixModelRaster.cs", "DqixAssetContainers.cs", "DqixGpcVerifier.cs", "DqixRawMaterialContext.cs" })
            {
                string file = Path.Combine(modelOptions.CodeDirectory, name);
                if (File.Exists(file)) modelOptions.HelperHashes[name] = Identity(file).SHA256;
            }
            if (modelOptions.HelperHashes.Count < 4) throw new InvalidDataException("The application build output is incomplete: the model code identity needs four files.");
            library.ModelOptions = modelOptions;
            // The glTF export resolves a material's missing texels through the same library, so a saved
            // file is textured like the preview instead of only inside the window.
            DqixGltfExport.Options = modelOptions;

            // The catalog must hold exactly the counts the validated checkpoint recorded.
            int canonical = Number(checkpoint, "CanonicalAssets");
            int occurrences = Number(checkpoint, "Occurrences");
            if (canonical >= 0 && library.Items.Count != canonical)
                throw new InvalidDataException("Catalog asset count differs from the validated checkpoint.");
            if (occurrences >= 0 && library.OccurrenceCount != occurrences)
                throw new InvalidDataException("Catalog occurrence count differs from the validated checkpoint.");

            DqixRow[] maps = catalog.HasTable("obg-sources.csv") ? catalog.Table("obg-sources.csv").Materialize() : new DqixRow[0];

            StartupResult result = new StartupResult
            {
                Workspace = data,
                CheckpointPath = checkpointPath,
                ManifestDirectory = manifests,
                CacheDirectory = cache,
                CacheState = catalog.CacheState,
                RomSHA256 = romSha256,
                Catalog = catalog,
                Library = library,
                Maps = maps
            };
            progress("Ready");
            return result;
        }

        public static DqixStartupInput Identity(string path)
        {
            DqixStartupInput input = new DqixStartupInput();
            input.Path = path;
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
                input.SHA256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            return input;
        }

        static int Number(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null) return -1;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); } catch (Exception) { return -1; }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static IEnumerable<object> AsList(object value)
        {
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null || value is string) return new object[0];
            List<object> list = new List<object>();
            foreach (object item in items) list.Add(item);
            return list;
        }
    }
}
