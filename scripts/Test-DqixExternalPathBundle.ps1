<#
.SYNOPSIS
External-drive path with spaces and non-ASCII bundle smoke test.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DqixFileSafety.ps1')

$tmp = Join-Path $env:TEMP ("dqixext_" + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tmp)
try {
    $cafe = 'caf' + [char]0x00E9
    $external = Join-Path $tmp ("ext drive\" + $cafe + "\project")
    [void][IO.Directory]::CreateDirectory($external)
    $out = Join-Path $external 'bundle'

    # 1-2. Build a source-only release bundle into the simulated external path.
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $out -SourceOnly | Out-Null

    # 3. Run dependency verification from that path.
    # The release ships no script: the dependency check runs from this checkout.
    if (@(Get-ChildItem -LiteralPath $out -Filter '*.ps1' -File).Count -ne 0) { throw 'the source bundle still ships a script' }
    & "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $out -SourceOnly

    # 4. Verify all allowlisted files present.
    $spec = Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-release-files.json" -Raw | ConvertFrom-Json
    foreach ($name in $spec.Files) {
        if (!(Test-Path -LiteralPath (Join-Path $out $name))) { throw "Missing in bundle: $name" }
    }

    # 5. Verify no game data in bundle: only allowlisted files (+ manifest) and their directories.
    $allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($n in $spec.Files) { [void]$allowed.Add($n) }
    [void]$allowed.Add('release-manifest.json')
    $allowedDirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($n in $allowed) {
        $d = [IO.Path]::GetDirectoryName(($n -replace '/', '\\'))
        while ($d) { [void]$allowedDirs.Add($d); $d = [IO.Path]::GetDirectoryName($d) }
    }
    $files = @(Get-ChildItem -LiteralPath $out -Recurse -File)
    foreach ($f in $files) {
        $relative = ($f.FullName.Substring($out.Length + 1) -replace '\\', '/')
        if (!$allowed.Contains($relative)) { throw "Unexpected/game data file in bundle: $relative" }
    }
    $dirs = @(Get-ChildItem -LiteralPath $out -Recurse -Directory)
    foreach ($d in $dirs) {
        $relativeDir = $d.FullName.Substring($out.Length + 1)
        if (!$allowedDirs.Contains($relativeDir)) { throw "Unexpected directory in source-only bundle: $relativeDir" }
    }
    if ($files.Count -ne @($spec.Files).Count + 1) { throw "Unexpected bundle file count: $($files.Count)" }

    Write-Host "PASS: external path bundle dependency closure verified"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}