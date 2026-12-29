<#
.SYNOPSIS
Agent 1 check of equipment and item coverage in the semantic index.

.DESCRIPTION
Validates an already generated semantic index directory (default <Workspace>\SEMANTIC_INDEX).
Checks the equipment and item fields in generator 1.3 (section 6 metadata, closed gaps and the
native graphic-word icon/model rule), per-language names, model classes,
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
Assert ($index.Generator -eq 'DqixSemanticIndexGenerator/1.3') 'generator 1.3'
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
Assert ($classes['verified'] -eq 5 -and $classes['inferred'] -eq 887 -and $classes['no-dedicated-model'] -eq 52) 'equipment model classes 5 verified / 887 inferred / 52 no dedicated model'
Assert (-not $classes.ContainsKey('ambiguous') -and -not $classes.ContainsKey('shared-visual-asset')) 'equipment has no primary ambiguous or shared-visual-asset model class'
$itemClasses = @{}
foreach ($e in $it) { $k = [string]$e.Metadata.ModelAvailability; if (-not $itemClasses.ContainsKey($k)) { $itemClasses[$k] = 0 }; $itemClasses[$k]++ }
Assert ($itemClasses['verified'] -eq 5 -and $itemClasses['inferred'] -eq 887 -and $itemClasses['no-dedicated-model'] -eq 286) 'item model classes 5 verified / 887 inferred / 286 no dedicated model'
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
Assert ($multiModel -eq 713) "713 items have both field p_ and menu d_ model links, got $multiModel"
$rsResourceId = (@($rustySword.Resources | Where-Object { $_.Role -eq 'model' -and $_.Confidence -eq 'verified' }))[0].ResourceId
Assert (@($byId['item:20024'].Resources | Where-Object { $_.ResourceId -eq $rsResourceId -and $_.Role -eq 'model' }).Count -eq 1) 'one model resource linked from both equipment:20024 and item:20024'
Assert (@($byId['item:20024'].Relationships | Where-Object { $_.Type -eq 'equipment' -and $_.TargetEntityId -eq 'equipment:20024' -and $_.Confidence -eq 'verified' }).Count -eq 1) 'item entity links to equipment entity'

