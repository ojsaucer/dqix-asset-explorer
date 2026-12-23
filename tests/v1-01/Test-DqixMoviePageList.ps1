[CmdletBinding()]
param(
    [string]$Build = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f')
)
# Proves the real MoviesPage, hosted in a tab of the accept size, fills the tab and shows a usable
# list with all six catalog movies and a working selector.
#
# Reproduces the fault measured on 8d4dd75: MoviesPage had no Dock = Fill, so it stayed at the
# Windows Forms UserControl default of 150x150 inside its tab. The right-docked 340 px stage then
# left the split container and its movie list with a negative width, so the list could not be seen
# and only the auto-selected first movie (a006407) was named in the status line. The checks below
# fail on that build and pass once the page fills its tab.
#
# No window is shown: the form and its handles exist hidden. No ROM is read and the accepted
# workspace is never written. A stub decoder answers the two capability probes and holds its pipe,
# so the test needs no FFmpeg binary.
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

if (-not (Test-Path -LiteralPath $Build)) {
    Write-Host ("NOT RUN: the accepted clean reference build is not on this machine: " + $Build)
    Write-Host 'Pass -Build <prepared build folder> to run these checks.'
    exit 2
}

$expectedIds = @('a006407', 'a006408', 'a006409', 'a006410', 'a006411', 'a006412')
$expectedFiles = @('TD_nouhin_DS_form.mods', 'to_be_conteinued_A.mods', 'to_be_conteinued_B.mods',
    'xenlon_DR_henshu_DS.mods', 'xenlon_OP_A.mods', 'xenlon_OP_B.mods')
