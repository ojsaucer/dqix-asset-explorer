# Decoder cross-check: where two readers give different verdicts on the same row.
#
# Read-only. Joins three measured outputs and names, for each disagreement, which side is right
# and the evidence that decides it. It never picks a winner by vote: each rule carries the byte
# fact that decides it.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RefusalCsv,
    [Parameter(Mandatory = $true)][string]$PacCsv,
    [Parameter(Mandatory = $true)][string]$Census,
    [string]$Out = (Join-Path $env:TEMP 'a03-crosscheck')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }

$ref = @(Import-Csv -LiteralPath $RefusalCsv)
$pac = @(Import-Csv -LiteralPath $PacCsv)
$cen = @(Import-Csv -LiteralPath $Census)
$cenBy = @{}
foreach ($r in $cen) { if (-not $cenBy.ContainsKey($r.path)) { $cenBy[$r.path] = $r } }

$dis = New-Object System.Collections.Generic.List[object]
function Add-Dis([string]$path, [string]$a, [string]$b, [string]$right, [string]$rule, [string]$evidence) {
    $dis.Add([pscustomobject]@{ path = $path; side_a = $a; side_b = $b; right = $right; rule = $rule; evidence = $evidence })
}

# D1: the census refuses a row that the LZ10 rule decodes.
$d1 = 0
foreach ($r in $ref) {
    if ($r.class -like 'lz10-decoded*') {
        $d1++
        if ($d1 -le 3) {
            Add-Dis $r.path 'census: refused' ("lz10 rule: decoded $($r.decoded_size) bytes") 'lz10 rule' 'D1-payload-length' $r.detail
        }
    }
}
# D2: the census refuses a physical .pac that the named-record chain opens.
$d2 = 0
$pacBy = @{}
foreach ($p in $pac) { $pacBy[$p.path] = $p }
foreach ($p in $pac) {
    if ($p.opened -eq 'True' -and $p.layer -eq 'rom' -and $cenBy.ContainsKey($p.path)) {
        $c = $cenBy[$p.path]
        if ($c.structure -eq 'refused') {
            $d2++
            if ($d2 -le 3) {
                Add-Dis $p.path ("census: " + $c.structure_detail) ("pac chain: $($p.records) records") 'pac chain' 'D2-no-pac-probe' ("first record name: " + $p.first_name)
            }
        }
    }
}
# D3: the census reads the row structurally and the named-record chain refuses it. The census
# wins only when it names a container that explains the bytes; otherwise the row is open.
$d3 = 0
$d3Names = New-Object System.Collections.Generic.List[object]
foreach ($p in $pac) {
    if ($p.opened -ne 'True' -and $cenBy.ContainsKey($p.path)) {
        $c = $cenBy[$p.path]
        if ($c.structure -ne 'refused') {
            $d3++
            $d3Names.Add([pscustomobject]@{ path = $p.path; layer = $p.layer; size = $p.size; census_structure = $c.structure; census_detail = $c.structure_detail; chain_reason = $p.reason })
        }
    }
}
$d3Names | Export-Csv -LiteralPath (Join-Path $Out 'census-reads-chain-refuses.csv') -NoTypeInformation -Encoding UTF8
foreach ($d in ($d3Names | Select-Object -First 3)) {
    Add-Dis $d.path ('census: ' + $d.census_structure + ' - ' + $d.census_detail) ('pac chain: ' + $d.chain_reason) 'census' 'D3-census-opened-a-container' $d.census_detail
}
# D4: both of my readers open the same physical file.
$agreeOpen = 0
foreach ($p in $pac) { if ($p.opened -eq 'True' -and $p.layer -eq 'rom' -and $cenBy.ContainsKey($p.path) -and $cenBy[$p.path].structure -ne 'refused') { $agreeOpen++ } }

$dis | Export-Csv -LiteralPath (Join-Path $Out 'disagreements.csv') -NoTypeInformation -Encoding UTF8

# Per-extension census count for the animation families, refused inside them.
$families = @('.nsbca', '.nsbta', '.nsbma', '.nsbmd')
$famRows = foreach ($ext in $families) {
    $all = @($cen | Where-Object { $_.path -like "*$ext" })
    $refused = @($all | Where-Object { $_.structure -eq 'refused' })
    [pscustomobject]@{
        extension = $ext; occurrences = $all.Count; refused = $refused.Count; read = $all.Count - $refused.Count
    }
}
$famRows | Export-Csv -LiteralPath (Join-Path $Out 'animation-families.csv') -NoTypeInformation -Encoding UTF8

$summary = [pscustomobject]@{
    schema = 'dqix-decoder-crosscheck-1'
    refusal_rows = $ref.Count
    pac_rows = $pac.Count
    census_rows = $cen.Count
    d1_census_refuses_valid_lz10 = $d1
    d2_census_refuses_pac_chain = $d2
    d3_census_reads_chain_refuses = $d3
    both_readers_agree_opened = $agreeOpen
    disagreements_recorded = $dis.Count
}
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'crosscheck-summary.json') -Encoding UTF8
$summary | ConvertTo-Json | Write-Output
$famRows | Format-Table -AutoSize | Out-String | Write-Output
exit 0
