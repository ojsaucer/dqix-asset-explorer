using System;
using System.Collections.Generic;

namespace Dqix.Preparation
{
    /// <summary>
    /// The PowerShell sources the release no longer ships or reads. Their names stay in the recorded
    /// identity with one fixed value, so a build prepared before they were dropped keeps the same data
    /// fingerprint, application fingerprint and stage keys, and still verifies. Their bytes are never
    /// hashed, so editing or deleting a script cannot change a build.
    /// </summary>
    public static class LegacySources
    {
        /// <summary>What every retired name records in place of a file hash.</summary>
        public const string RecordedValue = "legacy-script-not-shipped";

        /// <summary>Scripts only the application used, in release-manifest order.</summary>
        public static readonly string[] Application = new string[]
        {
            "Build-DqixRelease.ps1",
            "Start-DqixTextureViewer.ps1",
            "Initialize-DqixViewerStartup.ps1",
            "Prepare-DqixWorkspace.ps1",
            "Invoke-DqixRomPreparation.ps1",
            "DqixDiagnostics.ps1",
            "DqixPortableProject.ps1",
            "DqixDecompReference.ps1",
            "DqixResearchStore.ps1",
            "DqixMonsterRelationshipProvider.ps1",
            "DqixBrowserShellModel.ps1",
            "DqixPreparationCache.ps1",
            "DqixResearchWorkflow.ps1",
            "Open-DqixResearchWindow.ps1",
            "Repair-DqixPreparedWorkspace.ps1",
            "Clear-DqixPreparationBuilds.ps1",
            "Open-DqixSourceRepair.ps1",
            "Get-DqixMonsterNamingPilot.ps1",
            "DqixCitationCheck.ps1",
        };

        /// <summary>The registry file every stage used to declare as its dependency.</summary>
        public const string DeclaredRegistry = "DqixPreparationStages.ps1";

        static readonly Dictionary<string, string[]> PerStage = CreateStageMap();

        static Dictionary<string, string[]> CreateStageMap()
        {
            Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.Ordinal);
            map["extraction"] = new string[] { DeclaredRegistry, "Extract-DqixRom.ps1" };
            map["fonts"] = new string[] { DeclaredRegistry, "Export-DqixFontMasks.ps1", "DqixFileSafety.ps1", "Initialize-DqixSymbolsHelpers.ps1" };
            map["symbols"] = new string[] { DeclaredRegistry, "Export-DqixRomSymbols.ps1", "Initialize-DqixSymbolsHelpers.ps1" };
            map["textures"] = new string[] { DeclaredRegistry, "Export-DqixTextures.ps1", "Verify-DqixDependencies.ps1", "Extract-DqixRom.ps1" };
            map["2d"] = new string[] { DeclaredRegistry, "Export-Dqix2D.ps1" };
            map["maps"] = new string[] { DeclaredRegistry, "Export-DqixMapSources.ps1", "DqixWorkspace.ps1", "DqixFileSafety.ps1" };
            map["candidates"] = new string[] { DeclaredRegistry, "Get-DqixTextureCandidates.ps1", "DqixGraphicsAdmission.ps1" };
            map["context"] = new string[] { DeclaredRegistry, "Set-DqixCandidateContext.ps1" };
            map["metadata"] = new string[] { DeclaredRegistry, "Add-DqixReplacementMetadata.ps1", "Add-DqixVerifiedRawMetadata.ps1" };
            map["library"] = new string[] { DeclaredRegistry, "Build-DqixTextureLibrary.ps1", "DqixCatalogIntegrity.ps1", "DqixGraphicsAdmission.ps1" };
            map["checkpoint"] = new string[] { DeclaredRegistry, "New-DqixRomCheckpoint.ps1", "DqixCatalogIntegrity.ps1", "DqixFileSafety.ps1", "DqixResourcePackages.ps1" };
            return map;
        }

        /// <summary>Every retired name, once, in a stable order.</summary>
        public static readonly string[] All = CreateAll();

        static string[] CreateAll()
        {
            List<string> names = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] stage in PerStage.Values)
                foreach (string name in stage) if (seen.Add(name)) names.Add(name);
            foreach (string name in Application) if (seen.Add(name)) names.Add(name);
            return names.ToArray();
        }

        /// <summary>The retired scripts one stage used to declare as its own dependencies.</summary>
        public static string[] ForStage(string stage)
        {
            string[] names;
            return PerStage.TryGetValue(stage, out names) ? names : new string[0];
        }
    }
}
