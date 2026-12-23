<#
.SYNOPSIS
Smoke-tests the shared M3 preview export service (DqixPreviewExport).
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$helpers = @('DqixViewerStartup.cs','DqixPreviewExport.cs','DqixExportRules.cs','DqixAnimatedExport.cs')
foreach ($name in $helpers) {
    $path = $(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) })
    if (!(Test-Path -LiteralPath $path)) { throw "Missing helper: $name" }
}
$refs = @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Xml','System.Xml.Linq','System.Xaml','WindowsBase','PresentationCore','PresentationFramework','System.Configuration')
. "$PSScriptRoot\CompileAll2.ps1"
# Basic still export smoke test.
$scratch = Join-Path $env:TEMP ('dqix-preview-export-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$dest = Join-Path $scratch 'out'
New-Item -ItemType Directory -Path $dest | Out-Null
try {
    $recipe = [DqixPreviewExport+StillRecipe]::new()
    $recipe.Section = 'Textures'
    $recipe.Identity = 'smoke'
    $recipe.Label = 'smoke'
    $recipe.Width = 4
    $recipe.Height = 4
    $capture = [Func[System.Drawing.Bitmap]] {
        $bmp = [System.Drawing.Bitmap]::new(4, 4, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Red)
        $g.Dispose()
        return $bmp
    }
    $roots = New-Object 'System.Collections.Generic.List[string]'
    $result = [DqixPreviewExport]::ExportStill($recipe, $capture, $dest, $roots)
    if (!(Test-Path -LiteralPath $result.PngPath)) { throw 'PNG not written.' }
    if (!(Test-Path -LiteralPath (Join-Path $result.OutputDirectory 'preview-export.json'))) { throw 'sidecar missing.' }
    if (!(Test-Path -LiteralPath (Join-Path $result.OutputDirectory 'verification.json'))) { throw 'verification missing.' }
    if (Test-Path -LiteralPath (Join-Path $result.OutputDirectory 'INCOMPLETE.txt')) { throw 'incomplete marker not removed.' }
    Write-Host "PASS: DqixPreviewExport smoke test ($($result.Width)x$($result.Height))"
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}