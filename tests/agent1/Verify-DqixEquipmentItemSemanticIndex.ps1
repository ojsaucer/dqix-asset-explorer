<#
.SYNOPSIS
Agent 1 check of equipment and item coverage in the semantic index.

.DESCRIPTION
Validates an already generated semantic index directory (default <Workspace>\SEMANTIC_INDEX).
Checks the equipment and item fields added in generator 1.1, per-language names, model classes,
preserved Rusty Sword / Rusty Shield mappings, runtime-traced mappings, many-to-many support and
explicit unresolved records. Does not run the generator and does not touch the ROM.
#>
[CmdletBinding()]
param(
    [string]$IndexDir = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
function Read-Json([string]$path) {
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $serializer.MaxJsonLength = [int]::MaxValue
    return $serializer.DeserializeObject([IO.File]::ReadAllText($path, [Text.Encoding]::UTF8))
}
if ([string]::IsNullOrWhiteSpace($IndexDir)) {
    $workspace = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'v1-acceptance'
    throw "Pass -IndexDir <generated SEMANTIC_INDEX directory>."
}
$checks = 0
function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL: $message" }
    $script:checks++
}
$indexPath = Join-Path $IndexDir 'semantic-index.json'
$manifestPath = Join-Path $IndexDir 'semantic-index.manifest.json'
Assert (Test-Path -LiteralPath $indexPath -PathType Leaf) "index exists: $indexPath"
Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) "manifest exists: $manifestPath"
$index = Read-Json $indexPath
$manifest = Read-Json $manifestPath
Assert ($index.Generator -eq 'DqixSemanticIndexGenerator/1.1') 'generator 1.1'
Assert ($index.SchemaVersion -eq 1) 'SchemaVersion stays 1'
Assert ($manifest.EquipmentItemCoverage -ne $null) 'manifest has EquipmentItemCoverage'

$byId = @{}
foreach ($e in $index.Entities) { $byId[[string]$e.EntityId] = $e }
$eq = @($index.Entities | Where-Object { $_.EntityType -eq 'equipment' })
$it = @($index.Entities | Where-Object { $_.EntityType -eq 'item' })
$mon = @($index.Entities | Where-Object { $_.EntityType -eq 'monster' })
Assert ($mon.Count -eq 438) 'monster count unchanged'
Assert ($eq.Count -eq 944) 'equipment definitions 944'
Assert ($it.Count -eq 1178) 'item definitions 1178'
Assert ($index.Entities.Count -eq 2560) 'total entities 2560'

$langs = @('de','en','es','fr','it')
foreach ($set in @(@{ Label='equipment'; Rows=$eq; N=944 }, @{ Label='item'; Rows=$it; N=1178 })) {
    foreach ($lang in $langs) {
        $n = 0
        foreach ($e in $set.Rows) {
            $names = @($e.Names | Where-Object { $_.Language -eq $lang })
            Assert ($names.Count -eq 1) "$($set.Label) one $lang name: $($e.EntityId)"
            Assert ($names[0].Name.Length -gt 0) "$($set.Label) $lang name non-empty: $($e.EntityId)"
            Assert ($names[0].Kind -eq 'in-game' -and $names[0].Confidence -eq 'verified') "$($set.Label) $lang name verified: $($e.EntityId)"
            Assert ($names[0].Name -notmatch '<[0-9a-z~:^`''>,]+>') "$($set.Label) $lang name has no markup tag: $($e.EntityId)"
            $n++
        }
        Assert ($n -eq $set.N) "$($set.Label) $lang names = $($set.N)"
    }
}

$classes = @{}
foreach ($e in $eq) { $k = [string]$e.Metadata.ModelAvailability; if (-not $classes.ContainsKey($k)) { $classes[$k] = 0 }; $classes[$k]++ }
Assert ($classes['verified'] -eq 5 -and $classes['inferred'] -eq 706 -and $classes['no-dedicated-model'] -eq 233) 'equipment model classes 5 verified / 706 inferred / 233 no dedicated model'
Assert (-not $classes.ContainsKey('ambiguous') -and -not $classes.ContainsKey('shared-visual-asset')) 'equipment has no primary ambiguous or shared-visual-asset model class'
$itemClasses = @{}
foreach ($e in $it) { $k = [string]$e.Metadata.ModelAvailability; if (-not $itemClasses.ContainsKey($k)) { $itemClasses[$k] = 0 }; $itemClasses[$k]++ }
Assert ($itemClasses['verified'] -eq 5 -and $itemClasses['inferred'] -eq 706 -and $itemClasses['no-dedicated-model'] -eq 467) 'item model classes 5 verified / 706 inferred / 467 no dedicated model'
Assert ($itemClasses['ambiguous'] -ne $null -or -not $itemClasses.ContainsKey('ambiguous')) 'item ambiguous model class 0'

