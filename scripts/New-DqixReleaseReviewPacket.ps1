<# .SYNOPSIS
Creates a private, hash-pinned owner review launcher and checklist; copies no game assets.
#>
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$AppDirectory,[Parameter(Mandatory=$true)][string]$CheckpointPath,[Parameter(Mandatory=$true)][string]$OutputRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResourcePackages.ps1"
$app=Get-DqixLocalPath $AppDirectory;$checkpoint=Get-DqixLocalPath $CheckpointPath
$c=Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8|ConvertFrom-Json
if($c.SchemaVersion-ne 1 -or $c.Status-cne 'validated' -or !$c.ArtifactValidated -or $c.PublicationPerformed -or $c.CanonicalAssets-lt 1){throw 'Review requires a nonempty validated checkpoint.'}
$data=Get-DqixLocalPath $c.DataWorkspace
Confirm-DqixResourcePackages $data $c.RomSHA256 $c.ResourcePackages
$manifestPath=Get-DqixLocalPath (Join-Path $app 'release-manifest.json')
$manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
if($manifest.Kind-cne 'dqix-public-code-bundle' -or $manifest.GameAssetsIncluded -or $manifest.SourceOnly -or @($manifest.Files).Count-eq 0){throw 'Review requires an identified binary code-only bundle.'}
foreach($file in $manifest.Files){
    $path=Resolve-DqixSafeRelativePath $app $file.Path 'Review application file'
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash-ine $file.SHA256){throw 'Review application hash differs from release manifest.'}
}
if(@(Get-ChildItem -LiteralPath $app -Recurse -File).Count-ne @($manifest.Files).Count+1){throw 'Review application contains unmanifested files.'}
$root=Assert-DqixFreshOutput $OutputRoot @($app,$data,$PSScriptRoot)
[void][IO.Directory]::CreateDirectory($root)
$build=[ordered]@{SchemaVersion=1;BuildId=('release-review-'+(Get-Date -Format 'yyyyMMdd-HHmmss'));AppDirectory=$app;CheckpointPath=$checkpoint;
    ReleaseManifestSHA256=(Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash;CheckpointSHA256=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash;
    RomSHA256=$c.RomSHA256;StateRoot=(Join-Path $root 'state');ProjectsRoot=(Join-Path $root 'projects');ExportsRoot=(Join-Path $root 'exports');GameAssetsCopied=$false}
$build|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $root 'review-build.json') -Encoding UTF8
foreach($name in @('state','projects','exports')){[void][IO.Directory]::CreateDirectory((Join-Path $root $name))}
$launcher=@'
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
try {
    $build=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'review-build.json') -Raw -Encoding UTF8|ConvertFrom-Json
    . (Join-Path $build.AppDirectory 'DqixWorkspace.ps1')
    $manifestPath=Get-DqixLocalPath (Join-Path $build.AppDirectory 'release-manifest.json')
    if((Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash-ine $build.ReleaseManifestSHA256 -or
        (Get-FileHash -LiteralPath (Get-DqixLocalPath $build.CheckpointPath) -Algorithm SHA256).Hash-ine $build.CheckpointSHA256){throw 'Review build/checkpoint changed. Do not review a different build under the old ID.'}
    $manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
    foreach($file in $manifest.Files){
        $path=Resolve-DqixSafeRelativePath $build.AppDirectory $file.Path 'Review application file'
        if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash-ine $file.SHA256){throw 'Review application file changed.'}
    }
    & (Join-Path $build.AppDirectory 'Start-DqixTextureViewer.ps1') -CheckpointPath $build.CheckpointPath -Workspace (Join-Path $build.StateRoot 'workspace') -SavedSelectionDirectory (Join-Path $build.StateRoot 'selections') -CacheDirectory (Join-Path $build.StateRoot 'startup-cache') -FailureSummaryPath (Join-Path $build.StateRoot 'startup-failure.txt')
} catch { Write-Error $_ -ErrorAction Continue; Read-Host 'Review could not start. Press Enter to close'|Out-Null;exit 1 }
'@
$launcher|Set-Content -LiteralPath (Join-Path $root 'Open-Review.ps1') -Encoding UTF8
'@echo off' + "`r`n" + 'powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Open-Review.ps1"' + "`r`n" |Set-Content -LiteralPath (Join-Path $root 'Open-Review.cmd') -Encoding ASCII
$checklist=@'
# Owner release review

