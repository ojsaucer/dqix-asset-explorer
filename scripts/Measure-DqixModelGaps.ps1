# Repeatable offscreen measurement harness for the three model gaps: cold thumbnail generation
# with an empty thumbnail cache and an existing model index, cold open with an existing model
# index and cold model/thumbnail caches, a 30-cycle open/select/close leak loop, and the
# warm-index selection race observation. It drives the real app classes offscreen on a J:
# workspace copy and writes plan.json, probe.log, report.json and preferences under -OutputDirectory.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateSet('thumbnail', 'coldopen', 'leak', 'race')][string]$Mode = 'thumbnail',
    [string]$ReportPath = '',
    [string]$PlanPath = '',
    [switch]$NoBuild,
    [double]$OpenTimeoutSeconds = 0,
    [double]$SelectionTimeoutSeconds = 0,
    [double]$RaceObservationMs = 0,
    [int]$LeakCycles = 30,
    [int]$PollIntervalMs = 2
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$workspaceFull = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $workspaceFull -PathType Container)) {
    throw "Workspace folder is missing: $workspaceFull"
}
$outputFull = [IO.Path]::GetFullPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($outputFull)
if ([string]::IsNullOrWhiteSpace($ReportPath)) { $ReportPath = Join-Path $outputFull 'report.json' }
$reportFull = [IO.Path]::GetFullPath($ReportPath)
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $reportFull))
$probeProject = Join-Path $repo 'tests\agent4\DqixModelGapsProbe\DqixModelGapsProbe.csproj'
if (!(Test-Path -LiteralPath $probeProject -PathType Leaf)) { throw "Gaps probe project is missing: $probeProject" }
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
    elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
    else { (Get-Command dotnet -ErrorAction Stop).Source }