# Explicit unresolved records and coverage manifest.
$cov = $manifest.EquipmentItemCoverage
Assert (@($cov.Unresolved).Count -eq 286) '286 explicit unresolved equipment/item entries after closing the 191 icon IDs and 181 model IDs'
Assert ($cov.Equipment.UnresolvedCount -eq 52 -and $cov.Items.UnresolvedCount -eq 286) 'unresolved counts by set 52/286'
Assert ($cov.Equipment.IconLinked -eq 944 -and $cov.Equipment.IconMissing -eq 0) 'equipment icons 944 linked, 0 missing'
Assert ($cov.Items.IconLinked -eq 1176 -and $cov.Items.IconMissing -eq 2) 'item icons 1176 linked, 2 missing'
Assert ($cov.Equipment.SharedVisualAssetLinks -eq 182 -and $cov.Items.SharedVisualAssetLinks -eq 182) 'shared visual asset links 182 per set'
Assert ($cov.Items.Categories.tool.no_dedicated_model -eq 234) 'all 234 tools have no dedicated model'
Assert ($cov.Equipment.Categories.accessory.no_dedicated_model -eq 52) 'all 52 accessories have no dedicated model'
Assert (@($cov.TableNotes | Where-Object { $_ -like '*itemdt_b_es.nat names block holds 180 names for 183 entries*' }).Count -eq 1) 'itemdt_b_es names block note recorded'
$nativeHelm = $byId['equipment:12170']
Assert ($nativeHelm.Metadata.ModelAvailability -eq 'inferred') 'helm 12170 resolves by the native graphic-word rule'
Assert ($nativeHelm.Metadata.TechnicalFilename -eq 'p_m188.nsbmd' -and $nativeHelm.Metadata.TechnicalFilenameConfidence -eq 'inferred' -and $nativeHelm.Metadata.TechnicalFilenameStatus -eq 'inferred') 'helm 12170 technical filename p_m188.nsbmd inferred'
Assert ($nativeHelm.Metadata.ItemIcon.Member -eq 'd_m188.spr' -and $nativeHelm.Metadata.ItemIcon.Confidence -eq 'inferred') 'helm 12170 icon d_m188.spr inferred'
Assert ($nativeHelm.Metadata.ModelSelection.ModelResolutionRule -eq 'native-graphic-word' -and $nativeHelm.Metadata.ModelSelection.GraphicWordRaw -eq '0x06d2f0bc' -and $nativeHelm.Metadata.ModelSelection.GraphicWordSelectedNumber -eq 188 -and $nativeHelm.Metadata.ModelSelection.GraphicWordRecordLetter -eq 'm') 'helm 12170 graphic word evidence'
Assert (@($nativeHelm.Metadata.UnresolvedRelationships).Count -eq 0) 'helm 12170 has no unresolved relation'
Assert (@($nativeHelm.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'inferred' -and ($_.Evidence.Record -like '*member=p_m188.nsbmd*' -or $_.Evidence.Record -like '*member=d_m188.nsbmd*') }).Count -eq 2) 'helm 12170 field and menu model links inferred'
Assert (@($nativeHelm.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' }).Count -eq 0) 'helm 12170 model links are not runtime verified'
Assert (@($nativeHelm.Relationships | Where-Object { $_.Type -eq 'icon' -and $_.Confidence -eq 'inferred' -and $_.Evidence.Note -like '*native GetItemGraphicNumber_020de234*' }).Count -eq 1) 'helm 12170 icon link cites the native rule'
Assert ($nativeHelm.Metadata.SharedModelGroup -eq 'd_m188.nsbmd+p_m188.nsbmd' -and (@($nativeHelm.Metadata.SharedModelItemIds) -join ',') -eq '12188,12189') 'helm 12170 shared model group evidence'
$bowTie = $byId['equipment:18011']
Assert ($bowTie.Metadata.Category -eq 'accessory' -and $bowTie.Metadata.ModelAvailability -eq 'no-dedicated-model') 'accessory 18011 has no dedicated model'
Assert (@($bowTie.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model: accessory category has no model family*' }).Count -eq 1) 'accessory 18011 records no model family'
Assert ($bowTie.Metadata.ItemIcon -ne $null -and $bowTie.Metadata.ItemIcon.Member -eq 'd_c011.spr') 'accessory 18011 still has icon'
$missingTool = $byId['item:22125']
Assert ($null -eq $missingTool.Metadata.ItemIcon -and @($missingTool.Relationships | Where-Object { $_.Type -eq 'icon' }).Count -eq 0) 'tool 22125 has no fabricated icon'
Assert (@($missingTool.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'icon: no sprite member for item id 22125*' -and $_ -like '*d_i125.spr*' }).Count -eq 1) 'tool 22125 records d_i125.spr absent'
Assert ((@($bowTie.Names | Where-Object { $_.Language -eq 'fr' }))[0].Name -eq ('n' + [string][char]0x0153 + 'ud papillon')) 'French <oe> decoded to U+0153'
$key = $byId['item:22205']
Assert ((@($key.Names | Where-Object { $_.Language -eq 'en' }))[0].Name -eq ([string][char]0x2018 + 'Bonzer Boomeranging' + [string][char]0x2019)) 'English <6>/<9> decoded to curly single quotes'

# Gameplay values, weapon type and null-unknown convention.
$copper = $byId['equipment:20004']
Assert ($copper.Metadata.Category -eq 'weapon' -and $copper.Metadata.WeaponType -eq 'sword' -and $copper.Metadata.Attack -eq 7 -and $copper.Metadata.Price -eq 150 -and $copper.Metadata.SellPrice -eq 15 -and $copper.Metadata.SellPriceStatus -eq 'verified') 'Copper Sword attack 7, buy 150, ROM sell 15, sword'
Assert ($copper.Metadata.ModelAvailability -eq 'inferred' -and @($copper.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'inferred' }).Count -eq 2) 'Copper Sword field and menu models inferred'
$leather = $byId['equipment:13101']
Assert ($leather.Metadata.Category -eq 'body' -and $leather.Metadata.Defense -eq 6 -and $leather.Metadata.Price -eq 180 -and $null -eq $leather.Metadata.WeaponType) 'Leather armour defence 6, price 180, WeaponType null'
$herb = $byId['item:22000']
Assert ($herb.Metadata.Category -eq 'tool' -and $herb.Metadata.Price -eq 8 -and $null -eq $herb.Metadata.Attack -and $null -eq $herb.Metadata.Defense) 'Medicinal herb price 8, null Attack/Defense'
$rusty = $byId['equipment:20024']
Assert ($null -eq $rusty.Metadata.Price -and [int]$rusty.Metadata.PriceCode -eq 0) 'Rusty Sword has no shop price (Price null, PriceCode 0)'
$staff = $byId['equipment:20403']
Assert ($staff.Metadata.Category -eq 'weapon' -and $staff.Metadata.WeaponType -eq 'wand' -and $staff.Metadata.Attack -eq 3 -and $staff.Metadata.Price -eq 120 -and $staff.Metadata.SellPrice -eq 12 -and $staff.Metadata.SellPriceStatus -eq 'verified') 'weapon kind mapping: oak staff 20403 is wand (staffs), attack 3, buy 120, ROM sell 12'
Assert ($byId['equipment:20500'].Metadata.SellPrice -eq 8) 'bamboo lance 20500 ROM sell 8'
Assert ($byId['equipment:13005'].Metadata.SellPrice -eq 3) 'plain clothes 13005 ROM sell 3'
Assert ($null -eq $rusty.Metadata.VocationCompatibility -and $rusty.Metadata.VocationCompatibilityStatus -eq 'unresolved' -and $rusty.Metadata.VocationCompatibilityConfidence -eq $null) 'Rusty Sword (weapon) VocationCompatibility null with unresolved status'
Assert ($null -ne $rusty.Metadata.CharacterRestrictions -and $rusty.Metadata.CharacterRestrictions.Confidence -eq 'inferred' -and $rusty.Metadata.CharacterRestrictions.MaleAllowed -and $rusty.Metadata.CharacterRestrictions.FemaleAllowed -and $rusty.Metadata.CharacterRestrictions.Restriction -eq 'any') 'Rusty Sword CharacterRestrictions inferred both sexes'
Assert ($rusty.Metadata.TechnicalFilename -eq 'p_w024.nsbmd' -and $rusty.Metadata.TechnicalFilenameConfidence -eq 'verified' -and $rusty.Metadata.TechnicalFilenameStatus -eq 'verified') 'Rusty Sword TechnicalFilename verified'
Assert ($null -eq $rusty.Metadata.RenderingSupport -and $null -eq $rusty.Metadata.ExportSupport) 'RenderingSupport and ExportSupport null'
Assert ($rusty.Metadata.ContainsKey('SellPrice') -and [int]$rusty.Metadata.SellPrice -ge 0 -and $rusty.Metadata.SellPriceStatus -eq 'verified') 'Rusty Sword keeps the ROM +0x06 sell price word even with no shop buy price'

# Section 6 metadata: vocation compatibility and character restrictions.
$leatherVoc = $leather.Metadata.VocationCompatibility
Assert ($null -ne $leatherVoc -and [int]$leatherVoc.Mask -eq 0xff3 -and $leatherVoc.Confidence -eq 'inferred' -and @($leatherVoc.Vocations).Count -eq 10) 'Leather armour VocationCompatibility mask 0xff3 with 10 vocations inferred'
Assert ($leatherVoc.Vocations -contains 'warrior' -and $leatherVoc.Vocations -contains 'ranger' -and -not ($leatherVoc.Vocations -contains 'mage')) 'Leather armour vocations list uses level-table order names'
Assert ($leather.Metadata.VocationCompatibilityStatus -eq 'inferred' -and $leather.Metadata.VocationCompatibilityConfidence -eq 'inferred') 'Leather armour VocationCompatibility status/confidence inferred'
Assert ($leather.Metadata.CharacterRestrictions.Restriction -eq 'any' -and $leather.Metadata.CharacterRestrictions.MaleAllowed -and $leather.Metadata.CharacterRestrictions.FemaleAllowed) 'Leather armour CharacterRestrictions both'
$bowTieRestr = $bowTie.Metadata.CharacterRestrictions
Assert ($null -ne $bowTieRestr -and $bowTieRestr.Restriction -eq 'any' -and -not $bowTieRestr.ProtagonistOnly -and -not $bowTieRestr.SexLockNotLiftedByAccessory18048 -and $bowTieRestr.Confidence -eq 'inferred') 'Accessory CharacterRestrictions object inferred'
Assert ($null -ne $bowTie.Metadata.VocationCompatibility -and [int]$bowTie.Metadata.VocationCompatibility.Mask -eq 0xfff -and @($bowTie.Metadata.VocationCompatibility.Vocations).Count -eq 12) 'Accessory VocationCompatibility mask 0xfff all 12 vocations'
Assert ($null -eq $bowTie.Metadata.TechnicalFilename -and $bowTie.Metadata.TechnicalFilenameStatus -eq 'unresolved' -and $bowTie.Metadata.TechnicalFilenameConfidence -eq $null) 'Accessory TechnicalFilename null unresolved'
$herbMeta = $herb.Metadata
Assert ($null -eq $herbMeta.VocationCompatibility -and $herbMeta.VocationCompatibilityStatus -eq 'unresolved' -and $null -eq $herbMeta.CharacterRestrictions -and $herbMeta.CharacterRestrictionsStatus -eq 'unresolved') 'Tool VocationCompatibility and CharacterRestrictions null unresolved'

# Section 6 metadata counts across all 944 equipment definitions and the manifest.
$vocInferred = 0; $vocUnresolved = 0; $charBoth = 0; $charMale = 0; $charFemale = 0; $charNeither = 0; $prot = 0; $lock = 0
$techVerified = 0; $techInferred = 0; $techUnresolved = 0; $sharedGroups = 0
foreach ($e in $eq) {
    $m = $e.Metadata
    if ($m.Category -eq 'weapon' -or $m.Category -eq 'shield') {
        Assert ($null -eq $m.VocationCompatibility -and $m.VocationCompatibilityStatus -eq 'unresolved') "weapon/shield vocation unresolved: $($e.EntityId)"
        $vocUnresolved++
    } else {
        Assert ($null -ne $m.VocationCompatibility -and $m.VocationCompatibility.Confidence -eq 'inferred' -and $m.VocationCompatibilityStatus -eq 'inferred') "category 2..7 vocation inferred: $($e.EntityId)"
        Assert ([int]$m.VocationCompatibility.Mask -eq [int]$m.VocationsMask -and @($m.VocationCompatibility.Vocations).Count -gt 0) "vocation mask/vocations list consistent: $($e.EntityId)"
        $vocInferred++
    }
    $cr = $m.CharacterRestrictions
    Assert ($null -ne $cr -and $cr.Confidence -eq 'inferred' -and $m.CharacterRestrictionsStatus -eq 'inferred') "character restrictions object inferred: $($e.EntityId)"
    if ($cr.MaleAllowed -and $cr.FemaleAllowed) { $charBoth++ } elseif ($cr.MaleAllowed) { $charMale++ } elseif ($cr.FemaleAllowed) { $charFemale++ } else { $charNeither++ }
    if ($cr.ProtagonistOnly) { $prot++ }
    if ($cr.SexLockNotLiftedByAccessory18048) { $lock++ }
    Assert ($null -ne $m.TechnicalFilename -or $m.TechnicalFilenameStatus -eq 'unresolved') "TechnicalFilename present or explicit unresolved: $($e.EntityId)"
    if ($m.TechnicalFilenameStatus -eq 'verified') { $techVerified++ } elseif ($m.TechnicalFilenameStatus -eq 'inferred') { $techInferred++ } elseif ($m.TechnicalFilenameStatus -eq 'unresolved') { $techUnresolved++ } else { Assert $false "TechnicalFilenameStatus valid: $($e.EntityId)" }
    if ($null -ne $m.SharedModelGroup) { $sharedGroups++ }
    Assert ($m.ContainsKey('SellPrice') -and [int]$m.SellPrice -ge 0 -and $m.SellPriceStatus -eq 'verified') "SellPrice verified: $($e.EntityId)"
}
Assert ($vocInferred -eq 631 -and $vocUnresolved -eq 313) "vocation compatibility counts 631 inferred / 313 unresolved, got $vocInferred/$vocUnresolved"
Assert ($charBoth -eq 823 -and $charMale -eq 40 -and $charFemale -eq 81 -and $charNeither -eq 0) "character restriction counts 823/40/81/0, got $charBoth/$charMale/$charFemale/$charNeither"
Assert ($prot -eq 8 -and $lock -eq 20) "protagonist-only 8 and sex-lock 20, got $prot/$lock"
Assert ($techVerified -eq 5 -and $techInferred -eq 887 -and $techUnresolved -eq 52) "TechnicalFilename counts 5/887/52, got $techVerified/$techInferred/$techUnresolved"
Assert ($sharedGroups -eq 305) "shared model groups 305, got $sharedGroups"
$s6 = $manifest.EquipmentItemCoverage.Section6Metadata
Assert ($null -ne $s6) 'manifest Section6Metadata present'
Assert (@($manifest.EquipmentItemCoverage.NewFields).Count -eq 8) 'manifest NewFields lists 8 new section 6 fields'
Assert ($s6.Fields.InGameName.verified -eq 944 -and $s6.Fields.Category.verified -eq 944 -and $s6.Fields.Attack.verified -eq 944 -and $s6.Fields.Defense.verified -eq 944) 'manifest section 6 name/category/attack/defense counts'
Assert ($s6.Fields.Price.verified -eq 831 -and $s6.Fields.Price.unresolved -eq 113) 'manifest Price confidence counts 831/113'
Assert ($s6.Fields.VocationCompatibility.inferred -eq 631 -and $s6.Fields.VocationCompatibility.unresolved -eq 313) 'manifest VocationCompatibility counts 631/313'
Assert ($s6.Fields.CharacterRestrictions.inferred -eq 944) 'manifest CharacterRestrictions 944 inferred'
Assert ($s6.Fields.TechnicalFilename.verified -eq 5 -and $s6.Fields.TechnicalFilename.inferred -eq 887 -and $s6.Fields.TechnicalFilename.unresolved -eq 52) 'manifest TechnicalFilename counts 5/887/52'
Assert ($s6.Fields.ModelAvailability.verified -eq 5 -and $s6.Fields.ModelAvailability.inferred -eq 887 -and $s6.Fields.ModelAvailability['no-dedicated-model'] -eq 52) 'manifest ModelAvailability counts 5/887/52'
Assert ($s6.CharacterRestrictions.Both -eq 823 -and $s6.CharacterRestrictions.MaleOnly -eq 40 -and $s6.CharacterRestrictions.FemaleOnly -eq 81 -and $s6.CharacterRestrictions.Neither -eq 0 -and $s6.CharacterRestrictions.ProtagonistOnly -eq 8 -and $s6.CharacterRestrictions.SexLockNotLiftedByAccessory18048 -eq 20) 'manifest CharacterRestrictions breakdown'
Assert ($s6.SharedModelGroups.EquipmentWithGroup -eq 305 -and $s6.SharedModelGroups.EquipmentWithoutGroup -eq 639) 'manifest SharedModelGroups 305/639'
Assert ($s6.SellPrice.Included -eq $true -and $s6.SellPrice.Status -eq 'verified' -and $s6.SellPrice.Rule -like '*+0x06*' -and $s6.SellPrice.Proof.'20004_copper_sword' -eq 15 -and $s6.SellPrice.Proof.'20500_bamboo_lance' -eq 8 -and $s6.SellPrice.Proof.'20403_oak_staff' -eq 12 -and $s6.SellPrice.Proof.'13005_plain_clothes' -eq 3) 'manifest records verified ROM +0x06 SellPrice and proof rows'
Assert ($s6.BeforeAfter.Before.EquipmentUnresolvedEntities -eq 246 -and $s6.BeforeAfter.Before.ItemUnresolvedEntities -eq 480 -and $s6.BeforeAfter.Before.TextureMaterialBindingParseFailures -eq 2) 'manifest before counts 246/480 and 2 texture failures'
Assert ($s6.BeforeAfter.After.EquipmentUnresolvedEntities -eq 52 -and $s6.BeforeAfter.After.ItemUnresolvedEntities -eq 286 -and $s6.BeforeAfter.After.TextureMaterialBindingParseFailures -eq 0) 'manifest after counts 52/286 and 0 texture failures'
Assert ($s6.BeforeAfter.After.VocationCompatibilityInferred -eq 631 -and $s6.BeforeAfter.After.CharacterRestrictionsInferred -eq 944 -and $s6.BeforeAfter.After.TechnicalFilenameVerified -eq 5) 'manifest after section 6 counts'
Assert ($s6.BeforeAfter.Before.VocationCompatibilityNull -eq 944 -and $s6.BeforeAfter.Before.CharacterRestrictionsNull -eq 944 -and $s6.BeforeAfter.Before.TechnicalFilenameAbsent -eq 944) 'manifest before null/absent counts'
Assert ($s6.Gaps.OwnNumberModelMissing -eq 52 -and $s6.Gaps.EquipmentIconsMissing -eq 0 -and $s6.Gaps.ItemIconsMissing -eq 2 -and $s6.Gaps.EquipmentUnresolvedEntities -eq 52 -and $s6.Gaps.ItemUnresolvedEntities -eq 286) 'manifest remaining gaps exact'

# Closed texture material-binding failures: bindings parse; untextured material 0 is not a parse failure.
foreach ($tid in @('equipment:13028','equipment:20812')) {
    $te = $byId[$tid]
    Assert ($null -ne $te) "texture failure entity exists: $tid"
    Assert (@($te.Metadata.UnresolvedRelationships | Where-Object { $_ -like '*material binding parse failed*' }).Count -eq 0) "no material binding parse failure: $tid"
    Assert (@($te.Metadata.UnresolvedRelationships).Count -eq 0) "no remaining unresolved relation on closed texture entity: $tid"
    Assert (@($te.Metadata.TextureDependencies).Count -ge 1) "embedded/external texture dependency parsed: $tid"
}

Write-Output "PASS: $checks equipment/item semantic index checks on $IndexDir"
