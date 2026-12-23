[CmdletBinding()]
param()
# Proves the Movies preview keeps the movie's 4:3 aspect by default, offers Fill and 1:1, and
# gives the stage a clamped, remembered width.
#
# The frame maths is pure: 256x192 is 4:3, so Fit must choose the largest 4:3 box inside the panel
# and centre it. Fill must use the whole panel. 1:1 must use the native 256x192 pixels. The page
# checks use a hidden form only; no window is shown and no prepared build or ROM is needed.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$DqixCompileExtras = @('src\DqixDesktop\Shell\MovieListing.cs', 'src\DqixDesktop\Shell\MoviesPage.cs', 'src\DqixDesktop\Shell\DqixThemedSplit.cs')
. .\scripts\CompileAll2.ps1 | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) }
    else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

function Box($panelWidth, $panelHeight, $mode) {
    return [DqixMoviePlayer]::FrameBox((New-Object Drawing.Size($panelWidth, $panelHeight)), 256, 192, $mode)
}

$fit = Box 340 300 ([DqixMoviePreviewScale]::Fit)
Check 'Fit in 340x300 gives the largest 4:3 box, 340x255, centred at y=22' ($fit.X -eq 0 -and $fit.Y -eq 22 -and $fit.Width -eq 340 -and $fit.Height -eq 255) ("box=" + $fit)
$fit = Box 200 400 ([DqixMoviePreviewScale]::Fit)
Check 'Fit in 200x400 gives 200x150, centred at y=125' ($fit.X -eq 0 -and $fit.Y -eq 125 -and $fit.Width -eq 200 -and $fit.Height -eq 150) ("box=" + $fit)
$fit = Box 340 192 ([DqixMoviePreviewScale]::Fit)
Check 'Fit in 340x192 gives the native 256x192, centred at x=42' ($fit.X -eq 42 -and $fit.Y -eq 0 -and $fit.Width -eq 256 -and $fit.Height -eq 192) ("box=" + $fit)
$fit = Box 100 100 ([DqixMoviePreviewScale]::Fit)
Check 'Fit in 100x100 gives 100x75, centred at y=12' ($fit.X -eq 0 -and $fit.Y -eq 12 -and $fit.Width -eq 100 -and $fit.Height -eq 75) ("box=" + $fit)
$fill = Box 340 300 ([DqixMoviePreviewScale]::Fill)
Check 'Fill uses the whole panel' ($fill.X -eq 0 -and $fill.Y -eq 0 -and $fill.Width -eq 340 -and $fill.Height -eq 300) ("box=" + $fill)
$one = Box 340 300 ([DqixMoviePreviewScale]::OneToOne)
Check '1:1 uses the native 256x192, centred at (42,54)' ($one.X -eq 42 -and $one.Y -eq 54 -and $one.Width -eq 256 -and $one.Height -eq 192) ("box=" + $one)
$empty = Box 0 300 ([DqixMoviePreviewScale]::Fit)
Check 'a zero panel gives an empty box' ($empty.Width -eq 0 -and $empty.Height -eq 0) ("box=" + $empty)

