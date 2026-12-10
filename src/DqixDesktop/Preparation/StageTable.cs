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
    /// Same names, same order, same output folders, same declared dependencies.
    /// </summary>
    public static class StageTable
    {
        /// <summary>The registry file every stage depends on, as the script declares it.</summary>
        public const string DeclaredRegistry = "DqixPreparationStages.ps1";

        public static StageDefinition[] All()
        {
            return new StageDefinition[]
            {
                Stage("extraction", "UNPACKED", new string[0],
                    "Extract-DqixRom.ps1", "DqixRomImport.cs"),
                Stage("fonts", "FONT_MASK_LIBRARY", Up("extraction"),
                    "Export-DqixFontMasks.ps1", "DqixFileSafety.ps1", "Initialize-DqixSymbolsHelpers.ps1",
                    "DqixFontMaskExtractor.cs", "DqixFonts.cs"),
                Stage("symbols", "SYMBOL_LIBRARY_ROM", Up("extraction"),
                    "Export-DqixRomSymbols.ps1", "Initialize-DqixSymbolsHelpers.ps1",
                    "DqixRomSymbolExtractor.cs", "DqixSymbols.cs", "DqixGraphics.cs",
                    "DqixAssetContainers.cs", "DqixGpcVerifier.cs", "DqixGp2Extractor.cs",
                    "DqixLzDecompressor.cs", "DqixArchiveExtraction.cs"),
                Stage("textures", "TEXTURE_EXPORT", Up("extraction"),
                    "Export-DqixTextures.ps1", "Verify-DqixDependencies.ps1", "Extract-DqixRom.ps1",
                    "DqixRomImport.cs", "DqixArchiveExtraction.cs", "DqixAssetContainers.cs",
                    "DqixGpcVerifier.cs", "DqixGp2Extractor.cs", "DqixLzDecompressor.cs"),
                Stage("2d", "TEXTURE_2D", Up("textures"),
                    "Export-Dqix2D.ps1", "DqixGraphics.cs"),
                Stage("maps", "TEXTURE_MAPS", Up("2d"),
                    "Export-DqixMapSources.ps1", "DqixWorkspace.ps1", "DqixFileSafety.ps1"),
                Stage("candidates", "TEXTURE_CANDIDATES", Up("2d"),
                    "Get-DqixTextureCandidates.ps1", "DqixGraphics.cs", "DqixGraphicsAdmission.ps1",
                    "DqixTextureEvidence.cs", "DqixWorkspace.ps1", "dqix-sprite-layout-evidence.json"),
                Stage("context", "TEXTURE_CONTEXT", Up("candidates"),
                    "Set-DqixCandidateContext.ps1", "dqix-context-rules.json", "dqix-language-evidence.json"),
                Stage("metadata", "TEXTURE_METADATA", Up("textures", "2d", "context"),
                    "Add-DqixReplacementMetadata.ps1", "Add-DqixVerifiedRawMetadata.ps1",
                    "DqixAssetContainers.cs", "DqixGraphics.cs", "DqixTextureEvidence.cs",
                    "DqixRawMaterialContext.cs", "dqix-asset-links.json"),
                Stage("library", "TEXTURE_LIBRARY", Up("metadata", "maps"),
                    "Build-DqixTextureLibrary.ps1", "DqixTextureCatalog.cs", "DqixCatalogIntegrity.ps1",
                    "DqixGraphicsAdmission.ps1", "dqix-language-evidence.json",
                    "dqix-sprite-layout-evidence.json"),
                Stage("checkpoint", "checkpoint", Up("library", "fonts", "symbols"),
                    "New-DqixRomCheckpoint.ps1", "DqixCatalogIntegrity.ps1", "DqixFileSafety.ps1",
                    "DqixGraphics.cs", "DqixTextureCatalog.cs", "DqixResourcePackages.ps1",
                    "DqixWorkspace.ps1", "DqixPreparationFiles.cs"),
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
            List<string> all = new List<string>();
            all.Add(DeclaredRegistry);
            all.AddRange(files);
            return new StageDefinition { Name = name, Directory = directory, Upstream = upstream, Files = all.ToArray() };
        }
    }
}
