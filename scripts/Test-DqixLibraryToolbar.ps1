<#
.SYNOPSIS
Checks the model toolbar row of the texture library and the View menu placement of Grid layout and Dark theme.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses a tiny generated PNG fixture: no ROM,
checkpoint or owner workspace is read or changed. The suite checks that the Search field, the
Mode: Explore button and the Details button sit on the same row as Inspector, Focus preview, Export
and Refresh; that Grid layout and Dark theme have no control on the page and live only in the View
menu with check marks that follow the live state; that the painted buttons share one height, one
width per group and fit their text; and that nothing clips, overlaps or leaves a dead band between
the toolbar row and the thumbnail grid at 100%, 125% and 150% (form font scaling and Form.Scale
simulations), wide and narrow.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureViewer' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
if(!$TestRoot){$TestRoot=Join-Path ([IO.Path]::GetTempPath()) ('dqix-library-toolbar-'+[guid]::NewGuid().ToString('N').Substring(0,8))}
$run=[IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$checks=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[scriptblock]$Test){
    $ok=$false;$detail=''
    try{ $ok=[bool](& $Test) }catch{ $ok=$false;$detail=$_.Exception.Message }
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$ok;Detail=$detail})
    Write-Host ("{0}  {1}{2}" -f $(if($ok){'PASS'}else{'FAIL'}),$Name,$(if($detail){' :: '+$detail}else{''}))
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
$viewer=$null
$primary=$null
try{
    $fixture=Join-Path $run 'fixture';[void][IO.Directory]::CreateDirectory($fixture)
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
    $viewer.Location=[Drawing.Point]::new(0,0)
    $viewer.Show()
    Pump { $viewer.ActiveSection -eq 'All Files' } 'default All Files section' 60
    $viewer.Size=[Drawing.Size]::new(1350,850)
    $defaultViewerSize=$viewer.Size
    $viewer.NavigateTo('Textures')
    Pump { $viewer.PageReady -and $viewer.ActiveSection -eq 'Textures' } 'Textures page' 60
    Pump { $viewer.InspectorReady } 'first preview' 60

    $toolbar=Field $viewer 'mainToolbar'
    $filters=Field $viewer 'sharedFilters'
    $menu=Field $viewer 'mainMenu'
    $viewMenu=$menu.Items['ViewMenu']
    function MenuItemByName([string]$Name){ foreach($i in $viewMenu.DropDownItems){ if(($i -is [Windows.Forms.ToolStripMenuItem]) -and $i.Name -eq $Name){return $i} }; return $null }
    function Ctl([string]$Name){ $f=$viewer.Controls.Find($Name,$true); if($f.Length -eq 0){return $null}; return $f[0] }
    function ToolbarKids { return @($toolbar.Controls | Where-Object { $_.Visible }) }
    function Overlap([object[]]$Items){
        for($i=0;$i -lt $Items.Count;$i++){ for($j=$i+1;$j -lt $Items.Count;$j++){
            $a=$Items[$i];$b=$Items[$j]
            $r1=$toolbar.RectangleToScreen($a.Bounds);$r2=$toolbar.RectangleToScreen($b.Bounds)
            $hit=[Drawing.Rectangle]::Intersect($r1,$r2)
            if($hit.Width -gt 0 -and $hit.Height -gt 0){ return "overlap: $($a.Name) and $($b.Name)" }
        }}
        return ''
    }
    function CutOff([object[]]$Items){
        foreach($c in $Items){
            if($c.Left -lt -1 -or $c.Top -lt -1 -or $c.Right -gt $toolbar.ClientSize.Width+1 -or $c.Bottom -gt $toolbar.ClientSize.Height+1){
                return "$($c.Name) at $($c.Left),$($c.Top) $($c.Width)x$($c.Height) in $($toolbar.ClientSize.Width)x$($toolbar.ClientSize.Height)"
            }
        }
        return ''
    }
    function Rows([object[]]$Items){
        $starts=New-Object 'System.Collections.Generic.List[int]'
        foreach($c in @($Items | Sort-Object Top)){
            $matched=$false
            foreach($s in $starts){ if([Math]::Abs([int]$c.Top - [int]$s) -lt 16){$matched=$true;break} }
            if(!$matched){$starts.Add([int]$c.Top)}
        }
        return $starts.Count
    }
    function Slack { $kids=ToolbarKids; $bottom=($kids | ForEach-Object { $_.Bottom } | Measure-Object -Maximum).Maximum; return [int]($toolbar.ClientSize.Height - $bottom) }
    function YInViewer([Windows.Forms.Control]$c){ return $viewer.PointToClient($c.PointToScreen([Drawing.Point]::Empty)).Y }
    function LayoutProblems { return [string]$viewer.GetType().GetMethod('ShellLayoutProblems',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,@()) }
    function Fits($b){ $need=$b.GetPreferredSize([Drawing.Size]::Empty); return ($b.Width -ge $need.Width -and $b.Height -ge $need.Height) }
    function AllToolbarItemsPresent {
        return (@('ToolbarInspector','ToolbarFocusPreview','ToolbarExport','ToolbarRefresh','SearchLabel','Search','ShellMode','ShowDetails' | Where-Object { $c=Ctl $_; $null -eq $c -or !$c.Visible -or $c.Parent -ne $toolbar }).Count -eq 0)
    }
    function CheckLayout([string]$Tag,[int]$ExpectRows){
        $kids=ToolbarKids
        $o=Overlap $kids;$c=CutOff $kids;$rows=Rows $kids;$slack=Slack;$problems=LayoutProblems
        $ok=($o -eq '' -and $c -eq '' -and $slack -le 10 -and $problems -eq 'no clipping found' -and ($ExpectRows -le 0 -or $rows -eq $ExpectRows))
        if(!$ok){Write-Host ("  {0}: rows={1} overlap='{2}' cutoff='{3}' slack={4} problems='{5}'" -f $Tag,$rows,$o,$c,$slack,$problems)}
        if($rows -lt 1){Write-Host "  ${Tag}: no visible toolbar children"}
        return $ok
    }
    function CheckBand([string]$Tag){
        $grid=Ctl 'Textures'
        $toolbarTop=YInViewer $toolbar
        $filtersTop=YInViewer $filters
        $gridTop=YInViewer $grid
        $gap1=$filtersTop - ($toolbarTop + $toolbar.Height)
        $gap2=$gridTop - ($filtersTop + $filters.Height)
        $kidBottom=($filters.Controls | Where-Object { $_.Visible } | ForEach-Object { $_.Bottom } | Measure-Object -Maximum).Maximum
        $filterSlack=[int]($filters.ClientSize.Height - [int]$kidBottom)
        $ok=($gap1 -le 8 -and $gap1 -ge -2 -and $gap2 -le 1 -and $gap2 -ge -2 -and $filterSlack -le 8 -and (Slack) -le 10)
        if(!$ok){Write-Host ("  {0}: gap toolbar->filters={1} filters->grid={2} filterSlack={3} toolbarSlack={4} filterHeight={5}" -f $Tag,$gap1,$gap2,$filterSlack,(Slack),$filters.Height)}
        return $ok
    }

    # ---- Part 1: one toolbar row with the search field, Mode and Details on it ----
    Check 'Toolbar is one wrapping flow row named MainToolbar' { ($toolbar -is [Windows.Forms.FlowLayoutPanel]) -and $toolbar.WrapContents -and $toolbar.Visible -and $toolbar.Name -eq 'MainToolbar' }
    Check 'Inspector, Focus preview, Export, Refresh, Search, Mode and Details share the toolbar row in that order' {
        $names=@($toolbar.Controls | ForEach-Object { $_.Name })
        (($names -join ',') -eq 'ToolbarInspector,ToolbarFocusPreview,ToolbarExport,ToolbarRefresh,ToolbarSeparator,SearchLabel,Search,ShellMode,ShowDetails') -and (AllToolbarItemsPresent)
    }
    Check 'The Details button left the inspector heading for the toolbar row' { (Ctl 'InspectorHeading').Controls.Find('ShowDetails',$true).Length -eq 0 }
    Check 'The Mode button reads Mode: Explore and the Details button reads Details' { ((Ctl 'ShellMode').Text -eq 'Mode: Explore') -and ((Ctl 'ShowDetails').Text -eq 'Details') }
    Check 'At the default 1350x850 window the toolbar row is one line with no overlap or cutoff' {
        $kids=ToolbarKids
        (Rows $kids) -eq 1 -and (Overlap $kids) -eq '' -and (CutOff $kids) -eq '' -and (LayoutProblems) -eq 'no clipping found'
    }
    Check 'Search, Mode and Details work from the toolbar row' {
        $search=Ctl 'Search';$search.Text='synthetic-7'
        Pump { $viewer.PageReady -and $viewer.ActiveResultsGrid.Rows.Count -eq 1 } 'search filter' 30
        $searchOk=$viewer.ActiveResultsGrid.Rows.Count -eq 1
        $search.Text=''
        Pump { $viewer.PageReady -and $viewer.ActiveResultsGrid.Rows.Count -eq 12 } 'search cleared' 30
        $mode=Ctl 'ShellMode';$details=Ctl 'ShowDetails'
        $mode.PerformClick();[Windows.Forms.Application]::DoEvents()
        $modeOn=$mode.Text -eq 'Mode: Research' -and (Field $viewer 'browserShell').IsResearchMode
        $mode.PerformClick();[Windows.Forms.Application]::DoEvents()
        $modeBack=$mode.Text -eq 'Mode: Explore' -and (Field $viewer 'browserShell').IsExploreMode
        $tabs=Field $viewer 'inspectorTabs'
        $details.PerformClick();[Windows.Forms.Application]::DoEvents()
        $detailsOn=$tabs.SelectedIndex -eq 2 -and $details.Text -eq 'Hide details' -and $details.Selected
        $details.PerformClick();[Windows.Forms.Application]::DoEvents()
        $detailsBack=$tabs.SelectedIndex -eq 0 -and $details.Text -eq 'Details' -and !$details.Selected
        $searchOk -and $modeOn -and $modeBack -and $detailsOn -and $detailsBack
    }

    # ---- Part 2: Grid layout and Dark theme live only in the View menu ----
    $gridItem=MenuItemByName 'ViewGridLayout'
    $darkItem=MenuItemByName 'ViewDarkTheme'
    Check 'Grid layout and Dark mode have no control on the page or on the toolbar' {
        $null -eq (Ctl 'GridLayout') -and $null -eq (Ctl 'DarkMode') -and @($toolbar.Controls | Where-Object { $_ -is [Windows.Forms.CheckBox] }).Count -eq 0 -and @($toolbar.Controls | Where-Object { $_.Text -match 'Grid layout|Dark mode' }).Count -eq 0
    }
    Check 'Grid layout and Dark theme are check items in the View menu, unchecked to start' {
        ($null -ne $gridItem) -and ($null -ne $darkItem) -and ($gridItem -is [Windows.Forms.ToolStripMenuItem]) -and ($darkItem -is [Windows.Forms.ToolStripMenuItem]) -and !$gridItem.Checked -and !$darkItem.Checked -and $gridItem.Text -eq 'Grid layout' -and $darkItem.Text -eq 'Dark theme'
    }
    Check 'No other top menu carries a Grid layout or Dark theme item' {
        $found=@()
        foreach($top in $menu.Items){
            foreach($sub in $top.DropDownItems){
                if($sub -is [Windows.Forms.ToolStripMenuItem]){
                    if($sub.Name -eq 'ViewGridLayout' -or $sub.Name -eq 'ViewDarkTheme'){$found+=$top.Name + '/' + $sub.Name}
                    foreach($leaf in $sub.DropDownItems){
                        if($leaf -is [Windows.Forms.ToolStripMenuItem] -and ($leaf.Name -eq 'ViewGridLayout' -or $leaf.Name -eq 'ViewDarkTheme')){$found+=$top.Name + '/' + $sub.Name + '/' + $leaf.Name}
                    }
                }
            }
        }
        ($found -join ',') -eq 'ViewMenu/ViewGridLayout,ViewMenu/ViewDarkTheme'
    }
    Check 'View menu Grid layout toggles the tile grid and its check mark follows' {
        $gridItem.PerformClick();[Windows.Forms.Application]::DoEvents()
        $on=(Field $viewer 'gridLayout') -and $gridItem.Checked -and (Ctl 'ResultTiles').Visible -and !(Ctl 'Textures').Visible
        $gridItem.PerformClick();[Windows.Forms.Application]::DoEvents()
        $off=!(Field $viewer 'gridLayout') -and !$gridItem.Checked -and !(Ctl 'ResultTiles').Visible -and (Ctl 'Textures').Visible
        if(!($on -and $off)){Write-Host ("  grid on={0} off={1} checked={2} tiles={3}" -f $on,$off,$gridItem.Checked,(Ctl 'ResultTiles').Visible)}
        $on -and $off
    }
    Check 'View menu Dark theme toggles the dark display and its check mark follows' {
        $search=Ctl 'Search';$mode=Ctl 'ShellMode'
        $darkItem.PerformClick();[Windows.Forms.Application]::DoEvents()
        $theme=Field $viewer 'theme'
        $on=$theme.IsDark -and $darkItem.Checked -and $viewer.BackColor -eq [Drawing.Color]::FromArgb(32,34,40) -and $search.BackColor -eq [Drawing.Color]::FromArgb(38,41,47) -and $toolbar.BackColor -eq [Drawing.Color]::FromArgb(52,56,64) -and ((Field $mode 'theme').IsDark)
        $darkItem.PerformClick();[Windows.Forms.Application]::DoEvents()
        $theme=Field $viewer 'theme'
        $off=!$theme.IsDark -and !$darkItem.Checked -and $viewer.BackColor -eq [System.Drawing.SystemColors]::Control -and $search.BackColor -eq [System.Drawing.SystemColors]::Window -and $toolbar.BackColor -eq [System.Drawing.SystemColors]::Control -and !((Field $mode 'theme').IsDark)
        if(!($on -and $off)){Write-Host ("  dark on={0} off={1} checked={2} dark={3}" -f $on,$off,$darkItem.Checked,$theme.IsDark)}
        $on -and $off
    }
    Check 'View menu check marks follow Grid layout and Dark theme set outside the menu' {
        $setGrid=$viewer.GetType().GetMethod('SetGridLayout',[Reflection.BindingFlags]'Instance,NonPublic')
        $setDark=$viewer.GetType().GetMethod('SetDarkMode',[Reflection.BindingFlags]'Instance,NonPublic')
        $setGrid.Invoke($viewer,@($true));$setDark.Invoke($viewer,@($true));[Windows.Forms.Application]::DoEvents()
        $marksOn=$gridItem.Checked -and $darkItem.Checked
        $setGrid.Invoke($viewer,@($false));$setDark.Invoke($viewer,@($false));[Windows.Forms.Application]::DoEvents()
        $marksOff=!$gridItem.Checked -and !$darkItem.Checked
        $marksOn -and $marksOff
    }

    # ---- Part 2b: Reset layout, attached-tab headings and the bottom status line (QA Q4-3P-02, Q4-3P-01, Q4-2H-02) ----
    Check 'View > Reset layout turns Grid layout, Dark theme, Details and Focus preview off and restores window, panes and Mode' {
        $resetItem=MenuItemByName 'ViewResetLayout'
        $details=Ctl 'ShowDetails';$inspector=Ctl 'ToolbarInspector';$preview=Ctl 'ToolbarFocusPreview';$mode=Ctl 'ShellMode'
        $tabs=Field $viewer 'inspectorTabs';$vp=MenuItemByName 'ViewFocusPreview'
        $gridItem.PerformClick();$darkItem.PerformClick();$details.PerformClick();[Windows.Forms.Application]::DoEvents()
        $preview.PerformClick();[Windows.Forms.Application]::DoEvents()
        $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
        $dirtyParts=@((Field $viewer 'gridLayout'),(Field $viewer 'theme').IsDark,($details.Text -eq 'Hide details'),(Field $viewer 'previewExpanded'),($viewer.Size -ne $defaultViewerSize))
        $dirty=@($dirtyParts | Where-Object { !$_ }).Count -eq 0
        if(!$dirty){Write-Host ("  reset dirty parts (grid,dark,detailsText,preview,resized): " + ($dirtyParts -join ','))}
        $exists=($null -ne $resetItem) -and ($resetItem -is [Windows.Forms.ToolStripMenuItem]) -and $resetItem.Text -eq 'Reset layout'
        if($exists){$resetItem.PerformClick();[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()}
        $detailsNow=Ctl 'ShowDetails'
        $ok=$exists -and $dirty -and !(Field $viewer 'gridLayout') -and !$gridItem.Checked -and !(Field $viewer 'theme').IsDark -and !$darkItem.Checked -and !(Field $viewer 'previewExpanded') -and !$vp.Checked -and (Field $viewer 'browserShell').IsExploreMode -and $mode.Text -eq 'Mode: Explore' -and (Field $viewer 'inspectorVisible') -and $inspector.Selected -and ($detailsNow.Text -eq 'Details') -and !$detailsNow.Selected -and $tabs.SelectedIndex -eq 0 -and $viewer.Size -eq $defaultViewerSize -and ($viewer.ActiveSection -eq 'Textures')
        if(!$ok){Write-Host ("  reset: exists={0} dirty={1} grid={2} dark={3} preview={4} mode={5} inspector={6} details='{7}' selected={8} tab={9} size={10} expectedSize={11} section={12}" -f $exists,$dirty,(Field $viewer 'gridLayout'),(Field $viewer 'theme').IsDark,(Field $viewer 'previewExpanded'),$mode.Text,(Field $viewer 'inspectorVisible'),$detailsNow.Text,$detailsNow.Selected,$tabs.SelectedIndex,$viewer.Size,$defaultViewerSize,$viewer.ActiveSection)}
        $ok
    }
    Check 'Packages, Game fonts and Research each set their own section heading instead of keeping the previous one' {
        $heading=Ctl 'SectionHeading'
        $data=$menu.Items['DataMenu'];$textMenu=$menu.Items['TextMenu']
        function LeafItem($Parent,[string]$Name){
            foreach($i in $Parent.DropDownItems){ if($i -is [Windows.Forms.ToolStripMenuItem]){ if($i.Name -eq $Name){return $i}; $hit=LeafItem $i $Name; if($null -ne $hit){return $hit} } }
            return $null
        }
        $openPackages=LeafItem $data 'DataOpenPackages';$openResearch=LeafItem $data 'DataOpenResearch';$openFonts=LeafItem $textMenu 'TextOpenGameFonts'
        $tabs=Field $viewer 'inspectorTabs'
        # The Packages and Game fonts tabs exist only on a prepared workspace; attach them with
        # synthetic fixtures so the menu items reach the attached-tab path QA exercised.
        $packageDir=Join-Path $run 'packages';[void][IO.Directory]::CreateDirectory($packageDir)
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\tests\qa\synthetic\pack.narc') -Destination (Join-Path $packageDir 'pack.narc')
        $fontDir=Join-Path $run 'gamefonts';[void][IO.Directory]::CreateDirectory($fontDir)
        $viewer.AttachPackages($packageDir);$viewer.AttachGameFonts($fontDir)
        [Windows.Forms.Application]::DoEvents()
        $viewer.NavigateTo('Audio');[Windows.Forms.Application]::DoEvents()
        $audioHeading=$heading.Text
        $openPackages.PerformClick();[Windows.Forms.Application]::DoEvents()
        $packagesHeading=$heading.Text
        $openResearch.PerformClick();[Windows.Forms.Application]::DoEvents()
        $researchHeading=$heading.Text;$researchTab=$tabs.SelectedTab
        $openFonts.PerformClick();[Windows.Forms.Application]::DoEvents()
        $fontsHeading=$heading.Text;$fontsTab=$tabs.SelectedTab
        $tabs.SelectedTab=$tabs.TabPages['ResearchTab'];[Windows.Forms.Application]::DoEvents()
        $tabResearchHeading=$heading.Text
        $tabs.SelectedTab=$tabs.TabPages['PackageTab'];[Windows.Forms.Application]::DoEvents()
        $tabPackagesHeading=$heading.Text
        $tabs.SelectedTab=$tabs.TabPages['GameFontTab'];[Windows.Forms.Application]::DoEvents()
        $tabFontsHeading=$heading.Text
        $ok=($null -ne $openPackages) -and ($null -ne $openResearch) -and ($null -ne $openFonts) -and ($audioHeading -eq 'Audio - native export and bounded WAV') -and ($packagesHeading -eq 'Packages - one .gp2 as a unit') -and ($researchHeading -eq 'Research - notes, citations and code references') -and ($fontsHeading -eq 'Game fonts - prepared fi/fd bank pair') -and ($researchTab.Name -eq 'ResearchTab') -and ($fontsTab.Name -eq 'GameFontTab') -and ($tabResearchHeading -eq 'Research - notes, citations and code references') -and ($tabPackagesHeading -eq 'Packages - one .gp2 as a unit') -and ($tabFontsHeading -eq 'Game fonts - prepared fi/fd bank pair')
        if(!$ok){Write-Host ("  headings: audio='{0}' packages='{1}' research='{2}' fonts='{3}' tabs: research='{4}' packages='{5}' fonts='{6}'" -f $audioHeading,$packagesHeading,$researchHeading,$fontsHeading,$tabResearchHeading,$tabPackagesHeading,$tabFontsHeading)}
        if((Field $viewer 'browserShell').IsResearchMode){(Ctl 'ShellMode').PerformClick();[Windows.Forms.Application]::DoEvents()}
        $viewer.NavigateTo('Textures');Pump { $viewer.PageReady -and $viewer.InspectorReady -and $viewer.ActiveSection -eq 'Textures' } 'Textures page after heading checks' 60
        $restored=($heading.Text -eq 'Textures - original images') -and (Field $viewer 'browserShell').IsExploreMode -and $tabs.SelectedIndex -eq 0
        if(!$ok -or !$restored){Write-Host ("  headings restored={0} heading='{1}' mode='{2}' tab={3}" -f $restored,$heading.Text,(Ctl 'ShellMode').Text,$tabs.SelectedIndex)}
        ($ok -and $restored) -or $false
    }

    # ---- Part 3: button style and states ----
    Check 'All six toolbar buttons use the painted model-viewer button style' {
        $buttons=@($toolbar.Controls | Where-Object { $_ -is [Windows.Forms.Button] })
        $buttons.Count -eq 6 -and @($buttons | Where-Object { $_ -isnot [DqixModelButton] }).Count -eq 0 -and @($buttons | Where-Object { $null -eq $_.PSObject.Properties['Selected'] }).Count -eq 0
    }
    Check 'Buttons share one height, one width per group and fit their text' {
        $buttons=@($toolbar.Controls | Where-Object { $_ -is [Windows.Forms.Button] })
        $inspector=Ctl 'ToolbarInspector';$preview=Ctl 'ToolbarFocusPreview';$export=Ctl 'ToolbarExport';$refresh=Ctl 'ToolbarRefresh';$mode=Ctl 'ShellMode';$details=Ctl 'ShowDetails'
        $heights=@($buttons | ForEach-Object { $_.Height } | Select-Object -Unique)
        $ok=$heights.Count -eq 1 -and $inspector.Width -eq $preview.Width -and $export.Width -eq $refresh.Width -and $mode.Width -eq $details.Width -and @($buttons | Where-Object { -not (Fits $_) }).Count -eq 0
        if(!$ok){Write-Host ("  heights={0} inspector={1} preview={2} export={3} refresh={4} mode={5} details={6}" -f ($heights -join '/'),$inspector.Width,$preview.Width,$export.Width,$refresh.Width,$mode.Width,$details.Width)}
        $ok
    }
    Check 'Only the active states are filled: Inspector on, Focus preview, Mode, Details, Export and Refresh off' {
        $inspector=Ctl 'ToolbarInspector';$preview=Ctl 'ToolbarFocusPreview';$export=Ctl 'ToolbarExport';$refresh=Ctl 'ToolbarRefresh';$mode=Ctl 'ShellMode';$details=Ctl 'ShowDetails'
        $inspector.Selected -and !$preview.Selected -and !$details.Selected -and !$mode.Selected -and !$export.Selected -and !$refresh.Selected
    }
    Check 'Inspector and Focus preview buttons fill while their state is on and the View menu marks agree' {
        $inspector=Ctl 'ToolbarInspector';$preview=Ctl 'ToolbarFocusPreview'
        $vp=MenuItemByName 'ViewFocusPreview';$vi=MenuItemByName 'ViewInspector'
        $preview.PerformClick();[Windows.Forms.Application]::DoEvents()
        $previewOn=$preview.Selected -and !$inspector.Selected -and $vp.Checked -and (Field $viewer 'previewExpanded')
        $preview.PerformClick();[Windows.Forms.Application]::DoEvents()
        $previewOff=$inspector.Selected -and !$preview.Selected -and !$vp.Checked
        $inspector.PerformClick();[Windows.Forms.Application]::DoEvents()
        $inspectorOff=!$inspector.Selected -and !(Field $viewer 'inspectorVisible') -and !$vi.Checked
        $inspector.PerformClick();[Windows.Forms.Application]::DoEvents()
        $inspectorOn=$inspector.Selected -and (Field $viewer 'inspectorVisible') -and $vi.Checked
        $previewOn -and $previewOff -and $inspectorOff -and $inspectorOn
    }
    Check 'Opening and closing Details fills its button and updates its View menu check mark' {
        $details=Ctl 'ShowDetails';$vd=MenuItemByName 'ViewDetails'
        $details.PerformClick();[Windows.Forms.Application]::DoEvents()
        $on=$vd.Checked -and $details.Selected -and $details.Text -eq 'Hide details'
        $details.PerformClick();[Windows.Forms.Application]::DoEvents()
        $off=!$vd.Checked -and !$details.Selected -and $details.Text -eq 'Details'
        $on -and $off
    }
    Check 'Switching Mode keeps the Mode and Details buttons one size and fitting their text' {
        $mode=Ctl 'ShellMode';$details=Ctl 'ShowDetails'
        $mode.PerformClick();[Windows.Forms.Application]::DoEvents()
        $research=$mode.Text -eq 'Mode: Research'
        $same=$mode.Width -eq $details.Width -and $mode.Height -eq $details.Height -and (Fits $mode) -and (Fits $details)
        $mode.PerformClick();[Windows.Forms.Application]::DoEvents()
        $back=$mode.Text -eq 'Mode: Explore' -and $mode.Width -eq $details.Width -and (Fits $mode) -and (Fits $details)
        $research -and $same -and $back
    }

    # ---- Part 4: tidy row at 100%, 125% and 150%, wide and narrow ----
    Check 'At 100% wide (1500x900) the toolbar is one line with no overlap or cutoff' {
        $viewer.Size=[Drawing.Size]::new(1500,900);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
        CheckLayout '100 wide' 1
    }
    Check 'At 100% narrow (980x650) the toolbar stays whole and unclipped' {
        $viewer.Size=[Drawing.Size]::new(980,650);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
        CheckLayout '100 narrow' 0
    }
    Check 'When the window is narrower than the row content the toolbar wraps to a second line without overlap, cutoff or clipped text' {
        $min=$viewer.MinimumSize
        try{
            $viewer.MinimumSize=[Drawing.Size]::new(640,480)
            $viewer.Size=[Drawing.Size]::new(780,700);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
            $rows=Rows (ToolbarKids)
            $layout=CheckLayout 'wrap 100' 0
            $textOk=@(@(ToolbarKids) | Where-Object { $_ -is [Windows.Forms.Button] -and -not (Fits $_) }).Count -eq 0
            $all=AllToolbarItemsPresent
            $ok=$rows -ge 2 -and $layout -and $textOk -and $all
            if(!$ok){Write-Host ("  wrap 100: rows={0} layout={1} textOk={2} all={3} toolbar={4}x{5} kids: {6}" -f $rows,$layout,$textOk,$all,$toolbar.Width,$toolbar.Height,((ToolbarKids | ForEach-Object { "$($_.Name)@$($_.Left),$($_.Top)x$($_.Width),$($_.Height)" }) -join ' '))}
        }finally{$viewer.MinimumSize=$min;$viewer.Size=[Drawing.Size]::new(980,650);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()}
        $ok
    }
    Check 'No dead band between the toolbar row, the filter row and the thumbnail grid at 100%, wide and narrow' {
        $wide=CheckBand '100 narrow'
        $viewer.Size=[Drawing.Size]::new(1500,900);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
        $band=CheckBand '100 wide'
        $wide -and $band
    }
    Check 'Font scaling to 125% and 150% keeps the toolbar whole, unclipped and inside the window, wide and narrow' {
        $baseFont=$viewer.Font
        $ok=$true
        try{
            foreach($scale in @(1.25,1.5)){
                $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*$scale),$baseFont.Style)
                [Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                $viewer.Size=[Drawing.Size]::new(1500,900);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                if(-not (CheckLayout ("font $scale wide") 0)){$ok=$false}
                if(@(@(ToolbarKids) | Where-Object { $_.Parent -ne $toolbar -or ($_ -is [Windows.Forms.Button] -and -not (Fits $_)) }).Count -gt 0){Write-Host "  font $scale wide: a button does not fit its text";$ok=$false}
                $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                if(-not (CheckLayout ("font $scale narrow") 0)){$ok=$false}
                $min=$viewer.MinimumSize
                try{
                    $viewer.MinimumSize=[Drawing.Size]::new(640,480)
                    $viewer.Size=[Drawing.Size]::new(950,700);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                    $rows=Rows (ToolbarKids)
                    if(-not (CheckLayout ("font $scale wrap") 0)){$ok=$false}
                    if($rows -lt 2){Write-Host ("  font $scale wrap: rows={0} toolbar={1}x{2} kids: {3}" -f $rows,$toolbar.Width,$toolbar.Height,((ToolbarKids | ForEach-Object { "$($_.Name)@$($_.Left),$($_.Top)x$($_.Width),$($_.Height)" }) -join ' '));$ok=$false}
                }finally{$viewer.MinimumSize=$min}
            }
        }finally{$viewer.Font=$baseFont;[Windows.Forms.Application]::DoEvents()}
        $ok
    }
    Check 'The bottom status line holds its full text height inside the window with 100%, 125% and 150% font scaling, wide and at 980x650' {
        $baseFont=$viewer.Font
        $ok=$true
        try{
            foreach($scale in @(1.0,1.25,1.5)){
                $viewer.Font=[Drawing.Font]::new($baseFont.FontFamily,[single]($baseFont.Size*$scale),$baseFont.Style)
                [Windows.Forms.Application]::DoEvents()
                foreach($size in @([Drawing.Size]::new(1350,850),[Drawing.Size]::new(980,650))){
                    $viewer.Size=$size;[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                    $strip=Ctl 'StatusArea';$mirror=@($strip.Items | Where-Object { $_.Name -eq 'StatusText' })[0]
                    $need=[Windows.Forms.TextRenderer]::MeasureText('Ag',$strip.Font).Height
                    $problems=LayoutProblems
                    $fits=($strip.Height -ge $need+4) -and ($mirror.GetPreferredSize([Drawing.Size]::Empty).Height -le $strip.Height) -and ($mirror.Bounds.Height -le $strip.ClientSize.Height+1) -and ($strip.Bottom -le $strip.Parent.ClientSize.Height+1) -and ($problems -eq 'no clipping found')
                    if(!$fits){Write-Host ("  status {0}% {1}x{2}: strip={3} need={4} mirrorPreferred={5} bottom={6} parentH={7} problems='{8}'" -f [int]($scale*100),$size.Width,$size.Height,$strip.Height,$need,$mirror.GetPreferredSize([Drawing.Size]::Empty).Height,$strip.Bottom,$strip.Parent.ClientSize.Height,$problems);$ok=$false}
                }
            }
        }finally{$viewer.Font=$baseFont;$viewer.Size=[Drawing.Size]::new(1350,850);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()}
        $ok
    }
    Check 'Form.Scale 125% and 150% keep the toolbar whole, unclipped and inside the window, wide and narrow' {
        $ok=$true
        try{
            $viewer.Size=[Drawing.Size]::new(1500,900);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
            foreach($scale in @(1.25,1.5)){
                $viewer.Scale([Drawing.SizeF]::new($scale,$scale));[Windows.Forms.Application]::DoEvents()
                $viewer.Size=[Drawing.Size]::new([int](1500*$scale),[int](900*$scale));[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                if(-not (CheckLayout ("scale $scale wide") 0)){$ok=$false}
                $viewer.Size=$viewer.MinimumSize;[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()
                if(-not (CheckLayout ("scale $scale narrow") 0)){$ok=$false}
                $viewer.Scale([Drawing.SizeF]::new(1/$scale,1/$scale));[Windows.Forms.Application]::DoEvents()
            }
        }finally{$viewer.Size=[Drawing.Size]::new(1500,900);[Windows.Forms.Application]::DoEvents();$viewer.PerformLayout();[Windows.Forms.Application]::DoEvents()}
        $ok
    }
    Check 'The search field, Mode and Details stay on the toolbar row across image sections' {
        $viewer.NavigateTo('Sprites')
        Pump { $viewer.PageReady -and $viewer.ActiveSection -eq 'Sprites' } 'Sprites page' 60
        $onSprites=(AllToolbarItemsPresent) -and (Overlap (ToolbarKids)) -eq '' -and (CutOff (ToolbarKids)) -eq '' -and (LayoutProblems) -eq 'no clipping found'
        $viewer.NavigateTo('Textures')
        Pump { $viewer.PageReady -and $viewer.InspectorReady -and $viewer.ActiveSection -eq 'Textures' } 'Textures page again' 60
        $backOnTextures=(AllToolbarItemsPresent) -and (Ctl 'ShellMode').Text -eq 'Mode: Explore' -and (Ctl 'Search').Visible
        $onSprites -and $backOnTextures
    }

    $passed=@($checks | Where-Object Passed).Count
    $failed=@($checks | Where-Object { -not $_.Passed }).Count
    [ordered]@{Status=$(if($failed -eq 0){'passed'}else{'failed'});Assertions=$checks.Count;Passed=$passed;Failed=$failed;ArtifactDirectory=$run;
        Scope='Owned WinForms window with a generated 4x4 PNG fixture. Font-size changes and Form.Scale are synthetic layout simulations, not a physical per-monitor DPI transition.';
        SourceSHA256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureViewer.cs') -Algorithm SHA256).Hash;
        TestSHA256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;
        Checks=$checks.ToArray()} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding UTF8
    Write-Output "$passed passed, $failed failed: $run"
}catch{
    $primary=$_
    try{[ordered]@{Status='failed';Error=$primary.Exception.ToString();Checks=$checks.ToArray()}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $run 'failure.json') -Encoding UTF8}catch{}
    throw
}finally{
    try{ if($viewer -and !$viewer.IsDisposed){$viewer.Close();$viewer.Dispose()} }catch{}
}
