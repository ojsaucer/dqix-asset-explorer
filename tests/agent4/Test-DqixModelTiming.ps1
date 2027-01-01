# Gate suite: ROM-free self-check for the offscreen model-load timing harness.
#
# Builds a fresh synthetic workspace, runs scripts\Measure-DqixModelTiming.ps1 in -Mode synthetic
# against it (Release probe, real MainWindow/MainWindowViewModel/MonsterWorkflowNativeHost classes),
# and checks the cold/warm selection report, open-to-first-frame report, cache transition, memory
# and handle snapshots, and the explicit synthetic texture-panel limitation.
#
# The suite uses only the shared test output root; no ROM or prepared game workspace is read.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$checks = 0
function Assert([bool]$Condition, [string]$Name) {
    $script:checks++
    if (!$Condition) { throw "FAIL $Name" }
    Write-Output "PASS $Name"
}

$generator = Join-Path $repo 'scripts\New-DqixSyntheticWorkspace.ps1'
$harness = Join-Path $repo 'scripts\Measure-DqixModelTiming.ps1'
$probeProject = Join-Path $repo 'tests\agent4\DqixModelTimingProbe\DqixModelTimingProbe.csproj'
Assert (Test-Path -LiteralPath $generator -PathType Leaf) 'synthetic workspace generator exists'
Assert (Test-Path -LiteralPath $harness -PathType Leaf) 'timing harness script exists'
Assert (Test-Path -LiteralPath $probeProject -PathType Leaf) 'timing probe project exists'
$harnessText = [IO.File]::ReadAllText($harness)
Assert ($harnessText -notmatch 'RomPath' -and $harnessText -notmatch '\.nio\b' -and $harnessText -notmatch '\.nds\b') 'timing harness takes no ROM input'

