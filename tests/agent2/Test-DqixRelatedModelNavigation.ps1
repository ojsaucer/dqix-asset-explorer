<# .SYNOPSIS
Headless test for opening a related model from the Monsters and Equipment tabs.

.DESCRIPTION
Builds the real DqixTextureViewer off-screen with a synthetic prepared workspace,
a loose unit.nsbmd model, a synthetic universal inventory and a synthetic semantic
index. It opens a related model from the Monsters tab and from the Equipment & Items
tab while activeSection is already Models. After each action, the Model tab must be
visible with the requested model selected and previewed, Back must return to the
source tab, and the source entity selection must stay in place.

Run with Windows PowerShell 5.1 -STA:
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent2\Test-DqixRelatedModelNavigation.ps1
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$TestRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with Windows PowerShell 5.1 -STA.' }
if (!$Root) { $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$Root = (Resolve-Path -LiteralPath $Root).Path
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-related-model-nav-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
if (Test-Path -LiteralPath $run) { throw 'TestRoot must be fresh.' }
[void][IO.Directory]::CreateDirectory($run)
$env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}
function Write-Utf8([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Wait-Until([scriptblock]$Ready, [string]$What, [int]$Seconds = 60) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $Ready) { return }
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw ('Timed out waiting for ' + $What) }
        Start-Sleep -Milliseconds 15
    } while ($true)
}

