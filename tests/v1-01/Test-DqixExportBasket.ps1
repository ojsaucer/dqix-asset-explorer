# V1.0 task 01 proof: an export basket appears complete or not at all. A process is killed at the move
# boundary, and the next export recovers the unfinished attempt. The manifest pins each delivered file
# by length and SHA256, and a reader verifies those pins. Real runs only.
param(
    [string]$SourceRoot = $env:DQIX_V1_SOURCE
)
$ErrorActionPreference = 'Stop'
$repo = if ($SourceRoot) { $SourceRoot } else { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
if ($null -eq ('DqixExportRules' -as [type])) { . (Join-Path $repo 'scripts\CompileAll2.ps1') }
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Refused([scriptblock]$Action) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message += ' ' + $_.Exception.InnerException.Message }
    }
    return $message
}
function Rows {
    $list = New-Object 'System.Collections.Generic.List[DqixGameplayRow]'
    $first = New-Object DqixGameplayRow
    $first.Table = 'B01M0001'
    $first.Instruction = 0
    $first.Opcode = 12
    $first.Parameter = 3
    $first.ParameterMeaning = 'unknown'
    $first.ByteOffset = 16
    $first.StringIndex = 1
    $first.TextEncoding = 'raw'
    $first.Text = 'first row'
    $first.Evidence = 'test'
    $list.Add($first)
    $second = New-Object DqixGameplayRow
    $second.Table = 'B01M0001'
    $second.Instruction = 1
    $second.Opcode = 12
    $second.Parameter = 4
    $second.ParameterMeaning = 'unknown'
    $second.ByteOffset = 32
    $second.StringIndex = 2
    $second.TextEncoding = 'raw'
    $second.Text = 'second row'
    $second.Evidence = 'test'
    $list.Add($second)
    return , $list
}

