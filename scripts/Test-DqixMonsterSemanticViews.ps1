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
            Assert 'Real workspace index loads with 438 monsters' ($real.IsLoaded -and @($real.ByType('monster')).Count -eq 438)
            Write-Host ("Real index totals: {0} entities, {1} monsters, {2} equipment, {3} items" -f $real.EntityCount, @($real.ByType('monster')).Count, @($real.ByType('equipment')).Count, @($real.ByType('item')).Count)
            $helper = $real.Get('monster:0900')
            Assert 'Real monster:0900 has no verified name and keeps its technical filename z060c.nsbmd' ($null -ne $helper -and $helper.Names.Count -eq 0 -and $helper.TechnicalName -ceq 'z060c.nsbmd' -and $real.EntityLabel($helper, 'en', [Dqix.Working.DqixSemanticNameMode]::Both) -ceq 'z060c.nsbmd' -and $real.EntityLabel($helper, 'en', [Dqix.Working.DqixSemanticNameMode]::InGame) -ceq 'z060c.nsbmd')
            $realSlime = $real.Get('monster:0001')
            Assert 'Real monster:0001 has a verified English name and separate numbers' ($null -ne $realSlime -and $real.VerifiedName($realSlime, 'en').Length -gt 0 -and $null -ne $realSlime.BestiaryNumber -and $null -ne $realSlime.MonsterNumber)
            Assert 'Real index has verified names across five languages for 437 monsters' (@($real.ByType('monster') | Where-Object { @($_.Names | Where-Object { $_.Confidence -eq 'verified' }).Count -ge 5 }).Count -eq 437)
            $realEquip = $real.Get('equipment:20024')
            Assert 'Real workspace index reads generator 1.2 section 6 metadata when present' ($null -ne $realEquip -and $realEquip.TechnicalFilename.Length -gt 0 -and $realEquip.CharacterRestrictionsStatus.Length -gt 0 -and $realEquip.Category -ceq 'weapon')
            Assert 'Real workspace inferred WeaponType is not offered as a sort or filter field' ((@([Dqix.Working.DqixEquipmentItemBrowserModel]::AvailableSortFields($real)) -notcontains 'WeaponType') -and (@([Dqix.Working.DqixEquipmentItemBrowserModel]::AvailableFilterFields($real)) -notcontains 'WeaponType'))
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

    # ---- equipment and items: reader, pure model, page, related navigation and view persistence ----
    $eqws = Join-Path $runRoot 'eqws'
    [void][IO.Directory]::CreateDirectory((Join-Path $eqws 'checkpoint'))
    Write-Utf8 (Join-Path $eqws 'checkpoint\viewer-checkpoint.json') ('{"SchemaVersion":1,"Kind":"dqix-prepared-workspace","RomSHA256":"' + $rom + '"}')
    function EquipNames([string]$En, [string]$De) {
        $list = @()
        foreach ($lang in @('en', 'de', 'es', 'fr', 'it')) {
            $display = if ($lang -eq 'de') { $De } else { $En }
            $list += @{ Language = $lang; Name = $display; Kind = 'in-game'; Confidence = 'verified'; Evidence = @{ Source = 'itemname'; Record = $En } }
        }
        return $list
    }
    function EquipEntity([string]$Id, [string]$Type, [object[]]$Names, [int]$Number, [string]$Cat, [string]$Weapon, $ModelAvail, [string]$Group, [object[]]$Resources, [object[]]$Relationships, [string]$IconId, [string]$IconPath) {
        $tech = ''; $techConf = $null; $techStatus = 'unresolved'
        $model = @($Resources | Where-Object { $_.Role -eq 'model' } | Select-Object -First 1)
        if ($model.Count -gt 0) { $tech = [IO.Path]::GetFileName(($model[0].RelativePath -replace '!', '/')); $techConf = $model[0].Confidence; $techStatus = $model[0].Confidence }
        $voc = $null; $vocStatus = 'unresolved'; $vocConf = $null
        if ($Cat -ne 'weapon' -and $Cat -ne 'shield' -and $Cat -ne 'tool') { $voc = @{ Mask = 3; Vocations = @('Warrior', 'Priest'); Confidence = 'inferred' }; $vocStatus = 'inferred'; $vocConf = 'inferred' }
        $restrictions = $null; $restrictionsStatus = 'unresolved'; $restrictionsConf = $null
        if ($Cat -ne 'tool') { $restrictions = @{ MaleAllowed = $true; FemaleAllowed = $true; Restriction = 'any'; ProtagonistOnly = $false; SexLockNotLiftedByAccessory18048 = $false; Confidence = 'inferred' }; $restrictionsStatus = 'inferred'; $restrictionsConf = 'inferred' }
        $meta = [ordered]@{
            Category = $Cat; CategoryLetter = 'w'; ItemId = $Number; WeaponType = $Weapon; WeaponTypeConfidence = $(if ($Weapon) { 'verified' } else { $null });
            ModelAvailability = $ModelAvail; SharedModelGroup = $Group; SharedModelGroupConfidence = $(if ($Group) { 'inferred' } else { $null }); SharedModelItemIds = @(); Attack = 10; Defense = 5; Price = $(if ($Cat -eq 'weapon') { 100 } else { $null }); VocationsMask = 1;
            TechnicalFilename = $(if ($tech) { $tech } else { $null }); TechnicalFilenameConfidence = $techConf; TechnicalFilenameStatus = $techStatus; TechnicalFilenameReason = $(if ($tech) { $null } else { 'no own-number model member' });
            PriceConfidence = $(if ($Cat -eq 'weapon') { 'verified' } else { $null }); PriceStatus = $(if ($Cat -eq 'weapon') { 'verified' } else { 'unresolved' }); UsedByWordRaw = '0x00000fff';
            VocationCompatibility = $voc; VocationCompatibilityStatus = $vocStatus; VocationCompatibilityConfidence = $vocConf;
            CharacterRestrictions = $restrictions; CharacterRestrictionsStatus = $restrictionsStatus; CharacterRestrictionsConfidence = $restrictionsConf;
            RenderingSupport = $null; ExportSupport = $null; UnresolvedRelationships = @();
            ItemIcon = $(if ($IconId) { @{ ResourceId = $IconId; RelativePath = $IconPath; Member = [IO.Path]::GetFileName(($IconPath -replace '!', '/')); Confidence = 'inferred' } } else { $null })
        }
        $internal = [ordered]@{ ItemId = $Number }
        if ($Type -eq 'equipment') { $internal['EquipmentId'] = $Number; $internal['EquipmentEntryIndex'] = 5 } else { $internal['EquipmentId'] = $Number }
        return [ordered]@{ EntityId = $Id; EntityType = $Type; Names = $Names; Resources = $Resources; Relationships = $Relationships; Internal = $internal; Metadata = $meta }
    }
    $swordNames = EquipNames 'Rusty Sword' 'Rostiges Schwert'
    $herbNames = EquipNames 'Medicinal Herb' 'Heilkraut'
    $swordRes = @(
        (Resource 'fat:200!1' 'chara_pc.gp2!p_w024.nsbmd' 'resource' 'model' 'verified' 'chara_pc' 'variant=field'),
        (Resource 'fat:201!1' 'chara_pd.gp2!d_w024.nsbmd' 'resource' 'model' 'inferred' 'chara_pd' 'variant=menu'),
        (Resource 'fat:200!1' 'chara_pc.gp2!p_w024.nsbmd' 'resource' 'embedded-texture' 'inferred' 'chara_pc' 'TEX0entry=0;variant=field'),
        (Resource 'fat:202!1' 'chara_pc.gp2!p_g286.nsbtx' 'resource' 'external-texture' 'inferred' 'chara_pc' 'member=p_g286.nsbtx'),
        (Resource 'fat:203' 'data/data/ani/d_w024.spr' 'resource' 'icon' 'inferred' 'ani' 'member=d_w024.spr'),
        (Resource 'fat:204' 'data/data/prm/itemdt_w_en.nat' 'resource' 'equipment-table' 'verified' 'itemdt' 'record=1')
    )
    $swordRel = @(
        @{ Type = 'model'; TargetResourceId = 'fat:200!1'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'chara_pc' 'variant=field') },
        @{ Type = 'model'; TargetResourceId = 'fat:201!1'; TargetEntityId = ''; Confidence = 'inferred'; Evidence = (Evidence 'chara_pd' 'variant=menu') },
        @{ Type = 'texture'; TargetResourceId = 'fat:202!1'; TargetEntityId = ''; Confidence = 'inferred'; Evidence = (Evidence 'chara_pc' 'member=p_g286.nsbtx') },
        @{ Type = 'icon'; TargetResourceId = 'fat:203'; TargetEntityId = ''; Confidence = 'inferred'; Evidence = (Evidence 'ani' 'member=d_w024.spr') },
        @{ Type = 'gameplay-record'; TargetResourceId = 'fat:204'; TargetEntityId = ''; Confidence = 'verified'; Evidence = (Evidence 'itemdt_w_en' 'record=1') },
        @{ Type = 'other'; TargetResourceId = 'fat:205'; TargetEntityId = ''; Confidence = 'ambiguous'; Evidence = (Evidence 'trace' 'member=p_a154.nsbtx') }
    )
    $eqEntities = New-Object 'System.Collections.Generic.List[object]'
    $eqEntities.Add((EquipEntity 'equipment:20024' 'equipment' $swordNames 20024 'weapon' 'sword' 'verified' $null $swordRes $swordRel 'fat:203' 'data/data/ani/d_w024.spr'))
    $unnamedRes = @((Resource 'fat:206!1' 'chara_pc.gp2!p_w025.nsbmd' 'resource' 'model' 'inferred' 'chara_pc' 'variant=field'))
    $eqEntities.Add((EquipEntity 'equipment:20025' 'equipment' @() 20025 'weapon' 'spear' 'inferred' $null $unnamedRes @() '' ''))
    $helmRes = @((Resource 'fat:207!1' 'chara_pc.gp2!p_m193.nsbmd' 'resource' 'model' 'inferred' 'chara_pc' 'variant=field'))
    $eqEntities.Add((EquipEntity 'equipment:20030' 'equipment' (EquipNames 'Alefgard Helm' 'Alefgard-Helm') 20030 'head' '' 'verified' 'p_m193' $helmRes @() '' ''))
    $itemRel = @(@{ Type = 'equipment'; TargetResourceId = ''; TargetEntityId = 'equipment:20024'; Confidence = 'verified'; Evidence = (Evidence 'itemdt_w_en' 'itemId=20024') })
    $eqEntities.Add((EquipEntity 'item:20024' 'item' $swordNames 20024 'weapon' 'sword' 'verified' $null $swordRes $itemRel 'fat:203' 'data/data/ani/d_w024.spr'))
    $herbRes = @((Resource 'fat:210' 'data/data/ani/d_i001.spr' 'resource' 'icon' 'inferred' 'ani' 'member=d_i001.spr'))
    $eqEntities.Add((EquipEntity 'item:30001' 'item' $herbNames 30001 'tool' '' 'no-dedicated-model' $null $herbRes @() 'fat:210' 'data/data/ani/d_i001.spr'))
    $eqEntities.Add((EquipEntity 'item:30002' 'item' (EquipNames 'Potion 2' 'Trank 2') 30002 'tool' '' 'no-dedicated-model' $null @() @() '' ''))
    $eqEntities.Add((EquipEntity 'item:30003' 'item' (EquipNames 'Potion 10' 'Trank 10') 30003 'tool' '' 'no-dedicated-model' $null @() @() '' ''))
    $eqEntities.Add((EquipEntity 'item:30004' 'item' (EquipNames 'Potion 1' 'Trank 1') 30004 'tool' '' 'no-dedicated-model' $null @() @() '' ''))
    Save-IndexDir (Join-Path $eqws 'SEMANTIC_INDEX') $rom $eqEntities.ToArray()
    $eqIndex = [Dqix.Working.DqixSemanticIndex]::Load($eqws, $rom)
    Assert 'Mixed index loads with monsters and equipment/items' ($eqIndex.IsLoaded -and $eqIndex.EntityCount -eq 8)
    Assert 'Monster page counts only monsters from the mixed index' ($page.SetSemanticIndex($eqIndex) -and $page.CountText -match '^0 of 0 monsters')
    $null = $page.SetSemanticIndex($index)
    $sword = $eqIndex.Get('equipment:20024')
    Assert 'Equipment reader keeps item id, category, weapon type and model availability' ($sword.ItemId -eq 20024 -and $sword.Category -ceq 'weapon' -and $sword.WeaponType -ceq 'sword' -and $sword.ModelAvailability -ceq 'verified' -and $sword.IsEquipment)
    Assert 'Equipment technical name is the field model filename' ($sword.TechnicalName -ceq 'p_w024.nsbmd')
    $unnamedEq = $eqIndex.Get('equipment:20025')
    foreach ($mode in @('Both', 'InGame', 'Technical')) { $m = [Dqix.Working.DqixSemanticNameMode]$mode; Assert "Unnamed equipment keeps technical filename in $mode mode" ($eqIndex.EntityLabel($unnamedEq, 'en', $m) -ceq 'p_w025.nsbmd') }
    $eqRelated = $eqIndex.RelatedItemsForEntity($sword, 'en')
    $eqKinds = @($eqRelated | ForEach-Object { $_.Kind })
    Assert 'Equipment related items cover field and menu models' ((@($eqRelated | Where-Object { $_.Kind -eq 'model' -and $_.Label -match '\(field\)' }).Count -eq 1) -and (@($eqRelated | Where-Object { $_.Kind -eq 'model' -and $_.Label -match '\(menu\)' }).Count -eq 1))
    Assert 'Equipment related items cover icon, embedded/external textures, gameplay record and ambiguous shared asset' (($eqKinds -contains 'icon') -and ($eqKinds -contains 'texture') -and ($eqKinds -contains 'gameplay-record') -and ($eqKinds -contains 'shared-visual-asset'))
    $itemEntity = $eqIndex.Get('item:20024')
    $itemRelated = $eqIndex.RelatedItemsForEntity($itemEntity, 'en')
    Assert 'Item related items link back to the equipment entity' (@($itemRelated | Where-Object { $_.Kind -eq 'entity' -and $_.TargetEntityId -eq 'equipment:20024' }).Count -eq 1)
    Assert 'Index display name on the shared icon resource lists the verified name' ($eqIndex.ResourceDisplayName('fat:203', 'en') -match 'Rusty Sword')
    Assert 'Unnamed equipment model resource invents no friendly name' ($eqIndex.ResourceDisplayName('fat:206!1', 'en') -eq '')
    $iconSearch = $eqIndex.SearchTextForResource('fat:203')
    Assert 'Icon resource search text finds equipment/item by name, ids and icon filename' ($iconSearch -match 'Rusty Sword' -and $iconSearch -match 'Rostiges Schwert' -and $iconSearch -match 'equipment:20024' -and $iconSearch -match 'item:20024' -and $iconSearch -match 'd_w024\.spr')
    $eqModel = New-Object 'Dqix.Working.DqixEquipmentItemBrowserModel' $eqIndex
    Assert 'Equipment sort fields expose only supported fields and no stats/price/vocation' ((@($eqModel.SortFields) -join ',') -eq 'Name,Category,WeaponType,ItemId,ModelAvailability,ModelGroup' -and (@($eqModel.FilterFields) -join ',') -eq 'ItemId,Category,WeaponType,ModelAvailability,ModelGroup')
    # Section 6 metadata reader: new fields present, older keys absent still load.
    Assert 'Section 6 metadata reads technical filename, price, vocation and restriction fields' ($sword.TechnicalFilename -ceq 'p_w024.nsbmd' -and $sword.TechnicalFilenameConfidence -ceq 'verified' -and $sword.Price -eq 100 -and $sword.PriceConfidence -ceq 'verified' -and $sword.UsedByWordRaw -ceq '0x00000fff' -and $sword.HasCharacterRestrictions -and $sword.CharacterRestriction -ceq 'any' -and -not $sword.HasVocationCompatibility -and $sword.VocationCompatibilityStatus -ceq 'unresolved')
    $helmEntity = $eqIndex.Get('equipment:20030')
    $potionEntity = $eqIndex.Get('item:30002')
    Assert 'Inferred metadata reads with its confidence and unresolved fields stay empty' ($helmEntity.TechnicalFilenameConfidence -ceq 'inferred' -and $helmEntity.HasVocationCompatibility -and $helmEntity.VocationCompatibilityConfidence -ceq 'inferred' -and $helmEntity.VocationCompatibilityVocations.Count -eq 2 -and $helmEntity.HasCharacterRestrictions -and $helmEntity.CharacterRestrictionsConfidence -ceq 'inferred' -and $potionEntity.TechnicalFilename -eq '' -and $potionEntity.TechnicalFilenameStatus -ceq 'unresolved' -and -not $potionEntity.HasVocationCompatibility -and $potionEntity.PriceConfidence -eq '')
    $eqModel.SortField = 'Name'; $eqModel.SortDescending = $false
    $byName = $eqModel.Evaluate()
    $byNameIds = @($byName | ForEach-Object { $_.EntityId })
    Assert 'Name sort is natural numeric (Potion 1, 2, 10)' ($byNameIds.IndexOf('item:30004') -lt $byNameIds.IndexOf('item:30002') -and $byNameIds.IndexOf('item:30002') -lt $byNameIds.IndexOf('item:30003') -and [Dqix.Working.DqixEquipmentItemBrowserModel]::NaturalCompare('Potion 2', 'Potion 10', $false) -lt 0)
    Assert 'Name ties break stably by entity id (equipment before item)' ($byNameIds.IndexOf('equipment:20024') -lt $byNameIds.IndexOf('item:20024'))
    $eqModel.SortField = 'WeaponType'; $eqModel.SortDescending = $true
    $byWeapon = $eqModel.Evaluate()
    Assert 'Missing weapon type sorts last descending' ((@($byWeapon | Where-Object { $_.WeaponType -eq '' })).Count -eq 5 -and $byWeapon[$byWeapon.Count - 1].WeaponType -eq '')
    $eqModel.SortField = 'ItemId'; $eqModel.SortDescending = $false
    $byId = $eqModel.Evaluate()
    Assert 'Item id sort is numeric and ties break by entity id' ($byId[0].EntityId -eq 'equipment:20024' -and $byId[1].EntityId -eq 'item:20024' -and $byId[2].ItemId -eq 20025 -and $byId[$byId.Count - 1].ItemId -eq 30004)
    $eqModel.SortField = 'ModelGroup'; $eqModel.SortDescending = $false
    $byGroup = $eqModel.Evaluate()
    Assert 'Model group sort puts missing groups last' ($byGroup[0].EntityId -eq 'equipment:20030' -and $byGroup[1].EntityId -eq 'equipment:20024' -and $byGroup[2].EntityId -eq 'item:20024' -and $byGroup[$byGroup.Count - 1].ModelGroupValue -eq '')
    $eqModel.SortField = 'Name'; $eqModel.SortDescending = $false
    $eqModel.EntityTypeFilter = 'equipment'; Assert 'Type filter keeps equipment only' ($eqModel.Evaluate().Count -eq 3)
    $eqModel.EntityTypeFilter = 'item'; Assert 'Type filter keeps items only' ($eqModel.Evaluate().Count -eq 5)
    $eqModel.EntityTypeFilter = ''; Assert 'Empty type filter keeps both' ($eqModel.Evaluate().Count -eq 8)
    $eqModel.SearchText = 'Rostiges Schwert'; Assert 'Search by localized name finds equipment and item' ($eqModel.Evaluate().Count -eq 2)
    $eqModel.SearchText = 'p_w024.nsbmd'; Assert 'Search by technical filename finds equipment and item' ($eqModel.Evaluate().Count -eq 2)
    $eqModel.SearchText = '30001'; Assert 'Search by internal numeric id finds the item' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'item:30001')
    $eqModel.SearchText = 'd_i001.spr'; Assert 'Search by related icon filename finds the item' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'item:30001')
    $eqModel.SearchText = 'p_g286.nsbtx'; Assert 'Search by related external texture finds the equipment/item' ($eqModel.Evaluate().Count -eq 2)
    $eqModel.SearchText = 'equipment:20024'; Assert 'Search by internal entity id finds the equipment entity (and the linked item)' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'equipment:20024,item:20024')
    $eqModel.SearchText = 'item:30001'; Assert 'Search by item entity id finds the item' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'item:30001')
    $eqModel.SearchText = 'rusty'; $eqModel.EntityTypeFilter = 'equipment'; $eqModel.FilterField = 'WeaponType'; $eqModel.FilterExpression = 'sword'
    Assert 'Combined search, type and field filter narrows to one entity' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'equipment:20024')
    $eqModel.FilterField = 'ItemId'; $eqModel.FilterExpression = '30002..30003'; $eqModel.SearchText = ''; $eqModel.EntityTypeFilter = ''
    Assert 'Item id range filter works' ((@($eqModel.Evaluate() | ForEach-Object { $_.EntityId }) -join ',') -eq 'item:30002,item:30003')
    $eqModel.FilterExpression = 'bad'
    Assert 'Invalid numeric filter yields no rows and an error' ($eqModel.Evaluate().Count -eq 0 -and $eqModel.FilterError.Length -gt 0)
    $eqModel.FilterField = ''; $eqModel.FilterExpression = ''; $eqModel.SearchText = ''

    $form3 = New-Object Windows.Forms.Form
    $form3.Name = 'EquipmentPageHeadlessHost'; $form3.ShowInTaskbar = $false
    $form3.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $form3.Location = New-Object Drawing.Point(-20000, -20000); $form3.Size = New-Object Drawing.Size(1360, 900)
    $eqPage = New-Object Dqix.Working.DqixEquipmentItemPage
    $form3.Controls.Add($eqPage)
    [void]$form3.Handle; [void]$eqPage.Handle
    [Windows.Forms.Application]::DoEvents()
    Assert 'Equipment page is a UserControl and lists required controls' (($eqPage -is [Windows.Forms.UserControl]) -and (@([Dqix.Working.DqixEquipmentItemPage]::RequiredControls | Where-Object { @($eqPage.Controls.Find($_, $true)).Count -eq 0 }).Count -eq 0) -and $eqPage.ControlReport().Contains('EquipList'))
    Assert 'Equipment page loads the mixed index' ($eqPage.SetSemanticIndex($eqIndex) -and $eqPage.VisibleCount -eq 8)
    Assert 'Equipment page count shows both totals and breakdown' ($eqPage.CountText -match '^8 of 8 equipment and items \(3 equipment, 5 items\)')
    Assert 'Default Both mode shows friendly name before technical filename' ($eqPage.CurrentPageRows()[0].Label -ceq ('Alefgard Helm' + $dash + 'p_m193.nsbmd') -and $eqPage.CurrentPageRows()[0].Friendly -ceq 'Alefgard Helm' -and $eqPage.CurrentPageRows()[0].Mode -eq [Dqix.Working.DqixSemanticNameMode]::Both)
    $eqPage.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::InGame
    Assert 'In-game mode shows the friendly name only' ($eqPage.CurrentPageRows()[0].Label -ceq 'Alefgard Helm')
    $eqPage.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Technical
    Assert 'Technical mode shows the filename only' ($eqPage.CurrentPageRows()[0].Label -ceq 'p_m193.nsbmd')
    $eqPage.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Both
    Assert 'SelectEntity selects the sword and shows names, fields and related resources' ($eqPage.SelectEntity('equipment:20024') -and $eqPage.SelectedEntityId -eq 'equipment:20024' -and $eqPage.DetailsText -match 'In-game name \(en, verified\): Rusty Sword' -and $eqPage.DetailsText -match 'Weapon type: sword \[verified\]' -and $eqPage.DetailsText -match 'Model availability: verified' -and $eqPage.DetailsText -match 'not exposed')
    Assert 'Details show verified buy price and technical filename with confidence' ($eqPage.DetailsText -match 'Technical filename: p_w024\.nsbmd \[verified\]' -and $eqPage.DetailsText -match 'Buy price \[verified\]: 100' -and (($eqPage.DetailsText -match 'Vocation compatibility') -eq $false))
    $null = $eqPage.SelectEntity('equipment:20030')
    Assert 'Details show inferred metadata with the word inferred beside it' ($eqPage.DetailsText -match 'Technical filename: p_m193\.nsbmd \[inferred\]' -and $eqPage.DetailsText -match 'Vocation compatibility \[inferred\]: Warrior, Priest' -and $eqPage.DetailsText -match 'Character restrictions \[inferred\]: any')
    $null = $eqPage.SelectEntity('item:30002')
    Assert 'Details show nothing for unresolved metadata fields' ($eqPage.DetailsText -notmatch 'Technical filename: ' -and $eqPage.DetailsText -notmatch 'Vocation compatibility \[' -and $eqPage.DetailsText -notmatch 'Buy price \[')
    $null = $eqPage.SelectEntity('equipment:20024')
    Assert 'Page related rows show field/menu models, icon, textures, gameplay record and shared asset' ((@($eqPage.RelatedRows() | Where-Object { $_.Item.Kind -eq 'model' }).Count -eq 2) -and (@($eqPage.RelatedRows() | Where-Object { $_.Item.Kind -eq 'icon' }).Count -eq 1) -and (@($eqPage.RelatedRows() | Where-Object { $_.Item.Kind -eq 'texture' }).Count -ge 2))
    $script:eqOpened = New-Object 'System.Collections.Generic.List[string]'
    $eqPage.OpenResourceHandler = [Func[string,string]]{ param([string]$id) $script:eqOpened.Add($id); return ('opened:' + $id) }
    Assert 'Default related open opens the field model in the viewer handler' ($eqPage.OpenDefaultRelated() -eq 'opened:fat:200!1' -and $script:eqOpened[0] -eq 'fat:200!1')
    Assert 'HandleListKey Enter opens the default related resource' ($eqPage.HandleListKey([Windows.Forms.Keys]::Enter) -and $eqPage.LastOpenMessage -eq 'opened:fat:200!1')
    $null = $eqPage.SelectEntity('equipment:20024')
    Assert 'Related icon opens in the viewer handler' ($eqPage.OpenRelated('fat:203') -eq 'opened:fat:203')
    Assert 'Selecting item then linked equipment entity keeps back history' ($eqPage.SelectEntity('item:20024') -and $eqPage.SelectEntity('equipment:20024') -and $eqPage.BackEnabled)
    $eqPage.GoBack()
    Assert 'Back returns to the previous item selection' ($eqPage.SelectedEntityId -eq 'item:20024')
    $eqPage.GoBack()
    Assert 'Back again returns to the earlier equipment selection' ($eqPage.SelectedEntityId -eq 'equipment:20024')
    $null = $eqPage.SelectEntity('item:20024')
    $entityRow = @($eqPage.RelatedRows() | Where-Object { $_.Item.Kind -eq 'entity' })
    Assert 'Item related list shows the equipment entity link' ($entityRow.Count -eq 1 -and $entityRow[0].Item.TargetEntityId -eq 'equipment:20024')
    Assert 'Opening the linked equipment entity selects it inside the page' ($eqPage.OpenRelated($entityRow[0].Item) -match 'equipment:20024' -and $eqPage.SelectedEntityId -eq 'equipment:20024')
    Assert 'HandleDetailsKey Alt+Left returns to the previous selection' ($eqPage.HandleDetailsKey([Windows.Forms.Keys]::Alt -bor [Windows.Forms.Keys]::Left) -and $eqPage.SelectedEntityId -eq 'item:20024')
    $null = $eqPage.SelectEntity('equipment:20024')
    $eqPage.SetSort('Category', $false)
    Assert 'Selection is kept during sort' ($eqPage.SelectedEntityId -eq 'equipment:20024')
    $eqPage.SearchText = 'rusty'; $eqPage.EntityTypeFilter = 'equipment'; $eqPage.FilterField = 'Category'; $eqPage.FilterValue = 'weapon'
    Assert 'Page combined filters show one equipment and keep count clear' ($eqPage.VisibleCount -eq 1 -and $eqPage.CountText -match '^1 of 8 equipment and items' -and $eqPage.CountText -match 'search: rusty')
    $eqPage.FilterField = 'ItemId'; $eqPage.FilterValue = 'bad..'
    Assert 'Invalid page filter reports an error and no rows' ($eqPage.VisibleCount -eq 0 -and $eqPage.CountText -match 'filter:' -and $eqPage.StatusText -match 'invalid filter')
    $eqPage.ResetFilters()
    Assert 'Reset clears search, type and field filters' ($eqPage.SearchText -eq '' -and $eqPage.EntityTypeFilter -eq '' -and $eqPage.FilterField -eq '' -and $eqPage.VisibleCount -eq 8)

    # ---- thumbnail mode: parity of rows, sort, filter, counts, selection and keyboard ----
    Assert 'Page starts in list mode' ((-not $eqPage.ThumbnailMode) -and $eqPage.ViewMode -ceq 'list')
    Assert 'List and thumbnail rows and labels match' ((@($eqPage.CurrentPageRows() | ForEach-Object { $_.Label }) -join '|') -ceq (@($eqPage.ThumbnailLabels) -join '|') -and $eqPage.ThumbnailRows().Count -eq $eqPage.CurrentPageRows().Count)
    $eqPage.ViewMode = 'thumbnails'
    Assert 'View mode switch changes to thumbnail mode' ($eqPage.ThumbnailMode -and $eqPage.ViewMode -ceq 'thumbnails')
    $null = $eqPage.SelectEntity('equipment:20024')
    Assert 'Selection is shared between list and thumbnail modes' ($eqPage.SelectedEntityId -eq 'equipment:20024' -and $eqPage.ThumbnailSelectedEntityId -eq 'equipment:20024')
    $eqPage.SetSort('Name', $false); $eqPage.EntityTypeFilter = 'equipment'
    Assert 'Thumbnail mode keeps sort, filter and count parity with the list' ((@($eqPage.ThumbnailRows() | ForEach-Object { $_.Entity.EntityId }) -join ',') -ceq (@($eqPage.CurrentPageRows() | ForEach-Object { $_.Entity.EntityId }) -join ',') -and $eqPage.VisibleCount -eq 3 -and $eqPage.CountText -match '^3 of 8 equipment and items \(3 equipment, 0 items\)')
    $eqPage.ResetFilters()
    $eqPage.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::InGame
    Assert 'Unnamed entity stays at its technical filename in thumbnail mode' ((@($eqPage.ThumbnailRows() | Where-Object { $_.Entity.EntityId -eq 'equipment:20025' }) | ForEach-Object { $_.Label }) -join '|' -ceq 'p_w025.nsbmd' -and (@($eqPage.ThumbnailLabels) -contains 'p_w025.nsbmd'))

    # ---- thumbnail provider: one worker request per row, pictures, and causes for rows without one ----
    $eqPage.SearchText = ''; $eqPage.EntityTypeFilter = ''; $eqPage.FilterField = ''; $eqPage.FilterValue = ''; $eqPage.SetSort('Name', $false)
    $eqPage.ViewMode = 'thumbnails'
    $script:eqThumbCalls = @{}
    $script:eqThumbPicture = New-Object Drawing.Bitmap 16, 16
    $script:eqThumbProviderPictureCalls = 0
    $eqPage.ThumbnailResolver = [System.Func[Dqix.Working.DqixSemanticEntity,Dqix.Working.DqixEquipmentThumbnail]]{
        param($entity)
        $key = $entity.EntityId
        if (-not $script:eqThumbCalls.ContainsKey($key)) { $script:eqThumbCalls[$key] = 0 }
        $script:eqThumbCalls[$key] = $script:eqThumbCalls[$key] + 1
        if ($key -eq 'equipment:20024') { $script:eqThumbProviderPictureCalls = $script:eqThumbProviderPictureCalls + 1; return [Dqix.Working.DqixEquipmentThumbnail]::Picture($script:eqThumbPicture) }
        if ($key -eq 'item:30002') { return [Dqix.Working.DqixEquipmentThumbnail]::Unavailable('No icon picture exists for this test row.') }
        return [Dqix.Working.DqixEquipmentThumbnail]::Unavailable('No picture exists for this test row.')
    }
    $eqPage.RefreshThumbnails()
    Assert 'Thumbnail worker drains after requesting every visible tile' ($eqPage.WaitForThumbnails(10000))
    $tileIds = @($eqPage.ThumbnailRows() | ForEach-Object { $_.Entity.EntityId })
    $oneRequestEach = ($tileIds.Count -eq 8)
    foreach ($tileId in $tileIds) { if (-not $script:eqThumbCalls.ContainsKey($tileId) -or $script:eqThumbCalls[$tileId] -ne 1) { $oneRequestEach = $false } }
    Assert 'Each thumbnail tile asks the provider for exactly one picture per row' ($oneRequestEach -and $script:eqThumbProviderPictureCalls -eq 1)
    $thumbPicRow = @($eqPage.ThumbnailRows() | Where-Object { $_.Entity.EntityId -eq 'equipment:20024' })
    $listPicRow = @($eqPage.CurrentPageRows() | Where-Object { $_.Entity.EntityId -eq 'equipment:20024' })
    Assert 'A picture row shows the provider image and keeps its label' ($eqPage.ThumbnailImageCount -eq 1 -and $eqPage.ThumbnailCauseOf('equipment:20024') -eq '' -and $thumbPicRow[0].Label -ceq $listPicRow[0].Label)
    $thumbNoPicRow = @($eqPage.ThumbnailRows() | Where-Object { $_.Entity.EntityId -eq 'item:30002' })
    $listNoPicRow = @($eqPage.CurrentPageRows() | Where-Object { $_.Entity.EntityId -eq 'item:30002' })
    $noPicTip = $eqPage.ThumbnailToolTipOf('item:30002')
    $noPicTileText = @($eqPage.ThumbnailTileTexts | Where-Object { $_ -match [regex]::Escape($listNoPicRow[0].Label) -and $_ -match [regex]::Escape('No icon picture exists for this test row.') })
    Assert 'A row with no picture keeps its label and shows the cause' ($eqPage.ThumbnailCauseOf('item:30002') -ceq 'No icon picture exists for this test row.' -and $noPicTip -match 'No icon picture exists for this test row\.' -and $thumbNoPicRow[0].Label -ceq $listNoPicRow[0].Label -and $noPicTileText.Count -eq 1 -and (@($eqPage.ThumbnailLabels) -contains $listNoPicRow[0].Label))
    $null = $eqPage.SelectEntity('equipment:20024')
    Assert 'Both modes keep the same count and selection with thumbnails loaded' ($eqPage.VisibleCount -eq $eqPage.ThumbnailRows().Count -and $eqPage.SelectedEntityId -eq 'equipment:20024' -and $eqPage.ThumbnailSelectedEntityId -eq 'equipment:20024' -and $eqPage.ThumbnailMode)
    $eqPage.NameDisplayMode = [Dqix.Working.DqixSemanticNameMode]::Both
    $null = $eqPage.SelectEntity('equipment:20024')
    $openedBefore = $script:eqOpened.Count
    Assert 'HandleListKey Enter works the same in thumbnail mode' ($eqPage.HandleListKey([Windows.Forms.Keys]::Enter) -and $script:eqOpened.Count -eq $openedBefore + 1 -and $eqPage.LastOpenMessage -eq 'opened:fat:200!1')

    # ---- selected-set export: current sorted and filtered set, existing export path handler ----
    $script:eqExportEntries = @()
    $eqPage.ExportSetHandler = [Func[System.Collections.Generic.IList[Dqix.Working.DqixEquipmentItemExportEntry],string]]{
        param($list)
        $script:eqExportEntries = @($list)
        return ('exported:' + @($list).Count)
    }
    $eqPage.SetSort('Name', $false); $eqPage.EntityTypeFilter = 'equipment'; $eqPage.FilterField = 'Category'; $eqPage.FilterValue = 'weapon'
    $expectedEntries = @($eqPage.ExportEntries)
    Assert 'Export set follows the current sorted and filtered set' ((@($expectedEntries | ForEach-Object { $_.EntityId } | Select-Object -Unique) -join ',') -ceq 'equipment:20025,equipment:20024' -and @($expectedEntries | ForEach-Object { $_.EntityId } | Select-Object -Unique).Count -eq 2)
    Assert 'Export set covers model, texture, icon and gameplay record without duplicates' ((@($expectedEntries | Where-Object { $_.Kind -eq 'model' }).Count -ge 2) -and (@($expectedEntries | Where-Object { $_.Kind -eq 'texture' }).Count -ge 2) -and (@($expectedEntries | Where-Object { $_.Kind -eq 'icon' }).Count -eq 1) -and (@($expectedEntries | Where-Object { $_.Kind -eq 'gameplay-record' }).Count -eq 1) -and @($expectedEntries | ForEach-Object { $_.Kind + '|' + $_.ResourceId } | Select-Object -Unique).Count -eq $expectedEntries.Count)
    Assert 'Export label uses verified name or technical filename, never inferred metadata' ((@($expectedEntries | Where-Object { $_.EntityId -eq 'equipment:20025' }) | ForEach-Object { $_.EntityLabel } | Select-Object -Unique) -join ',' -ceq 'p_w025.nsbmd' -and (@($expectedEntries | ForEach-Object { $_.Label } | Where-Object { $_ -match 'inferred' }).Count -eq 0))
    $exportMessage = $eqPage.ExportSelectedSet()
    Assert 'Export action calls the existing export path handler with the ordered set' ($exportMessage -ceq ('exported:' + $expectedEntries.Count) -and $eqPage.LastExportMessage -ceq $exportMessage -and $script:eqExportEntries.Count -eq $expectedEntries.Count -and $script:eqExportEntries[0].EntityId -ceq $expectedEntries[0].EntityId)
    $eqPage.FilterField = ''; $eqPage.FilterValue = ''; $eqPage.EntityTypeFilter = ''
    Assert 'Export set changes when the filter changes' ((@($eqPage.ExportEntries | Where-Object { $_.EntityId -eq 'equipment:20030' }).Count) -ge 1 -and $eqPage.ExportEntries.Count -gt $expectedEntries.Count)
    $eqPage.ResetFilters()

    $eqPage.ViewMode = 'thumbnails'
    $eqPage.Language = 'de'; $eqPage.SetSort('ItemId', $true); $eqPage.EntityTypeFilter = 'equipment'; $eqPage.FilterField = 'WeaponType'; $eqPage.FilterValue = 'sword'
    $savedState = $eqPage.CaptureViewStateJson()
    $eqPage.ResetFilters(); $eqPage.Language = 'en'; $eqPage.SetSort('Name', $false); $eqPage.ViewMode = 'list'
    Assert 'Saved view state applies back (language, sort, type, filter and view mode)' ($eqPage.ApplyViewStateJson($savedState) -and $eqPage.Language -ceq 'de' -and $eqPage.SortField -ceq 'ItemId' -and $eqPage.SortDescending -and $eqPage.EntityTypeFilter -ceq 'equipment' -and $eqPage.FilterField -ceq 'WeaponType' -and $eqPage.FilterValue -ceq 'sword' -and $eqPage.ThumbnailMode)
    Assert 'Invalid view state is rejected without changing state' ((-not $eqPage.ApplyViewStateJson('not json')) -and $eqPage.Language -ceq 'de' -and $eqPage.ThumbnailMode)
    $statePath = Join-Path $runRoot 'eq-view\equipment-item-view.json'
    $eqPage.ViewStatePath = $statePath
    $eqPage.SaveViewState()
    $eqPage2 = New-Object Dqix.Working.DqixEquipmentItemPage
    $eqPage2.ViewStatePath = $statePath
    $null = $eqPage2.SetSemanticIndex($eqIndex)
    Assert 'Per-page view state file restores the saved view in a new page' ($eqPage2.Language -ceq 'de' -and $eqPage2.SortField -ceq 'ItemId' -and $eqPage2.SortDescending -and $eqPage2.EntityTypeFilter -ceq 'equipment' -and $eqPage2.FilterField -ceq 'WeaponType' -and $eqPage2.FilterValue -ceq 'sword' -and $eqPage2.ViewMode -ceq 'thumbnails')
    Assert 'View mode is persisted beside the existing view state' ((Get-Content -LiteralPath $statePath -Raw) -match '"ViewMode":"thumbnails"')

    # ---- dynamic fields from the index: inferred fields are never sort or filter options ----
    Assert 'Page sort and filter options are driven by the loaded index' ((@($eqPage.SortOptionLabels | Where-Object { $_ -match '^Weapon type ' }).Count -eq 2) -and (@($eqPage.FilterOptionLabels | Where-Object { $_ -eq 'Weapon type' }).Count -eq 1))
    $savedWeaponConfidence = @($eqIndex.Entities | ForEach-Object { $_.WeaponTypeConfidence })
    foreach ($entity in $eqIndex.Entities) { if ($entity.WeaponType) { $entity.WeaponTypeConfidence = 'inferred' } }
    Assert 'An inferred field is not offered as a sort or filter option' ((@([Dqix.Working.DqixEquipmentItemBrowserModel]::AvailableSortFields($eqIndex)) -notcontains 'WeaponType') -and (@([Dqix.Working.DqixEquipmentItemBrowserModel]::AvailableFilterFields($eqIndex)) -notcontains 'WeaponType'))
    $null = $eqPage.SetSemanticIndex($eqIndex)
    $eqModel = New-Object 'Dqix.Working.DqixEquipmentItemBrowserModel' $eqIndex
    $parsedField = ''; $parsedDesc = $false
    $parsedWeapon = $eqModel.TryParseSortOption('Weapon type (ascending)', [ref]$parsedField, [ref]$parsedDesc)
    $eqModel.SortField = 'WeaponType'; $fallback = $eqModel.Evaluate()
    Assert 'An inferred sort field is rejected and falls back to Name order' ((-not $parsedWeapon) -and $fallback.Count -eq 8 -and $fallback[0].EntityId -eq 'equipment:20030')
    $weaponThrow = $false; try { $eqPage.SetSort('WeaponType', $false) } catch { $weaponThrow = $true }
    Assert 'Page refuses SetSort on an unverified field and offers no option for it' ($weaponThrow -and (@($eqPage.SortOptionLabels | Where-Object { $_ -match '^Weapon type ' }).Count -eq 0) -and (@($eqPage.FilterOptionLabels | Where-Object { $_ -eq 'Weapon type' }).Count -eq 0))
    $i = 0; foreach ($entity in $eqIndex.Entities) { $entity.WeaponTypeConfidence = $savedWeaponConfidence[$i]; $i++ }
        # ---- 100-row page with a slow worker resolver: queue holds the page, no cross-row image, causes present ----
    if (-not ('A2BigPageThumbProbe' -as [type])) {
        $productAssembly = $null
        foreach ($candidate in [AppDomain]::CurrentDomain.GetAssemblies()) {
            if ($null -ne $candidate.GetType('Dqix.Working.DqixEquipmentItemPage')) { $productAssembly = $candidate; break }
        }
        if ($null -eq $productAssembly -or [String]::IsNullOrEmpty($productAssembly.Location)) { throw 'The compiled product assembly was not found.' }
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using Dqix.Working;
public static class A2BigPageThumbProbe
{
    public static readonly Dictionary<string, int> Counts = new Dictionary<string, int>(StringComparer.Ordinal);
    public static int UiThreadId;
    public static int UiCalls;
    public static int OffUiCalls;
    public const int SleepMs = 5;
    public static void Reset() { lock (Counts) Counts.Clear(); UiCalls = 0; OffUiCalls = 0; }
    public static int NumericId(string id) { int n = 0; foreach (char c in id) if (c >= '0' && c <= '9') n = n * 10 + (c - '0'); return n; }
    public static bool ShouldFail(string id) { return NumericId(id) % 5 == 0; }
    public static Color ColorFor(string id) { int n = NumericId(id); return Color.FromArgb(255, (n % 200) + 1, ((n / 7) % 200) + 1, 40); }
    public static int CountOf(string key) { lock (Counts) { int value; return Counts.TryGetValue(key, out value) ? value : 0; } }
    public static int Total { get { lock (Counts) { int total = 0; foreach (int v in Counts.Values) total += v; return total; } } }
    public static DqixEquipmentThumbnail Resolve(DqixSemanticEntity entity)
    {
        string key = entity.EntityId;
        lock (Counts) { int value; Counts.TryGetValue(key, out value); Counts[key] = value + 1; }
        if (Thread.CurrentThread.ManagedThreadId == UiThreadId) UiCalls++; else OffUiCalls++;
        Thread.Sleep(SleepMs);
        if (ShouldFail(key)) return DqixEquipmentThumbnail.Unavailable("Synthetic cause for " + key);
        Bitmap picture = new Bitmap(48, 48);
        using (Graphics g = Graphics.FromImage(picture)) g.Clear(ColorFor(key));
        return DqixEquipmentThumbnail.Picture(picture);
    }
    public static Func<DqixSemanticEntity, DqixEquipmentThumbnail> Resolver { get { return Resolve; } }
}
'@ -ReferencedAssemblies @($productAssembly.Location, 'System.Drawing', 'System.Core')
    }
    $bigEntities = New-Object 'System.Collections.Generic.List[object]'
    for ($i = 0; $i -lt 100; $i++) {
        $number = 40000 + $i
        $bigEntities.Add((EquipEntity ("equipment:{0}" -f $number) 'equipment' (EquipNames ("Big Row {0}" -f $i) ("Grosse Zeile {0}" -f $i)) $number 'weapon' 'sword' 'verified' $null @() @() '' ''))
    }
    $bigws = Join-Path $runRoot 'bigws'
    Save-IndexDir (Join-Path $bigws 'SEMANTIC_INDEX') $rom $bigEntities.ToArray()
    $bigIndex = [Dqix.Working.DqixSemanticIndex]::Load($bigws, $rom)
    Assert 'A 100-row synthetic index loads' ($bigIndex.IsLoaded -and $bigIndex.EntityCount -eq 100)
    $bigPage = New-Object Dqix.Working.DqixEquipmentItemPage
    $form3.Controls.Add($bigPage); [void]$bigPage.Handle
    $bigPage.ViewStatePath = Join-Path $runRoot 'big-view\equipment-item-view.json'
    $bigPage.ViewMode = 'thumbnails'
    [A2BigPageThumbProbe]::Reset()
    [A2BigPageThumbProbe]::UiThreadId = [Threading.Thread]::CurrentThread.ManagedThreadId
    $bigPage.ThumbnailResolver = [A2BigPageThumbProbe]::Resolver
    [void]$bigPage.SetSemanticIndex($bigIndex)
    [Windows.Forms.Application]::DoEvents()
    Assert 'A full 100-row page with a slow resolver drains all thumbnails' ($bigPage.WaitForThumbnails(60000))
    $bigRows = $bigPage.ThumbnailRows()
    $bigTiles = $bigPage.Controls.Find('EquipThumbnails', $true)[0]
    $bigImages = $bigTiles.LargeImageList
    $bigTotal = [A2BigPageThumbProbe]::Total
    $bigPerRow = ($bigRows.Count -eq 100 -and $bigTotal -eq 100)
    foreach ($r in $bigRows) { if ([A2BigPageThumbProbe]::CountOf($r.Entity.EntityId) -ne 1) { $bigPerRow = $false } }
    Assert 'A full 100-row page with a slow resolver asks for exactly one picture per row' $bigPerRow
    Assert 'A full-page slow resolver runs off the UI thread' ([A2BigPageThumbProbe]::UiCalls -eq 0 -and [A2BigPageThumbProbe]::OffUiCalls -eq 100)
    $bigPictureRows = 0; $bigBadPicture = 0; $bigBadFailed = 0; $bigMissingCause = 0; $bigBadIndex = 0
    $bigSeenIndexes = @{}
    $bigPictureExpected = 0
    foreach ($item in $bigTiles.Items) {
        $row = $item.Tag; $id = $row.Entity.EntityId; $number = [int]($id -replace '[^0-9]', '')
        if (($number % 5) -eq 0) {
            if ($item.ImageIndex -ne -1 -or $bigPage.ThumbnailCauseOf($id) -cne ('Synthetic cause for ' + $id) -or $item.Text -notmatch [regex]::Escape('Synthetic cause for ' + $id) -or $item.ToolTipText -notmatch [regex]::Escape('Synthetic cause for ' + $id)) { $bigBadFailed++ }
            if ($item.ImageIndex -ge 0) { $bigBadIndex++ }
        } else {
            $bigPictureExpected++
            if ($item.ImageIndex -lt 0) { $bigBadPicture++ }
            else {
                $bigPictureRows++
                if ($bigSeenIndexes.ContainsKey($item.ImageIndex)) { $bigBadPicture++ }
                $bigSeenIndexes[$item.ImageIndex] = 1
                $bmp = New-Object Drawing.Bitmap $bigImages.Images[$item.ImageIndex]
                try {
                    $px = $bmp.GetPixel(0, 0)
                    $want = [Drawing.Color]::FromArgb(255, ($number % 200) + 1, ([int][math]::Floor($number / 7) % 200) + 1, 40)
                    if ($px.R -ne $want.R -or $px.G -ne $want.G -or $px.B -ne $want.B -or $px.A -ne 255) { $bigBadPicture++ }
                } finally { $bmp.Dispose() }
            }
            if ($bigPage.ThumbnailCauseOf($id) -cne '') { $bigBadPicture++ }
        }
        if ($item.ImageIndex -lt 0 -and $bigPage.ThumbnailCauseOf($id) -eq '') { $bigMissingCause++ }
    }
    Write-Output ("MEASURE bigPage rows={0} calls={1} images={2} pictures={3} expectedPictures={4} badPictures={5} badFailed={6} badIndex={7} missingCause={8}" -f $bigRows.Count, $bigTotal, $bigImages.Images.Count, $bigPictureRows, $bigPictureExpected, $bigBadPicture, $bigBadFailed, $bigBadIndex, $bigMissingCause)
    Assert 'Every full-page picture row shows its own image, not another row image' ($bigPictureRows -eq $bigPictureExpected -and $bigImages.Images.Count -eq $bigPictureExpected -and $bigBadPicture -eq 0)
    Assert 'Every full-page no-picture row has image index -1 and shows its cause' ($bigBadFailed -eq 0 -and $bigBadIndex -eq 0)
    Assert 'No full-page row silently dropped its request without a picture or cause' ($bigMissingCause -eq 0)
    $bigPage.Dispose()
$form3.Close(); $form3.Dispose(); $eqPage.Dispose(); $eqPage2.Dispose()
    Write-Output "PASS: $checks monster semantic view checks (synthetic ROM-free fixture)"
} finally {
    if (Test-Path -LiteralPath $runRoot) { Remove-Item -LiteralPath $runRoot -Recurse -Force }
}
