# Area collision (.col2): the proven record layout, the cell grid, and the wireframe view.
# Real files only: the two worked examples, then every .col2 in the prepared workspace.
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws4')
)
$ErrorActionPreference = 'Stop'
# Every .col2 is LZ10-wrapped, so the reader uses the repository's decompressor; the view names the
# reader's type, so all three files compile in one pass.
Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixLzDecompressor.cs'), (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'), (Join-Path $PSScriptRoot '..\src\DqixDesktop\Maps\DqixCollision.cs'), (Join-Path $PSScriptRoot '..\src\DqixDesktop\Maps\DqixCollisionView.cs')) -ReferencedAssemblies @('System.Drawing', 'System.Windows.Forms')

$script:checks = 0
function Assert([bool]$condition, [string]$message) {
    $script:checks++
    if (-not $condition) { throw "FAIL: $message" }
}
function Near([double]$actual, [double]$expected, [double]$tolerance, [string]$message) {
    Assert ([Math]::Abs($actual - $expected) -le $tolerance) "$message (got $actual, expected $expected +/- $tolerance)"
}

function Find-File([string]$name) {
    $found = Get-ChildItem -Path $Workspace -Recurse -Filter $name -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $found) { throw "Fixture not found under ${Workspace}: $name" }
    return $found.FullName
}

function Read-Collision([string]$path) {
    return [DqixCollision]::Read([IO.File]::ReadAllBytes($path), $path)
}

function World-Bounds([DqixCollision]$collision) {
    $minX = [double]::MaxValue; $minY = [double]::MaxValue; $minZ = [double]::MaxValue
    $maxX = [double]::MinValue; $maxY = [double]::MinValue; $maxZ = [double]::MinValue
    foreach ($triangle in $collision.Triangles) {
        for ($v = 0; $v -lt 3; $v++) {
            $x = $triangle.World[$v * 3]; $y = $triangle.World[$v * 3 + 1]; $z = $triangle.World[$v * 3 + 2]
            if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
            if ($z -lt $minZ) { $minZ = $z }; if ($z -gt $maxZ) { $maxZ = $z }
        }
    }
    return [pscustomobject]@{ MinX = $minX; MaxX = $maxX; MinY = $minY; MaxY = $maxY; MinZ = $minZ; MaxZ = $maxZ }
}

# --- The two worked examples -------------------------------------------------
$c01 = Read-Collision (Find-File 'C01A0000.col2')
Assert ($c01.Type -eq 3) 'C01A0000 type is 3'
Assert ($c01.Shift -eq 3) 'C01A0000 shift is 3'
Near $c01.Unit (1.0 / 512.0) 0.000001 'C01A0000 unit is 1/512'
Assert ($c01.TriangleCount -gt 0) 'C01A0000 has triangles'
Assert ($c01.CellCount -gt 0) 'C01A0000 has cells'
Assert ($c01.Summary() -match 'triangle\(s\), \d+ cell\(s\)') 'Summary names triangles and cells'
$bounds = World-Bounds $c01
Near $bounds.MinX -21.93 0.05 'C01A0000 world x min'
Near $bounds.MaxX 24.31 0.05 'C01A0000 world x max'
Near $bounds.MinY -2.67 0.05 'C01A0000 world y min'
Near $bounds.MaxY 8.00 0.05 'C01A0000 world y max'
Near $bounds.MinZ -33.49 0.05 'C01A0000 world z min'
Near $bounds.MaxZ 37.95 0.05 'C01A0000 world z max'

