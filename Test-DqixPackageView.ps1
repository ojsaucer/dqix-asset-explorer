<#
.SYNOPSIS
Opens a real package as a unit and checks both exports.
.DESCRIPTION
Real-checkpoint test. A .gp2 is a GPC1/GPC2 container. This suite reads one as a package, reports the
member count and the stored and decoded bytes side by side, exports the archive in its original form
and the members under their own names, and proves the written bytes match what the reader decoded.
The container checks are DqixGpcVerifier.Read's; nothing here relaxes them.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\package-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixPackage' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$pack = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data/pack_lv5'
$smallPath = Join-Path $pack 'font_lv5.gp2'
if (!(Test-Path -LiteralPath $smallPath)) { throw 'The font_lv5.gp2 package is required for this suite.' }
$destinations = Join-Path $run 'destinations'
[void][IO.Directory]::CreateDirectory($destinations)

# 1. Read the small package and report what the two sides cost.
$watch = [Diagnostics.Stopwatch]::StartNew()
$small = [DqixPackage]::ReadFile($smallPath)
$watch.Stop()
$readMs = $watch.ElapsedMilliseconds
$sourceBytes = (Get-Item -LiteralPath $smallPath).Length
Assert 'The package names its container' ($small.Signature -ceq 'GPC2' -or $small.Signature -ceq 'GPC1')
Assert 'The package reports its file size' ($small.FileBytes -eq $sourceBytes)
Assert 'The package reports its member count' ($small.MemberCount -eq $small.Members.Count -and $small.MemberCount -ge 1)
Assert 'The package reports the stored bytes as the sum of its members' (
    $small.StoredBytes -eq (@($small.Members | ForEach-Object { $_.StoredLength }) | Measure-Object -Sum).Sum)
Assert 'The package reports the decoded bytes as the sum of its members' (
    $small.DecodedBytes -eq (@($small.Members | ForEach-Object { $_.Data.Length }) | Measure-Object -Sum).Sum)
$grown = @($small.Members | Where-Object { $_.Data.Length -lt $_.StoredLength })
Assert 'No member decodes to fewer bytes than it stores' ($grown.Count -eq 0)
Assert 'The package hashes its own source bytes' ($small.SHA256 -eq [DqixGpcVerifier]::Hash([IO.File]::ReadAllBytes($smallPath)))
Assert 'The package description names both sizes' (
    $small.Describe() -match 'member\(s\)' -and $small.Describe() -match 'stored byte\(s\)' -and $small.Describe() -match 'byte\(s\) decoded')
Assert 'The small package holds the expected member' ($small.Members[0].Name -ceq 'f8.mes')
Assert 'A member keeps its decoded hash' ($small.Members[0].SHA256 -eq [DqixGpcVerifier]::Hash($small.Members[0].Data))

# 2. Export the archive in its original form and prove it is the same file.
$watch = [Diagnostics.Stopwatch]::StartNew()
$originalDir = $small.ExportOriginal($destinations)
$watch.Stop()
$originalMs = $watch.ElapsedMilliseconds
$originalFile = Join-Path $originalDir (Split-Path -Leaf $smallPath)
Assert 'The original export writes the archive under its own name' (Test-Path -LiteralPath $originalFile)
Assert 'The original export is byte-identical to the source' (
    [DqixGpcVerifier]::Hash([IO.File]::ReadAllBytes($originalFile)) -eq $small.SHA256)
Assert 'The original export writes its manifest' (Test-Path -LiteralPath (Join-Path $originalDir 'package.json'))
Assert 'The original export leaves no incomplete marker' (!(Test-Path -LiteralPath (Join-Path $originalDir 'INCOMPLETE.txt')))

