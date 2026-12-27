<# .SYNOPSIS
Headless test for the converted-export SHA-256 provenance check (review defect B).

.DESCRIPTION
Builds a tiny synthetic NDS ROM and inventory under %TEMP% and runs the real All Files page
single and batch converted export paths. The inventory ROM digest is correct in every case.
The mismatch case gives the row a wrong member digest (the ROM digest in place of the 64-byte
member digest). Both single and batch exports must refuse the row, name the hash mismatch, and
leave no destination files. The matching case is a positive control and must record the
computed member hash in provenance.json.

Run with Windows PowerShell 5.1 -STA:
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Test-DqixConvertedExportHashCheck.ps1
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$TestRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$Root) { $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-agent1-hash-check-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) {
    if ([String]::IsNullOrWhiteSpace($env:DQIX_COMPILE_CACHE)) { $env:DQIX_COMPILE_CACHE = Join-Path ([IO.Path]::GetTempPath()) 'dqix-agent1-compile-cache' }
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) { throw 'The All Files page types did not compile.' }

$checks = 0
function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw ('FAIL: ' + $Message) }
    $script:checks++
    Write-Host ('PASS: ' + $Message)
}
function Sha256-Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Write-U32([byte[]]$Buffer, [int]$Offset, [long]$Value) {
    $bytes = [BitConverter]::GetBytes([uint32]($Value -band 0xFFFFFFFF))
    [Array]::Copy($bytes, 0, $Buffer, $Offset, 4)
}
function New-SyntheticRom([string]$Path, [byte[]]$Member) {
    $fatOffset = 0x200
    $fntOffset = 0x208
    $fntSize = 0x20
    $dataStart = 0x240
    if (($dataStart % 0x200) -ne 0) { $dataStart += 0x200 - ($dataStart % 0x200) }
    $bytes = New-Object 'byte[]' ($dataStart + $Member.Length)
    [Text.Encoding]::ASCII.GetBytes('DQIXTEST    ').CopyTo($bytes, 0)
    [Text.Encoding]::ASCII.GetBytes('YDQE').CopyTo($bytes, 12)
    [Text.Encoding]::ASCII.GetBytes('01').CopyTo($bytes, 16)
    Write-U32 $bytes 0x40 $fntOffset
    Write-U32 $bytes 0x44 $fntSize
    Write-U32 $bytes 0x48 $fatOffset
    Write-U32 $bytes 0x4C 8
    Write-U32 $bytes ($fntOffset + 4) 0x00010000
    Write-U32 $bytes $fatOffset $dataStart
    Write-U32 $bytes ($fatOffset + 4) ($dataStart + $Member.Length)
    [Array]::Copy($Member, 0, $bytes, $dataStart, $Member.Length)
    [IO.File]::WriteAllBytes($Path, $bytes)
    return (Sha256-Bytes $bytes)
}
function New-InventoryFile([string]$Path, [string]$RomSha, [string]$MemberSha, [int]$Size) {
    $json = @"
{
  "SchemaVersion": 1,
  "Kind": "dqix-universal-resource-inventory",
  "RomSHA256": "$RomSha",
  "Entries": [
    {"ResourceId": "fat:0", "OriginalFilename": "member.bin", "OriginalPath": "data/member.bin", "SourceContainer": "", "DetectedFormat": "CODE", "DetectionConfidence": "none", "ResourceCategory": "code", "ParentResourceId": "", "ExtractionAvailability": "on-demand", "ParsingStatus": "not-attempted", "IdentificationStatus": "identified", "Size": $Size, "SHA256": "$MemberSha", "Signature": "", "ParseMessage": "", "DuplicateOf": "", "Depth": 0, "Layer": "", "Note": "", "Offset": 0, "CompressedSize": 0, "DecompressedSize": -1, "ChildCount": 0, "WorkspacePath": ""}
  ]
}
"@
    [IO.File]::WriteAllText($Path, $json, (New-Object Text.UTF8Encoding($false)))
}
function Assert-NoFiles([string]$Path, [string]$Message) {
    $empty = (-not (Test-Path -LiteralPath $Path)) -or (@(Get-ChildItem -LiteralPath $Path -Force).Count -eq 0)
    Check $empty $Message
}

