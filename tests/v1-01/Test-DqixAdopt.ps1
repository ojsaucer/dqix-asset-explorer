# Proves the application adopts an existing prepared workspace in place: one workspace.json appears,
# every folder keeps its name and its bytes, and a second run changes nothing.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$exe = Join-Path $root 'artifacts\stage\DQIXAssetExplorer.exe'
if (-not (Test-Path $exe)) { $exe = Join-Path $root 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe' }
if (-not (Test-Path $exe)) { Write-Host 'no built application'; exit 1 }

$run = Join-Path $env:TEMP 'v1-01\adopt'
if (Test-Path $run) { Remove-Item -Recurse -Force $run }
New-Item -ItemType Directory -Force -Path $run | Out-Null
# A single file extraction goes to the run folder, not to the system TEMP folder.
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $run 'bundle'

$ws = Join-Path $run 'ws'
New-Item -ItemType Directory -Force -Path (Join-Path $ws 'VIEWER_USER_DATA'), (Join-Path $ws 'startup-cache'), (Join-Path $ws 'preferences'), (Join-Path $ws 'a5bbe96f69256d97\b-test\UNPACKED') | Out-Null
Set-Content -Encoding ASCII (Join-Path $ws 'rom-identity.json') '{"Sha256":"a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32"}'
Set-Content -Encoding ASCII (Join-Path $ws 'VIEWER_USER_DATA\selections.json') '{"kept":true}'
Set-Content -Encoding ASCII (Join-Path $ws 'startup-cache\entry.json') '{"kept":true}'
Set-Content -Encoding ASCII (Join-Path $ws 'preferences\layout.json') '{"kept":true}'
$marker = Join-Path $ws 'a5bbe96f69256d97\b-test\UNPACKED\asset.bin'
[IO.File]::WriteAllBytes($marker, [byte[]](1..64))
$before = (Get-FileHash $marker -Algorithm SHA256).Hash
$folders = @(Get-ChildItem $ws -Directory | ForEach-Object { $_.Name } | Sort-Object)
$files = @(Get-ChildItem $ws -File | ForEach-Object { $_.Name } | Sort-Object)

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) } else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}
function RunApp([string[]]$argv) {
    $outFile = Join-Path $run ('out-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $errFile = Join-Path $run ('err-' + [Guid]::NewGuid().ToString('N') + '.txt')
    $process = Start-Process $exe -ArgumentList $argv -Wait -PassThru -NoNewWindow -RedirectStandardOutput $outFile -RedirectStandardError $errFile
    $text = ''
    if (Test-Path $outFile) { $text += (Get-Content -Raw $outFile) }
    if (Test-Path $errFile) { $text += (Get-Content -Raw $errFile) }
    Remove-Item $outFile, $errFile -Force -ErrorAction SilentlyContinue
    return @{ Code = $process.ExitCode; Text = $text }
}

$r = RunApp @('-AdoptWorkspace', '-Workspace', $ws)
Check 'adopt exits 0' ($r.Code -eq 0) ("exit " + $r.Code + ": " + $r.Text)
$config = Join-Path $ws 'workspace.json'
Check 'adopt writes workspace.json' (Test-Path $config) 'no file'
$text = if (Test-Path $config) { Get-Content -Raw $config } else { '' }
Check 'the contract names its schema' ($text -match '"SchemaVersion":\s*1') $text
Check 'the layout is adopted in place' ($text -match '"Layout":\s*"adopted-in-place"') $text
Check 'the old viewer folder is mapped' ($text -match '"Viewer":\s*"VIEWER_USER_DATA"') $text
Check 'the old cache folder is mapped' ($text -match '"Cache":\s*"startup-cache"') $text
Check 'the old settings folder is mapped' ($text -match '"Settings":\s*"preferences"') $text
Check 'the adopted workspace reads as contract' ($r.Text -match 'contract, adopted in place') $r.Text
Check 'the output says the file was written' ($r.Text -match 'workspace.json: written') $r.Text

$after = (Get-FileHash $marker -Algorithm SHA256).Hash
Check 'the prepared bytes are untouched' ($after -eq $before) 'a file changed'
$foldersAfter = @(Get-ChildItem $ws -Directory | ForEach-Object { $_.Name } | Sort-Object)
Check 'no folder was added or renamed' ((($foldersAfter -join ',') -eq ($folders -join ','))) ($foldersAfter -join ',')
$filesAfter = @(Get-ChildItem $ws -File | ForEach-Object { $_.Name } | Sort-Object)
Check 'one file was added and only one' ((($filesAfter -join ',') -eq ((@($files) + @('workspace.json') | Sort-Object) -join ','))) ($filesAfter -join ',')
Check 'the selection file is untouched' ((Get-Content -Raw (Join-Path $ws 'VIEWER_USER_DATA\selections.json')) -match 'kept') 'lost'
Check 'the cache file is untouched' ((Get-Content -Raw (Join-Path $ws 'startup-cache\entry.json')) -match 'kept') 'lost'

$stamp = (Get-Item $config).LastWriteTimeUtc
Start-Sleep -Milliseconds 1200
$again = RunApp @('-AdoptWorkspace', '-Workspace', $ws)
Check 'a second adopt exits 0' ($again.Code -eq 0) ("exit " + $again.Code + ": " + $again.Text)
Check 'a second adopt leaves the file as it is' ((Get-Item $config).LastWriteTimeUtc -eq $stamp) 'the file was rewritten'
Check 'a second adopt says so' ($again.Text -match 'already there, left as it is') $again.Text

$missing = RunApp @('-AdoptWorkspace')
Check 'adopt without a folder is refused' ($missing.Code -eq 2) ('exit ' + $missing.Code)
$missingFolder = Join-Path $run 'not-there'
$absent = RunApp @('-AdoptWorkspace', '-Workspace', $missingFolder)
Check 'adopt of a missing folder is refused' ($absent.Code -eq 2 -and -not (Test-Path $missingFolder)) ('exit ' + $absent.Code)

# The real prepared workspace is read, never adopted by a test.
$real = 'C:\Users\johnn\Desktop\dqix-ws-nops2'
Check 'the real prepared workspace was not adopted' (-not (Test-Path (Join-Path $real 'workspace.json'))) 'workspace.json is there'

Write-Host ("checks " + $checks + " failed " + $failed)
if ($failed -ne 0) { exit 1 }
exit 0