$run = Join-Path $env:TEMP ('v1-01\bk-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)
$destination = Join-Path $run 'basket'
$partials = { @(Get-ChildItem -LiteralPath $run -Directory -Filter 'basket.partial-*' -ErrorAction SilentlyContinue) }

# A child process writes the files and then dies without committing, exactly as a killed export does.
$childPath = Join-Path $run 'child.ps1'
$child = @'
param([string]$Repo, [string]$Destination, [string]$Mode)
$ErrorActionPreference = 'Stop'
. (Join-Path $Repo 'scripts\CompileAll2.ps1')
$basket = [DqixExportRules+DqixExportBasket]::Create($Destination)
[IO.File]::WriteAllText((Join-Path $basket.Folder 'gameplay.csv'), 'table,instruction')
[IO.File]::WriteAllText((Join-Path $basket.Folder 'gameplay.json'), '[]')
if ($Mode -eq 'after-move') { $basket.Commit() }
if ($Mode -eq 'raced') {
    [void][IO.Directory]::CreateDirectory($Destination)
    [IO.File]::WriteAllText((Join-Path $Destination 'theirs.txt'), 'not ours')
}
[Environment]::Exit(9)
'@
[IO.File]::WriteAllText($childPath, $child, (New-Object Text.UTF8Encoding($false)))

Write-Host '--- step 1: a process killed before the move leaves no destination and one partial folder'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $childPath -Repo $repo -Destination $destination -Mode 'before-move' | Out-Null
Assert 'the killed export left no destination' (-not (Test-Path -LiteralPath $destination))
$found = & $partials
Assert 'the killed export left exactly one partial folder' ($found.Count -eq 1)
Assert 'the partial folder holds the files it wrote' (Test-Path -LiteralPath (Join-Path $found[0].FullName 'gameplay.csv') -PathType Leaf)
Assert 'the partial folder holds no manifest, so it cannot look finished' (-not (Test-Path -LiteralPath (Join-Path $found[0].FullName 'basket.json')))
Assert 'the partial folder names the destination it belongs to' ((Get-Content -LiteralPath (Join-Path $found[0].FullName 'basket.partial.txt') -Raw) -match 'destination=')

Write-Host '--- step 2: the next export recovers the unfinished attempt and completes'
$report = [DqixGameplayData]::Export((Rows), $destination, 'gameplay')
Write-Host $report
Assert 'the export reports the rows it wrote' ($report -match '2 row\(s\)')
Assert 'the destination now holds the basket' (Test-Path -LiteralPath $destination -PathType Container)
Assert 'the destination holds the CSV' (Test-Path -LiteralPath (Join-Path $destination 'gameplay.csv') -PathType Leaf)
Assert 'the destination holds the JSON' (Test-Path -LiteralPath (Join-Path $destination 'gameplay.json') -PathType Leaf)
Assert 'the destination holds the schema note' (Test-Path -LiteralPath (Join-Path $destination 'gameplay.schema.md') -PathType Leaf)
$manifest = Get-Content -LiteralPath (Join-Path $destination 'basket.json') -Raw | ConvertFrom-Json
Assert 'the basket names itself as a basket' ($manifest.Kind -eq 'dqix-export-basket')
Assert 'the basket lists every file it holds' (@($manifest.Files).Count -eq 3)
Assert 'the basket names its own destination' ($manifest.Destination -eq $destination)
Assert 'the recovered partial folder is gone' ((& $partials).Count -eq 0)
Assert 'the destination holds no partial journal' (-not (Test-Path -LiteralPath (Join-Path $destination 'basket.partial.txt')))

Write-Host '--- step 3: an export into a folder that already holds a basket fails closed and says why'
$message = Refused { [DqixGameplayData]::Export((Rows), $destination, 'gameplay') }
Write-Host $message
Assert 'a second export into the same basket is refused' ($null -ne $message)
Assert 'the refusal says the destination already holds a basket or files' ($message -match 'already holds a basket or other files')
Assert 'the refusal says to choose a new name' ($message -match 'Choose a new name')
Assert 'the refused export did not change the basket' (@(Get-ChildItem -LiteralPath $destination -File).Count -eq 4)

Write-Host '--- step 4: a process killed after the move leaves a complete basket and nothing to recover'
$second = Join-Path $run 'second'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $childPath -Repo $repo -Destination $second -Mode 'after-move' | Out-Null
Assert 'the destination is complete after the move' (Test-Path -LiteralPath (Join-Path $second 'basket.json') -PathType Leaf)
Assert 'the moved basket holds the files it wrote' ((Test-Path -LiteralPath (Join-Path $second 'gameplay.csv') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $second 'gameplay.json') -PathType Leaf))
Assert 'the moved basket holds no partial journal' (-not (Test-Path -LiteralPath (Join-Path $second 'basket.partial.txt')))
Assert 'the move left no partial folder behind' (@(Get-ChildItem -LiteralPath $run -Directory -Filter 'second.partial-*' -ErrorAction SilentlyContinue).Count -eq 0)

Write-Host '--- step 5: recovery removes only the attempt that names this destination'
$other = Join-Path $run 'other'
$otherPartial = $other + '.partial-keepme'
[void][IO.Directory]::CreateDirectory($otherPartial)
[IO.File]::WriteAllText((Join-Path $otherPartial 'basket.partial.txt'), ('destination=' + $other + "`r`n"))
$stranger = Join-Path $run 'stranger.partial-nobody'
[void][IO.Directory]::CreateDirectory($stranger)
[IO.File]::WriteAllText((Join-Path $stranger 'keep.txt'), 'not ours')
[void][DqixExportRules+DqixExportBasket]::Recover($destination)
Assert 'an attempt for another destination is left alone' (Test-Path -LiteralPath $otherPartial -PathType Container)
Assert 'a folder with no journal is left alone' (Test-Path -LiteralPath (Join-Path $stranger 'keep.txt') -PathType Leaf)
$removed = [DqixExportRules+DqixExportBasket]::Recover($other)
Assert 'recovery removes the attempt that names its own destination' (@($removed).Count -eq 1)
Assert 'the removed attempt is gone' (-not (Test-Path -LiteralPath $otherPartial))