$member = [byte[]](0..63)
$memberSha = Sha256-Bytes $member
$romDir = Join-Path $run 'roms'
[void][IO.Directory]::CreateDirectory($romDir)
$rom = Join-Path $romDir 'member.nds'
$romSha = New-SyntheticRom $rom $member
Check ($romSha -ne $memberSha) 'fixture has distinct ROM and member SHA-256 digests'

$cases = @(
    @{ Name = 'single'; Batch = $false },
    @{ Name = 'batch'; Batch = $true }
)
foreach ($case in $cases) {
    $dir = Join-Path $run $case.Name
    [void][IO.Directory]::CreateDirectory($dir)
    foreach ($mode in @('matching', 'wrong-member-digest')) {
        $expected = if ($mode -eq 'matching') { $memberSha } else { $romSha }
        $inv = Join-Path $dir ($mode + '-inventory.json')
        New-InventoryFile $inv $romSha $expected $member.Length
        $dest = Join-Path $dir ($mode + '-out')
        $page = New-Object 'Dqix.Working.AllFilesPage'
        try {
            $page.SetInventoryPath($inv)
            Check ($page.LoadInventory($inv) -and $page.SelectRowById('fat:0')) ($case.Name + ' ' + $mode + ': inventory loads with the correct ROM hash')
            $page.SetRomPath($rom)
            $row = $page.CurrentRow
            Check ($row.SHA256 -eq $expected -and $page.Inventory.RomSHA256 -eq $romSha) ($case.Name + ' ' + $mode + ': ROM hash is correct and the row digest is the test value')
            if ($case.Batch) {
                $batch = $page.ExportConvertedBatch(@($row), $dest)
                Check ($batch.Rows.Count -eq 1 -and $batch.Failed -eq 0) ($case.Name + ' ' + $mode + ': one row processed')
                $item = $batch.Rows[0]
            }
            else {
                $batch = $null
                $item = $page.ExportConverted($row, $dest)
            }
            if ($mode -eq 'matching') {
                Check ($item.Status -eq 'pass' -and $item.SourceSHA256 -eq $memberSha) ($case.Name + ' matching: export passes and records the computed member SHA-256: status=' + $item.Status + ' source=' + $item.SourceSHA256 + ' message=' + $item.Message)
                if ($case.Batch) { Check ($batch.Written -eq 1 -and $batch.Refused -eq 0) ($case.Name + ' matching: batch writes one row: ' + $batch.Summary) }
                $provPath = Join-Path $item.Folder 'provenance.json'
                Check (Test-Path -LiteralPath $provPath -PathType Leaf) ($case.Name + ' matching: provenance.json is written')
                $proof = Get-Content -LiteralPath $provPath -Raw | ConvertFrom-Json
                Check ($proof.SourceSHA256 -ceq $memberSha) ($case.Name + ' matching: provenance records the computed member SHA-256, not the ROM digest')
            }
            else {
                Check ($item.Status -eq 'refused') ($case.Name + ' wrong member digest: export is refused: status=' + $item.Status + ' message=' + $item.Message)
                Check ($item.Message -match 'hash') ($case.Name + ' wrong member digest: refusal names the hash mismatch')
                Check ($item.Message -match 'fat:0') ($case.Name + ' wrong member digest: refusal names the resource')
                Check ($item.SourceSHA256 -eq $memberSha) ($case.Name + ' wrong member digest: result carries the computed input hash, never the recorded digest')
                if ($case.Batch) { Check ($batch.Written -eq 0 -and $batch.Refused -eq 1) ($case.Name + ' wrong member digest: batch writes nothing and refuses one row') }
                Assert-NoFiles $dest ($case.Name + ' wrong member digest: no destination files are left')
            }
        }
        finally { $page.Dispose() }
    }
}

Write-Host ("PASS: {0} checks. Converted export hash check holds for single and batch paths." -f $checks)
exit 0