$expectedRates = @(12.0, 15.0, 15.0, 12.0, 12.0, 12.0)

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-page-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$stub = Join-Path $fixture 'stub-ffmpeg.exe'
$oldFfmpeg = $env:DQIX_FFMPEG
$oldHold = $env:STUB_HOLD
$form = $null; $page = $null
try {
    Add-Type -TypeDefinition @'
using System;
using System.Threading;
public static class PageStubFfmpeg
{
    public static int Main(string[] args)
    {
        if (Array.IndexOf(args, "-version") >= 0) { Console.WriteLine("ffmpeg version stub"); return 0; }
        if (Array.IndexOf(args, "-decoders") >= 0) { Console.WriteLine(" V....D mobiclip  MobiClip video"); return 0; }
        if (Array.IndexOf(args, "-formats") >= 0) { Console.WriteLine(" DE mods  MobiClip video"); return 0; }
        int hold = int.Parse(Environment.GetEnvironmentVariable("STUB_HOLD") ?? "0");
        if (hold > 0) Thread.Sleep(hold);
        return 0;
    }
}
'@ -OutputAssembly $stub -OutputType ConsoleApplication
    $env:DQIX_FFMPEG = $stub
    $env:STUB_HOLD = '0'
    [DqixMovieTools]::Forget()
    [DqixMovieTools]::UseWorkspace($fixture)

    $form = New-Object Windows.Forms.Form
    $form.ClientSize = New-Object Drawing.Size(1200, 800)
    $tabs = New-Object Windows.Forms.TabControl
    $tabs.Dock = [Windows.Forms.DockStyle]::Fill
    $tab = New-Object Windows.Forms.TabPage
    $tab.Text = 'Movies'
    $tab.Size = New-Object Drawing.Size(1160, 720)
    $page = New-Object Dqix.Working.MoviesPage
    $page.SetWorkspace($Build)
    $tab.Controls.Add($page)
    $tabs.TabPages.Add($tab)
    $form.Controls.Add($tabs)
    # Create the hidden handles so a worker can marshal back to the page; never Show.
    $null = $form.Handle; $null = $tabs.Handle; $null = $tab.Handle; $null = $page.Handle
    $tab.PerformLayout()

    $split = $null
    foreach ($child in $page.Controls) { if ($child -is [Windows.Forms.SplitContainer]) { $split = $child } }
    Check 'the page has its split container' ($null -ne $split) 'no SplitContainer child'
    if ($split -ne $null) {
        # On a shown window the form's Shown event sets this flag. There is no shown window here,
        # so the flag is set directly to let the real split lay out its panes as it does on screen.
        $field = $split.GetType().GetField('windowShown', [Reflection.BindingFlags]'NonPublic,Instance')
        if ($field -ne $null) { $field.SetValue($split, $true) }
    }
    $page.PerformLayout()
    if ($split -ne $null) { $split.PerformLayout() }

    $list = $page.Controls.Find('MovieList', $true)
    $details = $page.Controls.Find('MovieDetails', $true)
    $status = $page.Controls.Find('MovieStatus', $true)
    $playButton = $page.Controls.Find('PlayMovie', $true)
    $playerControl = $page.Controls.Find('MoviePlayer', $true)
    Check 'the page still has its named controls' ($list.Length -eq 1 -and $details.Length -eq 1 -and $status.Length -eq 1 -and $playButton.Length -eq 1 -and $playerControl.Length -eq 1) 'a named control is missing'
    if ($list.Length -ne 1 -or $details.Length -ne 1 -or $status.Length -ne 1 -or $playButton.Length -ne 1 -or $playerControl.Length -ne 1) { throw 'The named controls are missing.' }
    $list = $list[0]; $details = $details[0]; $status = $status[0]; $playButton = $playButton[0]; $playerControl = $playerControl[0]

    Check 'the page docks to fill its tab' ($page.Dock -eq [Windows.Forms.DockStyle]::Fill) ("Dock=" + $page.Dock)
    Check 'the page takes the tab size, not the 150x150 default' ($page.Width -eq $tab.ClientSize.Width -and $page.Height -eq $tab.ClientSize.Height -and $page.Width -gt 600 -and $page.Height -gt 400) ("page=" + $page.Size + " tabClient=" + $tab.ClientSize)
    Check 'the movie list has a visible column and room for all six rows' ($list.Width -gt 0 -and $list.Height -ge (6 * $list.ItemHeight)) ("list=" + $list.Bounds + " itemHeight=" + $list.ItemHeight)

    $page.EnsureLoaded()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 20 -and $list.Items.Count -eq 0) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 20
    }
    [Windows.Forms.Application]::DoEvents()
    Check 'the page lists six movies from the catalog' ($list.Items.Count -eq 6) ("items=" + $list.Items.Count + " status=" + $status.Text)

    $ids = @()
    foreach ($item in $list.Items) {
        $text = [string]$item
        $ids += ($text -split '\s{2}')[0]
    }
    Check 'the page movie list holds all six catalog ids, not just one' ($list.Items.Count -eq 6 -and (@(Compare-Object $expectedIds $ids).Count -eq 0)) ("ids=" + ($ids -join ','))

    $shownEach = $true
    for ($i = 0; $i -lt $expectedIds.Count; $i++) {
        $list.SelectedIndex = $i
        [Windows.Forms.Application]::DoEvents()
        $firstLine = ($details.Text -split "`r?`n")[0]
        $selected = $page.GetType().GetMethod('Selected', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($page, @())
        $ok = $firstLine -like ('*\' + $expectedFiles[$i]) -and $selected -ne $null -and $selected.Id -eq $expectedIds[$i] -and $status.Text -like ('*' + $expectedFiles[$i] + '*')
        if (-not $ok) {
            $shownEach = $false
            Write-Host ("  selection " + $i + " failed: details=" + $firstLine + " status=" + $status.Text)
        }
    }
    Check 'selecting each of the six rows details that movie' $shownEach 'one or more rows did not update details and status'

    # The chosen row is the one the player receives. The stub holds the pipe long enough to read
    # the player's rate and sentence, and is stopped straight away.
    $env:STUB_HOLD = '5000'
    $playSelected = $page.GetType().GetMethod('PlaySelected', [Reflection.BindingFlags]'NonPublic,Instance')
    $list.SelectedIndex = 1
    [Windows.Forms.Application]::DoEvents()
    Check 'Play is enabled for the chosen row' $playButton.Enabled 'Play is disabled'
    $playSelected.Invoke($page, @())
    $player = [DqixMoviePlayer]$playerControl
    $ok = $player.Rate -eq $expectedRates[1] -and $player.StatusText -like '*to_be_conteinued_A.mods*'
    Check 'the chosen row (a006408) is the movie handed to the player at 15 fps' $ok ("rate=" + $player.Rate + " status=" + $player.StatusText)
    $player.Stop()
    $list.SelectedIndex = 0
    [Windows.Forms.Application]::DoEvents()
    $playSelected.Invoke($page, @())
    $ok = $player.Rate -eq $expectedRates[0] -and $player.StatusText -like '*TD_nouhin_DS_form.mods*'
    Check 'changing the selector to a006407 previews that movie at 12 fps' $ok ("rate=" + $player.Rate + " status=" + $player.StatusText)
    $player.Stop()
}
finally {
    if ($page -ne $null) { try { $page.Dispose() } catch { } }
    if ($form -ne $null) { try { $form.Dispose() } catch { } }
    $env:DQIX_FFMPEG = $oldFfmpeg
    $env:STUB_HOLD = $oldHold
    [DqixMovieTools]::Forget()
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
