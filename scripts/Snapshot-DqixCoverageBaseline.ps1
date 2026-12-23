<#
.SYNOPSIS
Records or verifies immutable original files, cohort manifests and canonical PNGs.
.DESCRIPTION
Creates a fresh baseline directory. Verification checks bytes and the complete
original-file set without modifying the checkpoint or refreshing fingerprints.
#>
[CmdletBinding(DefaultParameterSetName='Capture')]
param(
    [Parameter(ParameterSetName='Capture',Mandatory=$true)][string]$ManifestDirectory,
    [Parameter(ParameterSetName='Capture',Mandatory=$true)][string]$OriginalDirectory,
    [Parameter(ParameterSetName='Capture',Mandatory=$true)][string]$OutputDirectory,
    [Parameter(ParameterSetName='Verify',Mandatory=$true)][string]$BaselineDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function File-Record([string]$Kind,[string]$Path){
    $file=Get-Item -LiteralPath $Path
    if($file.PSIsContainer){throw "Expected a file: $Path"}
    [pscustomobject]@{Kind=$Kind;Path=$file.FullName;Bytes=$file.Length;SHA256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
}
if($PSCmdlet.ParameterSetName -eq 'Verify'){
    $baseline=(Resolve-Path -LiteralPath $BaselineDirectory).Path
    $summary=Get-Content -LiteralPath (Join-Path $baseline 'summary.json') -Raw|ConvertFrom-Json
    if($summary.SchemaVersion -ne 1 -or $summary.Status -ne 'captured'){throw 'Unsupported or incomplete baseline.'}
    $recordsPath=Join-Path $baseline 'files.csv'
    if((Get-FileHash -LiteralPath $recordsPath -Algorithm SHA256).Hash -ine $summary.RecordsSHA256){throw 'Baseline file records changed.'}
    $records=@(Import-Csv -LiteralPath $recordsPath)
    if($records.Count -ne $summary.Files){throw 'Baseline file count changed.'}
    $originals=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($record in $records){
        if(!(Test-Path -LiteralPath $record.Path -PathType Leaf)){throw "Baseline file disappeared: $($record.Path)"}
        $actual=File-Record $record.Kind $record.Path
        if($actual.Bytes -ne [long]$record.Bytes -or $actual.SHA256 -cne $record.SHA256){throw "Baseline bytes changed: $($record.Path)"}
        if($record.Kind -eq 'Original' -and !$originals.Add($record.Path)){throw 'Duplicate original baseline path.'}
    }
    $current=@(Get-ChildItem -LiteralPath $summary.OriginalDirectory -File -Recurse -Force)
    if($current.Count -ne $originals.Count){throw 'Original file set changed.'}
    foreach($file in $current){if(!$originals.Contains($file.FullName)){throw "Original file appeared: $($file.FullName)"}}
    [pscustomobject]@{Status='verified';Files=$records.Count;CanonicalPNGFiles=$summary.CanonicalPNGFiles;OriginalFiles=$originals.Count;Baseline=$baseline}
    return
}
$manifests=(Resolve-Path -LiteralPath $ManifestDirectory).Path
$original=(Resolve-Path -LiteralPath $OriginalDirectory).Path.TrimEnd('\')
$output=[IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if(Test-Path -LiteralPath $output){throw 'Baseline output must be fresh.'}
foreach($inputRoot in @($manifests,$original)){
    if($output.Equals($inputRoot,[StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($inputRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Baseline output cannot be inside an input directory.'}
}
$records=[Collections.Generic.List[object]]::new()
$manifestFiles=@(Get-ChildItem -LiteralPath $manifests -File -Force)
$manifestBefore=@{}
foreach($file in $manifestFiles){
    $record=File-Record 'Manifest' $file.FullName
    $records.Add($record);$manifestBefore[$file.FullName]=$record.SHA256
}
$assets=@(Import-Csv -LiteralPath (Join-Path $manifests 'assets.csv'))
$canonical=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach($asset in $assets){
    if(!$asset.AssetId -or !$asset.Path -or $asset.PixelHash -notmatch '^[0-9a-fA-F]{64}$'){throw 'Invalid canonical asset baseline row.'}
    $path=[IO.Path]::GetFullPath((Join-Path $manifests $asset.Path))
    if(!$canonical.Add($path)){throw "Duplicate canonical image path: $path"}
    $records.Add((File-Record 'CanonicalPNG' $path))
}
$originalFiles=@(Get-ChildItem -LiteralPath $original -File -Recurse -Force)
foreach($file in $originalFiles){$records.Add((File-Record 'Original' $file.FullName))}
foreach($file in $manifestFiles){
    if((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ine $manifestBefore[$file.FullName]){throw 'Manifest changed while capturing baseline.'}
}
[IO.Directory]::CreateDirectory($output)|Out-Null
$recordsPath=Join-Path $output 'files.csv'
$records|Export-Csv -LiteralPath $recordsPath -NoTypeInformation -Encoding UTF8
$summary=[ordered]@{
    SchemaVersion=1;Status='captured';CreatedUtc=[DateTimeOffset]::UtcNow.ToString('o')
    ManifestDirectory=$manifests;OriginalDirectory=$original;Files=$records.Count
    CanonicalPNGFiles=$canonical.Count;OriginalFiles=$originalFiles.Count;ManifestFiles=$manifestFiles.Count
    RecordsSHA256=(Get-FileHash -LiteralPath $recordsPath -Algorithm SHA256).Hash.ToLowerInvariant()
}
$summary|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding UTF8
[pscustomobject]$summary