. (Join-Path $repo 'scripts\DqixTestOutput.ps1')
$run = New-DqixTestRun 'modtime'
try {
    $workspace = Join-Path $run 'ws'
    $output = Join-Path $run 'timing'
    $env:DQIX_WORKSPACE = $null
    $generateOutput = @(& $generator -OutputPath $workspace 2>&1 | ForEach-Object { [string]$_ })
    $generateLine = @($generateOutput | Where-Object { $_ -match '^SYNTHETIC_WORKSPACE\|' }) | Select-Object -Last 1
    Assert ($null -ne $generateLine -and $generateLine -match '^SYNTHETIC_WORKSPACE\|path=.+\|mode=full\|files=43\|') 'fresh synthetic workspace generated in full mode'
    Assert (!(Test-Path -LiteralPath (Join-Path $workspace 'Cache\ModelIndex')) -and !(Test-Path -LiteralPath (Join-Path $workspace 'VIEWER_USER_DATA\model-cache')) -and !(Test-Path -LiteralPath (Join-Path $workspace 'VIEWER_USER_DATA\thumbnail-master-v1'))) 'fresh synthetic workspace starts without model caches'

    $clock = [Diagnostics.Stopwatch]::StartNew()
    $harnessOutput = @(& $harness -Mode synthetic -Workspace $workspace -OutputDirectory $output 2>&1 | ForEach-Object { [string]$_ })
    $harnessCode = $LASTEXITCODE
    $clock.Stop()
    $summaryLine = @($harnessOutput | Where-Object { $_ -match '^MODEL_TIMING_REPORT\|' }) | Select-Object -Last 1
    Assert ($harnessCode -eq 0 -and $null -ne $summaryLine) ('timing harness finished with exit 0 and a report line (' + [math]::Round($clock.Elapsed.TotalSeconds, 1) + ' s)')
    $reportPath = Join-Path $output 'report.json'
    $planPath = Join-Path $output 'plan.json'
    Assert ((Test-Path -LiteralPath $reportPath -PathType Leaf) -and (Test-Path -LiteralPath $planPath -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $output 'build.log') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $output 'probe.log') -PathType Leaf)) 'harness wrote plan.json, build.log, probe.log and report.json'
    $buildLog = [IO.File]::ReadAllText((Join-Path $output 'build.log'))
    Assert ($buildLog -notmatch ': error [A-Z]+\d+' -and $buildLog -match 'Build succeeded') 'probe Release build log has 0 errors'

    $report = Get-Content -LiteralPath $reportPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $plan = Get-Content -LiteralPath $planPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$report.mode -ceq 'synthetic' -and [string]$report.kind -eq 'dqix-model-timing-report' -and [int]$report.schemaVersion -eq 1) 'report identifies as a synthetic model timing report'
    Assert ([string]::IsNullOrEmpty([string]$report.error) -and [int]$report.processExitCode -eq 0) 'report records no top-level error and exit code 0'
    Assert ([string]$report.environment.buildConfiguration -ceq 'Release' -and [string]$report.environment.machineName -eq $env:COMPUTERNAME -and [string]$report.environment.gpuName -ne '' -and [string]$report.environment.cpuName -ne '') 'report names machine, CPU, GPU and Release configuration'
    Assert (@($report.environment.gpuAdapters).Count -ge 1 -and [string]$report.environment.gpuName -notmatch 'Virtual Desktop') 'report lists video adapters and chooses a physical GPU for the headline'
    Assert ([double]$report.environment.appSetupMs -gt 0 -and [int]$report.environment.pollIntervalMs -eq 2) 'report records app setup time and poll interval'

    Assert ($plan.mode -eq 'synthetic' -and [string]$plan.initialModel -ceq 'monster:9002' -and [string]$plan.initialModelCode -ceq 'synthB' -and [bool]$plan.requireTexturePanelTexture -eq $false) 'synthetic plan selects the second synthetic monster first and records the texture fixture flag'
    Assert (@($plan.targets).Count -eq 1 -and [string]$plan.targets[0].id -ceq 'monster:9001' -and [string]$plan.targets[0].modelClass -ceq 'small' -and [string]$plan.targets[0].modelCode -ceq 'synthA' -and [string]$plan.targets[0].reason -ne '') 'synthetic plan names the target model id, class, code and reason'

    $before = $report.cacheBefore
    $after = $report.cacheAfter
    Assert ($before.modelIndexCachePresent -eq $false -and $before.modelCachePresent -eq $false -and $before.thumbnailCachePresent -eq $false) 'cold run starts with no model index, model or thumbnail cache'
    Assert ($after.modelIndexCachePresent -eq $true -and [int]$after.modelIndexCacheFiles -ge 1 -and $after.modelCachePresent -eq $true -and [int]$after.modelCacheFiles -ge 1 -and $after.thumbnailCachePresent -eq $true -and [int]$after.thumbnailCacheFiles -ge 1) 'run creates model index, model and thumbnail caches'

    $open = $report.openToFirstFrame
    Assert ([string]$open.selectedId -ceq 'monster:9002' -and [string]$open.selectedModelCode -ceq 'synthB') 'open selects the second synthetic monster and its unique model code'
    Assert ([double]$open.firstFrameMs -gt 0 -and [double]$open.firstFrameMs -lt 120000 -and [double]$open.viewModelReadyMs -gt 0 -and [double]$open.viewModelReadyMs -le [double]$open.firstFrameMs) 'open-to-first-frame time and view-model-ready time are measured in order'
    Assert ([string]$open.viewportBackend -ceq 'GPU' -and [string]$open.viewportReason -match '^GPU selected: animated model preview \(2 triangles, 1 parts\)$' -and $open.viewportVisible -eq $true) 'open reaches a visible GPU viewport frame'
    Assert ([int]$open.parts -eq 1 -and [int]$open.triangles -eq 2 -and [int]$open.joints -eq 1 -and [int]$open.textures -eq 1 -and [int]$open.attachedAnimations -eq 1 -and [int]$open.clipCount -eq 1) 'open frame reports one part, two triangles, one joint, one texture and one clip'
    Assert ($open.cacheHit -eq $false -and [string]$open.contextId -ne '' -and [string]$open.selectedName -ceq 'Synthetic Cube') 'open frame is a cold cache miss on synthB context'
    Assert (@($report.targets).Count -eq 1 -and [string]$report.targets[0].id -ceq 'monster:9001' -and [string]$report.targets[0].modelClass -ceq 'small') 'report target summary names the synthetic target class and id'

    $measurements = @($report.measurements)
    Assert ($measurements.Count -eq 2) 'one target produced two measurements: cold and warm'
    $cold = @($measurements | Where-Object { [string]$_.temperature -ceq 'cold' }) | Select-Object -First 1
    $warm = @($measurements | Where-Object { [string]$_.temperature -ceq 'warm' }) | Select-Object -First 1
    Assert ($null -ne $cold -and $null -ne $warm) 'report contains both cold and warm selections'
    Assert ($cold.cacheHit -eq $false -and $warm.cacheHit -eq $true) 'cold selection is a cache miss and warm selection is a cache hit'
    Assert ([int]$cold.passIndex -eq 0 -and [int]$warm.passIndex -eq 1) 'cold pass runs before the warm pass'
    foreach ($m in @($cold, $warm)) {
        $label = [string]$m.temperature
        Assert ([string]$m.targetId -ceq 'monster:9001' -and [string]$m.modelClass -ceq 'small' -and [string]$m.expectedModelCode -ceq 'synthA' -and [string]$m.selectedId -ceq 'monster:9001' -and [string]$m.selectedModelCode -ceq 'synthA' -and [string]$m.name -ceq 'Synthetic Quad') ($label + ' selection resolves monster:9001 to synthA')
        Assert ($m.thumbnailVisible -eq $true -and [double]$m.thumbnailVisibleMs -ge 0 -and [double]$m.thumbnailVisibleMs -lt 60000) ($label + ' selection reaches visible thumbnail with a measured time')
        Assert ($m.firstFrameValid -eq $true -and [double]$m.firstFrameMs -gt 0 -and [double]$m.firstFrameMs -lt 60000) ($label + ' selection reaches a valid live GPU frame with a measured time')
        Assert ([string]$m.viewportBackend -ceq 'GPU' -and [string]$m.viewportReason -match '^GPU selected: animated model preview \(2 triangles, 1 parts\)$' -and $m.viewportVisible -eq $true) ($label + ' frame reports visible GPU viewport')
        Assert ([int]$m.joints -eq 1 -and [int]$m.triangles -eq 2 -and [int]$m.parts -eq 1 -and [int]$m.textures -eq 1 -and [int]$m.renderedPartCount -eq 1 -and [int]$m.renderedTextureCount -eq 1 -and [int]$m.attachedAnimations -eq 1 -and [int]$m.clipCount -eq 1) ($label + ' frame reports synthetic quad geometry and clip counts')
        Assert ($m.texturePanelVisible -eq $true -and $m.texturePanelShown -eq $false -and [string]$m.texturePanelOutcome -ceq 'unavailable' -and [double]$m.texturePanelSettledMs -ge 0 -and [double]$m.texturePanelMs -eq -1) ($label + ' texture panel settles explicitly unavailable in synthetic fixture')
        Assert ([string]$m.texturePanelStatus -match 'Model source must include a package member path\.') ($label + ' texture panel states the package-member limitation')
        Assert ([string]$m.error -eq '' -and [string]$m.browserLastError -eq '' -and [string]$m.contextId -ne '') ($label + ' selection reports no probe or browser error and has a renderer context')
        Assert ([string]$m.sourcePath -match 'UNPACKED\\synthetic\\synthA\.nsbmd$' -and [string]$m.nativePath -match 'UNPACKED\\synthetic\\synthA\.nsbmd$') ($label + ' selection names the synthA native model path')
        Assert ([int]$m.pollIntervalMs -eq 2) ($label + ' measurement records its poll interval')
    }

    $classes = @($report.summary.classes)
    Assert ($classes.Count -eq 2) 'summary has one class row for cold and one for warm'
    $smallCold = @($classes | Where-Object { [string]$_.modelClass -ceq 'small' -and [string]$_.temperature -ceq 'cold' }) | Select-Object -First 1
    $smallWarm = @($classes | Where-Object { [string]$_.modelClass -ceq 'small' -and [string]$_.temperature -ceq 'warm' }) | Select-Object -First 1
    Assert ($null -ne $smallCold -and $null -ne $smallWarm) 'summary contains small cold and small warm class rows'
    foreach ($row in @($smallCold, $smallWarm)) {
        $label = [string]$row.temperature
        Assert ([int]$row.count -eq 1 -and [string]$row.modelIds[0] -ceq 'monster:9001') ($label + ' summary class row names its single model id')
        Assert ([double]$row.thumbnailVisibleMs.n -eq 1 -and [double]$row.thumbnailVisibleMs.medianMs -ge 0 -and [double]$row.firstFrameMs.n -eq 1 -and [double]$row.firstFrameMs.medianMs -gt 0 -and [double]$row.joints.medianMs -eq 1) ($label + ' summary gives count, median, min and max for timing metrics')
    }
    Assert (@($report.summary.failureTargets).Count -eq 0 -and [int]$report.selectionFailures -eq 0) 'report has no failed targets or selection failures'

    foreach ($name in @('memoryBefore', 'memoryAfterOpen', 'memoryAfterSelections', 'memoryAfterClose', 'memoryAfterCloseGc')) {
        $snapshot = $report.$name
        Assert ($null -ne $snapshot -and [long]$snapshot.workingSetBytes -gt 0 -and [int]$snapshot.handleCount -gt 0 -and [int]$snapshot.threadCount -gt 0) ('memory snapshot ' + $name + ' has working set, handle count and thread count')
    }

    Write-Output ("MODEL_TIMING_GATE_PASS|checks=" + $checks + "|seconds=" + [math]::Round($clock.Elapsed.TotalSeconds, 1))
}
finally {
    if ($env:DQIX_WORKSPACE) { Remove-Item Env:DQIX_WORKSPACE -ErrorAction SilentlyContinue }
}
