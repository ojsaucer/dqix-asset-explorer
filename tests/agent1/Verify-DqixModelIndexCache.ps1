<#
.SYNOPSIS
Proves the saved model index is reused by a second Open and is not rebuilt.

.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA against a validated viewer checkpoint. It deletes the
workspace model-index cache artefact, runs DqixModelIndexCache.Open once to build and save it,
then runs Open a second time with the same options. The second Open must report FromCache,
report the saved-index wording, emit no build message, return the same contexts, and leave the
saved .idx file byte-identical with the same write time. The workspace model index ends valid;
nothing else in the workspace is changed. The temporary startup cache is removed.

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\agent1\Verify-DqixModelIndexCache.ps1
#>
[CmdletBinding()]
param(
    [string]$Checkpoint = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json'),
    [string]$OutSummary = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if ('DqixModelIndexCache' -as [type]) { throw 'Run in a fresh PowerShell process.' }
if (-not (Test-Path -LiteralPath $Checkpoint -PathType Leaf)) { throw "Checkpoint not found: $Checkpoint" }
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$run = Join-Path $env:TEMP ('dqix-agent1-model-index-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
[void][IO.Directory]::CreateDirectory($run)
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (-not $Value) { throw "FAIL: $Name" }
    Write-Host ("PASS: " + $Name)
}
function Sha256([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
$library = $null
$startup = $null
try {
    $token = [Threading.CancellationToken]::None
    $startup = & (Join-Path $repo 'scripts\Initialize-DqixViewerStartup.ps1') -CheckpointPath $Checkpoint `
        -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{ Phase = ''; Notice = '' })) -CancellationToken $token
    $library = $startup.Library
    $options = $library.ModelOptions
    $resources = [DqixModelResources]::new($library, $options)
    $cachePath = [DqixModelIndexCache]::PathFor($options)
    [DqixModelIndexCache]::Delete($options)
    Assert 'Cache reset removes the saved model index' (-not (Test-Path -LiteralPath $cachePath))

    $messages1 = [Collections.Generic.List[string]]::new()
    $callback1 = [Action[string]]{ param($message) $messages1.Add([string]$message) }
    $note1 = $null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $index1 = [DqixModelIndexCache]::Open($resources, $library, $options, $token, $callback1, [ref]$note1)
    $coldSeconds = $clock.Elapsed.TotalSeconds
    $hash1 = Sha256 $cachePath
    $ticks1 = [IO.File]::GetLastWriteTimeUtc($cachePath).Ticks
    Assert 'First Open builds and saves the model index' (-not $note1.FromCache -and $index1.Contexts.Count -gt 0 -and $note1.Contexts -eq $index1.Contexts.Count -and (Test-Path -LiteralPath $cachePath -PathType Leaf))
    Assert 'First Open reports that it rebuilt the index' ($note1.Detail -match 'index rebuilt' -and @($messages1 | Where-Object { $_ -match '^Building the model list' }).Count -ge 1)

    $contextIds1 = (($index1.Contexts | ForEach-Object { $_.Id }) -join "`n")
    $messages2 = [Collections.Generic.List[string]]::new()
    $callback2 = [Action[string]]{ param($message) $messages2.Add([string]$message) }
    $note2 = $null
    $clock.Restart()
    $index2 = [DqixModelIndexCache]::Open($resources, $library, $options, $token, $callback2, [ref]$note2)
    $warmSeconds = $clock.Elapsed.TotalSeconds
    $hash2 = Sha256 $cachePath
    $ticks2 = [IO.File]::GetLastWriteTimeUtc($cachePath).Ticks
    $contextIds2 = (($index2.Contexts | ForEach-Object { $_.Id }) -join "`n")
    Assert 'Second Open reuses the saved model index' ($note2.FromCache -and $note2.Detail -match 'from the saved index')
    Assert 'Second Open sends no build messages and does not rebuild' (@($messages2 | Where-Object { $_ -match '^Building the model list' }).Count -eq 0 -and $note2.Detail -notmatch 'rebuilt')
    Assert 'Second Open leaves the saved index file untouched' ($hash2 -ceq $hash1 -and $ticks2 -eq $ticks1)
    Assert 'Second Open returns the same contexts' ($index2.Contexts.Count -eq $index1.Contexts.Count -and $contextIds2 -ceq $contextIds1)
    Assert 'Second Open is faster than the cold rebuild' ($warmSeconds -lt $coldSeconds)

    $summary = [ordered]@{
        Checkpoint = [IO.Path]::GetFullPath($Checkpoint)
        CachePath = $cachePath
        CacheSHA256 = $hash1
        Contexts = $index1.Contexts.Count
        FirstOpen = [ordered]@{ FromCache = $note1.FromCache; Seconds = [Math]::Round($coldSeconds, 3); Detail = $note1.Detail }
        SecondOpen = [ordered]@{ FromCache = $note2.FromCache; Seconds = [Math]::Round($warmSeconds, 3); Detail = $note2.Detail; BuildMessages = @($messages2 | Where-Object { $_ -match '^Building the model list' }).Count; CacheFileUnchanged = ($hash2 -ceq $hash1 -and $ticks2 -eq $ticks1) }
        Checks = $checks.ToArray()
    }
    if ($OutSummary) {
        $summaryPath = [IO.Path]::GetFullPath($OutSummary)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($summaryPath))
        $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
        Write-Host "Summary: $summaryPath"
    }
    Write-Host ("Model index cache: first Open rebuilt in {0:0.0} s, second Open reused it in {1:0.0} s ({2} contexts, {3} checks)." -f $coldSeconds, $warmSeconds, $index1.Contexts.Count, $checks.Count)
}
finally {
    if ($library -and $library.Catalog) { $library.Catalog.Dispose() }
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
