$RomPath = "Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds"
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixValidationProcess.ps1"
$RomPath = Get-DqixLocalPath $RomPath
Write-Host "RomPath=$RomPath"
if (!$Workspace) { $Workspace = Join-Path $env:LOCALAPPDATA ('DqixViewerValidation\dc-' + [guid]::NewGuid().ToString('N').Substring(0,8)) }
Write-Host "Workspace=$Workspace"
$run = Assert-DqixFreshOutput $Workspace @($PSScriptRoot, [IO.Path]::GetDirectoryName($RomPath))
Write-Host "run=$run"
[void][IO.Directory]::CreateDirectory($run)
Write-Host "dir created"
$bundle = & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath (Join-Path $run 'app')
Write-Host "bundle=$($bundle.OutputDirectory)"
$dataRoot = Join-Path $run 'data'
$log = Join-Path $run 'preparation.log'
function Child([string]$Arguments, [string]$LogPath) {
    $result=Invoke-DqixValidationProcess $Arguments $LogPath 120000
    if ($result.ExitCode -ne 0) { throw "Clean-room child failed (exit $($result.ExitCode)); see $LogPath.stderr and $LogPath.stdout" }
}
Write-Host "calling Child..."
Child ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$bundle.OutputDirectory+'\Prepare-DqixWorkspace.ps1" -RomPath "'+$RomPath+'" -Workspace "'+$dataRoot+'" -NoGui') $log
Write-Host "Child done"