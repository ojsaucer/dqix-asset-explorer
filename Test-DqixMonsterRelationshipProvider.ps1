<#
.SYNOPSIS
Synthetic monster relationship provider test (Wave 3 L1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixMonsterRelationshipProvider.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

# Contract types exist.
Assert (('MonsterRecord' -as [type]) -ne $null) 'MonsterRecord type missing'
Assert (('RelationshipEdge' -as [type]) -ne $null) 'RelationshipEdge type missing'
Assert (('ProviderResult' -as [type]) -ne $null) 'ProviderResult type missing'

# Build synthetic records
$records=@()
$r1=New-Object MonsterRecord
$r1.MonsterId='m1'; $r1.ModelStem='model_a'; $r1.ArchivePath='archive.gp2'
$r1.TextureIds=@('tex1','tex2'); $r1.CodeSymbol='sym1'; $r1.CodeAddress='0x100'
$r1.Repository='repo'; $r1.Commit='abc'; $r1.Region='USA'; $r1.Module='arm9'
$records+=$r1
$r2=New-Object MonsterRecord
$r2.MonsterId='m2'; $r2.ModelStem='model_b'; $r2.ArchivePath='archive.gp2'
$r2.TextureIds=@('tex1'); $r2.CodeSymbol='sym2'
$r2.Repository='repo'; $r2.Commit='abc'; $r2.Region='USA'; $r2.Module='arm9'
$records+=$r2
$r3=New-Object MonsterRecord
$r3.MonsterId='m3'; $r3.ModelStem='model_c'; $r3.MissingEvidence=$true
$records+=$r3
$r4=New-Object MonsterRecord
$r4.MonsterId='m4'; $r4.ModelStem='model_d'  # no archive
$records+=$r4

$list=New-Object 'System.Collections.Generic.List[MonsterRecord]'
foreach ($r in $records) { $list.Add($r) }
$result=[DqixMonsterRelationshipProvider]::Build($list)
Assert ($result.Records.Count -eq 4) 'record count'
Assert ($result.Edges.Count -eq 12) 'edge count expected 12'
# shared texture tex1 used by m1 and m2
Assert ($result.SharedTextures -contains 'tex1') 'shared texture not detected'
Assert ($result.SharedTextures.Count -eq 1) 'unexpected shared texture count'
# unresolved markers
Assert ($result.Unresolved -contains 'missing-evidence:m3') 'missing evidence not marked'
Assert ($result.Unresolved -contains 'no-archive:model_d') 'no-archive not marked'
Assert ($result.Unresolved.Count -eq 2) 'unexpected unresolved count'

# No game bytes: edge provenance only
foreach ($e in $result.Edges) {
    Assert (-not ($e.Provenance -match 'AAAA')) 'game bytes marker'
}

# Edge kinds present
$kinds=$result.Edges | ForEach-Object { $_.Kind.ToString() }
Assert ($kinds -contains 'Containment') 'no containment'
Assert ($kinds -contains 'TextureProvision') 'no texture provision'
Assert ($kinds -contains 'Reference') 'no reference'
Assert ($kinds -contains 'Loading') 'no loading'
Assert ($kinds -contains 'Observation') 'no observation'

# Shared texture handling: separate observation edges for each monster, not collapsed.
$sharedEdges = @($result.Edges | Where-Object { $_.Provenance -eq 'shared-texture' })
Assert ($sharedEdges.Count -eq 2) 'shared texture edges collapsed or missing'

# Redact private hashes
$hashList=New-Object 'System.Collections.Generic.List[string]'
$hashList.Add('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')
$hashList.Add('normal')
$red=[DqixMonsterRelationshipProvider]::RedactPrivateHashes($hashList)
Assert ($red[0] -eq '<hash>') 'hash not redacted'
Assert ($red[1] -eq 'normal') 'normal changed'

# BuildEdges method
$edges=[DqixMonsterRelationshipProvider]::BuildEdges($list)
Assert ($edges.Count -eq 12) 'BuildEdges count'
# DetectSharedTextures method
$shared=[DqixMonsterRelationshipProvider]::DetectSharedTextures($list)
Assert ($shared -contains 'tex1') 'DetectSharedTextures failed'
# ResolveContainerChain method
$chain=[DqixMonsterRelationshipProvider]::ResolveContainerChain($r1)
Assert ($chain.Count -eq 3) 'container chain count'

# PS module build + redaction
$tmp = Join-Path $env:TEMP ('dqix-monrel-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $inputPath = Join-Path $tmp 'records.json'
    $outputPath = Join-Path $tmp 'relationships.json'
    $records | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $inputPath -Encoding UTF8

    $hash64 = 'b'.PadRight(64,'b')
    # inject a private hash into a record field via JSON text replacement is not needed; test RedactString instead.
    $out = Invoke-DqixMonsterRelationshipBuild -InputPath $inputPath -OutputPath $outputPath
    Assert ($out.Records.Count -eq 4) 'ps record count'
    Assert ($out.Edges.Count -eq 12) 'ps edge count'
    Assert ($out.SharedTextures -contains 'tex1') 'ps shared texture'
    Assert ($out.Unresolved -contains 'missing-evidence:m3') 'ps unresolved marker'
    $raw = [IO.File]::ReadAllText($outputPath)
    Assert (-not ($raw -match 'Dragon Quest')) 'game bytes in output'
    Assert ([DqixMonsterRelationshipProvider]::RedactString($hash64) -eq '<hash>') 'RedactString failed'
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
    # Negative: nonexistent archive never Verified
    $badRec=New-Object MonsterRecord
    $badRec.MonsterId='bad'; $badRec.ModelStem='model_x'; $badRec.ArchivePath='nonexistent.gp2'
    $badRec.SourceVerified=$false
    $badList=New-Object 'System.Collections.Generic.List[MonsterRecord]'
    $badList.Add($badRec)
    $badResult=[DqixMonsterRelationshipProvider]::Build($badList)
    $containmentEdges=@($badResult.Edges | Where-Object { $_.Kind -eq [DqixMonsterEdgeKind]::Containment })
    foreach ($ce in $containmentEdges) {
        Assert ($ce.Uncertainty -ne [DqixMonsterEdgeUncertainty]::Verified) 'nonexistent archive classified Verified'
    }

    # Negative: same code address in different modules -> distinct identities
    $recA=New-Object MonsterRecord
    $recA.MonsterId='mA'; $recA.ModelStem='model_a'; $recA.ArchivePath='a.gp2'
    $recA.CodeSymbol='sym'; $recA.CodeAddress='0x100'; $recA.Module='arm9'
    $recA.SourceVerified=$false
    $recB=New-Object MonsterRecord
    $recB.MonsterId='mB'; $recB.ModelStem='model_b'; $recB.ArchivePath='b.gp2'
    $recB.CodeSymbol='sym'; $recB.CodeAddress='0x100'; $recB.Module='overlay1'
    $recB.SourceVerified=$false
    $modList=New-Object 'System.Collections.Generic.List[MonsterRecord]'
    $modList.Add($recA); $modList.Add($recB)
    $modResult=[DqixMonsterRelationshipProvider]::Build($modList)
    $codeEdges=@($modResult.Edges | Where-Object { $_.Kind -eq [DqixMonsterEdgeKind]::Reference })
    $froms=@($codeEdges | ForEach-Object { $_.From })
    Assert ($froms -contains 'code:arm9:sym') 'arm9 code node missing'
    Assert ($froms -contains 'code:overlay1:sym') 'overlay code node missing'

    Write-Host "PASS: $checks checks"
