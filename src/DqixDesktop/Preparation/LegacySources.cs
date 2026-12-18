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

        /// <summary>
        /// Every retired name, once, in a stable order. The stage scripts are no longer retired:
        /// they are live inputs listed in the shared stage table and are hashed there.
        /// </summary>
        public static readonly string[] All = Application;

        /// <summary>No stage keeps an unhashed script dependency; stage scripts come from the stage table.</summary>
        public static string[] ForStage(string stage)
        {
            return new string[0];
        }
    }
}