# Preserved established mappings (must stay verified, not overwritten by inferred links).
$rustySword = $byId['equipment:20024']
Assert ($null -ne $rustySword) 'Rusty Sword equipment entity exists'
$rsModel = @($rustySword.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_w024.nsbmd*' })
Assert ($rsModel.Count -eq 1) 'Rusty Sword verified p_w024.nsbmd model link'
Assert ($rsModel[0].Evidence.Record -like '*sha256=d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c*') 'Rusty Sword model sha256 preserved'
Assert (@($rustySword.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -ne 'verified' -and $_.Evidence.Record -like '*member=p_w024.nsbmd*' }).Count -eq 0) 'Rusty Sword field model not overwritten by inferred link'
$rustyShield = $byId['equipment:21009']
Assert ($null -ne $rustyShield) 'Rusty Shield equipment entity exists'
$rshModel = @($rustyShield.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_s009.nsbmd*' })
Assert ($rshModel.Count -eq 1) 'Rusty Shield verified p_s009.nsbmd model link'
Assert ($rshModel[0].Evidence.Record -like '*sha256=0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6*') 'Rusty Shield model sha256 preserved'
Assert (@($rustyShield.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -ne 'verified' -and $_.Evidence.Record -like '*member=p_s009.nsbmd*' }).Count -eq 0) 'Rusty Shield field model not overwritten by inferred link'
$preserved = @($manifest.EquipmentItemCoverage.PreservedMappings)
Assert (@($preserved | Where-Object { $_.ItemId -eq 20024 -and $_.Member -eq 'p_w024.nsbmd' }).Count -eq 1) 'manifest preserves Rusty Sword'
Assert (@($preserved | Where-Object { $_.ItemId -eq 21009 -and $_.Member -eq 'p_s009.nsbmd' }).Count -eq 1) 'manifest preserves Rusty Shield'

