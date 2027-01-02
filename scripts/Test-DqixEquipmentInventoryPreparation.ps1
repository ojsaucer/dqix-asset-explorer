[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$checks=0
function Assert([bool]$Condition,[string]$Name){if(!$Condition){throw "FAIL: $Name"};$script:checks++}
$repo=Split-Path -Parent $PSScriptRoot
$temp=Join-Path ([IO.Path]::GetTempPath()) ('dqix-equipment-index-test-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp)|Out-Null
try {
    $semanticPath=Join-Path $temp 'semantic-index.json'
    $outputPath=Join-Path $temp 'evidence\index\equipment-inventory-index.json'
    $memberHash='d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c'
    $semantic=[ordered]@{
        Kind='dqix-semantic-index'; RomSHA256=('a'*64)
        Source=[ordered]@{Inputs=@([ordered]@{Path='UNPACKED/data/data/pack_lv5/chara_pc.gp2';SHA256=('b'*64)})}
        Entities=@(
            [ordered]@{
                EntityId='equipment:20024';EntityType='equipment'
                Names=@([ordered]@{Language='en';Name='Rusty Sword';Confidence='verified'})
                Resources=@([ordered]@{ResourceId='fat:6449!889';RelativePath='UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_w024.nsbmd';Confidence='verified';Evidence=[ordered]@{Source='UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_w024.nsbmd';Record="gpcMemberIndex=889;sha256=$memberHash;variant=field"}})
                Relationships=@([ordered]@{Type='model';TargetResourceId='fat:6449!889';Confidence='verified'})
            },
            [ordered]@{
                EntityId='equipment:20025';EntityType='equipment'
                Names=@([ordered]@{Language='en';Name='Unresolved item';Confidence='verified'})
                Resources=@([ordered]@{ResourceId='fat:unknown';RelativePath='UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_fake.nsbmd';Confidence='inferred';Evidence=[ordered]@{Record="sha256=$memberHash"}})
                Relationships=@([ordered]@{Type='model';TargetResourceId='fat:unknown';Confidence='inferred'})
            }
        )
    }
    $semantic|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $semanticPath -Encoding UTF8
    Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Player\DqixEquipmentInventoryIndexBuilder.cs') -ReferencedAssemblies System.Web.Extensions,System.Core
    Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs'),(Join-Path $repo 'src\DqixDesktop\Player\DqixEquipmentInventoryJson.cs') -ReferencedAssemblies System.Web.Extensions,System.Core
    $written=[DqixEquipmentInventoryIndexBuilder]::Write($semanticPath,$outputPath)
    Assert ($written -eq 2) 'all named equipment rows are retained'
    $index=Get-Content -LiteralPath $outputPath -Raw|ConvertFrom-Json
    Assert ($index.schemaVersion -eq 1 -and $index.romSHA256 -eq ('a'*64)) 'output binds its schema and ROM identity'
    $sword=@($index.rows|Where-Object {$_.displayName -eq 'Rusty Sword'})
    Assert ($sword.Count -eq 1) 'verified Rusty Sword row is unique'
    Assert ($sword[0].resourcePath -eq 'p_w024.nsbmd') 'verified member is available to the preview adapter'
    Assert ($sword[0].gp2[0].memberSha256 -eq $memberHash) 'member hash is preserved'
    Assert ($sword[0].rendering.threeDStatus -eq 'unknown') 'index builder does not invent compatibility'
    $unresolved=@($index.rows|Where-Object {$_.displayName -eq 'Unresolved item'})[0]
    Assert ($null -eq $unresolved.PSObject.Properties['resourcePath'] -and $null -eq $unresolved.PSObject.Properties['gp2']) 'inferred model relation is not promoted or emitted'
    $loaded=[DqixEquipmentInventoryJson]::Load($outputPath)
    $loadedSword=@($loaded.Rows|Where-Object {$_.DisplayName -eq 'Rusty Sword'})
    Assert ($loadedSword.Count -eq 1 -and $loadedSword[0].ResourcePath -eq 'p_w024.nsbmd' -and $loadedSword[0].SourceHash -eq $memberHash) 'preview adapter reads the explicit member path and hash'

    $table=Get-Content -LiteralPath (Join-Path $repo 'data\dqix-preparation-stages.json') -Raw|ConvertFrom-Json
    $stages=@($table.Stages)
    $indexStage=@($stages|Where-Object {$_.Name -eq 'equipment-index'})
    Assert ($indexStage.Count -eq 1 -and $indexStage[0].Directory -eq 'evidence/index') 'the output is a registered preparation stage at the workspace evidence path'
    $semanticStage=@($stages|Where-Object {$_.Name -eq 'semantic-index'})
    Assert ($semanticStage.Count -eq 1 -and $semanticStage[0].Directory -eq 'SEMANTIC_INDEX') 'the verified semantic index is a registered preparation stage'
    $indexPosition=[Array]::IndexOf([object[]]($stages|ForEach-Object {$_.Name}),'equipment-index')
    $inventoryPosition=[Array]::IndexOf([object[]]($stages|ForEach-Object {$_.Name}),'inventory')
    $semanticPosition=[Array]::IndexOf([object[]]($stages|ForEach-Object {$_.Name}),'semantic-index')
    Assert ($inventoryPosition -ge 0 -and $semanticPosition -gt $inventoryPosition -and $indexPosition -gt $semanticPosition -and @($semanticStage[0].Upstream) -contains 'inventory' -and @($semanticStage[0].Upstream) -contains 'checkpoint' -and @($semanticStage[0].Upstream) -contains 'extraction') 'semantic index follows and consumes extracted ROM data, inventory and checkpoint'
    Assert (@($indexStage[0].Upstream) -contains 'semantic-index') 'equipment index consumes the receipt-backed semantic index'
    $invoke=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Invoke-DqixRomPreparation.ps1'))
    $prepare=[IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Preparation\PrepareService.cs'))
    Assert ($invoke -match "Stage 'semantic-index' 'SEMANTIC_INDEX'") 'legacy PowerShell preparation invokes the semantic index stage'
    Assert ($invoke -match "Stage 'equipment-index' 'evidence\\index'") 'locked PowerShell preparation invokes the index stage'
    Assert ($prepare -match 'SemanticIndexStage\.Run\(data, staging') 'locked C# preparation invokes the transactional semantic index stage'
    Assert ($prepare -match 'PlayerPreviewInventoryIndexStage\.Run\(data, staging') 'locked C# preparation invokes the transactional index stage'
    Write-Output "PASS: $checks equipment index preparation checks"
} finally {Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue}