# The worked example in the research note: record 0, tail bytes 16 35 21 00.
$first = $c01.Triangles[0]
Assert (($first.BoxIndices -join ',') -eq '6,1,5,3,1,2') 'C01A0000 record 0 nibbles are 6,1,5,3,1,2'
Assert (($first.BoxMin -join ',') -eq '-3028,452,-7673') 'C01A0000 record 0 box min'
Assert (($first.BoxMax -join ',') -eq '6092,452,2894') 'C01A0000 record 0 box max'
Assert ($first.Vertices[0] -eq 2877 -and $first.Vertices[1] -eq 452 -and $first.Vertices[2] -eq 2894) 'C01A0000 record 0 first vertex'
Assert ($first.Normal[0] -eq 0 -and $first.Normal[1] -eq 4096 -and $first.Normal[2] -eq 0) 'C01A0000 record 0 normal'

$f05 = Read-Collision (Find-File 'F05A0000.col2')
Assert ($f05.Shift -eq 4) 'F05A0000 shift is 4'
Near $f05.Unit (1.0 / 256.0) 0.000001 'F05A0000 unit is 1/256'
$bounds2 = World-Bounds $f05
Near $bounds2.MinX -128.00 0.05 'F05A0000 world x min'
Near $bounds2.MaxX 106.00 0.05 'F05A0000 world x max'

# The staggered cell lookup: row * columns + column + row / 2.
$cell = $c01.CellAt(0, 0)
Assert ($null -ne $cell) 'CellAt(0,0) returns a cell'
Assert ($cell.Index -eq 0) 'CellAt(0,0) is cell 0'
Assert ($c01.CellAt(0, 0).Row -eq 0 -and $c01.CellAt(0, 0).Column -eq 0) 'CellAt(0,0) reports row 0 column 0'
if ($c01.Rows -gt 1) {
    $second = $c01.CellAt(1, 0)
    Assert ($null -ne $second) 'CellAt(1,0) returns a cell'
    Assert ($second.Index -eq ($c01.Columns + 0 + 0)) 'CellAt(1,0) is columns + 0 + 0'
}

# --- Refusals, each naming its rule -----------------------------------------
$temp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-col2-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    # Work on the decoded body: the stored file is LZ10, and the rules are about the body.
    $bytes = [DqixLzDecompressor]::Decompress([IO.File]::ReadAllBytes($c01.Source))
    function Refuse([byte[]]$data, [string]$rule, [string]$what) {
        $threw = $false
        try { [DqixCollision]::Read($data, 'broken.col2') | Out-Null } catch { $threw = $true; Assert ($_.Exception.Message -match $rule) "$what names $rule (got: $($_.Exception.Message))" }
        Assert $threw "$what is refused"
    }
    $bad = [byte[]]$bytes.Clone(); $bad[0] = 4; Refuse $bad 'Rule 1 \(type\)' 'type 4'
    $bad = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]9).CopyTo($bad, 4); Refuse $bad 'Rule 2 \(shift\)' 'shift 9'
    $bad = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]($c01.TriangleCount + 1)).CopyTo($bad, 0x14); Refuse $bad 'Rule 4 \(section 1\)' 'triangle count + 1'
    $bad = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]($c01.Section3 + 4)).CopyTo($bad, 0x2C); Refuse $bad 'Rule 5 \(section 2\)' 'cell start array shifted by 4'
    $bad = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]($c01.TailCount + 1)).CopyTo($bad, 0x34); Refuse $bad 'Rule 9 \(last block\)' 'last block count + 1'
    $bad = [byte[]]$bytes.Clone(); [BitConverter]::GetBytes([int]($c01.MinX - 1)).CopyTo($bad, 0x08); Refuse $bad 'Rule 8 \(bounds\)' 'box min x - 1'
}
finally { Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue }

