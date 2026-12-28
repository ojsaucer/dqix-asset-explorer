using System;
using System.IO;

namespace Dqix.Working
{
    /// <summary>
    /// The preparation data and the helper sources a published single file carries inside itself.
    /// A user who downloads one exe has no source tree, so the three reviewed data files the preparation
    /// stages read and the nine helper sources the model and map code binds must come out of the exe.
    /// The first run writes them into <c>&lt;workspace&gt;\Runtime\contract</c> and
    /// <c>&lt;workspace&gt;\Runtime\code</c>, and every read asks the source tree first, then those
    /// folders. Nothing here reads the system TEMP folder or the current directory.
    /// </summary>
    public static class DqixBundledSources
    {
        public const string ContractResourcePrefix = "DQIXAssetExplorer.Contract.";
        public const string CodeResourcePrefix = "DQIXAssetExplorer.Code.";

        /// <summary>The reviewed data files the preparation stages read. Names as the stages know them.</summary>
        public static readonly string[] ContractFiles = new string[]
        {
            "dqix-context-rules.json",
            "dqix-language-evidence.json",
            "dqix-sprite-layout-evidence.json"
        };

        /// <summary>
        /// The loose helper sources the area and model code bind by hash. They are compiled into this
        /// build; the copy here is what a shipped executable can hash, so the same code identity rule
        /// works with no source tree beside it.
        /// </summary>
        public static readonly string[] CodeFiles = new string[]
        {
            "DqixAreaScenes.cs", "DqixMapGeometryExport.cs", "DqixExportRules.cs", "DqixModelResources.cs",
            "DqixModelGeometry.cs", "DqixModelRaster.cs", "DqixThumbnailIdentity.cs", "DqixThumbnailGenerator.cs",
            "DqixAssetContainers.cs", "DqixGpcVerifier.cs",
            "DqixRawMaterialContext.cs"
        };

        static string contractFolder, codeFolder;

        /// <summary>Where the embedded contract files were written, or null when this build carries none.</summary>
        public static string ContractFolder { get { return contractFolder; } }

        /// <summary>Where the embedded helper sources were written, or null when this build carries none.</summary>
        public static string CodeFolder { get { return codeFolder; } }

        /// <summary>
        /// Writes the embedded files into the workspace Runtime folders. A file that is already there with
        /// the shipped bytes is left alone, so this runs on every start and writes nothing in the normal
        /// case. A source-tree build carries no embedded copy and this does nothing.
        /// </summary>
        public static void Materialize(string workspaceRoot)
        {
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return;
            string runtime = Path.Combine(Path.GetFullPath(workspaceRoot), DqixRuntimeLayout.RuntimeFolderName);
            contractFolder = Extract(Path.Combine(runtime, "contract"), ContractResourcePrefix, ContractFiles);
            codeFolder = Extract(Path.Combine(runtime, "code"), CodeResourcePrefix, CodeFiles);
        }

        /// <summary>The contract file the stages read: beside the source root first, then the workspace copy.</summary>
        public static string ContractFile(string sourceRoot, string name)
        {
            return Resolve(sourceRoot, contractFolder, name, "contract data");
        }

        /// <summary>The helper source the model code binds: beside the build first, then the workspace copy.</summary>
        public static string CodeFile(string codeDirectory, string name)
        {
            return Resolve(codeDirectory, codeFolder, name, "helper source");
        }

        /// <summary>The contract file, or null when neither place holds it.</summary>
        public static string TryContractFile(string sourceRoot, string name)
        {
            return Try(sourceRoot, contractFolder, name);
        }

        /// <summary>The helper source, or null when neither place holds it.</summary>
        public static string TryCodeFile(string codeDirectory, string name)
        {
            return Try(codeDirectory, codeFolder, name);
        }

        static string Try(string first, string second, string name)
        {
            try { return Resolve(first, second, name, "bundled file"); }
            catch (FileNotFoundException) { return null; }
        }

        static string Resolve(string first, string second, string name, string kind)
        {
            string beside = null;
            if (!String.IsNullOrEmpty(first))
            {
                string moved = Path.Combine(first, "data", name);
                if (File.Exists(moved)) beside = moved;
                else
                {
                    string legacy = Path.Combine(first, name);
                    if (File.Exists(legacy)) beside = legacy;
                    else
                    {
                        string desktop = Path.Combine(first, "src", "DqixDesktop");
                        if (Directory.Exists(desktop) && name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] found = Directory.GetFiles(desktop, name, SearchOption.AllDirectories);
                            foreach (string candidate in found)
                            {
                                string relative = candidate.Substring(desktop.Length + 1).Replace('\\', '/');
                                if (relative.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                                    || relative.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 || relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)) continue;
                                beside = candidate;
                                break;
                            }
                        }
                    }
                }
                if (beside == null) beside = Path.Combine(first, name);
            }
            if (beside != null && File.Exists(beside)) return beside;
            string extracted = String.IsNullOrEmpty(second) ? null : Path.Combine(second, name);
            if (extracted != null && File.Exists(extracted)) return extracted;
            throw new FileNotFoundException("The " + kind + " is missing: " + name
                + ". Looked beside the build (" + (beside ?? "no folder") + ") and in the workspace Runtime folder ("
                + (extracted ?? "nothing was written") + ").", beside ?? name);
        }

        /// <summary>True when this build carries the named resource.</summary>
        public static bool Has(string resourceName)
        {
            return Read(resourceName) != null;
        }

        /// <summary>The bytes of one embedded file, or null when this build does not carry it.</summary>
        public static byte[] Read(string resourceName)
        {
            System.Reflection.Assembly assembly = System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly();
            using (Stream embedded = assembly.GetManifestResourceStream(resourceName))
            {
                if (embedded == null) return null;
                using (MemoryStream copy = new MemoryStream())
                {
                    embedded.CopyTo(copy);
                    return copy.ToArray();
                }
            }
        }

        /// <summary>The text of one embedded file, or null. The manifest fallback reads through here.</summary>
        public static string ReadText(string resourceName)
        {
            byte[] bytes = Read(resourceName);
            if (bytes == null) return null;
            using (StreamReader reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        /// <summary>Writes one folder of embedded files and returns it, or null when the build carries none.</summary>
        static string Extract(string folder, string prefix, string[] names)
        {
            int written = 0;
            string target = null;
            foreach (string name in names)
            {
                byte[] bytes = Read(prefix + name);
                if (bytes == null) continue;
                target = folder;
                try
                {
                    string file = Path.Combine(folder, name);
                    if (File.Exists(file) && Same(file, bytes)) continue;
                    Directory.CreateDirectory(folder);
                    string part = file + ".part";
                    File.WriteAllBytes(part, bytes);
                    if (File.Exists(file)) File.Delete(file);
                    File.Move(part, file);
                    written++;
                }
                catch (IOException error)
                {
                    throw new IOException("The workspace Runtime folder cannot be written: " + folder
                        + ". Choose a workspace you can write to. Detail: " + error.Message);
                }
                catch (UnauthorizedAccessException error)
                {
                    throw new IOException("The workspace Runtime folder cannot be written: " + folder
                        + ". Choose a workspace you can write to. Detail: " + error.Message);
                }
            }
            if (target == null) return null;
            if (written == 0) return target;
            return target;
        }

        static bool Same(string path, byte[] bytes)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (info.Length != bytes.Length) return false;
                byte[] existing = File.ReadAllBytes(path);
                if (existing.Length != bytes.Length) return false;
                for (int index = 0; index < bytes.Length; index++) if (existing[index] != bytes[index]) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
