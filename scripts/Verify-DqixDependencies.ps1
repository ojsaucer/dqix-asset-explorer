<# .SYNOPSIS
Verifies the explicit runtime file closure and the licensed, pinned converter.
#>
[CmdletBinding()]
param([string]$Workspace = '', [switch]$SourceOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# With powershell.exe -File, script-root defaults can bind before PSScriptRoot
# is populated. Resolve the default in the script body, never against the CWD.
if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = Split-Path -Parent $PSScriptRoot }
. "$PSScriptRoot\DqixFileSafety.ps1"
$root = Get-DqixLocalPath $Workspace
$spec = Get-Content -LiteralPath (Join-Path $root 'dqix-release-files.json') -Raw | ConvertFrom-Json
if ($spec.SchemaVersion -ne 1 -or @($spec.Files).Count -eq 0) { throw 'Invalid runtime manifest.' }
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$paired = @('DqixModelResources.cs','DqixResearchStore.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs')
foreach ($name in $spec.Files) {
    if ($name -notmatch '^[A-Za-z0-9][A-Za-z0-9_.-]*$' -or !$seen.Add($name) -or
        ($name -ne 'LICENSE' -and [IO.Path]::GetExtension($name) -notin @('.cs','.ps1','.json','.md','.cmd','.vbs','.txt'))) { throw "Unsafe/non-source release file: $name" }
    $path = Get-DqixLocalPath (Join-Path $root $name)
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -and ($paired -ccontains $name)) {
        $sourcePath = Get-DqixLocalPath (Join-Path $root ('src\DqixDesktop\' + $name))
        if (Test-Path -LiteralPath $sourcePath -PathType Leaf) { $path = $sourcePath }
    }
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) { throw "Required runtime file missing or empty: $name" }
}
foreach ($name in @('LICENSE','THIRD-PARTY-NOTICES.txt','dqix-release-files.json')) {
    if (!$seen.Contains($name)) { throw "Release manifest omits mandatory notice/manifest: $name" }
}
if ($spec.Tool.Path -cne 'apicula-latest-windows/apicula.exe' -or $spec.Tool.License -cne '0BSD' -or
    $spec.Tool.Notice -cne 'THIRD-PARTY-NOTICES.txt' -or $spec.Tool.SHA256 -notmatch '^[a-f0-9]{64}$') { throw 'Invalid licensed-tool contract.' }
if (!$SourceOnly) {
    $tool = Get-DqixLocalPath (Join-Path $root $spec.Tool.Path)
    if (!(Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Missing pinned converter: $tool" }
    if ((Get-FileHash -LiteralPath $tool -Algorithm SHA256).Hash -ine $spec.Tool.SHA256) { throw 'Apicula hash mismatch.' }
}
Write-Host "Verified $($seen.Count) required runtime files and notices (source-only=$SourceOnly)."
