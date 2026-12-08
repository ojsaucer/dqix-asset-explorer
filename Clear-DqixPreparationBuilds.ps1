<# .SYNOPSIS
Lists prepared build directories, or removes exactly one, on explicit request.
.DESCRIPTION
Preparation keeps every build it ever produced under a ROM scope. This command is
the only supported way to reclaim that space, and it is deliberately hard to fire:

  * it never runs as part of preparation, launch, repair or tests;
  * listing is read-only and does nothing without the removal flags;
  * removal requires -EnableCleanup plus -Build and -ConfirmBuild naming the same
    build, so a typo or a stray keystroke cannot delete anything;
  * the build currently selected by prepared-workspace.json is always refused,
    as is any path that is not a direct b-<12 hex> child of a ROM scope, any
    reparse point anywhere inside the target, and any ambiguous match.

Deletion is limited to that one directory. Scopes, pointers, ROM identity
receipts and every other build are never touched.
#>
[CmdletBinding()]
param(
    # Data workspace; resolved like every other entry point when omitted.
    [string]$Workspace,
    # Directory name to remove, for example b-3e8b15a8fadd. Omit to list.
    [string]$Build,
    # Must repeat -Build exactly. The second entry is the confirmation.
    [string]$ConfirmBuild,
    # Required for any removal. Without it this command only reports.
    [switch]$EnableCleanup
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
. "$PSScriptRoot\DqixWorkspace.ps1"

$buildPattern='^b-[0-9a-f]{12}$'
$scopePattern='^[a-f0-9]{16}$'

function Test-CleanupReparse([string]$Path, [string]$Data) {
    # Any reparse point below the target, or above it up to the data root, would
    # let a recursive delete reach bytes outside the build that was confirmed.
    for ($cursor = Get-DqixLocalPath $Path; $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $cursor }
        if ($cursor.TrimEnd('\') -ieq $Data.TrimEnd('\')) { break }
    }
    $inside = @(Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction Stop |
        Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1)
    if ($inside.Count) { return $inside[0].FullName }
    return $null
}

function Get-CleanupActiveBuild([string]$Scope) {
    $pointer = Join-Path $Scope 'prepared-workspace.json'
    if (!(Test-Path -LiteralPath $pointer -PathType Leaf)) { return $null }
    try {
        $record = Get-Content -LiteralPath $pointer -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        # An unreadable pointer cannot prove which build is live, so nothing may
        # be removed under this scope.
        throw "Refusing: prepared-workspace.json in $Scope is unreadable, so the active build cannot be identified."
    }
    $relative=$null
    if ($record.PSObject.Properties['DataWorkspaceRelative'] -and $record.DataWorkspaceRelative) {
        $relative=$record.DataWorkspaceRelative
    } elseif ($record.PSObject.Properties['DataWorkspace'] -and $record.DataWorkspace) {
        $relative=Get-DqixSafeRelativePath $record.DataWorkspace $Scope 'DataWorkspace'
    } else {
        throw "Refusing: prepared-workspace.json in $Scope does not name a data directory."
    }
    return Get-DqixLocalPath (Join-Path (Get-DqixLocalPath $Scope) ($relative -replace '/', '\'))
}

function Get-CleanupInventory([string]$Data) {
    $result = New-Object 'System.Collections.Generic.List[object]'
    foreach ($scope in @(Get-ChildItem -LiteralPath $Data -Directory -Force | Where-Object { $_.Name -match $scopePattern })) {
        $active = $null
        try { $active = Get-CleanupActiveBuild $scope.FullName } catch { $active = '<unknown>' }
        foreach ($candidate in @(Get-ChildItem -LiteralPath $scope.FullName -Directory -Force | Where-Object { $_.Name -match $buildPattern })) {
            $result.Add([pscustomobject]@{
                Scope     = $scope.Name
                Build     = $candidate.Name
                Path      = $candidate.FullName
                Incomplete = (Test-Path -LiteralPath (Join-Path $candidate.FullName 'INCOMPLETE.txt') -PathType Leaf)
                Stages    = @(Get-ChildItem -LiteralPath $candidate.FullName -Filter 'stage-*.json' -File -Force -ErrorAction SilentlyContinue).Count
                Active    = ($active -and $active.TrimEnd('\') -ieq $candidate.FullName.TrimEnd('\'))
            })
        }
    }
    return $result
}

$resolved = Resolve-DqixWorkspace $Workspace
$data = Assert-DqixPreparationWorkspace $resolved.Workspace $null
if (!(Test-Path -LiteralPath $data -PathType Container)) { throw "Data workspace does not exist: $data" }

if (!$Build -and !$EnableCleanup -and !$ConfirmBuild) {
    $inventory = @(Get-CleanupInventory $data)
    foreach ($entry in $inventory) {
        [pscustomobject]@{ Status='listed'; Scope=$entry.Scope; Build=$entry.Build; Incomplete=$entry.Incomplete; Stages=$entry.Stages; Active=$entry.Active } | ConvertTo-Json -Compress
    }
    if (!$inventory.Count) { Write-Verbose "No prepared builds under $data." }
    return
}
if (!$EnableCleanup) { throw 'Refusing: removal requires -EnableCleanup together with -Build and -ConfirmBuild. This command lists without deleting when they are absent.' }
if (!$Build) { throw 'Refusing: -EnableCleanup requires -Build naming the one directory to remove.' }
if (!$ConfirmBuild) { throw "Refusing: -EnableCleanup requires -ConfirmBuild repeating '$Build' exactly." }
if ($ConfirmBuild -cne $Build) { throw "Refusing: -ConfirmBuild does not match -Build ('$ConfirmBuild' vs '$Build')." }
if ($Build -notmatch $buildPattern) { throw "Refusing: '$Build' is not a prepared build directory name (expected b- followed by 12 lowercase hex digits)." }

$found = @(Get-CleanupInventory $data | Where-Object { $_.Build -ceq $Build })
if (!$found.Count) { throw "Refusing: no prepared build '$Build' exists under $data." }
if ($found.Count -gt 1) { throw "Refusing: '$Build' exists in more than one ROM scope; resolve the duplicate by hand." }
$target = $found[0]
# A scope that is itself a link would let a confirmed name reach bytes elsewhere,
# so it is refused before any path resolution walks through it.
$scopeItem = Get-Item -LiteralPath (Join-Path $data $target.Scope) -Force -ErrorAction Stop
if ($scopeItem.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw "Refusing: the ROM scope $($target.Scope) is a reparse point, so '$Build' cannot be addressed safely."
}
$expected = Join-Path $data (Join-Path $target.Scope $target.Build)
if (!((Get-DqixLocalPath $target.Path).TrimEnd('\') -ieq (Get-DqixLocalPath $expected).TrimEnd('\'))) {
    throw 'Refusing: the resolved build path is not the direct child of its ROM scope.'
}
if (!(Test-DqixInside $target.Path $data)) { throw 'Refusing: the build is outside the data workspace.' }
if ($target.Active) {
    throw "Refusing: '$Build' is the build selected by prepared-workspace.json. Prepare or repair a different build first, or leave this one in place."
}
$link = Test-CleanupReparse $target.Path $data
if ($link) { throw "Refusing: '$Build' contains or sits behind a reparse point ($link); deleting it could reach outside the build." }

$pointerPath = Join-Path (Join-Path $data $target.Scope) 'prepared-workspace.json'
$pointerExisted = Test-Path -LiteralPath $pointerPath -PathType Leaf
$files = @(Get-ChildItem -LiteralPath $target.Path -Recurse -Force -ErrorAction Stop)
foreach ($item in $files) {
    if ($item.Attributes -band [IO.FileAttributes]::ReadOnly) { $item.Attributes = $item.Attributes -bxor [IO.FileAttributes]::ReadOnly }
}
# Directory.Delete never prompts and never follows a link; every link was already refused.
[IO.Directory]::Delete((Get-DqixLocalPath $target.Path), $true)
if (Test-Path -LiteralPath $target.Path) { throw "Removal did not complete for $($target.Path); inspect what remains before retrying." }
if (!(Test-Path -LiteralPath (Join-Path $data $target.Scope) -PathType Container)) { throw "The ROM scope disappeared during removal: $($target.Scope)" }
if ($pointerExisted -and !(Test-Path -LiteralPath $pointerPath -PathType Leaf)) { throw 'The prepared-workspace pointer disappeared during removal.' }
[pscustomobject]@{ Status='removed'; Scope=$target.Scope; Build=$target.Build; Path=$target.Path; Entries=$files.Count } | ConvertTo-Json -Compress
