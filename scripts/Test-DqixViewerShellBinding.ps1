<# Synthetic main-form shell binding checks: Explore/Research mode control, the single shared
   DqixBrowserShellModel instance, page-bounded panes, status states, stale preview guard and
   preview pause. No ROM preparation; synthetic library only. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
Push-Location (Split-Path -Parent $PSScriptRoot)
try { & "$PSScriptRoot\CompileAll2.ps1" } finally { Pop-Location }
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\vsb-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$libraryRoot=Join-Path $tmp 'library';[void][IO.Directory]::CreateDirectory($libraryRoot)
$script:checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Control([string]$Name,[Windows.Forms.Control]$Root){$found=$Root.Controls.Find($Name,$true);if($found.Length -ne 1){throw "Missing control: $Name"};return $found[0]}
function PrivateField($Object,[string]$Name){return $Object.GetType().GetField($Name,[Reflection.BindingFlags]'NonPublic,Instance').GetValue($Object)}
function Pump([scriptblock]$Condition,[string]$Name,[int]$TimeoutMs=30000){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while(!(& $Condition)){
        if($watch.ElapsedMilliseconds -gt $TimeoutMs){throw "TIMEOUT: $Name"}
        [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
    }
    [Windows.Forms.Application]::DoEvents()
}
function ClickShellMode($Viewer){$button=Control 'ShellMode' $Viewer;$button.PerformClick();[Windows.Forms.Application]::DoEvents()}
function SetSearchText($Viewer,[string]$Text){(Control 'Search' $Viewer).Text=$Text;[Windows.Forms.Application]::DoEvents()}
function ShellResultByIdentity($Shell,[string]$Identity){foreach($item in $Shell.CenterPane.Results){if($item.Identity -ceq $Identity){return $item}};return $null}
$assets=@()
foreach($i in 1..3){
    $path=Join-Path $libraryRoot ("synthetic-{0}.png" -f $i)
    $bitmap=[Drawing.Bitmap]::new(4,4)
    try{$bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,($i*60),10,20));$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    $pixels=[DqixTextureCatalog]::Read($path)
    $assets+=[pscustomobject]@{AssetId="asset:synthetic-$i";SourceTexture="Synthetic texture $i";PixelHash=$pixels.Hash;Path=$path;ThumbnailPath=$path;Category='Test';Width='4';Height='4';OccurrenceCount='0'}
}
$library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets,[Management.Automation.PSObject[]]@(),$libraryRoot,[string[]]@())
$viewer=[DqixTextureViewer]::new($library,(Join-Path $tmp 'selections'))
$viewer.SuppressErrorDialogs=$true
$panel=PrivateField $viewer 'researchPanel'
$shell=PrivateField $viewer 'browserShell'
$tabs=Control 'InspectorTabs' $viewer
$mode=Control 'ShellMode' $viewer
$search=Control 'Search' $viewer
try{
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    Pump { $viewer.PageReady } 'first synthetic page ready'
    # All Files is the default section and hides the shared filters and mode control; test the shared shell on Textures.
    $viewer.NavigateTo('Textures')
    Pump { $viewer.PageReady } 'Textures page ready for shell binding'

    # --- default Explore mode and the visible mode control ---
    Check ($mode.AccessibleName -eq 'Explore / research mode') 'mode control exposes its accessible name'
    Check ($mode.Visible -and $mode.Enabled) 'mode control is visible and enabled on the real form'
    Check ($shell.IsExploreMode -and !$shell.IsResearchMode) 'default shared shell mode is Explore'
    Check ($mode.Text -eq 'Mode: Explore') 'mode control text reflects the current Explore mode'
    Check ($tabs.SelectedIndex -eq 0 -and !$shell.PreviewsPaused) 'default preview tab is active with previews not paused'
    Check (!$shell.ShowTechnicalFields) 'Explore mode keeps shared technical fields disclosed off'
    Check ([Object]::ReferenceEquals($panel.Shell,$shell)) 'research panel holds the same model instance as the main form'

    # --- the main search box writes the shared Query and a matching search settles Ready ---
    SetSearchText $viewer 'synthetic'
    Check ($shell.Query -eq 'synthetic') 'main search text reaches the shared model Query immediately'
    Pump { $shell.IsReady -and $viewer.ActiveResultsGrid.Rows.Count -eq 3 } 'three-row page after matching search'
    Check ($shell.IsReady) 'a matching search leaves the shared shell Ready'
    (Control 'SelectAllMatches' $viewer).PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($viewer.Selection.Count -eq 3) 'Select all matches picks every matching synthetic image'

    # --- the actual control enters Research and selects the Research tab ---
    ClickShellMode $viewer
    Check ($shell.IsResearchMode) 'clicking the mode control enters Research on the shared model'
    Check ($tabs.SelectedTab.Name -eq 'ResearchTab') 'entering Research selects the real Research inspector tab'
    Check ($mode.Text -eq 'Mode: Research') 'mode control text reflects Research'
    Check ($shell.ShowTechnicalFields) 'Research mode discloses the shared technical fields'
    Check ($shell.PreviewsPaused) 'leaving the preview tabs pauses inactive previews'
    Check ($viewer.Selection.Count -eq 3) 'entering Research preserves picks'
    Check ($search.Text -eq 'synthetic' -and $shell.Query -eq 'synthetic') 'entering Research preserves search and the shared Query'
    Check ($viewer.ActiveResultsGrid.Rows.Count -eq 3) 'entering Research does not clear the rendered page'

    # --- the actual control returns to Explore and restores the remembered browse tab ---
    ClickShellMode $viewer
    Check ($shell.IsExploreMode) 'clicking the mode control returns to Explore'
    Check ($tabs.SelectedIndex -eq 0) 'Explore mode restores the remembered Preview tab'
    Check (!$shell.ShowTechnicalFields -and $mode.Text -eq 'Mode: Explore') 'Explore mode hides shared technical fields and updates the control'
    Check (!$shell.PreviewsPaused) 'returning to the preview tab resumes previews'
    Check ($viewer.Selection.Count -eq 3 -and $search.Text -eq 'synthetic') 'returning to Explore preserves picks and search'

    # --- remembered browse tab is the last non-Research tab, including a direct Research visit ---
    $tabs.SelectedIndex=2;[Windows.Forms.Application]::DoEvents()
    Check ($shell.PreviewsPaused) 'selecting the Details tab pauses inactive previews'
    ClickShellMode $viewer
    ClickShellMode $viewer
    Check ($tabs.SelectedIndex -eq 2) 'Explore restores the remembered Details tab, not Preview'
    $tabs.SelectedIndex=0;[Windows.Forms.Application]::DoEvents()
    Check (!$shell.PreviewsPaused) 'selecting the Preview tab resumes previews'
    $tabs.SelectedTab=$tabs.TabPages['ResearchTab'];[Windows.Forms.Application]::DoEvents()
    Check ($shell.IsResearchMode -and $mode.Text -eq 'Mode: Research') 'selecting the Research tab directly keeps the shared mode honest'
    $tabs.SelectedIndex=2;[Windows.Forms.Application]::DoEvents()
    $tabs.SelectedTab=$tabs.TabPages['ResearchTab'];[Windows.Forms.Application]::DoEvents()
    ClickShellMode $viewer
    Check ($shell.IsExploreMode -and $tabs.SelectedIndex -eq 2) 'mode control restores the last browse tab after a direct Research visit'

    # --- the research panel proposal filter writes the same shared Query field (no feedback loop) ---
    $panelSearch=Control 'SearchProposals' $panel
    $panelSearch.Text='panel-only-query';[Windows.Forms.Application]::DoEvents()
    Check ($shell.Query -eq 'panel-only-query') 'the research panel proposal filter writes the same shared Query field'
    Check ($search.Text -eq 'synthetic') 'the panel-side write never feeds back into the main search box'
    $panelSearch.Text='';[Windows.Forms.Application]::DoEvents()
    Check ($shell.Query -eq '') 'clearing the panel-side filter clears the shared Query directly'

    # --- selection, accepted preview identity, and the stale guard on rapid inspection ---
    $viewer.Inspect($library.Items[0])
    Check ($shell.SelectedIdentity -eq 'asset:synthetic-1') 'Inspect sets the shared SelectedIdentity'
    $viewer.Inspect($library.Items[2])
    Check ($shell.SelectedIdentity -eq 'asset:synthetic-3') 'the final rapid Inspect owns SelectedIdentity'
    Pump { $viewer.InspectorReady -and $shell.LoadedPreviewIdentity -eq 'asset:synthetic-3' } 'final rapid preview accepted'
    Check ($shell.LoadedPreviewIdentity -eq 'asset:synthetic-3') 'LoadedPreviewIdentity follows the accepted preview load'
    Check ($shell.PreviewContext -eq 'asset:synthetic-3') 'PreviewContext names the context actually being previewed'
    Check ([int]$shell.RightPane.Identity.State -eq 1) 'the right pane identity entry reaches Ready only through the accepted load'
    Start-Sleep -Milliseconds 300
    [Windows.Forms.Application]::DoEvents();[Windows.Forms.Application]::DoEvents()
    Check ($shell.LoadedPreviewIdentity -eq 'asset:synthetic-3' -and $shell.PreviewContext -eq 'asset:synthetic-3') 'the discarded first preview load never overwrites the final accepted identity'

    # --- right pane identity/technical fields come from the real inspected asset ---
    $viewer.Inspect($library.Items[1])
    Pump { $viewer.InspectorReady -and $shell.LoadedPreviewIdentity -eq 'asset:synthetic-2' } 'explicit synthetic-2 preview accepted'
    Check ($shell.RightPane.Identity.Identity -eq 'asset:synthetic-2' -and $shell.RightPane.Identity.Label -eq 'Synthetic texture 2') 'the right pane identity entry matches the inspected asset'
    Check ($shell.RightPane.Technical['Size'] -eq '4 x 4') 'right pane Technical exposes the size the viewer displays'
    Check ($shell.RightPane.Technical['Category'] -eq 'Test') 'right pane Technical exposes the category the viewer displays'
    Check ($shell.RightPane.Technical['Uses'] -eq '0') 'right pane Technical exposes the occurrence count the viewer displays'
    Check ($shell.RightPane.Technical.ContainsKey('Source')) 'right pane Technical exposes a source field'
    Check ($shell.RightPane.Relationships.Count -eq 0 -and $shell.RightPane.CodeReferences.Count -eq 0 -and $shell.RightPane.Evidence.Count -eq 0 -and $shell.RightPane.Notes.Count -eq 0) 'no relationship/evidence/code-reference data is invented'

    # --- zero-match Empty, matching Ready, and page-bounded center results ---
    SetSearchText $viewer 'no-such-synthetic-asset'
    Pump { $shell.IsEmpty -and $viewer.ActiveResultsGrid.Rows.Count -eq 0 } 'zero-match empty state'
    Check ($shell.IsEmpty -and !$shell.IsReady) 'a zero-match search sets the shared Empty state'
    Check ($shell.CenterPane.Results.Count -eq 0) 'the empty page publishes no center-pane results'
    SetSearchText $viewer 'synthetic-1'
    Pump { $shell.IsReady -and $viewer.ActiveResultsGrid.Rows.Count -eq 1 } 'single-match ready state'
    Check ($shell.IsReady -and !$shell.IsEmpty) 'a matching search returns the shared Ready state'
    Check ($shell.CenterPane.Results.Count -eq 1 -and $shell.CenterPane.Results[0].Identity -ceq $viewer.ActiveResultsGrid.Rows[0].Tag.Id) 'center results mirror the single rendered row'
    SetSearchText $viewer 'synthetic'
    Pump { $viewer.ActiveResultsGrid.Rows.Count -eq 3 -and $shell.IsReady } 'three-row page again'
    $rowIds=@();foreach($row in $viewer.ActiveResultsGrid.Rows){$rowIds+=$row.Tag.Id}
    $resultIds=@();foreach($entry in $shell.CenterPane.Results){$resultIds+=$entry.Identity}
    Check ((@($rowIds|Sort-Object) -join '|') -ceq (@($resultIds|Sort-Object) -join '|')) 'center-pane results are exactly the rendered page rows, never the whole library'
    Check ($shell.CenterPane.Page -eq 0) 'the center pane reports the current zero-based page'

    # --- left pane / chrome / layout come from the real controls and data ---
    Check ($shell.LeftPane.Contexts -contains 'Test') 'left pane contexts contain the synthetic category list'
    Check ($shell.LeftPane.AssetTypes.Count -eq 6 -and $shell.LeftPane.AssetTypes -contains 'Textures') 'left pane asset types list the real browse sections'
    Check ($shell.LeftPane.SelectedAssetType -eq 'Textures') 'the selected asset type follows the active section'
    Check ($shell.LeftPane.SelectedContext -eq '') 'the selected context is empty while all categories are shown'
    Check ($shell.LeftPane.Queues.Count -eq 0) 'no queue surface exists, so the left pane queue list stays empty'
    Check ($shell.LeftPane.Collections.Count -eq 0) 'no saved groups exist, so the left pane collection list is empty'
    $category=PrivateField $viewer 'category'
    $category.SelectedIndex=1;[Windows.Forms.Application]::DoEvents()
    Check ($shell.Filter -eq 'Category=Test') 'the shared Filter tracks the active category filter'
    $category.SelectedIndex=0;[Windows.Forms.Application]::DoEvents()
    Check ($shell.Filter -eq '') 'clearing every filter empties the shared Filter'
    $viewMenu=(PrivateField $viewer 'mainMenu').Items['ViewMenu']
    $gridItem=$viewMenu.DropDownItems['ViewGridLayout']
    $gridItem.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($shell.GridLayout -and (Control 'ResultTiles' $viewer).Visible -and $gridItem.Checked -and $viewer.Controls.Find('GridLayout',$true).Length -eq 0) 'the View menu Grid layout item drives the tile gallery and carries the check mark; no page toggle remains'
    $gridItem.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check (!$shell.GridLayout -and !(Control 'ResultTiles' $viewer).Visible -and !$gridItem.Checked) 'leaving the tile gallery clears the shared GridLayout and its check mark'
    Check ($null -eq $shell.Sort) 'no sort surface exists, so the shared Sort stays null'
    Check ([Object]::ReferenceEquals((PrivateField $viewer 'library'),$library) -and $library.Items.Count -eq 3 -and $library.ById.Count -eq 3) 'mode switching never reloads or replaces the attached library'
    Pump { $viewer.PageReady } 'page settled before the final draft check'
    Check ($shell.IsReady) 'the shared shell reports Ready after the final refresh'

    # --- mode switching keeps an unsaved research draft ---
    $draft=Control 'ProposalName' $panel
    $draft.Text='unsaved synthetic draft'
    ClickShellMode $viewer
    Check ($shell.IsResearchMode -and $tabs.SelectedTab.Name -eq 'ResearchTab') 'draft check enters Research through the real control'
    Check ($draft.Text -eq 'unsaved synthetic draft') 'entering Research keeps the unsaved research draft text'
    ClickShellMode $viewer
    Check ($shell.IsExploreMode -and $draft.Text -eq 'unsaved synthetic draft') 'returning to Explore keeps the unsaved research draft text'
    Write-Output "PASS: $script:checks main-form shell binding checks. Synthetic evidence: $tmp"
}finally{
    $viewer.Dispose()
}