# Other runtime-traced verified mappings.
Assert (@($byId['equipment:12193'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_m193.nsbmd*' }).Count -eq 1) 'Alefgard helm p_m193 verified'
Assert (@($byId['equipment:13162'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_b162.nsbmd*' }).Count -eq 1) 'Dragon warrior armour p_b162 verified'
Assert (@($byId['equipment:16256'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_p256.nsbmd*' }).Count -eq 1) 'Dragon warrior trousers p_p256 verified'
$gloves = $byId['equipment:15286']
Assert (@($gloves.Resources | Where-Object { $_.Role -eq 'external-texture' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*p_g286.nsbtx*' }).Count -eq 1) 'Dragon warrior gloves p_g286.nsbtx verified texture'
Assert (@($gloves.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'inferred' -and $_.Evidence.Record -like '*member=d_g286.nsbmd*' }).Count -eq 1) 'Dragon warrior gloves menu model d_g286 inferred'
Assert (@($gloves.Metadata.SharedVisualAssets | Where-Object { $_.Member -eq 'p_g286.nsbtx' -and $_.Confidence -eq 'verified' }).Count -eq 1) 'Dragon warrior gloves shared-rig texture recorded'
$shoes = $byId['equipment:17120']
Assert (@($shoes.Resources | Where-Object { $_.Role -eq 'external-texture' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*p_r120.nsbtx*' }).Count -eq 1) 'Celestial shoes p_r120.nsbtx verified texture'
Assert (@($shoes.Metadata.SharedVisualAssets | Where-Object { $_.Member -eq 'p_r120.nsbtx' -and $_.Confidence -eq 'verified' }).Count -eq 1) 'Celestial shoes shared-rig texture recorded'

# Separate classes and many-to-many support.
$rootShared = @()
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'monster') {
        $rootShared += @($e.Relationships | Where-Object { $_.Type -eq 'other' -and $_.Confidence -eq 'ambiguous' })
    }
}
Assert ($rootShared.Count -eq 6) 'three shared visual asset links in both equipment and item sets (6 ambiguous relationship rows)'
Assert (@($byId['equipment:12193'].Relationships | Where-Object { $_.Type -eq 'other' -and $_.Confidence -eq 'ambiguous' }).Count -eq 2) 'Alefgard helm has two ambiguous shared hair assets'
Assert (@($byId['equipment:16256'].Relationships | Where-Object { $_.Type -eq 'other' -and $_.Confidence -eq 'ambiguous' }).Count -eq 1) 'Dragon warrior trousers has one ambiguous shared body asset'
$multiModel = 0
foreach ($e in $eq) { if (@($e.Relationships | Where-Object { $_.Type -eq 'model' }).Count -ge 2) { $multiModel++ } }
Assert ($multiModel -eq 562) "562 items have both field p_ and menu d_ model links, got $multiModel"
$rsResourceId = (@($rustySword.Resources | Where-Object { $_.Role -eq 'model' -and $_.Confidence -eq 'verified' }))[0].ResourceId
Assert (@($byId['item:20024'].Resources | Where-Object { $_.ResourceId -eq $rsResourceId -and $_.Role -eq 'model' }).Count -eq 1) 'one model resource linked from both equipment:20024 and item:20024'
Assert (@($byId['item:20024'].Relationships | Where-Object { $_.Type -eq 'equipment' -and $_.TargetEntityId -eq 'equipment:20024' -and $_.Confidence -eq 'verified' }).Count -eq 1) 'item entity links to equipment entity'

# Explicit unresolved records and coverage manifest.
$cov = $manifest.EquipmentItemCoverage
Assert (@($cov.Unresolved).Count -eq 480) '480 explicit unresolved equipment/item entity entries'
Assert ($cov.Equipment.UnresolvedCount -eq 246 -and $cov.Items.UnresolvedCount -eq 480) 'unresolved counts by set'
Assert ($cov.Equipment.IconLinked -eq 753 -and $cov.Equipment.IconMissing -eq 191) 'equipment icons 753 linked, 191 missing'
Assert ($cov.Items.IconLinked -eq 985 -and $cov.Items.IconMissing -eq 193) 'item icons 985 linked, 193 missing'
Assert ($cov.Equipment.SharedVisualAssetLinks -eq 152 -and $cov.Items.SharedVisualAssetLinks -eq 152) 'shared visual asset links 152 per set'
Assert ($cov.Items.Categories.tool.no_dedicated_model -eq 234) 'all 234 tools have no dedicated model'
Assert ($cov.Equipment.Categories.accessory.no_dedicated_model -eq 52) 'all 52 accessories have no dedicated model'
Assert (@($cov.TableNotes | Where-Object { $_ -like '*itemdt_b_es.nat names block holds 180 names for 183 entries*' }).Count -eq 1) 'itemdt_b_es names block note recorded'
$noModel = $byId['equipment:12170']
Assert ($noModel.Metadata.ModelAvailability -eq 'no-dedicated-model') 'helm 12170 no dedicated model'
Assert (@($noModel.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model: no own-number model member*' }).Count -eq 1) 'helm 12170 records no own-number model'
Assert (@($noModel.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'icon: no d_m170.spr*' }).Count -eq 1) 'helm 12170 records no icon'
Assert ($null -eq $noModel.Metadata.ItemIcon) 'helm 12170 ItemIcon null-unknown'
$bowTie = $byId['equipment:18011']
Assert ($bowTie.Metadata.Category -eq 'accessory' -and $bowTie.Metadata.ModelAvailability -eq 'no-dedicated-model') 'accessory 18011 has no dedicated model'
Assert ($bowTie.Metadata.ItemIcon -ne $null) 'accessory 18011 still has icon'
Assert ((@($bowTie.Names | Where-Object { $_.Language -eq 'fr' }))[0].Name -eq ('n' + [string][char]0x0153 + 'ud papillon')) 'French <oe> decoded to U+0153'
$key = $byId['item:22205']
Assert ((@($key.Names | Where-Object { $_.Language -eq 'en' }))[0].Name -eq ([string][char]0x2018 + 'Bonzer Boomeranging' + [string][char]0x2019)) 'English <6>/<9> decoded to curly single quotes'

# Gameplay values, weapon type and null-unknown convention.
$copper = $byId['equipment:20004']
Assert ($copper.Metadata.Category -eq 'weapon' -and $copper.Metadata.WeaponType -eq 'sword' -and $copper.Metadata.Attack -eq 7 -and $copper.Metadata.Price -eq 150) 'Copper Sword attack 7, price 150, sword'
Assert ($copper.Metadata.ModelAvailability -eq 'inferred' -and @($copper.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'inferred' }).Count -eq 2) 'Copper Sword field and menu models inferred'
$leather = $byId['equipment:13101']
Assert ($leather.Metadata.Category -eq 'body' -and $leather.Metadata.Defense -eq 6 -and $leather.Metadata.Price -eq 180 -and $null -eq $leather.Metadata.WeaponType) 'Leather armour defence 6, price 180, WeaponType null'
$herb = $byId['item:22000']
Assert ($herb.Metadata.Category -eq 'tool' -and $herb.Metadata.Price -eq 8 -and $null -eq $herb.Metadata.Attack -and $null -eq $herb.Metadata.Defense) 'Medicinal herb price 8, null Attack/Defense'
$rusty = $byId['equipment:20024']
Assert ($null -eq $rusty.Metadata.Price -and [int]$rusty.Metadata.PriceCode -eq 0) 'Rusty Sword has no shop price (Price null, PriceCode 0)'
$staff = $byId['equipment:20403']
Assert ($staff.Metadata.Category -eq 'weapon' -and $staff.Metadata.WeaponType -eq 'wand' -and $staff.Metadata.Attack -eq 3 -and $staff.Metadata.Price -eq 120) 'weapon kind mapping: oak staff 20403 is wand (staffs), attack 3, price 120'
Assert ($null -eq $rusty.Metadata.VocationCompatibility -and $null -eq $rusty.Metadata.CharacterRestrictions) 'VocationCompatibility and CharacterRestrictions null-unknown'
Assert ($null -eq $rusty.Metadata.RenderingSupport -and $null -eq $rusty.Metadata.ExportSupport) 'RenderingSupport and ExportSupport null'

Write-Output "PASS: $checks equipment/item semantic index checks on $IndexDir"