Build: **BUILD_ID**. Manifest: `MANIFEST_HASH`.

1. Close any earlier viewer normally. Double-click **Open-Review.cmd** beside this
   file. No ROM picker, extraction or network should be needed. Cancel and report
   if it requests preparation. Do not delete caches or change manifests.
2. Complete each row and reply **Pass / Fail / Skipped**, with Windows version,
   resolution, monitor count and actual Windows display scale. Record exact error
   text and clicks/keys; attach a screenshot for a visual failure. Do not guess Pass.
3. This uses separately pinned application bytes and the completed fresh-ROM data.
   Selections, startup cache, diagnostics and projects use this review folder. Model
   viewing may populate the prepared workspace's disposable model cache; source game
   bytes are never modified. No private project is automatically opened.

| ID | Check |
|---|---|
| Startup | Launch twice. Note loading feedback and time to useful results separately. No setup prompt, silent exit or error. |
| Browse | Visit all six sections (Ctrl+1..6), search/clear, select rows, toggle list/grid and return. Selection and preview must agree. |
| Fonts | Clear search; Ctrl+5 must show 539 entries without a crash. Select a nonblank glyph, zoom, search, pick and export into this folder's **exports** directory. Background transparency and native dimensions must remain intact. White masks must not be described as game colors or verified Unicode. |
| Symbols | Clear search; Ctrl+6/Battle UI must show 53 identities. Select windata3-v001 and obj-bt3-en-cell021, preview and export the current PNG into **exports**. Candidate/not-admitted palette warnings must remain visible and in exported metadata. Do not mark this as runtime-palette proof. |
| Keyboard | Tab/Shift+Tab and Ctrl+1..6 work, focus stays visible. In search, type two words, press Ctrl+Backspace, then repeat with a selection: no odd DEL character or crash. |
| Speed | Compare sprite 1x/Normal, 4x and 8x. Steps must be distinctly faster; report any stalled animation. Model playback should remain usable. |
| Resize | Resize and drag splitters with a model selected, especially below a 256x192 viewport. No crop/jump; model stays centered. Repeat in full-surface mode if used. |
| Scene/theme | Switch dark/light themes; open an area/scene window from Maps/Models. Report actual geometry or the exact unavailable/error reason. Watch for the old preview/library strip artifact. |
| Research | Under **projects** in this review folder, create a new project. Try Guided help / Explain it simply. Create a clearly hypothetical proposal, save, add a local review, use Show review history, close/reopen explicitly, and export metadata into **exports**. Reviewer/rationale/time persist; guesses/citations/local review must not become verified semantics or upstream acceptance. |
| Cancel close | With an unsaved research phrase, switch to Models/grid while thumbnails load; close and choose Cancel. Viewer, draft and thumbnails must stay usable. Then save and close normally. |
| DPI 150% | At real Windows 150% scale, reopen and check navigation labels, Fonts/Battle UI tools, keyboard focus and resizing. No clipped labels/unreachable buttons. |
| DPI 200% | Repeat at real Windows 200%, then restore your original scale. Browser zoom is not a substitute. Mark Skipped if you cannot change scale. |

Screen reader: test only if you use one; otherwise report untested. Independent
second-person research review remains distinct from the owner's UI review.

Reply template:
```text
Build: BUILD_ID
Windows / resolution / scale / monitor count:
Startup (first/second timing):
Browse:
Fonts:
Symbols:
Keyboard:
Speed:
Resize:
Scene/theme:
Research:
Cancel close:
DPI 150% / 200%:
Screen reader (or untested):
For each failure: exact actions, expected, actual/message, repeatability, screenshot.
```

Keep ROMs, extracted resources, images, caches, project exports and unreviewed logs
private. This folder includes local paths; it is not a public release asset.
'@
$checklist.Replace('BUILD_ID',$build.BuildId).Replace('MANIFEST_HASH',$build.ReleaseManifestSHA256)|Set-Content -LiteralPath (Join-Path $root 'REVIEW.md') -Encoding UTF8
[pscustomobject]@{BuildId=$build.BuildId;Directory=$root;Launcher=(Join-Path $root 'Open-Review.cmd');Checklist=(Join-Path $root 'REVIEW.md');ReleaseManifestSHA256=$build.ReleaseManifestSHA256;CheckpointSHA256=$build.CheckpointSHA256}
