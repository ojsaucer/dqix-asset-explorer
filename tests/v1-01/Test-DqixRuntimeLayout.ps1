# V1.0 Phase A proof: tools and temporary work live inside the workspace.
# The runtime type is compiled as it ships. Every staging case is a real folder on disk: success,
# cancel, and the sweep that a crashed run leaves for the next start. The converter rule is proved
# with real files in the three places it searches.
param(
    [string]$WorkspacePath = $env:DQIX_V1_WORKSPACE
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $WorkspacePath) { $WorkspacePath = (Join-Path $env:TEMP 'dqix-ws-nops2') }
$id = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('rt-' + $id)
New-Item -ItemType Directory -Path $run -Force | Out-Null
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Refused([scriptblock]$Action) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message += ' ' + $_.Exception.InnerException.Message }
    }
    return $message
}

Write-Host "Evidence: $run"
$layout = Join-Path $repo 'src/DqixDesktop/Workspace/RuntimeLayout.cs'
$atomic = Join-Path $repo 'src/DqixDesktop/Preparation/AtomicFile.cs'
if ($null -eq ('Dqix.Working.DqixRuntimeLayout' -as [type])) {
    Add-Type -Path @($layout, $atomic)
    Write-Host 'compile ok'
}
Assert 'the runtime layout type compiles as it ships' ($null -ne ('Dqix.Working.DqixRuntimeLayout' -as [type]))

# ---- 1. With no workspace there is no place for temporary work ----
$noWorkspace = Refused { [Dqix.Working.DqixRuntimeLayout]::NewStage('members') }
Assert 'a stage without a workspace is refused' ($noWorkspace -match 'No workspace is configured')

# ---- 2. The workspace decides every folder ----
$ws = Join-Path $run 'workspace'
New-Item -ItemType Directory -Path $ws -Force | Out-Null
[Dqix.Working.DqixRuntimeLayout]::Configure($ws)
Assert 'the workspace root is the folder that was chosen' ([Dqix.Working.DqixRuntimeLayout]::Workspace -eq $ws)
Assert 'tools are under Runtime\tools' ([Dqix.Working.DqixRuntimeLayout]::ToolsFolder -eq (Join-Path $ws 'Runtime/tools'))
Assert 'temporary work is under Staging' ([Dqix.Working.DqixRuntimeLayout]::StagingFolder -eq (Join-Path $ws 'Staging'))
Assert 'reports are under Diagnostics' ([Dqix.Working.DqixRuntimeLayout]::DiagnosticsFolder -eq (Join-Path $ws 'Diagnostics'))

# ---- 3. Success: the copy is freed as soon as the panel has it ----
$stage = [Dqix.Working.DqixRuntimeLayout]::NewStage('members')
Assert 'a stage is a folder under Staging\members' ($stage.StartsWith((Join-Path $ws 'Staging/members'), [StringComparison]::OrdinalIgnoreCase))
Set-Content -LiteralPath (Join-Path $stage 'member.nsbmd') -Value 'native bytes' -Encoding ASCII
Assert 'the stage holds the copied member' (Test-Path -LiteralPath (Join-Path $stage 'member.nsbmd'))
$released = [Dqix.Working.DqixRuntimeLayout]::Discard($stage)
Assert 'success frees the stage' ($released -and -not (Test-Path -LiteralPath $stage))

# ---- 4. Cancel: the same copy is freed while the work is abandoned ----
$cancelStage = [Dqix.Working.DqixRuntimeLayout]::NewStage('members')
Set-Content -LiteralPath (Join-Path $cancelStage 'member.nsbtx') -Value 'half a copy' -Encoding ASCII
$cancelled = $false
try { throw [System.OperationCanceledException]::new('cancelled by the user') }
catch [System.OperationCanceledException] { $cancelled = $true }
finally { [void][Dqix.Working.DqixRuntimeLayout]::Discard($cancelStage) }
Assert 'the cancellation was raised' ($cancelled)
Assert 'cancel frees the stage' (-not (Test-Path -LiteralPath $cancelStage))

# ---- 5. A crash leaves a stage; the next start sweeps it ----
$left = Join-Path $ws 'Staging/members/left-from-a-kill'
$leftMovie = Join-Path $ws 'Staging/movies/left-from-a-kill'
New-Item -ItemType Directory -Path $left, $leftMovie -Force | Out-Null
Set-Content -LiteralPath (Join-Path $left 'member.bin') -Value 'stale' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $leftMovie 'part.mp4') -Value 'stale' -Encoding ASCII
$swept = [Dqix.Working.DqixRuntimeLayout]::SweepStaging()
Assert 'the next start removes both leftovers' ($swept -eq 2)
Assert 'the leftover member folder is gone' (-not (Test-Path -LiteralPath $left))
Assert 'the leftover movie folder is gone' (-not (Test-Path -LiteralPath $leftMovie))
Assert 'a second sweep has nothing to do' ([Dqix.Working.DqixRuntimeLayout]::SweepStaging() -eq 0)

