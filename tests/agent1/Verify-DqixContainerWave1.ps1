# Agent 1 Wave 1 real-data check for the NARC/PAC container reader, Packages panel and All Files routes.
# Runs on the real prepared workspace and the real universal inventory, read-only, and writes only
# temporary exports under %TEMP%.
#
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixContainerWave1.ps1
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
function Sha256-File([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
$run = Join-Path $env:TEMP ('dqix-agent1-wave1-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)

$panel = $null
try {
    $data = Join-Path $Unpacked 'data\data'
    $pacPath = Join-Path $data 'ani\bg_btl3.pac'
    $narcPath = Join-Path $data 'chara_sub\s224a.chr'
    $datPath = Join-Path $data 'bin\battleaction.dat'
    $gp2Path = Join-Path $data 'ani\bg_cm_ec.gp2'
    $gp2NarcPath = Join-Path $data 'ani\bgii20.gp2'
    foreach ($path in @($pacPath, $narcPath, $datPath, $gp2Path, $gp2NarcPath)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Real sample file is missing: $path" }
    }

    # 1. The real inventory: counts, routes and the tdata CountOffset report.
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
    $sw.Stop()
    $inventoryLoadMs = $sw.ElapsedMilliseconds
    Assert 'The real universal inventory loads' ($inv.Entries.Count -eq 104031 -and $inv.Kind -eq 'dqix-universal-resource-inventory')

    $narcRows = 0; $pacRows = 0; $narcRouted = 0; $pacRouted = 0
    $pacChildRows = 0; $pacChildRouted = 0; $pacChildUnrouted = 0
    $pacChildFormats = @{}
    $countOffsetRows = 0; $countOffsetChildren = 0; $countOffsetUnrouted = 0; $countOffsetRefused = 0
    $countOffsetDescendants = 0; $countOffsetBinDescendants = 0; $countOffsetDescendantsRouted = 0; $countOffsetDescendantsGeneric = 0; $beffRouted = 0
    $tdataPacNames = [Collections.Generic.List[string]]::new()
    $bgPacRow = $null; $s224Row = $null; $battleDatRow = $null; $bgiiNestedRow = $null; $nestedPacRow = $null
    foreach ($row in $inv.Entries) {
        $format = [string]$row.DetectedFormat
        $category = [string]$row.ResourceCategory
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
        if ([string]$row.OriginalPath -ieq 'data/data/ani/bg_btl3.pac') { $bgPacRow = $row }
        if ([string]$row.OriginalPath -ieq 'data/data/chara_sub/s224a.chr') { $s224Row = $row }
        if ([string]$row.OriginalPath -ieq 'data/data/bin/battleaction.dat') { $battleDatRow = $row }
        if ([string]$row.ResourceId -ieq 'fat:96!0') { $bgiiNestedRow = $row }
        if ([string]$row.ResourceId -ieq 'fat:42!0') { $nestedPacRow = $row }
        if ($format -ieq 'CountOffset') {
            $countOffsetRows++
            $countOffsetChildren += [int]$row.ChildCount
            if (-not [string]::IsNullOrEmpty($row.OriginalFilename) -and $row.OriginalFilename -like 'tdata_*.pac') {
                $tdataPacNames.Add([string]$row.OriginalFilename)
            }
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if (-not $route.HasViewer) { $countOffsetUnrouted++ }
        }
        $parent = $inv.Find([string]$row.ParentResourceId)
        $hasPacAncestor = $false
        $hasCountOffsetAncestor = $false
        $cursor = $parent
        $guard = 0
        while ($null -ne $cursor -and $guard -lt 32) {
            if ([string]$cursor.DetectedFormat -ieq 'PAC') { $hasPacAncestor = $true }
            if ([string]$cursor.DetectedFormat -ieq 'CountOffset') { $hasCountOffsetAncestor = $true }
            $cursor = $inv.Find([string]$cursor.ParentResourceId)
            $guard++
        }
        if ($hasPacAncestor) {
            $pacChildRows++
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($route.HasViewer) { $pacChildRouted++ } else { $pacChildUnrouted++ }
            $key = $category + '/' + $format + '->' + $(if ($route.HasViewer) { $route.Viewer } else { 'none' })
            if ($pacChildFormats.ContainsKey($key)) { $pacChildFormats[$key]++ } else { $pacChildFormats[$key] = 1 }
        }
        if ($hasCountOffsetAncestor) {
            $countOffsetDescendants++
            if ([string]$row.OriginalFilename -like '*.bin') { $countOffsetBinDescendants++ }
            $route = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($route.HasViewer -and $route.Viewer -ceq 'Generic inspector' -and $route.IsGenericInspector -and $route.Reason -match 'tdata' -and $route.Reason -match 'CountOffset' -and $route.Reason -notmatch 'Unknown entry') { $countOffsetDescendantsGeneric++ }
            elseif ($route.HasViewer) { $countOffsetDescendantsRouted++ }
            elseif ($route.Reason -match 'tdata' -and $route.Reason -match 'CountOffset' -and $route.Reason -notmatch 'Unknown entry') { $countOffsetRefused++ }
        }
        if ($hasPacAncestor -and $format -ieq 'BEFF' -and $category -ieq 'effect-table') {
            $beffRoute = [Dqix.Working.DqixAllFilesRoute]::Route($row)
            if ($beffRoute.HasViewer -and $beffRoute.Viewer -eq 'Effect tables') { $beffRouted++ }
        }
    }
    Assert 'All 6,049 real NARC inventory rows route to Packages' ($narcRows -eq 6049 -and $narcRouted -eq 6049)
    Assert 'All 466 real PAC inventory rows route to Packages' ($pacRows -eq 466 -and $pacRouted -eq 466)
    Assert '2,087 real PAC descendants route to their own viewers, including the one BEFF effect table' ($pacChildRows -eq 2087 -and $pacChildRouted -eq 2087 -and $pacChildUnrouted -eq 0 -and $beffRouted -eq 1)
    Assert 'The real inventory keeps 5 CountOffset containers with 85 .bin descendants' ($countOffsetRows -eq 5 -and $countOffsetChildren -eq 85 -and $countOffsetDescendants -eq 85 -and $countOffsetBinDescendants -eq 85 -and $tdataPacNames.Count -eq 5)
    Assert 'All 5 CountOffset rows route to Packages after Wave 2' ($countOffsetUnrouted -eq 0)
    Assert 'All 85 CountOffset .bin descendants route to Generic inspector with the named tdata reason' ($countOffsetDescendantsRouted -eq 0 -and $countOffsetRefused -eq 0 -and $countOffsetDescendantsGeneric -eq 85)
    Assert 'The real PAC, NARC and .dat sample rows are present in the inventory' ($null -ne $bgPacRow -and $null -ne $s224Row -and $null -ne $battleDatRow -and $null -ne $bgiiNestedRow -and $null -ne $nestedPacRow)
    Assert 'The real PAC sample route in the inventory is Packages' ($bgPacRow.DetectedFormat -eq 'PAC' -and $bgPacRow.ChildCount -eq 13 -and [Dqix.Working.DqixAllFilesRoute]::Route($bgPacRow).Viewer -eq 'Packages')
    Assert 'The real nested PAC fat:42!0 (bg_cm_ec.pac) route in the inventory is Packages' ($nestedPacRow.DetectedFormat -eq 'PAC' -and $nestedPacRow.ChildCount -eq 9 -and [Dqix.Working.DqixAllFilesRoute]::Route($nestedPacRow).Viewer -eq 'Packages')
    Assert 'The real nested NARC fat:96!0 (bgii20_de.pac) route in the inventory is Packages' ($bgiiNestedRow.DetectedFormat -eq 'NARC' -and $bgiiNestedRow.ChildCount -eq 3 -and [Dqix.Working.DqixAllFilesRoute]::Route($bgiiNestedRow).Viewer -eq 'Packages')

    # 2. Packages panel scanning the real prepared workspace and opening containers.
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $panel = [DqixPackagePanel]::new($Unpacked)
    $sw.Stop()
    $scanMs = $sw.ElapsedMilliseconds
    Assert 'The Packages panel scans the prepared workspace for NARC/PAC/GPC containers' ($panel.PackageCount -gt 1000)

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $message = $panel.OpenContainerFile('bg_btl3.pac', $pacPath, [string]$bgPacRow.ResourceId) | Out-Null
    $sw.Stop()
    $pacOpenMs = $sw.ElapsedMilliseconds
    Assert 'bg_btl3.pac opens as a PAC container' ($panel.SelectedContainerKind -eq 'PAC' -and $panel.SelectedContainer.Kind -eq 'PAC')
    Assert 'bg_btl3.pac lists the 13 inventory children' ($panel.MemberCount -eq 13 -and $panel.SelectedContainer.MemberCount -eq 13 -and $panel.CurrentSourceId -eq [string]$bgPacRow.ResourceId)
    Assert 'The panel status names the PAC, its members and its bytes' ($panel.StatusText -match 'PAC container "bg_btl3\.pac": 13 member\(s\)' -and $panel.StatusText -match 'named' -and $panel.StatusText -match 'stored byte')
    $pacMember = $panel.SelectedContainer.MemberAt(0)
    $pacMemberName = [DqixContainerView]::MemberName($pacMember)
    $pacMemberDir = Join-Path $run 'pac-member'; [void][IO.Directory]::CreateDirectory($pacMemberDir)
    $pacOut = $panel.ExportMemberTo(0, $pacMemberDir)
    $pacOutFile = Join-Path $pacOut $pacMemberName
    Assert 'A chosen PAC member extracts with its stored name' (Test-Path -LiteralPath $pacOutFile)
    Assert 'The extracted PAC member matches the decoded reader bytes' ((Sha256-File $pacOutFile) -eq [DqixAllFiles]::Sha256($pacMember.Data))
    $pacAllDir = Join-Path $run 'pac-all'; [void][IO.Directory]::CreateDirectory($pacAllDir)
    $pacAllOut = $panel.ExportMembersTo($pacAllDir)
    $pacAllFiles = @(Get-ChildItem -LiteralPath $pacAllOut -Recurse -File)
    Assert 'Exporting every PAC member writes all 13 files' ($pacAllFiles.Count -eq 13)
    $pacOrigDir = Join-Path $run 'pac-original'; [void][IO.Directory]::CreateDirectory($pacOrigDir)
    $pacOrigOut = $panel.ExportOriginalTo($pacOrigDir)
    Assert 'The PAC original export is byte-identical to the source' ((Sha256-File (Join-Path $pacOrigOut 'bg_btl3.pac')) -eq (Sha256-File $pacPath))
    $handlerCalls = [Collections.Generic.List[string]]::new()
    $handlerType = [DqixPackagePanel].GetProperty('MemberOpenHandler').PropertyType
    $handlerBlock = { param($i, $n, $d) $handlerCalls.Add(('{0}:{1}:{2}' -f $i, $n, $d.Length)); return ('opened member ' + $n) }
    $panel.MemberOpenHandler = [System.Management.Automation.LanguagePrimitives]::ConvertTo($handlerBlock, $handlerType)
    $panel.SelectMember($pacMemberName)
    Assert 'The selected member name matches the chosen row' ($panel.SelectedMemberName -eq $pacMemberName)
    $opened = $panel.OpenSelectedMember()
    Assert 'Open member calls the attached viewer handler with the member bytes' ($opened -eq ('opened member ' + $pacMemberName) -and $handlerCalls.Count -eq 1 -and $panel.StatusText -eq $opened)
    $refused = $false
    try { $panel.ExportMemberTo(0, (Split-Path -Parent $pacPath)) | Out-Null } catch { $refused = $true }
    Assert 'A member export refuses to write beside the source container' $refused

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $panel.OpenContainerFile('s224a.chr', $narcPath, [string]$s224Row.ResourceId) | Out-Null
    $sw.Stop()
    $narcOpenMs = $sw.ElapsedMilliseconds
    Assert 's224a.chr opens as a NARC container' ($panel.SelectedContainerKind -eq 'NARC' -and $panel.SelectedContainer.Kind -eq 'NARC')
    Assert 's224a.chr lists the 4 named inventory members' ($panel.MemberCount -eq 4 -and $panel.SelectedContainer.NamedMembers -eq 4 -and $s224Row.ChildCount -eq 4)
    Assert 's224a.chr keeps the BTNF member name' ($null -ne $panel.SelectedContainer.FindMember('stand.nsbtp'))
    $narcMember = $panel.SelectedContainer.FindMember('stand.nsbtp')
    $narcDir = Join-Path $run 'narc-member'; [void][IO.Directory]::CreateDirectory($narcDir)
    $narcOut = $panel.ExportMemberTo('stand.nsbtp', $narcDir)
    $narcOutFile = Join-Path $narcOut 'stand.nsbtp'
    Assert 'The chosen NARC member extracts by its BTNF name' ((Test-Path -LiteralPath $narcOutFile) -and (Sha256-File $narcOutFile) -eq [DqixAllFiles]::Sha256($narcMember.Data))
    $narcOrigDir = Join-Path $run 'narc-original'; [void][IO.Directory]::CreateDirectory($narcOrigDir)
    $narcOrigOut = $panel.ExportOriginalTo($narcOrigDir)
    Assert 'The NARC original export is byte-identical to the source' ((Sha256-File (Join-Path $narcOrigOut 's224a.chr')) -eq (Sha256-File $narcPath))

    $panel.OpenContainerFile('battleaction.dat', $datPath, [string]$battleDatRow.ResourceId) | Out-Null
    Assert 'battleaction.dat opens as a PAC container by header, not extension' ($panel.SelectedContainerKind -eq 'PAC' -and $panel.MemberCount -eq 53 -and [string]$battleDatRow.ChildCount -eq '53')
    Assert 'battleaction.dat keeps the BACT record name sp009.bact' ($null -ne $panel.SelectedContainer.FindMember('sp009.bact'))

    # 3. Real nested containers inside GPC2 packages, read from the validated package member bytes.
    $package = [DqixPackage]::ReadFile($gp2Path)
    $nested = $null
    foreach ($member in $package.Members) { if ($member.Name -ieq 'bg_cm_ec.pac') { $nested = $member; break } }
    Assert 'bg_cm_ec.gp2 holds the nested bg_cm_ec.pac member' ($null -ne $nested)
    $nestedView = [DqixContainerReader]::Read($nested.Data, $nested.Name, '')
    Assert 'The nested PAC reads as a PAC with its 9 inventory members' ($nestedView.Kind -eq 'PAC' -and $nestedView.MemberCount -eq 9 -and $nestedView.MemberCount -eq [int]$nestedPacRow.ChildCount -and $nestedView.NamedMembers -eq 9)
    $packageNarc = [DqixPackage]::ReadFile($gp2NarcPath)
    $nestedNarc = $null
    foreach ($member in $packageNarc.Members) { if ($member.Name -ieq 'bgii20_de.pac') { $nestedNarc = $member; break } }
    Assert 'bgii20.gp2 holds the nested bgii20_de.pac member' ($null -ne $nestedNarc)
    $nestedNarcView = [DqixContainerReader]::Read($nestedNarc.Data, $nestedNarc.Name, '')
    Assert 'The nested .pac named bgii20_de.pac reads as a NARC by header with its 3 inventory members' ($nestedNarcView.Kind -eq 'NARC' -and $nestedNarcView.MemberCount -eq 3 -and $nestedNarcView.MemberCount -eq [int]$bgiiNestedRow.ChildCount -and $nestedNarcView.NamedMembers -eq 3)
    $nestedPacDir = Join-Path $run 'nested-pac-original'; [void][IO.Directory]::CreateDirectory($nestedPacDir)
    $nestedPacOut = $nestedView.ExportOriginalTo($nestedPacDir)
    Assert 'The nested PAC original export uses its known display name bg_cm_ec.pac, not container.bin' ((Test-Path -LiteralPath (Join-Path $nestedPacOut 'bg_cm_ec.pac') -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $nestedPacOut 'container.bin')) -and (Sha256-File (Join-Path $nestedPacOut 'bg_cm_ec.pac')) -eq [DqixAllFiles]::Sha256($nested.Data))
    $nestedNarcDir = Join-Path $run 'nested-narc-original'; [void][IO.Directory]::CreateDirectory($nestedNarcDir)
    $nestedNarcOut = $nestedNarcView.ExportOriginalTo($nestedNarcDir)
    Assert 'The nested NARC original export uses its known display name bgii20_de.pac, not container.bin' ((Test-Path -LiteralPath (Join-Path $nestedNarcOut 'bgii20_de.pac') -PathType Leaf) -and -not (Test-Path -LiteralPath (Join-Path $nestedNarcOut 'container.bin')) -and (Sha256-File (Join-Path $nestedNarcOut 'bgii20_de.pac')) -eq [DqixAllFiles]::Sha256($nestedNarc.Data))

    # 4. Empty folder and error handling.
    $empty = Join-Path $run 'empty'; [void][IO.Directory]::CreateDirectory($empty)
    Assert 'An empty folder lists no container' ($([DqixPackagePanel]::new($empty)).PackageCount -eq 0)
    $badBytes = [Text.Encoding]::ASCII.GetBytes('NOTACONTAINER')
    $badRefused = $false
    try { [DqixContainerReader]::Read($badBytes, 'bad.bin', '') | Out-Null } catch { $badRefused = $true }
    Assert 'Non-container bytes are refused by the container reader' $badRefused
    $panelPackageCount = $panel.PackageCount
    $panel.Dispose()

    $routeSummary = @($pacChildFormats.GetEnumerator() | Sort-Object Name | ForEach-Object { [ordered]@{ Route = $_.Key; Count = $_.Value } })
    $summary = [ordered]@{
        InventoryEntries = $inv.Entries.Count
        InventoryLoadMs = $inventoryLoadMs
        NarcRows = $narcRows; NarcRouted = $narcRouted
        PacRows = $pacRows; PacRouted = $pacRouted
        PacDescendantRows = $pacChildRows; PacDescendantRouted = $pacChildRouted; PacDescendantUnrouted = $pacChildUnrouted
        PacDescendantRoutes = $routeSummary
        CountOffsetRows = $countOffsetRows; CountOffsetChildren = $countOffsetChildren; CountOffsetDescendants = $countOffsetDescendants; TdataPacNames = @($tdataPacNames.ToArray())
        PanelPackageCount = $panelPackageCount
        PanelScanMs = $scanMs; PacOpenMs = $pacOpenMs; NarcOpenMs = $narcOpenMs
        Assertions = $checks.Count
    }
    [IO.File]::WriteAllText((Join-Path $run 'summary.json'), ($summary | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
    Write-Host ("PASS: {0} Wave 1 container assertions on real data." -f $checks.Count)
    Write-Host ("Inventory: entries={0} NARC={1} PAC={2} PAC-descendants={3} CountOffset={4} containers/{5} .bin children." -f $inv.Entries.Count, $narcRows, $pacRows, $pacChildRows, $countOffsetRows, $countOffsetChildren)
    Write-Host ("Measurements: inventoryLoad={0}ms panelScan={1}ms ({2} containers) pacOpen={3}ms narcOpen={4}ms." -f $inventoryLoadMs, $scanMs, $panel.PackageCount, $pacOpenMs, $narcOpenMs)
    foreach ($entry in $routeSummary) { Write-Host ("PAC descendant route: {0} = {1}" -f $entry.Route, $entry.Count) }
    Write-Host ("Evidence: " + $run)
}
finally {
    if ($null -ne $panel) { try { $panel.Dispose() } catch { } }
}
