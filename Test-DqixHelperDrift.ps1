<#
.SYNOPSIS
Compares the loose helper copies the release ships with the copies the desktop build compiles.
.DESCRIPTION
Five helpers exist twice: the loose root `<name>.cs` that the release ships and `src/DqixDesktop/<name>.cs`
that DqixDesktop.csproj compiles. They cannot be the same text, because the port replaces
`PSObject` with `DqixRow`, `JavaScriptSerializer` with `DqixJsonSerializer` and `LanguagePrimitives`
conversions with invariant text, and it drops the PowerShell launcher strings. They must not drift
in any other way.

This suite removes the documented substitutions, drops `using` lines, line endings and byte-order
marks from both sides, diffs the result and compares that diff with the reviewed record in
`tests/workbench/helper-port-drift.json`. The record pins the differing lines and their SHA256 per
pair, so a change on one side alone fails here, and a change that keeps both sides in step still
needs the record updated by hand in the same commit.

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixHelperDrift.ps1
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixHelperDrift.ps1 -EmitBaseline

-EmitBaseline prints the current record to stdout and writes nothing. Use it only after reading the
diff it stands for.
#>
[CmdletBinding()]
param(
    [switch]$EmitBaseline
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$pairs = @('DqixModelResources.cs', 'DqixTextureCatalog.cs', 'DqixTextureExport.cs', 'DqixTextureViewer.cs', 'DqixViewerStartup.cs')
$baselinePath = Join-Path $PSScriptRoot 'tests\workbench\helper-port-drift.json'
$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw "FAIL: $Message" }; $script:checks++ }

# Both sides are put in one normalized form, so only differences the port does not document remain.
function ConvertTo-PortNormalForm([string]$Path, [string]$Out) {
    $text = [IO.File]::ReadAllText($Path)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
    $text = $text.Replace("`r`n", "`n")
    $text = $text.Replace('DqixJsonSerializer', 'JavaScriptSerializer')
    $text = $text.Replace('DqixRow', 'PSObject')
    $text = $text.Replace('LanguagePrimitives.ConvertTo<string>', 'XCONV')
    $lines = $text.Split("`n") | Where-Object { $_ -notmatch '^\s*using ' }
    [IO.File]::WriteAllText($Out, ($lines -join "`n"), (New-Object System.Text.UTF8Encoding($false)))
}

function Get-PortComparison([string]$Root, [string]$Pair, [string]$Temp) {
    $loose = Join-Path $Root $Pair
    $port = Join-Path $Root ('src\DqixDesktop\' + $Pair)
    if (!(Test-Path -LiteralPath $loose -PathType Leaf)) { throw "The release copy is missing: $Pair" }
    if (!(Test-Path -LiteralPath $port -PathType Leaf)) { throw "The compiled copy is missing: src\DqixDesktop\$Pair" }
    $left = Join-Path $Temp ('loose-' + $Pair)
    $right = Join-Path $Temp ('port-' + $Pair)
    ConvertTo-PortNormalForm $loose $left
    ConvertTo-PortNormalForm $port $right
    $text = (& git --no-pager diff --no-index --unified=0 -- $left $right 2>&1 | Out-String)
    $changed = @($text -split "`n" | Where-Object { $_ -match '^[-+][^-+]' })
    $hunks = @($text -split "`n" | Where-Object { $_ -match '^@@' }).Count
    $sha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash(
        [Text.Encoding]::UTF8.GetBytes(($changed -join "`n")))).Replace('-', '').ToLowerInvariant()
    $lines = @($text -split "`n" | Where-Object { $_ -match '^[-+][^-+]' -or $_ -match '^@@' } |
        ForEach-Object { $_ -replace '^(---|\+\+\+) [ab]/.*$', '' })
    return [pscustomobject]@{ File = $Pair; ChangedLines = $changed.Count; Hunks = $hunks; DiffSHA256 = $sha; Diff = $lines }
}

