<#
.SYNOPSIS
Headless check of verified monster names in the existing viewers, the Monsters page search,
sort/filter and related-resource navigation, and the All Files monster naming modes.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA. With no arguments it builds a synthetic prepared workspace
(checkpoint, v1 semantic index with manifest, universal inventory) under %TEMP% and never reads a
ROM or the real workspace. With -Workspace <prepared build> it also checks the real workspace
SEMANTIC_INDEX when one exists; that extra check is not part of the ROM-free gate.
#>
[CmdletBinding()]
param([string]$Workspace = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('Dqix.Working.DqixMonsterPage' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
$checks = 0
function Assert([string]$Name, [bool]$Value) { if (-not $Value) { throw "FAIL: $Name" }; $script:checks++ }
function Write-Utf8([string]$Path, [string]$Text) { [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false))) }
function Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Save-IndexDir([string]$Dir, [string]$Rom, [object[]]$Entities) {
    [void][IO.Directory]::CreateDirectory($Dir)
    $index = [ordered]@{ Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $Rom; SourceFingerprint = ('f' * 64); Generator = 'test-fixture'; Source = @{ Inputs = @(@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) }; Counts = @{ Entities = $Entities.Count }; Entities = $Entities }
    $indexPath = Join-Path $Dir 'semantic-index.json'
    Write-Utf8 $indexPath ($index | ConvertTo-Json -Depth 14)
    $manifest = [ordered]@{ Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $Rom; SourceFingerprint = ('f' * 64); Output = @{ Path = 'semantic-index.json'; SHA256 = (Sha256File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length } }
    Write-Utf8 (Join-Path $Dir 'semantic-index.manifest.json') ($manifest | ConvertTo-Json -Depth 8)
}
function Evidence([string]$Source, [string]$Record) { return @{ Source = $Source; Record = $Record } }
function Resource([string]$Id, [string]$Path, [string]$Family, [string]$Role, [string]$Confidence, [string]$Source, [string]$Record) {
    return @{ ResourceId = $Id; RelativePath = $Path; Family = $Family; Role = $Role; Confidence = $Confidence; Evidence = (Evidence $Source $Record) }
}
function Entity([string]$Id, [string]$En, [int]$Number, $Bestiary, [string]$Code, $Family, $Level, $Hp, $Attack, $Defense, $Geometry, $Textures, $Animations, $Variants, [object[]]$Resources, [object[]]$Relationships, [int[]]$ListNumbers) {
    $names = @()
    if ($En) {
        foreach ($lang in @('en', 'de', 'es', 'fr', 'it')) {
            $display = $En
            if ($lang -eq 'de' -and $En -eq 'Slime') { $display = 'Schleim' }
            $names += @{ Language = $lang; Name = $display; Kind = 'in-game'; Confidence = 'verified'; Evidence = @{ Source = 'mon_data'; Record = $Id } }
        }
    }
    return [ordered]@{
        EntityId = $Id; EntityType = 'monster'; Names = $names; Resources = $Resources; Relationships = $Relationships
        Internal = @{ MonsterNumber = $Number; BestiaryNumber = $Bestiary }
        Metadata = [ordered]@{ Family = $Family; Level = $Level; Hp = $Hp; Attack = $Attack; Defense = $Defense; GeometryComplexity = $Geometry; TextureCount = $Textures; AnimationCount = $Animations; VariantCount = $Variants; SharedModelGroup = $Code; RenderingSupport = $null; ExportSupport = $null; Geometry = @{ VertexCount = 100; PolygonCount = 50; TriangleCount = 40; QuadCount = 5; MaterialCount = 1; BoundTextureCount = 0 }; MonsterListNumbers = @($ListNumbers) }
    }
}

$runRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-monster-views-' + [Guid]::NewGuid().ToString('N'))
try {
    $rom = ('a' * 64)
    $ws = Join-Path $runRoot 'ws'
    [void][IO.Directory]::CreateDirectory((Join-Path $ws 'checkpoint'))
    Write-Utf8 (Join-Path $ws 'checkpoint\viewer-checkpoint.json') ('{"SchemaVersion":1,"Kind":"dqix-prepared-workspace","RomSHA256":"' + $rom + '"}')
    [void][IO.Directory]::CreateDirectory((Join-Path $ws 'UNIVERSAL_INVENTORY'))

    $slimeResources = @(
        (Resource 'fat:6451!165!1!5' 'monsters/z000a.nsbmd' 'model' 'model' 'verified' 'monster_package' 'z000a.mon'),
        (Resource 'fat:6451!165' 'monsters/z000a.mon' 'package' 'model-package' 'verified' 'monster_package' 'z000a.mon'),
        (Resource 'fat:6451!165!1!5' 'monsters/z000a.nsbmd' 'texture' 'embedded-texture' 'verified' 'texture-bind' 'tex0'),
        (Resource 'fat:6451!165!1!0' 'monsters/appear.nsbca' 'animation' 'skeletal-animation' 'verified' 'monster_package' 'z000a.mon'),
        (Resource 'fat:6506' 'tables/mon_btldata.nat' 'gameplay' 'gameplay-record' 'verified' 'mon_btldata' 'row:1')
    )
    $slimeRelations = @(
        @{ Type = 'animation'; TargetResourceId = 'fat:6451!165!1!0'; TargetEntityId = ''; Confidence = 'inferred'; Evidence = (Evidence 'package-membership' 'z000a.mon') },
        @{ Type = 'gameplay-record'; TargetResourceId = 'fat:6506'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'mon_btldata' 'row:1') }
    )
    $blankResources = @((Resource 'fat:6451!170!1!5' 'monsters/z060c.nsbmd' 'model' 'model' 'verified' 'monster_package' 'z060c.mon'))
    $entities = New-Object 'System.Collections.Generic.List[object]'
    $entities.Add((Entity 'monster:0001' 'Slime' 1 1 'z000a' 1 1 8 10 7 5 2 3 1 $slimeResources $slimeRelations @(25)))
    $entities.Add((Entity 'monster:0002' 'Bubble Slime' 2 10 'z0010' 1 2 15 12 9 8 4 2 2 @() @() @()))
    $entities.Add((Entity 'monster:0003' 'Chimera' 3 2 'z000b' 2 $null $null 30 20 $null 1 1 1 @() @() @()))
    $noName = Entity 'monster:0100' '' 100 99 'z060c' $null $null $null $null $null $null $null $null $null $blankResources @() @()
    $noName['Metadata']['UnresolvedRelationships'] = @('name:en:blank stored name')
    $entities.Add($noName)
    for ($i = 0; $i -lt 120; $i++) {
        $id = 'monster:' + (1000 + $i).ToString('D4')
        $code = 'zz' + $i.ToString('D3')
        $entities.Add((Entity $id ('Testmonster ' + $i.ToString('D3')) (200 + $i) (200 - $i) $code 3 5 20 15 10 2 1 1 1 @() @() @()))
    }
    Save-IndexDir (Join-Path $ws 'SEMANTIC_INDEX') $rom $entities.ToArray()
    $inventory = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; Method = 'test'; Rom = @{ SHA256 = $rom; Bytes = 1; GameCode = 'TEST'; Title = 'test'; MakerCode = '00' }; Summary = @{}
        Entries = @(
            @{ OriginalFilename = 'z000a.nsbmd'; ResourceId = 'fat:6451!165!1!5'; SourceContainer = 'ROM'; OriginalPath = 'monsters/z000a.mon/z000a.nsbmd'; DetectedFormat = 'BMD0'; DetectionConfidence = 'confirmed'; ResourceCategory = 'model'; IdentificationStatus = 'identified'; ExtractionAvailability = 'workspace'; ParsingStatus = 'not-attempted'; Size = 10; Offset = 0; CompressedSize = 10; ChildCount = 0; Depth = 0; Layer = 'rom' },
            @{ OriginalFilename = 'appear.nsbca'; ResourceId = 'fat:6451!165!1!0'; SourceContainer = 'ROM'; OriginalPath = 'monsters/z000a.mon/appear.nsbca'; DetectedFormat = 'BCA0'; DetectionConfidence = 'confirmed'; ResourceCategory = 'animation'; IdentificationStatus = 'identified'; ExtractionAvailability = 'workspace'; ParsingStatus = 'not-attempted'; Size = 10; Offset = 0; CompressedSize = 10; ChildCount = 0; Depth = 0; Layer = 'rom' },
            @{ OriginalFilename = 'z000a.mon'; ResourceId = 'fat:6451!165'; SourceContainer = 'ROM'; OriginalPath = 'monsters/z000a.mon'; DetectedFormat = 'NARC'; DetectionConfidence = 'confirmed'; ResourceCategory = 'package'; IdentificationStatus = 'identified'; ExtractionAvailability = 'workspace'; ParsingStatus = 'not-attempted'; Size = 10; Offset = 0; CompressedSize = 10; ChildCount = 2; Depth = 0; Layer = 'rom' },
            @{ OriginalFilename = 'z060c.nsbmd'; ResourceId = 'fat:6451!170!1!5'; SourceContainer = 'ROM'; OriginalPath = 'monsters/z060c.mon/z060c.nsbmd'; DetectedFormat = 'BMD0'; DetectionConfidence = 'confirmed'; ResourceCategory = 'model'; IdentificationStatus = 'identified'; ExtractionAvailability = 'workspace'; ParsingStatus = 'not-attempted'; Size = 10; Offset = 0; CompressedSize = 10; ChildCount = 0; Depth = 0; Layer = 'rom' }
        )
    }
    Write-Utf8 (Join-Path $ws 'UNIVERSAL_INVENTORY\universal-inventory.json') ($inventory | ConvertTo-Json -Depth 8)

    # Reader contract on the synthetic workspace.
    $index = [Dqix.Working.DqixSemanticIndex]::Load($ws, $rom)
    Assert 'Synthetic index loads with Status=loaded' ($index.IsLoaded -and $index.Status -ceq 'loaded')
    Assert 'Synthetic index exposes all entities' ($index.EntityCount -eq 124)
    $slime = $index.Get('monster:0001')
    Assert 'Monster number and bestiary number stay separate' ($slime.MonsterNumber -eq 1 -and $slime.BestiaryNumber -eq 1 -and $slime.MonsterListNumbers.Count -eq 1 -and $slime.MonsterListNumbers[0] -eq 25)
    Assert 'Model code comes from Metadata.SharedModelGroup' ($slime.ModelCode -ceq 'z000a')
    Assert 'Technical filename comes from the model resource' ($slime.TechnicalName -ceq 'z000a.nsbmd')
    Assert 'RenderingSupport and ExportSupport stay unknown (null)' ($null -eq $slime.RenderingSupport -and $null -eq $slime.ExportSupport)
    Assert 'In-game name is the verified name' ($index.VerifiedName($slime, 'en') -ceq 'Slime' -and $index.VerifiedName($slime, 'de') -ceq 'Schleim')
    $dash = '  ' + [char]0x2014 + '  '
    Assert 'Both mode puts friendly name first and technical second' ($index.EntityLabel($slime, 'en', [Dqix.Working.DqixSemanticNameMode]::Both) -ceq ('Slime' + $dash + 'z000a.nsbmd'))
    Assert 'In-game mode hides the technical filename' ($index.EntityLabel($slime, 'en', [Dqix.Working.DqixSemanticNameMode]::InGame) -ceq 'Slime')
    Assert 'Technical mode keeps the filename' ($index.EntityLabel($slime, 'en', [Dqix.Working.DqixSemanticNameMode]::Technical) -ceq 'z000a.nsbmd')
    $blank = $index.Get('monster:0100')
    foreach ($mode in @('Both', 'InGame', 'Technical')) {
        $m = [Dqix.Working.DqixSemanticNameMode]$mode
        Assert "Entity without verified name keeps technical filename in $mode mode" ($index.EntityLabel($blank, 'en', $m) -ceq 'z060c.nsbmd')
        Assert "Entity without verified name has no friendly display name in $mode mode" ((@($index.DisplayNames($blank, 'en', $m)) -join '|') -ceq 'z060c.nsbmd')
    }
    Assert 'Fallback never shows the numeric id as a name' (-not $index.EntityLabel($blank, 'en', [Dqix.Working.DqixSemanticNameMode]::Both).Contains('monster:0100'))
    $related = $index.RelatedItems($slime, 'en')
    $kinds = @($related | ForEach-Object { $_.Kind })
    Assert 'Related items cover model, package, embedded texture, animation and gameplay record' (($kinds -join ',') -eq 'model,package,texture,animation,gameplay-record')
    Assert 'Animation related item is marked inferred, never verified' ((@($related | Where-Object { $_.Kind -eq 'animation' })[0].Label) -match '\[inferred\]')
    Assert 'Embedded texture item is marked verified' ((@($related | Where-Object { $_.Kind -eq 'texture' })[0].Label) -match '\[verified\]')
    Assert 'Gameplay record shows verified stats link' ((@($related | Where-Object { $_.Kind -eq 'gameplay-record' })[0].Label) -match '\[verified\]')
    $modelSearch = $index.SearchTextForResource('fat:6451!165!1!5')
    $animSearch = $index.SearchTextForResource('fat:6451!165!1!0')
    Assert 'Model resource search text finds the monster by name, id and model code' ($modelSearch -match 'Slime' -and $modelSearch -match 'Schleim' -and $modelSearch -match 'monster:0001' -and $modelSearch -match 'z000a')
    Assert 'Model resource search text finds the monster by name, id and model code' ($modelSearch -match 'Slime' -and $modelSearch -match 'Schleim' -and $modelSearch -match 'monster:0001' -and $modelSearch -match 'z000a')
    Assert 'Animation resource search text finds the monster by name' ($animSearch -match 'Slime' -and $animSearch -match 'z000a')
    Assert 'Unnamed monster model resource has no invented friendly name' ($index.ResourceDisplayName('fat:6451!170!1!5', 'en') -eq '')

    # Missing / incomplete / stale / unsupported manifest gate.
    $probe = Join-Path $runRoot 'probe'
    $missing = [Dqix.Working.DqixSemanticIndex]::Load((Join-Path $runRoot 'no-ws'), $rom)
    Assert 'Missing index reports missing and is not loaded' ($missing.Status -ceq 'missing' -and -not $missing.IsLoaded -and $missing.EntityCount -eq 0)
    Save-IndexDir $probe $rom $entities.ToArray()
    Assert 'Probe index loads before mutation' ([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom).IsLoaded)
    $manifestPath = Join-Path $probe 'semantic-index.manifest.json'
    $manifestText = [IO.File]::ReadAllText($manifestPath)
    Write-Utf8 $manifestPath ($manifestText.Replace('complete', 'incomplete'))
    $incomplete = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom)
    Assert 'Manifest Status=incomplete is rejected' ($incomplete.Status -ceq 'incomplete' -and -not $incomplete.IsLoaded -and $incomplete.EntityCount -eq 0)
    Write-Utf8 $manifestPath ($manifestText.Replace($rom, ('b' * 64)))
    $stale = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom)
    Assert 'Manifest for another ROM is stale and rejected' ($stale.Status -ceq 'stale' -and -not $stale.IsLoaded)
    Write-Utf8 $manifestPath ([regex]::Replace($manifestText, '"SchemaVersion"\s*:\s*1', '"SchemaVersion": 2'))
    $unsupported = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom)
    Assert 'Unsupported manifest schema is rejected' ($unsupported.Status -ceq 'unsupported' -and -not $unsupported.IsLoaded)
    Write-Utf8 $manifestPath $manifestText
    [IO.File]::AppendAllText((Join-Path $probe 'semantic-index.json'), ' ')
    $tampered = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom)
    Assert 'Index bytes differing from the manifest hash are rejected' ($tampered.Status -ceq 'incomplete' -and -not $tampered.IsLoaded)
    Remove-Item -LiteralPath $manifestPath -Force
    $noManifest = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($probe, $rom)
    Assert 'Index without a manifest is not trusted' ($noManifest.Status -ceq 'missing' -and -not $noManifest.IsLoaded)
    $fromCheckpoint = [Dqix.Working.DqixSemanticIndex]::Load($ws, '')
    Assert 'Reader falls back to the workspace checkpoint ROM hash' ($fromCheckpoint.IsLoaded -and $fromCheckpoint.EntityCount -eq 124)

    # Pure browser model: search, filters, natural numeric sort, missing-last, stable tie-break.
    $model = New-Object 'Dqix.Working.DqixMonsterBrowserModel' $index
    Assert 'All sort fields match the contract' ((@([Dqix.Working.DqixMonsterBrowserModel]::SortFields) -join ',') -eq 'Name,BestiaryNumber,MonsterNumber,ModelCode,Family,Level,Hp,Attack,Defense,GeometryComplexity,TextureCount,AnimationCount,VariantCount')
    $model.SortField = 'BestiaryNumber'; $model.SortDescending = $false
    $sorted = $model.Evaluate()
    Assert 'Bestiary sort is natural numeric (1, 2, 10), not text order' ($sorted[0].EntityId -eq 'monster:0001' -and $sorted[1].EntityId -eq 'monster:0003' -and $sorted[2].EntityId -eq 'monster:0002' -and $sorted[2].BestiaryNumber -eq 10)
    Assert 'Ascending sort ends with the largest bestiary number' ($sorted[$sorted.Count - 1].BestiaryNumber -eq 200)
    Assert 'Tied bestiary 99 breaks by internal number (100 before 301)' ($sorted[20].BestiaryNumber -eq 98 -and $sorted[21].EntityId -eq 'monster:0100' -and $sorted[21].BestiaryNumber -eq 99 -and $sorted[22].EntityId -eq 'monster:1101' -and $sorted[22].BestiaryNumber -eq 99)
    $model.SortDescending = $true
    $desc = $model.Evaluate()
    Assert 'Descending sort is the reverse order of established values' ($desc[0].BestiaryNumber -eq 200 -and $desc[$desc.Count - 1].EntityId -eq 'monster:0001')
    $model.SortField = 'Level'; $model.SortDescending = $false
    $byLevel = $model.Evaluate()
    Assert 'Missing metadata sorts last ascending' ($null -eq $byLevel[$byLevel.Count - 1].Level -and $null -eq $byLevel[$byLevel.Count - 2].Level)
    $model.SortDescending = $true
    $byLevelDesc = $model.Evaluate()
    Assert 'Missing metadata also sorts last descending' ($null -eq $byLevelDesc[$byLevelDesc.Count - 1].Level -and $null -eq $byLevelDesc[$byLevelDesc.Count - 2].Level)
    $model.SortField = 'Family'; $model.SortDescending = $false
    $byFamily = $model.Evaluate()
    $fam1 = @($byFamily | Where-Object { $_.Family -eq 1 })
    Assert 'Stable secondary order breaks ties by internal monster number' ($fam1[0].MonsterNumber -eq 1 -and $fam1[1].MonsterNumber -eq 2)
    $model.FilterField = 'BestiaryNumber'; $model.FilterExpression = '2..10'
    $filtered = $model.Evaluate()
    Assert 'Range filter keeps only established values in range' ($filtered.Count -eq 2 -and @($filtered | Where-Object { $_.EntityId -eq 'monster:0003' }).Count -eq 1 -and @($filtered | Where-Object { $_.EntityId -eq 'monster:0002' }).Count -eq 1)
    $model.FilterExpression = '>=99'
    $high = $model.Evaluate()
    Assert 'Comparison filter excludes missing metadata' ($high.Count -eq 103 -and @($high | Where-Object { $_.EntityId -eq 'monster:0100' }).Count -eq 1)
    $model.FilterExpression = 'not-a-number'
    $invalid = $model.Evaluate()
    Assert 'Invalid filter yields no rows and an error message' ($invalid.Count -eq 0 -and $model.FilterError.Length -gt 0)
    $model.FilterField = ''; $model.FilterExpression = ''; $model.SortField = 'Name'; $model.SortDescending = $false
    $model.SearchText = 'schleim'; Assert 'Search by localized (German) name finds the monster' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0001')
    $model.SearchText = 'z000a.nsbmd'; Assert 'Search by technical filename finds the monster' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0001')
    $model.SearchText = 'z000a'; Assert 'Search by model code finds the monster' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0001')
    $model.SearchText = 'monster:0001'; Assert 'Search by internal id finds the monster' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0001')
    $model.SearchText = 'monster:0100'; Assert 'Search finds the unnamed entity by its internal id' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0100')
    $model.FilterField = 'Family'; $model.FilterExpression = '1'; $model.SearchText = 'slime'
    Assert 'Combined search and filter narrow together' ((@($model.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'monster:0002,monster:0001')
    $model.FilterField = ''; $model.FilterExpression = ''; $model.SearchText = ''

    # Monsters page headless.
    $form = New-Object Windows.Forms.Form
    $form.Name = 'MonsterPageHeadlessHost'; $form.ShowInTaskbar = $false
    $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object Drawing.Point(-20000, -20000); $form.Size = New-Object Drawing.Size(1360, 900)
    $page = New-Object Dqix.Working.DqixMonsterPage
    $form.Controls.Add($page)
    [void]$form.Handle; [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()
    Assert 'Page is a UserControl' ($page -is [Windows.Forms.UserControl] -and $page.Dock -eq [Windows.Forms.DockStyle]::Fill)
    $report = $page.ControlReport()
    foreach ($name in @([Dqix.Working.DqixMonsterPage]::RequiredControls)) { Assert "ControlReport lists $name" ($report.Contains($name)) }
    $missingControls = @([Dqix.Working.DqixMonsterPage]::RequiredControls | Where-Object { @($page.Controls.Find($_, $true)).Count -eq 0 })
    Assert 'RequiredControls exist in the live page tree' ($missingControls.Count -eq 0)
    Assert 'Constructing the page does not load the index' ($null -eq $page.Index -and $page.VisibleCount -eq 0)
    Assert 'SetSemanticIndex loads the synthetic index' ($page.SetSemanticIndex($index) -and $page.VisibleCount -eq 124)
    Assert 'Result count is shown' ($page.CountText -match '^124 of 124 monsters')
    Assert 'First page shows 100 rows and second page 24' ($page.CurrentPageRows().Count -eq 100 -and $page.PageCount -eq 2 -and $page.PageLabelText -eq '1-100 of 124')
    $page.GoToPage(1)
    Assert 'Page 2 shows the remaining 24 rows' ($page.CurrentPageRows().Count -eq 24 -and $page.PageLabelText -eq '101-124 of 124')
    $page.GoToPage(0)
    Assert 'SelectEntity selects Slime and shows names and details' ($page.SelectEntity('monster:0001') -and $page.SelectedEntityId -eq 'monster:0001')
    Assert 'Details show verified name and technical name' ($page.DetailsText -match 'In-game name \(en, verified\): Slime' -and $page.DetailsText -match 'Technical name: z000a\.nsbmd')
    Assert 'Details show unknown rendering/export support, not supported' ($page.DetailsText -match 'Rendering support: unknown' -and $page.DetailsText -match 'Export support: unknown')
    Assert 'Details label MonsterListNumbers as NOT bestiary order' ($page.DetailsText -match 'NOT bestiary order')
    Assert 'Default Both label emphasizes friendly name first' ($page.CurrentPageRows()[0].Label -ceq ('Slime' + $dash + 'z000a.nsbmd'))
    $page.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::InGame
    Assert 'In-game display mode shows the friendly name only' ($page.CurrentPageRows()[0].Label -ceq 'Slime')
    $page.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Technical
    Assert 'Technical display mode shows the filename only' ($page.CurrentPageRows()[0].Label -ceq 'z000a.nsbmd')
    $page.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Both
    $page.Language = 'de'
    Assert 'Language switch shows the German verified name' ($page.CurrentPageRows()[0].Label -match '^Schleim')
    $page.Language = 'en'
    $page.SetSort('Hp', $true)
    Assert 'Sorting while a monster is selected keeps the selection' ($page.SelectedEntityId -eq 'monster:0001')
    $page.GoToPage(1)
    $hpRows = $page.CurrentPageRows()
    Assert 'Sort puts missing HP last' ($hpRows.Count -eq 24 -and $null -eq $hpRows[$hpRows.Count - 1].Entity.Hp -and $null -eq $hpRows[$hpRows.Count - 2].Entity.Hp -and $hpRows[0].Entity.Hp -eq 20)
    $page.GoToPage(0)
    Assert 'Selection is kept after paging and sorting' ($page.SelectedEntityId -eq 'monster:0001')
    $page.SetSort('Name', $false)
    $page.SearchText = 'schleim'
    Assert 'Page search by localized name finds Slime' ($page.VisibleCount -eq 1 -and $page.SelectedEntityId -eq 'monster:0001' -and $page.CurrentPageRows()[0].Entity.EntityId -eq 'monster:0001')
    $page.SearchText = 'z000a.nsbmd'; Assert 'Page search by technical filename finds Slime' ($page.VisibleCount -eq 1 -and $page.CurrentPageRows()[0].Entity.EntityId -eq 'monster:0001')
    $page.SearchText = 'z000a'; Assert 'Page search by model code finds Slime' ($page.VisibleCount -eq 1 -and $page.CurrentPageRows()[0].Entity.EntityId -eq 'monster:0001')
    $page.SearchText = 'monster:0100'; Assert 'Page search by internal id finds the unnamed monster' ($page.VisibleCount -eq 1 -and $page.CurrentPageRows()[0].Entity.EntityId -eq 'monster:0100')
    $page.SearchText = 'z060c.nsbmd'; Assert 'Unnamed monster is listed by technical filename' ($page.CurrentPageRows()[0].Label -ceq 'z060c.nsbmd')
    $page.FilterField = 'Family'; $page.FilterValue = '1'
    $page.SearchText = 'slime'
    Assert 'Combined page search and filter show 2 of 124' ($page.VisibleCount -eq 2 -and $page.CountText -match '^2 of 124 monsters')
    $page.FilterValue = 'nonsense'
    Assert 'Invalid filter value reports a message and no rows' ($page.VisibleCount -eq 0 -and $page.CountText -match 'filter:')
    $page.ResetFilters()
    Assert 'Reset clears search, filter and restores 124 rows' ($page.SearchText -eq '' -and $page.FilterField -eq '' -and $page.VisibleCount -eq 124 -and $page.CountText -match '^124 of 124 monsters')
    $page.FilterField = 'GeometryComplexity'; $page.FilterValue = '>=5'
    Assert 'Geometry complexity filter works on established values' ($page.VisibleCount -eq 2)
    $page.ResetFilters()

    $script:opened = New-Object 'System.Collections.Generic.List[string]'
    $page.OpenResourceHandler = [Func[string,string]]{ param([string]$id) $script:opened.Add($id); return ('opened:' + $id) }
    $null = $page.SelectEntity('monster:0001')
    $rows = $page.RelatedRows()
    Assert 'Related rows show model, package, texture, animation and gameplay record' ($rows.Count -eq 5 -and (($rows | ForEach-Object { $_.Item.Kind }) -join ',') -eq 'model,package,texture,animation,gameplay-record')
    Assert 'OpenDefaultRelated opens the monster model in the existing viewer handler' ($page.OpenDefaultRelated() -eq 'opened:fat:6451!165!1!5' -and $script:opened[0] -eq 'fat:6451!165!1!5')
    Assert 'ResourceOpened message is surfaced' ($page.LastOpenMessage -eq 'opened:fat:6451!165!1!5')
    Assert 'HandleListKey Enter opens the default related resource' ($page.HandleListKey([Windows.Forms.Keys]::Enter))
    Assert 'HandleRelatedKey Enter opens the selected related resource' ($page.HandleRelatedKey([Windows.Forms.Keys]::Enter) -and $script:opened.Count -eq 3)
    $null = $page.SelectEntity('monster:0002')
    Assert 'Second selection enables Back' ($page.BackEnabled -and $page.SelectedEntityId -eq 'monster:0002')
    Assert 'HandleDetailsKey Alt+Left returns to the previous selection' ($page.HandleDetailsKey([Windows.Forms.Keys]::Alt -bor [Windows.Forms.Keys]::Left) -and $page.SelectedEntityId -eq 'monster:0001')
    Assert 'Back keeps only the remaining history' (-not $page.BackEnabled)
    $null = $page.SelectEntity('monster:0003')
    $back = $page.Controls.Find('MonsterBack', $true)
    Assert 'Back button is wired to GoBack' ($back.Count -eq 1 -and $back[0].Enabled)
    $page.GoBack()
    Assert 'Back returns to the previous selection' ($page.SelectedEntityId -eq 'monster:0001')
    Write-Host ("Monsters page headless checks passed at check {0}" -f $checks)

    # All Files page: naming modes and search across a monster's resources.
    $files = New-Object Dqix.Working.AllFilesPage
    $form2 = New-Object Windows.Forms.Form
    $form2.Name = 'AllFilesSemanticHeadlessHost'; $form2.ShowInTaskbar = $false
    $form2.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form2.Location = New-Object Drawing.Point(-20000, -20000); $form2.Size = New-Object Drawing.Size(1360, 900)
    $form2.Controls.Add($files)
    [void]$form2.Handle; [void]$files.Handle
    [Windows.Forms.Application]::DoEvents()
    Assert 'All Files page reports the semantic name mode control' ($files.ControlReport().Contains('AllFilesNameDisplay'))
    $files.SetWorkspace($ws)
    $files.EnsureLoaded()
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not $files.IsLoaded -and $watch.ElapsedMilliseconds -lt 30000) {
        [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10
        if (-not $files.IsLoading -and -not $files.IsLoaded -and $watch.ElapsedMilliseconds -gt 1000) { break }
    }
    Assert 'All Files inventory loads' ($files.IsLoaded -and $files.TotalCount -eq 4)
    Assert 'All Files loads the semantic index lazily with the inventory' ($files.SemanticStatus -ceq 'loaded' -and $null -ne $files.SemanticIndex)
    Assert 'Default display mode is Both names' ($files.NameDisplayMode -eq [Dqix.Working.DqixSemanticNameMode]::Both)
    $row = $files.Inventory.Find('fat:6451!165!1!5')
    $blankRow = $files.Inventory.Find('fat:6451!170!1!5')
    Assert 'Model row shows friendly name first and keeps the technical filename' ($row.ToString().StartsWith('Slime ' + [char]0x2014 + ' ') -and $row.ToString().Contains('z000a.nsbmd'))
    Assert 'Unnamed monster model row keeps its technical filename and has no friendly name' ($blankRow.SemanticFriendlyName -eq '' -and $blankRow.ToString().Contains('z060c.nsbmd'))
    $files.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::InGame
    Assert 'In-game mode shows only the friendly name on the row' ($row.ToString() -ceq 'Slime')
    $files.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Technical
    Assert 'Technical mode shows the original technical row text (no friendly name)' (-not $row.ToString().Contains('Slime') -and $row.ToString().Contains('z000a.nsbmd'))
    $files.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Both
    $files.SearchText = 'slime'
    $found = @($files.CurrentPageRows() | ForEach-Object { $_.ResourceId })
    Assert 'All Files search by monster name finds its model, animation and package rows' ($found -contains 'fat:6451!165!1!5' -and $found -contains 'fat:6451!165!1!0' -and $found -contains 'fat:6451!165')
    $files.SearchText = 'z000a'
    $byCode = @($files.CurrentPageRows() | ForEach-Object { $_.ResourceId })
    Assert 'All Files search by model code finds the monster model and animation rows' ($byCode -contains 'fat:6451!165!1!5' -and $byCode -contains 'fat:6451!165!1!0')
    $files.SearchText = 'monster:0001'
    $byId = @($files.CurrentPageRows() | ForEach-Object { $_.ResourceId })
    Assert 'All Files search by internal id finds the monster resources' ($byId -contains 'fat:6451!165!1!5' -and $byId -contains 'fat:6451!165!1!0')
    $files.SearchText = 'schleim'
    Assert 'All Files search by localized name finds the monster model' (@($files.CurrentPageRows() | ForEach-Object { $_.ResourceId }) -contains 'fat:6451!165!1!5')
    $files.SearchText = 'monster:0100'
    Assert 'All Files search by unnamed monster id finds its model, with technical filename only' ((@($files.CurrentPageRows() | ForEach-Object { $_.ResourceId }) -join ',') -eq 'fat:6451!170!1!5' -and $files.CurrentPageRows()[0].SemanticFriendlyName -eq '')
    $files.ResetFilters()
    Assert 'All Files reset restores the default Both name mode and all 4 rows' ($files.NameDisplayMode -eq [Dqix.Working.DqixSemanticNameMode]::Both -and $files.TotalCount -eq 4)

    # Optional real workspace check (not part of the ROM-free gate).
    if (-not [string]::IsNullOrWhiteSpace($Workspace)) {
        $realIndexPath = Join-Path $Workspace 'SEMANTIC_INDEX'
        if (Test-Path -LiteralPath (Join-Path $realIndexPath 'semantic-index.manifest.json') -PathType Leaf) {
            $real = [Dqix.Working.DqixSemanticIndex]::Load($Workspace, '')
            Assert 'Real workspace index loads' ($real.IsLoaded -and $real.EntityCount -eq 438)
            $helper = $real.Get('monster:0900')
            Assert 'Real monster:0900 has no verified name and keeps its technical filename z060c.nsbmd' ($null -ne $helper -and $helper.Names.Count -eq 0 -and $helper.TechnicalName -ceq 'z060c.nsbmd' -and $real.EntityLabel($helper, 'en', [Dqix.Working.DqixSemanticNameMode]::Both) -ceq 'z060c.nsbmd' -and $real.EntityLabel($helper, 'en', [Dqix.Working.DqixSemanticNameMode]::InGame) -ceq 'z060c.nsbmd')
            $realSlime = $real.Get('monster:0001')
            Assert 'Real monster:0001 has a verified English name and separate numbers' ($null -ne $realSlime -and $real.VerifiedName($realSlime, 'en').Length -gt 0 -and $null -ne $realSlime.BestiaryNumber -and $null -ne $realSlime.MonsterNumber)
            Assert 'Real index has verified names across five languages for 437 entities' (@($real.Entities | Where-Object { @($_.Names | Where-Object { $_.Confidence -eq 'verified' }).Count -ge 5 }).Count -eq 437)
            Assert 'Real index leaves RenderingSupport/ExportSupport unknown' (@($real.Entities | Where-Object { $null -ne $_.RenderingSupport -or $null -ne $_.ExportSupport }).Count -eq 0)
            $realRelated = $real.RelatedItems($realSlime, 'en')
            $realKinds = @($realRelated | ForEach-Object { $_.Kind })
            Assert 'Real monster:0001 relates to model, textures, animations and gameplay record' (($realKinds -contains 'model') -and ($realKinds -contains 'texture') -and ($realKinds -contains 'animation') -and ($realKinds -contains 'gameplay-record'))
            $modelCode = $realSlime.ModelCode
            $realModel = $realSlime.FindResourceByRole('model')
            Assert 'Real monster model code and model resource are established' ($modelCode.Length -gt 0 -and $null -ne $realModel -and $realSlime.TechnicalName.Length -gt 0 -and $realSlime.TechnicalName -ne $realSlime.EntityId)
            $realModelSearch = $real.SearchTextForResource($realModel.ResourceId)
            Assert 'Real model resource search text contains monster name, id and model code' ($realModelSearch -match [regex]::Escape($real.VerifiedName($realSlime, 'en')) -and $realModelSearch -match 'monster:0001' -and $realModelSearch -match [regex]::Escape($modelCode))
            $anim = @($realRelated | Where-Object { $_.Kind -eq 'animation' })
            Assert 'Real monster has at least one inferred animation related item' ($anim.Count -gt 0 -and $anim[0].Label -match '\[inferred\]')
            if ($anim.Count -gt 0) {
                $animSearch = $real.SearchTextForResource($anim[0].ResourceId)
                Assert 'Real animation resource search text contains the monster name' ($animSearch -match [regex]::Escape($real.VerifiedName($realSlime, 'en')))
            }
            Write-Host ("Real workspace check: {0} entities, {1} named; monster:0900 -> {2}; monster:0001 -> {3} [{4}]" -f $real.EntityCount, @($real.Entities | Where-Object { $_.HasVerifiedName }).Count, $real.EntityLabel($helper, 'en', [Dqix.Working.DqixSemanticNameMode]::Both), $real.VerifiedName($realSlime, 'en'), $modelCode)
        } else {
            Write-Host "Real workspace check skipped: no SEMANTIC_INDEX manifest at $Workspace"
        }
    }
    $form.Close(); $form2.Close(); $form.Dispose(); $form2.Dispose()
    Write-Output "PASS: $checks monster semantic view checks (synthetic ROM-free fixture)"
} finally {
    if (Test-Path -LiteralPath $runRoot) { Remove-Item -LiteralPath $runRoot -Recurse -Force }
}
