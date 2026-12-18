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
        public int DatabaseSchemaVersion;
        public string DatabaseCompatibility;
        public DqixStartupCatalog Catalog;
        public DqixViewerLibrary Library;
        public DqixRow[] Maps;
        public DqixSavedSelections Selections;
        /// <summary>The sealed font package, bound from the checkpoint pin, or null when the
        /// checkpoint names no font package. The window binds it the same way through the
        /// launcher; this field is the headless path to the same library.</summary>
        public DqixFontLibrary Fonts;
        /// <summary>The reason the font package could not be bound, or null. The window contains this
        /// failure the same way: an unverifiable package is an unavailable section, not a crash.</summary>
        public string FontError;
        /// <summary>Named phase timings of this open, in milliseconds: startup.checkpoint, startup.catalog,
        /// startup.library, startup.area_manifest, startup.model_options, startup.maps, startup.font_bind.</summary>
        public Dictionary<string, double> Timings = new Dictionary<string, double>(StringComparer.Ordinal);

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
            Dictionary<string, double> timings = new Dictionary<string, double>(StringComparer.Ordinal);
            System.Diagnostics.Stopwatch phaseClock = System.Diagnostics.Stopwatch.StartNew();
            Action<string> markPhase = delegate(string name)
            {
                phaseClock.Stop(); timings[name] = phaseClock.Elapsed.TotalMilliseconds; phaseClock.Restart();
            };

            Dictionary<string, object> checkpoint = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(checkpointPath)) as Dictionary<string, object>;
            if (checkpoint == null) throw new InvalidDataException("Prepared workspace checkpoint is not a JSON object: " + checkpointPath);

            // One rule for recorded paths: the recorded folder when it is there, otherwise the same folder
            // name beside this build. A moved workspace therefore opens, and a build whose manifests are
            // gone is refused instead of being read from somewhere else.
            // DqixViewerStartup.Load below verifies every manifest against these same checkpoint pins
            // while it holds the files open, so the locator is asked for paths only here.
            PreparedLocation place = PreparedLocation.Locate(data, checkpointPath, false);
            if (String.IsNullOrEmpty(place.Manifests) || place.State == "damaged")
                throw new InvalidDataException("The prepared checkpoint does not name a readable manifest directory: " + place.Reason);
            string manifests = place.Manifests;
            if (place.Problems.Count > 0)
                throw new InvalidDataException("A catalog manifest named by the checkpoint is missing or changed: " + place.Problems[0]);

            string romSha256 = Text(checkpoint, "RomSHA256");
            string recorded = place.Data;
            // What makes the workspace: the ROM it was read from, the stage keys that produced its
            // folders, and the tool checksums those stages used. A rebuilt application is not part of
            // that, so an ordinary rebuild opens an existing workspace unchanged. A mismatch is
            // refused here, before anything is written, and nothing is repaired or removed.
            AssertPreparationIdentity(place.Data, checkpointPath, romSha256);
            if (!String.IsNullOrEmpty(romSha256) && !System.Text.RegularExpressions.Regex.IsMatch(romSha256, "^[a-f0-9]{64}$"))
                throw new InvalidDataException("The checkpoint does not carry a full ROM SHA256.");
            // Database compatibility is checked before any catalog input is read. The application
            // version is not part of this check: an application update opens a compatible database
            // unchanged, while a newer or damaged schema fails safely with its reason.
            DqixDatabaseCompatibility database = DqixDatabaseSchema.Check(place.Data, romSha256);
            if (!database.Usable) throw new InvalidDataException(database.Reason);
            progress("Prepared database schema " + database.SchemaVersion.ToString(CultureInfo.InvariantCulture) + " (" + database.State + ")");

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

            markPhase("startup.checkpoint");
            string cache = Path.GetFullPath(String.IsNullOrEmpty(cacheDirectory) ? Path.Combine(data, "startup-cache") : cacheDirectory);
            progress("Verifying catalog inputs");
            DqixStartupCatalog catalog = DqixViewerStartup.Load(manifests, cache, CatalogSchema, inputs.ToArray(), token, progress);
            markPhase("startup.catalog");

            progress("Checking canonical associations");
            DqixViewerLibrary library = new DqixViewerLibrary(catalog, manifests, new string[0]);
            markPhase("startup.library");

            // Model and preview options the launcher sets: the workspace the previews read from, the
            // folder they write caches to, and the code folder that holds the tools.
            string dataWorkspace = String.IsNullOrEmpty(recorded) ? data : recorded;
            if (place.Relocated) progress("Build moved: paths resolved beside the checkpoint");
            try
            {
                DqixAreaModelManifestBuilder.EnsureResult areaManifest = DqixAreaModelManifestBuilder.Ensure(dataWorkspace, progress, token);
                if (!String.IsNullOrEmpty(areaManifest.Message)) progress("Area model manifest: " + areaManifest.Message);
            }
            catch (Exception areaError)
            {
                progress("Area model manifest unavailable: " + areaError.Message);
            }
            markPhase("startup.area_manifest");
            DqixModelOptions modelOptions = new DqixModelOptions();
            modelOptions.Workspace = dataWorkspace;
            modelOptions.CodeDirectory = AppDomain.CurrentDomain.BaseDirectory;
            // The converter is resolved once, here: the workspace Runtime folder, then the application
            // folder, then the folder a single-file bundle extracted itself into. A published single
            // file has no converter beside it, so this is the rule that finds it.
            // A single-file bundle carries its tools inside itself. Write them into the workspace first,
            // so the converter lookup below finds them.
            DqixRuntimeLayout.EnsureBundledTools(dataWorkspace);
            // The data files the stages read and the helper sources the model code binds ride inside a
            // published single file; write them into the workspace the same way, so this start needs
            // nothing from a source tree.
            DqixBundledSources.Materialize(dataWorkspace);
            modelOptions.CodeFolder = DqixBundledSources.CodeFolder;
            modelOptions.ConverterPath = DqixRuntimeLayout.FindConverter(dataWorkspace, AppDomain.CurrentDomain.BaseDirectory);
            // The preview cache stays inside the data workspace, as the launcher sets it. The
            // workspace guard refuses a cache elsewhere, and that refusal is kept.
            modelOptions.CacheDirectory = Path.Combine(dataWorkspace, "VIEWER_USER_DATA", "model-cache");
            if (!String.IsNullOrEmpty(cacheDirectory)) modelOptions.PreviewProtectedDirectories.Add(Path.GetFullPath(cache));
            // The launcher bound the model code by hashing the loose helper .cs files. A compiled app
            // has none, so the same guarantee is bound to the files it does have: the application
            // binary and its three companion files. A changed build still invalidates the model cache.
            List<KeyValuePair<string, string>> hashFiles = new List<KeyValuePair<string, string>>();
            foreach (string name in new string[] { "DQIXAssetExplorer.exe", "DQIXAssetExplorer.dll", "DQIXAssetExplorer.deps.json", "DQIXAssetExplorer.runtimeconfig.json" })
            {
                string file = Path.Combine(modelOptions.CodeDirectory, name);
                if (File.Exists(file)) hashFiles.Add(new KeyValuePair<string, string>(name, file));
            }
            // The area and model decoders also bind the loose helper sources they were built from. They
            // are part of the release, so their hashes bind the map and model previews to the same files.
            foreach (string name in DqixBundledSources.CodeFiles)
            {
                string file = DqixBundledSources.TryCodeFile(modelOptions.CodeDirectory, name);
                if (file != null) hashFiles.Add(new KeyValuePair<string, string>(name, file));
            }
            string[] helperHashes = new string[hashFiles.Count];
            Action<int> hashHelper = delegate(int i) { helperHashes[i] = Identity(hashFiles[i].Value).SHA256; };
            if (hashFiles.Count >= 2)
            {
                System.Threading.Tasks.ParallelOptions helperOptions = new System.Threading.Tasks.ParallelOptions();
                helperOptions.MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount);
                try { System.Threading.Tasks.Parallel.For(0, hashFiles.Count, helperOptions, hashHelper); }
                catch (AggregateException error)
                {
                    OperationCanceledException cancelled = error.InnerException as OperationCanceledException;
                    if (cancelled != null) throw cancelled;
                    if (error.InnerException != null) throw error.InnerException;
                    throw;
                }
            }
            else if (hashFiles.Count == 1) hashHelper(0);
            for (int i = 0; i < hashFiles.Count; i++) modelOptions.HelperHashes[hashFiles[i].Key] = helperHashes[i];
            // Four bound parts, not four files: a single-file build has only the exe beside it, so its
            // module id, assembly version and runtime version bind the model code identity there.
            BindCompiledIdentity(modelOptions);
            if (modelOptions.HelperHashes.Count + modelOptions.CompiledIdentity.Count < 4) throw new InvalidDataException("The application build output is incomplete: the model code identity needs four bound parts.");
            library.ModelOptions = modelOptions;
            // The glTF export resolves a material's missing texels through the same library, so a saved
            // file is textured like the preview instead of only inside the window.
            DqixGltfExport.Options = modelOptions;
            markPhase("startup.model_options");

            // The catalog must hold exactly the counts the validated checkpoint recorded.
            int canonical = Number(checkpoint, "CanonicalAssets");
            int occurrences = Number(checkpoint, "Occurrences");
            if (canonical >= 0 && library.Items.Count != canonical)
                throw new InvalidDataException("Catalog asset count differs from the validated checkpoint.");
            if (occurrences >= 0 && library.OccurrenceCount != occurrences)
                throw new InvalidDataException("Catalog occurrence count differs from the validated checkpoint.");

            DqixRow[] maps = catalog.HasTable("obg-sources.csv") ? catalog.Table("obg-sources.csv").Materialize() : new DqixRow[0];
            markPhase("startup.maps");

            DqixFontLibrary fonts = null;
            string fontError = null;
            try { fonts = BindFonts(dataWorkspace, library, checkpoint, romSha256, token, progress); }
            catch (Exception error) { fontError = error.Message; progress("Fonts unavailable: " + fontError); }
            markPhase("startup.font_bind");

            StartupResult result = new StartupResult
            {
                Workspace = data,
                CheckpointPath = checkpointPath,
                ManifestDirectory = manifests,
                CacheDirectory = cache,
                CacheState = catalog.CacheState,
                RomSHA256 = romSha256,
                DatabaseSchemaVersion = database.SchemaVersion,
                DatabaseCompatibility = database.State,
                Catalog = catalog,
                Library = library,
                Maps = maps,
                Fonts = fonts,
                FontError = fontError,
                Timings = timings
            };
            progress("Ready");
            return result;
        }

        /// <summary>The compiled build identity, for a build that ships no helper sources. Startup fills it.</summary>
        // The workspace records its preparation identity in preparation-identity.json and in one
        // receipt per stage. This compares the record with the receipts and with the pinned tool, so
        // a folder made by another preparation is refused and a folder made by another build of this
        // application is not. It reads only; it writes, repairs and deletes nothing.
        static void AssertPreparationIdentity(string buildDirectory, string checkpointPath, string romSha256)
        {
            string message = "This workspace was prepared by a different build. Prepare it again with this build, or use the build that made it.";
            if (String.IsNullOrEmpty(buildDirectory) || !Directory.Exists(buildDirectory)) return;
            string recordPath = Path.Combine(buildDirectory, "preparation-identity.json");
            if (!File.Exists(recordPath)) return;
            Dictionary<string, object> record = new DqixJsonSerializer().DeserializeObject(File.ReadAllText(recordPath), Dqix.Preparation.StageReceipt.MaxRecordLength) as Dictionary<string, object>;
            if (record == null) return;
            string recordedRom = Text(record, "RomSHA256");
            if (!String.IsNullOrEmpty(romSha256) && !String.IsNullOrEmpty(recordedRom) &&
                !String.Equals(romSha256, recordedRom, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(message + " What differs: the ROM hash.");
            object stagesValue;
            if (!record.TryGetValue("Stages", out stagesValue)) return;
            foreach (object item in AsList(stagesValue))
            {
                Dictionary<string, object> stage = item as Dictionary<string, object>;
                if (stage == null) continue;
                string name = Text(stage, "Stage"), key = Text(stage, "StageKey");
                if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(key)) continue;
                string receiptPath = Path.Combine(buildDirectory, "stage-" + name + ".json");
                if (!File.Exists(receiptPath))
                    throw new InvalidDataException(message + " What differs: the stage keys (the " + name + " stage has no receipt).");
                string receiptKey, receiptRom;
                ReadReceiptIdentity(receiptPath, out receiptKey, out receiptRom);
                if (!String.Equals(key, receiptKey, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(message + " What differs: the stage keys (the " + name + " stage was not made by this preparation).");
                if (!String.IsNullOrEmpty(recordedRom) && !String.Equals(receiptRom, recordedRom, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(message + " What differs: the ROM hash (the " + name + " stage was made from another ROM).");
            }
            // The converter is a pinned file; a preparation made with another one is not this workspace.
            string tool = DqixModelResources.ConverterSHA256;
            foreach (object item in AsList(stagesValue))
            {
                Dictionary<string, object> stage = item as Dictionary<string, object>;
                object dependencies;
                if (stage == null || !stage.TryGetValue("Dependencies", out dependencies)) continue;
                foreach (object entry in AsList(dependencies))
                {
                    Dictionary<string, object> file = entry as Dictionary<string, object>;
                    if (file == null) continue;
                    string name = Text(file, "Path");
                    if (String.IsNullOrEmpty(name) || !name.EndsWith("apicula.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!String.Equals(Text(file, "SHA256"), tool, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(message + " What differs: the tool checksum.");
                }
            }
        }
        // A stage receipt lists every file the stage wrote; the textures receipt alone can pass 14 MB.
        // Startup needs only StageKey and RomSHA256 from the top-level object, so validate the whole
        // document with JsonDocument and read those two strings without materializing the Files list
        // (which built millions of temporary objects on every start).
        static void ReadReceiptIdentity(string path, out string stageKey, out string romSha256)
        {
            stageKey = null; romSha256 = null;
            FileInfo info = new FileInfo(path);
            if (info.Length > Dqix.Preparation.StageReceipt.MaxRecordLength)
                throw new InvalidDataException("Stage receipt exceeds bound: " + path);
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(stream))
            {
                System.Text.Json.JsonElement root = document.RootElement;
                if (root.ValueKind != System.Text.Json.JsonValueKind.Object) return;
                foreach (System.Text.Json.JsonProperty property in root.EnumerateObject())
                {
                    if (property.NameEquals("StageKey") && property.Value.ValueKind == System.Text.Json.JsonValueKind.String) stageKey = property.Value.GetString();
                    else if (property.NameEquals("RomSHA256") && property.Value.ValueKind == System.Text.Json.JsonValueKind.String) romSha256 = property.Value.GetString();
                }
            }
        }

        public static void BindCompiledIdentity(DqixModelOptions options)
        {
            System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly();
            options.CompiledIdentity["assembly.module"] = entry.ManifestModule.ModuleVersionId.ToString("N");
            options.CompiledIdentity["assembly.version"] = entry.GetName().Version.ToString();
            options.CompiledIdentity["assembly.runtime"] = Environment.Version.ToString();
        }

        /// <summary>
        /// Binds the sealed font-mask package the same way the launcher does: the pin comes from the
        /// prepared checkpoint, never from a seal inside the package. The manifest, the stage receipt
        /// and the pinned manifest hash must all agree, or nothing is bound.
        /// </summary>
        static DqixFontLibrary BindFonts(string dataWorkspace, DqixViewerLibrary library, Dictionary<string, object> checkpoint, string romSha256, CancellationToken token, Action<string> progress)
        {
            object packages;
            if (checkpoint == null || !checkpoint.TryGetValue("ResourcePackages", out packages)) return null;
            Dictionary<string, object> binding = packages as Dictionary<string, object>;
            if (binding == null) throw new InvalidDataException("The checkpoint resource packages are not an object.");
            string kind = Text(binding, "Kind");
            string boundRom = Text(binding, "RomSHA256");
            if (!String.IsNullOrEmpty(kind) && kind != "dqix-rom-resource-packages")
                throw new InvalidDataException("Unsupported resource package binding kind: " + kind);
            if (!String.IsNullOrEmpty(romSha256) && !String.Equals(romSha256, boundRom, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The resource packages were bound to a different ROM.");
            object listed;
            if (!binding.TryGetValue("Packages", out listed)) return null;
            Dictionary<string, object> fonts = null;
            foreach (object item in AsList(listed))
            {
                Dictionary<string, object> entry = item as Dictionary<string, object>;
                if (entry != null && Text(entry, "Kind") == "fonts") { fonts = entry; break; }
            }
            if (fonts == null) return null;
            string directory = Text(fonts, "Directory") ?? "FONT_MASK_LIBRARY";
            if (directory != "FONT_MASK_LIBRARY") throw new InvalidDataException("Invalid font package directory.");
            string pin = Text(fonts, "ManifestSHA256"), receiptHash = Text(fonts, "ReceiptSHA256"), receiptName = Text(fonts, "Receipt") ?? "stage-fonts.json";
            if (String.IsNullOrEmpty(pin) || !System.Text.RegularExpressions.Regex.IsMatch(pin, "^[a-fA-F0-9]{64}$"))
                throw new InvalidDataException("The checkpoint does not pin the font manifest.");
            if (String.IsNullOrEmpty(receiptHash) || !System.Text.RegularExpressions.Regex.IsMatch(receiptHash, "^[a-fA-F0-9]{64}$"))
                throw new InvalidDataException("The checkpoint does not pin the font stage receipt.");
            if (Path.GetFileName(receiptName) != receiptName) throw new InvalidDataException("Invalid font stage receipt name.");
            token.ThrowIfCancellationRequested();
            progress("Binding the sealed font package");
            string receiptPath = Path.Combine(dataWorkspace, receiptName);
            if (!File.Exists(receiptPath)) throw new FileNotFoundException("The font stage receipt named by the checkpoint is missing.", receiptPath);
            if (!String.Equals(Identity(receiptPath).SHA256, receiptHash.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The font stage receipt differs from its checkpoint pin.");
            string package = Path.Combine(dataWorkspace, "FONT_MASK_LIBRARY");
            string manifest = Path.Combine(package, "manifest.json");
            if (!File.Exists(manifest)) throw new FileNotFoundException("The font package manifest named by the checkpoint is missing.", manifest);
            if (!String.Equals(Identity(manifest).SHA256, pin.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The font manifest differs from its checkpoint pin.");
            if (File.Exists(Path.Combine(package, "INCOMPLETE.txt"))) throw new InvalidDataException("The font package is incomplete.");
            // The library re-verifies the manifest it was handed and every entry it exposes; the pin
            // above is what makes that verification independent of the package itself.
            return new DqixFontLibrary(dataWorkspace, library, pin.ToUpperInvariant());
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
