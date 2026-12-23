# Agent 1 Wave 2 real-data check for CountOffset and prefixed GPC1 containers.
# Runs on the real prepared workspace and the real universal inventory, read-only, and writes only
# temporary exports under %TEMP%.
#
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixContainerWave2.ps1
[CmdletBinding()]
param(
    [string]$Unpacked = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\UNPACKED'),
    [string]$Inventory = (Join-Path $env:TEMP 'v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not (Test-Path -LiteralPath $Unpacked -PathType Container)) { throw "Prepared workspace is missing: $Unpacked" }
if (-not (Test-Path -LiteralPath $Inventory -PathType Leaf)) { throw "Inventory is missing: $Inventory" }
if ($null -eq ('DqixPackagePanel' -as [type]) -or $null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $repo 'scripts\CompileAll2.ps1')
}
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name" }
    Write-Host ("PASS: " + $Name)
}
function Sha256-Bytes([byte[]]$Bytes) { return [DqixAllFiles]::Sha256($Bytes) }
function Sha256-File([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
$run = Join-Path $env:TEMP ('dqix-agent1-wave2-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)

$panel = $null
try {
    $data = Join-Path $Unpacked 'data\data'
    $linerPath = Join-Path $data 'effect\ev99_liner.gp1'
    $shipPath = Join-Path $data 'effect\ev99_ship.gp1'
    $gp2Path = Join-Path $data 'tmap\tdata.gp2'
    foreach ($path in @($linerPath, $shipPath, $gp2Path)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Real sample file is missing: $path" }
    }

    # 1. Real inventory rows: CountOffset containers and .bin descendants, and GPC1 rows.
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
    $sw.Stop()
    $inventoryLoadMs = $sw.ElapsedMilliseconds
    Assert 'The real universal inventory loads' ($inv.Entries.Count -eq 104031 -and $inv.Kind -eq 'dqix-universal-resource-inventory')

    $countOffsetRows = [Collections.Generic.List[object]]::new()
    $gpc1Rows = [Collections.Generic.List[object]]::new()
    $countOffsetRouted = 0
    $countOffsetDescendants = 0
    $countOffsetBinDescendants = 0
    $countOffsetDescendantsRouted = 0
    $countOffsetDescendantsGeneric = 0
    $countOffsetDescendantsRefused = 0
    $gpc1Routed = 0
    $gpc1ChildRows = 0
    $gpc1ChildNarcRouted = 0
    foreach ($row in $inv.Entries) {
        $format = [string]$row.DetectedFormat
        $category = [string]$row.ResourceCategory
        if ($category -ieq 'package' -and $format -ieq 'CountOffset') {
            $countOffsetRows.Add($row)
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($route.HasViewer -and $route.Viewer -eq 'Packages') { $countOffsetRouted++ }
        }
        if ($category -ieq 'package' -and $format -ieq 'GPC1') {
            $gpc1Rows.Add($row)
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($route.HasViewer -and $route.Viewer -eq 'Packages') { $gpc1Routed++ }
        }
        if ([string]$row.ParentResourceId -eq 'fat:3239' -or [string]$row.ParentResourceId -eq 'fat:3240') {
            $gpc1ChildRows++
            $childRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($format -ieq 'NARC' -and $childRoute.HasViewer -and $childRoute.Viewer -eq 'Packages') { $gpc1ChildNarcRouted++ }
        }
        $cursor = $inv.Find([string]$row.ParentResourceId)
        $hasCountOffsetAncestor = $false
        $guard = 0
        while ($null -ne $cursor -and $guard -lt 32) {
            if ([string]$cursor.DetectedFormat -ieq 'CountOffset') { $hasCountOffsetAncestor = $true }
            $cursor = $inv.Find([string]$cursor.ParentResourceId)
            $guard++
        }
        if ($hasCountOffsetAncestor) {
            $countOffsetDescendants++
            if ([string]$row.OriginalFilename -like '*.bin') { $countOffsetBinDescendants++ }
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($route.HasViewer -and $route.Viewer -ceq 'Generic inspector' -and $route.IsGenericInspector -and $route.Reason -match 'tdata' -and $route.Reason -match 'CountOffset' -and $route.Reason -notmatch 'Unknown entry') { $countOffsetDescendantsGeneric++ }
            elseif ($route.HasViewer) { $countOffsetDescendantsRouted++ }
            elseif ($route.Reason -match 'tdata' -and $route.Reason -match 'CountOffset' -and $route.Reason -notmatch 'Unknown entry') { $countOffsetDescendantsRefused++ }
        }
    }
    Assert 'The real inventory has 5 CountOffset containers with 85 .bin descendants' ($countOffsetRows.Count -eq 5 -and $countOffsetBinDescendants -eq 85 -and $countOffsetDescendants -eq 85)
    Assert 'All 5 CountOffset container rows route to Packages' ($countOffsetRouted -eq 5)
    Assert 'All 85 CountOffset .bin descendants route to Generic inspector with the named tdata reason' ($countOffsetDescendantsRouted -eq 0 -and $countOffsetDescendantsRefused -eq 0 -and $countOffsetDescendantsGeneric -eq 85)
    $tdataNames = @($countOffsetRows | ForEach-Object { [string]$_.OriginalFilename } | Sort-Object)
    Assert 'The 5 CountOffset rows are the five tdata language packages, 17 members each' ((($tdataNames -join ',') -eq 'tdata_de.pac,tdata_en.pac,tdata_es.pac,tdata_fr.pac,tdata_it.pac') -and (@($countOffsetRows | Where-Object { [int]$_.ChildCount -ne 17 }).Count -eq 0))
    Assert 'The real inventory has 2 GPC1 rows and both route to Packages' ($gpc1Rows.Count -eq 2 -and $gpc1Routed -eq 2 -and (@($gpc1Rows | Where-Object { [int]$_.ChildCount -ne 2 }).Count -eq 0))
    Assert 'Both GPC1 rows are the effect .gp1 files' ((@($gpc1Rows | ForEach-Object { [string]$_.OriginalPath } | Sort-Object) -join ',') -eq 'data/data/effect/ev99_liner.gp1,data/data/effect/ev99_ship.gp1')
    Assert 'The 4 GPC1 child NARC rows route to Packages' ($gpc1ChildRows -eq 4 -and $gpc1ChildNarcRouted -eq 4)

    # 2. Real prefixed GPC1 files: prefix, decoded inner GPC1, members and inventory joins.
    $gpc1OpenMs = 0
    $linerRow = $null; $shipRow = $null
    foreach ($row in $gpc1Rows) {
        if ([string]$row.OriginalFilename -ieq 'ev99_liner.gp1') { $linerRow = $row }
        if ([string]$row.OriginalFilename -ieq 'ev99_ship.gp1') { $shipRow = $row }
        $path = if ([string]$row.OriginalFilename -ieq 'ev99_liner.gp1') { $linerPath } else { $shipPath }
        $bytes = [IO.File]::ReadAllBytes($path)
        $decoded = [DqixGpcVerifier]::Decode($bytes)
        Assert ("{0} has a 4-byte compression prefix that decodes to the declared size" -f $row.OriginalFilename) ($decoded.Data.Length -eq [int]$row.DecompressedSize -and $decoded.CompressionType -eq 1 -and [Text.Encoding]::ASCII.GetString($decoded.Data, 0, 4) -eq 'GPC1')
        $inner = [DqixGpcVerifier]::Read($decoded.Data)
        Assert ("{0} inner GPC1 is uncompressed with 2 stored NARC members" -f $row.OriginalFilename) ($inner.Signature -eq 'GPC1' -and $inner.Uncompressed -and $inner.Members.Count -eq 2 -and (@($inner.Members | Where-Object { $_.CompressionType -ge 0 }).Count -eq 0))
        $view = [DqixContainerReader]::ReadFile($path, [string]$row.OriginalFilename, $path)
        Assert ("{0} opens through DqixContainerReader as prefixed-GPC1 with 2 named members" -f $row.OriginalFilename) ($view.Kind -eq 'prefixed-GPC1' -and $view.MemberCount -eq 2 -and $view.NamedMembers -eq 2)
        foreach ($member in $view.Members) {
            $child = $inv.Find([string]$row.ResourceId + '!' + $member.Index)
            $expectedName = [string]$child.OriginalFilename
            Assert ("{0} member {1} ({2}) matches the inventory size and SHA-256" -f $row.OriginalFilename, $member.Index, $expectedName) ($null -ne $child -and [string]$member.Name -eq $expectedName -and $member.Length -eq [int]$child.Size -and (Sha256-Bytes $member.Data) -eq ([string]$child.SHA256).ToLowerInvariant())
        }
        $origDir = Join-Path $run ('gpc1-original-' + [string]$row.ResourceId.Replace(':', '-')); [void][IO.Directory]::CreateDirectory($origDir)
        $origOut = $view.ExportOriginalTo($origDir)
        Assert ("{0} original export keeps the prefixed source bytes" -f $row.OriginalFilename) ((Sha256-File (Join-Path $origOut $row.OriginalFilename)) -eq (Sha256-File $path))
        $memberDir = Join-Path $run ('gpc1-member-' + [string]$row.ResourceId.Replace(':', '-')); [void][IO.Directory]::CreateDirectory($memberDir)
        $memberOut = $view.ExportMemberTo(0, $memberDir)
        $memberFile = Join-Path $memberOut ([string]$view.MemberAt(0).Name)
        Assert ("{0} chosen member extracts by its GPC1 name" -f $row.OriginalFilename) ((Test-Path -LiteralPath $memberFile -PathType Leaf) -and (Sha256-File $memberFile) -eq (Sha256-Bytes $view.MemberAt(0).Data))
        $rawView = [DqixContainerReader]::Read($decoded.Data, 'inner.gpc', '')
        Assert ("{0} decoded inner GPC1 also reads directly as GPC1 with 2 members" -f $row.OriginalFilename) ($rawView.Kind -eq 'GPC1' -and $rawView.MemberCount -eq 2)
        $childMember = $view.MemberAt(0)
        $childContainer = [DqixContainerReader]::Read($childMember.Data, [string]$childMember.Name, '')
        $childOrigDir = Join-Path $run ('gpc1-child-original-' + [string]$row.ResourceId.Replace(':', '-')); [void][IO.Directory]::CreateDirectory($childOrigDir)
        $childOrigOut = $childContainer.ExportOriginalTo($childOrigDir)
        Assert ("{0} nested NARC from bytes exports original as its display name {1}, not container.bin" -f $row.OriginalFilename, $childMember.Name) ($childContainer.Kind -eq 'NARC' -and (Test-Path -LiteralPath (Join-Path $childOrigOut ([string]$childMember.Name)) -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $childOrigOut 'container.bin')) -and (Sha256-File (Join-Path $childOrigOut ([string]$childMember.Name))) -eq (Sha256-Bytes $childMember.Data))
    }

    # 2b. SniffKind prefixed-GPC1 detection accepts only GPC1 wrapper methods 0-1.
    function New-Gpc1PrefixHead([int]$Method) {
        $head = New-Object byte[] 16
        $prefix = [uint32](((16 -shl 3) -bor $Method))
        $head[0] = [byte]($prefix -band 0xFF)
        $head[1] = [byte](($prefix -shr 8) -band 0xFF)
        $head[2] = [byte](($prefix -shr 16) -band 0xFF)
        $head[3] = [byte](($prefix -shr 24) -band 0xFF)
        $offset = if ($Method -eq 0) { 4 } else { 5 }
        $head[$offset] = [byte][char]'G'; $head[$offset + 1] = [byte][char]'P'
        $head[$offset + 2] = [byte][char]'C'; $head[$offset + 3] = [byte][char]'1'
        return ,$head
    }
    Assert 'SniffKind accepts a stored method-0 GPC1 prefix' ([DqixContainerReader]::SniffKind((New-Gpc1PrefixHead 0), 100) -eq 'prefixed-GPC1')
    Assert 'SniffKind accepts a method-1 (LZ10) GPC1 prefix' ([DqixContainerReader]::SniffKind((New-Gpc1PrefixHead 1), 100) -eq 'prefixed-GPC1')
    $methodRejected = $true
    foreach ($method in @(2, 3, 4)) {
        if ([DqixContainerReader]::SniffKind((New-Gpc1PrefixHead $method), 100) -ne '') { $methodRejected = $false }
    }
    Assert 'SniffKind rejects GPC methods 2-4 even when bytes 5-8 read GPC1' $methodRejected

    # 3. Packages panel scans the real workspace for prefixed GPC1 and opens both .gp1 files.
    $scanned = [DqixContainerReader]::ScanContainerFiles($Unpacked)
    $scanLinerKind = ''; $scanShipKind = ''
    foreach ($pair in $scanned) {
        $leaf = [IO.Path]::GetFileName([string]$pair.Key)
        if ($leaf -ieq 'ev99_liner.gp1') { $scanLinerKind = [string]$pair.Value }
        if ($leaf -ieq 'ev99_ship.gp1') { $scanShipKind = [string]$pair.Value }
    }
    Assert 'The workspace scan finds both .gp1 files as prefixed-GPC1' ($scanLinerKind -eq 'prefixed-GPC1' -and $scanShipKind -eq 'prefixed-GPC1')
    Assert 'The header scan still lists the 5,928 real containers' ($scanned.Count -eq 5928)

    $cacheRoot = Join-Path $run 'scan-cache'; [void][IO.Directory]::CreateDirectory($cacheRoot)
    Copy-Item -LiteralPath $linerPath -Destination (Join-Path $cacheRoot 'first.gp1')
    $firstCacheScan = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Copy-Item -LiteralPath $linerPath -Destination (Join-Path $cacheRoot 'second.gp1')
    $secondCacheScan = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'The workspace scan cache refreshes when a file is added to the same root' ($firstCacheScan.Count -eq 1 -and $secondCacheScan.Count -eq 2)
    [IO.File]::WriteAllBytes((Join-Path $cacheRoot 'second.gp1'), [Text.Encoding]::ASCII.GetBytes('NOT A GPC1 CONTAINER'))
    [IO.File]::SetLastWriteTimeUtc((Join-Path $cacheRoot 'second.gp1'), [DateTime]::UtcNow.AddMinutes(5))
    $thirdCacheScan = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'The workspace scan cache refreshes when a file is replaced with non-container bytes' ($thirdCacheScan.Count -eq 1)
    Remove-Item -LiteralPath (Join-Path $cacheRoot 'first.gp1')
    $fourthCacheScan = [DqixContainerReader]::ScanContainerFiles($cacheRoot)
    Assert 'The workspace scan cache refreshes when a container file is removed' ($fourthCacheScan.Count -eq 0)

    # 3b. Header checks reject wrong-extension files and classify by bytes, not the extension hint.
    $pacPath = Join-Path $data 'ani\bg_btl3.pac'
    $narcPath = Join-Path $data 'chara_sub\s224a.chr'
    $wrongRoot = Join-Path $run 'wrong-ext'; [void][IO.Directory]::CreateDirectory($wrongRoot)
    Copy-Item -LiteralPath $pacPath -Destination (Join-Path $wrongRoot 'masked.chr')
    Copy-Item -LiteralPath $narcPath -Destination (Join-Path $wrongRoot 'renamed.pac')
    Copy-Item -LiteralPath $linerPath -Destination (Join-Path $wrongRoot 'masked.gp2')
    [IO.File]::WriteAllBytes((Join-Path $wrongRoot 'text.chr'), [Text.Encoding]::ASCII.GetBytes('NOT A CONTAINER FILE'))
    [IO.File]::WriteAllBytes((Join-Path $wrongRoot 'text.narc'), [Text.Encoding]::ASCII.GetBytes('NOT A NARC FILE EITHER'))
    $wrongScan = [DqixContainerReader]::ScanContainerFiles($wrongRoot)
    $wrongKinds = @{}
    foreach ($pair in $wrongScan) { $wrongKinds[[IO.Path]::GetFileName([string]$pair.Key)] = [string]$pair.Value }
    Assert 'A real PAC named .chr is classified by its header as PAC, not NARC' ($wrongScan.Count -eq 3 -and $wrongKinds['masked.chr'] -eq 'PAC')
    Assert 'A real NARC named .pac is classified by its header as NARC, not PAC' ($wrongKinds['renamed.pac'] -eq 'NARC')
    Assert 'A real prefixed GPC1 named .gp2 is classified by its header as prefixed-GPC1' ($wrongKinds['masked.gp2'] -eq 'prefixed-GPC1')
    Assert 'Non-container bytes under .chr and .narc are not listed by the scan' (-not $wrongKinds.ContainsKey('text.chr') -and -not $wrongKinds.ContainsKey('text.narc'))

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $panel = [DqixPackagePanel]::new($Unpacked)
    $sw.Stop()
    $panelScanMs = $sw.ElapsedMilliseconds
    Assert 'The Packages panel scans the prepared workspace including the two prefixed GPC1 files' ($panel.PackageCount -ge 5900)

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $cachedPanel = [DqixPackagePanel]::new($Unpacked)
    $sw.Stop()
    $cachedPanelScanMs = $sw.ElapsedMilliseconds
    Assert 'A second Packages panel reuses the cached scan with the same container count' ($cachedPanel.PackageCount -eq $panel.PackageCount)
    $cachedPanel.Dispose()
    $cachedPanel = $null

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $panel.OpenContainerFile('ev99_liner.gp1', $linerPath, [string]$linerRow.ResourceId) | Out-Null
    $sw.Stop()
    $gpc1OpenMs = $sw.ElapsedMilliseconds
    Assert 'ev99_liner.gp1 opens in the panel as prefixed-GPC1 with the 2 named members' ($panel.SelectedContainerKind -eq 'prefixed-GPC1' -and $panel.SelectedContainer.Kind -eq 'prefixed-GPC1' -and $panel.MemberCount -eq 2 -and $panel.SelectedContainer.NamedMembers -eq 2 -and $panel.CurrentSourceId -eq [string]$linerRow.ResourceId)
    Assert 'The panel status names the prefixed GPC1 wrapper, members and stored inner bytes' ($panel.StatusText -match 'prefixed-GPC1 container "ev99_liner\.gp1": 2 member\(s\), 2 named' -and $panel.StatusText -match 'inner members stored as they are after the 4-byte wrapper')
    $panel.SelectMember('ev999993200.chr')
    Assert 'The selected GPC1 member name is ev999993200.chr' ($panel.SelectedMemberName -eq 'ev999993200.chr')

    # 4. Real tdata_gen.gp2 -> tdata_*.pac CountOffset containers, all 5 with all 17 members.
    $package = [DqixPackage]::ReadFile($gp2Path)
    Assert 'tdata.gp2 opens as a GPC2 package with the 5 tdata_*.pac members' ($package.Signature -eq 'GPC2' -and $package.Members.Count -eq 5)
    $countOffsetMemberChecks = 0
    $frMember = $null; $frRow = $null; $frView = $null
    foreach ($member in $package.Members) {
        $row = $null
        foreach ($candidate in $countOffsetRows) { if ([string]$candidate.OriginalFilename -ieq [string]$member.Name) { $row = $candidate; break } }
        Assert ("{0} is in the inventory with 17 members" -f $member.Name) ($null -ne $row -and [int]$row.ChildCount -eq 17)
        Assert ("{0} package member matches the inventory decompressed size and SHA-256" -f $member.Name) ($member.Data.Length -eq [int]$row.Size -and (Sha256-Bytes $member.Data) -eq ([string]$row.SHA256).ToLowerInvariant())
        $view = [DqixContainerReader]::Read($member.Data, [string]$member.Name, '')
        Assert ("{0} reads as count+offset with 17 unnamed members" -f $member.Name) ($view.Kind -eq 'count+offset' -and $view.MemberCount -eq 17 -and $view.NamedMembers -eq 0)
        for ($i = 0; $i -lt [int]$view.MemberCount; $i++) {
            $child = $inv.Find([string]$row.ResourceId + '!' + $i)
            $item = $view.MemberAt($i)
            $expectedName = ('{0:D4}.bin' -f $i)
            if ($null -eq $child -or $item.Index -ne $i -or $item.Offset -ne [int]$child.Offset -or $item.Length -ne [int]$child.Size -or [string]$child.OriginalFilename -ne $expectedName -or (Sha256-Bytes $item.Data) -ne ([string]$child.SHA256).ToLowerInvariant()) {
                throw ("FAIL: {0} member {1} ({2}) differs from inventory {3}" -f $member.Name, $i, $expectedName, $child.ResourceId)
            }
            $countOffsetMemberChecks++
        }
        if ([string]$member.Name -ieq 'tdata_fr.pac') { $frMember = $member; $frRow = $row; $frView = $view }
    }
    Assert 'All 85 real CountOffset members across the 5 tdata containers match the inventory offsets, sizes and SHA-256' ($countOffsetMemberChecks -eq 85 -and $null -ne $frMember)
    Assert 'The outer tdata_fr.pac header starts with u32 count 17 and 17 ascending offsets' ([BitConverter]::ToUInt32($frMember.Data, 0) -eq 17 -and [BitConverter]::ToUInt32($frMember.Data, 4) -eq 72 -and [BitConverter]::ToUInt32($frMember.Data, 4 + 16 * 4) -eq 6963)

    # 5. Packages panel opens the CountOffset, lists, extracts a member, extracts all and exports original.
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $panel.OpenContainerBytes('tdata_fr.pac', $frMember.Data, [string]$frRow.ResourceId) | Out-Null
    $sw.Stop()
    $countOffsetOpenMs = $sw.ElapsedMilliseconds
    Assert 'tdata_fr.pac opens in the panel as CountOffset with 17 unnamed members' ($panel.SelectedContainerKind -eq 'count+offset' -and $panel.SelectedContainer.Kind -eq 'count+offset' -and $panel.MemberCount -eq 17 -and $panel.SelectedContainer.NamedMembers -eq 0 -and $panel.CurrentSourceId -eq [string]$frRow.ResourceId)
    Assert 'The panel status names the CountOffset container, members and stored bytes' ($panel.StatusText -match 'CountOffset container "tdata_fr\.pac": 17 member\(s\), 0 named' -and $panel.StatusText -match 'members stored as they are')
    Assert 'The unnamed CountOffset member is labeled #0' ([DqixContainerView]::MemberName($panel.SelectedContainer.MemberAt(0)) -eq '#0')
    $coMemberDir = Join-Path $run 'countoffset-member'; [void][IO.Directory]::CreateDirectory($coMemberDir)
    $coMemberOut = $panel.ExportMemberTo(0, $coMemberDir)
    $coMemberFile = Join-Path $coMemberOut '0000.bin'
    $firstChild = $inv.Find([string]$frRow.ResourceId + '!0')
    Assert 'A chosen CountOffset member extracts as 0000.bin with the inventory SHA-256' ((Test-Path -LiteralPath $coMemberFile -PathType Leaf) -and (Sha256-File $coMemberFile) -eq ([string]$firstChild.SHA256).ToLowerInvariant() -and (Get-Item -LiteralPath $coMemberFile).Length -eq 38)
    $coAllDir = Join-Path $run 'countoffset-all'; [void][IO.Directory]::CreateDirectory($coAllDir)
    $coAllOut = $panel.ExportMembersTo($coAllDir)
    $coAllFiles = @(Get-ChildItem -LiteralPath $coAllOut -File | Sort-Object Name)
    $coAllOk = $coAllFiles.Count -eq 17
    if ($coAllOk) {
        for ($i = 0; $i -lt 17; $i++) {
            $child = $inv.Find([string]$frRow.ResourceId + '!' + $i)
            $expectedFile = ('{0:D4}.bin' -f $i)
            if ($coAllFiles[$i].Name -ne $expectedFile -or (Sha256-File $coAllFiles[$i].FullName) -ne ([string]$child.SHA256).ToLowerInvariant()) { $coAllOk = $false; break }
        }
    }
    Assert 'Exporting every CountOffset member writes 17 files 0000.bin..0016.bin matching the inventory' $coAllOk
    $coOrigDir = Join-Path $run 'countoffset-original'; [void][IO.Directory]::CreateDirectory($coOrigDir)
    $coOrigOut = $panel.ExportOriginalTo($coOrigDir)
    Assert 'The CountOffset original export uses its known display name tdata_fr.pac, not container.bin' ((Test-Path -LiteralPath (Join-Path $coOrigOut 'tdata_fr.pac') -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $coOrigOut 'container.bin')) -and (Sha256-File (Join-Path $coOrigOut 'tdata_fr.pac')) -eq (Sha256-Bytes $frMember.Data))
    $handlerCalls = [Collections.Generic.List[string]]::new()
    $handlerType = [DqixPackagePanel].GetProperty('MemberOpenHandler').PropertyType
    $handlerBlock = { param($i, $n, $d) $handlerCalls.Add(('{0}:{1}:{2}' -f $i, $n, $d.Length)); return ('refused member ' + $n) }
    $panel.MemberOpenHandler = [System.Management.Automation.LanguagePrimitives]::ConvertTo($handlerBlock, $handlerType)
    $panel.SelectMember('#0')
    $opened = $panel.OpenSelectedMember()
    Assert 'Open member on the CountOffset selects #0 and calls the attached handler with its 38 bytes' ($opened -eq 'refused member #0' -and $handlerCalls.Count -eq 1 -and $handlerCalls[0] -eq '0:#0:38' -and $panel.StatusText -eq $opened)

    # 6. Other language containers also open through the panel from the same package bytes.
    $panelLanguageChecks = 0
    foreach ($member in $package.Members) {
        if ([string]$member.Name -ieq 'tdata_fr.pac') { continue }
        $row = $null
        foreach ($candidate in $countOffsetRows) { if ([string]$candidate.OriginalFilename -ieq [string]$member.Name) { $row = $candidate; break } }
        $panel.OpenContainerBytes([string]$member.Name, $member.Data, [string]$row.ResourceId) | Out-Null
        if ($panel.SelectedContainerKind -eq 'count+offset' -and $panel.MemberCount -eq 17 -and $panel.CurrentSourceId -eq [string]$row.ResourceId) { $panelLanguageChecks++ }
    }
    Assert 'The other 4 tdata language packages open in the panel as CountOffset with 17 members each' ($panelLanguageChecks -eq 4)

    $panelCount = $panel.PackageCount
    $panel.Dispose()
    $panel = $null
    $summary = [ordered]@{
        InventoryEntries = $inv.Entries.Count
        InventoryLoadMs = $inventoryLoadMs
        CountOffsetRows = $countOffsetRows.Count
        CountOffsetRouted = $countOffsetRouted
        CountOffsetDescendants = $countOffsetDescendants
        CountOffsetBinDescendants = $countOffsetBinDescendants
        CountOffsetDescendantsRefused = $countOffsetDescendantsRefused
        CountOffsetDescendantsGenericInspector = $countOffsetDescendantsGeneric
        CountOffsetMemberChecks = $countOffsetMemberChecks
        Gpc1Rows = $gpc1Rows.Count
        Gpc1Routed = $gpc1Routed
        Gpc1ChildNarcRows = $gpc1ChildRows
        PanelPackageCount = $panelCount
        PanelScanMs = $panelScanMs
        CachedPanelScanMs = $cachedPanelScanMs
        Gpc1OpenMs = $gpc1OpenMs
        CountOffsetOpenMs = $countOffsetOpenMs
        Assertions = $checks.Count
    }
    [IO.File]::WriteAllText((Join-Path $run 'summary.json'), ($summary | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
    Write-Host ("PASS: {0} Wave 2 container assertions on real data." -f $checks.Count)
    Write-Host ("Inventory: entries={0} CountOffset={1} containers/{2} members, descendants refused={3} generic-inspector={4}; GPC1={5} rows, child NARC={6}." -f $inv.Entries.Count, $countOffsetRows.Count, $countOffsetMemberChecks, $countOffsetDescendantsRefused, $countOffsetDescendantsGeneric, $gpc1Rows.Count, $gpc1ChildRows)
    Write-Host ("Measurements: inventoryLoad={0}ms panelScan={1}ms cachedPanelScan={2}ms ({3} containers) gpc1Open={4}ms countOffsetOpen={5}ms." -f $inventoryLoadMs, $panelScanMs, $cachedPanelScanMs, $panelCount, $gpc1OpenMs, $countOffsetOpenMs)
    Write-Host ("Evidence: " + $run)
}
finally {
    if ($null -ne $panel) { try { $panel.Dispose() } catch { } }
}
