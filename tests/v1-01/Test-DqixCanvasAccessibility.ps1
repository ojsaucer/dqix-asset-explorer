<#
.SYNOPSIS
Regression test for D-04: the pixel canvas must not hide the controls that follow it from UI Automation.
.DESCRIPTION
Rom-free test. The app copy of DqixPixelCanvas used to answer WM_GETOBJECT with a raw UIA
provider, which replaced the canvas window's accessibility node and stopped the UIA tree right
after the canvas (sprite tools, export buttons, game font tools). This test:
- proves a form with a DqixPixelCanvas and a Button after it exposes both the canvas pane and the
  following button through UI Automation from the form window;
- guards the app source copy (src/DqixDesktop/DqixTextureViewer.cs), which is the one the exe
  compiles, against putting a raw WM_GETOBJECT provider back on DqixPixelCanvas.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
if ($null -eq ('DqixPixelCanvas' -as [type])) {
    Push-Location $repo
    try { . (Join-Path $repo 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}

$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}

# 1. Source guard on the app copy that the desktop exe compiles.
$appSourcePath = Join-Path $repo 'src\DqixDesktop\DqixTextureViewer.cs'
$appSource = [IO.File]::ReadAllText($appSourcePath)
$canvasStart = $appSource.IndexOf('public sealed class DqixPixelCanvas')
Assert 'app source contains DqixPixelCanvas' ($canvasStart -ge 0)
$canvasEnd = $appSource.IndexOf('internal sealed class DqixCanvasAccessibleObject', $canvasStart)
Assert 'app canvas has a dedicated accessible object' ($canvasEnd -gt $canvasStart)
$canvasText = $appSource.Substring($canvasStart, $canvasEnd - $canvasStart)
Assert 'app canvas does not answer window messages with a raw UIA provider' ($canvasText -notmatch 'protected\s+override\s+void\s+WndProc|UiaReturnRawElementProvider|UiaRootObjectId|IDqixRawElementProvider')
Assert 'app canvas creates the normal accessibility object' ($canvasText -match 'CreateAccessibilityInstance\s*\(\s*\)\s*\{\s*return new DqixCanvasAccessibleObject\(this\);')

# 2. Runtime UIA tree: a control after the canvas is reachable from the form window.
$form = [Windows.Forms.Form]::new()
$form.Text = 'D-04 canvas accessibility regression'
$form.StartPosition = 'Manual'
$form.Location = [Drawing.Point]::new(80, 80)
$form.Size = [Drawing.Size]::new(420, 320)
$panel = [Windows.Forms.FlowLayoutPanel]::new()
$panel.Dock = 'Fill'
$panel.FlowDirection = 'TopDown'
$canvas = [DqixPixelCanvas]::new()
$canvas.Name = 'TestCanvas'
$canvas.AccessibleName = 'TestCanvasPane'
$canvas.Size = [Drawing.Size]::new(200, 120)
$button = [Windows.Forms.Button]::new()
$button.Name = 'AfterCanvasExport'
$button.Text = 'Export after canvas'
$button.AutoSize = $true
$button.Add_Click({ $script:clicked = $true })
$panel.Controls.Add($canvas)
$panel.Controls.Add($button)
$form.Controls.Add($panel)
$script:clicked = $false
try {
    [void]$form.Show()
    [Windows.Forms.Application]::DoEvents()
    [Windows.Forms.Application]::DoEvents()
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($form.Handle)
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $foundButton = $null
    $foundCanvas = [System.Windows.Automation.AutomationElement]::FromHandle($canvas.Handle)
    foreach ($el in $all) {
        try {
            if ($el.Current.AutomationId -eq 'AfterCanvasExport' -or $el.Current.Name -eq 'Export after canvas' -or $el.Current.NativeWindowHandle -eq $button.Handle.ToInt32()) { $foundButton = $el }
        } catch { }
    }
    Assert 'canvas window has a UIA element' ($null -ne $foundCanvas)
    Assert 'button after the canvas is in the form UIA tree' ($null -ne $foundButton -and ($foundButton.Current.NativeWindowHandle -eq $button.Handle.ToInt32() -or $foundButton.Current.Name -eq 'Export after canvas' -or $foundButton.Current.AutomationId -eq 'AfterCanvasExport'))
    Assert 'button after the canvas is enabled' ($null -ne $foundButton -and $foundButton.Current.IsEnabled)
}
finally {
    $form.Close()
    $form.Dispose()
}

Write-Host ("PASS: Test-DqixCanvasAccessibility checks=" + $checks)