Write-Host '--- step 5b: a retry into an existing destination sweeps only its stale partial ---'
$retryFolder = Join-Path $run 'retry-folder'
[void][IO.Directory]::CreateDirectory($retryFolder)
$retrySentinel = Join-Path $retryFolder 'keep.txt'
[IO.File]::WriteAllText($retrySentinel, 'existing file')
$retryStale = $retryFolder + '.partial-staleretry'
[void][IO.Directory]::CreateDirectory($retryStale)
[IO.File]::WriteAllText((Join-Path $retryStale 'basket.partial.txt'), ('destination=' + $retryFolder + "`r`n"))
[IO.File]::WriteAllText((Join-Path $retryStale 'leftover.bin'), 'leftover')
$neighbor = Join-Path $run 'neighbor'
$neighborStale = $neighbor + '.partial-neighbor'
[void][IO.Directory]::CreateDirectory($neighborStale)
[IO.File]::WriteAllText((Join-Path $neighborStale 'basket.partial.txt'), ('destination=' + $neighbor + "`r`n"))
[IO.File]::WriteAllText((Join-Path $neighborStale 'keep.bin'), 'keep')
$retryMessage = Refused { [DqixExportRules+DqixExportBasket]::Create($retryFolder) }
Assert 'a retry into an existing destination is refused' ($null -ne $retryMessage -and $retryMessage -match 'already holds a basket or other files')
Assert 'the retry sweeps its own stale partial folder' (-not (Test-Path -LiteralPath $retryStale))
Assert 'the existing destination file stays untouched' ((Get-Content -LiteralPath $retrySentinel -Raw) -eq 'existing file')
Assert 'the existing destination holds only its original file' (@(Get-ChildItem -LiteralPath $retryFolder -Force).Count -eq 1)
Assert 'another destination partial stays untouched' ((Test-Path -LiteralPath (Join-Path $neighborStale 'basket.partial.txt') -PathType Leaf) -and ((Get-Content -LiteralPath (Join-Path $neighborStale 'keep.bin') -Raw) -eq 'keep'))
$existingFile = Join-Path $run 'already-a-file.bin'
[IO.File]::WriteAllText($existingFile, 'not a folder')
$fileStale = $existingFile + '.partial-stalefile'
[void][IO.Directory]::CreateDirectory($fileStale)
[IO.File]::WriteAllText((Join-Path $fileStale 'basket.partial.txt'), ('destination=' + $existingFile + "`r`n"))
$fileMessage = Refused { [DqixExportRules+DqixExportBasket]::Create($existingFile) }
Assert 'a retry whose destination path is an existing file is refused' ($null -ne $fileMessage -and $fileMessage -match 'already holds a file')
Assert 'the retry sweeps the partial beside an existing file' (-not (Test-Path -LiteralPath $fileStale))
Assert 'the existing file stays untouched' ((Get-Content -LiteralPath $existingFile -Raw) -eq 'not a folder')
Assert 'the other destination partial is still untouched after the second retry' (Test-Path -LiteralPath (Join-Path $neighborStale 'keep.bin') -PathType Leaf)

Write-Host '--- step 6: the containment rule still runs before a basket is made'
$protected = Join-Path $run 'protected'
[void][IO.Directory]::CreateDirectory($protected)
[DqixExportRules]::ProtectFolder($protected)
$message = Refused { [DqixExportRules+DqixExportBasket]::Create((Join-Path $protected 'basket')) }
Write-Host $message
Assert 'a basket inside a protected location is refused' ($message -match 'inside a protected location')
Assert 'the refused basket made no folder' (-not (Test-Path -LiteralPath (Join-Path $protected 'basket')))
[DqixExportRules]::Reset()

Write-Host '--- step 7: an existing empty folder is refused, not deleted'
$empty = Join-Path $run 'empty-destination'
[void][IO.Directory]::CreateDirectory($empty)
$message = Refused { [DqixExportRules+DqixExportBasket]::Create($empty) }
Write-Host $message
Assert 'a basket into an existing empty folder is refused' ($message -match 'already holds a basket or other files')
Assert 'the empty folder is still there' (Test-Path -LiteralPath $empty -PathType Container)
Assert 'the empty folder is still empty' (@(Get-ChildItem -LiteralPath $empty -Force).Count -eq 0)
Assert 'the refusal made no partial folder' (@(Get-ChildItem -LiteralPath $run -Directory -Filter 'empty-destination.partial-*').Count -eq 0)

