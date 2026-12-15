<#
.SYNOPSIS
Opens the universal All Files page headlessly against a real universal-inventory.json and
its prepared workspace, and verifies controls, retention, tree browsing, filters, hex bytes,
extraction rules and OpenMember dispatch wiring.
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. Pass -Inventory and -Workspace (or set
DQIX_UNIVERSAL_INVENTORY and DQIX_WORKSPACE). -Rom is optional; when supplied, a ROM-backed
gap row's hex bytes are also compared with the ROM. The test writes only under %TEMP% and
never changes the ROM or the prepared workspace.
#>
[CmdletBinding()]
param(
    [string]$Inventory = '',
    [string]$Workspace = '',
    [string]$Rom = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }

if ([string]::IsNullOrWhiteSpace($Inventory)) { $Inventory = [string]$env:DQIX_UNIVERSAL_INVENTORY }
if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = [string]$env:DQIX_WORKSPACE }
if ([string]::IsNullOrWhiteSpace($Rom)) {
    $Rom = [string]$env:DQIX_ROM
    if ([string]::IsNullOrWhiteSpace($Rom)) { $Rom = [string]$env:DQIX_ROM_PATH }
}
if ([string]::IsNullOrWhiteSpace($Inventory)) {
    $defaultInventory = Join-Path (Join-Path $env:TEMP 'dqix-universal-inventory') 'universal-inventory.json'
    if (Test-Path -LiteralPath $defaultInventory -PathType Leaf) { $Inventory = $defaultInventory }
}
if ([string]::IsNullOrWhiteSpace($Inventory) -or -not (Test-Path -LiteralPath $Inventory -PathType Leaf)) {
    throw "Universal inventory JSON not found. Pass -Inventory or set DQIX_UNIVERSAL_INVENTORY. Tried: $Inventory"
}
$Inventory = (Resolve-Path -LiteralPath $Inventory).Path
if ([string]::IsNullOrWhiteSpace($Workspace)) {
    $summaryPath = Join-Path (Split-Path -Parent $Inventory) 'universal-inventory-summary.json'
    if (Test-Path -LiteralPath $summaryPath -PathType Leaf) {
        try {
            $summary = [IO.File]::ReadAllText($summaryPath) | ConvertFrom-Json
            if ($null -ne $summary.PSObject.Properties['WorkspaceCheck'] -and $summary.WorkspaceCheck.Checked) {
                $Workspace = [string]$summary.WorkspaceCheck.Workspace
            }
        } catch { }
    }
}
if ([string]::IsNullOrWhiteSpace($Workspace) -or -not (Test-Path -LiteralPath $Workspace -PathType Container)) {
    throw "Prepared workspace not found. Pass -Workspace or set DQIX_WORKSPACE. Tried: $Workspace"
}
$Workspace = (Resolve-Path -LiteralPath $Workspace).Path
if (-not [string]::IsNullOrWhiteSpace($Rom)) {
    if (-not (Test-Path -LiteralPath $Rom -PathType Leaf)) { throw "ROM not found: $Rom" }
    $Rom = (Resolve-Path -LiteralPath $Rom).Path
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if (-not ('Dqix.Working.AllFilesPage' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs')
    . (Join-Path $PSScriptRoot 'CompileAll2.ps1')
}

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name" }
}
function Count-WorkspaceFiles([string]$Root) {
    return [IO.Directory]::GetFiles($Root, '*', [IO.SearchOption]::AllDirectories).Length
}

# Independently reads the inventory JSON one entry line at a time and derives the expected
# counts and sample rows. This shares no loader code with the page.
function Read-InventoryExpectations([string]$Path) {
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $stats = @{
        Total = 0; Unknown = 0; Refused = 0; WrapperOnly = 0
        CategoryModel = 0; FormatNARC = 0; ExtensionNsbmd = 0; ContainerROM = 0
        StatusUnknown = 0; ExtractionWorkspace = 0; SearchNsbmd = 0; ModelNsbmd = 0
    }
    $memberSeen = $false
    $samples = @{
        KnownId = ''; KnownSha = ''; KnownSize = 0; KnownFilename = ''
        UnknownId = ''; UnknownSha = ''; UnknownSize = 0; UnknownFilename = ''; UnknownParent = ''
        WrapperId = ''; WrapperFormat = ''; WrapperFilename = ''
        RefusedId = ''; RefusedMessage = ''; RefusedFilename = ''
        NestedId = ''; NestedParentId = ''; NestedFilename = ''; NestedChildCount = 0; NestedParentFilename = ''; NestedParentChildCount = 0
        MemberId = ''; MemberSha = ''; MemberSize = 0; MemberFilename = ''; MemberDepth = 0
        GapId = ''; GapOffset = 0; GapSize = 0
        BatchA = ''; BatchB = ''; BatchC = ''
    }
    $reader = New-Object IO.StreamReader($Path, [Text.Encoding]::UTF8)
    try {
        while (($line = $reader.ReadLine()) -ne $null) {
            $trim = $line.Trim()
            if (-not $trim.StartsWith('{"OriginalFilename"')) { continue }
            if ($trim.EndsWith(',')) { $trim = $trim.Substring(0, $trim.Length - 1) }
            $row = $serializer.DeserializeObject($trim)
            if ($null -eq $row) { continue }
            $stats.Total++
            $id = [string]$row['ResourceId']
            $filename = [string]$row['OriginalFilename']
            $originalPath = [string]$row['OriginalPath']
            $sourceContainer = [string]$row['SourceContainer']
            $category = [string]$row['ResourceCategory']
            $format = [string]$row['DetectedFormat']
            $confidence = [string]$row['DetectionConfidence']
            $parsing = [string]$row['ParsingStatus']
            $identification = [string]$row['IdentificationStatus']
            $extraction = [string]$row['ExtractionAvailability']
            $sha = [string]$row['SHA256']
            $size = [long]$row['Size']
            $childCount = [int]$row['ChildCount']
            $parentId = [string]$row['ParentResourceId']
            $extension = ''
            if (-not [string]::IsNullOrEmpty($filename)) {
                try { $extension = [IO.Path]::GetExtension($filename).ToLowerInvariant() } catch { $extension = '' }
            }
            $isUnknown = $identification.Equals('unknown', [StringComparison]::OrdinalIgnoreCase)
            $isRefused = $parsing.Equals('refused', [StringComparison]::OrdinalIgnoreCase)
            $isWrapper = $confidence.Equals('wrapper-only', [StringComparison]::OrdinalIgnoreCase)
            if ($isUnknown) { $stats.Unknown++ }
            if ($isRefused) { $stats.Refused++ }
            if ($isWrapper) { $stats.WrapperOnly++ }
            if ($category.Equals('model', [StringComparison]::OrdinalIgnoreCase)) { $stats.CategoryModel++ }
            if ($format.Equals('NARC', [StringComparison]::OrdinalIgnoreCase)) { $stats.FormatNARC++ }
            if ($extension -eq '.nsbmd') { $stats.ExtensionNsbmd++ }
            if ($sourceContainer.Equals('ROM', [StringComparison]::OrdinalIgnoreCase)) { $stats.ContainerROM++ }
            if ($identification.Equals('unknown', [StringComparison]::OrdinalIgnoreCase)) { $stats.StatusUnknown++ }
            if ($extraction.Equals('workspace', [StringComparison]::OrdinalIgnoreCase)) { $stats.ExtractionWorkspace++ }
            $searchHit = $originalPath.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $sourceContainer.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $filename.IndexOf('nsbmd', [StringComparison]::OrdinalIgnoreCase) -ge 0
            if ($searchHit) { $stats.SearchNsbmd++ }
            if ($category.Equals('model', [StringComparison]::OrdinalIgnoreCase) -and $extension -eq '.nsbmd') {
                $stats.ModelNsbmd++
            }
            if ($id -eq 'fat:0') {
                $samples.KnownId = $id; $samples.KnownSha = $sha; $samples.KnownSize = $size; $samples.KnownFilename = $filename
            }
            if ($samples.UnknownId -eq '' -and $isUnknown) {
                $samples.UnknownId = $id; $samples.UnknownSha = $sha; $samples.UnknownSize = $size
                $samples.UnknownFilename = $filename; $samples.UnknownParent = $parentId
            }
            if ($samples.WrapperId -eq '' -and $isWrapper) {
                $samples.WrapperId = $id; $samples.WrapperFormat = $format; $samples.WrapperFilename = $filename
            }
            if ($samples.RefusedId -eq '' -and $isRefused) {
                $samples.RefusedId = $id; $samples.RefusedMessage = [string]$row['ParseMessage']; $samples.RefusedFilename = $filename
            }
            if ($samples.NestedId -eq '' -and $childCount -gt 0 -and $parentId -ne '') {
                $samples.NestedId = $id; $samples.NestedParentId = $parentId; $samples.NestedFilename = $filename
                $samples.NestedChildCount = $childCount
            }
            if ($id -eq 'fat:6458!0!0') {
                $memberSeen = $true
                $samples.MemberId = $id; $samples.MemberSha = $sha; $samples.MemberSize = $size
                $samples.MemberFilename = $filename; $samples.MemberDepth = [int]$row['Depth']
            }
            if (-not $memberSeen -and $samples.MemberId -eq '' -and [int]$row['Depth'] -ge 2 -and $size -gt 0 -and $size -le 4096) {
                $samples.MemberId = $id; $samples.MemberSha = $sha; $samples.MemberSize = $size
                $samples.MemberFilename = $filename; $samples.MemberDepth = [int]$row['Depth']
            }
            if ($samples.GapId -eq '' -and $id.StartsWith('gap:') -and $size -gt 256) {
                $samples.GapId = $id; $samples.GapOffset = [long]$row['Offset']; $samples.GapSize = $size
            }
            if ($extraction.Equals('workspace', [StringComparison]::OrdinalIgnoreCase) -and $size -gt 0 -and [string]$row['WorkspacePath'] -ne '') {
                if ($samples.BatchA -eq '') { $samples.BatchA = $id }
                elseif ($samples.BatchB -eq '') { $samples.BatchB = $id }
                elseif ($samples.BatchC -eq '') { $samples.BatchC = $id }
            }
        }
    } finally { $reader.Close() }
    if ($samples.NestedId -ne '') {
        # The parent is guaranteed to exist and has a larger ChildCount; the page's own find
        # supplies the row object, so the expected parent fields are read in a second tiny scan
        # only if needed by the caller.
    }
    return @{ Stats = $stats; Samples = $samples }
}

$expected = Read-InventoryExpectations $Inventory
$stats = $expected.Stats
$samples = $expected.Samples
Write-Host ("Inventory scanned independently: {0} entries, unknown {1}, wrapper-only {2}, refused {3}." -f $stats.Total, $stats.Unknown, $stats.WrapperOnly, $stats.Refused)

$runRoot = Join-Path $env:TEMP ('dqix-all-files-page-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($runRoot)
$form = $null
$page = $null
$loadMilliseconds = 0
$pageCount = 0
$pageSize = 0
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    $form = New-Object Windows.Forms.Form
    $form.Name = 'AllFilesPageHeadlessHost'
    $form.ShowInTaskbar = $false
    $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object Drawing.Point(-20000, -20000)
    $form.Size = New-Object Drawing.Size(1360, 900)
    $page = [Dqix.Working.AllFilesPage]::new()
    $form.Controls.Add($page)
    [void]$form.Handle
    [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()

    # Controls and layout conventions.
    Assert 'The page is a UserControl with Dock = Fill' ($page -is [Windows.Forms.UserControl] -and $page.Dock -eq [Windows.Forms.DockStyle]::Fill)
    Assert 'The page has its expected name' ($page.Name -eq 'AllFilesPage')
    $report = $page.ControlReport()
    $missing = @([Dqix.Working.AllFilesPage]::MissingControls($report))
    Assert 'ControlReport lists every required control' ($missing.Count -eq 0 -and ([Dqix.Working.AllFilesPage]::RequiredControls.Count -ge 25))
    $requiredActual = @('AllFilesPage', 'AllFilesSearch', 'AllFilesList', 'AllFilesDetails', 'AllFileOffset', 'AllFileLength',
        'ShowByteRange', 'AllFileHex', 'AllFilesBreadcrumbs', 'AllFilesSplit', 'AllFilesStatus', 'OpenInViewer', 'ExtractSelectedFiles')
    foreach ($name in $requiredActual) {
        Assert "Control '$name' exists in the live page tree" (@($form.Controls.Find($name, $true)).Count -ge 1)
    }

    # Laziness: construction and handle creation must not load the inventory.
    Assert 'Constructing the page does not load the inventory' (-not $page.IsLoaded -and $null -eq $page.Inventory -and $page.TotalCount -eq 0)
    Assert 'The lazy placeholder status is shown before load' ($page.StatusText -match 'open this tab')
    $page.SetWorkspace($Workspace)
    $page.SetInventoryPath($Inventory)
    if (-not [string]::IsNullOrWhiteSpace($Rom)) {
        $page.SetRomPath($Rom)
        Assert 'The page exposes the ROM path it was given' ($page.RomPath -eq $Rom)
    }
    Assert 'Setting inputs does not load the inventory' (-not $page.IsLoaded)
    $page.EnsureLoaded()
    $loadWatch = [Diagnostics.Stopwatch]::StartNew()
    while (-not $page.IsLoaded -and $loadWatch.ElapsedMilliseconds -lt 180000) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 20
        if (-not $page.IsLoading -and $loadWatch.ElapsedMilliseconds -gt 1000 -and -not $page.IsLoaded) { break }
    }
    if (-not $page.IsLoaded) { Write-Host ("Load diagnostic: IsLoading={0} IsHandleCreated={1} Status={2}" -f $page.IsLoading, $page.IsHandleCreated, $page.StatusText) }
    Assert 'EnsureLoaded loads the inventory on a worker and applies it on the UI thread' ($page.IsLoaded -and $page.Inventory -ne $null)
    Assert 'TotalCount matches the JSON entry count' ($page.TotalCount -eq $stats.Total)
    Assert 'UnknownCount matches the JSON count' ($page.UnknownCount -eq $stats.Unknown)
    Assert 'RefusedCount matches the JSON count' ($page.RefusedCount -eq $stats.Refused)
    Assert 'WrapperOnlyCount matches the JSON count' ($page.WrapperOnlyCount -eq $stats.WrapperOnly)
    Assert 'VisibleCount starts at every entry' ($page.VisibleCount -eq $stats.Total)

    # Paging: one page of live rows only.
    Assert 'PageSize is 500' ($page.PageSizeValue -eq 500)
    Assert 'The list holds one page of rows, not every entry' (@($page.CurrentPageRows()).Count -eq 500)
    Assert 'PageCount matches the JSON count' ($page.PageCount -eq [int][Math]::Ceiling($stats.Total / 500.0))
    Assert 'Page label names the first page range' ($page.PageLabel -eq ('1-500 of ' + $stats.Total))
    $page.GoToPage(1)
    $pageTwoRows = @($page.CurrentPageRows())
    Assert 'Page 2 shows the next 500 rows' ($pageTwoRows.Count -eq 500 -and $pageTwoRows[0].ResourceId -eq $page.Inventory.Entries[500].ResourceId)
    $page.GoToPage($page.PageCount - 1)
    $lastPageCount = $stats.Total - (($page.PageCount - 1) * 500)
    Assert 'Last page holds only the remaining rows' (@($page.CurrentPageRows()).Count -eq $lastPageCount)
    $page.GoToPage(0)

    # Details pane: every contract field for the known workspace file.
    $known = $page.Inventory.Find($samples.KnownId)
    Assert 'Known fixture fat:0 exists in the loaded page' ($known -ne $null -and $known.ResourceId -eq 'fat:0' -and $known.SHA256 -eq $samples.KnownSha)
    Assert 'SelectRowById selects the known row' ($page.SelectRowById('fat:0') -and $page.CurrentRow.ResourceId -eq 'fat:0')
    $fieldNames = @('OriginalFilename', 'ResourceId', 'SourceContainer', 'OriginalPath', 'Offset', 'CompressedSize', 'DecompressedSize',
        'DetectedFormat', 'DetectionConfidence', 'ResourceCategory', 'ParentResourceId', 'ChildCount', 'ExtractionAvailability',
        'ParsingStatus', 'IdentificationStatus', 'WorkspacePath', 'Size', 'SHA256', 'Signature', 'ParseMessage', 'DuplicateOf',
        'Depth', 'Layer', 'Note')
    $details = $page.DetailsText
    $missingFields = @($fieldNames | Where-Object { $details.IndexOf($_ + ': ', [StringComparison]::Ordinal) -lt 0 })
    Assert 'The details pane shows all 24 contract fields' ($missingFields.Count -eq 0)
    Assert 'The details pane carries the JSON SHA-256 and path' ($details.Contains($samples.KnownSha) -and $details.Contains($known.OriginalPath))

    # Hex bytes equal the source workspace file at an explicit non-zero offset.
    $sourcePath = Join-Path $Workspace ($known.WorkspacePath -replace '/', '\')
    Assert 'The known workspace source file exists' (Test-Path -LiteralPath $sourcePath -PathType Leaf)
    $sourceBytes = [IO.File]::ReadAllBytes($sourcePath)
    $sourceHashBefore = [DqixAllFiles]::Sha256($sourceBytes)
    $hexOffset = 256
    $hexLength = 64
    $slice = New-Object byte[] $hexLength
    [Array]::Copy($sourceBytes, $hexOffset, $slice, 0, $hexLength)
    $page.ShowBytes($known, $hexOffset, $hexLength)
    $expectedHex = [DqixAllFiles]::RenderHexSlice($slice, $hexOffset)
    Assert 'Hex view starts at the explicit resource byte offset' ($page.HexText.StartsWith('00000100  ') -and $page.HexText -ceq $expectedHex)
    Assert 'Hex label shows the explicit offset and byte count' ($page.HexLabelText -match '0x00000100' -and $page.HexLabelText -match '64 bytes')
    Assert 'Hex bytes equal the source bytes at offset 0x100' ($page.HexText -ceq $expectedHex)
    $page.ShowBytes($known, 0, 100000)
    $capLines = @($page.HexText -split "`r`n")
    Assert 'Hex reads are bounded to 4096 bytes' ($capLines.Count -eq 256 -and $page.HexLabelText -match '4096 bytes')

    # Nested member resolution: GPC2 -> PAC -> BNCL exact bytes and hash.
    Assert 'The known nested member exists' ($samples.MemberId -ne '' -and $page.Inventory.Find($samples.MemberId) -ne $null)
    $member = $page.Inventory.Find($samples.MemberId)
    if ($member -ne $null) {
        $memberBytes = [Dqix.Working.DqixUniversalResourceAccess]::ReadRowBytes($member, $page.Inventory, $Workspace, $Rom)
        Assert 'Nested member resolver returns the exact inventory bytes' ($memberBytes.Length -eq $member.Size -and ([DqixAllFiles]::Sha256($memberBytes) -ieq $member.SHA256) -and ([DqixAllFiles]::Sha256($memberBytes) -ieq $samples.MemberSha))
        $memberSlice = New-Object byte[] 48
        [Array]::Copy($memberBytes, 16, $memberSlice, 0, 48)
        $page.ShowBytes($member, 16, 48)
        Assert 'Nested member hex starts at its resource-relative offset' ($page.HexText.StartsWith('00000010  ') -and $page.HexText -ceq [DqixAllFiles]::RenderHexSlice($memberSlice, 16))
    }

    # Optional ROM-backed row hex compared with the ROM bytes.
    if (-not [string]::IsNullOrWhiteSpace($Rom) -and $samples.GapId -ne '') {
        $gap = $page.Inventory.Find($samples.GapId)
        Assert 'The ROM-backed gap row exists' ($gap -ne $null -and $gap.Offset -eq $samples.GapOffset)
        $romSlice = [DqixAllFiles]::ReadRange($Rom, $samples.GapOffset + 128, 32)
        $page.ShowBytes($gap, 128, 32)
        Assert 'ROM-backed gap hex equals the ROM bytes at the resource offset' ($page.HexText.StartsWith('00000080  ') -and $page.HexText -ceq [DqixAllFiles]::RenderHexSlice($romSlice, 128))
    } else {
        Write-Host 'SKIP: ROM not supplied; ROM-backed gap hex comparison not run.'
    }

    # Unknown, wrapper-only and refused rows stay visible and clearly marked.
    $page.SetUnknownsOnly($true)
    Assert 'Unknowns-only filter count matches the JSON' ($page.VisibleCount -eq $stats.Unknown)
    $unknownPage = @($page.CurrentPageRows())
    Assert 'Unknown rows fill the first filtered page' ($unknownPage.Count -eq 500 -and $unknownPage[0].IsUnknown)
    Assert 'Unknown rows carry a clear [UNKNOWN] marker' ($unknownPage[0].ToString().Contains('[UNKNOWN]'))
    Assert 'RevealRow selects an unknown row' ($page.RevealRow($samples.UnknownId) -and $page.CurrentRow.ResourceId -eq $samples.UnknownId)
    Assert 'Unknown details show the [UNKNOWN] marker and status' ($page.DetailsText.Contains('[UNKNOWN]') -and $page.DetailsText.Contains('IdentificationStatus: unknown'))
    [void]$page.RevealRow($samples.WrapperId)
    Assert 'Wrapper-only row is marked in details' ($page.DetailsText.Contains('[WRAPPER-ONLY]') -and $page.DetailsText.Contains('DetectionConfidence: wrapper-only') -and $page.DetailsText.Contains('WRAPPER-ONLY:'))
    [void]$page.RevealRow($samples.RefusedId)
    Assert 'Refused row is marked in details with its parse message' ($page.DetailsText.Contains('[REFUSED]') -and $page.DetailsText.Contains('ParsingStatus: refused') -and $page.DetailsText.Contains('REFUSED: ' + $samples.RefusedMessage))
    Assert 'Refused row appears in the list without vanishing' ($page.CurrentRow.IsRefused -and $page.CurrentRow.ToString().Contains('[REFUSED]'))

    # Search and filters against independent JSON counts.
    $page.ShowAllEntries()
    $page.ResetFilters()
    Assert 'Clearing filters restores every entry' ($page.VisibleCount -eq $stats.Total)
    $page.SearchText = 'nsbmd'
    Assert 'Search nsbmd count matches the JSON' ($page.VisibleCount -eq $stats.SearchNsbmd)
    $page.SearchText = 'NSBMD'
    Assert 'Search is case-insensitive' ($page.VisibleCount -eq $stats.SearchNsbmd)
    $page.SearchText = ''
    Assert 'Clearing search restores every entry' ($page.VisibleCount -eq $stats.Total)

    $page.SetCategory('model')
    Assert 'Category filter model count matches the JSON' ($page.VisibleCount -eq $stats.CategoryModel -and $page.CategoryFilterValue -eq 'model')
    $page.ResetFilters()
    $page.SetFormat('NARC')
    Assert 'Detected format filter NARC count matches the JSON' ($page.VisibleCount -eq $stats.FormatNARC -and $page.FormatFilterValue -ieq 'NARC')
    $page.ResetFilters()
    $page.SetExtension('.nsbmd')
    Assert 'Extension filter .nsbmd count matches the JSON' ($page.VisibleCount -eq $stats.ExtensionNsbmd -and $page.ExtensionFilterValue -ieq '.nsbmd')
    $page.ResetFilters()
    $page.SetContainer('ROM')
    Assert 'Source container filter ROM count matches the JSON' ($page.VisibleCount -eq $stats.ContainerROM -and $page.ContainerFilterValue -ieq 'ROM')
    $page.ResetFilters()
    $page.SetStatus('unknown')
    Assert 'Identification status filter unknown count matches the JSON' ($page.VisibleCount -eq $stats.StatusUnknown -and $page.StatusFilterValue -ieq 'unknown')
    $page.ResetFilters()
    $page.SetExtraction('workspace')
    Assert 'Extraction availability filter workspace count matches the JSON' ($page.VisibleCount -eq $stats.ExtractionWorkspace -and $page.ExtractionFilterValue -ieq 'workspace')
    $page.ResetFilters()
    $page.SetUnknownsOnly($true)
    Assert 'Unknowns-only checkbox count matches the JSON' ($page.VisibleCount -eq $stats.Unknown)
    $page.ResetFilters()
    $page.SetCategory('model')
    $page.SetExtension('.nsbmd')
    Assert 'Combined category and extension filter count matches the JSON' ($page.VisibleCount -eq $stats.ModelNsbmd)
    $page.ResetFilters()

    # Parent/child tree and nested breadcrumbs.
    $nested = $page.Inventory.Find($samples.NestedId)
    Assert 'The nested container sample exists' ($nested -ne $null -and $nested.ParentResourceId -eq $samples.NestedParentId)
    $parent = $page.Inventory.Find($nested.ParentResourceId)
    Assert 'The nested container parent exists' ($parent -ne $null -and $parent.ChildCount -gt 0 -and $parent.ResourceId -eq $samples.NestedParentId)
    Assert 'DrillInto opens the parent container' ($page.DrillInto($parent) -and $page.Scope.ResourceId -eq $parent.ResourceId)
    Assert 'Parent children count equals ChildCount' ($page.VisibleCount -eq $parent.ChildCount -and @($page.CurrentPageRows()).Count -eq [Math]::Min(500, $parent.ChildCount))
    Assert 'Breadcrumb names the parent container' ($page.BreadcrumbText.Contains($parent.OriginalFilename) -and $page.BreadcrumbText.Contains($parent.ResourceId))
    Assert 'DrillInto opens the nested container' ($page.DrillInto($nested) -and $page.Scope.ResourceId -eq $nested.ResourceId)
    Assert 'Nested children count equals ChildCount' ($page.VisibleCount -eq $nested.ChildCount)
    Assert 'Nested breadcrumb includes all ancestors and the current node' ($page.BreadcrumbText.StartsWith('All entries > ') -and $page.BreadcrumbText.Contains($parent.OriginalFilename) -and $page.BreadcrumbText.Contains($nested.OriginalFilename) -and $page.BreadcrumbText.Contains($nested.ResourceId))
    $nestedChildren = @($page.CurrentPageRows())
    Assert 'Rows under the nested scope have that parent id' (@($nestedChildren | Where-Object { $_.ParentResourceId -ne $nested.ResourceId }).Count -eq 0)
    $page.ShowAllEntries()
    Assert 'ShowAllEntries clears scope and restores every entry' ($page.Scope -eq $null -and $page.VisibleCount -eq $stats.Total -and $page.BreadcrumbText -eq 'All entries')

    # Extraction: single, overwrite refusal, inside-workspace refusal, unknown raw extraction, batch and failure report.
    $workspaceCountBefore = Count-WorkspaceFiles $Workspace
    $singleDir = Join-Path $runRoot 'single'
    $single = $page.ExtractSingle($known, $singleDir)
    $singleFile = Join-Path $singleDir $known.OriginalFilename
    Assert 'Single extraction writes one file without failure' ($single.Written -eq 1 -and @($single.Failures).Count -eq 0 -and (Test-Path -LiteralPath $singleFile -PathType Leaf))
    Assert 'Single extraction bytes and hash equal the source and inventory' (([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($singleFile)) -ieq $known.SHA256) -and ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($singleFile)) -ieq $sourceHashBefore))
    Assert 'Single extraction reports one manifest row' (@($single.Manifest).Count -eq 1 -and ([string]$single.Manifest[0]).Contains($known.ResourceId))
    $overwrite = $page.ExtractSingle($known, $singleDir)
    Assert 'Single extraction refuses to overwrite an existing file' ($overwrite.Written -eq 0 -and @($overwrite.Failures).Count -eq 1 -and [string]$overwrite.Failures[0] -match 'already exists|already holds')
    Assert 'The refused overwrite left the existing file unchanged' ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($singleFile)) -ieq $sourceHashBefore)
    $inside = $page.ExtractSingle($known, $Workspace)
    Assert 'Single extraction refuses a destination inside the prepared workspace' ($inside.Written -eq 0 -and @($inside.Failures).Count -eq 1 -and [string]$inside.Failures[0] -match 'inside the prepared workspace')
    Assert 'Workspace file count is unchanged after refusals' ((Count-WorkspaceFiles $Workspace) -eq $workspaceCountBefore)

    if ($samples.UnknownId -ne '') {
        $unknownRow = $page.Inventory.Find($samples.UnknownId)
        $unknownDir = Join-Path $runRoot 'unknown'
        $unknownResult = $page.ExtractSingle($unknownRow, $unknownDir)
        $unknownFile = Join-Path $unknownDir $unknownRow.OriginalFilename
        Assert 'Unknown row raw extraction still works' ($unknownResult.Written -eq 1 -and @($unknownResult.Failures).Count -eq 0 -and (Test-Path -LiteralPath $unknownFile -PathType Leaf))
        Assert 'Unknown row extracted bytes hash equals the inventory SHA' ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($unknownFile)) -ieq $samples.UnknownSha)
    }

    $batchRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    foreach ($batchId in @($samples.BatchA, $samples.BatchB, $samples.BatchC)) {
        if ($batchId -ne '') { $batchRows.Add($page.Inventory.Find($batchId)) }
    }
    Assert 'The batch fixture has at least 3 workspace rows' ($batchRows.Count -eq 3)
    if ($batchRows.Count -eq 3) {
        $batchDir = Join-Path $runRoot 'batch'
        $batch = $page.ExtractBatch($batchRows, $batchDir)
        Assert 'Batch extraction writes all 3 files' ($batch.Written -eq 3 -and @($batch.Failures).Count -eq 0)
        $batchManifest = Join-Path $batchDir 'extraction-manifest.txt'
        Assert 'Batch writes a manifest with one row per file' ((Test-Path -LiteralPath $batchManifest -PathType Leaf) -and (@([IO.File]::ReadAllLines($batchManifest))).Count -eq 3)
        $batchOk = $true
        foreach ($row in $batchRows) {
            $target = Join-Path $batchDir ([Dqix.Working.DqixUniversalResourceAccess]::SafeRelativePath($row))
            if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { $batchOk = $false; break }
            if (-not ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($target)) -ieq $row.SHA256)) { $batchOk = $false; break }
        }
        Assert 'Every batch file exists under its safe relative path with exact bytes' $batchOk
        Assert 'Batch manifest names every resource' ($batchOk -and ([IO.File]::ReadAllText($batchManifest)).Contains($batchRows[0].ResourceId) -and ([IO.File]::ReadAllText($batchManifest)).Contains($batchRows[2].ResourceId))

        $partialDir = Join-Path $runRoot 'batch-partial'
        $firstTarget = Join-Path $partialDir ([Dqix.Working.DqixUniversalResourceAccess]::SafeRelativePath($batchRows[0]))
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $firstTarget))
        [IO.File]::WriteAllBytes($firstTarget, [byte[]]@(0xAA, 0xBB, 0xCC))
        $partial = $page.ExtractBatch($batchRows, $partialDir)
        Assert 'Batch reports a pre-existing file as a failure and writes the others' ($partial.Written -eq 2 -and @($partial.Failures).Count -eq 1 -and [string]$partial.Failures[0] -match 'already exists' -and [string]$partial.Failures[0].Contains($batchRows[0].ResourceId))
        Assert 'Batch failure did not overwrite the existing file' ([IO.File]::ReadAllBytes($firstTarget).Length -eq 3 -and [IO.File]::ReadAllBytes($firstTarget)[0] -eq 0xAA)
        $partialManifest = Join-Path $partialDir 'extraction-manifest.txt'
        Assert 'Batch partial manifest records only the 2 written files' ((Test-Path -LiteralPath $partialManifest -PathType Leaf) -and (@([IO.File]::ReadAllLines($partialManifest))).Count -eq 2)
        $limitDir = Join-Path $runRoot 'batch-limit'
        $limited = $page.ExtractBatch($batchRows, $limitDir, 2)
        Assert 'Batch over its limit reports a failure' ($limited.Written -eq 0 -and @($limited.Failures).Count -ge 1 -and [string]$limited.Failures[0] -match 'exceeds the limit')
    }
    Assert 'Workspace file count is unchanged after all extractions' ((Count-WorkspaceFiles $Workspace) -eq $workspaceCountBefore)
    Assert 'Workspace source file hash is unchanged after all extractions' ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($sourcePath)) -ieq $sourceHashBefore)

    # Open dispatch: page calls the shell handler; no handler gives the explicit no-panel message.
    $script:openedResourceId = ''
    $handler = [Func[Dqix.Working.DqixInventoryRow, string]]{
        param($row)
        $script:openedResourceId = $row.ResourceId
        return 'Models: page-test-dispatch'
    }
    $page.OpenHandler = $handler
    [void]$page.SelectRowById('fat:0')
    $openMessage = $page.OpenSelected()
    Assert 'OpenSelected calls the shell OpenHandler for a known row' ($script:openedResourceId -eq 'fat:0' -and $openMessage -eq 'Models: page-test-dispatch' -and $page.LastOpenMessage -eq 'Models: page-test-dispatch')
    $stageDir = Join-Path $runRoot 'stage'
    $staged = $page.MaterializeRow($known, $stageDir)
    Assert 'MaterializeRow writes the exact row bytes outside the workspace' ((Test-Path -LiteralPath $staged -PathType Leaf) -and ([DqixAllFiles]::Sha256([IO.File]::ReadAllBytes($staged)) -ieq $known.SHA256) -and $staged.StartsWith($runRoot, [StringComparison]::OrdinalIgnoreCase))
    $page.OpenHandler = $null
    $unknownRow = $page.Inventory.Find($samples.UnknownId)
    [void]$page.RevealRow($samples.UnknownId)
    $noPanel = $page.OpenRow($unknownRow)
    Assert 'No OpenHandler gives an explicit no-panel message and details still work' ($noPanel -match 'No panel for this format yet' -and $page.LastOpenMessage -eq $noPanel -and $page.DetailsText.Contains('Open panel: ' + $noPanel) -and $page.CurrentRow.ResourceId -eq $samples.UnknownId)
    $loadMilliseconds = $page.LoadMilliseconds
    $pageCount = $page.PageCount
    $pageSize = $page.PageSizeValue
} finally {
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    try { if (Test-Path -LiteralPath $runRoot) { Remove-Item -LiteralPath $runRoot -Recurse -Force } } catch { }
}
Write-Host ("PASS: {0} checks." -f $checks.Count)
Write-Host ("Counts: total={0} unknown={1} wrapper-only={2} refused={3}; category(model)={4} format(NARC)={5} ext(.nsbmd)={6} container(ROM)={7} status(unknown)={8} extraction(workspace)={9} search(nsbmd)={10} combined(model+.nsbmd)={11}." -f $stats.Total, $stats.Unknown, $stats.WrapperOnly, $stats.Refused, $stats.CategoryModel, $stats.FormatNARC, $stats.ExtensionNsbmd, $stats.ContainerROM, $stats.StatusUnknown, $stats.ExtractionWorkspace, $stats.SearchNsbmd, $stats.ModelNsbmd)
Write-Host ("Measurements: load={0}ms pageCount={1} pageRows={2} totalElapsed={3}ms." -f $loadMilliseconds, $pageCount, $pageSize, $watch.ElapsedMilliseconds)
