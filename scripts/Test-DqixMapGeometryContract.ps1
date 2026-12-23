<#
.SYNOPSIS
Checks the map geometry export's guards, and skips the geometry itself by name when it cannot run.
.DESCRIPTION
Rom-free test. The geometry needs the pinned apicula converter and a prepared workspace, so a rom-free
run cannot draw a map. What it can prove is the contract every map export must pass through: a missing
options object, a missing or invalid map id, a folder that already holds files, and an unbound area
helper are each refused with their own message. The geometry check itself is written down as a named
SKIP, and a skip is never counted as a pass.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\map-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixMapGeometryExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
$skips = [Collections.Generic.List[string]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Skip([string]$Name, [string]$Why) { $skips.Add($Name + ': ' + $Why) }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert ($Name + ' is refused') ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$token = [Threading.CancellationToken]::None
$options = [DqixModelOptions]::new()
$options.Workspace = $run
$options.CacheDirectory = Join-Path $run 'cache'

# 1. The guards, each with its own message.
Refused 'a map export with no options' { [DqixMapGeometryExport]::Export($null, 'B01M05', (Join-Path $run 'a'), $token) } 'options'
Refused 'a map export with no map id' { [DqixMapGeometryExport]::Export($options, '', (Join-Path $run 'b'), $token) } 'map id'
Refused 'a map export with a bad map id' { [DqixMapGeometryExport]::Export($options, 'B01 M05/..', (Join-Path $run 'c'), $token) } 'map id'
$held = Join-Path $run 'held'; [void][IO.Directory]::CreateDirectory($held); [IO.File]::WriteAllText((Join-Path $held 'keep.txt'), 'x')
Refused 'a map export into a folder that holds files' { [DqixMapGeometryExport]::Export($options, 'B01M05', $held, $token) } 'already holds files'
# The area helpers must be startup-bound; an options object built by hand is refused, which is the
# guard the headless path has to satisfy before it may write anything.
Refused 'a map export whose area helpers are not startup-bound' { [DqixMapGeometryExport]::Export($options, 'B01M05', (Join-Path $run 'd'), $token) } 'startup-bound'
# The assembled glTF scene export passes through the same guards, with its own file names.
Refused 'a map scene export with no options' { [DqixMapGeometryExport]::ExportScene($null, 'B01M05', (Join-Path $run 'sa'), $token) } 'options'
Refused 'a map scene export with no map id' { [DqixMapGeometryExport]::ExportScene($options, '', (Join-Path $run 'sb'), $token) } 'map id'
Refused 'a map scene export with a bad map id' { [DqixMapGeometryExport]::ExportScene($options, 'B01 M05/..', (Join-Path $run 'sc'), $token) } 'map id'
Refused 'a map scene export into a folder that holds files' { [DqixMapGeometryExport]::ExportScene($options, 'B01M05', $held, $token) } 'already holds files'
Refused 'a map scene export whose area helpers are not startup-bound' { [DqixMapGeometryExport]::ExportScene($options, 'B01M05', (Join-Path $run 'sd'), $token) } 'startup-bound'

# 2. The geometry itself needs the converter and real assets. Name the skip, never count it as a pass.
$converter = Join-Path $PSScriptRoot '..\apicula-latest-windows\apicula.exe'
if (!(Test-Path -LiteralPath $converter)) {
    Skip 'map geometry export' 'the pinned apicula converter is not installed (apicula-latest-windows\apicula.exe)'
} else {
    Skip 'map geometry export' 'a rom-free test has no prepared map assets; proved by -FamilyProbe map on 2026-12-10 (B01M05, B01M06, B01M07)'
}
Skip 'map scene export' 'the glTF scene needs the converter and real map assets; proved by tests/v1-01/Test-DqixMapSceneExport.ps1'

Write-Host ("PASS: {0} map geometry and map scene guard checks." -f $checks.Count)
foreach ($skip in $skips) { Write-Host ("SKIP: " + $skip) }