Write-Host '--- step 8: a destination that appears while the basket is written is not deleted'
$raced = Join-Path $run 'raced'
$basket = [DqixExportRules+DqixExportBasket]::Create($raced)
[void][IO.Directory]::CreateDirectory($raced)
[IO.File]::WriteAllText((Join-Path $raced 'theirs.txt'), 'not ours')
$message = Refused { $basket.Commit() }
Write-Host $message
Assert 'the commit is refused when the destination appeared' ($message -match 'appeared while the basket was written')
Assert 'the commit names where the basket was kept' ($message -match 'the basket is kept at')
Assert 'the basket is kept, not deleted' (Test-Path -LiteralPath $basket.Folder -PathType Container)
Assert 'the file that took the name is untouched' ((Get-Content -LiteralPath (Join-Path $raced 'theirs.txt') -Raw) -eq 'not ours')
Assert 'the destination was not deleted and rebuilt' (Test-Path -LiteralPath (Join-Path $raced 'theirs.txt') -PathType Leaf)
$basket.Dispose()
Assert 'the kept basket survives Dispose' (Test-Path -LiteralPath $basket.Folder -PathType Container)
[IO.Directory]::Delete($basket.Folder, $true)

Write-Host '--- step 9: a process killed at that point leaves the destination exactly as it was'
$raceKill = Join-Path $run 'race-kill'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $childPath -Repo $repo -Destination $raceKill -Mode 'raced' | Out-Null
Assert 'the destination the racer made is still there' (Test-Path -LiteralPath $raceKill -PathType Container)
Assert 'the file the racer put there is unchanged' ((Get-Content -LiteralPath (Join-Path $raceKill 'theirs.txt') -Raw) -eq 'not ours')
Assert 'the killed attempt is still an unfinished basket' (@(Get-ChildItem -LiteralPath $run -Directory -Filter 'race-kill.partial-*').Count -eq 1)

Write-Host '--- step 10: a reader verifies a basket instead of assuming it'
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Write-Host $state.Reason
Assert 'a complete basket is reported complete' ($state.State -eq 'complete')
Assert 'the complete basket lists its files' (@($state.Files).Count -eq 3)
Assert 'nothing is reported missing' (@($state.Missing).Count -eq 0)
$saved = Join-Path $run 'gameplay.saved'
Move-Item -LiteralPath (Join-Path $destination 'gameplay.json') -Destination $saved
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Write-Host $state.Reason
Assert 'a basket that lost a file it names is damaged' ($state.State -eq 'damaged')
Assert 'the damage names the missing file' ($state.Reason -match 'gameplay.json')
Move-Item -LiteralPath $saved -Destination (Join-Path $destination 'gameplay.json')
$state = [DqixExportRules+DqixExportBasket]::Inspect($raceKill)
Assert 'a folder that is not a basket is damaged' ($state.State -eq 'damaged')
Assert 'the damage says there is no manifest' ($state.Reason -match 'holds no basket.json')
$incomplete = Join-Path $run 'incomplete'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $childPath -Repo $repo -Destination $incomplete -Mode 'before-move' | Out-Null
$state = [DqixExportRules+DqixExportBasket]::Inspect($incomplete)
Write-Host $state.Reason
Assert 'an unfinished attempt is reported incomplete, never complete' ($state.State -eq 'incomplete')
Assert 'the incomplete report names the unfinished attempt' ($state.Reason -match 'did not finish')
Assert 'the incomplete report says no basket was written' ($state.Reason -match 'no basket was written')
$removed = [DqixExportRules+DqixExportBasket]::Recover($incomplete)
Assert 'recovery removes the unfinished attempt' (@($removed).Count -eq 1)
$state = [DqixExportRules+DqixExportBasket]::Inspect($incomplete)
Assert 'the destination reports nothing after recovery' ($state.State -eq 'missing')