$temp = Join-Path $env:TEMP ('dqix-helper-drift-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    # The record must cover the release-shipped helpers that the desktop build compiles, no more.
    $shipped = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'dqix-release-files.json') -Raw | ConvertFrom-Json
    $files = @($shipped.Files)
    foreach ($pair in $pairs) { Assert ($files -ccontains $pair) "$pair is compared but the release does not ship it" }

    $current = @()
    foreach ($pair in $pairs) { $current += Get-PortComparison $PSScriptRoot $pair $temp }

    if ($EmitBaseline) {
        $record = @($current | ForEach-Object { [ordered]@{ File = $_.File; ChangedLines = $_.ChangedLines; Hunks = $_.Hunks; DiffSHA256 = $_.DiffSHA256 } })
        [pscustomobject]@{ Generated = (Get-Date -Format 'yyyy-MM-dd'); Pairs = $record } | ConvertTo-Json -Depth 6
        return
    }

    Assert (Test-Path -LiteralPath $baselinePath -PathType Leaf) 'the reviewed drift record is missing: tests\workbench\helper-port-drift.json'
    $baseline = Get-Content -LiteralPath $baselinePath -Raw | ConvertFrom-Json
    $reviewed = @($baseline.Pairs)
    Assert ($reviewed.Count -eq $pairs.Count) "the record covers $($reviewed.Count) pair(s), the suite compares $($pairs.Count)"
    foreach ($pair in $pairs) {
        $seen = @($reviewed | Where-Object { $_.File -ceq $pair })
        Assert ($seen.Count -eq 1) "the record must name $pair exactly once"
    }

    foreach ($result in $current) {
        $record = @($reviewed | Where-Object { $_.File -ceq $result.File })[0]
        if ($result.DiffSHA256 -cne [string]$record.DiffSHA256 -or $result.ChangedLines -ne [int]$record.ChangedLines -or $result.Hunks -ne [int]$record.Hunks) {
            Write-Host ("Changes between the shipped and the compiled copy of {0}:" -f $result.File)
            foreach ($line in $result.Diff) { Write-Host ('  ' + $line) }
            throw (("FAIL: {0} drifted: the difference between the shipped and the compiled copy is not the reviewed difference " +
                '(now {1} differing line(s) in {2} hunk(s), reviewed {3} in {4}). Keep the two copies in step, then refresh ' +
                'tests\workbench\helper-port-drift.json with -EmitBaseline in the same commit.') -f `
                $result.File, $result.ChangedLines, $result.Hunks, $record.ChangedLines, $record.Hunks)
        }
        # A named divergence is a list of exact added lines, each with the commit that added it.
        # The SHA above still pins the whole difference; this check names the reviewed lines, so an
        # extra line or a changed line fails even when the counts happen to match.
        $namedProperty = $record.PSObject.Properties['Divergences']
        $named = @()
        if ($namedProperty -ne $null) { $named = @($namedProperty.Value) }
        if ($named.Count -gt 0) {
            $added = @($result.Diff | Where-Object { $_ -match '^\+' } | ForEach-Object { $_.Substring(1).TrimEnd("`r") })
            foreach ($entry in $named) {
                $text = [string]$entry.Text
                $seen = @($added | Where-Object { $_ -ceq $text }).Count
                Assert ($seen -ge 1) ("{0} lost the named line from {1}: '{2}'" -f $result.File, $entry.Commit, $text)
            }
            Assert ($named.Count -eq 9) "the named list for $($result.File) must hold the 9 reviewed lines"
        }
        Write-Host ("PASS: {0} matches its reviewed diff ({1} differing line(s) in {2} hunk(s), {3})." -f `
            $result.File, $result.ChangedLines, $result.Hunks, $result.DiffSHA256.Substring(0, 16))
        $checks++
    }

    # One pair needs no substitution at all: it must be identical after normalization.
    $strict = @($current | Where-Object { $_.File -ceq 'DqixModelResources.cs' })[0]
    Assert ($strict.ChangedLines -eq 0) 'DqixModelResources.cs differs from its compiled copy after the documented substitutions'

    Write-Host ("PASS: {0} helper pair(s) compared with the compiled copies; {1} check(s). Record generated {2}." -f `
        $pairs.Count, $checks, $baseline.Generated)
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
