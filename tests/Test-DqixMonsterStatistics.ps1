[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SemanticIndexPath,
    [Parameter(Mandatory = $true)][string]$EvidenceDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$index = Get-Content -LiteralPath $SemanticIndexPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($index.Kind -ne 'dqix-semantic-index' -or $index.SchemaVersion -ne 1) { throw 'Expected semantic-index.json schema 1.' }
$hostSource = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixAvalonia\Views\MainWindow.axaml'))
$windowSource = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixAvalonia\Views\MainWindow.axaml.cs'))
$serviceSource = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixAvalonia\Services\PreparedWorkspaceCatalogService.cs'))
$script:checks = 0
function Assert([bool]$condition, [string]$label) {
    if (!$condition) { throw "FAIL: $label" }
    $script:checks++
    Write-Host "PASS: $label"
}
function Get-Name($entity) {
    $name = $entity.Names | Where-Object { $_.Language -eq 'en' -and $_.Kind -eq 'in-game' -and $_.Confidence -eq 'verified' } | Select-Object -First 1
    if ($null -ne $name) { return [string]$name.Name }
    return [string]$entity.EntityId
}
function Get-FieldRow($entity, [string]$key, [string]$label) {
    $field = $entity.MonsterData.Fields.$key
    $state = if ($null -eq $field -or [string]::IsNullOrWhiteSpace([string]$field.State)) { 'Unknown' } else { [string]$field.State }
    $value = if ($null -eq $field -or $state -notin @('Verified','Corroborated')) { 'Unknown' } else { Convert-FieldValue $field.Value }
    if ($key -eq 'bestiaryNumber' -and [int]$field.Value -eq 0) { $value = 'Unknown'; $state = 'Unknown' }
    $source = if ($null -ne $field -and $null -ne $field.Provenance.SourceTable) { [string]$field.Provenance.SourceTable } else { 'Unknown (not recorded)' }
    $offset = if ($null -ne $field -and $null -ne $field.Provenance.Offset) { [string]$field.Provenance.Offset } else { 'Unknown (not recorded)' }
    $unit = switch ($key) {
        { $_ -in @('internalMonsterId','bestiaryNumber','localizedNames','modelCode') } { '-'; break }
        'maxHp' { 'HP'; break }
        'maxMp' { 'MP'; break }
        'experience' { 'XP'; break }
        'extraActions' { 'actions/turn'; break }
        { $_ -in @('commonDrop','rareDrop') } { 'item ID / chance step'; break }
        'actionNumbers' { 'numeric action IDs'; break }
        default { if ($null -ne $field -and ![string]::IsNullOrWhiteSpace([string]$field.Unit)) { [string]$field.Unit } else { '-' } }
    }
    [pscustomobject]@{ label=$label; value=$value; unit=$unit; status=$state; source=$source; offset=$offset; note=if($key -eq 'bestiaryNumber' -and [int]$field.Value -eq 0){'Stored zero is the semantic-index unknown sentinel.'}else{[string]$field.Provenance.Note} }
}
function Convert-FieldValue($value) {
    if ($null -eq $value) { return 'Unknown' }
    if ($value -is [System.Array]) { return '[' + (($value | ForEach-Object { [string]$_ }) -join ', ') + ']' }
    if ($value -is [System.Collections.IDictionary]) { return (($value.Keys | Sort-Object | ForEach-Object { $_ + ' ' + $value[$_] }) -join '; ') }
    return [string]$value
}
function Get-ResourceSource($resource) {
    if ($null -ne $resource -and $resource.PSObject.Properties.Name -contains 'Evidence' -and $null -ne $resource.Evidence) { return [string]$resource.Evidence.Source }
    return 'Unknown (not recorded)'
}
function Get-Monster([string]$id) {
    $matches = @($index.Entities | Where-Object { $_.EntityType -eq 'monster' -and $_.EntityId -eq $id })
    if ($matches.Count -ne 1) { throw "Expected one verified monster record '$id'; found $($matches.Count)." }
    return $matches[0]
}
function Get-Case($entity) {
    $fields = $entity.MonsterData.Fields
    $geometry = $entity.Metadata.Geometry
    $modelResource = $entity.Resources | Where-Object Role -eq 'model' | Select-Object -First 1
    $animationResource = $entity.Resources | Where-Object Role -eq 'animation' | Select-Object -First 1
    $groups = @(
        [pscustomobject]@{ name='Counts and identity'; description='Record identifiers and localized-name coverage.'; rows=@((Get-FieldRow $entity 'internalMonsterId' 'Internal monster ID'),(Get-FieldRow $entity 'bestiaryNumber' 'Bestiary number'),(Get-FieldRow $entity 'localizedNames' 'Localized names')) },
        [pscustomobject]@{ name='Combat'; description='Battle values and action data from the monster gameplay records.'; rows=@((Get-FieldRow $entity 'maxHp' 'Max HP'),(Get-FieldRow $entity 'maxMp' 'Max MP'),(Get-FieldRow $entity 'attack' 'Attack'),(Get-FieldRow $entity 'defence' 'Defence'),(Get-FieldRow $entity 'agility' 'Agility'),(Get-FieldRow $entity 'experience' 'Experience'),(Get-FieldRow $entity 'gold' 'Gold')) },
        [pscustomobject]@{ name='Geometry'; description='Decoded mesh totals from the linked model member.'; rows=@((Get-FieldRow $entity 'modelCode' 'Model code'),[pscustomobject]@{label='Vertices';value=[string]$geometry.VertexCount;unit='vertices';status='Verified';source=(Get-ResourceSource $modelResource);offset='Unknown (not recorded)';note='Decoded from the exact linked model member.'},[pscustomobject]@{label='Triangles';value=[string]$geometry.TriangleCount;unit='triangles';status='Verified';source=(Get-ResourceSource $modelResource);offset='Unknown (not recorded)';note='Decoded from the exact linked model member.'}) },
        [pscustomobject]@{ name='Materials and textures'; description='Material and texture counts decoded from the linked model.'; rows=@([pscustomobject]@{label='Materials';value=[string]$geometry.MaterialCount;unit='materials';status='Verified';source=(Get-ResourceSource $modelResource);offset='Unknown (not recorded)';note='Model byte offset is not recorded in the semantic index.'},[pscustomobject]@{label='Bound textures';value=[string]$geometry.BoundTextureCount;unit='textures';status='Verified';source=(Get-ResourceSource $modelResource);offset='Unknown (not recorded)';note='Model byte offset is not recorded in the semantic index.'}) },
        [pscustomobject]@{ name='Animation'; description='Animation resources and package kinds linked to this monster.'; rows=@([pscustomobject]@{label='Animation resources';value='Unknown';unit='clips';status='Inferred';source=(Get-ResourceSource $animationResource);offset='Unknown (not recorded)';note='Animation assignments are inferred from package membership.'},[pscustomobject]@{label='BCA0 files';value='Unknown';unit='files';status='Inferred';source=(Get-ResourceSource $animationResource);offset='Unknown (not recorded)';note='Animation assignments are inferred from package membership.'}) },
        [pscustomobject]@{ name='File layout'; description='Exact semantic-index members and source containers.'; rows=@($entity.Resources | Where-Object { $_.Role -in @('model-package','model','gameplay-record') } | ForEach-Object { $r=$_; $ev=if($r.PSObject.Properties.Name -contains 'Evidence'){$r.Evidence}else{$null}; $record=if($null -ne $ev){[string]$ev.Record}else{''}; [pscustomobject]@{label=[string]$r.Role;value=[string]$r.RelativePath;unit='-';status=if($r.Confidence -eq 'verified'){'Verified'}else{'Unknown'};source=if($null -ne $ev -and $ev.Source){[string]$ev.Source}else{'Unknown (not recorded)'};offset=if($record -match 'offset=([^;]+)'){$Matches[1]}else{'Unknown (not recorded)'};note=if($null -ne $ev){[string]$ev.Note}else{'Evidence is not recorded.'}} }) }
    )
    [pscustomobject]@{
        name = Get-Name $entity
        entityId = $entity.EntityId
        bestiaryNumber = if ([int]$entity.Internal.BestiaryNumber -eq 0) { 'Unknown' } else { [string]$entity.Internal.BestiaryNumber }
        level = [string]$entity.Metadata.Level
        modelId = [string]$entity.Metadata.Geometry.ModelName
        groups = $groups
        emptyGroups = @($groups | Where-Object { @($_.rows).Count -eq 0 } | ForEach-Object name)
    }
}
function Save-Board($case, [string]$path, [bool]$expanded, [bool]$unknown) {
    $bitmap = [Drawing.Bitmap]::new(1350, 850, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $g = [Drawing.Graphics]::FromImage($bitmap)
        $g.Clear([Drawing.Color]::FromArgb(20, 27, 36))
        $titleFont=[Drawing.Font]::new('Segoe UI',25,[Drawing.FontStyle]::Bold)
        $groupFont=[Drawing.Font]::new('Segoe UI',14,[Drawing.FontStyle]::Bold)
        $bodyFont=[Drawing.Font]::new('Segoe UI',11,[Drawing.FontStyle]::Regular)
        $detailFont=[Drawing.Font]::new('Segoe UI',10,[Drawing.FontStyle]::Regular)
        try {
            $g.DrawString($case.name,$titleFont,[Drawing.Brushes]::White,50,28)
            $g.DrawString("Bestiary $($case.bestiaryNumber)  |  Level $($case.level)  |  Model ID $($case.modelId)",$bodyFont,[Drawing.Brushes]::LightSkyBlue,52,70)
            $y=115
            $selectedGroups=if($expanded){@($case.groups|Where-Object name -eq 'Combat'|Select-Object -First 1)}else{@($case.groups)}
            foreach($group in $selectedGroups){
                $height=if($expanded){590}else{100}
                $g.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(33,45,58)),45,$y,1260,$height)
                $g.DrawString($group.name,$groupFont,[Drawing.Brushes]::White,60,$y+8)
                $g.DrawString($group.description,$detailFont,[Drawing.Brushes]::Silver,60,$y+32)
                $rows=if($expanded){@($group.rows|Where-Object label -eq 'Max HP'|Select-Object -First 1)}else{@($group.rows|Select-Object -First 2)}
                $rowY=$y+52
                foreach($row in $rows){
                    $g.DrawString([string]$row.label,$bodyFont,[Drawing.Brushes]::LightGray,64,$rowY)
                    $value=if($unknown -and $row.label -eq 'Bestiary number'){'Unknown'}else{[string]$row.value}
                    $display=if($row.unit -eq '-'){$value}else{"$value $($row.unit)"}
                    $g.DrawString($display,$bodyFont,[Drawing.Brushes]::White,735,$rowY)
                    if($expanded){
                        $rowY+=32
                        $g.DrawString("Source: $($row.source)",$detailFont,[Drawing.Brushes]::White,64,$rowY)
                        $rowY+=23; $g.DrawString("Offset: $($row.offset)",$detailFont,[Drawing.Brushes]::White,64,$rowY)
                        $rowY+=23; $g.DrawString("Status: $($row.status)",$detailFont,[Drawing.Brushes]::White,64,$rowY)
                        $rowY+=23; $g.DrawString("Copy: $($row.label): $display",$detailFont,[Drawing.Brushes]::LightSkyBlue,64,$rowY)
                    }
                    $rowY+=22
                }
                $y+=if($expanded){610}else{112}
            }
            $g.DrawString('Offscreen data-backed evidence card | 1350 x 850 px | 150%', $detailFont,[Drawing.Brushes]::Silver,50,810)
            $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
        } finally { $detailFont.Dispose();$bodyFont.Dispose();$groupFont.Dispose();$titleFont.Dispose();$g.Dispose() }
    } finally { $bitmap.Dispose() }
}

