# V1.0 task 01 proof: an export basket appears complete or not at all. A process is killed at the move
# boundary, and the next export recovers the unfinished attempt. Real runs only.
param(
    [string]$SourceRoot = $env:DQIX_V1_SOURCE
)
$ErrorActionPreference = 'Stop'
$repo = if ($SourceRoot) { $SourceRoot } else { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
if ($null -eq ('DqixExportRules' -as [type])) { . (Join-Path $repo 'CompileAll2.ps1') }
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
. (Join-Path $Repo 'CompileAll2.ps1')
$basket = [DqixExportRules+DqixExportBasket]::Create($Destination)
[IO.File]::WriteAllText((Join-Path $basket.Folder 'gameplay.csv'), 'table,instruction')
[IO.File]::WriteAllText((Join-Path $basket.Folder 'gameplay.json'), '[]')
if ($Mode -eq 'after-move') { $basket.Commit() }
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

Write-Host '--- step 6: the containment rule still runs before a basket is made'
$protected = Join-Path $run 'protected'
[void][IO.Directory]::CreateDirectory($protected)
[DqixExportRules]::ProtectFolder($protected)
$message = Refused { [DqixExportRules+DqixExportBasket]::Create((Join-Path $protected 'basket')) }
Write-Host $message
Assert 'a basket inside a protected location is refused' ($message -match 'inside a protected location')
Assert 'the refused basket made no folder' (-not (Test-Path -LiteralPath (Join-Path $protected 'basket')))
[DqixExportRules]::Reset()

Write-Host "PASS: $($script:checks) export basket checks. Evidence: $run"
