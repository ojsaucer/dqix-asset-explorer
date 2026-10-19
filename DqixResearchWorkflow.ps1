<#
.SYNOPSIS
PowerShell helpers for DQIX research workflow models (Wave 3 U2).
#>
. (Join-Path $PSScriptRoot 'DqixResearchStore.ps1')
if (!('DqixResearchWorkflow' -as [type])) { throw 'Research models were loaded separately; start a fresh process and use the research module loader.' }
