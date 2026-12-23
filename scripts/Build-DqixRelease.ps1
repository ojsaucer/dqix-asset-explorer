<#
.SYNOPSIS
Stages an allowlisted public bundle: authored code, notices, and optional Apicula.
.DESCRIPTION
Never copies private packages or game assets and never deletes an existing output.
Failed staging output retains INCOMPLETE.txt. Source-only bundles require a pinned
converter installation before ROM preparation; binary bundles include that tool.
#>
[CmdletBinding()]
param([string]$OutputPath = 'RELEASE_BUNDLE', [switch]$Zip, [switch]$SourceOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
$repoRoot = Split-Path -Parent $PSScriptRoot
if (![IO.Path]::IsPathRooted($OutputPath)) { $OutputPath = Join-Path $repoRoot $OutputPath }
$protected = @(Get-ChildItem -LiteralPath $repoRoot -Directory -Force | ForEach-Object { $_.FullName })
$output = Assert-DqixFreshOutput $OutputPath $protected
if (Test-DqixInside $repoRoot $output) { throw 'Release output must not contain the source repository.' }
$zipPath = $output + '.zip'
if ($Zip) {
    $null = Get-DqixLocalPath $zipPath
    if (Test-Path -LiteralPath $zipPath) { throw 'Zip output must be fresh; existing archives are retained.' }
}
& "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $repoRoot -SourceOnly:$SourceOnly
$spec = Get-Content -LiteralPath (Join-Path $repoRoot 'data\dqix-release-files.json') -Raw | ConvertFrom-Json
$staging = Assert-DqixFreshOutput ($output + '.staging-' + [guid]::NewGuid().ToString('N')) $protected
[void][IO.Directory]::CreateDirectory($staging)
Set-Content -LiteralPath (Join-Path $staging 'INCOMPLETE.txt') -Value 'Bundle is incomplete until runtime verification succeeds.' -Encoding UTF8
$paired = @('DqixModelResources.cs','DqixResearchStore.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs')
foreach ($name in $spec.Files) {
    $target = Get-DqixLocalPath (Join-Path $staging $name)
    if (!(Test-DqixInside $target $staging)) { throw "Release file escapes staging: $name" }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    $source = Join-Path $repoRoot ($name -replace '/', '\')
    if (!(Test-Path -LiteralPath $source -PathType Leaf) -and ($paired -ccontains $name)) { $source = $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }
    [IO.File]::Copy($source, $target, $false)
}
if (!$SourceOnly) {
    $target = Join-Path $staging $spec.Tool.Path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    [IO.File]::Copy((Join-Path $repoRoot $spec.Tool.Path), $target, $false)
}
# The release ships no script, so the check runs from this checkout against the staged files.
& "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $staging -SourceOnly:$SourceOnly
$files = @(Get-ChildItem -LiteralPath $staging -Recurse -File | Where-Object Name -ne 'INCOMPLETE.txt' | Sort-Object FullName | ForEach-Object {
    [ordered]@{Path=$_.FullName.Substring($staging.Length+1);Bytes=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
})
[ordered]@{SchemaVersion=1;Kind='dqix-public-code-bundle';SourceOnly=[bool]$SourceOnly;GameAssetsIncluded=$false;Files=$files} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $staging 'release-manifest.json') -Encoding UTF8
Remove-Item -LiteralPath (Join-Path $staging 'INCOMPLETE.txt')
$null = Assert-DqixFreshOutput $output $protected
[IO.Directory]::Move($staging, $output)
if ($Zip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $partial = $zipPath + '.partial-' + [guid]::NewGuid().ToString('N')
    [IO.Compression.ZipFile]::CreateFromDirectory($output, $partial)
    [IO.File]::Move($partial, $zipPath)
}
[pscustomobject]@{OutputDirectory=$output;Files=$files.Count;SourceOnly=[bool]$SourceOnly;ZipPath=$(if($Zip){$zipPath}else{$null});GameAssetsIncluded=$false}
