<#
.SYNOPSIS
Exports one map's decoded geometry and checks the written files against the decoded numbers.
.DESCRIPTION
Needs a prepared workspace and a release folder that holds the converter and the loose helper
sources, because the map scene is decoded from the workspace and converted with the pinned tool:

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixMapGeometryExport.ps1 `
      -Workspace C:\data\dqix -Exe C:\release\DQIXAssetExplorer.exe -MapId B01M05

The suite writes the map to a temporary folder and checks, from the files themselves, that the OBJ
vertex and triangle counts and the bounds equal the JSON record, that the record names the map id
and both source archives with full SHA256 values, and that a second export into the same folder is
refused instead of overwriting.
#>
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$Exe,
    [string]$MapId = 'B01M05'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Workspace) -or [string]::IsNullOrWhiteSpace($Exe)) {
    Write-Host 'SKIP: needs -Workspace <prepared data root> and -Exe <release folder DQIXAssetExplorer.exe>.'
    exit 0
}
if (!(Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "Executable not found: $Exe" }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }

$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw "FAIL: $Message" }; $script:checks++ }
function Number([object]$Value) { return [double]::Parse([string]$Value, [Globalization.CultureInfo]::InvariantCulture) }

function Read-Obj([string]$Path) {
    $vertices = 0; $triangles = 0
    $minX = [double]::MaxValue; $minY = [double]::MaxValue; $minZ = [double]::MaxValue
    $maxX = [double]::MinValue; $maxY = [double]::MinValue; $maxZ = [double]::MinValue
    foreach ($line in [IO.File]::ReadLines($Path)) {
        if ($line.StartsWith('v ')) {
            $parts = $line.Substring(2).Split(' ')
            $x = Number $parts[0]; $y = Number $parts[1]; $z = Number $parts[2]
            if ([double]::IsNaN($x) -or [double]::IsInfinity($x) -or [double]::IsNaN($y) -or [double]::IsInfinity($y) -or [double]::IsNaN($z) -or [double]::IsInfinity($z)) { throw "Non-finite vertex in $Path" }
            $vertices++
            if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
            if ($z -lt $minZ) { $minZ = $z }; if ($z -gt $maxZ) { $maxZ = $z }
        }
        elseif ($line.StartsWith('f ')) { $triangles++ }
    }
    return [pscustomobject]@{ Vertices = $vertices; Triangles = $triangles; MinX = $minX; MinY = $minY; MinZ = $minZ; MaxX = $maxX; MaxY = $maxY; MaxZ = $maxZ }
}

function Same([double]$Left, [double]$Right) { return [Math]::Abs($Left - $Right) -le 0.0006 }

$run = Join-Path $env:TEMP ('dqix-mapgeo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$exportDirectory = Join-Path $run 'export'
New-Item -ItemType Directory -Path $exportDirectory | Out-Null
try {
    $stdout = Join-Path $run 'export.out.txt'
    $stderr = Join-Path $run 'export.err.txt'
    # The application is a window program, so it is started and waited for explicitly.
    $started = Start-Process -FilePath $Exe -Wait -PassThru -WindowStyle Hidden `
        -ArgumentList @('-MapGeometry', $MapId, '-Workspace', ('"' + $Workspace + '"'), '-Out', ('"' + $exportDirectory + '"')) `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $output = @((Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue), (Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue))
    Assert ($started.ExitCode -eq 0) "map geometry export failed: $($output -join ' ')"
    $modelObj = Join-Path $exportDirectory ($MapId + '.model.obj')
    $collisionObj = Join-Path $exportDirectory ($MapId + '.collision.obj')
    $reportPath = Join-Path $exportDirectory ($MapId + '.map.json')
    foreach ($path in @($modelObj, $collisionObj, $reportPath)) { Assert (Test-Path -LiteralPath $path -PathType Leaf) "expected file missing: $path" }

    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    Assert ($report.Kind -ceq 'dqix-map-geometry-1') 'the record is not a map geometry record'
    Assert ($report.MapId -ceq $MapId) 'the record names a different map id'
    Assert (@($report.SourceArchives).Count -eq 2) 'the record must name both source archives'
    foreach ($archive in @($report.SourceArchives)) {
        Assert ($archive.SHA256 -cmatch '^[a-f0-9]{64}$') "archive hash is not a full SHA256: $($archive.Path)"
        Assert (([IO.Path]::GetExtension($archive.Path) -ceq '.ambl') -or ([IO.Path]::GetExtension($archive.Path) -ceq '.amdj')) "unexpected archive: $($archive.Path)"
    }

    # The numbers in the record must equal the numbers the written file actually has.
    $model = Read-Obj $modelObj
    Assert ($model.Vertices -gt 0 -and $model.Triangles -gt 0) 'the model file has no geometry'
    Assert ([int]$report.Model.Vertices -eq $model.Vertices) "model vertices differ: record $($report.Model.Vertices), file $($model.Vertices)"
    Assert ([int]$report.Model.Triangles -eq $model.Triangles) "model triangles differ: record $($report.Model.Triangles), file $($model.Triangles)"
    foreach ($axis in @('MinX', 'MinY', 'MinZ', 'MaxX', 'MaxY', 'MaxZ')) {
        Assert (Same (Number $report.Model.Bounds.$axis) $model.$axis) "model bound $axis differs: record $($report.Model.Bounds.$axis), file $($model.$axis)"
    }
    Assert ($report.Model.Bounds.MaxX -gt $report.Model.Bounds.MinX) 'the model bounds are empty'

    if ([int]$report.Collision.Parts -gt 0) {
        $collision = Read-Obj $collisionObj
        Assert ([int]$report.Collision.Vertices -eq $collision.Vertices) 'collision vertices differ'
        Assert ([int]$report.Collision.Triangles -eq $collision.Triangles) 'collision triangles differ'
        foreach ($axis in @('MinX', 'MinY', 'MinZ', 'MaxX', 'MaxY', 'MaxZ')) {
            Assert (Same (Number $report.Collision.Bounds.$axis) $collision.$axis) "collision bound $axis differs"
        }
        Write-Host ("Collision geometry: {0} parts, {1} vertices, {2} triangles." -f $report.Collision.Parts, $report.Collision.Vertices, $report.Collision.Triangles)
    }
    else {
        $collisionText = [IO.File]::ReadAllText($collisionObj)
        Assert ($collisionText -match 'no placed readable \.col2 collision surface') 'an empty collision file must say the area''s readable .col2 surface is not available'
        Write-Host ("Collision geometry: none decoded for {0} ({1} collision resource(s) named). The collision surface is the area's .col2 file, which is not decoded by this tool." -f $MapId, $report.Counts.CollisionResources)
    }

    # One destination, no silent overwrite.
    $againOut = Join-Path $run 'again.out.txt'
    $againErr = Join-Path $run 'again.err.txt'
    $again = Start-Process -FilePath $Exe -Wait -PassThru -WindowStyle Hidden `
        -ArgumentList @('-MapGeometry', $MapId, '-Workspace', ('"' + $Workspace + '"'), '-Out', ('"' + $exportDirectory + '"')) `
        -RedirectStandardOutput $againOut -RedirectStandardError $againErr
    $againText = (@((Get-Content -LiteralPath $againOut -ErrorAction SilentlyContinue), (Get-Content -LiteralPath $againErr -ErrorAction SilentlyContinue))) -join ' '
    Assert ($again.ExitCode -ne 0) 'a second export into the same folder must refuse'
    Assert (($againText -match 'already holds')) 'the refusal must say the file is already there'

    Write-Host ("Map {0}: {1} parts, {2} vertices, {3} triangles; bounds {4} {5} {6} / {7} {8} {9}; archives {10}, {11}. PASS: {12} checks." -f `
        $MapId, $report.Model.Parts, $report.Model.Vertices, $report.Model.Triangles, $report.Model.Bounds.MinX, $report.Model.Bounds.MinY, $report.Model.Bounds.MinZ, `
        $report.Model.Bounds.MaxX, $report.Model.Bounds.MaxY, $report.Model.Bounds.MaxZ, `
        [IO.Path]::GetFileName($report.SourceArchives[0].Path), [IO.Path]::GetFileName($report.SourceArchives[1].Path), $checks)
}
finally {
    Remove-Item -Recurse -Force $run -ErrorAction SilentlyContinue
}