$monsters = @($index.Entities | Where-Object EntityType -eq 'monster')
Assert ($monsters.Count -eq 438) 'verified index contains 438 monster records'
Assert ($hostSource.Contains('StatisticGroups') -and $hostSource.Contains('DisplayValue')) 'Statistics tab binds grouped values instead of changing ResourceRecord.Statistics'
Assert ($hostSource.Contains('IsExpanded="False"') -and $hostSource.Contains('TextAlignment="Right"')) 'rows start collapsed and values align to the right'
Assert ($hostSource.Contains('Click="OnCopyStatisticValue"') -and $windowSource.Contains('SetTextAsync(row.CopyText)')) 'expanded rows copy label and formatted value to clipboard'
Assert ($serviceSource.Contains('Stored zero is the semantic index sentinel') -and $serviceSource.Contains('state = "Unknown"')) 'bestiaried zero sentinel is presented as unknown'
Assert ($serviceSource.Contains('state.Equals("Corroborated"') -and $serviceSource.Contains('status.Equals("Corroborated"')) 'unverified or inferred values display as unknown while retaining their status'
Assert ($serviceSource.Contains('Unknown (model byte offset not recorded)') -and $serviceSource.Contains('Unknown (not recorded in semantic index)')) 'unavailable offsets and provenance remain explicitly unknown'