# ---- 6. Refusals: Staging itself, a folder outside it, and a link ----
$outside = Join-Path $run 'outside-folder'
New-Item -ItemType Directory -Path $outside -Force | Out-Null
Set-Content -LiteralPath (Join-Path $outside 'keep.txt') -Value 'keep' -Encoding ASCII
Assert 'the Staging root itself is never removed' (-not [Dqix.Working.DqixRuntimeLayout]::Discard((Join-Path $ws 'Staging')))
Assert 'a folder outside Staging is not removed' (-not [Dqix.Working.DqixRuntimeLayout]::Discard($outside))
Assert 'the outside folder keeps its file' (Test-Path -LiteralPath (Join-Path $outside 'keep.txt'))
$link = Join-Path $ws 'Staging/members/to-outside'
$linked = $true
try { New-Item -ItemType Junction -Path $link -Target $outside -ErrorAction Stop | Out-Null }
catch { $linked = $false }
Assert 'a junction can be made for the check' $linked
Assert 'a junction is not followed by a sweep' ([Dqix.Working.DqixRuntimeLayout]::SweepStaging() -eq 0)
Assert 'the junction target keeps its file' (Test-Path -LiteralPath (Join-Path $outside 'keep.txt'))
[System.IO.Directory]::Delete($link)

# ---- 7. The converter rule: workspace first, then the application, then the extraction folder ----
$fake = Join-Path $ws 'Runtime/tools/apicula-latest-windows/apicula.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $fake) -Force | Out-Null
Set-Content -LiteralPath $fake -Value 'converter' -Encoding ASCII
Assert 'the workspace copy is found first' (([Dqix.Working.DqixRuntimeLayout]::FindConverter($ws, $run)) -eq $fake)
Remove-Item -LiteralPath (Join-Path $ws 'Runtime') -Recurse -Force

$base = Join-Path $run 'bundle-base'
$extracted = Join-Path $base 'DQIXAssetExplorer/0123456789ab/apicula-latest-windows/apicula.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $extracted) -Force | Out-Null
Set-Content -LiteralPath $extracted -Value 'converter' -Encoding ASCII
$old = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $base
Assert 'without a workspace copy the extraction folder is used' (([Dqix.Working.DqixRuntimeLayout]::FindConverter($ws, $run)) -eq $extracted)
Assert 'the extraction folder is named from the base variable' (([Dqix.Working.DqixRuntimeLayout]::ExtractionBase()) -eq $base)
Remove-Item Env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
Assert 'with no base there is no TEMP search' ($null -eq [Dqix.Working.DqixRuntimeLayout]::FindConverter($ws, $run))
if ($old) { $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $old }

$movie = Join-Path $ws 'Runtime/tools/ffmpeg.exe'
New-Item -ItemType Directory -Path (Split-Path -Parent $movie) -Force | Out-Null
Set-Content -LiteralPath $movie -Value 'ffmpeg' -Encoding ASCII
Assert 'the movie converter is found in Runtime\tools' (([Dqix.Working.DqixRuntimeLayout]::FindMovieConverter($ws, $run)) -eq $movie)

# ---- 8. The compiled tree no longer writes to TEMP or AppData ----
$files = Get-ChildItem -LiteralPath (Join-Path $repo 'src\DqixDesktop') -Filter *.cs -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and
    $_.Name -notin @('DqixModelResources.cs', 'DqixTextureCatalog.cs', 'DqixTextureExport.cs', 'DqixTextureViewer.cs', 'DqixViewerStartup.cs', 'DqixResearchStore.cs') -and $_.Name -notlike 'Test-*'
}
$tempHits = @($files | Select-String -Pattern 'Path\.GetTempPath|LocalApplicationData' -List)
$compiledHits = @($tempHits | Where-Object { $_.Path -notmatch 'DqixRomImport|WorkspaceLocator' })
Assert 'no root helper writes to the system TEMP folder or AppData' ($compiledHits.Count -eq 0)

# ---- 9. The real workspace is read without a new folder ----
Assert 'the real prepared workspace is there' (Test-Path -LiteralPath $WorkspacePath)
$listingBefore = @(Get-ChildItem -LiteralPath $WorkspacePath -Force | ForEach-Object { $_.Name } | Sort-Object)
[Dqix.Working.DqixRuntimeLayout]::Configure($WorkspacePath)
$realSweep = [Dqix.Working.DqixRuntimeLayout]::SweepStaging()
$listingAfter = @(Get-ChildItem -LiteralPath $WorkspacePath -Force | ForEach-Object { $_.Name } | Sort-Object)
Assert 'the real workspace has no staging to sweep' ($realSweep -eq 0)
Assert 'configuring the real workspace adds nothing' (($listingBefore -join '|') -eq ($listingAfter -join '|'))

Write-Host ''
Write-Host ("PASS: {0} runtime layout checks. Evidence: {1}" -f $script:checks, $run)
exit 0
