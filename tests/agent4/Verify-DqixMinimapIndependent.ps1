# Independent Agent 4 review check for the minimap-manifest MBK/MAP rows.
# Read-only on the accepted workspace, canonical universal inventory, and reviewed tree.
# Checks the three census rows, the Generic inspector route with its named reason, and the doc's byte/name claims.
# Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
$docPath = Join-Path $Root 'docs\workbench\minimap-manifest-2026-12-17.md'
if (!(Test-Path -LiteralPath $docPath -PathType Leaf)) { throw "Minimap doc not found under Root: $docPath" }
$expectedInventorySha = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Get-Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Hex-Bytes([byte[]]$Bytes, [int]$At, [int]$Count) {
    return ([BitConverter]::ToString($Bytes, $At, $Count)).Replace('-', ' ')
}
function Ascii-Is([byte[]]$Bytes, [int]$At, [string]$Text) {
    if ($At -lt 0 -or $At + $Text.Length -gt $Bytes.Length) { return $false }
    return ([Text.Encoding]::ASCII.GetString($Bytes, $At, $Text.Length) -ceq $Text)
}

Assert 'canonical inventory SHA-256 matches the audit document' ((Get-Sha256File $Inventory) -eq $expectedInventorySha)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or
    $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    Push-Location $Root
    try { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    finally { Pop-Location }
}
if ($null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or
    $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    throw 'The reviewed archive, route and inventory types did not compile from the checked tree.'
}

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
Assert 'canonical inventory loads with 104,031 rows' ($inv.Entries.Count -eq 104031 -and $inv.Kind -eq 'dqix-universal-resource-inventory')

$rows = New-Object 'System.Collections.Generic.List[object]'
foreach ($row in $inv.Entries) {
    if ([string]$row.ResourceCategory -ieq 'minimap-manifest') { $rows.Add($row) }
}
Assert 'canonical inventory has exactly 3 minimap-manifest rows' ($rows.Count -eq 3)
$names = @($rows | ForEach-Object { [string]$_.OriginalFilename } | Sort-Object)
Assert 'minimap-manifest names are C01M0000.MBK, C01M0001.MBK and C01M0000.MAP' (($names -join ',') -eq 'C01M0000.MAP,C01M0000.MBK,C01M0001.MBK')
$rowByName = @{}
foreach ($row in $rows) { $rowByName[[string]$row.OriginalFilename] = $row }

$expected = @{
    'C01M0000.MBK' = @{
        Size = 51158; Head = 'A5 00 C7 D2';
        Sha = '2b398d89bd08f15011f97d0804d3af18501ebf4e4491bf55f12d9bfb85d3585b'
    };
    'C01M0001.MBK' = @{
        Size = 14444; Head = 'A5 00 38 68';
        Sha = 'b26f4d869c101c6aa466f916874b75ea25982a8ee725a1e6c2fe91c9ad4d4d16'
    };
    'C01M0000.MAP' = @{
        Size = 81643; Head = 'A3 01 3E E7';
        Sha = '7c3247ae881084f5947aab232975a40c55d64b577b4c62d12020edd97a011244'
    }
}

$routeOk = 0
foreach ($name in @('C01M0000.MBK', 'C01M0001.MBK', 'C01M0000.MAP')) {
    $route = [Dqix.Working.DqixAllFilesRoute]::Route($rowByName[$name])
    Assert ("route sends " + $name + " to Generic inspector with the exact minimap-manifest reason") ($route.HasViewer -and $route.IsGenericInspector -and ([string]$route.Viewer) -ceq 'Generic inspector' -and $route.Reason -ceq 'No viewer for minimap-manifest entries yet.')
    if ($route.HasViewer -and $route.IsGenericInspector -and ([string]$route.Viewer) -ceq 'Generic inspector' -and $route.Reason -ceq 'No viewer for minimap-manifest entries yet.') { $routeOk++ }
}
Assert 'all 3 minimap-manifest rows route to Generic inspector with the same named reason' ($routeOk -eq 3)

