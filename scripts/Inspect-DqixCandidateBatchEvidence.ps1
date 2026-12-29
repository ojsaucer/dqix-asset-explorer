[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ArtifactDirectory,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$ContextListPath,
    [Parameter(Mandatory = $true)][string]$OutputJson
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$contextNames = @(Get-Content -LiteralPath $ContextListPath -Raw -Encoding UTF8 | ConvertFrom-Json)
if ($contextNames.Count -eq 1 -and $contextNames[0] -is [Array]) { $contextNames = @($contextNames[0]) }
if ($contextNames.Count -eq 0) { throw 'Context list is empty.' }
$runFiles = @(Get-ChildItem -LiteralPath $ArtifactDirectory -File -Filter 'candidate-pair-run-*.json' | Sort-Object Name)
if ($runFiles.Count -lt 3) { throw "Need at least 3 paired sample results; found $($runFiles.Count)." }
$runs = @($runFiles | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json })
$apTimes = @($runs | ForEach-Object { [double]$_.apiculaTotalMilliseconds } | Sort-Object)
$nativeTimes = @($runs | ForEach-Object { [double]$_.nativeTotalMilliseconds } | Sort-Object)
$runSummaries = New-Object 'System.Collections.Generic.List[object]'
for ($i = 0; $i -lt $runs.Count; $i++) {
    $run = $runs[$i]
    $runContexts = @($run.contexts | ForEach-Object { [string]$_.context })
    if ($run.contextCount -ne $contextNames.Count -or (($runContexts -join "`n") -cne ($contextNames -join "`n"))) {
        throw "Run $($i + 1) did not use the committed context list in the same order."
    }
    $apPngs = 0; $nativePngs = 0; $matchedNames = 0; $equalPixels = 0; $missing = 0; $extra = 0; $different = 0
    foreach ($context in $run.contexts) {
        $apPngs += @($context.apicula.pngs).Count
        $nativePngs += @($context.native.pngs).Count
        $matchedNames += @($context.parity.pixelComparisons).Count
        $equalPixels += @($context.parity.pixelComparisons | Where-Object { $_.equal }).Count
        $missing += @($context.parity.missingFromNative).Count
        $extra += @($context.parity.extraInNative).Count
        $different += @($context.parity.pixelComparisons | Where-Object { !$_.equal }).Count
    }
    if ($missing -ne 0 -or $extra -ne 0 -or $different -ne 0 -or $apPngs -ne $nativePngs) {
        throw "Run $($i + 1) has a name/count/pixel mismatch: apicula=$apPngs native=$nativePngs missing=$missing extra=$extra different=$different."
    }
    $runSummaries.Add([ordered]@{
        run = $i + 1; contextCount = $run.contextCount; patternAnimationContexts = $run.patternAnimationContexts
        apiculaMilliseconds = $run.apiculaTotalMilliseconds; nativeMilliseconds = $run.nativeTotalMilliseconds
        apiculaPngs = $apPngs; nativePngs = $nativePngs; matchedNames = $matchedNames
        pixelEqual = $equalPixels; missing = $missing; extra = $extra; pixelDifferent = $different
        peakTempBytesObserved = $run.peakTempBytesObserved
        resultPath = [IO.Path]::GetFileName($runFiles[$i].Name)
    })
}
$summary = [ordered]@{
    schemaVersion = 1; kind = 'dqix-candidate-batch-paired-evidence'; measuredAtUtc = [DateTime]::UtcNow.ToString('o')
    contextListPath = [IO.Path]::GetFileName($ContextListPath); contextCount = $contextNames.Count
    inputWorkspace = [IO.Path]::GetFullPath($Workspace); sampleScope = 'bounded candidate conversion/decode and PNG-write window; scan/selection and full 2D stage excluded'
    apicula = [ordered]@{ medianMilliseconds = $apTimes[[int][Math]::Floor($apTimes.Count / 2)]; minMilliseconds = $apTimes[0]; maxMilliseconds = $apTimes[-1]; spreadMilliseconds = $apTimes[-1] - $apTimes[0] }
    native = [ordered]@{ medianMilliseconds = $nativeTimes[[int][Math]::Floor($nativeTimes.Count / 2)]; minMilliseconds = $nativeTimes[0]; maxMilliseconds = $nativeTimes[-1]; spreadMilliseconds = $nativeTimes[-1] - $nativeTimes[0] }
    outputParity = [ordered]@{ pngsPerPath = $runSummaries[0].apiculaPngs; matchedNames = $runSummaries[0].matchedNames; pixelEqual = $runSummaries[0].pixelEqual; missing = 0; extra = 0; pixelDifferent = 0 }
    runs = $runSummaries.ToArray()
}
$parent = Split-Path -Parent ([IO.Path]::GetFullPath($OutputJson))
[void][IO.Directory]::CreateDirectory($parent)
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
Write-Output ("PASS: {0} paired runs, {1} contexts each, Apicula median {2} ms, native median {3} ms, {4}/{4} PNGs pixel-equal." -f $runs.Count, $contextNames.Count, $summary.apicula.medianMilliseconds, $summary.native.medianMilliseconds, $summary.outputParity.pixelEqual)
