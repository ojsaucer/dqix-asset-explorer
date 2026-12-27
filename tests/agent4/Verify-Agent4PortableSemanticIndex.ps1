# Explicit real-ROM acceptance test. Run only for an approved fresh preparation.
# Requires an existing one-file Windows release and the owner's USA ROM.
# No repository tools, build scripts or pre-existing prepared data are used.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PortableExe,
    [Parameter(Mandatory)][string]$RomPath,
    [Parameter(Mandatory)][string]$TestRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$exe = (Get-Item -LiteralPath $PortableExe).FullName
$rom = (Get-Item -LiteralPath $RomPath).FullName
$romHash = (Get-FileHash -LiteralPath $rom -Algorithm SHA256).Hash
if ($romHash -ne 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32') {
    throw 'This acceptance test expects the reviewed USA ROM.'
}
if (Test-Path -LiteralPath $TestRoot) { throw 'Use a new test root outside the checkout. Existing paths are never reused.' }
$root = (New-Item -ItemType Directory -Path $TestRoot).FullName
$app = (New-Item -ItemType Directory -Path (Join-Path $root 'portable')).FullName
$workspace = (New-Item -ItemType Directory -Path (Join-Path $root 'workspace')).FullName
$copy = Join-Path $app ([IO.Path]::GetFileName($exe))
Copy-Item -LiteralPath $exe -Destination $copy

function Invoke-Portable([string]$Step, [string]$Arguments) {
    $process = Start-Process -FilePath $copy -WorkingDirectory $app -WindowStyle Hidden -Wait -PassThru -ArgumentList $Arguments -RedirectStandardOutput (Join-Path $root "$Step.out") -RedirectStandardError (Join-Path $root "$Step.err")
    if ($process.ExitCode -ne 0) { throw "$Step failed with exit $($process.ExitCode). See $root." }
}

# The app itself must populate the active build by first open. Never call the generator manually.
Invoke-Portable 'prepare' ('-Prepare "' + $rom + '" -Workspace "' + $workspace + '" -NoOpen')
Invoke-Portable 'startup' ('-StartupProbe -Workspace "' + $workspace + '"')
$checkpoints = @(Get-ChildItem -LiteralPath $workspace -Recurse -File -Filter viewer-checkpoint.json |
    Where-Object { $_.Directory.Name -eq 'checkpoint' })
if ($checkpoints.Count -ne 1) { throw "Expected one clean build checkpoint, found $($checkpoints.Count)." }
$indexDir = Join-Path $checkpoints[0].Directory.Parent.FullName 'SEMANTIC_INDEX'
$path = Join-Path $indexDir 'semantic-index.json'
$manifestPath = Join-Path $indexDir 'semantic-index.manifest.json'
foreach ($file in $path,$manifestPath) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Portable preparation and startup left a missing semantic index file at $file" }
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.Kind -ne 'dqix-semantic-index-manifest' -or $manifest.Status -ne 'complete' -or
    $manifest.RomSHA256 -ne $romHash -or $manifest.Output.Bytes -ne (Get-Item -LiteralPath $path).Length -or
    $manifest.Output.SHA256 -ne (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash) {
    throw 'The generated semantic manifest does not match this ROM and index.'
}
$index = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
if ($index.Kind -ne 'dqix-semantic-index' -or $index.RomSHA256 -ne $romHash -or
    $index.SchemaVersion -ne 1 -or $manifest.SchemaVersion -ne 1) { throw 'Invalid semantic index identity or schema.' }
$expected = @{ monster=438; equipment=944; item=1178 }
foreach ($kind in $expected.Keys) {
    $entities = @($index.Entities | Where-Object { $_.EntityType -eq $kind })
    $ids = @($entities.EntityId | Sort-Object -Unique)
    if ($entities.Count -ne $expected[$kind] -or $ids.Count -ne $expected[$kind]) { throw "Wrong or duplicate $kind rows" }
    $named = @($entities | Where-Object { @($_.Names | Where-Object { $_.Language -eq 'en' -and $_.Name }).Count -gt 0 })
    # monster:0900 has no native display name.
    $required = if ($kind -eq 'monster') { 437 } else { $expected[$kind] }
    if ($named.Count -lt $required) { throw "Only $($named.Count) named $kind rows, expected at least $required." }
}
Write-Output "PASS portable preparation and startup produced a verified semantic index in $indexDir"