function Get-CommandText([string]$Text, [string]$Arguments) {
    try {
        $output = @(& $Text $Arguments 2>$null | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
        if ($output.Count -eq 0) { return '' }
        return $output[0]
    } catch { return '' }
}
function Get-GitValue([string[]]$GitArgs) {
    try {
        $output = @(& git -C $repo @GitArgs 2>$null | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
        if ($output.Count -eq 0) { return '' }
        return $output[0]
    } catch { return '' }
}
function Get-CimText([string]$ClassName, [string]$Property, [string]$Filter = '') {
    try {
        $items = if ($Filter.Length -gt 0) { @(Get-CimInstance -ClassName $ClassName -Filter $Filter -ErrorAction Stop) } else { @(Get-CimInstance -ClassName $ClassName -ErrorAction Stop) }
        foreach ($item in $items) {
            $value = [string]$item.$Property
            if (![string]::IsNullOrWhiteSpace($value)) { return $value }
        }
    } catch { }
    return ''
}
$environment = [ordered]@{
    machineName = [Environment]::MachineName
    osCaption = Get-CimText 'Win32_OperatingSystem' 'Caption'
    osVersion = Get-CimText 'Win32_OperatingSystem' 'Version'
    cpuName = Get-CimText 'Win32_Processor' 'Name'
    logicalProcessors = [Environment]::ProcessorCount
    totalPhysicalMemoryBytes = 0
    gpuName = ''
    gpuDriverVersion = ''
    gpuAdapters = @()
    dotnetVersion = Get-CommandText $dotnet '--version'
    buildConfiguration = 'Release'
    gitCommit = Get-GitValue @('rev-parse', 'HEAD')
    gitBranch = Get-GitValue @('rev-parse', '--abbrev-ref', 'HEAD')
    probeProject = 'tests/agent4/DqixModelGapsProbe'
}
try {
    $memory = Get-CimInstance -ClassName 'Win32_ComputerSystem' -ErrorAction Stop | Select-Object -First 1
    if ($null -ne $memory) { $environment.totalPhysicalMemoryBytes = [long]$memory.TotalPhysicalMemory }
} catch { }
try {
    $environment.gpuAdapters = @(Get-CimInstance -ClassName 'Win32_VideoController' -ErrorAction Stop | ForEach-Object {
        [ordered]@{ name = [string]$_.Name; adapterCompatibility = [string]$_.AdapterCompatibility; driverVersion = [string]$_.DriverVersion; videoProcessor = [string]$_.VideoProcessor }
    })
    $physical = @($environment.gpuAdapters | Where-Object { $_.name -and $_.name -notmatch 'Virtual Desktop' -and $_.adapterCompatibility -notmatch 'Virtual Desktop' } | Sort-Object @{ Expression = { if ($_.adapterCompatibility -match 'NVIDIA') { 0 } elseif ($_.adapterCompatibility -match 'AMD') { 1 } elseif ($_.adapterCompatibility -match 'Intel') { 2 } else { 3 } } })
    if ($physical.Count -gt 0) {
        $environment.gpuName = [string]$physical[0].name
        $environment.gpuDriverVersion = [string]$physical[0].driverVersion
    }
} catch { }

function New-Target([string]$Id, [string]$ModelClass, [string]$ModelCode, [string]$SharedWith, [string]$Reason) {
    return [ordered]@{ id = $Id; name = ''; modelClass = $ModelClass; modelCode = $ModelCode; sharedWith = $SharedWith; reason = $Reason }
}
function Get-BuiltInPlan {
    $realTargets = @(
        (New-Target 'monster:0001' 'small' 'z000a' '' 'Slime: 5 joints (5-8), small rig.'),
        (New-Target 'monster:0002' 'small' 'z000b' '' 'She-slime: 5 joints, same small rig class as Slime.'),
        (New-Target 'monster:0003' 'small' 'z000c' '' 'Metal slime: 5 joints, same small rig class.'),
        (New-Target 'monster:0116' 'small' 'z006a' '' 'Rockbomb: 6 joints, small non-slime rig.'),
        (New-Target 'monster:0179' 'small' 'z012a' '' 'King slime: 8 joints, upper end of the small class.'),
        (New-Target 'monster:0007' 'mid' 'z011a' '' 'Firespirit: 17 joints, mid rig used by earlier offscreen work.'),
        (New-Target 'monster:0127' 'mid' 'z045b' '' 'Admirer: 13 joints, lower end of the mid class.'),
        (New-Target 'monster:0263' 'mid' 'z084b' '' 'Abyss diver: 17 joints, mid rig used by the texture-inspector probe.'),
        (New-Target 'monster:0307' 'mid' 'b010a' '' 'Tyrantula: 18 joints, upper end of the mid class.'),
        (New-Target 'monster:0308' 'mid' 'b011a' '' 'Grand Lizzier: 17 joints, story-boss mid rig.'),
        (New-Target 'monster:0301' 'large' 'b004a' '' 'Wight Knight: 28 joints (>= 24), large rig.'),
        (New-Target 'monster:0302' 'large' 'b005a' '' 'Morag: 26 joints (>= 24), large rig.'),
        (New-Target 'monster:0310' 'large' 'b013a' '' 'Dreadmaster: 25 joints (>= 24), large rig.'),
        (New-Target 'monster:0317' 'large' 'b020a' '' 'King Godwyn: 27 joints (>= 24), large rig.'),
        (New-Target 'monster:0320' 'large' 'b023a' '' 'Corvus: 27 joints (>= 24), large rig.'),
        (New-Target 'monster:0614' 'shared-variant' 'b104a' 'monster:0504' 'Psaro variant sharing b104a.nsbmd with base monster:0504.'),
        (New-Target 'monster:0769' 'shared-variant' 'b112a' 'monster:0514' 'Nokturnus variant sharing b112a.nsbmd with base monster:0514.'),
        (New-Target 'monster:0654' 'shared-variant' 'b111a' 'monster:0513' 'Rhapthorne variant sharing b111a.nsbmd with base monster:0513.'),
        (New-Target 'monster:0621' 'shared-variant' 'b105a' 'monster:0505' 'Estark variant sharing b105a.nsbmd with base monster:0505.'),
        (New-Target 'monster:0602' 'shared-variant' 'b101a' 'monster:0501' 'Malroth variant sharing b101a.nsbmd with base monster:0501.')
    )
    $leakTargets = @(
        (New-Target 'monster:0001' 'small' 'z000a' '' 'Small class representative.'),
        (New-Target 'monster:0007' 'mid' 'z011a' '' 'Mid class representative.'),
        (New-Target 'monster:0301' 'large' 'b004a' '' 'Large class representative.'),
        (New-Target 'monster:0614' 'shared-variant' 'b104a' 'monster:0504' 'Shared-variant class representative.')
    )
    if ($Mode -eq 'thumbnail') {
        return [ordered]@{ mode = 'thumbnail'; initialModel = 'monster:0004'; initialModelCode = 'z007a'; pollIntervalMs = $PollIntervalMs; environment = $environment; targets = $realTargets }
    }
    if ($Mode -eq 'coldopen') {
        return [ordered]@{ mode = 'coldopen'; initialModel = 'monster:0004'; initialModelCode = 'z007a'; openTimeoutSeconds = if ($OpenTimeoutSeconds -gt 0) { $OpenTimeoutSeconds } else { 300 }; selectionTimeoutSeconds = if ($SelectionTimeoutSeconds -gt 0) { $SelectionTimeoutSeconds } else { 180 }; pollIntervalMs = $PollIntervalMs; environment = $environment; targets = @((New-Target 'monster:0004' 'small' 'z007a' '' 'Initial model from the prior cold-open sample.')) }
    }
    if ($Mode -eq 'leak') {
        return [ordered]@{ mode = 'leak'; initialModel = 'monster:0001'; initialModelCode = 'z000a'; openTimeoutSeconds = if ($OpenTimeoutSeconds -gt 0) { $OpenTimeoutSeconds } else { 180 }; selectionTimeoutSeconds = if ($SelectionTimeoutSeconds -gt 0) { $SelectionTimeoutSeconds } else { 180 }; leakCycles = $LeakCycles; pollIntervalMs = $PollIntervalMs; environment = $environment; targets = $leakTargets }
    }
    return [ordered]@{ mode = 'race'; initialModel = 'monster:9002'; initialModelCode = 'synthB'; openTimeoutSeconds = if ($OpenTimeoutSeconds -gt 0) { $OpenTimeoutSeconds } else { 120 }; selectionTimeoutSeconds = if ($SelectionTimeoutSeconds -gt 0) { $SelectionTimeoutSeconds } else { 120 }; raceObservationMs = if ($RaceObservationMs -gt 0) { $RaceObservationMs } else { 4000 }; pollIntervalMs = $PollIntervalMs; environment = $environment; targets = @((New-Target 'monster:9001' 'small' 'synthA' '' 'Synthetic warm-index race fixture target.')) }
}

if (![string]::IsNullOrWhiteSpace($PlanPath)) {
    $planFile = [IO.Path]::GetFullPath($PlanPath)
    if (!(Test-Path -LiteralPath $planFile -PathType Leaf)) { throw "Plan file is missing: $planFile" }
} else {
    $planFile = Join-Path $outputFull 'plan.json'
    $plan = Get-BuiltInPlan
    $plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $planFile -Encoding UTF8
}

$buildLog = Join-Path $outputFull 'build.log'
if (!$NoBuild) {
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet build $probeProject -c Release --nologo -v:q *> $buildLog
    $buildCode = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    if ($buildCode -ne 0) {
        if (Test-Path -LiteralPath $buildLog -PathType Leaf) { Get-Content -LiteralPath $buildLog -Tail 80 }
        throw "Gaps probe Release build failed (dotnet exit $buildCode)."
    }
}

$probeLog = Join-Path $outputFull 'probe.log'
$previousErrorAction = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $dotnet run --project $probeProject -c Release --no-build --no-launch-profile -- $workspaceFull $outputFull $reportFull $planFile *> $probeLog
$probeCode = $LASTEXITCODE
$ErrorActionPreference = $previousErrorAction
if (Test-Path -LiteralPath $probeLog -PathType Leaf) {
    Get-Content -LiteralPath $probeLog | ForEach-Object { Write-Output $_ }
}
if ($probeCode -ne 0) {
    if (Test-Path -LiteralPath $probeLog -PathType Leaf) { Get-Content -LiteralPath $probeLog -Tail 80 | Write-Error }
    throw "Model gaps probe failed (dotnet exit $probeCode)."
}
if (!(Test-Path -LiteralPath $reportFull -PathType Leaf)) { throw "Gaps probe wrote no report: $reportFull" }
Write-Output ("MODEL_GAPS_REPORT|mode=$Mode|workspace=$workspaceFull|report=$reportFull|plan=$planFile|log=$probeLog")
