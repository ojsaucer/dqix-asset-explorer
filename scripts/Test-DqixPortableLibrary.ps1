[CmdletBinding()]
param([string]$TestRoot)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$TestRoot){. "$PSScriptRoot\DqixTestOutput.ps1"; $TestRoot=Get-DqixTestRoot 'plib'}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $TestRoot ([guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
& "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory "$PSScriptRoot\TEXTURE_CANDIDATES_SAMPLE2" -OutputDirectory "$run\metadata"
& "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" -CandidatePath "$run\metadata\candidates.csv" `
    -ReviewPath "$run\metadata\review.csv" -OutputDirectory "$run\library"
& "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$run\library"
$relocated="$run\relocated-source-root"
[IO.Directory]::CreateDirectory($relocated)|Out-Null
$occurrences=@(Import-Csv -LiteralPath "$run\library\occurrences.csv")
$copied=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($row in $occurrences) {
    $metadata=$row.ReplacementMetadata|ConvertFrom-Json
    foreach ($relative in @($row.SourceRelativePath,$metadata.ApprovedImageRelativePath)) {
        if (!$copied.Add($relative)) { continue }
        $destination=Join-Path $relocated $relative
        [IO.Directory]::CreateDirectory((Split-Path -Parent $destination))|Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $relative) -Destination $destination
    }
    $row.SourcePath='C:\nonexistent-source-root\original.bin'
    $row.ImagePath='C:\nonexistent-source-root\approved.png'
}
$occurrences|Export-Csv -LiteralPath "$run\library\occurrences.csv" -NoTypeInformation -Encoding UTF8
& "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$run\library" -SourceRoot $relocated
$validation=Get-Content -LiteralPath "$run\library\validation.json" -Raw|ConvertFrom-Json
if (!$validation.Passed) { throw 'Portable validation failed after root relocation.' }
$source=Join-Path $relocated $occurrences[0].SourceRelativePath
$bytes=[IO.File]::ReadAllBytes($source)
$bytes[0]=$bytes[0] -bxor 1
[IO.File]::WriteAllBytes($source,$bytes)
$rejected=$false
try { & "$PSScriptRoot\Test-CuratedDqixLibrary.ps1" -LibraryDirectory "$run\library" -SourceRoot $relocated }
catch { $rejected=$_.Exception.Message -like '*Curated library validation failed*' }
if (!$rejected) { throw 'Modified relocated source escaped hash verification.' }
Write-Host "3 portable library assertions passed. Artifacts: $run"
