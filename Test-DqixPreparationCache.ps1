<#
.SYNOPSIS
Synthetic preparation cache test (Wave 4 F1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixPreparationCache.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

$tmp=Join-Path $env:TEMP ("dqixcache_"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $cache=New-DqixPreparationCache -Root $tmp
    $r=New-Object DqixPreparationStageReceipt
    $r.Stage='discovery'; $r.SourceHash='src1'; $r.Context='ctx'; $r.DependencyVersion='dep1'; $r.ToolVersion='tool1'
    $r.ResultHash='res1'; $r.Validated=$true
    $key=$r.ComputeKey()
    Assert ($key.Length -eq 64) 'key length'

    # valid receipt
    Assert ($cache.IsValidReceipt($r,'src1','dep1','tool1')) 'valid receipt rejected'
    Assert ($cache.IsValidReceipt($r,'src1','ctx','dep1','tool1')) 'valid receipt rejected with current context'

    # a changed current context is rejected by the context-aware form
    Assert (-not $cache.IsValidReceipt($r,'src1','ctx2','dep1','tool1')) 'changed context accepted'

    # tampered cache key rejected (without mutating the receipt's other fields)
    $tampered=New-Object DqixPreparationStageReceipt
    $tampered.Stage=$r.Stage; $tampered.SourceHash=$r.SourceHash; $tampered.Context=$r.Context
    $tampered.DependencyVersion=$r.DependencyVersion; $tampered.ToolVersion=$r.ToolVersion
    $tampered.ResultHash=$r.ResultHash; $tampered.Validated=$true
    $tampered.CacheKey='0000000000000000000000000000000000000000000000000000000000000000'
    Assert (-not $cache.IsValidReceipt($tampered,'src1','dep1','tool1')) 'tampered key accepted'

    # original receipt's CacheKey must remain unchanged after validation
    $beforeKey=$r.CacheKey
    $null=$cache.IsValidReceipt($r,'src1','dep1','tool1')
    Assert ($r.CacheKey -eq $beforeKey) 'validation mutated CacheKey'

    # dependency change triggers rebuild
    Assert (-not $cache.IsValidReceipt($r,'src1','dep2','tool1')) 'dep change not detected'

    # tool change
    Assert (-not $cache.IsValidReceipt($r,'src1','dep1','tool2')) 'tool change not detected'

    # source change
    Assert (-not $cache.IsValidReceipt($r,'src2','dep1','tool1')) 'source change not detected'

    # staged write + read
    $path=Join-Path $tmp 'receipt.json'
    $cache.WriteReceipt($r,$path)
    Assert (Test-Path $path) 'receipt not written'
    Assert (Test-Path ($path+'.sha256')) 'receipt sidecar hash not written'
    $r2=$cache.ReadReceipt($path)
    Assert ($r2 -ne $null) 'read failed'
    Assert ($r2.CacheKey -eq $r.CacheKey) 'key mismatch after read'
    Assert ($r2.CreatedAt -ne $null -and $r2.CreatedAt.Year -ge 2020) 'CreatedAt not round-tripped'

    # output hash verification
    $output=Join-Path $tmp 'output.bin'
    [IO.File]::WriteAllText($output,'result bytes')
    $r.ResultHash=(Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
    $r.ComputeKey() | Out-Null
    $cache.WriteReceipt($r,$path)
    Assert ($cache.IsValidReceipt($r,'src1','ctx','dep1','tool1',$output)) 'valid output rejected'
    [IO.File]::WriteAllText($output,'tampered bytes')
    Assert (-not $cache.IsValidReceipt($r,'src1','ctx','dep1','tool1',$output)) 'tampered output accepted'

    # corruption detection: empty, malformed, missing sidecar, tampered bytes
    $corrupt=Join-Path $tmp 'corrupt.json'
    [IO.File]::WriteAllText($corrupt, '')
    Assert ($cache.IsCorrupt($corrupt)) 'empty not corrupt'
    [IO.File]::WriteAllText($corrupt, '{bad')
    Assert ($cache.IsCorrupt($corrupt)) 'malformed not corrupt'
    Assert ($cache.ReadReceipt($corrupt) -eq $null) 'malformed receipt not null'
    $tamperedPath=Join-Path $tmp 'tampered.json'
    Copy-Item -LiteralPath $path -Destination $tamperedPath
    Copy-Item -LiteralPath ($path+'.sha256') -Destination ($tamperedPath+'.sha256')
    Assert (-not $cache.IsCorrupt($tamperedPath)) 'valid copy reported corrupt'
    [IO.File]::WriteAllText($tamperedPath, (Get-Content -LiteralPath $tamperedPath -Raw).Replace('src1','src2'))
    Assert ($cache.IsCorrupt($tamperedPath)) 'tampered receipt bytes not corrupt'
    Assert ($cache.ReadReceipt($tamperedPath) -eq $null) 'tampered receipt not null'
    $noSidecar=Join-Path $tmp 'nosidecar.json'
    Copy-Item -LiteralPath $path -Destination $noSidecar
    Assert ($cache.IsCorrupt($noSidecar)) 'receipt without sidecar not corrupt'

    # partial result is not validated
    $partial=New-Object DqixPreparationStageReceipt
    $partial.Validated=$false
    Assert ($cache.IsPartialResult($partial)) 'partial not flagged'

    # bounds
    $list=New-Object 'System.Collections.Generic.List[DqixPreparationStageReceipt]'
    for ($i=0; $i -lt 5; $i++) { $list.Add((New-Object DqixPreparationStageReceipt)) }
    $cache.MaxEntries=3
    $cache.EnforceBounds($list)
    Assert ($list.Count -eq 3) 'bounds not enforced'

    # byte bounds
    $blist=New-Object 'System.Collections.Generic.List[DqixPreparationStageReceipt]'
    for ($i=0; $i -lt 3; $i++) { $blist.Add((New-Object DqixPreparationStageReceipt)) }
    $cache.MaxBytes=10
    $cache.EnforceByteBounds($blist, [Func[DqixPreparationStageReceipt,long]]{ param($x) 8 })
    Assert ($blist.Count -le 2) 'byte bounds not enforced'

    # safe stage name
    Assert ([DqixPreparationCache]::IsSafeStageName('discovery')) 'safe stage rejected'
    Assert (-not [DqixPreparationCache]::IsSafeStageName('a/b')) 'unsafe stage accepted'
    Assert (-not [DqixPreparationCache]::IsSafeStageName('..')) 'traversal stage accepted'

    Write-Host "PASS: $checks checks"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
