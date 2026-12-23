# Boundary regression for the durable writer's path budget.
# Synthetic only: no ROM, prepared workspace, existing cache or user project.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\pb-'+[guid]::NewGuid().ToString('N').Substring(0,6))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
$helpers=@('DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchWorkflow.cs')
. "$PSScriptRoot\DqixHostCompile.ps1"
Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers|ForEach-Object{$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })})
$validator=[Action[string]]{param($json) $obj=[DqixDurableJson]::Parse($json); [void][DqixDurableJson]::Version($obj,'synthetic research') }
$index=0
function New-Target([int]$Pad){
    $script:index++
    $base=Join-Path $run ('b'+$script:index)
    [void][IO.Directory]::CreateDirectory($base)
    $dir=$base
    if($Pad -gt 0){ $dir=Join-Path $base ('d' * $Pad); [void][IO.Directory]::CreateDirectory($dir) }
    return (Join-Path $dir 'research.json')
}
$succeeded=0
$refused=0
$refusal=$null
foreach($pad in 0,20,40,60,80,100,120,140){
    $target=New-Target $pad
    $length=[DqixDurableJson]::SafePath($target).Length
    $message=$null
    try{ [DqixDurableJson]::Write($target,'{"schemaVersion":1,"note":"synthetic"}',$validator,$null,$false)|Out-Null }
    catch { $message=$_.Exception.Message }
    $overBudget=($length + 64 -ge 260)
    if($overBudget){
        if($null -eq $message){throw "A $length-character target was accepted; the path budget did not refuse it."}
        if($message -notmatch 'too long for retained transaction journals'){throw "Unexpected refusal reason at $length characters: $message"}
        $refused++
        if($null -eq $refusal){$refusal=[pscustomobject]@{Length=$length;Message=$message}}
        $leftovers=@(Get-ChildItem -LiteralPath (Split-Path $target -Parent) -Force -File|Where-Object{$_.Name -match '\.dqix-journal\.json|\.pending-|\.previous-|\.dqix-write-lock'})
        if($leftovers.Count -ne 0){throw "The refused write left artifacts beside the target at $length characters."}
    } else {
        if($null -ne $message){throw "A supported $length-character target was refused: $message"}
        if(!(Test-Path -LiteralPath $target -PathType Leaf)){throw "A supported $length-character target did not write."}
        $succeeded++
    }
}
Check ($succeeded -ge 2) 'Supported target lengths write and retain their data'
Check ($refused -ge 1) 'An over-budget target is refused with one actionable reason'
Check ($refusal.Message -match 'no transaction was started') 'The refusal states that no transaction was started'
Check ($refusal.Length -ge 194) 'The refusal happens at or before the previously unguarded boundary'
# A successful write intentionally retains its resolved journal and ownership gate
# beside the target; only transient stage/previous artifacts must not survive.
$leftovers=@(Get-ChildItem -LiteralPath $run -Recurse -File|Where-Object{$_.Name -match '\.pending-|\.previous-'})
Check ($leftovers.Count -eq 0) 'No write left a transient stage or previous artifact behind'
Write-Output "PASS: $checks durable path-budget checks. Evidence: $run"
