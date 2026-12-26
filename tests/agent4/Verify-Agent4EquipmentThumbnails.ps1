# Agent 4 independent check of the Equipment & Items thumbnail page (release fc4357a).
# Runs in Windows PowerShell 5.1 -STA with the release head worktree.
# - Workspace: prepared workspace that holds SEMANTIC_INDEX (read only).
# It drives the real DqixEquipmentItemPage with the real semantic index and a C# thumbnail
# resolver, so the page's shared worker path runs (not the PowerShell runspace fallback).
# It checks mode parity, view-mode restore, one request per row, no request on repaint or
# scroll, no resolver call on the UI thread, and the honest no-picture path. Failures do not
# stop the run; the RESULT line counts them.
[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Worktree = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
if (!$Worktree) { $Worktree = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Worktree = (Resolve-Path $Worktree).Path
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
$script:checks = 0; $script:passes = 0; $script:fails = New-Object 'System.Collections.Generic.List[string]'
function Check([string]$Name, [bool]$Value, [string]$Detail = '') {
    $script:checks++
    if ($Value) { $script:passes++; Write-Output ("PASS " + $Name) }
    else { $script:fails.Add($Name + $(if ($Detail) { ' | ' + $Detail } else { '' })); Write-Output ("FAIL " + $Name + $(if ($Detail) { ' | ' + $Detail } else { '' })) }
}
function Get-Field($Object, [string]$Name) {
    $type = $Object.GetType()
    while ($null -ne $type) {
        $field = $type.GetField($Name, [Reflection.BindingFlags]'Instance,NonPublic,Public')
        if ($null -ne $field) { return $field.GetValue($Object) }
        $type = $type.BaseType
    }
    throw ('No field ' + $Name)
}
if (-not ('Dqix.Working.DqixEquipmentItemPage' -as [type])) { . (Join-Path $Worktree 'scripts\CompileAll2.ps1') }
$productAssembly = $null
foreach ($candidate in [AppDomain]::CurrentDomain.GetAssemblies()) {
    if ($null -ne $candidate.GetType('Dqix.Working.DqixEquipmentItemPage')) { $productAssembly = $candidate; break }
}
if ($null -eq $productAssembly -or [String]::IsNullOrEmpty($productAssembly.Location)) { throw 'The compiled product assembly was not found.' }
Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using Dqix.Working;
public static class A4EquipmentThumbProbe
{
    public static ConcurrentDictionary<string, int> Counts = new ConcurrentDictionary<string, int>();
    public static HashSet<string> FailFor = new HashSet<string>(StringComparer.Ordinal);
    public static int UiThreadId;
    public static int UiCalls;
    public static int OffUiCalls;
    public static int SleepMs;
    public static Bitmap Picture = new Bitmap(12, 12);
    public static void Reset() { Counts.Clear(); FailFor.Clear(); UiCalls = 0; OffUiCalls = 0; SleepMs = 0; }
    public static int Total { get { int t = 0; foreach (int v in Counts.Values) t += v; return t; } }
    public static DqixEquipmentThumbnail Resolve(DqixSemanticEntity entity)
    {
        Counts.AddOrUpdate(entity.EntityId, 1, delegate(string key, int value) { return value + 1; });
        if (Thread.CurrentThread.ManagedThreadId == UiThreadId) UiCalls++; else OffUiCalls++;
        if (SleepMs > 0) Thread.Sleep(SleepMs);
        if (FailFor.Contains(entity.EntityId)) return DqixEquipmentThumbnail.Unavailable("Synthetic cause for " + entity.EntityId);
        return DqixEquipmentThumbnail.Picture(new Bitmap(12, 12));
    }
    public static Func<DqixSemanticEntity, DqixEquipmentThumbnail> Resolver { get { return Resolve; } }
}
'@ -ReferencedAssemblies @($productAssembly.Location, 'System.Drawing', 'System.Core')

$index = [Dqix.Working.DqixSemanticIndex]::Load($Workspace, '')
if (-not $index.IsLoaded) { throw ('Semantic index did not load from ' + $Workspace) }
$equipment = @($index.ByType('equipment')).Count
$items = @($index.ByType('item')).Count
Write-Output ("INDEX entities={0} equipment={1} items={2}" -f $index.EntityCount, $equipment, $items)
Check 'Real index loads with 944 equipment and 1,178 items' ($index.EntityCount -eq 2560 -and $equipment -eq 944 -and $items -eq 1178)

$run = Join-Path $env:TEMP ('a4-eqthumb-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)
$form = New-Object Windows.Forms.Form
$form.Name = 'A4EquipmentThumbHost'; $form.ShowInTaskbar = $false
$form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
$form.Location = New-Object Drawing.Point(-20000, -20000); $form.Size = New-Object Drawing.Size(1360, 900)
$uiThread = [Threading.Thread]::CurrentThread.ManagedThreadId
[A4EquipmentThumbProbe]::UiThreadId = $uiThread
try {
    # ---- 1. parity of both modes, selection, keyboard, view-state restore ----
    $page = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page)
    [void]$form.Handle; [void]$page.Handle
    [Windows.Forms.Application]::DoEvents()
    $page.ViewStatePath = Join-Path $run 'eq-view\equipment-item-view.json'
    Check 'Page loads the real semantic index' ($page.SetSemanticIndex($index) -and $page.VisibleCount -eq 2122)
    Check 'Count text reports 2,122 of 2,122 (944 equipment, 1,178 items)' ($page.CountText -match '^2,122 of 2,122 equipment and items \(944 equipment, 1,178 items\)')
    $opened = New-Object 'System.Collections.Generic.List[string]'
    $page.OpenResourceHandler = [Func[string,string]]{ param([string]$id) $opened.Add($id); return ('opened:' + $id) }
    Check 'Page starts in list mode' ((-not $page.ThumbnailMode) -and $page.ViewMode -ceq 'list')
    $listRows = $page.CurrentPageRows(); $thumbRows = $page.ThumbnailRows()
    Check 'List and thumbnail modes show the same 100 rows and labels on page 1' ($listRows.Count -eq 100 -and $thumbRows.Count -eq 100 -and ((@($listRows | ForEach-Object { $_.Entity.EntityId }) -join ',') -ceq (@($thumbRows | ForEach-Object { $_.Entity.EntityId }) -join ',')) -and ((@($listRows | ForEach-Object { $_.Label }) -join '|') -ceq (@($thumbRows | ForEach-Object { $_.Label }) -join '|')))
    $pagingOk = ($page.PageCount -eq 22) -and ($page.PageLabelText -ceq '1-100 of 2122')
    Check 'Paging matches in both modes (22 pages, page label 1-100 of 2122)' $pagingOk ("pages={0} label=[{1}]" -f $page.PageCount, $page.PageLabelText)
    foreach ($order in @(@('Name', $false), @('ItemId', $true), @('Category', $false), @('ModelAvailability', $true))) {
        $page.SetSort($order[0], [bool]$order[1])
        $a = (@($page.CurrentPageRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
        $b = (@($page.ThumbnailRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
        Check ("Sort {0} desc={1} gives the same order in list and thumbnail mode" -f $order[0], $order[1]) ($a -ceq $b)
    }
    $page.SetSort('Name', $false); $page.EntityTypeFilter = 'equipment'; $page.FilterField = 'Category'; $page.FilterValue = 'weapon'
    $a = (@($page.CurrentPageRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
    $b = (@($page.ThumbnailRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
    $filterOk = ($a -ceq $b) -and ($page.VisibleCount -eq 268) -and ($page.CountText -match '^268 of 2,122 equipment and items \(268 equipment, 0 items\)')
    Check 'Type and field filter give the same rows and count in both modes' $filterOk ("count=[{0}]" -f $page.CountText)
    $page.ResetFilters(); $page.SearchText = 'Rusty Sword'
    $a = (@($page.CurrentPageRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
    $b = (@($page.ThumbnailRows() | ForEach-Object { $_.Entity.EntityId }) -join ',')
    Check 'Search gives the same rows in both modes' ($a -ceq $b -and $page.VisibleCount -eq 2)
    $page.ResetFilters()
    $null = $page.SelectEntity('equipment:20024')
    Check 'Selection is shared between the list and the thumbnail list' ($page.SelectedEntityId -ceq 'equipment:20024' -and $page.ThumbnailSelectedEntityId -ceq 'equipment:20024' -and $page.ThumbnailSelectedIndex -ge 0 -and $page.ThumbnailRows()[$page.ThumbnailSelectedIndex].Entity.EntityId -ceq 'equipment:20024')
    $opened.Clear()
    Check 'Keyboard Enter in list mode opens the default related resource' ($page.HandleListKey([Windows.Forms.Keys]::Enter) -and $opened.Count -eq 1 -and $opened[0] -ceq 'fat:6449!889')
    $page.ViewMode = 'thumbnails'; [Windows.Forms.Application]::DoEvents()
    Check 'View mode switch changes to thumbnail mode' ($page.ThumbnailMode -and $page.ViewMode -ceq 'thumbnails')
    $opened.Clear()
    Check 'Keyboard Enter in thumbnail mode opens the same resource' ($page.HandleListKey([Windows.Forms.Keys]::Enter) -and $opened.Count -eq 1 -and $opened[0] -ceq 'fat:6449!889')
    $null = $page.SelectEntity('item:20024')
    $null = $page.SelectEntity('equipment:20024')
    Check 'Back history works in thumbnail mode' ($page.BackEnabled -and $page.HandleListKey([Windows.Forms.Keys]::Alt -bor [Windows.Forms.Keys]::Left) -and $page.SelectedEntityId -ceq 'item:20024' -and $page.ThumbnailSelectedEntityId -ceq 'item:20024')
    $page.ViewMode = 'thumbnails'; $page.SetSort('ItemId', $true); $page.Language = 'de'
    $statePath = $page.ViewStatePath
    $page.SaveViewState()
    Check 'View state file records the thumbnail view mode' ((Test-Path -LiteralPath $statePath) -and ([IO.File]::ReadAllText($statePath) -match '"ViewMode":"thumbnails"'))
    $page2 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page2); [void]$page2.Handle
    $page2.ViewStatePath = $statePath
    Check 'New page restores ViewMode=thumbnails from equipment-item-view.json' ($page2.SetSemanticIndex($index) -and $page2.ViewMode -ceq 'thumbnails' -and $page2.ThumbnailMode -and $page2.Language -ceq 'de' -and $page2.SortField -ceq 'ItemId' -and $page2.SortDescending)
    $page.ViewMode = 'list'; $page.SaveViewState()
    $page3 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page3); [void]$page3.Handle
    $page3.ViewStatePath = $statePath
    Check 'New page restores ViewMode=list from equipment-item-view.json' ($page3.SetSemanticIndex($index) -and $page3.ViewMode -ceq 'list' -and -not $page3.ThumbnailMode)
    $page3.Dispose(); $page2.Dispose(); $page.Dispose()

    # ---- 2. one request per row on a small page (search Metal, 48 rows); repaint and scroll add none ----
    $page4 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page4); [void]$page4.Handle
    $page4.ViewStatePath = Join-Path $run 'eq-view-4\equipment-item-view.json'
    $page4.ViewMode = 'thumbnails'; $page4.SearchText = 'Metal'
    [A4EquipmentThumbProbe]::Reset()
    $page4.ThumbnailResolver = [A4EquipmentThumbProbe]::Resolver
    [void]$page4.SetSemanticIndex($index)
    [Windows.Forms.Application]::DoEvents()
    Check 'Small search page drains its thumbnail worker' ($page4.WaitForThumbnails(60000))
    $rows4 = $page4.ThumbnailRows()
    $pageCount4 = $rows4.Count
    Write-Output ("MEASURE smallPage rows={0} resolverCalls={1} images={2} uiCalls={3} offUiCalls={4}" -f $pageCount4, [A4EquipmentThumbProbe]::Total, $page4.ThumbnailImageCount, [A4EquipmentThumbProbe]::UiCalls, [A4EquipmentThumbProbe]::OffUiCalls)
    Check 'The small page has fewer rows than the store queue limit (rows < 64)' ($pageCount4 -gt 0 -and $pageCount4 -lt 64)
    $oneEach = ($pageCount4 -gt 0)
    foreach ($r in $rows4) { $n = 0; if (-not [A4EquipmentThumbProbe]::Counts.TryGetValue($r.Entity.EntityId, [ref]$n) -or $n -ne 1) { $oneEach = $false } }
    Check 'Each row on a small page asks the resolver exactly once' ($oneEach -and [A4EquipmentThumbProbe]::Total -eq $pageCount4 -and $page4.ThumbnailImageCount -eq $pageCount4) ("rows={0} total={1} images={2}" -f $pageCount4, [A4EquipmentThumbProbe]::Total, $page4.ThumbnailImageCount)
    Check 'Every resolver call ran off the UI thread' ([A4EquipmentThumbProbe]::UiCalls -eq 0 -and [A4EquipmentThumbProbe]::OffUiCalls -eq $pageCount4) ("ui={0} off={1}" -f [A4EquipmentThumbProbe]::UiCalls, [A4EquipmentThumbProbe]::OffUiCalls)
    $before = [A4EquipmentThumbProbe]::Total
    [Windows.Forms.Application]::DoEvents()
    $page4.Refresh(); $page4.Update()
    $snap = New-Object Drawing.Bitmap 1200, 800
    $page4.DrawToBitmap($snap, (New-Object Drawing.Rectangle 0, 0, 1200, 800)); $snap.Dispose()
    $lv = Get-Field $page4 'thumbnails'
    $topBefore = $lv.Items[0].Bounds.Top
    $lv.Items[$lv.Items.Count - 5].EnsureVisible()
    [Windows.Forms.Application]::DoEvents()
    $topAfter = $lv.Items[0].Bounds.Top
    $page4.ViewMode = 'list'; [Windows.Forms.Application]::DoEvents()
    $page4.ViewMode = 'thumbnails'; [Windows.Forms.Application]::DoEvents()
    for ($k = 0; $k -lt 5; $k++) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 }
    $after = [A4EquipmentThumbProbe]::Total
    Check 'Repaint, scroll, DoEvents and mode switches add no thumbnail request' ($after -eq $before -and $after -eq $pageCount4 -and [A4EquipmentThumbProbe]::UiCalls -eq 0 -and $page4.ThumbnailImageCount -eq $pageCount4) ("before={0} after={1} images={2}" -f $before, $after, $page4.ThumbnailImageCount)
    Write-Output ("MEASURE scroll topBefore={0} topAfter={1}" -f $topBefore, $topAfter)
    Check 'Scroll position really moved in the thumbnail list' ($topAfter -lt $topBefore) ("item0TopBefore={0} item0TopAfter={1}" -f $topBefore, $topAfter)
    $page4.Dispose()

    # ---- 3. a full 100-row page: does every row get its own request and picture? ----
    $pageFull = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($pageFull); [void]$pageFull.Handle
    $pageFull.ViewStatePath = Join-Path $run 'eq-view-full\equipment-item-view.json'
    [A4EquipmentThumbProbe]::Reset()
    [A4EquipmentThumbProbe]::SleepMs = 5
    $pageFull.ViewMode = 'thumbnails'
    $pageFull.ThumbnailResolver = [A4EquipmentThumbProbe]::Resolver
    [void]$pageFull.SetSemanticIndex($index)
    [Windows.Forms.Application]::DoEvents()
    [void]$pageFull.WaitForThumbnails(60000)
    $rowsFull = $pageFull.ThumbnailRows()
    $lvFull = Get-Field $pageFull 'thumbnails'; $imgFull = Get-Field $pageFull 'thumbImages'
    $zeroImages = @($lvFull.Items | Where-Object { $_.ImageIndex -eq 0 } | ForEach-Object { $_.Tag.Entity.EntityId })
    $causeFull = @($lvFull.Items | Where-Object { $_.Tag.ThumbnailCause.Length -gt 0 } | ForEach-Object { $_.Tag.ThumbnailCause } | Select-Object -Unique)
    Write-Output ("MEASURE fullPage rows={0} resolverCalls={1} images={2} rowsShowingImage0={3} rowsWithCause={4} resolverSleepMs=5" -f $rowsFull.Count, [A4EquipmentThumbProbe]::Total, $imgFull.Images.Count, $zeroImages.Count, @($lvFull.Items | Where-Object { $_.Tag.ThumbnailCause.Length -gt 0 }).Count)
    Check 'A full 100-row page asks the resolver once for every row (100 requests)' ($rowsFull.Count -eq 100 -and [A4EquipmentThumbProbe]::Total -eq 100) ("rows={0} resolverCalls={1}" -f $rowsFull.Count, [A4EquipmentThumbProbe]::Total)
    Check 'A full 100-row page shows 100 row pictures' ($imgFull.Images.Count -eq 100) ("images={0}" -f $imgFull.Images.Count)
    Check 'No row on a full page points at image index 0 unless it owns image 0' ($zeroImages.Count -le 1) ("rowsShowingImage0={0}" -f $zeroImages.Count)
    Check 'Every full-page row without its own picture shows a cause' (@($lvFull.Items | Where-Object { $_.Tag.ThumbnailCause.Length -eq 0 -and $_.Tag.Entity.EntityId -ne $lvFull.Items[0].Tag.Entity.EntityId } | Where-Object { $_.ImageIndex -eq 0 }).Count -eq 0) ("rowsShowingImage0={0}" -f $zeroImages.Count)
    $pageFull.Dispose()

    # ---- 4. background work keeps the UI thread responsive ----
    $page5 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page5); [void]$page5.Handle
    $page5.ViewStatePath = Join-Path $run 'eq-view-5\equipment-item-view.json'
    $page5.ViewMode = 'thumbnails'; $page5.SearchText = 'Metal'
    [A4EquipmentThumbProbe]::Reset()
    [A4EquipmentThumbProbe]::SleepMs = 60
    $page5.ThumbnailResolver = [A4EquipmentThumbProbe]::Resolver
    $store5 = Get-Field $page5 'thumbnailStore'
    [void]$page5.SetSemanticIndex($index)
    $watch = [Diagnostics.Stopwatch]::StartNew(); $gapWatch = [Diagnostics.Stopwatch]::StartNew()
    $maxGap = 0; $loops = 0; $lv5 = Get-Field $page5 'thumbnails'
    while (-not $store5.IsQuiescent -and $watch.ElapsedMilliseconds -lt 20000) {
        [Windows.Forms.Application]::DoEvents()
        $g = $gapWatch.ElapsedMilliseconds; if ($g -gt $maxGap) { $maxGap = $g }; $gapWatch.Restart(); $loops++
        if ($loops -eq 8 -and $lv5.Items.Count -gt 10) { $lv5.Items[$lv5.Items.Count - 5].EnsureVisible() }
        Start-Sleep -Milliseconds 1
    }
    $loadMs = $watch.ElapsedMilliseconds
    $rows5 = $page5.ThumbnailRows()
    Check 'Scrolling during load drains with exactly one request per row' ($page5.WaitForThumbnails(60000) -and [A4EquipmentThumbProbe]::Total -eq $rows5.Count -and [A4EquipmentThumbProbe]::UiCalls -eq 0) ("rows={0} total={1} ui={2}" -f $rows5.Count, [A4EquipmentThumbProbe]::Total, [A4EquipmentThumbProbe]::UiCalls)
    Check 'No UI-thread resolver call and UI loop stayed responsive during 60 ms background work per row' ([A4EquipmentThumbProbe]::UiCalls -eq 0 -and $maxGap -lt 500) ("ui={0} maxGapMs={1}" -f [A4EquipmentThumbProbe]::UiCalls, $maxGap)
    Write-Output ("MEASURE loadMs={0} rows={1} uiLoops={2} maxUiGapMs={3} resolverSleepMs=60" -f $loadMs, $rows5.Count, $loops, $maxGap)
    $page5.Dispose()

    # ---- 5. no-picture path is honest (mixed page) ----
    $page6 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page6); [void]$page6.Handle
    $page6.ViewStatePath = Join-Path $run 'eq-view-6\equipment-item-view.json'
    $page6.ViewMode = 'thumbnails'; $page6.SearchText = 'Metal'
    [void]$page6.SetSemanticIndex($index)
    [Windows.Forms.Application]::DoEvents()
    $rows6 = $page6.ThumbnailRows()
    $failIds = New-Object 'System.Collections.Generic.HashSet[string]'
    for ($i = 0; $i -lt $rows6.Count; $i += 3) { [void]$failIds.Add($rows6[$i].Entity.EntityId) }
    [A4EquipmentThumbProbe]::Reset()
    foreach ($id in $failIds) { [void][A4EquipmentThumbProbe]::FailFor.Add($id) }
    $page6.ThumbnailResolver = [A4EquipmentThumbProbe]::Resolver
    $page6.RefreshThumbnails(); [Windows.Forms.Application]::DoEvents()
    Check 'Mixed picture/no-picture page drains' ($page6.WaitForThumbnails(60000))
    $tiles6 = Get-Field $page6 'thumbnails'; $img6 = Get-Field $page6 'thumbImages'
    $rows6 = $page6.ThumbnailRows()
    $listByKey = @{}
    foreach ($r in $rows6) { $listByKey[$r.Entity.EntityId] = $r.Label }
    $badCause = 0; $badText = 0; $badTip = 0; $badImage = 0; $badLabel = 0; $badPicture = 0; $failIndexes = @{}
    foreach ($item in $tiles6.Items) {
        $row = $item.Tag; $id = $row.Entity.EntityId
        if ($row.Label -cne $listByKey[$id]) { $badLabel++ }
        if ($failIds.Contains($id)) {
            $wantCause = 'Synthetic cause for ' + $id
            if ($page6.ThumbnailCauseOf($id) -cne $wantCause) { $badCause++ }
            if ($item.Text -cne ($listByKey[$id] + "`n" + $wantCause)) { $badText++ }
            if ($item.ToolTipText -cne ($listByKey[$id] + ' - ' + $wantCause)) { $badTip++ }
            if ($item.ImageIndex -ne -1) { $badImage++; $failIndexes[$item.ImageIndex] = 1 }
        } else {
            if ($page6.ThumbnailCauseOf($id) -cne '') { $badCause++ }
            if ($item.Text -cne $listByKey[$id]) { $badText++ }
            if ($item.ToolTipText -cne $listByKey[$id]) { $badTip++ }
            if ($item.ImageIndex -lt 0) { $badPicture++ }
        }
    }
    Write-Output ("MEASURE mixedPage rows={0} failedRows={1} images={2} failedRowsWithImage={3} indexes={4}" -f $rows6.Count, $failIds.Count, $img6.Images.Count, $badImage, ((@($failIndexes.Keys) | Sort-Object) -join ','))
    Check 'No-picture rows keep their label and show the real cause in text and tooltip' ($badCause -eq 0 -and $badText -eq 0 -and $badTip -eq 0 -and $badLabel -eq 0) ("cause={0} text={1} tip={2} label={3}" -f $badCause, $badText, $badTip, $badLabel)
    Check 'No-picture rows never show another row picture (image index is -1)' ($badImage -eq 0) ("noPictureRowsWithAnImage={0} indexes={1}" -f $badImage, ((@($failIndexes.Keys) | Sort-Object) -join ','))
    Check 'Picture rows show their own picture and a clean label' ($badPicture -eq 0 -and $img6.Images.Count -eq ($rows6.Count - $failIds.Count)) ("badPicture={0} images={1} expectedImages={2}" -f $badPicture, $img6.Images.Count, ($rows6.Count - $failIds.Count))
    Check 'ThumbnailLabels keeps all row labels without the cause line' (((@($page6.ThumbnailLabels) -join '|') -ceq (@($rows6 | ForEach-Object { $_.Label }) -join '|')))
    $page6.Dispose()

    # ---- 6. the release test's PowerShell resolver runs on the UI thread (Runspace fallback) ----
    $page7 = New-Object Dqix.Working.DqixEquipmentItemPage
    $form.Controls.Add($page7); [void]$page7.Handle
    $page7.ViewStatePath = Join-Path $run 'eq-view-7\equipment-item-view.json'
    $page7.ViewMode = 'thumbnails'; $page7.SearchText = 'Metal'
    [void]$page7.SetSemanticIndex($index)
    [Windows.Forms.Application]::DoEvents()
    $script:psCalls = 0; $script:psUiCalls = 0; $script:psOffUiCalls = 0
    $script:psPic = New-Object Drawing.Bitmap 16, 16
    $page7.ThumbnailResolver = [System.Func[Dqix.Working.DqixSemanticEntity,Dqix.Working.DqixEquipmentThumbnail]]{
        param($entity)
        $script:psCalls++
        if ([Threading.Thread]::CurrentThread.ManagedThreadId -eq $uiThread) { $script:psUiCalls++ } else { $script:psOffUiCalls++ }
        return [Dqix.Working.DqixEquipmentThumbnail]::Picture($script:psPic)
    }
    $page7.RefreshThumbnails()
    [void]$page7.WaitForThumbnails(60000)
    Write-Output ("MEASURE scriptblockResolver rows={0} calls={1} uiThread={2} offUiThread={3} images={4}" -f $page7.ThumbnailRows().Count, $script:psCalls, $script:psUiCalls, $script:psOffUiCalls, $page7.ThumbnailImageCount)
    Check 'A PowerShell scriptblock resolver is invoked on the UI thread through the page Runspace fallback' ($script:psCalls -gt 0 -and $script:psUiCalls -eq $script:psCalls -and $script:psOffUiCalls -eq 0 -and $page7.ThumbnailImageCount -gt 0) ("calls={0} ui={1} off={2}" -f $script:psCalls, $script:psUiCalls, $script:psOffUiCalls)
    $page7.Dispose()
    Write-Output ("RESULT total={0} pass={1} fail={2}" -f $script:checks, $script:passes, $script:fails.Count)
    foreach ($f in $script:fails) { Write-Output ("FAILED: " + $f) }
    $code = if ($script:fails.Count -eq 0) { 0 } else { 1 }
    exit $code
} finally {
    try { $form.Close() } catch { }
    try { $form.Dispose() } catch { }
    try { [void][IO.Directory]::Delete($run, $true) } catch { }
}
