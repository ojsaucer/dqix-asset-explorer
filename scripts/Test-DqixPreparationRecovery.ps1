# Proves recovery after an interrupted stage restore keeps the restored stage's valid receipt.
# A synthetic build has an old output moved aside as .previous-*, its matching stage receipt,
# a partial staging folder, a partial marker and the transaction journal. Recovery must put the
# old output and its receipt back, and the next stage run must reuse it without redoing it.
param(
    [string]$App = $env:DQIX_V1_APP
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if (-not $Ok) { throw ("FAIL: $Name" + $(if ($Detail) { ' - ' + $Detail } else { '' })) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}
function Write-Utf8([string]$Path, [string]$Text) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
$repo = Split-Path -Parent $PSScriptRoot
if (-not $App) {
    foreach ($candidate in @(
        (Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'),
        (Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll')
    )) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $App = $candidate; break }
    }
}
if (-not $App -or -not (Test-Path -LiteralPath $App -PathType Leaf)) {
    Write-Host 'SKIP Test-DqixPreparationRecovery: build the desktop project first; DQIXAssetExplorer.dll was not found in the Release output.'
    return
}
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' } else { 'dotnet' }
function Invoke-App([string[]]$Arguments) {
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $dotnet
    $line = @('"' + $App + '"')
    foreach ($argument in $Arguments) {
        if ($argument.StartsWith('-')) { $line += $argument } else { $line += ('"' + $argument + '"') }
    }
    $psi.Arguments = $line -join ' '
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $psi
    if (-not $process.Start()) { throw 'The application process did not start.' }
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $text = $stdout.Result + "`n" + $stderr.Result
    return [pscustomobject]@{ Exit = $process.ExitCode; Text = $text }
}

$run = Join-Path $env:TEMP ('dqix-prep-recovery-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$build = Join-Path $run 'build'
try {
    [void][IO.Directory]::CreateDirectory($build)
    $rom = 'a' * 64
    $identity = Invoke-App @('-Identity', '-Workspace', $run, '-RomSHA256', $rom)
    Assert 'the shipped identity computes the 2d stage key' ($identity.Exit -eq 0) ("exit " + $identity.Exit + ': ' + $identity.Text)
    $stageKey = $null
    foreach ($line in ($identity.Text -split "`r?`n")) {
        if ($line -match '^\s+2d\s*=\s*([0-9a-f]{64})\s*$') { $stageKey = $Matches[1]; break }
    }
    Assert 'the identity names a 64-hex 2d stage key' ($null -ne $stageKey)

    $id = 'c' * 32
    $previous = Join-Path $build ('TEXTURE_2D.previous-' + $id)
    $staging = Join-Path $build ('.2d.staging-' + $id)
    $target = Join-Path $build 'TEXTURE_2D'
    $marker = Join-Path $build '.2d.partial'
    $journal = Join-Path $build 'preparation-transaction.json'
    $receiptPath = Join-Path $build 'stage-2d.json'
    $oldText = "restored output`n"
    $oldFile = Join-Path $previous 'old.txt'
    Write-Utf8 $oldFile $oldText
    Write-Utf8 (Join-Path $staging 'partial.txt') 'partial'
    Write-Utf8 $marker 'staged'
    $oldHash = (Get-FileHash -LiteralPath $oldFile -Algorithm SHA256).Hash
    $oldBytes = (Get-Item -LiteralPath $oldFile).Length
    $receipt = [ordered]@{
        SchemaVersion = 1
        Stage = '2d'
        Directory = 'TEXTURE_2D'
        RomSHA256 = $rom
        Fingerprint = ('f' * 64)
        ApplicationFingerprint = ('e' * 64)
        CacheSchemaVersion = 1
        StageKey = $stageKey
        UpstreamKeys = [ordered]@{ textures = ('d' * 64) }
        Dependencies = @()
        Mode = 'executed'
        ReusedFrom = ''
        ActionMilliseconds = 0
        TotalMilliseconds = 0
        Files = @([ordered]@{ Path = '\TEXTURE_2D\old.txt'; SHA256 = $oldHash; Bytes = $oldBytes })
    }
    Write-Utf8 $receiptPath ($receipt | ConvertTo-Json -Depth 8)
    $receiptBefore = (Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash
    $record = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-preparation-transaction'
        TransactionId = $id
        Stage = '2d'
        Directory = 'TEXTURE_2D'
        Mode = 'staged'
        HadPrevious = $true
        ReceiptBefore = $receiptBefore
        Staging = ('.2d.staging-' + $id)
        StartedUtc = (Get-Date).ToUniversalTime().ToString('o')
    }
    Write-Utf8 $journal ($record | ConvertTo-Json -Depth 5)

    $result = Invoke-App @('-Stage', '2d', '-Build', $build, '-Workspace', $run, '-RomSHA256', $rom)
    Write-Host $result.Text
    Assert 'the interrupted run names the restored previous output' ($result.Text -match 'Recovered the interrupted 2d attempt: restored-previous')
    Assert 'the previous output is back in place byte for byte' ((Test-Path -LiteralPath (Join-Path $target 'old.txt') -PathType Leaf) -and
        ((Get-FileHash -LiteralPath (Join-Path $target 'old.txt') -Algorithm SHA256).Hash -eq $oldHash))
    Assert 'the restored stage receipt is kept unchanged' ((Test-Path -LiteralPath $receiptPath -PathType Leaf) -and
        ((Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash -eq $receiptBefore))
    Assert 'the restored stage is reused instead of re-executed' ($result.Text -match 'Reused completed stage: 2d')
    Assert 'the stage run exits 0' ($result.Exit -eq 0) ("exit " + $result.Exit + ': ' + $result.Text)
    Assert 'recovery leaves no staging folder' (-not (Test-Path -LiteralPath $staging))
    Assert 'recovery leaves no previous folder' (-not (Test-Path -LiteralPath $previous))
    Assert 'recovery leaves no journal' (-not (Test-Path -LiteralPath $journal))
    Assert 'recovery leaves no partial marker' (-not (Test-Path -LiteralPath $marker))
    $records = @(Get-ChildItem -LiteralPath $build -File -Filter 'recovery-*.json')
    Assert 'recovery writes its own record' ($records.Count -eq 1)
    Assert 'the recovery record names restored-previous' ((Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json).Action -eq 'restored-previous')

    # Preparation receipt fields: ROM SHA-256, preparation version and inventory metadata.
    $romBytes = New-Object byte[] 0x29C
    $title = [Text.Encoding]::ASCII.GetBytes('DQIXRECEIPT')
    [Array]::Copy($title, 0, $romBytes, 0, $title.Length)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('YDQE'), 0, $romBytes, 12, 4)
    [Array]::Copy([Text.Encoding]::ASCII.GetBytes('01'), 0, $romBytes, 16, 2)
    function Set-U32([byte[]]$Bytes, [int]$Offset, [long]$Value) {
        $tmp = [BitConverter]::GetBytes([int]$Value)
        [Array]::Copy($tmp, 0, $Bytes, $Offset, 4)
    }
    $fnt = 0x280
    $fat = 0x290
    $data = 0x298
    $fntBytes = [byte[]]@(8, 0, 0, 0, 0, 0, 1, 0, 5, 97, 46, 98, 105, 110, 0)
    Set-U32 $romBytes 0x20 0x200; Set-U32 $romBytes 0x2C 0x40
    Set-U32 $romBytes 0x30 0x240; Set-U32 $romBytes 0x3C 0x40
    Set-U32 $romBytes 0x40 $fnt; Set-U32 $romBytes 0x44 $fntBytes.Length
    Set-U32 $romBytes 0x48 $fat; Set-U32 $romBytes 0x4C 8
    Set-U32 $romBytes 0x50 0; Set-U32 $romBytes 0x54 0
    Set-U32 $romBytes 0x58 0; Set-U32 $romBytes 0x5C 0
    Set-U32 $romBytes 0x68 0
    [Array]::Copy($fntBytes, 0, $romBytes, $fnt, $fntBytes.Length)
    Set-U32 $romBytes $fat $data
    Set-U32 $romBytes ($fat + 4) ($data + 4)
    $romPath = Join-Path $run 'receipt-fixture.nds'
    [Array]::Copy([byte[]]@(0xDE, 0xAD, 0xBE, 0xEF), 0, $romBytes, $data, 4)
    [IO.File]::WriteAllBytes($romPath, $romBytes)
    $romHash = (Get-FileHash -LiteralPath $romPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $receiptBuild = Join-Path $run 'receipt-build'
    [void][IO.Directory]::CreateDirectory($receiptBuild)
    $inventoryStage = Invoke-App @('-Stage', 'inventory', '-Build', $receiptBuild, '-RomPath', $romPath, '-RomSHA256', $romHash, '-SourceRoot', $repo)
    Assert 'the inventory stage writes its stage receipt' ($inventoryStage.Exit -eq 0) ("exit " + $inventoryStage.Exit + ': ' + $inventoryStage.Text)
    $inventoryReceiptPath = Join-Path $receiptBuild 'stage-inventory.json'
    Assert 'the inventory stage wrote stage-inventory.json' (Test-Path -LiteralPath $inventoryReceiptPath -PathType Leaf)
    $inventoryReceipt = Get-Content -LiteralPath $inventoryReceiptPath -Raw | ConvertFrom-Json
    $inventoryFile = Join-Path $receiptBuild 'UNIVERSAL_INVENTORY\universal-inventory.json'
    $inventorySummary = Join-Path $receiptBuild 'UNIVERSAL_INVENTORY\universal-inventory-summary.json'
    Assert 'the receipt records the ROM SHA-256' ([string]$inventoryReceipt.RomSHA256 -eq $romHash)
    Assert 'the receipt records the preparation version' (-not [string]::IsNullOrWhiteSpace([string]$inventoryReceipt.PreparationVersion) -and ([string]$inventoryReceipt.PreparationVersion -match '^\d+\.\d+\.\d+'))
    Assert 'the receipt records the inventory SHA-256' ([string]$inventoryReceipt.InventorySHA256 -eq (Get-FileHash -LiteralPath $inventoryFile -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'the receipt records the inventory schema version' ([int]$inventoryReceipt.InventorySchemaVersion -eq 1)
    Assert 'the receipt records the inventory entry count' ([int]$inventoryReceipt.InventoryEntryCount -gt 0 -and [int]$inventoryReceipt.InventoryEntryCount -eq [int]((Get-Content -LiteralPath $inventorySummary -Raw | ConvertFrom-Json).Summary.TotalEntries))
    Assert 'the receipt records the inventory generation duration' ([double]$inventoryReceipt.InventoryGenerationMilliseconds -ge 0 -and [double]$inventoryReceipt.TotalMilliseconds -gt 0)
    Assert 'the receipt records the inventory summary location and hash' ([string]$inventoryReceipt.InventorySummaryPath -eq 'UNIVERSAL_INVENTORY/universal-inventory-summary.json' -and (Test-Path -LiteralPath $inventorySummary -PathType Leaf) -and [string]$inventoryReceipt.InventorySummarySHA256 -eq (Get-FileHash -LiteralPath $inventorySummary -Algorithm SHA256).Hash.ToLowerInvariant())
    # A truncated stage receipt is not reused: the next run reports it, redoes the stage and keeps the output.
    $savedInventoryHash = (Get-FileHash -LiteralPath $inventoryFile -Algorithm SHA256).Hash
    [IO.File]::WriteAllText($inventoryReceiptPath, '{"Stage":"inventory"', (New-Object Text.UTF8Encoding($false)))
    $redone = Invoke-App @('-Stage', 'inventory', '-Build', $receiptBuild, '-RomPath', $romPath, '-RomSHA256', $romHash, '-SourceRoot', $repo)
    Assert 'a truncated receipt makes the stage redo instead of reuse' ($redone.Exit -eq 0 -and $redone.Text -match 'Stage record cannot be read' -and $redone.Text -match 'redoing inventory') ("exit " + $redone.Exit + ': ' + $redone.Text)
    $redoneReceipt = Get-Content -LiteralPath $inventoryReceiptPath -Raw | ConvertFrom-Json
    Assert 'the truncated-receipt redo writes a fresh executed receipt' ($redoneReceipt.Stage -eq 'inventory' -and $redoneReceipt.Mode -eq 'executed')
    Assert 'the truncated-receipt redo keeps the inventory output byte for byte' ((Get-FileHash -LiteralPath $inventoryFile -Algorithm SHA256).Hash -eq $savedInventoryHash)
    Write-Host ("PASS: $($script:checks) preparation recovery and receipt checks.")
}
finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
exit 0