Write-Host '--- step 11: the manifest pins every delivered file by length and hash'
$manifest = Get-Content -LiteralPath (Join-Path $destination 'basket.json') -Raw | ConvertFrom-Json
Assert 'the manifest is schema 2' ($manifest.SchemaVersion -eq 2)
Assert 'the manifest still names itself a basket' ($manifest.Kind -eq 'dqix-export-basket')
Assert 'the manifest still names its destination' ($manifest.Destination -eq $destination)
$shaped = 0
foreach ($entry in $manifest.Files) {
    $names = @($entry.PSObject.Properties.Name)
    if (($names -contains 'Name') -and ($names -contains 'Bytes') -and ($names -contains 'SHA256')) { $shaped++ }
}
Assert 'every entry is an object with Name, Bytes and SHA256' ($shaped -eq 3)
$listed = @($manifest.Files | ForEach-Object { $_.Name })
Assert 'the manifest names the three delivered files' (((($listed | Sort-Object) -join ',')) -eq 'gameplay.csv,gameplay.json,gameplay.schema.md')
$bytesWrong = @()
$hashWrong = @()
foreach ($entry in $manifest.Files) {
    $file = Join-Path $destination $entry.Name
    if ((Get-Item -LiteralPath $file).Length -ne $entry.Bytes) { $bytesWrong += $entry.Name }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $entry.SHA256) { $hashWrong += $entry.Name }
}
Assert 'every pinned length matches the file on disk' ($bytesWrong.Count -eq 0)
Assert 'every pinned hash matches the file on disk' ($hashWrong.Count -eq 0)
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Write-Host $state.Reason
Assert 'a pinned basket is reported verified' ($state.Verified)
Assert 'a verified basket is reported complete' ($state.State -eq 'complete')
Assert 'the verified report says each file matches its Bytes and SHA256' ($state.Reason -match 'matches its Bytes and SHA256')

Write-Host '--- step 12: a file whose bytes changed after delivery is damaged and names the SHA256 field'
$target = Join-Path $destination 'gameplay.csv'
$original = [IO.File]::ReadAllBytes($target)
$changed = [byte[]]$original.Clone()
$changed[$changed.Length - 1] = [byte](($original[$original.Length - 1] + 1) % 256)
Assert 'the changed file kept its length' ($changed.Length -eq $original.Length)
[IO.File]::WriteAllBytes($target, $changed)
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Write-Host $state.Reason
Assert 'a file whose bytes changed is damaged' ($state.State -eq 'damaged')
Assert 'the changed file is not verified' (-not $state.Verified)
Assert 'the damage names the file that changed' ($state.Reason -match '"gameplay\.csv"')
Assert 'the damage names the SHA256 field' ($state.Reason -match 'failed its SHA256 check')
[IO.File]::WriteAllBytes($target, $original)
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Assert 'the restored file is verified again' ($state.Verified -and $state.State -eq 'complete')

Write-Host '--- step 13: a file whose length changed after delivery fails the Bytes check'
$target = Join-Path $destination 'gameplay.json'
$original = [IO.File]::ReadAllBytes($target)
$grown = New-Object byte[] ($original.Length + 1)
[Array]::Copy($original, $grown, $original.Length)
$grown[$original.Length] = 0x20
[IO.File]::WriteAllBytes($target, $grown)
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Write-Host $state.Reason
Assert 'a file whose length changed is damaged' ($state.State -eq 'damaged')
Assert 'the length damage names the file that changed' ($state.Reason -match '"gameplay\.json"')
Assert 'the length damage names the Bytes field' ($state.Reason -match 'failed its Bytes check')
Assert 'the length damage is not verified' (-not $state.Verified)
[IO.File]::WriteAllBytes($target, $original)
$state = [DqixExportRules+DqixExportBasket]::Inspect($destination)
Assert 'the restored basket is verified again' ($state.Verified -and $state.State -eq 'complete')