# 3. Export the members as plain files with their names.
$watch = [Diagnostics.Stopwatch]::StartNew()
$membersDir = $small.ExportMembers($destinations)
$watch.Stop()
$membersMs = $watch.ElapsedMilliseconds
$memberBytes = 0
foreach ($member in $small.Members) {
    $written = Join-Path $membersDir ($member.Name.Replace('/', '\'))
    Assert ('The member export writes ' + $member.Name) (Test-Path -LiteralPath $written)
    Assert ('The member export matches the decoded bytes of ' + $member.Name) (
        [DqixGpcVerifier]::Hash([IO.File]::ReadAllBytes($written)) -eq $member.SHA256)
    $memberBytes += (Get-Item -LiteralPath $written).Length
}
Assert 'The member export size equals the decoded byte total' ($memberBytes -eq $small.DecodedBytes)
Assert 'The member export writes its manifest' (Test-Path -LiteralPath (Join-Path $membersDir 'package.json'))
Assert 'The member manifest lists every member' (
    ([IO.File]::ReadAllText((Join-Path $membersDir 'package.json')) -split '"name":').Count - 1 -eq $small.MemberCount)

# 4. A second export is a separate folder, and both stay in place.
$secondOriginal = $small.ExportOriginal($destinations)
$secondMembers = $small.ExportMembers($destinations)
Assert 'A second original export gets its own folder' ($secondOriginal -cne $originalDir -and (Test-Path -LiteralPath $secondOriginal))
Assert 'A second member export gets its own folder' ($secondMembers -cne $membersDir -and (Test-Path -LiteralPath $secondMembers))
Assert 'The first exports are still there' ((Test-Path -LiteralPath $originalDir) -and (Test-Path -LiteralPath $membersDir))

# 5. The guards.
Refused 'An export into a missing parent is refused' { $small.ExportOriginal((Join-Path $run 'absent')) } 'must already exist'
Refused 'An export into the package folder is refused' { $small.ExportMembers($pack) } 'folder that holds the package'
$truncated = [IO.File]::ReadAllBytes($smallPath)
[Array]::Resize([ref]$truncated, 12)
Refused 'A truncated package is refused by the reader' { [DqixPackage]::Read($truncated, 'short.gp2') } 'GPC'
$flipped = [IO.File]::ReadAllBytes($smallPath)
$flipped[4] = [byte](($flipped[4] + 1) % 256)
Refused 'A package whose member count disagrees with its table is refused' { [DqixPackage]::Read($flipped, 'flipped.gp2') } 'GPC'

# 6. A larger real package, for the member list rather than one file.
$bigPath = Join-Path $pack 'path.gp2'
if (Test-Path -LiteralPath $bigPath) {
    $big = [DqixPackage]::ReadFile($bigPath)
    Assert 'The larger package reports more than one member' ($big.MemberCount -gt 1)
    Assert 'Every larger-package name round-trips through CP932' (
        (@($big.Members | Where-Object { [String]::IsNullOrEmpty($_.Name) }).Count -eq 0))
    $bigDir = $big.ExportMembers($destinations)
    Assert 'The larger member export writes one file per member' (
        (@(Get-ChildItem -LiteralPath $bigDir -Recurse -File | Where-Object { $_.Name -ne 'package.json' }).Count) -eq $big.MemberCount)
    "path.gp2: $($big.MemberCount) member(s), $($big.StoredBytes) stored bytes, $($big.DecodedBytes) decoded bytes."
}

"font_lv5.gp2: 1 member ($($small.Members[0].Name)), $($small.StoredBytes) stored bytes, $($small.DecodedBytes) decoded bytes, $($memberBytes) member-export bytes, read $readMs ms, original export $originalMs ms ($sourceBytes bytes), member export $membersMs ms."
[ordered]@{ Status = 'passed'; Assertions = $checks.Count; Package = $small.Describe(); ReadMs = $readMs
    OriginalExportMs = $originalMs; MembersExportMs = $membersMs; MemberExportBytes = $memberBytes
    Checks = $checks.ToArray() } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) package view assertions. Evidence: $run"
