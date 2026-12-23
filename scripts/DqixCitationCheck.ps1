<#
.SYNOPSIS
Read-only citation check between stored research citation pins and the reviewed offline
decomp reference index (data\reference-index\reference-index.json, format 2).

.DESCRIPTION
Cross-checks every CodeReference pin stored on proposals, claims and relationships in a
research JSON file (a project's research\research.json or an exported research package)
against the reviewed reference index. Matching is exact-only: repository identity is
normalized to owner/repository and compared case-insensitively, commit and address hex are
compared case-insensitively, module/region/symbol are compared ordinally, and no fuzzy
matching or demangle is performed (overlay_25 and ov025 are different module identifiers).

This is a metadata cross-check, never verification. It does not establish proof, upstream
acceptance, binary equivalence or resource identity, it never modifies research and it
never marks records stale. Mismatches are reported, not raised: the check exits 0 whenever
it ran. Only a missing/unreadable input or an invalid index fails with a non-zero exit.

Dot-sourcing this file only defines Invoke-DqixCitationCheck (and loads the storage models
when absent). It writes nothing and performs no check until invoked.
#>
[CmdletBinding()]
param(
    [string]$IndexPath,
    [string]$ResearchPath,
    [switch]$Json
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$citationCheckRoot = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName

# Capture the run request, then drop this script's own parameter variables.
# Dot-sourcing a parameterized script assigns those names in the caller's scope,
# so leaving them would clobber ordinary caller assignments.
$requestIndexPath = $IndexPath
$requestResearchPath = $ResearchPath
$requestJson = $Json.IsPresent
Remove-Variable -Name IndexPath, ResearchPath, Json -ErrorAction SilentlyContinue

$citationCheckDependencyFiles = @()
if (!('DqixDurableJson' -as [type])) { $citationCheckDependencyFiles += 'DqixDurableJson.cs' }
if (!('DqixResearchStore' -as [type])) { $citationCheckDependencyFiles += 'DqixResearchStore.cs','DqixExportRules.cs' }
if (!('DqixCitationCheck' -as [type])) { $citationCheckDependencyFiles += 'DqixCitationCheck.cs' }
if ($citationCheckDependencyFiles.Count -gt 0) {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root $citationCheckRoot -Paths @($citationCheckDependencyFiles | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $citationCheckRoot $_) -PathType Leaf) { Join-Path $citationCheckRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($citationCheckRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($citationCheckRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $citationCheckRoot ('src\DqixDesktop\' + $_) } ) }) })
}

function Invoke-DqixCitationCheck {
    [CmdletBinding()]
    param(
        [string]$IndexPath,
        [string]$ResearchPath,
        [switch]$Json
    )
    # Read-only: every refusal writes nothing and creates nothing.
    if ([String]::IsNullOrWhiteSpace($IndexPath)) { throw [ArgumentNullException]::new('IndexPath', 'A reference index path is required; the read-only check wrote nothing.') }
    if ([String]::IsNullOrWhiteSpace($ResearchPath)) { throw [ArgumentNullException]::new('ResearchPath', 'A research JSON path is required; the read-only check wrote nothing.') }
    if (!(Test-Path -LiteralPath $IndexPath -PathType Leaf)) { throw [IO.FileNotFoundException]::new('Reference index not found: ' + $IndexPath + '. The read-only check wrote nothing.', $IndexPath) }
    if (!(Test-Path -LiteralPath $ResearchPath -PathType Leaf)) { throw [IO.FileNotFoundException]::new('Research file not found: ' + $ResearchPath + '. The read-only check wrote nothing.', $ResearchPath) }

    $index = [DqixCitationCheck+CitationIndex]::Load($IndexPath)
    $store = [DqixResearchStore]::FromJson([DqixDurableJson]::ReadText($ResearchPath))
    $results = [DqixCitationCheck]::CheckStore($index, $store)
    $summary = [DqixCitationCheck]::Summarize($results)

    if ($Json) {
        $indexEntry = New-Object 'System.Collections.Generic.Dictionary[string,object]'
        $indexEntry.Add('repository', $index.Repository)
        $indexEntry.Add('commit', $index.Commit)
        $indexEntry.Add('region', $index.Region)
        $indexEntry.Add('formatVersion', $index.FormatVersion)
        $document = New-Object 'System.Collections.Generic.Dictionary[string,object]'
        $document.Add('Index', $indexEntry)
        $document.Add('Summary', $summary)
        $resultEntries = New-Object 'System.Collections.Generic.List[object]'
        foreach ($result in $results) {
            $entry = New-Object 'System.Collections.Generic.Dictionary[string,object]'
            $entry.Add('recordType', $result.RecordType)
            $entry.Add('recordId', $result.RecordId)
            $entry.Add('author', $result.Author)
            $entry.Add('status', $result.Status)
            $entry.Add('reason', $result.Reason)
            $entry.Add('module', $result.Module)
            $entry.Add('address', $result.Address)
            $entry.Add('symbol', $result.Symbol)
            $entry.Add('sourcePath', $result.SourcePath)
            $entry.Add('immutableUrl', $result.ImmutableUrl)
            $resultEntries.Add($entry)
        }
        $document.Add('Results', $resultEntries)
        Write-Output ([DqixDurableJson]::Serialize($document))
        return
    }

    Write-Host ('Index: ' + $index.Repository + ' @ ' + $index.Commit + ' (' + $index.Region + ', format ' + $index.FormatVersion + ')')
    foreach ($result in $results) {
        $author = if ([String]::IsNullOrEmpty($result.Author)) { '' } else { ' (' + $result.Author + ')' }
        $line = $result.RecordType + ' ' + $result.RecordId + $author + ': ' + $result.Status
        if (![String]::IsNullOrEmpty($result.Reason)) { $line += ' - ' + $result.Reason }
        Write-Host $line
    }
    Write-Host ('Summary: ' + $summary)
}

if ($MyInvocation.InvocationName -ne '.') {
    Invoke-DqixCitationCheck -IndexPath $requestIndexPath -ResearchPath $requestResearchPath -Json:($requestJson)
}
Remove-Variable -Name requestIndexPath, requestResearchPath, requestJson -ErrorAction SilentlyContinue