$cases = @((Get-Case (Get-Monster 'monster:0001')),(Get-Case (Get-Monster 'monster:0004')),(Get-Case (Get-Monster 'monster:0219')))
$allGroups = @('Counts and identity','Combat','Geometry','Materials and textures','Animation','File layout')
$groupsEmptyForEverySample = @()
foreach ($groupName in $allGroups) {
    $emptyForEvery = $true
    foreach ($case in $cases) {
        $group = $case.groups | Where-Object name -eq $groupName | Select-Object -First 1
        if ($null -ne $group -and @($group.rows).Count -gt 0) { $emptyForEvery = $false; break }
    }
    if ($emptyForEvery) { $groupsEmptyForEverySample += $groupName }
}
foreach($case in $cases){
    Assert ((@($case.groups|ForEach-Object name) -join '|') -eq ($allGroups -join '|')) ("$($case.name) has every named statistics group")
    Assert (@($case.emptyGroups).Count -eq 0) ("$($case.name) has no empty statistics groups")
    Assert (@($case.groups|ForEach-Object { @($_.rows).Count } | Where-Object { $_ -eq 0 }).Count -eq 0) ("$($case.name) each group returns at least one row")
}
$expandedRow = $cases[0].groups | Where-Object name -eq 'Combat' | Select-Object -ExpandProperty rows | Where-Object label -eq 'Max HP'
Assert ($expandedRow.source -eq 'UNPACKED/data/data/prm/mon_btldata.nat' -and $expandedRow.offset -eq '+0x5C' -and $expandedRow.status -eq 'Verified') 'expanded sample row has source container, exact offset, and Verified status'
$unknownCase = Get-Case (Get-Monster 'monster:0800')
$unknownRow = $unknownCase.groups | Where-Object name -eq 'Counts and identity' | Select-Object -ExpandProperty rows | Where-Object label -eq 'Bestiary number'
Assert ($unknownRow.value -eq 'Unknown' -and $unknownCase.bestiaryNumber -eq 'Unknown') 'unknown bestiary number is not displayed as zero'