# --- Every .col2 in the workspace -------------------------------------------
$files = @(Get-ChildItem -Path $Workspace -Recurse -Filter *.col2 -File -ErrorAction SilentlyContinue)
Assert ($files.Count -gt 0) "the workspace holds .col2 files (found $($files.Count))"
$validated = 0; $triangles = 0; $cells = 0
$shifts = @{}
$failed = @()
foreach ($file in $files) {
    try {
        $collision = Read-Collision $file.FullName
        $validated++
        $triangles += $collision.TriangleCount
        $cells += $collision.CellCount
        $key = [string]$collision.Shift
        if ($shifts.ContainsKey($key)) { $shifts[$key]++ } else { $shifts[$key] = 1 }
    }
    catch { $failed += ($file.Name + ': ' + $_.Exception.Message) }
}
Assert ($failed.Count -eq 0) ("every .col2 validates; failures: " + ($failed -join ' | '))
Assert ($validated -eq $files.Count) 'the validated count equals the file count'
Write-Output "validated $validated of $($files.Count) .col2; triangles $triangles; cells $cells"
$histogram = ($shifts.GetEnumerator() | Sort-Object Name | ForEach-Object { "shift $($_.Name): $($_.Value)" }) -join ', '
Write-Output "shift histogram: $histogram"

# --- The wireframe view ------------------------------------------------------
$view = New-Object DqixCollisionView
$view.Width = 480; $view.Height = 360
$view.Collision = $c01
$view.ShowCollision = $true
$view.HighlightCell(0, 0)
Assert ($view.HighlightRow -eq 0 -and $view.HighlightColumn -eq 0) 'the view records the highlighted cell'
# Hover must be visible: highlight a cell that owns triangles and look for its colour in the pixels.
$owned = @($c01.Cells | Where-Object { $_.Count -gt 0 } | Select-Object -First 1)
Assert ($owned.Count -eq 1) 'C01A0000 has at least one non-empty cell'
$view.HighlightCell($owned[0].Row, $owned[0].Column)
$hot = $view.RenderToBitmap()
$hotPath = Join-Path ([IO.Path]::GetTempPath()) 'dqix-collision-hover.png'
$hot.Save($hotPath, [Drawing.Imaging.ImageFormat]::Png)
$orange = 0
for ($y = 0; $y -lt $hot.Height; $y += 2) {
    for ($x = 0; $x -lt $hot.Width; $x += 2) {
        $pixel = $hot.GetPixel($x, $y)
        if ($pixel.R -gt 200 -and $pixel.G -gt 120 -and $pixel.G -lt 210 -and $pixel.B -lt 110) { $orange++ }
    }
}
$hot.Dispose()
Assert ($orange -gt 0) "the hovered cell is drawn in its own colour ($orange sampled pixel(s))"
$view.HighlightCell(0, 0)
Assert ($view.StatusText() -match 'triangle\(s\), \d+ cell\(s\)') 'the view status names triangles and cells'
$png = Join-Path ([IO.Path]::GetTempPath()) 'dqix-collision-view.png'
$bitmap = $view.RenderToBitmap()
$bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
$info = Get-Item $png
Assert ($info.Length -gt 2000) "the rendered PNG has content ($($info.Length) bytes)"
$image = [Drawing.Bitmap]::FromFile($png)
try {
    $colours = @{}
    for ($y = 0; $y -lt $image.Height; $y += 2) {
        for ($x = 0; $x -lt $image.Width; $x += 2) { $colours[$image.GetPixel($x, $y).ToArgb()] = 1 }
    }
    # Two colours at minimum: the background and the wireframe. One colour means nothing was drawn.
    Assert ($colours.Count -gt 1) "the PNG is not one flat colour ($($colours.Count) sampled colours)"
}
finally { $image.Dispose() }
$view.ShowCollision = $false
$hidden = $view.RenderToBitmap()
$hidden.Save($png + '.hidden.png', [Drawing.Imaging.ImageFormat]::Png)
$hidden.Dispose()
Assert ((Get-Item ($png + '.hidden.png')).Length -lt $info.Length) 'the toggle off draws less than the toggle on'
Write-Output "hover PNG: $hotPath ($((Get-Item $hotPath).Length) bytes)"
$view.Dispose()
Write-Output "view PNG: $png ($($info.Length) bytes)"

Write-Output "PASS: $script:checks collision checks."
