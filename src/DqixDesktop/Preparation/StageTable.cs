using System;
using System.Collections.Generic;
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
    }

    /// <summary>
    /// The stage table, copied from Get-DqixPreparationRegistry in DqixPreparationStages.ps1.
    /// Same names, same order, same output folders, same declared dependencies. The PowerShell sources
    /// the release no longer ships are not listed here: LegacySources records their names in the
    /// identity, so the stage keys of an existing build do not change.
    /// </summary>
    public static class StageTable
    {
        /// <summary>Where the checkpoint stage writes its checkpoint and catalog manifests.</summary>
        public const string CheckpointDirectory = "checkpoint";

        public static StageDefinition[] All()
        {
            return new StageDefinition[]
            {
                Stage("extraction", "UNPACKED", new string[0], Bodies("PrepareService.cs"),
                    "DqixRomImport.cs"),
                Stage("fonts", "FONT_MASK_LIBRARY", Up("extraction"), Bodies("ResourceStages.cs"),
                    "DqixFontMaskExtractor.cs", "DqixFonts.cs"),
                Stage("symbols", "SYMBOL_LIBRARY_ROM", Up("extraction"), Bodies("ResourceStages.cs"),
                    "DqixRomSymbolExtractor.cs", "DqixSymbols.cs", "DqixGraphics.cs",
                    "DqixAssetContainers.cs", "DqixGpcVerifier.cs", "DqixNarc.cs", "DqixGp2Extractor.cs",
                    "DqixLzDecompressor.cs", "DqixArchiveExtraction.cs"),
                Stage("textures", "TEXTURE_EXPORT", Up("extraction"), Bodies("TextureStage.cs"),
                    "DqixRomImport.cs", "DqixArchiveExtraction.cs", "DqixAssetContainers.cs",
                    "DqixGpcVerifier.cs", "DqixNarc.cs", "DqixGp2Extractor.cs", "DqixLzDecompressor.cs"),
                Stage("2d", "TEXTURE_2D", Up("textures"), Bodies("TwoDStage.cs"),
                    "DqixGraphics.cs"),
                StageFiles("maps", "TEXTURE_MAPS", Up("2d"), Bodies("MapStage.cs")),
                Stage("candidates", "TEXTURE_CANDIDATES", Up("2d"), Bodies("CandidateStage.cs", "CandidateNitro.cs"),
                    "DqixGraphics.cs", "DqixTextureEvidence.cs",
                    "dqix-sprite-layout-evidence.json"),
                Stage("context", "TEXTURE_CONTEXT", Up("candidates"), Bodies("ContextStage.cs"),
                    "dqix-context-rules.json", "dqix-language-evidence.json"),
                Stage("metadata", "TEXTURE_METADATA", Up("textures", "2d", "context"), Bodies("MetadataStage.cs"),
                    "DqixAssetContainers.cs", "DqixGraphics.cs", "DqixTextureEvidence.cs",
                    "DqixRawMaterialContext.cs", "dqix-asset-links.json"),
                Stage("library", "TEXTURE_LIBRARY", Up("metadata", "maps"), Bodies("LibraryStage.cs", "LibraryText.cs"),
                    "DqixTextureCatalog.cs", "dqix-language-evidence.json",
                    "dqix-sprite-layout-evidence.json"),
                Stage("checkpoint", CheckpointDirectory, Up("library", "fonts", "symbols"), Bodies("CheckpointStage.cs"),
                    "DqixGraphics.cs", "DqixTextureCatalog.cs", "DqixPreparationFiles.cs"),
                Stage("inventory", "UNIVERSAL_INVENTORY", Up("extraction"), Bodies("InventoryStage.cs"),
                    "DqixUniversalInventory.cs", "DqixCensusRules.cs", "DqixRomImport.cs", "DqixLzDecompressor.cs",
                    "DqixNarc.cs", "DqixGpcVerifier.cs", "DqixGraphics.cs", "DqixAssetContainers.cs", "DqixGp2Extractor.cs"),
            };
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

        /// <summary>Stage names that this build can produce in C#. The rest still need their script.</summary>
        public static readonly string[] Implemented = new string[] { "extraction", "fonts", "symbols", "textures", "2d", "maps", "candidates", "context", "metadata", "library", "checkpoint", "inventory" };

        public static bool IsImplemented(string stage)
        {
            foreach (string name in Implemented) if (name == stage) return true;
            return false;
        }

        static string[] Up(params string[] names) { return names; }

        static StageDefinition Stage(string name, string directory, string[] upstream, string[] bodies, params string[] files)
        {
            return new StageDefinition { Name = name, Directory = directory, Upstream = upstream, Files = files, Bodies = bodies };
        }

        /// <summary>A stage whose only files are its body: the shape a stage with no root dependency has.</summary>
        static StageDefinition StageFiles(string name, string directory, string[] upstream, string[] bodies)
        {
            return new StageDefinition { Name = name, Directory = directory, Upstream = upstream, Files = new string[0], Bodies = bodies };
        }
    }
}