Write-Host '--- step 14: an old bare-name manifest reads but is unpinned and never verified'
$legacy = Join-Path $run 'legacy'
[void][IO.Directory]::CreateDirectory($legacy)
[IO.File]::WriteAllText((Join-Path $legacy 'old.csv'), 'old,file')
$legacyJson = '{' + "`r`n" +
    '  "SchemaVersion": 1,' + "`r`n" +
    '  "Kind": "dqix-export-basket",' + "`r`n" +
    '  "Destination": "' + $legacy.Replace('\', '\\') + '",' + "`r`n" +
    '  "Files": ["old.csv"],' + "`r`n" +
    '  "CreatedUtc": "2026-12-01T00:00:00.0000000Z"' + "`r`n" + '}' + "`r`n"
[IO.File]::WriteAllText((Join-Path $legacy 'basket.json'), $legacyJson)
$state = [DqixExportRules+DqixExportBasket]::Inspect($legacy)
Write-Host $state.Reason
Assert 'a bare-name manifest still reads' ($state.State -ne 'missing' -and $state.State -ne 'damaged')
Assert 'a bare-name manifest lists the file it names' (@($state.Files).Count -eq 1 -and $state.Files[0] -eq 'old.csv')
Assert 'a bare-name manifest is reported unpinned' ($state.State -eq 'unpinned')
Assert 'a bare-name manifest is not reported complete' (-not $state.Complete)
Assert 'a bare-name manifest is not verified' (-not $state.Verified)
Assert 'the unpinned report says the manifest is unpinned' ($state.Reason -match 'unpinned')
Assert 'the unpinned report says which file was not verified' ($state.Reason -match 'old\.csv was not verified')

Write-Host '--- step 15: a destination through a junction is refused before anything is written'
$outside = Join-Path $run 'outside'
[void][IO.Directory]::CreateDirectory($outside)
Set-Content -LiteralPath (Join-Path $outside 'keep.txt') -Value 'keep' -Encoding ASCII
$link = Join-Path $run 'link'
$linked = $true
try { New-Item -ItemType Junction -Path $link -Target $outside -ErrorAction Stop | Out-Null } catch { $linked = $false }
Assert 'a junction can be made for the check' $linked
$fileMessage = Refused { [DqixExportRules]::RequireNewFile((Join-Path $link 'escaped.txt'), 'export file') }
Assert 'a file through a junction is refused' ($fileMessage -match 'reparse point')
$basketMessage = Refused { [DqixExportRules+DqixExportBasket]::Create((Join-Path $link 'escaped-basket')) }
Assert 'a basket through a junction is refused' ($basketMessage -match 'reparse point')
Assert 'the junction target kept its file' (Test-Path -LiteralPath (Join-Path $outside 'keep.txt'))
Assert 'the junction target has no escaped file' (-not (Test-Path -LiteralPath (Join-Path $outside 'escaped.txt')))
[IO.Directory]::Delete($link)

Write-Host '--- step 16: the workspace Exports folder is usable while managed folders stay protected'
$ws = Join-Path $run 'workspace'
[void][IO.Directory]::CreateDirectory((Join-Path $ws 'Exports'))
[void][IO.Directory]::CreateDirectory((Join-Path $ws 'Roms'))
[DqixExportRules]::Reset()
[DqixExportRules]::ProtectFolder($ws)
[DqixExportRules]::AllowFolder((Join-Path $ws 'Exports'))
$accepted = [DqixExportRules]::RequireNewFile((Join-Path $ws 'Exports\ok.png'), 'export file')
Assert 'a file in the workspace Exports folder is accepted' ($accepted -eq (Join-Path $ws 'Exports\ok.png'))
$romMessage = Refused { [DqixExportRules]::RequireNewFile((Join-Path $ws 'Roms\no.png'), 'export file') }
Assert 'a file in Roms is refused as a protected location' ($romMessage -match 'protected location')
$escapeMessage = Refused { [DqixExportRules]::RequireNewFile((Join-Path $ws 'Exports\..\Roms\no.png'), 'export file') }
Assert 'a path from Exports back into Roms is refused' ($escapeMessage -match 'protected location')
[DqixExportRules]::Reset()

Write-Host "PASS: $($script:checks) export basket checks. Evidence: $run"
