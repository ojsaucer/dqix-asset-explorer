<#
.SYNOPSIS
Checks the one context-aware Export toolbar control and the hidden page export buttons.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses a tiny generated PNG fixture only:
no ROM, checkpoint or owner workspace is read or changed. The owned window is shown off screen
so the active page and tab state are real; no window appears on the desktop. The test proves
that the Export control sits on the toolbar row between Focus preview and Refresh, that every
page export button is hidden behind it, that the offered items follow the page and the current
selection, and that each offered item asks the existing export button handler for that action.
The exporter behind each handler is proved by the other ROM-free suites (for example
Test-DqixPreviewBackground.ps1 for the preview export); this suite proves the menu path asks
the same handler and never opens a dialog of its own.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
. "$PSScriptRoot\DqixTestOutput.ps1"
if(!('DqixTextureViewer' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
$ownTestRoot=$false
if(!$TestRoot){$TestRoot=Get-DqixTestRoot 'em';$ownTestRoot=$true}
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$true})
    Write-Host "PASS: $Name"
}
function Field($Object,[string]$Name){return ,$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)}
function Pump([scriptblock]$Ready,[string]$What,[int]$TimeoutSeconds=60){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt $TimeoutSeconds){throw "Timed out: $What"}
        Start-Sleep -Milliseconds 20
    }while($true)
}
function ClickMenuItem($Item){
    [void]$Item.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Item,@([EventArgs]::Empty))
}
$viewer=$null
$library=$null
try{
    $fixture="$run\fixture"
    $assets=@()
    foreach($i in 1..12){
        $path=Join-Path $fixture ("synthetic-{0}.png" -f $i)
        $bitmap=[Drawing.Bitmap]::new(4,4,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try{$bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,($i*20),40,60));$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
        $pixels=[DqixTextureCatalog]::Read($path)
        $assets+=[pscustomobject]@{AssetId=("asset:synthetic-{0}" -f $i);SourceTexture=("Synthetic texture {0}" -f $i);PixelHash=$pixels.Hash;Path=$path;ThumbnailPath=$path;Category='Test';Width='4';Height='4';OccurrenceCount=$(if($i -eq 1){'1'}else{'0'})}
    }
    $occurrence=[pscustomobject]@{AssetId='asset:synthetic-1';CanonicalPath=(Join-Path $fixture 'synthetic-1.png');Source='fixture';Kind='tile';SourcePath=(Join-Path $fixture 'source.bin')}
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets,[Management.Automation.PSObject[]]@($occurrence),$fixture,[string[]]@())
    [Windows.Forms.Application]::EnableVisualStyles()
    $viewer=[DqixTextureViewer]::new($library,(Join-Path $run 'selections'))
    $viewer.SuppressErrorDialogs=$true
    $viewer.StartPosition=[Windows.Forms.FormStartPosition]::Manual
    $viewer.Location=[Drawing.Point]::new(-20000,-20000)
    $viewer.ShowInTaskbar=$false
    $viewer.Show()
    Pump { $viewer.ActiveSection -eq 'All Files' } 'default All Files section' 60
    function Ctl([string]$Name){ $f=$viewer.Controls.Find($Name,$true); if($f.Length -eq 0){return $null}; return $f[0] }
    function ExportItems { return @((Field $viewer 'exportMenu').Items | Where-Object { $_ -is [Windows.Forms.ToolStripMenuItem] }) }
    function ExportTexts { $viewer.RefreshExportMenu(); return @((ExportItems) | ForEach-Object { $_.Text }) }

    # The page opens on All Files with no workspace, so nothing applies yet.
    Assert 'On All Files with nothing selected the Export menu says no export applies' ((@(ExportTexts) -join '|') -eq 'No export applies to the current selection.')

    $viewer.NavigateTo('Textures')
    Pump { $viewer.ActiveSection -eq 'Textures' -and $viewer.PageReady -and $viewer.InspectorReady } 'Textures page' 60

    $toolbar=Field $viewer 'mainToolbar'
    $toolbarNames=@($toolbar.Controls | ForEach-Object { $_.Name })
    $export=Ctl 'ToolbarExport'
    $previewIndex=[Array]::IndexOf($toolbarNames,'ToolbarFocusPreview')
    Assert 'The one Export control is on the page toolbar next to Focus preview and Refresh' (
        $null -ne $export -and $export.Visible -and $export.Parent -eq $toolbar -and
        $previewIndex -ge 0 -and $toolbarNames[$previewIndex+1] -eq 'ToolbarExport' -and $toolbarNames[$previewIndex+2] -eq 'ToolbarRefresh')

    $hidden=@('ExportOriginals','ExportPreview','ExportGltf','ExportObj','ExportGlb','ExportCurrentSpritePng','ExportAnimatedGif')
    $visibleOld=@($hidden | Where-Object { $c=Ctl $_; $null -ne $c -and $c.Visible })
    Assert 'The old page export buttons still exist for their handlers but are hidden behind the Export control' (
        $visibleOld.Count -eq 0 -and @($hidden | Where-Object { $null -eq (Ctl $_) }).Count -eq 0 -and (Ctl 'ExportOriginals').Text -eq 'Export selected PNGs...')

    Assert 'With no image selected the Export menu offers only the page preview export' (
        ($viewer.Selection.Count -eq 0) -and ((@(ExportTexts) -join '|') -eq 'Texture preview...'))

    $grid=Ctl 'Textures'
    $grid.Rows[0].Cells[0].Value=$true
    [Windows.Forms.Application]::DoEvents()
    Pump { $viewer.Selection.Count -eq 1 } 'one selected image' 30
    Assert 'Selecting an image adds its selection export to the Export menu' (
        ((@(ExportTexts) -join '|') -eq 'Selected PNGs...|Texture preview...') -and
        $export.AccessibleDescription -eq '2 exports apply to Textures with the current selection.')

    $script:asked=@()
    $viewer.ExportMenuInvoker=[Action[Windows.Forms.Button]]{ param($b) $script:asked+=$b.Name }
    try{
        foreach($item in @(ExportItems)){ ClickMenuItem $item; [Windows.Forms.Application]::DoEvents() }
    }finally{$viewer.ExportMenuInvoker=$null}
    Assert 'Each offered item asks the existing page export button handler of that action' ((@($script:asked) -join ',') -eq 'ExportOriginals,ExportPreview')

    $grid.Rows[0].Cells[0].Value=$false
    [Windows.Forms.Application]::DoEvents()
    Pump { $viewer.Selection.Count -eq 0 } 'selection cleared' 30
    Assert 'Clearing the selection removes the selection export from the Export menu' (
        ((@(ExportTexts) -join '|') -eq 'Texture preview...'))

    $viewer.NavigateTo('Sprites')
    Pump { $viewer.ActiveSection -eq 'Sprites' -and $viewer.PageReady } 'Sprites page' 60
    Assert 'Changing the section changes the Export menu items to that section' (
        ((@(ExportTexts) -join '|') -eq 'Sprite preview...'))

    $viewer.NavigateTo('All Files')
    Pump { $viewer.ActiveSection -eq 'All Files' } 'All Files page' 60
    Assert 'Returning to All Files with no row selected offers no export' (
        ((@(ExportTexts) -join '|') -eq 'No export applies to the current selection.'))

    [ordered]@{Status='passed';Assertions=$checks.Count;FixtureDirectory=$run;Scope='Owned off-screen WinForms window with a synthetic 4x4 PNG fixture; no ROM, checkpoint or owner workspace.';Checks=$checks.ToArray()} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
    Write-Output "PASS: $($checks.Count) export menu assertions passed: $run"
}catch{
    try{[ordered]@{Status='failed';Error=$_.Exception.ToString();Checks=$checks.ToArray();Run=$run}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8}catch{}
    throw
}finally{
    try{ if($viewer -and !$viewer.IsDisposed){$viewer.Close();$viewer.Dispose()} }catch{}
    try{ if($library -and $null -ne $library.Catalog){$library.Catalog.Dispose()} }catch{}
    if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
}
