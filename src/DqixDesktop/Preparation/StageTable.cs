using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Dqix.Preparation
{
    /// <summary>One preparation stage: where it writes, what it reads, what can change it.</summary>
    public sealed class StageDefinition
    {
        public string Name;
        public string Directory;
        public string[] Upstream;
        public string[] Files;
        /// <summary>
        /// The C# file that produces this stage's bytes, under src\DqixDesktop\Preparation. It is a
        /// declared dependency of the stage, so changing a stage body changes that stage's key and no
        /// other. The names are the same in the source tree and in a shipped build's manifest.
        /// </summary>
        public string[] Bodies;
        /// <summary>The development preparation scripts that produce this stage in the PowerShell path.</summary>
        public string[] Scripts;
        /// <summary>External tools the stage runs; the candidates stage pins apicula.exe.</summary>
        public string[] Tools;
    }

    /// <summary>
    /// The one authoritative stage table, read from dqix-preparation-stages.json by both this C#
    /// pipeline and the PowerShell registry. Same names, same order, same output folders, same
    /// declared dependencies. A shipped build carries the JSON inside itself.
    /// </summary>
    public static class StageTable
    {
        /// <summary>Where the checkpoint stage writes its checkpoint and catalog manifests.</summary>
        public const string CheckpointDirectory = "checkpoint";

        const string FileName = "dqix-preparation-stages.json";
        const string ResourceName = "DQIXAssetExplorer.Contract.dqix-preparation-stages.json";
        static StageDefinition[] cached;

        public static StageDefinition[] All()
        {
            if (cached != null) return Clone(cached);
            string text = Dqix.Working.DqixBundledSources.ReadText(ResourceName);
            string origin = "the embedded stage table";
            if (String.IsNullOrEmpty(text))
            {
                string file = FindFile();
                if (file == null) throw new FileNotFoundException("The shared preparation stage table is missing: " + FileName);
                text = File.ReadAllText(file);
                origin = file;
            }
            Dictionary<string, object> root = new Dqix.Data.DqixJsonSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("The shared preparation stage table is not a JSON object: " + origin);
            object version;
            if (!root.TryGetValue("SchemaVersion", out version) || Convert.ToInt32(version, CultureInfo.InvariantCulture) != 1)
                throw new InvalidDataException("Unsupported preparation stage table schema: " + origin);
            object stagesValue;
            if (!root.TryGetValue("Stages", out stagesValue) || stagesValue == null || stagesValue is string)
                throw new InvalidDataException("The preparation stage table names no stages: " + origin);
            List<StageDefinition> stages = new List<StageDefinition>();
            System.Collections.IEnumerable items = stagesValue as System.Collections.IEnumerable;
            if (items != null)
            {
                foreach (object item in items)
                {
                    Dictionary<string, object> row = item as Dictionary<string, object>;
                    if (row == null) continue;
                    StageDefinition stage = new StageDefinition
                    {
                        Name = Text(row, "Name"),
                        Directory = Text(row, "Directory"),
                        Upstream = List(row, "Upstream"),
                        Files = List(row, "Files"),
                        Bodies = List(row, "Bodies"),
                        Scripts = List(row, "Scripts"),
                        Tools = List(row, "Tools")
                    };
                    if (String.IsNullOrEmpty(stage.Name) || String.IsNullOrEmpty(stage.Directory))
                        throw new InvalidDataException("The preparation stage table has an unnamed stage.");
                    foreach (string upstream in stage.Upstream)
                        if (upstream == stage.Name) throw new InvalidDataException("The preparation stage table makes a stage its own upstream: " + stage.Name);
                    stages.Add(stage);
                }
            }
            StageDefinition[] result = stages.ToArray();
            if (result.Length == 0) throw new InvalidDataException("The preparation stage table names no stages: " + origin);
            cached = result;
            return Clone(cached);
        }

        static StageDefinition[] Clone(StageDefinition[] stages)
        {
            StageDefinition[] copy = new StageDefinition[stages.Length];
            for (int i = 0; i < stages.Length; i++)
            {
                StageDefinition s = stages[i];
                copy[i] = new StageDefinition
                {
                    Name = s.Name, Directory = s.Directory,
                    Upstream = (string[])s.Upstream.Clone(), Files = (string[])s.Files.Clone(),
                    Bodies = (string[])s.Bodies.Clone(), Scripts = (string[])s.Scripts.Clone(), Tools = (string[])s.Tools.Clone()
                };
            }
            return copy;
        }

        static string FindFile()
        {
            string beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", FileName);
            if (File.Exists(beside)) return beside;
            beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
            if (File.Exists(beside)) return beside;
            string current = Environment.CurrentDirectory;
            for (int depth = 0; depth < 8 && !String.IsNullOrEmpty(current); depth++)
            {
                string file = Path.Combine(current, "data", FileName);
                if (File.Exists(file)) return file;
                file = Path.Combine(current, FileName);
                if (File.Exists(file)) return file;
                DirectoryInfo parent = Directory.GetParent(current);
                current = parent == null ? null : parent.FullName;
            }
            return null;
        }

        /// <summary>
        /// The stage bodies, named as they are recorded in an identity: relative to the source root, so
        /// the source tree and a shipped build's manifest use one name for one file.
        /// </summary>
        public static string[] Bodies(params string[] names)
        {
            string[] recorded = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                recorded[i] = Path.Combine("src", "DqixDesktop", "Preparation", names[i]).Replace('\\', '/');
            return recorded;
        }

        /// <summary>Stage names that this build can produce in C#.</summary>
        public static readonly string[] Implemented = new string[]
        {
            "extraction", "fonts", "symbols", "textures", "2d", "maps", "recovery", "candidates",
            "context", "metadata", "library", "checkpoint", "inventory", "semantic-index", "equipment-index"
        };

        public static bool IsImplemented(string stage)
        {
            foreach (string name in Implemented) if (name == stage) return true;
            return false;
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static string[] List(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null || value is string) return new string[0];
            System.Collections.IEnumerable items = value as System.Collections.IEnumerable;
            if (items == null) return new string[0];
            List<string> list = new List<string>();
            foreach (object item in items)
            {
                string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                if (!String.IsNullOrEmpty(text)) list.Add(text);
            }
            return list.ToArray();
        }
    }
}
