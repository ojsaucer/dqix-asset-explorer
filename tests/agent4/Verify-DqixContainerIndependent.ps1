# Independent Agent 4 review check for the NARC and PAC container viewer and All Files routes.
# Read-only on the accepted workspace and canonical universal inventory.
# Writes only temporary extracts under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Inventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-container-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
$expectedInventorySha = '7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802'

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

$sha = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead($Inventory)
try {
    $inventoryHash = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
} finally {
    $stream.Dispose()
    $sha.Dispose()
}
Assert 'canonical inventory SHA-256 matches the audit document' ($inventoryHash -eq $expectedInventorySha)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('DqixPackagePanel' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or $null -eq ('DqixContainerReader' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $Root 'CompileAll2.ps1')
}
if ($null -eq ('DqixPackagePanel' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or $null -eq ('DqixContainerReader' -as [type])) {
    throw 'The reviewed container types did not compile from the checked tree.'
}

$sw = [Diagnostics.Stopwatch]::StartNew()
$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$sw.Stop()
$inventoryLoadMs = $sw.ElapsedMilliseconds
Assert 'the canonical inventory loads with 104,031 rows' ($inv.Entries.Count -eq 104031 -and $inv.Kind -eq 'dqix-universal-resource-inventory')

$narcRows = 0; $narcRouted = 0
$pacRows = 0; $pacRouted = 0
$pacDesc = 0; $pacDescRouted = 0; $pacDescUnrouted = 0; $beffUnrouted = 0
$countOffsetRows = 0; $countOffsetChildren = 0; $countOffsetUnrouted = 0
$countOffsetDesc = 0; $countOffsetBin = 0; $countOffsetDescRouted = 0
$samples = @{}
foreach ($row in $inv.Entries) {
    $format = [string]$row.DetectedFormat
    $category = [string]$row.ResourceCategory
    $path = [string]$row.OriginalPath
    if ($category -ieq 'package' -and $format -ieq 'NARC') {
        $narcRows++
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($route.HasViewer -and $route.Viewer -eq 'Packages') { $narcRouted++ }
    }
    if ($category -ieq 'package' -and $format -ieq 'PAC') {
        $pacRows++
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($route.HasViewer -and $route.Viewer -eq 'Packages') { $pacRouted++ }
    }
    if ($format -ieq 'CountOffset') {
        $countOffsetRows++
        $countOffsetChildren += [int]$row.ChildCount
        $coRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if (-not $coRoute.HasViewer -and ![string]::IsNullOrEmpty([string]$coRoute.Reason)) { $countOffsetUnrouted++ }
    }
    if ($path -ieq 'data/data/ani/bg_btl3.pac') { $samples['pac'] = $row }
    if ($path -ieq 'data/data/chara_sub/s224a.chr') { $samples['narc'] = $row }
    if ($path -ieq 'data/data/bin/battleaction.dat') { $samples['pac_dat'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:42!0') { $samples['nested_pac'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:96!0') { $samples['nested_narc'] = $row }

    $parent = $inv.Find([string]$row.ParentResourceId)
    $hasPac = $false
    $hasCountOffset = $false
    $cursor = $parent
    $guard = 0
    while ($null -ne $cursor -and $guard -lt 32) {
        if ([string]$cursor.DetectedFormat -ieq 'PAC') { $hasPac = $true }
        if ([string]$cursor.DetectedFormat -ieq 'CountOffset') { $hasCountOffset = $true }
        $cursor = $inv.Find([string]$cursor.ParentResourceId)
        $guard++
    }
    if ($hasPac) {
        $pacDesc++
        $childRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($childRoute.HasViewer) { $pacDescRouted++ }
        else {
            $pacDescUnrouted++
            if ($format -ieq 'BEFF' -and $category -ieq 'effect-table' -and ([string]$childRoute.Reason) -match 'No viewer for effect-table') { $beffUnrouted++ }
        }
    }
    if ($hasCountOffset) {
        $countOffsetDesc++
        if ([string]$row.OriginalFilename -like '*.bin') { $countOffsetBin++ }
        $descRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($descRoute.HasViewer) { $countOffsetDescRouted++ }
    }
}

Assert 'all 6,049 real NARC rows route to Packages' ($narcRows -eq 6049 -and $narcRouted -eq 6049)
Assert 'all 466 real PAC rows route to Packages' ($pacRows -eq 466 -and $pacRouted -eq 466)
Assert '2,087 real PAC descendants: 2,086 routed, 1 BEFF named refusal' ($pacDesc -eq 2087 -and $pacDescRouted -eq 2086 -and $pacDescUnrouted -eq 1 -and $beffUnrouted -eq 1)
Assert '5 real CountOffset containers have 85 .bin descendants' ($countOffsetRows -eq 5 -and $countOffsetChildren -eq 85 -and $countOffsetDesc -eq 85 -and $countOffsetBin -eq 85)
Assert 'CountOffset rows and all 85 .bin descendants remain without a viewer' ($countOffsetUnrouted -eq 5 -and $countOffsetDescRouted -eq 0)
foreach ($key in @('pac', 'narc', 'pac_dat', 'nested_pac', 'nested_narc')) {
    Assert ("real sample row exists: $key") ($samples.ContainsKey($key))
}
Assert 'the real nested PAC sample is fat:42!0' ($samples['nested_pac'].DetectedFormat -eq 'PAC' -and ([string]$samples['nested_pac'].OriginalPath) -match '!')
Assert 'the real nested NARC sample is fat:96!0 and named .pac' ($samples['nested_narc'].DetectedFormat -eq 'NARC' -and ([string]$samples['nested_narc'].OriginalPath).EndsWith('.pac'))
Assert 'the real PAC sample battleaction.dat has a .dat extension' ($samples['pac_dat'].DetectedFormat -eq 'PAC' -and ([string]$samples['pac_dat'].OriginalPath).EndsWith('.dat'))

$sourceHashes = @{}
foreach ($key in @('pac', 'narc', 'pac_dat', 'nested_pac', 'nested_narc')) {
    $row = $samples[$key]
    $path = [string]$row.OriginalPath
    $sourceRelative = $path
    $bang = $path.IndexOf('!')
    if ($bang -gt 0) { $sourceRelative = $path.Substring(0, $bang) }
    $sourceFile = Join-Path $unpacked ($sourceRelative.Replace('/', '\'))
    if (!(Test-Path -LiteralPath $sourceFile -PathType Leaf)) { throw "Real source file is missing: $sourceFile" }
    $sourceHashes[$key] = Get-Sha256File $sourceFile
}

function Get-NestedBytes([object]$Row) {
    $path = [string]$Row.OriginalPath
    $bang = $path.IndexOf('!')
    if ($bang -le 0) { throw "Row is not nested: $path" }
    $outerRelative = $path.Substring(0, $bang)
    $memberName = $path.Substring($bang + 1)
    if ($memberName.IndexOf('!') -ge 0) { throw "More than one nesting level in $path" }
    $outerFile = Join-Path $unpacked ($outerRelative.Replace('/', '\'))
    if (!(Test-Path -LiteralPath $outerFile -PathType Leaf)) { throw "Outer container is missing: $outerFile" }
    $outerView = [DqixArchiveView]::Read([IO.File]::ReadAllBytes($outerFile), $outerFile)
    foreach ($member in $outerView.MemberList) {
        if ([string]::Equals([string]$member.Name, $memberName, [StringComparison]::OrdinalIgnoreCase)) { return ,$member.Data }
    }
    throw "Nested member $memberName is missing from $outerFile"
}

$sw = [Diagnostics.Stopwatch]::StartNew()
$panel = [DqixPackagePanel]::new($unpacked)
$sw.Stop()
$scanMs = $sw.ElapsedMilliseconds
$panelContainers = $panel.PackageCount
Assert 'Packages panel scans the real accepted workspace and finds containers by header' ($panelContainers -gt 1000)

$specs = @(
    @{ Key = 'pac'; Kind = 'PAC'; Members = 13; ExtractAll = $true; Known = '' },
    @{ Key = 'narc'; Kind = 'NARC'; Members = 4; ExtractAll = $true; Known = 'stand.nsbtp' },
    @{ Key = 'pac_dat'; Kind = 'PAC'; Members = 53; ExtractAll = $false; Known = 'sp009.bact' },
    @{ Key = 'nested_pac'; Kind = 'PAC'; Members = 9; ExtractAll = $false; Known = '' },
    @{ Key = 'nested_narc'; Kind = 'NARC'; Members = 3; ExtractAll = $false; Known = '' }
)
$sampleOpens = 0
$membersListed = 0
$membersExtracted = 0
$guardRefused = $false
try {
    foreach ($spec in $specs) {
        $key = $spec.Key
        $row = $samples[$key]
        $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        Assert ("sample route $key is Packages") ($route.HasViewer -and $route.Viewer -eq 'Packages')
        $originalPath = [string]$row.OriginalPath
        $display = [string]$row.OriginalFilename
        if ($originalPath.IndexOf('!') -lt 0) {
            $containerFile = Join-Path $unpacked ($originalPath.Replace('/', '\'))
            $message = $panel.OpenContainerFile($display, $containerFile, [string]$row.ResourceId)
        } else {
            $nestedBytes = Get-NestedBytes $row
            $message = $panel.OpenContainerBytes($display, $nestedBytes, [string]$row.ResourceId)
        }
        Assert ("sample opens $key as " + $spec.Kind) ($panel.SelectedContainerKind -eq $spec.Kind -and $null -ne $panel.SelectedContainer)
        Assert ("sample member count $key equals inventory and expected count") ($panel.MemberCount -eq $spec.Members -and $panel.SelectedContainer.MemberCount -eq $spec.Members -and [int]$row.ChildCount -eq $spec.Members)
        Assert ("sample source id $key matches the row") ($panel.CurrentSourceId -eq [string]$row.ResourceId)
        Assert ("sample status $key names the container and member count") ($panel.StatusText -match ($spec.Kind + ' container') -and $panel.StatusText -match ([string]$spec.Members + ' member'))
        Assert ("sample member rows $key are named") ($panel.SelectedContainer.NamedMembers -eq $spec.Members)
        for ($i = 0; $i -lt $panel.MemberCount; $i++) {
            $m = $panel.SelectedContainer.MemberAt($i)
            Assert ("member $key/$i has data and index") ($null -ne $m.Data -and $m.Index -eq $i -and $m.Data.Length -gt 0)
        }
        $membersListed += $panel.MemberCount
        if ($spec.Known -ne '') {
            $known = $panel.SelectedContainer.FindMember($spec.Known)
            Assert ("known member $($spec.Known) exists in $key") ($null -ne $known)
            $panel.SelectMember($spec.Known)
            Assert ("selected member name $key matches") ($panel.SelectedMemberName -eq $spec.Known)
        }
        $extractParent = Join-Path $run ('extract-' + $key)
        [void][IO.Directory]::CreateDirectory($extractParent)
        if ($spec.ExtractAll) {
            for ($i = 0; $i -lt $panel.MemberCount; $i++) {
                $m = $panel.SelectedContainer.MemberAt($i)
                $outDir = $panel.ExportMemberTo($i, $extractParent)
                $files = @(Get-ChildItem -LiteralPath $outDir -Recurse -File)
                Assert ("extracted member $key/$i writes one file") ($files.Count -eq 1)
                Assert ("extracted member $key/$i matches reader bytes") ((Get-Sha256File $files[0].FullName) -eq (Get-Sha256Bytes $m.Data) -and $files[0].Length -eq $m.Data.Length)
                $membersExtracted++
            }
        } else {
            $index = 0
            if ($spec.Known -ne '') { $index = $panel.SelectedContainer.FindMember($spec.Known).Index }
            $m = $panel.SelectedContainer.MemberAt($index)
            $outDir = $panel.ExportMemberTo($index, $extractParent)
            $files = @(Get-ChildItem -LiteralPath $outDir -Recurse -File)
            Assert ("extracted member $key/$index writes one file") ($files.Count -eq 1)
            Assert ("extracted member $key/$index matches reader bytes") ((Get-Sha256File $files[0].FullName) -eq (Get-Sha256Bytes $m.Data) -and $files[0].Length -eq $m.Data.Length)
            $membersExtracted++
        }
        $sampleOpens++
        if ($key -eq 'pac') {
            $sourceDir = Split-Path -Parent (Join-Path $unpacked ($originalPath.Replace('/', '\')))
            try { $panel.ExportMemberTo(0, $sourceDir) | Out-Null }
            catch { $guardRefused = $true }
        }
    }
    $badRefused = $false
    try { [DqixContainerReader]::Read([byte[]](1..64), 'bad.bin', '') | Out-Null }
    catch { $badRefused = $true }
    Assert 'non-container bytes are refused by the container reader' $badRefused
}
finally {
    if ($null -ne $panel) { $panel.Dispose() }
}

Assert 'opened 5 real container samples through route and Packages panel' ($sampleOpens -eq 5)
Assert 'listed all 82 real members across the 5 samples' ($membersListed -eq 82)
Assert 'extracted 20 real members and matched every output hash' ($membersExtracted -eq 20)
Assert 'member export refuses to write into the source container folder' $guardRefused

foreach ($key in @('pac', 'narc', 'pac_dat', 'nested_pac', 'nested_narc')) {
    $row = $samples[$key]
    $originalPath = [string]$row.OriginalPath
    $sourceRelative = $originalPath
    $bang = $originalPath.IndexOf('!')
    if ($bang -gt 0) { $sourceRelative = $originalPath.Substring(0, $bang) }
    $sourceFile = Join-Path $unpacked ($sourceRelative.Replace('/', '\'))
    Assert ("source file unchanged after review: $key") ((Get-Sha256File $sourceFile) -eq $sourceHashes[$key])
}

Write-Host ("Independent NARC/PAC container review passed: " + $script:passed + " checks; rows=104031; NARC=6049 routed=6049; PAC=466 routed=466; PACdesc=2087 routed=2086 refused=1; CountOffset=5 children=85; panelContainers=" + $panelContainers + "; samples=" + $sampleOpens + "; membersListed=" + $membersListed + "; membersExtracted=" + $membersExtracted + "; inventoryLoadMs=" + $inventoryLoadMs + "; scanMs=" + $scanMs)
exit 0
