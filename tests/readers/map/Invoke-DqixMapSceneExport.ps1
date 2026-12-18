# Batch driver for the assembled glTF map scene export (DqixMapGeometryExport.ExportScene, -MapScene).
#
# Inputs:
#   -Workspace <prepared workspace with UNPACKED/data/data/map and a prepared checkpoint>
#   -Exe <DQIXAssetExplorer.exe built from the branch that contains -MapScene>
#   -Areas "C01M14,F02,..."  (default: six representative areas)
#   -Out <fresh-ish folder; a subfolder per area is used and must not already exist>
#   Optional -NoCollision passes -NoCollision to the exporter.
# Writes <Out>/map-scene-export.csv (one row per area) and prints a summary. Never writes the
# workspace or the source archives. A non-zero exit from any area is recorded in the CSV; the
# driver exits 1 if any area failed.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Areas = 'C01M14,F02,B01M05,S03,D17M03,D13M02',
    [Parameter(Mandatory = $true)][string]$Out,
    [switch]$NoCollision
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "Executable not found: $Exe" }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
$outRoot = [IO.Path]::GetFullPath($Out)
[void][IO.Directory]::CreateDirectory($outRoot)
$rows = New-Object System.Collections.Generic.List[object]
$failed = 0
foreach ($area in ($Areas -split ',')) {
    $area = $area.Trim()
    if (!$area) { continue }
    $dest = Join-Path $outRoot $area
    $stdout = Join-Path $outRoot ($area + '.out.txt')
    $stderr = Join-Path $outRoot ($area + '.err.txt')
    $arguments = @('-MapScene', $area, '-Workspace', ('"' + $Workspace + '"'), '-Out', ('"' + $dest + '"'))
    if ($NoCollision) { $arguments += '-NoCollision' }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $started = Start-Process -FilePath $Exe -Wait -PassThru -WindowStyle Hidden -ArgumentList $arguments -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $watch.Stop()
    $text = @((Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue), (Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue)) -join ' '
    $row = [ordered]@{
        Area = $area; ExitCode = $started.ExitCode; Seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
        Report = ''; Nodes = 0; Meshes = 0; Materials = 0; Images = 0; ModelParts = 0; ModelVertices = 0; ModelTriangles = 0
        CollisionNodes = 0; CollisionTriangles = 0; MissingComponents = 0; MissingMarkers = 0; OmittedRotations = 0; Error = ''
    }
    $reportPath = Join-Path $dest ($area + '.scene.json')
    if ($started.ExitCode -eq 0 -and (Test-Path -LiteralPath $reportPath -PathType Leaf)) {
        $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
        $row.Report = $reportPath
        $row.Nodes = [int]$report.Counts.Nodes; $row.Meshes = [int]$report.Counts.Meshes
        $row.Materials = [int]$report.Counts.Materials; $row.Images = [int]$report.Counts.Images
        $row.ModelParts = [int]$report.Counts.ModelParts; $row.ModelVertices = [int]$report.Counts.ModelVertices
        $row.ModelTriangles = [int]$report.Counts.ModelTriangles
        $row.CollisionNodes = [int]$report.Counts.CollisionNodes; $row.CollisionTriangles = [int]$report.Counts.CollisionTriangles
        $row.MissingComponents = [int]$report.Counts.MissingComponents; $row.MissingMarkers = [int]$report.Counts.MissingMarkers
        $row.OmittedRotations = [int]$report.Counts.OmittedRotations
    } else {
        $failed++
        $row.Error = $text.Trim()
    }
    $rows.Add([pscustomobject]$row)
    Write-Host ("{0} exit={1} {2:n1}s nodes={3} parts={4} collisionNodes={5} missing={6} markers={7} {8}" -f $area, $row.ExitCode, $row.Seconds, $row.Nodes, $row.ModelParts, $row.CollisionNodes, $row.MissingComponents, $row.MissingMarkers, $row.Error)
}
$csvPath = Join-Path $outRoot 'map-scene-export.csv'
$rows | Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8
Write-Host ("Wrote " + $csvPath + " (" + $rows.Count + " area(s), " + $failed + " failed).")
if ($failed -gt 0) { exit 1 }
