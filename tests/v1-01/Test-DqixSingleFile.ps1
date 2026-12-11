# V1.0 Phase A experiment: can this app ship as one self-contained executable?
# Publishes nothing; it tests a publish folder it is given. Every number it prints was measured.
#   1. An empty folder holds only the exe. It is launched there and must reach managed code.
#   2. The extraction folder is counted before and after the launch.
#   3. DOTNET_BUNDLE_EXTRACT_BASE_DIR is set to a folder inside a test workspace, and the launch is
#      repeated, so the script can say whether the extraction follows it.
param(
    [Parameter(Mandatory = $true)][string]$PublishFolder,
    [string]$TestRoot = (Join-Path (Join-Path $env:TEMP 'v1-01') 'sf-test')
)
$ErrorActionPreference = 'Stop'
function Tree([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) { return @() }
    return @(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Sort-Object FullName)
}
function Bytes([string]$Root) {
    $sum = 0
    foreach ($file in (Tree $Root)) { $sum += $file.Length }
    return $sum
}
function Run([string]$Exe, [string]$Arguments, [hashtable]$Extra) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = $Arguments
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $info.WorkingDirectory = Split-Path -Parent $Exe
    if ($Extra) {
        foreach ($key in $Extra.Keys) { $info.EnvironmentVariables[$key] = $Extra[$key] }
    }
    $process = [System.Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEnd()
    $err = $process.StandardError.ReadToEnd()
    if (-not $process.WaitForExit(120000)) { $process.Kill(); return @{ Exit = -1; Out = $out; Err = 'timeout' } }
    return @{ Exit = $process.ExitCode; Out = $out; Err = $err }
}

$source = (Get-ChildItem -LiteralPath $PublishFolder -File | Where-Object { $_.Extension -eq '.exe' } | Select-Object -First 1)
if ($null -eq $source) { throw "No exe in $PublishFolder" }
$publishFiles = @(Get-ChildItem -LiteralPath $PublishFolder -Recurse -File -Force)
$publishBytes = Bytes $PublishFolder

if (Test-Path -LiteralPath $TestRoot) { [System.IO.Directory]::Delete($TestRoot, $true) }
$empty = Join-Path $TestRoot 'only-the-exe'
$base = Join-Path $TestRoot 'workspace/Runtime/bundle'
New-Item -ItemType Directory -Path $empty -Force | Out-Null
New-Item -ItemType Directory -Path $TestRoot -Force | Out-Null
Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $empty $source.Name)

Write-Host ("PUBLISH: {0} files, {1} bytes; exe {2} bytes" -f $publishFiles.Count, $publishBytes, $source.Length)
Write-Host ("PUBLISH LOOSE: " + (($publishFiles | ForEach-Object { $_.FullName.Substring($PublishFolder.Length + 1) }) -join '; '))
Write-Host ("EMPTY FOLDER: " + ((Tree $empty | ForEach-Object { $_.Name }) -join '; '))

$defaultRoot = Join-Path $env:TEMP '.net'
$defaultBefore = @(Tree $defaultRoot)
$spaceFolder = Join-Path $TestRoot 'espace and ünicode/dqix app'
New-Item -ItemType Directory -Path $spaceFolder -Force | Out-Null
Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $spaceFolder $source.Name)
$workspace = Join-Path $TestRoot 'empty-workspace'
New-Item -ItemType Directory -Path $workspace -Force | Out-Null

# 1. No extraction base, no dotnet on PATH: the app must still start.
$cleanPath = "$env:SystemRoot\system32;$env:SystemRoot"
$first = Run (Join-Path $empty $source.Name) "-ValidateOnly -Workspace `"$workspace`"" @{ PATH = $cleanPath; DOTNET_ROOT = ''; DOTNET_BUNDLE_EXTRACT_BASE_DIR = '' }
Start-Sleep -Milliseconds 300
$defaultAfter = @(Tree $defaultRoot)
Write-Host ("RUN 1 EXIT: " + $first.Exit)
Write-Host ("RUN 1 OUT: " + $first.Out.Trim())
Write-Host ("RUN 1 ERR: " + $first.Err.Trim().Split("`n")[0])
Write-Host ("EXTRACT DEFAULT: " + (@($defaultAfter | Where-Object { -not ($defaultBefore.FullName -contains $_.FullName) }).Count.ToString()) + " new file(s)")
$defaultNew = @($defaultAfter | Where-Object { -not ($defaultBefore.FullName -contains $_.FullName) })
if ($defaultNew.Count -gt 0) {
    Write-Host ("EXTRACT DEFAULT PATH: " + (Split-Path -Parent $defaultNew[0].FullName))
    Write-Host ("EXTRACT DEFAULT FILES: " + (($defaultNew | ForEach-Object { $_.Name }) -join '; '))
    Write-Host ("EXTRACT DEFAULT BYTES: " + (($defaultNew | Measure-Object Length -Sum).Sum))
}

# 2. Extraction base inside a test workspace.
New-Item -ItemType Directory -Path (Split-Path -Parent $base) -Force | Out-Null
$second = Run (Join-Path $empty $source.Name) "-ValidateOnly -Workspace `"$workspace`"" @{ PATH = $cleanPath; DOTNET_ROOT = ''; DOTNET_BUNDLE_EXTRACT_BASE_DIR = $base }
$extracted = @(Tree $base)
Write-Host ("RUN 2 EXIT: " + $second.Exit)
Write-Host ("RUN 2 OUT: " + $second.Out.Trim())
Write-Host ("EXTRACT BASE FILES: " + $extracted.Count.ToString())
$inside = @($extracted | Where-Object { $_.FullName.StartsWith($base, [StringComparison]::OrdinalIgnoreCase) })
Write-Host ("EXTRACT BASE INSIDE: " + $inside.Count.ToString())
if ($extracted.Count -gt 0) {
    Write-Host ("EXTRACT BASE PATH: " + (Split-Path -Parent $extracted[0].FullName))
    Write-Host ("EXTRACT BASE FILES: " + (($extracted | ForEach-Object { $_.Name }) -join '; '))
    Write-Host ("EXTRACT BASE BYTES: " + (($extracted | Measure-Object Length -Sum).Sum))
}

# 3. A path with a space and a non-ASCII character.
$third = Run (Join-Path $spaceFolder $source.Name) "-ValidateOnly -Workspace `"$workspace`"" @{ PATH = $cleanPath; DOTNET_ROOT = ''; DOTNET_BUNDLE_EXTRACT_BASE_DIR = (Join-Path $TestRoot 'workspace/Runtime/bundle-two') }
Write-Host ("RUN 3 EXIT: " + $third.Exit)
Write-Host ("RUN 3 OUT: " + $third.Out.Trim())

# 4. Without the loose files, does the app still find its model converter and movie decoder?
$names = @('ffmpeg.exe', 'apicula-latest-windows\apicula.exe')
foreach ($name in $names) {
    $shipped = Test-Path -LiteralPath (Join-Path $PublishFolder $name)
    $inBundle = $false
    if ($defaultNew.Count -gt 0) { $inBundle = @($defaultNew | Where-Object { $_.Name -eq (Split-Path -Leaf $name) }).Count -gt 0 }
    Write-Host ("DEPENDENCY " + $name + ": loose=" + $shipped + " extracted=" + $inBundle)
}
Write-Host ("EVIDENCE: " + $TestRoot)
