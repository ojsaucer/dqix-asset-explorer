<#
.SYNOPSIS
Names the window-capture trial-hide case, its precondition, and reports it as unproven.
.DESCRIPTION
A forced paint (WM_PRINTCLIENT) can throw for a spinner whose theme handle will not open. The capture
then hides one visible spinner at a time, retries the picture, and names the spinner that let the print
finish. No run so far has reached that branch: every capture painted on the first try, so the branch is
implemented but unproven. This script checks that the branch is still present, states how to trigger it,
and prints UNPROVEN. It never claims a pass. Its registry entry is "unverified" and it is not in the
ROM-free gate.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureViewer.cs'
if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw 'The desktop viewer source is not here.' }
$text = [IO.File]::ReadAllText($source)
$checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
Assert 'the capture takes a skip list' ($text.Contains('bool Capture(string path, List<string> skipped)'))
Assert 'the capture collects the visible spinners with a handle' ($text.Contains('control is UpDownBase') -and $text.Contains('control.Visible && control.IsHandleCreated'))
Assert 'the retry hides one spinner at a time' ($text.Contains('foreach (Control control in spinners)') -and $text.Contains('control.Visible = false;'))
Assert 'a successful retry names the spinner and the paint failure' ($text.Contains('" (paint failed: " + failure + ")"'))
Assert 'a failure with no spinner left to hide is thrown, never swallowed' ($text.Contains('hiding each spinner did not help'))
Write-Host 'UNPROVEN: the capture trial-hide branch has not run in any picture.'
Write-Host 'Precondition: DrawWindow throws while printing the window, and at least one visible UpDownBase spinner has a window handle.'
Write-Host 'Why it cannot run yet: the throw comes from a themed spinner handle that Windows fails to open. No argument or test hook makes DrawWindow throw, and every run so far painted on the first try.'
Write-Host 'To prove it: reproduce a spinner whose theme handle fails, keep it visible, and call Capture with a skip list. The step must name that spinner and still save the picture.'
Write-Host ("Checked {0} source fact(s); this case stays unproven." -f $checks)
