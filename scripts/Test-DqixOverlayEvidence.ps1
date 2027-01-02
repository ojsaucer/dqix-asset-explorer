[CmdletBinding()]
param(
    [string]$ArtifactDirectory,
    [string]$Workspace = ''
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$ArtifactDirectory){$ArtifactDirectory=Get-DqixTestRoot 'oe';$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$requestedWorkspace = $Workspace
if ([string]::IsNullOrWhiteSpace($requestedWorkspace)) { $requestedWorkspace = [string]$env:DQIX_PREPARED_WORKSPACE }
$workspaceRoot = ''
$unpackedDirectory = ''
function Resolve-OverlayWorkspaceRoot([string]$Path) {
    $resolved = [IO.Path]::GetFullPath($Path)
    if (Test-Path -LiteralPath $resolved -PathType Leaf) {
        if ([IO.Path]::GetFileName($resolved) -cne 'prepared-workspace.json') {
            throw "Prepared workspace input is a file but not prepared-workspace.json: $resolved"
        }
        try { $pointer = Get-Content -LiteralPath $resolved -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { throw "Prepared workspace pointer is unreadable: $resolved ($($_.Exception.Message))" }
        if ($pointer.SchemaVersion -ne 2 -or [string]$pointer.Kind -cne 'dqix-prepared-workspace' -or [string]::IsNullOrWhiteSpace([string]$pointer.DataWorkspaceRelative)) {
            throw "Prepared workspace pointer is not a usable schema-2 pointer: $resolved"
        }
        $scope = [IO.Path]::GetFullPath((Split-Path -Parent $resolved))
        $relativeData = [string]$pointer.DataWorkspaceRelative -replace '/', '\'
        if ([IO.Path]::IsPathRooted($relativeData)) { throw "Prepared workspace pointer path must be relative: $resolved" }
        $dataRoot = [IO.Path]::GetFullPath((Join-Path $scope $relativeData))
        $scopePrefix = $scope.TrimEnd('\') + '\'
        if (!$dataRoot.StartsWith($scopePrefix, [StringComparison]::OrdinalIgnoreCase)) { throw "Prepared workspace pointer escapes its scope: $resolved" }
        return $dataRoot
    }
    if (!(Test-Path -LiteralPath $resolved -PathType Container)) { throw "Prepared workspace input does not exist: $resolved" }
    if (Test-Path -LiteralPath (Join-Path $resolved 'UNPACKED') -PathType Container) { return $resolved }
    $pointerPath = Join-Path $resolved 'prepared-workspace.json'
    if (Test-Path -LiteralPath $pointerPath -PathType Leaf) { return (Resolve-OverlayWorkspaceRoot $pointerPath) }
    throw "Prepared workspace folder has neither UNPACKED nor prepared-workspace.json: $resolved"
}
if (![string]::IsNullOrWhiteSpace($requestedWorkspace)) {
    $workspaceRoot = Resolve-OverlayWorkspaceRoot $requestedWorkspace
    $unpackedDirectory = Join-Path $workspaceRoot 'UNPACKED'
    if (!(Test-Path -LiteralPath $unpackedDirectory -PathType Container)) { throw "Prepared workspace has no UNPACKED directory: $unpackedDirectory" }
} else {
    $workspaceRoot = Split-Path -Parent $PSScriptRoot
    $unpackedDirectory = Join-Path $PSScriptRoot 'UNPACKED'
}
$romTable = Join-Path $unpackedDirectory 'y9.bin'
if (!(Test-Path -LiteralPath $romTable -PathType Leaf)) {
    if (![string]::IsNullOrWhiteSpace($requestedWorkspace)) { throw "Prepared workspace UNPACKED input is missing y9.bin: $romTable" }
    Write-Output ('SKIP Overlay evidence: no prepared workspace was provided and the repo-relative input is missing (' + $romTable + '). The real overlay and runtime-evidence cases did not run.')
    return
}
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixOverlayEvidence.cs"
$run = Join-Path $ArtifactDirectory ([Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}; throw $failure }
[IO.Directory]::CreateDirectory($run) | Out-Null
$results = [Collections.Generic.List[object]]::new()
function Assert([string]$name, [bool]$condition) {
    if (!$condition) { throw "FAIL: $name" }
    $results.Add([pscustomobject]@{ Test=$name; Passed=$true })
}
function Reject([string]$name, [scriptblock]$action) {
    $failed = $false
    try { & $action | Out-Null }
    catch { $failed = $_.Exception.InnerException -is [IO.InvalidDataException] }
    Assert $name $failed
}
function Fixture([int]$padding = 0) {
    $bytes = [byte[]]::new(26 + $padding)
    [Buffer]::BlockCopy([byte[]]@(1,2,3,4),0,$bytes,0,4)
    for ($i=4; $i -lt 14; $i+=2) { $bytes[$i]=0; $bytes[$i+1]=0xf0 }
    $bytes[14]=65; $bytes[15]=65; $bytes[16]=65; $bytes[17]=0x1f
    for ($i=18; $i -lt 18+$padding; $i++) { $bytes[$i]=0xff }
    $footer = 18+$padding
    $bytes[$footer]=22+$padding; $bytes[$footer+3]=8+$padding
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint32](97-$bytes.Length)),0,$bytes,$footer+4,4)
    return ,$bytes
}
$fixture = Fixture
$decoded = [DqixOverlayEvidence]::DecodeBlz($fixture,97)
Assert 'BLZ backwards literals and overlapping backreferences decode exactly' `
    ($decoded.Length -eq 97 -and @($decoded[4..96] | Where-Object { $_ -ne 65 }).Count -eq 0)
Assert 'BLZ uncompressed prefix remains unchanged' ([BitConverter]::ToString($decoded,0,4) -ceq '01-02-03-04')
$padded = Fixture 2
Assert 'BLZ skips declared FF footer padding' ([BitConverter]::ToString([DqixOverlayEvidence]::DecodeBlz($padded,97)) -ceq [BitConverter]::ToString($decoded))
Reject 'Runtime output-size mismatch is rejected' { [DqixOverlayEvidence]::DecodeBlz($fixture,98) }
Reject 'Truncated footer is rejected' { [DqixOverlayEvidence]::DecodeBlz([byte[]]@(1,2),97) }
$bad = [byte[]]$padded.Clone(); $bad[18]=0
Reject 'Invalid footer padding is rejected' { [DqixOverlayEvidence]::DecodeBlz($bad,97) }
$bad = [byte[]]$fixture.Clone(); $bad[21]=7
Reject 'Invalid footer header length is rejected' { [DqixOverlayEvidence]::DecodeBlz($bad,97) }
$bad = [byte[]]$fixture.Clone(); $bad[17]=0x80
Reject 'Backreference before decoded bytes is rejected' { [DqixOverlayEvidence]::DecodeBlz($bad,97) }
Assert 'Bounded ASCII symbol envelope returns only terminated text' `
    ([DqixOverlayEvidence]::ReadAsciiString([byte[]]@(65,66,0,67),0,4) -ceq 'AB')
