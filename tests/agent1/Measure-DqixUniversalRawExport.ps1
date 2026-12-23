<#
.SYNOPSIS
Audit raw accessibility and raw export preservation on one real ROM and universal inventory.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. Compiles the All Files store and the audit helper from this
tree. Every inventory row is resolved and streamed through DqixResourceSession.ReadRange and
hashed against the inventory SHA-256 (read-only). Then one smallest row per stratum (family,
format, layer, depth, identification, parsing, duplicate flag, confidence) is extracted through
DqixAllFilesStore.ExtractSingle into a temp folder outside the workspace, the saved file is
re-read from disk and hashed, and the sample file is deleted. Writes only under the system temp
folder and the named output files.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$OutSummary = '',
    [string]$OutSamplesCsv = '',
    [string]$OutFamiliesCsv = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Inventory = [IO.Path]::GetFullPath($Inventory)
$Rom = [IO.Path]::GetFullPath($Rom)
$Workspace = [IO.Path]::GetFullPath($Workspace)
foreach ($required in @($Inventory, $Rom)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Not found: $required" }
}
if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs', 'tests/agent1/DqixUniversalAccessProbe.cs')
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
}
if (-not ('Dqix.Working.DqixUniversalAccessProbe' -as [type])) {
    Add-Type -Path (Join-Path $repo 'tests/agent1/DqixUniversalAccessProbe.cs') -ReferencedAssemblies System.Drawing, System.Windows.Forms, System.Core, System.Web.Extensions
}

function Get-Sha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $hash = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
    return [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
}

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$tempRoot = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'dqix-raw-audit-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tempRoot)
try {
    $result = [Dqix.Working.DqixUniversalAccessProbe]::Run($inv, $Rom, $Workspace, $tempRoot)
} finally {
    try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force } } catch { }
}

function CsvCell($value) {
    $text = if ($null -eq $value) { '' } else { [string]$value }
    return '"' + ($text -replace '"', '""') + '"'
}

if ($OutSamplesCsv -ne '') {
    $OutSamplesCsv = [IO.Path]::GetFullPath($OutSamplesCsv)
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('family,format,layer,depth,identification,parsing,duplicate,confidence,resource_id,original_path,size,status,saved_sha256,inventory_sha256,error')
    foreach ($s in $result.Samples) {
        $cells = @($s.Family, $s.Format, $s.Layer, [string]$s.Depth, $s.IdentificationStatus, $s.ParsingStatus, [string]$s.Duplicate, $s.DetectionConfidence,
            $s.ResourceId, $s.OriginalPath, [string]$s.Size, $s.Status, $s.SavedSHA256, $s.InventorySHA256, $s.Error)
        $lines.Add((($cells | ForEach-Object { CsvCell $_ }) -join ','))
    }
    $dir = Split-Path -Parent $OutSamplesCsv
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllLines($OutSamplesCsv, $lines, (New-Object Text.UTF8Encoding($false)))
}
if ($OutFamiliesCsv -ne '') {
    $OutFamiliesCsv = [IO.Path]::GetFullPath($OutFamiliesCsv)
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('family,rows,read_hash_verified,read_failures,sample_rows,sample_pass,sample_fail,sample_bytes')
    foreach ($f in $result.Families) {
        $lines.Add(($f.Family, [string]$f.Rows, [string]$f.ReadHashVerified, [string]$f.Failures,
            [string]$f.SampleRows, [string]$f.SamplePass, [string]$f.SampleFail, [string]$f.SampleBytes) -join ',')
    }
    $dir = Split-Path -Parent $OutFamiliesCsv
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllLines($OutFamiliesCsv, $lines, (New-Object Text.UTF8Encoding($false)))
}

$summary = [ordered]@{
    Tool = 'Measure-DqixUniversalRawExport.ps1'
    Inventory = $Inventory
    InventorySHA256 = Get-Sha256 $Inventory
    Rom = $Rom
    RomSHA256 = Get-Sha256 $Rom
    Workspace = $Workspace
    TotalRows = $result.TotalRows
    SizeVerified = $result.SizeVerified
    ReadHashVerified = $result.ReadHashVerified
    ReadFailures = $result.ReadFailures
    TotalBytesHashed = $result.TotalBytesHashed
    Strata = $result.Strata
    SampleRows = $result.SampleRows
    SamplePass = $result.SamplePass
    SampleFail = $result.SampleFail
    SampleBytes = $result.SampleBytes
    ReadElapsedMs = $result.ReadElapsedMs
    ExtractElapsedMs = $result.ExtractElapsedMs
    NoPanelNonGapRows = $result.NoPanelNonGapRows
    NoPanelMetadataOk = $result.NoPanelMetadataOk
    NoPanelHexOk = $result.NoPanelHexOk
    NoPanelExtractPass = $result.NoPanelExtractPass
    NoPanelExtractFail = $result.NoPanelExtractFail
    NoPanelBytes = $result.NoPanelBytes
    NoPanelReasons = @($result.NoPanelReasons)
    FirstFailures = @($result.FirstFailures)
    Families = @($result.Families | ForEach-Object {
        [ordered]@{ Family = $_.Family; Rows = $_.Rows; ReadHashVerified = $_.ReadHashVerified; ReadFailures = $_.Failures
            SampleRows = $_.SampleRows; SamplePass = $_.SamplePass; SampleFail = $_.SampleFail; SampleBytes = $_.SampleBytes }
    })
}
$json = $summary | ConvertTo-Json -Depth 6
if ($OutSummary -ne '') {
    $OutSummary = [IO.Path]::GetFullPath($OutSummary)
    $dir = Split-Path -Parent $OutSummary
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($OutSummary, $json, (New-Object Text.UTF8Encoding($false)))
}
Write-Output $json
