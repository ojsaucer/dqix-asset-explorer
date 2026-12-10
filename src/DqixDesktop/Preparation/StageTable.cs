using System;
using System.Collections.Generic;

namespace Dqix.Preparation
{
    /// <summary>One preparation stage: where it writes, what it reads, what can change it.</summary>
    public sealed class StageDefinition
    {
        public string Name;
        public string Directory;
        public string[] Upstream;
        public string[] Files;
    }

    /// <summary>
    /// The stage table, copied from Get-DqixPreparationRegistry in DqixPreparationStages.ps1.
    /// Same names, same order, same output folders, same declared dependencies. The PowerShell sources
    /// the release no longer ships are not listed here: LegacySources records their names in the
    /// identity, so the stage keys of an existing build do not change.
    /// </summary>
    public static class StageTable
    {
        public static StageDefinition[] All()
        {
            return new StageDefinition[]
            {
                Stage("extraction", "UNPACKED", new string[0],
                    "DqixRomImport.cs"),
                Stage("fonts", "FONT_MASK_LIBRARY", Up("extraction"),
                    "DqixFontMaskExtractor.cs", "DqixFonts.cs"),
                Stage("symbols", "SYMBOL_LIBRARY_ROM", Up("extraction"),
                    "DqixRomSymbolExtractor.cs", "DqixSymbols.cs", "DqixGraphics.cs",
                    "DqixAssetContainers.cs", "DqixGpcVerifier.cs", "DqixGp2Extractor.cs",
                    "DqixLzDecompressor.cs", "DqixArchiveExtraction.cs"),
                Stage("textures", "TEXTURE_EXPORT", Up("extraction"),
                    "DqixRomImport.cs", "DqixArchiveExtraction.cs", "DqixAssetContainers.cs",
                    "DqixGpcVerifier.cs", "DqixGp2Extractor.cs", "DqixLzDecompressor.cs"),
                Stage("2d", "TEXTURE_2D", Up("textures"),
                    "DqixGraphics.cs"),
                Stage("maps", "TEXTURE_MAPS", Up("2d")),
                Stage("candidates", "TEXTURE_CANDIDATES", Up("2d"),
                    "DqixGraphics.cs", "DqixTextureEvidence.cs",
                    "dqix-sprite-layout-evidence.json"),
                Stage("context", "TEXTURE_CONTEXT", Up("candidates"),
                    "dqix-context-rules.json", "dqix-language-evidence.json"),
                Stage("metadata", "TEXTURE_METADATA", Up("textures", "2d", "context"),
                    "DqixAssetContainers.cs", "DqixGraphics.cs", "DqixTextureEvidence.cs",
                    "DqixRawMaterialContext.cs", "dqix-asset-links.json"),
                Stage("library", "TEXTURE_LIBRARY", Up("metadata", "maps"),
                    "DqixTextureCatalog.cs", "dqix-language-evidence.json",
                    "dqix-sprite-layout-evidence.json"),
                Stage("checkpoint", "checkpoint", Up("library", "fonts", "symbols"),
                    "DqixGraphics.cs", "DqixTextureCatalog.cs", "DqixPreparationFiles.cs"),
            };
        }

        /// <summary>Stage names that this build can produce in C#. The rest still need their script.</summary>
        public static readonly string[] Implemented = new string[] { "extraction", "fonts", "symbols", "textures", "2d", "maps", "candidates", "context", "metadata", "library", "checkpoint" };

        public static bool IsImplemented(string stage)
        {
            foreach (string name in Implemented) if (name == stage) return true;
            return false;
        }

        static string[] Up(params string[] names) { return names; }

        static StageDefinition Stage(string name, string directory, string[] upstream, params string[] files)
        {
            return new StageDefinition { Name = name, Directory = directory, Upstream = upstream, Files = files };
        }
    }
}
