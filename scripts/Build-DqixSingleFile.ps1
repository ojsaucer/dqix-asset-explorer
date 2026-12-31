# Compatibility guard for the retired DqixDesktop single-file route. The native launcher starts the
# Avalonia app, so this path must refuse before creating output instead of packaging the wrong host.
[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$SkipApp
)
$ErrorActionPreference = 'Stop'
throw 'Build-DqixSingleFile.ps1 is disabled for the current Avalonia launcher: its DqixDesktop payload is not DQIXAssetExplorer.Avalonia.exe. Use scripts\Publish-DqixAvaloniaPortable.ps1 -OutputDirectory <folder>.'
