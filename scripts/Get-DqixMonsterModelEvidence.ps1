<#
.SYNOPSIS
Resolves the Bestiary monster-model chain from unchanged USA overlay-14 bytes.
.DESCRIPTION
Decodes overlay 14 through the pinned BLZ image mapping, extracts the
monster-model filename format and archive selectors, then verifies the
data/pack_lv5/enemy.gp2 GPC2 member list and the .mon -> NARC -> nested
BMD0/BCA0 structure. Writes only a small JSON evidence report; no original
binary is modified and no monster-id -> model-name table bytes are claimed.
Pinned to decomp-matching bde5d45becd39067f75b57466d9560b5826e0769 for the
MonsterDefinition/Overlay-14 naming; all hashes below are local USA bytes.
#>
[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$UnpackedDirectory,
    [string]$Gp2RelativePath = 'data\data\pack_lv5\enemy.gp2',
    [string]$OutputPath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if($UnpackedDirectory -and !$RomRoot){$RomRoot=$UnpackedDirectory}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'dqix-monster-model-evidence.json')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$unpacked = (Resolve-Path -LiteralPath $RomRoot).Path.TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Monster-model evidence output must be a fresh file.' }
if ($output.StartsWith($unpacked+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Monster-model evidence output cannot be inside the unpacked original inputs.'
}
if (!('DqixOverlayEvidence' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixOverlayEvidence.cs" }
if (!('DqixAssetContainers' -as [type])) { Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs") }

function Resolve-DqixMonsterModel {
    <#
    .SYNOPSIS
    Maps a Bestiary modelName to its verified archive path.
    .DESCRIPTION
    Pure filename construction from the overlay-14 '%s.mon' format and the
    verified data/pack_lv5/enemy.gp2 selector. No numeric monster id is
    accepted or mapped; pass -GpcBytes with the local enemy.gp2 bytes to
    verify the member exists instead of trusting the name.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$ModelName,
        [byte[]]$GpcBytes
    )
    if ($ModelName -notmatch '^[A-Za-z0-9_]+$') { throw 'ModelName must be ASCII alphanumerics/underscore (observed .mon stem charset).' }
    $member = "$ModelName.mon"
    $source = "data/pack_lv5/enemy.gp2 > $member"
    $exists = $null
    if ($GpcBytes -ne $null) {
        $archive = [DqixGpcVerifier]::Read($GpcBytes)
        $exists = @($archive.Members | Where-Object { $_.Name -ceq $member }).Count -eq 1
    }
    return [pscustomobject]@{ ModelName=$ModelName; Member=$member; Source=$source; MemberVerified=$exists }
}

$tablePath = "$unpacked\y9.bin"
$tableHash = (Get-FileHash -LiteralPath $tablePath -Algorithm SHA256).Hash
$table = [IO.File]::ReadAllBytes($tablePath)
if ($table.Length % 32 -ne 0) { throw 'Runtime overlay table has an incomplete record.' }
$record = -1
for ($p=0; $p -le $table.Length-32; $p+=32) {
    if ([BitConverter]::ToUInt32($table,$p) -eq 14) {
        if ($record -ge 0) { throw 'Runtime overlay 14 is duplicated.' }
        $record = $p
    }
}
if ($record -lt 0) { throw 'Runtime overlay 14 is missing.' }
$origin = [BitConverter]::ToUInt32($table,$record+4)
$size = [BitConverter]::ToUInt32($table,$record+8)
$packed = [BitConverter]::ToUInt32($table,$record+28)
if ($origin -ne 0x021842A0 -or $size -ne 21856 -or ($packed -shr 24) -ne 1) {
    throw 'Overlay 14 does not match the pinned USA runtime image mapping.'
}
$overlayPath = "$unpacked\overlay\overlay_0014.bin"
$overlaySourceHash = (Get-FileHash -LiteralPath $overlayPath -Algorithm SHA256).Hash
$overlayBytes = [IO.File]::ReadAllBytes($overlayPath)
if (($packed -band 0xFFFFFF) -ne $overlayBytes.Length) { throw 'Overlay 14 stored length differs from its runtime table entry.' }
$image = [DqixOverlayEvidence]::DecodeBlz($overlayBytes,$size)
$sha = [Security.Cryptography.SHA256]::Create()
try { $decodedHash = [BitConverter]::ToString($sha.ComputeHash($image)).Replace('-','').ToLowerInvariant() }
finally { $sha.Dispose() }

# Bounded ASCII scan: NUL-terminated printable runs of length >= 4.
$found = [Collections.Generic.List[object]]::new()
$i = 0
while ($i -lt $image.Length) {
    if ($image[$i] -ge 32 -and $image[$i] -le 126) {
        $j = $i
        while ($j -lt $image.Length -and $image[$j] -ge 32 -and $image[$j] -le 126) { $j++ }
        $length = $j - $i
        if ($j -lt $image.Length -and $image[$j] -eq 0 -and $length -ge 4) {
            $found.Add([pscustomobject]@{ Offset=$i; Length=$length; Value=[Text.Encoding]::ASCII.GetString($image,$i,$length) }) | Out-Null
        }
        $i = $j + 1
    } else { $i++ }
}
$roles = @{
    '%s.mon' = 'Monster filename format (modelName substitution)'
    'data/pack_lv5/enemy.gp2' = 'Monster model GP2 archive selector'
    '.cchr' = 'Character archive member kind (Object3D CCHR branch)'
    '.cmot' = 'Motion archive member kind (Object3D CMOT branch)'
}
$strings = [Collections.Generic.List[object]]::new()
foreach ($entry in $found) {
    $role = $null
    if ($roles.ContainsKey($entry.Value)) { $role = $roles[$entry.Value] }
    elseif ($entry.Value -like 'data/*') { $role = 'Bestiary companion archive selector' }
    if ($role -eq $null) { continue }
    $strings.Add([pscustomobject]@{
        Address=('0x{0:X8}' -f ($origin+$entry.Offset)); ImageOffset=$entry.Offset
        ObservedBytes=($entry.Length+1); Role=$role; Value=$entry.Value
    })
}
foreach ($key in $roles.Keys) {
    if (@($strings | Where-Object { $_.Value -ceq $key }).Count -ne 1) { throw "Overlay-14 chain string missing or duplicated: $key" }
}

$gp2Path = Join-Path $unpacked $Gp2RelativePath
$gp2FileHash = (Get-FileHash -LiteralPath $gp2Path -Algorithm SHA256).Hash
$gp2Bytes = [IO.File]::ReadAllBytes($gp2Path)
$gp2 = [DqixGpcVerifier]::Read($gp2Bytes)
if ($gp2.Signature -cne 'GPC2') { throw 'Monster model archive is not GPC2.' }
$nonMon = @($gp2.Members | Where-Object { $_.Name -notlike '*.mon' }).Count
if ($nonMon -ne 0) { throw 'Monster model archive holds non-.mon members.' }

# Structural pass over every .mon member: outer NARC must parse; at least one
# nested layer must expose the BMD0 model and one BCA0 clip. Per-member detail
# is aggregated only; no monster-id mapping is claimed.
$withModel = 0; $withClip = 0
$outerSizes = @{}
foreach ($member in $gp2.Members) {
    $outer = [DqixAssetContainers]::ReadNarc($member.Data)
    $count = $outer.Count
    if (!$outerSizes.ContainsKey($count)) { $outerSizes[$count] = 0 }
    $outerSizes[$count]++
    $sawModel = $false; $sawClip = $false
    foreach ($part in $outer) {
        $payload = $part.Data
        if ($payload.Length -ge 4 -and $payload[0] -eq 0x10) {
            try { $payload = [DqixAssetContainers]::DecodeLz10($payload) } catch { $payload = $null }
        }
        if ($payload -eq $null -or $payload.Length -lt 4) { continue }
        $signature = [Text.Encoding]::ASCII.GetString($payload,0,4)
        if ($signature -ceq 'BMD0') { $sawModel = $true }
        if ($signature -ceq 'BCA0') { $sawClip = $true }
        if ($signature -ceq 'NARC') {
            try { $inner = [DqixAssetContainers]::ReadNarc($payload) } catch { $inner = $null }
            if ($inner -ne $null) {
                foreach ($piece in $inner) {
                    $deep = $piece.Data
                    if ($deep.Length -ge 4 -and $deep[0] -eq 0x10) {
                        try { $deep = [DqixAssetContainers]::DecodeLz10($deep) } catch { $deep = $null }
                    }
                    if ($deep -eq $null -or $deep.Length -lt 4) { continue }
                    $innerSignature = [Text.Encoding]::ASCII.GetString($deep,0,4)
                    if ($innerSignature -ceq 'BMD0') { $sawModel = $true }
                    if ($innerSignature -ceq 'BCA0') { $sawClip = $true }
                }
            }
        }
    }
    if ($sawModel) { $withModel++ }
    if ($sawClip) { $withClip++ }
}
if ($withModel -ne $gp2.Members.Count -or $withClip -ne $gp2.Members.Count) {
    throw 'Not every .mon member exposes a nested BMD0 model and BCA0 clip.'
}
$samples = @($gp2.Members | ForEach-Object { $_.Name } | Sort-Object | Select-Object -First 5)

if ((Get-FileHash -LiteralPath $overlayPath -Algorithm SHA256).Hash -cne $overlaySourceHash) {
    throw 'Original overlay 14 changed during monster-model evidence extraction.'
}
if ((Get-FileHash -LiteralPath $gp2Path -Algorithm SHA256).Hash -cne $gp2FileHash) {
    throw 'Original enemy.gp2 changed during monster-model evidence extraction.'
}
if ((Get-FileHash -LiteralPath $tablePath -Algorithm SHA256).Hash -cne $tableHash) {
    throw 'Original runtime overlay table changed during monster-model evidence extraction.'
}

$report = [ordered]@{
    SchemaVersion=1; DecompBranch='decomp-matching'
    DecompCommit='bde5d45becd39067f75b57466d9560b5826e0769'
    RuntimeTableSHA256=$tableHash
    Overlay14=[ordered]@{
        Id=14; Path=$overlayPath; SourceSHA256=$overlaySourceHash; DecodedSHA256=$decodedHash
        Origin=('0x{0:X8}' -f $origin); InitializedBytes=$size; StoredBytes=$overlayBytes.Length
        RuntimeFileId=[BitConverter]::ToUInt32($table,$record+24)
    }
    ResolvedStrings=@($strings.ToArray())
    MonsterArchive=[ordered]@{
        RelativePath='data/pack_lv5/enemy.gp2'; FullPath=$gp2Path
        SourceSHA256=$gp2FileHash; Bytes=$gp2Bytes.Length; Signature=$gp2.Signature
        MemberCount=$gp2.Members.Count; AllMembersMon=($nonMon -eq 0)
        UnreferencedPayloadBytes=$gp2.UnreferencedPayloadBytes
    }
    MonsterStructure=[ordered]@{
        MembersWithNestedBMD0=$withModel; MembersWithNestedBCA0=$withClip
        OuterNarcMemberCounts=@($outerSizes.GetEnumerator() | ForEach-Object { "$($_.Key):$($_.Value)" } | Sort-Object)
        Layering='.mon decodes to NARC { script/header block, LZ10(nested NARC: BMD0 model + BCA0 clips) [, ...] }'
        SampleMembers=@($samples)
    }
    ResolverContract=[ordered]@{
        FilenameFormat='%s.mon'; ArchiveSelector='data/pack_lv5/enemy.gp2'
        Resolve=('data/pack_lv5/enemy.gp2 > <modelName>.mon')
        Accepts='ASCII alphanumerics/underscore .mon stem only; numeric monster ids are not mapped'
    }
    DecompContract=[ordered]@{
        Header='include/Resource/MonsterDefinition.h:7-20,43-50'
        RecordFields='name, modelName, localizedText (USA/EUR)'
        TableLayout='Header0206f0f8 + records + string pool'
        Relocate='RelocateThreeFields_0206ef48'
        LoaderChain='Overlay 14 modelName -> GP2 archive -> NARC -> Object3D::LoadFromCCHROrCMOTArchive'
        LocallyVerified=$false
        LocalStatus='Table/relocate bytes not located in local ARM9; record shape and chain roles are decomp-derived. Overlay-14 format strings, the enemy.gp2 selector and the .mon>NARC>BMD0/BCA0 structure above are locally verified.'
        SourceReferences=@(
            'include/Resource/MonsterDefinition.h:7-20,43-50'
            'src/Combat/Main/ExtractFileFromGP2.cpp:27-49 (matched GP2 inner-file helper, same pin)'
        )
    }
    Limitations=@(
        'No monster-id -> modelName mapping is recorded; numeric ids are never inferred.'
        '.cchr/.cmot roles follow the decomp Object3D branch names; locally the nested layers carry BMD0/BCA0 signatures.'
        'Same-container BMD0/BCA0 pairing is membership evidence, not certified game-time assignment.'
    )
    PublicPublicationAuthorized=$false; PublicationPerformed=$false
}
[IO.Directory]::CreateDirectory((Split-Path -Parent $output)) | Out-Null
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $output -Encoding UTF8
Write-Host "Resolved $($strings.Count) overlay-14 strings and verified $($gp2.Members.Count) .mon members without modifying original binaries."