Reject 'Unterminated symbol is rejected' { [DqixOverlayEvidence]::ReadAsciiString([byte[]]@(65,66),0,2) }
Reject 'Non-ASCII symbol bytes are not silently replaced' { [DqixOverlayEvidence]::ReadAsciiString([byte[]]@(128,0),0,2) }
Reject 'Symbol envelope cannot escape decoded image' { [DqixOverlayEvidence]::ReadAsciiString([byte[]]@(65,0),1,2) }
$table = [IO.File]::ReadAllBytes($romTable)
foreach ($id in @(3,17)) {
    $record = $null
    for ($p=0; $p -le $table.Length-32; $p+=32) {
        if ([BitConverter]::ToUInt32($table,$p) -eq $id) { $record=$p; break }
    }
    if ($null -eq $record) { throw "Runtime overlay $id missing." }
    $path = Join-Path (Join-Path $unpackedDirectory 'overlay') ('overlay_{0:D4}.bin' -f $id)
    $before = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $bytes = [IO.File]::ReadAllBytes($path)
    $size = [BitConverter]::ToUInt32($table,$record+8)
    $image = [DqixOverlayEvidence]::DecodeBlz($bytes,$size)
    Assert "Real overlay $id matches runtime initialized image size" ($image.Length -eq $size)
    Assert "Real overlay $id input remains unchanged" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $before)
}
& "$PSScriptRoot\Get-DqixRuntimeResourceEvidence.ps1" -Workspace $workspaceRoot -RomRoot $unpackedDirectory -OutputPath "$run\runtime.json"
$runtime = Get-Content -LiteralPath "$run\runtime.json" -Raw | ConvertFrom-Json
Assert 'Runtime-symbol extraction resolves all bounded strings and terminated slots' ($runtime.ResolvedStrings.Count -eq 13 -and $runtime.SpriteSlots.Count -eq 15)
Assert 'BG runtime selectors identify gl archive rather than withheld PACs' ($runtime.ResolvedStrings[0].Value -ceq 'data/ani/gl.gp2' -and $runtime.ResolvedStrings[1].Value -ceq 'gl_<LG>.pac')
Assert 'Runtime field sprite table binds an exact NARC member and slot' ($runtime.SpriteSlots[0].SourceContext -ceq 'data/bin/icon.nsarc > tsubo_01.spr' -and $runtime.SpriteSlots[0].SpriteSlot -eq 5)
Assert 'Runtime names do not claim wide-pixel order, PAC palette mapping or publication' (!$runtime.WideSpriteOrderVerified -and !$runtime.WithheldPACPaletteAssociationsVerified -and !$runtime.PublicationPerformed)
$failed = $false
try { & "$PSScriptRoot\Get-DqixRuntimeResourceEvidence.ps1" -Workspace $workspaceRoot -RomRoot $unpackedDirectory -OutputPath "$run\runtime.json" | Out-Null }
catch { $failed=$_.Exception.Message -like '*fresh file*' }
Assert 'Existing runtime evidence is never overwritten' $failed
$results | Export-Csv -LiteralPath "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
Write-Host "$($results.Count) overlay-evidence assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}