$player = New-Object DqixMoviePlayer
try {
    Check 'the preview starts in Fit mode' ($player.PreviewScale -eq [DqixMoviePreviewScale]::Fit) ("mode=" + $player.PreviewScale)
    $player.PreviewScale = [DqixMoviePreviewScale]::Fill
    Check 'the preview accepts Fill mode' ($player.PreviewScale -eq [DqixMoviePreviewScale]::Fill) ("mode=" + $player.PreviewScale)
    Check 'the preview starts without a movie and not paused' (-not $player.HasMovie -and -not $player.Paused -and $player.PositionSeconds -eq 0) ("hasMovie=" + $player.HasMovie + " paused=" + $player.Paused)
    Check 'seeking without a movie is refused by name' ($player.Seek(1) -eq 'No movie is loaded.') ($player.Seek(1))
}
finally { $player.Dispose() }

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-aspect-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$form = $null; $page = $null
try {
    $form = New-Object Windows.Forms.Form
    $form.ClientSize = New-Object Drawing.Size(1200, 800)
    $tabs = New-Object Windows.Forms.TabControl
    $tabs.Dock = [Windows.Forms.DockStyle]::Fill
    $tab = New-Object Windows.Forms.TabPage
    $tab.Text = 'Movies'
    $tab.Size = New-Object Drawing.Size(1160, 720)
    $page = New-Object Dqix.Working.MoviesPage
    $page.LayoutDirectory = $fixture
    $tab.Controls.Add($page)
    $tabs.TabPages.Add($tab)
    $form.Controls.Add($tabs)
    $null = $form.Handle; $null = $tabs.Handle; $null = $tab.Handle; $null = $page.Handle
    $tab.PerformLayout()
    $split = $null
    foreach ($child in $page.Controls) { if ($child -is [Windows.Forms.SplitContainer]) { $split = $child } }
    if ($split -ne $null) {
        $field = $split.GetType().GetField('windowShown', [Reflection.BindingFlags]'NonPublic,Instance')
        if ($field -ne $null) { $field.SetValue($split, $true) }
    }
    $page.PerformLayout()
    if ($split -ne $null) { $split.PerformLayout() }

    $splitter = $page.Controls.Find('MovieStageSplitter', $true)
    $scale = $page.Controls.Find('MovieScaleMode', $true)
    Check 'the page has a stage splitter and a preview mode selector' ($splitter.Length -eq 1 -and $scale.Length -eq 1) ("splitter=" + $splitter.Length + " scale=" + $scale.Length)
    $pauseButton = $page.Controls.Find('PauseMovie', $true)
    $seekBar = $page.Controls.Find('MovieSeek', $true)
    $positionLabel = $page.Controls.Find('MoviePosition', $true)
    Check 'the page has pause, seek and position controls' ($pauseButton.Length -eq 1 -and $seekBar.Length -eq 1 -and $positionLabel.Length -eq 1) ("pause=" + $pauseButton.Length + " seek=" + $seekBar.Length + " position=" + $positionLabel.Length)
    $missing = @([Dqix.Working.MoviesPage]::MissingControls($page.ControlReport()))
    Check 'the movie control report lists every required control' ($missing.Count -eq 0) ($missing -join ',')
    if ($splitter.Length -eq 1) {
        $splitter = $splitter[0]
        Check 'the stage splitter has a usable minimum and leaves the list room' ($splitter.MinSize -eq 160 -and $splitter.MinExtra -eq 240) ("MinSize=" + $splitter.MinSize + " MinExtra=" + $splitter.MinExtra)
    }
    if ($scale.Length -eq 1) {
        $scale = $scale[0]
        Check 'the preview selector offers Fit, Fill and 1:1' ($scale.Items.Count -eq 3 -and $scale.Items[0] -eq 'Fit' -and $scale.Items[1] -eq 'Fill' -and $scale.Items[2] -eq '1:1') (($scale.Items | ForEach-Object { [string]$_ }) -join ',')
    }
    Check 'the stage starts at 340 px' ($page.StageWidth -eq 340) ("width=" + $page.StageWidth)
    $page.StageWidth = 420
    Check 'the stage width can be set to 420 px' ($page.StageWidth -eq 420) ("width=" + $page.StageWidth)
    $list = $page.Controls.Find('MovieList', $true)
    Check 'the movie list keeps at least 240 px beside the stage' ($list.Length -eq 1 -and $list[0].Width -ge 240) ("list=" + $list[0].Bounds)
    $page.StageWidth = 10
    Check 'the stage width cannot be dragged below 160 px' ($page.StageWidth -eq 160) ("width=" + $page.StageWidth)
    $page.StageWidth = 10000
    $maximum = $page.ClientSize.Width - 240 - $splitter.Width
    Check 'the stage width is clamped so the list keeps 240 px' ($page.StageWidth -le $maximum -and $page.StageWidth -ge 160) ("width=" + $page.StageWidth + " max=" + $maximum)
    $page.StageWidth = 420
    $page.Dispose(); $page = $null
    $form.Dispose(); $form = $null

    $form = New-Object Windows.Forms.Form
    $form.ClientSize = New-Object Drawing.Size(1200, 800)
    $page = New-Object Dqix.Working.MoviesPage
    $page.LayoutDirectory = $fixture
    $form.Controls.Add($page)
    $null = $form.Handle; $null = $page.Handle
    $page.PerformLayout()
    Check 'the stage width is remembered in the layout folder' ($page.StageWidth -eq 420) ("width=" + $page.StageWidth)
}
finally {
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
