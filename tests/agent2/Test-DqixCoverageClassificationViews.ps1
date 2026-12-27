<#
.SYNOPSIS
Headless rom-free test for tool support presentation and verified empty-placeholder previews.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. Builds a tiny synthetic NDS ROM, a synthetic prepared
workspace, inventory and semantic index under %TEMP%. Checks:
- tool entities (category tool, no-dedicated-model) show the exact label "No dedicated model found"
  in the model preview area and details, keep names, icon or missing-icon state, gameplay
  properties, related resources and export actions, and hide the model-gap unresolved line;
- the 250-class verified 16-byte event-localization placeholder gets the informational preview in
  the existing generic inspector, "not applicable" visual preview and converted export labels,
  working raw extraction with original bytes untouched, and no placeholder treatment for an
  unresolved row with missing evidence;
- coverage categories are read from a schema-3 ledger when present (including a quoted field with a
  comma) and fall back to the local evidence check against a schema-2 ledger.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('Dqix.Working.AllFilesPage' -as [type])) { . (Join-Path $PSScriptRoot '..\..\scripts\CompileAll2.ps1') }
$checks = 0
function Assert([string]$Name, [bool]$Value) { if (-not $Value) { throw "FAIL: $Name" }; $script:checks++; Write-Host ('PASS: ' + $Name) }
function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Sha256-Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Sha256-File([string]$Path) { return Sha256-Bytes ([IO.File]::ReadAllBytes($Path)) }
function Wait-Until([scriptblock]$Ready, [string]$What, [int]$Seconds = 60) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $Ready) { return }
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw ('Timed out waiting for ' + $What) }
        Start-Sleep -Milliseconds 15
    } while ($true)
}
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }
function Set-U32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
function New-MiniRom([string]$Path, [byte[]]$Data) {
    $rootSub = New-List
    $nb = [Text.Encoding]::ASCII.GetBytes('p.bin')
    $rootSub.Add([byte]$nb.Length); Add-Bytes $rootSub $nb; $rootSub.Add([byte]0)
    $fnt = New-List
    Add-U32 $fnt 16; Add-U16 $fnt 0; Add-U16 $fnt 1; Add-Bytes $fnt $rootSub.ToArray()
    $fntBytes = [byte[]]$fnt.ToArray()
    $fntOff = 0x2A0
    $fatOff = Align4 ($fntOff + $fntBytes.Length)
    $dataStart = Align4 ($fatOff + 8)
    $fat = New-List
    Add-U32 $fat $dataStart; Add-U32 $fat ($dataStart + $Data.Length)
    $fatBytes = [byte[]]$fat.ToArray()
    $rom = New-Object byte[] ($dataStart + $Data.Length)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('DQIXINVTEST'), 0, $rom, 0, 11)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $rom, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $rom, 16, 2)
    Set-U32 $rom 0x20 0x200; Set-U32 $rom 0x2C 0x40
    Set-U32 $rom 0x30 0x240; Set-U32 $rom 0x3C 0x40
    Set-U32 $rom 0x40 $fntOff; Set-U32 $rom 0x44 $fntBytes.Length
    Set-U32 $rom 0x48 $fatOff; Set-U32 $rom 0x4C $fatBytes.Length
    Set-U32 $rom 0x50 0x280; Set-U32 $rom 0x54 32
    Set-U32 $rom 0x58 0; Set-U32 $rom 0x5C 0; Set-U32 $rom 0x68 0
    [Array]::Copy((New-Object byte[] 0x40), 0, $rom, 0x200, 0x40)
    [Array]::Copy((New-Object byte[] 0x40), 0, $rom, 0x240, 0x40)
    $y9 = New-Object byte[] 32
    [Array]::Copy([BitConverter]::GetBytes([int]9), 0, $y9, 24, 4)
    [Array]::Copy($y9, 0, $rom, 0x280, $y9.Length)
    [Array]::Copy($fntBytes, 0, $rom, $fntOff, $fntBytes.Length)
    [Array]::Copy($fatBytes, 0, $rom, $fatOff, $fatBytes.Length)
    [Array]::Copy($Data, 0, $rom, $dataStart, $Data.Length)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($Path, $rom)
}
function Evidence([string]$Source, [string]$Record) { return @{ Source = $Source; Record = $Record } }
function Resource([string]$Id, [string]$Path, [string]$Family, [string]$Role, [string]$Confidence, [string]$Source, [string]$Record) {
    return @{ ResourceId = $Id; RelativePath = $Path; Family = $Family; Role = $Role; Confidence = $Confidence; Evidence = (Evidence $Source $Record) }
}
function ItemEntity([string]$Id, [int]$Number, [string]$Category, [string]$ModelAvailability, [string]$EnName, [object[]]$Resources, [object[]]$Relationships, [int]$Price, [string]$IconId, [string]$IconPath, [object[]]$Unresolved) {
    $names = @()
    if ($EnName) {
        foreach ($lang in @('en', 'de', 'es', 'fr', 'it')) {
            $names += @{ Language = $lang; Name = $EnName; Kind = 'in-game'; Confidence = 'verified'; Evidence = @{ Source = 'itemname'; Record = $EnName } }
        }
    }
    $meta = [ordered]@{
        Category = $Category; CategoryLetter = $(if ($Category -eq 'tool') { 't' } else { 'w' }); ItemId = $Number;
        WeaponType = $(if ($Category -eq 'weapon') { 'sword' } else { '' }); WeaponTypeConfidence = $(if ($Category -eq 'weapon') { 'verified' } else { $null });
        ModelAvailability = $ModelAvailability; SharedModelGroup = $null; SharedModelGroupConfidence = $null; SharedModelItemIds = @();
        Price = $Price; PriceConfidence = $(if ($Price -gt 0) { 'verified' } else { $null }); PriceStatus = $(if ($Price -gt 0) { 'verified' } else { 'unresolved' });
        TechnicalFilename = $null; TechnicalFilenameConfidence = $null; TechnicalFilenameStatus = 'unresolved'; TechnicalFilenameReason = 'none';
        RenderingSupport = $null; ExportSupport = $null; UnresolvedRelationships = @($Unresolved);
        ItemIcon = $(if ($IconId) { @{ ResourceId = $IconId; RelativePath = $IconPath; Member = [IO.Path]::GetFileName(($IconPath -replace '!', '/')); Confidence = 'inferred' } } else { $null })
    }
    $internal = [ordered]@{ ItemId = $Number; EquipmentId = $Number }
    if ($Category -eq 'weapon') { $internal['EquipmentEntryIndex'] = 5 }
    return [ordered]@{ EntityId = $Id; EntityType = $(if ($Id.StartsWith('equipment:')) { 'equipment' } else { 'item' }); Names = $names; Resources = $Resources; Relationships = $Relationships; Internal = $internal; Metadata = $meta }
}
function Save-IndexDir([string]$Dir, [string]$Rom, [object[]]$Entities) {
    [void][IO.Directory]::CreateDirectory($Dir)
    $index = [ordered]@{ Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $Rom; SourceFingerprint = ('f' * 64); Generator = 'test-fixture'; Source = @{ Inputs = @(@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) }; Counts = @{ Entities = $Entities.Count }; Entities = $Entities }
    $indexPath = Join-Path $Dir 'semantic-index.json'
    Write-Utf8 $indexPath ($index | ConvertTo-Json -Depth 16)
    $manifest = [ordered]@{ Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $Rom; SourceFingerprint = ('f' * 64); Generator = 'test-fixture'; Output = @{ Path = 'semantic-index.json'; SHA256 = (Sha256-File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length } }
    Write-Utf8 (Join-Path $Dir 'semantic-index.manifest.json') ($manifest | ConvertTo-Json -Depth 8)
}
function New-InventoryRow([string]$Id, [string]$Path, [long]$Size, [string]$Sha, [string]$Parsing, [string]$Message) {
    return [ordered]@{
        OriginalFilename = [IO.Path]::GetFileName(($Path -replace '!', '/')); ResourceId = $Id; SourceContainer = 'ROM'; OriginalPath = $Path;
        Offset = 0; CompressedSize = $Size; DecompressedSize = $Size; DetectedFormat = 'unknown'; DetectionConfidence = 'none';
        ResourceCategory = 'unknown'; ParentResourceId = ''; ChildCount = 0; ExtractionAvailability = 'on-demand';
        ParsingStatus = $Parsing; IdentificationStatus = 'unknown'; WorkspacePath = ''; Size = $Size; SHA256 = $Sha;
        Signature = ''; ParseMessage = $Message; DuplicateOf = ''; Depth = 0; Layer = ''; Note = ''
    }
}

$runRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-coverage-views-' + [Guid]::NewGuid().ToString('N'))
$oldLedgerEnv = [Environment]::GetEnvironmentVariable('DQIX_COVERAGE_LEDGER')
$form = $null
try {
    $romHash = ('c' * 64)
    $placeholderBytes = [byte[]]@(0, 0, 0, 0, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
    $placeholderSha = Sha256-Bytes $placeholderBytes
    Assert 'Synthetic 16-byte placeholder bytes match the proved SHA-256' ($placeholderSha -ceq 'a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966')
    $romPath = Join-Path $runRoot 'fixture\rom\fixture.nds'
    New-MiniRom $romPath $placeholderBytes
    $romBefore = Sha256-File $romPath

    # ---- synthetic semantic index: tools and a normal model-backed sword ----
    $wsTool = Join-Path $runRoot 'toolws'
    [void][IO.Directory]::CreateDirectory((Join-Path $wsTool 'checkpoint'))
    Write-Utf8 (Join-Path $wsTool 'checkpoint\viewer-checkpoint.json') ('{"SchemaVersion":1,"Kind":"dqix-prepared-workspace","RomSHA256":"' + $romHash + '"}')
    $iconRes = @((Resource 'fat:384' 'data/data/ani/d_i000.spr' 'resource' 'icon' 'inferred' 'ani' 'member=d_i000.spr'))
    $toolRel = @(@{ Type = 'gameplay-record'; TargetResourceId = 'fat:6482!3'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'itemdt_t_en' 'record=0') }, @{ Type = 'icon'; TargetResourceId = 'fat:384'; TargetEntityId = ''; Confidence = 'inferred'; Evidence = (Evidence 'ani' 'member=d_i000.spr') })
    $toolUnresolved = @('model: tool category has no 3D model family in chara_pc.gp2/chara_pd.gp2; icon and gameplay data only')
    $missingIconUnresolved = @('model: tool category has no 3D model family in chara_pc.gp2/chara_pd.gp2; icon and gameplay data only', 'icon: no d_i125.spr member for item id 22125; icon not established by the rule; no icon link invented')
    $swordRes = @((Resource 'fat:200!1' 'chara_pc.gp2!p_w024.nsbmd' 'resource' 'model' 'verified' 'chara_pc' 'variant=field'), (Resource 'fat:203' 'data/data/ani/d_w024.spr' 'resource' 'icon' 'inferred' 'ani' 'member=d_w024.spr'))
    $swordRel = @(@{ Type = 'model'; TargetResourceId = 'fat:200!1'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'chara_pc' 'variant=field') }, @{ Type = 'gameplay-record'; TargetResourceId = 'fat:204'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'itemdt_w_en' 'record=1') })
    $toolEntities = New-Object 'System.Collections.Generic.List[object]'
    $toolEntities.Add((ItemEntity 'equipment:20024' 20024 'weapon' 'verified' 'Rusty Sword' $swordRes $swordRel 100 'fat:203' 'data/data/ani/d_w024.spr' @()))
    $toolEntities.Add((ItemEntity 'item:22000' 22000 'tool' 'no-dedicated-model' 'medicinal herb' $iconRes $toolRel 12 'fat:384' 'data/data/ani/d_i000.spr' $toolUnresolved))
    $toolEntities.Add((ItemEntity 'item:22125' 22125 'tool' 'no-dedicated-model' 'missing icon tool' @() @() 25 '' '' $missingIconUnresolved))
    Save-IndexDir (Join-Path $wsTool 'SEMANTIC_INDEX') $romHash $toolEntities.ToArray()
    $toolIndex = [Dqix.Working.DqixSemanticIndex]::Load($wsTool, $romHash)
    Assert 'Synthetic tool semantic index loads' ($toolIndex.IsLoaded -and $toolIndex.EntityCount -eq 3)

    $form = New-Object Windows.Forms.Form
    $form.Name = 'CoverageViewsHeadlessHost'; $form.ShowInTaskbar = $false
    $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object Drawing.Point(-20000, -20000); $form.Size = New-Object Drawing.Size(1360, 900)
    $eqPage = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($eqPage)
    [void]$form.Handle; [void]$eqPage.Handle
    [Windows.Forms.Application]::DoEvents()
    Assert 'Equipment page includes the model preview label control' ($eqPage.ControlReport().Contains('EquipModelPreview') -and @($eqPage.Controls.Find('EquipModelPreview', $true)).Count -eq 1)
    Assert 'Equipment page accepts the synthetic tool index and lists all three entries' ($eqPage.SetSemanticIndex($toolIndex) -and $eqPage.VisibleCount -eq 3)
    Assert 'Tool item with an icon selects and shows the exact label in the model preview area' ($eqPage.SelectEntity('item:22000') -and $eqPage.ModelPreviewVisible -and $eqPage.ModelPreviewText -ceq 'No dedicated model found')
    $toolDetails = $eqPage.DetailsText
    Assert 'Tool details show supported asset, native name, icon, price and label' ($toolDetails -match 'In-game name \(en, verified\): medicinal herb' -and $toolDetails -match 'Supported asset: yes' -and $toolDetails -match 'Model preview: No dedicated model found' -and $toolDetails -match 'Buy price \[verified\]: 12' -and $toolDetails -match 'd_i000\.spr \[inferred\] \(fat:384\)' -and $toolDetails -match 'Related resources:')
    Assert 'Tool details show description status and applicable export actions' ($toolDetails -match 'Description: no separate description field' -and $toolDetails -match 'Export actions:' -and $toolDetails -match 'Export support: existing Equipment & Items export action')
    Assert 'Tool model no-dedicated-model line is not shown as an unresolved gap' ($toolDetails -notmatch 'model: tool category has no 3D model family' -and $toolDetails -notmatch 'Model availability: no-dedicated-model' -and $toolDetails -notmatch 'Unresolved \(not guessed\)')
    Assert 'Tool without an icon shows a clear missing-icon state and the exact label' ($eqPage.SelectEntity('item:22125') -and $eqPage.ModelPreviewVisible -and $eqPage.ModelPreviewText -ceq 'No dedicated model found' -and $eqPage.DetailsText -match 'Icon: missing - no icon resource is attached to this tool' -and $eqPage.DetailsText -match 'd_i125\.spr' -and $eqPage.DetailsText -match 'Icon preview: missing-icon state' -and $eqPage.DetailsText -notmatch 'Icon: not established')
    Assert 'Equipment model-backed row keeps its verified model availability and hides the tool label' ($eqPage.SelectEntity('equipment:20024') -and (-not $eqPage.ModelPreviewVisible) -and $eqPage.ModelPreviewText -eq '' -and $eqPage.DetailsText -match 'Model availability: verified')
    $eqPage.Dispose()

    # ---- placeholder rows and schema-2 local fallback ----
    $ws2 = Join-Path $runRoot 'ws-schema2'
    [void][IO.Directory]::CreateDirectory($ws2)
    $invPath = Join-Path $ws2 'inventory.json'
    $eventPath = 'data/data/event/ev01350.gp2!ev01350_de.bin'
    $inv = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; Method = 'synthetic'; RomSHA256 = $romHash;
        Entries = @(
            (New-InventoryRow 'fat:0' $eventPath 16 $placeholderSha 'refused' 'refused: 16-byte event-localization placeholder member (no header, no payload; u32 values 0, 16, 0, 0); no count, terminator, or reference layout is proved'),
            (New-InventoryRow 'fat:1' $eventPath 16 ('b' * 64) 'refused' 'refused: unresolved event-localization member with no placeholder evidence')
        )
    }
    Write-Utf8 $invPath ($inv | ConvertTo-Json -Depth 8)
    $schema2Ledger = Join-Path $runRoot 'ledger-schema2.csv'
    Write-Utf8 $schema2Ledger ("schema_version,resource_id,resource_family`r`n2,fat:0,unknown`r`n2,fat:1,unknown`r`n")
    [Environment]::SetEnvironmentVariable('DQIX_COVERAGE_LEDGER', $schema2Ledger)

    $placeholderRow = [Dqix.Working.DqixInventoryRow]::new()
    $placeholderRow.ResourceId = 'fat:0'; $placeholderRow.OriginalFilename = 'ev01350_de.bin'; $placeholderRow.OriginalPath = $eventPath
    $placeholderRow.ResourceCategory = 'unknown'; $placeholderRow.DetectedFormat = 'unknown'; $placeholderRow.IdentificationStatus = 'unknown'
    $placeholderRow.ParsingStatus = 'refused'; $placeholderRow.Size = 16; $placeholderRow.SHA256 = $placeholderSha
    $placeholderRow.ParseMessage = 'refused: 16-byte event-localization placeholder member (no header, no payload)'
    $unresolvedRow = [Dqix.Working.DqixInventoryRow]::new()
    $unresolvedRow.ResourceId = 'fat:1'; $unresolvedRow.OriginalFilename = 'ev01350_de.bin'; $unresolvedRow.OriginalPath = $eventPath
    $unresolvedRow.ResourceCategory = 'unknown'; $unresolvedRow.DetectedFormat = 'unknown'; $unresolvedRow.IdentificationStatus = 'unknown'
    $unresolvedRow.ParsingStatus = 'refused'; $unresolvedRow.Size = 16; $unresolvedRow.SHA256 = ('b' * 64)
    $unresolvedRow.ParseMessage = 'refused: unresolved event-localization member with no placeholder evidence'

    $coverage2 = [Dqix.Working.DqixCoverageClassificationRules]::Classify($placeholderRow, $ws2)
    Assert 'Schema-2 ledger falls back to the local placeholder evidence check' ($coverage2.IsVerifiedEmptyPlaceholder -and $coverage2.Source -ceq 'local' -and $coverage2.LedgerSchemaVersion -eq 2 -and (-not $coverage2.LedgerHadClassificationColumns) -and $coverage2.Identity -ceq 'empty_placeholder' -and $coverage2.VisualPreview -ceq 'not_applicable' -and $coverage2.ApplicableConvertedExport -ceq 'not_applicable' -and $coverage2.CoverageExclusion -ceq 'independently_verified_payload_free')
    $coverage2Unres = [Dqix.Working.DqixCoverageClassificationRules]::Classify($unresolvedRow, $ws2)
    Assert 'An unresolved row without exact bytes/size evidence stays unresolved' ((-not $coverage2Unres.IsVerifiedEmptyPlaceholder) -and (-not $coverage2Unres.HasCategories) -and $coverage2Unres.Identity -eq '')
    $routePlaceholder2 = [Dqix.Working.DqixAllFilesRoute]::Route($placeholderRow)
    Assert 'Verified placeholder row routes to Generic inspector with the placeholder reason' ($routePlaceholder2.HasViewer -and $routePlaceholder2.IsGenericInspector -and $routePlaceholder2.Reason -ceq [Dqix.Working.DqixCoverageClassificationRules]::EmptyPlaceholderReason)
    $routeUnresolved2 = [Dqix.Working.DqixAllFilesRoute]::Route($unresolvedRow)
    Assert 'Unresolved refused row keeps the refused no-panel route and placeholder reason is not applied' ((-not $routeUnresolved2.HasViewer) -and $routeUnresolved2.Reason -match '^Refused entry' -and $routeUnresolved2.Reason -notmatch 'Empty placeholder')
    $pathOnlyRow = [Dqix.Working.DqixInventoryRow]::new()
    $pathOnlyRow.OriginalPath = $eventPath; $pathOnlyRow.OriginalFilename = 'ev01350_de.bin'; $pathOnlyRow.ResourceCategory = 'unknown'; $pathOnlyRow.DetectedFormat = 'unknown'; $pathOnlyRow.IdentificationStatus = 'unknown'; $pathOnlyRow.ParsingStatus = 'not-attempted'
    Assert 'Legacy path-only unresolved event row still gets the Unknown entry generic reason, not placeholder treatment' ([Dqix.Working.DqixAllFilesRoute]::Route($pathOnlyRow).Reason -match 'Unknown entry' -and -not [Dqix.Working.DqixCoverageClassificationRules]::Classify($pathOnlyRow, $ws2).IsVerifiedEmptyPlaceholder)

    $allPage = New-Object Dqix.Working.AllFilesPage
    $form.Controls.Add($allPage)
    [void]$allPage.Handle
    $allPage.SetWorkspace($ws2); $allPage.SetInventoryPath($invPath); $allPage.SetRomPath($romPath)
    $allPage.EnsureLoaded()
    Wait-Until { $allPage.IsLoaded } 'synthetic inventory load' 30
    Assert 'All Files page loads both synthetic inventory rows' ($allPage.TotalCount -eq 2)
    Assert 'All Files reveals the placeholder row and shows the local fallback details' ($allPage.RevealRow('fat:0') -and $allPage.DetailsText -match 'Coverage classification: empty_placeholder \[local evidence check \(ledger schema 2 has no coverage classification columns\)\]' -and $allPage.DetailsText -match 'Visual preview: not applicable' -and $allPage.DetailsText -match 'Converted export: not applicable' -and $allPage.DetailsText -match 'Informational preview: 16-byte event-localization placeholder' -and $allPage.DetailsText -match 'Coverage exclusion: independently_verified_payload_free')
    $placeholderOpen = $allPage.OpenRow($placeholderRow)
    Assert 'All Files OpenRow reports Generic inspector for the verified placeholder' ($placeholderOpen -match '^Generic inspector: ' -and $allPage.LastOpenMessage -eq $placeholderOpen)
    Assert 'All Files details for an unresolved row do not show placeholder or not-applicable labels' ($allPage.RevealRow('fat:1') -and $allPage.DetailsText -notmatch 'Empty placeholder' -and $allPage.DetailsText -notmatch 'Visual preview: not applicable' -and $allPage.DetailsText -notmatch 'Converted export: not applicable' -and $allPage.DetailsText -match 'Converted export: none -')
    $elementList = @($allPage.Controls.Find('AllFilesDetails', $true))
    Assert 'All Files page keeps its details control' ($elementList.Count -eq 1)
    $allPage.Dispose()

    # ---- generic inspector informational preview and raw export ----
    $inspector = New-Object Dqix.Working.DqixGenericInspectorPanel
    $form.Controls.Add($inspector)
    [void]$inspector.Handle
    $shown = $inspector.ShowRow($placeholderRow, $romPath, $ws2, [Dqix.Working.DqixCoverageClassificationRules]::EmptyPlaceholderReason)
    Assert 'Generic inspector shows placeholder metadata, not-applicable labels and informational preview' ($shown -match '^Generic inspector:' -and $inspector.MetadataText -match 'Coverage classification: empty_placeholder \[local evidence check' -and $inspector.MetadataText -match 'Visual preview: not applicable' -and $inspector.MetadataText -match 'Converted export: not applicable' -and $inspector.MetadataText -match 'Informational preview: 16-byte event-localization placeholder' -and $inspector.InformationalPreviewVisible -and $inspector.InformationalPreviewText -match 'Structure: 16 bytes total' -and $inspector.InformationalPreviewText -match 'Payload: empty; no header, no payload' -and $inspector.InformationalPreviewText -match 'u32 values 0, 16, 0, 0' -and $inspector.InformationalPreviewText -match 'Raw export: available')
    $expectedPlaceholderHex = [DqixResourceAccess]::ReadHexRange($romPath, 'fat:0', 0, 16)
    Assert 'Generic inspector hex equals the shared read path and shows the original 16 bytes' ($inspector.HexText -ceq $expectedPlaceholderHex -and $inspector.HexText.Contains('00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00') -and $inspector.HexLabelText -match '16 bytes')
    $exportDir = Join-Path $runRoot 'placeholder-raw-export'
    $extracted = $inspector.ExtractTo($exportDir)
    $exportFile = Join-Path $exportDir ([Dqix.Working.DqixAllFilesStore]::SafeFileName($placeholderRow))
    Assert 'Generic inspector raw export stays enabled and writes the untouched original bytes' ($extracted.Written -eq 1 -and @($extracted.Failures).Count -eq 0 -and (Test-Path -LiteralPath $exportFile -PathType Leaf) -and (Sha256-File $exportFile) -ceq $placeholderSha -and ((Sha256-File $romPath) -ceq $romBefore) -and $inspector.CurrentRow.ResourceId -eq 'fat:0')
    $inspector.ShowRow($unresolvedRow, $romPath, $ws2, 'Refused entry: unresolved test row')
    Assert 'Generic inspector hides the informational preview for an unresolved row' ((-not $inspector.InformationalPreviewVisible) -and $inspector.InformationalPreviewText -eq '' -and $inspector.MetadataText -notmatch 'Visual preview: not applicable' -and $inspector.MetadataText -notmatch 'not_applicable')
    $inspector.Dispose()

    # ---- schema-3 ledger categories are read when present ----
    $ws3 = Join-Path $runRoot 'ws-schema3'
    $ledger3 = Join-Path $ws3 'docs\workbench\coverage-ledger.csv'
    Write-Utf8 $ledger3 ("schema_version,resource_id,resource_identity,resource_identification,resource_understanding,visual_preview,applicable_converted_export,coverage_exclusion,range_offset,evidence_refs,failure_reason`r`n3,fat:0,empty_placeholder,yes,yes,not_applicable,not_applicable,independently_verified_payload_free,,inv;route;raw-export,`"refused: no header, no payload`"`r`n3,fat:1,resource,yes,not_verified,no,no,,,inv;route,`"refused: unresolved with comma, kept in scope`"`r`n")
    [Environment]::SetEnvironmentVariable('DQIX_COVERAGE_LEDGER', $null)
    $ledgerRead = [Dqix.Working.DqixCoverageClassificationRules]::LoadLedger($ws3)
    Assert 'Schema-3 ledger header is detected and classification values are read' ($ledgerRead.Status -ceq 'loaded' -and $ledgerRead.SchemaVersion -eq 3 -and $ledgerRead.HasClassificationColumns -and $ledgerRead.Find('fat:0').ResourceIdentity -ceq 'empty_placeholder' -and $ledgerRead.Find('fat:0').VisualPreview -ceq 'not_applicable' -and $ledgerRead.Find('fat:1').ResourceIdentity -ceq 'resource')
    $coverage3 = [Dqix.Working.DqixCoverageClassificationRules]::Classify($placeholderRow, $ws3)
    Assert 'Placeholder classification is read from the schema-3 ledger when present' ($coverage3.IsVerifiedEmptyPlaceholder -and $coverage3.Source -ceq 'ledger' -and $coverage3.Identity -ceq 'empty_placeholder' -and $coverage3.VisualPreview -ceq 'not_applicable' -and $coverage3.ApplicableConvertedExport -ceq 'not_applicable' -and $coverage3.CoverageExclusion -ceq 'independently_verified_payload_free')
    $inv3 = Join-Path $ws3 'inventory.json'
    [IO.File]::Copy($invPath, $inv3)
    $allPage3 = New-Object Dqix.Working.AllFilesPage
    $form.Controls.Add($allPage3)
    [void]$allPage3.Handle
    $allPage3.SetWorkspace($ws3); $allPage3.SetInventoryPath($inv3); $allPage3.SetRomPath($romPath)
    $allPage3.EnsureLoaded()
    Wait-Until { $allPage3.IsLoaded } 'schema-3 workspace inventory load' 30
    Assert 'Schema-3 workspace ledger drives placeholder labels and categories in All Files details' ($allPage3.RevealRow('fat:0') -and $allPage3.DetailsText -match 'Coverage classification: empty_placeholder \[coverage ledger schema 3:' -and $allPage3.DetailsText -match 'Visual preview: not applicable' -and $allPage3.DetailsText -match 'Converted export: not applicable' -and $allPage3.DetailsText -match 'Visual preview category: not_applicable' -and $allPage3.DetailsText -match 'Applicable converted export category: not_applicable')
    Assert 'Schema-3 non-placeholder row shows ledger categories and keeps its normal converted export line' ($allPage3.RevealRow('fat:1') -and $allPage3.DetailsText -match 'Coverage classification: resource \[coverage ledger schema 3:' -and $allPage3.DetailsText -match 'Resource understanding: not_verified' -and $allPage3.DetailsText -match 'Visual preview category: no' -and $allPage3.DetailsText -match 'Applicable converted export category: no' -and $allPage3.DetailsText -notmatch 'Visual preview: not applicable' -and $allPage3.DetailsText -match 'Converted export: none -')
    $allPage3.Dispose()
    $coverageMissingRow = [Dqix.Working.DqixCoverageClassificationRules]::Classify($placeholderRow, $ws3)
    $ledgerMissingRow = [Dqix.Working.DqixCoverageLedger]::Load($schema2Ledger)
    Assert 'Schema-2 ledger load reports schema 2 and no classification columns' ($ledgerMissingRow.Status -ceq 'loaded' -and $ledgerMissingRow.SchemaVersion -eq 2 -and (-not $ledgerMissingRow.HasClassificationColumns))
    Assert 'Local evidence helper accepts the exact bytes and rejects other bytes' ([Dqix.Working.DqixCoverageClassificationRules]::MatchesLocalPlaceholderBytes($placeholderBytes) -and (-not [Dqix.Working.DqixCoverageClassificationRules]::MatchesLocalPlaceholderBytes([byte[]]@(0, 0, 0, 0, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1))))
    Assert 'ROM bytes were not modified by any check' ((Sha256-File $romPath) -ceq $romBefore)
    Write-Host ("PASS coverage classification views checks={0}" -f $checks)
}
finally {
    if ($null -ne $form) { try { $form.Close(); $form.Dispose() } catch { } }
    if ($null -eq $oldLedgerEnv) { [Environment]::SetEnvironmentVariable('DQIX_COVERAGE_LEDGER', $null) } else { [Environment]::SetEnvironmentVariable('DQIX_COVERAGE_LEDGER', $oldLedgerEnv) }
    try { Remove-Item -LiteralPath $runRoot -Recurse -Force -ErrorAction SilentlyContinue } catch { }
}
