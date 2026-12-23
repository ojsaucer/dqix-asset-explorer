[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$NatPath,
    [string]$RuntimePath = (Join-Path $env:LOCALAPPDATA 'Temp\opencode\asset-coverage-runtime-validation-20261022\all-equipment-runtime.json'),
    [string]$DecompRoot,
    [Parameter(Mandatory=$true)][string]$OutputPath
)

# Read-only research tool. It deliberately does not decode unsupported NAT
# fields or treat a structural slice as the result of FindElementByKey.
$ErrorActionPreference = 'Stop'

function Get-Int32LE([byte[]]$Bytes, [int]$Offset) {
    return [BitConverter]::ToUInt32($Bytes, $Offset)
}

function Get-Signed16([uint32]$Value) {
    $v = [int]($Value -band 0xffff)
    if($v -ge 0x8000) { $v -= 0x10000 }
    return $v
}

function Get-Hex([uint64]$Value, [int]$Width = 0) {
    if($Width -gt 0) { $format = '0x{0:x' + [string]$Width + '}'; return ($format -f $Value) }
    return ('0x{0:x}' -f $Value)
}

if(!(Test-Path -LiteralPath $NatPath -PathType Leaf)) { throw "NAT not found: $NatPath" }
if(!(Test-Path -LiteralPath $RuntimePath -PathType Leaf)) { throw "Runtime evidence not found: $RuntimePath" }

$natBytes = [IO.File]::ReadAllBytes($NatPath)
$natHash = (Get-FileHash -LiteralPath $NatPath -Algorithm SHA256).Hash.ToLowerInvariant()
$headerBytes = 0x3c
$stride = 0x20
if($natBytes.Length -lt $headerBytes -or (($natBytes.Length - $headerBytes) % $stride) -ne 0) {
    throw 'NAT does not match the evidence-bound 0x3c prefix plus 0x20 structural slice geometry.'
}

$runtime = Get-Content -LiteralPath $RuntimePath -Raw | ConvertFrom-Json
$runtimeRows = @($runtime.rows)
$records = New-Object 'System.Collections.Generic.List[object]'
$keyIndex = @{}

for($i = 0; $i -lt (($natBytes.Length - $headerBytes) / $stride); $i++) {
    $offset = $headerBytes + ($i * $stride)
    $words = New-Object 'System.Collections.Generic.List[object]'
    for($w = 0; $w -lt 8; $w++) { [void]$words.Add((Get-Int32LE $natBytes ($offset + ($w * 4)))) }
    # +0x18 is word 6. The signed-short interpretation is supported by the
    # decomp comparator, but the raw NAT slice is not proven to be its source.
    $key = Get-Signed16 ([uint32]$words[6])
    $row = [ordered]@{
        recordIndex = $i
        byteOffset = $(Get-Hex $offset)
        words = $words.ToArray()
        candidateItemKey = $key
        candidateItemKeyHex = $(Get-Hex ([uint64]([uint32]($key -band 0xffff))) 4)
        candidateItemKeyField = 'structural word[6] low signed short (record +0x18)'
        confidence = 'structural-only'
    }
    [void]$records.Add([pscustomobject]$row)
    $keyText = [string]$key
    if(!$keyIndex.ContainsKey($keyText)) { $keyIndex[$keyText] = New-Object 'System.Collections.Generic.List[object]' }
    [void]$keyIndex[$keyText].Add($records[$records.Count - 1])
}

