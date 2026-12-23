<#
.SYNOPSIS
Smoke-tests the shared M4 animated export service (DqixAnimatedExport).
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
$scratch = Join-Path $env:TEMP ('dqix-animated-export-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$dest = Join-Path $scratch 'out'
New-Item -ItemType Directory -Path $dest | Out-Null
try {
    $recipe = [DqixAnimatedExport+AnimatedRecipe]::new()
    $recipe.Section = 'Models'
    $recipe.Identity = 'smoke'
    $recipe.Label = 'smoke'
    $recipe.Width = 4
    $recipe.Height = 4
    $recipe.FramesPerSecond = 10
    $recipe.FrameCount = 3
    $recipe.SamplingMode = 'smooth'
    $recipe.TimingProfileVersion = 'inspect-v1'
    $capture = [Func[int,System.Drawing.Bitmap]] {
        param($i)
        $bmp = [System.Drawing.Bitmap]::new(4, 4, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::FromArgb(255, $i * 40, 100, 200))
        $g.Dispose()
        return $bmp
    }
    $result = [DqixAnimatedExport]::ExportGif($recipe, $capture, $dest, (New-Object 'System.Collections.Generic.List[string]'))
    if (!(Test-Path -LiteralPath $result.FilePath)) { throw 'GIF not written.' }
    if (!(Test-Path -LiteralPath (Join-Path $result.OutputDirectory 'animated-export.json'))) { throw 'sidecar missing.' }
    if (Test-Path -LiteralPath (Join-Path $result.OutputDirectory 'INCOMPLETE.txt')) { throw 'incomplete marker not removed.' }
    # Verify GIF decodes with multiple frames.
    $img = [System.Drawing.Image]::FromFile($result.FilePath)
    $dim = [System.Drawing.Imaging.FrameDimension]::new($img.FrameDimensionsList[0])
    $frameCount = $img.GetFrameCount($dim)
    $img.Dispose()
    if ($frameCount -lt 3) { throw "GIF frame count $frameCount < 3." }
    Write-Host "PASS: DqixAnimatedExport smoke test ($($result.FrameCount) frames, $frameCount decoded)"
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
}