# Resolve the three real members through the reviewed GPC2 container reader, then
# compare the decoded bytes to the canonical inventory and the doc claims.
$minimapPath = Join-Path $unpacked 'data\data\pack_lv5\minimap.gp2'
if (!(Test-Path -LiteralPath $minimapPath -PathType Leaf)) { throw "Minimap archive not found: $minimapPath" }
$rawArchive = [IO.File]::ReadAllBytes($minimapPath)
$archive = [DqixArchiveView]::Read($rawArchive, 'data/data/pack_lv5/minimap.gp2')
Assert 'minimap.gp2 is a GPC2 archive' ($archive.Kind -eq 'GPC2')
$dataByName = @{}
foreach ($member in $archive.MemberList) {
    if (-not $member.Named) { continue }
    $memberName = [string]$member.Name
    if ($expected.ContainsKey($memberName)) { $dataByName[$memberName] = [byte[]]$member.Data }
}
Assert 'all 3 minimap-manifest members resolve from minimap.gp2' ($dataByName.Count -eq 3)

foreach ($name in @('C01M0000.MBK', 'C01M0001.MBK', 'C01M0000.MAP')) {
    $bytes = $dataByName[$name]
    $row = $rowByName[$name]
    $want = $expected[$name]
    $sha = Get-Sha256Bytes $bytes
    Assert ("$name size and SHA-256 match the canonical inventory") ($bytes.Length -eq [int]$row.Size -and [int]$row.Size -eq $want.Size -and $sha -eq ([string]$row.SHA256).ToLowerInvariant() -and $sha -eq $want.Sha)
    Assert ("$name decoded bytes are raw, not LZ10 0x10 or LZ11 0x11") ($bytes.Length -gt 4 -and $bytes[0] -ne 0x10 -and $bytes[0] -ne 0x11)
    Assert ("$name head is " + $want.Head) ((Hex-Bytes $bytes 0 4) -ceq $want.Head)
}

# Raw byte checks for the printable-name claims in the reviewed doc.
$mbk0 = $dataByName['C01M0000.MBK']
$mbk1 = $dataByName['C01M0001.MBK']
$map0 = $dataByName['C01M0000.MAP']
Assert 'C01M0001.MBK has whole name C01M0001.bmdj at 0x08' (Ascii-Is $mbk1 0x08 'C01M0001.bmdj')
Assert 'C01M0000.MBK has whole name A0010.col at 0x31' (Ascii-Is $mbk0 0x31 'A0010.col')
Assert 'C01M0000.MAP has whole name TEX02.nsbtx at 0x31' (Ascii-Is $map0 0x31 'TEX02.nsbtx')
Assert 'C01M0000.MBK has split C01M0 + 00 01 + .bmdj at 0x08' ((Ascii-Is $mbk0 0x08 'C01M0') -and $mbk0[0x0D] -eq 0 -and $mbk0[0x0E] -eq 1 -and (Ascii-Is $mbk0 0x0F '.bmdj'))
Assert 'C01M0000.MAP has split C01M0 + 00 01 + .bmbl at 0x08' ((Ascii-Is $map0 0x08 'C01M0') -and $map0[0x0D] -eq 0 -and $map0[0x0E] -eq 1 -and (Ascii-Is $map0 0x0F '.bmbl'))

# The doc must state the same whole-name and split-name claims that the bytes prove.
$doc = [IO.File]::ReadAllText($docPath)
$docFlat = ($doc -replace '\s+', ' ')
Assert 'doc states both whole contiguous names and split fragments' ($docFlat.Contains('both whole contiguous names and split fragments') -and $docFlat.Contains('both whole and split names'))
Assert 'doc records whole name C01M0001.bmdj at 0x08 of C01M0001.MBK' ($docFlat.Contains('`C01M0001.bmdj` at `0x08` of `C01M0001.MBK`'))
Assert 'doc records whole name A0010.col at 0x31 of C01M0000.MBK' ($docFlat.Contains('`A0010.col` at `0x31` of `C01M0000.MBK`'))
Assert 'doc records whole name TEX02.nsbtx at 0x31 of C01M0000.MAP' ($docFlat.Contains('`TEX02.nsbtx` at `0x31` of `C01M0000.MAP`'))
Assert 'doc records the split C01M0000.MBK prefix C01M0 + 00 01 at 0x08' ($docFlat.Contains('`C01M0000.MBK` at `0x08` has `C01M0` + `00 01` + `.bmdj`'))
Assert 'doc records the split C01M0000.MAP prefix C01M0 + 00 01 at 0x08' ($docFlat.Contains('`C01M0000.MAP` at `0x08` has `C01M0` + `00 01` + `.bmbl`'))

Write-Host ("Independent minimap review passed: " + $script:passed + " checks; rows=3 routedGeneric=" + $routeOk + "; members=C01M0000.MBK(51158), C01M0001.MBK(14444), C01M0000.MAP(81643)")
exit 0
