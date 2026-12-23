# Independent Agent 4 review check for the BEFF effect-table reader and panel.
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
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-beff-review-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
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
function Normalize-Name([string]$Name) {
    if ($null -eq $Name) { return '' }
    return ([string]$Name).Replace('\', '/').TrimStart('/')
}

$sw = [Diagnostics.Stopwatch]::StartNew()
$inventoryHash = Get-Sha256File $Inventory
Assert 'canonical inventory SHA-256 matches the audit document' ($inventoryHash -eq $expectedInventorySha)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('DqixBeffPreview' -as [type]) -or $null -eq ('DqixBeffPreviewPanel' -as [type]) -or
    $null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('DqixBeffPreview' -as [type]) -or $null -eq ('DqixBeffPreviewPanel' -as [type]) -or
    $null -eq ('DqixArchiveView' -as [type]) -or $null -eq ('Dqix.Working.DqixUniversalInventoryJson' -as [type])) {
    throw 'The reviewed BEFF types did not compile from the checked tree.'
}

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$inventoryLoadMs = $sw.ElapsedMilliseconds
Assert 'the canonical inventory loads with 104,031 rows' ($inv.Entries.Count -eq 104031 -and $inv.Kind -eq 'dqix-universal-resource-inventory')
$beffRows = @()
foreach ($row in $inv.Entries) {
    if ([string]$row.ResourceCategory -ieq 'effect-table') { $beffRows += $row }
}
Assert 'the canonical inventory has 107 effect-table rows' ($beffRows.Count -eq 107)
Assert 'all 107 effect-table rows are BEFF with probable confidence' (@($beffRows | Where-Object { [string]$_.DetectedFormat -ine 'BEFF' -or [string]$_.DetectionConfidence -ine 'probable' -or [string]$_.ResourceId -eq '' }).Count -eq 0)

