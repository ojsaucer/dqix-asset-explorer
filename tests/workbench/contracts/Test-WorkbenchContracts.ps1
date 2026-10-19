<#
.SYNOPSIS
Synthetic contract compatibility test (Wave 1 C1).
.DESCRIPTION
Validates that the frozen contract fixtures parse and satisfy field-level rules.
No ROM or game data is used.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fixtures=Join-Path $PSScriptRoot 'fixtures'
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){throw "FAIL: $Name"}; $checks.Add([pscustomobject]@{Test=$Name;Passed=$true}) }

# Project fixture
$p=Get-Content (Join-Path $fixtures 'project-minimal.json') -Raw | ConvertFrom-Json
Assert 'project has schemaVersion' ($p.schemaVersion -eq 1)
Assert 'project relativePath not rooted' (-not [IO.Path]::IsPathRooted($p.romSource.relativePath))
Assert 'project fullHash is 64 hex' ($p.romSource.fullHash -match '^[0-9a-f]{64}$')
Assert 'project connected is bool' ($p.romSource.connected -is [bool])
Assert 'portableRootRelative true' ($p.portableRootRelative -eq $true)

# Research fixture
$r=Get-Content (Join-Path $fixtures 'research-minimal.json') -Raw | ConvertFrom-Json
$validClaimStates=@('Hypothesis','Supported','Reviewed','Rejected','Superseded')
$validUncertainty=@('verified','supported','hypothesis')
$validRelKinds=@('containment','reference','loading','texture-provision','observation')
Assert 'research schemaVersion' ($r.schemaVersion -eq 1)
$r.relationships | ForEach-Object {
  Assert "rel kind $($_.kind)" ($validRelKinds -contains $_.kind)
  Assert "rel uncertainty $($_.uncertainty)" ($validUncertainty -contains $_.uncertainty)
}
$r.claims | ForEach-Object { Assert "claim state $($_.state)" ($validClaimStates -contains $_.state) }
$r.proposals | ForEach-Object { Assert "proposal claimState $($_.claimState)" ($validClaimStates -contains $_.claimState) }

# Diagnostics fixture
$d=Get-Content (Join-Path $fixtures 'diagnostics-minimal.json') -Raw | ConvertFrom-Json
$validStages=@('launcher','dependency-check','startup-script','compilation','viewer-startup','preparation','runtime','export','migration')
Assert 'diag schemaVersion' ($d.schemaVersion -eq 1)
Assert 'diag stage valid' ($validStages -contains $d.stage)
Assert 'diag logPath relative' (-not [IO.Path]::IsPathRooted($d.logPath))
Assert 'diag redactedSummary nonempty' ($d.redactedSummary.Length -gt 0)

# Path containment: no traversal in relative paths
foreach($rel in @($p.romSource.relativePath,$d.logPath)){
  Assert "no traversal in $rel" (-not ($rel -match '(^|[/\\])\.\.([/\\]|$)'))
}

# Redaction: diagnostics summary must not contain a drive letter path
Assert 'diag summary no drive path' (-not ($d.redactedSummary -match '[A-Za-z]:\\'))

$checks | Export-Csv -LiteralPath (Join-Path $PSScriptRoot 'contract-assertions.csv') -NoTypeInformation -Encoding UTF8
Write-Host "$($checks.Count) contract assertions passed."