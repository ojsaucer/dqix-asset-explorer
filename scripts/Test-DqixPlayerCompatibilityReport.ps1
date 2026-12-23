$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Add-Type -TypeDefinition (Get-Content -Raw (Join-Path $root 'src\DqixDesktop\Player\DqixPlayerCompatibilityReport.cs')) -Language CSharp

function Assert([bool] $condition, [string] $message) {
    if (-not $condition) { throw $message }
}

function New-ValidReport {
    $r = New-Object DqixPlayerCompatibilityReport
    $r.ReportHash = 'report-hash'
    $r.TargetSkeletonId = 'player-v1'
    $r.SkeletonCompatibility.Add((New-Object DqixPlayerSkeletonCompatibility))
    $r.SkeletonCompatibility[0].SourceSkeletonId = 'player-v1'
    $r.SkeletonCompatibility[0].TargetSkeletonId = 'player-v1'
    $r.SkeletonCompatibility[0].Known = $true
    $r.SkeletonCompatibility[0].Compatible = $true
    $resource = New-Object DqixPlayerRequiredResource
    $resource.ResourceId = 'body-mesh'; $resource.ResourceHash = 'mesh-hash'; $resource.Present = $true
    $r.RequiredResources.Add($resource)
    $p = New-Object DqixPlayerCompatibilityPart
    $p.PartId = 'body'; $p.SourceHash = 'source-hash'; $p.GeometryHash = 'geometry-hash'; $p.MaterialHash = 'material-hash'; $p.SkeletonId = 'player-v1'
    $p.RequiredBones.Add('root'); $p.RequiredResourceIds.Add('body-mesh')
    $t = New-Object DqixPlayerTransform; $t.BoneId = 'root'; $p.Transforms.Add($t)
    $r.Parts.Add($p)
    return $r
}

$valid = New-ValidReport
Assert ([DqixPlayerCompatibilityReportValidator]::IsValid($valid)) 'valid report was rejected'

$missingHash = New-ValidReport; $missingHash.Parts[0].GeometryHash = ''
Assert (-not [DqixPlayerCompatibilityReportValidator]::IsValid($missingHash)) 'missing hash was accepted'

$unknownSkeleton = New-ValidReport; $unknownSkeleton.SkeletonCompatibility.Clear()
Assert (-not [DqixPlayerCompatibilityReportValidator]::IsValid($unknownSkeleton)) 'unknown skeleton was accepted'

$zeroScale = New-ValidReport; $zeroScale.Parts[0].Transforms[0].ScaleX = 0
Assert (-not [DqixPlayerCompatibilityReportValidator]::IsValid($zeroScale)) 'zero scale was accepted'

$missingResource = New-ValidReport; $missingResource.RequiredResources[0].Present = $false
Assert (-not [DqixPlayerCompatibilityReportValidator]::IsValid($missingResource)) 'missing resource was accepted'

Write-Output 'DqixPlayerCompatibilityReport tests passed.'
