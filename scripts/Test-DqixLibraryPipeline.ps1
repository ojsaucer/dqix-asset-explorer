[CmdletBinding()]
param([string]$TestRoot)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$TestRoot){$TestRoot=Get-DqixTestRoot 'lp';$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $TestRoot ([guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
$tokens=$null; $errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\Invoke-DqixLibraryPipeline.ps1",[ref]$tokens,[ref]$errors)
if ($errors.Count -gt 0) { throw 'Pipeline syntax error.' }
$function=$ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Stage' },$true)
. ([scriptblock]::Create($function.Extent.Text))
$work=$run; $script:executions=0
$action={
    $script:executions++
    [IO.Directory]::CreateDirectory("$work\fixture")|Out-Null
    'canonical fixture'|Set-Content -LiteralPath "$work\fixture\summary.json"
    [IO.Directory]::CreateDirectory("$work\fixture\shards")|Out-Null
    'provenance fixture'|Set-Content -LiteralPath "$work\fixture\shards\part.js"
}
Stage 'fixture' $action
if ($script:executions -ne 1) { throw 'Stage did not execute.' }
Stage 'fixture' $action
if ($script:executions -ne 1) { throw 'Verified checkpoint did not skip execution.' }
'modified provenance'|Set-Content -LiteralPath "$work\fixture\shards\part.js"
$failed=$false
try { Stage 'fixture' $action } catch { $failed=$_.Exception.Message -like '*Checkpoint artifact changed*' }
if (!$failed) { throw 'Tampered shard was silently accepted.' }
[IO.Directory]::CreateDirectory("$work\interrupted")|Out-Null
'partial artifact'|Set-Content -LiteralPath "$work\interrupted\partial.txt"
Stage 'interrupted' {
    [IO.Directory]::CreateDirectory("$work\interrupted")|Out-Null
    'complete'|Set-Content -LiteralPath "$work\interrupted\summary.json"
}
if (@(Get-ChildItem -LiteralPath $work -Directory|Where-Object Name -like 'interrupted.interrupted-*').Count -ne 1) {
    throw 'Interrupted outputs were not preserved.'
}
$failed=$false
try {
    Stage 'failed' {
        [IO.Directory]::CreateDirectory("$work\failed")|Out-Null
        throw 'deliberate failure'
    }
} catch { $failed=$_.Exception.Message -eq 'deliberate failure' }
if (!$failed -or (Test-Path -LiteralPath "$work\failed.complete.json")) { throw 'Failure acquired a success checkpoint.' }
Write-Host "6 pipeline checkpoint assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
