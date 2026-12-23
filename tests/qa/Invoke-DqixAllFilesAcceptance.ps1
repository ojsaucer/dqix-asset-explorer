<#
.SYNOPSIS
Real-data acceptance driver for the universal All Files page.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. It loads one prepared workspace's
UNIVERSAL_INVENTORY\universal-inventory.json through the compiled All Files page
(Dqix.Working.AllFilesPage, the same page source the app builds), shows it in an
off-screen host form and checks the user-facing workflow against the real ROM:

  - counts, all pages, search, every filter, nested navigation and breadcrumbs;
  - metadata details, hex inspection and range errors;
  - single, batch, unknown, wrapper-only, refused, gap, count+offset and nested
    container extraction, with each saved file re-read from disk and hashed;
  - duplicate filenames, pre-existing files, manifests, protected locations and
    other output collision handling;
  - malformed inventory files, refused resources and inaccessible ROM errors;
  - UI timer responsiveness while the inventory loads on its worker.

It writes only under -Out (a temporary work folder inside it is removed at the
end), never into the ROM, the workspace or the source tree. It does not measure
the fixed-name performance metrics; run the app's -PerformanceProbe for those.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass `
  -File tests\qa\Invoke-DqixAllFilesAcceptance.ps1 `
  -Inventory <workspace>\UNIVERSAL_INVENTORY\universal-inventory.json `
  -Workspace <workspace> -Rom <dqix.nds> -Exe <DQIXAssetExplorer.exe> -Out <evidence>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Inventory,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Exe = '',
    [Parameter(Mandatory = $true)][string]$Out
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Inventory = [IO.Path]::GetFullPath($Inventory)
$Workspace = [IO.Path]::GetFullPath($Workspace)
$Rom = [IO.Path]::GetFullPath($Rom)
$Out = [IO.Path]::GetFullPath($Out)
if ($Exe -ne '') { $Exe = [IO.Path]::GetFullPath($Exe) }
if (-not (Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (-not (Test-Path -LiteralPath $Rom -PathType Leaf)) { throw "ROM not found: $Rom" }
if ($Exe -ne '' -and -not (Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "Executable not found: $Exe" }
$summaryPath = Join-Path (Split-Path -Parent $Inventory) 'universal-inventory-summary.json'
if (-not (Test-Path -LiteralPath $summaryPath -PathType Leaf)) { throw "Inventory summary not found: $summaryPath" }
[void][IO.Directory]::CreateDirectory($Out)

$transcript = New-Object 'System.Collections.Generic.List[string]'
$checks = New-Object 'System.Collections.Generic.List[object]'
$errorReceipts = New-Object 'System.Collections.Generic.List[object]'
$hashRows = New-Object 'System.Collections.Generic.List[object]'
$obs = [ordered]@{}
$memory = [ordered]@{}
$workRoot = Join-Path $Out ('work-' + [Guid]::NewGuid().ToString('N'))
$failure = $null
$page = $null
$form = $null
$timer = $null

function Say([string]$Line) { $transcript.Add($Line); Write-Host $Line }
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name" }
}
function Observe([string]$Name, [double]$Ms) {
    $obs[$Name] = [math]::Round($Ms, 1)
    Say ('OBS|{0}|{1}' -f $Name, $obs[$Name])
}
function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $hash = $sha.ComputeHash($stream) } finally { $stream.Dispose(); $sha.Dispose() }
    return [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
}
function Get-BytesSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash($Bytes) } finally { $sha.Dispose() }
    return [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant()
}
function WorkingSetMb { return [math]::Round(([Diagnostics.Process]::GetCurrentProcess().WorkingSet64 / 1MB), 1) }
function Record-Memory([string]$Name) {
    $memory[$Name] = WorkingSetMb
    Say ('OBS|memory_{0}_mb|{1}' -f $Name, $memory[$Name])
}
function Refuse-Action([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $errorText = ''
    try { & $Action | Out-Null }
    catch {
        $errorText = $_.Exception.Message
        if ($_.Exception.InnerException) { $errorText = $errorText + ' ' + $_.Exception.InnerException.Message }
    }
    Assert "$Name is refused" ($errorText -ne '')
    if ($Pattern -ne '') { Assert "$Name refusal message matches" ($errorText -match $Pattern) }
    $errorReceipts.Add([pscustomobject]@{ Case = $Name; Message = $errorText })
    Say ('ERRORCASE|{0}|{1}' -f $Name, $errorText)
    return $errorText
}
function Decode-Bmd0([byte[]]$Bytes) {
    if ($Bytes.Length -lt 0x20) { throw 'BMD0 is shorter than its 32-byte header.' }
    $magic = [Text.Encoding]::ASCII.GetString($Bytes, 0, 4)
    if ($magic -ne 'BMD0') { throw "Not a BMD0 file: magic '$magic'." }
    $order = [BitConverter]::ToUInt16($Bytes, 4)
    if ($order -ne 0xFEFF) { throw "Unexpected BMD0 byte order mark: 0x$($order.ToString('X4'))." }
    $declared = [BitConverter]::ToUInt32($Bytes, 8)
    if ($declared -ne $Bytes.Length) { throw "BMD0 declared size $declared differs from saved length $($Bytes.Length)." }
    $headerSize = [BitConverter]::ToUInt16($Bytes, 12)
    $sections = [BitConverter]::ToUInt16($Bytes, 14)
    if ($headerSize -lt 0x10 -or $sections -lt 1 -or $sections -gt 8) { throw 'BMD0 header size or section count is invalid.' }
    return [pscustomobject]@{ Magic = $magic; Size = $declared; HeaderSize = $headerSize; Sections = $sections }
}
function Describe-Magic([byte[]]$Bytes) {
    if ($Bytes.Length -eq 0) { return 'empty' }
    $count = [Math]::Min(8, $Bytes.Length)
    $hex = ''
    for ($i = 0; $i -lt $count; $i++) { $hex += $Bytes[$i].ToString('X2') }
    $text = ''
    for ($i = 0; $i -lt $count; $i++) {
        $b = $Bytes[$i]
        if ($b -ge 32 -and $b -lt 127) { $text += [char]$b } else { $text += '.' }
    }
    return "bytes=$($Bytes.Length) magic=0x$hex ascii=$text"
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
}
Say ('Compiled All Files page helpers from commit tree: ' + $repo)

$fieldNames = @('OriginalFilename', 'ResourceId', 'SourceContainer', 'OriginalPath', 'Offset', 'CompressedSize', 'DecompressedSize',
    'DetectedFormat', 'DetectionConfidence', 'ResourceCategory', 'ParentResourceId', 'ChildCount', 'ExtractionAvailability',
    'ParsingStatus', 'IdentificationStatus', 'WorkspacePath', 'Size', 'SHA256', 'Signature', 'ParseMessage', 'DuplicateOf',
    'Depth', 'Layer', 'Note')

function Assert-Details($Row) {
    [void]$page.RevealRow($Row.ResourceId)
    Assert "metadata: row $($Row.ResourceId) is selected" ($null -ne $page.CurrentRow -and $page.CurrentRow.ResourceId -eq $Row.ResourceId)
    $missing = @($fieldNames | Where-Object { $page.DetailsText.IndexOf($_ + ': ', [StringComparison]::Ordinal) -lt 0 })
    Assert "metadata: row $($Row.ResourceId) shows all 24 fields" ($missing.Count -eq 0)
    Assert "metadata: row $($Row.ResourceId) shows its SHA-256, path and id" ($page.DetailsText.Contains($Row.SHA256) -and $page.DetailsText.Contains($Row.OriginalPath) -and $page.DetailsText.Contains($Row.ResourceId))
    if ($Row.IsRefused) { Assert "metadata: refused row $($Row.ResourceId) shows REFUSED and ParseMessage" ($page.DetailsText.Contains('[REFUSED]') -and $page.DetailsText.Contains('ParsingStatus: refused') -and $page.DetailsText.Contains('REFUSED: ' + $Row.ParseMessage)) }
    if ($Row.IsWrapperOnly) { Assert "metadata: wrapper row $($Row.ResourceId) shows WRAPPER-ONLY" ($page.DetailsText.Contains('[WRAPPER-ONLY]') -and $page.DetailsText.Contains('DetectionConfidence: wrapper-only')) }
    if ($Row.IsUnknown) { Assert "metadata: unknown row $($Row.ResourceId) shows UNKNOWN" ($page.DetailsText.Contains('[UNKNOWN]') -and $page.DetailsText.Contains('IdentificationStatus: unknown')) }
}

function Assert-Hex($Row, [long]$Offset, [int]$Length, [string]$Label) {
    [void]$page.RevealRow($Row.ResourceId)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $page.ShowBytes($Row, $Offset, $Length)
    $sw.Stop()
    $expected = [DqixResourceAccess]::ReadHexRange($Rom, $Row.ResourceId, $Offset, $Length)
    Assert "hex $($Row.ResourceId) $Label equals the shared read path" ($page.HexText -ceq $expected)
    if ($Row.Size -eq 0 -or $expected -eq '(empty file)') {
        Assert "hex $($Row.ResourceId) $Label reports empty bytes" ($page.HexText -eq '(empty file)' -and $page.HexLabelText.Contains('empty'))
    } else {
        Assert "hex $($Row.ResourceId) $Label label names offset and byte count" ($page.HexLabelText.StartsWith('Bytes 0x'))
        $sw2 = [Diagnostics.Stopwatch]::StartNew()
        $unused = [DqixResourceAccess]::ReadRange($Rom, $Row.ResourceId, $Offset, $Length)
        $sw2.Stop()
        Assert "hex $($Row.ResourceId) $Label first line has the true 8-hex-digit offset" ($page.HexText.StartsWith(('{0:X8}  ' -f $Offset)))
    }
    Observe ("hex_$($Row.ResourceId)_$Label") $sw.Elapsed.TotalMilliseconds
}

try {
    # ---- inputs and identities ----
    $romSize = (Get-Item -LiteralPath $Rom).Length
    $romHash = Get-FileSha256 $Rom
    $invHash = Get-FileSha256 $Inventory
    $invSize = (Get-Item -LiteralPath $Inventory).Length
    $summaryHash = Get-FileSha256 $summaryPath
    $summary = Get-Content -Raw -LiteralPath $summaryPath -Encoding UTF8 | ConvertFrom-Json
    $sum = $summary.Summary
    Say ("Input ROM: path={0} bytes={1} sha256={2}" -f $Rom, $romSize, $romHash)
    Say ("Input inventory: path={0} bytes={1} sha256={2}" -f $Inventory, $invSize, $invHash)
    Say ("Input summary: path={0} sha256={1}" -f $summaryPath, $summaryHash)
    Say ("Input workspace: {0}" -f $Workspace)
    Assert 'Inventory summary ROM SHA-256 matches the ROM file' ($summary.Rom.SHA256 -ieq $romHash)
    Assert 'Inventory summary ROM bytes match the ROM file' ([long]$summary.Rom.Bytes -eq $romSize)
    Assert 'Inventory summary schema is 1' ([int]$summary.SchemaVersion -eq 1)

    $exeVersion = @()
    $exeHash = ''
    if ($Exe -ne '') {
        $exeHash = Get-FileSha256 $Exe
        $exeVersion = @(& $Exe -Version 2>&1 | ForEach-Object { [string]$_ })
        Say ("Input executable: path={0} bytes={1} sha256={2}" -f $Exe, (Get-Item -LiteralPath $Exe).Length, $exeHash)
        foreach ($line in $exeVersion) { Say ('VERSION|' + $line) }
        $versionSha = @($exeVersion | Where-Object { $_ -match '^sha256:\s*(?<h>[0-9a-fA-F]{64})$' } | ForEach-Object { $Matches['h'].ToLowerInvariant() })
        Assert 'Executable -Version reports the SHA-256 of the file' ($versionSha.Count -eq 1 -and $versionSha[0] -eq $exeHash)
    }

    # ---- the page and the off-screen host ----
    $form = New-Object Windows.Forms.Form
    $form.Name = 'AllFilesPageAcceptanceHost'
    $form.ShowInTaskbar = $false
    $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object Drawing.Point(-20000, -20000)
    $form.Size = New-Object Drawing.Size(1360, 900)
    $page = [Dqix.Working.AllFilesPage]::new()
    $form.Controls.Add($page)
    [void]$form.Handle
    [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()

    Assert 'The page is a UserControl with Dock = Fill' ($page -is [Windows.Forms.UserControl] -and $page.Dock -eq [Windows.Forms.DockStyle]::Fill)
    Assert 'The page has its expected name' ($page.Name -eq 'AllFilesPage')
    $controlReport = $page.ControlReport()
    $missingControls = @([Dqix.Working.AllFilesPage]::MissingControls($controlReport))
    Assert 'ControlReport lists every required control' ($missingControls.Count -eq 0 -and ([Dqix.Working.AllFilesPage]::RequiredControls.Count -ge 25))
    foreach ($name in @('AllFilesPage', 'AllFilesSearch', 'AllFilesList', 'AllFilesDetails', 'AllFileOffset', 'AllFileLength',
            'ShowByteRange', 'AllFileHex', 'AllFilesBreadcrumbs', 'AllFilesSplit', 'AllFilesStatus', 'OpenInViewer', 'ExtractSelectedFiles')) {
        Assert "Control '$name' exists in the live page tree" (@($form.Controls.Find($name, $true)).Count -ge 1)
    }
    Assert 'Constructing the page does not load the inventory' (-not $page.IsLoaded -and $null -eq $page.Inventory -and $page.TotalCount -eq 0)
    Assert 'The lazy placeholder status is shown before load' ($page.StatusText -match 'open this tab')
    $page.SetWorkspace($Workspace)
    $expectedDefaultInventory = Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json'
    Assert 'The default inventory path is inside the workspace UNIVERSAL_INVENTORY folder' ($page.InventoryPath -ieq $expectedDefaultInventory)
    Assert 'The default inventory path is not the user temp folder' (-not $page.InventoryPath.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase))
    $page.SetRomPath($Rom)
    Assert 'The page exposes the ROM path it was given' ($page.RomPath -eq $Rom)
    Assert 'Setting inputs does not load the inventory' (-not $page.IsLoaded)

    # Export protection mirrors the app's startup registration.
    [DqixExportRules]::Reset()
    [DqixExportRules]::AllowFolder((Join-Path $Workspace 'Exports'))
    [DqixExportRules]::ProtectFolder($Workspace)
    [DqixExportRules]::ProtectFolder($repo)
    [DqixExportRules]::ProtectFile($Rom)

    [void][IO.Directory]::CreateDirectory($workRoot)

    # ---- inventory load on the worker, with UI timer responsiveness ----
    Record-Memory 'before_load'
    $script:accTicks = 0
    $script:accMaxGap = 0.0
    $script:accLastTick = [DateTime]::UtcNow
    $timer = New-Object Windows.Forms.Timer
    $timer.Interval = 25
    $timer.Add_Tick({
        $script:accTicks++
        $now = [DateTime]::UtcNow
        $gap = ($now - $script:accLastTick).TotalMilliseconds
        if ($gap -gt $script:accMaxGap) { $script:accMaxGap = $gap }
        $script:accLastTick = $now
    })
    $script:accLastTick = [DateTime]::UtcNow
    $timer.Start()
    $loadWatch = [Diagnostics.Stopwatch]::StartNew()
    $page.EnsureLoaded()
    while (-not $page.IsLoaded -and $loadWatch.ElapsedMilliseconds -lt 180000) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
        if (-not $page.IsLoading -and $loadWatch.ElapsedMilliseconds -gt 1000 -and -not $page.IsLoaded) { break }
    }
    $loadWatch.Stop()
    $timer.Stop()
    $timer.Dispose()
    $timer = $null
    if (-not $page.IsLoaded) { Say ('Load diagnostic: IsLoading={0} IsHandleCreated={1} Status={2}' -f $page.IsLoading, $page.IsHandleCreated, $page.StatusText) }
    Assert 'EnsureLoaded loads the inventory on a worker and applies it on the UI thread' ($page.IsLoaded -and $page.Inventory -ne $null)
    Say ("LOAD|wallMs={0}|pageLoadMs={1}|uiTicks={2}|uiMaxGapMs={3:0.0}" -f $loadWatch.ElapsedMilliseconds, $page.LoadMilliseconds, $script:accTicks, $script:accMaxGap)
    Assert 'The UI timer ticked during the inventory load' ($script:accTicks -ge 1)
    Assert 'No UI thread gap over 5000 ms during the inventory load' ($script:accMaxGap -lt 5000)
    Record-Memory 'after_load'

    # ---- counts and inventory reconciliation ----
    $rows = $page.Inventory.Entries
    Assert 'TotalCount matches the JSON entry count' ($page.TotalCount -eq $rows.Count)
    Assert 'TotalCount matches the summary TotalEntries' ($page.TotalCount -eq [int]$sum.TotalEntries)
    Assert 'UnknownCount matches the summary UnknownEntries' ($page.UnknownCount -eq [int]$sum.UnknownEntries)
    Assert 'RefusedCount matches the summary RefusedEntries' ($page.RefusedCount -eq [int]$sum.RefusedEntries)
    Assert 'VisibleCount starts at every entry' ($page.VisibleCount -eq $page.TotalCount)
    Assert 'Layer sum reconciles to TotalEntries' (([int]$sum.Layers.RomFiles + [int]$sum.Layers.ArchiveMembers + [int]$sum.Layers.NonFatRegions + [int]$sum.Layers.Gaps) -eq $page.TotalCount)
    Assert 'Duplicate occurrences equal TotalEntries - UniqueContents' ([int]$sum.DuplicateOccurrences -eq ($page.TotalCount - [int]$sum.UniqueContents))
    Assert 'Containers discovered equal opened plus refused' (([int]$sum.Containers.Opened + [int]$sum.Containers.Refused) -eq [int]$sum.Containers.Discovered)
    Assert 'Byte partition covers the ROM with no overlap' ($sum.BytePartition.Matches -eq $true -and [long]$sum.BytePartition.OverlapBytes -eq 0 -and (([long]$sum.BytePartition.CoveredBytes + [long]$sum.BytePartition.GapBytes) -eq [long]$sum.BytePartition.RomBytes))

    $expected = @{ SearchNsbmd = 0; CategoryModel = 0; FormatNARC = 0; FormatCountOffset = 0; ExtNsbmd = 0; ContainerROM = 0
        StatusUnknown = 0; ExtractionWorkspace = 0; ModelNsbmd = 0; WrapperOnly = 0; Duplicate = 0; Members = 0; Gaps = 0
        Unknown = 0; Refused = 0 }
    $shaSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $firstByName = @{}
    $dupNameA = $null
    $dupNameB = $null
    for ($i = 0; $i -lt $rows.Count; $i++) {
        $r = $rows[$i]
        [void]$shaSet.Add($r.SHA256)
        if ($r.IsUnknown) { $expected.Unknown++ }
        if ($r.IsRefused) { $expected.Refused++ }
        if ($r.IsWrapperOnly) { $expected.WrapperOnly++ }
        if ($r.DuplicateOf -ne '') { $expected.Duplicate++ }
        if ($r.Layer -ieq 'member') { $expected.Members++ }
        if ($r.Layer -ieq 'gap') { $expected.Gaps++ }
        if ($r.ResourceCategory -ieq 'model') { $expected.CategoryModel++ }
        if ($r.DetectedFormat -ieq 'NARC') { $expected.FormatNARC++ }
        if ($r.DetectedFormat -ieq 'CountOffset') { $expected.FormatCountOffset++ }
        if ($r.Extension -eq '.nsbmd') { $expected.ExtNsbmd++ }
        if ($r.SourceContainer -ieq 'ROM') { $expected.ContainerROM++ }
        if ($r.IdentificationStatus -ieq 'unknown') { $expected.StatusUnknown++ }
        if ($r.ExtractionAvailability -ieq 'workspace') { $expected.ExtractionWorkspace++ }
        if ($r.ResourceCategory -ieq 'model' -and $r.Extension -eq '.nsbmd') { $expected.ModelNsbmd++ }
        $hit = ($r.OriginalPath.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
            ($r.SourceContainer.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
            ($r.OriginalFilename.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0)
        if ($hit) { $expected.SearchNsbmd++ }
        if ($dupNameA -eq $null -and $r.OriginalFilename -ne '' -and $r.Size -gt 0 -and $r.Size -le 65536) {
            $key = $r.OriginalFilename.ToLowerInvariant()
            if ($firstByName.ContainsKey($key)) {
                $other = $firstByName[$key]
                if ($other.ResourceId -ne $r.ResourceId -and $other.OriginalPath -ne $r.OriginalPath) {
                    $dupNameA = $other
                    $dupNameB = $r
                }
            } else { $firstByName[$key] = $r }
        }
    }
    Assert 'WrapperOnlyCount matches the independent row count' ($page.WrapperOnlyCount -eq $expected.WrapperOnly)
    Assert 'DuplicateOf rows equal the summary DuplicateOccurrences' ($expected.Duplicate -eq [int]$sum.DuplicateOccurrences)
    Assert 'Member rows equal the summary Layers.ArchiveMembers' ($expected.Members -eq [int]$sum.Layers.ArchiveMembers)
    Assert 'Gap rows equal the summary Layers.Gaps' ($expected.Gaps -eq [int]$sum.Layers.Gaps)
    Assert 'Distinct SHA-256 values equal the summary UniqueContents' ($shaSet.Count -eq [int]$sum.UniqueContents)
    Assert 'Unknown rows equal the summary UnknownEntries' ($expected.Unknown -eq [int]$sum.UnknownEntries)
    Assert 'Refused rows equal the summary RefusedEntries' ($expected.Refused -eq [int]$sum.RefusedEntries)
    Assert 'A duplicate filename pair exists for collision checks' ($null -ne $dupNameA -and $null -ne $dupNameB)
    Say ("COUNTS|total={0}|unknown={1}|refused={2}|wrapperOnly={3}|duplicateOccurrences={4}|uniqueContents={5}|containers={6}" -f $page.TotalCount, $page.UnknownCount, $page.RefusedCount, $page.WrapperOnlyCount, $expected.Duplicate, $shaSet.Count, [int]$sum.Containers.Discovered)

    # ---- known real-ROM rows and the page tree ----
    $flat = $page.Inventory.Find('fat:35')
    Assert 'Known flat SPR row fat:35 exists with its inventory identity' ($null -ne $flat -and $flat.DetectedFormat -eq 'SPR' -and $flat.Size -eq 494 -and $flat.SHA256 -eq '3151196a8ae97b413ec9d5850e001a3ea298fc5777959a40fe3ee8efc1f2c9a4' -and $flat.Layer -eq 'rom' -and $flat.Depth -eq 0)
    $nestedMember = $page.Inventory.Find('fat:1475!34!3')
    Assert 'Known nested BMD0 row fat:1475!34!3 exists with its inventory identity' ($null -ne $nestedMember -and $nestedMember.DetectedFormat -eq 'BMD0' -and $nestedMember.Size -eq 3676 -and $nestedMember.SHA256 -eq '7d3a1803ee289d6f964a637e318a04eb4d21f7c7676a5ee87d91a50ea65ad28d' -and $nestedMember.Depth -eq 2 -and $nestedMember.Layer -eq 'member')
    $container = $page.Inventory.Find('fat:42')
    Assert 'Known container row fat:42 exists with its inventory identity' ($null -ne $container -and $container.DetectedFormat -eq 'GPC2' -and $container.Size -eq 15192 -and $container.SHA256 -eq 'e18769fa3306dc11b73b86243144e577d50bf9b3643dc8b7de6b8fe329d5225d' -and $container.ChildCount -eq 1 -and $container.ParsingStatus -eq 'parsed')
    $nestedContainer = $page.Inventory.Find('fat:42!0')
    Assert 'Known nested container row fat:42!0 exists with its inventory identity' ($null -ne $nestedContainer -and $nestedContainer.DetectedFormat -eq 'PAC' -and $nestedContainer.Size -eq 22288 -and $nestedContainer.SHA256 -eq 'caef29efbd790df4a4bd6a4c29d494e774e8edf5c870dec57f65b93ede8fe414' -and $nestedContainer.ChildCount -eq 9 -and $nestedContainer.ParentResourceId -eq 'fat:42')
    $countOffset = $page.Inventory.Find('fat:7514!0')
    Assert 'Known count+offset container row fat:7514!0 exists with 17 child rows' ($null -ne $countOffset -and $countOffset.DetectedFormat -eq 'CountOffset' -and $countOffset.ChildCount -eq 17 -and $countOffset.Size -eq 7516 -and $countOffset.ParsingStatus -eq 'parsed')
    $countOffsetChild = $page.Inventory.Find('fat:7514!0!0')
    Assert 'Count+offset child row fat:7514!0!0 exists with a fallback name' ($null -ne $countOffsetChild -and $countOffsetChild.ParentResourceId -eq 'fat:7514!0' -and $countOffsetChild.OriginalFilename -eq '0000.bin' -and $countOffsetChild.Size -eq 38 -and $countOffsetChild.SHA256 -eq 'c27d3eba16229ee8a275c346b094e42a2b649a0330cb489dc6d18a419c47f6af' -and $countOffsetChild.IdentificationStatus -eq 'unknown')
    $unknownRow = $page.Inventory.Find('fat:1475!52')
    Assert 'Known unknown row fat:1475!52 exists as an opaque member' ($null -ne $unknownRow -and $unknownRow.IdentificationStatus -eq 'unknown' -and $unknownRow.DetectedFormat -eq 'unknown' -and $unknownRow.ResourceCategory -eq 'unknown' -and $unknownRow.Size -eq 7428 -and $unknownRow.SHA256 -eq '6d55f847517dcaa5b1e3eb6503c7ee2b5e629b8cac281457cc09c415615fb891' -and $unknownRow.Layer -eq 'member')
    $wrapperRow = $page.Inventory.Find('fat:4974!0')
    Assert 'Known wrapper-only row fat:4974!0 exists' ($null -ne $wrapperRow -and $wrapperRow.DetectionConfidence -eq 'wrapper-only' -and $wrapperRow.DetectedFormat -eq 'LZ10' -and $wrapperRow.Size -eq 144 -and $wrapperRow.SHA256 -eq 'd92d284ed0e6d80b8e97081493a2e808b59ba2bc2eb803a3f47dfe6d04045582')
    $refusedRow = $page.Inventory.Find('fat:5473!0')
    Assert 'Known refused row fat:5473!0 exists with its refusal message' ($null -ne $refusedRow -and $refusedRow.IsRefused -and $refusedRow.DetectedFormat -eq 'BMED' -and $refusedRow.Size -eq 160 -and $refusedRow.SHA256 -eq 'e0d455299a97fed0efc35c8839e49fb1490d02656f58056a1480bb2a27d0bd4f' -and $refusedRow.ParseMessage -eq 'refused: type byte is not LZ10.')
    $gapRow = $page.Inventory.Find('gap:0x00000200')
    Assert 'Known gap row gap:0x00000200 exists as unreferenced unknown bytes' ($null -ne $gapRow -and $gapRow.Layer -eq 'gap' -and $gapRow.ResourceCategory -eq 'unreferenced' -and $gapRow.Size -eq 15872 -and $gapRow.SHA256 -eq '34b5967471aa480e7634bb7cbd5efc8a7b2c234306ed836cd789eb5448b1cfbf')
    $emptyRow = $page.Inventory.Find('region:arm7-overlay-table')
    $emptySha = Get-BytesSha256 ([byte[]]@())
    Assert 'Known zero-byte row region:arm7-overlay-table exists' ($null -ne $emptyRow -and $emptyRow.Size -eq 0 -and $emptyRow.SHA256 -eq $emptySha)
    $dupPrimary = $page.Inventory.Find('fat:7')
    $dupSecond = $page.Inventory.Find('fat:18')
    Assert 'Known duplicate occurrence pair fat:7 and fat:18 exists' ($null -ne $dupPrimary -and $null -ne $dupSecond -and $dupSecond.DuplicateOf -eq 'fat:7' -and $dupSecond.SHA256 -eq $dupPrimary.SHA256 -and $dupPrimary.DuplicateOf -eq '')
    Assert 'Duplicate filename rows exist for single-folder collision checks' ($null -ne $dupNameA -and $null -ne $dupNameB -and ([Dqix.Working.DqixAllFilesStore]::SafeFileName($dupNameA)) -ieq ([Dqix.Working.DqixAllFilesStore]::SafeFileName($dupNameB)))
    Say ("DUPNAME|a={0}({1})|b={2}({3})|file={4}" -f $dupNameA.ResourceId, $dupNameA.OriginalPath, $dupNameB.ResourceId, $dupNameB.OriginalPath, $dupNameA.OriginalFilename)

    # ---- paging and full browse ----
    Assert 'PageSize is 500' ($page.PageSizeValue -eq 500)
    $expectedPageCount = [int][Math]::Ceiling($page.TotalCount / 500.0)
    Assert 'PageCount matches the row count' ($page.PageCount -eq $expectedPageCount)
    $firstPageRows = @($page.CurrentPageRows())
    Assert 'The list holds one page of 500 rows, not every entry' ($firstPageRows.Count -eq 500)
    Assert 'Page label names the first page range' ($page.PageLabel -eq (('1-' + $firstPageRows.Count + ' of ' + $page.TotalCount)))
    $pageChangeSw = [Diagnostics.Stopwatch]::StartNew()
    $page.GoToPage(1)
    $pageChangeSw.Stop()
    Observe 'page_change_to_2' $pageChangeSw.Elapsed.TotalMilliseconds
    $pageTwoRows = @($page.CurrentPageRows())
    Assert 'Page 2 shows the next 500 rows' ($pageTwoRows.Count -eq 500 -and $pageTwoRows[0].ResourceId -eq $rows[500].ResourceId)
    $page.GoToPage($page.PageCount - 1)
    $lastPageCount = $page.TotalCount - (($page.PageCount - 1) * 500)
    Assert 'Last page holds only the remaining rows' (@($page.CurrentPageRows()).Count -eq $lastPageCount)
    $browseSw = [Diagnostics.Stopwatch]::StartNew()
    $browsedRows = 0
    $browseMismatch = 0
    for ($p = 0; $p -lt $page.PageCount; $p++) {
        $page.GoToPage($p)
        $current = @($page.CurrentPageRows())
        $browsedRows += $current.Count
        if ($current.Count -gt 0 -and $current[0].ResourceId -ne $rows[$p * 500].ResourceId) { $browseMismatch++ }
        if ($p -lt ($page.PageCount - 1) -and $current.Count -ne 500) { $browseMismatch++ }
    }
    $browseSw.Stop()
    Observe 'browse_all_pages' $browseSw.Elapsed.TotalMilliseconds
    Assert 'Browsing all pages reaches every inventory row once' ($browsedRows -eq $page.TotalCount -and $browseMismatch -eq 0)
    $page.GoToPage(0)
    Assert 'Returning to page 1 restores the first page label' ($page.PageLabel -eq (('1-500 of ' + $page.TotalCount)))
    Record-Memory 'after_browse'

    # ---- search ----
    $page.ResetFilters()
    $searchSw = [Diagnostics.Stopwatch]::StartNew()
    $page.SearchText = 'nsbmd'
    $searchSw.Stop()
    Assert 'Search nsbmd count matches the independent row count' ($page.VisibleCount -eq $expected.SearchNsbmd -and $expected.SearchNsbmd -gt 0)
    Observe 'search_nsbmd' $searchSw.Elapsed.TotalMilliseconds
    $page.SearchText = 'NSBMD'
    Assert 'Search is case-insensitive' ($page.VisibleCount -eq $expected.SearchNsbmd)
    $page.SearchText = ''
    Assert 'Clearing search restores every entry' ($page.VisibleCount -eq $page.TotalCount)
    $page.SearchText = 'al_qu.spr'
    Assert 'Search finds fat:35 by filename' ($page.VisibleCount -ge 1 -and $page.SelectRowById('fat:35') -and $page.CurrentRow.ResourceId -eq 'fat:35')
    $page.SearchText = 'zzzz_no_such_resource'
    Assert 'Search with no match shows zero rows, one empty page label and the no-match text' ($page.VisibleCount -eq 0 -and $page.PageCount -eq 1 -and $page.PageLabel -eq 'no rows' -and $page.DetailsText -match 'No entry matches')
    $page.SearchText = ''
    Assert 'Clearing a no-match search restores every entry' ($page.VisibleCount -eq $page.TotalCount)

    # ---- filters ----
    $filterTimer = {
        param([scriptblock]$Setter)
        $sw = [Diagnostics.Stopwatch]::StartNew()
        & $Setter
        $sw.Stop()
        return $sw.Elapsed.TotalMilliseconds
    }
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetCategory('model') }
    Assert 'Category filter model count matches the independent row count' ($page.VisibleCount -eq $expected.CategoryModel -and $page.CategoryFilterValue -eq 'model')
    Observe 'filter_category_model' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetFormat('NARC') }
    Assert 'Detected format filter NARC count matches the independent row count' ($page.VisibleCount -eq $expected.FormatNARC -and $page.FormatFilterValue -ieq 'NARC')
    Assert 'Filtered list rows all carry the NARC format' (@($page.CurrentPageRows() | Where-Object { $_.DetectedFormat -ne 'NARC' }).Count -eq 0)
    Observe 'filter_format_narc' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetFormat('CountOffset') }
    Assert 'Detected format filter CountOffset count is 5 and matches the inventory' ($page.VisibleCount -eq $expected.FormatCountOffset -and $page.VisibleCount -eq 5 -and $page.FormatFilterValue -ieq 'CountOffset')
    Assert 'The five count+offset rows are the tdata PAC containers' (@($page.CurrentPageRows() | Where-Object { $_.DetectedFormat -ne 'CountOffset' }).Count -eq 0 -and @($page.CurrentPageRows() | Where-Object { $_.ChildCount -ne 17 }).Count -eq 0)
    Observe 'filter_format_countoffset' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetExtension('.nsbmd') }
    Assert 'Extension filter .nsbmd count matches the independent row count' ($page.VisibleCount -eq $expected.ExtNsbmd -and $page.ExtensionFilterValue -ieq '.nsbmd')
    Observe 'filter_extension_nsbmd' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetContainer('ROM') }
    Assert 'Source container filter ROM count matches the independent row count' ($page.VisibleCount -eq $expected.ContainerROM -and $page.ContainerFilterValue -ieq 'ROM')
    Observe 'filter_container_rom' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetStatus('unknown') }
    Assert 'Identification status filter unknown count matches the independent row count' ($page.VisibleCount -eq $expected.StatusUnknown -and $page.StatusFilterValue -ieq 'unknown')
    Observe 'filter_status_unknown' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetExtraction('workspace') }
    Assert 'Extraction availability filter workspace count matches the independent row count' ($page.VisibleCount -eq $expected.ExtractionWorkspace -and $page.ExtractionFilterValue -ieq 'workspace')
    Observe 'filter_extraction_workspace' $ms
    $page.ResetFilters()
    $ms = & $filterTimer { $page.SetUnknownsOnly($true) }
    Assert 'Unknowns-only checkbox count matches the independent row count' ($page.VisibleCount -eq $expected.Unknown -and $page.VisibleCount -eq [int]$sum.UnknownEntries)
    $unknownFirst = @($page.CurrentPageRows())
    Assert 'Unknowns-only first page rows are all unknown and marked [UNKNOWN]' ($unknownFirst.Count -eq 500 -and @($unknownFirst | Where-Object { -not $_.IsUnknown }).Count -eq 0 -and $unknownFirst[0].ToString().Contains('[UNKNOWN]'))
    Observe 'filter_unknowns_only' $ms
    $page.ResetFilters()
    $page.SetCategory('model')
    $page.SetExtension('.nsbmd')
    Assert 'Combined category and extension filter count matches the independent row count' ($page.VisibleCount -eq $expected.ModelNsbmd -and $page.VisibleCount -gt 0)
    $page.ResetFilters()
    Assert 'Reset filters restores every entry' ($page.VisibleCount -eq $page.TotalCount)
    [void](Refuse-Action 'Invalid filter value' { $page.SetFormat('NO_SUCH_FORMAT') } 'Unknown filter value: NO_SUCH_FORMAT')
    $page.ResetFilters()
    Assert 'A refused invalid filter keeps the full view' ($page.VisibleCount -eq $page.TotalCount)

    # ---- nested navigation and breadcrumbs ----
    Assert 'Breadcrumb starts at All entries' ($page.BreadcrumbText -eq 'All entries')
    $navSw = [Diagnostics.Stopwatch]::StartNew()
    Assert 'DrillInto opens GPC2 container fat:42' ($page.DrillInto($container) -and $page.Scope.ResourceId -eq 'fat:42')
    Assert 'fat:42 shows its one child row' ($page.VisibleCount -eq 1 -and $page.CurrentPageRows()[0].ResourceId -eq 'fat:42!0')
    Assert 'Breadcrumb names fat:42' ($page.BreadcrumbText.Contains('bg_cm_ec.gp2 [fat:42]') -and $page.BreadcrumbText.StartsWith('All entries > '))
    Assert 'DrillInto opens nested PAC container fat:42!0' ($page.DrillInto($nestedContainer) -and $page.Scope.ResourceId -eq 'fat:42!0')
    Assert 'fat:42!0 shows 9 children, all with that parent' ($page.VisibleCount -eq 9 -and @($page.CurrentPageRows() | Where-Object { $_.ParentResourceId -ne 'fat:42!0' }).Count -eq 0)
    Assert 'Breadcrumb includes every ancestor and the current node' ($page.BreadcrumbText.Contains('fat:42') -and $page.BreadcrumbText.Contains('bg_cm_ec.pac [fat:42!0]'))
    $page.SearchText = 'dummy_filter_that_matches_nothing_in_this_scope'
    Assert 'Search inside a nested scope filters only its children' ($page.VisibleCount -eq 0)
    $page.SearchText = ''
    Assert 'Clearing the nested search restores the 9 children' ($page.VisibleCount -eq 9)
    $page.ShowAllEntries()
    Assert 'ShowAllEntries clears scope and restores every entry' ($page.Scope -eq $null -and $page.VisibleCount -eq $page.TotalCount -and $page.BreadcrumbText -eq 'All entries')
    Assert 'DrillInto opens the depth-0 NARC fat:1475 (154 children)' ($page.DrillInto($page.Inventory.Find('fat:1475')) -and $page.VisibleCount -eq 154)
    Assert 'DrillInto opens the depth-1 NARC fat:1475!34 (4 children)' ($page.DrillInto($page.Inventory.Find('fat:1475!34')) -and $page.VisibleCount -eq 4 -and @($page.CurrentPageRows() | Where-Object { $_.ParentResourceId -ne 'fat:1475!34' }).Count -eq 0)
    Assert 'Deep breadcrumb includes fat:1475 > fat:1475!34' ($page.BreadcrumbText.Contains('btarc.nsarc [fat:1475]') -and $page.BreadcrumbText.Contains('eb0000.chr [fat:1475!34]'))
    Assert 'DrillInto opens count+offset container fat:7514!0' ($page.DrillInto($page.Inventory.Find('fat:7514!0')) -and $page.VisibleCount -eq 17)
    $offsetChildren = @($page.CurrentPageRows())
    Assert 'Count+offset children use parent!index ids and NNNN.bin names' (@($offsetChildren | Where-Object { $_.ResourceId -notmatch '^fat:7514!0!\d+$' }).Count -eq 0 -and @($offsetChildren | Where-Object { $_.OriginalFilename -notmatch '^\d{4}\.bin$' }).Count -eq 0)
    Assert 'DrillInto refuses a leaf row with its explicit message' (-not $page.DrillInto($flat) -and $page.StatusText -match 'is not a container \(ChildCount 0\)')
    $navSw.Stop()
    Observe 'nested_navigation_chain' $navSw.Elapsed.TotalMilliseconds
    $page.ShowAllEntries()

    # ---- metadata details for every state ----
    Assert-Details $flat
    Assert-Details $nestedMember
    Assert-Details $container
    Assert-Details $nestedContainer
    Assert-Details $countOffset
    Assert-Details $countOffsetChild
    Assert-Details $unknownRow
    Assert-Details $wrapperRow
    Assert-Details $refusedRow
    Assert-Details $gapRow
    Assert-Details $emptyRow
    Assert-Details $dupPrimary
    Assert-Details $dupSecond

    # ---- hex inspection ----
    Assert-Hex $flat 0 64 'first64'
    Assert-Hex $flat 16 32 'offset16'
    Assert-Hex $flat ($flat.Size - 1) 256 'eof_truncate'
    Assert-Hex $nestedMember 16 32 'offset16'
    Assert-Hex $container 0 64 'first64'
    Assert-Hex $nestedContainer 0 64 'first64'
    Assert-Hex $countOffset 0 32 'first32'
    Assert-Hex $countOffsetChild 0 38 'full'
    Assert-Hex $unknownRow 0 64 'first64'
    Assert-Hex $wrapperRow 0 64 'first64'
    Assert-Hex $refusedRow 0 64 'first64'
    Assert-Hex $gapRow 128 32 'offset128'
    Assert-Hex $emptyRow 0 16 'empty'
    [void]$page.RevealRow($flat.ResourceId)
    $offsetBox = $form.Controls.Find('AllFileOffset', $true)[0]
    $lengthBox = $form.Controls.Find('AllFileLength', $true)[0]
    $offsetBox.Text = '16'
    $lengthBox.Text = '32'
    $page.ShowSelectedRange()
    Assert 'ShowSelectedRange reads the offset and length boxes' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $flat.ResourceId, 16, 32))
    $offsetBox.Text = '0x10'
    $lengthBox.Text = '16'
    $page.ShowSelectedRange()
    Assert 'ShowSelectedRange accepts a 0x-hex offset' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $flat.ResourceId, 16, 16))
    $offsetBox.Text = '-1'; $lengthBox.Text = '16'
    $page.ShowSelectedRange()
    Assert 'ShowSelectedRange refuses a negative offset with its status line' ($page.StatusText -match 'offset must be a non-negative')
    $offsetBox.Text = '0'; $lengthBox.Text = '0'
    $page.ShowSelectedRange()
    Assert 'ShowSelectedRange refuses a non-positive length with its status line' ($page.StatusText -match 'length must be a positive integer')
    $offsetBox.Text = '0'; $lengthBox.Text = '256'

    # ---- hex and resource error messages ----
    [void]$page.RevealRow($flat.ResourceId)
    $page.ShowBytes($flat, -1, 4)
    Assert 'Negative offset surfaces the contract error' ($page.HexText -match 'Hex unavailable: Offset must not be negative' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $errorReceipts.Add([pscustomobject]@{ Case = 'Negative offset'; Message = $page.HexText })
    Say ('ERRORCASE|Negative offset|' + $page.HexText)
    $page.ShowBytes($flat, $flat.Size + 1, 4)
    Assert 'Past-end offset surfaces the contract error' ($page.HexText -match 'Hex unavailable: Offset is past the end of the resource')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Past-end offset'; Message = $page.HexText })
    Say ('ERRORCASE|Past-end offset|' + $page.HexText)
    $page.ShowBytes($flat, 0, 1048577)
    Assert 'Over-cap read surfaces the contract error' ($page.HexText -match 'Hex unavailable: Range read exceeds the per-call cap of 1048576 bytes')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Over-cap read'; Message = $page.HexText })
    Say ('ERRORCASE|Over-cap read|' + $page.HexText)
    $badRow = [Dqix.Working.DqixInventoryRow]::new(); $badRow.ResourceId = 'bogus'
    $page.ShowBytes($badRow, 0, 4)
    Assert 'Unknown ResourceId surfaces the contract error without hiding the current row' ($page.HexText -match 'Hex unavailable: Invalid resource id: bogus' -and $page.CurrentRow.ResourceId -eq $flat.ResourceId)
    $errorReceipts.Add([pscustomobject]@{ Case = 'Unknown ResourceId'; Message = $page.HexText })
    Say ('ERRORCASE|Unknown ResourceId|' + $page.HexText)
    $badSizeRow = [Dqix.Working.DqixInventoryRow]::new(); $badSizeRow.ResourceId = $flat.ResourceId; $badSizeRow.Size = $flat.Size + 1
    $page.ShowBytes($badSizeRow, 0, 4)
    Assert 'Size mismatch surfaces the validation error without hiding the row' ($page.HexText -match 'Hex unavailable: Resource size .* differs from the inventory Size')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Size mismatch'; Message = $page.HexText })
    Say ('ERRORCASE|Size mismatch|' + $page.HexText)
    $rangeRow = [Dqix.Working.DqixInventoryRow]::new(); $rangeRow.ResourceId = 'fat:999999'; $rangeRow.Size = 4
    $page.ShowBytes($rangeRow, 0, 4)
    Assert 'Out-of-range FAT index surfaces the contract error' ($page.HexText -match 'Hex unavailable: FAT file index 999999 is outside the ROM file count')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Out-of-range FAT index'; Message = $page.HexText })
    Say ('ERRORCASE|Out-of-range FAT index|' + $page.HexText)
    [void](Refuse-Action 'Container member index out of range' { [DqixResourceAccess]::ReadRange($Rom, 'fat:42!99', 0, 4) } 'Member index 99 is outside container member count')
    [void](Refuse-Action 'Count+offset member index out of range' { [DqixResourceAccess]::ReadRange($Rom, 'fat:7514!0!99', 0, 4) } 'Member index 99 is outside container member count')
    [void](Refuse-Action 'Malformed resource id' { [DqixResourceAccess]::ReadRange($Rom, 'fat:notanumber', 0, 4) } 'Invalid resource id')

    # ---- extraction and disk hash verification ----
    $rootOut = $workRoot
    function Export-Single-Check($Row, [string]$CaseName, [string]$Decoder) {
        $dir = Join-Path $rootOut ('single-' + $CaseName)
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) { [void][IO.Directory]::CreateDirectory($dir) }
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $result = $page.ExtractSingle($Row, $dir)
        $sw.Stop()
        Assert "$CaseName single extraction writes one file without failure" ($result.Written -eq 1 -and @($result.Failures).Count -eq 0)
        $saved = Join-Path $dir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($Row))
        Assert "$CaseName saved file exists at its sanitized name" (Test-Path -LiteralPath $saved -PathType Leaf)
        $savedLength = (Get-Item -LiteralPath $saved).Length
        $diskHash = Get-FileSha256 $saved
        $sourceBytes = [DqixResourceAccess]::ReadRange($Rom, $Row.ResourceId, 0, [int]$Row.Size)
        $sourceHash = Get-BytesSha256 $sourceBytes
        Assert "$CaseName saved file length equals inventory Size" ($savedLength -eq $Row.Size)
        Assert "$CaseName saved file re-read from disk has the inventory SHA-256" ($diskHash -ieq $Row.SHA256)
        Assert "$CaseName source bytes read through the shared path have the inventory SHA-256" ($sourceHash -ieq $Row.SHA256 -and $sourceBytes.Length -eq $Row.Size)
        Assert "$CaseName manifest line carries the disk SHA-256 and resource id" (@($result.Manifest).Count -eq 1 -and ([string]$result.Manifest[0]).StartsWith($diskHash, [StringComparison]::OrdinalIgnoreCase) -and ([string]$result.Manifest[0]).Contains($Row.ResourceId))
        $bytes = [IO.File]::ReadAllBytes($saved)
        $decoded = ''
        if ($Decoder -eq 'spr') {
            $sprite = [DqixGraphics]::ReadSprite($bytes)
            $decoded = "SPR frames=$($sprite.Frames.Count) palette=$($sprite.Palette.Length) version=$($sprite.Version)"
            Assert "$CaseName saved file decodes as SPR from disk" ($sprite.Frames.Count -ge 1 -and $sprite.Palette.Length -eq 16 -and $sprite.Version -eq 3)
        } elseif ($Decoder -eq 'bmd0') {
            $bmd = Decode-Bmd0 $bytes
            $decoded = "BMD0 sections=$($bmd.Sections) size=$($bmd.Size) headerSize=$($bmd.HeaderSize)"
            Assert "$CaseName saved file decodes as BMD0 from disk" ($bmd.Sections -eq 2 -and $bmd.Size -eq $bytes.Length -and $bmd.HeaderSize -eq 16)
        } elseif ($Decoder -eq 'gpc2') {
            $archive = [DqixGpcVerifier]::Read($bytes)
            $firstChild = $page.Inventory.Find($Row.ResourceId + '!0')
            $firstHash = Get-BytesSha256 ([byte[]]$archive.Members[0].Data)
            $decoded = "GPC2 members=$($archive.Members.Count) firstSha=$firstHash"
            Assert "$CaseName saved file decodes as GPC2 from disk and its first member hash equals the child inventory row" ($archive.Members.Count -eq $Row.ChildCount -and $null -ne $firstChild -and $firstHash -ieq $firstChild.SHA256)
        } elseif ($Decoder -eq 'countoffset') {
            if ($bytes.Length -lt 8) { throw "$CaseName count+offset container is shorter than 8 bytes." }
            $memberCount = [BitConverter]::ToUInt32($bytes, 0)
            $header = [long]4 + (4 * [long]$memberCount)
            Assert "$CaseName saved count+offset header matches its ChildCount" ($memberCount -eq $Row.ChildCount -and $header -le $bytes.Length)
            $previous = [long]$header
            $checked = 0
            for ($ci = 0; $ci -lt $memberCount; $ci++) {
                $start = [long][BitConverter]::ToUInt32($bytes, 4 + 4 * $ci)
                Assert "$CaseName count+offset entry $ci has a valid range" ($start -ge $header -and $start -le $bytes.Length -and $start -ge $previous)
                $child = $page.Inventory.Find($Row.ResourceId + '!' + $ci)
                $end = if ($ci + 1 -lt $memberCount) { [long][BitConverter]::ToUInt32($bytes, 4 + 4 * ($ci + 1)) } else { [long]$bytes.Length }
                $slice = New-Object byte[] ([int]($end - $start))
                [Array]::Copy($bytes, [int]$start, $slice, 0, $slice.Length)
                $childHash = Get-BytesSha256 $slice
                Assert "$CaseName count+offset child $ci matches its inventory row from disk" ($null -ne $child -and $slice.Length -eq $child.Size -and $childHash -ieq $child.SHA256)
                $checked++
                $previous = $start
            }
            $decoded = "CountOffset members=$checked offsets=$header..$($bytes.Length)"
        } elseif ($Decoder -eq 'empty') {
            $decoded = 'empty file'
            Assert "$CaseName saved empty file has the SHA-256 of empty bytes" ($bytes.Length -eq 0 -and $diskHash -eq $emptySha)
        } else {
            $decoded = Describe-Magic $bytes
        }
        $hashRows.Add([pscustomobject]@{
            Case = $CaseName; ResourceId = $Row.ResourceId; OriginalPath = $Row.OriginalPath; Layer = $Row.Layer; Depth = $Row.Depth
            Format = $Row.DetectedFormat; Size = $Row.Size; InventorySHA256 = $Row.SHA256
            SourceBytesSHA256 = $sourceHash; DiskReadSHA256 = $diskHash
            Match = ($diskHash -ieq $Row.SHA256 -and $sourceHash -ieq $Row.SHA256); Decode = $decoded
        })
        Observe ("single_export_$CaseName") $sw.Elapsed.TotalMilliseconds
        Say ("HASH|{0}|{1}|size={2}|inventory={3}|source={4}|disk={5}|match={6}|decode={7}" -f $CaseName, $Row.ResourceId, $Row.Size, $Row.SHA256, $sourceHash, $diskHash, ($diskHash -ieq $Row.SHA256 -and $sourceHash -ieq $Row.SHA256), $decoded)
        return $saved
    }

    $flatSaved = Export-Single-Check $flat 'flat_spr' 'spr'
    $nestedSaved = Export-Single-Check $nestedMember 'nested_bmd0' 'bmd0'
    $containerSaved = Export-Single-Check $container 'container_gpc2' 'gpc2'
    $nestedContainerSaved = Export-Single-Check $nestedContainer 'nested_pac' 'magic'
    $countOffsetSaved = Export-Single-Check $countOffset 'countoffset_container' 'countoffset'
    $countOffsetChildSaved = Export-Single-Check $countOffsetChild 'countoffset_child' 'magic'
    $unknownSaved = Export-Single-Check $unknownRow 'unknown_member' 'magic'
    $wrapperSaved = Export-Single-Check $wrapperRow 'wrapper_lz10' 'magic'
    $refusedSaved = Export-Single-Check $refusedRow 'refused_bmed' 'magic'
    $gapSaved = Export-Single-Check $gapRow 'gap_unreferenced' 'magic'
    $emptySaved = Export-Single-Check $emptyRow 'empty_region' 'empty'
    Record-Memory 'after_single'

    # ---- single overwrite and duplicate filename collisions ----
    $collisionDir = Join-Path $rootOut 'collision-single'
    $firstCollision = $page.ExtractSingle($flat, $collisionDir)
    $collisionFile = Join-Path $collisionDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($flat))
    Assert 'Collision check: first single extraction writes the flat file' ($firstCollision.Written -eq 1 -and (Test-Path -LiteralPath $collisionFile -PathType Leaf))
    $beforeHash = Get-FileSha256 $collisionFile
    $beforeWriteTime = (Get-Item -LiteralPath $collisionFile).LastWriteTimeUtc
    $overwrite = $page.ExtractSingle($flat, $collisionDir)
    Assert 'Single extraction refuses to overwrite an existing file' ($overwrite.Written -eq 0 -and @($overwrite.Failures).Count -eq 1 -and [string]$overwrite.Failures[0] -match 'already holds|already exists')
    Assert 'The refused overwrite left the existing file bytes and write time unchanged' ((Get-FileSha256 $collisionFile) -eq $beforeHash -and (Get-Item -LiteralPath $collisionFile).LastWriteTimeUtc -eq $beforeWriteTime)
    Assert 'The destination folder still holds only the one file' (@([IO.Directory]::GetFiles($collisionDir)).Count -eq 1)
    $dupDir = Join-Path $rootOut 'collision-duplicate-name'
    $dupA = $page.ExtractSingle($dupNameA, $dupDir)
    $dupFile = Join-Path $dupDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($dupNameA))
    Assert 'Duplicate filename check: the first row writes its file' ($dupA.Written -eq 1 -and (Test-Path -LiteralPath $dupFile -PathType Leaf))
    $dupHashBefore = Get-FileSha256 $dupFile
    $dupTimeBefore = (Get-Item -LiteralPath $dupFile).LastWriteTimeUtc
    $dupB = $page.ExtractSingle($dupNameB, $dupDir)
    Assert 'A second distinct row with the same filename is refused and does not overwrite' ($dupB.Written -eq 0 -and @($dupB.Failures).Count -eq 1 -and [string]$dupB.Failures[0] -match 'already holds|already exists' -and (Get-FileSha256 $dupFile) -eq $dupHashBefore -and (Get-Item -LiteralPath $dupFile).LastWriteTimeUtc -eq $dupTimeBefore)
    Say ("COLLISION|duplicate-filename|first={0}|second={1}|file={2}|keptSha={3}" -f $dupNameA.ResourceId, $dupNameB.ResourceId, $dupNameA.OriginalFilename, $dupHashBefore)
    $stageDir = Join-Path $rootOut 'materialize-collision'
    [void][IO.Directory]::CreateDirectory($stageDir)
    $stagedOne = $page.MaterializeRow($flat, $stageDir)
    $stagedTwo = $page.MaterializeRow($flat, $stageDir)
    Assert 'MaterializeRow never overwrites: the second call writes a new unique file' ($stagedOne -ne $stagedTwo -and (Test-Path -LiteralPath $stagedOne -PathType Leaf) -and (Test-Path -LiteralPath $stagedTwo -PathType Leaf) -and (Get-FileSha256 $stagedOne) -ieq $flat.SHA256 -and (Get-FileSha256 $stagedTwo) -ieq $flat.SHA256)
    Say ("MATERIALIZE|first={0}|second={1}" -f [IO.Path]::GetFileName($stagedOne), [IO.Path]::GetFileName($stagedTwo))

    # ---- batch extraction of 100 diverse rows ----
    $batchRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    $batchPaths = @{}
    $addBatch = {
        param($Row)
        if ($null -eq $Row -or $Row.Size -le 0 -or $Row.Size -gt 65536) { return }
        $rel = [Dqix.Working.DqixAllFilesStore]::SafeRelativePath($Row)
        $key = $rel.ToLowerInvariant()
        if ($batchPaths.ContainsKey($key)) { return }
        $batchPaths[$key] = $true
        $batchRows.Add($Row)
    }
    foreach ($sample in @($flat, $nestedMember, $container, $nestedContainer, $countOffset, $countOffsetChild, $unknownRow, $wrapperRow, $refusedRow, $gapRow, $dupPrimary, $dupSecond, $dupNameA, $dupNameB)) { & $addBatch $sample }
    for ($i = 0; $i -lt $rows.Count -and $batchRows.Count -lt 100; $i++) { & $addBatch $rows[$i] }
    Assert 'Batch sample has 100 unique rows' ($batchRows.Count -eq 100)
    $batchDir = Join-Path $rootOut 'batch-100'
    $batchSw = [Diagnostics.Stopwatch]::StartNew()
    $batch = $page.ExtractBatch($batchRows, $batchDir, 500)
    $batchSw.Stop()
    Assert 'Batch extraction writes all 100 files without failure' ($batch.Written -eq $batchRows.Count -and @($batch.Failures).Count -eq 0)
    $manifestPath = Join-Path $batchDir 'extraction-manifest.txt'
    Assert 'Batch writes extraction-manifest.txt' (Test-Path -LiteralPath $manifestPath -PathType Leaf)
    $manifestLines = [IO.File]::ReadAllLines($manifestPath)
    Assert 'Batch manifest has one line per written file' ($manifestLines.Count -eq $batchRows.Count)
    $hashSw = [Diagnostics.Stopwatch]::StartNew()
    $verifiedFiles = 0
    $batchBytes = 0
    $batchFirstHashes = @{}
    for ($i = 0; $i -lt $batchRows.Count; $i++) {
        $row = $batchRows[$i]
        $rel = [Dqix.Working.DqixAllFilesStore]::SafeRelativePath($row)
        $target = Join-Path $batchDir $rel
        Assert "Batch file $($row.ResourceId) exists under its safe relative path" (Test-Path -LiteralPath $target -PathType Leaf)
        $diskHash = Get-FileSha256 $target
        Assert "Batch file $($row.ResourceId) re-read from disk matches the inventory SHA-256" ($diskHash -ieq $row.SHA256)
        Assert "Batch manifest line $i names the disk SHA-256 and resource id" ($manifestLines[$i].StartsWith($diskHash, [StringComparison]::OrdinalIgnoreCase) -and $manifestLines[$i].Contains($row.ResourceId) -and $manifestLines[$i].Contains($rel.Replace('\', '/')))
        $batchBytes += (Get-Item -LiteralPath $target).Length
        $verifiedFiles++
    }
    $hashSw.Stop()
    Observe 'batch_export_100' $batchSw.Elapsed.TotalMilliseconds
    Observe 'hash_verify_batch_100' $hashSw.Elapsed.TotalMilliseconds
    $batchDupPresent = @($batchRows | Where-Object { $_.ResourceId -eq 'fat:7' }).Count -eq 1 -and @($batchRows | Where-Object { $_.ResourceId -eq 'fat:18' }).Count -eq 1
    Assert 'Batch kept both duplicate-content occurrences (fat:7 and fat:18) and wrote both' ($batchDupPresent -and (Get-FileSha256 (Join-Path $batchDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($dupPrimary)))) -ieq $dupPrimary.SHA256 -and (Get-FileSha256 (Join-Path $batchDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($dupSecond)))) -ieq $dupSecond.SHA256)
    Say ("BATCH|files={0}|bytes={1}|elapsedMs={2}|hashVerifyMs={3}" -f $verifiedFiles, $batchBytes, $batchSw.ElapsedMilliseconds, $hashSw.ElapsedMilliseconds)
    Record-Memory 'after_batch'

    # ---- batch duplicate filename rows in different folders ----
    $dupBatchDir = Join-Path $rootOut 'batch-duplicate-names'
    $dupBatchRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    $dupBatchRows.Add($dupNameA)
    $dupBatchRows.Add($dupNameB)
    $dupBatch = $page.ExtractBatch($dupBatchRows, $dupBatchDir, 10)
    Assert 'Batch writes two distinct rows with the same filename into different safe paths' ($dupBatch.Written -eq 2 -and @($dupBatch.Failures).Count -eq 0)
    $dupBatchPaths = @([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($dupNameA), [Dqix.Working.DqixAllFilesStore]::SafeRelativePath($dupNameB))
    Assert 'Duplicate filename batch paths differ and both files match their SHA-256' ($dupBatchPaths[0] -ine $dupBatchPaths[1] -and (Test-Path -LiteralPath (Join-Path $dupBatchDir $dupBatchPaths[0]) -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $dupBatchDir $dupBatchPaths[1]) -PathType Leaf) -and (Get-FileSha256 (Join-Path $dupBatchDir $dupBatchPaths[0])) -ieq $dupNameA.SHA256 -and (Get-FileSha256 (Join-Path $dupBatchDir $dupBatchPaths[1])) -ieq $dupNameB.SHA256)

    # ---- batch duplicate relative path (same row twice) ----
    $dupPathDir = Join-Path $rootOut 'batch-duplicate-path'
    $sameTwice = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    $sameTwice.Add($flat); $sameTwice.Add($flat)
    $sameResult = $page.ExtractBatch($sameTwice, $dupPathDir, 10)
    Assert 'Batch refuses a duplicate relative path in one batch and writes the row once' ($sameResult.Written -eq 1 -and @($sameResult.Failures).Count -eq 1 -and [string]$sameResult.Failures[0] -match 'duplicate relative path' -and [string]$sameResult.Failures[0].Contains($flat.ResourceId))
    Assert 'The duplicate-path refusal left one valid file and a one-line manifest' (@([IO.Directory]::GetFiles($dupPathDir, '*', [IO.SearchOption]::AllDirectories) | Where-Object { $_ -notlike '*extraction-manifest.txt' }).Count -eq 1 -and @([IO.File]::ReadAllLines((Join-Path $dupPathDir 'extraction-manifest.txt'))).Count -eq 1 -and (Get-FileSha256 (Join-Path $dupPathDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($flat)))) -ieq $flat.SHA256)

    # ---- batch pre-existing target collision ----
    $partialDir = Join-Path $rootOut 'batch-preexisting'
    $partialRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    for ($i = 0; $i -lt 3; $i++) { $partialRows.Add($batchRows[$i]) }
    $firstTarget = Join-Path $partialDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($partialRows[0]))
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $firstTarget))
    [IO.File]::WriteAllBytes($firstTarget, [byte[]]@(0xAA, 0xBB, 0xCC))
    $partial = $page.ExtractBatch($partialRows, $partialDir, 10)
    Assert 'Batch reports a pre-existing file as a failure and writes the others' ($partial.Written -eq 2 -and @($partial.Failures).Count -eq 1 -and [string]$partial.Failures[0] -match 'already exists' -and [string]$partial.Failures[0].Contains($partialRows[0].ResourceId))
    Assert 'Batch failure did not overwrite the pre-existing file' ((Get-Item -LiteralPath $firstTarget).Length -eq 3 -and ([IO.File]::ReadAllBytes($firstTarget))[0] -eq 0xAA -and ([IO.File]::ReadAllBytes($firstTarget))[1] -eq 0xBB -and ([IO.File]::ReadAllBytes($firstTarget))[2] -eq 0xCC)
    Assert 'Batch partial manifest records only the 2 written files' (@([IO.File]::ReadAllLines((Join-Path $partialDir 'extraction-manifest.txt'))).Count -eq 2)
    foreach ($i in @(1, 2)) {
        $t = Join-Path $partialDir ([Dqix.Working.DqixAllFilesStore]::SafeRelativePath($partialRows[$i]))
        Assert "Batch pre-existing check wrote row $i with the inventory SHA-256" ((Test-Path -LiteralPath $t -PathType Leaf) -and (Get-FileSha256 $t) -ieq $partialRows[$i].SHA256)
    }
    $partialAgain = $page.ExtractBatch($partialRows, $partialDir, 10)
    Assert 'A second batch into a folder that already holds the manifest is refused' ($partialAgain.Written -eq 0 -and @($partialAgain.Failures).Count -eq 1 -and [string]$partialAgain.Failures[0] -match 'already holds extraction-manifest\.txt' -and (Get-FileSha256 $firstTarget) -ne '' -and ([IO.File]::ReadAllBytes($firstTarget))[0] -eq 0xAA)
    $manifestDir = Join-Path $rootOut 'batch-manifest-exists'
    [void][IO.Directory]::CreateDirectory($manifestDir)
    $sentinelManifest = Join-Path $manifestDir 'extraction-manifest.txt'
    [IO.File]::WriteAllText($sentinelManifest, 'KEEP')
    $manifestRefusal = $page.ExtractBatch($partialRows, $manifestDir, 10)
    Assert 'Batch refuses a destination that already holds extraction-manifest.txt and writes nothing' ($manifestRefusal.Written -eq 0 -and @($manifestRefusal.Failures).Count -eq 1 -and [string]$manifestRefusal.Failures[0] -match 'already holds extraction-manifest\.txt' -and [IO.File]::ReadAllText($sentinelManifest) -eq 'KEEP' -and @([IO.Directory]::GetFiles($manifestDir)).Count -eq 1)
    $limitDir = Join-Path $rootOut 'batch-limit'
    $limited = $page.ExtractBatch($partialRows, $limitDir, 2)
    Assert 'Batch over its explicit limit is refused before writing' ($limited.Written -eq 0 -and @($limited.Failures).Count -eq 1 -and [string]$limited.Failures[0] -match 'exceeds the limit of 2' -and -not (Test-Path -LiteralPath $limitDir))
    $overLimitRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    for ($i = 0; $i -lt $rows.Count -and $overLimitRows.Count -lt 501; $i++) { if ($rows[$i].Size -gt 0 -and $rows[$i].Size -le 4096) { $overLimitRows.Add($rows[$i]) } }
    if ($overLimitRows.Count -eq 501) {
        $overLimit = $page.ExtractBatch($overLimitRows, (Join-Path $rootOut 'batch-501'))
        Assert 'Batch above the 500 file maximum is refused' ($overLimit.Written -eq 0 -and @($overLimit.Failures).Count -eq 1 -and [string]$overLimit.Failures[0] -match 'exceeds the limit of 500')
    }
    $emptyBatch = $page.ExtractBatch((New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'), (Join-Path $rootOut 'batch-empty'))
    Assert 'Empty batch is refused with its explicit message' ($emptyBatch.Written -eq 0 -and @($emptyBatch.Failures).Count -eq 1 -and [string]$emptyBatch.Failures[0] -match 'no rows are selected')

    # ---- protected and inaccessible destinations ----
    $insideWorkspace = $page.ExtractSingle($flat, $Workspace)
    Assert 'Single extraction refuses a destination inside the prepared workspace' ($insideWorkspace.Written -eq 0 -and @($insideWorkspace.Failures).Count -eq 1 -and [string]$insideWorkspace.Failures[0] -match 'inside a protected location' -and -not (Test-Path -LiteralPath (Join-Path $Workspace ([Dqix.Working.DqixAllFilesStore]::SafeFileName($flat)))))
    $repoDir = Join-Path $repo 'a3-should-not-be-created'
    $insideRepo = $page.ExtractSingle($flat, $repoDir)
    Assert 'Single extraction refuses a destination inside the application folder' ($insideRepo.Written -eq 0 -and @($insideRepo.Failures).Count -eq 1 -and [string]$insideRepo.Failures[0] -match 'inside a protected location' -and -not (Test-Path -LiteralPath $repoDir))
    $fileInsteadOfFolder = Join-Path $rootOut 'destination-is-a-file.txt'
    [IO.File]::WriteAllText($fileInsteadOfFolder, 'not a folder')
    $destIsFile = $page.ExtractSingle($flat, $fileInsteadOfFolder)
    Assert 'Single extraction refuses a destination that is a file, not a folder' ($destIsFile.Written -eq 0 -and @($destIsFile.Failures).Count -eq 1 -and [string]$destIsFile.Failures[0] -match 'destination is a file, not a folder')
    $underFile = Join-Path $fileInsteadOfFolder 'child'
    $destUnderFile = $page.ExtractSingle($flat, $underFile)
    Assert 'Single extraction refuses an inaccessible destination beneath a file' ($destUnderFile.Written -eq 0 -and @($destUnderFile.Failures).Count -eq 1 -and [string]$destUnderFile.Failures[0] -ne '')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Destination beneath a file'; Message = [string]$destUnderFile.Failures[0] })
    Say ('ERRORCASE|Destination beneath a file|' + [string]$destUnderFile.Failures[0])
    $emptyDest = $page.ExtractSingle($flat, '')
    Assert 'Single extraction refuses an empty destination folder' ($emptyDest.Written -eq 0 -and @($emptyDest.Failures).Count -eq 1 -and [string]$emptyDest.Failures[0] -match 'A destination folder is required')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Empty destination folder'; Message = [string]$emptyDest.Failures[0] })
    Say ('ERRORCASE|Empty destination folder|' + [string]$emptyDest.Failures[0])
    [void](Refuse-Action 'Direct extraction destination inside the workspace' { [DqixResourceAccess]::Extract($Rom, $flat.ResourceId, (Join-Path $Workspace 'direct-refusal.bin'), $Workspace) } 'inside a protected location')
    Assert 'Direct workspace refusal created no file in the workspace' (-not (Test-Path -LiteralPath (Join-Path $Workspace 'direct-refusal.bin')))

    # ---- malformed inventory documents and missing inventory page state ----
    $badDir = Join-Path $rootOut 'bad-inventory'
    [void][IO.Directory]::CreateDirectory($badDir)
    $badKind = Join-Path $badDir 'bad-kind.json'; [IO.File]::WriteAllText($badKind, '{"SchemaVersion":1,"Kind":"wrong","Entries":[]}')
    [void](Refuse-Action 'Wrong inventory Kind' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badKind) } 'not a universal resource inventory')
    $badSchema = Join-Path $badDir 'bad-schema.json'; [IO.File]::WriteAllText($badSchema, '{"Kind":"dqix-universal-resource-inventory","Entries":[]}')
    [void](Refuse-Action 'Missing inventory SchemaVersion' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badSchema) } 'lacks SchemaVersion')
    $wrongVersion = Join-Path $badDir 'wrong-version.json'; [IO.File]::WriteAllText($wrongVersion, '{"SchemaVersion":2,"Kind":"dqix-universal-resource-inventory","Entries":[]}')
    [void](Refuse-Action 'Unsupported inventory SchemaVersion' { [Dqix.Working.DqixUniversalInventoryJson]::Load($wrongVersion) } 'Unsupported universal inventory schema version 2')
    $badDup = Join-Path $badDir 'bad-dup.json'; [IO.File]::WriteAllText($badDup, '{"SchemaVersion":1,"Kind":"dqix-universal-resource-inventory","Entries":[{"ResourceId":"fat:0"},{"ResourceId":"fat:0"}]}')
    [void](Refuse-Action 'Duplicate inventory ResourceId' { [Dqix.Working.DqixUniversalInventoryJson]::Load($badDup) } 'duplicate ResourceId')
    $truncated = Join-Path $badDir 'truncated.json'; [IO.File]::WriteAllText($truncated, '{"SchemaVersion":1,"Kind":"dqix-universal-resource-inventory","Entries":[{"ResourceId":"fat:0"')
    [void](Refuse-Action 'Truncated inventory JSON' { [Dqix.Working.DqixUniversalInventoryJson]::Load($truncated) } 'Inventory JSON|malformed|escape|end of file')
    $emptyJson = Join-Path $badDir 'empty.json'; [IO.File]::WriteAllText($emptyJson, '')
    [void](Refuse-Action 'Empty inventory JSON file' { [Dqix.Working.DqixUniversalInventoryJson]::Load($emptyJson) } 'Inventory JSON|expected')
    $missingJson = Join-Path $badDir 'missing.json'
    [void](Refuse-Action 'Missing inventory JSON file' { [Dqix.Working.DqixUniversalInventoryJson]::Load($missingJson) } 'Universal inventory JSON not found')
    $badPage = [Dqix.Working.AllFilesPage]::new()
    try {
        $badPage.SetInventoryPath($badKind)
        Assert 'Page LoadInventory fails on a wrong Kind and reports it in status' (-not $badPage.LoadInventory($badKind) -and $badPage.StatusText -match 'All Files unavailable:.*not a universal resource inventory')
        $badPage.SetInventoryPath($truncated)
        Assert 'Page LoadInventory fails on truncated JSON and reports it in status' (-not $badPage.LoadInventory($truncated) -and $badPage.StatusText -match 'All Files unavailable:')
    } finally { $badPage.Dispose() }
    $noWorkspacePage = [Dqix.Working.AllFilesPage]::new()
    try {
        $noWorkspacePage.EnsureLoaded()
        Assert 'Page without a workspace reports the missing inventory path in status' ($noWorkspacePage.StatusText -match 'All Files unavailable: universal inventory JSON not found at \(no prepared workspace UNIVERSAL_INVENTORY set\)')
    } finally { $noWorkspacePage.Dispose() }
    $missingWorkspacePage = [Dqix.Working.AllFilesPage]::new()
    try {
        $missingWorkspacePage.SetWorkspace((Join-Path $rootOut 'no-such-workspace'))
        $missingWorkspacePage.EnsureLoaded()
        Assert 'Page with a workspace but no inventory reports the expected path in status' ($missingWorkspacePage.StatusText -match 'All Files unavailable: universal inventory JSON not found at .*UNIVERSAL_INVENTORY')
    } finally { $missingWorkspacePage.Dispose() }

    # ---- inaccessible ROM errors and recovery ----
    $missingRom = Join-Path $rootOut 'missing-rom.nds'
    $page.SetRomPath($missingRom)
    [void]$page.RevealRow($flat.ResourceId)
    $page.ShowBytes($flat, 0, 16)
    Assert 'Hex with an inaccessible ROM reports the ROM error on the row' ($page.HexText -match 'Hex unavailable: ROM not found')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Hex with missing ROM'; Message = $page.HexText })
    Say ('ERRORCASE|Hex with missing ROM|' + $page.HexText)
    $missingRomDir = Join-Path $rootOut 'missing-rom-export'
    $missingRomResult = $page.ExtractSingle($flat, $missingRomDir)
    Assert 'Extraction with an inaccessible ROM fails with the ROM error' ($missingRomResult.Written -eq 0 -and @($missingRomResult.Failures).Count -eq 1 -and [string]$missingRomResult.Failures[0] -match 'ROM not found')
    $errorReceipts.Add([pscustomobject]@{ Case = 'Extraction with missing ROM'; Message = [string]$missingRomResult.Failures[0] })
    Say ('ERRORCASE|Extraction with missing ROM|' + [string]$missingRomResult.Failures[0])
    $page.SetRomPath($Rom)
    [void]$page.RevealRow($flat.ResourceId)
    $page.ShowBytes($flat, 0, 16)
    Assert 'Restoring the ROM path recovers hex reads' ($page.HexText -ceq [DqixResourceAccess]::ReadHexRange($Rom, $flat.ResourceId, 0, 16))

    # ---- open dispatch ----
    $script:accOpenedId = ''
    $handler = [Func[Dqix.Working.DqixInventoryRow, string]]{
        param($row)
        $script:accOpenedId = $row.ResourceId
        return 'Acceptance dispatch: ' + $row.ResourceId
    }
    $page.OpenHandler = $handler
    [void]$page.SelectRowById($container.ResourceId)
    $openMessage = $page.OpenSelected()
    Assert 'OpenSelected calls the shell OpenHandler for a known row' ($script:accOpenedId -eq $container.ResourceId -and $openMessage -eq ('Acceptance dispatch: ' + $container.ResourceId) -and $page.LastOpenMessage -eq $openMessage -and $page.DetailsText.Contains('Open panel: ' + $openMessage))
    $page.OpenHandler = $null
    [void]$page.RevealRow($unknownRow.ResourceId)
    $noPanel = $page.OpenRow($unknownRow)
    Assert 'No OpenHandler gives an explicit no-panel message and details stay usable' ($noPanel -match 'No panel for this format yet' -and $page.LastOpenMessage -eq $noPanel -and $page.DetailsText.Contains('Open panel: ' + $noPanel) -and $page.CurrentRow.ResourceId -eq $unknownRow.ResourceId)

    # ---- workspace and ROM stay unchanged ----
    $invAfter = Get-FileSha256 $Inventory
    $romAfter = Get-FileSha256 $Rom
    Assert 'The ROM file hash is unchanged after all extraction and error checks' ($romAfter -eq $romHash)
    Assert 'The inventory file hash is unchanged after all checks' ($invAfter -eq $invHash)
    Assert 'The workspace still holds no extracted file from this run' (-not (Test-Path -LiteralPath (Join-Path $Workspace ([Dqix.Working.DqixAllFilesStore]::SafeFileName($flat)))))
    $acceptedUnpacked = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\UNPACKED')
    if (Test-Path -LiteralPath $acceptedUnpacked -PathType Container) {
        $acceptedCount = @([IO.Directory]::GetFiles($acceptedUnpacked, '*', [IO.SearchOption]::AllDirectories)).Count
        Assert 'The accepted workspace UNPACKED file count is still 7521' ($acceptedCount -eq 7521)
        Say ("ACCEPTED|unpackedFiles={0}" -f $acceptedCount)
    }
    Say ("SUMMARY|checks={0}|hashComparisons={1}|errorCases={2}|loadMs={3}|uiTicks={4}|uiMaxGapMs={5:0.0}" -f $checks.Count, $hashRows.Count, $errorReceipts.Count, $loadWatch.ElapsedMilliseconds, $script:accTicks, $script:accMaxGap)
} catch {
    $failure = $_
    Say ('FAILURE|' + $_.Exception.Message)
    if ($_.Exception.InnerException) { Say ('FAILURE-INNER|' + $_.Exception.InnerException.Message) }
} finally {
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    if ($timer -ne $null) { try { $timer.Dispose() } catch { } }
    try {
        $receipt = [ordered]@{
            Date = (Get-Date).ToString('o')
            Host = $env:COMPUTERNAME
            Rom = @{ Path = $Rom; Bytes = $romSize; SHA256 = $romHash }
            Exe = @{ Path = $Exe; SHA256 = $exeHash; Version = @($exeVersion) }
            Inventory = @{ Path = $Inventory; Bytes = $invSize; SHA256 = $invHash; SummaryPath = $summaryPath; SummarySHA256 = $summaryHash }
            Workspace = $Workspace
            CheckCount = $checks.Count
            ChecksPassed = @($checks | Where-Object { $_.Passed }).Count
            ChecksFailed = @($checks | Where-Object { -not $_.Passed }).Count
            Failure = if ($failure -ne $null) { $failure.Exception.Message } else { '' }
            Checks = @($checks | ForEach-Object { $_ })
            Observations = $obs
            MemoryMb = $memory
            Load = @{ WallMs = $loadWatch.ElapsedMilliseconds; PageLoadMs = $page.LoadMilliseconds; UiTicks = $script:accTicks; UiMaxGapMs = [math]::Round($script:accMaxGap, 1) }
            HashComparisons = @($hashRows | ForEach-Object { $_ })
            ErrorCases = @($errorReceipts | ForEach-Object { $_ })
            ContractCounts = @{ TotalEntries = $page.TotalCount; Unknown = $page.UnknownCount; Refused = $page.RefusedCount; WrapperOnly = $page.WrapperOnlyCount; Visible = $page.VisibleCount; PageCount = $page.PageCount }
            Transcript = @($transcript | ForEach-Object { $_ })
        }
        $receiptJson = Join-Path $Out 'allfiles-acceptance-receipt.json'
        [IO.File]::WriteAllText($receiptJson, ($receipt | ConvertTo-Json -Depth 7), (New-Object Text.UTF8Encoding($false)))
        [IO.File]::WriteAllLines((Join-Path $Out 'allfiles-acceptance.log'), @($transcript | ForEach-Object { $_ }), (New-Object Text.UTF8Encoding($false)))
    } catch {
        Write-Host ('Receipt write failed: ' + $_.Exception.Message)
    }
    try { if (Test-Path -LiteralPath $workRoot) { Remove-Item -LiteralPath $workRoot -Recurse -Force } } catch { }
}
if ($failure -ne $null) {
    Write-Host ('FAIL: All Files acceptance stopped at: ' + $failure.Exception.Message)
    exit 1
}
Write-Host ("PASS: {0} All Files acceptance checks on the real ROM and inventory; {1} hash comparisons; {2} error cases." -f $checks.Count, $hashRows.Count, $errorReceipts.Count)
exit 0
