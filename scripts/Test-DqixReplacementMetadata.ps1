[CmdletBinding()]
param([string]$TestRoot)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$TestRoot){. "$PSScriptRoot\DqixTestOutput.ps1"; $TestRoot=Get-DqixTestRoot 'rmeta'}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $TestRoot ([guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
& "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory "$PSScriptRoot\TEXTURE_CANDIDATES_SAMPLE2" -OutputDirectory "$run\metadata"
$rows=@(Import-Csv -LiteralPath "$run\metadata\candidates.csv")
$assertions=0
foreach ($row in $rows) {
    if ($row.StableSourceKey -notmatch '^[a-f0-9]{64}$') { throw 'Invalid stable source identity.' }
    if ([IO.Path]::IsPathRooted($row.SourceRelativePath)) { throw 'Source path is not portable.' }
    $m=$row.ReplacementMetadata|ConvertFrom-Json
    if ($m.EncodingVerified -or $m.ArchiveMemberIndicesVerified) { throw 'Unsupported replacement capability claimed.' }
    $assertions+=3
    if ($row.ReplacementReadiness -eq 'MappedReadOnly') {
        $path=Join-Path $PSScriptRoot $m.DecodedRelativePath
        $bytes=[IO.File]::ReadAllBytes($path)
        if ($m.PixelOffset -lt 0 -or $m.PixelOffset+$m.PixelLength -gt $bytes.Length) { throw 'Native offset out of range.' }
        $assertions++
    }
}
if (@($rows|Where-Object ReplacementReadiness -eq 'MappedReadOnly').Count -eq 0) { throw 'No sample native mappings verified.' }
Write-Host "$assertions replacement metadata assertions passed. Artifacts: $run"
