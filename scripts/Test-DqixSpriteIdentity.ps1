<#
.SYNOPSIS
Pins how sprite preview identities are built and resolved.
.DESCRIPTION
A sprite preview identity names a composition of a source - a frame or a clip -
and never a native asset. This suite pins the single derivation used by the
viewer: the exact strings, the parent a preview identity resolves back to, the
frame marker rule, and the property that a frame identity is never equal to the
source it came from, so it cannot stand in for the asset identity.

ROM-free: it compiles the preview helper and nothing else.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixSpriteIdentity' -as [type])) {
    if ('DqixTextureCatalog' -as [type]) { throw 'Run sprite identity tests in a fresh PowerShell process (catalog and export are compiled together).' }
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureExport.cs'))
}
$checks = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name" }
    $checks.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Throws([scriptblock]$action) {
    try { & $action | Out-Null } catch { return $true }
    return $false
}
Assert 'a frame identity is source + marker + index' ([DqixSpriteIdentity]::Frame('sprite:a', 3) -ceq 'sprite:a:frame:3')
Assert 'a clip identity is source + separator + clip name' ([DqixSpriteIdentity]::Clip('sprite:a', 'walk') -ceq 'sprite:a:walk')
Assert 'frame derivation is deterministic' ([DqixSpriteIdentity]::Frame('sprite:a', 3) -ceq [DqixSpriteIdentity]::Frame('sprite:a', 3))
Assert 'different frames of one source differ' ([DqixSpriteIdentity]::Frame('sprite:a', 1) -cne [DqixSpriteIdentity]::Frame('sprite:a', 2))
Assert 'the frame index is invariant-culture digits' ([DqixSpriteIdentity]::Frame('s', 0) -ceq 's:frame:0' -and [DqixSpriteIdentity]::Frame('s', 12) -ceq 's:frame:12')
Assert 'a source name with spaces and unicode survives derivation' ([DqixSpriteIdentity]::Frame('chr é 01', 7) -ceq 'chr é 01:frame:7')
Assert 'a frame of a source that already contains the marker resolves to that source' ([DqixSpriteIdentity]::Parent([DqixSpriteIdentity]::Frame('x:frame:9', 1)) -ceq 'x:frame:9')
Assert 'an empty source is refused' (Throws { [void][DqixSpriteIdentity]::Frame('', 1) })
Assert 'a negative frame index is refused' (Throws { [void][DqixSpriteIdentity]::Frame('s', -1) })
Assert 'an empty clip name is refused' (Throws { [void][DqixSpriteIdentity]::Clip('s', '') })
Assert 'an empty identity is refused' (Throws { [void][DqixSpriteIdentity]::Parent('') })
Assert 'a frame identity is recognised' ([DqixSpriteIdentity]::IsFrame('sprite:a:frame:3'))
Assert 'a frame marker without digits is not a frame' (-not [DqixSpriteIdentity]::IsFrame('sprite:a:frame:'))
Assert 'a non-numeric frame tail is not a frame' (-not [DqixSpriteIdentity]::IsFrame('sprite:a:frame:x'))
Assert 'a plain source is not a frame' (-not [DqixSpriteIdentity]::IsFrame('sprite:a'))
Assert 'an empty identity is not a frame' (-not [DqixSpriteIdentity]::IsFrame(''))
Assert 'a marker with no source is not a frame' (-not [DqixSpriteIdentity]::IsFrame(':frame:3'))
Assert 'a clip identity is not a frame' (-not [DqixSpriteIdentity]::IsFrame('sprite:a:walk'))
Assert 'a frame identity resolves to its source' ([DqixSpriteIdentity]::Parent('sprite:a:frame:3') -ceq 'sprite:a')
Assert 'a plain source resolves to itself' ([DqixSpriteIdentity]::Parent('sprite:a') -ceq 'sprite:a')
Assert 'a source with separators is never split by Parent' ([DqixSpriteIdentity]::Parent('a:b:c') -ceq 'a:b:c')
Assert 'a clip identity is not guessed at without its source' ([DqixSpriteIdentity]::Parent('sprite:a:walk') -ceq 'sprite:a:walk')
Assert 'a nested source resolves through its frame marker' ([DqixSpriteIdentity]::Parent('ns:sub:frame:12') -ceq 'ns:sub')
Assert 'a clip identity resolves against its own source' ([DqixSpriteIdentity]::ParentOf('sprite:a:walk', 'sprite:a') -ceq 'sprite:a')
Assert 'a frame identity resolves against its own source' ([DqixSpriteIdentity]::ParentOf('sprite:a:frame:4', 'sprite:a') -ceq 'sprite:a')
Assert 'a bare source resolves against itself' ([DqixSpriteIdentity]::ParentOf('sprite:a', 'sprite:a') -ceq 'sprite:a')
Assert 'an unrelated identity resolves to nothing' ($null -eq [DqixSpriteIdentity]::ParentOf('other:walk', 'sprite:a'))
Assert 'a source that is only a prefix is not a match' ($null -eq [DqixSpriteIdentity]::ParentOf('sprite:ab', 'sprite:a'))
Assert 'a nested source keeps its separators when matched' ([DqixSpriteIdentity]::ParentOf('ns:sub:frame:1', 'ns:sub') -ceq 'ns:sub')
Assert 'a clip identity never equals its source' ([DqixSpriteIdentity]::Clip('sprite:a', 'walk') -cne [DqixSpriteIdentity]::ParentOf([DqixSpriteIdentity]::Clip('sprite:a', 'walk'), 'sprite:a'))
$roundTrip = @(@(0, 1, 99, 3600) | ForEach-Object { [DqixSpriteIdentity]::Parent([DqixSpriteIdentity]::Frame('chr/01 a', $_)) -ceq 'chr/01 a' } | Where-Object { -not $_ })
Assert 'every frame resolves back to the exact source it was built from' ($roundTrip.Count -eq 0)
Assert 'a frame identity never equals its source' ([DqixSpriteIdentity]::Frame('sprite:a', 3) -cne [DqixSpriteIdentity]::Parent([DqixSpriteIdentity]::Frame('sprite:a', 3)))

Assert 'two frames share one source but stay distinct identities' ([DqixSpriteIdentity]::Parent([DqixSpriteIdentity]::Frame('sprite:a', 1)) -ceq [DqixSpriteIdentity]::Parent([DqixSpriteIdentity]::Frame('sprite:a', 2)) -and [DqixSpriteIdentity]::Frame('sprite:a', 1) -cne [DqixSpriteIdentity]::Frame('sprite:a', 2))
Assert 'the marker constant is the one the format uses' ([DqixSpriteIdentity]::FrameMarker -ceq ':frame:')
Write-Host "$($checks.Count) sprite identity assertions passed."
