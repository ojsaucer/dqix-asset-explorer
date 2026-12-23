<#
.SYNOPSIS
Opens the real window against a prepared workspace and checks that its main panels draw.
.DESCRIPTION
Real-checkpoint suite. It needs a prepared workspace with a viewer checkpoint and the desktop
build. It runs the app in -SelfTest mode, which walks the panels, writes a one-page text report and
saves a picture of the window for each panel, then checks the exit code, the report lines and that
every picture holds more than a flat colour. This is the only suite that looks at what the window
actually draws.
#>
param([string]$Workspace = '', [string]$Model = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
$appDll = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
$appExe = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'
$dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
$workspace = if ([String]::IsNullOrEmpty($Workspace)) { Join-Path $PSScriptRoot 'DQIX_DATA' } else { $Workspace }
if (-not [String]::IsNullOrEmpty($Model)) { $Model = (Resolve-Path -LiteralPath $Model -ErrorAction SilentlyContinue).Path }
$checkpoints = @(Get-ChildItem -Path (Join-Path $workspace '*\*\checkpoint\viewer-checkpoint.json') -File -ErrorAction SilentlyContinue | Sort-Object FullName)
if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf) -or $checkpoints.Count -eq 0) {
    Write-Host 'SKIP: the UI smoke test needs the desktop build and a prepared workspace with a viewer checkpoint.'
    return
}
$root = Join-Path $env:TEMP ('opencode\dqix-ui-smoke-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
$previous = $ErrorActionPreference
try {
    $report = Join-Path $root 'report.txt'
    $shots = Join-Path $root 'shots'
    # The apphost is the normal way to start a WinForms app; the model index does not finish under the
    # dotnet host alone, so the exe is used when the build made one.
    $arguments = @('-SelfTest', '-Workspace', $workspace, '-Report', $report, '-Screenshots', $shots)
    if (-not [String]::IsNullOrEmpty($Model)) { $arguments += @('-Model', $Model) }
    if (Test-Path -LiteralPath $appExe -PathType Leaf) { & $appExe @arguments | Out-Null }
    else { & $dotnetHost $appDll @arguments | Out-Null }
    Assert 'the self-test exits with code 0' ($LASTEXITCODE -eq 0)
    Assert 'the self-test writes its report' (Test-Path -LiteralPath $report -PathType Leaf)
    $lines = @(Get-Content -LiteralPath $report)
    Assert 'the report says the result is PASS' (@($lines | Where-Object { $_ -like 'Result: PASS*' }).Count -eq 1)
    Assert 'the report names no failing panel' (@($lines | Where-Object { $_ -like 'FAIL*' }).Count -eq 0)
    # The panel table ends where the section list starts; both use the same padding.
    $split = [Array]::IndexOf($lines, 'Library sections')
    Assert 'the report has a panel table and a section list' ($split -gt 0 -and $split -lt $lines.Count - 1)
    $panelLines = @($lines[0..([Math]::Max(0, $split - 1))])
    $panels = @('Texture list', 'Texture preview', 'Texture zoom', 'Selection change', 'Cell view', 'Maps (derived preview)', 'Audio', 'All Files', 'Models (texture binding)', 'Map geometry export')
    # Without -Model the Models step is a named skip, so it is checked below and not in this pass list.
    if ([String]::IsNullOrEmpty($Model)) { $panels = @($panels | Where-Object { $_ -ne 'Models (texture binding)' }) }
    foreach ($panel in $panels) {
        Assert "$panel is reported as passed" (@($panelLines | Where-Object { $_.StartsWith($panel.PadRight(24)) -and $_.Substring(24, 4) -eq 'PASS' }).Count -eq 1)
    }
    # The audio panel must show its streams and banks, not just the archive list.
    $audioLine = @($lines | Where-Object { $_.StartsWith('Audio'.PadRight(24)) -and $_.Substring(24, 4) -eq 'PASS' })[0]
    Assert 'the audio panel lists streams and samples' ($audioLine -match 'stream\(s\)' -and $audioLine -match 'sample\(s\)')
    Assert 'the audio panel names its instrument banks' ($audioLine -match 'bank\(s\)' -and $audioLine -match 'SBNK bank')
    Assert 'the audio panel decodes a playable WAV' ($audioLine -match 'decoded PCM WAV ready')
    Assert 'a selection change leaves no preview playing' ($audioLine -match 'no preview playing after a selection change')
    # The Models tab must bind a texture through its own path, not only the helper API, and the map
    # export must say collision is not decoded and refuse a second write into the same folder. Without
    # -Model the step is skipped, and the report must say so by name instead of passing.
    if ([String]::IsNullOrEmpty($Model)) {
        $skipLine = @($lines | Where-Object { $_.Length -ge 28 -and $_.StartsWith('Models (texture binding)'.PadRight(24)) -and $_.Substring(24, 4) -eq 'SKIP' })[0]
        Assert 'the Models step is skipped and named when no model is given' ($null -ne $skipLine -and $skipLine -match 'no -Model argument')
        Assert 'the report lists the skipped step by name' (@($lines | Where-Object { $_ -eq 'Models (texture binding)' }).Count -eq 1)
    } else {
        $modelLine = @($lines | Where-Object { $_.Length -ge 28 -and $_.StartsWith('Models (texture binding)'.PadRight(24)) -and $_.Substring(24, 4) -eq 'PASS' })[0]
        $textured = [regex]::Match($modelLine, '(\d+) with a texture')
        Assert 'the Models tab draws a model with a texture' ($textured.Success -and [int]$textured.Groups[1].Value -gt 0)
        # The render picture exists only when a model was opened and bound a texture.
        $renderShot = Join-Path $shots '06-models-render.png'
        # The file length is a poor test: a small model on the panel's floor compresses to a few KB. The
        # picture must instead have the panel's render size and hold more than a flat colour.
        Assert '06-models-render.png is saved' (Test-Path -LiteralPath $renderShot -PathType Leaf)
        Add-Type -AssemblyName System.Drawing
        $render = [System.Drawing.Bitmap]::FromFile($renderShot)
        try {
            $renderSize = "$($render.Width)x$($render.Height)"
            $colours = [Collections.Generic.HashSet[int]]::new()
            for ($y = 0; $y -lt $render.Height; $y += 4) {
                for ($x = 0; $x -lt $render.Width; $x += 4) { [void]$colours.Add($render.GetPixel($x, $y).ToArgb()) }
            }
            $colourCount = $colours.Count
        } finally { $render.Dispose() }
        Assert "06-models-render.png is the panel's 256x192 render (it is $renderSize)" ($renderSize -eq '256x192')
        Assert '06-models-render.png holds a drawn model, not a flat colour' ($colourCount -ge 8)
    }
    # The cell view is driven by the self-test without a mouse: it chooses a bank in the combo and the
    # report must name the bank and the composed picture, not only that the combo exists.
    $cellLine = @($lines | Where-Object { $_.StartsWith('Cell view'.PadRight(24)) -and $_.Substring(24, 4) -eq 'PASS' })[0]
    Assert 'the cell view row names the bank it chose' ($cellLine -match '\.NCER')
    Assert 'the cell view row gives the composed picture size and pixel count' ($cellLine -match 'cell \d+, \d+x\d+ pixel\(s\), \d+ opaque pixel\(s\) composed')
    Assert 'the cell view row says the control picture was saved' ($cellLine -match 'picture: 02c-cell-view\.png')
    $mapLine = @($lines | Where-Object { $_.StartsWith('Map geometry export'.PadRight(24)) -and $_.Substring(24, 4) -eq 'PASS' })[0]
    Assert 'the map panel standing line says collision is not decoded' ($mapLine -match 'Geometry export writes the placed models only; the collision surface is the area''s \.col2 file, which is not decoded yet')
    Assert 'the map export line says model geometry only' ($mapLine -match 'Model geometry only: collision is the area''s \.col2 file, which is not decoded yet')
    Assert 'a second map export into the same folder is refused' ($mapLine -match 'already holds')
    # Animations and Movies are ordinary navigation targets. Each name must open its own page; the
    # section check fails a name whose page is not in its tab, so a pass here means the page opened.
    foreach ($media in @('Animations', 'Movies')) {
        $label = $media.PadRight(24)
        Assert "$media is a section that opens" (@($lines | Where-Object { $_.StartsWith($label) -and $_.Substring(24, 4) -eq 'PASS' }).Count -eq 1)
    }
    $pictures = @('01-library.png', '02-texture.png', '02b-texture-zoom2x.png', '02c-cell-view.png', '03-maps.png', '04-audio.png', '05-all-files.png', '07-maps-standing.png', '08-maps-export.png', '09-maps-refusal.png')
    foreach ($picture in $pictures) {
        $path = Join-Path $shots $picture
        Assert "$picture is saved and not empty" ((Test-Path -LiteralPath $path -PathType Leaf) -and (Get-Item -LiteralPath $path).Length -gt 5000)
    }

    # The Models window picture is skipped on purpose: a whole-window capture of that tab can hang.
    # The row must say so, so the gap can never go quiet.
    $modelRow = @(Get-Content -LiteralPath $report | Where-Object { $_ -match "^Models \(texture binding\)" })[0]
    Assert 'the Models row says the window picture was skipped and why' ($modelRow -match 'picture: skipped - a whole-window picture of the Models tab can hang the run')
    # A picture of a broken window is one flat colour; the saved files must differ from each other.
    $hashes = @($pictures | ForEach-Object { (Get-FileHash -LiteralPath (Join-Path $shots $_) -Algorithm SHA256).Hash })
    Assert 'every panel picture is a different drawing' (@($hashes | Sort-Object -Unique).Count -eq $pictures.Count)
    # True size and 2x are two different drawings, so the zoom really redrew the texture.
    Assert 'the 2x texture picture differs from true size' ((Get-FileHash -LiteralPath (Join-Path $shots '02b-texture-zoom2x.png')).Hash -ne (Get-FileHash -LiteralPath (Join-Path $shots '02-texture.png')).Hash)
    # Every major workspace is photographed whole, at both acceptance sizes. A picture that is blank,
    # too small to hold the window, or identical to another workspace at the same size fails here.
    $families = @('Textures', 'Sprites', 'Maps', 'Models', 'Fonts', 'Symbols', 'Audio', 'Player Preview', 'All Files', 'Text', 'Research')
    $names = @('textures', 'sprites', 'maps', 'models', 'fonts', 'battle-ui', 'audio', 'player-preview', 'all-files', 'text', 'research')
    $sizes = @('1920x1080', '1366x768')
    for ($i = 0; $i -lt $families.Count; $i++) {
        $label = ('Workspace ' + $families[$i]).PadRight(24)
        Assert "Workspace $($families[$i]) is reported as passed" (@($panelLines | Where-Object { $_.StartsWith($label) -and $_.Substring(24, 4) -eq 'PASS' }).Count -eq 1)
        foreach ($size in $sizes) {
            $picture = '20-workspace-{0:00}-{1}-{2}.png' -f ($i + 1), $names[$i], $size
            $path = Join-Path $shots $picture
            Assert "$picture is saved and holds the whole window" ((Test-Path -LiteralPath $path -PathType Leaf) -and (Get-Item -LiteralPath $path).Length -gt 5000)
        }
    }
    foreach ($size in $sizes) {
        $hashesForSize = @()
        for ($i = 0; $i -lt $families.Count; $i++) {
            $picture = '20-workspace-{0:00}-{1}-{2}.png' -f ($i + 1), $names[$i], $size
            $hashesForSize += (Get-FileHash -LiteralPath (Join-Path $shots $picture) -Algorithm SHA256).Hash
        }
        Assert "$size holds a different drawing for every workspace" (@($hashesForSize | Sort-Object -Unique).Count -eq $families.Count)
    }
    Write-Host ("UI smoke passed: {0} assertions, {1} panel pictures and {2} workspace pairs, report at {3}." -f $script:checks, $pictures.Count, ($families.Count * $sizes.Count), $report)
}
finally {
    $ErrorActionPreference = $previous
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