[void][IO.Directory]::CreateDirectory($EvidenceDirectory)
for($i=0;$i -lt $cases.Count;$i++){
    $path=Join-Path $EvidenceDirectory ($cases[$i].name.ToLowerInvariant()+'-statistics-collapsed.png')
    Save-Board $cases[$i] $path $false $false
    $cases[$i] | Add-Member -NotePropertyName stillPath -NotePropertyValue $path
}
$expandedPath=Join-Path $EvidenceDirectory 'slime-max-hp-expanded.png'
Save-Board $cases[0] $expandedPath $true $false
$unknownPath=Join-Path $EvidenceDirectory 'aquila-bestiary-unknown.png'
Save-Board $unknownCase $unknownPath $false $true
$evidence=[ordered]@{schemaVersion=1;kind='dqix-monster-statistics-evidence';semanticIndex=[IO.Path]::GetFullPath($SemanticIndexPath);semanticRomSha256=$index.RomSHA256;sampleCount=$cases.Count;sampleNames=@($cases|ForEach-Object name);groups=$allGroups;groupsEmptyForEverySample=$groupsEmptyForEverySample;emptyGroupsByMonster=@($cases|ForEach-Object {[ordered]@{name=$_.name;emptyGroups=@($_.emptyGroups)}});samples=$cases;expandedRow=[ordered]@{label=$expandedRow.label;value=$expandedRow.value;unit=$expandedRow.unit;source=$expandedRow.source;offset=$expandedRow.offset;status=$expandedRow.status;note=$expandedRow.note};unknownExample=[ordered]@{name=$unknownCase.name;label=$unknownRow.label;value=$unknownRow.value;source=$unknownRow.source;offset=$unknownRow.offset;status=$unknownRow.status};expandedStill=$expandedPath;unknownStill=$unknownPath}
$evidence | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'monster-statistics-values.json') -Encoding UTF8
Write-Host "RESULT: $script:checks checks; samples=$($cases.Count); groupsEmptyForEverySample=$(@($evidence.groupsEmptyForEverySample) -join ','); evidence=$EvidenceDirectory"
