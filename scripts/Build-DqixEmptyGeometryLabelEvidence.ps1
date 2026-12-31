[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PreparedWorkspace,
    [Parameter(Mandatory=$true)][string]$RomPath,
    [Parameter(Mandatory=$true)][string]$PriorEvidenceRoot,
    [Parameter(Mandatory=$true)][string]$MonsterEvidence,
    [string]$OutputTsv,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Unescape-IndexField([string]$Value) {
    return $Value.Replace('\\', '\').Replace('\"', '"').Replace('\t', "`t").Replace('\n', "`n").Replace('\r', "`r")
}
function Csv-Safe([string]$Value) { return $Value.Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ') }
function Hex([int]$Value) { return ('0x{0:X}' -f $Value) }

if ([string]::IsNullOrWhiteSpace($OutputTsv)) { $OutputTsv = Join-Path (Split-Path -Parent $PSScriptRoot) 'data\dqix-empty-geometry-label-evidence.tsv' }
$romHash = (Get-FileHash -LiteralPath $romPath -Algorithm SHA256).Hash.ToLowerInvariant()
$manifestPath = Join-Path $PreparedWorkspace 'SEMANTIC_INDEX\semantic-index.manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.RomSHA256.ToLowerInvariant() -cne $romHash) { throw 'Prepared semantic index ROM SHA-256 does not match the current ROM.' }

$idx = Get-ChildItem -LiteralPath (Join-Path $PreparedWorkspace 'Cache\ModelIndex') -Filter '*.idx' -File | Select-Object -First 1
if (!$idx) { throw 'Prepared model index cache was not found.' }
$contexts = @{}
foreach ($line in Get-Content -LiteralPath $idx.FullName) {
    if (!$line.StartsWith("ctx`t", [StringComparison]::Ordinal)) { continue }
    $cells = $line.Split("`t")
    if ($cells.Length -lt 12) { throw 'Model index ctx row has fewer than 12 fields.' }
    $originalId = Unescape-IndexField $cells[3]
    if ($contexts.ContainsKey($originalId)) { throw "Duplicate model context id in prepared index: $originalId" }
    $contexts[$originalId] = [pscustomobject]@{
        Id = Unescape-IndexField $cells[1]
        Source = Unescape-IndexField $cells[2]
        OriginalId = $originalId
        SourcePath = Unescape-IndexField $cells[4]
        SourceSha256 = Unescape-IndexField $cells[5]
        NativePath = Join-Path $PreparedWorkspace (Unescape-IndexField $cells[6])
        NativeSha256 = Unescape-IndexField $cells[7]
    }
}

$meta = Get-Content -LiteralPath (Join-Path $PriorEvidenceRoot 'e1-meta.json') -Raw | ConvertFrom-Json
$rows = Get-Content -LiteralPath (Join-Path $PriorEvidenceRoot 'e1-rows.json') -Raw | ConvertFrom-Json
$buckets = Get-Content -LiteralPath (Join-Path $PriorEvidenceRoot 'e1-buckets.json') -Raw | ConvertFrom-Json
$monster = Get-Content -LiteralPath $MonsterEvidence -Raw | ConvertFrom-Json
if ($meta.Count -ne 155 -or $rows.Count -ne 155) { throw 'The stored prior input does not contain exactly 155 contexts.' }
if ($monster.monsterRows -ne 438 -or $monster.modelRelations -ne 438 -or $monster.modelsWithNoShapes -ne 0) { throw 'Monster evidence does not preserve the verified 0/438 result.' }
$monsterHashes = @{}; foreach ($m in $monster.modelRows) { if ($m.decodedSha256) { $monsterHashes[$m.decodedSha256.ToLowerInvariant()] = $true } }
$metaByIndex = @{}; foreach ($m in $meta) { $metaByIndex[[string]$m.idx] = $m }
$rowByIndex = @{}; foreach ($r in $rows) { $rowByIndex[[string]$r.idx] = $r }
$records = [Collections.Generic.List[object]]::new()
$used = @{}

foreach ($bucketProperty in $buckets.PSObject.Properties) {
    foreach ($parsed in $bucketProperty.Value) {
        $index = [string]$parsed.idx
        $prior = $metaByIndex[$index]
        $priorRow = $rowByIndex[$index]
        if (!$prior -or !$priorRow) { throw "Prior evidence is missing index $index." }
        $contextKey = [string]$priorRow.originalId
        $ctx = $contexts[$contextKey]
        if (!$ctx) { throw "Current prepared index is missing original model id $contextKey." }
        if ($ctx.Source -cne $prior.source -or $ctx.Source -cne $priorRow.source) {
            throw "Current prepared context source does not match stored candidate $index ($($prior.id)); current='$($ctx.Source)' prior='$($prior.source)' row='$($priorRow.source)'."
        }
        if ($used.ContainsKey($ctx.Id)) { throw "Two candidate rows resolved to one prepared context: $($ctx.Id)" }
        $used[$ctx.Id] = $true
        if (!(Test-Path -LiteralPath $ctx.NativePath -PathType Leaf)) { throw "Prepared native NSBMD is missing: $($ctx.NativePath)" }
        $nativeHash = (Get-FileHash -LiteralPath $ctx.NativePath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($nativeHash -cne $ctx.NativeSha256.ToLowerInvariant() -or $nativeHash -cne $ctx.SourceSha256.ToLowerInvariant()) {
            throw "Prepared NSBMD bytes do not match both current index hashes for $($ctx.Source)."
        }
        if ([int]$parsed.shapeCount -ne 0 -or [int]$parsed.materialCount -ne 0 -or [int]$parsed.vertexCount -ne 0 -or [int]$parsed.polygonCount -ne 0 -or [int]$parsed.triangleCount -ne 0 -or [int]$parsed.quadCount -ne 0 -or [int]$parsed.nodeCount -lt 1) {
            throw "Parsed model geometry facts are not a node-only zero-geometry record for $($ctx.Source)."
        }
        $family = ([string]$parsed.family -replace '^data\\', '').Replace('\', '/')
        switch ($bucketProperty.Name) {
            'CAMERA' { $cause='camera-rig'; $label='Node-only rig (camera)' }
            'FX_ANCHOR' { $cause='effect-anchor'; $label='Node-only rig (effect anchor)' }
            'ATTACH_ANCHOR' { $cause='attachment-anchor'; $label='Node-only rig (attachment anchor)' }
            'MAP_ROOT' { $cause='purpose-unavailable'; $label='Unavailable: node-only map member; runtime purpose is not recorded' }
            'POS_TABLE' { $cause='purpose-unavailable'; $label='Unavailable: node-only position table; runtime purpose is not recorded' }
            default { throw "Unknown stored structural bucket: $($bucketProperty.Name)" }
        }
        $nodeOffset = [int]$parsed.modelOffset + 0x17
        $geometryOffset = [int]$parsed.modelOffset + 0x24
        $monsterRelationMatch = $monsterHashes.ContainsKey($nativeHash)
        if ($monsterRelationMatch) { throw "Empty model context incorrectly matches a verified Monster model relation: $($ctx.Source)" }
        $records.Add([pscustomobject]@{
            OriginalId = [string]$ctx.OriginalId
            ContextId = [string]$ctx.Id
            Source = [string]$ctx.Source
            SourceSha256 = $nativeHash
            Family = $family
            Cause = $cause
            Label = $label
            Offset = ('NSBMD member +{0} (model header); counts at +{1} and +{2}' -f (Hex ([int]$parsed.modelOffset)), (Hex $nodeOffset), (Hex $geometryOffset))
            NodeCount = [int]$parsed.nodeCount
            NodeNames = [string]$parsed.nodes
            ShapeCount = [int]$parsed.shapeCount
            MaterialCount = [int]$parsed.materialCount
            VertexCount = [int]$parsed.vertexCount
            PolygonCount = [int]$parsed.polygonCount
            TriangleCount = [int]$parsed.triangleCount
            QuadCount = [int]$parsed.quadCount
            RenderShapeDraws = [int]$parsed.renderCommands.shapeDraws
            RenderMaterialBinds = [int]$parsed.renderCommands.materialBinds
            SiblingEvidence = (@($parsed.siblings) -join '; ')
            MonsterRelationMatch = $false
        })
    }
}

if ($records.Count -ne 155 -or $used.Count -ne 155) { throw "Expected 155 unique current contexts; got rows=$($records.Count), identities=$($used.Count)." }
$header = @('OriginalId','ContextId','Source','Sha256','Family','Cause','Label','Offset','NodeCount','NodeNames','ShapeCount','MaterialCount','VertexCount','PolygonCount','TriangleCount','QuadCount','RenderShapeDraws','RenderMaterialBinds','SiblingEvidence','MonsterRelationMatch') -join "`t"
Set-Content -LiteralPath $OutputTsv -Value $header -Encoding UTF8
$records | Sort-Object Family,Source | ForEach-Object {
    @($_.OriginalId,$_.ContextId,$_.Source,$_.SourceSha256,$_.Family,$_.Cause,$_.Label,$_.Offset,$_.NodeCount,$_.NodeNames,$_.ShapeCount,$_.MaterialCount,$_.VertexCount,$_.PolygonCount,$_.TriangleCount,$_.QuadCount,$_.RenderShapeDraws,$_.RenderMaterialBinds,$_.SiblingEvidence,[string]$_.MonsterRelationMatch | ForEach-Object { Csv-Safe ([string]$_) }) -join "`t"
} | Add-Content -LiteralPath $OutputTsv -Encoding UTF8

$summary = [ordered]@{
    kind='dqix-empty-geometry-label-evidence'; schemaVersion=1; romSha256=$romHash
    semanticIndexRomSha256=$manifest.RomSHA256.ToLowerInvariant(); preparedModelIndex=(Split-Path -Leaf $idx.FullName)
    candidateCount=$records.Count; monsterRows=438; monsterRelationOverlap=0
    causes=@($records | Group-Object Cause | Sort-Object Name | ForEach-Object { [ordered]@{cause=$_.Name;count=$_.Count} })
    families=@($records | Group-Object Family | Sort-Object Name | ForEach-Object { [ordered]@{family=$_.Name;count=$_.Count} })
    records=@($records | Sort-Object Family,Source)
}
New-Item -ItemType Directory -Force -Path $EvidenceDirectory | Out-Null
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'nonmonster-empty-geometry-label-evidence.json') -Encoding UTF8
$fixtureDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) 'tests\workbench\fixtures'
New-Item -ItemType Directory -Force -Path $fixtureDirectory | Out-Null
$monster.modelRows | ForEach-Object { @($_.entityId,$_.decodedSha256.ToLowerInvariant()) -join "`t" } | Set-Content -LiteralPath (Join-Path $fixtureDirectory 'dqix-monster-model-relation-hashes.tsv') -Encoding UTF8
Write-Output ("Verified {0} contexts against prepared index and NSBMD bytes; Monster relation overlap {1}." -f $records.Count, 0)
$summary.causes | Format-Table
$summary.families | Format-Table
Write-Output ("Evidence: {0}" -f (Join-Path $EvidenceDirectory 'nonmonster-empty-geometry-label-evidence.json'))