$viewer = $null
$selectionDir = $null
try {
    if (-not ('DqixTextureViewer' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'

    $workspace = $run
    [void][IO.Directory]::CreateDirectory((Join-Path $workspace 'UNPACKED\models'))
    [void][IO.Directory]::CreateDirectory((Join-Path $workspace 'SEMANTIC_INDEX'))
    $modelSource = Join-Path $Root 'tests\qa\synthetic\unit.nsbmd'
    $modelPath = Join-Path $workspace 'UNPACKED\models\unit.nsbmd'
    Copy-Item -LiteralPath $modelSource -Destination $modelPath
    $modelSha = Sha256File $modelPath
    $modelSize = (Get-Item -LiteralPath $modelPath).Length

    $romSha = 'e' * 64
    $inventoryPath = Join-Path $run 'inventory.json'
    $row = [ordered]@{
        ResourceId = 'fat:900'; OriginalFilename = 'unit.nsbmd'; OriginalPath = 'models/unit.nsbmd';
        SourceContainer = ''; DetectedFormat = 'BMD0'; DetectionConfidence = 'none'; ResourceCategory = 'model';
        ParentResourceId = ''; ExtractionAvailability = 'on-demand'; ParsingStatus = 'not-attempted';
        IdentificationStatus = 'identified'; Size = $modelSize; SHA256 = $modelSha; Signature = '';
        ParseMessage = ''; DuplicateOf = ''; Depth = 0; Layer = ''; Note = ''; Offset = 0;
        CompressedSize = 0; DecompressedSize = -1; ChildCount = 0; WorkspacePath = ''
    }
    $inventory = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; RomSHA256 = $romSha; Entries = @($row) }
    Write-Utf8 $inventoryPath ($inventory | ConvertTo-Json -Depth 6)

    $indexDir = Join-Path $workspace 'SEMANTIC_INDEX'
    $entityModelResource = [ordered]@{
        ResourceId = 'fat:900'; RelativePath = 'models/unit.nsbmd'; Family = 'model'; Role = 'model';
        Confidence = 'verified'; Evidence = [ordered]@{ Source = 'fixture'; Record = 'fixture-model'; Note = '' }
    }
    $semantic = [ordered]@{
        Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $romSha; SourceFingerprint = ('a' * 64);
        Generator = 'test-fixture';
        Source = [ordered]@{ Inputs = @([ordered]@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) };
        Counts = [ordered]@{ Entities = 2 };
        Entities = @(
            [ordered]@{
                EntityId = 'monster:0001'; EntityType = 'monster';
                Names = @([ordered]@{ Language = 'en'; Name = 'Slime'; Kind = 'in-game'; Confidence = 'verified'; Evidence = [ordered]@{ Source = 'mon_data'; Record = '1'; Note = '' } });
                Resources = @($entityModelResource); Relationships = @();
                Internal = [ordered]@{ MonsterNumber = 1; BestiaryNumber = 1 };
                Metadata = [ordered]@{ Family = 1; Level = 1; Hp = 8; Attack = 10; Defense = 7 }
            },
            [ordered]@{
                EntityId = 'equipment:1'; EntityType = 'equipment';
                Names = @([ordered]@{ Language = 'en'; Name = 'Test Sword'; Kind = 'in-game'; Confidence = 'verified'; Evidence = [ordered]@{ Source = 'item_data'; Record = '1'; Note = '' } });
                Resources = @($entityModelResource); Relationships = @();
                Internal = [ordered]@{ EquipmentId = 1 };
                Metadata = [ordered]@{ Category = 'Sword'; CategoryLetter = 'w'; WeaponType = 'Sword'; ModelAvailability = 'model' }
            }
        )
    }
    $indexPath = Join-Path $indexDir 'semantic-index.json'
    Write-Utf8 $indexPath ($semantic | ConvertTo-Json -Depth 14)
    $manifest = [ordered]@{
        Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $romSha;
        SourceFingerprint = ('a' * 64); Generator = 'test-fixture';
        Output = [ordered]@{ Path = 'semantic-index.json'; SHA256 = (Sha256File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length }
    }
    Write-Utf8 (Join-Path $indexDir 'semantic-index.manifest.json') ($manifest | ConvertTo-Json -Depth 8)

    $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $workspace, [string[]]@())
    $library.ModelOptions = New-Object DqixModelOptions
    $library.ModelOptions.Workspace = $workspace
    $library.ModelOptions.CodeDirectory = $Root
    $library.ModelOptions.CacheDirectory = Join-Path $run 'model-cache'
    foreach ($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
        $sha = [Security.Cryptography.SHA256]::Create()
        $hit = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src\DqixDesktop') -Recurse -File -Filter $name | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Select-Object -First 1)[0]
        try { $hash = ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($hit.FullName))) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
        $library.ModelOptions.HelperHashes.Add($name, $hash)
    }

    $selectionDir = Join-Path $env:TEMP ('dqix-related-model-sel-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $viewer = [DqixTextureViewer]::new($library, $selectionDir)
    $viewer.SuppressErrorDialogs = $true
    $viewer.ShowInTaskbar = $false
    $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $viewer.Location = New-Object Drawing.Point(-10000, -10000)
    $viewer.Size = New-Object Drawing.Size(1200, 760)
    $viewer.Show()
    Wait-Until { -not $viewer.SemanticIndexBuilding } 'initial semantic index check'
    $viewer.AllFilesBrowser.SetInventoryPath($inventoryPath)
    Assert 'synthetic inventory loads without a ROM path' ($viewer.AllFilesBrowser.LoadInventory($inventoryPath) -and $null -ne $viewer.AllFilesBrowser.Inventory -and [string]::IsNullOrEmpty($viewer.AllFilesBrowser.RomPath))

    $loaded = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($indexDir, $romSha)
    Assert 'synthetic semantic index loads' $loaded.IsLoaded
    Assert 'Monsters page accepts the synthetic index' ($viewer.MonstersBrowser.SetSemanticIndex($loaded) -and $viewer.MonstersBrowser.VisibleCount -eq 1)
    Assert 'Equipment page accepts the synthetic index' ($viewer.EquipmentItemsBrowser.SetSemanticIndex($loaded) -and $viewer.EquipmentItemsBrowser.VisibleCount -eq 1)

    $viewer.NavigateTo('Models')
    $browser = $viewer.ModelBrowser
    Assert 'Models tab creates the existing model browser' ($null -ne $browser)
    Wait-Until { $browser.IndexReady -or ($browser.IndexFailed -and -not $browser.IsBusy) } 'model index attempt'
    Wait-Until { $browser.ActiveWorkers -eq 0 } 'model index workers'
    if (-not $browser.IndexReady) {
        $syntheticIndex = [DqixModelIndex]::new()
        $type = $browser.GetType()
        $type.GetField('index', $flags).SetValue($browser, $syntheticIndex)
        $type.GetField('indexFailed', $flags).SetValue($browser, $false)
        $type.GetMethod('Filter', $flags).Invoke($browser, [object[]]@($null)) | Out-Null
    }
    $browser.UseSelectedTextureOnly($false)
    Assert 'model browser is ready for related-model opening' $browser.IndexReady
    $choices = $browser.GetType().GetField('choices', $flags).GetValue($browser)

    $tabs = $viewer.Controls.Find('InspectorTabs', $true)[0]

    # Monsters flow: activeSection is already Models, the attached Monsters tab is visible.
    $tabs.SelectedTab = $tabs.TabPages['MonstersTab']
    [Windows.Forms.Application]::DoEvents()
    Assert 'Monsters tab is visible while active section remains Models' ($viewer.ActiveSection -eq 'Models' -and $tabs.SelectedTab.Name -eq 'MonstersTab')
    Assert 'synthetic monster is selected' ($viewer.MonstersBrowser.SelectEntity('monster:0001') -and $viewer.MonstersBrowser.SelectedEntityId -eq 'monster:0001')
    $monsterRelated = $viewer.MonstersBrowser.Controls.Find('MonsterRelated', $true)[0]
    $monsterOpen = $viewer.MonstersBrowser.Controls.Find('MonsterOpenRelated', $true)[0]
    Assert 'monster lists the related model' ($monsterRelated.Items.Count -ge 1 -and $viewer.MonstersBrowser.RelatedRows()[0].Item.Kind -eq 'model')
    $monsterRelated.SelectedIndex = 0
    [Windows.Forms.Application]::DoEvents()
    Assert 'monster related-model button is enabled' $monsterOpen.Enabled
    $monsterOpen.PerformClick()
    Wait-Until { $viewer.MonstersBrowser.LastOpenMessage -eq 'Models: unit.nsbmd' -and $null -ne $choices.SelectedItem -and $choices.SelectedItem.OriginalId -eq 'unit.nsbmd' } 'Monsters related model selection' 30
    Assert 'Monsters related model opens the Models tab at once' ($tabs.SelectedTab.Name -eq 'ModelTab' -and $tabs.SelectedTab.Visible -and $browser.Visible)
    Assert 'Monsters related model is selected and named in the model list' ($choices.SelectedItem.OriginalId -eq 'unit.nsbmd' -and $choices.SelectedItem.Source -like '*unit.nsbmd*' -and $browser.VisibleContextCount -ge 1 -and $browser.StatusText -notmatch 'No model selected')
    Assert 'Back to Monsters is offered and the monster selection stays in place' ($viewer.CanReturnToMonsters -and $viewer.MonstersBrowser.SelectedEntityId -eq 'monster:0001')
    $backMonsters = $viewer.Controls.Find('BackToMonsters', $true)[0]
    $backMonsters.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'Back to Monsters returns to the same monster' ($tabs.SelectedTab.Name -eq 'MonstersTab' -and $viewer.MonstersBrowser.SelectedEntityId -eq 'monster:0001' -and -not $viewer.CanReturnToMonsters)

    # Equipment flow: activeSection is still Models, the attached Equipment & Items tab is visible.
    $tabs.SelectedTab = $tabs.TabPages['EquipmentItemsTab']
    [Windows.Forms.Application]::DoEvents()
    Assert 'Equipment tab is visible while active section remains Models' ($viewer.ActiveSection -eq 'Models' -and $tabs.SelectedTab.Name -eq 'EquipmentItemsTab')
    Assert 'synthetic equipment is selected' ($viewer.EquipmentItemsBrowser.SelectEntity('equipment:1') -and $viewer.EquipmentItemsBrowser.SelectedEntityId -eq 'equipment:1')
    $equipRelated = $viewer.EquipmentItemsBrowser.Controls.Find('EquipRelated', $true)[0]
    $equipOpen = $viewer.EquipmentItemsBrowser.Controls.Find('EquipOpenRelated', $true)[0]
    Assert 'equipment lists the related model' ($equipRelated.Items.Count -ge 1)
    $equipRelated.SelectedIndex = 0
    [Windows.Forms.Application]::DoEvents()
    Assert 'equipment related-model button is enabled' $equipOpen.Enabled
    $equipOpen.PerformClick()
    Wait-Until { $viewer.EquipmentItemsBrowser.LastOpenMessage -eq 'Models: unit.nsbmd' -and $null -ne $choices.SelectedItem -and $choices.SelectedItem.OriginalId -eq 'unit.nsbmd' } 'Equipment related model selection' 30
    Assert 'Equipment related model opens the Models tab at once' ($tabs.SelectedTab.Name -eq 'ModelTab' -and $tabs.SelectedTab.Visible -and $browser.Visible)
    Assert 'Equipment related model is selected and named in the model list' ($choices.SelectedItem.OriginalId -eq 'unit.nsbmd' -and $choices.SelectedItem.Source -like '*unit.nsbmd*' -and $browser.VisibleContextCount -ge 1 -and $browser.StatusText -notmatch 'No model selected')
    Assert 'Back to Equipment is offered and the equipment selection stays in place' ($viewer.CanReturnToEquipment -and $viewer.EquipmentItemsBrowser.SelectedEntityId -eq 'equipment:1')
    $backEquipment = $viewer.Controls.Find('BackToEquipment', $true)[0]
    $backEquipment.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    Assert 'Back to Equipment returns to the same equipment row' ($tabs.SelectedTab.Name -eq 'EquipmentItemsTab' -and $viewer.EquipmentItemsBrowser.SelectedEntityId -eq 'equipment:1' -and -not $viewer.CanReturnToEquipment)

    Assert 'no ROM path is needed by the related model actions' ([string]::IsNullOrEmpty($viewer.AllFilesBrowser.RomPath))
    Write-Host "PASS: $script:checks related-model navigation checks; $run"
} finally {
    if ($null -ne $viewer) { $viewer.Dispose() }
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    if ($null -ne $selectionDir) { Remove-Item -LiteralPath $selectionDir -Recurse -Force -ErrorAction SilentlyContinue }
}
