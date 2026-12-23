<#
.SYNOPSIS
Tests manifest-backed inspection, selection, native UI and the real folder picker.
.DESCRIPTION
Runs in a fresh STA Windows PowerShell process. Own-window screenshots and exact
copy exports remain in a fresh TEST_VIEWER run. Automation accepts only this
test process's folder dialog, never other applications or users' windows.
#>
[CmdletBinding()]
param([string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with powershell -STA.'}
if(!$CheckpointPath){$CheckpointPath=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw|ConvertFrom-Json
$manifests=$checkpoint.ManifestDirectory
$run=Join-Path $PSScriptRoot ('TEST_VIEWER\run_'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory("$run\exports")|Out-Null
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $PSScriptRoot 'VIEWER_USER_DATA\startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$before=@{}
foreach($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv')){$before[$name]=(Get-FileHash -LiteralPath "$manifests\$name" -Algorithm SHA256).Hash}
$library=$startup.Library
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$true})
}
function Pump([scriptblock]$Condition,[string]$Label){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if($viewer.LastError){throw "UI error during ${Label}: $($viewer.LastError)"}
        if(& $Condition){return}
        if($clock.Elapsed.TotalSeconds -gt 30){throw "UI timeout: $Label"}
        Start-Sleep -Milliseconds 30
    }while($true)
}
Assert 'Full native cohort loads with exact occurrence accounting' ($library.Items.Count -eq $checkpoint.CanonicalAssets -and $library.OccurrenceCount -eq $checkpoint.Occurrences)
$book=@($library.Filter('field_satori','','',''))
Assert 'Owner-reviewed book is searchable in the native library' ($book.Count -eq 8 -and @($book|Where-Object {$_.Category -ne 'UI'}).Count -eq 0)
Assert 'Unknown search has an empty result, not a fallback' ($library.Filter('there_is_no_such_asset_123','','','').Count -eq 0)
Assert 'Category filter uses evidenced alias roles' ($library.Filter('','Characters','','').Count -gt 5000)
$spriteTextures=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($source in $library.Sprites){foreach($id in $source.AssetIds){$null=$spriteTextures.Add($id)}}
$allNatives=@($library.Filter('','','',''))
$withoutSprites=@($library.Filter('','','','',$true))
Assert 'Sprite-texture exclusion drops exactly the assembled-sprite contributors' (
    $spriteTextures.Count -gt 0 -and $withoutSprites.Count -eq ($allNatives.Count-$spriteTextures.Count) -and
    @($withoutSprites|Where-Object {$spriteTextures.Contains($_.Id)}).Count -eq 0 -and
    @($allNatives|Where-Object {$_.Id -notin $spriteTextures}).Count -eq $withoutSprites.Count)
Assert 'Sprite-texture exclusion leaves the default native result unchanged' ($book.Count -eq 8 -and $library.Filter('field_satori','','','',$true).Count -eq 0)
$mapTextures=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($row in $library.Occurrences){if($row.Kind -eq 'obg-tile'){$null=$mapTextures.Add($row.AssetId)}}
$withoutMaps=@($library.Filter('','','','',$false,$false,$true))
Assert 'Map-texture exclusion matches exactly the admitted map contributors' (
    $mapTextures.Count -gt 0 -and $library.MapAssetIds.SetEquals($mapTextures) -and
    $withoutMaps.Count -eq ($allNatives.Count-$mapTextures.Count) -and
    @($withoutMaps|Where-Object {$mapTextures.Contains($_.Id)}).Count -eq 0)
$combinedTextures=[Collections.Generic.HashSet[string]]::new($spriteTextures,[StringComparer]::Ordinal)
$combinedTextures.UnionWith($mapTextures)
Assert 'Map and sprite exclusions combine without double-counting shared images' ($library.Filter('','','','',$true,$false,$true).Count -eq ($allNatives.Count-$combinedTextures.Count))
$refusedModels=$false
try{$null=$library.Filter('','','','',$false,$true)}catch{$refusedModels=$true}
Assert 'Model-texture exclusion refuses to run before its set is derived' ($refusedModels -and !$library.HasModelAssetIds)
$pick=[DqixViewerSelection]::new($library)
$pick.Set($book[0].Id,$true);$pick.Set($book[0].Id,$true);$pick.Set($book[1].Id,$true)
Assert 'Selection deduplicates IDs across repeated actions' ($pick.Count -eq 2)
$null=$library.Filter('','Characters','','')
Assert 'Filter changes do not reset selection' ($pick.Count -eq 2)
$failed=$false
try{$pick.Set('unknown_id',$true)}catch{$failed=$true}
Assert 'Unknown selection IDs reject explicitly' $failed
$pick.Clear();Assert 'Clear selection is explicit' ($pick.Count -eq 0)
$sample=$book[0]
$image=$library.ReadNative($sample)
try{Assert 'Native inspector image retains exact dimensions' ($image.Width -eq $sample.Width -and $image.Height -eq $sample.Height)}finally{$image.Dispose()}
[Windows.Forms.Application]::EnableVisualStyles()
$viewer=[DqixTextureViewer]::new($library,"$run\selections")
if(@($checkpoint.Manifests|Where-Object Name -CEQ 'obg-sources.csv').Count -eq 1){
    $mapSources=$startup.Maps
    $before['obg-sources.csv']=(Get-FileHash -LiteralPath "$manifests\obg-sources.csv" -Algorithm SHA256).Hash
    $viewer.AttachMaps($mapSources)
}
$viewer.SuppressErrorDialogs=$true
function FindMenuItem([string]$Name){
    $strip=$viewer.GetType().GetField('mainMenu',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($viewer)
    $stack=New-Object 'System.Collections.Generic.Stack[System.Windows.Forms.ToolStripMenuItem]'
    foreach($item in $strip.Items){ if($item -is [Windows.Forms.ToolStripMenuItem]){$stack.Push($item)} }
    while($stack.Count -gt 0){
        $m=$stack.Pop()
        if($m.Name -eq $Name){return $m}
        foreach($d in $m.DropDownItems){ if($d -is [Windows.Forms.ToolStripMenuItem]){$stack.Push($d)} }
    }
    return $null
}
function SyncMenus { $viewer.GetType().GetMethod('SyncMenuChecks',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,@()) }
try{
    $viewer.Show()
    Write-Host 'UI phase: initial native inspection'
    Pump { $viewer.InspectorReady } 'initial native load'
    Assert 'Actual desktop form initializes and inspects native PNGs' ($viewer.Visible -and $viewer.InspectorReady)
    $search=$viewer.Controls.Find('Search',$true)[0]
    Assert 'Native textures remain the default browsing mode' ($viewer.Controls.Find('BrowseMode',$true)[0].SelectedIndex -eq 0)
    $exclude=$viewer.Controls.Find('ExcludeSpriteTextures',$true)[0]
    $spriteItem=FindMenuItem 'TwoDHideSprites'
    Assert 'Sprite-texture exclusion lives in the 2D menu, not in the top band' ($null -ne $exclude -and !$exclude.Visible -and $null -ne $spriteItem -and !$spriteItem.Checked)
    $spriteItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'The 2D menu item hides exactly the assembled-sprite textures and shows its check mark' ($exclude.Checked -and $spriteItem.Checked -and $viewer.VisibleResultCount -eq ($library.Items.Count-$spriteTextures.Count))
    $spriteItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'Unchecking the 2D menu item restores every original image' (!$exclude.Checked -and !$spriteItem.Checked -and $viewer.VisibleResultCount -eq $library.Items.Count)
    $excludeMaps=$viewer.Controls.Find('ExcludeMapTextures',$true)[0]
    $mapItem=FindMenuItem 'TwoDHideMaps'
    Assert 'Map-texture exclusion lives in the 2D menu under the hide heading' ($null -ne $excludeMaps -and !$excludeMaps.Visible -and $null -ne $mapItem -and !$mapItem.Checked -and (FindMenuItem 'TwoDHideImagesMenu') -ne $null)
    $picksBeforeMaps=$viewer.Selection.AssetIds() -join ','
    $mapItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'The 2D menu item hides exactly the map contributors and shows its check mark' ($excludeMaps.Checked -and $mapItem.Checked -and $viewer.VisibleResultCount -eq ($library.Items.Count-$mapTextures.Count))
    $exclude.Checked=$true
    Assert 'Map and sprite UI filters combine' ($viewer.VisibleResultCount -eq ($library.Items.Count-$combinedTextures.Count))
    $exclude.Checked=$false
    $viewer.NavigateTo('Sprites')
    SyncMenus
    Assert 'Map exclusion menu item is disabled outside textures and keeps its mark' (!$mapItem.Enabled -and $mapItem.Checked)
    $viewer.NavigateTo('Textures')
    SyncMenus
    Assert 'Map exclusion survives section navigation' ($mapItem.Enabled -and $mapItem.Checked -and $viewer.VisibleResultCount -eq ($library.Items.Count-$mapTextures.Count))
    Assert 'Map exclusion does not change export picks' (($viewer.Selection.AssetIds() -join ',') -ceq $picksBeforeMaps)
    $mapItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'Unchecking map exclusion restores every original image' (!$excludeMaps.Checked -and $viewer.VisibleResultCount -eq $library.Items.Count)
    $excludeModels=$viewer.Controls.Find('ExcludeModelTextures',$true)[0]
    $modelItem=FindMenuItem 'TwoDHideModels'
    Assert '3D-model texture exclusion lives in the 2D menu, not in the top band' ($null -ne $excludeModels -and !$excludeModels.Visible -and $null -ne $modelItem -and !$modelItem.Checked)
    $modelItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    $modelSet=$library.ModelAssetIds
    Assert 'The 2D menu item derives the 3D-model image set on demand and shows its check mark' ($library.HasModelAssetIds -and $modelSet.Count -gt 0 -and $modelItem.Checked -and $excludeModels.Checked)
    Assert 'The 2D menu item hides exactly the derived 3D-model textures' ($viewer.VisibleResultCount -eq ($library.Items.Count-$modelSet.Count))
    $modelItem.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'Unchecking the 3D-model menu item restores every original image' (!$excludeModels.Checked -and $viewer.VisibleResultCount -eq $library.Items.Count)
    Assert 'The derived 3D-model image set is memoized across toggles' ([object]::ReferenceEquals($modelSet,$library.ModelAssetIds))
    $withoutModels=@($library.Filter('','','','',$false,$true))
    Assert 'Model-texture exclusion drops exactly the admitted source-bound 3D-model images' (
        $withoutModels.Count -eq ($allNatives.Count-$modelSet.Count) -and
        @($withoutModels|Where-Object {$modelSet.Contains($_.Id)}).Count -eq 0 -and
        @($allNatives|Where-Object {!$modelSet.Contains($_.Id)}).Count -eq $withoutModels.Count)
    Assert 'Model-texture exclusion leaves the default reviewed search unchanged' ($library.Filter('field_satori','','','',$false,$true).Count -eq 8)
    $excludedUnion=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $excludedUnion.UnionWith($spriteTextures);$excludedUnion.UnionWith($modelSet)
    $withoutBoth=@($library.Filter('','','','',$true,$true))
    Assert 'Sprite and 3D-model exclusions combine as the exact union of both sets' (
        $withoutBoth.Count -eq ($allNatives.Count-$excludedUnion.Count) -and
        @($withoutBoth|Where-Object {$excludedUnion.Contains($_.Id)}).Count -eq 0)
    $search.Text='field_satori'
    [Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 300
    Pump { $viewer.InspectorReady -and $viewer.SpriteReady -and $viewer.CurrentSpriteSource -eq 'data\bin\icon.nsarc > field_satori.spr' } 'book assembly'
    Assert 'Assembled book source is available without altering native assets' $viewer.SpriteReady
    $viewer.InspectFrame(1)
    Assert 'Frame stepping selects the exact source frame' ($viewer.DisplayedSourceFrame -eq 1)
    $viewer.SaveWindowImage("$run\native-view.png")
    $tabs=$viewer.Controls.Find('InspectorTabs',$true)[0]
    $tabs.SelectedIndex=1
    [Windows.Forms.Application]::DoEvents()
    $viewer.SaveWindowImage("$run\assembled-view.png")
    $grid=$viewer.Controls.Find('Textures',$true)[0]
    $grid.Rows[0].Cells[0].Value=$true
    $grid.Rows[1].Cells[0].Value=$true
    Assert 'Actual checkbox selection selects two unique PNGs' ($viewer.Selection.Count -eq 2)
    Write-Host 'UI phase: source-linked clip inspection'
    $animated=$null
    foreach($source in $library.SpriteSources.Values){
        $document=[DqixSpritePreview]::Load([IO.File]::ReadAllBytes($source.Path),$source.SHA256,$source.WideLayoutApproved)
        $supported=@($document.Clips|Where-Object {$_.SequenceVerified -and $_.FrameIndices.Length -gt 1})
        if($supported.Count -gt 0){$animated=@{Source=$source;Clip=$supported[0];Asset=$library.ById[[DqixViewerLibrary]::Field($source.Occurrences[0],'AssetId')]};break}
    }
    Assert 'A real source-linked inspection clip is available' ($null -ne $animated)
    $search.Text=$animated.Source.Source
    [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 300
    Pump { $viewer.SpriteReady -and $viewer.InspectorReady -and $viewer.CurrentSpriteSource -eq $animated.Source.Source } 'named source clip'
    Assert 'Actual filter changes retain the earlier checkbox selection' ($viewer.Selection.Count -eq 2)
    Assert 'Clip names match source metadata' ($viewer.CurrentClipNames -contains $animated.Clip.Name)
    Assert 'Playback remains paused until explicitly requested' (!$viewer.IsInspectionPlaying)
    $animationChoice=$viewer.Controls.Find('Clip',$true)[0]
    $animationChoice.SelectedItem=$animated.Clip.Name
    $playButton=$viewer.Controls.Find('PlayAnimation',$true)[0]
    $advanced=$viewer.Controls.Find('AnimationAdvancedPanel',$true)[0]
    Assert 'Advanced timing and source-frame controls are hidden by default' (!$advanced.Visible)
    Assert 'A supported animation can play without a timing checkbox or configuration' ($playButton.Enabled -and $playButton.Text -eq 'Play')
    $playButton.PerformClick()
    Assert 'Basic Play button starts preview and becomes Pause' ($viewer.IsInspectionPlaying -and $playButton.Text -eq 'Pause')
    $playButton.PerformClick()
    Assert 'Basic Pause button stops preview and becomes Play' (!$viewer.IsInspectionPlaying -and $playButton.Text -eq 'Play')
    $rate=$viewer.Controls.Find('PreviewUpdateRate',$true)[0]
    Assert 'Sprite inspection defaults to the rebased Normal baseline' ($rate.Value -eq 15)
    $viewer.Controls.Find('SlowerAnimation',$true)[0].PerformClick()
    Assert 'Slower halves the inspection rate without requiring advanced setup' ($rate.Value -eq 7.5)
    $viewer.Controls.Find('FasterAnimation',$true)[0].PerformClick()
    Assert 'Faster restores the normal inspection rate' ($rate.Value -eq 15)
    $rate.Value=60
    $viewer.Controls.Find('NormalAnimation',$true)[0].PerformClick()
    Assert 'Normal resets the visual preview speed to the rebased baseline' ($rate.Value -eq 15)
    $viewer.Controls.Find('AdvancedAnimation',$true)[0].PerformClick()
    Assert 'Advanced can reveal source-frame controls and technical information' $advanced.Visible
    $viewer.Controls.Find('AdvancedAnimation',$true)[0].PerformClick()
    Assert 'Advanced controls can be collapsed again' (!$advanced.Visible)
    $viewer.InspectClip($animated.Clip.Name,60)
    Assert 'Explicit source-linked inspection playback starts' $viewer.IsInspectionPlaying
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($clock.Elapsed.TotalMilliseconds -lt 500){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 20}
    Assert 'Inspection playback does not claim verified milliseconds' (!$animated.Clip.PlaybackVerified -and $animated.Clip.DurationsMilliseconds.Length -eq 0)
    $viewer.PauseInspection()
    Assert 'Pause control stops inspection playback' (!$viewer.IsInspectionPlaying)
    $viewer.SaveWindowImage("$run\clip-inspection.png")
    $viewer.ExportParent="$run\exports"
    $buttons=$viewer.Controls.Find('ExportOriginals',$true)
    $viewer.BeginExport("$run\exports")
    Pump { $null -ne $viewer.LastExportDirectory } 'direct exact export'
    Assert 'Desktop export creates a fresh result folder' (Test-Path -LiteralPath "$($viewer.LastExportDirectory)\export-report.json")
    $firstExport=$viewer.LastExportDirectory
    Write-Host 'UI phase: direct original-PNG export verified'
    $report=Get-Content -LiteralPath "$firstExport\export-report.json" -Raw|ConvertFrom-Json
    Assert 'Desktop export completes verification without previews' ($report.Status -eq 'completed' -and $report.AssetCount -eq 2)
    $automation=@'
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
public static class DqixFolderPickerTest
{
    public static volatile bool Accepted;
    public static string Failure;
    private delegate bool Callback(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr handle, Callback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder text, int maximum);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maximum);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr handle);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    private static string Class(IntPtr handle) { StringBuilder text = new StringBuilder(256); GetClassName(handle,text,text.Capacity); return text.ToString(); }
    private static string Text(IntPtr handle) { StringBuilder text = new StringBuilder(512); GetWindowText(handle,text,text.Capacity); return text.ToString(); }
    public static void Start(int processId, int ownerHandle)
    {
        StartAction(processId, ownerHandle, null, "OK");
    }
    public static void StartConfirmation(int processId, int ownerHandle, string button)
    {
        StartAction(processId, ownerHandle, "Replace current selection", button);
    }
    public static void StartOverwrite(int processId, int ownerHandle, string button)
    {
        StartAction(processId, ownerHandle, "Overwrite saved selection", button);
    }
    private static void StartAction(int processId, int ownerHandle, string caption, string button)
    {
        Accepted = false; Failure = null;
        Thread thread = new Thread(delegate() {
            try {
                IntPtr dialog = IntPtr.Zero;
                for (int attempt = 0; attempt < 200; attempt++) {
                    IntPtr found = IntPtr.Zero;
                    EnumWindows(delegate(IntPtr window, IntPtr parameter) {
                        uint id; GetWindowThreadProcessId(window,out id);
                        if (id != processId || window.ToInt64() == ownerHandle || Class(window) != "#32770") return true;
                        if (caption != null && Text(window) != caption) return true;
                        dialog = window;
                        bool tree = false; IntPtr ok = IntPtr.Zero;
                        EnumChildWindows(window,delegate(IntPtr child,IntPtr unused) {
                            if (Class(child) == "SysTreeView32") tree = true;
                            if (Class(child) == "Button" && Text(child).Replace("&","") == button && IsWindowEnabled(child)) ok = child;
                            return true;
                        },IntPtr.Zero);
                        if ((caption != null || tree) && ok != IntPtr.Zero) { found = ok; return false; }
                        return true;
                    },IntPtr.Zero);
                    if (found != IntPtr.Zero) {
                        bool posted = caption == null
                            ? PostMessage(found,0x00F5,IntPtr.Zero,IntPtr.Zero)
                            : PostMessage(dialog,0x0111,new IntPtr(GetDlgCtrlID(found)),found);
                        if (!posted) throw new IOException("Could not respond to own test dialog.");
                        Accepted = true; return;
                    }
                    Thread.Sleep(100);
                }
                Failure = "Own-process test dialog not found or could not be accepted.";
                PostMessage(dialog != IntPtr.Zero ? dialog : new IntPtr(ownerHandle),0x0010,IntPtr.Zero,IntPtr.Zero);
            } catch (Exception error) { Failure = error.ToString(); }
        });
        thread.IsBackground = true; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
    }
}
'@
    Add-Type -TypeDefinition $automation -ReferencedAssemblies @('System.Core')
    [DqixFolderPickerTest]::Start($PID,$viewer.Handle.ToInt32())
    Assert 'Actual export button is enabled by checkbox selection' $buttons[0].Enabled
    Write-Host 'UI phase: accepting actual own-process folder picker'
    $buttons[0].PerformClick()
    Assert 'Actual own-process folder picker is accepted' ([DqixFolderPickerTest]::Accepted -and ![DqixFolderPickerTest]::Failure)
    Pump { $viewer.LastExportDirectory -ne $firstExport } 'folder-picker export'
    Assert 'Folder picker exports only below the chosen parent' ($viewer.LastExportDirectory.StartsWith("$run\exports\",[StringComparison]::OrdinalIgnoreCase))
    Assert 'Repeated export never overwrites an earlier folder' (Test-Path -LiteralPath "$firstExport\export-report.json")
    $viewer.SaveWindowImage("$run\export-complete.png")
    Write-Host 'UI phase: sprite-centric browsing and contributing texture selection'
    $mode=$viewer.Controls.Find('BrowseMode',$true)[0]
    $search.Text=''
    $mode.SelectedIndex=1
    $grid=$viewer.ActiveResultsGrid
    Pump { $viewer.VisibleResultCount -eq $library.Sprites.Count } 'full sprite listing'
    Assert 'Full sprite listing is bounded to a hundred-row page' ($library.Sprites.Count -ge 100 -and $grid.Rows.Count -eq 100)
    Assert 'Sprite-texture exclusion is scoped to original images, not assembled sprites' (!$exclude.Visible -and !$excludeModels.Visible)
    $sourcePageOne=$grid.Rows[0].Tag
    $viewer.Controls.Find('SelectAllMatches',$true)[0].PerformClick()
    $expectedIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($source in $library.Sprites){foreach($id in $source.AssetIds){$null=$expectedIds.Add($id)}}
    Assert 'Select all sprite matches covers contributing IDs on every page' ($viewer.Selection.Count -eq $expectedIds.Count -and $expectedIds.SetEquals($viewer.Selection.AssetIds()))
    $viewer.Controls.Find('NextPage',$true)[0].PerformClick()
    Assert 'Sprite paging changes source rows without clearing native picks' ($grid.Rows.Count -eq 100 -and $grid.Rows[0].Tag -ne $sourcePageOne -and $viewer.Selection.Count -eq $expectedIds.Count)
    $viewer.Controls.Find('ClearPicks',$true)[0].PerformClick()
    $viewer.Selection.Set($book[0].Id,$true);$viewer.Selection.Set($book[1].Id,$true)
    $search.Text='field_satori'
    Pump { $viewer.SpriteReady -and $viewer.CurrentSpriteSource -eq 'data\bin\icon.nsarc > field_satori.spr' } 'sprite source browsing'
    Assert 'Sprite mode groups the eight book parts into one source result' ($viewer.VisibleResultCount -eq 1 -and $grid.Rows.Count -eq 1)
    Assert 'Sprite mode hides per-texture checkboxes' (!$grid.Columns['Selected'].Visible)
    Pump { $null -ne $grid.Rows[0].Cells['Thumbnail'].Value } 'assembled sprite thumbnail'
    $bookSource=$library.FilterSprites('field_satori','','','')[0]
    $bookFrame=[DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($bookSource.Path)).Frames[0]
    Assert 'Sprite thumbnail is an assembled frame, not an individual tile' ($grid.Rows[0].Cells['Size'].Value -eq "$($bookFrame.Width) x $($bookFrame.Height)" -and $grid.Rows[0].Cells['Thumbnail'].Value.Width -eq $bookFrame.Width -and $grid.Rows[0].Cells['Thumbnail'].Value.Height -eq $bookFrame.Height)
    Assert 'Sprite selection keeps canonical export picks independent of browsing mode' ($viewer.Selection.Count -eq 2)
    $viewer.Controls.Find('SelectSpriteTextures',$true)[0].PerformClick()
    Assert 'Select sprite textures includes all eight native parts across both frames' ($viewer.Selection.Count -eq 8)
    $viewer.Controls.Find('SelectSpriteTextures',$true)[0].PerformClick()
    Assert 'Repeated sprite selection does not duplicate native textures' ($viewer.Selection.Count -eq 8)
    $unrelated=@($library.Items|Where-Object {$_.Id -notin $book.Id})[0]
    $viewer.Selection.Set($unrelated.Id,$true)
    $viewer.Controls.Find('SelectSpriteTextures',$true)[0].PerformClick()
    Assert 'Selecting sprite textures retains unrelated existing picks' ($viewer.Selection.Count -eq 9 -and $viewer.Selection.Contains($unrelated.Id))
    $viewer.Selection.Set($unrelated.Id,$false)
    $viewer.Controls.Find('ClearPicks',$true)[0].PerformClick()
    $viewer.Controls.Find('SelectAllMatches',$true)[0].PerformClick()
    Assert 'Select all sprite matches unions contributing native IDs' ($viewer.Selection.Count -eq 8)
    Pump { $viewer.SpriteReady } 'sprite reload after selection'
    $viewer.SaveWindowImage("$run\sprite-browser.png")
    Write-Host 'UI phase: named selection persistence and replacement confirmation'
    $saved=$viewer.Controls.Find('SavedSelection',$true)[0]
    $saved.Text='Book texture work'
    $viewer.Controls.Find('SaveSelection',$true)[0].PerformClick()
    Assert 'Named group is listed after saving through the actual UI' ($saved.Items.Contains('Book texture work'))
    $service=[DqixSavedSelections]::new($library,"$run\selections")
    Assert 'Named group persists across service instances' ($service.Load('Book texture work').Count -eq 8)
    $second=[DqixTextureViewer]::new($library,"$run\selections")
    try{Assert 'A reopened viewer lists the saved group' ($second.Controls.Find('SavedSelection',$true)[0].Items.Contains('Book texture work'))}finally{$second.Dispose()}
    $viewer.Selection.Set($book[0].Id,$false)
    [DqixFolderPickerTest]::StartOverwrite($PID,$viewer.Handle.ToInt32(),'No')
    $viewer.Controls.Find('SaveSelection',$true)[0].PerformClick()
    Assert 'Declining overwrite preserves the saved group and current picks' ([DqixFolderPickerTest]::Accepted -and $service.Load('Book texture work').Count -eq 8 -and $viewer.Selection.Count -eq 7)
    [DqixFolderPickerTest]::StartOverwrite($PID,$viewer.Handle.ToInt32(),'Yes')
    $viewer.Controls.Find('SaveSelection',$true)[0].PerformClick()
    Assert 'Accepting overwrite persists precisely the current picks' ([DqixFolderPickerTest]::Accepted -and $service.Load('Book texture work').Count -eq 7)
    $service.Save('Book texture work',[string[]]$book.Id,$true)
    $viewer.Controls.Find('ClearPicks',$true)[0].PerformClick()
    Assert 'Clear picks does not delete saved groups' ($viewer.Selection.Count -eq 0 -and $service.Names().Count -eq 1)
    $saved.SelectedItem='Book texture work'
    $viewer.Controls.Find('LoadSelection',$true)[0].PerformClick()
    Assert 'Loading a saved group with no current picks requires no replacement prompt' ($viewer.Selection.Count -eq 8)
    $viewer.Controls.Find('ClearPicks',$true)[0].PerformClick()
    $viewer.Selection.Set($book[0].Id,$true)
    $saved.SelectedItem='Book texture work'
    [DqixFolderPickerTest]::StartConfirmation($PID,$viewer.Handle.ToInt32(),'No')
    $viewer.Controls.Find('LoadSelection',$true)[0].PerformClick()
    Assert 'Declining saved replacement preserves current picks' ([DqixFolderPickerTest]::Accepted -and $viewer.Selection.Count -eq 1)
    [DqixFolderPickerTest]::StartConfirmation($PID,$viewer.Handle.ToInt32(),'Yes')
    $viewer.Controls.Find('LoadSelection',$true)[0].PerformClick()
    Assert 'Accepting saved replacement loads exactly the saved native IDs' ([DqixFolderPickerTest]::Accepted -and $viewer.Selection.Count -eq 8)
    $mode.SelectedIndex=0
    $grid=$viewer.ActiveResultsGrid
    Assert 'Returning to native textures retains its independent query, saved picks and per-image controls' ($viewer.Selection.Count -eq 8 -and $viewer.VisibleResultCount -eq $library.Items.Count -and $search.Text -eq '' -and $grid.Columns['Selected'].Visible)
    Assert 'Sprite-texture exclusion control reappears with the original images tab' ($exclude.Visible -and $excludeModels.Visible)
    $search.Text='field_satori'
    Pump {$viewer.VisibleResultCount -eq 8 -and $viewer.InspectorReady} 'native saved-group checkboxes'
    Assert 'Native checkboxes reflect the loaded saved group' (@($grid.Rows|Where-Object {$_.Cells['Selected'].Value -ne $true}).Count -eq 0)
    $viewer.SaveWindowImage("$run\saved-selection.png")
    if($viewer.MapBrowser){
        $tabs.SelectedTab=$tabs.TabPages['MapTab']
        Assert 'Map browser indexes all native OBG sources separately from PNG picks' ($viewer.MapBrowser.SourceCount -eq 268)
        foreach($name in @('F01M0001','F02M0001','O00M0001')){
            $source="data\pack_lv5\minimap.gp2 > $name.obg"
            $viewer.MapBrowser.SelectSource($source)
            Pump {$viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError} "$name map preview"
            Assert "Native-layout map renders from verified source: $name" ($viewer.MapBrowser.PreviewReady -and !$viewer.MapBrowser.LastError)
            Assert "Map inspection never adds assembled previews to native picks: $name" ($viewer.Selection.Count -eq 8)
            $viewer.SaveWindowImage("$run\map-$name.png")
        }
        $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > name0.obg')
        Pump {$viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError} 'excluded Japanese source inspection'
        Assert 'Japanese OBG remains inspectable but has no admitted native tile link' (
            $viewer.MapBrowser.PreviewReady -and !$viewer.Controls.Find('InspectMapTile',$true)[0].Enabled)
        $viewer.MapBrowser.SelectSource('data\pack_lv5\minimap.gp2 > F01M0001.obg')
        Pump {$viewer.MapBrowser.PreviewReady} 'regional native tile link'
        $viewer.Controls.Find('MapTile',$true)[0].Value=7
        Assert 'Reviewed regional tile links to an admitted native PNG' $viewer.Controls.Find('InspectMapTile',$true)[0].Enabled
        $viewer.Controls.Find('InspectMapTile',$true)[0].PerformClick()
        Pump {$viewer.InspectorReady} 'regional native tile inspection'
        Assert 'Native tile link opens native inspector without changing picks' ($tabs.SelectedIndex -eq 0 -and $viewer.Selection.Count -eq 8)
        $mapPick=@($library.FindOccurrences('data\pack_lv5\minimap.gp2 > F01M0001.obg','native 8x8; tile=7; bits=4; pixelOffset=264'))
        Assert 'Native map tile has exactly one source-specific occurrence' ($mapPick.Count -eq 1)
        $viewer.Selection.Clear();$viewer.Selection.Set([DqixViewerLibrary]::Field($mapPick[0],'AssetId'),$true)
        $priorExport=$viewer.LastExportDirectory
        $viewer.BeginExport("$run\exports")
        Pump {$viewer.LastExportDirectory -ne $priorExport} 'native OBG tile byte-exact export'
        $mapReport=Get-Content "$($viewer.LastExportDirectory)\export-report.json" -Raw|ConvertFrom-Json
        Assert 'Native map tile export completes with verification, not a composed map' ($mapReport.Status -eq 'completed' -and $mapReport.AssetCount -eq 1 -and $mapReport.Verification.Count -eq 1)
        $exportAsset=Import-Csv "$($viewer.LastExportDirectory)\assets.csv"
        $original=$library.ById[[DqixViewerLibrary]::Field($mapPick[0],'AssetId')]
        Assert 'Exported OBG tile PNG is unchanged and exactly 8x8' (
            $exportAsset.Width -eq 8 -and $exportAsset.Height -eq 8 -and
            (Get-FileHash (Join-Path $viewer.LastExportDirectory $exportAsset.Path) -Algorithm SHA256).Hash -ceq
            (Get-FileHash $original.Path -Algorithm SHA256).Hash)
        $viewer.Selection.Clear();foreach($item in $book){$viewer.Selection.Set($item.Id,$true)}
    }
    $groupFiles=@(Get-ChildItem -LiteralPath "$run\selections" -Filter '*.json' -File|Where-Object {$_.Name -match '^[a-f0-9]{64}\.json$'})
    Assert 'Named group test has one isolated persisted record' ($groupFiles.Count -eq 1)
    [IO.File]::WriteAllText($groupFiles[0].FullName,'{invalid')
    $viewer.Controls.Find('LoadSelection',$true)[0].PerformClick()
    Assert 'Malformed saved group shows an explicit error without clearing picks' ($viewer.LastError -and $viewer.Selection.Count -eq 8)
    Assert 'Malformed saved group preserves every previous selected ID' (@($book|Where-Object {!$viewer.Selection.Contains($_.Id)}).Count -eq 0)
    Write-Host 'UI phase: zoom, checkerboard toggle and read-only palette inspection'
    $nativeSurface=$viewer.Controls.Find('OriginalImagePreview',$true)[0]
    $nativeTools=$viewer.Controls.Find('TextureZoomIn',$true)[0].Parent
    $zoomIn=$nativeTools.Controls.Find('TextureZoomIn',$false)[0];$zoomOut=$nativeTools.Controls.Find('TextureZoomOut',$false)[0]
    $zoomFit=$nativeTools.Controls.Find('TextureFit',$false)[0];$zoomOne=$nativeTools.Controls.Find('TextureOneToOne',$false)[0]
    $zoomBox=$nativeTools.Controls.Find('TextureZoom',$false)[0]
    # The zoom controls now sit in the 2D menu; the hidden pane controls still run the same handlers.
    function ClickHidden($Control){$Control.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Control,@([EventArgs]::Empty))}
    $nativeSurface.Zoom=1
    ClickHidden $zoomIn;ClickHidden $zoomIn
    Assert 'Zoom in doubles pixel-accurate display zoom and updates the zoom box' ($nativeSurface.Zoom -eq 4 -and [int]$zoomBox.SelectedItem -eq 4)
    ClickHidden $zoomOut
    Assert 'Zoom out halves display zoom and updates the zoom box' ($nativeSurface.Zoom -eq 2 -and [int]$zoomBox.SelectedItem -eq 2)
    ClickHidden $zoomOne
    Assert '1:1 returns the selected texture to true size' ($nativeSurface.Zoom -eq 1 -and [int]$zoomBox.SelectedItem -eq 1)
    ClickHidden $zoomFit
    Assert 'Fit chooses the largest whole zoom that fits the preview pane' ($nativeSurface.Zoom -eq $nativeSurface.FitZoom() -and @(1,2,4,8) -contains $nativeSurface.Zoom)
    $nativeSurface.Zoom=1
    $checker=$viewer.Controls.Find('TransparencyCheckerboard',$true)[0]
    Assert 'Transparency checkerboard toggle exists and defaults on' ($null -ne $checker -and $checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard)
    $checker.Checked=$false;[Windows.Forms.Application]::DoEvents()
    Assert 'Turning the checkerboard off selects a neutral solid backdrop' (!$checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Gray)
    $checker.Checked=$true;[Windows.Forms.Application]::DoEvents()
    Assert 'Turning the checkerboard on restores the transparency checkerboard' ($checker.Checked -and $viewer.PreviewAppearance.Background -eq [DqixPreviewBackground]::Checkerboard)
    Assert 'Texture control report lists the new read-only preview controls' (@([DqixTextureViewer]::MissingTextureControls($viewer.TextureControlReport())).Count -eq 0)
    $paletteTab=$tabs.TabPages['PaletteTab'];$paletteGrid=$viewer.Controls.Find('PaletteGrid',$true)[0]
    Assert 'Palette tab and read-only palette grid exist' ($null -ne $paletteTab -and $null -ne $paletteGrid -and $paletteGrid.ReadOnly -and !$paletteGrid.AllowUserToAddRows -and $paletteGrid.Columns['PaletteIndex'].ReadOnly -and $paletteGrid.Columns['PaletteHex'].ReadOnly)
    foreach($kind in @('sprite-part','nitro-texture','native-tile-sheet')){
        $found=$null;$tried=0
        foreach($occ in $library.Occurrences){
            if([DqixViewerLibrary]::Field($occ,'Kind') -ne $kind){continue}
            $path=[DqixViewerLibrary]::Field($occ,'PalettePath')
            if(!$path){continue}
            $item=$library.ById[[DqixViewerLibrary]::Field($occ,'AssetId')]
            if($null -eq $item){continue}
            $tried++
            try{$full=$library.FullPath($path)}catch{$full=$path}
            $pal=[DqixTexturePaletteReader]::Read($full,[DqixViewerLibrary]::Field($occ,'Palette'),[DqixViewerLibrary]::Field($occ,'PaletteSource'),$kind,[DqixViewerLibrary]::Field($occ,'Layout'),[DqixViewerLibrary]::Field($occ,'Bindings'),[DqixViewerLibrary]::Field($occ,'SourcePath'),$item.Name)
            if($pal.Available -and $pal.Entries.Count -gt 0 -and $pal.UsedCount -gt 0){$found=@{Item=$item;Palette=$pal;Occurrence=$occ;Path=$full};break}
            if($tried -ge 40){break}
        }
        Assert "Real $kind texture palette is read from its recorded source palette" ($null -ne $found -and $found.Palette.Available -and $found.Palette.Entries.Count -gt 0 -and $found.Palette.UsedCount -gt 0)
        $first=$found.Palette.Entries[0]
        $r=($first.Rgb555 -band 31);$g=(($first.Rgb555 -shr 5) -band 31);$b=(($first.Rgb555 -shr 10) -band 31)
        Assert "Real $kind palette colour expands RGB555 to exact RGB888" ($first.R -eq (($r -shl 3) -bor ($r -shr 2)) -and $first.G -eq (($g -shl 3) -bor ($g -shr 2)) -and $first.B -eq (($b -shl 3) -bor ($b -shr 2)) -and $first.Hex -eq (('{0:X2}{1:X2}{2:X2}' -f $first.R,$first.G,$first.B)))
        $paletteFileHash=(Get-FileHash -LiteralPath $found.Path -Algorithm SHA256).Hash
        $viewer.Inspect($found.Item)
        Pump { $viewer.InspectorReady -and $viewer.InspectedAssetId -eq $found.Item.Id } "$kind palette selection"
        $tabs.SelectedTab=$paletteTab;[Windows.Forms.Application]::DoEvents()
        Assert "Palette tab shows the selected $kind texture palette entries" ($null -ne $viewer.CurrentPalette -and $viewer.CurrentPalette.Available -and $viewer.CurrentPalette.Entries.Count -eq $paletteGrid.Rows.Count -and $paletteGrid.Rows.Count -gt 0)
        Assert "Palette grid row matches entry index, colour and used flag for $kind" ([string]$paletteGrid.Rows[0].Cells['PaletteIndex'].Value -eq [string]$viewer.CurrentPalette.Entries[0].Index -and [string]$paletteGrid.Rows[0].Cells['PaletteHex'].Value -eq ('#'+$viewer.CurrentPalette.Entries[0].Hex) -and [string]$paletteGrid.Rows[0].Cells['PaletteUsed'].Value -eq $(if($viewer.CurrentPalette.Entries[0].Used){'Yes'}else{'No'}) -and $null -ne $paletteGrid.Rows[0].Cells['PaletteSwatch'].Value)
        Assert "Palette inspection never changes the $kind palette source file" ((Get-FileHash -LiteralPath $found.Path -Algorithm SHA256).Hash -eq $paletteFileHash)
        $tabs.SelectedTab=$tabs.TabPages[0]
    }}finally{$viewer.Close();$viewer.Dispose();$library.Catalog.Dispose()}
foreach($name in $before.Keys){Assert "Native manifest preserved: $name" ((Get-FileHash -LiteralPath "$manifests\$name" -Algorithm SHA256).Hash -ceq $before[$name])}
$checks|Export-Csv -LiteralPath "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
@{Status='passed';Assertions=$checks.Count;ArtifactDirectory=$run;Checkpoint=$CheckpointPath;FolderPickerTested=$true;NativePNGsChanged=$false}|
    ConvertTo-Json|Set-Content -LiteralPath "$run\summary.json" -Encoding UTF8
Write-Host "$($checks.Count) viewer assertions passed. Artifacts: $run"
