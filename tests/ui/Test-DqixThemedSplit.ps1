# The themed splitter is painted from the resize handler, and GDI+ refuses a bar with no room: the
# error was "A generic error occurred in GDI+" at SplitContainer.RepaintSplitterRect inside OnResize.
# This test builds the control with no window shown and resizes it through that same handler, so the
# guard is proved where the fault was seen. No window is shown and no desktop is touched.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$source = Join-Path $repo 'src/DqixDesktop/Shell/DqixThemedSplit.cs'
if ($null -eq ('DqixThemedSplit' -as [type])) {
    Add-Type -Path $source -ReferencedAssemblies System.Windows.Forms, System.Drawing
}
$type = 'DqixThemedSplit' -as [type]
Assert 'the splitter control compiles as it ships' ($null -ne $type)

$resize = $type.GetMethod('OnResize', [Reflection.BindingFlags]'Instance,NonPublic')
Assert 'the control handles its own resize' ($null -ne $resize)

# A hidden control with no room: the case that threw before the guard.
$split = [Activator]::CreateInstance($type)
Assert 'the control is created with no window shown' (-not $split.IsHandleCreated)
$refused = $null
try {
    # Windows keeps a width floor, but a zero height is kept as asked, so this is the no-room case.
    $split.Size = New-Object System.Drawing.Size(0, 0)
    Assert 'the control reports no room' ($split.Height -eq 0)
    $resize.Invoke($split, @([EventArgs]::Empty)) | Out-Null
} catch { $refused = $_.Exception }
if ($refused -and $refused.InnerException) { $refused = $refused.InnerException }
Assert 'a resize with no room does not throw' ($null -eq $refused)
Assert 'the guard recorded the dropped resize' ($split.NoRoomResizes -ge 1)
$split.Size = New-Object System.Drawing.Size(1, 1)
$resize.Invoke($split, @([EventArgs]::Empty)) | Out-Null

# The same at the smallest size Windows allows, and with one pane squeezed to nothing.
try {
    $split.Size = New-Object System.Drawing.Size(120, 4)
    $resize.Invoke($split, @([EventArgs]::Empty)) | Out-Null
} catch { $refused = $_.Exception }
if ($refused -and $refused.InnerException) { $refused = $refused.InnerException }
Assert 'a squeezed or empty control does not throw' ($null -eq $refused)
Assert 'GDI+ refused no paint on a full-size control' ($split.RefusedPaints -eq 0)
$noRoom = $split.NoRoomResizes
$split.Size = New-Object System.Drawing.Size(400, 300)
$resize.Invoke($split, @([EventArgs]::Empty)) | Out-Null
Assert 'a normal resize is not dropped' ($split.NoRoomResizes -eq $noRoom)

# A normal size still lays out, so the guard did not disable the resize itself.
$split.Size = New-Object System.Drawing.Size(400, 300)
$split.Orientation = [System.Windows.Forms.Orientation]::Vertical
$split.SplitterDistance = 150
$resize.Invoke($split, @([EventArgs]::Empty)) | Out-Null
Assert 'a normal resize keeps the splitter distance' ($split.SplitterDistance -eq 150)
Assert 'the panes are still laid out' (($split.Panel1.Width -gt 0) -and ($split.Panel2.Width -gt 0))

# The colour path is unchanged: an empty colour keeps the system look, a set colour is kept.
Assert 'an empty colour keeps the system look' ($split.SplitterColor -eq [System.Drawing.Color]::Empty)
$split.SplitterColor = [System.Drawing.Color]::FromArgb(32, 32, 32)
Assert 'a set colour is kept' ($split.SplitterColor -eq [System.Drawing.Color]::FromArgb(32, 32, 32))
$split.Dispose()

Write-Host ''
Write-Host ("PASS: {0} themed splitter checks, with no window shown" -f $script:checks)
exit 0
