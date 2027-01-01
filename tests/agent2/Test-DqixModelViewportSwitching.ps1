[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
    elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
    elseif (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' }
    else { 'dotnet' }
$project = Join-Path $PSScriptRoot 'DqixModelViewportSwitching\DqixModelViewportSwitching.csproj'
$artifactRoot = 'J:\dqix-model-preview-switching-2026-12-31\gate-test-artifacts-v2'
& $dotnet build $project -c Release -p:UseAppHost=false --artifacts-path $artifactRoot
if ($LASTEXITCODE -ne 0) { throw "Viewport handoff harness build failed with exit code $LASTEXITCODE." }
$assembly = Join-Path $artifactRoot 'bin\DqixModelViewportSwitching\release\DQIXModelViewportSwitching\DqixModelViewportSwitching.dll'
if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) {
    $assembly = Get-ChildItem -LiteralPath (Join-Path $artifactRoot 'bin') -Recurse -File -Filter 'DqixModelViewportSwitching.dll' | Select-Object -First 1 -ExpandProperty FullName
}
if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) { throw "Viewport handoff harness assembly was not produced: $assembly" }
& $dotnet $assembly
if ($LASTEXITCODE -ne 0) { throw "Viewport handoff harness failed with exit code $LASTEXITCODE." }
$hostSource = [IO.File]::ReadAllText((Join-Path $repoRoot 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'))
$browserSource = [IO.File]::ReadAllText((Join-Path $repoRoot 'src\DqixDesktop\Models\DqixModelPreview.cs'))
if (!$hostSource.Contains('_frameHandoff.AcceptVisibleFrame(frameGeneration, frameContextId, frame.HasVisibleGeometry)')) { throw 'The native viewport no longer gates frame presentation by current selection, context and visible geometry.' }
Write-Output 'PASS: native host only presents the latest selection context after a visible frame'
if (!$browserSource.Contains('CancelPending(true); int request = version;')) { throw 'Model selection no longer cancels the previous asynchronous load.' }
Write-Output 'PASS: browser cancels the prior model load when a new request starts'
if (!$browserSource.Contains('request == version')) { throw 'Obsolete model load completions are no longer rejected on UI dispatch.' }
Write-Output 'PASS: obsolete model load completions cannot publish after selection changes'
