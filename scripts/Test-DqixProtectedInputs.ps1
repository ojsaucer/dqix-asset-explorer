<#
.SYNOPSIS
Focused regression for workspace-relative and external absolute receipt paths.
No native proof, PNG rendering, viewer startup or owner state is involved.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixProtectedInputs.ps1"
$run=Join-Path $PSScriptRoot ('TEST_SYMBOLS\protected-input-paths-'+[guid]::NewGuid().ToString('N'))
$workspace=Join-Path $run 'workspace'
$external=Join-Path $run 'workspace-other'
[void][IO.Directory]::CreateDirectory($workspace)
[void][IO.Directory]::CreateDirectory($external)
$checks=0
function Check([bool]$Value,[string]$Name){if(!$Value){throw $Name};$script:checks++}
function Reject([scriptblock]$Action,[string]$Name){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Check $failed $Name}
try {
    $inside=Join-Path $workspace 'inside.txt';$outside=Join-Path $external 'outside.txt'
    [IO.File]::WriteAllText($inside,'inside fixture')
    [IO.File]::WriteAllText($outside,'external fixture')
    $expected=@{$inside=(Get-FileHash -LiteralPath $inside).Hash;$outside=(Get-FileHash -LiteralPath $outside).Hash}
    $map=ConvertTo-DqixProtectedInputMap $workspace $expected
    Check ($map.ContainsKey('inside.txt')) 'Contained file has relative key.'
    Check ($map.ContainsKey($outside)) 'Same-prefix sibling keeps full absolute key.'
    Check ((ConvertTo-DqixProtectedInputKey ($workspace+'\longer-root-name') $inside) -ceq $inside) 'Shorter external path is never sliced.'
    Check ((ConvertTo-DqixProtectedInputKey ($workspace.ToUpperInvariant()) $inside) -ceq 'inside.txt') 'Windows containment is case-insensitive.'
    [IO.File]::WriteAllText("$run\roundtrip.json",($map|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    $readback=@{}
    foreach($property in (Get-Content -LiteralPath "$run\roundtrip.json" -Raw|ConvertFrom-Json).PSObject.Properties){$readback[$property.Name]=$property.Value}
    $verified=Confirm-DqixSerializedProtectedInputs $workspace $readback $expected
    Check ($verified.Count -eq 2 -and $verified.WorkspaceRelative -eq 1 -and $verified.ExternalAbsolute -eq 1) 'Every actual serialized input resolves and hashes.'
    Reject {Resolve-DqixProtectedInputPath $workspace '..\outside.txt'} 'Traversal is rejected.'
    Reject {Resolve-DqixProtectedInputPath $workspace '\partial-rooted.txt'} 'Partially rooted external key is rejected.'
    Reject {Resolve-DqixProtectedInputPath $workspace 'C:drive-relative.txt'} 'Drive-relative key is rejected.'
    Reject {Resolve-DqixProtectedInputPath $workspace 'folder/inside.txt'} 'Slash key is rejected.'
    $bad=@{};foreach($key in $readback.Keys){$bad[$key]=$readback[$key]}
    $bad.Remove($outside);$bad[$outside.Substring($workspace.Length+1)]=$expected[$outside]
    Reject {Confirm-DqixSerializedProtectedInputs $workspace $bad $expected} 'Old sliced external suffix cannot pass correspondence validation.'
    $bad=@{'inside.txt'=('0'*64);$outside=$expected[$outside]}
    Reject {Confirm-DqixSerializedProtectedInputs $workspace $bad $expected} 'Changed serialized pin is rejected.'
    Reject {Confirm-DqixSerializedProtectedInputs $workspace @{'inside.txt'=$expected[$inside]} $expected} 'Dropped input is rejected.'
    [IO.File]::AppendAllText($outside,' changed')
    Reject {Confirm-DqixSerializedProtectedInputs $workspace $readback $expected} 'Changed external bytes are rejected after serialization.'
    [IO.File]::WriteAllText("$run\report.private.json",(@{Status='passed';Assertions=$checks;Scope='protected-input-path-serialization-only';HelperSHA256=(Get-FileHash "$PSScriptRoot\DqixProtectedInputs.ps1").Hash}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status='passed';Assertions=$checks;ReportRelative=$run.Substring($PSScriptRoot.Length+1)+'\report.private.json';ReportSHA256=(Get-FileHash "$run\report.private.json").Hash}
}finally{
    foreach($path in @($workspace,$external,"$run\roundtrip.json")){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -Recurse -Force}}
}
