<#
.SYNOPSIS
Checks the first-start screen: workspace field, no automatic folder browser, and prepared workspace reuse.
.DESCRIPTION
Compiles the real RomPicker source with small stubs, constructs the form without showing it, and
checks the workspace field, its Browse action, the ROM field, the Prepare and Start actions, the
destination/protected-path refusals, and the startup source in Program.Open. No window is shown.
#>
[CmdletBinding()]
param([string]$CodeRoot = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if ([string]::IsNullOrWhiteSpace($CodeRoot)) { $CodeRoot = Split-Path -Parent $PSScriptRoot }
$CodeRoot = [IO.Path]::GetFullPath($CodeRoot)

$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
    Write-Host "PASS: $Message"
}

$run = Join-Path $env:TEMP ('dqix-start-screen-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run -Force | Out-Null
try {
    $sourceRoot = Join-Path $run 'program'
    $workspace = Join-Path $run 'workspace'
    $rom = Join-Path $run 'game.nds'
    New-Item -ItemType Directory -Path $sourceRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $workspace -Force | Out-Null
    [IO.File]::WriteAllBytes($rom, [byte[]](1, 2, 3))

    $stub = Join-Path $run 'StartScreenStubs.cs'
    $stubText = @'
using System;
using System.Collections.Generic;
using System.IO;
namespace Dqix.Preparation
{
    public sealed class DqixRomIdentity { public bool Supported; public string Reason; public string Title; public string GameCode; public long Bytes; public string SHA256; }
    public static class DqixRomImport
    {
        public static string ValidPath;
        public static DqixRomIdentity Read(string path)
        {
            if (!String.IsNullOrEmpty(ValidPath) && String.Equals(Path.GetFullPath(path), Path.GetFullPath(ValidPath), StringComparison.OrdinalIgnoreCase))
                return new DqixRomIdentity { Supported = true, Title = "Test ROM", GameCode = "TEST", Bytes = 1024 * 1024, SHA256 = new string('a', 64) };
            return new DqixRomIdentity { Supported = false, Reason = "not a supported ROM" };
        }
    }
    public sealed class StageOutcome { public string Name; public string Status; public double Milliseconds; public string Detail; }
    public sealed class PreparationRun { public string BuildDirectory; public bool Complete; public List<StageOutcome> Stages = new List<StageOutcome>(); }
    public static class PrepareService
    {
        public static PreparationRun Run(string sourceRoot, string romPath, string workspaceRoot, System.Threading.CancellationToken token, Action<string> progress)
        { throw new InvalidOperationException("Preparation is not started by this test."); }
    }
}
namespace Dqix.Working
{
    public static class DqixRuntimeLayout
    {
        public static string Configured;
        public static void Configure(string workspaceRoot) { Configured = Path.GetFullPath(workspaceRoot); }
    }
    public static class WorkspaceLocator
    {
        public static void AssertPreparationWorkspace(string workspace, string codeDirectory, string romPath)
        {
            if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("A workspace folder is required.");
            string full = Path.GetFullPath(workspace).TrimEnd('\\');
            string code = Path.GetFullPath(codeDirectory).TrimEnd('\\');
            if (String.Equals(full, code, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The data folder must not be the program folder.");
            if (!String.IsNullOrEmpty(romPath) && Path.GetFullPath(romPath).StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The ROM input must be outside the managed data workspace.");
        }
    }
    public static class CheckpointLocator
    {
        public sealed class Located { public string Checkpoint; }
        public static string PreparedWorkspace;
        public static Located Find(string workspace)
        {
            if (!String.IsNullOrEmpty(PreparedWorkspace) && String.Equals(Path.GetFullPath(workspace), Path.GetFullPath(PreparedWorkspace), StringComparison.OrdinalIgnoreCase))
                return new Located { Checkpoint = Path.Combine(workspace, "checkpoint", "viewer-checkpoint.json") };
            return null;
        }
    }
}
'@
    [IO.File]::WriteAllText($stub, $stubText, (New-Object Text.UTF8Encoding($false)))
    $romPicker = Join-Path $CodeRoot 'src\DqixDesktop\Preparation\RomPicker.cs'
    Add-Type -Path @($romPicker, $stub) -ReferencedAssemblies @('System.Windows.Forms', 'System.Drawing', 'System.Core')
    [Dqix.Preparation.DqixRomImport]::ValidPath = $rom

    function Find-Control($root, [string]$name) {
        $found = $root.Controls.Find($name, $true)
        if ($found.Length -eq 0) { return $null }
        return $found[0]
    }

    # 1. Empty workspace: field present, no picker opened, actions disabled.
    $empty = New-Object Dqix.Preparation.RomPicker($sourceRoot, '')
    try {
        $wsBox = Find-Control $empty 'WorkspacePathBox'
        $wsBrowse = Find-Control $empty 'WorkspaceBrowse'
        $romBox = Find-Control $empty 'RomPathBox'
        $prepare = Find-Control $empty 'Prepare'
        $start = Find-Control $empty 'StartWorkspace'
        Assert ($null -ne $wsBox -and $wsBox.AccessibleName -eq 'Workspace path') 'start screen has a workspace path field'
        Assert ($null -ne $wsBrowse -and $wsBrowse.Text -eq 'Browse...') 'workspace field has its own Browse action'
        Assert ($null -ne $romBox -and $romBox.AccessibleName -eq 'ROM path') 'start screen keeps the ROM path field'
        Assert ($wsBox.Text -eq '' -and $empty.WorkspacePath -eq '') 'empty first start shows an empty workspace field and opens no folder browser'
        Assert (-not $prepare.Enabled -and -not $start.Enabled) 'Prepare and Start are disabled until a workspace and ROM or prepared workspace are chosen'
    } finally { $empty.Dispose() }

    # 2. Chosen workspace path displayed; ROM enables Prepare; protected paths are refused.
    $picker = New-Object Dqix.Preparation.RomPicker($sourceRoot, $workspace)
    try {
        $wsBox = Find-Control $picker 'WorkspacePathBox'
        $romBox = Find-Control $picker 'RomPathBox'
        $prepare = Find-Control $picker 'Prepare'
        $intro = Find-Control $picker 'Introduction'
        $start = Find-Control $picker 'StartWorkspace'
        $picker.CreateControl()
        $picker.PerformLayout()
        Assert ($wsBox.Text -eq $workspace -and $picker.WorkspacePath -eq $workspace) 'workspace field displays the chosen workspace path'
        Assert (-not $start.Enabled) 'Start stays disabled when the workspace has no prepared checkpoint'
        $romBox.Text = $rom
        Assert ($prepare.Enabled) 'Prepare turns on when a supported ROM and a valid workspace are chosen'
        Assert ($null -ne $intro -and !$intro.AutoSize -and $intro.Dock -eq [Windows.Forms.DockStyle]::Top -and $intro.Width -le $picker.ClientSize.Width) 'the first-run introduction wraps inside the dialog width'
        $scaledFont = New-Object Drawing.Font($intro.Font.FontFamily, [single]($intro.Font.SizeInPoints * 1.5), $intro.Font.Style, [Drawing.GraphicsUnit]::Point)
        try {
            $measureWidth = [Math]::Max(1, $intro.ClientSize.Width - $intro.Padding.Horizontal)
            $measured = [Windows.Forms.TextRenderer]::MeasureText($intro.Text, $scaledFont, [Drawing.Size]::new($measureWidth, 1000), ([Windows.Forms.TextFormatFlags]::WordBreak -bor [Windows.Forms.TextFormatFlags]::NoPadding))
            $availableHeight = $intro.ClientSize.Height - $intro.Padding.Vertical
            Assert ($measured.Width -le $measureWidth -and $measured.Height -le $availableHeight) ("the entire introduction fits at simulated 150% text scale (measured {0}x{1}, available {2}x{3})" -f $measured.Width,$measured.Height,$measureWidth,$availableHeight)
        } finally { $scaledFont.Dispose() }
        $romBox.Text = (Join-Path $run 'unsupported.nds')
        $status = Find-Control $picker 'Status'
        Assert (-not $prepare.Enabled -and $status.Text.Contains('not a supported ROM')) 'an unsupported ROM is refused with the plain validator reason before preparation starts'
        $romBox.Text = $rom
        $wsBox.Text = $sourceRoot
        Assert (-not $prepare.Enabled) 'a workspace that is the program folder is refused'
        $wsBox.Text = $workspace
        $romBox.Text = (Join-Path $workspace 'inside.nds')
        Assert (-not $prepare.Enabled) 'a ROM inside the workspace is refused'
    } finally { $picker.Dispose() }

    # 3. The preparation stage list receives live progress and updates the running row.
    $progressPicker = New-Object Dqix.Preparation.RomPicker($sourceRoot, $workspace)
    try {
        $stageList = Find-Control $progressPicker 'StageResults'
        $update = [Dqix.Preparation.RomPicker].GetMethod('UpdateStageProgress', [Reflection.BindingFlags]'NonPublic,Instance')
        $null = $update.Invoke($progressPicker, @('Preparing: extraction'))
        Assert ($stageList.Items.Count -eq 1 -and $stageList.Items[0] -eq 'extraction: running') 'the stage list adds a row when preparation starts a stage'
        $null = $update.Invoke($progressPicker, @('Completed stage: extraction (1.0s)'))
        Assert ($stageList.Items.Count -eq 1 -and $stageList.Items[0] -eq 'extraction: completed') 'the live stage row changes when preparation completes a stage'
        $null = $update.Invoke($progressPicker, @('Preparing: fonts'))
        Assert ($stageList.Items.Count -eq 2 -and $stageList.Items[1] -eq 'fonts: running') 'later stage progress appends to the visible stage list'
    } finally { $progressPicker.Dispose() }

    # 4. Prepared workspace reuse: Start enabled and returns the chosen workspace.
    [Dqix.Working.CheckpointLocator]::PreparedWorkspace = $workspace
    $prepared = New-Object Dqix.Preparation.RomPicker($sourceRoot, $workspace)
    try {
        $start = Find-Control $prepared 'StartWorkspace'
        Assert ($start.Enabled) 'Start turns on when the chosen workspace has a prepared checkpoint'
        $method = [Dqix.Preparation.RomPicker].GetMethod('StartPrepared', [Reflection.BindingFlags]'NonPublic,Instance')
        $null = $method.Invoke($prepared, @())
        Assert ($prepared.StartExisting -and $prepared.WorkspacePath -eq $workspace) 'Start returns the prepared workspace for reuse without preparing'
    } finally { $prepared.Dispose() }

    # 4. Startup source: prepared workspaces stay on the direct path; unavailable workspaces use the
    # same ROM picker and preparation service, then resolve the selected workspace again.
    $programText = [IO.File]::ReadAllText((Join-Path $CodeRoot 'src\DqixDesktop\Program.cs'))
    $openStart = $programText.IndexOf('static WorkspaceResolution Open(')
    $openEnd = $programText.IndexOf('static WorkspaceResolution ConfigureWorkspace(', $openStart)
    Assert ($openStart -ge 0 -and $openEnd -gt $openStart) 'Program.Open and ConfigureWorkspace are present'
    $openText = $programText.Substring($openStart, $openEnd - $openStart)
    Assert (-not $openText.Contains('FolderBrowserDialog') -and -not $openText.Contains('ShowDialog')) 'windowed startup does not open a folder browser by itself'
    Assert ($programText.Contains('new RomPicker(SourceRoot(args), "")')) 'first windowed start with no workspace shows the start screen'
    $pickerText = [IO.File]::ReadAllText($romPicker)
    Assert ($pickerText.Contains('workspaceBox.AccessibleName = "Workspace path"') -and $pickerText.Contains('void BrowseWorkspace()')) 'workspace field and its Browse action are in RomPicker'

    $avaloniaApp = [IO.File]::ReadAllText((Join-Path $CodeRoot 'src\DqixAvalonia\App.axaml.cs'))
    Assert ($avaloniaApp.Contains('if (!location.IsAvailable)') -and $avaloniaApp.Contains('new RomPicker(AppContext.BaseDirectory, suggestedWorkspace)')) 'Avalonia first run reuses the existing ROM and workspace picker only when no prepared workspace is available'
    Assert ($avaloniaApp.Contains('picker.ShowDialog() == System.Windows.Forms.DialogResult.OK') -and $avaloniaApp.Contains('WorkspaceDiscovery.LocateAfterPreparation(picker.WorkspacePath, picker.PreparedBuildDirectory)')) 'successful preparation opens the picker-produced build, while existing-workspace reuse keeps the selected root'
    Assert ($avaloniaApp.Contains('DqixSemanticIndexService.Ensure(picker.PreparedBuildDirectory, false)')) 'a new successful preparation completes the semantic index before the monster catalog opens'
    Assert ($avaloniaApp.IndexOf('if (!location.IsAvailable)') -lt $avaloniaApp.IndexOf('new WorkspaceThumbnailService(location.Root)')) 'the first-run path completes before the catalog and thumbnail services are constructed'
    Assert ($pickerText.Contains('USA, YDQE') -and $pickerText.Contains('at least 5 GB free') -and $pickerText.Contains('The ROM is only read')) 'first-run screen names the supported ROM, workspace space guidance and read-only ROM handling'
    Assert ($pickerText.Contains('status.Text = "Preparation stopped: " + failure.Message')) 'a failed preparation stage is shown as a plain error in the existing first-run screen'
    $launcherText = [IO.File]::ReadAllText((Join-Path $CodeRoot 'src\DqixLauncher\Program.cs'))
    Assert ($launcherText.Contains('RememberedWorkspace()') -and $launcherText.Contains('DQIXAssetExplorerAvalonia') -and $launcherText.Contains('preferences.json')) 'the portable launcher reuses Avalonia''s saved workspace before showing the folder chooser'

    Write-Host "PASS: $checks start-screen checks"
} finally {
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
