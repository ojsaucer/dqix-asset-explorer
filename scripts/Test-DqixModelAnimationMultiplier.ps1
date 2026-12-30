[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
$TestRoot = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($TestRoot)
[void][IO.Directory]::CreateDirectory((Join-Path $TestRoot 'cache'))
& (Join-Path $PSScriptRoot 'Initialize-DqixSymbolsHelpers.ps1')

$options = [DqixModelOptions]::new()
$options.Workspace = $TestRoot
$options.CacheDirectory = 'cache'
$repoRoot = Split-Path $PSScriptRoot -Parent
$options.CodeDirectory = $repoRoot
$helperPaths = @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs')
foreach ($name in $helperPaths) {
    $path = Get-ChildItem -LiteralPath (Join-Path $repoRoot 'src\DqixDesktop') -Recurse -File -Filter $name |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
        Select-Object -First 1 -ExpandProperty FullName
    if (!$path) { throw "Model helper not found: $name" }
    $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath $path).Hash)
}
$library = [DqixViewerLibrary]::new(
    [Management.Automation.PSObject[]]@(),
    [Management.Automation.PSObject[]]@(),
    $TestRoot,
    [string[]]@())
$library.ModelOptions = $options
$browser = [DqixModelBrowser]::new($library, $options)
try {
    $browser.SetAnimationMultiplier(2.0)
    if ([Math]::Abs($browser.AnimationMultiplier - 2.0) -gt 1e-9) { throw '2x multiplier was not accepted.' }
    Write-Host 'PASS: Model preview accepts 2x animation multiplier'

    $browser.SetAnimationMultiplier(4.0)
    if ([Math]::Abs($browser.AnimationMultiplier - 4.0) -gt 1e-9) { throw '4x multiplier was not accepted.' }
    Write-Host 'PASS: Model preview accepts 4x animation multiplier'

    $browser.SetAnimationMultiplier(99.0)
    if ([Math]::Abs($browser.AnimationMultiplier - 8.0) -gt 1e-9) { throw 'High multiplier did not clamp to 8x.' }
    Write-Host 'PASS: Model preview clamps high animation multiplier to 8x'

    $browser.SetAnimationMultiplier(0.1)
    if ([Math]::Abs($browser.AnimationMultiplier - 0.5) -gt 1e-9) { throw 'Low multiplier did not clamp to 0.5x.' }
    Write-Host 'PASS: Model preview clamps low animation multiplier to 0.5x'
} finally {
    $browser.Dispose()
}
