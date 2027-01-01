[CmdletBinding()]
param(
    [ValidateSet('handoff','layout')][string]$Mode = 'handoff',
    [string]$SourceRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($SourceRoot)) { $SourceRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
if ($Mode -eq 'handoff') {
    $appText = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src\DqixAvalonia\App.axaml.cs'))
    $discoveryText = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src\DqixAvalonia\Services\WorkspaceDiscovery.cs'))
    $handoffWired = $appText.Contains('WorkspaceDiscovery.LocateAfterPreparation(picker.WorkspacePath, picker.PreparedBuildDirectory)')
    $resolverExists = $discoveryText.Contains('LocateAfterPreparation(string? selectedWorkspace, string? preparedBuildDirectory)')
    if (-not $handoffWired -or -not $resolverExists) {
        throw 'FAIL: fresh preparation still hands the selected workspace root to startup instead of the picker-produced build directory.'
    }
} else {
    $pickerText = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src\DqixDesktop\Preparation\RomPicker.cs'))
    if (-not $pickerText.Contains('AutoSize = false, Height = 92') -or -not $pickerText.Contains('TextAlign = ContentAlignment.TopLeft')) {
        throw 'FAIL: the first-run introduction is not constrained to wrap inside the dialog at 150%.'
    }
}

$project = Join-Path $PSScriptRoot 'DqixFirstRunHandoffOffscreen\DqixFirstRunHandoffOffscreen.csproj'
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
    elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
    else { (Get-Command dotnet -ErrorAction Stop).Source }
$scratch = 'J:\dqix-first-run-handoff-' + $PID
$env:TEMP = $scratch
$env:TMP = $scratch
[void][IO.Directory]::CreateDirectory($scratch)
try {
    $log = Join-Path $scratch 'run.log'
    $priorErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet run --project $project -c Release --no-launch-profile -- $Mode $scratch\fixture *> $log
    $code = $LASTEXITCODE
    $ErrorActionPreference = $priorErrorAction
    if ($code -ne 0) {
        Get-Content -LiteralPath $log -Tail 50
        throw "First-run offscreen handoff failed (dotnet exit $code)."
    }
    Get-Content -LiteralPath $log | Where-Object { $_ -match '^(PASS:|HANDOFF_PHASE\|)' }
} finally {
    if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue }
}
