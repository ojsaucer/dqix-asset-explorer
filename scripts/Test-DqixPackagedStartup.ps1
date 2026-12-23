<#
.SYNOPSIS
Packaged startup smoke test (R01).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixFileSafety.ps1')

$tmp=Join-Path $env:TEMP ("dqixpkg_"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $out=Join-Path $tmp 'bundle'
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $out -SourceOnly | Out-Null
    # Run dependency verification from the staged bundle.
    # The release ships no script: the dependency check runs from this checkout.
    if (@(Get-ChildItem -LiteralPath $out -Filter '*.ps1' -File).Count -ne 0) { throw 'the source bundle still ships a script' }
    & "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $out -SourceOnly
    # Verify all allowlisted files present.
    $spec=Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-release-files.json" -Raw | ConvertFrom-Json
    foreach ($name in $spec.Files) {
        if (!(Test-Path -LiteralPath (Join-Path $out $name))) { throw "Missing in bundle: $name" }
    }
    # Verify new modules present.
    foreach ($n in @('DqixDiagnostics.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchSession.cs','DqixCitationCheck.cs','DqixResearchPanel.cs')) {
        if (@(Get-ChildItem -LiteralPath $out -Recurse -File -Filter $n).Count -eq 0) { throw "Missing new module: $n" }
    }
    Write-Host "PASS: packaged startup dependency closure verified"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}