# Independent Agent 4 review check for NARC, PAC, CountOffset and GPC1 container viewing,
# All Files routes and the Packages panel scan cache.
# Read-only on the accepted workspace and canonical universal inventory.
# Writes only temporary extracts under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-container-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
if (!(Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory not found: $Inventory" }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath $unpacked -PathType Container)) { throw "UNPACKED folder not found: $unpacked" }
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
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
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
$pacDesc = 0; $pacDescRouted = 0; $pacDescUnrouted = 0; $beffRouted = 0
$countOffsetRows = 0; $countOffsetChildren = 0; $countOffsetRouted = 0
$countOffsetDesc = 0; $countOffsetBin = 0; $countOffsetDescGeneric = 0
$gpc1Rows = 0; $gpc1Routed = 0; $gpc1ChildRows = 0; $gpc1ChildRouted = 0
$countOffsetList = @(); $gpc1List = @(); $gpc1Children = @()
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
    if ($category -ieq 'package' -and $format -ieq 'CountOffset') {
        $countOffsetRows++
        $countOffsetChildren += [int]$row.ChildCount
        $countOffsetList += $row
        $coRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($coRoute.HasViewer -and $coRoute.Viewer -eq 'Packages') { $countOffsetRouted++ }
    }
    if ($category -ieq 'package' -and $format -ieq 'GPC1') {
        $gpc1Rows++
        $gpc1List += $row
        $gRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($gRoute.HasViewer -and $gRoute.Viewer -eq 'Packages') { $gpc1Routed++ }
    }
    if ([string]$row.ParentResourceId -eq 'fat:3239' -or [string]$row.ParentResourceId -eq 'fat:3240') {
        $gpc1ChildRows++
        $gpc1Children += $row
        if ($category -ieq 'package' -and $format -ieq 'NARC') {
            $gcRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($gcRoute.HasViewer -and $gcRoute.Viewer -eq 'Packages') { $gpc1ChildRouted++ }
        }
    }
    if ($path -ieq 'data/data/ani/bg_btl3.pac') { $samples['pac'] = $row }
    if ($path -ieq 'data/data/chara_sub/s224a.chr') { $samples['narc'] = $row }
    if ($path -ieq 'data/data/bin/battleaction.dat') { $samples['pac_dat'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:42!0') { $samples['nested_pac'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:96!0') { $samples['nested_narc'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:7514!0') { $samples['countoffset'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:3239') { $samples['gpc1_liner'] = $row }
    if ([string]$row.ResourceId -ieq 'fat:3240') { $samples['gpc1_ship'] = $row }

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
        else { $pacDescUnrouted++ }
        if ($format -ieq 'BEFF' -and $category -ieq 'effect-table' -and $childRoute.HasViewer -and $childRoute.Viewer -eq 'Effect tables') { $beffRouted++ }
    }
    if ($hasCountOffset) {
        $countOffsetDesc++
        if ([string]$row.OriginalFilename -like '*.bin') { $countOffsetBin++ }
        $descRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($descRoute.HasViewer -and $descRoute.IsGenericInspector -and ([string]$descRoute.Viewer) -eq 'Generic inspector' -and ([string]$descRoute.Reason) -eq [Dqix.Working.DqixAllFilesRoute]::TdataSectionReason) { $countOffsetDescGeneric++ }
    }
}

Assert 'all 6,049 real NARC rows route to Packages' ($narcRows -eq 6049 -and $narcRouted -eq 6049)
Assert 'all 466 real PAC rows route to Packages' ($pacRows -eq 466 -and $pacRouted -eq 466)
Assert '2,087 real PAC descendants: all 2,087 routed, including the one BEFF to Effect tables' ($pacDesc -eq 2087 -and $pacDescRouted -eq 2087 -and $pacDescUnrouted -eq 0 -and $beffRouted -eq 1)
Assert '5 real CountOffset containers have 85 .bin descendants' ($countOffsetRows -eq 5 -and $countOffsetChildren -eq 85 -and $countOffsetDesc -eq 85 -and $countOffsetBin -eq 85)
Assert 'all 5 real CountOffset containers route to Packages' ($countOffsetRouted -eq 5)
Assert 'all 85 CountOffset .bin descendants route to Generic inspector with the exact tdata named reason' ($countOffsetDescGeneric -eq 85)
$tdataReasonTotal = 0
foreach ($row in $inv.Entries) {
    if ($row.IsUnknown -and [string]$row.OriginalFilename -like '*.bin') {
        $binRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
        if ($binRoute.HasViewer -and $binRoute.IsGenericInspector -and ([string]$binRoute.Viewer) -eq 'Generic inspector' -and ([string]$binRoute.Reason) -eq [Dqix.Working.DqixAllFilesRoute]::TdataSectionReason) { $tdataReasonTotal++ }
    }
}
Assert 'exactly 85 inventory rows route to Generic inspector with the tdata named reason' ($tdataReasonTotal -eq 85)
Assert '2 real GPC1 rows and both route to Packages' ($gpc1Rows -eq 2 -and $gpc1Routed -eq 2)
Assert '4 GPC1 child NARC rows and all route to Packages' ($gpc1ChildRows -eq 4 -and $gpc1ChildRouted -eq 4)
foreach ($key in @('pac', 'narc', 'pac_dat', 'nested_pac', 'nested_narc', 'countoffset', 'gpc1_liner', 'gpc1_ship')) {
    Assert ("real sample row exists: $key") ($samples.ContainsKey($key))
}
Assert 'real CountOffset sample is tdata_fr.pac in tdata.gp2' ($samples['countoffset'].DetectedFormat -ieq 'CountOffset' -and ([string]$samples['countoffset'].OriginalPath) -ieq 'data/data/tmap/tdata.gp2!tdata_fr.pac')
Assert 'real GPC1 samples are ev99_liner.gp1 and ev99_ship.gp1' (([string]$samples['gpc1_liner'].OriginalPath) -ieq 'data/data/effect/ev99_liner.gp1' -and ([string]$samples['gpc1_ship'].OriginalPath) -ieq 'data/data/effect/ev99_ship.gp1')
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
Assert 'Packages panel scans the real accepted workspace and finds 5,928 containers including GPC1' ($panelContainers -eq 5928)
$sw = [Diagnostics.Stopwatch]::StartNew()
$cachedPanel = [DqixPackagePanel]::new($unpacked)
$sw.Stop()
$cachedScanMs = $sw.ElapsedMilliseconds
$cachedPanelContainers = $cachedPanel.PackageCount
$cachedPanel.Dispose()
$cachedPanel = $null
Assert 'second Packages panel reuses the cached scan with the same 5,928 count' ($cachedPanelContainers -eq $panelContainers)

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

# --- Wave 2 independent checks: CountOffset, GPC1 and the scan cache ---
$wave2Panel = $null
try {
    $allFiles = @([IO.Directory]::GetFiles($unpacked, '*', [IO.SearchOption]::AllDirectories))
    $highExts = @{ '.chr' = 'NARC'; '.ambl' = 'NARC'; '.amdj' = 'NARC'; '.mse' = 'NARC'; '.npc' = 'NARC'; '.nsarc' = 'NARC'; '.gp2' = 'GPC2' }
    $rareExts = @{ '.narc' = $true; '.gp1' = $true; '.gpc' = $true; '.pac' = $true; '.dat' = $true }
    $candidatePaths = @{}
    $highCount = 0; $rareCount = 0; $candidateCount = 0; $badHighHeaders = 0
    foreach ($f in $allFiles) {
        $norm = $f.Replace('\', '/')
        if ($norm.IndexOf('/.svn/', [StringComparison]::OrdinalIgnoreCase) -ge 0) { continue }
        $ext = [IO.Path]::GetExtension($f).ToLowerInvariant()
        if ($highExts.ContainsKey($ext)) {
            $highCount++; $candidateCount++; $candidatePaths[$f] = $highExts[$ext]
            $fs = [IO.File]::OpenRead($f)
            try { $hb = New-Object byte[] 4; $got = $fs.Read($hb, 0, 4) } finally { $fs.Dispose() }
            $sig = if ($got -eq 4) { [Text.Encoding]::ASCII.GetString($hb) } else { '' }
            if ($sig -cne $highExts[$ext]) { $badHighHeaders++ }
        } elseif ($rareExts.ContainsKey($ext)) {
            $rareCount++; $candidateCount++; $candidatePaths[$f] = ''
        }
    }
    Assert 'real workspace has 5,928 candidates (5,797 high + 131 rare) among its unpacked files' ($candidateCount -eq 5928 -and $highCount -eq 5797 -and $rareCount -eq 131 -and $allFiles.Count -ge $candidateCount)
    Assert 'all 5,797 high-count files carry their expected NARC or GPC2 header' ($badHighHeaders -eq 0)

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $scan1 = [DqixContainerReader]::ScanContainerFiles($unpacked)
    $sw.Stop()
    $scanMsWarm = $sw.ElapsedMilliseconds
    Assert 'real workspace scan returns 5,928 containers' ($scan1.Count -eq 5928)
    $scanKinds = @{}
    $svnScanned = 0
    foreach ($pair in $scan1) {
        $p = [string]$pair.Key; $k = [string]$pair.Value
        $scanKinds[$p] = $k
        if ($p.Replace('\', '/').IndexOf('/.svn/', [StringComparison]::OrdinalIgnoreCase) -ge 0) { $svnScanned++ }
    }
    $missingCandidates = 0; $wrongHighKinds = 0
    foreach ($p in $candidatePaths.Keys) {
        if (!$scanKinds.ContainsKey($p)) { $missingCandidates++; continue }
        if ($candidatePaths[$p] -ne '' -and $scanKinds[$p] -ne $candidatePaths[$p]) { $wrongHighKinds++ }
    }
    Assert 'scan includes every candidate path, no .svn path, and exact kinds' ($missingCandidates -eq 0 -and $svnScanned -eq 0 -and $scanKinds.Count -eq 5928 -and $wrongHighKinds -eq 0)
    $scanPac = 0; $scanPacNarc = 0; $scanPacPac = 0; $scanDat = 0; $scanGp1 = 0; $badRareKinds = 0
    foreach ($p in $scanKinds.Keys) {
        $ext = [IO.Path]::GetExtension($p).ToLowerInvariant(); $k = [string]$scanKinds[$p]
        if ($ext -eq '.gp1') { $scanGp1++; if ($k -ne 'prefixed-GPC1') { $badRareKinds++ } }
        elseif ($ext -eq '.pac') {
            $scanPac++
            if ($k -eq 'NARC') { $scanPacNarc++ } elseif ($k -eq 'PAC') { $scanPacPac++ } elseif ($k -ne 'CountOffset') { $badRareKinds++ }
        }
        elseif ($ext -eq '.dat') { $scanDat++; if ($k -ne 'PAC' -and $k -ne 'CountOffset') { $badRareKinds++ } }
    }
    Assert 'rare scan results cover 126 .pac (123 PAC + 3 NARC by header), 3 PAC .dat and 2 prefixed .gp1' ($scanPac -eq 126 -and $scanPacPac -eq 123 -and $scanPacNarc -eq 3 -and $scanDat -eq 3 -and $scanGp1 -eq 2 -and $badRareKinds -eq 0)
    $scanLinerKind = ''; $scanShipKind = ''
    foreach ($p in $scanKinds.Keys) {
        $leaf = [IO.Path]::GetFileName($p)
        if ($leaf -ieq 'ev99_liner.gp1') { $scanLinerKind = [string]$scanKinds[$p] }
        if ($leaf -ieq 'ev99_ship.gp1') { $scanShipKind = [string]$scanKinds[$p] }
    }
    Assert 'scan lists both .gp1 files as prefixed-GPC1' ($scanLinerKind -eq 'prefixed-GPC1' -and $scanShipKind -eq 'prefixed-GPC1')

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $scan2 = [DqixContainerReader]::ScanContainerFiles($unpacked)
    $sw.Stop()
    $scanMsCached = $sw.ElapsedMilliseconds
    $sameScan = ($scan1.Count -eq $scan2.Count)
    if ($sameScan) {
        for ($i = 0; $i -lt $scan1.Count; $i++) {
            if ([string]$scan1[$i].Key -ne [string]$scan2[$i].Key -or [string]$scan1[$i].Value -ne [string]$scan2[$i].Value) { $sameScan = $false; break }
        }
    }
    Assert 'second workspace scan returns the identical 5,928-entry cached list' $sameScan
    $scan1.Clear()
    $scan3 = [DqixContainerReader]::ScanContainerFiles($unpacked)
    Assert 'caller mutation of a scan result does not corrupt the cached list' ($scan3.Count -eq 5928 -and ([string]$scan3[0].Key).Length -gt 0)

    $cacheRoot = Join-Path $run 'scan-cache'
    [void][IO.Directory]::CreateDirectory($cacheRoot)
    $linerPath = Join-Path $unpacked 'data\data\effect\ev99_liner.gp1'
    $pacPath = Join-Path $unpacked 'data\data\ani\bg_btl3.pac'
    Copy-Item -LiteralPath $linerPath -Destination (Join-Path $cacheRoot 'first.gp1')
    Copy-Item -LiteralPath $pacPath -Destination (Join-Path $cacheRoot 'first.pac')
    [IO.File]::WriteAllBytes((Join-Path $cacheRoot 'bad.pac'), [byte[]](1..32))
    $cacheFirst = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'new root scan lists real .gp1 and .pac and skips invalid .pac header' ($cacheFirst.Count -eq 2 -and (@($cacheFirst | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.gp1' -and [string]$_.Value -eq 'prefixed-GPC1' }).Count -eq 1) -and (@($cacheFirst | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.pac' -and [string]$_.Value -eq 'PAC' }).Count -eq 1))
    Copy-Item -LiteralPath $linerPath -Destination (Join-Path $cacheRoot 'second.gp1')
    $cacheSecond = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'per-root cache refreshes when a candidate file is added' ($cacheSecond.Count -eq 3 -and (@($cacheSecond | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.gp1' -and [string]$_.Value -eq 'prefixed-GPC1' }).Count -eq 1) -and (@($cacheSecond | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.pac' -and [string]$_.Value -eq 'PAC' }).Count -eq 1) -and (@($cacheSecond | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'second.gp1' -and [string]$_.Value -eq 'prefixed-GPC1' }).Count -eq 1))
    [IO.File]::WriteAllBytes((Join-Path $cacheRoot 'second.gp1'), [Text.Encoding]::ASCII.GetBytes('NOT A GPC1 CONTAINER'))
    [IO.File]::SetLastWriteTimeUtc((Join-Path $cacheRoot 'second.gp1'), [DateTime]::UtcNow.AddMinutes(5))
    $cacheThird = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'per-root cache refreshes when a candidate file changes to non-container bytes' ($cacheThird.Count -eq 2 -and (@($cacheThird | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.gp1' -and [string]$_.Value -eq 'prefixed-GPC1' }).Count -eq 1) -and (@($cacheThird | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.pac' -and [string]$_.Value -eq 'PAC' }).Count -eq 1) -and (@($cacheThird | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'second.gp1' }).Count -eq 0))
    Remove-Item -LiteralPath (Join-Path $cacheRoot 'first.gp1')
    $cacheFourth = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'per-root cache refreshes when a candidate file is removed' ($cacheFourth.Count -eq 1 -and (@($cacheFourth | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.pac' -and [string]$_.Value -eq 'PAC' }).Count -eq 1) -and (@($cacheFourth | Where-Object { [IO.Path]::GetFileName([string]$_.Key) -ieq 'first.gp1' -or [IO.Path]::GetFileName([string]$_.Key) -ieq 'second.gp1' }).Count -eq 0))

    # CountOffset: all 5 real tdata_*.pac members inside tdata.gp2 and all 85 sections.
    $coGp2Path = Join-Path $unpacked 'data\data\tmap\tdata.gp2'
    $coGp2Hash = Get-Sha256File $coGp2Path
    $tdataPackage = [DqixPackage]::ReadFile($coGp2Path)
    Assert 'tdata.gp2 opens as GPC2 with the 5 tdata_*.pac members' ($tdataPackage.Signature -eq 'GPC2' -and $tdataPackage.Members.Count -eq 5)
    $coRowsByName = @{}
    foreach ($r in $countOffsetList) { $coRowsByName[[string]$r.OriginalFilename] = $r }
    $wave2Panel = [DqixPackagePanel]::new($unpacked)
    $coContainersChecked = 0; $coSectionsChecked = 0; $coPanelOpened = 0
    foreach ($member in $tdataPackage.Members) {
        $coName = [string]$member.Name
        Assert ("tdata member $coName is in the 5 CountOffset inventory rows") ($coRowsByName.ContainsKey($coName))
        $coRow = $coRowsByName[$coName]
        Assert ("$coName bytes match inventory size and SHA-256") ($member.Data.Length -eq [int64]$coRow.Size -and (Get-Sha256Bytes $member.Data) -eq ([string]$coRow.SHA256).ToLowerInvariant())
        $b = $member.Data
        $count = [int][BitConverter]::ToUInt32($b, 0)
        $header = 4 + 4 * $count
        $offsets = @()
        for ($i = 0; $i -lt $count; $i++) { $offsets += [int][BitConverter]::ToUInt32($b, 4 + 4 * $i) }
        $ascending = $true; $previous = $header
        for ($i = 0; $i -lt $count; $i++) { if ($offsets[$i] -lt $previous -or $offsets[$i] -gt $b.Length) { $ascending = $false }; $previous = $offsets[$i] }
        Assert ("$coName has independent CountOffset count 17, header 72 and ascending offsets") ($count -eq 17 -and $header -eq 72 -and $ascending -and $offsets[0] -eq 72)
        $coView = [DqixContainerReader]::Read($b, $coName, '')
        Assert ("$coName reads as count+offset with 17 unnamed members and CountOffset description") ($coView.Kind -eq 'count+offset' -and $coView.MemberCount -eq 17 -and $coView.NamedMembers -eq 0 -and $coView.Describe() -match 'CountOffset container' -and $coView.Describe() -match '17 member\(s\), 0 named' -and $coView.Describe() -match 'members stored as they are')
        Assert ("$coName first unnamed member is labeled #0") ([DqixContainerView]::MemberName($coView.MemberAt(0)) -eq '#0')
        for ($i = 0; $i -lt $count; $i++) {
            $end = if ($i + 1 -lt $count) { $offsets[$i + 1] } else { $b.Length }
            $len = $end - $offsets[$i]
            $child = $inv.Find([string]$coRow.ResourceId + '!' + $i)
            $item = $coView.MemberAt($i)
            $slice = New-Object byte[] $len
            [Buffer]::BlockCopy($b, $offsets[$i], $slice, 0, $len)
            $sliceHash = Get-Sha256Bytes $slice
            $expectedName = ('{0:D4}.bin' -f $i)
            Assert ("$coName section $i matches inventory offset, size, name and SHA-256") ($null -ne $child -and [string]$child.OriginalFilename -eq $expectedName -and [int64]$child.Offset -eq [int64]$offsets[$i] -and [int64]$child.Size -eq [int64]$len -and $sliceHash -eq ([string]$child.SHA256).ToLowerInvariant() -and $item.Index -eq $i -and $item.Offset -eq $offsets[$i] -and $item.Length -eq $len -and (Get-Sha256Bytes $item.Data) -eq $sliceHash)
            $coSectionsChecked++
        }
        $coMemberDir = Join-Path $run ('co-member-' + $coName); [void][IO.Directory]::CreateDirectory($coMemberDir)
        $coMemberOut = $coView.ExportMemberTo(0, $coMemberDir)
        $coFirstChild = $inv.Find([string]$coRow.ResourceId + '!0')
        Assert ("$coName member 0 extracts as 0000.bin with inventory SHA-256") ((Test-Path -LiteralPath (Join-Path $coMemberOut '0000.bin') -PathType Leaf) -and (Get-Sha256File (Join-Path $coMemberOut '0000.bin')) -eq ([string]$coFirstChild.SHA256).ToLowerInvariant())
        $coOrigDir = Join-Path $run ('co-original-' + $coName); [void][IO.Directory]::CreateDirectory($coOrigDir)
        $coOrigOut = $coView.ExportOriginalTo($coOrigDir)
        Assert ("$coName bytes-opened original exports under its display name, not container.bin") ((Test-Path -LiteralPath (Join-Path $coOrigOut $coName) -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $coOrigOut 'container.bin')) -and (Get-Sha256File (Join-Path $coOrigOut $coName)) -eq (Get-Sha256Bytes $b))
        $coPanelStatus = $wave2Panel.OpenContainerBytes($coName, $b, [string]$coRow.ResourceId)
        Assert ("$coName opens in panel as CountOffset with 17 unnamed members") ($wave2Panel.SelectedContainerKind -eq 'count+offset' -and $wave2Panel.MemberCount -eq 17 -and $wave2Panel.SelectedContainer.NamedMembers -eq 0 -and $wave2Panel.CurrentSourceId -eq [string]$coRow.ResourceId -and $coPanelStatus -match 'CountOffset container' -and $coPanelStatus -match '17 member\(s\), 0 named')
        $coContainersChecked++; $coPanelOpened++
    }
    Assert 'all 5 CountOffset containers and all 85 sections match the real inventory' ($coContainersChecked -eq 5 -and $coSectionsChecked -eq 85)
    Assert 'all 5 CountOffset containers open in the Packages panel' ($coPanelOpened -eq 5)

    # Nested bytes-opened PAC/NARC original export names.
    $nestedPacBytes = Get-NestedBytes $samples['nested_pac']
    $nestedPacView = [DqixContainerReader]::Read($nestedPacBytes, 'bg_cm_ec.pac', '')
    $nestedPacDir = Join-Path $run 'nested-pac-original'; [void][IO.Directory]::CreateDirectory($nestedPacDir)
    $nestedPacOut = $nestedPacView.ExportOriginalTo($nestedPacDir)
    Assert 'nested PAC bytes export original as bg_cm_ec.pac, not container.bin' ($nestedPacView.Kind -eq 'PAC' -and (Test-Path -LiteralPath (Join-Path $nestedPacOut 'bg_cm_ec.pac') -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $nestedPacOut 'container.bin')) -and (Get-Sha256File (Join-Path $nestedPacOut 'bg_cm_ec.pac')) -eq (Get-Sha256Bytes $nestedPacBytes))
    $nestedNarcBytes = Get-NestedBytes $samples['nested_narc']
    $nestedNarcView = [DqixContainerReader]::Read($nestedNarcBytes, 'bgii20_de.pac', '')
    $nestedNarcDir = Join-Path $run 'nested-narc-original'; [void][IO.Directory]::CreateDirectory($nestedNarcDir)
    $nestedNarcOut = $nestedNarcView.ExportOriginalTo($nestedNarcDir)
    Assert 'nested NARC bytes export original as bgii20_de.pac, not container.bin' ($nestedNarcView.Kind -eq 'NARC' -and (Test-Path -LiteralPath (Join-Path $nestedNarcOut 'bgii20_de.pac') -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $nestedNarcOut 'container.bin')) -and (Get-Sha256File (Join-Path $nestedNarcOut 'bgii20_de.pac')) -eq (Get-Sha256Bytes $nestedNarcBytes))

    # GPC1: both real prefixed .gp1 files, their members, children and panel opens.
    $gp1SourceHashes = @{}
    $gpc1PanelOpened = 0; $gpc1ChildExports = 0
    foreach ($gpcRow in $gpc1List) {
        $gpcName = [string]$gpcRow.OriginalFilename
        $gp1Path = Join-Path $unpacked ([string]$gpcRow.OriginalPath.Replace('/', '\'))
        $gp1SourceHashes[$gp1Path] = Get-Sha256File $gp1Path
        $srcBytes = [IO.File]::ReadAllBytes($gp1Path)
        Assert ("$gpcName source file matches inventory size and SHA-256") ($srcBytes.Length -eq [int64]$gpcRow.Size -and (Get-Sha256Bytes $srcBytes) -eq ([string]$gpcRow.SHA256).ToLowerInvariant())
        $decoded = [DqixGpcVerifier]::Decode($srcBytes)
        Assert ("$gpcName prefix decodes to the declared GPC1 length") ($decoded.Data.Length -eq [int]$gpcRow.DecompressedSize -and $decoded.CompressionType -eq 1 -and [Text.Encoding]::ASCII.GetString($decoded.Data, 0, 4) -eq 'GPC1')
        $inner = [DqixGpcVerifier]::Read($decoded.Data)
        Assert ("$gpcName inner GPC1 is uncompressed with 2 stored members") ($inner.Signature -eq 'GPC1' -and $inner.Uncompressed -and $inner.Members.Count -eq 2)
        $gpcView = [DqixContainerReader]::ReadFile($gp1Path, $gpcName, $gp1Path)
        Assert ("$gpcName reads as prefixed-GPC1 with 2 named members") ($gpcView.Kind -eq 'prefixed-GPC1' -and $gpcView.MemberCount -eq 2 -and $gpcView.NamedMembers -eq 2 -and $gpcView.Describe() -match 'prefixed-GPC1 container' -and $gpcView.Describe() -match 'inner members stored as they are after the 4-byte wrapper')
        $children = @($gpc1Children | Where-Object { [string]$_.ParentResourceId -eq [string]$gpcRow.ResourceId })
        Assert ("$gpcName has 2 child NARC inventory rows") ($children.Count -eq 2)
        foreach ($child in $children) {
            $childName = [string]$child.OriginalFilename
            $childMember = $gpcView.FindMember($childName)
            Assert ("$gpcName member $childName matches inventory size, SHA-256 and Packages route") ($null -ne $childMember -and $childMember.Length -eq [int64]$child.Size -and (Get-Sha256Bytes $childMember.Data) -eq ([string]$child.SHA256).ToLowerInvariant() -and [string]$child.DetectedFormat -ieq 'NARC' -and [Dqix.Working.DqixAllFilesRoute]::Route($child).Viewer -eq 'Packages')
            $childView = [DqixContainerReader]::Read($childMember.Data, $childName, '')
            Assert ("$childName bytes read as NARC") ($childView.Kind -eq 'NARC')
            $childOrigDir = Join-Path $run ('gpc1-child-' + $gpcName + '-' + $childName); [void][IO.Directory]::CreateDirectory($childOrigDir)
            $childOrigOut = $childView.ExportOriginalTo($childOrigDir)
            Assert ("$childName bytes-opened original uses its display name, not container.bin") ((Test-Path -LiteralPath (Join-Path $childOrigOut $childName) -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $childOrigOut 'container.bin')) -and (Get-Sha256File (Join-Path $childOrigOut $childName)) -eq (Get-Sha256Bytes $childMember.Data))
            $gpc1ChildExports++
        }
        $gpcOrigDir = Join-Path $run ('gpc1-original-' + $gpcName); [void][IO.Directory]::CreateDirectory($gpcOrigDir)
        $gpcOrigOut = $gpcView.ExportOriginalTo($gpcOrigDir)
        Assert ("$gpcName original export keeps the prefixed bytes under its file name") ((Test-Path -LiteralPath (Join-Path $gpcOrigOut $gpcName) -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $gpcOrigOut 'container.bin')) -and (Get-Sha256File (Join-Path $gpcOrigOut $gpcName)) -eq (Get-Sha256Bytes $srcBytes))
        $gpcMemberDir = Join-Path $run ('gpc1-member-' + $gpcName); [void][IO.Directory]::CreateDirectory($gpcMemberDir)
        $gpcMemberOut = $gpcView.ExportMemberTo(0, $gpcMemberDir)
        $firstGpcMember = $gpcView.MemberAt(0)
        Assert ("$gpcName member 0 extracts by its GPC1 name") ((Test-Path -LiteralPath (Join-Path $gpcMemberOut ([string]$firstGpcMember.Name)) -PathType Leaf) -and (Get-Sha256File (Join-Path $gpcMemberOut ([string]$firstGpcMember.Name))) -eq (Get-Sha256Bytes $firstGpcMember.Data))
        $rawView = [DqixContainerReader]::Read($decoded.Data, 'inner.gpc', '')
        Assert ("$gpcName decoded inner GPC1 reads directly as GPC1 with 2 members") ($rawView.Kind -eq 'GPC1' -and $rawView.MemberCount -eq 2)
        $gpcPanelStatus = $wave2Panel.OpenContainerFile($gpcName, $gp1Path, [string]$gpcRow.ResourceId)
        Assert ("$gpcName opens in panel as prefixed-GPC1 with 2 members") ($wave2Panel.SelectedContainerKind -eq 'prefixed-GPC1' -and $wave2Panel.MemberCount -eq 2 -and $wave2Panel.SelectedContainer.NamedMembers -eq 2 -and $wave2Panel.CurrentSourceId -eq [string]$gpcRow.ResourceId -and $gpcPanelStatus -match 'prefixed-GPC1 container')
        $gpc1PanelOpened++
    }
    Assert 'both GPC1 containers open in the Packages panel' ($gpc1PanelOpened -eq 2)
    Assert 'all 4 nested GPC1 NARC members export originals under display names' ($gpc1ChildExports -eq 4)
    Assert 'tdata.gp2 source file unchanged after Wave 2 review' ((Get-Sha256File $coGp2Path) -eq $coGp2Hash)
    foreach ($gp1Path in $gp1SourceHashes.Keys) { Assert ("GPC1 source file unchanged after review: $gp1Path") ((Get-Sha256File $gp1Path) -eq $gp1SourceHashes[$gp1Path]) }
}
finally {
    if ($null -ne $wave2Panel) { $wave2Panel.Dispose() }
}

Write-Host ("Independent container review passed: " + $script:passed + " checks; rows=104031; NARC=6049 routed=6049; PAC=466 routed=466; PACdesc=2087/2087 (BEFF routed=1); CountOffset=5 routed, 85 generic inspector, 85 sections matched; GPC1=2 routed, 4 child NARC routed; panelContainers=" + $panelContainers + "; samples=" + $sampleOpens + " (82 members, 20 extracted); scanMs=" + $scanMs + "; cachedPanelMs=" + $cachedScanMs + "; scanCachedMs=" + $scanMsCached + "; inventoryLoadMs=" + $inventoryLoadMs)
exit 0