# Resolve each member by walking its original archive path with the archive reader, then
# compare the member bytes to the inventory size and SHA-256 before the BEFF reader sees them.
$topBytes = @{}
$expectedSections = @{
    'Header' = 107; 'H0 root' = 107; 'H0 track' = 428; 'H0 spawn' = 24;
    'H1 A' = 321; 'H1 B' = 340; 'H1 C' = 321; 'H2 track' = 107;
    'H3 track' = 321; 'H3 position' = 107; 'H4 settings' = 107; 'H5 settings' = 107;
    'H6 color' = 110; 'H6 alpha' = 323; 'H7 settings' = 107; 'H7 scale' = 306;
    'H8 settings' = 107; 'H8 angle' = 202
}
$sections = @{}
foreach ($key in $expectedSections.Keys) { $sections[$key] = 0 }
$previewByPath = @{}
$bytesByPath = @{}
$variantA = 0; $variantB = 0
$rowsTotal = 0; $maxRows = 0; $maxPath = ''
$distinctSha = @{}
$spawnPaths = @()
$svnDuplicates = 0; $duplicateRows = 0
$scan = [Diagnostics.Stopwatch]::StartNew()
foreach ($row in $beffRows) {
    $path = [string]$row.OriginalPath
    $parts = $path -split '!'
    Assert "path $path has a top-level archive and member segments" ($parts.Count -ge 2)
    $top = $parts[0]
    if (!$topBytes.ContainsKey($top)) {
        $topFile = Join-Path $unpacked $top.Replace('/', '\')
        if (!(Test-Path -LiteralPath $topFile -PathType Leaf)) { throw "Top-level archive not found: $topFile" }
        $topBytes[$top] = [IO.File]::ReadAllBytes($topFile)
    }
    [byte[]]$current = $topBytes[$top]
    $source = $top
    for ($i = 1; $i -lt $parts.Count; $i++) {
        $want = Normalize-Name $parts[$i]
        $view = [DqixArchiveView]::Read($current, $source)
        $found = $null
        foreach ($member in $view.MemberList) {
            if ($member.Named -and ((Normalize-Name ([string]$member.Name)) -ieq $want)) { $found = $member; break }
        }
        if ($null -eq $found) { throw "Member $want not found in $source for row $path" }
        $current = $found.Data
        $source = $source + '!' + $want
    }
    $bytes = $current
    $bytesByPath[$path] = $bytes
    Assert "$path matches inventory size" ($bytes.Length -eq [int64]$row.Size)
    $bytesSha = Get-Sha256Bytes $bytes
    Assert "$path matches inventory SHA-256" ($bytesSha -eq ([string]$row.SHA256).ToLowerInvariant())
    if ($distinctSha.ContainsKey($bytesSha)) { $distinctSha[$bytesSha]++ } else { $distinctSha[$bytesSha] = 1 }
    if ($path -like '*.svn/text-base*') {
        $svnDuplicates++
        Assert "$path is marked DuplicateOf" (![string]::IsNullOrEmpty([string]$row.DuplicateOf))
    }
    if (![string]::IsNullOrEmpty([string]$row.DuplicateOf)) { $duplicateRows++ }

    $preview = [DqixBeffPreview]::Read($bytes, $path)
    $previewByPath[$path] = $preview
    Assert "$path parses ok" ($preview.Status -eq 'ok' -and [string]::IsNullOrEmpty([string]$preview.Reason))
    Assert "$path source SHA-256 matches" ($preview.SourceSHA256 -eq $bytesSha)
    Assert "$path has six columns and equal row/record counts" ($preview.Columns.Count -eq 6 -and $preview.ColumnWidths.Count -eq 6 -and $preview.Rows.Count -eq $preview.Records)
    Assert "$path variant is A or B" ($preview.Variant -eq 'A' -or $preview.Variant -eq 'B')
    if ($preview.Variant -eq 'A') { $variantA++ } else { $variantB++ }
    $rowsTotal += $preview.Rows.Count
    if ($preview.Rows.Count -gt $maxRows) { $maxRows = $preview.Rows.Count; $maxPath = $path }
    foreach ($r in $preview.Rows) {
        Assert "$path row has six cells" ($r.Length -eq 6)
        $sec = [string]$r[0]
        if (!$sections.ContainsKey($sec)) { throw "Unexpected section '$sec' in $path" }
        $sections[$sec]++
        for ($c = 0; $c -lt $r.Length; $c++) {
            $cell = [string]$r[$c]
            Assert "$path row has no NaN/Infinity" ($cell -notmatch '(?i)\b(NaN|Infinity)\b')
        }
        if ($sec -eq 'H0 root') {
            $m = [regex]::Match([string]$r[4], '^tracks=4 spawn=(\d+) flag=(-?\d+)$')
            Assert "$path H0 root fields decode" ($m.Success)
            $spawn = [int]$m.Groups[1].Value
            if ($spawn -gt 0) { $spawnPaths += $path; Assert "$path spawn count is 6" ($spawn -eq 6) }
        }
        if ($sec -eq 'H6 color') {
            $m = [regex]::Match([string]$r[5], '^raw=0x([0-9A-Fa-f]{8})$')
            Assert "$path H6 color raw word exists" ($m.Success)
            $color = [Convert]::ToUInt32($m.Groups[1].Value, 16)
            Assert "$path H6 color stays within 0x7fff" ($color -le 0x7fff)
        }
        if ($sec -eq 'H8 settings') {
            if ($preview.Variant -eq 'A') {
                $m = [regex]::Match([string]$r[4], '^base=(-?\d+) rand=(\d+)$')
                Assert "$path variant A H8 settings decode" ($m.Success)
                Assert "$path variant A H8 base angle is 0" ([int]$m.Groups[1].Value -eq 0)
                Assert "$path H8 random byte is 0 or 100" ([int]$m.Groups[2].Value -eq 0 -or [int]$m.Groups[2].Value -eq 100)
            } else {
                $m = [regex]::Match([string]$r[4], '^count=(\d+)$')
                Assert "$path variant B H8 settings decode" ($m.Success)
            }
        }
        if ($sec -eq 'H7 settings' -and $preview.Variant -eq 'B') {
            $m = [regex]::Match([string]$r[4], '^count=(\d+) b5=(\d+) b6=(\d+)$')
            Assert "$path variant B H7 settings decode" ($m.Success)
        }
    }
    if ($preview.Variant -eq 'B') {
        Assert "$path is an expected variant B member" ($path -match '^(data/data/effect/(effcnv_data\.chr!effcnv_data|ev_feather\.chr!ev_feather|ev_feather\.pac!ev_feather))\.beff$')
        Assert "$path variant B note states ROM-only proof" ($preview.Note -match 'Variant B is parsed from ROM bytes' -and $preview.Note -match 'func_02055180 covers only header\[8\]=0xa8')
    } else {
        Assert "$path variant A note names the reference" ($preview.Note -match 'ZevyaDev/dqix-decomp' -and $preview.Note -match 'a106274e8358f70e2f37ddad5edafc97205ac1cf')
    }
}
$scan.Stop()

Assert 'all 107 BEFF rows parsed with 0 refusals' ($previewByPath.Count -eq 107 -and @($previewByPath.Values | Where-Object { $_.Status -ne 'ok' }).Count -eq 0)
Assert 'variants are 104 A and 3 B' ($variantA -eq 104 -and $variantB -eq 3)
Assert 'total preview rows are 3,552' ($rowsTotal -eq 3552)
Assert 'maximum rows in one file is 39' ($maxRows -eq 39)
Assert '29 duplicate rows carry a DuplicateOf link, including 4 .svn rows' ($duplicateRows -eq 29 -and $svnDuplicates -eq 4)
Assert 'distinct member SHA-256 count is 78' ($distinctSha.Count -eq 78)
Assert '4 files carry H0 spawn records' ($spawnPaths.Count -eq 4)
$spawnLeaves = @($spawnPaths | ForEach-Object { ($_ -split '!')[-1] } | Sort-Object)
Assert 'spawn files are em0200, em0210, em0220 and z023120' ((($spawnLeaves -join ',') -ieq 'em0200.beff,em0210.beff,em0220.beff,z023120.beff'))
foreach ($key in $expectedSections.Keys) {
    Assert "section $key has $($expectedSections[$key]) rows" ($sections[$key] -eq $expectedSections[$key])
}
Assert 'all variant B paths are the 3 expected members' (@($beffRows | Where-Object { $previewByPath[[string]$_.OriginalPath].Variant -eq 'B' }).Count -eq 3)
$maxPaths = @($beffRows | Where-Object { $previewByPath[[string]$_.OriginalPath].Rows.Count -eq 39 } | ForEach-Object { [string]$_.OriginalPath })
Assert 'maximum is 39 rows in eb0430.beff and its .svn duplicate' ($maxRows -eq 39 -and $maxPaths.Count -eq 2 -and ($maxPaths -contains 'data/data/bin/btarc.nsarc!eb0430.chr!eb0430.beff') -and ($maxPaths -contains 'data/data/bin/btarc.nsarc!.svn/text-base/eb0430.chr.svn-base!eb0430.beff'))

# Real panel checks on representative members, including nested, slash-prefix, PAC and variant B.
$panel = New-Object DqixBeffPreviewPanel
$report = $panel.ControlReport()
Assert 'panel control report lists required controls' ($report -match 'BeffPreviewGrid' -and $report -match 'BeffPreviewSummary' -and $report -match 'BeffPreviewStatus' -and [DqixBeffPreviewPanel]::MissingControls($report).Count -eq 0)
$samples = @(
    @{ Key = 'data/data/effect/b105040.chr!b105040.beff'; Archive = (Join-Path $unpacked 'data\data\effect\b105040.chr'); Member = 'b105040.beff' },
    @{ Key = 'data/data/bin/btarc.nsarc!eb0400.chr!eb0400.beff'; Archive = (Join-Path $unpacked 'data\data\bin\btarc.nsarc'); Member = 'eb0400.chr!eb0400.beff' },
    @{ Key = 'data/data/effect/z026120.chr!z026120.beff'; Archive = (Join-Path $unpacked 'data\data\effect\z026120.chr'); Member = 'z026120.beff' },
    @{ Key = 'data/data/effect/effcnv_data.chr!effcnv_data.beff'; Archive = (Join-Path $unpacked 'data\data\effect\effcnv_data.chr'); Member = 'effcnv_data.beff' },
    @{ Key = 'data/data/effect/ev_feather.chr!ev_feather.beff'; Archive = (Join-Path $unpacked 'data\data\effect\ev_feather.chr'); Member = 'ev_feather.beff' },
    @{ Key = 'data/data/effect/ev_feather.pac!ev_feather.beff'; Archive = (Join-Path $unpacked 'data\data\effect\ev_feather.pac'); Member = 'ev_feather.beff' },
    @{ Key = 'data/data/bin/btarc.nsarc!.svn/text-base/eb0400.chr.svn-base!eb0400.beff'; Archive = (Join-Path $unpacked 'data\data\bin\btarc.nsarc'); Member = '.svn/text-base/eb0400.chr.svn-base!eb0400.beff' },
    @{ Key = 'data/data/bin/btarc.nsarc!eb0400.chr!eb0400.beff'; Archive = (Join-Path $unpacked 'data\data\bin\btarc.nsarc'); Member = 'btarc.nsarc/eb0400.chr/eb0400.beff' }
)
$sourceHashBefore = @{}
foreach ($f in @('data\data\effect\b105040.chr', 'data\data\effect\ev_feather.pac', 'data\data\bin\btarc.nsarc')) {
    $sourceHashBefore[$f] = Get-Sha256File (Join-Path $unpacked $f)
}
$exported = $null
foreach ($sample in $samples) {
    if (!$previewByPath.ContainsKey($sample.Key)) { throw "Sample path not in 107 rows: $($sample.Key)" }
    $expected = $previewByPath[$sample.Key]
    $shown = $panel.ShowMember($sample.Archive, $sample.Member)
    Assert "panel opens $($sample.Key)" ($shown.Status -eq 'ok' -and $shown.Rows.Count -eq $expected.Rows.Count -and $shown.Variant -eq $expected.Variant -and $shown.SourceSHA256 -eq $expected.SourceSHA256)
    Assert "panel lists every row for $($sample.Key)" ($panel.RowCount -eq $expected.Rows.Count -and $panel.LastPreview.Status -eq 'ok')
    $bmp = $shown.RenderTableBitmap(900, 600, 1000)
    Assert "panel renders a 900x600 bitmap for $($sample.Key)" ($null -ne $bmp -and $bmp.Width -eq 900 -and $bmp.Height -eq 600)
    $bmp.Dispose()
    if ($null -eq $exported) {
        [string[]]$protectedRoots = @($unpacked)
        $exported = $panel.ExportDisplayed($run, $protectedRoots, 900, 600)
        Assert "panel export writes a PNG for $($sample.Key)" (![string]::IsNullOrEmpty($exported.PngPath) -and (Test-Path -LiteralPath $exported.PngPath -PathType Leaf))
        $pngFull = [IO.Path]::GetFullPath($exported.PngPath)
        Assert 'panel export PNG stays under TestRoot' ($pngFull.StartsWith($run, [StringComparison]::OrdinalIgnoreCase))
        Assert 'panel export PNG SHA-256 matches the result' ((Get-Sha256File $pngFull) -eq ([string]$exported.PngSHA256).ToLowerInvariant())
        Assert 'panel export PNG is non-empty' ((Get-Item -LiteralPath $pngFull).Length -gt 1000)
    }
}
# Direct ShowBeff path as well as ShowMember.
$firstSample = $samples[0]
$direct = $panel.ShowBeff($bytesByPath[$firstSample.Key], $firstSample.Key)
Assert 'panel ShowBeff shows all rows' ($direct.Status -eq 'ok' -and $panel.RowCount -eq $previewByPath[$firstSample.Key].Rows.Count)
# Loose .beff path in the temp folder.
$looseDir = Join-Path $run 'loose'
[void][IO.Directory]::CreateDirectory($looseDir)
$loose = Join-Path $looseDir 'eb0430.beff'
$looseKey = 'data/data/bin/btarc.nsarc!eb0430.chr!eb0430.beff'
Assert 'loose sample is one of the 107 rows' ($previewByPath.ContainsKey($looseKey))
[IO.File]::WriteAllBytes($loose, $bytesByPath[$looseKey])
$looseShown = $panel.ShowMember($loose, 'eb0430.beff')
Assert 'panel ShowMember opens a loose BEFF file' ($looseShown.Status -eq 'ok' -and $looseShown.Rows.Count -eq $previewByPath[$looseKey].Rows.Count -and $panel.RowCount -eq 39)
# Named refusals on real archive paths.
$missingMember = $panel.ShowMember($firstSample.Archive, 'not_there.beff')
Assert 'panel names a missing real archive member' ($missingMember.Status -eq 'refused' -and $missingMember.Reason -match 'member not found' -and $panel.RowCount -eq 0)
$missingArchive = $panel.ShowMember((Join-Path $run 'not_there.nsarc'), 'eb0400.chr!eb0400.beff')
Assert 'panel names a missing archive' ($missingArchive.Status -eq 'refused' -and $missingArchive.Reason -match 'archive is missing')
$shortPreview = [DqixBeffPreview]::Read((New-Object byte[] 8), 'short.beff')
Assert 'short BEFF member is refused by name' ($shortPreview.Status -eq 'refused' -and $shortPreview.Reason -match 'shorter than the 36-byte header')
foreach ($f in $sourceHashBefore.Keys) {
    Assert "source file unchanged: $f" ((Get-Sha256File (Join-Path $unpacked $f)) -eq $sourceHashBefore[$f])
}

Write-Host ("Independent BEFF review passed: $script:passed checks; rows=107; parsed=107; refused=0; variantsA=$variantA; variantsB=$variantB; previewRows=$rowsTotal; maxRows=$maxRows; distinctSha=$($distinctSha.Count); duplicateRows=$duplicateRows; svnDuplicates=$svnDuplicates; spawnFiles=$($spawnPaths.Count); panelOpens=$($samples.Count + 2); exports=1; inventoryLoadMs=$inventoryLoadMs; beffScanMs=$($scan.ElapsedMilliseconds)")
exit 0
