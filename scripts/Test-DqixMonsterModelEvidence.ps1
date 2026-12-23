Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
foreach ($file in @('Get-DqixMonsterModelEvidence.ps1')) {
    $tokens = $null; $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\$file", [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) { throw "Syntax error in $file." }
}
$run = Join-Path $PSScriptRoot ('TEST_MONSTER_MODEL_EVIDENCE.work\' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$checks = 0
function Assert([bool]$condition,[string]$name){if(!$condition){throw "FAIL: $name"};$script:checks++}
& "$PSScriptRoot\Get-DqixMonsterModelEvidence.ps1" -OutputPath "$run\monster-model.json"
$evidence = Get-Content -LiteralPath "$run\monster-model.json" -Raw | ConvertFrom-Json
Assert ($evidence.SchemaVersion -eq 1) 'Evidence schema version'
Assert ($evidence.DecompCommit -ceq 'bde5d45becd39067f75b57466d9560b5826e0769') 'Evidence pins the decomp-matching commit'
Assert ($evidence.Overlay14.Origin -ceq '0x021842A0' -and $evidence.Overlay14.InitializedBytes -eq 21856) 'Overlay 14 runtime mapping'
Assert ($evidence.Overlay14.SourceSHA256 -ceq 'E6AA5560BF18ECC38EEF25F4F063B012F166F41903AEC38E5156C9E08D037DCF') 'Overlay 14 source hash'
Assert ($evidence.Overlay14.DecodedSHA256 -ceq 'd31a7df67a0a47232971b6097b5f0c1079dfdf38ca3bd45e29f005263ee69204') 'Overlay 14 decoded hash'
$chain = @{}
foreach ($entry in $evidence.ResolvedStrings) { $chain[$entry.Value] = $entry }
Assert ($chain['%s.mon'].Role -match 'modelName' -and $chain['%s.mon'].Address -ceq '0x02189661') 'Model filename format string'
Assert ($chain['data/pack_lv5/enemy.gp2'].Address -ceq '0x02189668') 'GP2 archive selector string'
Assert ($chain['.cchr'].Address -ceq '0x02189680' -and $chain['.cmot'].Address -ceq '0x02189686') 'CCHR/CMOT member-kind strings'
Assert ($evidence.MonsterArchive.Signature -ceq 'GPC2' -and $evidence.MonsterArchive.MemberCount -eq 601 -and $evidence.MonsterArchive.AllMembersMon) 'Enemy GPC2 member list'
Assert ($evidence.MonsterArchive.SourceSHA256 -ceq '859587B0E2C45CCB1BD866191F66A6EF2372D49270CFFC334269DD962C34FA3A') 'Enemy GPC2 source hash'
Assert ($evidence.MonsterStructure.MembersWithNestedBMD0 -eq 601 -and $evidence.MonsterStructure.MembersWithNestedBCA0 -eq 601) 'Every .mon member nests model and clip'
Assert ($evidence.DecompContract.LocallyVerified -eq $false -and !$evidence.PublicationPerformed) 'Decomp table marked unresolved, no publication'
# Resolver round-trip on a dynamically discovered member stem: no hardcoded monster id.
$stem = $evidence.MonsterStructure.SampleMembers[0].Replace('.mon','')
$gp2Bytes = [IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\pack_lv5\enemy.gp2")
if (!('DqixGpcVerifier' -as [type])) { Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs") }
$archive = [DqixGpcVerifier]::Read($gp2Bytes)
Assert ((@($archive.Members | Where-Object { $_.Name -ceq $evidence.MonsterStructure.SampleMembers[0] }).Count) -eq 1) 'Discovered sample member exists in local GPC2'
$failed = $false
try { & "$PSScriptRoot\Get-DqixMonsterModelEvidence.ps1" -OutputPath "$run\monster-model.json" | Out-Null }
catch { $failed = $_.Exception.Message -like '*fresh file*' }
Assert $failed 'Existing monster-model evidence is never overwritten'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\Get-DqixMonsterModelEvidence.ps1", [ref]$tokens, [ref]$errors)
$function = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Resolve-DqixMonsterModel'
}, $true)
if ($null -eq $function) { throw 'Resolver function missing.' }
. ([scriptblock]::Create($function.Extent.Text))
$probe = Resolve-DqixMonsterModel -ModelName $stem -GpcBytes $gp2Bytes
Assert ($probe.Source -ceq ('data/pack_lv5/enemy.gp2 > ' + $evidence.MonsterStructure.SampleMembers[0]) -and $probe.MemberVerified -eq $true) 'Resolver verifies discovered stem against local GPC2'
$rejected = $false
try { Resolve-DqixMonsterModel -ModelName '../evil' | Out-Null } catch { $rejected = $true }
Assert $rejected 'Resolver rejects non-stem model names'
Write-Host "$checks monster-model evidence assertions passed. Artifacts: $run"