$joins = New-Object 'System.Collections.Generic.List[object]'
foreach($r in $runtimeRows) {
    $fieldValue = $r.field
    if($null -eq $fieldValue) { $fieldValue = $r.candidateEntryPlus0x18 }
    $fieldText = [string]$fieldValue
    $runtimeKey = $null
    if($fieldText -match '^0x([0-9a-fA-F]+)$') { $runtimeKey = [Convert]::ToInt32($Matches[1], 16) }
    $matches = @()
    if($null -ne $runtimeKey -and $keyIndex.ContainsKey([string]$runtimeKey)) { $matches = $keyIndex[[string]$runtimeKey].ToArray() }

    $status = 'unjoined'
    if($matches.Count -eq 1) { $status = 'structural-candidate-unique' }
    elseif($matches.Count -gt 1) { $status = 'structural-candidate-ambiguous' }

    # Runtime kind/category and generated paths are retained as observations;
    # neither is promoted to a NAT field or a semantic label here.
    $categoryCandidate = [ordered]@{
        value = $(if($null -ne $r.kind) { [int]$r.kind } else { $null })
        field = 'runtime kind (not a decoded NAT field)'
        confidence = 'runtime-observed-candidate'
        limitation = 'decomp proves menu equipment test category <= 7, but does not map kind values or a NAT word to named categories'
    }
    $modelCandidate = [ordered]@{
        paths = @($r.paths)
        field = 'runtime generated resource path (not a decoded NAT field)'
        confidence = 'runtime-observed-candidate'
        limitation = 'path consumption does not prove the NAT word or external lookup key that produced it'
    }
    $joins.Add([pscustomobject][ordered]@{
        visibleItem = $r.visibleItem
        runtimeKind = $(if($null -ne $r.kind) { [int]$r.kind } else { $null })
        runtimePlus0x18 = $fieldText
        runtimeKeySigned16 = $runtimeKey
        paths = @($r.paths)
        party0ObjectIndex = $r.party0ObjectIndex
        candidateCategory = $categoryCandidate
        candidateModel = $modelCandidate
        natMatchStatus = $status
        natStructuralMatches = @($matches | ForEach-Object { $_.recordIndex })
        natCandidates = $matches
        promotion = 'not-promoted: lookup key, returned pointer, copied eight words, and exact NAT image correlation are absent'
    })
}

$decompEvidence = [ordered]@{
    comparator = 'GetField0x18Short_020de56c.cpp:4-5'
    lookup = 'FindElementByKey020dedd0.cpp:27-54'
    genericLoader = 'func_020de888.cpp:34-64'
    offsetHelper = 'ComputeOffsetFromFields.cpp:3-15'
    supportedClaim = 'FindElementByKey compares its key argument with a signed short at element +0x18; generic loader copies packed variable-size regions and remaps pointers.'
    unsupportedClaims = @('raw NAT record index is the external item key','any NAT word is category','any NAT word is model/resource key','runtime kind is a named semantic category')
}

$report = [ordered]@{
    schemaVersion = 1
    tool = 'Inspect-DqixItemSemanticCandidates.ps1'
    readOnly = $true
    nat = [ordered]@{ path = $NatPath; memberName = 'itemdt_en.nat'; sha256 = $natHash; bytes = $natBytes.Length; structuralHeaderBytes = $headerBytes; structuralStride = $stride; recordCount = $records.Count }
    runtime = [ordered]@{ path = $RuntimePath; sha256 = (Get-FileHash -LiteralPath $RuntimePath -Algorithm SHA256).Hash.ToLowerInvariant(); rowCount = $runtimeRows.Count }
    decompRoot = $DecompRoot
    decomp = $decompEvidence
    fieldCandidates = [ordered]@{
        itemKey = [ordered]@{ candidate = 'element +0x18 / word[6] low signed short'; confidence = 'high for runtime element comparator; structural-only for raw NAT slices'; status = 'candidate' }
        category = [ordered]@{ candidate = $null; confidence = 'unknown'; status = 'not-decoded'; reason = 'no reviewed decomp declaration binds a NAT word to category' }
        model = [ordered]@{ candidate = $null; confidence = 'unknown'; status = 'not-decoded'; reason = 'runtime paths are observed outputs, not a proven NAT model field' }
    }
    records = $records.ToArray()
    runtimeJoins = $joins.ToArray()
    limitations = @('Structural 0x3c + 0x20 slicing is not the generic container decode.', 'Repeated keys or multiple matches remain ambiguous.', 'No ROM, asset, UI, or source files are modified by this tool.')
}

$outDir = Split-Path -Parent $OutputPath
if($outDir -and !(Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Wrote $($records.Count) structural records and $($joins.Count) runtime candidate joins: $OutputPath"
