[CmdletBinding()]
param([string]$InputPath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-DqixSkeletonAttachmentPromotion {
    param([Parameter(Mandatory)][object[]]$Rows)
    foreach ($r in $Rows) {
        $reasons = [System.Collections.Generic.List[string]]::new()
        $native = $r.nativeInfo; $trace = $r.boneTrace; $child = $r.child
        $baseOk = $r.baseModel -eq 'd_b209' -and $native.exact -and
            ($native.names -contains 'weaponL') -and ($native.names -contains 'weaponR') -and
            ($native.names -contains 'head')
        $roleOk = ($child.member -eq 'p_w024.nsbmd' -and $child.object -eq 28) -or
            ($child.member -eq 'p_s009.nsbmd' -and $child.object -eq 29)
        $loadOk = $child.exactHash -and $child.loaded -and $child.drawn -and
            $roleOk -and $r.controlledChange
        if (-not $baseOk) { [void]$reasons.Add('identity-mismatch') }
        if (-not $loadOk) { [void]$reasons.Add('runtime-not-captured') }
        $attachment = if ($baseOk -and $loadOk) { 'proven' } else { 'unknown' }
        $bone = 'unknown'
        if ($trace.contextJoined -and $trace.name -and $trace.nativeOrdinal -ge 0 -and
            $native.names -contains $trace.name -and $trace.matrixFinite -and
            $trace.repeatedApplication) { $bone = 'proven' }
        elseif ($trace.name) { $bone = 'candidate' }
        if ($bone -ne 'proven' -and $trace.name) {
            [void]$reasons.Add('attachment-unknown')
        }
        [pscustomobject]@{
            rowId=$r.rowId; promotionStatus=$attachment; attachmentStatus=$attachment
            boneStatus=$bone; object=$child.object; reasonCodes=@($reasons)
            evidence=[pscustomobject]@{base='d_b209';child=$child.member;traceIndex=$trace.index}
        }
    }
}

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
}

$rows = if ($InputPath) {
    @(Get-Content -Raw -LiteralPath $InputPath | ConvertFrom-Json).rows
} else {
    @(
        [pscustomobject]@{ rowId='sword'; baseModel='d_b209'
            nativeInfo=[pscustomobject]@{exact=$true;names=@('root','weaponL','weaponR','head')}
            boneTrace=[pscustomobject]@{contextJoined=$false;index=3;name=$null;nativeOrdinal=-1;matrixFinite=$false;repeatedApplication=$false}
            child=[pscustomobject]@{member='p_w024.nsbmd';exactHash=$true;loaded=$true;drawn=$true;object=28}; controlledChange=$true }
        [pscustomobject]@{ rowId='shield'; baseModel='d_b209'
            nativeInfo=[pscustomobject]@{exact=$true;names=@('root','weaponL','weaponR','head')}
            boneTrace=[pscustomobject]@{contextJoined=$false;index=8;name=$null;nativeOrdinal=-1;matrixFinite=$false;repeatedApplication=$false}
            child=[pscustomobject]@{member='p_s009.nsbmd';exactHash=$true;loaded=$true;drawn=$true;object=29}; controlledChange=$true }
        [pscustomobject]@{ rowId='guessed-bone'; baseModel='d_b209'
            nativeInfo=[pscustomobject]@{exact=$true;names=@('root','weaponL','weaponR','head')}
            boneTrace=[pscustomobject]@{contextJoined=$false;index=3;name='weaponL';nativeOrdinal=3;matrixFinite=$true;repeatedApplication=$true}
            child=[pscustomobject]@{member='p_w024.nsbmd';exactHash=$true;loaded=$true;drawn=$true;object=28}; controlledChange=$true }
    )
}
$out = @(Invoke-DqixSkeletonAttachmentPromotion $rows)
Assert ($out.Count -eq $rows.Count) 'rows must never be dropped'
Assert ($out[0].attachmentStatus -eq 'proven' -and $out[0].boneStatus -eq 'unknown') 'sword role promotion boundary'
Assert ($out[1].attachmentStatus -eq 'proven' -and $out[1].boneStatus -eq 'unknown') 'shield role promotion boundary'
Assert ($out[2].boneStatus -eq 'candidate') 'unjoined guessed bone remains candidate'
Assert (($out | Where-Object rowId -eq 'guessed-bone').promotionStatus -eq 'proven') 'bone uncertainty must not erase proven direct load'
if ($InputPath) { $out | ConvertTo-Json -Depth 8 }
Write-Output 'PASS: skeleton attachment promotion is fail-closed.'
